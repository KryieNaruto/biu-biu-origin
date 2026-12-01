using System;
using System.Numerics;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// 命中检测：子弹（球） × 受击体（球/胶囊）的宽相位 + 窄相位（ARCH §6.2 步骤 2）。
/// <para>
/// <b>为什么是两层查询而不是一层</b>：子弹与目标来自两个不同的原型集合，内核的 <c>Query</c> 只表达
/// "同一次匹配"的组件组；"对每一颗子弹遍历所有目标"必须由系统自己写（这就是 system 的职责）。
/// 先把目标抽进复用数组（一次遍历），再对子弹做一次遍历 —— 两层各自都是连续 chunk 访问。
/// </para>
/// <para>
/// <b>★ 2026-11-11 的两处查询口径变更（ARCH §26.5 / §26.1 #6）</b>：
/// </para>
/// <list type="bullet">
/// <item><b>子弹侧</b> 从 <c>Query&lt;Projectile, Transform3&gt;</c> 改为
/// <c>Query&lt;DamageProfile, Hurtbox, ProjectileMotion, Transform3&gt;</c>。旧写法只认 hero-1 的
/// <c>Projectile</c> 组件，而**契约路径**（<c>ContentSpawner</c> 造的子弹）从不挂它 ——
/// 于是"表里配的武器射出的子弹"在几何上**永远打不中人**，且不报错。现在两侧都读能力组合后的组件集合。</item>
/// <item><b>目标侧</b> 从 <c>Query&lt;Hurtbox, Team, Transform3&gt;</c> 改为
/// <c>Query&lt;IncomingDamage, Hurtbox, Team, Transform3&gt;</c>。「能不能被打」由
/// <see cref="IncomingDamage"/> 的**存在性**表达（ECS 的惯用表达法）：子弹与场景装饰也有
/// <see cref="Hurtbox"/>（判定体积），但它们没有受击状态，因此**不再被当成可击杀目标**
/// —— 修掉"子弹能打到子弹"。</item>
/// </list>
/// <para>
/// <b>为什么跳过同射手</b>：枪口就在射手身上，不跳过会第一帧就打中自己。判据是 (槽位号, 世代号)
/// 都相同而不是只比槽位号：槽位会被复用，只比槽位号会把"新生成的另一只怪"误判成"我自己"。
/// </para>
/// <para>
/// <b>命中结果不在这里产生副作用</b>：只往 <see cref="HitBuffer"/> 追加记录（以及递减穿透/标记消耗）；
/// 伤害由 <see cref="DamageResolutionSystem"/> 结算，特效由 <see cref="ImpactEventSystem"/> 处理。
/// 这样"遍历中不允许结构变更"（J5）永远不会被违反。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(IncomingDamageSystem))]
[Module("fire_primary")]
public sealed class HitDetectionSystem : SystemBase, ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3>, ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>
{
    private readonly HitBuffer _hits;

    private Query _projectileQuery = null!;
    private Query _targetQuery = null!;

    private readonly ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3> _projectileAction;
    private readonly ISpanAction<IncomingDamage, Hurtbox, Team, Transform3> _targetAction;

    /// <summary>目标暂存（每帧重填；容量不足时倍增，稳态零分配）。</summary>
    private TargetSnapshot[] _targets = new TargetSnapshot[InitialCapacity];

    /// <summary>目标暂存初始容量（内存预分配，不是玩法数值）。</summary>
    private const int InitialCapacity = 64; // arch-ok: 暂存数组的预分配容量（内存/性能参数），不是玩法数值

    private int _targetCount;

    // ★ 2026-11-11（captain 要求判据收口）：这里曾有一个 `Exhausted = -2` 的耗尽位常量，
    //   用来在"0 既是合法起点又是已耗尽"之间做区分。判据收敛成单点的 CanStillHit 之后，
    //   "是否用完"改由 ProjectileMotion.PierceSpent 这个**独立的 bool** 表达
    //   （红线 15 的正面解法：一个值只承担一种含义），配额永远停在 0、不再递减到任何负数，
    //   这个哨兵就失去了存在意义 —— 留着一个没人读的常量，正是下一个改错点的入口，故删除。

    /// <summary>本帧检测的子弹数（调试用）。</summary>
    public int CheckedProjectiles { get; private set; }

    /// <summary>本帧产生的命中数（调试/日志用）。</summary>
    public int HitCount { get; private set; }

    /// <summary>累计命中数（跨帧；宿主日志的 <c>hits=</c> 就是它）。</summary>
    public int TotalHits { get; private set; }

    /// <summary>构造：注入命中缓冲（与 <see cref="ImpactEventSystem"/> / <see cref="DamageResolutionSystem"/> 共享同一个实例）。</summary>
    public HitDetectionSystem(HitBuffer hits)
    {
        _hits = hits ?? throw new ArgumentNullException(nameof(hits));
        _projectileAction = this;
        _targetAction = this;
    }

    /// <inheritdoc />
    public override string Name => "HitDetection";

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        // 子弹侧：四列查询超出内核的 3 元泛型重载，走显式组件表。
        _projectileQuery = World.Query(new[]
        {
            World.Register<DamageProfile>(),
            World.Register<Hurtbox>(),
            World.Register<ProjectileMotion>(),
            World.Register<Transform3>(),
        });
        // 目标侧：受击状态 + 形状 + 阵营 + 位置。
        _targetQuery = World.Query(new[]
        {
            World.Register<IncomingDamage>(),
            World.Register<Hurtbox>(),
            World.Register<Team>(),
            World.Register<Transform3>(),
        });
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _ = deltaTime;
        CheckedProjectiles = 0;
        HitCount = 0;

        // ① 抽目标（一次遍历，把需要的数据搬进连续数组，窄相位时全是缓存内访问）。
        _targetCount = 0;
        _targetQuery.ForEach<IncomingDamage, Hurtbox, Team, Transform3>(_targetAction);

        // ② 对子弹做命中判定（一次遍历）。
        _projectileQuery.ForEach<DamageProfile, Hurtbox, ProjectileMotion, Transform3>(_projectileAction);

        TotalHits += HitCount;
    }

    /// <inheritdoc />
    void ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>.Execute(
        Span<IncomingDamage> incoming, Span<Hurtbox> hurtboxes, Span<Team> teams, Span<Transform3> transforms, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (incoming[i].InvulnerableRemaining > 0f)
            {
                // 无敌帧中的目标不进入候选集：不是"命中了但忽略"，而是"根本没打中"（音效/命中数都不该算）。
                continue;
            }
            if (_targetCount >= _targets.Length)
            {
                Array.Resize(ref _targets, _targets.Length * 2);
            }
            _targets[_targetCount++] = new TargetSnapshot(
                incoming[i].Owner,
                transforms[i].Position,
                hurtboxes[i].Radius,
                hurtboxes[i].Height,
                teams[i].Value);
        }
    }

    /// <inheritdoc />
    void ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3>.Execute(
        Span<DamageProfile> damages, Span<Hurtbox> hurtboxes, Span<ProjectileMotion> motions, Span<Transform3> transforms, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Entity projectile = damages[i].Owner;
            Vector3 position = transforms[i].Position;
            float radius = hurtboxes[i].Radius;
            TeamId team = World.TryGet(projectile, out Team bulletTeam) ? bulletTeam.Value : TeamId.Neutral;
            Entity shooter = GetShooter(projectile);

            int best = -1;
            float bestDistanceSquared = 0f;

            for (int t = 0; t < _targetCount; t++)
            {
                TargetSnapshot target = _targets[t];

                // 自己不打自己：槽位号 + 世代号都要一致才算"同一个实体"。
                if (!shooter.IsNone && target.Entity.Index == shooter.Index && target.Entity.Generation == shooter.Generation)
                {
                    continue;
                }

                // 敌我：中立不参战（环境伤害走独立结算入口，不经过子弹）。
                if (!team.IsHostileTo(target.Team))
                {
                    continue;
                }

                // 同一颗子弹不重复命中同一个目标：子弹按帧推进，命中后仍会与该目标重叠若干帧。
                // 少了这道屏障，Pierce=3 会一路把同一批靶子反复打（实测 35 次）。
                if (!CanStillHit(in motions[i], target.Entity))
                {
                    continue;
                }

                // 竖直方向：胶囊近似 —— 命中体高的一半 + 子弹半径，避免子弹"从头顶飞过"却打中。
                float verticalTolerance = target.Height * 0.5f + radius;
                float dy = position.Y - target.Position.Y;
                if (dy > verticalTolerance || dy < -verticalTolerance)
                {
                    continue;
                }

                // 水平方向：球-球。
                float dx = position.X - target.Position.X;
                float dz = position.Z - target.Position.Z;
                float reach = radius + target.Radius;
                float distanceSquared = dx * dx + dz * dz;
                if (distanceSquared > reach * reach)
                {
                    continue;
                }

                // 取最近的命中：一帧内子弹可能同时压到两个目标，选更近的那个。
                if (best < 0 || distanceSquared < bestDistanceSquared)
                {
                    best = t;
                    bestDistanceSquared = distanceSquared;
                }
            }

            CheckedProjectiles++;

            if (best < 0)
            {
                continue;
            }

            TargetSnapshot hit = _targets[best];
            HitCount++;

            // 记一次命中。**判据与记账是两个方法、紧挨着、同文件**（CanStillHit / ConsumeHit）：
            // 这条规则在本轮改错过三次，全是因为"还能不能打"和"打完扣不扣"分散在两处、
            // 各自对 PierceLeft 的 0 做不同推理。现在调用点只有这一行，改一处必须同时看另一处。
            ConsumeHit(ref motions[i], hit.Entity);

            _hits.Add(new HitRecord(
                projectile,
                shooter.IsNone ? -1 : shooter.Index,
                shooter.IsNone ? 0 : shooter.Generation,
                hit.Entity,
                position,
                damages[i].Amount,
                damages[i].Critical,
                damages[i].Type,
                damages[i].SourceWeaponSlot,
                World.Commands.FlushCount,
                damages[i].CriticalMultiplier,
                damages[i].EffectSlot,
                damages[i].HitStopMs,
                damages[i].ShakeIntensity));
        }
    }

    /// <summary>发射者实体（从 <see cref="SpawnTrace.Source"/> 读；没有记录时视为无射手）。</summary>
    private Entity GetShooter(Entity projectile) =>
        World.TryGet(projectile, out SpawnTrace trace) ? trace.Source : Entity.None;

    /// <summary>
    /// <b>唯一判定点：这颗子弹还能不能再命中 <paramref name="target"/>。</b>
    /// <para>
    /// <b>为什么必须收敛成一个方法</b>：这条判据在本轮里被改错了三次，三次都错在同一处 ——
    /// 把"剩余配额"和"是否已经用过"挤在同一个整数 <see cref="ProjectileMotion.PierceLeft"/> 里推理：
    /// </para>
    /// <list type="number">
    /// <item><c>PierceLeft &lt; Infinite</c> —— 恒假 ⇒ 永不耗尽 ⇒ <c>Pierce=3</c> 打出 35 次命中；</item>
    /// <item><c>PierceLeft &lt;= 0</c> —— 把**合法起点 0**当"已耗尽" ⇒ Pierce=0 的武器一发不中，
    ///       整条伤害链断掉（走查 shots=14 hits=0）；</item>
    /// <item>再叠加一个 <c>0 &amp;&amp; HasHitAnyTarget</c> —— 能跑，但多一个条件就多一次改错的机会。</item>
    /// </list>
    /// <para>
    /// 正确做法是把概念**分开表达**，各自只回答一个问题：
    /// </para>
    /// <list type="bullet">
    /// <item><see cref="ProjectileMotion.PierceLeft"/>：还剩几个配额（<c>Infinite</c> = 无限；<c>0</c> = 还有最后一次）；</item>
    /// <item><see cref="ProjectileMotion.PierceSpent"/>：配额是否已经用完（独立 bool，只回答这一件事）；</item>
    /// <item><see cref="ProjectileMotion.LastHitTarget"/>：上一次命中的是谁（用来挡同目标连击）。</item>
    /// </list>
    /// <para>
    /// 于是判据退化成三个各自独立的、可单独验证的谓词，**不再对 <c>PierceLeft == 0</c> 做任何
    /// "它到底是什么意思"的推理**（那正是前三次错误的共同根源，红线 15）。
    /// <b>任何地方要问"能不能再打"，只准问这个方法</b>；不要在别处复制这段逻辑
    /// （复制出来的副本正是下次改错的入口）。逐格行为见 <c>HitGateTableTests</c>。
    /// </para>
    /// <para>
    /// <c>internal</c> 而非 <c>private</c>：表驱动用例要**逐格**断言这个谓词本身，
    /// 而不是绕道跑一遍完整管线再反推结论。判据改了却没有任何一格覆盖到，是最危险的改错方式。
    /// </para>
    /// </summary>
    /// <param name="motion">子弹的运动学组件（含配额与上次命中目标）。</param>
    /// <param name="target">候选目标。</param>
    /// <returns>true = 允许对这一目标做命中判定。</returns>
    internal static bool CanStillHit(in ProjectileMotion motion, Entity target)
    {
        // ① 无限穿透：配额概念不适用，永远可打。
        if (motion.PierceLeft == ProjectileMotion.Infinite)
        {
            return true;
        }

        // ② 同目标不连击：子弹打中后会与目标重叠若干帧，这一发已经打过它了。
        //    注意比较的是 (槽位号, 世代号) 两者：槽位会被复用，只比槽位号会把"新生成的另一只怪"误判成"同一个"。
        if (motion.LastHitTarget.Index == target.Index
            && motion.LastHitTarget.Generation == target.Generation)
        {
            return false;
        }

        // ③ 配额是否用完：由专门的记账位回答，**不对 PierceLeft 的 0 做任何推理**。
        //    0 在这里永远是"还能打最后一次"（配了 0 穿透 = 命中即消耗）；用完是独立的 bool。
        return !motion.PierceSpent;
    }

    /// <summary>
    /// <b>唯一记账点：把"这一发打中了 <paramref name="target"/>"写进组件。</b>
    /// <para>
    /// <b>与 <see cref="CanStillHit"/> 是这条规则的<b>两面</b>，必须成对修改</b>：
    /// 判定回答"能不能再打"，记账回答"打完变成什么状态"，而记账写出来的状态正是判定
    /// 下一帧要读的输入。两者曾经隔着 11 行分散在同一方法里，各写一套对
    /// <see cref="ProjectileMotion.PierceLeft"/> 的推理 —— 那正是本轮三次改错的落地土壤。
    /// </para>
    /// <para>
    /// 与 <see cref="CanStillHit"/> 共用<b>同一组</b>判断，逐项对应：
    /// </para>
    /// <list type="bullet">
    /// <item><b>无限穿透</b>：配额概念不适用 ⇒ 只记 <c>LastHitTarget</c>，两个配额字段都不动
    ///       （动了就会撞 <c>Infinite</c> 哨兵）。</item>
    /// <item><b>有限穿透</b>：本次命中消耗一格 —— 但只在 <c>PierceLeft &gt; 0</c> 时减，
    ///       保证它<b>只从 N 递减到 0，永远不为负</b>（负数会与 <c>Infinite</c> 混淆）。
    ///       减完（或本来就是 0）就用独立的 <c>PierceSpent</c> 标记用完。</item>
    /// <item><b>语义</b>：<c>Pierce = N</c> 表示"总共能命中 N 个目标"，故 <c>Pierce = 0</c>
    ///       是"命中即消耗"（打中第一个就耗尽），不是"不能命中"。</item>
    /// </list>
    /// <para>
    /// <c>internal</c> 的理由同 <see cref="CanStillHit"/>：表驱动用例要逐格断言"打完之后的
    /// 组件状态"，而不只是判定返回值 —— 只测判定的话，记账写错会被完全漏掉。
    /// </para>
    /// </summary>
    /// <param name="motion">子弹的运动学组件（被写入）。</param>
    /// <param name="target">本次命中的目标。</param>
    internal static void ConsumeHit(ref ProjectileMotion motion, Entity target)
    {
        // ① 无限穿透：配额概念不适用，只记目标。
        if (motion.PierceLeft != ProjectileMotion.Infinite)
        {
            // ② 有限穿透：还有配额就减一格；已经到 0（"命中即消耗"的子弹）就不再减，避免为负。
            if (motion.PierceLeft > 0)
            {
                motion.PierceLeft--;
            }

            // ③ 归零即用完 —— 由独立的 bool 回答，与 CanStillHit 的 ③ 是同一件事的写入侧。
            if (motion.PierceLeft == 0)
            {
                motion.PierceSpent = true;
            }
        }

        motion.LastHitTarget = target;
    }

    /// <summary>目标快照（值类型：把窄相位需要的数据从 chunk 里搬出来，避免在双层循环里反复查列）。</summary>
    private readonly struct TargetSnapshot
    {
        public readonly Entity Entity;
        public readonly Vector3 Position;
        public readonly float Radius;
        public readonly float Height;
        public readonly TeamId Team;

        public TargetSnapshot(Entity entity, Vector3 position, float radius, float height, TeamId team)
        {
            Entity = entity;
            Position = position;
            Radius = radius;
            Height = height;
            Team = team;
        }
    }
}

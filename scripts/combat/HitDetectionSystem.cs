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

    /// <summary>
    /// 穿透配额用尽的记账值。
    /// <para>
    /// <b>为什么不能是 0</b>：<c>0</c> 是合法配额（"命中即消耗"，只打 1 个）——红线 15 禁止
    /// 同一个值兼做"合法取值"与"已耗尽"。
    /// </para>
    /// <para>
    /// <b>为什么不能是 -1</b>：<c>-1</c> 已经是 <see cref="ProjectileMotion.Infinite"/> 的哨兵。
    /// 递减到 -1 的有限穿透子弹会被判成"无限穿透"进而**永久命中**（实测：Pierce=3 打出 35 次）。
    /// 因此耗尽取 -2，与 Infinite 和所有合法非负配额都不相交。
    /// </para>
    /// </summary>
    private const int Exhausted = -2; // arch-ok: 生命周期状态哨兵（不是玩法数值），必须与 Infinite 及合法配额不相交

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
            // 穿透配额：`PierceLeft` = 本发子弹**还能命中几个目标**。
            // `Pierce=3` ⇒ 恰好命中 3 个（用例钉死），所以配额耗尽时（== 0）不再参与判定。
            // **0 同时也是合法起点**（"命中即消耗"），两者的区分靠 <see cref="ProjectileMotion.LastHitTarget"/>：
            // 起手 0 且**还没打过任何目标** ⇒ 允许打第一发；打过之后再遇到 0 ⇒ 视为耗尽。
            // 无限穿透用 -1 哨兵，永不耗尽（红线 15：耗尽位另取 <see cref="Exhausted"/>，与两者都不相交）。
            if (motions[i].PierceLeft != ProjectileMotion.Infinite
                && (motions[i].PierceLeft <= Exhausted || (motions[i].PierceLeft == 0 && HasHitAnyTarget(in motions[i]))))
            {
                continue;
            }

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
                if (HasHitAnyTarget(in motions[i])
                    && motions[i].LastHitTarget.Index == target.Entity.Index
                    && motions[i].LastHitTarget.Generation == target.Entity.Generation)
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

            // 穿透记账：每命中一次把剩余配额减 1（Pierce=3 ⇒ 2/1/0，用尽后停在 0 并靠 LastHitTarget 挡住）。
            // 无限穿透保持哨兵不递减；起手 0 的子弹命中一次后仍为 0，但 LastHitTarget 已非空 ⇒ 下次被挡。
            if (motions[i].PierceLeft != ProjectileMotion.Infinite && motions[i].PierceLeft > 0)
            {
                motions[i].PierceLeft--;
            }
            motions[i].LastHitTarget = hit.Entity;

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
                World.Commands.FlushCount));
        }
    }

    /// <summary>发射者实体（从 <see cref="SpawnTrace.Source"/> 读；没有记录时视为无射手）。</summary>
    private Entity GetShooter(Entity projectile) =>
        World.TryGet(projectile, out SpawnTrace trace) ? trace.Source : Entity.None;

    /// <summary>
    /// 这颗子弹是否命中过任何目标。
    /// <para>
    /// ★ 必须判 <c>Index &gt;= 0</c> 而**不是** <c>!IsNone</c>：ECS 组件的默认值是
    /// <c>default(Entity)</c>（Index=0、Generation=0），**它不等于 <see cref="Entity.None"/>**
    /// （None 的 Index 是负数）。用 IsNone 判断会把"从没打过"误判成"已经打过"，
    /// 症状是所有 Pierce=0 的子弹一发射就被挡下、伤害链路归零（走查实测 GATE 跳过 1024 次）。
    /// </para>
    /// <para>
    /// 两条铸造路径（<see cref="Game.Combat.Factory.ContentSpawner"/> 与
    /// <see cref="Game.Skill.FireProjectileSkill"/>）都显式写 <c>LastHitTarget = Entity.None</c>，
    /// 所以"没打过"在这里稳定表现为 Index &lt; 0。
    /// </para>
    /// </summary>
    private static bool HasHitAnyTarget(in ProjectileMotion motion) => motion.LastHitTarget.Index >= 0;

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

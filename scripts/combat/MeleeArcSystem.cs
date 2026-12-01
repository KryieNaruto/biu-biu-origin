using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Randomness;

namespace Game.Combat;

/// <summary>
/// <b>近战扇形判定</b>：在武器判定窗口（<see cref="AttackPhase.Active"/>）里，对施法者前方一个扇形内的
/// 敌对目标各结算一次命中。
/// <para>
/// <b>为什么用 <see cref="SkillState.MeleeCastPending"/> 而不是 <c>CastThisFrame</c></b>：
/// 施放发生在 Update 组（<c>SkillCastSystem</c>），判定发生在 FixedUpdate 组（本系统）。
/// <c>CastThisFrame</c> 是渲染帧级的、每帧重置；高刷新率下「施放那一渲染帧」与「下一个固定步」
/// 可能不在同一渲染帧，读它会把这次挥击静默丢掉。持久标志把「挥出去」和「打中谁」解耦：
/// 施放时置位，本系统消费后清位；若判定窗口已关闭还没被消费，则按过期状态清掉。
/// </para>
/// <para>
/// <b>为什么命中走 <see cref="HitBuffer"/> → <see cref="DamageResolutionSystem"/>，而不是直接改 Health</b>：
/// 伤害结算、暴击倍率、护甲减免、致死与事件广播已经全部收敛在结算系统里（J1 单一写入者）。
/// 近战只负责回答「打中了谁、这一下的伤害快照是多少」，与子弹走完全相同的下游路径 ——
/// 若在这里另写一份扣血，就会出现第二条结算管线（红线 11），两边口径迟早漂移。
/// </para>
/// <para>
/// <b>为什么必须排在 <see cref="DamageResolutionSystem"/> 之前</b>：结算系统消费同一个
/// <see cref="HitBuffer"/>，本帧追加的记录必须在它执行前入队，否则要等下一帧才结算，
/// 判定与伤害之间凭空多出一帧延迟。
/// </para>
/// <para>
/// <b>一次挥击只结算一次</b>：结算后写 <see cref="WeaponState.MeleeHitDone"/>（阶段状态机在进入
/// Active 时已清零），同一判定窗口内后续固定步直接跳过；无目标命中时也写，避免挥空后每步重试。
/// </para>
/// <para>
/// <b>零分配</b>：<c>ISpanAction</c> 形态 + 复用目标快照数组，逐实体处理不 new 托管对象。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(HitDetectionSystem))]
[UpdateBefore(typeof(DamageResolutionSystem))]
[Module("fire_primary")]
public sealed class MeleeArcSystem : SystemBase, ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>, ISpanAction<WeaponState, Transform3, Team, SkillState>
{
    private readonly ContentIndex _index;
    private readonly HitBuffer _hits;
    private readonly IActorStatReader _stats;
    private readonly IRandomProvider _random;

    private Query _targetQuery = null!;
    private Query _actorQuery = null!;

    /// <summary>接口视图（自身）：避免每帧 `in this` 把 class 装箱成只读副本。</summary>
    private readonly ISpanAction<IncomingDamage, Hurtbox, Team, Transform3> _targetAction;
    private readonly ISpanAction<WeaponState, Transform3, Team, SkillState> _actorAction;

    /// <summary>目标暂存（每帧重填；容量不足时倍增，稳态零分配）。</summary>
    private TargetSnapshot[] _targets = new TargetSnapshot[InitialCapacity];

    /// <summary>目标暂存初始容量（内存预分配，不是玩法数值）。</summary>
    private const int InitialCapacity = 64; // arch-ok: 暂存数组的预分配容量（内存/性能参数），不是玩法数值

    private int _targetCount;

    /// <summary>
    /// 构造。
    /// </summary>
    /// <param name="index">内容表（读武器契约的 Range / SpreadDegrees / HitRadius / Damage / ImpactEffect）。</param>
    /// <param name="hits">命中缓冲（与子弹命中共享；由 DamageResolutionSystem 消费）。</param>
    /// <param name="stats">角色数值读取（暴击率/暴击倍率来自数值包，不在武器契约里）。</param>
    /// <param name="random">确定性随机源（暴击骰；同 seed 同结果）。</param>
    public MeleeArcSystem(ContentIndex index, HitBuffer hits, IActorStatReader stats, IRandomProvider random)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _hits = hits ?? throw new ArgumentNullException(nameof(hits));
        _stats = stats ?? throw new ArgumentNullException(nameof(stats));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _targetAction = this;
        _actorAction = this;
    }

    /// <inheritdoc />
    public override string Name => "MeleeArc";

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        // 目标侧：受击状态 + 形状 + 阵营 + 位置（与 HitDetectionSystem 同一口径）。
        _targetQuery = World.Query(new[]
        {
            World.Register<IncomingDamage>(),
            World.Register<Hurtbox>(),
            World.Register<Team>(),
            World.Register<Transform3>(),
        });
        // 攻击者侧：武器运行时 + 位置 + 阵营 + 技能状态（持久标志在这里）。
        _actorQuery = World.Query(new[]
        {
            World.Register<WeaponState>(),
            World.Register<Transform3>(),
            World.Register<Team>(),
            World.Register<SkillState>(),
        });
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _ = deltaTime;
        _targetCount = 0;

        // ① 抽目标（一次遍历）：先填候选集，再逐个攻击者做扇形判定。
        _targetQuery.ForEach<IncomingDamage, Hurtbox, Team, Transform3>(_targetAction);
        // ② 对每个处于判定窗口的近战攻击者结算一次。
        _actorQuery.ForEach<WeaponState, Transform3, Team, SkillState>(_actorAction);
    }

    /// <inheritdoc />
    void ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>.Execute(
        Span<IncomingDamage> incoming, Span<Hurtbox> hurtboxes, Span<Team> teams, Span<Transform3> transforms, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (incoming[i].InvulnerableRemaining > 0f)
            {
                // 无敌帧中的目标不进入候选集：不是"打中了但忽略"，而是"根本没打中"。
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
    void ISpanAction<WeaponState, Transform3, Team, SkillState>.Execute(
        Span<WeaponState> weapons, Span<Transform3> transforms, Span<Team> teams, Span<SkillState> skills, int count)
    {
        for (int i = 0; i < count; i++)
        {
            ref WeaponState weapon = ref weapons[i];
            ref SkillState state = ref skills[i];

            WeaponContract? contract = _index.GetWeapon(weapon.ContractSlot);
            if (contract is null)
            {
                // 契约缺失（数据错误）：没有射程/伤害可算，明确不结算。
                continue;
            }

            // 过期标志清理：待结算标志还在，但判定窗口已经过去（阶段不再是 Active）。
            // 这说明这次挥击没赶上判定窗口 —— 清掉标志，避免它残留到下一次攻击。
            if (contract.Delivery == WeaponDelivery.Melee
                && state.MeleeCastPending
                && weapon.Phase != AttackPhase.Active)
            {
                state.MeleeCastPending = false;
                continue;
            }

            // 只在「判定窗口内 + 还没结算过 + 近战 + 有待结算请求」时出手。
            if (weapon.Phase != AttackPhase.Active
                || weapon.MeleeHitDone
                || contract.Delivery != WeaponDelivery.Melee
                || !state.MeleeCastPending)
            {
                continue;
            }

            // 死者不出手（DeathState 存在且已死）。
            if (World.TryGet(weapon.Owner, out DeathState attackerDeath) && attackerDeath.IsDead)
            {
                continue;
            }

            // ── 数值解析：每把武器只解析一次，供本挥击的全部目标共用 ──
            // 用"无数值包后端"的求值环境：近战契约的这几列通常是字面量或武器属性层叠，
            // 角色数值（暴击）走下面的 IActorStatReader，两条来源不混用。
            var valueWorld = new ForgeValueWorld(_index, registry: null!, chainDepth: 0, chainCount: 0, viableCount: 1, random: _random);
            var valueContext = new ValueContext(valueWorld, default, _random);

            float range = ValueResolver.Resolve(contract.Range, in valueContext);
            float arcDegrees = ValueResolver.Resolve(contract.SpreadDegrees, in valueContext);
            float hitRadius = ValueResolver.Resolve(contract.HitRadius, in valueContext);
            float damage = ValueResolver.Resolve(contract.Damage, in valueContext);

            // 暴击：来自角色数值包（幸运/敏捷影响暴击是角色属性），一次挥击只掷一次。
            float critChance = _stats.Read(weapon.Owner, StatId.CritChance, 0f);
            float critMultiplier = _stats.Read(weapon.Owner, StatId.CritMultiplier, 1f);
            bool critical = critChance > 0f && _random.NextFloat() < critChance;

            // 命中表现快照：与子弹同口径 —— 一次挥击解析一次，命中阶段不再查表。
            int effectSlot = ContentIndex.NoneSlot;
            float hitStopMs = 0f;
            float shakeIntensity = 0f;
            if (!contract.ImpactEffect.IsEmpty)
            {
                int slot = _index.EffectSlotOf(contract.ImpactEffect);
                EffectContract? effect = _index.GetEffect(slot);
                if (effect is not null)
                {
                    effectSlot = slot;
                    hitStopMs = effect.HitStopMs;
                    shakeIntensity = effect.ShakeIntensity;
                }
            }

            // ── 几何：以攻击者为原点，朝 ActiveDirection 的水平扇形 ──
            Vector3 origin = transforms[i].Position;
            Vector3 direction = weapon.ActiveDirection;
            direction.Y = 0f;
            float directionLengthSquared = direction.LengthSquared();
            direction = directionLengthSquared > 1e-6f
                ? direction / MathF.Sqrt(directionLengthSquared)
                : new Vector3(0f, 0f, 1f);

            // 扇形角是全角（与武器数据的 SpreadDegrees 同义），半角 = 全角 / 2。
            float cosHalfArc = MathF.Cos(arcDegrees * MathF.PI / 360f); // arch-ok: 角度制→弧度的单位换算（PI/180 × 1/2），不是玩法数值

            for (int t = 0; t < _targetCount; t++)
            {
                TargetSnapshot target = _targets[t];

                // 自己不打自己：槽位号 + 世代号都相同才算同一个实体。
                if (target.Entity.Index == weapon.Owner.Index
                    && target.Entity.Generation == weapon.Owner.Generation)
                {
                    continue;
                }

                // 敌我：中立不参战。
                if (!teams[i].Value.IsHostileTo(target.Team))
                {
                    continue;
                }

                // 死者不再被打。
                if (World.TryGet(target.Entity, out DeathState targetDeath) && targetDeath.IsDead)
                {
                    continue;
                }

                // 竖直方向：判定厚度（hitRadius）+ 目标高度的一半。
                if (MathF.Abs(origin.Y - target.Position.Y) > target.Height * 0.5f + hitRadius)
                {
                    continue;
                }

                // 水平方向：先做"射程 + 目标半径"的圆判定（宽相位）。
                float dx = target.Position.X - origin.X;
                float dz = target.Position.Z - origin.Z;
                float reach = range + target.Radius;
                float distanceSquared = dx * dx + dz * dz;
                if (distanceSquared > reach * reach)
                {
                    continue;
                }

                // 扇形角：重叠在攻击者身上的目标（距离 ≈ 0）直接算命中，避免除零且符合"贴身必中"。
                if (distanceSquared >= 1e-6f)
                {
                    float inverseDistance = 1f / MathF.Sqrt(distanceSquared);
                    float dot = (dx * inverseDistance) * direction.X + (dz * inverseDistance) * direction.Z;
                    if (dot < cosHalfArc)
                    {
                        continue;
                    }
                }

                _hits.Add(new HitRecord(
                    Entity.None,
                    weapon.Owner.Index,
                    weapon.Owner.Generation,
                    target.Entity,
                    target.Position,
                    damage,
                    critical,
                    contract.DamageType,
                    weapon.ContractSlot,
                    World.Commands.FlushCount,
                    critMultiplier,
                    effectSlot,
                    hitStopMs,
                    shakeIntensity));
            }

            // 一次挥击只结算一次：无论是否命中，都标记已结算并消费掉待结算标志，
            // 防止同一判定窗口内后续固定步重复出手（以及挥空后每步重试）。
            weapon.MeleeHitDone = true;
            state.MeleeCastPending = false;
        }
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
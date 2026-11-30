using System;
using System.Numerics;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Skills;

namespace Game.Actor;

/// <summary>
/// AI 意图源：把「看见敌人 → 转向它 → 扣住扳机」翻译成与玩家<u>完全同形</u>的 <see cref="InputIntent"/>。
/// <para>
/// <b>为什么怪物不开枪要写成一个意图源，而不是一个「怪物射击系统」</b>（这是本构型的全部要点）：
/// 技能的<u>消耗方</u>只有一个 —— <c>SkillCastSystem</c> 读 <see cref="ActorIntent"/> 决定这一帧放哪个槽。
/// 如果怪物走一条自己的「检测距离 → 直接 Cast」分支，那么玩家与怪物就是两条执行管线（红线 11），
/// 表现是「两边都能出子弹」，但冷却、法力、失败原因、夺舍后的接管全都会各自漂移。
/// 所以这里**只写意图**：<see cref="PressedMask"/>/<see cref="HeldMask"/> 与玩家键鼠写进去的是同一组位，
/// 之后发生的一切（门控、开火、命中、伤害）都在同一条链上。
/// </para>
/// <para>
/// <b>数值零硬编码</b>：射程/视野用 <see cref="StatId.AimRange"/>，反应延迟用
/// <see cref="StatId.AiReactionTime"/>，目标记忆用 <see cref="StatId.AiTargetMemory"/>，
/// 瞄准高度用 <see cref="StatId.AiAimHeight"/> —— 全部来自数值包（规则4）。
/// 本类里出现的常量只有「单位换算」与「Q16 定点表示法」这类结构性常数。
/// </para>
/// <para>
/// <b>它为什么是 Actoer 层的类而不是 Host 层的</b>：它只读 ECS 组件、只写一个值类型，
/// 不碰引擎输入/节点。放在这里，测试工程可以直接 new 它跑端到端用例（和玩家侧共用同一个 Rig）。
/// </para>
/// </summary>
public sealed class AiIntentSource : IIntentSource
{
    private readonly World _world;
    private readonly IActorStatReader _stats;

    /// <summary>
    /// 每个实体一份 AI 记忆（"盯了谁 / 盯了多久 / 还记多久"）。
    /// <para>为什么用 <see cref="Entity"/> 做键而不是槽位号：实体号含 generation（<c>operator==</c> 是按对比较），
    /// 同一槽位被复用成另一只怪时不会把上一只怪的扳机状态继承过来。</para>
    /// </summary>
    private readonly System.Collections.Generic.Dictionary<Entity, AiMemory> _memory =
        new System.Collections.Generic.Dictionary<Entity, AiMemory>();

    /// <summary>
    /// 构造。两个依赖都是**读取**：世界用于找目标与读自身位姿，数值读取器用于拿感知参数。
    /// </summary>
    public AiIntentSource(World world, IActorStatReader stats)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _stats = stats ?? throw new ArgumentNullException(nameof(stats));
    }

    /// <summary>本帧真正扣下扳机的实体数（调试/日志用；不参与判定）。</summary>
    public int FiringCount { get; private set; }

    /// <summary>本帧至少锁定过一个敌意目标的实体数（调试/日志用）。</summary>
    public int TargetingCount { get; private set; }

    /// <summary>累计「发现目标但还在反应延迟里」的次数（调试/日志用）。</summary>
    public int ReactionGateCount { get; private set; }

    /// <summary>一帧一结算：清零本帧统计（由 <c>ActorIntentSystem</c> 在开跑查询前调用）。</summary>
    public void BeginFrame()
    {
        FiringCount = 0;
        TargetingCount = 0;
    }

    /// <summary>
    /// 本帧时长（秒）。AI 的反应延迟与目标记忆都是**时间**量，必须按真实帧长累计。
    /// <para>
    /// 为什么由外部写入而不是在 <see cref="Poll"/> 里涨：一帧里 <see cref="Poll"/> 会被调用 N 次
    /// （每个 AI 实体一次，外加出生帧的补采），若在 Poll 里推进时间，10 只怪会让反应延迟缩短 10 倍。
    /// 写入口只有一个：<see cref="BeginFrame"/>（每帧由宿主/意图系统调一次）。
    /// </para>
    /// </summary>
    public float FrameSeconds { get; private set; }

    /// <summary>推进到下一帧：清零本帧统计并记住本帧时长（由 <c>ActorIntentSystem</c> 每帧调一次）。</summary>
    public void BeginFrame(float deltaTime)
    {
        FrameSeconds = deltaTime > 0f ? deltaTime : 0f;
        FiringCount = 0;
        TargetingCount = 0;
    }

    /// <summary>
    /// 采集某个实体的意图。<paramref name="actorId"/> 是实体号 **Index**（<see cref="IIntentSource"/> 的既有约定，
    /// 由 <c>ActorIntentSystem</c> 传 <c>Owner.Index</c>）。这里用 <see cref="Resolve"/> 把它补成带 generation 的
    /// <see cref="Entity"/>，作为记忆表的键。
    /// </summary>
    public InputIntent Poll(int actorId)
    {
        Entity self = Resolve(actorId);
        if (self.IsNone || !_world.TryGet<Transform3>(self, out Transform3 selfTransform)
            || !_world.TryGet<Team>(self, out Team selfTeam))
        {
            // 没有位姿/阵营的实体不产生意图（没有它就数不出距离，也不该开火）。
            return default;
        }

        // ── 感知参数全部来自数值包（无兜底字面量：缺包时 Read 返回 fallback，而 fallback 是"本实体不感知"）──
        if (!_stats.HasStats(self))
        {
            return default;
        }

        float sightRange = _stats.Read(self, StatId.AimRange, 0f);
        float reaction = _stats.Read(self, StatId.AiReactionTime, 0f);
        float memorySeconds = _stats.Read(self, StatId.AiTargetMemory, 0f);
        float aimHeight = _stats.Read(self, StatId.AiAimHeight, 0f);

        Entity target = FindNearestHostile(self, selfTeam.Value, selfTransform.Position, sightRange);
        if (target.IsNone)
        {
            // 看不见：给记忆一个宽限，过了才松扳机。0 秒 = 立刻松手（合法取值，不是"没配"）。
            if (!_memory.TryGetValue(self, out AiMemory lost))
            {
                return default;
            }
            lost.ForgetElapsed += FrameSeconds;
            if (lost.ForgetElapsed >= memorySeconds || memorySeconds <= 0f)
            {
                _memory.Remove(self);
                return default;
            }
            // 记忆期内继续朝"最后见到的那个点"扣扳机（预判射击），但不再更新锁定目标。
            // 该分支已保证 ForgetElapsed < memorySeconds，且 memorySeconds > 0 ⇒ 剩余恒为正，无需 clamp。
            lost.MemoryRemaining = memorySeconds - lost.ForgetElapsed;
            _memory[self] = lost;
            return Hold(lost.LastAim);
        }

        _world.TryGet<Transform3>(target, out Transform3 targetTransform);
        Vector3 aimPoint = targetTransform.Position + new Vector3(0f, aimHeight, 0f);
        Vector3 aimDirection = aimPoint - selfTransform.Position;
        float distanceSquared = aimDirection.LengthSquared();
        if (distanceSquared <= float.Epsilon)
        {
            // 完全重叠（刚生成的怪压在目标身上）：方向取自身朝向，避免归一化出 NaN。
            aimDirection = selfTransform.Rotation.LengthSquared() > float.Epsilon
                ? Vector3.Transform(Vector3.UnitZ, selfTransform.Rotation)
                : Vector3.UnitZ;
        }

        TargetingCount++;

        // 记忆：换了目标就重新计反应时间（"发现"是一个事件，不是每帧都重新发现）。
        AiMemory memory = _memory.TryGetValue(self, out AiMemory existing) && existing.Target == target
            ? existing
            : new AiMemory(target, 0f, aimPoint);
        memory.LockedElapsed += FrameSeconds;
        memory.ForgetElapsed = 0f;
        memory.MemoryRemaining = memorySeconds;
        memory.LastAim = aimPoint;
        _memory[self] = memory;

        if (memory.LockedElapsed < reaction)
        {
            // 已经看见、但还没反应过来：**瞄准了但不扣扳机**（这一帧是"转过头去看着你"）。
            ReactionGateCount++;
            return Aim(aimDirection);
        }

        FiringCount++;
        return Hold(aimDirection);
    }

    /// <summary>
    /// 目标消失/换人时清掉记忆（刷怪、死亡、夺舍切换时由宿主调用；不调也只是多留几条不再被读的条目）。
    /// </summary>
    public void Forget(Entity actor) => _memory.Remove(actor);

    /// <summary>
    /// 取某个实体的当前目标状态（供 <c>ActorIntentSystem</c> 同步进 <see cref="AiTarget"/> 组件）。
    /// <para>返回 <c>false</c> = 该实体当前没有目标（看不见且记忆已过期，或从未发现过）。</para>
    /// </summary>
    public bool TryGetTargetState(Entity self, out Entity target, out float memoryRemaining)
    {
        if (_memory.TryGetValue(self, out AiMemory memory))
        {
            target = memory.Target;
            memoryRemaining = memory.MemoryRemaining;
            return true;
        }
        target = Entity.None;
        memoryRemaining = 0f;
        return false;
    }

    /// <summary>清空全部记忆（换关卡/重开用）。</summary>
    public void Reset()
    {
        _memory.Clear();
        FiringCount = 0;
        TargetingCount = 0;
        ReactionGateCount = 0;
    }

    // ─────────────────────────────────────────────────────────────
    // 目标选择
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 找最近的敌意目标（水平面距离，忽略高度差）。
    /// <para>
    /// 为什么是"最近"而不是"优先打玩家"：目标选择是玩法策略，一旦写死"先打玩家"，
    /// 将来做召唤物/仇恨/嘲讽就要改这里。v1 用最近敌意，**判敌走 <see cref="TeamIdExtensions.IsHostileTo"/>**
    /// 这个唯一入口（不是 <c>a != b</c>），将来加友军阵营时这里不用改。
    /// </para>
    /// <para>
    /// 为什么排除自己：<c>IsHostileTo(self)</c> 对同阵营返回 false，自己天然被排除；
    /// 但仍显式判一次 —— 夺舍期间可能出现"自己对自己敌意"的脏数据。
    /// </para>
    /// </summary>
    private Entity FindNearestHostile(Entity self, TeamId selfTeam, Vector3 from, float sightRange)
    {
        if (sightRange <= 0f)
        {
            // 0 = 看得见自己脚下（等价于"不自瞄"）。这不是"没配"：配置检查由数值包用例兜住。
            return Entity.None;
        }

        float bestSquared = sightRange * sightRange;
        Entity best = Entity.None;

        Query targets = _world.Query<Team, Transform3, ActorIdentity>();
        targets.ForEach<Team, Transform3, ActorIdentity>((
            Span<Team> teams, Span<Transform3> transforms, Span<ActorIdentity> identities) =>
        {
            for (int i = 0; i < teams.Length; i++)
            {
                Entity candidate = identities[i].Owner;
                if (candidate == self)
                {
                    continue;
                }
                if (!selfTeam.IsHostileTo(teams[i].Value))
                {
                    continue;
                }
                Vector3 delta = transforms[i].Position - from;
                // 水平面距离：俯视角射击里"看见"只跟平面有关，高度差不该让瞄准变得更难。
                float planarSquared = delta.X * delta.X + delta.Z * delta.Z;
                if (planarSquared <= bestSquared)
                {
                    bestSquared = planarSquared;
                    best = candidate;
                }
            }
        });

        return best;
    }

    // ─────────────────────────────────────────────────────────────
    // 意图构造
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 只瞄准不开火：瞄准方向写进意图，但两个掩码都是 0（技能系统因此不会施放任何槽）。
    /// </summary>
    private static InputIntent Aim(Vector3 direction) =>
        new InputIntent(0u, 0u, ToFixed(direction.X), ToFixed(direction.Y), ToFixed(direction.Z));

    /// <summary>
    /// 瞄准 + 扣住左键：<see cref="SkillSlot.PrimaryAttack"/> 的按下位与保持位同时置起。
    /// <para>
    /// <b>为什么按下位也要置</b>：<c>IntentRules.NextRequestedSlot</c> 只看 <c>PressedMask</c>（边沿触发，
    /// 见该方法的注释：输入是"状态"不是"事件"，没放的槽下一帧继续生效）。只按 <c>HeldMask</c> 写会得到
    /// 一只"一直举着枪但一次都不开"的怪 —— 这类静默失效正是本任务要钉住的东西。
    /// </para>
    /// </summary>
    private static InputIntent Hold(Vector3 direction)
    {
        uint bit = InputIntent.MaskOf(SkillSlot.PrimaryAttack);
        return new InputIntent(bit, bit, ToFixed(direction.X), ToFixed(direction.Y), ToFixed(direction.Z));
    }

    /// <summary>意图里的方向是 Q16 定点（与 <c>PlayerInputIntentSource</c> 同一约定，组件里不放 float）。</summary>
    private static int ToFixed(float value) => (int)MathF.Round(value * FixedOne);

    /// <summary>Q16 的 1.0。</summary>
    private const int FixedOne = 1 << 16; // arch-ok: Q16 定点表示法，不是玩法数值

    /// <summary>
    /// acterId → 实体。意图接口只传 Index，而 <see cref="Entity"/> 的相等比较含 generation；
    /// 记忆表用 Entity 对，所以这里必须把 generation 补齐（<see cref="World.TryGetEntity"/>），
    /// 否则会得到"记了却查不到"的过期号 —— 症状是 AI 永远不开火且不报错。
    /// </summary>
    private Entity Resolve(int actorIndex) =>
        _world.TryGetEntity(actorIndex, out Entity entity) ? entity : Entity.None;

    /// <summary>每个实体一份 AI 记忆（值类型，字典里更新不额外分配）。</summary>
    private struct AiMemory
    {
        public AiMemory(Entity target, float lockedElapsed, Vector3 lastAim)
        {
            Target = target;
            LockedElapsed = lockedElapsed;
            ForgetElapsed = 0f;
            MemoryRemaining = 0f;
            LastAim = lastAim;
        }

        /// <summary>当前锁定的目标（换人即重新计反应时间）。</summary>
        public Entity Target;

        /// <summary>已锁定多少秒（与 <see cref="StatId.AiReactionTime"/> 比）。</summary>
        public float LockedElapsed;

        /// <summary>看不见目标已多少秒（与 <see cref="StatId.AiTargetMemory"/> 比）。</summary>
        public float ForgetElapsed;

        /// <summary>目标记忆剩余秒数（写进 AiTarget 组件）。</summary>
        public float MemoryRemaining;

        /// <summary>最后一次看见的瞄准点（记忆期内朝它预判射击）。</summary>
        public Vector3 LastAim;
    }
}

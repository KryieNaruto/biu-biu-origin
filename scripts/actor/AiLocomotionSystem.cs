using System;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Actor;

/// <summary>
/// AI 移动包（<c>move_standard</c>）：把 <see cref="AiTarget"/> 翻译成 <see cref="MoveIntent"/>。
/// <para>
/// <b>为什么这是系统的第三层</b>：感知（看见谁、盯了多久）在 <see cref="AiIntentSource"/>；
/// 目标（这一帧认谁）由 <c>ActorIntentSystem</c> 落成 <see cref="AiTarget"/> 组件；
/// 本系统<u>只读目标</u>，决定"往哪走、走多快"。
/// 如果移动为了知道往哪走而<u>自己重新索敌</u>，同一概念就有两个感知源 —— 反应延迟、
/// 目标记忆、视野会在两边各算一遍，迟早漂移。移动侧的唯一读取口是组件，不是 AiIntentSource。
/// </para>
/// <para>
/// <b>为什么 v1 是直线追击 + 撞墙滑行</b>：TileCollisionSystem 已把"撞墙"变成沿墙滑动，
/// 直线追击在开阔房间里手感就是追着玩家跑。等实测出现"绕柱子卡死"再上寻路 ——
/// 现在就做寻路属于为一个还没出现的问题预先付复杂度。
/// </para>
/// <para>
/// <b>为什么不是 O(n²)</b>：分离需要邻域，但每帧只把「AI 实体的位置」预收集一次到复用数组，
/// 之后每个 AI 只扫这个小数组；容量不足时倍增（构造期预分配、稳态零分配），
/// 不为每只怪重新遍历一遍全世界。
/// </para>
/// <para>
/// <b>执行阶段</b>：<see cref="UpdateGroup.FixedUpdate"/>，且排在 <see cref="MoveAimSystem"/> 之前 ——
/// 本系统产出的意图必须在本固定步内立刻被解析成 <see cref="Velocity"/>（与玩家同一条链）。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(MoveAimSystem))]
[Module("move_standard")]
public sealed class AiLocomotionSystem : SystemBase,
    ISpanAction<AiTarget, MoveIntent, Transform3>,
    ISpanAction<AiTarget, Transform3>
{
    /// <summary>邻域位置表的预分配容量（内存参数，不是玩法数值）。</summary>
    private const int InitialNeighborCapacity = 64; // arch-ok: 缓冲区预分配容量（内存/性能参数），不是玩法数值

    private readonly IActorStatReader _stats;

    private Query _query = null!;
    private Query _neighborQuery = null!;

    private readonly ISpanAction<AiTarget, MoveIntent, Transform3> _mainAction;
    private readonly ISpanAction<AiTarget, Transform3> _neighborAction;

    // 复用缓冲：本帧所有 AI 实体的位置（分离用）。稳态只写不分配。
    private Vector3[] _neighborPositions = new Vector3[InitialNeighborCapacity];
    private Entity[] _neighborOwners = new Entity[InitialNeighborCapacity];
    private int _neighborCount;

    /// <summary>构造。</summary>
    /// <param name="stats">数值读取器（追击距离 / 分离半径都来自数值包）。</param>
    public AiLocomotionSystem(IActorStatReader stats)
    {
        _stats = stats ?? throw new ArgumentNullException(nameof(stats));
        _mainAction = this;
        _neighborAction = this;
    }

    /// <summary>本帧写入了<u>非零</u>意图的 AI 数（调试/性能面板用）。</summary>
    public int DrivenCount { get; private set; }

    /// <inheritdoc />
    public override string Name => "AiLocomotion";

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        // 目标 + 意图 + 位置：三者齐了才可能"朝目标走"。
        _query = World.Query<AiTarget, MoveIntent, Transform3>();
        // 邻域只关心「哪些 AI 在哪」；筛选（Control == Ai）在遍历里做，因为这不是查询能表达的字段条件。
        _neighborQuery = World.Query<AiTarget, Transform3>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _ = deltaTime;
        DrivenCount = 0;
        CollectNeighbors();
        _query.ForEach<AiTarget, MoveIntent, Transform3>(in _mainAction);
    }

    /// <summary>预收集本帧所有存活 AI 实体的位置（一次遍历，之后每个 AI 只扫这个小数组）。</summary>
    private void CollectNeighbors()
    {
        _neighborCount = 0;
        _neighborQuery.ForEach<AiTarget, Transform3>(in _neighborAction);
    }

    void ISpanAction<AiTarget, Transform3>.Execute(
        Span<AiTarget> targets,
        Span<Transform3> transforms,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            Entity entity = targets[i].Owner;
            if (!World.TryGet<ActorIdentity>(entity, out ActorIdentity identity)
                || identity.Control != ControlScheme.Ai)
            {
                continue;
            }
            if (World.TryGet<DeathState>(entity, out DeathState death) && death.IsDead)
            {
                continue;
            }

            if (_neighborCount == _neighborPositions.Length)
            {
                GrowNeighbors();
            }
            _neighborPositions[_neighborCount] = transforms[i].Position;
            _neighborOwners[_neighborCount] = entity;
            _neighborCount++;
        }
    }

    /// <summary>容量不足时倍增（稳态不再分配）。</summary>
    private void GrowNeighbors()
    {
        int grown = _neighborPositions.Length * 2; // arch-ok: 容量倍增系数（内存参数），不是玩法数值
        Array.Resize(ref _neighborPositions, grown);
        Array.Resize(ref _neighborOwners, grown);
    }

    void ISpanAction<AiTarget, MoveIntent, Transform3>.Execute(
        Span<AiTarget> targets,
        Span<MoveIntent> moves,
        Span<Transform3> transforms,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            Entity self = targets[i].Owner;
            // 只驱动 AI：玩家的 MoveIntent 归 ScreenMoveIntentSystem，两个写入方会互相覆盖。
            if (!World.TryGet<ActorIdentity>(self, out ActorIdentity identity)
                || identity.Control != ControlScheme.Ai)
            {
                continue;
            }

            // 已死的自己不再移动（尸体交给回收链）。
            if (World.TryGet<DeathState>(self, out DeathState selfDeath) && selfDeath.IsDead)
            {
                Stop(ref moves[i]);
                continue;
            }

            Entity target = targets[i].Target;
            if (target.IsNone)
            {
                // 没目标 = 站住。必须显式写零：MoveIntent 是跨帧保留的值，不清会"松手后一直往原方向跑"。
                Stop(ref moves[i]);
                continue;
            }

            if (!World.TryGet<Transform3>(target, out Transform3 targetTransform))
            {
                Stop(ref moves[i]);
                continue;
            }
            if (World.TryGet<DeathState>(target, out DeathState targetDeath) && targetDeath.IsDead)
            {
                Stop(ref moves[i]);
                continue;
            }

            Vector3 selfPosition = transforms[i].Position;
            // 水平面距离：俯视角追击只在地面平面内，高度差不该让怪往天上/地下走。
            // 先算 delta（Y 归零），后面追击方向直接用这个 delta 作为单位方向。
            Vector3 delta = targetTransform.Position - selfPosition;
            delta.Y = 0f;
            float distance = MathF.Sqrt((delta.X * delta.X) + (delta.Z * delta.Z));

            float preferredRange = _stats.Read(self, StatId.PreferredRange, 0f);
            float separationRadius = _stats.Read(self, StatId.SeparationRadius, 0f);

            // 径向：dist > preferred 接近（越接近越慢）、< preferred 后退、== preferred 站住。
            // 除以 dist 把"还差多远"压成 0..1 的强度，于是接近过程是减速的，不会贴脸后又猛地刹住。
            Vector3 wish = Vector3.Zero;
            if (distance > 0f)
            {
                float radial = (distance - preferredRange) / distance;
                radial = radial > 1f ? 1f : (radial < -1f ? -1f : radial);
                wish += (delta / distance) * radial;
            }

            // 群体分离：只叠加 sepRadius 内的 AI 邻域，按"越近推得越狠"线性衰减。
            if (separationRadius > 0f)
            {
                for (int j = 0; j < _neighborCount; j++)
                {
                    if (_neighborOwners[j] == self)
                    {
                        continue;
                    }

                    Vector3 away = selfPosition - _neighborPositions[j];
                    away.Y = 0f;
                    float peerDistance = MathF.Sqrt((away.X * away.X) + (away.Z * away.Z));
                    if (peerDistance <= 0f || peerDistance >= separationRadius)
                    {
                        continue;
                    }
                    wish += (away / peerDistance) * (1f - (peerDistance / separationRadius));
                }
            }

            float length = wish.Length();
            if (length <= 0f)
            {
                Stop(ref moves[i]);
                continue;
            }

            moves[i].Velocity = wish / length;
            moves[i].Magnitude = length > 1f ? 1f : length;
            DrivenCount++;
        }
    }

    /// <summary>写出"本帧不走"的意图。</summary>
    private static void Stop(ref MoveIntent move)
    {
        move.Velocity = Vector3.Zero;
        move.Magnitude = 0f;
    }
}
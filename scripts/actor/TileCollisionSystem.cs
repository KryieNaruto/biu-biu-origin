using System;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using NVector3 = System.Numerics.Vector3;

namespace Game.Actor;

/// <summary>
/// 墙体阻挡系统：把<b>已经走进不可走格</b>的人物按轴回滚 / 沿墙滑动 / 卡墙时挪回最近可走格。
/// <para>
/// <b>为什么在 <see cref="UpdateGroup.FixedUpdate"/> 且在 <see cref="MovementSystem"/> 之后</b>：
/// 位移是固定步长积分（可确定性回放），必须先让 <see cref="MovementSystem"/> 把速度积分成新位置，
/// 本系统才知道「这一步最终落点」在哪。若放在它之前，看到的是上一帧的位置，永远慢一步 ——
/// 症状是人物先穿进墙里一帧、下一帧才被拉回，表现为抖动而不是阻挡。
/// </para>
/// <para>
/// <b>为什么不用 Godot 物理</b>：地图是 ECS 实体（<see cref="MapTileSpawnSystem"/> 摊出来的格），
/// 不是 <c>CollisionShape3D</c>。物理引擎看不见这些格子，给它加碰撞体等于再造一份地图真源。
/// 阻挡的判据必须与「什么格能走」同源（<see cref="MapCells.IsWalkable"/>），所以直接查网格索引。
/// </para>
/// <para>
/// <b>为什么从速度反推「移动前位置」而不是加一个 PreviousPosition 组件</b>：
/// 位置只有 <see cref="Transform3"/> 一个真源，积分规则也只有 <c>Position += Velocity * dt</c> 一条；
/// 再存一份「上一帧位置」就是第二个真源（红线 11 同形），一旦有人改写位置而忘了同步它，
/// 回滚就会退回错误的位置，且编译、日志都发现不了。<c>pos - vel*dt</c> 与积分公式互逆，零额外状态。
/// </para>
/// <para>
/// <b>为什么一个实体可以「被阻挡」多次却只算一次</b>：<see cref="BlockedCount"/> 是本帧被回滚/挪动的
/// 实体数（诊断读数），每个实体最多 +1，用于自检时回答「这一帧到底有没有人撞墙」。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(MovementSystem))]
public sealed class TileCollisionSystem : SystemBase, ISpanAction<Transform3, Velocity, Hurtbox>
{
    /// <summary>
    /// 卡在墙里时向外找可走格的最大切比雪夫半径（格）。
    /// <para>这是<b>容错搜索半径</b>（人物被击退/瞬移进了墙），不是玩法数值：24 格足以覆盖任何图。
    /// </para>
    /// </summary>
    private const int StuckSearchRadius = 24; // arch-ok: 容错搜索半径（不是玩法数值）

    private readonly MapTileSpawnSystem _grid;
    private readonly float _cellMeters;

    private Query _query = null!;
    private float _deltaTime;

    /// <summary>接口视图（自身）：避免 <c>in this</c> 把 class 装箱成只读副本。</summary>
    private readonly ISpanAction<Transform3, Velocity, Hurtbox> _action;

    /// <summary>本帧被判定为撞墙并回滚/挪动的实体数（诊断用）。</summary>
    public int BlockedCount { get; private set; }

    /// <summary>
    /// 构造。
    /// </summary>
    /// <param name="grid">地图网格索引（提供「是否可走」与「最近可走格」查询）。</param>
    /// <param name="cellMeters">每格边长（米）；必须为正数（非正/NaN 会让格坐标退化且不报错，在入口硬拦）。</param>
    /// <exception cref="ArgumentNullException"><paramref name="grid"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
    public TileCollisionSystem(MapTileSpawnSystem grid, float cellMeters)
    {
        _grid = grid ?? throw new ArgumentNullException(nameof(grid));
        if (cellMeters <= 0f || float.IsNaN(cellMeters))
        {
            throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
        }
        _cellMeters = cellMeters;
        _action = this;
    }

    /// <inheritdoc />
    public override string Name => "TileCollision";

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        _query = World.Query<Transform3, Velocity, Hurtbox>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        // dt 由内核经 OnExecute 给，回调签名不带它 —— 存进字段供 span 循环读取（同 MovementSystem）。
        _deltaTime = deltaTime;
        BlockedCount = 0;
        if (deltaTime <= 0f)
        {
            return;
        }
        _query.ForEach<Transform3, Velocity, Hurtbox>(in _action);
    }

    void ISpanAction<Transform3, Velocity, Hurtbox>.Execute(
        Span<Transform3> transforms, Span<Velocity> velocities, Span<Hurtbox> hurtboxes, int count)
    {
        float dt = _deltaTime;
        float cell = _cellMeters;

        for (int i = 0; i < count; i++)
        {
            // 只有「能挨打」的实体参与阻挡。子弹同样带 Hurtbox，但没有 IncomingDamage ——
            // 它必须能飞出枪口、飞出房间，不能被钉在原地（那是静默失效）。
            Entity entity = hurtboxes[i].Owner;
            if (!World.Has<IncomingDamage>(entity))
            {
                continue;
            }

            NVector3 pos = transforms[i].Position;
            NVector3 vel = velocities[i].Linear;

            int cx = (int)MathF.Floor(pos.X / cell);
            int cz = (int)MathF.Floor(pos.Z / cell);
            if (_grid.IsWalkable(cx, cz))
            {
                // 当前就在可走格：本系统无事可做。阻挡是在「走进不可走格之后」才介入的，
                // 不做事前预测，避免与 MovementSystem 的积分规则各说一套。
                continue;
            }

            // MovementSystem 已把位置积分过，用速度反推移动前的位置（与积分公式互逆，零额外状态）。
            float oldX = pos.X - (vel.X * dt);
            float oldZ = pos.Z - (vel.Z * dt);
            int ox = (int)MathF.Floor(oldX / cell);
            int oz = (int)MathF.Floor(oldZ / cell);

            bool xOk = _grid.IsWalkable(ox, cz);
            bool zOk = _grid.IsWalkable(cx, oz);

            if (xOk && zOk)
            {
                // 斜着撞墙角：两轴单独回滚都能落在可走格，按「速度分量更大」的那一轴回滚
                // （回滚 = 该轴位置退回 + 该轴速度清零），另一轴保持前进。
                if (MathF.Abs(vel.X) >= MathF.Abs(vel.Z))
                {
                    pos.X = oldX;
                    vel.X = 0f;
                }
                else
                {
                    pos.Z = oldZ;
                    vel.Z = 0f;
                }
            }
            else if (xOk)
            {
                // 只有 X 轴能走：回滚 X（并清掉它的速度分量），沿 Z 继续。
                pos.X = oldX;
                vel.X = 0f;
            }
            else if (zOk)
            {
                pos.Z = oldZ;
                vel.Z = 0f;
            }
            else
            {
                // 两轴都撞：整体回滚。
                pos.X = oldX;
                pos.Z = oldZ;
                vel.X = 0f;
                vel.Z = 0f;
            }

            // 回滚后仍不在可走格（例如被击退 / 瞬移直接落进墙里）：挪到最近的可走格，
            // 否则它之后每一轴都撞墙，会永远锁死在原地。
            int revertedX = (int)MathF.Floor(pos.X / cell);
            int revertedZ = (int)MathF.Floor(pos.Z / cell);
            if (!_grid.IsWalkable(revertedX, revertedZ)
                && _grid.TryFindNearestWalkable(revertedX, revertedZ, StuckSearchRadius, out int nx, out int nz))
            {
                pos = TileGridSpace.Center(nx, nz, cell);
            }

            transforms[i].Position = pos;
            velocities[i].Linear = vel;
            BlockedCount++;
        }
    }
}
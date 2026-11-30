using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 把一张 <see cref="DungeonMap"/> 摊成 ECS 实体：每个可走格一个实体，带
/// <see cref="MapCell"/> 与 <see cref="Transform3"/>（位置 = 格中心）。
/// <para>
/// <b>为什么换图要先销毁旧实体</b>：地图是「整张快照」，不是增量。旧图残留的格子会在新图里
/// 变成幽灵实体（明明没格子却有碰撞/渲染/寻路节点），且外观看不出错——静默错误。
/// 因此每次 <see cref="Load"/> 都把「当前所有 <see cref="MapCell"/> 实体」整体换掉。
/// </para>
/// <para>
/// <b>为什么所有创建/销毁都走 <c>World.Commands</c>（J5）</b>：本系统会在遍历自己的查询时
/// 决定销毁，又在同一帧生成新实体。直接 <c>World.Create/Destroy</c> 会让正在遍历的 chunk 数组失效，
/// 内核会用 <c>EnterIteration</c> 守卫把这种误用变成异常。命令缓冲把它们排到帧末统一落地，
/// 「换一整张图」于是是一次原子操作。
/// </para>
/// <para>
/// <b>为什么用 <see cref="MapCell.Owner"/> 取实体号，而不是另存一份列表</b>：
/// 实体号是内核在创建时写进 <see cref="IdentityAttribute"/> 字段的唯一权威。
/// 另存一份「我创建过哪些实体」就等于造了第二个真源，回收号、外部销毁之后立刻对不上——
/// 而 <c>Owner</c> 永远与「这个组件当前挂在哪个实体上」一致。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
public sealed class MapTileSpawnSystem : SystemBase
{
    private readonly float _cellMeters;
    private readonly List<MapCell> _buffer = new();
    private readonly List<Entity> _entities = new();

    private Query _query = null!;
    private ISpanAction<MapCell> _collector = null!;

    private DungeonMap _map;
    private bool _pending;

    /// <summary>地图版本号：每次 <see cref="Load"/> 加 1（从 0 起）。</summary>
    public int Version { get; private set; }

    /// <summary>最近一次换图生成的实体数（诊断）。</summary>
    public int SpawnedCount { get; private set; }

    /// <summary>最近一次换图销毁的旧实体数（诊断）。</summary>
    public int DestroyedCount { get; private set; }

    /// <summary>是否还有一张尚未摊成实体的地图（换图后为 true，执行一帧后变 false）。</summary>
    public bool HasPendingMap => _pending;

    /// <summary>
    /// 构造。
    /// </summary>
    /// <param name="cellMeters">每格边长（米）；必须为正数（非正/NaN 会让所有坐标退化且不报错，在入口硬拦）。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
    public MapTileSpawnSystem(float cellMeters)
    {
        if (cellMeters <= 0f || float.IsNaN(cellMeters))
        {
            throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
        }
        _cellMeters = cellMeters;
    }

    /// <summary>
    /// 装载一张新地图（只记快照并置待处理标志，真正的实体变更发生在下一帧 <c>OnExecute</c>）。
    /// <para><see cref="DungeonMap"/> 是 readonly struct，赋值只是复制各数组引用，不做深拷贝。</para>
    /// </summary>
    /// <param name="map">新地图。</param>
    public void Load(in DungeonMap map)
    {
        _map = map;
        _pending = true;
        Version++;
    }

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        _query = World.Query<MapCell>();
        // 收集器只建一次：每帧换图时用它把现存格子的实体号抄进 _entities，避免每次 new lambda。
        _collector = new EntityCollector(_entities);
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        // 没有新图就什么都不做：重复生成会让实体数逐帧翻倍（幽灵格子）。
        if (!_pending)
        {
            return;
        }
        _pending = false;

        // 先收集旧实体再销毁：遍历期间不能改结构，所以顺序必须是「抄号 → 入队销毁 → 清空」。
        _entities.Clear();
        _query.ForEach(in _collector);
        DestroyedCount = _entities.Count;
        for (int i = 0; i < _entities.Count; i++)
        {
            World.Commands.Destroy(_entities[i]);
        }
        _entities.Clear();

        MapCells.Collect(in _map, _buffer);
        SpawnedCount = _buffer.Count;
        for (int i = 0; i < _buffer.Count; i++)
        {
            MapCell cell = _buffer[i];
            Entity entity = World.Commands.Create(in cell);
            var transform = new Transform3
            {
                Position = TileGridSpace.Center(cell.X, cell.Z, _cellMeters),
                Rotation = Quaternion.Identity,
                Scale = Vector3.One,
            };
            // Create 命令写在 Set 之前，帧末按写入顺序执行：Set 落地时实体已活。
            World.Commands.Set(entity, in transform);
        }
    }

    /// <summary>把 <see cref="MapCell.Owner"/> 批量抄进外部列表的零分配收集器。</summary>
    private sealed class EntityCollector : ISpanAction<MapCell>
    {
        private readonly List<Entity> _output;

        public EntityCollector(List<Entity> output)
        {
            _output = output;
        }

        public void Execute(Span<MapCell> cells, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _output.Add(cells[i].Owner);
            }
        }
    }
}
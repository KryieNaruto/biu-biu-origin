using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 把一张 <see cref="DungeonMap"/> 摊成 ECS 实体：每个可走格一个实体，带
/// <see cref="MapCell"/> 与 <see cref="Transform3"/>（位置 = 格中心）。
/// <para>
/// 每格实体现在还带 <see cref="TileStyle"/>，样式由 <c>tile_catalog</c> 预设决定，视图只读组件。
/// </para>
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
    private readonly TileCatalog _catalog;
    private readonly ITilePalette? _palette;
    private readonly List<MapCell> _buffer = new();
    private readonly List<Entity> _entities = new();

    /// <summary>
    /// 「格坐标 → 实体句柄」的稠密索引（下标 = <c>z * _width + x</c>；没有实体的格子存 <see cref="Entity.None"/>）。
    /// <para>
    /// 换图时整体重建；句柄是 <see cref="World.Commands.Create"/> 返回的**预留句柄**，帧末落地后才 <c>IsAlive</c>。
    /// 查询方法一律先 <c>IsAlive</c> 再读组件，所以「预留但还没落地」和「已销毁」都会被正确判为查不到。
    /// </para>
    /// </summary>
    private Entity[] _cellEntities = Array.Empty<Entity>();

    /// <summary>索引的宽（= 最近一次装载地图的 <see cref="DungeonMap.Width"/>）。</summary>
    private int _width;

    /// <summary>索引的高（= 最近一次装载地图的 <see cref="DungeonMap.Height"/>）。</summary>
    private int _height;

    private Query _query = null!;
    private ISpanAction<MapCell> _collector = null!;

    private DungeonMap _map;
    private bool _pending;

    /// <summary>地图版本号：每次 <see cref="Load"/> 加 1（从 0 起）。</summary>
    public int Version { get; private set; }

    /// <summary>最近一次换图生成的实体数（诊断）。</summary>
    public int SpawnedCount { get; private set; }

    /// <summary>
    /// 最近一次换图**实际下发 <see cref="TileStyle"/> 的格子数**（= 视图会画出的方块数）。
    /// <para>
    /// 与 <see cref="SpawnedCount"/> 一般不等：墙只画贴着房间的那一圈，深处的填充墙
    /// 仍然生成实体（碰撞/寻路需要），但不带 <see cref="TileStyle"/>，于是 3D 那边自然不铺方块，
    /// 与 2D 地图「只画墙圈、深处露黑底」的口径一致。
    /// </para>
    /// </summary>
    public int StyledCount { get; private set; }

    /// <summary>最近一次换图销毁的旧实体数（诊断）。</summary>
    public int DestroyedCount { get; private set; }

    /// <summary>是否还有一张尚未摊成实体的地图（换图后为 true，执行一帧后变 false）。</summary>
    public bool HasPendingMap => _pending;

    /// <summary>
    /// 构造。
    /// </summary>
    /// <param name="cellMeters">每格边长（米）；必须为正数（非正/NaN 会让所有坐标退化且不报错，在入口硬拦）。</param>
    /// <param name="catalog">地块样式预设；null = 空表（每格回退 <see cref="TileStyleDefaults"/>）。</param>
    /// <param name="palette">颜色注入（由宿主提供 2D 同款配色）；null = 用 <paramref name="catalog"/> 的色块桩（旧行为）。</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
    public MapTileSpawnSystem(float cellMeters, TileCatalog? catalog = null, ITilePalette? palette = null)
    {
        if (cellMeters <= 0f || float.IsNaN(cellMeters))
        {
            throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
        }
        _cellMeters = cellMeters;
        _catalog = catalog ?? new TileCatalog();
        _palette = palette;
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
        StyledCount = 0;
        for (int i = 0; i < _entities.Count; i++)
        {
            World.Commands.Destroy(_entities[i]);
        }
        _entities.Clear();

        MapCells.Collect(in _map, _buffer);
        SpawnedCount = _buffer.Count;

        // 换图 = 整张索引一起换：尺寸按新图重建，先全部填 None，再由下面创建循环填真实句柄。
        RebuildIndex();

        for (int i = 0; i < _buffer.Count; i++)
        {
            MapCell cell = _buffer[i];
            Entity entity = World.Commands.Create(in cell);
            // 句柄是预留的（帧末才落地），但「哪个格对应哪个实体」此刻已经确定，直接写索引是对的。
            _cellEntities[(cell.Z * _width) + cell.X] = entity;
            var transform = new Transform3
            {
                Position = TileGridSpace.Center(cell.X, cell.Z, _cellMeters),
                Rotation = Quaternion.Identity,
                Scale = Vector3.One,
            };
            // Create 命令写在 Set 之前，帧末按写入顺序执行：Set 落地时实体已活。
            World.Commands.Set(entity, in transform);

            // 实体照建、Transform 照设（碰撞/寻路仍需要这些格子），只是不铺方块。
            // 深处的填充墙在 2D 地图里不画、露出黑底，3D 必须一致地不画。
            if (!ShouldRender(in cell))
            {
                continue;
            }

            World.Commands.Set(entity, ResolveStyle(in cell));
            StyledCount++;
        }
    }

    /// <summary>按当前 <see cref="_map"/> 的尺寸重建 <see cref="_cellEntities"/> 并全部置为 <see cref="Entity.None"/>。</summary>
    private void RebuildIndex()
    {
        _width = _map.Width;
        _height = _map.Height;
        int count = _width * _height;
        if (count < 0)
        {
            // 宽度/高度为负在合法图里不可能出现（IsValid 拦过）；防御一下避免 new 抛奇怪的异常。
            count = 0;
        }

        if (_cellEntities.Length != count)
        {
            _cellEntities = new Entity[count];
        }

        for (int i = 0; i < _cellEntities.Length; i++)
        {
            _cellEntities[i] = Entity.None;
        }
    }

    /// <summary>该格是否需要 3D 方块：墙只画贴着房间的那一圈，深处填充墙留给黑色虚空。</summary>
    private bool ShouldRender(in MapCell cell)
        => cell.Kind != DungeonCellKind.Wall || _map.IsWallRing(cell.X, cell.Z);

    /// <summary>
    /// 按预设为格子挑一个样式；没有规则命中时回退 <see cref="TileStyleDefaults"/>。
    /// <para>
    /// 拾取完全由 <c>(seed, x, z)</c> 决定：同一张图 + 同一份预设逐格稳定，且与遍历顺序无关。
    /// </para>
    /// <para>
    /// <b>颜色取值优先级</b>：注入的 <see cref="_palette"/>（与 2D 同款配色）&gt; 预设命中模型的
    /// <c>ColorRgba</c> &gt; <see cref="TileStyleDefaults"/>。高度与 <c>Sunken</c> 与颜色无关，
    /// 仍按模型 / 默认口径取 —— 换颜色不改方块的几何形状。
    /// </para>
    /// </summary>
    private TileStyle ResolveStyle(in MapCell cell)
    {
        RoomCategory category = CategoryOf(cell.RoomSlot);

        int totalWeight = 0;
        for (int i = 0; i < _catalog.Rules.Count; i++)
        {
            TileRule rule = _catalog.Rules[i];
            if (rule.CellKind == cell.Kind && rule.Matches(category))
            {
                totalWeight += WeightOf(rule.Weight);
            }
        }

        if (totalWeight > 0)
        {
            uint primary = Hash(_map.Seed, cell.X, cell.Z);
            int pick = (int)(primary % (uint)totalWeight);
            int running = 0;
            for (int i = 0; i < _catalog.Rules.Count; i++)
            {
                TileRule rule = _catalog.Rules[i];
                if (rule.CellKind != cell.Kind || !rule.Matches(category))
                {
                    continue;
                }
                running += WeightOf(rule.Weight);
                if (pick < running)
                {
                    // 第二把盐让「规则选择」与「模型选择」互不相关，避免两者凑出周期性。
                    TileModelEntry? model = PickModel(rule, Hash(_map.Seed ^ 0x5F3759DF, cell.Z, cell.X)); // arch-ok: 哈希盐常量（非玩法数值）
                    if (model is not null)
                    {
                        return new TileStyle
                        {
                            // 颜色优先走注入的调色板；没有调色板才用预设的色块桩（旧行为）。
                            ColorRgba = _palette is not null
                                ? _palette.RgbaFor(cell.Kind, cell.RoomSlot >= 0, category, cell.X, cell.Z)
                                : model.ColorRgba,
                            HeightMeters = model.HeightRatio * _cellMeters,
                            Sunken = model.Sunken,
                        };
                    }
                    break;
                }
            }
        }

        return new TileStyle
        {
            ColorRgba = _palette is not null
                ? _palette.RgbaFor(cell.Kind, cell.RoomSlot >= 0, category, cell.X, cell.Z)
                : TileStyleDefaults.RgbaFor(cell.Kind),
            HeightMeters = TileStyleDefaults.HeightRatioFor(cell.Kind) * _cellMeters,
            Sunken = TileStyleDefaults.SunkenFor(cell.Kind),
        };
    }

    /// <summary>在一条规则的模型组里按权重挑一个（权重 &lt;= 0 视作 1）；没有可用条目返回 null。</summary>
    private static TileModelEntry? PickModel(TileRule rule, uint seed)
    {
        int totalWeight = 0;
        for (int i = 0; i < rule.Models.Length; i++)
        {
            if (rule.Models[i].Available)
            {
                totalWeight += WeightOf(rule.Models[i].Weight);
            }
        }
        if (totalWeight <= 0)
        {
            return null;
        }

        int pick = (int)(seed % (uint)totalWeight);
        int running = 0;
        for (int i = 0; i < rule.Models.Length; i++)
        {
            TileModelEntry model = rule.Models[i];
            if (!model.Available)
            {
                continue;
            }
            running += WeightOf(model.Weight);
            if (pick < running)
            {
                return model;
            }
        }

        return null;
    }

    /// <summary>权重规范化：非正一律视作 1（避免「总权重为 0」把轮盘卡死）。</summary>
    private static int WeightOf(int weight) => weight > 0 ? weight : 1;

    /// <summary>
    /// 房间槽位 → 房型；槽位越界或没有布局时返回 <see cref="RoomCategory.Undecided"/>。
    /// </summary>
    private RoomCategory CategoryOf(int roomSlot)
    {
        RoomPlan[]? rooms = _map.Layout.Rooms;
        if (rooms is null || roomSlot < 0 || roomSlot >= rooms.Length)
        {
            return RoomCategory.Undecided;
        }
        return rooms[roomSlot].Category;
    }

    /// <summary>
    /// 与平台无关的纯整数混合：同一 <paramref name="seed"/>/<paramref name="x"/>/<paramref name="z"/>
    /// 恒得同一值，且不依赖任何运行时哈希随机化。
    /// </summary>
    private static uint Hash(int seed, int x, int z)
    {
        unchecked
        {
            // arch-ok: 整数哈希混合常数（非玩法数值）
            uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)x * 0x85EBCA77u) ^ ((uint)z * 0xC2B2AE3Du);
            h ^= h >> 15;
            h *= 0x2C1B3C6Du; // arch-ok: 整数哈希混合常数（非玩法数值）
            h ^= h >> 12;
            return h;
        }
    }

    /// <summary>
    /// 按格坐标取该格的类型。
    /// <para>越界、该格没有实体、或实体已死（换图后旧句柄失效）都返回 false，<paramref name="kind"/> 为 default。</para>
    /// </summary>
    /// <param name="x">地图列。</param>
    /// <param name="z">地图行。</param>
    /// <param name="kind">命中的格类型；查不到为 default（<see cref="DungeonCellKind.OutOfGrid"/>）。</param>
    /// <returns>是否查到一格活着的格子。</returns>
    public bool TryGetCellKind(int x, int z, out DungeonCellKind kind)
    {
        kind = default;
        if (x < 0 || z < 0 || x >= _width || z >= _height)
        {
            return false;
        }

        Entity entity = _cellEntities[(z * _width) + x];
        if (entity.IsNone || !World.IsAlive(entity))
        {
            return false;
        }

        if (!World.TryGet(entity, out MapCell cell))
        {
            return false;
        }

        kind = cell.Kind;
        return true;
    }

    /// <summary>该格是否可通行（先查到活格子，再按 <see cref="MapCells.IsWalkable"/> 判定）。越界一律 false。</summary>
    /// <param name="x">地图列。</param>
    /// <param name="z">地图行。</param>
    /// <returns>可通行返回 true；否则 false。</returns>
    public bool IsWalkable(int x, int z)
        => TryGetCellKind(x, z, out DungeonCellKind kind) && MapCells.IsWalkable(kind);

    /// <summary>
    /// 从 <paramref name="x"/>/<paramref name="z"/> 出发，按<b>切比雪夫半径</b>逐环找第一个可走格。
    /// <para>
    /// 半径 0 先查自身；每环按 <c>z</c> 再 <c>x</c> 升序扫描，第一个命中的就是结果 —— 因此同一张图 + 同一个起点
    /// 永远返回同一格（确定性）。找不到或半径非法时返回 false 且 <paramref name="outX"/>/<paramref name="outZ"/> 置 -1。
    /// </para>
    /// </summary>
    /// <param name="x">起点列。</param>
    /// <param name="z">起点行。</param>
    /// <param name="maxRadius">最大搜索半径（切比雪夫，格）。为负返回 false。</param>
    /// <param name="outX">命中的列；找不到为 -1。</param>
    /// <param name="outZ">命中的行；找不到为 -1。</param>
    /// <returns>是否找到可走格。</returns>
    public bool TryFindNearestWalkable(int x, int z, int maxRadius, out int outX, out int outZ)
    {
        outX = -1;
        outZ = -1;
        if (maxRadius < 0)
        {
            return false;
        }

        for (int radius = 0; radius <= maxRadius; radius++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    // 只扫「恰好在这个环上」的格子，环内已被更小半径扫过。
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius)
                    {
                        continue;
                    }

                    int cx = x + dx;
                    int cz = z + dz;
                    if (IsWalkable(cx, cz))
                    {
                        outX = cx;
                        outZ = cz;
                        return true;
                    }
                }
            }
        }

        return false;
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
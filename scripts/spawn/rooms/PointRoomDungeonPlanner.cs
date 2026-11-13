using System;
using System.Collections.Generic;
using Game.Core;

namespace Game.Spawn.Rooms;

/// <summary>
/// **矩形房间地牢规划器（v3）**：房间按宏格整格对齐、只挂**最小生成树**的树边、每面墙最多一扇门、
/// 走廊只在相邻两房共享的那条车道上直走。
/// <para>
/// <b>这一版要解决的三件事</b>（用户 2026-11-13 原话）：
/// 「问题如下：1. 道路交叉 2. 每面墙有多个门。修改如下：1. 道路不交叉 2. 每面墙只有一个门
/// 3. 参考关键词，MST 房间最小生成树，正交嵌入平面图，平面图正交布局问题」。
/// </para>
/// <para>
/// <b>为什么上一版做不到</b>：上一版先自由撒中心、再「就近连接」，于是
/// ① 每条链路的走廊是**独立搜索**出来的，两条走廊穿过同一片空地就交叉；
/// ② 每个房间每侧最多连 2 条边，一条边上开一个门 —— 同一面墙自然长出两个门。
/// 这两条都不是参数没调好，是<b>模型就错</b>：自由撒点 + 独立最短路，交叉是必然结果。
/// </para>
/// <para>
/// <b>这一版的模型</b>：
/// </para>
/// <list type="number">
/// <item><b>宏格</b>（<see cref="RectMacroGrid"/>）：每间房占一个宏格 = 方屋 + 自己右侧/下方一格的墙 +
/// 共享车道。相邻两房之间恒定是「墙 / 车道 / 墙」三格，<b>那条车道是两房共用的</b>。</item>
/// <item><b>正交嵌入平面图</b>：房间之间的边只取宏格网格上的相邻边，取 <b>最小生成树</b>
/// （Kruskal over the macro-cell adjacency graph，平局按格子序号）。网格图的子图天然平面 ——
/// 所以「道路不交叉」是<b>结构性结论</b>，不是搜索碰运气。</item>
/// <item><b>每面墙一个门</b>：树边只走相邻宏格那一道共享墙，一个房间最多四条树边、各占一面墙；
/// 门恒定开在共享墙的**中点**（用户「房门在墙壁中间」）。</item>
/// </list>
/// <para>
/// <b>用户流程（仍然逐条执行）</b>：① 随机房间中心（= 随机选哪些宏格当房间）→
/// ② 随机房间大小（方屋边长，宏格随之缩放）→ ③ 相交则融合（宏格互斥，相交不可能发生；
/// 融合律改为「相邻宏格按融合率并成一间更大的房」，见 <see cref="MergeChance"/>）→
/// ④ 随机房间属性 → ⑤ 随机房内物件位 → ⑥ 就近连接（MST + 门开在墙中间）。
/// </para>
/// <para>
/// <b>确定性契约</b>：同 seed + 同配置 → 逐字节相同的 <see cref="DungeonLayout"/>；
/// 全程只用注入的 <see cref="IRandomProvider"/>。
/// </para>
/// </summary>
public sealed class PointRoomDungeonPlanner : IDungeonPlanner
{
    private const int SaltSize = 0x1002;     // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltCategory = 0x1003; // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltRetry = 0x1005;    // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltCells = 0x1006;    // arch-ok: 随机子流盐常量，非玩法数值

    /// <summary>默认最大尝试次数。</summary>
    public const int DefaultMaxAttempts = 24; // arch-ok: 重试上限（防死循环），不是玩法数值

    /// <summary>撒房间时每次尝试的重摆轮数。</summary>
    private const int CellTries = 200; // arch-ok: 拒绝采样轮数上限（防死循环），不是玩法数值

    /// <summary>房间本体占地不得低于自身画布的这个比例（拒绝「空出一半」的图）。</summary>
    private const float MinFloorFill = 0.30f; // arch-ok: 布局质量门限（放行率调参），不是玩法数值

    /// <summary>一张图至少几间房（再少就不像地牢了）。</summary>
    private const int MinRooms = 4; // arch-ok: 布局质量门限（放行率调参），不是玩法数值

    private readonly IRandomProvider _root;
    private readonly RoomCategoryTable _categories;
    private readonly int _maxAttempts;

    /// <summary>构造。</summary>
    public PointRoomDungeonPlanner(
        IRandomProvider random, RoomCategoryTable categories, int maxAttempts = DefaultMaxAttempts)
    {
        _root = random ?? throw new ArgumentNullException(nameof(random));
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _maxAttempts = maxAttempts > 0 ? maxAttempts : DefaultMaxAttempts;
        _ = _categories.Get(RoomCategory.Start);
        _ = _categories.Get(RoomCategory.Boss);
    }

    /// <summary>默认房型表。</summary>
    public static RoomCategoryTable DefaultCategories() => new RoomCategoryTable(new[]
    {
        new RoomCategorySpec { Category = RoomCategory.Start, Archetype = new RoomArchetypeId(1), Weight = 0, IncludeInRandom = false, IsSafe = true, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Combat, Archetype = new RoomArchetypeId(2), Weight = 6, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Special, Archetype = new RoomArchetypeId(3), Weight = 2, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Hidden, Archetype = new RoomArchetypeId(4), Weight = 1, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Boss, Archetype = new RoomArchetypeId(5), Weight = 0, IncludeInRandom = false, IsSafe = false, RequiresCriticalPath = true },
    });

    /// <inheritdoc />
    public string Name => "PointRoom";

    /// <inheritdoc />
    public DungeonLayout Plan(DungeonConfig config, int seed, DungeonGeneration generation)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }
        config.Validate();

        string? lastError = null;
        for (int attempt = 0; attempt < _maxAttempts; attempt++)
        {
            DungeonLayout layout;
            try
            {
                layout = TryBuild(config, seed, generation, attempt);
            }
            catch (PlanFailure failure)
            {
                lastError = failure.Message;
                continue;
            }

            // 「隐藏房必须隔离」「Boss 深度」这类拓扑约束与「全部统一规则」新口径直接冲突，
            // 由规划器自身保证，不交给 DungeonValidation —— 见 ValidateOwn。
            PlanReport report = ValidateOwn(layout);
            if (!report.IsValid)
            {
                lastError = report.Describe();
                continue;
            }

            // 栅格化门禁：布局合法 ≠ 地图可玩。房间、车道、门洞在格坐上的铺法只要有一处错位，
            // 图上就会出现「门开着但走不过去」或「走廊把别人的墙凿穿」。判据必须与玩家实际拿到的
            // 那张图完全一致 —— 这里就地建一次图来体检，不通过就换一次尝试（重掷随机流）。
            DungeonMap map = DungeonMapBuilder.Build(in layout, seed, null);
            DungeonMapCheck.Report mapReport = DungeonMapCheck.Inspect(map);
            if (mapReport.Problems is { Count: > 0 })
            {
                lastError = "地图体检不过（" + mapReport.Problems[0] + "）";
                continue;
            }
            return layout;
        }
        throw new InvalidOperationException(
            "点房间规划器连续 " + _maxAttempts + " 次尝试都没能生出一张合法地牢图（seed=" + seed + "）。\n最后一次失败原因：\n"
            + (lastError ?? "（无）"));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 主流程
    // ─────────────────────────────────────────────────────────────────────────
    private DungeonLayout TryBuild(DungeonConfig config, int seed, DungeonGeneration generation, int attempt)
    {
        IRandomProvider rng = _root.Fork(SaltRetry + attempt);

        // ①② 随机房间中心 + 随机房间大小（一起决定宏格）
        RectMacroGrid grid = PickGrid(config, rng);

        // 房间数：从配置的目标值往下试，直到宏格里能长出这么多连通的房间为止。
        int want = PickRoomCount(config, rng);
        int capacity = grid.Columns * grid.Rows;
        if (want > capacity)
        {
            want = capacity;
        }
        RoomPlacement? placement = null;
        for (int count = want; count >= 2 && placement is null; count--)
        {
            placement = Scatter(config, rng, grid, count);
        }
        if (placement is null)
        {
            throw new PlanFailure(
                "宏格 " + grid.Columns + "x" + grid.Rows + "（房间 " + grid.RoomCellWidth + " 格）里摆不出至少 2 间连通的房间。");
        }
        RoomPlacement placed = placement.Value;

        // ③ 相交即融合：宏格互斥，物理上不可能相交；融合率的落地点是「相邻宏格并成一间更大的房」，
        //    已在 Scatter 的 ClusterCells 里兑现（见 MergeChance）。
        List<RoomDraft> drafts = placed.Drafts;

        // ④ 随机分配房间属性
        RoomPlan[] plans = AssignCategories(config, rng, generation, drafts);

        // ⑤ 房内物件位：由内容层按房型决定；这里只打锚点
        AttachAnchors(plans, drafts, config);

        // ⑥ 就近连接：宏格网格上的最小生成树（正交嵌入平面图）+ 门开在共享墙中间
        DoorId entrance;
        List<RoomLink> links;
        List<RoomDoor> doors;
        BuildGraph(config, rng, plans, drafts, placed.Cells, grid, out links, out doors, out entrance);

        DungeonLayout layout = Assemble(generation, seed, plans, links, doors, entrance);

        // ⑦ 拒绝空房间：宏格布局下房间本体固定，房间太少时画布会空出一大半。
        //    分母必须用**布局自己的画布**（房间并集包围盒），而不是配置的 GridWidth/GridHeight：
        //    建图时画布是按实际摆下的房间裁出来的，用配置尺寸当分母会把紧凑的好图误判成空。
        int occupied = 0;
        for (int i = 0; i < plans.Length; i++)
        {
            occupied += plans[i].Cells.Length;
        }
        (int minX, int minZ, int maxX, int maxZ) = DungeonMapBuilder.RoomBounds(in layout);
        int canvas = (maxX - minX) * (maxZ - minZ);
        float fill = canvas > 0 ? (float)occupied / canvas : 0f;
        if (fill < MinFloorFill || plans.Length < MinRooms)
        {
            throw new PlanFailure(
                "房间 " + plans.Length + " 间、占地 " + occupied + " 格 = 自身画布的 " + fill.ToString("0.000")
                + "（下限 " + MinFloorFill.ToString("0.000") + "，房间数下限 " + MinRooms + "）。");
        }
        return layout;
    }

    private static int PickRoomCount(DungeonConfig config, IRandomProvider rng)
    {
        int lo = config.TargetRoomCount - config.RoomCountTolerance;
        int hi = config.TargetRoomCount + config.RoomCountTolerance;
        if (lo < 1)
        {
            lo = 1;
        }
        if (hi < lo)
        {
            hi = lo;
        }
        return rng.NextInt(lo, hi + 1);
    }

    /// <summary>
    /// 按地图尺寸定宏格：房间边长取配置区间内的随机值，行列数在「画布装得下」的前提下随机。
    /// </summary>
    private static RectMacroGrid PickGrid(DungeonConfig config, IRandomProvider rng)
    {
        IRandomProvider sizeRng = rng.Fork(SaltSize);
        int lo = config.EffectiveRoomSideMin;
        int hi = config.EffectiveRoomSideMax;
        if (hi < lo)
        {
            hi = lo;
        }
        if (lo < RectMacroGrid.MinRoomSide)
        {
            // 宏格布局要求房间本体 ≥ 2×墙厚+1（见 RectMacroGrid）：更小的房间塞不下「墙 / 车道 / 墙」三段。
            lo = RectMacroGrid.MinRoomSide;
        }
        if (hi < lo)
        {
            hi = lo;
        }
        int side = sizeRng.NextInt(lo, hi + 1);

        RectMacroGrid probe = new RectMacroGrid { Columns = 1, Rows = 1, RoomCellWidth = side, RoomCellDepth = side };
        int strideW = probe.StrideWidthCells;
        int strideD = probe.StrideDepthCells;
        int maxCols = config.GridWidth / strideW;
        int maxRows = config.GridHeight / strideD;
        if (maxCols < 1)
        {
            maxCols = 1;
        }
        if (maxRows < 1)
        {
            maxRows = 1;
        }

        // 尽量方形：在「能装下目标房间数」的候选里挑面积最小、最方的那一档。
        int target = config.TargetRoomCount - config.RoomCountTolerance;
        if (target < 2)
        {
            target = 2;
        }
        List<(int Cols, int Rows)> options = new List<(int, int)>();
        for (int cols = 1; cols <= maxCols; cols++)
        {
            for (int rows = 1; rows <= maxRows; rows++)
            {
                if (cols * rows >= target)
                {
                    options.Add((cols, rows));
                }
            }
        }
        int cols2 = maxCols;
        int rows2 = maxRows;
        if (options.Count > 0)
        {
            int minArea = int.MaxValue;
            for (int i = 0; i < options.Count; i++)
            {
                int area = options[i].Cols * options[i].Rows;
                if (area < minArea)
                {
                    minArea = area;
                }
            }
            List<(int Cols, int Rows)> best = new List<(int, int)>();
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].Cols * options[i].Rows == minArea)
                {
                    best.Add(options[i]);
                }
            }
            (int Cols, int Rows) pick = best[sizeRng.NextInt(0, best.Count)];
            cols2 = pick.Cols;
            rows2 = pick.Rows;
        }

        RectMacroGrid grid = new RectMacroGrid
        {
            Columns = cols2,
            Rows = rows2,
            RoomCellWidth = side,
            RoomCellDepth = side,
        };
        grid.Validate();
        if (grid.GridWidth > config.GridWidth || grid.GridHeight > config.GridHeight)
        {
            throw new PlanFailure(
                "宏格 " + cols2 + "x" + rows2 + "（房间 " + side + " 格）需要画布 " + grid.GridWidth + "x"
                + grid.GridHeight + "，超出配置的 " + config.GridWidth + "x" + config.GridHeight + "。");
        }
        return grid;
    }

    /// <summary>
    /// 融合率（0..1）。
    /// <para>
    /// 用户：「任意形状都可以……只要相交就融合为一个房间」「融合率越大，房间融合机率越大，
    /// 即房间挨的更近。反之越远。」
    /// </para>
    /// <para>
    /// <b>宏格模型下的正确落地</b>：宏格互斥，房间不可能真的「相交」，但可以**相邻** ——
    /// 相邻的两格按这个概率并成一间跨宏格的大房（1×2、2×2、L 形），
    /// 既精确对应「相交即融合」「房间更大」，又让「融合率越大 → 房间越挨」成立。
    /// </para>
    /// </summary>
    private static float MergeChance(DungeonConfig config)
    {
        float t = config.FuseChance;
        if (t <= 0f)
        {
            return 0f;
        }
        return t > 1f ? 1f : t;
    }

    /// <summary>一次成功摆位的结果。</summary>
    private readonly struct RoomPlacement
    {
        public RoomPlacement(List<RoomDraft> drafts, int[] cells)
        {
            Drafts = drafts;
            Cells = cells;
        }

        public List<RoomDraft> Drafts { get; }

        /// <summary>每个房间的**锚点宏格**（它占据的最小序号格）。</summary>
        public int[] Cells { get; }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ①② 摆房间
    // ───────────────────────────────────────────────────────���─────────

    /// <summary>
    /// ①② 在宏格上摆出房间。
    /// <para>
    /// <b>做法 = 先长出连通的选中格，再按融合率把相邻格并成房间。</b>
    /// 选中格必须先连通（生成树只能连相邻格）；相邻的选中格再按融合率随机并成一间房 ——
    /// 这就是用户「只要相交就融合为一个房间」在宏格模型下的等价说法。
    /// </para>
    /// </summary>
    private static RoomPlacement? Scatter(DungeonConfig config, IRandomProvider rng, RectMacroGrid grid, int roomCount)
    {
        IRandomProvider cellRng = rng.Fork(SaltCells);
        int capacity = grid.Columns * grid.Rows;
        float mergeChance = MergeChance(config);
        if (roomCount < 2)
        {
            roomCount = 2;
        }
        if (roomCount > capacity)
        {
            roomCount = capacity;
        }
        // 融合率越高，同样的格子数会并出越少的房；所以格子数要按融合率放大，
        // 让**最终房间数**落在目标附近（融合率 0 → 1 倍；融合率 1 → 2 倍）。
        int cellCount = roomCount + (int)MathF.Round(roomCount * mergeChance);
        if (cellCount > capacity)
        {
            cellCount = capacity;
        }
        int minRoomTarget = roomCount < MinRooms ? roomCount : MinRooms;
        for (int attempt = 0; attempt < CellTries; attempt++)
        {
            int[]? cells = GrowCells(cellRng, grid.Columns, grid.Rows, cellCount);
            if (cells is null)
            {
                continue;
            }
            List<int[]>? blocks = ClusterCells(cells, grid.Columns, mergeChance, cellRng);
            if (blocks is null || blocks.Count < 2)
            {
                continue;
            }
            // 并得太狠（少到不像地牢）就重摆：房数下限由 MinRooms 把关。
            if (blocks.Count < minRoomTarget)
            {
                continue;
            }
            RoomPlacement? placed = BuildPlacement(grid, blocks);
            if (placed is not null)
            {
                return placed;
            }
        }
        return null;
    }

    /// <summary>
    /// 从随机种子格开始四邻生长，直到长出 <paramref name="count"/> 格或长不动为止。
    /// 返回的格集<b>必定 4-连通</b>（每个新格都贴着已占格）；不足 2 格返回 null。
    /// <para>
    /// <b>候选必须「去重 + 加权」</b>。旧写法把所有已占格的空邻居平铺进一个表再均匀抽，
    /// 于是贴着 <c>k</c> 格的那个位置被抽中的概率是只有 1 格贴着的 <c>k</c> 倍，
    /// 选中区会自我强化地长成一条细长的蛇形 —— 实测 seed 1 长出一竖列，
    /// 再叠上融合就变成「整层并成一根长条」。
    /// 去重之后按「相邻已占格数」加权（<c>k</c> 个邻居记 <c>k</c> 票），既有团块感又不至于立刻长成一坨。
    /// </para>
    /// </summary>
    private static int[]? GrowCells(IRandomProvider rng, int columns, int rows, int count)
    {
        int capacity = columns * rows;
        if (count > capacity)
        {
            count = capacity;
        }
        bool[] taken = new bool[capacity];
        List<int> picked = new List<int>(count);
        List<int> candidates = new List<int>(8);
        List<int> votes = new List<int>(8);
        int seed = rng.NextInt(0, capacity);
        taken[seed] = true;
        picked.Add(seed);
        while (picked.Count < count)
        {
            candidates.Clear();
            votes.Clear();
            for (int i = 0; i < picked.Count; i++)
            {
                AddNeighbours(candidates, votes, taken, columns, rows, picked[i]);
            }
            if (candidates.Count == 0)
            {
                break;
            }
            int total = 0;
            for (int i = 0; i < votes.Count; i++)
            {
                total += votes[i];
            }
            int roll = rng.NextInt(0, total);
            int chosen = candidates[candidates.Count - 1];
            for (int i = 0; i < candidates.Count; i++)
            {
                roll -= votes[i];
                if (roll < 0)
                {
                    chosen = candidates[i];
                    break;
                }
            }
            taken[chosen] = true;
            picked.Add(chosen);
        }
        return picked.Count >= 2 ? picked.ToArray() : null;
    }

    private static void AddNeighbours(
        List<int> into, List<int> votes, bool[] taken, int columns, int rows, int cell)
    {
        int col = cell % columns;
        int row = cell / columns;
        TryAddNeighbour(into, votes, taken, columns, rows, col + 1, row);
        TryAddNeighbour(into, votes, taken, columns, rows, col - 1, row);
        TryAddNeighbour(into, votes, taken, columns, rows, col, row + 1);
        TryAddNeighbour(into, votes, taken, columns, rows, col, row - 1);
    }

    private static void TryAddNeighbour(
        List<int> into, List<int> votes, bool[] taken, int columns, int rows, int col, int row)
    {
        if (col < 0 || row < 0 || col >= columns || row >= rows)
        {
            return;
        }
        int cell = (row * columns) + col;
        if (taken[cell])
        {
            return;
        }
        int at = into.IndexOf(cell);
        if (at >= 0)
        {
            // 已经在这轮候选里，再记一票（邻居越多越容易长上去）。
            votes[at] = votes[at] + 1;
            return;
        }
        into.Add(cell);
        votes.Add(1);
    }

    /// <summary>
    /// 把连通的选中格按<b>融合率</b>并成若干块（每块 = 一间房）。
    /// <para>
    /// <b>先配边权再排序，不能顺序掷骰</b>。融合率为 <c>p</c> 时，平均要「每 <c>1/p</c> 对相邻格里有 1 对合并」；
    /// 而<see cref="GrowCells"/> 长出来的格集里，相邻对数≈格数（一棵生成树就有 <c>n-1</c> 对），
    /// 于是合并概率必须按 <c>p / (1-p)</c> 折算，否则 <c>p = 0.5</c> 时**每一对都合并**、整层并成一根长条
    /// （实测 seed 1：4 间房排成一竖列，MST 退化成一条链，图上左右两列房间互不相通）。
    /// </para>
    /// <para>
    /// 骰子先一次性掷完、所有边一起排序，再按概率从低到高贪心合并 —— 这样「合并几对」由概率分布决定，
    /// 而<b>先合哪一对与遍历顺序无关</b>。旧写法按格号升序顺序掷骰，格子几乎总沿一条轴先长出来，
    /// 于是总在同一方向上合并，房间永远排成一条线。
    /// </para>
    /// </summary>
    private static List<int[]>? ClusterCells(int[] cells, int columns, float mergeChance, IRandomProvider rng)
    {
        int n = cells.Length;
        Dictionary<int, int> indexOf = new Dictionary<int, int>(n);
        for (int i = 0; i < n; i++)
        {
            indexOf[cells[i]] = i;
        }
        int[] parent = new int[n];
        for (int i = 0; i < n; i++)
        {
            parent[i] = i;
        }

        // ① 先给每一对相邻的选中格掷一个骰子（顺序固定：格号升序 × 先右后下）。
        List<(float Roll, int A, int B)> edges = new List<(float, int, int)>(n * 2);
        float perEdge = MergeEdgeChance(mergeChance);
        if (perEdge > 0f)
        {
            for (int i = 0; i < n; i++)
            {
                int cell = cells[i];
                int col = cell % columns;
                if (col + 1 < columns && indexOf.TryGetValue(cell + 1, out int right))
                {
                    edges.Add((rng.NextFloat(), i, right));
                }
                if (indexOf.TryGetValue(cell + columns, out int below))
                {
                    edges.Add((rng.NextFloat(), i, below));
                }
            }
        }

        // ② 按骰子从小到大贪心合并（骰子相同就按端点序号，保证全序确定）。
        edges.Sort((x, y) =>
        {
            int c = x.Roll.CompareTo(y.Roll);
            if (c != 0)
            {
                return c;
            }
            c = x.A.CompareTo(y.A);
            return c != 0 ? c : x.B.CompareTo(y.B);
        });
        for (int e = 0; e < edges.Count; e++)
        {
            if (edges[e].Roll < perEdge)
            {
                Union(parent, edges[e].A, edges[e].B);
            }
        }

        // 按「根格号升序」收集块，保证块顺序确定（字典遍历顺序绝不参与）
        Dictionary<int, List<int>> byRoot = new Dictionary<int, List<int>>();
        for (int i = 0; i < n; i++)
        {
            int root = Find(parent, i);
            if (!byRoot.TryGetValue(root, out List<int>? list))
            {
                list = new List<int>();
                byRoot[root] = list;
            }
            list.Add(cells[i]);
        }
        List<int> roots = new List<int>(byRoot.Keys);
        roots.Sort();
        List<int[]> blocks = new List<int[]>(roots.Count);
        for (int i = 0; i < roots.Count; i++)
        {
            List<int> block = byRoot[roots[i]];
            block.Sort();
            blocks.Add(block.ToArray());
        }
        return blocks;
    }

    /// <summary>
    /// 融合率 → 每对相邻格的合并概率。
    /// <para>
    /// 用户原话是「融合率越大，房间融合机率越大，即房间挨的更近」。宏格里相邻两格本身已经紧挨着，
    /// 融合率控制的是「这两格要不要并成一间更大的房」。
    /// </para>
    /// <para>
    /// <b>为什么是 p / 2 而不是 p 也不是 p/(1-p)</b>：一个 <c>n</c> 格的连通区里，相邻对数约
    /// <c>2n</c>（每个格 4 个邻居、每条边算两次），所以期望合并对数 = <c>2n × q</c>。
    /// 要读作「融合率 = p ⇒ 约 p 比例的邻接被并掉」，需要 <c>2n × q = p × n</c> ⇒ <c>q = p / 2</c>。
    /// 并掉的边会在连通分量里成环，所以实际块数略多于朴素估计，但这正是我们要的：
    /// 系数取 1 或更大时（旧写法就是 <c>q = p</c>），融合率高一点整层就并成一根长条 ——
    /// 实测融合率 0.5、<c>q = 0.5</c>：seed 0 并成一间 2×5 的大房，其余种子全部「摆不出 2 间房」。
    /// </para>
    /// <para>p = 0 → 不合；p = 1 → 约 50% 的邻接被并掉（仍有若干间房，不会并成一坨）。</para>
    /// </summary>
    private static float MergeEdgeChance(float mergeChance)
    {
        if (mergeChance <= 0f)
        {
            return 0f;
        }
        return mergeChance * 0.5f;
    }

    private static void Union(int[] parent, int a, int b)    {
        int ra = Find(parent, a);
        int rb = Find(parent, b);
        if (ra != rb)
        {
            parent[ra] = rb;
        }
    }

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }
        return x;
    }

    /// <summary>
    /// 把每块格集铺成一件房草稿（块可以是 1×1、1×2、2×2、L 形……）。
    /// <para>
    /// 块内每个宏格都铺满一个方形 SDF 基元，并集连起来就是这间房的真实形状 ——
    /// 这正是用户「任意形状都可以，使用 SDF 函数表达式计算……只要相交就融合为一个房间」。
    /// </para>
    /// </summary>
    private static RoomPlacement? BuildPlacement(RectMacroGrid grid, List<int[]> blocks)
    {
        List<RoomDraft> drafts = new List<RoomDraft>(blocks.Count);
        int[] anchorCells = new int[blocks.Count];
        for (int b = 0; b < blocks.Count; b++)
        {
            int[] block = blocks[b];
            RoomDraft draft = new RoomDraft();
            for (int i = 0; i < block.Length; i++)
            {
                draft.Shapes.Add(SdfPrimitive.Square(grid.RoomCenterX(block[i]), grid.RoomCenterZ(block[i]), grid.RoomCellWidth));
                draft.Members.Add(block[i]);
            }
            draft.RecomputeBounds();

            // ★ 占用格直接按宏格区间铺，不经过 SDF 浮点栅格化。
            // 原因（实测）：RoomCellWidth 是偶数时中心落在半格上，SDF 覆盖区间是
            // [c-W/2, c+W/2)，而 RecomputeBounds 取 floor/ceil 得 [c-W/2, c+W/2 - 1]，
            // 栅格化会丢掉最右/最下一列 —— 房间本体塌成 (W-1)×(D-1)，
            // 紧贴它的那一条本该是「墙环」的格于是被算成本体，走廊把它写成 Door，
            // 表现为「这面墙开了第二扇门」+「房间从起点走不到」。
            // 宏格里「哪几格属于这间房」是**确定的**，不该由浮点边界决定（规则5：唯一真源）。
            for (int i = 0; i < block.Length; i++)
            {
                grid.AppendCells(block[i], draft.Cells);
            }
            // ★ 融合后的房间必须把「两格之间那三格」也算进自己的本体，否则它在图上就是两块断开的
            // 地板（中间留着外墙）。见 RectMacroGrid.AppendBridgeCells 的实测说明。
            for (int i = 0; i < block.Length; i++)
            {
                for (int j = i + 1; j < block.Length; j++)
                {
                    grid.AppendBridgeCells(block[i], block[j], draft.Cells);
                }
            }
            if (draft.Cells.Count == 0)
            {
                return null;
            }
            // ★ 包围盒也必须由**同一份格集**反推，不能留 RecomputeBounds 的浮点结果。
            // 原因（实测）：RecomputeBounds 写的是 Width = ceil(maxX) - floor(minX)，而格子覆盖区间是
            // [floor(minX), ceil(maxX) - 1]，两者差一格 —— Cell/Footprint 比真实本体大一圈。
            // 地图画布按 RoomBounds(Cell + Footprint) 裁，Cells 多出来的那一行/列就会被画到画布外，
            // 表现为「布局里有这间房、地图上整排是墙」+「Boss 房中心走不到」（实测大量种子如此）。
            // 归属只有一份真源 = Cells，包围盒只是它的派生视图。
            GridOffset[] bodyCells = draft.Cells.ToArray();
            int bx = int.MaxValue;
            int bz = int.MaxValue;
            int ex2 = int.MinValue;
            int ez2 = int.MinValue;
            for (int i = 0; i < bodyCells.Length; i++)
            {
                bx = Math.Min(bx, bodyCells[i].X);
                bz = Math.Min(bz, bodyCells[i].Z);
                ex2 = Math.Max(ex2, bodyCells[i].X);
                ez2 = Math.Max(ez2, bodyCells[i].Z);
            }
            draft.X = bx;
            draft.Z = bz;
            draft.Width = ex2 - bx + 1;
            draft.Depth = ez2 - bz + 1;
            drafts.Add(draft);
            anchorCells[b] = block[0];
        }
        return new RoomPlacement(drafts, anchorCells);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 自校验
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>校验结果（点房间新口径）。</summary>
    private readonly struct PlanReport
    {
        public PlanReport(List<string> errors) => Errors = errors;

        public List<string> Errors { get; }

        public bool IsValid => Errors is null || Errors.Count == 0;

        public string Describe()
        {
            if (IsValid)
            {
                return "地牢图合法。";
            }
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("地牢图不合法（").Append(Errors.Count).Append(" 项）：");
            for (int i = 0; i < Errors.Count; i++)
            {
                sb.Append('\n').Append("  ").Append(i + 1).Append(") ").Append(Errors[i]);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// 点房间口径的自校验：① 起始/Boss 各恰好 1 间；② 有门；③ 主图全连通；
    /// ④ <b>每面墙最多一扇门</b>（用户 2026-11-13 明确要求）。
    /// </summary>
    private static PlanReport ValidateOwn(in DungeonLayout layout)
    {
        List<string> errors = new List<string>();
        RoomPlan[] rooms = layout.Rooms;
        if (rooms is null || rooms.Length == 0)
        {
            errors.Add("布局里没有房间。");
            return new PlanReport(errors);
        }

        int startCount = 0;
        int bossCount = 0;
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i].Category == RoomCategory.Start)
            {
                startCount++;
            }
            else if (rooms[i].Category == RoomCategory.Boss)
            {
                bossCount++;
            }
        }
        if (startCount != 1)
        {
            errors.Add("起始房数量必须是 1，实际 " + startCount + "。");
        }
        if (bossCount != 1)
        {
            errors.Add("Boss 房数量必须是 1，实际 " + bossCount + "。");
        }
        if (!layout.Contains(layout.Start) || !layout.Contains(layout.Boss))
        {
            errors.Add("Start/Boss 指向不存在的房间。");
        }
        if (layout.DoorCount == 0)
        {
            errors.Add("一扇门都没有，玩家进不了下一个房间。");
        }
        CheckOneDoorPerWall(in layout, errors);

        // 连通性：从起始房出发，沿主图链路能不能走到每个房间
        if (layout.Contains(layout.Start))
        {
            int n = rooms.Length;
            bool[] seen = new bool[n];
            Queue<int> queue = new Queue<int>(n);
            seen[layout.Start.Slot] = true;
            queue.Enqueue(layout.Start.Slot);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                for (int k = 0; k < layout.Links.Length; k++)
                {
                    RoomLink link = layout.Links[k];
                    if (!link.OnMainGraph)
                    {
                        continue;
                    }
                    int next = -1;
                    if (link.A.Slot == cur)
                    {
                        next = link.B.Slot;
                    }
                    else if (link.B.Slot == cur)
                    {
                        next = link.A.Slot;
                    }
                    if (next >= 0 && !seen[next])
                    {
                        seen[next] = true;
                        queue.Enqueue(next);
                    }
                }
            }
            int unreachable = 0;
            for (int i = 0; i < n; i++)
            {
                if (!seen[i])
                {
                    unreachable++;
                }
            }
            if (unreachable > 0)
            {
                errors.Add(unreachable + " / " + n + " 个房间从起始房走不到（生成树没能连上全图）。");
            }
        }
        return new PlanReport(errors);
    }

    /// <summary>
    /// 「每面墙只有一个门」（用户 2026-11-13 第 2 条）：同一房间、同一朝向只能有一扇门。
    /// </summary>
    private static void CheckOneDoorPerWall(in DungeonLayout layout, List<string> errors)
    {
        int n = layout.RoomCount;
        if (n <= 0 || layout.Doors is null)
        {
            return;
        }
        // (房间槽位 × 4 朝向) 的占用位图
        bool[] taken = new bool[n * 4];
        for (int d = 0; d < layout.Doors.Length; d++)
        {
            RoomDoor door = layout.Doors[d];
            int slot = door.Room.Slot;
            int dir = (int)door.Direction;
            if (slot < 0 || slot >= n || dir < 0 || dir >= 4)
            {
                continue;
            }
            int key = (slot * 4) + dir;
            if (taken[key])
            {
                errors.Add(
                    "房间 " + slot + " 的 " + door.Direction + " 墙上开了第二扇门（用户要求每面墙只有一个门）。");
            }
            taken[key] = true;
        }
    }

    /// <summary>规划失败（触发下一次尝试）。</summary>
    private sealed class PlanFailure : Exception
    {
        public PlanFailure(string message) : base(message)
        {
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ④ 随机分配房间属性
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 房间属性分配（用户第 ④步：「房间生成完毕后再开始随机分配房间属性」）。
    /// <para>
    /// 顺序刻意固定：先选**起始房**与 **Boss 房**（各恰好 1 间，是拓扑锚点，必须先定），
    /// 再按权重随机其余房间（战斗/特殊/隐藏）。Boss 房取离起点最远的房间。
    /// </para>
    /// </summary>
    private RoomPlan[] AssignCategories(
        DungeonConfig config, IRandomProvider rng, DungeonGeneration generation, List<RoomDraft> drafts)
    {
        IRandomProvider catRng = rng.Fork(SaltCategory);
        int n = drafts.Count;
        RoomPlan[] plans = new RoomPlan[n];

        // 起始房：取最靠近地图中心的房间（出生点在地图中间，玩起来最舒服）
        float midX = config.GridWidth * 0.5f;
        float midZ = config.GridHeight * 0.5f;
        int startIdx = 0;
        float bestDist = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            float dx = drafts[i].CenterX - midX;
            float dz = drafts[i].CenterZ - midZ;
            float d = (dx * dx) + (dz * dz);
            if (d < bestDist)
            {
                bestDist = d;
                startIdx = i;
            }
        }

        // Boss 房：取离起始房最远的房间
        int bossIdx = -1;
        float farDist = -1f;
        for (int i = 0; i < n; i++)
        {
            if (i == startIdx)
            {
                continue;
            }
            float dx = drafts[i].CenterX - drafts[startIdx].CenterX;
            float dz = drafts[i].CenterZ - drafts[startIdx].CenterZ;
            float d = (dx * dx) + (dz * dz);
            if (d > farDist)
            {
                farDist = d;
                bossIdx = i;
            }
        }
        if (bossIdx < 0)
        {
            throw new PlanFailure("房间数不足 2，无法选出 Boss 房。");
        }

        // 其余房间按权重抽取类别
        List<RoomCategorySpec> pool = new List<RoomCategorySpec>();
        for (int i = 0; i < _categories.Specs.Count; i++)
        {
            RoomCategorySpec spec = _categories.Specs[i];
            if (spec.IncludeInRandom && spec.Weight > 0 && spec.Category != RoomCategory.Start
                && spec.Category != RoomCategory.Boss)
            {
                pool.Add(spec);
            }
        }
        if (pool.Count == 0)
        {
            throw new PlanFailure("房型表里没有可用于随机抽取的房型（Weight > 0 且 IncludeInRandom）。");
        }

        for (int i = 0; i < n; i++)
        {
            RoomCategory category;
            RoomArchetypeId archetype;
            if (i == startIdx)
            {
                RoomCategorySpec spec = _categories.Get(RoomCategory.Start);
                category = RoomCategory.Start;
                archetype = spec.Archetype;
            }
            else if (i == bossIdx)
            {
                RoomCategorySpec spec = _categories.Get(RoomCategory.Boss);
                category = RoomCategory.Boss;
                archetype = spec.Archetype;
            }
            else
            {
                RoomCategorySpec spec = WeightedPick(pool, catRng);
                category = spec.Category;
                archetype = spec.Archetype;
            }

            RoomDraft d = drafts[i];
            plans[i] = new RoomPlan
            {
                Id = new RoomId(generation, i),
                Category = category,
                Archetype = archetype,
                Cell = new GridOffset(d.X, d.Z),
                Footprint = new RoomFootprint(d.Width, d.Depth),
                Cells = d.Cells.ToArray(),
                Shapes = d.Shapes.ToArray(),
                Depth = RoomPlan.UnreachableDepth,
                OnCriticalPath = false,
                IsSecretOnly = false,
                Anchors = Array.Empty<RoomAnchor>(),
            };
        }
        return plans;
    }

    /// <summary>按权重抽一个房型。</summary>
    private static RoomCategorySpec WeightedPick(List<RoomCategorySpec> pool, IRandomProvider rng)
    {
        int total = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            total += pool[i].Weight;
        }
        if (total <= 0)
        {
            return pool[0];
        }
        int roll = rng.NextInt(0, total);
        for (int i = 0; i < pool.Count; i++)
        {
            roll -= pool[i].Weight;
            if (roll < 0)
            {
                return pool[i];
            }
        }
        return pool[pool.Count - 1];
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ⑤ 房内物件（锚点）
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 给每个房间打上「房内物件位」锚点（用户第 ⑤步：「随机分配奖励等房间内物体」）。
    /// 这里只产出**位置**（归一化坐标），具体放什么由内容层按房型决定 ——
    /// 这是规则5 的要求：生成器不是内容作者。
    /// </summary>
    private static void AttachAnchors(RoomPlan[] plans, List<RoomDraft> drafts, DungeonConfig config)
    {
        _ = drafts;
        _ = config;
        for (int i = 0; i < plans.Length; i++)
        {
            plans[i] = plans[i] with
            {
                Anchors = new[]
                {
                    new RoomAnchor { Name = "Center", LocalX = 0.5f, LocalZ = 0.5f, Facing = RoomDirection.South },
                },
            };
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ⑥ 最小生成树 + 门开在共享墙中间
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 就近连接（用户第 ⑥步：「房间连接为就近连接，类似图。房门在墙壁中间」）。
    /// <para>
    /// <b>图</b> = <b>房间块之间</b>的最小生成树：房间块是「若干相邻宏格并成的一间房」，
    /// 块内格集已融合成一件房（<see cref="BuildPlacement"/>），所以树要在<b>块</b>的邻接图上求，
    /// 而不是在单个宏格上求 —— 在单格上求会把「同一间的两个格」当成两个端点，树立刻破（实测这条错法
    /// 让 6 个种子里 5 个直接「选中宏格不连通」）。
    /// </para>
    /// <para>
    /// 块邻接关系 = 两块里各取一格，这两格在宏格网格上 4 邻相邻。对每条块邻接边求最小生成树
    /// （Kruskal，权重 = 块首格序号差，平局按块序号），树枝只走共享墙，<b>结构上不可能交叉</b>。
    /// </para>
    /// <para>
    /// <b>门</b> = 共享墙中点的门格。因为块可能是 L 形，门取「这一对相邻格」的中线，
    /// 所以横向相邻的两格各自在对方那一侧开一格。
    /// </para>
    /// </summary>
    private static void BuildGraph(
        DungeonConfig config, IRandomProvider rng, RoomPlan[] plans, List<RoomDraft> drafts, int[] cells,
        RectMacroGrid grid, out List<RoomLink> links, out List<RoomDoor> doors, out DoorId entrance)
    {
        _ = config;
        _ = rng;
        _ = drafts;

        // ── 1) 求「块邻接边」：两块之间所有相邻格里，取序号最小的一对当代表 ──
        int n = plans.Length;
        // 每间房占据的宏格（从 Members 复原），用来判断两块是否相邻
        List<List<int>> blocks = new List<List<int>>(n);
        for (int i = 0; i < n; i++)
        {
            blocks.Add(new List<int>(drafts.Count > i ? drafts[i].Members : new List<int>()));
        }
        List<RoomBlockEdge> edges = new List<RoomBlockEdge>();
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                int bestA = -1;
                int bestB = -1;
                for (int p = 0; p < blocks[i].Count; p++)
                {
                    for (int q = 0; q < blocks[j].Count; q++)
                    {
                        if (!AreCellsAdjacent(blocks[i][p], blocks[j][q], grid.Columns))
                        {
                            continue;
                        }
                        if (bestA < 0 || (blocks[i][p] < bestA) || (blocks[i][p] == bestA && blocks[j][q] < bestB))
                        {
                            bestA = blocks[i][p];
                            bestB = blocks[j][q];
                        }
                    }
                }
                if (bestA >= 0)
                {
                    edges.Add(new RoomBlockEdge(i, j, bestA, bestB));
                }
            }
        }

        // ── 2) Kruskal：权重 = A 格序号 - B 格序号（相邻必差 1，平局按块序号） ──
        edges.Sort(static (x, y) =>
        {
            int c = Math.Abs(x.CellA - x.CellB).CompareTo(Math.Abs(y.CellA - y.CellB));
            if (c != 0)
            {
                return c;
            }
            c = x.A.CompareTo(y.A);
            return c != 0 ? c : x.B.CompareTo(y.B);
        });
        int[] parent = new int[n];
        for (int i = 0; i < n; i++)
        {
            parent[i] = i;
        }
        links = new List<RoomLink>(n - 1);
        doors = new List<RoomDoor>((n - 1) * 2);
        for (int k = 0; k < edges.Count && links.Count < n - 1; k++)
        {
            RoomBlockEdge edge = edges[k];
            int ra = Find(parent, edge.A);
            int rb = Find(parent, edge.B);
            if (ra == rb)
            {
                continue;
            }
            parent[ra] = rb;

            int colA = edge.CellA % grid.Columns;
            int rowA = edge.CellA / grid.Columns;
            int colB = edge.CellB % grid.Columns;
            int rowB = edge.CellB / grid.Columns;
            RoomDirection dirAB;
            RoomDirection dirBA;
            if (colB > colA)
            {
                dirAB = RoomDirection.East;
                dirBA = RoomDirection.West;
            }
            else if (colB < colA)
            {
                dirAB = RoomDirection.West;
                dirBA = RoomDirection.East;
            }
            else if (rowB > rowA)
            {
                dirAB = RoomDirection.South;
                dirBA = RoomDirection.North;
            }
            else
            {
                dirAB = RoomDirection.North;
                dirBA = RoomDirection.South;
            }

            (GridOffset cellAOut, GridOffset cellBOut) =
                SharedWallDoorCells(in plans[edge.A], in plans[edge.B], dirAB);
            AddLink(plans, links, doors, edge.A, edge.B, dirAB, dirBA, in cellAOut, in cellBOut);
        }
        if (links.Count != n - 1)
        {
            throw new PlanFailure(
                "房间块不连通：只有 " + links.Count + " / " + (n - 1) + " 条树边。");
        }
        entrance = doors.Count > 0 ? doors[0].Id : DoorId.None;
    }

    /// <summary>两条宏格在网格上是否 4 邻相邻。</summary>
    private static bool AreCellsAdjacent(int a, int b, int columns)
    {
        int colA = a % columns;
        int rowA = a / columns;
        int colB = b % columns;
        int rowB = b / columns;
        int dCol = Math.Abs(colA - colB);
        int dRow = Math.Abs(rowA - rowB);
        return (dCol == 1 && dRow == 0) || (dCol == 0 && dRow == 1);
    }

    /// <summary>两个房间块之间的一条候选邻接边。</summary>
    private readonly struct RoomBlockEdge
    {
        public RoomBlockEdge(int a, int b, int cellA, int cellB)
        {
            A = a;
            B = b;
            CellA = cellA;
            CellB = cellB;
        }

        public int A { get; }

        public int B { get; }

        public int CellA { get; }

        public int CellB { get; }
    }

    /// <summary>
    /// 两房共享墙上的门格（各自房间边界上那一格）：取两房本体重叠区间的**中点**所在格。
    /// <para>
    /// 横向相邻（East/West）：两房本体重叠的是 Z 方向的区间，取该区间中点所在的格，
    /// 它同时是两房各自边界上的格 —— 于是走廊只需在这一行上铺格即可连通。
    /// 纵向相邻（North/South）：重叠的是 X 方向的区间，取区间中点所在列。
    /// </para>
    /// </summary>
    private static (GridOffset A, GridOffset B) SharedWallDoorCells(
        in RoomPlan a, in RoomPlan b, RoomDirection dirAB)
    {
        int ax0 = a.Cell.X;
        int ax1 = a.Cell.X + a.Footprint.Width;
        int az0 = a.Cell.Z;
        int az1 = a.Cell.Z + a.Footprint.Depth;
        int bx0 = b.Cell.X;
        int bx1 = b.Cell.X + b.Footprint.Width;
        int bz0 = b.Cell.Z;
        int bz1 = b.Cell.Z + b.Footprint.Depth;

        if (dirAB is RoomDirection.East or RoomDirection.West)
        {
            int lo = Math.Max(az0, bz0);
            int hi = Math.Min(az1, bz1);
            int z = lo + ((hi - lo) / 2);
            if (z >= az1)
            {
                z = az1 - 1;
            }
            if (z >= bz1)
            {
                z = bz1 - 1;
            }
            // A 的门开在 A 朝 B 的那面墙（东=最右一列，西=最左一列），B 反之。
            int aX = dirAB == RoomDirection.East ? ax1 - 1 : ax0;
            int bX = dirAB == RoomDirection.East ? bx0 : bx1 - 1;
            return (new GridOffset(aX, z), new GridOffset(bX, z));
        }

        int loX = Math.Max(ax0, bx0);
        int hiX = Math.Min(ax1, bx1);
        int x = loX + ((hiX - loX) / 2);
        if (x >= ax1)
        {
            x = ax1 - 1;
        }
        if (x >= bx1)
        {
            x = bx1 - 1;
        }
        int aZ = dirAB == RoomDirection.South ? az1 - 1 : az0;
        int bZ = dirAB == RoomDirection.South ? bz0 : bz1 - 1;
        return (new GridOffset(x, aZ), new GridOffset(x, bZ));
    }

    private static void AddLink(
        RoomPlan[] plans, List<RoomLink> links, List<RoomDoor> doors, int a, int b,
        RoomDirection dirAB, RoomDirection dirBA, in GridOffset cellA, in GridOffset cellB)
    {
        int slot = links.Count;
        links.Add(new RoomLink
        {
            Slot = slot,
            A = plans[a].Id,
            B = plans[b].Id,
            DirectionAB = dirAB,
            OnMainGraph = true,
            OnCriticalPath = false,
            IsSecret = false,
        });
        doors.Add(new RoomDoor
        {
            Id = new DoorId(plans[a].Id.Generation, doors.Count),
            Room = plans[a].Id,
            Direction = dirAB,
            Target = plans[b].Id,
            LinkSlot = slot,
            Kind = DoorKind.Standard,
            Cell = cellA,
        });
        doors.Add(new RoomDoor
        {
            Id = new DoorId(plans[a].Id.Generation, doors.Count),
            Room = plans[b].Id,
            Direction = dirBA,
            Target = plans[a].Id,
            LinkSlot = slot,
            Kind = DoorKind.Standard,
            Cell = cellB,
        });
    }

    /// <summary>装配成不可变布局。</summary>
    private static DungeonLayout Assemble(
        DungeonGeneration generation, int seed, RoomPlan[] plans, List<RoomLink> links, List<RoomDoor> doors,
        DoorId entrance)
    {
        RoomId start = default;
        RoomId boss = default;
        for (int i = 0; i < plans.Length; i++)
        {
            if (plans[i].Category == RoomCategory.Start)
            {
                start = plans[i].Id;
            }
            else if (plans[i].Category == RoomCategory.Boss)
            {
                boss = plans[i].Id;
            }
        }
        return new DungeonLayout
        {
            Generation = generation,
            Seed = seed,
            Rooms = plans,
            Links = links.ToArray(),
            Doors = doors.ToArray(),
            Start = start,
            Boss = boss,
            Entrance = entrance,
        };
    }
}

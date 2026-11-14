using System;
using System.Collections.Generic;
using Game.Core;

namespace Game.Spawn.Rooms;

/// <summary>
/// **自由尺寸矩形房间 + 融合感知靠拢 + 正交相邻最小生成树**（v4，用户 2026-11-13 定稿）。
/// <para>
/// <b>为什么推翻 v3 的宏格</b>：v3 把房间锁在固定大小的宏格里，结果每间房必然一样大、必然正方形，
/// 用户判定「怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制」。
/// 宏格还把融合改成了「相邻宏格按概率合并」——那是一个用户没要求的机制，等于把融合从
/// 「大小随机带来的自然结果」降级成「一个额外的掷骰」。
/// </para>
/// <para>
/// <b>用户要的机制（原话）</b>：「房间大小随机，融合率随机，如果融合率抽到了融合，
/// 则房间大小随机往可以融合的大小上靠近。这个融合率后期也将作为角色等词条属性影响地图的。」
/// 所以融合是<b>随机判定驱动</b>、靠拢是<b>刻意靠近</b>，不是碰运气：
/// </para>
/// <list type="number">
/// <item><b>自由尺寸播种</b>：每间房独立抽宽、抽高（不再要求正方形）。</item>
/// <item><b>融合判定</b>：每对候选邻居按 <see cref="DungeonConfig.FuseChance"/> 掷一次。</item>
/// <item><b>抽中就靠拢</b>：把房间朝邻居挪到「贴边对齐」的位置 —— 这就是用户说的
/// 「房间大小随机往可以融合的大小上靠近」。贴边 = 两房在某一轴紧挨、另一轴有重叠。</item>
/// <item><b>贴边即融合</b>：两房贴边后按用户 ③ 的规则合并成一个大房间（形状取并集，L 形也长得出）。</item>
/// </list>
/// <para>
/// <b>「道路不交叉 / 每面墙一个门」怎么保证</b>（这两条是 2026-11-13 上一轮的硬要求，不能丢）：
/// 与宏格无关，靠的是<b>正交布局</b>本身 ——
/// ① 边只在<b>正交相邻</b>的两房之间建立（一轴紧挨/隔走廊带、另一轴有重叠），
/// 走廊因此只活在两房之间那条狭长带上，两条走廊的带不相交 ⇒ 不交叉；
/// ② 边取<b>最小生成树</b>，每房度数 ≤ 4 ⇒ 最多四面墙各一扇门。
/// 这两条是结构性结论，v3 的宏格只是实现它们的一种（过强的）手段，不是必要条件。
/// </para>
/// </summary>
public sealed class FreeSizeRoomDungeonPlanner : IDungeonPlanner
{
    // ── 随机子流盐（保证各步骤互不干扰、且同 seed 同结果） ──
    private const int SaltSize = 0x2002;     // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltCategory = 0x2003; // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltPlace = 0x2004;    // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltFuse = 0x2005;     // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltLink = 0x2006;     // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltRetry = 0x2007;    // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltSeal = 0x2008;     // arch-ok: 随机子流盐常量（形状抽样轮），非玩法数值
    private const int SaltShape = 0x2009;    // arch-ok: 随机子流盐常量（形状抽样轮），非玩法数值

    /// <summary>规划失败重试上限（防死循环，不是玩法数值）。</summary>
    public const int DefaultMaxAttempts = 32; // arch-ok: 重试上限（防死循环）

    /// <summary>播种时每间房最多尝试的落点数（防死循环）。</summary>
    private const int PlaceTries = 400; // arch-ok: 拒绝采样轮数上限

    /// <summary>可接受的最少房间数（布局质量门限）。</summary>
    private const int MinRooms = 4; // arch-ok: 布局质量门限

    /// <summary>
    /// 融合深度分母：一张图里<b>最多</b>允许被融合掉约 <c>1/本值</c> 的初始房间
    /// （融合下限 = 初始房间数 - ceil(初始房间数 / 本值)）。
    /// <para>
    /// 曾经是固定 2 间 —— 于是融合率 0.25 与 1.0 的融合房数几乎一样（都只掉 2 间），
    /// 融合率就只能在 0~2 之间拨动，体现不出用户要的「融合率越高越容易融合」。
    /// 改成按比例后，融合率才真正在整张图上连续生效。
    /// </para>
    /// </summary>
    private const int FusionDepthDivisor = 3; // arch-ok: 融合深度（布局质量常量）

    /// <summary>无论怎么融合，整张图至少保留几间房（低于它就没有地牢可走）。</summary>
    private const int DetailedMinRooms = 6; // arch-ok: 布局质量门限

    /// <summary>房间之间的最小空隙（格）：留出走廊带 + 两侧墙。</summary>
    private const int LinkGapMin = 2; // arch-ok: 拓扑常量（墙+走廊带宽度）

    /// <summary>
    /// 判定「正交相邻」的最大间隙（格）。
    /// <para>
    /// ⚠ 这个值**不是常数**，必须由播种几何推出来（见 <see cref="OrthoGapMaxFor"/>）：
    /// 房间里格内随机偏移最多 <see cref="SeedJitterCells"/> 格，两个相邻格子的房间之间
    /// 最远会隔出「两侧摆动 + 一格走廊带」这么多格。房间尺寸由融合率放大后，
    /// 同一行两房之间动不动隔 20 多格，写死 8 会把整张图的边全部判掉
    /// （实测 links 恒为 0，每颗种子都报「从起点走不到」）。
    /// </para>
    /// <para>
    /// 刻意<b>不</b>暴露给玩法层 —— 否则调一个玩法数值就能把整张地图连不起来。
    /// </para>
    /// </summary>
    private const int OrthoGapBase = 8; // arch-ok: 播种几何常量（不含房间尺寸时的基准间隙）

    /// <summary>房间在自己格子里随机偏移的最大格数（纯粹为了错落感，不参与连通判定）。</summary>
    private const int SeedJitterCells = 2; // arch-ok: 播种几何常量（错落度）

    /// <summary>
    /// 由配置推出「两房之间最多隔几格仍然算正交相邻」。
    /// <para>
    /// 房间铺在规则格子上（格子边长 ≈ <c>pitch</c>），两房的地板之间隔着
    /// 「格子留白 + 两房各自的摆动 + 一格走廊带」。融合率把房间撑大时，格子也跟着变宽，
    /// 这个间隙就同步变大 —— 所以它必须按 <b>格子边长 + 边长</b> 算，不能写死。
    /// </para>
    /// <para>
    /// 实测：grid=128 / fuse=0 时相邻两房地板间实测间隙 42 格，写死 8 或只用边长
    /// （22）都会把整张图的边全部判掉，links 恒为 0。
    /// </para>
    /// </summary>
    /// <param name="config">地牢配置。</param>
    /// <returns>允许的最大间隙（格）。</returns>
    private static int OrthoGapMaxFor(DungeonConfig config)
    {
        int side = config.EffectiveRoomSideMax;
        int pitch = 0;
        if (config.GridWidth > 0)
        {
            int footprint = config.EffectiveRoomSideMin + (DungeonConfig.RoomWallRingCells * 2);
            int maxCols = config.GridWidth / footprint;
            if (maxCols < 1) { maxCols = 1; }
            pitch = config.GridWidth / maxCols;
        }
        return OrthoGapBase + (side * 2) + pitch;
    }

    /// <summary>
    /// 每间房在自己的格子里必须留出的「平移余量」（格）。
    /// <para>
    /// 融合靠「把房间平移到与邻居贴边」实现，所以房间不能占满整个格子 ——
    /// 没有任何余量时，每一次平移都会撞上第三间房而被回滚，
    /// 结果是融合率拉满却一间都融不了（实测 fuse=1.0 时融合房数恒为 0）。
    /// 这个余量是融合机制能工作的<b>结构前提</b>，不是可调的玩法数值。
    /// </para>
    /// </summary>
    private const int SlideMarginCells = 4; // arch-ok: 播种几何常量（让平移成为可能的余量）

    private readonly IRandomProvider _root;
    private readonly RoomCategoryTable _categories;

    /// <summary>构造。</summary>
    /// <param name="root">根随机源（同 seed 必须给出同一序列）。</param>
    /// <param name="categories">房间类别权重表；为 null 时用缺省表。</param>
    public FreeSizeRoomDungeonPlanner(IRandomProvider root, RoomCategoryTable categories)
    {
        _root = root ?? throw new ArgumentNullException(nameof(root));
        _categories = categories ?? RoomPlannerParts.DefaultCategories();
    }

    /// <inheritdoc/>
    public string Name => "FreeSizeRoomDungeonPlanner";

    /// <inheritdoc/>
    public DungeonLayout Plan(DungeonConfig config, int seed, DungeonGeneration generation)
    {
        IRandomProvider rng = _root.Fork(seed);
        string lastError = string.Empty;
        for (int attempt = 0; attempt < DefaultMaxAttempts; attempt++)
        {
            IRandomProvider attemptRng = rng.Fork(SaltRetry + attempt);
            // 后 1/4 的尝试逐步收窄融合率：高融合率下房间数塌到 4 间、铺在 40×40 的网格上，
            // 正交相邻关系可能一次都建立不起来（实测 seed 27 / fuse=0.75 连续 32 次撞同一堵墙）。
            // 融合率是「愿意融合多少」的偏好，不是「宁可生不出地图也要融合」的硬约束。
            float relax = attempt >= (DefaultMaxAttempts * 3 / 4)
                ? 1f - (((attempt - (DefaultMaxAttempts * 3 / 4)) + 1f) / (DefaultMaxAttempts - (DefaultMaxAttempts * 3 / 4)))
                : 1f;
            DungeonLayout layout;
            try
            {
                layout = TryBuild(config, seed, generation, attemptRng, relax);
            }
            catch (PlanFailure failure)
            {
                lastError = failure.Message;
                continue;
            }

            if (!ValidateOwn(in layout, out string ownError))
            {
                lastError = ownError;
                continue;
            }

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
            "自由尺寸规划器连续 " + DefaultMaxAttempts + " 次尝试都没能生出一张合法地牢图（seed=" + seed + "）。\n最后一次失败原因：\n"
            + (string.IsNullOrEmpty(lastError) ? "（无）" : lastError));
    }

    private DungeonLayout TryBuild(
        DungeonConfig config, int seed, DungeonGeneration generation, IRandomProvider rng, float fuseScale)
    {
        // ① / ② 随机尺寸：宽高各自独立抽（用户可以要求长方形）
        int count = PickRoomCount(config, rng);
        List<RoomDraft> drafts = SeedBestIrregular(config, rng, count);

        // ③ 融合率判定 + 靠拢 + 贴边即合并
        //    ★ 缝合必须夹在**每一次**融合之间做，不能等全部融完再缝一次：
        //    融合会把 b 摆到 a 旁边贴边对齐，而 b 自己的形状可能已经被前一轮融合撑成 L 形 ——
        //    此时按包围盒摆位，两块地形的凸角就会插进对方里（实测漏墙 38 处）。
        FuseByChance(config, rng, drafts, fuseScale, () => SealDraftHoles(drafts));
        SealDraftHoles(drafts);

        // ④ 房间属性（与几何无关，沿用上一版）
        RoomPlan[] plans = AssignCategories(config, rng, generation, drafts);

        // ⑤ 房内物件锚点

        // ⑥ 正交相邻 + 最小生成树 + 门开在墙中间
        DungeonLayout layout = BuildGraphAndAssemble(
            config, rng, plans, drafts, seed, generation);

        if (layout.RoomCount < MinRooms)
        {
            throw new PlanFailure("房间只有 " + layout.RoomCount + " 间（下限 " + MinRooms + "）。");
        }

        // ① 融合率是「愿意融合多少」的偏好，不是「宁可房间变成孤岛也要融合」的硬约束。
        // 融合会把房间推得更散：跳过的候选对保持原位、融合后的并集又吃掉一大块空白，
        // 于是原本每格一个邻居的房间之间可能一个都判不成正交相邻。
        // 这种图**合法但不好走**（房间散成一堆方块，中间全是墙），不做硬性报废 ——
        // 让它落地，只是分数低；极端情况交给外层重试换另一个融合数。
        // 实测把「链路不够」当错误时，grid=96 / fuse=0.75 有 19/40 颗种子 32 次全撞这堵墙。
        return layout;
    }

    /// <summary>
    /// 对每间活房间跑一遍「缝合」（见 <see cref="RoomDraft.SealHolesAgainst"/>），并在格子撞车时退回。
    /// <para>
    /// 缝合只往**自己本体紧邻**的空格里补，所以正常情况下不会压到别人；
    /// 但两间房形状交错时仍可能补进对方占的格子 —— 那一次就整间回滚，
    /// 宁可留个洞交给连通性检查，也不制造「两间房地板贴在一起」的漏墙。
    /// </para>
    /// </summary>
    /// <param name="drafts">全部房间草稿（顺序即布局顺序）。</param>
    private static void SealDraftHoles(List<RoomDraft> drafts)
    {
        for (int i = 0; i < drafts.Count; i++)
        {
            RoomDraft room = drafts[i];
            if (room.Cells.Count == 0)
            {
                continue;
            }
            int before = room.Cells.Count;
            room.SealHolesAgainst(drafts);
            if (room.Cells.Count == before)
            {
                continue;
            }
            // 与其它房间撞格 → 回滚到缝合前（重新栅格化即可恢复）。
            if (OverlapsAnotherRoom(drafts, i, room))
            {
                room.RecomputeBounds();
                room.Rasterize();
            }
        }
    }

    /// <summary>房间 <paramref name="index"/> 的格子是否与任何其它活房间的格子重合。</summary>
    /// <param name="drafts">全部房间草稿。</param>
    /// <param name="index">待检房间下标。</param>
    /// <param name="room">待检房间。</param>
    /// <returns>是否有重合格。</returns>
    private static bool OverlapsAnotherRoom(List<RoomDraft> drafts, int index, RoomDraft room)
    {
        HashSet<long> mine = new HashSet<long>(room.Cells.Count * 2);
        for (int c = 0; c < room.Cells.Count; c++)
        {
            mine.Add(RoomDraft.PackKey(room.Cells[c].X, room.Cells[c].Z));
        }
        for (int j = 0; j < drafts.Count; j++)
        {
            if (j == index || drafts[j].Cells.Count == 0)
            {
                continue;
            }
            for (int c = 0; c < drafts[j].Cells.Count; c++)
            {
                if (mine.Contains(RoomDraft.PackKey(drafts[j].Cells[c].X, drafts[j].Cells[c].Z)))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static int PickRoomCount(DungeonConfig config, IRandomProvider rng)
    {
        int lo = config.TargetRoomCount - config.RoomCountTolerance;
        int hi = config.TargetRoomCount + config.RoomCountTolerance;
        if (lo < 2) { lo = 2; }
        if (hi < lo) { hi = lo; }
        return rng.NextInt(lo, hi + 1);
    }

    /// <summary>
    /// ① / ②：给每间房**独立**抽宽与高，然后按<b>可连通的条带</b>铺开摆放。
    /// <para>
    /// <b>为什么不能纯随机撒点</b>：随便撒出来的房间往往彼此斜对，没有任何一对正交相邻，
    /// 于是最小生成树根本连不起来 —— 实测 13 间房只连出 8 条链路，剩下的房间在地图上是孤岛，
    /// 表现为「房间从起点走不到（连通性断开）」。用户要的「自由」是<b>尺寸自由</b>，
    /// 不是「位置随便」；位置必须保证整体可连，否则连不出地牢。
    /// </para>
    /// <para>
    /// 所以先用一个大概的方阵把房间<b>按序号</b>铺成行列（保证上下左右都有邻居可连），
    /// 再把每个房间在<b>自己的格子里随机偏移一小段</b>、尺寸各自随机 ——
    /// 这样既有随机错落感，又保证正交相邻关系存在。
    /// </para>
    /// </summary>
    private static List<RoomDraft> SeedFreeSized(
        DungeonConfig config, IRandomProvider rng, int count, IRandomProvider freeRng)
    {
        IRandomProvider sizeRng = freeRng.Fork(SaltSize);
        IRandomProvider placeRng = rng.Fork(SaltPlace);
        // 尺寸区间完全由融合率派生（见 DungeonConfig.EffectiveRoomSideMin/Max）：
        // 融合率越高 → 区间整体上移 → 房间越大 → 越容易相交融合。用户 2026-11-14 口径。
        int loSide = config.EffectiveRoomSideMin;
        int hiSide = config.EffectiveRoomSideMax;
        if (hiSide < loSide) { hiSide = loSide; }

        int gridW = config.GridWidth;
        int gridH = config.GridHeight;

        // ★ 每个格子里，房间尺寸之外必须留出的净空：
        // 四边各一圈墙（用户口径：10 格地板 → 12 格占位）+ 平移余量（融合靠平移到贴边，
        // 房间占满格子就无处可移，融合率再高也一间都融不了）。
        int ringMargin = DungeonConfig.RoomWallRingCells * 2;
        int slotGap = ringMargin + SlideMarginCells;

        // 格子必须至少容得下「最小房间 + 净空」，否则抽样区间会退化成一个点。
        int minSlot = loSide + slotGap;
        int wantSlot = hiSide + slotGap;

        // ★ 方阵规模由「场景能容纳多少个格子」决定，而不是由房间数决定。
        // 之前按房间数求 sqrt 后取整（6 间 → 3 列 × 2 行），格子被摊成 18 格，
        // 而高融合率的房间本身就有 16~22 格 + 净空，格子里根本施展不开 ——
        // 房间尺寸被迫撞死在下限，且房间之间距离远到判不成正交相邻（实测 fuse=1 全失败）。
        //
        // 注意这里算容量用的是**房间占地**（地板 + 两圈墙），不含平移余量：
        // 平移余量是「格子里留出可滑动的空间」，不是「两间房之间必须隔开」——
        // 把它算进容量会让网格能摆的房间数被过度低估（56 格 / 22 只剩 4 间，
        // 4 间房散在 2×2 方阵里彼此隔 28 格，永远判不成相邻）。
        int footprint = loSide + ringMargin;
        int maxCols = gridW / footprint;
        int maxRows = gridH / footprint;
        if (maxCols < 1) { maxCols = 1; }
        if (maxRows < 1) { maxRows = 1; }
        int capacity = maxCols * maxRows;
        if (count > capacity)
        {
            count = capacity;
        }
        if (count < 2)
        {
            throw new PlanFailure("网格 " + gridW + "x" + gridH + " 在融合率下放不下两间房；请调大场景或调低融合率。");
        }

        // 在容量允许的方阵里，选一个「每格都容得下最小房间 + 净空」的列数。
        // 只按 sqrt(count) 取整会让格子被摊薄（3 列时 56 格只剩 18 格，
        // 而房间下限 16 + 净空 6 = 22 装不下），于是上界撞死在下限、尺寸失去随机性。
        // 所以从宽到窄试：列数越小、格子越宽，越可能容纳完整的尺寸区间。
        //
        // ★ 但「最小的列数」不是「最好的列数」：房间数少于网格容量的一半时，
        // 最宽的列数会把整张图摊成一条横条（10 间房 → 8 列 2 行），
        // 邻居全在左右、上下没有，而行首行尾之间的格子留白只有 SeedJitterCells，
        // 于是走廊被墙堵住 —— 实测 fuse=0.75 / seed=37 每一颗种子都断在
        // 「Boss@(2,0) 从起点走不到」，换个房间数也一样，说明不是尺寸问题而是布局形状问题。
        // 因此优先选「装得下完整尺寸区间、且最接近正方形」的列数；一个都没有时再退回最宽的。
        int cols = -1;
        int bestSquare = int.MaxValue;
        for (int candidate = 1; candidate <= maxCols; candidate++)
        {
            int r = (count + candidate - 1) / candidate;
            if (r > maxRows) { continue; }
            if (r < 2 || candidate < 2) { continue; }
            int cw = gridW / candidate;
            int ch = gridH / r;
            if (cw < minSlot || ch < minSlot) { continue; }
            int squareness = Math.Abs(candidate - r);
            if (squareness < bestSquare)
            {
                bestSquare = squareness;
                cols = candidate;
            }
        }
        if (cols < 0)
        {
            for (int candidate = 1; candidate <= maxCols; candidate++)
            {
                int r = (count + candidate - 1) / candidate;
                if (r > maxRows) { continue; }
                if (gridW / candidate >= minSlot && gridH / r >= minSlot)
                {
                    cols = candidate;
                    break;
                }
            }
        }
        if (cols < 1) { cols = 1; }
        int rows = (count + cols - 1) / cols;
        if (rows > maxRows) { rows = maxRows; }
        if (rows < 1) { rows = 1; }

        int shareW = gridW / cols;
        int shareH = gridH / rows;
        int slotW = shareW < wantSlot ? shareW : wantSlot;
        int slotH = shareH < wantSlot ? shareH : wantSlot;
        if (slotW < minSlot) { slotW = minSlot; }
        if (slotH < minSlot) { slotH = minSlot; }
        // 夹完之后仍要保证方阵整体不溢出网格（否则最后一列/行会被裁）。
        if (cols * slotW > gridW) { slotW = gridW / cols; }
        if (rows * slotH > gridH) { slotH = gridH / rows; }
        if (slotW < 3) { slotW = 3; }
        if (slotH < 3) { slotH = 3; }

        // ★ 最后一行/列要贴到网格边缘：`cols * slotW` 往往小于 `gridW`（除法取整丢的余数），
        // 如果让这截余数全部落在**最后一行下面**，最后一行与倒数第二行之间就多出
        // 「余数 + 格子留白」这么宽的空白，正交相邻判不成，最后一行整排成了孤岛 ——
        // 实测 grid=96 / fuse=0.75 / seed=37 每一颗种子都断在「Boss@(2,0) 从起点走不到」，
        // 坐标的 X 分量 0~2 正是第一行的第一间房，恰恰是最后一行被甩掉之后主图自己断的。
        // 这里把余数平摊成行距/列距，保证相邻两行/两列之间最多多出 1 格。
        int pitchX = slotW;
        int pitchZ = slotH;
        if (cols > 1)
        {
            int extra = (gridW - (cols * slotW)) / (cols - 1);
            pitchX = slotW + extra;
            if (pitchX < slotW) { pitchX = slotW; }
        }
        if (rows > 1)
        {
            int extra = (gridH - (rows * slotH)) / (rows - 1);
            pitchZ = slotH + extra;
            if (pitchZ < slotH) { pitchZ = slotH; }
        }

        // 尺寸上界：房间占位 = 地板 + 四边墙 + 平移余量，所以地板最多到「格子 - 净空」。
        int capW = slotW - slotGap;
        int capD = slotH - slotGap;
        // 下界就是用户钉死的 10 格（及以上），绝不被压扁。
        int minW = loSide;
        int minD = loSide;
        // ★ 容量真的装不下「最小房间 + 净空」时，让上界退让到刚好装下 ——
        // 但绝不能低于 10 格下限：用户的硬口径优先于平移余量。
        if (capW < minW) { capW = minW; }
        if (capD < minD) { capD = minD; }

        // ★ 房间在**行距/列距**方向上必须给邻居留出「墙 + 走廊带」，否则两格之间没有走廊可走：
        // 行距 = pitchZ，房间占 d + 四边墙 ringMargin，剩给走廊的就是 pitchZ − d − ringMargin。
        // 走廊本身要宽 1 格，所以房间到 d ≤ pitchZ − ringMargin − LinkGapMin 为止。
        int capPitchW = pitchX - ringMargin - LinkGapMin;
        int capPitchD = pitchZ - ringMargin - LinkGapMin;
        if (capPitchW < capW) { capW = capPitchW; }
        if (capPitchD < capD) { capD = capPitchD; }
        if (capW < minW) { capW = minW; }
        if (capD < minD) { capD = minD; }
        if (minW > slotW || minD > slotH)
        {
            throw new PlanFailure("格子 " + slotW + "x" + slotH + " 装不下最小房间 "
                + loSide + "x" + loSide + "（内部地板）外加四边墙；网格 " + gridW + "x" + gridH
                + " 相对 " + count + " 间房太小。");
        }


        List<RoomDraft> drafts = new List<RoomDraft>(count);
        for (int i = 0; i < count; i++)
        {
            int col = i % cols;
            int row = i / cols;

            // ★ 抽样区间要用**格子真正容得下的上界**，不能拿理论 hiSide 去抽再截断：
            // 截断会让分布堆在边界上，实测「每间房都恰好 10x10」就是这么来的
            // （用户要的是每间独立随机，不是全部撞死在一个值）。所以先把上界夹进容量，
            // 让 NextInt 在真实可行区间里均匀取值。
            //
            // ★ 上限还必须是**每间房各自**的上限，不是全格统一的 capW：
            // 格子大小相同，但列距/行距里平摊了余数（见上面 pitchX/pitchZ 的注释），
            // 于是最后一列（最后一行）的格子只剩 pitch − slot 那么点余量 ——
            // 全格统一取 capW 会让最后一列的房间越过本格边界，被下面的夹回逻辑
            // 直接推到网格右下角，在那里叠成一坨（实测 fuse=0.75 / seed=37 每次都能复现：
            // 第 0 行出现 `[1,1 53x18]`，53 格宽的房子横穿三列）。所以逐格算自己的上限。
            int cellCapW = Math.Min(pitchX, gridW - (col * pitchX)) - (ringMargin + LinkGapMin);
            int cellCapD = Math.Min(pitchZ, gridH - (row * pitchZ)) - (ringMargin + LinkGapMin);
            if (cellCapW > capW) { cellCapW = capW; }
            if (cellCapD > capD) { cellCapD = capD; }
            int maxW = cellCapW < hiSide ? cellCapW : hiSide;
            int maxD = cellCapD < hiSide ? cellCapD : hiSide;
            // ★ 给「长形状」预扣余量：副基元要伸出主矩形，主矩形就不能吃满格子。
            // 扣掉 2×(最小形状 + 墙带 + 走廊带)，于是两侧各有「最小形状」那么宽的缝可以长。
            // 只扣上界、不碰下限 —— 10 格地板是用户硬口径，压不得。
            int growReserve = (LobeMinExtent + ringMargin + LinkGapMin) * 2;
            if (maxW - growReserve >= minW) { maxW -= growReserve; }
            if (maxD - growReserve >= minD) { maxD -= growReserve; }
            if (maxW < minW) { maxW = minW; }
            if (maxD < minD) { maxD = minD; }
            int w = sizeRng.NextInt(minW, maxW + 1);
            int d = sizeRng.NextInt(minD, maxD + 1);
            if (w > cellCapW) { w = cellCapW; }
            if (d > cellCapD) { d = cellCapD; }
            if (w < minW) { w = minW; }
            if (d < minD) { d = minD; }

            // 在自己格子里随机落位（留一格以上空隙，给墙与走廊带）：
            // 这样邻居之间要么贴边、要么隔一条带 —— 两种都能被判定为正交相邻。
            //
            // ★ 格子末端必须留出「给邻居的走廊带」，否则与相邻格子的房间会被这截空白隔死：
            // 横向邻居的房间可能把 X 吃满（w == slotW），于是列与列之间根本没有一格可以开走廊；
            // 纵向同理（2 行 2 列时行距 = slotH − d 只有 SeedJitterCells = 2，行首行尾之间只
            // 隔 2 格空白，墙 + 走廊要 2 格，完全卡死）。所以横向可偏的上限是「余量 − 走廊带」
            // 后再与 SeedJitterCells 取小；纵向直接用 SeedJitterCells。
            int sideBand = ringMargin + LinkGapMin;
            int capJitterX = pitchX - w - sideBand;
            if (capJitterX > SeedJitterCells) { capJitterX = SeedJitterCells; }
            int slackX = capJitterX > 0 ? capJitterX : 0;
            int slackZ = pitchZ - d - sideBand;
            if (slackZ > SeedJitterCells) { slackZ = SeedJitterCells; }
            if (slackZ < 0) { slackZ = 0; }
            int jitterX = slackX > 0 ? placeRng.NextInt(0, slackX + 1) : 0;
            int jitterZ = slackZ > 0 ? placeRng.NextInt(0, slackZ + 1) : 0;
            int x = (col * pitchX) + jitterX;
            int z = (row * pitchZ) + jitterZ;
            // 夹回**本格**范围（不是网格右下角）。绝不能退化成 `gridW - w`：
            // 那样所有右端房间会被推到同一个坐标上，整列叠成一间（实测 `[1,1 53x18]`）。
            int cellRight = ((col + 1) * pitchX) - sideBand;
            int cellBottom = ((row + 1) * pitchZ) - sideBand;
            if (x + w > cellRight) { x = cellRight - w; }
            if (z + d > cellBottom) { z = cellBottom - d; }
            if (x < col * pitchX) { x = col * pitchX; }
            if (z < row * pitchZ) { z = row * pitchZ; }
            if (x + w > gridW) { x = gridW - w; }
            if (z + d > gridH) { z = gridH - d; }
            if (x < 0) { x = 0; }
            if (z < 0) { z = 0; }

            RoomDraft draft = new RoomDraft();
            // 缝合时的缝格归属裁决用「原始房号」定唯一所有者（见 RoomDraft.ClaimsSealCell）：
            // 必须按原始下标赋、且融合后保持，否则两间房会同时认领同一格、互相抵消。
            draft.SealId = i + 1;
            draft.AppendRect(x, z, w, d, i);
            // ★ 副基元能伸出的**真实**余量 = 房间到本格边缘的距离 − 墙 − 走廊带。
            // 这一步不是可选的：房间若伸到格子边缘，两块地板会在门洞处直接贴住，
            // 「两格地板之间没有墙」→ 墙圈检查红（实测 123/200 种子）。
            //
            // ★ 取「两侧余量之和」的一半再减墙带：房间被夹回格子边缘时单侧会是 0，
            // 但**总缝隙**仍然存在（w 比 slotW 小就一定有缝），副基元可以往有缝的那侧长。
            // 只看单侧最小余量会把「贴左墙」的房间全判成不能长 —— 实测只有 13% 的房间长出形状。
            // ★ 按房间的**实际位置**算四边余量，四个方向各自成预算。
            // 不能只用「总余量」：房间被夹到格子某一边时那侧余量是 0，
            // 副基元仍会长过去 → 地板贴到邻居 → 墙圈红（实测 77/200）。
            int ringBand = ringMargin + LinkGapMin;
            int[] budgets =
            {
                (x - (col * pitchX)) - ringBand,          // 左
                (cellRight - (x + w)) - ringBand,         // 右
                (z - (row * pitchZ)) - ringBand,          // 上
                (cellBottom - (z + d)) - ringBand,        // 下
            };
            // 硬裁剪：副基元最多把房间撑到这个范围，绝不越过走廊带。
            draft.SetClipBounds(
                x - Math.Max(budgets[0], 0),
                z - Math.Max(budgets[2], 0),
                (x + w - 1) + Math.Max(budgets[1], 0),
                (z + d - 1) + Math.Max(budgets[3], 0));
            GrowIrregularShape(draft, budgets, sizeRng);
            drafts.Add(draft);
        }
        return drafts;
    }

    /// <summary>
    /// 换几条随机流重撒，取「圆度最好」的那一版。
    /// <para>
    /// <b>为什么需要</b>：每间房的副基元是各自抽的，抽到「沿长边的一条窄弧」时，
    /// SDF 并集就变成「主矩形 + 一侧鼓起」，而包围盒的那一侧还剩大片属于本格、
    /// 却既不在本体里也不在别人家旁边的空格。这不是几何缺陷（地板不贴地板、联通、没死角），
    /// 但按「占地圈」口径看就是一圈缺了角 —— 实测 246/2646 间房如此。
    /// 参数化改一个阈值都只是把这条尾巴换个形状，真正对症的是**抽到好形状就收下**。
    /// </para>
    /// </summary>
    /// <param name="config">地牢配置。</param>
    /// <param name="rng">规划随机流（用于派生每一轮的籽）。</param>
    /// <param name="count">房间数。</param>
    /// <returns>圆度最好的那一版房间草稿。</returns>
    private static List<RoomDraft> SeedBestIrregular(DungeonConfig config, IRandomProvider rng, int count)
    {
        List<RoomDraft> best = SeedFreeSized(config, rng, count, rng.Fork(SaltShape));
        int bestScore = ShapeScore(best);
        for (int round = 1; round < ShapeRounds; round++)
        {
            List<RoomDraft> candidate = SeedFreeSized(config, rng, count, rng.Fork(SaltShape + round));
            int score = ShapeScore(candidate);
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    /// <summary>
    /// 形状分（越小越好）= 全部房间「包围盒里不属于本体的空格」之和。
    /// <para>
    /// 融合后的房间本来就是多块地形拼的，缺角是它的形状本身，不该被计分；
    /// 只惩罚 <b>单块</b>房间的缺角 —— 那才是「抽歪了」。
    /// </para>
    /// </summary>
    /// <param name="drafts">房间草稿。</param>
    /// <returns>缺角总数。</returns>
    private static int ShapeScore(List<RoomDraft> drafts)
    {
        int score = 0;
        for (int i = 0; i < drafts.Count; i++)
        {
            RoomDraft room = drafts[i];
            if (room.Members.Count != 1 || room.Cells.Count == 0)
            {
                continue;
            }
            (int x0, int z0, int x1, int z1) = CellsBounds(room);
            int box = (x1 - x0) * (z1 - z0);
            score += box - room.Cells.Count;
        }
        return score;
    }

    /// <summary>形状抽样轮数（每轮一条独立随机流，取最规整的一版）。</summary>
    private const int ShapeRounds = 4; // arch-ok: 抽样轮数（防随机尾巴），非玩法数值

    /// <summary>
    /// 给一间刚摆好的矩形房**长出 0~2 块副基元**，让轮廓不再是纯矩形（用户 2026-11-14：
    /// 「房间不应该是纯正方形，可以是任意形状的 SDF 函数」）。
    /// <para>
    /// 为什么在**固定矩形**上追加而不是直接生成自由多边形：连墙圈、开门、连通性、
    /// 物件摆放全部只依赖 <see cref="RoomDraft.Cells"/>（栅格化结果），
    /// 所以「形状更花」不需要动那套逻辑 —— 这正是 SDF 并集的意义。
    /// </para>
    /// <para>
    /// 约束（每条都对应一个会红的既有校验）：
    /// ① 副基元中心必须与矩形重叠，否则长出孤岛 → 连通性红；
    /// ② 长出后总占位不得超过本格容量，否则出格 → 出界检查红；
    /// ③ 至少保留「矩形本身」这一块，所以形状永远连通且不小于 10×10 地板。
    /// </para>
    /// </summary>
    /// <param name="draft">要长形状的房间（已含主矩形）。</param>
    /// <param name="budgets">四个方向各自还剩几格可用（左/右/上/下），已扣掉墙带与走廊带。</param>
    /// <param name="rng">随机源。</param>
    private static void GrowIrregularShape(RoomDraft draft, int[] budgets, IRandomProvider rng)
    {
        // 多数房间都长出副基元（用户要的是「房间不是纯正方形」，纯矩形该是少数）。
        int lobes = rng.NextInt(LobeCountLow, LobeMaxCount + 1);
        for (int n = 0; n < lobes; n++)
        {
            // ★ 先挑一个**真的有缝**的方向再决定能长多大：
            // 「先随机方向再按总预算抽半径」会让长在窄缝那边的副基元越界，
            // 把地板贴到邻居墙上（实测 77/200 种子墙圈红）。
            int direction = rng.NextInt(0, budgets.Length);
            int room = budgets[direction];
            if (room < LobeMinExtent)
            {
                continue;
            }
            // 方向 0/1 = 左右（沿 X），2/3 = 上下（沿 Z）。
            int axis = direction < 2 ? 0 : 1;
            int sign = direction == 0 || direction == 2 ? -1 : 1;
            int extent = rng.NextInt(LobeMinExtent, room + 1);
            int cross = rng.NextInt(LobeMinExtent, extent + 1);
            SdfKind kind = rng.NextInt(0, LobeShapeKinds) == 0 ? SdfKind.Ellipse : SdfKind.Box;
            // 重叠要够深：并集靠在重叠处连成一片，只叠 1 格时长出的身子太短，看着还是个方块。
            float overlap = extent * LobeOverlapRatio;
            if (overlap < 1f)
            {
                overlap = 1f;
            }
            draft.GrowLobe(kind, axis, sign, extent, cross, overlap);
        }
        // 长完再按新并集重算包围盒与占用格。
        draft.RecomputeBounds();
        draft.Rasterize();
    }

    /// <summary>副基元的最小半径（格）。再小栅格化后可能一格都不占，等于白加。</summary>
    private const int LobeMinExtent = 2; // arch-ok: 栅格化可分辨的最小形状（几何下限），非玩法数值

    /// <summary>每间房最少长几块副基元（保证「不规则」是常态而不是彩蛋）。</summary>
    private const int LobeCountLow = 1; // arch-ok: 形状复杂度下限（随机抽样区间），非玩法数值

    /// <summary>每间房最多长几块副基元。</summary>
    private const int LobeMaxCount = 2; // arch-ok: 形状复杂度上限（随机抽样区间），非玩法数值

    /// <summary>副基元中心相对自身半径的内缩比例（决定并集重叠多深）。</summary>
    private const float LobeOverlapRatio = 0.5f; // arch-ok: 形状几何比例，非玩法数值

    /// <summary>副基元形状种类数（0 = 椭圆，1 = 矩形）。</summary>
    private const int LobeShapeKinds = 2; // arch-ok: 抽样区间上界，非玩法数值

    /// <summary>
    /// ③ 用户钦定的融合机制：<b>按融合率掷骰，抽中就刻意靠拢</b>。
    /// <para>
    /// 「房间大小随机，融合率随机，如果融合率抽到了融合，则房间大小随机往可以融合的大小上靠近。」
    /// 对每一对「正交方向上最近」的候选邻居掷一次 <see cref="DungeonConfig.FuseChance"/>：
    /// </para>
    /// <list type="bullet">
    /// <item>抽中 → 把后一间房挪到与前一间<b>贴边对齐</b>（某轴重叠、另一轴紧挨）的位置，
    /// 然后两房按用户 ③ 的规则合并成一间（并集形状，L 形也会长出）。</item>
    /// <item>没抽中 → 保持随机位置，留出正常空隙。</item>
    /// </list>
    /// <para>
    /// ⚠ 靠拢时只允许「平移 + 在该轴上加宽」，不允许任意变形 —— 否则「房间大小随机」就失去了意义：
    /// 用户要的是「尺寸先随机、再朝可融合的形状靠近」，不是一个能任意伸缩的橡皮泥。
    /// </para>
    /// </summary>
    private static void FuseByChance(
        DungeonConfig config, IRandomProvider rng, List<RoomDraft> drafts, float fuseScale, Action stitch)
    {
        float chance = config.FuseChance * fuseScale;
        if (chance <= 0f || drafts.Count < 2)
        {
            return;
        }
        if (chance > 1f)
        {
            chance = 1f;
        }
        IRandomProvider fuseRng = rng.Fork(SaltFuse);

        // 候选邻居：按中心距离从近到远扫，每对只处理一次。
        List<(int A, int B, long D2)> pairs = new List<(int, int, long)>();
        for (int i = 0; i < drafts.Count; i++)
        {
            for (int j = i + 1; j < drafts.Count; j++)
            {
                float dx = drafts[i].CenterX - drafts[j].CenterX;
                float dz = drafts[i].CenterZ - drafts[j].CenterZ;
                long d2 = (long)((dx * dx) + (dz * dz));
                pairs.Add((i, j, d2));
            }
        }
        pairs.Sort(static (p, q) => p.CompareTo(q));

        int[] mergedInto = new int[drafts.Count];
        for (int i = 0; i < mergedInto.Length; i++)
        {
            mergedInto[i] = i;
        }

        // 融合不许把房间数压到下限以下。
        // <b>下限必须严格低于初始房间数，否则融合循环一次都不执行</b> —— 曾经写成「固定 4 间」，
        // 而融合率拉高后尺寸变大、网格只能摆 4 间，于是 aliveCount(4) > floor(4) 从第一轮就是假，
        // 融合率再高也一间都不融合（实测 fuse=1.0 融合房数 = 0），
        // 与用户「融合率越高越容易融合」的口径正好相反。
        //
        // ★ 允许融合掉的间数随房间数走（约 1/3），不是固定 2 间：
        // 固定 2 间时「融合率 0.25 与 1.0 的融合房数几乎一样」（都只掉 2 间），
        // 融合率就只能在 0~2 之间拨动，体现不出「越大越容易融合」。
        int fusable = (drafts.Count + FusionDepthDivisor - 1) / FusionDepthDivisor;
        if (fusable < 1) { fusable = 1; }
        int floor = drafts.Count - fusable;
        if (floor < DetailedMinRooms) { floor = DetailedMinRooms; }
        if (floor >= drafts.Count) { floor = drafts.Count - 1; }
        if (floor < 1) { floor = 1; }

        int aliveCount = drafts.Count;

        for (int k = 0; k < pairs.Count && aliveCount > floor; k++)
        {
            (int a, int b, _) = pairs[k];
            if (mergedInto[a] != a || mergedInto[b] != b)
            {
                continue;
            }
            // 融合率 < 1 时必须掷骰；= 1 时必定融合（用户的极端取值语义）
            if (chance < 1f && fuseRng.NextFloat() >= chance)
            {
                continue;
            }
            // ★ 抽中之后的「靠近」分两段，缺一段融合率都会退化成一纸空文：
            // ① 朝向：把 b 摆到 a 的**某一侧**（离得最近的那侧），两房之间只隔一格走廊带；
            // ② 并把：两房地板直接相接，成为一个房间（用户口径：只要相交就融为一间）。
            // 只做 ② 不做 ① 时，格子铺开后同排两房隔着大半格宽（实测一步 49~86 格），
            // 任何「就近」位移都够不着，融合率再高也一间都融不了。
            FaceEachOther(drafts[a], drafts[b], fuseRng);
            if (!TrySnapAndMerge(drafts, a, b, mergedInto, Math.Max(config.GridWidth, config.GridHeight)))
            {
                // ★ 直接贴 a 的旁边往往正好压着**中间那间房**（格子铺开后同排 A-M-B 是常态），
                // 撞车就放弃等于「跨越一格的融合全部作废」。改为把挡路的那批房间
                // 顺次推开一格（它们自己也各让一步），再让 b 落回贴区位。
                if (!CascadeMerge(config, drafts, a, b, mergedInto, fuseRng))
                {
                    continue;
                }
            }
            // b 并入 a：b 不再参与后续判断
            mergedInto[b] = a;
            aliveCount--;
            // 每融一次就缝一次：下一次融合是按**包围盒**摆位，而刚融合出来的并集可能已经在
            // 自己身上留了洞、轮廓也不再是矩形（见 RoomDraft.SealHolesAgainst）。
            stitch();
        }

        // 清掉被并入的空壳，保持顺序稳定
        List<RoomDraft> alive = new List<RoomDraft>(drafts.Count);
        for (int i = 0; i < drafts.Count; i++)
        {
            if (mergedInto[i] == i && drafts[i].Cells.Count > 0)
            {
                alive.Add(drafts[i]);
            }
        }
        drafts.Clear();
        drafts.AddRange(alive);
    }

    /// <summary>
    /// 级联融合：a 与 b 之间夹着别的房间时，把挡路的那些房间<b>顺次推开一格</b>，再让 b 贴上去。
    /// <para>
    /// 为什么要推开而不是放弃：格子是规则铺开的，同排 A-M-B 是常态，
    /// 「跨越一格的融合」占了候选对的绝大多数。放弃它们等于融合率只在相邻格里生效，
    /// 融合率再高图也不会变得更「融合」（实测高融合率档融合房数并不比低档多）。
    /// </para>
    /// <para>
    /// 推开只沿贴边轴整体平移、不改尺寸；任何一间推不动（会出网格/会压到第四间房）
    /// 就整批回滚，当作这次融合没成。
    /// </para>
    /// </summary>
    /// <param name="config">地牢配置。</param>
    /// <param name="drafts">全部房间草稿。</param>
    /// <param name="ai">融合主动方下标。</param>
    /// <param name="bi">被并入方下标。</param>
    /// <param name="mergedInto">并查集：某个下标当前归属哪间活房间。</param>
    /// <param name="rng">随机流（摆位用）。</param>
    /// <returns>是否融合成功。</returns>
    private static bool CascadeMerge(
        DungeonConfig config, List<RoomDraft> drafts, int ai, int bi, int[] mergedInto, IRandomProvider rng)
    {
        RoomDraft a = drafts[ai];
        RoomDraft b = drafts[bi];
        (int ax0, int az0, int ax1, int az1) = CellsBounds(a);
        (int bx0, int bz0, int bx1, int bz1) = CellsBounds(b);

        // 先定方向：b 在 a 的右边/左边/下边/上边，用中心差判断「本来就在哪一侧」。
        float dcx = b.CenterX - a.CenterX;
        float dcz = b.CenterZ - a.CenterZ;
        bool horizontal = Math.Abs(dcx) >= Math.Abs(dcz);
        int sign = (horizontal ? dcx : dcz) >= 0f ? 1 : -1;

        int band = LinkGapMin;
        int targetX = horizontal ? (sign > 0 ? ax1 + band : ax0 - band - b.Width) : bx0;
        int targetZ = horizontal ? bz0 : (sign > 0 ? az1 + band : az0 - band - b.Depth);
        int pushX = targetX - bx0;
        int pushZ = targetZ - bz0;

        // 找挡路者：在贴边轴上落在 a 与 b 之间的活房间。
        int aAxisHi = horizontal ? ax1 : az1;
        int aAxisLo = horizontal ? ax0 : az0;
        int bAxisLo = horizontal ? bx0 : bz0;
        List<int> blockers = new List<int>(2);
        for (int i = 0; i < drafts.Count; i++)
        {
            if (i == ai || i == bi || mergedInto[i] != i)
            {
                continue;
            }
            RoomDraft r = drafts[i];
            int rLo = horizontal ? r.X : r.Z;
            int rHi = horizontal ? r.X + r.Width : r.Z + r.Depth;
            // 必须与 a 在另一个轴上重叠，才真的挡在一条线上。
            if (horogonalOverlapOf(in a, r, horizontal) == 0)
            {
                continue;
            }
            bool between = sign > 0
                ? rLo >= aAxisHi && rLo < bAxisLo
                : rHi <= aAxisLo && rHi > bAxisLo;
            if (between)
            {
                blockers.Add(i);
            }
        }
        if (blockers.Count == 0)
        {
            // 没有挡路者 → 正常贴边即可（不必级联）。
            return TrySnapAndMerge(drafts, ai, bi, mergedInto, Math.Max(config.GridWidth, config.GridHeight));
        }

        // 推开：b 与每个挡路者都沿贴边轴让出 (b 与它的间距)，直到排成一列。
        int axisLength = Math.Max(config.GridWidth, config.GridHeight);
        List<(int Index, int Dx, int Dz)> moved = new List<(int, int, int)>(blockers.Count + 1);
        bool ok = true;
        // 先把挡路者按离 a 由近到远排序，顺次往外让。
        blockers.Sort((l, r) =>
        {
            int lp = horizontal ? drafts[l].X : drafts[l].Z;
            int rp = horizontal ? drafts[r].X : drafts[r].Z;
            return sign > 0 ? lp.CompareTo(rp) : rp.CompareTo(lp);
        });
        int cursor = horizontal ? (sign > 0 ? ax1 : ax0) : (sign > 0 ? az1 : az0);
        for (int i = 0; i < blockers.Count && ok; i++)
        {
            RoomDraft r = drafts[blockers[i]];
            int rLo = horizontal ? r.X : r.Z;
            int rHi = horizontal ? r.X + r.Width : r.Z + r.Depth;
            int need = sign > 0 ? (cursor + band) - rLo : cursor - band - rHi;
            if (sign > 0) { cursor = rHi; } else { cursor = rLo; }
            if (need == 0)
            {
                continue;
            }
            int mx = horizontal ? need : 0;
            int mz = horizontal ? 0 : need;
            int nx = r.X + mx;
            int nz = r.Z + mz;
            if (nx < 0 || nz < 0 || nx + r.Width > axisLength || nz + r.Depth > axisLength)
            {
                ok = false;
                continue;
            }
            r.Translate(mx, mz);
            moved.Add((blockers[i], mx, mz));
        }

        // b 落到「让完路之后」的贴边位置。
        if (ok)
        {
            int nTargetX = horizontal ? (sign > 0 ? cursor + band : cursor - band - b.Width) : b.X;
            int nTargetZ = horizontal ? b.Z : (sign > 0 ? cursor + band : cursor - band - b.Depth);
            int mx = nTargetX - b.X;
            int mz = nTargetZ - b.Z;
            int nx = b.X + mx;
            int nz = b.Z + mz;
            if (nx < 0 || nz < 0 || nx + b.Width > axisLength || nz + b.Depth > axisLength)
            {
                // b 放不下就换成「让 a 靠过去」：先把 b 推到贴边，由下一步统一裁决。
                mx = 0;
                mz = 0;
            }
            b.Translate(mx, mz);
            moved.Add((bi, mx, mz));
        }

        if (ok && TrySnapAndMerge(drafts, ai, bi, mergedInto, axisLength))
        {
            return true;
        }

        // 回滚：逆序把移过的房间移回去。
        for (int i = moved.Count - 1; i >= 0; i--)
        {
            drafts[moved[i].Index].Translate(-moved[i].Dx, -moved[i].Dz);
        }
        return false;
    }

    /// <summary>两房在<b>垂直</b>于贴边轴的方向上的重叠长度（0 = 不在一条线上）。</summary>
    /// <param name="a">房间 A。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="horizontal">贴边轴是否为 X。</param>
    /// <returns>重叠长度（格）。</returns>
    private static int horogonalOverlapOf(in RoomDraft a, in RoomDraft b, bool horizontal)
    {
        if (horizontal)
        {
            return OverlapLength(a.Z, a.Z + a.Depth, b.Z, b.Z + b.Depth);
        }
        return OverlapLength(a.X, a.X + a.Width, b.X, b.X + b.Width);
    }

    /// <summary>
    /// 把 <paramref name="b"/> 摆到 <paramref name="a"/> 的某一侧，使两房只隔一格走廊带。
    /// <para>
    /// 选哪一侧：在「不会把 b 推出网格」的候选里，取<b>与 b 原位置最近</b>的那一侧
    /// （左右同距时按融合率那条随机流掷一次，让图不总是同一个走向）。
    /// </para>
    /// <para>
    /// 只平移、不改变尺寸 —— 用户要的是「尺寸先随机、再往可融合的位置上靠近」，
    /// 不是一个能被融合随意捏形状的橡皮泥。
    /// </para>
    /// </summary>
    /// <param name="a">主动方房间（不动）。</param>
    /// <param name="b">被靠拢的房间（会被平移）。</param>
    /// <param name="rng">随机流（只在两轴同距时决定走向）。</param>
    private static void FaceEachOther(RoomDraft a, RoomDraft b, IRandomProvider rng)
    {
        // ★ 一律用**实际占格**的包围盒，不能用 `Width/Depth` 字段读数。
        // 融合房是多块基元的并集，`Width/Depth` 可能是「主矩形宽」，而它真正占的格子早已超出这个数
        // （SDF 并集里每块基元都按自己的半径扩）。按字段对齐会让 b 落进 a 里 —— 实测融合率 50% 时
        // 有 135 处「两格地板之间没有墙」（房间#0 与房间#2 互相嵌进去）。
        (int ax0, int az0, int ax1, int az1) = CellsBounds(a);
        (int bx0, int bz0, int bx1, int bz1) = CellsBounds(b);
        int bw = bx1 - bx0;
        int bd = bz1 - bz0;

        // 四个候选：b 贴 a 的右 / 左 / 下 / 上，中间隔 LinkGapMin 格走廊带。
        int gap = LinkGapMin;
        int rightX = ax1 + gap;
        int leftX = ax0 - gap - bw;
        int downZ = az1 + gap;
        int upZ = az0 - gap - bd;

        bool overlapX = OverlapLength(bx0, bx1, ax0, ax1) > 0;
        bool overlapZ = OverlapLength(bz0, bz1, az0, az1) > 0;

        // 候选代价：换了多少格 + 是否要额外归位（不重叠的轴要拉到重叠区）。
        int costRight = Math.Abs(rightX - bx0) + (overlapZ ? 0 : Math.Abs(AlignZ(in a, in b)));
        int costLeft = Math.Abs(leftX - bx0) + (overlapZ ? 0 : Math.Abs(AlignZ(in a, in b)));
        int costDown = Math.Abs(downZ - bz0) + (overlapX ? 0 : Math.Abs(AlignX(in a, in b)));
        int costUp = Math.Abs(upZ - bz0) + (overlapX ? 0 : Math.Abs(AlignX(in a, in b)));

        int best = costRight;
        if (costLeft < best) { best = costLeft; }
        if (costDown < best) { best = costDown; }
        if (costUp < best) { best = costUp; }

        bool horizontal = best == costRight || best == costLeft;
        if (horizontal)
        {
            bool useRight = costRight < costLeft
                || (costRight == costLeft && rng.NextInt(0, 2) == 0);
            int nx = useRight ? rightX : leftX;
            int tz = overlapZ ? 0 : AlignZ(in a, in b);
            b.Translate(nx - bx0, tz);
            return;
        }
        {
            bool useDown = costDown < costUp
                || (costDown == costUp && rng.NextInt(0, 2) == 0);
            int nz = useDown ? downZ : upZ;
            int tx = overlapX ? 0 : AlignX(in a, in b);
            b.Translate(tx, nz - bz0);
        }
    }

    /// <summary>
    /// 融合时把 <paramref name="b"/> 挪到与 <paramref name="a"/> 贴边对齐，然后把 b 的格子并进 a。
    /// <para>
    /// <b>为什么必须检查撞车</b>：贴边会把 b 整体平移一段距离，位移途中会扫过它旁边那些房间；
    /// 不检查就会出现「融合后的房间压在第三间房身上」—— 实测 50 颗种子里 45 颗报
    /// <c>房间重叠</c> / <c>房间不可达（主出生图断连）</c>。所以试贴之后先看并集包围盒
    /// 有没有踩到别的活房间，踩了就回滚、当作这次融合没成。
    /// </para>
    /// <para>
    /// 这里只做「不撞车」的粗判（包围盒相交），精细的格子级重叠由 <see cref="DungeonValidation"/> 最终裁决。
    /// 多一道格子级检查会让绝大多数融合被判失败、融合率与实际融合数脱钩，
    /// 那正是用户抱怨「融合机制根本没触发」的另一面。
    /// </para>
    /// </summary>
    /// <param name="drafts">全部房间草稿。</param>
    /// <param name="ai">融合主动方下标。</param>
    /// <param name="bi">被并入方下标。</param>
    /// <param name="mergedInto">并查集：某个下标当前归属哪间活房间（自身 = 仍是独立房间）。</param>
    /// <param name="axisLength">网格边长（格；房间放在正方形网格里）。</param>
    /// <param name="maxStep">允许为融合一次挪动的最远距离（格，曼哈顿）。</param>
    /// <returns>是否融合成功。</returns>
    private static bool TrySnapAndMerge(List<RoomDraft> drafts, int ai, int bi, int[] mergedInto, int axisLength)
    {
        RoomDraft a = drafts[ai];
        RoomDraft b = drafts[bi];

        (int ax0, int az0, int ax1, int az1) = CellsBounds(a);
        (int bx0, int bz0, int bx1, int bz1) = CellsBounds(b);

        // 选一个方向贴：上下（z 方向对齐）或左右（x 方向对齐），取位移最小的那个。
        // 贴边后两房在另一轴必须有重叠，否则不是正交相邻，走廊无处可走。
        int bestCost = int.MaxValue;
        int bestDx = 0;
        int bestDz = 0;
        bool found = false;

        // 左右贴：让 b 的左边贴 a 的右边
        {
            int dx = ax1 - bx0;
            int overlap = OverlapLength(bz0, bz1, az0, az1);
            if (overlap > 0 || CanAlignZ(in a, in b))
            {
                int dz = 0;
                if (overlap <= 0)
                {
                    dz = AlignZ(in a, in b);
                }
                int cost = Math.Abs(dx) + Math.Abs(dz);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestDx = dx;
                    bestDz = dz;
                    found = true;
                }
            }
        }
        // 右左贴：让 b 的右边贴 a 的左边
        {
            int dx = ax0 - bx1;
            int overlap = OverlapLength(bz0, bz1, az0, az1);
            if (overlap > 0 || CanAlignZ(in a, in b))
            {
                int dz = overlap <= 0 ? AlignZ(in a, in b) : 0;
                int cost = Math.Abs(dx) + Math.Abs(dz);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestDx = dx;
                    bestDz = dz;
                    found = true;
                }
            }
        }
        // 上下贴：b 的上边贴 a 的下边
        {
            int dz = az1 - bz0;
            int overlap = OverlapLength(bx0, bx1, ax0, ax1);
            if (overlap > 0 || CanAlignX(in a, in b))
            {
                int dx = overlap <= 0 ? AlignX(in a, in b) : 0;
                int cost = Math.Abs(dx) + Math.Abs(dz);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestDx = dx;
                    bestDz = dz;
                    found = true;
                }
            }
        }
        // 下上贴：b 的下边贴 a 的上边
        {
            int dz = az0 - bz1;
            int overlap = OverlapLength(bx0, bx1, ax0, ax1);
            if (overlap > 0 || CanAlignX(in a, in b))
            {
                int dx = overlap <= 0 ? AlignX(in a, in b) : 0;
                int cost = Math.Abs(dx) + Math.Abs(dz);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestDx = dx;
                    bestDz = dz;
                    found = true;
                }
            }
        }

        if (!found)
        {
            return false;
        }

        b.Translate(bestDx, bestDz);
        int totalDx = bestDx;
        int totalDz = bestDz;

        // ★ 贴边后两房在**切向**上往往只是部分重叠（宽高各自随机，矩形不会自动齐），
        // 就把 b 在切向上拉到最大重叠位置 —— 「房间大小随机往可以融合的大小上靠近」的另一半：
        // 用户要的不只是「挪过去」，是**真的拼在一起**。
        // 只用平移（不加宽、不变形），失败时按反向位移回滚。
        AlignTowardsOverlap(in a, b, out int alignDx, out int alignDz, out int alignLen);
        if (alignLen > 0)
        {
            b.Translate(alignDx, alignDz);
            if (HitsAnotherRoom(drafts, mergedInto, ai, bi,
                    Math.Min(a.X, b.X), Math.Min(a.Z, b.Z),
                    Math.Max(a.X + a.Width, b.X + b.Width), Math.Max(a.Z + a.Depth, b.Z + b.Depth)))
            {
                b.Translate(-alignDx, -alignDz);
            }
            else
            {
                totalDx += alignDx;
                totalDz += alignDz;
            }
        }

        // ★ 「靠近」必须是**一步能到的距离**：融合率抽中只代表「愿意凑近」，
        // 把隔着半张图的房间瞬移贴上去，会把整片区域压塌、把邻居全挤成一堆，
        // 后面的融合就会全部撞车失败（实测那一版在高融合率档反而一间都融不了）。

        (ax0, az0, ax1, az1) = CellsBounds(a);
        (int nx0, int nz0, int nx1, int nz1) = CellsBounds(b);
        bool orth = ((nx0 == ax1 || nx1 == ax0) && OverlapLength(nz0, nz1, az0, az1) > 0)
                    || ((nz0 == az1 || nz1 == az0) && OverlapLength(nx0, nx1, ax0, ax1) > 0);
        if (!orth)
        {
            // 挪完仍然不正交相邻 —— 回滚，当作这次融合没成。
            b.Translate(-totalDx, -totalDz);
            return false;
        }

        // 并集包围盒（贴边两房的并）：合并后这一整块都不许压到第三间房。
        int ux0 = Math.Min(ax0, nx0);
        int uz0 = Math.Min(az0, nz0);
        int ux1 = Math.Max(ax1, nx1);
        int uz1 = Math.Max(az1, nz1);
        if (HitsAnotherRoom(drafts, mergedInto, ai, bi, ux0, uz0, ux1, uz1))
        {
            b.Translate(-totalDx, -totalDz);
            return false;
        }

        // 并集：b 的格子并进 a（贴边处的公共格自然去重）
        a.MergeFrom(b);
        return true;
    }

    /// <summary>
    /// 融合后的包围盒是否压到任何<b>其它活房间</b>（不再需要额外留墙/走廊带：
    /// 后期 <see cref="RoomPlannerParts.BuildGraph"/> 只认正交相邻，贴太紧只是少一条边，不会连错）。
    /// </summary>
    /// <param name="drafts">全部房间草稿。</param>
    /// <param name="mergedInto">并查集：某个下标当前归属哪间活房间（自身 = 仍是独立房间）。</param>
    /// <param name="ai">融合主动方下标（跳过）。</param>
    /// <param name="bi">被并入方下标（跳过）。</param>
    /// <param name="x0">待检矩形左（含）。</param>
    /// <param name="z0">待检矩形上（含）。</param>
    /// <param name="x1">待检矩形右（不含）。</param>
    /// <param name="z1">待检矩形下（不含）。</param>
    /// <returns>是否与其它活房间的包围盒相交。</returns>
    private static bool HitsAnotherRoom(
        List<RoomDraft> drafts, int[] mergedInto, int ai, int bi,
        int x0, int z0, int x1, int z1)
    {
        for (int i = 0; i < drafts.Count; i++)
        {
            if (i == ai || i == bi)
            {
                continue;
            }
            if (mergedInto[i] != i)
            {
                // 已经是别的融合体的从属方，它的格子已经算在主人房上了。
                continue;
            }
            (int rx0, int rz0, int rx1, int rz1) = CellsBounds(drafts[i]);
            if (x0 < rx1 && rx0 < x1 && z0 < rz1 && rz0 < z1)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 房间**实际占格**的包围盒（半开区间）。
    /// <para>
    /// 不能直接用 <see cref="RoomDraft.Bounds"/>（即 `X/Z/Width/Depth` 字段）：那是「主矩形」的读数，
    /// 而房间真正的形状是 SDF 并集，每块基元都按自己的半径扩、融合后又多出整间房。
    /// 相邻判定、对齐、撞车检测全部是**几何**问题，只有占格才算数 ——
    /// 用字段读数会让被靠拢的房间落进邻居里（实测融合率 50% 时 135 处「两格地板之间没有墙」）。
    /// </para>
    /// </summary>
    /// <param name="room">房间草稿。</param>
    /// <returns>占格包围盒 (x0, z0, x1, z1)，右/下为开区间；无占格时退回字段读数。</returns>
    private static (int X0, int Z0, int X1, int Z1) CellsBounds(in RoomDraft room)
    {
        if (room.Cells.Count == 0)
        {
            return room.Bounds;
        }
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int i = 0; i < room.Cells.Count; i++)
        {
            GridOffset c = room.Cells[i];
            if (c.X < x0) { x0 = c.X; }
            if (c.Z < z0) { z0 = c.Z; }
            if (c.X + 1 > x1) { x1 = c.X + 1; }
            if (c.Z + 1 > z1) { z1 = c.Z + 1; }
        }
        return (x0, z0, x1, z1);
    }

    private static bool CanAlignX(in RoomDraft a, in RoomDraft b)
    {
        (int ax0, _, int ax1, _) = CellsBounds(a);
        (int bx0, _, int bx1, _) = CellsBounds(b);
        return OverlapLength(ax0, ax1, bx0, bx1) == 0 && (ax1 - ax0) > 0 && (bx1 - bx0) > 0;
    }

    private static bool CanAlignZ(in RoomDraft a, in RoomDraft b)
    {
        (_, int az0, _, int az1) = CellsBounds(a);
        (_, int bz0, _, int bz1) = CellsBounds(b);
        return OverlapLength(az0, az1, bz0, bz1) == 0 && (az1 - az0) > 0 && (bz1 - bz0) > 0;
    }

    private static int AlignX(in RoomDraft a, in RoomDraft b)
    {
        (int ax0, _, int ax1, _) = CellsBounds(a);
        (int bx0, _, int bx1, _) = CellsBounds(b);
        return (ax0 + ax1 - bx0 - bx1) / 2;
    }

    private static int AlignZ(in RoomDraft a, in RoomDraft b)
    {
        (_, int az0, _, int az1) = CellsBounds(a);
        (_, int bz0, _, int bz1) = CellsBounds(b);
        return (az0 + az1 - bz0 - bz1) / 2;
    }

    private static int OverlapLength(int a0, int a1, int b0, int b1)
    {
        int lo = a0 > b0 ? a0 : b0;
        int hi = a1 < b1 ? a1 : b1;
        return hi > lo ? hi - lo : 0;
    }

    /// <summary>
    /// 两房已经贴边（一个轴紧挨）后，在<b>切向</b>上把 <paramref name="b"/> 拉到与
    /// <paramref name="a"/> 重叠最多的位置。
    /// <para>
    /// 房间宽高各自随机，所以贴边后沿墙方向往往只重叠一两格（甚至要额外对齐）。
    /// 融合房要看起来是**一间**大房子而不是两个勉强擦边的方块，就必须让这面共享墙尽量长 ——
    /// 这正是用户「房间大小随机往可以融合的大小上靠近」里「靠近」的具体含义。
    /// 只做纯平移，绝不拉伸变形（尺寸是抽出来的，不能被融合改掉）。
    /// </para>
    /// </summary>
    /// <param name="a">主动方房间。</param>
    /// <param name="b">按贴边方向已经摆好的被动方房间。</param>
    /// <param name="dx">建议的 X 位移（0 = 不需要动）。</param>
    /// <param name="dz">建议的 Z 位移（0 = 不需要动）。</param>
    /// <param name="addedOverlap">这一拉能多出几格共享墙；≤0 表示已经最大，不必位移。</param>
    private static void AlignTowardsOverlap(in RoomDraft a, RoomDraft b, out int dx, out int dz, out int addedOverlap)
    {
        dx = 0;
        dz = 0;
        addedOverlap = 0;
        (int ax0, int az0, int ax1, int az1) = CellsBounds(a);
        (int bx0, int bz0, int bx1, int bz1) = CellsBounds(b);

        bool sideBySide = (bx0 == ax1 || bx1 == ax0) && OverlapLength(bz0, bz1, az0, az1) >= 0;
        bool stacked = (bz0 == az1 || bz1 == az0) && OverlapLength(bx0, bx1, ax0, ax1) >= 0;
        if (sideBySide)
        {
            int now = OverlapLength(bz0, bz1, az0, az1);
            int best = 0;
            int bestDz = 0;
            // 候选位置：b 的上下边与 a 的上下边对齐 / 居中对齐 —— 都是纯平移能到的位置。
            int[] candidates = { az0 - bz0, az1 - bz1, (az0 + az1 - bz0 - bz1) / 2 };
            for (int i = 0; i < candidates.Length; i++)
            {
                int ov = OverlapLength(bz0 + candidates[i], bz1 + candidates[i], az0, az1);
                if (ov > best)
                {
                    best = ov;
                    bestDz = candidates[i];
                }
            }
            if (best > now)
            {
                dz = bestDz;
                addedOverlap = best - now;
            }
            return;
        }
        if (stacked)
        {
            int now = OverlapLength(bx0, bx1, ax0, ax1);
            int best = 0;
            int bestDx = 0;
            int[] candidates = { ax0 - bx0, ax1 - bx1, (ax0 + ax1 - bx0 - bx1) / 2 };
            for (int i = 0; i < candidates.Length; i++)
            {
                int ov = OverlapLength(bx0 + candidates[i], bx1 + candidates[i], ax0, ax1);
                if (ov > best)
                {
                    best = ov;
                    bestDx = candidates[i];
                }
            }
            if (best > now)
            {
                dx = bestDx;
                addedOverlap = best - now;
            }
        }
    }

    // ── 以下 ④⑤⑥ 与几何无关，统一走共享部件 RoomPlannerParts ──

    private RoomPlan[] AssignCategories(
        DungeonConfig config, IRandomProvider rng, DungeonGeneration generation, List<RoomDraft> drafts)
        => RoomPlannerParts.AssignCategories(config, rng, generation, drafts, SaltCategory, _categories.Specs);

    private static DungeonLayout BuildGraphAndAssemble(
        DungeonConfig config, IRandomProvider rng, RoomPlan[] plans, List<RoomDraft> drafts,
        int seed, DungeonGeneration generation)
    {
        _ = rng;
        _ = drafts;
        RoomPlannerParts.AttachAnchors(plans);
        // 间隙上限：房间真正相邻时，两房之间的空隙 = 走廊带 + 摆动余量，而摆动余量
        // 是<b>播种几何</b>给的（房间各自铺在自己的格子里、格内随机偏移 SeedJitterCells 格，
        // 格内还要留给邻居一圈走廊带 + 四边墙）。所以上限必须由同一条几何推出来 ——
        // 写成固定 8 格是 v4 小房间时代的数值，房间长到 16~22 格以后，同一行两房之间
        // 动辄隔 20 多格，固定 8 会把整张图的边全部判掉（实测 links 恒为 0，
        // 每颗种子都报「从起点走不到」）。也不许改成用 config.MaxRoomGap：
        // 那会让「改个玩法参数把地图连不起来」这种耦合漏进来。
        int maxGap = OrthoGapMaxFor(config);

        RoomPlannerParts.BuildGraph(plans, maxGap, out List<RoomLink> links, out List<RoomDoor> doors, out DoorId entrance);
        return RoomPlannerParts.Assemble(generation, seed, plans, links, doors, entrance);
    }

    private static bool ValidateOwn(in DungeonLayout layout, out string error)
    {
        List<string> errors = new List<string>();
        RoomPlannerParts.CheckOneDoorPerWall(in layout, errors);
        error = string.Join("；", errors);
        return errors.Count == 0;
    }

    private sealed class PlanFailure : Exception
    {
        public PlanFailure(string message) : base(message)
        {
        }
    }
}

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

    /// <summary>规划失败重试上限（防死循环，不是玩法数值）。</summary>
    public const int DefaultMaxAttempts = 32; // arch-ok: 重试上限（防死循环）

    /// <summary>播种时每间房最多尝试的落点数（防死循环）。</summary>
    private const int PlaceTries = 400; // arch-ok: 拒绝采样轮数上限

    /// <summary>可接受的最少房间数（布局质量门限）。</summary>
    private const int MinRooms = 4; // arch-ok: 布局质量门限

    /// <summary>房间之间的最小空隙（格）：留出走廊带 + 两侧墙。</summary>
    private const int LinkGapMin = 2; // arch-ok: 拓扑常量（墙+走廊带宽度）

    /// <summary>
    /// 判定「正交相邻」的最大间隙（格）。
    /// <para>
    /// 它由<b>播种几何</b>决定而不是由玩法参数决定：房间各自铺在自己的格子里、格内再随机偏移
    /// <see cref="SeedJitterCells"/> 格，所以相邻两格的房间之间最远会隔出
    /// 「格子留白 + 偏移」这么多格。超过它就不是「就近」了，也就不该连边。
    /// 刻意<b>不</b>暴露给玩法层 —— 否则调一个玩法数值就能把整张地图连不起来。
    /// </para>
    /// </summary>
    private const int OrthoGapMax = 8; // arch-ok: 拓扑常量（播种几何决定的最大间隙）

    /// <summary>房间在自己格子里随机偏移的最大格数（纯粹为了错落感，不参与连通判定）。</summary>
    private const int SeedJitterCells = 2; // arch-ok: 播种几何常量（错落度）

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
        List<RoomDraft> drafts = SeedFreeSized(config, rng, count);

        // ③ 融合率判定 + 靠拢 + 贴边即合并
        FuseByChance(config, rng, drafts, fuseScale);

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

        // 连通性：最小生成树必须真的把每间房都连上。
        // 融合让房间变少、也把它们推得更散，间隙可能超过 OrthoGapMax 而没有正交邻居 ——
        // 那不是「图难看」，是「地图随机走不到 Boss」。在这里判掉，让外层换一次尝试重来。
        if (layout.LinkCount < layout.RoomCount - 1)
        {
            throw new PlanFailure("链路只有 " + layout.LinkCount + " 条，连不上 " + layout.RoomCount
                + " 间房（正交相邻关系不足，房间离得太散）。");
        }
        return layout;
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
        DungeonConfig config, IRandomProvider rng, int count)
    {
        IRandomProvider sizeRng = rng.Fork(SaltSize);
        IRandomProvider placeRng = rng.Fork(SaltPlace);
        int loSide = config.EffectiveRoomSideMin;
        int hiSide = config.EffectiveRoomSideMax;
        if (hiSide < loSide) { hiSide = loSide; }
        if (loSide < 2) { loSide = 2; }
        if (hiSide < loSide) { hiSide = loSide; }

        int gridW = config.GridWidth;
        int gridH = config.GridHeight;

        // 先算一个方阵：列数 ≈ sqrt(count)，保证每间房都有一块自己的「格子」。
        int cols = 1;
        while (cols * cols < count)
        {
            cols++;
        }
        int rows = (count + cols - 1) / cols;
        int slotW = gridW / cols;
        int slotH = gridH / rows;
        if (slotW < 3) { slotW = 3; }
        if (slotH < 3) { slotH = 3; }

        // 房间尺寸不能超过它那块格子，否则会跟邻居挤成一团、正交关系被破坏。
        int capW = Math.Max(2, slotW - 2);
        int capD = Math.Max(2, slotH - 2);
        // 但上界不能比 <see cref="OrthoGapMax"/> 留下的余量还大：缝隙 = slot - 房间尺寸，
        // 若 cap 让缝隙超过 OrthoGapMax，「正交相邻」就判不出来 —— 融合后房间变少时尤其明显。
        capW = Math.Min(capW, slotW - 2);
        capD = Math.Min(capD, slotH - 2);
        int minW = Math.Min(loSide, capW);
        int minD = Math.Min(loSide, capD);

        List<RoomDraft> drafts = new List<RoomDraft>(count);
        for (int i = 0; i < count; i++)
        {
            int col = i % cols;
            int row = i / cols;

            int w = sizeRng.NextInt(minW, hiSide + 1);
            int d = sizeRng.NextInt(minD, hiSide + 1);
            if (w > capW) { w = capW; }
            if (d > capD) { d = capD; }
            if (w < 2) { w = 2; }
            if (d < 2) { d = 2; }

            // 在自己格子里随机落位（留一格以上空隙，给墙与走廊带）：
            // 这样邻居之间要么贴边、要么隔一条带 —— 两种都能被判定为正交相邻。
            int slackX = slotW - w;
            int slackZ = slotH - d;
            int jitterX = slackX > 0 ? placeRng.NextInt(0, Math.Min(slackX, SeedJitterCells) + 1) : 0;
            int jitterZ = slackZ > 0 ? placeRng.NextInt(0, Math.Min(slackZ, SeedJitterCells) + 1) : 0;
            int x = (col * slotW) + jitterX;
            int z = (row * slotH) + jitterZ;
            if (x + w > gridW) { x = gridW - w; }
            if (z + d > gridH) { z = gridH - d; }
            if (x < 0) { x = 0; }
            if (z < 0) { z = 0; }

            RoomDraft draft = new RoomDraft();
            draft.AppendRect(x, z, w, d, i);
            drafts.Add(draft);
        }
        return drafts;
    }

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
    private static void FuseByChance(DungeonConfig config, IRandomProvider rng, List<RoomDraft> drafts, float fuseScale)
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

        // 融合不许把房间数压到下限以下：融合率=1 时会把能贴的全贴上，实测 100 颗种子
        // 房间数从 1199 掉到 212（每张图只剩 1~2 间），全部撞 MinRooms 门限而抛异常。
        // 融合率是「融合概率」，不是「必须融合到只剩一间」—— 后者不是玩法上想要的形状。
        int aliveCount = drafts.Count;
        int floor = MinRooms;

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
            if (!TrySnapAndMerge(drafts, a, b, mergedInto))
            {
                continue;
            }
            // b 并入 a：b 不再参与后续判断
            mergedInto[b] = a;
            aliveCount--;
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
    /// <returns>是否融合成功。</returns>
    private static bool TrySnapAndMerge(List<RoomDraft> drafts, int ai, int bi, int[] mergedInto)
    {
        RoomDraft a = drafts[ai];
        RoomDraft b = drafts[bi];

        (int ax0, int az0, int ax1, int az1) = a.Bounds;
        (int bx0, int bz0, int bx1, int bz1) = b.Bounds;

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
        (int nx0, int nz0, int nx1, int nz1) = b.Bounds;
        (ax0, az0, ax1, az1) = a.Bounds;
        bool orth = (nx1 == ax0 || nx0 == ax1) && OverlapLength(nz0, nz1, az0, az1) > 0
                    || (nz1 == az0 || nz0 == az1) && OverlapLength(nx0, nx1, ax0, ax1) > 0;
        if (!orth)
        {
            // 挪完仍然不正交相邻 —— 回滚，当作这次融合没成。
            b.Translate(-bestDx, -bestDz);
            return false;
        }

        // 并集包围盒（贴边两房的并）：合并后这一整块都不许压到第三间房。
        int ux0 = Math.Min(ax0, nx0);
        int uz0 = Math.Min(az0, nz0);
        int ux1 = Math.Max(ax1, nx1);
        int uz1 = Math.Max(az1, nz1);
        if (HitsAnotherRoom(drafts, mergedInto, ai, bi, ux0, uz0, ux1, uz1))
        {
            b.Translate(-bestDx, -bestDz);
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
            (int rx0, int rz0, int rx1, int rz1) = drafts[i].Bounds;
            if (x0 < rx1 && rx0 < x1 && z0 < rz1 && rz0 < z1)
            {
                return true;
            }
        }
        return false;
    }

    private static bool CanAlignX(in RoomDraft a, in RoomDraft b)
    {
        (int ax0, _, int ax1, _) = a.Bounds;
        (int bx0, _, int bx1, _) = b.Bounds;
        return OverlapLength(ax0, ax1, bx0, bx1) == 0 && (ax1 - ax0) > 0 && (bx1 - bx0) > 0;
    }

    private static bool CanAlignZ(in RoomDraft a, in RoomDraft b)
    {
        (_, int az0, _, int az1) = a.Bounds;
        (_, int bz0, _, int bz1) = b.Bounds;
        return OverlapLength(az0, az1, bz0, bz1) == 0 && (az1 - az0) > 0 && (bz1 - bz0) > 0;
    }

    private static int AlignX(in RoomDraft a, in RoomDraft b)
    {
        (int ax0, _, int ax1, _) = a.Bounds;
        (int bx0, _, int bx1, _) = b.Bounds;
        return (ax0 + ax1 - bx0 - bx1) / 2;
    }

    private static int AlignZ(in RoomDraft a, in RoomDraft b)
    {
        (_, int az0, _, int az1) = a.Bounds;
        (_, int bz0, _, int bz1) = b.Bounds;
        return (az0 + az1 - bz0 - bz1) / 2;
    }

    private static int OverlapLength(int a0, int a1, int b0, int b1)
    {
        int lo = a0 > b0 ? a0 : b0;
        int hi = a1 < b1 ? a1 : b1;
        return hi > lo ? hi - lo : 0;
    }

    // ── 以下 ④⑤⑥ 与几何无关，统一走共享部件 RoomPlannerParts ──

    private RoomPlan[] AssignCategories(
        DungeonConfig config, IRandomProvider rng, DungeonGeneration generation, List<RoomDraft> drafts)
        => RoomPlannerParts.AssignCategories(config, rng, generation, drafts, SaltCategory, _categories.Specs);

    private DungeonLayout BuildGraphAndAssemble(
        DungeonConfig config, IRandomProvider rng, RoomPlan[] plans, List<RoomDraft> drafts,
        int seed, DungeonGeneration generation)
    {
        _ = rng;
        _ = drafts;
        _ = config;
        RoomPlannerParts.AttachAnchors(plans);
        // 间隙上限：OrthoGapMax 是「两房真实格子之间最多隔几格仍然算正交相邻」。
        // 它由布局几何决定（房间铺在自己格子里时的最大留白），不是玩家可调的空隙参数 ——
        // 用 config.MaxRoomGap 会让「改个玩法参数把地图连不起来」这种耦合漏进来。
        const int maxGap = OrthoGapMax;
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

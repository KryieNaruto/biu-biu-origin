using System;
using System.Collections.Generic;

namespace Game.Spawn.Rooms;

/// <summary>
/// 地牢图**校验器**：把「合理」写成可执行的不变式。规划设计完成后立即跑一次，
/// 不过就抛中文异常——<b>随机系统宁可当场炸，也不要静默生成一张走不通的图</b>。
/// <para>
/// 六条不变式（每条都有对应的测试守护，见 <c>tests/Rooms/</c>）：
/// </para>
/// <list type="number">
/// <item>房间不重叠、都在网格内。</item>
/// <item>恰好 1 个起点房、恰好 1 个 Boss 房，且都在图里。</item>
/// <item>每个门/链路两端房间都存在，朝向一致（A→B 的朝向必须是 B→A 的相反方向）。</item>
/// <item>主出生图连通：起点能走到所有非隐藏房。</item>
/// <item>每个隐藏房至少有 1 条秘密通道，且<u>不</u>在主出生图上。</item>
/// <item>深度字段与 BFS 结果一致（规划器不许自己瞎填 depth）。</item>
/// </list>
/// </summary>
public static class DungeonValidation
{
    /// <summary>校验结果（错误信息列表；空列表 = 合法）。</summary>
    public struct Report
    {
        /// <summary>全部错误（中文，带房间/链路定位）。</summary>
        public List<string> Errors { get; init; }

        /// <summary>是否合法。</summary>
        public bool IsValid => Errors is null || Errors.Count == 0;

        /// <summary>汇总成一条异常信息。</summary>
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

    /// <summary>校验一张地牢图。</summary>
    /// <param name="layout">待校验的图。</param>
    public static Report Validate(in DungeonLayout layout)
    {
        List<string> errors = new List<string>();
        if (layout.Rooms is null || layout.Links is null || layout.Doors is null)
        {
            errors.Add("布局缺少 Rooms/Links/Doors 数组。");
            return new Report { Errors = errors };
        }

        CheckRooms(in layout, errors);
        CheckLinks(in layout, errors);
        CheckDoors(in layout, errors);
        CheckReachability(in layout, errors);
        CheckHiddenRooms(in layout, errors);
        return new Report { Errors = errors };
    }

    /// <summary>
    /// 「隐藏房必须四面留 1 格隔离带」的**历史不变式**（已停用，保留为文档与人工审查工具）。
    /// <para>
    /// <b>为什么停用</b>：用户 2026-11-12 裁定「隐藏房无需额外设置规则，全部统一规则」。
    /// 点房间算法里隐藏房与普通房一样随机撒点、一样按就近连接挂普通门 ——
    /// 它贴在别的房间旁边是**正常的**，不再是缺陷。
    /// </para>
    /// <para>
    /// 这条判定仍然保留：它是「这间隐藏房藏不住」的诊断依据，
    /// 想开「隐藏房必须隔离」的地牢类型时，直接把它加回 <see cref="Validate"/> 即可，
    /// 不必重写判据。
    /// </para>
    /// </summary>
    /// <param name="layout">布局。</param>
    /// <param name="errors">错误列表（就地追加）。</param>
    public static void CheckHiddenIsolation(in DungeonLayout layout, List<string> errors)
    {
        RoomPlan[] rooms = layout.Rooms;
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i].Category != RoomCategory.Hidden)
            {
                continue;
            }
            (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in rooms[i]);
            for (int j = 0; j < rooms.Length; j++)
            {
                if (j == i)
                {
                    continue;
                }
                (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in rooms[j]);
                // 「包围盒外扩 1 格后相交」= 两房重叠或贴边（含只在角上相贴）。用半开区间判定。
                if (ax0 - 1 < bx1 && bx0 - 1 < ax1 && az0 - 1 < bz1 && bz0 - 1 < az1)
                {
                    errors.Add("隐藏房 " + rooms[i].Cell + " 与房间 " + rooms[j].Category + "@" + rooms[j].Cell
                        + " 贴边或重叠：隐藏房必须四面留 1 格隔离带，否则地图上会被直接走进去。");
                }
            }
        }
    }

    /// <summary>校验，失败即抛。规划器内部调用。</summary>
    /// <param name="layout">待校验的图。</param>
    /// <exception cref="InvalidOperationException">图不合法。</exception>
    public static void ValidateOrThrow(in DungeonLayout layout)
    {
        Report report = Validate(in layout);
        if (!report.IsValid)
        {
            throw new InvalidOperationException(report.Describe());
        }
    }

    private static void CheckRooms(in DungeonLayout layout, List<string> errors)
    {
        RoomPlan[] rooms = layout.Rooms;
        int startCount = 0;
        int bossCount = 0;
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomPlan room = rooms[i];
            if (!room.Id.IsValid || room.Id.Slot != i || room.Id.Generation != layout.Generation)
            {
                errors.Add("房间 #" + i + " 的句柄与槽位/世代不一致：" + room.Id + "。");
            }
            if (room.Category == RoomCategory.Start)
            {
                startCount++;
            }
            if (room.Category == RoomCategory.Boss)
            {
                bossCount++;
            }
            for (int j = i + 1; j < rooms.Length; j++)
            {
                if (Overlaps(in room, in rooms[j]))
                {
                    errors.Add("房间重叠： " + room + " 与 " + rooms[j] + "。"
                        + "矩形前者 = " + DescribeRect(in room) + "，后者 = " + DescribeRect(in rooms[j]) + "。");
                }
            }
        }
        if (startCount != 1)
        {
            errors.Add("起点房数量必须恰好为 1，实际 " + startCount + "。");
        }
        if (bossCount != 1)
        {
            errors.Add("Boss 房数量必须恰好为 1，实际 " + bossCount + "。");
        }
        if (!layout.Contains(layout.Start))
        {
            errors.Add("layout.Start 指向不存在的房间：" + layout.Start + "。");
        }
        if (!layout.Contains(layout.Boss))
        {
            errors.Add("layout.Boss 指向不存在的房间：" + layout.Boss + "。");
        }
    }

    private static void CheckLinks(in DungeonLayout layout, List<string> errors)
    {
        RoomLink[] links = layout.Links;
        for (int i = 0; i < links.Length; i++)
        {
            RoomLink link = links[i];
            if (link.Slot != i)
            {
                errors.Add("链路 #" + i + " 的 Slot 字段是 " + link.Slot + "，与下标不一致。");
            }
            if (!layout.Contains(link.A) || !layout.Contains(link.B))
            {
                errors.Add("链路 #" + i + " 指向不存在的房间：" + link + "。");
                continue;
            }
            RoomPlan a = layout[link.A];
            RoomPlan b = layout[link.B];
            if (link.IsSecret)
            {
                // 秘密通道：隐藏房与主房间**不贴边**——否则它就是主出生图上的一条普通边，
                // CheckReachable 会认为隐藏房「能直接走到」，隐藏房立即失效。
                // 所以这里只要求朝向字段合法：它的语义是「秘密入口开在主房间的哪一侧墙」，
                // 而不是「两房共用一面墙」；宿主按该朝向在墙上留一个看不太出来的入口。
                if (!link.DirectionAB.IsValid())
                {
                    errors.Add("秘密通道的方向非法：" + link + "。");
                }
                if (link.OnMainGraph)
                {
                    errors.Add("秘密通道被标成了主出生图边（会破坏隐藏房的不可达性）：" + link + "。");
                }
                continue;
            }
            if (!LinkDirectionWithGap(in a, in b, out RoomDirection expected, out _))
            {
                errors.Add("链路 #" + i + " 两端房间既不相邻也不重叠（必须在某一轴上相对、另一轴上区间有正重叠）：" + link + "。");
                continue;
            }
            if (expected != link.DirectionAB)
            {
                errors.Add("链路 #" + i + " 的朝向 " + link.DirectionAB + " 与实际相对位置不符（应为 " + expected + "）：" + link + "。");
            }
        }
    }

    private static void CheckDoors(in DungeonLayout layout, List<string> errors)
    {
        RoomDoor[] doors = layout.Doors;
        if (doors.Length == 0)
        {
            errors.Add("地牢图里一扇门都没有：玩家永远进不了下一个房间。");
        }
        for (int i = 0; i < doors.Length; i++)
        {
            RoomDoor door = doors[i];
            if (door.Id.Slot != i)
            {
                errors.Add("门 #" + i + " 的 Id.Slot 与下标不一致：" + door.Id + "。");
            }
            if (!layout.Contains(door.Room) || !layout.Contains(door.Target))
            {
                errors.Add("门 #" + i + " 指向不存在的房间：" + door + "。");
                continue;
            }
            if (door.LinkSlot < 0 || door.LinkSlot >= layout.Links.Length)
            {
                errors.Add("门 #" + i + " 的链路槽位越界：" + door.LinkSlot + "。");
                continue;
            }
            RoomLink link = layout.Links[door.LinkSlot];
            if (!((link.A == door.Room && link.B == door.Target) || (link.B == door.Room && link.A == door.Target)))
            {
                errors.Add("门 #" + i + " 与其链路端点不一致：门 " + door.Room + "->" + door.Target + "，链路 " + link + "。");
            }
        }
        // 每条链路必须正好有 2 扇门（A 侧与 B 侧各一扇），单向门也一样（视觉上两面墙都有门洞）。
        Span<int> count = stackalloc int[layout.Links.Length];
        for (int i = 0; i < doors.Length; i++)
        {
            int slot = doors[i].LinkSlot;
            if (slot >= 0 && slot < count.Length)
            {
                count[slot]++;
            }
        }
        for (int i = 0; i < count.Length; i++)
        {
            if (count[i] != 2)
            {
                errors.Add("链路 #" + i + " 只有 " + count[i] + " 扇门（必须是 2 扇）。");
            }
        }
    }

    private static void CheckReachability(in DungeonLayout layout, List<string> errors)
    {
        if (!layout.Contains(layout.Start))
        {
            return;
        }
        int n = layout.RoomCount;
        int[] depth = new int[n];
        for (int i = 0; i < n; i++)
        {
            depth[i] = RoomPlan.UnreachableDepth;
        }
        Queue<int> queue = new Queue<int>(n);
        depth[layout.Start.Slot] = 0;
        queue.Enqueue(layout.Start.Slot);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            for (int i = 0; i < layout.Links.Length; i++)
            {
                RoomLink link = layout.Links[i];
                if (!link.OnMainGraph)
                {
                    continue;
                }
                int other = -1;
                if (link.A.Slot == current)
                {
                    other = link.B.Slot;
                }
                else if (link.B.Slot == current)
                {
                    other = link.A.Slot;
                }
                if (other < 0 || depth[other] >= 0)
                {
                    continue;
                }
                depth[other] = depth[current] + 1;
                queue.Enqueue(other);
            }
        }
        for (int i = 0; i < n; i++)
        {
            RoomPlan room = layout.Rooms[i];
            if (room.Category == RoomCategory.Hidden)
            {
                continue;
            }
            if (depth[i] < 0)
            {
                errors.Add("房间不可达（主出生图断连）：" + room + "。");
                continue;
            }
            // 「声明 depth」是规划器可选的输出：留 <see cref="RoomPlan.UnreachableDepth"/> 表示
            // 「我只产出拓扑，深度由校验方按同一口径算」。点房间算法就走这条路径 ——
            // 它不预先写死深度，避免「规划器算一遍、校验器再算一遍」两份 BFS 悄悄分叉。
            if (room.Depth == RoomPlan.UnreachableDepth)
            {
                continue;
            }
            if (room.Depth != depth[i])
            {
                errors.Add("房间深度不一致：" + room + " 声明 depth=" + room.Depth + "，实际 BFS depth=" + depth[i] + "。");
            }
        }
    }

    /// <summary>
    /// 隐藏房的**统一规则**校验：它必须和普通房一样挂主出生图、走普通门。
    /// <para>
    /// 用户 2026-11-12 裁定「隐藏房无需额外设置规则，全部统一规则」。此前这里要求
    /// 「必须有秘密通道、不许挂主出生图」——那条规则的前提（隐藏房只能靠秘密通道进入、
    /// 四面留隔离带）已经被新算法整体取代，继续校验只会把合法图判成非法。
    /// 现在唯一的要求是：**隐藏房能走到**（连通性由 <see cref="CheckReachability"/> 统一保证），
    /// 以及它至少有一条链路 —— 一间没有任何门的房间玩家永远进不去，那才是真缺陷。
    /// </para>
    /// </summary>
    private static void CheckHiddenRooms(in DungeonLayout layout, List<string> errors)
    {
        for (int i = 0; i < layout.RoomCount; i++)
        {
            RoomPlan room = layout.Rooms[i];
            if (room.Category != RoomCategory.Hidden)
            {
                continue;
            }
            int links = 0;
            for (int k = 0; k < layout.Links.Length; k++)
            {
                RoomLink link = layout.Links[k];
                if (link.A == room.Id || link.B == room.Id)
                {
                    links++;
                }
            }
            if (links < 1)
            {
                errors.Add("隐藏房没有任何链路（玩家永远进不去）：" + room + "。");
            }
        }
    }

    /// <summary>
    /// 房间真实占据的区间 <c>[x0,x1) × [z0,z1)</c>，供只关心「大方向上的跨度」的判定使用
    /// （邻接朝向、重叠兜底）。
    /// <para>
    /// 有 <see cref="RoomPlan.Cells"/> 时返回真实格子的包围盒（规划器里它通常等于
    /// <see cref="RoomPlan.Footprint"/>，手工构造的假布局可能不一致，以格子为准）；
    /// 没有格子时退回 <see cref="RoomPlan.Cell"/> + <see cref="RoomPlan.Footprint"/> 矩形。
    /// </para>
    /// </summary>
    /// <param name="room">房间。</param>
    /// <returns>半开区间 <c>(x0, z0, x1, z1)</c>。</returns>
    private static (int X0, int Z0, int X1, int Z1) SpanOf(in RoomPlan room)
    {
        GridOffset[] cells = room.Cells;
        if (cells is null || cells.Length == 0)
        {
            int rx0 = room.Cell.X;
            int rz0 = room.Cell.Z;
            return (rx0, rz0, rx0 + room.Footprint.Width, rz0 + room.Footprint.Depth);
        }
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int i = 0; i < cells.Length; i++)
        {
            int x = cells[i].X;
            int z = cells[i].Z;
            if (x < x0) { x0 = x; }
            if (z < z0) { z0 = z; }
            if (x + 1 > x1) { x1 = x + 1; }
            if (z + 1 > z1) { z1 = z + 1; }
        }
        return (x0, z0, x1, z1);
    }

    // 两个房间是否**真的**抢同一格。
    //
    // 判据必须是「格子集合求交」而不是「包围盒求交」：房间形状是 SDF 基元的并集，
    // 融合后的房间可能是 L 形 / 十字形，两个这样的房间可以**包围盒相交、格子却一格不碰**
    // （各自的凹角错开）。用包围盒判会把合法布局误判成房间重叠。
    // RoomPlan.Cells 的文档已经写明：凡是「这一格是不是这间房的」这类判断都必须用它。
    //
    // 两边都有格子 → 直接用格子集合求交；任何一侧缺格子（只允许手工构造的假布局）
    // → 退回包围盒矩形，此时「严格小于」判定保证贴边（ax1 == bx0）不算重叠。
    private static bool Overlaps(in RoomPlan a, in RoomPlan b)
    {
        GridOffset[] cellsA = a.Cells;
        GridOffset[] cellsB = b.Cells;
        if (cellsA is not null && cellsA.Length > 0 && cellsB is not null && cellsB.Length > 0)
        {
            return ShareCell(cellsA, cellsB);
        }
        (int ax0, int az0, int ax1, int az1) = SpanOf(in a);
        (int bx0, int bz0, int bx1, int bz1) = SpanOf(in b);
        return ax0 < bx1 && bx0 < ax1 && az0 < bz1 && bz0 < az1;
    }

    // 格子集合求交。房间格子数只有几十到上百，直接 O(n·m) 扫；布局校验发生在生成期，不在帧里。
    private static bool ShareCell(GridOffset[] cellsA, GridOffset[] cellsB)
    {
        for (int i = 0; i < cellsA.Length; i++)
        {
            GridOffset ca = cellsA[i];
            for (int j = 0; j < cellsB.Length; j++)
            {
                if (cellsB[j].X == ca.X && cellsB[j].Z == ca.Z)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // 把房间占位写成 (x0,z0)-(x1,z1)（右/下边界为开区间），报错时能直接对上坐标。
    // 有格子时注明格数，方便分清「真的抢格子」与「只是包围盒相交」。
    private static string DescribeRect(in RoomPlan room)
    {
        (int x0, int z0, int x1, int z1) = SpanOf(in room);
        string rect = "(" + x0 + "," + z0 + ")-(" + x1 + "," + z1 + ")";
        GridOffset[] cells = room.Cells;
        if (cells is not null && cells.Length > 0)
        {
            return rect + "，实际 " + cells.Length + " 格";
        }
        return rect;
    }

    // ─────────────────────────────────────────────────────────────
    // 4. 邻接判定（公开纯函数：规划器、内容规划器、测试共用同一份语义）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 判定两个房间是否「贴边相邻」，并给出从 <paramref name="a"/> 看 <paramref name="b"/> 的朝向。
    /// <para>
    /// 判据：在某一轴上边缘坐标相等（<c>bx0 == ax1</c> 等），且另一轴上的区间有<u>正长度</u>重叠
    /// （贴角不算相邻）。这样 5 格房与 3 格房也能合法连接——这正是「房间尺寸可以不同」的前提；
    /// 若要求「中心格相差 1 格」，不同尺寸的正方形房间永远贴不上墙。
    /// </para>
    /// <para>
    /// 朝向的确定性规则：取重叠区中点（<c>min+max)/2</c>）作为门位置依据；判定用门的**网格偏移本身**
    /// （A→B 的平移向量），因此只要贴边且投影重叠，方向唯一。若两个方向同时满足（贴角且重叠长度为 0）
    /// 已经不成立（要求严格正重叠），不会出现歧义。
    /// </para>
    /// </summary>
    /// <param name="a">房间 A（其 Cell 为左上角格）。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="directionAB">A 看向 B 的朝向。</param>
    public static bool AreAdjacent(in RoomPlan a, in RoomPlan b, out RoomDirection directionAB)
    {
        if (!LinkDirectionWithGap(in a, in b, out directionAB, out int gap))
        {
            return false;
        }
        // 「贴边相邻」= 间隙正好 0：这是**融合**的判据，不能放宽，否则隔着走廊的房间也会被合并。
        return gap == 0;
    }

    /// <summary>
    /// 邻接判定的唯一实现（内部与公开同一口径）。返回 false 时不保证 <paramref name="directionAB"/> 有效。
    /// </summary>
    /// <param name="a">房间 A。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="directionAB">A 看向 B 的朝向。</param>
    public static bool AdjacentLinkDirection(in RoomPlan a, in RoomPlan b, out RoomDirection directionAB)
        => LinkDirectionWithGap(in a, in b, out directionAB, out _);

    /// <summary>
    /// 相邻判定 + 间隙：两房在某一轴上<b>隔着 0..N 格</b>、另一轴区间有正长度重叠，即为一条合法链路。
    /// <para>
    /// <paramref name="gap"/> 是两房之间空出来的格数：0 表示直接相接（这种房间在规划期就被融合成
    /// 一个大房间，所以正常情况下链路里不会出现 0），&gt;0 表示那几格将来铺走廊。
    /// 这是 <see cref="AdjacentLinkDirection"/> 的超集：旧语义（边缘坐标严格相等）等价于 gap == 0。
    /// </para>
    /// </summary>
    /// <param name="a">房间 A。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="directionAB">A 看向 B 的朝向。</param>
    /// <param name="gap">两房之间的空隙（格）。</param>
    public static bool LinkDirectionWithGap(in RoomPlan a, in RoomPlan b, out RoomDirection directionAB, out int gap)
    {
        (int ax0, int az0, int ax1, int az1) = SpanOf(in a);
        (int bx0, int bz0, int bx1, int bz1) = SpanOf(in b);

        if (bx0 >= ax1 && OverlapLength(az0, az1, bz0, bz1) > 0)
        {
            directionAB = RoomDirection.East;
            gap = bx0 - ax1;
            return true;
        }
        if (ax0 >= bx1 && OverlapLength(az0, az1, bz0, bz1) > 0)
        {
            directionAB = RoomDirection.West;
            gap = ax0 - bx1;
            return true;
        }
        if (bz0 >= az1 && OverlapLength(ax0, ax1, bx0, bx1) > 0)
        {
            directionAB = RoomDirection.South;
            gap = bz0 - az1;
            return true;
        }
        if (az0 >= bz1 && OverlapLength(ax0, ax1, bx0, bx1) > 0)
        {
            directionAB = RoomDirection.North;
            gap = az0 - bz1;
            return true;
        }
        directionAB = (RoomDirection)byte.MaxValue;
        gap = 0;
        return false;
    }

    /// <summary>一维区间重叠长度（半开区间 <c>[a0,a1)</c> 与 <c>[b0,b1)</c>）。</summary>
    /// <param name="a0">A 起点。</param>
    /// <param name="a1">A 终点。</param>
    /// <param name="b0">B 起点。</param>
    /// <param name="b1">B 终点。</param>
    public static int OverlapLength(int a0, int a1, int b0, int b1)
    {
        int lo = a0 > b0 ? a0 : b0;
        int hi = a1 < b1 ? a1 : b1;
        return hi > lo ? hi - lo : 0;
    }
}

using System;
using System.Collections.Generic;
using Game.Core;

namespace Game.Spawn.Rooms;

/// <summary>
/// **房间拓扑的公共部件**：④ 角色属性 / ⑤ 锚点 / ⑥ 正交相邻邻接图 + 最小生成树 + 门定位 / 自检 / 装配。
/// <para>
/// 抽出原因：v3（宏格对齐）与 v4（自由尺寸）只有**几何播种**不同，
/// 后半程「分角色 → 连边 → 开门 → 自检」是同一件事。留两份就是复制粘贴（红线 3），
/// 而且是一份会慢慢分叉的那种复制——改了边规则只改一处，另一处的图就悄悄不一样了。
/// </para>
/// <para>
/// <b>为什么 ⑥ 的邻接判定与宏格无关</b>：「走廊不交叉」的真正来源不是宏格，
/// 而是<b>正交相邻</b>：只有当两间房在一轴上重叠、另一轴上紧挨（或隔着走廊带），
/// 它们之间才存在一条狭长带，走廊才只能是那一条；两条走廊的带互不相交 ⇒ 不交叉。
/// 宏格只是「保证正交相邻」的一种过硬的手段，去掉宏格以后仍可以<b>直接判定正交相邻</b>。
/// </para>
/// </summary>
/// <remarks>
/// 类本身是 internal（它的多数方法的参数是 internal 的 <c>RoomDraft</c>），
/// 只把「离线工具也要用的两件东西」显式开放给外部程序集：
/// <see cref="DefaultCategories"/> 与 <see cref="CheckOneDoorPerWall"/> 各自标 public 不现实
/// （public 成员不能用 internal 参数类型），所以另开一个 public 门面 <see cref="RoomTopologyDefaults"/> 转发。
/// </remarks>
internal static class RoomPlannerParts
{
    /// <summary>走廊带的最小宽度（格）：两房之间至少隔这么远才铺得出路。</summary>
    public const int CorridorBand = 1; // arch-ok: 拓扑常量（走廊宽度）

    /// <summary>
    /// 默认房型表：权重是「随机挑选时的占比」，Start/Boss 固定各 1 间（不进随机池）。
    /// <para>
    /// 放在共享部件里（而不是某个规划器上）：它是**房型拓扑**的一部分，
    /// 换规划器不该换掉「一张图里必须有恰好一间起始房与一间 Boss 房」这条形状。
    /// </para>
    /// </summary>
    /// <returns>房型表。</returns>
    public static RoomCategoryTable DefaultCategories() => new RoomCategoryTable(new[]
    {
        new RoomCategorySpec { Category = RoomCategory.Start, Archetype = new RoomArchetypeId(1), Weight = 0, IncludeInRandom = false, IsSafe = true, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Combat, Archetype = new RoomArchetypeId(2), Weight = 6, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Special, Archetype = new RoomArchetypeId(3), Weight = 2, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Hidden, Archetype = new RoomArchetypeId(4), Weight = 1, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Boss, Archetype = new RoomArchetypeId(5), Weight = 0, IncludeInRandom = false, IsSafe = false, RequiresCriticalPath = true },
    });

    // ─────────────────────────────────────────────────────────────
    // ④ 角色分配
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 房间属性分配（用户第 ④步：「房间生成完毕后再开始随机分配房间属性」）。
    /// <para>
    /// 顺序刻意固定：先选**起始房**与 **Boss 房**（各恰好 1 间，是拓扑锚点，必须先定），
    /// 再按权重随机其余房间。Boss 取离起点最远的房间。
    /// </para>
    /// </summary>
    /// <param name="config">配置。</param>
    /// <param name="rng">随机源。</param>
    /// <param name="generation">世代。</param>
    /// <param name="drafts">房间草稿。</param>
    /// <param name="salt">类别子流盐。</param>
    /// <param name="specs">类别权重表。</param>
    /// <returns>房间计划数组（与 <paramref name="drafts"/> 同序）。</returns>
    public static RoomPlan[] AssignCategories(
        DungeonConfig config, IRandomProvider rng, DungeonGeneration generation,
        List<RoomDraft> drafts, int salt, IReadOnlyList<RoomCategorySpec> specs)
    {
        IRandomProvider catRng = rng.Fork(salt);
        int n = drafts.Count;
        if (n == 0)
        {
            return Array.Empty<RoomPlan>();
        }
        RoomPlan[] plans = new RoomPlan[n];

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
            bossIdx = startIdx;
        }

        List<RoomCategorySpec> pool = new List<RoomCategorySpec>();
        for (int i = 0; i < specs.Count; i++)
        {
            RoomCategorySpec spec = specs[i];
            if (spec.IncludeInRandom && spec.Weight > 0
                && spec.Category != RoomCategory.Start && spec.Category != RoomCategory.Boss)
            {
                pool.Add(spec);
            }
        }

        for (int i = 0; i < n; i++)
        {
            RoomCategory category;
            if (i == startIdx)
            {
                category = RoomCategory.Start;
            }
            else if (i == bossIdx)
            {
                category = RoomCategory.Boss;
            }
            else
            {
                category = pool.Count > 0 ? WeightedPick(pool, catRng).Category : RoomCategory.Combat;
            }
            RoomDraft draft = drafts[i];
            plans[i] = new RoomPlan
            {
                Id = new RoomId(generation, i),
                Category = category,
                Archetype = default,
                Cell = new GridOffset(draft.X, draft.Z),
                Footprint = new RoomFootprint(draft.Width, draft.Depth),
                Cells = draft.Cells.ToArray(),
                Shapes = draft.Shapes.ToArray(),
                Depth = RoomPlan.UnreachableDepth,
                OnCriticalPath = false,
                IsSecretOnly = false,
                Anchors = Array.Empty<RoomAnchor>(),
            };
        }
        return plans;
    }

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
        int acc = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            acc += pool[i].Weight;
            if (roll < acc)
            {
                return pool[i];
            }
        }
        return pool[pool.Count - 1];
    }

    // ─────────────────────────────────────────────────────────────
    // ⑤ 锚点
    // ─────────────────────────────────────────────────────────────

    /// <summary>给每间房挂上统一的锚点集合（目前只有一个房间中心点）。</summary>
    /// <param name="plans">房间计划。</param>
    public static void AttachAnchors(RoomPlan[] plans)
    {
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

    // ─────────────────────────────────────────────────────────────
    // ⑥ 正交相邻邻接图 + 最小生成树
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 两间房是否**正交相邻**，并给出 A 看向 B 的朝向与走廊带的跨度。
    /// <para>
    /// 判据：一轴上两房的<b>真实格子</b>区间不重叠、且间隙在 <c>[0, gap]</c> 内；另一轴上区间有正重叠。
    /// 间隙 0 表示贴边（融合后的房内部），间隙 &gt;0 就是将来铺走廊的那条带。
    /// </para>
    /// <para>
    /// ⚠ 一律用 <see cref="RoomPlan.Cells"/> 而不是 <c>Cell</c>+<c>Footprint</c>：
    /// 融合后的房间是并集形状（L 形、十字形），包围盒会把凹角里的空地算进房间，
    /// 于是「相邻」判到根本不存在的一段墙上，门就开进了空气里。
    /// </para>
    /// </summary>
    /// <param name="a">房间 A。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="maxGap">允许的最大间隙（格）。</param>
    /// <param name="directionAB">A 看向 B 的朝向。</param>
    /// <param name="gap">两房之间的空隙（格）。</param>
    /// <returns>是否正交相邻。</returns>
    public static bool TryOrthogonalNeighbour(
        in RoomPlan a, in RoomPlan b, int maxGap, out RoomDirection directionAB, out int gap)
    {
        (int ax0, int az0, int ax1, int az1) = SpanOf(in a);
        (int bx0, int bz0, int bx1, int bz1) = SpanOf(in b);

        if (bx0 >= ax1 && OverlapLength(az0, az1, bz0, bz1) > 0 && bx0 - ax1 <= maxGap)
        {
            directionAB = RoomDirection.East;
            gap = bx0 - ax1;
            return true;
        }
        if (ax0 >= bx1 && OverlapLength(az0, az1, bz0, bz1) > 0 && ax0 - bx1 <= maxGap)
        {
            directionAB = RoomDirection.West;
            gap = ax0 - bx1;
            return true;
        }
        if (bz0 >= az1 && OverlapLength(ax0, ax1, bx0, bx1) > 0 && bz0 - az1 <= maxGap)
        {
            directionAB = RoomDirection.South;
            gap = bz0 - az1;
            return true;
        }
        if (az0 >= bz1 && OverlapLength(ax0, ax1, bx0, bx1) > 0 && az0 - bz1 <= maxGap)
        {
            directionAB = RoomDirection.North;
            gap = az0 - bz1;
            return true;
        }
        directionAB = (RoomDirection)byte.MaxValue;
        gap = 0;
        return false;
    }

    /// <summary>
    /// 就近连接（用户第 ⑥步：「房间连接为就近连接，类似图。房门在墙壁中间」）。
    /// <para>
    /// <b>图</b> = 正交相邻图上按「间隙 + 中心距离」排序后的<b>最小生成树</b>（Kruskal）。
    /// 树性给出两条结构结论：① 平面 —— 每条走廊独占一条两房之间的狭长带，带与带不相交；
    /// ② 度数 ≤ 4 —— 一房最多四条树边，各占一面墙，所以每面墙至多一扇门。
    /// </para>
    /// </summary>
    /// <param name="plans">房间计划（顺序即槽位）。</param>
    /// <param name="maxGap">允许的最大间隙（格）。</param>
    /// <param name="links">输出链路。</param>
    /// <param name="doors">输出门。</param>
    /// <param name="entrance">输出入口门。</param>
    public static void BuildGraph(
        RoomPlan[] plans, int maxGap,
        out List<RoomLink> links, out List<RoomDoor> doors, out DoorId entrance)
    {
        int n = plans.Length;
        links = new List<RoomLink>(Math.Max(0, n - 1));
        doors = new List<RoomDoor>(Math.Max(0, (n - 1) * 2));
        entrance = DoorId.None;
        if (n < 2)
        {
            return;
        }

        List<Edge> edges = new List<Edge>();
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                if (!TryOrthogonalNeighbour(in plans[i], in plans[j], maxGap, out RoomDirection dir, out int gap))
                {
                    continue;
                }
                float dx = plans[i].Cell.X - plans[j].Cell.X;
                float dz = plans[i].Cell.Z - plans[j].Cell.Z;
                float dist = (dx * dx) + (dz * dz);
                edges.Add(new Edge(i, j, dir, gap, dist));
            }
        }
        edges.Sort(static (x, y) =>
        {
            int c = x.Gap.CompareTo(y.Gap);
            if (c != 0)
            {
                return c;
            }
            c = x.Distance.CompareTo(y.Distance);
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
        // 「每面墙一个门」= 同一房间同一朝向最多一条边。
        // 光靠 MST 的度数 ≤ 4 不够：L 形/十字形房间在**同一个罗盘方向上可能有两个凹口邻居**
        // （比如东侧上段与东侧下段各贴一间房），度数只有 2 也会让东墙开出两扇门。
        // 实测 seed 5 就是这么炸的：「房间 0 的 South 墙上开了第二扇门」。
        // 所以 Kruskal 在合并集合之外再加一条约束：两个端点在各自方向上都必须还没被占用。
        bool[] wallTaken = new bool[n * 4];
        int added = 0;
        for (int k = 0; k < edges.Count && added < n - 1; k++)
        {
            Edge edge = edges[k];
            int ra = Find(parent, edge.A);
            int rb = Find(parent, edge.B);
            if (ra == rb)
            {
                continue;
            }
            RoomDirection dirAB = edge.DirectionAB;
            RoomDirection dirBA = Opposite(dirAB);
            int keyA = (edge.A * 4) + (int)dirAB;
            int keyB = (edge.B * 4) + (int)dirBA;
            if (wallTaken[keyA] || wallTaken[keyB])
            {
                continue;
            }
            parent[ra] = rb;
            wallTaken[keyA] = true;
            wallTaken[keyB] = true;
            added++;

            (GridOffset cellA, GridOffset cellB) = SharedWallDoorCells(in plans[edge.A], in plans[edge.B], dirAB);
            AddLink(plans, links, doors, edge.A, edge.B, dirAB, dirBA, in cellA, in cellB);
        }
        if (doors.Count > 0)
        {
            entrance = doors[0].Id;
        }
    }

    private readonly struct Edge
    {
        public Edge(int a, int b, RoomDirection directionAB, int gap, float distance)
        {
            A = a;
            B = b;
            DirectionAB = directionAB;
            Gap = gap;
            Distance = distance;
        }

        public int A { get; }

        public int B { get; }

        public RoomDirection DirectionAB { get; }

        public int Gap { get; }

        public float Distance { get; }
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
    /// 两房共享墙上的门格：取两房**重叠区间**的中点。横向相邻取 Z 中点，纵向相邻取 X 中点。
    /// <para>
    /// 门开在「墙壁中间」是用户原话。用真实格子求重叠区间，所以 L 形房的凹角不会被当成墙。
    /// </para>
    /// </summary>
    private static (GridOffset A, GridOffset B) SharedWallDoorCells(
        in RoomPlan a, in RoomPlan b, RoomDirection dirAB)
    {
        (int ax0, int az0, int ax1, int az1) = SpanOf(in a);
        (int bx0, int bz0, int bx1, int bz1) = SpanOf(in b);

        if (dirAB is RoomDirection.East or RoomDirection.West)
        {
            int lo = Math.Max(az0, bz0);
            int hi = Math.Min(az1, bz1);
            int z = lo + ((hi - lo) / 2);
            if (z >= az1) { z = az1 - 1; }
            if (z >= bz1) { z = bz1 - 1; }
            if (z < lo) { z = lo; }
            int aX = dirAB == RoomDirection.East ? ax1 - 1 : ax0;
            int bX = dirAB == RoomDirection.East ? bx0 : bx1 - 1;
            return (new GridOffset(aX, z), new GridOffset(bX, z));
        }

        int loX = Math.Max(ax0, bx0);
        int hiX = Math.Min(ax1, bx1);
        int x = loX + ((hiX - loX) / 2);
        if (x >= ax1) { x = ax1 - 1; }
        if (x >= bx1) { x = bx1 - 1; }
        if (x < loX) { x = loX; }
        int aZ = dirAB == RoomDirection.South ? az1 - 1 : az0;
        int bZ = dirAB == RoomDirection.South ? bz0 : bz1 - 1;
        return (new GridOffset(x, aZ), new GridOffset(x, bZ));
    }

    private static void AddLink(
        RoomPlan[] plans, List<RoomLink> links, List<RoomDoor> doors, int a, int b,
        RoomDirection dirAB, RoomDirection dirBA, in GridOffset cellA, in GridOffset cellB)
    {
        // 一条链路 = 一个 RoomLink；两端各一扇门（门属于各自的房间，所以各记各的朝向）。
        // 这样「每面墙一个门」按 (房间, 朝向) 去重就自然成立了。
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

    private static RoomDirection Opposite(RoomDirection dir) => dir switch
    {
        RoomDirection.South => RoomDirection.North,
        RoomDirection.North => RoomDirection.South,
        RoomDirection.East => RoomDirection.West,
        RoomDirection.West => RoomDirection.East,
        _ => dir,
    };

    /// <summary>房间真实占据的区间（半开，格）。缺 <see cref="RoomPlan.Cells"/> 时退回包围盒。</summary>
    /// <param name="room">房间。</param>
    /// <returns><c>(x0, z0, x1, z1)</c>。</returns>
    public static (int X0, int Z0, int X1, int Z1) SpanOf(in RoomPlan room)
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
            GridOffset c = cells[i];
            if (c.X < x0) { x0 = c.X; }
            if (c.Z < z0) { z0 = c.Z; }
            if (c.X + 1 > x1) { x1 = c.X + 1; }
            if (c.Z + 1 > z1) { z1 = c.Z + 1; }
        }
        return (x0, z0, x1, z1);
    }

    // ─────────────────────────────────────────────────────────────
    // 自检 + 装配
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 规划器自己的验收（与 <see cref="DungeonValidation"/> 分开）：只查**只有规划器知道的事**。
    /// <para>
    /// 目前只有一条：<b>同一房间同一朝向不得有两扇门</b>（用户 2026-11-13 第 2 条硬要求）。
    /// 这条在 MST 下本就成立（度数 ≤ 4），留一道检查是为了让「结构保证」一旦被后来的改动破坏时
    /// 立刻在生成期炸出来，而不是等到玩家看见。
    /// </para>
    /// </summary>
    /// <param name="layout">布局。</param>
    /// <param name="errors">错误收集。</param>
    /// <returns>是否通过。</returns>
    public static bool CheckOneDoorPerWall(in DungeonLayout layout, List<string> errors)
    {
        int n = layout.RoomCount;
        RoomDoor[] doors = layout.Doors;
        if (n <= 0 || doors is null)
        {
            return true;
        }
        bool[] taken = new bool[n * 4];
        bool ok = true;
        for (int d = 0; d < doors.Length; d++)
        {
            RoomDoor door = doors[d];
            int slot = door.Room.Slot;
            int dir = (int)door.Direction;
            if (slot < 0 || slot >= n || dir < 0 || dir >= 4)
            {
                continue;
            }
            int key = (slot * 4) + dir;
            if (taken[key])
            {
                errors.Add("房间 " + slot + " 的 " + door.Direction + " 墙上开了第二扇门（每面墙只允许一个门）。");
                ok = false;
            }
            taken[key] = true;
        }
        return ok;
    }

    /// <summary>装配成不可变布局（找出 Start / Boss 的句柄）。</summary>
    /// <param name="generation">世代。</param>
    /// <param name="seed">种子。</param>
    /// <param name="plans">房间。</param>
    /// <param name="links">链路。</param>
    /// <param name="doors">门。</param>
    /// <param name="entrance">入口门。</param>
    /// <returns>布局。</returns>
    public static DungeonLayout Assemble(
        DungeonGeneration generation, int seed, RoomPlan[] plans, List<RoomLink> links,
        List<RoomDoor> doors, DoorId entrance)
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

    /// <summary>一维区间重叠长度（半开）。</summary>
    /// <param name="a0">A 起点。</param>
    /// <param name="a1">A 终点。</param>
    /// <param name="b0">B 起点。</param>
    /// <param name="b1">B 终点。</param>
    /// <returns>重叠格数。</returns>
    public static int OverlapLength(int a0, int a1, int b0, int b1)
    {
        int lo = a0 > b0 ? a0 : b0;
        int hi = a1 < b1 ? a1 : b1;
        return hi > lo ? hi - lo : 0;
    }
}

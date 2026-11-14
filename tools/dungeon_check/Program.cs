using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Game.Core;
using Game.Core.Randomness;
using Game.Spawn.Rooms;

namespace DungeonCheck;

/// <summary>
/// 地牢规划器离线校验器：批量跑种子，用 <see cref="DungeonValidation"/> 判定，并检查内容槽位。
/// <para>用法：<c>dotnet run --project tools/dungeon_check -- --seeds 200 --out report.md</c></para>
/// <para>退出码：全绿 0；任一断言失败 1；参数错误 2。</para>
/// </summary>
internal static class Program
{
    private const int DefaultSeeds = 200;
    private const int PlannerSeed = 1234;
    private const int ContentSeed = 99;
    private const int MaxFailureLines = 50;

    /// <summary><c>--fuse</c> 覆盖的融合率（null = 用 0.5 默认值）。</summary>
    private static float? FuseChanceOverride { get; set; }

    private static int Main(string[] args)
    {
        int seeds = DefaultSeeds;
        string outPath = "dungeon_check_report.md";
        bool mapMode = false;
        int gallery = 0;
        string samplesPath = string.Empty;
        int samplesCount = 6;
        bool benchMode = false;
        bool optionsMode = false;
        bool propsMode = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--map":
                    mapMode = true;
                    break;
                case "--bench":
                    benchMode = true;
                    break;
                case "--options":
                    optionsMode = true;
                    break;
                case "--props":
                    propsMode = true;
                    break;
                case "--gallery" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out gallery))
                    {
                        Console.Error.WriteLine("--gallery 需要整数。");
                        return 2;
                    }
                    break;
                case "--samples" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out samplesCount))
                    {
                        Console.Error.WriteLine("--samples 需要整数。");
                        return 2;
                    }
                    samplesPath = "dungeon_map_samples.md";
                    break;
                case "--seeds" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out seeds))
                    {
                        Console.Error.WriteLine("--seeds 需要整数。");
                        return 2;
                    }
                    break;
                case "--out" when i + 1 < args.Length:
                    outPath = args[++i];
                    break;
                case "--fuse" when i + 1 < args.Length:
                    if (!float.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out float fuse))
                    {
                        Console.Error.WriteLine("--fuse 需要 0~1 之间的小数。");
                        return 2;
                    }
                    FuseChanceOverride = fuse;
                    break;
                case "--help":
                case "-h":
                    Console.WriteLine("用法: dungeon_check [--seeds N] [--out <路径>] [--map] [--gallery N] [--bench]");
                    Console.WriteLine("  --map         只跑 2D 字符地图的连通性体检（栅格化 + BFS），并打印统计");
                    Console.WriteLine("  --gallery N   地图模式下额外打印前 N 张字符画");
                    Console.WriteLine("  --bench       只测「规划 + 栅格化 + 体检」单次耗时（调试面板拖滑条会不会卡）");
                    Console.WriteLine("  --props       跑物件摆放体检（建筑/奖励/可破坏/不可破坏），验「摆完东西通路仍通」");
                    Console.WriteLine("  --options     用 3D 实机那套 DungeonOptions 默认值跑（与 --map / --props 配合）");
                    return 0;
                default:
                    Console.Error.WriteLine("未知参数: " + args[i]);
                    return 2;
            }
        }

        if (seeds <= 0)
        {
            Console.Error.WriteLine("--seeds 必须为正数。");
            return 2;
        }

        if (propsMode)
        {
            DungeonConfig dungeon = optionsMode ? DungeonOptionsDefaults() : BuildConfig();
            return PropCheck.Run(seeds, new DungeonMapConfig(), new DungeonPropConfig(), dungeon, gallery);
        }

        if (benchMode)
        {
            if (optionsMode)
            {
                return MapCheck.Run(seeds, new DungeonMapConfig(), DungeonOptionsDefaults(), gallery);
            }
            return MapCheck.RunBench(seeds, new DungeonMapConfig(), BuildConfig());
        }

        if (mapMode)
        {
            int code = MapCheck.Run(seeds, new DungeonMapConfig(), BuildConfig(), gallery);
            if (!string.IsNullOrEmpty(samplesPath))
            {
                MapSamples.Write(samplesPath, samplesCount, new DungeonMapConfig(), BuildConfig());
            }
            return code;
        }

        RunResult result = Run(seeds);
        string report = BuildReport(result, seeds);

        Console.Write(report);
        if (!string.IsNullOrEmpty(outPath))
        {
            string full = Path.GetFullPath(outPath);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(full, report, new UTF8Encoding(false));
            Console.WriteLine();
            Console.WriteLine("报告已写入: " + full);
        }

        return result.Failures.Count == 0 ? 0 : 1;
    }

    private sealed class RunResult
    {
        public List<string> Failures { get; } = new List<string>();

        public HashSet<string> LayoutHashes { get; } = new HashSet<string>(StringComparer.Ordinal);

        public int SeedsValidated { get; set; }

        public int GenerationFailures { get; set; }

        public int TotalRooms { get; set; }

        public int TotalLinks { get; set; }

        public int TotalDoors { get; set; }

        public int SecretLinks { get; set; }

        public int TotalSlots { get; set; }

        public int SlotOutOfBounds { get; set; }

        public int SlotOverlaps { get; set; }

        public int EmptyHiddenRooms { get; set; }

        public int EmptySpecialRooms { get; set; }

        public int EmptyPrototypeRooms { get; set; }

        public Dictionary<string, int> CategoryCounts { get; } = new Dictionary<string, int>(StringComparer.Ordinal);

        public Dictionary<string, int> KindCounts { get; } = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>房间宽/高取值的直方图（键 = 格数）。用来证明「自由大小」不是全图统一边长。</summary>
        public Dictionary<int, int> SideSizes { get; } = new Dictionary<int, int>();

        /// <summary>宽 ≠ 高的房间数（用户不接受「全是正方形」）。</summary>
        public int NonSquareRooms { get; set; }

        /// <summary>实际占地不是规整矩形的房间数（= 融合派出生的并集形状）。</summary>
        public int FusedRooms { get; set; }

        /// <summary>含墙占地（地板边长 + 两侧各一圈墙）的直方图（键 = 格数）。</summary>
        public Dictionary<int, int> FootprintSides { get; } = new Dictionary<int, int>();

        /// <summary>刚好是「地板 10×10 → 占地 12×12」的房间数（用户 2026-11-14 点名的那条算术）。</summary>
        public int TenByTenChecked { get; set; }
    }

    private static RunResult Run(int seeds)
    {
        RunResult result = new RunResult();
        DungeonConfig config = BuildConfig();
        RoomContentConfig contentConfig = BuildContentConfig();

        for (int seed = 0; seed < seeds; seed++)
        {
            // ★ 每颗种子都要**新造**规划器/内容规划器。
            // 它们持有的是**有状态**的随机流；共用一个实例连续喂不同 seed，等于从同一串随机数里
            // 接着往后取 —— 200 颗种子会收敛到同一张图（实测「不同布局数 = 1」），
            // 那样「换种子换地牢」这条最核心的性质就静默失效了。
            var planner = new FreeSizeRoomDungeonPlanner(new DeterministicRandom(PlannerSeed + seed), RoomTopologyDefaults.Categories());
            var contentPlanner = new GridContentPlanner(new DeterministicRandom(ContentSeed + seed), contentConfig);

            DungeonLayout layout;
            try
            {
                layout = planner.Plan(config, seed, new DungeonGeneration(1));
            }
            catch (Exception ex)
            {
                result.GenerationFailures++;
                result.Failures.Add("seed " + seed + " 生成抛异常: " + ex.GetType().Name + ": " + ex.Message);
                continue;
            }

            DungeonValidation.Report report = DungeonValidation.Validate(in layout);
            if (!report.IsValid)
            {
                result.Failures.Add("seed " + seed + " 布局不合法: " + JoinErrors(report));
                continue;
            }

            result.SeedsValidated++;
            result.TotalRooms += layout.RoomCount;
            result.TotalLinks += layout.LinkCount;
            result.TotalDoors += layout.DoorCount;

            // 用户 2026-11-13：「我想要的是自由大小」——尺寸必须真的发散，
            // 而不是「全图统一边长」。这两个统计就是这条要求的唯一可证指标。
            for (int r = 0; r < layout.RoomCount; r++)
            {
                RoomPlan room = layout.Rooms[r];
                int w = room.Footprint.Width;
                int d = room.Footprint.Depth;
                result.SideSizes.TryGetValue(w, out int cw);
                result.SideSizes[w] = cw + 1;
                result.SideSizes.TryGetValue(d, out int cd);
                result.SideSizes[d] = cd + 1;
                if (w != d)
                {
                    result.NonSquareRooms++;
                }
                if (room.Cells is { Length: > 0 } cells)
                {
                    // 融合房 = 实际格数 > 包围盒（形状不是规整矩形），或格数与 Footprint 的面积不等
                    if (cells.Length != w * d)
                    {
                        result.FusedRooms++;
                    }
                }

                // 用户 2026-11-14：「10x10 的房间实际显示应该是 12x12，上下左右各多 1 行墙」。
                // 这里统计**理论占地**（地板宽 + 两侧各 RoomWallRingCells 格墙），
                // 与 MapCheck 的逐格墙圈体检互为印证：一个验算术，一个验地图上真的有墙。
                int ring = DungeonConfig.RoomWallRingCells;
                int footprintW = w + (ring * 2);
                int footprintD = d + (ring * 2);
                result.FootprintSides.TryGetValue(footprintW, out int pw);
                result.FootprintSides[footprintW] = pw + 1;
                result.FootprintSides.TryGetValue(footprintD, out int pd);
                result.FootprintSides[footprintD] = pd + 1;
                if (w == 10 && d == 10 && footprintW == 12 && footprintD == 12)
                {
                    result.TenByTenChecked++;
                }
            }

            for (int r = 0; r < layout.RoomCount; r++)
            {
                string key = layout.Rooms[r].Category.ToString();
                result.CategoryCounts.TryGetValue(key, out int c);
                result.CategoryCounts[key] = c + 1;
            }
            for (int l = 0; l < layout.LinkCount; l++)
            {
                if (layout.Links[l].IsSecret)
                {
                    result.SecretLinks++;
                }
            }

            // 确定性：同 seed 再生成一次必须得到同一张图
            DungeonLayout again = planner.Plan(config, seed, new DungeonGeneration(1));
            if (!SameLayout(in layout, in again))
            {
                result.Failures.Add("seed " + seed + " 不可复现（同 seed 两次生成结果不同）。");
            }
            result.LayoutHashes.Add(HashLayout(in layout));

            CheckSlots(result, in layout, seed, contentPlanner, contentConfig);
            CheckMapInvariants(result, in layout, seed);
        }

        return result;
    }

    /// <summary>
    /// 用户 2026-11-13 提的两条硬要求，在**成品地图**上验，不看规划器内部：
    /// 道路不交叉、每面墙只有一个门。
    /// 都只看 <c>DungeonMap</c> 的格子与门表，规划器自己怎么想的不参与判断。
    /// </summary>
    private static void CheckMapInvariants(RunResult result, in DungeonLayout layout, int seed)
    {
        DungeonMap map = DungeonMapBuilder.Build(in layout, seed, null);
        if (!map.IsValid)
        {
            result.Failures.Add("seed " + seed + " 地图构建失败（DungeonMap.IsValid = false）。");
            return;
        }
        CheckCorridorNoCross(result, in map, seed);
        CheckOneDoorPerWallOnMap(result, in map, seed);
    }

    /// <summary>
    /// 「道路不交叉」的成品图上判据。
    /// <para>
    /// 宏格布局里两房之间固定隔 3 格（自己一侧墙 / 共享巷 / 对面一侧墙），走廊只准出现在这段里。
    /// 所以判据是：<b>每个 Corridor 格都必须落在某条链路的巷子带（含带两端各扩一格）内</b>。
    /// 一条走廊若为抄近路横穿房间主体、或两条走廊在房间之间某处十字交叉，
    /// 它的格子就会跑到所有巷子带之外 —— 这一步就抓得住。
    /// </para>
    /// </summary>
    private static void CheckCorridorNoCross(RunResult result, in DungeonMap map, int seed)
    {
        for (int z = 0; z < map.Height; z++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int k = map.Index(x, z);
                if (map.Kind[k] != DungeonCellKind.Corridor)
                {
                    continue;
                }
                if (!IsAdjacentToAnyBand(in map, x, z))
                {
                    result.Failures.Add("seed " + seed + " 走廊跑出巷子带：地图格 (" + x + "," + z
                        + ") 不在任何一条链路的共享巷内（说明路绕到了房间之间以外的地方）。");
                }
            }
        }
    }

    // 走廊格除了落在巷子带里，还可能**就贴在带的两端**：那是两间房自己的门洞，
    // 属于「墙被凿开」而不是「路绕出去」。所以判定放宽成「与某条带（向外各扩一格）相交」。
    private static bool IsAdjacentToAnyBand(in DungeonMap map, int mapX, int mapZ)
    {
        DungeonLayout layout = map.Layout;
        for (int l = 0; l < layout.LinkCount; l++)
        {
            RoomLink link = layout.Links[l];
            if (!BandOf(in layout, in link, out int bx0, out int bz0, out int bx1, out int bz1))
            {
                continue;
            }
            for (int lz = bz0 - 1; lz <= bz1; lz++)
            {
                for (int lx = bx0 - 1; lx <= bx1; lx++)
                {
                    if (map.ToMapX(lx) == mapX && map.ToMapZ(lz) == mapZ)
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>
    /// 链路两房之间的巷子带（布局坐标，半开区间）：两房真实格子沿链路朝向之间的空隙，
    /// 另一轴取两房重叠段。
    /// </summary>
    private static bool BandOf(
        in DungeonLayout layout, in RoomLink link,
        out int x0, out int z0, out int x1, out int z1)
    {
        x0 = 0;
        z0 = 0;
        x1 = 0;
        z1 = 0;
        if (!layout.Contains(link.A) || !layout.Contains(link.B))
        {
            return false;
        }
        RoomPlan roomA = layout[link.A];
        RoomPlan roomB = layout[link.B];
        (int ax0, int az0, int ax1, int az1) = SpanOf(in roomA);
        (int bx0, int bz0, int bx1, int bz1) = SpanOf(in roomB);
        switch (link.DirectionAB)
        {
            case RoomDirection.East:
                x0 = ax1;
                x1 = bx0;
                z0 = Math.Max(az0, bz0);
                z1 = Math.Min(az1, bz1);
                break;
            case RoomDirection.West:
                x0 = bx1;
                x1 = ax0;
                z0 = Math.Max(az0, bz0);
                z1 = Math.Min(az1, bz1);
                break;
            case RoomDirection.South:
                x0 = Math.Max(ax0, bx0);
                x1 = Math.Min(ax1, bx1);
                z0 = az1;
                z1 = bz0;
                break;
            case RoomDirection.North:
                x0 = Math.Max(ax0, bx0);
                x1 = Math.Min(ax1, bx1);
                z0 = bz1;
                z1 = az0;
                break;
            default:
                return false;
        }
        return x1 > x0 && z1 > z0;
    }

    // 房间真实占据的区间（布局坐标，半开）。Cell/Footprint 是包围盒，融合出的 L 形房要用格子。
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
            if (cells[i].X < x0) { x0 = cells[i].X; }
            if (cells[i].Z < z0) { z0 = cells[i].Z; }
            if (cells[i].X + 1 > x1) { x1 = cells[i].X + 1; }
            if (cells[i].Z + 1 > z1) { z1 = cells[i].Z + 1; }
        }
        return (x0, z0, x1, z1);
    }

    /// <summary>
    /// 「每面墙只有一个门」的成品图上判据：同一房间、同一朝向的门格数 ≤ 1。
    /// 与规划器内部的门表检查互为独立证据 —— 这里数的是<b>地图像素</b>，
    /// 门表说一扇、图里凿出两扇，照样抓得住。
    /// </summary>
    private static void CheckOneDoorPerWallOnMap(RunResult result, in DungeonMap map, int seed)
    {
        int[] perWall = new int[map.Layout.RoomCount * 4];
        for (int z = 0; z < map.Height; z++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int k = map.Index(x, z);
                if (map.Kind[k] != DungeonCellKind.Door)
                {
                    continue;
                }
                int slot = map.DoorSlot[k];
                if (slot < 0 || slot >= map.Layout.DoorCount)
                {
                    continue;
                }
                RoomDoor door = map.Layout.Doors[slot];
                int dir = (int)door.Direction;
                if (door.Room.Slot < 0 || dir < 0 || dir >= 4)
                {
                    continue;
                }
                perWall[(door.Room.Slot * 4) + dir]++;
            }
        }
        for (int s = 0; s < map.Layout.RoomCount; s++)
        {
            for (int d = 0; d < 4; d++)
            {
                int count = perWall[(s * 4) + d];
                if (count > 1)
                {
                    result.Failures.Add("seed " + seed + " 房间 " + s + " 的 " + (RoomDirection)d
                        + " 墙上有 " + count + " 个门格（要求每面墙只有一个门）。");
                }
            }
        }
    }

    private static void CheckSlots(
        RunResult result, in DungeonLayout layout, int seed,
        GridContentPlanner contentPlanner, RoomContentConfig contentConfig)
    {
        int capacity = contentPlanner.CountRequiredSlots(in layout);
        ContentSlot[] slots;
        try
        {
            slots = contentPlanner.Plan(layout, seed, capacity);
        }
        catch (Exception ex)
        {
            result.Failures.Add("seed " + seed + " 内容规划抛异常: " + ex.GetType().Name + ": " + ex.Message);
            return;
        }

        result.TotalSlots += slots.Length;

        Dictionary<int, List<ContentSlot>> byRoom = new Dictionary<int, List<ContentSlot>>();
        for (int i = 0; i < slots.Length; i++)
        {
            ContentSlot slot = slots[i];
            if (!layout.Contains(slot.Room))
            {
                result.Failures.Add("seed " + seed + " 槽位指向不存在的房间: " + slot);
                continue;
            }

            RoomPlan room = layout[slot.Room];
            if (slot.LocalX < 0f || slot.LocalZ < 0f
                || slot.LocalX > room.Footprint.Width - 1 || slot.LocalZ > room.Footprint.Depth - 1)
            {
                result.SlotOutOfBounds++;
                result.Failures.Add("seed " + seed + " 槽位越出房间边界: " + slot);
            }

            if (!byRoom.TryGetValue(slot.Room.Slot, out List<ContentSlot>? list))
            {
                list = new List<ContentSlot>();
                byRoom[slot.Room.Slot] = list;
            }
            for (int j = 0; j < list.Count; j++)
            {
                // 保底槽位允许挤：只把「圆心几乎重合」记为问题，间距偏小不算错。
                if (DungeonGridMath.CirclesOverlap(slot.LocalX, slot.LocalZ, slot.Radius,
                        list[j].LocalX, list[j].LocalZ, list[j].Radius * HalfRadiusFactor))
                {
                    result.SlotOverlaps++;
                    result.Failures.Add("seed " + seed + " 槽位重叠: " + slot + " 与 " + list[j]);
                }
            }
            list.Add(slot);

            string kindKey = slot.Kind.ToString();
            result.KindCounts.TryGetValue(kindKey, out int kc);
            result.KindCounts[kindKey] = kc + 1;
        }

        for (int r = 0; r < layout.RoomCount; r++)
        {
            RoomPlan room = layout.Rooms[r];
            byRoom.TryGetValue(room.Id.Slot, out List<ContentSlot>? roomSlots);
            bool hasInteractable = ContainsKind(roomSlots, ContentSlotKind.Interactable);
            bool hasProp = ContainsKind(roomSlots, ContentSlotKind.Prop);
            bool hasReward = ContainsKind(roomSlots, ContentSlotKind.Reward);
            bool hasSpawn = ContainsKind(roomSlots, ContentSlotKind.Spawn);

            switch (room.Category)
            {
                case RoomCategory.Special:
                    if (contentConfig.SpecialRoomInteractableCount > 0 && !hasInteractable && !hasProp)
                    {
                        result.EmptySpecialRooms++;
                        result.Failures.Add("seed " + seed + " 特殊房没有任何交互物/道具: " + room.Id);
                    }
                    break;
                case RoomCategory.Hidden:
                    if (contentConfig.HiddenRoomRewardCount > 0 && !hasReward)
                    {
                        result.EmptyHiddenRooms++;
                        result.Failures.Add("seed " + seed + " 隐藏房没有奖励: " + room.Id);
                    }
                    break;
                case RoomCategory.Prototype:
                    if (!hasSpawn)
                    {
                        result.EmptyPrototypeRooms++;
                        result.Failures.Add("seed " + seed + " 原型房没有刷怪点: " + room.Id);
                    }
                    break;
            }
        }
    }

    private const float HalfRadiusFactor = 0.5f; // arch-ok: 重叠容忍系数（半个半径），结构性阈值

    private static bool ContainsKind(List<ContentSlot>? slots, ContentSlotKind kind)
    {
        if (slots is null)
        {
            return false;
        }
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].Kind == kind)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 与 <c>DungeonOptions</c>（3D 实机那一套）的默认值逐项对齐的配置。
    /// <para>
    /// <b>为什么抄一份而不是引用</b>：<c>DungeonOptions</c> 在 <c>Game.Host</c> 里、依赖 Godot，
    /// 而本工具是纯控制台工程（不引用引擎），够不着。所以这里手抄一遍。
    /// </para>
    /// <para>
    /// <b>抄了就得管住</b>：改 <c>DungeonOptions</c> 的默认值时必须同步改这里，
    /// 否则「工具全绿」就不能代表「3D 实机能开」—— 2026-11-05 就吃过这个亏：
    /// 工具用 9×24/side=3，3D 默认是 8×8/side=1，隐藏房在后者里怎么都摆不下，
    /// 工具却一路绿。现在 <c>--options</c> 专门跑这一套数值，check_all 会用上。
    /// </para>
    /// </summary>
    private static DungeonConfig DungeonOptionsDefaults() => new DungeonConfig
    {
        // 以下逐项对应 DungeonOptions 的 *Default 常量。
        // ★ 2026-11-14 起房间下限是 RoomSideFloor = 10（加四周各一圈墙 = 12×12 占地），
        //   旧的 24×24 场景连一间最小房间都塞不下，必须与面板默认（SceneSize 96）同步。
        GridWidth = 96,
        GridHeight = 96,
        RoomSide = 10,
        RoomSideMin = 10,
        RoomSideMax = 14,
        // 与 DungeonOptions.FuseChanceDefault（0.5）对齐（见 BuildConfig 的同款注释）。
        // 单测/探针可用 --fuse 覆盖，用于证明「融合率越大，融合越多」。
        FuseChance = FuseChanceOverride ?? 0.5f,
        StartRoomSide = 4,
        BossRoomSide = 6,
        TargetRoomCount = 7,
        RoomCountTolerance = 1,
        HiddenRoomCount = 1,
        MinSpecialRooms = 1,
        MaxSpecialRooms = 2,
        MinBossDepth = 2,
        RoomsPerStep = 1,
        SpecialOnCriticalPathChance = 0f,
        MinHiddenDepth = 2,
        LoopDistance = 0,
        // 两房之间是「A 地板 → A 墙 → 中间 → B 墙 → B 地板」，空隙 < 3 时中间那格同时是双方的墙，
        // 拓扑上铺不出走廊；规划器另有 MinOpenGapCells 硬门槛，这里必须与 DungeonOptions 一致。
        MinRoomGap = 3,
        MaxRoomGap = 4,
        CellSizeMeters = 6f,
    };

    private static DungeonConfig BuildConfig() => new DungeonConfig
    {
        // 与面板默认（DungeonMap2DPanel.SliderRanges.SceneSize 默认 96）对齐。
        // 房间下限是 RoomSideFloor = 10，加四周各一圈墙后最小占地 12×12，40×40 一间最小房都摆不下 12 间。
        GridWidth = 96,
        GridHeight = 96,
        RoomSide = 10,
        // 与 DungeonOptions 的 RoomSideMin/Max 默认值对齐（自由尺寸：单间 10..14 格）。
        // 之前这里没写，导致 EffectiveRoomSideMin == EffectiveRoomSideMax == RoomSide == 4：
        // 每间房都被夹成 4×4 正方形，且大房间根本不在可抽范围里，融合率再高也抽不出可融合的尺寸。
        RoomSideMin = 10,
        RoomSideMax = 14,
        // 与 DungeonOptions.FuseChanceDefault（0.5）对齐。
        // 之前这里没写 → DungeonConfig.FuseChance 取默认 0 → 规划器里「融合率 0 = 不融合」，
        // 于是「融合房间机制」在整条工具链上一次都没被触发过，报告里也看不出来。
        // --fuse 可覆盖（默认 0.5），用来证明「融合率越大，融合越多」这条单调性。
        FuseChance = FuseChanceOverride ?? 0.5f,
        StartRoomSide = 4,
        BossRoomSide = 6,
        TargetRoomCount = 12,
        RoomCountTolerance = 2,
        HiddenRoomCount = 1,
        MinSpecialRooms = 1,
        MaxSpecialRooms = 3,
        MinBossDepth = 2,
        RoomsPerStep = 1,
        SpecialOnCriticalPathChance = 0.2f,
        MinHiddenDepth = 2,
        LoopDistance = 2,
        MinRoomGap = 3,
        MaxRoomGap = 4,
        CellSizeMeters = 6f,
    };

    private static RoomContentConfig BuildContentConfig() => new RoomContentConfig
    {
        StartRoomSpawnCount = 0,
        CombatRoomSpawnCount = 4,
        SpecialRoomSpawnCount = 0,
        BossRoomSpawnCount = 2,
        HiddenRoomSpawnCount = 0,
        SpecialRoomInteractableCount = 1,
        CombatRoomPropCount = 1,
        HiddenRoomRewardCount = 2,
        SlotRadius = 0.45f,
        WallClearance = 0.6f,
        DoorClearance = 0.9f,
        SlotPadding = 0.3f,
        PlacementAttempts = 60,
        SpawnRadiusMin = 0f,
        SpawnRadiusMax = 2f,
    };

    private static bool SameLayout(in DungeonLayout a, in DungeonLayout b)
    {
        if (a.RoomCount != b.RoomCount || a.LinkCount != b.LinkCount || a.DoorCount != b.DoorCount)
        {
            return false;
        }
        for (int i = 0; i < a.RoomCount; i++)
        {
            RoomPlan x = a.Rooms[i];
            RoomPlan y = b.Rooms[i];
            if (x.Id != y.Id || x.Category != y.Category || x.Cell != y.Cell || x.Depth != y.Depth
                || x.Footprint.Width != y.Footprint.Width || x.Footprint.Depth != y.Footprint.Depth
                || x.OnCriticalPath != y.OnCriticalPath)
            {
                return false;
            }
        }
        for (int i = 0; i < a.LinkCount; i++)
        {
            if (a.Links[i].A != b.Links[i].A || a.Links[i].B != b.Links[i].B
                || a.Links[i].DirectionAB != b.Links[i].DirectionAB || a.Links[i].IsSecret != b.Links[i].IsSecret)
            {
                return false;
            }
        }
        return a.Start == b.Start && a.Boss == b.Boss;
    }

    private static string HashLayout(in DungeonLayout layout)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < layout.RoomCount; i++)
        {
            RoomPlan r = layout.Rooms[i];
            sb.Append(r.Id.Slot).Append(',')
              .Append((int)r.Category).Append(',')
              .Append(r.Cell.X).Append(',')
              .Append(r.Cell.Z).Append(',')
              .Append(r.Footprint.Width).Append(',').Append(r.Footprint.Depth).Append(',')
              .Append(r.Depth).Append(';');
        }
        for (int i = 0; i < layout.LinkCount; i++)
        {
            RoomLink link = layout.Links[i];
            sb.Append(link.A.Slot).Append('-').Append(link.B.Slot).Append(',')
              .Append((int)link.DirectionAB).Append(link.IsSecret ? ",S" : ",M").Append(';');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static string JoinErrors(DungeonValidation.Report report)
    {
        if (report.Errors is null)
        {
            return "(无明细)";
        }
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < report.Errors.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(" / ");
            }
            sb.Append(report.Errors[i]);
        }
        return sb.ToString();
    }

    private static string BuildReport(RunResult r, int seeds)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 地牢规划器校验报告");
        sb.AppendLine();
        sb.AppendLine("结论: **" + (r.Failures.Count == 0 ? "PASS" : "FAIL") + "**");
        sb.AppendLine();
        sb.AppendLine("| 指标 | 值 |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| 种子数 | " + Int(seeds) + " |");
        sb.AppendLine("| 通过 DungeonValidation | " + Int(r.SeedsValidated) + " |");
        sb.AppendLine("| 生成抛异常 | " + Int(r.GenerationFailures) + " |");
        sb.AppendLine("| 不同布局数 | " + Int(r.LayoutHashes.Count) + " |");
        sb.AppendLine("| 房间总数 | " + Int(r.TotalRooms) + " |");
        sb.AppendLine("| 链路总数 | " + Int(r.TotalLinks) + " |");
        sb.AppendLine("| 其中秘密链路 | " + Int(r.SecretLinks) + " |");
        sb.AppendLine("| 门总数 | " + Int(r.TotalDoors) + " |");
        sb.AppendLine("| 内容槽位总数 | " + Int(r.TotalSlots) + " |");
        sb.AppendLine("| 槽位越界 | " + Int(r.SlotOutOfBounds) + " |");
        sb.AppendLine("| 槽位重叠 | " + Int(r.SlotOverlaps) + " |");
        sb.AppendLine("| 空特殊房 | " + Int(r.EmptySpecialRooms) + " |");
        sb.AppendLine("| 空隐藏房 | " + Int(r.EmptyHiddenRooms) + " |");
        sb.AppendLine("| 空原型房 | " + Int(r.EmptyPrototypeRooms) + " |");
        sb.AppendLine();

        // 用户 2026-11-13 第 2 轮验收口径：「我想要的是自由大小，这样才有概率触发融合房间机制」——
        // 下面三块是这条要求唯一的可证指标：尺寸必须发散、必须有不正方形、必须真的融合出并集形状。
        sb.AppendLine("## 房间尺寸分布（宽/高各自统计，格）");
        sb.AppendLine();
        sb.AppendLine("| 边长 | 次数 |");
        sb.AppendLine("|---|---|");
        foreach (KeyValuePair<int, int> kv in SortedInt(r.SideSizes))
        {
            sb.AppendLine("| " + Int(kv.Key) + " | " + Int(kv.Value) + " |");
        }
        sb.AppendLine();
        sb.AppendLine("| 指标 | 值 |");
        sb.AppendLine("|---|---|");
        sb.AppendLine("| 不同边长的种数 | " + Int(r.SideSizes.Count) + " |");
        sb.AppendLine("| 宽 ≠ 高的房间数 | " + Int(r.NonSquareRooms) + " |");
        sb.AppendLine("| 融合房数（实际格 ≠ 包围盒矩形） | " + Int(r.FusedRooms) + " |");
        sb.AppendLine("| 地板 10×10 → 占地 12×12 的房间数（上下左右各一圈墙） | " + Int(r.TenByTenChecked) + " |");
        sb.AppendLine();
        sb.AppendLine("### 含墙占地（地板边长 + 两侧各 " + Int(DungeonConfig.RoomWallRingCells) + " 格墙）");
        sb.AppendLine();
        sb.AppendLine("| 占地边长 | 次数 |");
        sb.AppendLine("|---|---|");
        foreach (KeyValuePair<int, int> kv in SortedInt(r.FootprintSides))
        {
            sb.AppendLine("| " + Int(kv.Key) + " | " + Int(kv.Value) + " |");
        }
        sb.AppendLine();

        sb.AppendLine("## 房间类别分布");
        sb.AppendLine();
        sb.AppendLine("| 类别 | 数量 |");
        sb.AppendLine("|---|---|");
        foreach (KeyValuePair<string, int> kv in Sorted(r.CategoryCounts))
        {
            sb.AppendLine("| " + kv.Key + " | " + Int(kv.Value) + " |");
        }
        sb.AppendLine();

        sb.AppendLine("## 内容槽位种类分布");
        sb.AppendLine();
        sb.AppendLine("| 种类 | 数量 |");
        sb.AppendLine("|---|---|");
        foreach (KeyValuePair<string, int> kv in Sorted(r.KindCounts))
        {
            sb.AppendLine("| " + kv.Key + " | " + Int(kv.Value) + " |");
        }
        sb.AppendLine();

        if (r.Failures.Count == 0)
        {
            sb.AppendLine("全部断言通过，无失败明细。");
        }
        else
        {
            sb.AppendLine("## 失败明细（共 " + Int(r.Failures.Count) + " 条，最多显示 " + Int(MaxFailureLines) + " 条）");
            sb.AppendLine();
            int shown = Math.Min(r.Failures.Count, MaxFailureLines);
            for (int i = 0; i < shown; i++)
            {
                sb.AppendLine("- " + r.Failures[i]);
            }
            if (r.Failures.Count > shown)
            {
                sb.AppendLine("- …… 其余 " + Int(r.Failures.Count - shown) + " 条省略");
            }
        }

        return sb.ToString();
    }

    private static List<KeyValuePair<string, int>> Sorted(Dictionary<string, int> map)
    {
        List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>(map);
        items.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return items;
    }

    private static List<KeyValuePair<int, int>> SortedInt(Dictionary<int, int> map)
    {
        List<KeyValuePair<int, int>> items = new List<KeyValuePair<int, int>>(map);
        items.Sort((a, b) => a.Key.CompareTo(b.Key));
        return items;
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}

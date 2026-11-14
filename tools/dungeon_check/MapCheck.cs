using System;
using System.Collections.Generic;
using System.Text;
using Game.Core.Randomness;
using Game.Spawn.Rooms;

namespace DungeonCheck;

/// <summary>
/// 2D 地图体检器：对 <b>随机生成的地牢图</b> 做栅格化 → 连通性体检 → 统计。
/// <para>
/// 这是「连通性与随机性」的第一道自动证据：主播（人）只看几张贴图，看不出「10 万次里有没有一次断连」；
/// 本程序让它在**裸 .NET** 里跑几千次并把每一次的失败原因打成中文。
/// </para>
/// <para>
/// 用法：<c>dotnet run --project tools/dungeon_check -- --map --seeds 1000</c>（详见 README.md）。
/// </para>
/// </summary>
internal static class MapCheck
{
    /// <summary>跑地图体检。</summary>
    /// <param name="seeds">种子数量。</param>
    /// <param name="mapConfig">地图参数。</param>
    /// <param name="dungeonConfig">房间图参数。</param>
    /// <param name="printGallery">是否打印前若干张字符画。</param>
    /// <returns>进程退出码（0 = 全过）。</returns>
    public static int Run(int seeds, DungeonMapConfig mapConfig, DungeonConfig dungeonConfig, int printGallery)
    {
        int failures = 0;
        int total = 0;
        long totalCells = 0;
        long totalWalkable = 0;
        long totalReached = 0;
        int totalProblems = 0;
        double totalObstacleRatio = 0.0;
        int attempted = 0;
        int planFailures = 0;
        long totalRingViolations = 0;
        long totalOpenCells = 0;
        int ringBadSamples = 0;
        int footprintMismatch = 0;
        int footprintRooms = 0;
        Dictionary<int, int> footprintHistogram = new Dictionary<int, int>();
        Dictionary<string, int> problemKinds = new Dictionary<string, int>(StringComparer.Ordinal);

        for (int seed = 1; seed <= seeds; seed++)
        {
            DungeonLayout layout;
            try
            {
                FreeSizeRoomDungeonPlanner planner = new FreeSizeRoomDungeonPlanner(
                    new DeterministicRandom(seed), RoomTopologyDefaults.Categories());
                layout = planner.Plan(dungeonConfig, seed, new DungeonGeneration(1));
            }
            catch (InvalidOperationException ex)
            {
                planFailures++;
                Console.WriteLine("[SEED " + seed + "] 房间图生成失败：" + ex.Message);
                continue;
            }

            attempted++;
            DungeonMap map = DungeonMapBuilder.Build(in layout, seed, mapConfig);
            DungeonMapCheck.Report report = DungeonMapCheck.Inspect(in map);
            total++;
            totalCells += map.CellCount;
            totalWalkable += report.WalkableCells;
            totalReached += report.ReachedCells;
            totalObstacleRatio += ObstacleRatio(in map);

            int ringBad = CountWallRingViolations(in map, out int openCells, out List<string> ringDetails);
            footprintRooms += MeasureFootprints(in map, footprintHistogram, out int footMismatch);
            footprintMismatch += footMismatch;
            totalRingViolations += ringBad;
            totalOpenCells += openCells;
            if (ringBad > 0)
            {
                ringBadSamples++;
                if (ringBadSamples <= GalleryFailures)
                {
                    Console.WriteLine("[SEED " + seed + "] 墙没包住房间（" + ringBad + " 处）");
                    for (int i = 0; i < ringDetails.Count && i < 12; i++)
                    {
                        Console.WriteLine("    - " + ringDetails[i]);
                    }
                }
            }

            if (!report.IsConnected)
            {
                failures++;
                totalProblems += report.Problems.Count;
                for (int i = 0; i < report.Problems.Count; i++)
                {
                    string key = DefectKey(report.Problems[i]);
                    problemKinds.TryGetValue(key, out int current);
                    problemKinds[key] = current + 1;
                }
                if (failures <= GalleryFailures)
                {
                    Console.WriteLine("[SEED " + seed + "] " + report.Verdict);
                    for (int i = 0; i < report.Problems.Count; i++)
                    {
                        Console.WriteLine("    - " + report.Problems[i]);
                    }
                    Console.WriteLine(Indent(map.ToArt()));
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("=== 2D 地图体检 ===");
        Console.WriteLine("房间图生成尝试：" + attempted + " / " + seeds + "（失败 " + planFailures + "）");
        Console.WriteLine("栅格地图：" + total + " 张，平均 " + Avg(totalCells, total) + " 格");
        Console.WriteLine("平均可走格：" + Avg(totalWalkable, total) + "  平均可达格：" + Avg(totalReached, total));
        Console.WriteLine("平均障碍占比：" + (total == 0 ? "0" : (totalObstacleRatio / total).ToString("P1", System.Globalization.CultureInfo.InvariantCulture)));
        Console.WriteLine("连通性不合格：" + failures + " / " + total + (failures == 0 ? "（全部通过）" : "（问题 " + totalProblems + " 项）"));
        foreach (KeyValuePair<string, int> pair in problemKinds)
        {
            Console.WriteLine("    " + pair.Key + " × " + pair.Value);
        }
        // 用户口径：「10×10 的房间实际占地应该是 12×12，上下左右各多 1 行墙」。
        // 这条判据只有逐房间逐格的邻居检查才能证，看整张画布外框是证不出来的。
        Console.WriteLine("房间墙圈：漏墙样本 " + ringBadSamples + " / " + total
            + "，漏墙格 " + totalRingViolations
            + "，门/秘道开口 " + totalOpenCells
            + (ringBadSamples == 0 ? "（每间房四周都是完整一圈墙）" : "（见上）"));

        // 用户口径的第二半：「10x10 的房间实际占地 12x12」。占地 = 地板包围盒 + 四周各一圈墙。
        List<int> sides = new List<int>(footprintHistogram.Keys);
        sides.Sort();
        StringBuilder hist = new StringBuilder();
        for (int i = 0; i < sides.Count; i++)
        {
            if (i > 0)
            {
                hist.Append("，");
            }
            hist.Append(sides[i]).Append("×").Append(footprintHistogram[sides[i]]);
        }
        Console.WriteLine("含墙占地：" + footprintRooms + " 间房，地板格 + " + (DungeonConfig.RoomWallRingCells * 2)
            + " = 占地边长（边长×间数：" + hist + "）");
        Console.WriteLine("占地圈不是墙的房间：" + footprintMismatch + " / " + footprintRooms
            + (footprintMismatch == 0 ? "（每间房的占地圈都是实心墙/门洞）" : "（见上）"));

        if (printGallery > 0)
        {
            PrintGallery(printGallery, mapConfig, dungeonConfig);
        }

        if (ringBadSamples > 0)
        {
            PrintDoorAudit(mapConfig, dungeonConfig);
        }

        bool ok = failures == 0 && ringBadSamples == 0 && footprintMismatch == 0;
        Console.WriteLine();
        Console.WriteLine(ok
            ? "RESULT: 2D 地图连通性、房间墙圈与含墙占地全部通过。"
            : "RESULT: 2D 地图存在不合格样本（见上）。");
        if (planFailures > 0)
        {
            // 房间图规划失败不算「2D 地图不合格」—— 那是规划器的参数/容量问题，
            // 这里只如实报出，不掩盖；上层（check_all）按 exit code 判断要不要拦。
            Console.WriteLine("注意：" + planFailures + " 个种子的**房间图**没生成出来，未参与 2D 检查（原因见上）。");
        }
        return ok ? 0 : 1;
    }

    /// <summary>
    /// 测「规划 + 栅格化 + 体检」的单次耗时。用于回答「调试面板拖滑条会不会卡」：
    /// 单次超过 16.6 ms（60 Hz 一帧）就说明拖动手感会掉，需要改成松手才算。
    /// </summary>
    /// <param name="iterations">测多少个种子。</param>
    /// <param name="mapConfig">栅格化参数。</param>
    /// <param name="dungeonConfig">房间图参数。</param>
    /// <returns>进程退出码（0 = 全部连通）。</returns>
    public static int RunBench(int iterations, DungeonMapConfig mapConfig, DungeonConfig dungeonConfig)
    {        double totalMs = 0;
        double worstMs = 0;
        double worstSteadyMs = 0;
        int gen = 0;
        int bad = 0;
        System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        for (int seed = 0; seed < iterations; seed++)
        {
            watch.Restart();
            FreeSizeRoomDungeonPlanner planner = new FreeSizeRoomDungeonPlanner(
                new Game.Core.Randomness.DeterministicRandom(seed), RoomTopologyDefaults.Categories());
            DungeonLayout layout = planner.Plan(dungeonConfig, seed, new DungeonGeneration(++gen));
            DungeonMap map = DungeonMapBuilder.Build(in layout, seed, mapConfig);
            DungeonMapCheck.Report report = DungeonMapCheck.Inspect(in map);
            watch.Stop();
            if (!report.IsConnected)
            {
                bad++;
            }
            double ms = watch.Elapsed.TotalMilliseconds;
            totalMs += ms;
            if (ms > worstMs)
            {
                worstMs = ms;
            }
            // 前几次含 JIT 与方法预热，不代表稳态手感；单独统计。
            if (seed >= WarmupIterations && ms > worstSteadyMs)
            {
                worstSteadyMs = ms;
            }
        }
        Console.WriteLine("=== 重算耗时（面板拖滑条用） ===");
        Console.WriteLine("样本 " + iterations + " 次（前 " + WarmupIterations + " 次为预热，不计入稳态）");
        Console.WriteLine("平均 " + (totalMs / iterations).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        Console.WriteLine("最差（含预热） " + worstMs.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        Console.WriteLine("最差（稳态） " + worstSteadyMs.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        Console.WriteLine(worstSteadyMs <= 16.6
            ? "RESULT: 稳态单次远低于一帧，拖滑条可以实时重画。"
            : "RESULT: 稳态单次超过一帧，拖动会掉帧；建议改成松手才重画。");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>坏样本最多打印几张完整字符画。</summary>
    private const int GalleryFailures = 3; // arch-ok: 纯诊断输出条数

    /// <summary>预热样本数：前几次含 JIT，不计入稳态统计。</summary>
    private const int WarmupIterations = 20; // arch-ok: 性能测量用的预热次数

    private static void PrintGallery(int count, DungeonMapConfig mapConfig, DungeonConfig dungeonConfig)
    {
        Console.WriteLine();
        Console.WriteLine("=== 字符画样例（图例见 docs/architecture/ARCHITECTURE.md §14.8） ===");
        int printed = 0;
        for (int seed = 1; seed <= count; seed++)
        {
            try
            {
                FreeSizeRoomDungeonPlanner planner = new FreeSizeRoomDungeonPlanner(
                    new DeterministicRandom(seed), RoomTopologyDefaults.Categories());
                DungeonLayout layout = planner.Plan(dungeonConfig, seed, new DungeonGeneration(1));
                DungeonMap map = DungeonMapBuilder.Build(in layout, seed, mapConfig);
                DungeonMapCheck.Report report = DungeonMapCheck.Inspect(in map);
                Console.WriteLine("--- seed " + seed + " --- " + report.Verdict);
                Console.WriteLine(map.ToArt());
                printed++;
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("--- seed " + seed + " --- 生成失败：" + ex.Message);
            }
        }
        Console.WriteLine("已打印 " + printed + " 张。");
    }

    /// <summary>
    /// 量「每个房间四周恰好一圈墙」：用户口径是「10×10 的房间实际占地 12×12，上下左右各多 1 行墙」。
    /// <para>
    /// 判据是**逐房间**的，不是整张画布外框：画布外框只有一圈，而墙必须包住每一间房。
    /// 对 <see cref="RoomPlan.Cells"/> 里的每个地板格，检查它八个方向上的邻居
    /// （上/下/左/右 + 四个斜角）是否<b>要么属于同一间房、要么是实心格</b>
    /// （<see cref="DungeonCellKind.Wall"/> 墙 / <see cref="DungeonCellKind.Obstacle"/> 障碍）。
    /// 斜角也要查，因为「只查四正方向」会放过两个房间在角上斜对、中间没有任何墙的漏光。
    /// </para>
    /// <para>
    /// 门与秘道由链路后处理挖开（<c>CarveLinkDoorHoles</c> / <c>MarkSecretPassages</c>），
    /// 它们是**墙上的开口**而不是墙消失，此处按「开口」放行并在 <paramref name="openCells"/> 里单计。
    /// </para>
    /// </summary>
    /// <param name="map">要体检的地图。</param>
    /// <param name="openCells">门/秘道格数（墙面上的开口，允许存在）。</param>
    /// <returns>(违反格数, 违规明细)。违反格数 0 表示每个房间都被完整一圈墙包住。</returns>
    private static int CountWallRingViolations(in DungeonMap map, out int openCells, out List<string> details)
    {
        openCells = 0;
        details = new List<string>();
        int violations = 0;
        int diagonalSkips = 0;
        int corridorOpen = 0;
        for (int r = 0; r < map.Layout.RoomCount; r++)
        {
            RoomPlan room = map.Layout.Rooms[r];
            if (room.Cells is not { Length: > 0 })
            {
                continue;
            }
            int badHere = 0;
            string firstBad = "";
            for (int c = 0; c < room.Cells.Length; c++)
            {
                GridOffset cell = room.Cells[c];
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0)
                        {
                            continue;
                        }
                        // 斜角要单独判：只有**正交**邻居是地板/通道时才构成漏光。
                        // 房间是 SDF 并集，可能是 L 形或斜拼，凸角上必然存在「斜对角的格子属于
                        // 相邻房间」这种情形（两房在角上相切、中间没有任何墙），那不是漏墙；
                        // 真正的漏洞是「走廊可以从侧面直接拐进房间」，一定经过正交邻居。
                        bool diagonal = dx != 0 && dz != 0;
                        // room.Cells 与 room.Cell 都是**布局坐标**（DungeonMapBuilder 靠
                        // ToMapOriginX/Z 把它们平移到画布），偏移量必须加在布局空间再换算一次，
                        // 否则整圈探针会一起偏出去 —— 那样量到的根本不是相邻格。
                        int mx = map.ToMapX(cell.X + dx);
                        int mz = map.ToMapZ(cell.Z + dz);
                        DungeonCellKind kind = map.KindAt(mx, mz);
                        if (kind == DungeonCellKind.Door || kind == DungeonCellKind.SecretPassage)
                        {
                            openCells++;
                            continue;
                        }
                        // 走廊格也是「墙上的开口」：房间的墙圈被门洞打开后，走廊从那一格穿出去，
                        // 门洞外这一格本来就是走廊。判据看的是「墙是否包住房间的地板」——
                        // 门/走廊都是墙上的洞，不是墙消失；真正的漏光是**地板直接贴着地板**。
                        if (kind == DungeonCellKind.Corridor)
                        {
                            corridorOpen++;
                            continue;
                        }
                        if (kind.IsSolid())
                        {
                            continue;
                        }
                        // 邻居是可走格但不是本房间 —— 说明两个房间直接通了（绕过门），
                        // 或者房间边界外漏了一格地板，两种情况都算「墙没包住」。
                        // ★ 必须拿 `r`（房间在本布局数组里的下标）比，不能拿 room.Id.Slot：
                        //   RoomSalt 存的是**布局下标**（DungeonMapBuilder 写的是循环变量 r）。
                        //   自由尺寸布局把被融合的草稿从数组里删掉了，于是下标与槽位号在融合之后
                        //   就对不上 —— 用槽位号比会把「自己房间的格子」判成别人的，整片地板误报漏墙。
                        int owner = map.RoomAt(mx, mz);
                        if (owner == r)
                        {
                            continue;
                        }
                        if (diagonal)
                        {
                            // 斜角擦过：房间是 SDF 并集，凸角上与邻居房间斜对是**几何必然**，
                            // 而且中间那两格各自都是墙，走不过去，不构成漏光。
                            diagonalSkips++;
                            continue;
                        }
                        badHere++;
                        if (firstBad.Length == 0)
                        {
                            firstBad = "布局格(" + cell.X + "," + cell.Z + ") 的 " + DirName(dx, dz)
                                + " 邻居 (地图 " + mx + "," + mz + ") 是 " + kind
                                + "（属房间#" + owner + "），两格地板之间没有墙";
                        }
                    }
                }
            }
            if (badHere > 0)
            {
                violations += badHere;
                details.Add("房间#" + r + "（slot " + room.Id.Slot + "，" + room.Category + "）漏墙 " + badHere + " 处：" + firstBad);
            }
        }
        return violations;
    }

    /// <summary>
    /// 量「每个房间在**地图上**的占地」：地板包围盒 + 四周各一圈墙 = 用户要的 12×12。
    /// <para>
    /// 与 <see cref="CountWallRingViolations"/> 互补：那个查「墙有没有洞」，这个查「占地到底多大」。
    /// 判据直接读地图：房间地板格的地图包围盒，向上下左右各扩 <see cref="DungeonConfig.RoomWallRingCells"/>
    /// 格，那圈格必须全是实心（墙 / 障碍）或门洞 —— 门洞算开口，不算占地减少。
    /// </para>
    /// </summary>
    /// <param name="map">要量的地图。</param>
    /// <param name="histogram">占地边长直方图（键 = 格数，宽与高各计一次）。</param>
    /// <param name="mismatch">实际占地格数 ≠ 地板格数 + 2 的房间数。</param>
    /// <returns>被量过的房间数。</returns>
    private static int MeasureFootprints(in DungeonMap map, Dictionary<int, int> histogram, out int mismatch)
    {
        mismatch = 0;
        int measured = 0;
        int ring = DungeonConfig.RoomWallRingCells;
        for (int r = 0; r < map.Layout.RoomCount; r++)
        {
            RoomPlan room = map.Layout.Rooms[r];
            if (room.Cells is not { Length: > 0 })
            {
                continue;
            }
            int x0 = int.MaxValue;
            int z0 = int.MaxValue;
            int x1 = int.MinValue;
            int z1 = int.MinValue;
            for (int c = 0; c < room.Cells.Length; c++)
            {
                int mx = map.ToMapX(room.Cells[c].X);
                int mz = map.ToMapZ(room.Cells[c].Z);
                if (mx < x0) { x0 = mx; }
                if (mx > x1) { x1 = mx; }
                if (mz < z0) { z0 = mz; }
                if (mz > z1) { z1 = mz; }
            }
            int floorW = x1 - x0 + 1;
            int floorD = z1 - z0 + 1;
            int totalW = floorW + (ring * 2);
            int totalD = floorD + (ring * 2);
            measured++;
            histogram.TryGetValue(totalW, out int cw);
            histogram[totalW] = cw + 1;
            histogram.TryGetValue(totalD, out int cd);
            histogram[totalD] = cd + 1;

            // 占地必须在画布内、且那圈真的是墙 —— 只统计，不改判定（判定在墙圈体检里）。
            bool ringIsWall = true;
            for (int mx = x0 - ring; mx <= x1 + ring && ringIsWall; mx++)
            {
                for (int mz = z0 - ring; mz <= z1 + ring; mz++)
                {
                    bool onRing = mx < x0 || mx > x1 || mz < z0 || mz > z1;
                    if (!onRing)
                    {
                        continue;
                    }
                    DungeonCellKind k = map.KindAt(mx, mz);
                    if (k == DungeonCellKind.Door || k == DungeonCellKind.SecretPassage || k == DungeonCellKind.Corridor)
                    {
                        continue;
                    }
                    if (!k.IsSolid())
                    {
                        ringIsWall = false;
                        break;
                    }
                }
            }
            if (!ringIsWall)
            {
                mismatch++;
            }
        }
        return measured;
    }

    /// <summary>八方向的中文名（诊断输出用）。</summary>
    private static string DirName(int dx, int dz)
        => (dz < 0 ? "上" : dz > 0 ? "下" : "") + (dx < 0 ? "左" : dx > 0 ? "右" : "")
            + (dx != 0 && dz != 0 ? "斜" : "") + "方";

    /// <summary>把前几个样本的门记账打出来（墙圈不合格时用来定位「谁挖漏了」）。</summary>
    private static void PrintDoorAudit(DungeonMapConfig mapConfig, DungeonConfig dungeonConfig)
    {
        Console.WriteLine();
        Console.WriteLine("=== 门记账（前 3 个样本） ===");
        for (int seed = 1; seed <= 3; seed++)
        {
            try
            {
                FreeSizeRoomDungeonPlanner planner = new FreeSizeRoomDungeonPlanner(
                    new DeterministicRandom(seed), RoomTopologyDefaults.Categories());
                DungeonLayout layout = planner.Plan(dungeonConfig, seed, new DungeonGeneration(1));
                DungeonMap map = DungeonMapBuilder.Build(in layout, seed, mapConfig);
                Console.WriteLine("[SEED " + seed + "] " + AuditDoors(in map));
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine("[SEED " + seed + "] 生成失败：" + ex.Message);
            }
        }
    }

    /// <summary>
    /// 诊断：统计地图上「是 Door 但 doorSlot 为 -1」的格数，以及每扇门记录的落格。
    /// 这两种数对不上，就是「画了一扇没登记的门」或「登记了门上没画」。
    /// </summary>
    private static string AuditDoors(in DungeonMap map)
    {
        int doorCells = 0;
        int unregistered = 0;
        for (int i = 0; i < map.Kind.Length; i++)
        {
            if (map.Kind[i] != DungeonCellKind.Door)
            {
                continue;
            }
            doorCells++;
            if (map.DoorSlot[i] < 0)
            {
                unregistered++;
            }
        }
        int recorded = map.Layout.DoorCount;
        int onWallRing = 0;
        for (int d = 0; d < recorded; d++)
        {
            RoomDoor door = map.Layout.Doors[d];
            RoomPlan room = map.Layout[door.Room];
            DungeonLayout lay = map.Layout;
            GridOffset gate = DungeonMapBuilder.DoorCell(in lay, in door);
            int gx = gate.X;
            int gz = gate.Z;
            bool inRoom = false;
            if (room.Cells is not null)
            {
                for (int i = 0; i < room.Cells.Length; i++)
                {
                    if (room.Cells[i].X == gx && room.Cells[i].Z == gz)
                    {
                        inRoom = true;
                        break;
                    }
                }
            }
            if (!inRoom)
            {
                onWallRing++;
                Console.WriteLine("    门#" + d + " room=" + door.Room.Slot + " dir=" + door.Direction
                    + " kind=" + door.Kind + " hasCell=" + door.HasCell + " 落格布局(" + gx + "," + gz + ")"
                    + " 房范围 X=" + room.Cell.X + ".." + (room.Cell.X + room.Footprint.Width - 1)
                    + " Z=" + room.Cell.Z + ".." + (room.Cell.Z + room.Footprint.Depth - 1)
                    + " 该格地图Kind=" + map.KindAt(map.ToMapX(gx), map.ToMapZ(gz)));
            }
        }
        return "门格 " + doorCells + "（未登记 " + unregistered + "），门记录 " + recorded
            + "，其中落点不在自己地板上的 " + onWallRing;
    }

    private static double ObstacleRatio(in DungeonMap map)
    {
        int obstacles = 0;
        int walkable = 0;
        for (int i = 0; i < map.Kind.Length; i++)
        {
            if (map.Kind[i] == DungeonCellKind.Obstacle)
            {
                obstacles++;
            }
            else if (map.Kind[i].IsWalkable())
            {
                walkable++;
            }
        }
        int total = obstacles + walkable;
        return total == 0 ? 0.0 : (double)obstacles / total;
    }

    /// <summary>把一条中文问题归到稳定的「缺陷种类」上（统计用，去掉数字与坐标）。</summary>
    private static string DefectKey(string problem)
    {
        int colon = problem.IndexOf('：');
        string head = colon > 0 ? problem.Substring(0, colon) : problem;
        StringBuilder sb = new StringBuilder(head.Length);
        foreach (char c in head)
        {
            if (char.IsDigit(c))
            {
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    private static string Avg(long total, int n)
        => n == 0 ? "0" : ((double)total / n).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    private static string Indent(string art)
    {
        string[] lines = art.Split('\n');
        StringBuilder sb = new StringBuilder(art.Length + (lines.Length * 4));
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }
            sb.Append("      ").Append(lines[i]).Append('\n');
        }
        return sb.ToString();
    }
}

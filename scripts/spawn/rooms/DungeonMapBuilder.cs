using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Randomness;

namespace Game.Spawn.Rooms;

/// <summary>
/// 房间图 → 2D 字符地图的**唯一实现**（<see cref="DungeonMap"/> 的生产者）。
/// <para>
/// <b>规则</b>（每一格恰好一个字符，从「最粗」到「最细」覆盖）：
/// </para>
/// <list type="number">
/// <item>地图以最大房间包围盒为画布（+ 留白），默认整张画布先填 <see cref="DungeonCellKind.Wall"/>。</item>
/// <item>每个房间把 <c>[X, X+Side) × [Z, Z+Side)</c> 填成 <see cref="DungeonCellKind.Floor"/>（房型字符由 <see cref="DungeonMap"/> 渲染）。</item>
/// <item>链路贴边的**那一行/那一列**保持 <see cref="DungeonCellKind.Wall"/>——**两房共享同一道墙**，
/// 只在门所在那一格开口（见 <see cref="DungeonCellKind.Corridor"/> 的说明：共享边被整条挖成通道，
/// 等于「两房之间没有墙」，用户实测就是「灰色墙体没有包住房间」）</item>
/// <item>门（<see cref="RoomDoor"/>）落在重叠区中点 → <see cref="DungeonCellKind.Door"/>；
/// 两端各一扇门指向同一个几何位置（这正是「A 的门与 B 的门对得上」的可视化）</item>
/// <item>非关键路径房间撒障碍 → <see cref="DungeonCellKind.Obstacle"/>；起点房默认留空。</item>
/// </list>
/// <para>
/// <b>为什么障碍只用「随机撒 + 约束」而不是雕刻房间</b>：用户要的是「方块代表障碍」——
/// 撒完之后 <see cref="DungeonMapCheck"/> 用 BFS 验证「房内连通、跨房连通」，
/// 撒得不好就报告/修，而不是靠人肉盯图。这样「随机性」与「合理性」各自有独立的、可测的判据。
/// </para>
/// <para>
/// <b>确定性</b>：同一 seed + 同一配置 → 同一张图（逐字符）。随机只走注入的 <see cref="IRandomProvider"/>，
/// 不用 <c>Random.Shared</c>、不依赖字典遍历顺序。
/// </para>
/// </summary>
public static class DungeonMapBuilder
{
    /// <summary>障碍子流盐：与房间图、内容、装饰的随机流互不干扰（改这个值 = 让历史地图回放失效）。</summary>
    private const int ObstacleSalt = 0x4D50; // arch-ok: 随机子流盐常量（名字即契约），非玩法数值

    /// <summary>四向邻居。</summary>
    private static readonly (int Dx, int Dz)[] Neighbours =
    {
        (0, 1), // South
        (1, 0), // East
        (0, -1), // North
        (-1, 0), // West
    };

    /// <summary>
    /// 把房间图栅格化成一张 2D 地图。
    /// </summary>
    /// <param name="layout">房间图（<see cref="DungeonLayout"/>；必须已通过 <see cref="DungeonValidation"/>）。</param>
    /// <param name="seed">随机种子（障碍撒点用；同 seed 同图）。</param>
    /// <param name="config">地图参数（null = 默认）。</param>
    /// <returns>不可变的地图快照。</returns>
    /// <exception cref="InvalidOperationException">布局为空/不合法，或参数非法。</exception>
    public static DungeonMap Build(in DungeonLayout layout, int seed, DungeonMapConfig? config = null)
    {
        DungeonMapConfig mapConfig = config ?? new DungeonMapConfig();
        mapConfig.Validate();
        if (layout.Rooms is null || layout.RoomCount == 0)
        {
            throw new InvalidOperationException("地牢地图构建失败：布局里没有房间（DungeonLayout.Rooms 为空）。");
        }

        (int minX, int minZ, int maxX, int maxZ) = RoomBounds(in layout);
        // 画布必须给每个房间的外墙环留足格子：外墙环在建图口径里是「正交紧贴本体一格」
        // （含四个角格，见 InRoomZocOf），所以最小留白是 1 而不是 0。margin 取 MapMarginCells 时
        // 正好等于 1；但调用方传 0（探测/干跑）时画布就会被裁到房间本体边上，
        // 角上的墙格落到画布外，地图检查才能发现「房间走不到」。几何上 1 是硬下限，不是可配项。
        int margin = mapConfig.Margin < WallRingCells ? WallRingCells : mapConfig.Margin;
        // 隐藏房必须四面有墙兜住（否则它夹在别的房间中间会被直接走进去）。见 RequireIsolatedHiddenRooms。
        int width = maxX - minX + (margin * 2); // arch-ok: 画布 = 包围盒 + 两侧留白（几何换算）
        int height = maxZ - minZ + (margin * 2); // arch-ok: 画布 = 包围盒 + 上下留白（几何换算）

        int[] roomSalt = new int[width * height];
        int[] doorSlot = new int[width * height];
        DungeonCellKind[] kind = new DungeonCellKind[width * height];
        for (int i = 0; i < kind.Length; i++)
        {
            kind[i] = DungeonCellKind.Wall;
            roomSalt[i] = -1;
            doorSlot[i] = -1;
        }

        // 1) 房间地面 —— 按房间**真实占据的格**铺（SDF 并集的栅格化结果），不是包围盒矩形：
        //    矩形填充会把 L 形房间凹角里的空格也铺成地板，那两个房间就等于连在一起了，
        //    「墙包住房间」与「只能从门进出」同时失效。
        for (int r = 0; r < layout.RoomCount; r++)
        {
            RoomPlan room = layout.Rooms[r];
            if (room.Cells is { Length: > 0 })
            {
                for (int c = 0; c < room.Cells.Length; c++)
                {
                    GridOffset cell = room.Cells[c];
                    int ci = Index(cell.X - minX + margin, cell.Z - minZ + margin, width);
                    kind[ci] = DungeonCellKind.Floor;
                    roomSalt[ci] = r;
                }
                continue;
            }
            for (int z = room.Cell.Z; z < room.Cell.Z + room.Footprint.Depth; z++)
            {
                for (int x = room.Cell.X; x < room.Cell.X + room.Footprint.Width; x++)
                {
                    int i = Index(x - minX + margin, z - minZ + margin, width);
                    kind[i] = DungeonCellKind.Floor;
                    roomSalt[i] = r;
                }
            }
        }

        // 2) 链路不再整条填成 Corridor：两房之间的墙**保持是墙**，只在门洞开口（见步骤 3 / 3.5 / 4.5）。

        // 3) 门
        for (int d = 0; d < layout.DoorCount; d++)
        {
            RoomDoor door = layout.Doors[d];
            GridOffset cell = DoorCell(in layout, in door);
            int i = Index(cell.X - minX + margin, cell.Z - minZ + margin, width);
            kind[i] = DungeonCellKind.Door;
            doorSlot[i] = d;
            if (door.Kind == DoorKind.Secret)
            {
                roomSalt[i] = door.Room.Slot;
            }
        }

        // 3.5) 秘密通道：隐藏房那一段改成「秘密通道地面」字符（地图上不主动显示，但确实可走）
        MarkSecretPassages(kind, doorSlot, layout, minX - margin, minZ - margin, width);

        // 4) 门洞：每扇门向外凿一个洞，再把同一条链路两侧的两个洞用一格宽的直线连起来。
        //    宏格布局里相邻两房之间恒有「我的墙 / 车道 / 对面的墙」三格，两扇门**各在不同的一面墙上**，
        //    只把门格写成 Door 是走不出去的。铺法全是横平竖直的直线段，不做最短路搜索 ——
        //    搜索是上一版「道路交叉」的成因；直线段只占「车道」这一条公共轴，结构上不可能彼此交叉。
        for (int l = 0; l < layout.LinkCount; l++)
        {
            CarveLinkDoorHoles(kind, in layout, width, minX - margin, minZ - margin, l);
        }

        // 5) 障碍
        if (mapConfig.ObstaclesEnabled && mapConfig.ObstacleDensity > 0f)
        {
            ScatterObstacles(kind, roomSalt, doorSlot, in layout, width, minX - margin, minZ - margin, seed, mapConfig);
        }

        // 5.5) 障碍保底：随机撒点会围出死角、或把某段地板隔成走不到的孤立口袋。
        //      这里做一次**全图**收尾（判据与 DungeonMapCheck 完全一致：从起点房中心出发）：
        //      走不到的格子填回墙，围出死角的障碍撤掉。
        ReconnectAfterObstacles(kind, in layout, width, height, minX - margin, minZ - margin);

        return new DungeonMap
        {
            Width = width,
            Height = height,
            // 回填换算基准：地图画布从 (minX - margin, minZ - margin) 开始，
            // 于是 mapX = layoutX - (minX - margin)。这份数是「地图 → 布局」的唯一真源，
            // 不回填的话 DungeonMap.OriginX/ToMapX 全部返回 0，房间坐标整体错位一格画布。
            Layout = new DungeonLayout
            {
                Generation = layout.Generation,
                Seed = layout.Seed,
                Rooms = layout.Rooms,
                Links = layout.Links,
                Doors = layout.Doors,
                Start = layout.Start,
                Boss = layout.Boss,
                Entrance = layout.Entrance,
                ToMapOriginX = minX - margin,
                ToMapOriginZ = minZ - margin,
            },
            Kind = kind,
            RoomSalt = roomSalt,
            DoorSlot = doorSlot,
            Seed = seed,
            Config = mapConfig,
        };
    }

    /// <summary>
    /// 找出「四面没留够隔离带」的隐藏房（只诊断，不抛异常）。
    /// <para>
    /// 为什么只是诊断：地牢是肉鸽的**主循环**，一个房间摆位细节不该让整局游戏建不出来。
    /// 真正拦截坏摆位的地方是 <see cref="DungeonValidation"/>（规划器会重试）。
    /// 这里把结论交给 <see cref="DungeonMapCheck"/>，由它把「这间隐藏房藏不住」报成一条问题。
    /// </para>
    /// </summary>
    /// <param name="layout">布局。</param>
    /// <returns>贴边/重叠的隐藏房下标（可能为空）。</returns>
    public static int[] TouchyHiddenRooms(in DungeonLayout layout)
    {
        List<int> touched = new List<int>();
        for (int r = 0; r < layout.RoomCount; r++)
        {
            if (layout.Rooms[r].Category != RoomCategory.Hidden)
            {
                continue;
            }
            for (int o = 0; o < layout.RoomCount; o++)
            {
                if (o == r || !TouchesOrOverlaps(in layout.Rooms[r], in layout.Rooms[o]))
                {
                    continue;
                }
                touched.Add(r);
                break;
            }
        }
        return touched.ToArray();
    }

    /// <summary>两房是否重叠，或紧贴（包围盒外扩 1 格后相交，含只在角上相贴）。</summary>
    private static bool TouchesOrOverlaps(in RoomPlan a, in RoomPlan b)
    {
        (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in a);
        (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in b);
        return ax0 - 1 < bx1 && bx0 - 1 < ax1 && az0 - 1 < bz1 && bz0 - 1 < az1;
    }

    // ─────────────────────────────────────────────────────────────
    // 几何辅助（公开：编辑器预览、内容摆放、测试都与地图共用同一套坐标换算）
    // ─────────────────────────────────────────────────────────────

    /// <summary>房间并集包围盒（格，含端点：x ∈ [minX, maxX)）。</summary>
    /// <param name="layout">布局。</param>
    public static (int MinX, int MinZ, int MaxX, int MaxZ) RoomBounds(in DungeonLayout layout)
    {
        int minX = int.MaxValue;
        int minZ = int.MaxValue;
        int maxX = int.MinValue;
        int maxZ = int.MinValue;
        for (int i = 0; i < layout.RoomCount; i++)
        {
            RoomPlan room = layout.Rooms[i];
            minX = Math.Min(minX, room.Cell.X);
            minZ = Math.Min(minZ, room.Cell.Z);
            maxX = Math.Max(maxX, room.Cell.X + room.Footprint.Width);
            maxZ = Math.Max(maxZ, room.Cell.Z + room.Footprint.Depth);
        }
        if (minX == int.MaxValue)
        {
            return (0, 0, 0, 0);
        }
        return (minX, minZ, maxX, maxZ);
    }

    /// <summary>
    /// 门在地图格里落的那一格（**地图格坐标**，不是房间局部坐标）。
    /// <para>
    /// 门在「房间局部坐标」里的位置是「重叠区中点」（见 <see cref="DungeonGridMath.TrySharedDoorPosition"/>），
    /// 可能落在两格交界处；地图格把局部坐标<b>四舍五入</b>成整数格 —— 于是共享同一段墙的两扇门
    /// 会得到同一个地图格。
    /// </para>
    /// </summary>
    /// <param name="layout">布局。</param>
    /// <param name="door">门。</param>
    public static GridOffset DoorCell(in DungeonLayout layout, in RoomDoor door)
    {
        // 门的落格由规划期在**房间真实边界**上算好（用户口径：「在房间边界上取距离目标房间最近的点」），
        // 这里直接采纳，不再按矩形墙角重新推导 —— 重新推导会把椭圆房、L 形房的门拉回包围盒边缘上。
        RoomPlan room = layout[door.Room];
        if (door.HasCell)
        {
            return new GridOffset(Clamp(door.Cell.X, room.Cell.X, room.Cell.X + room.Footprint.Width - 1),
                Clamp(door.Cell.Z, room.Cell.Z, room.Cell.Z + room.Footprint.Depth - 1));
        }
        RoomPlan target = layout[door.Target];
        float localX;
        float localZ;
        if (DungeonGridMath.TrySharedDoorPosition(
            in room, in target, door.Direction, DoorSideOffset(in layout, in door), out (float X, float Z) la, out (float X, float Z) lb))
        {
            localX = la.X;
            localZ = la.Z;
            _ = lb;
        }
        else
        {
            (float x, float z) = DungeonGridMath.DoorLocalPosition(in room, door.Direction);
            localX = x;
            localZ = z;
        }
        int cellX = room.Cell.X + (int)Math.Round(localX, MidpointRounding.AwayFromZero);
        int cellZ = room.Cell.Z + (int)Math.Round(localZ, MidpointRounding.AwayFromZero);
        return new GridOffset(
            Clamp(cellX, room.Cell.X, room.Cell.X + room.Footprint.Width - 1),
            Clamp(cellZ, room.Cell.Z, room.Cell.Z + room.Footprint.Depth - 1));
    }

    /// <summary>
    /// 这扇门在「同房同方向」的门里排第几个，按它沿墙横移几格。
    /// <para>
    /// 同一间房的同一面墙可能挂多扇门（主图链路 + 秘密链路）。若不横移，它们全都取
    /// 「重叠区中点」，落在<b>同一格</b>：地图上两扇门叠成一扇，而且秘密门洞外那一格
    /// 被主图走廊按角门规则挖成了 <see cref="DungeonCellKind.Door"/>，
    /// <see cref="CarveSecretPassage"/> 就找不到「从墙里出发」的起点，隐藏房彻底不通。
    /// </para>
    /// <para>
    /// 让开的方向按序号左右交替（0, +1, -1, +2, -2 …），效果是「中点优先、越往外越远」，
    /// 房间只有 4 格宽时也最多挤 3 扇门，够用且不会越过房间边界（<see cref="DoorCell"/> 会夹紧）。
    /// 秘密门排在最后，于是它永远能拿到一个与主图门不同的落点。
    /// </para>
    /// </summary>
    private static int DoorSideOffset(in DungeonLayout layout, in RoomDoor door)
    {
        int rank = 0;
        for (int d = 0; d < layout.DoorCount; d++)
        {
            RoomDoor other = layout.Doors[d];
            if (d == door.Id.Slot || other.Room.Slot != door.Room.Slot || other.Direction != door.Direction)
            {
                continue;
            }
            // 「排在前面的」＝ 先主图后秘密，同类别按链路槽位。秘密门最后让开，
            // 这样它总能拿到一个与主图门不同的落点（墙角也挤得下）。
            bool otherFirst = door.Kind != DoorKind.Secret
                ? (other.Kind != DoorKind.Secret && other.LinkSlot < door.LinkSlot)
                : (other.Kind != DoorKind.Secret || other.LinkSlot < door.LinkSlot);
            if (otherFirst)
            {
                rank++;
            }
        }
        // 0 → 0，1 → +1，2 → -1，3 → +2，4 → -2 …
        int magnitude = (rank + 1) / 2;
        return rank % 2 == 1 ? magnitude : -magnitude;
    }

    private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

    private static int Index(int x, int z, int width) => (z * width) + x;

    /// <summary>把一条水平/竖直线段上的格写成指定类型（越界自动跳过）。</summary>
    private static void FillLine(
        DungeonCellKind[] kind, int width, int originX, int originZ, in GridOffset a, in GridOffset b, DungeonCellKind fill)
    {
        if (a.Z == b.Z)
        {
            int x0 = Math.Min(a.X, b.X);
            int x1 = Math.Max(a.X, b.X);
            for (int x = x0; x <= x1; x++)
            {
                Write(kind, width, originX, originZ, x, a.Z, fill, onlyIfWall: false);
            }
            return;
        }
        if (a.X == b.X)
        {
            int z0 = Math.Min(a.Z, b.Z);
            int z1 = Math.Max(a.Z, b.Z);
            for (int z = z0; z <= z1; z++)
            {
                Write(kind, width, originX, originZ, a.X, z, fill, onlyIfWall: false);
            }
        }
    }

    private static void Write(
        DungeonCellKind[] kind, int width, int originX, int originZ, int x, int z, DungeonCellKind value, bool onlyIfWall)
    {
        int cx = x - originX;
        int cz = z - originZ;
        if (cx < 0 || cz < 0 || cx >= width || cz >= kind.Length / width)
        {
            return;
        }
        int i = Index(cx, cz, width);
        if (onlyIfWall && kind[i] != DungeonCellKind.Wall)
        {
            return;
        }
        kind[i] = value;
    }



    /// <summary>该格是否是「不属于这两间房、但属于别的房间」的圈占地带（见 <see cref="InRoomZoc"/>）。</summary>
    /// <remarks>
    /// 走廊只许在两端的门洞上开墙。若路径扫过第三间房的墙环，那一格必须保持石墙 —— 否则这间房
    /// 就会在毫无门洞的地方被开一个口子（实测 seed 0：Boss 房 (12,12) 下方墙格被一条过路走廊写成走廊格，
    /// 图上看就是房底破了一个洞）。
    /// </remarks>
    private static bool InOtherRoomZoc(in DungeonLayout layout, in RoomId ownerA, in RoomId ownerB, int x, int z)
    {
        for (int r = 0; r < layout.RoomCount; r++)
        {
            RoomId id = layout.Rooms[r].Id;
            if (id.Equals(ownerA) || id.Equals(ownerB))
            {
                continue;
            }
            if (InRoomZocOf(in layout, layout.Rooms[r], x, z))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>该格是否落在<b>这一间</b>房间的圈占地带里（正上下左右紧贴本体一格）。</summary>
    private static bool InRoomZocOf(in DungeonLayout layout, in RoomId room, int x, int z)
    {
        if (!layout.Contains(room))
        {
            return false;
        }
        return InRoomZocOf(in layout, layout[room], x, z);
    }

    /// <summary>
    /// 该格是否落在<b>这一间</b>房间的圈占地带里（正上下左右紧贴本体一格）。
    /// <para>
    /// <b>判据是「离房间本体 &lt; <see cref="WallRingCells"/> 格」而不是「在包围盒外扩里」</b>：
    /// 房间形状是 SDF 并集（可能是 L 形、十字形），包围盒外扩会把包围盒里那些<b>不属于房间</b>的空格
    /// 也算进圈占地带 —— 墙环于是绕开一整块空白，本来一格就能连上的两个房间被迫绕远。
    /// 用格到最近本体格的切比雪夫距离判定，对任意形状都成立，且对矩形与旧口径逐格等价。
    /// </para>
    /// </summary>
    private static bool InRoomZocOf(in DungeonLayout layout, in RoomPlan room, int x, int z)
    {
        return DistanceToRoom(layout, room, x, z) <= WallRingCells;
    }

    /// <summary>
    /// 该格到房间本体最近格的切比雪夫距离（格）；格本身在房间内时为 0。
    /// <para>
    /// 房间本体 = <c>room.Cells</c>（SDF 栅格化的结果，非矩形）。为空时退回包围盒矩形，
    /// 保证「形状信息缺失」不会让墙环判定整体失效（<see cref="RoomPlan.Cells"/> 是标准字段，
    /// 只有手工构造的假布局才会缺）。
    /// </para>
    /// </summary>
    private static int DistanceToRoom(in DungeonLayout layout, in RoomPlan room, int x, int z)
    {
        if (room.Cells is { Length: > 0 })
        {
            int best = int.MaxValue;
            for (int i = 0; i < room.Cells.Length; i++)
            {
                GridOffset c = room.Cells[i];
                int dx = c.X > x ? c.X - x : x - c.X;
                int dz = c.Z > z ? c.Z - z : z - c.Z;
                int d = dx > dz ? dx : dz;
                if (d < best)
                {
                    best = d;
                    if (best == 0)
                    {
                        return 0;
                    }
                }
            }
            return best;
        }
        int bx = x < room.Cell.X ? room.Cell.X - x : x - (room.Cell.X + room.Footprint.Width - 1);
        int bz = z < room.Cell.Z ? room.Cell.Z - z : z - (room.Cell.Z + room.Footprint.Depth - 1);
        bx = bx < 0 ? 0 : bx;
        bz = bz < 0 ? 0 : bz;
        return bx > bz ? bx : bz;
    }

    /// <summary>外墙环的厚度（格）。房间本体之外必须再留这么多格画布，否则墙会被裁掉。</summary>
    private const int WallRingCells = 1;

    /// <summary>该格是否落在任何房间的本体内（SDF 栅格化结果；无形状信息时退回半开区间包围盒）。</summary>
    private static bool IsInsideAnyRoom(in DungeonLayout layout, int x, int z)
    {
        for (int r = 0; r < layout.RoomCount; r++)
        {
            if (DistanceToRoom(layout, layout.Rooms[r], x, z) == 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 该格是否是某个房间「自己的墙环」——即<b>紧贴房间本体、且不属于任何房间</b>的一格。
    /// <para>
    /// <b>为什么不能简单写成「本体外扩一圈」</b>：外扩矩形把「别人的房间本体」也算进去了。
    /// 两间房只隔 1 格时，那 1 格落在双方外扩矩形的交里；再往外一层就是另一间房的地板，
    /// 它明明在别人的本体里，却被判成「墙环」——于是走廊照铺，实测 <c>LEAK room#0 at (23,7)</c>：
    /// 一条走廊沿着邻居的墙根开了一排洞。墙环的定义必须是「<b>我的</b>外墙」，
    /// 排除掉所有房间本体之后才是真正的墙环。
    /// </para>
    /// </summary>
    private static bool TouchesAnyRoom(in DungeonLayout layout, int x, int z)
    {
        if (IsInsideAnyRoom(in layout, x, z))
        {
            return false;
        }
        for (int r = 0; r < layout.RoomCount; r++)
        {
            // 与墙环判定同口径（<see cref="InRoomZocOf"/>）：按房间真实形状量距离，
            // 不用包围盒外扩 —— 否则 L 形房间凹角里的空白也会被当成墙环。
            if (DistanceToRoom(layout, layout.Rooms[r], x, z) <= WallRingCells)
            {
                return true;
            }
        }
        return false;
    }



    /// <summary>表示「这扇门推不出门洞」的哨兵（不可能与任何地图格重合）。</summary>
    private const int NoHole = int.MinValue;

    /// <summary>
    /// 沿门方向最多走几格就能确定出了房间 = 房间并集包围盒的纵深之和再留一点余量。
    /// <para>
    /// 两间房融合成一个矩形时，门可能开在很长那条边的中间，所以上界必须按<b>整层布局</b>的
    /// 包围盒算，不能只看单间房——只看单间房会在长房间上提前放弃。
    /// </para>
    /// </summary>
    private static int DoorHoleMaxSteps(in DungeonLayout layout)
    {
        int minX = int.MaxValue;
        int maxX = int.MinValue;
        int minZ = int.MaxValue;
        int maxZ = int.MinValue;
        for (int i = 0; i < layout.RoomCount; i++)
        {
            RoomPlan room = layout.Rooms[i];
            if (room.Cell.X < minX)
            {
                minX = room.Cell.X;
            }
            if (room.Cell.X + room.Footprint.Width - 1 > maxX)
            {
                maxX = room.Cell.X + room.Footprint.Width - 1;
            }
            if (room.Cell.Z < minZ)
            {
                minZ = room.Cell.Z;
            }
            if (room.Cell.Z + room.Footprint.Depth - 1 > maxZ)
            {
                maxZ = room.Cell.Z + room.Footprint.Depth - 1;
            }
        }
        if (minX > maxX)
        {
            return 1;
        }
        return (maxX - minX + 1) + (maxZ - minZ + 1);
    }

    /// <summary>
    /// 门洞 = 门格 + 一 <b>格</b>（即「门所在那面墙的<b>外面</b>那一格」）。
    /// <para>
    /// 门格由 <see cref="DoorCell"/> 算出，它把门 <b>Clamp 在房间内部</b>，所以「沿门方向走一步」
    /// 才可能越过房间边界。<b>但只走一步不够</b>：房间互相贴合时（间隙 0 已融合，间隙 1~N 时会重叠半个墙环），
    /// 一步之后常常还站在<b>邻居房间内部</b> —— 那样算出来的「门洞」就等于邻居的地板，
    /// 走廊于是从邻居肚子里起步，两扇门根本没对上（实测 seed 7 的 link 1→2 就是这样）。
    /// </para>
    /// <para>
    /// 正确口径：沿门方向一直走，直到**离开我自己这间房**（详见 <see cref="DoorHoleFor"/>）。
    /// 只有「第一格就落在邻居肚子里」（两房共享边界）时才改按并集口径继续往外走。
    /// </para>
    /// <para>
    /// 按 <paramref name="owner"/> 筛选门记录：同一扇门在布局里有 A 侧、B 侧两条记录，
    /// 两者 <see cref="DoorCell"/> 相同而方向相反，取错那条会把门洞推到房间的另一边。
    /// </para>
    /// </summary>
    private static GridOffset DoorHole(in DungeonLayout layout, in GridOffset doorCell, in RoomId owner)
    {
        for (int d = 0; d < layout.DoorCount; d++)
        {
            RoomDoor door = layout.Doors[d];
            if (door.Room != owner)
            {
                continue;
            }
            GridOffset gate = DoorCell(in layout, in door);
            if (gate.X != doorCell.X || gate.Z != doorCell.Z)
            {
                continue;
            }
            return DoorHoleFor(in layout, in door);
        }
        return new GridOffset(NoHole, NoHole);
    }

    /// <summary>
    /// 一扇门的门洞（纯几何，不看地图）：从门格沿门方向走出去，直到离开 <paramref name="door"/> 所属房间。
    /// <para>
    /// <b>判据的唯一真源是「这一格是否还属于我自己」</b>，不是「所有房间的并集」。
    /// 用并集判会出大错：走廊从别的房间旁边经过时，交叉点落在别人的地板格上，
    /// 门洞就会被一路推到那间房的另一头（实测 seed 0：Boss(8,8) 的门洞被算到 (8,5)，
    /// 而 (8,5) 是 Combat(9,1) 的地板）—— 走廊于是从两个房间的侧墙穿过去。
    /// </para>
    /// <para>
    /// <b>「第一格就是门洞」是硬约定</b>：宏格布局里房间本体之外恒有一格墙，门格本身就在这面墙上，
    /// 向外第一格必然还是墙 —— 那一格就是门洞。这里绝不能问「这一格是不是还属于我」：
    /// L 形房间的凹角处，门格外侧紧挨着的是<b>本房间另一侧的房间本体</b>，属于我自己，
    /// 旧写法于是 continue 一路穿过去，把门洞推到本房另一头 —— 实测 seed 0：Start 房的两扇门洞
    /// 都被推到隔壁房间的墙上，外观就是「门开着但走不过去」+「这面墙开了第二扇门」。
    /// </para>
    /// <para>
    /// 例外（只在 <c>step &gt; 0</c> 才可能遇到）：门开在两个房间的<b>共享边界</b>上时，
    /// 继续走会走进另一个房间本体，这时改按并集口径继续往外走。
    /// </para>
    /// </summary>
    private static GridOffset DoorHoleFor(in DungeonLayout layout, in RoomDoor door)
    {
        RoomPlan owner = layout[door.Room];
        int dx = door.Direction == RoomDirection.East ? 1 : door.Direction == RoomDirection.West ? -1 : 0;
        int dz = door.Direction == RoomDirection.South ? 1 : door.Direction == RoomDirection.North ? -1 : 0;
        int maxSteps = DoorHoleMaxSteps(in layout);
        GridOffset gate = DoorCell(in layout, in door);
        int x = gate.X;
        int z = gate.Z;
        for (int step = 0; step < maxSteps; step++)
        {
            x += dx;
            z += dz;
            if (step == 0)
            {
                return new GridOffset(x, z);
            }
            if (DistanceToRoom(layout, owner, x, z) == 0)
            {
                continue;
            }
            if (!IsInsideAnyRoom(in layout, x, z))
            {
                return new GridOffset(x, z);
            }
            x = SkipOutsideRooms(layout, x, z, dx, dz, maxSteps, out z);
            return new GridOffset(x, z);
        }
        return new GridOffset(NoHole, NoHole);
    }

    /// <summary>沿 (dx,dz) 一直走到离开「所有房间」为止，返回终点。</summary>
    private static int SkipOutsideRooms(
        in DungeonLayout layout, int x, int z, int dx, int dz, int maxSteps, out int outZ)
    {
        for (int i = 0; i < maxSteps; i++)
        {
            if (!IsInsideAnyRoom(in layout, x, z))
            {
                break;
            }
            x += dx;
            z += dz;
        }
        outZ = z;
        return x;
    }

    /// <summary>取某房间在某个朝向上的那扇门；没有则返回 <c>default</c>（<see cref="RoomDoor.Id"/> 无效）。</summary>
    private static RoomDoor GateOf(in DungeonLayout layout, in RoomId room, RoomDirection direction)
    {
        for (int d = 0; d < layout.DoorCount; d++)
        {
            RoomDoor door = layout.Doors[d];
            if (door.Room == room && door.Direction == direction)
            {
                return door;
            }
        }
        return default;
    }

    /// <summary>
    /// 一条链路的门洞铺设：从 A 侧门洞一路铺到 B 侧门洞。
    /// <para>
    /// <b>为什么必须有这一段</b>：宏格里两扇门分在「车道两侧各自的墙上」，
    /// 中间恒有「我的墙 / 车道 / 对面的墙」三格，两扇门<b>各不相同</b>。
    /// 只把门格写成 Door、或只凿共享墙线上的一格，房间看着有门、实际一步也走不出去
    /// （实测 200 张图全红，报「房间从起点走不到」）。
    /// </para>
    /// <para>
    /// 铺法是<b>一格宽的横平竖直直线</b>，两端各接一扇门 —— 不做最短路搜索：搜索是上一版「道路交叉」的成因。
    /// 两门错开一格（L 形房间凹角）时拐一个弯，两段都是直线段，仍然不产生新的交叉。
    /// </para>
    /// </summary>
    /// <summary>
    /// 打通一条链路的两扇门：从两个门洞各自<b>垂直穿出</b>到两房之间的走廊带，再在带内连起来。
    /// <para>
    /// <b>为什么必须是「垂出 + 带内连」而不是「先横后竖」</b>：宏格布局下两房的墙是正对的，
    /// 两个门洞必然落在同一行或同一列，「先横后竖」碰巧能连上。自由尺寸布局下两房只是
    /// <b>正交相邻</b>（一轴重叠、另一轴隔开），门洞的 X/Z 都可能不同，
    /// 而「先横后竖」的折线会先横着穿过房间之间的空地、再竖着切回来 ——
    /// 实测表现为房间在图上连成一片，但起点走不到 Boss（连通性断开）。
    /// </para>
    /// <para>
    /// 正确形状是：门洞 → 垂直离开自己房间（穿过自己的外墙）→ 进入两房之间的带 →
    /// 在带内走到与另一个门洞对齐 → 垂直进入对面房间。因为这条路**整条都在两房之间的那条带里**，
    /// 而带与带互不相交，所以「道路不交叉」仍然成立。
    /// </para>
    /// </summary>
    private static void CarveLinkDoorHoles(
        DungeonCellKind[] kind, in DungeonLayout layout, int width, int originX, int originZ, int linkSlot)
    {
        RoomLink link = layout.Links[linkSlot];
        if (link.IsSecret || !layout.Contains(link.A) || !layout.Contains(link.B))
        {
            return;
        }
        RoomDoor gateA = GateOf(in layout, link.A, link.DirectionAB);
        RoomDoor gateB = GateOf(in layout, link.B, link.DirectionAB.Opposite());
        if (!gateA.Id.IsValid || !gateB.Id.IsValid)
        {
            return;
        }
        GridOffset holeA = DoorHoleFor(in layout, in gateA);
        GridOffset holeB = DoorHoleFor(in layout, in gateB);
        if (holeA.X == NoHole || holeB.X == NoHole)
        {
            return;
        }

        // 朝向决定「离开房间」的方向，以及带内该对齐哪一轴。
        // 两房之间的空隙可能不止一格（自由尺寸布局里 gap 由摆放决定），
        // 所以不能只走一步，必须**把两个门洞之间的那段完整铺出来**。
        bool horizontal = link.DirectionAB is RoomDirection.East or RoomDirection.West;
        if (horizontal)
        {
            // 先沿 A 的门洞行，从 A 的门洞横向铺到 B 的门洞列。
            int x0 = Math.Min(holeA.X, holeB.X);
            int x1 = Math.Max(holeA.X, holeB.X);
            for (int x = x0; x <= x1; x++)
            {
                Write(kind, width, originX, originZ, x, holeA.Z, DungeonCellKind.Corridor, onlyIfWall: true);
            }
            // 再沿 B 的门洞列，把 B 的门洞行也接进来（两门洞行不同时才需要）。
            if (holeA.Z != holeB.Z)
            {
                int z0 = Math.Min(holeA.Z, holeB.Z);
                int z1 = Math.Max(holeA.Z, holeB.Z);
                for (int z = z0; z <= z1; z++)
                {
                    Write(kind, width, originX, originZ, holeB.X, z, DungeonCellKind.Corridor, onlyIfWall: true);
                }
            }
            return;
        }

        // 上下相邻：门在上下墙上。
        int zLo = Math.Min(holeA.Z, holeB.Z);
        int zHi = Math.Max(holeA.Z, holeB.Z);
        for (int z = zLo; z <= zHi; z++)
        {
            Write(kind, width, originX, originZ, holeA.X, z, DungeonCellKind.Corridor, onlyIfWall: true);
        }
        if (holeA.X != holeB.X)
        {
            int x0 = Math.Min(holeA.X, holeB.X);
            int x1 = Math.Max(holeA.X, holeB.X);
            for (int x = x0; x <= x1; x++)
            {
                Write(kind, width, originX, originZ, x, holeB.Z, DungeonCellKind.Corridor, onlyIfWall: true);
            }
        }
    }


    /// <summary>
    /// 挖秘密通道：<b>从宿主房的秘密门洞出发，一路只走墙格，走到隐藏房的秘密门洞为止。</b>
    /// <para>
    /// 这条通道的<b>两端必须各落在自己那扇紫色门上</b>（用户验收口径：「秘密通道的紫色，没有对齐两个黄色的门」）。
    /// 因此挖法不是「找任意两圈墙格之间的最短路」，而是：
    /// <list type="number">
    /// <item>起终点＝两房 <see cref="DoorKind.Secret"/> 门洞的真实墙格（<see cref="SecretDoorWallCell"/>）；</item>
    /// <item>BFS 只在墙格上走（已开的地板/走廊一律不许穿 —— 穿过去就等于从主图进屋，隐藏房不再隐藏）；</item>
    /// <item>两端的门洞格先临时当作可通行 —— 它们此刻在画布上还是墙，不放行就挖不通；</item>
    /// <item>挖完把整条路（含两端）写成 <see cref="DungeonCellKind.SecretPassage"/>。</item>
    /// </list>
    /// </para>
    /// <para>
    /// 旧实现（起点＝宿主外圈任一处墙格、终点＝隐藏房外圈任一处墙格）挖出来的是一条「从一个随机墙角到另一个随机墙角」
    /// 的紫线，两端都和门不对齐 —— 实测 200 张图里 352 处错位。BFS 仍然保留（不改成直线）：
    /// 直线会穿过别的房间，隐藏房靠边时根本不存在直线。
    /// </para>
    /// <para>
    /// 另外这里**不做任何 throw**：规划器没给隐藏房留隔离带时，秘密通道只是挖不通（秘密通道断开），
    /// 由 <see cref="DungeonMapCheck"/> 把问题报出来。地牢是肉鸽的**主循环**，
    /// 一个房间摆位细节不该让整局游戏建不出来。
    /// </para>
    /// </summary>
    private static void MarkSecretPassages(
        DungeonCellKind[] kind, int[] doorSlot, in DungeonLayout layout, int originX, int originZ, int width)
    {
        int height = kind.Length / width;
        for (int l = 0; l < layout.LinkCount; l++)
        {
            RoomLink link = layout.Links[l];
            if (!link.IsSecret || !layout.Contains(link.A) || !layout.Contains(link.B))
            {
                continue;
            }
            RoomPlan from = layout[link.A];
            RoomPlan to = layout[link.B];
            RoomPlan hidden = to.Category == RoomCategory.Hidden ? to : from;
            RoomPlan host = to.Category == RoomCategory.Hidden ? from : to;
            CarveSecretPassage(kind, doorSlot, in layout, width, height, originX, originZ, in host, in hidden);
        }
    }

    /// <summary>
    /// 秘密门洞在<b>画布上对应的那一格墙</b>——即门洞外面再走一格，回到房间本体的边上。
    /// <para>
    /// 口径必须和门洞一致（<see cref="DoorHoleFor"/>）：门洞本身落在「房间本体与外墙之间」，
    /// 挖空它只是把门洞打开，紫色线要从**墙体**开始，才是玩家看到的「墙上开了一条紫缝」。
    /// </para>
    /// </summary>
    /// <returns>布局坐标的墙格；该方向没有墙（贴画布边缘）返回 <see cref="NoHole"/>。</returns>
    private static GridOffset SecretDoorWallCell(in DungeonLayout layout, in RoomDoor door)
    {
        GridOffset gate = DoorCell(in layout, in door);
        int dx = door.Direction switch
        {
            RoomDirection.East => 1,
            RoomDirection.West => -1,
            _ => 0,
        };
        int dz = door.Direction switch
        {
            RoomDirection.South => 1,
            RoomDirection.North => -1,
            _ => 0,
        };
        return new GridOffset(gate.X + dx, gate.Z + dz);
    }

    /// <summary>在墙格上 BFS 出一条「宿主秘密门 → 隐藏房秘密门」的通道，沿途改成 <see cref="DungeonCellKind.SecretPassage"/>。</summary>
    private static void CarveSecretPassage(
        DungeonCellKind[] kind, int[] doorSlot, in DungeonLayout layout, int width, int height, int originX, int originZ,
        in RoomPlan host, in RoomPlan hidden)
    {
        int startCell = -1;
        int goalCell = -1;
        for (int d = 0; d < layout.DoorCount; d++)
        {
            RoomDoor door = layout.Doors[d];
            if (door.Kind != DoorKind.Secret)
            {
                continue;
            }
            // 必须按**矩形**匹配而不是 Slot：规划器干跑时把隐藏房临时塞进数组末尾，Slot 号可能属于另一个数组口径。
            RoomPlan doorRoom = layout[door.Room];
            bool isHost = IsSameRect(in doorRoom, in host);
            bool isHidden = IsSameRect(in doorRoom, in hidden);
            if (!isHost && !isHidden)
            {
                continue;
            }
            GridOffset wall = SecretDoorWallCell(in layout, in door);
            int cx = wall.X - originX;
            int cz = wall.Z - originZ;
            if (cx < 0 || cz < 0 || cx >= width || cz >= height)
            {
                continue;
            }
            int i = Index(cx, cz, width);
            if (kind[i] != DungeonCellKind.Wall)
            {
                // 门洞外这一格已经不是墙（门开在房间自身的其它门上、或两次建图口径不同）：
                // 从这里起步的紫线会压在走廊/地板上，等于把隐藏房接到主图，直接放弃这对门。
                continue;
            }
            if (isHost)
            {
                startCell = i;
            }
            else
            {
                goalCell = i;
            }
        }
        if (startCell < 0 || goalCell < 0 || startCell == goalCell)
        {
            return;
        }
        // 两端现在多半还是墙（门洞尚未开）——BFS 需要从它们出发，所以单独放行。
        bool[] passable = new bool[width * height];
        for (int i = 0; i < passable.Length; i++)
        {
            passable[i] = kind[i] == DungeonCellKind.Wall;
        }
        passable[startCell] = true;
        passable[goalCell] = true;
        // ── 这一格能不能挖 ────────────────────────────────────────────
        //   ① 必须是墙（或本次放行的两个端点）；
        //   ② 不许落在**别的房间的包围盒**里 —— 那是人家隔墙，挖穿就进屋了；
        //   ③ 不许贴着门 —— 门是主图入口，贴门的墙一挖就等于开门。
        // 注意：**不**禁止沿墙根走。一度加过「不许 8 邻接别的房间」的规则，
        // 结果 999 张图里 660 张的隐藏房彻底挖不通（2026-11-05 实测）——
        // 隐藏房本来就挤在房间之间，沿墙根走是唯一的路，禁掉等于把隐藏房废了。
        int[] previous = new int[width * height];
        for (int i = 0; i < previous.Length; i++)
        {
            previous[i] = -1;
        }
        bool[] seen = new bool[width * height];
        Queue<int> queue = new Queue<int>();
        seen[startCell] = true;
        queue.Enqueue(startCell);
        int found = -1;
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            if (current == goalCell)
            {
                found = current;
                break;
            }
            int gx = (current % width) + originX;
            int gz = (current / width) + originZ;
            for (int dir = 0; dir < Directions.Length; dir++)
            {
                int nx = gx + Directions[dir].X;
                int nz = gz + Directions[dir].Z;
                int ncx = nx - originX;
                int ncz = nz - originZ;
                if (ncx < 0 || ncz < 0 || ncx >= width || ncz >= height)
                {
                    continue;
                }
                int ni = Index(ncx, ncz, width);
                if (seen[ni] || !passable[ni])
                {
                    continue;
                }
                bool isGoalCell = ni == goalCell;
                if (ni != startCell && !isGoalCell)
                {
                    if (IsInsideAnyOtherRoom(in layout, in host, in hidden, nx, nz))
                    {
                        continue;
                    }
                    if (TouchesDoor(kind, doorSlot, width, ncx, ncz))
                    {
                        continue;
                    }
                }
                seen[ni] = true;
                previous[ni] = current;
                queue.Enqueue(ni);
            }
        }
        for (int i = found; i >= 0; i = previous[i])
        {
            if (kind[i] == DungeonCellKind.Wall)
            {
                kind[i] = DungeonCellKind.SecretPassage;
            }
        }
    }

    /// <summary>
    /// 某格是否落在「除宿主和隐藏房之外」的任何房间的格子范围内。
    /// <para>
    /// 秘密通道挖墙时必须问一句：这堵墙是不是别人家的？是就别挖。
    /// 同理，隐藏房自己的墙也不许动（它就是要藏）。
    /// </para>
    /// </summary>
    /// <summary>两个房间是不是同一块矩形（忽略 Slot 号）。</summary>
    private static bool IsSameRect(in RoomPlan a, in RoomPlan b)
        => a.Cell.X == b.Cell.X && a.Cell.Z == b.Cell.Z
        && a.Footprint.Width == b.Footprint.Width && a.Footprint.Depth == b.Footprint.Depth;

    private static bool IsInsideAnyOtherRoom(in DungeonLayout layout, in RoomPlan host, in RoomPlan hidden, int x, int z)
    {
        for (int r = 0; r < layout.RoomCount; r++)
        {
            RoomPlan room = layout.Rooms[r];
            if (room.Cell.X == host.Cell.X && room.Cell.Z == host.Cell.Z
                && room.Footprint.Width == host.Footprint.Width && room.Footprint.Depth == host.Footprint.Depth)
            {
                continue;
            }
            if (room.Cell.X == hidden.Cell.X && room.Cell.Z == hidden.Cell.Z
                && room.Footprint.Width == hidden.Footprint.Width && room.Footprint.Depth == hidden.Footprint.Depth)
            {
                continue;
            }
            if (x >= room.Cell.X && x < room.Cell.X + room.Footprint.Width
                && z >= room.Cell.Z && z < room.Cell.Z + room.Footprint.Depth)
            {
                return true;
            }
        }
        return false;
    }

    private static readonly GridOffset[] Directions =
    {
        new GridOffset(1, 0),
        new GridOffset(-1, 0),
        new GridOffset(0, 1),
        new GridOffset(0, -1),
    };


    /// <summary>
    /// 撒障碍：逐房间按「密度 × 房型系数」算目标个数，再在**离墙/离门至少有间距**的格子里随机取。
    /// 不做连通性修补 —— 那是 <see cref="DungeonMapCheck"/> 的职责（先测量，再决定是否修）。
    /// </summary>
    private static void ScatterObstacles(
        DungeonCellKind[] kind, int[] roomSalt, int[] doorSlot, in DungeonLayout layout,
        int width, int originX, int originZ, int seed, DungeonMapConfig config)
    {
        IRandomProvider random = new DeterministicRandom(seed).Fork(ObstacleSalt);
        int height = kind.Length / width;
        for (int r = 0; r < layout.RoomCount; r++)
        {
            RoomPlan room = layout.Rooms[r];
            int clearance = config.ObstacleWallClearance;
            // 可用格：离墙 clearance 格以内不进，相邻格有门也不进（保证门前走道）。
            Span<int> candidates = new int[room.Footprint.Area];
            int available = 0;
            for (int z = room.Cell.Z + clearance; z < room.Cell.Z + room.Footprint.Depth - clearance; z++)
            {
                for (int x = room.Cell.X + clearance; x < room.Cell.X + room.Footprint.Width - clearance; x++)
                {
                    int cx = x - originX;
                    int cz = z - originZ;
                    if (cx < 0 || cz < 0 || cx >= width || cz >= height)
                    {
                        continue;
                    }
                    int i = Index(cx, cz, width);
                    if (kind[i] != DungeonCellKind.Floor || roomSalt[i] != r)
                    {
                        continue;
                    }
                    // 离墙 clearance 格：按房间**真实形状**量，不是包围盒 ——
                    // L 形房间的凹角属于「墙边」而不是「房间中心」。
                    if (DistanceToRoom(layout, room, x, z) <= clearance)
                    {
                        continue;
                    }
                    if (TouchesDoor(kind, doorSlot, width, cx, cz))
                    {
                        continue;
                    }
                    candidates[available++] = i;
                }
            }
            if (available == 0)
            {
                continue;
            }

            float scale = room.Category == RoomCategory.Start ? config.StartRoomObstacleScale
                : room.Category == RoomCategory.Boss ? config.BossRoomObstacleScale
                : 1f;
            int target = (int)Math.Round(available * config.ObstacleDensity * scale, MidpointRounding.AwayFromZero);
            target = Clamp(target, 0, available);
            // Fisher–Yates 部分洗牌：取前 target 个，保证「不重复 + 均匀」。
            for (int i = target; i < available; i++)
            {
                int j = random.NextInt(i, available);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            for (int i = 0; i < target; i++)
            {
                kind[candidates[i]] = DungeonCellKind.Obstacle;
            }
        }
    }

    /// <summary>
    /// 障碍撒点之后做一次**全图**收尾：填死 <see cref="DungeonCellKind.Wall"/> 的孤立口袋，
    /// 再撤掉围出死角的障碍。
    /// <para>
    /// <b>为什么是「填死」而不是「挖通」</b>：口袋是「走不到、也不该被走到」的空间。把它填回墙里，
    /// 玩家/地图检查看到的就是一堵实心墙；挖通它则相当于凭空开洞，是 bug 而不是修复。
    /// </para>
    /// <para>
    /// <b>为什么起点取「全图起点房中心」而不是「每间房自己的门口」</b>（2026-11-13 修正）：
    /// 旧实现逐房间从「该房范围内第一个非墙格」出发做 BFS，那可能是墙缝里的一格 —
    /// 从墙缝出发只能走完那条缝，于是它把**整间房的地板**都判成「走不到」，
    /// 每轮把一块障碍改回地板、直到房间中心半径处的障碍被清空为止。
    /// 表现是障碍随机消失（实测 seed 51：房内障碍被清掉一格后留下一个 1 格死角）。
    /// 判据必须与 <see cref="DungeonMapCheck"/> 完全一致：**一律从起点房中心出发**。
    /// </para>
    /// <para>
    /// 收敛性：每轮要么把一格改回墙（可走集合只会缩小）、要么撤掉一格障碍并且
    /// 「起点可达面积」单调不减；两者都不会无限循环，轮数上限 64 只作防御。
    /// </para>
    /// </summary>
    private static void ReconnectAfterObstacles(
        DungeonCellKind[] kind, in DungeonLayout layout, int width, int height, int originX, int originZ)
    {
        if (!layout.Contains(layout.Start))
        {
            return;
        }
        RoomPlan start = layout[layout.Start];
        int seedX = start.Cell.X + (start.Footprint.Width / 2);
        int seedZ = start.Cell.Z + (start.Footprint.Depth / 2);
        int sx = seedX - originX;
        int sz = seedZ - originZ;
        if (sx < 0 || sz < 0 || sx >= width || sz >= height || kind[Index(sx, sz, width)].IsSolid())
        {
            return;
        }
        (int Dx, int Dz)[] steps = Neighbours;
        int total = width * height;
        bool[] seen = new bool[total];
        Queue<int> queue = new Queue<int>();
        for (int round = 0; round < 64; round++)
        {
            Array.Clear(seen, 0, total);
            queue.Clear();
            seen[Index(sx, sz, width)] = true;
            queue.Enqueue(Index(sx, sz, width));
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                int cx = current % width;
                int cz = current / width;
                for (int d = 0; d < steps.Length; d++)
                {
                    int nx = cx + steps[d].Dx;
                    int nz = cz + steps[d].Dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height)
                    {
                        continue;
                    }
                    int ni = Index(nx, nz, width);
                    if (seen[ni] || kind[ni].IsSolid())
                    {
                        continue;
                    }
                    seen[ni] = true;
                    queue.Enqueue(ni);
                }
            }

            // ① 孤立口袋：走不到的可走格全部改回墙（它本来就不该被走到）。
            int orphan = -1;
            for (int i = 0; i < total; i++)
            {
                if (!seen[i] && !kind[i].IsSolid())
                {
                    kind[i] = DungeonCellKind.Wall;
                    orphan = i;
                }
            }
            if (orphan >= 0)
            {
                continue;
            }

            // ② 死角：可达但度数 <= 1 的非门格。撤掉围住它的一块障碍（优先撤「撤了影响最小」的）。
            //    「度数」口径必须与 DungeonMapCheck.Degree 逐项一致：门格在那边**不算**可走，
            //    否则「门口只有一格、旁边全被围住」这种情况这边觉得度数 2、那边报 1，永远修不收敛。
            int trap = -1;
            for (int i = 0; i < total && trap < 0; i++)
            {
                if (!seen[i] || kind[i] != DungeonCellKind.Floor)
                {
                    continue;
                }
                int degree = 0;
                int cx = i % width;
                int cz = i / width;
                for (int d = 0; d < steps.Length; d++)
                {
                    int nx = cx + steps[d].Dx;
                    int nz = cz + steps[d].Dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height)
                    {
                        continue;
                    }
                    if (kind[Index(nx, nz, width)].IsWalkable())
                    {
                        degree++;
                    }
                }
                if (degree <= 1)
                {
                    trap = i;
                }
            }
            if (trap < 0)
            {
                return; // 收敛：无口袋、无死角
            }
            int best = -1;
            int bestDegree = int.MaxValue;
            int tx = trap % width;
            int tz = trap / width;
            for (int d = 0; d < steps.Length; d++)
            {
                int nx = tx + steps[d].Dx;
                int nz = tz + steps[d].Dz;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height)
                {
                    continue;
                }
                int ni = Index(nx, nz, width);
                if (kind[ni] != DungeonCellKind.Obstacle)
                {
                    continue;
                }
                int degree = 0;
                for (int e = 0; e < steps.Length; e++)
                {
                    int mx = nx + steps[e].Dx;
                    int mz = nz + steps[e].Dz;
                    if (mx < 0 || mz < 0 || mx >= width || mz >= height)
                    {
                        continue;
                    }
                    if (!kind[Index(mx, mz, width)].IsSolid())
                    {
                        degree++;
                    }
                }
                if (degree < bestDegree)
                {
                    bestDegree = degree;
                    best = ni;
                }
            }
            if (best < 0)
            {
                // 死角不是障碍围出来的（被墙围住）：这一格不归本函数管，交给体检报表。
                return;
            }
            kind[best] = DungeonCellKind.Floor;
        }
    }

    /// <summary>该格（或其四邻）是否有门。</summary>
    private static bool TouchesDoor(DungeonCellKind[] kind, int[] doorSlot, int width, int x, int z)
    {
        int height = kind.Length / width;
        for (int n = -1; n < Neighbours.Length; n++)
        {
            int nx = n < 0 ? x : x + Neighbours[n].Dx;
            int nz = n < 0 ? z : z + Neighbours[n].Dz;
            if (nx < 0 || nz < 0 || nx >= width || nz >= height)
            {
                continue;
            }
            int i = Index(nx, nz, width);
            if (kind[i] == DungeonCellKind.Door || doorSlot[i] >= 0)
            {
                return true;
            }
        }
        return false;
    }
}

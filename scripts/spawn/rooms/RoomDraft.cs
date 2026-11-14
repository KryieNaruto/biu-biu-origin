using System;
using System.Collections.Generic;

namespace Game.Spawn.Rooms;

/// <summary>
/// 一个房间在**生成期**的可变草稿：中心、大小、形状基元、已占格。
/// <para>
/// 与 <see cref="RoomPlan"/>（不可变产物）严格分开：本结构只在
/// <see cref="PointRoomDungeonPlanner"/> 内部存活，产出 <see cref="DungeonLayout"/> 之后即丢弃。
/// 用户新流程（2026-11-12 起）的顺序是
/// ① 定中心 → ② 定大小 → ③ 相交即融合 → ④ 分配属性 → ⑤ 分配房内物件 → ⑥ 就近连边，
/// 前两步产生本结构，③ 会把多个本结构合并成一个（形状列表取并）。
/// </para>
/// <para>
/// <b>坐标口径</b>：形状基元的 <c>OffsetX/OffsetZ</c> 是**绝对格坐标**（与 <see cref="DungeonMap"/>
/// 同一坐标系），不是归一化坐标。这样融合时把两个房间的基元列表直接拼接即可，不需要重新归一化
/// ——归一化坐标在「圆形房间 + 方形房间融合成 L 形」这种情形下无法无损表示。
/// 栅格化只需要一个能覆盖全部基元的包围盒（见 <see cref="RecomputeBounds"/>）。
/// </para>
/// </summary>
internal sealed class RoomDraft
{
    /// <summary>本房间的全部形状基元（并集）。融合就是往这里追加。</summary>
    public List<SdfPrimitive> Shapes { get; } = new List<SdfPrimitive>();

    /// <summary>包围盒左上角 X（格）。</summary>
    public int X { get; set; }

    /// <summary>包围盒左上角 Z（格）。</summary>
    public int Z { get; set; }

    /// <summary>包围盒宽（格）。</summary>
    public int Width { get; set; }

    /// <summary>包围盒深（格）。</summary>
    public int Depth { get; set; }

    /// <summary>被并入本房间的原始房间序号（第一个是自己）。用于统计与深度计算。</summary>
    public List<int> Members { get; } = new List<int>();

    /// <summary>本房间实际占用的格（栅格化结果，融合后重算）。</summary>
    public List<GridOffset> Cells { get; } = new List<GridOffset>();

    /// <summary>是否已经被并入别的房间（融合的被动方）。</summary>
    public bool Absorbed { get; set; }

    /// <summary>中心格坐标（浮点，格单位）。</summary>
    public float CenterX { get; set; }

    /// <summary>中心格坐标。</summary>
    public float CenterZ { get; set; }

    /// <summary>包围盒（半开区间）：<c>(x0, z0, x1, z1)</c>，右/下边界开区间。</summary>
    public (int X0, int Z0, int X1, int Z1) Bounds => (X, Z, X + Width, Z + Depth);

    /// <summary>
    /// 追加一个**矩形**房间本体（按 Z 再 X 的格子顺序），并把包围盒/中心一次性算准。
    /// <para>
    /// 走整数格而不是靠 <see cref="Rasterize"/> 的浮点取整：偶数边长 + 半格中心会丢掉一列/一行
    /// （见 <c>RectMacroGrid.AppendCells</c> 的同款注释）。这里是「哪几格属于这间房」的唯一真源。
    /// </para>
    /// </summary>
    /// <param name="x0">左上角 X（格）。</param>
    /// <param name="z0">左上角 Z（格）。</param>
    /// <param name="width">宽（格，≥1）。</param>
    /// <param name="depth">深（格，≥1）。</param>
    /// <param name="member">原始房间序号（写进 <see cref="Members"/>）。</param>
    public void AppendRect(int x0, int z0, int width, int depth, int member = 0)
    {
        if (width < 1 || depth < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), "矩形房间边长必须 ≥ 1 格，实际 " + width + "x" + depth + "。");
        }
        Shapes.Add(SdfPrimitive.Rect(x0 + ((width - 1) * 0.5f) + 0.5f, z0 + ((depth - 1) * 0.5f) + 0.5f, width, depth));
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                Cells.Add(new GridOffset(x0 + x, z0 + z));
            }
        }
        Members.Add(member);
        RecomputeBoundsFromCells();
    }

    /// <summary>
    /// 沿四个正交方向各外扩一圈，并把与 <b>任何房间</b> 本体（含自己）四连通相接的格子纳入。
    /// <para>
    /// <b>为什么需要这道「生长缝合」</b>：房间的形状是若干 SDF 基元的并集，融合后更是多间房拼在一起。
    /// 并集在栅格化时只会占住「离某个基元小于半格」的格子，于是形状交界处、凸角与细腰处会留下
    /// 一圈**互不相接**的空洞：两段地板正交相邻却属于同一间房，那一格既不是地板也不是别人的地板，
    /// 墙也没法画（画布先填墙、再挖地板，这格从头到尾没被挖过，它就是墙 —— 于是房间被自己的墙劈成两半）。
    /// 外圈探测只收「本来就贴着已有本体」的格子，不会向外扩张，只是把洞填平。
    /// </para>
    /// <para>
    /// ★ 必须按 <b>全部房间</b> 的并集判连通、也不能扩到别人旁边：
    /// 若只认自己，两个房间只在对角相接时中间那两格会被任一方「缝」过去；
    /// 若允许缝到别人边上，那两间房在地板上就贴住了 —— 两种都是漏墙。
    /// 所以这里只补「有本房间正交邻居 且 没有别的房间正交邻居」的格子。
    /// </para>
    /// </summary>
    /// <param name="others">其余房间（只用于判「这格是不是别人的地板」，不会被修改）。</param>
    /// <returns>新增的格子数。</returns>
    public int SealHolesAgainst(IReadOnlyList<RoomDraft> others)
    {
        int mineId = SealId;
        if (Cells.Count == 0)
        {
            return 0;
        }
        HashSet<long> mine = new HashSet<long>(Cells.Count * 2);
        for (int i = 0; i < Cells.Count; i++)
        {
            mine.Add(PackKey(Cells[i].X, Cells[i].Z));
        }
        HashSet<long> blocked = new HashSet<long>();
        List<HashSet<long>> blockedSets = new List<HashSet<long>>(others.Count);
        List<int> blockedIds = new List<int>(others.Count);
        for (int i = 0; i < others.Count; i++)
        {
            RoomDraft other = others[i];
            if (ReferenceEquals(other, this) || other.Cells == null || other.Cells.Count == 0)
            {
                continue;
            }
            HashSet<long> set = new HashSet<long>(other.Cells.Count);
            for (int c = 0; c < other.Cells.Count; c++)
            {
                GridOffset cell = other.Cells[c];
                long key = PackKey(cell.X, cell.Z);
                set.Add(key);
                if (!mine.Contains(key))
                {
                    blocked.Add(key);
                }
            }
            blockedSets.Add(set);
            blockedIds.Add(other.SealId);
        }

        int added = 0;
        for (int pass = 0; pass < MaxSealPasses; pass++)
        {
            List<GridOffset> grown = new List<GridOffset>();
            List<long> grownKeys = new List<long>();
            // 本轮已经决定补的格子也要算作「mine」的邻居，否则同一轮里对角相邻的两个格子
            // 会互相看不见（一个先被选中、另一个下一轮才补上），多缝出一圈。
            HashSet<long> planned = new HashSet<long>();
            foreach (long key in mine)
            {
                int cx = (int)(key >> 32);
                int cz = (int)(key & 0xFFFFFFFF);
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + (d == 0 ? -1 : d == 1 ? 1 : 0);
                    int nz = cz + (d == 2 ? -1 : d == 3 ? 1 : 0);
                    long nk = PackKey(nx, nz);
                    if (mine.Contains(nk) || blocked.Contains(nk) || planned.Contains(nk))
                    {
                        continue;
                    }
                    if (TouchesOther(mine, blocked, nx, nz)
                        || !ClaimsSealCell(nx, nz, blockedSets, blockedIds, mineId))
                    {
                        continue;
                    }
                    planned.Add(nk);
                    grown.Add(new GridOffset(nx, nz));
                    grownKeys.Add(nk);
                }
            }
            if (grown.Count == 0)
            {
                break;
            }
            for (int i = 0; i < grown.Count; i++)
            {
                if (mine.Add(grownKeys[i]))
                {
                    Cells.Add(grown[i]);
                    added++;
                }
            }
        }
        if (added > 0)
        {
            RecomputeBoundsFromCells();
            // ★ 缝出来的格子必须再过一遍「去死角」：缝合会把紧贴本体的一格补上，
            // 若那格只有**一个**正交邻居（单格凸起、或被两间房夹出来的窄缝），
            // 它就变成一个「可走但进去出不来」的死角格 —— 地图体检当场判红
            // （实测 40 颗种子因为它 0 张图能生成）。去死角只会删格，不会造出新的悬空格。
            PruneDanglingCells();
        }
        return added;
    }

    /// <summary>本房间在裁决里的身份号（由规划器按原始房号赋值；0 表示未赋值）。</summary>
    public int SealId { get; set; }

    /// <summary>该空格的四个正交邻居里是否有「别的房间的地板」。</summary>
    /// <param name="mine">本房间占格。</param>
    /// <param name="blocked">别的房间占格。</param>
    /// <param name="x">空格 X。</param>
    /// <param name="z">空格 Z。</param>
    /// <returns>是否紧贴别人。</returns>
    private static bool TouchesOther(HashSet<long> mine, HashSet<long> blocked, int x, int z)
    {
        for (int d = 0; d < 4; d++)
        {
            int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0);
            int nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
            long nk = PackKey(nx, nz);
            if (!mine.Contains(nk) && blocked.Contains(nk))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 这一格该不该由**本房间**来缝：若别的房间也会把它当成自己的缝格，就按身份号定唯一归属。
    /// <para>
    /// 没有这道裁决时，两间房会**同时**认领同一格，然后各自被撞格检查判定回滚，
    /// 结果两间房谁也没缝上 —— 实测 123/200 颗种子因为这条「互相抵消」直接生成失败。
    /// </para>
    /// <para>
    /// ★ 归属必须<b>可排序且稳定</b>：用身份号比较而不是哈希比大小 —— 哈希是「谁小谁得」，
    /// 两间房各自算出来的值域不同，会让同一格有时归 A 有时归 B，改一点无关代码图就变。
    /// 这里取「身份号最大者得」，同一次规划里恒为同一间房。
    /// </para>
    /// </summary>
    /// <param name="x">空格 X。</param>
    /// <param name="z">空格 Z。</param>
    /// <param name="blockedSets">其余房间的占格哈希表。</param>
    /// <param name="blockedIds">与 <paramref name="blockedSets"/> 一一对应的身份号。</param>
    /// <param name="mineId">本房间身份号。</param>
    /// <returns>是否归本房间。</returns>
    private bool ClaimsSealCell(
        int x, int z, List<HashSet<long>> blockedSets, List<int> blockedIds, int mineId)
    {
        int winner = mineId;
        for (int i = 0; i < blockedSets.Count; i++)
        {
            if (blockedSets[i].Count > 0 && IsOrthogonalNeighbour(blockedSets[i], x, z))
            {
                if (blockedIds[i] > winner)
                {
                    winner = blockedIds[i];
                }
            }
        }
        return winner == mineId;
    }

    /// <summary>判据里用的固定偏移，保证「本房间盐」与「别的房间下标盐」不同域。</summary>
    private const int BasisSalt = 0x5EED;

    /// <summary>
    /// 该格是否在给定占格里有一个正交邻居。
    /// <para>
    /// ★ 必须查表（把占格装进 <see cref="HashSet{T}"/> 再问），不能双重循环逐格扫：
    /// 缝合一圈要对每个空格问「别的房间贴不贴它」，房间占格有上千格，线性扫是平方复杂度。
    /// 每个房间每轮融合都要缝一次，平方项直接把 200 颗种子的体检从几秒拖到十分钟以上。
    /// </para>
    /// </summary>
    /// <param name="cells">占格集合（已装进哈希表）。</param>
    /// <param name="x">空格 X。</param>
    /// <param name="z">空格 Z。</param>
    /// <returns>是否正交相邻。</returns>
    private static bool IsOrthogonalNeighbour(HashSet<long> cells, int x, int z)
    {
        for (int d = 0; d < 4; d++)
        {
            int nx = x + (d == 0 ? -1 : d == 1 ? 1 : 0);
            int nz = z + (d == 2 ? -1 : d == 3 ? 1 : 0);
            if (cells.Contains(PackKey(nx, nz)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>确定性哈希（同一格 + 同一盐恒得同一值，跨进程稳定；不能用 <c>GetHashCode</c>）。</summary>
    /// <param name="x">格 X。</param>
    /// <param name="z">格 Z。</param>
    /// <param name="salt">盐。</param>
    /// <returns>整数哈希。</returns>
    private static int Tiebreak(int x, int z, int salt)
    {
        uint h = unchecked((uint)salt * 2654435761u);
        h ^= unchecked((uint)x * 2246822519u);
        h = (h << 13) | (h >> 19);
        h ^= unchecked((uint)z * 3266489917u);
        h = (h << 17) | (h >> 15);
        h *= 668265263u;
        return (int)(h & 0x7FFFFFFF);
    }

    /// <summary>缝合最多外扩几圈。超过这个数说明形状本身散了，交给连通性检查去报，不再硬缝。</summary>
    private const int MaxSealPasses = 3;

    /// <summary>整体平移（格）。同时移动基元、裁剪框、占格与包围盒。</summary>
    /// <para>
    /// ★ 位移是**相对**的，而且平移后要<b>重新栅格化</b>，不能只把 <see cref="Cells"/> 逐格挪一格。
    /// 形状基元是按半径长在绝对坐标上的，逐格平移会让「半径内的格子」与「挪过去的格子」错位：
    /// 往回挪等于把两段地板**并**在一起（多出一段从没经过裁剪的旧格子），
    /// 而且裁剪框不跟着走，往回调之后新落点全在框外 → 房间被清空（实测融合回滚后生成失败）。
    /// </para>
    /// <param name="dx">X 位移。</param>
    /// <param name="dz">Z 位移。</param>
    public void Translate(int dx, int dz)
    {
        if (dx == 0 && dz == 0)
        {
            return;
        }
        for (int i = 0; i < Shapes.Count; i++)
        {
            SdfPrimitive p = Shapes[i];
            Shapes[i] = new SdfPrimitive
            {
                Kind = p.Kind,
                CenterX = p.CenterX + dx,
                CenterZ = p.CenterZ + dz,
                HalfX = p.HalfX,
                HalfZ = p.HalfZ,
                RadiusX = p.RadiusX,
                RadiusZ = p.RadiusZ,
                Margin = p.Margin,
            };
        }
        if (HasClip)
        {
            ClipMinX += dx;
            ClipMaxX += dx;
            ClipMinZ += dz;
            ClipMaxZ += dz;
        }
        X += dx;
        Z += dz;
        CenterX += dx;
        CenterZ += dz;
        Rasterize();
    }

    /// <summary>
    /// 把另一间房的**全部内容**并进本房间（融合）：基元、占格、成员。
    /// <para>贴边处两房共有的格子会去重 —— 融合后的房间不能有一格算两次。</para>
    /// </summary>
    /// <param name="other">被并入的房间。</param>
    public void MergeFrom(RoomDraft other)
    {
        if (ReferenceEquals(this, other))
        {
            return;
        }
        Shapes.AddRange(other.Shapes);
        HashSet<long> have = new HashSet<long>(Cells.Count + other.Cells.Count);
        for (int i = 0; i < Cells.Count; i++)
        {
            have.Add(PackKey(Cells[i].X, Cells[i].Z));
        }
        for (int i = 0; i < other.Cells.Count; i++)
        {
            GridOffset c = other.Cells[i];
            if (have.Add(PackKey(c.X, c.Z)))
            {
                Cells.Add(c);
            }
        }
        Members.AddRange(other.Members);
        other.Absorbed = true;
        // ★ 融合体是多块基元的**并集**，不能再按主矩形裁剪 —— 否则并进来的那半间
        // 在包围盒里明明有基元，却被裁掉一半格子（实测融合率 50% 时有 135 处漏墙）。
        // 清掉裁剪后形状由基元自身的大小决定，这正是 SDF 并集的语义。
        HasClip = false;
        RecomputeBoundsFromCells();
    }

    /// <summary>
    /// 按**实际占格**重算包围盒与中心（不按基元）。
    /// <para>
    /// 融合出的 L 形房用基元包围盒会偏 ——真源是格子：包围盒只是粗筛用的矩形。
    /// </para>
    /// </summary>
    public void RecomputeBoundsFromCells()
    {
        if (Cells.Count == 0)
        {
            return;
        }
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int i = 0; i < Cells.Count; i++)
        {
            GridOffset c = Cells[i];
            if (c.X < x0) { x0 = c.X; }
            if (c.Z < z0) { z0 = c.Z; }
            if (c.X + 1 > x1) { x1 = c.X + 1; }
            if (c.Z + 1 > z1) { z1 = c.Z + 1; }
        }
        X = x0;
        Z = z0;
        Width = x1 - x0;
        Depth = z1 - z0;
        CenterX = (x0 + x1) * 0.5f;
        CenterZ = (z0 + z1) * 0.5f;
    }

    /// <summary>重新按当前基元与包围盒栅格化占用格。</summary>
    public void Rasterize()
    {
        Cells.Clear();
        SdfPrimitive[] snapshot = Shapes.ToArray();
        DungeonSdf.Rasterize(snapshot, X, Z, Width, Depth, (x, z) =>
        {
            // 裁剪：副基元的 SDF 是连续的，会一直延伸到包围盒边缘；
            // 不按「主矩形 + 允许伸出量」剪掉，它就会跨过走廊带长进邻居地板。
            if (HasClip && (x < ClipMinX || x > ClipMaxX || z < ClipMinZ || z > ClipMaxZ))
            {
                return;
            }
            Cells.Add(new GridOffset(x, z));
        });
        KeepLargestOrthogonalComponent();
        PruneDanglingCells();
    }

    /// <summary>
    /// 只保留**与主体四连通的最大一块**，把其余碎片扔掉。
    /// <para>
    /// 为什么必须做：SDF 并集在浮点边界上偶尔会把一块副基元栅格化成与主体**只对角相接**，
    /// 对角之间没有可走通道 → 那块格子变成「可走但进去出不来」的死角格，
    /// 地图体检当场判红（实测 200 颗种子里 123 颗因此生成失败）。
    /// 这里在栅格化出口处一次性收口，后续连墙圈/开门/连通性拿到的
    /// <see cref="Cells"/> 永远是**单一四连通分量**，不会再有孤岛。
    /// </para>
    /// </summary>
    public void KeepLargestOrthogonalComponent()
    {
        if (Cells.Count < 2)
        {
            return;
        }
        var index = new Dictionary<long, int>(Cells.Count);
        for (int i = 0; i < Cells.Count; i++)
        {
            index[PackKey(Cells[i].X, Cells[i].Z)] = i;
        }
        int[] group = new int[Cells.Count];
        for (int i = 0; i < group.Length; i++)
        {
            group[i] = -1;
        }
        var queue = new Queue<int>();
        int best = -1;
        int bestSize = 0;
        int current = 0;
        for (int start = 0; start < Cells.Count; start++)
        {
            if (group[start] >= 0)
            {
                continue;
            }
            int size = 0;
            group[start] = current;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                size++;
                GridOffset c = Cells[cur];
                AddNeighbour(c.X + 1, c.Z);
                AddNeighbour(c.X - 1, c.Z);
                AddNeighbour(c.X, c.Z + 1);
                AddNeighbour(c.X, c.Z - 1);
            }
            if (size > bestSize)
            {
                bestSize = size;
                best = current;
            }
            current++;
        }

        void AddNeighbour(int x, int z)
        {
            if (!index.TryGetValue(PackKey(x, z), out int ni) || group[ni] >= 0)
            {
                return;
            }
            group[ni] = current;
            queue.Enqueue(ni);
        }

        if (current <= 1 || best < 0)
        {
            return;
        }
        var kept = new List<GridOffset>(bestSize);
        for (int i = 0; i < Cells.Count; i++)
        {
            if (group[i] == best)
            {
                kept.Add(Cells[i]);
            }
        }
        Cells.Clear();
        Cells.AddRange(kept);
        RecomputeBoundsFromCells();
    }

    /// <summary>
    /// 剪掉「度数 ≤ 1」的格——即走进去出不来的死端。
    /// <para>
    /// 为什么不能只靠「保留最大连通分量」：副基元与主体四连通，但会伸出一条<b>单格细颈</b>，
    /// 末端那格可走、四邻里只有一格可走、又不是门 → 地图体检判「死角格」直接红
    /// （实测 200 颗种子 123 颗因此生成失败，退化形态长这样：
    /// <c>####.####</c> / <c>###...###</c>，凸起末端孤零零一格）。
    /// </para>
    /// <para>
    /// 判据与 <c>DungeonMapCheck</c> 同口径：四邻里「也属于本房间」的格数 ≤ 1 就剪。
    /// 反复剪到稳定，剪完再取最大连通分量 —— 两步合起来保证
    /// <see cref="Cells"/> 既连通、又没有死端。
    /// </para>
    /// </summary>
    public void PruneDanglingCells()
    {
        if (Cells.Count < 3)
        {
            return;
        }
        bool changed = true;
        while (changed && Cells.Count > 2)
        {
            changed = false;
            var inside = new HashSet<long>(Cells.Count);
            for (int i = 0; i < Cells.Count; i++)
            {
                inside.Add(PackKey(Cells[i].X, Cells[i].Z));
            }
            var keep = new List<GridOffset>(Cells.Count);
            for (int i = 0; i < Cells.Count; i++)
            {
                GridOffset c = Cells[i];
                int deg = 0;
                if (inside.Contains(PackKey(c.X + 1, c.Z))) { deg++; }
                if (inside.Contains(PackKey(c.X - 1, c.Z))) { deg++; }
                if (inside.Contains(PackKey(c.X, c.Z + 1))) { deg++; }
                if (inside.Contains(PackKey(c.X, c.Z - 1))) { deg++; }
                if (deg <= 1)
                {
                    changed = true;
                    continue;
                }
                keep.Add(c);
            }
            if (keep.Count >= 2)
            {
                Cells.Clear();
                Cells.AddRange(keep);
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>把两格坐标打包成一个 <c>long</c> 键（避免每格都建元组）。</summary>
    public static long PackKey(int x, int z) => ((long)x << 32) ^ (uint)z;

    /// <summary>
    /// 房间**边界上**距离 <paramref name="targetX"/> / <paramref name="targetZ"/> 最近的那一格（绝对格坐标）。
    /// <para>
    /// 用户裁定（2026-11-12）：「以 SDF 边界实际位置为准：在房间边界上取距离目标房间最近的点」。
    /// 「边界上的格」＝ 本房间占据、且四邻里有一格不属于本房间的格 —— 对任意 SDF 形状都成立，
    /// 不需要知道形状是矩形、椭圆还是 L 形。
    /// </para>
    /// <para>
    /// 找到后沿「背离房间内部」的方向做一次消歧：边界有一个格厚（圆弧、斜边上会有若干格并列），
    /// 取**贴着外侧**那一格，门洞就在它的正外侧，走廊不必先把门后的地面走一遍才能出去。
    /// </para>
    /// <param name="targetX">目标房间的中心 X（格）。</param>
    /// <param name="targetZ">目标房间的中心 Z（格）。</param>
    /// <returns>边界格（绝对格坐标）；房间没有格时返回 <c>(-1, -1)</c>。</returns>
    public GridOffset NearestBoundaryCell(float targetX, float targetZ)
    {
        if (Cells.Count == 0)
        {
            return new GridOffset(-1, -1);
        }
        HashSet<long> inside = new HashSet<long>(Cells.Count);
        for (int i = 0; i < Cells.Count; i++)
        {
            inside.Add(PackKey(Cells[i].X, Cells[i].Z));
        }
        long bestKey = 0;
        float bestDist = float.MaxValue;
        GridOffset best = default;
        bool found = false;
        for (int i = 0; i < Cells.Count; i++)
        {
            GridOffset c = Cells[i];
            bool isBoundary = !inside.Contains(PackKey(c.X + 1, c.Z))
                || !inside.Contains(PackKey(c.X - 1, c.Z))
                || !inside.Contains(PackKey(c.X, c.Z + 1))
                || !inside.Contains(PackKey(c.X, c.Z - 1));
            if (!isBoundary)
            {
                continue;
            }
            float dx = (c.X + 0.5f) - targetX;
            float dz = (c.Z + 0.5f) - targetZ;
            float d = (dx * dx) + (dz * dz);
            if (d < bestDist || (d == bestDist && PackKey(c.X, c.Z) < bestKey))
            {
                bestDist = d;
                bestKey = PackKey(c.X, c.Z);
                best = c;
                found = true;
            }
        }
        if (!found)
        {
            return new GridOffset(Cells[0].X, Cells[0].Z);
        }
        return best;
    }

    /// <summary>用当前基元重算包围盒（整数格，向外取整）。</summary>
    public void RecomputeBounds()
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        for (int i = 0; i < Shapes.Count; i++)
        {
            SdfPrimitive p = Shapes[i];
            float ex;
            float ez;
            if (p.Kind == SdfKind.Box)
            {
                ex = p.HalfX;
                ez = p.HalfZ;
            }
            else if (p.Kind == SdfKind.Ellipse)
            {
                ex = p.RadiusX;
                ez = p.RadiusZ;
            }
            else
            {
                throw new InvalidOperationException(
                    "RoomDraft 未实现形状 " + p.Kind + " 的包围盒（规则5 §3.4-D）。");
            }
            ex += p.Margin;
            ez += p.Margin;
            float lo = p.CenterX - ex;
            float hi = p.CenterX + ex;
            float loZ = p.CenterZ - ez;
            float hiZ = p.CenterZ + ez;
            if (lo < minX)
            {
                minX = lo;
            }
            if (hi > maxX)
            {
                maxX = hi;
            }
            if (loZ < minZ)
            {
                minZ = loZ;
            }
            if (hiZ > maxZ)
            {
                maxZ = hiZ;
            }
        }
        if (Shapes.Count == 0)
        {
            return;
        }
        CenterX = (minX + maxX) * 0.5f;
        CenterZ = (minZ + maxZ) * 0.5f;
        X = (int)MathF.Floor(minX);
        Z = (int)MathF.Floor(minZ);
        Width = Math.Max(1, (int)MathF.Ceiling(maxX) - X);
        Depth = Math.Max(1, (int)MathF.Ceiling(maxZ) - Z);
    }

    /// <summary>
    /// 往房间上**长出一个副基元**，让形状从纯矩形变成任意 SDF 并集（L 形 / T 形 / 十字 / 带圆角）。
    /// <para>
    /// 用户 2026-11-14：「房间不应该是纯正方形，可以是任意形状的 SDF 函数」。
    /// 「任意形状」由 <see cref="DungeonSdf.SignedDistance"/> 取最小值（并集）天然支持，
    /// 所以这里只负责**往并集里加一块**，不需要定义「房间类型」这种平行概念。
    /// </para>
    /// <para>
    /// <b>副基元必须与主矩形重叠</b>：并集只有在重叠处才连成一片，否则会长出一块
    /// 和房间不连通的小岛 —— 那间房就会同时是两间，连通性检查会红、门也可能开在孤岛上。
    /// 因此中心沿某一轴偏离的距离严格小于「主矩形半边长」。
    /// </para>
    /// </summary>
    /// <param name="kind">副基元种类（矩形或椭圆）。</param>
    /// <param name="axis">生长方向轴：0 = X，1 = Z。</param>
    /// <param name="sign">方向：+1 / −1。</param>
    /// <param name="extent">沿生长方向的半径（格）。</param>
    /// <param name="crossExtent">垂直于生长方向的半径（格）。</param>
    /// <param name="overlapCells">与主矩形重叠的深度（格，≥1 才连通）。</param>
    public void GrowLobe(SdfKind kind, int axis, int sign, float extent, float crossExtent, float overlapCells)
    {
        if (Shapes.Count == 0)
        {
            return;
        }
        SdfPrimitive core = Shapes[0];
        float halfAlong = axis == 0 ? core.HalfX : core.HalfZ;
        // 中心落在「主矩形边界再往里 overlapCells」的位置，保证两份并集真的叠上。
        float offset = halfAlong - overlapCells;
        if (offset < 0f)
        {
            offset = 0f;
        }
        float cx = core.CenterX;
        float cz = core.CenterZ;
        if (axis == 0)
        {
            cx += sign * offset;
        }
        else
        {
            cz += sign * offset;
        }

        SdfPrimitive lobe;
        if (kind == SdfKind.Ellipse)
        {
            lobe = SdfPrimitive.Ellipse(cx, cz, axis == 0 ? extent : crossExtent, axis == 0 ? crossExtent : extent);
        }
        else
        {
            float w = (axis == 0 ? extent : crossExtent) * 2f;
            float d = (axis == 0 ? crossExtent : extent) * 2f;
            lobe = SdfPrimitive.Rect(cx, cz, w, d);
        }
        Shapes.Add(lobe);
    }

    /// <summary>
    /// 记录「副基元允许占据的格范围」= 主矩形格子 + 允许伸出的格数。
    /// <para>
    /// 栅格化只用这个范围裁剪，<b>不裁剪 SDF 本身</b>（形状仍然连续），
    /// 这样副基元绝不会越过走廊带伸进邻居的地板 —— 那是「两间房地板直接贴住、中间没有墙」，
    /// 墙圈检查当场判红（实测 123/200 种子、占地圈不是墙 246 间）。
    /// </para>
    /// </summary>
    /// <param name="minX">允许的最小 X（格，含）。</param>
    /// <param name="minZ">允许的最小 Z（格，含）。</param>
    /// <param name="maxX">允许的最大 X（格，含）。</param>
    /// <param name="maxZ">允许的最大 Z（格，含）。</param>
    public void SetClipBounds(int minX, int minZ, int maxX, int maxZ)
    {
        ClipMinX = minX;
        ClipMinZ = minZ;
        ClipMaxX = maxX;
        ClipMaxZ = maxZ;
        HasClip = true;
    }

    /// <summary>是否设置了裁剪范围。</summary>
    public bool HasClip { get; private set; }

    /// <summary>裁剪范围最小 X。</summary>
    public int ClipMinX { get; private set; }

    /// <summary>裁剪范围最小 Z。</summary>
    public int ClipMinZ { get; private set; }

    /// <summary>裁剪范围最大 X（含）。</summary>
    public int ClipMaxX { get; private set; }

    /// <summary>裁剪范围最大 Z（含）。</summary>
    public int ClipMaxZ { get; private set; }
}

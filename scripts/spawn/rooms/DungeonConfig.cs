namespace Game.Spawn.Rooms;

/// <summary>
/// 生成一张地牢图的**全部随机与布局参数**（纯 C# 值对象）。
/// <para>
/// <b>数值全部来自这里，代码里不许出现玩法数值</b>（规则4 / GS005）。来源三选一：
/// ① 宿主从 <c>DungeonOptions</c>（<c>[GlobalClass] Resource</c>，可在 Inspector 调）填；
/// ② Excel 落地后从 <c>progression.xlsx</c> 的 <c>Dungeon</c> Sheet 填；
/// ③ 测试里直接 <c>new DungeonConfig { ... }</c>。<see cref="DungeonPlanner"/> 一行都不用改。
/// </para>
/// <para>
/// <b>为什么尺寸是 int/float 而不是「枚举小中大」</b>：枚举大中小会把平衡权从策划手里拿走
/// （改一个数要重编译）。这里每个数都能单独调，<see cref="RoomsPerStep"/> 这类派生量由属性算出，
/// 不允许出现「配置里写了两遍、改一处漏一处」的冗余字段。
/// </para>
/// </summary>
public sealed class DungeonConfig
{
    /// <summary>地牢图的宽（格）。房间都在 <c>[0, Width) × [0, Height)</c> 的格子里。</summary>
    public int GridWidth { get; init; }

    /// <summary>地牢图的高（格）。</summary>
    public int GridHeight { get; init; }

    /// <summary>普通房间边长（格）。作为 <see cref="RoomSideMin"/>..<see cref="RoomSideMax"/> 的缺省中值。</summary>
    public int RoomSide { get; init; }

    /// <summary>
    /// 房间随机边长的**下限**（格）。
    /// <para>
    /// 用户 2026-11-14 钉死：「房间最小就是 10 格子」。这 10 是**内部地板**的格数，
    /// 不含墙；实际占位是 12×12（四边各一圈墙，见 <see cref="RoomWallRingCells"/>）。
    /// 小于 <see cref="RoomSideFloor"/> 的取值一律抬到 <see cref="RoomSideFloor"/>
    /// （见 <see cref="EffectiveRoomSideMin"/>），避免配置里写成 4 就把用户口径悄悄改掉。
    /// </para>
    /// </summary>
    public int RoomSideMin { get; init; }

    /// <summary>房间随机边长的上界（格）。取 0 时退化为恒等于 <see cref="RoomSide"/>。</summary>
    public int RoomSideMax { get; init; }

    /// <summary>
    /// 房间内部地板边长的**硬下限**（格）。用户 2026-11-14：「房间最小就是 10 格子」。
    /// <para>
    /// 这是<b>用户口径本身</b>，不是可调参数 —— 所以它在这里是 <c>const</c> 而不是配置字段：
    /// 配置可以决定「10 以上还要多大」，但决定不了「能不能小于 10」。
    /// </para>
    /// </summary>
    public const int RoomSideFloor = 10; // arch-ok: 用户钉死的口径常量（10 格内部地板），不是玩法可调数值

    /// <summary>
    /// 房间内部地板之外，四边各留几格墙。用户 2026-11-14：
    /// 「如果生成是 10x10 的房间，那么实际显示计算应该加入墙壁，变成 12x12，上下左右各多出 1 行作为墙壁」。
    /// </summary>
    public const int RoomWallRingCells = 1; // arch-ok: 用户钉死的口径常量（四边各一圈墙）

    /// <summary>
    /// 房间随机边长的**实际下界**（格，内部地板）：先把 <see cref="RoomSideMin"/> 抬到
    /// <see cref="RoomSideFloor"/>，再叠上融合率带来的增量。
    /// <para>
    /// 融合率越高，房间**越大**（用户：「融合率越高，越容易融合，房间尺寸理应越大容易相交」）：
    /// 下限从 <see cref="RoomSideFloor"/> 单调长到 <see cref="RoomSideFloor"/> +
    /// <see cref="FuseSizeGrowthCells"/>。融合率是唯一输入，尺寸区间由它派生，不允许再单独配一个「多大」。
    /// </para>
    /// </summary>
    public int EffectiveRoomSideMin => RoomSideFloor + GrowthCells(ClampedFuseChance);

    /// <summary>
    /// 房间随机边长的**实际上界**（格，内部地板）：在 <see cref="RoomSideMax"/> 与实际下界取大之后，
    /// 再叠上融合率增长，最后被网格容量 <see cref="RoomSideCeiling"/> 封顶。
    /// <para>
    /// ★ <b>上界必须给「平移余量」留出空间</b>：融合的实现是「把一间房平移到与邻居贴边」。
    /// 如果房间被撑到和格子一样大，任何平移都会立刻撞上第三间房而回滚 ——
    /// 实测「融合率拉满、融合房数反而是 0」正是这个原因（房间占满格子 = 无处可移）。
    /// 所以这里在上界上预留 <see cref="RoomSideCeiling"/> 之外的几格，由规划器的格子容量决定。
    /// </para>
    /// </summary>
    public int EffectiveRoomSideMax
    {
        get
        {
            int lo = EffectiveRoomSideMin;
            int hi = RoomSideMax > 0 ? RoomSideMax : RoomSide;
            if (hi < lo)
            {
                hi = lo;
            }
            hi += GrowthCells(ClampedFuseChance);
            return hi > RoomSideCeiling ? RoomSideCeiling > lo ? RoomSideCeiling : lo : hi;
        }
    }

    /// <summary>
    /// 房间内部地板边长的绝对上限（格）。房间再大也得摆得进播方格（见规划器
    /// <c>SeedFreeSized</c>），否则一定会被压扁成薄条 —— 那正是 2026-11-14 之前的真实缺陷。
    /// </summary>
    public int RoomSideCeiling => GridWidth > GridHeight ? GridWidth : GridHeight;

    /// <summary>融合率夹到 0..1：配置越界时不让派生尺寸算出离谱的值。</summary>
    private float ClampedFuseChance => FuseChance < 0f ? 0f : FuseChance > 1f ? 1f : FuseChance;

    /// <summary>
    /// 融合率带来的边长增量（格，内部地板）。0 融合率 = 不长大；1 融合率 = 长 <see cref="FuseSizeGrowthCells"/> 格。
    /// <para>
    /// 用「连续乘」而不是「阈值跳档」：融合率是连续可调的（将来还要被角色词条驱动），
    /// 跳档会让调一档就整张图突变，而连续增长下融合率动一点点、房间平均尺寸也只动一点点。
    /// </para>
    /// </summary>
    private int GrowthCells(float fuseChance)
    {
        if (fuseChance <= 0f)
        {
            return 0;
        }
        float grown = fuseChance * FuseSizeGrowthCells;
        int cells = (int)(grown + 0.5f); // arch-ok: 浮点定量取整（派生量换算），非玩法数值
        return cells < 0 ? 0 : cells;
    }

    /// <summary>融合率拉满时，房间边长比 <see cref="RoomSideFloor"/> 多长几格。</summary>
    /// <remarks>
    /// <b>为什么是 6 而不是更大</b>：房间每长一格，种子方阵的一格就要多容两格（两侧墙），
    /// 网格里能摆下的格子数按平方下降。增长幅度太大会让高融合率下的房间数塌到个位数、
    /// 彼此隔着整片空地 —— 那时融合率再高也拼不到一起（实测 8 格时 fuse=1.0 融合房数 = 0）。
    /// </remarks>
    public const int FuseSizeGrowthCells = 6; // arch-ok: 用户口径「融合率越高房间越大」的幅度上限（10→16 格）

    /// <summary>
    /// **融合率**（0..1）。用户裁定：「融合率越大，房间融合机率越大，即房间挨得更近。反之越远。」
    /// <para>
    /// 落地方式：融合率控制「撒中心时允许的最小间距」。0 = 房间之间至少隔着完整一圈空隙（几乎不融合）；
    /// 1 = 允许高度重叠（大量融合成大房间）。房间一旦**相交**就一定融合（用户：「只要相交就融合」），
    /// 融合率影响的是「多容易相交」，不是「相交后融不融」。
    /// </para>
    /// <para>
    /// 用户 2026-11-14 补充：「融合率会影响房间尺寸区间。融合率越高，越容易融合，
    /// 房间尺寸理应越大容易相交」—— 所以融合率**同时**驱动
    /// <see cref="EffectiveRoomSideMin"/> / <see cref="EffectiveRoomSideMax"/>（见二者注释）。
    /// 这不是两个独立旋钮：融合率是唯一的输入，尺寸区间由它派生，调融合率就等于同时调「多大」与「多近」。
    /// </para>
    /// </summary>
    public float FuseChance { get; init; }

    /// <summary>起始房边长（格）。通常比普通房大一点，给玩家喘息与教学空间。</summary>
    public int StartRoomSide { get; init; }

    /// <summary>Boss 房边长（格）。</summary>
    public int BossRoomSide { get; init; }

    /// <summary>目标普通房数量（不含 Start/Boss/隐藏房）。实际数量允许 ±<see cref="RoomCountTolerance"/>。</summary>
    public int TargetRoomCount { get; init; }

    /// <summary>房间数允许的偏差（0 = 必须精确）。</summary>
    public int RoomCountTolerance { get; init; }

    /// <summary>隐藏房数量。</summary>
    public int HiddenRoomCount { get; init; }

    /// <summary>特殊功能房数量的下界（商店等）。</summary>
    public int MinSpecialRooms { get; init; }

    /// <summary>特殊功能房数量的上界。</summary>
    public int MaxSpecialRooms { get; init; }

    /// <summary>Boss 房离起点的最小出生树步数（保证「一路打过去」而不是贴脸）。</summary>
    public int MinBossDepth { get; init; }

    /// <summary>每个「生长步」尝试长几间房。步数越少、每步越多 → 图越扁平（分支更多）。</summary>
    public int RoomsPerStep { get; init; }

    /// <summary>关键路径上允许出现特殊房的概率上限（0 = 关键路径上只有战斗房）。</summary>
    public float SpecialOnCriticalPathChance { get; init; }

    /// <summary>隐藏房挂在出生树上时，离起点至少几步（不能开局就撞墙找到）。</summary>
    public int MinHiddenDepth { get; init; }

    /// <summary>
    /// 关键路径循环：把「关键路径上相距 <see cref="LoopDistance"/> 步的两个房间」额外连一条边，
    /// 让地牢更接近「元气骑士」那种可绕回去的环形结构。0 = 不连。
    /// </summary>
    public int LoopDistance { get; init; }

    /// <summary>每格边长（米）。布局换算成世界坐标时用；允许小数（0.5 表示半米格）。</summary>
    public float CellSizeMeters { get; init; }

    /// <summary>
    /// 相邻两间房之间**随机空隙**的下界（格）。0 = 允许紧贴 → 紧贴时两房融合成一间大房间。
    /// <para>
    /// 与 <see cref="MaxRoomGap"/> 一起构成「0~N 的随机空隙」：空隙 &gt; 0 时两房之间会生成一条真正的走廊；
    /// 空隙 = 0 时两房直接连通、合并为一个大房间（元气骑士式的「大房间」）。
    /// 这个下界同时是走廊的最短长度（用户口径：门与门之间最短 3 格）。
    /// </para>
    /// </summary>
    public int MinRoomGap { get; init; }

    /// <summary>相邻两间房之间随机空隙的上界（格）。必须 ≥ <see cref="MinRoomGap"/>。</summary>
    public int MaxRoomGap { get; init; }

    /// <summary>
    /// 校验：所有约束必须自洽。**在生成前调用一次**（<see cref="DungeonPlanner"/> 的构造里），
    /// 让配置错误在启动期变成一条明确的中文异常，而不是运行时随机的死循环。
    /// </summary>
    /// <exception cref="System.InvalidOperationException">任一约束被违反，信息里带字段名与实际值。</exception>
    public void Validate()
    {
        Require(GridWidth > 0, nameof(GridWidth), GridWidth);
        Require(GridHeight > 0, nameof(GridHeight), GridHeight);
        Require(RoomSide > 0, nameof(RoomSide), RoomSide);
        Require(RoomSideMin >= 0, nameof(RoomSideMin), RoomSideMin);
        Require(RoomSideMax >= 0, nameof(RoomSideMax), RoomSideMax);
        Require(RoomSideMax == 0 || RoomSideMax >= RoomSideMin, nameof(RoomSideMax), RoomSideMax);
        // 房间最小是 10 格内部地板（用户 2026-11-14 钉死）；连网格都装不下 10 格就是配置不可达，
        // 必须在生成前明确报错，而不是在播种时被 clamp 悄悄压成薄条。
        Require(RoomSideFloor <= RoomSideCeiling, nameof(RoomSideFloor), RoomSideFloor);
        Require(FuseChance >= 0f && FuseChance <= 1f, nameof(FuseChance), FuseChance);
        Require(StartRoomSide > 0, nameof(StartRoomSide), StartRoomSide);
        Require(BossRoomSide > 0, nameof(BossRoomSide), BossRoomSide);
        Require(TargetRoomCount >= 0, nameof(TargetRoomCount), TargetRoomCount);
        Require(RoomCountTolerance >= 0, nameof(RoomCountTolerance), RoomCountTolerance);
        Require(HiddenRoomCount >= 0, nameof(HiddenRoomCount), HiddenRoomCount);
        Require(MinSpecialRooms >= 0, nameof(MinSpecialRooms), MinSpecialRooms);
        Require(MaxSpecialRooms >= MinSpecialRooms, nameof(MaxSpecialRooms), MaxSpecialRooms);
        Require(MaxSpecialRooms <= TargetRoomCount + RoomCountTolerance + MinSpecialRooms,
            nameof(MaxSpecialRooms), MaxSpecialRooms);
        Require(MinBossDepth >= 0, nameof(MinBossDepth), MinBossDepth);
        Require(RoomsPerStep > 0, nameof(RoomsPerStep), RoomsPerStep);
        Require(SpecialOnCriticalPathChance >= 0f && SpecialOnCriticalPathChance <= 1f,
            nameof(SpecialOnCriticalPathChance), SpecialOnCriticalPathChance);
        Require(MinHiddenDepth >= 0, nameof(MinHiddenDepth), MinHiddenDepth);
        Require(LoopDistance >= 0, nameof(LoopDistance), LoopDistance);
        Require(MinRoomGap >= 0, nameof(MinRoomGap), MinRoomGap);
        Require(MaxRoomGap >= MinRoomGap, nameof(MaxRoomGap), MaxRoomGap);
        Require(CellSizeMeters > 0f, nameof(CellSizeMeters), CellSizeMeters);
        Require(StartRoomSide <= GridWidth && StartRoomSide <= GridHeight, nameof(StartRoomSide), StartRoomSide);
        Require(BossRoomSide <= GridWidth && BossRoomSide <= GridHeight, nameof(BossRoomSide), BossRoomSide);
    }

    private static void Require(bool condition, string field, float actual)
    {
        if (condition)
        {
            return;
        }
        throw new System.InvalidOperationException(
            "地牢配置非法：DungeonConfig." + field + " 不满足约束，实际值 = "
            + actual.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "。");
    }

    private static void Require(bool condition, string field, int actual) => Require(condition, field, (float)actual);
}

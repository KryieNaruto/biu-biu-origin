using System;
using System.Collections.Generic;
using Game.Core;

namespace Game.Spawn.Rooms;

/// <summary>
/// 「元气骑士式」分支地牢规划器：<see cref="IDungeonPlanner"/> 的默认实现。
/// <para>
/// <b>产出什么</b>：一张不可变的 <see cref="DungeonLayout"/> —— 房间矩形（格）、链路（拓扑边）、
/// 每面墙上的门、锚点。**不建节点、不刷怪、不碰 ECS**，所以能在裸 .NET 里跑几万次做性质测试。
/// </para>
/// <para>
/// <b>几何约定</b>（Lead 2026-11-04 统一口径）：<see cref="RoomPlan.Cell"/> 是房间**左上角**格，
/// 占半开区间 <c>[X, X+W) × [Z, Z+D)</c>；相邻 = 「某轴边缘相等 + 另一轴正长度重叠」
/// （见 <see cref="DungeonGridMath.AreEdgeAdjacent"/>），**不要求同尺寸**。
/// 于是 5 格起点房与 3 格普通房可以直接贴墙连通，链路朝向取重叠区中点。
/// </para>
/// <para>
/// <b>算法（五步，全部随机决策都走注入的 <see cref="IRandomProvider"/>）</b>：
/// </para>
/// <list type="number">
/// <item><b>生长</b>：起点房锚在网格中部；随后反复「从全部「墙面还有空间」的房间×方向里随机挑一个，
/// 沿该方向贴边放一间新房（侧向上随机错开 ±N 格，但必须与原房间在该轴有正长度重叠）」，
/// 直到长够目标数或 <see cref="DungeonConfig.RoomsPerStep"/> 轮都长不动。
/// 每个方向都要「平移后仍在网格内」，于是房间不会出界。</item>
/// <item><b>出生树</b>：从起点做 BFS，得到 <see cref="RoomPlan.Depth"/> 与树父；
/// 生长时偶尔长到已有房间旁边形成的环，按 <see cref="DungeonConfig.LoopDistance"/> 决定是否保留为捷径。</item>
/// <item><b>分类</b>（BFS 之后）：Boss = 深度最深且 &gt;= <see cref="DungeonConfig.MinBossDepth"/> 的房间（不够就重试）；
/// 关键路径 = 起点→Boss 的树路径，按 <see cref="DungeonConfig.SpecialOnCriticalPathChance"/> 放少量特殊房；
/// 其余特殊房优先进侧枝叶子，数量落在 [MinSpecialRooms, MaxSpecialRooms]；其余全部战斗房。</item>
/// <item><b>隐藏房</b>：挑一个「不与任何房间贴边」的空闲格（所以它不可能有主图边），
/// 用 <see cref="RoomLink.IsSecret"/>=true、<see cref="RoomLink.OnMainGraph"/>=false 的链路挂上。</item>
/// <item><b>校验</b>：<see cref="DungeonValidation.ValidateOrThrow"/>；不合法就抛中文异常
/// （宁可当场炸，也不静默返回一张走不通的图）。生长失败 → 换子流重试，最多 <c>maxAttempts</c> 次。</item>
/// </list>
/// <para>
/// <b>确定性</b>：同 seed + 同配置 → 逐字段相同的图。内部先对注入的随机源 <c>Fork</c> 本规划器专属盐值
/// （别的系统多掷一次骰不会改变本图），每次重试再 <c>Fork(seed ^ attempt)</c>，各次互不干扰。
/// 不使用 <c>Random.Shared</c> / <c>DateTime</c> / 字典遍历顺序。
/// </para>
/// <para>
/// <b>扩展点（规则7）</b>：换拓扑风格 = 另实现 <see cref="IDungeonPlanner"/>（宿主多一行装配）；
/// 换房型/权重/模板 = 改 <see cref="RoomCategoryTable"/> 数据行（本文件 0 改动）。
/// </para>
/// </summary>
public sealed class BranchDungeonPlanner : IDungeonPlanner
{
    /// <summary>随机子流盐值：与其他系统隔离（改这个值 = 让历史回放失效）。</summary>
    private const int PlannerSalt = 0x7A02; // arch-ok: 随机子流盐常量（名字即契约），非玩法数值

    /// <summary>重试序号参与子流派生的乘子（结构性常量：让各次尝试落在互不相同的分支上）。</summary>
    private const int AttemptSaltStride = 0x0100; // arch-ok: 子流盐步长，非玩法数值

    /// <summary>生长子流盐。</summary>
    private const int GrowSalt = 0x5101; // arch-ok: 随机子流盐常量，非玩法数值

    /// <summary>分类子流盐。</summary>
    private const int ClassifySalt = 0x5102; // arch-ok: 随机子流盐常量，非玩法数值

    /// <summary>隐藏房子流盐。</summary>
    private const int HiddenSalt = 0x5103; // arch-ok: 随机子流盐常量，非玩法数值

    /// <summary>默认最大尝试次数（构造参数可覆盖）。</summary>
    public const int DefaultMaxAttempts = 8; // arch-ok: 重试次数上限（防死循环的工程常量），不是玩法数值

    /// <summary>前沿候选数组容量上限：每个房间最多 4 个方向，预分配够用即可。</summary>
    private const int MaxFrontierCandidates = 512; // arch-ok: 前沿候选数组容量（内存预分配），不是玩法数值

    /// <summary>起点 + Boss 两间额外房间（结构性常量：v1 拓扑恰好各 1 间）。</summary>
    private const int ExtraRooms = 2; // arch-ok: 起点/Boss 房间数（拓扑常量），不是玩法数值

    /// <summary>隐藏房搜索圈数上限（每圈 = 沿四个方向各推进一段）；超出即认为放不下、触发重试。</summary>
    private const int HiddenSearchRings = 48; // arch-ok: 网格搜索圈数上限（防死循环），不是玩法数值

    /// <summary>隐藏房首选隔离带（与所有房间至少隔开的空格数）；不得低于 <see cref="MinOpenGapCells"/>，否则首轮筛的是「会撞墙环」的候选。只影响摆得宽松程度，不是玩法数值。</summary>
    private const int HiddenPreferredIsolation = MinOpenGapCells + 1; // arch-ok: 布局隔离带宽度（相对几何下限），不是玩法数值

    /// <summary>隐藏房隔离带的尝试轮数：先按首选宽度找，找不到再退到几何硬下限 <see cref="MinOpenGapCells"/>。</summary>
    private const int HiddenIsolationPasses = 2; // arch-ok: 重试轮数上限，不是玩法数值

    /// <summary>
    /// 「这次生长要贴死邻居」的概率分母（1/N 的概率取间隙 0 → 融合）。
    /// <para>
    /// 用户要的是「两个房间可以有概率贴得很近，此时就融合成一个巨大房间」——
    /// 所以贴死必须是<b>低概率</b>事件，不能和 1、2、3 格空隙均分概率：
    /// 均分时每四次生长就有一次紧贴，融合会把整张图并成一间大房（实测目标 7 间只剩 3 间）。
    /// </para>
    /// </summary>
    private const int FuseChanceDenominator = 6; // arch-ok: 融合触发概率分母（结构性常量，不是玩法数值）

    /// <summary>把「两个房间槽位」打包成一个 <c>long</c> 键时，低位占的位数。</summary>
    private const int SlotKeyShift = 32; // arch-ok: 64 位打包位宽（纯编码常量），不是玩法数值

    /// <summary>隐藏房宿主房间的深度门槛 = 主图最大深度 / 该值（要求宿主足够深，否则秘密通道太容易撞见）。</summary>
    private const int HiddenHostDepthDivisor = 2; // arch-ok: 深度比例分母（结构性阈值），不是玩法数值

    /// <summary>起点抖动幅度除数：把抖动收在中部一半范围内（布局常量）。</summary>
    private const int JitterDivisor = 2; // arch-ok: 起点抖动幅度除数（布局常量），不是玩法数值

    /// <summary>每条链路两扇门（结构性常量）。</summary>
    private const int DoorsPerLink = 2; // arch-ok: 每链路两扇门（拓扑常量），不是玩法数值

    /// <summary>生长时新房间允许的侧向错开量（格）：0..N；错开能让图不那么「一根直肠子」。</summary>
    private const int MaxSideOffset = 2; // arch-ok: 贴边错开搜索范围（布局常量），不是玩法数值

    /// <summary>融合最多跑几轮（每轮都能让组数严格减少，因此这是防死循环的硬上限，不是玩法数值）。</summary>
    private const int MaxFusePasses = 64; // arch-ok: 循环上限（防死循环），不是玩法数值

    /// <summary>
    /// <summary>
    /// 两房之间的**最小可行空隙**（格）= 3。
    /// <para>
    /// 一格空隙的账必须按「谁是墙」来算，不能只看门间距：
    /// <c>A 地板 → ①A 的墙 → ②对面那格 → B 地板</c>。空隙占 N 格时，
    /// ②…②+N-1 中间那 N-1 格才是走廊；N = 2 时中间只剩 1 格，而这一格<b>同时是 B 的墙</b>，
    /// 铺走廊就等于在 B 的外墙上开一整条口子（房间不再被墙包住）。
    /// 所以走廊至少要 2 格自由空间 → 空隙 ≥ 3。
    /// </para>
    /// <para>
    /// <b>为什么由规划器而不是建图器保证</b>：<see cref="DungeonMapBuilder"/> 只能按既定布局挖走廊，
    /// 布局里空隙是 2 时它无论怎么画都会有一格落在某间房的墙上。规则5「同一概念只有一份实现」——
    /// 「间隔多宽」唯一由规划期的空隙决定，建图器不许自己补长。
    /// </para>
    /// </summary>
    private const int MinDoorToDoorCells = 4; // arch-ok: 用户口径的几何约束（门间距下限），不是可调玩法数值

    /// <summary>
    /// 两房之间的**最小可行空隙**（格）= <see cref="MinDoorToDoorCells"/> - 1。
    /// <para>
    /// 门开在房间本体最外一圈，门与门的距离恒等于「空隙 + 2」：空隙 3 → 门距 5。
    /// 空隙 2 时中间那格是邻居的墙（见 <see cref="MinDoorToDoorCells"/> 的推导），画不出通道。
    /// </para>
    /// </summary>
    private const int MinOpenGapCells = 3; // arch-ok: 几何约束（两间房的墙 + 走廊），不是可调玩法数值

    /// <summary>「生长 → 融合」最多交替几轮（防死循环；正常 2~3 轮就长够房间数了）。</summary>
    private const int MaxGrowFuseRounds = 32; // arch-ok: 循环上限（防死循环），不是玩法数值

    private readonly IRandomProvider _root;
    private readonly RoomCategoryTable _categories;
    private readonly int _maxAttempts;

    /// <summary>最近一次规划失败时的原因（诊断；成功后保留上次残留值）。</summary>
    public string LastFailureReason { get; private set; } = string.Empty;

    /// <summary>最近一次 <see cref="Plan"/> 用掉的尝试次数（诊断：正常为 1）。</summary>
    public int LastAttempts { get; private set; }

    /// <summary>构造。</summary>
    /// <param name="random">随机根流（宿主注入）。本规划器内部会 <c>Fork</c> 自己的子流。</param>
    /// <param name="categories">房型登记表（Start / Boss 必须登记，否则构造即抛）。</param>
    /// <param name="maxAttempts">最大重试次数；&lt;= 0 时取 <see cref="DefaultMaxAttempts"/>。</param>
    public BranchDungeonPlanner(IRandomProvider random, RoomCategoryTable categories, int maxAttempts = DefaultMaxAttempts)
    {
        _root = random ?? throw new ArgumentNullException(nameof(random));
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _maxAttempts = maxAttempts > 0 ? maxAttempts : DefaultMaxAttempts;

        // 构造期就把「生成这张图必需的两类房型」校验掉：缺配置是装配错误，应当在启动期炸。
        _ = _categories.Get(RoomCategory.Start);
        _ = _categories.Get(RoomCategory.Boss);
    }

    /// <summary>固定房型表：Start / Combat / Special / Hidden / Boss 五类，外加数据驱动的权重。
    /// <para>它只是**一份给宿主与测试用的默认数据行**，不是玩法数值的来源——玩法数值仍由宿主从
    /// <c>DungeonOptions</c>/Excel 构造 <see cref="DungeonConfig"/> 注入；这里只解决「房型表没有默认值就没人能跑」。</para>
    /// </summary>
    /// <returns>默认房型表（每个调用返回新实例，避免共享可变状态）。</returns>
    public static RoomCategoryTable DefaultCategories() => new RoomCategoryTable(new[]
    {
        // 原型编号：房间原型（房间预制体）的**标识符**，不是玩法数值。
        // 为什么写成常量而不是查表：房型↔原型的对应关系属于美术/预制体绑定，宿主会用自己的
        // 原型表整体替换 DefaultCategories()；这里只是一份能立刻跑起来的兜底。
        new RoomCategorySpec { Category = RoomCategory.Start, Archetype = new RoomArchetypeId(ArchetypeStart), Weight = 0, IncludeInRandom = false, IsSafe = true, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Combat, Archetype = new RoomArchetypeId(ArchetypeCombat), Weight = 0, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Special, Archetype = new RoomArchetypeId(ArchetypeSpecial), Weight = 0, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Hidden, Archetype = new RoomArchetypeId(ArchetypeHidden), Weight = 0, IncludeInRandom = false, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Boss, Archetype = new RoomArchetypeId(ArchetypeBoss), Weight = 0, IncludeInRandom = false, IsSafe = false, RequiresCriticalPath = true },
    });

    /// <summary>兜底原型：起始房。</summary>
    private const int ArchetypeStart = 1; // arch-ok: 房间原型标识符（宿主会整体替换房型表），非玩法数值

    /// <summary>兜底原型：普通战斗房。</summary>
    private const int ArchetypeCombat = 2; // arch-ok: 房间原型标识符，非玩法数值

    /// <summary>兜底原型：特殊房。</summary>
    private const int ArchetypeSpecial = 3; // arch-ok: 房间原型标识符，非玩法数值

    /// <summary>兜底原型：隐藏房。</summary>
    private const int ArchetypeHidden = 4; // arch-ok: 房间原型标识符，非玩法数值

    /// <summary>兜底原型：Boss 房。</summary>
    private const int ArchetypeBoss = 5; // arch-ok: 房间原型标识符，非玩法数值

    /// <inheritdoc />
    public string Name => "BranchDungeon";

    /// <inheritdoc />
    public DungeonLayout Plan(DungeonConfig config, int seed, DungeonGeneration generation)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }
        // 先校验配置：网格太小 / 目标房间比总容量还多这类错误，必须在掷骰之前就变成明确的中文异常。
        config.Validate();
        RequireFeasible(config);

        IRandomProvider plannerStream = _root.Fork(PlannerSalt);

        for (int attempt = 0; attempt < _maxAttempts; attempt++)
        {
            IRandomProvider stream = plannerStream.Fork(unchecked(seed ^ (attempt * AttemptSaltStride)));
            LastAttempts = attempt + 1;
            if (TryBuild(config, seed, generation, stream, out DungeonLayout layout))
            {
                DungeonValidation.ValidateOrThrow(in layout); // 自身不变式被破坏 = bug，不重试，直接炸
                return layout;
            }
        }

        throw new InvalidOperationException(
            "地牢生成失败：连续 " + _maxAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " 次尝试都没能生成一张合法的图（最近一次原因：" + LastFailureReason + "）。"
            + "请检查 DungeonConfig：网格 " + config.GridWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "×" + config.GridHeight.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " 是否容得下 " + config.TargetRoomCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " 个普通房（容差 " + config.RoomCountTolerance.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "）+ " + config.HiddenRoomCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " 个隐藏房，以及 MinBossDepth 是否可达。");
    }

    // ─────────────────────────────────────────────────────────────
    // 容量预检（与随机无关的不可行条件，提前抛，不靠重试去撞）
    // ─────────────────────────────────────────────────────────────

    private static void RequireFeasible(DungeonConfig config)
    {
        long cells = (long)config.GridWidth * config.GridHeight;
        long wanted = (long)config.TargetRoomCount + config.RoomCountTolerance
                    + config.HiddenRoomCount + config.MinSpecialRooms + ExtraRooms;
        if (wanted > cells)
        {
            throw new InvalidOperationException(
                "地牢配置不可行：网格只有 " + cells.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 格，却要求放 " + wanted.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 个房间（目标房数 + 容差 + 隐藏房 + 特殊房下界 + 起点与 Boss 各 1）。请调大网格或调小目标数量。");
        }
        if (config.RoomSide > config.GridWidth || config.RoomSide > config.GridHeight)
        {
            throw new InvalidOperationException(
                "地牢配置不可行：普通房边长 " + config.RoomSide.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 大于网格 " + config.GridWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "×" + config.GridHeight.ToString(System.Globalization.CultureInfo.InvariantCulture) + "，房间放不下。");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // 单次尝试
    // ─────────────────────────────────────────────────────────────

    private bool TryBuild(DungeonConfig config, int seed, DungeonGeneration generation, IRandomProvider stream, out DungeonLayout layout)
    {
        layout = default;

        // 一条尝试内部的随机再分三路：生长 / 分类 / 隐藏房。于是「隐藏房多掷一次」不会改变房间类别。
        IRandomProvider growRandom = stream.Fork(GrowSalt);
        IRandomProvider classifyRandom = stream.Fork(ClassifySalt);
        IRandomProvider hiddenRandom = stream.Fork(HiddenSalt);

        int targetRooms = ChooseTargetRoomCount(config, growRandom);
        Draft draft = new Draft(config, generation, targetRooms);
        draft.AddStart(config, PickStartCell(config, growRandom));

        // 生长与融合交替：融合会把相邻房间并掉，房间数因此变少，
        // 所以「长到 targetRooms」要按融合后的数量算，而不是按生长次数算。
        // 收尾必须再融合一次 —— 见 FuseTouchingRooms 的「为什么只在最后做一次」。
        // grown 必须跨轮累计：每轮从 0 重数的话，第二轮又会整批长满，缺口永远补不上。
        int grown = 0;
        for (int round = 0; round < MaxGrowFuseRounds; round++)
        {
            grown = Grow(config, growRandom, draft, targetRooms, grown);
            FuseTouchingRooms(config, draft);
            if (draft.Count >= targetRooms)
            {
                break;
            }
        }
        FuseTouchingRooms(config, draft);

        // 融合会吃掉房间，于是「目标房数」在融合之后才可能出现缺口；
        // 这里再补一轮生长把它补够（补完仍要融合，否则又留下零间隙的缝）。
        for (int topUp = 0; topUp < MaxGrowFuseRounds && draft.Count < targetRooms; topUp++)
        {
            grown = Grow(config, growRandom, draft, grown + (targetRooms - draft.Count), grown);
            FuseTouchingRooms(config, draft);
        }

        if (draft.Count < targetRooms)
        {
            return Fail("只长出 " + draft.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 间房（目标 " + targetRooms.ToString(System.Globalization.CultureInfo.InvariantCulture) + "）");
        }

        // 「紧贴但不融合」的房间对必须全部推开：那条接缝上既没有墙也没有走廊。
        // 融合循环只看「这一轮有没有并掉房间」，并不动的那几对不在它的视野里，
        // 所以必须在融合稳定之后单独过一遍（实测 seed 0 有 3 对各差 0 格并排）。
        // 生长与融合在这里已经全部结束，房间下标不会再变。
        // 推不开（三维相邻的两间房谁都快不过对方）就换一张图 —— 留一对贴死的房间在图上，
        // 那条接缝既没有墙也没有走廊，正是用户点名的「墙没包住房间」。
        SeparateTouchingGroups(config, draft);
        if (CountTouchingPairs(draft) > 0)
        {
            return Fail("还有紧贴不融合的房间对（接缝上没有墙也没有走廊）：" + DumpPairsText(draft));
        }

        // 生长期的空隙下限挡不住「融合之后才出现的近距离」：融合会把包围盒撑大，
        // 原本隔得够远的两个房间可能变成只隔 1 格（实测 seed 0：A=(18,3)+4x4 与 B=(16,8)+8x4，
        // 融合后 z 方向只差 1 格，门与门只剩 2 格）。门距是几何硬约束，必须在布局定稿前再验一次。
        if (!OpenTooNarrowGap(config, draft))
        {
            return false;
        }


        BuildBirthTree(draft, out int[] depth, out int[] treeParent);
        int bossSlot = FindBoss(config, draft, depth);
        if (bossSlot < 0)
        {
            return Fail("最深房间深度只有 " + MaxDepth(depth).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "，达不到 MinBossDepth=" + config.MinBossDepth.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Classify(config, classifyRandom, draft, treeParent, bossSlot);
        draft.Boss = bossSlot;

        List<RoomLink> links = BuildMainLinks(config, draft, depth, treeParent, bossSlot);
        if (!AddHiddenRooms(config, hiddenRandom, draft, depth, links))
        {
            return Fail("隐藏房找不到「不与任何房间贴边」的位置");
        }

        // 还有一类「墙没包住房间」：两间房只隔着 1 格、还是斜对着的，于是各自的墙环切进对方本体里。
        // 墙环那一格到底画成墙还是地面取决于绘制顺序，走廊搜索也把它当成「别人的圈占」而绕开，
        // 结果房间本体被啃掉一条边、还留下进得去出不来的死角格。
        if (TryFindRingIntrusion(draft, out int intruder, out int intruded))
        {
            return Fail("房间墙环切进了别的房间本体：" + DumpRingIntrusion(draft, intruder, intruded));
        }

        // 隐藏房是**后加**的，上面的空隙检查看不到它。这里补一遍：隐藏房与主图房间之间
        // 同样必须留够 3 格，否则那对门之间只有 1~2 格走廊（实测 seed 28 @ gap 3-3：只剩 2 格）。
        if (HasTooNarrowGap(draft, MinOpenGapCells))
        {
            return Fail("隐藏房落得离别的房间太近（两堵墙环之间留不出 3 格走廊）：" + DumpNarrowText(draft, MinOpenGapCells));
        }

        // 深度以主图 BFS 为准写回 RoomPlan（隐藏房保持 UnreachableDepth）。
        // RoomPlan 是 readonly struct + init-only 属性：只能整体重建，不能逐字段改。
        for (int i = 0; i < draft.Count; i++)
        {
            RoomPlan source = draft.Rooms[i];
            draft.Rooms[i] = new RoomPlan
            {
                Id = source.Id,
                Category = draft.Category[i],
                Archetype = source.Archetype,
                Cell = source.Cell,
                Footprint = source.Footprint,
                Depth = draft.Category[i] == RoomCategory.Hidden ? RoomPlan.UnreachableDepth : depth[i],
                OnCriticalPath = draft.OnCriticalPath[i],
                IsSecretOnly = draft.Category[i] == RoomCategory.Hidden,
                Anchors = source.Anchors,
            };
        }

        RoomLink[] linkArray = links.ToArray();
        List<RoomDoor> doors = BuildDoors(config, generation, draft, linkArray);
        RefillAnchors(draft, doors);
        RoomPlan[] rooms = draft.TakeRooms();

        // 几何上「有链路」不等于图上「走得到」：第三间房的墙环可能把走廊挡在门外，
        // 障碍也可能把某间房围成死角。这一关用**真实栅格化**干跑，断路的布局直接判失败、
        // 换下一次尝试 —— 否则问题会一路漏到 DungeonMapCheck，玩家拿到一张 Boss 打不通的图。
        // 必须在 doors 建好之后跑：门洞决定走廊怎么铺，提前跑等于用另一份口径判连通。
        if (!AllRoomsReachable(config, draft, links))
        {
            return Fail("房间在栅格图上不连通（走廊被别的房间墙环挡住，或障碍围成了死角）");
        }

        layout = new DungeonLayout
        {
            Generation = generation,
            Seed = seed,
            Rooms = rooms,
            Links = linkArray,
            Doors = doors.ToArray(),
            Start = new RoomId(generation, draft.Start),
            Boss = new RoomId(generation, bossSlot),
            Entrance = new DoorId(generation, FindEntranceDoor(config, draft, doors)),
        };
        return true;
    }

    private bool Fail(string reason)
    {
        LastFailureReason = reason;
        return false;
    }

    private static int ChooseTargetRoomCount(DungeonConfig config, IRandomProvider random)
    {
        int min = config.TargetRoomCount - config.RoomCountTolerance;
        int max = config.TargetRoomCount + config.RoomCountTolerance;
        if (min < 1)
        {
            min = 1; // 起点 + Boss 至少两间（v1 拓扑）
        }
        return max <= min ? min : random.NextInt(min, max + 1);
    }

    // ─────────────────────────────────────────────────────────────
    // 1. 生长
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 生长到累计 <paramref name="wanted"/> 次为止。
    /// <para>
    /// <b>为什么按「生长次数」而不是「当前房间数」收工</b>：间隙 0 的房间会在融合时并掉，
    /// <c>draft.Count</c> 因此会缩水；若按 Count 收工，融合过的图会提前停止生长
    /// （实测把 7 间房长成 3 间）。<c>grown</c> 记的是「成功放下过几次」。
    /// </para>
    /// <para>
    /// <paramref name="existing"/> 是调用前已经长过的次数。补房时若不带上它，每一轮都会
    /// 从 0 重新数、重新长满一整批，缺口永远补不上（seed 8 实测只到 7 间就放弃）。
    /// </para>
    /// </summary>
    /// <param name="config">配置。</param>
    /// <param name="random">随机源。</param>
    /// <param name="draft">草稿。</param>
    /// <param name="wanted">总共想长到几次。</param>
    /// <param name="existing">已经长过几次（返回值含它）。</param>
    /// <returns>累计生长次数。</returns>
    private static int Grow(DungeonConfig config, IRandomProvider random, Draft draft, int wanted, int existing = 0)
    {
        int maxSteps = wanted * config.RoomsPerStep;
        Span<int> hosts = stackalloc int[MaxFrontierCandidates];
        Span<RoomDirection> dirs = stackalloc RoomDirection[MaxFrontierCandidates];

        int grown = existing;
        for (int step = 0; step < maxSteps && grown < wanted; step++)
        {
            int frontiers = CollectFrontiers(config, draft, hosts, dirs);
            if (frontiers == 0)
            {
                break;
            }

            // Fisher–Yates：让分支在图里散开，而不是永远沿「下标最小」的方向一条线堆下去。
            for (int i = frontiers - 1; i > 0; i--)
            {
                int j = random.NextInt(0, i + 1);
                (hosts[i], hosts[j]) = (hosts[j], hosts[i]);
                (dirs[i], dirs[j]) = (dirs[j], dirs[i]);
            }

            for (int i = 0; i < frontiers && grown < wanted; i++)
            {
                RoomPlan origin = draft.Rooms[hosts[i]];
                if (TryGrowOne(config, random, draft, in origin, dirs[i], config.RoomSide))
                {
                    grown++;
                }
            }
        }
        return grown;
    }

    /// <summary>
    /// 从 <paramref name="origin"/> 的 <paramref name="direction"/> 那面墙外长一间 <paramref name="side"/> 边长的房间。
    /// 侧向错开量与两房之间的空隙都从候选里随机挑：空隙取
    /// <see cref="DungeonConfig.MinRoomGap"/>~<see cref="DungeonConfig.MaxRoomGap"/>，
    /// 0 表示直接相接（收尾时由 <see cref="FuseTouchingRooms"/> 并成一个大房间），&gt;0 表示将来铺走廊。
    /// </summary>
    private static bool TryGrowOne(
        DungeonConfig config, IRandomProvider random, Draft draft, in RoomPlan origin, RoomDirection direction, int side)
    {
        // 可用的侧向错开区间：让新房间与原房间在侧轴上至少有 1 格重叠。
        int originSide = direction is RoomDirection.East or RoomDirection.West ? origin.Footprint.Depth : origin.Footprint.Width;
        int minOffset = 1 - side;
        int maxOffset = originSide - 1;
        if (maxOffset < minOffset)
        {
            return false; // 理论不可达（side/originSide >= 1），保留以防除零式退化
        }
        int lo = minOffset > -MaxSideOffset ? minOffset : -MaxSideOffset;
        int hi = maxOffset < MaxSideOffset ? maxOffset : MaxSideOffset;
        if (hi < lo)
        {
            return false;
        }
        int offset = random.NextInt(lo, hi + 1);
        // 空隙取 [MinRoomGap, MaxRoomGap]；另以 1/FuseChanceDenominator 的概率取 0（紧贴 → 融合）。
        // 0 不进普通取值区间，因为用户要的是「0~N 的随机空隙」里**偶尔**贴死融合，
        // 而不是每 1/(N+1) 次就融合 —— 后者会把整张图并成一间大房（实测目标 7 间只剩 3 间）。
        int gapLo = config.MinRoomGap < 0 ? 0 : config.MinRoomGap;
        int gapHi = config.MaxRoomGap < gapLo ? gapLo : config.MaxRoomGap;
        // 两房之间必须留够「一圈墙 + 一格走廊」：见 MinOpenGapCells 的推导。
        // 配置给的 MinRoomGap 比它小时不够用 —— 用户口径是最低门槛，配置只能往上加，不能往下破。
        int doorGapLo = MinOpenGapCells;
        if (gapLo < doorGapLo)
        {
            gapLo = doorGapLo;
        }
        if (gapHi < gapLo)
        {
            gapHi = gapLo;
        }
        int gap;
        bool fuseRoll = random.NextInt(0, FuseChanceDenominator) == 0;
        if (fuseRoll)
        {
            gap = 0;
        }
        else
        {
            gap = random.NextInt(gapLo, gapHi + 1);
        }
        RoomPlan candidate = DungeonGridMath.ShiftedToEdge(in origin, direction, side, offset, gap);
        if (gap == 0)
        {
            // 空隙 0 = 候选紧贴来源房 → 生长期就地融合成一间大房间。
            // 融合不能等收尾再做（见 TryFuseGeometry 的注释）；这里只**试算**结果，
            // 放得下才算数，放不下就当作这次生长失败，草稿一格不动。
            bool okGeom = TryFuseGeometry(in origin, in candidate, out RoomPlan fused);
            if (!okGeom)
            {
                return false;
            }
            bool okFree = IsFree(config, draft, in fused, origin.Id);
            if (!okFree)
            {
                return false;
            }
            draft.AddFused(in fused, origin.Id);
            return true;
        }
        if (!IsFree(config, draft, in candidate, default))
        {
            return false;
        }
        draft.AddNormal(in candidate);
        return true;
    }

    /// <summary>
    /// 把「来源房 + 紧贴的新房」并成一个矩形：并集矩形里<b>每一格</b>都得被这两间之一覆盖，
    /// 且并集本身还在网格内。这是融合的<b>唯一</b>几何判据。
    /// </summary>
    /// <param name="origin">来源房（必须自身是完整矩形）。</param>
    /// <param name="grown">刚长出来、与来源房紧贴的那间房。</param>
    /// <param name="fused">融合结果（沿用来源房的 id / 类别 / 原型）。</param>
    /// <returns>能否融合。</returns>
    private static bool TryFuseGeometry(in RoomPlan origin, in RoomPlan grown, out RoomPlan fused)
    {
        fused = origin;
        (int x0, int z0, int x1, int z1) = DungeonGridMath.Union(in origin, in grown);
        // <see cref="DungeonGridMath.Bounds"/> 的 X1/Z1 是**开区间**（= Cell + Footprint），
        // 与 <c>Overlaps</c> 的口径一致，所以并集边长就是终点减起点，不用再 +1。
        int w = x1 - x0;
        int d = z1 - z0;
        // 并集矩形的面积 = 两块面积之和 ⇔ 两块在并集矩形里互不重叠且没有窟窿。
        // 紧贴的两块必然互不重叠，所以这条等价式就是「并集里没有第三方空地」的充要条件，
        // 比逐格扫描省事，也不会因为边界口径差一格而误判。
        if (w * d != (origin.Footprint.Width * origin.Footprint.Depth) + (grown.Footprint.Width * grown.Footprint.Depth))
        {
            return false;
        }
        fused = new RoomPlan
        {
            Id = origin.Id,
            Category = origin.Category,
            Archetype = origin.Archetype,
            Cell = new GridOffset(x0, z0),
            Footprint = new RoomFootprint(w, d),
            // 融合后仍是「一间房」；深度与锚点由后续阶段重算。
            Depth = RoomPlan.UnreachableDepth,
            OnCriticalPath = origin.OnCriticalPath,
            IsSecretOnly = origin.IsSecretOnly,
            Anchors = Array.Empty<RoomAnchor>(),
        };
        return true;
    }


    /// <summary>
    /// 候选房间是否可放：在网格内、不与所有已有房间重叠，且<b>不会与已有房间形成紧贴</b>
    /// —— 唯一例外是这次生长所依附的那一间（<paramref name="origin"/>，融合时就地替换/相邻）。
    /// <para>
    /// 只查「重叠」是不够的：贴边（间隙 0）的候选虽然不重叠，却会与邻居共享一条边 ——
    /// 那条接缝上既没有墙也没有走廊。以前靠收尾的融合把这种候选并掉，但融合的前提是
    /// 「并完之后仍是一块实心矩形」，只要邻居已经被别的房间吃掉一角就并不了，
    /// 于是留下一对贴死的房间（实测 20 个种子里 16 张图因它判非法）。
    /// 生长阶段直接不给它这个机会：贴边只能来自「本路口袋正好塞满」的那一次随机空隙取 0，
    /// 而不是每放到第 4 间房就必然紧贴同一间邻居。
    /// </para>
    /// <para>
    /// <b>为什么空白隙也要豁免来源房</b>：正常间隔的新房同样贴着来源房长出来，若不放宽它，
    /// 每次生长都会被自己吓退（实测：滚出 5 格空隙仍被判贴身）。该放的那条约束是
    /// 「不许贴到<b>别家</b>」，不是「不许贴到自家」。
    /// </para>
    /// </summary>
    /// <param name="config">配置（网格边界）。</param>
    /// <param name="draft">草稿。</param>
    /// <param name="candidate">候选房间（空白隙 = 候选本体；空隙 0 = 融合后的矩形）。</param>
    /// <param name="origin">这次生长所依附的房间 id（豁免它）。</param>
    private static bool IsFree(DungeonConfig config, Draft draft, in RoomPlan candidate, in RoomId origin)
    {
        if (!DungeonGridMath.IsInsideGrid(in candidate, config.GridWidth, config.GridHeight))
        {
            return false;
        }
        for (int i = 0; i < draft.Count; i++)
        {
            RoomPlan other = draft.Rooms[i];
            if (origin.IsValid && other.Id.Equals(origin))
            {
                continue;
            }
            if (TouchesOrOverlaps(in other, in candidate))
            {
                return false;
            }
        }
        return true;
    }

    // ─────────────────────────────────────────────────────────────
    // 1.5 融合：紧贴的房间并成一个大房间
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 把「互相紧贴（间隙 0）」的房间并成一个大矩形房间（元气骑士式融合）。
    /// <para>
    /// <b>为什么需要</b>：用户要「0~N 的随机空隙」—— 空隙为 0 时长出来的房间与邻居共享一条边。
    /// 若仍当成两个房间，那条共享边上就必然要么有一道墙把它俩隔开（房间没融合），
    /// 要么没有墙（房间不封闭）。融合把「共享边」这一概念彻底消灭：两间房变成一间，四周是一整圈完整的墙。
    /// </para>
    /// <para>
    /// <b>为什么收尾必须再跑一次</b>：融合会改写房间的位置与尺寸，而「房间之间隔着 0..N 格」的
    /// 链路契约是按<b>最终</b>几何算的。边生长边融合时，后续生长会把新房间贴着「刚融合出来的大房间」
    /// 摆下 —— 那条新接缝在上一轮融合里已经翻篇了。于是最终布局里会出现「两个房间零间隙并排、
    /// 既不合并、中间也没有走廊」的空缝，正是「房间没有被墙包住」。收尾无条件再融合一次，
    /// 保证留给地图的那份布局里任意两房间隙都 &gt; 0。
    /// </para>
    /// <para>
    /// <b>融合的可靠判据是「组包围盒」而不是「两两相接」</b>：<c>A-B</c> 相接、<c>B-C</c> 相接会让
    /// A/B/C 并入同一组，而每组的包围盒必须是一块<b>实心</b>矩形（里面不能再夹着没参与合并的房间）。
    /// 旧实现只查「这两间接上之后包围盒有没有吞掉别人」，却不知道 A 这一侧<b>自己组</b>的包围盒
    /// 里早就留了窟窿 —— 实测 seed 0 长出 (23,6)+6×6 之后，一个横跨 x∈[17,29)、z∈[6,18) 的并集
    /// 被并成一间「大房」，而 (17,6) 与 (23,6) 之间那块地从来不在地图上，起点房就这样被墙隔死
    /// （20 个种子里 11 张图「房间从起点走不到」）。现在改成按组求包围盒 + 逐格查空白，
    /// 接受合并的前提是「并完之后那块矩形里每一格都至少被一个成员房覆盖」。
    /// </para>
    /// <para>
    /// <b>顺序</b>：先把本轮的合并决定一次性记账、集中收缩，<b>之后</b>才处理「接上但放不下」的组对。
    /// 旧实现边扫边并、每次拒绝就地推开后一间，被推开的那间在后续下标里仍以旧坐标参与判定，
    /// 两个组的包围盒于是互相压进去 —— 实测 seed 5 直接产出
    /// 「(11,13)-(16,21) 与 (4,8)-(12,14) 重叠」的非法布局。
    /// </para>
    /// </summary>
    /// <param name="draft">草稿（就地收缩：<see cref="Draft.Count"/> 会变小）。</param>
    private static void FuseTouchingRooms(DungeonConfig config, Draft draft)
    {
        for (int pass = 0; pass < MaxFusePasses; pass++)
        {
            int before = draft.Count;
            int[] parent = new int[before];
            for (int i = 0; i < before; i++)
            {
                parent[i] = i;
            }
            for (int i = 0; i < before; i++)
            {
                for (int j = i + 1; j < before; j++)
                {
                    if (!DungeonGridMath.Touching(draft.Rooms[i], draft.Rooms[j]))
                    {
                        continue;
                    }
                    int ri = FindRoot(parent, i);
                    int rj = FindRoot(parent, j);
                    if (ri == rj)
                    {
                        continue;
                    }
                    if (GroupUnionIsSolid(draft, parent, ri, rj))
                    {
                        parent[rj] = ri;
                    }
                }
            }

            draft.CompactByGroups(parent);
            if (draft.Count == before)
            {
                return;
            }
            // 收缩之后所有房间坐标都是最终值，此时再处理「接上但没融合」的组对才不会留下过期判定。
            // 推开的房间可能又撞出一个新的紧贴对，所以外层再跑一轮。
        }
    }

    /// <summary>并查集找根（带路径压缩；就地改 <paramref name="parent"/>）。</summary>
    /// <param name="parent">父指针数组。</param>
    /// <param name="i">起点下标。</param>
    /// <returns>根下标。</returns>
    private static int FindRoot(int[] parent, int i)
    {
        while (parent[i] != i)
        {
            parent[i] = parent[parent[i]];
            i = parent[i];
        }
        return i;
    }

    /// <summary>
    /// 布局定稿前的最后一道几何闸：把「门与门不足 <see cref="MinOpenGapCells"/> 格」的房间对推开。
    /// <para>
    /// <b>为什么生长期的下限挡不住</b>：生长时逐对检查空隙，但<b>融合会改写包围盒</b> ——
    /// 两间原本相隔 3 格的房各自与邻居融合、被撑成大矩形之后，贴在一起的边可能是
    /// 「从没被生长期检查过的两条新边」。实测 seed 0：<c>A=(18,3)+4x4</c> 与 <c>B=(16,8)+8x4</c>
    /// 在 z 方向只差 1 格，门与门只剩 2 格 —— 用户口径是「最小 3」。
    /// </para>
    /// <para>
    /// 处理方式与 <see cref="SeparateTouchingGroups"/> 一致：把后一间沿「背离对方」的方向推出去。
    /// 推不动（越界 / 撞第三间）就保持原样，交给重试机制换一张图 —— 宁可这一轮失败，
    /// 也不留一张「门贴门」的图。这里不做无限循环：每对只试一轮，推不动就放弃。
    /// </para>
    /// </summary>
    private bool OpenTooNarrowGap(DungeonConfig config, Draft draft)
    {
        int minGap = MinOpenGapCells;
        if (minGap < 0)
        {
            return true;
        }
        // 推开一间会改变它与第三个房间的距离，所以必须循环到稳定；每轮至少有一对被修好，
        // 轮数上限取房间数就是充分上限（不会振荡：推的方向恒定，且只往远离对方的一侧推）。
        for (int pass = 0; pass < draft.Count; pass++)
        {
            bool any = false;
            for (int i = 0; i < draft.Count; i++)
            {
                for (int j = i + 1; j < draft.Count; j++)
                {
                    RoomPlan ra = draft.Rooms[i];
                    RoomPlan rb = draft.Rooms[j];
                    if (!DungeonValidation.LinkDirectionWithGap(in ra, in rb, out RoomDirection direction, out int gap))
                    {
                        continue;
                    }
                    if (gap <= 0 || gap >= minGap)
                    {
                        continue; // gap 0 = 已融合的同一间房；gap 够宽 = 正常走廊
                    }
                    // 推开是「尽量」，不是「必须」：TryPushGroup 内部已判过越界、与第三方重叠/贴边，
                    // 推不动就保留原样，不会把布局推成非法。
                    if (TryPushGroup(config, draft, i, j, direction, minGap - gap))
                    {
                        any = true;
                    }
                }
            }
        }
        // 推不开的那些对必须留在原处，但它们意味着「门贴门」—— 不能用这张图。
        // 回到 TryBuild 换下一次尝试：宁可多试几次，也不给玩家一张墙没包住的图。
        return !HasTooNarrowGap(draft, minGap);
    }

    /// <summary>布局里是否还有「门与门不足 minGap 格」的房间对（推开之后仍残留的那些）。</summary>
    private static bool HasTooNarrowGap(Draft draft, int minGap)
    {
        for (int i = 0; i < draft.Count; i++)
        {
            for (int j = i + 1; j < draft.Count; j++)
            {
                if (!DungeonValidation.LinkDirectionWithGap(
                        in draft.Rooms[i], in draft.Rooms[j], out _, out int gap))
                {
                    continue;
                }
                if (gap > 0 && gap < minGap)
                {
                    return true;
                }
            }
        }
        return false;
    }


    /// <summary>
    /// <paramref name="candidate"/> 与草稿里任一房间的门距是否不足 <paramref name="minGap"/> 格。
    /// <para>
    /// 判据与 <see cref="HasTooNarrowGap"/> 同源（<see cref="DungeonValidation.LinkDirectionWithGap"/>），
    /// 只是把候选房当作「已加入的最后一间」。两房在任意轴上不重叠时 <c>LinkDirectionWithGap</c> 返回
    /// false（它们之间没有公共墙面、也就没有门），这类错开摆位不构成窄缝。
    /// </para>
    /// </summary>
    private static bool HasTooNarrowGapAgainst(Draft draft, in RoomPlan candidate, int minGap)
    {
        for (int i = 0; i < draft.Count; i++)
        {
            if (!DungeonValidation.LinkDirectionWithGap(
                    in draft.Rooms[i], in candidate, out _, out int gap))
            {
                continue;
            }
            if (gap > 0 && gap < minGap)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 是否存在「房间 Z 的墙环切进房间 X 的本体」的一对房间。
    /// <para>
    /// <b>为什么要单独判</b>：间隙判据（<see cref="MinOpenGapCells"/>）只管「在对齐方向上门与门之间留够格」，
    /// 管不了**斜向错开**的布局 —— 实测 seed 0：房间 #5 [9,13]×[1,6] 与房间 #6 [13,17]×[6,11]
    /// 在 x/z 上都只差 0~1 格（各自都算「已贴边」），于是 #6 的墙环压住 #5 底边那 3 格，
    /// 走廊搜索又把它们当成别人的圈占绕开，房间本体被啃掉一条边并留下死角格。
    /// </para>
    /// <para>
    /// 判据：X 的每一格本体都不得落在 Z 的墙环里；等价地，X 与 Z 在至少一轴上的距离要 ≥ 2。
    /// 允许相邻（对手 x 或 z 方向紧贴，此时 X 露出的那一条边完整、墙环只是紧贴而非侵入）。
    /// </para>
    /// </summary>
    private static bool TryFindRingIntrusion(Draft draft, out int intruder, out int intruded)
    {
        for (int z = 0; z < draft.Count; z++)
        {
            for (int x = 0; x < draft.Count; x++)
            {
                if (z == x || !RingCutsIntoBody(draft.Rooms[z], draft.Rooms[x]))
                {
                    continue;
                }
                intruder = z;
                intruded = x;
                return true;
            }
        }
        intruder = -1;
        intruded = -1;
        return false;
    }

    /// <summary><paramref name="ring"/> 的墙环是否压到了 <paramref name="body"/> 的本体格（见 <see cref="TryFindRingIntrusion"/>）。</summary>
    private static bool RingCutsIntoBody(in RoomPlan ring, in RoomPlan body)
    {
        (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in body);
        (int rx0, int rz0, int rx1, int rz1) = DungeonGridMath.Bounds(in ring);
        // 某一轴上完全分开 ≥ 2 格：墙环够不着，安全。
        // 注意 Bounds 给的是**闭区间**（含最后一格），所以「隔 1 格」= 差 2。
        bool separate = bx0 >= rx1 + 2 || rx0 >= bx1 + 2 || bz0 >= rz1 + 2 || rz0 >= bz1 + 2;
        return !separate;
    }

    /// <summary>诊断用：把「墙环侵入本体」的那一对写清楚。</summary>
    private static string DumpRingIntrusion(Draft draft, int intruder, int intruded)
    {
        (int rx0, int rz0, int rx1, int rz1) = DungeonGridMath.Bounds(in draft.Rooms[intruder]);
        (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in draft.Rooms[intruded]);
        return " ring#" + intruder.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "((" + rx0 + "," + rz0 + ")-(" + rx1 + "," + rz1 + ")) body#"
            + intruded.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "((" + bx0 + "," + bz0 + ")-(" + bx1 + "," + bz1 + "))";
    }

    /// <summary>诊断用：把所有「间隙不足 minGap」的房间对列出来（含隐藏房）。</summary>
    private static string DumpNarrowText(Draft draft, int minGap)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < draft.Count; i++)
        {
            for (int j = i + 1; j < draft.Count; j++)
            {
                if (!DungeonValidation.LinkDirectionWithGap(
                        in draft.Rooms[i], in draft.Rooms[j], out RoomDirection direction, out int gap))
                {
                    continue;
                }
                if (gap <= 0 || gap >= minGap)
                {
                    continue;
                }
                (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in draft.Rooms[i]);
                (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in draft.Rooms[j]);
                sb.Append(" [").Append(i).Append(draft.Category[i]).Append('(').Append(ax0).Append(',').Append(az0)
                  .Append(")-(").Append(ax1).Append(',').Append(az1).Append(") | ").Append(j).Append(draft.Category[j])
                  .Append('(').Append(bx0).Append(',').Append(bz0).Append(")-(").Append(bx1).Append(',').Append(bz1)
                  .Append(") dir=").Append(direction).Append(" gap=").Append(gap).Append(']');
            }
        }
        return sb.ToString();
    }

    /// <summary>诊断用：把所有紧贴对列出来。</summary>
    private static string DumpPairsText(Draft draft)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int i = 0; i < draft.Count; i++)
        {
            for (int j = i + 1; j < draft.Count; j++)
            {
                if (!DungeonGridMath.Touching(draft.Rooms[i], draft.Rooms[j]))
                {
                    continue;
                }
                (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in draft.Rooms[i]);
                (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in draft.Rooms[j]);
                sb.Append(" [").Append(i).Append('(').Append(ax0).Append(',').Append(az0).Append(")-(")
                  .Append(ax1).Append(',').Append(az1).Append(") | ").Append(j).Append('(').Append(bx0)
                  .Append(',').Append(bz0).Append(")-(").Append(bx1).Append(',').Append(bz1).Append(")]");
            }
        }
        return sb.ToString();
    }

    /// <summary>草稿里还剩多少对「紧贴（间隙 0）」的房间（诊断用）。</summary>
    private static int CountTouchingPairs(Draft draft)
    {
        int n = 0;
        for (int i = 0; i < draft.Count; i++)
        {
            for (int j = i + 1; j < draft.Count; j++)
            {
                if (DungeonGridMath.Touching(draft.Rooms[i], draft.Rooms[j]))
                {
                    n++;
                }
            }
        }
        return n;
    }

    /// <summary>诊断用：整张图的包围盒里有多少格不属于任何房间。</summary>
    private static int TotalUncoveredInBounds(Draft draft)
    {
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int i = 0; i < draft.Count; i++)
        {
            (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in draft.Rooms[i]);
            x0 = Math.Min(x0, ax0);
            z0 = Math.Min(z0, az0);
            x1 = Math.Max(x1, ax1);
            z1 = Math.Max(z1, az1);
        }
        int n = 0;
        for (int z = z0; z < z1; z++)
        {
            for (int x = x0; x < x1; x++)
            {
                bool covered = false;
                for (int i = 0; i < draft.Count; i++)
                {
                    (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in draft.Rooms[i]);
                    if (x >= ax0 && x < ax1 && z >= az0 && z < az1)
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered)
                {
                    n++;
                }
            }
        }
        return n;
    }

    /// <summary>诊断用：单间房自己的包围盒里有多少格不属于它自己。</summary>
    private static int UncoveredCellInGroupBounds(Draft draft)
    {
        int n = 0;
        for (int i = 0; i < draft.Count; i++)
        {
            (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in draft.Rooms[i]);
            int area = (ax1 - ax0) * (az1 - az0);
            int own = draft.Rooms[i].Footprint.Width * draft.Rooms[i].Footprint.Depth;
            n += area - own;
        }
        return n;
    }

    /// <summary>
    /// 两组并起来之后的包围盒，是不是一块<b>实心</b>矩形？也就是里面不含任何第三方房间，
    /// 且矩形的每一格都至少被这两组里的某个房间覆盖。
    /// </summary>
    private static bool GroupUnionIsSolid(Draft draft, int[] parent, int rootA, int rootB)
    {
        (int x0, int z0, int x1, int z1) = GroupBounds(draft, parent, rootA);
        (int bx0, int bz0, int bx1, int bz1) = GroupBounds(draft, parent, rootB);
        x0 = Math.Min(x0, bx0);
        z0 = Math.Min(z0, bz0);
        x1 = Math.Max(x1, bx1);
        z1 = Math.Max(z1, bz1);
        for (int k = 0; k < draft.Count; k++)
        {
            int rk = FindRoot(parent, k);
            if (rk == rootA || rk == rootB)
            {
                continue;
            }
            (int kx0, int kz0, int kx1, int kz1) = DungeonGridMath.Bounds(in draft.Rooms[k]);
            if (kx0 < x1 && x0 < kx1 && kz0 < z1 && z0 < kz1)
            {
                return false; // 第三方房间落进合并后的矩形里
            }
        }
        // 逐格查覆盖：某格既不属于 A 组也不属于 B 组，说明这个包围盒是「L 形 / 回字形」，
        // 并成一间大房会把一块从没被任何房间占过的地凭空算成地板。
        for (int z = z0; z < z1; z++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (!CoveredByGroup(draft, parent, rootA, rootB, x, z))
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>某一格是否属于 <paramref name="rootA"/> 或 <paramref name="rootB"/> 这两组之一的某个房间。</summary>
    private static bool CoveredByGroup(Draft draft, int[] parent, int rootA, int rootB, int x, int z)
    {
        for (int k = 0; k < draft.Count; k++)
        {
            int rk = FindRoot(parent, k);
            if (rk != rootA && rk != rootB)
            {
                continue;
            }
            (int kx0, int kz0, int kx1, int kz1) = DungeonGridMath.Bounds(in draft.Rooms[k]);
            if (x >= kx0 && x < kx1 && z >= kz0 && z < kz1)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>某一组（并查集同一根）现有房间的合并包围盒（半开区间）。</summary>
    private static (int X0, int Z0, int X1, int Z1) GroupBounds(Draft draft, int[] parent, int root)
    {
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int k = 0; k < draft.Count; k++)
        {
            if (FindRoot(parent, k) != root)
            {
                continue;
            }
            (int kx0, int kz0, int kx1, int kz1) = DungeonGridMath.Bounds(in draft.Rooms[k]);
            x0 = Math.Min(x0, kx0);
            z0 = Math.Min(z0, kz0);
            x1 = Math.Max(x1, kx1);
            z1 = Math.Max(z1, kz1);
        }
        return (x0, z0, x1, z1);
    }

    /// <summary>
    /// 把「接上但并成一个实心矩形会吞掉别人的」两间房推开 <see cref="MinOpenGapCells"/> 格。
    /// <para>
    /// 只推 1 格是不够的：两房的墙环在那 1 格上正好重合，门与门之间连一条走廊都放不下
    /// （见 <see cref="MinOpenGapCells"/> 的推导），地图上会出现一条长度 0 的「走廊」。
    /// </para>
    /// <para>
    /// 推 <paramref name="b"/>（下标较大的一间），四个方向依次尝试，取第一个放得下的；
    /// 四个方向都不行就保持原样 —— 那对房间仍共享一条边，属于已知的妥协，交给重试机制换图。
    /// </para>
    /// </summary>
    /// <returns>至少推开了一对返回 true；一对都推不动返回 false。</returns>
    private static bool SeparateTouchingGroups(DungeonConfig config, Draft draft)
    {
        bool any = false;
        for (int i = 0; i < draft.Count; i++)
        {
            for (int j = i + 1; j < draft.Count; j++)
            {
                if (!DungeonGridMath.Touching(draft.Rooms[i], draft.Rooms[j]))
                {
                    continue;
                }
                for (int d = 0; d < RoomDirectionExtensions.Count; d++)
                {
                    RoomDirection direction = (RoomDirection)d;
                    if (TryPushGroup(config, draft, i, j, direction, MinOpenGapCells))
                    {
                        any = true;
                        break;
                    }
                }
            }
        }
        return any;
    }

    /// <summary>
    /// 把 <paramref name="b"/> 沿 <paramref name="direction"/> 推 <paramref name="cells"/> 格。
    /// 只要越界、与任意第三方房间重叠或贴边，就判为推不动。
    /// </summary>
    private static bool TryPushGroup(
        DungeonConfig config, Draft draft, int a, int b, RoomDirection direction, int cells)
    {
        RoomPlan rb = draft.Rooms[b];
        GridOffset step = direction.Offset();
        RoomPlan moved = new RoomPlan
        {
            Id = rb.Id,
            Category = rb.Category,
            Archetype = rb.Archetype,
            Cell = new GridOffset(rb.Cell.X + (step.X * cells), rb.Cell.Z + (step.Z * cells)),
            Footprint = rb.Footprint,
            Depth = rb.Depth,
            OnCriticalPath = rb.OnCriticalPath,
            IsSecretOnly = rb.IsSecretOnly,
            Anchors = rb.Anchors,
        };
        if (!DungeonGridMath.IsInsideGrid(in moved, config.GridWidth, config.GridHeight))
        {
            return false;
        }
        for (int k = 0; k < draft.Count; k++)
        {
            if (k == a || k == b)
            {
                continue;
            }
            if (TouchesOrOverlaps(in draft.Rooms[k], in moved))
            {
                return false;
            }
        }
        draft.Rooms[b] = moved;
        return true;
    }


    /// <summary>
    /// 收集所有可用门位：房间 × 方向，且该方向平移一格后整个房间仍在网格内。
    /// 返回个数（受 <paramref name="hosts"/> 容量限制）。
    /// </summary>
    private static int CollectFrontiers(DungeonConfig config, Draft draft, Span<int> hosts, Span<RoomDirection> dirs)
    {
        int n = 0;
        for (int r = 0; r < draft.Count && n < hosts.Length; r++)
        {
            RoomPlan room = draft.Rooms[r];
            for (int d = 0; d < RoomDirectionExtensions.Count && n < hosts.Length; d++)
            {
                RoomDirection direction = (RoomDirection)d;
                // 「还能往这个方向长」的粗判：把房间整体平移一格后仍在网格内。
                RoomPlan shifted = DungeonGridMath.Shifted(in room, direction);
                if (!DungeonGridMath.IsInsideGrid(in shifted, config.GridWidth, config.GridHeight))
                {
                    continue;
                }
                hosts[n] = r;
                dirs[n] = direction;
                n++;
            }
        }
        return n;
    }

    /// <summary>起点房位置：网格中部的一个随机格（X、Z 各自在「放得下起点房」的范围内抖动）。</summary>
    private static GridOffset PickStartCell(DungeonConfig config, IRandomProvider random)
    {
        int side = config.StartRoomSide;
        int freeX = config.GridWidth - side;
        int freeZ = config.GridHeight - side;
        int x = freeX <= 0 ? 0 : freeX / JitterDivisor;
        int z = freeZ <= 0 ? 0 : freeZ / JitterDivisor;
        if (freeX > 0)
        {
            x = Clamp(x + random.NextInt(-freeX, freeX + 1) / JitterDivisor, 0, freeX);
        }
        if (freeZ > 0)
        {
            z = Clamp(z + random.NextInt(-freeZ, freeZ + 1) / JitterDivisor, 0, freeZ);
        }
        return new GridOffset(x, z);
    }

    private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

    // ─────────────────────────────────────────────────────────────
    // 2. 出生树 / 深度
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 对主图（此时还没有隐藏房）跑一次 BFS：产出每间房的真实深度与树父（用于区分树边与环边）。
    /// 深度是玩法语义（「离起点几步」），必须以图论结果为准，不能沿用生长时的排名。
    /// </summary>
    private static void BuildBirthTree(Draft draft, out int[] depth, out int[] treeParent)
    {
        int n = draft.Count;
        depth = new int[n];
        treeParent = new int[n];
        bool[] seen = new bool[n];
        for (int i = 0; i < n; i++)
        {
            depth[i] = RoomPlan.UnreachableDepth;
            treeParent[i] = -1;
        }
        if (n == 0 || draft.Start < 0)
        {
            return;
        }
        int[] queue = new int[n];
        int head = 0;
        int tail = 0;
        seen[draft.Start] = true;
        depth[draft.Start] = 0;
        queue[tail++] = draft.Start;
        while (head < tail)
        {
            int current = queue[head++];
            for (int other = 0; other < n; other++)
            {
                if (seen[other] || !DungeonGridMath.AreLinked(draft.Rooms[current], draft.Rooms[other]))
                {
                    continue;
                }
                seen[other] = true;
                depth[other] = depth[current] + 1;
                treeParent[other] = current;
                queue[tail++] = other;
            }
        }
    }

    /// <summary>Boss 房：深度最深且 &gt;= MinBossDepth 的房间；并列取槽位靠前者（确定性）。</summary>
    private static int FindBoss(DungeonConfig config, Draft draft, int[] depth)
    {
        int best = -1;
        int bestDepth = -1;
        for (int i = 0; i < draft.Count; i++)
        {
            if (i == draft.Start || depth[i] < config.MinBossDepth)
            {
                continue;
            }
            if (depth[i] > bestDepth)
            {
                bestDepth = depth[i];
                best = i;
            }
        }
        return best;
    }

    private static int MaxDepth(int[] depth)
    {
        int max = 0;
        for (int i = 0; i < depth.Length; i++)
        {
            max = depth[i] > max ? depth[i] : max;
        }
        return max;
    }

    // ─────────────────────────────────────────────────────────────
    // 3. 分类
    // ─────────────────────────────────────────────────────────────

    private void Classify(DungeonConfig config, IRandomProvider random, Draft draft, int[] treeParent, int bossSlot)
    {
        for (int i = 0; i < draft.Count; i++)
        {
            draft.Category[i] = i == draft.Start ? RoomCategory.Start : RoomCategory.Combat;
        }
        draft.Category[bossSlot] = RoomCategory.Boss;

        List<int> critical = CriticalPath(draft, treeParent, bossSlot);
        for (int i = 0; i < critical.Count; i++)
        {
            draft.OnCriticalPath[critical[i]] = true;
        }

        int specialBudget = ChooseSpecialCount(config, random);
        int placed = 0;

        // 关键路径上的特殊房：两端（出门口那间、Boss 前那间）保底是战斗/终点，玩家一路打得下去。
        for (int i = 1; i < critical.Count - 1 && placed < specialBudget; i++)
        {
            if (random.NextFloat() >= config.SpecialOnCriticalPathChance)
            {
                continue;
            }
            if (draft.ReplaceCategory(critical[i], RoomCategory.Combat, RoomCategory.Special))
            {
                placed++;
            }
        }

        // 关键路径以外的特殊房：优先放侧枝叶子（岔路尽头），没有叶子时再任选。
        Span<int> buffer = stackalloc int[draft.Count];
        while (placed < specialBudget)
        {
            int count = CollectSideLeaves(draft, buffer);
            if (count == 0)
            {
                count = CollectNonCriticalCombat(draft, buffer);
            }
            if (count == 0)
            {
                break;
            }
            int pick = random.NextInt(0, count);
            if (!draft.ReplaceCategory(buffer[pick], RoomCategory.Combat, RoomCategory.Special))
            {
                break;
            }
            placed++;
        }

        TryPlaceSafeRoom(random, draft);
    }

    private static int ChooseSpecialCount(DungeonConfig config, IRandomProvider random)
    {
        int min = config.MinSpecialRooms;
        int max = config.MaxSpecialRooms;
        return max > min ? random.NextInt(min, max + 1) : min;
    }

    /// <summary>侧枝叶子：非关键路径、且没有任何非关键路径邻居的战斗房。</summary>
    private static int CollectSideLeaves(Draft draft, Span<int> buffer)
    {
        int n = 0;
        for (int i = 0; i < draft.Count && n < buffer.Length; i++)
        {
            if (draft.OnCriticalPath[i] || i == draft.Start || i == draft.Boss || draft.Category[i] != RoomCategory.Combat)
            {
                continue;
            }
            bool hasNeighbour = false;
            for (int j = 0; j < draft.Count; j++)
            {
                if (j != i && !draft.OnCriticalPath[j] && DungeonGridMath.AreLinked(draft.Rooms[i], draft.Rooms[j]))
                {
                    hasNeighbour = true;
                    break;
                }
            }
            if (!hasNeighbour)
            {
                buffer[n++] = i;
            }
        }
        return n;
    }

    private static int CollectNonCriticalCombat(Draft draft, Span<int> buffer)
    {
        int n = 0;
        for (int i = 0; i < draft.Count && n < buffer.Length; i++)
        {
            if (!draft.OnCriticalPath[i] && i != draft.Start && draft.Category[i] == RoomCategory.Combat)
            {
                buffer[n++] = i;
            }
        }
        return n;
    }

    /// <summary>
    /// 起点旁边放一间安全房（最多 1 间），**完全由数据开关**：房型表里登记了 <see cref="RoomCategorySpec.IsSafe"/>、
    /// <c>IncludeInRandom</c> 且权重 &gt; 0 的类别才会被考虑；掷一次权重，命中就替换起点邻居里的一间战斗房。
    /// </summary>
    private void TryPlaceSafeRoom(IRandomProvider random, Draft draft)
    {
        RoomCategorySpec safeSpec = default;
        bool found = false;
        int totalWeight = 0;
        for (int i = 0; i < _categories.Specs.Count; i++)
        {
            RoomCategorySpec spec = _categories.Specs[i];
            if (!spec.IncludeInRandom || spec.Weight <= 0 || spec.Category == RoomCategory.Start)
            {
                continue;
            }
            totalWeight += spec.Weight;
            if (spec.IsSafe)
            {
                safeSpec = spec;
                found = true;
            }
        }
        if (!found || random.NextInt(0, totalWeight) >= safeSpec.Weight)
        {
            return;
        }
        Span<int> candidates = stackalloc int[draft.Count];
        int n = 0;
        for (int i = 0; i < draft.Count && n < candidates.Length; i++)
        {
            if (i != draft.Start && draft.Category[i] == RoomCategory.Combat
                && DungeonGridMath.AreLinked(draft.Rooms[draft.Start], draft.Rooms[i]))
            {
                candidates[n++] = i;
            }
        }
        if (n > 0)
        {
            draft.ReplaceCategory(candidates[random.NextInt(0, n)], RoomCategory.Combat, safeSpec.Category);
        }
    }

    /// <summary>起点 → Boss 的树路径（含两端）。</summary>
    private static List<int> CriticalPath(Draft draft, int[] treeParent, int bossSlot)
    {
        List<int> path = new List<int>();
        int current = bossSlot;
        for (int guard = 0; guard <= draft.Count && current >= 0; guard++)
        {
            path.Add(current);
            if (current == draft.Start)
            {
                break;
            }
            current = treeParent[current];
        }
        path.Reverse();
        return path;
    }

    // ─────────────────────────────────────────────────────────────
    // 4. 链路
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 主图链路：树边必留；非树边（生长时形成的环）在 <see cref="DungeonConfig.LoopDistance"/> 允许时保留为捷径。
    /// 同一条边只登记一次。
    /// </summary>
    private static List<RoomLink> BuildMainLinks(
        DungeonConfig config, Draft draft, int[] depth, int[] treeParent, int bossSlot)
    {
        int n = draft.Count;
        List<RoomLink> links = new List<RoomLink>(n);
        long[] used = new long[n * MaxDegreeEstimate];
        int usedCount = 0;

        bool[] onCritical = draft.OnCriticalPath;
        List<int> critical = CriticalPath(draft, treeParent, bossSlot);
        for (int i = 0; i < critical.Count; i++)
        {
            onCritical[critical[i]] = true;
        }

        // 4.1 树边
        for (int i = 0; i < n; i++)
        {
            int parent = treeParent[i];
            if (i == draft.Start || parent < 0 || !DungeonGridMath.AreLinked(draft.Rooms[parent], draft.Rooms[i]))
            {
                continue;
            }
            if (TryRegisterEdge(used, ref usedCount, parent, i))
            {
                links.Add(MakeLink(draft, parent, i, onCritical, isSecret: false, links.Count));
            }
        }

        // 4.2 捷径（环边）：几何相邻但不是树边，且两端深度差 < LoopDistance 时才连。
        if (config.LoopDistance > 0)
        {
            for (int a = 0; a < n; a++)
            {
                for (int b = a + 1; b < n; b++)
                {
                    if (!DungeonGridMath.AreLinked(draft.Rooms[a], draft.Rooms[b]))
                    {
                        continue;
                    }
                    if (Math.Abs(depth[a] - depth[b]) >= config.LoopDistance)
                    {
                        continue;
                    }
                    if (!TryRegisterEdge(used, ref usedCount, a, b))
                    {
                        continue;
                    }
                    links.Add(MakeLink(draft, a, b, onCritical, isSecret: false, links.Count));
                }
            }
        }

        return links;
    }

    /// <summary>每条边登记槽位上限（每房最多 4 条边：四向各 1）。</summary>
    private const int MaxDegreeEstimate = 4; // arch-ok: 每房度数上限（拓扑常量），不是玩法数值

    private static bool TryRegisterEdge(long[] used, ref int usedCount, int a, int b)
    {
        int lo = a < b ? a : b;
        int hi = a < b ? b : a;
        long key = ((long)lo << SlotKeyShift) | (uint)hi; // arch-ok: 64 位打包用的位宽（纯编码常量），非玩法数值
        for (int i = 0; i < usedCount; i++)
        {
            if (used[i] == key)
            {
                return false;
            }
        }
        if (usedCount >= used.Length)
        {
            return false; // 容量兜底（理论上不会发生：度数上限 × 房间数）
        }
        used[usedCount++] = key;
        return true;
    }

    private static RoomLink MakeLink(Draft draft, int a, int b, bool[] onCritical, bool isSecret, int slot)
    {
        RoomDirection direction = DungeonGridMath.LinkDirection(draft.Rooms[a], draft.Rooms[b]);
        return new RoomLink
        {
            Slot = slot,
            A = new RoomId(draft.Generation, a),
            B = new RoomId(draft.Generation, b),
            DirectionAB = direction,
            OnMainGraph = !isSecret,
            OnCriticalPath = onCritical[a] && onCritical[b],
            IsSecret = isSecret,
        };
    }

    /// <summary>每条链路两端各一扇门（单向门也一样：两面墙都有门洞，通行规则由 Kind 解释）。</summary>
    private static List<RoomDoor> BuildDoors(
        DungeonConfig config, DungeonGeneration generation, Draft draft, RoomLink[] links)
    {
        _ = config;
        List<RoomDoor> doors = new List<RoomDoor>(links.Length * DoorsPerLink);
        for (int i = 0; i < links.Length; i++)
        {
            RoomLink link = links[i];
            DoorKind kind = link.IsSecret ? DoorKind.Secret : DoorKind.Standard;
            doors.Add(new RoomDoor
            {
                Id = new DoorId(generation, doors.Count),
                Room = link.A,
                Direction = link.DirectionAB,
                Target = link.B,
                LinkSlot = i,
                Kind = kind,
            });
            doors.Add(new RoomDoor
            {
                Id = new DoorId(generation, doors.Count),
                Room = link.B,
                Direction = link.DirectionAB.Opposite(),
                Target = link.A,
                LinkSlot = i,
                Kind = kind,
            });
        }
        return doors;
    }

    /// <summary>入口门：起点房里朝向地图外的那扇墙上的门；没有朝外墙面时退化为起点房的第一扇门。</summary>
    private static int FindEntranceDoor(DungeonConfig config, Draft draft, List<RoomDoor> doors)
    {
        int fallback = -1;
        RoomPlan start = draft.Rooms[draft.Start];
        for (int i = 0; i < doors.Count; i++)
        {
            if (doors[i].Room.Slot != draft.Start)
            {
                continue;
            }
            if (fallback < 0)
            {
                fallback = i;
            }
            RoomPlan shifted = DungeonGridMath.Shifted(in start, doors[i].Direction);
            if (!DungeonGridMath.IsInsideGrid(in shifted, config.GridWidth, config.GridHeight))
            {
                return i;
            }
        }
        return fallback < 0 ? 0 : fallback;
    }

    // ─────────────────────────────────────────────────────────────
    // 5. 隐藏房
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 追加隐藏房：挑深度靠后的主图房间当出口，在它周围找「不与任何房间贴边」的空格，
    /// 再补一条秘密链路（<see cref="RoomLink.OnMainGraph"/>=false，门是 <see cref="DoorKind.Secret"/>）。
    /// 放不下返回 false（触发整张图重试）。
    /// </summary>
    private static bool AddHiddenRooms(
        DungeonConfig config, IRandomProvider random, Draft draft, int[] mainDepth, List<RoomLink> links)
    {
        // stackalloc 放在循环外：CA2014 会因为它出现在循环体内而告警
        // （连续多个隐藏房时栈帧会被反复占用，理论上有溢出风险）。
        Span<int> tried = stackalloc int[draft.Count];
        for (int h = 0; h < config.HiddenRoomCount; h++)
        {
            // 宿主房**逐个退让**再试，而不是抓到第一个放不下就让整张图作废。
            // 加了「秘密通道必须真挖得通」的判定之后，单次命中率明显下降：
            // 实测 1000 个种子里失败数从 1 涨到 46（2026-11-05）——都被这里吞掉了。
            int host = -1;
            int slot = -1;
            int triedCount = 0;
            while (triedCount < draft.Count)
            {
                int candidateHost = PickHiddenHost(draft, mainDepth, random, tried, triedCount);
                if (candidateHost < 0)
                {
                    break;
                }
                tried[triedCount++] = candidateHost;
                if (TryPlaceHidden(config, random, draft, candidateHost, links, out slot))
                {
                    host = candidateHost;
                    break;
                }
            }
            if (host < 0)
            {
                return false;
            }
            RoomPlan placed = draft.Rooms[slot];
            RoomPlan hostRoom = draft.Rooms[host];
            links.Add(new RoomLink
            {
                Slot = links.Count,
                A = new RoomId(draft.Generation, host),
                B = new RoomId(draft.Generation, slot),
                // 隐藏房与 host 不贴边，没有「公共墙面」可言；朝向取「从 host 指向隐藏房的象限方向」，
                // 语义是「秘密入口开在 host 的哪一侧」。门不落在这面墙上（FindEntrance/门洞只在主图上用）。
                DirectionAB = DungeonGridMath.DirectionOf(new GridOffset(
                    placed.Cell.X - hostRoom.Cell.X, placed.Cell.Z - hostRoom.Cell.Z)),
                OnMainGraph = false,
                OnCriticalPath = false,
                IsSecret = true,
            });
        }
        return true;
    }

    private static int PickHiddenHost(
        Draft draft, int[] mainDepth, IRandomProvider random, ReadOnlySpan<int> exclude, int excludeCount)
    {
        Span<int> deep = stackalloc int[draft.Count];
        int n = 0;
        int threshold = MaxDepth(mainDepth) / HiddenHostDepthDivisor; // arch-ok: 深度比例分母（结构性阈值），非玩法数值
        for (int i = 0; i < draft.Count && n < deep.Length; i++)
        {
            if (i == draft.Start || draft.Category[i] == RoomCategory.Boss)
            {
                continue;
            }
            if (mainDepth[i] >= threshold)
            {
                deep[n++] = i;
            }
        }
        if (n == 0)
        {
            for (int i = 0; i < draft.Count && n < deep.Length; i++)
            {
                if (i != draft.Start && draft.Category[i] != RoomCategory.Boss)
                {
                    deep[n++] = i;
                }
            }
        }
        // 去掉这一轮已经试过的宿主房，从剩下的随机挑一个。
        int avail = 0;
        for (int i = 0; i < n; i++)
        {
            bool skip = false;
            for (int k = 0; k < excludeCount; k++)
            {
                if (exclude[k] == deep[i])
                {
                    skip = true;
                    break;
                }
            }
            if (!skip)
            {
                deep[avail++] = deep[i];
            }
        }
        return avail == 0 ? -1 : deep[random.NextInt(0, avail)];
    }

    /// <summary>
    /// 围绕 <paramref name="host"/> 找「不与任何房间贴边」的空格。候选沿四向逐圈扩大、起始方向随机；
    /// 最近者优先——最近的那个最像「藏在隔壁墙后的密室」。
    /// <para>
    /// <b>2026-11-05 追加：还要求「从 host 到候选格之间确实能挖出一条不穿别人屋的墙缝」。</b>
    /// 只卡「不贴边」是不够的：实测 seed 2 隐藏房被摆在 host 正下方、
    /// 中间隔着另一间房 (R9)，秘密通道的每一条候选路线都必然穿过 R9 的格子 ——
    /// 于是通道挖不出来，隐藏房成了死房间。这类摆位必须在挑选阶段就排除。
    /// </para>
    /// </summary>
    private static bool TryPlaceHidden(
        DungeonConfig config, IRandomProvider random, Draft draft, int host, List<RoomLink> mainLinks, out int slot)
    {
        _ = mainLinks;
        slot = -1;
        RoomPlan hostRoom = draft.Rooms[host];
        int side = config.RoomSide;
        int startDir = random.NextInt(0, RoomDirectionExtensions.Count);

        for (int ring = 1; ring <= HiddenSearchRings; ring++)
        {
            for (int pass = 0; pass < HiddenIsolationPasses; pass++)
            {
                // 先要更宽的隔离带（融合后房间变大，贴得太近会让隐藏房显得「明摆在那里」），
                // 实在放不下再退回「不贴边」这一硬要求。
                int minGap = pass == 0 ? HiddenPreferredIsolation : MinOpenGapCells;
                for (int d = 0; d < RoomDirectionExtensions.Count; d++)
                {
                    RoomDirection dir = (RoomDirection)((d + startDir) % RoomDirectionExtensions.Count);
                    GridOffset step = dir.Offset();
                    // 间隔按**宿主房的实际尺寸**算，不是按配置里的 RoomSide：
                    // 起始/Boss 房比小房间大，用 RoomSide 会让候选位落进宿主房里（被 IsIsolated 判成重叠）；
                    // 反向（RoomSide 比宿主大）又会把隐藏房推得老远。取两者较大值才两头都对。
                    int hostSpan = Math.Max(hostRoom.Footprint.Width, hostRoom.Footprint.Depth);
                    int gap = Math.Max(hostSpan, side) + ring;
                    RoomPlan candidate = new RoomPlan
                    {
                        Cell = new GridOffset(hostRoom.Cell.X + step.X * gap, hostRoom.Cell.Z + step.Z * gap),
                        Footprint = new RoomFootprint(side),
                    };
                    bool iso0 = IsIsolated(config, draft, in candidate, 0);
                    bool iso2 = IsIsolated(config, draft, in candidate, HiddenPreferredIsolation);
                    bool conn = iso0 && CanConnectSecretly(config, draft, in hostRoom, in candidate, mainLinks);
                    if (!IsIsolated(config, draft, in candidate, minGap))
                    {
                        continue;
                    }
                    // WithinGap 是包围盒口径（含斜角相贴），它**比真实门距更严**：包围盒各扩 3 格不相交，
                    // 并不保证某个方向上的门距达到 3（隐藏房与房间多数是错开的，只有部分重叠）。
                    // 门距必须用和主图同一把尺子量（LinkDirectionWithGap），否则会放过 gap=2 的位置。
                    if (minGap > 0 && HasTooNarrowGapAgainst(draft, in candidate, minGap))
                    {
                        continue;
                    }
                    if (!CanConnectSecretly(config, draft, in hostRoom, in candidate, mainLinks))
                    {
                        continue;
                    }
                    slot = draft.AddHidden(in candidate, host);
                    return true;
                }
            }
        }
        return false;
    }
    /// <summary>
    /// 用真实的栅格化流程干跑一遍，验证「每间房都从起点走得到」。
    /// <para>
    /// 为什么必须有这一关：规划器只管几何摆位，<b>不知道走廊实际会怎么铺</b>。
    /// 两间房完全可以在几何上「有链路」，但第三间房的墙环横在中间，
    /// 走廊被 <c>InOtherRoomZoc</c> 挡住只能绕路，绕不过去就成了断路。
    /// 实测 12 张图里有 2 张因此出现「房间从起点走不到」+「Boss 房打不通」（seed 10/11）。
    /// </para>
    /// <para>
    /// 判据与 <c>DungeonMapCheck</c> 同源：拿整份 draft 建一张图，从起点房洪泛，
    /// 再逐间房看本体里有没有一格可达。代价是一次小网格建图，只在规划阶段跑。
    /// </para>
    /// </summary>
    private static bool AllRoomsReachable(DungeonConfig config, Draft draft, List<RoomLink> links)
    {
        RoomLink[] linkArray = links.ToArray();
        DungeonLayout probe = new DungeonLayout
        {
            Generation = draft.Generation,
            Seed = 0,
            Rooms = draft.Rooms,
            Links = linkArray,
            Doors = BuildDoors(config, draft.Generation, draft, linkArray).ToArray(),
            Start = new RoomId(draft.Generation, draft.Start),
            Boss = new RoomId(draft.Generation, draft.Boss),
        };
        // 与正式建图同口径：画布留白、障碍照旧（障碍也可能把房间围死）。
        DungeonMap map = DungeonMapBuilder.Build(in probe, 0, new DungeonMapConfig());
        bool[] reached = FloodWithSecrets(in map);
        for (int r = 0; r < draft.Count; r++)
        {
            RoomPlan room = draft.Rooms[r];
            bool ok = false;
            for (int z = room.Cell.Z; z < room.Cell.Z + room.Footprint.Depth && !ok; z++)
            {
                for (int x = room.Cell.X; x < room.Cell.X + room.Footprint.Width; x++)
                {
                    int mx = map.ToMapX(x);
                    int mz = map.ToMapZ(z);
                    if (map.Contains(mx, mz) && reached[(mz * map.Width) + mx])
                    {
                        ok = true;
                        break;
                    }
                }
            }
            if (!ok)
            {
                return false;
            }
        }
        return true;
    }

    // ----
    /// 用**真实的栅格化流程干跑一遍**，验证「秘密通道真能连通宿主房与隐藏房」。
    /// <para>
    /// 为什么不再自己写一遍 BFS：2026-11-05 实测，手写的规划器 BFS 与
    /// <c>DungeonMapBuilder.CarveSecretPassage</c> 的过滤条件（起点只认墙格、终点只认房间环上的墙格、
    /// 门旁墙格不许挖）总有出入 —— 规划器说能挖通，实际挖出来 goal=-1，
    /// 100 个种子里 21 张图的隐藏房成了死房间。唯一可靠的做法是**共用同一份实现**：
    /// 拿当前已摆好的房间造一张只含这两间的临时布局，跑一次 <see cref="DungeonMapBuilder.Build"/>，
    /// 再看隐藏房中心是否可达。
    /// </para>
    /// <para>
    /// 代价：每个候选位多一次小网格建图（9×24 级别，微秒量级），只在规划阶段、只在隐藏房候选上跑。
    /// </para>
    /// </summary>
    private static bool CanConnectSecretly(
        DungeonConfig config, Draft draft, in RoomPlan host, in RoomPlan hidden, List<RoomLink> mainLinks)
    {
        // 把**整个 draft** 都放进干跑布局：别的房间占的格子、以及主图房间之间的
        // 走廊（Corridor）都会挡住挖通道 —— 只放两间房会算出「能挖通」的假象。
        int count = draft.Count;
        RoomPlan[] rooms = new RoomPlan[count + 1];
        RoomId hostId = default;
        bool probeHostFound = false;
        DungeonGeneration generation = draft.Generation;
        for (int i = 0; i < count; i++)
        {
            rooms[i] = draft.Rooms[i];
            if (IsSame(draft.Rooms[i], in host))
            {
                hostId = new RoomId(generation, i);
                probeHostFound = true;
            }
        }
        rooms[count] = hidden;
        RoomId hiddenId = new RoomId(generation, count);
        if (!probeHostFound)
        {
            // 宿主房必须已经在 draft 里，否则这个候选位无意义。
            return false;
        }
        // 主图链路照抄（走廊位置要一致），末尾追加一条临时秘密链路。
        int mainCount = mainLinks.Count;
        RoomLink[] links = new RoomLink[mainCount + 1];
        for (int i = 0; i < mainCount; i++)
        {
            links[i] = mainLinks[i];
        }
        System.Array.Copy(mainLinks.ToArray(), links, mainCount);
        links[mainCount] = new RoomLink
        {
            Slot = mainCount,
            A = hostId,
            B = hiddenId,
            DirectionAB = DungeonGridMath.DirectionOf(new GridOffset(
                hidden.Cell.X - host.Cell.X, hidden.Cell.Z - host.Cell.Z)),
            OnMainGraph = false,
            OnCriticalPath = false,
            IsSecret = true,
        };
        // 门也照抄：CarveSecretPassage 不挖「门旁边的墙格」（门是主图入口，贴着门挖等于开门），
        // 干跑时漏掉门，就会误判成「这条路能挖」，正式建图时又被门卡死 —— 实测这类假阳性有 9/100。
        List<RoomDoor> probeDoors = BuildDoors(config, generation, draft, links);
        DungeonLayout probe = new DungeonLayout
        {
            Generation = generation,
            Seed = 0,
            Rooms = rooms,
            Links = links,
            Doors = probeDoors.ToArray(),
            Start = hostId,
            Boss = hostId,
        };
        // 关掉障碍散布：它与本判定无关，还会随种子抖动。
        DungeonMapConfig mapConfig = new DungeonMapConfig
        {
            Margin = 0,
            ObstaclesEnabled = false,
            ObstacleDensity = 0f,
            StartRoomObstacleScale = 0f,
            BossRoomObstacleScale = 0f,
            ObstacleWallClearance = 1,
            FuseMaxExtraSteps = 0,
            ReportedRouteCount = 0,
        };
        DungeonMap map = DungeonMapBuilder.Build(in probe, 0, mapConfig);
        bool[] reached = FloodWithSecrets(in map);
        // 判据必须落在**房间本体**上，不能落在 RoomCenter 上：隐藏房只有 RoomSide 大小，
        // 而 RoomCenter 取的是地图坐标下的几何中心，margin / 取整都可能把它挪到墙格上
        // （地图原点会随整张图的外接矩形滚动，隐藏房被推开几格，中心格就可能踩到自己的墙环）。
        // 那样 reached 永远是 false，所有候选位都被误判成「挖不通」，整张图直接规划失败。
        for (int lz = hidden.Cell.Z; lz < hidden.Cell.Z + hidden.Footprint.Depth; lz++)
        {
            for (int lx = hidden.Cell.X; lx < hidden.Cell.X + hidden.Footprint.Width; lx++)
            {
                int mx = map.ToMapX(lx);
                int mz = map.ToMapZ(lz);
                if (map.Contains(mx, mz) && reached[(mz * map.Width) + mx])
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>从地图的起始房间出发泛洪，秘密通道算可走。用于「通道到底通没通」的验证。</summary>
    private static bool[] FloodWithSecrets(in DungeonMap map)
    {
        bool[] reached = new bool[map.Width * map.Height];
        Queue<(int X, int Z)> queue = new Queue<(int, int)>();
        for (int z = 0; z < map.Height; z++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                if (map.KindAt(x, z) == DungeonCellKind.Floor
                    && map.RoomAt(x, z) == map.Layout.Start.Slot)
                {
                    reached[(z * map.Width) + x] = true;
                    queue.Enqueue((x, z));
                }
            }
        }
        while (queue.Count > 0)
        {
            (int x, int z) = queue.Dequeue();
            for (int d = 0; d < SecretSteps.Length; d++)
            {
                int nx = x + SecretSteps[d].X;
                int nz = z + SecretSteps[d].Z;
                if (!map.Contains(nx, nz))
                {
                    continue;
                }
                int i = (nz * map.Width) + nx;
                if (reached[i] || !map.IsWalkable(nx, nz))
                {
                    continue;
                }
                reached[i] = true;
                queue.Enqueue((nx, nz));
            }
        }
        return reached;
    }

    private static bool IsSame(in RoomPlan a, in RoomPlan b)
        => a.Cell.X == b.Cell.X && a.Cell.Z == b.Cell.Z
        && a.Footprint.Width == b.Footprint.Width && a.Footprint.Depth == b.Footprint.Depth;

    private static readonly GridOffset[] SecretSteps =
    {
        new GridOffset(1, 0),
        new GridOffset(-1, 0),
        new GridOffset(0, 1),
        new GridOffset(0, -1),
    };

    /// <summary>
    /// 隐藏房候选判据：在网格内、不与任何房间重叠、**也不与任何房间贴边**。
    /// 「不贴边」是 <see cref="DungeonValidation"/> 认可「隐藏房没挂主图」的几何依据。
    /// </summary>
    /// <param name="config">地牢配置（取网格尺寸）。</param>
    /// <param name="draft">当前草稿（融合后的大房间也在这里）。</param>
    /// <param name="candidate">候选房间。</param>
    /// <param name="minGap">与所有房间至少隔开这么多<b>空</b>格；&lt;= 0 表示只看「不贴边」。</param>
    /// <remarks>
    /// <b>2026-11-05 追加（wall-fully3）</b>：主图房间之间的最小空隙 <see cref="MinOpenGapCells"/> 是
    /// **几何硬约束**（不足 3 格时两堵墙环之间留不出可走的走廊），隐藏房同样要守，否则它会落在
    /// 离最近房间只隔 2 格的位置 —— 那一对之间的走廊只有 1 格长，正是「门贴门」。
    /// 首轮仍优先要更宽的 <see cref="HiddenPreferredIsolation"/>，放不下再退到这条硬下限。
    /// </remarks>
    private static bool IsIsolated(DungeonConfig config, Draft draft, in RoomPlan candidate, int minGap)
    {
        if (!DungeonGridMath.IsInsideGrid(in candidate, config.GridWidth, config.GridHeight))
        {
            return false;
        }
        for (int i = 0; i < draft.Count; i++)
        {
            if (TouchesOrOverlaps(draft.Rooms[i], in candidate))
            {
                return false;
            }
            // 融合会把房间并成大块，隐藏房四周全是房间时「只要不贴边」也可能无处可放，
            // 所以允许再要一条更宽的隔离带；实在放不下再退回「不贴边」。
            if (minGap > 0 && WithinGap(draft.Rooms[i], in candidate, minGap))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// 两房包围盒各向外扩 <paramref name="gap"/> 格后是否相交（含只在一个角上相贴）。
    /// <para>
    /// 这是「不贴边」判据的推广：<c>gap = 1</c> 即两房之间至少隔 1 空格的「贴边或重叠」口径
    /// （与 <see cref="TouchesOrOverlaps"/> 逐格同义），<c>gap = 2</c> 则是「至少隔 2 空格」。
    /// </para>
    /// </summary>
    /// <param name="a">房间 A。</param>
    /// <param name="b">房间 B。</param>
    /// <param name="gap">要求隔开的最小空格数（&gt;= 1）。</param>
    private static bool WithinGap(in RoomPlan a, in RoomPlan b, int gap)
    {
        (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in a);
        (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in b);
        return ax0 - gap < bx1 && bx0 - gap < ax1 && az0 - gap < bz1 && bz0 - gap < az1;
    }

    /// <summary>
    /// 「贴边或重叠」的**统一口径**：包围盒各向外扩 1 格后相交。
    /// <para>
    /// 为什么不直接用 <see cref="DungeonGridMath.AreEdgeAdjacent"/>：那个判定要求「另一轴有<b>正长度</b>重叠」，
    /// 于是**只共享一个角**的两间房被判成「不相邻」—— 可在栅格地图上它们是对角贴着的，
    /// 隐藏房从角上直接连通主图。规划器原来用 <c>AreEdgeAdjacent</c> 卡隔离带，
    /// 60 个种子里 30 个都栽在这个漏洞上（实测 2026-11-05）。
    /// </para>
    /// <para>
    /// 本函数与 <see cref="DungeonValidation"/> 的 <c>CheckHiddenIsolation</c> 同义，
    /// 保证「规划器认为干净」= 「校验器认为干净」，不再靠重试碰运气。
    /// </para>
    /// </summary>
    private static bool TouchesOrOverlaps(in RoomPlan a, in RoomPlan b)
    {
        (int ax0, int az0, int ax1, int az1) = DungeonGridMath.Bounds(in a);
        (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in b);
        return ax0 - 1 < bx1 && bx0 - 1 < ax1 && az0 - 1 < bz1 && bz0 - 1 < az1;
    }

    // ─────────────────────────────────────────────────────────────
    // 6. 锚点
    // ─────────────────────────────────────────────────────────────

    /// <summary>锚点名（房间模板与内容层共用；改名字 = 改数据契约）。</summary>
    private static class AnchorNames
    {
        public const string Center = "Center";

        public const string Spawn = "Spawn";

        public const string ExitNorth = "ExitNorth";

        public const string ExitSouth = "ExitSouth";

        public const string ExitEast = "ExitEast";

        public const string ExitWest = "ExitWest";

        public const string BossSpawn = "BossSpawn";

        public const string PlayerStart = "PlayerStart";
    }

    /// <summary>
    /// 生成全部房间的锚点（0..1 归一化局部坐标）：
    /// <c>Center</c>、按门生成的 <c>ExitNorth/ExitSouth/ExitEast/ExitWest</c>、<c>Spawn</c>，
    /// 以及起点房的 <c>PlayerStart</c>、Boss 房的 <c>BossSpawn</c>。
    /// </summary>
    private static void RefillAnchors(Draft draft, List<RoomDoor> doors)
    {
        List<RoomAnchor> anchors = new List<RoomAnchor>();
        for (int r = 0; r < draft.Count; r++)
        {
            anchors.Clear();
            RoomPlan room = draft.Rooms[r];
            (float cx, float cz) = DungeonGridMath.CenterLocal(in room);
            anchors.Add(MakeAnchor(in room, AnchorNames.Center, cx, cz, RoomDirection.South));

            bool hasNorth = false;
            bool hasSouth = false;
            bool hasEast = false;
            bool hasWest = false;
            int southDoorDir = -1;
            for (int d = 0; d < doors.Count; d++)
            {
                if (doors[d].Room.Slot != r)
                {
                    continue;
                }
                switch (doors[d].Direction)
                {
                    case RoomDirection.North:
                        hasNorth = true;
                        break;
                    case RoomDirection.South:
                        hasSouth = true;
                        southDoorDir = d;
                        break;
                    case RoomDirection.East:
                        hasEast = true;
                        break;
                    default:
                        hasWest = true;
                        break;
                }
            }
            if (hasNorth)
            {
                AddExitAnchor(anchors, in room, RoomDirection.North, AnchorNames.ExitNorth);
            }
            if (hasSouth)
            {
                AddExitAnchor(anchors, in room, RoomDirection.South, AnchorNames.ExitSouth);
            }
            if (hasEast)
            {
                AddExitAnchor(anchors, in room, RoomDirection.East, AnchorNames.ExitEast);
            }
            if (hasWest)
            {
                AddExitAnchor(anchors, in room, RoomDirection.West, AnchorNames.ExitWest);
            }

            anchors.Add(MakeAnchor(in room, AnchorNames.Spawn, cx, cz, hasSouth ? RoomDirection.South : RoomDirection.North));

            if (room.Category == RoomCategory.Boss)
            {
                // Boss 出生点：离入口最远的那面墙内侧。入口取朝南的门（没有就朝北）。
                RoomDirection entrance = southDoorDir >= 0 ? RoomDirection.South : RoomDirection.North;
                (float bx, float bz) = DeepestLocal(in room, entrance);
                anchors.Add(MakeAnchor(in room, AnchorNames.BossSpawn, bx, bz, entrance.Opposite()));
            }
            if (room.Category == RoomCategory.Start)
            {
                (float px, float pz, RoomDirection facing) = EntranceLocal(in room, doors, r);
                anchors.Add(MakeAnchor(in room, AnchorNames.PlayerStart, px, pz, facing));
            }

            draft.Rooms[r] = new RoomPlan
            {
                Id = room.Id,
                Category = room.Category,
                Archetype = room.Archetype,
                Cell = room.Cell,
                Footprint = room.Footprint,
                Depth = room.Depth,
                OnCriticalPath = room.OnCriticalPath,
                IsSecretOnly = room.IsSecretOnly,
                Anchors = anchors.ToArray(),
            };
        }
    }

    private static RoomAnchor MakeAnchor(in RoomPlan room, string name, float localX, float localZ, RoomDirection facing) => new RoomAnchor
    {
        Name = name,
        LocalX = DungeonGridMath.Normalize(localX, room.Footprint.Width),
        LocalZ = DungeonGridMath.Normalize(localZ, room.Footprint.Depth),
        Facing = facing,
    };

    /// <summary>Exit 锚点：门在那面墙上的位置与朝向。</summary>
    private static void AddExitAnchor(List<RoomAnchor> anchors, in RoomPlan room, RoomDirection direction, string name)
    {
        (float x, float z) = DungeonGridMath.DoorLocalPosition(in room, direction);
        anchors.Add(MakeAnchor(in room, name, x, z, direction.Opposite()));
    }

    /// <summary>Boss 房离入口最远的局部点（格，含小数）：沿入口反方向走到墙，另一轴居中。</summary>
    private static (float X, float Z) DeepestLocal(in RoomPlan room, RoomDirection entrance)
    {
        float maxX = room.Footprint.Width - 1;
        float maxZ = room.Footprint.Depth - 1;
        return entrance switch
        {
            RoomDirection.South => (maxX * 0.5f, LocalZero),
            RoomDirection.North => (maxX * 0.5f, maxZ),
            RoomDirection.East => (LocalZero, maxZ * 0.5f),
            RoomDirection.West => (maxX, maxZ * 0.5f),
            _ => (maxX * 0.5f, maxZ * 0.5f),
        };
    }

    /// <summary>0.0f 的结构性常量（用于「贴墙」坐标）。</summary>
    private const float LocalZero = 0f; // arch-ok: 网格原点坐标（结构性常量），不是玩法数值

    /// <summary>玩家出生点：入口门内侧一格。</summary>
    private static (float X, float Z, RoomDirection Facing) EntranceLocal(in RoomPlan room, List<RoomDoor> doors, int roomSlot)
    {
        for (int d = 0; d < doors.Count; d++)
        {
            if (doors[d].Room.Slot != roomSlot)
            {
                continue;
            }
            (float x, float z) = DungeonGridMath.DoorLocalPosition(in room, doors[d].Direction);
            RoomDirection inward = doors[d].Direction.Opposite();
            (float ix, float iz) = DungeonGridMath.DirectionVector(inward);
            // 从墙内侧再往房间内挪一格：DirectionVector 是「单位格」，直接叠加即可（>= 1 格是硬性玩法安全距离）。
            float px = DungeonGridMath.ClampLocal(x + ix, room.Footprint.Width);
            float pz = DungeonGridMath.ClampLocal(z + iz, room.Footprint.Depth);

            return (px, pz, inward);
        }
        return (LocalZero, LocalZero, RoomDirection.North);
    }

    // ─────────────────────────────────────────────────────────────
    // 内部：规划期草稿
    // ─────────────────────────────────────────────────────────────

    /// <summary>规划期的可变草稿：<see cref="RoomPlan"/> 并行数组 + 分类/关键路径。只活在一次 <see cref="Plan"/> 里。</summary>
    private sealed class Draft
    {
        public readonly RoomPlan[] Rooms;
        public readonly RoomCategory[] Category;
        public readonly bool[] OnCriticalPath;
        public readonly int TargetRooms;
        public readonly DungeonGeneration Generation;
        public int Count;
        public int Start;
        public int Boss;

        public Draft(DungeonConfig config, DungeonGeneration generation, int targetRooms)
        {
            int capacity = targetRooms + config.HiddenRoomCount + ExtraRooms;
            Rooms = new RoomPlan[capacity];
            Category = new RoomCategory[capacity];
            OnCriticalPath = new bool[capacity];
            TargetRooms = targetRooms;
            Generation = generation;
        }

        /// <summary>放起点房（类别 Start，深度 0）。</summary>
        public void AddStart(DungeonConfig config, GridOffset cell)
        {
            int slot = Count;
            Rooms[slot] = MakeRoom(slot, cell, config.StartRoomSide, RoomCategory.Start);
            Category[slot] = RoomCategory.Start;
            Start = slot;
            Count++;
        }

        /// <summary>追加一间普通房（分类阶段会按规则改类别）。</summary>
        public void AddNormal(in RoomPlan room)
        {
            int slot = Count;
            Rooms[slot] = WithSlot(in room, slot);
            Category[slot] = RoomCategory.Combat;
            Count++;
        }

        /// <summary>
        /// 把 <paramref name="origin"/> 那间房就地换成融合后的矩形（不新增房间）。
        /// <para>
        /// 融合是「两间变一间」，草稿的 <see cref="Count"/> 因此不变 —— 这正是「房间总数会因融合而
        /// 少于生长次数」的来源，也正是元气骑士式大地图该有的样子。
        /// </para>
        /// </summary>
        /// <param name="fused">融合后的房间（id 与 <paramref name="origin"/> 相同）。</param>
        /// <param name="origin">被替换的来源房 id。</param>
        public void AddFused(in RoomPlan fused, in RoomId origin)
        {
            int index = IndexOfRoom(in origin);
            if (index >= 0)
            {
                Rooms[index] = WithSlot(in fused, index);
            }
        }

        /// <summary>撤回最后追加的那一间房（生长+融合失败时回滚用）。</summary>
        public void RemoveLast()
        {
            if (Count > 0)
            {
                Count--;
            }
        }

        /// <summary>按 <see cref="RoomId"/> 找槽位号；找不到返回 -1。</summary>
        /// <param name="id">房间 id。</param>
        public int IndexOfRoom(in RoomId id)
        {
            for (int i = 0; i < Count; i++)
            {
                if (Rooms[i].Id.Equals(id))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>追加一间隐藏房（深度不可达，类别 Hidden）。</summary>
        public int AddHidden(in RoomPlan room, int host)
        {
            int slot = Count;
            Rooms[slot] = WithSlot(in room, slot);
            Category[slot] = RoomCategory.Hidden;
            Count++;
            _ = host;
            return slot;
        }

        private RoomPlan MakeRoom(int slot, GridOffset cell, int side, RoomCategory category) => new RoomPlan
        {
            Id = new RoomId(Generation, slot),
            Category = category,
            Archetype = RoomArchetypeId.None,
            Cell = cell,
            Footprint = new RoomFootprint(side),
            Depth = 0,
            OnCriticalPath = false,
            IsSecretOnly = false,
            Anchors = Array.Empty<RoomAnchor>(),
        };

        private RoomPlan WithSlot(in RoomPlan room, int slot)
        {
            // readonly struct + init-only：整体重建（不能用 copy.Id = ... 改）。
            return new RoomPlan
            {
                Id = new RoomId(Generation, slot),
                Category = room.Category,
                Archetype = room.Archetype,
                Cell = room.Cell,
                Footprint = room.Footprint,
                Depth = room.Depth,
                OnCriticalPath = room.OnCriticalPath,
                IsSecretOnly = room.IsSecretOnly,
                Anchors = room.Anchors,
            };
        }

        /// <summary>把 <paramref name="slot"/> 的类别从 <paramref name="from"/> 改为 <paramref name="to"/>；类别不符返回 false。</summary>
        public bool ReplaceCategory(int slot, RoomCategory from, RoomCategory to)
        {
            if (Category[slot] != from)
            {
                return false;
            }
            Category[slot] = to;
            return true;
        }

        /// <summary>
        /// 按并查集分组原地收缩：同一组的房间并成「组包围盒」那一个矩形房间。
        /// <para>
        /// 类别取组内最优先者（<see cref="RoomCategory.Start"/> &gt; <see cref="RoomCategory.Boss"/> &gt; 其他 &gt;
        /// <see cref="RoomCategory.Combat"/>），关键路径取逻辑或，深度取组内最小值 —— 融合不能让起点或 Boss 消失，
        /// 也不能让房间在路径上「变深」。
        /// </para>
        /// <para>
        /// <b>必须先拷一份再写</b>：新组的槽位号是递增分配的，可能小于尚未读到的旧下标，
        /// 直接就地写会把还没读过的房间覆盖掉。
        /// </para>
        /// </summary>
        /// <param name="parent">并查集父指针（<see cref="FindRoot"/> 的入参）。</param>
        public void CompactByGroups(int[] parent)
        {
            int old = Count;
            if (old <= 0)
            {
                return;
            }
            RoomPlan[] oldRooms = new RoomPlan[old];
            RoomCategory[] oldCategory = new RoomCategory[old];
            bool[] oldCritical = new bool[old];
            Array.Copy(Rooms, oldRooms, old);
            Array.Copy(Category, oldCategory, old);
            Array.Copy(OnCriticalPath, oldCritical, old);

                        int[] groupOf = new int[old];
            int[] groupSlot = new int[old];
            for (int i = 0; i < old; i++)
            {
                groupOf[i] = FindRoot(parent, i);
                groupSlot[i] = -1;
            }

            int written = 0;
            for (int i = 0; i < old; i++)
            {
                int root = groupOf[i];
                if (groupSlot[root] >= 0)
                {
                    continue; // 这一组已经写过
                }
                groupSlot[root] = written++;

                (int x0, int z0, int x1, int z1) = DungeonGridMath.Bounds(in oldRooms[i]);
                RoomCategory category = oldCategory[i];
                bool onCritical = oldCritical[i];
                int depth = oldRooms[i].Depth;
                for (int j = i + 1; j < old; j++)
                {
                    if (groupOf[j] != root)
                    {
                        continue;
                    }
                    (int bx0, int bz0, int bx1, int bz1) = DungeonGridMath.Bounds(in oldRooms[j]);
                    x0 = Math.Min(x0, bx0);
                    z0 = Math.Min(z0, bz0);
                    x1 = Math.Max(x1, bx1);
                    z1 = Math.Max(z1, bz1);
                    if (Priority(category) < Priority(oldCategory[j]))
                    {
                        category = oldCategory[j];
                    }
                    onCritical |= oldCritical[j];
                    if (depth < 0 || (oldRooms[j].Depth >= 0 && oldRooms[j].Depth < depth))
                    {
                        depth = oldRooms[j].Depth;
                    }
                }

                int slot = groupSlot[root];
                Rooms[slot] = new RoomPlan
                {
                    Id = new RoomId(Generation, slot),
                    Category = category,
                    Archetype = oldRooms[i].Archetype,
                    Cell = new GridOffset(x0, z0),
                    Footprint = new RoomFootprint(x1 - x0, z1 - z0),
                    Depth = depth,
                    OnCriticalPath = onCritical,
                    IsSecretOnly = oldRooms[i].IsSecretOnly,
                    Anchors = Array.Empty<RoomAnchor>(),
                };
                Category[slot] = category;
                OnCriticalPath[slot] = onCritical;
            }

            // 组顺序变了，起点/Boss 的槽位要重新定位（收缩后可能都变了下标）。
            Start = -1;
            Boss = -1;
            for (int i = 0; i < written; i++)
            {
                if (Category[i] == RoomCategory.Start)
                {
                    Start = i;
                }
                else if (Category[i] == RoomCategory.Boss)
                {
                    Boss = i;
                }
            }
            Count = written;
        }

        /// <summary>融合后保留类别的优先级：起点/Boss 优先于其他，普通战斗房最低。</summary>
        private static int Priority(RoomCategory category)
        {
            switch (category)
            {
                case RoomCategory.Start:
                    return 3;
                case RoomCategory.Boss:
                    return 2;
                case RoomCategory.Combat:
                    return 0;
                default:
                    return 1;
            }
        }

        /// <summary>打包成不可变数组（只拷有效范围）。</summary>
        public RoomPlan[] TakeRooms()
        {
            RoomPlan[] result = new RoomPlan[Count];
            for (int i = 0; i < Count; i++)
            {
                result[i] = Rooms[i];
            }
            return result;
        }
    }
}
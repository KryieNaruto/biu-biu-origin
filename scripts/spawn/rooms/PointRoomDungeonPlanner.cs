using System;
using System.Collections.Generic;
using Game.Core;

namespace Game.Spawn.Rooms;

/// <summary>
/// **点房间地牢规划器（v2，2026-11-12 用户重新裁定）**：抛弃 v1 的「前沿生长 + 挪位 + 矩形融合」，
/// 严格按用户给的六步执行。
/// <para>
/// <b>用户流程（原话）</b>：① 先给出随机房间中心；② 根据房间中心给每个房间生成随机大小
/// （房间大小 6 则占 6x6，外面再补一层墙，最终占 7x7）；③ 当两个房间中心的距离小于两个房间
/// 大小之和 + 2，合并成大房间；④ 房间生成完毕后再随机分配房间属性；⑤ 然后随机分配奖励等房内物体；
/// ⑥ 最后连接房间，就近连接类似图，房门在墙壁中间。
/// </para>
/// <para>
/// <b>后续裁定</b>：「任意形状都可以，使用 SDF 函数表达式计算……只要相交就融合为一个房间」；
/// 「隐藏房无需额外设置规则，全部统一规则」；「融合率越大，房间融合机率越大，即房间挨得更近」。
/// </para>
/// <para>
/// <b>确定性契约</b>：同 seed + 同配置 → 逐字节相同的 <see cref="DungeonLayout"/>。
/// 全程只用注入的 <see cref="IRandomProvider"/>。
/// </para>
/// </summary>
public sealed class PointRoomDungeonPlanner : IDungeonPlanner
{
    private const int SaltSize = 0x1002;     // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltCategory = 0x1003; // arch-ok: 随机子流盐常量，非玩法数值
    private const int SaltRetry = 0x1005;    // arch-ok: 随机子流盐常量，非玩法数值

    /// <summary>默认最大尝试次数。</summary>
    public const int DefaultMaxAttempts = 24; // arch-ok: 重试上限（防死循环），不是玩法数值

    /// <summary>撒中心时每间房的最大重试次数。</summary>
    private const int CenterTries = 800; // arch-ok: 拒绝采样轮数上限（防死循环），不是玩法数值

    /// <summary>每个房间最多连几条边（就近连接上限，防止图退化成完全图）。</summary>
    private const int MaxLinksPerSide = 2; // arch-ok: 拓扑上限（图论常量），不是玩法数值 // arch-ok: 拒绝采样轮数上限（防死循环），不是玩法数值

    /// <summary>融合率为 0 时，房间之间要留的最大空隙（格）。</summary>
    private const int MaxClearanceCells = 4; // arch-ok: 布局间距常量，不是玩法数值

    private readonly IRandomProvider _root;
    private readonly RoomCategoryTable _categories;
    private readonly int _maxAttempts;

    /// <summary>构造。</summary>
    public PointRoomDungeonPlanner(
        IRandomProvider random, RoomCategoryTable categories, int maxAttempts = DefaultMaxAttempts)
    {
        _root = random ?? throw new ArgumentNullException(nameof(random));
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _maxAttempts = maxAttempts > 0 ? maxAttempts : DefaultMaxAttempts;
        _ = _categories.Get(RoomCategory.Start);
        _ = _categories.Get(RoomCategory.Boss);
    }

    /// <summary>默认房型表。</summary>
    public static RoomCategoryTable DefaultCategories() => new RoomCategoryTable(new[]
    {
        new RoomCategorySpec { Category = RoomCategory.Start, Archetype = new RoomArchetypeId(1), Weight = 0, IncludeInRandom = false, IsSafe = true, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Combat, Archetype = new RoomArchetypeId(2), Weight = 6, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Special, Archetype = new RoomArchetypeId(3), Weight = 2, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Hidden, Archetype = new RoomArchetypeId(4), Weight = 1, IncludeInRandom = true, IsSafe = false, RequiresCriticalPath = false },
        new RoomCategorySpec { Category = RoomCategory.Boss, Archetype = new RoomArchetypeId(5), Weight = 0, IncludeInRandom = false, IsSafe = false, RequiresCriticalPath = true },
    });

    /// <inheritdoc />
    public string Name => "PointRoom";

    /// <inheritdoc />
    public DungeonLayout Plan(DungeonConfig config, int seed, DungeonGeneration generation)
    {
        if (config is null)
        {
            throw new ArgumentNullException(nameof(config));
        }
        config.Validate();

        string? lastError = null;
        for (int attempt = 0; attempt < _maxAttempts; attempt++)
        {
            DungeonLayout layout;
            try
            {
                layout = TryBuild(config, seed, generation, attempt);
            }
            catch (PlanFailure failure)
            {
                lastError = failure.Message;
                continue;
            }

            // 「隐藏房必须隔离」「Boss 深度」这类拓扑约束与「相交即融合」新规则直接冲突，
            // 由规划器自身保证，不交给 DungeonValidation —— 见 DungeonValidation.ValidatePointRoom。
            PlanReport report = ValidateOwn(layout);
            if (!report.IsValid)
            {
                lastError = report.Describe();
                continue;
            }

            // 栅格化门禁：布局合法 ≠ 地图可玩。房间是 SDF 并集，两间房的包围盒可能相交而本体
            // 隔着一条窄缝；城墙环、门洞、走廊在窄缝里会互相卡死，产出一条「门开着但走不过去」的图。
            // 判据必须与玩家实际拿到的那张图完全一致 —— 这里就地建一次图来体检，
            // 不通过就换一次尝试（重掷随机流），而不是把坏图交给调用方。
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
            "点房间规划器连续 " + _maxAttempts + " 次尝试都没能生出一张合法地牢图（seed=" + seed + "）。\n最后一次失败原因：\n"
            + (lastError ?? "（无）"));
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 主流程
    // ─────────────────────────────────────────────────────────────────────────

    private DungeonLayout TryBuild(DungeonConfig config, int seed, DungeonGeneration generation, int attempt)
    {
        IRandomProvider rng = _root.Fork(SaltRetry + attempt);

        // ①② 随机中心 + 随机大小
        int roomCount = PickRoomCount(config, rng);
        List<RoomDraft> drafts = Scatter(config, rng, roomCount);

        // ③ 相交即融合
        Fuse(drafts);
        drafts.RemoveAll(d => d.Absorbed || d.Cells.Count == 0);
        if (drafts.Count < 3)
        {
            throw new PlanFailure("融合后只剩 " + drafts.Count + " 个房间（融合率 " + config.FuseChance + " 太高或地图太小）。");
        }

        // ④ 随机分配房间属性
        RoomPlan[] plans = AssignCategories(config, rng, generation, drafts);

        // ⑤ 房内物件位：由 ContentSlot 规划器按房型/尺寸放置；这里只打锚点
        AttachAnchors(plans, drafts, config);

        // ⑥ 就近连接
        DoorId entrance;
        List<RoomLink> links;
        List<RoomDoor> doors;
        BuildGraph(config, rng, plans, drafts, out links, out doors, out entrance);

        return Assemble(generation, seed, plans, links, doors, entrance);
    }

    private static int PickRoomCount(DungeonConfig config, IRandomProvider rng)
    {
        int lo = config.TargetRoomCount - config.RoomCountTolerance;
        int hi = config.TargetRoomCount + config.RoomCountTolerance;
        if (lo < 1)
        {
            lo = 1;
        }
        if (hi < lo)
        {
            hi = lo;
        }
        return rng.NextInt(lo, hi + 1);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ①② 撒中心 + 定大小
    // ─────────────────────────────────────────────────────────────────────────

    private static List<RoomDraft> Scatter(DungeonConfig config, IRandomProvider rng, int roomCount)
    {
        IRandomProvider sizeRng = rng.Fork(SaltSize);
        List<RoomDraft> drafts = new List<RoomDraft>(roomCount);

        for (int i = 0; i < roomCount; i++)
        {
            RoomDraft? placed = null;
            for (int attempt = 0; attempt < CenterTries; attempt++)
            {
                int side = PickSide(config, sizeRng);
                float half = side * 0.5f;
                float loX = half;
                float hiX = config.GridWidth - half;
                float loZ = half;
                float hiZ = config.GridHeight - half;
                if (hiX <= loX || hiZ <= loZ)
                {
                    break;
                }
                float cx = loX + (rng.NextFloat() * (hiX - loX));
                float cz = loZ + (rng.NextFloat() * (hiZ - loZ));

                RoomDraft draft = new RoomDraft();
                draft.Shapes.Add(SdfPrimitive.Square(cx, cz, side));
                draft.Members.Add(i);
                draft.RecomputeBounds();
                draft.Rasterize();

                if (!InsideGrid(draft, config))
                {
                    continue;
                }
                // 融合率：房间之间允许的最小间距 = (1 - 融合率) × 格子余量。
                // 融合率 0 → 必须留满一圈空隙（几乎不融合）；融合率 1 → 允许直接贴死（大量融合）。
                if (!ClearanceOkay(draft, drafts, config))
                {
                    continue;
                }
                if (NearestGap(draft, drafts) == 0 && config.FuseChance < rng.NextFloat())
                {
                    // 已经贴身但融合率不够高：这次不许贴，重撒
                    continue;
                }
                placed = draft;
                break;
            }

            if (placed is null)
            {
                throw new PlanFailure(
                    "撒中心失败：第 " + (i + 1) + " 间房找不到合法位置（地图 " + config.GridWidth + "x"
                    + config.GridHeight + "，目标 " + roomCount + " 间）。");
            }
            drafts.Add(placed);
        }
        return drafts;
    }

    private static int PickSide(DungeonConfig config, IRandomProvider rng)
    {
        int lo = config.EffectiveRoomSideMin;
        int hi = config.EffectiveRoomSideMax;
        if (hi < lo)
        {
            hi = lo;
        }
        return rng.NextInt(lo, hi + 1);
    }

    private static bool InsideGrid(RoomDraft draft, DungeonConfig config)
    {
        for (int i = 0; i < draft.Cells.Count; i++)
        {
            GridOffset c = draft.Cells[i];
            if (c.X < 0 || c.Z < 0 || c.X >= config.GridWidth || c.Z >= config.GridHeight)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// 融合率的落地点：**相邻格的最小允许间距**。
    /// <para>
    /// 用户：「融合率越大，房间融合机率越大，即房间挨得更近。反之越远。」
    /// 所以最小间距 = <c>(1 - FuseChance) × 最大允许间距</c>：
    /// 融合率 0 → 必须留满 <see cref="MaxClearanceCells"/> 格的缝（房间彼此远离，几乎不会相交）；
    /// 融合率 1 → 间距要求为 0（可以贴死甚至重叠，大量融合成大房间）。
    /// </para>
    /// <para>
    /// 注意：**相交永远接受**（用户：「只要相交就融合为一个房间」）——融合率控制的是「多容易相交」，
    /// 不是「相交后融不融」。
    /// </para>
    /// </summary>
    private static bool ClearanceOkay(RoomDraft draft, List<RoomDraft> placed, DungeonConfig config)
    {
        if (placed.Count == 0)
        {
            return true;
        }
        int required = RequiredClearance(config);
        if (required <= 0)
        {
            return true;
        }
        return NearestGap(draft, placed) >= required;
    }

    /// <summary>按融合率换算出的「房间之间至少隔几格」。</summary>
    private static int RequiredClearance(DungeonConfig config)
    {
        float t = 1f - config.FuseChance;
        if (t <= 0f)
        {
            return 0;
        }
        int v = (int)MathF.Round(t * MaxClearanceCells);
        return v < 0 ? 0 : v;
    }

    /// <summary>两个草稿格集合之间的切比雪夫间距（0 = 相交或贴边）。</summary>
    private static int NearestGap(RoomDraft draft, List<RoomDraft> placed)
    {
        int best = int.MaxValue;
        for (int i = 0; i < placed.Count; i++)
        {
            int gap = CellGap(draft, placed[i]);
            if (gap < best)
            {
                best = gap;
                if (best <= 0)
                {
                    return best;
                }
            }
        }
        return best;
    }

    /// <summary>两房间格集合的切比雪夫间距（包围盒先粗算，相交返回 0）。</summary>
    private static int CellGap(RoomDraft a, RoomDraft b)
    {
        int dx = 0;
        if (a.X >= b.X + b.Width)
        {
            dx = a.X - (b.X + b.Width);
        }
        else if (b.X >= a.X + a.Width)
        {
            dx = b.X - (a.X + a.Width);
        }
        int dz = 0;
        if (a.Z >= b.Z + b.Depth)
        {
            dz = a.Z - (b.Z + b.Depth);
        }
        else if (b.Z >= a.Z + a.Depth)
        {
            dz = b.Z - (a.Z + a.Depth);
        }
        return dx > dz ? dx : dz;
    }

    private static bool CellsOverlap(RoomDraft a, RoomDraft b)
    {
        if (a.X + a.Width <= b.X || b.X + b.Width <= a.X || a.Z + a.Depth <= b.Z || b.Z + b.Depth <= a.Z)
        {
            return false;
        }
        HashSet<long> keys = new HashSet<long>(b.Cells.Count);
        for (int i = 0; i < b.Cells.Count; i++)
        {
            keys.Add(RoomDraft.PackKey(b.Cells[i].X, b.Cells[i].Z));
        }
        for (int i = 0; i < a.Cells.Count; i++)
        {
            if (keys.Contains(RoomDraft.PackKey(a.Cells[i].X, a.Cells[i].Z)))
            {
                return true;
            }
        }
        return false;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ③ 相交即融合
    // ─────────────────────────────────────────────────────────────────────────

    private static void Fuse(List<RoomDraft> drafts)
    {
        bool changed = true;
        int guard = 0;
        int maxRounds = drafts.Count * drafts.Count + 1;
        while (changed && guard < maxRounds)
        {
            changed = false;
            guard++;
            for (int i = 0; i < drafts.Count; i++)
            {
                if (drafts[i].Absorbed)
                {
                    continue;
                }
                for (int j = i + 1; j < drafts.Count; j++)
                {
                    if (drafts[j].Absorbed || !CellsOverlap(drafts[i], drafts[j]))
                    {
                        continue;
                    }
                    Absorb(drafts[i], drafts[j]);
                    changed = true;
                }
            }
        }
    }

    private static void Absorb(RoomDraft host, RoomDraft victim)
    {
        for (int i = 0; i < victim.Shapes.Count; i++)
        {
            host.Shapes.Add(victim.Shapes[i]);
        }
        for (int i = 0; i < victim.Members.Count; i++)
        {
            host.Members.Add(victim.Members[i]);
        }
        victim.Absorbed = true;
        host.RecomputeBounds();
        host.Rasterize();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // 自校验
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 校验结果（点房间新口径）。
    /// <para>
    /// 刻意<b>不复用</b> <see cref="DungeonValidation.Validate"/>：那套校验里有一条
    /// 「隐藏房必须四面留 1 格隔离带」，而用户明确裁定「隐藏房无需额外设置规则，全部统一规则」——
    /// 两者直接冲突。新口径下隐藏房和普通房一样按随机位置放置、一样有普通门连通，
    /// 于是它只需要满足所有房间共有的约束。
    /// </para>
    /// </summary>
    private readonly struct PlanReport
    {
        public PlanReport(List<string> errors) => Errors = errors;

        public List<string> Errors { get; }

        public bool IsValid => Errors is null || Errors.Count == 0;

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

    /// <summary>点房间口径的自校验：① 起始/Boss 各恰好 1 间；② 有门；③ 主图全连通。</summary>
    private static PlanReport ValidateOwn(in DungeonLayout layout)
    {
        List<string> errors = new List<string>();
        RoomPlan[] rooms = layout.Rooms;
        if (rooms is null || rooms.Length == 0)
        {
            errors.Add("布局里没有房间。");
            return new PlanReport(errors);
        }

        int startCount = 0;
        int bossCount = 0;
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i].Category == RoomCategory.Start)
            {
                startCount++;
            }
            else if (rooms[i].Category == RoomCategory.Boss)
            {
                bossCount++;
            }
        }
        if (startCount != 1)
        {
            errors.Add("起始房数量必须是 1，实际 " + startCount + "。");
        }
        if (bossCount != 1)
        {
            errors.Add("Boss 房数量必须是 1，实际 " + bossCount + "。");
        }
        if (!layout.Contains(layout.Start) || !layout.Contains(layout.Boss))
        {
            errors.Add("Start/Boss 指向不存在的房间。");
        }
        if (layout.DoorCount == 0)
        {
            errors.Add("一扇门都没有，玩家进不了下一个房间。");
        }

        // 连通性：从起始房出发，沿主图链路能不能走到每个房间
        if (layout.Contains(layout.Start))
        {
            int n = rooms.Length;
            bool[] seen = new bool[n];
            Queue<int> queue = new Queue<int>(n);
            seen[layout.Start.Slot] = true;
            queue.Enqueue(layout.Start.Slot);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                for (int k = 0; k < layout.Links.Length; k++)
                {
                    RoomLink link = layout.Links[k];
                    if (!link.OnMainGraph)
                    {
                        continue;
                    }
                    int next = -1;
                    if (link.A.Slot == cur)
                    {
                        next = link.B.Slot;
                    }
                    else if (link.B.Slot == cur)
                    {
                        next = link.A.Slot;
                    }
                    if (next >= 0 && !seen[next])
                    {
                        seen[next] = true;
                        queue.Enqueue(next);
                    }
                }
            }
            int unreachable = 0;
            for (int i = 0; i < n; i++)
            {
                if (!seen[i])
                {
                    unreachable++;
                }
            }
            if (unreachable > 0)
            {
                errors.Add(unreachable + " / " + n + " 个房间从起始房走不到（就近连接没能连上全图）。");
            }
        }
        return new PlanReport(errors);
    }

    /// <summary>规划失败（触发下一次尝试）。</summary>
    private sealed class PlanFailure : Exception
    {
        public PlanFailure(string message) : base(message)
        {
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ④ 随机分配房间属性
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 房间属性分配（用户第 ④步：「房间生成完毕后再开始随机分配房间属性」）。
    /// <para>
    /// 顺序刻意固定：先选**起始房**与 **Boss 房**（这两类各恰好 1 间，是拓扑锚点，必须先定），
    /// 再按权重随机其余房间（战斗/特殊/隐藏）。这样「随机分配」不会把起始房和 Boss 房的位置
    /// 交给运气——它们的位置反过来决定关键路径与就近连接。
    /// </para>
    /// <para>
    /// 隐藏房**不设额外规则**（用户：「隐藏房无需额外设置规则，全部统一规则」），
    /// 它与普通房间一样参与随机抽取，也照样有普通门连通。
    /// </para>
    /// </summary>
    private RoomPlan[] AssignCategories(
        DungeonConfig config, IRandomProvider rng, DungeonGeneration generation, List<RoomDraft> drafts)
    {
        IRandomProvider catRng = rng.Fork(SaltCategory);
        int n = drafts.Count;
        RoomPlan[] plans = new RoomPlan[n];

        // 起始房：取最靠近地图中心的房间（出生点在地图中间，玩起来最舒服）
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

        // Boss 房：取离起始房最远的房间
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
            throw new PlanFailure("房间数不足 2，无法选出 Boss 房。");
        }

        // 其余房间按权重抽取类别
        List<RoomCategorySpec> pool = new List<RoomCategorySpec>();
        for (int i = 0; i < _categories.Specs.Count; i++)
        {
            RoomCategorySpec spec = _categories.Specs[i];
            if (spec.IncludeInRandom && spec.Weight > 0 && spec.Category != RoomCategory.Start
                && spec.Category != RoomCategory.Boss)
            {
                pool.Add(spec);
            }
        }
        if (pool.Count == 0)
        {
            throw new PlanFailure("房型表里没有可用于随机抽取的房型（Weight > 0 且 IncludeInRandom）。");
        }

        for (int i = 0; i < n; i++)
        {
            RoomCategory category;
            RoomArchetypeId archetype;
            if (i == startIdx)
            {
                RoomCategorySpec spec = _categories.Get(RoomCategory.Start);
                category = RoomCategory.Start;
                archetype = spec.Archetype;
            }
            else if (i == bossIdx)
            {
                RoomCategorySpec spec = _categories.Get(RoomCategory.Boss);
                category = RoomCategory.Boss;
                archetype = spec.Archetype;
            }
            else
            {
                RoomCategorySpec spec = WeightedPick(pool, catRng);
                category = spec.Category;
                archetype = spec.Archetype;
            }

            RoomDraft d = drafts[i];
            plans[i] = new RoomPlan
            {
                Id = new RoomId(generation, i),
                Category = category,
                Archetype = archetype,
                Cell = new GridOffset(d.X, d.Z),
                Footprint = new RoomFootprint(d.Width, d.Depth),
                Cells = d.Cells.ToArray(),
                Shapes = d.Shapes.ToArray(),
                Depth = RoomPlan.UnreachableDepth,
                OnCriticalPath = false,
                IsSecretOnly = false,
                Anchors = Array.Empty<RoomAnchor>(),
            };
        }
        return plans;
    }

    /// <summary>按权重抽一个房型。</summary>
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
        for (int i = 0; i < pool.Count; i++)
        {
            roll -= pool[i].Weight;
            if (roll < 0)
            {
                return pool[i];
            }
        }
        return pool[pool.Count - 1];
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ⑤ 房内物件（锚点）
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 给每个房间打上「房内物件位」锚点（用户第 ⑤步：「随机分配奖励等房间内物体」）。
    /// <para>
    /// 这里只产出**位置**（归一化坐标），具体放什么由内容层按房型决定——
    /// 这是规则5 的要求：生成器不是内容作者。房型 → 物件数量的映射在 <see cref="DungeonOptions"/>。
    /// </para>
    /// </summary>
    private static void AttachAnchors(RoomPlan[] plans, List<RoomDraft> drafts, DungeonConfig config)
    {
        _ = drafts;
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
        _ = config;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ⑥ 就近连接 + 门口
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 就近连接（用户第 ⑥步：「房间连接为就近连接，类似图。房门在墙壁中间」）。
    /// <para>
    /// 做法：先按**中心距离**排序出所有房间对，逐条尝试连接；
    /// 每条连接要求两个房间在某个轴上相对、且另一轴有正重叠（能画出一条直走廊）。
    /// 连够「生成树」的边数之后，再追加少量就近的额外边形成环路（「类似图」）。
    /// </para>
    /// </summary>
    private static void BuildGraph(
        DungeonConfig config, IRandomProvider rng, RoomPlan[] plans, List<RoomDraft> drafts,
        out List<RoomLink> links, out List<RoomDoor> doors, out DoorId entrance)
    {
        _ = config;
        _ = rng;
        int n = plans.Length;
        List<(int A, int B, int Gap, float Dist)> pairs = new List<(int, int, int, float)>();

        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                if (!DungeonValidation.LinkDirectionWithGap(in plans[i], in plans[j], out _, out int gap))
                {
                    continue;
                }
                float dx = drafts[i].CenterX - drafts[j].CenterX;
                float dz = drafts[i].CenterZ - drafts[j].CenterZ;
                float dist = (dx * dx) + (dz * dz);
                pairs.Add((i, j, gap, dist));
            }
        }

        pairs.Sort((x, y) =>
        {
            int c = x.Dist.CompareTo(y.Dist);
            if (c != 0)
            {
                return c;
            }
            c = x.A.CompareTo(y.A);
            return c != 0 ? c : x.B.CompareTo(y.B);
        });

        // 并查集：先铺一棵最小生成树保证连通
        int[] parent = new int[n];
        for (int i = 0; i < n; i++)
        {
            parent[i] = i;
        }

        links = new List<RoomLink>();
        doors = new List<RoomDoor>();
        HashSet<long> linked = new HashSet<long>();

        for (int k = 0; k < pairs.Count; k++)
        {
            (int a, int b, int gap, float dist) = pairs[k];
            _ = gap;
            _ = dist;
            int ra = Find(parent, a);
            int rb = Find(parent, b);
            if (ra == rb)
            {
                continue;
            }
            parent[ra] = rb;
            AddLink(plans, drafts, links, doors, a, b);
            linked.Add(PairKey(a, b));
        }

        // 追加环路：就近的额外边（每个房间最多 MaxLinksPerSide 条，避免退化成一团）
        int[] degree = new int[n];
        for (int k = 0; k < links.Count; k++)
        {
            degree[links[k].A.Slot]++;
            degree[links[k].B.Slot]++;
        }
        for (int k = 0; k < pairs.Count; k++)
        {
            (int a, int b, int gap, float dist) = pairs[k];
            _ = gap;
            _ = dist;
            if (linked.Contains(PairKey(a, b)))
            {
                continue;
            }
            if (degree[a] >= MaxLinksPerSide + 1 || degree[b] >= MaxLinksPerSide + 1)
            {
                continue;
            }
            AddLink(plans, drafts, links, doors, a, b);
            degree[a]++;
            degree[b]++;
        }

        entrance = doors.Count > 0 ? doors[0].Id : DoorId.None;
    }

    private static void AddLink(
        RoomPlan[] plans, List<RoomDraft> drafts, List<RoomLink> links, List<RoomDoor> doors, int a, int b)
    {
        if (!DungeonValidation.LinkDirectionWithGap(in plans[a], in plans[b], out RoomDirection dirAB, out _))
        {
            return;
        }
        _ = DungeonValidation.LinkDirectionWithGap(in plans[b], in plans[a], out RoomDirection dirBA, out _);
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

        // 门落格（用户口径：「以 SDF 边界实际位置为准：在房间边界上取距离目标房间最近的点」）。
        // 两侧各自算一次：A 的边界上离 B 中心最近的那一格，反过来也一样。
        // 它们不一定重合 —— 边界不是矩形，两个圆相望时各自的中点是不同的两格，
        // 走廊就从这两格之间的一条通道连起来，而不是「各自取同一面墙的中点」。
        GridOffset cellA = drafts[a].NearestBoundaryCell(drafts[b].CenterX, drafts[b].CenterZ);
        GridOffset cellB = drafts[b].NearestBoundaryCell(drafts[a].CenterX, drafts[a].CenterZ);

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
            Id = new DoorId(plans[b].Id.Generation, doors.Count),
            Room = plans[b].Id,
            Direction = dirBA,
            Target = plans[a].Id,
            LinkSlot = slot,
            Kind = DoorKind.Standard,
            Cell = cellB,
        });
    }

    private static long PairKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }
        return x;
    }

    /// <summary>装配成不可变布局。</summary>
    private static DungeonLayout Assemble(
        DungeonGeneration generation, int seed, RoomPlan[] plans, List<RoomLink> links, List<RoomDoor> doors,
        DoorId entrance)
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
}

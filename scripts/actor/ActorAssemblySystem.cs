using System;
using System.Collections.Generic;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Skills;

namespace Game.Actor;

/// <summary>
/// 角色生成请求（**命令载荷**，值类型）：任何系统都能投递，由 <see cref="ActorAssemblySystem"/> 消费。
/// <para>
/// 为什么是队列而不是直接 <c>World.Create</c>：生成源（刷怪/AI 召唤/重生）可能在 chunk 遍历中被调用，
/// 结构化变更必须留到帧边界（J5）。队列就是这条「留到帧边界」的通道。
/// </para>
/// </summary>
public readonly struct ActorSpawnRequest
{
    /// <summary>「没有该包」哨兵。</summary>
    public const int NoPackage = -1;

    /// <summary>角色定义槽位号（由 <see cref="ActorDefinitionRegistry.SlotOf"/> 解析得到）。</summary>
    public readonly int DefinitionSlot;

    /// <summary>生成位置。</summary>
    public readonly System.Numerics.Vector3 Position;

    /// <summary>阵营覆盖（<c>null</c> = 用定义的默认阵营；夺舍/召唤用这个改阵营）。</summary>
    public readonly TeamId? TeamOverride;

    /// <summary>控制方案覆盖（<c>null</c> = 用定义的默认值；夺舍后玩家控制怪物就填这里）。</summary>
    public readonly ControlScheme? ControlOverride;

    /// <summary>
    /// 武器数值覆盖（<c>null</c> = 用注入的 <see cref="IWeaponStatsSource"/> 按定义查表）。
    /// <para>
    /// <b>为什么武器数值要走"生成请求"这条路提供</b>：武器来自数据表（<c>scripts/data/</c>），
    /// 而装配系统与 <see cref="WeaponStats"/> 组件活在 <c>scripts/actor/</c>（被测试工程直接编译，
    /// 不许引用 <c>Game.Data</c>）。两条路都可行：(a) 注入 reader 由数据层实现；(b) 调用方在投递请求时
    /// 把数塞进来。本字段同时支持 (b) —— 因为"这只怪拿什么枪"本来就是<u>调用方的决定</u>
    /// （刷怪表、夺舍、掉落的武器），而不是角色的固有属性。
    /// </para>
    /// </summary>
    public readonly WeaponStats? WeaponOverride;

    /// <summary>构造。</summary>
    public ActorSpawnRequest(
        int definitionSlot,
        System.Numerics.Vector3 position,
        TeamId? teamOverride = null,
        ControlScheme? controlOverride = null,
        WeaponStats? weaponOverride = null)
    {
        DefinitionSlot = definitionSlot;
        Position = position;
        TeamOverride = teamOverride;
        ControlOverride = controlOverride;
        WeaponOverride = weaponOverride;
    }
}

/// <summary>
/// 「角色定义 → 初始武器」的查询接缝（由数据层/宿主实现，装配系统消费）。
/// <para>
/// <b>为什么是接缝而不是直接引用数据表</b>：<c>scripts/actor/**</c> 被 tests 工程直接编译且不许引用
/// <c>Game.Data</c>（否则引擎/Excel 依赖会渗进纯逻辑测试）。接缝让"武器数值从哪来"成为注入项，
/// 于是同一套装配逻辑在测试里灌内存数据、在游戏里读 Excel，一行不改。
/// </para>
/// <para><b>为什么返回 <c>bool</c> 而不是可空结构</b>：<see cref="WeaponStats"/> 是 unmanaged 组件，
/// 用 <c>out</c> 避免装箱；返回值表达"这个定义是否配了武器"，让"没配武器"可以被区别对待
/// （近战小怪本来就没有枪，不该报数据错误）。</para>
/// </summary>
public interface IWeaponStatsSource
{
    /// <summary>取某个角色定义槽位对应的初始武器数值；没配武器返回 <c>false</c>。</summary>
    bool TryResolve(int definitionSlot, out WeaponStats stats);

    /// <summary>
    /// 取该角色定义当前武器的 combat 契约槽位（写进 <see cref="WeaponState.ContractSlot"/>）。
    /// <para>默认返回 <see cref="WeaponState.NoContractSlot"/>：测试桩/无内容源不需要编址；
    /// 生产实现必须给出真实槽位，否则武器触发门控查不到契约（按住左键不连发）。</para>
    /// </summary>
    int ContractSlotOf(int definitionSlot) => WeaponState.NoContractSlot;
}

/// <summary>
/// 「角色定义 → 外观与标签」的查询接缝（表现数据由宿主/数据层提供）。
/// <para>
/// <b>为什么外观和标签合成一个接缝</b>：它们都是"这个定义在数据表里长什么样"的投影
/// （外观键 + 调色板槽 + 缩放 / 装配槽位 + 变体号），来源是同一行数据，拆成两个接口只会让宿主
/// 写两遍"按槽位查表"的样板。合并后宿主实现一个类、注入一处。
/// </para>
/// <para>
/// <b>为什么是可选的</b>：纯逻辑测试（与数据无关）不需要外观；不注入时装配仍必须成功 ——
/// 只是 <see cref="ViewAppearance.VisualSlotIndex"/> 写 -1（"没有外观来源"的显式标记），
/// 让视图层能把"这只怪没有外观"和"外观键恰好是 0"区分开，而不是静默画成一个默认方块。
/// </para>
/// </summary>
public interface IActorDecorSource
{
    /// <summary>
    /// 取某个角色定义槽位的外观与标签。
    /// </summary>
    /// <param name="definitionSlot">角色定义槽位号（<see cref="ActorDefinitionRegistry.SlotOf"/> 的结果）。</param>
    /// <param name="appearance">外观（VisualKey / PaletteSlot / Scale；VisualSlotIndex 由装配系统填定义槽位号）。</param>
    /// <param name="tag">标签（AssemblySlot / VariantIndex）。</param>
    /// <returns>没有该定义的外观数据时返回 <c>false</c>（装配仍成功，外观标记为"无来源"）。</returns>
    bool TryResolve(int definitionSlot, out ViewAppearance appearance, out ActorTag tag);
}

/// <summary>
/// 生成请求队列（帧内的单向通道；主线程读写，无锁）。
/// </summary>
public sealed class ActorSpawnQueue
{
    private readonly Queue<ActorSpawnRequest> _requests = new Queue<ActorSpawnRequest>();

    /// <summary>待处理请求数。</summary>
    public int Pending => _requests.Count;

    /// <summary>投递一条生成请求。</summary>
    public void Enqueue(in ActorSpawnRequest request) => _requests.Enqueue(request);

    /// <summary>取出队首；无请求返回 false。</summary>
    public bool TryDequeue(out ActorSpawnRequest request) => _requests.TryDequeue(out request);

    /// <summary>清空（重开一局）。</summary>
    public void Clear() => _requests.Clear();
}

/// <summary>
/// 数值包槽位解析器：把 <see cref="StatPackageIds"/> 里的字符串 id 解析成组件可存的 int 槽位号。
/// <para>
/// <b>为什么单独抽一个接口</b>：定义里存的是 id（可读、可存档），组件里只能存 int（J2）。
/// 「id → 槽位号」的映射由实现方（<c>scripts/data/</c> 的仓库）决定，装配系统只消费结果；
/// 测试里可以给一个<u>不依赖 Excel</u> 的简单实现。这样「装配逻辑」与「数据加载」可以分别演进。
/// </para>
/// </summary>
public interface IStatPackageSlotResolver
{
    /// <summary>把包 id 解析成槽位号；空 id 或不存在返回 <see cref="ActorSpawnRequest.NoPackage"/>。</summary>
    int Resolve(string packageId);
}

/// <summary>
/// 默认解析器：包的存在性以 <see cref="IStatPackageRepository"/> 为准，槽位号来自 <c>id → 序号</c> 的登记表。
/// <para>
/// 为什么槽位号不复用 <see cref="ActorDefinitionRegistry"/> 的编址：那是「角色定义」的地址空间，
/// 与「数值包」是两个集合，混用会让同一个 id 在不同表里拿到不同号，且将来删除一条数据就会错位。
/// </para>
/// </summary>
public sealed class RepositoryPackageSlotResolver : IStatPackageSlotResolver
{
    private readonly IStatPackageRepository _packages;
    private readonly Dictionary<string, int> _slots = new Dictionary<string, int>(StringComparer.Ordinal);
    private int _next;

    /// <summary>构造。</summary>
    public RepositoryPackageSlotResolver(IStatPackageRepository packages)
    {
        _packages = packages ?? throw new ArgumentNullException(nameof(packages));
    }

    /// <inheritdoc />
    public int Resolve(string packageId)
    {
        if (string.IsNullOrEmpty(packageId))
        {
            return ActorSpawnRequest.NoPackage;
        }
        if (_slots.TryGetValue(packageId, out int slot))
        {
            return slot;
        }
        if (!_packages.TryGet(packageId, out IReadOnlyStatView _))
        {
            return ActorSpawnRequest.NoPackage;
        }
        // 首次见到即登记：槽位号单调递增且进程内稳定（不因查询顺序变化而变）。
        slot = _next++;
        _slots.Add(packageId, slot);
        return slot;
    }
}

/// <summary>
/// 角色装配系统（PreUpdate）：读取本帧投递的 <see cref="ActorSpawnRequest"/>，按定义把实体<u>组合</u>出来。
/// <para>
/// <b>这就是「角色必须符合 ECS 组合思想，能组合数值与技能包」的落地点</b>：
/// 一个角色实体 = <c>[Transform3, Team, Health, Mana, Hurtbox, ActorIdentity, SkillState, ActorIntent]</c>
/// 这组组件的组合，<u>没有任何「Player」或「Monster」类</u>。
/// 「怪物和角色同源，区分阵营」= 采用相同的这一组组件，<see cref="ActorIdentity.Team"/> 取不同值；
/// 血量/护甲/技能差异全部通过 <see cref="StatPackageIds"/> 与 <see cref="SkillLoadout"/> 的**组合**表达。
/// </para>
/// <para>
/// <b>为什么装配是系统而不是构造器</b>：生成请求来自刷怪、重生、夺舍、关卡加载等多个来源，
/// 它们都能<u>投递一条命令</u>而不必知道装配细节（规则7：新增一种角色 = Excel 一行，0 个系统文件改动）。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.PreUpdate)]
public sealed class ActorAssemblySystem : SystemBase
{
    private readonly ActorDefinitionRegistry _definitions;
    private readonly SkillLoadoutRegistry _loadouts;
    private readonly IStatPackageRepository _packages;
    private readonly IStatPackageSlotResolver _slots;
    private readonly ActorSpawnQueue _queue;

    /// <summary>
    /// 能力装配器（**唯一造实体入口**，ARCH §26.3）。延迟到 <see cref="OnInitialize"/> 建：
    /// 它需要一个 <see cref="World"/>，而世界是在系统被挂进管线之后才注入的。
    /// </summary>
    private CapabilityAssembler? _assembler;

    /// <summary>
    /// 出生帧意图源（可选）：生成时给新实体补一次意图，避免"按着键生成的实体在出生帧不响应"。
    /// <c>null</c> = 不补（纯逻辑测试或没有输入层的场景），下一帧起由意图系统正常采集。
    /// </summary>
    private readonly ActorIntentSystem? _intentSource;

    /// <summary>
    /// 武器数值来源（可选）：<c>null</c> = 这个构建里"角色不带枪"（只有生成请求显式给了
    /// <see cref="ActorSpawnRequest.WeaponOverride"/> 才会写 <see cref="WeaponStats"/>）。
    /// </summary>
    private readonly IWeaponStatsSource? _weapons;

    /// <summary>
    /// 外观/标签来源（可选）。<c>null</c> = 没接外观源：外观字段走兜底（<see cref="ViewAppearance.VisualSlotIndex"/>
    /// 仍写定义槽位号，保证角色看得见），而不是 <see cref="NoVisualSource"/>。
    /// </summary>
    private readonly IActorDecorSource? _decor;

    /// <summary>「缺武器来源」的警告是否已打过（只打一次：每帧刷屏会把真正的日志淹没）。</summary>
    private bool _weaponSourceWarned;

    /// <summary>本次执行装配成功的实体数。</summary>
    public int Assembled { get; private set; }

    /// <summary>本次执行因定义/数值包缺失而跳过的实体数（数据错误计数，正常应恒为 0）。</summary>
    public int Skipped { get; private set; }

    /// <summary>
    /// 装配出的实体里"没有任何武器来源"的累计次数（&gt; 0 且宿主本该有枪 → 说明忘了注入
    /// <see cref="IWeaponStatsSource"/>，表现会是"按左键没反应"）。
    /// </summary>
    public int WeaponSourceMissingCount { get; private set; }

    private readonly List<Entity> _lastAssembled = new List<Entity>();

    /// <summary>
    /// "不画"的显式标记：<see cref="ViewAppearance.VisualSlotIndex"/> 取此值表示该实体没有可见外观
    /// （纯逻辑实体、隐藏的碰撞体等）。
    /// <para>
    /// <b>装配路径不会写它</b>：即使没注入 <see cref="IActorDecorSource"/>，装配也会用定义槽位号兜底，
    /// 因为"没配外观来源"是宿主的配置问题，不该让玩家角色隐形。需要隐藏实体时，由调用方在装配后
    /// 自己 <c>World.Set</c> 覆盖成这个值。
    /// </para>
    /// </summary>
    public const int NoVisualSource = -1;

    /// <summary>
    /// 本帧新建的实体句柄（含世代号，可直接用于 <c>World.Get/Set</c>）。
    /// <para>为什么系统要把它公开：生成之后几乎总要紧接一件事 —— 视图层要建节点、AI 要认领、HUD 要挂血条。
    /// 让它们从"生成事件"里拿句柄，比让它们自己遍历全世界找"刚出现的那个"要可靠得多。</para>
    /// </summary>
    public IReadOnlyList<Entity> LastAssembled => _lastAssembled;

    /// <summary>构造：依赖全部注入，便于裸测。</summary>
    public ActorAssemblySystem(
        ActorDefinitionRegistry definitions,
        SkillLoadoutRegistry loadouts,
        IStatPackageRepository packages,
        IStatPackageSlotResolver slots,
        ActorSpawnQueue queue,
        ActorIntentSystem? intentSource = null,
        IWeaponStatsSource? weapons = null,
        IActorDecorSource? decor = null)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _loadouts = loadouts ?? throw new ArgumentNullException(nameof(loadouts));
        _packages = packages ?? throw new ArgumentNullException(nameof(packages));
        _slots = slots ?? throw new ArgumentNullException(nameof(slots));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _intentSource = intentSource;
        _weapons = weapons;
        _decor = decor;
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        // 懒初始化：装配器需要目标世界，而世界在系统挂进管线之后才注入（构造期还没有）。
        _assembler ??= new CapabilityAssembler(World);
        Assembled = 0;
        Skipped = 0;
        _lastAssembled.Clear();
        while (_queue.TryDequeue(out ActorSpawnRequest request))
        {
            Entity entity = Assemble(in request);
            // 用 Entity.None 作"失败"哨兵：它的 Index 是 NoneIndex，World.None 永远不会被真的创建出来。
            if (!Entity.None.Equals(entity))
            {
                Assembled++;
                _lastAssembled.Add(entity);
            }
            else
            {
                Skipped++;
            }
        }
    }

    /// <summary>
    /// 装配一个角色实体。返回 false 表示数据不完整（定义/Base 数值包缺失）。
    /// <para>结构化变更（<c>World.Create</c> / <c>Set</c>）发生在帧边界的主线程，不在遍历中途（J5）。</para>
    /// </summary>
    private Entity Assemble(in ActorSpawnRequest request)
    {
        ActorDefinition? def = _definitions.Get(request.DefinitionSlot);
        if (def is null)
        {
            return Entity.None;
        }

        StatPackageIds ids = def.StatPackageIds;
        int baseSlot = _slots.Resolve(ids.Base);
        if (baseSlot < 0)
        {
            // Base 层缺失 = 没有血量/速度，属于数据错误；不生成半成品实体。
            return Entity.None;
        }

        IReadOnlyStatView stats = _packages.Compose(ids);
        float hpMax = stats.Get(StatId.HpMax);
        float manaMax = stats.Get(StatId.ManaMax);
        TeamId team = request.TeamOverride ?? def.DefaultTeam;

        // ── 武器：生成请求优先（刷怪表/掉落/夺舍当场指定），否则按定义查表 ──
        // 有枪的角色多一整套"开火"能力（Firers + MuzzleLaunch），没有枪的只有 Actor 组合位。
        // 这样"有没有武器"由**能力位**表达，而不是先造一个无枪实体再 Set 补组件（那是 6~7 次原型迁移）。
        WeaponStats weapon = default;
        bool hasWeapon = request.WeaponOverride.HasValue
            || (_weapons is not null && _weapons.TryResolve(request.DefinitionSlot, out weapon));
        if (request.WeaponOverride.HasValue)
        {
            weapon = request.WeaponOverride.Value;
        }
        if (!hasWeapon && !_weaponSourceWarned)
        {
            // 没有任何武器来源 = 这个构建里"角色不带枪"。不是错误（近战小怪本来就没有枪），
            // 但**必须让宿主知道**：否则表现是"左键没反应"，而原因藏在"忘了注入 IWeaponStatsSource"里。
            _weaponSourceWarned = true;
            WeaponSourceMissingCount++;
        }

        // ★ 2026-11-11（ARCH §26.11 第 6 步）：组件集合不再手写，交给唯一工厂入口。
        //   搬迁前这里是第二份"角色长什么样"的清单（13 件），而 ContentSpawner 另有一份 6 件的 ——
        //   同一概念两套组件集合（红线 11），症状是"子弹射出的怪物没有 Health，打上去不掉血"。
        //   现在两条造人路径都只填 SpawnInit，组件集合由 CapabilitySets 唯一决定。
        Capability capabilities = CapacityOf(hasWeapon);
        SpawnInit init = BuildInit(in request, def, ids, stats, team, hpMax, manaMax, baseSlot, in weapon, hasWeapon);
        CapabilityAssembler assembler = _assembler!;
        if (!assembler.TrySpawn(capabilities, in init, SpawnReason.Placed, out Entity entity))
        {
            // 能力组合不支持 ⇒ 装配器已计数并写明原因；不生成半成品实体。
            return Entity.None;
        }
        return entity;
    }

    /// <summary>
    /// 角色的能力组合：<see cref="Capability.Actor"/> 打底，"有没有枪"决定是否追加开火与枪口。
    /// <para>
    /// 为什么不做成"有枪就多一整套武器能力"以外的分支：<c>Actor | Firers | MuzzleLaunch</c> 的并集
    /// 自动包含了角色的全部原子位（见 <c>Capability.Actor</c> 的定义），所以不需要第三套组件集合。
    /// </para>
    /// </summary>
    private static Capability CapacityOf(bool hasWeapon) =>
        hasWeapon ? Capability.Actor | Capability.Firers | Capability.MuzzleLaunch : Capability.Actor;

    /// <summary>
    /// 把角色定义与武器行填成一次创建的初值（每个组件一个字段，缺省值取显式哨兵）。
    /// </summary>
    private SpawnInit BuildInit(
        in ActorSpawnRequest request,
        ActorDefinition def,
        in StatPackageIds ids,
        IReadOnlyStatView stats,
        TeamId team,
        float hpMax,
        float manaMax,
        int baseSlot,
        in WeaponStats weapon,
        bool hasWeapon)
    {
        ControlScheme control = request.ControlOverride ?? def.Control;

        SpawnInit init = SpawnInit.At(request.Position, team);
        init.Velocity = new Velocity();
        init.Move = new MoveIntent();
        init.Mana = new Mana { Current = manaMax, Max = manaMax };

        // 瞄准初始"朝 +Z、无目标"：方向给一个合法的单位向量而不是零向量
        // （零向量在"归一化朝向"的代码里没有意义，而 +Z 是模型的默认前方）。
        init.Aim = new AimTarget
        {
            Point = request.Position + System.Numerics.Vector3.UnitZ,
            Direction = System.Numerics.Vector3.UnitZ,
            HasTarget = false,
        };

        // 外观与标签：来自注入的接缝（数据行 → VisualKey/调色板/缩放 + 装配槽位/变体号）。
        ViewAppearance appearance = default;
        ActorTag tag = default;
        // 外观来源没注入（纯逻辑装配）或解析失败时，仍然要给出「可用的」外观引用：用定义槽位号兜底。
        // 为什么不写 NoVisualSource（-1）：视觉槽位是视图层拿外观的唯一索引，写 -1 等于「这台上没有外观」
        // —— 玩家角色会直接看不见，而这不该是「没配装饰源」的默认后果。
        bool hasDecor = _decor is not null && _decor.TryResolve(request.DefinitionSlot, out appearance, out tag);
        if (!hasDecor)
        {
            appearance.Scale = 1f; // arch-ok: 中性的"原始尺寸"填充值；真实缩放来自数据行（1 = 不缩放）
            tag.AssemblySlot = request.DefinitionSlot;
            tag.VariantIndex = request.DefinitionSlot;
        }
        // VisualSlotIndex 由装配系统统一填写：有来源与没来源都落到定义槽位号，
        // 因为"没有外观来源"和"没有外观"是两件事 —— 前者是宿主配置问题，不应该让角色隐形。
        appearance.VisualSlotIndex = request.DefinitionSlot;
        init.Appearance = appearance;
        init.Tag = tag;

        init.Health = new Health { Current = hpMax, Max = hpMax };
        init.Death = DeathResolution.Alive(Entity.None);

        init.Hurtbox = new Hurtbox { Radius = def.HitRadius, Height = def.HitHeight };

        // 受击状态：无敌帧/闪白时长/击退抵抗全部来自数值包（规则6）。
        // 不用 0 兜底 —— 0 在这三个字段上都是**合法取值**（0 秒无敌 / 不闪白 / 完整承受击退），
        // 拿它兼做"没配"就永远分不清两者（红线 15）。"没配"由**数据层校验器**在构建期拦下：
        // validate_content_xlsx.py 对 (HurtInvulnTime, HitFlashDuration, KnockbackResist) 做成组存在性检查。
        init.Incoming = new IncomingDamage
        {
            InvulnerableDuration = stats.Get(StatId.HurtInvulnTime),
            FlashDuration = stats.Get(StatId.HitFlashDuration),
            // 击退**抵抗比例**：0 = 完整承受，1 = 完全免疫（方向见 StatId.KnockbackResist 的注释）。
            // ★ 不再回退 ArmorFlat：留一条"没配就借护甲"的退路 = 给下一次踩坑留门，
            //   而且 ArmorFlat 在真表里零配置，借用的实际效果是"击退恒为 0"（功能从未生效）。
            KnockbackResistance = stats.Get(StatId.KnockbackResist),
            LastAttacker = Entity.None,
        };

        init.Identity = new ActorIdentity
        {
            Kind = def.Kind,
            Team = team,
            Control = control,
            DefinitionSlot = request.DefinitionSlot,
            BasePackageSlot = baseSlot,
            GrowthPackageSlot = _slots.Resolve(ids.Growth),
            EquipmentPackageSlot = _slots.Resolve(ids.Equipment),
            BuffPackageSlot = _slots.Resolve(ids.Buff),
            TemporaryPackageSlot = _slots.Resolve(ids.Temporary),
        };

        init.Skill = new SkillState
        {
            LoadoutSlot = _loadouts.SlotOf(def.SkillLoadoutId),
            LastFailure = SkillCastFailure.None,
            RequestedSlot = SkillSlot.None,
            RequestedHold = false,
            CastThisFrame = false,
        };

        init.Stats = new StatLayerSlots
        {
            BaseId = baseSlot,
            GrowthId = init.Identity.GrowthPackageSlot,
            EquipmentId = init.Identity.EquipmentPackageSlot,
            BuffId = init.Identity.BuffPackageSlot,
            TemporaryId = init.Identity.TemporaryPackageSlot,
        };

        // 出生帧意图：避免"按着键生成的角色出生帧不响应"。
        InputIntent birthIntent = _intentSource is null
            ? default
            : _intentSource.PollFor(control, 0);
        var actorIntent = default(ActorIntent);
        IntentRules.Apply(in birthIntent, ref actorIntent);
        init.Intent = actorIntent;

        if (hasWeapon)
        {
            // ★ ContractSlot 是 WeaponTriggerSystem 查武器契约的唯一地址；这里必须写真实槽位，
            //   否则门控永远拿不到契约 → 只认按下边沿，按住不连发（T47）。
            int contractSlot = _weapons is not null
                ? _weapons.ContractSlotOf(request.DefinitionSlot)
                : WeaponState.NoContractSlot;
            // 武器的运行时状态（冷却/弹药）与枪口参数（偏移/散布）各归其组件。
            init.Weapon = new WeaponState
            {
                ContractSlot = contractSlot,
                AmmoCurrent = 0,
                AmmoMax = WeaponState.AmmoUnlimited,
                CooldownRemaining = 0f,
                ChargeElapsed = 0f,
                TeamLayer = team,
            };
            // 武器数值快照：装配期中间产物（§26.5）。射击技能当前直接读它，所以必须在这里落地。
            // Owner 由内核在提交时写入（[Identity] 字段），这里不需要也无法预填。
            init.Muzzle = new MuzzleLaunch
            {
                Offset = System.Numerics.Vector3.Zero,
                RotationOffset = System.Numerics.Quaternion.Identity,
                SpreadDegrees = weapon.SpreadDegrees,
                ProjectileCount = weapon.PelletsPerShot > 0 ? weapon.PelletsPerShot : 1,
                Recoil = 0f,
                SpreadSeed = 0u,
            };
        }

        // Mana 不在能力集合里（它不是能力位带来的），但技能门控要读它 —— 由装配在这里补。
        // （Mana 属于"角色这条数据行的数值"，不属于"能力组合"；能力组合只决定组件形状。）
        init.Source = Entity.None;
        return init;
    }
}

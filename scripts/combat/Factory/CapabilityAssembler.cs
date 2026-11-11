using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat.Factory;

/// <summary>
/// 一次创建的初值：<b>每个组件一个字段</b>，缺省值全部取「显式无」的哨兵（ARCH §26.3②）。
/// <para>
/// <b>为什么是"预分配载体"而不是泛型参数</b>：内核只提供 ≤3 元泛型重载，而一只角色需要 12~15 个组件。
/// 把值先写进这个 struct、装配器再按能力表一次性落地，能做到
/// 「零泛型爆炸 + 零装箱 + 一次 <c>Create</c>」。
/// </para>
/// <para>
/// <b>为什么字段多到看起来很笨</b>：一个字段对应表里的一行组件，这份"笨"正是可审查性 ——
/// 「造这个实体需要哪些初值」在这一个文件里能数清楚。加一个能力位、加了新组件，这里多一个字段，
/// 编译器会逼所有调用点补值（不会出现"某个产物忘了填某个字段，于是拿到 default(0)"）。
/// </para>
/// <para>
/// <b>调用方只该填自己那几项</b>：未填的字段按"该组件不在本次能力集合里"处理；
/// 若某个被声明的组件拿到了全零初值，那是**调用方的错**（assembler 会在审计里指出是哪个字段）。
/// </para>
/// </summary>
public struct SpawnInit
{
    /// <summary>位置 / 旋转 / 缩放。<b>Scale 必须显式写 One</b>：default 是 0，会把实体缩成一个点。</summary>
    public Transform3 Transform;

    /// <summary>阵营（敌我判定）。</summary>
    public Team Team;

    /// <summary>线速度 / 角速度（仅 <see cref="Capability.Mover"/>）。</summary>
    public Velocity Velocity;

    /// <summary>移动意图（仅 <see cref="Capability.Mover"/>）：WASD / AI 决策的落点，由 MoveAimSystem 读成速度。</summary>
    public MoveIntent Move;

    /// <summary>瞄准目标（仅 <see cref="Capability.Aimer"/>）。</summary>
    public AimTarget Aim;

    /// <summary>武器运行时（仅 <see cref="Capability.Firers"/>）。</summary>
    public WeaponState Weapon;

    /// <summary>武器数值快照（仅 <see cref="Capability.Firers"/>）：装配期中间产物，射击技能当前直接读它。</summary>
    public WeaponStats WeaponStats;

    /// <summary>枪口参数（仅 <see cref="Capability.MuzzleLaunch"/>）。</summary>
    public MuzzleLaunch Muzzle;

    /// <summary>弹道运动学（仅 <see cref="Capability.ProjectileMotion"/>）。</summary>
    public ProjectileMotion Motion;

    /// <summary>产出的伤害快照（仅 <see cref="Capability.OutgoingDamage"/>）。</summary>
    public DamageProfile Damage;

    /// <summary>受击形状（仅 <see cref="Capability.HitVolume"/>；纯几何，不含无敌帧）。</summary>
    public Hurtbox Hurtbox;

    /// <summary>受击状态（仅 <see cref="Capability.IncomingDamage"/>）。</summary>
    public IncomingDamage Incoming;

    /// <summary>血量（仅 <see cref="Capability.Health"/>）。</summary>
    public Health Health;

    /// <summary>生死状态（仅 <see cref="Capability.Health"/>）。</summary>
    public DeathState Death;

    /// <summary>寿命（仅 <see cref="Capability.Lifetime"/>）。</summary>
    public Lifespan Lifespan;

    /// <summary>视图租约（仅 <see cref="Capability.Feedback"/>）。</summary>
    public View View;

    /// <summary>外观（仅 <see cref="Capability.Feedback"/>）。</summary>
    public ViewAppearance Appearance;

    /// <summary>意图（仅 <see cref="Capability.IntentDriven"/>）。</summary>
    public ActorIntent Intent;

    /// <summary>技能门控（仅 <see cref="Capability.SkillCaster"/>）。</summary>
    public SkillState Skill;

    /// <summary>角色身份（仅 <see cref="Capability.SkillCaster"/> / <see cref="Capability.Affiliation"/> 的一侧）。</summary>
    public ActorIdentity Identity;

    /// <summary>装配来源（仅 <see cref="Capability.SkillCaster"/>）：装配清单槽位 + 变体号。</summary>
    public ActorTag Tag;

    /// <summary>数值包槽位（仅 <see cref="Capability.Affiliation"/>）。</summary>
    public StatLayerSlots Stats;

    /// <summary>法力（仅 <see cref="Capability.Affiliation"/>）：技能消耗的读数来源。</summary>
    public Mana Mana;

    /// <summary>
    /// **谁造了它**（写进 <see cref="SpawnTrace.Source"/>）：子弹 = 射手，特效 = 触发者，
    /// 关卡摆放 = <see cref="Entity.None"/>。
    /// <para>
    /// <b>为什么要在初值里单列</b>：<see cref="DamageProfile.SourceWeapon"/> 是**武器实体**（给"子弹继承武器属性"用），
    /// 与"谁扣的扳机"是两回事。混用会让击杀归属与追踪弹的圆心同时错位，且不报错。
    /// </para>
    /// </summary>
    public Entity Source;

    /// <summary>
    /// 造一个只带位置/阵营/外观的最小初值（<c>Transform3.Scale = One</c> 已处理好）。
    /// <para>为什么提供它：绝大多数调用点只关心"在哪、谁的、长什么样"，剩下的由装配器补哨兵。</para>
    /// </summary>
    public static SpawnInit At(System.Numerics.Vector3 position, TeamId team)
    {
        var init = default(SpawnInit);
        init.Transform = new Transform3
        {
            Position = position,
            Rotation = System.Numerics.Quaternion.Identity,
            Scale = System.Numerics.Vector3.One,
        };
        init.Team = new Team { Value = team };
        // View.Slot = 0 是"还没租到视图节点"的既有约定（宿主 VisualBridge 下一帧分配）；
        // ViewAppearance.VisualSlotIndex 的"未解析"哨兵是 -1（0 是合法外观号，见规则5 §3.4.2）。
        init.View = new View { Slot = 0, Kind = 0, Dirty = true };
        init.Appearance = new ViewAppearance
        {
            VisualKey = 0,
            VisualSlotIndex = ObjectVisualSentinel.Unresolved,
            PaletteSlot = ObjectVisualSentinel.Unresolved,
            Scale = 1f, // arch-ok: "原始尺寸"的中性填充值（真实缩放来自外观包）
        };
        return init;
    }
}

/// <summary>外观槽位的「未解析」哨兵（与 <c>ObjectArchetype.UnresolvedVisualSlot</c> 同值，此处避免内容层依赖）。</summary>
public static class ObjectVisualSentinel
{
    /// <summary>未解析：与任何合法外观槽位号都不撞（0 是合法的第一个槽）。</summary>
    public const int Unresolved = -1;
}

/// <summary>
/// 装配器编译期的审计结果：**能力表自检**，不是运行期错误统计。
/// <para>
/// 为什么要在构造期做：能力表是静态数据，它的缺口（枚举加了位却没加行、互斥同时成立、组件数超出签名位宽）
/// 全都是**编译期就该炸的事**。留到运行期就会变成"某只怪少了一个组件，于是某个系统静默跳过它"。
/// </para>
/// </summary>
public sealed class CapabilityAudit
{
    /// <summary>枚举里有、表里没有的能力位（漏声明）。</summary>
    public IReadOnlyList<Capability> Missing { get; }

    /// <summary>同时成立的互斥对。</summary>
    public IReadOnlyList<string> Conflicts { get; }

    /// <summary>被违反的"必需伴随"。</summary>
    public IReadOnlyList<string> UnmetRequirements { get; }

    /// <summary>组件数超过内核签名位宽（<c>TypeSet.MaxComponentCount</c>）的组合。</summary>
    public IReadOnlyList<string> TooManyComponents { get; }

    /// <summary>没有实现分支的枚举成员（§3.4-D 逐项核对）。</summary>
    public IReadOnlyList<string> UnimplementedEnums { get; }

    /// <summary>是否全部通过（只有它为 <c>true</c> 时装配器才允许建实体）。</summary>
    public bool IsHealthy =>
        Missing.Count == 0 && Conflicts.Count == 0 && UnmetRequirements.Count == 0
        && TooManyComponents.Count == 0 && UnimplementedEnums.Count == 0;

    internal CapabilityAudit(
        List<Capability> missing,
        List<string> conflicts,
        List<string> unmet,
        List<string> tooMany,
        List<string> unimplemented)
    {
        Missing = missing;
        Conflicts = conflicts;
        UnmetRequirements = unmet;
        TooManyComponents = tooMany;
        UnimplementedEnums = unimplemented;
    }

    /// <summary>一行中文摘要（构造期断言失败时直接进异常信息）。</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (Missing.Count > 0)
        {
            parts.Add(string.Concat("漏声明的能力位：", string.Join(",", Missing)));
        }
        if (Conflicts.Count > 0)
        {
            parts.Add(string.Concat("互斥同时成立：", string.Join(" / ", Conflicts)));
        }
        if (UnmetRequirements.Count > 0)
        {
            parts.Add(string.Concat("必需伴随缺失：", string.Join(" / ", UnmetRequirements)));
        }
        if (TooManyComponents.Count > 0)
        {
            parts.Add(string.Concat("组件数超限：", string.Join(" / ", TooManyComponents)));
        }
        if (UnimplementedEnums.Count > 0)
        {
            parts.Add(string.Concat("枚举成员无实现：", string.Join(" / ", UnimplementedEnums)));
        }
        return parts.Count == 0 ? "healthy" : string.Join("；", parts);
    }
}

/// <summary>
/// <b>能力组合的唯一工厂入口</b>：给定能力位 + 一份全部填好的 <see cref="SpawnInit"/>，**一次**建出实体。
/// <para>
/// <b>为什么必须是「一次 Create」而不是 Create 之后 n 次 Set</b>：内核每次 <c>Set</c> 新组件都会触发
/// 一次原型迁移（搬迁整行 chunk 数据）。搬迁前的 <c>ContentSpawner</c> 是 1 次 <c>CreateDeferred</c>
/// + 6~7 次 <c>Set</c>；能力组合只会让这个数字继续涨（子弹以后还要带伤害/枪口/受击）。
/// 走本类：一次 <c>CreateDeferred(组件表)</c> 把全部组件一次落地，迁移次数恒为 0。
/// </para>
/// <para>
/// <b>为什么零分配而不是"每次 new 一个 List"</b>：组件清单按能力组合预编译成数组（构造期一次性），
/// 热路径只做一次数组查找 + 一次 <c>CreateDeferred</c>。
/// </para>
/// <para>
/// <b>与既有代码的关系</b>：<c>ContentSpawner</c> 与 <c>ActorAssemblySystem</c> 都是它的**调用方**
/// （两个调用方、一份实现 ≠ 两条管线）。搬迁前它们各自写一套组件清单，于是长出了两份互不相认的
/// 「角色实体」契约 —— 症状是"玩家有 Health、怪没有"这类只在交战时才暴露的静默失效。
/// </para>
/// </summary>
public sealed class CapabilityAssembler
{
    private readonly World _world;
    private readonly Dictionary<Capability, ComponentType[]> _compiled;
    private readonly Dictionary<Capability, int> _indexOfSignature;
    private readonly Capability[] _signatures;
    private int _rejected;

    /// <summary>
    /// 构造：编译能力表并做缺口/互斥/伴随/尺寸/枚举实现五类断言（失败**立刻抛**，不留到首帧）。
    /// </summary>
    /// <param name="world">目标世界（组件 id 从它的注册表解析，于是"一份声明服务于所有世界"）。</param>
    public CapabilityAssembler(World world)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));

        Audit = Compile(out _compiled, out _signatures);
        if (!Audit.IsHealthy)
        {
            // 能力表自身有病 → 造出来的实体必然有病，且是"少一个组件、系统静默跳过"这种最难查的病。
            // 在构造期炸掉，问题落在"改表的人"而不是"某个关卡跑到一半少了一只怪"。
            throw new GameEcsException(string.Concat(
                "CapabilitySets 能力表自检未通过，拒绝装配：", Audit.Describe()));
        }

        _indexOfSignature = new Dictionary<Capability, int>(_signatures.Length);
        for (int i = 0; i < _signatures.Length; i++)
        {
            _indexOfSignature[_signatures[i]] = i;
        }
    }

    /// <summary>编译期审计结果（首帧诊断为 <see cref="CapabilityAudit.IsHealthy"/> 才是健康的）。</summary>
    public CapabilityAudit Audit { get; }

    /// <summary>累计被拒绝的创建次数（能力组合不支持某产物时计数；**恒为 0** 才健康）。</summary>
    public int RejectedCount => _rejected;

    /// <summary>最近一次被拒收的原因（中文，直接进日志）。</summary>
    public string LastRejectReason { get; private set; } = string.Empty;

    /// <summary>已编译的能力组合数（诊断/用例用）。</summary>
    public int CompiledCombinationCount => _signatures.Length;

    /// <summary>
    /// 建一个实体：走 <c>World.Commands</c>（帧末落地，遍历期间调用安全）。返回的实体提交前**不可解引用**。
    /// </summary>
    /// <param name="capabilities">能力位组合。</param>
    /// <param name="init">初值载体（见 <see cref="SpawnInit"/>）。</param>
    /// <param name="reason">产出原因（诊断/回放）。</param>
    /// <param name="produced">新建实体（帧末才真正存在）。</param>
    /// <returns>能力组合有定义并成功排队时为 <c>true</c>；否则 <c>false</c> 且 <see cref="LastRejectReason"/> 有值。</returns>
    public bool TrySpawn(Capability capabilities, in SpawnInit init, SpawnReason reason, out Entity produced)
    {
        produced = Entity.None;

        if (!_compiled.TryGetValue(capabilities, out ComponentType[]? types))
        {
            Reject(capabilities, "能力组合没有编译结果（未在 CapabilitySets 中声明）");
            return false;
        }
        if (types.Length == 0)
        {
            Reject(capabilities, "能力组合解析出的组件集合为空（Capability.None 不能被造出来）");
            return false;
        }

        // 一次落地：全部组件在同一张清单里 → 只有一次原型查找，零迁移。
        Entity entity = _world.Commands.CreateDeferred(types);

        // 逐组件写初值。**只有被声明的组件才写**：多写一个 = 往实体上挂一个不在能力集合里的组件，
        // 那会让「实体的组件集合 == 声明表」这条断言失效（§26.3① 的可断言性就靠这一点）。
        WriteInitialValues(capabilities, entity, in init);

        // 产出元数据（能力位进 ECS 的唯一落点，见 SpawnTrace 的说明）。
        _world.Commands.Set(entity, new SpawnTrace
        {
            Capabilities = capabilities,
            Reason = reason,
            SpawnStep = 0,
            Source = ResolveSource(reason, in init),
        });

        produced = entity;
        return true;
    }

    /// <summary>
    /// 只算「这个组合会用到哪些组件」，不建实体（断言/诊断/编辑器预览用）。
    /// 未声明的组合返回空 <see cref="ReadOnlySpan{T}"/>（不抛：这是查询接口，不是命令接口）。
    /// </summary>
    public ReadOnlySpan<ComponentType> ComponentTypesOf(Capability capabilities) =>
        _compiled.TryGetValue(capabilities, out ComponentType[]? types)
            ? new ReadOnlySpan<ComponentType>(types)
            : ReadOnlySpan<ComponentType>.Empty;

    /// <summary>
    /// 一个能力组合是否**有定义**（用例/调试面板用；不构造数组）。
    /// </summary>
    public bool Supports(Capability capabilities) => _compiled.ContainsKey(capabilities);

    // ─────────────────────────────────────────────────────────────
    // 初值落地
    // ─────────────────────────────────────────────────────────────

    private void WriteInitialValues(Capability capabilities, Entity entity, in SpawnInit init)
    {
        CommandBuffer commands = _world.Commands;

        // Presence 一族：位置/阵营/视图/外观。**Scale 兜底**：调用方没填时给 One，
        // 否则实体被缩放成 0（"它在世界里，但看起来什么都没有"——最难查的一类隐形）。
        if (capabilities.Has(Capability.Presence))
        {
            Transform3 transform = init.Transform;
            if (transform.Scale == System.Numerics.Vector3.Zero)
            {
                transform.Scale = System.Numerics.Vector3.One;
            }
            commands.Set(entity, transform);
            commands.Set(entity, init.Team);
            commands.Set(entity, init.View);
        }
        if (capabilities.Has(Capability.Feedback))
        {
            commands.Set(entity, init.Appearance);
        }
        if (capabilities.Has(Capability.Affiliation))
        {
            // Team 由 Presence 写一次即可；Affiliation 额外带来数值包槽位。
            commands.Set(entity, init.Stats);
            // Mana 跟 Affiliation 一起声明：技能门控要读它（见 CapabilitySets 的 Affiliation 行）。
            commands.Set(entity, init.Mana);
        }
        if (capabilities.Has(Capability.Mover))
        {
            commands.Set(entity, init.Velocity);
            // MoveIntent 与 Velocity 同属移动栈（见 CapabilitySets 的 Mover 行）：意图是输入，速度是结果。
            commands.Set(entity, init.Move);
        }
        if (capabilities.Has(Capability.Aimer))
        {
            commands.Set(entity, init.Aim);
        }
        if (capabilities.Has(Capability.Firers))
        {
            commands.Set(entity, init.Weapon);
            commands.Set(entity, init.WeaponStats);
        }
        if (capabilities.Has(Capability.MuzzleLaunch))
        {
            commands.Set(entity, init.Muzzle);
        }
        if (capabilities.Has(Capability.ProjectileMotion))
        {
            commands.Set(entity, init.Motion);
        }
        if (capabilities.Has(Capability.OutgoingDamage))
        {
            commands.Set(entity, init.Damage);
        }
        if (capabilities.Has(Capability.HitVolume))
        {
            commands.Set(entity, init.Hurtbox);
        }
        if (capabilities.Has(Capability.IncomingDamage))
        {
            commands.Set(entity, init.Incoming);
        }
        if (capabilities.Has(Capability.Health))
        {
            commands.Set(entity, init.Health);
            commands.Set(entity, init.Death);
        }
        if (capabilities.Has(Capability.Lifetime))
        {
            commands.Set(entity, init.Lifespan);
        }
        if (capabilities.Has(Capability.IntentDriven))
        {
            commands.Set(entity, init.Intent);
        }
        if (capabilities.Has(Capability.SkillCaster))
        {
            commands.Set(entity, init.Skill);
            // ActorIdentity 是"我是谁"（定义槽位/控制方案/五层包槽位），技能门控与 HUD 都要它。
            commands.Set(entity, init.Identity);
            // ActorTag 是"我从哪份装配清单的哪个变体来"（HUD 小字、批量回收、夺舍归组）。
            commands.Set(entity, init.Tag);
        }
    }

    /// <summary>
    /// 产出记录的"来源"字段：开火/派生取发射者，摆放/刷怪没有单一起点。
    /// <para>为什么用 <see cref="SpawnReason"/> 而不是让调用方自己传：来源与原因是同一件事的两面，
    /// 分两个参数传必然出现"原因是 Fired 但来源是空的"这种自相矛盾的记录。</para>
    /// </summary>
    /// <summary>
    /// 产出记录的"来源"字段：优先取初值里显式给的来源（<see cref="SpawnInit.Source"/>），
    /// 没给时退回发射者武器。
    /// <para>
    /// <b>为什么要有显式的 <see cref="SpawnInit.Source"/></b>：开火方才知道"这一发是谁打的"，
    /// 而 <c>DamageProfile.SourceWeapon</c> 是**武器实体**（子弹继承武器属性用），不是射手。
    /// 曾经把两者混用，导致子弹的 <c>SpawnTrace.Source</c> 指向武器而不是人 ——
    /// 表现是"击杀归属错"与"追踪弹绕错圆心"，而且两者都不报错。
    /// </para>
    /// </summary>
    private static Entity ResolveSource(SpawnReason reason, in SpawnInit init)
    {
        _ = reason;
        if (!init.Source.IsNone)
        {
            return init.Source;
        }
        return init.Damage.SourceWeapon;
    }

    private void Reject(Capability capabilities, string reason)
    {
        _rejected++;
        LastRejectReason = string.Concat("能力位 ", capabilities.ToString(), "：", reason);
    }

    // ─────────────────────────────────────────────────────────────
    // 编译 + 审计
    // ─────────────────────────────────────────────────────────────

    private CapabilityAudit Compile(
        out Dictionary<Capability, ComponentType[]> compiled,
        out Capability[] signatures)
    {
        var missing = new List<Capability>();
        var conflicts = new List<string>();
        var unmet = new List<string>();
        var tooMany = new List<string>();
        var unimplemented = new List<string>();

        // ① 表完整性：枚举里每个原子位都要有声明行（漏一行 = 该位永远造不出东西，且没人知道）。
        for (int bit = 0; bit < CapabilityExtensions.UsedBitCount; bit++)
        {
            Capability member = (Capability)(1u << bit);
            if (!CapabilitySets.Sets.ContainsKey(member))
            {
                missing.Add(member);
            }
        }

        // ② 组合位求并集：为**每条真实可用的组合**编译出组件表。
        //
        // ★ 只编译"闭合过的完整组合"（组合位常量 + 最常见的两处并集），**不**为裸原子位单独编表。
        //   原因：单个原子位（例如只有 Mover）本来就**不是一个可用的实体形状** ——
        //   「有速度没有位置」正是 Requirements 要拦的东西。若把裸原子位也当成一种可造的组合，
        //   审计会把自己声明的"必需伴随"全判成违规（搬迁时实测炸出 17 条），
        //   而真正的意图是"不许把这种残缺组合交给我造"。
        var combos = new List<Capability>(CompositeCapabilities());

        compiled = new Dictionary<Capability, ComponentType[]>(combos.Count);
        var scratch = new List<Capability>(CapabilityExtensions.UsedBitCount);
        for (int i = 0; i < combos.Count; i++)
        {
            Capability combo = combos[i];
            if (compiled.ContainsKey(combo))
            {
                continue;
            }

            CheckRequirements(combo, unmet);
            CheckExclusions(combo, conflicts);

            combo.AppendAtomic(scratch);
            var types = new List<ComponentType>(16); // arch-ok: 编译期一次性缓冲容量，非玩法数值
            for (int b = 0; b < scratch.Count; b++)
            {
                if (!CapabilitySets.Sets.TryGetValue(scratch[b], out Type[]? declared))
                {
                    continue; // 缺失已记进 missing
                }
                for (int t = 0; t < declared.Length; t++)
                {
                    // 走注册表的 Type 重载而不是 World.Register<T>()：这里手上只有 Type（声明表是数据），
                    // 拿不到泛型实参。注册表按 (id, Type, sizeOf) 编址，两条入口产生同一个 ComponentType。
                    ComponentType ct = _world.Registry.Register(declared[t]);
                    if (!types.Contains(ct))
                    {
                        types.Add(ct);
                    }
                }
            }

            if (types.Count > TypeSet.MaxComponentCount)
            {
                tooMany.Add(string.Concat(combo.ToString(), "(", types.Count.ToString(), ">", TypeSet.MaxComponentCount.ToString(), ")"));
            }
            compiled[combo] = types.ToArray();
        }

        // ③ 枚举成员闭合（§3.4-D）：这几个枚举的每个成员都必须在某处有实现分支，
        //    否则就是"未实现被伪装成不该发生"。枚举成员清单在这里显式列出，新增成员时本方法必须同步 —— 编译器不会帮你。
        CheckEnumImplemented<DeathCause>(unimplemented, deathCause =>
            deathCause is DeathCause.None or DeathCause.Damaged or DeathCause.OutOfBounds
                or DeathCause.Expired or DeathCause.Despawned or DeathCause.Scripted,
            "DeathResolution");
        CheckEnumImplemented<SpawnReason>(unimplemented, spawnReason =>
            spawnReason is SpawnReason.Placed or SpawnReason.Fired or SpawnReason.Expired
                or SpawnReason.Spawned or SpawnReason.Derived,
            "CapabilityAssembler");

        signatures = new Capability[compiled.Count];
        compiled.Keys.CopyTo(signatures, 0);
        return new CapabilityAudit(missing, conflicts, unmet, tooMany, unimplemented);
    }

    /// <summary>组合位全集（并集常量）。新增组合常量时**必须**在这里登记，否则它没有编译结果。</summary>
    private static Capability[] CompositeCapabilities() => new[]
    {
        Capability.Actor,
        Capability.WeaponHolder,
        Capability.Armament,
        Capability.Bullet,
        Capability.EffectBurst,
        Capability.Prop,
        // 最常见的两处组合：会开火的角色（怪物持枪）、会开火的子弹（武器射子弹）。
        Capability.Actor | Capability.Firers,
        Capability.Actor | Capability.Firers | Capability.MuzzleLaunch,
        Capability.Armament | Capability.MuzzleLaunch,
        // 刻意**不**登记 Bullet|IncomingDamage：「能挨打的子弹」（弹幕对撞）还要求给子弹补 HitVolume 位，
        // 而 §26.2.2 把"子弹带 Hurtbox 组件但不带 HitVolume 位"定为已知债务。
        // 真要做弹幕对撞，正确做法是加一条 `Bullet | IncomingDamage | HitVolume` 并同时改命中检测的查询口径 ——
        // 那是**一个新能力**（§26.3⑤：1 位 + 1 行），不是在这里悄悄放开。
        Capability.None,
    };

    private static void CheckRequirements(Capability combo, List<string> unmet)
    {
        for (int i = 0; i < CapabilitySets.Requirements.Count; i++)
        {
            (Capability requires, Capability required) = CapabilitySets.Requirements[i];
            if (combo.Has(requires) && !combo.Has(required))
            {
                unmet.Add(string.Concat(requires.ToString(), " 需要 ", required.ToString()));
            }
        }
    }

    private static void CheckExclusions(Capability combo, List<string> conflicts)
    {
        for (int i = 0; i < CapabilitySets.Exclusions.Count; i++)
        {
            (Capability a, Capability b) = CapabilitySets.Exclusions[i];
            if (combo.Has(a) && combo.Has(b))
            {
                conflicts.Add(string.Concat(a.ToString(), " 与 ", b.ToString()));
            }
        }
    }

    private static void CheckEnumImplemented<TEnum>(List<string> unimplemented, Func<TEnum, bool> implemented, string owner)
        where TEnum : struct, Enum
    {
        foreach (TEnum value in Enum.GetValues<TEnum>())
        {
            if (!implemented(value))
            {
                unimplemented.Add(string.Concat(typeof(TEnum).Name, ".", value.ToString(), "@", owner));
            }
        }
    }
}

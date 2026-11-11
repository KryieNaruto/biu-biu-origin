using System;

namespace Game.Core;

/// <summary>
/// <b>实体能力位</b>：<c>一个位 = 一套固定的组件集合</c>。组件集合的**唯一声明点**在
/// <c>Game.Combat.Factory.CapabilitySets</c>（ARCHITECTURE §26.2.2）。
/// <para>
/// <b>为什么另有一个枚举，而不复用数据侧的 <c>ObjectCapability</c></b>：两者是**两个概念、两条契约**，
/// 不是同一概念的两种写法。
/// </para>
/// <list type="bullet">
/// <item><c>ObjectCapability</c>（<c>Game.Core.Content</c>）是**内容作者视角**：策划在 <c>combat.xlsx</c>
/// 的 <c>Tags.Group=ObjectKind</c> 上勾「这一行能把什么角色」（能当角色 / 能当武器 / 能当子弹）；
/// 它描述的是**数据行**。</item>
/// <item><c>Capability</c>（本枚举）是**运行期装配视角**：一个<u>已经存在的实体</u>能做什么
/// （能不能动 / 能不能挨打 / 有没有生死 / 要不要渲染）；它描述的是**组件集合**。</item>
/// </list>
/// <para>
/// 两者恰好 1 对 1 可翻译（<c>CapabilityBinder.Map</c>，唯一翻译点）。不合并的理由很实际：
/// 数据侧要能被校验器与 Excel 生成器读（它们不认 ECS 组件），运行期侧要被
/// <c>Game.Combat</c> / <c>Game.Actor</c> / <c>Game.Skill</c> / <c>Game.Host</c> 全都读到，
/// 而**只有 <see cref="Game.Core"/> 不被任何上层反向依赖**（ARCH §2.3）——
/// 把装配视角的位表放在 <c>Game.Core.Content</c> 会让「装配」这个 ECS 概念混进内容层。
/// </para>
/// <para>
/// <b>显式赋位、只加不改</b>：位值会进存档/回放快照（<c>SpawnTrace.Capabilities</c>），
/// 改动会让旧存档的实体含义整体错位。
/// </para>
/// <para>
/// <b>组合位</b>（<see cref="Actor"/> / <see cref="WeaponHolder"/> / <see cref="Bullet"/> / <see cref="Prop"/>）
/// 是「若干原子位的并集」的具名常量，**不是新增的位**：它们只用来在调用点写
/// <c>Capability.Actor | Capability.Firers</c> 时少打几个原子位，<see cref="CapabilitySets"/> 一行都不用加。
/// 于是「新增一种产物」= 在枚举里加一个组合常量（0 个代码文件，规则7 E1）。
/// </para>
/// </summary>
[Flags]
public enum Capability : uint
{
    /// <summary>无任何能力（数据错误或纯表现物件）。</summary>
    None = 0,

    // ─────────────────────────────────────────────────────────────
    // 原子位（每一位对应 <c>CapabilitySets.Sets</c> 里的一行）
    // ─────────────────────────────────────────────────────────────

    /// <summary>有身份与出生位置：任何东西都得先「在世界里存在」。组件：<c>Transform3</c> / <c>Team</c> / <c>View</c> / <c>ViewAppearance</c>。</summary>
    Presence = 1u << 0,

    /// <summary>可被世界命令移动（速度 / 意图 / 击退都从这里进来）。组件：<c>Velocity</c>。</summary>
    Mover = 1u << 1,

    /// <summary>有朝向目标（光标 / 锁定目标 / AI 目标）。组件：<c>AimTarget</c>。</summary>
    Aimer = 1u << 2,

    /// <summary>能开火：有武器状态与冷却。组件：<c>WeaponState</c>。</summary>
    Firers = 1u << 3,

    /// <summary>开出的是「枪口发射」：需要枪口偏移 + 发射方向 + 散布。组件：<c>MuzzleLaunch</c>。</summary>
    MuzzleLaunch = 1u << 4,

    /// <summary>产物会飞：需要弹道运动学参数。组件：<c>ProjectileMotion</c>。</summary>
    ProjectileMotion = 1u << 5,

    /// <summary>产出伤害：需要伤害快照（伤害 / 暴击 / 类型 / 来源武器）。组件：<c>DamageProfile</c>。</summary>
    OutgoingDamage = 1u << 6,

    /// <summary>能挨打：需要受击状态（无敌帧 / 闪白 / 击退抗性 / 最近伤害来源）。组件：<c>IncomingDamage</c>。</summary>
    IncomingDamage = 1u << 7,

    /// <summary>有生死：血量 + 死亡状态。组件：<c>Health</c> / <c>DeathState</c>。</summary>
    Health = 1u << 8,

    /// <summary>
    /// 有可见几何（可被命中的形状）。与 <see cref="IncomingDamage"/> 分开：场景物有形状但不能挨打。
    /// 组件：<c>Hurtbox</c>。
    /// <para>
    /// <b>为什么位名叫 <c>HitVolume</c> 而不是 <c>Hurtbox</c></b>：组件名与能力位名同名会让
    /// 「<c>Query&lt;Hurtbox&gt;</c>」与「<c>Capability.HitVolume</c>」在同一个文件里产生歧义，
    /// 而且两者的语义本来就不一样 —— 位描述的是「有判定体积」，组件描述的是「体积有多大」。
    /// 于是「子弹带 <c>Hurtbox</c> 组件（因为它用同一套几何做命中检测）却不带 <see cref="HitVolume"/> 位」
    /// 可以自洽地表达出来，而不是一个矛盾。
    /// </para>
    /// </summary>
    HitVolume = 1u << 9,

    /// <summary>有阵营与数值包槽位。组件：<c>Team</c> / <c>StatLayerSlots</c>。</summary>
    Affiliation = 1u << 10,

    /// <summary>受意图驱动（玩家输入 / AI / 回放）。组件：<c>ActorIntent</c>。</summary>
    IntentDriven = 1u << 11,

    /// <summary>有技能包与五槽冷却。组件：<c>SkillState</c>。</summary>
    SkillCaster = 1u << 12,

    /// <summary>会被渲染（视图租约 + 外观）。组件：<c>View</c> / <c>ViewAppearance</c>。</summary>
    Feedback = 1u << 13,

    /// <summary>纯表现产物（特效飘字）：只活一段时长，无判定、无伤害。组件：<c>Lifespan</c> / <c>View</c> / <c>ViewAppearance</c>。</summary>
    Effect = 1u << 14,

    /// <summary>会老化消失。组件：<c>Lifespan</c>（唯一递减方 <c>LifespanSystem</c>）。</summary>
    Lifetime = 1u << 15,

    /// <summary>可作为熔炉产物被选中。**不占实体字段**（只是内容层的一个标记）。</summary>
    Forgeable = 1u << 16,

    // ─────────────────────────────────────────────────────────────
    // 组合位（原子位的并集；不新增位，<c>CapabilitySets</c> 无需为它们加行）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>角色</b>（人物与怪物**同一套**，ARCH §15 已定）：差异只在数据行与是否额外带 <see cref="Firers"/>。
    /// </summary>
    Actor = Presence | Affiliation | Mover | Aimer | IntentDriven | SkillCaster
          | Health | IncomingDamage | HitVolume | Feedback,

    /// <summary>「手里有枪」：一件武器物件本身（或一个会开火的怪）。= <see cref="Armament"/> 的同义名。</summary>
    WeaponHolder = Presence | Firers | MuzzleLaunch,

    /// <summary>
    /// 「一件武器」：会开火、带枪口、且能持有技能（切武器槽）。
    /// <para>与 <see cref="WeaponHolder"/> 的差别只有 <see cref="SkillCaster"/>：武器物件本身要能被装进技能槽。</para>
    /// </summary>
    Armament = Presence | Firers | MuzzleLaunch | SkillCaster,

    /// <summary>
    /// <b>子弹</b>：会飞、产出伤害、会被渲染、会老化。<b>刻意不带</b> <see cref="HitVolume"/> /
    /// <see cref="IncomingDamage"/> / <see cref="Health"/> —— 子弹不该能被打、不该有血。
    /// </summary>
    Bullet = Presence | Affiliation | Mover | OutgoingDamage | ProjectileMotion | Feedback | Lifetime,

    /// <summary><b>特效</b>：活一段时间的可见物，形状 / 伤害 / 受击一律不带。</summary>
    EffectBurst = Presence | Effect | Lifetime | Feedback,

    /// <summary><b>场景物</b>：有形状、可选有血，但不可移动、不可开火。</summary>
    Prop = Presence | Affiliation | HitVolume | Health | IncomingDamage,
}

/// <summary>
/// <see cref="Capability"/> 的判定与遍历扩展（**唯一判据出处**）。
/// <para>
/// <b>为什么要有它</b>：能力位是 <c>[Flags]</c>，判「有没有」本质是一次按位与。收成扩展方法后，
/// 「这个实体有哪些能力」在全工程只有<b>位从低到高</b>这一种遍历顺序，
/// 装配、审计、用例三处读到的顺序一致 —— 而顺序一致性正是
/// 「同类产物必带同一套组件」能被逐项断言的前提（规则5 §3.4-B）。
/// </para>
/// </summary>
public static class CapabilityExtensions
{
    /// <summary>位的总数（<c>uint</c> 底层）。</summary>
    public const int BitCount = 32;

    /// <summary>已使用的最高位 + 1（新加位时改这里，审计会核对枚举成员数）。</summary>
    public const int UsedBitCount = 17;

    /// <summary>是否同时具备**全部**这些位（<paramref name="set"/> = <see cref="Capability.None"/> 时为 <c>true</c>）。</summary>
    public static bool Has(this Capability value, Capability set) => (value & set) == set;

    /// <summary>是否具备其中**任意**一位（<see cref="Capability.None"/> 恒为 <c>false</c>）。</summary>
    public static bool HasAny(this Capability value, Capability set) => (value & set) != 0;

    /// <summary>把位掩码展开成**按位从低到高**的已声明原子位列表（跳过 <see cref="Capability.None"/>）。</summary>
    /// <param name="value">能力位掩码。</param>
    /// <param name="destination">结果写入这里（会先 <c>Clear</c>）。**会跳过组合位**（组合位不是独立的位）。</param>
    public static void AppendAtomic(this Capability value, System.Collections.Generic.List<Capability> destination)
    {
        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }
        destination.Clear();
        for (int bit = 0; bit < UsedBitCount; bit++)
        {
            Capability member = (Capability)(1u << bit);
            if ((value & member) != 0)
            {
                destination.Add(member);
            }
        }
    }

    /// <summary>该位是否是<b>单个原子位</b>（恰好一个 bit 置位）——组合位返回 <c>false</c>。</summary>
    public static bool IsAtomic(this Capability value)
    {
        uint bits = (uint)value;
        return bits != 0u && (bits & (bits - 1u)) == 0u;
    }
}

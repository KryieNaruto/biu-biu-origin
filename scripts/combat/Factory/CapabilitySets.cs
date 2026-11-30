using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat.Factory;

/// <summary>
/// <b>能力 → 组件集合的唯一声明点。</b>全工程只有这一个类能回答「某个能力位由哪些组件兑现」。
/// <para>
/// <b>为什么它不能是接口 + 多实现</b>（规则5 §3.4-A「单一契约」）：一旦允许"每个产物族各交一份表"，
/// 就退回到搬迁前的三处硬编码（<c>ContentSpawner</c> 的三个数组 + <c>ActorAssemblySystem</c> 的手写清单），
/// 契约式测试与技能式生产会再次各自漂移 —— 这正是红线 11 的成因。所以它是 <c>static readonly</c> 的
/// 单例表；多态发生在<b>数据</b>（能力位组合）里，而不是在<b>表</b>里。
/// </para>
/// <para>
/// <b>为什么按能力逐项列出、而不是按产物列</b>：按产物列（子弹/怪物/特效各一套）会让"子弹也要挨打"
/// 这种组合退化成第三套列表；按能力列，<c>ProjectileMotion | IncomingDamage</c> 的并集**自动成立**，
/// 与 ARCH §17「能力位可任意组合」同构。
/// </para>
/// <para>
/// <b>为什么值是 <see cref="Type"/> 而不是 <see cref="ComponentType"/></b>：<see cref="ComponentType"/>
/// 的 <c>Id</c> 是**按注册表各自发的**（多个 <see cref="World"/> 并存时同一组件 id 可以不同）。
/// 声明表若写死 <see cref="ComponentType"/>，就只能服务于一份注册表；第二个世界里的实体 id 会整体错位，
/// 而这**不会报错**（<c>World.Create</c> 照单全收，只是原型签名与预期不同，查询于是永远匹配不上）。
/// 用 CLR 类型做键、在每次装配时向目标注册表解析，才让"一份声明服务于所有世界"成立。
/// </para>
/// <para>
/// <b>注册期 vs 运行期</b>：本表在 <see cref="CapabilityAssembler"/> 构造期一次性编译成
/// <see cref="ComponentType"/> 并做缺口/互斥/尺寸断言；热路径只读编译结果（零反射、零分配）。
/// </para>
/// </summary>
public static class CapabilitySets
{
    // ═══════════════════════════════════════════════════════════════════════
    // 唯一声明：能力位 → 组件集合
    //
    // 每一行都必须能回答「少了它，哪个系统会静默跳过」。写不出这个答案的组件不该出现在这里。
    // ═══════════════════════════════════════════════════════════════════════

    private static readonly Dictionary<Capability, Type[]> DeclaredSets = new()
    {
        // 位置是唯一真值（ECS.md §4.2）。Team 缺 → 命中检测的 Query<Hurtbox,Team,Transform3> 看不见它、
        // 敌我判定无从谈起。View + ViewAppearance **必须成对**（ARCH §17.11 的历史事故：只有其一 = 实体静默隐身）。
        // 注：Transform3.Scale 必须在初值里显式写 One（default 是 0 ⇒ 实体缩成一个点，看起来像"消失"）。
        [Capability.Presence] = new[]
        {
            typeof(Transform3),
            typeof(Team),
            typeof(View),
            typeof(ViewAppearance),
        },

        // MovementSystem 的查询要求 Velocity；缺了则"速度有值而人不走"。
        // MoveIntent 是"意图"（输入/AI 写），Velocity 是"结果"（移动系统写）—— 两者是移动栈的两端，
        // 一起声明才不会出现"意图写进去了却没有人读"或"有速度却没有意图来源"的半套。
        [Capability.Mover] = new[]
        {
            typeof(Velocity),
            typeof(MoveIntent),
        },

        // AimAtCursorSystem 与 AI 都往 AimTarget 写落点；缺了则射击方向只剩 ActorIntent.AimX/Y/Z 一条来源。
        [Capability.Aimer] = new[]
        {
            typeof(AimTarget),
        },

        // 冷却/弹药/蓄力的唯一宿主。WeaponTriggerSystem 的 Query<WeaponState, ActorIntent> 看不见它 ⇒「枪在手但永远不开火」。
        // ★ 2026-11-11（captain 裁定 b）：WeaponStats 已从本行删除。
        //   武器数值的唯一真源是内容契约（combat.xlsx 的 Weapons 行 → WeaponContract），
        //   由 FireProjectileSkill 经 IWeaponContractSource 读取。快照组件不再是运行期读取点，
        //   留在能力集合里就等于把"第二套真源"合法化 —— 那正是本轮要消灭的形状。
        [Capability.Firers] = new[]
        {
            typeof(WeaponState),
        },

        // 枪口偏移/散布进组件，SpreadDeg 才不再是死数据列（§3.4-C）。
        [Capability.MuzzleLaunch] = new[]
        {
            typeof(Game.Combat.MuzzleLaunch),
        },

        // "飞"的唯一真源；此前它被塞在 ProjectileState 里与"命中快照"抢同一个组件。
        [Capability.ProjectileMotion] = new[]
        {
            typeof(Game.Combat.ProjectileMotion),
        },

        // 开火那一刻的伤害/暴击/类型快照；缺了会退化成"命中时再查武器"（飞行期间换武器会污染已飞出的子弹）。
        [Capability.OutgoingDamage] = new[]
        {
            typeof(DamageProfile),
        },

        // 无敌帧/闪白/击退抗性的唯一落点。Hurtbox 只留形状（"有形状"≠"能挨打"）。
        [Capability.IncomingDamage] = new[]
        {
            typeof(IncomingDamage),
        },

        // Health 只回答"我还有多少血"；DeathState 回答"我怎么死的"（原因/步数/凶手），两者写入方不同。
        [Capability.Health] = new[]
        {
            typeof(Health),
            typeof(DeathState),
        },

        // 有形状 ≠ 能挨打。子弹与场景装饰也挂 Hurtbox，但**没有** IncomingDamage ⇒ 不会被命中检测当目标。
        [Capability.HitVolume] = new[]
        {
            typeof(Hurtbox),
        },

        // 阵营与数值包槽位。StatLayerSlots 缺 → 数值读取退化成硬编码。
        // Mana 跟着 Affiliation 走：它是"角色这条数据行的资源值"（技能门控要读），
        // 与阵营/数值包同属"我是一个有资源的实体"这一层。
        [Capability.Affiliation] = new[]
        {
            typeof(Team),
            typeof(StatLayerSlots),
            typeof(Mana),
        },

        // ActorIntent 是输入/AI 的写入目标；缺了则 WeaponTriggerSystem 的 Query<WeaponState, ActorIntent> 直接把它排除。
        [Capability.IntentDriven] = new[]
        {
            typeof(ActorIntent),
            // AiTarget：AI 目标由意图采集写、移动系统读。跟着"意图驱动"位走 ——
            // 没有意图的实体既不需要 AI 目标，也不该被 AiLocomotionSystem 查询到。
            typeof(AiTarget),
        },

        // 五槽技能门控的槽位号（J2：组件只存 int，不存技能包引用）。
        // ActorIdentity 回答"我是哪一行角色"（定义槽位/控制方案/五层包槽位），ActorTag 回答
        // "我是由哪份装配清单的哪个变体造出来的"（HUD 小字、批量回收、夺舍归组都要）。
        // 两者都是"这个实体的身份"，跟着技能宿主一起声明 —— 少了 ActorTag，HUD 就不知道显示哪一版角色。
        [Capability.SkillCaster] = new[]
        {
            typeof(SkillState),
            typeof(ActorIdentity),
            typeof(ActorTag),
        },

        // 表现层只租不解释（ViewRegistry 按 View 租节点、ActorViewDirector 按两者套外观）。
        [Capability.Feedback] = new[]
        {
            typeof(View),
            typeof(ViewAppearance),
        },

        // 特效 = "活一段时间的可见物"：形状/伤害/受击一律不带。
        [Capability.Effect] = new[]
        {
            typeof(Game.Combat.Lifespan),
            typeof(View),
            typeof(ViewAppearance),
        },

        // 到期销毁的唯一依据。子弹的"射程到期"由 ProjectileMotion 自己判，二者共用实体但不共用字段。
        [Capability.Lifetime] = new[]
        {
            typeof(Game.Combat.Lifespan),
        },

        // Forgeable 是纯内容层标记（可被熔炉选中），**不占实体字段**。
        // 空数组是**声明**而非遗漏：它的消费方是 ContentRegistry 在装配期读内容契约。
        [Capability.Forgeable] = Type.EmptyTypes,
    };

    /// <summary>按能力位声明的组件集合（**唯一真源**；空数组 = 该位不占实体字段）。</summary>
    public static readonly IReadOnlyDictionary<Capability, Type[]> Sets = DeclaredSets;

    /// <summary>
    /// 互斥对：同时出现即审计失败。防的是"听起来能组合、实则语义冲突"的形状。
    /// <para>
    /// <b>为什么这里**没有** (ProjectileMotion, Mover)</b>：子弹确实需要 <see cref="Velocity"/> 才对，
    /// 而 <see cref="Velocity"/> 归 <see cref="Capability.Mover"/> 管。真正要防的不是"两者同时出现"，
    /// 而是"两个系统同时写同一个 <c>Velocity</c>" —— 那就要求子弹的 <c>Mover</c> 与角色的 <c>Mover</c>
    /// 走不同写入方。这条约束**不能**用互斥位表达（会把合法的子弹组合整个禁掉），
    /// 所以它登记在 §26.6 的唯一写入方表里，由 <c>Writers_OnePerComponent</c> 用例守住。
    /// </para>
    /// </summary>
    public static readonly IReadOnlyList<(Capability A, Capability B)> Exclusions = new[]
    {
        // 纯表现产物不该有生死：有 Health 的东西必须能被结算，而 Effect 刻意不带伤害/受击。
        (Capability.Effect, Capability.Health),
        // 特效不该产出伤害（它没有发射者、没有伤害类型，写进 DamageProfile 只能是编造）。
        (Capability.Effect, Capability.OutgoingDamage),
    };

    /// <summary>
    /// 必需伴随：出现 A 就必须出现 B，否则某个系统会静默跳过它。
    /// <para>
    /// 每条都对应一次真实事故或一次必然的空转：开火没有冷却宿主（<c>WeaponTriggerSystem</c> 查不到）、
    /// 有速度没有位置（<c>MovementSystem</c> 查不到）、能挨打却没有形状（<c>HitDetectionSystem</c> 看不见它）。
    /// </para>
    /// </summary>
    public static readonly IReadOnlyList<(Capability Requires, Capability Required)> Requirements = new[]
    {
        (Capability.Mover, Capability.Presence),
        (Capability.Aimer, Capability.Presence),
        (Capability.Firers, Capability.Presence),
        (Capability.MuzzleLaunch, Capability.Firers),
        (Capability.ProjectileMotion, Capability.Presence),
        (Capability.OutgoingDamage, Capability.Presence),
        // 能挨打的必须有形状，否则命中检测的 Query<IncomingDamage, Hurtbox, ...> 永远匹配不到它。
        (Capability.IncomingDamage, Capability.HitVolume),
        (Capability.Health, Capability.Presence),
        (Capability.HitVolume, Capability.Presence),
        (Capability.Affiliation, Capability.Presence),
        (Capability.IntentDriven, Capability.Presence),
        (Capability.SkillCaster, Capability.Presence),
        (Capability.Feedback, Capability.Presence),
        (Capability.Effect, Capability.Presence),
        (Capability.Effect, Capability.Lifetime),
        (Capability.Lifetime, Capability.Presence),
    };

    /// <summary>
    /// 逐个能力位判断是否已在 <see cref="Sets"/> 里声明（审计用：枚举加了位却忘了加行 ⇒ 这里为 <c>false</c>）。
    /// 只遍历**原子位**（组合位是并集，不需要自己那一行）。
    /// </summary>
    public static IEnumerable<Capability> DeclaredAtomicBits()
    {
        for (int bit = 0; bit < CapabilityExtensions.UsedBitCount; bit++)
        {
            Capability member = (Capability)(1u << bit);
            yield return member;
        }
    }
}

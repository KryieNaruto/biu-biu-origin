using System;

namespace Game.Combat;

/// <summary>
/// 「射击闭环由哪些系统组成」的**纯数据描述**（不含 Godot、不含 <c>SystemBase</c> 实例）。
/// <para>
/// <b>为什么需要它（captain 裁定 6）</b>：<c>CharacterSession</c> 在 <c>scripts/host/</c>，
/// 而 <c>tests/BiuBiuOrigin.Tests.csproj</c> **不编译 <c>scripts/host/**</c>** —— 于是
/// 「Fire 模块到底注册了哪些系统」这件事在 <c>dotnet test</c> 里**一行都验证不到**。
/// 本轮已经因此出过两次事故：数据对了、接线错了，测试全绿、运行期报错。
/// </para>
/// <para>
/// 把清单抽到这里（<c>scripts/combat/</c>，被测试工程 glob 收进来）之后：
/// </para>
/// <list type="number">
/// <item>宿主读它来注册系统（唯一真源）；</item>
/// <item>用例读它来断言「必须包含哪几个」（正向）；</item>
/// <item>用例扫描 <c>CharacterSession.cs</c> 源码，断言「每一个 <c>new XxxSystem()</c> 都在这份清单里」
/// （反向）—— 新增系统忘了登记，<c>dotnet test</c> 当场红，不必等运行期。</item>
/// </list>
/// <para>
/// <b>为什么用 <see cref="Type"/> 而不是系统名</b>：拼错名字编译器不管，拼错类型必然报错；
/// 而且 <c>[Module("...")]</c> 的声明也能用同一个 <see cref="Type"/> 交叉核对（见 <see cref="RequiresModuleAttribute"/>）。
/// </para>
/// </summary>
public static class CombatPipelinePlan
{
    /// <summary>
    /// 「射击闭环」模块 id（与 <c>CharacterContentSet</c> 的模块名一致，与各系统上的
    /// <c>[Module("fire_primary")]</c> 一致）。
    /// <para>
    /// <b>每个进 <c>AddModule(Fire)</c> 的系统都必须在自己的类上写
    /// <c>[Module(</c><see cref="FireModuleId"/><c>)]</c></b>：管线 <c>Build()</c> 时若发现
    /// "系统没有声明该模块"会直接抛异常（本轮 captain 用 <c>--headless --walk</c> 复现的那个阻断就是它）。
    /// 这条要求由 <c>CombatPipelinePlanTests</c> 逐类型断言，不靠记性。
    /// </para>
    /// </summary>
    public const string FireModuleId = "fire_primary";

    /// <summary>
    /// Fire 模块**必须**包含的系统（顺序即讲解顺序，真实帧内顺序由各系统的
    /// <c>[UpdateBefore]</c>/<c>[UpdateAfter]</c> 拓扑排序决定，见 ARCH §26.4）。
    /// <para>
    /// 七个缺一不可：少了门控"表里的 Semi/Auto/Charge 全部退化成按住刷技能"、少了推进"子弹不飞"、
    /// 少了命中"打不中"、少了近战扇形"近战挥出去没有伤害"、少了结算"扣不了血"、
    /// 少了受击"没有无敌帧/击退"、少了表现"没有命中反馈"。
    /// </para>
    /// </summary>
    public static readonly Type[] FireModuleSystems =
    {
        // 开火节奏门控：按 Trigger/FireDelay/ChargeTime 决定本帧是否授权主槽开火（先于技能施放）。
        typeof(Game.Skill.WeaponTriggerSystem),
        // 受击窗口：递减无敌帧/闪白（排在命中之前，见 §26.4）。
        typeof(IncomingDamageSystem),
        // 弹道推进：位置积分 + 到期判死。
        typeof(ProjectileMotionSystem),
        // 几何命中：子弹 × 受击体（两层宽窄相位）。
        typeof(HitDetectionSystem),
        // 近战扇形判定：消费 SkillState.MeleeCastPending，在伤害结算前把近战命中写入同一个 HitBuffer。
        typeof(MeleeArcSystem),
        // 伤害结算：扣血 + 置死 + 事件。
        typeof(DamageResolutionSystem),
        // 命中表现：事件广播 + 命中特效（Update 组，HitBuffer 的最后一个消费者）。
        typeof(ImpactEventSystem),
    };

    /// <summary>
    /// **不挂任何模块**、必须无条件注册的系统。
    /// <para>
    /// <b>为什么寿命在这里</b>：<c>Lifespan</c> 的语义是「所有非持久实体都会老化」（ARCH §26.2.2），
    /// 不是射击能力 —— 没有 Fire 模块的变体（纯摆件 / 纯近战 / UI 预览）照样要有效果流失效。
    /// 它自己会在查询里筛掉没有 <c>Lifespan</c> 的实体，对不射击的变体是纯空转。
    /// </para>
    /// <para>
    /// <b>搬迁前的缺陷形状</b>：<c>CharacterSession</c> 的注释写着「无条件注册」，代码却传了
    /// <c>CharacterModules.Fire</c> —— 注释与行为不一致本身即缺陷，且只在"没有射击模块的变体"上才暴露。
    /// </para>
    /// <para>
    /// <b>为什么回收也在这里</b>：<see cref="TransientReclaimSystem"/> 只对同时带 <c>DeathState + Lifespan</c>
    /// 的实体做事（子弹 / 特效），对不射击的变体是纯空转；它同样不挂任何模块、无条件注册。
    /// </para>
    /// </summary>
    public static readonly Type[] AlwaysOnSystems =
    {
        typeof(LifespanSystem),
        // 回收：临时物件（子弹 / 特效）判死后真正离开世界 —— 缺了它，死弹实体与视图永久滞留（弹道残影）。
        typeof(TransientReclaimSystem),
        // 法力回复：所有角色共用（数据里 regen=0 时纯空转）。
        typeof(Game.Actor.ManaRegenSystem),
    };

    /// <summary>某类型是否属于 Fire 模块（用例与调试面板用）。</summary>
    public static bool IsFireSystem(Type type) => Array.IndexOf(FireModuleSystems, type) >= 0;

    /// <summary>某类型是否应当无条件注册（不挂模块）。</summary>
    public static bool IsAlwaysOn(Type type) => Array.IndexOf(AlwaysOnSystems, type) >= 0;

    /// <summary>
    /// 交付清单之外、**允许存在但不属于本计划**的系统类型的白名单（例如装配器）。
    /// <para>
    /// 为什么要白名单而不是"扫到什么算什么"：反向断言要求「<c>CharacterSession</c> 里每个
    /// <c>new XxxSystem()</c> 都得登记」，那就必须先声明哪些是**不属于射击闭环**的
    /// （移动/瞄准/冲刺/装配/技能）。这份名单就是那个声明点。
    /// </para>
    /// </summary>
    public static readonly Type[] NonCombatSystems =
    {
        // 角色装配与意图（PreUpdate）
        typeof(Game.Actor.ActorAssemblySystem),
        typeof(Game.Actor.ActorIntentSystem),
        // 移动与瞄准（FixedUpdate）
        typeof(Game.Actor.AimAtCursorSystem),
        typeof(Game.Actor.ScreenMoveIntentSystem),
        // AI 移动：读 AiTarget 写 MoveIntent（与玩家共用 MoveAim/Movement 这条链）。
        typeof(Game.Actor.AiLocomotionSystem),
        typeof(Game.Actor.MoveAimSystem),
        typeof(Game.Actor.MovementSystem),
        // 冲刺（数据决定谁有资格冲）
        typeof(Game.Actor.DashSystem),
        // 技能门控（Update）
        typeof(Game.Skill.SkillCastSystem),
        // 注：CommandFlushSystem 在 scripts/host/（不被测试工程编译），无法用 typeof 引用。
        // 它由 AllowedHostOnlySystems 按**名字**放行 —— 见那张表。
    };

    /// <summary>
    /// 只在 <c>scripts/host/**</c> 里存在、因而**不能**用 <c>typeof</c> 引用（测试工程不编译那一层）的
    /// 非战斗系统：按类型名放行。
    /// <para>
    /// 为什么要单独一张表而不是硬塞进 <see cref="NonCombatSystems"/>：后者是 <see cref="Type"/>，
    /// 引用 host 类型会让 <c>tests/BiuBiuOrigin.Tests.csproj</c> 编译失败 —— 而测试工程不编 host
    /// 正是这轮所有"接线盲区"的根源。用名字表是这里唯一可行的写法。
    /// </para>
    /// </summary>
    public static readonly string[] AllowedHostOnlySystems =
    {
        // 帧末命令提交：宿主时间图的一部分，不属于任何玩法模块。
        "CommandFlushSystem",
    };
}

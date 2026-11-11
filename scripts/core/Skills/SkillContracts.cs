using System;
using System.Collections.Generic;
using Game.Core.Skills;

namespace Game.Core;

/// <summary>
/// 技能运行时（**纯数据契约**，docs/rules/03 §4.1 仲裁 #3-2：声明在底层、实现在 <c>scripts/skill/</c>）。
/// <para>
/// 一个技能 = 一组<u>数据</u>（id / 占哪个槽 / 冷却 / 消耗）+ 一个<u>执行策略</u>。
/// 召唤、射击、冲刺、切换武器、交互，在系统眼里都是同一个东西 —— 于是
/// 「新增一个技能」= 新增一个 <see cref="ISkill"/> 实现 + Excel 一行（规则7）。
/// </para>
/// <para>
/// <b>纪律</b>：实现类不得持有场景节点、不得直接改世界结构（结构化变更走 <see cref="ISkillContext.Commands"/>）。
/// <see cref="Tick"/> 只做倒计时与持续效果推进，不做事后结算（结算属于 Combat 层）。
/// </para>
/// </summary>
public interface ISkill
{
    /// <summary>技能 id（= Excel <c>Skills</c> 表主键；0 表示空技能）。</summary>
    int Id { get; }

    /// <summary>数据定义 id（Excel 行的字符串主键，空串 = 无独立配置）。</summary>
    string DefId { get; }

    /// <summary>该技能默认占据的槽位（技能包按它装填；可在包内被重定向）。</summary>
    SkillSlot DefaultSlot { get; }

    /// <summary>冷却时长（秒）。0 = 无冷却。</summary>
    float CooldownSeconds { get; }

    /// <summary>法力消耗；不足则 <see cref="CanCast"/> 返回 false。</summary>
    float ManaCost { get; }

    /// <summary>预检（先问后放）：冷却是否就绪、资源是否足够、是否满足目标条件。不得有副作用。</summary>
    bool CanCast(in SkillContext ctx);

    /// <summary>执行一次。返回 <see cref="SkillCastResult"/> 表示是否成功、是否触发冷却、失败原因。</summary>
    SkillCastResult Cast(in SkillContext ctx);

    /// <summary>每帧推进（冷却由 <c>SkillCooldownSystem</c> 统一管理，这里只处理技能自身的持续效果）。</summary>
    void Tick(float deltaTime, in SkillContext ctx);
}

/// <summary>
/// 一次施放的上下文：谁放、朝哪、什么时候。
/// <para>
/// 为什么所有字段都是 <c>readonly</c>/值类型：技能会在 Job 线程之外的任意系统里被调用，
/// 上下文必须是**快照**（本帧意图），不能持有可被后续系统改写的引用。
/// </para>
/// </summary>
public readonly struct SkillContext
{
    /// <summary>施放者（实体 id：槽位号；世代号见 <see cref="CasterEntity"/>）。</summary>
    public readonly int CasterActorId;

    /// <summary>
    /// 施放者实体键（槽位号 + 世代号）。
    /// <para><b>为什么需要它</b>：技能要读"施放者身上的组件"（武器数值、瞄准点、阵营），
    /// 而 <see cref="CasterActorId"/> 只有槽位号 —— 槽位会被复用，只凭槽位号去读组件可能读到
    /// "上一任住户"的数据。世代号让读取可以走 <c>World.TryGet(entity, …)</c> 的正常校验路径。</para>
    /// <para>默认 <c>(0,0)</c>：旧调用点不传它时（测试/工具）取值仍然是"槽位 0"，
    /// 真正的读取失败会以 <c>TryGet == false</c> 的形式安全退化，而不是抛异常。</para>
    /// </summary>
    public readonly Game.Core.Ecs.Entity CasterEntity;

    /// <summary>施放者阵营（免伤判定用）。</summary>
    public readonly TeamId CasterTeam;

    /// <summary>施放者类型（角色独有技能可借此分支；但不应用于「玩家/怪物」的分流）。</summary>
    public readonly ActorKind CasterKind;

    /// <summary>施放时占用的槽位。</summary>
    public readonly SkillSlot Slot;

    /// <summary>瞄准方向（单位向量，世界空间）。</summary>
    public readonly System.Numerics.Vector3 AimDirection;

    /// <summary>瞄准点（世界空间）。</summary>
    public readonly System.Numerics.Vector3 AimPoint;

    /// <summary>施放者位置（世界空间，冗余以求零查表）。</summary>
    public readonly System.Numerics.Vector3 Origin;

    /// <summary>该技能的冷却剩余（秒，由冷却系统镜像进来；0 = 就绪）。</summary>
    public readonly float CooldownRemaining;

    /// <summary>施放者法力当前值（由数值系统镜像）。</summary>
    public readonly float ManaCurrent;

    /// <summary>承接施放副作用的上下文（命令 / 随机 / 事件）。</summary>
    public readonly ISkillContext World;

    /// <summary>构造一个施放上下文。</summary>
    public SkillContext(
        int casterActorId,
        TeamId casterTeam,
        ActorKind casterKind,
        SkillSlot slot,
        System.Numerics.Vector3 aimDirection,
        System.Numerics.Vector3 aimPoint,
        System.Numerics.Vector3 origin,
        float cooldownRemaining,
        float manaCurrent,
        ISkillContext world)
        : this(
            casterActorId,
            Game.Core.Ecs.Entity.None,
            casterTeam,
            casterKind,
            slot,
            aimDirection,
            aimPoint,
            origin,
            cooldownRemaining,
            manaCurrent,
            world)
    {
    }

    /// <summary>构造一个施放上下文（带施放者实体键；推荐用这个重载）。</summary>
    public SkillContext(
        int casterActorId,
        Game.Core.Ecs.Entity casterEntity,
        TeamId casterTeam,
        ActorKind casterKind,
        SkillSlot slot,
        System.Numerics.Vector3 aimDirection,
        System.Numerics.Vector3 aimPoint,
        System.Numerics.Vector3 origin,
        float cooldownRemaining,
        float manaCurrent,
        ISkillContext world)
    {
        CasterActorId = casterActorId;
        CasterEntity = casterEntity;
        CasterTeam = casterTeam;
        CasterKind = casterKind;
        Slot = slot;
        AimDirection = aimDirection;
        AimPoint = aimPoint;
        Origin = origin;
        CooldownRemaining = cooldownRemaining;
        ManaCurrent = manaCurrent;
        World = world;
    }

    /// <summary>是否冷却就绪。</summary>
    public bool IsOffCooldown => CooldownRemaining <= 0f;

    /// <summary>法力是否足够支付 <paramref name="cost"/>。</summary>
    public bool HasMana(float cost) => ManaCurrent >= cost;
}

/// <summary>
/// 技能执行时能用到的世界能力（**薄门面**，不是 <c>World</c> 本身）。
/// <para>
/// 为什么要这层门面：技能声明在 <c>Game.Core</c>，而 <c>World</c> 也在 <c>Game.Core.Ecs</c>，
/// 技术上可以直接暴露 <c>World</c>；但那样一来 <c>scripts/skill/</c> 的实现就能
/// 绕过命令缓冲直接 <c>Create/Destroy</c>（违反 J5）。门面把「技能能做的那几件事」<u>显式列出来</u>：
/// 写命令、取随机、发事件、读数值。新增一种技能不需要更大的权限。
/// </para>
/// <para>
/// <b>2026-11-05 hero-1 追加 <see cref="Ecs"/></b>：射击技能要读<u>施放者自己身上</u>的组件
/// （武器数值、瞄准点）。那是<u>读取</u>，不违反上面的门面纪律；把整个 <c>World</c> 交出去的<u>写</u>能力才是。
/// </para>
/// </summary>
public interface ISkillContext
{
    /// <summary>结构化命令入口（生成子弹/特效/单位），帧末统一提交。</summary>
    ICommandSink Commands { get; }

    /// <summary>
    /// 只读的 ECS 世界句柄：<b>仅供读取组件</b>（<c>TryGet</c> / 诊断），<b>禁止</b>调用
    /// <c>Create/Destroy/Set/Remove/Flush</c>。
    /// <para><b>为什么必须开这个口子</b>：技能实现在 <c>scripts/skill/</c>，它拿不到实体上的数据；
    /// 而"把武器的伤害/弹速/散布复制进技能构造函数"会让同一个技能无法被不同武器复用 ——
    /// 规则7 的扩展判据当场失败（换武器 = 改数据行，不该 new 一个新技能实例）。</para>
    /// <para><b>为什么不是逐个加"读武器/读瞄准/读阵营"方法</b>：那会把"技能能读哪些组件"变成
    /// <c>Game.Core</c> 的接口演进负担，每新增一种"技能需要的数据"都要改契约层。
    /// 开一个只读句柄后，这类扩展 0 文件。</para>
    /// <para><b>纪律怎么保证</b>：技能只在施放期间同步执行，而施放发生在查询遍历里；
    /// 内核的 <c>World.AssertStructuralAllowed</c> 会让任何"遍历中改结构"当场抛异常（J5 的兜底），
    /// 所以即使有人写错也炸得出来，不会静默损坏 chunk。</para>
    /// </summary>
    Ecs.World Ecs { get; }

    /// <summary>随机源（必须来自注入，保证同 seed 同结果）。</summary>
    IRandomProvider Random { get; }

    /// <summary>取实体最终属性（只读，值语义快照）；目标不存在时返回 <c>null</c>。</summary>
    Actors.IReadOnlyStatView? StatsOf(int actorId);

    /// <summary>推进一帧时间（供持续类技能自计时使用）。</summary>
    float DeltaTime { get; }
}

/// <summary>技能预检/施放的结果。</summary>
public readonly struct SkillCastResult
{
    /// <summary>是否成功施放。</summary>
    public readonly bool Success;

    /// <summary>是否进入冷却（有些技能成功但不冷却，例如切换武器）。</summary>
    public readonly bool StartCooldown;

    /// <summary>失败原因（调试与飘字用；成功时为 <see cref="SkillCastFailure.None"/>）。</summary>
    public readonly SkillCastFailure Failure;

    private SkillCastResult(bool success, bool startCooldown, SkillCastFailure failure)
    {
        Success = success;
        StartCooldown = startCooldown;
        Failure = failure;
    }

    /// <summary>成功（默认进入冷却）。</summary>
    public static SkillCastResult Ok() => new(true, true, SkillCastFailure.None);

    /// <summary>成功但不进冷却。</summary>
    public static SkillCastResult OkNoCooldown() => new(true, false, SkillCastFailure.None);

    /// <summary>
    /// <b>近战施放</b>：算成功（进冷却、算施放次数），但<b>不产生任何产物</b>，
    /// 并把 <see cref="SkillCastFailure.WeaponIsMelee"/> 作为**显式原因**带回去。
    /// <para>
    /// <b>为什么不是 <see cref="Fail"/></b>（t4 修正）：近战是"挥出去了，只是没有弹道"，
    /// 不是"这枪坏了"。返回 Fail 会让 <c>SkillCastSystem</c> 跳过扣冷却
    /// （它只在成功后起冷却），于是近战怪每帧都在重试 —— 攻击节奏完全由帧率决定，
    /// 而日志里只能看到一条像错误的记录。<c>Failure</c> 字段在这里的语义是
    /// 「这条攻击为什么没有弹道」，不是「这次攻击失败」；HUD/日志据此区分
    /// 「这枪是近战」与「这枪坏了」（后者会是 <see cref="Success"/> = false）。
    /// </para>
    /// </summary>
    public static SkillCastResult Melee() => new(true, true, SkillCastFailure.WeaponIsMelee);

    /// <summary>失败。</summary>
    public static SkillCastResult Fail(SkillCastFailure reason) => new(false, false, reason);

    /// <inheritdoc />
    public override string ToString() => Success ? "Ok" : string.Concat("Fail(", Failure.ToString(), ")");
}

/// <summary>技能施放失败的原因（枚举而非字符串：可比较、可本地化、零分配）。</summary>
public enum SkillCastFailure : byte
{
    /// <summary>无失败。</summary>
    None = 0,

    /// <summary>该槽没有技能。</summary>
    NoSkill = 1,

    /// <summary>冷却中。</summary>
    Cooldown = 2,

    /// <summary>法力不足。</summary>
    NoMana = 3,

    /// <summary>目标条件不满足（无法瞄准/无交互对象）。</summary>
    TargetInvalid = 4,

    /// <summary>状态禁止（死亡、眩晕、夺舍中）。</summary>
    Forbidden = 5,

    /// <summary>
    /// 本次攻击是**近战**（武器行没有抛射物），不产生子弹。
    /// <para>
    /// <b>为什么它是一个显式的失败原因，而不是"打不出来"</b>：搬迁前近战武器靠 <c>BulletSpeed == 0</c>
    /// 兼做"没有子弹"，于是 <c>FireProjectileSkill</c> 抛 <see cref="TargetInvalid"/> ——
    /// 近战怪的左键**永远失败、冷却不起、也没有任何命中**，而日志里看起来只是"目标无效"。
    /// 用 0 兼做两种含义正是规则5 §3.4.2 明令禁止的写法（红线 15）：现在「近战」=
    /// 武器行上 <c>ProjectileRef</c> 为空这一**显式取值**，弹速只表示弹速。
    /// </para>
    /// </summary>
    WeaponIsMelee = 6,
}

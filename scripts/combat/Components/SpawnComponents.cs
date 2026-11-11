using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

// 战斗域「产出元数据」组件（ARCHITECTURE §26.2.4 配套）。
//
// 这三个回答的是「这个东西是什么、从哪来、活多久」，不是「它怎么打」：
//   Lifespan   —— 活多久（只有一个递减方）
//   SpawnTrace —— 谁造的、按哪套能力造的（审计/回放/用例读它）
//   ContentSlot—— 对应内容表里的哪一行（取代散落在各组件里的 *DefId）

/// <summary>
/// <b>寿命</b>：一物一份的到期倒计时，并区分「射程到期」与「时间到期」。
/// <para>
/// <b>为什么不复用官方 <see cref="Game.Core.Ecs.Lifetime"/></b>：官方 <see cref="Game.Core.Ecs.Lifetime"/>
/// 是「任何实体都可能有的通用计时器」，而游戏物件的寿命**必须指明到期后怎么死**（<see cref="ExpireCause"/>）。
/// 更实际的问题是：此前一颗子弹同时被 <c>ProjectileSystem</c> 与 <c>LifetimeSystem</c> 递减寿命
/// （两个写入方抢同一行数据，速度翻倍、提前消失）。本组件让"谁递减寿命"唯一化。
/// </para>
/// <para>唯一运行期写入方：<c>LifespanSystem</c>。</para>
/// </summary>
public struct Lifespan
{
    /// <summary>实体自引用。</summary>
    [Identity] public Entity Owner;

    /// <summary>剩余秒数（&lt;= 0 时由 <c>LifespanSystem</c> 写入 <see cref="ExpireCause"/> 死亡）。</summary>
    public float RemainingSeconds;

    /// <summary>总秒数（重播 / 表现层算"剩余比例"用）。</summary>
    public float TotalSeconds;

    /// <summary>到期时写进 <see cref="DeathState.Cause"/> 的原因。</summary>
    public DeathCause ExpireCause;
}

/// <summary>
/// <b>产出记录</b>：这次铸造是<b>谁、在什么时候、按什么能力组合</b>造出来的。
/// <para>
/// <b>为什么能力位必须落进 ECS</b>：在此之前，「这个实体有什么能力」只能靠"它有哪些组件"去猜，
/// 于是没有任何代码能回答「一只怪被造出来时是不是漏配了组件」。把造它时用的位集写进实体后：
/// ① 用例可以直接断言"实体的组件集合 == 声明表里这一组，多一个少一个都红"；
/// ② 调试面板可以显示"这只怪是按 Actor|Firers 造的"；
/// ③ 回放可以按 <see cref="Source"/> 还原因果链（这颗子弹是谁打的）。
/// </para>
/// <para>唯一写入方：<c>CapabilityAssembler</c>（装配期写一次，运行期只读）。</para>
/// </summary>
public struct SpawnTrace
{
    /// <summary>实体自引用。</summary>
    [Identity] public Entity Owner;

    /// <summary>造这个实体时用的能力位组合（运行期只读）。</summary>
    public Capability Capabilities;

    /// <summary>产出原因（开火 / 到期派生 / 刷怪 / 关卡摆放 ……）。</summary>
    public SpawnReason Reason;

    /// <summary>创建发生在第几步（世界固定步计数；0 = 装配期/首帧前）。</summary>
    public int SpawnStep;

    /// <summary>来源实体（子弹 = 射手；特效 = 触发者；<see cref="Entity.None"/> = 关卡摆放/环境）。</summary>
    public Entity Source;
}

/// <summary>
/// <b>内容槽位</b>：这个实体对应内容表里的哪一行（装配期解析，运行期只读）。
/// <para>
/// <b>为什么要单独一个组件</b>：此前 <c>WeaponState.ContractSlot</c> / <c>WeaponState.ArchetypeDefId</c> /
/// <c>ProjectileState.ContractSlot</c> / <c>ProjectileState.ArchetypeDefId</c> 四个 int 散落在两个组件里，
/// 语义完全相同（"我在表里的哪一行"），却各写各的。收成一个组件后，
/// "这个实体是哪颗子弹"在全工程只有一个答案。
/// </para>
/// </summary>
public struct ContentSlot
{
    /// <summary>实体自引用。</summary>
    [Identity] public Entity Owner;

    /// <summary><c>Objects</c> 表下标（<see cref="NoSlot"/> = 无：环境产物）。</summary>
    public int ObjectSlot;

    /// <summary>能力相关契约下标（武器表或子弹表，由 <see cref="ContractKind"/> 解释；<see cref="NoSlot"/> = 无）。</summary>
    public int ContractSlot;

    /// <summary>
    /// 说明 <see cref="ContractSlot"/> 指向哪张表：单一位 <see cref="Capability.Firers"/>（武器表）
    /// 或 <see cref="Capability.ProjectileMotion"/>（子弹表）；<see cref="Capability.None"/> = 无契约。
    /// <para>用已有的能力位而不是新发明一个枚举：契约槽位指向哪张表，本来就是"这个实体哪种能力带起来的"。</para>
    /// </summary>
    public Capability ContractKind;

    /// <summary>
    /// 「无槽位」哨兵。**不能用 0**：0 是内容表里合法的第一个下标（规则5 §3.4.2）。
    /// </summary>
    public const int NoSlot = -1;
}

/// <summary>
/// 产出原因（诊断 / 回放 / 统计）。**每个成员都必须有产出方**（§3.4-D）：
/// 没有产出方的成员要删掉，不许留着当摆设。
/// </summary>
public enum SpawnReason : byte
{
    /// <summary>装配期/首帧前创建（关卡摆放、调试实体）。</summary>
    Placed = 0,

    /// <summary>技能/武器开火产出。</summary>
    Fired = 1,

    /// <summary>子弹到期派生产物（再射一颗 / 变成怪物）。</summary>
    Expired = 2,

    /// <summary>刷怪系统产出。</summary>
    Spawned = 3,

    /// <summary>分裂/召唤（由别的实体产出的同类产物）。</summary>
    Derived = 4,
}

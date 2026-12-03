using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace Game.Combat;

// 战斗域「伤害三件套」组件（ARCHITECTURE §26.2.4 (a)(b)(c)）。
//
// 三条硬纪律与官方组件一致（ECS.md J2）：
//   ① 一律 unmanaged struct：不得持有 Node / Resource / 托管引用，GC 永不扫 chunk；
//   ② 正好一个 [Identity] 字段且排在第一位（内核靠它写实体号）；
//   ③ 组件里没有方法、没有玩法数值：数值全部来自 Excel（规则4），行为在 System 的 for 循环里（J3）。
//
// 为什么这三个拆成三个组件而不是一个大的 DamageState：
//   「我打出去的伤害」（DamageProfile，铸造期写一次、之后只读）
//   「我挨打的窗口」（IncomingDamage，受击系统每帧递减）
//   「我死没死」（DeathState，只写一次的终态）
//   三者的**写入方完全不同、频率完全不同、生命周期也完全不同**。合成一个组件会让
//   「受击系统每帧递减无敌帧」和「伤害系统写伤害值」争用同一行数据 —— 那是典型的双写入方。

/// <summary>
/// <b>产出伤害</b>：开火/铸造那一刻定死的一份快照，随产物一起飞；命中结算**只读它**，不再回查武器。
/// <para>
/// <b>为什么必须是快照而不是"命中时再查武器"</b>：开火到命中之间有飞行时间。这期间射手可能被 Buff
/// 改掉伤害、换掉武器、甚至已经死亡。把"开火那一刻的数值"烙在产物上，才能做到
/// 「飞出去的子弹永远按开火时的规则结算」（回放与确定性都依赖这一点）。
/// </para>
/// <para>
/// 取代了 hero-1 的 <c>Projectile</c> 里的 <c>Damage/Critical/DamageType/WeaponId</c> 与
/// 契约式 <c>ProjectileState</c> 里的同名快照字段（§26.5：两套并存 = 红线 11）。
/// </para>
/// </summary>
public struct DamageProfile
{
	/// <summary>实体自引用（内核自动写入，系统只读）。</summary>
	[Identity] public Entity Owner;

	/// <summary>
	/// 基础伤害（**未计暴击、抗性与护甲**；暴击倍率只在开火时掷一次骰并快照，
	/// 真正相乘发生在命中结算的 <see cref="CritSnapshotModifier"/> —— 见 DamageModifiers.cs）。
	/// </summary>
	public float Amount;

	/// <summary>本次是否暴击（开火瞬间掷一次骰；结果随产物飞，命中时不再重掷）。</summary>
	public bool Critical;

	/// <summary>暴击倍率（1 = 不暴击 / 不额外加成；数据侧保证 ≥ 1）。</summary>
	public float CriticalMultiplier;

	/// <summary>伤害类型（抗性查表用）。永不取 <see cref="DamageType.None"/>：不产伤害的产物**不带本组件**。</summary>
	public DamageType Type;

	/// <summary>来源武器在 <c>ContentIndex</c> 武器表里的槽位号；<see cref="NoSourceWeapon"/> = 非武器产出（环境/技能）。</summary>
	public int SourceWeaponSlot;

	/// <summary>来源武器实体（可为 <see cref="Entity.None"/>）。</summary>
	public Entity SourceWeapon;

	/// <summary>命中时的击退力度（米；0 = 不击退，由受击方按抗性换算，见 <see cref="IncomingDamage"/>）。</summary>
	public float Knockback;

	// ★ 命中表现：来源是外观包的 HitVisual 指向的 Effects 行。
	//   开火时快照、随弹飞行、命中时结算 —— 命中阶段**不重新查表**。
	//   这与 Amount/Critical 的快照理由相同：开火到命中之间射手可能换武器/换 Buff，
	//   已飞出去的子弹必须按开火那一刻的规则播放命中表现（回放与确定性都依赖这一点）。

	/// <summary>
	/// 命中特效在 <see cref="ContentIndex"/> 特效表里的槽位号；
	/// <see cref="ContentIndex.NoneSlot"/> = 这发子弹不播命中特效。
	/// <para><b>不能用 0 表示「无」</b>：0 是特效表里合法的第一个槽位（规则5 §3.4.2）。</para>
	/// <para><b>所有写入点必须显式赋值</b>：结构体 <c>default</c> 的 0 是一个合法槽位，不能当「无」用。</para>
	/// </summary>
	public int EffectSlot;

	/// <summary>
	/// 「非武器产出」哨兵。**不能用 0**：0 是武器表里合法的第一个槽位号
	/// （规则5 §3.4.2 —— 用 0 兼做「没配」与「配的是第 0 号」会让这两种情况永远无法区分）。
	/// </summary>
	public const int NoSourceWeapon = -1;

	// ★ 2026-11-11（captain 裁定「删」）：本组件原先还有一个 `PierceLeft` 字段，已删除。
	//   理由是红线 11 的变种——**同一概念（穿透配额）在两处各存一份，只有一处被读**：
	//   真正被命中检测消费的是 `ProjectileMotion.PierceLeft`（它随命中递减），
	//   而这里的副本从头到尾没有任何运行期读取方。留着它的唯一效果，
	//   是给下一个改穿透逻辑的人留一个"看起来该改这里"的陷阱——
	//   尤其旧注释还写着"0 = 命中即消耗"，读者会以为改这里有作用。
	//   穿透配额**唯一真源** = ProjectileMotion.PierceLeft（含 Infinite 哨兵）。
}

/// <summary>
/// <b>受击状态</b>：谁能打我、我现在能不能被打、我刚被谁打过。
/// <para>
/// <b>为什么与 <see cref="Hurtbox"/> 分开</b>：<see cref="Hurtbox"/> 是**几何形状**（我有多大），
/// 本组件是**受击窗口与反馈**（我此刻能不能被打）。合成一个组件时，"有形状"就等于"能挨打"，
/// 于是子弹（有判定半径）与场景装饰（有包围盒）全都被命中检测当成**可击杀目标** —— 那是静默失效。
/// 拆开后，「能不能挨打」由**本组件是否存在**表达（ECS 的惯用表达法，同时也是查询条件）。
/// </para>
/// <para>
/// <b>为什么无敌帧/闪白各要「剩余 + 总时长」两个字段</b>：表现层要算"剩余比例"（闪白渐变、无敌闪烁频率），
/// 只剩一个剩余值就只能靠猜分母。而「总时长 = 0」是一个**合法且有意义**的取值（这套数据不做闪白），
/// 因此它不能兼做"未配置"—— 未配置由装配期读不到数值包而**直接失败**（不允许 0 兜底，规则5 §3.4.2）。
/// </para>
/// <para>
/// <b>唯一运行期写入方：<c>IncomingDamageSystem</c></b>（§26.6）。装配期写初值不算运行期写入。
/// </para>
/// </summary>
public struct IncomingDamage
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>无敌帧剩余（秒；&gt; 0 时命中检测**直接跳过**：连"打中不扣血"的音效都不该出）。</summary>
	public float InvulnerableRemaining;

	/// <summary>无敌帧总时长（秒；0 = 这套数据没有无敌帧）。</summary>
	public float InvulnerableDuration;

	/// <summary>受击闪白剩余（秒；**逻辑层不解释**，表现层读它换材质参数）。</summary>
	public float FlashRemaining;

	/// <summary>闪白总时长（秒；0 = 本实体不闪白）。</summary>
	public float FlashDuration;

	/// <summary>
	/// 击退抵抗比例（<b>0 = 完整承受</b>，<b>1 = 完全免疫</b>）。由数值包的 <c>StatId.KnockbackResist</c> 给（§26.9-4）。
	/// <para>
	/// <b>方向只有这一个口径</b>：抵抗 = 1 时推不动，抵抗 = 0 时打一下就飞。
	/// 运行期公式的唯一真源是 <see cref="KnockbackFormula.Impulse"/>（武器击退 × 抵抗系数 × 实际伤害/基伤 × 暴击），
	/// 由 <c>IncomingDamageSystem</c> 调用。
	/// </para>
	/// <para>
	/// <b>不要在这里再写 <c>(1 - KnockbackResistance)</c> 的单一口径</b>：那只覆盖了抵抗一项，
	/// 漏掉「实际伤害 / 基伤」与暴击的缩放，会与真实公式分叉（搬迁前 <c>push * res</c> 方向搞反过一次）。
	/// </para>
	/// </summary>
	public float KnockbackResistance;

	/// <summary>最近一次受击的来源（<see cref="Entity.None"/> = 从未受过击）。</summary>
	public Entity LastAttacker;

	/// <summary>最近一次伤害快照（**护甲前**的数值；复活/统计/护盾回放用）。</summary>
	public float LastDamageAmount;

	/// <summary>最近一次受击发生在第几步（**0 = 从未受击**；世界固定步计数从 1 起）。</summary>
	public int LastHitStep;

	/// <summary>
	/// 击退冲量已经消费到第几步（0 = 尚未消费）。与 <see cref="LastHitStep"/> 相等表示这一发已经推过，
	/// 不再重复施加 —— 穿透弹在目标体内继续飞行时，靠它保证「一次命中只推一次」。
	/// </summary>
	public int KnockbackConsumedStep;

	/// <summary>
	/// 待施加的击退冲量（米/秒；0 = 本次不推）。
	/// <para>
	/// <b>由 <c>DamageResolutionSystem</c> 在结算命中时写入</b>（它已拿到 <c>HitRecord.Knockback</c> 快照），
	/// <b>由 <c>IncomingDamageSystem</c> 消费后清零</b>。这样受击系统不必回查攻击者的
	/// <see cref="DamageProfile"/> —— 近战/子弹/派生弹在结算后可能已被回收，回查会读到空。
	/// </para>
	/// </summary>
	public float PendingKnockback;

	/// <summary>待施加的击退方向（单位向量；仅在 <see cref="PendingKnockback"/> &gt; 0 时有效，水平分量有效）。</summary>
	public System.Numerics.Vector3 PendingKnockbackDirection;
}

/// <summary>
/// <b>生死状态</b>：是否已死 / 因何而死 / 死在第几步 / 谁杀的。
/// <para>
/// <b>为什么 <c>IsDead</c> 不在 <see cref="Health"/> 里</b>：死亡是一个**终态事件**，它需要原因与时刻
/// （击杀统计、死亡动画选型、复活逻辑、回放核对都要）。<see cref="Health"/> 只该回答"我还有多少血"。
/// 而且 <c>Health.IsDead</c> 会被"寿命到期/主动回收"这些**非伤害**路径误用 ——
/// 把 `IsDead` 与 `Cause/DiedStep` 放在一起，任何一条致死路径都必须写明原因（枚举成员闭合，§3.4-D）。
/// </para>
/// <para>
/// <b>不变量</b>：① <c>IsDead ⇔ Cause != <see cref="DeathCause.None"/></c>；
/// ② <c>IsDead ⇒ DiedStep &gt;= 1</c>；③ <c>!IsDead ⇒ DiedStep == 0 &amp;&amp; Killer == Entity.None</c>；
/// ④ 只写一次（终态，不允许原地复活：复活 = 新建实体）。
/// </para>
/// <para>
/// <b>唯一写入方</b>：<c>DeathResolution.Kill / KillDeferred</c>（致命伤害、寿命到期、主动回收三处都调它）。
/// </para>
/// </summary>
public struct DeathState
{
	/// <summary>「未死」的显式取值（与 <see cref="DeathCause.None"/> 同值）。</summary>
	public const byte NotDead = 0;

	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>是否已被判定死亡（同一帧多颗子弹只结算一次）。</summary>
	public bool IsDead;

	/// <summary>死亡原因（<see cref="DeathCause.None"/> = 未死）。</summary>
	public DeathCause Cause;

	/// <summary>死亡发生在第几步（0 = 未死）。</summary>
	public int DiedStep;

	/// <summary>击杀者（<see cref="Entity.None"/> = 非他人击杀：自杀 / 环境 / 数据清除）。</summary>
	public Entity Killer;
}

/// <summary>
/// 死亡原因。**每个成员都必须在 <c>DeathResolution</c> 里有分支**（规则5 §3.4-D）：
/// 没有实现的成员要删掉，决不允许落进静默的 <c>default:</c>。
/// </summary>
public enum DeathCause : byte
{
	/// <summary>未死（= <see cref="DeathState.NotDead"/>）。</summary>
	None = 0,

	/// <summary>血量被打到 0。</summary>
	Damaged = 1,

	/// <summary>寿命到期（<c>LifespanSystem</c> 写）。</summary>
	Expired = 2,

	/// <summary>主动销毁（换关 / 回收 / 生成失败回滚）。</summary>
	Despawned = 3,
}

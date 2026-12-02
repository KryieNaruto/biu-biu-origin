namespace Game.Core.Content;

/// <summary>
/// 武器的**触发方式**：什么时候开火。
/// <para>
/// 与瞄准（<see cref="WeaponAimKind"/>）、投送（<see cref="WeaponDelivery"/>）正交：
/// 三个维度各自独立填表，组合出「自动连射的追踪飞弹」「蓄力后手动引爆的炸弹」等全部形态，
/// 而不需要为每种组合新增一个武器类（规则7）。
/// </para>
/// </summary>
public enum WeaponTrigger : byte
{
	/// <summary>按住即持续开火（射速由 FireDelay 给）。</summary>
	Auto = 0,

	/// <summary>点击一次发一次（受 FireDelay 门控）。</summary>
	Semi = 1,

	/// <summary>点一次打一串（串内间隔与串长也来自表）。</summary>
	Burst = 2,

	/// <summary>按住蓄力，松开释放（蓄力上限来自 ChargeTime）。</summary>
	Charge = 3,

	/// <summary>按住持续生效（光束 / 护盾），不产生"一次发射"。</summary>
	Hold = 4,

	/// <summary>由事件触发（陷阱、地雷、受击反击），不响应直接输入。</summary>
	Triggered = 5,

	/// <summary>手动（第二段输入 / 脚本）触发，常用于引爆。</summary>
	Manual = 6,
}

/// <summary>
/// 武器的**投送方式**：这一次发射"把什么送到哪个目标"。
/// <para>
/// 它与 <see cref="ObjectArchetype.Capabilities"/> 里的 <see cref="ObjectCapability.Weapon"/> 位配合：
/// 有 Weapon 位说明「能开火」，<see cref="WeaponDelivery"/> 说明「开火后生成什么」。
///
/// 例如 <see cref="SpawnActor"/> 让「枪里射出的是怪」成为一条表数据，而不是一个特殊类。
/// </para>
/// </summary>
public enum WeaponDelivery : byte
{
	/// <summary>瞬时命中（射线 / 近战判定当帧结算）。</summary>
	Instant = 0,

	/// <summary>发射投射物（最常见）。</summary>
	Projectile = 1,

	/// <summary>光束（持续性，命中路线上的所有目标）。</summary>
	Beam = 2,

	/// <summary>近战挥击（扇形 / 矩形判定，由 HitRadius 与 SpreadDegrees 描述）。</summary>
	Melee = 3,

	/// <summary>持续光环（自身周围的区域判定）。</summary>
	Aura = 4,

	/// <summary>生成一个实体（召唤、枪里射出怪）。</summary>
	SpawnActor = 5,

	/// <summary>抛掷（轨迹受重力影响，落地后由 OnExpire 规则决定后续）。</summary>
	Throw = 6,
}

/// <summary>
/// <b>武器契约</b>：一把武器的一切「可配置行为」。
/// <para>
/// <b>数值一律是 float</b>：T147 已把 <c>combat.xlsx</c> 的数值列扁平化成字面量，
/// 运行期不再需要穿过 <see cref="ValueSet"/> 求值。规则层（数值包 / 词条 / 熔炉）由 T153 统一收口，
/// 本类型当前只承载绑定后的最终数字。
/// </para>
/// <para>
/// <b>纪律</b>：本类型是纯粹的数据行（无行为方法）。开火时机、弹道、命中结算分别属于
/// 武器系统、弹道系统、战斗系统，它们只读这里，不往这里写。
/// </para>
/// </summary>
public sealed class WeaponContract
{
	/// <summary>构造一把武器契约（字段全部只读，靠构造器一次成型）。</summary>
	public WeaponContract(
		int id,
		string defId,
		int objectDefId,
		WeaponTrigger trigger = WeaponTrigger.Auto,
		WeaponDelivery delivery = WeaponDelivery.Projectile,
		WeaponAimKind aim = WeaponAimKind.AimPoint,
		int multiProjectile = 0,
		DamageType damageType = DamageType.None,
		TeamId teamLayer = TeamId.Neutral,
		bool inheritWeaponStats = false,
		int chainDepthLimit = 0,
		float chainShrink = 0f,
		in ContentRef projectile = default,
		in ContentRef actor = default,
		in ContentRef effect = default,
		in ContentRef impactEffect = default,
		ObjectBitMatrix? projectileMatrix = null,
		ObjectBitMatrix? weaponMatrix = null,
		float fireDelay = 0f,
		float damage = 0f,
		float speed = 0f,
		float range = 0f,
		float spreadDegrees = 0f,
		float hitRadius = 0f,
		float knockback = 0f,
		float pierce = 0f,
		float chargeTime = 0f,
		float windupTime = 0f,
		float activeTime = 0f,
		float recoveryTime = 0f,
		int affixSlot0 = ContentIndex.NoneSlot,
		int affixSlot1 = ContentIndex.NoneSlot,
		int affixSlot2 = ContentIndex.NoneSlot,
		int affixSlot3 = ContentIndex.NoneSlot,
		int affixCount = 0)
	{
		Id = id;
		DefId = defId ?? string.Empty;
		ObjectDefId = objectDefId;
		Trigger = trigger;
		Delivery = delivery;
		Aim = aim;
		MultiProjectile = multiProjectile;
		DamageType = damageType;
		TeamLayer = teamLayer;
		InheritWeaponStats = inheritWeaponStats;
		ChainDepthLimit = chainDepthLimit;
		ChainShrink = chainShrink;
		Projectile = projectile;
		Actor = actor;
		Effect = effect;
		ImpactEffect = impactEffect;
		ProjectileMatrix = projectileMatrix;
		WeaponMatrix = weaponMatrix;

		FireDelay = fireDelay;
		Damage = damage;
		Speed = speed;
		Range = range;
		SpreadDegrees = spreadDegrees;
		HitRadius = hitRadius;
		Knockback = knockback;
		Pierce = pierce;
		ChargeTime = chargeTime;
		WindupTime = windupTime;
		ActiveTime = activeTime;
		RecoveryTime = recoveryTime;

		AffixSlot0 = affixSlot0;
		AffixSlot1 = affixSlot1;
		AffixSlot2 = affixSlot2;
		AffixSlot3 = affixSlot3;
		AffixCount = affixCount;
	}

	/// <summary>武器数字 id（仓库槽位 / 存档用；0 = 空武器）。</summary>
	public int Id { get; }

	/// <summary>武器定义 id（Excel 主键字符串）。</summary>
	public string DefId { get; }

	/// <summary>指向的 <see cref="ObjectArchetype"/>（同一把武器既是物件也是武器：物件给数值包与外观，这里给行为）。</summary>
	public int ObjectDefId { get; }

	/// <summary>触发方式。</summary>
	public WeaponTrigger Trigger { get; }

	/// <summary>投送方式。</summary>
	public WeaponDelivery Delivery { get; }

	/// <summary>瞄准方式。</summary>
	public WeaponAimKind Aim { get; }

	/// <summary>
	/// 一次发射的弹数：0 = 单发；&gt;0 = 固定枚数（表里直接写死的档位，便于策划做"双管 / 三连发"）。
	/// </summary>
	public int MultiProjectile { get; }

	/// <summary>伤害类型（抗性查表用）。</summary>
	public DamageType DamageType { get; }

	/// <summary>
	/// 阵营层：子弹命中时用谁的阵营判定敌我。
	/// 「子弹打谁」因此是数据：玩家射出的子弹通常是 <see cref="TeamId.Player"/>，
	/// 而被夺舍的怪射出的子弹可以仍按原阵营结算（规则6 的「可互相赋值」在阵营维度的落点）。
	/// </summary>
	public TeamId TeamLayer { get; }

	/// <summary>子弹是否继承发射武器的数值（决定武器的数值包加成是否作用到子弹上）。</summary>
	public bool InheritWeaponStats { get; }

	/// <summary>熔炉链深上限（防止"子弹射子弹"无限递归；0 = 不限制，由数据负责）。</summary>
	public int ChainDepthLimit { get; }

	/// <summary>每层熔炉衰减比例（0.1 = 每派生一层，数值乘 0.9）。</summary>
	public float ChainShrink { get; }

	/// <summary>子引用：发射的投射物。</summary>
	public ContentRef Projectile { get; }

	/// <summary>子引用：生成的实体（Delivery = SpawnActor 时用）。</summary>
	public ContentRef Actor { get; }

	/// <summary>子引用：开火特效。</summary>
	public ContentRef Effect { get; }

	/// <summary>命中特效（指向 <c>Effects</c> 表；空引用 = 该武器不产生命中特效）。开火时解析并快照，命中阶段不查表。</summary>
	public ContentRef ImpactEffect { get; }

	/// <summary>
	/// 投射物位矩阵（子弹继承武器属性就靠它：子弹那一行的勾选决定它吃哪些武器加成）。
	/// 是「投射物 × 标签」的整张网格；某一行是哪颗子弹由 <see cref="Projectile"/> 的 <see cref="ContentRef.DefId"/> 决定。
	/// </summary>
	public ObjectBitMatrix? ProjectileMatrix { get; }

	/// <summary>武器自身位矩阵（武器 × 标签）。</summary>
	public ObjectBitMatrix? WeaponMatrix { get; }

	/// <summary>开火间隔（秒）。这是"射速"的唯一来源，代码里不出现任何射速常量。</summary>
	public float FireDelay { get; }

	/// <summary>单发伤害。</summary>
	public float Damage { get; }

	/// <summary>投射物初速（米/秒）。</summary>
	public float Speed { get; }

	/// <summary>有效射程（超过后由 Expire 规则处理）。</summary>
	public float Range { get; }

	/// <summary>散布角度（度）。</summary>
	public float SpreadDegrees { get; }

	/// <summary>命中判定半径（投射物半径 / 近战判定厚度）。</summary>
	public float HitRadius { get; }

	/// <summary>击退力度（传给受击方，具体位移由移动系统按质量换算）。</summary>
	public float Knockback { get; }

	/// <summary>穿透次数（穿过 N 个目标后才结束）。</summary>
	public float Pierce { get; }

	/// <summary>蓄力时间（仅 <see cref="WeaponTrigger.Charge"/> 有效）。</summary>
	public float ChargeTime { get; }

	/// <summary>前摇时长（秒，来自 combat.xlsx/Weapons.WindupTime；0 = 瞬发）。</summary>
	public float WindupTime { get; }

	/// <summary>判定窗口时长（秒；近战用它做挥击判定窗口，必须 &gt; 0；远程通常 0 = 当帧结算）。</summary>
	public float ActiveTime { get; }

	/// <summary>后摇时长（秒；0 = 无后摇）。</summary>
	public float RecoveryTime { get; }

	/// <summary>本武器挂的词条数量（0..4）。</summary>
	public int AffixCount { get; }

	/// <summary>词条槽位 0（ContentIndex.NoneSlot = 空）。</summary>
	public int AffixSlot0 { get; }

	/// <summary>词条槽位 1。</summary>
	public int AffixSlot1 { get; }

	/// <summary>词条槽位 2。</summary>
	public int AffixSlot2 { get; }

	/// <summary>词条槽位 3。</summary>
	public int AffixSlot3 { get; }

	/// <summary>按序号取词条槽位；越界返回 <see cref="ContentIndex.NoneSlot"/>。</summary>
	public int AffixSlot(int index) => index switch
	{
		0 => AffixSlot0,
		1 => AffixSlot1,
		2 => AffixSlot2,
		3 => AffixSlot3,
		_ => ContentIndex.NoneSlot,
	};

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("Weapon(", DefId.Length > 0 ? DefId : Id.ToString(), ", ", Trigger.ToString(), "/", Delivery.ToString(), "/", Aim.ToString(), ")");
}

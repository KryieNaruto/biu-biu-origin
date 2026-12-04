using System;
using System.Collections.Generic;

namespace Game.Core.Content;

/// <summary>
/// 武器的**触发方式**：什么时候开火。
/// <para>
/// 与投送（<see cref="WeaponDelivery"/>）正交：两个维度各自独立填表，组合出「自动连射的追踪飞弹」
/// 「蓄力后手动引爆的炸弹」等全部形态，而不需要为每种组合新增一个武器类（规则7）。
/// </para>
/// </summary>
public enum WeaponTrigger : byte
{
	/// <summary>按住即持续开火（射速由 FireDelay 给）。</summary>
	Auto = 0,

	/// <summary>点击一次发一次（受 FireDelay 门控）。</summary>
	Semi = 1,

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
/// 它描述「开火后生成什么」：<c>Projectile</c> 指向 Projectiles.Id；
/// <c>Melee</c> 走近战判定（具体判定形状由运行期系统决定，不再由本契约携带）。
/// </para>
/// </summary>
public enum WeaponDelivery : byte
{
	/// <summary>发射投射物（最常见）。</summary>
	Projectile = 1,

	/// <summary>近战挥击（扇形 / 矩形判定）。</summary>
	Melee = 3,
}

/// <summary>
/// <b>投送方式 = <see cref="WeaponDelivery.Projectile"/> 的专属参数模块</b>：与投送方式绑定，
/// 描述「一次开火把怎样一组子弹送出去」。
/// <para>
/// 刻意做成独立的只读值类型，而不是把五个字段平铺进 <see cref="WeaponContract"/>：
/// 后续每一种投送方式（近战扇形、光束……）各自新增自己的 Params 结构，
/// 互不携带对方的字段，也不让武器契约长成一个什么都有的杂货柜。
/// </para>
/// </summary>
public readonly struct ProjectileDeliveryParams
{
	/// <summary>一次开火生成的子弹数（&lt;= 0 按 1 处理）。</summary>
	public readonly int PelletsPerShot;

	/// <summary>散布扇面的<b>总</b>角度（度）；0 = 不散射。</summary>
	public readonly float SpreadDegrees;

	/// <summary>其中随机偏移的颗数（0..<see cref="PelletsPerShot"/>），其余颗沿瞄准方向精确飞行。</summary>
	public readonly int ScatteredPellets;

	/// <summary>发射瞬间的穿透配额（命中逻辑由后续任务消费）。</summary>
	public readonly int PierceCount;

	/// <summary>发射瞬间的弹跳配额（命中逻辑由后续任务消费）。</summary>
	public readonly int BounceCount;

	/// <summary>构造（缺省 = 单发、无散布、无穿透/弹跳）。</summary>
	public ProjectileDeliveryParams(
		int pelletsPerShot = 1,
		float spreadDegrees = 0f,
		int scatteredPellets = 0,
		int pierceCount = 0,
		int bounceCount = 0)
	{
		PelletsPerShot = pelletsPerShot;
		SpreadDegrees = spreadDegrees;
		ScatteredPellets = scatteredPellets;
		PierceCount = pierceCount;
		BounceCount = bounceCount;
	}

	/// <summary>默认投送参数：1 颗、不散射、无穿透/弹跳。</summary>
	public static ProjectileDeliveryParams Default => new ProjectileDeliveryParams();
}

/// <summary>
/// <b>武器契约</b>：一把武器的一切「可配置行为」。
/// <para>
/// <b>数值一律是 float</b>：T147 已把 <c>combat.xlsx</c> 的数值列扁平化成字面量，
/// 运行期不再需要穿过 <see cref="ValueSet"/> 求值。规则层（数值包 / 词条）由 T153 统一收口，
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
		string displayKey = "",
		WeaponTrigger trigger = WeaponTrigger.Auto,
		WeaponDelivery delivery = WeaponDelivery.Projectile,
		DamageType damageType = DamageType.None,
		in ContentRef projectileRef = default,
		string artPack = "",
		float fireInterval = 0f,
		float fireRateMul = 1f,
		float baseDamage = 0f,
		float projectileSpeed = 0f,
		float range = 0f,
		Rarity rarity = Rarity.None,
		IReadOnlyList<string>? affixIds = null,
		int affixSlot0 = ContentIndex.NoneSlot,
		int affixSlot1 = ContentIndex.NoneSlot,
		int affixSlot2 = ContentIndex.NoneSlot,
		int affixSlot3 = ContentIndex.NoneSlot,
		int affixCount = 0,
		string skillLoadoutId = "",
		int magazineSize = -1,
		string statPackageId = "",
		ProjectileDeliveryParams? projectileParams = null)
	{
		Id = id;
		DefId = defId ?? string.Empty;
		DisplayKey = displayKey ?? string.Empty;
		Trigger = trigger;
		Delivery = delivery;
		DamageType = damageType;
		ProjectileRef = projectileRef;
		ArtPack = artPack ?? string.Empty;

		FireInterval = fireInterval;
		FireRateMul = fireRateMul;
		BaseDamage = baseDamage;
		ProjectileSpeed = projectileSpeed;
		Range = range;
		Rarity = rarity;
		AffixIds = affixIds ?? Array.Empty<string>();

		AffixSlot0 = affixSlot0;
		AffixSlot1 = affixSlot1;
		AffixSlot2 = affixSlot2;
		AffixSlot3 = affixSlot3;
		AffixCount = affixCount;

		SkillLoadoutId = skillLoadoutId ?? string.Empty;
		MagazineSize = magazineSize;
		StatPackageId = statPackageId ?? string.Empty;
		ProjectileParams = projectileParams ?? ProjectileDeliveryParams.Default;
	}

	/// <summary>武器数字 id（仓库槽位 / 存档用；0 = 空武器）。</summary>
	public int Id { get; }

	/// <summary>武器定义 id（Excel 主键字符串）。</summary>
	public string DefId { get; }

	/// <summary>显示名 key（combat.xlsx/Weapons.DisplayKey；空 = 回退 DefId）。</summary>
	public string DisplayKey { get; }

	/// <summary>触发方式。</summary>
	public WeaponTrigger Trigger { get; }

	/// <summary>投送方式。</summary>
	public WeaponDelivery Delivery { get; }

	/// <summary>伤害类型（抗性查表用）。</summary>
	public DamageType DamageType { get; }

	/// <summary>子引用：发射的投射物（combat.xlsx/Weapons.ProjectileRef）。</summary>
	public ContentRef ProjectileRef { get; }

	/// <summary>
	/// 指向 ArtPacks.Id；T197 删除 Objects 后成为武器外观唯一来源。
	/// </summary>
	public string ArtPack { get; }

	/// <summary>开火间隔（秒）。这是"射速"的唯一来源，代码里不出现任何射速常量。</summary>
	public float FireInterval { get; }

	/// <summary>攻速倍率（combat.xlsx/Weapons.FireRateMul）。有效间隔 = <see cref="FireInterval"/> / 本值；&lt;=0 按 1 处理。</summary>
	public float FireRateMul { get; }

	/// <summary>单发伤害。</summary>
	public float BaseDamage { get; }

	/// <summary>投射物初速（米/秒）。</summary>
	public float ProjectileSpeed { get; }

	/// <summary>有效射程（超过后由 Expire 规则处理）。</summary>
	public float Range { get; }

	/// <summary>投射物投送参数（弹数 / 散布 / 穿透 / 弹跳）；非 Projectile 投送方式时取 <see cref="ProjectileDeliveryParams.Default"/>。</summary>
	public ProjectileDeliveryParams ProjectileParams { get; }

	/// <summary>稀有度（来自 combat.xlsx/Weapons.Rarity；缺省 <see cref="Rarity.None"/>）。</summary>
	public Rarity Rarity { get; }

	/// <summary>
	/// 本武器直接挂载的词条 id 列表（来自 combat.xlsx/Weapons.Affixes 的逗号分隔列）。
	/// 空列表 = 不挂词条。
	/// </summary>
	public IReadOnlyList<string> AffixIds { get; }

	/// <summary>本武器挂的词条数量（0..4）。</summary>
	public int AffixCount { get; }

	/// <summary>指向 SkillLoads.LoadoutId 的技能包 id（combat.xlsx/Weapons.SkillLoadout；空 = 无）。</summary>
	public string SkillLoadoutId { get; }

	/// <summary>弹匣容量（combat.xlsx/Weapons.MagazineSize；-1 = 无限）。</summary>
	public int MagazineSize { get; }

	/// <summary>武器自带的人物属性包（characters.xlsx/StatPacks.PackId；空 = 无）。</summary>
	public string StatPackageId { get; }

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
		string.Concat("Weapon(", DefId.Length > 0 ? DefId : Id.ToString(), ", ", Trigger.ToString(), "/", Delivery.ToString(), ")");
}
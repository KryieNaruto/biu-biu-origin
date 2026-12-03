using System;
using Game.Combat;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data.Content;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>开火路径必须从武器契约读穿透、判定半径与投射物引用</b>（t6 真实缺陷的回归用例）。
/// <para>
/// <b>缺陷形状</b>（<c>FireProjectileSkill</c>，修复前）：
/// </para>
/// <list type="bullet">
/// <item>穿透写死 <c>PierceLeft = 0</c> ⇒ 表里配了穿透的子弹在运行期全部退化成"命中即消耗"，
/// <b>没有任何一条路径读它</b>（红线 13 的死数据列）。</item>
/// <item>判定半径写的是 <c>TryGet&lt;Hurtbox&gt;(ctx.CasterEntity)</c> —— 读的是<b>射手身体</b>的受击盒。
/// 射手是角色时拿到 0.45m（比子弹大一个数量级），射手没有 Hurtbox 时又静默变成 0。</item>
/// </list>
/// <para>
/// T171 最小原型只剩一个战斗武器 <c>rifle_202</c>：Pierce=0、HitRadius=0.05、
/// 投射物 <c>proj_bullet_102</c>、命中特效 <c>fx_impact_light</c>。断言仍逐项读真表，
/// 不拿 C# 常量去比 C# 常量。
/// </para>
/// </summary>
[TestClass]
public sealed class FireSkillReadsContractTests
{
	/// <summary>唯一战斗武器：伤害 / 弹速 / 开火间隔 / 投射物 / 命中特效都必须来自 combat 契约。</summary>
	[TestMethod]
	public void Rifle202_ReportsCombatStatsAndProjectileFromTheRealTable()
	{
		CombatContentTable table = CombatContentTable.Build();
		int slot = table.Index.WeaponSlotOf("rifle_202");
		Assert.AreNotEqual(ContentIndex.NoneSlot, slot, "真表里必须存在武器行 rifle_202");

		WeaponContract contract = table.Index.GetWeapon(slot)!;

		Assert.IsGreaterThan(0f, contract.BaseDamage,
			"rifle_202 的单发伤害必须 > 0：开火快照直接取它，读到 0 会让子弹永远不痛");
		Assert.IsGreaterThan(0f, contract.ProjectileSpeed,
			"rifle_202 的弹速必须来自 combat.xlsx 且 > 0（读到 0 子弹原地不动）");
		Assert.IsGreaterThanOrEqualTo(0f, contract.FireInterval,
			"开火间隔必须来自 combat.xlsx（负值会让武器每帧都能开火）");

		Assert.AreEqual("proj_bullet_102", contract.ProjectileRef.Id,
			"rifle_202 的 ProjectileRef 必须指向 Projectiles.Id = proj_bullet_102");

		// T211：判定半径从武器行移到子弹契约（Projectiles.Radius）。
		int projectileSlot = table.Index.ProjectileSlotOf(contract.ProjectileRef);
		Assert.AreNotEqual(ContentIndex.NoneSlot, projectileSlot,
			"rifle_202 的 ProjectileRef 必须能查到子弹行");
		ProjectileContract projectile = table.Index.GetProjectile(projectileSlot)!;
		Assert.IsGreaterThan(0f, projectile.Radius,
			"子弹判定半径必须 > 0：修复前若射手没有 Hurtbox，这里会静默拿到 0（永远打不中）");
		Assert.IsLessThan(0.45f, projectile.Radius,
			"子弹判定半径必须显著小于角色受击半径 0.45m —— "
			+ "修复前它读的正是射手身体的 0.45m（子弹拖着一个人的判定球在飞）");

		// T198：命中特效不再挂在 Weapons 表上，唯一来源 = 发射方产物的外观包（有弹体看子弹包）。
		int bulletPackSlot = table.Index.ArtPackSlotOf("vp_proj_bullet_small");
		ArtPackContract? bulletPack = table.Index.GetArtPack(bulletPackSlot);
		Assert.IsNotNull(bulletPack,
			"子弹 bullet_102 的外观包 vp_proj_bullet_small 必须在 ArtPacks 索引里");
		Assert.AreEqual("fx_impact_light", bulletPack!.HitVisual.Id,
			"子弹外观包的 HitVisual 必须指向 fx_impact_light（命中特效应由子弹包解析）");
	}

	/// <summary>
	/// 穿透配额**只有一份真源**：<see cref="ProjectileMotion.PierceLeft"/>。
	/// <para>
	/// ★ 2026-11-11（captain 裁定）：原先 <see cref="DamageProfile"/> 上也有一个 <c>PierceLeft</c>，
	/// 本用例过去断言"两者必须同步"。但那个副本**从未被任何运行期逻辑读取**，
	/// 所谓"同步"只是两条赋值语句写同一个值 —— 它不构成契约，只是一个
	/// 「看起来该改这里」的陷阱（红线 11 的变种：同一概念两份存储、只有一份被读）。
	/// 现已删除该字段，本用例改为只钉唯一真源的语义。
	/// </para>
	/// </summary>
	[TestMethod]
	public void PierceQuota_HasASingleSourceOfTruth()
	{
		// 零值 = 命中即消耗（合法起点，不是"未配置"）。
		Assert.AreEqual(0, default(ProjectileMotion).PierceLeft, "ProjectileMotion 的零值必须是「命中即消耗」");
		// 无限穿透用与之不相交的负数哨兵（红线 15）；用 IsLessThan 而不是 AreNotEqual(0, …)，
		// 因为 Infinite 是 const，编译器已证其恒为 -1，`AreNotEqual(0, Infinite)` 是永真断言（MSTEST0032）。
		Assert.IsLessThan(0, ProjectileMotion.Infinite, "无限穿透的哨兵必须为负，才不会与合法值 0 撞（红线 15）");

		// 唯一真源：DamageProfile 上不再存在穿透字段（删掉的东西不该被悄悄加回来）。
		Assert.IsNull(
			typeof(DamageProfile).GetField("PierceLeft"),
			"穿透配额只能存在于 ProjectileMotion；DamageProfile 上再出现同名字段 = 平行契约复发（红线 11）");
	}
}
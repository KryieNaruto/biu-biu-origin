using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T33 回归：开火产出的子弹必须带视图组件。</b>
/// <para>
/// <b>为什么这条用例必须存在</b>：<c>FireProjectileSkill</c> 是技能直接 <c>CreateDeferred</c> 造子弹的，
/// 不走内容工厂；而宿主的 <c>VisualBridge</c> 只对带 <c>&lt;View&gt;</c> 的实体租节点。
/// 于是只要子弹的组件清单里漏了 <c>View</c> / <c>ViewAppearance</c>，走的就是"ECS 里在飞、
/// 画面上什么都没有"的隐身弹道 —— 而**计数、冷却、命中、扣血全都正常**，
/// 编译器、架构守卫、既有整链用例一个都不会红。这类缺陷只能靠"组件在不在"的断言钉住。
/// </para>
/// <para>
/// 这条用例同时钉住外观槽位号：子弹必须按武器契约的 ProjectileRef 选真实外观槽位
/// （<see cref="VisualSlotIds.ProjectileBase"/> + Objects 槽位），而不是所有子弹共用占位箭头。
/// </para>
/// </summary>
[TestClass]
public sealed class ProjectileVisibilityTests
{
	/// <summary>
	/// <b>扣一次左键扳机 → 场上恰好一颗子弹 → 它必须带 View 与「武器投射物」的真实 ViewAppearance。</b>
	/// <para>
	/// <b>为什么断言 <c>View.Slot == 0</c> 而不是 <c>&gt; 0</c></b>：槽位由宿主的视图桥在管线里分配，
	/// 测试台架不跑视图桥（那是 <c>Game.Host</c> 的活）。技能阶段只负责把 <c>View</c> 组件的默认值挂上去
	/// （<c>Slot = 0</c> = 还没租），租不租是桥的事。若在这里断言 <c>&gt; 0</c>，测的就不是技能、而是桥。
	/// </para>
	/// </summary>
	[TestMethod]
	public void FiredBullet_CarriesViewAndWeaponProjectileAppearance()
	{
		using var rig = new CombatChainRig();

		// 1) 造一个持远程武器的角色（与既有整链用例同一条装配路径，不手搓组件）。
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

		// 2) 瞄准 + 扣扳机。方向沿用既有用例的约定：+Z 是角色/子弹前方。
		rig.Aim(hero, Vector3.UnitZ);
		var cast = rig.PullTrigger(hero);
		Assert.IsTrue(cast.Success, "扳机必须能扣下去（失败原因：" + cast.Failure.ToString() + "）");

		// 3) 一次开火恰好产出一颗子弹。
		List<Entity> bullets = rig.Projectiles();
		Assert.AreEqual(1, bullets.Count, "一次开火必须恰好产出一颗子弹");
		Entity bullet = bullets[0];

		// 4) 子弹必须带 View：没有它视图桥永远不租节点，子弹就是隐身的。
		Assert.IsTrue(rig.World.TryGet<View>(bullet, out View view),
			"子弹必须带 View —— 否则 VisualBridge 按 <View> 查询时永远轮不到它（T33 根因）");
		Assert.AreEqual(0, view.Slot,
			"技能阶段还没租视图，View.Slot 必须是 0（槽位由宿主视图桥分配，测试里不跑桥）");

		// 5) 子弹必须带 ViewAppearance，且槽位来自武器契约的 ProjectileRef（不是占位箭头）。
		Assert.IsTrue(rig.World.TryGet<ViewAppearance>(bullet, out ViewAppearance appearance),
			"子弹必须带 ViewAppearance —— 只有 View 没有外观，节点租出来了也不知道画什么");

		Assert.IsTrue(rig.World.TryGet<WeaponState>(hero, out WeaponState weapon),
			"英雄必须带 WeaponState（装配期编址后的武器槽位）");
		// 测试台架的武器来源只实现了数值查询，ContractSlot 保持 NoContractSlot；
		// 与 FireProjectileSkill 一致：槽位查不到时按武器行 id 经关联表再查一次。
		bool resolved = rig.Contracts.TryResolve(weapon.ContractSlot, out WeaponContract? contract);
		if (!resolved)
		{
			string? heroWeaponId = rig.Content.WeaponOfActor(CharacterContentSet.HeroDefaultVariantId);
			Assert.IsNotNull(heroWeaponId, "英雄必须配了武器行");
			resolved = rig.Contracts.TryResolveByDefId(heroWeaponId!, out contract);
		}
		Assert.IsTrue(resolved, "英雄的武器必须能解析出 combat 契约");
		int projectileSlot = rig.Contracts.Index.ProjectileSlotOf(contract!.ProjectileRef);
		int expectedSlot = VisualSlotIds.ProjectileBase + projectileSlot;

		Assert.AreEqual(expectedSlot, appearance.VisualSlotIndex,
			"子弹外观槽位必须是 ProjectileBase + 武器契约投射物的 Projectiles 槽位");
		Assert.AreNotEqual(VisualSlotIds.ProjectilePlaceholder, expectedSlot,
			"真实投射物槽位不能退化成占位箭头（否则本用例证明不了任何事）");

		// 外观包槽位来自 ProjectileContract.ArtPack（T197：不再经过 Objects.VisualPack）。
		ProjectileContract projectile = rig.Contracts.Index.GetProjectile(projectileSlot)!;
		Assert.AreEqual(rig.Contracts.Index.ArtPackSlotOf(projectile.ArtPack), appearance.ArtPackSlot,
			"子弹外观包槽位必须来自 ProjectileContract.ArtPack");
	}

	/// <summary>
	/// <b>每把发射投射物的武器，其 ProjectileRef 都必须解析到「有模型的」外观包。</b>
	/// <para>
	/// 技能路径只负责把契约的投射物翻译成槽位；槽位背后有没有模型取决于数据。
	/// 这条用例从真生成物出发，钉住「武器 → Projectiles → ArtPack → ModelPath」整条链，
	/// 避免某个武器配了 ProjectileRef 却指向空外观包（运行期静默回退箭头，不报错）。
	/// </para>
	/// </summary>
	[TestMethod]
	public void EveryProjectileWeapon_ResolvesToVisualPackWithModel()
	{
		CombatContentTable table = CombatContentTable.Build();
		GeneratedContentSheet sheet = GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory())
			.RequireSheet("combat", "ArtPacks");
		CombatVisualPackCatalog packs = CombatVisualPackCatalog.FromSheet(sheet);
		ContentIndex index = table.Index;

		int checkedWeapons = 0;
		for (int slot = 0; slot < index.WeaponCount; slot++)
		{
			WeaponContract? weapon = index.GetWeapon(slot);
			if (weapon is null || weapon.Delivery != WeaponDelivery.Projectile)
			{
				continue;
			}
			checkedWeapons++;

			Assert.IsFalse(weapon.ProjectileRef.IsEmpty,
				$"武器 '{weapon.DefId}'（槽位 {slot}）是投射物武器，ProjectileRef 不能为空");

			int projectileSlot = index.ProjectileSlotOf(weapon.ProjectileRef);
			Assert.AreNotEqual(ContentIndex.NoneSlot, projectileSlot,
				$"武器 '{weapon.DefId}' 的 ProjectileRef 查不到 Projectiles 行");

			ProjectileContract projectile = index.GetProjectile(projectileSlot)!;
			string packId = projectile.ArtPack;
			Assert.IsFalse(string.IsNullOrEmpty(packId),
				$"武器 '{weapon.DefId}' 的投射物（槽位 {projectileSlot}）没配 ArtPack");

			Assert.IsTrue(packs.TryGet(packId, out VisualPackSpec spec),
				$"武器 '{weapon.DefId}' 的投射物外观包 '{packId}' 不存在");
			Assert.IsFalse(string.IsNullOrEmpty(spec.ModelPath),
				$"武器 '{weapon.DefId}' 的投射物外观包 '{packId}' 没有 ModelPath");
			Assert.IsTrue(spec.ModelPath.StartsWith("res://assets/models/", StringComparison.Ordinal),
				$"武器 '{weapon.DefId}' 的投射物模型路径 '{spec.ModelPath}' 不在 res://assets/models/ 下");
		}

		Assert.IsTrue(checkedWeapons > 0, "combat 内容里必须至少有一把投射物武器");
	}
}
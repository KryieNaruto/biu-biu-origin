using System;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Content.Factory
{
	/// <summary>
	/// <b>「视觉组件齐备」验收用例组</b>：钉住「凡是由工厂造出来的实体，必定带 <see cref="View"/> + <see cref="ViewAppearance"/>」。
	/// <para>
	/// <b>T197 起 <c>Objects</c> 表已删除</b>：每个产物（子弹 / 特效）的外观直接来自各自契约的 <c>ArtPack</c> 列，
	/// 不再有「物件原型」这一层。本组用例因此只覆盖 <see cref="ContentSpawner"/> 现存的两条造实体入口
	/// （<c>TrySpawnProjectile</c> / <c>TrySpawnEffect</c>）。
	/// </para>
	/// <para>
	/// <b>为什么钉在工厂层而不是渲染层</b>：渲染层是通用的 —— 只要组件里有外观槽位它就能画。
	/// 漏的是「谁往组件里写字」。守卫点必须放在<b>唯一的造实体入口</b>（<c>ContentSpawner</c>）上：
	/// 将来新增产物类型，走这个工厂就自动被本组用例覆盖。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class AppearanceCoverageTests
	{
		/// <summary>
		/// 一份最小内容表：一颗子弹 + 一个特效，各自显式指向一个外观包，外加一把源武器。
		/// <para>源武器只用于满足 <c>ContentSpawner.TrySpawnProjectile</c> 的「必须能从发射者读到 WeaponState」前置，
		/// 本组用例仍只关心「造出来有没有视觉」。</para>
		/// </summary>
		private static ContentIndex BuildIndex()
		{
			var index = new ContentIndex { Name = "appearance-test" };

			index.RegisterArtPack(new ArtPackContract(0, "pack_bullet"));
			index.RegisterArtPack(new ArtPackContract(1, "pack_effect"));

			index.RegisterProjectile(new ProjectileContract(
				id: 0,
				defId: "bullet_visual",
				motion: ProjectileMotionKind.Straight,
				radius: 0.05f,
				artPack: "pack_bullet"));

			// 特效的外观同样来自契约 ArtPack（T197：不再经过 Objects.VisualPack）。
			index.RegisterEffect(new EffectContract(
				id: 0,
				defId: "effect_visual",
				lifetimeSeconds: 1f,
				artPack: "pack_effect"));

			index.RegisterWeapon(new WeaponContract(
				id: 0,
				defId: "weapon_appearance_test",
				baseDamage: 5f,
				projectileSpeed: 20f,
				range: 10f,
				projectileRef: ContentRef.To("bullet_visual")));

			return index;
		}

		/// <summary>建一个世界 + 内容表。</summary>
		private static (World World, ContentIndex Index, ContentSpawner Spawner) BuildRig()
		{
			ContentIndex index = BuildIndex();
			var world = new World(chunkCapacity: 64);
			var spawner = new ContentSpawner(world, index);
			return (world, index, spawner);
		}

		/// <summary>
		/// <b>中心用例</b>：两种产物都必须同时带 <see cref="View"/> 与 <see cref="ViewAppearance"/>，
		/// 且外观槽位 / 外观包槽位与内容表一致。
		/// </summary>
		[TestMethod]
		public void EverySpawnedEntity_CarriesViewAndAppearance()
		{
			(World world, ContentIndex index, ContentSpawner spawner) = BuildRig();

			int bulletSlot = index.ProjectileSlotOf("bullet_visual");
			int effectSlot = index.EffectSlotOf("effect_visual");
			Assert.AreNotEqual(ContentIndex.NoneSlot, bulletSlot, "子弹契约必须已注册");
			Assert.AreNotEqual(ContentIndex.NoneSlot, effectSlot, "特效契约必须已注册");

			int weaponSlot = index.WeaponSlotOf("weapon_appearance_test");
			Assert.AreNotEqual(ContentIndex.NoneSlot, weaponSlot, "源武器必须已注册");
			Entity shooter = world.Create(new WeaponState { ContractSlot = weaponSlot });
			world.Commands.Flush();

			Assert.IsTrue(spawner.TrySpawnProjectile(
				bulletSlot, NVector3.Zero, NVector3.UnitX, TeamId.Player,
				Entity.None, shooter, 0, 1f, DamageType.Kinetic, out Entity bullet), "子弹必须造得出来");
			Assert.IsTrue(spawner.TrySpawnEffect(effectSlot, NVector3.Zero, 1f, out Entity effect),
				"特效必须造得出来");

			// 延迟创建的命令在帧末提交；本用例直接冲刷，把「帧末才存在」的实体变成真实体。
			world.Commands.Flush();

			// 子弹的视觉槽位 = ProjectileBase + 子弹槽位号（ContentSpawner.FillAppearance 的唯一约定）。
			AssertMirrored(world, bullet, "子弹",
				VisualSlotIds.ProjectileBase + bulletSlot, index.ArtPackSlotOf("pack_bullet"));
			// 特效键 = EffectBase + 特效契约槽位，样式由 CharacterSession.RegisterEffectStyles 注册。
			AssertMirrored(world, effect, "特效",
				VisualSlotIds.EffectBase + effectSlot, index.ArtPackSlotOf("pack_effect"));
		}

		/// <summary>断言实体同时具备 View 与 ViewAppearance，且两个槽位等于期望值。</summary>
		private static void AssertMirrored(
			World world, Entity entity, string label, int expectedVisualSlot, int expectedArtPackSlot)
		{
			Assert.IsTrue(world.Has<View>(entity), $"{label}必须带 View 组件（否则宿主不会给它租视图节点）");
			Assert.IsTrue(world.Has<ViewAppearance>(entity),
				$"{label}必须带 ViewAppearance 组件（否则宿主不知道该画成什么样）");

			View view = world.Get<View>(entity);
			Assert.AreEqual(0, view.Slot,
				$"{label}出生时 View.Slot 必须是 0（= 还没租节点，由宿主 VisualBridge 分配），实际 {view.Slot}");

			ViewAppearance appearance = world.Get<ViewAppearance>(entity);
			Assert.AreEqual(expectedVisualSlot, appearance.VisualSlotIndex,
				$"{label}的视觉槽位应为 {expectedVisualSlot}，实际 {appearance.VisualSlotIndex}");
			Assert.AreEqual(expectedArtPackSlot, appearance.ArtPackSlot,
				$"{label}的外观包槽位必须来自契约 ArtPack，实际 {appearance.ArtPackSlot}");
			Assert.AreNotEqual(ContentIndex.NoneSlot, expectedArtPackSlot,
				$"{label}的测试外观包必须真的注册进索引（否则断言的是未解析而不是已解析）");
		}

		/// <summary>
		/// 契约没给 ArtPack 时（老数据 / 未配置），实体仍然必须有 <c>ViewAppearance</c>，
		/// 只是外观包槽位为「未解析」——表现层据此回退白模，而不是让实体整个隐身。
		/// <para>这条把「有意为白模」与「忘了接视觉」区分开：前者组件在、后者组件缺。</para>
		/// </summary>
		[TestMethod]
		public void MissingArtPack_StillCarriesAppearance_MarkedUnresolved()
		{
			var index = new ContentIndex { Name = "no-visual" };
			index.RegisterProjectile(new ProjectileContract(
				id: 0,
				defId: "bullet_blank",
				radius: 0.05f));

			index.RegisterWeapon(new WeaponContract(
				id: 0,
				defId: "weapon_blank_test",
				baseDamage: 1f,
				projectileSpeed: 10f,
				// T211：子弹寿命由「射程 / 弹速」推导，Range 为 0 时 ContentSpawner 明确拒绝造弹。
				range: 10f,
				projectileRef: ContentRef.To("bullet_blank")));

			var world = new World(chunkCapacity: 64);
			var spawner = new ContentSpawner(world, index);

			int weaponSlot = index.WeaponSlotOf("weapon_blank_test");
			Entity shooter = world.Create(new WeaponState { ContractSlot = weaponSlot });
			world.Commands.Flush();

			Assert.IsTrue(spawner.TrySpawnProjectile(
				index.ProjectileSlotOf("bullet_blank"), NVector3.Zero, NVector3.UnitX, TeamId.Player,
				Entity.None, shooter, 0, 1f, DamageType.Kinetic, out Entity bullet));
			world.Commands.Flush();

			Assert.IsTrue(world.Has<ViewAppearance>(bullet),
				"即使契约没配外观包，也必须带 ViewAppearance —— 区分「有意白模」与「忘了接」");
			Assert.AreEqual(ContentIndex.NoneSlot, world.Get<ViewAppearance>(bullet).ArtPackSlot,
				"未配置外观包时必须是 NoneSlot（未解析），表现层据此回退白模");
		}
	}
}
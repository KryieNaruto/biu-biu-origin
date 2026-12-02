using System;
using System.Collections.Generic;
using System.IO;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <b>端到端回归</b>：真实 <c>combat.xlsx</c> → <see cref="ContentBinder"/> → <see cref="ContentIndex"/>
/// → <see cref="EcsObjectFactory"/> / <see cref="ContentSpawner"/> → 世界里的实体组件集合。
/// <para>
/// 最小可玩原型只剩一条武器（<c>rifle_202</c>）与一颗子弹（<c>proj_bullet_102</c> / <c>bullet_102</c>），
/// 所以这里只保留「武器射出子弹」这一条闭环 —— 它仍然横跨绑定器与工厂两层，
/// 能抓住列名漂移、引用指向错表、契约没挂上物件这类断链。
/// </para>
/// </summary>
[TestClass]
public sealed class ContentPlayLoopTests
{
	/// <summary>固定随机源：本文件全部走字面量规则值，随机只用于契约里可能出现的 rand。</summary>
	private static readonly FixedRandom Random = new FixedRandom(0.5f);

	/// <summary>
	/// <b>组合闭环：武器射出子弹</b>。
	/// <para>
	/// 用真表绑出来的内容集驱动 <see cref="EcsObjectFactory"/>，对 <c>rifle_202</c> 铸造一次，
	/// 产出的实体必须是一颗<b>会飞的子弹</b>（带 <see cref="ProjectileMotion"/>），
	/// 且它的子弹契约就是 <c>proj_bullet_102</c>（<c>Objects.Projectile</c> 指向 <c>bullet_102</c>）。
	/// </para>
	/// </summary>
	[TestMethod]
	public void WeaponCastingProjectile_ProducesBulletEntityFromRealTable()
	{
		ContentSet set = RealContent();
		int rifleSlot = set.Index.WeaponSlotOf("rifle_202");
		Assert.IsTrue(rifleSlot >= 0, "真表里应有武器 rifle_202。");

		WeaponContract rifle = set.Index.GetWeapon(rifleSlot)!;
		Assert.AreEqual(WeaponDelivery.Projectile, rifle.Delivery, "rifle_202 的 Delivery 应为 Projectile。");
		Assert.AreEqual("bullet_102", rifle.Projectile.Id, "rifle_202 的 ProjectileRef 应指向 bullet_102。");

		var rig = BuildRig(set);
		var request = new CastRequest(
			source: Entity.None,
			origin: new NVector3(1f, 0f, 2f),
			aimDirection: NVector3.UnitZ,
			team: TeamId.Player,
			weaponSlotId: rifleSlot,
			manaAvailable: 1f);

		Assert.IsTrue(rig.Factory.TryCast(in request, out Entity produced), "铸造应成功产出实体。");
		rig.World.Commands.Flush();

		Assert.IsTrue(rig.World.IsAlive(produced), "产物必须真的落地到世界里。");
		Assert.IsTrue(rig.World.Has<ProjectileMotion>(produced), "武器射出的子弹必须带弹道运动学（否则永远不会飞/到期）。");

		// 产物挂的契约必须与引用口径一致（按物件 id 登记，否则运行期查不到槽位）。
		ContentSlot slot = rig.World.Get<ContentSlot>(produced);
		Assert.AreEqual("bullet_102", set.Index.ProjectileIdOf(slot.ContractSlot),
			"产物契约应是 bullet_102（引用列按物件 id 指子弹，契约主键与引用口径一致）。");
	}

	/// <summary>
	/// <b>数据可达性</b>：<c>rifle_202</c> 的 <c>Weapons.ProjectileRef</c> 指向的物件与
	/// <c>Objects.Projectile</c> 完全对得上，且索引里能取到子弹契约 ——
	/// 也就是"枪里有子弹、子弹能被打出去"这条路没有被外键体系挡死。
	/// </summary>
	[TestMethod]
	public void WeaponHoldingProjectileContract_IsReachableThroughIndex()
	{
		ContentSet set = RealContent();

		int checkedCount = 0;
		for (int weaponSlot = 0; weaponSlot < set.Index.WeaponCount; weaponSlot++)
		{
			WeaponContract weapon = set.Index.GetWeapon(weaponSlot)!;
			if (weapon.Projectile.IsEmpty)
			{
				continue;
			}

			int objectSlot = set.Index.ObjectSlotOf(set.Index.WeaponIdOf(weaponSlot));
			Assert.IsTrue(objectSlot >= 0, "武器 '" + weapon.DefId + "' 的物件行必须能在索引里找到。");

			ObjectArchetype archetype = set.Index.GetObject(objectSlot)!;
			Assert.IsFalse(archetype.Projectile.IsEmpty,
				"武器 '" + weapon.DefId + "' 填了 ProjectileRef，它的物件行也应填 Projectile 列（两表口径必须一致）。");
			Assert.IsNotNull(archetype.ProjectileContract,
				"物件 '" + archetype.Id + "' 应挂上已绑定的子弹契约，而不是空引用。");
			Assert.AreEqual(archetype.Projectile.Id, weapon.Projectile.Id,
				"武器与物件的子弹引用必须指向同一颗（否则打出去的东西和物件上挂的不是一回事）。");
			checkedCount++;
		}

		Assert.IsTrue(checkedCount > 0, "真表里应至少有一把带子弹契约的武器。");
	}

	// ─────────────────────────────────────────────────────────────
	// 装配
	// ─────────────────────────────────────────────────────────────

	private sealed class Rig
	{
		public World World = null!;
		public ContentIndex Index = null!;
		public EcsObjectFactory Factory = null!;
	}

	/// <summary>用真表构造内容集：读 combat.xlsx 五张表 → 绑定器 → 运行时内容集。</summary>
	private static ContentSet RealContent()
	{
		XlsxReader reader = XlsxReader.Open(CombatXlsxPath());
		return ContentBinder.BuildFrom(
			ReadTable(reader, "Tags"),
			ReadTable(reader, "Objects"),
			ReadTable(reader, "Weapons"),
			ReadTable(reader, "Projectiles"),
			ReadTable(reader, "StatPacks"),
			packages: null);
	}

	/// <summary>
	/// 把一张 sheet 读成 <see cref="ContentTable"/>：第 1 行是表头，数据从第 6 行起
	/// （表头前三行是策划说明、第 4 行是字段规约、第 5 行是 #data 标记，见 docs/rules/04 §5.2）。
	/// </summary>
	private static ContentTable ReadTable(XlsxReader reader, string sheetName)
	{
		const int DataStartRowIndex = 5;   // arch-ok: Excel 四行表头 + #data 标记行的结构常量

		string[][] grid = reader.ReadSheet(sheetName);
		var columns = new List<string>();
		if (grid.Length > 0)
		{
			for (int c = 0; c < grid[0].Length; c++)
			{
				string name = grid[0][c].Trim();
				if (name.Length > 0)
				{
					columns.Add(name);
				}
			}
		}

		var rows = new List<ContentRow>();
		for (int r = DataStartRowIndex; r < grid.Length; r++)
		{
			string[] line = grid[r];
			bool any = false;
			for (int c = 0; c < line.Length; c++)
			{
				if (!string.IsNullOrWhiteSpace(line[c]))
				{
					any = true;
					break;
				}
			}
			if (!any)
			{
				continue;
			}

			var cells = new Dictionary<string, string>(StringComparer.Ordinal);
			for (int c = 0; c < columns.Count && c < line.Length; c++)
			{
				cells[columns[c]] = line[c] ?? string.Empty;
			}
			rows.Add(new ContentRow(sheetName, r + 1, cells));
		}
		return new ContentTable(sheetName, columns, rows);
	}

	/// <summary>从测试产物目录往上找仓库根（以 data/excel/combat.xlsx 存在为标志）。</summary>
	private static string CombatXlsxPath()
	{
		DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			string candidate = Path.Combine(dir.FullName, "data", "excel", "combat.xlsx");
			if (File.Exists(candidate))
			{
				return candidate;
			}
			dir = dir.Parent;
		}
		throw new InvalidOperationException("找不到 data/excel/combat.xlsx —— 测试需从仓库根运行。");
	}

	/// <summary>把内容集接成一套可铸造的世界：世界 + 工厂。</summary>
	private static Rig BuildRig(ContentSet set)
	{
		var world = new World(chunkCapacity: 64);
		var spawner = new ContentSpawner(world, set.Index);
		var factory = new EcsObjectFactory(spawner, set.Index, Random);

		return new Rig
		{
			World = world,
			Index = set.Index,
			Factory = factory,
		};
	}

	/// <summary>恒定随机源（本文件全部走字面量规则值）。</summary>
	private sealed class FixedRandom : IRandomProvider
	{
		private readonly float _value;

		public FixedRandom(float value) => _value = value;

		public int NextInt(int minInc, int maxExc) => minInc;

		public float NextFloat() => _value;

		public IRandomProvider Fork(int salt) => this;
	}
}
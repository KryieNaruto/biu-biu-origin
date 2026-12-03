using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	/// <summary>
	/// 「人物选择面板」数据层的验收组：把"哪些角色能选、选中的角色长什么样"钉成可回归的形状。
	/// <para>
	/// <b>本组要证明什么</b>：
	/// </para>
	/// <list type="number">
	/// <item>清单<b>恰好覆盖</b>内容集里的每一个 Player 定义，不多不少、不重复；</item>
	/// <item>非 Player（怪物/精英）一个都不进清单；</item>
	/// <item>可玩判定 == 装配清单里有没有它的变体行；不可玩必须带原因；</item>
	/// <item>可玩的角色都带着正数数值与武器（面板不会画出"血量 0 / 没枪"的空壳）。</item>
	/// </list>
	/// <para>
	/// <b>刻意不写死数量</b>：角色数会随数据增删变化，硬编码 7/5 的用例在加一行数据时就假红。
	/// 这里只断言"与内容集的结构关系"，实际数量只出现在断言消息里供人看。
	/// </para>
	/// </summary>
	[TestClass]
	public class CharacterSelectCatalogTests
	{
		/// <summary>每个用例各自构建一份内容集（BuildBuiltinV1 不许重复构建，因此不能共享实例）。</summary>
		private static CharacterContentSet NewContent() => new CharacterContentSet().BuildBuiltinV1();

		/// <summary>combat 武器契约源（T193 起武器唯一真源在 combat 侧）。</summary>
		private static Game.Core.Content.IWeaponContractSource Contracts() =>
			new Game.Data.Content.ContentIndexWeaponContracts(Game.Data.Content.CombatContentTable.Build().Index);

		/// <summary>内容集里全部 Player 定义的 id（按定义注册顺序）。</summary>
		private static List<string> PlayerIdsInContent(CharacterContentSet content)
		{
			var ids = new List<string>();
			for (int i = 0; i < content.Definitions.Count; i++)
			{
				ActorDefinition def = content.Definitions.Get(i)!;
				if (def.Kind == ActorKind.Player)
				{
					ids.Add(def.Id);
				}
			}
			return ids;
		}

		// ─────────────────────────────────────────────────────────────
		// ① 覆盖：每个 Player 定义恰好一次
		// ─────────────────────────────────────────────────────────────
		[TestMethod]
		public void Catalog_CoversEveryPlayerDefinitionExactlyOnce()
		{
			CharacterContentSet content = NewContent();
			IReadOnlyList<CharacterSelectEntry> catalog = CharacterSelectCatalog.Build(content, Contracts());

			List<string> expected = PlayerIdsInContent(content);

			// 逐项相等：数量先比（少收/漏收），内容再比（错收）。
			Assert.AreEqual(expected.Count, catalog.Count,
				$"清单条数应与 Player 定义数一致。清单={catalog.Count}，定义={expected.Count}。");

			var seen = new HashSet<string>(StringComparer.Ordinal);
			for (int i = 0; i < catalog.Count; i++)
			{
				string id = catalog[i].Id;
				Assert.IsTrue(seen.Add(id), $"清单出现重复 id '{id}'（同一角色只应有一条）");
				Assert.IsTrue(expected.Contains(id), $"清单里多出了非 Player 的 id '{id}'");
			}

			for (int i = 0; i < expected.Count; i++)
			{
				Assert.IsTrue(seen.Contains(expected[i]),
					$"Player 定义 '{expected[i]}' 没有出现在清单里（漏收）");
			}
		}

		// ─────────────────────────────────────────────────────────────
		// ② 排除：怪物 / 精英不进清单
		// ─────────────────────────────────────────────────────────────
		[TestMethod]
		public void Catalog_ExcludesNonPlayerDefinitions()
		{
			CharacterContentSet content = NewContent();
			IReadOnlyList<CharacterSelectEntry> catalog = CharacterSelectCatalog.Build(content, Contracts());

			// 找一个确定非 Player 的 id 做反证（不写死具体是哪只怪：扫内容集取第一个非 Player）。
			string? nonPlayerId = null;
			for (int i = 0; i < content.Definitions.Count; i++)
			{
				ActorDefinition def = content.Definitions.Get(i)!;
				if (def.Kind != ActorKind.Player)
				{
					nonPlayerId = def.Id;
					break;
				}
			}

			// T171 最小原型：内容集里只剩 first_hero 一个 Player、没有怪物。此时本用例无对象可反证，
			// 直接通过（保留用例本身，等数据恢复后自动重新生效）。
			if (nonPlayerId is null)
			{
				return;
			}

			for (int i = 0; i < catalog.Count; i++)
			{
				Assert.AreNotEqual(nonPlayerId, catalog[i].Id,
					$"非 Player 定义 '{nonPlayerId}' 不应出现在人物选择清单里");
			}
		}

		// ─────────────────────────────────────────────────────────────
		// ③ 可玩判定 == 装配清单里有变体行；不可玩必须带原因
		// ─────────────────────────────────────────────────────────────
		[TestMethod]
		public void Playability_MatchesAssemblyRegistry()
		{
			CharacterContentSet content = NewContent();
			IReadOnlyList<CharacterSelectEntry> catalog = CharacterSelectCatalog.Build(content, Contracts());

			for (int i = 0; i < catalog.Count; i++)
			{
				CharacterSelectEntry entry = catalog[i];
				bool hasAssembly = content.Assemblies.Find(entry.Id) is not null;

				Assert.AreEqual(hasAssembly, entry.Playable,
					$"'{entry.Id}' 的 Playable 应等于「装配清单里是否有变体行」（实际装配={hasAssembly}）");

				if (entry.Playable)
				{
					Assert.AreEqual(string.Empty, entry.DisabledReason,
						$"可玩角色 '{entry.Id}' 不应带禁用原因");
				}
				else
				{
					Assert.IsFalse(string.IsNullOrEmpty(entry.DisabledReason),
						$"不可玩角色 '{entry.Id}' 必须给出禁用原因（不能空着让人猜）");
				}
			}
		}

		// ─────────────────────────────────────────────────────────────
		// ④ 可玩条目：数值与武器来自数据、均须为正
		// ─────────────────────────────────────────────────────────────
		[TestMethod]
		public void PlayableEntries_CarryStatsAndWeaponFromData()
		{
			CharacterContentSet content = NewContent();
			IReadOnlyList<CharacterSelectEntry> catalog = CharacterSelectCatalog.Build(content, Contracts());

			int playableCount = 0;
			for (int i = 0; i < catalog.Count; i++)
			{
				CharacterSelectEntry entry = catalog[i];
				if (!entry.Playable)
				{
					continue;
				}
				playableCount++;

				Assert.IsTrue(entry.HpMax > 0f, $"'Playable' 角色 '{entry.Id}' 的 HpMax 必须 > 0（实际 {entry.HpMax}）");
				Assert.IsTrue(entry.MoveSpeed > 0f, $"可玩角色 '{entry.Id}' 的 MoveSpeed 必须 > 0（实际 {entry.MoveSpeed}）");
				Assert.IsFalse(string.IsNullOrEmpty(entry.WeaponId), $"可玩角色 '{entry.Id}' 必须有武器 id");
				Assert.IsTrue(entry.WeaponDamage > 0f, $"可玩角色 '{entry.Id}' 的武器伤害必须 > 0（实际 {entry.WeaponDamage}）");
				Assert.IsTrue(entry.WeaponCooldown > 0f, $"可玩角色 '{entry.Id}' 的武器冷却必须 > 0（实际 {entry.WeaponCooldown}）");
			}

			Assert.IsTrue(playableCount > 0, "内置内容里应至少有一个可玩角色（有装配行），否则选择面板是空的");
		}

		/// <summary>
		/// <b>武器数值来自 combat 契约</b>：面板里的伤害 / 射击间隔必须逐值等于
		/// <c>combat.xlsx/Weapons</c> 的契约（伤害 12、间隔 0.14），而不是 characters 侧任何副本。
		/// <para>
		/// T193 删除了 <c>characters.xlsx/Weapons</c>，武器 id 直接是 combat id。本用例钉住
		/// 「面板 → 契约」这条唯一路径：若有人再引入第二份武器数值，这两个断言会当场红。
		/// </para>
		/// </summary>
		[TestMethod]
		public void PlayableFirstHero_WeaponNumbersComeFromCombatContract()
		{
			CharacterContentSet content = NewContent();
			IReadOnlyList<CharacterSelectEntry> catalog = CharacterSelectCatalog.Build(content, Contracts());

			CharacterSelectEntry? hero = null;
			for (int i = 0; i < catalog.Count; i++)
			{
				if (string.Equals(catalog[i].Id, "first_hero", StringComparison.Ordinal))
				{
					hero = catalog[i];
					break;
				}
			}

			Assert.IsNotNull(hero, "内置内容必须包含可玩角色 first_hero");
			Assert.AreEqual("rifle_202", hero!.Value.WeaponId,
				"first_hero 的武器 id 必须直接是 combat 武器 id");
			Assert.AreEqual(12f, hero.Value.WeaponDamage, 1e-4f,
				"武器伤害必须来自 combat 契约（12）");
			Assert.AreEqual(0.14f, hero.Value.WeaponCooldown, 1e-4f,
				"武器射击间隔必须来自 combat 契约 FireDelay（0.14）");
		}
	}
}
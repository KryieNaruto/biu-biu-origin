using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters;

/// <summary>
/// <b>「最基础的一套测试组件」回归组</b>。
/// <para>
/// 这是个旧会话（<c>monster-arsenal</c>）遗留用例的**当前架构适配版**。原用例建立在
/// <c>CharacterSkillSpec.Kind/WeaponId/ProjectileId</c> 与 <c>goblin_grunt / goblin_archer / ogre_brute</c>
/// 三个已下线角色之上，T193–T221 之后那些字段与内容都已删除，因此只保留**今天仍然成立**的三条判据：
/// </para>
/// <list type="number">
/// <item>生成物里的技能槽必须有包级行（否则宿主把它当空槽，冷却走完却不出弹 —— 这是当年最贵的静默失效）；</item>
/// <item>角色「有没有武器」必须与左键技能动作一致：有武器 ⇒ <see cref="SkillAction.WeaponAttack"/>，
///       空手 ⇒ 不是 WeaponAttack（空手开枪同样是静默失效）；</item>
/// <item>武器投送方式必须与 <c>ProjectileRef</c> 一致：远程必须挂子弹，近战必须显式不挂。</item>
/// </list>
/// <para>
/// <b>为什么写成测试而不是靠人看表</b>：上面每一条失效都不报错、不掉帧、不崩溃，编译与架构守卫都发现不了。
/// </para>
/// <para>
/// <b>判据只挂在定义上</b>：遍历生成物里的**全部**角色（不写死任何角色 id），新增角色自动纳入。
/// </para>
/// </summary>
[TestClass]
public sealed class ArsenalChainRegressionTests
{
	/// <summary>运行期唯一内容入口（生成物）；不依赖外部进程，与 <c>PresetRowCompletenessTests</c> 同源。</summary>
	private static CharacterContentSet NewGenerated() => CharacterContentSet.BuildFromGeneratedFiles();

	/// <summary>遍历生成物里的全部角色定义（槽位顺序）。</summary>
	private static IEnumerable<ActorDefinition> Actors(CharacterContentSet content)
	{
		for (int i = 0; i < content.Definitions.Count; i++)
		{
			ActorDefinition? definition = content.Definitions.Get(i);
			if (definition is not null)
			{
				yield return definition;
			}
		}
	}

	/// <summary>角色「武器」列（Actors.Weapon → 变体 WeaponRowId；空 = 空手）。</summary>
	private static string WeaponColumnOf(CharacterContentSet content, string actorId) =>
		content.Assemblies.FindVariantSpec(actorId)?.WeaponRowId ?? string.Empty;

	/// <summary>左键槽位号（2 = PrimaryAttack）。</summary>
	private static int PrimaryAttackSlot => CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack);

	// ─────────────────────────────────────────────────────────────
	// ① 技能槽不得退化成「只有全局行」的空槽（NullSkill 类静默失效的当前守卫）
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void GeneratedContent_EverySlotHasPackageLevelRow_NoSkillStarvation()
	{
		CharacterContentSet content = NewGenerated();

		// 主动把每个角色的 5 个槽都查一遍 —— 不查的话 ContentIssueCount 永远是 0，
		// 这条用例就成了空跑。查询本身就是让「缺包级行」这条警告有机会被记下来。
		int queriedRows = 0;
		foreach (ActorDefinition definition in Actors(content))
		{
			for (int slot = CharacterSkillSpecs.MinSlotNumber;
				 slot <= CharacterSkillSpecs.MaxSlotNumber;
				 slot++)
			{
				if (content.SkillRowOf(definition.SkillLoadoutId, slot) is not null)
				{
					queriedRows++;
				}
			}
		}

		Assert.IsGreaterThan(0, queriedRows, "生成物里必须至少有一行技能数据（否则本用例是无意义的空跑）。");
		Assert.AreEqual(0, content.ContentIssueCount,
			"生成物存在「只有全局行、没有包级行」的技能槽 —— 宿主会把它当空槽，表现为冷却走完却不出弹。");
		Assert.AreEqual(0, content.Warnings.Count,
			"生成物装配过程中产生了警告：" + string.Join(" | ", content.Warnings));
	}

	// ─────────────────────────────────────────────────────────────
	// ② 「有没有武器」↔ 左键技能动作：双向一致
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void GeneratedContent_WeaponPresence_MatchesPrimaryAttackAction()
	{
		CharacterContentSet content = NewGenerated();
		int armed = 0;
		int unarmed = 0;

		foreach (ActorDefinition definition in Actors(content))
		{
			string weaponId = WeaponColumnOf(content, definition.Id);
			CharacterSkillSpec? primary = content.SkillRowOf(definition.SkillLoadoutId, PrimaryAttackSlot);

			if (string.IsNullOrEmpty(weaponId))
			{
				// 空手角色：左键行可以缺省；若有，动作不得是 WeaponAttack，否则按下去就是空手开枪。
				if (primary is not null)
				{
					SkillContract? unarmedSkill = content.SkillOf(primary.Value.SkillId);
					Assert.IsNotNull(unarmedSkill,
						$"'{definition.Id}' 的左键技能 id={primary.Value.SkillId} 在 Skills 表里查不到（外键断链）。");
					Assert.AreNotEqual(SkillAction.WeaponAttack, unarmedSkill!.Action,
						$"'{definition.Id}' 没有武器（Weapon 列为空），左键却是 WeaponAttack —— 空手开枪。");
				}
				unarmed++;
				continue;
			}

			armed++;
			Assert.IsNotNull(primary,
				$"'{definition.Id}' 配了武器 '{weaponId}'，但左键槽没有技能行 —— 有枪没扳机。");
			SkillContract? skill = content.SkillOf(primary!.Value.SkillId);
			Assert.IsNotNull(skill,
				$"'{definition.Id}' 的左键技能 id={primary.Value.SkillId} 在 Skills 表里查不到（外键断链）。");
			Assert.AreEqual(SkillAction.WeaponAttack, skill!.Action,
				$"'{definition.Id}' 配了武器 '{weaponId}'，左键动作必须是 WeaponAttack，否则按左键不出弹。");
		}

		Assert.IsGreaterThan(0, armed,
			"生成物里必须至少有一个带武器的角色（否则本用例没有覆盖到「有枪」分支）。");
		Assert.IsGreaterThan(0, unarmed,
			"生成物里必须至少有一个空手角色（训练假人），用来证明两个分支都被覆盖。");
	}

	// ─────────────────────────────────────────────────────────────
	// ③ 武器投送方式 ↔ ProjectileRef：远程必挂子弹，近战必显式为空
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void GeneratedContent_WeaponDelivery_MatchesProjectileRef()
	{
		CharacterContentSet content = NewGenerated();
		var contracts = BiuBiuOrigin.Tests.Combat.StubWeaponContracts.WithRealContent();
		int projectileWeapons = 0;

		foreach (ActorDefinition definition in Actors(content))
		{
			string weaponId = WeaponColumnOf(content, definition.Id);
			if (string.IsNullOrEmpty(weaponId))
			{
				continue;
			}

			Assert.IsTrue(
				contracts.TryResolveByDefId(weaponId, out WeaponContract? weapon) && weapon is not null,
				$"'{definition.Id}' 的武器 '{weaponId}' 在 combat.xlsx/Weapons 里查不到（外键断链）。");

			if (weapon!.Delivery == WeaponDelivery.Projectile)
			{
				projectileWeapons++;
				Assert.IsFalse(string.IsNullOrEmpty(weapon.ProjectileRef.Id),
					$"'{definition.Id}' 的武器 '{weaponId}' 是远程（Projectile），却没有 ProjectileRef —— 会冷却走完不出弹。");
			}
			else if (weapon.Delivery == WeaponDelivery.Melee)
			{
				// 近战是「显式不挂子弹」，不是「漏配」—— 两者必须能被区分。
				Assert.IsTrue(string.IsNullOrEmpty(weapon.ProjectileRef.Id),
					$"'{definition.Id}' 的武器 '{weaponId}' 是近战（Melee），不应挂 ProjectileRef='{weapon.ProjectileRef.Id}'。");
			}
		}

		Assert.IsGreaterThan(0, projectileWeapons,
			"生成物里必须至少有一把远程武器（否则本用例没有覆盖到「有子弹」分支）。");
	}
}
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters;

/// <summary>
/// <b>预设行完整性</b>：<c>characters.xlsx</c> 的每一行角色都必须自带完整组合
/// 「角色 → 武器 → 子弹」—— 左键槽是 <c>fire_projectile</c>、有 WeaponId、且武器能查到；
/// 远程武器必须能解析到 ProjectileRef。
/// </summary>
[TestClass]
public sealed class PresetRowCompletenessTests
{
	[TestMethod]
	public void EveryCharacterRow_DeclaresCharacterWeaponProjectile()
	{
		CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
		var contracts = BiuBiuOrigin.Tests.Combat.StubWeaponContracts.WithRealContent();
		int checkedRows = 0;
		for (int i = 0; i < content.Definitions.Count; i++)
		{
			ActorDefinition? definition = content.Definitions.Get(i);
			Assert.IsNotNull(definition, "生成物里的角色定义按序号取不得为空");
			if (definition!.Kind != ActorKind.Player)
			{
				continue;
			}
			string where = "characters.xlsx/Characters 的「" + definition!.Id + "」";

			CharacterSkillSpec? row = content.SkillRowOf(
				definition.SkillLoadoutId, CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));
			Assert.IsNotNull(row,
				where + " 的左键槽没有技能行 —— 这一行不是完整预设（角色必须自带人物 + 武器 + 子弹）。");
			Assert.IsTrue(row!.Value.SkillId > 0,
				where + " 的左键技能行必须指向一个真实技能 id（0 = 空槽占位，运行期按了不出子弹）。");

			// T208：技能行为由 Skills 表挂的词条描述；主攻击槽的词条动作必须是 WeaponAttack。
			Game.Core.Content.SkillContract? skill = content.SkillOf(row.Value.SkillId);
			Assert.IsNotNull(skill,
				where + " 的左键技能 id=" + row.Value.SkillId + " 在 characters.xlsx/Skills 里查不到（外键断链）。");
			Assert.IsTrue(HasAffixAction(contracts.Index, skill!, Game.Core.Content.AffixAction.WeaponAttack),
				where + " 的左键技能词条必须包含 WeaponAttack（否则按左键不出子弹）。");

			// T208：武器唯一来源是变体（技能行不再携带 WeaponId）。
			CharacterVariantSpec? variant = content.Assemblies.FindVariantSpec(definition.Id);
			Assert.IsNotNull(variant,
				where + " 没有变体行 —— 角色需要一条 Actors 行来绑定武器。");
			string weaponId = variant!.WeaponRowId;
			Assert.IsFalse(string.IsNullOrEmpty(weaponId),
				where + " 缺 WeaponRowId —— 没有武器行就没有伤害/弹速/射程。");

			Assert.IsTrue(contracts.TryResolveByDefId(weaponId, out Game.Core.Content.WeaponContract? weapon)
				&& weapon is not null,
				where + " 的 WeaponRowId「" + weaponId + "」在 combat.xlsx/Weapons 里不存在（外键断链）。");

			if (weapon!.Delivery == Game.Core.Content.WeaponDelivery.Projectile)
			{
				Assert.IsFalse(string.IsNullOrEmpty(weapon.ProjectileRef.Id),
					where + " 的武器是远程却没配 ProjectileRef");
			}
			checkedRows++;
		}

		Assert.IsGreaterThan(0, checkedRows, "生成物里必须至少有一个角色行");
	}

	/// <summary>该技能挂的词条里是否有一条的动作是 <paramref name="action"/>（数据坏了返回 false）。</summary>
	private static bool HasAffixAction(
		Game.Core.Content.ContentIndex index,
		Game.Core.Content.SkillContract skill,
		Game.Core.Content.AffixAction action)
	{
		for (int i = 0; i < skill.AffixIds.Count; i++)
		{
			int slot = index.AffixSlotOf(skill.AffixIds[i]);
			Game.Core.Content.AffixContract? affix = index.GetAffix(slot);
			if (affix is not null && affix.Value.ActionKind == action)
			{
				return true;
			}
		}
		return false;
	}
}
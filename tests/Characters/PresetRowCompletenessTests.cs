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
			Assert.IsTrue(row!.Value.IsProjectile,
				where + " 的左键必须是 fire_projectile；Kind=data 是占位，运行期按了不出子弹。");
			Assert.IsFalse(string.IsNullOrEmpty(row.Value.WeaponId),
				where + " 缺 WeaponId —— 没有武器行就没有伤害/弹速/射程。");

			Assert.IsTrue(contracts.TryResolveByDefId(row.Value.WeaponId, out Game.Core.Content.WeaponContract? weapon)
				&& weapon is not null,
				where + " 的 WeaponId「" + row.Value.WeaponId + "」在 combat.xlsx/Weapons 里不存在（外键断链）。");

			if (weapon!.Delivery == Game.Core.Content.WeaponDelivery.Projectile)
			{
				Assert.IsFalse(string.IsNullOrEmpty(weapon.ProjectileRef.Id),
					where + " 的武器是远程却没配 ProjectileRef");
			}
			checkedRows++;
		}

		Assert.IsGreaterThan(0, checkedRows, "生成物里必须至少有一个角色行");
	}
}
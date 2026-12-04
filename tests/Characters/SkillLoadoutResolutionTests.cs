using Game.Core.Content;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters;

/// <summary>
/// <b>T226 回归</b>：武器技能包解析必须能从「出生武器 id」回退到技能包 id。
/// <para>
/// 上一版的回退读的是 <c>Variant.StartingWeaponId</c>（真实游戏里恒为空），于是
/// <c>rifle_kit</c> 从不覆盖人物包 —— R 键停在人物的大招空壳上，冷却照旧走 12 秒。
/// 这条用例钉住「槽位不可用时按出生武器回退」这条路径，不依赖引擎。
/// </para>
/// </summary>
[TestClass]
public sealed class SkillLoadoutResolutionTests
{
	private const string WeaponId = "rifle_202";
	private const string WeaponLoadoutId = "rifle_kit";

	private static ContentIndex BuildIndex(out int slot, string skillLoadoutId = WeaponLoadoutId)
	{
		var index = new ContentIndex { Name = "skill-loadout-resolution-test" };
		slot = index.RegisterWeapon(new WeaponContract(1, WeaponId, skillLoadoutId: skillLoadoutId));
		return index;
	}

	[TestMethod]
	public void FallbackWeaponId_ResolvesWeaponLoadout()
	{
		ContentIndex index = BuildIndex(out _);

		string loadoutId = SkillLoadoutResolution.WeaponLoadoutIdOf(
			ContentIndex.NoneSlot, WeaponId, index);

		Assert.AreEqual(WeaponLoadoutId, loadoutId,
			"实体还没出生时必须能按出生武器回退到武器技能包；返回空串会让武器技能包永远不覆盖人物包（R 键停在大招空壳）。");
	}

	[TestMethod]
	public void ContractSlot_TakesPriorityOverFallback()
	{
		var index = new ContentIndex { Name = "skill-loadout-resolution-test" };
		int first = index.RegisterWeapon(new WeaponContract(1, "first_gun", skillLoadoutId: "first_kit"));
		index.RegisterWeapon(new WeaponContract(2, "second_gun", skillLoadoutId: "second_kit"));

		string loadoutId = SkillLoadoutResolution.WeaponLoadoutIdOf(first, "second_gun", index);

		Assert.AreEqual("first_kit", loadoutId,
			"实体身上已有武器槽位时必须用它，回退只在槽位不可用时生效。");
	}

	[TestMethod]
	public void UnknownWeaponOrNoLoadout_ReturnsEmpty()
	{
		ContentIndex index = BuildIndex(out int slot, skillLoadoutId: "");

		Assert.AreEqual(string.Empty,
			SkillLoadoutResolution.WeaponLoadoutIdOf(ContentIndex.NoneSlot, "missing_weapon", index),
			"不存在的出生武器必须返回空串（不覆盖人物包），不得抛异常。");
		Assert.AreEqual(string.Empty,
			SkillLoadoutResolution.WeaponLoadoutIdOf(slot, "", index),
			"武器没配技能包时返回空串（不覆盖人物包）。");
	}
}
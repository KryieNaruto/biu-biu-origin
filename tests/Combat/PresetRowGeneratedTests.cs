using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Skills;
using Game.Data;
using Game.Host.Composition;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>生成物矩阵</b>：数据从 <c>data/generated/characters.json</c> 出发（不是 C# 内置镜像），
/// 遍历每一行角色定义跑完整条「人物 → 武器 → 子弹 → 命中 → 掉血」链。
/// <para>
/// 与 <see cref="PresetCombatChainTests"/> 的分工：那边守 C# 镜像，这边守**真表**。
/// 二者共用 <see cref="PresetChainAssertions"/>，任何一边把怪物的左键行退回 <c>Kind=data</c>
/// 占位，这边就会红。
/// </para>
/// </summary>
[TestClass]
public sealed class PresetRowGeneratedTests
{
	private static List<object[]>? _rows;

	/// <summary>动态数据源：生成物里的全部角色定义 id。</summary>
	public static IEnumerable<object[]> AllRows => _rows ??= BuildRows();

	private static List<object[]> BuildRows()
	{
		CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
		var rows = new List<object[]>(content.Definitions.Count);
		for (int i = 0; i < content.Definitions.Count; i++)
		{
			ActorDefinition? definition = content.Definitions.Get(i);
			Assert.IsNotNull(definition, "生成物里的角色定义按序号取不得为空");
			CharacterSkillSpec? primary = content.SkillRowOf(
				definition!.SkillLoadoutId,
				CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));
			if (primary is null || primary.Value.SkillId <= 0)
			{
				continue;
			}
			rows.Add(new object[] { definition.Id });
		}
		Assert.IsGreaterThan(0, rows.Count, "生成物必须至少有一个角色定义");
		return rows;
	}

	/// <summary>每个生成物角色行都按自己的数据链跑完整条链（与内置镜像矩阵同一判据）。</summary>
	/// <param name="definitionId">角色定义 id（来自生成物）。</param>
	[TestMethod]
	[DynamicData(nameof(AllRows), DynamicDataSourceType.Property)]
	public void EveryGeneratedRow_RunsFullChain(string definitionId)
	{
		CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
		// T208：没有武器的角色不参与全链路用例 —— Firers 能力位不等于配了武器。
		// （test_dummy 的 Firers 位来自 CapabilitySets 默认组合，Actors.Weapon 为空，不该被要求出子弹。）
		if (string.IsNullOrEmpty(content.WeaponOfActor(definitionId)))
		{
			return;
		}
		using var rig = new CombatChainRig(content);
		PresetChainAssertions.AssertFullChain(rig, definitionId);
	}

	/// <summary>
	/// <b>宿主接线守卫</b>：<see cref="ContentSkillSet.BuildAll"/>（宿主的唯一实例化入口）
	/// 必须把**每一个远程角色的左键**都实例化成带 WeaponAttack 词条的 <see cref="AffixSkill"/>。
	/// <para>
	/// 这条用例钉的是「宿主只给玩家建技能包」这起静默失效：数据对了、内置镜像也对，
	/// 但灰盒里怪物仍拿 <c>DataSkill</c> 占位，一颗子弹都不出。
	/// </para>
	/// </summary>
	[TestMethod]
	public void HostBuildAll_InstantiatesRealSkill_ForEveryRangedRow()
	{
		CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
		var set = new ContentSkillSet(
			new ContentSkillFactory(StubWeaponContracts.WithRealContent()));
		set.BuildAll(content);

		int rangedRows = 0;
		for (int i = 0; i < content.Definitions.Count; i++)
		{
			ActorDefinition? definition = content.Definitions.Get(i);
			if (definition is null)
			{
				continue;
			}

			// T208：没有武器的角色没有远程攻击，不在本用例范围
			// （test_dummy 没配武器、PrimaryAttack 是空技能 1119）。
			if (string.IsNullOrEmpty(content.WeaponOfActor(definition.Id)))
			{
				continue;
			}

			SkillLoadout? built = set.Find(definition.SkillLoadoutId);
			Assert.IsNotNull(built,
				"技能包「" + definition.SkillLoadoutId + "」没有经 BuildAll 实例化 —— 宿主只会给它装 DataSkill 占位。");
			ISkill? primary = built!.Get(SkillSlot.PrimaryAttack);
			var affixSkill = primary as AffixSkill;
			Assert.IsNotNull(affixSkill, "左键槽必须是词条技能（T208：技能 = 词条 + 视觉）。");
			Assert.IsTrue(affixSkill!.Affixes.Any(a => a.ActionKind == AffixAction.WeaponAttack),
				"左键技能必须挂 WeaponAttack 词条，否则按左键不会攻击。");
			rangedRows++;
		}

		Assert.IsGreaterThan(0, rangedRows, "生成物里必须至少有一个远程角色的左键行");
	}
}
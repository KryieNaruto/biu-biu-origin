using System;
using System.IO;
using System.Text.Json.Nodes;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// 共享生成预设 <see cref="DungeonGenerationPreset"/> 的验收用例。
/// <para>
/// 这些用例钉住 2D 面板与 3D 场景共用同一套随机规则的契约：换场景入口不能换掉参数形状，
/// 同参数必须可复现，且种子必须把「重掷计数」算进去（否则「重新生成」按钮按了等于没按）。
/// </para>
/// </summary>
[TestClass]
public sealed class DungeonGenerationPresetTests
{
	/// <summary>滑条默认值：与 2D 面板 SliderRanges 对齐的口径。</summary>
	private const int SceneSize = 96; // arch-ok: 测试里固定面板默认滑条值，非玩法数值

	/// <summary>融合率默认百分比。</summary>
	private const int FusePercent = 50; // arch-ok: 测试里固定面板默认滑条值，非玩法数值

	private static DungeonGenerationRules? _rules;

	/// <summary>真源 JSON 解析出来的规则（懒加载，多个用例共用）。</summary>
	private static DungeonGenerationRules Rules => _rules ??= LoadRules();

	[TestMethod]
	public void For_Defaults_HasExpectedShape()
	{
		DungeonGenerationPlan plan = DungeonGenerationPreset.For(123, SceneSize, FusePercent, Rules);

		Assert.AreEqual(123, plan.Seed, "plan.Seed 应回显传入的种子");
		Assert.AreEqual(SceneSize, plan.Dungeon.GridWidth, "场景边长应等于传入值");
		Assert.AreEqual(DungeonConfig.RoomSideFloor, plan.Dungeon.RoomSideMin, "尺寸下限必须等于 10 格硬下限");
		Assert.IsTrue(
			plan.Dungeon.TargetRoomCount >= Rules.RoomCountTarget.Min
				&& plan.Dungeon.TargetRoomCount < Rules.RoomCountTarget.Max,
			"随机房间数应落在真源区间 [min,max)");

		Assert.IsNotNull(plan.Map, "地图配置不能为 null");
		Assert.IsNotNull(plan.Props, "物件配置不能为 null");
		Assert.IsTrue(
			plan.Map.ObstacleDensity >= 0f && plan.Map.ObstacleDensity <= 1f,
			"障碍密度必须落在 [0,1]");
	}

	[TestMethod]
	public void For_SameArguments_IsDeterministic()
	{
		DungeonGenerationPlan a = DungeonGenerationPreset.For(123, SceneSize, FusePercent, Rules);
		DungeonGenerationPlan b = DungeonGenerationPreset.For(123, SceneSize, FusePercent, Rules);

		Assert.AreEqual(a.Dungeon.TargetRoomCount, b.Dungeon.TargetRoomCount, "同参数房间数必须一致");
		Assert.AreEqual(a.Dungeon.RoomCountTolerance, b.Dungeon.RoomCountTolerance, "同参数容差必须一致");
		Assert.AreEqual(a.Dungeon.RoomSideMax, b.Dungeon.RoomSideMax, "同参数尺寸上界必须一致");
		Assert.AreEqual(a.Map.ObstacleDensity, b.Map.ObstacleDensity, 0f, "同参数障碍密度必须逐位一致");
	}

	[TestMethod]
	public void MakeSeed_Reroll_ChangesSeed()
	{
		Assert.AreNotEqual(
			DungeonGenerationPreset.MakeSeed(SceneSize, FusePercent, 0),
			DungeonGenerationPreset.MakeSeed(SceneSize, FusePercent, 1),
			"重掷计数必须改变种子，否则『重新生成』按钮等于原地重算");
	}

	[TestMethod]
	public void For_SceneTooSmall_ValidateThrows()
	{
		// 10 格硬下限装不进 8×8 的网格：Validate 必须在生成前明确报错，而不是被 clamp 悄悄压扁。
		// 先取到本地再调：DungeonConfig 若是 struct，直接对属性调用会撞 CS1612。
		DungeonConfig config = DungeonGenerationPreset.For(123, 8, FusePercent, Rules).Dungeon;
		Assert.ThrowsExactly<InvalidOperationException>(() => config.Validate());
	}

	[TestMethod]
	public void Rules_ShippedJson_ParsesAndValidates()
	{
		Rules.Validate();
	}

	[TestMethod]
	public void For_UsesRulesRange()
	{
		string original = ReadShippedJson();
		JsonObject root = JsonNode.Parse(original)!.AsObject();
		root["rolls"]!["RoomCountTarget"]!["max"] = 7;
		string replaced = root.ToJsonString();
		Assert.AreNotEqual(original, replaced, "修改必须生效");

		DungeonGenerationRules narrow = DungeonGenerationRules.Parse(replaced);
		DungeonGenerationPlan plan = DungeonGenerationPreset.For(123, SceneSize, FusePercent, narrow);

		Assert.IsTrue(
			plan.Dungeon.TargetRoomCount >= 6 && plan.Dungeon.TargetRoomCount < 7,
			"房间数必须由 rules 的区间决定，而不是代码里的旧常量");
	}

	[TestMethod]
	public void Rules_MissingField_Throws()
	{
		string original = ReadShippedJson();
		JsonObject root = JsonNode.Parse(original)!.AsObject();
		root["fixed"]!.AsObject().Remove("CellSizeMeters");
		string broken = root.ToJsonString();
		Assert.AreNotEqual(original, broken, "删除必须生效");

		FormatException ex = Assert.ThrowsExactly<FormatException>(
			() => DungeonGenerationRules.Parse(broken));
		StringAssert.Contains(ex.Message, "CellSizeMeters", "异常消息必须带出缺失字段名");
	}

	/// <summary>从测试输出目录向上找工程根，读 <c>config/dungeon_generation.json</c>。</summary>
	private static DungeonGenerationRules LoadRules() => DungeonGenerationRules.Parse(ReadShippedJson());

	private static string ReadShippedJson()
	{
		DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
			{
				string path = Path.Combine(dir.FullName, "config", "dungeon_generation.json");
				Assert.IsTrue(File.Exists(path), "找不到 dungeon_generation.json：" + path + "。它必须在工程根的 config/ 下。");
				return File.ReadAllText(path);
			}
			dir = dir.Parent;
		}
		Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
		return string.Empty;
	}
}
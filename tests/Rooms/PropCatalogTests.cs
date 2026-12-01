using System;
using System.IO;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// <c>tile_catalog.json</c> 的 <c>propRules</c>（物件视觉预设）解析回归。
/// <para>
/// 该层零 Godot 依赖，用例直接喂内联 JSON 或读真表，不需要启引擎或素材。
/// 覆盖：真表干净、样式字段被读到、<see cref="PropRule.Matches"/> 的过滤语义、
/// 未知分类 / 缺 models 被跳过并告警、空 / 坏 JSON 不抛异常。
/// </para>
/// </summary>
[TestClass]
public sealed class PropCatalogTests
{
	/// <summary>仓库根（从测试程序集目录向上找带 <c>BiuBiuOrigin.csproj</c> 的那层）。</summary>
	private static string RepoRoot()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
			{
				return dir.FullName;
			}
			dir = dir.Parent;
		}
		throw new AssertFailedException("守卫失效：找不到仓库根（含 BiuBiuOrigin.csproj 的目录）。");
	}

	private static string RealConfigPath() => Path.Combine(RepoRoot(), "config", "tile_catalog.json");

	private static PropRule? FindProp(TileCatalog catalog, DungeonPropKind kind)
	{
		foreach (PropRule rule in catalog.PropRules)
		{
			if (rule.Kind == kind)
			{
				return rule;
			}
		}
		return null;
	}

	private static string JoinedWarnings(TileCatalog catalog) => string.Join(" | ", catalog.Warnings);

	// ── 真表 ──

	[TestMethod]
	public void Parse_RealConfig_HasFivePropRulesAndNoWarnings()
	{
		TileCatalog catalog = TileCatalogParser.Parse(File.ReadAllText(RealConfigPath()));

		Assert.AreEqual(0, catalog.Warnings.Count,
			"真表解析出现告警：" + JoinedWarnings(catalog));
		Assert.AreEqual(5, catalog.PropRules.Count, "真表应有 5 条物件视觉规则（五类各一条）。");
	}

	[TestMethod]
	public void Parse_RealConfig_BuildingStyleIsRead()
	{
		TileCatalog catalog = TileCatalogParser.Parse(File.ReadAllText(RealConfigPath()));

		PropRule? building = FindProp(catalog, DungeonPropKind.Building);
		Assert.IsNotNull(building, "真表缺少 Building 的 propRule。");
		Assert.IsTrue(building!.Models.Length >= 1, "Building 规则没有 models。");

		TileModelEntry model = building.Models[0];
		Assert.AreEqual(0x9E6B42FFu, model.ColorRgba, "Building 颜色应为 #9E6B42。");
		Assert.AreEqual(0.9f, model.HeightRatio, 1e-6f, "Building 高度比例应为 0.9。");
		Assert.IsFalse(model.Sunken, "Building 不应下沉。");
	}

	// ── Matches 语义 ──

	[TestMethod]
	public void PropRule_Matches_ByVariantAndRoomCategory()
	{
		// variant = -1 + 房型空数组 = 任意 variant、任意房型。
		var any = new PropRule { Kind = DungeonPropKind.Solid };
		Assert.IsTrue(any.Matches(DungeonPropKind.Solid, 7, RoomCategory.Boss));
		Assert.IsTrue(any.Matches(DungeonPropKind.Solid, -1, RoomCategory.Combat));
		Assert.IsFalse(any.Matches(DungeonPropKind.Reward, 7, RoomCategory.Boss), "分类不同不应命中。");

		// 指定 variant 只命中该子类型。
		var variant2 = new PropRule { Kind = DungeonPropKind.Solid, Variant = 2 };
		Assert.IsTrue(variant2.Matches(DungeonPropKind.Solid, 2, RoomCategory.Combat));
		Assert.IsFalse(variant2.Matches(DungeonPropKind.Solid, 3, RoomCategory.Combat));

		// 指定房型只命中该房型。
		var bossOnly = new PropRule
		{
			Kind = DungeonPropKind.Reward,
			RoomCategories = new[] { RoomCategory.Boss },
		};
		Assert.IsTrue(bossOnly.Matches(DungeonPropKind.Reward, 0, RoomCategory.Boss));
		Assert.IsFalse(bossOnly.Matches(DungeonPropKind.Reward, 0, RoomCategory.Combat));
	}

	// ── 未知 propKind：只告警，不抛 ──

	[TestMethod]
	public void Parse_UnknownPropKind_WarnsAndSkips()
	{
		const string json = @"
        {
          ""schemaVersion"": 1,
          ""propRules"": [
            { ""propKind"": ""Lava"", ""models"": [ { ""color"": ""#112233"" } ] }
          ]
        }";

		TileCatalog catalog = TileCatalogParser.Parse(json);

		Assert.AreEqual(0, catalog.PropRules.Count, "未知 propKind 的规则应被跳过。");
		StringAssert.Contains(JoinedWarnings(catalog), "propKind", "告警应指出未知 propKind。");
	}

	// ── 没有 models：跳过 + 告警 ──

	[TestMethod]
	public void Parse_PropRuleWithoutModels_WarnsAndSkips()
	{
		const string json = @"
        {
          ""schemaVersion"": 1,
          ""propRules"": [
            { ""propKind"": ""Building"" }
          ]
        }";

		TileCatalog catalog = TileCatalogParser.Parse(json);

		Assert.AreEqual(0, catalog.PropRules.Count, "没有 models 的 propRule 应被跳过。");
		StringAssert.Contains(JoinedWarnings(catalog), "没有 models", "告警应指出缺少 models。");
	}

	// ── 空 / 坏 JSON / 缺省 propRules ──

	[TestMethod]
	public void Parse_EmptyAndMalformed_ReturnEmptyPropRulesWithoutThrowing()
	{
		TileCatalog empty = TileCatalogParser.Parse(string.Empty);
		Assert.AreEqual(0, empty.PropRules.Count);
		Assert.IsTrue(empty.Warnings.Count > 0, "空内容应告警。");

		TileCatalog malformed = TileCatalogParser.Parse("{ 这不是 JSON ");
		Assert.AreEqual(0, malformed.PropRules.Count);
		Assert.IsTrue(malformed.Warnings.Count > 0, "坏 JSON 应告警。");

		// 有 rules 但没有 propRules：不告警，物件走 PropStyleDefaults 兜底。
		const string noPropRules = @"
        {
          ""schemaVersion"": 1,
          ""rules"": [
            { ""cellKind"": ""Wall"", ""models"": [ { ""path"": """" } ] }
          ]
        }";
		TileCatalog absent = TileCatalogParser.Parse(noPropRules);
		Assert.AreEqual(0, absent.PropRules.Count);
		Assert.AreEqual(0, absent.Warnings.Count,
			"缺省 propRules 不应告警：" + JoinedWarnings(absent));
	}
}
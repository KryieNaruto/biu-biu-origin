using System;
using System.IO;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// <c>tile_catalog.json</c> 的**样式字段**（color / height / sunken）解析回归。
/// <para>
/// 该层零 Godot 依赖，所以用例直接喂内联 JSON，不需要启引擎或素材。
/// 覆盖四种情况：真表干净、字段被读到、缺省走兜底、坏值只告警不抛异常。
/// </para>
/// </summary>
[TestClass]
public sealed class TileCatalogPresetTests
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

    // ── 真表 ──

    [TestMethod]
    public void Parse_RealConfig_HasNoWarnings()
    {
        TileCatalog catalog = TileCatalogParser.Parse(File.ReadAllText(RealConfigPath()));

        Assert.AreEqual(0, catalog.Warnings.Count,
            "真表解析出现告警：" + string.Join(" | ", catalog.Warnings));
        Assert.IsTrue(catalog.Rules.Count >= 6, "真表规则数不足 6 条。");
        foreach (TileRule rule in catalog.Rules)
        {
            Assert.IsTrue(rule.Models.Length >= 1, "规则 " + rule.CellKind + " 没有 models。");
        }
        Assert.AreEqual(6.0f, catalog.MetersPerCell, 1e-4f, "metersPerCell 应与 3D 场景对齐为 6.0。");
    }

    // ── 样式字段被读到 ──

    [TestMethod]
    public void Parse_StyleFields_AreRead()
    {
        const string json = @"
        {
          ""schemaVersion"": 1,
          ""metersPerCell"": 6.0,
          ""humanHeightMeters"": 1.8,
          ""rules"": [
            {
              ""cellKind"": ""Floor"",
              ""models"": [
                { ""path"": """", ""color"": ""#11223344"", ""height"": 0.2, ""sunken"": true }
              ]
            }
          ]
        }";

        TileCatalog catalog = TileCatalogParser.Parse(json);

        Assert.AreEqual(0, catalog.Warnings.Count);
        TileModelEntry model = catalog.Rules[0].Models[0];
        Assert.AreEqual(0x11223344u, model.ColorRgba);
        Assert.AreEqual(0.2f, model.HeightRatio, 1e-6f);
        Assert.IsTrue(model.Sunken);
    }

    // ── 缺省走按类型兜底 ──

    [TestMethod]
    public void Parse_MissingStyleFields_UsesKindDefaults()
    {
        const string json = @"
        {
          ""schemaVersion"": 1,
          ""rules"": [
            { ""cellKind"": ""Wall"", ""models"": [ { ""path"": """" } ] }
          ]
        }";

        TileCatalog catalog = TileCatalogParser.Parse(json);

        Assert.AreEqual(0, catalog.Warnings.Count);
        TileModelEntry model = catalog.Rules[0].Models[0];
        Assert.AreEqual(TileStyleDefaults.RgbaFor(DungeonCellKind.Wall), model.ColorRgba);
        Assert.AreEqual(TileStyleDefaults.HeightRatioFor(DungeonCellKind.Wall), model.HeightRatio, 1e-6f);
        Assert.AreEqual(TileStyleDefaults.SunkenFor(DungeonCellKind.Wall), model.Sunken);
    }

    // ── 坏颜色：告警 + 回退，不抛 ──

    [TestMethod]
    public void Parse_BadColor_WarnsAndFallsBack()
    {
        const string json = @"
        {
          ""schemaVersion"": 1,
          ""rules"": [
            { ""cellKind"": ""Wall"", ""models"": [ { ""path"": """", ""color"": ""wat"" } ] }
          ]
        }";

        TileCatalog catalog = TileCatalogParser.Parse(json);

        Assert.IsTrue(catalog.Warnings.Count > 0, "非法颜色应产生告警。");
        Assert.AreEqual(TileStyleDefaults.RgbaFor(DungeonCellKind.Wall), catalog.Rules[0].Models[0].ColorRgba);
    }

    // ── 未知枚举只告警不抛 ──

    [TestMethod]
    public void Parse_UnknownCellKindAndRoomCategory_WarnNotThrow()
    {
        const string json = @"
        {
          ""schemaVersion"": 1,
          ""rules"": [
            { ""cellKind"": ""Lava"", ""models"": [ { ""path"": """" } ] },
            { ""cellKind"": ""Floor"", ""roomCategories"": [""NoSuchRoom""], ""models"": [ { ""path"": """" } ] }
          ]
        }";

        TileCatalog catalog = TileCatalogParser.Parse(json);

        // Lava 那条被跳过，Floor 那条保留（房型名称被忽略）。
        Assert.AreEqual(1, catalog.Rules.Count);
        Assert.AreEqual(DungeonCellKind.Floor, catalog.Rules[0].CellKind);
        Assert.IsTrue(catalog.Warnings.Count >= 2, "应同时有未知 cellKind 与未知房型两条告警。");
    }

    // ── 空 / 坏 JSON 退化成空表 ──

    [TestMethod]
    public void Parse_EmptyAndMalformed_ReturnEmptyWithWarnings()
    {
        TileCatalog empty = TileCatalogParser.Parse(string.Empty);
        Assert.AreEqual(0, empty.Rules.Count);
        Assert.IsTrue(empty.Warnings.Count > 0);

        TileCatalog malformed = TileCatalogParser.Parse("{ 这不是 JSON ");
        Assert.AreEqual(0, malformed.Rules.Count);
        Assert.IsTrue(malformed.Warnings.Count > 0);
    }
}
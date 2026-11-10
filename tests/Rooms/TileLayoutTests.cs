using System;
using System.Collections.Generic;
using System.Linq;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// 3D 铺砖层（`TileCatalog` / `TileCatalogParser` / `TileLayoutBuilder`）的回归用例。
/// <para>
/// 这些用例**不启引擎、不需要素材**（该层刻意零 Godot 依赖），所以跑得极快，
/// 可以在每次改表后立刻确认「表配得对不对」。
/// </para>
/// </summary>
[TestClass]
public sealed class TileLayoutTests
{
    // ── 造数据 ──

    /// <summary>造一张最小的 2D 网格：左右两间房，中间一列走廊。</summary>
    private static DungeonMap MakeMap(RoomCategory left = RoomCategory.Combat, RoomCategory right = RoomCategory.Boss)
    {
        const int width = 5;
        const int height = 3;
        var kind = new DungeonCellKind[width * height];
        var salt = new int[width * height];

        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (z * width) + x;
                if (x == 0 || x == 4 || z == 0 || z == 2)
                {
                    // 外圈：墙
                    kind[i] = DungeonCellKind.Wall;
                    salt[i] = -1;
                }
                else if (x == 2)
                {
                    // 中列：走廊
                    kind[i] = DungeonCellKind.Corridor;
                    salt[i] = -1;
                }
                else
                {
                    kind[i] = DungeonCellKind.Floor;
                    salt[i] = x < 2 ? 0 : 1;
                }
            }
        }

        var layout = new DungeonLayout
        {
            Rooms = new[]
            {
                new RoomPlan { Category = left },
                new RoomPlan { Category = right },
            },
            Doors = Array.Empty<RoomDoor>(),
            Links = Array.Empty<RoomLink>(),
        };

        return new DungeonMap
        {
            Width = width,
            Height = height,
            Kind = kind,
            RoomSalt = salt,
            DoorSlot = new int[width * height],
            Layout = layout,
            Seed = 12345,
            Props = Array.Empty<DungeonProp>(),
        };
    }

    /// <summary>造一张全是地面的大图（统计类断言用）。</summary>
    private static DungeonMap MakeBigFloorMap(int side)
    {
        var kind = new DungeonCellKind[side * side];
        var salt = new int[side * side];
        for (int i = 0; i < kind.Length; i++)
        {
            kind[i] = DungeonCellKind.Floor;
            salt[i] = 0;
        }

        var layout = new DungeonLayout
        {
            Rooms = new[] { new RoomPlan { Category = RoomCategory.Combat } },
            Doors = Array.Empty<RoomDoor>(),
            Links = Array.Empty<RoomLink>(),
        };

        return new DungeonMap
        {
            Width = side,
            Height = side,
            Kind = kind,
            RoomSalt = salt,
            DoorSlot = new int[kind.Length],
            Layout = layout,
            Props = Array.Empty<DungeonProp>(),
        };
    }

    /// <summary>一份最小可用表：所有格子用同一条规则，三个模型等权。</summary>
    private const string SimpleCatalogJson = """
    {
      "schemaVersion": 1,
      "metersPerCell": 4.0,
      "humanHeightMeters": 1.8,
      "rules": [
        {
          "cellKind": "Floor",
          "roomCategories": [],
          "models": [
            { "path": "", "weight": 1 },
            { "path": "", "weight": 1 },
            { "path": "", "weight": 1 }
          ],
          "rotationY": "step90"
        },
        {
          "cellKind": "Wall",
          "roomCategories": [],
          "models": [ { "path": "", "weight": 1 } ],
          "rotationY": "none"
        },
        {
          "cellKind": "Corridor",
          "roomCategories": [],
          "models": [ { "path": "", "weight": 1 } ],
          "rotationY": "none"
        }
      ]
    }
    """;

    // ── 表解析 ──

    [TestMethod]
    public void Parser_ReadsScaleBasins_AndComputesCellPerHumanRatio()
    {
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);

        Assert.AreEqual(0, catalog.Warnings.Count, "干净的表不应有告警");
        Assert.AreEqual(4.0f, catalog.MetersPerCell, 0.001f);
        Assert.AreEqual(1.8f, catalog.HumanHeightMeters, 0.001f);
        Assert.AreEqual(4.0f / 1.8f, catalog.CellPerHumanHeight, 0.001f);
    }

    [TestMethod]
    public void Parser_UnknownCellKind_IsSkippedWithWarning_NotCrash()
    {
        TileCatalog catalog = TileCatalogParser.Parse("""
        { "schemaVersion": 1, "rules": [
            { "cellKind": "NotARealKind", "models": [ { "path": "" } ] },
            { "cellKind": "Floor", "models": [ { "path": "" } ] }
        ] }
        """);

        Assert.AreEqual(1, catalog.Rules.Count, "未知 cellKind 应被跳过，合法的仍保留");
        Assert.IsTrue(catalog.Warnings.Any(w => w.Contains("NotARealKind")), "应给出可诊断的告警");
    }

    [TestMethod]
    public void Parser_MalformedJson_ReturnsEmptyCatalogWithWarning()
    {
        TileCatalog catalog = TileCatalogParser.Parse("{ 这不是 JSON ");

        Assert.AreEqual(0, catalog.Rules.Count);
        Assert.IsTrue(catalog.Warnings.Count > 0, "语法错误应转成告警而不是抛异常");
    }

    [TestMethod]
    public void Parser_OutOfBandScale_WarnsButStillLoads()
    {
        // 一格 12 米 / 人 1.1 米 ≈ 10.9 人高 —— 正是工程当前的「不和谐」值。
        TileCatalog catalog = TileCatalogParser.Parse("""
        { "schemaVersion": 1, "metersPerCell": 12.0, "humanHeightMeters": 1.1,
          "rules": [ { "cellKind": "Floor", "models": [ { "path": "" } ] } ] }
        """);

        Assert.AreEqual(12f / 1.1f, catalog.CellPerHumanHeight, 0.001f);
        Assert.IsTrue(catalog.Warnings.Any(w => w.Contains("人高")), "超出常用区间应告警");
        Assert.AreEqual(1, catalog.Rules.Count, "告警不应阻止表被加载");
    }

    [TestMethod]
    public void Rule_EmptyRoomCategories_MatchesEveryCategory()
    {
        var rule = new TileRule { RoomCategories = Array.Empty<RoomCategory>() };

        Assert.IsTrue(rule.Matches(RoomCategory.Combat));
        Assert.IsTrue(rule.Matches(RoomCategory.Boss));
        Assert.IsTrue(rule.Matches(RoomCategory.Undecided), "空数组 = 通吃（含走廊的无主格）");
    }

    [TestMethod]
    public void Rule_NonEmptyRoomCategories_RejectsOthers()
    {
        var rule = new TileRule { RoomCategories = new[] { RoomCategory.Boss } };

        Assert.IsTrue(rule.Matches(RoomCategory.Boss));
        Assert.IsFalse(rule.Matches(RoomCategory.Combat));
    }

    // ── 决策层 ──

    [TestMethod]
    public void Builder_EveryNonOutOfGridCell_GetsExactlyOnePlacement()
    {
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);
        DungeonMap map = MakeMap();

        TileLayout layout = TileLayoutBuilder.Build(in map, catalog, seed: 7);

        Assert.AreEqual(map.CellCount, layout.Placements.Count, "所有格子都应有落点");
        Assert.AreEqual(0, layout.SkippedCells);
    }

    [TestMethod]
    public void Builder_UnlikeKinds_UseTheirOwnRule()
    {
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);
        DungeonMap map = MakeMap();

        TileLayout layout = TileLayoutBuilder.Build(in map, catalog, seed: 7);

        foreach (TilePlacement p in layout.Placements)
        {
            TileRule rule = catalog.Rules[p.RuleIndex];
            Assert.AreEqual(p.Kind, rule.CellKind, "落点的规则必须与格子类型一致");
        }
    }

    [TestMethod]
    public void Builder_SameSeed_ProducesIdenticalLayout()
    {
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);
        DungeonMap map = MakeMap();

        TileLayout a = TileLayoutBuilder.Build(in map, catalog, seed: 4242);
        TileLayout b = TileLayoutBuilder.Build(in map, catalog, seed: 4242);

        Assert.AreEqual(a.Placements.Count, b.Placements.Count);
        for (int i = 0; i < a.Placements.Count; i++)
        {
            Assert.AreEqual(a.Placements[i].ModelIndex, b.Placements[i].ModelIndex, "同种子同结果（可回放）");
            Assert.AreEqual(a.Placements[i].CellX, b.Placements[i].CellX);
            Assert.AreEqual(a.Placements[i].CellZ, b.Placements[i].CellZ);
        }
    }

    [TestMethod]
    public void Builder_DifferentSeed_ProducesDifferentDistribution()
    {
        // 单张 5x3 图的地板格太少（3 个），两次抽取"恰好一致"是正常的，
        // 所以这里在大样本上断言分布不同，而不是逐格比对。
        const int side = 20;
        DungeonMap map = MakeBigFloorMap(side);
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);

        TileLayout a = TileLayoutBuilder.Build(in map, catalog, seed: 1);
        TileLayout b = TileLayoutBuilder.Build(in map, catalog, seed: 999);

        bool differs = false;
        for (int i = 0; i < a.Placements.Count; i++)
        {
            if (a.Placements[i].ModelIndex != b.Placements[i].ModelIndex)
            {
                differs = true;
                break;
            }
        }
        Assert.IsTrue(differs, "不同种子应产生不同的模型分布");
    }

    [TestMethod]
    public void Builder_FloorTiles_UseAllThreeModelsOverManyCells()
    {
        // 同一种地面铺很多格，三个等权模型都应出现过（验证「一个块对应一组模型，随机取」）。
        DungeonMap map = MakeBigFloorMap(12);
        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);
        TileLayout result = TileLayoutBuilder.Build(in map, catalog, seed: 31);

        var used = new HashSet<int>(result.Placements.Select(p => p.ModelIndex));
        Assert.AreEqual(3, used.Count, "三个等权模型在大样本下都应被选中");
    }

    [TestMethod]
    public void Builder_RoomCategory_FiltersRulesPerRoom()
    {
        // Floor 在 Boss 房用另一条规则 —— 验证「某房型换地砖」真的生效。
        TileCatalog catalog = TileCatalogParser.Parse("""
        {
          "schemaVersion": 1, "metersPerCell": 4.0, "humanHeightMeters": 1.8,
          "rules": [
            { "cellKind": "Floor", "roomCategories": [], "models": [ { "path": "", "weight": 1 } ] },
            { "cellKind": "Floor", "roomCategories": ["Boss"], "models": [ { "path": "", "weight": 1 } ] },
            { "cellKind": "Wall", "roomCategories": [], "models": [ { "path": "", "weight": 1 } ] },
            { "cellKind": "Corridor", "roomCategories": [], "models": [ { "path": "", "weight": 1 } ] }
          ]
        }
        """);
        DungeonMap map = MakeMap(left: RoomCategory.Combat, right: RoomCategory.Boss);

        TileLayout layout = TileLayoutBuilder.Build(in map, catalog, seed: 5);

        int bossRuleIndex = 1;
        int combatFloorRuleIndex = 0;
        foreach (TilePlacement p in layout.Placements)
        {
            if (p.Kind != DungeonCellKind.Floor)
            {
                continue;
            }
            // 右半边（x > 2）属于 Boss 房。
            int expected = p.CellX > 2 ? bossRuleIndex : combatFloorRuleIndex;
            Assert.AreEqual(expected, p.RuleIndex,
                "格子 (" + p.CellX + "," + p.CellZ + ") 的规则应与其房型匹配");
        }
    }

    [TestMethod]
    public void Builder_OutOfGridCells_AreNotPlaced()
    {
        var kind = new[] { DungeonCellKind.Floor, DungeonCellKind.OutOfGrid };
        var salt = new[] { 0, -1 };
        var layout = new DungeonLayout
        {
            Rooms = new[] { new RoomPlan { Category = RoomCategory.Combat } },
            Doors = Array.Empty<RoomDoor>(),
            Links = Array.Empty<RoomLink>(),
        };
        var map = new DungeonMap
        {
            Width = 2,
            Height = 1,
            Kind = kind,
            RoomSalt = salt,
            DoorSlot = new int[2],
            Layout = layout,
            Props = Array.Empty<DungeonProp>(),
        };

        TileCatalog catalog = TileCatalogParser.Parse(SimpleCatalogJson);
        TileLayout result = TileLayoutBuilder.Build(in map, catalog, seed: 1);

        Assert.AreEqual(1, result.Placements.Count, "图外格子不铺（否则地图四周糊出伪房间）");
        Assert.AreEqual(1, result.SkippedCells);
    }

    [TestMethod]
    public void Builder_UnavailableModel_IsNeverPicked()
    {
        var rule = new TileRule
        {
            CellKind = DungeonCellKind.Floor,
            Models = new[]
            {
                new TileModelEntry { Weight = 1000, Available = false },
                new TileModelEntry { Weight = 1, Available = true },
            },
        };
        var catalog = new TileCatalog { Rules = new[] { rule } };

        var kind = new DungeonCellKind[6];
        for (int i = 0; i < kind.Length; i++)
        {
            kind[i] = DungeonCellKind.Floor;
        }
        var layout = new DungeonLayout { Rooms = Array.Empty<RoomPlan>(), Doors = Array.Empty<RoomDoor>(), Links = Array.Empty<RoomLink>() };
        var map = new DungeonMap
        {
            Width = 6,
            Height = 1,
            Kind = kind,
            RoomSalt = new int[6],
            DoorSlot = new int[6],
            Layout = layout,
            Props = Array.Empty<DungeonProp>(),
        };

        TileLayout result = TileLayoutBuilder.Build(in map, catalog, seed: 3);

        Assert.IsTrue(result.Placements.All(p => p.ModelIndex == 1),
            "不可用（素材缺失）的条目即使权重再高也不应被选中");
    }

    [TestMethod]
    public void Builder_EmptyCatalog_PlacesNothing_WithoutCrash()
    {
        TileCatalog empty = TileCatalogParser.Parse(string.Empty);
        DungeonMap map = MakeMap();

        TileLayout layout = TileLayoutBuilder.Build(in map, empty, seed: 1);

        Assert.AreEqual(0, layout.Placements.Count);
        Assert.AreEqual(map.CellCount, layout.SkippedCells);
    }
}

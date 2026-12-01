using System;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// <see cref="MapTileSpawnSystem"/> 的样式装配回归：证明「每格实体都带 <see cref="TileStyle"/>，
/// 且值由 <see cref="TileCatalog"/> 预设决定」这条线在裸 ECS 进程里确实成立（零 Godot 依赖）。
/// <para>
/// 覆盖的形状：每格都有样式 / 按格类型命中预设 / 同图同预设逐格稳定 / 换预设即换样式 /
/// 没命中回退默认 / 房型能选中不同规则。任何一条错，症状都是「地砖颜色或高度莫名不对」——
/// 编译和守卫都发现不了（与 ARCHITECTURE.md §24 同形的静默失效）。
/// </para>
/// </summary>
[TestClass]
public sealed class TileStyleAssignmentTests
{
    private const float CellMeters = 6f;

    /// <summary>
    /// 造一张 5 宽 × 3 高的房间图：外圈为墙，中行 x=2 是走廊，
    /// x=1 的 Floor 属于房间 0（Combat），x=3 的 Floor 属于房间 1（Boss）。
    /// </summary>
    private static DungeonMap MakeRoomsMap(int seed = 0)
    {
        const int width = 5;
        const int height = 3;
        var kind = new DungeonCellKind[width * height];
        var room = new int[width * height];
        var door = new int[width * height];

        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (z * width) + x;
                room[i] = -1;
                door[i] = -1;

                bool outer = x == 0 || x == width - 1 || z == 0 || z == height - 1;
                if (outer)
                {
                    kind[i] = DungeonCellKind.Wall;
                }
                else if (x == 2)
                {
                    kind[i] = DungeonCellKind.Corridor;
                }
                else
                {
                    kind[i] = DungeonCellKind.Floor;
                    room[i] = x == 3 ? 1 : 0;
                }
            }
        }

        return new DungeonMap
        {
            Width = width,
            Height = height,
            Kind = kind,
            RoomSalt = room,
            DoorSlot = door,
            Seed = seed,
            Layout = new DungeonLayout
            {
                Rooms = new[]
                {
                    new RoomPlan { Category = RoomCategory.Combat },
                    new RoomPlan { Category = RoomCategory.Boss },
                },
            },
        };
    }

    private static TileCatalog Parse(string json) => TileCatalogParser.Parse(json);

    /// <summary>
    /// 造一张 7 宽 × 5 高、中央 2×2 是房间地面、其余全是墙的图。
    /// <para>
    /// 中央 4 格 (x=3..4, z=2..3) 是 <see cref="DungeonCellKind.Floor"/>，属于房间 0（Combat）；
    /// 其余墙的 <c>RoomSalt</c> / <c>DoorSlot</c> 全为 -1。这样紧贴房间的墙圈有样式，
    /// 画布角落（如 (6,0)）的填充墙没有样式 —— 用来验证 3D 与 2D 的「只画墙圈」口径一致。
    /// </para>
    /// </summary>
    private static DungeonMap MakeVoidWallMap(int seed = 0)
    {
        const int width = 7;
        const int height = 5;
        var kind = new DungeonCellKind[width * height];
        var room = new int[width * height];
        var door = new int[width * height];

        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (z * width) + x;
                room[i] = -1;
                door[i] = -1;

                bool inRoom = x >= 3 && x <= 4 && z >= 2 && z <= 3;
                if (inRoom)
                {
                    kind[i] = DungeonCellKind.Floor;
                    room[i] = 0;
                }
                else
                {
                    kind[i] = DungeonCellKind.Wall;
                }
            }
        }

        return new DungeonMap
        {
            Width = width,
            Height = height,
            Kind = kind,
            RoomSalt = room,
            DoorSlot = door,
            Seed = seed,
            Layout = new DungeonLayout
            {
                Rooms = new[]
                {
                    new RoomPlan { Category = RoomCategory.Combat },
                },
            },
        };
    }

    /// <summary>测试用固定调色板：按格类型返回固定色，其余返回白。</summary>
    private sealed class FakePalette : ITilePalette
    {
        public uint RgbaFor(DungeonCellKind kind, bool inRoom, RoomCategory category, int x, int z)
            => kind switch
            {
                DungeonCellKind.Floor => 0x112233FF,
                DungeonCellKind.Wall => 0x445566FF,
                _ => 0xFFFFFFFF,
            };
    }

    private static (World World, MapTileSpawnSystem System, SystemPipeline Pipeline) Build(
        TileCatalog catalog, ITilePalette? palette = null)
    {
        var world = new World();
        var system = new MapTileSpawnSystem(CellMeters, catalog, palette);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(system, 0);
        pipeline.Build();
        return (world, system, pipeline);
    }

    /// <summary>执行一帧管线并提交命令（换图的实体变更在帧末落地）。</summary>
    private static void Step(World world, SystemPipeline pipeline)
    {
        pipeline.ExecuteGroup(UpdateGroup.Update, 1f / 60f);
        world.Commands.Flush();
    }

    /// <summary>当前世界里活着的 MapCell 实体数。</summary>
    private static int CountCells(World world)
    {
        int n = 0;
        world.Query<MapCell>().ForEach((Span<MapCell> cells) => n += cells.Length);
        return n;
    }

    /// <summary>取目标格的样式三元组；同时断言 MapCell 与 TileStyle 属于同一实体。</summary>
    private static (uint Color, float Height, bool Sunken) StyleAt(World world, int x, int z)
    {
        bool found = false;
        uint color = 0;
        float height = 0f;
        bool sunken = false;
        world.Query<MapCell, TileStyle>().ForEach(
            (Span<MapCell> cells, Span<TileStyle> styles) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i].X != x || cells[i].Z != z)
                    {
                        continue;
                    }
                    Assert.AreEqual(cells[i].Owner, styles[i].Owner, "MapCell 与 TileStyle 必须属于同一实体");
                    color = styles[i].ColorRgba;
                    height = styles[i].HeightMeters;
                    sunken = styles[i].Sunken;
                    found = true;
                }
            });

        if (!found)
        {
            Assert.Fail("找不到格 (" + x + "," + z + ") 的 TileStyle");
        }
        return (color, height, sunken);
    }

    [TestMethod]
    public void EveryMapCell_HasTileStyle()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(new TileCatalog());
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        int styled = 0;
        world.Query<MapCell, TileStyle>()
            .ForEach((Span<MapCell> cells, Span<TileStyle> styles) => styled += cells.Length);

        int cells = CountCells(world);
        Assert.AreEqual(15, cells, "5×3 共 15 格");
        Assert.AreEqual(cells, system.SpawnedCount);
        Assert.AreEqual(cells, styled, "每个 MapCell 实体都应同时带 TileStyle");
    }

    [TestMethod]
    public void PresetColors_AppliedByKind()
    {
        TileCatalog catalog = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"models\":[{\"color\":\"#FF0000FF\",\"height\":0.1,\"sunken\":true}]},"
            + "{\"cellKind\":\"Wall\",\"models\":[{\"color\":\"#0000FFFF\",\"height\":0.5,\"sunken\":false}]}"
            + "]}");
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(catalog);
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        (uint floorColor, float floorHeight, bool floorSunken) = StyleAt(world, 1, 1);
        Assert.AreEqual(0xFF0000FFu, floorColor);
        Assert.AreEqual(0.1f * CellMeters, floorHeight, 1e-4f);
        Assert.IsTrue(floorSunken);

        (uint wallColor, float wallHeight, bool wallSunken) = StyleAt(world, 0, 1);
        Assert.AreEqual(0x0000FFFFu, wallColor);
        Assert.AreEqual(0.5f * CellMeters, wallHeight, 1e-4f);
        Assert.IsFalse(wallSunken);
    }

    [TestMethod]
    public void SameMapAndPreset_IsStable()
    {
        TileCatalog catalog = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"models\":[{\"color\":\"#FF0000FF\",\"height\":0.1,\"sunken\":true}]},"
            + "{\"cellKind\":\"Wall\",\"models\":[{\"color\":\"#0000FFFF\",\"height\":0.5,\"sunken\":false}]}"
            + "]}");
        DungeonMap map = MakeRoomsMap(seed: 4242);

        (World first, MapTileSpawnSystem firstSystem, SystemPipeline firstPipeline) = Build(catalog);
        firstSystem.Load(in map);
        Step(first, firstPipeline);

        (World second, MapTileSpawnSystem secondSystem, SystemPipeline secondPipeline) = Build(catalog);
        secondSystem.Load(in map);
        Step(second, secondPipeline);

        int compared = 0;
        first.Query<MapCell, TileStyle>().ForEach(
            (Span<MapCell> cells, Span<TileStyle> styles) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    (uint color, float height, bool sunken) = StyleAt(second, cells[i].X, cells[i].Z);
                    Assert.AreEqual(styles[i].ColorRgba, color);
                    Assert.AreEqual(styles[i].HeightMeters, height, 1e-4f);
                    Assert.AreEqual(styles[i].Sunken, sunken);
                    compared++;
                }
            });

        Assert.AreEqual(15, compared, "两张图逐格都应可比");
    }

    [TestMethod]
    public void DifferentPreset_ChangesStyle()
    {
        TileCatalog red = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"models\":[{\"color\":\"#FF0000FF\"}]}"
            + "]}");
        TileCatalog green = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"models\":[{\"color\":\"#00FF00FF\"}]}"
            + "]}");
        DungeonMap map = MakeRoomsMap();

        (World redWorld, MapTileSpawnSystem redSystem, SystemPipeline redPipeline) = Build(red);
        redSystem.Load(in map);
        Step(redWorld, redPipeline);

        (World greenWorld, MapTileSpawnSystem greenSystem, SystemPipeline greenPipeline) = Build(green);
        greenSystem.Load(in map);
        Step(greenWorld, greenPipeline);

        Assert.AreEqual(0xFF0000FFu, StyleAt(redWorld, 1, 1).Color);
        Assert.AreEqual(0x00FF00FFu, StyleAt(greenWorld, 1, 1).Color);
    }

    [TestMethod]
    public void NoMatchingRule_FallsBackToDefaults()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(new TileCatalog());
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        int checkedCells = 0;
        world.Query<MapCell, TileStyle>().ForEach(
            (Span<MapCell> cells, Span<TileStyle> styles) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    DungeonCellKind kind = cells[i].Kind;
                    Assert.AreEqual(TileStyleDefaults.RgbaFor(kind), styles[i].ColorRgba);
                    Assert.AreEqual(TileStyleDefaults.HeightRatioFor(kind) * CellMeters, styles[i].HeightMeters, 1e-4f);
                    Assert.AreEqual(TileStyleDefaults.SunkenFor(kind), styles[i].Sunken);
                    checkedCells++;
                }
            });

        Assert.AreEqual(15, checkedCells, "每格都应回退到按类型的默认样式");
    }

    [TestMethod]
    public void RoomCategory_SelectsRule()
    {
        // 刻意不放通配 Floor 规则，否则加权轮盘会让 Combat 房的 Floor 结果不确定。
        TileCatalog catalog = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"roomCategories\":[\"Boss\"],\"models\":[{\"color\":\"#00FF00FF\"}]},"
            + "{\"cellKind\":\"Wall\",\"models\":[{\"color\":\"#0000FFFF\"}]}"
            + "]}");
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(catalog);
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        Assert.AreEqual(0x00FF00FFu, StyleAt(world, 3, 1).Color, "Boss 房 Floor 命中绿规则");
        Assert.AreEqual(TileStyleDefaults.RgbaFor(DungeonCellKind.Floor), StyleAt(world, 1, 1).Color,
            "Combat 房 Floor 没有命中规则，回退默认色");
    }

    /// <summary>当前世界里「同时带 MapCell 与 TileStyle」的实体数。</summary>
    private static int CountStyled(World world)
    {
        int n = 0;
        world.Query<MapCell, TileStyle>()
            .ForEach((Span<MapCell> cells, Span<TileStyle> styles) => n += cells.Length);
        return n;
    }

    /// <summary>该格是否存在 TileStyle（存在返回 true；查不到返回 false，不 fail）。</summary>
    private static bool HasStyleAt(World world, int x, int z)
    {
        bool found = false;
        world.Query<MapCell, TileStyle>().ForEach(
            (Span<MapCell> cells, Span<TileStyle> styles) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i].X == x && cells[i].Z == z)
                    {
                        found = true;
                    }
                }
            });
        return found;
    }

    [TestMethod]
    public void VoidWalls_HaveNoTileStyle()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(new TileCatalog());
        DungeonMap map = MakeVoidWallMap();

        system.Load(in map);
        Step(world, pipeline);

        Assert.AreEqual(35, system.SpawnedCount, "7×5 共 35 格全部生成实体");
        Assert.IsTrue(system.StyledCount < system.SpawnedCount, "深处的填充墙不下发 TileStyle");
        Assert.AreEqual(system.StyledCount, CountStyled(world), "带 TileStyle 的实体数应等于 StyledCount");

        Assert.IsFalse(HasStyleAt(world, 6, 0), "远离房间的填充墙不该有 TileStyle");
        Assert.IsTrue(HasStyleAt(world, 2, 1), "紧贴房间地面的墙圈应有 TileStyle");
    }

    [TestMethod]
    public void PaletteOverridesCatalogColor_KeepsPresetHeight()
    {
        TileCatalog catalog = Parse(
            "{\"schemaVersion\":1,\"rules\":["
            + "{\"cellKind\":\"Floor\",\"models\":[{\"color\":\"#AABBCCFF\",\"height\":0.25,\"sunken\":true}]},"
            + "{\"cellKind\":\"Wall\",\"models\":[{\"color\":\"#00FF00FF\",\"height\":0.5,\"sunken\":false}]}"
            + "]}");
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(catalog, new FakePalette());
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        (uint floorColor, float floorHeight, bool floorSunken) = StyleAt(world, 1, 1);
        Assert.AreEqual(0x112233FFu, floorColor, "调色板覆盖预设色");
        Assert.AreEqual(0.25f * CellMeters, floorHeight, 1e-4f, "高度仍取预设模型的口径");
        Assert.IsTrue(floorSunken, "Sunken 仍取预设模型的口径");

        (uint wallColor, _, _) = StyleAt(world, 0, 1);
        Assert.AreEqual(0x445566FFu, wallColor, "墙色也由调色板决定");
    }

    [TestMethod]
    public void StyledCount_EqualsTileStyleEntityCount()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build(new TileCatalog());
        DungeonMap map = MakeRoomsMap();

        system.Load(in map);
        Step(world, pipeline);

        Assert.AreEqual(CountStyled(world), system.StyledCount,
            "StyledCount 必须等于同时带 MapCell 与 TileStyle 的实体数");
    }
}

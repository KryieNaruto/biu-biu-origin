using System;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// 地图「可走性 / 出生格 / 按坐标查格子」的回归用例（零 Godot）。
/// <para>
/// 覆盖两类契约：
/// <list type="number">
/// <item><see cref="MapCells"/> 的纯函数：<see cref="MapCells.IsWalkable"/> 与
/// <see cref="MapCells.TryFindSpawnCell"/>（最近者 + 并列取 index 最小 + 全无地面返回 false）。</item>
/// <item><see cref="MapTileSpawnSystem"/> 的稠密索引：<see cref="MapTileSpawnSystem.TryGetCellKind"/> /
/// <see cref="MapTileSpawnSystem.IsWalkable"/> / <see cref="MapTileSpawnSystem.TryFindNearestWalkable"/>
/// 在「装载 → 执行一帧 → 命令提交」之后能正确按格坐标查格子，换图后旧坐标失效。</item>
/// </list>
/// 这些一旦错，症状都是「人物出生在墙里 / 找不到落脚点 / 面向旧地图的格子」——编译和守卫都发现不了。
/// </para>
/// </summary>
[TestClass]
public sealed class MapCellWalkabilityTests
{
    private const float CellMeters = 6f;

    /// <summary>造一张 <paramref name="width"/>×<paramref name="height"/>、全部填 <paramref name="fill"/> 的图。</summary>
    private static DungeonMap MakeMap(int width, int height, DungeonCellKind fill = DungeonCellKind.Floor)
    {
        int count = width * height;
        var kind = new DungeonCellKind[count];
        var room = new int[count];
        var door = new int[count];
        for (int i = 0; i < count; i++)
        {
            kind[i] = fill;
            room[i] = -1;
            door[i] = -1;
        }

        return new DungeonMap
        {
            Width = width,
            Height = height,
            Kind = kind,
            RoomSalt = room,
            DoorSlot = door,
        };
    }

    private static (World World, MapTileSpawnSystem System, SystemPipeline Pipeline) Build()
    {
        var world = new World();
        var system = new MapTileSpawnSystem(CellMeters);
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

    // ─────────────────────────────────────────────────────────────
    // MapCells.IsWalkable
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void IsWalkable_FourWalkableKinds_AreTrue()
    {
        Assert.IsTrue(MapCells.IsWalkable(DungeonCellKind.Floor), "Floor 应可走");
        Assert.IsTrue(MapCells.IsWalkable(DungeonCellKind.Door), "Door 应可走");
        Assert.IsTrue(MapCells.IsWalkable(DungeonCellKind.Corridor), "Corridor 应可走");
        Assert.IsTrue(MapCells.IsWalkable(DungeonCellKind.SecretPassage), "SecretPassage 应可走");
    }

    [TestMethod]
    public void IsWalkable_ThreeBlockedKinds_AreFalse()
    {
        Assert.IsFalse(MapCells.IsWalkable(DungeonCellKind.Wall), "Wall 不应可走");
        Assert.IsFalse(MapCells.IsWalkable(DungeonCellKind.Obstacle), "Obstacle 不应可走");
        Assert.IsFalse(MapCells.IsWalkable(DungeonCellKind.OutOfGrid), "OutOfGrid 不应可走");
    }

    // ─────────────────────────────────────────────────────────────
    // MapCells.TryFindSpawnCell
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void TryFindSpawnCell_SingleFloor_ReturnsIt()
    {
        // 5×5 全墙，只有 (3,3) 是 Floor。
        DungeonMap map = MakeMap(5, 5, DungeonCellKind.Wall);
        map.Kind[map.Index(3, 3)] = DungeonCellKind.Floor;

        bool found = MapCells.TryFindSpawnCell(in map, 0, 0, out int x, out int z);

        Assert.IsTrue(found, "有 Floor 时应找到出生格");
        Assert.AreEqual(3, x);
        Assert.AreEqual(3, z);
    }

    [TestMethod]
    public void TryFindSpawnCell_NearestAndTieBreaksToSmallestIndex()
    {
        // 5×5 全墙，Floor 在 (1,1) 与 (3,3)。
        DungeonMap map = MakeMap(5, 5, DungeonCellKind.Wall);
        map.Kind[map.Index(1, 1)] = DungeonCellKind.Floor;
        map.Kind[map.Index(3, 3)] = DungeonCellKind.Floor;

        // 偏好点 (2,2)：两格距离平方都是 2 → 并列，取 index 更小的 (1,1)（1*5+1=6 < 3*5+3=18）。
        Assert.IsTrue(MapCells.TryFindSpawnCell(in map, 2, 2, out int tx, out int tz));
        Assert.AreEqual(1, tx, "并列时应取 z*Width+x 更小者");
        Assert.AreEqual(1, tz);

        // 偏好点 (4,4)：最近的应是 (3,3)（距离 2），(1,1) 距离 18 —— 证明真的按距离挑，不是永远返回最小 index。
        Assert.IsTrue(MapCells.TryFindSpawnCell(in map, 4, 4, out int nx, out int nz));
        Assert.AreEqual(3, nx);
        Assert.AreEqual(3, nz);
    }

    [TestMethod]
    public void TryFindSpawnCell_NoFloorFallsBackToDoorOrCorridor()
    {
        // 全墙，只有一个 Corridor：没有 Floor 时应退而取 Corridor。
        DungeonMap map = MakeMap(3, 3, DungeonCellKind.Wall);
        map.Kind[map.Index(0, 2)] = DungeonCellKind.Corridor;

        bool found = MapCells.TryFindSpawnCell(in map, 0, 0, out int x, out int z);

        Assert.IsTrue(found, "没有 Floor 时应退而用 Corridor");
        Assert.AreEqual(0, x);
        Assert.AreEqual(2, z);
    }

    [TestMethod]
    public void TryFindSpawnCell_AllBlocked_ReturnsFalseWithMinusOne()
    {
        DungeonMap map = MakeMap(4, 4, DungeonCellKind.Wall);

        bool found = MapCells.TryFindSpawnCell(in map, 1, 1, out int x, out int z);

        Assert.IsFalse(found);
        Assert.AreEqual(-1, x);
        Assert.AreEqual(-1, z);
    }

    [TestMethod]
    public void TryFindSpawnCell_InvalidMap_ReturnsFalseWithoutThrowing()
    {
        // default(DungeonMap) 的 IsValid 为 false（数组为 null）。
        DungeonMap invalid = default;

        bool found = MapCells.TryFindSpawnCell(in invalid, 0, 0, out int x, out int z);

        Assert.IsFalse(found);
        Assert.AreEqual(-1, x);
        Assert.AreEqual(-1, z);
    }

    // ─────────────────────────────────────────────────────────────
    // MapTileSpawnSystem 的按格索引
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void System_IsWalkable_ReadsLoadedMap_AndReplacesOnReload()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();

        // 3×3 全墙，只有 (1,1) 是 Floor。
        DungeonMap first = MakeMap(3, 3, DungeonCellKind.Wall);
        first.Kind[first.Index(1, 1)] = DungeonCellKind.Floor;
        system.Load(in first);
        Step(world, pipeline);

        Assert.IsTrue(system.IsWalkable(1, 1), "(1,1) 是 Floor，应可走");
        Assert.IsFalse(system.IsWalkable(0, 0), "(0,0) 是 Wall，不应可走");
        Assert.IsFalse(system.IsWalkable(-1, 0), "越界列应返回 false");
        Assert.IsFalse(system.IsWalkable(0, 3), "越界行应返回 false");
        Assert.IsTrue(system.TryGetCellKind(1, 1, out DungeonCellKind kind));
        Assert.AreEqual(DungeonCellKind.Floor, kind);

        // 换一张镜像图：只有 (0,0) 是 Floor。
        DungeonMap second = MakeMap(3, 3, DungeonCellKind.Wall);
        second.Kind[second.Index(0, 0)] = DungeonCellKind.Floor;
        system.Load(in second);
        Step(world, pipeline);

        Assert.IsFalse(system.IsWalkable(1, 1), "换图后旧坐标应失效（该格变成 Wall）");
        Assert.IsTrue(system.IsWalkable(0, 0), "换图后新坐标应生效");
    }

    [TestMethod]
    public void System_TryFindNearestWalkable_ReturnsRingNearest()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();

        // 3×3 全 Floor，只有中心 (1,1) 是 Wall。
        DungeonMap map = MakeMap(3, 3, DungeonCellKind.Floor);
        map.Kind[map.Index(1, 1)] = DungeonCellKind.Wall;
        system.Load(in map);
        Step(world, pipeline);

        Assert.IsFalse(system.IsWalkable(1, 1), "中心是 Wall");

        // 半径 1 的整环都是 Floor；按 z 再 x 升序，第一个是 (0,0)。
        Assert.IsTrue(system.TryFindNearestWalkable(1, 1, 1, out int x, out int z));
        Assert.AreEqual(0, x, "切比雪夫半径 1、按 z 再 x 升序的第一个可走格是 (0,0)");
        Assert.AreEqual(0, z);

        // 半径为 0 且自身不可走 → 找不到。
        Assert.IsFalse(system.TryFindNearestWalkable(1, 1, 0, out int nx, out int nz));
        Assert.AreEqual(-1, nx);
        Assert.AreEqual(-1, nz);
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// 「地图格 → ECS 组件」数据契约（<see cref="MapCell"/> / <see cref="MapCells"/> / <see cref="TileGridSpace"/>）的回归用例。
/// <para>
/// 这一层刻意零 Godot 依赖，所以能在裸测试进程里证明：
/// 「整张图摊成格子」「图外格不产出」「行优先顺序」「格坐标 → 世界坐标」四件事的形状。
/// 这些形状一旦错，症状是「实体错位半格 / 多出幽灵实体」，编译与守卫都抓不到。
/// </para>
/// </summary>
[TestClass]
public sealed class MapCellTests
{
    private const int Width = 4;
    private const int Height = 3;

    /// <summary>
    /// 造一张 4×3 的图，(1,1) 故意设为 <see cref="DungeonCellKind.OutOfGrid"/>，
    /// 其余格填可区分的值，便于逐格比对 X/Z/Kind/RoomSlot/DoorSlot。
    /// </summary>
    private static DungeonMap MakeMap()
    {
        var kind = new DungeonCellKind[Width * Height];
        var room = new int[Width * Height];
        var door = new int[Width * Height];

        for (int z = 0; z < Height; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = (z * Width) + x;
                // 用 (x, z) 编码出可区分、且与源数组一一对应的值。
                kind[i] = (x == 1 && z == 1) ? DungeonCellKind.OutOfGrid : (DungeonCellKind)((x + z) % 5 + 1);
                room[i] = (x * 10) + z;
                door[i] = (x == 1 && z == 1) ? -1 : (z * 10) + x;
            }
        }

        return new DungeonMap
        {
            Width = Width,
            Height = Height,
            Kind = kind,
            RoomSalt = room,
            DoorSlot = door,
            // Layout 留 default：本层只读三张并行数组，不碰布局。
        };
    }

    [TestMethod]
    public void Collect_MatchesSourceGrid()
    {
        DungeonMap map = MakeMap();
        var output = new List<MapCell>();

        int count = MapCells.Collect(in map, output);

        // 12 格 - 1 个 OutOfGrid = 11。
        Assert.AreEqual(11, count);
        Assert.AreEqual(count, output.Count);

        int j = 0;
        for (int z = 0; z < Height; z++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = map.Index(x, z);
                if (map.Kind[i] == DungeonCellKind.OutOfGrid)
                {
                    continue;
                }

                MapCell cell = output[j++];
                Assert.AreEqual(x, cell.X, "X 应与源列一致");
                Assert.AreEqual(z, cell.Z, "Z 应与源行一致");
                Assert.AreEqual(map.Kind[i], cell.Kind);
                Assert.AreEqual(map.RoomSalt[i], cell.RoomSlot);
                Assert.AreEqual(map.DoorSlot[i], cell.DoorSlot);
            }
        }

        Assert.AreEqual(11, j, "源网格里非图外格的数量应与收集结果一致");
    }

    [TestMethod]
    public void Collect_SkipsOutOfGrid()
    {
        DungeonMap map = MakeMap();
        var output = new List<MapCell>();

        MapCells.Collect(in map, output);

        Assert.IsFalse(output.Any(c => c.Kind == DungeonCellKind.OutOfGrid),
            "图外格不应产出 ECS 数据（否则会造出什么都不代表的实体）");
    }

    [TestMethod]
    public void Collect_UsesRowMajorOrder()
    {
        DungeonMap map = MakeMap();
        var output = new List<MapCell>();

        MapCells.Collect(in map, output);

        Assert.AreEqual(0, output[0].X);
        Assert.AreEqual(0, output[0].Z, "第 0 项应是 (0,0)");
        Assert.AreEqual(1, output[1].X);
        Assert.AreEqual(0, output[1].Z, "第 1 项应是 (1,0)：行优先、x 内层");
    }

    [TestMethod]
    public void Collect_NullOutput_Throws()
    {
        DungeonMap map = MakeMap();

        Assert.ThrowsExactly<ArgumentNullException>(() => MapCells.Collect(in map, null!));
    }

    [TestMethod]
    public void GridSpace_Center_MapsCellCenter()
    {
        Vector3 origin = TileGridSpace.Center(0, 0, 6f);
        Assert.AreEqual(3f, origin.X, 1e-4f);
        Assert.AreEqual(0f, origin.Y, 1e-4f);
        Assert.AreEqual(3f, origin.Z, 1e-4f);

        Vector3 cell = TileGridSpace.Center(2, 3, 6f);
        Assert.AreEqual(15f, cell.X, 1e-4f);
        Assert.AreEqual(0f, cell.Y, 1e-4f);
        Assert.AreEqual(21f, cell.Z, 1e-4f);
    }

    [TestMethod]
    public void GridSpace_RejectsNonPositiveCell()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TileGridSpace.Center(0, 0, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TileGridSpace.Center(0, 0, -1f));
    }

    [TestMethod]
    public void MapCell_IdentityIsFirstField()
    {
        FieldInfo first = typeof(MapCell).GetFields()[0];

        Assert.AreEqual(nameof(MapCell.Owner), first.Name, "第一个字段必须是身份字段 Owner");
        Assert.IsNotNull(first.GetCustomAttribute<IdentityAttribute>(),
            "第一个字段必须标 [Identity]（内核据此识别实体身份）");
    }
}
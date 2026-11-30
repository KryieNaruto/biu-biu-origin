using System;
using System.Numerics;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// <see cref="MapTileSpawnSystem"/> 的回归用例：证明「一张图 → 每格一个实体」这条装配线
/// 在裸 ECS 进程里确实成立（零 Godot 依赖）。
/// <para>
/// 覆盖的形状：格子数正确 / 每格都带 <see cref="MapCell"/> 与 <see cref="Transform3"/> 且位置是格中心 /
/// 换图先销毁旧实体 / 同一张图不重复生成 / 版本号递增 / 非法格边长被拒。
/// 这些一旦错，症状都是「格子多出来、少掉或错位」——编译和守卫都发现不了。
/// </para>
/// </summary>
[TestClass]
public sealed class MapTileSpawnSystemTests
{
    private const float CellMeters = 6f;

    /// <summary>
    /// 造一张 <paramref name="width"/>×<paramref name="height"/> 的图，其余格全为 Floor；
    /// <paramref name="outX"/>/<paramref name="outZ"/> 为非负时把该格打成 OutOfGrid（用于控制有效格数）。
    /// </summary>
    private static DungeonMap MakeMap(int width, int height, int outX = -1, int outZ = -1)
    {
        var kind = new DungeonCellKind[width * height];
        var room = new int[width * height];
        var door = new int[width * height];

        for (int z = 0; z < height; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (z * width) + x;
                kind[i] = (x == outX && z == outZ) ? DungeonCellKind.OutOfGrid : DungeonCellKind.Floor;
                room[i] = -1;
                door[i] = -1;
            }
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

    /// <summary>当前世界里活着的 MapCell 实体数（EntityCount 是槽位高水位，不能当活实体数用）。</summary>
    private static int CountCells(World world)
    {
        int n = 0;
        world.Query<MapCell>().ForEach((Span<MapCell> cells) => n += cells.Length);
        return n;
    }

    [TestMethod]
    public void Load_SpawnsOneEntityPerCell()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();
        // 4×3 = 12 格，抠掉 (1,1) 的图外格 → 11。
        DungeonMap map = MakeMap(4, 3, outX: 1, outZ: 1);

        system.Load(in map);
        Step(world, pipeline);

        Assert.AreEqual(11, CountCells(world), "每个有效格应恰好一个实体");
        Assert.AreEqual(11, system.SpawnedCount);
        Assert.IsFalse(system.HasPendingMap, "执行一帧后不应再有待处理的地图");
    }

    [TestMethod]
    public void SpawnedEntities_HaveCellAndTransform()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();
        // 3×4 = 12 格，抠掉 (1,1) → 11；取 3 行以上是为了能验证 (2,3) 格。
        DungeonMap map = MakeMap(3, 4, outX: 1, outZ: 1);

        system.Load(in map);
        Step(world, pipeline);

        int seen = 0;
        bool found = false;
        Vector3 cellPosition = default;
        world.Query<MapCell, Transform3>().ForEach(
            (Span<MapCell> cells, Span<Transform3> transforms) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    seen++;
                    if (cells[i].X == 2 && cells[i].Z == 3)
                    {
                        found = true;
                        cellPosition = transforms[i].Position;
                        Assert.IsFalse(cells[i].Owner.IsNone, "MapCell.Owner 应由内核写入实体号，不能是 None");
                    }
                }
            });

        Assert.AreEqual(11, seen, "11 个实体都应同时带 MapCell 与 Transform3");
        Assert.IsTrue(found, "应存在 (2,3) 格");
        // (2 + 0.5) * 6 = 15；(3 + 0.5) * 6 = 21。
        Assert.AreEqual(15f, cellPosition.X, 1e-4f);
        Assert.AreEqual(0f, cellPosition.Y, 1e-4f);
        Assert.AreEqual(21f, cellPosition.Z, 1e-4f);
    }

    [TestMethod]
    public void Load_NewMap_ReplacesOldEntites()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();

        DungeonMap first = MakeMap(4, 3, outX: 1, outZ: 1);
        system.Load(in first);
        Step(world, pipeline);
        Assert.AreEqual(11, CountCells(world));

        Entity firstEntity = Entity.None;
        world.Query<MapCell>().ForEach((Span<MapCell> cells) =>
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (!cells[i].Owner.IsNone && firstEntity.IsNone)
                {
                    firstEntity = cells[i].Owner;
                }
            }
        });
        Assert.IsFalse(firstEntity.IsNone, "应能抓到一个旧图实体句柄");

        // 2×1 全 Floor → 2 个实体，旧的 11 个应全部销毁。
        DungeonMap second = MakeMap(2, 1);
        system.Load(in second);
        Step(world, pipeline);

        Assert.IsFalse(world.IsAlive(firstEntity), "旧图的实体句柄必须失效");
        Assert.AreEqual(2, CountCells(world), "换图后只剩新图的格子");
        Assert.AreEqual(11, system.DestroyedCount);
        Assert.AreEqual(2, system.SpawnedCount);
    }

    [TestMethod]
    public void Execute_WithoutNewLoad_DoesNotDuplicate()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();
        DungeonMap map = MakeMap(4, 3, outX: 1, outZ: 1);

        system.Load(in map);
        Step(world, pipeline);
        Assert.AreEqual(11, CountCells(world));

        // 没有再次 Load：后续帧必须什么都不做。
        Step(world, pipeline);
        Step(world, pipeline);

        Assert.AreEqual(11, CountCells(world), "同一张图连续执行不应重复生成");
        Assert.AreEqual(11, system.SpawnedCount);
    }

    [TestMethod]
    public void Load_IncrementsVersion()
    {
        (World world, MapTileSpawnSystem system, SystemPipeline pipeline) = Build();
        Assert.AreEqual(0, system.Version);

        DungeonMap first = MakeMap(4, 3, outX: 1, outZ: 1);
        DungeonMap second = MakeMap(2, 1);
        system.Load(in first);
        system.Load(in second);

        Assert.AreEqual(2, system.Version);

        // 用完管线再释放世界，避免共享台架留下资源（不参与断言）。
        Step(world, pipeline);
    }

    [TestMethod]
    public void Constructor_RejectsNonPositiveCell()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MapTileSpawnSystem(0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MapTileSpawnSystem(-1f));
    }

    }
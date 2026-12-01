using System;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// <see cref="MapPropSpawnSystem"/> / <see cref="PropReclaimSystem"/> 的回归用例（零 Godot）：
/// 证明「一张图的 Props → 组件存在性决定语义」这条装配线成立。
/// <para>
/// 覆盖：5 类物件各生成一个实体 / 每格带样式 / 建筑·实心·可破坏挂 PropBlocking /
/// 可破坏复用伤害链路 / 奖励·陷阱只挂标记且不阻挡 / 换图清空并恢复可走 / 死亡物件被回收并解锁占格。
/// </para>
/// </summary>
[TestClass]
public sealed class MapPropSpawnSystemTests
{
	private const float CellMeters = 6f;
	private const int Width = 6;
	private const int Height = 6;

	private static DungeonMap MakeMap(DungeonProp[]? props = null)
	{
		var kind = new DungeonCellKind[Width * Height];
		var room = new int[Width * Height];
		var door = new int[Width * Height];

		for (int i = 0; i < kind.Length; i++)
		{
			kind[i] = DungeonCellKind.Floor;
			room[i] = -1;
			door[i] = -1;
		}

		var layout = new DungeonLayout
		{
			Rooms = new[] { new RoomPlan { Category = RoomCategory.Combat } },
		};

		return new DungeonMap
		{
			Width = Width,
			Height = Height,
			Kind = kind,
			RoomSalt = room,
			DoorSlot = door,
			Layout = layout,
			Props = props!,
		};
	}

	/// <summary>5 类物件各一个：建筑 2×2、奖励、可破坏、实心、陷阱，全部 RoomSlot=0。</summary>
	private static DungeonProp[] MakeProps() => new[]
	{
		new DungeonProp { Kind = DungeonPropKind.Building, X = 1, Z = 1, Width = 2, Depth = 2, RoomSlot = 0, Variant = -1 },
		new DungeonProp { Kind = DungeonPropKind.Reward, X = 3, Z = 1, Width = 1, Depth = 1, RoomSlot = 0, Variant = -1 },
		new DungeonProp { Kind = DungeonPropKind.Breakable, X = 4, Z = 1, Width = 1, Depth = 1, RoomSlot = 0, Variant = -1 },
		new DungeonProp { Kind = DungeonPropKind.Solid, X = 3, Z = 3, Width = 1, Depth = 1, RoomSlot = 0, Variant = -1 },
		new DungeonProp { Kind = DungeonPropKind.Trap, X = 4, Z = 3, Width = 1, Depth = 1, RoomSlot = 0, Variant = -1 },
	};

	private static (World World, MapTileSpawnSystem Tile, MapPropSpawnSystem Prop, PropReclaimSystem Reclaim, SystemPipeline Pipeline) Build()
	{
		var world = new World();
		var tile = new MapTileSpawnSystem(CellMeters);
		var prop = new MapPropSpawnSystem(CellMeters, tile);
		var reclaim = new PropReclaimSystem(tile);
		var pipeline = new SystemPipeline(world);
		pipeline.Add(tile, 0);
		pipeline.Add(reclaim, 1);
		pipeline.Add(prop, 2);
		pipeline.Build();
		return (world, tile, prop, reclaim, pipeline);
	}

	private static void Step(World world, SystemPipeline pipeline)
	{
		pipeline.ExecuteGroup(UpdateGroup.Update, 1f / 60f);
		world.Commands.Flush();
	}

	private static int CountProps(World world)
	{
		int n = 0;
		world.Query<MapProp>().ForEach((Span<MapProp> props) => n += props.Length);
		return n;
	}

	private static int CountStyled(World world)
	{
		int n = 0;
		world.Query<MapProp, PropStyle>().ForEach((Span<MapProp> _, Span<PropStyle> __) => n += __.Length);
		return n;
	}

	private static Entity FindProp(World world, DungeonPropKind kind)
	{
		Entity found = Entity.None;
		world.Query<MapProp>().ForEach((Span<MapProp> props) =>
		{
			for (int i = 0; i < props.Length; i++)
			{
				if (props[i].Kind == kind)
				{
					found = props[i].Owner;
				}
			}
		});
		return found;
	}

	[TestMethod]
	public void Load_SpawnsOneEntityPerProp()
	{
		(World world, _, MapPropSpawnSystem prop, _, SystemPipeline pipeline) = Build();
		DungeonMap map = MakeMap(MakeProps());

		prop.Load(in map);
		Step(world, pipeline);

		Assert.AreEqual(5, prop.SpawnedCount);
		Assert.AreEqual(5, CountProps(world));
		Assert.AreEqual(5, CountStyled(world), "每个物件都应带 PropStyle");
	}

	[TestMethod]
	public void Load_AssignsComponentsByKind()
	{
		(World world, _, MapPropSpawnSystem prop, _, SystemPipeline pipeline) = Build();
		DungeonMap map = MakeMap(MakeProps());
		prop.Load(in map);
		Step(world, pipeline);

		Entity building = FindProp(world, DungeonPropKind.Building);
		Entity solid = FindProp(world, DungeonPropKind.Solid);
		Entity breakable = FindProp(world, DungeonPropKind.Breakable);
		Entity reward = FindProp(world, DungeonPropKind.Reward);
		Entity trap = FindProp(world, DungeonPropKind.Trap);

		Assert.IsTrue(world.TryGet(building, out PropBlocking _), "建筑应阻挡");
		Assert.IsTrue(world.TryGet(solid, out PropBlocking _), "实心应阻挡");
		Assert.IsTrue(world.TryGet(breakable, out PropBlocking _), "可破坏应阻挡");
		Assert.IsFalse(world.TryGet(reward, out PropBlocking _), "奖励不应阻挡");
		Assert.IsFalse(world.TryGet(trap, out PropBlocking _), "陷阱不应阻挡");

		Assert.IsTrue(world.TryGet(breakable, out Health health));
		Assert.IsFalse(health.IsDead);
		Assert.IsTrue(world.TryGet(breakable, out Hurtbox hurtbox));
		Assert.IsTrue(hurtbox.Radius > 0f);
		Assert.IsTrue(world.TryGet(breakable, out Team team));
		Assert.AreEqual(TeamId.Destructible, team.Value);
		Assert.IsTrue(world.TryGet(breakable, out DeathState death));
		Assert.IsFalse(death.IsDead);
		Assert.IsTrue(world.TryGet(breakable, out IncomingDamage _));

		Assert.IsTrue(world.TryGet(reward, out PropPickup _));
		Assert.IsTrue(world.TryGet(trap, out PropTrap _));
	}

	[TestMethod]
	public void Blocking_PropsMakeCellsUnwalkable()
	{
		(World world, MapTileSpawnSystem tile, MapPropSpawnSystem prop, _, SystemPipeline pipeline) = Build();
		DungeonMap map = MakeMap(MakeProps());
		tile.Load(in map);
		prop.Load(in map);
		Step(world, pipeline);

		Assert.IsFalse(tile.IsWalkable(1, 1), "建筑占格不可走");
		Assert.IsFalse(tile.IsWalkable(2, 2), "建筑另一格不可走");
		Assert.IsFalse(tile.IsWalkable(4, 1), "可破坏物不可走");
		Assert.IsFalse(tile.IsWalkable(3, 3), "实心物不可走");

		Assert.IsTrue(tile.IsWalkable(3, 1), "奖励格仍可走");
		Assert.IsTrue(tile.IsWalkable(4, 3), "陷阱格仍可走");

		// 建筑 2×2（4）+ 可破坏（1）+ 实心（1）= 6 格。
		Assert.AreEqual(6, prop.BlockedCellCount);
	}

	[TestMethod]
	public void Load_EmptyMap_RemovesPropsAndRestoresWalkable()
	{
		(World world, MapTileSpawnSystem tile, MapPropSpawnSystem prop, _, SystemPipeline pipeline) = Build();
		DungeonMap first = MakeMap(MakeProps());
		tile.Load(in first);
		prop.Load(in first);
		Step(world, pipeline);
		Assert.IsFalse(tile.IsWalkable(1, 1));

		DungeonMap empty = MakeMap();
		prop.Load(in empty);
		Step(world, pipeline);

		Assert.AreEqual(0, prop.SpawnedCount);
		Assert.AreEqual(0, CountProps(world));
		Assert.IsTrue(tile.IsWalkable(1, 1), "换空图后旧物件的占格必须解除");
		Assert.IsTrue(tile.IsWalkable(4, 1));
	}

	[TestMethod]
	public void DeadBreakable_IsReclaimed()
	{
		(World world, MapTileSpawnSystem tile, MapPropSpawnSystem prop, PropReclaimSystem reclaim, SystemPipeline pipeline) = Build();
		DungeonMap map = MakeMap(MakeProps());
		tile.Load(in map);
		prop.Load(in map);
		Step(world, pipeline);

		Entity breakable = FindProp(world, DungeonPropKind.Breakable);
		Assert.IsTrue(world.TryGet(breakable, out Health health));
		health.IsDead = true;
		world.Set(breakable, in health);
		Assert.IsTrue(world.TryGet(breakable, out DeathState death));
		death.IsDead = true;
		world.Set(breakable, in death);

		Step(world, pipeline);

		Assert.AreEqual(1, reclaim.ReclaimedLastFrame);
		Assert.AreEqual(4, CountProps(world), "被回收的可破坏物应从世界里消失");
		Assert.IsFalse(world.IsAlive(breakable));
		Assert.IsTrue(tile.IsWalkable(4, 1), "回收后原格恢复可走");
	}

	[TestMethod]
	public void Load_IncrementsVersion()
	{
		(World world, _, MapPropSpawnSystem prop, _, SystemPipeline pipeline) = Build();
		Assert.AreEqual(0, prop.Version);

		DungeonMap withProps = MakeMap(MakeProps());
		prop.Load(in withProps);
		DungeonMap empty = MakeMap();
		prop.Load(in empty);
		Assert.AreEqual(2, prop.Version);

		Step(world, pipeline);
	}

	[TestMethod]
	public void Constructor_RejectsInvalidArguments()
	{
		var grid = new MapTileSpawnSystem(CellMeters);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MapPropSpawnSystem(0f, grid));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MapPropSpawnSystem(-1f, grid));
		Assert.ThrowsExactly<ArgumentNullException>(() => new MapPropSpawnSystem(CellMeters, null!));
	}
}
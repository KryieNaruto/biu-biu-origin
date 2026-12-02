using System;
using System.Globalization;
using Game.Core;
using Game.Core.Randomness;

namespace Game.Spawn.Rooms;

/// <summary>
/// 一套「种子 + 两根滑条」派生出来的完整地牢生成参数。
/// <para>
/// 它是 2D 调参面板与 3D 场景之间的**唯一真源**：同一套随机规则既不能在两处各写一半，
/// 也不能只有 2D 侧能生成出图。面板（<c>DungeonMap2DPanel</c>）与 3D 场景
/// （<c>DungeonGameScene</c>）都只调 <see cref="DungeonGenerationPreset.For"/>。
/// </para>
/// </summary>
public readonly struct DungeonGenerationPlan
{
	/// <summary>本次生成的种子（= <see cref="DungeonGenerationPreset.MakeSeed"/> 的返回值）。</summary>
	public int Seed { get; init; }

	/// <summary>规划器参数（房间数 / 尺寸 / 融合率 / 间隙……）。</summary>
	public DungeonConfig Dungeon { get; init; }

	/// <summary>2D 栅格化参数（障碍密度 / 留白……）。</summary>
	public DungeonMapConfig Map { get; init; }

	/// <summary>物件摆放参数（建筑 / 奖励 / 可破坏 / 不可破坏）。</summary>
	public DungeonPropConfig Props { get; init; }

	/// <summary>给 HUD 用的一句话（原文案保持与 2D 面板一致）。</summary>
	public string Describe { get; init; }
}

/// <summary>
/// 地牢生成参数的**共享预设**：从 2D 调参面板原样搬来的随机规则（随机区间 / 盐 / 常数都不变）。
/// <para>
/// <b>为什么要有这一层</b>：2D 面板曾是唯一能生成出合法地牢图的入口（<see cref="DungeonOptions"/>
/// 的 24×24 / 4~8 格默认值对 v4 规划器已失效，所有种子都「连续 32 次尝试没能生出合法地牢图」）。
/// 3D 场景若各自抄一份，就必然再次抄到失效的那套。把规则收成这个零 Godot 的静态类后，
/// 两个入口用同一份随机序列，改规则只改一处。
/// </para>
/// </summary>
public static class DungeonGenerationPreset
{
	/// <summary>百分比换算分母。</summary>
	private const float PercentScale = 100f; // arch-ok: 百分比换算，不是玩法数值

	/// <summary>随机子流的盐，避免与生成器的随机流相关。</summary>
	private const int SaltRolled = 0x7A11; // arch-ok: 随机子流盐（名字即契约），非玩法数值

	/// <summary>随机抽出来的一整套参数（抽一次用一次，抽到了什么会写进 <see cref="DungeonGenerationPlan.Describe"/>）。</summary>
	private readonly struct RolledParams
	{
		public int RoomCountTarget { get; init; }
		public int RoomCountTolerance { get; init; }
		public int HiddenRooms { get; init; }
		public int MinSpecials { get; init; }
		public int MaxSpecials { get; init; }
		public int MinBossDepth { get; init; }
		public int LoopDistance { get; init; }
		public int MinGap { get; init; }
		public int MaxGap { get; init; }
		public float ObstacleDensity { get; init; }
		public int ObstacleClearance { get; init; }
		public int BuildingsPerRoom { get; init; }
		public int BuildingMaxSide { get; init; }
		public int RewardsPerRoom { get; init; }
		public int BreakablesPerRoom { get; init; }
		public int SolidsPerRoom { get; init; }
		public int TrapsPerRoom { get; init; }
		public int PropClearance { get; init; }
		public int RoomSideMin { get; init; }
		public int RoomSideMax { get; init; }
	}

	/// <summary>
	/// 本次生成的种子 = 两根滑条的值 ⊕ 重掷计数（原面板 <c>MakeSeed</c> 原样搬）。
	/// <para>
	/// 只算滑条 → 按钮按了等于没按；只算计数 → 拖滑条反而可能出一模一样的图。
	/// </para>
	/// </summary>
	/// <param name="sceneSize">场景边长（格）。</param>
	/// <param name="fusePercent">融合率百分比。</param>
	/// <param name="reroll">重掷计数（每次按「重新生成」+1）。</param>
	public static int MakeSeed(int sceneSize, int fusePercent, int reroll)
	{
		// unchecked：乘法按 32 位回绕是**特性**（哈希），显式写出来以免将来打开溢出检查后编译失败。
		// arch-ok: 哈希乘法（决定种子分布），不是玩法数值
		int seed = unchecked((sceneSize * 73856093) ^ (fusePercent * 19349663));
		// arch-ok: 同上，把重掷计数混进不同位段，避免与滑条哈希碰撞
		return unchecked(seed ^ (reroll * 83492791));
	}

	/// <summary>
	/// 给定种子与滑条值，产出整套生成参数（原 <c>RollParams</c> + <c>BuildConfig</c> +
	/// <c>BuildMapConfig</c> + <c>BuildPropConfig</c> 的组合，行为逐字一致）。
	/// </summary>
	/// <param name="seed">生成种子（通常来自 <see cref="MakeSeed"/>）。</param>
	/// <param name="sceneSize">场景边长（格）。</param>
	/// <param name="fusePercent">融合率百分比（0~100）。</param>
	/// <param name="rules">随机与固定参数的唯一真源。</param>
	public static DungeonGenerationPlan For(int seed, int sceneSize, int fusePercent, DungeonGenerationRules rules)
	{
		RolledParams roll = RollParams(seed, rules);
		DungeonConfig dungeon = BuildConfig(in roll, sceneSize, fusePercent, rules);
		DungeonMapConfig map = BuildMapConfig(in roll, rules);
		DungeonPropConfig props = BuildPropConfig(in roll, rules);

		// 文案与 2D 面板 _rolled.Text 逐字一致：用户改不了随机值，但必须看得见。
		string describe = string.Format(
			CultureInfo.InvariantCulture,
			"种子 {0} · 本次随机：房间数 {1}±{2} · 隐藏房 {3} · 特殊房 ≤{4} · 间隙 {5}~{6} · 障碍 {7}% · 尺寸区间 {8}~{9} 格（融合率抬升后生效）",
			seed,
			roll.RoomCountTarget,
			roll.RoomCountTolerance,
			roll.HiddenRooms,
			roll.MaxSpecials,
			roll.MinGap,
			roll.MaxGap,
			(int)(roll.ObstacleDensity * PercentScale),
			dungeon.EffectiveRoomSideMin,
			dungeon.EffectiveRoomSideMax);

		return new DungeonGenerationPlan
		{
			Seed = seed,
			Dungeon = dungeon,
			Map = map,
			Props = props,
			Describe = describe,
		};
	}

	private static RolledParams RollParams(int seed, DungeonGenerationRules rules)
	{
		IRandomProvider rng = new DeterministicRandom(seed).Fork(SaltRolled);
		int lo = rng.NextInt(rules.RoomCountTarget.Min, rules.RoomCountTarget.Max);
		int tol = rng.NextInt(rules.RoomCountTolerance.Min, rules.RoomCountTolerance.Max);
		return new RolledParams
		{
			RoomCountTarget = lo,
			RoomCountTolerance = tol,
			HiddenRooms = rng.NextInt(rules.HiddenRooms.Min, rules.HiddenRooms.Max),
			MinSpecials = rules.MinSpecials,
			MaxSpecials = rng.NextInt(rules.MaxSpecials.Min, rules.MaxSpecials.Max),
			MinBossDepth = rng.NextInt(rules.MinBossDepth.Min, rules.MinBossDepth.Max),
			LoopDistance = rng.NextInt(rules.LoopDistance.Min, rules.LoopDistance.Max),
			MinGap = rules.MinGap,
			MaxGap = rng.NextInt(rules.MaxGap.Min, rules.MaxGap.Max),
			ObstacleDensity = rng.NextInt(rules.ObstacleDensityPercent.Min, rules.ObstacleDensityPercent.Max) / PercentScale,
			ObstacleClearance = rng.NextInt(rules.ObstacleClearance.Min, rules.ObstacleClearance.Max),
			BuildingsPerRoom = rng.NextInt(rules.BuildingsPerRoom.Min, rules.BuildingsPerRoom.Max),
			BuildingMaxSide = rng.NextInt(rules.BuildingMaxSide.Min, rules.BuildingMaxSide.Max),
			RewardsPerRoom = rng.NextInt(rules.RewardsPerRoom.Min, rules.RewardsPerRoom.Max),
			BreakablesPerRoom = rng.NextInt(rules.BreakablesPerRoom.Min, rules.BreakablesPerRoom.Max),
			SolidsPerRoom = rng.NextInt(rules.SolidsPerRoom.Min, rules.SolidsPerRoom.Max),
			PropClearance = rng.NextInt(rules.PropClearance.Min, rules.PropClearance.Max),
			// 尺寸区间在面板层再抖一下：融合率已经给出「10 起步、越高越大」的基调，
			// 这里让区间上界也随机（同一融合率每次生成的房间大小分布不同）。
			RoomSideMin = DungeonConfig.RoomSideFloor,
			RoomSideMax = DungeonConfig.RoomSideFloor + rng.NextInt(rules.RoomSideMaxExtra.Min, rules.RoomSideMaxExtra.Max),
			TrapsPerRoom = rng.NextInt(rules.TrapsPerRoom.Min, rules.TrapsPerRoom.Max),
		};
	}

	private static DungeonConfig BuildConfig(
		in RolledParams roll,
		int sceneSize,
		int fusePercent,
		DungeonGenerationRules rules)
	{
		float fuse = (float)fusePercent / PercentScale;
		// 起始房 / Boss 房沿用「比普通房大一点」的口径，尺寸下限同样受 10 格约束。
		int special = DungeonConfig.RoomSideFloor + rules.SpecialRoomExtraSide
			+ (int)(fuse * DungeonConfig.FuseSizeGrowthCells);
		return new DungeonConfig
		{
			GridWidth = sceneSize,
			GridHeight = sceneSize,
			RoomSide = roll.RoomSideMin,
			RoomSideMin = roll.RoomSideMin,
			RoomSideMax = roll.RoomSideMax,
			FuseChance = fuse,
			StartRoomSide = special,
			BossRoomSide = special,
			TargetRoomCount = roll.RoomCountTarget,
			RoomCountTolerance = roll.RoomCountTolerance,
			HiddenRoomCount = roll.HiddenRooms,
			MinSpecialRooms = roll.MinSpecials,
			MaxSpecialRooms = roll.MaxSpecials,
			MinBossDepth = roll.MinBossDepth,
			RoomsPerStep = rules.RoomsPerStep,
			SpecialOnCriticalPathChance = rules.SpecialOnCriticalPathChance,
			MinHiddenDepth = rules.MinHiddenDepth,
			LoopDistance = roll.LoopDistance,
			MinRoomGap = roll.MinGap,
			MaxRoomGap = roll.MaxGap,
			CellSizeMeters = rules.CellSizeMeters,
		};
	}

	private static DungeonMapConfig BuildMapConfig(in RolledParams roll, DungeonGenerationRules rules)
	{
		return new DungeonMapConfig
		{
			ObstaclesEnabled = roll.ObstacleDensity > 0f,
			ObstacleDensity = roll.ObstacleDensity,
			ObstacleWallClearance = roll.ObstacleClearance,
			Margin = rules.Margin,
			StartRoomObstacleScale = rules.StartRoomObstacleScale,
			BossRoomObstacleScale = rules.BossRoomObstacleScale,
			FuseMaxExtraSteps = rules.FuseMaxExtraSteps,
			ReportedRouteCount = rules.ReportedRouteCount,
		};
	}

	private static DungeonPropConfig BuildPropConfig(in RolledParams roll, DungeonGenerationRules rules)
	{
		return new DungeonPropConfig
		{
			BuildingsEnabled = roll.BuildingsPerRoom > 0,
			BuildingsPerRoom = roll.BuildingsPerRoom,
			BuildingMaxSide = roll.BuildingMaxSide,
			BuildingMinRoomSide = rules.BuildingMinRoomSide,
			RewardsEnabled = roll.RewardsPerRoom > 0,
			RewardsPerCombatRoom = roll.RewardsPerRoom,
			RewardsPerHiddenRoom = roll.RewardsPerRoom * rules.HiddenRewardMultiplier,
			BreakablesEnabled = roll.BreakablesPerRoom > 0,
			BreakablesPerRoom = roll.BreakablesPerRoom,
			SolidsEnabled = roll.SolidsPerRoom > 0,
			SolidsPerRoom = roll.SolidsPerRoom,
			TrapsEnabled = roll.TrapsPerRoom > 0,
			TrapsPerRoom = roll.TrapsPerRoom,
			WallClearance = roll.PropClearance,
			DoorClearance = rules.DoorClearance,
			PlaceInStartRoom = rules.PlaceInStartRoom,
		};
	}
}
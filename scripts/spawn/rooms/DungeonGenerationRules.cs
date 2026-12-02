using System;
using System.Text.Json;

namespace Game.Spawn.Rooms;

/// <summary>
/// 地牢生成参数的**唯一真源**（<c>config/dungeon_generation.json</c> 的运行期形状）。
/// <para>
/// 这个类零 Godot 依赖：宿主只负责把文本读进来，解析与校验都在这里，
/// 因此单测可以直接喂字符串。数值的调整入口是 JSON，不是 C# 常量。
/// </para>
/// </summary>
public sealed class DungeonGenerationRules
{
	/// <summary>左闭右开区间 <c>[Min, Max)</c>，直接对应 <c>NextInt(Min, Max)</c>。</summary>
	public readonly struct IntRange
	{
		/// <summary>构造区间。</summary>
		/// <param name="min">含下界。</param>
		/// <param name="max">排他上界。</param>
		public IntRange(int min, int max)
		{
			Min = min;
			Max = max;
		}

		/// <summary>含下界。</summary>
		public int Min { get; }

		/// <summary>排他上界。</summary>
		public int Max { get; }
	}

	/// <summary>场景边长默认值（格）。</summary>
	public int SceneSizeDefault { get; init; }

	/// <summary>融合率默认百分比（0~100）。</summary>
	public int FusePercentDefault { get; init; }

	public IntRange RoomCountTarget { get; init; }
	public IntRange RoomCountTolerance { get; init; }
	public IntRange HiddenRooms { get; init; }
	public IntRange MaxSpecials { get; init; }
	public IntRange MinBossDepth { get; init; }
	public IntRange LoopDistance { get; init; }
	public IntRange MaxGap { get; init; }
	public IntRange ObstacleDensityPercent { get; init; }
	public IntRange ObstacleClearance { get; init; }
	public IntRange BuildingsPerRoom { get; init; }
	public IntRange BuildingMaxSide { get; init; }
	public IntRange RewardsPerRoom { get; init; }
	public IntRange BreakablesPerRoom { get; init; }
	public IntRange SolidsPerRoom { get; init; }
	public IntRange PropClearance { get; init; }
	public IntRange RoomSideMaxExtra { get; init; }
	public IntRange TrapsPerRoom { get; init; }

	public int MinSpecials { get; init; }
	public int MinGap { get; init; }
	public int RoomsPerStep { get; init; }
	public float SpecialOnCriticalPathChance { get; init; }
	public int MinHiddenDepth { get; init; }
	public float CellSizeMeters { get; init; }
	public int HiddenRewardMultiplier { get; init; }
	public int SpecialRoomExtraSide { get; init; }

	public int Margin { get; init; }
	public float StartRoomObstacleScale { get; init; }
	public float BossRoomObstacleScale { get; init; }
	public int FuseMaxExtraSteps { get; init; }
	public int ReportedRouteCount { get; init; }

	public int BuildingMinRoomSide { get; init; }
	public int DoorClearance { get; init; }
	public bool PlaceInStartRoom { get; init; }

	/// <summary>
	/// 从 JSON 文本解析。缺字段或类型不对一律抛中文异常，消息里带 JSON 路径。
	/// <para>刻意不提供「缺省值兜底」：用 0/空值冒充「未配置」会让配置错误静默生效。</para>
	/// </summary>
	/// <param name="json">JSON 文本。</param>
	/// <exception cref="FormatException">JSON 非法、缺字段或字段类型不对。</exception>
	public static DungeonGenerationRules Parse(string json)
	{
		JsonElement root;
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			root = document.RootElement.Clone();
		}
		catch (JsonException ex)
		{
			throw new FormatException("地牢生成参数非法：JSON 解析失败 —— " + ex.Message, ex);
		}

		JsonElement scene = Prop(root, string.Empty, "scene");
		JsonElement rolls = Prop(root, string.Empty, "rolls");
		JsonElement fixedValues = Prop(root, string.Empty, "fixed");
		JsonElement map = Prop(root, string.Empty, "map");
		JsonElement props = Prop(root, string.Empty, "props");

		return new DungeonGenerationRules
		{
			SceneSizeDefault = Int(scene, "scene", "sizeDefault"),
			FusePercentDefault = Int(scene, "scene", "fusePercentDefault"),

			RoomCountTarget = Range(rolls, "rolls", "RoomCountTarget"),
			RoomCountTolerance = Range(rolls, "rolls", "RoomCountTolerance"),
			HiddenRooms = Range(rolls, "rolls", "HiddenRooms"),
			MaxSpecials = Range(rolls, "rolls", "MaxSpecials"),
			MinBossDepth = Range(rolls, "rolls", "MinBossDepth"),
			LoopDistance = Range(rolls, "rolls", "LoopDistance"),
			MaxGap = Range(rolls, "rolls", "MaxGap"),
			ObstacleDensityPercent = Range(rolls, "rolls", "ObstacleDensityPercent"),
			ObstacleClearance = Range(rolls, "rolls", "ObstacleClearance"),
			BuildingsPerRoom = Range(rolls, "rolls", "BuildingsPerRoom"),
			BuildingMaxSide = Range(rolls, "rolls", "BuildingMaxSide"),
			RewardsPerRoom = Range(rolls, "rolls", "RewardsPerRoom"),
			BreakablesPerRoom = Range(rolls, "rolls", "BreakablesPerRoom"),
			SolidsPerRoom = Range(rolls, "rolls", "SolidsPerRoom"),
			PropClearance = Range(rolls, "rolls", "PropClearance"),
			RoomSideMaxExtra = Range(rolls, "rolls", "RoomSideMaxExtra"),
			TrapsPerRoom = Range(rolls, "rolls", "TrapsPerRoom"),

			MinSpecials = Int(fixedValues, "fixed", "MinSpecials"),
			MinGap = Int(fixedValues, "fixed", "MinGap"),
			RoomsPerStep = Int(fixedValues, "fixed", "RoomsPerStep"),
			SpecialOnCriticalPathChance = Float(fixedValues, "fixed", "SpecialOnCriticalPathChance"),
			MinHiddenDepth = Int(fixedValues, "fixed", "MinHiddenDepth"),
			CellSizeMeters = Float(fixedValues, "fixed", "CellSizeMeters"),
			HiddenRewardMultiplier = Int(fixedValues, "fixed", "HiddenRewardMultiplier"),
			SpecialRoomExtraSide = Int(fixedValues, "fixed", "SpecialRoomExtraSide"),

			Margin = Int(map, "map", "Margin"),
			StartRoomObstacleScale = Float(map, "map", "StartRoomObstacleScale"),
			BossRoomObstacleScale = Float(map, "map", "BossRoomObstacleScale"),
			FuseMaxExtraSteps = Int(map, "map", "FuseMaxExtraSteps"),
			ReportedRouteCount = Int(map, "map", "ReportedRouteCount"),

			BuildingMinRoomSide = Int(props, "props", "BuildingMinRoomSide"),
			DoorClearance = Int(props, "props", "DoorClearance"),
			PlaceInStartRoom = Bool(props, "props", "PlaceInStartRoom"),
		};
	}

	/// <summary>校验参数自洽；不自洽时抛中文异常。</summary>
	/// <exception cref="InvalidOperationException">任一约束不成立。</exception>
	public void Validate()
	{
		RequireRange(RoomCountTarget, nameof(RoomCountTarget));
		RequireRange(RoomCountTolerance, nameof(RoomCountTolerance));
		RequireRange(HiddenRooms, nameof(HiddenRooms));
		RequireRange(MaxSpecials, nameof(MaxSpecials));
		RequireRange(MinBossDepth, nameof(MinBossDepth));
		RequireRange(LoopDistance, nameof(LoopDistance));
		RequireRange(MaxGap, nameof(MaxGap));
		RequireRange(ObstacleDensityPercent, nameof(ObstacleDensityPercent));
		RequireRange(ObstacleClearance, nameof(ObstacleClearance));
		RequireRange(BuildingsPerRoom, nameof(BuildingsPerRoom));
		RequireRange(BuildingMaxSide, nameof(BuildingMaxSide));
		RequireRange(RewardsPerRoom, nameof(RewardsPerRoom));
		RequireRange(BreakablesPerRoom, nameof(BreakablesPerRoom));
		RequireRange(SolidsPerRoom, nameof(SolidsPerRoom));
		RequireRange(PropClearance, nameof(PropClearance));
		RequireRange(RoomSideMaxExtra, nameof(RoomSideMaxExtra));
		RequireRange(TrapsPerRoom, nameof(TrapsPerRoom));

		Require(SceneSizeDefault > 0, nameof(SceneSizeDefault) + " 必须 > 0");
		Require(FusePercentDefault >= 0 && FusePercentDefault <= 100, nameof(FusePercentDefault) + " 必须落在 [0,100]"); // arch-ok: 百分比校验区间上限，非玩法数值
		Require(SpecialOnCriticalPathChance >= 0f && SpecialOnCriticalPathChance <= 1f,
			nameof(SpecialOnCriticalPathChance) + " 必须落在 [0,1]");
		Require(CellSizeMeters > 0f, nameof(CellSizeMeters) + " 必须 > 0");

		RequireNonNegative(MinSpecials, nameof(MinSpecials));
		RequireNonNegative(MinGap, nameof(MinGap));
		RequireNonNegative(RoomsPerStep, nameof(RoomsPerStep));
		RequireNonNegative(MinHiddenDepth, nameof(MinHiddenDepth));
		RequireNonNegative(HiddenRewardMultiplier, nameof(HiddenRewardMultiplier));
		RequireNonNegative(SpecialRoomExtraSide, nameof(SpecialRoomExtraSide));
		RequireNonNegative(Margin, nameof(Margin));
		RequireNonNegative(StartRoomObstacleScale, nameof(StartRoomObstacleScale));
		RequireNonNegative(BossRoomObstacleScale, nameof(BossRoomObstacleScale));
		RequireNonNegative(FuseMaxExtraSteps, nameof(FuseMaxExtraSteps));
		RequireNonNegative(ReportedRouteCount, nameof(ReportedRouteCount));
		RequireNonNegative(BuildingMinRoomSide, nameof(BuildingMinRoomSide));
		RequireNonNegative(DoorClearance, nameof(DoorClearance));
	}

	private static void RequireRange(IntRange range, string name)
	{
		if (range.Min >= 0 && range.Max >= range.Min)
		{
			return;
		}
		throw new InvalidOperationException(
			"地牢生成参数非法：" + name + " 必须满足 Min ≥ 0 且 Max ≥ Min，实际 ["
			+ range.Min + "," + range.Max + ")。");
	}

	private static void RequireNonNegative(int value, string name)
	{
		Require(value >= 0, name + " 必须 ≥ 0");
	}

	private static void RequireNonNegative(float value, string name)
	{
		Require(value >= 0f, name + " 必须 ≥ 0");
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException("地牢生成参数非法：" + message + "。");
		}
	}

	private static JsonElement Prop(JsonElement parent, string path, string name)
	{
		if (parent.ValueKind != JsonValueKind.Object)
		{
			throw new FormatException("地牢生成参数非法：" + (path.Length == 0 ? "根" : path) + " 必须是 JSON 对象。");
		}
		if (!parent.TryGetProperty(name, out JsonElement value))
		{
			throw new FormatException("地牢生成参数非法：缺少字段 " + Combine(path, name) + "。");
		}
		return value;
	}

	private static IntRange Range(JsonElement parent, string path, string name)
	{
		string rangePath = Combine(path, name);
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.Object)
		{
			throw new FormatException("地牢生成参数非法：字段 " + rangePath + " 必须是 { min, max } 对象。");
		}
		return new IntRange(Int(value, rangePath, "min"), Int(value, rangePath, "max"));
	}

	private static int Int(JsonElement parent, string path, string name)
	{
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result))
		{
			throw new FormatException("地牢生成参数非法：字段 " + Combine(path, name) + " 必须是整数。");
		}
		return result;
	}

	private static float Float(JsonElement parent, string path, string name)
	{
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double result))
		{
			throw new FormatException("地牢生成参数非法：字段 " + Combine(path, name) + " 必须是数字。");
		}
		return (float)result;
	}

	private static bool Bool(JsonElement parent, string path, string name)
	{
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
		{
			throw new FormatException("地牢生成参数非法：字段 " + Combine(path, name) + " 必须是布尔值。");
		}
		return value.GetBoolean();
	}

	private static string Combine(string path, string name) => path.Length == 0 ? name : path + "." + name;
}
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Game.Spawn.Rooms;

// ─────────────────────────────────────────────────────────────────────────────
// 3D 铺砖的「数据表」——一个格子长什么样，全部在 config/tile_catalog.json 里。
//
// 用户原话：「有一个表，里面记录什么块对应什么3D模型，可以是一个块对应一组3D模型，
//            随机取模型」「样式是在局外调整，然后重新运行查看」。
//
// 所以本文件只做三件事：① 定义表的结构；② 解析 JSON；③ 提供「格子+房型 → 规则」的查表。
// 它**零 Godot 依赖**，因此单元测试不需要引擎、也不需要素材存在。
//
// 与 config/decor_catalog.json 的关系：形态刻意保持一致（同样是 id/权重/房型掩码/缩放/可用性降级），
// 因为那张表已经跑通了 101 条条目的实战检验。不另造一套方言。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// 铺砖表里的**一个模型条目**：某块地砖可以长成的其中一个样子。
/// <para>
/// 同一个 <see cref="TileRule"/> 下放多个条目，就是用户说的「一个块对应一组 3D 模型，随机取模型」。
/// </para>
/// </summary>
public sealed class TileModelEntry
{
	/// <summary><c>res://</c> 模型/场景路径；<b>空字符串 = 白盒占位盒</b>（当前素材目录为空时的常态）。</summary>
	public string Path { get; init; } = string.Empty;

	/// <summary>同一条规则内的拾取权重（&lt;= 0 视为 1）。</summary>
	public int Weight { get; init; } = 1;

	/// <summary>固定缩放系数（在 <see cref="TileRule.ScaleMin"/>~<see cref="TileRule.ScaleMax"/> 之上再乘）。</summary>
	public float Scale { get; init; } = 1f;

	/// <summary>资源是否真的存在（装载期探测）。false 仍保留在表里但不被挑中，退回白盒。</summary>
	public bool Available { get; init; } = true;

	/// <summary>色块桩颜色（0xRRGGBBAA）。path 为空时视图用这个颜色画立方体。</summary>
	public uint ColorRgba { get; init; }

	/// <summary>色块桩高度，相对格边长的比例（0.06 = 很薄的面板，0.55 = 高墙）。</summary>
	public float HeightRatio { get; init; } = 0.55f; // arch-ok: 白盒占位默认高度，由 tile_catalog.json 覆盖

	/// <summary>true = 方块顶面贴 y=0（地面/走廊压在地下）；false = 方块底面贴 y=0（墙/门立在地上）。</summary>
	public bool Sunken { get; init; }

	/// <summary>返回一个只改 <see cref="Available"/> 的副本（init-only 不能就地改）。</summary>
	/// <param name="available">新的可用性。</param>
	public TileModelEntry WithAvailable(bool available) => new()
	{
		Path = Path,
		Weight = Weight,
		Scale = Scale,
		Available = available,
		ColorRgba = ColorRgba,
		HeightRatio = HeightRatio,
		Sunken = Sunken,
	};
}

/// <summary>
/// 一条**铺砖规则**：什么样的格子、在什么样的房里，用哪一组模型。
/// <para>
/// 查表时按「格子类型精确匹配 → 房型掩码命中 → 权重轮盘」三级过滤，
/// 所以策划只需加一条带 <see cref="RoomCategories"/> 的规则，就能让 Boss 房用完全不同的地砖，**0 行 C# 改动**。
/// </para>
/// </summary>
public sealed class TileRule
{
	/// <summary>适用的格子类型（<see cref="DungeonCellKind"/>）。</summary>
	public DungeonCellKind CellKind { get; init; } = DungeonCellKind.OutOfGrid;

	/// <summary>适用房型；<b>空数组 = 全部房型</b>（含走廊那种不属于任何房间的格子）。</summary>
	public RoomCategory[] RoomCategories { get; init; } = Array.Empty<RoomCategory>();

	/// <summary>同「格子类型」有多条规则同时命中时的规则级权重。</summary>
	public int Weight { get; init; } = 1;

	/// <summary>可选模型组（≥1 个）。</summary>
	public TileModelEntry[] Models { get; init; } = Array.Empty<TileModelEntry>();

	/// <summary>随机缩放下限。</summary>
	public float ScaleMin { get; init; } = 1f;

	/// <summary>随机缩放上限。</summary>
	public float ScaleMax { get; init; } = 1f;

	/// <summary>绕 Y 轴的随机旋转方式。</summary>
	public TileRotationMode Rotation { get; init; } = TileRotationMode.Free;

	/// <summary>该规则是否对给定房型适用。</summary>
	/// <param name="category">格子所属房型（走廊/无主格传 <see cref="RoomCategory.Undecided"/>）。</param>
	public bool Matches(RoomCategory category)
	{
		if (RoomCategories.Length == 0)
		{
			return true;
		}
		for (int i = 0; i < RoomCategories.Length; i++)
		{
			if (RoomCategories[i] == category)
			{
				return true;
			}
		}
		return false;
	}
}

/// <summary>
/// 一条**物件视觉规则**：什么样的地牢物件（分类 + 子类型 + 房型）用哪一组白盒外观。
/// <para>
/// 与 <see cref="TileRule"/> 同形、同由 <c>tile_catalog.json</c> 的 <c>propRules</c> 解析；
/// 它只用决定**颜色/高度/下沉**，物件的逻辑（挡路、可破坏、可拾取）由 ECS 组件决定，不在这里。
/// </para>
/// </summary>
public sealed class PropRule
{
	/// <summary>适用的物件分类。</summary>
	public DungeonPropKind Kind { get; init; } = DungeonPropKind.None;

	/// <summary>适用子类型；<b>-1 = 任意 variant</b>。</summary>
	public int Variant { get; init; } = -1;

	/// <summary>适用房型；<b>空数组 = 全部房型</b>（含走廊 -1 槽位）。</summary>
	public RoomCategory[] RoomCategories { get; init; } = Array.Empty<RoomCategory>();

	/// <summary>多条规则同时命中时的规则级权重。</summary>
	public int Weight { get; init; } = 1;

	/// <summary>可选模型组（≥1）。复用 <see cref="TileModelEntry"/>（color/height/sunken/weight/scale/path）。</summary>
	public TileModelEntry[] Models { get; init; } = Array.Empty<TileModelEntry>();

	/// <summary>该规则是否对给定分类/子类型/房型适用。</summary>
	/// <param name="kind">物件分类。</param>
	/// <param name="variant">物件子类型。</param>
	/// <param name="category">所属房型（走廊/无主格传 <see cref="RoomCategory.Undecided"/>）。</param>
	public bool Matches(DungeonPropKind kind, int variant, RoomCategory category)
	{
		if (Kind != kind)
		{
			return false;
		}
		if (Variant >= 0 && Variant != variant)
		{
			return false;
		}
		if (RoomCategories.Length == 0)
		{
			return true;
		}
		for (int i = 0; i < RoomCategories.Length; i++)
		{
			if (RoomCategories[i] == category)
			{
				return true;
			}
		}
		return false;
	}
}

/// <summary>铺砖的随机朝向方式。</summary>
public enum TileRotationMode : byte
{
	/// <summary>不旋转（地砖通常用这个，避免接缝错位）。</summary>
	None = 0,

	/// <summary>0/90/180/270 四选一。</summary>
	Step90 = 1,

	/// <summary>任意角度（墙体碎块用，破除重复感）。</summary>
	Free = 2, // arch-ok: 枚举序号（协议值），由 JSON 的 rotationY 字符串解析而来，非玩法数值
}

/// <summary>
/// **铺砖表**：整份 <c>tile_catalog.json</c> 的运行期形态。
/// <para>
/// 同时携带两个**尺度基数**（用户定稿：归一化的是人物，不是场景）：
/// <see cref="MetersPerCell"/> 与 <see cref="HumanHeightMeters"/>。
/// 两者的比值 <see cref="CellPerHumanHeight"/> 是判断视觉是否和谐的**唯一无量纲指标**——
/// 它不受单位制影响，改任一基数时只看这个比值是否仍在目标区间即可。
/// </para>
/// </summary>
public sealed class TileCatalog
{
	/// <summary>当前表结构版本。</summary>
	public const int SchemaVersionCurrent = 1;

	/// <summary>一格多少米（世界尺度基准）。</summary>
	public float MetersPerCell { get; init; } = 4f; // arch-ok: 数据缺失时的兜底基数，由 tile_catalog.json 覆盖

	/// <summary>同一格子类型通常命中的规则条数（只是列表初始容量，不影响正确性）。</summary>
	private const int TypicalRuleHitsPerKind = 2; // arch-ok: 集合初始容量提示，非玩法数值

	/// <summary>"标准人"多高（米）——所有人物模型按此归一化，场景不参与。</summary>
	public float HumanHeightMeters { get; init; } = 1.8f; // arch-ok: 数据缺失时的兜底基数，由 tile_catalog.json 覆盖

	/// <summary>一格相当于几个人的身高。俯视角射击的合理区间约 2.0~3.5。</summary>
	public float CellPerHumanHeight => HumanHeightMeters > 0f ? MetersPerCell / HumanHeightMeters : 0f;

	/// <summary>全部规则。</summary>
	public IReadOnlyList<TileRule> Rules { get; init; } = Array.Empty<TileRule>();

	/// <summary>
	/// 全部物件视觉规则（可选；缺省为空 = 物件走 <see cref="PropStyleDefaults"/> 兜底）。
	/// </summary>
	public IReadOnlyList<PropRule> PropRules { get; init; } = Array.Empty<PropRule>();

	/// <summary>装载期告警（未知枚举名、负权重等）；空 = 表干净。</summary>
	public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

	/// <summary>
	/// 查表：给定格子类型与房型，返回所有适用的规则。
	/// </summary>
	/// <param name="kind">格子类型。</param>
	/// <param name="category">格子所属房型。</param>
	/// <returns>适用规则列表（可能为空 = 该格不铺）。</returns>
	public List<TileRule> Find(DungeonCellKind kind, RoomCategory category)
		=> FindIndices(kind, category).ConvertAll(i => Rules[i]);

	/// <summary>
	/// 查表：返回所有适用规则在 <see cref="Rules"/> 里的**真实下标**。
	/// <para>
	/// 为什么必须给下标而不能只给规则对象：落点要记「用的是哪条规则」供渲染层回查模型，
	/// 而 <see cref="Find"/> 返回的是命中的**子集**，子集下标 ≠ 表内下标。
	/// 混用会让渲染层取到别条规则的模型（表现为「墙长成地的样子」），且不会报任何错。
	/// </para>
	/// </summary>
	/// <param name="kind">格子类型。</param>
	/// <param name="category">格子所属房型。</param>
	/// <returns>表内下标列表（可能为空 = 该格不铺）。</returns>
	public List<int> FindIndices(DungeonCellKind kind, RoomCategory category)
	{
		var hits = new List<int>(TypicalRuleHitsPerKind);
		for (int i = 0; i < Rules.Count; i++)
		{
			TileRule rule = Rules[i];
			if (rule.CellKind == kind && rule.Matches(category))
			{
				hits.Add(i);
			}
		}
		return hits;
	}
}

/// <summary>
/// 地块样式（颜色 / 高度 / 下沉）在「表里没填」时的**唯一兜底口径**。
/// <para>
/// 视图层画白盒立方体时，若 <see cref="TileModelEntry.Path"/> 为空就用这里的颜色与尺寸。
/// 具体取值与改造前 <c>TileBatchView.ColorFor</c> 的硬编码逐项一致，只是搬到这里成为单一真源；
/// 策划在 <c>tile_catalog.json</c> 里写 <c>color</c>/<c>height</c>/<c>sunken</c> 即可覆盖。
/// </para>
/// </summary>
public static class TileStyleDefaults
{
	/// <summary>该格子类型的白盒颜色（0xRRGGBBAA）。</summary>
	/// <param name="kind">格子类型。</param>
	/// <returns>颜色；未知类型退回通用灰。</returns>
	public static uint RgbaFor(DungeonCellKind kind)
	{
		switch (kind)
		{
			case DungeonCellKind.Wall:
				return 0x595966FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			case DungeonCellKind.Obstacle:
				return 0x8C6640FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			case DungeonCellKind.Door:
				return 0xF2BF33FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			case DungeonCellKind.Corridor:
				return 0x737F73FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			case DungeonCellKind.SecretPassage:
				return 0x994D99FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			case DungeonCellKind.Floor:
				return 0x8C8C99FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
			default:
				return 0x8C8C99FFu; // arch-ok: 白盒占位配色（地块样式兜底），非玩法数值
		}
	}

	/// <summary>该格子类型的白盒高度（相对格边长的比例）。</summary>
	/// <param name="kind">格子类型。</param>
	/// <returns>高度比例；未知类型退回最薄的地面板。</returns>
	public static float HeightRatioFor(DungeonCellKind kind)
	{
		switch (kind)
		{
			case DungeonCellKind.Wall:
				return 0.55f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			case DungeonCellKind.Obstacle:
				return 0.55f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			case DungeonCellKind.Door:
				return 0.12f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			case DungeonCellKind.Corridor:
				return 0.06f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			case DungeonCellKind.SecretPassage:
				return 0.12f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			case DungeonCellKind.Floor:
				return 0.06f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
			default:
				return 0.06f; // arch-ok: 白盒占位尺寸（地块样式兜底），非玩法数值
		}
	}

	/// <summary>该格子类型的白盒是否下沉（顶面贴地 vs 底面贴地）。</summary>
	/// <param name="kind">格子类型。</param>
	/// <returns>true = 压在地下；未知类型按地面处理。</returns>
	public static bool SunkenFor(DungeonCellKind kind)
	{
		switch (kind)
		{
			case DungeonCellKind.Corridor:
			case DungeonCellKind.Floor:
				return true;
			default:
				return false;
		}
	}
}

/// <summary>
/// 物件样式（颜色 / 高度 / 下沉）在「表里没填」时的**唯一兜底口径**。
/// <para>
/// 与 <see cref="TileStyleDefaults"/> 同形：视图层画物件白盒时，若 <see cref="TileModelEntry.Path"/> 为空
/// 就用这里的颜色与尺寸；策划在 <c>tile_catalog.json</c> 的 <c>propRules</c> 里写
/// <c>color</c>/<c>height</c>/<c>sunken</c> 即可覆盖。默认值与 2D 地图配色一致。
/// </para>
/// </summary>
public static class PropStyleDefaults
{
	/// <summary>该物件分类的白盒颜色（0xRRGGBBAA）。</summary>
	/// <param name="kind">物件分类。</param>
	/// <returns>颜色；未知 / 未指定分类退回通用灰。</returns>
	public static uint RgbaFor(DungeonPropKind kind)
	{
		switch (kind)
		{
			case DungeonPropKind.Building:
				return 0x9E6B42FFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
			case DungeonPropKind.Reward:
				return 0xFFD129FFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
			case DungeonPropKind.Breakable:
				return 0x85BD6BFFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
			case DungeonPropKind.Solid:
				return 0x5C6170FFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
			case DungeonPropKind.Trap:
				return 0xF25238FFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
			default:
				return 0x808080FFu; // arch-ok: 白盒占位配色（物件样式兜底），非玩法数值
		}
	}

	/// <summary>该物件分类的白盒高度（相对格边长的比例）。</summary>
	/// <param name="kind">物件分类。</param>
	/// <returns>高度比例；未知 / 未指定分类退回中等高度。</returns>
	public static float HeightRatioFor(DungeonPropKind kind)
	{
		switch (kind)
		{
			case DungeonPropKind.Building:
				return 0.9f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
			case DungeonPropKind.Reward:
				return 0.3f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
			case DungeonPropKind.Breakable:
				return 0.5f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
			case DungeonPropKind.Solid:
				return 0.55f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
			case DungeonPropKind.Trap:
				return 0.04f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
			default:
				return 0.4f; // arch-ok: 白盒占位尺寸（物件样式兜底），非玩法数值
		}
	}

	/// <summary>该物件分类的白盒是否下沉（顶面贴地 vs 底面贴地）。</summary>
	/// <param name="kind">物件分类。</param>
	/// <returns>true = 压在地下；未知 / 未指定分类按立在地上处理。</returns>
	public static bool SunkenFor(DungeonPropKind kind)
	{
		switch (kind)
		{
			case DungeonPropKind.Trap:
				return true;
			default:
				return false;
		}
	}
}

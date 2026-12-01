using System;
using Godot;
using Game.Host.Ui;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 2D 地图视图的一整套「非房型」固定色（墙/门/秘密通道/走廊）。
/// <para>
/// 单独抽成一个值类型，是为了让 2D 视图（<see cref="Color"/> 导出）与 3D 摊砖（<see cref="uint"/> RGBA）
/// <b>共用同一份默认值</b>：以前两处各写一遍常量，改一处另一处就不跟，属于规则5 的「平行契约」。
/// </para>
/// </summary>
public readonly struct TilePaletteColors
{
    /// <summary>墙体颜色。</summary>
    public Color Wall { get; init; }

    /// <summary>门格颜色。</summary>
    public Color Door { get; init; }

    /// <summary>秘密通道颜色。</summary>
    public Color Secret { get; init; }

    /// <summary>走廊/非房间地面颜色。</summary>
    public Color Corridor { get; init; }

    /// <summary>
    /// 内置默认配色：数值与 2D 视图原本写死的导出色逐项一致（改这里两处一起变）。
    /// </summary>
    public static TilePaletteColors Default => new()
    {
        Wall = new Color(0.40f, 0.43f, 0.53f),      // arch-ok: 与 DungeonMap2DView 默认墙色一致（表现参数）
        Door = new Color(0.96f, 0.85f, 0.35f),      // arch-ok: 同上（门）
        Secret = new Color(0.80f, 0.45f, 0.95f),    // arch-ok: 同上（秘密通道）
        Corridor = new Color(0.62f, 0.63f, 0.66f),  // arch-ok: 同上（走廊/非房间地面）
    };
}

/// <summary>
/// 格子取色的<b>唯一口径</b>：2D 地图视图与 3D 铺砖都走这里，保证两边「同一张图同一种颜色」。
/// <para>
/// 规则与 2D 视图原本的实现逐字一致：地面色来自 <see cref="DungeonRoomStyleSet"/> 的 <c>FloorColor</c>，
/// 按格奇偶做棋盘格明暗；障碍 = 地面色压暗；墙/门/秘密通道/走廊用 <see cref="TilePaletteColors"/> 的固定色。
/// </para>
/// </summary>
public static class TilePalette
{
    /// <summary>障碍 = 地面色压暗系数（纯视觉）。</summary>
    public const float ObstacleDarken = 0.65f; // arch-ok: 障碍=地面色压暗系数，与 2D 一致（纯视觉）

    /// <summary>棋盘格暗格亮度（纯视觉）。</summary>
    public const float CheckerDarken = 0.92f; // arch-ok: 棋盘格暗格亮度，与 2D 一致（纯视觉）

    /// <summary>
    /// 2D 端取色（直接吃整张 <see cref="DungeonMap"/>，可由格坐标反查所属房型）。
    /// </summary>
    /// <param name="map">地图快照。</param>
    /// <param name="colors">固定色表（视图可被场景覆盖，所以必须由调用方传入）。</param>
    /// <param name="styles">房型配色表。</param>
    /// <param name="kind">格类型。</param>
    /// <param name="x">格列。</param>
    /// <param name="z">格行。</param>
    /// <returns>该格的表现色。</returns>
    public static Color ColorFor(in DungeonMap map, in TilePaletteColors colors, DungeonRoomStyleSet styles, DungeonCellKind kind, int x, int z)
    {
        switch (kind)
        {
            case DungeonCellKind.Wall:
                return colors.Wall;
            case DungeonCellKind.Door:
                return colors.Door;
            case DungeonCellKind.SecretPassage:
                return colors.Secret;
            case DungeonCellKind.Obstacle:
                return FloorColorAt(in map, in colors, styles, x, z).Darkened(ObstacleDarken);
            case DungeonCellKind.Corridor:
                return colors.Corridor;
            case DungeonCellKind.Floor:
                return FloorColorAt(in map, in colors, styles, x, z);
            default:
                return colors.Wall;
        }
    }

    /// <summary>
    /// 地面色（房型色 + 棋盘格明暗）；不属于任何房间时退回 <see cref="TilePaletteColors.Corridor"/>。
    /// </summary>
    /// <param name="map">地图快照。</param>
    /// <param name="colors">固定色表（走廊色在此使用）。</param>
    /// <param name="styles">房型配色表。</param>
    /// <param name="x">格列。</param>
    /// <param name="z">格行。</param>
    /// <returns>该格地面的表现色。</returns>
    public static Color FloorColorAt(in DungeonMap map, in TilePaletteColors colors, DungeonRoomStyleSet styles, int x, int z)
    {
        int slot = map.RoomAt(x, z);
        if (slot < 0 || slot >= map.Layout.RoomCount)
        {
            return colors.Corridor;
        }
        RoomCategory category = map.Layout.Rooms[slot].Category;
        Color floor = styles.Get(category).FloorColor;
        float checker = ((x + z) & 1) == 0 ? 1f : CheckerDarken;
        return new Color(floor.R * checker, floor.G * checker, floor.B * checker, floor.A);
    }

    /// <summary>
    /// 3D 注入用取色：不走 <see cref="DungeonMap"/>，只吃已解析好的「是否在房间内 + 房型」。
    /// </summary>
    /// <param name="styles">房型配色表。</param>
    /// <param name="colors">固定色表。</param>
    /// <param name="kind">格类型。</param>
    /// <param name="inRoom">该格是否属于某个房间。</param>
    /// <param name="category">所属房型（<paramref name="inRoom"/> 为 false 时忽略）。</param>
    /// <param name="x">格列。</param>
    /// <param name="z">格行。</param>
    /// <returns>打包成 RGBA 的表现色（与 2D 的 <see cref="Color"/> 同一口径）。</returns>
    public static uint RgbaFor(DungeonRoomStyleSet styles, in TilePaletteColors colors, DungeonCellKind kind, bool inRoom, RoomCategory category, int x, int z)
    {
        Color c;
        switch (kind)
        {
            case DungeonCellKind.Wall:
                c = colors.Wall;
                break;
            case DungeonCellKind.Door:
                c = colors.Door;
                break;
            case DungeonCellKind.SecretPassage:
                c = colors.Secret;
                break;
            case DungeonCellKind.Corridor:
                c = colors.Corridor;
                break;
            case DungeonCellKind.Obstacle:
                c = FloorColor(styles, in colors, inRoom, category, x, z).Darkened(ObstacleDarken);
                break;
            case DungeonCellKind.Floor:
                c = FloorColor(styles, in colors, inRoom, category, x, z);
                break;
            default:
                c = colors.Wall;
                break;
        }
        return ToRgba(c);
    }

    /// <summary>地面色（已解析版）：不在房间内退回走廊色，否则房型色 + 棋盘格明暗。</summary>
    private static Color FloorColor(DungeonRoomStyleSet styles, in TilePaletteColors colors, bool inRoom, RoomCategory category, int x, int z)
    {
        if (!inRoom)
        {
            return colors.Corridor;
        }
        Color floor = styles.Get(category).FloorColor;
        float checker = ((x + z) & 1) == 0 ? 1f : CheckerDarken;
        return new Color(floor.R * checker, floor.G * checker, floor.B * checker, floor.A);
    }

    /// <summary><see cref="Color"/> → 8 位 RGBA（R 在最高字节），与 <c>TileStyle.ColorRgba</c> 同序。</summary>
    /// <param name="c">颜色。</param>
    /// <returns>打包后的 RGBA。</returns>
    public static uint ToRgba(Color c) => ((uint)(byte)Mathf.RoundToInt(Mathf.Clamp(c.R, 0f, 1f) * 255f) << 24)
        | ((uint)(byte)Mathf.RoundToInt(Mathf.Clamp(c.G, 0f, 1f) * 255f) << 16)
        | ((uint)(byte)Mathf.RoundToInt(Mathf.Clamp(c.B, 0f, 1f) * 255f) << 8)
        | (uint)(byte)Mathf.RoundToInt(Mathf.Clamp(c.A, 0f, 1f) * 255f);
}

/// <summary>
/// <see cref="ITilePalette"/> 的实现：把房型配色表 + 固定色表接到 <see cref="TilePalette.RgbaFor"/>。
/// <para>3D 摊砖用这个注入配色，从而无需自行拼同一套取色规则。</para>
/// </summary>
public sealed class RoomStyleTilePalette : ITilePalette
{
    private readonly DungeonRoomStyleSet _styles;
    private readonly TilePaletteColors _colors;

    /// <summary>构造。</summary>
    /// <param name="styles">房型配色表（必填）。</param>
    /// <param name="colors">固定色表；null = 用 <see cref="TilePaletteColors.Default"/>。</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> 为 null。</exception>
    public RoomStyleTilePalette(DungeonRoomStyleSet styles, TilePaletteColors? colors = null)
    {
        _styles = styles ?? throw new ArgumentNullException(nameof(styles));
        _colors = colors ?? TilePaletteColors.Default;
    }

    /// <inheritdoc />
    public uint RgbaFor(DungeonCellKind kind, bool inRoom, RoomCategory category, int x, int z)
        => TilePalette.RgbaFor(_styles, in _colors, kind, inRoom, category, x, z);
}
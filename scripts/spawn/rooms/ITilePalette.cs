namespace Game.Spawn.Rooms;

/// <summary>
/// 格子调色板：把「格类型 + 是否在房间里 + 房型」翻译成 3D 方块颜色（0xRRGGBBAA）。
/// 由宿主实现（2D 配色表在宿主层），本层刻意不认识 Godot 的 Color。
/// <para>
/// 为什么是接口而不是写死一张色表：同一张地牢要同时被 2D 网格渲染与 3D 铺砖读取，
/// 3D 的颜色必须严格对齐 2D 的配色（按房型的 <c>FloorColor</c> + 棋盘格明暗）。
/// 那份配色属于宿主表现层（认识 Godot 的 <c>Color</c>），而本层是零 Godot 依赖的
/// spawn 数据层 —— 用接口把颜色「注入」进来，既保证唯一真源，又不让本层反向依赖引擎。
/// </para>
/// </summary>
public interface ITilePalette
{
    /// <summary>
    /// 取该格在 3D 里应显示的颜色。同一格反复调用必须返回同一值（视图每帧可能重读）。
    /// </summary>
    /// <param name="kind">格类型。</param>
    /// <param name="inRoom">该格是否属于某个房间（<c>RoomSlot &gt;= 0</c>）。</param>
    /// <param name="category">房型；不在房间时为 <see cref="RoomCategory.Undecided"/>。</param>
    /// <param name="x">地图列（棋盘格明暗需要）。</param>
    /// <param name="z">地图行。</param>
    /// <returns>0xRRGGBBAA 形式的颜色。</returns>
    uint RgbaFor(DungeonCellKind kind, bool inRoom, RoomCategory category, int x, int z);
}
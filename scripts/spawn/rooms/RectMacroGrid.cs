using System;

namespace Game.Spawn.Rooms;

/// <summary>
/// **矩形房间的宏格布局**：用户 2026-11-13 定的新基调。
/// <para>
/// <b>用户原话</b>：「问题如下：1. 道路交叉 2. 每面墙有多个门。修改如下：1. 道路不交叉 2. 每面墙只有一个门
/// 3. 参考关键词，MST 房间最小生成树，正交嵌入平面图，平面图正交布局问题」。
/// </para>
/// <para>
/// <b>为什么必须按整格对齐</b>：房间不再自由撒点，而是占满「宏格」——一个宏格的画布尺寸是
/// <c>房间本体 + 自己这侧一格墙 + 共享车道格子</c>（见 <see cref="StrideWidthCells"/>）。
/// 相邻两房之间恒定是 <c>墙 / 车道 / 墙</c> 三格，<b>车道是相邻两格共享的</b>，不是每格各留一条 ——
/// 这正是「走廊不交叉」的结构性保证：走廊只活在两房之间那一条共享轴上，
/// 拓扑上不存在第二条能与之相交的走廊。
/// </para>
/// <para>
/// <b>两条硬约束</b>（<see cref="Validate"/> 会检查）：
/// </para>
/// <list type="number">
/// <item>房间本体边长 <b>≥ 2 × 墙厚 + 1</b>。两房之间的三格中左右各一格会被两房各认领成自己的墙，
/// 房间本体必须至少有「中间一格 + 左右各一格」的余量，否则门洞会贴到房间角上，
/// 或者共享车道那一格会同时被双方认作墙而错乱。</item>
/// <item>画布必须装得下 <c>Columns × Rows</c> 个宏格；装不下就少摆几行几列（由规划器决定）。</item>
/// </list>
/// <para>
/// <b>与 SDF 的关系</b>：房间本体仍然用 <see cref="SdfPrimitive"/> 表示（用户「使用 SDF 函数表达式计算」），
/// 但宏格对齐要求房间在格坐上**严格矩形**，否则墙与车道会错位一格、门洞对不上。
/// </para>
/// </summary>
public readonly struct RectMacroGrid
{
    /// <summary>相邻两房之间共享的车道格数（走廊恒定一格宽）。</summary>
    public const int CorridorWidth = 1; // arch-ok: 拓扑常量（走廊宽度），不是玩法数值

    /// <summary>房间外墙厚度（格）。</summary>
    public const int WallThickness = 1; // arch-ok: 拓扑常量（墙厚一格），不是玩法数值

    /// <summary>房间本体边长的下限 = 左墙 + 门洞余量 + 右墙。</summary>
    public const int MinRoomSide = (WallThickness * 2) + 1; // arch-ok: 拓扑常量
    /// <summary>宏格列数（每格 = 一个房间 + 它右半边的墙与共享车道）。</summary>
    public int Columns { get; init; }

    /// <summary>宏格行数。</summary>
    public int Rows { get; init; }

    /// <summary>房间本体 X 方向占的格数。</summary>
    public int RoomCellWidth { get; init; }

    /// <summary>房间本体 Z 方向占的格数。</summary>
    public int RoomCellDepth { get; init; }

    /// <summary>
    /// 宏格在画布上占的宽 = 房间本体 + 自己右侧的墙 + 共享车道。
    /// <para>
    /// 相邻宏格共享同一条车道：第 <c>c</c> 格的右边界墙在第 <c>c+1</c> 格的房间本体左边界上，
    /// 两格之间恰好 <c>墙 / 车道 / 墙</c>。所以每格只加一格墙和一条车道，不是两格墙。
    /// </para>
    /// </summary>
    public int StrideWidthCells => RoomCellWidth + WallThickness + CorridorWidth;

    /// <summary>宏格在画布上占的高（同 <see cref="StrideWidthCells"/> 的论证）。</summary>
    public int StrideDepthCells => RoomCellDepth + WallThickness + CorridorWidth;

    /// <summary>整张画布宽（格）。</summary>
    public int GridWidth => Columns * StrideWidthCells;

    /// <summary>整张画布高（格）。</summary>
    public int GridHeight => Rows * StrideDepthCells;

    /// <summary>宏格 <paramref name="col"/> 的房间本体左上角 X（格）。</summary>
    /// <param name="col">宏格列号。</param>
    public int RoomOriginX(int col) => col * StrideWidthCells;

    /// <summary>宏格 <paramref name="row"/> 的房间本体左上角 Z（格）。</summary>
    /// <param name="row">宏格行号。</param>
    public int RoomOriginZ(int row) => row * StrideDepthCells;

    /// <summary>宏格 <paramref name="cell"/> 的房间本体中心 X（格，落在格中心 <c>+0.5</c> 上，与 <see cref="DungeonSdf"/> 同口径）。</summary>
    /// <param name="cell">宏格序号（<c>row * Columns + col</c>）。</param>
    public float RoomCenterX(int cell) =>
        RoomOriginX(cell % Columns) + ((RoomCellWidth - 1) * 0.5f) + 0.5f;

    /// <summary>宏格 <paramref name="cell"/> 的房间本体中心 Z（格）。</summary>
    /// <param name="cell">宏格序号。</param>
    public float RoomCenterZ(int cell) =>
        RoomOriginZ(cell / Columns) + ((RoomCellDepth - 1) * 0.5f) + 0.5f;

    /// <summary>
    /// 把宏格 <paramref name="cell"/> 的<b>房间本体</b>格序追加到 <paramref name="target"/>（按 Z 再 X）。
    /// <para>
    /// 这是「哪几格属于这间房」的<b>唯一真源</b>：宏格里归属是确定的整数区间，
    /// 不能让浮点 SDF 栅格化的取整结果参与决定（偶数边长 + 半格中心会丢掉一列/一行，
    /// 见 <c>PointRoomDungeonPlanner.BuildPlacement</c> 的注释）。
    /// </para>
    /// </summary>
    /// <param name="cell">宏格序号。</param>
    /// <param name="target">目标列表。</param>
    public void AppendCells(int cell, System.Collections.Generic.List<GridOffset> target)
    {
        int x0 = RoomOriginX(cell % Columns);
        int z0 = RoomOriginZ(cell / Columns);
        for (int z = 0; z < RoomCellDepth; z++)
        {
            for (int x = 0; x < RoomCellWidth; x++)
            {
                target.Add(new GridOffset(x0 + x, z0 + z));
            }
        }
    }

    /// <summary>
    /// 把两个<b>融合</b>宏格之间的桥接格追加到 <paramref name="target"/>（不含两端本体）。
    /// <para>
    /// <b>为什么融合必须补这一段</b>：宏格里相邻两房的房间本体之间恒有「我的墙 / 车道 / 对面的墙」三格。
    /// 两格并成一间房以后，这三格仍然属于这间房 —— 它们就是这间房内部的地板。
    /// 只把两个本体拼起来、把中间三格留给「外墙」，房间在图上就成了<b>两块互不相通的地板</b>：
    /// 实测一个 10×4 的 Boss 房，左半在第 1~4 列、右半在第 7~10 列，中间 5~6 列是墙，
    /// 两端各开一扇门通向不同的邻居 —— Boss 房中心从起点走不到，整块左半被当成孤立口袋填回墙。
    /// </para>
    /// <para>只接受<b>正交相邻</b>的两个宏格（同一行或同一列、相差 1）；其余情况什么都不补。</para>
    /// </summary>
    /// <param name="cellA">宏格 A。</param>
    /// <param name="cellB">宏格 B。</param>
    /// <param name="target">目标列表。</param>
    public void AppendBridgeCells(int cellA, int cellB, System.Collections.Generic.List<GridOffset> target)
    {
        if (cellA < 0 || cellB < 0 || cellA >= Columns * Rows || cellB >= Columns * Rows)
        {
            return;
        }
        int ax = cellA % Columns;
        int az = cellA / Columns;
        int bx = cellB % Columns;
        int bz = cellB / Columns;
        if (az == bz && (ax == bx + 1 || bx == ax + 1))
        {
            // 同一行、左右相邻：补中间那一列车道 + 两侧墙。
            int left = ax < bx ? ax : bx;
            int gapX0 = RoomOriginX(left) + RoomCellWidth;
            int gapW = (RoomCellWidth + WallThickness + CorridorWidth) - RoomCellWidth;
            for (int z = 0; z < RoomCellDepth; z++)
            {
                for (int x = 0; x < gapW; x++)
                {
                    target.Add(new GridOffset(gapX0 + x, RoomOriginZ(az) + z));
                }
            }
            return;
        }
        if (ax == bx && (az == bz + 1 || bz == az + 1))
        {
            // 同一列、上下相邻：补中间那一行车 + 两侧墙。
            int top = az < bz ? az : bz;
            int gapZ0 = RoomOriginZ(top) + RoomCellDepth;
            int gapH = (RoomCellDepth + WallThickness + CorridorWidth) - RoomCellDepth;
            for (int z = 0; z < gapH; z++)
            {
                for (int x = 0; x < RoomCellWidth; x++)
                {
                    target.Add(new GridOffset(RoomOriginX(ax) + x, gapZ0 + z));
                }
            }
        }
    }

    /// <summary>校验参数自洽（宏格坐标不能有歧义）。</summary>
    /// <exception cref="ArgumentOutOfRangeException">列/行/边长不合法。</exception>
    public void Validate()
    {
        if (Columns <= 0 || Rows <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Columns), "宏格布局必须是正整数列/行，实际 " + Columns + "x" + Rows + "。");
        }
        if (RoomCellWidth < MinRoomSide || RoomCellDepth < MinRoomSide)
        {
            throw new ArgumentOutOfRangeException(
                nameof(RoomCellWidth),
                "房间本体边长必须 ≥ " + MinRoomSide + " 格（墙厚 " + WallThickness + " × 2 + 门洞余量 1），实际 "
                + RoomCellWidth + "x" + RoomCellDepth + "。");
        }
    }
}

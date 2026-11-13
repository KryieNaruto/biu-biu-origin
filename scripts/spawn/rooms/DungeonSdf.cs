using System;
using System.Collections.Generic;

namespace Game.Spawn.Rooms;

/// <summary>
/// 房间**形状基元**：一个房间 = 一个或多个基元的并集（union）。
/// <para>
/// <b>为什么用 SDF 而不是矩形</b>：用户裁定「任意形状都可以，使用 SDF 函数表达式计算……
/// 后续可以增加更多形状的房间，融合也更好做。只要相交就融合为一个房间」。
/// 矩形表达不了「圆形房间」、也表达不了「斜角相碰后融成的 L 形」，而 SDF 的并集天然就是
/// 「相交即合并」——融合不需要任何特殊代码，只需要把两个基元的并集放进同一个房间的形状列表。
/// </para>
/// <para>
/// <b>坐标口径</b>：基元参数全部是**绝对格坐标**（与 <see cref="DungeonMap"/> 同坐标系），
/// 不是「房间局部归一化坐标」。原因：融合会把任意两个房间并到一起，归一化坐标在
/// 「圆形房间 + 方形房间融成 L 形」时无法无损表示；绝对坐标拼接即可，零换算。
/// </para>
/// </summary>
public enum SdfKind : byte
{
    /// <summary>轴对齐矩形（半边长 <see cref="SdfPrimitive.HalfX"/> / <see cref="SdfPrimitive.HalfZ"/>）。</summary>
    Box = 0,

    /// <summary>椭圆/圆（半径 <see cref="SdfPrimitive.RadiusX"/> / <see cref="SdfPrimitive.RadiusZ"/>）。</summary>
    Ellipse = 1,
}

/// <summary>
/// 一个形状基元（SDF 参数），坐标单位为**格**。
/// <para>
/// 刻意<b>不带任何行为</b>（规则5：值词汇与计算分离）。求距离的唯一点是
/// <see cref="DungeonSdf.SignedDistance"/>，栅格化的唯一点是 <see cref="DungeonSdf.Rasterize"/>。
/// 想加「菱形 / 胶囊 / 环形」= 加一个 <see cref="SdfKind"/> 成员 + 在那一处 switch 补一支，
/// 房间生成、融合、开门、地图校验<b>零改动</b>（规则7）。
/// </para>
/// </summary>
public readonly struct SdfPrimitive
{
    /// <summary>形状种类。</summary>
    public SdfKind Kind { get; init; }

    /// <summary>中心 X（绝对格坐标）。</summary>
    public float CenterX { get; init; }

    /// <summary>中心 Z（绝对格坐标）。</summary>
    public float CenterZ { get; init; }

    /// <summary>矩形半宽（沿 X，格）；仅 <see cref="SdfKind.Box"/> 使用。</summary>
    public float HalfX { get; init; }

    /// <summary>矩形半高（沿 Z，格）；仅 <see cref="SdfKind.Box"/> 使用。</summary>
    public float HalfZ { get; init; }

    /// <summary>椭圆 X 半径（格）；仅 <see cref="SdfKind.Ellipse"/> 使用。</summary>
    public float RadiusX { get; init; }

    /// <summary>椭圆 Z 半径（格）；仅 <see cref="SdfKind.Ellipse"/> 使用。</summary>
    public float RadiusZ { get; init; }

    /// <summary>边距：正 = 向外膨胀，负 = 向内收缩（SDF 的 <c>d - margin</c>）。</summary>
    public float Margin { get; init; }

    /// <summary>构造一个正方形基元（用户口径「房间大小 6 → 占 6x6」）。</summary>
    /// <param name="centerX">中心 X（格）。</param>
    /// <param name="centerZ">中心 Z（格）。</param>
    /// <param name="side">边长（格）。</param>
    public static SdfPrimitive Square(float centerX, float centerZ, float side)
    {
        float half = side * 0.5f;
        return new SdfPrimitive
        {
            Kind = SdfKind.Box,
            CenterX = centerX,
            CenterZ = centerZ,
            HalfX = half,
            HalfZ = half,
            Margin = 0f,
        };
    }

    /// <summary>
    /// 构造一个**矩形**基元（宽高可不等）。
    /// <para>
    /// 用户 2026-11-13 要求「房间大小随机……我想要的是自由大小」，所以矩形是常态、
    /// 正方形只是退化的特例：<see cref="Square"/> 等价于 <c>Rect(cx, cz, side, side)</c>。
    /// </para>
    /// </summary>
    /// <param name="centerX">中心 X（格）。</param>
    /// <param name="centerZ">中心 Z（格）。</param>
    /// <param name="width">X 方向边长（格）。</param>
    /// <param name="depth">Z 方向边长（格）。</param>
    public static SdfPrimitive Rect(float centerX, float centerZ, float width, float depth)
        => new SdfPrimitive
        {
            Kind = SdfKind.Box,
            CenterX = centerX,
            CenterZ = centerZ,
            HalfX = width * 0.5f,
            HalfZ = depth * 0.5f,
            Margin = 0f,
        };

    /// <summary>构造一个椭圆基元。</summary>
    /// <param name="centerX">中心 X（格）。</param>
    /// <param name="centerZ">中心 Z（格）。</param>
    /// <param name="radiusX">X 半径（格）。</param>
    /// <param name="radiusZ">Z 半径（格）。</param>
    public static SdfPrimitive Ellipse(float centerX, float centerZ, float radiusX, float radiusZ)
        => new SdfPrimitive
        {
            Kind = SdfKind.Ellipse,
            CenterX = centerX,
            CenterZ = centerZ,
            RadiusX = radiusX,
            RadiusZ = radiusZ,
            Margin = 0f,
        };

    /// <inheritdoc />
    public override string ToString()
        => Kind == SdfKind.Box
            ? "Box@" + CenterX.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ","
                + CenterZ.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "
                + (HalfX * 2f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x"
                + (HalfZ * 2f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            : "Ellipse@" + CenterX.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ","
                + CenterZ.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " r="
                + RadiusX.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x"
                + RadiusZ.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// SDF 形状运算与栅格化的**唯一实现处**。全部纯静态、无状态、栅格化写进调用方结构。
/// </summary>
public static class DungeonSdf
{
    /// <summary>
    /// 形状的并集有符号距离：&lt; 0 在形状内，&gt; 0 在外，= 0 在边界。
    /// 并集取各基元的<b>最小值</b>（SDF 并集的标准定义）。
    /// </summary>
    /// <param name="primitives">房间的全部基元。</param>
    /// <param name="x">采样点 X（格）。</param>
    /// <param name="z">采样点 Z（格）。</param>
    public static float SignedDistance(ReadOnlySpan<SdfPrimitive> primitives, float x, float z)
    {
        float best = float.MaxValue;
        for (int i = 0; i < primitives.Length; i++)
        {
            float d = DistanceOf(in primitives[i], x, z);
            if (d < best)
            {
                best = d;
            }
        }
        return best;
    }

    /// <summary>单个基元的有符号距离。</summary>
    public static float DistanceOf(in SdfPrimitive p, float x, float z)
    {
        float dx = x - p.CenterX;
        float dz = z - p.CenterZ;
        float d;
        switch (p.Kind)
        {
            case SdfKind.Box:
            {
                // 矩形 SDF（标准公式）：盒内为负，轴向外为到边距离
                float qx = MathF.Abs(dx) - p.HalfX;
                float qz = MathF.Abs(dz) - p.HalfZ;
                float ox = qx > 0f ? qx : 0f;
                float oz = qz > 0f ? qz : 0f;
                float inner = qx > qz ? qx : qz;
                d = MathF.Sqrt((ox * ox) + (oz * oz)) + (inner < 0f ? inner : 0f);
                break;
            }

            case SdfKind.Ellipse:
            {
                // 椭圆近似距离：d ≈ (|p| − 1) × min(r)。
                // 不是严格欧氏距离，但**符号与零等值线完全正确**——栅格化只关心符号。
                float rx = p.RadiusX > 0f ? p.RadiusX : 0f;
                float rz = p.RadiusZ > 0f ? p.RadiusZ : 0f;
                float nx = rx > 0f ? dx / rx : 0f;
                float nz = rz > 0f ? dz / rz : 0f;
                float len = MathF.Sqrt((nx * nx) + (nz * nz));
                float scale = rx < rz ? rx : rz;
                d = (len - 1f) * scale;
                break;
            }

            default:
                throw new InvalidOperationException(
                    "DungeonSdf 未实现形状 " + p.Kind + " 的距离函数（规则5 §3.4-D：新增枚举成员必须同时补实现）。");
        }
        return d - p.Margin;
    }

    /// <summary>
    /// 把形状栅格化到包围盒里的格子。
    /// <para>
    /// 采样口径：取<b>格中心</b>（<c>x + 0.5</c>，与 <see cref="SdfPrimitive.CenterX"/> 同一坐标系），
    /// <c>SignedDistance &lt;= 0</c> 即属于房间。用格中心而非任意角，保证
    /// 「同一个形状 → 同一个格集合」，与遍历顺序无关。
    /// </para>
    /// </summary>
    /// <param name="primitives">房间形状。</param>
    /// <param name="cellX">包围盒左上角 X（格）。</param>
    /// <param name="cellZ">包围盒左上角 Z（格）。</param>
    /// <param name="width">包围盒宽（格）。</param>
    /// <param name="depth">包围盒深（格）。</param>
    /// <param name="write">对每个「属于房间」的格回调 <c>(x, z)</c>。</param>
    public static void Rasterize(
        ReadOnlySpan<SdfPrimitive> primitives, int cellX, int cellZ, int width, int depth, Action<int, int> write)
    {
        if (primitives.Length == 0 || width <= 0 || depth <= 0)
        {
            return;
        }
        for (int z = 0; z < depth; z++)
        {
            float pz = cellZ + z + 0.5f;
            for (int x = 0; x < width; x++)
            {
                float px = cellX + x + 0.5f;
                if (SignedDistance(primitives, px, pz) <= 0f)
                {
                    write(cellX + x, cellZ + z);
                }
            }
        }
    }

    /// <summary>栅格化成格列表（按 Z 再 X 顺序）。</summary>
    public static List<GridOffset> RasterizeList(
        ReadOnlySpan<SdfPrimitive> primitives, int cellX, int cellZ, int width, int depth)
    {
        List<GridOffset> cells = new List<GridOffset>();
        Rasterize(primitives, cellX, cellZ, width, depth, (x, z) => cells.Add(new GridOffset(x, z)));
        return cells;
    }
}

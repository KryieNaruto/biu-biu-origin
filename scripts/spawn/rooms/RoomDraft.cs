using System;
using System.Collections.Generic;

namespace Game.Spawn.Rooms;

/// <summary>
/// 一个房间在**生成期**的可变草稿：中心、大小、形状基元、已占格。
/// <para>
/// 与 <see cref="RoomPlan"/>（不可变产物）严格分开：本结构只在
/// <see cref="PointRoomDungeonPlanner"/> 内部存活，产出 <see cref="DungeonLayout"/> 之后即丢弃。
/// 用户新流程（2026-11-12 起）的顺序是
/// ① 定中心 → ② 定大小 → ③ 相交即融合 → ④ 分配属性 → ⑤ 分配房内物件 → ⑥ 就近连边，
/// 前两步产生本结构，③ 会把多个本结构合并成一个（形状列表取并）。
/// </para>
/// <para>
/// <b>坐标口径</b>：形状基元的 <c>OffsetX/OffsetZ</c> 是**绝对格坐标**（与 <see cref="DungeonMap"/>
/// 同一坐标系），不是归一化坐标。这样融合时把两个房间的基元列表直接拼接即可，不需要重新归一化
/// ——归一化坐标在「圆形房间 + 方形房间融合成 L 形」这种情形下无法无损表示。
/// 栅格化只需要一个能覆盖全部基元的包围盒（见 <see cref="RecomputeBounds"/>）。
/// </para>
/// </summary>
internal sealed class RoomDraft
{
    /// <summary>本房间的全部形状基元（并集）。融合就是往这里追加。</summary>
    public List<SdfPrimitive> Shapes { get; } = new List<SdfPrimitive>();

    /// <summary>包围盒左上角 X（格）。</summary>
    public int X { get; set; }

    /// <summary>包围盒左上角 Z（格）。</summary>
    public int Z { get; set; }

    /// <summary>包围盒宽（格）。</summary>
    public int Width { get; set; }

    /// <summary>包围盒深（格）。</summary>
    public int Depth { get; set; }

    /// <summary>被并入本房间的原始房间序号（第一个是自己）。用于统计与深度计算。</summary>
    public List<int> Members { get; } = new List<int>();

    /// <summary>本房间实际占用的格（栅格化结果，融合后重算）。</summary>
    public List<GridOffset> Cells { get; } = new List<GridOffset>();

    /// <summary>是否已经被并入别的房间（融合的被动方）。</summary>
    public bool Absorbed { get; set; }

    /// <summary>中心格坐标（浮点，格单位）。</summary>
    public float CenterX { get; set; }

    /// <summary>中心格坐标。</summary>
    public float CenterZ { get; set; }

    /// <summary>包围盒（半开区间）：<c>(x0, z0, x1, z1)</c>，右/下边界开区间。</summary>
    public (int X0, int Z0, int X1, int Z1) Bounds => (X, Z, X + Width, Z + Depth);

    /// <summary>
    /// 追加一个**矩形**房间本体（按 Z 再 X 的格子顺序），并把包围盒/中心一次性算准。
    /// <para>
    /// 走整数格而不是靠 <see cref="Rasterize"/> 的浮点取整：偶数边长 + 半格中心会丢掉一列/一行
    /// （见 <c>RectMacroGrid.AppendCells</c> 的同款注释）。这里是「哪几格属于这间房」的唯一真源。
    /// </para>
    /// </summary>
    /// <param name="x0">左上角 X（格）。</param>
    /// <param name="z0">左上角 Z（格）。</param>
    /// <param name="width">宽（格，≥1）。</param>
    /// <param name="depth">深（格，≥1）。</param>
    /// <param name="member">原始房间序号（写进 <see cref="Members"/>）。</param>
    public void AppendRect(int x0, int z0, int width, int depth, int member = 0)
    {
        if (width < 1 || depth < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width), "矩形房间边长必须 ≥ 1 格，实际 " + width + "x" + depth + "。");
        }
        Shapes.Add(SdfPrimitive.Rect(x0 + ((width - 1) * 0.5f) + 0.5f, z0 + ((depth - 1) * 0.5f) + 0.5f, width, depth));
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                Cells.Add(new GridOffset(x0 + x, z0 + z));
            }
        }
        Members.Add(member);
        RecomputeBoundsFromCells();
    }

    /// <summary>整体平移（格）。同时移动基元、占格与包围盒。</summary>
    /// <param name="dx">X 位移。</param>
    /// <param name="dz">Z 位移。</param>
    public void Translate(int dx, int dz)
    {
        if (dx == 0 && dz == 0)
        {
            return;
        }
        for (int i = 0; i < Shapes.Count; i++)
        {
            SdfPrimitive p = Shapes[i];
            Shapes[i] = new SdfPrimitive
            {
                Kind = p.Kind,
                CenterX = p.CenterX + dx,
                CenterZ = p.CenterZ + dz,
                HalfX = p.HalfX,
                HalfZ = p.HalfZ,
                RadiusX = p.RadiusX,
                RadiusZ = p.RadiusZ,
                Margin = p.Margin,
            };
        }
        for (int i = 0; i < Cells.Count; i++)
        {
            Cells[i] = new GridOffset(Cells[i].X + dx, Cells[i].Z + dz);
        }
        X += dx;
        Z += dz;
        CenterX += dx;
        CenterZ += dz;
    }

    /// <summary>
    /// 把另一间房的**全部内容**并进本房间（融合）：基元、占格、成员。
    /// <para>贴边处两房共有的格子会去重 —— 融合后的房间不能有一格算两次。</para>
    /// </summary>
    /// <param name="other">被并入的房间。</param>
    public void MergeFrom(RoomDraft other)
    {
        if (ReferenceEquals(this, other))
        {
            return;
        }
        Shapes.AddRange(other.Shapes);
        HashSet<long> have = new HashSet<long>(Cells.Count + other.Cells.Count);
        for (int i = 0; i < Cells.Count; i++)
        {
            have.Add(PackKey(Cells[i].X, Cells[i].Z));
        }
        for (int i = 0; i < other.Cells.Count; i++)
        {
            GridOffset c = other.Cells[i];
            if (have.Add(PackKey(c.X, c.Z)))
            {
                Cells.Add(c);
            }
        }
        Members.AddRange(other.Members);
        other.Absorbed = true;
        RecomputeBoundsFromCells();
    }

    /// <summary>
    /// 按**实际占格**重算包围盒与中心（不按基元）。
    /// <para>
    /// 融合出的 L 形房用基元包围盒会偏 ——真源是格子：包围盒只是粗筛用的矩形。
    /// </para>
    /// </summary>
    public void RecomputeBoundsFromCells()
    {
        if (Cells.Count == 0)
        {
            return;
        }
        int x0 = int.MaxValue;
        int z0 = int.MaxValue;
        int x1 = int.MinValue;
        int z1 = int.MinValue;
        for (int i = 0; i < Cells.Count; i++)
        {
            GridOffset c = Cells[i];
            if (c.X < x0) { x0 = c.X; }
            if (c.Z < z0) { z0 = c.Z; }
            if (c.X + 1 > x1) { x1 = c.X + 1; }
            if (c.Z + 1 > z1) { z1 = c.Z + 1; }
        }
        X = x0;
        Z = z0;
        Width = x1 - x0;
        Depth = z1 - z0;
        CenterX = (x0 + x1) * 0.5f;
        CenterZ = (z0 + z1) * 0.5f;
    }

    /// <summary>重新按当前基元与包围盒栅格化占用格。</summary>
    public void Rasterize()
    {
        Cells.Clear();
        SdfPrimitive[] snapshot = Shapes.ToArray();
        DungeonSdf.Rasterize(snapshot, X, Z, Width, Depth, (x, z) => Cells.Add(new GridOffset(x, z)));
    }

    /// <summary>把两格坐标打包成一个 <c>long</c> 键（避免每格都建元组）。</summary>
    public static long PackKey(int x, int z) => ((long)x << 32) ^ (uint)z;

    /// <summary>
    /// 房间**边界上**距离 <paramref name="targetX"/> / <paramref name="targetZ"/> 最近的那一格（绝对格坐标）。
    /// <para>
    /// 用户裁定（2026-11-12）：「以 SDF 边界实际位置为准：在房间边界上取距离目标房间最近的点」。
    /// 「边界上的格」＝ 本房间占据、且四邻里有一格不属于本房间的格 —— 对任意 SDF 形状都成立，
    /// 不需要知道形状是矩形、椭圆还是 L 形。
    /// </para>
    /// <para>
    /// 找到后沿「背离房间内部」的方向做一次消歧：边界有一个格厚（圆弧、斜边上会有若干格并列），
    /// 取**贴着外侧**那一格，门洞就在它的正外侧，走廊不必先把门后的地面走一遍才能出去。
    /// </para>
    /// <param name="targetX">目标房间的中心 X（格）。</param>
    /// <param name="targetZ">目标房间的中心 Z（格）。</param>
    /// <returns>边界格（绝对格坐标）；房间没有格时返回 <c>(-1, -1)</c>。</returns>
    public GridOffset NearestBoundaryCell(float targetX, float targetZ)
    {
        if (Cells.Count == 0)
        {
            return new GridOffset(-1, -1);
        }
        HashSet<long> inside = new HashSet<long>(Cells.Count);
        for (int i = 0; i < Cells.Count; i++)
        {
            inside.Add(PackKey(Cells[i].X, Cells[i].Z));
        }
        long bestKey = 0;
        float bestDist = float.MaxValue;
        GridOffset best = default;
        bool found = false;
        for (int i = 0; i < Cells.Count; i++)
        {
            GridOffset c = Cells[i];
            bool isBoundary = !inside.Contains(PackKey(c.X + 1, c.Z))
                || !inside.Contains(PackKey(c.X - 1, c.Z))
                || !inside.Contains(PackKey(c.X, c.Z + 1))
                || !inside.Contains(PackKey(c.X, c.Z - 1));
            if (!isBoundary)
            {
                continue;
            }
            float dx = (c.X + 0.5f) - targetX;
            float dz = (c.Z + 0.5f) - targetZ;
            float d = (dx * dx) + (dz * dz);
            if (d < bestDist || (d == bestDist && PackKey(c.X, c.Z) < bestKey))
            {
                bestDist = d;
                bestKey = PackKey(c.X, c.Z);
                best = c;
                found = true;
            }
        }
        if (!found)
        {
            return new GridOffset(Cells[0].X, Cells[0].Z);
        }
        return best;
    }

    /// <summary>用当前基元重算包围盒（整数格，向外取整）。</summary>
    public void RecomputeBounds()
    {
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;
        for (int i = 0; i < Shapes.Count; i++)
        {
            SdfPrimitive p = Shapes[i];
            float ex;
            float ez;
            if (p.Kind == SdfKind.Box)
            {
                ex = p.HalfX;
                ez = p.HalfZ;
            }
            else if (p.Kind == SdfKind.Ellipse)
            {
                ex = p.RadiusX;
                ez = p.RadiusZ;
            }
            else
            {
                throw new InvalidOperationException(
                    "RoomDraft 未实现形状 " + p.Kind + " 的包围盒（规则5 §3.4-D）。");
            }
            ex += p.Margin;
            ez += p.Margin;
            float lo = p.CenterX - ex;
            float hi = p.CenterX + ex;
            float loZ = p.CenterZ - ez;
            float hiZ = p.CenterZ + ez;
            if (lo < minX)
            {
                minX = lo;
            }
            if (hi > maxX)
            {
                maxX = hi;
            }
            if (loZ < minZ)
            {
                minZ = loZ;
            }
            if (hiZ > maxZ)
            {
                maxZ = hiZ;
            }
        }
        if (Shapes.Count == 0)
        {
            return;
        }
        CenterX = (minX + maxX) * 0.5f;
        CenterZ = (minZ + maxZ) * 0.5f;
        X = (int)MathF.Floor(minX);
        Z = (int)MathF.Floor(minZ);
        Width = Math.Max(1, (int)MathF.Ceiling(maxX) - X);
        Depth = Math.Max(1, (int)MathF.Ceiling(maxZ) - Z);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Core;
using Game.Core.Randomness;

namespace Game.Spawn.Rooms;

// ─────────────────────────────────────────────────────────────────────────────
// 铺砖「决策层」：把 2D 字符网格翻译成「每个格子摆哪个模型」的纯数据清单。
//
// 为什么单独一层（而不是直接在建节点时顺便决定）：
//   ① 它零 Godot 依赖，单元测试不需要引擎、不需要素材，能直接断言「同种子同结果」「房型过滤生效」；
//   ② 2D 预览面板可以复用同一份决策，于是"表配得对不对"不必开 3D 就能验；
//   ③ 热重载时只需重跑本层 + 重建 MultiMesh，不碰任何玩法状态。
//
// 坐标口径：**画布格坐标**（与 DungeonMap.KindAt 同一套，已含 OriginX/OriginZ 偏移）。
// 绝不在本层把画布坐标和布局坐标混用 —— 两者差一个偏移，混用会整片错位（DungeonProp 踩过）。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>一次铺砖决策的产物：某个格子最终选定了哪个规则的哪个模型、多大、转多少度。</summary>
public readonly struct TilePlacement
{
    /// <summary>画布格 X。</summary>
    public int CellX { get; init; }

    /// <summary>画布格 Z。</summary>
    public int CellZ { get; init; }

    /// <summary>命中的 <see cref="TileRule"/> 在表里的下标（诊断用）。</summary>
    public int RuleIndex { get; init; }

    /// <summary>选中的模型在规则内 <see cref="TileRule.Models"/> 的下标。</summary>
    public int ModelIndex { get; init; }

    /// <summary>最终缩放（规则随机缩放 × 条目固定缩放）。</summary>
    public float Scale { get; init; }

    /// <summary>绕 Y 轴旋转（弧度）。</summary>
    public float RotationY { get; init; }

    /// <summary>格子类型（渲染分层用：地面类与墙类通常不同高度）。</summary>
    public DungeonCellKind Kind { get; init; }

    /// <inheritdoc />
    public override string ToString() =>
        "Tile(" + CellX.ToString(CultureInfo.InvariantCulture)
        + "," + CellZ.ToString(CultureInfo.InvariantCulture) + ") "
        + Kind + " r" + RuleIndex.ToString(CultureInfo.InvariantCulture)
        + " m" + ModelIndex.ToString(CultureInfo.InvariantCulture);
}

/// <summary>整层铺砖结果。</summary>
public sealed class TileLayout
{
    /// <summary>全部落点（顺序稳定，便于测试与回放比对）。</summary>
    public IReadOnlyList<TilePlacement> Placements { get; init; } = Array.Empty<TilePlacement>();

    /// <summary>没有命中任何规则、因而不铺的格子数（正常地图里通常只有 OutOfGrid）。</summary>
    public int SkippedCells { get; init; }

    /// <summary>本次使用的表（渲染层取模型路径与尺度基数）。</summary>
    public TileCatalog Catalog { get; init; } = new();
}

/// <summary>铺砖决策的唯一入口。</summary>
public static class TileLayoutBuilder
{
    /// <summary>铺砖专用随机子流盐值（名字即契约）。</summary>
    public const int RandomSaltTiles = 0x0600; // arch-ok: 子流盐值（名字即契约），非玩法数值

    /// <summary>
    /// 由 2D 网格生成铺砖清单。
    /// </summary>
    /// <param name="map">2D 字符网格（已含物件，但本层不读 Props——物件由既有 DungeonPropPlanner 负责）。</param>
    /// <param name="catalog">铺砖表。</param>
    /// <param name="seed">随机种子；同种子必得同结果。</param>
    /// <returns>铺砖清单。</returns>
    public static TileLayout Build(in DungeonMap map, TileCatalog catalog, int seed)
    {
        if (catalog is null)
        {
            throw new ArgumentNullException(nameof(catalog));
        }
        if (map.Kind is null || map.Width <= 0 || map.Height <= 0)
        {
            return new TileLayout { Catalog = catalog };
        }

        IRandomProvider rng = DeterministicRandom.FromSeed(seed).Fork(RandomSaltTiles);
        var placements = new List<TilePlacement>(map.CellCount);
        int skipped = 0;

        for (int z = 0; z < map.Height; z++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int index = (z * map.Width) + x;
                DungeonCellKind kind = map.Kind[index];

                // 图外格子不铺：它是「没有房间」的地方，铺了会在地图四周糊出一圈伪房间。
                if (kind == DungeonCellKind.OutOfGrid)
                {
                    skipped++;
                    continue;
                }

                RoomCategory category = CategoryOf(in map, index);
                List<int> hits = catalog.FindIndices(kind, category);
                if (hits.Count == 0)
                {
                    skipped++;
                    continue;
                }

                TileRule rule = PickRule(hits, catalog, rng, out int ruleIndex);
                TileModelEntry model = PickModel(rule, rng, out int modelIndex);

                float scale = NextRange(rng, rule.ScaleMin, rule.ScaleMax) * model.Scale;
                float rotation = NextRotation(rng, rule.Rotation);

                placements.Add(new TilePlacement
                {
                    CellX = x,
                    CellZ = z,
                    RuleIndex = ruleIndex,
                    ModelIndex = modelIndex,
                    Scale = scale,
                    RotationY = rotation,
                    Kind = kind,
                });
            }
        }

        return new TileLayout
        {
            Placements = placements,
            SkippedCells = skipped,
            Catalog = catalog,
        };
    }

    /// <summary>
    /// 查格子所属房型：经 <c>RoomSalt</c> 槽位回查布局里的 <c>Rooms[slot].Category</c>。
    /// <para>走廊/无主格（salt &lt; 0）返回 <see cref="RoomCategory.Undecided"/>，由表的「空房型数组 = 通吃」兜住。</para>
    /// </summary>
    private static RoomCategory CategoryOf(in DungeonMap map, int index)
    {
        if (map.RoomSalt is null)
        {
            return RoomCategory.Undecided;
        }
        int slot = map.RoomSalt[index];
        if (slot < 0 || map.Layout.Rooms is null || slot >= map.Layout.Rooms.Length)
        {
            return RoomCategory.Undecided;
        }
        return map.Layout.Rooms[slot].Category;
    }

    // hits 是**表内真实下标**，ruleIndex 直接沿用，避免"子集下标"与"表内下标"混用。
    private static TileRule PickRule(List<int> hits, TileCatalog catalog, IRandomProvider rng, out int ruleIndex)
    {
        if (hits.Count == 1)
        {
            ruleIndex = hits[0];
            return catalog.Rules[ruleIndex];
        }

        int total = 0;
        for (int i = 0; i < hits.Count; i++)
        {
            total += Math.Max(1, catalog.Rules[hits[i]].Weight);
        }

        int roll = rng.NextInt(0, total);
        int acc = 0;
        for (int i = 0; i < hits.Count; i++)
        {
            acc += Math.Max(1, catalog.Rules[hits[i]].Weight);
            if (roll < acc)
            {
                ruleIndex = hits[i];
                return catalog.Rules[ruleIndex];
            }
        }
        ruleIndex = hits[hits.Count - 1];
        return catalog.Rules[ruleIndex];
    }

    private static TileModelEntry PickModel(TileRule rule, IRandomProvider rng, out int modelIndex)
    {
        TileModelEntry[] models = rule.Models;

        // 只考虑可用条目：素材被搬走/未导入时退回白盒，而不是让整层变空。
        int total = 0;
        for (int i = 0; i < models.Length; i++)
        {
            if (models[i].Available)
            {
                total += Math.Max(1, models[i].Weight);
            }
        }

        if (total <= 0)
        {
            modelIndex = 0;
            return models[0];
        }

        int roll = rng.NextInt(0, total);
        int acc = 0;
        for (int i = 0; i < models.Length; i++)
        {
            if (!models[i].Available)
            {
                continue;
            }
            acc += Math.Max(1, models[i].Weight);
            if (roll < acc)
            {
                modelIndex = i;
                return models[i];
            }
        }
        modelIndex = models.Length - 1;
        return models[modelIndex];
    }

    private static float NextRange(IRandomProvider rng, float min, float max)
        => max <= min ? min : min + ((max - min) * rng.NextFloat());

    private static float NextRotation(IRandomProvider rng, TileRotationMode mode) => mode switch
    {
        TileRotationMode.None => 0f,
        TileRotationMode.Step90 => rng.NextInt(0, 4) * MathF.PI * 0.5f,
        _ => rng.NextFloat() * MathF.PI * 2f,
    };
}

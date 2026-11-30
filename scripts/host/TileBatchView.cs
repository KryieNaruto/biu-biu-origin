using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Core.Ecs;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 把 ECS 里的「地图格实体」批量画成方块：读 <c>&lt;MapCell, Transform3&gt;</c>，按
/// <see cref="DungeonCellKind"/> 分桶，每种类型一个 <see cref="MultiMeshInstance3D"/>。
/// <para>
/// <b>为什么按类型分桶</b>：一张图动辄一两千格，逐格建 <c>Node3D</c> 会产生一两千个
/// draw call 与节点遍历开销。MultiMesh 一个实例阵列 = 一次 draw call，而「同一类型的方块
/// 几何与材质完全相同」正是分桶的依据——分桶键只能是 <see cref="DungeonCellKind"/>，
/// 不能是实体号或坐标。
/// </para>
/// <para>
/// <b>为什么材质必须 Unshaded</b>：本视图用「颜色代表格子类型」当判读手段。受光材质会让
/// 同一种类型在明暗面呈现不同颜色，判读就失效；<see cref="BaseMaterial3D.ShadingModeEnum.Unshaded"/>
/// 直接输出 Albedo，颜色与类型一一对应。
/// </para>
/// <para>
/// <b>为什么版本没变就不重建</b>：重建要清空并重新生成全部 MultiMesh，是 O(格数) 的昂贵操作。
/// 地图只在换图时变化（<see cref="MapTileSpawnSystem.Version"/> 每次 <c>Load</c> 加 1），
/// 每帧无条件重建纯属浪费，还会让渲染对象每帧抖动。
/// </para>
/// </summary>
public sealed class TileBatchView : IDisposable
{
    // ── 白盒几何比例（相对格边长）──
    private const float FloorThicknessRatio = 0.06f; // arch-ok: 几何比例常量（地面板厚相对格边长），非玩法数值
    private const float RaisedHeightRatio = 0.12f;   // arch-ok: 几何比例常量（门/密道矮台高相对格边长），非玩法数值
    private const float WallHeightRatio = 0.55f;     // arch-ok: 几何比例常量（墙/障碍高相对格边长），非玩法数值

    private static readonly Color FallbackColor = new(0.55f, 0.55f, 0.60f); // arch-ok: 白盒占位配色（未知类型），非玩法数值

    private readonly World _world;
    private readonly Node3D _root;
    private readonly float _cellMeters;
    private readonly List<MultiMeshInstance3D> _owned = new();
    private readonly Dictionary<DungeonCellKind, int> _lastKindCounts = new();

    /// <summary>最近一次重建对应的地图版本；初值 -1 保证首次 <see cref="Sync"/> 一定重建。</summary>
    public int LastVersion { get; private set; } = -1;

    /// <summary>最近一次重建写入的方块总数（应等于 ECS 实体数）。</summary>
    public int LastCellCount { get; private set; }

    /// <summary>最近一次重建建立的 MultiMesh 数（= 出现过的格子类型数）。</summary>
    public int LastBucketCount { get; private set; }

    /// <summary>创建视图。</summary>
    /// <param name="world">数据源世界。</param>
    /// <param name="root">实例节点的父节点（生命周期由调用方负责）。</param>
    /// <param name="cellMeters">每格边长（米），必须为正数。</param>
    /// <exception cref="ArgumentNullException"><paramref name="world"/> 或 <paramref name="root"/> 为 null。</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
    public TileBatchView(World world, Node3D root, float cellMeters)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }
        if (cellMeters <= 0f || float.IsNaN(cellMeters))
        {
            throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
        }

        _world = world;
        _root = root;
        _cellMeters = cellMeters;
    }

    /// <summary>
    /// 与地图版本同步：版本没变直接 return（见类注释），变了就清空并重建。
    /// </summary>
    /// <param name="mapVersion">当前地图版本（<see cref="MapTileSpawnSystem.Version"/>）。</param>
    public void Sync(int mapVersion)
    {
        if (mapVersion == LastVersion)
        {
            return;
        }
        LastVersion = mapVersion;
        Rebuild();
    }

    /// <summary>形如 <c>cells=123 buckets=6 kinds=Wall:60,Floor:81,...</c>（类型名按枚举名排序）。</summary>
    public string Describe()
    {
        var kinds = new List<DungeonCellKind>(_lastKindCounts.Keys);
        kinds.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));

        var parts = new List<string>(kinds.Count);
        for (int i = 0; i < kinds.Count; i++)
        {
            parts.Add(kinds[i].ToString() + ":" + _lastKindCounts[kinds[i]].ToString(CultureInfo.InvariantCulture));
        }

        return "cells=" + LastCellCount.ToString(CultureInfo.InvariantCulture)
            + " buckets=" + LastBucketCount.ToString(CultureInfo.InvariantCulture)
            + " kinds=" + string.Join(",", parts);
    }

    /// <summary>清空已建节点与统计，并把版本重置为 -1（下次 <see cref="Sync"/> 会重建）。</summary>
    public void Clear()
    {
        RemoveNodes();
        ResetStats();
        LastVersion = -1;
    }

    /// <inheritdoc />
    public void Dispose() => Clear();

    private void Rebuild()
    {
        RemoveNodes();
        ResetStats();

        var byKind = new Dictionary<DungeonCellKind, List<Transform3D>>();
        _world.Query<MapCell, Transform3>().ForEach(
            (Span<MapCell> cells, Span<Transform3> transforms) =>
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    DungeonCellKind kind = cells[i].Kind;
                    if (!byKind.TryGetValue(kind, out List<Transform3D>? list))
                    {
                        list = new List<Transform3D>();
                        byKind[kind] = list;
                    }

                    // 位置取 ECS 的 Transform3（格中心，Y=0），再按类型叠一个竖直偏移。
                    // 旋转恒为单位、缩放恒为 1：方块是「格子」的白盒表现，不承载朝向。
                    float y = transforms[i].Position.Y + HeightOffset(kind);
                    list.Add(new Transform3D(
                        Basis.Identity,
                        new Vector3(transforms[i].Position.X, y, transforms[i].Position.Z)));
                }
            });

        foreach (KeyValuePair<DungeonCellKind, List<Transform3D>> pair in byKind)
        {
            if (pair.Value.Count == 0)
            {
                continue;
            }

            MultiMeshInstance3D instance = CreateBucket(pair.Key, pair.Value);
            _root.AddChild(instance);
            _owned.Add(instance);

            LastCellCount += pair.Value.Count;
            LastBucketCount++;
            _lastKindCounts[pair.Key] = pair.Value.Count;
        }
    }

    private MultiMeshInstance3D CreateBucket(DungeonCellKind kind, List<Transform3D> transforms)
    {
        var mesh = new BoxMesh
        {
            Size = new Vector3(_cellMeters, _cellMeters * HeightRatio(kind), _cellMeters),
        };
        mesh.Material = new StandardMaterial3D
        {
            AlbedoColor = ColorFor(kind),
            // 必须 Unshaded：见类注释「颜色代表格子类型」。
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };

        var multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            InstanceCount = transforms.Count,
        };

        for (int i = 0; i < transforms.Count; i++)
        {
            multiMesh.SetInstanceTransform(i, transforms[i]);
        }

        return new MultiMeshInstance3D
        {
            Name = "Tiles_" + kind,
            Multimesh = multiMesh,
        };
    }

    /// <summary>方块竖直偏移：地面类压到 y=0 以下一半（避免与墙脚 z-fighting），其余立在 y=0 之上。</summary>
    private float HeightOffset(DungeonCellKind kind)
    {
        float height = _cellMeters * HeightRatio(kind);
        return IsFloorLike(kind) ? -height * 0.5f : height * 0.5f;
    }

    private static float HeightRatio(DungeonCellKind kind)
    {
        if (IsFloorLike(kind))
        {
            return FloorThicknessRatio;
        }
        return IsRaisedLike(kind) ? RaisedHeightRatio : WallHeightRatio;
    }

    private static bool IsFloorLike(DungeonCellKind kind)
        => kind == DungeonCellKind.Floor || kind == DungeonCellKind.Corridor;

    private static bool IsRaisedLike(DungeonCellKind kind)
        => kind == DungeonCellKind.Door || kind == DungeonCellKind.SecretPassage;

    /// <summary>白盒配色：颜色即类型（照抄旧的 TileSceneRenderer.ColorFor 口径）。</summary>
    private static Color ColorFor(DungeonCellKind kind) => kind switch
    {
        DungeonCellKind.Wall => new Color(0.35f, 0.35f, 0.40f),
        DungeonCellKind.Obstacle => new Color(0.55f, 0.40f, 0.25f),
        DungeonCellKind.Door => new Color(0.95f, 0.75f, 0.20f),
        DungeonCellKind.Corridor => new Color(0.45f, 0.50f, 0.45f),
        DungeonCellKind.SecretPassage => new Color(0.60f, 0.30f, 0.60f),
        DungeonCellKind.Floor => new Color(0.55f, 0.55f, 0.60f),
        _ => FallbackColor,
    };

    private void RemoveNodes()
    {
        for (int i = 0; i < _owned.Count; i++)
        {
            MultiMeshInstance3D node = _owned[i];
            if (!GodotObject.IsInstanceValid(node))
            {
                continue;
            }
            if (node.GetParent() == _root)
            {
                _root.RemoveChild(node);
            }
            node.Free();
        }
        _owned.Clear();
    }

    private void ResetStats()
    {
        LastCellCount = 0;
        LastBucketCount = 0;
        _lastKindCounts.Clear();
    }
}
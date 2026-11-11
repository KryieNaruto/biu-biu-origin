using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Spawn.Rooms;

namespace Game.Host;

// ─────────────────────────────────────────────────────────────────────────────
// 3D 铺砖的「表现层」：把 TileLayout 铺成 MultiMesh 实例阵列。
//
// 用户明确要求两条：
//   ① 「所有的都要批量渲染！」 → 按 (模型路径, 格子类型) 分桶，每桶一个 MultiMeshInstance3D。
//      1000 格若用 3 个模型 = 3 个 draw call，而不是 1000 个 Node3D。
//   ② 「样式是在局外调整，然后重新运行查看。如果你能做热重载更新样式更好」 →
//      监听 tile_catalog.json 的修改时间，变了就在下一帧重建。重建只碰表现层，不碰任何玩法状态。
//
// 单向原则（ECS.md §7.1）：本类只读数据建节点，**不持有世界、不写组件、不参与碰撞判定**。
// 碰撞真源永远是 DungeonMap.Kind[].IsSolid()；3D 模型只是「看起来像」。
// 这条必须守住，否则「看得见的墙」和「走得过的格」会漂移——最难查的一类 bug。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>把铺砖清单渲染成批量实例。</summary>
public sealed class TileSceneRenderer
{
    /// <summary>铺砖表默认路径。</summary>
    public const string DefaultCatalogPath = "res://config/tile_catalog.json";

    /// <summary>地面类格子的模型高度（占格边长的比例）。</summary>
    private const float FloorThicknessRatio = 0.06f; // arch-ok: 几何比例常量（板厚相对格边长）

    /// <summary>墙/障碍类格子的模型高度（占格边长的比例）。</summary>
    private const float WallHeightRatio = 0.55f; // arch-ok: 几何比例常量（墙高相对格边长）

    /// <summary>门/秘密通道矮台的高度（占格边长的比例）：必须明显高于地面板，否则看不见。</summary>
    private const float RaisedHeightRatio = 0.12f; // arch-ok: 几何比例常量（门台高相对格边长）

    private readonly string _catalogPath;
    private readonly bool _hotReload;
    private readonly Dictionary<string, MultiMeshInstance3D> _buckets = new(StringComparer.Ordinal);
    private readonly List<Node3D> _owned = new();

    private Node3D? _root;
    private TileCatalog _catalog = new();
    private ulong _lastWriteTicks;

    /// <summary>构造。</summary>
    /// <param name="catalogPath">铺砖表路径。</param>
    /// <param name="hotReload">是否监听表文件变化并自动重建。</param>
    public TileSceneRenderer(string catalogPath = DefaultCatalogPath, bool hotReload = true)
    {
        _catalogPath = string.IsNullOrEmpty(catalogPath) ? DefaultCatalogPath : catalogPath;
        _hotReload = hotReload;
    }

    /// <summary>当前生效的表（尺度基数从这里取）。</summary>
    public TileCatalog Catalog => _catalog;

    /// <summary>已建立的实例桶数（诊断：应 ≈ 模型种类数，远小于格子数）。</summary>
    public int BucketCount => _buckets.Count;

    /// <summary>上次铺装的落点总数（诊断）。</summary>
    public int LastPlacementCount { get; private set; }

    /// <summary>上次装载的告警（表配错时看这里）。</summary>
    public IReadOnlyList<string> LoadWarnings => _catalog.Warnings;

    /// <summary>
    /// 装载表并铺装。
    /// </summary>
    /// <param name="root">父节点（调用方负责生命周期）。</param>
    /// <param name="map">2D 网格。</param>
    /// <param name="seed">种子（同种子同摆法）。</param>
    public void Build(Node3D root, in DungeonMap map, int seed)
    {
        if (root is null)
        {
            throw new ArgumentNullException(nameof(root));
        }
        _root = root;
        ReloadCatalog();
        Rebuild(in map, seed);
        if (_hotReload)
        {
            _lastWriteTicks = ReadCatalogWriteTicks();
        }
    }

    /// <summary>
    /// 每帧调用（热重载用）。表文件变化 → 下一帧重建。
    /// <para>不调用也不影响正确性，只是没有热重载。</para>
    /// </summary>
    /// <param name="map">2D 网格（重建用）。</param>
    /// <param name="seed">种子（重建用，必须与首次一致才能得到同样摆法）。</param>
    public void PollHotReload(in DungeonMap map, int seed)
    {
        if (!_hotReload || _root is null)
        {
            return;
        }

        ulong ticks = ReadCatalogWriteTicks();
        if (ticks == _lastWriteTicks || ticks == 0)
        {
            return;
        }

        _lastWriteTicks = ticks;
        GD.Print("[Tile] 检测到 tile_catalog 变化，重建铺砖。");
        ReloadCatalog();
        Rebuild(in map, seed);
    }

    /// <summary>清空已建节点（重建前调用）。</summary>
    public void Clear()
    {
        foreach (Node3D node in _owned)
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        _owned.Clear();
        _buckets.Clear();
        LastPlacementCount = 0;
    }

    private void ReloadCatalog()
    {
        _catalog = TileCatalogLoader.Load(_catalogPath);
        for (int i = 0; i < _catalog.Warnings.Count; i++)
        {
            GD.PushWarning("[Tile] " + _catalog.Warnings[i]);
        }
    }

    private void Rebuild(in DungeonMap map, int seed)
    {
        Clear();

        Node3D? root = _root;
        if (root is null)
        {
            return;
        }

        TileLayout layout = TileLayoutBuilder.Build(in map, _catalog, seed);
        LastPlacementCount = layout.Placements.Count;

        float cell = _catalog.MetersPerCell;
        float originX = map.OriginX * cell;
        float originZ = map.OriginZ * cell;

        // ── 先按「桶键」聚合实例变换，再一次性建 MultiMesh ──
        var byBucket = new Dictionary<string, List<Transform3D>>(StringComparer.Ordinal);
        var bucketKinds = new Dictionary<string, DungeonCellKind>(StringComparer.Ordinal);

        for (int i = 0; i < layout.Placements.Count; i++)
        {
            TilePlacement p = layout.Placements[i];
            string key = BucketKey(p, layout.Catalog);
            if (!byBucket.TryGetValue(key, out List<Transform3D>? list))
            {
                list = new List<Transform3D>();
                byBucket[key] = list;
                bucketKinds[key] = p.Kind;
            }

            // 格中心落点：格子 (x,z) 的中心在 (x+0.5, 0, z+0.5)，再乘格边长加画布原点偏移。
            var basis = new Basis(Vector3.Up, p.RotationY).Scaled(Vector3.One * (cell * p.Scale));
            var position = new Vector3(
                originX + ((p.CellX + 0.5f) * cell),
                0f,
                originZ + ((p.CellZ + 0.5f) * cell));
            list.Add(new Transform3D(basis, position));
        }

        foreach (KeyValuePair<string, List<Transform3D>> pair in byBucket)
        {
            DungeonCellKind kind = bucketKinds[pair.Key];
            MultiMeshInstance3D instance = CreateBucket(pair.Key, kind, pair.Value, cell);
            root.AddChild(instance);
            _owned.Add(instance);
            _buckets[pair.Key] = instance;
        }
    }

    private static string BucketKey(in TilePlacement p, TileCatalog catalog)
    {
        TileRule rule = catalog.Rules[p.RuleIndex];
        TileModelEntry model = rule.Models[p.ModelIndex];
        // 同模型 + 同格子类型才可共用一个 MultiMesh（高度/材质不同必须分开）。
        return p.Kind.ToString() + "|" + model.Path;
    }

    private MultiMeshInstance3D CreateBucket(string key, DungeonCellKind kind, List<Transform3D> transforms, float cell)
    {
        var mesh = new BoxMesh
        {
            Size = FloorLike(kind)
                ? new Vector3(cell, cell * FloorThicknessRatio, cell)
                : new Vector3(cell, cell * (RaisedLike(kind) ? RaisedHeightRatio : WallHeightRatio), cell),
        };
        mesh.Material = new StandardMaterial3D { AlbedoColor = ColorFor(kind) };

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

        // 地面类压到 y=0 以下一半，避免与墙脚 z-fighting；其余立在地面之上。
        float height = FloorLike(kind) ? FloorThicknessRatio
            : (RaisedLike(kind) ? RaisedHeightRatio : WallHeightRatio);
        float y = FloorLike(kind) ? -(cell * FloorThicknessRatio) * 0.5f : (cell * height) * 0.5f;

        return new MultiMeshInstance3D
        {
            Name = "Tiles_" + key.Replace('|', '_').Replace('/', '_').Replace(':', '_'),
            Multimesh = multiMesh,
            Position = new Vector3(0f, y, 0f),
        };
    }

    private static bool FloorLike(DungeonCellKind kind)
        => kind == DungeonCellKind.Floor || kind == DungeonCellKind.Corridor;

    /// <summary>门/秘密通道：比地面略高的矮台，否则与地面同高会被完全遮住（看不见）。</summary>
    private static bool RaisedLike(DungeonCellKind kind)
        => kind == DungeonCellKind.Door || kind == DungeonCellKind.SecretPassage;

    /// <summary>白盒配色：按格子类型区分，让「哪里能走、哪里是墙」一眼可见。</summary>
    private static Color ColorFor(DungeonCellKind kind) => kind switch
    {
        DungeonCellKind.Wall => new Color(0.35f, 0.35f, 0.40f),
        DungeonCellKind.Obstacle => new Color(0.55f, 0.40f, 0.25f),
        DungeonCellKind.Door => new Color(0.95f, 0.75f, 0.20f),
        DungeonCellKind.Corridor => new Color(0.45f, 0.50f, 0.45f),
        DungeonCellKind.SecretPassage => new Color(0.60f, 0.30f, 0.60f),
        _ => new Color(0.55f, 0.55f, 0.60f),
    };

    private ulong ReadCatalogWriteTicks()
    {
        string absolute = ProjectSettings.GlobalizePath(_catalogPath);
        if (string.IsNullOrEmpty(absolute) || !System.IO.File.Exists(absolute))
        {
            return 0;
        }
        return (ulong)System.IO.File.GetLastWriteTimeUtc(absolute).Ticks;
    }

    /// <summary>诊断串：桶数 / 落点数 / 尺度基数。</summary>
    public string Describe()
    {
        return "tiles=" + LastPlacementCount.ToString(CultureInfo.InvariantCulture)
            + " buckets=" + _buckets.Count.ToString(CultureInfo.InvariantCulture)
            + " metersPerCell=" + _catalog.MetersPerCell.ToString("0.##", CultureInfo.InvariantCulture)
            + " humanHeight=" + _catalog.HumanHeightMeters.ToString("0.##", CultureInfo.InvariantCulture)
            + " cellPerHuman=" + _catalog.CellPerHumanHeight.ToString("0.0", CultureInfo.InvariantCulture);
    }
}

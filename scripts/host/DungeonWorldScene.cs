using System;
using Godot;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 正式 3D 场景底座：生成地牢 → 摊成 ECS 实体 → <see cref="TileBatchView"/> 批量铺砖。
/// <para>
/// 与旧的 <c>TileDebugScene</c> 的区别：那条链是「生成 → 直接铺 MultiMesh」（不经过 ECS）；
/// 本场景走的是「生成 → <see cref="MapTileSpawnSystem"/> 摊成实体 → 视图只读 ECS 数据显示」。
/// 于是屏幕上的每一块方块背后都有一个 <c>&lt;MapCell, Transform3&gt;</c> 实体，表现与数据不会漂移。
/// </para>
/// <para>
/// 命令行：<c>--seed=N</c>（默认 1）、<c>--shot=绝对路径</c>（存一张 PNG 后退出）。
/// 交互：R 换一张（seed+1）、Esc 退出。
/// </para>
/// </summary>
public sealed partial class DungeonWorldScene : Node3D
{
    /// <summary>相机俯角（度）——俯视角射击的典型取景。</summary>
    private const float CameraPitchDegrees = -58f; // arch-ok: 相机取景参数（表现），非玩法数值

    /// <summary>相机到目标的最小距离（格数）：按格子数算，改格边长后构图自动跟着变。</summary>
    private const float CameraDistanceInCells = 6f; // arch-ok: 相机取景参数（表现），非玩法数值

    /// <summary>相机取景占地图跨度的比例（&lt;1 = 稍微拉近）。</summary>
    private const float CameraSpanFactor = 0.55f; // arch-ok: 相机取景参数（表现），非玩法数值

    /// <summary>场景边长（格）：与 2D 面板滑条默认值对齐，否则 v4 规划器会生不出来。</summary>
    private const int SceneSizeDefault = 96; // arch-ok: 与 2D 面板滑条默认值对齐，非玩法数值

    /// <summary>融合率百分比：与 2D 面板滑条默认值对齐。</summary>
    private const int FusePercentDefault = 50; // arch-ok: 与 2D 面板滑条默认值对齐，非玩法数值

    /// <summary>背景色。</summary>
    private static readonly Color ClearColor = new(0.08f, 0.09f, 0.11f); // arch-ok: 表现参数（背景色），非玩法数值

    /// <summary>HUD 文字颜色。</summary>
    private static readonly Color HudColor = new(0.95f, 0.95f, 0.98f); // arch-ok: 表现参数（HUD 配色），非玩法数值

    /// <summary>HUD 屏幕位置（像素）。</summary>
    private static readonly Vector2 HudOffset = new(16f, 12f); // arch-ok: 表现参数（HUD 布局），非玩法数值

    /// <summary>HUD 字号。</summary>
    private const int HudFontSize = 15; // arch-ok: 表现参数（HUD 字号），非玩法数值

    private World _world = null!;
    private MapTileSpawnSystem _spawn = null!;
    private SystemPipeline _pipeline = null!;
    private TileBatchView _view = null!;
    private Node3D _tilesRoot = null!;
    private Camera3D? _camera;
    private Label? _hud;

    /// <summary>每格边长（米）：优先取预设表，缺失时退回默认值；视图/系统/相机共用同一个数。</summary>
    private float _cellMeters;

    /// <summary>预设表规则条数（自检行用）。</summary>
    private int _catalogRuleCount;

    private DungeonMap _map;
    private DungeonGeneration _generation;
    private string _planDescribe = string.Empty;
    private int _seed;
    private string? _shotPath;
    private int _shotWait;
    private bool _selfCheckPrinted;

    /// <inheritdoc />
    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(ClearColor);

        // 方块是 Unshaded 材质，不需要任何光源；只建一个纯色背景的 Environment。
        var worldEnv = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = ClearColor,
            },
        };
        AddChild(worldEnv);

        // 预设表是格子样式的唯一真源；表缺失或非法时退回默认格边长，场景照常跑起来。
        TileCatalog catalog = TileCatalogLoader.Load("res://config/tile_catalog.json");
        if (catalog.Warnings.Count > 0)
        {
            GD.PushWarning("[Tile3D] 预设告警：" + string.Join(" | ", catalog.Warnings));
        }
        _cellMeters = catalog.Rules.Count > 0 && catalog.MetersPerCell > 0f
            ? catalog.MetersPerCell
            : DungeonOptions.TileSizeMetersDefault;
        _catalogRuleCount = catalog.Rules.Count;

        _world = new World();
        _spawn = new MapTileSpawnSystem(_cellMeters, catalog);
        _pipeline = new SystemPipeline(_world);
        _pipeline.Add(_spawn, 0);
        _pipeline.Build();

        _tilesRoot = new Node3D { Name = "Tiles" };
        AddChild(_tilesRoot);
        _view = new TileBatchView(_world, _tilesRoot, _cellMeters);

        _camera = new Camera3D { Name = "Camera" };
        AddChild(_camera);
        _camera.MakeCurrent();

        _hud = new Label { Name = "Hud" };
        _hud.Position = HudOffset;
        _hud.AddThemeColorOverride("font_color", HudColor);
        _hud.AddThemeFontSizeOverride("font_size", HudFontSize);
        AddChild(_hud);

        _seed = ReadSeedFromArgs();
        _shotPath = ReadArgValue("--shot=");
        Generate();
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.R)
            {
                _seed++;
                Generate();
            }
            else if (key.Keycode == Key.Escape)
            {
                GetTree().Quit();
            }
        }
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        // 截帧（命令行 --shot=<绝对路径>）：等两帧让 MultiMesh 上屏后再存。
        if (_shotPath is not null && ++_shotWait >= 2)
        {
            Image image = GetViewport().GetTexture().GetImage();
            Error err = image.SavePng(_shotPath);
            GD.Print("[Tile3D] shot " + (err == Error.Ok ? "ok" : "failed") + " -> " + _shotPath);
            _shotPath = null;
            GetTree().Quit();
            return;
        }

        _pipeline.ExecuteGroup(UpdateGroup.Update, (float)delta);
        _world.Commands.Flush();
        _view.Sync(_spawn.Version);

        if (!_selfCheckPrinted)
        {
            GD.Print("[Tile3D] cells=" + _spawn.SpawnedCount
                + " buckets=" + _view.LastBucketCount
                + " viewCells=" + _view.LastCellCount
                + " styles=" + _view.LastBucketCount
                + " catalogRules=" + _catalogRuleCount
                + " " + _view.Describe());
            if (_view.LastCellCount != _spawn.SpawnedCount)
            {
                GD.PushWarning("[Tile3D] 视图方块数(" + _view.LastCellCount
                    + ") 与 ECS 实体数(" + _spawn.SpawnedCount + ") 不一致");
            }
            _selfCheckPrinted = true;
        }

        UpdateHud();
    }

    private void Generate()
    {
        // 与 2D 面板共用同一套随机规则（DungeonOptions 的 24×24 / 4~8 格默认值对 v4 规划器已失效）。
        DungeonGenerationPlan plan = DungeonGenerationPreset.For(_seed, SceneSizeDefault, FusePercentDefault);
        DungeonConfig dungeonConfig = plan.Dungeon;

        DungeonLayout layout;
        try
        {
            dungeonConfig.Validate();
            _generation = new DungeonGeneration(_generation.Value + 1);
            IRandomProvider random = new DeterministicRandom(_seed);
            var planner = new FreeSizeRoomDungeonPlanner(random, RoomPlannerParts.DefaultCategories());
            layout = planner.Plan(dungeonConfig, _seed, _generation);
        }
        catch (InvalidOperationException ex)
        {
            GD.PushWarning("[Tile3D] 生成失败（保留上一张图）：" + ex.Message);
            return;
        }

        _map = DungeonMapBuilder.Build(in layout, _seed, plan.Map);
        _spawn.Load(in _map);
        _planDescribe = plan.Describe;

        FitCamera();
        _selfCheckPrinted = false;
        UpdateHud();
    }

    private void FitCamera()
    {
        if (_camera is null)
        {
            return;
        }

        float cell = _cellMeters;

        // 取景框的是**实际铺出来的方块范围**（地图 0..Width × 0..Height），
        // 而不是布局的原始格坐标：两者差一个画布原点偏移，用错会把镜头偏出半张图。
        var center = new Vector3(_map.Width * 0.5f * cell, 0f, _map.Height * 0.5f * cell);
        float span = Math.Max(_map.Width, _map.Height) * cell;
        float distance = Math.Max(span * CameraSpanFactor, cell * CameraDistanceInCells);

        float pitch = Mathf.DegToRad(CameraPitchDegrees);
        var offset = new Vector3(0f, -Mathf.Sin(pitch) * distance, Mathf.Cos(pitch) * distance);
        _camera.Position = center + offset;
        _camera.LookAt(center, Vector3.Up);
    }

    private void UpdateHud()
    {
        if (_hud is null || _view is null || _spawn is null)
        {
            return;
        }
        _hud.Text = "地牢 3D　ECS 铺砖·预设样式　seed=" + _seed
            + "\n" + _planDescribe
            + "\n" + _view.Describe()
            + "\nECS 实体=" + _spawn.SpawnedCount
            + "　[R] 换一张　[Esc] 退出";
    }

    private static string? ReadArgValue(string prefix)
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                return arg.Substring(prefix.Length);
            }
        }
        return null;
    }

    private static int ReadSeedFromArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--seed=";
            if (arg.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(arg.AsSpan(prefix.Length), out int seed))
            {
                return seed;
            }
        }
        return 1;
    }
}
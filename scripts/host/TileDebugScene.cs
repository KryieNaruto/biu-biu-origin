using System;
using Godot;
using Game.Core;
using Game.Core.Randomness;
using Game.Spawn.Rooms;

namespace Game.Host;

// ─────────────────────────────────────────────────────────────────────────────
// 3D 铺砖调试场景：跑一遍「生成地牢 → 2D 栅格化 → 3D 铺砖」，让人肉眼确认效果。
//
// 用途（用户的原话：「方便策划快速替换搭建测试场景样式的模式」）：
//   ① 开这个场景 → 立刻看到 3D 房间；
//   ② 改 config/tile_catalog.json 保存 → 不重启，下一帧自动重建（热重载）；
//   ③ 改完满意 → 素材到位后把表里的 path 填上真模型即可。
//
// 本场景刻意**不挂 ECS 世界**：它只验"2D 网格能否正确变成 3D 表现"，
// 把玩法参与者全部排除在外，出问题时嫌疑只有铺砖本身。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>3D 铺砖调试场景根节点。</summary>
public sealed partial class TileDebugScene : Node3D
{
    /// <summary>相机俯角（度）——俯视角射击的典型取景。</summary>
    private const float CameraPitchDegrees = -58f; // arch-ok: 相机取景参数（表现），非玩法数值

    /// <summary>相机到目标距离（格数）——按格子数算，改格边长后构图自动跟着变。</summary>
    private const float CameraDistanceInCells = 6f; // arch-ok: 相机取景参数（表现），非玩法数值

    // ── 白盒取景的表现参数（颜色/灯光/相机）。它们不是玩法数值，调了只影响"看得清不清" ──

    /// <summary>背景色。</summary>
    private static readonly Color ClearColor = new(0.08f, 0.09f, 0.11f); // arch-ok: 表现参数（背景色），非玩法数值

    /// <summary>环境光颜色。</summary>
    private static readonly Color AmbientColor = new(0.75f, 0.78f, 0.85f); // arch-ok: 表现参数（环境光），非玩法数值

    /// <summary>环境光强度。</summary>
    private const float AmbientEnergy = 1.0f; // arch-ok: 表现参数（环境光强度），非玩法数值

    /// <summary>太阳光强度。</summary>
    private const float SunEnergy = 1.1f; // arch-ok: 表现参数（灯光强度），非玩法数值

    /// <summary>太阳光朝向（度）。</summary>
    private static readonly Vector3 SunAngles = new(-55f, -35f, 0f); // arch-ok: 表现参数（灯光朝向），非玩法数值

    /// <summary>HUD 文字颜色。</summary>
    private static readonly Color HudColor = new(0.95f, 0.95f, 0.98f); // arch-ok: 表现参数（HUD 配色），非玩法数值

    /// <summary>HUD 屏幕位置（像素）。</summary>
    private static readonly Vector2 HudOffset = new(16f, 12f); // arch-ok: 表现参数（HUD 布局），非玩法数值

    /// <summary>HUD 字号。</summary>
    private const int HudFontSize = 15; // arch-ok: 表现参数（HUD 字号），非玩法数值

    /// <summary>日志里最多打印几条表告警（防止刷屏）。</summary>
    private const int MaxWarningsToPrint = 5; // arch-ok: 日志节流上限，非玩法数值

    /// <summary>相机取景占地图跨度的比例（&lt;1 = 稍微拉近，让地砖更清楚）。</summary>
    private const float CameraSpanFactor = 0.55f; // arch-ok: 相机取景参数（表现），非玩法数值

    private TileSceneRenderer? _renderer;
    private Camera3D? _camera;
    private Label? _hud;
    private DungeonMap _map;
    private Node3D? _tileRoot;
    private int _seed;
    private bool _built;
    private string? _shotPath;
    private int _shotWait;

    /// <inheritdoc />
    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(ClearColor);

        var worldEnv = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = AmbientColor,
                AmbientLightEnergy = AmbientEnergy,
            },
        };
        AddChild(worldEnv);

        var sun = new DirectionalLight3D
        {
            LightEnergy = SunEnergy,
            ShadowEnabled = true,
        };
        sun.RotationDegrees = SunAngles;
        AddChild(sun);

        _tileRoot = new Node3D { Name = "Tiles" };
        AddChild(_tileRoot);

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
        if (!_built || _renderer is null)
        {
            return;
        }

        // 截帧（命令行 --shot=<绝对路径>）：等两帧让 MultiMesh 上屏后再存。
        if (_shotPath is not null && ++_shotWait >= 2)
        {
            Image image = GetViewport().GetTexture().GetImage();
            Error err = image.SavePng(_shotPath);
            GD.Print("[Tile] shot " + (err == Error.Ok ? "ok" : "failed") + " -> " + _shotPath);
            _shotPath = null;
            GetTree().Quit();
            return;
        }
        // 热重载：表文件一改就重建，不用重启。
        _renderer.PollHotReload(in _map, _seed);
        UpdateHud();
    }

    private void Generate()
    {
        if (_tileRoot is null)
        {
            return;
        }

        var options = new DungeonOptions();
        DungeonConfig dungeonConfig = options.ToConfig();
        var generation = new DungeonGeneration(1);
        IRandomProvider random = new DeterministicRandom(_seed);
        var planner = new PointRoomDungeonPlanner(random, PointRoomDungeonPlanner.DefaultCategories());
        DungeonLayout layout = planner.Plan(dungeonConfig, _seed, generation);

        _map = DungeonMapBuilder.Build(in layout, _seed);

        _renderer ??= new TileSceneRenderer(hotReload: true);
        _renderer.Build(_tileRoot, in _map, _seed);

        FitCamera(in layout);
        _built = true;
        UpdateHud();
        GD.Print("[Tile] " + _renderer.Describe()
            + " warnings=" + _renderer.LoadWarnings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " map=" + _map.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "x" + _map.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " kinds=" + DescribeKinds(in _map)
            + " buckets=" + DescribeBuckets());
        for (int i = 0; i < _renderer.LoadWarnings.Count && i < MaxWarningsToPrint; i++)
        {
            GD.Print("[Tile][warn] " + _renderer.LoadWarnings[i]);
        }
    }

    private void FitCamera(in DungeonLayout layout)
    {
        if (_camera is null || _renderer is null)
        {
            return;
        }

        float cell = _renderer.Catalog.MetersPerCell;
        (int minX, int minZ, int maxX, int maxZ) = DungeonMapBuilder.RoomBounds(in layout);
        var center = new Vector3(
            (minX + maxX) * 0.5f * cell,
            0f,
            (minZ + maxZ) * 0.5f * cell);

        // 让整层都能进画面：取包围范围较大的一边。
        float span = Math.Max(maxX - minX, maxZ - minZ) * cell;
        float distance = Math.Max(span * CameraSpanFactor, cell * CameraDistanceInCells);

        float pitch = Mathf.DegToRad(CameraPitchDegrees);
        var offset = new Vector3(0f, -Mathf.Sin(pitch) * distance, Mathf.Cos(pitch) * distance);
        _camera.Position = center + offset;
        _camera.LookAt(center, Vector3.Up);
    }

    private void UpdateHud()
    {
        if (_hud is null || _renderer is null)
        {
            return;
        }
        _hud.Text = "3D 铺砖调试　seed=" + _seed
            + "　[R] 换一张　[Esc] 退出\n"
            + _renderer.Describe()
            + "\n改 config/tile_catalog.json 保存即热重载";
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

    /// <summary>各格子类型的数量（自检用：能看出图外格是否被误铺）。</summary>
    private static string DescribeKinds(in DungeonMap map)
    {
        var counts = new System.Collections.Generic.Dictionary<DungeonCellKind, int>();
        for (int i = 0; i < map.Kind.Length; i++)
        {
            counts.TryGetValue(map.Kind[i], out int c);
            counts[map.Kind[i]] = c + 1;
        }
        var parts = new System.Collections.Generic.List<string>();
        foreach (System.Collections.Generic.KeyValuePair<DungeonCellKind, int> pair in counts)
        {
            parts.Add(pair.Key + ":" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join(",", parts);
    }

    /// <summary>已建的多边形批次名（自检：确认每种格子都建了桶、且真的挂在场景里）。</summary>
    private string DescribeBuckets()
    {
        if (_tileRoot is null)
        {
            return "<no root>";
        }
        var names = new System.Collections.Generic.List<string>();
        foreach (Node child in _tileRoot.GetChildren())
        {
            if (child is MultiMeshInstance3D mmi)
            {
                names.Add(child.Name + "x" + (mmi.Multimesh?.InstanceCount ?? 0)
                    .ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        return string.Join(";", names);
    }
}

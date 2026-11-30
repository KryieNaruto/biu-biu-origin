using System;
using Godot;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Data;
using Game.Data.Content;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 正式游戏场景：把「人物 / 战斗」接进「ECS 3D 地牢」。
/// <para>
/// <b>分层</b>：地牢的生成、摊成实体、铺砖三件事全部复用已有件 ——
/// <see cref="DungeonGenerationPreset"/> → <see cref="MapTileSpawnSystem"/> → <see cref="TileBatchView"/>；
/// 人物的一切（出生 / 键鼠意图 / 移动 / 瞄准 / 射击 / 视图池 / 跟随相机 / HUD）整块交给
/// <see cref="CharacterSession"/>。本类<b>只做装配 + 每帧驱动 + 自检</b>，不写任何玩法逻辑，
/// 因此调数值仍然是改 Excel，不是改这里（规则4 / 规则7）。
/// </para>
/// <para>
/// <b>为什么两者能共存</b>：它们跑在<b>同一个 <see cref="World"/>、同一条 <see cref="SystemPipeline"/></b> 上。
/// 地图系统先加进管线、<see cref="CharacterSession"/> 构造时再按变体模块把自己的系统加进去并 Build ——
/// 一个世界一帧只跑一条管线，地图实体与角色实体共享同一套命令提交与帧序。
/// </para>
/// <para>
/// <b>引擎边界</b>：本文件在 <c>scripts/host/</c>，是唯一允许 <c>using Godot</c> 的层（J4）。
/// 地牢与角色的数据/系统全部来自零 Godot 的 <c>scripts/core|spawn|actor|combat|skill</c>。
/// </para>
/// <para>
/// 命令行：<c>--seed=N</c>（默认 1）、<c>--shot=绝对路径</c>（存一张 PNG 后退出）、
/// <c>--variant=&lt;变体 id&gt;</c>（默认 <c>test_hero</c>）。交互：R 换一张（seed+1）、Esc 退出。
/// </para>
/// </summary>
public sealed partial class DungeonGameScene : Node3D
{
    /// <summary>场景边长（格）：与 DungeonWorldScene / 2D 面板默认值对齐，否则 v4 规划器会生不出来。</summary>
    private const int SceneSizeDefault = 96; // arch-ok: 与 2D 面板滑条默认值对齐，非玩法数值

    /// <summary>融合率百分比：与 2D 面板滑条默认值对齐。</summary>
    private const int FusePercentDefault = 50; // arch-ok: 与 2D 面板滑条默认值对齐，非玩法数值

    /// <summary>默认变体 id（<c>data/generated</c> 里的装配行）。</summary>
    private const string DefaultVariantId = "test_hero";

    /// <summary>
    /// --shot 模式：自检打印后等几帧再存图。
    /// <para>
    /// 不能只等 2 帧：视图桥首帧 <c>alpha=0</c>，人物的位置要到第二帧才写对，
    /// 而 <c>GetViewport().GetTexture().GetImage()</c> 读到的是**上一帧**的纹理 ——
    /// 等 2 帧会拍到人物还在原点的空画面（实测）。10 帧足够视图池、相机 Snap 与插值全部收敛。
    /// </para>
    /// </summary>
    private const int ShotWaitFrames = 10; // arch-ok: 截图时序参数（表现），非玩法数值

    /// <summary>换图后把玩家挪到最近可走格时的最大搜索半径（切比雪夫，格）。</summary>
    private const int RelocateSearchRadius = 24; // arch-ok: 容错搜索半径，非玩法数值

    /// <summary>背景色。</summary>
    private static readonly Color ClearColor = new(0.08f, 0.09f, 0.11f); // arch-ok: 表现参数（背景色），非玩法数值

    /// <summary>信息文字颜色。</summary>
    private static readonly Color HudColor = new(0.95f, 0.95f, 0.98f); // arch-ok: 表现参数（HUD 配色），非玩法数值

    /// <summary>信息文字距屏幕边缘的边距（像素）。</summary>
    private const float InfoMargin = 16f; // arch-ok: 表现参数（HUD 布局），非玩法数值

    /// <summary>信息文字字号。</summary>
    private const int HudFontSize = 15; // arch-ok: 表现参数（HUD 字号），非玩法数值

    private World _world = null!;
    private MapTileSpawnSystem _spawn = null!;
    private SystemPipeline _pipeline = null!;
    private Node3D _tilesRoot = null!;
    private Camera3D? _camera;
    private Label? _info;

    private CharacterSession? _session;
    private TileBatchView? _view;

    private DungeonMap _map;
    private DungeonGeneration _generation;
    private string _planDescribe = string.Empty;
    private int _seed;
    private string _variantId = DefaultVariantId;
    private string? _shotPath;
    private int _shotWait;
    private bool _selfCheckPrinted;

    /// <summary>出生格（地图坐标）：自检打印与换图挪人都用它。</summary>
    private int _spawnX;
    private int _spawnZ;

    /// <summary>换图后需要把玩家挪到可走格（延迟到下一帧 Tick 之后，等索引重建）。</summary>
    private bool _relocatePending;

    /// <inheritdoc />
    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(ClearColor);

        // 方块/角色白模都不依赖光源；只建一个纯色背景的 Environment。
        var worldEnv = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = ClearColor,
            },
        };
        AddChild(worldEnv);

        _world = new World();
        _spawn = new MapTileSpawnSystem(DungeonOptions.TileSizeMetersDefault);
        _pipeline = new SystemPipeline(_world);
        _pipeline.Add(_spawn, 0);
        // 刻意**不**在这里 Build：CharacterSession 构造时会按变体模块把角色系统加进来，再统一 Build。

        _tilesRoot = new Node3D { Name = "Tiles" };
        AddChild(_tilesRoot);

        _seed = ReadSeedFromArgs();
        _shotPath = ReadArgValue("--shot=");
        _variantId = ReadArgValue("--variant=") ?? DefaultVariantId;

        // 先生成地牢并取出生格：人物的出生点要落在可走格上，所以必须早于会话构造。
        Generate();

        // 内容：运行期唯一入口 = data/generated/*.json；缺文件会直接抛，不拿空内容集跑假场景。
        CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
        CombatContentTable combat = CombatContentTable.Build();

        // 相机：构图交给 CharacterSession 的俯视跟随 rig，这里只负责存在与 current。
        _camera = new Camera3D { Name = "Camera" };
        AddChild(_camera);
        _camera.MakeCurrent();

        _session = new CharacterSession(
            this,
            _world,
            _pipeline,
            content,
            _variantId,
            TileGridSpace.Center(_spawnX, _spawnZ, DungeonOptions.TileSizeMetersDefault),
            _camera,
            null,
            new GameViewOptions(),
            enableHud: true,
            enableCamera: true,
            combatContent: combat.Set);

        // ★ 必须把出生事件接到移动桥：CharacterSession.DriveMoves() 只对 EnableMoveDriving 过的实体
        //   把屏幕基 WASD 旋成世界方向；不接这一步，按键只进 ActorIntent，MoveIntent 恒为零，人物不动。
        _session.PlayerBorn += OnPlayerBorn;

        _view = new TileBatchView(_world, _tilesRoot, DungeonOptions.TileSizeMetersDefault);

        _info = new Label { Name = "MapInfo" };
        _info.AddThemeColorOverride("font_color", HudColor);
        _info.AddThemeFontSizeOverride("font_size", HudFontSize);
        AddChild(_info);
        // 贴屏幕左下角，避开 CharacterSession 自带的 HUD（HUD 在顶部）。
        _info.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.BottomLeft);
        _info.OffsetLeft += InfoMargin;
        _info.OffsetTop -= InfoMargin;
        _info.OffsetBottom -= InfoMargin;

        UpdateInfo();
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
        if (_session is null || _view is null)
        {
            return;
        }

        // ① 一帧 ECS：CharacterSession 内部跑完整七阶段管线（含命令提交、视图桥、相机、准星、HUD）。
        _session.Tick((float)delta);

        // ② 地图视图**必须在 Tick 之后**同步：地图实体是在 Tick 内的帧末命令提交里才落地的。
        _view.Sync(_spawn.Version);

        // ③ 换图后把玩家挪到可走格（索引在本帧 Tick 里才重建，所以必须等 Tick 之后）。
        if (_relocatePending)
        {
            TryRelocatePlayer();
            _relocatePending = false;
        }

        UpdateInfo();

        // ④ 自检：等角色出生、地图实体与视图都就绪后打印一次。
        if (!_selfCheckPrinted)
        {
            TryPrintSelfCheck();
            if (!_selfCheckPrinted)
            {
                return;
            }
        }

        // ⑤ --shot 模式：自检打印后再等 ShotWaitFrames 帧（让相机 Snap 与视图池上屏），存图后退出。
        if (_shotPath is not null && ++_shotWait >= ShotWaitFrames)
        {
            Image image = GetViewport().GetTexture().GetImage();
            Error err = image.SavePng(_shotPath);
            GD.Print("[DungeonGame] shot " + (err == Error.Ok ? "ok" : "failed") + " -> " + _shotPath);
            _shotPath = null;
            GetTree().Quit();
        }
    }

    /// <summary>角色出生后把它的移动输入接到「屏幕基 → 世界方向」的桥（见 <see cref="CharacterSession.EnableMoveDriving"/>）。</summary>
    private void OnPlayerBorn(Entity entity) => _session?.EnableMoveDriving(entity);

    /// <summary>
    /// 生成一张地牢并装载进地图系统，同时算出生格。
    /// <para>
    /// 用 <see cref="DungeonGenerationPreset"/> 的共享随机规则（<see cref="DungeonOptions"/> 的 24×24 默认值对 v4 规划器已失效），
    /// 与 2D 面板 / DungeonWorldScene 走同一套序列。
    /// </para>
    /// </summary>
    private void Generate()
    {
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
            GD.PushWarning("[DungeonGame] 生成失败（保留上一张图）：" + ex.Message);
            return;
        }

        _map = DungeonMapBuilder.Build(in layout, _seed, plan.Map);
        _spawn.Load(in _map);
        _planDescribe = plan.Describe;

        // 地图中心（格坐标）= 宽/2、高/2：几何推导常量，不是玩法数值。
        int centerX = _map.Width / 2;  // arch-ok: 地图中心 = 宽/2（几何推导），非玩法数值
        int centerZ = _map.Height / 2; // arch-ok: 地图中心 = 高/2（几何推导），非玩法数值

        // 出生格：优先找离地图中心最近的真房间地面。
        if (MapCells.TryFindSpawnCell(in _map, centerX, centerZ, out int sx, out int sz))
        {
            _spawnX = sx;
            _spawnZ = sz;
        }
        else
        {
            _spawnX = centerX;
            _spawnZ = centerZ;
            GD.PushWarning("[DungeonGame] 新图没有可站立格，退回地图中心 ("
                + _spawnX + "," + _spawnZ + ")");
        }

        _selfCheckPrinted = false;

        // 会话已存在 = 这是按 R 换图：玩家可能正好落在新图的墙里。索引要等下一帧 Tick 才重建，
        // 所以这里只置标志，真正的「找最近可走格 + 挪人」放到 Tick 之后（见 TryRelocatePlayer）。
        if (_session is not null && !_session.Player.IsNone)
        {
            _relocatePending = true;
        }

        UpdateInfo();
    }

    /// <summary>换图后若玩家所在格不可走，就把他挪到最近的可走格（用重建好的索引）。</summary>
    private void TryRelocatePlayer()
    {
        if (_session is null || _session.Player.IsNone)
        {
            return;
        }

        float cell = DungeonOptions.TileSizeMetersDefault;
        System.Numerics.Vector3 position = _session.PlayerPosition();
        int cx = (int)MathF.Floor(position.X / cell);
        int cz = (int)MathF.Floor(position.Z / cell);

        if (_spawn.IsWalkable(cx, cz))
        {
            return;
        }

        if (_spawn.TryFindNearestWalkable(cx, cz, RelocateSearchRadius, out int nx, out int nz))
        {
            _session.MovePlayerForProbe(TileGridSpace.Center(nx, nz, cell));
            GD.Print("[DungeonGame] 玩家落在不可走格，已挪到 (" + nx + "," + nz + ")");
        }
    }

    /// <summary>自检：角色出生 + 地图实体 + 视图方块都就绪后打印一次，并让相机贴到玩家身上。</summary>
    private void TryPrintSelfCheck()
    {
        if (_view is null || _session is null)
        {
            return;
        }
        if (_session.Player.IsNone || _spawn.SpawnedCount <= 0 || _view.LastCellCount <= 0)
        {
            return;
        }

        string cellKind = _spawn.TryGetCellKind(_spawnX, _spawnZ, out DungeonCellKind kind)
            ? kind.ToString()
            : "None";

        GD.Print("[DungeonGame] hero=" + !_session.Player.IsNone
            + " variant=" + _variantId
            + " cell=(" + _spawnX + "," + _spawnZ + ")"
            + " cellKind=" + cellKind
            + " cells=" + _spawn.SpawnedCount
            + " viewCells=" + _view.LastCellCount
            + " buckets=" + _view.LastBucketCount
            + " " + _view.Describe());

        if (_view.LastCellCount != _spawn.SpawnedCount)
        {
            GD.PushWarning("[DungeonGame] 视图方块数(" + _view.LastCellCount
                + ") 与 ECS 实体数(" + _spawn.SpawnedCount + ") 不一致");
        }

        // 相机平时走指数收敛；截图/首帧需要一个稳定构图，先硬贴一次。
        _session.SnapCameraToPlayer();
        _selfCheckPrinted = true;
        _shotWait = 0;
    }

    /// <summary>刷新屏幕左下角的地图信息。</summary>
    private void UpdateInfo()
    {
        if (_info is null)
        {
            return;
        }

        _info.Text = "地牢 ECS　seed=" + _seed
            + "\n" + _planDescribe
            + "\nECS 实体=" + _spawn.SpawnedCount
            + "　视图=" + (_view?.LastCellCount ?? 0)
            + "　出生格=(" + _spawnX + "," + _spawnZ + ")"
            + "\n[R] 换一张　[Esc] 退出";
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
using System;
using Godot;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Data;
using Game.Data.Content;
using Game.Host.Debug;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 正式游戏场景：把「人物 / 战斗」接进「ECS 3D 地牢」。
/// <para>
/// <b>分层</b>：地牢的生成、摊成实体、铺砖三件事全部复用已有件 ——
/// <see cref="DungeonGenerationPreset"/> → <see cref="MapTileSpawnSystem"/> → <see cref="TileBatchView"/>；
/// 本类在启动时装载 <c>config/tile_catalog.json</c> 并把表交给摊砖系统，格边长优先取表的
/// <c>metersPerCell</c>（缺失时退回 <see cref="DungeonOptions.TileSizeMetersDefault"/>），
/// 于是碰撞/视图/取格换算共用同一个尺度，改表即改样式与尺度。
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
    /// <summary>场景边长（格）：与 2D 面板默认值对齐，否则 v4 规划器会生不出来。</summary>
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

    /// <summary>背景色：与 2D 地图底色一致——房间外的虚空保持纯黑。</summary>
    private static readonly Color ClearColor = new(0f, 0f, 0f); // arch-ok: 表现参数（背景色），非玩法数值

    /// <summary>信息文字颜色。</summary>
    private static readonly Color HudColor = new(0.95f, 0.95f, 0.98f); // arch-ok: 表现参数（HUD 配色），非玩法数值

    /// <summary>信息文字距屏幕边缘的边距（像素）。</summary>
    private const float InfoMargin = 16f; // arch-ok: 表现参数（HUD 布局），非玩法数值

    /// <summary>信息文字字号。</summary>
    private const int HudFontSize = 15; // arch-ok: 表现参数（HUD 字号），非玩法数值

    private World _world = null!;
    private MapTileSpawnSystem _spawn = null!;
    private TileCollisionSystem _collision = null!;
    private SystemPipeline _pipeline = null!;
    private Node3D _tilesRoot = null!;
    private Camera3D? _camera;
    private Label? _info;
    private DebugOverlayPanel? _debugPanel;

    /// <summary>自由漫游相机开关控制器（相机或会话缺失时为 null）。</summary>
    private DebugFreeCameraController? _freeCameraController;

    /// <summary>启动时的相机设置（0 键重置目标）。</summary>
    private CameraRigSettings _initialCameraSettings;

    /// <summary>当前检出的 git 短提交号（创建面板时解析一次，供面板对照版本）。</summary>
    private string _gitCommit = "unknown";

    private CharacterSession? _session;

    /// <summary>帧末事件队列（与人物会话共用；供表现层订阅）。</summary>
    private AppEvents? _events;
    private TileBatchView? _view;

    /// <summary>每格边长（米）：优先取预设表，缺失时退回默认值；系统/碰撞/视图/取格换算共用。</summary>
    private float _cellMeters;

    /// <summary>预设表规则条数（自检行用）。</summary>
    private int _catalogRuleCount;

    private DungeonMap _map;
    private DungeonGeneration _generation;
    private string _planDescribe = string.Empty;
    private int _seed;
    private string _variantId = DefaultVariantId;
    private string? _shotPath;
    private int _shotWait;
    private bool _selfCheckPrinted;

    /// <summary>--wall-probe 模式是否还待执行（自检打印后、截图前跑一次「朝墙走」的探针）。</summary>
    private bool _wallProbeRequested;

    /// <summary>探针是否已开始（已把玩家挪到起始格并锁死方向）。</summary>
    private bool _wallProbeStarted;

    /// <summary>探针已推进的帧数（到 <see cref="WallProbeFrames"/> 收尾）。</summary>
    private int _wallProbeFrames;

    /// <summary>探针施力的 Q16 移动分量（+65536/-65536）。</summary>
    private int _wallProbeMoveX;
    private int _wallProbeMoveY;

    /// <summary>探针起始格与目标墙格（地图坐标）。</summary>
    private int _wallProbeFromX;
    private int _wallProbeFromZ;
    private int _wallProbeToX;
    private int _wallProbeToZ;

    /// <summary>探针起点格的搜索半径（切比雪夫，格）；仅用于打印。</summary>
    private int _wallProbeSearchRadius;

    /// <summary>探针期间观察到的最大阻挡计数（每帧取最大值）。</summary>
    private int _wallProbeBlockedSeen;

    /// <summary>--fire-probe 模式：自检后按住左键若干帧，验证子弹从施放者身上出膛（T16）。</summary>
    private bool _fireProbeRequested;

    /// <summary>--character-panel-probe 模式：自检后建一次人物选择面板并打印条目/可玩数，验证面板可用。</summary>
    private bool _characterPanelProbeRequested;

    /// <summary>fire-probe 已推进帧数（到 <see cref="FireProbeFrames"/> 收尾）。</summary>
    private int _fireProbeFrames;

    /// <summary>fire-probe 推进帧数：30 帧足够走过一次射击冷却并让子弹离膛。</summary>
    private const int FireProbeFrames = 30; // arch-ok: 探针推进帧数（冒烟时长），非玩法数值

    /// <summary>冒烟判定：子弹 Y 漂移上限（米）。子弹应始终在水平面内推进。</summary>
    private const float FireProbeMaxYDrift = 0.01f; // arch-ok: 冒烟判定阈值，非玩法数值

    /// <summary>冒烟判定：子弹离世界原点的最小距离（米）。小于它说明子弹还在 (0,0,0) 出膛。</summary>
    private const float FireProbeMinOriginDistance = 10f; // arch-ok: 冒烟判定阈值，非玩法数值

    /// <summary>探针推进帧数：180 帧 = 3 秒，足够从格中心压到墙（移速约 5 m/s，可走 15m）。</summary>
    private const int WallProbeFrames = 180; // arch-ok: 探针推进帧数（冒烟时长），非玩法数值

    /// <summary>出生格（地图坐标）：自检打印与换图挪人都用它。</summary>
    private int _spawnX;
    private int _spawnZ;

    /// <summary>换图后需要把玩家挪到可走格（延迟到下一帧 Tick 之后，等索引重建）。</summary>
    private bool _relocatePending;

    /// <inheritdoc />
    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(ClearColor);

        // 方块/角色白模共用同一套最基础光照（见 TileSceneLighting）。
        TileSceneLighting.Attach(this, ClearColor);

        // 地块样式预设：地块预设来自 config/tile_catalog.json（颜色另由 2D 同源调色板注入）。
        // 装载必须在任何「格边长 → 世界坐标」换算之前完成：_cellMeters 优先取表里的 metersPerCell，
        // 表缺失/为空时退回默认值，保证场景照常跑起来（白盒兜底）。
        TileCatalog catalog = TileCatalogLoader.Load("res://config/tile_catalog.json");
        if (catalog.Warnings.Count > 0)
        {
            GD.PushWarning("[DungeonGame] 预设告警：" + string.Join(" | ", catalog.Warnings));
        }
        _cellMeters = catalog.Rules.Count > 0 && catalog.MetersPerCell > 0f
            ? catalog.MetersPerCell
            : DungeonOptions.TileSizeMetersDefault;
        _catalogRuleCount = catalog.Rules.Count;

        // 与 DungeonMap2D（2D 面板）同源：同一套配色表默认值 + 同一套取色规则。
        DungeonRoomStyleSet roomStyles = DungeonRoomStyleSet.CreateDefault();
        roomStyles.Rebuild();
        ITilePalette tilePalette = new RoomStyleTilePalette(roomStyles);

        _world = new World();
        _spawn = new MapTileSpawnSystem(_cellMeters, catalog, tilePalette);
        _pipeline = new SystemPipeline(_world);
        _pipeline.Add(_spawn, 0);
        // 墙体阻挡：固定步长、跑在 MovementSystem 之后（地图先摊成实体，它才有格可查）。
        _collision = new TileCollisionSystem(_spawn, _cellMeters);
        _pipeline.Add(_collision, 1);
        // 刻意**不**在这里 Build：CharacterSession 构造时会按变体模块把角色系统加进来，再统一 Build。

        _tilesRoot = new Node3D { Name = "Tiles" };
        AddChild(_tilesRoot);

        _seed = ReadSeedFromArgs();
        _shotPath = ReadArgValue("--shot=");
        _variantId = CharacterSelectionState.Override(ReadArgValue("--variant=") ?? DefaultVariantId);
        _wallProbeRequested = HasArg("--wall-probe");
        _fireProbeRequested = HasArg("--fire-probe");
        _characterPanelProbeRequested = HasArg("--character-panel-probe");

        // 先生成地牢并取出生格：人物的出生点要落在可走格上，所以必须早于会话构造。
        Generate();

        // 内容：运行期唯一入口 = data/generated/*.json；缺文件会直接抛，不拿空内容集跑假场景。
        CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
        CombatContentTable combat = CombatContentTable.Build();

        // 事件出口：与人物会话共用同一个实例，帧末派发给表现层订阅方。
        _events = new AppEvents();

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
            TileGridSpace.Center(_spawnX, _spawnZ, _cellMeters),
            _camera,
            null,
            new GameViewOptions { LightingDisabled = false },
            enableHud: true,
            enableCamera: true,
            combatContent: combat.Set,
            appEvents: _events);

        // 记下启动时的相机设置：debug 调参键「0」要能一键回到这里。
        if (_session.CameraSettings is CameraRigSettings initialCamera)
        {
            _initialCameraSettings = initialCamera;
        }

        _view = new TileBatchView(_world, _tilesRoot, _cellMeters);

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

        // 开发期默认常驻（不再按 OS.IsDebugBuild() 判定——某些运行方式下它为 false，面板会整块消失）。
        _gitCommit = DebugOverlayPanel.ResolveGitCommit();
        _debugPanel = new DebugOverlayPanel { Name = "DebugOverlay" };
        AddChild(_debugPanel);
        GD.Print("[DebugPanel] attached git=", _gitCommit);

        // 「人物选择」按钮 → 弹出全屏选择面板（面板自己管开关）。
        _debugPanel.CharacterSelectRequested += () => CharacterSelectPanel.ToggleOn(this);

        if (_camera is not null && _session is not null)
        {
            _freeCameraController = new DebugFreeCameraController(_camera, _session, new DebugCameraOptions());
            _debugPanel.FreeCameraToggled += () =>
            {
                _freeCameraController?.Toggle();
                _debugPanel?.SetFreeCameraActive(_freeCameraController?.IsActive ?? false);
            };
        }
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && _freeCameraController is { IsActive: true })
        {
            _freeCameraController.ReceiveMouseLook(motion.Relative);
            GetViewport().SetInputAsHandled();
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } debugKey
            && _session is not null
            && DebugCameraKeys.TryHandle(debugKey, _session, _initialCameraSettings, _debugPanel))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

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

        // ①b 自由相机（启用时接管相机；未启用空操作）。
        _freeCameraController?.Tick((float)delta);

        // ② 地图视图**必须在 Tick 之后**同步：地图实体是在 Tick 内的帧末命令提交里才落地的。
        _view.Sync(_spawn.Version);

        // ③ 换图后把玩家挪到可走格（索引在本帧 Tick 里才重建，所以必须等 Tick 之后）。
        if (_relocatePending)
        {
            TryRelocatePlayer();
            _relocatePending = false;
        }

        UpdateInfo();
        RefreshDebugPanel();

        // ④ 自检：等角色出生、地图实体与视图都就绪后打印一次。
        if (!_selfCheckPrinted)
        {
            TryPrintSelfCheck();
            if (!_selfCheckPrinted)
            {
                return;
            }
        }

        // ④a --character-panel-probe：自检后建一次人物选择面板，验证清单/可玩数/选中链路。
        if (_characterPanelProbeRequested)
        {
            RunCharacterPanelProbe();
        }

        // ④b --fire-probe 模式：自检后先按住左键 30 帧，证明「子弹从施放者出膛且不往天上飞」。
        //     探针推进期间每帧提前返回，结束后交回流程（截图逻辑仍有机会运行）。
        if (_fireProbeRequested)
        {
            TickFireProbe();
            if (_fireProbeRequested)
            {
                return;
            }
        }

        // ⑤ --wall-probe 模式：自检后先做一次「朝最近的不可走邻格走 60 帧」的探针。
        //    探针推进期间每帧提前返回，避免与下面的截图计时互相干扰。
        if (_wallProbeRequested)
        {
            TickWallProbe();
            if (_wallProbeRequested)
            {
                return;
            }
        }

        // ⑥ --shot 模式：自检打印后再等 ShotWaitFrames 帧（让相机 Snap 与视图池上屏），存图后退出。
        if (_shotPath is not null && ++_shotWait >= ShotWaitFrames)
        {
            Image image = GetViewport().GetTexture().GetImage();
            Error err = image.SavePng(_shotPath);
            GD.Print("[DungeonGame] shot " + (err == Error.Ok ? "ok" : "failed") + " -> " + _shotPath);
            _shotPath = null;
            GetTree().Quit();
        }
    }

    /// <summary>
    /// 生成一张地牢并装载进地图系统，同时算出生格。
    /// <para>
    /// 用 <see cref="DungeonGenerationPreset"/> 的共享随机规则（<see cref="DungeonOptions"/> 的 24×24 默认值对 v4 规划器已失效），
    /// 与 2D 面板走同一套序列。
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

        float cell = _cellMeters;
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
            + " styled=" + _spawn.StyledCount
            + " buckets=" + _view.LastBucketCount
            + " styles=" + _view.LastBucketCount
            + " catalogRules=" + _catalogRuleCount
            + " blocked=" + _collision.BlockedCount
            + " " + _view.Describe()
            + " ortho=" + (_session.CameraSettings?.OrthoHeight.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a")
            + " pitch=" + (_session.CameraSettings?.PitchDegrees.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a")
            + " yaw=" + (_session.CameraSettings?.YawDegrees.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a")
            + " distance=" + (_session.CameraSettings?.Distance.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a")
            + " freeCam=" + (_freeCameraController?.IsActive == true ? "on" : "off")
            + " state=" + (_freeCameraController?.State.ToString() ?? "Inactive"));

        if (_view.LastCellCount != _spawn.StyledCount)
        {
            GD.PushWarning("[DungeonGame] 视图方块数(" + _view.LastCellCount
                + ") 应等于需要渲染的格子数(" + _spawn.StyledCount + ")（填充墙不渲染）");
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

    /// <summary>每帧刷新右上角 debug 面板（FPS + 摄像机 pitch/yaw）；没有面板或相机时直接返回。</summary>
    private void RefreshDebugPanel()
    {
        if (_camera is null)
        {
            return;
        }

        Godot.Vector3 rot = _camera.GlobalRotationDegrees;
        _debugPanel?.Refresh(
            (float)Engine.GetFramesPerSecond(), rot.X, rot.Y,
            _session?.CastCount ?? 0, CountProjectileEntities(), _gitCommit,
            _session?.CameraSettings?.OrthoHeight ?? 0f,
            _session?.CameraSettings?.Distance ?? 0f);
    }

    /// <summary>场上带 ProjectileMotion 的实体数（debug 面板/探针用）。</summary>
    private int CountProjectileEntities()
    {
        int count = 0;
        _world.Query<Game.Combat.ProjectileMotion, Transform3>()
            .ForEach<Game.Combat.ProjectileMotion, Transform3>(
                (Span<Game.Combat.ProjectileMotion> _, Span<Transform3> transforms) =>
                {
                    count += transforms.Length;
                });
        return count;
    }

    /// <summary>Q16 的 1.0（用来把 ±1 的方向写进意图的定点字段）。</summary>
    private const int FixedOne = 1 << 16; // arch-ok: Q16 定点表示法，不是玩法数值

    /// <summary>
    /// 推进 <c>--wall-probe</c>：首帧定位并挪到起始格，随后强制朝墙走 <see cref="WallProbeFrames"/> 帧，最后判定。
    /// <para>
    /// <b>为什么必须伪造输入而不是直接挪位置</b>：只有走「意图 → 移动 → 阻挡」这条真实链路，
    /// 才能证明阻挡真的接在管线上；直接改 Transform 只是把结果摆出来，测不到任何东西。
    /// </para>
    /// </summary>
    private void TickWallProbe()
    {
        if (_session is null)
        {
            _wallProbeRequested = false;
            return;
        }

        float cell = _cellMeters;

        if (!_wallProbeStarted)
        {
            System.Numerics.Vector3 pos = _session.PlayerPosition();
            int sx = (int)MathF.Floor(pos.X / cell);
            int sz = (int)MathF.Floor(pos.Z / cell);

            // 从玩家当前格向外按切比雪夫半径逐环找「贴着墙的可走格」：
            // 起点必须是可走格，且它的四邻里至少有一个不可走格。
            // 只扫到 24 环（与换图挪人同一档容错半径）：出生在房间中央时四邻全是地板，
            // 必须往外找才有墙可撞。环内按 z→x 升序扫描，同一张图永远给出同一格（确定性）。
            const int ProbeSearchRadius = 24; // arch-ok: 探针起点搜索半径（容错），非玩法数值
            int fromX = 0;
            int fromZ = 0;
            int wallX = 0;
            int wallZ = 0;
            int searchR = -1;
            for (int r = 0; r <= ProbeSearchRadius && searchR < 0; r++)
            {
                for (int rz = -r; rz <= r && searchR < 0; rz++)
                {
                    for (int rx = -r; rx <= r; rx++)
                    {
                        // 只扫恰好在这个环上的格子（环内已由更小半径扫过）。
                        if (Math.Max(Math.Abs(rx), Math.Abs(rz)) != r)
                        {
                            continue;
                        }

                        int cx = sx + rx;
                        int cz = sz + rz;
                        if (!_spawn.IsWalkable(cx, cz))
                        {
                            // 起点格必须可走；越界也由 IsWalkable 返回 false。
                            continue;
                        }

                        // 四邻找第一个不可走格（顺序固定）：(+1,0) → (-1,0) → (0,+1) → (0,-1)。
                        // 墙格允许越界（越界同样不可走，当墙用）。
                        int wX = 0;
                        int wZ = 0;
                        bool hasWall = false;
                        if (!_spawn.IsWalkable(cx + 1, cz))
                        {
                            wX = cx + 1;
                            wZ = cz;
                            hasWall = true;
                        }
                        else if (!_spawn.IsWalkable(cx - 1, cz))
                        {
                            wX = cx - 1;
                            wZ = cz;
                            hasWall = true;
                        }
                        else if (!_spawn.IsWalkable(cx, cz + 1))
                        {
                            wX = cx;
                            wZ = cz + 1;
                            hasWall = true;
                        }
                        else if (!_spawn.IsWalkable(cx, cz - 1))
                        {
                            wX = cx;
                            wZ = cz - 1;
                            hasWall = true;
                        }

                        if (!hasWall)
                        {
                            continue;
                        }

                        fromX = cx;
                        fromZ = cz;
                        wallX = wX;
                        wallZ = wZ;
                        searchR = r;
                        break;
                    }
                }
            }

            if (searchR < 0)
            {
                GD.Print("[DungeonGame] wallProbe skipped=no-wall-neighbor");
                _wallProbeRequested = false;
                return;
            }

            _wallProbeFromX = fromX;
            _wallProbeFromZ = fromZ;
            _wallProbeToX = wallX;
            _wallProbeToZ = wallZ;
            _wallProbeSearchRadius = searchR;

            // 朝目标格的方向写进意图：+X/-X 进 moveX，+Z/-Z 进 moveY（Q16 定点）。
            int dirX = wallX - fromX;
            int dirZ = wallZ - fromZ;
            _wallProbeMoveX = (dirX > 0 ? 1 : dirX < 0 ? -1 : 0) * FixedOne;
            _wallProbeMoveY = (dirZ > 0 ? 1 : dirZ < 0 ? -1 : 0) * FixedOne;

            // 先把玩家精确摆到起点格中心，让「有没有位移」可判定。
            _session.MovePlayerForProbe(TileGridSpace.Center(fromX, fromZ, cell));
            _wallProbeFrames = 0;
            _wallProbeBlockedSeen = 0;
            _wallProbeStarted = true;
        }

        // 每帧伪造一次「朝墙方向的输入」，走真实意图 → 移动 → 阻挡链路。
        _session.InputIntentSource.ForceInput(
            new InputIntent(0u, 0u, 0, 0, 0, _wallProbeMoveX, _wallProbeMoveY));

        _wallProbeFrames++;
        _wallProbeBlockedSeen = Math.Max(_wallProbeBlockedSeen, _collision.BlockedCount);
        if (_wallProbeFrames < WallProbeFrames)
        {
            return;
        }

        // 收尾：恢复真实输入，判定最终落在哪一格。
        _session.InputIntentSource.ForceInput(null);

        System.Numerics.Vector3 final = _session.PlayerPosition();
        int ex = (int)MathF.Floor(final.X / cell);
        int ez = (int)MathF.Floor(final.Z / cell);
        bool sameCell = ex == _wallProbeFromX && ez == _wallProbeFromZ;
        bool blocked = sameCell && _wallProbeBlockedSeen > 0;
        float distance = System.Numerics.Vector3.Distance(
            final, TileGridSpace.Center(_wallProbeFromX, _wallProbeFromZ, cell));

        GD.Print("[DungeonGame] wallProbe blocked=" + blocked
            + " distance=" + distance.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
            + " frames=" + WallProbeFrames
            + " searchR=" + _wallProbeSearchRadius
            + " target=(" + _wallProbeToX + "," + _wallProbeToZ + ")"
            + " from=(" + _wallProbeFromX + "," + _wallProbeFromZ + ")"
            + " to=(" + ex + "," + ez + ")"
            + " blockedCount=" + _wallProbeBlockedSeen);

        _wallProbeRequested = false;
    }

    /// <summary>
    /// 推进 <c>--character-panel-probe</c>：建一次人物选择面板，读条目数 / 可玩数 / 首个可玩 id，
    /// 并尝试选中它（不重启场景），打印一行结果供无头自检判定。
    /// </summary>
    private void RunCharacterPanelProbe()
    {
        _characterPanelProbeRequested = false;

        CharacterSelectPanel panel = CharacterSelectPanel.Create();
        AddChild(panel);

        int entries = panel.EntryCount;
        int playable = panel.PlayableCount;
        string selected = panel.FirstPlayableId ?? "none";
        bool selectedOk = panel.FirstPlayableId is not null && panel.TrySelect(panel.FirstPlayableId!, reload: false);
        bool ok = entries > 0 && playable > 0 && selectedOk;
        GD.Print("[DungeonGame] charPanel entries=" + entries + " playable=" + playable
            + " selected=" + selected + " ok=" + ok);

        CharacterSelectionState.Clear(); // 探针不污染后续启动
        panel.QueueFree();
    }

    /// <summary>
    /// 推进 <c>--fire-probe</c>：伪造「按住左键」<see cref="FireProbeFrames"/> 帧（走真实技能 → 子弹链路），
    /// 然后统计本轮子弹的<b>出膛位置</b>。
    /// <para>
    /// <b>为什么看最小原点距离而不是"有没有子弹"</b>：子弹一直打得出来，缺陷是它们全都从世界原点
    /// <c>(0,0,0)</c> 出膛（<c>SkillCastSystem</c> 的施放原点曾是硬编码 0）。在原点附近看不出来，
    /// 在地图另一头就是「人站在原地、枪口却在世界原点」的静默错误。出膛点接近角色时该值 ≈ 角色到原点的距离
    /// （300+ 米），退化成 0 就说明施放原点又接错（T16）。
    /// </para>
    /// </summary>
    private void TickFireProbe()
    {
        if (_session is null)
        {
            _fireProbeRequested = false;
            return;
        }

        // 每帧伪造一次「按住左键 + 瞄准」，走真实技能链路（与手动开火同一段代码）。
        _session.PressPrimaryForSmoke();
        _fireProbeFrames++;
        if (_fireProbeFrames < FireProbeFrames)
        {
            return;
        }

        _session.StopSmokeFire();

        int bullets = 0;
        float maxY = 0f;
        float minOriginDist = 0f;
        bool hasBullet = false;

        Query query = _world.Query<Game.Combat.ProjectileMotion, Transform3>();
        query.ForEach<Game.Combat.ProjectileMotion, Transform3>(
            (Span<Game.Combat.ProjectileMotion> _, Span<Transform3> transforms) =>
            {
                for (int i = 0; i < transforms.Length; i++)
                {
                    System.Numerics.Vector3 position = transforms[i].Position;
                    float y = position.Y;
                    float distance = position.Length();
                    if (!hasBullet)
                    {
                        maxY = y;
                        minOriginDist = distance;
                        hasBullet = true;
                    }
                    else
                    {
                        if (y > maxY)
                        {
                            maxY = y;
                        }
                        if (distance < minOriginDist)
                        {
                            minOriginDist = distance;
                        }
                    }
                    bullets++;
                }
            });

        bool ok = bullets > 0 && maxY <= FireProbeMaxYDrift && minOriginDist > FireProbeMinOriginDistance;
        GD.Print("[DungeonGame] fireProbe bullets=" + bullets
            + " maxY=" + maxY.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
            + " minOriginDist=" + minOriginDist.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
            + " casts=" + _session.CastCount
            + " ok=" + ok);

        _fireProbeRequested = false;
    }

    /// <summary>命令行里是否存在某个无值开关（如 <c>--wall-probe</c>）。</summary>
    private static bool HasArg(string exact)
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (string.Equals(arg, exact, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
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
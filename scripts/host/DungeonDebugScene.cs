using System;
using System.Collections.Generic;
using Godot;
using Game.Actor;
using Game.Core;
using Game.Host.Debug;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Handles;
using Game.Core.Randomness;
using Game.Data;
using Game.Data.Content;
using Game.Host.Bridge;
using Game.Host.Control;
using Game.Skill;
using Game.Spawn;
using Game.Spawn.Rooms;
using Game.UI;

namespace Game.Host;

/// <summary>
/// 地牢调试主场景：**把 ECS 宿主 + 房间系统 + 视图/建场景一次性装配起来跑通**，并让相机俯视整层。
/// <para>
/// <b>_Ready 顺序</b>：① 读/建 <see cref="DungeonOptions"/>；② <see cref="DungeonLayoutProvider"/>
/// 规划一层（<b>没有规划器时根本不生成地牢</b>，走 <see cref="BuildPlaceholderScene"/> 的「测试地面 + 相机 + 调试文字」）；
/// ③ <see cref="DungeonSceneBuilder"/> 建整层节点；④ 光照 + 相机取景；⑤ ECS 世界、七阶段管线、视图池与桥。
/// </para>
/// <para>
/// <b>为什么规划器是「编译期注入 + 可空」而不是反射</b>：队友的规划器交付后，只需改
/// <see cref="CreateLayoutProvider"/> 里的一行装配即可切换；反射会在运行时才暴露
/// 「类型不存在 / 构造签名变了」，失败点离起因很远。见 <see cref="DungeonLayoutProvider"/>。
/// </para>
/// <para>
/// <b>为什么这里可以 <c>using Godot</c></b>：本文件位于 <c>scripts/host/</c>，是工程内唯一允许接触引擎的边界层（J4）。
/// 玩法数据仍然是纯 C# 值对象（<see cref="Game.Spawn.Rooms.DungeonConfig"/> / <see cref="Game.Spawn.Rooms.DungeonLayout"/> / <see cref="SpawnSettings"/>）。
/// </para>
/// </summary>
public sealed partial class DungeonDebugScene : Node3D
{
    private World? _world;
    private FixedFramePipeline? _fixed;
    private ViewRegistry? _views;
    private TransformBridge? _transformBridge;
    private VisualBridge? _visualBridge;
    private AppEvents? _events;
    private SpawnDirectorSystem? _spawnDirector;
    private Query _actorQuery = null!;

    /// <summary>角色内容（角色定义 / 数值包 / 技能包）——策划改 Excel 后这一份内容随之改变。</summary>
    private CharacterContentSet? _characters;
    private ActorDefinitionRegistry? _actorDefinitions;
    private ActorSpawnQueue? _actorSpawnQueue;
    private PlayerInputIntentSource? _playerInput;
    private Entity _playerEntity = Entity.None;

    /// <summary>第一个人物（测试人物）的运行时装配根：出生 / 移动 / 瞄准 / 射击 / HUD 全在这里。</summary>
    private CharacterSession? _character;
    private CameraFollowSelfCheck? _cameraProbe;
    private bool _cameraProbeWanted;

    /// <summary>调试自由漫游摄像机（启用后接管唯一 current 相机；未启用为 null）。</summary>
    private DebugFreeCamera? _freeCamera;

    /// <summary>调试摄像机专用的相机节点（与 <c>MainCamera</c> 分开，退出漫游时互不打架）。</summary>
    private Camera3D? _freeCameraNode;

    /// <summary>漫游时是否已把棋盘取景 / 会话跟随相机关掉（只做一次，避免每帧重复告警）。</summary>
    private bool _freeCameraSuspendedOthers;

    /// <summary>是否生成测试人物（命令行 <c>--hero</c> 可开；Inspector 亦可）。</summary>
    [Export]
    public bool SpawnTestHero { get; set; } = true;

    /// <summary>要生成的变体 id（对应 <c>CharacterContentSet.Assemblies</c> 里的行）。</summary>
    [Export]
    public string HeroVariantId { get; set; } = CharacterContentSet.HeroDefaultVariantId;

    /// <summary>命令行参数：生成测试人物。</summary>
    public const string HeroArgName = "--hero";

    /// <summary>命令行参数前缀：指定变体，如 <c>--hero-variant=test_hero_tank</c>。</summary>
    public const string HeroVariantArgPrefix = "--hero-variant=";

    /// <summary>表现参数（相机 / 外观 / 准星 / HUD），可在 Inspector 用 .tres 覆盖。</summary>
    [Export]
    public GameViewOptions? ViewOptions { get; set; }

    private Node3D? _dungeonRoot;
    private Camera3D? _camera;
    private DungeonSceneBuilder? _builder;
    private DungeonBuildResult? _result;
    private DungeonLayoutProvider? _provider;
    private DungeonOptions? _dungeonOptions;
    private DungeonRoomStyleSet? _styles;
    private Label3D? _debugLabel;

    private int _frameCounter;
    private long _statsTimer;
    private int _startSeed;
    private bool _wantShots;

    /// <summary>只拍当前相机一张就退出（<c>--shot-plain</c>）。验收方砖/取景用它，避免被特写阶段机改相机。</summary>
    private bool _shotPlain;

    /// <summary>方砖路径的取景注视点（玩家世界坐标）；null = 用整层中心。</summary>
    private Vector3? _tilesFocus;

    /// <summary>整层包围盒（方砖自检用）。</summary>
    private Aabb _boardBounds;
    private ShotPhase _shotPhase = ShotPhase.Idle;
    private string _closeupRoomLabel = string.Empty;

    /// <summary>地牢可调参数（可在 Inspector 里挂一个 <c>.tres</c> 覆盖全部默认值）。</summary>
    [Export]
    public DungeonOptions? Options { get; set; }

    /// <summary>配色表（可在 Inspector 里挂 <c>.tres</c>；为空则用内置默认配色）。</summary>
    [Export]
    public DungeonRoomStyleSet? RoomStyles { get; set; }

    /// <summary>ECS 宿主参数（为空则用内置默认值；主要影响冒烟子弹池）。</summary>
    [Export]
    public WorldHostOptions? WorldOptions { get; set; }

    /// <summary>是否生成冒烟子弹（验证 ECS 管线在真实场景里也跑得动）。</summary>
    /// <summary>
    /// 是否生成冒烟子弹。**默认关闭**：方砖关卡验收看的是地图本身，
    /// 而上百颗自发光子弹飘在镜头里会盖掉画面（实测半个屏幕被橙红色吃满）。
    /// 冒烟 / CI 需要它时用命令行 <c>--smoke-bullets</c> 打开。
    /// </summary>
    [Export]
    public bool SpawnSmokeBullets { get; set; }

    /// <summary>是否加载 <c>.glb</c> 中心装饰（headless 时关掉可以省掉网格/贴图解码）。</summary>
    [Export]
    public bool UseLandmarkModels { get; set; } = true;

    /// <summary>是否把相机放到整层俯视（关掉则保留 .tscn 里手摆的相机）。</summary>
    [Export]
    public bool FrameCameraToLayer { get; set; } = true;

    /// <summary>运行满这么多帧后自动退出（0 = 不自动退出）。用于 headless 冒烟与截图脚本。</summary>
    [Export(PropertyHint.Range, "0,100000,1")]
    public int QuitAfterFrames { get; set; }

    /// <summary>
    /// 硬上限帧数：无论发生什么（截图卡住、阶段机未走完）跑够这么多帧就退出。
    /// 0 = 关闭（不建议在 headless/CI 里关闭，否则脚本可能被永久挂住）。
    /// </summary>
    [Export(PropertyHint.Range, "0,100000,1")]
    public int MaxFramesBeforeQuit { get; set; } = MaxFramesBeforeQuitDefault;

    /// <summary>硬上限帧数默认值（约 10 秒 @ 60fps，足够跑完冒烟与截图）。</summary>
    public const int MaxFramesBeforeQuitDefault = 600; // arch-ok: 资源默认值，可被 .tres 覆盖，不是硬编码玩法数值

    /// <summary>截图输出目录（相对工程根或绝对路径）；命令行 <c>--shots</c> 时才真正写盘。</summary>
    [Export(PropertyHint.Dir, "")]
    public string ShotOutputDirectory { get; set; } = ShotDirectoryDefault;

    /// <summary>截图输出目录默认值。</summary>
    public const string ShotDirectoryDefault = "out/dungeon"; // arch-ok: 资源默认值，可被 .tres 覆盖，不是硬编码玩法数值

    /// <summary>全层总览截图文件名。</summary>
    public const string ShotOverviewFileDefault = "dungeon_overview.png"; // arch-ok: 资源默认值，可被 .tres 覆盖

    /// <summary>单间特写截图文件名。</summary>
    public const string ShotRoomFileDefault = "dungeon_room_closeup.png"; // arch-ok: 资源默认值，可被 .tres 覆盖

    /// <summary>
    /// 冒烟时是否注册 <c>LifetimeSystem</c>。
    /// 曾经的 <c>Query&lt;Entity, Lifetime&gt;</c> 校验 bug 已由 Lead 修复，现在默认开启。
    /// </summary>
    [Export]
    public bool IncludeLifetimeSystemSmoke { get; set; } = true;

    /// <summary>
    /// 冒烟时是否启用 <c>VisualBridge.RentMissing</c>。
    /// 曾经的 <c>ForEach&lt;Entity, View&gt;</c> bug 已由 Lead 修复，现在默认开启。
    /// </summary>
    [Export]
    public bool IncludeVisualBridgeSmoke { get; set; } = true;

    /// <summary>启动摘要（headless 冒烟用的「活着且在推进」证据）。</summary>
    public string StartupSummary { get; private set; } = string.Empty;

    /// <summary>最近一次建出来的布局产物（没有规划器时为 null）。</summary>
    public DungeonBuildResult? BuildResult => _result;

    /// <summary>
    /// 冒烟开火：headless 下没有鼠标，瞄准与开火永远触发不了。
    /// 命令行给 <c>--hero-fire</c> 时，第 N 帧开始用脚本意图持续"瞄准 +X + 按住左键"，
    /// 让"能开枪"这条链路在 CI 里也能被日志证明（施放数 / 子弹实体数）。
    /// </summary>
    [Export]
    public bool SmokeFire { get; set; }

    /// <summary>冒烟开火的起始帧（等角色出生+转向收敛）。</summary>
    [Export]
    public int SmokeFireStartFrame { get; set; } = SmokeFireStartFrameDefault;

    /// <summary>冒烟开火起始帧默认值。</summary>
    public const int SmokeFireStartFrameDefault = 30; // arch-ok: 冒烟时序常量，不是玩法数值

    /// <summary>命令行参数：冒烟开火。</summary>
    public const string SmokeFireArgName = "--hero-fire";

    /// <summary>
    /// 是否启用**调试自由漫游摄像机**：启用后本场景接管唯一 current 相机，
    /// WASD 水平飞、Q/E 升降、Shift 加速、方向键转向、右键拖拽转视角。
    /// <para>
    /// 开启期间<b>两套自动取景都被主动关掉</b>（<c>ApplyBoardFollow</c> 的棋盘取景与
    /// <c>CharacterSession</c> 的俯视跟随相机）：它们每帧都会把相机摆回"俯视整层"，
    /// 留着任何一套，自由漫游都会表现为"按了 WASD 但画面纹丝不动"。
    /// </para>
    /// </summary>
    [Export]
    public bool DebugFreeCameraEnabled { get; set; }

    /// <summary>调试摄像机的可调参数（为空则用默认值；可在 Inspector 挂 <c>.tres</c>）。</summary>
    [Export]
    public DebugCameraOptions? DebugCamera { get; set; }

    /// <summary>命令行参数：启用调试自由漫游摄像机。</summary>
    public const string DebugCameraArgName = "--debug-camera";

    /// <summary>命令行参数前缀：直接指定调试摄像机的起点高度（米），如 <c>--debug-camera-height=25</c>。</summary>
    public const string DebugCameraHeightArgPrefix = "--debug-camera-height=";

    /// <summary>
    /// 命令行参数：调试摄像机<b>任意键</b>唤醒（<c>--debug-camera-any-key</c>）。
    /// <para>
    /// 默认只认 <c>debug_free_camera</c>（F10）。若键位表被改、或按键没送进 Godot
    /// （窗口没焦点、输入法拦截），F10 就成了唯一入口——而此时画面与"没启用漫游"完全一样。
    /// 带上这个开关后，<b>任何一次按键</b>都会唤醒漫游，用于排查"到底是不是没打开"。
    /// </para>
    /// </summary>
    public const string DebugCameraAnyKeyArgName = "--debug-camera-any-key";

    /// <summary>调试摄像机是否接受任意按键唤醒（见 <see cref="DebugCameraAnyKeyArgName"/>）。</summary>
    private bool _debugCameraAnyKey;

    /// <inheritdoc />
    public override void _Ready()
    {
        // ★ 必须先于 BuildHost：会话在 BuildHost 里创建，探针也挂在那里。
        //   注意一律用 HasDebugArg / FindDebugArgValue，不要用 OS.GetCmdlineUserArgs()（见 DebugUserArguments）。
        _cameraProbeWanted = HasDebugArg(CameraFollowSelfCheck.ArgName);
        DebugFreeCameraEnabled |= HasDebugArg(DebugCameraArgName);
        _debugCameraAnyKey = HasDebugArg(DebugCameraAnyKeyArgName);

        try
        {
            BuildDungeonOrPlaceholder();
            BuildHost();
            BuildDebugFreeCameraIfWanted();
        }
        catch (Exception ex)
        {
            GD.PushError("地牢调试场景初始化失败：" + ex);
            return;
        }
        _wantShots = HasDebugArg(ShotArgName);
        _shotPlain = HasDebugArg(ShotPlainArgName);
        SpawnSmokeBullets |= HasDebugArg(SmokeBulletsArgName);
        SmokeFire |= HasDebugArg(SmokeFireArgName);
        _statsTimer = (long)Time.GetTicksMsec();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_fixed is null && _character is null)
        {
            return;
        }

        // 冒烟开火：headless 没有鼠标，用脚本意图把"瞄准 + 按住左键"喂进去。
        if (SmokeFire && _character is not null && _frameCounter >= SmokeFireStartFrame)
        {
            _character.PressPrimaryForSmoke();
        }

        // 第一个人物：会话自己拥有管线（含视图桥），所以有会话时由它跑那一帧。
        // 没有会话（SpawnTestHero=false 的纯冒烟）时退回旧的裸管线路径。
        if (_character is not null)
        {
            _character.Tick((float)delta);
        }
        else
        {
            _fixed!.Tick(delta, 1f);
        }
        _frameCounter++;

        // 相机自检探针（--camera-probe）：在会话 Tick 之后读相机节点，跑完即退出。
        if (_cameraProbe is not null && !_cameraProbe.Finished)
        {
            if (_cameraProbe.Tick())
            {
                QuitNow($"相机自检完成：{_cameraProbe.Checks} 项检查，{_cameraProbe.Failures} 失败");
                return;
            }
        }

        if (QuitAfterFrames > 0 && _frameCounter >= QuitAfterFrames)
        {
            QuitNow("到达 QuitAfterFrames=" + QuitAfterFrames);
            return;
        }

        // 硬兜底：不管走哪条路径（截图卡住、阶段机没走完、headless 无渲染等），
        // 跑够 MaxFramesBeforeQuit 一定退出。headless 卡死会挂住整条 CI/校验脚本，
        // 比画面好看与否严重得多——这条兜底优先于一切「优雅收尾」。
        if (MaxFramesBeforeQuit > 0 && _frameCounter >= MaxFramesBeforeQuit)
        {
            QuitNow("到达硬上限 MaxFramesBeforeQuit=" + MaxFramesBeforeQuit);
            return;
        }

        if (_frameCounter % StatsEveryFrames == 0)
        {
            long now = (long)Time.GetTicksMsec();
            double elapsed = now - _statsTimer;
            _statsTimer = now;
            FramePhases phases = _character?.FramePipeline?.LastPhases ?? _fixed!.LastPhases;
            GD.Print("[DungeonDebug] 帧 ", _frameCounter,
                " tick=", _character?.FramePipeline?.TickIndex ?? _fixed!.TickIndex,
                " 实体=", _world!.EntityCount,
                " 视图在用=", _views!.InUseCount,
                " ECS=", phases.TotalMs.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), "ms",
                " 间隔=", (elapsed / MsPerSecond).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), "s",
                CharacterStatsSuffix());
        }

        // ★ 漫游启用时，统计行里必须能看见「画面上到底是哪一把相机」。
        //   用户报过「无法漫游」，而错误要么是"没启用"、要么是"启用了但被别的相机顶掉"，
        //   两者的日志长得一模一样。这里把 live 相机名与调试机位并排打出来，一眼可分。
        if (_freeCamera is not null && _freeCameraSuspendedOthers && _frameCounter % DebugCameraStatsFrames == 0)
        {
            LogFreeCameraLiveState();
        }

        // ★ 每帧先看一次开关（F1 / F10）。
        //   不能只靠 _UnhandledInput：那条路只有事件没被 HUD / 人物输入 / 俯视跟随装置吃掉、
        //   真的走到本节点时才成立；_Process 里的 Input.IsActionJustPressed 是轮询式的，
        //   不依赖事件路由，两条路互为备份，任一条通就能开。
        //   EnsureDebugCameraStarted 自己有「已建则直接返回」的短路，每帧调的成本就是一次字段判空。
        if (_freeCamera is null)
        {
            EnsureDebugCameraStarted();
        }

        // 方砖路径：相机每帧钉在「中房占屏 200%」的取景上，并跟随玩家。
        // ★ 调试自由漫游接管时整段跳过 —— 否则每帧把相机摆回俯视整层，
        //   表现就是"按了 WASD 画面纹丝不动"（技能/输入全对，只有结果不对）。
        if (_freeCamera is null)
        {
            ApplyBoardFollow();
        }
        else
        {
            TickDebugFreeCamera((float)delta);
        }

        TryCaptureScreenshots();
    }

    /// <summary>
    /// 建调试自由漫游摄像机（仅在 <see cref="DebugFreeCameraEnabled"/> 时）。
    /// <para>
    /// <b>必须新建一把独立相机，而不是复用 <c>MainCamera</c></b>：
    /// <c>MainCamera</c> 由 <see cref="ApplyBoardFollow"/> 每帧摆成正交取景，
    /// 会话的 <c>TopDownCameraRig</c> 也持有同一把；复用会让"退出漫游"没法干净地还回去。
    /// 新相机设为 current，另外两把随之自动失焦。
    /// </para>
    /// </summary>
    private void BuildDebugFreeCameraIfWanted()
    {
        if (!DebugFreeCameraEnabled)
        {
            return;
        }

        DebugCameraOptions options = DebugCamera ?? new DebugCameraOptions();
        options.Validate();
        DebugCamera = options;

        // 起点：玩家脑袋后上方（没有人物时退到整层中心上方）。
        Vector3 focus = _character?.PlayerWorldPosition() ?? _boardBounds.GetCenter();
        float height = ResolveDebugCameraHeight(options);

        _freeCameraNode = new Camera3D
        {
            Name = "DebugFreeCamera",
            Current = true,
        };
        AddChild(_freeCameraNode);

        _freeCamera = new DebugFreeCamera(
            _freeCameraNode,
            options,
            new Vector3(focus.X, focus.Y + height, focus.Z + HeightToBackOff(options, height)),
            0f,
            options.InitialPitchDegrees);

        GD.Print("[DungeonDebug] 调试自由漫游相机已启用：", _freeCamera.Describe(),
            "（WASD 移动 / QE 升降 / Shift 加速 / 鼠标转向 / 右键拖拽转视角）");

        if (HasDebugArg(DebugCameraSelfCheck.ArgName))
        {
            var selfCheck = new DebugCameraSelfCheck(_freeCamera);
            selfCheck.RunAll();
            GD.Print("[DungeonDebug] 调试相机自检：", selfCheck.Checks, " 项检查，",
                selfCheck.Failures, " 失败");
            // 自检与交互不能共存：自检会把机位摆到极远处做越界夹紧，跑完直接收尾。
            QuitNow("调试相机自检完成：" + selfCheck.Checks + " 项，失败 " + selfCheck.Failures);
        }
    }

    /// <summary>
    /// 一帧调试漫游：把输入喂给 <see cref="DebugFreeCamera"/>，并把另外两套自动取景关掉（只关一次）。
    /// </summary>
    private void TickDebugFreeCamera(float deltaSeconds)
    {
        if (_freeCamera is null)
        {
            return;
        }

        if (!_freeCameraSuspendedOthers)
        {
            _freeCameraSuspendedOthers = true;
            // 棋盘取景已由 _Process 跳过；这里额外把会话的俯视跟随装置停掉，
            // 否则它会在 CharacterSession.Tick 里继续改这把相机（它持有的正是 current 相机）。
            _character?.SuspendFollowCamera("调试自由漫游相机接管");
        }

        // ★ 每帧把调试相机抢回 current。
        //   Godot 的「一次性置 false」只能保证创建那一刻没被顶掉，但本场景里有三处会
        //   主动写 Current：BoardFraming.Apply / TopDownCameraRig.ApplyStaticProjection /
        //   TryFocusRoom 的 cam.MakeCurrent()。任何一处在本帧之后执行，画面就回到俯视，
        //   而**调试相机自己的数学完全正确**（自检 18/18 全绿也发现不了）——
        //   症状正是用户报的「无法漫游」。这是本功能唯一可能静默失效的接缝，故显式钉住。
        if (!_freeCameraNode!.Current)
        {
            _freeCameraNode.MakeCurrent();
        }

        _freeCamera.Tick(deltaSeconds);
    }

    /// <summary>
    /// 右键拖拽 → 鼠标视角。只在漫游启用时生效，且用 <c>_UnhandledInput</c>（不抢人物瞄准的左键）。
    /// </summary>
    /// <param name="event">输入事件。</param>
    public override void _UnhandledInput(InputEvent @event)
    {
        // ★ 不能用 EnsureDebugCameraStarted() 的返回值当「相机存在」的判据：
        //   它在入参为任意键分支里会先返回 false，而在「已建好」分支直接返回 true ——
        //   但本场景还有一条路能让返回 true 时 _freeCamera 仍是空（开关按下、但建相机因参数没通过校验而没建起来）。
        //   直接判空，绝不写作 _freeCamera!.。
        if (EnsureDebugCameraStarted() && _freeCamera is not null
            && @event is InputEventMouseMotion motion
            && Input.IsMouseButtonPressed(MouseButton.Right))
        {
            _freeCamera.ReceiveMouseLook(motion.Relative);
        }
    }

    /// <summary>
    /// 运行时按键开关：<c>F1</c>（主）/ <c>F10</c>（兼容旧习惯）切换自由漫游，
    /// 命令行 <c>--debug-camera</c> 则一开局就启用。
    /// <para>
    /// 为什么有开关而不是只有命令行：命令行要重启进程，而"相机卡在俯视"这件事
    /// 往往是在看某个具体场景时才想改的。开关走 <see cref="EnsureDebugCameraStarted"/> 懒建，
    /// 因此<b>不启用时一个节点都不多</b>（headless/CI 的行为完全不变）。
    /// </para>
    /// <para>
    /// <b>键位表在 <c>project.godot</c>，不在代码里</b>：本方法只认动作名
    /// <see cref="DebugCameraToggleAction"/>，F1 与 F10 是同一个动作的两个绑定，
    /// 想再加/改键只动 <c>project.godot</c>，C# 0 行改动。
    /// </para>
    /// </summary>
    /// <returns>本帧是否由调试相机接管（调用方据此跳过其它取景）。</returns>
    private bool EnsureDebugCameraStarted()
    {
        if (_freeCamera is not null)
        {
            return true;
        }

        // ★ 三条路都算「开启」：F1/F10（project.godot 里的同一个动作）、--debug-camera、
        //   以及临时用 --debug-camera-any-key 做"任意键开机"的排查模式 ——
        //   后者用来把「键位没注册」与「相机没被接管」两件事分开。
        bool triggered = InputMap.HasAction(DebugCameraToggleAction)
            && Input.IsActionJustPressed(DebugCameraToggleAction);
        if (!triggered && _debugCameraAnyKey)
        {
            triggered = Input.IsAnythingPressed();
        }
        if (!triggered)
        {
            return false;
        }

        DebugFreeCameraEnabled = true;
        BuildDebugFreeCameraIfWanted();
        return _freeCamera is not null;
    }

    /// <summary>
    /// 把「谁在拍」打到日志里：live 相机名 + 是否就是调试相机 + 调试机位。
    /// <para>
    /// 为什么值得占用一行日志：本功能失败只有两种长相 ——
    /// ① 压根没启用（日志里有「已启用」却没有本行前的 state 变化）；
    /// ② 启用了但 <c>GetViewport().GetCamera3D()</c> 不是调试相机（有人把 Current 抢回去了）。
    /// 只靠「画面没动」这一条线索，两者无法区分，而后者是本场景的真实风险点。
    /// </para>
    /// </summary>
    private void LogFreeCameraLiveState()
    {
        Camera3D? live = GetViewport().GetCamera3D();
        string liveName = live is null ? "NULL" : live.Name.ToString();
        bool liveIsDebug = live is not null && live == _freeCameraNode;
        GD.Print("[DungeonDebug] 漫游：", _freeCamera!.Describe(),
            " | live=", liveName,
            liveIsDebug ? "（调试相机在拍）" : "（★ 不是调试相机，已被顶掉）",
            " 投影=", live is null ? "-" : live.Projection.ToString());
    }

    /// <summary>漫游诊断行每多少帧打一次（只在调试相机启用时生效）。</summary>
    private const int DebugCameraStatsFrames = 60; // arch-ok: 日志节流，不是玩法数值

    /// <summary>运行时要切换自由漫游的动作名（F10；<c>project.godot</c> 里注册）。</summary>
    public const string DebugCameraToggleAction = "debug_free_camera";

    /// <summary>
    /// 本场景自有的命令行开关（<c>--debug-camera</c> / <c>--hots</c> / <c>--hero-fire</c> …）。
    /// <para>
    /// <b>必须走这里，不许直接用 <c>OS.GetCmdlineUserArgs()</c>。</b>
    /// 后者只返回命令行里 <c>--</c> <b>之后</b>的参数（Godot 的「用户参数」约定）；
    /// 而 <c>godot --path X --debug-camera</c> 里的 <c>--debug-camera</c> 落在 <c>--</c> 之前，
    /// 于是被归到 <c>OS.GetCmdlineArgs()</c> 里 —— <c>GetCmdlineUserArgs()</c> 返回空数组，
    /// 开关<b>静默失效</b>、不报任何错。这正是「加 --debug-camera 却无法漫游」的根因。
    /// </para>
    /// <para>
    /// 两种写法都认：合并「用户参数」与「引擎参数」后按名字查。
    /// 引擎参数里同名的（如 <c>--headless</c>）本来就不是我们的开关，撞名也不影响。
    /// </para>
    /// </summary>
    private static string[] DebugUserArguments()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        string[] allArgs = OS.GetCmdlineArgs();
        if (userArgs.Length == 0)
        {
            return allArgs;
        }

        var merged = new string[allArgs.Length + userArgs.Length];
        Array.Copy(allArgs, merged, allArgs.Length);
        Array.Copy(userArgs, 0, merged, allArgs.Length, userArgs.Length);
        return merged;
    }

    /// <summary>命令行里是否带了这个开关（精确匹配）。</summary>
    /// <param name="name">开关全名，如 <c>--debug-camera</c>。</param>
    private static bool HasDebugArg(string name)
    {
        return Array.IndexOf(DebugUserArguments(), name) >= 0;
    }

    /// <summary>找到第一个以 <paramref name="prefix"/> 开头的开关，返回其后半段；没有则返回 null。</summary>
    /// <param name="prefix">开关前缀，如 <c>--debug-camera-height=</c>。</param>
    private static string? FindDebugArgValue(string prefix)
    {
        foreach (string arg in DebugUserArguments())
        {
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                return arg.Substring(prefix.Length);
            }
        }
        return null;
    }

    /// <summary>调试相机的起点高度：命令行 <c>--debug-camera-height=</c> 优先，否则用整层高度的若干倍。</summary>
    private float ResolveDebugCameraHeight(DebugCameraOptions options)
    {
        string? heightText = FindDebugArgValue(DebugCameraHeightArgPrefix);
        if (heightText is not null)
        {
            if (float.TryParse(heightText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float parsed)
                && parsed > 0f)
            {
                return parsed;
            }
            GD.PushWarning("[DungeonDebug] ", DebugCameraHeightArgPrefix, heightText, " 不是合法的正数，改用默认高度。");
        }
        return Mathf.Max(options.DefaultStartHeightMeters, _boardBounds.Size.Y * options.StartHeightBoardRatio);
    }

    /// <summary>起点后退量：按俯仰角与高度算，让初始画面能同时看见玩家与脚下的地牢。</summary>
    private static float HeightToBackOff(DebugCameraOptions options, float height)
    {
        float pitchRadians = Mathf.DegToRad(Mathf.Abs(options.InitialPitchDegrees));
        float tangent = Mathf.Tan(pitchRadians);
        if (tangent <= Mathf.Epsilon)
        {
            return height;
        }
        return height / tangent;
    }

    /// <summary>
    /// 方砖路径的相机跟随：把 <c>MainCamera</c> 摆成「正交 + 固定可见高度 + 居中于玩家」。
    /// <para>
    /// <b>为什么每帧都摆</b>：窗口尺寸变化会改变屏幕纵横比，而占屏比例的算式依赖纵横比；
    /// 每帧重算保证「拖窗口 → 中房仍然占 200%」，不需要额外监听 resize。
    /// 会话自己的跟随相机（透视角）会被本方法置为非 current，避免两套取景互相打架。
    /// </para>
    /// </summary>
    private void ApplyBoardFollow()
    {
        if (_builder is null || _camera is null || _dungeonOptions is null || !_dungeonOptions.UseTileBoard)
        {
            return;
        }
        if (_character is not null)
        {
            _tilesFocus = _character.PlayerWorldPosition();
        }
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        float aspect = viewport.Y > 0f ? viewport.X / viewport.Y : DefaultAspect;
        BoardGeometry board = _builder.Board;
        int side = _dungeonOptions.MediumRoomSideCells;
        float size = BoardFraming.CameraSize(board, side, _dungeonOptions.RoomScreenFillRatio, aspect,
            _dungeonOptions.TileAspectIsotropic, _dungeonOptions.CameraVisibleMetersOverride);
        Vector3 focus = _tilesFocus ?? _boardBounds.GetCenter();
        BoardFraming.Apply(_camera, focus, board, size);
    }

    /// <summary>统计行的角色后缀（没有人物时为空串）。</summary>
    private string CharacterStatsSuffix()
    {
        if (_character is null)
        {
            return string.Empty;
        }
        HudSnapshot hud = _character.Hud;
        return string.Concat(
            " HP=", hud.Health.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            "/", hud.Health.Max.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            " 法力=", hud.Mana.Value.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
            " 护甲减伤=", (hud.ArmorReduction * PercentScale).ToString("0", System.Globalization.CultureInfo.InvariantCulture), "%",
            " 施放=", _character.CastCount,
            " HUD=", _character.HudSubmitCount);
    }

    /// <summary>释放人物会话（视图池 / 输入回调 / 外观表）。节点本身由场景树销毁。</summary>
    public override void _ExitTree()
    {
        _character?.Dispose();
        _character = null;
    }

    /// <summary>百分数展示换算（仅日志）。</summary>
    private const double PercentScale = 100d; // arch-ok: 展示换算，不是玩法数值

    /// <summary>收尾退出：打印摘要并让场景树退出。所有退出路径都走这里，
    /// 保证「为什么退的」一定在日志里留痕（否则 headless 卡住时无从判断）。
    /// </summary>
    /// <param name="reason">退出原因（写进日志）。</param>
    private void QuitNow(string reason)
    {
        GD.Print("[DungeonDebug] 退出：", reason, "（帧 ", _frameCounter, "）");
        PrintSummary();
        GetTree().Quit();
    }

    /// <summary>
    /// 命令行带 <c>--shots</c> 时按阶段截图：总览 → 挪相机 → 特写。
    /// <para>
    /// 关键点：<c>GetTexture().GetImage()</c> 拿到的是<b>上一帧已渲染</b>的画面，
    /// 所以「改相机」与「存图」必须跨帧分开——同一帧里连拍两张会得到两张一模一样的图。
    /// 这里用一个阶段机，每帧只推进一格。
    /// </para>
    /// </summary>
    private void TryCaptureScreenshots()
    {
        if (!_wantShots || _shotPhase == ShotPhase.Done)
        {
            return;
        }
        if (DisplayServer.GetName() == "headless")
        {
            // headless 用 dummy 渲染器：GetTexture().GetImage() 拿不到有效图像。
            // 明确报「不支持」并立刻结束阶段机，而不是静默什么都不做。
            _shotPhase = ShotPhase.Done;
            GD.PrintErr("[DungeonDebug] 截图需要真实渲染：当前 display-driver=headless，"
                + "不产出任何 PNG（请去掉 --headless 再跑 --shots）。");
            return;
        }
        if (_frameCounter < ShotFrame)
        {
            return;
        }

        switch (_shotPhase)
        {
            case ShotPhase.Idle:
                // 这一帧结束后总览画面才在显存里；下一帧再来取。
                _shotPhase = ShotPhase.SaveOverview;
                break;

            case ShotPhase.SaveOverview:
                // --shot-plain：只拍当前相机这一张，然后直接退出，不跑后面的特写阶段机。
                // 特写阶段机会把相机挪到别处、让角色相机接管 —— 那样拍出来的就不是玩法视角。
                if (_shotPlain)
                {
                    SaveShot(ShotOverviewFileDefault, "当前相机（简单模式）");
                    _shotPhase = ShotPhase.Done;
                    break;
                }
                SaveShot(ShotOverviewFileDefault, "全层总览");
                _heroShotFrame = _frameCounter + ShotSettleFrames;
                _shotPhase = MoveCameraForCloseup() ? ShotPhase.SaveCloseup : ShotPhase.Done;
                break;

            case ShotPhase.SaveCloseup:
                SaveShot(ShotRoomFileDefault, "单间特写 " + _closeupRoomLabel);
                // 有第一个人物时再拍一张"角色特写"：让相机跟到玩家身上，
                // 用来验收 HUD / 准心 / 角色白模 / 子弹是否真的出现在画面里。
                // ★ 必须 SnapCameraToPlayer：相机平时是指数收敛跟随的，只等几帧的话镜头还停在
                //   "单间特写"的旧构图上 —— hero_closeup 与 dungeon_overview 曾经几乎同图就是这个原因。
                if (_character is not null)
                {
                    _character.SnapCameraToPlayer();
                }
                _shotPhase = _character is not null ? ShotPhase.WaitHeroFraming : ShotPhase.Done;
                break;

            case ShotPhase.WaitHeroFraming:
                // 角色相机要在下一帧才把位置跟到位；给两帧余量，避免拍到过渡中的镜头。
                if (_frameCounter >= _heroShotFrame)
                {
                    _shotPhase = ShotPhase.SaveHero;
                }
                break;

            case ShotPhase.SaveHero:
                {
                    Camera3D? shotCam = GetViewport().GetCamera3D();
                    GD.Print("[Shot] 角色特写 帧=" + _frameCounter
                        + " 相机=" + (shotCam is null ? "NULL" : shotCam.Name.ToString())
                        + " 相机位置=" + (shotCam is null ? "-" : shotCam.GlobalPosition.ToString())
                        + " 玩家位置=" + (_character is null ? "-" : _character.PlayerWorldPosition().ToString())
                        + " HUD推送=" + (_character is null ? -1 : _character.HudSubmitCount));
                }
                SaveShot(ShotHeroFileDefault, "角色特写（HUD + 准心 + 玩家）");
                _shotPhase = ShotPhase.Done;
                break;
        }

        // 阶段机走完（无论成败）且这是本次唯一任务时直接退出，避免挂住脚本。
        if (_shotPhase == ShotPhase.Done && QuitAfterFrames <= 0)
        {
            QuitNow("截图流程结束");
        }
    }

    /// <summary>把相机挪到一间普通战斗房的俯视位置（下一帧生效，故不能同帧存图）。</summary>
    private bool MoveCameraForCloseup()
    {
        if (_result is null || _dungeonOptions is null)
        {
            return false;
        }
        Camera3D? cam = GetNodeOrNull<Camera3D>("MainCamera") ?? _camera;
        if (cam is null)
        {
            return false;
        }
        if (!TryFocusRoom(cam, out RoomPlan room))
        {
            return false;
        }
        cam.MakeCurrent();
        _closeupRoomLabel = room.Id.ToString();
        return true;
    }

    /// <summary>截图存盘。</summary>
    /// <param name="fileName">文件名。</param>
    /// <param name="label">日志标签。</param>
    private void SaveShot(string fileName, string label)
    {
        string dir = ProjectSettings.GlobalizePath(ShotOutputDirectory);
        DirAccess.MakeDirRecursiveAbsolute(dir);
        string path = dir.PathJoin(fileName);

        Image? image = GetViewport().GetTexture()?.GetImage();
        if (image is null || image.IsEmpty())
        {
            GD.PushWarning("[DungeonDebug] 截图失败（视口无图像）：" + path);
            return;
        }
        Error err = image.SavePng(path);
        if (err != Error.Ok)
        {
            GD.PushWarning("[DungeonDebug] 截图保存失败：" + path + " -> " + err);
            return;
        }
        GD.Print("[DungeonDebug] 已保存截图（", label, "）：", path, " ", image.GetWidth(), "x", image.GetHeight());
    }

    /// <summary>把相机移到某间房的俯视位置，用于特写。</summary>
    /// <param name="cam">相机。</param>
    /// <param name="room">选中的房间。</param>
    private bool TryFocusRoom(Camera3D cam, out RoomPlan room)
    {
        room = default;
        IReadOnlyList<RoomPlan> rooms = _result!.Layout.Rooms;
        if (rooms.Count == 0)
        {
            return false;
        }
        // 优先挑一间有门的普通战斗房：门洞、装饰、内容槽标记都能看到。
        RoomPlan? picked = null;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].Category == RoomCategory.Combat)
            {
                picked = rooms[i];
                break;
            }
        }
        room = picked ?? rooms[rooms.Count - 1];

        float cellSize = _dungeonOptions!.CellSizeMeters;
        float halfWidth = room.Footprint.Width * 0.5f;
        float halfDepth = room.Footprint.Depth * 0.5f;
        Vector3 center = new(
            (room.Cell.X + halfWidth) * cellSize,
            0f,
            (room.Cell.Z + halfDepth) * cellSize);
        // 融合后房间是矩形：取长边取景，保证整间都在屏内。
        float span = Math.Max(room.Footprint.Width, room.Footprint.Depth) * cellSize * RoomFocusMargin;
        cam.Projection = Camera3D.ProjectionType.Orthogonal;
        cam.Size = span;
        // 正交相机高度不影响取景，抬高只是为了让墙不被近裁剪面切掉。
        float dist = span * RoomFocusDistanceRatio;
        cam.LookAtFromPosition(center + Vector3.Up * dist, center, Vector3.Forward);
        return true;
    }

    /// <summary>
    /// 把相机摆成「一屏只看固定高度」（正交）：中房占屏 = <see cref="DungeonOptions.RoomScreenFillRatio"/>。
    /// <para>
    /// <b>为什么不再「把整层塞进屏幕」</b>（2026-11-11 改）：整层 96×96 米塞进 1600×900 时
    /// 一格只有 8 象素、中房占屏 20%，玩家既看不清方砖、也没法把人物按方砖归一。
    /// 取景算式全部在 <see cref="BoardFraming"/>，本方法只负责取注视点与屏幕纵横比。
    /// </para>
    /// </summary>
    /// <param name="bounds">整层包围盒（米）。</param>
    /// <param name="camera">相机。</param>
    /// <param name="options">可调参数。</param>
    public void FrameCamera(Aabb bounds, Camera3D camera, DungeonOptions options)
    {
        if (camera is null)
        {
            throw new ArgumentNullException(nameof(camera));
        }
        if (options is null)
        {
            throw new ArgumentNullException(nameof(options));
        }
        BoardGeometry board = options.ToBoardGeometry();
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        float aspect = viewport.Y > 0f ? viewport.X / viewport.Y : DefaultAspect;
        int side = options.MediumRoomSideCells;
        float size = BoardFraming.CameraSize(board, side, options.RoomScreenFillRatio, aspect,
            options.TileAspectIsotropic, options.CameraVisibleMetersOverride);
        Vector3 focus = _tilesFocus ?? bounds.GetCenter();
        BoardFraming.Apply(camera, focus, board, size);
        GD.Print("[取景] 注视点=" + focus + " → " + BoardFraming.Describe(board, side, camera.Size, aspect));
    }

    // ─────────────────────────────────────────────────────────────
    // 地牢 / 占位场景
    // ─────────────────────────────────────────────────────────────

    private void BuildDungeonOrPlaceholder()
    {
        _dungeonOptions = Options ?? new DungeonOptions();
        _dungeonOptions.Validate();
        _styles = RoomStyles ?? DungeonRoomStyleSet.CreateDefault();
        _styles.Rebuild();
        _startSeed = _dungeonOptions.ResolveSeed((int)(Time.GetTicksMsec() & int.MaxValue));

        ApplyEnvironment(_dungeonOptions);
        _camera = GetNodeOrNull<Camera3D>("MainCamera");
        if (_camera is null)
        {
            _camera = new Camera3D { Name = "MainCamera", Current = true };
            AddChild(_camera);
        }

        // 内容生成器要往命令缓冲里投递命令；这里先用一个**临时世界**，让「规划 + 生成」
        // 早于正式宿主世界跑完（headless 也能验证），命令在这个临时世界上 flush 掉。
        using World staging = new World();
        _provider = CreateLayoutProvider(_dungeonOptions, staging, _startSeed);
        bool ok = _provider.TryBuild(
            _dungeonOptions.ToConfig(),
            _startSeed,
            _dungeonOptions.ToRoomCategoryTable(),
            _dungeonOptions.ContentSlotCapacity,
            _dungeonOptions.DecorCapacity,
            (layout, random) => new Game.Spawn.Rooms.RoomBuildContext(
                layout, random, staging.Commands, _dungeonOptions.CellSizeMeters),
            out DungeonBuildResult result);
        staging.Commands.Flush();

        if (!ok)
        {
            BuildPlaceholderScene();
            StartupSummary = "[DungeonDebug] 无地牢占位场景（规划失败）：相机已就位。原因见上方规划器日志。";
            GD.Print(StartupSummary);
            return;
        }

        _result = result;
        _dungeonRoot = GetNodeOrNull<Node3D>("Dungeon") ?? CreateNode("Dungeon");
        _builder = new DungeonSceneBuilder(_dungeonOptions, _styles);
        bool useLandmarks = UseLandmarkModels && !IsHeadless();
        Aabb bounds = _builder.Build(_dungeonRoot, result, useLandmarks);
        _boardBounds = bounds;

        // 门的初始画法：起点房/安全房一侧的门板不落（玩家第一步要能走出去），其余按门自身默认态。
        _builder.ApplyDoorStates(result, door => !IsPlayerFacingRoom(door.Room));

        if (FrameCameraToLayer && _camera is not null)
        {
            FrameCamera(bounds, _camera, _dungeonOptions);
        }

        StartupSummary = result.Describe()
            + " | 种子=" + _startSeed.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " 格边长=" + _dungeonOptions.CellSizeMeters.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m"
            + " 包围盒=" + bounds.Size.ToString();
        GD.Print("[DungeonDebug] " + StartupSummary);
        GD.Print("[DungeonDebug] 素材：" + _builder.DescribeAssets());
        PrintBoardSelfCheck();
    }

    /// <summary>
    /// 方砖契约自检：把「中房占屏 200%」「方砖尺寸」「一张图多少砖」打成可核对的数字。
    /// <para>
    /// <b>为什么要在启动日志里打</b>：这几条都是「看起来没问题但其实错了」的典型
    /// （相机没看对地方、方砖被拉成长条、砖数与房间格数对不上），而它们都不会报错。
    /// </para>
    /// </summary>
    private void PrintBoardSelfCheck()
    {
        if (_builder is null || _camera is null || _dungeonOptions is null)
        {
            return;
        }
        BoardGeometry board = _builder.Board;
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        float aspect = viewport.Y > 0f ? viewport.X / viewport.Y : DefaultAspect;
        int side = _dungeonOptions.MediumRoomSideCells;
        Camera3D? live = GetViewport().GetCamera3D();
        float size = live is not null ? live.Size : 0f;
        float h = BoardFraming.HorizontalFill(board, side, size, aspect);
        float v = BoardFraming.VerticalFill(board, side, size);
        GD.Print("[方砖自检] " + BoardFraming.Describe(board, side, size, aspect)
            + " | 砖=" + board.TileSize.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m"
            + " 墙高=" + board.WallHeight.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "m"
            + " 塑形=" + board.ScreenShaper.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        GD.Print("[方砖自检] 相机=" + (live is null ? "NULL" : live.Name.ToString())
            + " 投影=" + (live is null ? "-" : live.Projection.ToString())
            + " 位置=" + (live is null ? "-" : live.GlobalPosition.ToString())
            + " 视口=" + viewport.X.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            + "x" + viewport.Y.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            + " 整层=" + _boardBounds.Size.ToString());
        float want = _dungeonOptions.RoomScreenFillRatio;
        if (Math.Abs(h - want) > BoardFraming.FillTolerance)
        {
            GD.PushWarning("[方砖自检] 中房横向占屏 " + (h * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                + "% 与期望 " + (want * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% 不符。"
                + " 纵向=" + (v * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%");
        }
    }

    /// <summary>视口宽高比取不到时的兜底（常见 16:9）。</summary>
    private const float DefaultAspect = 16f / 9f; // arch-ok: 兜底常量（只在不便取视口时生效），非玩法数值

    /// <summary>
    /// **没有规划器时的占位场景**：一块测试地面 + 网格状标记 + 调试文字，**不伪造任何房间数据**。
    /// 目的只是证明「相机 + 光照 + ECS 宿主」这条链是通的，等规划器交付后由正式布局替换。
    /// </summary>
    private void BuildPlaceholderScene()
    {
        _dungeonRoot = GetNodeOrNull<Node3D>("Dungeon") ?? CreateNode("Dungeon");
        float cell = _dungeonOptions!.CellSizeMeters;
        float side = cell * PlaceholderCellsPerSide;
        StandardMaterial3D floorMat = DungeonMaterialSet.CreateSurface(_dungeonOptions.PlaceholderFloorColor, _dungeonOptions.RoomEmissiveEnergy, _dungeonOptions.LightingDisabled);
        MeshInstance3D floor = new MeshInstance3D
        {
            Name = "PlaceholderFloor",
            Mesh = DungeonRoomView.CreateBoxMesh(new Vector3(side, cell * PlaceholderFloorThicknessRatio, side)),
            MaterialOverride = floorMat,
            Position = new Vector3(0f, -cell * PlaceholderFloorThicknessRatio * 0.5f, 0f),
        };
        _dungeonRoot.AddChild(floor);

        // 测试标记：每格中心一个方块，便于肉眼确认格边长与相机取景。
        StandardMaterial3D markerMat = DungeonMaterialSet.CreateSurface(_dungeonOptions.PlaceholderMarkerColor, _dungeonOptions.RoomEmissiveEnergy, _dungeonOptions.LightingDisabled);
        for (int x = 0; x < PlaceholderCellsPerSide; x++)
        {
            for (int z = 0; z < PlaceholderCellsPerSide; z++)
            {
                float size = cell * PlaceholderMarkerRatio;
                MeshInstance3D marker = new MeshInstance3D
                {
                    Name = "PlaceholderMarker" + x + "_" + z,
                    Mesh = DungeonRoomView.CreateBoxMesh(new Vector3(size, size, size)),
                    MaterialOverride = markerMat,
                    Position = new Vector3((x + 0.5f) * cell, size * 0.5f, (z + 0.5f) * cell),
                };
                _dungeonRoot.AddChild(marker);
            }
        }

        _debugLabel = new Label3D
        {
            Name = "DebugText",
            Text = "无地牢：IDungeonPlanner 未接入\n占位测试地面 " + PlaceholderCellsPerSide + "x" + PlaceholderCellsPerSide,
            Position = new Vector3(side * 0.5f, cell * PlaceholderLabelHeightRatio, side * 0.5f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = _dungeonOptions.PlaceholderLabelFontSize,
            Modulate = new Color(1f, 1f, 1f),
        };
        _dungeonRoot.AddChild(_debugLabel);

        if (FrameCameraToLayer && _camera is not null)
        {
            FrameCamera(new Aabb(Vector3.Zero, new Vector3(side, cell, side)), _camera, _dungeonOptions);
        }
    }

    private void ApplyEnvironment(DungeonOptions options)
    {
        WorldEnvironment worldEnv = GetNodeOrNull<WorldEnvironment>("WorldEnvironment") ?? CreateNode<WorldEnvironment>("WorldEnvironment");
        // 显式全名：本文件同时 using System（Exception）与 Godot，裸 Environment 会有二义性。
        Godot.Environment env = worldEnv.Environment ?? new Godot.Environment();
        env.BackgroundMode = Godot.Environment.BGMode.Color;
        env.BackgroundColor = options.VoidColor.Darkened(EnvBackgroundDarken);
        // 白盒关卡要「颜色可辨」，不要电影感：Filmic 会抬中间调，把相邻房型压成同一个亮色。
        // Linear 是无光照时的恒等映射（像素 = 材质色），所以两种模式都保留它。
        env.TonemapMode = Godot.Environment.ToneMapper.Linear;

        DirectionalLight3D? sun = GetNodeOrNull<DirectionalLight3D>("Sun");

        if (options.LightingDisabled)
        {
            // ── 无光照：只保留材质颜色 ──
            // 环境光与环境反射全部关掉且**不设颜色**：留下颜色源会让 unshaded 之外的任何材质
            // （例如关灯前就已存在的节点、或别人新建的裸材质）重新被点亮，等于光照没关干净。
            env.AmbientLightSource = Godot.Environment.AmbientSource.Disabled;
            env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
            env.AmbientLightEnergy = 0f;
            env.TonemapExposure = 1f;
            worldEnv.Environment = env;

            // 太阳节点直接从场景里删掉而不是「强度设 0」：Light3D 即使能量为 0 仍会参与
            // 阴影/环境光的收集，且节点留在树里会让人以为还有灯。
            if (sun is not null)
            {
                RemoveChild(sun);
                sun.QueueFree();
            }
            GD.Print("[光照] 已关闭：太阳与环境光全部移除，材质按原色输出（unshaded）");
            return;
        }

        env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
        env.AmbientLightColor = options.AmbientColor;
        env.AmbientLightEnergy = options.AmbientEnergy;
        worldEnv.Environment = env;

        sun ??= CreateNode<DirectionalLight3D>("Sun");
        sun.LightColor = options.SunColor;
        sun.LightEnergy = options.SunEnergy;
        sun.ShadowEnabled = true;
        sun.RotationDegrees = new Vector3(-options.SunPitchDegrees, options.CameraYawDegrees, 0f);
    }

    private bool IsPlayerFacingRoom(Game.Spawn.Rooms.RoomId room)
    {
        Game.Spawn.Rooms.DungeonLayout layout = _result!.Layout;
        if (!layout.Contains(room))
        {
            return false;
        }
        Game.Spawn.Rooms.RoomCategory category = layout[room].Category;
        return category == Game.Spawn.Rooms.RoomCategory.Start || category == Game.Spawn.Rooms.RoomCategory.Safe;
    }

    // ─────────────────────────────────────────────────────────────
    // ECS 宿主装配
    // ─────────────────────────────────────────────────────────────

    private void BuildHost()
    {
        WorldHostOptions worldOptions = WorldOptions ?? new WorldHostOptions();
        worldOptions.Validate();

        _world = new World();
        _events = new AppEvents();
        HostEventSink sink = _events;

        SystemPipeline pipeline = new SystemPipeline(_world);
        pipeline.Add(new MovementSystem(), 0);

        // LifetimeSystem 目前 OnInitialize 里用 Query<Entity, Lifetime>() —— Entity 是隐式标识不是组件，
        // 一旦进管线就会在 Initialize 阶段抛 GameEcsException，并在之后每帧抛 NullReferenceException。
        // 该文件不在宿主侧写权限内（scripts/actor/），已上报；默认不注册，
        // 需要复现时在 Inspector 勾上 IncludeLifetimeSystemSmoke 即可（不改别人的代码）。
        if (IncludeLifetimeSystemSmoke)
        {
            // selfManaged：子弹的寿命由 LifespanSystem（Lifespan 组件）独占递减，
            // 官方 Lifetime 只服务"非游戏物件"（视图壳/调试实体）。本系统对子弹完全不碰。
            // ★ 2026-11-11（ARCH §26.5）：判据从已废弃的 Game.Combat.Projectile 改为 Lifespan。
            pipeline.Add(
                new LifetimeSystem(
                    sink,
                    worldOptions.ViewPrewarm,
                    entity => _world.Has<Game.Combat.Lifespan>(entity)),
                1);
        }
        else
        {
            GD.Print("[DungeonDebug] 冒烟：已跳过 LifetimeSystem（其 Query<Entity, Lifetime> 校验失败，已上报）。");
        }

        _spawnDirector = new SpawnDirectorSystem(
            new DeterministicRandom(_startSeed),
            SpawnSettings.Create(
                SpawnSmokeBullets ? worldOptions.InitialProjectileCount : 0,
                worldOptions.SpawnRadius,
                worldOptions.SpawnHeight,
                worldOptions.ProjectileLifetimeSeconds,
                worldOptions.ProjectileSpeedMin,
                worldOptions.ProjectileSpeedMax,
                worldOptions.ProjectileScale));
        pipeline.Add(_spawnDirector, 2);
        BuildCharacterSystems(pipeline);
        pipeline.Build();

        CommandFlushSystem flush = new CommandFlushSystem(_world);

        Node3D viewsRoot = CreateNode("Views");
        _views = new ViewRegistry(viewsRoot, BuildFallbackPrefab(_dungeonOptions), worldOptions.ViewPrewarm);
        _visualBridge = new VisualBridge(_views, worldOptions.ProjectileScale);
        _transformBridge = new TransformBridge(
            _world,
            _views,
            _camera?.GlobalPosition ?? Vector3.Zero,
            worldOptions.CullingDistance,
            worldOptions.EnableInterpolation);

        // 视图租借的查询口径与 TransformBridge 保持一致（Transform3 + View）。
        _actorQuery = _world.Query<Transform3, View>();
        VisualBridge? visualBridge = IncludeVisualBridgeSmoke ? _visualBridge : null;
        TransformBridge transformBridge = _transformBridge;

        _fixed = new FixedFramePipeline(
            _world,
            pipeline,
            flush,
            dispatchEvents: DispatchEvents,
            syncViews: alpha =>
            {
                // VisualBridge.RentMissing 目前用 ForEach<Entity, View>（同 LifetimeSystem 的 bug，已上报）。
                // 关掉它时仍然推变换，保证「数据 → 节点」这条路是通的、且能出截图。
                // 先还后租：先回收「实体已死但还占着视图」的槽位，再给新实体分配，
                // 这样同一帧内死掉的实体的视图能被活着的实体复用，池子规模不随帧数上涨。
                if (visualBridge is not null)
                {
                    visualBridge.ReapDead(_world!, _actorQuery);
                }
                visualBridge?.RentMissing(_actorQuery);
                transformBridge.Push(alpha);
                visualBridge?.FlushReleases();
            },
            worldOptions.FixedHz,
            worldOptions.MaxFixedStepsPerFrame);

        if (SpawnSmokeBullets && _spawnDirector is not null)
        {
            _spawnDirector.SpawnBurst(worldOptions.InitialProjectileCount);
            _world.Commands.Flush();
            GD.Print("[DungeonDebug] 冒烟子弹 ", worldOptions.InitialProjectileCount, " 个");
        }
    }

    /// <summary>
    /// 帧末派发：把本帧攒下的事件交给订阅方。
    /// 冒烟场景目前没有订阅方，只做队列清空——保留这个方法是为了让「派发时机归宿主」这条边界不被绕过。
    /// </summary>
    private void DispatchEvents()
    {
        _events!.Dispatch(_ =>
        {
            // 需要联动视图/音效时在这里按事件类型驱动（单向：事件 → 表现）。
        });
    }

    /// <summary>
    /// 装配角色相关的系统族 —— 现在整块交给 <see cref="CharacterSession"/>。
    /// <para>
    /// <b>为什么搬走</b>：之前这里手写「意图 → 装配 → 技能」三个 <c>pipeline.Add</c>，
    /// 而移动 / 瞄准 / 射击 / 视图 / HUD 一件都没有，玩家角色因此从来没有真正出生过。
    /// 第一个人物把这些全部收进 <see cref="CharacterSession"/>：它是组合根，
    /// 按变体的模块集合决定拼哪些系统，本场景只负责"造一个会话、每帧推一下"。
    /// </para>
    /// </summary>
    private void BuildCharacterSystems(SystemPipeline pipeline)
    {
        // 内容：**运行期唯一内容入口** = data/generated/*.json（ARCHITECTURE §4.10）。
        // 不再用 CharacterContentSet.BuildBuiltinV1()（那份内置副本已降级为「测试用兜底 + 对照尺」，
        // 红线 11：两套内容来源并存即违规，由 GeneratedContentTests.BuildBuiltinV1_IsOnlyCalledFromTests 钉住）。
        // 缺文件 / 版本不符会抛 ContentLoadException（中文 + 怎么生成），场景直接起不来 —— 宁可开不了，
        // 也不要拿空内容集跑出一个「人不会动、枪不出弹」的假场景（红线 15）。
        _characters = CharacterContentSet.BuildFromGeneratedFiles();
        GD.Print("[DungeonDebug] ", GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory()).Describe());
        _actorDefinitions = _characters.Definitions;
        _actorSpawnQueue = new ActorSpawnQueue();

        // 输入：宿主是唯一允许碰引擎输入的地方（J4）。
        _playerInput = new PlayerInputIntentSource();

        if (!SpawnTestHero)
        {
            GD.Print("[DungeonDebug] 未生成测试人物（SpawnTestHero=false）。");
            return;
        }

        string variantId = ResolveHeroVariant();
        System.Numerics.Vector3 spawn = ResolveHeroSpawnPoint();
        GameViewOptions viewOptions = ViewOptions ?? new GameViewOptions();
        // 光照开关是**场景级**裁定：地牢关灯时必须把人物/准星一起关，否则人物被点亮、场景是平色，
        // 画面会自相矛盾。这里统一以地牢选项为准下发，ViewOptions 上那一份只是它自己的默认值。
        viewOptions.LightingDisabled = _dungeonOptions?.LightingDisabled ?? viewOptions.LightingDisabled;

        // ★ 2026-11-11：combat 内容源是 CharacterSession 的硬依赖（射击技能的武器数值、子弹推进都靠它）。
        //   以前这里没传，会话构造直接抛「必须注入 combat 内容源」；但那条异常排在变体解析之后，
        //   所以实际看到的是「找不到变体 test_hero」—— 两个断点叠在一起，修好一个才露出下一个。
        //   现在按训练房（TrainingRoomScene）的同一入口取：CombatContentTable.Build()。
        CombatContentTable combatContent = CombatContentTable.Build();

        _character = new CharacterSession(
            this,
            _world!,
            pipeline,
            _characters,
            variantId,
            spawn,
            _camera,
            WorldOptions,
            viewOptions,
            combatContent: combatContent.Set);

        if (_cameraProbeWanted && _camera is not null)
        {
            _cameraProbe = new CameraFollowSelfCheck(_character, _camera);
            GD.Print("[camera-probe] 已装载相机跟随自检");
        }
    }

    /// <summary>解析要生成的变体 id：命令行 <c>--hero-variant=</c> 优先，其次 Inspector。</summary>
    private string ResolveHeroVariant()
    {
        string? variantId = FindDebugArgValue(HeroVariantArgPrefix);
        if (!string.IsNullOrEmpty(variantId))
        {
            return variantId;
        }
        return HeroVariantId;
    }

    /// <summary>解析出生点：优先起始房间中心，没有布局时退回原点。</summary>
    private System.Numerics.Vector3 ResolveHeroSpawnPoint()
    {
        if (_result is null || _dungeonOptions is null)
        {
            return System.Numerics.Vector3.Zero;
        }

        IReadOnlyList<RoomPlan> rooms = _result.Layout.Rooms;
        float cellSize = _dungeonOptions.CellSizeMeters;
        // 优先 Start 房；没有 Start 时退回 Safe；两者都没有就用第一间房（真正的地牢总会有一间起点房）。
        RoomPlan? picked = null;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].Category == RoomCategory.Start)
            {
                picked = rooms[i];
                break;
            }
        }
        if (picked is null)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i].Category == RoomCategory.Safe)
                {
                    picked = rooms[i];
                    break;
                }
            }
        }
        if (picked is null)
        {
            picked = rooms[0];
        }

        // 与 TryFocusRoom 同一口径：格子坐标 × 格距 + 半个占地面积 = 房间中心。
        RoomPlan room = picked.Value;
        return new System.Numerics.Vector3(
            (room.Cell.X + (room.Footprint.Width * HalfSpan)) * cellSize,
            0f,
            (room.Cell.Z + (room.Footprint.Depth * HalfSpan)) * cellSize);
    }

    /// <summary>半格换算（房间中心用）。</summary>
    private const float HalfSpan = 0.5f; // arch-ok: 几何换算系数，不是玩法数值

    /// <summary>
    /// 生成一个角色实体（宿主侧入口：波次、房间编排、玩家出生都走这里）。
    /// <para>只入队，不立即创建 —— 结构变更统一在管线里发生，避免"在遍历中改世界"这类内核禁忌。</para>
    /// </summary>
    public bool SpawnCharacter(string definitionId, Vector3 at, TeamId? teamOverride = null)
    {
        if (_actorDefinitions is null || _actorSpawnQueue is null)
        {
            GD.PushError("[DungeonDebug] 角色系统未初始化，无法生成 ", definitionId);
            return false;
        }

        int slot = _actorDefinitions.SlotOf(definitionId);
        if (slot < 0)
        {
            GD.PushError("[DungeonDebug] 未注册的角色定义：", definitionId);
            return false;
        }

        _actorSpawnQueue.Enqueue(
            teamOverride.HasValue
                ? new ActorSpawnRequest(slot, new System.Numerics.Vector3(at.X, at.Y, at.Z), teamOverride.Value)
                : new ActorSpawnRequest(slot, new System.Numerics.Vector3(at.X, at.Y, at.Z)));
        return true;
    }

    /// <summary>降级子弹预制体：正式素材接入前，用一个自发光方块占位。</summary>
    /// <param name="options">地牢选项（提供占位颜色与自发光强度）；null 时退回新建的默认值。</param>
    private static PackedScene BuildFallbackPrefab(DungeonOptions? options)
    {
        DungeonOptions resolved = options ?? new DungeonOptions();
        MeshInstance3D mesh = new MeshInstance3D
        {
            Name = "Bullet",
            Mesh = DungeonRoomView.CreateBoxMesh(Vector3.One),
            MaterialOverride = DungeonMaterialSet.CreateSurface(resolved.SmokeBulletColor, resolved.SmokeBulletEmissive, resolved.LightingDisabled),
        };
        PackedScene scene = new PackedScene();
        Error err = scene.Pack(mesh);
        // ★ 与 CharacterSession.BuildViewShellPrefab 同一个坑：Pack 是复制，不是收养。
        //   不 Free 模板 = 每次进场泄漏一个 MeshInstance3D（连带它的 BoxMesh 与材质），
        //   退出时报 "RID allocations ... leaked at exit"。
        mesh.Free();
        if (err != Error.Ok)
        {
            throw new InvalidOperationException("冒烟子弹预制体打包失败：" + err);
        }
        return scene;
    }

    private void PrintSummary()
    {
        if (_world is null)
        {
            return;
        }
        GD.Print("[DungeonDebug] 退出：帧=", _frameCounter,
            " tick=", _fixed?.TickIndex ?? 0,
            " 实体=", _world.EntityCount,
            " 视图在用=", _views?.InUseCount ?? 0,
            " 视图租/还=", _views?.RentCount ?? 0, "/", _views?.ReturnCount ?? 0,
            " 死视图回收=", _visualBridge?.LastReapedCount ?? 0,
            " 实例化次数=", _views?.InstantiateCount ?? 0);
    }

    private Node3D CreateNode(string name)
    {
        Node3D node = new Node3D { Name = name };
        AddChild(node);
        return node;
    }

    private T CreateNode<T>(string name) where T : Node, new()
    {
        T node = new T { Name = name };
        AddChild(node);
        return node;
    }

    private static bool IsHeadless() => DisplayServer.GetName().Contains("headless", StringComparison.OrdinalIgnoreCase);

    // ─────────────────────────────────────────────────────────────
    // 装配点（队友交付后改这里）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 构造布局提供者：**这里是唯一把各层实现装配到一起的地方**。
    /// <para>
    /// 装配的都是「接口 + 注入」：规划器只认 <see cref="IDungeonPlanner"/>，生成器只认
    /// <see cref="IRoomContentSpawner"/>。换实现（换算法、换数据表）只改这个方法，其余代码不动（规则7）。
    /// </para>
    /// <para>
    /// 所有数值都从 <see cref="DungeonOptions"/> 来：格数、半径、生命、表现槽位……代码里只有「装配」没有「数值」。
    /// </para>
    /// </summary>
    /// <param name="options">地牢选项。</param>
    /// <param name="world">生成器要写入的 ECS 世界（只经由 <c>IRoomBuildContext.Commands</c> 投递命令）。</param>
    /// <param name="seed">本局种子（各子系统从这里 Fork 自己的子流）。</param>
    private static DungeonLayoutProvider CreateLayoutProvider(DungeonOptions options, World world, int seed)
    {
        // 每个子系统一条独立随机子流（同 seed 同结果，且互不干扰：改一个系统不会推后另一个的序列）。
        DeterministicRandom root = new DeterministicRandom(seed);

        // 房型表：配了 .tres 就用数据，没配就用规划器自带的默认拓扑（它自己会校验 Start/Boss 是否存在）。
        RoomCategoryTable categories = options.ToRoomCategoryTable() ?? PointRoomDungeonPlanner.DefaultCategories();

        return new DungeonLayoutProvider(
            planner: new PointRoomDungeonPlanner(root.Fork(PlannerStreamSalt), categories, options.PlannerMaxAttempts),
            contentPlanner: new GridContentPlanner(root.Fork(ContentStreamSalt), options.ToRoomContentConfig()),
            contentSpawners: new IRoomContentSpawner[]
            {
                new DefaultRoomContentSpawner(world, options.ToContentSpawnConfig()),
            },
            decorLayout: null);
    }

    // ─────────────────────────────────────────────────────────────
    // 结构性常量（相机 / 占位场景；不是玩法数值）
    // ─────────────────────────────────────────────────────────────

    /// <summary>每多少帧打印一次摘要。</summary>
    private const int StatsEveryFrames = 60; // arch-ok: 诊断打印频率（不影响玩法）

    /// <summary>启用截图的命令行开关（<c>-- --shots</c> 的形式传给用户参数）。</summary>
    private const string ShotArgName = "--shots";

    /// <summary>命令行参数：只拍当前相机一张（配合 --shots）。</summary>
    private const string ShotPlainArgName = "--shot-plain";

    /// <summary>命令行参数：生成冒烟子弹（默认关闭，见 <see cref="SpawnSmokeBullets"/>）。</summary>
    private const string SmokeBulletsArgName = "--smoke-bullets";

    /// <summary>截图阶段机：每帧只推进一格，保证「改相机」与「存图」跨帧生效。</summary>
    /// <summary>角色特写的取图帧（本次总览存图后的 N 帧）。</summary>
    private int _heroShotFrame;

    /// <summary>镜头切换后等几帧再存图（相机跟随与渲染稳定都需要帧）。</summary>
    private const int ShotSettleFrames = 3; // arch-ok: 时序常量，非玩法数值

    private enum ShotPhase
    {
        /// <summary>还没开始。</summary>
        Idle,

        /// <summary>下一帧存全层总览（确保总览已渲染完成）。</summary>
        SaveOverview,

        /// <summary>下一帧存单间特写（相机已挪好并渲染完成）。</summary>
        SaveCloseup,

        /// <summary>等角色相机跟到位（有第一个人物时才走这一步）。</summary>
        WaitHeroFraming,

        /// <summary>存角色特写（HUD + 准心 + 玩家白模 + 子弹）。</summary>
        SaveHero,

        /// <summary>结束。</summary>
        Done,
    }

    /// <summary>第几帧开始截图（先让相机与光照稳定一帧）。</summary>
    /// <summary>角色特写文件名。</summary>
    private const string ShotHeroFileDefault = "hero_closeup.png";

    private const int ShotFrame = 12; // arch-ok: 时序常量（等待渲染稳定的帧数），非玩法数值

    /// <summary>单间特写取景相对房间跨度的放大系数（&gt; 1 留边距）。</summary>
    private const float RoomFocusMargin = 1.25f; // arch-ok: 相机取景系数

    /// <summary>单间特写相机高度 / 取景跨度。</summary>
    private const float RoomFocusDistanceRatio = 1.2f; // arch-ok: 相机取景系数

    /// <summary>毫秒 / 秒。</summary>
    private const double MsPerSecond = 1000.0; // arch-ok: 毫秒→秒单位换算（量纲常数）

    /// <summary>相机远裁剪面 / 取景距离。</summary>
    private const float FarPlaneRatio = 4f; // arch-ok: 相机参数（远裁剪面倍数）

    /// <summary>相机远裁剪面下限（米）。</summary>
    private const float FarPlaneMinMeters = 200f; // arch-ok: 相机参数（远裁剪面下限）

    /// <summary>相机近裁剪面（米）。</summary>
    private const float NearPlaneMeters = 0.1f; // arch-ok: 相机参数（近裁剪面）

    /// <summary>透视取景时 sin(pitch) 的下限（避免贴近正俯视时距离算成极大）。</summary>
    private const float PerspectiveTiltFloor = 0.2f; // arch-ok: 相机取景数值安全阈值

    /// <summary>透视模式按包围盒高度补偿的距离系数。</summary>
    private const float PerspectiveHeightCompensation = 1.5f; // arch-ok: 相机取景补偿系数

    /// <summary>正交相机的可见高度 = 半径 × 该系数（半径是中心到最远角，直径 = 2 倍半径）。</summary>
    private const float OrthographicDiameterFactor = 2f; // arch-ok: 相机取景几何推导（直径=2×半径），非玩法数值

    /// <summary>正交相机可见尺寸下限（米）：防止空场景时 Size 取到 0 导致什么都看不见。</summary>
    private const float OrthographicSizeMinMeters = 1f; // arch-ok: 相机参数安全下限，非玩法数值

    /// <summary>占位测试地面的边长（格）。</summary>
    private const int PlaceholderCellsPerSide = 2; // arch-ok: 占位场景尺寸（无地牢时的测试地面，不是玩法数值）

    /// <summary>占位地面厚度 / 格边长。</summary>
    private const float PlaceholderFloorThicknessRatio = 0.03f; // arch-ok: 几何比例常量（占位地面厚度）

    /// <summary>占位标记尺寸 / 格边长。</summary>
    private const float PlaceholderMarkerRatio = 0.2f; // arch-ok: 几何比例常量（占位标记尺寸）

    /// <summary>占位文字高度 / 格边长。</summary>
    private const float PlaceholderLabelHeightRatio = 0.3f; // arch-ok: 几何比例常量（占位文字高度）

    /// <summary>背景色压暗系数（让地面比天空亮，俯视时房间轮廓更清楚）。</summary>
    private const float EnvBackgroundDarken = 0.25f; // arch-ok: 表现参数（背景色压暗系数）

    /// <summary>
    /// 布局规划器的随机子流盐。
    /// 让「布局」与「内容」用两条互不干扰的随机流：调整内容参数不会让布局整体错位
    /// （否则同 seed 回放会失效，截图/回归都没法比对）。
    /// </summary>
    private const int PlannerStreamSalt = 0x4C41; // arch-ok: 随机子流盐（名字即契约），非玩法数值

    /// <summary>内容规划器的随机子流盐。</summary>
    private const int ContentStreamSalt = 0x434F; // arch-ok: 随机子流盐，非玩法数值
}

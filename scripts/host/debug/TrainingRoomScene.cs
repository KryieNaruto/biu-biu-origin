﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿﻿using System;
using Godot;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Animation;
using Game.Core.Skills;
using Game.Core.Ecs;
using Game.Core.Feedback;
using Game.Data;
using Game.Data.Content;
using Game.Host;
using Game.Host.Presentation;
using Game.UI;

namespace Game.Host.Debug;

/// <summary>
/// **训练房**：一间灰色房间（四面有墙、地板是棋盘格）+ 一个可操作人物 + 一个站着不动的假人；人物带 HUD。
/// <para>
/// <b>为什么单独一个场景</b>：地牢调试场景要跑整套「布局 → 栅格化 → 物件 → 视图」，一次 12×28 图、
/// 四类物件全上，想安静地看一个人的前后左右、验证移动手感和子弹方向时，满屏都是干扰。
/// 这里只保留最小的一片场地，<b>没有随机、没有生成、每次打开都是同一张图</b>。
/// </para>
/// <para>
/// <b>边界</b>：本类只做「摆场地 + 摆两个东西」，<b>不碰</b> ECS 内核、不碰地牢生成。
/// 人物整块交给 <see cref="CharacterSession"/>（它自己管意图/技能/视图/HUD），
/// 这里 0 行玩法逻辑——所以调移动速度、伤害、血量仍然是改表，不是改这里。
/// </para>
/// <para>
/// <b>假人是真角色</b>（2026-11-11 起）：它和玩家走同一条出生路径 —— 先在内容集里登记一行
/// 「测试假人」变体（<see cref="RegisterDummyVariant"/>），再往<b>玩家所在的那个世界</b>的装配队列
/// 里塞一个生成请求（<see cref="CharacterSession.EnqueueSpawn"/>），阵营覆盖成 <see cref="TeamId.Enemy"/>。
/// 宿主从不直接 <c>World.Create</c>（J5），也不拼第二条管线。
/// </para>
/// <para>
/// <b>白模</b>：两个角色都用占位白模渲染（外观包 <c>ModelPath</c> 为空 → 几何体），
/// <b>不引用任何 <c>.glb</c></b>。子弹同样走 ECS 视图池的白模。
/// </para>
/// </summary>
public partial class TrainingRoomScene : Node3D
{
	// ─────────────────────────────────────────────────────────────
	// 可在 Inspector 里覆盖的表现参数（都不是玩法数值）
	// ─────────────────────────────────────────────────────────────

	/// <summary>地面根节点名（重建时整棵子树换掉）。</summary>
	public const string GroundRootName = "Ground";

	/// <summary>相机退距相对房间边长的比例。</summary>
	private const float CameraBackFactor = 1.1f; // arch-ok: 表现参数（相机退距比例），非玩法数值

	/// <summary>相机高度相对房间边长的比例。</summary>
	private const float CameraHeightFactor = 1.6f; // arch-ok: 表现参数（相机高度比例），非玩法数值

	/// <summary>材质粗糙度（房间统一哑光，避免高光把灰阶打出斑点）。</summary>
	private const float SurfaceRoughness = 0.9f; // arch-ok: 表现参数（材质粗糙度），非玩法数值

	/// <summary>房间四面墙的数量（自检用）。</summary>
	private const int WallCount = 4; // arch-ok: 结构计数（四面墙），自检断言用，非玩法数值

	/// <summary>
	/// 假人变体 id。它是 <c>CharacterContentSet</c> 里的一行——真正的数值（血/甲/速度）在表里，
	/// 这里只是「选哪一行」，与 <see cref="HeroVariantId"/> 同性质。
	/// </summary>
	public const string DummyVariantId = "test_dummy";

	/// <summary>假人的外观包 id（灰色白模，与玩家的蓝色胶囊一眼区分）。</summary>
	public const string DummyVisualPackId = "dummy_gray";

	/// <summary>训练假人的血量夹具值（打得久，方便看连续伤害飘字/受击反馈；不是玩法数值）。</summary>
	private const float DummyMaxHealth = 100000f; // arch-ok: 训练假人调试夹具参数（debug fixture），不是玩法数值

	private const float DummyKnockbackResistance = 0.75f; // arch-ok: 训练假人调试夹具参数（debug fixture），留出可见但不夸张的击退

	/// <summary>挂在本会话视图池里的角色数（玩家 + 假人）：自检判定「两个都分到视图」用。</summary>
	private const int ActorCount = 2; // arch-ok: 结构计数（玩家+假人），自检断言用，非玩法数值

	/// <summary>房间边长（格）。</summary>
	[Export]
	public int RoomCells { get; set; } = 8; // arch-ok: 场景布局参数（格数），由 Inspector 覆盖

	/// <summary>单格边长（米）。</summary>
	[Export]
	public float CellMeters { get; set; } = 1f; // arch-ok: 场景布局参数（格边长），由 Inspector 覆盖

	/// <summary>墙高（米）。棋盘格地板是平的，墙要够高才像「房间」而不是围栏。</summary>
	[Export]
	public float WallHeightMeters { get; set; } = 2.4f; // arch-ok: 表现参数（墙高），由 Inspector 覆盖

	/// <summary>墙厚（米）。</summary>
	[Export]
	public float WallThickness { get; set; } = 0.2f; // arch-ok: 表现参数（墙厚），由 Inspector 覆盖

	/// <summary>地板亮度（0..1）。整个房间是灰的，用它整体调亮/调暗。</summary>
	[Export]
	public float FloorLightness { get; set; } = 0.62f; // arch-ok: 表现参数（灰阶明度），由 Inspector 覆盖

	/// <summary>深色格相对浅色格的明暗系数。</summary>
	[Export]
	public float CheckerShade { get; set; } = 0.72f; // arch-ok: 表现参数（棋盘格明暗系数），由 Inspector 覆盖

	/// <summary>墙色明度（0..1）。比地板暗一点，房间才立得起来。</summary>
	[Export]
	public float WallLightness { get; set; } = 0.34f; // arch-ok: 表现参数（灰阶明度），由 Inspector 覆盖

	/// <summary>人物变体 id（<c>test_hero</c> / <c>test_hero_tank</c> / …）。</summary>
	[Export]
	public string HeroVariantId { get; set; } = CharacterContentSet.HeroDefaultVariantId;

	/// <summary>假人站在房间里距中心多远（格）。</summary>
	[Export]
	public float DummyOffsetCells { get; set; } = 2f; // arch-ok: 场景布局参数（站位偏移），由 Inspector 覆盖

	/// <summary>是否生成 HUD（复用 <c>CharacterSession</c> 的 <c>HeroHudPanel</c> + <c>CharacterHudDrawer</c>）。</summary>
	[Export]
	public bool EnableHud { get; set; } = true;

	/// <summary>是否显示常驻 debug 面板（FPS / 摄像机角度 / 开火统计 / git 提交）。</summary>
	[Export]
	public bool ShowDebugPanel { get; set; } = true;

	/// <summary>
	/// 是否启用会话自带的俯视跟随相机（游戏机位）。默认 false：训练房这类「相机由场景自己摆」的场景
	/// 保持原行为；子类要接轨游戏时覆写成 true，<see cref="CharacterSession"/> 的 TopDownCameraRig 接管相机。
	/// </summary>
	protected virtual bool EnableFollowCamera => false;

	/// <summary>
	/// 走查是否要求「靶子原地不动 + 子弹打到靶子附近」。
	/// <para>
	/// 训练房的靶是固定假人，这两条可判定；灰盒场的靶是会跑的怪物（AI 接管），
	/// 它们本来就该动、也该躲开子弹 —— 对它们判「不动 / 挨打」等于把正确行为记成失败。
	/// </para>
	/// </summary>
	protected virtual bool WalkRequiresDummyChecks => true;

	/// <summary>是否自检并打印报告（无头环境下唯一的验收证据）。</summary>
	[Export]
	public bool ReportSelfCheck { get; set; } = true;

	// ─────────────────────────────────────────────────────────────
	// 运行时状态
	// ─────────────────────────────────────────────────────────────

	private World? _world;
	private CharacterSession? _character;

	/// <summary>帧末事件队列（与人物会话共用；供表现层订阅）。</summary>
	private AppEvents? _events;
	private Camera3D? _camera;
	private DebugOverlayPanel? _debugPanel;

	/// <summary>怪物头顶调试 HUD（仅在 <see cref="ShowDebugPanel"/> 打开时创建）。</summary>
	private MobDebugHud? _mobHud;

	/// <summary>相机跟随自检（--camera-probe；仅启用跟随相机的场景装载）。</summary>
	private CameraFollowSelfCheck? _cameraProbe;

	/// <summary>自由漫游相机开关控制器（相机或会话缺失时为 null）。</summary>
	private DebugFreeCameraController? _freeCameraController;

	/// <summary>当前检出的 git 短提交号（创建面板时解析一次，供面板与自检对照版本）。</summary>
	private string _gitCommit = "unknown";
	private Entity _dummy = Entity.None;

	/// <summary>启动时的相机设置（0 键重置目标；没有跟随相机时保持默认值）。</summary>
	private CameraRigSettings _initialCameraSettings;

	/// <summary>--click-probe：左键开火链路诊断（只读探针，不改玩法）。</summary>
	private bool _clickProbeRequested;
	private int _clickProbeFrames;
	private int _clickProbeMaxPlayerBullets;
	private bool _clickProbeFireRequestedSeen;

	/// <summary>--hit-flash-probe：把准星强制指向最近的敌人并按住左键，验证「命中 → 闪白可见」。</summary>
	private bool _hitFlashProbeRequested;
	private int _hitFlashProbeFrames;
	private int _hitFlashProbeMaxFlashViews;

	/// <summary>受击探针期间假人的累计位移下限（米）：确认击退真的发生了。</summary>
	private const float HitFlashProbeMinDriftMeters = 0.01f; // arch-ok: 探针阈值（确认击退真的发生），不是玩法数值

	/// <summary>受击探针期间假人的累计位移上限（米）：击退不得夸张到把假人推飞。</summary>
	private const float HitFlashProbeMaxDriftMeters = 2f; // arch-ok: 探针阈值（击退不得夸张），不是玩法数值

	/// <summary>90 帧（固定 1/60 步长 = 1.5 秒）内至少应有 8 发命中（手枪 0.12s 间隔 ≈ 12 发）。</summary>
	private const int HitFlashProbeMinHits = 8; // arch-ok: 探针断言阈值（debug fixture），不是玩法数值
	/// <summary>
	/// 受击探针首帧记下的假人位置。除累计位移外，还用来算「位移是否远离玩家」——
	/// 这条断言专门防「击退方向翻成拉向玩家」（单帧子弹越过目标中心的历史缺陷）。
	/// </summary>
	private System.Numerics.Vector3 _hitFlashProbeStartPosition;
	private Entity _hitFlashProbeTarget = Entity.None;

	/// <summary>--weapon-chain-probe：真实开火，验证「持枪模型 → 子弹模型 → 命中伤害」整条链。</summary>
	private bool _weaponChainProbeRequested;
	private int _weaponChainProbeFrames;
	private Entity _weaponChainProbeTarget = Entity.None;
	private int _weaponChainProbeMaxProjectileModels;

	/// <summary>--aim-ray-probe：相机射线命中空中目标 → 三维弹道命中 → 掉血；再验证地面弹道平飞。</summary>
	private bool _aimRayProbeRequested;
	/// <summary>--sky-dummy / --aim-ray-probe：额外生成一个离地假人，供人验与探针使用。</summary>
	private bool _skyDummyRequested;
	private int _aimRayProbeFrames;
	private int _aimRayProbePhase;
	private int _aimRayProbePhaseFrames;
	private Entity _aimRayProbeSky = Entity.None;
	private Entity _aimRayProbeGround = Entity.None;
	private float _aimRayProbeSkyHpStart;
	private float _aimRayProbeGroundHpStart;
	private float _aimRayProbeMaxBulletY;

	private const float SkyDummyHeightMeters = 3f; // arch-ok: debug fixture 布局参数（高空假人离地高度）
	private const float SkyDummySideMeters = 5f;   // arch-ok: debug fixture 布局参数（避开地面假人弹道）
	private const float SkyDummyAheadMeters = 4f;  // arch-ok: debug fixture 布局参数
	private const int AimRayProbeWarmupFrames = 30;   // arch-ok: 探针时序
	private const int AimRayProbeSampleFrames = 60;   // arch-ok: 探针时序
	private const float AimRayProbeMaxDistance = 200f; // arch-ok: 探针射线长度
	private const float AimRayProbeGroundBulletMaxY = 2f; // arch-ok: 探针断言阈值（地面弹道不得抬头）
	private const float AimRayProbeUpwardLaunchY = 0.25f; // arch-ok: 探针断言阈值（区分空中/地面弹道）

	/// <summary>--feedback-probe：命中后顿帧/震屏/特效/闪白四个表现环节同时成立，且特效到期后归零。</summary>
	private bool _feedbackProbeRequested;
	private int _feedbackProbeFrames;
	private float _feedbackProbeElapsed;
	private bool _feedbackProbeHitStopSeen;
	private bool _feedbackProbeShakeSeen;
	private float _feedbackProbeMinTimeScale = 1f;
	private int _feedbackProbeMaxLiveEffects;
	private int _feedbackProbeFlashViews;
	private bool _feedbackProbeFireStopped;

	/// <summary>--anim-probe：移动阶段强制前进、开火阶段按住左键，逐帧采样动画状态计数并核对引擎片段真的被播。</summary>
	private bool _animProbeRequested;
	private int _animProbeFrames;
	private float _animProbeElapsed;
	private int _animProbeMaxIdle;
	private int _animProbeMaxWalk;
	private int _animProbeMaxRun;
	private int _animProbeMaxAttack;
	private int _animProbeMaxHurt;
	private int _animProbeMaxDead;
	private ActorAnimState _animProbePlayerState = ActorAnimState.Idle;

	/// <summary>--anim-probe：玩家在移动阶段是否真的播到了 Run 映射片段。</summary>
	private bool _animProbeRunClipSeen;
	/// <summary>--anim-probe：玩家在开火阶段是否真的播到了 Attack 映射片段。</summary>
	private bool _animProbeAttackClipSeen;
	/// <summary>--anim-probe：本帧读到的玩家引擎片段名（诊断打印用）。</summary>
	private string? _animProbeLastClip;

	/// <summary>--monster-anim-probe：等四只怪出生后，断言每个怪物条目解析到片段且真的播了 Attack 片段。</summary>
	private bool _monsterAnimProbeRequested;
	private int _monsterAnimProbeFrames;
	private bool _monsterAnimProbeAttackSeen;
	private bool _monsterAnimProbeMoveSeen;
	private int _monsterAnimProbeMappedOkMax;
	private readonly System.Collections.Generic.List<Entity> _monsterAnimProbeMonsters = new();
	private const int MonsterAnimProbeExpectedMonsters = 4;   // arch-ok: 结构计数（灰盒四怪）
	private const int MonsterAnimProbeWarmupFrames = 45;      // arch-ok: 探针时序
	private const int MonsterAnimProbeSampleFrames = 180;     // arch-ok: 探针时序
	private const int MonsterAnimProbeMaxWaitFrames = 120;    // arch-ok: 探针时序

	/// <summary>--monster-combat-probe：怪物武器契约 → 开火 → 伤害（双向）的端到端探针。</summary>
	private bool _monsterCombatProbeRequested;
	private int _monsterCombatProbeFrames;
	private bool _monsterCombatArmed;
	private bool _monsterCombatSubscribed;
	private Game.Core.Events.EventBus.SubscriptionToken _monsterCombatToken;
	private readonly System.Collections.Generic.List<Entity> _monsterCombatMonsters = new();
	private readonly System.Collections.Generic.HashSet<Entity> _monsterCombatSeenShots = new();
	private readonly System.Collections.Generic.HashSet<Entity> _monsterCombatRangedShooters = new();
	private readonly System.Collections.Generic.Dictionary<Entity, float> _monsterCombatLastRaw = new();
	private readonly System.Collections.Generic.Dictionary<Entity, bool> _monsterCombatLastCrit = new();
	private readonly System.Collections.Generic.Dictionary<Entity, float> _monsterCombatLastCritMul = new();
	private Entity _monsterCombatPlayer = Entity.None;
	private int _monsterCombatEnemyShots;
	private int _monsterCombatDamageEvents;
	private int _monsterCombatDamageMatched;
	private float _monsterCombatRatioMin = float.MaxValue;
	private float _monsterCombatRatioMax = float.MinValue;
	private float _monsterCombatDamageSum;
	private float _monsterCombatPlayerHpStart;
	private float _monsterCombatMonsterHpStart;
	private int _monsterCombatMonsterHits;
	private const int MonsterCombatProbeExpectedMonsters = 4; // arch-ok: 结构计数（灰盒四怪）
	private const int MonsterCombatProbeWarmupFrames = 45;    // arch-ok: 探针时序
	private const int MonsterCombatProbeSampleFrames = 300;   // arch-ok: 探针时序
	private const int MonsterCombatProbeMaxWaitFrames = 120;  // arch-ok: 探针时序
	private int _monsterCombatArmedCount;
	private int _monsterCombatWeaponViews;

	/// <summary>--ghost-probe：验证「死弹回收 + 首帧位置正确」（弹道残影回归探针）。</summary>
	private bool _ghostProbeRequested;
	private int _ghostProbeFrames;
	private float _ghostSpawnOffset = -1f;

	/// <summary>--smooth-probe：以 144Hz 假渲染步长验证插值平滑度（不许出现"冻一帧再跳两格"）。</summary>
	private bool _smoothProbeRequested;
	private int _smoothProbeFrames;
	private Game.Core.Ecs.Entity _smoothProbeEntity = Game.Core.Ecs.Entity.None;
	private Godot.Vector3 _smoothProbeLastPos;
	private bool _smoothProbeHasLast;
	private float _smoothProbeMinStep = float.MaxValue;
	private float _smoothProbeMaxStep;
	private float _smoothProbeSumStep;
	private int _smoothProbeStrides;

	/// <summary>--skill-probe：真实按键 → 技能/冲刺 → HUD 冷却计时器（Excel 联动）回归探针。</summary>
	private bool _skillProbeRequested;
	private int _skillProbeFrames;
	private System.Numerics.Vector3 _skillProbeStartPos;
	private bool _skillProbeDashSeen;
	private float _skillProbeDashMoved;
	private float _skillProbeSlot1Remain;
	private float _skillProbeSlot3Remain;
	private float _skillProbeSlot4Remain;
	private System.Numerics.Vector3 _skillProbeStartPos2;
	private float _skillProbeDashMoved2;
	private float _skillProbeSlot4Remain2;
	private bool _skillProbeRSignatureRejected;
	private float _skillProbeManaAfterDash;
	private float _skillProbeManaBeforeSecondDash;
	private float _skillProbeSlot5Remain;
	private string _skillProbeWeaponBefore = "-";
	private string _skillProbeWeaponAfter = "-";

	/// <summary>近战挥击占位面片（场景根下的表现节点）。</summary>
	private MeleeSwingFx? _meleeFx;

	/// <summary>--melee-probe：Q 切到大棒 → 左键 → 断言怪物真的掉血且挥击面片画过。</summary>
	private bool _meleeProbeRequested;
	private int _meleeProbeFrames;
	private bool _meleeProbeInit;
	private int _meleeProbePhase;
	private Entity _meleeProbeEnemy = Entity.None;
	private float _meleeProbeHpBefore;
	private int _meleeProbeSwingBefore;
	private int _meleeProbeNextQFrame;
	private int _meleeProbeReleaseFrame = -1;
	private bool _meleeProbeQHeld;
	private int _meleeProbeQAttempts;
	private int _meleeProbeAttackStartFrame;

	/// <summary>--model-probe：等角色/怪物出生后，读回「真实模型视图数 / 武器模型视图数 / 白模回退数」。</summary>
	private bool _modelProbeRequested;
	private int _modelProbeFrames;

	/// <summary>表现参数：只建一份，会话与伤害飘字层共用（改 .tres / Inspector 两边同时生效）。</summary>
	private GameViewOptions? _viewOptions;

	/// <summary>伤害飘字层：玩法表现，不受 <see cref="ShowDebugPanel"/> 影响。</summary>
	private DamageNumberLayer? _damageNumbers;

	/// <summary>命中体积调试视图：角色亮绿胶囊、子弹橙红小球，穿透模型常驻最前；G 键切换。</summary>
	private HurtboxDebugView? _hurtboxDebug;

	/// <summary>--hurtbox-debug-probe：等角色出生后读回调试视图追踪的受击盒数量。</summary>
	private bool _hurtboxDebugProbeRequested;
	private int _hurtboxDebugProbeFrames;

	/// <summary>--damage-number-probe：打怪 + 确定性预览，读回飘字的样式/动画/回收统计。</summary>
	private bool _damageNumberProbeRequested;
	private int _damageNumberProbeFrames;
	private float _damageNumberProbeElapsed;
	private bool _damageNumberProbeFireStopped;
	private bool _damageNumberProbeCritOk;
	private bool _damageNumberProbeSecondWave;
	private Vector3 _damageNumberProbeAnchor;

	/// <summary>--damage-number-shot=路径：非 headless 截图模式，弹入完成后存图并退出。</summary>
	private string? _damageNumberShotPath;
	private bool _damageNumberShotRequested;
	private bool _damageNumberShotSpawned;
	private int _damageNumberShotFrames;
	private int _damageNumberShotWaitFrames;

	/// <summary>自检倒计时（&gt; 0 表示还在等出生落地；0 = 还没排期；&lt; 0 = 已出过报告）。</summary>
	private int _selfCheckFrames = -1;

	/// <summary>假人实体（诊断用；<see cref="Entity.None"/> 表示还没出生）。</summary>
	public Entity Dummy => _dummy;

	/// <summary>人物会话（诊断用）。</summary>
	public CharacterSession? Character => _character;

	/// <summary>子类自检用：ECS 世界（场景未完成 _Ready 时为 null）。</summary>
	protected World? EcsWorld => _world;

	/// <summary>子类自检用：人物会话。</summary>
	protected CharacterSession? Session => _character;

	/// <summary>子类自检用：世界里第一个敌方角色实体。</summary>
	protected Entity FindFirstEnemyForSelfCheck() => FirstEnemyActor();

	/// <summary>子类自检用：世界里阵营 = 敌方的角色实体数。</summary>
	protected int CountEnemiesForSelfCheck()
	{
		if (_world is null)
		{
			return 0;
		}
		int count = 0;
		Query enemies = _world.Query<Team, ActorIdentity>();
		enemies.ForEach<Team, ActorIdentity>((Span<Team> teams, Span<ActorIdentity> identities) =>
		{
			for (int i = 0; i < teams.Length; i++)
			{
				if (teams[i].Value == TeamId.Enemy)
				{
					count++;
				}
			}
		});
		return count;
	}

	/// <summary>子类自检用：视图池下可见的角色视图节点数。</summary>
	protected int CountActorGuestsForSelfCheck() => CountActorGuests();

	/// <summary>场上子弹实体数（自检用：子弹现在也占一个可见视图节点，期望值要把它算进去）。</summary>
	protected int CountProjectileEntitiesForSelfCheck() => CountProjectileEntities();

	/// <inheritdoc />
	public override void _Ready()
	{
		// 走查要按秒回放时间轴，就必须真的按帧跑。带窗口运行时无头引擎只画 HUD 那一层，
		// 帧间隔能到 0.15 s（一帧跨过整段输入）；--render-loop 显式要求每帧渲染并限速到 60。
		if (HasCommandLineFlag("--render-loop"))
		{
			Engine.MaxFps = RenderLoopMaxFps;
		}

		_camera = GetNodeOrNull<Camera3D>("MainCamera");
		if (_camera is null)
		{
			_camera = new Camera3D { Name = "MainCamera", Current = true };
			AddChild(_camera);
		}

		BuildGround();

		_walkActive = WalkThroughWanted();
		_clickProbeRequested = HasCommandLineFlag("--click-probe");
		_hitFlashProbeRequested = HasCommandLineFlag("--hit-flash-probe");
		_weaponChainProbeRequested = HasCommandLineFlag("--weapon-chain-probe");
		_feedbackProbeRequested = HasCommandLineFlag("--feedback-probe");
		_animProbeRequested = HasCommandLineFlag("--anim-probe");
		_monsterAnimProbeRequested = HasCommandLineFlag("--monster-anim-probe");
		_monsterCombatProbeRequested = HasCommandLineFlag("--monster-combat-probe");
		_ghostProbeRequested = HasCommandLineFlag("--ghost-probe");
		_smoothProbeRequested = HasCommandLineFlag("--smooth-probe");
		_skillProbeRequested = HasCommandLineFlag("--skill-probe");
		_meleeProbeRequested = HasCommandLineFlag("--melee-probe");
		_modelProbeRequested = HasCommandLineFlag("--model-probe");
		_damageNumberProbeRequested = HasCommandLineFlag("--damage-number-probe");
		_damageNumberShotPath = ReadArgValue("--damage-number-shot=");
		_damageNumberShotRequested = !string.IsNullOrEmpty(_damageNumberShotPath);
		_hurtboxDebugProbeRequested = HasCommandLineFlag("--hurtbox-debug-probe");
		_aimRayProbeRequested = HasCommandLineFlag("--aim-ray-probe");
		_skyDummyRequested = _aimRayProbeRequested || HasCommandLineFlag("--sky-dummy");

		// 人物：整块交给 CharacterSession（组合根），本场景只负责"造一个会话、每帧推一下"。
		// 出生点放在房间靠后一侧，给前面的假人留出射线空间。
		//
		// ★ 这里**不**手动 pipeline.Add 任何系统：CharacterSession 会按变体模块自己拼装
		//   （移动/瞄准/射击/冲刺）并在末尾调 pipeline.Build()。外面再 Add 一次
		//   会让同一个实体被移动两次，且 Build() 之后再 Add 会直接抛异常。
		float half = RoomCells * CellMeters * 0.5f;
		WorldHostOptions worldOptions = new WorldHostOptions();
		_world = new World();
		SystemPipeline pipeline = new SystemPipeline(_world);
		// 内容：**运行期唯一内容入口** = data/generated/*.json（ARCHITECTURE §4.10）。
		// 缺文件 / 版本不符抛 ContentLoadException（中文 + 怎么生成），场景直接起不来
		// —— 不拿空内容集跑出一个「人不会动、枪不出弹」的假场景（红线 15）。
		CharacterContentSet content = CharacterContentSet.BuildFromGeneratedFiles();
		RegisterDummyVariant(content);

		// 相机不开装置接管：本场景的 MainCamera 在 .tscn 里按房间尺寸摆好（见 FrameCameraToRoom），
		// CharacterSession 只读它做「鼠标 → 世界点」的换算。HUD 照建（复用同一个 HeroHudPanel）。
		//
		// ★ 2026-11-11（t6）：注入 combat 内容源 —— 这是"子弹真的会飞、真的会打中、真的会扣血"的前提。
		//   没有它，ProjectileMotionSystem 装不上（会话构造会直接抛，不再静默降级）。
		CombatContentTable combatContent = CombatContentTable.Build();
		// 事件出口：与人物会话共用同一个实例，帧末派发给表现层订阅方。
		_events = new AppEvents();
		// 表现参数只建一份：会话与伤害飘字层共用，改 .tres / Inspector 后两边同时生效。
		_viewOptions = new GameViewOptions();
		// 人物选择面板选过的变体优先；未选则用 Inspector 给的默认（HeroVariantId）。
		string heroVariantId = CharacterSelectionState.Override(HeroVariantId);
		_character = new CharacterSession(
			this,
			_world,
			pipeline,
			content,
			heroVariantId,
			new System.Numerics.Vector3(0f, 0f, half * 0.5f),
			_camera,
			worldOptions,
			_viewOptions!,
			EnableHud,
			enableCamera: EnableFollowCamera,
			combatContent: combatContent.Set,
			appEvents: _events);

		// 记下启动时的相机设置：debug 调参键「0」要能一键回到这里。
		if (_character.CameraSettings is CameraRigSettings initialCamera)
		{
			_initialCameraSettings = initialCamera;
		}

		// 伤害飘字层：**玩法表现**，不放在 ShowDebugPanel 分支里（关掉调试面板也要看到伤害数字）。
		// 它只订阅会话帧末派发的 DamageApplied，不参与任何结算。
		_damageNumbers = new DamageNumberLayer { Name = "DamageNumberLayer" };
		AddChild(_damageNumbers);
		_damageNumbers.Initialize(_events.Bus, _world, _camera, _viewOptions!);

		// 命中体积调试视图：角色亮绿胶囊、子弹橙红小球，穿透模型常驻最前；G 键切换。
		_hurtboxDebug = new HurtboxDebugView { Name = "HurtboxDebugView" };
		AddChild(_hurtboxDebug);
		_hurtboxDebug.Initialize(_world);

		// 近战挥击面片：挂在场景根下（不属于视图池），每帧在 Tick 之后按会话快照刷新。
		// 放在这里而不是 ShowDebugPanel 分支里：面片是玩法表现，关掉调试面板也得看得见。
		_meleeFx = new MeleeSwingFx { Name = "MeleeSwingFx" };
		AddChild(_meleeFx);

		// 相机跟随自检（--camera-probe）：探针要读 TopDownCameraRig，只有启用跟随相机的场景
		// （GreyboxArena）才建 rig；训练房没有 rig，挂上去只会立刻 FAIL，所以用同一个开关门禁。
		if (EnableFollowCamera && _character is not null && _camera is not null
			&& HasCommandLineFlag(CameraFollowSelfCheck.ArgName))
		{
			_cameraProbe = new CameraFollowSelfCheck(_character, _camera);
			GD.Print("[camera-probe] 已装载相机跟随自检（场景=", Name, "）");
		}

		// 假人：往**同一个世界**的装配队列里塞一行，下一次 Tick 由同一个装配系统生下它。
		_dummy = SpawnDummy(content);
		if (_skyDummyRequested)
		{
			SpawnSkyDummy(content);
		}

		FrameCameraToRoom();

		// 开发期默认常驻；release 导出可在 Inspector 关掉 ShowDebugPanel。
		if (ShowDebugPanel)
		{
			_gitCommit = DebugOverlayPanel.ResolveGitCommit();
			_debugPanel = new DebugOverlayPanel { Name = "DebugOverlay" };
			AddChild(_debugPanel);
			GD.Print("[DebugPanel] attached git=", _gitCommit);

			// 怪物头顶血条：与 debug 面板同开关，纯表现层，只读会话快照。
			_mobHud = new MobDebugHud { Name = "MobDebugHud" };
			AddChild(_mobHud);

			// 「人物选择」按钮 → 弹出全屏选择面板（面板自己管开关）。
			_debugPanel.CharacterSelectRequested += () => CharacterSelectPanel.ToggleOn(this);

			if (_camera is not null && _character is not null)
			{
				_freeCameraController = new DebugFreeCameraController(_camera, _character, new DebugCameraOptions());
				_debugPanel.FreeCameraToggled += () =>
				{
					_freeCameraController?.Toggle();
					_debugPanel?.SetFreeCameraActive(_freeCameraController?.IsActive ?? false);
				};
			}
		}

		if ((ReportSelfCheck || _walkActive) && _character is not null)
		{
			// 出生是异步的（第一次 Tick 才把请求交给装配系统，下一帧才落地）。
			// 自检 / 走查都不能在 _Ready 里立刻读 Player，否则会把「正常」误报成「没出生」。
			int wait = ReportSelfCheck ? SelfCheckDelayFrames : 0;
			_character.PlayerBorn += entity => OnPlayerBorn(entity, wait);
		}
	}

	/// <summary>把「世界里第一个非玩家角色实体」记进 <see cref="_dummy"/>（出生后只做一次）。</summary>
	private void ResolveDummy()
	{
		if (_dummy.Equals(Entity.None))
		{
			_dummy = FirstEnemyActor();
		}
	}

	/// <summary>
	/// 假人站在玩家出生点<b>屏幕前方</b>多远（米）：走查「向前走 + 朝它开枪」，两条轴一致。
	/// <para>
	/// 「屏幕前方」指屏幕上方（远离相机），不是相机背面 <c>GlobalBasis.Z</c>。
	/// 本场景相机在 +Z 侧朝 -Z 看，所以屏幕上方 = 世界 <b>-Z</b>，
	/// 假人放在 <c>PlayerSpawnZ - DummyAheadMeters</c>。
	/// </para>
	/// </summary>
	private const float DummyAheadMeters = 3f; // arch-ok: 场景布局参数（站位靠前），非玩法数值

	/// <summary>玩家出生点的 Z（米）。假人放在它屏幕前方（-Z），子弹与视线同向。</summary>
	private const float PlayerSpawnZ = 2f; // arch-ok: 场景布局参数（出生点），非玩法数值

	/// <summary>渲染回路的目标帧率（走查用；玩法本身不依赖帧率，这里只为让时间轴按秒回放）。</summary>
	private const int RenderLoopMaxFps = 60; // arch-ok: 自检时序参数（渲染帧率上限），非玩法数值

	/// <summary>命令行里有没有这个开关。</summary>
	private static bool HasCommandLineFlag(string flag)
	{
		foreach (string arg in System.Environment.GetCommandLineArgs())
		{
			if (string.Equals(arg, flag, StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>读取 <c>--key=value</c> 形式的用户参数（没有则返回 null）。</summary>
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

	private bool _walkActive;

	/// <summary>自检前的等待帧数（给出生 + 一帧管线留时间）。</summary>
	private const int SelfCheckDelayFrames = 5; // arch-ok: 自检时序参数，非玩法数值

	/// <summary>走查的时间轴：走 → 停 → 开火 → 走（秒；最后一段保持到场景结束）。</summary>
	private static readonly TrainingRoomDrive.Keyframe[] WalkTimeline =
	{
		new(0.0f, 0f, 0f, false),
		new(0.2f, 0f, 1f, false),   // 向前走（屏幕上方；相机在 +Z 侧，屏幕上方 = 世界 -Z）
		new(0.9f, 0f, 0f, false),   // 停
		new(1.0f, 0f, 0f, true),    // 按住左键开火
		new(1.6f, 0f, 0f, false),   // 松手
		new(2.0f, 1f, 0f, true),    // 向右横移 + 边打
	};

	/// <summary>走查开始后至少走多少米才算「真的走动了」（判定「没动」的阈值，不是速度）。</summary>
	private const float WalkMinimumMeters = 0.3f; // arch-ok: 自检阈值（位移判定），非玩法数值

	/// <summary>走查结束时假人位移的上限（米）：挨了子弹可以退一点，但不得被推飞。</summary>
	private const float WalkDummyMaxDriftMeters = 2f; // arch-ok: 自检阈值（击退上限），非玩法数值

	/// <summary>命中判定：假人离哪个世界点这么近就算「子弹打到了它附近」（自检阈值）。</summary>
	private const float DummyHitRadiusMeters = 1.0f; // arch-ok: 自检阈值（命中距离），非玩法数值

	/// <summary>单帧超过这个时长，按秒写的时间轴就无法忠实回放（无头默认不渲染时常见）。</summary>
	private const double WalkMaxFrameSeconds = 0.25; // arch-ok: 自检阈值（输入回放精度），非玩法数值

	/// <summary>时间轴总长（秒，= 最后一个关键帧的时刻）+ 一点余量：超过它，粗帧就不再影响输入完整性。</summary>
	private const float WalkTimelineSeconds = 2.1f; // arch-ok: 自检时序参数（与 WalkTimeline 同步），非玩法数值




	/// <summary>本帧时长过粗、走查输入无法忠实回放（此时不能判「走不动」，只能判「测不了」）。</summary>
	private bool _walkInconclusive;

	/// <summary>走查期间观测到的最大帧时长（秒）：判定「输入采样是否够细」的证据。</summary>
	private double _maxFrameSeconds;

	private TrainingRoomDrive? _drive;
	private System.Numerics.Vector3 _walkStartPos;
	private int _walkEndFrames = -1;

	/// <summary>走查报告是否已出过（一次性：防止结算后每帧重复出报告）。</summary>
	private bool _walkReported;
	private int _shotsSeen;
	private int _shotsHitDummy;

	/// <summary>
	/// 这次启动要不要跑走查。两条触发途径：
	/// <para>
	/// ① 命令行带 <c>--walk</c>；② <c>user://training_room_walk</c> 存在（跑完即删，不会重复触发）。
	/// </para>
	/// <para>
	/// <b>为什么还要命令行</b>：<c>user://</c> 属于引擎进程的目录，受限环境里本会话写不进去，
	/// 请求文件那条路会静默失效（走查永远不触发、也不报错）。命令行属于进程自己，任何环境都能传。
	/// </para>
	/// </summary>
	private static bool WalkThroughWanted()
	{
		string path = WalkRequestPath;
		if (FileAccess.FileExists(path))
		{
			DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
			return true;
		}

		foreach (string arg in System.Environment.GetCommandLineArgs())
		{
			if (string.Equals(arg, "--walk", StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
	/// <summary>走查请求文件（放 <c>user://</c>：不污染仓库，且同一台机器重复跑不会误触发）。</summary>
	public static string WalkRequestPath => "user://training_room_walk";

	/// <summary>请求下一次启动时跑一次无头走查（写请求文件，见 <see cref="WalkRequestPath"/>）。</summary>
	public static void RequestWalkThrough()
	{
		using FileAccess file = FileAccess.Open(WalkRequestPath, FileAccess.ModeFlags.Write);
		file?.StoreString("1");
	}

	/// <summary>
	/// 玩家出生那一刻：挂上走查时间轴（可选）。
	/// <para>「屏幕基方向 → 世界方向」的换算已由会话里的 <see cref="ScreenMoveIntentSystem"/> 统一处理，
	/// 这里不再需要逐实体接线。</para>
	/// </summary>
	private void OnPlayerBorn(Entity player, int selfCheckDelayFrames)
	{
		_ = player;
		if (_character is null)
		{
			return;
		}

		if (_walkActive)
		{
			_drive = new TrainingRoomDrive(_character.InputIntentSource, WalkTimeline);

			// 瞄准假人：走查要验的是「子弹朝鼠标飞过去能打中」，不是「子弹朝屏幕右飞出去」。
			// 这里注入的是"从哪 → 瞄哪"，方向由驱动自己写进意图源，走的仍是真实输入路径。
			TrainingRoomDrive drive = _drive;
			drive.AimTarget = () =>
			{
				if (_world is null || _dummy.Equals(Entity.None) || !_world.TryGet<Game.Core.Ecs.Transform3>(_dummy, out Game.Core.Ecs.Transform3 dt))
				{
					return System.Numerics.Vector3.Zero;
				}
				return new System.Numerics.Vector3(dt.Position.X, 0f, dt.Position.Z);
			};
			_walkStartPos = _character.PlayerPosition();
			_driveElapsed = 0f;
			ResolveDummy();
		}

		if (selfCheckDelayFrames > 0)
		{
			_selfCheckFrames = selfCheckDelayFrames;
		}
	}

	/// <summary>
	/// 在内容集里登记「测试假人」这一行：角色定义 + 变体 + 灰度白模外观。
	/// <para>
	/// 假人<b>复用</b> <c>test_hero</c> 已有的数值包（<c>test_hero_base</c>）与受击盒尺寸 ——
	/// 它不是一套新角色，只是同一套东西换了一个阵营。
	/// 真正「假人该有多少血」要调的时候，换 <c>basePackageId</c> 指向一个专门的数值包即可（改数据，不改这里）。
	/// </para>
	/// <para>
	/// <b>为什么不给武器行</b>：假人只站着被打，拿枪反而会在准星方向空射（它没有输入源）。
	/// 空武器行 = <c>WeaponStats</c> 全零，装配路径本来就允许（"没有武器的角色也合法"）。
	/// 现在假人有<b>专属空技能包</b> + <c>ControlScheme.Script</c>，所以既不会被反推出武器
	/// （<c>pistol_basic</c>），也不会被 AI 驱动移动/开火 —— 只挨打闪白。
	/// </para>
	/// </summary>
	/// <exception cref="InvalidOperationException">内置内容集没有 <c>test_hero</c>（说明装配表被改坏了）。</exception>
	private static void RegisterDummyVariant(CharacterContentSet content)
	{
		CharacterAssemblyOf<SkillLoadout> hero = content.Assemblies.Get(CharacterContentSet.HeroDefaultVariantId);
		ActorDefinition? heroVariantDefinition = content.Definitions.Get(content.Definitions.SlotOf(hero.Variant.DefinitionId));
		if (heroVariantDefinition is null)
		{
			throw new InvalidOperationException("内容集里找不到测试人物的角色定义，假人无法复用它的受击盒尺寸。");
		}

		// 假人不带任何技能/武器：专属空技能包。Resolve() 会校验 SkillLoadout 外键，所以不能直接留空 id。
		if (content.Loadouts.SlotOf(DummyVariantId) == SkillLoadoutRegistry.NoneSlot)
		{
			content.Loadouts.Register(new SkillLoadout(DummyVariantId));
		}

		// 训练假人的专属 Equipment 层。**关键：Equipment 是差量层**（Base 才是绝对值，
		// 其余层按 Delta 相加），所以「写 0」不会关掉基值 —— 必须写成「减去基值」才能真的归零。
		// 这里：无敌帧取负基值 → 命中不再被无敌帧过滤（否则 10 发/秒的子弹大部分直接穿过去）；
		// 血量按目标值求差；击退抗性取夹具值 0.75（能看见小幅后退）；闪白保留基值（所以不写这一项，写了反而会把它改掉）。
		// 受击仍掉血/闪白；这是 debug 夹具参数，不是玩法数值。
		const string dummyEquipmentPackId = "test_dummy_equipment";
		if (content.StatPacks.Find(dummyEquipmentPackId) is null)
		{
			IReadOnlyStatView heroStats = content.StatPacks.Compose(
				new StatPackageIds(hero.Variant.BasePackageId, growth: hero.Variant.GrowthPackageId));
			content.StatPacks.Register(new StatPackageLayer(
				dummyEquipmentPackId,
				StatLayer.Equipment,
				new System.Collections.Generic.KeyValuePair<StatId, float>[]
				{
					new(StatId.Hp, DummyMaxHealth - heroStats.Get(StatId.Hp)),
					new(StatId.HpMax, DummyMaxHealth - heroStats.Get(StatId.HpMax)),
					new(StatId.HurtInvulnTime, -heroStats.Get(StatId.HurtInvulnTime)),
					new(StatId.KnockbackResist, DummyKnockbackResistance - heroStats.Get(StatId.KnockbackResist)),
				}));
		}

		content.Assemblies.RegisterVisualPack(
			new CharacterVisualPack(DummyVisualPackId, string.Empty, 1f, 100, 0, DummyColorHex, string.Empty));
		// 假人跟玩家共用同一套受击盒尺寸（同一行变体度量，不在这里另写数）。
		content.Definitions.Register(new ActorDefinition(
			DummyVariantId,
			string.Concat("actor.", DummyVariantId),
			ActorKind.Monster,
			TeamId.Enemy,
			ControlScheme.Script,
			new StatPackageIds(hero.Variant.BasePackageId, growth: hero.Variant.GrowthPackageId, equipment: dummyEquipmentPackId),
			DummyVariantId,
			heroVariantDefinition.HitRadius,
			heroVariantDefinition.HitHeight,
			heroVariantDefinition.VisualSlot));

		// 先登记装配（假人单独一族，模块只留移动/瞄准：不掉血就不会有别的行为），再挂变体，最后重解一次。
		// 「加一个装配 = 一行数据」——不是新写一个类（规则7）。
		content.Assemblies.RegisterAssembly(new CharacterAssemblySpec(
			DummyVariantId, "训练房假人", new CharacterModuleSet(new[] { "move_standard", "aim_cursor" }), null));
		content.Assemblies.RegisterVariant(DummyVariantId, new CharacterVariantSpec(
			id: DummyVariantId,
			displayName: "训练假人",
			variantTag: "测试对象",
			definitionId: DummyVariantId,
			basePackageId: hero.Variant.BasePackageId,
			growthPackageId: hero.Variant.GrowthPackageId,
			equipmentPackageId: dummyEquipmentPackId,
			loadoutId: DummyVariantId,
			weaponRowId: string.Empty,
			visualPackId: DummyVisualPackId,
			cameraPackId: hero.Variant.CameraPackId,
			inputPackId: hero.Variant.InputPackId,
			modules: CharacterModuleSet.Empty));
		content.Assemblies.Resolve(content);
	}

	/// <summary>
	/// 把假人放进玩家的世界：找到它在内容集里的定义槽位 → 入队 → 返回占位实体号。
	/// <para>
	/// 返回的 <see cref="Entity"/> 是<b>出生前</b>的占位：调用方拿到的是「等它出生的那个号」，
	/// 真正的实体由装配系统创建。所以这里的号只用于日志；出生后的号由自检按
	/// 「世界里除玩家以外的那一个角色实体」反查（不缓存实体号 = 不会缓存一个失效句柄）。
	/// </para>
	/// </summary>
	protected virtual Entity SpawnDummy(CharacterContentSet content)
	{
		if (_character is null)
		{
			return Entity.None;
		}

		int definitionSlot = content.Definitions.SlotOf(DummyVariantId);
		if (definitionSlot < 0)
		{
			GD.PushError("[训练房] 内容集里没有假人定义 '" + DummyVariantId + "'，假人不会出生。");
			return Entity.None;
		}

		var spawn = new ActorSpawnRequest(
			definitionSlot,
			new System.Numerics.Vector3(0f, 0f, PlayerSpawnZ - DummyAheadMeters),
			teamOverride: TeamId.Enemy);
		_character.EnqueueSpawn(spawn);
		return Entity.None;
	}

	/// <summary>训练用的高空假人：与地面假人同一变体/同一出生路径，只是脚底抬到 3m。</summary>
	private void SpawnSkyDummy(CharacterContentSet content)
	{
		if (_character is null)
		{
			return;
		}
		int definitionSlot = content.Definitions.SlotOf(DummyVariantId);
		if (definitionSlot < 0)
		{
			GD.PushError("[AimRayProbe] 内容集里没有假人定义 '" + DummyVariantId + "'，高空假人不会出生。");
			return;
		}
		_character.EnqueueSpawn(new ActorSpawnRequest(
			definitionSlot,
			new System.Numerics.Vector3(
				SkyDummySideMeters, SkyDummyHeightMeters, PlayerSpawnZ - SkyDummyAheadMeters),
			teamOverride: TeamId.Enemy));
		GD.Print("[AimRayProbe] sky dummy queued y=", SkyDummyHeightMeters);
	}

	/// <summary>
	/// 按房间尺寸摆相机：站到房间南侧上方，俯视整间屋子。
	/// <para>
	/// <b>为什么不写死在 .tscn 里</b>：<see cref="RoomCells"/> / <see cref="CellMeters"/> 都是可在
	/// Inspector 改的，写死的相机在放大房间后会只框住一角。这里让它跟着房间推导，
	/// 「改房间大小」就只需要改一个数字。
	/// </para>
	/// </summary>
	private void FrameCameraToRoom()
	{
		if (_camera is null)
		{
			return;
		}

		float side = RoomCells * CellMeters;
		float half = side * 0.5f;

		// 站到南墙外侧、抬高到能俯视整屋；距离与高度都正比于房间边长。
		float back = side * CameraBackFactor; // arch-ok: 表现参数（相机退距相对房间边长）
		float up = side * CameraHeightFactor; // arch-ok: 表现参数（相机高度相对房间边长）
		_camera.Position = new Vector3(0f, up, half + back);
		_camera.LookAt(new Vector3(0f, 0f, 0f), Vector3.Up);
		_camera.Current = true;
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
			_character?.CastCount ?? 0, CountProjectileEntities(), _gitCommit,
			_character?.CameraSettings?.OrthoHeight ?? 0f,
			_character?.CameraSettings?.Distance ?? 0f,
			_character?.CurrentWeaponSummary ?? "-");
	}

	/// <inheritdoc />
	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion && _freeCameraController is { IsActive: true })
		{
			_freeCameraController.ReceiveMouseLook(motion.Relative);
			GetViewport().SetInputAsHandled();
		}

		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
		{
			return;
		}
		// G 键切换命中体积可视化：放在角色判空之前，没角色时也能开关。
		if (key.Keycode == Godot.Key.G && _hurtboxDebug is not null)
		{
			_hurtboxDebug.Visible = !_hurtboxDebug.Visible;
			GetViewport().SetInputAsHandled();
			return;
		}
		if (_character is null)
		{
			return;
		}
		if (DebugCameraKeys.TryHandle(key, _character, _initialCameraSettings, _debugPanel))
		{
			GetViewport().SetInputAsHandled();
		}
	}

	/// <summary>左键开火链路诊断：真实鼠标事件 → 动作状态 → ActorIntent → WeaponState → 子弹。只读。</summary>
	private void TickClickProbe()
	{
		if (_character is null || _world is null)
		{
			_clickProbeRequested = false;
			return;
		}

		int f = _clickProbeFrames++;
		Entity player = _character.Player;

		if (f == 0)
		{
			Godot.Collections.Array<InputEvent> events = InputMap.HasAction("actor_primary_attack")
				? InputMap.ActionGetEvents("actor_primary_attack")
				: new Godot.Collections.Array<InputEvent>();
			string kinds = "";
			foreach (InputEvent e in events)
			{
				kinds += e.GetClass() + (e is InputEventMouseButton mb ? "(button=" + (int)mb.ButtonIndex + ")" : "") + ";";
			}
			GD.Print("[ClickProbe] action events=", events.Count, " kinds=", kinds);

			Vector2 center = GetViewport().GetVisibleRect().Size * 0.5f;
			Input.ParseInputEvent(new InputEventMouseButton
			{
				ButtonIndex = MouseButton.Left,
				Pressed = true,
				Position = center,
				GlobalPosition = center,
			});
		}

		if (f == 5 || f == 20)
		{
			bool pressed = Input.IsActionPressed("actor_primary_attack");
			bool held = Input.IsActionPressed("actor_primary_attack");
			string intent = "n/a";
			string weapon = "n/a";
			if (_world.TryGet(player, out Game.Actor.ActorIntent ai))
			{
				intent = "pressed=" + ai.PressedMask + " held=" + ai.HeldMask;
			}
			if (_world.TryGet(player, out Game.Combat.WeaponState ws))
			{
				weapon = "fireRequested=" + ws.FireRequested + " cd=" + ws.CooldownRemaining.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
			}
			GD.Print("[ClickProbe] f=", f, " isActionPressed=", pressed, " isActionHeld=", held,
				" intent=", intent, " weapon=", weapon, " casts=", _character.CastCount,
				" fireRequestedSeen=", _clickProbeFireRequestedSeen);
		}

		// 按住左键期间（f<=30）持续采样两个观测量：
		// ① 玩家子弹数最大值 —— 0.5s 按住、手枪 0.15s 间隔应至少同时存在 2 颗；
		// ② FireRequested 是否真的被武器门控读到（修复前永远 false）。
		if (f <= 30)
		{
			int live = CountProjectileEntitiesOf(player);
			if (live > _clickProbeMaxPlayerBullets)
			{
				_clickProbeMaxPlayerBullets = live;
			}
			if (_world.TryGet(player, out Game.Combat.WeaponState ws)
				&& ws.FireRequested)
			{
				_clickProbeFireRequestedSeen = true;
			}
		}

		if (f == 30)
		{
			Input.ParseInputEvent(new InputEventMouseButton
			{
				ButtonIndex = MouseButton.Left,
				Pressed = false,
				Position = GetViewport().GetVisibleRect().Size * 0.5f,
			});
		}

		if (f >= 60)
		{
			int bullets = CountProjectileEntities();
			int bulletViews = CountProjectileViews();
			bool ok = bullets > 0 && bulletViews > 0
				&& _clickProbeMaxPlayerBullets >= 2 && _clickProbeFireRequestedSeen;
			GD.Print("[ClickProbe] done bullets=", bullets, " bulletViews=", bulletViews,
				" casts=", _character.CastCount,
				" maxPlayerBullets=", _clickProbeMaxPlayerBullets,
				" fireRequestedSeen=", _clickProbeFireRequestedSeen,
				" ok=", ok);
			GD.Print("[Feedback] ", _character?.Feedback?.Summary ?? "none");
			_clickProbeRequested = false;
			GetTree().Quit();
		}
	}

	/// <summary>
	/// 瞄准射线端到端探针：
	/// ① 用真实相机把空中假人的躯干中心投影成屏幕点 → 相机射线 → <see cref="AimRaycast"/> 必须命中；
	/// ② 把命中点强制给玩家 → 开火 → 空中假人掉血，且子弹最高点必须越过假人脚底；
	/// ③ 再把地面假人的命中点强制给玩家 → 开火 → 地面假人掉血，且子弹不得抬头。
	/// 只读世界 + 伪造输入；第一阶段失败即退出，不进入下一阶段。
	/// </summary>
	private void TickAimRayProbe()
	{
		if (_character is null || _world is null || _camera is null)
		{
			GD.Print("[AimRayProbe] missing session/world/camera ok=False");
			_aimRayProbeRequested = false;
			GetTree().Quit(1);
			return;
		}

		_aimRayProbeFrames++;
		if (_aimRayProbePhase == 0)
		{
			if (_aimRayProbeFrames < AimRayProbeWarmupFrames || !TryResolveAimProbeDummies())
			{
				if (_aimRayProbeFrames > AimRayProbeWarmupFrames * 10)
				{
					GD.Print("[AimRayProbe] dummies not spawned sky=", !_aimRayProbeSky.IsNone,
						" ground=", !_aimRayProbeGround.IsNone, " ok=False");
					_aimRayProbeRequested = false;
					GetTree().Quit(1);
				}
				return;
			}

			_aimRayProbeSkyHpStart = CurrentHp(_aimRayProbeSky);
			_aimRayProbeGroundHpStart = CurrentHp(_aimRayProbeGround);
			if (!TryGetCameraAimPoint(_aimRayProbeSky, out System.Numerics.Vector3 skyPoint, out Godot.Vector3 skyRay))
			{
				GD.Print("[AimRayProbe] camera ray missed sky dummy ok=False");
				_aimRayProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			_character.ForceAimPoint(skyPoint);
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(skyRay.X, 0f, skyRay.Z));
			_aimRayProbeMaxBulletY = 0f;
			_aimRayProbePhase = 1;
			_aimRayProbePhaseFrames = 0;
			return;
		}

		UpdateAimProbeBulletMaxY();
		_aimRayProbePhaseFrames++;

		if (_aimRayProbePhase == 1 && _aimRayProbePhaseFrames >= AimRayProbeSampleFrames)
		{
			float skyDrop = _aimRayProbeSkyHpStart - CurrentHp(_aimRayProbeSky);
			bool skyOk = skyDrop > 0f && _aimRayProbeMaxBulletY > SkyDummyHeightMeters;
			GD.Print("[AimRayProbe] sky hpDrop=", skyDrop.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" bulletMaxY=", _aimRayProbeMaxBulletY.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" ok=", skyOk);
			if (!skyOk)
			{
				_character.StopSmokeFire();
				_character.ForceAimPoint(null);
				_aimRayProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			if (!TryGetCameraAimPoint(_aimRayProbeGround, out System.Numerics.Vector3 groundPoint, out Godot.Vector3 groundRay))
			{
				GD.Print("[AimRayProbe] camera ray missed ground dummy ok=False");
				_character.StopSmokeFire();
				_character.ForceAimPoint(null);
				_aimRayProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			_character.ForceAimPoint(groundPoint);
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(groundRay.X, 0f, groundRay.Z));
			_aimRayProbeMaxBulletY = 0f;
			_aimRayProbePhase = 2;
			_aimRayProbePhaseFrames = 0;
			return;
		}

		if (_aimRayProbePhase == 2 && _aimRayProbePhaseFrames >= AimRayProbeSampleFrames)
		{
			float groundDrop = _aimRayProbeGroundHpStart - CurrentHp(_aimRayProbeGround);
			bool ok = groundDrop > 0f && _aimRayProbeMaxBulletY <= AimRayProbeGroundBulletMaxY;
			GD.Print("[AimRayProbe] ground hpDrop=", groundDrop.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" bulletMaxY=", _aimRayProbeMaxBulletY.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" ok=", ok);
			_character.StopSmokeFire();
			_character.ForceAimPoint(null);
			_aimRayProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>找出高空假人（脚底 Y &gt; 1m）与地面假人；各出现一个就锁定。</summary>
	private bool TryResolveAimProbeDummies()
	{
		if (_world is null || _character is null)
		{
			return false;
		}
		if (!_aimRayProbeSky.IsNone && !_aimRayProbeGround.IsNone)
		{
			return true;
		}

		World world = _world;
		Entity player = _character.Player;
		Entity sky = Entity.None;
		Entity ground = Entity.None;
		Query query = world.Query<ActorIdentity, Transform3, Hurtbox>();
		query.ForEach<ActorIdentity, Transform3, Hurtbox>(
			(Span<ActorIdentity> ids, Span<Transform3> transforms, Span<Hurtbox> boxes) =>
			{
				_ = boxes;
				for (int i = 0; i < ids.Length; i++)
				{
					Entity candidate = ids[i].Owner;
					if (candidate.Equals(player))
					{
						continue;
					}
					if (transforms[i].Position.Y > 1f)
					{
						sky = candidate;
					}
					else
					{
						ground = candidate;
					}
				}
			});

		if (!sky.IsNone)
		{
			_aimRayProbeSky = sky;
		}
		if (!ground.IsNone)
		{
			_aimRayProbeGround = ground;
		}
		return !_aimRayProbeSky.IsNone && !_aimRayProbeGround.IsNone;
	}

	/// <summary>相机 → 目标躯干中心 → 屏幕点 → 相机射线 → 胶囊命中点。</summary>
	private bool TryGetCameraAimPoint(
		Entity target, out System.Numerics.Vector3 aimPoint, out Godot.Vector3 rayDirection)
	{
		aimPoint = default;
		rayDirection = Godot.Vector3.Zero;
		if (_camera is null || _world is null)
		{
			return false;
		}
		if (!_world.TryGet<Transform3>(target, out Transform3 transform)
			|| !_world.TryGet<Hurtbox>(target, out Hurtbox box))
		{
			return false;
		}

		Godot.Vector3 center = new(
			transform.Position.X, transform.Position.Y + box.Height * 0.5f, transform.Position.Z);
		Vector2 screen = _camera.UnprojectPosition(center);
		Godot.Vector3 origin = _camera.ProjectRayOrigin(screen);
		rayDirection = _camera.ProjectRayNormal(screen);

		return AimRaycast.TryGetAimPoint(
			new System.Numerics.Vector3(origin.X, origin.Y, origin.Z),
			new System.Numerics.Vector3(rayDirection.X, rayDirection.Y, rayDirection.Z),
			AimRayProbeMaxDistance,
			transform.Position, box.Radius, box.Height,
			out aimPoint, out _);
	}

	/// <summary>
	/// 采样玩家子弹到达过的最高 Y。按**发射方向的 Y 分量**筛选：空中阶段只统计 upward 弹，
	/// 地面阶段只统计平飞弹 —— 不与「哪一阶段先发射」的时序耦合，上一阶段仍在飞的子弹不会污染本阶段。
	/// </summary>
	private void UpdateAimProbeBulletMaxY()
	{
		if (_world is null || _character is null)
		{
			return;
		}

		World world = _world;
		Entity player = _character.Player;
		bool wantUpward = _aimRayProbePhase == 1;
		float maxY = _aimRayProbeMaxBulletY;
		Query query = world.Query<DamageProfile, ProjectileMotion, Transform3>();
		query.ForEach<DamageProfile, ProjectileMotion, Transform3>(
			(Span<DamageProfile> damages, Span<ProjectileMotion> motions, Span<Transform3> transforms) =>
			{
				for (int i = 0; i < damages.Length; i++)
				{
					if (!damages[i].SourceWeapon.Equals(player))
					{
						continue;
					}
					bool upward = motions[i].LaunchDirection.Y > AimRayProbeUpwardLaunchY;
					if (upward != wantUpward)
					{
						continue;
					}
					if (transforms[i].Position.Y > maxY)
					{
						maxY = transforms[i].Position.Y;
					}
				}
			});
		_aimRayProbeMaxBulletY = maxY;
	}

	private float CurrentHp(Entity entity)
	{
		if (_world is not null && _world.TryGet<Health>(entity, out Health health))
		{
			return health.Current;
		}
		return 0f;
	}

	/// <summary>
	/// 受击闪白探针：首帧取最近的敌方角色，把准星强制指向它并按住左键，之后逐帧采样
	/// <see cref="CharacterSession.FlashingViewCount"/>；同时要求 Feedback 记到真实命中/伤害。
	/// <para>只读世界 + 伪造输入，不改任何玩法状态；跑完 Quit 并以 ok 决定退出码。</para>
	/// <para>
	/// 目标 AI 会被临时置为 <see cref="ControlScheme.Script"/> 并清零速度、把击退抗性临时置 0——这是击退测量的探针夹具，
	/// 只发生在探针运行的一次性场景里。
	/// </para>
	/// <para>
	/// <b>方向断言</b>：除累计位移 drift 外，还要求位移方向「远离玩家」（<c>dot(delta, fromPlayer) &gt; 0</c>）——
	/// 专门防「击退方向翻成拉向玩家」（单帧子弹越过目标中心的历史缺陷）。只在 drift 区间内还不够：
	/// 被反向拉近同样会产生非零位移。
	/// </para>
	/// </summary>
	private void TickHitFlashProbe()
	{
		if (_character is null || _world is null)
		{
			_hitFlashProbeRequested = false;
			return;
		}

		int f = _hitFlashProbeFrames++;
		Entity player = _character.Player;

		if (f == 0)
		{
			Entity target = FirstEnemyActor();
			if (target.IsNone
				|| !_world.TryGet(player, out Transform3 playerTransform)
				|| !_world.TryGet(target, out Transform3 targetTransform))
			{
				GD.Print("[HitFlashProbe] no target ok=False");
				_hitFlashProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			System.Numerics.Vector3 aim = targetTransform.Position - playerTransform.Position;
			System.Numerics.Vector3 direction = aim;
			if (direction.LengthSquared() > 1e-6f)
			{
				direction = System.Numerics.Vector3.Normalize(direction);
			}
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(direction.X, direction.Y, direction.Z));
			// 真实 ActorIntent 朝向由 CursorAimInputSource 用鼠标世界点覆盖内层源；headless 没有鼠标，
			// 必须同时钉住外层瞄准源，否则子弹会朝默认方向飞空。
			_character.ForceAimDirection(direction);

			// 探针夹具：把目标 AI 停住。灰盒里目标是会追人的怪物，AI 位移会盖过击退位移，
			// 让 drift/away 断言失去意义；这里只改探针目标，不动任何玩法代码路径。
			if (_world.TryGet(target, out ActorIdentity probeIdentity))
			{
				probeIdentity.Control = ControlScheme.Script;
				_world.Set(target, probeIdentity);
			}
			if (_world.TryGet(target, out Velocity probeVelocity))
			{
				probeVelocity.Linear = System.Numerics.Vector3.Zero;
				_world.Set(target, probeVelocity);
			}

			// 探针夹具：把目标的击退抗性临时置 0、无敌帧归零（保留闪白时长）——不同怪物有抗性与无敌帧，
			// 会把 drift/hits 压到阈值以下；探针测的是闪白与击退方向，不是抗性。只发生在探针运行的一次性场景里。
			if (_world.TryGet(target, out IncomingDamage probeIncoming))
			{
				probeIncoming.KnockbackResistance = 0f;
				probeIncoming.InvulnerableRemaining = 0f;
				probeIncoming.InvulnerableDuration = 0f;
				_world.Set(target, probeIncoming);
			}

			_hitFlashProbeTarget = target;
			_hitFlashProbeStartPosition = targetTransform.Position;
			GD.Print("[HitFlashProbe] target=", target.Index,
				" distance=", aim.Length().ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
		}

		// 每帧重瞄：目标被击退后会离开首帧固定弹道，不更新瞄准就会漏掉后续子弹（hits 卡在阈值下）。
		if (!_hitFlashProbeTarget.IsNone
			&& _world.TryGet(player, out Transform3 playerNow)
			&& _world.TryGet(_hitFlashProbeTarget, out Transform3 targetNow))
		{
			System.Numerics.Vector3 aimNow = targetNow.Position - playerNow.Position;
			if (aimNow.LengthSquared() > 1e-6f)
			{
				aimNow = System.Numerics.Vector3.Normalize(aimNow);
				_character.InputIntentSource.ForceAimAndPrimary(new Vector3(aimNow.X, aimNow.Y, aimNow.Z));
				_character.ForceAimDirection(aimNow);
			}
		}

		int flashing = _character.FlashingViewCount;
		if (flashing > _hitFlashProbeMaxFlashViews)
		{
			_hitFlashProbeMaxFlashViews = flashing;
		}

		if (f >= 90)
		{
			int hits = _character.Feedback?.HitCount ?? 0;
			int damage = _character.Feedback?.DamageCount ?? 0;
			float drift = 0f;
			bool away = false;
			if (!_hitFlashProbeTarget.IsNone
				&& _world.TryGet(_hitFlashProbeTarget, out Transform3 finalTransform))
			{
				System.Numerics.Vector3 delta = finalTransform.Position - _hitFlashProbeStartPosition;
				delta.Y = 0f; // 俯视角：只比较水平面内的方向。
				drift = (finalTransform.Position - _hitFlashProbeStartPosition).Length();
				if (_world.TryGet(player, out Transform3 playerTransform))
				{
					System.Numerics.Vector3 fromPlayer = finalTransform.Position - playerTransform.Position;
					fromPlayer.Y = 0f;
					away = System.Numerics.Vector3.Dot(delta, fromPlayer) > 0f;
				}
			}
			bool ok = hits >= HitFlashProbeMinHits && damage > 0 && _hitFlashProbeMaxFlashViews > 0
				&& drift > HitFlashProbeMinDriftMeters && drift < HitFlashProbeMaxDriftMeters
				&& away;
			_character.StopSmokeFire();
			_character.ForceAimDirection(null);
			_hitFlashProbeTarget = Entity.None;
			GD.Print("[HitFlashProbe] done frames=90 hits=", hits, " damage=", damage,
				" flashViews=", _hitFlashProbeMaxFlashViews, " drift=",
				drift.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
				" away=", away,
				" ok=", ok);
			_hitFlashProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>
	/// --weapon-chain-probe：真实开火 90 帧，验证「持枪模型 → 子弹模型 → 命中伤害」整条链。
	/// 判据：weaponModels &gt; 0、projectileModels &gt; 0、damage &gt; 0、最近子弹模型路径含 "/proj_"。
	/// </summary>
	private void TickWeaponChainProbe()
	{
		if (_character is null || _world is null)
		{
			_weaponChainProbeRequested = false;
			return;
		}

		int f = _weaponChainProbeFrames++;
		Entity player = _character.Player;

		if (f == 0)
		{
			Entity target = FirstEnemyActor();
			if (target.IsNone
				|| !_world.TryGet(player, out Transform3 playerTransform)
				|| !_world.TryGet(target, out Transform3 targetTransform))
			{
				GD.Print("[WeaponChainProbe] no target ok=False");
				_weaponChainProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			System.Numerics.Vector3 aim = targetTransform.Position - playerTransform.Position;
			System.Numerics.Vector3 direction = aim.LengthSquared() > 1e-6f
				? System.Numerics.Vector3.Normalize(aim)
				: System.Numerics.Vector3.UnitZ;
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(direction.X, direction.Y, direction.Z));
			_character.ForceAimDirection(direction);

			// 与 hit-flash 探针相同的一次性夹具：停住目标 AI/速度、临时清无敌帧，保证 90 帧内稳定出伤害。
			if (_world.TryGet(target, out ActorIdentity probeIdentity))
			{
				probeIdentity.Control = ControlScheme.Script;
				_world.Set(target, probeIdentity);
			}
			if (_world.TryGet(target, out Velocity probeVelocity))
			{
				probeVelocity.Linear = System.Numerics.Vector3.Zero;
				_world.Set(target, probeVelocity);
			}
			if (_world.TryGet(target, out IncomingDamage probeIncoming))
			{
				probeIncoming.KnockbackResistance = 0f;
				probeIncoming.InvulnerableRemaining = 0f;
				probeIncoming.InvulnerableDuration = 0f;
				_world.Set(target, probeIncoming);
			}

			_weaponChainProbeTarget = target;
			GD.Print("[WeaponChainProbe] target=", target.Index,
				" distance=", aim.Length().ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
		}

		// 目标被击退后重新瞄准（与 hit-flash 探针相同的每帧重瞄）。
		if (!_weaponChainProbeTarget.IsNone
			&& _world.TryGet(player, out Transform3 playerNow)
			&& _world.TryGet(_weaponChainProbeTarget, out Transform3 targetNow))
		{
			System.Numerics.Vector3 aimNow = targetNow.Position - playerNow.Position;
			if (aimNow.LengthSquared() > 1e-6f)
			{
				aimNow = System.Numerics.Vector3.Normalize(aimNow);
				_character.InputIntentSource.ForceAimAndPrimary(new Vector3(aimNow.X, aimNow.Y, aimNow.Z));
				_character.ForceAimDirection(aimNow);
			}
		}

		if (_character.ProjectileModelViewCount > _weaponChainProbeMaxProjectileModels)
		{
			_weaponChainProbeMaxProjectileModels = _character.ProjectileModelViewCount;
		}

		if (f >= 90)
		{
			int weaponModels = _character.WeaponViewCount;
			int projectileModels = _weaponChainProbeMaxProjectileModels;
			int damage = _character.Feedback?.DamageCount ?? 0;
			string modelPath = _character.LastProjectileModelPath ?? string.Empty;
			bool pathOk = modelPath.Contains("/proj_", StringComparison.Ordinal);
			bool ok = weaponModels > 0 && projectileModels > 0 && damage > 0 && pathOk;

			_character.StopSmokeFire();
			_character.ForceAimDirection(null);
			_weaponChainProbeTarget = Entity.None;
			GD.Print("[WeaponChainProbe] weaponModels=", weaponModels,
				" projectileModels=", projectileModels,
				" damage=", damage,
				" modelPath=", modelPath,
				" ok=", ok);
			_weaponChainProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>
	/// 表现反馈探针：首帧取最近的敌方角色，强制瞄准并按住左键，之后逐帧采样
	/// <see cref="CharacterSession.FeedbackState"/>（顿帧 / 震屏 / 时间缩放）、
	/// <see cref="CharacterSession.FlashingViewCount"/> 与 <see cref="CharacterSession.CountLiveEffects"/>。
	/// <para>
	/// 判据：打出去的每一发都应当同时产生顿帧、震屏、命中特效与闪白；停火后等特效到期，
	/// 场上存活特效必须回落到 0。任何一环静默失效都会让 <c>ok=False</c>（退出码 1），
	/// 而不是靠人眼看截图。
	/// </para>
	/// </summary>
	private void TickFeedbackProbe()
	{
		if (_character is null || _world is null)
		{
			_feedbackProbeRequested = false;
			return;
		}

		int f = _feedbackProbeFrames++;
		Entity player = _character.Player;

		if (f == 0)
		{
			Entity target = FirstEnemyActor();
			if (target.IsNone
				|| !_world.TryGet(player, out Transform3 playerTransform)
				|| !_world.TryGet(target, out Transform3 targetTransform))
			{
				GD.Print("[FeedbackProbe] no target ok=False");
				_feedbackProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			System.Numerics.Vector3 aim = targetTransform.Position - playerTransform.Position;
			System.Numerics.Vector3 direction = aim;
			if (direction.LengthSquared() > 1e-6f)
			{
				direction = System.Numerics.Vector3.Normalize(direction);
			}
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(direction.X, direction.Y, direction.Z));
			// 同上：headless 没有鼠标，外层 CursorAimInputSource 会覆盖内层方向，必须一并钉死。
			_character.ForceAimDirection(direction);
			GD.Print("[FeedbackProbe] target=", target.Index,
				" distance=", aim.Length().ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
		}

		// 固定 1/60 步长自己累加：headless 下 _Process 帧率不可信，用真实 delta 会算错探针时间轴。
		_feedbackProbeElapsed += 1f / 60f;

		CombatFeedbackState state = _character.FeedbackState;
		if (state.HitStopActive)
		{
			_feedbackProbeHitStopSeen = true;
		}
		if (state.ShakeAmplitude > 0f)
		{
			_feedbackProbeShakeSeen = true;
		}
		if (state.VisualTimeScale < _feedbackProbeMinTimeScale)
		{
			_feedbackProbeMinTimeScale = state.VisualTimeScale;
		}

		int liveEffects = _character.CountLiveEffects();
		if (liveEffects > _feedbackProbeMaxLiveEffects)
		{
			_feedbackProbeMaxLiveEffects = liveEffects;
		}

		int flashing = _character.FlashingViewCount;
		if (flashing > _feedbackProbeFlashViews)
		{
			_feedbackProbeFlashViews = flashing;
		}

		// 1.5s 后停火：留 1.5s 让最后一发命中特效走完 Lifetime，才能断言「存活归零」。
		if (_feedbackProbeElapsed > 1.5f && !_feedbackProbeFireStopped)
		{
			_feedbackProbeFireStopped = true;
			_character.StopSmokeFire();
		}

		if (_feedbackProbeElapsed > 3.0f)
		{
			int effectsLive = _character.CountLiveEffects();
			bool ok = _feedbackProbeHitStopSeen && _feedbackProbeShakeSeen
				&& _feedbackProbeMinTimeScale < 1f && _feedbackProbeMaxLiveEffects > 0
				&& effectsLive == 0 && _feedbackProbeFlashViews > 0;
			GD.Print("[FeedbackProbe] hitStopSeen=", _feedbackProbeHitStopSeen,
				" shakeSeen=", _feedbackProbeShakeSeen,
				" minTimeScale=", _feedbackProbeMinTimeScale.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" effectsMax=", _feedbackProbeMaxLiveEffects,
				" effectsLive=", effectsLive,
				" flashViews=", _feedbackProbeFlashViews,
				" ok=", ok);
			_feedbackProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>
	/// 伤害飘字探针：先按 1.5s 打真实伤害，再在目标头顶确定性生成四条预览
	/// （10 普通动能 / 20 普通能量 / 60 普通火焰 / 120 暴击火焰），3s 时读回统计。
	/// <para>
	/// 判据全部是数值而不是截图：订阅没挂、Label3D 的 Scale 被 Billboard 吃掉、到期不回收，
	/// 任何一环静默失效都会让 <c>ok=False</c> 并以退出码 1 收尾。
	/// </para>
	/// </summary>
	private void TickDamageNumberProbe()
	{
		if (_character is null || _world is null || _damageNumbers is null || _viewOptions is null)
		{
			_damageNumberProbeRequested = false;
			return;
		}

		int frame = _damageNumberProbeFrames++;
		Entity player = _character.Player;

		if (frame == 0)
		{
			Entity target = FirstEnemyActor();
			if (target.IsNone
				|| !_world.TryGet(player, out Transform3 playerTransform)
				|| !_world.TryGet(target, out Transform3 targetTransform))
			{
				GD.Print("[DamageNumberProbe] no target ok=False");
				_damageNumberProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			System.Numerics.Vector3 aim = targetTransform.Position - playerTransform.Position;
			System.Numerics.Vector3 direction = aim;
			if (direction.LengthSquared() > 1e-6f)
			{
				direction = System.Numerics.Vector3.Normalize(direction);
			}
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(direction.X, direction.Y, direction.Z));
			// 真实 ActorIntent 朝向由 CursorAimInputSource 用鼠标世界点覆盖内层源；headless 没有鼠标，
			// 必须同时钉住外层瞄准源，否则子弹会朝默认方向飞空（与 hit-flash 探针同一修法）。
			_character.ForceAimDirection(direction);

			float height = _world.TryGet(target, out Hurtbox hurtbox) ? hurtbox.Height : 0f;
			Vector3 anchor = new(
				targetTransform.Position.X,
				targetTransform.Position.Y + height + _viewOptions.DamageNumberHeadOffsetMeters,
				targetTransform.Position.Z);
			_damageNumberProbeAnchor = anchor;

			// 确定性四条：覆盖三种普通伤害色 + 一条暴击，保证 icons/crits/colors 有下限。
			_damageNumbers.SpawnPreview(10f, false, DamageType.Kinetic, anchor + new Vector3(-0.9f, 0f, 0f));
			_damageNumbers.SpawnPreview(20f, false, DamageType.Energy, anchor + new Vector3(-0.3f, 0f, 0f));
			_damageNumbers.SpawnPreview(60f, false, DamageType.Fire, anchor + new Vector3(0.3f, 0f, 0f));
			_damageNumbers.SpawnPreview(120f, true, DamageType.Fire, anchor + new Vector3(0.9f, 0f, 0f));

			// 暴击样式：图标 + 相对同伤害普通飘字放大 1.5 倍 + 颜色不同。
			DamageNumberStyle critStyle = _damageNumbers.ResolveStyle(20f, true, DamageType.Kinetic);
			DamageNumberStyle normalStyle = _damageNumbers.ResolveStyle(20f, false, DamageType.Kinetic);
			_damageNumberProbeCritOk = critStyle.ShowCritIcon
				&& !normalStyle.ShowCritIcon
				&& critStyle.Scale >= normalStyle.Scale * 1.49f
				&& critStyle.ColorRgba != normalStyle.ColorRgba;

			GD.Print("[DamageNumberProbe] target=", target.Index, " anchor=", anchor);
		}

		// 固定 1/60 累加：headless 帧率不可信，真实 delta 会把探针时间轴算歪。
		_damageNumberProbeElapsed += 1f / 60f;

		// 第二波：第一波（生命周期 0.9s）已回收，这里再生成 4 条，强制走「复用」路径。
		if (_damageNumberProbeElapsed > 1.2f && !_damageNumberProbeSecondWave)
		{
			_damageNumberProbeSecondWave = true;
			_damageNumbers.SpawnPreview(10f, false, DamageType.Kinetic, _damageNumberProbeAnchor + new Vector3(-0.9f, 0f, 0f));
			_damageNumbers.SpawnPreview(20f, false, DamageType.Energy, _damageNumberProbeAnchor + new Vector3(-0.3f, 0f, 0f));
			_damageNumbers.SpawnPreview(60f, false, DamageType.Fire, _damageNumberProbeAnchor + new Vector3(0.3f, 0f, 0f));
			_damageNumbers.SpawnPreview(120f, true, DamageType.Fire, _damageNumberProbeAnchor + new Vector3(0.9f, 0f, 0f));
		}

		if (_damageNumberProbeElapsed > 1.5f && !_damageNumberProbeFireStopped)
		{
			_damageNumberProbeFireStopped = true;
			_character.StopSmokeFire();
		}

		if (_damageNumberProbeElapsed <= 3.0f)
		{
			return;
		}

		int spawned = _damageNumbers.SpawnedCount;
		int fromDamage = _damageNumbers.SpawnedFromDamage;
		bool ok = fromDamage > 0
			&& spawned >= 4
			&& _damageNumbers.CritCount > 0
			&& _damageNumbers.IconCount > 0
			&& _damageNumbers.OutlinedCount == spawned
			&& _damageNumbers.MaxScaleSeen > 1f
			&& _damageNumbers.MaxRollDegrees > 0f
			&& _damageNumbers.MaxOffsetMeters > 0f
			&& _damageNumbers.MaxRiseMeters > 0f
			&& _damageNumbers.ShrinkSeen
			&& _damageNumberProbeCritOk
			&& _damageNumbers.DistinctColorCount >= 4
			&& _damageNumbers.LiveCount == 0
			&& _damageNumbers.PoolSize > 0
			&& _damageNumbers.AllocatedCount == _damageNumbers.PoolSize
			&& _damageNumbers.ReusedCount >= 4
			&& _damageNumbers.PeakLiveCount <= _damageNumbers.PoolSize
			&& _damageNumbers.MaxLabelHeightMeters > 0.5f
			&& _damageNumbers.AlphaFadeSeen
			&& _damageNumbers.MaxDriftMeters > 0.05f;

		System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
		GD.Print("[DamageNumberProbe] spawned=", spawned,
			" fromDamage=", fromDamage,
			" crits=", _damageNumbers.CritCount,
			" icons=", _damageNumbers.IconCount,
			" outlined=", _damageNumbers.OutlinedCount,
			" maxScale=", _damageNumbers.MaxScaleSeen.ToString("F2", ci),
			" rollMax=", _damageNumbers.MaxRollDegrees.ToString("F2", ci),
			" offsetMax=", _damageNumbers.MaxOffsetMeters.ToString("F3", ci),
			" riseMax=", _damageNumbers.MaxRiseMeters.ToString("F2", ci),
			" shrank=", _damageNumbers.ShrinkSeen,
			" critStyle=", _damageNumberProbeCritOk,
			" colors=", _damageNumbers.DistinctColorCount,
			" live=", _damageNumbers.LiveCount,
			" pool=", _damageNumbers.PoolSize,
			" allocated=", _damageNumbers.AllocatedCount,
			" reused=", _damageNumbers.ReusedCount,
			" peakLive=", _damageNumbers.PeakLiveCount,
			" recycledOldest=", _damageNumbers.RecycledOldestCount,
			" labelHeight=", _damageNumbers.MaxLabelHeightMeters.ToString("F2", ci),
			" alphaFade=", _damageNumbers.AlphaFadeSeen,
			" driftMax=", _damageNumbers.MaxDriftMeters.ToString("F3", ci),
			" ok=", ok);

		_damageNumberProbeRequested = false;
		GetTree().Quit(ok ? 0 : 1);
	}

	/// <summary>
	/// 伤害飘字截图：在假人头顶生成三条确定性预览（18 动能 / 45 能量 / 60 暴击火焰，横向错开 1.6m），
	/// 等 12 帧（约 0.2s，弹入完成、未进淡出）后把视口存成 PNG 并退出。
	/// <para>非 headless 用：把「数字到底多大、看不看得清」交给像素判断，而不是只信数值。</para>
	/// </summary>
	private void TickDamageNumberShot()
	{
		if (_character is null || _world is null || _damageNumbers is null || _viewOptions is null)
		{
			FinishDamageNumberShot(false);
			return;
		}

		if (!_damageNumberShotSpawned)
		{
			Entity target = FirstEnemyActor();
			if (target.IsNone || !_world.TryGet(target, out Transform3 targetTransform))
			{
				// 出生有延迟：最多等 600 帧（约 10s），超时如实失败。
				if (++_damageNumberShotWaitFrames > 600)
				{
					FinishDamageNumberShot(false);
				}
				return;
			}

			float height = _world.TryGet(target, out Hurtbox hurtbox) ? hurtbox.Height : 0f;
			Vector3 anchor = new(
				targetTransform.Position.X,
				targetTransform.Position.Y + height + _viewOptions.DamageNumberHeadOffsetMeters,
				targetTransform.Position.Z);

			_damageNumbers.SpawnPreview(18f, false, DamageType.Kinetic, anchor + new Vector3(-1.6f, 0f, 0f));
			_damageNumbers.SpawnPreview(45f, false, DamageType.Energy, anchor);
			_damageNumbers.SpawnPreview(60f, true, DamageType.Fire, anchor + new Vector3(1.6f, 0f, 0f));
			_damageNumberShotSpawned = true;
			return;
		}

		_damageNumberShotFrames++;
		if (_damageNumberShotFrames < 12)
		{
			return;
		}

		bool ok = false;
		if (!string.IsNullOrEmpty(_damageNumberShotPath))
		{
			Image image = GetViewport().GetTexture().GetImage();
			Error error = image.SavePng(_damageNumberShotPath!);
			ok = error == Error.Ok;
		}
		FinishDamageNumberShot(ok);
	}

	/// <summary>打印截图结果并退出（成功 0 / 失败 1）。</summary>
	private void FinishDamageNumberShot(bool ok)
	{
		_damageNumberShotRequested = false;
		GD.Print("[DamageNumberShot] path=", _damageNumberShotPath ?? "<none>", " ok=", ok);
		GetTree().Quit(ok ? 0 : 1);
	}

	private const int AnimProbeMoveFrames = 45;          // arch-ok: 探针时序/定点表示法
	private const float AnimProbeTotalSeconds = 2.0f;    // arch-ok: 探针时序/定点表示法
	private const int AnimProbeFixedOne = 1 << 16;       // arch-ok: 探针时序/定点表示法

	/// <summary>
	/// 动画探针：分「移动阶段」与「开火阶段」两段，同时断言<b>状态机</b>与<b>引擎片段</b>两件事。
	/// <para>
	/// <b>移动阶段（前 <see cref="AnimProbeMoveFrames"/> 帧）</b>：强制输入「前进」（移动意图，不是开火），
	/// 采样场上各状态的计数，并核对玩家播放器当前片段确实等于 <see cref="ActorAnimState.Run"/> 的映射片段。
	/// </para>
	/// <para>
	/// <b>开火阶段（之后到 <see cref="AnimProbeTotalSeconds"/> 秒）</b>：切到「瞄准敌人 + 按住左键」，
	/// 核对玩家播到了 <see cref="ActorAnimState.Attack"/> 的映射片段。
	/// </para>
	/// <para>
	/// <b>为什么要读到引擎片段名</b>：只有状态计数变化，证明的是「状态机在跳」；必须再确认
	/// <c>AnimationPlayer.CurrentAnimation</c> 真的等于映射解析出的片段，才能证明「引擎片段真的被播放」。
	/// <c>mapped &gt;= 5</c> 表示主角六个状态里至少解析到五个真实片段（死态允许缺失，假人未必被打死）。
	/// </para>
	/// <para>
	/// <b>为什么要断言交叉淡入</b>：除状态与片段外，还断言「切换真的带上了交叉淡入」
	/// （<c>LastBlendSeconds &gt; 0 &amp;&amp; BlendTransitionCount &gt; 0</c>）——
	/// 只证明「片段被播了」不能排除硬切；<c>blend &gt; 0</c> 且发生过至少一次带混合的切换，才证明配置真的送达引擎。
	/// </para>
	/// <para>
	/// <b>为什么只判 run/attack/hurt 而放过 dead</b>：假人训练房里不一定在 2 秒内被打死（血量来自表），
	/// 把死亡当硬门槛会让「功能正常但假人太肉」记成失败。死亡状态的正确性由单元测试钉住；
	/// 探针负责证明「驱动接上了、状态真的在随战斗变化」。
	/// </para>
	/// </summary>
	private void TickAnimProbe()
	{
		if (_character is null || _world is null)
		{
			_animProbeRequested = false;
			return;
		}

		int f = _animProbeFrames++;
		Entity player = _character.Player;

		// 每帧重算「玩家 → 敌人」的世界方向：移动阶段拿它当瞄准、开火阶段拿它当射线方向。
		Entity target = FirstEnemyActor();
		if (target.IsNone
			|| !_world.TryGet(player, out Transform3 playerTransform)
			|| !_world.TryGet(target, out Transform3 targetTransform))
		{
			if (f == 0)
			{
				GD.Print("[AnimProbe] no target ok=False");
				_animProbeRequested = false;
				GetTree().Quit(1);
			}
			return;
		}

		System.Numerics.Vector3 aim = targetTransform.Position - playerTransform.Position;
		float len = aim.Length();
		if (len <= 0f)
		{
			aim = System.Numerics.Vector3.UnitX;
			len = 1f;
		}

		if (f == 0)
		{
			// 移动意图：pressed/held 全 0（不放技能），只给 moveY = +1.0 强制前进。
			_character.InputIntentSource.ForceInput(new InputIntent(
				0u,
				0u,
				(int)MathF.Round(aim.X / len * AnimProbeFixedOne),
				0,
				(int)MathF.Round(aim.Z / len * AnimProbeFixedOne),
				0,
				AnimProbeFixedOne));
			GD.Print("[AnimProbe] target=", target.Index,
				" distance=", len.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
		}

		if (f == AnimProbeMoveFrames)
		{
			// 开火阶段：瞄准敌人并按住左键。
			_character.InputIntentSource.ForceAimAndPrimary(new Vector3(aim.X, aim.Y, aim.Z));
		}

		// 固定 1/60 步长自己累加：headless 下 _Process 帧率不可信，用真实 delta 会算错探针时间轴。
		_animProbeElapsed += 1f / 60f;

		ActorAnimationDirector? animation = _character.Animation;
		if (animation is not null)
		{
			int idle = animation.CountOf(ActorAnimState.Idle);
			int walk = animation.CountOf(ActorAnimState.Walk);
			int run = animation.CountOf(ActorAnimState.Run);
			int attack = animation.CountOf(ActorAnimState.Attack);
			int hurt = animation.CountOf(ActorAnimState.Hurt);
			int dead = animation.CountOf(ActorAnimState.Dead);
			if (idle > _animProbeMaxIdle) { _animProbeMaxIdle = idle; }
			if (walk > _animProbeMaxWalk) { _animProbeMaxWalk = walk; }
			if (run > _animProbeMaxRun) { _animProbeMaxRun = run; }
			if (attack > _animProbeMaxAttack) { _animProbeMaxAttack = attack; }
			if (hurt > _animProbeMaxHurt) { _animProbeMaxHurt = hurt; }
			if (dead > _animProbeMaxDead) { _animProbeMaxDead = dead; }

			ActorAnimState playerState = animation.StateOf(player);
			if (playerState != ActorAnimState.Idle)
			{
				_animProbePlayerState = playerState;
			}

			// 读玩家引擎片段并核对它是否就是 Run / Attack 的映射片段 —— 证明「片段真的被播」。
			string? clip = animation.CurrentClipOf(player);
			_animProbeLastClip = clip;
			if (clip is not null)
			{
				string? runClip = animation.ResolvedClipOf(player, ActorAnimState.Run);
				string? attackClip = animation.ResolvedClipOf(player, ActorAnimState.Attack);
				if (runClip is not null && clip == runClip) { _animProbeRunClipSeen = true; }
				if (attackClip is not null && clip == attackClip) { _animProbeAttackClipSeen = true; }
			}
		}

		if (_animProbeElapsed > AnimProbeTotalSeconds)
		{
			bool hasPlayer = animation is not null && animation.HasPlayerOf(player);
			int clipCount = animation?.ClipCountOf(player) ?? 0;
			int mapped = animation?.ResolvedStateCount(player) ?? 0;
			bool played = animation is not null && animation.ClipPlayCount > 0;
			bool statesOk = _animProbeMaxRun > 0 && _animProbeMaxAttack > 0 && _animProbeMaxHurt > 0;
			bool blendOk = animation is not null
				&& animation.LastBlendSeconds > 0f
				&& animation.BlendTransitionCount > 0;
			bool ok = hasPlayer && clipCount > 0 && mapped >= 5 && played && statesOk
				&& _animProbeRunClipSeen && _animProbeAttackClipSeen && blendOk;
			_character.StopSmokeFire();
			GD.Print("[AnimProbe] players=", hasPlayer ? 1 : 0,
				" clips=", clipCount,
				" mapped=", mapped,
				" played=", animation?.ClipPlayCount ?? 0,
				" blend=", (animation?.LastBlendSeconds ?? 0f).ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" blends=", animation?.BlendTransitionCount ?? 0,
				" runClip=", _animProbeRunClipSeen,
				" attackClip=", _animProbeAttackClipSeen,
				" clip=", _animProbeLastClip ?? "<none>",
				" idle=", _animProbeMaxIdle,
				" walk=", _animProbeMaxWalk,
				" run=", _animProbeMaxRun,
				" attack=", _animProbeMaxAttack,
				" hurt=", _animProbeMaxHurt,
				" dead=", _animProbeMaxDead,
				" player=", _animProbePlayerState.ToString(),
				" ok=", ok);
			_animProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>
	/// 怪物动画探针：等四只怪物全部出生后，逐帧检查每个怪物条目都已解析出片段、
	/// 且至少有一只怪物真的播到了 Attack 映射片段（证明「预设 → 状态机 → 引擎片段」在怪物侧接通）。
	/// </summary>
	private void TickMonsterAnimProbe()
	{
		if (_character is null || _world is null)
		{
			_monsterAnimProbeRequested = false;
			return;
		}

		int f = _monsterAnimProbeFrames++;
		_monsterAnimProbeMonsters.Clear();
		Query enemies = _world.Query<Team, ActorIdentity>();
		enemies.ForEach<Team, ActorIdentity>((Span<Team> teams, Span<ActorIdentity> identities) =>
		{
			for (int i = 0; i < teams.Length; i++)
			{
				if (teams[i].Value == TeamId.Enemy)
				{
					_monsterAnimProbeMonsters.Add(identities[i].Owner);
				}
			}
		});

		int monsters = _monsterAnimProbeMonsters.Count;
		if (f < MonsterAnimProbeWarmupFrames || monsters < MonsterAnimProbeExpectedMonsters)
		{
			if (f > MonsterAnimProbeWarmupFrames + MonsterAnimProbeMaxWaitFrames)
			{
				GD.Print("[MonsterAnimProbe] monsters=", monsters, " ok=False reason=wait-timeout");
				_monsterAnimProbeRequested = false;
				GetTree().Quit(1);
			}
			return;
		}

		ActorAnimationDirector? animation = _character.Animation;
		if (animation is null)
		{
			GD.Print("[MonsterAnimProbe] monsters=", monsters, " ok=False reason=no-animation-director");
			_monsterAnimProbeRequested = false;
			GetTree().Quit(1);
			return;
		}

		int mappedOk = 0;
		for (int i = 0; i < _monsterAnimProbeMonsters.Count; i++)
		{
			Entity monster = _monsterAnimProbeMonsters[i];
			int mapped = animation.ResolvedStateCount(monster);
			int clips = animation.ClipCountOf(monster);
			if (mapped >= 4 && clips > 0)
			{
				mappedOk++;
			}
			string? current = animation.CurrentClipOf(monster);
			string? attack = animation.ResolvedClipOf(monster, ActorAnimState.Attack);
			if (current is not null && attack is not null && current == attack)
			{
				_monsterAnimProbeAttackSeen = true;
			}
			ActorAnimState state = animation.StateOf(monster);
			if (state == ActorAnimState.Walk || state == ActorAnimState.Run)
			{
				_monsterAnimProbeMoveSeen = true;
			}
		}
		if (mappedOk > _monsterAnimProbeMappedOkMax)
		{
			_monsterAnimProbeMappedOkMax = mappedOk;
		}

		if (f >= MonsterAnimProbeWarmupFrames + MonsterAnimProbeSampleFrames)
		{
			bool ok = monsters >= MonsterAnimProbeExpectedMonsters
				&& _monsterAnimProbeMappedOkMax >= MonsterAnimProbeExpectedMonsters
				&& animation.ClipPlayCount > 0
				&& _monsterAnimProbeAttackSeen
				&& _monsterAnimProbeMoveSeen;
			GD.Print("[MonsterAnimProbe] monsters=", monsters,
				" models=", _character.ModelViewCount,
				" mappedOk=", _monsterAnimProbeMappedOkMax,
				" played=", animation.ClipPlayCount,
				" attackClipSeen=", _monsterAnimProbeAttackSeen,
				" moveClipSeen=", _monsterAnimProbeMoveSeen,
				" ok=", ok);
			_monsterAnimProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>--monster-combat-probe 的伤害事件订阅：只做统计，不改任何状态。</summary>
	private void OnMonsterCombatDamage(Game.Core.Events.DamageApplied e)
	{
		if (_monsterCombatPlayer.IsNone)
		{
			return;
		}
		Entity source = e.Source.Id;
		Entity target = e.Target.Id;
		if (target == _monsterCombatPlayer && _monsterCombatMonsters.Contains(source))
		{
			if (e.Amount <= 0f)
			{
				return;
			}
			_monsterCombatDamageEvents++;
			_monsterCombatDamageSum += e.Amount;
			// 只用「这个射手最近一发子弹」的原始伤害快照来核对：
			// final = raw × (暴击倍率) × 目标减伤；同一目标的减伤比例必须恒定。
			if (_monsterCombatLastRaw.TryGetValue(source, out float raw) && raw > 0f)
			{
				bool crit = _monsterCombatLastCrit.TryGetValue(source, out bool c) && c;
				float mul = crit && _monsterCombatLastCritMul.TryGetValue(source, out float m) ? m : 1f;
				float ratio = e.Amount / (raw * mul);
				if (ratio < _monsterCombatRatioMin) { _monsterCombatRatioMin = ratio; }
				if (ratio > _monsterCombatRatioMax) { _monsterCombatRatioMax = ratio; }
				_monsterCombatDamageMatched++;
			}
		}
		else if (source == _monsterCombatPlayer && _monsterCombatMonsters.Contains(target))
		{
			if (e.Amount > 0f)
			{
				_monsterCombatMonsterHits++;
			}
		}
	}

	/// <summary>
	/// 怪物战斗链路探针：等四只怪出生后，逐帧记录敌方子弹的伤害快照（谁打的、原始伤害），
	/// 同时让玩家瞄准最近的怪物开火；结束时核对四件事：
	/// ① 每只怪都有武器契约、武器模型可见；② 敌方真的开火；③ 玩家掉血且每一击都来自怪物、
	/// 最终伤害 = 原始伤害 × 一个恒定减伤比例（同一目标）；④ 玩家也把怪物打掉血。
	/// </summary>
	private void TickMonsterCombatProbe()
	{
		if (_character is null || _world is null)
		{
			_monsterCombatProbeRequested = false;
			return;
		}

		int f = _monsterCombatProbeFrames++;
		_monsterCombatMonsters.Clear();
		Query enemies = _world.Query<Team, ActorIdentity>();
		enemies.ForEach<Team, ActorIdentity>((Span<Team> teams, Span<ActorIdentity> identities) =>
		{
			for (int i = 0; i < teams.Length; i++)
			{
				if (teams[i].Value == TeamId.Enemy)
				{
					_monsterCombatMonsters.Add(identities[i].Owner);
				}
			}
		});

		int monsters = _monsterCombatMonsters.Count;
		Entity player = _character.Player;
		if (!_monsterCombatArmed)
		{
			if (f < MonsterCombatProbeWarmupFrames || monsters < MonsterCombatProbeExpectedMonsters)
			{
				if (f > MonsterCombatProbeWarmupFrames + MonsterCombatProbeMaxWaitFrames)
				{
					GD.Print("[MonsterCombatProbe] monsters=", monsters, " ok=False reason=wait-timeout");
					_monsterCombatProbeRequested = false;
					GetTree().Quit(1);
				}
				return;
			}

			_monsterCombatArmed = true;
			_monsterCombatPlayer = player;
			_monsterCombatArmedCount = 0;
			if (_world.TryGet(player, out Health playerHealth))
			{
				_monsterCombatPlayerHpStart = playerHealth.Current;
			}
			for (int i = 0; i < _monsterCombatMonsters.Count; i++)
			{
				Entity monster = _monsterCombatMonsters[i];
				if (_world.TryGet(monster, out Health monsterHealth))
				{
					_monsterCombatMonsterHpStart += monsterHealth.Current;
				}
				if (_world.TryGet(monster, out WeaponState weapon) && weapon.ContractSlot >= 0)
				{
					_monsterCombatArmedCount++;
				}
			}
			_monsterCombatWeaponViews = _character.WeaponViewCount;
			_monsterCombatToken = _events!.Bus.Subscribe<Game.Core.Events.DamageApplied>(OnMonsterCombatDamage);
			_monsterCombatSubscribed = true;
		}

		// ① 逐帧采样新出现的敌方子弹：记录射手与原始伤害快照。
		_world.Query<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Combat.DamageProfile>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Combat.DamageProfile>(
				(Span<Game.Combat.ProjectileMotion> _, Span<Game.Combat.SpawnTrace> traces, Span<Game.Combat.DamageProfile> profiles) =>
				{
					for (int i = 0; i < profiles.Length; i++)
					{
						Entity projectile = profiles[i].Owner;
						if (!_monsterCombatSeenShots.Add(projectile))
						{
							continue;
						}
						Entity shooter = traces[i].Source;
						if (!_monsterCombatMonsters.Contains(shooter))
						{
							continue;
						}
						_monsterCombatEnemyShots++;
						_monsterCombatRangedShooters.Add(shooter);
						_monsterCombatLastRaw[shooter] = profiles[i].Amount;
						_monsterCombatLastCrit[shooter] = profiles[i].Critical;
						_monsterCombatLastCritMul[shooter] = profiles[i].CriticalMultiplier;
					}
				});

		// ② 玩家瞄准最近的活怪物开火（打到谁不重要，要证明「玩家 → 怪物」这一向也通）。
		Entity target = Entity.None;
		float best = float.MaxValue;
		if (_world.TryGet(player, out Transform3 playerTransform))
		{
			for (int i = 0; i < _monsterCombatMonsters.Count; i++)
			{
				Entity monster = _monsterCombatMonsters[i];
				if (!_world.TryGet(monster, out Health health) || health.Current <= 0f
					|| !_world.TryGet(monster, out Transform3 monsterTransform))
				{
					continue;
				}
				float d = (monsterTransform.Position - playerTransform.Position).LengthSquared();
				if (d < best)
				{
					best = d;
					target = monster;
				}
			}
			if (!target.IsNone && _world.TryGet(target, out Transform3 targetTransform))
			{
				float aimHeight = _world.TryGet(target, out Hurtbox box) ? box.Height * 0.5f : 0f;
				System.Numerics.Vector3 aim = targetTransform.Position
					+ new System.Numerics.Vector3(0f, aimHeight, 0f) - playerTransform.Position;
				if (aim.LengthSquared() > 1e-6f)
				{
					aim = System.Numerics.Vector3.Normalize(aim);
					_character.InputIntentSource.ForceAimAndPrimary(new Vector3(aim.X, aim.Y, aim.Z));
					_character.ForceAimDirection(aim);
				}
			}
		}

		if (f >= MonsterCombatProbeWarmupFrames + MonsterCombatProbeSampleFrames)
		{
			FinishMonsterCombatProbe();
		}
	}

	/// <summary>收尾：读回血量/契约/武器视图，算判据并退出。</summary>
	private void FinishMonsterCombatProbe()
	{
		if (_world is null || _character is null)
		{
			return;
		}
		if (_monsterCombatSubscribed)
		{
			_events!.Bus.Unsubscribe(_monsterCombatToken);
			_monsterCombatSubscribed = false;
		}
		_character.StopSmokeFire();
		_character.ForceAimDirection(null);

		int armed = _monsterCombatArmedCount;
		float monsterHpEnd = 0f;
		for (int i = 0; i < _monsterCombatMonsters.Count; i++)
		{
			// 已死并回收的怪物查不到 Health：按 0 计，drop 才会把击杀算进去。
			if (_world.TryGet(_monsterCombatMonsters[i], out Health health))
			{
				monsterHpEnd += health.Current;
			}
		}

		float playerHpEnd = 0f;
		if (_world.TryGet(_monsterCombatPlayer, out Health playerHealth))
		{
			playerHpEnd = playerHealth.Current;
		}
		float playerDrop = _monsterCombatPlayerHpStart - playerHpEnd;
		float monsterDrop = _monsterCombatMonsterHpStart - monsterHpEnd;
		float ratioSpread = _monsterCombatDamageMatched > 0 ? _monsterCombatRatioMax - _monsterCombatRatioMin : float.MaxValue;
		bool damageMatchesContract = _monsterCombatDamageMatched > 0 && ratioSpread <= 0.05f;
		bool hpAccounting = System.MathF.Abs(playerDrop - _monsterCombatDamageSum) <= 0.5f;
		int weaponViews = _monsterCombatWeaponViews;

		bool ok = _monsterCombatArmedCount >= MonsterCombatProbeExpectedMonsters
			&& armed >= 3
			&& weaponViews >= armed
			&& _monsterCombatEnemyShots > 0
			&& _monsterCombatRangedShooters.Count >= 2
			&& damageMatchesContract
			&& playerDrop > 0f
			&& _monsterCombatMonsterHits > 0
			&& monsterDrop > 0f
			&& hpAccounting;

		if (!ok)
		{
			// 诊断只在失败时打印：怪物子弹已开火但玩家不掉血时，把双方的位姿/瞄准/受击窗口打出来。
			if (_world.TryGet(_monsterCombatPlayer, out Transform3 debugPlayer) && _world.TryGet(_monsterCombatPlayer, out IncomingDamage debugIncoming))
			{
				GD.Print("[MonsterCombatProbe] debug playerPos=", debugPlayer.Position,
					" invuln=", debugIncoming.InvulnerableRemaining.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
					" hp=", playerHpEnd.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
					" feedbackHits=", _character.Feedback?.HitCount ?? 0,
					" feedbackDamage=", _character.Feedback?.DamageCount ?? 0);
			}
			for (int i = 0; i < _monsterCombatMonsters.Count; i++)
			{
				Entity monster = _monsterCombatMonsters[i];
				if (_world.TryGet(monster, out Transform3 debugMonster) && _world.TryGet(monster, out AimTarget debugAim))
				{
					bool hasIntent = _world.TryGet(monster, out ActorIntent debugIntent);
					bool hasIdentity = _world.TryGet(monster, out ActorIdentity debugIdentity);
					GD.Print("[MonsterCombatProbe] debug monster=", monster.Index,
						" pos=", debugMonster.Position,
						" aim=", debugAim.Direction,
						" hasTarget=", debugAim.HasTarget,
						" intent=", hasIntent ? new System.Numerics.Vector3(debugIntent.AimX, debugIntent.AimY, debugIntent.AimZ) : System.Numerics.Vector3.Zero,
						" control=", hasIdentity ? debugIdentity.Control.ToString() : "n/a",
						" raw=", _monsterCombatLastRaw.TryGetValue(monster, out float r) ? r.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "n/a");
				}
			}
		}

		GD.Print("[MonsterCombatProbe] monsters=", _monsterCombatArmedCount,
			" armedMonsters=", armed,
			" weaponViews=", weaponViews,
			" enemyShots=", _monsterCombatEnemyShots,
			" rangedShooters=", _monsterCombatRangedShooters.Count,
			" damageMatched=", _monsterCombatDamageMatched,
			" ratioSpread=", ratioSpread.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
			" damageMatchesContract=", damageMatchesContract,
			" playerHpDrop=", playerDrop.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
			" damageSum=", _monsterCombatDamageSum.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
			" hpAccounting=", hpAccounting,
			" monsterHpDrop=", monsterDrop.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
			" monsterHits=", _monsterCombatMonsterHits,
			" ok=", ok);
		_monsterCombatProbeRequested = false;
		GetTree().Quit(ok ? 0 : 1);
	}

	/// <summary>
	/// 弹道残影回归探针：按住左键打几发 → 等子弹全部到期 → 断言
	/// ① 场上没有存活抛射物实体；② 视图池租用数回落到开火前基线；③ 子弹视图出现的第一帧就位于实体位置；
	/// ④ 子弹销毁特效至少播过一次（despawnFx > 0）。
	/// </summary>
	private void TickGhostProbe()
	{
		if (_character is null || _world is null)
		{
			_ghostProbeRequested = false;
			return;
		}

		int f = _ghostProbeFrames++;

		if (f == 0)
		{
			_character.PressPrimaryForSmoke();
		}

		if (f == 20)
		{
			_character.StopSmokeFire();
		}

		// 第一颗带视图的子弹出现的那一帧：节点位置必须就是实体位置（不允许从世界原点插值过来）。
		if (_ghostSpawnOffset < 0f)
		{
			_ghostSpawnOffset = MeasureFirstBulletViewOffset();
		}

		if (f >= 240)
		{
			int live = CountProjectileEntitiesOf(_character.Player);
			int ghostViews = CountProjectileViewsOf(_character.Player);
			int despawnFx = _character.ProjectileDespawnFxCount;
			bool ok = live == 0 && ghostViews == 0 && _ghostSpawnOffset >= 0f && _ghostSpawnOffset < 0.01f
				&& despawnFx > 0;
			GD.Print("[GhostProbe] liveProjectiles=", live, " ghostViews=", ghostViews,
				" despawnFx=", despawnFx,
				" spawnFrameOffset=", _ghostSpawnOffset.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
				" ok=", ok);
			_ghostProbeRequested = false;
			GetTree().Quit();
		}
	}

	/// <summary>第一颗「带视图的子弹」的节点位置与实体位置的偏差（没有子弹时返回 -1）。</summary>
	private float MeasureFirstBulletViewOffset()
	{
		if (_world is null || _character is null)
		{
			return -1f;
		}

		float offset = -1f;
		_world.Query<Game.Combat.ProjectileMotion, Game.Core.Ecs.Transform3, Game.Core.Ecs.View>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Core.Ecs.Transform3, Game.Core.Ecs.View>(
				(System.Span<Game.Combat.ProjectileMotion> _, System.Span<Game.Core.Ecs.Transform3> transforms, System.Span<Game.Core.Ecs.View> views) =>
				{
					for (int i = 0; i < views.Length; i++)
					{
						if (views[i].Slot <= 0)
						{
							continue;
						}
						Node3D? node = _character.ViewNodeOf(views[i].Owner);
						if (node is null)
						{
							continue;
						}
						Godot.Vector3 p = node.Position;
						float dx = p.X - transforms[i].Position.X;
						float dy = p.Y - transforms[i].Position.Y;
						float dz = p.Z - transforms[i].Position.Z;
						offset = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
						return;
					}
				});
		return offset;
	}

	/// <summary>
	/// 插值平滑度探针：144Hz 假渲染 + 60Hz 逻辑，逐渲染帧记录子弹视图的位移。
	/// 正确的固定步插值下，每个渲染帧都有稳定位移；旧实现会在没有固定步的帧原地不动、
	/// 下一帧一次跳两格（minStep≈0）—— 这正是高刷/59Hz 下被放大的断续残影。
	/// </summary>
	private void TickSmoothProbe()
	{
		if (_character is null || _world is null)
		{
			_smoothProbeRequested = false;
			return;
		}

		int f = _smoothProbeFrames++;

		if (f == 0)
		{
			_character.PressPrimaryForSmoke();
		}

		if (f == 10)
		{
			_character.StopSmokeFire();
		}

		SampleSmoothProbeStride();

		if (f >= 220)
		{
			float average = _smoothProbeStrides > 0 ? _smoothProbeSumStep / _smoothProbeStrides : 0f;
			float ratio = average > 0f ? _smoothProbeMinStep / average : 0f;
			bool ok = _smoothProbeStrides >= 60 && average > 0f && ratio > 0.4f;
			GD.Print("[SmoothProbe] strides=", _smoothProbeStrides,
				" minStep=", _smoothProbeMinStep.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
				" maxStep=", _smoothProbeMaxStep.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
				" avgStep=", average.ToString("F4", System.Globalization.CultureInfo.InvariantCulture),
				" ratio=", ratio.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" ok=", ok);
			_smoothProbeRequested = false;
			GetTree().Quit();
		}
	}

	/// <summary>记录「第一个带视图的子弹」这一渲染帧相对上一渲染帧的位移。</summary>
	private void SampleSmoothProbeStride()
	{
		if (_world is null || _character is null)
		{
			return;
		}

		Game.Core.Ecs.Entity found = Game.Core.Ecs.Entity.None;
		Godot.Vector3 position = Godot.Vector3.Zero;

		Game.Core.Ecs.Entity shooter = _character.Player;
		_world.Query<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Core.Ecs.View>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Core.Ecs.View>(
				(System.Span<Game.Combat.ProjectileMotion> _, System.Span<Game.Combat.SpawnTrace> traces, System.Span<Game.Core.Ecs.View> views) =>
				{
					for (int i = 0; i < views.Length; i++)
					{
						if (views[i].Slot <= 0 || !traces[i].Source.Equals(shooter))
						{
							continue;
						}
						Node3D? node = _character.ViewNodeOf(views[i].Owner);
						if (node is null)
						{
							continue;
						}
						found = views[i].Owner;
						position = node.Position;
						return;
					}
				});

		if (found.IsNone)
		{
			// 子弹还没出生或已经回收：重置追踪，不把空档算成位移。
			_smoothProbeHasLast = false;
			_smoothProbeEntity = Game.Core.Ecs.Entity.None;
			return;
		}

		if (_smoothProbeHasLast && !found.Equals(_smoothProbeEntity))
		{
			// 换了一颗子弹：重新起算，避免把"上一颗消失/下一颗出现"算成一次跳变。
			_smoothProbeHasLast = false;
		}

		if (_smoothProbeHasLast)
		{
			float step = position.DistanceTo(_smoothProbeLastPos);
			if (step < _smoothProbeMinStep) { _smoothProbeMinStep = step; }
			if (step > _smoothProbeMaxStep) { _smoothProbeMaxStep = step; }
			_smoothProbeSumStep += step;
			_smoothProbeStrides++;
		}

		_smoothProbeEntity = found;
		_smoothProbeLastPos = position;
		_smoothProbeHasLast = true;
	}

	/// <summary>
	/// 技能链探针：注入真实键盘事件（Shift / R / Q），验证「按键 → 施放 → HUD 冷却倒计时」。
	/// 判据全部读运行期真实数据：冲刺用玩家位移，冷却用 HUD 快照里的 RemainingSeconds（来自 Excel CooldownSeconds）。
	/// </summary>
	private void TickSkillProbe()
	{
		if (_character is null || _world is null)
		{
			_skillProbeRequested = false;
			return;
		}

		// ★ 判空之后显式落成非空局部量：字段的 null 推断不会跨方法调用保持，
		//   直接用 _character / _world 会在后面的 TryGet / PlayerPosition 处报 CS8602。
		CharacterSession character = _character!;
		World world = _world!;

		int f = _skillProbeFrames++;

		if (f == 0)
		{
			_skillProbeStartPos = character.PlayerPosition();
			InjectKey(Godot.Key.Shift, pressed: true);
		}

		if (f == 1)
		{
			string intent = "n/a";
			if (world.TryGet(character.Player, out Game.Actor.ActorIntent ai))
			{
				intent = "pressed=0x" + ai.PressedMask.ToString("X") + " held=0x" + ai.HeldMask.ToString("X");
			}
			GD.Print("[SkillProbe] f=1 input hasDashAction=", InputMap.HasAction("actor_dash"),
				" dashPressed=", Input.IsActionPressed("actor_dash"),
				" sigPressed=", Input.IsActionPressed("actor_signature"),
				" intent=", intent);
		}

		if (f == 2)
		{
			InjectKey(Godot.Key.Shift, pressed: false);
		}

		if (f >= 2 && f <= 12 && world.TryGet(character.Player, out Game.Actor.DashState _))
		{
			_skillProbeDashSeen = true;
		}

		if (f == 10)
		{
			_skillProbeDashMoved = System.Numerics.Vector3.Distance(character.PlayerPosition(), _skillProbeStartPos);
			_skillProbeSlot1Remain = HudRemaining(0);
		}

		if (f == 20)
		{
			InjectKey(Godot.Key.R, pressed: true);
		}

		if (f == 22)
		{
			InjectKey(Godot.Key.R, pressed: false);
		}

		if (f == 30)
		{
			_skillProbeSlot4Remain = HudRemaining(3);
		}

		// 冷却中再按 R：必须被拒绝（LastFailure = Cooldown），冷却计时器不能被重置。
		if (f == 40)
		{
			InjectKey(Godot.Key.R, pressed: true);
		}

		if (f == 42)
		{
			InjectKey(Godot.Key.R, pressed: false);
		}

		if (f == 41)
		{
			if (world.TryGet(character.Player, out Game.Actor.SkillState ss)
				&& ss.RequestedSlot == Game.Core.SkillSlot.Signature
				&& ss.LastFailure == Game.Core.SkillCastFailure.Cooldown)
			{
				_skillProbeRSignatureRejected = true;
			}
		}

		if (f == 50)
		{
			_skillProbeSlot4Remain2 = HudRemaining(3);
		}

		// 法力基线取在两次 R 都结束、且没有新技能消耗之后：f==20 的 R 会扣 25 点，
		// 若在 f==12 取基线，差值里会混进 R 的消耗（实测 -20.60）。
		if (f == 60)
		{
			_skillProbeManaAfterDash = character.Hud.Mana.Value;
		}

		if (f == 78)
		{
			_skillProbeManaBeforeSecondDash = character.Hud.Mana.Value;
		}

		if (f == 80)
		{
			_skillProbeStartPos2 = character.PlayerPosition();
			InjectKey(Godot.Key.Shift, pressed: true);
		}

		if (f == 82)
		{
			InjectKey(Godot.Key.Shift, pressed: false);
		}

		if (f == 95)
		{
			_skillProbeDashMoved2 = System.Numerics.Vector3.Distance(character.PlayerPosition(), _skillProbeStartPos2);
		}

		if (f == 108)
		{
			_skillProbeWeaponBefore = character.CurrentWeaponId;
		}

		if (f == 110)
		{
			InjectKey(Godot.Key.Q, pressed: true);
		}

		if (f == 112)
		{
			InjectKey(Godot.Key.Q, pressed: false);
		}

		if (f == 122)
		{
			_skillProbeSlot3Remain = HudRemaining(2);
		}

		if (f == 125)
		{
			_skillProbeWeaponAfter = character.CurrentWeaponId;
		}

		if (f == 130)
		{
			InjectKey(Godot.Key.F, pressed: true);
		}

		if (f == 132)
		{
			InjectKey(Godot.Key.F, pressed: false);
		}

		if (f == 142)
		{
			_skillProbeSlot5Remain = HudRemaining(4);
		}

		if (f >= 150)
		{
			bool slot1Has = HudHas(0);
			bool slot4Has = HudHas(3);
			float manaRegen = _skillProbeManaBeforeSecondDash - _skillProbeManaAfterDash;
			// 阈值 0.3 / 0.1 为探针判据（位移下限 / 冷却计时器必须缩短的下限），非玩法数值。
			bool ok = _skillProbeDashMoved > 0.3f // arch-ok: 探针判定阈值
				&& _skillProbeDashSeen
				&& slot1Has && _skillProbeSlot1Remain > 0f
				&& _skillProbeDashMoved2 > 0.3f // arch-ok: 探针判定阈值
				&& slot4Has && _skillProbeSlot4Remain > 0f
				&& _skillProbeRSignatureRejected
				&& _skillProbeSlot4Remain2 < _skillProbeSlot4Remain - 0.1f // arch-ok: 探针判定阈值
				&& _skillProbeSlot3Remain > 0f
				&& _skillProbeSlot5Remain > 0f
				&& manaRegen > 0f
				&& !string.Equals(_skillProbeWeaponBefore, _skillProbeWeaponAfter, StringComparison.Ordinal);

			GD.Print("[SkillProbe] dashMoved=", _skillProbeDashMoved.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" dashStateSeen=", _skillProbeDashSeen,
				" dashMoved2=", _skillProbeDashMoved2.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" slot1[", DescribeHudSlot(0), "]",
				" slot3[", DescribeHudSlot(2), "]",
				" slot4[", DescribeHudSlot(3), "]",
				" slot5[", DescribeHudSlot(4), "]",
				" rRejected=", _skillProbeRSignatureRejected,
				" rRemain1=", _skillProbeSlot4Remain.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" rRemain2=", _skillProbeSlot4Remain2.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" manaRegen=", manaRegen.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" weaponBefore=", _skillProbeWeaponBefore,
				" weaponAfter=", _skillProbeWeaponAfter,
				" frames=", _skillProbeFrames,
				" ok=", ok);
			_skillProbeRequested = false;
			GetTree().Quit();
		}
	}

	/// <summary>--model-probe 预热帧数（等出生/外观套完）。</summary>
	private const int ModelProbeWarmupFrames = 30; // arch-ok: 探针预热帧数（等出生/外观套完），不是玩法数值

	/// <summary>
	/// --model-probe：等 <see cref="ModelProbeWarmupFrames"/> 帧让角色/怪物全部出生并套完外观，
	/// 然后读回 <see cref="CharacterSession.ModelViewCount"/> / WeaponViewCount / ModelFallbackCount。
	/// <para>判据：真实模型数 ≥ 角色数、武器模型数 &gt; 0、白模回退数 = 0。</para>
	/// </summary>
	private void TickModelProbe()
	{
		if (_character is null || _world is null)
		{
			_modelProbeRequested = false;
			return;
		}

		CharacterSession character = _character!;
		World world = _world!;
		if (_modelProbeFrames++ < ModelProbeWarmupFrames)
		{
			return;
		}

		int actors = 1; // 玩家
		Query enemies = world.Query<Team, ActorIdentity, Transform3>();
		enemies.ForEach<Team, ActorIdentity, Transform3>(
			(Span<Team> teams, Span<ActorIdentity> identities, Span<Transform3> transforms) =>
			{
				for (int i = 0; i < teams.Length; i++)
				{
					if (teams[i].Value == TeamId.Enemy)
					{
						actors++;
					}
				}
			});

		int models = character.ModelViewCount;
		int weaponViews = character.WeaponViewCount;
		int fallback = character.ModelFallbackCount;
		bool ok = models >= actors && weaponViews > 0 && fallback == 0;
		GD.Print("[ModelProbe] actors=", actors, " models=", models,
			" weaponViews=", weaponViews, " fallback=", fallback, " ok=", ok);
		_modelProbeRequested = false;
		GetTree().Quit(ok ? 0 : 1);
	}

	/// <summary>--hurtbox-debug-probe 最多等多少帧（约 4 秒 @60fps，足够角色/假人出生）。</summary>
	private const int HurtboxDebugProbeMaxFrames = 240; // arch-ok: 探针时序参数，不是玩法数值

	/// <summary>
	/// --hurtbox-debug-probe：等场上出现至少两个受击盒（训练房 = 玩家 + 假人），
	/// 读回调试视图的追踪数 / 胶囊数 / 小球数，用数值证明「可视化真的从 ECS 读到了东西」。
	/// <para>判据：<c>tracked &gt;= 2 &amp;&amp; capsules &gt;= 2</c>（两个角色都该是胶囊）。</para>
	/// </summary>
	private void TickHurtboxDebugProbe()
	{
		_hurtboxDebugProbeFrames++;

		int tracked = _hurtboxDebug?.TrackedCount ?? 0;
		int capsules = _hurtboxDebug?.CapsuleCount ?? 0;
		int spheres = _hurtboxDebug?.SphereCount ?? 0;

		// 出生是异步的：还没凑够两个就先等，超时如实判失败。
		if (tracked < 2 && _hurtboxDebugProbeFrames < HurtboxDebugProbeMaxFrames)
		{
			return;
		}

		bool ok = tracked >= 2 && capsules >= 2;
		GD.Print("[HurtboxDebugProbe] frames=", _hurtboxDebugProbeFrames,
			" tracked=", tracked, " capsules=", capsules, " spheres=", spheres, " ok=", ok);
		_hurtboxDebugProbeRequested = false;
		GetTree().Quit(ok ? 0 : 1);
	}

	/// <summary>近战探针的贴身距离（米）：玩家站在敌人「后方」多少米处挥击。</summary>
	private const float MeleeProbeStandoffMeters = 1.5f; // arch-ok: 探针站位（非玩法数值）

	/// <summary>近战探针进入攻击阶段后观察多少帧再结算。</summary>
	private const int MeleeProbeAttackFrames = 45; // arch-ok: 探针时序（非玩法数值）

	/// <summary>两次 Q 之间的帧数（&gt; 1 秒，避开切武器冷却）。</summary>
	private const int MeleeProbeSwapIntervalFrames = 65; // arch-ok: 探针时序（非玩法数值）

	/// <summary>最多注入几次 Q（防止死循环）。</summary>
	private const int MeleeProbeMaxSwaps = 12; // arch-ok: 探针时序（非玩法数值）

	/// <summary>总超时帧数。</summary>
	private const int MeleeProbeTimeoutFrames = 900; // arch-ok: 探针时序（非玩法数值）

	/// <summary>近战探针识别的目标武器定义 id（数据 id，不是玩法数值）。</summary>
	private const string MeleeProbeWeaponId = "club_401"; // arch-ok: 探针识别目标武器（数据 id）

	/// <summary>
	/// 近战探针：Q 轮换武器直到大棒 → 贴到假人背后 → 按住左键 → 断言「怪物掉血 + 挥击面片画过」。
	/// <para>
	/// 全部判据读运行期真状态（<see cref="CharacterSession.CurrentWeaponId"/>、<c>Health.Current</c>、
	/// <see cref="MeleeSwingFx.SwingCount"/>），不靠人看画面：近战伤害链与挥击表现任一段断开都会判红。
	/// </para>
	/// </summary>
	private void TickMeleeProbe()
	{
		if (_character is null || _world is null)
		{
			_meleeProbeRequested = false;
			return;
		}

		CharacterSession character = _character!;
		World world = _world!;
		int f = _meleeProbeFrames++;

		if (!_meleeProbeInit)
		{
			// 找离玩家最近的敌方角色（训练房里就是假人）；出生有几帧延迟，先在 f &lt; 30 内重试。
			Entity nearest = Entity.None;
			float bestSquared = float.MaxValue;
			System.Numerics.Vector3 playerPos = character.PlayerPosition();
			Query enemies = world.Query<Team, ActorIdentity, Transform3>();
			enemies.ForEach<Team, ActorIdentity, Transform3>(
				(Span<Team> teams, Span<ActorIdentity> identities, Span<Transform3> transforms) =>
				{
					for (int i = 0; i < teams.Length; i++)
					{
						if (teams[i].Value != TeamId.Enemy)
						{
							continue;
						}
						float dx = transforms[i].Position.X - playerPos.X;
						float dy = transforms[i].Position.Y - playerPos.Y;
						float dz = transforms[i].Position.Z - playerPos.Z;
						float d2 = (dx * dx) + (dy * dy) + (dz * dz);
						if (d2 < bestSquared)
						{
							bestSquared = d2;
							nearest = identities[i].Owner;
						}
					}
				});

			if (nearest.IsNone || !world.TryGet(nearest, out Health health))
			{
				if (f < 30)
				{
					return;
				}
				GD.Print("[MeleeProbe] enemy=none ok=False");
				character.ForceAimDirection(null);
				_meleeProbeRequested = false;
				GetTree().Quit(1);
				return;
			}

			_meleeProbeInit = true;
			_meleeProbeEnemy = nearest;
			_meleeProbeHpBefore = health.Current;
			_meleeProbeSwingBefore = _meleeFx?.SwingCount ?? 0;
			_meleeProbeNextQFrame = 10;
			GD.Print("[MeleeProbe] weapon=", character.CurrentWeaponId,
				" enemy=", nearest.Index,
				" hpBefore=", _meleeProbeHpBefore.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" swingBefore=", _meleeProbeSwingBefore);
		}

		// 阶段 0：Q 轮换到近战武器。
		if (_meleeProbePhase == 0)
		{
			if (f == _meleeProbeNextQFrame)
			{
				InjectKey(Godot.Key.Q, pressed: true);
				_meleeProbeQHeld = true;
				_meleeProbeQAttempts++;
				_meleeProbeReleaseFrame = f + 2;
				_meleeProbeNextQFrame = f + MeleeProbeSwapIntervalFrames;
			}
			if (f == _meleeProbeReleaseFrame)
			{
				InjectKey(Godot.Key.Q, pressed: false);
				_meleeProbeQHeld = false;
			}

			if (string.Equals(character.CurrentWeaponId, MeleeProbeWeaponId, StringComparison.Ordinal))
			{
				// 到达大棒：如果 Q 还按着（还没到 release 帧），立刻补一次释放，
				// 否则 Q 会一直按住、1s 冷却后又把武器切走。
				if (_meleeProbeQHeld)
				{
					InjectKey(Godot.Key.Q, pressed: false);
					_meleeProbeQHeld = false;
				}
				_meleeProbePhase = 1;
				_meleeProbeAttackStartFrame = f;
				GD.Print("[MeleeProbe] reachedClub hpBefore=",
					_meleeProbeHpBefore.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
					" enemy=", _meleeProbeEnemy.Index,
					" swapAttempts=", _meleeProbeQAttempts);
				PinMeleeProbePlayer(character, world);
				return;
			}

			if (_meleeProbeQAttempts >= MeleeProbeMaxSwaps || f > MeleeProbeTimeoutFrames)
			{
				GD.Print("[MeleeProbe] weapon=", character.CurrentWeaponId,
					" qAttempts=", _meleeProbeQAttempts,
					" hpBefore=", _meleeProbeHpBefore.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
					" swingSeen=False ok=False");
				character.ForceAimDirection(null);
				_meleeProbeRequested = false;
				GetTree().Quit(1);
			}
			return;
		}

		// 阶段 1：每帧重钉位置与朝向（敌人可能因 AI 漂移），按住左键直到挥击窗口度过。
		PinMeleeProbePlayer(character, world);

		if (f - _meleeProbeAttackStartFrame >= MeleeProbeAttackFrames)
		{
			character.StopSmokeFire();
			bool gotAfter = world.TryGet(_meleeProbeEnemy, out Health after);
			float hpAfter = gotAfter ? after.Current : _meleeProbeHpBefore;
			int swing = _meleeFx?.SwingCount ?? 0;
			bool swingSeen = swing > _meleeProbeSwingBefore;
			bool ok = gotAfter && hpAfter < _meleeProbeHpBefore && swingSeen;

			// 链路断点诊断：meleeSwings>0 说明前置门控过了；meleeHits=0 说明几何筛掉了目标；
			// failure 说明施放被门控拒了；phase/hitDone/dist 说明判定窗口/位置。
			string failure = "n/a";
			string phase = "n/a";
			bool hitDone = false;
			float dist = -1f;
			if (world.TryGet(character.Player, out Game.Actor.SkillState ss))
			{
				failure = ss.LastFailure.ToString();
			}
			if (world.TryGet(character.Player, out Game.Combat.WeaponState ws))
			{
				phase = ws.Phase.ToString();
				hitDone = ws.MeleeHitDone;
			}
			if (world.TryGet(_meleeProbeEnemy, out Transform3 enemyT)
				&& world.TryGet(character.Player, out Transform3 playerT))
			{
				dist = System.Numerics.Vector3.Distance(enemyT.Position, playerT.Position);
			}

			// 几何诊断（只读）：判定窗口里的攻击方向 vs 指向敌人的方向，以及目标侧的受击/阵营数据。
			System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
			string activeDirText = "n/a";
			string toEnemyText = "n/a";
			float dot = float.NaN;
			if (world.TryGet(character.Player, out Game.Combat.WeaponState wsGeo)
				&& world.TryGet(_meleeProbeEnemy, out Transform3 enemyGeo)
				&& world.TryGet(character.Player, out Transform3 playerGeo))
			{
				System.Numerics.Vector3 active = wsGeo.ActiveDirection;
				active.Y = 0f;
				if (active.LengthSquared() > 1e-6f)
				{
					active = System.Numerics.Vector3.Normalize(active);
				}
				System.Numerics.Vector3 toEnemy = enemyGeo.Position - playerGeo.Position;
				toEnemy.Y = 0f;
				if (toEnemy.LengthSquared() > 1e-6f)
				{
					toEnemy = System.Numerics.Vector3.Normalize(toEnemy);
					dot = System.Numerics.Vector3.Dot(active, toEnemy);
				}
				activeDirText = string.Format(ci, "({0:F2},{1:F2},{2:F2})", active.X, active.Y, active.Z);
				toEnemyText = string.Format(ci, "({0:F2},{1:F2},{2:F2})", toEnemy.X, toEnemy.Y, toEnemy.Z);
			}

			float hbRadius = -1f;
			float hbHeight = -1f;
			float invuln = -1f;
			bool enemyDead = false;
			string playerTeam = "n/a";
			string enemyTeam = "n/a";
			if (world.TryGet(_meleeProbeEnemy, out Hurtbox hb))
			{
				hbRadius = hb.Radius;
				hbHeight = hb.Height;
			}
			if (world.TryGet(_meleeProbeEnemy, out IncomingDamage incoming))
			{
				invuln = incoming.InvulnerableRemaining;
			}
			if (world.TryGet(_meleeProbeEnemy, out Game.Combat.DeathState death))
			{
				enemyDead = death.IsDead;
			}
			if (world.TryGet(character.Player, out Team playerTeamValue))
			{
				playerTeam = playerTeamValue.Value.ToString();
			}
			if (world.TryGet(_meleeProbeEnemy, out Team enemyTeamValue))
			{
				enemyTeam = enemyTeamValue.Value.ToString();
			}

			GD.Print("[MeleeProbe] weapon=", character.CurrentWeaponId,
				" hpBefore=", _meleeProbeHpBefore.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" hpAfter=", hpAfter.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" damage=", (_meleeProbeHpBefore - hpAfter).ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" swingSeen=", swingSeen,
				" swings=", swing - _meleeProbeSwingBefore,
				" meleeSwings=", character.MeleeArcSwings,
				" meleeHits=", character.MeleeArcHits,
				" failure=", failure,
				" phase=", phase,
				" hitDone=", hitDone,
				" dist=", dist.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" arcTargets=", character.MeleeArcTargets,
				" activeDir=", activeDirText,
				" toEnemy=", toEnemyText,
				" dot=", dot.ToString("F3", System.Globalization.CultureInfo.InvariantCulture),
				" hbRadius=", hbRadius.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" hbHeight=", hbHeight.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" invuln=", invuln.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
				" enemyDead=", enemyDead,
				" playerTeam=", playerTeam,
				" enemyTeam=", enemyTeam,
				" frames=", _meleeProbeFrames,
				" ok=", ok);
			character.ForceAimDirection(null);
			_meleeProbeRequested = false;
			GetTree().Quit(ok ? 0 : 1);
		}
	}

	/// <summary>把探针玩家钉在敌人「后方」<see cref="MeleeProbeStandoffMeters"/> 米处，并强制朝敌人。</summary>
	private void PinMeleeProbePlayer(CharacterSession character, World world)
	{
		if (!world.TryGet(_meleeProbeEnemy, out Transform3 enemyTransform)
			|| !world.TryGet(character.Player, out Transform3 playerTransform))
		{
			return;
		}

		System.Numerics.Vector3 target = enemyTransform.Position;
		playerTransform.Position = new System.Numerics.Vector3(
			target.X, target.Y, target.Z - MeleeProbeStandoffMeters);
		world.Set(character.Player, playerTransform);

		System.Numerics.Vector3 aim = target - playerTransform.Position;
		if (aim.LengthSquared() > 1e-6f)
		{
			aim = System.Numerics.Vector3.Normalize(aim);
		}
		character.InputIntentSource.ForceAimAndPrimary(new Vector3(aim.X, aim.Y, aim.Z));
		// 真实 ActorIntent 朝向由 CursorAimInputSource 用鼠标世界点覆盖内层源，headless 没有鼠标，
		// 必须同时钉住外层瞄准源，否则近战扇形会朝默认方向挥空。
		character.ForceAimDirection(aim);
	}

	/// <summary>向 Godot 输入系统注入一次真实键盘事件（physical + logical 都设，InputMap 才认）。</summary>
	private static void InjectKey(Godot.Key key, bool pressed)
	{
		Input.ParseInputEvent(new InputEventKey
		{
			Keycode = key,
			PhysicalKeycode = key,
			Pressed = pressed,
		});
	}

	private float HudRemaining(int index)
	{
		HudSkillSlot[]? skills = _character?.Hud.Skills;
		return skills is not null && index < skills.Length ? skills[index].RemainingSeconds : -1f;
	}

	private bool HudHas(int index)
	{
		HudSkillSlot[]? skills = _character?.Hud.Skills;
		return skills is not null && index < skills.Length && skills[index].HasSkill;
	}

	private string DescribeHudSlot(int index)
	{
		HudSkillSlot[]? skills = _character?.Hud.Skills;
		if (skills is null || index >= skills.Length)
		{
			return "n/a";
		}
		HudSkillSlot s = skills[index];
		return string.Concat(
			"has=", s.HasSkill,
			",ready=", s.Ready,
			",remain=", s.RemainingSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
			",key=", s.KeyLabel ?? "");
	}

	/// <summary>场上带 ProjectileMotion 的实体数（诊断用）。</summary>
	private int CountProjectileEntities()
	{
		if (_world is null)
		{
			return 0;
		}
		int count = 0;
		_world.Query<Game.Combat.ProjectileMotion, Game.Core.Ecs.Transform3>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Core.Ecs.Transform3>(
				(Span<Game.Combat.ProjectileMotion> _, Span<Game.Core.Ecs.Transform3> transforms) =>
				{
					count += transforms.Length;
				});
		return count;
	}

	/// <summary>场上「真正有视图节点」的子弹实体数（诊断：0 表示子弹隐身，见 T33）。</summary>
	private int CountProjectileViews()
	{
		if (_world is null)
		{
			return 0;
		}
		int count = 0;
		_world.Query<Game.Combat.ProjectileMotion, Game.Core.Ecs.View>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Core.Ecs.View>(
				(System.Span<Game.Combat.ProjectileMotion> _, System.Span<Game.Core.Ecs.View> views) =>
				{
					for (int i = 0; i < views.Length; i++)
					{
						if (views[i].Slot > 0)
						{
							count++;
						}
					}
				});
		return count;
	}

	/// <summary>某个射手发射的、仍活着的子弹实体数（探针用：排除假人/怪物持续开火的干扰）。</summary>
	private int CountProjectileEntitiesOf(Game.Core.Ecs.Entity shooter)
	{
		if (_world is null)
		{
			return 0;
		}
		int count = 0;
		_world.Query<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace>(
				(System.Span<Game.Combat.ProjectileMotion> _, System.Span<Game.Combat.SpawnTrace> traces) =>
				{
					for (int i = 0; i < traces.Length; i++)
					{
						if (traces[i].Source.Equals(shooter))
						{
							count++;
						}
					}
				});
		return count;
	}

	/// <summary>某个射手发射的、且已经租到视图节点的子弹数。</summary>
	private int CountProjectileViewsOf(Game.Core.Ecs.Entity shooter)
	{
		if (_world is null)
		{
			return 0;
		}
		int count = 0;
		_world.Query<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Core.Ecs.View>()
			.ForEach<Game.Combat.ProjectileMotion, Game.Combat.SpawnTrace, Game.Core.Ecs.View>(
				(System.Span<Game.Combat.ProjectileMotion> _, System.Span<Game.Combat.SpawnTrace> traces, System.Span<Game.Core.Ecs.View> views) =>
				{
					for (int i = 0; i < views.Length; i++)
					{
						if (views[i].Slot > 0 && traces[i].Source.Equals(shooter))
						{
							count++;
						}
					}
				});
		return count;
	}

	/// <summary>自检用：打印 debug 面板的当前数值（子类覆写自检输出时也要调它）。</summary>
	protected void PrintDebugPanelSelfCheck()
	{
		if (_debugPanel is null)
		{
			return;
		}

		string camOrtho = "n/a";
		string camPitch = "n/a";
		string camYaw = "n/a";
		string camDistance = "n/a";
		if (_character?.CameraSettings is CameraRigSettings cs)
		{
			System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
			camOrtho = cs.OrthoHeight.ToString("F1", ci);
			camPitch = cs.PitchDegrees.ToString("F1", ci);
			camYaw = cs.YawDegrees.ToString("F1", ci);
			camDistance = cs.Distance.ToString("F1", ci);
		}

		GD.Print("[DebugPanel] fps=", Engine.GetFramesPerSecond().ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
			" camPitch=", _camera is null ? "n/a" : _camera.GlobalRotationDegrees.X.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
			" camYaw=", _camera is null ? "n/a" : _camera.GlobalRotationDegrees.Y.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
			" casts=", _character?.CastCount ?? 0,
			" ortho=", camOrtho,
			" pitch=", camPitch,
			" yaw=", camYaw,
			" distance=", camDistance,
			" freeCam=", _freeCameraController?.IsActive == true ? "on" : "off",
			" state=", _freeCameraController?.State.ToString() ?? "Inactive",
			" git=", _gitCommit,
			" text=", _debugPanel.LastText.Replace('\n', '|'));

		if (_character is not null && _world is not null && !_character.Player.IsNone
			&& _world.TryGet(_character.Player, out Game.Core.Ecs.Transform3 t))
		{
			System.Numerics.Vector3 fwd = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, t.Rotation);
			GD.Print("[AimCheck] modelFwd=(",
				fwd.X.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), ",",
				fwd.Z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture), ")",
				" worldYawDeg=", (MathF.Atan2(fwd.X, fwd.Z) * 180f / MathF.PI).ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" hudAimDeg=", _character.Hud.AimAngleDeg.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
				" mouse=", GetViewport().GetMousePosition(),
				" camBasisY=", _camera is null ? "n/a" : _camera.GlobalBasis.Y.ToString());
		}
	}

	/// <inheritdoc />
	public override void _Process(double delta)
	{
		// 走查输入：必须先于 Tick 写进意图源（Tick 内部才采样意图）。
		_drive?.Tick((float)delta);
		if (_drive is not null)
		{
			_driveElapsed += (float)delta;
		}

		if (_character is not null)
		{
			// ghost-probe 用固定步长：headless 下 _Process 会跑到几千帧/秒，
			// 用真实 delta 的话 240 帧也走不完一次子弹寿命（探针会永远等不到到期）。
			float tickDelta = _smoothProbeRequested ? 1f / 144f
				: _ghostProbeRequested || _aimRayProbeRequested || _skillProbeRequested || _clickProbeRequested || _hitFlashProbeRequested || _weaponChainProbeRequested || _meleeProbeRequested || _feedbackProbeRequested || _animProbeRequested || _monsterAnimProbeRequested || _monsterCombatProbeRequested || _damageNumberProbeRequested || _damageNumberShotRequested ? 1f / 60f
				: (float)delta;
			_character.Tick(tickDelta);
			// 飘字与会话共用同一个步长：headless 下渲染 delta 不可信，探针才能按固定时间轴断言。
			_damageNumbers?.Tick(tickDelta);
			// 命中体积可视化：在 ECS 本帧位置写完后再采样，画出来的才是当帧几何。
			_hurtboxDebug?.Tick();
		}

		// 截图模式优先并直接接管：生成 → 等弹入完成 → 存图 → 退出，不跑其它探针。
		if (_damageNumberShotRequested)
		{
			TickDamageNumberShot();
			return;
		}

		// 近战挥击面片：会话 Tick 之后读本帧的「判定窗口内攻击者」，画/回收占位面片。
		if (_meleeFx is not null && _character is not null)
		{
			_meleeFx.Refresh(_character);
		}

		// 怪物头顶 HUD：会话 Tick 之后读本帧最新的血量/位置。
		if (_mobHud is not null && _character is not null)
		{
			_mobHud.Refresh(_character);
		}

		_freeCameraController?.Tick((float)delta);

		// 相机自检：会话 Tick 之后读相机节点；探针自己会打印
		// 「[camera-probe] === 结果: N 项检查, M 失败 ===」，跑完以失败条数决定退出码。
		if (_cameraProbe is not null && !_cameraProbe.Finished && _cameraProbe.Tick())
		{
			GetTree().Quit(_cameraProbe.Failures == 0 ? 0 : 1);
			return;
		}

		if (_clickProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickClickProbe();
		}

		if (_hitFlashProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickHitFlashProbe();
		}

		if (_aimRayProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickAimRayProbe();
		}

		if (_feedbackProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickFeedbackProbe();
		}

		if (_animProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickAnimProbe();
		}

		if (_monsterAnimProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickMonsterAnimProbe();
		}

		if (_monsterCombatProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickMonsterCombatProbe();
		}

		if (_ghostProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickGhostProbe();
		}

		if (_smoothProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickSmoothProbe();
		}

		if (_skillProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickSkillProbe();
		}

		if (_meleeProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickMeleeProbe();
		}

		if (_modelProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickModelProbe();
		}

		if (_weaponChainProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickWeaponChainProbe();
		}

		if (_damageNumberProbeRequested && _character is not null && !_character.Player.IsNone)
		{
			TickDamageNumberProbe();
		}

		if (_hurtboxDebugProbeRequested)
		{
			TickHurtboxDebugProbe();
		}

		RefreshDebugPanel();

		// 走查采样：每帧记一下子弹（新出现 = 射了一发；落地时离假人够近 = 打中了附近）。
		if (_drive is not null)
		{
			SampleWalk((float)delta);
		}

		if (_selfCheckFrames > 0)
		{
			_selfCheckFrames--;
			if (_selfCheckFrames == 0)
			{
				EmitSelfCheck();
			}
		}

		_frameCount++;
		if (delta > _maxFrameSeconds)
		{
			_maxFrameSeconds = delta;
		}

		// 一帧长到能把时间轴的一大段跨过去 = 这次走查的输入本身就不完整（无头默认不渲染，帧率极低）。
		// 判「测不了」而不是「走不动」：让机器说测不了，比给它判个假的结论诚实。
		// ⚠ 不能当场收口：引擎要跑完几帧才把窗口建起来并进入渲染回路，开头那几帧天生很粗。
		//   只在「时间轴还没走完」时标记，等真正收口那一刻再看标记（EmitWalkReport 用三态结论）。
		if (_drive is not null && _driveElapsed < WalkTimelineSeconds && delta >= WalkMaxFrameSeconds)
		{
			_walkInconclusive = true;
		}


		if (_walkEndFrames > 0)
		{
			_walkEndFrames--;
			if (_walkEndFrames == 0)
			{
				EmitWalkReport();
			}
		}
	}

	/// <summary>走查的字符串结果（报告与 <c>user://</c>，截图脚本读它判断过不过）。</summary>
	public static string WalkResultPath => "user://training_room_walk_result.txt";

	private int _lastShotSeen;

	/// <summary>本场景跑过的帧数（诊断心跳用）。</summary>
	private int _frameCount;

	/// <summary>时间轴起点（走查第一次推进时的秒数）：驱动一旦创建，时间就从这里累计。</summary>
	private float _driveElapsed;

	/// <summary>
	/// 走查采样（每帧）：
	/// <list type="number">
	/// <item><b>出新弹</b>：本帧子弹数比上帧多 = 刚才真的射了一发（按住左键会被射击冷却限制成「每 0.15 s 一发」，不在这里数）；</item>
	/// <item><b>打中附近</b>：每颗子弹这一帧第一次离假人这么近，记一次命中判定；</item>
	/// <item><b>结算</b>：时间轴走完后还得等子弹飞完（它们要 1 秒左右才到远处的假人），等够再出报告。</item>
	/// </list>
	/// </summary>
	private void SampleWalk(float deltaSeconds)
	{
		if (_walkReported)
		{
			return;
		}

		if (_character is null || _world is null)
		{
			return;
		}

		Entity player = _character.Player;
		int shots = 0;
		int hits = 0;
		Entity dummy = _dummy;
		System.Numerics.Vector3 dummyPos = dummy.Equals(Entity.None)
			? default
			: _world.Get<Transform3>(dummy).Position;
		float radiusSquared = DummyHitRadiusMeters * DummyHitRadiusMeters;

		// ★ 2026-11-11（ARCH §26.5）：子弹的唯一真源从 Game.Combat.Projectile 改为
		//   DamageProfile（+ ProjectileMotion 表示"这是一颗会飞的产物"）。旧组件已废弃。
		Query projectiles = _world.Query<DamageProfile, ProjectileMotion, Transform3>();
		projectiles.ForEach<DamageProfile, ProjectileMotion, Transform3>((Span<DamageProfile> ps, Span<ProjectileMotion> ms, Span<Transform3> ts) =>
		{
			for (int i = 0; i < ps.Length; i++)
			{
				_ = ms;
				// 阵营要读 Team 组件（旧组件的 Team 字段已迁出）。
				if (!_world.TryGet(ps[i].Owner, out Team bulletTeam) || bulletTeam.Value != TeamId.Player)
				{
					continue;
				}
				shots++;
				if (!dummy.Equals(Entity.None)
					&& (ts[i].Position - dummyPos).LengthSquared() <= radiusSquared)
				{
					hits++;
				}
			}
		});

		if (shots > _lastShotSeen)
		{
			_shotsSeen += shots - _lastShotSeen;
		}
		_lastShotSeen = shots;
		_shotsHitDummy = Math.Max(_shotsHitDummy, hits);

		// ★ 用「结算倒计时是否已被排上」判断：_walkEndFrames 初值为 -1，写成不等于 0 的话条件恒成立，后面的 return 永远不会执行。
		//   症状是时间轴早已 finished=True、子弹不停往外出（输入停在'按住开火'那一帧），结算永远排不上 —— 无头跑不出来。
		bool settling = _walkEndFrames > 0;
		if (_drive is null || !_drive.Finished || settling)
		{
			return;
		}

		// 时间轴走完：再等一会儿让最后几发子弹飞到假人，然后出报告。
		_walkEndFrames = (int)MathF.Round(WalkSettleSeconds / MathF.Max(deltaSeconds, 0.001f));
		GD.Print("[训练房 走查] 时间轴走完，", WalkSettleSeconds, " s 后结算。");
	}

	/// <summary>时间轴走完后等子弹落地的秒数。</summary>
	private const float WalkSettleSeconds = 1.5f; // arch-ok: 自检时序参数（等弹时间），非玩法数值

	/// <summary>走查报告：位移 / 射出数 / 打中 / 假人是否还在原地（白模不动）。</summary>

	private void EmitWalkReport()
	{
		_walkEndFrames = -1;
		_walkReported = true;
		if (_character is null || _world is null)
		{
			return;
		}

		System.Numerics.Vector3 end = _character.PlayerPosition();
		System.Numerics.Vector3 d = end - _walkStartPos;
		float moved = MathF.Sqrt((d.X * d.X) + (d.Z * d.Z));
		bool walked = moved >= WalkMinimumMeters;
		bool fired = _shotsSeen > 0;
		bool hit = _shotsHitDummy > 0;

		// 假人「原地不动」= 它还在出生点（不是「离房间中心多远」：出生点由场景布局决定，
		// 布局改了判定就跟着错，会把一件正常的事报成失败）。
		System.Numerics.Vector3 dummyPos = _dummy.Equals(Entity.None)
			? default
			: _world.Get<Transform3>(_dummy).Position;
		float dummyDrift = _dummy.Equals(Entity.None)
			? float.MaxValue
			: System.Numerics.Vector2.Distance(
				new System.Numerics.Vector2(dummyPos.X, dummyPos.Z),
				new System.Numerics.Vector2(0f, PlayerSpawnZ - DummyAheadMeters));
		bool dummyDriftOk = dummyDrift < WalkDummyMaxDriftMeters;

		string summary = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			"walked={0} moved={1:F2}m frameMax={10:F3}s from=({2:F2},{3:F2}) to=({4:F2},{5:F2}) shots={6} hitsNearDummy={7} dummyDriftOk={8} dummyDrift={9:F2}m",
			walked, moved,
			_walkStartPos.X, _walkStartPos.Z, end.X, end.Z,
			_shotsSeen, _shotsHitDummy, dummyDriftOk, dummyDrift, _maxFrameSeconds);
		bool ok = walked && fired && (!WalkRequiresDummyChecks || (hit && dummyDriftOk));
		// 三态：测不了 ≠ 不通过。输入被抽帧抽掉时判 FAIL，会把环境问题记成功能坏了。
		string verdict = _walkInconclusive ? "INCONCLUSIVE" : (ok ? "PASS" : "FAIL");

		// 诊断（定位「意图 → MoveIntent → Velocity → Transform3」哪一段是 0）：
		//   drive    = 宿主补位写进 MoveIntent 之前的原始意图 / 算出的世界方向；
		//   ai       = 玩家实体上 ActorIntent 组件的原始值；
		//   moveIntentVel/moveMag = MoveAimSystem 之前的输入速度；
		//   vel      = MoveAimSystem 之后由移动系统写出的速度；
		//   hasAim   = 没有 AimTarget 时 MoveAimSystem 整只跳过（速度都不写）。
		Entity player = _character.Player;
		string driveText = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			"({0:F3},{1:F3}) world=({2:F3},{3:F3},{4:F3})",
			_character.LastDriveX, _character.LastDriveY,
			_character.LastMoveWorld.X, _character.LastMoveWorld.Y, _character.LastMoveWorld.Z);

		string aiText = _world.TryGet(player, out ActorIntent intent)
			? string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F3},{1:F3})", intent.MoveX, intent.MoveY)
			: "n/a";

		bool hasMoveIntent = _world.TryGet(player, out MoveIntent mi);
		string moveIntentVelText = hasMoveIntent
			? string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F3},{1:F3},{2:F3})", mi.Velocity.X, mi.Velocity.Y, mi.Velocity.Z)
			: "n/a";
		string moveMagText = hasMoveIntent
			? mi.Magnitude.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
			: "n/a";

		string velText = _world.TryGet(player, out Velocity v)
			? string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F3},{1:F3},{2:F3})", v.Linear.X, v.Linear.Y, v.Linear.Z)
			: "n/a";

		bool hasAim = _world.Has<AimTarget>(player);

		string text = summary
			+ " drive=" + driveText
			+ " ai=" + aiText
			+ " moveIntentVel=" + moveIntentVelText
			+ " moveMag=" + moveMagText
			+ " vel=" + velText
			+ " hasAim=" + (hasAim ? "true" : "false")
			+ " playerIdx=" + player.Index
			+ " pipeline=[" + _character.PipelineDiagnostics + "]"
			+ " moveSpeed=" + _character.PlayerStat(StatId.MoveSpeed).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
			+ " accelTime=" + _character.PlayerStat(StatId.MoveAccelTime).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
			+ " skippedKeys=" + (_drive?.SkippedCount ?? 0);
		GD.Print("[训练房 走查] " + verdict + " " + text);
		GD.Print("[Feedback] ", _character?.Feedback?.Summary ?? "none");

		using FileAccess file = FileAccess.Open(WalkResultPath, FileAccess.ModeFlags.Write);
		if (file is not null)
		{
			file.StoreString(verdict + " " + text + "\n");
		}
		if (!ok && !_walkInconclusive)
		{
			GD.PushWarning("[训练房 走查] 走查未通过：" + text);
		}

		// 走查是「一次性」的：跑完就退出（无头循环下由截图/CI 脚本用 --quit-after 兜底）。
		if (System.Environment.GetCommandLineArgs() is { } args)
		{
			foreach (string arg in args)
			{
				if (string.Equals(arg, "--quit-on-walk", StringComparison.Ordinal))
				{
					GetTree().Quit(ok ? 0 : 1);
					return;
				}
			}
		}
	}

	/// <inheritdoc />
	public override void _ExitTree()
	{
		// 先退订飘字（不依赖节点释放顺序），再解散会话。
		_damageNumbers?.Dispose();
		_damageNumbers = null;
		_hurtboxDebug?.Dispose();
		_hurtboxDebug = null;
		_character?.Dispose();
		_character = null;
	}

	// ─────────────────────────────────────────────────────────────
	// 场地
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 建「灰色房间」：棋盘格地板 + 四面墙。
	/// <para>
	/// 地板按格逐块 <see cref="MeshInstance3D"/>，深/浅灰按 <c>(x + z) % 2</c> 交替——这就是「斑马网格」。
	/// 用<b>逐格</b>而不是一张贴图：格数一变贴图就要重画，逐格只改循环次数，且格线天然对齐。
	/// </para>
	/// </summary>
	protected virtual void BuildGround()
	{
		Node3D root = new() { Name = GroundRootName };
		AddChild(root);

		float cell = CellMeters;
		int cells = RoomCells;
		float half = cells * cell * 0.5f;

		StandardMaterial3D lightMat = MakeGrayMaterial(FloorLightness);
		StandardMaterial3D darkMat = MakeGrayMaterial(FloorLightness * CheckerShade);
		StandardMaterial3D wallMat = MakeGrayMaterial(WallLightness);

		// ── 地板：逐格棋盘 ──
		// 稍微薄一点的盒子而不是 PlaneMesh：Plane 是单面的，侧看会消失；盒子从任何角度都对。
		float slabThickness = cell * 0.05f; // arch-ok: 表现参数（地板厚度相对格边长）
		for (int x = 0; x < cells; x++)
		{
			for (int z = 0; z < cells; z++)
			{
				bool dark = ((x + z) & 1) == 1;
				MeshInstance3D slab = new()
				{
					Name = "Floor_" + x + "_" + z,
					Mesh = new BoxMesh { Size = new Vector3(cell, slabThickness, cell) },
					MaterialOverride = dark ? darkMat : lightMat,
					Position = new Vector3(
						(-half) + (x * cell) + (cell * 0.5f),
						-slabThickness * 0.5f,
						(-half) + (z * cell) + (cell * 0.5f)),
				};
				root.AddChild(slab);
			}
		}

		// ── 四面墙 ──
		// 墙立在地板外侧，长度取「房间全长 + 墙厚」把四个角封住，不留缝。
		float spanFull = (cells * cell) + WallThickness;
		float wallY = WallHeightMeters * 0.5f;
		BuildWall(root, "Wall_North", new Vector3(spanFull, WallHeightMeters, WallThickness),
			new Vector3(0f, wallY, -half - (WallThickness * 0.5f)), wallMat);
		BuildWall(root, "Wall_South", new Vector3(spanFull, WallHeightMeters, WallThickness),
			new Vector3(0f, wallY, half + (WallThickness * 0.5f)), wallMat);
		BuildWall(root, "Wall_West", new Vector3(WallThickness, WallHeightMeters, cells * cell),
			new Vector3(-half - (WallThickness * 0.5f), wallY, 0f), wallMat);
		BuildWall(root, "Wall_East", new Vector3(WallThickness, WallHeightMeters, cells * cell),
			new Vector3(half + (WallThickness * 0.5f), wallY, 0f), wallMat);
	}

	protected static void BuildWall(Node3D root, string name, Vector3 size, Vector3 position,
		StandardMaterial3D material)
	{
		MeshInstance3D wall = new()
		{
			Name = name,
			Mesh = new BoxMesh { Size = size },
			MaterialOverride = material,
			Position = position,
		};
		root.AddChild(wall);
	}

	/// <summary>灰阶材质：<paramref name="lightness"/> 越小越黑，1 = 白。</summary>
	protected static StandardMaterial3D MakeGrayMaterial(float lightness)
	{
		float v = Math.Clamp(lightness, 0f, 1f);
		return MakeSolidMaterial(new Color(v, v, v));
	}

	/// <summary>纯色材质（房间统一走哑光，避免高光把灰阶打出斑点）。</summary>
	protected static StandardMaterial3D MakeSolidMaterial(Color albedo)
	{
		return new StandardMaterial3D
		{
			AlbedoColor = albedo,
			Roughness = SurfaceRoughness,
			Metallic = 0f,
		};
	}

	/// <summary>假人配色（中灰，跟房间冷灰、玩家蓝都拉开，一眼能分出「这不是墙、也不是我」）。</summary>
	private const string DummyColorHex = "#B8B8B8"; // arch-ok: 表现参数（假人白模配色），非玩法数值

	// ─────────────────────────────────────────────────────────────
	// 自检
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 无头自检：把「房间建出来没有、假人出生没有、两个角色分到视图没有、HUD 在不在」写进日志与 <c>user://</c>。
	/// <para>
	/// agent 与 CI 里没有眼睛看画面，「没报错」不等于「东西真的在」——
	/// 这里数的是<b>世界与场景树里真实存在的实体/节点</b>，不是「我写了 Spawn 所以它一定在」。
	/// 角色「有实体但没视图节点」正是历史上「人物隐形、屏幕上只剩 HUD」的形态，所以视图号也要数。
	/// </para>
	/// </summary>
	protected virtual void EmitSelfCheck()
	{
		Node3D? ground = GetNodeOrNull<Node3D>(GroundRootName);
		int floors = 0;
		int walls = 0;

		if (ground is not null)
		{
			foreach (Node child in ground.GetChildren())
			{
				if (child is not MeshInstance3D mesh)
				{
					continue;
				}
				if (mesh.Name.ToString().StartsWith("Floor_", StringComparison.Ordinal))
				{
					floors++;
				}
				else if (mesh.Name.ToString().StartsWith("Wall_", StringComparison.Ordinal))
				{
					walls++;
				}
			}
		}

		int expectedFloors = RoomCells * RoomCells;
		int expectedWalls = WallCount;

		// 角色：玩家（会话持有）+ 假人（第一个不是玩家的角色实体，见 SpawnDummy 的说明）。
		int heroView = _character?.ViewSlotOf(_character.Player) ?? 0;
		int dummyView = 0;
		if (_character is not null && _world is not null)
		{
			Entity dummy = FirstEnemyActor();
			_dummy = dummy;
			dummyView = _character.ViewSlotOf(dummy);
		}
		bool heroOk = _character is not null && _character.Player != Entity.None;
		bool dummyOk = dummyView > 0;
		bool viewsOk = CountActorGuests() == ActorCount;
		bool hudOk = _character is not null && _character.HudSubmitCount > 0;

		bool ok = floors == expectedFloors && walls == expectedWalls && dummyOk && heroOk && viewsOk && hudOk;

		string summary = string.Format(
			System.Globalization.CultureInfo.InvariantCulture,
			"room={0}x{1} cells cell={2:F1}m floors={3}/{4} walls={5}/{6} hero={7} view={8} dummy={9} dummyView={10} actors={11}/{12} hud={13}/{14}",
			RoomCells, RoomCells, CellMeters,
			floors, expectedFloors,
			walls, expectedWalls,
			heroOk,
			heroView,
			dummyOk,
			dummyView,
			CountActorGuests(), ActorCount,
			hudOk,
			_character?.HudSubmitCount ?? 0);
		GD.Print("[训练房 自检] " + summary);

		PrintDebugPanelSelfCheck();

		if (!ok)
		{
			GD.PushWarning("[训练房 自检] 场景不完整：" + summary);
		}
		if (!heroOk)
		{
			GD.PushWarning("[训练房 自检] 人物没有出生（CharacterSession.Player 为空）");
		}

		using FileAccess file = FileAccess.Open("user://training_room_selfcheck.txt", FileAccess.ModeFlags.Write);
		if (file is not null)
		{
			file.StoreString(summary + "\n");
		}
	}

	/// <summary>
	/// 世界里第一个「阵营 = 敌方」的角色实体（训练房里就是那只假人；没有返回 <see cref="Entity.None"/>）。
	/// <para>
	/// 为什么按阵营数而不是缓存出生后的实体号：实体号由装配系统在出生时才确定，
	/// 场景里缓存一个「以为会是它」的号，等于赌系统实现不变——换个装配顺序就变成查一个不存在的实体。
	/// </para>
	/// </summary>
	private Entity FirstEnemyActor()
	{
		if (_world is null)
		{
			return Entity.None;
		}
		Entity found = Entity.None;
		Query enemies = _world.Query<Team, ActorIdentity>();
		enemies.ForEach<Team, ActorIdentity>((Span<Team> teams, Span<ActorIdentity> identities) =>
		{
			for (int i = 0; i < teams.Length; i++)
			{
				if (teams[i].Value == TeamId.Enemy)
				{
					found = identities[i].Owner;
					return;
				}
			}
		});
		return found;
	}

	/// <summary>数本场景视图池（<c>Views</c> 根节点）下当前可见的角色视图节点数（幽灵节点 / 没分到视图都会让这个数不对）。
	/// <c>Views</c> 根下除角色视图壳外还挂着纯表现节点（子弹销毁特效池），它不是角色，必须排除，否则计数恒多 1。</summary>
	private int CountActorGuests()
	{
		Node3D? views = GetNodeOrNull<Node3D>("Views");
		if (views is null)
		{
			return 0;
		}
		int count = 0;
		foreach (Node child in views.GetChildren())
		{
			if (child is Node3D node && node is not ProjectileDespawnFx && node.Visible && node.GetChildCount() > 0)
			{
				count++;
			}
		}
		return count;
	}
}

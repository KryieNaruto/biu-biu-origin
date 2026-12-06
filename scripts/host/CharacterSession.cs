using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Animation;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Core.Feedback;
using Game.Core.Handles;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Data;
using Game.Data.Content;
using Game.Host.Bridge;
using Game.Host.Composition;
using Game.Host.Control;
using Game.Host.Presentation;
using Game.Skill;
using Game.UI;
using Godot;

namespace Game.Host;

/// <summary>
/// 一个人物的**运行时装配根**：把「数据层的装配清单」变成「世界里能跑、屏幕上有 HUD、相机跟着走」的角色。
/// <para>
/// <b>这是本项目第一个真正意义上的「组合根」</b>。之前 <c>DungeonDebugScene</c> 只跑了内核冒烟（子弹飞来飞去），
/// 玩家角色从未真正出生。这里要回答三个问题：
/// <list type="number">
/// <item><b>角色怎么出生</b>：<c>CharacterContentSet.Assemblies</c> 里的一行变体 → <c>ActorSpawnRequest</c>
/// → <see cref="ActorSpawnQueue"/> → <see cref="ActorAssemblySystem"/>（PreUpdate）→ 实体。宿主不直接
/// 碰 <c>World.Create</c>（J5）。</item>
/// <item><b>为什么组件能跑起来</b>：变体的模块集合（<c>CharacterModuleSet</c>）决定往管线里
/// <c>AddModule</c> 哪些系统 —— 移动/瞄准/射击是**按需拼上去的**，不是硬编码序列。</item>
/// <item><b>为什么加一个变体只用改数据</b>：本类只在构造函数里读一遍装配清单，其余每帧逻辑对"哪个变体"
/// 完全无感。加 <c>test_hero_lucky</c> 的时候这里 0 行改动（规则7）。</item>
/// </list>
/// </para>
/// <para>
/// <b>为什么它不是 Node</b>：它组合的是"节点（相机/准星/HUD）+ 纯数据（世界/管线）"两半，
/// 做成 Node 会让生命周期与场景树纠缠（谁先 _Ready、谁负责 _ExitTree）。这里改成显式
/// <see cref="Tick"/> / <see cref="Dispose"/>，由 <c>DungeonDebugScene</c> 在固定位置调用，
/// 顺序一目了然，也让"这帧到底做了什么"可以在日志里一行一行读出来。
/// </para>
/// <para>
/// <b>引擎边界</b>：本文件在 <c>scripts/host/</c>，是唯一允许 <c>using Godot</c> 的地方（J4）。
/// 世界、管线、系统全部来自 <c>scripts/core|actor|combat|skill</c>，它们不认识 Godot。
/// </para>
/// </summary>
public sealed class CharacterSession : IDisposable
{
	private readonly Node3D _owner;
	private readonly World _world;
	private readonly AppEvents? _appEvents;
	private readonly CharacterContentSet _content;
	private readonly CharacterAssemblyOf<SkillLoadout> _assembly;
	private readonly GodotCameraProvider _cameraProvider;
	private readonly GameViewOptions _viewOptions;

	private readonly ActorSpawnQueue _spawnQueue = new ActorSpawnQueue();
	private readonly ActorIntentSystem _intentSystem;
	/// <summary>宿主侧技能包集：把数据行翻译成真技能（数据层只能放占位）。</summary>
	/// <summary>
	/// 宿主侧技能包集（把数据行翻译成真技能）。
	/// <para>
	/// ★ 2026-11-11（captain 裁定 b）：工厂必须拿到 <see cref="IWeaponContractSource"/> ——
	/// 射击技能的伤害/弹速/射程来自 combat 契约，不是实体上的快照组件。内容源在构造期注入。
	/// </para>
	/// </summary>
	private readonly ContentSkillSet _skillSet;
	/// <summary>武器契约来源：技能工厂与装配系统（弹匣容量）共用同一个实例。</summary>
	private readonly IWeaponContractSource _weaponContracts;
	private readonly SkillLoadoutRegistry _runtimeLoadouts = new SkillLoadoutRegistry();
	private SkillLoadout _playerLoadout;
	private readonly StatSnapshotTable _stats;
	private readonly ActorStatReader _statReader;

	private SystemPipeline? _pipeline;
	private ActorAssemblySystem? _assemblySystem;
	/// <summary>武器数值来源（玩家出生装备 / 怪物天生武器都由它解析；见 <see cref="ContentWeaponStatsSource"/>）。</summary>
	private ContentWeaponStatsSource? _weaponStatsSource;
	private SkillCastSystem? _skillCast;
	private SessionSkillContext? _skillContext;
	private ImpactEventSystem? _impacts;
	private HitDetectionSystem? _hitDetection;
	/// <summary>弹射选敌的目标池（与 <see cref="TargetPoolSystem"/> 共用同一个实例）。</summary>
	private TargetPool? _targetPool;
	/// <summary>目标池每固定步重建（必须排在命中检测之前）。</summary>
	private TargetPoolSystem? _targetPoolSystem;
	private IncomingDamageSystem? _incomingDamage;
	private DamageResolutionSystem? _damageResolution;
	private LifespanSystem? _lifespan;

	/// <summary>非持久物件死亡回收（子弹/特效置死后真正销毁，见 <see cref="TransientReclaimSystem"/>）。</summary>
	private TransientReclaimSystem? _reclaim;

	/// <summary>
	/// combat 内容首帧解析的确定性随机种子（结构性常量，不是玩法数值）。
	/// <para>为什么是常量而不是 <c>Time.GetTicksUsec()</c>：战斗内容的规则值（<c>rand:</c>）必须可回放，
	/// 而"这次运行抽到了哪个数"不该随启动时刻变化（ARCH §10 R9：同 seed 同结果）。</para>
	/// </summary>
	private const int CombatContentSeed = 0x0C0B47; // arch-ok: 确定性随机种子（结构性常量），不是玩法数值

	/// <summary>子弹推进（仅在注入了 combat 内容源时注册；见 Install 的 ⑤）。</summary>
	private ProjectileMotionSystem? _projectileMotion;

	private ProjectileExpireBuffer? _projectileExpires;
	private AffixTriggerSystem? _affixTrigger;

	/// <summary>武器触发门控（把 Trigger/FireDelay/ChargeTime 兑现成开火授权；仅在注入 combat 内容源时注册）。</summary>
	private WeaponTriggerSystem? _weaponTrigger;

	/// <summary>近战扇形判定（按 WeaponState 阶段驱动；仅在注入 combat 内容源时注册）。</summary>
	private MeleeArcSystem? _meleeArc;

	/// <summary>
	/// 内容铸造器（造子弹/角色/特效的唯一入口）。Install 里初始化；技能命令门面在<b>调用时</b>取它
	/// （构造 <see cref="SessionSkillContext"/> 时它还没建好，所以走委托而不是直接引用）。
	/// </summary>
	private ContentSpawner? _spawner;

	/// <summary>
	/// 词条动作执行器（T208）：Reload 词条需要它把当前武器备弹补满。
	/// <para>与 <see cref="_spawner"/> 同处创建；技能工厂通过延迟委托取它（构造工厂时它还没建好）。</para>
	/// </summary>
	private AffixActionExecutor? _affixExecutor;

	/// <summary>
	/// combat 内容源（<c>data/generated/combat.json</c> → <c>ContentIndex</c>）。<c>null</c> = 本会话没有 combat 内容，
	/// 子弹不会推进（会在 Build 之前打一次警告，**不静默**）。
	/// </summary>
	private readonly ContentSet _combatContent;

	/// <summary>
	/// 「说了要装、实际没装」的系统名清单（**由差集求得，不是手写计数**）。
	/// <para>
	/// <b>为什么必须是差集</b>（captain 裁定 1）：<c>GD.PushWarning</c> 在无头 CI 里没人看，而手写的
	/// <c>++</c> 永远会对 —— 两者都等于"说了但没人查"。唯一可靠的判据是
	/// 「<see cref="CombatPipelinePlan"/> 声明该装的」相对「管线里实际 <c>Contains</c> 的」求差。
	/// </para>
	/// <para>
	/// 用例断言两向：接了 combat 内容源 ⇒ 本清单**为空**；没接 ⇒ **非空**（且必须含
	/// <see cref="ProjectileMotionSystem"/>，因为它是唯一依赖内容源的系统）。
	/// </para>
	/// </summary>
	private IReadOnlyList<string> _missingRequiredSystems = Array.Empty<string>();

	/// <summary>
	/// 「声明该装、实际没装」的系统名（差集结果；空 = 健康）。见 <see cref="_missingRequiredSystems"/>。
	/// </summary>
	public IReadOnlyList<string> MissingRequiredSystems => _missingRequiredSystems;

	/// <summary>幸运闪屏累计触发次数（探针用；未装配表现层时为 0）。</summary>
	public int LuckyFlashCount => _screenFlash?.LuckyFlashCount ?? 0;

	/// <summary>幸运闪屏历史峰值不透明度（探针用；闪屏结束后仍可读到）。</summary>
	public float LuckyFlashPeakAlpha => _screenFlash?.PeakAlpha ?? 0f;

	private DashSystem? _dashSystem;

	private MoveAimSystem? _moveAim;
	private ScreenMoveIntentSystem? _screenMove;
	/// <summary>AI 移动：读 <c>AiTarget</c> 写 <c>MoveIntent</c>（与玩家共用 MoveAim/Movement 这条链）。</summary>
	private AiLocomotionSystem? _aiLocomotion;
	private AimAtCursorSystem? _aimAtCursor;
	private FixedFramePipeline? _fixed;
	private TransformBridge? _transformBridge;
	/// <summary>本会话的视图池（与 <see cref="VisualBridge"/> / <see cref="ActorViewDirector"/> 同一个实例）。</summary>
	private ViewRegistry? _views;
	private VisualBridge? _visualBridge;
	/// <summary>子弹销毁特效池（子弹视图被回收时播放；挂在 <c>Views</c> 根节点下）。</summary>
	private ProjectileDespawnFx? _despawnFx;
	/// <summary>角色 / 怪物受击与死亡特效导演（订阅事件，读外观包；T198）。</summary>
	private ActorFxDirector? _actorFx;
	private Query _viewQuery = null!;
	/// <summary>
	/// 「<c>View</c> + <c>ViewAppearance</c>」的自有查询（与 <see cref="_viewQuery"/> 分开）。
	/// <para>
	/// <c>ActorViewDirector.ApplyAll</c> 内部走的是 <c>ForEach&lt;View, ViewAppearance&gt;</c>，而 <c>ForEach</c>
	/// 只在**本查询匹配的 archetype** 里找这两列。拿 <c>Transform3 + View</c> 的查询去调，逐个 archetype
	/// 都被跳过 —— 实体明明有外观组件，视图节点却永远是个空壳（症状：人物看不见，屏幕上只剩 HUD 准星）。
	/// </para>
	/// </summary>
	private Query _appearanceQuery = null!;
	/// <summary>怪物调试查询（首次采集时建立，之后每帧复用，避免反复构造查询）。</summary>
	private Query? _monsterDebugQuery;
	/// <summary>「可受击目标」查询：光标射线找最近的敌对胶囊（首次建立后复用）。</summary>
	private Query? _aimTargetQuery;
	/// <summary>目标探针的缓存委托（避免每帧新建闭包）。</summary>
	private SpanAction<IncomingDamage, Hurtbox, Team, Transform3>? _aimTargetAction;
	/// <summary>本帧探针输入（委托不带参数，读这些字段）。</summary>
	private System.Numerics.Vector3 _aimRayOrigin;
	private System.Numerics.Vector3 _aimRayDirection;
	private float _aimRayMaxDistance;
	/// <summary>本帧探针输出。</summary>
	private System.Numerics.Vector3 _aimHitPoint;
	private float _aimHitFraction;
	private TeamId _aimProbeTeam;
	/// <summary>「WeaponState + Transform3」查询：近战挥击面片据此找出判定窗口内的攻击者（首次建立后复用）。</summary>
	private Query? _meleeSwingQuery;
	/// <summary>近战挥击表现的确定性随机源（结构性种子，不是玩法数值）。</summary>
	private readonly IRandomProvider _meleeVisualRandom = new DeterministicRandom(0x5EED); // arch-ok: 确定性随机种子（结构性常量），不是玩法数值
	/// <summary>「<c>IncomingDamage</c> + <c>View</c>」查询：视图层据此把受击闪白变成可见的材质切换。</summary>
	private Query _incomingViewQuery = null!;
	private HostEventSink? _eventSink;
	private TopDownCameraRig? _cameraRig;
	/// <summary>俯视跟随相机是否被外部停用（调试自由漫游 / 过场 / 截图）。见 <see cref="SuspendFollowCamera"/>。</summary>
	private bool _followCameraSuspended;
	/// <summary>下一帧把相机硬贴到玩家身上（一次性；见 <see cref="SnapCameraToPlayer"/>）。</summary>
	private bool _snapCameraOnce;
	private ActorViewDirector? _viewDirector;
	/// <summary>
	/// 动画导演（表现层：状态机 + 有片段才播）。
	/// <para>与 <see cref="_viewDirector"/> 共用同一个视图池与同一份表现参数；白模阶段它只维护状态，
	/// 找不到 <c>AnimationPlayer</c> 时静默降级（见 <see cref="ActorAnimationDirector"/>）。</para>
	/// </summary>
	private ActorAnimationDirector? _animationDirector;
	private HeroCrosshair? _crosshair;
	private HeroHudPanel? _hudPanel;
	private CursorAimInputSource? _cursorAim;

	/// <summary>震屏状态（纯表现；销毁会话时置空）。</summary>
	private ScreenShakeState? _screenShake;
	/// <summary>幸运一击全屏闪屏（纯表现；与 HUD 开关无关，始终创建）。</summary>
	private ScreenFlashLayer? _screenFlash;
	/// <summary>震屏参数包（构造期从 <see cref="GameViewOptions"/> 取一次快照）。</summary>
	private readonly ScreenShakeTuning _shakeTuning;
	/// <summary>伤害事件订阅令牌（未注入 <see cref="AppEvents"/> 时保持默认值，不参与退订）。</summary>
	private readonly EventBus.SubscriptionToken _shakeToken;

	private Entity _player = Entity.None;
	/// <summary>屏幕基 → 世界方向的载体：宿主每帧写一次 <see cref="CameraFrame"/>，<see cref="ScreenMoveIntentSystem"/> 只读。</summary>
	private readonly Entity _cameraFrame;
	private bool _spawnRequested;
	private HudSnapshot _hud;
	private bool _disposed;
	private int _framesSinceSpawn;
	private int _hudSubmits;
	private int _castsTotal;
	private int _rejectsTotal;
	private float _elapsedSeconds;

	/// <summary>构造一个人物会话（不生成实体；第一次 <see cref="Tick"/> 时才入队）。</summary>
	/// <param name="owner">宿主节点（用于挂相机/准星/HUD 等子节点）。</param>
	/// <param name="world">ECS 世界（由 <c>DungeonDebugScene</c> 拥有）。</param>
	/// <param name="pipeline">已 Add 过基础系统、<b>尚未 Build</b> 的管线。</param>
	/// <param name="content">角色内容集（= 数据层运行时副本）。</param>
	/// <param name="variantId">要生成哪个变体（<c>test_hero</c> / <c>test_hero_tank</c> / …）。</param>
	/// <param name="spawnPosition">出生点（世界坐标，米）。</param>
	/// <param name="camera">俯视相机节点（可为 null：headless 或 .tscn 没相机时自动建一个）。</param>
	/// <param name="worldOptions">ECS 宿主参数（固定步长/视图池/剔除距离）。</param>
	/// <param name="viewOptions">表现参数（可从 Inspector 覆盖）。</param>
	/// <param name="enableHud">是否创建 HUD（headless 冒烟可关）。</param>
	/// <param name="enableCamera">
	/// 是否新建俯视相机装置。默认 <c>true</c>（现有调用方行为不变）；
	/// 训练房这类「相机由场景自己摆在 .tscn 里」的场景传 <c>false</c>，否则相机会被装置接管、
	/// 场景里那把相机形同虚设（且视角突然变成跟随视角）。
	/// </param>
	/// <param name="combatContent">
	/// combat 内容源（<c>data/generated/combat.json</c> → <see cref="ContentSet"/>）。**可选**：
	/// 传了 → 注册子弹推进系统（走真实契约路径）；没传 → 不注册并在 Build 前显式告警。
	/// <para>
	/// <b>为什么是可选而不是必填</b>：纯逻辑测试与"不射击的变体"不需要 combat 内容；
	/// 但<b>绝不会</b>因为没传就静默少一个系统 —— 那正是本轮缺陷的形状（系统没装上，却没人知道）。
	/// </para>
	/// </param>
	public CharacterSession(
		Node3D owner,
		World world,
		SystemPipeline pipeline,
		CharacterContentSet content,
		string variantId,
		System.Numerics.Vector3 spawnPosition,
		Camera3D? camera,
		WorldHostOptions? worldOptions = null,
		GameViewOptions? viewOptions = null,
		bool enableHud = true,
		bool enableCamera = true,
		ContentSet? combatContent = null,
		AppEvents? appEvents = null)
	{
		_owner = owner ?? throw new ArgumentNullException(nameof(owner));
		_world = world ?? throw new ArgumentNullException(nameof(world));
		_appEvents = appEvents;
		if (appEvents is not null)
		{
			Feedback = new CombatFeedbackDirector(appEvents.Bus, () => _world.Commands.PendingCount);
		}
		// 屏幕基 → 世界方向的载体：宿主每帧写一次，ScreenMoveIntentSystem 只读。
		_cameraFrame = _world.Create(new CameraFrame { Valid = 0 });
		_content = content ?? throw new ArgumentNullException(nameof(content));
		_viewOptions = viewOptions ?? new GameViewOptions();

		// 系统预设（config/system_presets.json）覆盖表现参数；必须在下面快照 BuildScreenShakeTuning 之前。
		_viewOptions.ApplySystemPresets(SystemPresetLoader.Load().ScreenShake);

		// 震屏：参数在构造期取一次快照（运行期改资源不回溯，避免同一发伤害前后两套口径）；
		// 只在注入事件总线时订阅 —— 纯逻辑测试没有总线，震屏不参与也没有意义。
		_shakeTuning = _viewOptions.BuildScreenShakeTuning();
		_screenShake = new ScreenShakeState(_viewOptions.BuildScreenShakePreset());
		if (appEvents is not null)
		{
			_shakeToken = appEvents.Bus.Subscribe<DamageApplied>(OnPlayerDamageFeedback);
		}
		_assembly = _content.Assemblies.Get(variantId);
		_combatContent = combatContent ?? throw new ArgumentException(
			"CharacterSession 必须注入 combat 内容源（CombatContentTable.Build()）。"
			+ "射击技能的武器数值来自 combat 契约，子弹推进也要它 —— "
			+ "允许为空会让『子弹不飞、打了不掉血』变成静默失效（captain 裁定 3）。",
			nameof(combatContent));
		// 技能工厂在这里就把武器契约来源接上：契约的唯一真源是 combat 内容索引。
		// ★ T193：characters.xlsx/Weapons 已删除，技能行/变体/装备里的 WeaponId 直接就是 combat 武器 id，
		//   不再需要「characters 武器行 → combat 武器行」的关联表。
		// ★ T208：技能 = 词条 + 视觉；工厂需要内容索引解析技能挂的词条，
		//   并通过延迟委托取词条执行器（执行器要到管线装配阶段才建得出来）。
		_weaponContracts = new ContentIndexWeaponContracts(_combatContent.Index);
		_skillSet = new ContentSkillSet(
			new ContentSkillFactory(_weaponContracts, _combatContent.Index, () => _affixExecutor));
		SpawnPosition = spawnPosition;

		// ① 属性表：装配期把"折叠后的最终属性"缓存起来，HUD 与技能门控都读它（运行期零查表）。
		_stats = new StatSnapshotTable(_content.StatPacks, _world);
		_statReader = new ActorStatReader(entity => _stats.ViewOf(entity));

		// ② 技能：数据层只给"哪一槽装哪个技能 id"，实例化是组合根的活（见 ISkillFactory 的说明）。
		// ★ 2026-11-30（T27）：内容集里的**每一个**技能包都要过工厂 —— 灰盒/地牢的怪物用的是别的包。
		//   只建玩家那一个时，怪物技能包留在 DataSkill 占位：数据里配了 fire_projectile，
		//   灰盒里却一颗子弹都不出，而且日志干净（与「左键没反应」同类的静默失效）。
		_skillSet.BuildAll(_content);
		_playerLoadout = BuildRuntimeLoadout();
		GD.Print("[Hero] 已实例化内容集全部技能包 ", _skillSet.Count, " 个（玩家与怪物同一工厂）");
		// ★ 槽位号必须是"内容集仓库里的那个槽位" —— <see cref="ActorAssemblySystem"/> 装配时
		// 把 LoadoutId 解析成 Content.Loadouts 的槽位号写进 SkillState.LoadoutSlot，
		// 而 SkillCastSystem 用的正是这个号。这里先镜像整个仓库，再用真技能包**原地替换**同 id 的那一项：
		// 槽位号保持不变，角色指向的技能包却从 DataSkill 占位变成了真有实现的版本。
		// （只注册自己那一个技能包会让槽位号整体错位，技能系统查不到任何技能 —— 静默不施放。）
		for (int slot = 0; slot < _content.Loadouts.Count; slot++)
		{
			SkillLoadout? existing = _content.Loadouts.Get(slot);
			if (existing is not null)
			{
				_runtimeLoadouts.Register(existing);
			}
		}
		_skillSet.PublishTo(_runtimeLoadouts);

		// ③ 意图：鼠标瞄准源**包住**键位源（键位映射只有一处，见 PlayerInputIntentSource）。
		//    ★ 2026-11-11（t4）：AI 槽从 NullIntentSource 换成真的 AiIntentSource —— 怪物因此和玩家
		//    写进**同一组** ActorIntent 位（按下/保持/PrimaryAttack），由同一个 SkillCastSystem 消费。
		//    怪物没有自己的射击分支，这就是"玩家与怪物同源"在意图层的落地。
		//    ★ 依赖顺序：它读数值包（反应延迟/视野/瞄准高度），所以必须在 _statReader 之后构造（见 ①）。
		_cameraProvider = new GodotCameraProvider(owner, camera);
		InputIntentSource = new PlayerInputIntentSource();
		_cursorAim = new CursorAimInputSource(
			_viewOptions,
			_cameraProvider.GetCamera,
			_cameraProvider.GetViewport,
			InputIntentSource,
			ProbeAimTarget);
		_intentSystem = new ActorIntentSystem(_cursorAim, new AiIntentSource(world, _statReader), NullIntentSource.Instance);

		// ④ ECS 系统：按变体声明的模块拼进管线（本方法结束时管线已经 Build 过）。
		//    世界 / 管线 / 意图源 / 装配队列是**注入**的：同一份内容集上新开的人物（例如训练房的假人）
		//    把这些原样传进来即可，自己不必再拼第二套系统 —— 一个世界一帧只跑一条管线。
		Install(world, pipeline, worldOptions ?? new WorldHostOptions(), enableCamera);

		// ⑤ 表现：相机 / 准星 / HUD。headless 下它们同样被创建（代价很小），
		//    这样"表现层有没有崩"在 CI 里也能跑到。
		BuildPresentation(camera, enableHud, enableCamera);
	}

	// ─────────────────────────────────────────────────────────────
	// 公开只读状态（日志、截图脚本、调试面板用）
	// ─────────────────────────────────────────────────────────────

	/// <summary>本会话正在跑的变体 id。</summary>
	public string VariantId => _assembly.Id;

	/// <summary>装配 id（如 <c>hero</c>）。</summary>
	public string AssemblyId => _assembly.Spec.Id;

	/// <summary>玩家实体（首帧之后有效；未出生前为 <see cref="Entity.None"/>）。</summary>
	public Entity Player => _player;

	/// <summary>震屏累计触发次数（自检 / 调试用；无效触发不计）。</summary>
	public int ScreenShakeTriggerCount => _screenShake?.TriggerCount ?? 0;

	/// <summary>震屏历史最大幅度（米，自检用）。</summary>
	public float ScreenShakePeakAmplitude => _screenShake?.PeakAmplitude ?? 0f;

	/// <summary>震屏历史最大 trauma（自检用，验证连续命中不会爬到 1）。</summary>
	public float ScreenShakePeakTrauma => _screenShake?.PeakTrauma ?? 0f;

	/// <summary>震屏绝对上限（米；自检用，取自当前表现参数）。</summary>
	public float ScreenShakeAmplitudeCap => _viewOptions.ScreenShakeMaxAmplitudeMeters;

	/// <summary>玩家当前生效的武器定义 id（调试面板/自检用；没有武器返回 "-"）。</summary>
	public string CurrentWeaponId
	{
		get
		{
			if (_player.IsNone)
			{
				return "-";
			}
			if (!_world.TryGet(_player, out Game.Combat.WeaponState ws) || ws.ContractSlot < 0)
			{
				return "-";
			}
			Game.Core.Content.WeaponContract? contract = _combatContent.Index.GetWeapon(ws.ContractSlot);
			return contract is null ? "-" : contract.DefId;
		}
	}

	/// <summary>当前武器摘要：`定义id (Delivery)`（调试面板用）。</summary>
	public string CurrentWeaponSummary
	{
		get
		{
			if (_player.IsNone)
			{
				return "-";
			}
			if (!_world.TryGet(_player, out Game.Combat.WeaponState ws) || ws.ContractSlot < 0)
			{
				return "-";
			}
			Game.Core.Content.WeaponContract? contract = _combatContent.Index.GetWeapon(ws.ContractSlot);
			if (contract is null)
			{
				return "-";
			}
			string name = string.IsNullOrEmpty(contract.DisplayKey) ? contract.DefId : contract.DisplayKey;
			return string.Concat(name, " [", contract.Rarity.ToString(), "] (", contract.Delivery.ToString(), ")");
		}
	}

	/// <summary>收集场上全部敌方角色（敌方阵营，含 Elite/Boss；玩家与中立不显示）的名称/血量/位置，供场景内 debug HUD 使用。</summary>
	/// <param name="into">接收快照的列表（调用方持有，本方法先清空它）。</param>
	/// <returns>收集到的怪物数量。</returns>
	public int CollectMonsterDebugInfo(List<MonsterDebugInfo> into)
	{
		into.Clear();
		Query query = _monsterDebugQuery ??= _world.Query<ActorIdentity, Game.Core.Ecs.Health, Game.Core.Ecs.Transform3>();
		query.ForEach<ActorIdentity, Game.Core.Ecs.Health, Game.Core.Ecs.Transform3>(
			(System.Span<ActorIdentity> ids, System.Span<Game.Core.Ecs.Health> hp, System.Span<Game.Core.Ecs.Transform3> tr) =>
			{
				for (int i = 0; i < ids.Length; i++)
				{
					if (ids[i].Team != Game.Core.TeamId.Enemy)
					{
						continue;
					}
					string name = _content.Definitions.Get(ids[i].DefinitionSlot)?.Id ?? "?";
					float height = 1.5f; // arch-ok: 调试 HUD 默认头顶高度（表现参数），非玩法数值
					if (_world.TryGet(ids[i].Owner, out Hurtbox hurtbox) && hurtbox.Height > 0f)
					{
						height = hurtbox.Height;
					}
					into.Add(new MonsterDebugInfo(
						ids[i].Owner, name, hp[i].Current, hp[i].Max,
						new System.Numerics.Vector3(tr[i].Position.X, tr[i].Position.Y, tr[i].Position.Z),
						height));
				}
			});
		return into.Count;
	}

	/// <summary>
	/// 收集本帧处于「近战判定窗口」的攻击者，供场景挥击面片读取。
	/// <para>
	/// 判据全部来自运行期真状态：<see cref="Game.Combat.WeaponState.Phase"/> == <c>Active</c>，
	/// 且武器契约的 <see cref="Game.Core.Content.WeaponDelivery"/> 是近战。尺寸走契约的 Range / SpreadDegrees 求值，
	/// 于是「换一把近战武器」面片大小随数据变，代码 0 行改动。
	/// </para>
	/// </summary>
	/// <param name="into">接收快照的列表（调用方持有，本方法先清空它）。</param>
	/// <returns>本帧处于近战挥击窗口的攻击者数量。</returns>
	public int CollectMeleeSwingVisuals(List<MeleeSwingInfo> into)
	{
		into.Clear();
		Query query = _meleeSwingQuery ??= _world.Query<Game.Combat.WeaponState, Game.Core.Ecs.Transform3>();
		query.ForEach<Game.Combat.WeaponState, Game.Core.Ecs.Transform3>(
			(System.Span<Game.Combat.WeaponState> weapons, System.Span<Game.Core.Ecs.Transform3> transforms) =>
			{
				for (int i = 0; i < weapons.Length; i++)
				{
					if (weapons[i].Phase != Game.Combat.AttackPhase.Active)
					{
						continue;
					}
					if (weapons[i].ContractSlot < 0)
					{
						// 没装武器（NoContractSlot）：没有契约可算射程/散布，没有面片可画。
						continue;
					}
					Game.Core.Content.WeaponContract? contract = _combatContent.Index.GetWeapon(weapons[i].ContractSlot);
					if (contract is null || contract.Delivery != Game.Core.Content.WeaponDelivery.Melee)
					{
						continue;
					}

					float range = contract.Range;
					float spread = 0f; // arch-ok: 占位面片表现参数（SpreadDegrees 已从契约删除，取中性值）
					// 可见宽度下限 0.3m：散布为 0 的近战也不至于退化成一条看不见的线。
					float width = MathF.Max(0.3f, 2f * range * MathF.Tan(spread * MathF.PI / 360f)); // arch-ok: 占位面片表现参数（最小可见宽度）

					System.Numerics.Vector3 direction = weapons[i].ActiveDirection;
					direction.Y = 0f;
					direction = direction.LengthSquared() > 1e-6f
						? System.Numerics.Vector3.Normalize(direction)
						: new System.Numerics.Vector3(0f, 0f, 1f);

					// 近战窗口只保留 Phase(Idle/Active)+MeleeHitDone；阶段时长已删，进度恒为终值。
					float progress = 1f;

					into.Add(new MeleeSwingInfo(
						weapons[i].Owner, transforms[i].Position, direction, range, width, progress));
				}
			});
		return into.Count;
	}

	/// <summary>近战扇形判定累计真正进入几何判定的挥击次数（诊断；未注册 MeleeArcSystem 时为 0）。</summary>
	public int MeleeArcSwings => _meleeArc?.TotalSwings ?? 0;

	/// <summary>近战扇形判定累计写入命中缓冲的命中条数（诊断；未注册 MeleeArcSystem 时为 0）。</summary>
	public int MeleeArcHits => _meleeArc?.TotalHits ?? 0;

	/// <summary>近战候选目标数（最近一帧；诊断几何是否根本没捞到目标）。</summary>
	public int MeleeArcTargets => _meleeArc?.LastTargetCount ?? 0;

	/// <summary>玩家出生点。</summary>
	public System.Numerics.Vector3 SpawnPosition { get; }

	/// <summary>HUD 最近一次推送的快照（调试与截图断言用）。</summary>
	public HudSnapshot Hud => _hud;

	/// <summary>玩家出生后经过了多少帧（-1 = 还没出生）。</summary>
	public int FramesSinceSpawn => _spawnRequested ? _framesSinceSpawn : -1;

	/// <summary>HUD 已推送次数（headless 断言用：主循环每帧应 +1）。</summary>
	public int HudSubmitCount => _hudSubmits;

	/// <summary>战斗表现订阅骨架（仅当宿主注入了 <see cref="AppEvents"/> 时存在）。</summary>
	public CombatFeedbackDirector? Feedback { get; }

	/// <summary>底层键位意图源（调试与测试可以据此模拟按键）。</summary>
	public PlayerInputIntentSource InputIntentSource { get; }

	/// <summary>
	/// 设置 / 清除强制瞄准覆盖（仅探针 / 测试用）。
	/// <para>
	/// 玩家的实际 <c>ActorIntent</c> 朝向由 <see cref="CursorAimInputSource"/> 用鼠标世界点覆盖内层源的瞄准，
	/// 所以只改 <see cref="InputIntentSource"/> 的瞄准不会生效。headless 探针没有鼠标，必须走这个覆盖才能确定地朝目标挥击。
	/// 传 null 恢复鼠标瞄准；生产路径不调用。
	/// </para>
	/// </summary>
	/// <param name="direction">世界空间瞄准方向（Y 由下游清零并归一化）；null = 清除覆盖。</param>
	public void ForceAimDirection(System.Numerics.Vector3? direction)
	{
		_cursorAim?.ForceAimDirection(direction);
	}

	/// <summary>强制一个三维瞄准点（仅探针 / 测试）；null = 恢复鼠标瞄准。生产路径不调用。</summary>
	public void ForceAimPoint(System.Numerics.Vector3? point)
	{
		_cursorAim?.ForceAimPoint(point);
	}

	/// <summary>已装配的模块名（日志用：证明"系统是按模块拼上去的"）。</summary>
	public IReadOnlyList<string> ModuleNames => _pipeline?.ModuleNames ?? (IReadOnlyList<string>)Array.Empty<string>();

	/// <summary>当前俯视跟随相机的机身设置（没有跟随相机时为 null）。</summary>
	public CameraRigSettings? CameraSettings => _cameraRig?.Settings;

	/// <summary>热替换相机机身设置（debug 调参用；没有跟随相机时是空操作）。</summary>
	public void ApplyCameraSettings(in CameraRigSettings settings)
	{
		_cameraRig?.ApplySettings(settings);
	}

	/// <summary>
	/// 把本帧的相机基写进 <see cref="CameraFrame"/> 实体（屏幕基 → 世界方向的唯一数据来源）。
	/// <para>
	/// <b>为什么在宿主</b>：相机是引擎对象（J4），只有宿主能读 <c>GlobalBasis</c>；系统层只消费两个世界向量。
	/// </para>
	/// <para>
	/// <b>为什么每帧都写</b>：相机移动/俯角变化都会改变屏幕方向；不写就会「相机转到别处，WASD 还按旧方向走」。
	/// 没有可用相机（headless 早期）时写 <c>Valid = 0</c>，系统据此本帧不驱动任何实体。
	/// </para>
	/// </summary>
	private void WriteCameraFrame()
	{
		Camera3D? cam = _cameraProvider.GetCamera();
		if (cam is null)
		{
			_world.Set(_cameraFrame, new CameraFrame { Valid = 0 });
			return;
		}

		// 屏幕右 = 相机右轴；屏幕上 = 相机上方在地面的投影。两者都要去掉 Y，只保留水平分量。
		// 注意：不能用相机的 -Z（前向）当「屏幕上」—— 俯视时它指向地面，投影会退化成零向量。
		Godot.Vector3 right = cam.GlobalBasis.X;
		Godot.Vector3 up = cam.GlobalBasis.Y;
		right.Y = 0f;
		up.Y = 0f;

		bool ok = right.LengthSquared() > 0f && up.LengthSquared() > 0f;
		CameraFrame frame = ok
			? new CameraFrame
			{
				Right = ToNumerics(right.Normalized()),
				Forward = ToNumerics(up.Normalized()),
				Valid = 1,
			}
			: new CameraFrame { Valid = 0 };
		_world.Set(_cameraFrame, frame);
	}

	/// <summary>最近一次由输入意图驱动的 X（诊断用：恒 0 = 意图没进组件）。</summary>
	public float LastDriveX { get; private set; }

	/// <summary>最近一次由输入意图驱动的 Y（诊断用）。</summary>
	public float LastDriveY { get; private set; }

	/// <summary>最近一次算出的世界方向（诊断用）。</summary>
	public System.Numerics.Vector3 LastMoveWorld { get; private set; }

	/// <summary>本变体的模块集合（日志/验收用）。</summary>
	public CharacterModuleSet Modules => _assembly.Modules;

	/// <summary>命中事件累计。</summary>
	public int ImpactsSeen => _impacts?.ConsumedCount ?? 0;

	/// <summary>技能成功施放次数累计。</summary>
	/// <summary>累计成功施放次数（跨帧累加，与 <c>SkillCastSystem.CastCount</c> 的单帧值区分）。</summary>
	public int CastCount => _castsTotal;

	/// <summary>累计播放的子弹销毁特效次数（headless 探针断言用）。</summary>
	public int ProjectileDespawnFxCount => _despawnFx?.TotalPlayed ?? 0;

	/// <summary>当前正在播放的子弹销毁特效实例数（headless 探针断言用）。</summary>
	public int ProjectileDespawnFxActive => _despawnFx?.ActiveCount ?? 0;

	/// <summary>累计被拒绝次数（冷却/法力/无技能）。</summary>
	public int RejectCount => _rejectsTotal;

	/// <summary>本变体的 combat 武器 id（<c>combat.xlsx/Weapons.Id</c>；空串 = 没配武器）。</summary>
	public string WeaponDefId => _assembly.WeaponDefId;

	/// <summary>本变体已实例化的技能包（HUD 冷却从这里读）。</summary>
	public SkillLoadout PlayerLoadout => _playerLoadout;

	/// <summary>底层固定步长管线（调试与截图脚本可以读相位耗时）。</summary>
	public FixedFramePipeline? FramePipeline => _fixed;

	// ─────────────────────────────────────────────────────────────
	// 装配
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 把一个角色生成请求放进本会话所属世界的装配队列（本会话下一次 <see cref="Tick"/> 时出生）。
	/// <para>
	/// 给「往同一个世界再放一个角色」用（训练房的假人）：调用方<b>不</b>碰 <c>World.Create</c>（J5），
	/// 也不新拼一条管线 —— 生成仍然走 <c>ActorSpawnQueue → ActorAssemblySystem</c>，
	/// 与玩家出生是同一条代码路径（等价性），差异只在数据行。
	/// </para>
	/// </summary>
	/// <param name="spawn">生成请求（定义槽位 + 位置 + 可选阵营覆盖）。</param>
	public void EnqueueSpawn(in ActorSpawnRequest spawn) => _spawnQueue.Enqueue(spawn);

	/// <summary>当前套用了箭头占位白模的视图数（自检用：灰盒里应等于怪物数）。</summary>
	public int ArrowBodyViewCount => _viewDirector?.CountAppliedShape(ActorBodyShape.Arrow) ?? 0;

	/// <summary>当前被闪白材质覆盖的视图数（自检/诊断用）。</summary>
	public int FlashingViewCount => _viewDirector?.FlashingViewCount ?? 0;

	/// <summary>
	/// 动画导演（探针/调试用；会话未初始化时为 <c>null</c>）。
	/// <para>暴露它让「状态机每帧真的被求值」可被无头探针断言（读 <c>CountOf</c> / <c>StateOf</c>），
	/// 而不是只能靠人看画面里有没有动。</para>
	/// </summary>
	public ActorAnimationDirector? Animation => _animationDirector;

	/// <summary>
	/// 场上仍然存活的「纯表现特效」实体数（探针用）。
	/// <para>
	/// <b>为什么按 <see cref="SpawnTrace.Capabilities"/> 数而不是 <c>ContentSlot</c></b>：
	/// 特效走 <c>ContentSpawner.TrySpawnEffect</c>，它只写 <c>SpawnTrace</c>、不写 <c>ContentSlot</c>
	/// （后者是子弹/角色才有的内容行槽位）。按 <c>ContentSlot</c> 查会永远得 0，把「没有回归」误判成「没有特效」。
	/// </para>
	/// <para>
	/// <b>零分配纪律的例外</b>：本方法只为探针服务，允许 lambda 闭包分配；热路径不得调用它。
	/// </para>
	/// </summary>
	public int CountLiveEffects()
	{
		int count = 0;
		_world.Query<SpawnTrace, Lifespan>().ForEach<SpawnTrace, Lifespan>(
			(System.Span<SpawnTrace> traces, System.Span<Lifespan> _) =>
			{
				for (int i = 0; i < traces.Length; i++)
				{
					// Capability.Effect 是「纯表现产物」的原子位；EffectBurst 组合位包含它。
					if (traces[i].Capabilities.Has(Game.Core.Capability.Effect))
					{
						count++;
					}
				}
			});
		return count;
	}

	/// <summary>
	/// 一个实体当前的视图号（<c>View.Slot</c>；还没租到视图时为 0 / <c>View</c> 组件不存在）。
	/// <para>诊断与自检用：宿主世界里的「没分到视图的活实体」正是「看不见」的机器可读证据。</para>
	/// </summary>
	public int ViewSlotOf(Entity entity)
	{
		if (entity.Equals(Entity.None) || !_world.Has<View>(entity))
		{
			return 0;
		}
		return _world.Get<View>(entity).Slot;
	}

	/// <summary>视图节点（诊断用；<c>null</c> = 该视图号没有节点）。</summary>
	public Node3D? ViewNodeOf(Entity entity)
	{
		int slot = ViewSlotOf(entity);
		return slot > 0 ? _views?.GetNode(slot) : null;
	}

	/// <summary>视图池里正在租用的槽位总数（诊断：子弹全部到期后应回落到开火前的基线）。</summary>
	public int ViewInUseCount => _views?.InUseCount ?? -1;

	/// <summary>当前挂真实模型（非白模）的角色视图数（诊断/探针读数）。</summary>
	public int ModelViewCount => _viewDirector?.ModelViewCount ?? 0;

	/// <summary>当前挂武器模型的角色视图数（诊断/探针读数）。</summary>
	public int WeaponViewCount => _viewDirector?.WeaponViewCount ?? 0;

	/// <summary>累计回退到白模的次数（模型路径加载失败才会增长）。</summary>
	public int ModelFallbackCount => _viewDirector?.FallbackCount ?? 0;

	/// <summary>累计构建过真实模型的投射物视图数（探针用）。</summary>
	public int ProjectileModelViewCount => _viewDirector?.ProjectileModelBuildCount ?? 0;

	/// <summary>最近一次构建的投射物模型路径（探针用）。</summary>
	public string? LastProjectileModelPath => _viewDirector?.LastProjectileModelPath;

	private void Install(World world, SystemPipeline pipeline, WorldHostOptions worldOptions, bool enableCamera)
	{
		_pipeline = pipeline;
		CharacterModuleSet modules = _assembly.Modules;

		// ① 意图采集：把"外部输入"变成 ActorIntent 组件（玩家与怪物同一条路径）。
		//    ★ 意图必须声明成模块（而不是无条件 Add）：变体的装配清单本来就写了 "input_cursor"，
		//    意思就是「这个变体由键鼠驱动」。无条件 Add 会让「不归你管的实体」也被写意图；
		//    不 Add 又会静默得到「人物能跑、能开火，但按键完全没反应」。声明式写法两头都不出错。
		//    ★ 判定查 HasModule 而不是看 AddModule 的返回值：系统在上面那行 Add 里已经进管线了，
		//    AddModule 对「已注册的系统」只补模块标签、返回 0，拿它当「有没有装上」判据会恒假。
		pipeline.Add(_intentSystem, CharacterSessionRail.Intent);
		pipeline.AddModule(CharacterModules.IntentCursor, _intentSystem);
		pipeline.AddModule(CharacterModules.IntentKeyboard, _intentSystem);
		pipeline.AddModule(CharacterModules.IntentGamepad, _intentSystem);
		if (!pipeline.HasModule(CharacterModules.IntentCursor))
		{
			GD.PushWarning("[Hero] 变体 ", _assembly.Id, " 没有声明输入模块（", CharacterModules.IntentCursor, "），它的角色不会被键鼠驱动。");
		}

		// ② 角色装配：队列里的生成请求 → 实体。武器数值与外观都由宿主侧数据源喂进去，
		//    装配系统本身（Game.Actor）不认识 CharacterContentSet（Game.Data）。
		_weaponStatsSource = new ContentWeaponStatsSource(_content, _combatContent.Index, TryResolveRuntimeWeapon);
		_assemblySystem = new ActorAssemblySystem(
			_content.Definitions,
			_runtimeLoadouts,
			_content.StatPacks,
			new RepositoryPackageSlotResolver(_content.StatPacks),
			_spawnQueue,
			_intentSystem,
			_weaponStatsSource,
			new ContentActorDecorSource(_content, _combatContent.Index),
			weaponContracts: _weaponContracts);
		pipeline.Add(_assemblySystem, CharacterSessionRail.Assembly);

		// ③ 技能施放：门控 → 施放 → 扣法力。技能实例已由工厂造好并注册进运行时技能包仓库。
		_eventSink = _appEvents is not null ? _appEvents : new WarningEventSink();
		// ★ 技能契约只给 CasterActorId（无 generation），必须按实体号查属性表；
		//   用 new Entity(id, 0) 去查完整句柄的字典永远 miss（冲刺因此读不到 DashDuration）。
		_skillContext = new SessionSkillContext(_owner, world, _eventSink, id => _stats.ViewOfActorId(id),
			_combatContent.Index, () => _spawner);
		// T198：角色/怪物自身外观包里的命中/死亡特效。订阅事件而不是在结算系统里写表现。
		_actorFx = _appEvents is not null
			? new ActorFxDirector(_appEvents.Bus, world, _combatContent.Index, _skillContext.Commands)
			: null;
		_skillCast = new SkillCastSystem(_runtimeLoadouts, _skillContext, _eventSink);
		pipeline.Add(_skillCast, CharacterSessionRail.Skill);

		// ④ 移动与瞄准：两个系统都靠 IMoveStatReader/IAimStatReader 读属性；
		//    没声明对应模块的变体（例如纯摆件）就不会被拼上来。
		if (modules.Contains(CharacterModules.Move))
		{
			_moveAim = new MoveAimSystem(_statReader, _statReader);
			// ★ 屏幕基意图必须先旋成世界方向，再交给 MoveAimSystem 解析成速度：
			//   ScreenMoveIntentSystem 上的 [UpdateBefore(MoveAimSystem)] 负责这个顺序。
			_screenMove = new ScreenMoveIntentSystem(_cameraFrame);
			// ★ AI 与玩家共用 MoveIntent → MoveAim → Movement 同一条链，区别只在"谁写意图"：
			//   玩家由 ScreenMoveIntentSystem 写，AI 由 AiLocomotionSystem 读 AiTarget 写。
			_aiLocomotion = new AiLocomotionSystem(_statReader);
			// ★ 速度 → 位置的积分必须一起上：MoveAimSystem 只写 Velocity，没人积分就"速度有值、人不动"。
			//   症状极具迷惑性（意图对、速度对、位置恒等出生点），所以两者绑在同一个模块里注册。
			_movement = new MovementSystem();
			pipeline.AddModule(CharacterModules.Move, _screenMove, _aiLocomotion, _moveAim, _movement);
		}

		if (modules.Contains(CharacterModules.Aim))
		{
			_aimAtCursor = new AimAtCursorSystem(_statReader);
			pipeline.AddModule(CharacterModules.Aim, _aimAtCursor);
		}

		// ⑤ 射击闭环：推进 / 受击窗口 / 命中检测 / 伤害结算 / 命中表现 五件套，缺一不可。
		//    ★ 2026-11-11（ARCH §26.5）：这里原先是**两条推进管线**里的一条 —— hero-1 的 ProjectileSystem
		//    读 Game.Combat.Projectile，而契约式的 ProjectileAdvanceSystem 读 ProjectileState；
		//    生产跑一条、契约测试跑另一条，同一颗子弹若两个系统都注册就被推进两次（速度翻倍）。
		//    现在只剩 ProjectileMotionSystem 一条，且它读的是能力组合后统一的那套组件。
		//    ★ 帧内顺序（§26.4）：IncomingDamage（递减无敌帧/闪白）→ HitDetection（几何）→ DamageResolution（扣血置死）。
		//    ImpactEventSystem 在 Update 组，是 HitBuffer 的最后一个消费者，由它负责清空。
		//
		//    ★ 2026-11-11（captain 阻断裁定 1/3）：每个进 AddModule 的系统都**必须**带
		//    `[Module("fire_primary")]`，否则管线 Build 时抛「没有声明模块」。缺的是 IncomingDamage /
		//    DamageResolution / ProjectileMotion 三个 —— 已补齐（见各自的特性）。
		if (modules.Contains(CharacterModules.Fire))
		{
			HitBuffer hits = new HitBuffer();
			_incomingDamage = new IncomingDamageSystem();
			// 弹射选敌的目标池：必须在命中检测之前建池（同一步的弹射查询读它）。
			_targetPool = new TargetPool();
			_targetPoolSystem = new TargetPoolSystem(_targetPool);
			_hitDetection = new HitDetectionSystem(hits, _targetPool);
			_damageResolution = new DamageResolutionSystem(hits, _eventSink, _statReader);
			_impacts = new ImpactEventSystem(hits, _eventSink, _skillContext, _combatContent.Index);
			pipeline.AddModule(
				CharacterModules.Fire,
				_incomingDamage,
				_targetPoolSystem,
				_hitDetection,
				_damageResolution,
				_impacts);

			// ★ 子弹推进需要**内容契约**（到期后派生什么、运动模式来自哪一行）。
			//   没有内容源就不注册，并**显式告警** —— 绝不静默少一个系统（那正是本轮缺陷的形状）。
			if (_combatContent is not null)
			{
				// 战斗内容求值用的随机源：与会话同一个（同 seed 同结果，R9）。
				// 熔炉在簇内按权重抽签时用它；用确定性源而不是 system random。
				IRandomProvider combatRandom = new DeterministicRandom(CombatContentSeed);
				ContentSpawner spawner = new ContentSpawner(world, _combatContent.Index, _statReader, combatRandom);
				_spawner = spawner;
				// T208：Reload 词条的执行载体。它与词条触发系统各自持有一个执行器实例即可
				// （执行器无状态，只操作世界；分开建比跨系统传引用简单）。
				_affixExecutor = new AffixActionExecutor(world, spawner);
				_projectileExpires = new ProjectileExpireBuffer();
				_projectileMotion = new ProjectileMotionSystem(_combatContent.Index, _projectileExpires);
				pipeline.AddModule(CharacterModules.Fire, _projectileMotion);

				// 词条触发：消费命中缓冲（OnHit）与寿终缓冲（OnExpire）。
				// T197 删除 Objects 标签网格后，带条件的词条没有可判定数据（见 AffixActionExecutor.Matches）。
				_affixTrigger = new AffixTriggerSystem(
					_combatContent.Index,
					hits,
					_projectileExpires,
					spawner);
				pipeline.AddModule(CharacterModules.Fire, _affixTrigger);

				// 武器触发门控：每帧按 Trigger/FireDelay/ChargeTime 算 FireRequested，
				// 由 SkillCastSystem 在本帧把它翻译成一次左键施放（射速节奏的真源从测试路径转入正式管线）。
				_weaponTrigger = new WeaponTriggerSystem(_combatContent.Index, _statReader);
				pipeline.AddModule(CharacterModules.Fire, _weaponTrigger);

				// 近战扇形判定：消费 WeaponState 的 Active 判定窗口，在伤害结算前把命中入队。
				// 与子弹命中共享同一个 HitBuffer（hits），下游结算/表现完全复用。
				_meleeArc = new MeleeArcSystem(_combatContent.Index, hits, _statReader, combatRandom);
				pipeline.AddModule(CharacterModules.Fire, _meleeArc);
			}
			else
			{
				GD.PushWarning(
					"[Combat] 没有 combat 内容源（data/generated/combat.json → ContentIndex）：",
					"ProjectileMotionSystem 未注册，子弹不会飞、也不会到期 —— 射击闭环不成立。");
			}
		}

		// ⑤b 寿命：Lifespan 的唯一递减方（子弹射程到期 / 特效播完都靠它置死）。
		//     ★ 2026-11-11（captain 裁定 2）：**无条件注册、且不挂任何模块**。
		//     它的语义是「所有非持久实体都会老化」（§26.2.2），不是射击能力：
		//     没有 Fire 模块的变体（纯摆件 / 近战 / UI 预览）照样要有效果流失效。
		//     它自己会在查询里筛掉没有 Lifespan 的实体，对不射击的变体是纯空转。
		//     （搬迁前这里写的是"无条件注册"却传了 Fire 模块 —— 注释与行为不一致，本身就是缺陷。）
		_lifespan = new LifespanSystem();
		pipeline.Add(_lifespan, CharacterSessionRail.Fixed);

		// ⑤c 回收：临时物件（子弹/特效）判死后真正离开世界。
		//     没有它，死弹实体与它的视图会永久留在场上 —— 画面上就是弹道末端堆积的箭头「残影」。
		//     与寿命系统一样**无条件注册、不挂模块**：只对同时带 DeathState + Lifespan 的实体做事。
		_reclaim = new TransientReclaimSystem();
		pipeline.Add(_reclaim, CharacterSessionRail.Fixed);

		// ⑤ 冲刺：把 DashState 翻译成 Velocity。
		//    **无条件注册**，不挂 CharacterModules：DashSystem 只在实体身上真有 DashState 时才做事
		//    （查询本身就筛掉了全部普通帧），因此对"从不冲刺的变体"是纯零成本 —— 比给数据层
		//    再加一个模块位（等于逼全世界策划去填 Excel 才能保持能跑）划算得多。
		//    谁有资格冲刺由**数据**决定：技能包那个槽位是不是 kind=dash（SkillLoads）。没配就没人挂得上
		//    DashState，系统空转，行为与今天完全一致 —— 这就是规则7 的「新增一种能力不惊动其他变体」。
		_dashSystem = new DashSystem();
		pipeline.AddModule(CharacterModules.Dash, _dashSystem);

		// 表现层模块：宿主层按帧驱动，不在 ECS 管线里；按管线约定以「空模块」登记，
		// 这样下面的一致性检查就不需要维护一张「哪些模块允许没有系统」的白名单。
		pipeline.AddModule(CharacterModules.Camera, System.Array.Empty<SystemBase>());
		pipeline.AddModule(CharacterModules.Hud, System.Array.Empty<SystemBase>());

		// 装配清单里的每个模块名都必须真的有系统（或显式登记为空模块）。
		// 为什么必须在这里喊出来：模块名对不上时不会报任何错，只会表现为「人物能开火但不能走」
		// —— 这正是 walk 走查回归（T9）的根因，从装配到运行一路静默。
		// ★ 2026-11-30：从 PushError 改成**直接抛**。静默降级的表现是「人物完全不动」，
		//   而 data/generated/ 是 gitignore 的生成物 —— 旧检出里可能还是旧词表的 JSON，
		//   运行时只打一行错误照常跑，玩的人只会说「操作坏了」。
		//   抛出来把「玩法坏掉」变成「起不来 + 怎么修」。
		var missingModules = new System.Collections.Generic.List<string>();
		for (int i = 0; i < modules.Ids.Count; i++)
		{
			string moduleId = modules.Ids[i];
			if (!pipeline.HasModule(moduleId))
			{
				missingModules.Add(moduleId);
			}
		}

		if (missingModules.Count > 0)
		{
			throw new System.InvalidOperationException(
				"[Hero] 装配清单声明了模块 '" + string.Join("'、'", missingModules)
				+ "'，但管线里没有任何系统注册它 —— 这个变体的相关系统族不会运行。"
				+ " 最常见原因：data/generated/*.json 是旧生成物（该目录不入 git，干净/旧检出不会自动更新）。"
				+ " 修法：在项目根执行 python -B tools/data_pipeline/gen_content_json.py 重新生成后重启。");
		}

		// ⑥ 收口：所有系统就位后才初始化（OnInitialize 里会建查询）。
		//    ★ 2026-11-11（captain 裁定 1）：Build 之前先算一次「期望清单 − 实际注册清单」，
		//    差集就是"说了要装却没装"的系统名。**不是手写 ++** —— 手写的计数器永远会对，
		//    而这里比的是真实现（见 CombatPipelinePlan 与 MissingRequiredSystems）。
		_missingRequiredSystems = ComputeMissingSystems(pipeline, modules);
		pipeline.Build();

		// ⑦ 视图池与桥：实体 → 节点。视图池的预制体是一个空壳，外观由 ActorViewDirector 往里塞。
		Node3D viewsRoot = EnsureViewsRoot();
		ViewRegistry views = new ViewRegistry(viewsRoot, BuildViewShellPrefab(), worldOptions.ViewPrewarm);
		_views = views;
		// 子弹销毁特效：视图池回收子弹视图时回调 Play，把「死在哪」变成一颗缩小的球。
		// 挂点在这一层（而不是战斗层），战斗层对「子弹消失要演什么」零知晓。
		_despawnFx = new ProjectileDespawnFx(_viewOptions);
		viewsRoot.AddChild(_despawnFx);
		_visualBridge = new VisualBridge(
			views, worldOptions.ProjectileScale, world, OnProjectileDespawn, _combatContent.Index);
		_transformBridge = new TransformBridge(
			world,
			views,
			_cameraProvider.GetCamera()?.GlobalPosition ?? Godot.Vector3.Zero,
			worldOptions.CullingDistance,
			worldOptions.EnableInterpolation,
			cullingOriginProvider: () => _cameraProvider.GetCamera()?.GlobalPosition ?? Godot.Vector3.Zero);
		_viewDirector = new ActorViewDirector(views, _viewOptions);
		// 动画导演与外观导演同源：同一个视图池、同一份表现参数。它只维护「状态」，
		// 白模阶段没有任何 AnimationPlayer，片段播放是静默空操作（有片段才播，见 T41）。
		_animationDirector = new ActorAnimationDirector(views, _viewOptions, _viewDirector);
		// 装配系统写进 ViewAppearance.VisualSlotIndex 的是定义槽位号，注册键必须同源，否则样式永远匹配不上。
		_viewDirector.Register(_assembly.DefinitionSlot, BuildViewStyle(_assembly.Visual));
		// 子弹占位外观：技能直接生成的抛射物用这个保留槽位，缺了它子弹会回退默认白模。
		RegisterProjectilePlaceholderStyle();
		// 怪物/精英的占位白模用箭头（朝向一眼可辨）；人物仍走自己的外观包注册、不受影响。
		// 注册键 = 定义槽位号，与装配系统写入 ViewAppearance.VisualSlotIndex 的值同源。
		RegisterEnemyPlaceholderStyles();
		// 武器外观：键 = 武器契约槽位号，与 WeaponState.ContractSlot 同源。
		RegisterWeaponStyles();
		// 投射物外观：键 = VisualSlotIds.ProjectileBase + 投射物的 Objects 槽位，与技能写入的槽位同源。
		RegisterProjectileStyles();
		// 特效外观：键 = VisualSlotIds.EffectBase + 特效契约槽位，与 ContentSpawner.TrySpawnEffect 同源。
		RegisterEffectStyles();

		_viewQuery = world.Query<Transform3, View>();
		_appearanceQuery = world.Query<View, ViewAppearance>();
		// 受击闪白：视图层读 IncomingDamage.FlashRemaining，把它变成可见的材质切换。
		_incomingViewQuery = world.Query<IncomingDamage, View>();

		CommandFlushSystem flush = new CommandFlushSystem(world);
		_fixed = new FixedFramePipeline(
			world,
			pipeline,
			flush,
			DispatchEvents,
			SyncViews,
			worldOptions.FixedHz,
			worldOptions.MaxFixedStepsPerFrame);
	}

	/// <summary>
/// 视图回收回调：优先播实体外观包配的 <c>DeathVisual</c>，没配时子弹退回旧的缩小球特效。
/// <para>位置 / 朝向用视图池最后一步的权威值（Godot 侧表示），特效本身由命令门面生成。</para>
/// </summary>
private void OnProjectileDespawn(
		Godot.Vector3 position, Godot.Quaternion rotation, int deathVisualSlot, bool isProjectile)
	{
		if (deathVisualSlot >= 0)
		{
			EffectContract? effect = _combatContent.Index.GetEffect(deathVisualSlot);
			if (effect is not null && _skillContext is not null)
			{
				_skillContext.Commands.SpawnEffect(
					effect.DefId,
					new SpawnPoint(
						ToNumerics(position),
						new System.Numerics.Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W)));
				return;
			}
		}

		// 没有配销毁特效：子弹仍保留原来的缩小球表现，其它实体静默回收。
		if (isProjectile)
		{
			_despawnFx?.Play(position, rotation);
		}
	}

	private Node3D EnsureViewsRoot()
	{
		Node3D? existing = _owner.GetNodeOrNull<Node3D>("Views");
		if (existing is not null)
		{
			return existing;
		}
		Node3D root = new Node3D { Name = "Views" };
		_owner.AddChild(root);
		return root;
	}

	/// <summary>管线里有哪些系统（诊断用：输入不生效时第一眼看这里）。</summary>
	public string PipelineDiagnostics => PipelineNameList();

	/// <summary>诊断：玩家实体身上某个属性的最终值（读不到属性表时返回 NaN）。</summary>
	public float PlayerStat(StatId stat)
	{
		IReadOnlyStatView? view = _stats.ViewOf(_player);
		return view is null ? float.NaN : view.Get(stat);
	}

	/// <summary>
	/// progression 内容源（可空）。仅 <see cref="GrantAffixesById"/> 的 id 解析用它；
	/// 未注入时其余功能照常，只有按 id 授予词条会明确抛错。
	/// <para>由调用方注入而不是构造时加载 <c>data/generated/progression.json</c>：
	/// 那会让所有不关心词条的既有测试因缺生成物而变红。</para>
	/// </summary>
	public ProgressionContentTable? ProgressionContent
	{
		get => _progressionContent ?? _content.Progression;
		set
		{
			_progressionContent = value;
			// 同一份表要交给内容集：出生装备/词条（StartingWeaponOf / AffixesOf）在数据层解析，
			// 只设会话字段会让它们仍去加载生成物（测试注入因此失效）。
			_content.SetProgression(value);
		}
	}

	private ProgressionContentTable? _progressionContent;

	/// <summary>本局 progression 持有状态（装备/遗物/升级）；<c>null</c> = 尚未接管，保持出生数据行为。</summary>
	private ProgressionRunState? _runState;

	/// <summary>本局 progression 持有状态（装备界面 T177 的读写入口）。</summary>
	public ProgressionRunState? RunState => _runState;

	/// <summary>当前生效的词条 id（人物常驻 + 装备 + 遗物 + 升级）；未接管 runstate 时只返回人物常驻。</summary>
	public IReadOnlyList<string> ActiveAffixIds =>
		_runState is null
			? _content.VariantAffixIdsOf(_assembly.DefinitionSlot)
			: _runState.CollectAffixIds(_content.VariantAffixIdsOf(_assembly.DefinitionSlot));

	/// <summary>
	/// 接管本局 progression 状态：设置后立刻按当前状态重算一次玩家词条。
	/// <para>
	/// 武器契约由 <see cref="_weaponStatsSource"/> 的运行时回调在解析时读取，
	/// 因此在接管之前既有出生装备行为完全不变。
	/// </para>
	/// </summary>
	public void AttachRunState(ProgressionRunState state)
	{
		_runState = state ?? throw new ArgumentNullException(nameof(state));

		// 继承出生装备：接管后武器解析只看 runstate；若它还不持装备，
		// 出生装备（如 first_hero 的 equip_ak47）会被「空手」覆盖，玩家开局直接没枪。
		if (_runState.EquippedEquipmentId is null
			&& !string.IsNullOrEmpty(_assembly.Variant.StartingEquipmentId))
		{
			_runState.TryEquip(_assembly.Variant.StartingEquipmentId);
		}

		ReapplyPlayerProgression();
	}

	/// <summary>装备一件装备并重算玩家词条（行不存在返回 <c>false</c>，状态不变）。</summary>
	public bool TryEquip(string equipmentId)
	{
		if (_runState is null || !_runState.TryEquip(equipmentId))
		{
			return false;
		}
		ReapplyPlayerProgression();
		return true;
	}

	/// <summary>卸下当前装备并重算玩家词条（本来就空手返回 <c>false</c>）。</summary>
	public bool Unequip()
	{
		if (_runState is null || !_runState.Unequip())
		{
			return false;
		}
		ReapplyPlayerProgression();
		return true;
	}

	/// <summary>获得遗物并重算玩家词条（行不存在返回 <c>false</c>；已拥有幂等返回 <c>true</c>）。</summary>
	public bool AddRelic(string relicId)
	{
		if (_runState is null || !_runState.AddRelic(relicId))
		{
			return false;
		}
		ReapplyPlayerProgression();
		return true;
	}

	/// <summary>选择升级奖励并重算玩家词条（行不存在返回 <c>false</c>；已选过幂等返回 <c>true</c>）。</summary>
	public bool ChooseLevelUp(string levelUpId)
	{
		if (_runState is null || !_runState.ChooseLevelUp(levelUpId))
		{
			return false;
		}
		ReapplyPlayerProgression();
		return true;
	}

	/// <summary>
	/// 把当前 <see cref="_runState"/> 的词条**整体替换**进玩家属性表（不在每帧重算，只在动作时一次）。
	/// <para>
	/// base 只取人物常驻词条（<see cref="CharacterContentSet.VariantAffixIdsOf"/>）：
	/// 出生装备词条已由 runstate 的装备项负责，重复计入会让「信念」之类词条翻倍。
	/// </para>
	/// </summary>
	private void ReapplyPlayerProgression()
	{
		if (_runState is null || _player.IsNone)
		{
			return;
		}

		int definitionSlot = _assembly.DefinitionSlot;
		if (!_stats.TryGetOwnerOfDefinition(definitionSlot, out Entity owner))
		{
			return;
		}

		IReadOnlyList<string> affixIds = _runState.CollectAffixIds(_content.VariantAffixIdsOf(definitionSlot));
		affixIds = AppendCurrentWeaponAffixes(affixIds);
		List<AffixEntry> entries = ResolveAffixEntries(affixIds);
		Game.Core.Content.WeaponContract? weapon = EquippedWeaponContract();
		if (weapon is not null)
		{
			Game.Data.WeaponStatEntries.Append(_content.StatPacks, weapon.StatPackageId, entries);
		}
		_stats.ReplaceAffixes(owner, entries.ToArray());
		ApplyRuntimeWeapon();
		// T208：武器换了 ⇒ 它的 SkillLoadoutId 也可能换了，技能包必须跟着重建（否则换枪后左键还是老技能）。
		RebuildPlayerLoadout();
	}

	/// <summary>把当前武器行的 Affixes 追加进词条列表（去重保序）。武器可能正在换枪，取 PendingContractSlot 优先。</summary>
	private IReadOnlyList<string> AppendCurrentWeaponAffixes(IReadOnlyList<string> baseIds)
	{
		if (_combatContent is null || _player.IsNone || !_world.TryGet<Game.Combat.WeaponState>(_player, out Game.Combat.WeaponState ws))
		{
			return baseIds;
		}
		int slot = ws.HasPendingSwap ? ws.PendingContractSlot : ws.ContractSlot;
		Game.Core.Content.WeaponContract? weapon = slot >= 0 ? _combatContent.Index.GetWeapon(slot) : null;
		if (weapon is null || weapon.AffixIds.Count == 0)
		{
			return baseIds;
		}
		var result = new List<string>(baseIds);
		var seen = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; i < weapon.AffixIds.Count; i++)
		{
			string id = weapon.AffixIds[i];
			if (!string.IsNullOrEmpty(id) && seen.Add(id))
			{
				result.Add(id);
			}
		}
		return result;
	}

	/// <summary>
	/// 把当前装备映射成待切换的 weapon 契约槽位，交给 <see cref="WeaponTriggerSystem"/> 下一帧落地。
	/// <para>
	/// <b>不直接写 <c>WeaponState.ContractSlot</c></b>：它是武器计时字段，唯一写入方是
	/// <see cref="WeaponTriggerSystem"/>（J1）。这里只登记 <c>HasPendingSwap/PendingContractSlot</c>，
	/// 由它统一清阶段/冷却并写 <c>ContractSlot</c>。
	/// </para>
	/// <para>
	/// 玩家实体当前没有 <see cref="Game.Combat.WeaponState"/> 时直接跳过（出生即空手的极端场景）；
	/// 那种情况下先回到场景再装备，需要重载场景才会获得武器能力。
	/// </para>
	/// </summary>
	private void ApplyRuntimeWeapon()
	{
		if (_runState is null || _player.IsNone)
		{
			return;
		}
		if (!_world.TryGet(_player, out Game.Combat.WeaponState weapon))
		{
			return;
		}

		int slot = Game.Combat.WeaponState.NoContractSlot;
		string? equipmentId = _runState.EquippedEquipmentId;
		if (equipmentId is not null)
		{
			// WeaponOfEquipment 返回的就是 combat 武器 id（武器唯一真源），直接查契约槽位。
			string? weaponId = _content.WeaponOfEquipment(equipmentId);
			if (!string.IsNullOrEmpty(weaponId))
			{
				int resolved = _combatContent.Index.WeaponSlotOf(weaponId);
				if (resolved != ContentIndex.NoneSlot)
				{
					slot = resolved;
				}
			}
		}

		weapon.HasPendingSwap = true;
		weapon.PendingContractSlot = slot;
		_world.Set(_player, weapon);
	}

	/// <summary>
	/// 运行期武器接管：只有玩家定义槽位且已 <see cref="AttachRunState"/> 时才返回 <c>true</c>。
	/// <para><paramref name="weaponDefId"/> 为 <c>null</c> 表示空手 —— 必须能覆盖掉出生武器，否则「卸下装备」无从表达。
	/// 返回的就是 combat 武器 id（<c>combat.xlsx/Weapons.Id</c>）。</para>
	/// </summary>
	private bool TryResolveRuntimeWeapon(int definitionSlot, out string? weaponDefId)
	{
		weaponDefId = null;
		if (_runState is null || definitionSlot != _assembly.DefinitionSlot)
		{
			return false;
		}

		string? equipmentId = _runState.EquippedEquipmentId;
		weaponDefId = equipmentId is null ? null : _content.WeaponOfEquipment(equipmentId);
		return true;
	}

	/// <summary>给某个已出生实体追加已解析的词条（升级/遗物/装备的授予入口）。</summary>
	public bool GrantAffixes(Entity owner, ReadOnlySpan<AffixEntry> affixes) => _stats.GrantAffixes(owner, affixes);

	/// <summary>
	/// 按词条 id 给实体追加词条。未注入 progression 内容源时抛
	/// <see cref="InvalidOperationException"/>；未知 id 抛 <see cref="ArgumentException"/>（不静默跳过）。
	/// </summary>
	public bool GrantAffixesById(Entity owner, IEnumerable<string> affixIds)
	{
		if (affixIds is null)
		{
			throw new ArgumentNullException(nameof(affixIds));
		}
		if (ProgressionContent is null)
		{
			throw new InvalidOperationException(
				"未注入 progression 内容源（CharacterSession.ProgressionContent 为 null），无法按 id 解析词条。"
				+ "请先注入 ProgressionContentTable.Build()。");
		}

		var entries = ResolveAffixEntries(affixIds);
		return _stats.GrantAffixes(owner, entries.ToArray());
	}

	/// <summary>把词条 id 解析成 <see cref="AffixEntry"/>；未注入内容源/未知 id 一律抛错（不静默跳过）。</summary>
	private List<AffixEntry> ResolveAffixEntries(IEnumerable<string> affixIds)
	{
		if (ProgressionContent is null)
		{
			throw new InvalidOperationException(
				"未注入 progression 内容源（CharacterSession.ProgressionContent 为 null），无法按 id 解析词条。"
				+ "请先注入 ProgressionContentTable.Build()。");
		}

		var entries = new List<AffixEntry>();
		foreach (string affixId in affixIds)
		{
			if (!ProgressionContent.TryGetAffix(affixId, out AffixContent affix))
			{
				throw new ArgumentException(
					string.Concat("未知词条 id '", affixId, "'：progression.xlsx/Affixes 里没有这一行。"),
					nameof(affixIds));
			}
			entries.Add(new AffixEntry(affix.StatId, affix.Value, affix.AmplifiesDamage));
		}
		return entries;
	}

	private string PipelineNameList()
	{
		if (_pipeline is null)
		{
			return "<none>";
		}
		System.Text.StringBuilder names = new System.Text.StringBuilder();
		for (int m = 0; m < _pipeline.ModuleNames.Count; m++)
		{
			string id = _pipeline.ModuleNames[m];
			System.Collections.Generic.IReadOnlyList<string> sys = _pipeline.SystemNamesOfModule(id);
			names.Append(id).Append('[');
			for (int i = 0; i < sys.Count; i++)
			{
				if (i > 0)
				{
					names.Append(',');
				}
				names.Append(sys[i]);
			}
			names.Append("] ");
		}
		return names.ToString();
	}
	/// <summary>速度积分系统（与 <c>MoveAimSystem</c> 一起注册，见安装阶段的 ④）。</summary>
	private MovementSystem? _movement;

	/// <summary>帧末派发：把本帧攒下的玩法事件交给订阅方（v1 只清队列，表现层按需扩展）。</summary>
	private void DispatchEvents()
	{
		// 帧末派发：把本帧攒下的玩法事件交给订阅方（此时命令已经 Flush，句柄可靠）。
		_appEvents?.Dispatch(null);
	}

	/// <summary>视图桥阶段：先还后租，再推变换（顺序错了会看到同一帧内视图错位）。</summary>
	private void SyncViews(float alpha, bool stepAdvanced)
	{
		_visualBridge?.ReapDead(_world);
		_visualBridge?.RentMissing(_viewQuery);
		// 外观必须在本帧「租出之后、推变换之前」套：新实体的 View.Slot 此刻才分配好，
		// 晚一帧才套外观的话，第一帧会看到一个空壳（没有网格 = 看不见）。
		_viewDirector?.ApplyAll(_world, _appearanceQuery);
		_viewDirector?.ApplyHitFlash(_world, _incomingViewQuery);
		// 动画状态求值放在外观/闪白之后：本帧的外观与受击窗口已经落定，状态机读到的是最新事实。
		// 它只读 ECS、只写 AnimationPlayer（没有播放器时静默），与视图桥的「先还后租再推变换」互不影响。
		_animationDirector?.Refresh(_world, _viewQuery);
		_transformBridge?.Push(alpha, stepAdvanced);

		// ★ 可见性最后统一落盘：上面每个环节都只登记「我想要它可见/隐藏」，这里才真正写 Visible。
		//   顺序无关后，「被剔除的实体因为别处置了一次 true 而永远可见」这类幽灵节点就不会再出现。
		_views?.ApplyVisibility();

	}

	/// <summary>第一次 <see cref="Tick"/> 时投出玩家生成请求。</summary>
	/// <remarks>
	/// <b>为什么出生不在构造函数里</b>：生成实体是结构变更（J5），必须发生在管线的装配阶段；
	/// 构造函数跑在 <c>pipeline.Build()</c> 之后、但世界还没 tick 过，那时入队也可以 ——
	/// 只是"入队时机"和"实体出现时机"差了一帧，日志更容易读（先看 [Hero] variant=…，再看 [Hero] 出生）。
	/// </remarks>
	public void RequestSpawn()
	{
		if (_spawnRequested)
		{
			return;
		}
		_spawnRequested = true;
		// ★ T160：玩家武器只认出生装备。是否带枪由 ActorAssemblySystem 经 IWeaponStatsSource
		//   的「能否解析到契约槽位」最小查询决定；这里只用于日志。
		bool hasStartingWeapon = _weaponStatsSource is not null
			&& _weaponStatsSource.TryGetWeaponContractSlot(_assembly.DefinitionSlot, out _);
		_spawnQueue.Enqueue(new ActorSpawnRequest(_assembly.DefinitionSlot, SpawnPosition));
		GD.Print(
			"[Hero] variant=", VariantId,
			" assembly=", AssemblyId,
			" modules=", _assembly.Modules.ToLogString(),
			" definitionSlot=", _assembly.DefinitionSlot,
			" startingEquipment=", _assembly.Variant.StartingEquipmentId.Length == 0
				? "(none)"
				: _assembly.Variant.StartingEquipmentId,
			" weapon=", hasStartingWeapon ? "(starting equipment)" : "(bare hands)");
	}

	// ─────────────────────────────────────────────────────────────
	// 每帧
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 跑一帧：ECS 管线（含视图桥）+ 表现层（相机 / 准星 / HUD）。
	/// <para>
	/// 分工：管线负责"角色怎么动、怎么打"；本方法后半段负责"相机怎么跟、准星摆哪、HUD 推什么"。
	/// 表现层只读世界、不写世界（J5 在视图侧的对应约束）。
	/// </para>
	/// </summary>
	/// <param name="deltaSeconds">本帧实际时长（秒）。</param>
	/// <param name="timeScale">时间缩放（调试慢放用；1 = 正常）。</param>
	public void Tick(float deltaSeconds, float timeScale = 1f)
	{
		if (_disposed || _fixed is null)
		{
			return;
		}

		_elapsedSeconds += deltaSeconds;

		// ① 出生：第一次 Tick 时把请求交给装配系统（本帧的 PreUpdate 就会变成实体）。
		if (!_spawnRequested)
		{
			RequestSpawn();
		}

		// ② 鼠标 → 世界点：先喂玩家位置（瞄准源按屏幕基换算），再让管线消费意图。
		if (_cursorAim is not null)
		{
			_cursorAim.SetPlayerContext(PlayerPositionGodot());
		}

		// ②a 瞄准接缝：宿主把「光标世界点」写进 AimTarget（组件文档指定宿主是唯一写入方；
		//     AimAtCursorSystem 只做距离夹取与转向平滑）。不写这一步，AimTarget.Point 永远是初值，
		//     FireProjectileSkill 会一直朝装配时的 +Z 开枪 —— 鼠标怎么动都没用。
		if (_cursorAim is not null && _cursorAim.HasWorldPoint
			&& !_player.Equals(Entity.None) && _world.Has<AimTarget>(_player))
		{
			// 命中敌人：点就是胶囊上的命中点（带高度，弹道可向上）；
			// 没命中敌人：点抬到射手躯干高度，让地面弹道保持水平（成群怪可穿透）。
			Godot.Vector3 aimPoint = _cursorAim.WorldPoint;
			if (!_cursorAim.HasTargetHit)
			{
				aimPoint.Y = PlayerTorsoHeight();
			}

			AimTarget aim = _world.Get<AimTarget>(_player);
			aim.Point = ToNumerics(aimPoint);
			aim.HasTarget = true;
			aim.PointIsTarget = true;
			_world.Set(_player, aim);
		}

		// ②b 相机基：把本帧的屏幕基写进 CameraFrame 实体，ScreenMoveIntentSystem 在固定步里读它。
		//     必须发生在意图源（PreUpdate）写完之后、固定步读取之前。
		WriteCameraFrame();

		// ③ ECS 一帧（PreUpdate → FixedUpdate×N → Update → LateUpdate → 命令提交 → 事件派发 → 视图桥）。
		_fixed.Tick(deltaSeconds, timeScale);

		// ④ 实体可能本帧才出生：出生后才有位置、才有属性。
		//    先给**所有**新装配实体绑属性表（AI 的感知参数从这里读），再定位玩家。
		BindAssembledStats();
		ResolvePlayer();

		// ④a 诊断读数：意图（Q16 → float）与世界方向都从组件读，宿主不再自己缓存计算过程。
		if (!_player.IsNone)
		{
			if (_world.TryGet<ActorIntent>(_player, out ActorIntent intent))
			{
				// Q16 → float。1/65536 是定点表示的还原系数（不是玩法数值）。
				const float FixedToFloat = 1f / 65536f; // arch-ok: Q16 定点还原系数
				LastDriveX = intent.MoveX * FixedToFloat;
				LastDriveY = intent.MoveY * FixedToFloat;
			}
			if (_world.TryGet<MoveIntent>(_player, out MoveIntent move))
			{
				LastMoveWorld = move.Velocity;
			}
		}

		Godot.Vector3 playerPos = ToGodot(PlayerPosition());

		// 震屏状态机与相机解耦：相机未接管时也要推进 trauma/峰值，否则固定机位与 headless 会读到假零。
		_screenShake?.Tick(deltaSeconds);

		// ⑤ 相机：跟玩家；玩家还没出生时跟出生点（避免第一帧相机在地图外）。
		//    ★ 被外部停用时整段跳过：否则每帧又把相机拽回俯视，外部接管等于没接管。
		if (_cameraRig is not null && !_followCameraSuspended)
		{
			// 相机前瞻读「光标世界点」而不是瞄准方向：方向模长恒为 1，里面没有「光标离角色多远」
			// 这个信息，偏移会永远顶在封顶值上（旧实现即如此，也是「晕」的根因）。
			// 没有有效光标（headless / 鼠标未入窗）时传 hasCursor=false，rig 保持上一帧偏移。
			bool hasCursor = _cursorAim is not null && _cursorAim.HasWorldPoint;
			Godot.Vector3 cursorPoint = hasCursor ? _cursorAim!.WorldPoint : playerPos;

			// 震屏偏移只在这里下发给相机（状态机已在上方相机分支外无条件推进）。
			_cameraRig.SetShakeOffset(_screenShake?.Offset ?? Godot.Vector3.Zero);

			if (_snapCameraOnce)
			{
				// 特写截图用：请求方在拍照前调用 SnapCameraToPlayer()，让相机**立刻**贴到玩家身上，
				// 而不是等 FollowLerp 收敛（收敛要十几帧，拍出来还是旧构图 —— hero_closeup 与
				// dungeon_overview 几乎同图那次事故的根因）。
				_snapCameraOnce = false;
				_cameraRig.SnapTo(playerPos, cursorPoint, hasCursor);
			}
			else
			{
				_cameraRig.Tick(playerPos, cursorPoint, hasCursor, deltaSeconds);
			}
		}

		// 幸运闪屏是屏幕空间表现，与相机是否接管无关：固定在这里推进，保证 headless 也走同一条时间线。
		_screenFlash?.Tick(deltaSeconds);

		// ⑥ 准星：落在鼠标的世界点上（这个世界点同时也是子弹会飞过去的方向）。
		if (_crosshair is not null && _cursorAim is not null)
		{
			if (_cursorAim.HasWorldPoint)
			{
				_crosshair.PlaceAt(_cursorAim.WorldPoint, true);
			}
			else
			{
				_crosshair.HideCrosshair();
			}
		}

		// ⑦ 外观：按 ViewAppearance 组件给视图池里的节点换模型/配色（只改已是池内的节点）。
		_viewDirector?.ApplyAll(_world, _viewQuery);

		// ⑧ 累计施放统计（SkillCastSystem 的计数器每帧归零，这里把它们累加成这一局共开了几枪）。
		if (_skillCast is not null)
		{
			_castsTotal += _skillCast.CastCount;
			_rejectsTotal += _skillCast.RejectCount;
		}

		// ⑨ HUD：每帧一次快照。数值全部来自装配期缓存的属性表，不做结算。
		BuildHudSnapshot();
		_hudPanel?.Submit(_hud);
		_hudSubmits++;

		if (_spawnRequested)
		{
			_framesSinceSpawn++;
		}
	}

	/// <summary>
	/// 冒烟用：让玩家持续"瞄准 +X 并按住左键"。
	/// <para>
	/// <b>为什么写在意图源里而不是直接写组件</b>：<c>ActorIntentSystem</c> 每帧用意图源的采样结果
	/// <u>整体覆盖</u> <c>ActorIntent</c>，在管线之前写进去的值会被抹掉。这里改成"伪造一次键鼠采样"，
	/// 下游（技能门控 / 子弹生成 / HUD）全部走真实路径 —— 于是 headless 与截图脚本也能证明
	/// "按下左键 → 出子弹"这条链是通的，而它证明的东西和真的按一下左键是同一件事。
	/// </para>
	/// </summary>
	public void PressPrimaryForSmoke()
	{
		if (_player == Entity.None)
		{
			return;
		}
		InputIntentSource.ForceAimAndPrimary(Godot.Vector3.Forward with { Z = 1f, X = 1f, Y = 0f });
	}

	/// <summary>停止冒烟开火，恢复正常键鼠采样。</summary>
	public void StopSmokeFire() => InputIntentSource.ForceInput(null);

	/// <summary>
	/// 请求"下一帧把相机硬贴到玩家身上"。
	/// <para>
	/// <b>为什么需要这个</b>：相机平时走 <see cref="TopDownCameraRig.Tick"/> 的指数收敛（手感要求，
	/// 不能一帧瞬移）。但截图流程里没有"等几秒让镜头稳定"的余地 —— 只等几帧的话画面还停在旧构图上，
	/// 于是角色特写与总览几乎一模一样（这是实际发生过的事故）。<see cref="TopDownCameraRig.SnapTo"/>
	/// 只影响被显式要求的那一帧，不改变跟随参数，因此是"给截图用的一次性瞬移"而非手感调整。
	/// </para>
	/// </summary>
	public void SnapCameraToPlayer()
	{
		_snapCameraOnce = true;
	}

	/// <summary>
	/// 伤害事件 → 玩家侧表现反馈（震屏 + 幸运闪屏）。只有<b>玩家造成的伤害</b>才触发：
	/// 敌人打玩家不震也不闪，否则挨打与出手的画面反馈混在一起，读不出「这一下是我打出去的」。
	/// <para>
	/// <b>闪屏为什么复用这一条订阅</b>：再订阅一次 <see cref="DamageApplied"/> 会有两条同源过滤逻辑，
	/// 日后改过滤条件必然只改一条 —— 表现分叉且不报错。震屏与闪屏是同一件「玩家出手」的两层反馈。
	/// </para>
	/// </summary>
	/// <param name="payload">结算完成后的伤害事件。</param>
	private void OnPlayerDamageFeedback(DamageApplied payload)
	{
		if (_player.IsNone)
		{
			return;
		}
		if (payload.Source.Index != _player.Index || payload.Source.Generation != _player.Generation)
		{
			return;
		}

		_screenShake?.AddTrauma(ScreenShakeStyles.TraumaFor(payload.Amount, payload.IsCrit, in _shakeTuning));
		if (payload.IsLucky)
		{
			_screenFlash?.TriggerLuckyFlash();
		}
	}

	/// <summary>释放：解绑输入回调、清空内部表（节点由场景树负责销毁）。</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		if (_cursorAim is not null)
		{
			_cursorAim.WorldPointChanged -= OnWorldPointChanged;
		}
		// 退订伤害事件：会话销毁后总线若还在（场景重建共用同一个 AppEvents），残留订阅会对着
		// 已释放的震屏状态继续 Trigger（静默空转，也会让下一次会话的计数被污染）。
		if (_appEvents is not null)
		{
			_appEvents.Bus.Unsubscribe(in _shakeToken);
		}
		_screenShake = null;
		_screenFlash?.Dispose();
		_screenFlash?.QueueFree();
		_screenFlash = null;
		Feedback?.Dispose();
		_actorFx?.Dispose();
		_actorFx = null;
		_viewDirector?.ClearStyles();
		_viewDirector = null;
		_animationDirector = null;
		// 销毁特效池是本会话挂在 Views 根下的子节点；运行期换图/重建会话时它不会被视图池连带释放，
		// 必须在这里显式摘掉（否则每换一次图就漏一整池 MeshInstance3D）。
		_despawnFx?.QueueFree();
		_despawnFx = null;
		// 视图池的节点由本会话 new 出来（见 Create 处的 new ViewRegistry），生命周期归这里。
		// 它们已挂在场景树的 Views 节点下，场景退出时会被连带销毁，所以「不显式释放」在当前
		// 退出路径下并不产生泄漏；显式释放的意义是**运行期换图 / 重建会话**（那时旧节点没有人回收）。
		_views?.Dispose();
		_views = null;
		_visualBridge = null;
		_transformBridge = null;
	}

	// ─────────────────────────────────────────────────────────────
	// 内部：实体
	// ─────────────────────────────────────────────────────────────

	private void BindAssembledStats()
	{
		if (_assemblySystem is null || _stats is null)
		{
			return;
		}

		for (int i = 0; i < _assemblySystem.LastAssembled.Count; i++)
		{
			Entity entity = _assemblySystem.LastAssembled[i];
			if (_stats.ViewOf(entity) is not null)
			{
				// 已经绑过（LastAssembled 可能跨帧保留同一批实体）：不重复 Compose。
				continue;
			}
			if (!_world.TryGet(entity, out ActorIdentity identity))
			{
				continue;
			}

			ActorDefinition? definition = _content.Definitions.Get(identity.DefinitionSlot);
			if (definition is null)
			{
				GD.PushWarning("[Hero] 实体 ", entity.Index, ":", entity.Generation,
					" 的定义槽位 ", identity.DefinitionSlot, " 找不到角色定义，属性表未绑定。");
				continue;
			}
			_stats.Bind(entity, definition.StatPackageIds, identity.DefinitionSlot);
		}
	}

	private void ResolvePlayer()
	{
		if (_player != Entity.None)
		{
			return;
		}

		// 实体是装配系统本帧造出来的 —— 以「它交付的那个实体」为准，而不是反过来按属性表找。
		// 属性快照在出生后立刻绑定（见 BindStats）。
		if (_assemblySystem is null || _assemblySystem.LastAssembled.Count == 0)
		{
			return;
		}

		// ★ 不能直接取「最后一个」：同一帧里别人（训练房的假人、刷怪系统）也可能提交出生请求，
		//   最后一个交付的实体未必是玩家。取错的表现是"玩家是假的" —— 位置永远不变、输入
		//   喂给了另一个实体，而日志上一切正常（它确实出生了）。判据用阵营这个已有标签。
		Entity owner = Entity.None;
		for (int i = _assemblySystem.LastAssembled.Count - 1; i >= 0; i--)
		{
			Entity candidate = _assemblySystem.LastAssembled[i];
			if (_world.TryGet<Team>(candidate, out Team team) && team.Value == TeamId.Player)
			{
				owner = candidate;
				break;
			}
		}

		if (owner.Equals(Entity.None))
		{
			// 本帧交付的都是别家的实体，玩家还没出生：下一帧再看。
			return;
		}
		_player = owner;
		BindStats(owner);
		// ★ T226：出生前构建的技能包用的是「内容层出生武器」的回退；实体身上此时才有真正的
		//   WeaponState.ContractSlot。出生后重建一次，保证武器技能包按槽覆盖人物包真的生效。
		RebuildPlayerLoadout();
		System.Numerics.Vector3 pos = PlayerPosition();
		// 出生时玩家有没有 View 组件 + 视图池租了几次 —— 「人物隐形」的唯一机器证据就在这两项（应为 True / > 0）。
		GD.Print("[Hero] 出生 entity=", owner.Index, ":", owner.Generation,
			" hasView=", _world.Has<View>(owner),
			" rentedViews=", _visualBridge?.LastRentedCount ?? -1,
			" pos=", pos.X.ToString("F2"), ",", pos.Y.ToString("F2"), ",", pos.Z.ToString("F2"),
			" 血量上限=", _stats.ViewOf(owner)?.Get(StatId.HpMax).ToString("F0"));
		PlayerBorn?.Invoke(owner);
	}

	/// <summary>
	/// 玩家实体刚出生（绑定属性表之后立刻触发一次）。
	/// <para>宿主场景用它做「出生后才可能做的事」（例如把无头走查的时间轴交给这个实体），
	/// 这样调用方不必轮询「出生了没有」，也不会拿到一个出生前的占位号。</para>
	/// </summary>
	public event Action<Entity>? PlayerBorn;

	/// <summary>出生武器契约（玩家来自出生装备；怪物来自天生武器）。</summary>
	private Game.Core.Content.WeaponContract? StartingWeaponContract()
	{
		if (_combatContent is null)
		{
			return null;
		}
		string? weaponId = _content.WeaponOfActor(_assembly.Id);
		if (string.IsNullOrEmpty(weaponId))
		{
			return null;
		}
		int slot = _combatContent.Index.WeaponSlotOf(weaponId);
		return slot == ContentIndex.NoneSlot ? null : _combatContent.Index.GetWeapon(slot);
	}

	/// <summary>当前运行期装备的武器契约；空手返回 null（卸下武器后其属性必须一起消失）。</summary>
	private Game.Core.Content.WeaponContract? EquippedWeaponContract()
	{
		if (_combatContent is null || _runState is null)
		{
			return null;
		}
		string? equipmentId = _runState.EquippedEquipmentId;
		if (string.IsNullOrEmpty(equipmentId))
		{
			return null;
		}
		string? weaponId = _content.WeaponOfEquipment(equipmentId);
		if (string.IsNullOrEmpty(weaponId))
		{
			return null;
		}
		int slot = _combatContent.Index.WeaponSlotOf(weaponId);
		return slot == ContentIndex.NoneSlot ? null : _combatContent.Index.GetWeapon(slot);
	}

	/// <summary>把实体的属性快照登记进表（装配期已经折叠过，这里只是取视图，不做结算）。</summary>
	private void BindStats(Entity owner)
	{
		// 组件里存的是"五层数值包的槽位号"（J2：组件必须 unmanaged，不能放 id 字符串）。
		// 但装配时的包 id 就是装配清单自己给的 —— 直接用它 Compose，不必把槽位号再翻回来。
		// DefinitionSlot 就是 ActorDefinitionRegistry 的槽位号，仓库按它取到定义行再给包 id。
		ActorDefinition? definition = _content.Definitions.Get(_assembly.DefinitionSlot);
		if (definition is null)
		{
			GD.PushWarning("[Hero] 找不到角色定义槽位 ", _assembly.DefinitionSlot, "，属性表未绑定。");
			return;
		}
		// ★ T160：出生词条（人物 VariantAssembly.Affixes + 出生装备 Equipments.Affixes，
//   由 CharacterContentSet.AffixesOf 一次算好，这里只灌一次）必须随首次绑定一起灌进去。
		//   只在 BindAssembledStats 里灌是错的：ResolvePlayer 随后会再 Bind 一次（无词条），
		//   把词条清空 —— 症状是"数据里写了 +20% 伤害，HUD 却还是 1.0"。
		AffixEntry[] birthAffixes = _content.AffixesOf(_assembly.DefinitionSlot);
		var starting = new List<AffixEntry>(birthAffixes);
		Game.Core.Content.WeaponContract? weapon = StartingWeaponContract();
		if (weapon is not null)
		{
			Game.Data.WeaponStatEntries.Append(_content.StatPacks, weapon.StatPackageId, starting);
		}
		_stats.Bind(owner, definition.StatPackageIds, starting.ToArray(), _assembly.DefinitionSlot);
		GD.Print("[Hero] 出生词条 ", starting.Count, " 条，DamageMul=",
			_stats.ViewOf(owner)?.Get(StatId.DamageMul).ToString("F3") ?? "?");
	}

	/// <summary>
	/// 玩家当前位置（世界坐标，米）；还没出生时返回出生点。
	/// <para>公开是给宿主场景（走查/截图）用的只读读数 —— 表现层不反写玩法状态。</para>
	/// </summary>
	public System.Numerics.Vector3 PlayerPosition()
	{
		if (_player != Entity.None && _world.TryGet(_player, out Game.Core.Ecs.Transform3 t))
		{
			return t.Position;
		}
		return SpawnPosition;
	}

	/// <summary>玩家位置（Godot 侧表示，供表现层使用）。</summary>
	private Godot.Vector3 PlayerPositionGodot() => ToGodot(PlayerPosition());

	/// <summary>射手躯干中心高度（脚底 + 受击高度/2；没有 Hurtbox 时就是脚底）。</summary>
	private float PlayerTorsoHeight()
	{
		float y = PlayerPositionGodot().Y;
		if (!_player.IsNone && _world.TryGet<Hurtbox>(_player, out Hurtbox body) && body.Height > 0f)
		{
			y += body.Height * 0.5f; // arch-ok: 躯干中心 = 受击高度的一半（几何推导，不是玩法数值）
		}
		return y;
	}

	/// <summary>玩家世界的当前位置（Godot 坐标，截图与调试面板用）。</summary>
	public Godot.Vector3 PlayerWorldPosition() => PlayerPositionGodot();

	/// <summary>
	/// 探针专用：把人物瞬移到指定位置（世界米）。
	/// <para>
	/// 用来制造<b>真实位移</b>，从而让「相机跟没跟上」成为可判定的命题。
	/// 人物静止时，"跟随"与"不跟随"的观测值完全相同 —— 那种测法是假绿。
	/// </para>
	/// </summary>
	/// <param name="position">目标位置（世界米）。</param>
	/// <returns>是否成功写入了人物实体。</returns>
	public bool MovePlayerForProbe(System.Numerics.Vector3 position)
	{
		if (_player == Entity.None || !_world.TryGet(_player, out Game.Core.Ecs.Transform3 t))
		{
			return false;
		}

		t.Position = position;
		_world.Set(_player, t);
		return true;
	}

	/// <summary>
	/// 只读：当前相机装置（探针/调试用）。相机没建出来时为 <c>null</c>。
	/// <para>
	/// 暴露它是为了让「相机真的跟着人物」这件事**可被引擎内的自动化探针验证**。
	/// 纯函数测试只能证明弹簧数学对，证明不了 <see cref="Tick"/> 里那条调用链接对了；
	/// 而这条链路一旦断了（漏 Tick 一次、传错 focus、aim 恒为零），画面依旧能跑、日志依旧干净。
	/// </para>
	/// </summary>
	public TopDownCameraRig? CameraRigForProbe => _cameraRig;

	/// <summary>
	/// 停掉会话自己的俯视跟随相机，把镜头控制权交出去（调试自由漫游 / 过场 / 截图用）。
	/// <para>
	/// <b>为什么必须显式停</b>：<see cref="Tick"/> 每帧都会 <c>_cameraRig.Tick(...)</c> 把相机摆回
	/// "玩家身后俯视"。外部接管相机却不停这一套，表现就是「按了 WASD，画面纹丝不动」——
	/// 输入、技能、ECS 全对，只有结果不对，是最难查的一类静默失效。
	/// </para>
	/// <para>
	/// 停掉的是<b>这一套装置</b>，不是整个会话：人物照常移动、开火、结算，只是不再被镜头跟着。
	/// 恢复时调用 <see cref="ResumeFollowCamera"/>（会先 Snap 一次，避免相机从旧位置慢慢飘过来）。
	/// </para>
	/// </summary>
	/// <param name="reason">停用原因（写进日志，事后能查出"是谁把相机抢走了"）。</param>
	public void SuspendFollowCamera(string reason)
	{
		if (_cameraRig is null || _followCameraSuspended)
		{
			return;
		}
		_followCameraSuspended = true;
		GD.Print("[Hero] 俯视跟随相机已停用：", reason);
	}

	/// <summary>恢复会话自己的俯视跟随相机（并立刻 Snap 到玩家身上）。</summary>
	public void ResumeFollowCamera()
	{
		if (_cameraRig is null || !_followCameraSuspended)
		{
			return;
		}
		_followCameraSuspended = false;
		_snapCameraOnce = true;
		GD.Print("[Hero] 俯视跟随相机已恢复。");
	}

	/// <summary>俯视跟随相机当前是否被外部停用。</summary>
	public bool IsFollowCameraSuspended => _followCameraSuspended;

	/// <summary>
	/// 光标射线 → 最近的敌对受击胶囊上的瞄准点；没有命中返回 null（调用方退回地面平面）。
	/// 只读世界、不写组件。
	/// </summary>
	private Godot.Vector3? ProbeAimTarget(Godot.Vector3 origin, Godot.Vector3 direction, float maxDistance)
	{
		if (_player.IsNone || !_world.TryGet<Team>(_player, out Team playerTeam))
		{
			return null;
		}

		_aimRayOrigin = new System.Numerics.Vector3(origin.X, origin.Y, origin.Z);
		_aimRayDirection = new System.Numerics.Vector3(direction.X, direction.Y, direction.Z);
		_aimRayMaxDistance = maxDistance;
		_aimHitFraction = float.PositiveInfinity;
		_aimProbeTeam = playerTeam.Value;

		// 四列查询超出内核的 3 元泛型重载，走显式组件表（与 HitDetectionSystem 同一写法）。
		Query query = _aimTargetQuery ??= _world.Query(new[]
		{
			_world.Register<IncomingDamage>(),
			_world.Register<Hurtbox>(),
			_world.Register<Team>(),
			_world.Register<Transform3>(),
		});
		_aimTargetAction ??= ProbeAimTargets;
		query.ForEach(_aimTargetAction);

		return _aimHitFraction < float.PositiveInfinity
			? new Godot.Vector3(_aimHitPoint.X, _aimHitPoint.Y, _aimHitPoint.Z)
			: null;
	}

	private void ProbeAimTargets(
		Span<IncomingDamage> incoming,
		Span<Hurtbox> hurtboxes,
		Span<Team> teams,
		Span<Transform3> transforms)
	{
		for (int i = 0; i < incoming.Length; i++)
		{
			if (incoming[i].InvulnerableRemaining > 0f)
			{
				continue;
			}
			if (!_aimProbeTeam.IsHostileTo(teams[i].Value))
			{
				continue;
			}

			System.Numerics.Vector3 feet = transforms[i].Position;
			if (!AimRaycast.TryGetAimPoint(
					_aimRayOrigin, _aimRayDirection, _aimRayMaxDistance,
					feet, hurtboxes[i].Radius, hurtboxes[i].Height,
					out System.Numerics.Vector3 point, out float fraction))
			{
				continue;
			}
			if (fraction < _aimHitFraction)
			{
				_aimHitFraction = fraction;
				_aimHitPoint = point;
			}
		}
	}

	private void OnWorldPointChanged(Godot.Vector3 point)
	{
		// 鼠标世界点由 CursorAimInputSource 提供，AimTarget 组件由 AimAtCursorSystem 消费；
		// 这里只是订阅点（保持"表现层只读世界"的纪律：不在这里写组件）。
		_ = point;
	}

	// ─────────────────────────────────────────────────────────────
	// 内部：技能
	// ─────────────────────────────────────────────────────────────

	private SkillLoadout BuildRuntimeLoadout()
	{
		string loadoutId = _assembly.Variant.LoadoutId;
		if (string.IsNullOrEmpty(loadoutId))
		{
			GD.PushWarning("[Hero] 变体 ", _assembly.Id, " 没有配技能包，技能槽将为空。");
			return new SkillLoadout(_assembly.Id + "_empty");
		}

		// 技能行（Excel SkillLoads）：先收人物自己的槽位行，再让**当前武器的技能包覆盖同槽**。
		// 覆盖在装配期完成；运行期换武器后由 RebuildPlayerLoadout 重新走这条路径。
		var rowsBySlot = new Dictionary<int, CharacterSkillSpec>(CharacterSkillSpecs.SlotCount);
		for (int slotNumber = CharacterSkillSpecs.MinSlotNumber; slotNumber <= CharacterSkillSpecs.MaxSlotNumber; slotNumber++)
		{
			CharacterSkillSpec? row = _content.SkillRowOf(loadoutId, slotNumber);
			if (row is not null)
			{
				rowsBySlot[slotNumber] = row.Value;
			}
		}

		string weaponLoadoutId = ResolveWeaponLoadoutId();
		if (!string.IsNullOrEmpty(weaponLoadoutId))
		{
			for (int slotNumber = CharacterSkillSpecs.MinSlotNumber; slotNumber <= CharacterSkillSpecs.MaxSlotNumber; slotNumber++)
			{
				CharacterSkillSpec? row = _content.SkillRowOf(weaponLoadoutId, slotNumber);
				if (row is not null)
				{
					rowsBySlot[slotNumber] = row.Value;
				}
			}
		}

		var rows = new List<CharacterSkillSpec>(rowsBySlot.Count);
		for (int slotNumber = CharacterSkillSpecs.MinSlotNumber; slotNumber <= CharacterSkillSpecs.MaxSlotNumber; slotNumber++)
		{
			if (rowsBySlot.TryGetValue(slotNumber, out CharacterSkillSpec row))
			{
				rows.Add(row);
			}
		}

		SkillLoadout? built = _skillSet.BuildWithReport(
			_content, loadoutId, rows, out List<int> skippedSlots);
		if (built is null)
		{
			GD.PushWarning("[Hero] 技能包 ", loadoutId, " 没有任何可用技能。");
			return new SkillLoadout(loadoutId);
		}

		if (skippedSlots.Count > 0)
		{
			GD.PushWarning("[Hero] 技能包 ", loadoutId, " 跳过了 ", skippedSlots.Count,
				" 行（槽位号非法，行没能进技能包）：", string.Join(",", skippedSlots));
		}

		CountSkills(built, out int realSkills, out int emptySlots);
		GD.Print("[Hero] 技能包 ", loadoutId, " 实例化了 ", realSkills, " 个技能、",
			emptySlots, " 个空槽（工厂=", _skillSet.Factory.GetType().Name, "）");
		return built;
	}

	/// <summary>
	/// 当前武器技能包 id：优先读玩家实体身上生效/待切换的武器，否则回退到**内容层的出生武器入口**。
	/// <para>空串 = 该武器没有配技能包（不覆盖人物自己的技能行）。</para>
	/// <para>
	/// ★ T226：回退**不能**读 <c>_assembly.Variant.StartingWeaponId</c> —— 它只在「构建期已注入 progression」
	/// 时才有值；真实游戏里武器来自 <c>StartingEquipment</c>，该字段恒为空，读它会让武器技能包永远不生效
	/// （症状：R 键仍是大招空壳、换弹技能从不出现）。统一走 <see cref="CharacterContentSet.WeaponOfActor"/>。
	/// </para>
	/// </summary>
	private string ResolveWeaponLoadoutId()
	{
		int contractSlot = WeaponState.NoContractSlot;
		if (!_player.IsNone && _world.TryGet(_player, out WeaponState weapon))
		{
			contractSlot = weapon.HasPendingSwap ? weapon.PendingContractSlot : weapon.ContractSlot;
		}

		string fallbackWeaponId = contractSlot < 0
			? _content.WeaponOfActor(_assembly.Id) ?? string.Empty
			: string.Empty;

		return SkillLoadoutResolution.WeaponLoadoutIdOf(
			contractSlot, fallbackWeaponId, _combatContent.Index);
	}

	/// <summary>运行期换武器后重建玩家技能包（装备/卸下时调用；只在玩家已出生时生效）。</summary>
	private void RebuildPlayerLoadout()
	{
		if (_player.IsNone)
		{
			return;
		}
		SkillLoadout rebuilt = BuildRuntimeLoadout();
		_playerLoadout = rebuilt;
		// 技能包 id 不变，仓库里原地替换成带新武器技能行的版本；槽位号因此保持不变。
		_skillSet.PublishTo(_runtimeLoadouts);
		if (_world.TryGet(_player, out SkillState state))
		{
			int slot = _runtimeLoadouts.SlotOf(rebuilt.Id);
			if (slot >= 0 && slot != state.LoadoutSlot)
			{
				state.LoadoutSlot = slot;
				_world.Set(_player, state);
			}
		}
	}

	/// <summary>统计技能包的两个口径：真技能 / 空槽（T208 起不再有占位技能）。</summary>
	private static void CountSkills(SkillLoadout loadout, out int real, out int empty)
	{
		real = 0;
		empty = 0;
		for (int slotNumber = CharacterSkillSpecs.MinSlotNumber; slotNumber <= CharacterSkillSpecs.MaxSlotNumber; slotNumber++)
		{
			if (loadout.Get((SkillSlot)slotNumber) is null)
			{
				empty++;
			}
			else
			{
				real++;
			}
		}
	}

	private void BuildHudSnapshot()
	{
		_hud.EnsureSkills();

		IReadOnlyStatView? view = _stats.ViewOf(_player);
		bool hasCharacter = _player != Entity.None && view is not null;

		_hud.HasCharacter = hasCharacter;
		_hud.CharacterName = _assembly.Variant.DisplayName;
		_hud.VariantTag = _assembly.Variant.VariantTag;
		_hud.Level = _assembly.VariantIndex + 1;
		_hud.FrameSeconds = _elapsedSeconds;

		if (view is null)
		{
			return;
		}

		_world.TryGet(_player, out Health health);

		_hud.Health = new HudBar(health.Current, health.Max);

		float armor = view.Get(StatId.Armor);
		float armorK = view.Get(StatId.ArmorK);
		_hud.Armor = armor;
		// 减伤比例与战斗层同一口径：armor / (armor + k)。分母为 0（两侧都没声明）时视为无减伤。
		// 注意是 armor 在分子、k 在分母常数项：k 越大越防高，armor=6/k=100 → 5.7%。
		_hud.ArmorReduction = armor + armorK > 0f ? armor / (armor + armorK) : 0f;

		float hudScaleMul = _world.TryGet(_player, out Game.Actor.StatScale hudScale) && hudScale.SpeedMul > 0f
			? hudScale.SpeedMul
			: 1f;
		_hud.MoveSpeed = Game.Actor.MoveSpeedComposition.Compose(
			view.Get(StatId.MoveSpeed), hudScaleMul, view.Get(StatId.MoveSpeedMul));
		_hud.CritChance = view.Get(StatId.CritChance);
		_hud.CritMultiplier = view.Get(StatId.CritMultiplier);

		HudSkillSlot[] slots = _hud.Skills ?? System.Array.Empty<HudSkillSlot>();
		for (int i = 0; i < slots.Length && i + 1 < SkillSlotExtensions.TableLength; i++)
		{
			SkillSlot slot = (SkillSlot)(i + 1);
			ISkill? skill = _playerLoadout.Get(slot);
			slots[i] = new HudSkillSlot(
				hasSkill: skill is not null,
				ready: _playerLoadout.IsReady(slot),
				cooldownProgress: _playerLoadout.CooldownProgress(slot),
				remainingSeconds: _playerLoadout.CooldownRemaining(slot),
				glyph: HudGlyphs.ForSlot(slot),
				keyLabel: HudGlyphs.KeyLabelForSlot(slot));
		}

		_hud.AimAngleDeg = AimAngleDegrees();
	}

	private float AimAngleDegrees()
	{
		if (_world.TryGet(_player, out Game.Core.Ecs.Transform3 t)
			&& _world.TryGet(_cameraFrame, out CameraFrame frame)
			&& frame.Valid != 0)
		{
			// 朝向用 Rotation 的偏航角；+Z 为 0°，+X 为 90°（与 MoveAimSystem.LookTowards 一致）。
			System.Numerics.Vector3 forward = System.Numerics.Vector3.Transform(
				System.Numerics.Vector3.UnitZ,
				t.Rotation);
			// 世界 +Z 在正俯视下是屏幕下方：偏航角不能直接交给 HUD，必须投影到相机屏幕基再取角度。
			return Game.Core.Camera.AimScreenAngle.Degrees(forward, frame.Right, frame.Forward);
		}
		return 0f;
	}

	// ─────────────────────────────────────────────────────────────
	// 内部：表现
	// ─────────────────────────────────────────────────────────────

	private void BuildPresentation(Camera3D? camera, bool enableHud, bool enableCamera = true)
	{
		// 相机装置：默认接管（跟人走）。训练房这类「相机由 .tscn 摆好」的场景关掉它 ——
		// 但下面 HUD / 准星照建，它们只读世界，不依赖是谁在推相机。
		if (enableCamera)
		{
			// 相机：.tscn 里没有就现建一个（headless 与最小场景都能跑）。
			if (_cameraProvider.GetCamera() is null)
			{
				Camera3D created = new Camera3D { Name = "HeroCamera", Current = true };
				_owner.AddChild(created);
				_cameraProvider.Adopt(created);
			}

			Camera3D cam = _cameraProvider.GetCamera()!;
			// ★ 七个值一个都不能少：FollowRatePerSecond 是「每秒收敛速率」，表现层再换算成平滑时间；
			//   LookAhead* 是「鼠标方向偏移」的幅度与上限 —— 漏传画面照样跑，但策划在 Excel
			//   改这两格就永远不生效（v11「配置了但没接」的同一个坑）。
			CameraPackSettings pack = new CameraPackSettings(
				_assembly.Camera.Distance,
				_assembly.Camera.PitchDeg,
				_assembly.Camera.YawDeg,
				_assembly.Camera.FollowRatePerSecond,
				_assembly.Camera.CursorScreenHeightRatio,
				_assembly.Camera.LookAheadRatio,
				_assembly.Camera.LookAheadMaxMeters);
			CameraRigSettings rig = _viewOptions.BuildCameraSettings(pack, float.NaN);
			_cameraRig = new TopDownCameraRig(cam, rig);
			// 装配期还没有光标：传 false，偏移从 0 起步，第一帧不会先把画面推到一侧。
			_cameraRig.SnapTo(ToGodot(SpawnPosition), ToGodot(SpawnPosition), false);
		}

		// 准星：默认关闭 —— UI 层的 Drawer 已经画了屏幕中心的准星，
		// 两个准星同时存在会重影。需要"子弹落点环"时把 CrosshairVisible 打开即可。
		if (_viewOptions.CrosshairVisible)
		{
			_crosshair = new HeroCrosshair(_viewOptions);
			_owner.AddChild(_crosshair);
		}

		// 幸运闪屏：与 HUD 开关无关（headless 探针也要能验证），因此放在 enableHud 早退之前。
		// 它只是一层整屏 ColorRect，不依赖相机/HUD 任何一个节点。
		_screenFlash = new ScreenFlashLayer { Name = "LuckyScreenFlash" };
		_owner.AddChild(_screenFlash);
		_screenFlash.Initialize(_viewOptions);

		if (!enableHud)
		{
			return;
		}

		// HUD：CanvasLayer + UI 层的 Drawer。皮肤资源在 scenes/ui/character_hud_skin.tres。
		CharacterHudDrawer drawer = new CharacterHudDrawer
		{
			Name = "CharacterHudDrawer",
			Skin = LoadHudSkin(),
			// 屏幕中心的十字准星属于相机，不跟鼠标走；瞄准位置只由系统鼠标指针表示（T31）。
			ShowCrosshair = false,
		};
		_hudPanel = new HeroHudPanel(_viewOptions, CharacterHudDrawerTarget.ForDrawer(drawer))
		{
			Name = "HeroHud",
		};
		_owner.AddChild(_hudPanel);
		_hudPanel.AddChild(drawer);
		drawer.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.FullRect);
	}

	private static CharacterHudSkin? LoadHudSkin()
	{
		// 皮肤是可选资源：加载失败不该让整局起不来（退回 Drawer 的内置默认值）。
		const string HudSkinPath = "res://scenes/ui/character_hud_skin.tres";
		if (!ResourceLoader.Exists(HudSkinPath))
		{
			GD.PushWarning("[Hero] 找不到 HUD 皮肤资源 ", HudSkinPath, "，使用 UI 层内置默认参数。");
			return null;
		}
		return ResourceLoader.Load<CharacterHudSkin>(HudSkinPath);
	}

	/// <summary>
	/// 一行变体的**纯值外观描述**（数据行 → 视图层的翻译，放在这里是因为它俩只在这里相遇）。
	/// <para>
	/// 同一个世界里的每个角色都要注册它自己的外观包；第二个角色（训练房假人）照抄调用即可，
	/// 不必知道 <see cref="CharacterVisualPack"/> 有哪些列。白模阶段 <c>ModelPath</c> 为空 = 不加载任何 glb，
	/// 由 <c>ActorViewDirector</c> 回落到几何体白模。
	/// </para>
	/// </summary>
	public static ActorViewStyle BuildViewStyle(in CharacterVisualPack visual)
	{
		// TintHex 列已删（T210）：外观包不再自带染色，白模统一走默认材质色。
		// hasColor 必须显式 false —— ActorViewStyle.Colored(...) 硬编码 true，
		// 配 default(Color)=全透明 (0,0,0,0) 会让白模隐身。
		return new ActorViewStyle(
			visual.VisualSlot,
			string.IsNullOrEmpty(visual.ModelPath) ? null : visual.ModelPath,
			visual.ModelScale,
			ActorBodyShape.Arrow,
			0f, // arch-ok: 体型半径覆盖哨兵（0 = 不覆盖），非玩法数值
			0f, // arch-ok: 体型高度覆盖哨兵（0 = 不覆盖），非玩法数值
			default,
			false,
			1f, // arch-ok: 体型缩放单位值，非玩法数值
			AnimationClipMap.Parse(visual.AnimClips));
	}

	/// <summary>
	/// 注册「技能直接生成的抛射物」占位外观：一支细长箭头（+Z 为前，与子弹朝向一致）。
	/// <para>
	/// 注册键 = <see cref="VisualSlotIds.ProjectilePlaceholder"/>，与 <c>FireProjectileSkill</c>
	/// 写进 <c>ViewAppearance.VisualSlotIndex</c> 的值同源；尺寸/颜色是表现参数，走 <see cref="GameViewOptions"/>。
	/// </para>
	/// </summary>
	private void RegisterProjectilePlaceholderStyle()
	{
		_viewDirector?.Register(VisualSlotIds.ProjectilePlaceholder, new ActorViewStyle(
			VisualSlotIds.ProjectilePlaceholder,
			modelPath: null,
			modelScale: 1f,
			bodyShape: ActorBodyShape.Arrow,
			bodyRadiusOverride: _viewOptions.ProjectileArrowRadius,
			bodyHeightOverride: _viewOptions.ProjectileArrowHeight,
			color: _viewOptions.ProjectileArrowColor,
			hasColor: true,
			bodyScale: 1f,
			clips: AnimationClipMap.Empty));
	}

	/// <summary>
	/// 给「怪物 / 精英」注册外观：走自身变体装配的 VisualPack（经 combat 外观包表）。
	/// <para>包无 ModelPath 时 <see cref="BuildArtPackViewStyle"/> 自然回落箭头白模，因此不再无条件箭头。</para>
	/// </summary>
	private void RegisterEnemyPlaceholderStyles()
	{
		if (_viewDirector is null)
		{
			return;
		}
		for (int slot = 0; slot < _content.Definitions.Count; slot++)
		{
			ActorDefinition? definition = _content.Definitions.Get(slot);
			if (definition is null)
			{
				continue;
			}
			if (definition.Kind == ActorKind.Monster || definition.Kind == ActorKind.Elite)
			{
				CharacterAssemblyOf<SkillLoadout>? assembly = _content.Assemblies.Find(definition.Id);
				string packId = assembly?.Variant.VisualPackId ?? string.Empty;
				_viewDirector.Register(slot, BuildArtPackViewStyle(slot, packId));
			}
		}
	}

	/// <summary>按外观包造样式：包里有 ModelPath 就用模型，否则用 <paramref name="fallbackShape"/> 白模。</summary>
	/// <param name="visualSlot">外观槽位号。</param>
	/// <param name="artPackId">外观包 id（空 / 不存在 = 用回退白模）。</param>
	/// <param name="fallbackShape">
	/// 没有模型时的白模形状，默认箭头。特效传 <see cref="ActorBodyShape.None"/>：纯表现产物没有模型就不画占位。
	/// </param>
	private ActorViewStyle BuildArtPackViewStyle(
		int visualSlot, string artPackId, ActorBodyShape fallbackShape = ActorBodyShape.Arrow)
	{
		if (string.IsNullOrEmpty(artPackId)
			|| !_content.CombatVisualPacks.TryGet(artPackId, out VisualPackSpec spec))
		{
			return ArrowFallbackStyle(visualSlot, fallbackShape);
		}
		// TintHex 列已删（T210）：不再染色，统一 default + hasColor:false。
		return new ActorViewStyle(
			visualSlot, spec.ModelPath, spec.Scale, fallbackShape,
			0f, 0f, default, false, 1f, AnimationClipMap.Parse(spec.AnimClips));
	}

	private static ActorViewStyle ArrowFallbackStyle(
		int visualSlot, ActorBodyShape bodyShape = ActorBodyShape.Arrow) =>
		new(visualSlot, null, 1f, bodyShape, 0f, 0f, default, false, 1f, AnimationClipMap.Empty);

	/// <summary>
	/// 给每个投射物注册外观：键 = VisualSlotIds.ProjectileBase + 投射物契约槽位，
	/// 与 FireProjectileSkill / ContentSpawner 写入 ViewAppearance.VisualSlotIndex 的算法同源。
	/// 外观包没有模型时仍注册箭头回退，避免子弹落到默认胶囊。
	/// </summary>
	private void RegisterProjectileStyles()
	{
		if (_viewDirector is null) return;
		ContentIndex index = _combatContent.Index;
		for (int slot = 0; slot < index.ProjectileCount; slot++)
		{
			ProjectileContract? projectile = index.GetProjectile(slot);
			if (projectile is null) continue;
			int visualSlot = VisualSlotIds.ProjectileBase + slot;
			_viewDirector.Register(visualSlot, BuildArtPackViewStyle(visualSlot, projectile.ArtPack));
		}
	}

	/// <summary>
	/// 给每个特效注册外观：键 = VisualSlotIds.EffectBase + 特效契约槽位，
	/// 与 ContentSpawner.TrySpawnEffect 写入 ViewAppearance.VisualSlotIndex 的算法同源。
	/// <para>
	/// 特效是纯表现产物：外观包没有模型时**不画白模占位**（<see cref="ActorBodyShape.None"/>），
	/// 于是 vp_none 真正隐形，而不是回落到三角棱柱。
	/// </para>
	/// </summary>
	private void RegisterEffectStyles()
	{
		if (_viewDirector is null) return;
		ContentIndex index = _combatContent.Index;
		for (int slot = 0; slot < index.EffectCount; slot++)
		{
			EffectContract? effect = index.GetEffect(slot);
			if (effect is null) continue;
			int visualSlot = VisualSlotIds.EffectBase + slot;
			_viewDirector.Register(
				visualSlot, BuildArtPackViewStyle(visualSlot, effect.ArtPack, ActorBodyShape.None));
		}
	}

	/// <summary>给每把武器注册外观：键 = 武器契约槽位号（与 <c>WeaponState.ContractSlot</c> 同源）。</summary>
	private void RegisterWeaponStyles()
	{
		if (_viewDirector is null)
		{
			return;
		}
		ContentIndex index = _combatContent.Index;
		for (int slot = 0; slot < index.WeaponCount; slot++)
		{
			WeaponContract? weapon = index.GetWeapon(slot);
			if (weapon is null)
			{
				continue;
			}
			_viewDirector.RegisterWeaponStyle(slot, BuildArtPackViewStyle(slot, weapon.ArtPack));
		}
	}

	/// <summary>
	/// 求「期望清单 − 实际注册清单」的差集（captain 裁定 1 的落地）。
	/// <para>
	/// 期望 = <see cref="CombatPipelinePlan.AlwaysOnSystems"/>（无条件注册）
	///      + 本变体启用了 Fire 模块时的 <see cref="CombatPipelinePlan.FireModuleSystems"/>。
	/// 只有 Fire 模块被数据启用时才要求那五个 —— 否则"不射击的变体"会被误判成缺件。
	/// </para>
	/// <para>
	/// <b>额外的一条</b>：没接 combat 内容源时，<c>ProjectileMotionSystem</c> 与 <c>WeaponTriggerSystem</c>
	/// 必然缺席（两者都依赖内容契约）。把它们的名字并进差集，是为了让"没接内容源"这件事在计数器里
	/// **可断言**，而不是只靠一行 <c>GD.PushWarning</c>（无头 CI 里没人看）。
	/// </para>
	/// </summary>
	private IReadOnlyList<string> ComputeMissingSystems(SystemPipeline pipeline, CharacterModuleSet modules)
	{
		var missing = new List<string>();
		Check(CombatPipelinePlan.AlwaysOnSystems);

		if (modules.Contains(CharacterModules.Fire))
		{
			Check(CombatPipelinePlan.FireModuleSystems);
			if (_combatContent is null)
			{
				// 内容源缺席 ⇒ 推进与门控这两个依赖内容契约的系统按设计不注册。它们必须在缺件清单里出现（可断言）。
				if (!missing.Contains(nameof(ProjectileMotionSystem)))
				{
					missing.Add(nameof(ProjectileMotionSystem));
				}
				if (!missing.Contains(nameof(WeaponTriggerSystem)))
				{
					missing.Add(nameof(WeaponTriggerSystem));
				}
			}
		}

		return missing;

		void Check(Type[] expected)
		{
			for (int i = 0; i < expected.Length; i++)
			{
				if (!IsRegistered(pipeline, expected[i]) && !missing.Contains(expected[i].Name))
				{
					missing.Add(expected[i].Name);
				}
			}
		}
	}

	/// <summary>管线里是否真的装着某个系统类型（按类型精确匹配，不做子类匹配）。</summary>
	private static bool IsRegistered(SystemPipeline pipeline, Type type)
	{
		for (int i = 0; i < pipeline.ExecutionCount; i++)
		{
			if (pipeline.SystemAt(i).GetType() == type)
			{
				return true;
			}
		}
		return false;
	}

	private static PackedScene BuildViewShellPrefab()
	{
		// 视图池的空壳预制体：池里的节点由外观导演往里塞网格，所以这里只要一个空 MeshInstance3D。
		// ★ Pack 是「把节点树序列化进 PackedScene」，不是「收养这个节点」：Pack 之后原始 shell
		//   仍然是一个独立存在、没有父节点的对象。不 Free 它 = 每次建会话漏一个 MeshInstance3D
		//   （退出时表现为 "RID allocations ... leaked at exit" + "Orphan StringName: ViewShell"）。
		//   真正的池节点由 ViewRegistry 反复 Instantiate 得到，与这个模板无关。
		MeshInstance3D shell = new MeshInstance3D { Name = "ViewShell" };
		PackedScene scene = new PackedScene();
		Error packed = scene.Pack(shell);
		shell.Free();
		if (packed != Error.Ok)
		{
			throw new InvalidOperationException("视图池预制体打包失败。");
		}
		return scene;
	}

	private static Godot.Vector3 ToGodot(System.Numerics.Vector3 v) => new Godot.Vector3(v.X, v.Y, v.Z);

	private static System.Numerics.Vector3 ToNumerics(Godot.Vector3 v) => new(v.X, v.Y, v.Z);

	// ─────────────────────────────────────────────────────────────
	// 宿主侧数据源实现（Game.Actor 不认识 Game.Data，所以适配放在这里）
	// ─────────────────────────────────────────────────────────────

	private static CharacterAssemblyOf<SkillLoadout>? FindByDefinitionSlot(CharacterContentSet content, int definitionSlot)
	{
		IReadOnlyList<CharacterAssemblyOf<SkillLoadout>> all = content.Assemblies.Assemblies;
		for (int i = 0; i < all.Count; i++)
		{
			if (all[i].DefinitionSlot == definitionSlot)
			{
				return all[i];
			}
		}
		return null;
	}

	/// <summary>
	/// 武器来源：按定义槽位取 combat 武器 id，换算成契约槽位号即「有武器」。
	/// <para>
	/// <b>最小查询</b>：装配系统只问「有没有武器、槽位是多少」；伤害/射速/弹速的唯一真源仍是
	/// <see cref="WeaponContract"/>（combat.xlsx/Weapons），不在装配期复制。
	/// 怪物没有 <c>VariantAssembly</c> 行，统一走数据层的 <see cref="CharacterContentSet.WeaponOfActor"/>
	/// （人物查装配清单、怪物查显式登记表），宿主不必为两类角色写两套分支。
	/// </para>
	/// </summary>
	private sealed class ContentWeaponStatsSource : IWeaponStatsSource
	{
		/// <summary>
		/// 运行期武器接管回调：返回 <c>true</c> 表示「这个定义槽位由运行期状态决定」，
		/// <paramref name="weaponDefId"/> 为 <c>null</c> 表示空手（必须能覆盖掉出生武器）。
		/// </summary>
		public delegate bool RuntimeWeaponResolver(int definitionSlot, out string? weaponDefId);

		private readonly CharacterContentSet _content;
		private readonly ContentIndex _combatIndex;
		private readonly RuntimeWeaponResolver? _runtimeWeaponOverride;

		public ContentWeaponStatsSource(
			CharacterContentSet content,
			ContentIndex combatIndex,
			RuntimeWeaponResolver? runtimeWeaponOverride = null)
		{
			_content = content;
			_combatIndex = combatIndex;
			_runtimeWeaponOverride = runtimeWeaponOverride;
		}

		/// <inheritdoc />
		public bool TryGetWeaponContractSlot(int definitionSlot, out int contractSlot)
		{
			contractSlot = Game.Combat.WeaponState.NoContractSlot;
			string? weaponDefId = ResolveWeaponId(definitionSlot);
			if (string.IsNullOrEmpty(weaponDefId))
			{
				return false;
			}

			int slot = _combatIndex.WeaponSlotOf(weaponDefId);
			if (slot == ContentIndex.NoneSlot)
			{
				return false;
			}

			contractSlot = slot;
			return true;
		}

		/// <summary>
		/// 按定义槽位取 combat 武器 id：运行期状态接管时优先问回调（空手可覆盖出生武器）；
		/// 否则**玩家只认出生装备**（空手返回 null），其余角色走天生武器
		/// （<see cref="CharacterContentSet.WeaponOfActor"/>）。这条分叉就是 T160 的装备门控。
		/// </summary>
		private string? ResolveWeaponId(int definitionSlot)
		{
			if (_runtimeWeaponOverride is not null
				&& _runtimeWeaponOverride(definitionSlot, out string? runtimeWeapon))
			{
				return runtimeWeapon;
			}

			ActorDefinition? definition = _content.Definitions.Get(definitionSlot);
			if (definition is null)
			{
				return null;
			}
			return definition.Kind == ActorKind.Player
				? _content.StartingWeaponOf(definitionSlot)
				: _content.WeaponOfActor(definition.Id);
		}

		}

	/// <summary>外观与装配标签来源：把变体的外观包映射成 <c>ViewAppearance</c> + <c>ActorTag</c>。</summary>
	private sealed class ContentActorDecorSource : IActorDecorSource
	{
		private readonly CharacterContentSet _content;
		private readonly ContentIndex _combatIndex;

		public ContentActorDecorSource(CharacterContentSet content, ContentIndex combatIndex)
		{
			_content = content;
			_combatIndex = combatIndex;
		}

		public bool TryResolve(int definitionSlot, out ViewAppearance appearance, out ActorTag tag)
		{
			appearance = default;
			tag = default;
			CharacterAssemblyOf<SkillLoadout>? assembly = FindByDefinitionSlot(_content, definitionSlot);
			if (assembly is null)
			{
				return false;
			}

			CharacterVisualPack visual = assembly.Visual;
			appearance = new ViewAppearance
			{
				VisualKey = visual.VisualKey,
				VisualSlotIndex = visual.VisualSlot,
				PaletteSlot = visual.Palette,
				// T198：命中/死亡特效从外观包 id 解析到运行期槽位；解析不到写 -1。
				ArtPackSlot = _combatIndex.ArtPackSlotOf(visual.Id),
				Scale = visual.ModelScale,
			};
			tag = new ActorTag
			{
				AssemblySlot = assembly.AssemblySlot,
				VariantIndex = assembly.VariantIndex,
			};
			return true;
		}
	}

	private const float DegreesPerRadian = 180f / MathF.PI; // arch-ok: 弧度→角度的单位换算式，不是玩法数值
}

/// <summary>聚合读数的容器：按实体取其在装配期缓存下来的属性表（运行期零查表、零分配）。</summary>
internal sealed class StatSnapshotTable
{
	private readonly IStatPackageRepository _packages;
	private readonly World _world;
	private readonly Dictionary<Entity, IReadOnlyStatView> _views = new Dictionary<Entity, IReadOnlyStatView>();

	/// <summary>
	/// 按 <c>Entity.Index</c>（= 技能契约里的 <c>CasterActorId</c>）索引的旁路表。
	/// <para>
	/// <b>为什么需要它</b>：<c>SkillContext.CasterActorId</c> 只有实体号、没有 generation，
	/// 而 <see cref="_views"/> 以完整句柄为键。用 <c>new Entity(id, 0)</c> 去查永远查不到 →
	/// <c>StatsOf</c> 返回 null → 冲刺读不到移速（T210 起时长/倍率已冻结为常量，不再依赖数值包）。
	/// 技能侧的正确口径就是「按实体号取当前那条属性表」。
	/// </para>
	/// </summary>
	private readonly Dictionary<int, IReadOnlyStatView> _viewsByActorId = new Dictionary<int, IReadOnlyStatView>();

	private readonly Dictionary<int, Entity> _ownerOfDefinitionSlot = new Dictionary<int, Entity>();

	/// <summary>
	/// 每个实体绑定时的**原始数值包 id 组**。重算词条时必须从它重新 <c>Compose</c>，
	/// 否则会丢掉 Base（绝对值层）—— 词条只是叠加在 Base 之上的增量。
	/// </summary>
	private readonly Dictionary<Entity, StatPackageIds> _ids = new Dictionary<Entity, StatPackageIds>();

	/// <summary>每个实体当前累积的词条（局外人物 / 升级 / 遗物 / 装备共用这一个容器，见 CONTENT_LAYERS §4）。</summary>
	private readonly Dictionary<Entity, List<AffixEntry>> _affixes = new Dictionary<Entity, List<AffixEntry>>();

	public StatSnapshotTable(IStatPackageRepository packages, World world)
	{
		_packages = packages;
		_world = world ?? throw new ArgumentNullException(nameof(world));
	}

	/// <summary>登记一个实体的属性表（装配后由宿主调用；重复登记以最后一次为准，词条清空）。</summary>
	public void Bind(Entity owner, in StatPackageIds ids, int definitionSlot)
	{
		Bind(owner, ids, ReadOnlySpan<AffixEntry>.Empty, definitionSlot);
	}

	/// <summary>登记属性表并附带出生时已有的词条（如局外人物 <c>Affixes</c>）。</summary>
	public void Bind(Entity owner, in StatPackageIds ids, ReadOnlySpan<AffixEntry> startingAffixes, int definitionSlot)
	{
		_ids[owner] = ids;
		var list = new List<AffixEntry>(startingAffixes.Length);
		for (int i = 0; i < startingAffixes.Length; i++)
		{
			list.Add(startingAffixes[i]);
		}
		_affixes[owner] = list;
		Rebuild(owner);
		_ownerOfDefinitionSlot[definitionSlot] = owner;
	}

	/// <summary>
	/// 给已登记的实体追加词条并重算属性表（局内升级 / 遗物 / 装备的授予入口）。
	/// 返回 <c>false</c> = 该实体尚未 <see cref="Bind"/>（没有 Base 可叠加）。
	/// </summary>
	public bool GrantAffixes(Entity owner, ReadOnlySpan<AffixEntry> affixes)
	{
		if (!_ids.TryGetValue(owner, out StatPackageIds _))
		{
			return false;
		}
		List<AffixEntry> list = _affixes[owner];
		for (int i = 0; i < affixes.Length; i++)
		{
			list.Add(affixes[i]);
		}
		Rebuild(owner);
		return true;
	}

	/// <summary>
	/// 用给定词条**整体替换**某实体当前累积的词条并重算（装备/遗物/升级的运行期重算入口）。
	/// 返回 <c>false</c> = 该实体尚未 <see cref="Bind"/>。
	/// </summary>
	public bool ReplaceAffixes(Entity owner, ReadOnlySpan<AffixEntry> affixes)
	{
		if (!_ids.ContainsKey(owner))
		{
			return false;
		}
		var list = new List<AffixEntry>(affixes.Length);
		for (int i = 0; i < affixes.Length; i++)
		{
			list.Add(affixes[i]);
		}
		_affixes[owner] = list;
		Rebuild(owner);
		return true;
	}

	/// <summary>取某实体当前累积的词条（诊断/测试用）；未登记返回 <c>false</c>。</summary>
	public bool TryGetAffixEntries(Entity owner, out IReadOnlyList<AffixEntry> entries)
	{
		if (_affixes.TryGetValue(owner, out List<AffixEntry>? list))
		{
			entries = list;
			return true;
		}
		entries = Array.Empty<AffixEntry>();
		return false;
	}

	/// <summary>用原始包 id + 累积词条重算视图，并同步两本索引。</summary>
	private void Rebuild(Entity owner)
	{
		IReadOnlyStatView baseView = _packages.Compose(_ids[owner]);
		IReadOnlyStatView view = AffixFold.Apply(baseView, _affixes[owner].ToArray());
		_views[owner] = view;
		_viewsByActorId[owner.Index] = view;
		SyncHealth(owner, view);
	}

	/// <summary>词条/装备改变 HpMax 后，回写真实生命上限；当前值按上限增量同步。</summary>
	private void SyncHealth(Entity owner, IReadOnlyStatView view)
	{
		if (!_world.TryGet(owner, out Health health))
		{
			return;
		}
		float hpMul = _world.TryGet(owner, out Game.Actor.StatScale scale) && scale.HpMul > 0f
			? scale.HpMul
			: 1f;
		Health next = health;
		if (HealthMaxSync.Apply(ref next, view.Get(StatId.HpMax) * hpMul))
		{
			_world.Set(owner, next);
		}
	}

	/// <summary>按实体取属性表；未登记返回 <c>null</c>。</summary>
	public IReadOnlyStatView? ViewOf(Entity entity) =>
		_views.TryGetValue(entity, out IReadOnlyStatView? view) ? view : null;

	/// <summary>按实体号（技能契约的 <c>CasterActorId</c>）取属性表；未登记返回 <c>null</c>。</summary>
	public IReadOnlyStatView? ViewOfActorId(int actorId) =>
		_viewsByActorId.TryGetValue(actorId, out IReadOnlyStatView? view) ? view : null;

	/// <summary>按定义槽位号取"那个实体的属性表"；未出生返回 <c>null</c>。</summary>
	public IReadOnlyStatView? ViewOfDefinition(int definitionSlot) =>
		_ownerOfDefinitionSlot.TryGetValue(definitionSlot, out Entity owner) ? ViewOf(owner) : null;

	/// <summary>按定义槽位号取实体；未出生返回 false。</summary>
	public bool TryGetOwnerOfDefinition(int definitionSlot, out Entity owner) =>
		_ownerOfDefinitionSlot.TryGetValue(definitionSlot, out owner);
}

	/// <summary>会话级技能上下文：命令缓冲 + 随机源 + 属性读取（引擎边界只体现在 Random 的种子来源）。</summary>
	internal sealed class SessionSkillContext : ISkillContext
	{
		private readonly IRandomProvider _random;

		public SessionSkillContext(Node owner, World world, HostEventSink events, Func<int, IReadOnlyStatView?> statsOf,
			ContentIndex index, Func<ContentSpawner?> spawner)
		{
			_ = owner;
			Ecs = world ?? throw new ArgumentNullException(nameof(world));
			Events = events ?? throw new ArgumentNullException(nameof(events));
			Commands = new SessionCommandSink(world, events, index, spawner);
			StatsOfFunc = statsOf ?? (_ => null);
			// 技能随机必须走注入，保证同 seed 同结果（可复现是肉鸽的硬需求）。
			_random = new DeterministicRandom((int)(Time.GetTicksUsec() & 0x7FFFFFFF));
		}

		public ICommandSink Commands { get; }

		public World Ecs { get; }

		public IRandomProvider Random => _random;

		public float DeltaTime { get; set; }

		public HostEventSink Events { get; }

		private Func<int, IReadOnlyStatView?> StatsOfFunc { get; }

		public IReadOnlyStatView? StatsOf(int actorId) => StatsOfFunc(actorId);
	}

/// <summary>会话级命令门面：技能想做的结构变更在此入队，真正的变更由管线在帧末统一执行（J5）。</summary>
internal sealed class SessionCommandSink : ICommandSink
{
	private readonly World _world;
	private readonly HostEventSink _events;
	private readonly ContentIndex _index;
	private readonly Func<ContentSpawner?> _spawner;

	public SessionCommandSink(World world, HostEventSink events, ContentIndex index, Func<ContentSpawner?> spawner)
	{
		_world = world;
		_events = events;
		_index = index;
		_spawner = spawner;
	}

	public void SpawnActor(string definitionId, in SpawnPoint at, TeamId team)
	{
		// v1：召唤类技能尚未实现。真实现应走 ActorSpawnQueue（见 CharacterSession.RequestSpawn），
		// 绝不在这里直接 World.Create —— 造人只有一个入口（J5）。
		GD.Print("[Combat] 召唤请求 def=", definitionId, " 阵营=", team,
			" 位置=", at.Position.X.ToString("F1"), ",", at.Position.Z.ToString("F1"));
	}

	public void SpawnEffect(string effectId, in SpawnPoint at)
	{
		// 命中特效走内容铸造器：按 Effects.Id 找到契约，再用契约槽位 + 寿命生成实体。
		// 找不到契约 / 铸造器还没建好时**静默不生成**（特效是表现，不该让一帧炸掉）。
		ContentSpawner? spawner = _spawner();
		if (spawner is null || string.IsNullOrEmpty(effectId))
		{
			return;
		}

		int slot = _index.EffectSlotOf(ContentRef.To(effectId));
		EffectContract? contract = _index.GetEffect(slot);
		if (contract is null)
		{
			return;
		}

		spawner.TrySpawnEffect(slot, at.Position, contract.LifetimeSeconds, out _);
	}

	public void Destroy(int actorId, int generation)
	{
		_world.Commands.Destroy(new Entity(actorId, generation));
	}

	/// <summary>
	/// 给已存在实体挂组件（冲刺挂 <see cref="Game.Actor.DashState"/> 走这里）。
	/// <para>
	/// 走命令缓冲而不是 <c>_world.Set</c>：施放发生在查询遍历里，直接改结构会撞上
	/// <c>AssertStructuralAllowed</c> 守卫（J5）。命令在帧末 <c>Flush</c> 时落地，
	/// 因此"排了命令"与"组件真的在身上"之间隔着本帧剩余的时间 —— 这是契约要求的顺序。
	/// </para>
	/// </summary>
	public void Add<T>(Entity entity, in T value) where T : unmanaged
	{
		_world.Commands.Add(entity, value);
	}
}

/// <summary>警告版事件出口：宿主还没有表现层订阅方时，把玩法事件打成日志便于验证。</summary>
/// <remarks>
/// 真正接表现（飘字/音效/白闪）时应换成一个把事件翻译成视图调用的实现；
/// 本类保持"只收不发"的纪律，绝不反过来改世界。
/// </remarks>
internal sealed class WarningEventSink : HostEventSink
{
	/// <summary>累计收到的伤害事件数（验收/日志用）。</summary>
	public int DamageCount { get; private set; }

	/// <summary>累计收到的命中事件数。</summary>
	public int HitCount { get; private set; }

	/// <summary>累计收到的攻击已施放事件数。</summary>
	public int AttackedCount { get; private set; }

	/// <inheritdoc />
	public void RaiseDamageApplied(ActorHandle source, ActorHandle target, float amount, bool isCrit, DamageType type,
		int effectSlot, bool isLucky)
	{
		DamageCount++;
		GD.Print("[Combat] 伤害 ", amount.ToString("F1"), isCrit ? " 暴击" : string.Empty,
			isLucky ? " 幸运" : string.Empty,
			" 类型=", type, " 来源=", source.Index, ":", source.Generation,
			" 目标=", target.Index, ":", target.Generation,
			" 特效槽位=", effectSlot);
	}

	/// <inheritdoc />
	public void RaiseHit(ActorHandle source, ActorHandle target, float x, float y, float z, DamageType type)
	{
		HitCount++;
		_ = source;
		_ = target;
		_ = x;
		_ = y;
		_ = z;
		_ = type;
	}

	/// <inheritdoc />
	public void RaiseActorKilled(ActorHandle victim, ActorHandle killer, DamageType type)
	{
		_ = killer;
		_ = type;
		GD.Print("[Combat] 击倒 ", victim.Index, ":", victim.Generation);
	}

	/// <inheritdoc />
	public void RaiseActorAttacked(ActorHandle source, SkillSlot slot)
	{
		AttackedCount++;
		_ = source;
		_ = slot;
	}

	/// <inheritdoc />
	public void RaiseLifetimeExpired(ActorHandle entity) => _ = entity;

	/// <inheritdoc />
	public void RaiseEntityDestroyed(ActorHandle entity) => _ = entity;
}

/// <summary>相机 / 视口的供应者：把"往场景树里找"这件事收敛到一个地方，也让 headless 有兜底。</summary>
internal sealed class GodotCameraProvider
{
	private readonly Node _owner;
	private Camera3D? _camera;

	public GodotCameraProvider(Node owner, Camera3D? camera)
	{
		_owner = owner;
		_camera = camera;
	}

	/// <summary>接管一个新建的相机（<c>.tscn</c> 里没有相机时）。</summary>
	public void Adopt(Camera3D camera) => _camera = camera;

	public Camera3D? GetCamera()
	{
		if (_camera is not null && GodotObject.IsInstanceValid(_camera))
		{
			return _camera;
		}
		return _owner.GetViewport()?.GetCamera3D();
	}

	public Viewport? GetViewport() => _owner.GetViewport();
}

/// <summary>HUD 技能格上的字形与键位文案（纯展示常量，不参与玩法）。</summary>
internal static class HudGlyphs
{
	public static string ForSlot(SkillSlot slot) => slot switch
	{
		SkillSlot.Dash => ">>",
		SkillSlot.PrimaryAttack => "ATK",
		SkillSlot.WeaponSwap => "SWAP",
		SkillSlot.Signature => "SIG",
		SkillSlot.Interact => "INT",
		_ => string.Empty,
	};

	public static string KeyLabelForSlot(SkillSlot slot) => slot switch
	{
		SkillSlot.Dash => "LSHIFT",
		SkillSlot.PrimaryAttack => "LMB",
		SkillSlot.WeaponSwap => "Q",
		SkillSlot.Signature => "R",
		SkillSlot.Interact => "F",
		_ => string.Empty,
	};
}

/// <summary>本会话往管线上加系统时用的固定次序号（越小越先初始化；跨组执行顺序由各系统的声明决定）。</summary>
internal static class CharacterSessionRail
{
	/// <summary>意图采集（PreUpdate）。</summary>
	public const int Intent = 20; // arch-ok: 管线次序号（结构性常量，不是玩法数值）

	/// <summary>角色装配（PreUpdate，意图之后）。</summary>
	public const int Assembly = 21; // arch-ok: 管线次序号（结构性常量）

	/// <summary>技能施放（Update）。</summary>
	public const int Skill = 22; // arch-ok: 管线次序号（结构性常量）

	/// <summary>
	/// 固定步长脊线（不挂模块的系统统一从这里排）：受击/命中/结算/弹道/寿命都在 FixedUpdate 组。
	/// <para>
	/// 这些系统**不该**挂进 <c>fire_primary</c> 模块的次序里，因为它们之间的先后由
	/// <c>[UpdateBefore]</c> / <c>[UpdateAfter]</c> 的拓扑排序决定（那是契约的一部分，见 §26.4），
	/// 而不是由"谁先 Add"决定。
	/// </para>
	/// </summary>
	public const int Fixed = 30; // arch-ok: 管线次序号（结构性常量，不是玩法数值）
}

/// <summary>本变体需要的模块 id（与数据层 <c>CharacterContentSet</c> 里声明的字符串一致）。</summary>
internal static class CharacterModules
{
	/// <summary>标准移动（输入意图 → 速度 → 位移）。</summary>
	public const string Move = "move_standard";

	/// <summary>鼠标瞄准（世界点 → 朝向）。</summary>
	public const string Aim = "aim_cursor";

	/// <summary>左键射击（投射物 + 命中 + 命中事件）。</summary>
	public const string Fire = "fire_primary";

	/// <summary>
	/// 冲刺（Shift）：把 <c>DashState</c> 翻译成速度。
	/// <para>本 id 只作为管线注册键，<u>不</u>出现在 Excel 的 Assemblies 里 —— 它由会话无条件挂上，
	/// 因为系统本身在没人 <c>DashState</c> 时零成本。是否真的能冲由技能包数据决定
	/// （<c>SkillLoads.Kind = "dash"</c>）。</para>
	/// </summary>
	public const string Dash = "dash_impulse";

	/// <summary>鼠标 + 键位的输入采集（`"input_cursor`"）：装配清单里有它，角色的意图才吃键鼠。</summary>
	public const string IntentCursor = "input_cursor";

	/// <summary>纯键位输入（`"input_keyboard`"）：没有鼠标的输入方案。</summary>
	public const string IntentKeyboard = "input_keyboard";

	/// <summary>手柄输入（`"input_gamepad`"）：消费层已就位，映射表未落地。</summary>
	public const string IntentGamepad = "input_gamepad";

	/// <summary>俯视跟随镜头（宿主层按帧驱动，不进 ECS 管线；以空模块登记占位）。</summary>
	public const string Camera = "camera_ortho_topdown";

	/// <summary>角色 HUD（宿主层按帧驱动，不进 ECS 管线；以空模块登记占位）。</summary>
	public const string Hud = "hud_character";
}

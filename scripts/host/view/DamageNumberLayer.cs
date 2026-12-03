using System.Collections.Generic;
using System.Globalization;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Core.Feedback;
using Game.Core.Handles;
using Godot;

namespace Game.Host.Presentation;

/// <summary>
/// 伤害飘字视图：订阅 <see cref="DamageApplied"/>，在受击目标头顶生成一条带黑描边的 3D 数字，
/// 用「快速回弹 + 上飘 + 漂移 + 收缩淡出」播完生命周期。
/// <para>
/// <b>为什么是对象池而不是每次 new 节点</b>：一条飘字 = 3 个节点 + 一张程序化贴图，连续命中时
/// 每 0.15s 就造一条。预分配固定数量、用 <c>_free</c> / <c>_active</c> 两个容器轮转，
/// 一整局游戏节点数恒定，帧末不产生 <c>QueueFree</c> 抖动；池满时回收最旧的一条而不是继续造。
/// </para>
/// <para>
/// <b>为什么节点朝向由父 <see cref="Node3D"/> 负责、缩放由子 <see cref="Label3D"/> 负责</b>：
/// Godot 的 <c>Label3D.Billboard</c> 会在渲染时替换节点的基向量，节点自身的 <c>Scale</c> 会被
/// <b>静默吃掉</b> —— 动画看起来「没生效」，编译/日志都不会报错。这里因此让父节点每帧对齐相机，
/// 子节点的 <c>Scale</c> 只做动画，二者互不干扰。
/// </para>
/// <para>
/// <b>参数化</b>：字号、时长、上飘/漂移距离、随机角度/偏移、配色、池大小全部来自
/// <see cref="GameViewOptions"/>；本类只保留「曲线形状」常量（<c>arch-ok</c> 注明），不写任何玩法数值。
/// </para>
/// <para>
/// <b>为什么由宿主用 Tick 驱动而不是自己 <c>_Process</c></b>：headless 下渲染帧间隔不可信，
/// 探针必须按固定 1/60 推进时间轴；由宿主把与会话相同的步长传进来，飘字和伤害事件走同一条时间线。
/// </para>
/// </summary>
public sealed partial class DamageNumberLayer : Node3D
{
	// ── 动画曲线形状（不是玩法数值；改形状改这里，改强弱改 GameViewOptions） ──

	/// <summary>弹入阶段占总时长的比例：从 0.35 冲到 1.45（快速回弹）。</summary>
	private const float PopInEnd = 0.11f; // arch-ok: 表现动画曲线形状

	/// <summary>弹入起点尺寸（相对满尺寸）。</summary>
	private const float PopStartScale = 0.35f; // arch-ok: 表现动画曲线形状

	/// <summary>弹入过冲峰值（相对满尺寸）。</summary>
	private const float PopOvershoot = 1.45f; // arch-ok: 表现动画曲线形状

	/// <summary>过冲回落结束的比例：之后保持满尺寸。</summary>
	private const float SettleEnd = 0.25f; // arch-ok: 表现动画曲线形状

	/// <summary>淡出+收缩的起点比例（之前 alpha 恒 1，先保证可读）。</summary>
	private const float FadeStart = 0.7f; // arch-ok: 表现动画曲线形状

	/// <summary>淡出结束时的尺寸比例（相对满尺寸）。</summary>
	private const float FadeEndScale = 0.35f; // arch-ok: 表现动画曲线形状

	/// <summary>上飘缓动的三次幂（easeOutCubic）。</summary>
	private const float EaseOutCubicPower = 3f; // arch-ok: 表现动画曲线形状

	/// <summary>生命周期内轻微滚转摆动的幅度（度，±）。</summary>
	private const float RollWobbleDegrees = 2f; // arch-ok: 表现动画曲线形状

	/// <summary>「淡出已发生」的统计阈值：alpha 低于它就置 <see cref="AlphaFadeSeen"/>。</summary>
	private const float AlphaFadeThreshold = 0.5f; // arch-ok: 探针判定阈值（淡出已发生）

	/// <summary>「数字半宽 ≈ 字符数 × 字号 × 像素尺寸 × 该系数」的估算系数（用于把图标放到数字左侧）。</summary>
	private const float TextHalfWidthFactor = 0.55f; // arch-ok: 排版估算系数

	/// <summary>飘字与图标的绘制优先级（高于常规几何体，避免被角色/子弹覆盖）。</summary>
	private const int RenderPriority = 100; // arch-ok: 表现层绘制顺序

	/// <summary>黄金角（弧度）：按生成序号把连续飘字均匀铺到环上，避免同点完全重合。</summary>
	private const float StaggerAngleRadians = 2.39996323f; // arch-ok: 表现层错位形状（数学常量）

	/// <summary>暴击星芒贴图的边长（像素，程序化生成）。</summary>
	private const int StarTextureSize = 128; // arch-ok: 贴图尺寸

	
	/// <summary>程序化暴击爆裂星芒贴图的全局缓存（贴图内容固定，不随实例变化）。</summary>
	private static Texture2D? _critBurstTexture;

	/// <summary>飘线字体缓存（字体名/字重固定，所有飘字共用一份）。取不到系统字体时 Godot 自带回退。</summary>
	private static Font? _font;

	// ── 池 ──

	/// <summary>池中空闲的飘字（取出即从栈顶弹出）。</summary>
	private readonly Stack<Floater> _free = new();

	/// <summary>正在播放的飘字，按生成时间从旧到新排列（池满时回收 <c>[0]</c>）。</summary>
	private readonly List<Floater> _active = new();

	/// <summary>本层创建过的全部飘字节点（仅供 Dispose 释放，不参与轮转）。</summary>
	private readonly List<Floater> _all = new();

	private readonly HashSet<uint> _seenColors = new();

	private EventBus? _bus;
	private World? _world;
	private Camera3D? _camera;
	private GameViewOptions? _options;
	private DamageNumberTuning _tuning;
	private EventBus.SubscriptionToken _damageToken;
	private bool _subscribed;
	private int _nextId;

	/// <summary>累计生成的飘字数（含预览与复用）。</summary>
	public int SpawnedCount { get; private set; }

	/// <summary>由真实伤害事件生成的飘字数（不含预览）。</summary>
	public int SpawnedFromDamage { get; private set; }

	/// <summary>暴击飘字数。</summary>
	public int CritCount { get; private set; }

	/// <summary>幸运一击飘字数。</summary>
	public int LuckyCount { get; private set; }

	/// <summary>带暴击图标的飘字数。</summary>
	public int IconCount { get; private set; }

	/// <summary>带描边的飘字数。</summary>
	public int OutlinedCount { get; private set; }

	/// <summary>池容量（<see cref="Initialize"/> 时按 <see cref="GameViewOptions.DamageNumberPoolSize"/> 预创建）。</summary>
	public int PoolSize { get; private set; }

	/// <summary>实际创建的飘字节点数；初始化后恒等于 <see cref="PoolSize"/>。</summary>
	public int AllocatedCount { get; private set; }

	/// <summary>从空闲池取出的次数（证明复用真的发生了）。</summary>
	public int ReusedCount { get; private set; }

	/// <summary>同时活跃的飘字峰值。</summary>
	public int PeakLiveCount { get; private set; }

	/// <summary>池满时回收最旧一条的次数。</summary>
	public int RecycledOldestCount { get; private set; }

	/// <summary>观测到的最大实际缩放（含弹入过冲）。</summary>
	public float MaxScaleSeen { get; private set; }

	/// <summary>观测到的最大滚转角（度，绝对值）。</summary>
	public float MaxRollDegrees { get; private set; }

	/// <summary>观测到的最大水平随机偏移（米，生成时的初偏移）。</summary>
	public float MaxOffsetMeters { get; private set; }

	/// <summary>观测到的最大上飘距离（米）。</summary>
	public float MaxRiseMeters { get; private set; }

	/// <summary>每帧活动飘字的最大字高（<c>FontSize × PixelSize × Label.Scale.X</c>，米）。</summary>
	public float MaxLabelHeightMeters { get; private set; }

	/// <summary>是否观测到淡出（<c>Label.Modulate.A &lt; 0.5</c>）。</summary>
	public bool AlphaFadeSeen { get; private set; }

	/// <summary>相对出生点（含初偏移）的最大水平漂移（米）。</summary>
	public float MaxDriftMeters { get; private set; }

	/// <summary>生命周期内是否观测到「收缩」（尺寸跌回满尺寸的九成以下）。</summary>
	public bool ShrinkSeen { get; private set; }

	/// <summary>当前未回收（活跃）的飘字数；全部回收后归零。</summary>
	public int LiveCount => _active.Count;

	/// <summary>见过的不同颜色数量（uint 打包值去重）。</summary>
	public int DistinctColorCount => _seenColors.Count;

	/// <summary>
	/// 装配：绑定事件总线、世界、相机与表现参数，订阅伤害事件，并预创建整池飘字节点。
	/// <para>Godot 节点不能写带参构造（源码生成器要求可无参实例化），因此参数走这个方法。</para>
	/// </summary>
	public void Initialize(EventBus bus, World world, Camera3D? camera, GameViewOptions options)
	{
		Unsubscribe();
		ReleasePool();
		_bus = bus;
		_world = world;
		_camera = camera;
		_options = options;
		_tuning = BuildTuning(options);
		BuildPool(options);

		if (_bus is not null)
		{
			_damageToken = _bus.Subscribe<DamageApplied>(OnDamage);
			_subscribed = true;
		}
	}

	/// <summary>
	/// 卸下订阅并释放全部飘字节点。显式调用（而不是依赖节点释放顺序），重复调用幂等。
	/// <para>
	/// <c>new</c> 是必需的：<see cref="GodotObject"/> 自带 <c>Dispose()</c>（<see cref="System.IDisposable"/> 的
	/// 实现，负责释放引擎侧原生对象），这里是**同名的另一件事**（退订 + 释放子节点），不是对它的重写。
	/// 不写 <c>new</c> 会得到 CS0108 隐藏警告；而一旦有人把本类当 <c>IDisposable</c> 调，走的仍是基类那份
	/// （释放原生对象），所以本方法的调用方必须直接持有 <see cref="DamageNumberLayer"/> 类型。
	/// </para>
	/// </summary>
	public new void Dispose()
	{
		Unsubscribe();
		ReleasePool();
	}

	/// <inheritdoc />
	public override void _ExitTree() => Dispose();

	/// <summary>
	/// 解析一条伤害数值的飘字样式（探针验暴击/幸运样式用；真实生成也走同一条规则）。
	/// </summary>
	public DamageNumberStyle ResolveStyle(float amount, bool isCrit, DamageType type, bool isLucky = false)
		=> DamageNumberStyles.Resolve(amount, isCrit, isLucky, type, _tuning);

	/// <summary>
	/// 在指定世界锚点生成一条预览飘字（探针用）。与真实伤害走同一个 <see cref="Spawn"/>。
	/// </summary>
	/// <returns>飘字的递增 id；未装配时返回 -1。</returns>
	public int SpawnPreview(float amount, bool isCrit, DamageType type, Vector3 anchor, bool isLucky = false)
		=> Spawn(amount, isCrit, isLucky, type, anchor, fromDamage: false);

	/// <summary>
	/// 推进所有飘字的时间轴（由宿主每帧调用，步长与会话 Tick 保持一致）。
	/// </summary>
	public void Tick(float deltaSeconds)
	{
		if (_active.Count == 0 || !(deltaSeconds > 0f) || float.IsNaN(deltaSeconds))
		{
			return;
		}

		Basis cameraBasis = _camera is null ? Basis.Identity : _camera.GlobalTransform.Basis;

		for (int i = _active.Count - 1; i >= 0; i--)
		{
			Floater floater = _active[i];
			float lifetime = floater.Lifetime > 0f ? floater.Lifetime : 1f;
			floater.Elapsed += deltaSeconds;
			float t = Mathf.Clamp(floater.Elapsed / lifetime, 0f, 1f);

			// ① 位置上飘 + 水平漂移：上飘全程单调；漂移沿随机方向走成弧线而不是直上直下。
			float rise = floater.RiseMeters * EaseOutCubic(t);
			float drift = floater.DriftMeters * EaseOutQuad(t);
			floater.Root.Position = floater.StartPosition
				+ (Vector3.Up * rise)
				+ (floater.DriftDirection * drift);

			// ② 朝向相机 + 滚转摆动：父节点只负责基向量，子 Label3D 的 Scale 才是动画。
			float wobble = Mathf.DegToRad(RollWobbleDegrees) * Mathf.Sin(Mathf.Tau * t);
			floater.Root.Basis = cameraBasis * new Basis(Vector3.Back, floater.RollRadians + wobble);

			// ③ 尺寸：0~11% 快速回弹到 1.45，11%~25% 缓落回 1，之后保持。
			float scaleMul;
			if (t < PopInEnd)
			{
				float u = t / PopInEnd;
				scaleMul = Mathf.Lerp(PopStartScale, PopOvershoot, EaseOutQuad(u));
			}
			else if (t < SettleEnd)
			{
				float u = (t - PopInEnd) / (SettleEnd - PopInEnd);
				scaleMul = Mathf.Lerp(PopOvershoot, 1f, EaseOutCubic(u));
			}
			else
			{
				scaleMul = 1f;
			}

			// ④ 末段：尺寸收到 0.35、alpha 线性归零；70% 之前 alpha 恒 1（保持可读）。
			float alpha = 1f;
			if (t > FadeStart)
			{
				float u = Mathf.Clamp((t - FadeStart) / (1f - FadeStart), 0f, 1f);
				float fade = Mathf.Lerp(1f, FadeEndScale, u * u); // easeInQuad
				scaleMul *= fade;
				alpha = 1f - u;
				if (fade < 0.9f)
				{
					ShrinkSeen = true;
				}
			}

			float scale = floater.BaseScale * scaleMul;
			floater.Label.Scale = new Vector3(scale, scale, scale);
			Color labelColor = floater.BaseColor;
			labelColor.A *= alpha;
			floater.Label.Modulate = labelColor;

			Color iconColor = floater.SpriteColor;
			iconColor.A *= alpha;
			floater.Sprite.Modulate = iconColor;

			// ⑤ 读回统计：探针只看数值，不靠截图判断「够大 / 淡出了 / 漂了」。
			if (scale > MaxScaleSeen)
			{
				MaxScaleSeen = scale;
			}
			if (rise > MaxRiseMeters)
			{
				MaxRiseMeters = rise;
			}
			float labelHeight = _options is null
				? 0f
				: (_options.DamageNumberFontSize * _options.DamageNumberPixelSize * scale);
			if (labelHeight > MaxLabelHeightMeters)
			{
				MaxLabelHeightMeters = labelHeight;
			}
			if (alpha < AlphaFadeThreshold)
			{
				AlphaFadeSeen = true;
			}
			float dx = floater.Root.Position.X - floater.StartPosition.X;
			float dz = floater.Root.Position.Z - floater.StartPosition.Z;
			float horizontal = Mathf.Sqrt((dx * dx) + (dz * dz));
			if (horizontal > MaxDriftMeters)
			{
				MaxDriftMeters = horizontal;
			}

			if (t >= 1f)
			{
				ReturnToPool(floater);
				_active.RemoveAt(i);
			}
		}
	}

	/// <summary>伤害事件 → 取目标头顶锚点 → 生成飘字；句柄过期属于正常运行状态，静默丢弃。</summary>
	private void OnDamage(DamageApplied payload)
	{
		if (_world is null || _options is null)
		{
			return;
		}
		if (!Actors.TryResolve(_world, payload.Target, out Entity entity))
		{
			return;
		}
		if (!_world.TryGet(entity, out Transform3 transform))
		{
			return;
		}

		float height = _world.TryGet(entity, out Hurtbox hurtbox) ? hurtbox.Height : 0f;
		Vector3 anchor = new(
			transform.Position.X,
			transform.Position.Y + height + _options.DamageNumberHeadOffsetMeters,
			transform.Position.Z);

		Spawn(payload.Amount, payload.IsCrit, payload.IsLucky, payload.Type, anchor, fromDamage: true);
	}

	/// <summary>生成一条飘字的唯一实现（真实伤害与预览都走这里）：只对池中已有节点做赋值，绝不 new/QueueFree。</summary>
	private int Spawn(float amount, bool isCrit, bool isLucky, DamageType type, Vector3 anchor, bool fromDamage)
	{
		if (_options is null)
		{
			return -1;
		}

		DamageNumberStyle style = ResolveStyle(amount, isCrit, type, isLucky);
		Color color = ToColor(style.ColorRgba);

		// 取一条：优先空闲池；池空说明全在播，回收最旧的一条并重启它。
		Floater floater;
		if (_free.Count > 0)
		{
			floater = _free.Pop();
			ReusedCount++;
		}
		else
		{
			floater = _active[0];
			_active.RemoveAt(0);
			RecycledOldestCount++;
		}

		// 生成序号先定下来：确定性扇形错位与渲染优先级都按它算。
		floater.Id = _nextId++;

		// 轻微随机：水平初偏移让连续伤害不重叠，随机方向给漂移一条弧线，滚转让同一批数字不僵硬。
		float offsetX = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomOffsetMeters;
		float offsetZ = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomOffsetMeters;
		float rollDegrees = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomRollDegrees;
		float driftAngle = GD.Randf() * Mathf.Tau;

		// 确定性扇形错位：连续命中同一目标时仍然重叠，但每条数字错开，黑色描边不再叠成一块。
		float staggerRadius = _options.DamageNumberStaggerMeters * (0.55f + (0.45f * ((floater.Id % 3) * 0.5f)));
		float staggerAngle = floater.Id * StaggerAngleRadians;
		offsetX += Mathf.Cos(staggerAngle) * staggerRadius;
		offsetZ += Mathf.Sin(staggerAngle) * staggerRadius;

		// 每条飘字一个稳定的渲染优先级：同一帧/同一深度时前后关系确定，新数字完整压住旧数字（不再互相穿插）。
		// 24 保证加上图标 +1 后仍不超过 Godot 的 RENDER_PRIORITY_MAX(127)（100 + 23 = 123，图标 124）。
		floater.Label.RenderPriority = RenderPriority + (floater.Id % 24);
		floater.Sprite.RenderPriority = floater.Label.RenderPriority + 1;

		int displayValue = Mathf.Max(1, Mathf.RoundToInt(amount));
		string text = displayValue.ToString(CultureInfo.InvariantCulture);
		Vector3 start = anchor + new Vector3(offsetX, 0f, offsetZ);

		floater.Root.Position = start;
		floater.Root.Visible = true;
		floater.Label.Text = text;
		floater.Label.Modulate = color;
		// 首帧就落在弹入起点，避免「先满尺寸闪一帧再缩回去」。
		float startScale = style.Scale * PopStartScale;
		floater.Label.Scale = new Vector3(startScale, startScale, startScale);
		floater.BaseColor = color;
		floater.BaseScale = style.Scale;
		floater.RollRadians = Mathf.DegToRad(rollDegrees);
		floater.StartPosition = start;
		floater.DriftDirection = new Vector3(Mathf.Cos(driftAngle), 0f, Mathf.Sin(driftAngle));
		floater.DriftMeters = _options.DamageNumberDriftMeters;
		floater.Elapsed = 0f;
		floater.Lifetime = _options.DamageNumberLifetime;
		floater.RiseMeters = _options.DamageNumberRiseMeters;

		// 暴击图标：固定节点，只切可见性与几何（图标高度=当前字高×比例，放在数字左侧）。
		bool showIcon = style.ShowCritIcon;
		floater.Sprite.Visible = showIcon;
		floater.SpriteColor = _options.DamageNumberCritIconColor;
		floater.Sprite.Modulate = floater.SpriteColor;
		if (showIcon)
		{
			float fontHeight = _options.DamageNumberFontSize * _options.DamageNumberPixelSize;
			float iconHeight = fontHeight * _options.DamageNumberCritIconHeightRatio;
			float estimatedHalfWidth = (text.Length * fontHeight * TextHalfWidthFactor)
				+ (fontHeight * _options.DamageNumberCritIconGapRatio)
				+ (iconHeight * 0.5f);
			floater.Sprite.PixelSize = iconHeight / StarTextureSize;
			// 局部 +Z 朝向相机：图标向观察者前移一点，避免与数字面片共面被遮住。
			floater.Sprite.Position = new Vector3(-estimatedHalfWidth, 0f, 0.02f);
		}

		_active.Add(floater);
		if (_active.Count > PeakLiveCount)
		{
			PeakLiveCount = _active.Count;
		}

		SpawnedCount++;
		if (fromDamage)
		{
			SpawnedFromDamage++;
		}
		if (isCrit)
		{
			CritCount++;
		}
		if (isLucky)
		{
			LuckyCount++;
		}
		if (showIcon)
		{
			IconCount++;
		}
		if (_options.DamageNumberOutlineSize > 0 && _options.DamageNumberOutlineColor.A > 0f)
		{
			OutlinedCount++;
		}

		_seenColors.Add(style.ColorRgba);

		float rollAbs = Mathf.Abs(rollDegrees);
		if (rollAbs > MaxRollDegrees)
		{
			MaxRollDegrees = rollAbs;
		}

		float offset = Mathf.Sqrt((offsetX * offsetX) + (offsetZ * offsetZ));
		if (offset > MaxOffsetMeters)
		{
			MaxOffsetMeters = offset;
		}

		return floater.Id;
	}

	/// <summary>按池大小一次性建好所有飘字节点（之后 Spawn 只做赋值）。</summary>
	private void BuildPool(GameViewOptions options)
	{
		int size = Mathf.Max(1, options.DamageNumberPoolSize);
		PoolSize = size;
		AllocatedCount = 0;

		for (int i = 0; i < size; i++)
		{
			Node3D root = new() { Name = "DamageNumber" };
			AddChild(root);
			root.Visible = false;

			Label3D label = new()
			{
				Name = "Label",
				Font = CachedFont(),
				FontSize = options.DamageNumberFontSize,
				PixelSize = options.DamageNumberPixelSize,
				OutlineSize = options.DamageNumberOutlineSize,
				OutlineModulate = options.DamageNumberOutlineColor,
				NoDepthTest = true,
				RenderPriority = RenderPriority,
				// ★ 刻意不设 Billboard：它会在渲染期替换基向量，节点 Scale 被吃掉。
			};
			root.AddChild(label);

			Sprite3D sprite = new()
			{
				Name = "CritIcon",
				Texture = CritBurstTexture(),
				NoDepthTest = true,
				// 高于数字一级：两者 NoDepthTest，靠绘制优先级决定谁在上面，否则图标会被数字面片盖住。
				RenderPriority = RenderPriority + 1,
				Visible = false,
			};
			label.AddChild(sprite);

			Floater floater = new()
			{
				Root = root,
				Label = label,
				Sprite = sprite,
			};
			_all.Add(floater);
			_free.Push(floater);
			AllocatedCount++;
		}
	}

	/// <summary>把一条飘字藏起来放回空闲池（不释放节点）。</summary>
	private void ReturnToPool(Floater floater)
	{
		floater.Root.Visible = false;
		floater.Sprite.Visible = false;
		_free.Push(floater);
	}

	/// <summary>释放整池节点（Dispose / 重新 Initialize 时用）。</summary>
	private void ReleasePool()
	{
		for (int i = 0; i < _all.Count; i++)
		{
			_all[i].Root.QueueFree();
		}
		_all.Clear();
		_free.Clear();
		_active.Clear();
		PoolSize = 0;
		AllocatedCount = 0;
	}

	/// <summary>把 <see cref="GameViewOptions"/> 的表现参数折成 core 的纯值参数包。</summary>
	private static DamageNumberTuning BuildTuning(GameViewOptions options)
	{
		Color[] colors = options.DamageTypeColors ?? System.Array.Empty<Color>();
		uint[] packed = new uint[colors.Length];
		for (int i = 0; i < colors.Length; i++)
		{
			packed[i] = ToRgba(colors[i]);
		}

		return new DamageNumberTuning(
			options.DamageNumberReferenceDamage,
			options.DamageNumberMinScale,
			options.DamageNumberMaxScale,
			options.DamageNumberCritScale,
			ToRgba(options.DamageNumberCritColor),
			ToRgba(options.DamageNumberFallbackColor),
			packed,
			options.DamageNumberLuckyScale,
			ToRgba(options.DamageNumberLuckyColor));
	}

	/// <summary>飘字字体：静态缓存一份系统黑体/冲击体，取不到时由 Godot 自带回退兜底。</summary>
	private static Font CachedFont()
	{
		if (_font is not null)
		{
			return _font;
		}

		_font = new SystemFont
		{
			FontNames = new[] { "Arial Black", "Impact", "Arial", "Microsoft YaHei" },
			FontWeight = 800,
		};
		return _font;
	}

	/// <summary>
	/// 程序化 LoL 风格暴击爆裂星芒（白热核心 → 橙 → 深红 + 深色描边）：
	/// 12 齿不等长锯齿，中心实心、齿尖半径到 1.0；颜色自带，alpha 只表达形状，
	/// 最终着色仍由 <see cref="GameViewOptions.DamageNumberCritIconColor"/> 的 Modulate 控制。
	/// </summary>
	private static Texture2D CritBurstTexture()
	{
		if (_critBurstTexture is not null)
		{
			return _critBurstTexture;
		}

		Image image = Image.CreateEmpty(StarTextureSize, StarTextureSize, false, Image.Format.Rgba8);
		float center = (StarTextureSize - 1) * 0.5f;
		// 约 1.5~2 像素的边缘过渡宽度（换算到归一化半径）。
		float edgeSoftness = 2f / center;

		// 径向配色：白热黄 → 橙 → 深红，齿缘压深色描边让图标在任意背景上有轮廓。
		Color core = new Color("fff6c8"); // arch-ok: 暴击图标配色（表现常量）
		Color mid = new Color("ff9a1f"); // arch-ok: 暴击图标配色（表现常量）
		Color tip = new Color("d0140f"); // arch-ok: 暴击图标配色（表现常量）
		Color rim = new Color("1a0202"); // arch-ok: 暴击图标描边配色（表现常量）

		for (int y = 0; y < StarTextureSize; y++)
		{
			for (int x = 0; x < StarTextureSize; x++)
			{
				float dx = (x - center) / center;
				float dy = (y - center) / center;
				float r = Mathf.Sqrt((dx * dx) + (dy * dy));
				float angle = Mathf.Atan2(dy, dx);
				// k=6 → |cos| 双峰 = 12 齿；pow 抬高齿尖、保持中心实心，长短交替成爆裂感。
				// 齿尖半径 0.88，给外扩 0.06 的描边留出空间，不被贴图边缘裁掉。
				float spike = Mathf.Pow(Mathf.Abs(Mathf.Cos(6f * angle)), 3f);
				float radius = 0.44f + (0.44f * spike);
				const float outline = 0.06f; // 描边宽度（归一化半径）

				float alpha;
				Color color;
				if (r <= radius)
				{
					float t = Mathf.Clamp(r / radius, 0f, 1f);
					color = t < 0.5f
						? core.Lerp(mid, t * 2f)
						: mid.Lerp(tip, (t - 0.5f) * 2f);
					alpha = Mathf.Clamp((radius - r) / edgeSoftness, 0f, 1f);
				}
				else if (r <= radius + outline)
				{
					color = rim; // 深色描边整圈可见，不再被贴图边缘裁掉
					alpha = Mathf.Clamp((radius + outline - r) / edgeSoftness, 0f, 1f);
				}
				else
				{
					color = new Color(0f, 0f, 0f, 0f);
					alpha = 0f;
				}

				// 抗锯齿：边缘 smoothstep 平滑降到 0，避免硬切锯齿。
				alpha = alpha * alpha * (3f - (2f * alpha));
				color.A = alpha;
				image.SetPixel(x, y, color);
			}
		}

		_critBurstTexture = ImageTexture.CreateFromImage(image);
		return _critBurstTexture;
	}

	/// <summary>easeOutQuad：开头快、结尾缓（上飘/漂移/弹入共用同一形状）。</summary>
	private static float EaseOutQuad(float t)
	{
		float inv = 1f - t;
		return 1f - (inv * inv);
	}

	/// <summary>easeOutCubic：比二次更陡的开头，用于上飘与过冲回落。</summary>
	private static float EaseOutCubic(float t)
	{
		float inv = 1f - t;
		return 1f - (inv * inv * inv);
	}

	/// <summary>打包色 <c>0xRRGGBBAA</c> → 引擎颜色（拆包只有这一处）。</summary>
	private static Color ToColor(uint rgba)
	{
		return new Color(
			((rgba >> 24) & 0xFFu) / 255f,
			((rgba >> 16) & 0xFFu) / 255f,
			((rgba >> 8) & 0xFFu) / 255f,
			(rgba & 0xFFu) / 255f);
	}

	/// <summary>引擎颜色 → 打包色 <c>0xRRGGBBAA</c>（打包只有这一处）。</summary>
	private static uint ToRgba(Color color)
	{
		uint r = (uint)Mathf.Clamp(Mathf.RoundToInt(color.R * 255f), 0, 255);
		uint g = (uint)Mathf.Clamp(Mathf.RoundToInt(color.G * 255f), 0, 255);
		uint b = (uint)Mathf.Clamp(Mathf.RoundToInt(color.B * 255f), 0, 255);
		uint a = (uint)Mathf.Clamp(Mathf.RoundToInt(color.A * 255f), 0, 255);
		return (r << 24) | (g << 16) | (b << 8) | a;
	}

	private void Unsubscribe()
	{
		if (_subscribed && _bus is not null)
		{
			_bus.Unsubscribe(in _damageToken);
		}
		_subscribed = false;
	}

	/// <summary>一条飘字的运行时状态（节点引用 + 动画起点）。节点在池里创建一次，字段每次生成重写。</summary>
	private sealed class Floater
	{
		public int Id;
		public Node3D Root = null!;
		public Label3D Label = null!;
		public Sprite3D Sprite = null!;
		public Color BaseColor;
		public Color SpriteColor;
		public float BaseScale;
		public float RollRadians;
		public Vector3 StartPosition;
		public Vector3 DriftDirection;
		public float DriftMeters;
		public float Elapsed;
		public float Lifetime;
		public float RiseMeters;
	}
}
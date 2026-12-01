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
/// 用弹性缩放 + 上飘 + 收缩淡出播完生命周期。
/// <para>
/// <b>为什么节点朝向由父 <see cref="Node3D"/> 负责、缩放由子 <see cref="Label3D"/> 负责</b>：
/// Godot 的 <c>Label3D.Billboard</c> 会在渲染时替换节点的基向量，节点自身的 <c>Scale</c> 会被
/// <b>静默吃掉</b> —— 动画看起来「没生效」，编译/日志都不会报错。这里因此让父节点每帧对齐相机，
/// 子节点的 <c>Scale</c> 只做动画，二者互不干扰。
/// </para>
/// <para>
/// <b>参数化</b>：字号、时长、上飘距离、随机角度/偏移、配色全部来自 <see cref="GameViewOptions"/>；
/// 本类只保留「曲线形状」常量（<c>arch-ok</c> 注明），不写任何玩法数值。
/// </para>
/// <para>
/// <b>为什么由宿主用 Tick 驱动而不是自己 <c>_Process</c></b>：headless 下渲染帧间隔不可信，
/// 探针必须按固定 1/60 推进时间轴；由宿主把与会话相同的步长传进来，飘字和伤害事件走同一条时间线。
/// </para>
/// </summary>
public sealed partial class DamageNumberLayer : Node3D
{
	// ── 动画曲线形状（不是玩法数值；改形状改这里，改强弱改 GameViewOptions） ──

	/// <summary>弹入阶段占总时长的比例：之后保持满尺寸，最后进入收缩段。</summary>
	private const float PopFraction = 0.55f; // arch-ok: 表现动画曲线形状

	/// <summary>阻尼弹簧的衰减系数（越大越快稳）。</summary>
	private const float SpringDamping = 5f; // arch-ok: 表现动画曲线形状

	/// <summary>阻尼弹簧的角频率（越大弹得越快，过冲约 1.3 倍）。</summary>
	private const float SpringFrequency = 10f; // arch-ok: 表现动画曲线形状

	/// <summary>末段收缩占总时长的比例。</summary>
	private const float ShrinkFraction = 0.3f; // arch-ok: 表现动画曲线形状

	/// <summary>收缩结束时的尺寸比例（相对满尺寸）。</summary>
	private const float ShrinkEndScale = 0.25f; // arch-ok: 表现动画曲线形状

	/// <summary>上飘缓动的三次幂（easeOutCubic）。</summary>
	private const float EaseOutCubicPower = 3f; // arch-ok: 表现动画曲线形状

	/// <summary>「数字半宽 ≈ 字符数 × 字号 × 像素尺寸 × 该系数」的估算系数（用于把图标放到数字左侧）。</summary>
	private const float TextHalfWidthFactor = 0.55f; // arch-ok: 排版估算系数

	/// <summary>飘字与图标的绘制优先级（高于常规几何体，避免被角色/子弹覆盖）。</summary>
	private const int RenderPriority = 100; // arch-ok: 表现层绘制顺序

	/// <summary>暴击星芒贴图的边长（像素，程序化生成）。</summary>
	private const int StarTextureSize = 64; // arch-ok: 贴图尺寸

	/// <summary>星芒 alpha 的幂次（越大越锐利）。</summary>
	private const float StarAlphaPower = 1.5f; // arch-ok: 贴图形状

	/// <summary>程序化星芒贴图的全局缓存（贴图内容固定，不随实例变化）。</summary>
	private static Texture2D? _starTexture;

	private readonly List<Floater> _floaters = new();
	private readonly HashSet<uint> _seenColors = new();

	private EventBus? _bus;
	private World? _world;
	private Camera3D? _camera;
	private GameViewOptions? _options;
	private DamageNumberTuning _tuning;
	private EventBus.SubscriptionToken _damageToken;
	private bool _subscribed;
	private int _nextId;

	/// <summary>累计生成的飘字数（含预览）。</summary>
	public int SpawnedCount { get; private set; }

	/// <summary>由真实伤害事件生成的飘字数（不含预览）。</summary>
	public int SpawnedFromDamage { get; private set; }

	/// <summary>暴击飘字数。</summary>
	public int CritCount { get; private set; }

	/// <summary>带暴击图标的飘字数。</summary>
	public int IconCount { get; private set; }

	/// <summary>带描边的飘字数。</summary>
	public int OutlinedCount { get; private set; }

	/// <summary>观测到的最大实际缩放（含弹簧过冲）。</summary>
	public float MaxScaleSeen { get; private set; }

	/// <summary>观测到的最大滚转角（度，绝对值）。</summary>
	public float MaxRollDegrees { get; private set; }

	/// <summary>观测到的最大水平随机偏移（米）。</summary>
	public float MaxOffsetMeters { get; private set; }

	/// <summary>观测到的最大上飘距离（米）。</summary>
	public float MaxRiseMeters { get; private set; }

	/// <summary>是否观测到「收缩」阶段（尺寸跌回满尺寸的九成以下）。</summary>
	public bool ShrinkSeen { get; private set; }

	/// <summary>当前未回收的飘字数；全部回收后归零。</summary>
	public int LiveCount => _floaters.Count;

	/// <summary>见过的不同颜色数量（uint 打包值去重）。</summary>
	public int DistinctColorCount => _seenColors.Count;

	/// <summary>
	/// 装配：绑定事件总线、世界、相机与表现参数，并订阅伤害事件。
	/// <para>Godot 节点不能写带参构造（源码生成器要求可无参实例化），因此参数走这个方法。</para>
	/// </summary>
	public void Initialize(EventBus bus, World world, Camera3D? camera, GameViewOptions options)
	{
		Unsubscribe();
		_bus = bus;
		_world = world;
		_camera = camera;
		_options = options;
		_tuning = BuildTuning(options);

		if (_bus is not null)
		{
			_damageToken = _bus.Subscribe<DamageApplied>(OnDamage);
			_subscribed = true;
		}
	}

	/// <summary>
	/// 卸下订阅并回收全部飘字。显式调用（而不是依赖节点释放顺序），重复调用幂等。
	/// <para>
	/// <c>new</c> 是必需的：<see cref="GodotObject"/> 自带 <c>Dispose()</c>（<see cref="System.IDisposable"/> 的
	/// 实现，负责释放引擎侧原生对象），这里是**同名的另一件事**（退订 + 回收子节点），不是对它的重写。
	/// 不写 <c>new</c> 会得到 CS0108 隐藏警告；而一旦有人把本类当 <c>IDisposable</c> 调，走的仍是基类那份
	/// （释放原生对象），所以本方法的调用方必须直接持有 <see cref="DamageNumberLayer"/> 类型。
	/// </para>
	/// </summary>
	public new void Dispose()
	{
		Unsubscribe();
		for (int i = 0; i < _floaters.Count; i++)
		{
			_floaters[i].Root.QueueFree();
		}
		_floaters.Clear();
	}

	/// <inheritdoc />
	public override void _ExitTree() => Dispose();

	/// <summary>
	/// 解析一条伤害数值的飘字样式（探针验暴击样式用；真实生成也走同一条规则）。
	/// </summary>
	public DamageNumberStyle ResolveStyle(float amount, bool isCrit, DamageType type)
		=> DamageNumberStyles.Resolve(amount, isCrit, type, _tuning);

	/// <summary>
	/// 在指定世界锚点生成一条预览飘字（探针用）。与真实伤害走同一个 <see cref="Spawn"/>。
	/// </summary>
	/// <returns>飘字的递增 id；未装配时返回 -1。</returns>
	public int SpawnPreview(float amount, bool isCrit, DamageType type, Vector3 anchor)
		=> Spawn(amount, isCrit, type, anchor, fromDamage: false);

	/// <summary>
	/// 推进所有飘字的时间轴（由宿主每帧调用，步长与会话 Tick 保持一致）。
	/// </summary>
	public void Tick(float deltaSeconds)
	{
		if (_floaters.Count == 0 || !(deltaSeconds > 0f) || float.IsNaN(deltaSeconds))
		{
			return;
		}

		Basis cameraBasis = _camera is null ? Basis.Identity : _camera.GlobalTransform.Basis;

		for (int i = _floaters.Count - 1; i >= 0; i--)
		{
			Floater floater = _floaters[i];
			float lifetime = floater.Lifetime > 0f ? floater.Lifetime : 1f;
			floater.Elapsed += deltaSeconds;
			float t = Mathf.Clamp(floater.Elapsed / lifetime, 0f, 1f);

			// ① 位置上飘：总时长内单调上升，末段不减速（easeOutCubic 让开头快、结尾缓）。
			float ease = 1f - Mathf.Pow(1f - t, EaseOutCubicPower);
			float rise = floater.RiseMeters * ease;
			floater.Root.Position = floater.StartPosition + (Vector3.Up * rise);

			// ② 朝向相机：父节点只负责基向量，子 Label3D 的 Scale 才是动画。
			floater.Root.Basis = cameraBasis * new Basis(Vector3.Back, floater.RollRadians);

			// ③ 尺寸：弹入段用阻尼弹簧（0 → 过冲约 1.3 → 回落 1），之后保持。
			float scale;
			if (t < PopFraction)
			{
				float u = t / PopFraction;
				scale = floater.BaseScale * (1f - (Mathf.Exp(-SpringDamping * u) * Mathf.Cos(SpringFrequency * u)));
			}
			else
			{
				scale = floater.BaseScale;
			}

			// ④ 末段：尺寸收到约四分之一、alpha 归零。
			float alpha = 1f;
			if (t > 1f - ShrinkFraction)
			{
				float shrinkT = Mathf.Clamp((t - (1f - ShrinkFraction)) / ShrinkFraction, 0f, 1f);
				float shrink = Mathf.Lerp(1f, ShrinkEndScale, shrinkT);
				scale *= shrink;
				alpha = 1f - shrinkT;
				if (shrink < 0.9f)
				{
					ShrinkSeen = true;
				}
			}

			floater.Label.Scale = new Vector3(scale, scale, scale);
			Color labelColor = floater.BaseColor;
			labelColor.A *= alpha;
			floater.Label.Modulate = labelColor;

			if (floater.Sprite is not null)
			{
				Color iconColor = floater.SpriteColor;
				iconColor.A *= alpha;
				floater.Sprite.Modulate = iconColor;
			}

			if (scale > MaxScaleSeen)
			{
				MaxScaleSeen = scale;
			}
			if (rise > MaxRiseMeters)
			{
				MaxRiseMeters = rise;
			}

			if (t >= 1f)
			{
				floater.Root.QueueFree();
				_floaters.RemoveAt(i);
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

		Spawn(payload.Amount, payload.IsCrit, payload.Type, anchor, fromDamage: true);
	}

	/// <summary>生成一条飘字的唯一实现（真实伤害与预览都走这里）。</summary>
	private int Spawn(float amount, bool isCrit, DamageType type, Vector3 anchor, bool fromDamage)
	{
		if (_options is null)
		{
			return -1;
		}

		DamageNumberStyle style = ResolveStyle(amount, isCrit, type);
		Color color = ToColor(style.ColorRgba);

		// 轻微随机：水平偏移让连续伤害不重叠，滚转让同一批数字不僵硬。
		float offsetX = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomOffsetMeters;
		float offsetZ = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomOffsetMeters;
		float rollDegrees = ((GD.Randf() * 2f) - 1f) * _options.DamageNumberRandomRollDegrees;

		Node3D root = new()
		{
			Name = "DamageNumber",
			Position = anchor + new Vector3(offsetX, 0f, offsetZ),
		};
		AddChild(root);

		int displayValue = Mathf.Max(1, Mathf.RoundToInt(amount));
		Label3D label = new()
		{
			Name = "Label",
			Text = displayValue.ToString(CultureInfo.InvariantCulture),
			FontSize = _options.DamageNumberFontSize,
			PixelSize = _options.DamageNumberPixelSize,
			OutlineSize = _options.DamageNumberOutlineSize,
			OutlineModulate = _options.DamageNumberOutlineColor,
			Modulate = color,
			NoDepthTest = true,
			RenderPriority = RenderPriority,
			// ★ 刻意不设 Billboard：它会在渲染期替换基向量，节点 Scale 被吃掉。
		};
		root.AddChild(label);

		Sprite3D? sprite = null;
		if (style.ShowCritIcon)
		{
			float iconWorldSize = _options.DamageNumberCritIconSizePixels * _options.DamageNumberPixelSize;
			float estimatedHalfWidth =
				(label.Text.Length * _options.DamageNumberFontSize * _options.DamageNumberPixelSize * TextHalfWidthFactor)
				+ _options.DamageNumberCritIconGapMeters
				+ (iconWorldSize * 0.5f);

			sprite = new Sprite3D
			{
				Name = "CritIcon",
				Texture = StarTexture(),
				// Sprite3D.PixelSize 是「每个贴图像素的世界尺寸」，换算成整张图的目标米数。
				PixelSize = iconWorldSize / StarTextureSize,
				Position = new Vector3(-estimatedHalfWidth, 0f, 0f),
				Modulate = color,
				NoDepthTest = true,
				RenderPriority = RenderPriority,
			};
			label.AddChild(sprite);
			IconCount++;
		}

		Floater floater = new()
		{
			Id = _nextId++,
			Root = root,
			Label = label,
			Sprite = sprite,
			BaseColor = color,
			SpriteColor = color,
			BaseScale = style.Scale,
			RollRadians = Mathf.DegToRad(rollDegrees),
			StartPosition = root.Position,
			Elapsed = 0f,
			Lifetime = _options.DamageNumberLifetime,
			RiseMeters = _options.DamageNumberRiseMeters,
		};
		_floaters.Add(floater);

		SpawnedCount++;
		if (fromDamage)
		{
			SpawnedFromDamage++;
		}
		if (isCrit)
		{
			CritCount++;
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
			packed);
	}

	/// <summary>程序化 4 角星芒贴图（暴击图标占位，后续可换成美术资源）。</summary>
	private static Texture2D StarTexture()
	{
		if (_starTexture is not null)
		{
			return _starTexture;
		}

		Image image = Image.CreateEmpty(StarTextureSize, StarTextureSize, false, Image.Format.Rgba8);
		float center = (StarTextureSize - 1) * 0.5f;
		for (int y = 0; y < StarTextureSize; y++)
		{
			for (int x = 0; x < StarTextureSize; x++)
			{
				float dx = Mathf.Abs(x - center) / center;
				float dy = Mathf.Abs(y - center) / center;
				// x^0.5 + y^0.5 = 1 是沿两轴伸出四根尖的星形（中心 1，边缘 0）。
				float radius = Mathf.Sqrt(dx) + Mathf.Sqrt(dy);
				float alpha = Mathf.Clamp(1f - radius, 0f, 1f);
				alpha = Mathf.Pow(alpha, StarAlphaPower);
				image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
			}
		}

		_starTexture = ImageTexture.CreateFromImage(image);
		return _starTexture;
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

	/// <summary>一条飘字的运行时状态（节点引用 + 动画起点）。</summary>
	private sealed class Floater
	{
		public int Id;
		public Node3D Root = null!;
		public Label3D Label = null!;
		public Sprite3D? Sprite;
		public Color BaseColor;
		public Color SpriteColor;
		public float BaseScale;
		public float RollRadians;
		public Vector3 StartPosition;
		public float Elapsed;
		public float Lifetime;
		public float RiseMeters;
	}
}
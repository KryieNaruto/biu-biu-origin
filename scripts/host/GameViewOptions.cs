using Game.Core.Feedback;
using Godot;

namespace Game.Host;

/// <summary>
/// 表现层（视图 / 镜头 / 输入 / 准星）的**全部可调参数**：一帧的表现侧预算、角色外观、相机跟随与准星画法。
/// <para>
/// <b>为什么是 Resource 而不是写在类里</b>（红线 2 / 规则4）：本文件里的每个数都属<u>表现参数</u>
/// （镜头俯仰、跟随平滑、准星粗细、配色），它们既不是玩法数值也不该硬编码在绘制代码里——
/// 提升为 <see cref="Resource"/> 后：① Inspector 里可视化调；② <c>.tres</c> 即数据文件，改数值 = 改资源；
/// ③ 镜头包的字段（distance/pitch/yaw/followLerp/orthoHeight）由 Lead 的 <c>CharacterSession</c> 在
/// 装配期<u>覆盖</u>本资源的默认值（Excel 是镜头数值的真源，本文件只是「表没给时的保底与其余表现参数」）。
/// </para>
/// <para>
/// <b>为什么镜头包会覆盖它</b>：契约 §5 规定 <c>CharacterCameraPack</c>（Excel 一行）携带
/// distance / pitch / yaw / followLerp / cursorScreenHeightRatio，那是「玩家怎么玩」的一部分；
/// 本资源的相机段是「没有任何镜头包时」的默认机身。二者合并顺序见
/// <see cref="BuildCameraSettings"/>，覆盖后 <c>CharacterSession</c> 仍可逐项微调。
/// </para>
/// <para>
/// <b>纪律</b>：除 <c>scripts/host/**</c> 外，任何层都不得引用本类——系统层只通过构造注入的
/// 普通 C# 值对象（<see cref="CameraRigSettings"/> / <see cref="ActorViewStyle"/> 等）拿数，保持零引擎依赖。
/// </para>
/// </summary>
[GlobalClass]
public partial class GameViewOptions : Resource
{
	// =========================================================================
	// 1. 相机默认机身（会被 CharacterCameraPack 覆盖；见 BuildCameraSettings）
	// =========================================================================

	/// <summary>
	/// 相机到聚焦点的**水平**距离（米）。正交投影下它不影响取景大小，只影响「抬高多少」以避免
	/// 角色被近裁剪面切掉、以及阴影/光照的观察角度。
	/// </summary>
	[ExportGroup("相机 · 默认机身")]
	[Export(PropertyHint.Range, "1,80,0.1")]
	public float CameraDistance { get; set; } = CameraDistanceDefault;

	/// <summary>俯仰角（度）。90 = 正俯视（看不到侧立面）；60 = 常见俯视射击角度。</summary>
	[Export(PropertyHint.Range, "10,90,0.5")]
	public float CameraPitchDegrees { get; set; } = CameraPitchDegreesDefault;

	/// <summary>偏航角（度）。0 = 相机在 -Z 侧看向 +Z（玩家往上走时画面「朝上」）。</summary>
	[Export(PropertyHint.Range, "-180,180,1")]
	public float CameraYawDegrees { get; set; } = CameraYawDegreesDefault;

	/// <summary>
	/// 跟随平滑时间（秒）：临界阻尼弹簧的「时间尺度」，值越大镜头越慢、越有「滑动感」。
	/// <para>
	/// 0 = 硬锁（瞬移跟死）。手感参考：0.05 偏硬 / <b>0.12 推荐</b> / 0.25 偏飘 / 0.4 以上像在拖拽。
	/// 数学关系 <c>ω = 2 / T</c>（阻尼比 ζ = 1），约 <c>2.5T</c> 秒收敛到位。
	/// </para>
	/// <para>
	/// <b>为什么不再是「每秒速率」</b>：速率是一阶低通的参数（只记位置不记速度 → 粘着走）；
	/// 二阶弹簧需要「时间」这个量纲才能定义加速/减速的节奏。镜头包里的
	/// <c>FollowRatePerSecond</c> 会在 <see cref="BuildCameraSettings"/> 里换算成秒（<c>1 / rate</c>）。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float CameraFollowSmoothTime { get; set; } = CameraFollowSmoothTimeDefault;

	/// <summary>
	/// 瞄准偏移（前瞻）的平滑时间（秒），与跟随<u>独立</u>。
	/// <para>
	/// 应<u>慢于</u>跟随（推荐 0.2~0.3，即跟随的 2 倍量级）：鼠标划过时偏移慢慢漂过去，
	/// 观感是「顺手」；若与跟随同速甚至更快，就会变成「镜头跟着鼠标抽搐」，即所谓「晕」。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float CameraLookAheadSmoothTime { get; set; } = CameraLookAheadSmoothTimeDefault;

	/// <summary>
	/// 正交相机的**可见高度**（米）。这是正交投影下唯一决定「看多大范围」的参数。
	/// 宽高比由视口决定（可见宽度 = 可见高度 × 宽高比），因此本值只锁「上下能看到多少米」。
	/// </summary>
	[Export(PropertyHint.Range, "1,120,0.1")]
	public float CameraOrthoHeight { get; set; } = CameraOrthoHeightDefault;

	/// <summary>
	/// 画面「前瞻」：相机沿瞄准方向前移的比例 × 可见高度。0 = 不前瞻（角色永远居中）。
	/// 轻量前瞻能让准星远离边缘、射击手感更好，但过大会让角色跑出画面中心产生晕眩。
	/// </summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float CameraLookAheadRatio { get; set; } = CameraLookAheadRatioDefault;

	/// <summary>前瞻的最大位移（米）：防止准星贴边时相机甩得太远。</summary>
	[Export(PropertyHint.Range, "0,20,0.1")]
	public float CameraLookAheadMaxMeters { get; set; } = CameraLookAheadMaxMetersDefault;

	/// <summary>
	/// 瞄准偏移的**最大平移速度**（米/秒）。&lt;= 0 表示不限速。
	/// <para>
	/// 为什么需要：临界阻尼弹簧在目标反向满幅时峰值速度约 0.736×位移/T，能比角色跑动还快；
	/// 玩家对「跑动时画面动」有预期，对「没动、画面却在快速滑」没有，后者最晕。
	/// 取角色跑速量级（~4.8 m/s）即可：既保留「往准星方向多看一点」，又不会甩。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,30,0.1")]
	public float CameraLookAheadMaxSpeed { get; set; } = CameraLookAheadMaxSpeedDefault;

	/// <summary>
	/// 瞄准偏移的**盒式死区**（0..0.9，相对「半个屏幕」的比例）。0.45 = 屏幕中央 45% 的矩形内
	/// **相机完全不动**；光标越过矩形后才开始偏移，从 0 连续增长，在屏幕边缘达到封顶。
	/// <para>
	/// 为什么是矩形而不是圆：俯视射击里「原地小幅瞄准」是常态，两个轴的容忍度应该一致；
	/// 死区吃掉的是「瞄准近处目标时相机跟着晃」这类无收益的运动 —— 它正是晕动的主因。
	/// </para>
	/// <para>
	/// 注意：旧口径是「输入方向模长的比例」，而瞄准方向恒为单位向量，死区因此从未生效
	/// （偏移恒为封顶值）。本字段现在按「光标相对角色的位移 / 半视野」判定。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,0.9,0.01")]
	public float CameraLookAheadDeadZoneRatio { get; set; } = CameraLookAheadDeadZoneRatioDefault;

	/// <summary>跟随的竖直轴（Y）：正交俯视下地面是平面，通常不跟随高度，免得上下坡时画面抖。</summary>
	[Export]
	public bool CameraFollowHeight { get; set; } = true;

	/// <summary>
	/// 跟随边界（关卡矩形，米）：相机聚焦点被夹在矩形内，防止跑到房间外的虚空。
	/// 矩形由宿主（<c>CharacterSession</c>）按地牢包围盒设置；<see cref="CameraBoundsEnabled"/> 关掉则不限。
	/// </summary>
	[ExportGroup("相机 · 边界")]
	[Export]
	public bool CameraBoundsEnabled { get; set; }

	/// <summary>边界矩形最小角（X/Z，米）。</summary>
	[Export]
	public Vector2 CameraBoundsMin { get; set; } = Vector2.Zero;

	/// <summary>边界矩形最大角（X/Z，米）。</summary>
	[Export]
	public Vector2 CameraBoundsMax { get; set; } = Vector2.Zero;

	/// <summary>
	/// 边界内缩（米）：聚焦点离边界至少这么远。用于不让相机「半个屏幕看出界」——
	/// 由于是夹取聚焦点而不是视锥，内缩应 ≥ 可见尺寸的一半才能完全避免出界，故默认按 0（由宿主按需给）。
	/// </summary>
	[Export(PropertyHint.Range, "0,60,0.1")]
	public float CameraBoundsPadding { get; set; }

	// =========================================================================
	// 2. 相机通用（不来自镜头包）
	// =========================================================================

	/// <summary>近裁剪面（米）。太小会让贴近的东西被切，太大会让墙近处闪烁。</summary>
	[ExportGroup("相机 · 通用")]
	[Export(PropertyHint.Range, "0.01,2,0.01")]
	public float CameraNearPlaneMeters { get; set; } = CameraNearPlaneMetersDefault;

	/// <summary>远裁剪面（米）。正交下它决定阴影投射距离，给足即可。</summary>
	[Export(PropertyHint.Range, "10,2000,1")]
	public float CameraFarPlaneMeters { get; set; } = CameraFarPlaneMetersDefault;

	// =========================================================================
	// 3. 角色白模外观（VisualPack 的 ModelPath 为空 / 加载失败时的表现）
	// =========================================================================

	/// <summary>
	/// 角色白模的**身体**网格种类。用于「没有注册外观样式的角色（怪物/精英占位）」，
	/// 可选值现在是 方块 / 胶囊 / 箭头；配合外观包的高饱和配色即可区分变体。
	/// </summary>
	[ExportGroup("角色外观")]
	[Export]
	public ActorBodyShape DefaultBodyShape { get; set; } = ActorBodyShape.Capsule;

	/// <summary>身体高度（米）。角色的视觉尺寸，不参与判定（判定走 Hurtbox）。</summary>
	[Export(PropertyHint.Range, "0.2,6,0.05")]
	public float ActorBodyHeight { get; set; } = ActorBodyHeightDefault;

	/// <summary>身体半径（米）。方块用「边长 = 半径 × 2」，胶囊用「直径 = 半径 × 2」。</summary>
	[Export(PropertyHint.Range, "0.1,3,0.01")]
	public float ActorBodyRadius { get; set; } = ActorBodyRadiusDefault;

	/// <summary>身体底部离地高度（米）：让白模「站在」地面上而不是插进去。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ActorGroundOffset { get; set; } = ActorGroundOffsetDefault;

	/// <summary>朝向指示（鼻子）的长度比例 × 身体半径。0 = 不显示朝向（看不出角色朝哪）。</summary>
	[Export(PropertyHint.Range, "0,3,0.01")]
	public float ActorNoseRatio { get; set; } = ActorNoseRatioDefault;

	/// <summary>朝向指示（鼻子）的粗细比例 × 身体半径。</summary>
	[Export(PropertyHint.Range, "0.02,1,0.01")]
	public float ActorNoseThicknessRatio { get; set; } = ActorNoseThicknessRatioDefault;

	/// <summary>子弹占位箭头的半宽（米）：箭头总长 = 半宽 × 3，总宽 = 半宽 × 2。</summary>
	[Export(PropertyHint.Range, "0.02,1,0.01")]
	public float ProjectileArrowRadius { get; set; } = ProjectileArrowRadiusDefault;

	/// <summary>子弹占位箭头的高度（米）。</summary>
	[Export(PropertyHint.Range, "0.02,1,0.01")]
	public float ProjectileArrowHeight { get; set; } = ProjectileArrowHeightDefault;

	/// <summary>子弹占位箭头的颜色（高饱和，俯视下一眼可见）。</summary>
	[Export]
	public Color ProjectileArrowColor { get; set; } = new Color("ffd24a");

	/// <summary>
	/// **关掉光照**：角色白模改用不受光的材质，像素颜色 = 外观包颜色原值。
	/// 与 <see cref="DungeonOptions.LightingDisabled"/> 必须同时为 true，由场景在 `_Ready` 里统一下发，
	/// 否则会出现「地牢无光照、人物却被点亮」的不一致画面。
	/// </summary>
	[Export]
	public bool LightingDisabled { get; set; } = true;

	/// <summary>
	/// 白模表面的自发光强度（0 = 纯漫反射）。俯视射击里给一点自发光能让高饱和配色在阴影中仍然可读，
	/// 与地牢材质（<c>DungeonMaterialSet</c>）的处理一致。无光照模式下忽略。
	/// </summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ActorEmissionEnergy { get; set; } = ActorEmissionEnergyDefault;

	/// <summary>白模表面粗糙度（1 = 全漫反射，0 = 镜面）。玩具塑料感 = 偏高的粗糙度 + 一点自发光。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ActorRoughness { get; set; } = ActorRoughnessDefault;

	/// <summary>
	/// 子弹销毁特效小球的**初始半径**（米）。子弹被销毁时，在销毁点出现一颗这么小的球，
	/// 随后缩到零。它是表现参数，不动玩法判定（判定走 Hurtbox / 射程）。
	/// </summary>
	[ExportGroup("子弹销毁表现")]
	[Export(PropertyHint.Range, "0.02,2,0.01")]
	public float ProjectileDespawnFxRadius { get; set; } = ProjectileDespawnFxRadiusDefault;

	/// <summary>
	/// 子弹销毁特效的**总时长**（秒）：从初始半径线性缩到零所需时间，到点隐藏。
	/// 默认 0.15s —— 短到不挡视线，长到能被看见（截图/验收会看这一项）。
	/// </summary>
	[Export(PropertyHint.Range, "0.03,2,0.01")]
	public float ProjectileDespawnFxDurationSeconds { get; set; } = ProjectileDespawnFxDurationSecondsDefault;

	/// <summary>
	/// 子弹销毁特效的**实例池大小**：预分配这么多球节点并复用。连发时超出部分按 round-robin 抢占，
	/// 不会因分配新节点造成卡顿；数值只影响「同时最多能看到几颗销毁球」。
	/// </summary>
	[Export(PropertyHint.Range, "1,64,1")]
	public int ProjectileDespawnFxPoolSize { get; set; } = ProjectileDespawnFxPoolSizeDefault;

	/// <summary>子弹销毁特效小球的颜色（无光照纯色，俯视下与背景对比清晰）。</summary>
	[Export]
	public Color ProjectileDespawnFxColor { get; set; } = new Color("ffd24a");

	/// <summary>受击闪白的颜色（无光照纯色）。资源默认值，可由 .tres 覆盖。 // arch-ok: 表现参数默认值，不是玩法数值</summary>
	[ExportGroup("受击表现")]
	[Export]
	public Color HitFlashColor { get; set; } = new Color("ffffff"); // arch-ok: 资源默认值，可被 .tres 覆盖

	// =========================================================================
	// 伤害飘字（样式映射的真源在 Game.Core.Feedback；这里只给表现参数）
	// =========================================================================

	/// <summary>
	/// 伤害飘字的**基准伤害**：字号 = 伤害 / 本值，再夹到上下限。改它等于整体调大/调小数字的尺寸档位。
	/// </summary>
	[ExportGroup("伤害飘字")]
	[Export(PropertyHint.Range, "0.1,1000,0.1")]
	public float DamageNumberReferenceDamage { get; set; } = DamageNumberReferenceDamageDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>字号档位下限（低于它的伤害都按这个倍率显示）。</summary>
	[Export(PropertyHint.Range, "0.1,10,0.01")]
	public float DamageNumberMinScale { get; set; } = DamageNumberMinScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>字号档位上限（高于它的伤害都按这个倍率显示）。</summary>
	[Export(PropertyHint.Range, "0.1,50,0.1")]
	public float DamageNumberMaxScale { get; set; } = DamageNumberMaxScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击在档位基础上的叠乘系数（刻意不再参与上下限夹取）。</summary>
	[Export(PropertyHint.Range, "1,5,0.05")]
	public float DamageNumberCritScale { get; set; } = DamageNumberCritScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击颜色（红：与普通伤害的高亮色区分最明显）。</summary>
	[Export]
	public Color DamageNumberCritColor { get; set; } = new Color("ff3b30"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运一击在档位基础上的叠乘系数（与暴击可同时发生，两者叠乘）。</summary>
	[Export(PropertyHint.Range, "1,5,0.05")]
	public float DamageNumberLuckyScale { get; set; } = DamageNumberLuckyScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运一击颜色（金：优先于暴击红与类型色）。</summary>
	[Export]
	public Color DamageNumberLuckyColor { get; set; } = new Color("ffd60a"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害类型没配颜色时的留桩色（白）。</summary>
	[Export]
	public Color DamageNumberFallbackColor { get; set; } = new Color("ffffff"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>
	/// 各伤害类型的颜色，<b>下标 = <c>DamageType</c> 枚举值</b>：
	/// None=白 / Kinetic=fff2a8 / Energy=6fe3ff / Fire=ff8c3b。
	/// 数组允许缺项（缺项走 <see cref="DamageNumberFallbackColor"/>），因此这既是配置也是留桩声明。
	/// </summary>
	[Export]
	public Color[] DamageTypeColors { get; set; } = new[]
	{
		new Color("ffffff"),
		new Color("fff2a8"),
		new Color("6fe3ff"),
		new Color("ff8c3b"),
	}; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>数字的字体字号（像素；最终世界尺寸还要乘 <see cref="DamageNumberPixelSize"/>）。</summary>
	[Export(PropertyHint.Range, "8,256,1")]
	public int DamageNumberFontSize { get; set; } = DamageNumberFontSizeDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>每个字体像素对应的世界尺寸（米）。它把「字号」换算成可读的世界大小。</summary>
	[Export(PropertyHint.Range, "0.0005,0.05,0.0005")]
	public float DamageNumberPixelSize { get; set; } = DamageNumberPixelSizeDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>描边宽度（字体像素；0 = 不描边，俯视下会与地面糊在一起）。</summary>
	[Export(PropertyHint.Range, "0,64,1")]
	public int DamageNumberOutlineSize { get; set; } = DamageNumberOutlineSizeDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>描边颜色（黑：任何底色上都压得住）。</summary>
	[Export]
	public Color DamageNumberOutlineColor { get; set; } = new Color("000000"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>一条飘字从生成到回收的总时长（秒）。</summary>
	[Export(PropertyHint.Range, "0.1,5,0.01")]
	public float DamageNumberLifetime { get; set; } = DamageNumberLifetimeDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>生命周期内的上飘距离（米）。</summary>
	[Export(PropertyHint.Range, "0,10,0.05")]
	public float DamageNumberRiseMeters { get; set; } = DamageNumberRiseMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>随机滚转角幅度（度，正负对称）：让同一批数字不僵硬。</summary>
	[Export(PropertyHint.Range, "0,45,0.5")]
	public float DamageNumberRandomRollDegrees { get; set; } = DamageNumberRandomRollDegreesDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>随机水平偏移幅度（米，正负对称）：避免连续伤害数字完全重叠。</summary>
	[Export(PropertyHint.Range, "0,2,0.01")]
	public float DamageNumberRandomOffsetMeters { get; set; } = DamageNumberRandomOffsetMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>确定性扇形错位半径（米）：连续命中同一目标时，每条新飘字按黄金角推到该半径的环上，仍重叠但不再完全重合。</summary>
	[Export(PropertyHint.Range, "0,2,0.05")]
	public float DamageNumberStaggerMeters { get; set; } = DamageNumberStaggerMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>飘字锚点相对受击盒顶部的额外抬升（米）。</summary>
	[Export(PropertyHint.Range, "0,2,0.01")]
	public float DamageNumberHeadOffsetMeters { get; set; } = DamageNumberHeadOffsetMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>飘字对象池容量：初始化时一次性预创建这么多条并轮转复用。</summary>
	[Export(PropertyHint.Range, "4,128,1")]
	public int DamageNumberPoolSize { get; set; } = DamageNumberPoolSizeDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>生命周期内的水平漂移距离（米）：沿随机方向推进，让路径成弧线而不是直上直下。</summary>
	[Export(PropertyHint.Range, "0,3,0.01")]
	public float DamageNumberDriftMeters { get; set; } = DamageNumberDriftMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击图标高度相对当前字高的比例（图标随字高缩放，不再是固定像素）。</summary>
	[Export(PropertyHint.Range, "0.1,2,0.01")]
	public float DamageNumberCritIconHeightRatio { get; set; } = DamageNumberCritIconHeightRatioDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击图标与数字之间的间距占字高的比例。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float DamageNumberCritIconGapRatio { get; set; } = DamageNumberCritIconGapRatioDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击图标着色（默认白色 = 使用贴图原色）。</summary>
	[Export]
	public Color DamageNumberCritIconColor { get; set; } = new Color("ffffff"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	// =========================================================================
	// 屏幕震动（归一化规则的真源在 Game.Core.Feedback；这里只给表现参数）
	// =========================================================================

	/// <summary>
	/// 震屏的**基准伤害**：幅度 = sqrt(伤害 / 本值)，再夹到上下限。改它等于整体调大/调小震动的敏感度。
	/// </summary>
	[ExportGroup("屏幕震动")]
	[Export(PropertyHint.Range, "0.1,1000,0.1")]
	public float ScreenShakeReferenceDamage { get; set; } = ScreenShakeReferenceDamageDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幅度档位下限（低伤害也保留这点感知）。</summary>
	[Export(PropertyHint.Range, "0,10,0.01")]
	public float ScreenShakeMinScale { get; set; } = ScreenShakeMinScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幅度档位上限（高伤害都按这个倍率震）。</summary>
	[Export(PropertyHint.Range, "0.1,50,0.1")]
	public float ScreenShakeMaxScale { get; set; } = ScreenShakeMaxScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击在档位基础上的叠乘系数（刻意不再参与上下限夹取，最终仍受绝对上限约束）。</summary>
	[Export(PropertyHint.Range, "1,5,0.05")]
	public float ScreenShakeCritScale { get; set; } = ScreenShakeCritScaleDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>基准伤害档位 1.0 的命中累积多少 trauma（0..1）。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ScreenShakeTraumaPerHit { get; set; } = ScreenShakeTraumaPerHitDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>每秒衰减的 trauma 量（越大停得越快）。</summary>
	[Export(PropertyHint.Range, "0.1,20,0.1")]
	public float ScreenShakeTraumaDecayPerSecond { get; set; } = ScreenShakeTraumaDecayPerSecondDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>trauma → 幅度的指数（&gt; 1 让轻击更轻、重击更重）。</summary>
	[Export(PropertyHint.Range, "1,6,0.1")]
	public float ScreenShakeTraumaExponent { get; set; } = ScreenShakeTraumaExponentDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>
	/// **绝对上限**（米）：无论伤害多大，相机偏移都不会超过这个值。
	/// 它是「后期伤害上亿也不会把屏幕震飞」的唯一硬保证，与伤害数值彻底脱钩。
	/// </summary>
	[Export(PropertyHint.Range, "0,5,0.005")]
	public float ScreenShakeMaxAmplitudeMeters { get; set; } = ScreenShakeMaxAmplitudeMetersDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>每次触发在幅度上的随机抖动比例（0..1，0.25 = ±25%）。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ScreenShakeAmplitudeJitter { get; set; } = ScreenShakeAmplitudeJitterDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>震动频率（Hz）：决定每秒抖动几个来回。</summary>
	[Export(PropertyHint.Range, "1,60,0.5")]
	public float ScreenShakeFrequencyHz { get; set; } = ScreenShakeFrequencyHzDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	// =========================================================================
	// 幸运闪屏（只在玩家打出幸运一击时触发；与伤害类型无关）
	// =========================================================================

	/// <summary>幸运闪屏的底色（淡金：与幸运飘字同色系，但更柔和以免盖住画面）。</summary>
	[ExportGroup("幸运闪屏")]
	[Export]
	public Color ScreenFlashColor { get; set; } = new Color("fff3b0"); // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运闪屏的峰值不透明度（0 = 不闪；1 = 全屏实色）。</summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float ScreenFlashMaxAlpha { get; set; } = ScreenFlashMaxAlphaDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运闪屏从峰值线性衰减到 0 的时长（秒）。</summary>
	[Export(PropertyHint.Range, "0.01,2,0.01")]
	public float ScreenFlashDurationSeconds { get; set; } = ScreenFlashDurationSecondsDefault; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>
	/// 幸运闪屏所在的 <see cref="CanvasLayer"/> 层号。
	/// 必须高于 HUD（<see cref="HudCanvasLayerDefault"/> = 10）而低于调试面板，保证闪屏盖住玩法 HUD、不盖住调试信息。
	/// </summary>
	[Export(PropertyHint.Range, "0,128,1")]
	public int ScreenFlashCanvasLayer { get; set; } = ScreenFlashCanvasLayerDefault; // arch-ok: 结构性常量（图层顺序），可被 .tres 覆盖

	/// <summary>
	/// 「在走」判定的速度阈值（米/秒）：实体线速度超过它才算离开 <c>Idle</c>。
	/// <para>
	/// <b>为什么需要阈值而不是「速度 &gt; 0」</b>：速度是逐帧积分出来的浮点数，静止时也可能有
	/// 极小残差（加速度收敛、击退衰减）。用 0 做判据会让白模在「待机/走路」之间每帧抖一下（表现闪烁）。
	/// 0.05 m/s 远低于角色跑速（~4.8 m/s），只吃掉数值噪声，不改变「动了就是动」的读图。
	/// </para>
	/// <para>它是表现参数（只影响动画状态），不参与任何玩法判定。</para>
	/// </summary>
	[ExportGroup("动画表现")]
	[Export(PropertyHint.Range, "0,2,0.01")]
	public float AnimWalkSpeedThreshold { get; set; } = AnimWalkSpeedThresholdDefault;

	/// <summary>
	/// 「在跑」判定的速度阈值（米/秒）：实体线速度超过它才播 <c>Run</c>，低于它则按 <c>Walk</c> 播。
	/// <para>
	/// 它是「跑」这个读图的下限：阈值越高，越需要明显的速度才被读成奔跑；
	/// 介于行走与奔跑阈值之间的一律是走路表现。与 <see cref="AnimWalkSpeedThreshold"/> 一样，
	/// 只用于抗抖动与分档，不参与任何玩法结算。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,20,0.01")]
	public float AnimRunSpeedThreshold { get; set; } = AnimRunSpeedThresholdDefault;

	/// <summary>
	/// 状态切换时的交叉淡入时长（秒）：0 = 硬切。
	/// <para>
	/// 只影响「切换那一下」的观感（待机↔走跑、开火、受击、死亡），不参与任何玩法结算；
	/// 实现是 <c>AnimationPlayer.Play(clip, customBlend)</c> 的 <c>customBlend</c>。
	/// 0.12s 足以消掉跳帧感，又不会让攻击显得拖泥带水；具体手感由 .tres 覆盖。
	/// </para>
	/// </summary>
	[Export(PropertyHint.Range, "0,1,0.01")]
	public float AnimBlendSeconds { get; set; } = AnimBlendSecondsDefault;

	/// <summary>
	/// 外观包 <c>ColorHex</c> 为空或非法时用的**配色档位表**（每个 <c>PaletteSlot</c> 一个颜色）。
	/// 为什么在代码里留一张表：外观包的 <c>ColorHex</c> 是首选真源，本表是「外观包没给颜色」时的保底，
	/// 保证任何变体都有可辨识的高饱和色，而不是一片灰色。
	/// </summary>
	[ExportGroup("角色外观 · 配色档位")]
	[Export]
	public Color Palette0 { get; set; } = DefaultPalette0;

	/// <summary>配色档位 1。</summary>
	[Export]
	public Color Palette1 { get; set; } = DefaultPalette1;

	/// <summary>配色档位 2。</summary>
	[Export]
	public Color Palette2 { get; set; } = DefaultPalette2;

	/// <summary>配色档位 3。</summary>
	[Export]
	public Color Palette3 { get; set; } = DefaultPalette3;

	/// <summary>配色档位 4。</summary>
	[Export]
	public Color Palette4 { get; set; } = DefaultPalette4;

	/// <summary>配色档位 5。</summary>
	[Export]
	public Color Palette5 { get; set; } = DefaultPalette5;

	// =========================================================================
	// 4. 准星
	// =========================================================================

	/// <summary>准星环的外半径（米，世界空间）。显示在鼠标与地面的交点处。</summary>
	[ExportGroup("准星")]
	[Export(PropertyHint.Range, "0.02,3,0.01")]
	public float CrosshairRadius { get; set; } = CrosshairRadiusDefault;

	/// <summary>准星环的线宽（米）。</summary>
	[Export(PropertyHint.Range, "0.005,0.5,0.005")]
	public float CrosshairThickness { get; set; } = CrosshairThicknessDefault;

	/// <summary>准星离地高度（米）：略微抬起，避免与地面 z-fighting。</summary>
	[Export(PropertyHint.Range, "0,1,0.005")]
	public float CrosshairHeight { get; set; } = CrosshairHeightDefault;

	/// <summary>准星环的分段数（越大越圆，成本线性上升；俯视小环 24~40 足够）。</summary>
	[Export(PropertyHint.Range, "8,96,1")]
	public int CrosshairSegments { get; set; } = CrosshairSegmentsDefault;

	/// <summary>准星颜色（高饱和亮色：在深色地面与亮色地面上都能读出）。</summary>
	[Export]
	public Color CrosshairColor { get; set; } = DefaultCrosshairColor;

	/// <summary>准星自发光强度（0 = 纯漫反射）。自发光让准星在任何光照下都保持亮度。</summary>
	[Export(PropertyHint.Range, "0,4,0.01")]
	public float CrosshairEmissionEnergy { get; set; } = CrosshairEmissionEnergyDefault;

	/// <summary>准星在屏幕上平滑跟随鼠标的速率（每秒，0 = 硬跟）。只在无物理射线时用于插值显示点。</summary>
	[Export(PropertyHint.Range, "0,60,0.1")]
	public float CrosshairFollowLerp { get; set; } = CrosshairFollowLerpDefault;

	/// <summary>准星可见性开关（截图/回归时可以关掉）。</summary>
	[Export]
	public bool CrosshairVisible { get; set; } = true;

	// =========================================================================
	// 5. 输入（鼠标 → 瞄准意图）
	// =========================================================================

	/// <summary>
	/// 瞄准平面高度（米）：鼠标射线与该水平面的交点就是瞄准世界点。
	/// 由于是正交俯视，射线几乎垂直，交点对高度不敏感；取角色胸口高度最稳（穿墙/无碰撞体时也不会跑飞）。
	/// </summary>
	[ExportGroup("输入 · 鼠标瞄准")]
	[Export(PropertyHint.Range, "-10,20,0.01")]
	public float AimPlaneHeight { get; set; } = AimPlaneHeightDefault;

	/// <summary>
	/// 鼠标射线与瞄准平面的求交最大距离（米）。超出则视为「鼠标没指向地面」，本次不更新瞄准。
	/// 正交相机下这个值只需要略大于相机距离 + 场景深度。
	/// </summary>
	[Export(PropertyHint.Range, "1,1000,1")]
	public float AimRayMaxDistance { get; set; } = AimRayMaxDistanceDefault;

	/// <summary>
	/// 鼠标离角色太近（米）时，改用「鼠标屏幕方向」而不是「鼠标世界点 - 角色位置」来求朝向：
	/// 鼠标压在角色身上时，世界点减角色位置会退化成零向量，朝向会乱跳。
	/// </summary>
	[Export(PropertyHint.Range, "0,10,0.01")]
	public float AimMinDistanceMeters { get; set; } = AimMinDistanceMetersDefault;

	/// <summary>
	/// 鼠标世界点相对「角色位置」做了这一半径的最小推移后仍过近时，沿用上一帧朝向。
	/// 与 <see cref="AimMinDistanceMeters"/> 配合，保证 never 出现零长度朝向（技能系统会归一化并退化）。
	/// </summary>
	[Export(PropertyHint.Range, "0,2,0.001")]
	public float AimDirectionEpsilon { get; set; } = AimDirectionEpsilonDefault;

	// =========================================================================
	// 6. HUD 面板
	// =========================================================================

	/// <summary>HUD 图层的层号（<c>CanvasLayer.Layer</c>）。数字大 = 画在更前面。</summary>
	[ExportGroup("HUD")]
	[Export(PropertyHint.Range, "-128,128,1")]
	public int HudCanvasLayer { get; set; } = HudCanvasLayerDefault;

	/// <summary>
	/// 是否隐藏操作系统鼠标指针。**默认 false**：画面上只保留系统指针作为瞄准位置，
	/// HUD 不再绘制屏幕中心的十字准星（那个准星属于相机，不跟鼠标走，会误导瞄准）。
	/// 打开它 = 回到「隐藏指针 + 由准星替代」的旧做法，仅在确实需要时使用。
	/// </summary>
	[Export]
	public bool HideOsCursor { get; set; } = false;

	// =========================================================================
	// 派生 / 校验
	// =========================================================================

	/// <summary>
	/// 把「镜头包」的五个字段（由 Lead 的 <c>CharacterSession</c> 从 Excel 行读成普通 C# 值）
	/// 合并成一份**纯值对象**镜头设置，交给 <c>TopDownCameraRig</c>。
	/// <para>
	/// <b>合并规则</b>：镜头包的字段若为「有效值」则覆盖本资源的默认机身，否则沿用本资源
	/// （Excel 允许留空 = 用默认，避免策划漏填导致相机跑到原点）。
	/// 前瞻比例 / 最大位移 / 最大速度 / 边界 / 裁剪面不来自镜头包，直接取自本资源。
	/// </para>
	/// <para>
	/// <b>为什么返回普通 struct 而不是把自己传过去</b>：<c>TopDownCameraRig</c> 不认识 <c>Game.Data</c>、
	/// 也不该为一个 Resource 的字段顺序背书；传入值对象让它可被裸测（不建节点也能算相机位置）。
	/// </para>
	/// </summary>
	/// <param name="imported">镜头包的值（全部为 <c>NaN</c> / 非正数表示「表里没给」）。</param>
	/// <param name="orthoHeightOverride">镜头包附带的可见高度（&lt;= 0 = 用本资源默认）。</param>
	public CameraRigSettings BuildCameraSettings(in CameraPackSettings imported, float orthoHeightOverride)
	{
		float distance = imported.Distance > 0f ? imported.Distance : CameraDistance;
		float pitch = imported.PitchDegrees > 0f ? imported.PitchDegrees : CameraPitchDegrees;
		float yaw = float.IsNaN(imported.YawDegrees) ? CameraYawDegrees : imported.YawDegrees;
		// 镜头包给的是「每秒速率」（策划友好单位），镜头设置要的是「平滑时间（秒）」。
		// 在边界上换算一次：smoothTime = 1 / rate。rate <= 0 属于「表里没给」，用本资源默认。
		// 注意：旧实现把 rate 直接当指数收敛速率喂给相机，而 Excel 里填的 0.14/0.10/0.18
		// 是「插值系数」语义 → 60fps 下每帧只收敛 0.2%，相机几乎不动。本次换算一并修掉。
		float followSmoothTime = imported.FollowLerp > 0f
			? Game.Core.Camera.CameraFeel.SmoothTimeFromRate(imported.FollowLerp, CameraFollowSmoothTime)
			: CameraFollowSmoothTime;
		float ortho = orthoHeightOverride > 0f ? orthoHeightOverride : CameraOrthoHeight;

		// 前瞻同样「表优先，资源保底」。注意 0 是合法值（= 完全不偏移），
		// 所以判据是「>= 0」而不是「> 0」—— 否则策划把表填成 0 关掉前瞻会被忽略。
		float lookAheadRatio = imported.LookAheadRatio >= 0f ? imported.LookAheadRatio : CameraLookAheadRatio;
		float lookAheadMax = imported.LookAheadMaxMeters >= 0f
			? imported.LookAheadMaxMeters
			: CameraLookAheadMaxMeters;

		return new CameraRigSettings(
			distance,
			pitch,
			yaw,
			followSmoothTime,
			ortho,
			lookAheadRatio,
			lookAheadMax,
			CameraFollowHeight,
			CameraNearPlaneMeters,
			CameraFarPlaneMeters,
			CameraBoundsEnabled,
			CameraBoundsMin,
			CameraBoundsMax,
			CameraBoundsPadding,
			CameraLookAheadSmoothTime,
			CameraLookAheadDeadZoneRatio,
			CameraLookAheadMaxSpeed);
	}

	/// <summary>
	/// 组装震屏的纯函数参数包（交给 <c>Game.Core.Feedback.ScreenShakeStyles.TraumaFor</c>）。
	/// <para>本方法只做字段搬运，不做任何默认值兜底 —— 无效配置由纯函数统一退化，规则只有一份。</para>
	/// </summary>
	public Game.Core.Feedback.ScreenShakeTuning BuildScreenShakeTuning()
		=> new Game.Core.Feedback.ScreenShakeTuning(
			ScreenShakeReferenceDamage,
			ScreenShakeMinScale,
			ScreenShakeMaxScale,
			ScreenShakeCritScale,
			ScreenShakeTraumaPerHit);

	/// <summary>
	/// 组装完整的震屏预设（交给 <c>Game.Host.ScreenShakeState</c> 构造）。
	/// <para>含衰减、指数、上限、抖动与频率 —— 这些只在运行期状态里用，不进纯函数参数包。</para>
	/// </summary>
	public ScreenShakePreset BuildScreenShakePreset()
		=> new ScreenShakePreset(
			ScreenShakeReferenceDamage,
			ScreenShakeMinScale,
			ScreenShakeMaxScale,
			ScreenShakeCritScale,
			ScreenShakeTraumaPerHit,
			ScreenShakeTraumaDecayPerSecond,
			ScreenShakeTraumaExponent,
			ScreenShakeMaxAmplitudeMeters,
			ScreenShakeAmplitudeJitter,
			ScreenShakeFrequencyHz);

	/// <summary>
	/// 用系统预设（<c>config/system_presets.json</c>）覆盖震屏表现参数。
	/// <para>
	/// <b>优先级</b>：系统预设 &gt; <c>.tres</c> &gt; 代码兜底默认值。因此本方法必须在
	/// <see cref="BuildScreenShakeTuning"/> / <see cref="BuildScreenShakePreset"/> 取快照<b>之前</b>调用，
	/// 否则覆盖不生效。
	/// </para>
	/// </summary>
	/// <param name="preset">已解析好的震屏预设。</param>
	public void ApplySystemPresets(in ScreenShakePreset preset)
	{
		ScreenShakeReferenceDamage = preset.ReferenceDamage;
		ScreenShakeMinScale = preset.MinScale;
		ScreenShakeMaxScale = preset.MaxScale;
		ScreenShakeCritScale = preset.CritScale;
		ScreenShakeTraumaPerHit = preset.TraumaPerHit;
		ScreenShakeTraumaDecayPerSecond = preset.TraumaDecayPerSecond;
		ScreenShakeTraumaExponent = preset.TraumaExponent;
		ScreenShakeMaxAmplitudeMeters = preset.MaxAmplitudeMeters;
		ScreenShakeAmplitudeJitter = preset.AmplitudeJitter;
		ScreenShakeFrequencyHz = preset.FrequencyHz;
	}

	/// <summary>
	/// 按 <see cref="PaletteSlot"/> 取保底配色档位（0..5 循环；越界回落到档位 0）。
	/// <para>为什么循环而不是夹取：外观包多给几种配色时，档位号可以随意大，不会因为越界变成透明。</para>
	/// </summary>
	/// <param name="paletteSlot">配色档位号（负数 = 默认档位 0）。</param>
	public Color PaletteColor(int paletteSlot)
	{
		int slot = paletteSlot < 0 ? 0 : paletteSlot % PaletteSlotCount;
		return slot switch
		{
			1 => Palette1,
			2 => Palette2,
			3 => Palette3,
			4 => Palette4,
			5 => Palette5,
			_ => Palette0,
		};
	}

	/// <summary>
	/// 参数自检：把「配置错」在 <c>_Ready</c> 当场变成一条明确的中文错误，
	/// 而不是让它变成运行几百帧后的一次除零 / 相机钻到地下 / 准星看不见。
	/// </summary>
	public void Validate()
	{
		if (CameraDistance <= 0f)
		{
			throw new System.InvalidOperationException(
				string.Concat(nameof(GameViewOptions), ".", nameof(CameraDistance), " 必须大于 0。"));
		}
		if (CameraPitchDegrees <= 0f || CameraPitchDegrees > AngleLimitDegrees)
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraPitchDegrees), " 必须在 (0, ",
				AngleLimitDegrees.ToString(System.Globalization.CultureInfo.InvariantCulture), "] 度之间。"));
		}
		if (CameraFollowSmoothTime < 0f || float.IsNaN(CameraFollowSmoothTime))
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraFollowSmoothTime), " 不能为负（0 = 硬锁）。"));
		}
		if (CameraLookAheadSmoothTime < 0f || float.IsNaN(CameraLookAheadSmoothTime))
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraLookAheadSmoothTime), " 不能为负（0 = 硬锁）。"));
		}
		if (CameraLookAheadDeadZoneRatio < 0f || CameraLookAheadDeadZoneRatio >= 1f
			|| float.IsNaN(CameraLookAheadDeadZoneRatio))
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraLookAheadDeadZoneRatio),
				" 必须在 [0, 1) 之间（1 会让偏移永远为 0）。"));
		}
		if (CameraLookAheadRatio < 0f || float.IsNaN(CameraLookAheadRatio))
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraLookAheadRatio), " 不能为负。"));
		}
		if (CameraLookAheadMaxMeters < 0f || float.IsNaN(CameraLookAheadMaxMeters))
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CameraLookAheadMaxMeters), " 不能为负。"));
		}
		if (CameraOrthoHeight <= 0f)
		{
			throw new System.InvalidOperationException(
				string.Concat(nameof(GameViewOptions), ".", nameof(CameraOrthoHeight), " 必须大于 0。"));
		}
		if (ActorBodyRadius <= 0f || ActorBodyHeight <= 0f)
		{
			throw new System.InvalidOperationException(
				string.Concat(nameof(GameViewOptions), " 的角色白模尺寸必须大于 0。"));
		}
		if (CrosshairSegments < MinCrosshairSegments)
		{
			throw new System.InvalidOperationException(string.Concat(
				nameof(GameViewOptions), ".", nameof(CrosshairSegments), " 至少为 ",
				MinCrosshairSegments.ToString(System.Globalization.CultureInfo.InvariantCulture), "。"));
		}
		if (CameraBoundsEnabled && (CameraBoundsMax.X <= CameraBoundsMin.X || CameraBoundsMax.Y <= CameraBoundsMin.Y))
		{
			throw new System.InvalidOperationException(
				string.Concat(nameof(GameViewOptions), " 的相机边界为空：Max 必须大于 Min。"));
		}
	}

	// =========================================================================
	// 结构性常量与默认值（集中一处，便于 Excel 落地后统一替换）
	// =========================================================================

	/// <summary>配色档位数量（与 <see cref="PaletteColor"/> 的表长一致）。</summary>
	public const int PaletteSlotCount = 6; // arch-ok: 结构性常量（配色表长），不是玩法数值

	/// <summary>角度上下限（度）。</summary>
	private const float AngleLimitDegrees = 90f; // arch-ok: 角度定义域（数学常量）

	/// <summary>准星环最小分段数（再少就不是圆了）。</summary>
	private const int MinCrosshairSegments = 3; // arch-ok: 几何下限（三角形才成环）

	/// <summary>相机水平距离默认值（米）。</summary>
	public const float CameraDistanceDefault = 18f; // arch-ok: 表现参数默认值，由 .tres / 镜头包覆盖

	/// <summary>相机俯仰默认值（度）。</summary>
	public const float CameraPitchDegreesDefault = 60f; // arch-ok: 表现参数默认值，由 .tres / 镜头包覆盖

	/// <summary>相机偏航默认值（度）。</summary>
	public const float CameraYawDegreesDefault = 0f;

	/// <summary>相机跟随平滑时间默认值（秒）。0.12s ≈ ω=16.7，约 0.3 秒到位，滑动感明显但不拖泥带水。</summary>
	public const float CameraFollowSmoothTimeDefault = 0.12f; // arch-ok: 表现参数默认值，由 .tres / 镜头包覆盖

	/// <summary>
	/// 瞄准偏移平滑时间默认值（秒）。刻意取跟随的 2 倍：偏移滞后于鼠标，「顺手」而不晕。
	/// </summary>
	public const float CameraLookAheadSmoothTimeDefault = 0.25f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>瞄准偏移死区默认值：屏幕中央 45% 的矩形内相机完全不动，抵掉手抖与近处瞄准。</summary>
	public const float CameraLookAheadDeadZoneRatioDefault = 0.45f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>正交可见高度默认值（米）。</summary>
	public const float CameraOrthoHeightDefault = 14f; // arch-ok: 表现参数默认值，由 .tres / 镜头包覆盖

	/// <summary>前瞻比例默认值。</summary>
	public const float CameraLookAheadRatioDefault = 0.18f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>前瞻最大位移默认值（米）。</summary>
	public const float CameraLookAheadMaxMetersDefault = 1.6f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	public const float CameraLookAheadMaxSpeedDefault = 4.8f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>近裁剪面默认值（米）。</summary>
	public const float CameraNearPlaneMetersDefault = 0.1f; // arch-ok: 相机参数默认值，由 .tres 覆盖

	/// <summary>远裁剪面默认值（米）。</summary>
	public const float CameraFarPlaneMetersDefault = 400f; // arch-ok: 相机参数默认值，由 .tres 覆盖

	/// <summary>角色身体高度默认值（米）。</summary>
	public const float ActorBodyHeightDefault = 1.1f; // arch-ok: 表现参数默认值，由 .tres / 外观包覆盖

	/// <summary>角色身体半径默认值（米）。</summary>
	public const float ActorBodyRadiusDefault = 0.35f; // arch-ok: 表现参数默认值，由 .tres / 外观包覆盖

	/// <summary>角色贴地间隙默认值（米）。</summary>
	public const float ActorGroundOffsetDefault = 0f;

	/// <summary>朝向指示长度比例默认值。</summary>
	public const float ActorNoseRatioDefault = 0.8f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>朝向指示粗细比例默认值。</summary>
	public const float ActorNoseThicknessRatioDefault = 0.45f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>子弹占位箭头半宽默认值（米）。</summary>
	public const float ProjectileArrowRadiusDefault = 0.14f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>子弹占位箭头高度默认值（米）。</summary>
	public const float ProjectileArrowHeightDefault = 0.14f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>子弹销毁特效小球初始半径默认值（米）。</summary>
	public const float ProjectileDespawnFxRadiusDefault = 0.18f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>子弹销毁特效总时长默认值（秒）。</summary>
	public const float ProjectileDespawnFxDurationSecondsDefault = 0.15f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>子弹销毁特效实例池大小默认值。</summary>
	public const int ProjectileDespawnFxPoolSizeDefault = 8; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>角色自发光默认值。</summary>
	public const float ActorEmissionEnergyDefault = 0.25f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>角色粗糙度默认值。</summary>
	public const float ActorRoughnessDefault = 0.6f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>「在走」判定的速度阈值默认值（米/秒；只吃掉静止时的数值噪声）。</summary>
	public const float AnimWalkSpeedThresholdDefault = 0.05f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>「在跑」判定的速度阈值默认值（米/秒；低于它按 Walk 播）。</summary>
	public const float AnimRunSpeedThresholdDefault = 2.0f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>状态切换交叉淡入时长默认值（秒；0 = 硬切）。</summary>
	public const float AnimBlendSecondsDefault = 0.12f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>配色档位 0 默认值（玩具红）。</summary>
	public static readonly Color DefaultPalette0 = new Color(0.95f, 0.29f, 0.31f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>配色档位 1 默认值（玩具蓝）。</summary>
	public static readonly Color DefaultPalette1 = new Color(0.29f, 0.6f, 0.97f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>配色档位 2 默认值（玩具绿）。</summary>
	public static readonly Color DefaultPalette2 = new Color(0.44f, 0.83f, 0.4f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>配色档位 3 默认值（糖橙）。</summary>
	public static readonly Color DefaultPalette3 = new Color(1f, 0.6f, 0.2f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>配色档位 4 默认值（葡萄紫）。</summary>
	public static readonly Color DefaultPalette4 = new Color(0.66f, 0.4f, 0.96f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>配色档位 5 默认值（柠檬黄）。</summary>
	public static readonly Color DefaultPalette5 = new Color(1f, 0.85f, 0.42f, 1f); // arch-ok: 表现配色默认值，由 .tres / 外观包 ColorHex 覆盖

	/// <summary>准星环半径默认值（米）。</summary>
	public const float CrosshairRadiusDefault = 0.32f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>准星环线宽默认值（米）。</summary>
	public const float CrosshairThicknessDefault = 0.055f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>准星离地高度默认值（米）。</summary>
	public const float CrosshairHeightDefault = 0.03f; // arch-ok: 表现参数默认值（避免 z-fighting），由 .tres 覆盖

	/// <summary>准星分段数默认值。</summary>
	public const int CrosshairSegmentsDefault = 32; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>准星颜色默认值（亮青：与玩具配色互补，任何地面上都醒目）。</summary>
	public static readonly Color DefaultCrosshairColor = new Color(0.35f, 0.98f, 1f, 1f); // arch-ok: 表现配色默认值，由 .tres 覆盖

	/// <summary>准星自发光默认值。</summary>
	public const float CrosshairEmissionEnergyDefault = 1.4f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>准星显示平滑默认值（每秒）。</summary>
	public const float CrosshairFollowLerpDefault = 32f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>瞄准平面高度默认值（米，角色胸口附近）。</summary>
	public const float AimPlaneHeightDefault = 0.6f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>瞄准射线最大距离默认值（米）。</summary>
	public const float AimRayMaxDistanceDefault = 200f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>瞄准最小距离默认值（米）。</summary>
	public const float AimMinDistanceMetersDefault = 0.15f; // arch-ok: 表现参数默认值，由 .tres 覆盖

	/// <summary>朝向退化阈值默认值（米）。</summary>
	public const float AimDirectionEpsilonDefault = 0.001f; // arch-ok: 浮点安全阈值（不是玩法数值）

	/// <summary>HUD 图层默认层号。</summary>
	public const int HudCanvasLayerDefault = 10; // arch-ok: 结构性常量（图层顺序），由 .tres 覆盖

	/// <summary>伤害飘字基准伤害默认值。</summary>
	public const float DamageNumberReferenceDamageDefault = 20f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字字号下限默认值。</summary>
	public const float DamageNumberMinScaleDefault = 0.5f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字字号上限默认值。</summary>
	public const float DamageNumberMaxScaleDefault = 10f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字暴击叠乘默认值。</summary>
	public const float DamageNumberCritScaleDefault = 1.5f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字幸运叠乘默认值。</summary>
	public const float DamageNumberLuckyScaleDefault = 1.35f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字字号默认值（字体像素）。96 × 0.007 = 0.672m 基准字高。</summary>
	public const int DamageNumberFontSizeDefault = 96; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字像素尺寸默认值（米/字体像素）。</summary>
	public const float DamageNumberPixelSizeDefault = 0.007f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字描边宽度默认值（字体像素）。</summary>
	public const int DamageNumberOutlineSizeDefault = 20; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字生命周期默认值（秒）。</summary>
	public const float DamageNumberLifetimeDefault = 0.9f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字上飘距离默认值（米）。</summary>
	public const float DamageNumberRiseMetersDefault = 1.6f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字随机滚转角默认值（度）。</summary>
	public const float DamageNumberRandomRollDegreesDefault = 10f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字随机水平偏移默认值（米）。</summary>
	public const float DamageNumberRandomOffsetMetersDefault = 0.18f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字头顶抬升默认值（米）。</summary>
	public const float DamageNumberHeadOffsetMetersDefault = 0.35f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>飘字对象池容量默认值。</summary>
	public const int DamageNumberPoolSizeDefault = 32; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>伤害飘字水平漂移距离默认值（米）。</summary>
	public const float DamageNumberDriftMetersDefault = 0.45f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击图标高度相对字高的比例默认值。</summary>
	public const float DamageNumberCritIconHeightRatioDefault = 0.75f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>暴击图标间距相对字高的比例默认值。</summary>
	public const float DamageNumberCritIconGapRatioDefault = 0.06f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>确定性扇形错位半径默认值。</summary>
	public const float DamageNumberStaggerMetersDefault = 0.45f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>震屏基准伤害默认值（与伤害飘字同口径；单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeReferenceDamageDefault = Game.Core.Feedback.SystemPresetDefaults.ReferenceDamage; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏幅度档位下限默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeMinScaleDefault = Game.Core.Feedback.SystemPresetDefaults.MinScale; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏幅度档位上限默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeMaxScaleDefault = Game.Core.Feedback.SystemPresetDefaults.MaxScale; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏暴击叠乘默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeCritScaleDefault = Game.Core.Feedback.SystemPresetDefaults.CritScale; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏单次命中 trauma 累积默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeTraumaPerHitDefault = Game.Core.Feedback.SystemPresetDefaults.TraumaPerHit; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏 trauma 每秒衰减默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeTraumaDecayPerSecondDefault = Game.Core.Feedback.SystemPresetDefaults.TraumaDecayPerSecond; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏 trauma 指数默认值（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeTraumaExponentDefault = Game.Core.Feedback.SystemPresetDefaults.TraumaExponent; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏绝对上限默认值（米）：伤害再高也不会超过它（单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeMaxAmplitudeMetersDefault = Game.Core.Feedback.SystemPresetDefaults.MaxAmplitudeMeters; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏幅度随机抖动默认值（0..1；单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeAmplitudeJitterDefault = Game.Core.Feedback.SystemPresetDefaults.AmplitudeJitter; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>震屏频率默认值（Hz；单一真源 = <see cref="SystemPresetDefaults"/>）。</summary>
	public const float ScreenShakeFrequencyHzDefault = Game.Core.Feedback.SystemPresetDefaults.FrequencyHz; // arch-ok: 表现参数默认值，可被 .tres / 系统预设覆盖

	/// <summary>幸运闪屏峰值不透明度默认值。</summary>
	public const float ScreenFlashMaxAlphaDefault = 0.35f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运闪屏衰减时长默认值（秒）。</summary>
	public const float ScreenFlashDurationSecondsDefault = 0.16f; // arch-ok: 表现参数默认值，可被 .tres 覆盖

	/// <summary>幸运闪屏图层默认层号（高于 HUD=10，低于调试面板）。</summary>
	public const int ScreenFlashCanvasLayerDefault = 11; // arch-ok: 结构性常量（图层顺序），可被 .tres 覆盖
}

/// <summary>
/// 角色身体白模的形状（<see cref="Resource"/> 的 <see cref="ExportAttribute"/> 友好枚举）。
/// <para>为什么是枚举而不是各自一个预制体：v1 只有两种占位外观，用一个枚举 + 两个网格生成函数最省；
/// 正式素材接入后由外观包的 <c>ModelPath</c> 接管，本枚举只作为「没有模型时」的保底。</para>
/// </summary>
public enum ActorBodyShape
{
	/// <summary>方块（Toybox 的「积木」感，最适合正交俯视读朝向）。</summary>
	Box = 0,

	/// <summary>胶囊（更适合第三人称，但俯视下更圆润）。</summary>
	Capsule = 1,

	/// <summary>三角棱柱，尖端指向 +X；占位体本身就带朝向。</summary>
	Arrow = 2,

	/// <summary>
	/// 不画任何白模占位：没有模型就什么都不显示，只有存在真实模型时才可见。
	/// <para>副作用：无模型 = 隐身。用于「纯表现产物」（如命中特效）不该被三角棱柱占位的场合。</para>
	/// </summary>
	None = 3,
}

/// <summary>
/// 镜头包 → 镜头设置的**纯值中转**（不引用 <c>Game.Data</c>，由 Lead 在 <c>CharacterSession</c> 里填充）。
/// <para>
/// 与 <c>Game.Data.CharacterCameraPack</c> 的对应关系：<see cref="Distance"/> ← <c>Distance</c>、
/// <see cref="PitchDegrees"/> ← <c>PitchDeg</c>、<see cref="YawDegrees"/> ← <c>YawDeg</c>、
/// <see cref="FollowLerp"/> ← <c>FollowRatePerSecond</c>、<see cref="CursorScreenHeightRatio"/> ←
/// <c>CursorScreenHeightRatio</c>、<see cref="LookAheadRatio"/> ← <c>LookAheadRatio</c>、
/// <see cref="LookAheadMaxMeters"/> ← <c>LookAheadMaxMeters</c>。
/// 表没给的项留 <c>NaN</c> 或负数，表示「用本资源默认」。
/// </para>
/// <para>
/// <b>为什么要这层中转</b>：<c>scripts/host/view/**</c> 不认识 <c>Game.Data</c>（保持视图层可裸测、
/// 不把 Excel 结构渗进渲染代码）；Lead 在装配期把数据行读成这个 struct，视图层只认它。
/// </para>
/// </summary>
public readonly struct CameraPackSettings
{
	/// <summary>镜头距离（米）；&lt;= 0 表示表里没给。</summary>
	public readonly float Distance;

	/// <summary>俯仰角（度）；&lt;= 0 表示表里没给。</summary>
	public readonly float PitchDegrees;

	/// <summary>偏航角（度）；<c>NaN</c> 表示表里没给。</summary>
	public readonly float YawDegrees;

	/// <summary>
	/// 跟随<u>每秒收敛速率</u>；&lt;= 0 表示表里没给。
	/// <para>
	/// 名字里的 <c>Lerp</c> 是历史包袱（Excel 旧列叫 FollowLerp），语义其实是「每秒」。
	/// 它会在 <see cref="GameViewOptions.BuildCameraSettings"/> 里换算成相机的平滑时间（<c>1 / rate</c>），
	/// 本 struct 自己不做换算 —— 它只是数据中转。
	/// </para>
	/// </summary>
	public readonly float FollowLerp;

	/// <summary>光标屏幕高度比例（0..1，镜头包自带；本类实现不消费，留给 Lead 决定是否用于准星）。</summary>
	public readonly float CursorScreenHeightRatio;

	/// <summary>前瞻比例（镜头包自带，0 = 不偏移）；负数表示表里没给，用本资源默认。</summary>
	public readonly float LookAheadRatio;

	/// <summary>前瞻最大位移（米，0 = 不封顶）；负数表示表里没给，用本资源默认。</summary>
	public readonly float LookAheadMaxMeters;

	/// <summary>构造镜头包中转值。</summary>
	/// <param name="distance">相机距离（米）。</param>
	/// <param name="pitchDegrees">俯仰角（度）。</param>
	/// <param name="yawDegrees">偏航角（度）。</param>
	/// <param name="followLerp">跟随每秒速率（&lt;= 0 = 表里没给）。</param>
	/// <param name="cursorScreenHeightRatio">光标屏幕高度比例。</param>
	/// <param name="lookAheadRatio">前瞻比例（&lt; 0 = 表里没给）。</param>
	/// <param name="lookAheadMaxMeters">前瞻封顶（米，&lt; 0 = 表里没给）。</param>
	public CameraPackSettings(
		float distance,
		float pitchDegrees,
		float yawDegrees,
		float followLerp,
		float cursorScreenHeightRatio,
		float lookAheadRatio = -1f,
		float lookAheadMaxMeters = -1f)
	{
		Distance = distance;
		PitchDegrees = pitchDegrees;
		YawDegrees = yawDegrees;
		FollowLerp = followLerp;
		CursorScreenHeightRatio = cursorScreenHeightRatio;
		LookAheadRatio = lookAheadRatio;
		LookAheadMaxMeters = lookAheadMaxMeters;
	}

	/// <summary>「表里什么都没给」的空值：全部用默认机身。</summary>
	public static CameraPackSettings Empty => new(float.NaN, float.NaN, float.NaN, -1f, 0f, -1f, -1f);
}

/// <summary>
/// 相机机身的**纯值设置**（<c>TopDownCameraRig</c> 的唯一输入，可由 <see cref="GameViewOptions"/> 派生，
/// 也可在测试里直接构造）。不引用任何引擎之外的层。
/// </summary>
public readonly struct CameraRigSettings
{
	/// <summary>相机到聚焦点的水平距离（米）。</summary>
	public readonly float Distance;

	/// <summary>俯仰角（度，10..90）。</summary>
	public readonly float PitchDegrees;

	/// <summary>偏航角（度）。</summary>
	public readonly float YawDegrees;

	/// <summary>
	/// 跟随平滑时间（秒，0 = 硬锁）。
	/// <para>
	/// 语义是<u>临界阻尼弹簧的时间尺度</u>（ω = 2 / T），不是「每秒速率」。
	/// 名字里的 <c>SmoothTime</c> 就是 Unity <c>SmoothDamp</c> 的同名参数含义，便于美术/策划对齐。
	/// </para>
	/// </summary>
	public readonly float FollowSmoothTime;

	/// <summary>瞄准偏移的平滑时间（秒，0 = 硬锁），与 <see cref="FollowSmoothTime"/> 独立。</summary>
	public readonly float LookAheadSmoothTime;

	/// <summary>瞄准偏移死区（0..1，相对满偏比例；0 = 无死区）。</summary>
	public readonly float LookAheadDeadZoneRatio;

	/// <summary>正交可见高度（米）。</summary>
	public readonly float OrthoHeight;

	/// <summary>前瞻比例（0 = 不前移）。</summary>
	public readonly float LookAheadRatio;

	/// <summary>前瞻最大位移（米）。</summary>
	public readonly float LookAheadMaxMeters;

	/// <summary>瞄准偏移的最大平移速度（米/秒）；&lt;= 0 表示不限速。</summary>
	public readonly float LookAheadMaxSpeed;

	/// <summary>是否跟随 Y。</summary>
	public readonly bool FollowHeight;

	/// <summary>近裁剪面（米）。</summary>
	public readonly float NearMeters;

	/// <summary>远裁剪面（米）。</summary>
	public readonly float FarMeters;

	/// <summary>是否启用跟随边界。</summary>
	public readonly bool BoundsEnabled;

	/// <summary>边界最小角（X/Z）。</summary>
	public readonly Vector2 BoundsMin;

	/// <summary>边界最大角（X/Z）。</summary>
	public readonly Vector2 BoundsMax;

	/// <summary>边界内缩（米）。</summary>
	public readonly float BoundsPadding;

	/// <summary>构造镜头设置。</summary>
	public CameraRigSettings(
		float distance,
		float pitchDegrees,
		float yawDegrees,
		float followLerp,
		float orthoHeight,
		float lookAheadRatio,
		float lookAheadMaxMeters,
		bool followHeight,
		float nearMeters,
		float farMeters,
		bool boundsEnabled,
		Vector2 boundsMin,
		Vector2 boundsMax,
		float boundsPadding,
		float lookAheadSmoothTime = float.NaN,
		float lookAheadDeadZoneRatio = 0f,
		float lookAheadMaxSpeed = 0f)
	{
		Distance = distance;
		PitchDegrees = pitchDegrees;
		YawDegrees = yawDegrees;
		// 参数名保持 followLerp（历史调用点按位置传参，Lead 的 CharacterSession 与
		// tests/Camera/CameraRigTests.cs 都依赖这个位置/名字）；含义已变为「平滑时间（秒）」。
		FollowSmoothTime = followLerp;
		OrthoHeight = orthoHeight;
		LookAheadRatio = lookAheadRatio;
		LookAheadMaxMeters = lookAheadMaxMeters;
		FollowHeight = followHeight;
		NearMeters = nearMeters;
		FarMeters = farMeters;
		BoundsEnabled = boundsEnabled;
		BoundsMin = boundsMin;
		BoundsMax = boundsMax;
		BoundsPadding = boundsPadding;
		LookAheadSmoothTime = lookAheadSmoothTime > 0f ? lookAheadSmoothTime : followLerp;
		LookAheadDeadZoneRatio = lookAheadDeadZoneRatio;
		LookAheadMaxSpeed = lookAheadMaxSpeed > 0f ? lookAheadMaxSpeed : 0f;
	}

	/// <summary>用 <see cref="GameViewOptions"/> 的默认机身构造（等同「表里没给镜头包」）。</summary>
	/// <param name="options">表现层参数。</param>
	public static CameraRigSettings FromOptions(GameViewOptions options)
	{
		return options.BuildCameraSettings(CameraPackSettings.Empty, 0f);
	}

	/// <summary>
	/// 换一套跟随边界（只改边界，其余字段照抄）。纯值 struct 因此返回新实例。
	/// <para>
	/// <b>为什么必须给不可变 struct 提供这个</b>：<c>TopDownCameraRig.SetBounds</c> 要能在运行期
	/// 换房间时调整边界，而 <c>readonly struct</c> 的字段不能直接赋值——没有这个方法，
	/// 调用方就只能手工把 14 个字段再抄一遍，一改字段就漏。
	/// </para>
	/// </summary>
	/// <param name="minXZ">最小角（X/Z）。</param>
	/// <param name="maxXZ">最大角（X/Z）。</param>
	/// <param name="enabled">是否启用。</param>
	/// <returns>换过边界的设置副本。</returns>
	public CameraRigSettings WithBounds(Vector2 minXZ, Vector2 maxXZ, bool enabled)
	{
		return new CameraRigSettings(
			Distance, PitchDegrees, YawDegrees, FollowSmoothTime, OrthoHeight,
			LookAheadRatio, LookAheadMaxMeters, FollowHeight, NearMeters, FarMeters,
			enabled, minXZ, maxXZ, BoundsPadding, LookAheadSmoothTime, LookAheadDeadZoneRatio, LookAheadMaxSpeed);
	}
}

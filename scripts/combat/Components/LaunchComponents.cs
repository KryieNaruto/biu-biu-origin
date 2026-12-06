using System.Runtime.CompilerServices;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

// 战斗域「弹道运动」组件（ARCHITECTURE §26.2.4 (e)）。
// MuzzleLaunch 已删除：Weapons/Projectiles 表没有枪口列，也没有任何运行期读取方；
// 枪口不再是实体状态，「有枪」由 Capability.Firers 单独表达。

/// <summary>
/// 子弹命中历史（定长 8）。<b>为什么不能用数组/List</b>：ECS 组件必须非托管且定长；
/// 用 <see cref="InlineArrayAttribute"/> 把 8 个 <see cref="Entity"/> 内联进结构体，零分配、随组件复制。
/// </summary>
[InlineArray(8)]
public struct EntityHitHistory
{
	private Entity _element0;
}

/// <summary>
/// <b>弹道运动学</b>：速度 / 射程 / 已飞距离。**运动的唯一真源**。
/// <para>
/// <b>为什么运动学要独立成一个组件</b>：此前的 <c>ProjectileState</c> 同时装"我是哪份契约、谁打的、
/// 伤害多少"与"飞多快、转多少度"。前者在铸造时定一次、之后只读；后者每固定步都被推进系统重写。
/// 两拨字段的写入方不同、频率不同，挤在一行数据里就必然出现「推进系统每帧覆盖伤害字段」这类事故。
/// 拆开后推进系统只碰本组件，伤害系统只碰 <see cref="DamageProfile"/>，互不越界。
/// </para>
/// <para>
/// <b>运动参数在发射瞬间定一次</b>：契约里的 <c>rand:</c> 类规则值若每步重算，弹道会逐帧漂移
/// （"速度"变成了随机的噪声）。所以本组件是**发射瞬间的快照**，之后只累加 <see cref="Traveled"/> / <see cref="Age"/>。
/// </para>
/// <para>唯一运行期写入方：<c>ProjectileMotionSystem</c>。</para>
/// </summary>
public struct ProjectileMotion
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>运动模式（Straight / Wave / Boomerang / Orbit / Spiral / Anchor）。</summary>
	public ProjectileMotionKind Mode;

	/// <summary>发射瞬间的基准速率（米/秒）。所有模式围着它做加减。</summary>
	public float BaseSpeed;

	/// <summary>射程上限（米；&lt;= 0 = 只看寿命、不看射程）。</summary>
	public float RangeMeters;

	/// <summary>已飞距离（米；由推进系统累加）。</summary>
	public float Traveled;

	/// <summary>发射瞬间的朝向（单位向量；Wave / Orbit / Spiral / Boomerang 的「原始轴」）。</summary>
	public NVector3 LaunchDirection;

	/// <summary>已飞行时长（秒；Wave / Spiral 的相位、Anchor 的淡出用它）。</summary>
	public float Age;

	/// <summary>
	/// 本帧积分前的上一帧位置（世界坐标）。
	/// <para>
	/// <b>写入方有两处</b>：
	/// </para>
	/// <list type="number">
	/// <item><b>铸造方</b>（<c>FireProjectileSkill</c> / <c>ContentSpawner</c> / <c>SpawnDirectorSystem</c>）
	///       在出生时写一次 = 出生点；</item>
	/// <item><c>ProjectileMotionSystem</c> 在每步积分前写，供命中判定做扫掠（CCD），
	///       防止高速子弹一帧跨过目标造成穿隧。</item>
	/// </list>
	/// <para>
	/// <b>为什么默认值不能用</b>：<c>(0,0,0)</c> 是合法的世界坐标，与"未配置"无法区分。
	/// 若铸造方不显式写出生点，命中检测在首帧（推进系统还没写过）会把默认原点当成起点，
	/// 凭空扫掠出一条「世界原点 → 枪口」的幽灵线段，打中站在这条线上的目标。
	/// </para>
	/// </summary>
	public NVector3 PreviousPosition;

	/// <summary>
	/// 最近一次命中的目标（槽位号 + 世代号）；**兼容读数**，供调试/表现查看"最后打了谁"。
	/// <para>
	/// <b>去重与弹射排除已改为命中历史</b>（<see cref="ProjectileHitHistory"/>）：
	/// 只记「最近一个」时子弹沿轨迹前进尚可，但**弹射会掉头**——A→B 之后 A 仍有资格被重新选中，
	/// 子弹会弹回 A。历史才能表达"已经打过哪些"。
	/// </para>
	/// <para>
	/// ★ <b>必须显式初始化</b>（<see cref="ContentSpawner"/> / <see cref="Game.Skill.FireProjectileSkill"/>
	/// 两处铸造点都写 <c>LastHitTarget = Entity.None</c>）：ECS 组件的隐式默认值是
	/// <c>default(Entity)</c>，其 <c>Index == 0</c> 与"真实实体 0 号槽"无法区分，
	/// 会让"从没打过"被判成"打过 0 号目标"（红线 15 的同一形状）。
	/// </para>
	/// </summary>
	public Entity LastHitTarget;

	/// <summary>
	/// 本条子弹已经命中过的目标（环形记录，最多 8 个）。
	/// <para>
	/// <b>为什么不能只记「最近一个」</b>：无弹射时子弹沿轨迹前进，同一目标的重叠只发生在连续帧；
	/// 但**弹射会掉头**——只记最近一个时，A→B 之后 A 仍有资格被选中，子弹会弹回 A。
	/// 历史是命中去重与弹射选敌的共同依据。
	/// </para>
	/// </summary>
	public EntityHitHistory HitHistory;

	/// <summary>已写入历史的目标数（最多 8；满了之后环形覆盖最旧的）。</summary>
	public int HitHistoryCount;

	/// <summary>下一个历史写入位置（0..7 循环）。</summary>
	public int HitHistoryCursor;

	/// <summary>熔炉链深度（顶层 0；子弹再射子弹 +1，防无限递归）。</summary>
	public int ChainDepth;

	/// <summary>
	/// 发射瞬间的穿透配额（还能穿几个目标）；由 <see cref="HitDetectionSystem"/> 命中时递减。
	/// 默认 0 = 无穿透（打中即止）。这是**快照**，不随武器切换改变。
	/// </summary>
	public int PierceLeft;

	/// <summary>
	/// 发射瞬间的弹跳配额（还能弹几次）；由 <see cref="HitDetectionSystem"/> 命中时递减。
	/// 默认 0 = 不弹跳。
	/// </summary>
	public int BounceLeft;

	/// <summary>
	/// 命中系统请求的改向目标（世界空间方向）。
	/// <para>
	/// <b>为什么是请求字段而不是直接改速度</b>：命中发生在 <see cref="HitDetectionSystem"/> 的遍历里，
	/// 速度的唯一写入方是 <c>ProjectileMotionSystem</c>。把"要改向"写成请求，命中系统只置位，
	/// 推进系统在下一步消费并把 <see cref="Velocity"/> 与 <see cref="LaunchDirection"/> 同步改掉 ——
	/// 两个系统不会抢写同一份速度（J1 单一写入者）。
	/// </para>
	/// </summary>
	public NVector3 RedirectDirection;

	/// <summary>是否有待消费的改向请求（<see cref="RedirectDirection"/> 仅在此为 true 时有效）。</summary>
	public bool HasRedirect;
}

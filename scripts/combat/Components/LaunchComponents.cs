using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace Game.Combat;

// 战斗域「发射两件套」组件（ARCHITECTURE §26.2.4 (d)(e)）。
//
// 为什么这两个是一对而不是一个「WeaponRuntime」：
//   MuzzleLaunch 活在**发射者**身上（枪口在哪、散布多大、一次几发），装配期写一次、运行期只读；
//   ProjectileMotion 活在**产物**身上（飞多快、飞多远、怎么转弯），由推进系统每步写。
//   同一个字段永远只属于其中一个实体 —— 这就是「单一写入方」在数据布局上的落点。

/// <summary>
/// <b>枪口发射参数</b>：开火时的出生点、方向、散布。
/// <para>
/// <b>为什么枪口偏移与散布要进组件、而不是在开火系统里现算</b>：现算意味着每把枪的这些数都散落在
/// 开火系统的局部变量里，于是"表里的 <c>SpreadDeg</c> 到底有没有被读"这个问题没有机器可查的答案 ——
/// 这正是一条**死数据列**的成因（规则5 §3.4-C）。收进组件后：装配期写、开火系统只读，
/// 「谁写了它」与「谁读了它」两侧都只有一处。
/// </para>
/// <para>
/// <b>为什么 <see cref="SpreadSeed"/> 要存下来</b>：散布是随机的，而回放 / 确定性要求
/// 「同一个种子跑出同一串子弹」。开火瞬间从 <c>IRandomProvider</c> 取一次种子存进组件，
/// 重放时不依赖"随机源此刻推进到哪一步"。
/// </para>
/// <para>唯一写入方：<c>CapabilityAssembler</c>（装配）。运行期零写入。</para>
/// </summary>
public struct MuzzleLaunch
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>枪口在**朝向坐标系**里的偏移（米）：+Z 前 / +X 右 / +Y 上。零向量 = 枪口就是实体原点。</summary>
	public NVector3 Offset;

	/// <summary>枪口朝向偏移（四元数；<see cref="NQuaternion.Identity"/> = 与实体朝向一致，斜置枪管用）。</summary>
	public NQuaternion RotationOffset;

	/// <summary>散布**全角**（度；0 = 完全精准；开火时在 ±一半 内均匀取样）。</summary>
	public float SpreadDegrees;

	/// <summary>单次发射的弹数（1 = 单发，&gt;1 = 霰弹）。**不允许用 0 表示"不发射"**：不发射 = 没有 <c>Firers</c> 能力位。</summary>
	public int ProjectileCount;

	/// <summary>后坐力（米；施给发射者，具体位移由移动系统按质量换算；0 = 无）。</summary>
	public float Recoil;

	/// <summary>本次发射的随机种子（开火瞬间取一次；回放靠它复现散布）。</summary>
	public uint SpreadSeed;
}

/// <summary>
/// <b>弹道运动学</b>：速度 / 射程 / 重力 / 追踪 / 已飞距离。**运动的唯一真源**。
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
/// <para>
/// <b>写入方按字段划分</b>：命中响应字段（<see cref="PierceLeft"/> / <see cref="PierceSpent"/> /
/// <see cref="BounceLeft"/> / <see cref="ChainLeft"/> / <see cref="Returning"/> / <see cref="LastHitTarget"/>）
/// 由 <c>HitDetectionSystem</c> 写，其余运动学字段由 <c>ProjectileMotionSystem</c> 写。
/// </para>
/// </summary>
public struct ProjectileMotion
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>运动模式（Straight / Homing / Falling / Wave / Boomerang / Orbit / Spiral / Anchor）。</summary>
	public ProjectileMotionKind Mode;

	/// <summary>发射瞬间的基准速率（米/秒）。所有模式围着它做加减。</summary>
	public float BaseSpeed;

	/// <summary>射程上限（米；&lt;= 0 = 只看寿命、不看射程）。</summary>
	public float RangeMeters;

	/// <summary>已飞距离（米；由推进系统累加）。</summary>
	public float Traveled;

	/// <summary>重力加速度大小（米/秒²；仅 <see cref="ProjectileMotionKind.Falling"/> 使用，方向固定 -Y）。</summary>
	public float Gravity;

	/// <summary>追踪转向速率（度/秒；仅 <see cref="ProjectileMotionKind.Homing"/> 使用；0 = 不追踪）。</summary>
	public float HomingTurnDegrees;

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

	/// <summary>剩余穿透次数（命中系统消费后递减；<see cref="Infinite"/> = 无限）。</summary>
	public int PierceLeft;

	/// <summary>
	/// 最近一次命中的目标（槽位号 + 世代号）。
	/// <para>
	/// <b>为什么需要</b>：命中判定逐帧做几何求交，子弹打中目标后会与它重叠若干帧。
	/// 没有去重时穿透子弹会把同一个目标反复打（实测 Pierce=3 累计 35 次），
	/// 而「穿透」的正确语义是**打穿不同目标**。
	/// </para>
	/// <para>
	/// 只记"最近一个"就够：子弹沿轨迹前进，同一目标的重叠一定发生在连续帧里；
	/// 一旦打到别的目标，说明已经穿过去了，不再回头。这样布局固定、零分配，
	/// 不必在组件里塞一张会撑爆 chunk 的表（ECS 组件必须非托管且定长）。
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
	/// 穿透配额是否已经用完。
	/// <para>
	/// <b>为什么单独用一个 bool，而不是让 <see cref="PierceLeft"/> 取负数表示"用完了"</b>：
	/// 这是红线 15 的正面解法。<c>PierceLeft == 0</c> 有**两种完全不同的含义**——
	/// ① 配了 0 穿透（"命中即消耗"，这是合法且最常见的值，必须允许打一次）；
	/// ② 配了 N&gt;0、已命中 N 次后减到 0（真正用完了，必须禁止再打）。
	/// 让同一个整数同时承担两义，就是本轮判据连错三次的根源。
	/// 现在"用完了"这件事由这个 bool 诚实、单独地表达，<see cref="PierceLeft"/> 只管计数。
	/// </para>
	/// </summary>
	public bool PierceSpent;

	/// <summary>剩余弹跳次数（<see cref="Infinite"/> = 无限）。</summary>
	public int BounceLeft;

	/// <summary>熔炉链深度（顶层 0；子弹再射子弹 +1，防无限递归）。</summary>
	public int ChainDepth;

	/// <summary>命中策略（发射瞬间的数据快照；命中响应语义由 <c>HitDetectionSystem</c> 按它分派）。</summary>
	public ProjectileHitPolicy HitPolicy;

	/// <summary>米；<see cref="ProjectileHitPolicy.Bounce"/> 策略搜索下一个目标的半径。</summary>
	public float BounceRadius;

	/// <summary>米；<see cref="ProjectileHitPolicy.Splash"/> / <see cref="ProjectileHitPolicy.Explode"/> / <see cref="ProjectileHitPolicy.Chain"/> 的范围半径。</summary>
	public float AreaRadius;

	/// <summary>× <see cref="DamageProfile.Amount"/>；范围伤害倍率（与 <see cref="AreaRadius"/> 配套）。</summary>
	public float AreaDamageScale;

	/// <summary><see cref="ProjectileHitPolicy.Chain"/> 策略剩余可传递目标数（来自 <see cref="ProjectileContract.MaxChainDepth"/>）。</summary>
	public int ChainLeft;

	/// <summary><see cref="ProjectileHitPolicy.Return"/> 策略：已进入返程。</summary>
	public bool Returning;

	/// <summary>
	/// 发射瞬间的阵营快照（与 <see cref="Game.Core.Ecs.Team"/> 组件同值；子弹飞行途中不改阵营）。
	/// <para>
	/// <b>为什么运动组件里也要存一份</b>：目标敌我判定在命中 / 推进热路径上每步都要做，
	/// 读本字段就不必每步 <c>World.TryGet&lt;Team&gt;</c>；且阵营以发射瞬间为准 ——
	/// 施放者中途被夺舍 / 改阵营，不应影响已经出膛的弹。
	/// </para>
	/// </summary>
	public TeamId Team;

	/// <summary>
	/// 当前锁定的目标（<see cref="Entity.None"/> = 未锁定）。
	/// <para>命中系统写、推进系统在目标失效时清空 / 重选。</para>
	/// <para>
	/// ★ <b>必须由所有铸造点显式写 <c>Entity.None</c></b>：ECS 组件的隐式默认值是
	/// <c>default(Entity)</c>（<c>Index == 0</c>），会与「真实实体 0 号槽」撞值，
	/// 把「从没锁定过」误判成「锁定 0 号目标」（红线 15 的同一形状）。
	/// </para>
	/// </summary>
	public Entity LockedTarget;

	/// <summary>
	/// Bounce 是否已「开张」（首次命中后才置 true）。
	/// <para>
	/// <b>为什么需要这个位</b>：<see cref="ProjectileHitPolicy.Bounce"/> 的正确语义是「先直线飞，
	/// 第一次命中后才进入目标锁跟踪」。若只看 <see cref="LockedTarget"/> 有无，弹射弹从出膛起就会被
	/// 推进系统抢锁追踪，变成一颗追踪弹。未置位时即使没有目标锁，也不允许提前抢锁跟踪。
	/// </para>
	/// <para>写入方：铸造点写 <c>false</c>，<c>HitDetectionSystem.ConsumeHit</c> 在首次命中时写 <c>true</c>。</para>
	/// </summary>
	public bool BounceCommitted;

	/// <summary>
	/// 改向请求：<c>HitDetectionSystem</c> 在命中策略（Return / Bounce）需要折向时置位，
	/// <c>ProjectileMotionSystem</c> 在下一步开头应用并清零。
	/// <para>
	/// <b>为什么不能只改 <see cref="LaunchDirection"/></b>：Straight 模式的初速只在发射瞬间写一次，
	/// 之后速度是"发射时的快照 + 本帧不重算"，只改发射方向并不会让子弹真的折向；
	/// 而 <see cref="Velocity"/> 的唯一写入方是推进系统（J1），命中系统不能直接写速度。
	/// 于是用一个请求位把"我要折向哪"交给速度的合法写入方落地。
	/// </para>
	/// </summary>
	public bool RedirectRequested;

	/// <summary>
	/// 「无限」哨兵（穿透 / 弹跳共用）。**不能用 0**：0 是合法且最常见的取值（命中即消耗）。
	/// </summary>
	public const int Infinite = -1;

	/// <summary>「本算子的形态」是否已经到了必须销毁的程度（用于数据自检；运行期以推进系统的判据为准）。</summary>
	public bool IsExhausted => RangeMeters > 0f && Traveled >= RangeMeters;
}

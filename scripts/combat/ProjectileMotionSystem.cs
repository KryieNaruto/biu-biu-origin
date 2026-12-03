using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace Game.Combat;

/// <summary>
/// <b>弹道推进系统</b>：每固定步长把子弹往前推、递减寿命、到期后写死亡并把"寿终事实"投进
/// <see cref="ProjectileExpireBuffer"/>（由 <see cref="AffixTriggerSystem"/> 消费）。
/// <para>
/// <b>为什么放在 <see cref="UpdateGroup.FixedUpdate"/></b>：弹道是物理感的来源，必须与帧率解耦
/// （60Hz 与 144Hz 下同一颗子弹的飞行轨迹必须一致）。
/// </para>
/// <para>
/// <b>与搬迁前的差别（ARCH §26.5）</b>：旧系统叫 <c>ProjectileAdvanceSystem</c> 并读 <c>ProjectileState</c>
/// （一个把"我是哪份契约、谁打的、伤害多少、飞多快"全塞在一起的组件）；同时在 <c>CharacterSession</c> 里
/// 还有第二个推进系统 <c>ProjectileSystem</c> 抢同一颗子弹 —— 两条管线并存，同一颗子弹被推进两次（速度翻倍）。
/// 现在只有这一条，读三份各司其职的组件：
/// </para>
/// <list type="bullet">
/// <item><see cref="ProjectileMotion"/> —— 怎么飞（唯一运行期写入方就是本系统）；</item>
/// <item><see cref="Lifespan"/> —— 还能活多久（唯一写入方是 <see cref="LifespanSystem"/>，
/// 本系统只读它判断到期，**不自己递减** —— 两个系统抢同一个倒计时正是上一版的坑）；</item>
/// <item><see cref="DamageProfile"/> / <see cref="SpawnTrace"/> —— 谁打的、产出的伤害是多少（只读）。</item>
/// </list>
/// <para>
/// <b>零分配</b>：用 <c>Query.ForEach</c> 的 <c>ISpanAction</c> 接口形态（每 chunk 一次回调，
/// 回调里手写 <c>for</c> 逐实体处理）；寿终事实先写进定长缓冲，派生动作由
/// <see cref="AffixTriggerSystem"/> 在同一个固定步里执行（生成实体内部走 <c>World.Commands</c>，J5）。
/// </para>
/// <para>
/// <b>目标锁与阵亡重选</b>：Bounce 与 Homing 共用同一套锁定（<see cref="UpdateTargetLock"/>）——
/// 锁失效（阵亡 / 无敌 / 销毁 / 换阵营）时在本步扫描里自动在半径内重选；没有备选就清锁、沿当前方向继续，
/// 不追尸体、也不因此立即死亡。移动目标用 <see cref="ProjectileTargeting.AimPoint"/> 加提前量。
/// 两者的差别只在转向速率：Bounce 是即时跟踪（每步把方向指向瞄准点），
/// Homing 受 <see cref="ProjectileMotion.HomingTurnDegrees"/> 限速。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[Module("fire_primary")]
public sealed class ProjectileMotionSystem : SystemBase
{
	private readonly ContentIndex _index;
	private readonly ProjectileExpireBuffer _expires;
	private readonly AreaDamageBuffer _areas;
	private Query _query = null!;

	// Bounce / Homing 的候选目标池：能被打（IncomingDamage）且能判定死活与敌我的东西才是目标。
	// 注意用 IncomingDamage 而不是 Hurtbox：Hurtbox 是所有有判定体积的东西（含子弹自己），
	// 拿它当目标会让子弹互相追。
	private Query _targetQuery = null!;

	// 目标扫描的暂存结果（放在系统字段上，因为 ISpanAction 是按值传递的，结构体副本无法写回）。
	// 一整套扫描参数在 UpdateTargetLock 里逐项赋值，TargetScan 只读它们并把结果写回。
	private NVector3 _scanFrom;
	private TeamId _scanTeam;
	private Entity _scanExclude;
	private Entity _scanLocked;
	private float _scanRadiusSquared;
	private bool _scanLockFound;
	private NVector3 _scanLockPoint;
	private bool _scanBestFound;
	private NVector3 _scanBestPoint;
	private Entity _scanBestTarget;
	private float _scanBestDistanceSquared;

	// 本步的推进/到期计数（诊断用）。
	private float _deltaTime;
	private int _advanced;
	private int _expired;

	/// <summary>遍历执行器（构造期装箱一次，之后每帧复用同一个接口引用）。</summary>
	private readonly ISpanAction<ProjectileMotion, Velocity, Transform3, Lifespan> _pass;

	/// <summary>构造。</summary>
	/// <param name="index">内容表（读契约的到期行为）。</param>
	/// <param name="expires">寿终缓冲（到期事实写进去，由词条触发系统消费）。</param>
	public ProjectileMotionSystem(ContentIndex index, ProjectileExpireBuffer expires)
		: this(index, expires, new AreaDamageBuffer())
	{
	}

	/// <summary>构造：额外注入范围伤害缓冲（到期爆炸的请求写进它，由 <see cref="AreaDamageSystem"/> 消费）。</summary>
	/// <param name="index">内容表（读契约的到期行为）。</param>
	/// <param name="expires">寿终缓冲（到期事实写进去，由词条触发系统消费）。</param>
	/// <param name="areas">范围伤害请求缓冲（必须与 <see cref="AreaDamageSystem"/> 用的是同一个实例）。</param>
	public ProjectileMotionSystem(ContentIndex index, ProjectileExpireBuffer expires, AreaDamageBuffer areas)
	{
		_index = index ?? throw new System.ArgumentNullException(nameof(index));
		_expires = expires ?? throw new System.ArgumentNullException(nameof(expires));
		_areas = areas ?? throw new System.ArgumentNullException(nameof(areas));
		_pass = new Pass(this);
	}

	/// <inheritdoc />
	public override string Name => "ProjectileMotion";

	/// <summary>上一次执行推进过的子弹数。</summary>
	public int AdvancedLastFrame { get; private set; }

	/// <summary>上一次执行里到期的子弹数。</summary>
	public int ExpiredLastFrame { get; private set; }

	/// <summary>累计推进步数（诊断）。</summary>
	public int TotalAdvanced { get; private set; }

	/// <summary>累计到期数（诊断）。</summary>
	public int TotalExpired { get; private set; }

	/// <summary>因寿终缓冲满被丢弃的到期事实数（恒为 0 才是健康的）。</summary>
	public int DroppedPending => _expires.DroppedCount;

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		// Lifespan 是查询的一部分：没有寿命的"运动物件"不该被推进（否则它永远存在）。
		// DeathState 也在查询里：判"已经死了就跳过"必须是**读本 chunk 的列**，
		// 而不是逐实体 World.TryGet —— 后者是每帧、每实体一次字典/原型解析，
		// 稳态零分配的用例会当场抓到它（实测 24 字节/帧/实体）。
		_query = World.Query(new[]
		{
			World.Register<ProjectileMotion>(),
			World.Register<Velocity>(),
			World.Register<Transform3>(),
			World.Register<Lifespan>(),
		});
		// 目标侧四列：受击状态 + 阵营 + 位置 + 死亡状态。四元组超出内核的 3 元泛型重载，走显式组件表。
		// DeathState 进查询是为了让 TargetScan 直接读本 chunk 的列判断尸体，
		// 而不是逐候选 World.TryGet（那是每帧、每候选一次字典/原型解析）。
		_targetQuery = World.Query(new[]
		{
			World.Register<IncomingDamage>(),
			World.Register<Team>(),
			World.Register<Transform3>(),
			World.Register<DeathState>(),
		});
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_deltaTime = deltaTime;
		_advanced = 0;
		_expired = 0;
		_expires.Clear();

		// ★ 执行器**存成接口字段**（构造期装箱一次），而不是每帧 `new Pass(this)` 再传给
		//   `ForEach(in ISpanAction<...>)` —— 后者会让编译器在每帧把那 24 字节的 struct 装箱一次。
		//   稳态零分配用例会当场抓到它（实测 24 字节/帧）。这是 HitDetectionSystem 的同一手法。
		_query.ForEach<ProjectileMotion, Velocity, Transform3, Lifespan>(_pass);

		AdvancedLastFrame = _advanced;
		ExpiredLastFrame = _expired;
		TotalAdvanced += _advanced;
		TotalExpired += _expired;
	}

	/// <summary>遍历执行器：持有指向所属系统的引用，逐 chunk 处理。</summary>
	private readonly struct Pass : ISpanAction<ProjectileMotion, Velocity, Transform3, Lifespan>
	{
		private readonly ProjectileMotionSystem _owner;

		public Pass(ProjectileMotionSystem owner) => _owner = owner;

		public void Execute(
			System.Span<ProjectileMotion> motions,
			System.Span<Velocity> velocities,
			System.Span<Transform3> transforms,
			System.Span<Lifespan> lifespans,
			int count)
		{
			_owner.ProcessChunk(motions, velocities, transforms, lifespans, count);
		}
	}

	private void ProcessChunk(
		System.Span<ProjectileMotion> motions,
		System.Span<Velocity> velocities,
		System.Span<Transform3> transforms,
		System.Span<Lifespan> lifespans,
		int count)
	{
		for (int i = 0; i < count; i++)
		{
			ref ProjectileMotion motion = ref motions[i];
			ref Velocity velocity = ref velocities[i];
			ref Transform3 transform = ref transforms[i];
			ref Lifespan lifespan = ref lifespans[i];

			// 已经死了的不再推进：终态之后它只是一个"等待回收的尸体"，
			// 继续推进会让"到期只计一次"的断言失效，也会让死亡位置漂移（表现层会看到尸体在飞）。
			//
			// ★ 只在**寿命已耗尽**时才查 DeathState（即"本步刚到期"或"已到期"的实体）。
			//   稳态飞行中完全不查 —— 每帧逐实体 World.TryGet 会带来稳定的小额分配，
			//   而"稳态零分配"是内核用例钉住的指标（实测 24 字节/帧/实体）。
			if (lifespan.RemainingSeconds <= 0f
				&& World.TryGet(motion.Owner, out DeathState death) && death.IsDead)
			{
				continue;
			}

			// 目标锁：Bounce 与 Homing 共用同一套「锁定 → 每步校验 → 失效重选 → 提前量瞄准」。
			// 没有锁定目标（或模式不需要）时 hasAim = false，运动模式自行退化为沿当前方向。
			bool hasAim = UpdateTargetLock(ref motion, transform.Position, out NVector3 aimPoint);

			// Bounce 是**即时跟踪**：每步把方向直接指向目标（不受转向速率限制），
			// 因此命中后子弹会一直贴着锁定目标飞，目标移动也不会追丢。
			if (motion.HitPolicy == ProjectileHitPolicy.Bounce && motion.BounceCommitted && hasAim)
			{
				NVector3 toTarget = aimPoint - transform.Position;
				if (toTarget.LengthSquared() > 1e-8f)  // arch-ok: 方向归一化安全阈值（数学常量）
				{
					motion.LaunchDirection = NVector3.Normalize(toTarget);
					motion.RedirectRequested = true;
				}
			}

			// 命中系统请求改向（Bounce / Return）：Velocity 的唯一写入方仍是本系统，
			// 命中系统只写 RedirectRequested + LaunchDirection，这里在积分前把它们落成真正的速度。
			if (motion.RedirectRequested)
			{
				NVector3 redirect = motion.LaunchDirection;
				float redirectLengthSquared = redirect.LengthSquared();
				redirect = redirectLengthSquared > 0f
					? redirect / System.MathF.Sqrt(redirectLengthSquared)
					: NVector3.UnitZ;  // 退化输入（零方向）当成 +Z，与 AdvanceMotion 的兜底一致
				velocity.Linear = redirect * motion.BaseSpeed;
				// 表现层从 Transform3.Rotation 插值朝向：Bounce / Return 改向后子弹模型必须跟着转，
				// 否则会出现"位置折向、模型仍朝旧方向飞"的观感。
				transform.Rotation = LookRotation(in redirect);
				motion.RedirectRequested = false;
			}

			// 契约只在"到期后派生什么"时用得到；推进本身只依赖 ProjectileMotion（发射瞬间定死的快照）。
			ProjectileContract? contract = TryContractOf(in motion, out int contractSlot);

			// 积分前记录上一帧位置：命中判定用它做扫掠（CCD），防止高速子弹一帧跨过目标造成穿隧。
			motion.PreviousPosition = transform.Position;

			// ① 位置积分：位置真值只有 Transform3 一处（ECS.md §4.2）。
			//    hasAim / aimPoint 只对 Homing 有意义（Bounce 的改向已在上面落进 LaunchDirection）。
			AdvanceMotion(ref motion, ref velocity, ref transform, _deltaTime, hasAim, in aimPoint);
			_advanced++;

			// ② 到期判定：**只读** Lifespan（递减归 LifespanSystem，见类注释）。
			bool lifetimeOver = lifespan.RemainingSeconds <= 0f;
			bool rangeOver = motion.RangeMeters > 0f && motion.Traveled >= motion.RangeMeters;
			if (!lifetimeOver && !rangeOver)
			{
				continue;
			}

			// ③ 到期：按契约的词条决定去向（数据驱动，代码里没有 if (kind == 爆炸)）。
			//    Explode 策略在消亡点投递一条范围伤害请求，由 AreaDamageSystem 展开成命中记录。
			//    没有 DamageProfile 就不投递（没有伤害数值的爆炸没有意义），但子弹照样判死。
			if (motion.HitPolicy == ProjectileHitPolicy.Explode
				&& motion.AreaRadius > 0f
				&& World.TryGet(motion.Owner, out DamageProfile profile))
			{
				DamageProfile area = profile;
				area.Amount *= motion.AreaDamageScale;
				TeamId team = World.TryGet(motion.Owner, out Team ownerTeam) ? ownerTeam.Value : TeamId.Neutral;
				Entity shooter = World.TryGet(motion.Owner, out SpawnTrace trace) ? trace.Source : Entity.None;
				_areas.Add(new AreaDamageRequest(
					area, motion.Owner, shooter, Entity.None, transform.Position,
					motion.AreaRadius, 0, team, World.Commands.FlushCount));
			}

			_expired++;
			ProjectileContract? deathContract = contract;
			ResolveDeath(in motion, in lifespan, rangeOver);
			if (deathContract is null || deathContract.AffixCount <= 0 || contractSlot < 0)
			{
				continue;
			}
			EnqueueExpire(in motion, contractSlot, in transform, in velocity);
		}
	}

	/// <summary>
	/// 按内容槽位取回子弹契约：优先用 <see cref="ContentSlot"/>（装配期写好的权威槽位），
	/// 槽位缺失时退回按 archetype 哈希反查（手搓实体 / 老内容）。
	/// </summary>
	private ProjectileContract? TryContractOf(in ProjectileMotion motion, out int contractSlot)
	{
		contractSlot = ContentIndex.NoneSlot;
		// 没有内容槽位记录时，仍按"纯运动学"推进：运动参数已经全部落在 ProjectileMotion 里
		// （速度/射程/重力/追踪都是发射瞬间定死的），推进只需要它。
		// 契约**只**在"到期后要派生出什么"这一步才需要；没有契约 = 到期后什么都不派生。
		//
		// ★ 这条兜底是必须的：手搓实体（调试/用例）、以及内容表缺失的对象都会没有 ContentSlot，
		//   若在这里直接返回 null，它们会"存在但永远不动且不报错" —— 正是最贵的那种静默失效。
		if (!World.TryGet(motion.Owner, out ContentSlot slot))
		{
			return null;
		}
		if (slot.ContractKind == Capability.ProjectileMotion && slot.ContractSlot >= 0)
		{
			contractSlot = slot.ContractSlot;
			return _index.GetProjectile(slot.ContractSlot);
		}
		if (slot.ObjectSlot >= 0)
		{
			ProjectileContract? byObject = _index.GetObject(slot.ObjectSlot)?.ProjectileContract;
			if (byObject is not null)
			{
				// 按契约对象取槽位（不要用 ProjectileSlotOf(byObject.DefId) 的字符串键路径：
				// 兜底分支手上只有 Objects 行，槽位必须从契约的注册表反查）。
				contractSlot = _index.ProjectileSlot(byObject);
			}
			return byObject;
		}
		return null;
	}

	private void EnqueueExpire(
		in ProjectileMotion motion,
		int contractSlot,
		in Transform3 transform,
		in Velocity velocity)
	{
		NVector3 direction = velocity.Linear;
		float lengthSquared = direction.LengthSquared();
		direction = lengthSquared > 0f ? direction / System.MathF.Sqrt(lengthSquared) : NVector3.UnitZ;

		TeamId team = World.TryGet(motion.Owner, out Team ownerTeam) ? ownerTeam.Value : TeamId.Neutral;
		Entity source = World.TryGet(motion.Owner, out SpawnTrace trace) ? trace.Source : Entity.None;

		Entity sourceWeapon = Entity.None;
		DamageType damageType = DamageType.None;
		if (World.TryGet(motion.Owner, out DamageProfile profile))
		{
			sourceWeapon = profile.SourceWeapon;
			damageType = profile.Type;
		}

		_expires.Add(new ProjectileExpireEvent(
			motion.Owner, contractSlot, transform.Position, direction, team,
			source, sourceWeapon, motion.ChainDepth, damageType));
	}

	/// <summary>
	/// 子弹寿终：写 <see cref="DeathState"/>（唯一置死入口）。
	/// <para>
	/// <b>为什么"射程到期"与"时间到期"要分开</b>：两者的表现与统计不同（飞完射程 = 该打到的都打过了；
	/// 时间到期 = 飞丢了）。<see cref="Lifespan.ExpireCause"/> 是数据侧声明的默认原因，
	/// 射程先到则用 <see cref="DeathCause.OutOfBounds"/> 之外的语义更贴切，这里统一用
	/// <see cref="DeathCause.Expired"/> 并保留 rangeOver 的区分给表现层（读 <see cref="ProjectileMotion.Traveled"/>）。
	/// </para>
	/// </summary>
	private void ResolveDeath(in ProjectileMotion motion, in Lifespan lifespan, bool rangeOver)
	{
		// ★ 走命令缓冲：本方法在 chunk 遍历里被调用（J5：遍历中不得结构变更）。
		_ = rangeOver;
		// 数据没写到期原因时退回 Expired：**到期就是到期**，不允许因为"忘了填"而写出一个
		// IsDead=true + Cause=None 的裂开状态（DeathResolution 会当场拒绝这种输入）。
		DeathCause cause = lifespan.ExpireCause == DeathCause.None ? DeathCause.Expired : lifespan.ExpireCause;
		// 走命令缓冲：本方法在 chunk 遍历里被调用（J5），且"本帧所有到期在同一点落地"更可推理。
		DeathResolution.KillDeferred(World.Commands, motion.Owner, cause, Entity.None);
	}

	/// <summary>
	/// 按 <see cref="ProjectileMotionKind"/> 推进一个固定步长。
	/// <para>
	/// <b>为什么是 switch 而不是每种运动一个系统</b>：运动学共享同一次朝向/位置写回，
	/// 拆成多个系统会让「哪些运动在争同一颗子弹的 Transform3」变成不可见的耦合。
	/// 一个分派点 + 每种运动一段自洽的积分，是这里最不容易出错的形状（J1 单一写入者）。
	/// </para>
	/// <para>
	/// <b>约定</b>：<see cref="Velocity"/> 是<b>派生量</b>——本方法负责写完它，
	/// 下游（命中判定、表现层插值）只读。这样「蛇形弹的位置」与「蛇形弹的速度」永远一致。
	/// </para>
	/// </summary>
	private void AdvanceMotion(
		ref ProjectileMotion motion,
		ref Velocity velocity,
		ref Transform3 transform,
		float dt,
		bool hasTarget,
		in NVector3 targetPoint)
	{
		motion.Age += dt;
		NVector3 launch = motion.LaunchDirection;
		float launchLengthSquared = launch.LengthSquared();
		if (launchLengthSquared <= 0f)
		{
			// 退化输入（零方向）：当成 +Z，避免下面所有三角函数算出 NaN。
			launch = NVector3.UnitZ;
			launchLengthSquared = 1f;
		}
		launch /= System.MathF.Sqrt(launchLengthSquared);

		// 与原始轴垂直的两个基向量，用于 Wave / Spiral 的侧向偏移。
		NVector3 side = System.Math.Abs(launch.Y) < 0.99f  // arch-ok: 叉积防退化阈值（数学常量）
			? NVector3.Normalize(NVector3.Cross(launch, NVector3.UnitY))
			: NVector3.Normalize(NVector3.Cross(launch, NVector3.UnitX));

		NVector3 startPosition = transform.Position;

		switch (motion.Mode)
		{
			case ProjectileMotionKind.Straight:
				break;

			case ProjectileMotionKind.Homing:
			{
				// 朝锁定目标转向。目标由 UpdateTargetLock 统一解析（Bounce / Homing 同一套锁定逻辑），
				// 这里只负责按 HomingTurnDegrees 限速转过去；没有目标就沿当前方向继续飞。
				if (!hasTarget)
				{
					break;
				}
				NVector3 desired = targetPoint - transform.Position;
				float desiredLengthSquared = desired.LengthSquared();
				if (desiredLengthSquared <= 0f)
				{
					break;
				}
				desired /= System.MathF.Sqrt(desiredLengthSquared);

				NVector3 current = velocity.Linear;
				float currentLength = current.Length();
				if (currentLength > 0f)
				{
					current /= currentLength;
				}
				else
				{
					current = launch;
					currentLength = motion.BaseSpeed;
				}

				// 限速转向：本步最多转 maxStep 弧度。
				float maxStep = motion.HomingTurnDegrees * (System.MathF.PI / 180f) * dt;  // arch-ok: 度→弧度换算
				NVector3 next = RotateTowards(in current, in desired, maxStep);
				velocity.Linear = next * (motion.BaseSpeed > 0f ? motion.BaseSpeed : currentLength);
				transform.Rotation = LookRotation(in next);
				break;
			}

			case ProjectileMotionKind.Falling:
			{
				// 重力只改竖直分量；水平初速保持（抛体运动）。
				velocity.Linear += new NVector3(0f, -motion.Gravity * dt, 0f);
				break;
			}

			case ProjectileMotionKind.Wave:
			{
				// 沿原始轴前进 + 垂直于轴的正弦摆动。
				// 摆动频率与振幅是**运动学形状**常量（不是玩法数值），待契约补列后改为表驱动。
				const float wavePeriod = 0.5f;   // arch-ok: 运动学形状常量（非玩法数值），待契约补列后改为表驱动
				const float waveAmplitude = 1f;  // arch-ok: 同上
				float phase = motion.Age / wavePeriod * System.MathF.Tau;
				float lateralSpeed = System.MathF.Cos(phase) * waveAmplitude * motion.BaseSpeed * System.MathF.Tau / wavePeriod;
				velocity.Linear = launch * motion.BaseSpeed + side * lateralSpeed;
				break;
			}

			case ProjectileMotionKind.Boomerang:
			{
				// 用 Age 做权重：前段几乎直飞，后段明显朝发射者折返。
				if (!TrySourcePosition(motion.Owner, out NVector3 sourcePosition))
				{
					break;
				}
				NVector3 toSource = sourcePosition - transform.Position;
				float toSourceLengthSquared = toSource.LengthSquared();
				if (toSourceLengthSquared > 0f)
				{
					NVector3 toward = toSource / System.MathF.Sqrt(toSourceLengthSquared);
					float pull = motion.Age / (motion.Age + 0.25f);  // arch-ok: 折返曲线形状常量
					NVector3 blended = launch * (1f - pull) + toward * pull;
					float blendedLengthSquared = blended.LengthSquared();
					if (blendedLengthSquared > 0f)
					{
						blended /= System.MathF.Sqrt(blendedLengthSquared);
						velocity.Linear = blended * motion.BaseSpeed;
						transform.Rotation = LookRotation(in blended);
					}
				}
				break;
			}

			case ProjectileMotionKind.Orbit:
			{
				// 绕发射者做圆周运动：半径固定为「发射时到发射者的距离」。
				if (!TrySourcePosition(motion.Owner, out NVector3 center))
				{
					break;
				}
				NVector3 radial = transform.Position - center;
				float radius = radial.Length();
				if (radius <= 0.0001f)  // arch-ok: 除零保护阈值（数学常量）
				{
					break;
				}
				NVector3 radialDir = radial / radius;
				// 切向 = 原始轴 × 径向，保证绕行方向与发射方向一致（右手系）。
				NVector3 tangent = NVector3.Cross(launch, radialDir);
				float tangentLengthSquared = tangent.LengthSquared();
				if (tangentLengthSquared <= 0.0001f)  // arch-ok: 同上
				{
					break;
				}
				tangent /= System.MathF.Sqrt(tangentLengthSquared);
				float angularSpeed = motion.BaseSpeed / radius;  // 线速度不变 → 角速度随半径变小
				NVector3 nextPos = center + (radialDir * System.MathF.Cos(angularSpeed * dt)
					+ tangent * System.MathF.Sin(angularSpeed * dt)) * radius;
				velocity.Linear = (nextPos - transform.Position) / dt;
				transform.Position = nextPos;
				transform.Rotation = LookRotation(in tangent);
				motion.Traveled += (nextPos - startPosition).Length();
				return;  // 位置已写回，跳过末尾的统一积分
			}

			case ProjectileMotionKind.Spiral:
			{
				// 螺旋外扩：沿原始轴前进的同时侧向匀速偏移并在侧向轴上螺旋。
				float spiralAngle = motion.Age * 6f;  // arch-ok: 螺旋角速度形状常量（待契约补列）
				NVector3 outward = side * System.MathF.Cos(spiralAngle) + NVector3.Cross(launch, side) * System.MathF.Sin(spiralAngle);
				velocity.Linear = launch * motion.BaseSpeed + outward * (motion.BaseSpeed * 0.5f);
				break;
			}

			case ProjectileMotionKind.Anchor:
			{
				// 锚定：位置不动（地雷 / 延时区域）。velocity 归零，避免下游误判在飞。
				velocity.Linear = NVector3.Zero;
				break;
			}

			default:
			{
				// ★ 规则5 §3.4-D：`ProjectileMotionKind` 每加一个成员，这里必须给它一段积分。
				// 静默 `break` 会让新运动的子弹退化成"直线匀速"，看起来能飞、其实契约没生效。
				throw new GameEcsException(string.Concat(
					"ProjectileMotionKind.", motion.Mode.ToString(),
					" 尚未在 ProjectileMotionSystem.AdvanceMotion 里实现积分分支。",
					"请实现它，或显式拒绝该运动 —— 不要让它落进 default 静默退化成直线。"));
			}
		}

		transform.Position += velocity.Linear * dt;
		motion.Traveled += (transform.Position - startPosition).Length();
	}

	/// <summary>发射者位置（Boomerang / Orbit 的圆心）；发射者已销毁时返回 false（退化为直线）。</summary>
	private bool TrySourcePosition(Entity owner, out NVector3 position)
	{
		position = NVector3.Zero;
		if (!World.TryGet(owner, out SpawnTrace trace) || trace.Source == Entity.None
			|| !World.IsAlive(trace.Source) || !World.TryGet(trace.Source, out Transform3 sourceTransform))
		{
			return false;
		}
		position = sourceTransform.Position;
		return true;
	}

	/// <summary>把 <paramref name="from"/> 朝 <paramref name="to"/> 限速旋转（球面插值，避免万向锁）。</summary>
	private static NVector3 RotateTowards(in NVector3 from, in NVector3 to, float maxRadiansDelta)
	{
		float dot = NVector3.Dot(from, to);
		if (dot >= 1f - 1e-6f)  // arch-ok: 浮点相等判定阈值（数学常量）
		{
			return to;
		}
		if (dot <= -1f + 1e-6f)  // arch-ok: 同上
		{
			// 完全反向：没有唯一的最短路径，任选一个垂直轴转过去（否则会除零）。
			NVector3 axis = System.Math.Abs(from.Y) < 0.99f  // arch-ok: 叉积防退化阈值（数学常量）
				? NVector3.Normalize(NVector3.Cross(from, NVector3.UnitY))
				: NVector3.Normalize(NVector3.Cross(from, NVector3.UnitX));
			return RotateAxis(in from, in axis, maxRadiansDelta);
		}
		float angle = System.MathF.Acos(System.Math.Clamp(dot, -1f, 1f));
		if (angle <= maxRadiansDelta)
		{
			return to;
		}
		NVector3 axisOf = NVector3.Normalize(NVector3.Cross(from, to));
		return RotateAxis(in from, in axisOf, maxRadiansDelta);
	}

	/// <summary>绕过原点、单位轴旋转（罗德里格斯公式）。</summary>
	private static NVector3 RotateAxis(in NVector3 v, in NVector3 axis, float radians)
	{
		float cos = System.MathF.Cos(radians);
		float sin = System.MathF.Sin(radians);
		return v * cos + NVector3.Cross(axis, v) * sin + axis * (NVector3.Dot(axis, v) * (1f - cos));
	}

	/// <summary>由前向方向构造四元数（右手系 Y-up）。</summary>
	private static NQuaternion LookRotation(in NVector3 forward)
	{
		float lengthSquared = forward.LengthSquared();
		if (lengthSquared <= 1e-6f)  // arch-ok: 浮点归一化安全阈值（数学常量）
		{
			return NQuaternion.Identity;
		}
		NVector3 f = forward / System.MathF.Sqrt(lengthSquared);
		NVector3 up = System.MathF.Abs(f.Y) < 0.5f ? NVector3.UnitY : NVector3.UnitX;  // arch-ok: 叉乘退化判定阈值（数学常量）
		NVector3 right = NVector3.Normalize(NVector3.Cross(up, f));
		NVector3 correctedUp = NVector3.Cross(f, right);
		return NQuaternion.CreateFromRotationMatrix(new System.Numerics.Matrix4x4(
			right.X, right.Y, right.Z, 0f,
			correctedUp.X, correctedUp.Y, correctedUp.Z, 0f,
			f.X, f.Y, f.Z, 0f,
			0f, 0f, 0f, 1f));
	}

	/// <summary>
	/// <b>目标锁更新</b>：Bounce 与 Homing 共用。
	/// <para>
	/// 每步扫描一次候选目标：优先沿用 <see cref="ProjectileMotion.LockedTarget"/>（本步仍有效），
	/// 否则在半径内重选最近的有效目标，没有备选就清锁。
	/// </para>
	/// <para>
	/// <b>锁定目标阵亡 / 无敌 / 销毁 / 换阵营</b> → 本轮扫描找不到它，自动在半径内重选；
	/// 连备选都没有就清锁、返回 false，调用方沿当前方向继续飞（不追尸体、也不因此立即死亡）。
	/// 移动目标由 <see cref="ProjectileTargeting.AimPoint"/> 加提前量，避免追一个总也追不上的位置。
	/// </para>
	/// <para>
	/// <b>两种模式的区别只在转向速率</b>：Bounce 是即时跟踪（调用方直接把方向指向瞄准点），
	/// Homing 受 <see cref="ProjectileMotion.HomingTurnDegrees"/> 限速。锁定逻辑本身是同一套。
	/// </para>
	/// </summary>
	/// <param name="motion">子弹的运动学组件（读取阵营/锁/上次命中，写入新的目标锁）。</param>
	/// <param name="position">子弹当前位置（距离起算点）。</param>
	/// <param name="aimPoint">输出：锁定目标的提前量瞄准点；无目标时为 default。</param>
	/// <returns>true = 有锁定目标（瞄准点有效）；false = 无目标或模式不需要跟踪。</returns>
	private bool UpdateTargetLock(ref ProjectileMotion motion, NVector3 position, out NVector3 aimPoint)
	{
		aimPoint = default;

		// Bounce 只有在首次命中之后才参与目标锁（BounceCommitted）；
		// 未提交时即使没有 LockedTarget，也不许提前抢锁跟踪，否则弹射弹出膛就变追踪弹。
		bool bounceTracking = motion.HitPolicy == ProjectileHitPolicy.Bounce && motion.BounceCommitted;
		if (motion.Mode != ProjectileMotionKind.Homing && !bounceTracking)
		{
			return false;
		}

		// Bounce 的候选范围来自契约半径；Homing 不限距离（追任意远处目标，靠射程/寿命自然结束）。
		float radius = motion.HitPolicy == ProjectileHitPolicy.Bounce
			? motion.BounceRadius
			: float.PositiveInfinity;

		_scanFrom = position;
		_scanTeam = motion.Team;
		_scanExclude = motion.LastHitTarget;
		_scanLocked = motion.LockedTarget;
		_scanRadiusSquared = radius * radius;
		_scanLockFound = false;
		_scanLockPoint = NVector3.Zero;
		_scanBestFound = false;
		_scanBestPoint = NVector3.Zero;
		_scanBestTarget = Entity.None;
		_scanBestDistanceSquared = float.PositiveInfinity;

		_targetQuery.ForEach<IncomingDamage, Team, Transform3, DeathState>(new TargetScan(this));

		Entity target;
		if (_scanLockFound)
		{
			target = motion.LockedTarget;

			// 弹速 <= 0 时提前量没有意义（距离/速度无定义），扫描已经拿到目标本步位置，直接用；
			// 省掉一次 World 查询，也让 _scanLockPoint 成为真正被读取的扫描结果。
			if (motion.BaseSpeed <= 0f)
			{
				aimPoint = _scanLockPoint;
				return true;
			}
		}
		else if (_scanBestFound)
		{
			// 旧锁失效或本来就没有：在半径内建立新锁。
			motion.LockedTarget = _scanBestTarget;
			target = _scanBestTarget;

			// 与锁定分支同理：弹速 <= 0 时直接用扫描到的位置（提前量无意义）。
			if (motion.BaseSpeed <= 0f)
			{
				aimPoint = _scanBestPoint;
				return true;
			}
		}
		else
		{
			// 半径内没有备选：清锁，沿当前方向继续（不追尸体、也不立即死亡）。
			motion.LockedTarget = Entity.None;
			return false;
		}

		aimPoint = ProjectileTargeting.AimPoint(World, target, position, motion.BaseSpeed);
		return true;
	}

	/// <summary>
	/// <b>目标扫描执行器</b>（struct，零分配）：对一个 chunk 的候选目标做有效性 + 距离过滤，
	/// 同时记录「锁定目标是否仍有效」与「最近的有效备选」。
	/// <para>
	/// 直接读 chunk 列（<see cref="IncomingDamage"/> / <see cref="DeathState"/> / <see cref="Team"/>），
	/// 不逐候选 <c>World.TryGet</c>，保持稳态零分配。
	/// </para>
	/// </summary>
	private readonly struct TargetScan : ISpanAction<IncomingDamage, Team, Transform3, DeathState>
	{
		private readonly ProjectileMotionSystem _owner;

		public TargetScan(ProjectileMotionSystem owner) => _owner = owner;

		public void Execute(
			System.Span<IncomingDamage> incoming,
			System.Span<Team> teams,
			System.Span<Transform3> transforms,
			System.Span<DeathState> deaths,
			int count)
		{
			for (int i = 0; i < count; i++)
			{
				// 目标有效性唯一判据（非 None / 活着 / 可被打击 / 非无敌 / 非尸体 / 敌对）。
				if (!ProjectileTargeting.IsValid(in incoming[i], in deaths[i], teams[i].Value, _owner._scanTeam))
				{
					continue;
				}

				Entity entity = incoming[i].Owner;

				// 不重新锁定刚打中的目标：否则 Bounce 会原地弹回同一只怪。
				if (entity.Index == _owner._scanExclude.Index
					&& entity.Generation == _owner._scanExclude.Generation)
				{
					continue;
				}

				NVector3 candidate = transforms[i].Position;
				float distanceSquared = DistanceSquared(candidate, _owner._scanFrom);
				if (distanceSquared > _owner._scanRadiusSquared)
				{
					continue;
				}

				if (entity.Index == _owner._scanLocked.Index
					&& entity.Generation == _owner._scanLocked.Generation)
				{
					// 旧锁仍有效：记下来，优先沿用（不因出现更近的敌人而换目标）。
					_owner._scanLockFound = true;
					_owner._scanLockPoint = candidate;
				}
				else if (!_owner._scanBestFound || distanceSquared < _owner._scanBestDistanceSquared)
				{
					// 维护最近的有效备选。
					_owner._scanBestFound = true;
					_owner._scanBestDistanceSquared = distanceSquared;
					_owner._scanBestPoint = candidate;
					_owner._scanBestTarget = entity;
				}
			}
		}

		private static float DistanceSquared(in NVector3 a, in NVector3 b)
		{
			float dx = a.X - b.X;
			float dy = a.Y - b.Y;
			float dz = a.Z - b.Z;
			return dx * dx + dy * dy + dz * dz;
		}
	}
}

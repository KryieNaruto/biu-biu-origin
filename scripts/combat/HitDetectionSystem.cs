using System;
using System.Numerics;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// 命中检测：子弹（球） × 受击体（球/胶囊）的宽相位 + 窄相位（ARCH §6.2 步骤 2）。
/// <para>
/// <b>为什么是两层查询而不是一层</b>：子弹与目标来自两个不同的原型集合，内核的 <c>Query</c> 只表达
/// "同一次匹配"的组件组；"对每一颗子弹遍历所有目标"必须由系统自己写（这就是 system 的职责）。
/// 先把目标抽进复用数组（一次遍历），再对子弹做一次遍历 —— 两层各自都是连续 chunk 访问。
/// </para>
/// <para>
/// <b>★ 2026-11-11 的两处查询口径变更（ARCH §26.5 / §26.1 #6）</b>：
/// </para>
/// <list type="bullet">
/// <item><b>子弹侧</b> 从 <c>Query&lt;Projectile, Transform3&gt;</c> 改为
/// <c>Query&lt;DamageProfile, Hurtbox, ProjectileMotion, Transform3&gt;</c>。旧写法只认 hero-1 的
/// <c>Projectile</c> 组件，而**契约路径**（<c>ContentSpawner</c> 造的子弹）从不挂它 ——
/// 于是"表里配的武器射出的子弹"在几何上**永远打不中人**，且不报错。现在两侧都读能力组合后的组件集合。</item>
/// <item><b>目标侧</b> 从 <c>Query&lt;Hurtbox, Team, Transform3&gt;</c> 改为
/// <c>Query&lt;IncomingDamage, Hurtbox, Team, Transform3&gt;</c>。「能不能被打」由
/// <see cref="IncomingDamage"/> 的**存在性**表达（ECS 的惯用表达法）：子弹与场景装饰也有
/// <see cref="Hurtbox"/>（判定体积），但它们没有受击状态，因此**不再被当成可击杀目标**
/// —— 修掉"子弹能打到子弹"。</item>
/// </list>
/// <para>
/// <b>为什么跳过同射手</b>：枪口就在射手身上，不跳过会第一帧就打中自己。判据是 (槽位号, 世代号)
/// 都相同而不是只比槽位号：槽位会被复用，只比槽位号会把"新生成的另一只怪"误判成"我自己"。
/// </para>
/// <para>
/// <b>命中结果不在这里产生副作用</b>：只往 <see cref="HitBuffer"/> 追加记录 + 按
/// <see cref="ProjectileMotion.HitPolicy"/> 记账（穿透/弹跳配额、返程、改向请求），以及向
/// <see cref="AreaDamageBuffer"/> 投递范围伤害请求；
/// 伤害由 <see cref="DamageResolutionSystem"/> 结算，特效由 <see cref="ImpactEventSystem"/> 处理，
/// 范围请求由 <see cref="AreaDamageSystem"/> 展开。这样"遍历中不允许结构变更"（J5）永远不会被违反。
/// </para>
/// <para>
/// <b>命中策略在这里分派</b>：<see cref="ConsumeHit"/> 按 <see cref="ProjectileMotion.HitPolicy"/>
/// 决定"打完这一发还剩什么"（Single 即死 / Pierce 减配额 / Bounce 改向 / Return 掉头 /
/// Splash·Explode·Chain 走范围 / Ignore 不判定）。范围策略本身不在这里扣血 —— 只投递
/// <see cref="AreaDamageRequest"/>，把"炸哪里、伤害多少、最多打几个"交给
/// <see cref="AreaDamageSystem"/> 统一展开。**Explode 不写直接命中记录**：爆炸只在范围结算里出现一次，
/// 否则主目标会同时吃到直接伤害与爆炸伤害（双倍）。
/// </para>
/// <para>
/// <b>几何口径（★ 扫掠球 × 竖直胶囊）</b>：子弹视为半径 <see cref="Hurtbox.Radius"/> 的球，
/// 目标视为从脚底（<c>Transform3.Position</c>）到头顶（脚底 + <see cref="Hurtbox.Height"/>）的竖直胶囊。
/// 判定用的是<b>本帧位移线段</b>（<c>PreviousPosition → Position</c>）与胶囊轴的最近距离，
/// 因此高速子弹一帧跨过目标也不会穿隧漏判；命中记录的 <c>Position</c> 写接触点而非帧末位置。
/// </para>
/// <para>
/// <b>排序要求</b>：命中检测必须排在弹道推进之后 —— 它读的 <c>PreviousPosition → Position</c>
/// 是本帧扫掠线段，而推进系统在积分前才写 <c>PreviousPosition</c>。顺序反了首帧会拿组件默认的
/// <c>(0,0,0)</c> 当起点，凭空造出一条「世界原点 → 枪口」的幽灵线段。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(IncomingDamageSystem))]
[UpdateAfter(typeof(ProjectileMotionSystem))]
[Module("fire_primary")]
public sealed class HitDetectionSystem : SystemBase, ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3>, ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>
{
	private readonly HitBuffer _hits;
	private readonly AreaDamageBuffer _areas;

	private Query _projectileQuery = null!;
	private Query _targetQuery = null!;

	private readonly ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3> _projectileAction;
	private readonly ISpanAction<IncomingDamage, Hurtbox, Team, Transform3> _targetAction;

	/// <summary>目标暂存（每帧重填；容量不足时倍增，稳态零分配）。</summary>
	private TargetSnapshot[] _targets = new TargetSnapshot[InitialCapacity];

	/// <summary>目标暂存初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 暂存数组的预分配容量（内存/性能参数），不是玩法数值

	private int _targetCount;

	// ★ 2026-11-11（captain 要求判据收口）：这里曾有一个 `Exhausted = -2` 的耗尽位常量，
	//   用来在"0 既是合法起点又是已耗尽"之间做区分。判据收敛成单点的 CanStillHit 之后，
	//   "是否用完"改由 ProjectileMotion.PierceSpent 这个**独立的 bool** 表达
	//   （红线 15 的正面解法：一个值只承担一种含义），配额永远停在 0、不再递减到任何负数，
	//   这个哨兵就失去了存在意义 —— 留着一个没人读的常量，正是下一个改错点的入口，故删除。

	/// <summary>本帧检测的子弹数（调试用）。</summary>
	public int CheckedProjectiles { get; private set; }

	/// <summary>本帧产生的命中数（调试/日志用）。</summary>
	public int HitCount { get; private set; }

	/// <summary>累计命中数（跨帧；宿主日志的 <c>hits=</c> 就是它）。</summary>
	public int TotalHits { get; private set; }

	/// <summary>构造：注入命中缓冲（与 <see cref="ImpactEventSystem"/> / <see cref="DamageResolutionSystem"/> 共享同一个实例）。</summary>
	public HitDetectionSystem(HitBuffer hits) : this(hits, new AreaDamageBuffer())
	{
	}

	/// <summary>构造：注入命中缓冲与范围伤害缓冲（范围策略的请求写进后者，由 <see cref="AreaDamageSystem"/> 消费）。</summary>
	/// <param name="hits">与 <see cref="ImpactEventSystem"/> / <see cref="DamageResolutionSystem"/> 共享的命中缓冲。</param>
	/// <param name="areas">范围伤害请求缓冲（必须与 <see cref="AreaDamageSystem"/> 用的是同一个实例）。</param>
	public HitDetectionSystem(HitBuffer hits, AreaDamageBuffer areas)
	{
		_hits = hits ?? throw new ArgumentNullException(nameof(hits));
		_areas = areas ?? throw new ArgumentNullException(nameof(areas));
		_projectileAction = this;
		_targetAction = this;
	}

	/// <inheritdoc />
	public override string Name => "HitDetection";

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		// 子弹侧：四列查询超出内核的 3 元泛型重载，走显式组件表。
		_projectileQuery = World.Query(new[]
		{
			World.Register<DamageProfile>(),
			World.Register<Hurtbox>(),
			World.Register<ProjectileMotion>(),
			World.Register<Transform3>(),
		});
		// 目标侧：受击状态 + 形状 + 阵营 + 位置。
		_targetQuery = World.Query(new[]
		{
			World.Register<IncomingDamage>(),
			World.Register<Hurtbox>(),
			World.Register<Team>(),
			World.Register<Transform3>(),
		});
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_ = deltaTime;
		CheckedProjectiles = 0;
		HitCount = 0;

		// ① 抽目标（一次遍历，把需要的数据搬进连续数组，窄相位时全是缓存内访问）。
		_targetCount = 0;
		_targetQuery.ForEach<IncomingDamage, Hurtbox, Team, Transform3>(_targetAction);

		// ② 对子弹做命中判定（一次遍历）。
		_projectileQuery.ForEach<DamageProfile, Hurtbox, ProjectileMotion, Transform3>(_projectileAction);

		TotalHits += HitCount;
	}

	/// <inheritdoc />
	void ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>.Execute(
		Span<IncomingDamage> incoming, Span<Hurtbox> hurtboxes, Span<Team> teams, Span<Transform3> transforms, int count)
	{
		for (int i = 0; i < count; i++)
		{
			if (incoming[i].InvulnerableRemaining > 0f)
			{
				// 无敌帧中的目标不进入候选集：不是"命中了但忽略"，而是"根本没打中"（音效/命中数都不该算）。
				continue;
			}

			// 已死实体不再作为命中目标：尸体在回收前仍带 IncomingDamage/Hurtbox，
			// 若不排除，弹射弹会把「撞到尸体」当成一次命中并消耗弹射次数/从尸体位置改向。
			// 这是目标阵亡逻辑的一部分：目标锁在 ProjectileMotionSystem 里重选，
			// 几何命中在这里（目标收集阶段）排除尸体。
			if (World.TryGet<DeathState>(incoming[i].Owner, out DeathState death) && death.IsDead)
			{
				continue;
			}

			if (_targetCount >= _targets.Length)
			{
				Array.Resize(ref _targets, _targets.Length * 2);
			}
			_targets[_targetCount++] = new TargetSnapshot(
				incoming[i].Owner,
				transforms[i].Position,
				hurtboxes[i].Radius,
				hurtboxes[i].Height,
				teams[i].Value);
		}
	}

	/// <inheritdoc />
	void ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3>.Execute(
		Span<DamageProfile> damages, Span<Hurtbox> hurtboxes, Span<ProjectileMotion> motions, Span<Transform3> transforms, int count)
	{
		for (int i = 0; i < count; i++)
		{
			Entity projectile = damages[i].Owner;
			Vector3 position = transforms[i].Position;
			// 上一帧位置：扫掠命中（CCD）的起点。推进系统在每步积分前写入，用于覆盖一帧跨过目标的穿隧。
			Vector3 previous = motions[i].PreviousPosition;
			float radius = hurtboxes[i].Radius;
			TeamId team = World.TryGet(projectile, out Team bulletTeam) ? bulletTeam.Value : TeamId.Neutral;
			Entity shooter = GetShooter(projectile);

			int best = -1;
			float bestFraction = float.PositiveInfinity;

			for (int t = 0; t < _targetCount; t++)
			{
				TargetSnapshot target = _targets[t];

				// 自己不打自己：槽位号 + 世代号都要一致才算"同一个实体"。
				if (!shooter.IsNone && target.Entity.Index == shooter.Index && target.Entity.Generation == shooter.Generation)
				{
					continue;
				}

				// 敌我：中立不参战（环境伤害走独立结算入口，不经过子弹）。
				if (!team.IsHostileTo(target.Team))
				{
					continue;
				}

				// 同一颗子弹不重复命中同一个目标：子弹按帧推进，命中后仍会与该目标重叠若干帧。
				// 少了这道屏障，Pierce=3 会一路把同一批靶子反复打（实测 35 次）。
				if (!CanStillHit(in motions[i], target.Entity))
				{
					continue;
				}

				// 几何：扫掠球 × 竖直胶囊（脚底 → 头顶）。子弹本帧从 previous 直线移动到 position，
				// 与「脚底抬高一个半径、顶到 height」构成的真胶囊求最近距离，覆盖高速子弹一帧跨过目标的穿隧。
				if (!HitGeometry.SweptSphereHitsCapsule(
						previous, position, radius,
						target.Position, target.Radius, target.Height,
						out float hitFraction))
				{
					continue;
				}

				// 取路径上最早碰到的目标：hitFraction 是扫掠线段上离胶囊轴最近的参数（0 = 上一帧位置）。
				if (hitFraction < bestFraction)
				{
					best = t;
					bestFraction = hitFraction;
				}
			}

			CheckedProjectiles++;

			if (best < 0)
			{
				continue;
			}

			TargetSnapshot hit = _targets[best];
			HitCount++;

			// 记一次命中。**判据与记账是两个方法、紧挨着、同文件**（CanStillHit / ConsumeHit）：
			// 这条规则在本轮改错过三次，全是因为"还能不能打"和"打完扣不扣"分散在两处、
			// 各自对 PierceLeft 的 0 做不同推理。现在调用点只有这一行，改一处必须同时看另一处。
			ConsumeHit(ref motions[i], hit.Entity);

			// 接触点（路径上最早命中处），保留高度信息供后续爆头判定；
			// 不要用帧末 position —— 它可能已经飞过目标。
			Vector3 contact = Vector3.Lerp(previous, position, bestFraction);

			// Bounce：命中后不结束，而是折向半径内最近的下一个敌对目标。
			// 找不到下一目标（半径内没有别的敌人）→ 本次命中即结束，交给下面的 PierceSpent 置死。
			if (motions[i].HitPolicy == ProjectileHitPolicy.Bounce && !motions[i].PierceSpent)
			{
				if (!TryRedirectBounce(ref motions[i], position, team, shooter))
				{
					motions[i].PierceSpent = true;
				}
			}

			// 范围策略：把"炸哪里、伤害多少、最多打几个"记成请求，由 AreaDamageSystem 统一展开成命中记录。
			// 没有范围半径就不投递（半径 <= 0 的"范围伤害"没有意义，且会让请求被下游静默忽略）。
			bool isAreaPolicy = (motions[i].HitPolicy == ProjectileHitPolicy.Splash
				|| motions[i].HitPolicy == ProjectileHitPolicy.Explode
				|| motions[i].HitPolicy == ProjectileHitPolicy.Chain)
				&& motions[i].AreaRadius > 0f;
			if (isAreaPolicy)
			{
				// 缩放系数在投递时一次乘完（规则4：数值来自数据行，不在两个系统里各乘一遍）。
				DamageProfile areaProfile = damages[i];
				areaProfile.Amount *= motions[i].AreaDamageScale;
				_areas.Add(new AreaDamageRequest(
					areaProfile,
					projectile,
					shooter,
					// Explode 只在范围里结算一次，不排除主目标（排除会让主目标吃不到爆炸）；
					// Splash / Chain 主目标已吃过直接命中，排除它避免双倍伤害。
					motions[i].HitPolicy == ProjectileHitPolicy.Explode ? Entity.None : hit.Entity,
					contact,
					motions[i].AreaRadius,
					motions[i].HitPolicy == ProjectileHitPolicy.Chain ? motions[i].ChainLeft : 0,
					team,
					World.Commands.FlushCount));
			}

			// ★ 穿透耗尽即置死：否则子弹会带着"已经打不动任何人"的状态飞完剩余射程与寿命，
			//   表现层看起来就是「穿过了后面的敌人却没造成伤害」。
			//   走命令缓冲（J5：chunk 遍历中不得结构变更）；死因 Despawned = 主动回收，
			//   TransientReclaimSystem 对「非 Damaged 死因 + 带 Lifespan」的实体当帧回收。
			if (motions[i].PierceSpent)
			{
				DeathResolution.KillDeferred(World.Commands, projectile, DeathCause.Despawned, Entity.None);
			}

			// Explode 不写直接命中记录：爆炸只在范围结算里出现一次，写了会让主目标吃双倍伤害。
			if (motions[i].HitPolicy != ProjectileHitPolicy.Explode)
			{
				_hits.Add(new HitRecord(
					projectile,
					shooter.IsNone ? -1 : shooter.Index,
					shooter.IsNone ? 0 : shooter.Generation,
					hit.Entity,
					contact,
					damages[i].Amount,
					damages[i].Critical,
					damages[i].Type,
					damages[i].SourceWeaponSlot,
					World.Commands.FlushCount,
					damages[i].CriticalMultiplier,
					damages[i].EffectSlot,
					damages[i].HitStopMs,
					damages[i].ShakeIntensity));
			}
		}
	}

	/// <summary>发射者实体（从 <see cref="SpawnTrace.Source"/> 读；没有记录时视为无射手）。</summary>
	private Entity GetShooter(Entity projectile) =>
		World.TryGet(projectile, out SpawnTrace trace) ? trace.Source : Entity.None;

	/// <summary>
	/// <b>唯一判定点：这颗子弹还能不能再命中 <paramref name="target"/>。</b>
	/// <para>
	/// <b>为什么必须收敛成一个方法</b>：这条判据在本轮里被改错了三次，三次都错在同一处 ——
	/// 把"剩余配额"和"是否已经用过"挤在同一个整数 <see cref="ProjectileMotion.PierceLeft"/> 里推理：
	/// </para>
	/// <list type="number">
	/// <item><c>PierceLeft &lt; Infinite</c> —— 恒假 ⇒ 永不耗尽 ⇒ <c>Pierce=3</c> 打出 35 次命中；</item>
	/// <item><c>PierceLeft &lt;= 0</c> —— 把**合法起点 0**当"已耗尽" ⇒ Pierce=0 的武器一发不中，
	///       整条伤害链断掉（走查 shots=14 hits=0）；</item>
	/// <item>再叠加一个 <c>0 &amp;&amp; HasHitAnyTarget</c> —— 能跑，但多一个条件就多一次改错的机会。</item>
	/// </list>
	/// <para>
	/// 正确做法是把概念**分开表达**，各自只回答一个问题：
	/// </para>
	/// <list type="bullet">
	/// <item><see cref="ProjectileMotion.PierceLeft"/>：还剩几个配额（<c>Infinite</c> = 无限；<c>0</c> = 还有最后一次）；</item>
	/// <item><see cref="ProjectileMotion.PierceSpent"/>：配额是否已经用完（独立 bool，只回答这一件事）；</item>
	/// <item><see cref="ProjectileMotion.LastHitTarget"/>：上一次命中的是谁（用来挡同目标连击）。</item>
	/// </list>
	/// <para>
	/// 于是判据退化成三个各自独立的、可单独验证的谓词，**不再对 <c>PierceLeft == 0</c> 做任何
	/// "它到底是什么意思"的推理**（那正是前三次错误的共同根源，红线 15）。
	/// <b>任何地方要问"能不能再打"，只准问这个方法</b>；不要在别处复制这段逻辑
	/// （复制出来的副本正是下次改错的入口）。逐格行为见 <c>HitGateTableTests</c>。
	/// </para>
	/// <para>
	/// <c>internal</c> 而非 <c>private</c>：表驱动用例要**逐格**断言这个谓词本身，
	/// 而不是绕道跑一遍完整管线再反推结论。判据改了却没有任何一格覆盖到，是最危险的改错方式。
	/// </para>
	/// </summary>
	/// <param name="motion">子弹的运动学组件（含配额与上次命中目标）。</param>
	/// <param name="target">候选目标。</param>
	/// <returns>true = 允许对这一目标做命中判定。</returns>
	internal static bool CanStillHit(in ProjectileMotion motion, Entity target)
	{
		// ⓪ 完全不与任何东西碰撞（纯视觉 / 传送门）：连"能不能打"都不问。
		if (motion.HitPolicy == ProjectileHitPolicy.Ignore)
		{
			return false;
		}

		// ① 无限穿透：配额概念不适用，永远可打。
		if (motion.PierceLeft == ProjectileMotion.Infinite)
		{
			return true;
		}

		// ② 同目标不连击：子弹打中后会与目标重叠若干帧，这一发已经打过它了。
		//    注意比较的是 (槽位号, 世代号) 两者：槽位会被复用，只比槽位号会把"新生成的另一只怪"误判成"同一个"。
		if (motion.LastHitTarget.Index == target.Index
			&& motion.LastHitTarget.Generation == target.Generation)
		{
			return false;
		}

		// ③ 配额是否用完：由专门的记账位回答，**不对 PierceLeft 的 0 做任何推理**。
		//    0 在这里永远是"还能打最后一次"（配了 0 穿透 = 命中即消耗）；用完是独立的 bool。
		return !motion.PierceSpent;
	}

	/// <summary>
	/// <b>唯一记账点：把"这一发打中了 <paramref name="target"/>"写进组件。</b>
	/// <para>
	/// <b>与 <see cref="CanStillHit"/> 是这条规则的<b>两面</b>，必须成对修改</b>：
	/// 判定回答"能不能再打"，记账回答"打完变成什么状态"，而记账写出来的状态正是判定
	/// 下一帧要读的输入。两者曾经隔着 11 行分散在同一方法里，各写一套对
	/// <see cref="ProjectileMotion.PierceLeft"/> 的推理 —— 那正是本轮三次改错的落地土壤。
	/// </para>
	/// <para>
	/// 与 <see cref="CanStillHit"/> 共用<b>同一组</b>判断，逐项对应：
	/// </para>
	/// <list type="bullet">
	/// <item><b>无限穿透</b>：配额概念不适用 ⇒ 只记 <c>LastHitTarget</c>，两个配额字段都不动
	///       （动了就会撞 <c>Infinite</c> 哨兵）。</item>
	/// <item><b>有限穿透</b>：本次命中消耗一格 —— 但只在 <c>PierceLeft &gt; 0</c> 时减，
	///       保证它<b>只从 N 递减到 0，永远不为负</b>（负数会与 <c>Infinite</c> 混淆）。
	///       减完（或本来就是 0）就用独立的 <c>PierceSpent</c> 标记用完。</item>
	/// <item><b>语义</b>：<c>Pierce = N</c> 表示"总共能命中 N 个目标"，故 <c>Pierce = 0</c>
	///       是"命中即消耗"（打中第一个就耗尽），不是"不能命中"。</item>
	/// </list>
	/// <para>
	/// <c>internal</c> 的理由同 <see cref="CanStillHit"/>：表驱动用例要逐格断言"打完之后的
	/// 组件状态"，而不只是判定返回值 —— 只测判定的话，记账写错会被完全漏掉。
	/// </para>
	/// </summary>
	/// <param name="motion">子弹的运动学组件（被写入）。</param>
	/// <param name="target">本次命中的目标。</param>
	internal static void ConsumeHit(ref ProjectileMotion motion, Entity target)
	{
		// 本次命中后旧的目标锁作废：Bounce 的 TryRedirectBounce 会立刻写新锁，
		// 其余策略不建立新锁（回到"无锁定"状态，由推进系统按原方向飞）。
		motion.LockedTarget = Entity.None;

		// 按命中策略分派"这一发命中之后变成什么状态"。
		// 每个分支只回答"还能不能再打"，配额字段的递减方式各不相同：
		switch (motion.HitPolicy)
		{
			case ProjectileHitPolicy.Single:
				// 命中即消耗：打完第一个就结束。
				motion.PierceSpent = true;
				break;

			case ProjectileHitPolicy.Pierce:
				// ① 无限穿透：配额概念不适用，只记目标（动了就会撞 Infinite 哨兵）。
				if (motion.PierceLeft != ProjectileMotion.Infinite)
				{
					// ② 有限穿透：还有配额就减一格；已经到 0（"命中即消耗"的子弹）就不再减，避免为负。
					if (motion.PierceLeft > 0)
					{
						motion.PierceLeft--;
					}

					// ③ 归零即用完 —— 由独立的 bool 回答，与 CanStillHit 的 ③ 是同一件事的写入侧。
					if (motion.PierceLeft == 0)
					{
						motion.PierceSpent = true;
					}
				}
				break;

			case ProjectileHitPolicy.Bounce:
				// 首次命中后才允许目标锁跟踪：出生时是直线弹，命中之后才进入 Bounce 锁。
				motion.BounceCommitted = true;
				// 无限弹跳：不减；还有配额就减一格；== 0（本次是最后一跳）→ 没有下一跳。
				if (motion.BounceLeft == ProjectileMotion.Infinite)
				{
					// 无限弹跳，不递减。
				}
				else if (motion.BounceLeft > 0)
				{
					motion.BounceLeft--;
				}
				else
				{
					motion.PierceSpent = true;
				}
				break;

			case ProjectileHitPolicy.Return:
				if (motion.Returning)
				{
					// 返程再命中即结束（一去一回各一次）。
					motion.PierceSpent = true;
				}
				else
				{
					// 去程命中：掉头返航。真正写速度的是推进系统（见 RedirectRequested 的注释）。
					motion.Returning = true;
					motion.Traveled = 0f;
					motion.LaunchDirection = -motion.LaunchDirection;
					motion.RedirectRequested = true;
				}
				break;

			case ProjectileHitPolicy.Splash:
			case ProjectileHitPolicy.Explode:
			case ProjectileHitPolicy.Chain:
				// 这三种策略的后续伤害都走范围请求（AreaDamageSystem），弹体本身命中一次即结束。
				motion.PierceSpent = true;
				break;

			case ProjectileHitPolicy.Ignore:
				// 理论上到不了（CanStillHit 会先拒绝），但规则5 §3.4-D 要求枚举成员有显式实现，
				// 不用 default 把"未实现"伪装成"不该发生"。
				break;

			default:
				throw new ArgumentOutOfRangeException(
					nameof(motion.HitPolicy), motion.HitPolicy, "未实现的 ProjectileHitPolicy");
		}

		motion.LastHitTarget = target;
	}

	/// <summary>
	/// Bounce 策略：在 <see cref="ProjectileMotion.BounceRadius"/> 内找最近的下一个敌对目标，
	/// 把 <see cref="ProjectileMotion.LaunchDirection"/> 指向它，并置 <see cref="ProjectileMotion.RedirectRequested"/>
	/// 让推进系统在下一步把速度真正转过去。
	/// <para>
	/// <b>同时建立目标锁</b>：找到新目标后写 <see cref="ProjectileMotion.LockedTarget"/>，
	/// 让推进系统在飞行途中持续追踪该目标。
	/// </para>
	/// <para>
	/// <b>锁定目标阵亡后的重选不在这里做</b>：本方法只在「发生一次命中」时调用一次，不是每帧扫描。
	/// 锁定目标失效（阵亡 / 无敌 / 已销毁）后的重选由 <see cref="ProjectileMotionSystem"/> 负责。
	/// </para>
	/// </summary>
	/// <param name="motion">子弹的运动学组件（被写入方向、请求位与目标锁）。</param>
	/// <param name="position">本次命中的接触点（从这里起算距离）。</param>
	/// <param name="team">子弹阵营（敌我判定）。</param>
	/// <param name="shooter">射手（跳过自己，避免反弹到枪口）。</param>
	/// <returns>true = 找到新目标；false = 半径内没有下一个目标（本次命中即结束）。</returns>
	private bool TryRedirectBounce(ref ProjectileMotion motion, Vector3 position, TeamId team, Entity shooter)
	{
		float bounceRadius = motion.BounceRadius;
		if (bounceRadius <= 0f)
		{
			return false;
		}

		int best = -1;
		float bestDistanceSquared = float.PositiveInfinity;

		for (int t = 0; t < _targetCount; t++)
		{
			TargetSnapshot target = _targets[t];

			// 跳过射手：槽位号 + 世代号都一致才算"同一个实体"。
			if (!shooter.IsNone
				&& target.Entity.Index == shooter.Index
				&& target.Entity.Generation == shooter.Generation)
			{
				continue;
			}

			// 敌我：中立不参战（与窄相位口径一致）。
			if (!team.IsHostileTo(target.Team))
			{
				continue;
			}

			// 目标有效性：排除尸体 / 无敌 / 已销毁。_targets 是每帧快照，
			// 其中仍可能残留本帧上半段已死亡的目标，不能仅凭敌我关系就锁上去。
			if (!ProjectileTargeting.IsValid(World, target.Entity, team))
			{
				continue;
			}

			// 跳过刚打中的目标（ConsumeHit 已把 LastHitTarget 写成它）：否则会原地弹回同一只怪。
			if (target.Entity.Index == motion.LastHitTarget.Index
				&& target.Entity.Generation == motion.LastHitTarget.Generation)
			{
				continue;
			}

			// 距离判据用「探测半径 + 目标半径」，与几何命中用胶囊包围球的口径一致。
			float reach = bounceRadius + target.Radius;
			float distanceSquared = Vector3.DistanceSquared(position, target.Position);
			if (distanceSquared > reach * reach)
			{
				continue;
			}

			if (distanceSquared < bestDistanceSquared)
			{
				bestDistanceSquared = distanceSquared;
				best = t;
			}
		}

		if (best < 0)
		{
			return false;
		}

		// 建立目标锁：推进系统据此在飞行途中持续追踪该目标。
		motion.LockedTarget = _targets[best].Entity;

		Vector3 direction = _targets[best].Position - position;
		if (direction.LengthSquared() > 1e-8f)  // arch-ok: 方向归一化安全阈值（数学常量）
		{
			motion.LaunchDirection = Vector3.Normalize(direction);
			motion.RedirectRequested = true;
		}
		return true;
	}

	/// <summary>目标快照（值类型：把窄相位需要的数据从 chunk 里搬出来，避免在双层循环里反复查列）。</summary>
	private readonly struct TargetSnapshot
	{
		public readonly Entity Entity;
		public readonly Vector3 Position;
		public readonly float Radius;
		public readonly float Height;
		public readonly TeamId Team;

		public TargetSnapshot(Entity entity, Vector3 position, float radius, float height, TeamId team)
		{
			Entity = entity;
			Position = position;
			Radius = radius;
			Height = height;
			Team = team;
		}
	}
}

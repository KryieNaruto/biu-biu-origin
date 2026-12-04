using System;
using System.Numerics;
using Game.Core;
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
/// <b>命中结果不在这里产生副作用</b>：只往 <see cref="HitBuffer"/> 追加记录，并推进穿透/弹射配额
/// （T244/T246 起「命中即死」恢复为「按配额继续」，配额用尽才置死）；
/// 伤害由 <see cref="DamageResolutionSystem"/> 结算，特效由 <see cref="ImpactEventSystem"/> 处理。
/// 这样"遍历中不允许结构变更"（J5）永远不会被违反。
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

	private Query _projectileQuery = null!;
	private Query _targetQuery = null!;

	private readonly ISpanAction<DamageProfile, Hurtbox, ProjectileMotion, Transform3> _projectileAction;
	private readonly ISpanAction<IncomingDamage, Hurtbox, Team, Transform3> _targetAction;

	/// <summary>目标暂存（每帧重填；容量不足时倍增，稳态零分配）。</summary>
	private TargetSnapshot[] _targets = new TargetSnapshot[InitialCapacity];

	/// <summary>目标暂存初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 暂存数组的预分配容量（内存/性能参数），不是玩法数值

	private int _targetCount;

	// ★ 2026-11-11：这里曾有一个 `Exhausted = -2` 的耗尽位常量，用来在"0 既是合法起点又是已耗尽"
	//   之间做区分。T211 已删除穿透，命中即销毁，不再有"是否用完"的配额，这个哨兵早已失去意义，
	//   故删除。

	/// <summary>本帧检测的子弹数（调试用）。</summary>
	public int CheckedProjectiles { get; private set; }

	/// <summary>本帧产生的命中数（调试/日志用）。</summary>
	public int HitCount { get; private set; }

	/// <summary>累计命中数（跨帧；宿主日志的 <c>hits=</c> 就是它）。</summary>
	public int TotalHits { get; private set; }

	/// <summary>构造：注入命中缓冲（与 <see cref="ImpactEventSystem"/> / <see cref="DamageResolutionSystem"/> 共享同一个实例）。</summary>
	public HitDetectionSystem(HitBuffer hits)
	{
		_hits = hits ?? throw new ArgumentNullException(nameof(hits));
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

			// 去重快照：只在非 None 时才参与比较 —— default(Entity) 是 (0,0)，与「真实实体 0 号槽」无法区分。
			Entity lastHitTarget = motions[i].LastHitTarget;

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

				// 去重：同一目标只命中一次。穿透弹会与目标重叠若干帧，没有这一步会反复打同一个目标。
				// 只在 LastHitTarget 非 None 时比较（default(Entity) 的 Index == 0 与真实 0 号槽撞车）。
				if (!lastHitTarget.IsNone
					&& target.Entity.Index == lastHitTarget.Index
					&& target.Entity.Generation == lastHitTarget.Generation)
				{
					continue;
				}

				// 敌我：中立不参战（环境伤害走独立结算入口，不经过子弹）。
				if (!team.IsHostileTo(target.Team))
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

			// ★ T244/T246：命中后先尝试弹射，再按穿透配额继续；两者都用尽才置死。
			//   T211 的「命中一次即结束」已被恢复为「按配额继续」。
			//   注意：这里只写**请求字段**（LastHitTarget / BounceLeft / PierceLeft / RedirectDirection），
			//   绝不碰 Velocity / LaunchDirection / Transform3 —— 运动的唯一写入方是
			//   ProjectileMotionSystem（J1）。
			ref ProjectileMotion motion = ref motions[i];
			motion.LastHitTarget = hit.Entity;

			// 真实接触点（路径上最早命中处），HitRecord 与弹射选点共用同一个值。
			Vector3 contact = Vector3.Lerp(previous, position, bestFraction);

			_hits.Add(new HitRecord(
				projectile,
				shooter.IsNone ? -1 : shooter.Index,
				shooter.IsNone ? 0 : shooter.Generation,
				hit.Entity,
				// 接触点（路径上最早命中处），保留高度信息供后续爆头判定；
				// 不要用帧末 position —— 它可能已经飞过目标。
				contact,
				damages[i].Amount,
				damages[i].Critical,
				damages[i].Type,
				damages[i].SourceWeaponSlot,
				World.Commands.FlushCount,
				damages[i].CriticalMultiplier,
				damages[i].EffectSlot,
				damages[i].Knockback,
				lucky: damages[i].Lucky));

			if (motion.BounceLeft > 0 && TryFindBounceTarget(in hit, contact, team, motion.RangeMeters, out Vector3 bounceDirection))
			{
				// 弹射：命中后折向射程内最近的、未打过的其他敌对目标（不是墙面反射）。
				motion.BounceLeft--;
				motion.RedirectDirection = bounceDirection;
				motion.HasRedirect = true;
			}
			else if (motion.PierceLeft > 0)
			{
				// 穿透：还能额外穿过的目标数减一，子弹继续飞。
				motion.PierceLeft--;
			}
			else
			{
				// 配额用尽：置死。走命令缓冲（J5：chunk 遍历中不得结构变更）；
				// 死因 Despawned = 主动回收，TransientReclaimSystem 对「非 Damaged 死因 + 带 Lifespan」的实体当帧回收。
				DeathResolution.KillDeferred(World.Commands, projectile, DeathCause.Despawned, Entity.None);
			}
		}
	}

	/// <summary>
	/// 弹射目标选择：从<b>真实接触点</b> <paramref name="contact"/> 出发，在当前目标快照里找最近的、
	/// 非本次命中目标、敌对、未死亡且不超过 <paramref name="maxDistance"/> 的目标
	/// （<paramref name="maxDistance"/> &lt;= 0 = 不限距离）。
	/// <para>
	/// 只返回方向，<b>不改任何运动字段</b>：改向写入 <see cref="ProjectileMotion.RedirectDirection"/> /
	/// <see cref="ProjectileMotion.HasRedirect"/> 请求，由 <see cref="ProjectileMotionSystem"/> 消费
	/// （J1：速度唯一写入方是推进系统）。
	/// </para>
	/// </summary>
	private bool TryFindBounceTarget(in TargetSnapshot hit, Vector3 contact, TeamId team, float maxDistance, out Vector3 direction)
	{
		direction = Vector3.Zero;

		int best = -1;
		float bestDistanceSquared = maxDistance > 0f ? maxDistance * maxDistance : float.PositiveInfinity;

		for (int t = 0; t < _targetCount; t++)
		{
			TargetSnapshot candidate = _targets[t];

			// 不折回刚打中的目标（槽位号 + 世代号都相同才是同一实体）。
			if (candidate.Entity.Index == hit.Entity.Index && candidate.Entity.Generation == hit.Entity.Generation)
			{
				continue;
			}

			// 跳过已死但尚未被回收的尸体 —— 弹过去也打不出伤害，只会把子弹浪费在尸体上。
			if (World.TryGet(candidate.Entity, out DeathState death) && death.IsDead)
			{
				continue;
			}

			if (!team.IsHostileTo(candidate.Team))
			{
				continue;
			}

			Vector3 center = candidate.Position + new Vector3(0f, candidate.Height * 0.5f, 0f);
			float distanceSquared = (center - contact).LengthSquared();
			if (distanceSquared <= 0f || distanceSquared > bestDistanceSquared)
			{
				continue;
			}

			bestDistanceSquared = distanceSquared;
			best = t;
		}

		if (best < 0)
		{
			return false;
		}

		Vector3 targetCenter = _targets[best].Position + new Vector3(0f, _targets[best].Height * 0.5f, 0f);
		Vector3 toTarget = targetCenter - contact;
		float length = toTarget.Length();
		if (length <= 0f)
		{
			return false;
		}

		direction = toTarget / length;
		return true;
	}

	/// <summary>发射者实体（从 <see cref="SpawnTrace.Source"/> 读；没有记录时视为无射手）。</summary>
	private Entity GetShooter(Entity projectile) =>
		World.TryGet(projectile, out SpawnTrace trace) ? trace.Source : Entity.None;

	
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

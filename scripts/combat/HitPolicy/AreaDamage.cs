using System;
using System.Numerics;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// 范围伤害请求（**命令载荷**，unmanaged）：由开火/命中策略系统投递，由 <see cref="AreaDamageSystem"/> 消费。
/// <para>
/// <b>为什么走缓冲而不是命中时立刻扣血</b>：与 <see cref="HitRecord"/> 同理 —— 范围判定发生在
/// chunk 遍历期间（J5：遍历中不得结构变更），把"要炸哪里、伤害多少、最多打几个"记成值记录，
/// 由固定步里的系统统一展开成 <see cref="HitRecord"/>，顺序与入队顺序一致，可推理、可回放。
/// </para>
/// <para>
/// <b><see cref="MaxTargets"/> 的语义</b>：<c>0</c> = 不限制命中数（<c>Splash</c> / <c>Explode</c> 这类
/// 范围伤害，范围内有多少打多少）；<c>&gt; 0</c> = 只取离 <see cref="Center"/> 最近的 N 个
/// （<c>Chain</c> 这类链式伤害，按欧氏距离平方升序取前 N 个）。
/// </para>
/// <para>
/// <b><see cref="Exclude"/> 的用途</b>：排除"已经吃过直接伤害"的目标，避免同一发子弹既算弹体命中
/// 又算爆炸溅射、对主目标重复结算。比较口径是 <c>Index + Generation</c> 都相同才算同一个实体
/// （槽位会复用，只比 Index 会把"新生成的另一只怪"误判成"刚才那个"）。
/// </para>
/// <para>
/// <b><see cref="Profile"/> 的 <c>Amount</c> 已由调用方乘好 <c>AreaDamageScale</c></b>：
/// 本系统只负责"谁在范围内、按距离选前 N 个"，不再做任何数值缩放（规则4：数值来自数据行，
/// 缩放系数在建请求时一次乘完，避免两处各乘一遍）。
/// </para>
/// </summary>
public struct AreaDamageRequest
{
	/// <summary>伤害快照（<c>Amount</c> 已乘好范围伤害系数；本系统只读）。</summary>
	public DamageProfile Profile;

	/// <summary>制造本次范围伤害的子弹/产物实体（写进 <see cref="HitRecord.Projectile"/>，可被表现层溯源）。</summary>
	public Entity Projectile;

	/// <summary>射手实体（写进命中记录的 <c>ShooterIndex/ShooterGeneration</c>；<see cref="Entity.None"/> = 无射手）。</summary>
	public Entity Shooter;

	/// <summary>要排除的目标（通常是已经吃过直接命中的主目标；<see cref="Entity.None"/> = 不排除任何目标）。</summary>
	public Entity Exclude;

	/// <summary>范围判定中心（世界坐标：爆炸点 / 溅射起点）。</summary>
	public Vector3 Center;

	/// <summary>范围半径（米；球与目标竖直胶囊求交）。</summary>
	public float Radius;

	/// <summary>最多命中几个目标：<c>0</c> = 不限制；<c>&gt; 0</c> = 只取最近的 N 个。</summary>
	public int MaxTargets;

	/// <summary>伤害来源阵营（敌我判定用；中立对任何人都不敌对）。</summary>
	public TeamId Team;

	/// <summary>命中发生时的命令提交计数（调试/乱序检测用，原样写进 <see cref="HitRecord.Step"/>）。</summary>
	public int Step;

	/// <summary>构造一条范围伤害请求。</summary>
	public AreaDamageRequest(
		DamageProfile profile,
		Entity projectile,
		Entity shooter,
		Entity exclude,
		Vector3 center,
		float radius,
		int maxTargets,
		TeamId team,
		int step)
	{
		Profile = profile;
		Projectile = projectile;
		Shooter = shooter;
		Exclude = exclude;
		Center = center;
		Radius = radius;
		MaxTargets = maxTargets;
		Team = team;
		Step = step;
	}
}

/// <summary>
/// 范围伤害缓冲：一帧内的范围伤害请求队列（复用数组、稳态零分配）。
/// <para>
/// <b>为什么不用 <c>Queue&lt;AreaDamageRequest&gt;</c></b>：与 <see cref="HitBuffer"/> 同样的理由 ——
/// 高频事件、单消费者、要暴露 <c>ReadOnlySpan</c> 让 <see cref="AreaDamageSystem"/> 零拷贝遍历。
/// </para>
/// <para>
/// <b>唯一消费者</b>：<see cref="AreaDamageSystem"/>。它处理完当帧请求后调用 <see cref="Clear"/>；
/// 清空责任只有一个，避免"先跑的消费者清掉记录、后跑的永远看不到"这种不报错的静默失效。
/// </para>
/// </summary>
public sealed class AreaDamageBuffer
{
	/// <summary>初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 缓冲区预分配容量（内存/性能参数），不是玩法数值

	private AreaDamageRequest[] _items = new AreaDamageRequest[InitialCapacity];
	private int _count;

	/// <summary>当前待消费的请求数。</summary>
	public int Count => _count;

	/// <summary>累计写入的请求数（跨帧不清零；统计用）。</summary>
	public int TotalEnqueued { get; private set; }

	/// <summary>追加一条请求（只追加；容量不足时倍增，稳态不再分配）。</summary>
	public void Add(in AreaDamageRequest request)
	{
		if (_count == _items.Length)
		{
			Array.Resize(ref _items, _items.Length * 2);
		}
		_items[_count++] = request;
		TotalEnqueued++;
	}

	/// <summary>只读视图（有效区是前 <see cref="Count"/> 条）。</summary>
	public ReadOnlySpan<AreaDamageRequest> Records => _items.AsSpan(0, _count);

	/// <summary>清空（唯一消费者 <see cref="AreaDamageSystem"/> 处理完后调用）。</summary>
	public void Clear() => _count = 0;
}

/// <summary>
/// 范围伤害系统：把 <see cref="AreaDamageBuffer"/> 里的请求展开成 <see cref="HitRecord"/>，
/// 交给 <see cref="DamageResolutionSystem"/> 统一结算（ARCH §6.2 步骤 2.5）。
/// <para>
/// <b>它在一帧里的位置</b>：<c>FixedUpdate</c>，排在 <see cref="HitDetectionSystem"/> 与
/// <see cref="ProjectileMotionSystem"/> 之后、<see cref="DamageResolutionSystem"/> 之前 ——
/// 弹道先推进、弹体命中先判完，本系统再把"爆炸/溅射/链式"追加成同一批命中记录，
/// 最后才轮到伤害结算。顺序即契约：排到结算之后就永远扣不到这一帧的伤害。
/// </para>
/// <para>
/// <b>目标口径与命中检测保持一致</b>：目标查询同样是
/// <c>IncomingDamage + Hurtbox + Team + Transform3</c> 四列 —— 「能不能被打」由
/// <see cref="IncomingDamage"/> 的**存在性**表达，因此子弹/场景装饰不会被当成可击杀目标，
/// 无敌帧中的目标也在收集阶段就被跳过（不是"命中后忽略"，而是根本不进入候选集）。
/// </para>
/// <para>
/// <b>零分配</b>：目标快照与"最近 N 个"下标数组都是系统字段上的复用数组，
/// 容量不足时倍增；<see cref="MaxTargets"/> 的选取是 O(候选数 × N) 的插入扫描，不用 LINQ、
/// 不每帧分配。稳态下本系统一个字节都不 new。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(HitDetectionSystem))]
[UpdateAfter(typeof(ProjectileMotionSystem))]
[UpdateBefore(typeof(DamageResolutionSystem))]
[Module("fire_primary")]
public sealed class AreaDamageSystem : SystemBase, ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>
{
	private readonly HitBuffer _hits;
	private readonly AreaDamageBuffer _areas;

	private Query _targetQuery = null!;
	private readonly ISpanAction<IncomingDamage, Hurtbox, Team, Transform3> _targetAction;

	/// <summary>目标暂存（每帧重填；容量不足时倍增，稳态零分配）。</summary>
	private TargetSnapshot[] _targets = new TargetSnapshot[InitialCapacity];

	/// <summary>最近 N 个候选的下标（指向 <see cref="_targets"/>），按距离平方升序排列。</summary>
	private int[] _selected = new int[InitialCapacity];

	/// <summary>与 <see cref="_selected"/> 平行的距离平方缓存（避免重复计算）。</summary>
	private float[] _selectedDistance = new float[InitialCapacity];

	/// <summary>暂存数组初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 暂存数组的预分配容量（内存/性能参数），不是玩法数值

	private int _targetCount;
	private int _selectedCount;

	/// <summary>构造：注入共享的命中缓冲与范围伤害缓冲。</summary>
	/// <param name="hits">与 <see cref="HitDetectionSystem"/> / <see cref="DamageResolutionSystem"/> 共享的命中缓冲。</param>
	/// <param name="areas">本系统唯一消费的范围伤害请求缓冲。</param>
	public AreaDamageSystem(HitBuffer hits, AreaDamageBuffer areas)
	{
		_hits = hits ?? throw new ArgumentNullException(nameof(hits));
		_areas = areas ?? throw new ArgumentNullException(nameof(areas));
		_targetAction = this;
	}

	/// <inheritdoc />
	public override string Name => "AreaDamage";

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		// 四列查询超出内核的 3 元泛型重载，走显式组件表（与 HitDetectionSystem 的目标侧口径一致）。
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

		// 没有请求时连目标都不用抽（绝大多数帧没有爆炸）。
		if (_areas.Count == 0)
		{
			return;
		}

		// ① 抽目标：一次遍历把窄相位需要的数据搬进连续数组。
		_targetCount = 0;
		_targetQuery.ForEach<IncomingDamage, Hurtbox, Team, Transform3>(_targetAction);

		// ② 展开每条范围伤害请求。
		ReadOnlySpan<AreaDamageRequest> requests = _areas.Records;
		for (int r = 0; r < requests.Length; r++)
		{
			AreaDamageRequest request = requests[r];
			if (_targetCount == 0)
			{
				continue;
			}

			bool rankNearest = request.MaxTargets > 0;
			if (rankNearest)
			{
				EnsureSelectedCapacity(request.MaxTargets);
				_selectedCount = 0;
			}

			for (int t = 0; t < _targetCount; t++)
			{
				TargetSnapshot target = _targets[t];

				// 已经吃过直接伤害的目标不再吃溅射（按 Index + Generation 比较，槽位复用不会误判）。
				if (!request.Exclude.IsNone
					&& request.Exclude.Index == target.Entity.Index
					&& request.Exclude.Generation == target.Entity.Generation)
				{
					continue;
				}

				// 敌我：中立不参战（环境伤害走独立结算入口）。
				if (!request.Team.IsHostileTo(target.Team))
				{
					continue;
				}

				// 几何：球（爆炸点 + 半径） × 竖直胶囊（脚底 → 头顶），与子弹命中共用同一套口径。
				if (!HitGeometry.SphereHitsCapsule(
						request.Center, request.Radius,
						target.Position, target.Radius, target.Height))
				{
					continue;
				}

				if (rankNearest)
				{
					ConsiderNearest(t, Vector3.DistanceSquared(request.Center, target.Position), request.MaxTargets);
				}
				else
				{
					AddHit(request, target);
				}
			}

			// ③ 链式/近战类只取最近的 N 个：扫描结束后按已排好的顺序统一投递。
			if (rankNearest)
			{
				for (int s = 0; s < _selectedCount; s++)
				{
					AddHit(request, _targets[_selected[s]]);
				}
			}
		}

		// ④ 唯一消费者负责清空；漏掉这一行会导致下一帧把旧请求再炸一遍。
		_areas.Clear();
	}

	/// <inheritdoc />
	void ISpanAction<IncomingDamage, Hurtbox, Team, Transform3>.Execute(
		Span<IncomingDamage> incoming, Span<Hurtbox> hurtboxes, Span<Team> teams, Span<Transform3> transforms, int count)
	{
		for (int i = 0; i < count; i++)
		{
			// 无敌帧中的目标根本不进入候选集（与 HitDetectionSystem 口径一致：连"打中不扣血"都不算）。
			if (incoming[i].InvulnerableRemaining > 0f)
			{
				continue;
			}

			// 已死实体不再作为范围伤害目标：尸体在回收前仍带 IncomingDamage/Hurtbox，
			// 若不排除，范围伤害会把「尸体所在位置」当成有效目标结算（范围伤害不该炸尸体）。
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

	/// <summary>把一条范围伤害落成命中记录（射手 Index/Generation 在此处统一换算，与 HitDetectionSystem 一致）。</summary>
	private void AddHit(in AreaDamageRequest request, in TargetSnapshot target)
	{
		Entity shooter = request.Shooter;
		_hits.Add(new HitRecord(
			request.Projectile,
			shooter.IsNone ? -1 : shooter.Index,
			shooter.IsNone ? 0 : shooter.Generation,
			target.Entity,
			target.Position,
			request.Profile.Amount,
			request.Profile.Critical,
			request.Profile.Type,
			request.Profile.SourceWeaponSlot,
			request.Step,
			request.Profile.CriticalMultiplier,
			request.Profile.EffectSlot,
			request.Profile.HitStopMs,
			request.Profile.ShakeIntensity));
	}

	/// <summary>
	/// 维护"最近的 N 个"：按距离平方升序插入，容量满时只在更近时替换最远的那一格。
	/// <para>O(N) 插入、总成本 O(候选数 × N)；N 是玩法配置里的小整数（通常 1~8），无需堆或排序。</para>
	/// </summary>
	private void ConsiderNearest(int targetIndex, float distanceSq, int maxTargets)
	{
		// 已选集合升序，找到本次应插入的位置（稳定：距离相同时保留先扫描到的）。
		int pos = _selectedCount;
		while (pos > 0 && _selectedDistance[pos - 1] > distanceSq)
		{
			pos--;
		}

		if (_selectedCount < maxTargets)
		{
			for (int k = _selectedCount; k > pos; k--)
			{
				_selected[k] = _selected[k - 1];
				_selectedDistance[k] = _selectedDistance[k - 1];
			}
			_selected[pos] = targetIndex;
			_selectedDistance[pos] = distanceSq;
			_selectedCount++;
		}
		else if (pos < maxTargets)
		{
			// 已满：丢掉最远的一格（下标 maxTargets-1），把更近的插进来。
			for (int k = maxTargets - 1; k > pos; k--)
			{
				_selected[k] = _selected[k - 1];
				_selectedDistance[k] = _selectedDistance[k - 1];
			}
			_selected[pos] = targetIndex;
			_selectedDistance[pos] = distanceSq;
		}
	}

	/// <summary>确保最近 N 个的下标数组能装下 <paramref name="maxTargets"/>（倍增，稳态不再分配）。</summary>
	private void EnsureSelectedCapacity(int maxTargets)
	{
		if (maxTargets <= _selected.Length)
		{
			return;
		}

		int capacity = _selected.Length;
		while (capacity < maxTargets)
		{
			capacity *= 2;
		}
		Array.Resize(ref _selected, capacity);
		Array.Resize(ref _selectedDistance, capacity);
	}

	/// <summary>目标快照（值类型：把窄相位需要的数据从 chunk 里搬出来，避免反复查列）。</summary>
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
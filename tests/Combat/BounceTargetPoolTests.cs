using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>弹射选敌目标池</b>：<see cref="TargetPool"/> 的均匀网格重建、确定性选敌判据，
/// 以及它与 <see cref="HitDetectionSystem"/> / <see cref="DamageResolutionSystem"/> 的两条计数接线。
/// <para>
/// 这一组用例钉的是「选谁」与「统计涨没涨」——这些形状一旦错位不会抛异常，
/// 只会表现为「弹射总打同一个目标」「刚打中的目标又被弹回去」「性能随目标数线性劣化」这类静默失效。
/// </para>
/// </summary>
[TestClass]
public sealed class BounceTargetPoolTests
{
	private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率约定），不是玩法数值

	// ─────────────────────────────────────────────────────────────
	// 实体搭建（一次建齐组件，避免额外 Set 造成原型迁移）
	// ─────────────────────────────────────────────────────────────

	/// <summary>造一个玩家阵营的可受击实体（目标池只把它当焦点，不当弹射候选）。</summary>
	private static Entity CreatePlayer(World world, Vector3 position)
	{
		Entity player = world.Create(
			new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None },
			new Hurtbox { Radius = 0.5f, Height = 1.8f },
			new Team { Value = TeamId.Player });
		world.Set(player, new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(player, new TargetCombatStats());
		return player;
	}

	/// <summary>造一个敌对的可受击实体，可带弹射计数与死亡状态。</summary>
	private static Entity CreateMonster(World world, Vector3 position, int bounceHits = 0, bool dead = false, float height = 1.8f)
	{
		Entity monster = world.Create(
			new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None },
			new Hurtbox { Radius = 0.5f, Height = height },
			new Team { Value = TeamId.Enemy });
		world.Set(monster, new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(monster, new TargetCombatStats { BounceHits = bounceHits });
		world.Set(monster, new DeathState
		{
			IsDead = dead,
			Cause = dead ? DeathCause.Damaged : DeathCause.None,
			Killer = Entity.None,
		});
		return monster;
	}

	/// <summary>造一颗带弹射/穿透配额、从 <paramref name="position"/> 出发的玩家子弹。</summary>
	private static Entity CreateProjectile(World world, Vector3 position, int bounce = 1, int pierce = 0)
	{
		// World.Create 只有 1/2/3 元重载：三件套一次建出原型，其余组件用 Set 补齐。
		Entity projectile = world.Create(
			new DamageProfile
			{
				Amount = 10f,
				Type = DamageType.Kinetic,
				CriticalMultiplier = 1f,
				SourceWeaponSlot = DamageProfile.NoSourceWeapon,
				EffectSlot = ContentIndex.NoneSlot,
			},
			new Hurtbox { Radius = 0.05f, Height = 0.1f },
			new ProjectileMotion
			{
				Mode = ProjectileMotionKind.Straight,
				BaseSpeed = 10f,
				LaunchDirection = Vector3.UnitZ,
				PreviousPosition = position,
				LastHitTarget = Entity.None,
				PierceLeft = pierce,
				BounceLeft = bounce,
				RangeMeters = 24f,
			});
		world.Set(projectile, new Team { Value = TeamId.Player });
		world.Set(projectile, new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(projectile, new DeathState { IsDead = false, Cause = DeathCause.None, Killer = Entity.None });
		return projectile;
	}

	/// <summary>跑一个固定步：清空命中缓冲 → 执行 → 提交帧末命令。</summary>
	private static void Step(World world, SystemPipeline pipeline, HitBuffer hits)
	{
		hits.Clear();
		pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
		world.Commands.Flush();
	}

	/// <summary>把子弹搬到新位置（Transform3 与扫掠起点同时改，等价于「上一帧就飞到这」）。</summary>
	private static void MoveProjectile(World world, Entity projectile, Vector3 position)
	{
		ref Transform3 transform = ref world.Get<Transform3>(projectile);
		transform.Position = position;
		ref ProjectileMotion motion = ref world.Get<ProjectileMotion>(projectile);
		motion.PreviousPosition = position;
	}

	// ─────────────────────────────────────────────────────────────
	// 选敌判据
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>少被打优先于近</b>：BounceHits 最少的 B 即使最远也必须被选中。
	/// 若判据退化成「只看距离」，会错选最近的 C；若漏掉 BounceHits，弹射会反复打同一个目标。
	/// </summary>
	[TestMethod]
	public void Selection_PrefersFewerBounceHits_OverNearest()
	{
		using var world = new World(chunkCapacity: 64);
		CreatePlayer(world, Vector3.Zero);
		CreateMonster(world, new Vector3(5f, 0f, 0f), bounceHits: 2); // A：近但已被弹过两次
		Entity b = CreateMonster(world, new Vector3(8f, 0f, 0f), bounceHits: 0); // B：最远但次数最少
		CreateMonster(world, new Vector3(2f, 0f, 0f), bounceHits: 1); // C：最近但次数不是最少

		var pool = new TargetPool();
		pool.Rebuild(world);
		var motion = default(ProjectileMotion);

		bool found = pool.TrySelectBounceTarget(
			world, in motion, TeamId.Player, Vector3.Zero, Vector3.Zero, 24f,
			out Entity target, out Vector3 direction);

		Assert.IsTrue(found, "24m 内有多个敌对候选，必须选中一个");
		Assert.AreEqual(b, target, "应选 BounceHits 最少的 B（次数优先于距离），否则弹射会在最近目标上来回打");

		// 方向必须从接触点指向 B 的中心（脚底 + 半身高），漏掉高度会让弹道压低。
		Vector3 expected = Vector3.Normalize(new Vector3(8f, 0.9f, 0f));
		Assert.AreEqual(expected.X, direction.X, 1e-4f, "方向 X 应指向 B 的中心，否则子弹折向错误");
		Assert.AreEqual(expected.Y, direction.Y, 1e-4f, "方向 Y 必须带目标中心的高度偏移，否则弹道贴地");
		Assert.AreEqual(expected.Z, direction.Z, 1e-4f, "方向 Z 应指向 B 的中心");
	}

	/// <summary>
	/// <b>同次数时选离射手近的</b>：远的先建（槽位号更小），近的后建；
	/// 若距离分支失效、退回「槽位号小者优先」，就会错选远目标。
	/// </summary>
	[TestMethod]
	public void Selection_TieBreaksByDistanceToShooter()
	{
		using var world = new World(chunkCapacity: 64);
		CreateMonster(world, new Vector3(5f, 0f, 0f)); // 远，先建 → 槽位号更小
		Entity near = CreateMonster(world, new Vector3(2f, 0f, 0f)); // 近，后建

		var pool = new TargetPool();
		pool.Rebuild(world);
		var motion = default(ProjectileMotion);

		bool found = pool.TrySelectBounceTarget(
			world, in motion, TeamId.Player, Vector3.Zero, Vector3.Zero, 24f,
			out Entity target, out _);

		Assert.IsTrue(found, "有两个候选时必然能找到");
		Assert.AreEqual(near, target, "次数相同时应选离射手近的 (2,0,0)，而不是槽位号更小的远目标");
	}

	/// <summary>
	/// <b>已命中的目标不再入选</b>：唯一候选 A 已在命中历史里时，必须返回 false 且 target 为 None。
	/// 若历史排除失效，子弹会原路弹回刚打中的目标，形成原地抖动。
	/// </summary>
	[TestMethod]
	public void Selection_ExcludesJustHitTarget()
	{
		using var world = new World(chunkCapacity: 64);
		Entity a = CreateMonster(world, new Vector3(2f, 0f, 0f));

		var pool = new TargetPool();
		pool.Rebuild(world);

		// 模拟子弹刚命中 A：写进命中历史。
		var motion = default(ProjectileMotion);
		ProjectileHitHistory.Record(ref motion, a);

		bool found = pool.TrySelectBounceTarget(
			world, in motion, TeamId.Player, Vector3.Zero, Vector3.Zero, 24f,
			out Entity target, out _);

		Assert.IsFalse(found, "候选只剩已命中过的目标时，不能为弹射选出一个目标");
		Assert.AreEqual(Entity.None, target, "找不到目标时 target 必须是 Entity.None（不是默认的 0 号槽）");
	}

	/// <summary>
	/// <b>跳过已死尸体</b>：A 已死、B 存活，必须选 B。
	/// 若不判 DeathState，弹射会打向尸体（打不出伤害），表现为「弹射打空还消耗配额」。
	/// </summary>
	[TestMethod]
	public void Selection_SkipsDeadTargets()
	{
		using var world = new World(chunkCapacity: 64);
		CreateMonster(world, new Vector3(2f, 0f, 0f), dead: true); // 更近的尸体
		Entity b = CreateMonster(world, new Vector3(5f, 0f, 0f)); // 更远的活体

		var pool = new TargetPool();
		pool.Rebuild(world);
		var motion = default(ProjectileMotion);

		bool found = pool.TrySelectBounceTarget(
			world, in motion, TeamId.Player, Vector3.Zero, Vector3.Zero, 24f,
			out Entity target, out _);

		Assert.IsTrue(found, "仍有存活候选，必须命中");
		Assert.AreEqual(b, target, "必须跳过已死目标，否则弹射会去打尸体");
	}

	// ─────────────────────────────────────────────────────────────
	// 重建：刷新离玩家的距离
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>Rebuild 刷新 DistanceToPlayer</b>：怪物到玩家正好 5m，玩家自身距离为 0。
	/// 若不刷新，弹射/表现会拿到过期的距离，表现为「远离玩家后仍被按近距离优先选中」。
	/// </summary>
	[TestMethod]
	public void Rebuild_RefreshesDistanceToPlayer()
	{
		using var world = new World(chunkCapacity: 64);
		Entity player = CreatePlayer(world, Vector3.Zero);
		Entity monster = CreateMonster(world, new Vector3(3f, 0f, 4f)); // 3-4-5 直角三角形

		var pool = new TargetPool();
		pool.Rebuild(world);

		Assert.AreEqual(5f, world.Get<TargetCombatStats>(monster).DistanceToPlayer, 1e-4f,
			"怪物的 DistanceToPlayer 必须是到玩家的 5m，否则选敌会按过期距离排序");
		Assert.AreEqual(0f, world.Get<TargetCombatStats>(player).DistanceToPlayer, 1e-4f,
			"玩家阵营自身的距离必须固定为 0，否则焦点会把自己当成需要靠近的目标");
	}

	// ─────────────────────────────────────────────────────────────
	// 接线：命中检测涨 BounceHits，伤害结算涨 DamageHits
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>命中后经由目标池选中 B，并给 B 的 BounceHits +1</b>：子弹在原点命中 A，
	/// 坐标里只有 B(3,0,0) 可弹，命中系统必须置改向请求、扣弹射配额，并只给 B 计数。
	/// 若接错，改向不生效或计数记到 A 头上，表现为「弹射打不动/统计永远为 0」。
	/// </summary>
	[TestMethod]
	public void Bounce_ThroughHitDetection_IncrementsBounceHits()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero);
		Entity a = CreateMonster(world, Vector3.Zero); // 子弹脚下命中它
		Entity b = CreateMonster(world, new Vector3(3f, 0f, 0f)); // 唯一可弹目标

		var hits = new HitBuffer();
		var pool = new TargetPool();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new TargetPoolSystem(pool), -1);
		pipeline.Add(new HitDetectionSystem(hits, pool), 0);

		Step(world, pipeline, hits);

		Assert.AreEqual(1, hits.Count, "这一帧子弹只能命中 A 一次");
		Assert.AreEqual(a, hits.Records[0].Target, "命中记录的目标必须是 A");

		ProjectileMotion motion = world.Get<ProjectileMotion>(projectile);
		Assert.IsTrue(motion.HasRedirect, "BounceLeft>0 且存在候选时，必须留下改向请求");
		Assert.AreEqual(0, motion.BounceLeft, "弹射一次后配额必须清零");

		Assert.AreEqual(1, world.Get<TargetCombatStats>(b).BounceHits,
			"被选为弹射目标的 B 必须 +1 次 BounceHits；记错实体或漏记都说明选敌与统计没接上");
	}

	/// <summary>
	/// <b>实际扣血后 DamageHits +1</b>：走整链台架造一个靶子，注入一条非致死命中经真实结算系统。
	/// 若结算漏写统计，弹射判据会一直以为所有目标都没被打过，表现为弹射分布不均。
	/// </summary>
	[TestMethod]
	public void Damage_ThroughResolutionSystem_IncrementsDamageHits()
	{
		using var rig = new CombatChainRig();
		Entity dummy = rig.SpawnDummy(Vector3.Zero, TeamId.Enemy, 0.5f, 1.8f, 5000f);

		rig.Hits.Add(new HitRecord(
			Entity.None, -1, 0, dummy, Vector3.Zero,
			100f, false, DamageType.Kinetic, DamageProfile.NoSourceWeapon, 1, 1f));

		rig.Damage.Tick(Dt);
		rig.World.Commands.Flush();

		Assert.AreEqual(1, rig.World.Get<TargetCombatStats>(dummy).DamageHits,
			"一次实际扣血必须让 DamageHits +1；漏记会让「被打得多的目标」永远不降权");
	}

	// ─────────────────────────────────────────────────────────────
	// 空间索引：稀疏大世界只碰少量候选
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>1 万目标只考察几百个候选</b>：200×200 区域按 2m 间距铺 10000 个敌人，
	/// 从原点以 24m 半径查询只覆盖约 13×13 个 4m 格（每格 4 个目标）。
	/// 若退化成全量遍历，CandidatesExamined 会接近 10000 —— 这正是弹射变成 O(子弹×目标) 的根因。
	/// </summary>
	[TestMethod]
	public void SparseTenThousandTargets_QueryTouchesFewCandidates()
	{
		using var world = new World(chunkCapacity: 256);

		// 先用组件类型建原型，再 Set 已存在的列（Set 对已有组件是原地写，不触发原型迁移），
		// 避免 1 万个实体各迁两次原型。
		var types = new[]
		{
			world.Register<IncomingDamage>(),
			world.Register<Hurtbox>(),
			world.Register<Team>(),
			world.Register<Transform3>(),
			world.Register<TargetCombatStats>(),
		};

		for (int i = 0; i < 100; i++)
		{
			for (int j = 0; j < 100; j++)
			{
				Entity enemy = world.Create(types);
				world.Set(enemy, new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None });
				world.Set(enemy, new Hurtbox { Radius = 0.5f, Height = 1.8f });
				world.Set(enemy, new Team { Value = TeamId.Enemy });
				world.Set(enemy, new Transform3
				{
					Position = new Vector3(i * 2f - 99f, 0f, j * 2f - 99f),
					Rotation = Quaternion.Identity,
					Scale = Vector3.One,
				});
				world.Set(enemy, new TargetCombatStats());
			}
		}

		var pool = new TargetPool();
		pool.Rebuild(world);
		var motion = default(ProjectileMotion);

		bool found = pool.TrySelectBounceTarget(
			world, in motion, TeamId.Player, Vector3.Zero, Vector3.Zero, 24f,
			out _, out _);

		Assert.IsTrue(found, "原点附近必有多只敌人，查询必须命中");
		Assert.IsTrue(pool.CandidatesExamined > 0, "至少应考察覆盖格子里的候选，不能一个都不看");
		Assert.IsTrue(pool.CandidatesExamined < 1000,
			"1 万目标里只应考察几百个（约 13×13 格 × 每格 4 个），实际考察数=" + pool.CandidatesExamined
			+ "；逼近 1 万说明空间索引失效、退化成全量遍历");
		Assert.IsTrue(pool.CandidatesExamined < 10000 / 4,
			"候选数必须远小于目标总数的四分之一，否则弹射复杂度会随目标数线性爆炸");
	}

	// ─────────────────────────────────────────────────────────────
	// 命中历史：弹射不掉头 + 去重不重打
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>弹射不得弹回已命中过的目标</b>：A(0,0,0) → B(3,0,0) → C(6,0,0) 一字排开，BounceLeft=2。
	/// 第 1 步打 A 后弹向 B；第 2 步打 B 后必须弹向 C，而不是掉头回 A（A 已在命中历史里）。
	/// 若历史排除失效，方向会变成 -X（弹回 A）且 A.BounceHits 从 0 变 1 —— 表现为子弹在原目标间来回抖动。
	/// </summary>
	[TestMethod]
	public void Bounce_DoesNotReturnToPreviouslyHitTarget()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, bounce: 2, pierce: 0);
		// 矮受击体：让「接触点 → 目标中心」几乎是水平方向，X 分量才能稳定 >0.99（高度越高竖直偏移越大）。
		Entity a = CreateMonster(world, Vector3.Zero, height: 0.1f);
		Entity b = CreateMonster(world, new Vector3(3f, 0f, 0f), height: 0.1f);
		Entity c = CreateMonster(world, new Vector3(6f, 0f, 0f), height: 0.1f);

		var hits = new HitBuffer();
		var pool = new TargetPool();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new TargetPoolSystem(pool), -1);
		pipeline.Add(new HitDetectionSystem(hits, pool), 0);
		world.Commands.Flush();

		// 第 1 步：命中 A，弹向 B。
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第一帧子弹只能命中 A 一次");
		Assert.AreEqual(a, hits.Records[0].Target, "第一帧命中记录必须是 A");
		ProjectileMotion afterFirst = world.Get<ProjectileMotion>(projectile);
		Assert.IsTrue(afterFirst.HasRedirect, "BounceLeft=2 且存在候选时必须留下改向请求");
		Assert.AreEqual(1, afterFirst.BounceLeft, "弹射一次后 BounceLeft 应从 2 降到 1");
		Assert.AreEqual(1, world.Get<TargetCombatStats>(b).BounceHits,
			"第 1 步应把 B 记为弹射目标（B.BounceHits=1）；记错说明选敌没接上");

		// 第 2 步：搬到 B，命中 B 后必须弹向 C（不能弹回 A）。
		MoveProjectile(world, projectile, new Vector3(3f, 0f, 0f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第二帧应只命中 B 一次");
		Assert.AreEqual(b, hits.Records[0].Target, "第二帧命中记录必须是 B");

		ProjectileMotion afterSecond = world.Get<ProjectileMotion>(projectile);
		Assert.IsTrue(afterSecond.RedirectDirection.X > 0.99f,
			"弹射方向必须是 +X（指向 C）；若变成 -X 说明弹回了刚打过的 A，实际 X=" + afterSecond.RedirectDirection.X);
		Assert.AreEqual(1, world.Get<TargetCombatStats>(c).BounceHits,
			"第 2 步应把 C 记为弹射目标（C.BounceHits=1）");
		Assert.AreEqual(0, world.Get<TargetCombatStats>(a).BounceHits,
			"A 已在命中历史里，绝不能再次被选为弹射目标（A.BounceHits 必须保持 0）");
		Assert.AreEqual(0, afterSecond.BounceLeft, "弹射两次后 BounceLeft 必须归零");

		// 第 3 步：搬到 C，配额耗尽后子弹置死。
		MoveProjectile(world, projectile, new Vector3(6f, 0f, 0f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第三帧应命中 C 一次");
		Assert.AreEqual(c, hits.Records[0].Target, "第三帧命中记录必须是 C");
		Assert.IsTrue(world.Get<DeathState>(projectile).IsDead,
			"弹射与穿透配额都用尽后，命中必须让子弹置死（否则它会继续飞并反复命中）");
	}

	/// <summary>
	/// <b>命中历史挡住重打</b>：PierceLeft=2、BounceLeft=0；A(0,0,0)、B(0,0,5)。
	/// 打 A、再打 B、再搬回 A 时，A 已在命中历史里，不得再产生命中，且子弹仍存活。
	/// 若历史去重失效，子弹会把 A 再打一遍（hits.Count 变 1），表现为穿透弹在同一目标上重复结算伤害。
	/// </summary>
	[TestMethod]
	public void HitHistory_PreventsRehittingAlreadyHitTarget()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, bounce: 0, pierce: 2);
		Entity a = CreateMonster(world, Vector3.Zero);
		Entity b = CreateMonster(world, new Vector3(0f, 0f, 5f));

		var hits = new HitBuffer();
		var pool = new TargetPool();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new TargetPoolSystem(pool), -1);
		pipeline.Add(new HitDetectionSystem(hits, pool), 0);
		world.Commands.Flush();

		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第一帧应命中 A 一次");
		Assert.AreEqual(a, hits.Records[0].Target, "第一帧命中记录必须是 A");
		Assert.AreEqual(1, world.Get<ProjectileMotion>(projectile).HitHistoryCount,
			"命中 A 后命中历史里应有 1 条记录");

		MoveProjectile(world, projectile, new Vector3(0f, 0f, 5f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第二帧应命中 B 一次");
		Assert.AreEqual(b, hits.Records[0].Target, "第二帧命中记录必须是 B");
		Assert.AreEqual(2, world.Get<ProjectileMotion>(projectile).HitHistoryCount,
			"命中 A、B 后命中历史里应有 2 条记录");

		MoveProjectile(world, projectile, Vector3.Zero);
		Step(world, pipeline, hits);
		Assert.AreEqual(0, hits.Count,
			"第三帧搬回 A 时，A 已在命中历史里，绝不能再次命中（否则穿透弹会重复结算伤害）");
		Assert.IsFalse(world.Get<DeathState>(projectile).IsDead,
			"没有新的命中就不该消耗配额，子弹必须仍然存活");
	}
}
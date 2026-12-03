using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>命中策略（<see cref="ProjectileHitPolicy"/>）的端到端行为表</b>：一颗子弹按策略命中之后
/// 到底会发生什么（继续飞 / 改向 / 爆炸 / 链式 / 掉头 / 消失 / 完全不碰）。
/// <para>
/// <b>为什么不复用别处的手搓管线</b>：命中策略的正确性横跨三个系统 ——
/// <see cref="ProjectileMotionSystem"/>（推进 + 到期爆炸投递）、
/// <see cref="HitDetectionSystem"/>（几何命中 + 记账 + 范围请求投递）、
/// <see cref="AreaDamageSystem"/>（范围请求展开成命中记录）。
/// 只测其中一个，永远看不到「投递了但没人消费」这种静默失效。这里用最小三系统管线，
/// 让每条策略都跑一遍真实执行顺序。
/// </para>
/// <para>
/// <b>管线之外刻意不装的系统</b>：<see cref="DamageResolutionSystem"/>（伤害结算）与
/// <see cref="ImpactEventSystem"/>（命中表现）。本文件只断言 <see cref="HitBuffer"/> 里的记录，
/// 不关心血量与特效；<c>ImpactEventSystem</c> 不装是因为它会清空命中缓冲，而这里需要读到记录。
/// 代价是命中缓冲的「本帧语义」必须由本文件的 <see cref="Step"/> 自己维护（每帧读完即清）。
/// </para>
/// <para>
/// <b>几何基线</b>：所有子弹沿 +X 从原点出发，速度 10 m/s、<see cref="Dt"/> = 1/60，
/// 即每帧前进约 0.167 m；子弹半径 0.1、靶子半径 0.5，故接触发生在靶子 x - 0.6 附近。
/// 侧向靶子一律放在 z 方向 ≥ 1 m，保证不会被弹体直接扫到（只可能被范围效果命中）。
/// </para>
/// </summary>
[TestClass]
public sealed class HitPolicyTests
{
	/// <summary>固定步长（与生产 FixedUpdate 的 60Hz 对齐）。</summary>
	private const float Dt = 1f / 60f;

	// ─────────────────────────────────────────────────────────────
	// a) Single：打中一次即消失
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 默认策略 <see cref="ProjectileHitPolicy.Single"/>：命中的那一发就是最后一发。
	/// <para>
	/// 钉的是「命中后必须死」：如果 <c>ConsumeHit</c> 的 Single 分支退化成什么都不做，
	/// 子弹会继续飞、并在后续帧与同一目标重叠 —— 由于 <c>LastHitTarget</c> 会挡住同目标连击，
	/// 直接症状不是「多次伤害」而是「子弹永远不死」。所以这里同时断言命中数恰好为 1 与子弹已死。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Single_HitOnce_ThenDespawned()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity target = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity bullet = SpawnProjectile(world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Single);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(1, CountOn(seen, target),
			"Single 子弹必须恰好命中目标 1 次（多于 1 = 命中后没有停止，LastHitTarget 屏障失效）");
		Assert.IsTrue(IsDead(world, bullet),
			"Single 子弹命中后必须立刻死亡（否则会带着『已经打不动任何人』的状态飞完全程）");
		Assert.AreEqual(DeathCause.Despawned, DeathStateOf(world, bullet).Cause,
			"Single 的死亡原因是主动回收 Despawned，不是 Expired");
	}

	// ─────────────────────────────────────────────────────────────
	// b) Bounce：折向半径内最近的另一个目标并消耗配额
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/>：第一次命中后不消失，而是改向半径内最近的敌对目标，
	/// 并把 <see cref="ProjectileMotion.BounceLeft"/> 减 1。
	/// <para>
	/// 两个靶子刻意一前一后：第一个在 +X、第二个在 +X 偏 +Z，于是「改向」在数值上可验证为
	/// <see cref="ProjectileMotion.LaunchDirection"/> 的 X、Z 同时为正；同时断言配额从 3 减到 2。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Bounce_RedirectsToNearestAndConsumesQuota()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity first = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity second = SpawnTarget(world, new Vector3(3f, 0f, 2f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 8f);

		var seen = new List<HitRecord>();
		bool firstHitCaptured = false;

		for (int f = 0; f < 300; f++)
		{
			int before = seen.Count;
			Step(world, pipeline, hits, seen);

			if (!firstHitCaptured && seen.Count > before)
			{
				ProjectileMotion motion = world.Get<ProjectileMotion>(bullet);
				Assert.AreEqual(2, motion.BounceLeft,
					"Bounce 首次命中后配额必须 3→2（没减 = 弹跳次数无限；减多了 = 一次命中扣多次）");
				Assert.IsFalse(motion.PierceSpent,
					"Bounce 首次命中后不应置 PierceSpent（配额还有 2 次，子弹应继续飞）");

				bool aimedAtSecond = motion.LaunchDirection.X > 0f && motion.LaunchDirection.Z > 0f;
				Assert.IsTrue(motion.RedirectRequested || aimedAtSecond,
					"Bounce 首次命中后必须请求改向，且方向应指向 +X/+Z 的第二个靶子"
					+ "（方向未改 = 子弹沿原轨迹飞走，弹跳策略退化成穿透）");
				firstHitCaptured = true;
			}

			if (IsDead(world, bullet))
			{
				break;
			}
		}

		Assert.IsTrue(firstHitCaptured, "Bounce 子弹必须至少命中一次（第一次命中都没发生，后续断言无意义）");
		Assert.IsTrue(CountOn(seen, second) >= 1,
			"Bounce 子弹必须命中改向后的第二个靶子（只中第一个 = 没有真正折向）");
		Assert.IsTrue(IsDead(world, bullet),
			"Bounce 配额耗尽后子弹必须死亡（一直活着 = 弹跳次数没有上限）");
	}

	// ─────────────────────────────────────────────────────────────
	// c) Bounce：半径内没有下一个目标 → 本次命中即结束
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/> 的退化情形：<see cref="ProjectileMotion.BounceRadius"/>
	/// 内找不到下一个敌对目标时，这一发命中就是最后一发。
	/// <para>
	/// 半径故意设成 1 m：唯一的靶子就在命中点旁，但它是「刚打中的那个」必须被排除，
	/// 于是结果必须是「死亡」而不是「原地弹回同一只怪」。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Bounce_NoTargetWithinRadius_DiesAfterHit()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity only = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 1f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.IsTrue(IsDead(world, bullet),
			"BounceRadius 内没有下一个目标时，命中后子弹必须死亡"
			+ "（原地弹回同一只怪 = 没有排除 LastHitTarget，会无限自弹）");
		Assert.AreEqual(1, CountOn(seen, only),
			"唯一的靶子应被命中恰好 1 次（多次 = 弹回了同一只怪）");
	}

	// ─────────────────────────────────────────────────────────────
	// c2) Bounce：锁定目标阵亡 → 半径内重选另一个
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/> 的<b>目标锁失效重选</b>：首次命中锁定了侧方目标之一后，
	/// 把被锁定的那只杀死 —— 推进系统应在半径内重选另一个，而不是追着尸体飞或直接放弃。
	/// <para>
	/// 两个目标刻意放在 z=±6（都在半径 12 内），这样「重选」在数值上表现为「另一个目标被命中」，
	/// 而不是碰巧打了原来那只。首个目标在 +X 1.5，命中发生在 x≈0.9，此时锁定目标还没被打到。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Bounce_RetargetsWhenLockedTargetDies()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity first = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity sidePositive = SpawnTarget(world, new Vector3(2f, 0f, 6f));
		Entity sideNegative = SpawnTarget(world, new Vector3(2f, 0f, -6f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 12f);

		var seen = new List<HitRecord>();

		// 飞到首个目标并命中 —— 首中前 Bounce 不抢锁（BounceCommitted=false），首中后才由
		// TryRedirectBounce 写锁；因此必须等 first 被命中再读锁，不能只等 LockedTarget 非 None。
		Entity locked = Entity.None;
		for (int f = 0; f < 60; f++)
		{
			Step(world, pipeline, hits, seen);
			if (CountOn(seen, first) >= 1)
			{
				locked = world.Get<ProjectileMotion>(bullet).LockedTarget;
				break;
			}
		}

		Assert.IsFalse(locked.IsNone,
			"Bounce 首次命中后必须在半径内锁定下一个目标"
			+ "（未锁定 = 目标扫描没跑，或 Team 仍是 Neutral 导致敌我判据恒假）");

		bool lockedIsPositive = SameEntity(locked, sidePositive);
		bool lockedIsNegative = SameEntity(locked, sideNegative);
		Assert.IsTrue(lockedIsPositive || lockedIsNegative,
			"锁定目标必须是两个侧方靶子之一（锁到了别的实体 = 扫描半径 / 排除逻辑不对）");
		Entity other = lockedIsPositive ? sideNegative : sidePositive;

		// 杀死被锁定的那个：后续步应在半径内重选到另一个。
		world.Set(locked, new DeathState { IsDead = true, Cause = DeathCause.Damaged, DiedStep = 1 });
		world.Commands.Flush();

		for (int f = 0; f < 120 && CountOn(seen, other) == 0 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.IsTrue(CountOn(seen, other) >= 1,
			"锁定目标阵亡后必须在半径内重选并命中另一个目标"
			+ "（0 次 = 阵亡后没有重选，子弹沿原方向飞走 / 追着尸体）");
	}

	// ─────────────────────────────────────────────────────────────
	// c3) Bounce：锁定目标阵亡且没有备选 → 清锁沿当前方向继续
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/> 的<b>无备选退化</b>：锁定目标阵亡、半径内又没有第三个目标时，
	/// 子弹必须清锁并沿当前方向继续飞 —— 既不停在原地，也不追尸体、更不因此立即死亡。
	/// </summary>
	[TestMethod]
	public void Bounce_NoReplacement_ContinuesStraight()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity first = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity second = SpawnTarget(world, new Vector3(2f, 0f, 5f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 12f);

		var seen = new List<HitRecord>();

		// 等首个目标被命中（首中后锁才会指向唯一的第二个目标）。
		Entity locked = Entity.None;
		for (int f = 0; f < 60; f++)
		{
			Step(world, pipeline, hits, seen);
			if (CountOn(seen, first) >= 1)
			{
				locked = world.Get<ProjectileMotion>(bullet).LockedTarget;
				break;
			}
		}

		Assert.IsTrue(SameEntity(locked, second),
			"首次命中后应锁定唯一的第二个目标（没锁上 = 目标扫描不工作）");

		// 杀死唯一的备选目标，此后没有任何可重选对象。
		world.Set(second, new DeathState { IsDead = true, Cause = DeathCause.Damaged, DiedStep = 1 });
		world.Commands.Flush();

		float xBefore = world.Get<Transform3>(bullet).Position.X;
		for (int f = 0; f < 20; f++)
		{
			Step(world, pipeline, hits, seen);
		}

		ProjectileMotion motion = world.Get<ProjectileMotion>(bullet);
		Assert.IsFalse(IsDead(world, bullet),
			"目标阵亡且没有备选时子弹不应立即死亡（应沿当前方向继续飞）");
		Assert.IsTrue(motion.LockedTarget.IsNone,
			"没有备选目标时必须清锁（仍非 None = 还在追尸体）");
		Assert.IsTrue(world.Get<Transform3>(bullet).Position.X > xBefore,
			"没有备选目标时必须沿当前方向继续前进（X 不增 = 停在原地 / 追尸体）");
	}

	// ─────────────────────────────────────────────────────────────
	// c4) Bounce：锁定移动目标 → 瞄准点带提前量，能追上
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/> 的<b>移动目标跟踪</b>：目标持续沿 +Z 移动，
	/// 瞄准点必须带 <see cref="ProjectileTargeting.AimPoint"/> 的提前量，才能追上而不是飞向旧位置。
	/// <para>
	/// 目标带 <see cref="Velocity"/>（0,0,6）：无提前量时子弹会在约 0.3 秒后到达目标的初始位置，
	/// 而目标已沿 +Z 移开约 1.8 米（远超靶子半径 0.5），必然打空。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Bounce_TracksMovingTarget()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity first = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity moving = SpawnTarget(world, new Vector3(2f, 0f, 3f));
		world.Set(moving, new Velocity { Linear = new Vector3(0f, 0f, 6f), Angular = Vector3.Zero });
		world.Commands.Flush();

		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 12f);

		var seen = new List<HitRecord>();
		const float zSpeed = 6f;

		// 阶段一：飞到首个目标并命中（首中后锁才指向移动目标）。
		Entity locked = Entity.None;
		for (int f = 0; f < 60; f++)
		{
			Step(world, pipeline, hits, seen);
			if (CountOn(seen, first) >= 1)
			{
				locked = world.Get<ProjectileMotion>(bullet).LockedTarget;
				break;
			}
		}

		Assert.IsTrue(SameEntity(locked, moving), "首次命中后应锁定移动中的第二个目标");

		// 阶段二：锁定之后每帧在 Step 之前把目标往前推 velocity*Dt（模拟真实移动）。
		for (int f = 0; f < 120 && CountOn(seen, moving) == 0 && !IsDead(world, bullet); f++)
		{
			Transform3 transform = world.Get<Transform3>(moving);
			transform.Position += new Vector3(0f, 0f, zSpeed * Dt);
			world.Set(moving, transform);
			world.Commands.Flush();

			Step(world, pipeline, hits, seen);
		}

		Assert.IsTrue(CountOn(seen, moving) >= 1,
			"锁定目标持续移动时必须靠提前量追上并命中"
			+ "（0 次 = 瞄准点没有加提前量，只会飞向旧位置）");
	}

	// ─────────────────────────────────────────────────────────────
	// d) Splash：范围伤害排除主目标，只溅射周围
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Splash"/>：主目标吃直接命中，周围目标按
	/// <see cref="ProjectileMotion.AreaDamageScale"/> 缩放后吃范围伤害。
	/// <para>
	/// 摆位：主目标在 (2,0,0)、副目标在 (2,0,1)（1 m 旁）、远处目标在 (2,0,10)。
	/// <see cref="ProjectileMotion.AreaRadius"/> = 2 时副目标在范围内、远处目标在范围外。
	/// 断言副目标伤害恰为 2（=4 × 0.5）而不是 4，才能证明缩放系数真的被读、且只乘了一次。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Splash_AddsAreaDamageExcludingDirectTarget()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity main = SpawnTarget(world, new Vector3(2f, 0f, 0f));
		Entity sub = SpawnTarget(world, new Vector3(2f, 0f, 1f));
		Entity far = SpawnTarget(world, new Vector3(2f, 0f, 10f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Splash,
			areaRadius: 2f, areaScale: 0.5f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(1, CountOn(seen, main),
			"Splash 主目标应恰好收到 1 条直接命中记录（多 = 溅射又打了一次主目标，双倍伤害）");
		Assert.AreEqual(4f, DamageOn(seen, main),
			"Splash 主目标吃直接伤害 4（被范围倍率乘过 = 直接伤害不该受 AreaDamageScale 影响）");
		Assert.AreEqual(1, CountOn(seen, sub),
			"Splash 副目标（1 m 旁）应收到 1 条范围命中记录（0 = 范围请求没被 AreaDamageSystem 展开）");
		Assert.AreEqual(2f, DamageOn(seen, sub),
			"Splash 副目标伤害必须为 2（= 4 × AreaDamageScale 0.5；为 4 = 缩放没生效，为 0 = 倍率被乘了两次）");
		Assert.AreEqual(0, CountOn(seen, far),
			"Splash 远处目标（10 m）在半径 2 之外，不应收到任何记录（命中 = 范围半径没被读）");
	}

	// ─────────────────────────────────────────────────────────────
	// e) Explode：命中时不写直接记录，只由范围结算打主目标一次
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Explode"/>：命中即在接触点爆炸，主目标只吃**一次**爆炸伤害。
	/// <para>
	/// 这是最容易写错的双倍伤害点：命中检测若照常写直接记录、范围请求又不排除主目标，
	/// 主目标会吃 <c>4 + 4 = 8</c>。正确实现是落地直接记录，让爆炸把它们合并成一条。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Explode_Hit_NoDirectRecord_AreaIncludesMainTarget()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity main = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Explode,
			areaRadius: 3f, areaScale: 1f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(1, seen.Count,
			"Explode 命中应只产生 1 条命中记录（2 条 = 直接记录与爆炸记录重复，主目标会吃双倍伤害）");
		Assert.AreEqual(main.Index, seen[0].Target.Index,
			"Explode 唯一的命中记录必须指向主目标（爆炸中心就在接触点，主目标不可能在范围外）");
		Assert.AreEqual(4f, seen[0].Damage,
			"Explode 主目标伤害必须为 4（8 = 直接命中 + 爆炸各结算了一次）");
	}

	// ─────────────────────────────────────────────────────────────
	// f) Explode：射程到期在最终位置爆炸
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Explode"/> 的另一种引爆方式：**没有碰到任何目标**，
	/// 飞完 <see cref="ProjectileMotion.RangeMeters"/> 后在最终位置爆炸。
	/// <para>
	/// 靶子放在 (1,0,1) —— 偏离弹道、不会被直接命中，但离爆炸点（x≈1）只有 1 m，
	/// 在半径 3 之内。断言它收到伤害，才能证明「到期爆炸」这条路径（推进系统投递请求）
	/// 与命中爆炸走的是同一套范围结算。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Explode_OnExpiry_DamagesNearFinalPosition()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity target = SpawnTarget(world, new Vector3(1f, 0f, 1f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 1f, ProjectileHitPolicy.Explode,
			areaRadius: 3f, areaScale: 1f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 60 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.IsTrue(IsDead(world, bullet),
			"射程 1 m 的 Explode 子弹必须在约 6 帧后到期死亡（不死 = 到期判定没读 RangeMeters）");
		Assert.IsTrue(CountOn(seen, target) >= 1,
			"射程到期时必须在最终位置投递范围伤害：靶子离爆炸点 1 m、在半径 3 内，应被命中"
			+ "（0 条 = 到期爆炸请求没有投递，或推进系统没把请求交给 AreaDamageSystem）");
		Assert.AreEqual(4f, DamageOn(seen, target),
			"到期爆炸对范围内目标的伤害必须为 4（0 = 没结算，8 = 被乘了两次倍率）");
	}

	// ─────────────────────────────────────────────────────────────
	// g) Chain：命中后只传递给最近的 N 个目标，不重复打主目标
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Chain"/>：主目标吃直接命中，随后按距离从近到远
	/// 只追加 <see cref="ProjectileMotion.ChainLeft"/> 个范围命中。
	/// <para>
	/// 摆位：主目标 (2,0,0)，三个副目标在 z=1.5 / 2.5 / 3.5。半径 5 覆盖全部四个，
	/// 但 <c>ChainLeft=2</c> 只允许取最近的两个（z=1.5、2.5）。故总数必须恰为 3 条，
	/// 且主目标只出现一次 —— 这同时钉住「按距离排序取前 N」与「排除主目标」两件事。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Chain_HitsNearestNExcludingDirectTarget()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity main = SpawnTarget(world, new Vector3(2f, 0f, 0f));
		Entity s1 = SpawnTarget(world, new Vector3(2f, 0f, 1.5f));
		Entity s2 = SpawnTarget(world, new Vector3(2f, 0f, 2.5f));
		Entity s3 = SpawnTarget(world, new Vector3(2f, 0f, 3.5f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Chain,
			areaRadius: 5f, areaScale: 1f, chainLeft: 2);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(3, seen.Count,
			"Chain 总命中数必须为 3（1 条直接 + ChainLeft=2 条链式）。"
			+ "为 4 = MaxTargets 没生效打了全部；为 5 = 主目标又被链式打了一次");
		Assert.AreEqual(1, CountOn(seen, main),
			"Chain 主目标只应出现 1 次（2 次 = 范围请求没排除主目标，双倍伤害）");
		int chained = CountOn(seen, s1) + CountOn(seen, s2) + CountOn(seen, s3);
		Assert.AreEqual(2, chained,
			"Chain 只应追加 2 个最近目标（" + chained.ToString()
			+ " 个 = ChainLeft 没有被当作上限；0 个 = 链式请求没被展开）");
	}

	// ─────────────────────────────────────────────────────────────
	// h) Return：去程命中掉头，回程命中即死
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Return"/>：第一次命中后掉头（<see cref="ProjectileMotion.Returning"/>），
	/// 回程再命中才死亡。
	/// <para>
	/// 断言分两段：首次命中后必须「已进入返程 + 发射方向翻到 -X + 未耗尽」，
	/// 继续推进后必须能打中位于 -X 的回程靶子。只断言第一段会漏掉「方向翻了但速度没翻」
	/// （<c>RedirectRequested</c> 没被推进系统落地）—— 那种子弹会继续往 +X 飞。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Return_FlipsAndKillsOnSecondHit()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity outbound = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity returnTarget = SpawnTarget(world, new Vector3(-3f, 0f, 0f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 10f, ProjectileHitPolicy.Return);

		var seen = new List<HitRecord>();
		bool flipped = false;

		for (int f = 0; f < 400; f++)
		{
			int before = seen.Count;
			Step(world, pipeline, hits, seen);

			if (!flipped && seen.Count > before)
			{
				ProjectileMotion motion = world.Get<ProjectileMotion>(bullet);
				Assert.IsTrue(motion.Returning,
					"Return 首次命中后必须置 Returning（否则这一发会在去程直接结束，回不来）");
				Assert.IsLessThan(0f, motion.LaunchDirection.X,
					"Return 首次命中后发射方向必须翻到 -X（未翻转 = 掉头分支没被执行）");
				Assert.IsFalse(motion.PierceSpent,
					"Return 首次命中后不应置 PierceSpent（回程还要再打一次，现在不能死）");
				flipped = true;
			}

			if (IsDead(world, bullet))
			{
				break;
			}
		}

		Assert.IsTrue(flipped, "Return 子弹必须命中去程靶子（连第一次命中都没发生，后续断言无意义）");
		Assert.IsTrue(CountOn(seen, returnTarget) >= 1,
			"Return 子弹必须打中位于 -X 的回程靶子（0 = 方向翻了但速度没翻，或掉头后立刻死亡）");
		Assert.IsTrue(CountOn(seen, outbound) >= 1,
			"Return 子弹必须命中位于 +X 的去程靶子");
		Assert.IsTrue(IsDead(world, bullet),
			"Return 子弹回程命中后必须死亡（一直活着 = 回程命中没有置 PierceSpent）");
	}

	// ─────────────────────────────────────────────────────────────
	// i) Ignore：完全不参与碰撞
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Ignore"/>：纯视觉 / 传送门类子弹，不与任何目标发生碰撞。
	/// <para>
	/// 靶子正挡在弹道上：若 <see cref="HitDetectionSystem.CanStillHit"/> 忘了对 Ignore 提前返回 false，
	/// 子弹会照常命中并被记成一条记录。断言 20 帧后「0 条记录 + 仍存活」。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Ignore_NeverHits()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity target = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Ignore);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 20; f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(0, seen.Count,
			"Ignore 子弹不应产生任何命中记录（" + seen.Count.ToString()
			+ " 条 = CanStillHit 没有对 Ignore 提前返回 false，撞上了弹道上的靶子）");
		Assert.AreEqual(0, CountOn(seen, target),
			"Ignore 子弹不应命中弹道正前方的靶子");
		Assert.IsFalse(IsDead(world, bullet),
			"Ignore 子弹在 20 帧内不应死亡（它没有参与任何碰撞，也不该被命中逻辑置死）");
	}

	// ─────────────────────────────────────────────────────────────
	// j) 尸体过滤：已死亡实体不参与命中收集
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Bounce"/> 的<b>尸体过滤</b>：弹道上摆一具尸体、更远处摆一个活靶，
	/// 命中检测的目标收集必须跳过 <see cref="DeathState.IsDead"/> —— 否则尸体被当成一次几何命中，
	/// 白白消耗一次弹射配额，子弹连活靶都没碰到就提前结束。
	/// <para>
	/// 断言的是「尸体 0 条记录 + 活靶至少 1 条」：只断言后者会漏掉「打中尸体又改向到活靶」这条
	/// 侥幸路径（配额被多扣一次，仍可能命中活靶）。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Bounce_DoesNotHitCorpse()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity corpse = SpawnTarget(world, new Vector3(1.0f, 0f, 0f));
		world.Set(corpse, new DeathState { IsDead = true, Cause = DeathCause.Damaged, DiedStep = 1 });
		world.Commands.Flush();

		Entity live = SpawnTarget(world, new Vector3(3.0f, 0f, 0f));
		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Bounce,
			bounceLeft: 3, bounceRadius: 12f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 120 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(0, CountOn(seen, corpse),
			"尸体不应产生任何命中记录（有记录 = 目标收集没跳过 DeathState.IsDead，会白耗一次弹射配额）");
		Assert.IsTrue(CountOn(seen, live) >= 1,
			"活靶仍应被命中（0 次 = 子弹被尸体拦下改向到别处，或命中收集把尸体误当有效目标）");
	}

	/// <summary>
	/// <see cref="ProjectileHitPolicy.Splash"/> 的<b>尸体过滤</b>：范围伤害展开时同样只能命中活体。
	/// <para>
	/// 主靶在 (1.5,0,0)、尸体在 (1.5,0,1)（1 m 旁，就在半径 3 内）。若 <see cref="AreaDamageSystem"/>
	/// 不跳过尸体，会多出一条指向尸体的 <see cref="HitRecord"/>，断言 0 就是钉住这条范围侧过滤。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Splash_DoesNotHitCorpse()
	{
		using var world = new World();
		var hits = new HitBuffer();
		var areas = new AreaDamageBuffer();
		SystemPipeline pipeline = BuildPipeline(world, hits, areas);

		Entity main = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity corpse = SpawnTarget(world, new Vector3(1.5f, 0f, 1.0f));
		world.Set(corpse, new DeathState { IsDead = true, Cause = DeathCause.Damaged, DiedStep = 1 });
		world.Commands.Flush();

		Entity bullet = SpawnProjectile(
			world, Vector3.Zero, speed: 10f, range: 100f, ProjectileHitPolicy.Splash,
			areaRadius: 3f, areaScale: 1f);

		var seen = new List<HitRecord>();
		for (int f = 0; f < 30 && !IsDead(world, bullet); f++)
		{
			Step(world, pipeline, hits, seen);
		}

		Assert.AreEqual(1, CountOn(seen, main),
			"Splash 主目标应恰好收到 1 条直接命中记录（多 = 溅射又打了一次主目标）");
		Assert.AreEqual(0, CountOn(seen, corpse),
			"范围内尸体不应收到任何命中记录（有记录 = AreaDamageSystem 展开时没跳过 DeathState.IsDead）");
	}

	// ─────────────────────────────────────────────────────────────
	// 管线与夹具
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 建最小三系统管线（顺序即契约）：推进 → 命中检测 → 范围展开。
	/// <para>
	/// <see cref="HitDetectionSystem"/> 标记了 <c>[UpdateAfter(typeof(ProjectileMotionSystem))]</c>，
	/// <see cref="AreaDamageSystem"/> 标记了 <c>[UpdateAfter(typeof(HitDetectionSystem))]</c>，
	/// 这里的显式序号与那些特性一致 —— 两条约束只要有一条不满足，命中会晚一帧、范围请求会看不到。
	/// </para>
	/// </summary>
	private static SystemPipeline BuildPipeline(World world, HitBuffer hits, AreaDamageBuffer areas)
	{
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new ProjectileMotionSystem(CapabilityTestKit.EmptyIndex(), new ProjectileExpireBuffer(), areas), 0);
		pipeline.Add(new HitDetectionSystem(hits, areas), 1);
		pipeline.Add(new AreaDamageSystem(hits, areas), 2);
		pipeline.Build();
		return pipeline;
	}

	/// <summary>
	/// 推进一帧：执行 → 读命中记录 → 清空命中缓冲 → 提交命令。
	/// <para>
	/// <b>为什么读完要立刻清</b>：<see cref="HitBuffer"/> 是「本帧」语义，生产里由
	/// <see cref="ImpactEventSystem"/> 负责清空；本管线不装它，清空责任就落到这里。
	/// 不清的话下一帧会把旧记录当成新命中重复累加，断言全乱。
	/// </para>
	/// </summary>
	private static void Step(World world, SystemPipeline pipeline, HitBuffer hits, List<HitRecord> sink)
	{
		pipeline.Execute(Dt);

		ReadOnlySpan<HitRecord> records = hits.Records;
		for (int i = 0; i < records.Length; i++)
		{
			sink.Add(records[i]);
		}

		hits.Clear();
		world.Commands.Flush();
	}

	/// <summary>造一个敌对的受击靶子（能被打，且完全免疫击退以免布景漂移）。</summary>
	private static Entity SpawnTarget(World world, Vector3 at)
	{
		Entity target = world.Create(
			new Transform3 { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Hurtbox { Radius = 0.5f, Height = 1f },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new Health { Current = 100f, Max = 100f });
		// 击退抵抗 1 = 完全免疫：本文件测命中策略，靶子被推走会让几何布景失真。
		world.Set(target, new IncomingDamage { KnockbackResistance = 1f, LastAttacker = Entity.None });
		world.Set(target, new DeathState { IsDead = false, Cause = DeathCause.None });
		world.Commands.Flush();
		return target;
	}

	/// <summary>造一颗沿 +X 直飞的子弹，命中策略与相关配额全部显式给出（不依赖任何英雄数据表）。</summary>
	private static Entity SpawnProjectile(
		World world,
		Vector3 at,
		float speed,
		float range,
		ProjectileHitPolicy policy,
		int pierceLeft = 0,
		int bounceLeft = 0,
		float bounceRadius = 0f,
		float areaRadius = 0f,
		float areaScale = 0f,
		int chainLeft = 0)
	{
		var forward = Vector3.UnitX;
		Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(forward.X, forward.Z));
		Entity bullet = world.Create(
			new Transform3 { Position = at, Rotation = rotation, Scale = Vector3.One },
			new Velocity { Linear = forward * speed, Angular = Vector3.Zero },
			new Team { Value = TeamId.Player });

		world.Set(bullet, new ProjectileMotion
		{
			Mode = Game.Core.Content.ProjectileMotionKind.Straight,
			BaseSpeed = speed,
			RangeMeters = range,
			LaunchDirection = forward,
			// 出生点必须显式写：缺省 (0,0,0) 会让首帧扫掠出一条「世界原点 → 出生点」的幽灵线段。
			PreviousPosition = at,
			HitPolicy = policy,
			PierceLeft = pierceLeft,
			BounceLeft = bounceLeft,
			BounceRadius = bounceRadius,
			AreaRadius = areaRadius,
			AreaDamageScale = areaScale,
			ChainLeft = chainLeft,
			LastHitTarget = Entity.None,
			// 阵营与目标锁必须显式写：Team 默认 Neutral 会让 IsHostileTo 恒 false（锁不上任何目标），
			// LockedTarget 默认 default(Entity) 会与 0 号槽撞值（红线 15 的同一形状）。
			Team = TeamId.Player,
			LockedTarget = Entity.None,
		});

		world.Set(bullet, new Hurtbox { Radius = 0.1f, Height = 0f });
		world.Set(bullet, new DamageProfile
		{
			Amount = 4f,
			Type = DamageType.Kinetic,
			CriticalMultiplier = 1f,
			SourceWeaponSlot = DamageProfile.NoSourceWeapon,
			// 不播命中表现：default 的 0 是特效表合法槽位，必须显式写 NoneSlot（红线 15）。
			EffectSlot = ContentIndex.NoneSlot,
			HitStopMs = 0f,
			ShakeIntensity = 0f,
		});
		world.Set(bullet, new Lifespan { RemainingSeconds = 10f, TotalSeconds = 10f, ExpireCause = DeathCause.Expired });
		// Source = None：没有真实射手，命中检测就不会跳过任何目标（避免槽位号碰巧相同的误跳过）。
		world.Set(bullet, new SpawnTrace { Reason = SpawnReason.Fired, Capabilities = Capability.Bullet, Source = Entity.None });
		world.Set(bullet, DeathResolution.Alive(bullet));
		world.Commands.Flush();
		return bullet;
	}

	/// <summary>该槽位上的命中记录条数（按 (Index, Generation) 比较，槽位复用不会串号）。</summary>
	private static int CountOn(List<HitRecord> records, Entity target)
	{
		int count = 0;
		for (int i = 0; i < records.Count; i++)
		{
			if (SameEntity(records[i].Target, target))
			{
				count++;
			}
		}
		return count;
	}

	/// <summary>取该槽位上的第一条命中记录伤害（没有则返回 <see cref="float.NaN"/>）。</summary>
	private static float DamageOn(List<HitRecord> records, Entity target)
	{
		for (int i = 0; i < records.Count; i++)
		{
			if (SameEntity(records[i].Target, target))
			{
				return records[i].Damage;
			}
		}
		return float.NaN;
	}

	/// <summary>两个实体是否同一（槽位号 + 世代号都相同）。</summary>
	private static bool SameEntity(Entity a, Entity b) => a.Index == b.Index && a.Generation == b.Generation;

	/// <summary>读死亡状态（不装回收系统，实体死亡后仍然可读组件）。</summary>
	private static DeathState DeathStateOf(World world, Entity entity) => world.Get<DeathState>(entity);

	/// <summary>子弹是否已被判死。</summary>
	private static bool IsDead(World world, Entity entity) => DeathStateOf(world, entity).IsDead;
}
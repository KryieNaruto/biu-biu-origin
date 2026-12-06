using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T244/T246：穿透次数与弹射次数</b>。
/// <para>
/// <see cref="HitDetectionSystem"/> 命中后：先尝试弹射（<see cref="ProjectileMotion.BounceLeft"/> &gt; 0 时
/// 折向最近的未打过的敌对目标），否则按 <see cref="ProjectileMotion.PierceLeft"/> 继续，两者都用尽才置死。
/// 同一目标由 <see cref="ProjectileMotion.LastHitTarget"/> 去重，只命中一次。
/// </para>
/// <para>
/// 测试直接搭世界、只跑命中判定（弹射改向由 <see cref="ProjectileMotionSystem"/> 消费，见最后一个用例），
/// 帧间手动把子弹移到下一个目标处 —— 这样被测的只有配额逻辑，不依赖运动积分。
/// </para>
/// </summary>
[TestClass]
public sealed class PierceBounceTests
{
	private const float Dt = 1f / 60f;

	/// <summary>造一颗子弹（直飞、从 <paramref name="position"/> 出发）。</summary>
	private static Entity CreateProjectile(World world, Vector3 position, int pierce, int bounce, float range)
	{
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
				RangeMeters = range,
			});
		world.Set(projectile, new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(projectile, new Team { Value = TeamId.Player });
		world.Set(projectile, new DeathState { IsDead = false, Cause = DeathCause.None, Killer = Entity.None });
		return projectile;
	}

	/// <summary>造一个敌对受击体。</summary>
	private static Entity CreateTarget(World world, Vector3 position, float height = 1.5f)
	{
		Entity target = world.Create(
			new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None },
			new Hurtbox { Radius = 0.5f, Height = height },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One });
		// 弹射选敌的目标池按 TargetCombatStats 的存在性收集候选；与 IncomingDamage 同生。
		world.Set(target, new TargetCombatStats());
		return target;
	}

	private static HitDetectionSystem BuildPipeline(World world, HitBuffer hits, out SystemPipeline pipeline)
	{
		var pool = new TargetPool();
		var poolSystem = new TargetPoolSystem(pool);
		var detection = new HitDetectionSystem(hits, pool);
		pipeline = new SystemPipeline(world);
		pipeline.Add(poolSystem, -1);
		pipeline.Add(detection, 0);
		return detection;
	}

	/// <summary>跑一个固定步：清空上一帧命中缓冲 → 执行 → 提交死亡命令。</summary>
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

	/// <summary>PierceLeft=2：打穿 A、B 两个目标后第三发命中 C 才置死；每个目标只命中一次。</summary>
	[TestMethod]
	public void Pierce_ConsumesQuotaAcrossTargets_ThenDies()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, pierce: 2, bounce: 0, range: 0f);
		Entity a = CreateTarget(world, Vector3.Zero);
		Entity b = CreateTarget(world, new Vector3(3f, 0f, 0f));
		Entity c = CreateTarget(world, new Vector3(6f, 0f, 0f));
		var hits = new HitBuffer();
		BuildPipeline(world, hits, out SystemPipeline pipeline);
		world.Commands.Flush();

		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第一帧应命中 A。");
		Assert.AreEqual(a, hits.Records[0].Target);
		Assert.IsFalse(world.Get<DeathState>(projectile).IsDead, "还有穿透配额，子弹不能死。");
		Assert.AreEqual(1, world.Get<ProjectileMotion>(projectile).PierceLeft);

		MoveProjectile(world, projectile, new Vector3(3f, 0f, 0f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第二帧应命中 B，且 A 不能重复命中。");
		Assert.AreEqual(b, hits.Records[0].Target);
		Assert.IsFalse(world.Get<DeathState>(projectile).IsDead, "穿透配额刚用完，这一帧仍不应死。");
		Assert.AreEqual(0, world.Get<ProjectileMotion>(projectile).PierceLeft);

		MoveProjectile(world, projectile, new Vector3(6f, 0f, 0f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第三帧应命中 C。");
		Assert.AreEqual(c, hits.Records[0].Target);

		DeathState death = world.Get<DeathState>(projectile);
		Assert.IsTrue(death.IsDead, "配额用尽后必修置死。");
		Assert.AreEqual(DeathCause.Despawned, death.Cause, "主动回收的死因是 Despawned。");
	}

	/// <summary>LastHitTarget 去重：与同一目标连续重叠两帧，第二帧不得再产生命中。</summary>
	[TestMethod]
	public void LastHitTarget_DeduplicatesSameTarget()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, pierce: 5, bounce: 0, range: 0f);
		CreateTarget(world, Vector3.Zero);
		var hits = new HitBuffer();
		BuildPipeline(world, hits, out SystemPipeline pipeline);
		world.Commands.Flush();

		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第一帧应命中。");
		Assert.AreEqual(4, world.Get<ProjectileMotion>(projectile).PierceLeft);

		// 不移动：第二帧子弹仍与同一目标重叠，必须被 LastHitTarget 挡掉。
		Step(world, pipeline, hits);
		Assert.AreEqual(0, hits.Count, "同一目标连续重叠不能被重复命中。");
	}

	/// <summary>BounceLeft=1：命中 A 后折向最近的敌对目标，改向请求归一化后指向 B；到 B 后置死。</summary>
	[TestMethod]
	public void Bounce_RedirectsToNearestHostile_ThenDies()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, pierce: 0, bounce: 1, range: 10f);
		Entity a = CreateTarget(world, Vector3.Zero, height: 0.1f);
		Entity b = CreateTarget(world, new Vector3(2f, 0f, 0f), height: 0.1f);
		var hits = new HitBuffer();
		BuildPipeline(world, hits, out SystemPipeline pipeline);
		world.Commands.Flush();

		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count);
		Assert.AreEqual(a, hits.Records[0].Target);
		Assert.IsFalse(world.Get<DeathState>(projectile).IsDead, "弹射配额让子弹继续飞。");

		ProjectileMotion motion = world.Get<ProjectileMotion>(projectile);
		Assert.AreEqual(0, motion.BounceLeft, "弹射次数必须递减。");
		Assert.IsTrue(motion.HasRedirect, "命中后必须留下改向请求。");
		Vector3 direction = Vector3.Normalize(motion.RedirectDirection);
		// 真实接触点在 A 的脚底（(0,0,0)），指向 B 中心（含 Height/2 的竖直偏移），
		// 故 X 略小于 1、Y 是 Height/2 ÷ 距离 的小量。
		Assert.AreEqual(1f, direction.X, 1e-3f, "应折向 +X 上的 B。");
		Assert.AreEqual(0f, direction.Y, 0.03f);
		Assert.AreEqual(0f, direction.Z, 1e-4f);

		MoveProjectile(world, projectile, new Vector3(2f, 0f, 0f));
		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count, "第二帧应命中 B。");
		Assert.AreEqual(b, hits.Records[0].Target);

		DeathState death = world.Get<DeathState>(projectile);
		Assert.IsTrue(death.IsDead, "弹射配额用尽后命中应置死。");
		Assert.AreEqual(DeathCause.Despawned, death.Cause);
	}

	/// <summary>弹射优先选最近的候选：两个同向候选取近的那个。</summary>
	[TestMethod]
	public void Bounce_PicksNearestCandidate()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = CreateProjectile(world, Vector3.Zero, pierce: 0, bounce: 1, range: 10f);
		CreateTarget(world, Vector3.Zero, height: 0.1f);
		CreateTarget(world, new Vector3(0f, 0f, 2f), height: 0.1f);
		CreateTarget(world, new Vector3(0f, 0f, 5f), height: 0.1f);
		var hits = new HitBuffer();
		BuildPipeline(world, hits, out SystemPipeline pipeline);
		world.Commands.Flush();

		Step(world, pipeline, hits);
		Assert.AreEqual(1, hits.Count);

		ProjectileMotion motion = world.Get<ProjectileMotion>(projectile);
		Assert.IsTrue(motion.HasRedirect);
		Vector3 direction = Vector3.Normalize(motion.RedirectDirection);
		Assert.IsTrue(direction.Z > 0.99f, "应折向较近的 (0,0,2) 一侧，实际 " + direction.ToString());
		Assert.AreEqual(0f, direction.X, 1e-4f);
		// 真实接触点在 A 脚底，目标中心含 Height/2 的竖直偏移，Y 是小量而非严格 0。
		Assert.AreEqual(0f, direction.Y, 0.03f);
	}

	/// <summary>改向请求只由推进系统消费：跑一步后 HasRedirect 清掉，速度与朝向同步。</summary>
	[TestMethod]
	public void RedirectRequest_IsConsumedByMotionSystem()
	{
		using var world = new World(chunkCapacity: 64);
		Entity projectile = world.Create(
			new ProjectileMotion
			{
				Mode = ProjectileMotionKind.Straight,
				BaseSpeed = 10f,
				LaunchDirection = Vector3.UnitZ,
				PreviousPosition = Vector3.Zero,
				RedirectDirection = Vector3.UnitX,
				HasRedirect = true,
			},
			new Velocity { Linear = Vector3.UnitZ * 10f, Angular = Vector3.Zero },
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(projectile, new Lifespan
		{
			RemainingSeconds = 10f,
			TotalSeconds = 10f,
			ExpireCause = DeathCause.Expired,
		});
		world.Commands.Flush();

		var index = new ContentIndex { Name = "redirect-consumption" };
		var motionSystem = new ProjectileMotionSystem(index, new ProjectileExpireBuffer());
		var pipeline = new SystemPipeline(world);
		pipeline.Add(motionSystem, 0);

		pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
		world.Commands.Flush();

		ProjectileMotion motion = world.Get<ProjectileMotion>(projectile);
		Assert.IsFalse(motion.HasRedirect, "改向请求必须被推进系统消费掉。");
		Assert.AreEqual(1f, motion.LaunchDirection.X, 1e-4f);

		Vector3 velocity = world.Get<Velocity>(projectile).Linear;
		Assert.AreEqual(10f, velocity.X, 1e-3f, "Straight 分支不重算速度，消费点必须自己写 velocity。");
		Assert.AreEqual(0f, velocity.Y, 1e-4f);
		Assert.AreEqual(0f, velocity.Z, 1e-4f);
		Assert.IsTrue(world.Get<Transform3>(projectile).Position.X > 0f, "消费改向后本步应沿 +X 前进。");
	}
}
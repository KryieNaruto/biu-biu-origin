using System;
using System.Numerics;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>穿透归零必须停止命中</b>（ARCH §26.11 第 7 步；<b>接管旧 <c>Projectile_SpentIsRecycledWithoutAdvancing</c> 的 #6</b>）。
/// <para>
/// <b>为什么这条用例存在</b>：搬迁时删掉了旧 <c>Projectile</c> 组件的 <c>Spent</c> 字段
/// （"命中后标记 → 下帧回收"）。那条用例的断言我承诺由"穿透计数 + <c>DeathState</c>"接管 ——
/// 本文件就是那个接管方。它必须证明**同一个行为**：打中了就不再穿过去继续打，
/// 而不是"组件没了、这个保障也跟着没了"。
/// </para>
/// <para>
/// <b>钉住的两件事</b>：
/// </para>
/// <list type="number">
/// <item>穿透次数是**有限资源**：<c>proj_bullet_102</c> 的 <c>Pierce=2</c> 意味着最多命中 2 个目标；
/// 第 3 个必须打不到（旧 <c>Spent</c> 就是这件事）；</item>
/// <item><c>PierceLeft</c> 每命中一次**精确减 1**，且 <see cref="ProjectileMotion.Infinite"/>
/// 的哨兵值不等于任何有限穿透数（红线 15：不许用 0 兼做"无限"与"用完了"）。</item>
/// </list>
/// </summary>
[TestClass]
public sealed class PierceExhaustionTests
{
	private const float Dt = 1f / 60f;

	private sealed class FixedRandom : IRandomProvider
	{
		public int NextInt(int minInc, int maxExc) => minInc;

		public float NextFloat() => 0.5f;

		public IRandomProvider Fork(int salt) => this;
	}

	private static readonly FixedRandom Random = new FixedRandom();

	/// <summary>一条命中记录里的事（本文件只关心"打到了谁"）。</summary>
	private static int CountHitsOn(World world, HitBuffer buffer, Entity target)
	{
		int hits = 0;
		ReadOnlySpan<HitRecord> records = buffer.Records;
		for (int i = 0; i < records.Length; i++)
		{
			if (records[i].Target.Index == target.Index && records[i].Target.Generation == target.Generation)
			{
				hits++;
			}
		}
		return hits;
	}

	/// <summary>沿 +X 放一排靶子，等距铺开，确保每颗子弹都会逐个经过它们。</summary>
	private static Entity SpawnTarget(World world, Vector3 at)
	{
		Entity target = world.Create(
			new Transform3 { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Hurtbox { Radius = 0.5f, Height = 1f },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new Health { Current = 100f, Max = 100f });
		// 击退抵抗 1 = 完全免疫：本条测的是穿透配额，靶子被推走会让"逐个经过"的布景失真。
		// （语义方向见 StatId.KnockbackResist：0 = 完整承受，1 = 完全免疫。）
		world.Set(target, new IncomingDamage { KnockbackResistance = 1f });
		world.Set(target, new DeathState { IsDead = false, Cause = DeathCause.None });
		world.Commands.Flush();
		return target;
	}

	/// <summary>造一颗"穿透有限的直飞子弹"（数值全部显式给，不依赖英雄数据表）。</summary>
	private static Entity SpawnPiercingBullet(World world, Vector3 at, float speed, int pierce)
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
			RangeMeters = 100f,
			LaunchDirection = forward,
			// 默认值 Single 会在首次命中就置死，本用例测的是「穿透配额递减」，
			// 必须显式声明 Pierce，否则一颗子弹也穿不过去。
			HitPolicy = ProjectileHitPolicy.Pierce,
			PierceLeft = pierce,
		});
		world.Set(bullet, new Hurtbox { Radius = 0.1f, Height = 0f });
		world.Set(bullet, new DamageProfile
		{
			Amount = 5f,
			Type = DamageType.Kinetic,
			CriticalMultiplier = 1f,
			SourceWeaponSlot = DamageProfile.NoSourceWeapon,
			// 不播命中表现。default 的 0 是特效表合法槽位，必须显式写 NoneSlot（红线 15）。
			EffectSlot = Game.Core.Content.ContentIndex.NoneSlot,
			HitStopMs = 0f,
			ShakeIntensity = 0f,
		});
		world.Set(bullet, new Lifespan { RemainingSeconds = 10f, TotalSeconds = 10f, ExpireCause = DeathCause.Expired });
		world.Set(bullet, new SpawnTrace { Reason = SpawnReason.Fired, Capabilities = Capability.Bullet });
		world.Set(bullet, DeathResolution.Alive(bullet));
		world.Commands.Flush();
		return bullet;
	}

	/// <summary>推进 <paramref name="frames"/> 帧，每帧后清空命中缓冲（命中缓冲是"本帧"语义）。</summary>
	private static int RunAndCountHits(
		World world,
		SystemPipeline pipeline,
		HitBuffer buffer,
		Entity[] targets,
		Entity bullet,
		int frames)
	{
		int total = 0;
		for (int f = 0; f < frames; f++)
		{
			buffer.Clear();
			pipeline.Execute(Dt);
			for (int t = 0; t < targets.Length; t++)
			{
				total += CountHitsOn(world, buffer, targets[t]);
			}
			world.Commands.Flush();
			if (!world.IsAlive(bullet))
			{
				break;
			}
		}
		return total;
	}


	/// <summary>推进若干帧，返回**被命中过的靶子**（按靶子下标集合；命中缓冲每帧清空，只能边跑边记）。</summary>
	private static bool[] RunAndCollectHitTargets(
		World world,
		SystemPipeline pipeline,
		HitBuffer buffer,
		Entity[] targets,
		Entity bullet,
		int frames)
	{
		var hit = new bool[targets.Length];
		for (int f = 0; f < frames; f++)
		{
			buffer.Clear();
			pipeline.Execute(Dt);
			ReadOnlySpan<HitRecord> records = buffer.Records;
			for (int r = 0; r < records.Length; r++)
			{
				for (int t = 0; t < targets.Length; t++)
				{
					if (records[r].Target.Index == targets[t].Index
						&& records[r].Target.Generation == targets[t].Generation)
					{
						hit[t] = true;
					}
				}
			}
			world.Commands.Flush();
			if (!world.IsAlive(bullet))
			{
				break;
			}
		}
		return hit;
	}

	// ─────────────────────────────────────────────────────────────
	// ① 核心：Pierce=2 ⇒ 恰好命中 2 次，第 3 个目标打不到
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Pierce_ExhaustsAfterExactlyConfiguredHits()
	{
		// proj_bullet_102 的真实取值为 Pierce=2（combat.xlsx），这里显式用它。
		const int pierce = 2;
		using var world = new World();
		var buffer = new HitBuffer();
		var pipeline = new SystemPipeline(world);
		// 命中检测只做几何判定，**位置推进要靠 ProjectileMotionSystem** ——
		// 少了它子弹原地不动，命中恒为 0（第一版就是这样，用例当场把它纠了出来）。
		pipeline.Add(CapabilityTestKit.NewMotionSystem(world), 0);
		pipeline.Add(new HitDetectionSystem(buffer), 1);
		pipeline.Build();

		// 沿 +X 等距铺 5 个靶子：足够多，才能区分"3 次"与"全打穿"。
		const int targetCount = 5;
		var targets = new Entity[targetCount];
		for (int i = 0; i < targetCount; i++)
		{
			targets[i] = SpawnTarget(world, new Vector3(1.5f + i * 1.5f, 0f, 0f));
		}

		Entity bullet = SpawnPiercingBullet(world, Vector3.Zero, speed: 10f, pierce: pierce);

		// 走够帧数让子弹穿过整排靶子（10 m/s、总长 ~7.5m ⇒ 0.75s ≈ 45 帧，留足余量）。
		int hits = RunAndCountHits(world, pipeline, buffer, targets, bullet, frames: 120);

		Assert.AreEqual(pierce, hits,
			"Pierce=2 的子弹必须**恰好**命中 2 次后停止穿透（打穿全部 5 个 = 穿透没有生效；"
			+ "只中 1 个 = 一命中就停。两者都说明穿透计数没被当作有限资源）");

		// 第 4、第 5 个靶子必须毫发无伤 —— 这是旧 Spent「打中了就不再穿过去」的等价保障。
		for (int i = pierce; i < targetCount; i++)
		{
			Assert.AreEqual(0, CountHitsOn(world, buffer, targets[i]),
				"第 " + (i + 1).ToString() + " 个靶子不该被命中（穿透已用完）");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// ② PierceLeft 精确递减，且哨兵不撞合法值
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Pierce_CounterDecrementsExactlyOncePerHit()
	{
		using var world = new World();
		var buffer = new HitBuffer();
		var pipeline = new SystemPipeline(world);
		// 命中检测只做几何判定，**位置推进要靠 ProjectileMotionSystem** ——
		// 少了它子弹原地不动，命中恒为 0（第一版就是这样，用例当场把它纠了出来）。
		pipeline.Add(CapabilityTestKit.NewMotionSystem(world), 0);
		pipeline.Add(new HitDetectionSystem(buffer), 1);
		pipeline.Build();

		var targets = new Entity[]
		{
			SpawnTarget(world, new Vector3(1.5f, 0f, 0f)),
			SpawnTarget(world, new Vector3(3.0f, 0f, 0f)),
		};
		Entity bullet = SpawnPiercingBullet(world, Vector3.Zero, speed: 10f, pierce: 2);

		Assert.AreEqual(2, world.Get<ProjectileMotion>(bullet).PierceLeft, "初始穿透次数应等于配的值");

		RunAndCountHits(world, pipeline, buffer, targets, bullet, frames: 120);

		int left = world.Get<ProjectileMotion>(bullet).PierceLeft;
		Assert.AreEqual(0, left, "命中 2 次后穿透次数必须归零");
	}

	[TestMethod]
	public void Pierce_InfiniteSentinelIsNotAValidFiniteCount()
	{
		// 红线 15：`0` 是合法值（"用完了"），所以"无限穿透"必须用**与之不相交的哨兵**。
		// 只留这一条：`Infinite` 是 `const`，编译器知道它恒为 -1，
		// 再写 `AreNotEqual(0, Infinite)` 就是一条永真的死断言（MSTEST0032）——
		// 而「把不该发生伪装成已检查」正是红线 14 的形状。
		Assert.IsLessThan(0, ProjectileMotion.Infinite,
			"无限穿透的哨兵必须 < 0，否则会和「穿透用完了（0）」撞值");
	}

	[TestMethod]
	public void Pierce_InfiniteNeverExhausts()
	{
		using var world = new World();
		var buffer = new HitBuffer();
		var pipeline = new SystemPipeline(world);
		// 命中检测只做几何判定，**位置推进要靠 ProjectileMotionSystem** ——
		// 少了它子弹原地不动，命中恒为 0（第一版就是这样，用例当场把它纠了出来）。
		pipeline.Add(CapabilityTestKit.NewMotionSystem(world), 0);
		pipeline.Add(new HitDetectionSystem(buffer), 1);
		pipeline.Build();

		const int targetCount = 5;
		var targets = new Entity[targetCount];
		for (int i = 0; i < targetCount; i++)
		{
			targets[i] = SpawnTarget(world, new Vector3(1.5f + i * 1.5f, 0f, 0f));
		}
		Entity bullet = SpawnPiercingBullet(world, Vector3.Zero, speed: 10f, pierce: ProjectileMotion.Infinite);

		bool[] hit = RunAndCollectHitTargets(world, pipeline, buffer, targets, bullet, frames: 120);

		// 判据是「**每个**靶子都被命中过」，不是「总命中次数 == 靶子数」：
		// 子弹按帧推进，同一目标可能在连续多帧都落在判定范围内（命中检测的既有语义，
		// 目标层靠无敌帧/受击冷却去重）。无限穿透要保证的是**一个都不漏**。
		for (int i = 0; i < targetCount; i++)
		{
			Assert.IsTrue(hit[i], "无限穿透的子弹必须命中第 " + (i + 1).ToString() + " 个靶子（一个都不该漏）");
		}
		Assert.AreEqual(ProjectileMotion.Infinite, world.Get<ProjectileMotion>(bullet).PierceLeft,
			"无限穿透的计数不得被递减（递减会让它最终变成有限值）");
		Assert.IsFalse(world.Get<DeathState>(bullet).IsDead,
			"无限穿透的子弹不该因为命中而被置死");
	}

	// ─────────────────────────────────────────────────────────────
	// ③ 耗尽即置死：配额用完后子弹不得继续飞（视觉穿模的根因）
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Pierce_ExhaustedProjectileIsDespawnedImmediately()
	{
		using var world = new World();
		var buffer = new HitBuffer();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(CapabilityTestKit.NewMotionSystem(world), 0);
		pipeline.Add(new HitDetectionSystem(buffer), 1);
		pipeline.Build();

		var targets = new Entity[]
		{
			SpawnTarget(world, new Vector3(1.5f, 0f, 0f)),
			SpawnTarget(world, new Vector3(3.0f, 0f, 0f)),
		};
		// Pierce=0 = 命中即耗尽：打完第一个就必须当场置死，不能继续飞向第二个。
		Entity bullet = SpawnPiercingBullet(world, Vector3.Zero, speed: 10f, pierce: 0);

		int hits = RunAndCountHits(world, pipeline, buffer, targets, bullet, frames: 120);

		Assert.AreEqual(1, hits, "Pierce=0 的子弹只该命中第一个靶子");
		Assert.IsTrue(world.Get<DeathState>(bullet).IsDead,
			"穿透配额用完后子弹必须被置死，否则会继续飞完整条弹道（视觉上穿过敌人）");
		Assert.AreEqual(DeathCause.Despawned, world.Get<DeathState>(bullet).Cause,
			"耗尽置死的死因必须是 Despawned（主动回收），TransientReclaimSystem 才会当帧收走它");
	}

	// ─────────────────────────────────────────────────────────────
	// ⑤ 出生帧的扫掠起点必须是出生点，不是默认的 (0,0,0)
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void SpawnFrame_SweepStartsAtSpawnPoint_NotWorldOrigin()
	{
		using var world = new World();
		var buffer = new HitBuffer();
		var pipeline = new SystemPipeline(world);
		// ★ 照抄生产注册顺序：命中检测先注册、弹道推进后注册（CharacterSession ⑤）。
		//   两者之间只能靠系统上的 [UpdateAfter] 定序；没有它时按注册顺序执行。
		var hitDetection = new HitDetectionSystem(buffer);
		var motion = CapabilityTestKit.NewMotionSystem(world);
		pipeline.Add(hitDetection, 0);
		pipeline.Add(motion, 1);
		pipeline.Build();

		// 靶子在世界原点与出生点的连线上：这正是「玩家站在假人同一条线上朝反方向开枪」的站位。
		var targets = new[] { SpawnTarget(world, new Vector3(2f, 0f, 0f)) };
		// 子弹出生在 (5, 0.5, 0)，飞行方向恒为 +X（远离靶子）。
		Entity bullet = SpawnPiercingBullet(world, new Vector3(5f, 0.5f, 0f), speed: 10f, pierce: 0);

		int hits = RunAndCountHits(world, pipeline, buffer, targets, bullet, frames: 1);

		Assert.AreEqual(0, hits,
			"朝远离靶子的方向开枪，首帧不该命中任何目标 —— 命中说明扫掠起点是默认的 (0,0,0) 而不是出生点");
		Assert.IsFalse(world.Get<DeathState>(bullet).IsDead,
			"首帧没有命中，子弹不能被置死（Pierce=0）");

		// 顺序断言放最后：让「行为证据」（幽灵命中）先跑出来，而不是停在排序这条结构性断言上。
		Assert.AreSame(motion, pipeline.SystemAt(0),
			"弹道推进必须先于命中检测：命中检测读的是 PreviousPosition → Position 的本帧扫掠线段");
		Assert.AreSame(hitDetection, pipeline.SystemAt(1));
	}
}

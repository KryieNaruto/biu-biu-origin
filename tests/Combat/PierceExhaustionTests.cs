using System;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>子弹命中即结束</b>（T211 已删除穿透配额）：命中第一个目标后立即置死并回收，
/// 不会继续飞向下一个目标。
/// <para>
/// 文件名沿用历史（它曾经负责穿透配额），但现在只钉一件事：
/// <c>HitDetectionSystem</c> 命中后写 <see cref="DeathState"/> 且死因为
/// <see cref="DeathCause.Despawned"/>（主动回收），因此同一颗子弹不可能再命中第二个目标。
/// </para>
/// </summary>
[TestClass]
public sealed class PierceExhaustionTests
{
	private const float Dt = 1f / 60f;

	/// <summary>造一个可被命中的目标（受击状态 + 形状 + 阵营 + 位置）。</summary>
	private static Entity SpawnTarget(World world, Vector3 at)
	{
		Entity target = world.Create(
			new Transform3 { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Hurtbox { Radius = 0.5f, Height = 1f },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new IncomingDamage { KnockbackResistance = 1f });
		// 目标池按 TargetCombatStats 存在性收集候选；与 IncomingDamage 同生。
		world.Set(target, new TargetCombatStats());
		world.Commands.Flush();
		return target;
	}

	/// <summary>造一颗朝 +X 直飞的子弹（数值全部显式给，不依赖英雄数据表）。</summary>
	private static Entity SpawnBullet(World world, Vector3 at, float speed)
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
			PreviousPosition = at,
		});
		world.Set(bullet, new Hurtbox { Radius = 0.1f, Height = 0f });
		world.Set(bullet, new DamageProfile
		{
			Amount = 5f,
			Type = DamageType.Kinetic,
			CriticalMultiplier = 1f,
			SourceWeaponSlot = DamageProfile.NoSourceWeapon,
			EffectSlot = Game.Core.Content.ContentIndex.NoneSlot,
		});
		world.Set(bullet, new Lifespan { RemainingSeconds = 10f, TotalSeconds = 10f, ExpireCause = DeathCause.Expired });
		world.Set(bullet, DeathResolution.Alive(bullet));
		world.Commands.Flush();
		return bullet;
	}

	[TestMethod]
	public void Projectile_HitOnce_ThenDies()
	{
		using var world = new World();
		var buffer = new HitBuffer();
		var pool = new TargetPool();
		var pipeline = new SystemPipeline(world);
		// 位置推进靠 ProjectileMotionSystem：少了它子弹原地不动，命中恒为 0。
		pipeline.Add(CapabilityTestKit.NewMotionSystem(world), 0);
		// 弹射选敌的目标池必须排在命中检测之前重建。
		pipeline.Add(new TargetPoolSystem(pool), 0);
		pipeline.Add(new HitDetectionSystem(buffer, pool), 1);
		pipeline.Build();

		Entity first = SpawnTarget(world, new Vector3(1.5f, 0f, 0f));
		Entity second = SpawnTarget(world, new Vector3(3f, 0f, 0f));
		Entity bullet = SpawnBullet(world, Vector3.Zero, speed: 10f);

		int hits = 0;
		bool hitSecond = false;
		for (int f = 0; f < 120; f++)
		{
			buffer.Clear();
			pipeline.Execute(Dt);
			ReadOnlySpan<HitRecord> records = buffer.Records;
			for (int r = 0; r < records.Length; r++)
			{
				hits++;
				if (records[r].Target.Index == second.Index
					&& records[r].Target.Generation == second.Generation)
				{
					hitSecond = true;
				}
				Assert.AreEqual(first.Index, records[r].Target.Index, "第一次命中的必须是最近的第一个目标");
			}
			world.Commands.Flush();
			if (world.Get<DeathState>(bullet).IsDead)
			{
				break;
			}
		}

		Assert.AreEqual(1, hits, "命中一次后子弹必须停止（T211 无穿透，不该再产生第二条命中记录）");
		Assert.IsFalse(hitSecond, "子弹命中第一个目标后置死，不该飞到第二个目标");

		DeathState death = world.Get<DeathState>(bullet);
		Assert.IsTrue(death.IsDead, "命中后子弹必须立即置死");
		Assert.AreEqual(DeathCause.Despawned, death.Cause,
			"命中置死的死因必须是 Despawned（主动回收），TransientReclaimSystem 才会当帧收走它");
	}
}
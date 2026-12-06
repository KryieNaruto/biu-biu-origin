using System;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>零穿透 / 零弹射配额：子弹命中一次即结束</b>。
/// <para>
/// 旧文件是 <c>CanStillHit</c> / <c>ConsumeHit</c> 的穿透配额真值表 —— 这两个方法与穿透语义曾在 T211
/// 从 <see cref="HitDetectionSystem"/> 删除。T244/T246 又把穿透/弹射恢复为
/// <see cref="ProjectileMotion.PierceLeft"/> / <see cref="ProjectileMotion.BounceLeft"/> 配额驱动；
/// 本用例的子弹保持默认 0/0，因此判据仍是「一次命中 → 一条 <see cref="HitRecord"/> + 子弹置死」，
/// 不再有「配额表」可测，改为用真实世界跑一帧、对重叠的多个敌对目标断言「只命中一个」。
/// </para>
/// <para>
/// <b>为什么不跑第二帧</b>：置死走 <c>Commands.Set</c>，子弹实体本身要到帧末回收系统才被移除；
/// 本用例只测命中判定这一侧（<c>hits.Count == 1</c> + <see cref="DeathState"/>），
/// 实体回收由 <c>TransientReclaimSystem</c> 负责，不在这里重复验证。跑第二帧会命中一个已经置死、
/// 但尚未回收的实体，测的是回收时机而不是无穿透语义。
/// </para>
/// </summary>
[TestClass]
public sealed class HitGateTableTests
{
	private const float Dt = 1f / 60f;

	/// <summary>
	/// 一颗子弹与两个位置完全重叠的敌对目标放在原点：无穿透语义下必须
	/// 「恰好一条命中记录，且子弹被标记为已销毁」。
	/// <para>
	/// 两个目标重叠是关键：若判定退化成「命中后继续扫下一个」或「同一目标逐 tick 连击」，
	/// 记录数就会变成 2 而不是 1，本用例当场变红。
	/// </para>
	/// </summary>
	[TestMethod]
	public void Projectile_HitsAtMostOneTarget_ThenDies()
	{
		using var world = new World(chunkCapacity: 64);

		// 子弹：从原点到原点（退化扫掠线段），半径 0.05 的球与原点胶囊必相交。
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
				PreviousPosition = Vector3.Zero,
			});
		world.Set(projectile, new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One });
		world.Set(projectile, new Team { Value = TeamId.Player });
		world.Set(projectile, new DeathState { IsDead = false, Cause = DeathCause.None, Killer = Entity.None });

		// 两个完全重叠的敌对目标：都能被这颗子弹的扫掠球碰到。
		for (int i = 0; i < 2; i++)
		{
			Entity target = world.Create(
				new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None },
				new Hurtbox { Radius = 0.5f, Height = 1.5f },
				new Team { Value = TeamId.Enemy });
			world.Set(target, new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One });
			// 目标池按 TargetCombatStats 存在性收集候选；与 IncomingDamage 同生。
			world.Set(target, new TargetCombatStats());
		}

		world.Commands.Flush();

		var hits = new HitBuffer();
		var pool = new TargetPool();
		var system = new HitDetectionSystem(hits, pool);
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new TargetPoolSystem(pool), -1);
		pipeline.Add(system, 0);
		pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
		world.Commands.Flush();

		Assert.AreEqual(1, hits.Count,
			"无穿透：一颗子弹只能产生一条命中记录（实际 " + hits.Count.ToString() + " 条）。"
			+ "两个目标重叠时记录数 > 1 说明判定仍在逐目标继续。");
		Assert.AreEqual(1, system.HitCount, "系统自报的本帧命中数必须与命中缓冲一致。");

		DeathState death = world.Get<DeathState>(projectile);
		Assert.IsTrue(death.IsDead, "命中后子弹必须被标记为已销毁（T211 无穿透）。");
		Assert.AreEqual(DeathCause.Despawned, death.Cause,
			"命中后的销毁属于主动回收，死因必须是 Despawned 而不是 Damaged。");
	}
}
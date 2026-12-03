using System;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Content.Factory;

/// <summary>
/// <b>武器触发节奏测试</b>：把 <see cref="WeaponTriggerSystem"/> 挂进真实 <see cref="SystemPipeline"/>，
/// 验证「按下 / 按住 → <see cref="WeaponState.FireRequested"/>」这条门控。
/// <para>
/// <b>T211 收口</b>：武器契约只剩 <c>Trigger</c> 与 <c>FireInterval</c> 决定节奏，
/// <c>WindupTime</c> / <c>ActiveTime</c> / <c>RecoveryTime</c> / <c>ChargeTime</c> 已从表与契约删除，
/// 运行期也不再有三段状态机。因此原来的「前摇 / 判定窗 / 后摇」用例已无对应语义，改为钉住
/// 「无前摇（按下当帧即开火）」与「射速由 FireInterval 驱动」两条仍然成立的行为。
/// </para>
/// </summary>
[TestClass]
public sealed class AttackTimelineTests
{
	private const float Dt = 1f / 60f;

	/// <summary>时序测试的最小世界：一把指定 Trigger 的武器实体 + 触发系统。</summary>
	private sealed class Rig
	{
		public World World = null!;
		public WeaponTriggerSystem Trigger = null!;
		public SystemPipeline Pipeline = null!;
		public Entity Shooter;

		public int FireBit => 1 << ((int)SkillSlot.PrimaryAttack - 1);

		/// <summary>本步之后的武器状态快照（含 Phase）。</summary>
		public WeaponState State => World.Get<WeaponState>(Shooter);

		public void SetIntent(bool pressed, bool held)
		{
			ref ActorIntent intent = ref World.Get<ActorIntent>(Shooter);
			intent.PressedMask = pressed ? (uint)FireBit : 0u;
			intent.HeldMask = held ? (uint)FireBit : 0u;
			intent.AimX = 0f;
			intent.AimY = 0f;
			intent.AimZ = 1f;
		}

		/// <summary>推进一步，返回本步武器是否授权开火（1/0）。</summary>
		public int Step(bool pressed, bool held)
		{
			SetIntent(pressed, held);
			Pipeline.ExecuteGroup(UpdateGroup.Update, Dt);
			World.Commands.Flush();
			return World.Get<WeaponState>(Shooter).FireRequested ? 1 : 0;
		}
	}

	private static Rig BuildRig(
		WeaponTrigger trigger,
		float fireInterval = 0.2f,
		int ammoMax = WeaponState.AmmoUnlimited)
	{
		var index = new ContentIndex { Name = "attack-timeline-test" };

		var weapon = new WeaponContract(
			id: 101,
			defId: "weapon_under_test",
			trigger: trigger,
			delivery: WeaponDelivery.Projectile,
			projectileRef: ContentRef.To("proj_under_test"),
			fireInterval: fireInterval);

		index.RegisterWeapon(weapon);
		int weaponSlot = index.WeaponSlotOf("weapon_under_test");

		var world = new World(chunkCapacity: 64);
		Entity shooter = world.Create(
			new WeaponState
			{
				ContractSlot = weaponSlot,
				AmmoCurrent = ammoMax,
				AmmoMax = ammoMax,
				CooldownRemaining = 0f,
			},
			new Transform3 { Position = NVector3.Zero, Rotation = System.Numerics.Quaternion.Identity, Scale = NVector3.One },
			new Team { Value = TeamId.Player });
		world.Set(shooter, new ActorIntent());
		world.Commands.Flush();

		var triggerSystem = new WeaponTriggerSystem(index);
		var pipeline = new SystemPipeline(world);
		pipeline.Add(triggerSystem, 0);

		return new Rig { World = world, Trigger = triggerSystem, Pipeline = pipeline, Shooter = shooter };
	}

	// ── 无前摇：按下当帧即授权开火（WindupTime 已删） ──

	[TestMethod]
	public void FirstFrame_FiresImmediately_NoWindup()
	{
		Rig rig = BuildRig(WeaponTrigger.Auto, fireInterval: 0f);

		Assert.AreEqual(1, rig.Step(pressed: true, held: true),
			"T211 无前摇：按下当帧必须授权开火。");
		Assert.AreEqual(AttackPhase.Active, rig.State.Phase,
			"开火当帧应进入判定阶段（MeleeArcSystem 依赖这个窗口）。");
	}

	// ── 射速唯一由 FireInterval 驱动 ──

	[TestMethod]
	public void Auto_FireInterval_DrivesCadence()
	{
		Rig rig = BuildRig(WeaponTrigger.Auto, fireInterval: 0.2f);

		// 按住 1 秒、间隔 0.2 秒：0 / 12 / 24 / 36 / 48 帧各一次 = 5 次。
		int total = 0;
		for (int i = 0; i < 60; i++)
		{
			total += rig.Step(pressed: i == 0, held: true);
		}

		Assert.AreEqual(5, total,
			"按住 1 秒 / FireInterval=0.2 秒应恰好授权 5 次开火，实际 " + total.ToString() + " 次。");
	}

	[TestMethod]
	public void ZeroFireInterval_FiresEveryFrame()
	{
		Rig rig = BuildRig(WeaponTrigger.Auto, fireInterval: 0f);

		int total = 0;
		for (int i = 0; i < 10; i++)
		{
			total += rig.Step(pressed: i == 0, held: true);
		}

		Assert.AreEqual(10, total,
			"FireInterval=0 且按住时每帧都应开火，实际 " + total.ToString() + " 次。");
	}
}
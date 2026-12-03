using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>近战圆形判定测试</b>（T211：扇形已改为「以攻击者为圆心、Range 为半径的圆」）：
/// 把 <see cref="MeleeArcSystem"/> 挂进真实 <see cref="World"/> + <see cref="SystemPipeline"/>，
/// 从「武器契约 + <see cref="WeaponState"/> 阶段窗口」一路量到
/// <see cref="HitBuffer"/> 里真的出现了命中记录。
/// <para>
/// <b>为什么必须走完整管线而不是直接调私方法</b>：规则算对了、系统没接上，测试照样全绿 ——
/// 而这正是历史上反复出事的形状。
/// </para>
/// <para>
/// 用例里的数字（伤害 24 / 射程 2.4 / 目标距离 1.5）是<b>测试输入</b>，不是玩法常量。
/// </para>
/// </summary>
[TestClass]
public sealed class MeleeArcTests
{
	private const float Dt = 1f / 60f;

	/// <summary>最小台架：一个近战攻击者 + 正前方目标 + 正后方目标 + 真实管线。</summary>
	private sealed class Rig
	{
		public World World = null!;
		public HitBuffer Hits = null!;
		public SystemPipeline Pipeline = null!;
		public Entity Attacker;
		public Entity Front;
		public Entity Back;

		/// <summary>可选：挂上的武器触发系统（仅 fireInterval &gt;= 0 时非空）。</summary>
		public WeaponTriggerSystem? Trigger;

		/// <summary>推进一步固定步（与宿主 FixedUpdate 同口径）。</summary>
		public void Step()
		{
			Pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			World.Commands.Flush();
		}

		/// <summary>推进一步完整模拟（Update → FixedUpdate），供带 <see cref="WeaponTriggerSystem"/> 的台架用。</summary>
		public void StepAll(bool pressed, bool held)
		{
			ref ActorIntent intent = ref World.Get<ActorIntent>(Attacker);
			uint bit = 1u << ((int)SkillSlot.PrimaryAttack - 1);
			intent.PressedMask = pressed ? bit : 0u;
			intent.HeldMask = held ? bit : 0u;
			intent.AimX = 0f;
			intent.AimY = 0f;
			intent.AimZ = 1f;

			Pipeline.ExecuteGroup(UpdateGroup.Update, Dt);
			Pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			World.Commands.Flush();
		}
	}

	/// <summary>数值读取桩：暴击率恒 0（不暴击）、暴击倍率 1，其余属性回落到调用方给的默认值。</summary>
	private sealed class StubStatReader : IActorStatReader
	{
		public float Read(Entity entity, StatId stat, float fallback) => stat switch
		{
			StatId.CritChance => 0f,
			StatId.CritMultiplier => 1f,
			_ => fallback,
		};

		public bool HasStats(Entity entity) => true;
	}

	/// <summary>
	/// 构造台架；阶段 / 死亡状态可配，用于覆盖各条跳过分支。
	/// <para>
	/// <paramref name="fireInterval"/> &gt;= 0 时额外挂 <see cref="WeaponTriggerSystem"/>，
	/// 由真实的开火节奏驱动 <see cref="AttackPhase.Active"/>（T211 后节奏只剩 FireInterval）。
	/// </para>
	/// </summary>
	private static Rig BuildRig(
		AttackPhase phase = AttackPhase.Active,
		bool attackerDead = false,
		bool frontDead = false,
		float fireInterval = -1f)
	{
		var index = new ContentIndex { Name = "melee-arc-test" };

		var weapon = new WeaponContract(
			id: 101,
			defId: "weapon_melee_under_test",
			trigger: WeaponTrigger.Auto,
			delivery: WeaponDelivery.Melee,
			damageType: DamageType.Kinetic,
			fireInterval: fireInterval > 0f ? fireInterval : 0f,
			baseDamage: 24f,
			range: 2.4f);

		index.RegisterWeapon(weapon);
		int weaponSlot = index.WeaponSlotOf("weapon_melee_under_test");

		var world = new World(chunkCapacity: 64);

		// 一次 Create 最多三组件；其余用 Set 补（Flush 之前仍是装配期，安全）。
		Entity attacker = world.Create(
			new WeaponState
			{
				ContractSlot = weaponSlot,
				Phase = phase,
				ActiveDirection = new Vector3(0f, 0f, 1f),
				MeleeHitDone = false,
				AmmoMax = WeaponState.AmmoUnlimited,
				AmmoCurrent = WeaponState.AmmoUnlimited,
			},
			new Transform3
			{
				Position = Vector3.Zero,
				Rotation = Quaternion.Identity,
				Scale = Vector3.One,
			},
			new Team { Value = TeamId.Player });
		world.Set(attacker, new SkillState
		{
			LoadoutSlot = 0,
			RequestedSlot = SkillSlot.PrimaryAttack,
		});
		world.Set(attacker, new DeathState { IsDead = attackerDead });

		Entity front = CreateTarget(world, new Vector3(0f, 0f, 1.5f), frontDead);
		Entity back = CreateTarget(world, new Vector3(0f, 0f, -1.5f), dead: false);

		if (fireInterval >= 0f)
		{
			world.Set(attacker, new ActorIntent());
		}

		world.Commands.Flush();

		var hits = new HitBuffer();
		var system = new MeleeArcSystem(index, hits, new StubStatReader(), new DeterministicRandom(1));
		var pipeline = new SystemPipeline(world);
		WeaponTriggerSystem? trigger = null;
		if (fireInterval >= 0f)
		{
			trigger = new WeaponTriggerSystem(index);
			pipeline.Add(trigger, 0);
			pipeline.Add(system, 1);
		}
		else
		{
			pipeline.Add(system, 0);
		}
		pipeline.Build();

		return new Rig
		{
			World = world,
			Hits = hits,
			Pipeline = pipeline,
			Attacker = attacker,
			Front = front,
			Back = back,
			Trigger = trigger,
		};
	}

	/// <summary>造一个可被命中的目标（受击状态 + 形状 + 阵营 + 位置 [+ 死亡]）。</summary>
	private static Entity CreateTarget(World world, Vector3 at, bool dead)
	{
		Entity target = world.Create(
			new IncomingDamage
			{
				InvulnerableRemaining = 0f,
				KnockbackResistance = 0f,
				LastAttacker = Entity.None,
			},
			new Hurtbox { Radius = 0.4f, Height = 1.2f },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new Transform3
		{
			Position = at,
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
		});
		if (dead)
		{
			world.Set(target, new DeathState { IsDead = true });
		}
		return target;
	}

	/// <summary>命中记录里是否有指定目标。</summary>
	private static bool ContainsTarget(Rig rig, Entity target)
	{
		ReadOnlySpan<HitRecord> records = rig.Hits.Records;
		for (int i = 0; i < records.Length; i++)
		{
			if (records[i].Target.Index == target.Index
				&& records[i].Target.Generation == target.Generation)
			{
				return true;
			}
		}
		return false;
	}

	[TestMethod]
	public void TargetsWithinRadius_AreHit_InAllDirections()
	{
		Rig rig = BuildRig();

		rig.Step();

		// 圆形判定：前方与后方目标同处于 Range（2.4 + 目标半径 0.4）内，两者都应命中。
		Assert.AreEqual(2, rig.Hits.Count, "圆形判定下，半径内的前方与后方目标都应各产生一条命中记录");
		Assert.IsTrue(ContainsTarget(rig, rig.Front), "正前方目标必须被命中");
		Assert.IsTrue(ContainsTarget(rig, rig.Back), "圆形判定不再看方向，正后方目标同样必须被命中");

		ReadOnlySpan<HitRecord> records = rig.Hits.Records;
		for (int i = 0; i < records.Length; i++)
		{
			Assert.AreEqual(24f, records[i].Damage, 1e-4f, "伤害应来自武器契约，而不是代码里的常量");
			Assert.IsFalse(records[i].Critical, "暴击率为 0 时不应暴击");
		}
	}

	[TestMethod]
	public void OneSwing_HitsEachTargetOnce()
	{
		Rig rig = BuildRig();

		for (int step = 0; step < 5; step++)
		{
			rig.Step();
		}

		Assert.AreEqual(2, rig.Hits.Count, "同一次挥击跨多个固定步，每个目标只能结算一次");
	}

	[TestMethod]
	public void WindupPhase_ProducesNoHit()
	{
		Rig rig = BuildRig(phase: AttackPhase.Windup);

		rig.Step();

		Assert.AreEqual(0, rig.Hits.Count, "非 Active 阶段不应产生任何命中");
	}

	[TestMethod]
	public void EnteringActive_SettlesOnce_NextSwingComesFromFireInterval()
	{
		// T211：节奏只剩 FireInterval。开火帧把 Phase 置 Active（单帧触发），
		// MeleeArc 当帧结算一次；下一次攻击由 FireInterval 冷却门控。
		const float fireInterval = 0.2f; // 12 帧
		Rig rig = BuildRig(phase: AttackPhase.Idle, fireInterval: fireInterval);
		Assert.IsNotNull(rig.Trigger, "本用例需要 WeaponTriggerSystem 驱动开火节奏");

		rig.StepAll(pressed: true, held: true);
		Assert.AreEqual(2, rig.Hits.Count, "进入 Active 的同一帧应结算一次（前后两个目标各一条）");
		Assert.IsTrue(rig.World.Get<WeaponState>(rig.Attacker).MeleeHitDone,
			"结算后 MeleeHitDone 必须置 true，防止同一窗口重复命中");

		// 同一 Active 窗口内后续固定步不得重复结算。
		rig.StepAll(pressed: false, held: true);
		Assert.AreEqual(2, rig.Hits.Count, "同一 Active 窗口内后续固定步不得重复命中");

		// 下一次攻击被 FireInterval 门控：开火帧之后冷却剩余必须 > 0。
		Assert.IsTrue(rig.World.Get<WeaponState>(rig.Attacker).CooldownRemaining > 0f,
			"开火后 CooldownRemaining 必须 > 0，证明下一次攻击由 FireInterval 门控");

		// 冷却未走完的 11 帧内，触发系统不得再次授权开火。
		int firedDuringCooldown = 0;
		for (int i = 0; i < 11; i++)
		{
			rig.StepAll(pressed: false, held: true);
			firedDuringCooldown += rig.Trigger!.FiredLastFrame;
		}
		Assert.AreEqual(0, firedDuringCooldown, "FireInterval 冷却内不应再次授权开火");

		// 冷却走完的那一帧，触发系统再次授权开火。
		// 只断言「节奏」（FiredLastFrame），不要求 MeleeArcSystem 再产生命中 ——
		// 该台架没有 SkillCastSystem，第二次开火的下游结算不在本系统契约内。
		rig.StepAll(pressed: false, held: true);
		Assert.AreEqual(1, rig.Trigger!.FiredLastFrame,
			"FireInterval 走完后触发系统应再次授权开火");
	}

	[TestMethod]
	public void DeadAttacker_ProducesNoHit()
	{
		Rig rig = BuildRig(attackerDead: true);

		rig.Step();

		Assert.AreEqual(0, rig.Hits.Count, "已死的攻击者不应再造成伤害");
	}

	[TestMethod]
	public void DeadTarget_IsSkipped()
	{
		Rig rig = BuildRig(frontDead: true);

		rig.Step();

		Assert.AreEqual(1, rig.Hits.Count, "已死目标应被跳过，只剩另一个存活目标命中");
		Assert.IsFalse(ContainsTarget(rig, rig.Front), "已死的前方目标不应被近战再次命中");
		Assert.IsTrue(ContainsTarget(rig, rig.Back), "存活的后方目标应正常命中");
	}
}
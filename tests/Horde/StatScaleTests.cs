using System;
using System.Collections.Generic;
using System.Numerics;
using BiuBiuOrigin.Tests.Combat;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// <b>T125：怪物数值成长</b> —— <see cref="StatScale"/> 的倍率必须真的接到 HP / 伤害 / 移速。
/// <para>
/// 每条用例只回答一个问题：曲线经装配期烘进来的倍率，是否在<u>运行期读取方</u>真的被乘了一次。
/// 装配了但没人读 = 静默失效（这一族缺陷在前几轮已经踩过多次）。
/// </para>
/// </summary>
[TestClass]
public sealed class StatScaleTests
{
	/// <summary>移动测试用的固定移速（用例布局参数，不是玩法数值）。</summary>
	private const float BaseMoveSpeed = 4f; // arch-ok: 用例布局参数，不是玩法数值

	/// <summary>固定步长（与宿主 FixedUpdate 一致；帧率约定，不是玩法数值）。</summary>
	private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

	// ─────────────────────────────────────────────────────────────
	// ① 装配：群潮倍率乘进 Health.Max，并写进 StatScale
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void HordeSpawn_ScalesHealthAndFillsStatScale()
	{
		using var rig = new CombatChainRig();

		Entity normal = rig.SpawnActor("goblin_grunt", Vector3.Zero);
		Entity horde = rig.SpawnActor("goblin_grunt", new Vector3(2f, 0f, 0f), isHorde: true, hordePower: 2f);

		float normalHp = rig.World.Get<Health>(normal).Max;
		float hordeHp = rig.World.Get<Health>(horde).Max;
		Assert.IsGreaterThan(0f, normalHp, "普通怪的 HpMax 必须来自数值包（> 0）");
		Assert.AreEqual(normalHp * 2f, hordeHp, 1e-4f, "群潮怪的 Health.Max 必须是普通怪的 2 倍");
		Assert.AreEqual(hordeHp, rig.World.Get<Health>(horde).Current, 1e-4f, "出生时必须满血");

		StatScale normalScale = rig.World.Get<StatScale>(normal);
		Assert.AreEqual(1f, normalScale.HpMul, 1e-4f, "普通怪 HpMul 必须是 1");
		Assert.AreEqual(1f, normalScale.DamageMul, 1e-4f, "普通怪 DamageMul 必须是 1");
		Assert.AreEqual(1f, normalScale.SpeedMul, 1e-4f, "普通怪 SpeedMul 必须是 1");

		StatScale hordeScale = rig.World.Get<StatScale>(horde);
		Assert.AreEqual(2f, hordeScale.HpMul, 1e-4f, "群潮怪 HpMul = 曲线倍率");
		Assert.AreEqual(2f, hordeScale.DamageMul, 1e-4f, "群潮怪 DamageMul = 曲线倍率");
		Assert.AreEqual(1f, hordeScale.SpeedMul, 1e-4f, "本轮移速不随群潮强度变化");
	}

	// ─────────────────────────────────────────────────────────────
	// ② 伤害：同一把武器，倍率 2 的射手打出的子弹伤害是 2 倍
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void HordeSpawner_DamageMultiplier_ReachesProjectileDamage()
	{
		float baseline = FireOnceDamage(hordePower: 1f);
		float doubled = FireOnceDamage(hordePower: 2f);

		Assert.IsGreaterThan(0f, baseline, "基线子弹伤害必须 > 0（否则对照无意义）");
		Assert.AreEqual(baseline * 2f, doubled, 1e-4f,
			"群潮怪的子弹伤害必须是普通怪的 2 倍 —— 倍率在 FireProjectileSkill 里必须被读到");
	}

	/// <summary>让一只弓手真的开一枪，返回第一颗子弹的伤害快照。数值不手抄，全部来自数据行。</summary>
	private static float FireOnceDamage(float hordePower)
	{
		using var rig = new CombatChainRig();
		Entity archer = rig.SpawnActor(
			"goblin_archer", Vector3.Zero, isHorde: true, hordePower: hordePower);

		rig.PullTrigger(archer);
		List<Entity> bullets = rig.Projectiles();
		Assert.IsGreaterThanOrEqualTo(1, bullets.Count, "开火必须产生子弹（近战武器才会没有弹道）");
		return rig.World.Get<DamageProfile>(bullets[0]).Amount;
	}

	// ─────────────────────────────────────────────────────────────
	// ③ 移速：同一实体，SpeedMul=1 与 =2 的稳态速度之比为 2
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void SpeedMultiplier_ReachesMoveAimVelocity()
	{
		float normal = SteadySpeed(1f);
		float fast = SteadySpeed(2f);

		Assert.AreEqual(BaseMoveSpeed, normal, 1e-3f, "SpeedMul=1 时稳态速度必须等于注入的 MoveSpeed");
		Assert.AreEqual(normal * 2f, fast, 1e-3f,
			"SpeedMul=2 时稳态速度必须是 2 倍 —— 倍率在 MoveAimSystem 里必须被读到");
	}

	/// <summary>在最小 World 里跑 MoveAimSystem 到稳态，返回 Velocity 长度。</summary>
	private static float SteadySpeed(float speedMul)
	{
		using var world = new World();
		var assembler = new CapabilityAssembler(world);

		SpawnInit init = SpawnInit.At(Vector3.Zero, TeamId.Player);
		init.Move = new MoveIntent { Velocity = Vector3.UnitZ, Magnitude = 1f };
		init.Aim = new AimTarget { Point = Vector3.UnitZ, Direction = Vector3.UnitZ, HasTarget = false };
		init.Scale = new StatScale { HpMul = 1f, DamageMul = 1f, SpeedMul = speedMul };

		Assert.IsTrue(assembler.TrySpawn(Capability.Actor, in init, SpawnReason.Placed, out Entity actor),
			"最小移动实体必须能被装配：" + assembler.LastRejectReason);
		world.Commands.Flush();

		var pipeline = new SystemPipeline(world);
		pipeline.Add(new MoveAimSystem(new FixedMoveStats(BaseMoveSpeed), new FixedAimStats()), 0);
		pipeline.Build();
		// AccelerationSeconds = 0 ⇒ 一帧到位；跑几帧只是让"稳态"这个说法成立。
		for (int i = 0; i < 5; i++)
		{
			pipeline.Execute(Dt);
		}

		return world.Get<Velocity>(actor).Linear.Length();
	}

	// ─────────────────────────────────────────────────────────────
	// ④ 非群潮默认：不经群潮字段的生成请求，倍率必须是中性 1/1/1
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void PlainSpawnRequest_DefaultsToNeutralScale()
	{
		using var rig = new CombatChainRig();
		int slot = rig.Content.Definitions.SlotOf("goblin_grunt");
		Assert.IsGreaterThanOrEqualTo(0, slot, "内容集里必须存在 goblin_grunt");

		rig.Queue.Enqueue(new ActorSpawnRequest(slot, Vector3.Zero));
		rig.Assembly.Tick(0f);
		rig.World.Commands.Flush();

		Assert.AreEqual(1, rig.Assembly.Assembled, "普通生成请求必须装配成功");
		Entity actor = rig.Assembly.LastAssembled[rig.Assembly.LastAssembled.Count - 1];

		StatScale scale = rig.World.Get<StatScale>(actor);
		Assert.AreEqual(1f, scale.HpMul, 1e-4f, "非群潮默认 HpMul 必须是 1");
		Assert.AreEqual(1f, scale.DamageMul, 1e-4f, "非群潮默认 DamageMul 必须是 1");
		Assert.AreEqual(1f, scale.SpeedMul, 1e-4f, "非群潮默认 SpeedMul 必须是 1");
	}

	// ─────────────────────────────────────────────────────────────
	// 移动台架的接缝替身（纯内存，不碰数据层）
	// ─────────────────────────────────────────────────────────────

	private sealed class FixedMoveStats : IMoveStatReader
	{
		private readonly float _speed;

		public FixedMoveStats(float speed) => _speed = speed;

		public float MoveSpeed(Entity actor, float fallback) => _speed;

		public float AccelerationSeconds(Entity actor, float fallback) => 0f;
	}

	private sealed class FixedAimStats : IAimStatReader
	{
		public float AimRangeMeters(Entity actor, float fallback) => 0f;

		public float TurnResponseSeconds(Entity actor, float fallback) => 0f;
	}
}
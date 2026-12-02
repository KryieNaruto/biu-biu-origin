using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T130 词条内核的可执行证据</b>：真实 <c>combat.xlsx</c> → 生成物 → <see cref="ContentBinder"/>
/// → <see cref="ContentIndex"/> → <see cref="AffixTriggerSystem"/> → 动作执行器。
/// <para>
/// 三个动作各一条：OnExpire SpawnActor（含 legacy 列只生成一次）、OnHit Heal、OnHit Knockback。
/// 断言全部读运行期组件，不看"代码看起来对"。
/// </para>
/// </summary>
[TestClass]
public sealed class AffixTriggerTests
{
	private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率约定），不是玩法数值

	private static readonly FixedRandom Random = new FixedRandom();

	private sealed class FixedRandom : IRandomProvider
	{
		public int NextInt(int minInc, int maxExc) => minInc;
		public float NextFloat() => 0.5f;
		public IRandomProvider Fork(int salt) => this;
	}

	private sealed class ZeroStatReader : IActorStatReader
	{
		public float Read(Entity entity, StatId stat, float fallback) => fallback;
		public bool HasStats(Entity entity) => false;
	}

	// ─────────────────────────────────────────────────────────────
	// ① OnExpire SpawnActor：子弹寿终后目标 actor 数 +1
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void OnExpireAffix_SpawnsExactlyOneActor()
	{
		using var world = new World(chunkCapacity: 64);
		CombatContentTable content = CombatContentTable.Build();
		var spawner = new ContentSpawner(world, content.Index, Random);
		var expires = new ProjectileExpireBuffer();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new LifespanSystem(), 0);
		pipeline.Add(new ProjectileMotionSystem(content.Index, expires), 1);
		pipeline.Add(new AffixTriggerSystem(
			content.Index, content.Set.ObjectTags, new HitBuffer(), expires, spawner), 2);
		pipeline.Build();

		int slimeSlot = content.Index.ObjectSlotOf("slime_401");
		Assert.IsGreaterThanOrEqualTo(0, slimeSlot, "真表里应有 slime_401");
		int before = CountByObjectSlot(world, slimeSlot);

		int bulletSlot = content.Index.ProjectileSlotOf("bullet_501");
		Assert.IsGreaterThanOrEqualTo(0, bulletSlot, "真表里应有 bullet_501 的子弹契约");
		Assert.IsTrue(spawner.TrySpawnProjectile(
			bulletSlot, Vector3.Zero, Vector3.UnitZ, TeamId.Enemy, Entity.None, Entity.None,
			0, 1f, DamageType.Kinetic, out Entity bullet), "必须能造出能量弹");
		world.Commands.Flush();
		Assert.IsTrue(world.IsAlive(bullet), "子弹必须落地");

		int after = before;
		for (int frame = 0; frame < 260 && after == before; frame++)
		{
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			world.Commands.Flush();
			after = CountByObjectSlot(world, slimeSlot);
		}

		Assert.AreEqual(before + 1, after,
			"词条 affix_expire_spawn_slime 必须在子弹寿终时且只生成 1 只史莱姆");
	}

	// ─────────────────────────────────────────────────────────────
	// ② OnExpire legacy 列：绑定期编译成词条后，一次寿终只生成一次
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void LegacyOnExpireActor_IsCompiledIntoOneAffix_AndSpawnsOnce()
	{
		using var world = new World(chunkCapacity: 64);
		CombatContentTable content = CombatContentTable.Build();
		var spawner = new ContentSpawner(world, content.Index, Random);
		var expires = new ProjectileExpireBuffer();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new LifespanSystem(), 0);
		pipeline.Add(new ProjectileMotionSystem(content.Index, expires), 1);
		pipeline.Add(new AffixTriggerSystem(
			content.Index, content.Set.ObjectTags, new HitBuffer(), expires, spawner), 2);
		pipeline.Build();

		int bulletSlot = content.Index.ProjectileSlotOf("bullet_301");
		Assert.IsGreaterThanOrEqualTo(0, bulletSlot, "真表里应有 bullet_301 的子弹契约");
		ProjectileContract bomb = content.Index.GetProjectile(bulletSlot)!;
		Assert.AreEqual(ProjectileDeath.SpawnActor, bomb.OnExpire, "bullet_301 的 legacy OnExpire 应为 SpawnActor");
		Assert.IsGreaterThan(0, bomb.AffixCount,
			"绑定期必须把 legacy OnExpireActor 编译成至少 1 条 OnExpire 词条（运行期只走词条执行器）");

		int slimeSlot = content.Index.ObjectSlotOf("slime_401");
		int before = CountByObjectSlot(world, slimeSlot);

		Assert.IsTrue(spawner.TrySpawnProjectile(
			bulletSlot, Vector3.Zero, Vector3.UnitZ, TeamId.Enemy, Entity.None, Entity.None,
			0, 1f, DamageType.Kinetic, out Entity bullet), "必须能造出炸弹");
		world.Commands.Flush();

		for (int frame = 0; frame < 160; frame++)
		{
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			world.Commands.Flush();
		}

		Assert.AreEqual(before + 1, CountByObjectSlot(world, slimeSlot),
			"legacy OnExpireActor 合成后一次寿终只能生成 1 只史莱姆（重复 = 还有第二条派生路径）");
	}

	// ─────────────────────────────────────────────────────────────
	// ③ OnHit Heal：命中后开火者 HP 增加配置值
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void OnHitHeal_IncreasesShooterHealthByConfiguredValue()
	{
		using var world = new World(chunkCapacity: 64);
		CombatContentTable content = CombatContentTable.Build();
		var spawner = new ContentSpawner(world, content.Index, Random);
		var hits = new HitBuffer();
		var expires = new ProjectileExpireBuffer();
		var pipeline = new SystemPipeline(world);
		var motion = new ProjectileMotionSystem(content.Index, expires);
		var affix = new AffixTriggerSystem(content.Index, content.Set.ObjectTags, hits, expires, spawner);
		var detection = new HitDetectionSystem(hits);
		var damage = new DamageResolutionSystem(hits, new NullEventSink(), new ZeroStatReader());
		pipeline.Add(new LifespanSystem(), 0);
		pipeline.Add(motion, 1);
		pipeline.Add(new IncomingDamageSystem(), 2);
		pipeline.Add(detection, 3);
		pipeline.Add(damage, 4);
		pipeline.Add(affix, 5);
		pipeline.Build();

		Entity caster = world.Create(
			new Transform3 { Position = new Vector3(-2f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Health { Current = 10f, Max = 100f });
		Entity target = SpawnTarget(world, new Vector3(-2f, 0f, 1.5f));
		world.Commands.Flush();

		int bulletSlot = content.Index.ProjectileSlotOf("bullet_501");
		Assert.IsTrue(spawner.TrySpawnProjectile(
			bulletSlot, new Vector3(-2f, 0f, 0f), Vector3.UnitZ, TeamId.Player, caster, Entity.None,
			0, 1f, DamageType.Kinetic, out Entity bullet), "必须能造出能量弹");
		world.Commands.Flush();
		ForceStraight(world, bullet);

		RunUntilHit(world, pipeline, hits, target, 60);

		Assert.AreEqual(15f, world.Get<Health>(caster).Current, 1e-4f,
			"affix_hit_heal_5 必须在命中后给开火者 +5 HP（10 → 15）");
		Assert.IsGreaterThan(0, affix.TotalTriggered, "词条必须真的触发过一次（诊断计数器）");
	}

	// ─────────────────────────────────────────────────────────────
	// ④ OnHit Knockback：命中目标产生水平位移
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void OnHitKnockback_MovesTargetHorizontally()
	{
		using var world = new World(chunkCapacity: 64);
		CombatContentTable content = CombatContentTable.Build();
		var spawner = new ContentSpawner(world, content.Index, Random);
		var hits = new HitBuffer();
		var expires = new ProjectileExpireBuffer();
		var pipeline = new SystemPipeline(world);
		var motion = new ProjectileMotionSystem(content.Index, expires);
		var affix = new AffixTriggerSystem(content.Index, content.Set.ObjectTags, hits, expires, spawner);
		var detection = new HitDetectionSystem(hits);
		var damage = new DamageResolutionSystem(hits, new NullEventSink(), new ZeroStatReader());
		pipeline.Add(new LifespanSystem(), 0);
		pipeline.Add(motion, 1);
		pipeline.Add(new IncomingDamageSystem(), 2);
		pipeline.Add(detection, 3);
		pipeline.Add(damage, 4);
		pipeline.Add(affix, 5);
		pipeline.Add(new MovementSystem(), 6);
		pipeline.Build();

		Entity caster = world.Create(
			new Transform3 { Position = new Vector3(0f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Health { Current = 10f, Max = 100f });
		Entity target = SpawnTarget(world, new Vector3(0f, 0f, 1.5f));
		world.Commands.Flush();
		float startZ = world.Get<Transform3>(target).Position.Z;

		int bulletSlot = content.Index.ProjectileSlotOf("bullet_501");
		Assert.IsTrue(spawner.TrySpawnProjectile(
			bulletSlot, Vector3.Zero, Vector3.UnitZ, TeamId.Player, caster, Entity.None,
			0, 1f, DamageType.Kinetic, out Entity bullet), "必须能造出能量弹");
		world.Commands.Flush();
		ForceStraight(world, bullet);

		RunUntilHit(world, pipeline, hits, target, 60);

		Velocity velocity = world.Get<Velocity>(target);
		Assert.IsGreaterThan(0f, velocity.Linear.Z, "affix_hit_knock_3 必须给目标 +Z 水平冲量");
		Assert.AreEqual(0f, velocity.Linear.Y, 1e-5f, "俯视角：击退必须压平 Y");
		Assert.IsGreaterThan(startZ, world.Get<Transform3>(target).Position.Z,
			"命中帧 MovementSystem 必须把冲量积分成真实位移");
	}

	// ─────────────────────────────────────────────────────────────
	// ⑤ 示例词条不得挂到默认武器子弹上（数据证明）
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void DefaultWeaponBullets_HaveNoSampleAffixes()
	{
		CombatContentTable content = CombatContentTable.Build();

		foreach (string id in new[] { "bullet_101", "bullet_102", "bullet_103", "bullet_201" })
		{
			int slot = content.Index.ProjectileSlotOf(id);
			Assert.IsGreaterThanOrEqualTo(0, slot, id + " 必须有子弹契约");
			Assert.AreEqual(0, content.Index.GetProjectile(slot)!.AffixCount,
				id + " 是默认武器实际发射的子弹，不能带示例词条（否则直接改玩法）");
		}

		int sampleSlot = content.Index.ProjectileSlotOf("bullet_501");
		Assert.IsGreaterThanOrEqualTo(0, sampleSlot, "bullet_501 必须有子弹契约");
		Assert.AreEqual(3, content.Index.GetProjectile(sampleSlot)!.AffixCount,
			"示例词条必须全部挂在 bullet_501 上");

		for (int i = 0; i < content.Index.WeaponCount; i++)
		{
			WeaponContract weapon = content.Index.GetWeapon(i)!;
			Assert.AreNotEqual("bullet_501", weapon.Projectile.Id,
				"武器 '" + weapon.DefId + "' 不得引用示例子弹 bullet_501");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// ⑥ 只有 ObjectSlot、没有 ContractSlot 的子弹也必须解析出 contractSlot
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void ExpireAffix_ResolvesContractSlot_FromObjectSlotFallback()
	{
		using var world = new World(chunkCapacity: 64);
		CombatContentTable content = CombatContentTable.Build();
		var spawner = new ContentSpawner(world, content.Index, Random);
		var expires = new ProjectileExpireBuffer();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new LifespanSystem(), 0);
		pipeline.Add(new ProjectileMotionSystem(content.Index, expires), 1);
		pipeline.Add(new AffixTriggerSystem(
			content.Index, content.Set.ObjectTags, new HitBuffer(), expires, spawner), 2);
		pipeline.Build();

		int bulletSlot = content.Index.ProjectileSlotOf("bullet_501");
		Assert.IsTrue(spawner.TrySpawnProjectile(
			bulletSlot, Vector3.Zero, Vector3.UnitZ, TeamId.Enemy, Entity.None, Entity.None,
			0, 1f, DamageType.Kinetic, out Entity bullet), "必须能造出能量弹");
		world.Commands.Flush();

		int objectSlot = content.Index.ObjectSlotOf("bullet_501");
		Assert.IsGreaterThanOrEqualTo(0, objectSlot, "真表里应有 bullet_501 物件");
		world.Set(bullet, new ContentSlot
		{
			ObjectSlot = objectSlot,
			ContractSlot = ContentSlot.NoSlot,
			ContractKind = Capability.None,
		});
		world.Commands.Flush();

		int slimeSlot = content.Index.ObjectSlotOf("slime_401");
		int before = CountByObjectSlot(world, slimeSlot);
		int after = before;
		for (int frame = 0; frame < 260 && after == before; frame++)
		{
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			world.Commands.Flush();
			after = CountByObjectSlot(world, slimeSlot);
		}

		Assert.AreEqual(before + 1, after,
			"只有 ObjectSlot 时，TryContractOf 兜底也必须解析出正确 contractSlot 并触发 OnExpire 词条");
	}

	// ─────────────────────────────────────────────────────────────
	// ⑦ stat: 必须走真实数值后端；没有后端时显式抛，不许静默 0
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void StatValue_UsesInjectedStatReader_AndThrowsWithoutBackend()
	{
		using var world = new World(chunkCapacity: 64);
		var index = new ContentIndex { Name = "affix-stat-test" };
		var spawner = new ContentSpawner(world, index, Random);
		Entity caster = world.Create(
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Health { Current = 10f, Max = 100f });
		world.Commands.Flush();

		var affix = new AffixContract(
			id: 0,
			defHash: 0,
			trigger: AffixTrigger.OnHit,
			actionKind: AffixAction.Heal,
			targetObjectSlot: ContentIndex.NoneSlot,
			value: ValueRef.OfStat(StatId.Strength),
			cooldownSeconds: 0f,
			maxTriggers: -1,
			priority: 0,
			conditionMask0: 0,
			conditionMask1: 0,
			hasConditions: false);

		var withBackend = new AffixActionExecutor(
			world, index, spawner, objectTags: null, statReader: new SevenStatReader());
		Assert.IsTrue(withBackend.Execute(
			in affix, Entity.None, caster, Entity.None, Vector3.Zero, Vector3.UnitZ, TeamId.Player,
			0, int.MaxValue, DamageType.Kinetic, Entity.None, out _),
			"注入数值后端后 Heal 必须成功");
		Assert.AreEqual(17f, world.Get<Health>(caster).Current, 1e-4f,
			"stat:Strength 必须读到后端返回的 7（10 + 7 = 17），不能静默成 0");

		var noBackend = new AffixActionExecutor(world, index, spawner, objectTags: null);
		Assert.ThrowsExactly<GameEcsException>(() => noBackend.Execute(
			in affix, Entity.None, caster, Entity.None, Vector3.Zero, Vector3.UnitZ, TeamId.Player,
			0, int.MaxValue, DamageType.Kinetic, Entity.None, out _),
			"没有数值后端时 stat: 必须显式抛中文异常，而不是静默按 0 处理");
	}

	private sealed class SevenStatReader : IActorStatReader
	{
		public float Read(Entity entity, StatId stat, float fallback) => 7f;
		public bool HasStats(Entity entity) => true;
	}

	// ─────────────────────────────────────────────────────────────
	// ⑧ 寿终缓冲必须是真定长：溢出丢弃并计数，不 Array.Resize
	// ─────────────────────────────────────────────────────────────
	[TestMethod]
	public void ExpireBuffer_IsFixedCapacity_AndCountsDrops()
	{
		var buffer = new ProjectileExpireBuffer();
		var ev = new ProjectileExpireEvent(
			Entity.None, -1, Vector3.Zero, Vector3.UnitZ, TeamId.Neutral,
			Entity.None, Entity.None, 0, DamageType.None);

		const int attempts = 600; // arch-ok: 测试输入数量（超过定长容量），不是玩法数值
		for (int i = 0; i < attempts; i++)
		{
			buffer.Add(in ev);
		}

		Assert.IsGreaterThan(0, buffer.DroppedCount, "超过定长容量必须丢弃并计数，而不是扩容");
		Assert.AreEqual(attempts, buffer.Count + buffer.DroppedCount,
			"写入总量必须等于「保留 + 丢弃」，否则说明中间发生了扩容或丢账");
		Assert.AreEqual(buffer.Count, buffer.Records.Length,
			"Records 只能暴露已保留的事件，不能把扩容后的空槽算进来");
	}

	// ─────────────────────────────────────────────────────────────
	// 工具
	// ─────────────────────────────────────────────────────────────

	/// <summary>把 Wave 弹强制成直线：本用例只验词条动作，不验弹道形状。</summary>
	private static void ForceStraight(World world, Entity bullet)
	{
		ProjectileMotion motion = world.Get<ProjectileMotion>(bullet);
		motion.Mode = ProjectileMotionKind.Straight;
		world.Set(bullet, motion);
		world.Commands.Flush();
	}

	private static Entity SpawnTarget(World world, Vector3 at)
	{
		Entity target = world.Create(
			new Transform3 { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Velocity(),
			new Hurtbox { Radius = 0.5f, Height = 1f });
		world.Set(target, new Team { Value = TeamId.Enemy });
		world.Set(target, new IncomingDamage { KnockbackResistance = 0f, LastAttacker = Entity.None });
		world.Set(target, new Health { Current = 100f, Max = 100f });
		world.Set(target, DeathResolution.Alive(Entity.None));
		return target;
	}

	/// <summary>跑固定步直到目标掉血（命中）；每步后清空 HitBuffer（真实游戏由 Update 组清）。</summary>
	private static void RunUntilHit(World world, SystemPipeline pipeline, HitBuffer hits, Entity target, int maxFrames)
	{
		for (int frame = 0; frame < maxFrames; frame++)
		{
			hits.Clear();
			pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
			world.Commands.Flush();
			if (world.Get<Health>(target).Current < 100f)
			{
				return;
			}
		}
		Assert.Fail("子弹在预算内没有命中目标——命中链或速度数据有问题");
	}

	private static int CountByObjectSlot(World world, int objectSlot)
	{
		int count = 0;
		world.Query<ContentSlot>().ForEach((Span<ContentSlot> slots) =>
		{
			for (int i = 0; i < slots.Length; i++)
			{
				if (slots[i].ObjectSlot == objectSlot)
				{
					count++;
				}
			}
		});
		return count;
	}
}
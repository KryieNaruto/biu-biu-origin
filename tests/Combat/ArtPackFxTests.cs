using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Core.Handles;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Data.Content;
using Game.Host;
using Game.Host.Presentation;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T198 命中 / 销毁特效的验收</b>：唯一来源从 <c>Weapons.EffectRef/ImpactEffect</c>
/// 迁到「发射方产物的外观包」——
/// <list type="bullet">
/// <item>有弹体：看子弹 <c>ObjectArchetype.VisualPackId</c> 对应的 <c>ArtPacks.HitVisual</c>；</item>
/// <item>近战 / 瞬发：看武器契约 <c>ArtPack</c> 的 <c>HitVisual</c>；</item>
/// <item>子弹销毁：看它自己的 <c>DeathVisual</c>；人物受击 / 死亡：看自身 <c>ArtPack</c>（<see cref="ActorFxDirector"/>）。</item>
/// </list>
/// <para>
/// 用例里的数值（伤害 / 射程 / 判定半径 / 顿帧）都是**测试台架输入**，不是玩法常量；
/// 真表断言一律读 <c>data/generated/combat.json</c> 建出来的 <see cref="ContentIndex"/>。
/// </para>
/// </summary>
[TestClass]
public sealed class ArtPackFxTests
{
	// ─────────────────────────────────────────────────────────────
	// A) 数据契约：真表里每个外观包的 HitVisual / DeathVisual
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void RealArtPacks_HitAndDeathVisuals()
	{
		ContentIndex index = CombatContentTable.Build().Index;

		AssertArtPack(index, "vp_weapon_rifle", "fx_impact_light", deathVisual: string.Empty);
		AssertArtPack(index, "vp_proj_bullet_small", "fx_impact_light", deathVisual: string.Empty);
		AssertArtPack(index, "lit_test_hero", "fx_impact_light", deathVisual: "fx_impact_light");
		AssertArtPack(index, "vp_none", hitVisual: string.Empty, deathVisual: string.Empty);
	}

	// ─────────────────────────────────────────────────────────────
	// B) 命中来源优先级：真实开火 → 子弹包
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void RealFire_BulletDamageProfileCarriesBulletPackHitVisual()
	{
		using var rig = new CombatChainRig();
		ContentIndex index = rig.Contracts.Index;

		Entity hero = rig.SpawnActor("first_hero", Vector3.Zero);
		rig.Aim(hero, Vector3.UnitZ);
		Assert.IsTrue(rig.PullTrigger(hero).Success, "扳机必须能扣下去");

		List<Entity> bullets = rig.Projectiles();
		Assert.IsGreaterThanOrEqualTo(1, bullets.Count, "开火必须真的造出子弹");
		int expected = index.EffectSlotOf("fx_impact_light");
		for (int i = 0; i < bullets.Count; i++)
		{
			DamageProfile profile = rig.World.Get<DamageProfile>(bullets[i]);
			Assert.AreEqual(expected, profile.EffectSlot,
				"子弹快照的 EffectSlot 必须等于子弹外观包 HitVisual（fx_impact_light）解析出的槽位");
		}
	}

	/// <summary>
	/// 当武器包与子弹包指向**不同**特效时，必须取子弹包的 —— 否则「有弹体看子弹包」这条优先级是假的
	/// （真实内容里两包都指向 fx_impact_light，无法区分）。
	/// </summary>
	[TestMethod]
	public void Fire_WhenWeaponAndBulletPacksDiffer_UsesBulletPack()
	{
		var index = new ContentIndex { Name = "artpack-priority" };
		index.RegisterEffect(new EffectContract(0, "fx_weapon_only", 0, 0.1f, 10f, 0.1f));
		index.RegisterEffect(new EffectContract(1, "fx_bullet_only", 0, 0.1f, 20f, 0.2f));
		index.RegisterArtPack(new ArtPackContract(0, "pack_weapon", hitVisual: ContentRef.To("fx_weapon_only")));
		index.RegisterArtPack(new ArtPackContract(1, "pack_bullet", hitVisual: ContentRef.To("fx_bullet_only")));

		var projectile = new ProjectileContract(
			id: 0,
			defId: "bullet_artpack_priority",
			objectDefId: ContentHash.Fnv1a32("bullet_artpack_priority"),
			motion: Game.Core.Content.ProjectileMotionKind.Straight,
			speed: 10f,
			radius: 0.05f,
			lifetime: 1f,
			damage: 5f);
		int bulletObjectSlot = index.RegisterObject(new ObjectArchetype(
			"bullet_artpack_priority",
			ObjectCapability.Projectile,
			projectile: ContentRef.To("bullet_artpack_priority"),
			projectileContract: projectile,
			visualPackId: "pack_bullet"));
		Assert.AreNotEqual(ContentIndex.NoneSlot, bulletObjectSlot, "子弹物件必须注册成功");

		var weapon = new WeaponContract(
			id: 0,
			defId: "weapon_artpack_priority",
			objectDefId: ContentHash.Fnv1a32("weapon_artpack_priority"),
			delivery: WeaponDelivery.Projectile,
			damageType: DamageType.Kinetic,
			projectile: ContentRef.To("bullet_artpack_priority"),
			artPack: "pack_weapon",
			speed: 10f,
			damage: 5f,
			range: 20f,
			hitRadius: 0.05f,
			pierce: 0f);
		int weaponSlot = index.RegisterWeapon(weapon);

		using var world = new World(chunkCapacity: 64);
		Entity caster = world.Create(
			new WeaponState { ContractSlot = weaponSlot, Phase = AttackPhase.Idle },
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Team { Value = TeamId.Player });
		world.Commands.Flush();

		var sink = new RecordingCommandSink();
		var source = new StubContractSource(index);
		var skill = new FireProjectileSkill(1, "bullet_artpack_priority", 0f, content: source);
		var ctx = new SkillContext(
			caster.Index, caster, TeamId.Player, ActorKind.Player, SkillSlot.PrimaryAttack,
			Vector3.UnitZ, Vector3.UnitZ, Vector3.Zero, 0f, 1000f,
			new TestSkillContext(world, sink));

		SkillCastResult result = skill.Cast(in ctx);
		world.Commands.Flush();
		Assert.IsTrue(result.Success, "临时内容装配必须能真正开出这一枪");

		var profiles = new List<DamageProfile>();
		world.Query<ProjectileMotion, DamageProfile>().ForEach(
			(Span<ProjectileMotion> motions, Span<DamageProfile> damages) =>
			{
				for (int i = 0; i < motions.Length; i++)
				{
					profiles.Add(damages[i]);
				}
			});

		Assert.AreEqual(1, profiles.Count, "应恰好造出一颗子弹");
		Assert.AreEqual(index.EffectSlotOf("fx_bullet_only"), profiles[0].EffectSlot,
			"命中表现必须取**子弹**外观包的 HitVisual，而不是武器包的");
		Assert.AreNotEqual(index.EffectSlotOf("fx_weapon_only"), profiles[0].EffectSlot,
			"取到武器包说明优先级反了（有弹体的产物必须看子弹包）");
	}

	// ─────────────────────────────────────────────────────────────
	// C) 近战：命中记录的特效槽位来自武器 ArtPack
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void MeleeHit_EffectSlotComesFromWeaponArtPack()
	{
		var index = new ContentIndex { Name = "melee-artpack" };
		index.RegisterEffect(new EffectContract(0, "fx_melee_only", 0, 0.1f, 30f, 0.3f));
		index.RegisterArtPack(new ArtPackContract(0, "pack_melee", hitVisual: ContentRef.To("fx_melee_only")));

		var weapon = new WeaponContract(
			id: 0,
			defId: "weapon_melee_fx",
			objectDefId: ContentHash.Fnv1a32("weapon_melee_fx"),
			delivery: WeaponDelivery.Melee,
			damageType: DamageType.Kinetic,
			artPack: "pack_melee",
			damage: 24f,
			range: 2.4f,
			spreadDegrees: 10f,
			hitRadius: 1.2f);
		index.RegisterObject(new ObjectArchetype(
			"weapon_melee_fx", ObjectCapability.Weapon, weaponContract: weapon));
		int weaponSlot = index.WeaponSlotOf("weapon_melee_fx");
		Assert.AreNotEqual(ContentIndex.NoneSlot, weaponSlot);

		using var world = new World(chunkCapacity: 64);
		Entity attacker = world.Create(
			new WeaponState
			{
				ContractSlot = weaponSlot,
				Phase = AttackPhase.Active,
				ActiveDirection = Vector3.UnitZ,
				MeleeHitDone = false,
			},
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Team { Value = TeamId.Player });

		Entity target = world.Create(
			new IncomingDamage { InvulnerableRemaining = 0f, LastAttacker = Entity.None },
			new Hurtbox { Radius = 0.4f, Height = 1.2f },
			new Team { Value = TeamId.Enemy });
		world.Set(target, new Transform3
		{
			Position = new Vector3(0f, 0f, 1.5f),
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
		});
		world.Commands.Flush();

		var hits = new HitBuffer();
		var system = new MeleeArcSystem(index, hits, new StubStatReader(), new DeterministicRandom(1));
		var pipeline = new SystemPipeline(world);
		pipeline.Add(system, 0);
		pipeline.Build();
		pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, 1f / 60f);
		world.Commands.Flush();

		Assert.AreEqual(1, hits.Count, "一次挥击应产生一条命中记录（正前方目标）");
		int expected = index.EffectSlotOf("fx_melee_only");
		Assert.AreEqual(expected, hits.Records[0].EffectSlot,
			"近战没有弹体，命中特效必须来自武器 ArtPack 的 HitVisual");
		Assert.AreEqual("fx_melee_only", index.GetEffect(expected)!.DefId);
	}

	// ─────────────────────────────────────────────────────────────
	// D) ActorFxDirector：受击 / 死亡按受害者自身 ArtPack
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void ActorFxDirector_PlaysHitAndDeathVisualsFromVictimArtPack()
	{
		ContentIndex index = CombatContentTable.Build().Index;
		int packSlot = index.ArtPackSlotOf("lit_test_hero");
		Assert.AreNotEqual(ContentIndex.NoneSlot, packSlot, "lit_test_hero 必须在 ArtPacks 里");

		using var world = new World(chunkCapacity: 64);
		Entity victim = world.Create(
			new Transform3 { Position = new Vector3(1f, 2f, 3f), Rotation = Quaternion.Identity, Scale = Vector3.One },
			new ViewAppearance { ArtPackSlot = packSlot },
			new Team { Value = TeamId.Enemy });
		world.Commands.Flush();

		var bus = new EventBus();
		var sink = new RecordingCommandSink();
		using var director = new ActorFxDirector(bus, world, index, sink);
		ActorHandle handle = Actors.FromEntity(victim);

		bus.Publish(new DamageApplied(default, handle, 10f, false, DamageType.Kinetic, default, 0L,
			ContentIndex.NoneSlot, 0f, 0f));

		Assert.AreEqual(1, director.HitVisuals, "一条 DamageApplied 必须恰好播一次受击特效");
		Assert.AreEqual("fx_impact_light", sink.Effects[0], "受击特效来自受害者 ArtPack 的 HitVisual");

		bus.Publish(new ActorKilled(handle, default, DamageType.Kinetic, default, 0L));

		Assert.AreEqual(1, director.DeathVisuals, "一条 ActorKilled 必须恰好播一次死亡特效");
		Assert.AreEqual(2, sink.Effects.Count);
		Assert.AreEqual("fx_impact_light", sink.Effects[1], "死亡特效来自受害者 ArtPack 的 DeathVisual");
	}

	// ─────────────────────────────────────────────────────────────
	// E) ImpactEventSystem：一条命中只生成一次特效
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void ImpactEventSystem_OneHitSpawnsOneEffect()
	{
		ContentIndex index = CombatContentTable.Build().Index;
		int effectSlot = index.EffectSlotOf("fx_impact_light");
		Assert.AreNotEqual(ContentIndex.NoneSlot, effectSlot);

		using var world = new World(chunkCapacity: 64);
		var sink = new RecordingCommandSink();
		var hits = new HitBuffer();
		hits.Add(Hit(effectSlot));

		RunImpact(world, hits, index, sink);

		Assert.AreEqual(1, sink.Effects.Count, "一条命中记录只能生成一次命中特效");
		Assert.AreEqual("fx_impact_light", sink.Effects[0]);
	}

	[TestMethod]
	public void ImpactEventSystem_TwoHitsSpawnTwoEffects()
	{
		ContentIndex index = CombatContentTable.Build().Index;
		int effectSlot = index.EffectSlotOf("fx_impact_light");

		using var world = new World(chunkCapacity: 64);
		var sink = new RecordingCommandSink();
		var hits = new HitBuffer();
		hits.Add(Hit(effectSlot));
		hits.Add(Hit(effectSlot));

		RunImpact(world, hits, index, sink);

		Assert.AreEqual(2, sink.Effects.Count, "两条命中记录必须生成两次命中特效");
	}

	// ─────────────────────────────────────────────────────────────
	// 共享台架
	// ─────────────────────────────────────────────────────────────

	private static void AssertArtPack(ContentIndex index, string id, string hitVisual, string deathVisual)
	{
		ArtPackContract? pack = index.GetArtPack(index.ArtPackSlotOf(id));
		Assert.IsNotNull(pack, "外观包 '" + id + "' 必须存在");
		Assert.AreEqual(hitVisual, DefIdOf(index, pack!.HitVisual), "外观包 '" + id + "' 的 HitVisual");
		Assert.AreEqual(deathVisual, DefIdOf(index, pack.DeathVisual), "外观包 '" + id + "' 的 DeathVisual");
	}

	private static string DefIdOf(ContentIndex index, in ContentRef reference)
	{
		int slot = index.EffectSlotOf(reference);
		return slot == ContentIndex.NoneSlot ? string.Empty : index.GetEffect(slot)?.DefId ?? string.Empty;
	}

	private static HitRecord Hit(int effectSlot) =>
		new HitRecord(
			Entity.None, -1, 0, Entity.None, Vector3.Zero, 10f, false, DamageType.Kinetic,
			DamageProfile.NoSourceWeapon, 0, 1f, effectSlot, 25f, 0.15f);

	private static void RunImpact(World world, HitBuffer hits, ContentIndex index, RecordingCommandSink sink)
	{
		var system = new ImpactEventSystem(hits, new NullEventSink(), new TestSkillContext(world, sink), index);
		var pipeline = new SystemPipeline(world);
		pipeline.Add(system, 0);
		pipeline.Build();
		pipeline.Execute(1f / 60f);
		world.Commands.Flush();
	}

	/// <summary>只读内容接缝：按槽位 / 定义 id 从同一份 <see cref="ContentIndex"/> 取武器契约。</summary>
	private sealed class StubContractSource : IWeaponContractSource
	{
		public StubContractSource(ContentIndex index) => Index = index;

		public ContentIndex Index { get; }

		public bool TryResolve(int contractSlot, out WeaponContract? contract)
		{
			contract = Index.GetWeapon(contractSlot);
			return contract is not null;
		}

		public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
		{
			contract = Index.GetWeapon(Index.WeaponSlotOf(weaponDefId));
			return contract is not null;
		}
	}

	/// <summary>技能上下文的最小实现（真实 HostSkillContext 在宿主层，测试不引用它）。</summary>
	private sealed class TestSkillContext : ISkillContext
	{
		private readonly World _world;
		private readonly ICommandSink _commands;

		public TestSkillContext(World world, ICommandSink commands)
		{
			_world = world;
			_commands = commands;
		}

		public ICommandSink Commands => _commands;

		public World Ecs => _world;

		public IRandomProvider Random => CapabilityTestKit.FixedRandom.Instance;

		public float DeltaTime => 1f / 60f;

		public IReadOnlyStatView? StatsOf(int actorId) => null;
	}

	/// <summary>数值读取桩：暴击率恒 0、暴击倍率 1，其余属性回落到调用方给的默认值。</summary>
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

	/// <summary>记录 <see cref="SpawnEffect"/> 调用的命令门面。</summary>
	private sealed class RecordingCommandSink : ICommandSink
	{
		public List<string> Effects { get; } = new();

		public void SpawnEffect(string effectId, in SpawnPoint at) => Effects.Add(effectId);

		public void SpawnProjectile(string projectileId, in SpawnPoint at, in LaunchVector launch, TeamId team)
		{
		}

		public void SpawnActor(string definitionId, in SpawnPoint at, TeamId team)
		{
		}

		public void Destroy(int actorId, int generation)
		{
		}
	}
}
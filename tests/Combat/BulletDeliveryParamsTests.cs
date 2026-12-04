using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Randomness;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Skills;
using Game.Data;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// T244：子弹投送参数（弹数 / 散射角度 / 散射颗数 / 穿透 / 弹跳）的落地验证。
/// <para>用例 A 钉纯数学；用例 B 走真实装配 + 真实 <see cref="FireProjectileSkill"/>，
/// 证明「一条武器数据 → N 颗带方向的子弹」真的成立。</para>
/// </summary>
[TestClass]
public sealed class BulletDeliveryParamsTests
{
	// arch-ok: 角度换算常量（度 → 弧度），不是玩法数值
	private const float DegreesToRadians = MathF.PI / 180f;

	/// <summary>A：5 颗全散射时每颗都在半角内、方向不重复；只有前 scattered 颗消费随机。</summary>
	[TestMethod]
	public void Direction_ScattersWithinHalfAngle_AndLeavesRestStraight()
	{
		var p = new ProjectileDeliveryParams(pelletsPerShot: 5, spreadDegrees: 20f, scatteredPellets: 5);
		var rng = new SequenceRandom(0.0f, 0.25f, 0.5f, 0.75f, 0.9f);

		Assert.AreEqual(5, BulletSpread.PelletCount(in p));
		Assert.AreEqual(5, BulletSpread.ScatteredCount(in p));
		Assert.AreEqual(10f * DegreesToRadians, BulletSpread.HalfAngleRadians(in p), 1e-5f);

		Vector3 aim = Vector3.UnitX;
		float half = BulletSpread.HalfAngleRadians(in p);
		var dirs = new Vector3[5];
		for (int i = 0; i < dirs.Length; i++)
		{
			dirs[i] = BulletSpread.Direction(aim, i, in p, rng);
			float angle = MathF.Acos(Math.Clamp(Vector3.Dot(aim, Vector3.Normalize(dirs[i])), -1f, 1f));
			Assert.IsTrue(angle <= half + 1e-4f, $"第 {i} 颗偏移 {angle} rad 超过半角 {half} rad");
		}

		// 注：System.Numerics 是右手系，绕 +Y 旋转正角把 +X 推向 -Z。
		// rng=0.0 → offset=-half → 偏向 +Z；rng=0.75 → offset=+0.5*half → 偏向 -Z。
		Assert.IsTrue(dirs[0].Z > 0f, "第 0 颗（rng=0）应偏向 +Z");
		Assert.IsTrue(dirs[3].Z < 0f, "第 3 颗（rng=0.75）应偏向 -Z");
		Assert.IsTrue(dirs[0] != dirs[3], "不同随机值必须给出不同方向");

		// scatteredPellets=2：只有前两颗消费随机，其余沿瞄准方向精确飞行。
		var straight = new ProjectileDeliveryParams(pelletsPerShot: 5, spreadDegrees: 20f, scatteredPellets: 2);
		var straightRng = new SequenceRandom(0.0f, 0.9f);
		Assert.AreEqual(2, BulletSpread.ScatteredCount(in straight));
		BulletSpread.Direction(aim, 0, in straight, straightRng);
		BulletSpread.Direction(aim, 1, in straight, straightRng);
		Assert.AreEqual(aim, BulletSpread.Direction(aim, 2, in straight, straightRng));
		Assert.AreEqual(aim, BulletSpread.Direction(aim, 3, in straight, straightRng));
		Assert.AreEqual(aim, BulletSpread.Direction(aim, 4, in straight, straightRng));
		Assert.AreEqual(2, straightRng.Consumed, "未散射的颗不应消费随机");

		// 无随机源 / 无散布 → 原方向。
		Assert.AreEqual(aim, BulletSpread.Direction(aim, 0, in p, null));
		var noSpread = new ProjectileDeliveryParams(pelletsPerShot: 5, spreadDegrees: 0f, scatteredPellets: 5);
		Assert.AreEqual(aim, BulletSpread.Direction(aim, 0, in noSpread, rng));
	}

	/// <summary>B：端到端，5 颗子弹从真实开火路径出生，方向都在半角内且不全相同。</summary>
	[TestMethod]
	public void FireProjectileSkill_EmitsPelletsPerShot_WithinSpread()
	{
		using var rig = new CombatChainRig();
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

		Assert.IsTrue(rig.World.TryGet(hero, out WeaponState original), "hero 必须有 WeaponState");
		WeaponContract? originalContract = rig.Contracts.Index.GetWeapon(original.ContractSlot);
		Assert.IsNotNull(originalContract, "hero 的初始武器契约必须能在内容表里查到");

		// 复制真实武器的外键与数值，只把投送参数换成 5 发 20° 全散射；用唯一 DefId 注册。
		var spreadWeapon = new WeaponContract(
			id: 0,
			defId: "rifle_t244_test",
			trigger: originalContract!.Trigger,
			delivery: WeaponDelivery.Projectile,
			damageType: originalContract.DamageType,
			projectileRef: originalContract.ProjectileRef,
			artPack: originalContract.ArtPack,
			fireInterval: originalContract.FireInterval,
			fireRateMul: originalContract.FireRateMul,
			baseDamage: originalContract.BaseDamage,
			projectileSpeed: originalContract.ProjectileSpeed,
			range: originalContract.Range,
			rarity: originalContract.Rarity,
			magazineSize: originalContract.MagazineSize,
			projectileParams: new ProjectileDeliveryParams(
				pelletsPerShot: 5, spreadDegrees: 20f, scatteredPellets: 5));
		int spreadSlot = rig.Contracts.Index.RegisterWeapon(spreadWeapon);
		Assert.AreEqual(spreadSlot, rig.Contracts.Index.WeaponSlotOf("rifle_t244_test"), "新武器必须能用唯一 DefId 查到");

		// 把 hero 当前武器切到这把测试武器（只改槽位，技能包与装配都不动）。
		WeaponState state = original;
		state.ContractSlot = spreadSlot;
		rig.World.Set(hero, state);

		rig.Aim(hero, Vector3.UnitZ);

		// 拿真实左键技能（与 PullTrigger 同源），但注入一条可复现的随机序列：
		// 台架默认的 FixedRandom 恒返回 0.5，会让每颗偏移都为 0，验不出"至少两颗方向不同"。
		Assert.IsTrue(rig.World.TryGet(hero, out ActorIdentity identity), "hero 必须有 ActorIdentity");
		SkillLoadout? loadout = rig.Registry.Find(rig.Content.Definitions.Get(identity.DefinitionSlot)!.SkillLoadoutId);
		Assert.IsNotNull(loadout, "角色技能包必须能按 id 找到");
		ISkill primary = loadout!.Get(SkillSlot.PrimaryAttack)!;
		Assert.IsNotNull(primary, "左键槽必须有技能");

		Vector3 origin = rig.World.Get<Transform3>(hero).Position;
		TeamId team = rig.World.Get<Team>(hero).Value;
		var skillContext = new SpreadSkillContext(rig.World, new SequenceRandom(0.0f, 0.25f, 0.5f, 0.75f, 0.9f), rig.Commands);
		var ctx = new SkillContext(
			hero.Index, hero, team, ActorKind.Player, SkillSlot.PrimaryAttack,
			Vector3.UnitZ, origin + Vector3.UnitZ, origin, 0f, skillContext);

		SkillCastResult result = primary.Cast(in ctx);
		rig.World.Commands.Flush();
		Assert.IsTrue(result.Success, $"开火必须成功，实际 {result}");

		List<Entity> projectiles = rig.Projectiles();
		Assert.AreEqual(5, projectiles.Count, "一次开火必须生成 5 颗子弹");

		Vector3 aim = Vector3.UnitZ;
		float half = 10f * DegreesToRadians;
		bool anyDifferent = false;
		Vector3 first = default;
		for (int i = 0; i < projectiles.Count; i++)
		{
			ProjectileMotion motion = rig.World.Get<ProjectileMotion>(projectiles[i]);
			float angle = MathF.Acos(Math.Clamp(Vector3.Dot(aim, Vector3.Normalize(motion.LaunchDirection)), -1f, 1f));
			Assert.IsTrue(angle <= half + 1e-4f, $"第 {i} 颗方向偏离 {angle} rad 超过半角 {half} rad");
			Assert.AreEqual(0, motion.PierceLeft, "默认无穿透配额");
			Assert.AreEqual(0, motion.BounceLeft, "默认无弹跳配额");
			if (i == 0)
			{
				first = motion.LaunchDirection;
			}
			else if (motion.LaunchDirection != first)
			{
				anyDifferent = true;
			}
		}
		Assert.IsTrue(anyDifferent, "5 颗里至少要有两颗方向不同（否则散布没有生效）");
	}

	/// <summary>固定序列随机源：NextFloat 依次吐出给定值（循环），无参 Fork 返回自身。</summary>
	private sealed class SequenceRandom : IRandomProvider
	{
		private readonly float[] _values;
		private int _index;

		public SequenceRandom(params float[] values) =>
			_values = values.Length > 0 ? values : new[] { 0f };

		/// <summary>已被消费的随机数个数（断言"未散射的颗不消费随机"用）。</summary>
		public int Consumed => _index;

		public float NextFloat()
		{
			float value = _values[_index % _values.Length];
			_index++;
			return value;
		}

		public int NextInt(int minInc, int maxExc) => minInc;

		public IRandomProvider Fork(int salt) => this;
	}

	/// <summary>技能上下文：真实世界 + 注入随机序列；不提供数值视图（暴击/幸运恒 0，不消耗随机）。</summary>
	private sealed class SpreadSkillContext : ISkillContext
	{
		public SpreadSkillContext(World world, IRandomProvider random, ICommandSink commands)
		{
			Ecs = world;
			Random = random;
			Commands = commands;
		}

		public ICommandSink Commands { get; }

		public World Ecs { get; }

		public IRandomProvider Random { get; }

		public float DeltaTime => 1f / 60f; // arch-ok: 固定步长约定，不是玩法数值

		public IReadOnlyStatView? StatsOf(int actorId) => null;
	}
}
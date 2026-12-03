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

namespace BiuBiuOrigin.Tests.Skill;

/// <summary>
/// <b>Q 切武器技能测试</b>：只看"技能挑出哪个槽位"，不碰 CharacterSession / HUD。
/// <para>
/// 武器表里两把可手持武器（投射物 / 近战），切武器在两者间循环。
/// </para>
/// </summary>
[TestClass]
public sealed class WeaponSwapTests
{
	private const int ProjectileWeapon = 0;
	private const int MeleeWeapon = 1;

	/// <summary>两把可手持武器的最小内容表：0 投射物 / 1 近战。</summary>
	private static ContentIndex BuildIndex()
	{
		var index = new ContentIndex { Name = "weapon-swap-test" };
		RegisterWeapon(index, "swap_proj", WeaponDelivery.Projectile);
		RegisterWeapon(index, "swap_melee", WeaponDelivery.Melee);
		return index;
	}

	private static void RegisterWeapon(ContentIndex index, string defId, WeaponDelivery delivery)
	{
		var weapon = new WeaponContract(
			id: index.WeaponCount + 1,
			defId: defId,
			delivery: delivery);
		index.RegisterWeapon(weapon);
	}

	private sealed class FakeSource : IWeaponContractSource
	{
		public FakeSource(ContentIndex index) => Index = index;

		public ContentIndex Index { get; }

		public bool TryResolve(int contractSlot, out WeaponContract? contract)
		{
			contract = Index.GetWeapon(contractSlot);
			return contract is not null;
		}

		public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
		{
			int slot = Index.WeaponSlotOf(weaponDefId);
			contract = slot >= 0 ? Index.GetWeapon(slot) : null;
			return contract is not null;
		}
	}

	/// <summary>本测试不产生任何命令与数值读取；调用即说明测试写错了路径。</summary>
	private sealed class ThrowingSink : ICommandSink
	{
		public void SpawnActor(string definitionId, in SpawnPoint at, TeamId team) => throw new NotSupportedException();

		public void SpawnProjectile(string projectileId, in SpawnPoint at, in LaunchVector launch, TeamId team) =>
			throw new NotSupportedException();

		public void SpawnEffect(string effectId, in SpawnPoint at) => throw new NotSupportedException();

		public void Destroy(int actorId, int generation) => throw new NotSupportedException();
	}

	private sealed class FakeContext : ISkillContext
	{
		public FakeContext(World world) => Ecs = world;

		public ICommandSink Commands { get; } = new ThrowingSink();

		public World Ecs { get; }

		public IRandomProvider Random { get; } = new DeterministicRandom(1); // arch-ok: 测试固定种子，不是玩法数值

		public IReadOnlyStatView? StatsOf(int actorId) => null;

		public float DeltaTime => 0f;
	}

	private static SkillContext MakeContext(World world, Entity caster, FakeContext context) =>
		new(
			caster.Index,
			caster,
			TeamId.Player,
			ActorKind.Player,
			SkillSlot.WeaponSwap,
			Vector3.UnitZ,
			Vector3.UnitZ,
			Vector3.Zero,
			0f,
			100f, // arch-ok: 测试用充足法力，不是玩法数值
			context);

	private static (World World, Entity Caster, FakeContext Context, WeaponSwapSkill Skill) BuildRig(ContentIndex index)
	{
		var world = new World(chunkCapacity: 64);
		Entity caster = world.Create(new WeaponState { ContractSlot = ProjectileWeapon });
		world.Commands.Flush();

		var context = new FakeContext(world);
		var skill = new WeaponSwapSkill(
			id: 1201,
			cooldownSeconds: 0f,
			manaCost: 0f,
			slot: SkillSlot.WeaponSwap,
			source: new FakeSource(index));
		return (world, caster, context, skill);
	}

	[TestMethod]
	public void Cast_CyclesProjectileAndMelee()
	{
		var index = BuildIndex();
		(World world, Entity caster, FakeContext context, WeaponSwapSkill skill) = BuildRig(index);
		SkillContext ctx = MakeContext(world, caster, context);

		Assert.IsTrue(skill.CanCast(in ctx), "武器表里有 2 把武器，CanCast 应为 true。");

		SkillCastResult first = skill.Cast(in ctx);
		Assert.IsTrue(first.Success);
		Assert.AreEqual(MeleeWeapon, first.WeaponContractSlot,
			"从投射物武器出发应切到近战武器。");

		// 模拟 WeaponTriggerSystem 落地后再切一次：应回到 0 号投射物武器。
		ref WeaponState state = ref world.Get<WeaponState>(caster);
		state.ContractSlot = MeleeWeapon;
		SkillCastResult second = skill.Cast(in ctx);
		Assert.IsTrue(second.Success);
		Assert.AreEqual(ProjectileWeapon, second.WeaponContractSlot,
			"从近战武器出发应切回投射物武器。");
	}

	[TestMethod]
	public void SwapWeaponResult_CarriesTargetSlot()
	{
		SkillCastResult result = SkillCastResult.SwapWeapon(MeleeWeapon);
		Assert.IsTrue(result.Success);
		Assert.AreEqual(MeleeWeapon, result.WeaponContractSlot);
	}
}
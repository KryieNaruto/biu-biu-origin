using System.Numerics;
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
/// <b>T221 换弹技能动作回归</b>：换弹是技能动作（<see cref="SkillAction.Reload"/>），
/// 不是词条；容量是派生值（武器行 MagazineSize + 弹匣词条），不缓存。
/// <para>
/// <b>为什么必须有这组测试</b>：容量一旦缓存就必须在每个变化点各写一次，漏一处就是
/// 「换了枪 / 装了弹匣词条，容量没变」。这里钉住两件事：① 换弹读的是现算容量；
/// ② 无限弹 / 无武器时显式失败，而不是把 AmmoUnlimited(-1) 当容量回填。
/// </para>
/// </summary>
[TestClass]
public sealed class ReloadSkillTests
{
	private const int TestWeaponId = 1;
	private const string TestWeaponDefId = "test_gun";

	[TestMethod]
	public void Capacity_AddsAffixBonus_AndTreatsZeroMagazineAsUnlimited()
	{
		Assert.AreEqual(40, WeaponMagazine.Capacity(new WeaponContract(TestWeaponId, TestWeaponDefId, magazineSize: 30), 10f),
			"容量必须是「武器行 30 + 词条 10」；若仍是 30，说明词条加成没有进入唯一算式。");
		Assert.AreEqual(WeaponState.AmmoUnlimited, WeaponMagazine.Capacity(new WeaponContract(TestWeaponId, TestWeaponDefId, magazineSize: 0), 10f),
			"MagazineSize=0 表示不限弹；若把词条加成加上去，就会凭空造出一个弹匣。");
		Assert.AreEqual(WeaponState.AmmoUnlimited, WeaponMagazine.Capacity(null, 10f),
			"没有武器契约时必须落到不限弹哨兵；返回 0 会让门控把枪判成「永远打空」。");
	}

	[TestMethod]
	public void Reload_RefillsToMagazineSize()
	{
		ReloadSkill skill = BuildSkill(out World world, out Entity owner, magazineSize: 5, ammoCurrent: 0);

		SkillCastResult result = skill.Cast(BuildContext(world, owner));

		Assert.IsTrue(result.Success,
			"打空的有限弹匣（0/5）换弹必须成功；失败说明容量解析把「有弹匣但为空」误判成不可补充。");
		Assert.AreEqual(5, world.Get<WeaponState>(owner).AmmoCurrent,
			"换弹后弹匣应补满到容量 5；若仍是 0，说明命令门面没有把新值写回实体。");
	}

	[TestMethod]
	public void Reload_FullyLoaded_StillSucceeds()
	{
		ReloadSkill skill = BuildSkill(out World world, out Entity owner, magazineSize: 5, ammoCurrent: 5);

		SkillCastResult result = skill.Cast(BuildContext(world, owner));

		Assert.IsTrue(result.Success, "满弹匣换弹应幂等成功；返回失败会让技能不进冷却、玩家反复按也没反馈。");
		Assert.AreEqual(5, world.Get<WeaponState>(owner).AmmoCurrent, "满弹匣换弹后应仍为 5。");
	}

	[TestMethod]
	public void Reload_UnlimitedAmmo_Fails()
	{
		ReloadSkill skill = BuildSkill(out World world, out Entity owner, magazineSize: -1, ammoCurrent: 3);

		SkillCastResult result = skill.Cast(BuildContext(world, owner));

		Assert.IsFalse(result.Success,
			"不限弹武器没有可装填的弹匣，换弹必须显式失败；返回成功会让词条/冷却链误以为动作生效。");
		Assert.AreEqual(3, world.Get<WeaponState>(owner).AmmoCurrent,
			"不限弹武器的 AmmoCurrent 应保持原值；若被写成 -1，说明把 AmmoUnlimited 当容量回填了。");
	}

	[TestMethod]
	public void Reload_WithoutWeaponState_Fails()
	{
		var world = new World(chunkCapacity: 64);
		Entity owner = world.Create(new Team { Value = TeamId.Player });
		var index = new ContentIndex { Name = "reload-skill-test" };
		index.RegisterWeapon(new WeaponContract(TestWeaponId, TestWeaponDefId, magazineSize: 5));
		var skill = new ReloadSkill(1502, 0f, SkillSlot.Signature, new SingleWeaponSource(index));

		SkillCastResult result = skill.Cast(BuildContext(world, owner));

		Assert.IsFalse(result.Success,
			"实体没有 WeaponState 时换弹必须失败；返回成功说明在确认武器存在前就报告了成功。");
	}

	private static ReloadSkill BuildSkill(out World world, out Entity owner, int magazineSize, int ammoCurrent)
	{
		world = new World(chunkCapacity: 64);
		var index = new ContentIndex { Name = "reload-skill-test" };
		int slot = index.RegisterWeapon(new WeaponContract(TestWeaponId, TestWeaponDefId, magazineSize: magazineSize));
		owner = world.Create(new WeaponState { ContractSlot = slot, AmmoCurrent = ammoCurrent });
		return new ReloadSkill(1502, 0f, SkillSlot.Signature, new SingleWeaponSource(index));
	}

	private static SkillContext BuildContext(World world, Entity caster) =>
		new SkillContext(
			caster.Index,
			caster,
			TeamId.Player,
			ActorKind.Player,
			SkillSlot.Signature,
			Vector3.UnitZ,
			Vector3.Zero,
			Vector3.Zero,
			0f,
			new TestSkillContext(world));

	/// <summary>单武器内容源：测试只需要「槽位 → 契约」这一条路径。</summary>
	private sealed class SingleWeaponSource : IWeaponContractSource
	{
		public SingleWeaponSource(ContentIndex index) => Index = index;

		public ContentIndex Index { get; }

		public bool TryResolve(int contractSlot, out WeaponContract? contract)
		{
			contract = Index.GetWeapon(contractSlot);
			return contract is not null;
		}

		public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
		{
			int slot = Index.WeaponSlotOf(weaponDefId);
			contract = slot == ContentIndex.NoneSlot ? null : Index.GetWeapon(slot);
			return contract is not null;
		}
	}

	/// <summary>最小技能上下文：只读世界 + 写穿透命令门面（帧末语义在测试里退化成立即写）。</summary>
	private sealed class TestSkillContext : ISkillContext
	{
		public TestSkillContext(World world)
		{
			Ecs = world;
			Commands = new WriteThroughSink(world);
		}

		public ICommandSink Commands { get; }

		public World Ecs { get; }

		public IRandomProvider Random { get; } = new DeterministicRandom(1);

		public IReadOnlyStatView? StatsOf(int actorId) => null;

		public float DeltaTime => 0f;
	}

	/// <summary>把 Add 直接落到世界上：测试没有帧末提交，不写穿就看不到结果。</summary>
	private sealed class WriteThroughSink : ICommandSink
	{
		private readonly World _world;

		public WriteThroughSink(World world) => _world = world;

		public void SpawnActor(string definitionId, in SpawnPoint at, TeamId team) { }

		public void SpawnEffect(string effectId, in SpawnPoint at) { }

		public void Destroy(int actorId, int generation) => _world.Destroy(new Entity(actorId, generation));

		public void Add<T>(Entity entity, in T value) where T : unmanaged => _world.Set(entity, value);
	}
}
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Factory;

/// <summary>
/// <b>T208 词条动作 <c>Reload</c> 回归</b>：验证「换弹」真的把当前武器弹夹补满，
/// 且在无武器 / 无限弹药这些不该生效的实体上<b>拒绝执行</b>而不是静默写数。
/// <para>
/// <b>为什么必须有这组测试</b>：<see cref="AffixActionExecutor.Reload"/> 是 <see cref="WeaponState.AmmoCurrent"/>
/// 的第二个写入方（第一个是 <c>WeaponTriggerSystem</c>）。如果它在无限弹药实体上把
/// <see cref="WeaponState.AmmoUnlimited"/> 当成容量回填，弹夹字段会变成一个无意义的负值；
/// 如果它在无武器实体上返回 true，词条链会误以为动作产生了效果。
/// 这些都不是编译错误，只会表现为「换弹词条点了没反应」或「弹药显示 NaN 一样的怪数」。
/// </para>
/// </summary>
[TestClass]
public sealed class AffixActionReloadTests
{
	/// <summary>构造被测执行器所需的最小组合根（零 Godot、零 Host）。</summary>
	private static AffixActionExecutor BuildExecutor(out World world)
	{
		world = new World(chunkCapacity: 64);
		var index = new ContentIndex { Name = "affix-reload-test" };
		var spawner = new ContentSpawner(world, index);
		return new AffixActionExecutor(world, spawner);
	}

	[TestMethod]
	public void Reload_RefillsToMagazineSize()
	{
		AffixActionExecutor executor = BuildExecutor(out World world);
		Entity owner = world.Create(new WeaponState { AmmoMax = 5, AmmoCurrent = 0 });

		bool reloaded = executor.Reload(owner);

		Assert.IsTrue(reloaded,
			"打空的有限弹夹（0/5）换弹应返回 true；返回 false 说明执行器把「有弹夹但为空」误判成不可补充，换弹词条会完全失效。");
		Assert.AreEqual(5, world.Get<WeaponState>(owner).AmmoCurrent,
			"换弹后弹夹应补满到容量 5；若仍是 0，说明执行器没有把 AmmoMax 写回 AmmoCurrent，玩家永远打不出第二发。");
	}

	[TestMethod]
	public void Reload_FullyLoaded_StillReturnsTrue()
	{
		AffixActionExecutor executor = BuildExecutor(out World world);
		Entity owner = world.Create(new WeaponState { AmmoMax = 5, AmmoCurrent = 5 });

		bool reloaded = executor.Reload(owner);

		Assert.IsTrue(reloaded,
			"满弹夹（5/5）换弹应仍返回 true（幂等）；返回 false 说明执行器在「已满」时把成功当成了失败，词条链会误报。");
		Assert.AreEqual(5, world.Get<WeaponState>(owner).AmmoCurrent,
			"满弹夹换弹后应仍为 5；若变化说明回填逻辑读错了容量，满弹时反而把弹药改坏。");
	}

	[TestMethod]
	public void Reload_UnlimitedAmmo_ReturnsFalse()
	{
		AffixActionExecutor executor = BuildExecutor(out World world);
		Entity owner = world.Create(new WeaponState
		{
			AmmoMax = WeaponState.AmmoUnlimited,
			AmmoCurrent = 3,
		});

		bool reloaded = executor.Reload(owner);

		Assert.IsFalse(reloaded,
			"无限弹药（AmmoMax = -1）没有可补充的弹夹，应返回 false；返回 true 会让词条链误以为换弹生效。");
		Assert.AreEqual(3, world.Get<WeaponState>(owner).AmmoCurrent,
			"无限弹药实体的 AmmoCurrent 应保持原值 3；若被写成 -1，说明执行器把 AmmoUnlimited 当容量回填，弹药字段被污染。");
	}

	[TestMethod]
	public void Reload_WithoutWeaponState_ReturnsFalse()
	{
		AffixActionExecutor executor = BuildExecutor(out World world);
		// 只挂 Team、不挂 WeaponState：代表「身上没有一个可换弹的武器」。
		Entity owner = world.Create(new Team { Value = TeamId.Player });

		bool reloaded = executor.Reload(owner);

		Assert.IsFalse(reloaded,
			"实体没有 WeaponState 时换弹应返回 false；返回 true 说明执行器在未确认武器存在前就报告成功，下游会继续走不该走的路径。");
		Assert.AreEqual(1, executor.MissingReloadTargetCount,
			"无武器换弹应把 MissingReloadTargetCount 记为 1；计数不动说明「找不到可换弹目标」被静默吞掉，数据配错时无从排查。");
	}
}
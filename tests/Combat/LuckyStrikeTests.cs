using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Core.Randomness;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>幸运一击</b>回归：纯规则 + 确定性统计 + 真实开火链路。
/// <para>
/// 纯函数用例钉住概率换算与边界；统计用例钉住「幸运越高触发越多」；集成用例走
/// 真实装配 → 人物数值视图 → <c>FireProjectileSkill</c> → 真实子弹，
/// 证明幸运词条经人物数值视图被武器沿用（武器行数据一个字没改）。
/// </para>
/// </summary>
[TestClass]
public sealed class LuckyStrikeTests
{
	/// <summary>统计用例的抽样次数（测试参数，不是产品数值）。</summary>
	private const int Trials = 10000; // arch-ok: 测试抽样次数，不是玩法数值

	/// <summary>统计用例的固定种子（测试参数，不是产品数值）。</summary>
	private const int Seed = 20261203; // arch-ok: 测试随机种子，不是玩法数值

	[TestMethod]
	public void ChanceOf_ClampsToUnitInterval()
	{
		Assert.AreEqual(0f, LuckyStrikeRules.ChanceOf(-5f), 1e-6f, "负幸运必须夹到 0");
		Assert.AreEqual(0f, LuckyStrikeRules.ChanceOf(0f), 1e-6f, "0 幸运 = 0%");
		Assert.AreEqual(0.03f, LuckyStrikeRules.ChanceOf(3f), 1e-6f, "3 幸运 = 3%");
		Assert.AreEqual(0.5f, LuckyStrikeRules.ChanceOf(50f), 1e-6f, "50 幸运 = 50%");
		Assert.AreEqual(1f, LuckyStrikeRules.ChanceOf(100f), 1e-6f, "100 幸运 = 100%");
		Assert.AreEqual(1f, LuckyStrikeRules.ChanceOf(150f), 1e-6f, "超过 100% 必须夹到 1");
	}

	[TestMethod]
	public void TryRoll_Boundaries_WithFixedRandom()
	{
		IRandomProvider random = CapabilityTestKit.FixedRandom.Instance; // NextFloat() 恒为 0.5

		Assert.IsFalse(LuckyStrikeRules.TryRoll(49f, 1f, random, out float missMul),
			"49% 时 0.5 >= 0.49，不触发");
		Assert.AreEqual(1f, missMul, 1e-6f, "未触发时倍率恒为 1");

		Assert.IsTrue(LuckyStrikeRules.TryRoll(51f, 1f, random, out float hitMul),
			"51% 时 0.5 < 0.51，触发");
		Assert.AreEqual(1f, hitMul, 1e-6f, "LuckMul = 1 时不放大");

		Assert.IsTrue(LuckyStrikeRules.TryRoll(100f, 2f, random, out float boostedMul),
			"100% 必触发");
		Assert.AreEqual(2f, boostedMul, 1e-6f, "LuckMul = 2 时倍率应取 2");

		Assert.IsFalse(LuckyStrikeRules.TryRoll(100f, 2f, null, out float nullMul),
			"随机源为 null 不掷骰");
		Assert.AreEqual(1f, nullMul, 1e-6f, "未掷骰时倍率恒为 1");

		Assert.IsTrue(LuckyStrikeRules.TryRoll(100f, -1f, random, out float badMul),
			"概率仍触发");
		Assert.AreEqual(1f, badMul, 1e-6f, "非有限或 <= 1 的 LuckMul 一律按 1 处理");

		Assert.IsTrue(LuckyStrikeRules.TryRoll(100f, float.NaN, random, out float nanMul),
			"概率仍触发");
		Assert.AreEqual(1f, nanMul, 1e-6f, "NaN 倍率不得传播到伤害");
	}

	[TestMethod]
	public void LuckChance_IsMonotonic_WithDeterministicRandom()
	{
		int low = CountHits(10f);
		int mid = CountHits(30f);

		Assert.IsGreaterThan(low, mid,
			$"30% 幸运（{mid} 次）必须比 10% 幸运（{low} 次）触发更多");
		Assert.AreEqual(0, CountHits(0f), "0% 幸运永远不触发");
		Assert.AreEqual(Trials, CountHits(100f), "100% 幸运每次都触发");
	}

	/// <summary>
	/// <b>幸运词条经人物数值视图进入武器伤害快照</b>。
	/// <para>
	/// 武器行数据一个字没改：两次唯一的变量是人物视图上的 <see cref="StatId.Luck"/> 增量。
	/// 若 <c>FireProjectileSkill</c> 里没有读人物数值包的 Luck，这里两条断言都会失败。
	/// </para>
	/// </summary>
	[TestMethod]
	public void LuckyAffix_FlowsThroughCharacterStatView_IntoDamageProfile()
	{
		// ── A：把 Luck 降到 0 → 不触发 ──
		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
			float currentLuck = rig.Views[hero].Get(StatId.Luck);
			rig.Views[hero] = AffixFold.Apply(rig.Views[hero], new[]
			{
				// 测试用增量，不是产品数值。
				new AffixEntry(StatId.Luck, -currentLuck, amplifiesDamage: false),
			});
			Assert.AreEqual(0f, rig.Views[hero].Get(StatId.Luck), 1e-4f, "前提：Luck 必须被降到 0");

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "带零幸运词条的射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			Assert.IsFalse(rig.World.Get<DamageProfile>(bullets[0]).Lucky,
				"Luck = 0 时子弹的 DamageProfile.Lucky 必须为 false");
		}

		// ── B：把 Luck 抬到 100 → 必触发 ──
		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
			float currentLuck = rig.Views[hero].Get(StatId.Luck);
			rig.Views[hero] = AffixFold.Apply(rig.Views[hero], new[]
			{
				// 测试用增量，不是产品数值。
				new AffixEntry(StatId.Luck, 100f - currentLuck, amplifiesDamage: false),
			});
			Assert.AreEqual(100f, rig.Views[hero].Get(StatId.Luck), 1e-4f, "前提：Luck 必须被抬到 100");

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "带满幸运词条的射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			Assert.IsTrue(rig.World.Get<DamageProfile>(bullets[0]).Lucky,
				"Luck = 100 时子弹的 DamageProfile.Lucky 必须为 true（武器行一个字没改）");
		}
	}

	/// <summary>
	/// <b>幸运倍率在开火时乘进伤害</b>：Luck = 100 恒定触发，只把 LuckMul 抬高，
	/// 子弹 <see cref="DamageProfile.Amount"/> 必须按倍率比放大。
	/// </summary>
	[TestMethod]
	public void LuckyMultiplier_Affix_ScalesSpawnedBulletDamage()
	{
		float plainDamage;
		float baseLuckMul;

		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
			baseLuckMul = rig.Views[hero].Get(StatId.LuckMul);
			Assert.IsGreaterThan(0f, baseLuckMul, "前提：Base 数值包必须声明 LuckMul（基底 1.0）");

			float currentLuck = rig.Views[hero].Get(StatId.Luck);
			rig.Views[hero] = AffixFold.Apply(rig.Views[hero], new[]
			{
				// 测试用增量，不是产品数值。
				new AffixEntry(StatId.Luck, 100f - currentLuck, amplifiesDamage: false),
			});

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "满幸运射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			DamageProfile profile = rig.World.Get<DamageProfile>(bullets[0]);
			Assert.IsTrue(profile.Lucky, "前提：Luck = 100 必须触发");
			plainDamage = profile.Amount;
			Assert.IsGreaterThan(0f, plainDamage, "基线子弹伤害必须 > 0（否则比值没有意义）");
		}

		float boostedDamage;
		const float luckMulIncrement = 1f; // 测试用增量，不是产品数值
		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
			float currentLuck = rig.Views[hero].Get(StatId.Luck);
			rig.Views[hero] = AffixFold.Apply(rig.Views[hero], new[]
			{
				// 测试用增量，不是产品数值。
				new AffixEntry(StatId.Luck, 100f - currentLuck, amplifiesDamage: false),
				new AffixEntry(StatId.LuckMul, luckMulIncrement, amplifiesDamage: false),
			});

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "带幸运倍率词的射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			DamageProfile profile = rig.World.Get<DamageProfile>(bullets[0]);
			Assert.IsTrue(profile.Lucky, "前提：Luck = 100 必须触发");
			boostedDamage = profile.Amount;
		}

		float expected = plainDamage * (baseLuckMul + luckMulIncrement) / baseLuckMul;
		Assert.AreEqual(expected, boostedDamage, 1e-3f * MathF.Max(1f, expected),
			"LuckMul 抬高后子弹伤害必须按倍率比放大；"
			+ "若失败，先查 FireProjectileSkill 里对 StatId.LuckMul 的乘法是否未生效");
	}

	/// <summary>
	/// <b>幸运标志透传到 <see cref="DamageApplied"/> 事件</b>：表现层（后续任务）靠它播闪屏/飘字。
	/// <para>走真实结算系统：命中靶子后从记账里读回 <c>IsLucky</c>。</para>
	/// </summary>
	[TestMethod]
	public void LuckyFlag_PropagatesToDamageAppliedEvent()
	{
		using var rig = new CombatChainRig();
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
		float currentLuck = rig.Views[hero].Get(StatId.Luck);
		rig.Views[hero] = AffixFold.Apply(rig.Views[hero], new[]
		{
			// 测试用增量，不是产品数值。
			new AffixEntry(StatId.Luck, 100f - currentLuck, amplifiesDamage: false),
		});

		// 靶子放在正前方，保证第一发就命中（测试用布局，不是产品数值）。
		rig.SpawnDummy(new Vector3(0f, 0f, 2f), TeamId.Enemy, 0.5f, 1.8f, 5000f);
		rig.Aim(hero, Vector3.UnitZ);
		Assert.IsTrue(rig.PullTrigger(hero).Success, "满幸运射手必须能开火");
		Assert.IsGreaterThan(0, rig.RunUntilFirstHit(60), "子弹必须在前方靶子上产生命中");

		Assert.IsGreaterThan(0, rig.DamageEvents.DamageApplied.Count, "命中后必须发出 DamageApplied 事件");
		Assert.IsTrue(rig.DamageEvents.DamageApplied[0].IsLucky,
			"幸运一击的 IsLucky 必须随事件透传（表现层的唯一依据）");
	}

	/// <summary>抽 10000 次，返回触发次数（固定种子可复现）。</summary>
	private static int CountHits(float luck)
	{
		var rng = new DeterministicRandom(Seed);
		int hits = 0;
		for (int i = 0; i < Trials; i++)
		{
			if (LuckyStrikeRules.TryRoll(luck, 1f, rng, out _))
			{
				hits++;
			}
		}
		return hits;
	}
}
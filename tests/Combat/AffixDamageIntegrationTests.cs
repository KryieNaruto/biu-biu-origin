using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// **词条伤害倍率的真集成用例**（T145 / CONTENT_LAYERS.md §4）。
/// <para>
/// 与 <c>tests/Content/AffixFoldTests</c> 里那条算术用例的分工：算术用例只证明
/// <see cref="AffixStatView"/> 自己会加法，**删掉生产代码里的 <c>damage *= ...</c> 它照样绿**；
/// 本用例走真实装配 → <c>FireProjectileSkill</c> → 真实子弹，读的是运行期产出的
/// <see cref="DamageProfile.Amount"/>，因此能真正钉住那条接线。
/// </para>
/// <para>
/// <b>A/B 判据</b>：删掉 <c>FireProjectileSkill</c> 里
/// <c>damage *= casterStats?.Get(StatId.DamageMul) ?? 1f;</c> 这一行后，
/// 第二发的 <c>DamageProfile.Amount</c> 会退回与第一发相同 → 下面的比值断言必然变红。
/// </para>
/// </summary>
[TestClass]
public sealed class AffixDamageIntegrationTests
{
	/// <summary>测试用的词条增量（+20% 伤害），不是产品数值。</summary>
	private const float DamageMulAffix = 0.2f;

	[TestMethod]
	public void DamageMulAffix_IncreasesSpawnedBulletDamage_ByDataNotFormula()
	{
		// ── A：基线射手，不带任何词条 ──
		float baselineDamage;
		float baseMultiplier;
		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
			baseMultiplier = rig.Views[hero].Get(StatId.DamageMul);
			Assert.IsGreaterThan(0f, baseMultiplier,
				"前提：Base 数值包必须声明 DamageMul（倍率基底），否则词条叠加没有基准");

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "基线射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			baselineDamage = rig.World.Get<DamageProfile>(bullets[0]).Amount;
			Assert.IsGreaterThan(0f, baselineDamage, "基线子弹伤害必须 > 0（否则比值没有意义）");
		}

		// ── B：同一份数据 + 同一把枪，只把数值视图叠上 +0.2 DamageMul ──
		float buffedDamage;
		using (var rig = new CombatChainRig())
		{
			Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

			// 与生产侧的授予语义一致：原视图 + 一条词条（不碰 Base）。
			rig.Views[hero] = AffixFold.Apply(
				rig.Views[hero],
				new[] { new AffixEntry(StatId.DamageMul, DamageMulAffix) });
			Assert.AreEqual(baseMultiplier + DamageMulAffix, rig.Views[hero].Get(StatId.DamageMul), 1e-4f,
				"替换后的数值视图里 DamageMul 必须真的是 Base + 0.2");

			rig.Aim(hero, Vector3.UnitZ);
			Assert.IsTrue(rig.PullTrigger(hero).Success, "带词条的射手必须能开火");
			List<Entity> bullets = rig.Projectiles();
			Assert.AreEqual(1, bullets.Count, "一次开火必须产出一颗子弹");
			buffedDamage = rig.World.Get<DamageProfile>(bullets[0]).Amount;
		}

		// 期望值从**基线运行期读数**推出：伤害 = 基础 × StatScale × DamageMul，
		// 两次唯一的变量是 DamageMul，所以比值就是词条后的倍率比。
		float expected = baselineDamage * (baseMultiplier + DamageMulAffix) / baseMultiplier;
		Assert.AreEqual(expected, buffedDamage, 1e-3f * MathF.Max(1f, expected),
			"词条 +0.2 DamageMul 必须让子弹伤害 ×1.2；"
			+ "若失败，先查 FireProjectileSkill 里对 StatId.DamageMul 的乘法是否被删/未生效");
		Assert.IsGreaterThan(baselineDamage, buffedDamage,
			"带伤害词条的子弹必须严格更高（相等即说明词条没有进入伤害计算）");
	}
}
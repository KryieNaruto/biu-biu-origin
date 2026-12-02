using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// **词条运行期折叠回归**（T145 / CONTENT_LAYERS.md §2、§4）。
	/// <para>
	/// 验收四件事：
	/// ① Base <c>DamageMul=1.0</c> + <c>affix_belief(0.2)</c> = 1.2；
	/// ② 再叠加 <c>affix_belief_ii(0.5)</c> = 1.7（词条相加，不是覆盖）；
	/// ③ 空词条走 <see cref="AffixFold.Apply"/> 返回原视图本身（不包一层、版本不变）；
	/// ④ 伤害公式 = 基础 × <c>StatScale.DamageMul</c> × <c>StatId.DamageMul</c>，默认 1.0 不改变旧行为。
	/// </para>
	/// <para>
	/// ④ 的说明：真正的伤害计算写在 <c>FireProjectileSkill</c> / <c>MeleeArcSystem</c> 里，
	/// 拉起它们需要 combat 内容源 + 武器契约整套夹具；本轮按最小 rig 覆盖同一条乘法链
	/// （与两处代码逐项对应），等夹具就位后再补技能级集成用例。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class AffixFoldTests
	{
		private const float Tolerance = 1e-4f;

		/// <summary>① Base 1.0 + 0.2 = 1.2。</summary>
		[TestMethod]
		public void Apply_SingleAffix_AddsToBase()
		{
			IReadOnlyStatView baseline = new FixedStatView(
				(StatId.DamageMul, 1.0f),
				(StatId.HpMax, 100f));

			IReadOnlyStatView folded = AffixFold.Apply(
				baseline,
				new[] { new AffixEntry(StatId.DamageMul, 0.2f) });

			Assert.AreEqual(1.2f, folded.Get(StatId.DamageMul), Tolerance);
			// 未被词条命中的属性保持 Base 原值。
			Assert.AreEqual(100f, folded.Get(StatId.HpMax), Tolerance);
		}

		/// <summary>② 1.0 + 0.2 + 0.5 = 1.7（叠加而不是覆盖）。</summary>
		[TestMethod]
		public void Apply_TwoAffixes_StackAdditively()
		{
			IReadOnlyStatView baseline = new FixedStatView((StatId.DamageMul, 1.0f));

			IReadOnlyStatView first = AffixFold.Apply(
				baseline,
				new[] { new AffixEntry(StatId.DamageMul, 0.2f) });
			IReadOnlyStatView second = AffixFold.Apply(
				first,
				new[] { new AffixEntry(StatId.DamageMul, 0.5f) });

			Assert.AreEqual(1.7f, second.Get(StatId.DamageMul), Tolerance);
		}

		/// <summary>③ 空词条 → 返回原视图本身，版本号不变。</summary>
		[TestMethod]
		public void Apply_NoAffixes_ReturnsInnerInstance()
		{
			IReadOnlyStatView baseline = new FixedStatView((StatId.DamageMul, 1.0f));

			IReadOnlyStatView folded = AffixFold.Apply(baseline, ReadOnlySpan<AffixEntry>.Empty);

			Assert.AreSame(baseline, folded, "空词条不应包一层，否则每次授予都多一层对象与一次扫描。");
			Assert.AreEqual(baseline.Version, folded.Version);
		}

		/// <summary>⑤ 增伤放大：DamageMul 增量 0.2 在 DamageBonusMul +0.3 下变成 0.26 → 1.26。</summary>
		[TestMethod]
		public void DamageBonusMul_AmplifiesOtherDamageBonusOnly()
		{
			IReadOnlyStatView baseline = new FixedStatView(
				(StatId.DamageMul, 1.0f),
				(StatId.DamageBonusMul, 1.0f),
				(StatId.HpMax, 100f));

			IReadOnlyStatView plain = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.DamageMul, 0.2f),
			});
			Assert.AreEqual(1.2f, plain.Get(StatId.DamageMul), Tolerance);

			IReadOnlyStatView amplified = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.DamageMul, 0.2f, amplifiesDamage: true),
				new AffixEntry(StatId.DamageBonusMul, 0.3f, amplifiesDamage: true),
			});
			Assert.AreEqual(1.26f, amplified.Get(StatId.DamageMul), Tolerance,
				"0.2 的增量应被放大为 0.26（只放大增量，不放大 Base 1.0）");
			Assert.AreEqual(1.3f, amplified.Get(StatId.DamageBonusMul), Tolerance,
				"放大倍率自身不应被自己放大");
			Assert.AreEqual(100f, amplified.Get(StatId.HpMax), Tolerance,
				"非增伤类属性保持 Base 原值");
		}

		/// <summary>⑥ 暴击率/暴击倍率同属增伤类：增量被同一倍率放大。</summary>
		[TestMethod]
		public void DamageBonusMul_AmplifiesCritStats()
		{
			IReadOnlyStatView baseline = new FixedStatView(
				(StatId.CritChance, 0f),
				(StatId.CritMultiplier, 1f),
				(StatId.DamageBonusMul, 1.0f));

			IReadOnlyStatView folded = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.CritChance, 0.1f, amplifiesDamage: true),
				new AffixEntry(StatId.CritMultiplier, 0.5f, amplifiesDamage: true),
				new AffixEntry(StatId.DamageBonusMul, 0.3f, amplifiesDamage: true),
			});

			Assert.AreEqual(0.13f, folded.Get(StatId.CritChance), Tolerance);
			Assert.AreEqual(1.65f, folded.Get(StatId.CritMultiplier), Tolerance);
		}

		/// <summary>⑦ 手搓视图没有 DamageBonusMul 基底时按 1.0 兜底，不许把伤害乘成 0。</summary>
		[TestMethod]
		public void DamageBonusMul_MissingBaseFallsBackToOne()
		{
			IReadOnlyStatView baseline = new FixedStatView((StatId.DamageMul, 1.0f));

			IReadOnlyStatView folded = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.DamageMul, 0.2f, amplifiesDamage: true),
				new AffixEntry(StatId.DamageBonusMul, 0.3f, amplifiesDamage: true),
			});

			Assert.AreEqual(1.26f, folded.Get(StatId.DamageMul), Tolerance);
		}

		/// <summary>⑧ 白名单已删除：未打增伤标签的词条增量**不得**被放大。</summary>
		[TestMethod]
		public void DamageBonusMul_DoesNotAmplifyUntaggedAffixes()
		{
			IReadOnlyStatView baseline = new FixedStatView(
				(StatId.DamageMul, 1.0f),
				(StatId.DamageBonusMul, 1.0f));

			IReadOnlyStatView folded = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.DamageMul, 0.2f), // 未打标
				new AffixEntry(StatId.DamageBonusMul, 0.3f, amplifiesDamage: true),
			});

			Assert.AreEqual(1.2f, folded.Get(StatId.DamageMul), Tolerance,
				"没有增伤标签的增量必须保持纯加法（这正是删除 StatId 白名单后的行为）");
			Assert.AreEqual(1.3f, folded.Get(StatId.DamageBonusMul), Tolerance,
				"放大器自身不放大自己");
		}

		/// <summary>⑨ 同一属性上打标/未打标的增量可以共存：只放大打标的那部分。</summary>
		[TestMethod]
		public void DamageBonusMul_AmplifiesTaggedDeltaOnly()
		{
			IReadOnlyStatView baseline = new FixedStatView(
				(StatId.DamageMul, 1.0f),
				(StatId.DamageBonusMul, 1.0f));

			IReadOnlyStatView folded = AffixFold.Apply(baseline, new[]
			{
				new AffixEntry(StatId.DamageMul, 0.1f, amplifiesDamage: true),
				new AffixEntry(StatId.DamageMul, 0.2f), // 未打标
				new AffixEntry(StatId.DamageBonusMul, 0.3f, amplifiesDamage: true),
			});

			// 1.0 + 0.1×1.3 + 0.2 = 1.33
			Assert.AreEqual(1.33f, folded.Get(StatId.DamageMul), Tolerance);
		}

		/// <summary>④ 默认（无词条）不改变伤害；+0.2 → ×1.2。对应两处运行期乘法链。</summary>
		[TestMethod]
		public void DamageFormula_MultipliesByFoldedDamageMul()
		{
			const float baseDamage = 10f;
			const float spawnScale = 1.0f;

			IReadOnlyStatView baseline = new FixedStatView((StatId.DamageMul, 1.0f));
			IReadOnlyStatView folded = AffixFold.Apply(
				baseline,
				new[] { new AffixEntry(StatId.DamageMul, 0.2f) });

			// 无词条：10 × 1 × 1 = 10（现有行为不变）。
			float unchanged = baseDamage * spawnScale * baseline.Get(StatId.DamageMul);
			Assert.AreEqual(10f, unchanged, Tolerance);

			// 有词条：10 × 1 × 1.2 = 12。
			float buffed = baseDamage * spawnScale * folded.Get(StatId.DamageMul);
			Assert.AreEqual(12f, buffed, Tolerance);
			Assert.AreEqual(1.2f, buffed / unchanged, Tolerance);
		}

		/// <summary>最小只读视图：固定几项数值，用来验证包装层而不依赖数据层/引擎。</summary>
		private sealed class FixedStatView : IReadOnlyStatView
		{
			private readonly Dictionary<StatId, float> _values = new Dictionary<StatId, float>();

			public FixedStatView(params (StatId Stat, float Value)[] values)
			{
				foreach ((StatId stat, float value) in values)
				{
					_values[stat] = value;
				}
			}

			public int Version => 1;

			public float Get(StatId id) => _values.TryGetValue(id, out float value) ? value : 0f;

			public bool Has(StatId id) => _values.ContainsKey(id);

			public float GetLayerValue(StatLayer layer, StatId id) => 0f;
		}
	}
}
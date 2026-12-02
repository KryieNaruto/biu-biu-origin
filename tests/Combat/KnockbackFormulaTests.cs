using System;
using System.ComponentModel;
using Game.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>击退公式（<see cref="KnockbackFormula.Impulse"/>）的纯函数用例。</b>
/// <para>
/// 这里不搭世界、不跑 ECS —— 公式是一个无状态的标量函数，
/// 输入 <c>weaponKnockback / resistance / finalDamage / baseDamage / critical / criticalMultiplier</c>，
/// 输出一个冲量标量。把每个因子单独钉住，才能保证调用方接错参数时（比如把未暴击基伤当实际伤害传进来）
/// 会被用例抓出来，而不是在游戏里表现为"击退手感莫名其妙"。
/// </para>
/// </summary>
[TestClass]
public sealed class KnockbackFormulaTests
{
	/// <summary>浮点比较容差（乘除链上的合理误差，不是玩法数值）。</summary>
	private const float Tolerance = 1e-4f; // arch-ok: 浮点比较容差（数值稳健性参数），不是玩法数值

	private static void AssertImpulse(float expected, float actual)
	{
		Assert.AreEqual(expected, actual, Tolerance, $"期望冲量 {expected}，实际 {actual}");
	}

	/// <summary>基准：抗性 0、伤害 1×、不暴击时，冲量就是武器那条 Knockback 列。</summary>
	[TestMethod]
	[DisplayName("基准：无抗性、伤害 1×、不暴击 → 冲量 = Knockback")]
	public void Impulse_Baseline_ReturnsWeaponKnockback()
	{
		AssertImpulse(2f, KnockbackFormula.Impulse(2f, 0f, 10f, 10f, false, 1f));
	}

	/// <summary>抵抗 0.5 → 只剩一半。</summary>
	[TestMethod]
	[DisplayName("抗性 0.5 → 冲量减半")]
	public void Impulse_HalfResistance_HalvesImpulse()
	{
		AssertImpulse(1f, KnockbackFormula.Impulse(2f, 0.5f, 10f, 10f, false, 1f));
	}

	/// <summary>抵抗 1.0 = 完全免疫。</summary>
	[TestMethod]
	[DisplayName("抗性 1.0 → 完全免疫，冲量 0")]
	public void Impulse_FullResistance_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 1f, 10f, 10f, false, 1f));
	}

	/// <summary>抵抗超过 1（数据配错）仍按完全免疫处理，不允许出现负冲量把人"吸"过去。</summary>
	[TestMethod]
	[DisplayName("抗性 1.5（>1）→ 仍为 0，不出负冲量")]
	public void Impulse_OverFullResistance_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 1.5f, 10f, 10f, false, 1f));
	}

	/// <summary>实际伤害是基伤的一半 → 击退减半。</summary>
	[TestMethod]
	[DisplayName("伤害 5/10（0.5×）→ 冲量减半")]
	public void Impulse_HalfDamage_HalvesImpulse()
	{
		AssertImpulse(1f, KnockbackFormula.Impulse(2f, 0f, 5f, 10f, false, 1f));
	}

	/// <summary>实际伤害是基伤的两倍（类型弱点等）→ 击退翻倍。</summary>
	[TestMethod]
	[DisplayName("伤害 20/10（2×）→ 冲量翻倍")]
	public void Impulse_DoubleDamage_DoublesImpulse()
	{
		AssertImpulse(4f, KnockbackFormula.Impulse(2f, 0f, 20f, 10f, false, 1f));
	}

	/// <summary>暴击且倍率 2：实际伤害已含暴击，再乘 critScale → 非暴击的两倍。</summary>
	[TestMethod]
	[DisplayName("暴击（倍率 2）→ 非暴击冲量的两倍")]
	public void Impulse_Critical_ScalesByMultiplier()
	{
		// 注意 finalDamage 传的是基伤（10），所以伤害比例为 1，差异全部来自 critScale。
		AssertImpulse(4f, KnockbackFormula.Impulse(2f, 0f, 10f, 10f, true, 2f));
	}

	/// <summary>不暴击时，倍率参数再大也不参与计算。</summary>
	[TestMethod]
	[DisplayName("不暴击 → CriticalMultiplier 不放大冲量")]
	public void Impulse_NotCritical_IgnoresMultiplier()
	{
		AssertImpulse(2f, KnockbackFormula.Impulse(2f, 0f, 10f, 10f, false, 5f));
	}

	/// <summary>暴击倍率小于 1 属于配置错误；暴击不应让击退比不暴击还弱，按 1 处理。</summary>
	[TestMethod]
	[DisplayName("暴击倍率 0.5 → 按 1 处理，不减弱")]
	public void Impulse_CriticalMultiplierBelowOne_ClampsToOne()
	{
		AssertImpulse(2f, KnockbackFormula.Impulse(2f, 0f, 10f, 10f, true, 0.5f));
	}

	/// <summary>武器 Knockback 为 0：没有击退可放大。</summary>
	[TestMethod]
	[DisplayName("Knockback=0 → 冲量 0")]
	public void Impulse_ZeroWeaponKnockback_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(0f, 0f, 10f, 10f, false, 1f));
	}

	/// <summary>武器 Knockback 为负数：视为未配置，返回 0。</summary>
	[TestMethod]
	[DisplayName("Knockback<0 → 冲量 0")]
	public void Impulse_NegativeWeaponKnockback_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(-1f, 0f, 10f, 10f, false, 1f));
	}

	/// <summary>武器 Knockback 为 NaN：数据脏值，返回 0 而不是把 NaN 传进运动系统。</summary>
	[TestMethod]
	[DisplayName("Knockback=NaN → 冲量 0")]
	public void Impulse_NaNWeaponKnockback_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(float.NaN, 0f, 10f, 10f, false, 1f));
	}

	/// <summary>基伤为 0：伤害比例无定义。</summary>
	[TestMethod]
	[DisplayName("baseDamage=0 → 冲量 0（除法退化）")]
	public void Impulse_ZeroBaseDamage_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 0f, 10f, 0f, false, 1f));
	}

	/// <summary>基伤为负数：脏数据，返回 0。</summary>
	[TestMethod]
	[DisplayName("baseDamage<0 → 冲量 0")]
	public void Impulse_NegativeBaseDamage_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 0f, 10f, -5f, false, 1f));
	}

	/// <summary>实际伤害为 0：这一发没造成伤害，不击退。</summary>
	[TestMethod]
	[DisplayName("finalDamage=0 → 冲量 0")]
	public void Impulse_ZeroFinalDamage_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 0f, 0f, 10f, false, 1f));
	}

	/// <summary>实际伤害为负数：脏数据，返回 0。</summary>
	[TestMethod]
	[DisplayName("finalDamage<0 → 冲量 0")]
	public void Impulse_NegativeFinalDamage_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 0f, -3f, 10f, false, 1f));
	}

	/// <summary>实际伤害为 NaN：脏数据，返回 0。</summary>
	[TestMethod]
	[DisplayName("finalDamage=NaN → 冲量 0")]
	public void Impulse_NaNFinalDamage_ReturnsZero()
	{
		AssertImpulse(0f, KnockbackFormula.Impulse(2f, 0f, float.NaN, 10f, false, 1f));
	}

	/// <summary>组合：2 × (1-0.75) × (20/10) × 2 = 2.0。</summary>
	[TestMethod]
	[DisplayName("组合：伤害翻倍 + 暴击 + 75% 抗性 → 冲量 2")]
	public void Impulse_CombinedFactors_ReturnsTwo()
	{
		AssertImpulse(2f, KnockbackFormula.Impulse(2f, 0.75f, 20f, 10f, true, 2f));
	}
}
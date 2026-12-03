using System;
using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Feedback;

/// <summary>
/// <b>T223 通用震屏</b>：钉住「伤害 → 幅度」「暴击叠乘」「绝对上限」三条规则。
/// <para>
/// 全部断言都从传入的 <see cref="ScreenShakeTuning"/> 读期望值，不在测试里复刻 core 的常量 ——
/// 否则改表现参数时测试会「跟着一起错」，等于什么都没钉住。
/// </para>
/// <para><b>下面所有数值都是测试参数，不是产品数值。</b></para>
/// </summary>
[TestClass]
public sealed class ScreenShakeStyleTests
{
	/// <summary>构造测试参数；默认值只服务本测试，产品默认在 <c>GameViewOptions</c>。</summary>
	private static ScreenShakeTuning MakeTuning(
		float reference = 20f,
		float min = 0.35f,
		float max = 4f,
		float critMultiplier = 1.5f,
		float amplitude = 0.12f,
		float maxAmplitude = 0.45f,
		float duration = 0.18f)
		=> new ScreenShakeTuning(reference, min, max, critMultiplier, amplitude, maxAmplitude, duration);

	/// <summary>伤害越高幅度越大（同一套参数、同为非暴击）。</summary>
	[TestMethod]
	public void HigherDamage_ProducesLargerAmplitude()
	{
		ScreenShakeTuning tuning = MakeTuning();

		float small = ScreenShakeStyles.Resolve(10f, false, tuning).AmplitudeMeters;
		float large = ScreenShakeStyles.Resolve(100f, false, tuning).AmplitudeMeters;

		Assert.IsTrue(large > small,
			"100 伤害的幅度必须大于 10 伤害 —— 否则「伤害越高震得越大」无从体现");
		Assert.IsTrue(small > 0f, "低伤害仍应保留最小档位的感知");
	}

	/// <summary>暴击在高伤害之上再叠乘，幅度 = 非暴击 × 暴击系数（未触发绝对上限时）。</summary>
	[TestMethod]
	public void Crit_MultipliesAmplitudeByCritScale()
	{
		ScreenShakeTuning tuning = MakeTuning();

		float normal = ScreenShakeStyles.Resolve(20f, false, tuning).AmplitudeMeters;
		float crit = ScreenShakeStyles.Resolve(20f, true, tuning).AmplitudeMeters;

		Assert.AreEqual(normal * tuning.CritScaleMultiplier, crit, 1e-5f,
			"暴击必须在档位基础上叠乘 CritScaleMultiplier（这里 20 伤害档位为 1.0，未触顶）");
	}

	/// <summary>
	/// 后期上亿伤害不得把屏幕震飞：归一化后先夹档位，再用绝对上限做第二次夹取，
	/// 幅度必须**恰好**停在 <see cref="ScreenShakeTuning.MaxAmplitudeMeters"/>。
	/// <para>这是「100M 伤害 → 屏幕照样不动一下」的硬保证，不是软性提示。</para>
	/// </summary>
	[TestMethod]
	public void HugeDamage_IsClampedByAbsoluteAmplitudeCap()
	{
		ScreenShakeTuning tuning = MakeTuning();

		ScreenShakeStrength huge = ScreenShakeStyles.Resolve(1e8f, false, tuning);

		Assert.AreEqual(tuning.MaxAmplitudeMeters, huge.AmplitudeMeters, 1e-6f,
			"1e8 伤害必须被绝对上限截住；漏掉这一层，后期数值一涨画面就会抖到不可读");
	}

	/// <summary>0 / 负数 / NaN 伤害都退回最小档位（无有效数值可缩放，不做除法）。</summary>
	[TestMethod]
	public void NonPositiveOrNaN_AmountFallsBackToMinScale()
	{
		ScreenShakeTuning tuning = MakeTuning();
		float expected = tuning.MinScale * tuning.AmplitudeMeters;

		Assert.AreEqual(expected, ScreenShakeStyles.Resolve(0f, false, tuning).AmplitudeMeters, 1e-6f);
		Assert.AreEqual(expected, ScreenShakeStyles.Resolve(-10f, false, tuning).AmplitudeMeters, 1e-6f);
		Assert.AreEqual(expected, ScreenShakeStyles.Resolve(float.NaN, false, tuning).AmplitudeMeters, 1e-6f);
	}

	/// <summary>基准伤害非正时不做除法，同样退回最小档位。</summary>
	[TestMethod]
	public void NonPositiveReferenceDamage_FallsBackToMinScale()
	{
		ScreenShakeTuning tuning = MakeTuning(reference: 0f);

		Assert.AreEqual(tuning.MinScale * tuning.AmplitudeMeters,
			ScreenShakeStyles.Resolve(1000f, false, tuning).AmplitudeMeters, 1e-6f,
			"基准为 0 时不得出现 Infinity / NaN，必须退化成可预期的幅度");
	}

	/// <summary>Min/Max 配反时先归一化区间再夹，结果落在正确区间内而不是抛异常。</summary>
	[TestMethod]
	public void ReversedMinMax_IsNormalized()
	{
		ScreenShakeTuning tuning = MakeTuning(min: 10f, max: 0.5f);

		ScreenShakeStrength strength = ScreenShakeStyles.Resolve(20f, false, tuning);

		Assert.AreEqual(tuning.AmplitudeMeters, strength.AmplitudeMeters, 1e-6f,
			"20 伤害相对基准为 1.0，归一化区间 [0.5, 10] 内原样保留");
	}

	/// <summary>时长非有限或非正时一律给 0（视为「不震」），不得输出负时长。</summary>
	[TestMethod]
	public void InvalidDuration_BecomesZero()
	{
		Assert.AreEqual(0f, ScreenShakeStyles.Resolve(20f, false, MakeTuning(duration: float.NaN)).DurationSeconds);
		Assert.AreEqual(0f, ScreenShakeStyles.Resolve(20f, false, MakeTuning(duration: float.PositiveInfinity)).DurationSeconds);
		Assert.AreEqual(0f, ScreenShakeStyles.Resolve(20f, false, MakeTuning(duration: -0.1f)).DurationSeconds);
		Assert.AreEqual(0f, ScreenShakeStyles.Resolve(20f, false, MakeTuning(duration: 0f)).DurationSeconds);
	}
}
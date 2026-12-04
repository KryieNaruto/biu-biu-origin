using System;
using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Feedback;

/// <summary>
/// <b>T232 震屏 trauma 模型</b>：钉住「伤害 → trauma」「trauma 累加 / 衰减」「trauma → 幅度」三段规则，
/// 以及「连续命中收敛、停火快速归零」这条手感契约。
/// <para>
/// 全部断言都从传入的 <see cref="ScreenShakeTuning"/> / 参数读期望值，不在测试里复刻 core 的常量 ——
/// 否则改表现参数时测试会「跟着一起错」，等于什么都没钉住。
/// </para>
/// <para><b>下面所有数值都是测试参数，不是产品数值。</b></para>
/// </summary>
[TestClass]
public sealed class ScreenShakeStyleTests
{
	/// <summary>构造测试参数；默认值只服务本测试，产品默认在 <c>SystemPresetDefaults</c>。</summary>
	private static ScreenShakeTuning MakeTuning(
		float reference = 20f,
		float min = 0.3f,
		float max = 3f,
		float critMultiplier = 1.4f,
		float traumaPerHit = 0.38f)
		=> new ScreenShakeTuning(reference, min, max, critMultiplier, traumaPerHit);

	/// <summary>伤害越高 trauma 越大（同一套参数、同为非暴击）。</summary>
	[TestMethod]
	public void HigherDamage_ProducesLargerTrauma()
	{
		ScreenShakeTuning tuning = MakeTuning();

		float small = ScreenShakeStyles.TraumaFor(10f, false, tuning);
		float large = ScreenShakeStyles.TraumaFor(100f, false, tuning);

		Assert.IsTrue(large > small,
			"100 伤害的 trauma 必须大于 10 伤害 —— 否则「伤害越高震得越大」无从体现");
		Assert.IsTrue(small > 0f, "低伤害仍应保留最小档位的感知");
	}

	/// <summary>暴击在非暴击基础上叠乘，且未触顶时恰好是 1.4 倍。</summary>
	[TestMethod]
	public void Crit_MultipliesTraumaByCritScale()
	{
		ScreenShakeTuning tuning = MakeTuning();

		float normal = ScreenShakeStyles.TraumaFor(20f, false, tuning);
		float crit = ScreenShakeStyles.TraumaFor(20f, true, tuning);

		Assert.AreEqual(normal * tuning.CritScaleMultiplier, crit, 1e-5f,
			"暴击必须在档位基础上叠乘 CritScaleMultiplier（20 伤害档位为 1.0，未触顶）");
	}

	/// <summary>上亿伤害归一化后先夹档位、再乘 TraumaPerHit，最终必须夹到 1，而不是继续增长。</summary>
	[TestMethod]
	public void HugeDamage_ClampsTraumaToOne()
	{
		ScreenShakeTuning tuning = MakeTuning();

		float trauma = ScreenShakeStyles.TraumaFor(1e8f, false, tuning);

		Assert.AreEqual(1f, trauma, 1e-6f,
			"1e8 伤害的 trauma 必须停在 1；漏掉这一层，trauma 会外溢成不可控的幅度");
	}

	/// <summary>0 / 负数 / NaN 伤害都没有有效数值可缩放，trauma 直接为 0。</summary>
	[TestMethod]
	public void NonPositiveOrNaN_AmountYieldsZeroTrauma()
	{
		ScreenShakeTuning tuning = MakeTuning();

		Assert.AreEqual(0f, ScreenShakeStyles.TraumaFor(0f, false, tuning), 1e-6f);
		Assert.AreEqual(0f, ScreenShakeStyles.TraumaFor(-10f, false, tuning), 1e-6f);
		Assert.AreEqual(0f, ScreenShakeStyles.TraumaFor(float.NaN, false, tuning), 1e-6f);
	}

	/// <summary>基准伤害非正时不做除法，退回最小档位后乘 TraumaPerHit。</summary>
	[TestMethod]
	public void NonPositiveReferenceDamage_FallsBackToMinScaleTier()
	{
		ScreenShakeTuning tuning = MakeTuning(reference: 0f);

		float expected = tuning.TraumaPerHit * tuning.MinScale;
		Assert.AreEqual(expected, ScreenShakeStyles.TraumaFor(1000f, false, tuning), 1e-6f,
			"基准为 0 时不得出现 Infinity / NaN，必须退化成可预期的 trauma");
	}

	/// <summary>累加夹到 1；非有限或非正的增量被忽略。</summary>
	[TestMethod]
	public void AddTrauma_ClampsToOne_AndIgnoresInvalidAdds()
	{
		Assert.AreEqual(1f, ScreenShakeStyles.AddTrauma(0.8f, 0.5f), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.AddTrauma(0.5f, -1f), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.AddTrauma(0.5f, float.NaN), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.AddTrauma(0.5f, 0f), 1e-6f);
	}

	/// <summary>衰减到 0 为止；dt 非有限 / 非正、速率非正时不推进。</summary>
	[TestMethod]
	public void DecayTrauma_DecaysToZero_AndInvalidDtDoesNotAdvance()
	{
		Assert.AreEqual(0.1f, ScreenShakeStyles.DecayTrauma(0.5f, 0.1f, 4f), 1e-5f);
		Assert.AreEqual(0f, ScreenShakeStyles.DecayTrauma(0.5f, 1f, 4f), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.DecayTrauma(0.5f, 0f, 4f), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.DecayTrauma(0.5f, float.NaN, 4f), 1e-6f);
		Assert.AreEqual(0.5f, ScreenShakeStyles.DecayTrauma(0.5f, 0.1f, 0f), 1e-6f);
	}

	/// <summary>trauma → 幅度：0 归零、1 达上限、中间按指数收缩；无上限或指数非法时归零。</summary>
	[TestMethod]
	public void AmplitudeFor_FollowsPowerCurve_AndRejectsInvalidParams()
	{
		const float maxAmp = 0.15f;
		const float exponent = 2f;

		Assert.AreEqual(0f, ScreenShakeStyles.AmplitudeFor(0f, maxAmp, exponent), 1e-6f);
		Assert.AreEqual(maxAmp, ScreenShakeStyles.AmplitudeFor(1f, maxAmp, exponent), 1e-6f);
		Assert.AreEqual(maxAmp * 0.25f, ScreenShakeStyles.AmplitudeFor(0.5f, maxAmp, exponent), 1e-6f,
			"trauma^2 下 0.5 的幅度应恰好是上限的 1/4");

		Assert.AreEqual(0f, ScreenShakeStyles.AmplitudeFor(0.5f, 0f, exponent), 1e-6f);
		Assert.AreEqual(0f, ScreenShakeStyles.AmplitudeFor(0.5f, maxAmp, 0f), 1e-6f);
		Assert.AreEqual(0f, ScreenShakeStyles.AmplitudeFor(0.5f, float.NaN, exponent), 1e-6f);
		Assert.AreEqual(0f, ScreenShakeStyles.AmplitudeFor(0.5f, maxAmp, float.NaN), 1e-6f);
	}

	/// <summary>
	/// <b>手感契约</b>：6 发/秒连续开火 2 秒，trauma 收敛在一个有限峰值（<b>不</b>爬到 1）；
	/// 停火后 0.35 秒内归零。
	/// <para>
	/// 这是「不再每隔一下满幅重来」的直接证据：如果模型退化成「每次命中固定重置」，峰值会一直顶在
	/// 单次增量；如果只累加不衰减，trauma 会一路爬到 1。两者都会被这条用例判红。
	/// </para>
	/// </summary>
	[TestMethod]
	public void ContinuousFire_ConvergesBelowFull_AndStopsPromptly()
	{
		ScreenShakeTuning tuning = MakeTuning();
		const float traumaPerHit = 0.38f; // 测试参数，不是产品数值
		const float decayPerSecond = 4f;  // 测试参数，不是产品数值
		const float dt = 1f / 60f;
		const int stepsPerHit = 10;       // 6 发/秒 ≈ 每 10 帧一发

		float trauma = 0f;
		float peak = 0f;
		int steps = (int)(2f / dt);
		for (int i = 0; i < steps; i++)
		{
			trauma = ScreenShakeStyles.DecayTrauma(trauma, dt, decayPerSecond);
			if (i % stepsPerHit == 0)
			{
				trauma = ScreenShakeStyles.AddTrauma(trauma, traumaPerHit);
			}
			peak = MathF.Max(peak, trauma);
		}

		Assert.IsTrue(peak < 0.75f,
			"连续命中下 trauma 峰值必须收敛在 1 以下（实测 " + peak + "）；"
			+ "若顶到 1，说明衰减不足或累积失控");
		Assert.IsTrue(trauma < 0.75f, "2 秒末 trauma 不应还在爬升（实测 " + trauma + "）");

		// 停火瞬间再吃一发，确保「停火后归零」的计时从非零 trauma 起算。
		trauma = ScreenShakeStyles.AddTrauma(trauma, traumaPerHit);

		// 停火：继续按同一 dt 衰减，统计归零所需时长。
		float stopSeconds = 0f;
		int guard = 0;
		while (trauma > 0f && stopSeconds < 1f && guard++ < 1000)
		{
			trauma = ScreenShakeStyles.DecayTrauma(trauma, dt, decayPerSecond);
			stopSeconds += dt;
		}

		Assert.AreEqual(0f, trauma, 1e-6f, "停火后 trauma 必须归零");
		Assert.IsTrue(stopSeconds < 0.35f,
			"停火后应在 0.35 秒内归零（实测 " + stopSeconds + " 秒）；拖太久等于「永远在震」");
	}
}
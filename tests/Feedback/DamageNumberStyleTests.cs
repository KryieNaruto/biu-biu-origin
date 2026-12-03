using System;
using Game.Core;
using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Feedback;

/// <summary>
/// <b>T81 伤害飘字样式映射</b>：钉住「伤害值 → 字号」「伤害类型 → 颜色」「暴击 → 叠乘与图标」「幸运 → 叠乘与配色」四条规则。
/// <para>
/// 全部断言都从传入的 <see cref="DamageNumberTuning"/> 读期望值，不在测试里复刻 core 的常量 ——
/// 否则改数据侧数值时测试会「跟着一起错」，等于什么都没钉住。
/// </para>
/// <para><b>下面所有数值都是测试参数，不是产品数值。</b></para>
/// </summary>
[TestClass]
public sealed class DamageNumberStyleTests
{
	private const uint StubColor = 0xFFFFFFFF;
	private const uint KineticColor = 0x00FF00FF;
	private const uint EnergyColor = 0x0000FFFF;
	private const uint FireColor = 0xFF0000FF;
	private const uint CritColor = 0xFFFF00FF;
	private const uint LuckyColor = 0xFFD60AFF;

	/// <summary>四个互不相同的伤害类型颜色；下标与 <see cref="DamageType"/> 数值对齐。</summary>
	private static uint[] MakeTypeColors() => new[] { StubColor, KineticColor, EnergyColor, FireColor };

	private static DamageNumberTuning MakeTuning(
		float reference = 20f,
		float min = 0.5f,
		float max = 10f,
		float critMultiplier = 1.5f,
		float luckyMultiplier = 1.35f)
		=> new DamageNumberTuning(
			reference, min, max, critMultiplier, CritColor, StubColor, MakeTypeColors(), luckyMultiplier, LuckyColor);

	/// <summary>字号按伤害相对基准缩放，并夹在 [MinScale, MaxScale]。</summary>
	[TestMethod]
	public void Scale_ByDamage_ClampsToFiftyPercentAndTenTimes()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(tuning.MinScale, DamageNumberStyles.Resolve(0f, false, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(1f, DamageNumberStyles.Resolve(20f, false, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(MathF.Sqrt(5f), DamageNumberStyles.Resolve(100f, false, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(tuning.MaxScale, DamageNumberStyles.Resolve(10000f, false, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>字号按伤害相对基准「开平方」压缩：4 倍伤害只放大 2 倍，而不是 4 倍。</summary>
	[TestMethod]
	public void Scale_IsSquareRootCompressed()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(MathF.Sqrt(3f), DamageNumberStyles.Resolve(60f, false, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(MathF.Sqrt(6f), DamageNumberStyles.Resolve(120f, false, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>非暴击按伤害类型取色；<see cref="DamageType.None"/> 取下标 0 的留桩色。</summary>
	[TestMethod]
	public void Color_ByDamageType_And_NoneUsesStub()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(KineticColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Kinetic, tuning).ColorRgba);
		Assert.AreEqual(EnergyColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Energy, tuning).ColorRgba);
		Assert.AreEqual(FireColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Fire, tuning).ColorRgba);
		Assert.AreEqual(tuning.TypeColorsByDamageType[0],
			DamageNumberStyles.Resolve(20f, false, false, DamageType.None, tuning).ColorRgba);
	}

	/// <summary>暴击：字号叠乘 1.5、颜色固定、显示图标；同伤害的非暴击不叠乘也不显示图标。</summary>
	[TestMethod]
	public void Crit_IsRed_OnePointFiveTimes_AndShowsIcon()
	{
		DamageNumberTuning tuning = MakeTuning(critMultiplier: 1.5f);

		DamageNumberStyle normal = DamageNumberStyles.Resolve(20f, false, false, DamageType.Fire, tuning);
		Assert.AreEqual(1f, normal.Scale, 1e-4f);
		Assert.IsFalse(normal.ShowCritIcon);
		Assert.AreEqual(FireColor, normal.ColorRgba);

		DamageNumberStyle crit = DamageNumberStyles.Resolve(20f, true, false, DamageType.Fire, tuning);
		Assert.AreEqual(1.5f, crit.Scale, 1e-4f);
		Assert.IsTrue(crit.ShowCritIcon);
		Assert.AreEqual(tuning.CritColorRgba, crit.ColorRgba);
	}

	/// <summary>满档伤害再暴击：叠乘后超过 MaxScale，证明暴击不二次夹取。</summary>
	[TestMethod]
	public void Crit_OnMaxDamage_StacksBeyondMaxScale()
	{
		DamageNumberTuning tuning = MakeTuning();

		DamageNumberStyle crit = DamageNumberStyles.Resolve(10000f, true, false, DamageType.None, tuning);
		Assert.AreEqual(15f, crit.Scale, 1e-4f);
	}

	/// <summary>类型色数组为空 / 为 null / 长度不足时一律退回留桩色。</summary>
	[TestMethod]
	public void OutOfRangeOrMissingTypeColors_FallBackToStubColor()
	{
		var empty = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, Array.Empty<uint>(), 1.35f, LuckyColor);
		var missing = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, null!, 1.35f, LuckyColor);
		var shortArray = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, new[] { KineticColor }, 1.35f, LuckyColor);

		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Fire, empty).ColorRgba);
		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Fire, missing).ColorRgba);
		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, false, DamageType.Fire, shortArray).ColorRgba);
	}

	/// <summary>基准伤害为 0 时不做除法，直接退回最小字号。</summary>
	[TestMethod]
	public void NonPositiveReferenceDamage_DoesNotDivideByZero()
	{
		DamageNumberTuning tuning = MakeTuning(reference: 0f);

		Assert.AreEqual(tuning.MinScale, DamageNumberStyles.Resolve(20f, false, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>Min/Max 配反时先归一化区间再夹，结果落在正确区间内而不是抛异常。</summary>
	[TestMethod]
	public void ReversedMinMax_IsNormalized()
	{
		DamageNumberTuning tuning = MakeTuning(min: 10f, max: 0.5f);

		DamageNumberStyle style = DamageNumberStyles.Resolve(20f, false, false, DamageType.None, tuning);
		Assert.IsTrue(style.Scale >= 0.5f && style.Scale <= 10f, "夹取后必须落在归一化后的区间内");
		Assert.AreEqual(1f, style.Scale, 1e-4f);
	}

	/// <summary>幸运一击：字号按 LuckyScaleMultiplier 放大，颜色取幸运色并优先于类型色。</summary>
	[TestMethod]
	public void Lucky_IncreasesScale_AndUsesLuckyColor()
	{
		DamageNumberTuning tuning = MakeTuning(luckyMultiplier: 1.35f);

		DamageNumberStyle normal = DamageNumberStyles.Resolve(20f, false, false, DamageType.Kinetic, tuning);
		DamageNumberStyle lucky = DamageNumberStyles.Resolve(20f, false, true, DamageType.Kinetic, tuning);

		Assert.AreEqual(normal.Scale * tuning.LuckyScaleMultiplier, lucky.Scale, 1e-4f,
			"幸运字号 = 档位 × 幸运系数；漏乘会让幸运一击看起来和普通伤害一样");
		Assert.AreEqual(tuning.LuckyColorRgba, lucky.ColorRgba,
			"幸运颜色必须优先于伤害类型色，否则「幸运」和普通命中读不出区别");
		Assert.IsFalse(lucky.ShowCritIcon, "幸运不新增图标；图标只由暴击决定");
	}

	/// <summary>暴击与幸运同时发生：两层系数叠乘，颜色仍取幸运色，暴击图标保留。</summary>
	[TestMethod]
	public void CritPlusLucky_MultipliesBothAndKeepsIcon()
	{
		DamageNumberTuning tuning = MakeTuning(critMultiplier: 1.5f, luckyMultiplier: 1.35f);

		DamageNumberStyle both = DamageNumberStyles.Resolve(20f, true, true, DamageType.Fire, tuning);

		Assert.AreEqual(1.5f * 1.35f, both.Scale, 1e-4f,
			"暴击与幸运是可同时发生的两层强调，必须叠乘而不是后一个覆盖前一个");
		Assert.AreEqual(tuning.LuckyColorRgba, both.ColorRgba,
			"颜色优先级：幸运 > 暴击 > 类型色");
		Assert.IsTrue(both.ShowCritIcon, "幸运不取消暴击图标");
	}

	/// <summary><see cref="DamageNumberStyle.IsLucky"/> 必须原样透传（视图层与探针据此计数）。</summary>
	[TestMethod]
	public void IsLucky_IsPassedThrough()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.IsFalse(DamageNumberStyles.Resolve(20f, false, false, DamageType.None, tuning).IsLucky);
		Assert.IsTrue(DamageNumberStyles.Resolve(20f, false, true, DamageType.None, tuning).IsLucky);
	}

	/// <summary>幸运倍率配成 NaN / 0 / 负数时只是不加成：字号仍为正、不出现 NaN，颜色照常取幸运色。</summary>
	[TestMethod]
	public void InvalidLuckyScale_DegradesGracefully()
	{
		float[] invalid = { float.NaN, float.PositiveInfinity, 0f, -1f };
		for (int i = 0; i < invalid.Length; i++)
		{
			DamageNumberTuning tuning = MakeTuning(luckyMultiplier: invalid[i]);
			DamageNumberStyle lucky = DamageNumberStyles.Resolve(20f, false, true, DamageType.Kinetic, tuning);

			Assert.IsTrue(float.IsFinite(lucky.Scale) && lucky.Scale > 0f,
				$"幸运倍率 {invalid[i]} 非法时必须退化成无加成，而不是把字号乘成 NaN/0/负数");
			Assert.AreEqual(1f, lucky.Scale, 1e-4f,
				"非法倍率下幸运字号应与普通档位一致（20 伤害相对基准 20 = 1.0）");
			Assert.AreEqual(tuning.LuckyColorRgba, lucky.ColorRgba, "倍率非法不影响幸运配色");
		}
	}
}
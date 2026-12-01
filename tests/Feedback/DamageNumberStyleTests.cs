using System;
using Game.Core;
using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Feedback;

/// <summary>
/// <b>T81 伤害飘字样式映射</b>：钉住「伤害值 → 字号」「伤害类型 → 颜色」「暴击 → 叠乘与图标」三条规则。
/// <para>
/// 全部断言都从传入的 <see cref="DamageNumberTuning"/> 读期望值，不在测试里复刻 core 的常量 ——
/// 否则改数据侧数值时测试会「跟着一起错」，等于什么都没钉住。
/// </para>
/// </summary>
[TestClass]
public sealed class DamageNumberStyleTests
{
	private const uint StubColor = 0xFFFFFFFF;
	private const uint KineticColor = 0x00FF00FF;
	private const uint EnergyColor = 0x0000FFFF;
	private const uint FireColor = 0xFF0000FF;
	private const uint CritColor = 0xFFFF00FF;

	/// <summary>四个互不相同的伤害类型颜色；下标与 <see cref="DamageType"/> 数值对齐。</summary>
	private static uint[] MakeTypeColors() => new[] { StubColor, KineticColor, EnergyColor, FireColor };

	private static DamageNumberTuning MakeTuning(
		float reference = 20f,
		float min = 0.5f,
		float max = 10f,
		float critMultiplier = 1.5f)
		=> new DamageNumberTuning(reference, min, max, critMultiplier, CritColor, StubColor, MakeTypeColors());

	/// <summary>字号按伤害相对基准缩放，并夹在 [MinScale, MaxScale]。</summary>
	[TestMethod]
	public void Scale_ByDamage_ClampsToFiftyPercentAndTenTimes()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(tuning.MinScale, DamageNumberStyles.Resolve(0f, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(1f, DamageNumberStyles.Resolve(20f, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(MathF.Sqrt(5f), DamageNumberStyles.Resolve(100f, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(tuning.MaxScale, DamageNumberStyles.Resolve(10000f, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>字号按伤害相对基准「开平方」压缩：4 倍伤害只放大 2 倍，而不是 4 倍。</summary>
	[TestMethod]
	public void Scale_IsSquareRootCompressed()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(MathF.Sqrt(3f), DamageNumberStyles.Resolve(60f, false, DamageType.None, tuning).Scale, 1e-4f);
		Assert.AreEqual(MathF.Sqrt(6f), DamageNumberStyles.Resolve(120f, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>非暴击按伤害类型取色；<see cref="DamageType.None"/> 取下标 0 的留桩色。</summary>
	[TestMethod]
	public void Color_ByDamageType_And_NoneUsesStub()
	{
		DamageNumberTuning tuning = MakeTuning();

		Assert.AreEqual(KineticColor, DamageNumberStyles.Resolve(20f, false, DamageType.Kinetic, tuning).ColorRgba);
		Assert.AreEqual(EnergyColor, DamageNumberStyles.Resolve(20f, false, DamageType.Energy, tuning).ColorRgba);
		Assert.AreEqual(FireColor, DamageNumberStyles.Resolve(20f, false, DamageType.Fire, tuning).ColorRgba);
		Assert.AreEqual(tuning.TypeColorsByDamageType[0],
			DamageNumberStyles.Resolve(20f, false, DamageType.None, tuning).ColorRgba);
	}

	/// <summary>暴击：字号叠乘 1.5、颜色固定、显示图标；同伤害的非暴击不叠乘也不显示图标。</summary>
	[TestMethod]
	public void Crit_IsRed_OnePointFiveTimes_AndShowsIcon()
	{
		DamageNumberTuning tuning = MakeTuning(critMultiplier: 1.5f);

		DamageNumberStyle normal = DamageNumberStyles.Resolve(20f, false, DamageType.Fire, tuning);
		Assert.AreEqual(1f, normal.Scale, 1e-4f);
		Assert.IsFalse(normal.ShowCritIcon);
		Assert.AreEqual(FireColor, normal.ColorRgba);

		DamageNumberStyle crit = DamageNumberStyles.Resolve(20f, true, DamageType.Fire, tuning);
		Assert.AreEqual(1.5f, crit.Scale, 1e-4f);
		Assert.IsTrue(crit.ShowCritIcon);
		Assert.AreEqual(tuning.CritColorRgba, crit.ColorRgba);
	}

	/// <summary>满档伤害再暴击：叠乘后超过 MaxScale，证明暴击不二次夹取。</summary>
	[TestMethod]
	public void Crit_OnMaxDamage_StacksBeyondMaxScale()
	{
		DamageNumberTuning tuning = MakeTuning();

		DamageNumberStyle crit = DamageNumberStyles.Resolve(10000f, true, DamageType.None, tuning);
		Assert.AreEqual(15f, crit.Scale, 1e-4f);
	}

	/// <summary>类型色数组为空 / 为 null / 长度不足时一律退回留桩色。</summary>
	[TestMethod]
	public void OutOfRangeOrMissingTypeColors_FallBackToStubColor()
	{
		var empty = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, Array.Empty<uint>());
		var missing = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, null!);
		var shortArray = new DamageNumberTuning(20f, 0.5f, 10f, 1.5f, CritColor, StubColor, new[] { KineticColor });

		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, DamageType.Fire, empty).ColorRgba);
		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, DamageType.Fire, missing).ColorRgba);
		Assert.AreEqual(StubColor, DamageNumberStyles.Resolve(20f, false, DamageType.Fire, shortArray).ColorRgba);
	}

	/// <summary>基准伤害为 0 时不做除法，直接退回最小字号。</summary>
	[TestMethod]
	public void NonPositiveReferenceDamage_DoesNotDivideByZero()
	{
		DamageNumberTuning tuning = MakeTuning(reference: 0f);

		Assert.AreEqual(tuning.MinScale, DamageNumberStyles.Resolve(20f, false, DamageType.None, tuning).Scale, 1e-4f);
	}

	/// <summary>Min/Max 配反时先归一化区间再夹，结果落在正确区间内而不是抛异常。</summary>
	[TestMethod]
	public void ReversedMinMax_IsNormalized()
	{
		DamageNumberTuning tuning = MakeTuning(min: 10f, max: 0.5f);

		DamageNumberStyle style = DamageNumberStyles.Resolve(20f, false, DamageType.None, tuning);
		Assert.IsTrue(style.Scale >= 0.5f && style.Scale <= 10f, "夹取后必须落在归一化后的区间内");
		Assert.AreEqual(1f, style.Scale, 1e-4f);
	}
}
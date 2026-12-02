using System;
using Game.Core.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 理论累计怪物总数 <see cref="HordeCumulative"/> 的验收用例：恒定/线性积分、
/// 采样序列与积分一致、非正时间归零。
/// </summary>
[TestClass]
public sealed class HordeCumulativeTests
{
	[TestMethod]
	public void TotalAt_ConstantRate_EqualsRateTimesTime()
	{
		var curve = new PiecewiseCurve((0f, 2f), (10f, 2f));

		float total = HordeCumulative.TotalAt(curve, 10f);

		Assert.AreEqual(20f, total, 1e-3f, "恒定 2/s 积分 10s 应为 20");
	}

	[TestMethod]
	public void TotalAt_LinearRamp_EqualsTriangleArea()
	{
		var curve = new PiecewiseCurve((0f, 0f), (10f, 10f));

		float total = HordeCumulative.TotalAt(curve, 10f);

		Assert.AreEqual(50f, total, 1e-3f, "线性 0→10 积分 10s 应为 50（三角形面积）");
	}

	[TestMethod]
	public void Series_LengthIsSamplesPlusOne_AndLastEqualsTotalAt()
	{
		var curve = new PiecewiseCurve((0f, 1f), (10f, 3f));

		float[] series = HordeCumulative.Series(curve, 10f, 100);

		Assert.AreEqual(101, series.Length, "采样点数必须为 samples + 1");
		Assert.AreEqual(HordeCumulative.TotalAt(curve, 10f, 100), series[^1], 1e-4f, "末点必须等于整段积分");
	}

	[TestMethod]
	public void TotalAt_NonPositiveTime_ReturnsZero()
	{
		var curve = new PiecewiseCurve((0f, 5f), (10f, 5f));

		Assert.AreEqual(0f, HordeCumulative.TotalAt(curve, 0f), 0f, "t=0 应为 0");
		Assert.AreEqual(0f, HordeCumulative.TotalAt(curve, -3f), 0f, "负时间也应为 0");
	}
}
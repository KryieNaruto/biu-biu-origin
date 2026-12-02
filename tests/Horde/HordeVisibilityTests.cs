using Game.Core.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// <see cref="HordeVisibility.IsInRange"/> 的验收用例。
/// <para>
/// 钉住口径：距离**小于等于**半径算在范围内；边界（距离 == 半径）必须判为<a>内</a>，
/// 这与 2D 标记着色、3D 进屏门控共用同一判据。
/// </para>
/// </summary>
[TestClass]
public sealed class HordeVisibilityTests
{
	/// <summary>距离严格小于半径 —— 范围内。</summary>
	[TestMethod]
	public void IsInRange_DistanceLessThanRadius_ReturnsTrue()
	{
		// 距离 10 米、半径 12 米：明确在范围内。
		Assert.IsTrue(HordeVisibility.IsInRange(10f, 12f), "距离 < 半径必须判为在范围内");
	}

	/// <summary>距离恰好等于半径 —— 边界，必须算范围内。</summary>
	[TestMethod]
	public void IsInRange_DistanceEqualsRadius_ReturnsTrue()
	{
		// 距离 12 米、半径 12 米：边界值必须算「在范围内」（<= 口径）。
		Assert.IsTrue(HordeVisibility.IsInRange(12f, 12f), "距离 == 半径必须判为在范围内（边界算可见）");
	}

	/// <summary>距离严格大于半径 —— 范围外。</summary>
	[TestMethod]
	public void IsInRange_DistanceGreaterThanRadius_ReturnsFalse()
	{
		// 距离 12.5 米、半径 12 米：刚超出范围。
		Assert.IsFalse(HordeVisibility.IsInRange(12.5f, 12f), "距离 > 半径必须判为在范围外");
	}
}
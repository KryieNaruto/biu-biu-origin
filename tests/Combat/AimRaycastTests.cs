using System;
using System.Numerics;
using Game.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

[TestClass]
public sealed class AimRaycastTests
{
	private const float Tol = 1e-4f;

	[TestMethod]
	public void HorizontalRay_HitsGroundCapsule()
	{
		// 胶囊：脚底 (0,0,5)，半径 0.5，高 2 → 轴 y ∈ [0.5, 1.5]。
		bool hit = AimRaycast.TryGetAimPoint(
			new Vector3(0f, 1f, 0f), Vector3.UnitZ, 100f,
			new Vector3(0f, 0f, 5f), 0.5f, 2f,
			out Vector3 point, out float fraction);
		Assert.IsTrue(hit, "水平射线必须命中正前方的地面胶囊");
		Assert.AreEqual(1f, point.Y, Tol, "瞄准点必须落在胶囊轴上（躯干高度）");
		Assert.AreEqual(0.05f, fraction, 1e-3f, "最近点应在 5m / 100m 处");
	}

	[TestMethod]
	public void RayAboveHead_Misses()
	{
		bool hit = AimRaycast.TryGetAimPoint(
			new Vector3(0f, 3f, 0f), Vector3.UnitZ, 100f,
			new Vector3(0f, 0f, 5f), 0.5f, 2f,
			out _, out _);
		Assert.IsFalse(hit, "从头顶上方 1.5m 掠过的射线不得命中");
	}

	[TestMethod]
	public void RayGrazesHead_AimsAtCapsuleCenter()
	{
		// 胶囊：脚底 (0,0,5)，半径 0.5，高 2 → 轴 y ∈ [0.5, 1.5]，中心 1.0。
		// 射线在 y=1.9 掠过（距轴顶 0.4 < 0.5，命中）：瞄准点必须取轴中点，而不是擦过的顶部。
		bool hit = AimRaycast.TryGetAimPoint(
			new Vector3(0f, 1.9f, 0f), Vector3.UnitZ, 100f,
			new Vector3(0f, 0f, 5f), 0.5f, 2f,
			out Vector3 point, out _);
		Assert.IsTrue(hit, "擦过顶部的射线仍应命中胶囊");
		Assert.AreEqual(1f, point.Y, 1e-3f,
			"瞄准点必须取胶囊轴中点（躯干中心），避免地面目标被瞄到头顶");
	}

	[TestMethod]
	public void DownwardRay_HitsElevatedCapsule_AndKeepsHeight()
	{
		// 空中目标：脚底 y=3，胶囊轴 y ∈ [3.5, 4.5]。从 (0,10,0) 朝 (0,4,5) 打。
		Vector3 origin = new(0f, 10f, 0f);
		Vector3 direction = new Vector3(0f, 4f, 5f) - origin;
		bool hit = AimRaycast.TryGetAimPoint(
			origin, direction, 100f,
			new Vector3(0f, 3f, 5f), 0.5f, 2f,
			out Vector3 point, out _);
		Assert.IsTrue(hit, "相机向下射线必须命中空中胶囊");
		Assert.IsGreaterThanOrEqualTo(3.5f, point.Y, "瞄准点必须在空中胶囊轴上（≥ 脚底+半径）");
	}

	[TestMethod]
	public void ZeroDirection_MissesWithoutNaN()
	{
		bool hit = AimRaycast.TryGetAimPoint(
			Vector3.Zero, Vector3.Zero, 100f,
			new Vector3(0f, 0f, 5f), 0.5f, 2f,
			out Vector3 point, out float fraction);
		Assert.IsFalse(hit, "零方向必须返回 false");
		Assert.AreEqual(Vector3.Zero, point, "失败时不得写出 NaN");
		Assert.AreEqual(0f, fraction, "失败时参数为 0");
	}
}
using Game.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>命中几何测试</b>：<see cref="HitGeometry"/> 的球 × 竖直胶囊、扫掠球 × 胶囊、线段最近点。
/// <para>
/// <b>为什么必须有这组测试</b>：旧实现用「<c>|y - feetY| &lt;= Height*0.5 + r</c>」做竖直门，
/// 判定盒整体下移了半个身高 —— 头顶不可命中；近战高度门是同一形状的缺陷。这里把
/// 「胶囊 = 脚底 → 头顶」和「扫掠覆盖一帧穿隧」两条口径钉死，防止再次退化成半个身高的盒子。
/// </para>
/// </summary>
[TestClass]
public sealed class HitGeometryTests
{
	private const float Tol = 1e-4f;

	[TestMethod]
	public void Capsule_HeadHeightIsHittable()
	{
		// 脚底 (0,0,0)，半径 0.5，总高 2 → 轴从 (0,0.5,0) 到 (0,1.5,0)。
		// 旧实现 ±H/2 = ±1.0 的竖直门会漏掉 y=1.5 这一档。
		bool hit = HitGeometry.SphereHitsCapsule(
			new NVector3(0.3f, 1.5f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.5f, 2f);
		Assert.IsTrue(hit, "头顶高度（y=1.5）的球必须命中胶囊，旧实现 ±H/2 会漏判");
	}

	[TestMethod]
	public void Capsule_AboveHeadMisses()
	{
		bool hit = HitGeometry.SphereHitsCapsule(
			new NVector3(0f, 2.5f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.5f, 2f);
		Assert.IsFalse(hit, "头顶上方（y=2.5）必须不命中");
	}

	[TestMethod]
	public void Capsule_FeetAreHittable()
	{
		bool hit = HitGeometry.SphereHitsCapsule(
			new NVector3(0.2f, 0.05f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.5f, 2f);
		Assert.IsTrue(hit, "脚底附近（y=0.05）必须命中");
	}

	[TestMethod]
	public void Capsule_BesideTorsoMisses()
	{
		bool hit = HitGeometry.SphereHitsCapsule(
			new NVector3(1f, 1f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.5f, 2f);
		Assert.IsFalse(hit, "躯干侧面 1 米外必须不命中");
	}

	[TestMethod]
	public void Swept_TunnelingStillHits()
	{
		// 子弹一帧从 x=-5 到 x=+5，y=0.5 正好穿过胶囊（轴 y∈[0.3,0.7]）。
		bool hit = HitGeometry.SweptSphereHitsCapsule(
			new NVector3(-5f, 0.5f, 0f), new NVector3(5f, 0.5f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.3f, 1f,
			out float fraction);
		Assert.IsTrue(hit, "扫掠球必须命中一帧跨过的目标（穿隧）");
		Assert.IsTrue(fraction > 0.4f && fraction < 0.6f,
			"命中参数应落在路径中段，实际 " + fraction.ToString("F3"));
	}

	[TestMethod]
	public void Swept_PassesAboveMisses()
	{
		bool hit = HitGeometry.SweptSphereHitsCapsule(
			new NVector3(-5f, 2f, 0f), new NVector3(5f, 2f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.3f, 1f,
			out _);
		Assert.IsFalse(hit, "从头顶上方飞过必须不命中");
	}

	[TestMethod]
	public void Swept_EndpointBeyondTargetStillHits()
	{
		bool hit = HitGeometry.SweptSphereHitsCapsule(
			new NVector3(-1f, 0.5f, 0f), new NVector3(1f, 0.5f, 0f), 0.05f,
			new NVector3(0f, 0f, 0f), 0.3f, 1f,
			out float fraction);
		Assert.IsTrue(hit, "端点已在目标另一侧时仍必须命中");
		Assert.IsTrue(fraction > 0f && fraction < 1f,
			"命中参数应严格在 (0,1) 内，实际 " + fraction.ToString("F3"));
	}

	[TestMethod]
	public void ClosestPointsSegments_DegenerateInputsDoNotNaN()
	{
		// 两条线段都退化为点。
		HitGeometry.ClosestPointsSegments(
			new NVector3(1f, 2f, 3f), new NVector3(1f, 2f, 3f),
			new NVector3(4f, 5f, 6f), new NVector3(4f, 5f, 6f),
			out NVector3 pa, out NVector3 pb, out float s, out float t);
		Assert.AreEqual(0f, s, Tol, "退化线段参数 s 应为 0");
		Assert.AreEqual(0f, t, Tol, "退化线段参数 t 应为 0");
		Assert.IsFalse(float.IsNaN(pa.X) || float.IsNaN(pb.X), "退化输入不得产生 NaN");

		// 平行线段：最近距离应等于垂直间距 1，且不产生 NaN。
		HitGeometry.ClosestPointsSegments(
			new NVector3(0f, 0f, 0f), new NVector3(1f, 0f, 0f),
			new NVector3(0f, 1f, 0f), new NVector3(1f, 1f, 0f),
			out NVector3 qa, out NVector3 qb, out _, out _);
		Assert.AreEqual(1f, NVector3.Distance(qa, qb), Tol, "平行线段最近距离应等于垂直间距 1");
		Assert.IsFalse(float.IsNaN(qa.X) || float.IsNaN(qb.X), "平行输入不得产生 NaN");
	}
}
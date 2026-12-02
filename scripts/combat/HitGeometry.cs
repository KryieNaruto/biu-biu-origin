using System;
using System.Numerics;

namespace Game.Combat;

/// <summary>
/// <b>命中几何</b>：球 × 竖直胶囊、扫掠球 × 竖直胶囊、两线段最近点。
/// <para>
/// <b>为什么把它抽成纯函数</b>：子弹命中（<see cref="HitDetectionSystem"/>）与近战高度门
/// （<see cref="MeleeArcSystem"/>）必须共用同一套「脚底 → 头顶」的胶囊定义，否则两边口径迟早漂移
/// —— 这正是上一版「子弹判定盒整体下移半个身高、头顶不可命中」的成因。放到这里后：
/// 一个概念（受击胶囊）只有一份几何实现，调用点只表达"谁和谁算"，不再各写一套数值门。
/// </para>
/// <para>
/// <b>坐标系</b>：Godot 右手系，+Y 向上。<c>feet</c> 是<b>脚底</b>（与 <c>Transform3.Position</c> 一致），
/// 胶囊竖直向上生长。零 Godot 依赖、零分配、纯函数 —— 可以在没有引擎的进程里直接断言。
/// </para>
/// </summary>
public static class HitGeometry
{
	/// <summary>长度平方/分母判定退化线段与平行时的安全阈值（数学常量，不是玩法数值）。</summary>
	private const float Epsilon = 1e-6f;  // arch-ok: 几何退化判定阈值（数学常量）

	/// <summary>
	/// 求竖直胶囊的轴线端点 <paramref name="a"/>（底球心）与 <paramref name="b"/>（顶球心）。
	/// <para>
	/// 底球心 = <c>feet + (0, radius, 0)</c>；顶球心 = <c>feet + (0, max(height - radius, radius), 0)</c>。
	/// 当 <c>height &lt;= 2*radius</c> 时两球心重合，胶囊退化为一个球。
	/// <paramref name="radius"/> / <paramref name="height"/> 先 clamp 到 &gt;= 0。
	/// </para>
	/// </summary>
	public static void CapsuleAxis(Vector3 feet, float radius, float height, out Vector3 a, out Vector3 b)
	{
		if (radius < 0f)
		{
			radius = 0f;
		}
		if (height < 0f)
		{
			height = 0f;
		}

		// 底球心：脚底抬高一个半径。顶球心：至少与底球心重合（height 太矮时退化成球）。
		a = feet + new Vector3(0f, radius, 0f);
		float topY = MathF.Max(height - radius, radius);
		b = feet + new Vector3(0f, topY, 0f);
	}

	/// <summary>
	/// 球（球心 <paramref name="point"/>，半径 <paramref name="sphereRadius"/>）是否与竖直胶囊相交。
	/// 判据：点到胶囊轴线段 AB 的距离 &lt;= 两半径之和。退化线段（A == B）按点处理。
	/// </summary>
	public static bool SphereHitsCapsule(
		Vector3 point, float sphereRadius,
		Vector3 feet, float capsuleRadius, float capsuleHeight)
	{
		if (sphereRadius < 0f)
		{
			sphereRadius = 0f;
		}
		if (capsuleRadius < 0f)
		{
			capsuleRadius = 0f;
		}

		CapsuleAxis(feet, capsuleRadius, capsuleHeight, out Vector3 a, out Vector3 b);

		// 退化为点 → 线段最近点：第一条线段传点自身，pb 即轴上最近点。
		ClosestPointsSegments(point, point, a, b, out _, out Vector3 axisClosest, out _, out _);
		float reach = sphereRadius + capsuleRadius;
		return Vector3.DistanceSquared(point, axisClosest) <= reach * reach;
	}

	/// <summary>
	/// <b>扫掠球 × 竖直胶囊</b>：球心从 <paramref name="from"/> 线性移动到 <paramref name="to"/>，
	/// 球半径为 <paramref name="sphereRadius"/>。
	/// <para>
	/// 判据是「子弹路径线段」与「胶囊轴线段」的最近距离 &lt;= 两半径之和 —— 这是"扫掠体积"的静态等价判定，
	/// 高速子弹一帧跨过目标也不会漏判（穿隧）。
	/// </para>
	/// <para>
	/// <paramref name="hitFraction"/> 取扫掠线段上离胶囊轴最近点的参数（0 = <paramref name="from"/>，
	/// 1 = <paramref name="to"/>），用于在多目标中选最早命中的那个，并算接触点。
	/// </para>
	/// </summary>
	/// <returns>true = 本帧扫掠与胶囊相交。</returns>
	public static bool SweptSphereHitsCapsule(
		Vector3 from, Vector3 to, float sphereRadius,
		Vector3 feet, float capsuleRadius, float capsuleHeight,
		out float hitFraction)
	{
		if (sphereRadius < 0f)
		{
			sphereRadius = 0f;
		}
		if (capsuleRadius < 0f)
		{
			capsuleRadius = 0f;
		}

		CapsuleAxis(feet, capsuleRadius, capsuleHeight, out Vector3 a, out Vector3 b);

		ClosestPointsSegments(from, to, a, b, out Vector3 pathClosest, out Vector3 axisClosest, out float s, out _);
		hitFraction = s;

		float reach = sphereRadius + capsuleRadius;
		return Vector3.DistanceSquared(pathClosest, axisClosest) <= reach * reach;
	}

	/// <summary>
	/// 两条线段的最近点（Ericson《Real-Time Collision Detection》的 ClosestPtSegmentSegment，
	/// 实心线段版本）。
	/// <para>
	/// <paramref name="pa"/> 在 <c>a0 → a1</c> 上（参数 <paramref name="s"/>），
	/// <paramref name="pb"/> 在 <c>b0 → b1</c> 上（参数 <paramref name="t"/>）；s / t 均 clamp 到 [0,1]。
	/// 两线段都退化时直接返回各自端点。任何输入都不产生 NaN。
	/// </para>
	/// </summary>
	public static void ClosestPointsSegments(
		Vector3 a0, Vector3 a1,
		Vector3 b0, Vector3 b1,
		out Vector3 pa, out Vector3 pb, out float s, out float t)
	{
		Vector3 d1 = a1 - a0;
		Vector3 d2 = b1 - b0;
		Vector3 r = a0 - b0;

		float a = Vector3.Dot(d1, d1);
		float e = Vector3.Dot(d2, d2);
		float f = Vector3.Dot(d2, r);

		// 两线段都退化：直接就是两个点。
		if (a <= Epsilon && e <= Epsilon)
		{
			s = 0f;
			t = 0f;
			pa = a0;
			pb = b0;
			return;
		}

		if (a <= Epsilon)
		{
			// 第一条退化：s 固定为 0，t 由点在 b 线段上的投影决定。
			s = 0f;
			t = Clamp01(f / e);
		}
		else
		{
			float c = Vector3.Dot(d1, r);
			if (e <= Epsilon)
			{
				// 第二条退化：t 固定为 0，s 由点在 a 线段上的投影决定。
				t = 0f;
				s = Clamp01(-c / a);
			}
			else
			{
				float b = Vector3.Dot(d1, d2);
				float denom = a * e - b * b;

				// 平行（denom≈0）时任取 s=0，随后 t 的夹取会把它修正到端点。
				s = denom > Epsilon ? Clamp01((b * f - c * e) / denom) : 0f;

				t = (b * s + f) / e;
				if (t < 0f)
				{
					t = 0f;
					s = Clamp01(-c / a);
				}
				else if (t > 1f)
				{
					t = 1f;
					s = Clamp01((b - c) / a);
				}
			}
		}

		pa = a0 + d1 * s;
		pb = b0 + d2 * t;
	}

	/// <summary>把值夹到 [0, 1]。</summary>
	private static float Clamp01(float value) => value < 0f ? 0f : (value > 1f ? 1f : value);
}
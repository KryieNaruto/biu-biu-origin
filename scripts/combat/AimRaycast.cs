using System;
using System.Numerics;

namespace Game.Combat;

/// <summary>
/// 光标瞄准射线 × 竖直受击胶囊。宿主把相机射线交给它，得到「鼠标指到的敌人身上那一点」。
/// <para>与 <see cref="HitGeometry"/> 共用同一套「脚底 → 头顶」胶囊口径，不再另写一套判定盒。</para>
/// </summary>
public static class AimRaycast
{
	/// <summary>方向长度 / 距离退化阈值（数学常量，不是玩法数值）。</summary>
	private const float Epsilon = 1e-6f; // arch-ok: 几何退化阈值

	/// <summary>
	/// 射线是否命中竖直胶囊；命中时 <paramref name="aimPoint"/> 取胶囊轴中点（躯干中心）；
	/// 射线只负责选中目标，不吸到擦过的边缘。
	/// </summary>
	/// <param name="rayOrigin">射线起点（相机位置）。</param>
	/// <param name="rayDirection">射线方向（不必归一化）。</param>
	/// <param name="maxDistance">射线最大长度（米）。</param>
	/// <param name="feet">目标脚底（Transform3.Position）。</param>
	/// <param name="radius">目标受击半径。</param>
	/// <param name="height">目标受击总高。</param>
	/// <param name="aimPoint">命中时：胶囊轴中点（躯干中心），不是射线擦过的边缘。</param>
	/// <param name="rayFraction">命中时：最近点在射线上的参数（0=起点，1=最远）。</param>
	public static bool TryGetAimPoint(
		Vector3 rayOrigin, Vector3 rayDirection, float maxDistance,
		Vector3 feet, float radius, float height,
		out Vector3 aimPoint, out float rayFraction)
	{
		aimPoint = default;
		rayFraction = 0f;

		float directionLengthSquared = rayDirection.LengthSquared();
		if (directionLengthSquared <= Epsilon || maxDistance <= 0f)
		{
			return false;
		}

		Vector3 direction = rayDirection / MathF.Sqrt(directionLengthSquared);
		Vector3 end = rayOrigin + direction * maxDistance;

		HitGeometry.CapsuleAxis(feet, radius, height, out Vector3 axisStart, out Vector3 axisEnd);
		HitGeometry.ClosestPointsSegments(
			rayOrigin, end, axisStart, axisEnd,
			out Vector3 rayClosest, out Vector3 axisClosest, out float s, out _);

		float safeRadius = radius > 0f ? radius : 0f;
		if (Vector3.DistanceSquared(rayClosest, axisClosest) > safeRadius * safeRadius)
		{
			return false;
		}

		// 瞄准点取胶囊轴中点（躯干中心）：射线只负责「选中哪个目标」，
		// 不把瞄准点吸到射线擦过的顶部/边缘 —— 否则地面目标会被瞄到头顶，长射程下弹道抬头。
		aimPoint = (axisStart + axisEnd) * 0.5f;
		rayFraction = s;
		return true;
	}
}
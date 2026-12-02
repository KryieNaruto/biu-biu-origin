namespace Game.Core.Horde;

/// <summary>
/// 群潮「可见范围」判定：距离是否落在可见半径内。
/// <para>
/// 2D 标记着色（可见范围内红点 / 范围外橙点）与 3D 进屏 <c>View</c> 门控必须**同口径**：
/// 距离 <c>&lt;=</c> 半径算在范围内（边界算可见）。
/// </para>
/// <para>
/// 唯一真源是 <c>config/horde.json</c> 的 <c>spawn.revealRadiusMeters</c>，
/// 调用方只把半径传进来，**不得在此写死数值**。纯逻辑，零 Godot 依赖。
/// </para>
/// </summary>
public static class HordeVisibility
{
	/// <summary>判断给定距离是否在可见范围内（<c>&lt;=</c> 半径算在内）。</summary>
	/// <param name="distanceMeters">实体到玩家的距离（米）。</param>
	/// <param name="revealRadiusMeters">可见半径（米），来自 <c>config/horde.json</c> 的 <c>spawn.revealRadiusMeters</c>。</param>
	/// <returns>距离小于等于半径时为 <c>true</c>。</returns>
	public static bool IsInRange(float distanceMeters, float revealRadiusMeters)
		=> distanceMeters <= revealRadiusMeters;
}
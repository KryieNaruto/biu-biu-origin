using System.Numerics;
using Game.Core.Ecs;

namespace Game.Host;

/// <summary>
/// 一次近战挥击的**纯表现快照**：场景层（<c>MeleeSwingFx</c>）据此画一块占位面片。
/// <para>
/// 它是表现层与玩法层之间唯一的数据形状：宿主只读世界、算好位置/方向/尺寸，场景只负责把它变成节点。
/// 不引用任何玩法对象，字段全部是值类型（可安全跨帧拷贝）。
/// </para>
/// </summary>
public readonly struct MeleeSwingInfo
{
	/// <summary>正在挥击的实体（面片的稳定键：同一实体同一挥击窗口复用同一块面片）。</summary>
	public readonly Entity Entity;

	/// <summary>挥击者位置（世界坐标，米）。</summary>
	public readonly Vector3 Position;

	/// <summary>挥击方向（水平单位向量；局部 +Z 方向对齐到它）。</summary>
	public readonly Vector3 Direction;

	/// <summary>挥击射程（米）——面片长度。</summary>
	public readonly float Range;

	/// <summary>挥击判定宽度（米）——面片宽度，已按散布角算成可见的最小宽度。</summary>
	public readonly float Width;

	/// <summary>判定窗口进度（0 = 刚进入 Active，1 = 窗口结束；无时长信息时为 1），可供灰度/缩放。</summary>
	public readonly float Progress;

	/// <summary>构造一份挥击快照。</summary>
	public MeleeSwingInfo(Entity entity, Vector3 position, Vector3 direction, float range, float width, float progress)
	{
		Entity = entity;
		Position = position;
		Direction = direction;
		Range = range;
		Width = width;
		Progress = progress;
	}
}
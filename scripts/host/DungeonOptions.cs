namespace Game.Host;

/// <summary>
/// 地牢宿主层共享的几何常量。T249 删除旧 3D 调试构建链后，本类型只保留跨场景共用的格边长。
/// </summary>
public static class DungeonOptions
{
	public const float TileSizeMetersDefault = 6f;  // arch-ok: 表现参数默认值，由场景/配置覆盖
}
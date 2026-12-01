using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 一个地图格的「外观样式」：颜色 / 方块高度 / 是否下沉。
/// 由 <see cref="MapTileSpawnSystem"/> 在换图时按 <see cref="TileCatalog"/> 预设写入，视图只读本组件。
/// <para>
/// 必须是 <c>unmanaged struct</c>（ECS J1），只回答「长什么样」，不含任何行为。
/// 第一个字段是 <see cref="Owner"/>（<see cref="IdentityAttribute"/>），创建实体时由内核写入。
/// </para>
/// </summary>
public struct TileStyle
{
    /// <summary>该格所属实体（内核创建实体时写入；生成数据时保持 default）。</summary>
    [Identity] public Entity Owner;

    /// <summary>白盒颜色 0xRRGGBBAA。</summary>
    public uint ColorRgba;

    /// <summary>方块高度（米，已按格边长换算）。</summary>
    public float HeightMeters;

    /// <summary>true = 顶面贴 y=0（地面类压在 y=0 下方）；false = 底面贴 y=0。</summary>
    public bool Sunken;
}
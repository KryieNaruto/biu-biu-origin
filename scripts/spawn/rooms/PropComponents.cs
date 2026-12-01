using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

// 地牢物件（DungeonMap.Props）的 ECS 数据契约。
//
// 与 MapCell.cs 同一分层：只放 unmanaged struct 组件 + 标记组件，零行为、零玩法数值。
// 「这个物件是什么」由组件字段回答，「它能做什么」由**组件存在性**回答（ECS 惯用法）：
//   · 建筑 / 实心 / 可破坏 → 带 PropBlocking（占格阻挡）
//   · 可破坏               → 额外带 Health / Hurtbox / Team / DeathState / IncomingDamage（复用现有伤害链路）
//   · 奖励                 → 只挂 PropPickup（逻辑下一轮）
//   · 陷阱                 → 只挂 PropTrap（逻辑下一轮，不阻挡）

/// <summary>
/// 一个已摆好的地牢物件对应的 ECS 组件（坐标与尺寸沿用 <see cref="DungeonProp"/> 的画布格口径）。
/// <para>组件只回答「它是什么」；位置由 <see cref="Transform3"/> 承载，行为属于 System。</para>
/// </summary>
public struct MapProp
{
	/// <summary>实体自引用（内核创建时写入）。</summary>
	[Identity] public Entity Owner;

	/// <summary>物件分类。</summary>
	public DungeonPropKind Kind;

	/// <summary>占地左上角列（格）。</summary>
	public int X;

	/// <summary>占地左上角行（格）。</summary>
	public int Z;

	/// <summary>占地宽（格）。</summary>
	public int Width;

	/// <summary>占地深（格）。</summary>
	public int Depth;

	/// <summary>所属房间槽位（-1 = 走廊/无房间）。</summary>
	public int RoomSlot;

	/// <summary>子类型编号（-1 = 未指定）。</summary>
	public int Variant;
}

/// <summary>物件的视觉样式（颜色 / 高度 / 是否下沉），由 <c>tile_catalog</c> 的物件规则解析后写入，视图只读。</summary>
public struct PropStyle
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;

	/// <summary>色块桩颜色（0xRRGGBBAA）。</summary>
	public uint ColorRgba;

	/// <summary>高度（米）。</summary>
	public float HeightMeters;

	/// <summary>true = 顶面贴地（地面类）；false = 底面贴地（立在地面上）。</summary>
	public bool Sunken;
}

/// <summary>标记：该物件占格阻挡（建筑 / 实心 / 可破坏）。</summary>
public struct PropBlocking
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;
}

/// <summary>标记：可拾取奖励（逻辑下一轮）。</summary>
public struct PropPickup
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;
}

/// <summary>标记：陷阱（逻辑下一轮）。</summary>
public struct PropTrap
{
	/// <summary>实体自引用。</summary>
	[Identity] public Entity Owner;
}
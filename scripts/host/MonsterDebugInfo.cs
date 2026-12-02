using System.Numerics;
using Game.Core.Ecs;

namespace Game.Host;

/// <summary>
/// 一只怪物的<b>调试快照</b>：名称、当前/最大血量、世界位置与头顶高度。
/// <para>
/// <b>这是纯表现层的只读快照</b>，不参与任何玩法结算，也不会被写回 ECS。
/// 每帧由 <see cref="CharacterSession.CollectMonsterDebugInfo"/> 现场采集，
/// 供场景内的怪物血条 HUD 使用——HUD 因此不需要直接认识 ECS 世界。
/// </para>
/// </summary>
public readonly struct MonsterDebugInfo
{
	/// <summary>构造一条怪物调试快照。</summary>
	/// <param name="entity">怪物实体句柄（HUD 用它做去重/清理）。</param>
	/// <param name="name">定义 id（内容表里的怪物行；T171 最小原型暂无怪物）。</param>
	/// <param name="hp">当前血量。</param>
	/// <param name="maxHp">最大血量。</param>
	/// <param name="position">世界坐标（米）。</param>
	/// <param name="height">受击盒高度（米），HUD 用来把标签抬到头顶。</param>
	public MonsterDebugInfo(Entity entity, string name, float hp, float maxHp, Vector3 position, float height)
	{
		Entity = entity;
		Name = name;
		Hp = hp;
		MaxHp = maxHp;
		Position = position;
		Height = height;
	}

	/// <summary>怪物实体句柄。</summary>
	public Entity Entity { get; }

	/// <summary>怪物定义 id（缺定义时由采集方填 <c>"?"</c>）。</summary>
	public string Name { get; }

	/// <summary>当前血量。</summary>
	public float Hp { get; }

	/// <summary>最大血量。</summary>
	public float MaxHp { get; }

	/// <summary>世界坐标（米）。</summary>
	public Vector3 Position { get; }

	/// <summary>受击盒高度（米）。</summary>
	public float Height { get; }
}
using Game.Core;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 生成上下文：房间内容生成器能看到的**全部**外部能力。
/// <para>
/// <b>为什么是显式窄接口而不是把 <c>World</c> 整个传进去</b>：内容生成器只需要三件事
/// （写生成命令、拿本房间专属随机流、把局部格坐标换算成世界坐标）。把 <c>World</c> 传进去，
/// 第一个生成器就会开始 <c>World.Create</c> / <c>World.Destroy</c>（违反 J5），
/// 第二个就会开始读别的房间的实体。窄接口让「不该干的事」在编译期就不成立。
/// </para>
/// <para>
/// <b>为什么随机源按房间传</b>：同 seed 下「A 房间的内容」不应因为 B 房间多刷了一个怪而变化。
/// 每次 <see cref="RandomFor"/> 都返回稳定子流（<c>Fork</c> 语义），房间之间互相隔离。
/// </para>
/// </summary>
public interface IRoomBuildContext
{
	/// <summary>本层的规划结果（只读）。生成器可以据此查相邻房间（例如「门对面放怪」）。</summary>
	DungeonLayout Layout { get; }

	/// <summary>当前正在生成的地牢世代。</summary>
	DungeonGeneration Generation { get; }

	/// <summary>ECSv1 的结构化命令缓冲：**唯一**允许的生成/销毁入口（J5）。</summary>
	CommandBuffer Commands { get; }

	/// <summary>取该房间的稳定随机子流。</summary>
	/// <param name="room">房间句柄。</param>
	IRandomProvider RandomFor(RoomId room);

	/// <summary>取某个子系统的稳定随机子流（例如「装饰摆放」）。</summary>
	/// <param name="salt">子流盐值。</param>
	IRandomProvider RandomFor(int salt);

	/// <summary>把「房间局部格坐标」换算成世界坐标（米）。</summary>
	/// <param name="room">房间。</param>
	/// <param name="localX">局部 X（格）。</param>
	/// <param name="localZ">局部 Z（格）。</param>
	System.Numerics.Vector3 ToWorld(in RoomPlan room, float localX, float localZ);

	/// <summary>把槽位换算成世界坐标（米）。</summary>
	/// <param name="slot">内容槽。</param>
	System.Numerics.Vector3 SlotToWorld(in ContentSlot slot);

	/// <summary>该房间是否已经有内容（防止「同一房间被两个生成器都接走」）。</summary>
	/// <param name="room">房间句柄。</param>
	bool IsPopulated(RoomId room);

	/// <summary>标记房间已生成内容（由内容调度器在调用生成器前后维护）。</summary>
	/// <param name="room">房间句柄。</param>
	void MarkPopulated(RoomId room);
}
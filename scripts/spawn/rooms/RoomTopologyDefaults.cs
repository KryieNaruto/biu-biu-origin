namespace Game.Spawn.Rooms;

/// <summary>
/// 房间拓扑的**对外门面**：把离线工具（<c>tools/dungeon_check</c>，独立程序集）也要用的
/// 两件东西转发出来。
/// <para>
/// <b>为什么不直接把 <see cref="RoomPlannerParts"/> 标成 public</b>：它的大多数方法签名里带着
/// internal 的 <c>RoomDraft</c>，把类开成 public 会引出一串「可访问性不一致」编译错误
/// （CS0051）——那等于为了给工具开一扇门，把整个内部数据结构也一起对外开放了。
/// 门面只暴露「房型表」，这是工具真正需要的唯一一项拓扑约定。
/// </para>
/// </summary>
public static class RoomTopologyDefaults
{
    /// <summary>默认房型表（Start/Boss 各 1 间，其余按权重随机）。详见 <see cref="RoomPlannerParts.DefaultCategories"/>。</summary>
    /// <returns>房型表。</returns>
    public static RoomCategoryTable Categories() => RoomPlannerParts.DefaultCategories();
}

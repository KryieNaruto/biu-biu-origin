using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

// ─────────────────────────────────────────────────────────────────────────────
// 地牢网格 → ECS 的数据契约（2026-11-30）。
//
// 为什么要有这一层：`DungeonMap` 是**生成期**的原料（并行数组 + 字符画口径），
// 而运行期的一切玩法都跑在数据导向 ECS 上（ECS.md §1）。两者之间缺一条明确的桥：
// 「一个格子」在 ECS 里应该长什么样、由谁负责把整张图摊成实体。
//
// 本文件只做**数据 + 纯换算**，刻意零 Godot 依赖：
//   · MapCell        —— 一个格子对应的 ECS 组件（只存数据，J2）；
//   · MapCells       —— 把 DungeonMap 按行优先摊成一组 MapCell（不含实体创建，
//                        那是内核/工厂的职责，这里连 World 都不认识）；
//   · TileGridSpace  —— ECS 侧「格坐标 → 世界坐标」的唯一换算点。
//
// 之所以不把这三样塞进 DungeonMap.cs：那张图是「生成期快照」，不认识 ECS；
// 而本文件是「运行期契约」，不认识布局/门/物件的生成规则。边界清楚，
// 以后换表现层（2D 格子渲染 / 3D 铺砖）都只需读这条契约，不再各自算一遍坐标。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// 一个地图格对应的 ECS 组件。
/// <para>
/// <b>必须是 <c>unmanaged struct</c></b>（ECS.md J1）：它要能按列连续存放在 archetype 里，
/// 放进任何 Span 都不产生 GC 压力。故这里没有任何引用类型字段、没有方法、没有属性——
/// 「格子的行为」属于系统（<c>SystemBase</c>），组件只回答「它是什么」。
/// </para>
/// <para>
/// <b>第一个字段是 <see cref="Owner"/></b>：这是内核识别「实体身份」的约定
/// （<see cref="IdentityAttribute"/>），创建实体时由内核写入，调用方不要自己填。
/// </para>
/// </summary>
public struct MapCell
{
    /// <summary>该格所属实体（内核创建实体时写入；生成数据时保持 default）。</summary>
    [Identity] public Entity Owner;

    /// <summary>地图列（0 = 最左）。</summary>
    public int X;

    /// <summary>地图行（0 = 最上）。</summary>
    public int Z;

    /// <summary>2D 格类型（墙/地/门/走廊/障碍/密道）。</summary>
    public DungeonCellKind Kind;

    /// <summary>所属房间槽位（<see cref="DungeonMap.RoomSalt"/> 的下标；-1 = 无房间）。</summary>
    public int RoomSlot;

    /// <summary>门槽位（<see cref="DungeonMap.DoorSlot"/> 的下标；-1 = 没有门）。</summary>
    public int DoorSlot;
}

/// <summary>
/// 把 <see cref="DungeonMap"/> 摊成一组 <see cref="MapCell"/> 的**唯一**入口。
/// <para>
/// 刻意**不**在这里创建实体：组件不该知道 <c>World</c>，而「怎么造实体」（工厂/命令缓冲）
/// 是另一层的事。本类只保证「数据怎么摊」这件事在整工程里只有一份实现。
/// </para>
/// </summary>
public static class MapCells
{
    /// <summary>
    /// 按行优先（z 外层、x 内层，索引 = <c>z * Width + x</c>，与 <see cref="DungeonMap.Index"/> 一致）
    /// 把地图摊进 <paramref name="output"/>，跳过 <see cref="DungeonCellKind.OutOfGrid"/> 的格子。
    /// </summary>
    /// <param name="map">源地图。</param>
    /// <param name="output">收集缓冲（会先被清空；调用方复用以避免每帧分配）。</param>
    /// <returns>收集到的格子数量。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> 为 null。</exception>
    public static int Collect(in DungeonMap map, List<MapCell> output)
    {
        if (output is null)
        {
            throw new ArgumentNullException(nameof(output));
        }

        output.Clear();
        if (!map.IsValid)
        {
            // 不合法的图产出空集合而不是抛异常：与 DungeonMap.ToRows() 对空图的处理口径一致，
            // 让「暂无地图」能走正常路径，而不是在调用方堆 try/catch。
            return 0;
        }

        for (int z = 0; z < map.Height; z++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int i = map.Index(x, z);
                DungeonCellKind kind = map.Kind[i];
                if (kind == DungeonCellKind.OutOfGrid)
                {
                    // 图外格不是「真实格子」：产出它只会在 ECS 里造出一堆什么都不代表的实体。
                    continue;
                }

                output.Add(new MapCell
                {
                    // Owner 保持 default：内核创建实体时写入，这里绝不自己编一个句柄。
                    X = x,
                    Z = z,
                    Kind = kind,
                    RoomSlot = map.RoomSalt[i],
                    DoorSlot = map.DoorSlot[i],
                });
            }
        }

        return output.Count;
    }

    /// <summary>
    /// 格类型是否可通行（把角色/寻路方与地图生成口径对齐的**唯一**判据）。
    /// <para>
    /// 直接转发 <see cref="DungeonCellKinds.IsWalkable"/>，不在这里另写一份「哪些能走」：
    /// 那份口径已经存在（墙/障碍/图外不可走，其余可走）。复制一份到这里就等于造了第二个真源，
    /// 以后枚举加成员时两处必然漂移（规则5 §3.4-A 的「平行契约」）。
    /// </para>
    /// </summary>
    /// <param name="kind">格类型。</param>
    /// <returns>可通行返回 true；墙 / 障碍 / 图外返回 false。</returns>
    public static bool IsWalkable(DungeonCellKind kind) => kind.IsWalkable();

    /// <summary>
    /// 在整张图上找离 <paramref name="preferredX"/>/<paramref name="preferredZ"/> 最近的**出生格**。
    /// <para>
    /// 优先只在 <see cref="DungeonCellKind.Floor"/> 里找（真房间地面）；整张图没有 Floor 时，
    /// 退而在 <see cref="DungeonCellKind.Door"/> / <see cref="DungeonCellKind.Corridor"/> 里找
    /// （门与通道也是可站立的地面）。两者的区别在「优先」而不是「能不能」——走廊与门格同样是可走格。
    /// </para>
    /// <para>
    /// <b>距离怎么判</b>：用<b>欧氏平方距离</b>（不开方，避免浮点；排序等价）。
    /// 距离相同时取 <c>z * Width + x</c> 更小者，保证同一张图 + 同一个偏好点永远返回同一格（确定性）。
    /// </para>
    /// <para>
    /// 纯函数、零 Godot、不分配（除局部变量）；非法图返回 false 且 <paramref name="x"/>/<paramref name="z"/> 置 -1，不抛异常。
    /// </para>
    /// </summary>
    /// <param name="map">源地图。</param>
    /// <param name="preferredX">偏好列（通常是地图中心）。</param>
    /// <param name="preferredZ">偏好行。</param>
    /// <param name="x">命中的列；找不到为 -1。</param>
    /// <param name="z">命中的行；找不到为 -1。</param>
    /// <returns>是否找到可用出生格。</returns>
    public static bool TryFindSpawnCell(
        in DungeonMap map, int preferredX, int preferredZ, out int x, out int z)
    {
        x = -1;
        z = -1;
        if (!map.IsValid)
        {
            return false;
        }

        // 先找真房间地面……
        if (TryFindNearestCell(in map, preferredX, preferredZ, doorsAndCorridors: false, out x, out z))
        {
            return true;
        }

        // ……整张图没有 Floor 时才退而求其次：门与通道也是可站立的地面。
        if (TryFindNearestCell(in map, preferredX, preferredZ, doorsAndCorridors: true, out x, out z))
        {
            return true;
        }

        x = -1;
        z = -1;
        return false;
    }

    /// <summary>
    /// 单轮最近格扫描。<paramref name="doorsAndCorridors"/> 为 false 时匹配 Floor，
    /// 为 true 时匹配 Door/Corridor。命中条件与并列时的确定性规则见 <see cref="TryFindSpawnCell"/>。
    /// </summary>
    private static bool TryFindNearestCell(
        in DungeonMap map, int preferredX, int preferredZ, bool doorsAndCorridors, out int x, out int z)
    {
        x = -1;
        z = -1;
        long bestDistance = long.MaxValue;
        int bestIndex = int.MaxValue;

        for (int cz = 0; cz < map.Height; cz++)
        {
            for (int cx = 0; cx < map.Width; cx++)
            {
                DungeonCellKind kind = map.Kind[map.Index(cx, cz)];
                bool match = doorsAndCorridors
                    ? kind == DungeonCellKind.Door || kind == DungeonCellKind.Corridor
                    : kind == DungeonCellKind.Floor;
                if (!match)
                {
                    continue;
                }

                long dx = cx - preferredX;
                long dz = cz - preferredZ;
                long distance = (dx * dx) + (dz * dz);
                int index = (cz * map.Width) + cx;
                if (distance < bestDistance || (distance == bestDistance && index < bestIndex))
                {
                    bestDistance = distance;
                    bestIndex = index;
                    x = cx;
                    z = cz;
                }
            }
        }

        return x >= 0;
    }
}

/// <summary>
/// ECS 侧「格坐标 → 世界坐标」的**唯一**换算点。
/// <para>
/// 为什么必须唯一：同一张地牢会同时被 2D 网格渲染、3D 铺砖、碰撞与 AI 寻路读取。
/// 只要有两处各写一遍 <c>x * 格宽</c>，一旦约定差半个格（格角还是格中心），
/// 症状就是「模型整体偏移半格」——编译、日志、守卫全都发现不了（与 ARCHITECTURE.md §24 同形的静默失效）。
/// </para>
/// <para>
/// 约定：<b>格坐标 (x, z) 指该格的格中心</b>，世界 X 向右、Z 向前（Godot 的 3D 惯例），Y 恒为 0。
/// </para>
/// </summary>
public static class TileGridSpace
{
    /// <summary>格中心相对该格「近边」的偏移（以格为单位）。</summary>
    public const float HalfCell = 0.5f; // arch-ok: 几何推导常量（格中心相对格近边的偏移），非玩法数值

    /// <summary>
    /// 格坐标 → 世界坐标（格中心，Y = 0）。
    /// </summary>
    /// <param name="x">地图列。</param>
    /// <param name="z">地图行。</param>
    /// <param name="cellMeters">每格边长（米）。</param>
    /// <returns>该格中心的世界坐标。</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
    public static Vector3 Center(int x, int z, float cellMeters)
    {
        // 非正或 NaN 的格宽会让所有坐标退化到原点/NaN，且不会有任何报错——在入口处硬拦。
        if (cellMeters <= 0f || float.IsNaN(cellMeters))
        {
            throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
        }

        return new Vector3((x + HalfCell) * cellMeters, 0f, (z + HalfCell) * cellMeters);
    }
}
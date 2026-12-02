using Game.Core.Ecs;

namespace Game.Actor;

/// <summary>
/// 群潮标记：只挂在「由群潮生成器刷出来的怪」身上。
/// <para>
/// <b>为什么不用能力位表达</b>：能力位（<c>CapabilitySets</c>）决定的是「实体长什么组件」，
/// 而「这只怪属于本轮群潮」是生成期的事实、不改变组件集合；走能力位就要新增一种组合，
/// 让每只群潮怪多一次原型迁移，且把群潮这个概念渗进能力位表。用命令缓冲生成后
/// <c>Set</c> 一个标记组件，零能力位改动。
/// </para>
/// <para>
/// <see cref="Power"/> 是生成时刻按 <c>powerMul(t)</c> 烘进来的强度倍率 —— 之后曲线继续上涨
/// 也不回头改老怪，保证「同一只怪的攻击力在它活着的时候不变」。
/// </para>
/// </summary>
public struct HordeTag
{
	/// <summary>实体自引用（内核自动写入）。</summary>
	[Identity] public Entity Entity;

	/// <summary>生成时刻的强度倍率（<c>powerMul(t) × (1 ± powerVariance)</c>）。</summary>
	public float Power;
}
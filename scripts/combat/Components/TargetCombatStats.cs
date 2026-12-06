using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>弹射选敌用的运行期统计</b>：只回答"这个目标被打了多少次 / 离人物多远"，不改任何玩法结果。
/// <para>
/// <b>为什么单独一个组件而不是塞进 <see cref="IncomingDamage"/></b>：
/// <see cref="IncomingDamage"/> 的唯一运行期写入方是 <c>IncomingDamageSystem</c>（无敌帧/闪白/击退），
/// 而这里两个计数器分别由<b>伤害结算</b>与<b>命中检测</b>写、距离由<b>目标池</b>每固定步刷新。
/// 合成一个组件等于让三方争用同一行数据（典型的双写入方），拆开后每列只有一个写入方。
/// </para>
/// <para>
/// <b>只挂在可受击实体上</b>：与 <see cref="IncomingDamage"/> 一起由装配器落地；
/// 没有受击状态的实体（子弹、纯装饰）不该出现在弹射候选里，因此也不带本组件。
/// </para>
/// </summary>
public struct TargetCombatStats
{
	/// <summary>实体自引用（内核自动写入，系统只读）。</summary>
	[Identity] public Entity Owner;

	/// <summary>被伤害次数：<c>DamageResolutionSystem</c> 每次实际扣血 +1（唯一写入方）。</summary>
	public int DamageHits;

	/// <summary>被弹射次数：<c>HitDetectionSystem</c> 每次把它选为弹射目标时 +1（唯一写入方）。</summary>
	public int BounceHits;

	/// <summary>
	/// 离「人物」（最近的存活的玩家输入角色）的距离；玩家阵营自身 = 0；
	/// 场上没有玩家 = <see cref="float.PositiveInfinity"/>。
	/// <para>由 <c>TargetPoolSystem</c> 每固定步刷新（唯一写入方）。</para>
	/// </summary>
	public float DistanceToPlayer;
}
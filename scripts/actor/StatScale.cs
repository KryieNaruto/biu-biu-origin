using Game.Core.Ecs;

namespace Game.Actor;

/// <summary>
/// <b>生成期数值缩放</b>：难度曲线（群潮强度）经装配期「烘」进 HP / 伤害 / 移速的倍率。
/// <para>
/// <b>为什么是组件而不是每次结算时回查曲线</b>：曲线随时间上涨，但一只怪活着的时候攻击力不该变。
/// 装配那一刻把倍率定格在实体上，之后曲线继续上涨也不回头改老怪 —— 与 <see cref="HordeTag.Power"/>
/// 的语义一致，区别只在于本组件<u>已是三个可被系统直接乘的倍率</u>（HP 已在装配期乘进
/// <see cref="Health.Max"/>，这里只留 <see cref="HpMul"/> 供诊断/回写）。
/// </para>
/// <para>
/// <b>哨兵</b>：三个字段全 ≤ 0 表示「未初始化」，装配器会兜底成
/// <see cref="StatScaleValues.One"/>。<c>0</c> 不能当合法倍率（合法倍率恒 &gt; 0），
/// 否则「忘了填」与「故意把怪调成 0 伤害」无法区分（红线 15）。
/// </para>
/// </summary>
public struct StatScale
{
	/// <summary>实体自引用（内核自动写入）。</summary>
	[Identity] public Entity Entity;

	/// <summary>血量倍率（装配期已乘进 <see cref="Health.Max"/>；保留供诊断/后续成长系统回写）。</summary>
	public float HpMul;

	/// <summary>伤害倍率：开火/近战解析出伤害后乘它。</summary>
	public float DamageMul;

	/// <summary>移速倍率：移速读取后乘它。</summary>
	public float SpeedMul;
}

/// <summary><see cref="StatScale"/> 的常量。</summary>
public static class StatScaleValues
{
	/// <summary>中性倍率（非群潮实体 / 未初始化兜底）：血量、伤害、移速都不变。</summary>
	public static readonly StatScale One = new StatScale { HpMul = 1f, DamageMul = 1f, SpeedMul = 1f };
}
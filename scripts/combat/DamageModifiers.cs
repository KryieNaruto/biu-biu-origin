using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>一次命中结算的上下文快照</b>：目标实体 + 开火那一刻定死的伤害快照（类型 / 是否暴击 / 暴击倍率）。
/// <para>
/// <b>为什么把"目标"和"快照"一起传</b>：修正链里的每一个 <see cref="IDamageModifier"/> 都要知道
/// "这是打谁"（从目标的数值包读抗性/护甲）以及"这一发原本是什么属性"（暴击倍率快照、伤害类型）。
/// 把它们收成一个只读结构，让修正链只读不改 —— 任何"结算过程中重新掷骰 / 重新查武器"都会让
/// 同一发子弹在不同结算阶段得到不同结果，回放与确定性都会失守。
/// </para>
/// </summary>
public readonly struct DamageContext
{
	/// <summary>被命中的目标（抗性 / 护甲从这里的目标数值包里读）。</summary>
	public readonly Entity Target;

	/// <summary>伤害类型（抗性查表用；来自开火瞬间的 <see cref="DamageProfile.Type"/> 快照）。</summary>
	public readonly DamageType Type;

	/// <summary>本发是否暴击（开火时已掷一次骰；这里只搬运结果，绝不重掷）。</summary>
	public readonly bool Critical;

	/// <summary>暴击倍率快照（1 = 不暴击 / 不额外加成）。</summary>
	public readonly float CriticalMultiplier;

	/// <summary>构造一份命中结算上下文。</summary>
	public DamageContext(Entity target, DamageType type, bool critical, float criticalMultiplier)
	{
		Target = target;
		Type = type;
		Critical = critical;
		CriticalMultiplier = criticalMultiplier;
	}
}

/// <summary>
/// <b>伤害修正链的一环</b>：输入当前伤害，输出修正后的伤害。
/// <para>
/// <b>为什么是接口而不是一个大的 switch</b>：新增一种修正（元素克制、护盾、减伤光环……）
/// = 新增一个实现 + 一行注册，结算系统一行不改（规则7「新增一种 X 要改几个文件」≤ 2）。
/// 顺序由 <see cref="Order"/> 决定而<b>不靠注册顺序</b> —— 注册顺序是调用方随手写的，
/// 而"先暴击再抗性再护甲"是玩法契约，必须显式可读、可断言。
/// </para>
/// </summary>
public interface IDamageModifier
{
	/// <summary>执行序号（升序；数值越大越靠后）。</summary>
	int Order { get; }

	/// <summary>对当前伤害施加一次修正。只读 <paramref name="context"/> 与目标数值，不得有副作用。</summary>
	/// <param name="context">命中快照 + 目标。</param>
	/// <param name="amount">进入本环的伤害。</param>
	/// <param name="stats">目标数值读取接缝（抗性 / 护甲从这里读，组件里不许缓存）。</param>
	float Apply(in DamageContext context, float amount, IActorStatReader stats);
}

/// <summary>
/// <b>暴击倍率</b>：把开火时已经掷好的暴击快照乘进伤害。
/// <para>
/// <b>为什么只应用倍率、绝不重掷</b>：骰子在开火时已经掷过一次（<see cref="DamageProfile.Critical"/> 快照），
/// 结果随子弹飞。若这里再掷一次，就是「开火算一次 + 结算再算一次」的双重结算 ——
/// 同一发子弹可能开火暴击、落地不暴击（或反过来），回放也对不上。
/// </para>
/// <para><b>倍率 &lt;= 1 视为无加成</b>：数据侧约定"不暴击就是 1"，负倍率或 0 不应当成"反向伤害"。</para>
/// </summary>
public sealed class CritSnapshotModifier : IDamageModifier
{
	/// <summary>修正链里的执行序号（结构顺序，不是玩法数值）。</summary>
	public const int PipelineOrder = 100; // arch-ok: 修正链执行序号（结构顺序，不是玩法数值）

	/// <inheritdoc />
	public int Order => PipelineOrder;

	/// <inheritdoc />
	public float Apply(in DamageContext context, float amount, IActorStatReader stats)
	{
		_ = stats;
		if (!context.Critical)
		{
			return amount;
		}
		float multiplier = context.CriticalMultiplier;
		if (multiplier <= 1f)
		{
			return amount;
		}
		return amount * multiplier;
	}
}

/// <summary>
/// <b>护甲减伤</b>：修正链的最后一道。
/// <para>
/// <b>为什么唯一实现仍是 <see cref="ArmorFormula"/></b>：HUD 面板与伤害结算必须调同一个纯函数，
/// 否则"面板显示减伤 5.7%、实际扣全伤害"这类分叉只能靠肉眼发现（ARCH §26.12-B1）。
/// 本类只是把 ArmorFormula 接进修正链，不另写一份公式。
/// </para>
/// </summary>
public sealed class ArmorModifier : IDamageModifier
{
	/// <summary>修正链里的执行序号。</summary>
	public const int PipelineOrder = 300; // arch-ok: 修正链执行序号

	/// <inheritdoc />
	public int Order => PipelineOrder;

	/// <inheritdoc />
	public float Apply(in DamageContext context, float amount, IActorStatReader stats)
	{
		float armor = stats.Read(context.Target, StatId.Armor, 0f);
		float armorK = stats.Read(context.Target, StatId.ArmorK, 0f);
		return ArmorFormula.Apply(amount, armor, armorK);
	}
}

/// <summary>
/// <b>修正链的装配与排序</b>：默认两个 modifier（暴击快照 → 护甲），并提供按
/// <see cref="IDamageModifier.Order"/> 升序排序的辅助方法。
/// <para>
/// <b>为什么排序在构造期一次做完</b>：结算发生在每帧的命中循环里，热路径只该做一次数组遍历，
/// 不该每帧重新排序。
/// </para>
/// </summary>
public static class DamageModifiers
{
	/// <summary>默认修正链（顺序即玩法契约：先应用暴击，最后过护甲；T210 起伤害类型不再参与减免）。</summary>
	public static IReadOnlyList<IDamageModifier> Default { get; } = new IDamageModifier[]
	{
		new CritSnapshotModifier(),
		new ArmorModifier(),
	};

	/// <summary>
	/// 复制并排序一组 modifier（按 <see cref="IDamageModifier.Order"/> 升序）。
	/// <para>返回新数组：调用方持有的集合之后被改动不会反向污染已构造的结算系统。</para>
	/// </summary>
	/// <param name="modifiers">要排序的 modifier 集合。</param>
	public static IDamageModifier[] Sorted(IEnumerable<IDamageModifier> modifiers)
	{
		if (modifiers == null)
		{
			throw new ArgumentNullException(nameof(modifiers));
		}
		var list = new List<IDamageModifier>(modifiers);
		list.Sort((a, b) => a.Order.CompareTo(b.Order));
		return list.ToArray();
	}
}
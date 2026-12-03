using System;
using Game.Core;

namespace Game.Combat;

/// <summary>
/// <b>幸运一击</b>的纯规则：概率换算与掷骰，零 Godot、零状态、可单测。
/// <para>
/// <b>为什么与暴击分开</b>：暴击是既有属性链路（<c>CritChance</c> / <c>CritMultiplier</c>，走
/// <see cref="CritSnapshotModifier"/> 在结算时乘倍率）；幸运一击是独立触发——它只看
/// <see cref="StatId.Luck"/>，在<b>开火/挥击那一刻</b>掷一次骰，命中与否都随伤害快照传播，
/// 结算阶段不再重掷。两者互不影响，可以同时发生。
/// </para>
/// <para>
/// <b>为什么倍率是 <see cref="StatId.LuckMul"/></b>：这是数据侧可调的加伤档位（基底 1.0）。
/// 只有「有限且 &gt; 1」才算加伤——&lt;= 1 或非有限值一律按 1 处理，避免脏数据把幸运变成减伤或 NaN。
/// </para>
/// </summary>
public static class LuckyStrikeRules
{
	/// <summary>
	/// 百分比 → 比例的单位换算。Luck 以百分数存储（3 = 3%），这是单位换算而不是平衡参数。
	/// </summary>
	public const float PercentToFraction = 0.01f; // arch-ok: 百分比单位换算，非玩法数值

	/// <summary>
	/// 由幸运值算触发概率，夹在 <c>[0, 1]</c>：<c>clamp(Luck * 0.01, 0, 1)</c>。
	/// </summary>
	/// <param name="luck">幸运值（百分数，例如 3 = 3%）。</param>
	public static float ChanceOf(float luck) => Math.Clamp(luck * PercentToFraction, 0f, 1f);

	/// <summary>
	/// 掷一次幸运骰：命中则给出本次的伤害倍率，未命中倍率为 1。
	/// </summary>
	/// <param name="luck">幸运值（百分数）。</param>
	/// <param name="luckMultiplier">幸运一击的伤害倍率（数据侧 <see cref="StatId.LuckMul"/>，基底 1.0）。</param>
	/// <param name="random">随机源；<c>null</c> 表示不掷骰（确定性场景）。</param>
	/// <param name="damageMultiplier">输出：触发时为有效倍率，否则恒为 1。</param>
	/// <returns>本次是否触发幸运一击。</returns>
	public static bool TryRoll(float luck, float luckMultiplier, IRandomProvider? random, out float damageMultiplier)
	{
		damageMultiplier = 1f;

		float chance = ChanceOf(luck);
		if (random is null || chance <= 0f)
		{
			return false;
		}

		// 左闭右开：[0,1) 与 chance 比较；chance = 1 时恒触发。
		if (random.NextFloat() >= chance)
		{
			return false;
		}

		if (float.IsFinite(luckMultiplier) && luckMultiplier > 1f)
		{
			damageMultiplier = luckMultiplier;
		}

		return true;
	}
}
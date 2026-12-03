using System;

namespace Game.Combat;

/// <summary>
/// <b>击退冲量的唯一计算公式。</b>
/// <para>
/// 调用方（伤害结算 <c>DamageResolutionSystem</c>）在结算命中时调用 <see cref="Impulse"/>，拿到一个标量冲量，
/// 连同方向一起快照进 <c>IncomingDamage.PendingKnockback</c> / <c>PendingKnockbackDirection</c>，
/// 由受击系统在下一帧做动量叠加。
/// <b>「移速」不在这里算</b>：本函数只回答「这一发有多大的推力」，
/// 动量叠加（速度 = 原速度 + 冲量 × 方向，以及速度上限/阻尼）属于运动系统层，
/// 这样同一个冲量既能用于玩家、也能用于怪物或其他刚体，不必关心目标当前速度是多少。
/// </para>
/// <para>
/// <b>为什么用「本次实际伤害 / 武器基伤」做缩放</b>：
/// <c>HitRecord.Damage</c> 是这一发武器的基础伤害快照，
/// <c>finalDamage</c> 是实际结算值（已包含暴击、伤害类型抗性、护甲减伤）。
/// 两者相除得到一个无量纲的倍率，于是：
/// 暴击、类型抗性、护甲减伤都会**自然地**进入击退强度，不需要在击退里重复实现一遍抗性逻辑；
/// 而每把武器的**绝对击退力度**仍由数据表的 <c>Knockback</c> 列独立控制，两件事互不干扰。
/// </para>
/// <para>
/// 暴击再额外乘一层 <c>CriticalMultiplier</c>：<c>HitRecord.Damage</c>
/// 是**未暴击**的基伤快照，所以实际伤害里已经含了暴击倍率，但这里仍显式乘一次，
/// 用来表达「暴击的手感应该比伤害本身更夸张」这一条独立的设计意图。
/// </para>
/// </summary>
public static class KnockbackFormula
{
	/// <summary>
	/// 计算一次命中产生的击退冲量标量（方向由调用方给出，不在本函数内处理）。
	/// </summary>
	/// <param name="weaponKnockback">
	/// 武器的击退力度，对应 <c>DamageProfile.Knockback</c>。
	/// 数据源一般是 <c>combat.xlsx</c> 的武器行；<c>&lt;= 0</c> 或 NaN 视为「不击退」。
	/// </param>
	/// <param name="resistance">
	/// 目标的击退抵抗比例，对应 <c>IncomingDamage.KnockbackResistance</c>。
	/// 0 = 完全不抵抗，1 或以上 = 完全免疫。
	/// </param>
	/// <param name="finalDamage">
	/// 这一发实际结算的伤害，对应 <c>IncomingDamage.LastDamageAmount</c>（已含暴击/类型抗性/护甲）。
	/// </param>
	/// <param name="baseDamage">
	/// 这一发的武器基础伤害快照，对应 <c>DamageProfile.Amount</c>（未暴击、未减伤）。
	/// </param>
	/// <param name="critical">
	/// 这一发是否暴击，对应 <c>DamageProfile.Critical</c>。
	/// </param>
	/// <param name="criticalMultiplier">
	/// 暴击倍率，对应 <c>DamageProfile.CriticalMultiplier</c>。
	/// 小于 1 时按 1 处理（暴击不应让击退变弱）。
	/// </param>
	/// <returns>击退冲量的标量大小；任何退化输入都返回 0。</returns>
	public static float Impulse(
		float weaponKnockback,
		float resistance,
		float finalDamage,
		float baseDamage,
		bool critical,
		float criticalMultiplier)
	{
		// 武器本身不击退 —— 没有可放大的基底，后面的比例都无意义。
		if (float.IsNaN(weaponKnockback) || weaponKnockback <= 0f)
		{
			return 0f;
		}

		// 抵抗比例转成「还能吃多少」；> 1 与 == 1 同义：完全免疫。
		float resisted = 1f - resistance;
		if (resisted <= 0f)
		{
			return 0f;
		}

		// 没有有效伤害比例时公式退化为「按武器原始击退」，那是错的；
		// 缺任一端的有效伤害就当作不击退。
		if (float.IsNaN(finalDamage) || float.IsNaN(baseDamage) ||
			baseDamage <= 0f || finalDamage <= 0f)
		{
			return 0f;
		}

		float damageScale = finalDamage / baseDamage;

		// 暴击只放大、不减弱：倍率配错（< 1）不应该让击退手感变差。
		float critScale = critical ? MathF.Max(1f, criticalMultiplier) : 1f;

		float result = weaponKnockback * resisted * damageScale * critScale;

		// NaN / 无穷（倍率失控或除零上游漏网）一律按不击退处理，
		// 不允许把非有限值塞进运动系统。
		return float.IsFinite(result) ? result : 0f;
	}
}
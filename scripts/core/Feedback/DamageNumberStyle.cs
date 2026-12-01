using System;
using Game.Core;

namespace Game.Core.Feedback;

/// <summary>
/// <b>一条伤害飘字的最终表现参数</b>：字号倍率、颜色、是否带暴击图标。
/// <para>
/// <b>为什么颜色是 <c>uint</c> 而不是 <c>Godot.Color</c></b>：本类属于 <c>Game.Core</c>，必须零 Godot 依赖，
/// 否则同一份映射就没法在没有引擎的测试进程里断言（J4）。颜色按 <c>0xRRGGBBAA</c> 打包，
/// 视图层取用时再拆成引擎颜色 —— 打包顺序是唯一约定，放在这里而不是散落在视图里。
/// </para>
/// </summary>
public readonly record struct DamageNumberStyle(float Scale, uint ColorRgba, bool ShowCritIcon);

/// <summary>
/// <b>伤害飘字的全部表现参数</b>：由宿主从 <c>GameViewOptions</c> 注入，core 自己不定任何默认值。
/// <para>
/// <b>为什么参数要整包传进来、不在 core 里写默认值</b>：字号上下限、暴击叠乘系数、各伤害类型的颜色
/// 都是可调的表现数值（规则4）。core 一旦写了默认值，就等于把玩法数值钉死在代码里；
/// 这里只保留「怎么算」的规则，「算出来是多少」全部由数据侧给。
/// </para>
/// <para>
/// <c>TypeColorsByDamageType</c> 以 <see cref="DamageType"/> 的数值作下标；允许为空或长度不足 ——
/// 缺项走 <see cref="FallbackColorRgba"/>，于是「没配这个类型的颜色」是可被看见的留桩，而不是又塞一个默认色。
/// </para>
/// </summary>
public readonly record struct DamageNumberTuning(
	float ReferenceDamage,
	float MinScale,
	float MaxScale,
	float CritScaleMultiplier,
	uint CritColorRgba,
	uint FallbackColorRgba,
	uint[] TypeColorsByDamageType);

/// <summary>
/// <b>伤害数值 → 飘字样式的纯函数映射</b>：本类是伤害飘字的唯一规则入口。
/// <para>
/// <b>为什么字号与暴击分开算</b>：字号档位衡量「这一下有多重」（按伤害相对基准**开平方**缩放，并夹在上下限内），
/// 暴击是「叠在上面的一层强调」（在档位基础上再乘一个系数，<b>刻意不再夹</b>）。
/// 若暴击也参与夹取，满档伤害的暴击就和普通满档一样大，丢掉了最该被看见的那一下。
/// </para>
/// <para>
/// <b>为什么是开平方而不是线性</b>：线性映射会让 6 倍伤害变成 6 倍字号，屏幕直接装不下；
/// 开平方让 4 倍伤害只放大 2 倍，仍然单调、仍然可感知，却把大伤害压回可用范围。
/// </para>
/// </summary>
public static class DamageNumberStyles
{
	/// <summary>
	/// 解析一条伤害数值的飘字样式。
	/// </summary>
	/// <param name="amount">伤害值；非有限、非正数时退回最小字号（无有效数值可缩放）。</param>
	/// <param name="isCrit">是否暴击；决定叠乘与图标。</param>
	/// <param name="type">伤害类型；决定非暴击时取哪一种颜色。</param>
	/// <param name="tuning">表现参数（全部由数据侧注入）。</param>
	/// <returns>字号、打包颜色、是否显示暴击图标。</returns>
	public static DamageNumberStyle Resolve(
		float amount,
		bool isCrit,
		DamageType type,
		in DamageNumberTuning tuning)
	{
		// ① 相对基准开平方到「档位」：线性会让 6 倍伤害 = 6 倍字号，开平方压缩到约 2.4 倍。
		//    基准或数值无效时只能给最小字号，除法/NaN 都不许漏出去。
		float baseScale;
		if (!float.IsFinite(amount) || amount <= 0f || !(tuning.ReferenceDamage > 0f))
		{
			baseScale = tuning.MinScale;
		}
		else
		{
			baseScale = MathF.Sqrt(amount / tuning.ReferenceDamage);
		}

		// ② 夹到上下限。Min/Max 若配反，先归一化区间再夹 —— Math.Clamp 对 lo > hi 会抛异常，
		//    「数据配反」应当退化成可预期的字号，而不是让表现层崩掉。
		float lo = MathF.Min(tuning.MinScale, tuning.MaxScale);
		float hi = MathF.Max(tuning.MinScale, tuning.MaxScale);
		baseScale = Math.Clamp(baseScale, lo, hi);

		// ③ 暴击：在档位基础上叠乘，不再二次夹取（产品口径：档位是伤害，暴击是叠上去的强调）。
		if (isCrit)
		{
			return new DamageNumberStyle(
				baseScale * tuning.CritScaleMultiplier,
				tuning.CritColorRgba,
				ShowCritIcon: true);
		}

		// ④ 非暴击按伤害类型取色；数组为空 / 下标越界 / 缺项一律走留桩色。
		uint color = tuning.FallbackColorRgba;
		uint[]? colors = tuning.TypeColorsByDamageType;
		int index = (int)type;
		if (colors is not null && index >= 0 && index < colors.Length)
		{
			color = colors[index];
		}

		return new DamageNumberStyle(baseScale, color, ShowCritIcon: false);
	}
}
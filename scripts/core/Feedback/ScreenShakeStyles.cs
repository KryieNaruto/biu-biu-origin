using System;

namespace Game.Core.Feedback;

/// <summary>
/// <b>一次震屏的最终表现参数</b>：幅度（米）与持续时间（秒）。
/// <para>
/// 零 Godot 依赖 —— 与 <see cref="DamageNumberStyle"/> 同一口径，震屏规则必须能在没有引擎的
/// 测试进程里逐条断言；引擎侧的 <c>ScreenShakeState</c> 只消费这里算出来的两个数。
/// </para>
/// </summary>
public readonly record struct ScreenShakeStrength(float AmplitudeMeters, float DurationSeconds);

/// <summary>
/// <b>震屏的全部表现参数</b>：由宿主从 <c>GameViewOptions</c> 注入，core 自己不定任何默认值。
/// <para>
/// 与伤害飘字共用同一套归一化口径（伤害相对基准开平方 + 夹取），因此改一个参考伤害时
/// 两类表现会同步缩放，不会出现「飘字变大了但震屏还按旧基准震」的割裂。
/// </para>
/// </summary>
public readonly record struct ScreenShakeTuning(
	float ReferenceDamage,
	float MinScale,
	float MaxScale,
	float CritScaleMultiplier,
	float AmplitudeMeters,
	float MaxAmplitudeMeters,
	float DurationSeconds);

/// <summary>
/// <b>伤害数值 → 震屏强度的纯函数映射</b>：本类是震屏的唯一规则入口。
/// <para>
/// <b>为什么是开平方而不是线性</b>：玩家看到的抖动幅度与伤害在感知上是压缩关系；线性映射会让
/// 后期伤害一涨，画面就抖到看不清。开平方让 4 倍伤害只放大 2 倍，单调可感又留在可用范围。
/// </para>
/// <para>
/// <b>为什么要有「绝对上限」这一层</b>：归一化后的档位已经夹过一次，但它在暴击叠乘之后仍可能变大，
/// 而且基准本身是数据配置 —— 若只靠档位，后期伤害上亿时仍可能把画面震飞。
/// <see cref="ScreenShakeTuning.MaxAmplitudeMeters"/> 是<b>米</b>为单位的硬顶，与伤害数值彻底脱钩；
/// 这是「伤害再高也不会把屏幕晃出去」的唯一保证。
/// </para>
/// </summary>
public static class ScreenShakeStyles
{
	/// <summary>
	/// 解析一次伤害对应的震屏强度。
	/// </summary>
	/// <param name="amount">伤害值；非有限、非正数时退回最小档位（无有效数值可缩放）。</param>
	/// <param name="isCrit">是否暴击；决定是否叠乘强调系数。</param>
	/// <param name="tuning">表现参数（全部由数据侧注入）。</param>
	/// <returns>幅度（米，已按绝对上限夹取）与持续时间（秒）。</returns>
	public static ScreenShakeStrength Resolve(float amount, bool isCrit, in ScreenShakeTuning tuning)
	{
		// ① 相对基准开平方到「档位」。基准或数值无效时只能给最小档位，除法/NaN 都不许漏出去。
		float scale;
		if (!float.IsFinite(amount) || amount <= 0f || !(tuning.ReferenceDamage > 0f))
		{
			scale = tuning.MinScale;
		}
		else
		{
			scale = MathF.Sqrt(amount / tuning.ReferenceDamage);
		}

		// ② 夹到上下限。Min/Max 配反时先归一化区间再夹 —— Math.Clamp 对 lo > hi 会抛异常，
		//    「数据配反」应当退化成可预期的强度，而不是让表现层崩掉。
		float lo = MathF.Min(tuning.MinScale, tuning.MaxScale);
		float hi = MathF.Max(tuning.MinScale, tuning.MaxScale);
		scale = Math.Clamp(scale, lo, hi);

		// ③ 暴击叠乘：只在系数「有限且为正」时生效。配成 0 / 负数 / NaN 等于「不加强调」，
		//    而不是把幅度消掉或翻成负值。
		if (isCrit && float.IsFinite(tuning.CritScaleMultiplier) && tuning.CritScaleMultiplier > 0f)
		{
			scale *= tuning.CritScaleMultiplier;
		}

		// ④ 换算成米，再用绝对上限做第二次夹取 —— 这一层与伤害无关，是「不震飞屏幕」的硬保证。
		float amplitude = scale * tuning.AmplitudeMeters;
		if (!float.IsFinite(amplitude))
		{
			amplitude = 0f;
		}

		float cap = tuning.MaxAmplitudeMeters;
		if (!float.IsFinite(cap) || cap < 0f)
		{
			cap = 0f;
		}
		amplitude = MathF.Min(amplitude, cap);
		if (!float.IsFinite(amplitude) || amplitude < 0f)
		{
			amplitude = 0f;
		}

		// ⑤ 时长只在「有限且为正」时采信；无效配置视为不震，而不是震一个负时长。
		float duration = float.IsFinite(tuning.DurationSeconds) && tuning.DurationSeconds > 0f
			? tuning.DurationSeconds
			: 0f;

		return new ScreenShakeStrength(amplitude, duration);
	}
}
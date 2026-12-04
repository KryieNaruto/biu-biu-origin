using System;

namespace Game.Core.Feedback;

/// <summary>
/// <b>震屏的伤害 → trauma 映射参数</b>：由宿主从 <c>GameViewOptions</c> 注入，core 自己不定任何默认值。
/// <para>
/// 这里<b>只有</b>「一次命中该累积多少 trauma」需要的信息；幅度上限、衰减、频率、噪声都是运行期状态
/// （<c>ScreenShakeState</c>）的事，不混进纯函数 —— 纯函数只回答「这一下值多少 trauma」。
/// </para>
/// </summary>
public readonly record struct ScreenShakeTuning(
	float ReferenceDamage,
	float MinScale,
	float MaxScale,
	float CritScaleMultiplier,
	float TraumaPerHit);

/// <summary>
/// <b>震屏的全部纯规则</b>（零 Godot）：伤害 → trauma、trauma 累加 / 衰减、trauma → 幅度。
/// <para>
/// <b>为什么是 trauma 模型而不是「一次命中一个固定时长」</b>：固定时长在连续命中时被反复重置，
/// 结果是「只要还在开火就一直满幅震」，既分辨不出轻重，也永远停不下来。trauma 会累积也会衰减，
/// 频率下降后单次冲击更沉，连续命中时靠累加与衰减达到一个有限的平衡点，停火后自然归零。
/// </para>
/// <para>
/// 幅度取 <c>maxAmp * trauma^exponent</c>：指数 &gt; 1 让轻击几乎不震、重击才明显，
/// 这与「伤害越高震得越大」的感知单调一致，同时天然把峰值压在 <c>maxAmp</c> 以内。
/// </para>
/// </summary>
public static class ScreenShakeStyles
{
	/// <summary>
	/// 解析一次命中应累积的 trauma（0..1）。
	/// <para>
	/// 归一化：<c>sqrt(伤害 / 基准)</c> → 夹到 [MinScale, MaxScale] → 乘 <c>TraumaPerHit</c>；
	/// 暴击再乘 <c>CritScaleMultiplier</c>；最后夹到 [0, 1]。
	/// <b>这里不乘幅度</b> —— 幅度是运行期按当前 trauma 与实际上限现算的。
	/// </para>
	/// </summary>
	/// <param name="amount">伤害值；非有限或非正数时返回 0（这刀没打出有效伤害，不该震）。</param>
	/// <param name="isCrit">是否暴击；决定是否叠乘强调系数。</param>
	/// <param name="tuning">映射参数（全部由数据侧注入）。</param>
	public static float TraumaFor(float amount, bool isCrit, in ScreenShakeTuning tuning)
	{
		if (!float.IsFinite(amount) || amount <= 0f)
		{
			return 0f;
		}

		// ① 相对基准开平方到「档位」。基准无效时退回最小档位，除法/NaN 都不许漏出去。
		float scale;
		if (!float.IsFinite(tuning.ReferenceDamage) || tuning.ReferenceDamage <= 0f)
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

		// ③ 换算成 trauma。TraumaPerHit 配成负数/NaN 时按 0 处理（「这一下不震」），不翻成负幅度。
		float perHit = float.IsFinite(tuning.TraumaPerHit) && tuning.TraumaPerHit > 0f
			? tuning.TraumaPerHit
			: 0f;
		float trauma = perHit * scale;

		// ④ 暴击叠乘：只在系数「有限且为正」时生效。
		if (isCrit && float.IsFinite(tuning.CritScaleMultiplier) && tuning.CritScaleMultiplier > 0f)
		{
			trauma *= tuning.CritScaleMultiplier;
		}

		return Clamp01(trauma);
	}

	/// <summary>把一次累积加到当前 trauma 上并夹到 [0, 1]。非有限或非正的增量被忽略。</summary>
	public static float AddTrauma(float current, float add)
	{
		float baseTrauma = float.IsFinite(current) ? Clamp01(current) : 0f;
		if (!float.IsFinite(add) || add <= 0f)
		{
			return baseTrauma;
		}

		return Clamp01(baseTrauma + add);
	}

	/// <summary>
	/// 按每秒衰减速率推进一帧。dt 非有限或非正、速率非正时<b>不推进</b>（切窗口回来的大 dt
	/// 不会把 trauma 一次性吃掉，也不会把它推成负数）。
	/// </summary>
	public static float DecayTrauma(float current, float deltaSeconds, float decayPerSecond)
	{
		float baseTrauma = float.IsFinite(current) ? Clamp01(current) : 0f;
		if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0f)
		{
			return baseTrauma;
		}

		if (!float.IsFinite(decayPerSecond) || decayPerSecond <= 0f)
		{
			return baseTrauma;
		}

		return Clamp01(baseTrauma - decayPerSecond * deltaSeconds);
	}

	/// <summary>
	/// trauma → 当前最大幅度（米）：<c>maxAmp * trauma^exponent</c>。
	/// trauma 先夹到 [0, 1]；上限或指数非有限 / 非正时返回 0（不做无意义的幂运算）。
	/// </summary>
	public static float AmplitudeFor(float trauma, float maxAmplitudeMeters, float exponent)
	{
		if (!float.IsFinite(maxAmplitudeMeters) || maxAmplitudeMeters <= 0f)
		{
			return 0f;
		}

		if (!float.IsFinite(exponent) || exponent <= 0f)
		{
			return 0f;
		}

		float t = float.IsFinite(trauma) ? Clamp01(trauma) : 0f;
		if (t <= 0f)
		{
			return 0f;
		}

		return maxAmplitudeMeters * MathF.Pow(t, exponent);
	}

	private static float Clamp01(float value)
	{
		if (float.IsNaN(value))
		{
			return 0f;
		}

		if (value <= 0f)
		{
			return 0f;
		}

		return value >= 1f ? 1f : value;
	}
}
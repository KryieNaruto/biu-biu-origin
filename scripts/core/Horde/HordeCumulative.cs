using System;

namespace Game.Core.Horde;

/// <summary>
/// 由生成速率曲线推导的**理论累计怪物总数**：<c>∫₀ᵗ curve(x) dx</c>（梯形积分）。
/// <para>
/// 这是按生成速率曲线推导的理论总数量，用于估算总体难度；运行期实际生成还受
/// <c>maxAlive</c>（存活上限）封顶，本函数**不模拟**那个上限，也不读取它。
/// </para>
/// <para>零 Godot 依赖，可直接单测。</para>
/// </summary>
public static class HordeCumulative
{
	/// <summary>
	/// 理论累计生成总数 = 从 0 到 <paramref name="timeSeconds"/> 的生成速率积分（梯形积分，不含 maxAlive 上限）。
	/// </summary>
	/// <param name="curve">生成速率曲线（个/秒）。</param>
	/// <param name="timeSeconds">积分上界（秒）；≤ 0 时返回 0。</param>
	/// <param name="samples">积分分段数，越大越精确。</param>
	/// <returns>理论累计生成总数。</returns>
	/// <exception cref="ArgumentNullException">curve 为 null。</exception>
	/// <exception cref="ArgumentOutOfRangeException">samples 小于 1。</exception>
	public static float TotalAt(PiecewiseCurve curve, float timeSeconds, int samples = 64)
	{
		ArgumentNullException.ThrowIfNull(curve);
		if (samples < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(samples), samples, "积分分段数必须 ≥ 1。");
		}

		if (timeSeconds <= 0f)
		{
			return 0f;
		}

		float dt = timeSeconds / samples;
		float total = 0f;
		float previous = curve.Evaluate(0f);
		for (int i = 1; i <= samples; i++)
		{
			float current = curve.Evaluate(i * dt);
			total += 0.5f * (previous + current) * dt;
			previous = current;
		}

		return total;
	}

	/// <summary>
	/// 返回 <paramref name="samples"/> + 1 个点：<c>cumulative[i] = TotalAt(curve, duration * i / samples)</c>，
	/// 供绘图按自身最大值归一化使用。
	/// </summary>
	/// <param name="curve">生成速率曲线（个/秒）。</param>
	/// <param name="durationSeconds">时间轴总长度（秒）。</param>
	/// <param name="samples">分段数，结果长度为 samples + 1。</param>
	/// <returns>累计总数采样序列；<paramref name="durationSeconds"/> ≤ 0 时全为 0。</returns>
	/// <exception cref="ArgumentNullException">curve 为 null。</exception>
	/// <exception cref="ArgumentOutOfRangeException">samples 小于 1。</exception>
	public static float[] Series(PiecewiseCurve curve, float durationSeconds, int samples)
	{
		ArgumentNullException.ThrowIfNull(curve);
		if (samples < 1)
		{
			throw new ArgumentOutOfRangeException(nameof(samples), samples, "采样分段数必须 ≥ 1。");
		}

		var cumulative = new float[samples + 1];
		for (int i = 0; i <= samples; i++)
		{
			float time = durationSeconds * i / samples;
			cumulative[i] = TotalAt(curve, time, samples);
		}

		return cumulative;
	}
}
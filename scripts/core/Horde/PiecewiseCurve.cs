using System;

namespace Game.Core.Horde;

/// <summary>
/// 时间上的分段线性曲线：关键帧 <c>(TimeSeconds, Value)</c>，帧间线性插值，两端夹紧。
/// <para>
/// 零 Godot 依赖、不可变，<see cref="Evaluate"/> 不分配。曲线的唯一真源是
/// <c>config/horde.json</c>，代码里不应出现任何曲线数值。
/// </para>
/// </summary>
public sealed class PiecewiseCurve
{
	private readonly float[] _times;
	private readonly float[] _values;

	/// <summary>按给定关键帧构造。<paramref name="keyframes"/> 的顺序即时间顺序。</summary>
	/// <param name="keyframes">关键帧数组，构造时复制一份。</param>
	/// <exception cref="ArgumentNullException">数组为 null。</exception>
	public PiecewiseCurve(params (float TimeSeconds, float Value)[] keyframes)
	{
		ArgumentNullException.ThrowIfNull(keyframes);

		_times = new float[keyframes.Length];
		_values = new float[keyframes.Length];
		for (int i = 0; i < keyframes.Length; i++)
		{
			_times[i] = keyframes[i].TimeSeconds;
			_values[i] = keyframes[i].Value;
		}
	}

	/// <summary>关键帧数量。</summary>
	public int KeyframeCount => _times.Length;

	/// <summary>第 index 个关键帧；越界抛 ArgumentOutOfRangeException。</summary>
	public (float TimeSeconds, float Value) KeyframeAt(int index)
	{
		if ((uint)index >= (uint)_times.Length) throw new ArgumentOutOfRangeException(nameof(index), index, "关键帧下标越界。");
		return (_times[index], _values[index]);
	}

	/// <summary>首帧时间。</summary>
	public float FirstTime => _times.Length == 0 ? 0f : _times[0];

	/// <summary>末帧时间。</summary>
	public float LastTime => _times.Length == 0 ? 0f : _times[_times.Length - 1];

	/// <summary>末帧值。</summary>
	public float LastValue => _values.Length == 0 ? 0f : _values[_values.Length - 1];

	/// <summary>
	/// 求值：小于首帧取首值、大于末帧取末值，帧间线性插值。
	/// </summary>
	/// <param name="time">时间（秒）。</param>
	public float Evaluate(float time)
	{
		if (_times.Length == 0)
		{
			return 0f;
		}

		if (time <= _times[0])
		{
			return _values[0];
		}

		int last = _times.Length - 1;
		if (time >= _times[last])
		{
			return _values[last];
		}

		for (int i = 1; i <= last; i++)
		{
			if (time > _times[i])
			{
				continue;
			}

			float t0 = _times[i - 1];
			float t1 = _times[i];
			float weight = (time - t0) / (t1 - t0);
			return _values[i - 1] + (_values[i] - _values[i - 1]) * weight;
		}

		return _values[last];
	}

	/// <summary>
	/// 校验曲线形状：至少 2 帧、首帧时间为 0、时间严格递增且有限、值有限且 ≥ 0。
	/// </summary>
	/// <exception cref="InvalidOperationException">任一约束不成立。</exception>
	public void Validate()
	{
		if (_times.Length < 2)
		{
			throw new InvalidOperationException("群潮曲线非法：至少需要 2 个关键帧，实际 " + _times.Length + " 个。");
		}

		if (_times[0] != 0f)
		{
			throw new InvalidOperationException("群潮曲线非法：首帧时间必须为 0，实际为 " + _times[0] + "。");
		}

		for (int i = 0; i < _times.Length; i++)
		{
			if (!float.IsFinite(_times[i]))
			{
				throw new InvalidOperationException("群潮曲线非法：第 " + i + " 帧时间不是有限数。");
			}

			if (!float.IsFinite(_values[i]))
			{
				throw new InvalidOperationException("群潮曲线非法：第 " + i + " 帧的值不是有限数。");
			}

			if (_values[i] < 0f)
			{
				throw new InvalidOperationException("群潮曲线非法：第 " + i + " 帧的值为负（" + _values[i] + "）。");
			}

			if (i > 0 && _times[i] <= _times[i - 1])
			{
				throw new InvalidOperationException(
					"群潮曲线非法：时间必须严格递增，第 " + i + " 帧 " + _times[i]
					+ " 不大于第 " + (i - 1) + " 帧 " + _times[i - 1] + "。");
			}
		}
	}
}
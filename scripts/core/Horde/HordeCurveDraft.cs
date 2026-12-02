using System;
using System.Collections.Generic;

namespace Game.Core.Horde;

/// <summary>
/// 曲线编辑期的**唯一可变形状**：关键帧列表 + 增删改，供 UI 直接改。
/// <para>
/// 运行期仍然只认不可变的 <see cref="PiecewiseCurve"/>；本类只在编辑面板里活着，
/// 改完调 <see cref="ToCurve"/> 转回不可变曲线。校验口径**完全复用**
/// <see cref="PiecewiseCurve.Validate"/>（首帧 0 / 严格递增 / 值非负 / 至少 2 帧），
/// 不在这里另造一套规则。
/// </para>
/// <para>零 Godot 依赖，可直接单测。</para>
/// </summary>
public sealed class HordeCurveDraft
{
	/// <summary>相邻关键帧之间的最小时间间隔（秒），防止拖点拖成同一时间。</summary>
	private const float MinTimeGap = 0.001f; // arch-ok: 编辑期浮点间隔，不是玩法数值

	private readonly List<(float TimeSeconds, float Value)> _points = new();

	/// <summary>从一个不可变曲线逐帧拷贝出草稿。</summary>
	/// <param name="source">源曲线。</param>
	/// <exception cref="ArgumentNullException">source 为 null。</exception>
	public HordeCurveDraft(PiecewiseCurve source)
	{
		ArgumentNullException.ThrowIfNull(source);
		for (int i = 0; i < source.KeyframeCount; i++)
		{
			_points.Add(source.KeyframeAt(i));
		}
	}

	/// <summary>关键帧数量。</summary>
	public int Count => _points.Count;

	/// <summary>第 index 个关键帧。</summary>
	/// <param name="index">下标。</param>
	/// <exception cref="ArgumentOutOfRangeException">下标越界。</exception>
	public (float TimeSeconds, float Value) PointAt(int index) => _points[index];

	/// <summary>
	/// 插入一个关键帧：值夹到 ≥ 0，按时间有序插入。
	/// </summary>
	/// <param name="timeSeconds">时间（秒）；必须 &gt; 0（首帧由源曲线固定为 0）。</param>
	/// <param name="value">值；负数会被夹到 0。</param>
	/// <returns>插入下标；时间 ≤ 0 或已存在完全相同的时间时返回 -1。</returns>
	public int AddPoint(float timeSeconds, float value)
	{
		if (timeSeconds <= 0f)
		{
			return -1;
		}

		for (int i = 0; i < _points.Count; i++)
		{
			if (_points[i].TimeSeconds == timeSeconds)
			{
				return -1;
			}
		}

		var point = (timeSeconds, MathF.Max(value, 0f));
		int insertAt = _points.Count;
		for (int i = 0; i < _points.Count; i++)
		{
			if (_points[i].TimeSeconds > timeSeconds)
			{
				insertAt = i;
				break;
			}
		}

		_points.Insert(insertAt, point);
		return insertAt;
	}

	/// <summary>
	/// 删除一个关键帧：首帧不可删，且至少保留 2 帧。
	/// </summary>
	/// <param name="index">下标。</param>
	/// <returns>真的删掉了为 true。</returns>
	public bool RemovePoint(int index)
	{
		if (index == 0 || _points.Count <= 2 || index < 0 || index >= _points.Count)
		{
			return false;
		}

		_points.RemoveAt(index);
		return true;
	}

	/// <summary>
	/// 改一个关键帧的时间/值。首帧时间恒为 0；其余帧的时间被夹在前后帧之间，
	/// 值夹到 ≥ 0。
	/// </summary>
	/// <param name="index">下标。</param>
	/// <param name="timeSeconds">新时间（秒）。</param>
	/// <param name="value">新值；null 表示只改时间。</param>
	/// <exception cref="ArgumentOutOfRangeException">下标越界。</exception>
	public void SetPoint(int index, float timeSeconds, float? value = null)
	{
		(float TimeSeconds, float Value) current = _points[index];

		float time;
		if (index == 0)
		{
			time = 0f;
		}
		else
		{
			float lower = _points[index - 1].TimeSeconds + MinTimeGap;
			float upper = index + 1 < _points.Count
				? _points[index + 1].TimeSeconds - MinTimeGap
				: float.PositiveInfinity;
			time = MathF.Min(MathF.Max(MathF.Max(timeSeconds, 0f), lower), upper);
		}

		float newValue = value.HasValue ? MathF.Max(value.Value, 0f) : current.Value;
		_points[index] = (time, newValue);
	}

	/// <summary>转回不可变曲线。</summary>
	public PiecewiseCurve ToCurve() => new(_points.ToArray());

	/// <summary>校验草稿形状；口径与 <see cref="PiecewiseCurve.Validate"/> 完全一致。</summary>
	/// <exception cref="InvalidOperationException">任一约束不成立。</exception>
	public void Validate() => ToCurve().Validate();
}
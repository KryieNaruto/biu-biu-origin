using System;
using Game.Core.Feedback;
using Godot;

namespace Game.Host;

/// <summary>
/// <b>震屏的运行期状态</b>：把「一次次强度请求」叠成每帧一个相机偏移。
/// <para>
/// <b>多次命中取最大值、不累加</b>：连喷十发若把幅度相加，画面会瞬间抖到不可读；
/// 震屏表达的是「这一下有多重」，重叠时取最重的那一下即可。每次触发都会刷新持续时间，
/// 所以持续命中表现为「一直被最重的那下震着」，而不是叠加成海啸。
/// </para>
/// <para>
/// <b>相位用黄金角常量错开</b>：相邻两次触发若从同相位起震，重叠时会互相抵消/叠加成规则抖动；
/// 黄金角（≈137.5°）让每次的方向起点都不重复，观感更像随机冲击，且<b>不需要第二条随机源</b>。
/// </para>
/// <para>
/// 本类只算偏移，不知道相机是谁 —— 由 <see cref="CharacterSession"/> 把
/// <see cref="Offset"/> 交给 <c>TopDownCameraRig.SetShakeOffset</c> 落地。
/// </para>
/// </summary>
public sealed class ScreenShakeState
{
	/// <summary>黄金角（弧度）：用于让每次触发的起始相位错开。</summary>
	private const float GoldenAngleRadians = 2.39996323f; // arch-ok: 表现相位常量，不是玩法数值

	private readonly float _frequencyHz;

	private float _amplitude;
	private float _duration;
	private float _elapsed;
	private float _phase;

	/// <summary>构造震屏状态。</summary>
	/// <param name="frequencyHz">震动频率（Hz）；非有限或非正时偏移恒为 0（不做除法，也不抖）。</param>
	public ScreenShakeState(float frequencyHz)
	{
		_frequencyHz = float.IsFinite(frequencyHz) && frequencyHz > 0f ? frequencyHz : 0f;
	}

	/// <summary>当前相机偏移（世界空间，米）。Y 恒为 0。</summary>
	public Vector3 Offset { get; private set; }

	/// <summary>累计触发次数（诊断 / 自检用）。被忽略的无效触发不计数。</summary>
	public int TriggerCount { get; private set; }

	/// <summary>历史最大幅度（米）。诊断 / 自检用，用来验证绝对上限真的生效。</summary>
	public float PeakAmplitude { get; private set; }

	/// <summary>当前是否处于震动中。</summary>
	public bool Active => _duration > 0f && _elapsed < _duration;

	/// <summary>
	/// 触发一次震屏。幅度或时长为非正数时整次忽略（不是错误，只是「这次不震」）。
	/// </summary>
	/// <param name="strength">纯函数算出的强度（米 / 秒）。</param>
	public void Trigger(in ScreenShakeStrength strength)
	{
		float amplitude = strength.AmplitudeMeters;
		float duration = strength.DurationSeconds;
		if (!(amplitude > 0f) || !(duration > 0f))
		{
			return;
		}

		// 重叠时取较重的那一下；换成累加会让连续命中把画面抖飞。
		_amplitude = MathF.Max(_amplitude, amplitude);
		_duration = duration;
		_elapsed = 0f;
		_phase = TriggerCount * GoldenAngleRadians;
		TriggerCount++;
		PeakAmplitude = MathF.Max(PeakAmplitude, amplitude);
	}

	/// <summary>
	/// 推进一步。dt 非有限或非正时什么都不做（切窗口回来时的大 dt 不会把偏移扯飞）。
	/// </summary>
	/// <param name="deltaSeconds">本帧时长（秒）。</param>
	public void Tick(float deltaSeconds)
	{
		if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0f)
		{
			return;
		}

		if (!Active)
		{
			// 已结束：清掉残留幅度，避免下一次较弱的触发被上一次的旧幅度压住。
			_amplitude = 0f;
			Offset = Vector3.Zero;
			return;
		}

		_elapsed += deltaSeconds;
		if (_elapsed >= _duration)
		{
			_elapsed = _duration;
			_amplitude = 0f;
			Offset = Vector3.Zero;
			return;
		}

		// 振幅线性衰减到 0（末段自然收住），方向按频率推进。
		float decay = 1f - _elapsed / _duration;
		float angle = 2f * MathF.PI * _frequencyHz * _elapsed + _phase;
		Offset = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (_amplitude * decay);
	}
}
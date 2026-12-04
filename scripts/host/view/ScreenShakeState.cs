using System;
using Game.Core.Feedback;
using Godot;

namespace Game.Host;

/// <summary>
/// <b>震屏的运行期状态</b>：把一次次「该震多少 trauma」的请求累积起来，每帧算出相机偏移。
/// <para>
/// <b>trauma 模型</b>：每次命中累积 trauma（夹在 0..1），每秒按 <c>TraumaDecayPerSecond</c> 衰减；
/// 当前幅度 = <c>maxAmp * trauma^exponent</c>，再乘一个 ±jitter 的随机系数。连续命中不会无限叠加 ——
/// 累积与衰减会收敛到一个有限平衡点，停火后自然归零。这是「不再每隔一下满幅重来」的核心。
/// </para>
/// <para>
/// <b>分层噪声</b>：偏移不是单一正弦，而是三个频率不成整数比的正弦叠成（1 : 2.13 : 4.31）。
/// 整数比会让波形周期性重合、看起来像规则摆动；不成比例的三层叠加才像真实冲击。
/// 每次触发都重掷 6 个相位（X/Z 各三层），所以同一份 trauma 的两次冲击也不会一模一样。
/// </para>
/// <para>
/// <b>随机源是宿主私有的</b>：噪声相位与幅度抖动只服务表现，不能污染战斗随机流（否则回放/确定性
/// 会被表现层拖坏）。固定种子即可 —— 表现不需要可复现。
/// </para>
/// <para>
/// 本类只算偏移，不知道相机是谁 —— 由 <see cref="CharacterSession"/> 把
/// <see cref="Offset"/> 交给 <c>TopDownCameraRig.SetShakeOffset</c> 落地。
/// </para>
/// </summary>
public sealed class ScreenShakeState
{
	/// <summary>两次被接受的触发之间的最小间隔（秒）：同帧多次命中只算一次。</summary>
	private const float ThrottleSeconds = 0.04f; // arch-ok: 表现节流窗口，不是玩法数值

	/// <summary>第二层噪声频率比（与基频不成整数比，避免波形规则重合）。</summary>
	private const float SecondaryRatio = 2.13f; // arch-ok: 表现噪声频率比

	/// <summary>第三层噪声频率比。</summary>
	private const float TertiaryRatio = 4.31f; // arch-ok: 表现噪声频率比

	/// <summary>基频层权重。</summary>
	private const float BaseWeight = 0.55f; // arch-ok: 表现噪声权重

	/// <summary>第二层权重。</summary>
	private const float SecondaryWeight = 0.30f; // arch-ok: 表现噪声权重

	/// <summary>第三层权重。</summary>
	private const float TertiaryWeight = 0.15f; // arch-ok: 表现噪声权重

	private const float Tau = 2f * MathF.PI;

	private readonly ScreenShakePreset _preset;
	private readonly Random _random = new(20261204);

	private float _trauma;
	private float _time;
	private float _jitter = 1f;
	private float _sinceLastAdd = float.MaxValue;

	private float _phaseX1;
	private float _phaseX2;
	private float _phaseX3;
	private float _phaseZ1;
	private float _phaseZ2;
	private float _phaseZ3;

	/// <summary>构造震屏状态。</summary>
	/// <param name="preset">系统预设（数据侧注入；非法字段在纯函数与 Tick 里逐项降级为不震）。</param>
	public ScreenShakeState(in ScreenShakePreset preset)
	{
		_preset = preset;
		RollPhases();
	}

	/// <summary>当前相机偏移（世界空间，米）。Y 恒为 0。</summary>
	public Vector3 Offset { get; private set; }

	/// <summary>累计被接受的触发次数（诊断 / 自检用）。被节流或无效的触发不计数。</summary>
	public int TriggerCount { get; private set; }

	/// <summary>历史最大幅度（米）。诊断 / 自检用，用来验证绝对上限真的生效。</summary>
	public float PeakAmplitude { get; private set; }

	/// <summary>历史最大 trauma（0..1）。诊断 / 自检用，验证连续命中不会爬到 1。</summary>
	public float PeakTrauma { get; private set; }

	/// <summary>当前是否处于震动中（trauma &gt; 0）。</summary>
	public bool Active => _trauma > 0f;

	/// <summary>
	/// 累积一次 trauma。非有限或非正的增量整次忽略（不是错误，只是「这次不震」）；
	/// 与上一次被接受的触发间隔不足 <see cref="ThrottleSeconds"/> 时也直接忽略 ——
	/// 同一帧里多段命中不应该把一次冲击重复叠成两倍。
	/// </summary>
	/// <param name="add">要累积的 trauma（0..1）。</param>
	public void AddTrauma(float add)
	{
		if (!float.IsFinite(add) || add <= 0f)
		{
			return;
		}

		if (_sinceLastAdd < ThrottleSeconds)
		{
			return;
		}

		_trauma = ScreenShakeStyles.AddTrauma(_trauma, add);
		_sinceLastAdd = 0f;

		// 每次触发重掷幅度抖动与 6 个相位：同一份 trauma 的两次冲击观感不同。
		_jitter = 1f + ((float)_random.NextDouble() * 2f - 1f) * _preset.AmplitudeJitter;
		RollPhases();

		TriggerCount++;
		PeakTrauma = MathF.Max(PeakTrauma, _trauma);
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

		_trauma = ScreenShakeStyles.DecayTrauma(_trauma, deltaSeconds, _preset.TraumaDecayPerSecond);
		_sinceLastAdd += deltaSeconds;

		if (_trauma <= 0f)
		{
			// 归零：清掉残留抖动，避免下一次触发继承上一轮的方向偏好。
			_jitter = 1f;
			Offset = Vector3.Zero;
			return;
		}

		float amp = ScreenShakeStyles.AmplitudeFor(_trauma, _preset.MaxAmplitudeMeters, _preset.TraumaExponent)
			* _jitter;

		// jitter 是 ±幅度抖动，乘完可能越过上限；绝对上限是「不震飞屏幕」的硬契约，必须在这里再夹一次。
		amp = MathF.Min(amp, _preset.MaxAmplitudeMeters);
		if (!float.IsFinite(amp) || amp <= 0f)
		{
			Offset = Vector3.Zero;
			return;
		}

		float omega = Tau * _preset.FrequencyHz;
		if (!float.IsFinite(omega) || omega <= 0f)
		{
			Offset = Vector3.Zero;
			return;
		}

		float w = omega * _time;
		float nx = BaseWeight * MathF.Sin(w + _phaseX1)
			+ SecondaryWeight * MathF.Sin(SecondaryRatio * w + _phaseX2)
			+ TertiaryWeight * MathF.Sin(TertiaryRatio * w + _phaseX3);
		float nz = BaseWeight * MathF.Sin(w + _phaseZ1)
			+ SecondaryWeight * MathF.Sin(SecondaryRatio * w + _phaseZ2)
			+ TertiaryWeight * MathF.Sin(TertiaryRatio * w + _phaseZ3);

		Offset = new Vector3(nx, 0f, nz) * amp;

		float peak = MathF.Abs(amp * MathF.Max(MathF.Abs(nx), MathF.Abs(nz)));
		PeakAmplitude = MathF.Max(PeakAmplitude, peak);

		_time += deltaSeconds;
	}

	private void RollPhases()
	{
		_phaseX1 = (float)_random.NextDouble() * Tau;
		_phaseX2 = (float)_random.NextDouble() * Tau;
		_phaseX3 = (float)_random.NextDouble() * Tau;
		_phaseZ1 = (float)_random.NextDouble() * Tau;
		_phaseZ2 = (float)_random.NextDouble() * Tau;
		_phaseZ3 = (float)_random.NextDouble() * Tau;
	}
}
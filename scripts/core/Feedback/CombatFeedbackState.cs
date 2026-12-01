using System;
using System.Numerics;

namespace Game.Core.Feedback;

/// <summary>
/// <b>战斗表现反馈的状态机</b>：把「顿帧 / 震屏」从表现层里的临时计数变成一份可被查询、可被测试的状态。
/// <para>
/// <b>为什么是纯 C#、零 Godot</b>：本类是表现层与逻辑层之间的唯一接缝。它只持有秒数与幅度，
/// 不知道相机、不知道节点、也不知道帧率 —— 于是「多段命中取最大」「震屏线性衰减」「顿帧冻结插值」
/// 这些会决定手感的规则，可以在没有引擎的测试进程里逐条断言（J4）。
/// </para>
/// <para>
/// <b>逻辑 Tick 绝不读它</b>：<see cref="VisualTimeScale"/> 与 <see cref="ShouldAdvanceInterpolation"/>
/// 只服务视图插值与相机，玩法管线照常按真实 <c>deltaSeconds</c> 推进。顿帧是「画面停一下」，
/// 不是「世界停一下」—— 两者混淆会让联机 / 回放 / 帧率无关性全部失真。
/// </para>
/// <para>
/// <b>数值来源</b>：本类不定义任何玩法数值，<see cref="Feed"/> 的两个入参全部来自
/// <c>DamageApplied</c> 事件里的 <c>HitStopMs / ShakeIntensity</c>（Effects 表的运行期载荷）。
/// </para>
/// </summary>
public sealed class CombatFeedbackState
{
	/// <summary>毫秒 → 秒的换算系数（单位换算，不是玩法数值）。</summary>
	private const float MillisecondsPerSecond = 1000f; // arch-ok: 单位换算

	/// <summary>震屏初始幅度（数据单位；由 Effects 行给出）。</summary>
	private float _shakeInitial;

	/// <summary>震屏剩余秒数（线性衰减到 0）。</summary>
	private float _shakeRemaining;

	/// <summary>震屏总窗口（秒）；用于把剩余秒换算成衰减比例。</summary>
	private float _shakeWindow;

	/// <summary>顿帧期间冻结的插值 alpha；-1 = 当前未冻结（哨兵，与任何合法 alpha 不撞）。</summary>
	private float _frozenAlpha = -1f; // arch-ok: 未冻结哨兵值，不是玩法数值

	/// <summary>顿帧剩余秒数。</summary>
	public float HitStopRemainingSeconds { get; private set; }

	/// <summary>本帧是否处于顿帧。</summary>
	public bool HitStopActive => HitStopRemainingSeconds > 0f;

	/// <summary>
	/// 表现层时间缩放：顿帧期间为 0，否则 1。
	/// <para><b>只给表现层用</b>。逻辑 Tick 不读这个值 —— 它必须继续按真实时间推进。</para>
	/// </summary>
	public float VisualTimeScale => HitStopActive ? 0f : 1f;

	/// <summary>当前线性衰减后的震屏幅度（数据单位）。</summary>
	public float ShakeAmplitude => _shakeWindow > 0f ? _shakeInitial * (_shakeRemaining / _shakeWindow) : 0f;

	/// <summary>震屏是否仍在进行。</summary>
	public bool ShakeActive => _shakeRemaining > 0f;

	/// <summary>本次震屏已经过的秒数（用于相位累积）。</summary>
	public float ShakeElapsedSeconds { get; private set; }

	/// <summary>累计收到的反馈载荷条数（诊断 / 探针用）。</summary>
	public long FeedCount { get; private set; }

	/// <summary>
	/// 喂入一条命中反馈（来自 <c>DamageApplied</c> 事件）。
	/// <para>
	/// <b>顿帧取最大而不是相加</b>：连续命中时叠加会把 16ms 的顿帧累成几十毫秒的卡顿；
	/// 取最大值既保留「最强那一下」的手感，又让连射的节奏稳定。
	/// </para>
	/// <para>
	/// <b>震屏窗口复用同一行的 <c>HitStopMs</c></b>：Effects 表没有单独的「震屏时长」列，
	/// 也不该为它新增一列 —— 震屏本就是顿帧的同一次冲击。因此 <c>HitStopMs = 0</c> 的行不震屏。
	/// </para>
	/// </summary>
	/// <param name="hitStopMs">顿帧时长（毫秒）。</param>
	/// <param name="shakeIntensity">震屏强度（数据单位；0 = 不震屏）。</param>
	public void Feed(float hitStopMs, float shakeIntensity)
	{
		float seconds = MathF.Max(0f, hitStopMs) / MillisecondsPerSecond;

		// 多段命中取最大，不叠加。
		if (seconds > HitStopRemainingSeconds)
		{
			HitStopRemainingSeconds = seconds;
		}

		// 只在「新冲击比当前更强」且这一行确实带顿帧时重启震屏窗口。
		if (shakeIntensity > ShakeAmplitude && seconds > 0f)
		{
			_shakeInitial = shakeIntensity;
			_shakeRemaining = seconds;
			_shakeWindow = seconds;
			ShakeElapsedSeconds = 0f;
		}

		FeedCount++;
	}

	/// <summary>
	/// 推进表现反馈计时。由宿主每帧调用；NaN / 负值 / 0 直接忽略（切窗口回来的巨大 dt 不应把状态打成负数）。
	/// </summary>
	/// <param name="deltaSeconds">本帧时长（秒）。</param>
	public void Tick(float deltaSeconds)
	{
		if (!(deltaSeconds > 0f))
		{
			return;
		}

		HitStopRemainingSeconds = MathF.Max(0f, HitStopRemainingSeconds - deltaSeconds);
		_shakeRemaining = MathF.Max(0f, _shakeRemaining - deltaSeconds);
		ShakeElapsedSeconds += deltaSeconds;
	}

	/// <summary>
	/// 当前震屏位移（俯视相机的 XZ 平面内画圆）。
	/// </summary>
	/// <param name="metersPerIntensity">「每单位强度对应多少米」的换算系数。</param>
	/// <param name="frequencyHz">画圆频率（Hz）。</param>
	/// <returns>相机的世界空间位移；幅度或参数无效时为 <see cref="Vector3.Zero"/>。</returns>
	public Vector3 ShakeOffset(float metersPerIntensity, float frequencyHz)
	{
		float amplitude = ShakeAmplitude;
		if (!(amplitude > 0f) || !(metersPerIntensity > 0f) || !(frequencyHz > 0f))
		{
			return Vector3.Zero;
		}

		float t = ShakeElapsedSeconds * frequencyHz * MathF.Tau;
		return new Vector3(MathF.Cos(t), 0f, MathF.Sin(t)) * (amplitude * metersPerIntensity);
	}

	/// <summary>
	/// 冻结插值 alpha：顿帧期间保持「刚进入顿帧那一帧」的 alpha，结束后恢复跟随真实 alpha。
	/// <para>
	/// <b>为什么需要冻结</b>：视图插值用 <c>alpha</c> 在两个逻辑帧之间做线性过渡。
	/// 若顿帧期间 alpha 仍按真实时间前进，画面会在「停住」的同时继续插值到下一帧的位置 ——
	/// 观感就是「卡了一下又滑过去」，顿帧的冲击力被抹平。
	/// </para>
	/// </summary>
	/// <param name="alpha">真实插值 alpha（0..1）。</param>
	/// <returns>顿帧期间为冻结值，否则等于传入值。</returns>
	public float FreezeVisualAlpha(float alpha)
	{
		if (HitStopActive)
		{
			if (_frozenAlpha < 0f)
			{
				_frozenAlpha = alpha;
			}
			return _frozenAlpha;
		}

		_frozenAlpha = alpha;
		return alpha;
	}

	/// <summary>
	/// 视图插值是否该前进：顿帧期间必须停住，其余情况跟随逻辑步是否推进。
	/// </summary>
	/// <param name="stepAdvanced">本帧逻辑固定步是否推进了。</param>
	/// <returns>可以推进插值时返回 <c>true</c>。</returns>
	public bool ShouldAdvanceInterpolation(bool stepAdvanced) => stepAdvanced && !HitStopActive;

	/// <summary>清空全部状态（换图 / 重建会话时调用，避免上一局的顿帧与震屏延续到新场景）。</summary>
	public void Reset()
	{
		HitStopRemainingSeconds = 0f;
		_shakeInitial = 0f;
		_shakeRemaining = 0f;
		_shakeWindow = 0f;
		ShakeElapsedSeconds = 0f;
		FeedCount = 0;
		_frozenAlpha = -1f; // arch-ok: 未冻结哨兵值，不是玩法数值
	}
}
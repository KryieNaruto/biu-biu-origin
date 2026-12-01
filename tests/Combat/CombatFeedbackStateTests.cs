using System;
using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// 「表现反馈系统」的纯逻辑验收：顿帧/震屏的状态机必须在没有引擎的进程里可逐条断言。
/// <para>
/// 这些用例钉住四条会决定手感、但看截图看不出来的规则：
/// 多段命中取最大而不是叠加、震屏线性衰减、<c>HitStopMs=0</c> 不产生任何反馈、
/// 顿帧期间插值 alpha 必须冻结。
/// </para>
/// </summary>
[TestClass]
public sealed class CombatFeedbackStateTests
{
	private const float Tolerance = 1e-6f;

	[TestMethod]
	public void Feed_StartsHitStop_AndTickEndsIt()
	{
		var state = new CombatFeedbackState();

		state.Feed(25f, 0f);

		Assert.IsTrue(state.HitStopActive);
		Assert.AreEqual(0f, state.VisualTimeScale, Tolerance);
		Assert.AreEqual(0.025f, state.HitStopRemainingSeconds, Tolerance);

		state.Tick(0.03f);

		Assert.IsFalse(state.HitStopActive);
		Assert.AreEqual(1f, state.VisualTimeScale, Tolerance);
		Assert.AreEqual(0f, state.HitStopRemainingSeconds, Tolerance);
	}

	[TestMethod]
	public void Feed_TakesMaximum_NotSum()
	{
		var state = new CombatFeedbackState();

		state.Feed(25f, 0f);
		state.Feed(60f, 0f);

		// 若实现写成相加，这里会是 0.085。
		Assert.AreEqual(0.06f, state.HitStopRemainingSeconds, Tolerance);
		Assert.AreEqual(2L, state.FeedCount);
	}

	[TestMethod]
	public void Shake_DecaysLinearly_AcrossWindow()
	{
		var state = new CombatFeedbackState();

		state.Feed(60f, 0.35f);
		Assert.IsTrue(state.ShakeActive);
		Assert.AreEqual(0.35f, state.ShakeAmplitude, Tolerance);

		state.Tick(0.03f);
		Assert.IsTrue(state.ShakeActive);
		Assert.AreEqual(0.175f, state.ShakeAmplitude, Tolerance);

		state.Tick(0.03f);
		Assert.IsFalse(state.ShakeActive);
		Assert.AreEqual(0f, state.ShakeAmplitude, Tolerance);
	}

	[TestMethod]
	public void Feed_ZeroHitStop_ProducesNoFeedback()
	{
		var state = new CombatFeedbackState();

		state.Feed(0f, 0.5f);

		Assert.IsFalse(state.HitStopActive);
		Assert.IsFalse(state.ShakeActive);
		Assert.AreEqual(0f, state.ShakeAmplitude, Tolerance);
		Assert.AreEqual(1L, state.FeedCount);
	}

	[TestMethod]
	public void FreezeVisualAlpha_HoldsFirstAlpha_DuringHitStop()
	{
		var state = new CombatFeedbackState();

		state.Feed(25f, 0f);
		Assert.AreEqual(0.2f, state.FreezeVisualAlpha(0.2f), Tolerance);
		// 顿帧期间应继续返回首帧值，而不是跟随新的真实 alpha。
		Assert.AreEqual(0.2f, state.FreezeVisualAlpha(0.8f), Tolerance);

		state.Tick(1f);
		Assert.IsFalse(state.HitStopActive);
		Assert.AreEqual(0.7f, state.FreezeVisualAlpha(0.7f), Tolerance);
	}

	[TestMethod]
	public void ShouldAdvanceInterpolation_IsFalse_DuringHitStop()
	{
		var state = new CombatFeedbackState();

		Assert.IsTrue(state.ShouldAdvanceInterpolation(true));
		Assert.IsFalse(state.ShouldAdvanceInterpolation(false));

		state.Feed(25f, 0f);
		Assert.IsFalse(state.ShouldAdvanceInterpolation(true));

		state.Tick(1f);
		Assert.IsTrue(state.ShouldAdvanceInterpolation(true));
	}
}
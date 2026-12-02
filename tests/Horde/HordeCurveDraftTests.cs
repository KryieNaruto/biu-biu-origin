using System;
using Game.Core.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 曲线编辑草稿 <see cref="HordeCurveDraft"/> 的验收用例：拷贝、有序插入、首帧保护、
/// 至少两帧约束、拖点夹紧与最终校验口径。
/// </summary>
[TestClass]
public sealed class HordeCurveDraftTests
{
	/// <summary>三条已知关键帧，测试共用。</summary>
	private static PiecewiseCurve Source => new((0f, 1f), (10f, 2f), (20f, 0f));

	[TestMethod]
	public void Draft_ConstructedFromCurve_CopiesKeyframes()
	{
		var draft = new HordeCurveDraft(Source);

		Assert.AreEqual(3, draft.Count, "必须逐帧拷贝源曲线的 3 个关键帧");
		(float time, float value) = draft.PointAt(1);
		Assert.AreEqual(10f, time, 1e-4f, "第 2 帧时间应原样拷贝");
		Assert.AreEqual(2f, value, 1e-4f, "第 2 帧值应原样拷贝");
	}

	[TestMethod]
	public void AddPoint_InsertsSorted_AndInterpolates()
	{
		var draft = new HordeCurveDraft(Source);

		int index = draft.AddPoint(5f, 1.5f);

		Assert.AreEqual(1, index, "5s 应插在 0s 与 10s 之间");
		Assert.AreEqual(4, draft.Count, "插入后应有 4 个关键帧");
		Assert.AreEqual(1.5f, draft.ToCurve().Evaluate(5f), 1e-4f, "新关键帧处应取到新值");
	}

	[TestMethod]
	public void AddPoint_NonPositiveTime_ReturnsMinusOne()
	{
		var draft = new HordeCurveDraft(Source);

		Assert.AreEqual(-1, draft.AddPoint(0f, 1f), "t=0 是首帧保留位，必须拒绝");
		Assert.AreEqual(-1, draft.AddPoint(-1f, 1f), "负时间必须拒绝");
		Assert.AreEqual(3, draft.Count, "被拒绝的插入不能改变关键帧数量");
	}

	[TestMethod]
	public void RemovePoint_FirstFrameOrBelowTwoKeyframes_ReturnsFalse()
	{
		var draft = new HordeCurveDraft(Source);

		Assert.IsFalse(draft.RemovePoint(0), "首帧不可删");
		Assert.IsTrue(draft.RemovePoint(1), "中间帧可删");
		Assert.AreEqual(2, draft.Count, "删完后应剩 2 帧");
		Assert.IsFalse(draft.RemovePoint(1), "只剩 2 帧后必须拒绝继续删");
		Assert.IsFalse(draft.RemovePoint(99), "越界下标必须拒绝");
	}

	[TestMethod]
	public void SetPoint_ClampsTimeAndValue_ThenValidatePasses()
	{
		var draft = new HordeCurveDraft(Source);

		draft.SetPoint(1, 999f, -5f);

		var point = draft.PointAt(1);
		var next = draft.PointAt(2);
		Assert.IsTrue(point.TimeSeconds < next.TimeSeconds, "时间必须被夹到后一帧之前");
		Assert.IsTrue(point.Value >= 0f, "值必须夹到 ≥ 0");
		draft.Validate();
	}
}
using System.Numerics;

namespace Game.Core.Feedback;

/// <summary>
/// <b>战斗表现反馈接缝</b>：T212 起顿帧 / 震屏状态机已删除（数据侧 HitStopMs / ShakeIntensity 列不再存在，
/// <c>DamageApplied</c> 也不再携带这两项），本类只剩视图层仍在调用的几个中性接缝。
/// <para>
/// <b>为什么保留这些中性方法</b>：视图层（<c>CharacterSession</c> 的插值冻结与相机震屏）目前仍按旧签名调用它们。
/// 删除整个类会让那份不在本任务改动范围的文件编译失败；因此这里保留同名接缝，行为退化为「不冻结、不震屏」。
/// 等视图层的调用点退役后，本类应整文件删除。
/// </para>
/// <para>
/// <b>逻辑 Tick 绝不读它</b>：这些方法只服务视图插值与相机，玩法管线照常按真实 <c>deltaSeconds</c> 推进。
/// </para>
/// </summary>
public sealed class CombatFeedbackState
{
	/// <summary>推进反馈计时（T212：无状态可推进，保留空实现以兼容视图层调用）。</summary>
	/// <param name="deltaSeconds">本帧时长（秒）。</param>
	public void Tick(float deltaSeconds)
	{
		_ = deltaSeconds;
	}

	/// <summary>冻结插值 alpha（T212：无顿帧，恒返回真实 alpha）。</summary>
	/// <param name="alpha">真实插值 alpha（0..1）。</param>
	public float FreezeVisualAlpha(float alpha) => alpha;

	/// <summary>视图插值是否该前进（T212：无顿帧，恒跟随逻辑步）。</summary>
	/// <param name="stepAdvanced">本帧逻辑固定步是否推进了。</param>
	public bool ShouldAdvanceInterpolation(bool stepAdvanced) => stepAdvanced;

	/// <summary>当前震屏位移（T212：无震屏，恒为零）。</summary>
	public Vector3 ShakeOffset(float metersPerIntensity, float frequencyHz)
	{
		_ = metersPerIntensity;
		_ = frequencyHz;
		return Vector3.Zero;
	}

	/// <summary>清空全部状态（T212：无状态可清，保留空实现以兼容视图层调用）。</summary>
	public void Reset()
	{
	}
}
using Game.Combat;
using Game.Core.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>武器触发方式的语义测试</b>（<see cref="WeaponFireRules"/> 纯函数层）。
/// <para>
/// <b>为什么这组测试是本次任务的核心</b>：历史上 <c>WeaponTrigger</c> 只在绑定器里被解析，
/// 没有任何代码读它 —— 表里填 <c>Semi</c> 还是 <c>Auto</c> 行为完全一样，且<b>没有任何测试能发现</b>
/// （所有用例都只用默认值）。本文件的存在就是为了让"表驱动失效"这类事故再也无法静默通过：
/// 每一种触发方式都必须有一条断言证明它与其它方式<b>行为不同</b>。
/// </para>
/// <para>
/// <b>T212 收口</b>：弹药与蓄力已从数据与组件删除，<see cref="WeaponFireDecision.Empty"/> /
/// <see cref="Charging"/> 与 <see cref="WeaponFireRules.ChargeRatio"/> 一并下线。四种输入驱动触发方式
/// （Auto / Semi / Charge / Hold）语义收敛为同一条：按住即按 FireInterval 节奏开火。
/// 旧弹药门控 / 蓄力进度用例的语义已不存在，直接删除（不再有对应实现可断言）。
/// </para>
/// </summary>
[TestClass]
public sealed class WeaponFireRulesTests
{
	private const float Interval = 0.1f;

	private static WeaponFireDecision Eval(
		WeaponTrigger trigger,
		bool pressed,
		bool held,
		float cooldown = 0f)
	{
		return WeaponFireRules.Evaluate(trigger, pressed, held, Interval, cooldown);
	}

	// ── Auto：按住即连射 ──

	[TestMethod]
	public void Auto_Held_FiresWhenCooldownReady()
	{
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Auto, pressed: false, held: true));
	}

	[TestMethod]
	public void Auto_Held_BlockedByCooldown()
	{
		Assert.AreEqual(WeaponFireDecision.Cooldown, Eval(WeaponTrigger.Auto, pressed: false, held: true, cooldown: 0.05f));
	}

	[TestMethod]
	public void Auto_NotHeld_IsIdle()
	{
		Assert.AreEqual(WeaponFireDecision.Idle, Eval(WeaponTrigger.Auto, pressed: false, held: false));
	}

	// ── Semi：按住按 FireInterval 重复开火（与 Auto 同节奏，Trigger 仅作类型标签）──

	[TestMethod]
	public void Semi_Pressed_Fires()
	{
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Semi, pressed: true, held: false));
	}

	[TestMethod]
	public void Semi_Held_RepeatsFire()
	{
		// 用户裁定 2026-11-30：点射型武器按住也要按 FireInterval 重复开火。
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Semi, pressed: false, held: true));
	}

	[TestMethod]
	public void Semi_Held_BlockedByCooldown()
	{
		Assert.AreEqual(WeaponFireDecision.Cooldown, Eval(WeaponTrigger.Semi, pressed: false, held: true, cooldown: 0.05f));
	}

	[TestMethod]
	public void SemiAndAuto_BothFireWhileHeld()
	{
		// 按住不放时两者都连发；Trigger 仍用于区分武器类型（Semi 的语义标签保留）。
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Auto, pressed: false, held: true));
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Semi, pressed: false, held: true));
	}

	// ── 四种输入驱动触发方式在 T212 后语义等价：按住即开火 / 冷却中 / 松手即停 ──

	[DataTestMethod]
	[DataRow(WeaponTrigger.Auto)]
	[DataRow(WeaponTrigger.Semi)]
	[DataRow(WeaponTrigger.Charge)]
	[DataRow(WeaponTrigger.Hold)]
	public void InputDrivenTriggers_ShareHeldFireSemantics(WeaponTrigger trigger)
	{
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(trigger, pressed: false, held: true),
			trigger.ToString() + " 按住且冷却就绪必须开火");
		Assert.AreEqual(WeaponFireDecision.Cooldown, Eval(trigger, pressed: false, held: true, cooldown: 0.05f),
			trigger.ToString() + " 按住但冷却中必须判 Cooldown");
		Assert.AreEqual(WeaponFireDecision.Idle, Eval(trigger, pressed: false, held: false),
			trigger.ToString() + " 未按住必须判 Idle");
	}

	[TestMethod]
	public void Charge_Pressed_Fires()
	{
		// 蓄力状态机已删：Charge 与其它输入驱动触发方式同为「按下即开火」。
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Charge, pressed: true, held: false));
	}

	// ── 持续 / 事件驱动 ──

	[TestMethod]
	public void Hold_Held_Fires()
	{
		Assert.AreEqual(WeaponFireDecision.Fire, Eval(WeaponTrigger.Hold, pressed: false, held: true));
	}

	[TestMethod]
	public void Triggered_IgnoresInput()
	{
		// 由事件驱动，即使按住也不该由输入打出火。
		Assert.AreEqual(WeaponFireDecision.NotInputDriven, Eval(WeaponTrigger.Triggered, pressed: true, held: true));
	}

	[TestMethod]
	public void Manual_IgnoresInput()
	{
		Assert.AreEqual(WeaponFireDecision.NotInputDriven, Eval(WeaponTrigger.Manual, pressed: true, held: true));
	}

	// ── 全枚举覆盖：确保不是漏掉某种触发 ──

	[TestMethod]
	public void EveryTrigger_IsClassified()
	{
		// 这条测试的作用：将来有人给 WeaponTrigger 加了一个新值却没在规则里处理时，
		// 它会立刻失败（默认分支抛异常会让新触发方式当场暴露）。
		foreach (WeaponTrigger trigger in System.Enum.GetValues<WeaponTrigger>())
		{
			WeaponFireDecision decision = Eval(trigger, pressed: true, held: true);
			bool isEventDriven = trigger == WeaponTrigger.Triggered || trigger == WeaponTrigger.Manual;
			if (isEventDriven)
			{
				Assert.AreEqual(WeaponFireDecision.NotInputDriven, decision, trigger.ToString());
			}
			else
			{
				Assert.AreNotEqual(WeaponFireDecision.Idle, decision,
					"触发方式 " + trigger.ToString() + " 在「按下+保持」时不该是 Idle —— 说明规则里缺这个分支。");
			}
		}
	}
}
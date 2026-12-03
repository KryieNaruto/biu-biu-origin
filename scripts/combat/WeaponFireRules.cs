namespace Game.Combat;

/// <summary>
/// 一帧内武器"要不要开火"的判定结果。
/// <para>
/// <b>为什么单独一个枚举而不是 bool</b>：门控失败的原因要能反馈给 HUD 与音效
/// （"冷却中的静默"和"这一帧没按"不是同一件事），也要让测试能断言
/// <i>为什么没开火</i>，而不只是"没开火"。这与 <c>SkillCastFailure</c> 保持同一纪律。
/// </para>
/// <para>
/// <b>T212 收口</b>：弹药与蓄力已从数据与组件里删除，<see cref="Empty"/> / <see cref="Charging"/>
/// 两个成员不再有产生者，一并删除（枚举成员不许无实现地留着，规则5 §3.4-D）。
/// </para>
/// </summary>
public enum WeaponFireDecision : byte
{
	/// <summary>本帧开火。</summary>
	Fire = 0,

	/// <summary>没有开火意图（未按下 / 未保持）。</summary>
	Idle = 1,

	/// <summary>射速冷却未走完。</summary>
	Cooldown = 2,  // arch-ok: 判别式取值（枚举序号），不是玩法数值

	/// <summary>这种触发方式不响应直接输入（<see cref="WeaponTrigger.Triggered"/> / <see cref="WeaponTrigger.Manual"/>）。</summary>
	NotInputDriven = 3,  // arch-ok: 判别式取值（枚举序号）
}

/// <summary>
/// <b>武器开火规则</b>：纯函数集合，把 <see cref="Game.Core.Content.WeaponTrigger"/> 翻译成
/// 「本帧开火 / 冷却中 / 什么都不做」。
/// <para>
/// <b>为什么是静态纯函数而不是直接写在系统里</b>：射速是肉鸽手感的核心，
/// 必须能被表驱动地单独测（"Auto 在按住时按 FireInterval 节奏开火""Semi 按住按同一节奏重复开火"
/// 这类断言不能靠跑整个 World 才能验证）。系统只负责读组件→调本类→回写组件→投递请求。
/// </para>
/// <para>
/// <b>状态放在哪</b>：本类不持有任何状态；冷却剩余由 <c>WeaponState.CooldownRemaining</c> 传入，
/// 唯一写入方是 <c>WeaponTriggerSystem</c>（J1 单一所有者）。
/// </para>
/// <para>
/// <b>T212 起只剩两层门控</b>：Trigger 语义 + FireInterval 冷却。弹药 / 蓄力 / 前摇 / 后摇
/// 参数已从签名删除 —— 它们的数据来源已不存在，留着只会让调用方传一堆中性值。
/// </para>
/// </summary>
public static class WeaponFireRules
{
	/// <summary>
	/// 判定本帧是否应该开火。
	/// </summary>
	/// <param name="trigger">武器的触发方式（来自契约）。</param>
	/// <param name="pressed">本帧是否按下（边沿）。</param>
	/// <param name="held">本帧是否保持。</param>
	/// <param name="fireInterval">两次开火的最小间隔（秒，来自契约 FireInterval）。</param>
	/// <param name="cooldownRemaining">冷却剩余（秒，&gt; 0 表示还不能打）。</param>
	/// <returns>本帧的判定。</returns>
	public static WeaponFireDecision Evaluate(
		Game.Core.Content.WeaponTrigger trigger,
		bool pressed,
		bool held,
		float fireInterval,
		float cooldownRemaining)
	{
		// 不响应输入的两种：由事件 / 脚本驱动，直接交给外部调用，不走本门控。
		if (trigger == Game.Core.Content.WeaponTrigger.Triggered
			|| trigger == Game.Core.Content.WeaponTrigger.Manual)
		{
			return WeaponFireDecision.NotInputDriven;
		}

		switch (trigger)
		{
			case Game.Core.Content.WeaponTrigger.Auto:
			case Game.Core.Content.WeaponTrigger.Semi:
			case Game.Core.Content.WeaponTrigger.Charge:
			case Game.Core.Content.WeaponTrigger.Hold:
				// 四种输入驱动的触发方式在 T212 后语义收敛为同一条：
				// 按住（或本帧按下）就按 FireInterval 节奏开火，松手即 Idle。
				// Charge 的蓄力状态机已删（数据源 ChargeTime 不存在），因此与 Auto 同行为。
				if (!held && !pressed)
				{
					return WeaponFireDecision.Idle;
				}
				return cooldownRemaining > 0f ? WeaponFireDecision.Cooldown : WeaponFireDecision.Fire;

			default:
				throw new System.ArgumentOutOfRangeException(nameof(trigger), trigger, "未知的 WeaponTrigger（T205：不允许静默落 Idle）");
		}
	}
}
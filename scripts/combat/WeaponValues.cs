using Game.Core.Content;

namespace Game.Combat;

/// <summary>
/// 开火系统读取武器时序数值的入口。
/// <para>
/// T147 数值扁平化后契约字段已是 float，本类退化成纯转发，保留只是为了不触碰
/// <c>WeaponTriggerSystem</c> 的调用点；T153 收口规则层时一并删除。
/// </para>
/// </summary>
public static class WeaponValues
{
	/// <summary>一次开火的最小间隔（秒）。表里 &lt;= 0 时按"每帧都能打"处理。</summary>
	public static float ResolveFireInterval(ContentIndex index, WeaponContract contract, in WeaponState weapon)
	{
		return contract.FireDelay;
	}

	/// <summary>蓄满所需时长（秒）。&lt;= 0 表示瞬发。</summary>
	public static float ResolveChargeTime(ContentIndex index, WeaponContract contract, in WeaponState weapon)
	{
		return contract.ChargeTime;
	}

	/// <summary>前摇时长（秒）。0 表示瞬发。</summary>
	public static float ResolveWindupTime(ContentIndex index, WeaponContract contract, in WeaponState weapon)
	{
		return contract.WindupTime;
	}

	/// <summary>判定窗口时长（秒）。远程通常 0（进入判定当帧出弹）。</summary>
	public static float ResolveActiveTime(ContentIndex index, WeaponContract contract, in WeaponState weapon)
	{
		return contract.ActiveTime;
	}

	/// <summary>后摇时长（秒）。0 表示无后摇。</summary>
	public static float ResolveRecoveryTime(ContentIndex index, WeaponContract contract, in WeaponState weapon)
	{
		return contract.RecoveryTime;
	}
}
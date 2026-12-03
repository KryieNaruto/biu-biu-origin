using System;
using Game.Core.Content;

namespace Game.Combat;

/// <summary>
/// <b>弹匣容量的唯一算式</b>：武器行 <see cref="WeaponContract.MagazineSize"/> + 词条折叠的
/// <see cref="Game.Core.StatId.MagazineSizeAdd"/>。
/// <para>
/// 为什么是静态算式而不是缓存在 <see cref="WeaponState"/> 里：容量会随「换了哪把枪」「装了哪条弹匣词条」
/// 两个来源变化。缓存一份就必须在每个变化点各写一次，漏一处就是「数据改了没反应」。
/// 只保留一个算式，所有读取方（开火门控 / 换弹）都现算。
/// </para>
/// </summary>
public static class WeaponMagazine
{
	/// <summary>
	/// 有效弹匣容量。
	/// <para><paramref name="contract"/> 缺失或 <see cref="WeaponContract.MagazineSize"/> &lt;= 0 时返回
	/// <see cref="WeaponState.AmmoUnlimited"/>（不限弹）。</para>
	/// <para>配了容量的武器最少 1 发：算成 0 会让枪永远打不出来，那是数据错误、不是玩法。</para>
	/// </summary>
	public static int Capacity(WeaponContract? contract, float bonus)
	{
		if (contract is null || contract.MagazineSize <= 0)
		{
			return WeaponState.AmmoUnlimited;
		}
		int value = contract.MagazineSize + (int)MathF.Round(bonus);
		return value > 0 ? value : 1; // arch-ok: 容量退化为 0 是数据错误，钳到 1 发
	}
}
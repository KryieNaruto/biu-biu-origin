using System;
using Game.Core.Content;

namespace Game.Skill;

/// <summary>
/// <b>「当前武器 → 武器技能包 id」的唯一判据</b>（T226）。
/// <para>
/// 为什么不把这段逻辑留在 <c>CharacterSession</c> 里：它是纯数据推导（槽位号 → 武器契约 → 技能包 id），
/// 抽出来之后能在无引擎进程里直接钉住 —— 上一版把回退写成「读 <c>Variant.StartingWeaponId</c>」，
/// 而那个字段在真实游戏里恒为空，症状只是「R 键还是旧技能」，既不报错也不进日志。
/// </para>
/// </summary>
public static class SkillLoadoutResolution
{
	/// <summary>
	/// 解析武器技能包 id。
	/// </summary>
	/// <param name="contractSlot">实体身上生效/待切换的武器契约槽位（&lt; 0 = 还没有）。</param>
	/// <param name="fallbackWeaponId">槽位不可用时的出生武器 id（combat 武器 id；空 = 没有回退）。</param>
	/// <param name="index">内容索引（槽位与契约的唯一来源）。</param>
	/// <returns>技能包 id；没有武器或该武器没配技能包时返回空串。</returns>
	public static string WeaponLoadoutIdOf(int contractSlot, string fallbackWeaponId, ContentIndex index)
	{
		if (index is null)
		{
			throw new ArgumentNullException(nameof(index));
		}

		int slot = contractSlot;
		if (slot < 0 && !string.IsNullOrEmpty(fallbackWeaponId))
		{
			slot = index.WeaponSlotOf(fallbackWeaponId);
		}
		if (slot < 0)
		{
			return string.Empty;
		}
		return index.GetWeapon(slot)?.SkillLoadoutId ?? string.Empty;
	}
}
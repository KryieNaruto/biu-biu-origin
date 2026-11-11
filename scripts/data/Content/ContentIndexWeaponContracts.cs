using System;
using System.Collections.Generic;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// <see cref="IWeaponContractSource"/> 的正式实现：以 <see cref="ContentIndex"/> 为唯一真源。
/// <para>
/// <b>为什么实现放在 <c>Game.Data.Content</c> 而不是 <c>Game.Skill</c></b>：接口声明在消费方
/// （技能），实现在数据层 —— 依赖方向是「数据 → 技能」，不能反过来（ARCH §2.3）。
/// 本文件不 <c>using Godot</c>，测试工程直接编译，于是"技能读的是哪份契约"可以被裸测。
/// </para>
/// <para>
/// <b>为什么两个入口都只做一次数组下标</b>：<see cref="ContentIndex"/> 在装配期就把
/// <c>string → int</c> 与 <c>DefId → int</c> 的映射建好了，运行期查契约不该再做字符串哈希。
/// 按 id 查（<see cref="TryResolveByDefId"/>）只服务"实体还没编址"的旧角色行，走的是同一条索引。
/// </para>
/// </summary>
public sealed class ContentIndexWeaponContracts : IWeaponContractSource
{
    private readonly ContentIndex _index;

    /// <summary>
    /// 「characters.xlsx 武器行 id → combat.xlsx/Weapons.Id」的关联表（来自 `Weapons.CombatWeaponId` 列）。
    /// <para>
    /// <b>为什么需要这一层</b>：两张武器表**零重叠**（combat 8 行 / characters 11 行，交集为空，实测），
    /// 所以技能行里的 <c>WeaponId</c>（如 <c>pistol_basic</c>）在 combat 索引里直接查是查不到的，
    /// 必须经 <c>CombatWeaponId</c> 跳一次。
    /// </para>
    /// <para>
    /// <b>为什么不做"裸浮点 → ValueRef.Literal"的适配器</b>（captain 裁定）：那会把
    /// <c>characters.xlsx</c> 的 Damage/BulletSpeed 灌成第三条真源，并让角色数值包里的
    /// <c>WeaponDamage</c> 变成无人读取的死数据列（红线 13）。这里只做**指向**，不做**翻译**。
    /// </para>
    /// </summary>
    private readonly Dictionary<string, string> _combatWeaponIdByCharacterWeapon;

    /// <summary>构造。</summary>
    /// <param name="index">内容索引（由 <see cref="CombatContentTable.Build"/> 产出）。</param>
    /// <param name="combatWeaponIdByCharacterWeapon">
    /// 角色武器行 id → combat 武器行 id 的关联表；缺省为空（此时只能按 combat id 直接查）。
    /// </param>
    public ContentIndexWeaponContracts(
        ContentIndex index,
        IReadOnlyDictionary<string, string>? combatWeaponIdByCharacterWeapon = null)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _combatWeaponIdByCharacterWeapon = new Dictionary<string, string>(StringComparer.Ordinal);
        if (combatWeaponIdByCharacterWeapon is not null)
        {
            foreach (KeyValuePair<string, string> pair in combatWeaponIdByCharacterWeapon)
            {
                if (!string.IsNullOrEmpty(pair.Key) && !string.IsNullOrEmpty(pair.Value))
                {
                    _combatWeaponIdByCharacterWeapon[pair.Key] = pair.Value;
                }
            }
        }
    }

    /// <inheritdoc />
    public ContentIndex Index => _index;

    /// <inheritdoc />
    public bool TryResolve(int contractSlot, out WeaponContract? contract)
    {
        contract = contractSlot >= 0 ? _index.GetWeapon(contractSlot) : null;
        return contract is not null;
    }

    /// <inheritdoc />
    /// <remarks>
    /// 两级查找：① 直接按 combat id 查（技能行已经写的是 combat 行时命中）；
    /// ② 先经 <c>CombatWeaponId</c> 跳一次再查（技能行写的是 characters 武器行时命中）。
    /// 两级都查不到 ⇒ 返回 <c>false</c>，由调用方明确失败 —— **不降级、不编造数值**。
    /// </remarks>
    public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
    {
        contract = null;
        if (string.IsNullOrEmpty(weaponDefId))
        {
            return false;
        }

        if (TryLookup(weaponDefId, out contract))
        {
            return true;
        }

        if (_combatWeaponIdByCharacterWeapon.TryGetValue(weaponDefId, out string? combatId)
            && TryLookup(combatId, out contract))
        {
            return true;
        }

        return false;
    }

    private bool TryLookup(string combatWeaponId, out WeaponContract? contract)
    {
        contract = null;
        int slot = _index.WeaponSlotOf(combatWeaponId);
        if (slot == ContentIndex.NoneSlot)
        {
            return false;
        }
        contract = _index.GetWeapon(slot);
        return contract is not null;
    }
}


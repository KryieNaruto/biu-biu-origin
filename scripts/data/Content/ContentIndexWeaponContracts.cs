using System;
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

    /// <summary>构造。</summary>
    /// <param name="index">内容索引（由 <see cref="CombatContentTable.Build"/> 产出）。</param>
    public ContentIndexWeaponContracts(ContentIndex index)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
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
    public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
    {
        contract = null;
        if (string.IsNullOrEmpty(weaponDefId))
        {
            return false;
        }
        int slot = _index.WeaponSlotOf(weaponDefId);
        if (slot == ContentIndex.NoneSlot)
        {
            return false;
        }
        contract = _index.GetWeapon(slot);
        return contract is not null;
    }
}

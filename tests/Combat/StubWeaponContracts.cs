using System;
using Game.Core.Content;
using Game.Data.Content;
using Game.Skill;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// 测试侧用的 <see cref="IWeaponContractSource"/> 实现。
/// <para>
/// <b>为什么必须有这个假实现（而不是"不注入就行"）</b>：captain 裁定 b 明确要求把
/// <c>IWeaponContractSource</c> 做成**必需依赖**，不允许"没注入就退回读实体上的快照组件"——
/// 那种退路会让两套真源长期并存。于是测试里要验"没有契约时怎么办"，就必须注入一个
/// **显式**返回 <c>null</c> 的实现，而不是靠漏传参数。
/// </para>
/// </summary>
internal sealed class StubWeaponContracts : IWeaponContractSource
{
    private readonly ContentIndex _index;

    private StubWeaponContracts(ContentIndex index) => _index = index;

    /// <summary>真实的 combat 内容索引 + 真实的两表关联（用真契约、真关联跑端到端用例）。</summary>
    public static StubWeaponContracts WithRealContent()
    {
        CombatContentTable table = CombatContentTable.Build();
        return new StubWeaponContracts(table.Index);
    }

    /// <summary>
    /// 带「characters 武器行 → combat 武器行」关联表的实现 —— 与宿主 <c>CharacterSession</c> 用的是同一条路径。
    /// <para>
    /// 两张武器表零重叠，所以端到端用例必须走这条两级查找，否则 <c>pistol_basic</c> 永远查不到。
    /// </para>
    /// </summary>
    public static StubWeaponContracts WithRealContentAndCharacterLinks(
        System.Collections.Generic.IReadOnlyDictionary<string, string> links)
    {
        CombatContentTable table = CombatContentTable.Build();
        return new StubWeaponContracts(table.Index, links);
    }

    private readonly System.Collections.Generic.IReadOnlyDictionary<string, string>? _links;

    private StubWeaponContracts(
        ContentIndex index,
        System.Collections.Generic.IReadOnlyDictionary<string, string>? links = null)
    {
        _index = index;
        _links = links;
    }

    /// <summary>刻意返回 null 的实现（用于验"没有契约 ⇒ 明确失败"）。</summary>
    public static StubWeaponContracts Empty() => new StubWeaponContracts(new ContentIndex { Name = "empty" });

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

        // ① 直接按 combat 行 id 查；② 查不到再经 CombatWeaponId 关联跳一次（与宿主同一条逻辑）。
        if (TryLookup(weaponDefId, out contract))
        {
            return true;
        }
        if (_links is not null
            && _links.TryGetValue(weaponDefId, out string? combatId)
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

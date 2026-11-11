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

    /// <summary>真实的 combat 内容索引（用真契约跑端到端用例）。</summary>
    public static StubWeaponContracts WithRealContent()
    {
        CombatContentTable table = CombatContentTable.Build();
        return new StubWeaponContracts(table.Index);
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
        int slot = _index.WeaponSlotOf(weaponDefId);
        if (slot == ContentIndex.NoneSlot)
        {
            return false;
        }
        contract = _index.GetWeapon(slot);
        return contract is not null;
    }
}

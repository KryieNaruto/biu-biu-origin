using System;

namespace Game.Core.Content;

/// <summary>
/// 「武器槽位 → 武器契约」的查询接缝（captain 裁定 b：**必需依赖，不设"退回读组件"的退路**）。
/// <para>
/// <b>为什么需要它</b>：<c>FireProjectileSkill</c> 在构造期拿不到内容索引
/// （<c>ContentSkillFactory</c> 只传技能 id / 抛射物 id / 冷却 / 法力 / 槽位），
/// 因此它无法自己查契约；而"武器数值"的**唯一真源**是 <c>combat.xlsx</c> 的 <c>Weapons</c> 行
/// （绑定后即 <see cref="WeaponContract"/>）。搬迁前它读的是实体上的 <c>WeaponStats</c> 组件
/// —— 那是装配期抄的一份快照，于是同一个数字有两处真源。
/// </para>
/// <para>
/// <b>为什么是必需依赖（不是可选 + 兜底）</b>：可选依赖 + "没有就退回读组件"是本轮反复在打的形状 ——
/// 两套真源并存，退路永远比正路好走，最后没人知道走的是哪条。所以宿主**构造期必须注入**；
/// 测试要测"没有契约"的场景时，注入一个显式返回 <c>null</c> 的假实现，而不是靠"忘了注入"。
/// </para>
/// <para>
/// <b>为什么放在 <c>Game.Skill</c> 而不是 <c>Game.Data</c></b>：声明方是消费方（技能），
/// 实现方是数据/宿主层。依赖方向必须是「数据 → 技能」，不能反过来。
/// 本文件不 <c>using Godot</c>，测试工程直接编译。
/// </para>
/// </summary>
public interface IWeaponContractSource
{
    /// <summary>
    /// 内容索引（规则值求值要用它做位矩阵/簇查询）。
    /// <para>
    /// <b>为什么必须暴露它而不是让技能自己 new 一个</b>：契约里的数值是 <c>ValueSet</c>（规则值），
    /// 求值需要 <c>ForgeValueWorld</c>，而它绕不开 <see cref="ContentIndex"/>。
    /// 技能若拿不到索引就只能把规则值当字面量读 —— 那等于静默丢弃"<c>wstat:</c>/<c>rand:</c>"语义。
    /// </para>
    /// </summary>
    ContentIndex Index { get; }

    /// <summary>
    /// 取某个武器槽位对应的契约。
    /// </summary>
    /// <param name="contractSlot">
    /// 武器在 <c>ContentIndex</c> 武器表里的槽位号（<c>WeaponState.ContractSlot</c>；
    /// 小于 0 表示"没有装武器"的显式哨兵，实现方应立即返回 <c>null</c>）。
    /// </param>
    /// <param name="contract">查到的契约；没有则 <c>null</c>。</param>
    /// <returns>找到契约时为 <c>true</c>。</returns>
    bool TryResolve(int contractSlot, out WeaponContract? contract);

    /// <summary>
    /// 按武器**定义 id**（字符串主键）取契约。
    /// <para>
    /// 为什么要两个入口：技能包里的 <c>WeaponId</c> 是数据行的**字符串 id**（如 <c>pistol_basic</c>），
    /// 而实体身上的 <c>WeaponState.ContractSlot</c> 是**编址后的 int**。装配期还没把二者对齐时
    /// （旧角色行），技能只能按字符串查。
    /// </para>
    /// </summary>
    /// <param name="weaponDefId">武器定义 id（表主键）。</param>
    /// <param name="contract">查到的契约；没有则 <c>null</c>。</param>
    /// <returns>找到契约时为 <c>true</c>。</returns>
    bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract);
}

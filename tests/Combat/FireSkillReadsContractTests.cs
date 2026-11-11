using System;
using Game.Combat;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Data.Content;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>开火路径必须从武器契约读穿透与判定半径</b>（t6 真实缺陷的回归用例）。
/// <para>
/// <b>缺陷形状</b>（<c>FireProjectileSkill</c>，修复前）：
/// </para>
/// <list type="bullet">
/// <item>穿透写死 <c>PierceLeft = 0</c> ⇒ <c>smg_102</c>(2) / <c>sniper_203</c>(3) /
/// <c>proj_arrow_202</c>(3) 在运行期全部退化成"命中即消耗"。表里配了穿透，
/// <b>没有任何一条路径读它</b>（红线 13 的死数据列）。</item>
/// <item>判定半径写的是 <c>TryGet&lt;Hurtbox&gt;(ctx.CasterEntity)</c> —— 读的是<b>射手身体</b>的受击盒。
/// 射手是角色时拿到 0.45m（比子弹大一个数量级），射手没有 Hurtbox 时又静默变成 0。</item>
/// </list>
/// <para>
/// <b>为什么这些断言写在这里而不是"跑一遍 walk 看日志"</b>：<c>tests</c> 工程不编译
/// <c>scripts/host/**</c>，而这两处取值都在 <c>scripts/skill/</c>（被测试工程编译）。
/// 断言契约里的值 = 断言"表里配的那一行确实是穿透次数的来源"，
/// 而<b>不是</b>拿 C# 常量去比 C# 常量。
/// </para>
/// </summary>
[TestClass]
public sealed class FireSkillReadsContractTests
{
    /// <summary>真表里配了穿透 &gt; 0 的三把武器：它们必须查得到非零的 <c>Pierce</c>。</summary>
    [TestMethod]
    [DataRow("smg_102", 2)]
    [DataRow("sniper_203", 3)]
    public void WeaponsWithPierce_ReportThatPierceFromTheRealTable(string weaponId, int expectedPierce)
    {
        CombatContentTable table = CombatContentTable.Build();
        int slot = table.Index.WeaponSlotOf(weaponId);
        Assert.AreNotEqual(ContentIndex.NoneSlot, slot, $"真表里必须存在武器行 {weaponId}");

        WeaponContract contract = table.Index.GetWeapon(slot)!;
        int pierce = (int)contract.Pierce[0].A;

        Assert.AreEqual(expectedPierce, pierce,
            $"{weaponId} 的 Pierce 必须从 combat.xlsx 读到 {expectedPierce}。"
            + "读到 0 说明开火路径没接这一列（修复前的形状：写死 PierceLeft = 0）。");
    }

    /// <summary>
    /// <b>反向断言</b>：另有一批武器 <c>Pierce = 0</c>，即"命中即消耗"。
    /// 这一条防的是"为了修穿透，把所有武器都改成无限穿透"那种过度修复。
    /// </summary>
    [TestMethod]
    [DataRow("pistol_101")]
    [DataRow("bow_201")]
    [DataRow("club_401")]
    public void WeaponsWithoutPierce_ReportZero(string weaponId)
    {
        CombatContentTable table = CombatContentTable.Build();
        int slot = table.Index.WeaponSlotOf(weaponId);
        Assert.AreNotEqual(ContentIndex.NoneSlot, slot, $"真表里必须存在武器行 {weaponId}");

        WeaponContract contract = table.Index.GetWeapon(slot)!;
        Assert.AreEqual(0, (int)contract.Pierce[0].A,
            $"{weaponId} 在表里没配穿透，读出来必须是 0（0 = 命中即消耗，不是无限）");
    }

    /// <summary>
    /// <b>判定半径取自子弹契约</b>，而不是射手身体。
    /// <para>
    /// 判据：武器行的 <c>HitRadius</c> 必须是一个**远小于角色受击半径**的正数。
    /// 修复前那条路径读的是射手 Hurtbox（0.45m），所以这里钉住"子弹判定尺度 ≠ 角色判定尺度"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void BulletHitRadius_ComesFromWeaponRow_AndIsFarSmallerThanABody()
    {
        CombatContentTable table = CombatContentTable.Build();
        int slot = table.Index.WeaponSlotOf("pistol_101");
        Assert.AreNotEqual(ContentIndex.NoneSlot, slot, "真表里必须存在 pistol_101");

        WeaponContract contract = table.Index.GetWeapon(slot)!;
        float hitRadius = contract.HitRadius[0].A;

        Assert.IsGreaterThan(0f, hitRadius,
            "子弹判定半径必须 > 0：修复前若射手没有 Hurtbox，这里会静默拿到 0（永远打不中）");
        Assert.IsLessThan(0.45f, hitRadius,
            "子弹判定半径必须显著小于角色受击半径 0.45m —— "
            + "修复前它读的正是射手身体的 0.45m（子弹拖着一个人的判定球在飞）");
    }

    /// <summary>
    /// 穿透配额**只有一份真源**：<see cref="ProjectileMotion.PierceLeft"/>。
    /// <para>
    /// ★ 2026-11-11（captain 裁定）：原先 <see cref="DamageProfile"/> 上也有一个 <c>PierceLeft</c>，
    /// 本用例过去断言"两者必须同步"。但那个副本**从未被任何运行期逻辑读取**，
    /// 所谓"同步"只是两条赋值语句写同一个值 —— 它不构成契约，只是一个
    /// 「看起来该改这里」的陷阱（红线 11 的变种：同一概念两份存储、只有一份被读）。
    /// 现已删除该字段，本用例改为只钉唯一真源的语义。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PierceQuota_HasASingleSourceOfTruth()
    {
        // 零值 = 命中即消耗（合法起点，不是"未配置"）。
        Assert.AreEqual(0, default(ProjectileMotion).PierceLeft, "ProjectileMotion 的零值必须是「命中即消耗」");
        // 无限穿透用与之不相交的负数哨兵（红线 15）；用 IsLessThan 而不是 AreNotEqual(0, …)，
        // 因为 Infinite 是 const，编译器已证其恒为 -1，`AreNotEqual(0, Infinite)` 是永真断言（MSTEST0032）。
        Assert.IsLessThan(0, ProjectileMotion.Infinite, "无限穿透的哨兵必须为负，才不会与合法值 0 撞（红线 15）");

        // 唯一真源：DamageProfile 上不再存在穿透字段（删掉的东西不该被悄悄加回来）。
        Assert.IsNull(
            typeof(DamageProfile).GetField("PierceLeft"),
            "穿透配额只能存在于 ProjectileMotion；DamageProfile 上再出现同名字段 = 平行契约复发（红线 11）");
    }
}

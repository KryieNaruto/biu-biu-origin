using System.Collections.Generic;
using System.Numerics;
using Game.Core.Ecs;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T33 回归：开火产出的子弹必须带视图组件。</b>
/// <para>
/// <b>为什么这条用例必须存在</b>：<c>FireProjectileSkill</c> 是技能直接 <c>CreateDeferred</c> 造子弹的，
/// 不走内容工厂；而宿主的 <c>VisualBridge</c> 只对带 <c>&lt;View&gt;</c> 的实体租节点。
/// 于是只要子弹的组件清单里漏了 <c>View</c> / <c>ViewAppearance</c>，走的就是"ECS 里在飞、
/// 画面上什么都没有"的隐身弹道 —— 而**计数、冷却、命中、扣血全都正常**，
/// 编译器、架构守卫、既有整链用例一个都不会红。这类缺陷只能靠"组件在不在"的断言钉住。
/// </para>
/// <para>
/// 这条用例同时钉住外观槽位号：占位外观必须是 <see cref="VisualSlotIds.ProjectilePlaceholder"/>，
/// 否则子弹会去租别的东西的外观（同样不报错，只是画出来不对）。
/// </para>
/// </summary>
[TestClass]
public sealed class ProjectileVisibilityTests
{
    /// <summary>
    /// <b>扣一次左键扳机 → 场上恰好一颗子弹 → 它必须带 View 与占位 ViewAppearance。</b>
    /// <para>
    /// <b>为什么断言 <c>View.Slot == 0</c> 而不是 <c>&gt; 0</c></b>：槽位由宿主的视图桥在管线里分配，
    /// 测试台架不跑视图桥（那是 <c>Game.Host</c> 的活）。技能阶段只负责把 <c>View</c> 组件的默认值挂上去
    /// （<c>Slot = 0</c> = 还没租），租不租是桥的事。若在这里断言 <c>&gt; 0</c>，测的就不是技能、而是桥。
    /// </para>
    /// </summary>
    [TestMethod]
    public void FiredBullet_CarriesViewAndProjectilePlaceholderAppearance()
    {
        using var rig = new CombatChainRig();

        // 1) 造一个持远程武器的角色（与既有整链用例同一条装配路径，不手搓组件）。
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

        // 2) 瞄准 + 扣扳机。方向沿用既有用例的约定：+Z 是角色/子弹前方。
        rig.Aim(hero, Vector3.UnitZ);
        var cast = rig.PullTrigger(hero);
        Assert.IsTrue(cast.Success, "扳机必须能扣下去（失败原因：" + cast.Failure.ToString() + "）");

        // 3) 一次开火恰好产出一颗子弹。
        List<Entity> bullets = rig.Projectiles();
        Assert.AreEqual(1, bullets.Count, "一次开火必须恰好产出一颗子弹");
        Entity bullet = bullets[0];

        // 4) 子弹必须带 View：没有它视图桥永远不租节点，子弹就是隐身的。
        Assert.IsTrue(rig.World.TryGet<View>(bullet, out View view),
            "子弹必须带 View —— 否则 VisualBridge 按 <View> 查询时永远轮不到它（T33 根因）");
        Assert.AreEqual(0, view.Slot,
            "技能阶段还没租视图，View.Slot 必须是 0（槽位由宿主视图桥分配，测试里不跑桥）");

        // 5) 子弹必须带 ViewAppearance，且外观槽位是子弹占位外观。
        Assert.IsTrue(rig.World.TryGet<ViewAppearance>(bullet, out ViewAppearance appearance),
            "子弹必须带 ViewAppearance —— 只有 View 没有外观，节点租出来了也不知道画什么");
        Assert.AreEqual(VisualSlotIds.ProjectilePlaceholder, appearance.VisualSlotIndex,
            "子弹必须使用子弹占位外观槽位（VisualSlotIds.ProjectilePlaceholder）");
    }
}
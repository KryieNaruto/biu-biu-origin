using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Handles;
using Game.Core.Skills;
using Game.Data;
using Game.Data.Content;
using Game.Host;
using Game.Host.Composition;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>预设组合测试组：每一行角色数据都跑一遍「人物A 拿 武器B 发射 子弹C」整链。</b>
/// <para>
/// <b>本文件补的是什么</b>：此前每个组合（<c>test_hero</c> / 敏捷变体 / <c>goblin_archer</c> …）
/// 都是单独手写一条用例，新增一行角色数据、或改一行武器，旧用例不会自动覆盖到它。
/// 本文件复用同一个 <see cref="CombatChainRig"/> 台架，把 <see cref="CharacterContentSet.BuildBuiltinV1"/>
/// 里的<b>每一个</b>角色定义都跑一遍整链，于是「新增角色只加数据」时用例会自动覆盖，无需改代码。
/// </para>
/// <para>
/// <b>断言口径</b>：绝不写死任何角色的期望数值。角色 id 由动态数据源从内容集枚举；
/// 子弹的弹速 / 射程 / 穿透 / 判定半径 / 伤害全部先从
/// <see cref="CombatChainReadings.ReadWeapon"/>（数据链读数）取，再与运行期组件逐项比对。
/// 近战角色（技能行 <c>ProjectileId</c> 留空）则断言「成功施放、原因为 <see cref="SkillCastFailure.WeaponIsMelee"/>、
/// 且不产出任何子弹」。
/// </para>
/// </summary>
[TestClass]
public sealed class PresetCombatChainTests
{
    /// <summary>
    /// 缓存的角色 id 列表：在类型加载时枚举一次内容集，<see cref="AllActors"/> 只做返回。
    /// <para>动态数据在每条用例前都会被取一次，缓存避免每个用例都重建内容集。</para>
    /// </summary>
    private static readonly List<object[]> CachedActors = BuildActors();

    /// <summary>
    /// <b>动态数据源</b>：从内容集里枚举全部角色定义 id。
    /// <para>新增角色行（只加数据）时本列表自动变长，用例自动覆盖 —— 不写死任何 id 列表。</para>
    /// </summary>
    public static IEnumerable<object[]> AllActors => CachedActors;

    /// <summary>枚举一次 <see cref="CharacterContentSet.BuildBuiltinV1"/> 的全部角色定义 id。</summary>
    private static List<object[]> BuildActors()
    {
        CharacterContentSet catalog = new CharacterContentSet().BuildBuiltinV1();
        var rows = new List<object[]>(catalog.Definitions.Count);
        for (int i = 0; i < catalog.Definitions.Count; i++)
        {
            ActorDefinition? definition = catalog.Definitions.Get(i);
            Assert.IsNotNull(definition, "内容集里的角色定义按序号取不得为空");
            rows.Add(new object[] { definition!.Id });
        }
        Assert.IsGreaterThan(0, rows.Count, "内容集必须至少有一个角色定义");
        return rows;
    }

    /// <summary>
    /// <b>整链矩阵用例：每个角色行都按自己的数据链走完「装配 → 扳机 → 子弹 → 飞行 → 命中 → 掉血」。</b>
    /// <para>
    /// 远程角色逐项断言子弹读数等于数据行；近战角色断言成功施放、原因为近战、无子弹。
    /// </para>
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(AllActors), DynamicDataSourceType.Property)]
    public void EveryPresetActor_RunsTheFullCombatChain_FromItsOwnDataRow(string definitionId)
    {
        using var rig = new Rig();
        PresetChainAssertions.AssertFullChain(rig, definitionId);
    }

    /// <summary>整链测试台的空壳：共享实现在 <see cref="CombatChainRig"/>。</summary>
    private sealed class Rig : CombatChainRig
    {
    }
}
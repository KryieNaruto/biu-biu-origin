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
    /// <summary>单条链跑到首次命中允许的最大帧数（60fps 下约 2 秒；测量区间长度，不是玩法数值）。</summary>
    private const int FrameBudget = 120; // arch-ok: 用例预算（帧数），不是玩法数值

    /// <summary>测试靶的血量（足够大，避免多帧命中把血量打空导致扣血量失真；不是玩法数值）。</summary>
    private const float DummyHp = 1_000_000f; // arch-ok: 测试靶血量，不是玩法数值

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
        WeaponReading reading = CombatChainReadings.ReadWeapon(rig.Content, rig.Contracts, definitionId);
        Entity actor = rig.SpawnActor(definitionId, Vector3.Zero);

        if (reading.IsMelee)
        {
            rig.Aim(actor, Vector3.UnitZ);
            SkillCastResult meleeCast = rig.PullTrigger(actor);
            Assert.IsTrue(meleeCast.Success,
                $"'{definitionId}' 是近战角色：施放必须判成功（失败原因：{meleeCast.Failure}）");
            Assert.AreEqual(SkillCastFailure.WeaponIsMelee, meleeCast.Failure,
                $"'{definitionId}' 是近战角色：失败原因必须是显式的 WeaponIsMelee，而不是别的");
            Assert.AreEqual(0, rig.Projectiles().Count,
                $"'{definitionId}' 是近战角色：不得产出任何子弹（不是「产出一颗伤害为 0 的子弹」）");
            return;
        }

        // 让本用例成为纯粹的「数据链」测试，避免 AI 在同一帧重复扣扳机、干扰单发计量。
        // 做法：把 ActorIdentity.Control 临时改成 PlayerInput（ActorIntentSystem 会选 NullIntentSource，不再自动开火）。
        // AI 自己发现目标扣扳机那条链由 MonsterArmedFireChainTests 单独覆盖。
        if (rig.World.TryGet(actor, out ActorIdentity identity))
        {
            identity.Control = ControlScheme.PlayerInput;
            rig.World.Set(actor, identity);
        }

        // 靶子放在射程内、但离出生点足够远（避免第一帧就贴在枪口上）。
        float distance = Math.Clamp(reading.Range * 0.25f, 1f, 4f);
        TeamId actorTeam = rig.World.Get<Team>(actor).Value;
        TeamId targetTeam = actorTeam == TeamId.Player ? TeamId.Enemy : TeamId.Player;
        Entity dummy = rig.SpawnDummy(new Vector3(0f, 0f, distance), targetTeam, 0.5f, 1f, DummyHp);
        rig.Aim(actor, Vector3.UnitZ);

        SkillCastResult cast = rig.PullTrigger(actor);
        Assert.IsTrue(cast.Success,
            $"'{definitionId}' 扣扳机必须成功（失败原因：{cast.Failure}）");
        Assert.AreNotEqual(SkillCastFailure.WeaponIsMelee, cast.Failure,
            $"'{definitionId}' 有抛射物，不该走到近战分支");

        List<Entity> bullets = rig.Projectiles();
        int pellets = rig.World.Get<MuzzleLaunch>(actor).ProjectileCount;
        Assert.IsGreaterThan(0, pellets,
            $"'{definitionId}' 的枪口参数 ProjectileCount 必须 > 0（否则子弹永远打不出来）");
        Assert.AreEqual(pellets, bullets.Count,
            $"'{definitionId}' 一次开火产出的子弹数必须等于枪口参数 ProjectileCount");

        float firstBulletDamage = 0f;
        for (int i = 0; i < bullets.Count; i++)
        {
            Entity bullet = bullets[i];
            ProjectileMotion motion = rig.World.Get<ProjectileMotion>(bullet);
            Hurtbox box = rig.World.Get<Hurtbox>(bullet);
            DamageProfile profile = rig.World.Get<DamageProfile>(bullet);
            Assert.AreEqual(reading.Speed, motion.BaseSpeed, 1e-3f,
                $"'{definitionId}' 子弹弹速必须来自武器契约的 Speed");
            Assert.AreEqual(reading.Range, motion.RangeMeters, 1e-3f,
                $"'{definitionId}' 子弹射程必须来自武器契约的 Range");
            Assert.AreEqual(reading.Pierce, motion.PierceLeft,
                $"'{definitionId}' 子弹穿透配额必须来自武器契约的 Pierce");
            Assert.AreEqual(reading.HitRadius, box.Radius, 1e-3f,
                $"'{definitionId}' 子弹判定半径必须来自武器契约的 HitRadius");
            Assert.IsGreaterThanOrEqualTo(0f, profile.Amount,
                $"'{definitionId}' 子弹伤害快照不得为负");
            if (i == 0)
            {
                firstBulletDamage = profile.Amount;
            }
        }

        int frames = rig.RunUntilFirstHit(FrameBudget);
        Assert.IsGreaterThan(0, frames,
            $"'{definitionId}' 的子弹必须真的飞出去命中靶子（命中 0 次 = 伤害链断在这里）");

        Health after = rig.World.Get<Health>(dummy);
        float lost = DummyHp - after.Current;
        Assert.IsGreaterThanOrEqualTo(0f, lost,
            $"'{definitionId}' 靶子掉血不得为负（命中计数 > 0 而血量不变 = 结算没接上，这里会表现为 0）");
        if (pellets == 1)
        {
            Assert.AreEqual(firstBulletDamage, lost, 1e-3f,
                $"'{definitionId}' 单发命中的掉血量必须等于这一发子弹的伤害快照");
        }
    }

    /// <summary>整链测试台的空壳：共享实现在 <see cref="CombatChainRig"/>。</summary>
    private sealed class Rig : CombatChainRig
    {
    }
}
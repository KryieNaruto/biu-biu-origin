using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Data;
using Game.Data.Content;
using Game.Host;
using Game.Host.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T48 命中载荷链路</b>：武器契约的 <c>ImpactEffect</c> → 开火快照 → 命中记录 → <c>DamageApplied</c> → 表现订阅者。
/// <para>
/// 这一组用例钉的是「数据三列（EffectSlot / HitStopMs / ShakeIntensity）真的被读到」——
/// 只生成组件、只写事件、却没有任何运行期读取方的列，是本项目明令的红线 13。
/// </para>
/// </summary>
[TestClass]
public sealed class HitPayloadTests
{
    /// <summary>
    /// 候选角色定义（按内容集里现成的子集）；实际使用哪一个由「它的武器契约是否配了 ImpactEffect」决定，
    /// 不在这里写死数值，也不假设是哪一把枪。
    /// </summary>
    private static readonly string[] CandidateDefinitions =
    {
        "test_hero",
        "test_hero_agile",
        "test_hero_tank",
        "test_hero_lucky",
        "goblin_archer",
        "goblin",
        "ogre",
        "chosen",
    };

    /// <summary>
    /// <b>开火 → 命中 → 事件</b>：结算事件里的 <c>EffectSlot</c> 必须等于武器契约
    /// <c>ImpactEffect</c> 指向的槽位，且 <c>HitStopMs &gt; 0</c>（这两个值来自真实内容镜像，不手写）。
    /// </summary>
    [TestMethod]
    public void FireHit_DamageAppliedCarriesImpactPayloadFromWeaponContract()
    {
        using var rig = new CombatChainRig();
        ContentIndex index = rig.Contracts.Index;

        // ① 在真实内容里找一个「武器配了 ImpactEffect 且特效行有顿帧」的角色。
        string? definitionId = null;
        int expectedSlot = ContentIndex.NoneSlot;
        EffectContract? expectedEffect = null;
        foreach (string candidate in CandidateDefinitions)
        {
            CharacterWeaponSpec? weapon = rig.Content.WeaponOfActor(candidate);
            if (weapon is null)
            {
                continue;
            }
            if (!rig.Contracts.TryResolveByDefId(weapon.Id, out WeaponContract? contract) || contract is null)
            {
                continue;
            }
            if (contract.ImpactEffect.IsEmpty)
            {
                continue;
            }
            int slot = index.EffectSlotOf(contract.ImpactEffect);
            EffectContract? effect = index.GetEffect(slot);
            if (effect is null || effect.HitStopMs <= 0f)
            {
                continue;
            }
            definitionId = candidate;
            expectedSlot = slot;
            expectedEffect = effect;
            break;
        }

        Assert.IsNotNull(definitionId,
            "内容集里必须至少有一个候选角色的武器配了 ImpactEffect，且其特效行 HitStopMs > 0；"
            + "否则这条链路没有可断言的数据（T48 的 Effects 表/ImpactEffect 列没生效）");
        Assert.IsNotNull(expectedEffect);

        // ② 用真实装配路径造角色，朝一个靶子开火并跑到第一次命中。
        Entity hero = rig.SpawnActor(definitionId!, Vector3.Zero);
        WeaponReading reading = CombatChainReadings.ReadWeapon(rig.Content, rig.Contracts, definitionId!);
        float distance = MathF.Min(reading.Range * 0.5f, reading.Range);
        Assert.IsGreaterThan(0f, distance, "前提：武器射程必须 > 0（否则子弹活不过一帧）");

        rig.SpawnDummy(new Vector3(0f, 0f, distance), TeamId.Enemy, radius: 0.5f, height: 1f, hp: 1e6f);
        rig.Aim(hero, Vector3.UnitZ);

        Assert.IsTrue(rig.PullTrigger(hero).Success, "扳机必须能扣下去");
        int hits = rig.RunUntilFirstHit(120);
        Assert.IsGreaterThan(0, hits, "子弹必须真的飞过去命中靶子");

        // ③ 事件载荷必须逐项等于快照值。
        DamageLog events = rig.DamageEvents.DamageApplied;
        Assert.IsGreaterThanOrEqualTo(1, events.Count, "命中后必须发出 DamageApplied 事件");
        DamageApplied payload = events[0];

        Assert.AreEqual(expectedSlot, payload.EffectSlot,
            "事件里的 EffectSlot 必须等于武器契约 ImpactEffect 指向的槽位");
        Assert.IsGreaterThan(0f, payload.HitStopMs,
            "事件里的 HitStopMs 必须 > 0（来自 Effects 行，不是默认 0）");
        Assert.AreEqual(expectedEffect!.HitStopMs, payload.HitStopMs, 1e-4f,
            "HitStopMs 必须逐值来自 Effects 行");
        Assert.AreEqual(expectedEffect.ShakeIntensity, payload.ShakeIntensity, 1e-4f,
            "ShakeIntensity 必须逐值来自 Effects 行");
    }

    /// <summary>
    /// <b>表现订阅者读回载荷</b>：<see cref="CombatFeedbackDirector"/> 收到伤害事件后，
    /// 顿帧样本/最大值与特效样本都要被消费，且派发仍在命令队列清空之后（<c>afterFlush</c> 保持 true）。
    /// </summary>
    [TestMethod]
    public void CombatFeedbackDirector_ReadsHitPayloadAndKeepsAfterFlush()
    {
        // 直接驱动 EventBus：订阅方（CombatFeedbackDirector）是纯 C#，不需要宿主 AppEvents 的帧末队列。
        var bus = new EventBus();
        using var director = new CombatFeedbackDirector(bus, () => 0);

        const int effectSlot = 3; // 测试载荷里的槽位号（任意合法槽位，不是玩法数值）
        const float hitStopMs = 80f;
        const float shake = 0.6f;

        bus.Publish(new DamageApplied(default, default, 10f, false, DamageType.Kinetic,
            default, 0L, effectSlot, hitStopMs, shake));

        Assert.IsGreaterThanOrEqualTo(1, director.HitStopSamples,
            "每条伤害事件都应记一次顿帧样本");
        Assert.IsGreaterThan(0f, director.HitStopMax,
            "HitStopMax 必须读到载荷里的非零顿帧时长");
        Assert.IsGreaterThanOrEqualTo(1, director.EffectSamples,
            "EffectSlot != NoneSlot 时必须计入特效样本");
        Assert.IsGreaterThan(0f, director.ShakeMax,
            "ShakeMax 必须读到载荷里的非零震屏强度");
        Assert.IsTrue(director.SawAfterFlush,
            "事件派发必须仍在命令队列清空之后（afterFlush=True）");
        StringAssert.Contains(director.Summary, "hitStopMax=",
            "Summary 必须打印新字段（T36 探针 grep [Feedback] 的格式兼容）");
    }
}
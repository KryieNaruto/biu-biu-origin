using System;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Content.Factory;

/// <summary>
/// <b>攻击时序三段状态机测试</b>：把 <see cref="WeaponTriggerSystem"/> 挂进真实 <see cref="SystemPipeline"/>，
/// 验证「前摇 → 判定 → 后摇」真的由契约里的 <c>WindupTime</c> / <c>ActiveTime</c> / <c>RecoveryTime</c> 驱动。
/// <para>
/// <b>为什么必须有这组测试</b>：状态机接线错了不会报错，只会表现为「按下去没反应 / 一直不恢复 / 节奏不对」。
/// 本文件从意图一直量到 <see cref="WeaponState.FireRequested"/> 与 <see cref="WeaponState.Phase"/>。
/// 三段时长全为 0 时必须与改动前的射速节奏逐帧一致 —— 最后一条用例专门钉住这个回归。
/// </para>
/// </summary>
[TestClass]
public sealed class AttackTimelineTests
{
    private const float Dt = 1f / 60f;

    /// <summary>时序测试的最小世界：一把指定 Trigger 的武器实体 + 触发系统。</summary>
    private sealed class Rig
    {
        public World World = null!;
        public WeaponTriggerSystem Trigger = null!;
        public SystemPipeline Pipeline = null!;
        public Entity Shooter;

        public int FireBit => 1 << ((int)SkillSlot.PrimaryAttack - 1);

        /// <summary>本步之后的武器状态快照（含 Phase）。</summary>
        public WeaponState State => World.Get<WeaponState>(Shooter);

        public void SetIntent(bool pressed, bool held)
        {
            ref ActorIntent intent = ref World.Get<ActorIntent>(Shooter);
            intent.PressedMask = pressed ? (uint)FireBit : 0u;
            intent.HeldMask = held ? (uint)FireBit : 0u;
            intent.AimX = 0f;
            intent.AimY = 0f;
            intent.AimZ = 1f;
        }

        /// <summary>推进一步，返回本步武器是否授权开火（1/0）。</summary>
        public int Step(bool pressed, bool held)
        {
            SetIntent(pressed, held);
            Pipeline.ExecuteGroup(UpdateGroup.Update, Dt);
            World.Commands.Flush();
            return World.Get<WeaponState>(Shooter).FireRequested ? 1 : 0;
        }
    }

    private static Rig BuildRig(
        WeaponTrigger trigger,
        float fireDelay = 0.2f,
        float chargeTime = 1f,
        float windup = 0f,
        float active = 0f,
        float recovery = 0f,
        int ammoMax = WeaponState.AmmoUnlimited)
    {
        var index = new ContentIndex { Name = "attack-timeline-test" };

        var weapon = new WeaponContract(
            id: 101,
            defId: "weapon_under_test",
            objectDefId: ContentHash.Fnv1a32("weapon_under_test"),
            trigger: trigger,
            delivery: WeaponDelivery.Projectile,
            aim: WeaponAimKind.AimPoint,
            projectile: ContentRef.To("proj_under_test"),
            fireDelay: ValueSet.From(ValueRef.Literal(fireDelay)),
            chargeTime: ValueSet.From(ValueRef.Literal(chargeTime)),
            windupTime: ValueSet.From(ValueRef.Literal(windup)),
            activeTime: ValueSet.From(ValueRef.Literal(active)),
            recoveryTime: ValueSet.From(ValueRef.Literal(recovery)));

        index.RegisterObject(new ObjectArchetype(
            "weapon_under_test", ObjectCapability.Weapon, weaponContract: weapon));
        int weaponSlot = index.WeaponSlotOf("weapon_under_test");

        var world = new World(chunkCapacity: 64);
        Entity shooter = world.Create(
            new WeaponState
            {
                ContractSlot = weaponSlot,
                AmmoCurrent = ammoMax,
                AmmoMax = ammoMax,
                CooldownRemaining = 0f,
                ChargeElapsed = 0f,
                TeamLayer = TeamId.Player,
            },
            new Transform3 { Position = NVector3.Zero, Rotation = System.Numerics.Quaternion.Identity, Scale = NVector3.One },
            new Team { Value = TeamId.Player });
        world.Set(shooter, new ActorIntent());
        world.Commands.Flush();

        var triggerSystem = new WeaponTriggerSystem(index);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(triggerSystem, 0);

        return new Rig { World = world, Trigger = triggerSystem, Pipeline = pipeline, Shooter = shooter };
    }

    // ── 前摇：windup 未走完不得授权开火 ──

    [TestMethod]
    public void Windup_DelaysFireRequested()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, chargeTime: 0f, windup: 0.1f);

        int firstFire = -1;
        for (int i = 0; i < 15; i++)
        {
            int fired = rig.Step(pressed: i == 0, held: true);
            if (i < 5)
            {
                Assert.AreEqual(0, fired, "前摇期内第 " + i.ToString() + " 帧不应开火。");
            }
            if (fired == 1 && firstFire < 0)
            {
                firstFire = i;
            }
        }

        // 0.1 秒 ≈ 6 帧（dt=1/60），首次开火应落在第 5~7 帧。
        Assert.IsTrue(firstFire >= 5 && firstFire <= 7,
            "windup=0.1 时首次开火应在第 5~7 帧之间，实际第 " + firstFire.ToString() + " 帧。");
    }

    // ── 延迟随数据变化：改表即改节奏 ──

    [TestMethod]
    public void DataWindup_ChangesDelay()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, chargeTime: 0f, windup: 0.5f);

        int firstFire = -1;
        for (int i = 0; i < 40; i++)
        {
            if (rig.Step(pressed: i == 0, held: true) == 1)
            {
                firstFire = i;
                break;
            }
        }

        // 0.5 秒 ≈ 30 帧，证明延迟确实由数据驱动。
        Assert.IsTrue(firstFire >= 28 && firstFire <= 32,
            "windup=0.5 时首次开火应在第 28~32 帧之间，实际第 " + firstFire.ToString() + " 帧。");
    }

    // ── 后摇：判定/后摇期间不能重新起手 ──

    [TestMethod]
    public void Recovery_BlocksRetrigger()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, chargeTime: 0f, recovery: 0.2f);

        var fires = new System.Collections.Generic.List<int>();
        for (int i = 0; i < 60; i++)
        {
            if (rig.Step(pressed: i == 0, held: true) == 1)
            {
                fires.Add(i);
            }
        }

        Assert.IsTrue(fires.Count >= 2,
            "按住 1 秒、后摇 0.2 秒应至少开火 2 次，实际 " + fires.Count.ToString() + " 次。");
        int gap = fires[1] - fires[0];
        Assert.IsTrue(gap >= 11,
            "后摇 0.2 秒（约 12 帧）内不应重新起手，实际两次开火间隔 " + gap.ToString() + " 帧。");
    }

    // ── 回归：三段时长为 0 时与旧节奏逐帧一致 ──

    [TestMethod]
    public void ZeroTimings_PreserveOldCadence()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0.2f, chargeTime: 0f,
            windup: 0f, active: 0f, recovery: 0f);

        int total = 0;
        for (int i = 0; i < 60; i++)
        {
            total += rig.Step(pressed: i == 0, held: true);
        }

        Assert.AreEqual(5, total,
            "三段时序全 0 时，按住 1 秒 / 间隔 0.2 秒应恰好授权 5 次开火（与改动前一致），实际 " + total.ToString() + " 次。");
    }

    // ── 判定阶段持续 ActiveTime ──

    [TestMethod]
    public void ActivePhase_LastsActiveTime()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, chargeTime: 0f, active: 0.2f);

        // 起手那一帧进入判定；随后松开输入，避免判定结束后立刻重新起手掩盖窗口长度。
        rig.Step(pressed: true, held: true);
        int activeFrames = rig.State.Phase == AttackPhase.Active ? 1 : 0;

        for (int i = 0; i < 40; i++)
        {
            rig.Step(pressed: false, held: false);
            if (rig.State.Phase == AttackPhase.Active)
            {
                activeFrames++;
            }
        }

        // 0.2 秒 ≈ 12 帧。
        Assert.IsTrue(activeFrames >= 10 && activeFrames <= 14,
            "active=0.2 时判定阶段应持续约 12 帧（10~14），实际 " + activeFrames.ToString() + " 帧。");
    }

    // ── 后摇结束回到空闲 ──

    [TestMethod]
    public void Phase_ReturnsIdleAfterRecovery()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, chargeTime: 0f, recovery: 0.1f);

        rig.Step(pressed: true, held: true);
        Assert.AreEqual(AttackPhase.Recovery, rig.State.Phase,
            "active=0 时，开火当帧应已塌缩进后摇。");

        // 松手 12 帧（后摇 0.1 秒 ≈ 6 帧）后应回到空闲。
        for (int i = 0; i < 12; i++)
        {
            rig.Step(pressed: false, held: false);
        }

        Assert.AreEqual(AttackPhase.Idle, rig.State.Phase,
            "后摇走完后应回到空闲阶段。");
    }
}
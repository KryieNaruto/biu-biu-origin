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
/// <b>武器触发门控系统测试</b>：把 <see cref="WeaponTriggerSystem"/> 挂进真实 <see cref="SystemPipeline"/>，
/// 验证「表里填的 Trigger / FireDelay / ChargeTime 真的决定了武器这一帧授不授权开火」。
/// <para>
/// <b>为什么必须有这组测试</b>：规则函数（<c>WeaponFireRulesTests</c>）只证明纯函数正确，证明不了
/// 系统真的接上了；历史上这三列恰恰是「规则没写给谁看」。本文件从意图一直量到
/// <see cref="WeaponState.FireRequested"/> —— 那是 <c>SkillCastSystem</c> 唯一读取的字段。
/// </para>
/// </summary>
[TestClass]
public sealed class WeaponTriggerSystemTests
{
    private const float Dt = 1f / 60f;

    /// <summary>触发门控测试的最小世界：一把指定 Trigger 的武器实体 + 触发系统。</summary>
    private sealed class Rig
    {
        public World World = null!;
        public WeaponTriggerSystem Trigger = null!;
        public SystemPipeline Pipeline = null!;
        public Entity Shooter;

        public int FireBit => 1 << ((int)SkillSlot.PrimaryAttack - 1);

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
        int ammoMax = WeaponState.AmmoUnlimited)
    {
        var index = new ContentIndex { Name = "trigger-test" };

        var weapon = new WeaponContract(
            id: 101,
            defId: "weapon_under_test",
            objectDefId: ContentHash.Fnv1a32("weapon_under_test"),
            trigger: trigger,
            delivery: WeaponDelivery.Projectile,
            aim: WeaponAimKind.AimPoint,
            projectile: ContentRef.To("proj_under_test"),
            fireDelay: ValueSet.From(ValueRef.Literal(fireDelay)),
            chargeTime: ValueSet.From(ValueRef.Literal(chargeTime)));

        // 本系统只查武器表（ContractSlot → WeaponContract），不需要子弹契约。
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
        // World.Create 最多三组件，ActorIntent 用 Set 补上（结构化变更仍在 Flush 前，安全）。
        world.Set(shooter, new ActorIntent());
        world.Commands.Flush();

        var triggerSystem = new WeaponTriggerSystem(index);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(triggerSystem, 0);

        return new Rig { World = world, Trigger = triggerSystem, Pipeline = pipeline, Shooter = shooter };
    }

    // ── Auto：按住按 FireDelay 连射 ──

    [TestMethod]
    public void Auto_Held_FiresAtFireInterval()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0.2f);

        // 60 帧 ≈ 1 秒；间隔 0.2 秒 → 第 0/12/24/36/48 帧开火，共 5 次。
        int total = 0;
        for (int i = 0; i < 60; i++)
        {
            total += rig.Step(pressed: i == 0, held: true);
        }

        Assert.AreEqual(5, total,
            "Auto 武器按住 1 秒、间隔 0.2 秒应恰好授权 5 次开火，实际 " + total.ToString() + " 次。");
    }

    // ── Semi：按住按 FireInterval 连发（与 Auto 同节奏） ──

    [TestMethod]
    public void Semi_Held_FiresAtFireInterval()
    {
        Rig rig = BuildRig(WeaponTrigger.Semi, fireDelay: 0.2f);

        // 60 帧 ≈ 1 秒；间隔 0.2 秒 → 第 0/12/24/36/48 帧开火，共 5 次。
        int total = 0;
        for (int i = 0; i < 60; i++)
        {
            total += rig.Step(pressed: i == 0, held: true);
        }

        Assert.AreEqual(5, total,
            "Semi 武器按住 1 秒、间隔 0.2 秒应授权 5 次开火（长按连发），实际 " + total.ToString() + " 次。");
    }

    // ── Charge：按住蓄满即自动释放，继续按住自动重新蓄力 ──

    [TestMethod]
    public void Charge_Held_AutoFiresWhenFull_AndRecharges()
    {
        Rig rig = BuildRig(WeaponTrigger.Charge, fireDelay: 0.1f, chargeTime: 1f);

        // 3 秒（180 帧）：蓄满 1 秒自动释放，之后继续按住自动重新蓄力 → 至少再释放一次。
        int shots = 0;
        for (int i = 0; i < 180; i++)
        {
            shots += rig.Step(pressed: i == 0, held: true);
        }

        Assert.IsTrue(shots >= 2,
            "Charge 武器按住 3 秒（蓄满 1 秒自动释放 + 自动重新蓄力）应至少授权 2 次开火，实际 " + shots.ToString() + " 次。");

        // 松手仍然可以打出蓄好的那一发（提前松手路径保留）。
        Rig rig2 = BuildRig(WeaponTrigger.Charge, fireDelay: 0.1f, chargeTime: 1f);
        int heldShots = 0;
        for (int i = 0; i < 20; i++)
        {
            heldShots += rig2.Step(pressed: i == 0, held: true);
        }
        Assert.AreEqual(0, heldShots, "蓄力未满时不应开火，实际 " + heldShots.ToString() + " 次");
        int onRelease = rig2.Step(pressed: false, held: false);
        Assert.AreEqual(1, onRelease, "松开蓄力键应当恰好授权 1 次开火，实际 " + onRelease.ToString() + " 次");
    }

    // ── 冷却真的在门控 ──

    [TestMethod]
    public void Cooldown_BlocksUntilElapsed()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0.5f);

        int first = rig.Step(pressed: true, held: true);
        Assert.AreEqual(1, first, "首帧应按住即开火");

        int duringCooldown = 0;
        for (int i = 0; i < 10; i++)
        {
            duringCooldown += rig.Step(pressed: false, held: true);
        }

        Assert.AreEqual(0, duringCooldown,
            "0.5 秒冷却内按住 10 帧（约 0.17 秒）不应授权开火，实际 " + duringCooldown.ToString() + " 次");
    }

    // ── 有限弹药：打空后即使无冷却也打不出 ──

    [TestMethod]
    public void FiniteAmmo_EmptyBlocks()
    {
        Rig rig = BuildRig(WeaponTrigger.Auto, fireDelay: 0f, ammoMax: 1);

        int total = 0;
        for (int i = 0; i < 10; i++)
        {
            total += rig.Step(pressed: false, held: true);
        }

        Assert.AreEqual(1, total, "弹夹只有 1 发时最多授权 1 次开火，实际 " + total.ToString() + " 次");
        Assert.AreEqual(0, rig.World.Get<WeaponState>(rig.Shooter).AmmoCurrent, "打空后弹药应为 0");
    }
}
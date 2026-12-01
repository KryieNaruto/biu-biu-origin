using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Core.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>近战扇形判定测试</b>：把 <see cref="MeleeArcSystem"/> 挂进真实 <see cref="World"/> + <see cref="SystemPipeline"/>，
/// 从「武器契约 + <see cref="WeaponState"/> + <see cref="SkillState.MeleeCastPending"/>」一路量到
/// <see cref="HitBuffer"/> 里真的出现了命中记录。
/// <para>
/// <b>为什么必须走完整管线而不是直接调私方法</b>：本任务修的就是「近战挥出去没有伤害」这条接线。
/// 规则算对了、系统没接上，测试照样全绿 —— 而这正是历史上反复出事的形状。
/// </para>
/// <para>
/// 用例里的数字（伤害 24 / 射程 2.4 / 扇形 10° / 判定半径 1.2 / 目标距离 1.5）是<b>测试输入</b>，
/// 不是玩法常量：它们只存在于本文件的台架构造里，运行期数值仍全部来自武器契约。
/// </para>
/// </summary>
[TestClass]
public sealed class MeleeArcTests
{
    private const float Dt = 1f / 60f;

    /// <summary>最小台架：一个近战攻击者 + 正前方目标 + 正后方目标 + 真实管线。</summary>
    private sealed class Rig
    {
        public World World = null!;
        public HitBuffer Hits = null!;
        public SystemPipeline Pipeline = null!;
        public Entity Attacker;
        public Entity Front;
        public Entity Back;

        /// <summary>推进一步固定步（与宿主 FixedUpdate 同口径）。</summary>
        public void Step()
        {
            Pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
            World.Commands.Flush();
        }
    }

    /// <summary>数值读取桩：暴击率恒 0（不暴击）、暴击倍率 1，其余属性回落到调用方给的默认值。</summary>
    private sealed class StubStatReader : IActorStatReader
    {
        public float Read(Entity entity, StatId stat, float fallback) => stat switch
        {
            StatId.CritChance => 0f,
            StatId.CritMultiplier => 1f,
            _ => fallback,
        };

        public bool HasStats(Entity entity) => true;
    }

    /// <summary>构造台架；阶段 / 待结算标志 / 死亡状态可配，用于覆盖各条跳过分支。</summary>
    private static Rig BuildRig(
        AttackPhase phase = AttackPhase.Active,
        bool pending = true,
        bool attackerDead = false,
        bool frontDead = false)
    {
        var index = new ContentIndex { Name = "melee-arc-test" };

        var weapon = new WeaponContract(
            id: 101,
            defId: "weapon_melee_under_test",
            objectDefId: ContentHash.Fnv1a32("weapon_melee_under_test"),
            delivery: WeaponDelivery.Melee,
            damageType: DamageType.Kinetic,
            damage: ValueSet.From(ValueRef.Literal(24f)),
            range: ValueSet.From(ValueRef.Literal(2.4f)),
            spreadDegrees: ValueSet.From(ValueRef.Literal(10f)),
            hitRadius: ValueSet.From(ValueRef.Literal(1.2f)));

        index.RegisterObject(new ObjectArchetype(
            "weapon_melee_under_test", ObjectCapability.Weapon, weaponContract: weapon));
        int weaponSlot = index.WeaponSlotOf("weapon_melee_under_test");

        var world = new World(chunkCapacity: 64);

        // 一次 Create 最多三组件；其余用 Set 补（Flush 之前仍是装配期，安全）。
        Entity attacker = world.Create(
            new WeaponState
            {
                ContractSlot = weaponSlot,
                Phase = phase,
                ActiveDirection = new Vector3(0f, 0f, 1f),
                MeleeHitDone = false,
            },
            new Transform3
            {
                Position = Vector3.Zero,
                Rotation = Quaternion.Identity,
                Scale = Vector3.One,
            },
            new Team { Value = TeamId.Player });
        world.Set(attacker, new SkillState
        {
            LoadoutSlot = 0,
            RequestedSlot = SkillSlot.PrimaryAttack,
            MeleeCastPending = pending,
        });
        world.Set(attacker, new DeathState { IsDead = attackerDead });

        Entity front = CreateTarget(world, new Vector3(0f, 0f, 1.5f), frontDead);
        Entity back = CreateTarget(world, new Vector3(0f, 0f, -1.5f), dead: false);

        world.Commands.Flush();

        var hits = new HitBuffer();
        var system = new MeleeArcSystem(index, hits, new StubStatReader(), new DeterministicRandom(1));
        var pipeline = new SystemPipeline(world);
        pipeline.Add(system, 0);
        pipeline.Build();

        return new Rig
        {
            World = world,
            Hits = hits,
            Pipeline = pipeline,
            Attacker = attacker,
            Front = front,
            Back = back,
        };
    }

    /// <summary>造一个可被命中的目标（受击状态 + 形状 + 阵营 + 位置 [+ 死亡]）。</summary>
    private static Entity CreateTarget(World world, Vector3 at, bool dead)
    {
        Entity target = world.Create(
            new IncomingDamage
            {
                InvulnerableRemaining = 0f,
                KnockbackResistance = 0f,
                LastAttacker = Entity.None,
            },
            new Hurtbox { Radius = 0.4f, Height = 1.2f },
            new Team { Value = TeamId.Enemy });
        world.Set(target, new Transform3
        {
            Position = at,
            Rotation = Quaternion.Identity,
            Scale = Vector3.One,
        });
        if (dead)
        {
            world.Set(target, new DeathState { IsDead = true });
        }
        return target;
    }

    [TestMethod]
    public void FrontTarget_IsHit_BackTarget_IsNot()
    {
        Rig rig = BuildRig();

        rig.Step();

        Assert.AreEqual(1, rig.Hits.Count, "一次挥击只应产生一条命中记录（前方命中、背后不中）");
        HitRecord record = rig.Hits.Records[0];
        Assert.AreEqual(rig.Front.Index, record.Target.Index, "命中的必须是正前方目标");
        Assert.AreEqual(rig.Front.Generation, record.Target.Generation, "命中的必须是正前方目标（世代号）");
        Assert.AreEqual(24f, record.Damage, 1e-4f, "伤害应来自武器契约，而不是代码里的常量");
        Assert.IsFalse(record.Critical, "暴击率为 0 时不应暴击");
    }

    [TestMethod]
    public void OneSwing_HitsOnce()
    {
        Rig rig = BuildRig();

        for (int step = 0; step < 5; step++)
        {
            rig.Step();
        }

        Assert.AreEqual(1, rig.Hits.Count, "同一次挥击跨多个固定步只能结算一次");
    }

    [TestMethod]
    public void PendingIsCleared_AfterSwing()
    {
        Rig rig = BuildRig();

        rig.Step();

        SkillState state = rig.World.Get<SkillState>(rig.Attacker);
        Assert.IsFalse(state.MeleeCastPending, "挥击消费后必须清掉持久标志，否则下一次攻击会重复命中");
    }

    [TestMethod]
    public void WindupPhase_ProducesNoHit()
    {
        Rig rig = BuildRig(phase: AttackPhase.Windup, pending: true);

        rig.Step();

        Assert.AreEqual(0, rig.Hits.Count, "前摇阶段不应产生任何命中");
        SkillState state = rig.World.Get<SkillState>(rig.Attacker);
        Assert.IsFalse(state.MeleeCastPending, "判定窗口已过期的待结算标志必须被清理");
    }

    [TestMethod]
    public void DeadAttacker_ProducesNoHit()
    {
        Rig rig = BuildRig(attackerDead: true);

        rig.Step();

        Assert.AreEqual(0, rig.Hits.Count, "已死的攻击者不应再造成伤害");
    }

    [TestMethod]
    public void DeadTarget_IsSkipped()
    {
        Rig rig = BuildRig(frontDead: true);

        rig.Step();

        Assert.AreEqual(0, rig.Hits.Count, "已死目标不应被近战再次命中");
    }

    [TestMethod]
    public void NoPending_ProducesNoHit()
    {
        Rig rig = BuildRig(pending: false);

        rig.Step();

        Assert.AreEqual(0, rig.Hits.Count, "没有近战施放请求时不应出手");
    }
}
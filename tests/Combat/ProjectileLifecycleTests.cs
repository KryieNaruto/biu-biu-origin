using System;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>子弹生命周期测试</b>（原 <c>ProjectileTests</c>）。
/// <para>
/// <b>2026-11-11 的搬迁（ARCH §26.5）</b>：原文件测的是 hero-1 的 <c>Game.Combat.Projectile</c> +
/// <c>ProjectileSystem</c>（推进 + 三条死法 + 直接投递销毁命令）。那套组件已被能力组合取代：
/// </para>
/// <list type="bullet">
/// <item>推进 → <see cref="ProjectileMotionSystem"/>（读 <see cref="ProjectileMotion"/> + <see cref="Lifespan"/>）；</item>
/// <item>寿命递减 → <see cref="LifespanSystem"/>（唯一递减方，不再与推进系统抢）；</item>
/// <item>到期 → **写 <see cref="DeathState"/>，不直接销毁**（§26.12-B2：死亡与销毁是两件事）。</item>
/// </list>
/// <para>
/// <b>断言的语义没有放松</b>：原来是"飞到射程后实体消失"，现在是"飞到射程后被判定死亡且只判定一次"。
/// 后者更强 —— 原来的写法无法区分"被打死"与"飞到期"，也测不出"重复判定"。
/// </para>
/// </summary>
[TestClass]
public sealed class ProjectileLifecycleTests
{
    private const float Dt = 1f / 60f;

    /// <summary>固定随机源（本文件不依赖随机）。</summary>
    private sealed class FixedRandom : IRandomProvider
    {
        public int NextInt(int minInc, int maxExc) => minInc;

        public float NextFloat() => 0.5f;

        public IRandomProvider Fork(int salt) => this;
    }

    private static readonly FixedRandom Random = new FixedRandom();

    /// <summary>造一颗"数据合法"的子弹（数值全部显式给，不依赖英雄数据表）。</summary>
    private static Entity SpawnBullet(
        World world,
        Vector3 at,
        Vector3 direction,
        float speed,
        float range,
        float lifetimeSeconds)
    {
        Vector3 forward = Vector3.Normalize(direction);
        Quaternion rotation = Quaternion.CreateFromAxisAngle(
            Vector3.UnitY,
            MathF.Atan2(forward.X, forward.Z)); // 与 MoveAimSystem.LookTowards 同一约定：+Z 为前方

        Entity entity = world.Create(
            new Transform3 { Position = at, Rotation = rotation, Scale = Vector3.One },
            new Velocity { Linear = forward * speed, Angular = Vector3.Zero },
            new ProjectileMotion
            {
                Mode = ProjectileMotionKind.Straight,
                BaseSpeed = speed,
                RangeMeters = range,
                LaunchDirection = forward,
            });
        world.Set(entity, new Team { Value = TeamId.Player });
        world.Set(entity, new Hurtbox { Radius = 0.1f, Height = 0f });
        world.Set(entity, new DamageProfile
        {
            Amount = 1f,
            Type = DamageType.Kinetic,
            CriticalMultiplier = 1f,
            SourceWeaponSlot = DamageProfile.NoSourceWeapon,
            // 不播命中表现。default 的 0 是特效表合法槽位，必须显式写 NoneSlot（红线 15）。
            EffectSlot = ContentIndex.NoneSlot,
            HitStopMs = 0f,
            ShakeIntensity = 0f,
        });
        world.Set(entity, new Lifespan
        {
            RemainingSeconds = lifetimeSeconds,
            TotalSeconds = lifetimeSeconds,
            ExpireCause = DeathCause.Expired,
        });
        world.Set(entity, DeathResolution.Alive(entity));
        world.Commands.Flush();
        return entity;
    }

    [TestMethod]
    public void Projectile_SpawnsAtCasterWithAimDirection()
    {
        // 需求 4 的第一条硬要求：子弹的初始方向 == 玩家的瞄准方向（打歪了这条就红）。
        using var world = new World();
        Vector3 aim = Vector3.Normalize(new Vector3(1f, 0f, -1f));
        Entity bullet = SpawnBullet(world, new Vector3(2f, 0f, 3f), aim, speed: 20f, range: 50f, lifetimeSeconds: 5f);

        Assert.AreEqual(new Vector3(2f, 0f, 3f), world.Get<Transform3>(bullet).Position, "子弹必须从施放者位置出发");

        Vector3 forward = Vector3.Transform(Vector3.UnitZ, world.Get<Transform3>(bullet).Rotation);
        Assert.AreEqual(aim.X, forward.X, 1e-5f, $"子弹初始朝向的 X 分量必须等于瞄准方向（实际 {forward}）");
        Assert.AreEqual(aim.Z, forward.Z, 1e-5f, $"子弹初始朝向的 Z 分量必须等于瞄准方向（实际 {forward}）");
        Assert.AreEqual(0f, forward.Y, 1e-5f, "俯视角：子弹不应有竖直分量");
    }

    [TestMethod]
    public void Projectile_FliesStraightAlongItsFacing()
    {
        using var world = new World();
        var pipeline = new SystemPipeline(world);
        var motions = NewMotionSystem(world);
        pipeline.Add(motions, 0);
        pipeline.Add(new LifespanSystem(), 1);
        pipeline.Build();

        const float speed = 12f;
        Vector3 start = new Vector3(-4f, 0f, 1f);
        Entity bullet = SpawnBullet(world, start, Vector3.UnitX, speed, range: 100f, lifetimeSeconds: 10f);

        const int frames = 30;
        for (int f = 0; f < frames; f++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }

        Vector3 moved = world.Get<Transform3>(bullet).Position - start;
        float expected = speed * Dt * frames;

        Assert.AreEqual(expected, moved.X, 1e-3f, $"沿 +X 飞行的距离必须是 速度×时间（实际 {moved.X}）");
        Assert.AreEqual(0f, moved.Z, 1e-4f, "子弹不拐弯");
        Assert.AreEqual(0f, moved.Y, 1e-4f, "子弹不下坠（没有穿模的重力模型）");
        Assert.AreEqual(0, motions.ExpiredLastFrame, "尚未到期不应有到期");
        Assert.AreEqual(frames, motions.TotalAdvanced, "这颗子弹每一步都应被推进");
        Assert.IsFalse(world.Get<DeathState>(bullet).IsDead, "未到射程/寿命的子弹不该被判死");
    }

    [TestMethod]
    public void Projectile_DiesExactlyOnceAtRange()
    {
        // 射程到就判死，并且只判一次（重复判死会让击杀统计 / 掉落 / 特效订阅者收到两次）。
        using var world = new World();
        var pipeline = new SystemPipeline(world);
        var motions = NewMotionSystem(world);
        pipeline.Add(motions, 0);
        pipeline.Add(new LifespanSystem(), 1);
        pipeline.Build();

        const float speed = 10f;
        const float range = 5f; // 0.5 秒飞完
        Entity bullet = SpawnBullet(world, Vector3.Zero, Vector3.UnitZ, speed, range, lifetimeSeconds: 30f);

        int framesToExpire = (int)MathF.Ceiling(range / speed / Dt) + 4;
        for (int f = 0; f < framesToExpire; f++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }

        DeathState death = world.Get<DeathState>(bullet);
        Assert.IsTrue(death.IsDead, $"飞到射程 {range}m 后子弹必须被判定死亡");
        Assert.AreEqual(DeathCause.Expired, death.Cause, "死因必须是 Expired（射程/寿命到期）");
        Assert.AreEqual(1, death.DiedStep, "步计数从 1 起且只写一次");

        // 再推 10 帧：**仍是同一个终态**（不被重复改写）。
        for (int f = 0; f < 10; f++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }
        DeathState again = world.Get<DeathState>(bullet);
        Assert.AreEqual(DeathCause.Expired, again.Cause, "重复推进不得改写死亡原因");
        Assert.AreEqual(1, again.DiedStep, "重复推进不得改写死亡步数");
    }

    [TestMethod]
    public void Projectile_RangeAndLifetimeAreIndependentCriteria()
    {
        // 契约 §3.1：射程与寿命"先到的那个"生效。
        //  ① 射程远、寿命短 → 由 LifespanSystem 判死；
        //  ② 射程短、寿命长 → 由射程判死，且寿命仍有余量（证明判据是射程，不是寿命）。
        using (var world = new World())
        {
            var pipeline = new SystemPipeline(world);
            var motions = NewMotionSystem(world);
            pipeline.Add(motions, 0);
            pipeline.Add(new LifespanSystem(), 1);
            pipeline.Build();

            Entity shortLived = SpawnBullet(world, Vector3.Zero, Vector3.UnitZ, speed: 10f, range: 1000f, lifetimeSeconds: 0.1f);

            for (int f = 0; f < 30 && !world.Get<DeathState>(shortLived).IsDead; f++)
            {
                pipeline.Execute(Dt);
                world.Commands.Flush();
            }

            DeathState death = world.Get<DeathState>(shortLived);
            Assert.IsTrue(death.IsDead, "寿命先到也必须判死");
            Assert.AreEqual(DeathCause.Expired, death.Cause, "寿命到期的死因是 Expired");

            float traveled = world.Get<ProjectileMotion>(shortLived).Traveled;
            Assert.IsLessThan(1000f, traveled, "寿命先到时不该飞完全程射程");
        }

        using (var world = new World())
        {
            var pipeline = new SystemPipeline(world);
            var motions = NewMotionSystem(world);
            pipeline.Add(motions, 0);
            pipeline.Add(new LifespanSystem(), 1);
            pipeline.Build();

            Entity longLived = SpawnBullet(world, Vector3.Zero, Vector3.UnitZ, speed: 10f, range: 2f, lifetimeSeconds: 30f);

            for (int f = 0; f < 60 && !world.Get<DeathState>(longLived).IsDead; f++)
            {
                pipeline.Execute(Dt);
                world.Commands.Flush();
            }

            DeathState death = world.Get<DeathState>(longLived);
            Assert.IsTrue(death.IsDead, "射程先到也必须判死");
            Assert.IsGreaterThan(0f, world.Get<Lifespan>(longLived).RemainingSeconds,
                "射程判死时寿命必须还有余量（否则说明射程判据没生效、全靠寿命）");
        }
    }

    [TestMethod]
    public void Projectile_ExpiredEntityIsReclaimed()
    {
        // 到期只置死、不销毁会让死弹永久滞留（弹道残影 + 实体数单调上涨）。
        // 本用例钉住：射程到期被判死后，回收系统让实体真正离开世界。
        using var world = new World();
        var pipeline = new SystemPipeline(world);
        pipeline.Add(NewMotionSystem(world), 0);
        pipeline.Add(new LifespanSystem(), 1);
        pipeline.Add(new TransientReclaimSystem(), 2);
        pipeline.Build();

        Entity bullet = SpawnBullet(world, Vector3.Zero, Vector3.UnitZ, speed: 10f, range: 5f, lifetimeSeconds: 30f);
        Assert.IsTrue(world.IsAlive(bullet), "前置：刚生成的子弹必须活着");

        const float speed = 10f;
        const float range = 5f;
        int framesToExpireAndReclaim = (int)MathF.Ceiling(range / speed / Dt) + 8;
        for (int f = 0; f < framesToExpireAndReclaim; f++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }

        Assert.IsFalse(world.IsAlive(bullet),
            "射程到期并被判死后，实体必须被回收系统销毁（否则死弹永久滞留 → 弹道残影）");
    }

    /// <summary>
    /// 建一个只用于推进的 <see cref="ProjectileMotionSystem"/>。
    /// <para>
    /// 它需要一个 <c>EcsObjectFactory</c> 来处理"到期派生产物"，但本文件的契约都是 <c>OnExpire = None</c>，
    /// 所以这里给一个空内容索引即可（派生路径不会被走到）。
    /// </para>
    /// </summary>
    private static ProjectileMotionSystem NewMotionSystem(World world)
    {
        var emptyIndex = new ContentIndex { Name = "lifecycle-test" };
        var registry = new ContentRegistry(emptyIndex);
        var factory = new Game.Combat.Factory.EcsObjectFactory(
            new Game.Combat.Factory.ContentSpawner(world, emptyIndex, Random), emptyIndex, registry, Random);
        return new ProjectileMotionSystem(emptyIndex, factory);
    }
}

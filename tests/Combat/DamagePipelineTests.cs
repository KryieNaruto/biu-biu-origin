using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Skills;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>T37 伤害管线回归</b>：暴击快照 / 类型抗性 / 修正链顺序 / 致死回收 / 开火快照类型。
/// <para>
/// 这一组用例钉的是「伤害在哪一步乘、在哪一步查、由谁清缓冲」——这些形状一旦错位不会报错，
/// 只会表现为"同一发子弹伤害翻倍""能量弹按物理抗性算""尸体永不消失"这类静默失效。
/// </para>
/// </summary>
[TestClass]
public sealed class DamagePipelineTests
{
    private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率约定），不是玩法数值

    /// <summary>
    /// <b>暴击只在结算时乘一次</b>：<see cref="CritSnapshotModifier"/> 只消费快照里的倍率，
    /// 不重掷、不改写快照本身。开火时若已经乘过，这里再乘一次就是双算。
    /// </summary>
    [TestMethod]
    public void CritSnapshot_AppliesSnapshotMultiplier_WithoutReroll()
    {
        var modifier = new CritSnapshotModifier();
        var stats = new StatMap();
        Entity target = new Entity(1, 1);

        var crit = new DamageContext(target, DamageType.Kinetic, critical: true, criticalMultiplier: 2f);
        float first = modifier.Apply(in crit, 10f, stats);
        float second = modifier.Apply(in crit, 10f, stats);

        Assert.AreEqual(20f, first, 1e-4f,
            "暴击快照应把 10 × 2 一次性乘成 20；漏乘会让暴击形同虚设");
        Assert.AreEqual(first, second, 1e-4f,
            "同一份快照连续应用必须得到同一结果 —— 修正环节不许重掷骰子（否则回放会漂移）");

        var normal = new DamageContext(target, DamageType.Kinetic, critical: false, criticalMultiplier: 2f);
        Assert.AreEqual(10f, modifier.Apply(in normal, 10f, stats), 1e-4f,
            "非暴击时倍率不得生效：快照里的 Critical 才是唯一判据");

        var weak = new DamageContext(target, DamageType.Kinetic, critical: true, criticalMultiplier: 1f);
        Assert.AreEqual(10f, modifier.Apply(in weak, 10f, stats), 1e-4f,
            "倍率 <= 1 视为无加成，不能拿来放大或反向伤害");
    }

    /// <summary>
    /// <b>每种伤害类型查自己的抗性</b>：Kinetic/Energy/Fire 映射到三个独立 StatId，
    /// 不允许"配了能量抗性，物理弹也跟着减伤"。
    /// </summary>
    [TestMethod]
    public void ResistanceModifier_MapsEachDamageTypeToItsOwnStat()
    {
        var modifier = new ResistanceModifier();
        var stats = new StatMap();
        Entity target = new Entity(2, 1);

        stats[StatId.ResistKinetic] = 0.5f;
        stats[StatId.ResistEnergy] = 0.25f;
        stats[StatId.ResistFire] = 1f;

        Assert.AreEqual(50f, modifier.Apply(Context(target, DamageType.Kinetic), 100f, stats), 1e-4f,
            "物理抗性 0.5 应只作用于 Kinetic：100 → 50");
        Assert.AreEqual(75f, modifier.Apply(Context(target, DamageType.Energy), 100f, stats), 1e-4f,
            "能量抗性 0.25 应只作用于 Energy：100 → 75（不能读到物理那一档）");
        Assert.AreEqual(0f, modifier.Apply(Context(target, DamageType.Fire), 100f, stats), 1e-4f,
            "抗性 >= 1 是完全免疫，必须归 0 —— 绝不允许出现负伤害（那等于治疗）");

        Assert.AreEqual(100f, modifier.Apply(Context(target, DamageType.None), 100f, stats), 1e-4f,
            "无类型伤害不过任何抗性");

        stats[StatId.ResistKinetic] = -0.5f;
        Assert.AreEqual(150f, modifier.Apply(Context(target, DamageType.Kinetic), 100f, stats), 1e-4f,
            "负抗性 = 易伤：100 应被放大到 150");
    }

    /// <summary>
    /// <b>默认修正链顺序是玩法契约</b>：暴击快照(100) → 类型抗性(200) → 护甲(300)。
    /// 顺序由 <see cref="IDamageModifier.Order"/> 决定，不靠注册顺序。
    /// </summary>
    [TestMethod]
    public void DefaultChain_RunsInAscendingOrder()
    {
        var system = new DamageResolutionSystem(new HitBuffer(), new NullEventSink(), new StatMap());

        int[] orders = system.Modifiers.Select(m => m.Order).ToArray();
        CollectionAssert.AreEqual(
            new[] { CritSnapshotModifier.PipelineOrder, ResistanceModifier.PipelineOrder, ArmorModifier.PipelineOrder },
            orders,
            "修正链必须按 Order 升序装配：先暴击、再抗性、最后护甲");

        Assert.IsInstanceOfType<CritSnapshotModifier>(system.Modifiers[0],
            "第一环必须是暴击快照（开火时已掷好的骰子只在此处搬运）");
        Assert.IsInstanceOfType<ResistanceModifier>(system.Modifiers[1],
            "第二环必须是类型抗性（读目标数值包）");
        Assert.IsInstanceOfType<ArmorModifier>(system.Modifiers[2],
            "第三环必须是护甲（与 HUD 共用 ArmorFormula）");
    }

    /// <summary>
    /// <b>通过真实结算系统走完整链</b>：一条暴击 + 抗性的命中，最终扣血 = 基础 × 暴击倍率 × (1 - 抗性)。
    /// <para>
    /// <b>HitBuffer 清理写法</b>：第一发结算完先断言，再显式 <c>Hits.Clear()</c>，然后才追加第二发。
    /// 结算系统本身<u>不</u>清缓冲（唯一清空方是表现层的 ImpactEventSystem），若不清，第二帧会把第一发
    /// 再结算一次 —— 那是共享缓冲的固有语义，不是本用例要验的东西。
    /// </para>
    /// </summary>
    [TestMethod]
    public void LethalPipeline_AppliesCritThenResist_ThroughRealResolutionSystem()
    {
        using var rig = new CombatChainRig();

        Entity dummy1 = rig.SpawnDummy(Vector3.Zero, TeamId.Enemy, 0.5f, 1.8f, 2000f);
        rig.Views[dummy1] = new FlatStatView((StatId.ResistKinetic, 0.5f));
        rig.Hits.Add(new HitRecord(
            Entity.None, -1, 0, dummy1, Vector3.Zero,
            1000f, true, DamageType.Kinetic, DamageProfile.NoSourceWeapon, 1, 2f));

        rig.Damage.Tick(Dt);
        rig.World.Commands.Flush();

        Assert.AreEqual(1000f, rig.World.Get<Health>(dummy1).Current, 1e-3f,
            "暴击 1000×2=2000，再按 0.5 物理抗性减半 = 1000；扣血必须由真实结算系统一次算对");

        // 共享缓冲只有表现层会清；用例手动清，避免第二发把第一发再结算一次。
        rig.Hits.Clear();

        Entity dummy2 = rig.SpawnDummy(new Vector3(1f, 0f, 0f), TeamId.Enemy, 0.5f, 1.8f, 2000f);
        rig.Views[dummy2] = new FlatStatView((StatId.ResistEnergy, 0.25f));
        rig.Hits.Add(new HitRecord(
            Entity.None, -1, 0, dummy2, Vector3.Zero,
            1000f, false, DamageType.Energy, DamageProfile.NoSourceWeapon, 1, 1f));

        rig.Damage.Tick(Dt);
        rig.World.Commands.Flush();

        Assert.AreEqual(1250f, rig.World.Get<Health>(dummy2).Current, 1e-3f,
            "非暴击能量弹 1000 × (1-0.25) = 750，目标 2000 → 1250（不得误读物理抗性或暴击倍率）");
    }

    /// <summary>
    /// <b>致死 → 写 CorpseDelay → 延迟回收</b>：伤害致死只置死并挂回收倒计时，
    /// 倒计时走完才由 <see cref="TransientReclaimSystem"/> 销毁 —— 尸体不会当帧消失，也不会永远留着。
    /// <para>
    /// <b>HitBuffer 清理写法</b>：本用例<u>不</u>逐帧清缓冲。目标死亡后
    /// <see cref="DamageResolutionSystem"/> 对同一条记录走「目标已死」分支并计数忽略，重放是无害的；
    /// 等实体被销毁后 <c>TryGet</c> 失败同样被忽略。刻意保持缓冲原样，正好顺带钉住这条幂等语义。
    /// </para>
    /// </summary>
    [TestMethod]
    public void LethalHit_WritesCorpseDelay_AndReclaimDestroysAfterIt()
    {
        var world = new World(chunkCapacity: 64);
        var stats = new StatMap();
        stats[StatId.CorpseDelay] = 0.5f;

        var hits = new HitBuffer();
        var damage = new DamageResolutionSystem(hits, new NullEventSink(), stats);
        var lifespan = new LifespanSystem();
        var reclaim = new TransientReclaimSystem();

        var pipeline = new SystemPipeline(world);
        pipeline.Add(damage, 0);
        pipeline.Add(lifespan, 100);
        pipeline.Add(reclaim, 200);
        pipeline.Build();

        Entity target = world.Create(
            new Health { Current = 100f, Max = 100f },
            DeathResolution.Alive(Entity.None),
            new IncomingDamage { KnockbackResistance = 0f, LastAttacker = Entity.None });

        hits.Add(new HitRecord(
            Entity.None, -1, 0, target, Vector3.Zero,
            500f, false, DamageType.Kinetic, DamageProfile.NoSourceWeapon, 1, 1f));

        pipeline.Execute(Dt);
        world.Commands.Flush();

        Assert.IsTrue(world.TryGet<DeathState>(target, out DeathState death) && death.IsDead,
            "致命伤害必须通过 DeathResolution 置死");
        Assert.IsTrue(world.TryGet<Lifespan>(target, out Lifespan life),
            "致死时必须按目标数值包的 CorpseDelay 写入 Lifespan（复用唯一回收链）");
        Assert.AreEqual(0.5f, life.RemainingSeconds, 1e-4f,
            "回收倒计时的初值必须等于 CorpseDelay");

        for (int i = 0; i < 10; i++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }

        Assert.IsTrue(world.IsAlive(target),
            "CorpseDelay 还没走完时尸体必须留在场上（否则死亡表现来不及播放）");

        for (int i = 0; i < 40; i++)
        {
            pipeline.Execute(Dt);
            world.Commands.Flush();
        }

        Assert.IsFalse(world.IsAlive(target),
            "CorpseDelay 走完后 TransientReclaimSystem 必须销毁尸体，不能永久滞留");
    }

    /// <summary>
    /// <b>开火快照带武器契约的伤害类型</b>：技能生成的 <see cref="DamageProfile.Type"/> 必须来自契约，
    /// 不能硬编码 Kinetic —— 否则能量武器打出去会按物理抗性结算。
    /// </summary>
    [TestMethod]
    public void FireProjectileSkill_SnapshotsWeaponDamageType()
    {
        var world = new World(chunkCapacity: 64);
        var index = new ContentIndex { Name = "damage-pipeline-test" };

        var contract = new WeaponContract(
            id: 1,
            defId: "energy_test",
            objectDefId: ContentHash.Fnv1a32("energy_test"),
            damageType: DamageType.Energy,
            damage: ValueSet.From(ValueRef.Literal(42f)),
            speed: ValueSet.From(ValueRef.Literal(10f)),
            range: ValueSet.From(ValueRef.Literal(20f)),
            hitRadius: ValueSet.From(ValueRef.Literal(0.1f)));

        var source = new SingleContractSource(index, contract);
        var skill = new FireProjectileSkill(
            id: 1,
            projectileId: "energy_test",
            cooldownSeconds: 0f,
            content: source,
            weaponDefId: contract.DefId);

        var skillContext = new TestSkillContext(world, new NullCommandSink());
        var ctx = new SkillContext(
            casterActorId: -1,
            casterEntity: Entity.None,
            casterTeam: TeamId.Player,
            casterKind: ActorKind.Player,
            slot: SkillSlot.PrimaryAttack,
            aimDirection: Vector3.UnitZ,
            aimPoint: Vector3.UnitZ,
            origin: Vector3.Zero,
            cooldownRemaining: 0f,
            manaCurrent: 1000f,
            world: skillContext);

        SkillCastResult result = skill.Cast(in ctx);
        world.Commands.Flush();

        Assert.IsTrue(result.Success, $"开火必须成功，实际失败原因 {result.Failure}");

        DamageProfile? profile = null;
        world.Query<ProjectileMotion, DamageProfile>().ForEach(
            (Span<ProjectileMotion> _, Span<DamageProfile> damages) =>
            {
                for (int i = 0; i < damages.Length; i++)
                {
                    profile = damages[i];
                }
            });

        Assert.IsTrue(profile.HasValue, "开火必须真的生成一颗带 DamageProfile 的子弹");
        Assert.AreEqual(DamageType.Energy, profile.Value.Type,
            "子弹的伤害类型必须来自武器契约（Energy），不能硬编码 Kinetic");
        Assert.AreEqual(42f, profile.Value.Amount, 1e-3f,
            "快照只存基础伤害：暴击倍率留到命中结算时再乘（T37）");
    }

    private static DamageContext Context(Entity target, DamageType type) =>
        new DamageContext(target, type, critical: false, criticalMultiplier: 1f);

    /// <summary>「实体 → 一组 StatId 读数」的最小数值读取接缝。</summary>
    private sealed class StatMap : IActorStatReader
    {
        private readonly Dictionary<StatId, float> _values = new();

        public float this[StatId stat]
        {
            set => _values[stat] = value;
        }

        public float Read(Entity entity, StatId stat, float fallback) =>
            _values.TryGetValue(stat, out float value) ? value : fallback;

        public bool HasStats(Entity entity) => true;
    }

    /// <summary>只读数值视图（角色数值包的测试替身）。</summary>
    private sealed class FlatStatView : IReadOnlyStatView
    {
        private readonly Dictionary<StatId, float> _values = new();

        public FlatStatView(params (StatId Id, float Value)[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                _values[values[i].Id] = values[i].Value;
            }
        }

        public float Get(StatId stat) => _values.TryGetValue(stat, out float value) ? value : 0f;

        public bool Has(StatId stat) => _values.ContainsKey(stat);

        public float GetLayerValue(StatLayer layer, StatId stat)
        {
            _ = layer;
            return Get(stat);
        }

        public int Version => 1;
    }

    /// <summary>单契约内容源：按槽位或定义 id 返回同一份武器契约。</summary>
    private sealed class SingleContractSource : IWeaponContractSource
    {
        private readonly WeaponContract _contract;

        public SingleContractSource(ContentIndex index, WeaponContract contract)
        {
            Index = index;
            _contract = contract;
        }

        public ContentIndex Index { get; }

        public bool TryResolve(int contractSlot, out WeaponContract? contract)
        {
            if (contractSlot == _contract.Id)
            {
                contract = _contract;
                return true;
            }
            contract = null;
            return false;
        }

        public bool TryResolveByDefId(string weaponDefId, out WeaponContract? contract)
        {
            if (string.Equals(weaponDefId, _contract.DefId, StringComparison.Ordinal))
            {
                contract = _contract;
                return true;
            }
            contract = null;
            return false;
        }
    }

    /// <summary>技能上下文的最小实现（不碰宿主）。</summary>
    private sealed class TestSkillContext : ISkillContext
    {
        public TestSkillContext(World world, ICommandSink commands)
        {
            Ecs = world;
            Commands = commands;
        }

        public ICommandSink Commands { get; }

        public World Ecs { get; }

        public IRandomProvider Random { get; } = CapabilityTestKit.FixedRandom.Instance;

        public float DeltaTime { get; } = Dt;

        public IReadOnlyStatView? StatsOf(int actorId) => null;
    }
}
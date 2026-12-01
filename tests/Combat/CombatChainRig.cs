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
using Game.Core.Events;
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
/// <b>整链测试台（跨用例共享）。</b>玩家与怪物**同一套**系统、同一条装配路径。
/// <para>
/// 从 <c>PlayerArmedFireChainTests</c> 与 <c>MonsterArmedFireChainTests</c> 的各自的私有 <c>Rig</c>
/// 抽取而来，以怪物版为超集（多了 <see cref="Ai"/> / <see cref="Intents"/> / <see cref="CastJob"/>
/// 与带覆写参数的 <see cref="SpawnActor"/>），并并入玩家版独有的 <see cref="Aim"/> / <see cref="PullTrigger"/>。
/// 供后续"预设组合矩阵"用例复用，避免两份台架继续漂移。
/// </para>
/// </summary>
public class CombatChainRig : IDisposable
{
    public readonly World World = new World();
    public readonly CharacterContentSet Content;
    public readonly Dictionary<Entity, IReadOnlyStatView> Views = new();
    public readonly ActorSpawnQueue Queue = new();
    public readonly ActorAssemblySystem Assembly;
    public readonly HitBuffer Hits = new();
    public readonly SystemBase Motion;
    public readonly HitDetectionSystem Detection;
    public readonly DamageResolutionSystem Damage;
    public readonly SystemPipeline Pipeline;
    public readonly NullCommandSink Commands = new NullCommandSink();

    /// <summary>结算事件记账（命中载荷断言用：EffectSlot / HitStopMs / ShakeIntensity）。</summary>
    public readonly RecordingDamageSink DamageEvents = new RecordingDamageSink();
    public readonly SkillLoadoutRegistry Registry;
    public readonly IWeaponContractSource Contracts;
    public readonly AiIntentSource Ai;
    public readonly ActorIntentSystem Intents;
    public readonly SkillCastSystem CastJob;

    public CombatChainRig(CharacterContentSet? content = null)
    {
        Content = content ?? new CharacterContentSet().BuildBuiltinV1();
        // 两表零重叠：技能行写 characters.xlsx 的武器行 id，运行期数值的唯一真源是 combat.xlsx。
        Contracts = StubWeaponContracts.WithRealContentAndCharacterLinks(Content.BuildCombatWeaponIdMap());
        Registry = RealLoadouts(Content, Contracts);

        Ai = new AiIntentSource(World, new MapStatReader(Views));
        Intents = new ActorIntentSystem(NullIntentSource.Instance, Ai, NullIntentSource.Instance);

        Assembly = new ActorAssemblySystem(
            Content.Definitions,
            Registry,
            Content.StatPacks,
            new RepositoryPackageSlotResolver(Content.StatPacks),
            Queue,
            intentSource: Intents,
            weapons: new RigWeaponStatsSource(Content),
            decor: null);

        CastJob = new SkillCastSystem(Registry, new TestSkillContext(World, Commands));
        Motion = CapabilityTestKit.NewMotionSystem(World);
        Detection = new HitDetectionSystem(Hits);
        Damage = new DamageResolutionSystem(Hits, DamageEvents, new MapStatReader(Views));

        Pipeline = new SystemPipeline(World);
        Pipeline.Add(Intents, 0);
        Pipeline.Add(Assembly, 10);
        Pipeline.Add(CastJob, 20);
        Pipeline.Add(Motion, 100);
        Pipeline.Add(Detection, 200);
        Pipeline.Add(Damage, 300);
        Pipeline.Build();
    }

    /// <summary>本台架已经推进过的帧数（管线执行次数 = 唯一计时真源）。</summary>
    public int Frames { get; private set; }

    /// <summary>
    /// 累计施放次数（<see cref="SkillCastSystem.CastCount"/> 是**本帧**计数，每帧清零）。
    /// <para>为什么要自己累计：用例只能在管线跑完之后读状态，
    /// 直接读 <c>CastCount</c> 永远只看到最后一帧（通常是 0）——
    /// 那条断言会一直红，且红得看不出原因。</para>
    /// </summary>
    public int TotalCasts { get; private set; }

    /// <summary>
    /// 第一次施放那一帧的 <see cref="SkillState.LastFailure"/>（<see cref="SkillCastFailure.None"/> = 还没施放过）。
    /// <para>
    /// 为什么不能"跑完之后再读 <c>LastFailure</c>"：它是**逐帧覆盖**的。
    /// 第一次开火成功并起了冷却之后，后续每一帧 AI 仍在扣扳机（输入是状态不是事件），
    /// 于是下一帧就被写成 <see cref="SkillCastFailure.Cooldown"/> —— 读到的永远是"最后一次尝试"，
    /// 而不是"那一次攻击为什么没有弹道"。要断言原因，必须在发生的那一帧抓住它。
    /// </para>
    /// </summary>
    public SkillCastFailure FirstCastFailure { get; private set; } = SkillCastFailure.None;

    /// <summary>
    /// 装配一个角色定义（走真实装配路径），返回它的实体。
    /// <para><b>玩家与怪物调的是同一个方法</b>：参数差异只有一个数据行 id（必要时加阵营/武器覆写）。</para>
    /// <para>
    /// <b>为什么这里不能 <c>Pipeline.Execute</c></b>：<c>ActorAssemblySystem.Assembled</c> 是
    /// <u>本次执行</u>的计数，每跑一次管线就清零重算。若把整个管线跑一遍来"把生成请求推出去"，
    /// 而队列里只有<u>本帧新加的</u>那一个请求，那么上一帧出生、仍在世界里的角色不会被重装，
    /// 这次读到的 <c>Assembled</c> 就是 0 —— 看上去像"第二个角色装配失败"，
    /// 实际是拿"本帧装配数"当"累计装配数"在用（第一版就栽在这里）。
    /// 正确做法是只跑装配这一个系统：它才是消费出生队列的唯一入口。
    /// </para>
    /// </summary>
    public Entity SpawnActor(
        string definitionId,
        Vector3 at,
        TeamId? teamOverride = null,
        WeaponStats? weaponOverride = null,
        StatPackageIds? packageOverride = null)
    {
        int slot = Content.Definitions.SlotOf(definitionId);
        Assert.IsGreaterThanOrEqualTo(0, slot, $"内容集里必须存在角色定义 '{definitionId}'");

        int pendingBefore = Queue.Pending;
        int skippedBefore = Assembly.Skipped;
        Queue.Enqueue(new ActorSpawnRequest(slot, at, teamOverride, weaponOverride: weaponOverride));
        Assert.AreEqual(pendingBefore + 1, Queue.Pending, "出生请求必须入队");

        Assembly.Tick(0f);
        World.Commands.Flush();

        int skippedDelta = Assembly.Skipped - skippedBefore;
        Assert.AreEqual(1, Assembly.Assembled,
            $"'{definitionId}' 必须被装配出一个实体（SkippedDelta={skippedDelta}, "
            + $"WeaponSourceMissing={Assembly.WeaponSourceMissingCount}, 队列剩余={Queue.Pending}, "
            + $"能力组合已声明={new CapabilityAssembler(World).Supports(Capability.Actor | Capability.Firers | Capability.MuzzleLaunch)}）");
        Entity actor = Assembly.LastAssembled[Assembly.LastAssembled.Count - 1];

        // 数值视图：与宿主一致（按变体行折叠）。packageOverride 让"同一份数值发给不同角色"可测。
        ActorDefinition definition = Content.Definitions.Get(slot)!;
        Views[actor] = Content.StatPacks.Compose(packageOverride ?? definition.StatPackageIds);
        return actor;
    }

    /// <summary>在 <paramref name="at"/> 造一个「能被命中、能被结算扣血」的靶子（<c>Capability.Actor</c> 组合位）。</summary>
    public Entity SpawnDummy(Vector3 at, TeamId team, float radius, float height, float hp)
    {
        var capabilities = new CapabilityAssembler(World);
        SpawnInit init = SpawnInit.At(at, team);
        init.Hurtbox = new Hurtbox { Radius = radius, Height = height };
        init.Health = new Health { Current = hp, Max = hp };
        init.Death = DeathResolution.Alive(Entity.None);
        // 靶子：击退抵抗 0 = 完整承受（本用例只想测命中/伤害，不让"推不动"掩盖别的问题；
        // 搬迁前这里写的是 1f，在旧语义（承受系数）下也等于"完整承受"，语义修正后必须跟着改）。
        init.Incoming = new IncomingDamage { KnockbackResistance = 0f, LastAttacker = Entity.None };

        Assert.IsTrue(capabilities.TrySpawn(Capability.Actor, in init, SpawnReason.Placed, out Entity dummy),
            "靶子必须由同一个能力装配器造出来：" + capabilities.LastRejectReason);
        World.Commands.Flush();
        return dummy;
    }

    /// <summary>
    /// 玩家侧写意图（等价于宿主里的 <c>CursorAimInputSource</c>）：瞄准 + 扣住左键。
    /// <para>
    /// <b>为什么不直接 Cast</b>：玩家与怪物都必须经过 <c>ActorIntent → SkillCastSystem</c>。
    /// 用例若给玩家走 Cast、给怪物走意图，证明的是"两条路都能开火"，而不是"同一条路"。
    /// </para>
    /// </summary>
    public void HoldTriggerAsPlayer(Entity actor, Vector3 direction)
    {
        Assert.IsTrue(World.TryGet(actor, out ActorIntent intent), "角色必须有 ActorIntent 组件");
        uint bit = InputIntent.MaskOf(SkillSlot.PrimaryAttack);
        intent.PressedMask = bit;
        intent.HeldMask = bit;
        intent.AimX = direction.X;
        intent.AimY = direction.Y;
        intent.AimZ = direction.Z;
        intent.Sequence++;
        World.Set(actor, intent);
    }

    /// <summary>让某个角色的瞄准方向指向 <paramref name="direction"/>（模拟"鼠标在那边"）。</summary>
    public void Aim(Entity actor, Vector3 direction)
    {
        Assert.IsTrue(World.TryGet(actor, out AimTarget aim), "角色必须有 AimTarget（否则开火方向无处可取）");
        aim.Direction = Vector3.Normalize(direction);
        aim.Point = World.Get<Transform3>(actor).Position + aim.Direction;
        aim.HasTarget = true;
        World.Set(actor, aim);
    }

    /// <summary>扣一次扳机：直接对左键技能调 <c>Cast</c>（走真实技能实例，不另写一条开火路径）。</summary>
    public SkillCastResult PullTrigger(Entity actor)
    {
        Assert.IsTrue(World.TryGet(actor, out ActorIdentity identity), "角色必须有 ActorIdentity");
        SkillLoadout? loadout = Registry.Find(Content.Definitions.Get(identity.DefinitionSlot)!.SkillLoadoutId);
        Assert.IsNotNull(loadout, "角色的技能包必须能按 id 找到");
        ISkill? primary = loadout!.Get(SkillSlot.PrimaryAttack);
        Assert.IsInstanceOfType<FireProjectileSkill>(primary,
            "左键槽必须是真的 FireProjectileSkill（不是 DataSkill 占位）");

        Vector3 direction = World.TryGet(actor, out AimTarget aim) ? aim.Direction : Vector3.UnitZ;
        Vector3 origin = World.Get<Transform3>(actor).Position;
        // 冷却传 0（"就绪"）：本用例要把**开火本身**跑通，冷却门控不在它的范围内。
        var ctx = new SkillContext(
            actor.Index, actor, World.Get<Team>(actor).Value, ActorKind.Player,
            SkillSlot.PrimaryAttack, direction, origin + direction, origin,
            0f, 1000f, new TestSkillContext(World, Commands));

        SkillCastResult result = primary!.Cast(in ctx);
        World.Commands.Flush();
        return result;
    }

    /// <summary>跑 <paramref name="frames"/> 帧真实管线，返回累计几何命中数。</summary>
    public int Run(int frames)
    {
        int before = Detection.TotalHits;
        for (int f = 0; f < frames; f++)
        {
            Step();
        }
        return Detection.TotalHits - before;
    }

    /// <summary>推进一帧（含施放计数的累计）。</summary>
    private void Step()
    {
        Pipeline.Execute(Dt);
        World.Commands.Flush();
        if (CastJob.CastCount > 0 && TotalCasts == 0)
        {
            FirstCastFailure = FindFirstActorFailure();
        }
        TotalCasts += CastJob.CastCount;
        Frames++;
    }

    /// <summary>本帧刚施放过的那个角色的 <c>LastFailure</c>（施放发生的那一帧才读得准，见该属性的说明）。</summary>
    private SkillCastFailure FindFirstActorFailure()
    {
        SkillCastFailure found = SkillCastFailure.None;
        World.Query<ActorIdentity, SkillState>().ForEach((Span<ActorIdentity> ids, Span<SkillState> states) =>
        {
            for (int i = 0; i < ids.Length; i++)
            {
                if (states[i].CastThisFrame)
                {
                    found = states[i].LastFailure;
                }
            }
        });
        return found;
    }

    /// <summary>
    /// 跑到第一次出现命中为止，返回用掉的帧数（-1 = 跑满预算都没打中）。
    /// <para>
    /// <b>为什么停在第一帧命中</b>：靶子血量有上限，跑满预算会把它扣到 0 再 clamp，
    /// 于是"掉了多少血"不再等于"这一发多少伤害"（t3 踩过：拿到 1000 而不是 10）。
    /// </para>
    /// </summary>
    public int RunUntilFirstHit(int frames)
    {
        for (int f = 0; f < frames; f++)
        {
            Hits.Clear();
            Step();
            if (Hits.Count > 0)
            {
                return f + 1;
            }
        }
        return -1;
    }

    /// <summary>世界里现存的子弹（按 <see cref="DamageProfile"/> 存在性识别：那是开火路径独有的一套组件）。</summary>
    public List<Entity> Projectiles()
    {
        var found = new List<Entity>();
        World.Query<ProjectileMotion, DamageProfile>().ForEach((Span<ProjectileMotion> motions, Span<DamageProfile> damages) =>
        {
            for (int i = 0; i < motions.Length; i++)
            {
                found.Add(damages[i].Owner);
            }
        });
        return found;
    }

    public void Dispose() => World.Dispose();

    /// <summary>固定步长（与宿主 FixedUpdate 一致；1/60 是帧率约定，不是玩法数值）。</summary>
    private const float Dt = 1f / 60f;

    /// <summary>
    /// 用宿主的 <see cref="ContentSkillSet"/> 把技能行实例化成真技能，发布进一份克隆仓库
    /// （不动 <c>Content.Loadouts</c>，避免污染其他用例）。
    /// <para>
    /// <b>槽位号必须与 <c>ActorAssemblySystem</c> 查到的一致</b>：装配系统按
    /// <c>SkillLoadoutRegistry.SlotOf(loadoutId)</c> 写 <c>SkillState.LoadoutSlot</c>，
    /// 而槽位号来自注册顺序 —— 所以这里也要把内容集的全部技能包按同样顺序注册一遍。
    /// 只注册自己那一包会让槽位号错位（曾经的真实事故）。
    /// </para>
    /// <para>实例化复用 <see cref="ContentSkillSet.BuildAll"/>（与宿主同一入口），不再手抄一份循环。</para>
    /// </summary>
    private static SkillLoadoutRegistry RealLoadouts(CharacterContentSet content, IWeaponContractSource contracts)
    {
        var registry = new SkillLoadoutRegistry();
        for (int i = 0; i < content.Loadouts.Count; i++)
        {
            SkillLoadout? existing = content.Loadouts.Get(i);
            if (existing is not null)
            {
                registry.Register(existing);
            }
        }

        var set = new ContentSkillSet(new ContentSkillFactory(contracts));
        set.BuildAll(content);
        set.PublishTo(registry);
        return registry;
    }

    /// <summary>「实体 → 折叠数值视图」的接缝（骨架用；数值内容由 <see cref="CombatChainRig.Views"/> 决定）。</summary>
    private sealed class MapStatReader : IActorStatReader
    {
        private readonly Dictionary<Entity, IReadOnlyStatView> _views;

        public MapStatReader(Dictionary<Entity, IReadOnlyStatView> views) => _views = views;

        public float Read(Entity entity, StatId stat, float fallback) =>
            _views.TryGetValue(entity, out IReadOnlyStatView? view) ? view.Get(stat) : fallback;

        public bool HasStats(Entity entity) => _views.ContainsKey(entity);
    }

    /// <summary>技能上下文的最小实现（真实 <c>HostSkillContext</c> 在 host 层，测试不引用它）。</summary>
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

        public float DeltaTime { get; set; } = Dt;

        public IReadOnlyStatView? StatsOf(int actorId) => null;
    }
}

/// <summary>
/// 一条武器行 + 技能行的可比较读数（与开火路径同一个求值器算出来）。
/// <para>字段为怪物版超集；玩家用例只用到前六个字段。</para>
/// </summary>
public readonly record struct WeaponReading(
    float Damage,
    float Speed,
    float Range,
    float HitRadius,
    int Pierce,
    float ShotCooldown,
    float CooldownSeconds,
    bool IsMelee,
    string ProjectileId);

/// <summary>
/// 从数据行读出运行期会用的那组数（断言的期望值全部从这里来，不写死）。
/// </summary>
public static class CombatChainReadings
{
    /// <summary>左键槽的槽位号（五固定槽：1=Dash 2=PrimaryAttack）。</summary>
    private const int PrimarySlotNumber = 2; // arch-ok: 五固定槽的架构约定（SkillSlot 枚举项号），非玩法数值

    /// <summary>从「角色定义 → 技能包 → 技能行 → 武器行 → combat 契约」读出运行期会用的那组数。</summary>
    public static WeaponReading ReadWeapon(CharacterContentSet content, IWeaponContractSource contracts, string definitionId)
    {
        CharacterWeaponSpec? weapon = content.WeaponOfActor(definitionId);
        Assert.IsNotNull(weapon, $"角色 '{definitionId}' 必须配了武器行（否则它不该带 Firers 能力位）");
        Assert.IsTrue(contracts.TryResolveByDefId(weapon!.Id, out WeaponContract? contract),
            $"武器行 '{weapon.Id}' 必须能经 CombatWeaponId 查到 combat 契约");
        Assert.IsNotNull(contract, $"武器行 '{weapon.Id}' 查到的契约不能为空");

        // 左键技能行：它决定 ProjectileId（近战 = 留空，显式取值，红线 15）与技能冷却。
        ActorDefinition definition = content.Definitions.Find(definitionId)!;
        CharacterSkillSpec? row = content.SkillRowOf(definition.SkillLoadoutId, PrimarySlotNumber);
        Assert.IsNotNull(row, $"角色 '{definitionId}' 的技能包 '{definition.SkillLoadoutId}' 必须配左键行");

        var ctx = new ValueContext();
        return new WeaponReading(
            ValueResolver.Resolve(contract!.Damage, in ctx),
            ValueResolver.Resolve(contract.Speed, in ctx),
            ValueResolver.Resolve(contract.Range, in ctx),
            ValueResolver.Resolve(contract.HitRadius, in ctx),
            (int)ValueResolver.Resolve(contract.Pierce, in ctx),
            weapon.ShotCooldown,
            row?.CooldownSeconds ?? 0f,
            row is null || string.IsNullOrEmpty(row.Value.ProjectileId),
            row?.ProjectileId ?? string.Empty);
    }
}

/// <summary>
/// 装配系统的武器来源：逐字段抄数据行（定义槽位 → 武器行 → <c>WeaponStats</c>）。
/// 断言侧的期望值另走 <see cref="CombatChainReadings.ReadWeapon"/>（直接读契约，不经过本类），两条独立路径互为校验。
/// </summary>
internal sealed class RigWeaponStatsSource : IWeaponStatsSource
{
    private readonly CharacterContentSet _content;

    public RigWeaponStatsSource(CharacterContentSet content) => _content = content;

    public bool TryResolve(int definitionSlot, out WeaponStats stats)
    {
        stats = default;
        ActorDefinition? definition = _content.Definitions.Get(definitionSlot);
        if (definition is null)
        {
            return false;
        }
        CharacterWeaponSpec? weapon = _content.WeaponOfActor(definition.Id);
        if (weapon is null)
        {
            return false;
        }
        stats = new WeaponStats
        {
            Damage = weapon.Damage,
            BulletSpeed = weapon.BulletSpeed,
            RangeMeters = weapon.RangeMeters,
            SpreadDegrees = weapon.SpreadDegrees,
            CriticalChance = weapon.CriticalChance,
            CriticalMultiplier = weapon.CriticalMultiplier,
            ProjectileRadius = weapon.ProjectileRadius,
            ShotIntervalSeconds = weapon.ShotCooldown,
            PelletsPerShot = weapon.PelletsPerShot,
            WeaponId = weapon.WeaponId,
        };
        return true;
    }
}

/// <summary>事件出口的空实现：本文件关心结算后的血量，不关心事件派发。</summary>
internal sealed class NullEventSink : HostEventSink
{
    public void RaiseDamageApplied(ActorHandle source, ActorHandle target, float amount, bool isCrit, DamageType type,
        int effectSlot, float hitStopMs, float shakeIntensity)
    {
    }

    public void RaiseHit(ActorHandle source, ActorHandle target, float x, float y, float z, DamageType type)
    {
    }

    public void RaiseActorKilled(ActorHandle victim, ActorHandle killer, DamageType type)
    {
    }

    public void RaiseActorAttacked(ActorHandle source, SkillSlot slot)
    {
    }

    public void RaiseLifetimeExpired(ActorHandle entity)
    {
    }

    public void RaiseEntityDestroyed(ActorHandle entity)
    {
    }
}

/// <summary>
/// 记录型事件出口：把每条「伤害已结算」的命中载荷原样存下来，供 T48 断言
/// <c>EffectSlot / HitStopMs / ShakeIntensity</c> 是否真的从武器契约快照传到了事件层。
/// </summary>
public sealed class RecordingDamageSink : HostEventSink
{
    /// <summary>记账容量：构造期一次性预分配，满了就停止记录（测试记账上限，不是产品行为）。</summary>
    private const int Capacity = 1024; // arch-ok: 测试记账户容量，不是玩法数值

    /// <summary>每条伤害事件的载荷（按发生顺序）。</summary>
    public readonly DamageLog DamageApplied = new DamageLog(Capacity);

    public void RaiseDamageApplied(ActorHandle source, ActorHandle target, float amount, bool isCrit, DamageType type,
        int effectSlot, float hitStopMs, float shakeIntensity) =>
        DamageApplied.Append(new DamageApplied(source, target, amount, isCrit, type, default, 0L,
            effectSlot, hitStopMs, shakeIntensity));

    public void RaiseHit(ActorHandle source, ActorHandle target, float x, float y, float z, DamageType type)
    {
    }

    public void RaiseActorKilled(ActorHandle victim, ActorHandle killer, DamageType type)
    {
    }

    public void RaiseActorAttacked(ActorHandle source, SkillSlot slot)
    {
    }

    public void RaiseLifetimeExpired(ActorHandle entity)
    {
    }

    public void RaiseEntityDestroyed(ActorHandle entity)
    {
    }
}

/// <summary>
/// 固定容量伤害日志：构造期一次性预分配，满额后停止记录。
/// <para>
/// <b>为什么不是 <see cref="List{T}"/>（真事故）</b>：零分配用例在稳态窗口里量
/// <c>GC.GetAllocatedBytesForCurrentThread()</c>，List 的倍增扩容会在这 64 帧里持续分配
/// （实测 14360 B），把「运行期零分配」误报成红。这里的容量上限是**测试记账**的上限，
/// 不是产品行为 —— 产品里没有这条日志。
/// </para>
/// <para>索引语义与 List 一致：<c>[0]</c> 永远是第一条，<c>Count</c> 是已记录条数。</para>
/// </summary>
public sealed class DamageLog
{
    private readonly DamageApplied[] _items;
    private int _count;

    public DamageLog(int capacity) => _items = new DamageApplied[capacity];

    public int Count => _count;

    public DamageApplied this[int index] => _items[index];

    public void Append(in DamageApplied item)
    {
        if (_count < _items.Length)
        {
            _items[_count++] = item;
        }
    }
}

/// <summary>命令门面的空实现：技能真正生成子弹走的是 <c>ctx.Ecs.Commands</c>，门面只做外观请求计数。</summary>
public sealed class NullCommandSink : ICommandSink
{
    public int ProjectileRequests { get; private set; }

    public void SpawnProjectile(string projectileId, in SpawnPoint at, in LaunchVector launch, TeamId team) =>
        ProjectileRequests++;

    public void SpawnActor(string definitionId, in SpawnPoint at, TeamId team)
    {
    }

    public void SpawnEffect(string effectId, in SpawnPoint at)
    {
    }

    public void Destroy(int actorId, int generation)
    {
    }
}
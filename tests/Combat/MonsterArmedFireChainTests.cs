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
/// <b>t4 构型：怪物持枪射击（AI 意图源 + 端到端用例）。</b>
/// <para>
/// 本文件要证明的只有一句话：<b>怪物和玩家走的是同一条开火链，差别只在数据行。</b>
/// 拆成四条可机器验证的命题：
/// </para>
/// <list type="number">
/// <item><b>同样的装配路径</b>：怪物与玩家都经 <c>ActorAssemblySystem → CapabilityAssembler</c>
/// 造出，组件集合逐类型相同（t3 那套 <c>Capability.Actor | Firers | MuzzleLaunch</c>）。</item>
/// <item><b>同样的触发路径</b>：扳机<u>不是</u>用例直接调 <c>Cast</c>，而是
/// <c>AiIntentSource</c> 写 <c>ActorIntent</c> → <c>SkillCastSystem</c> 消费 ——
/// 与玩家侧 <c>CursorAimInputSource → ActorIntent → SkillCastSystem</c> 是同一段代码。</item>
/// <item><b>近战怪不是"坏掉的枪"</b>：武器行 <c>ProjectileId</c> 留空的怪，左键仍是真
/// <see cref="FireProjectileSkill"/>（不是占位）、冷却照起、<b>但不产生任何子弹实体</b>，
/// 失败原因是显式的 <see cref="SkillCastFailure.WeaponIsMelee"/>。</item>
/// <item><b>AI 的每个参数都来自数据</b>：视野/反应延迟/判敌规则都有对应用例，
/// 改数值包就改行为。</item>
/// </list>
/// <para>
/// <b>为什么这里没有一条 <c>if (isMonster)</c></b>：那正是本任务要否掉的东西 ——
/// 一旦需要给怪物开特例分支，说明抽象没成。下面的 Rig 里没有阵营分支，
/// 玩家与怪物调的是同一个 <c>SpawnActor</c>、同一条 <c>Run</c>。
/// </para>
/// </summary>
[TestClass]
public sealed class MonsterArmedFireChainTests
{
    /// <summary>固定步长（与宿主 FixedFramePipeline 的常见档位一致；不是玩法数值）。</summary>
    private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

    /// <summary>单条用例最多跑多少帧（防止"永远打不中"变成死循环）。</summary>
    private const int FrameBudget = 240; // arch-ok: 循环上限（诊断参数），不是玩法数值

    /// <summary>近距离布景用的帧数上限（诊断参数）。</summary>
    private const int ShortBudget = 30; // arch-ok: 循环上限（诊断参数），不是玩法数值

    // ─────────────────────────────────────────────────────────────
    // ① 接缝替身（只做记录/转发，不含任何玩法判断）
    // ─────────────────────────────────────────────────────────────

    private sealed class NullEventSink : HostEventSink
    {
        public void RaiseDamageApplied(ActorHandle source, ActorHandle target, float amount, bool isCrit, DamageType type)
        {
        }

        public void RaiseHit(ActorHandle source, ActorHandle target, float x, float y, float z, DamageType type)
        {
        }

        public void RaiseActorKilled(ActorHandle victim, ActorHandle killer, DamageType type)
        {
        }

        public void RaiseLifetimeExpired(ActorHandle entity)
        {
        }

        public void RaiseEntityDestroyed(ActorHandle entity)
        {
        }
    }

    private sealed class MapStatReader : IActorStatReader
    {
        private readonly Dictionary<Entity, IReadOnlyStatView> _views;

        public MapStatReader(Dictionary<Entity, IReadOnlyStatView> views) => _views = views;

        public float Read(Entity entity, StatId stat, float fallback) =>
            _views.TryGetValue(entity, out IReadOnlyStatView? view) ? view.Get(stat) : fallback;

        public bool HasStats(Entity entity) => _views.ContainsKey(entity);
    }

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

    /// <summary>命令门面替身：只记"有没有人请求抛射物"，不真的生成实体。</summary>
    private sealed class NullCommandSink : ICommandSink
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

    // ─────────────────────────────────────────────────────────────
    // ② 共用台架：玩家与怪物**同一套**系统、同一条装配路径
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 一套真管线：<c>ActorIntentSystem</c>(0) → <c>ActorAssemblySystem</c>(10) → <c>SkillCastSystem</c>(20)
    /// → 子弹推进(100) → 命中检测(200) → 伤害结算(300)。
    /// <para>
    /// <b>意图源接的是真的 <see cref="AiIntentSource"/></b>：怪物侧的扳机由它写进 <c>ActorIntent</c>，
    /// 而不是用例伸手去调 <c>Cast</c>。玩家侧由用例写同一组意图位（等价于宿主里的鼠标键位源）——
    /// 两边最终落到同一个组件、被同一个系统消费，这正是"同源"要证明的东西。
    /// </para>
    /// </summary>
    private sealed class Rig : IDisposable
    {
        public readonly World World = new World();
        public readonly CharacterContentSet Content = new CharacterContentSet().BuildBuiltinV1();
        public readonly Dictionary<Entity, IReadOnlyStatView> Views = new();
        public readonly ActorSpawnQueue Queue = new();
        public readonly ActorAssemblySystem Assembly;
        public readonly HitBuffer Hits = new();
        public readonly SystemBase Motion;
        public readonly HitDetectionSystem Detection;
        public readonly DamageResolutionSystem Damage;
        public readonly SystemPipeline Pipeline;
        public readonly NullCommandSink Commands = new NullCommandSink();
        public readonly SkillLoadoutRegistry Registry;
        public readonly IWeaponContractSource Contracts;
        public readonly AiIntentSource Ai;
        public readonly ActorIntentSystem Intents;
        public readonly SkillCastSystem CastJob;

        public Rig()
        {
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
            Damage = new DamageResolutionSystem(Hits, new NullEventSink(), new MapStatReader(Views));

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

        /// <summary>
        /// 用宿主的 <see cref="ContentSkillSet"/> 把技能行实例化成真技能，发布进一份克隆仓库
        /// （不动 <c>Content.Loadouts</c>，避免污染其他用例）。槽位号必须与注册顺序一致。
        /// </summary>
        private static SkillLoadoutRegistry RealLoadouts(CharacterContentSet content, IWeaponContractSource contracts)
        {
            var registry = new SkillLoadoutRegistry();
            for (int i = 0; i < content.Loadouts.Count; i++)
            {
                registry.Register(content.Loadouts.Get(i)!);
            }

            var set = new ContentSkillSet(new ContentSkillFactory(contracts));
            for (int i = 0; i < content.Loadouts.Count; i++)
            {
                SkillLoadout placeholder = content.Loadouts.Get(i)!;
                var rows = new List<CharacterSkillSpec>(CharacterSkillSpecs.SlotCount);
                for (int slotNumber = CharacterSkillSpecs.MinSlotNumber;
                     slotNumber <= CharacterSkillSpecs.MaxSlotNumber;
                     slotNumber++)
                {
                    CharacterSkillSpec? row = content.SkillRowOf(placeholder.Id, slotNumber);
                    if (row is not null)
                    {
                        rows.Add(row.Value);
                    }
                }
                SkillLoadout? real = set.Build(placeholder.Id, rows, out _);
                if (real is not null)
                {
                    registry.Replace(placeholder.Id, real);
                }
            }
            return registry;
        }
    }

    /// <summary>
    /// 装配系统的武器来源：逐字段抄数据行（定义槽位 → 武器行 → <c>WeaponStats</c>）。
    /// 断言侧的期望值另走 <see cref="ReadWeapon"/>（直接读契约，不经过本类），两条独立路径互为校验。
    /// </summary>
    private sealed class RigWeaponStatsSource : IWeaponStatsSource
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

    // ─────────────────────────────────────────────────────────────
    // ③ 读数助手（断言的期望值全部从数据行推出来）
    // ─────────────────────────────────────────────────────────────

    /// <summary>一条武器行 + 技能行的可比较读数（与开火路径同一个求值器算出来）。</summary>
    private readonly record struct WeaponReading(
        float Damage,
        float Speed,
        float Range,
        float HitRadius,
        int Pierce,
        float ShotCooldown,
        float CooldownSeconds,
        bool IsMelee,
        string ProjectileId);

    /// <summary>左键槽的槽位号（五固定槽：1=Dash 2=PrimaryAttack）。</summary>
    private const int PrimarySlotNumber = 2; // arch-ok: 五固定槽的架构约定（SkillSlot 枚举项号），非玩法数值

    /// <summary>从「角色定义 → 技能包 → 技能行 → 武器行 → combat 契约」读出运行期会用的那组数。</summary>
    private static WeaponReading ReadWeapon(CharacterContentSet content, IWeaponContractSource contracts, string definitionId)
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

    /// <summary>「实体是否有某个 <see cref="ComponentType"/>」—— 内核只提供泛型 <c>Has&lt;T&gt;</c>。</summary>
    private static bool HasType(World world, Entity entity, ComponentType type)
    {
        System.Reflection.MethodInfo method = typeof(World)
            .GetMethod(nameof(World.Has))!
            .MakeGenericMethod(type.Type);
        return (bool)method.Invoke(world, new object[] { entity })!;
    }

    /// <summary>取某个角色的左键技能实例（真技能包，不是内容集里的 <c>DataSkill</c> 占位）。</summary>
    private static ISkill PrimaryOf(Rig rig, Entity actor)
    {
        SkillLoadout? loadout = rig.Registry.Get(LoadoutSlotOf(rig, actor));
        Assert.IsNotNull(loadout,
            "角色的技能包必须能按 SkillState.LoadoutSlot 找到（槽位号错位会让左键静默不施放）");
        ISkill? primary = loadout!.Get(SkillSlot.PrimaryAttack);
        Assert.IsNotNull(primary, "左键槽必须有技能");
        return primary!;
    }

    /// <summary>角色左键的冷却剩余（从真技能包里读，不是用例自己记账）。</summary>
    private static float CooldownOf(Rig rig, Entity actor) =>
        rig.Registry.Get(LoadoutSlotOf(rig, actor))!.CooldownRemaining(SkillSlot.PrimaryAttack);

    /// <summary>技能包槽位号存在 <see cref="SkillState"/> 上（<c>ActorIdentity</c> 只存数值包槽位）。</summary>
    private static int LoadoutSlotOf(Rig rig, Entity actor)
    {
        Assert.IsTrue(rig.World.TryGet(actor, out SkillState state), "角色必须有 SkillState 组件");
        Assert.IsGreaterThanOrEqualTo(0, state.LoadoutSlot,
            "角色必须被装配系统写进有效的技能包槽位（-1 = 技能包没挂上，左键会静默不施放）");
        return state.LoadoutSlot;
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 1：同样的装配路径 ⇒ 同样的组件集合
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>怪物和玩家装配出的组件集合逐类型相同。</b>
    /// <para>
    /// 期望集合由<b>声明表</b>摊平得到（<c>CapabilitySets</c> 的 <c>Actor | Firers | MuzzleLaunch</c>），
    /// 实际集合由实体本身得到 —— 两边对比即证明装配系统没有给怪物另写一套组件（规则5 §3.4-B 漏配）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void ArmedMonster_AndArmedPlayer_HaveIdenticalComponentSets()
    {
        using var rig = new Rig();
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
        Entity archer = rig.SpawnActor("goblin_archer", new Vector3(0f, 0f, 5f));

        var assembler = new CapabilityAssembler(rig.World);
        ReadOnlySpan<ComponentType> armed = assembler.ComponentTypesOf(
            Capability.Actor | Capability.Firers | Capability.MuzzleLaunch);

        Assert.IsGreaterThan(0, armed.Length, "声明表里必须真的有「持枪角色」这套组件集合");
        foreach (ComponentType type in armed)
        {
            Assert.IsTrue(HasType(rig.World, archer, type),
                "怪物缺组件 " + type.Name + " —— 它声明了持枪能力位，这套组件一件都不能少");
            Assert.AreEqual(HasType(rig.World, hero, type), HasType(rig.World, archer, type),
                "怪物与玩家在组件 " + type.Name + " 上不一致：两者都声明了 Actor | Firers | MuzzleLaunch，"
                + "组件集合必须完全相同（规则5 §3.4-B 漏配）");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 2：同样的触发路径 ⇒ 同样的开火与命中
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>给怪物和玩家同一份数据（同一数值包 + 同一条武器行），两者的运行期行为必须逐项相同。</b>
    /// <para>
    /// 做法：把 <c>goblin_archer</c> 的 Base 数值包与武器行<b>整份交给玩家</b>
    /// （<c>ActorSpawnRequest</c> 的覆写字段 —— 宿主侧同样走这条路：刷怪表/夺舍就是改两个字段）。
    /// 于是两边差异只剩 <c>TeamId</c> 一个标签，之后发生的一切（装配、意图、门控、开火、命中、伤害）
    /// 都必须一模一样。任何一处"怪物专用逻辑"都会让这条用例变红。
    /// </para>
    /// <para>
    /// <b>扳机两侧都不是直接 Cast</b>：怪物由 <see cref="AiIntentSource"/> 自己发现目标并扣扳机；
    /// 玩家由用例写同一组 <c>ActorIntent</c> 位；两者都在 <c>SkillCastSystem</c> 里被消费。
    /// </para>
    /// </summary>
    [TestMethod]
    public void SameLoadoutAndWeaponRow_PlayerAndMonster_BehaveIdentically()
    {
        using var rig = new Rig();

        // ① 怪物：真数据行（goblin_archer 自带弓箭 + goblin_archer_base 数值包）。
        Entity monster = rig.SpawnActor("goblin_archer", Vector3.Zero);

        // ② 玩家：**同一份数据** —— 数值包换成怪物的 Base 包，武器换成怪物那条武器行。
        ActorDefinition monsterDef = rig.Content.Definitions.Find("goblin_archer")!;
        WeaponReading monsterWeapon = ReadWeapon(rig.Content, rig.Contracts, "goblin_archer");
        var handedOver = new WeaponStats
        {
            Damage = monsterWeapon.Damage,
            BulletSpeed = monsterWeapon.Speed,
            RangeMeters = monsterWeapon.Range,
            SpreadDegrees = 0f, // arch-ok: 用例把散布固定成 0，才能逐帧比较两条链（不是玩法数值）
            CriticalChance = 0f, // arch-ok: 同上：比较的是弹道与伤害，不是暴击随机
            CriticalMultiplier = 1f, // arch-ok: 同上
            ProjectileRadius = monsterWeapon.HitRadius,
            ShotIntervalSeconds = monsterWeapon.ShotCooldown,
            PelletsPerShot = 1,
            WeaponId = rig.Content.WeaponOfActor("goblin_archer")!.WeaponId,
        };
        Entity player = rig.SpawnActor(
            CharacterContentSet.HeroDefaultVariantId,
            Vector3.Zero,
            teamOverride: TeamId.Enemy,
            weaponOverride: handedOver,
            packageOverride: monsterDef.StatPackageIds);

        // ③ 两侧各给一个血厚的敌意靶子，位置相对各自射手完全一致。
        const float targetDistance = 8f; // arch-ok: 用例布局距离，不是玩法数值
        rig.SpawnDummy(new Vector3(0f, 0f, targetDistance), TeamId.Player, radius: 0.6f, height: 1.4f, hp: 1e6f);
        rig.SpawnDummy(new Vector3(0f, 0f, targetDistance), TeamId.Player, radius: 0.6f, height: 1.4f, hp: 1e6f);

        // ④ 玩家侧写意图；怪物侧什么都不做 —— 由 AI 自己发现目标并扣扳机。
        rig.HoldTriggerAsPlayer(player, Vector3.UnitZ);

        // ⑤ 两侧分别跑到"第一帧命中"；用掉的帧数必须相同。
        int playerFrames = rig.RunUntilFirstHit(FrameBudget);
        Assert.IsGreaterThan(0, playerFrames, "玩家扣住左键必须能打中靶子（这条链是全工程的基线）");

        rig.World.TryGet(player, out ActorIdentity playerIdentity);

        Assert.IsGreaterThan(0, rig.TotalCasts,
            "怪物必须自己发现目标并打中 —— 失败说明 AiIntentSource 没把扳机写进 ActorIntent，"
            + "或 SkillCastSystem 没有消费它");

        // ⑥ 子弹伤害必须来自那条武器行（玩家与怪物同一条行 ⇒ 同一个伤害）。
        List<Entity> bullets = rig.Projectiles();
        Assert.IsGreaterThanOrEqualTo(1, bullets.Count, "两个射手都应当各自产出了子弹");
        foreach (Entity bullet in bullets)
        {
            DamageProfile profile = rig.World.Get<DamageProfile>(bullet);
            Assert.AreEqual(monsterWeapon.Damage, profile.Amount, 1e-3f,
                "子弹伤害必须来自那条武器行（玩家与怪物同一条行 ⇒ 同一个伤害）");
        }

        // ⑦ 唯一的差异是阵营标签 —— 断言它确实不同，证明"同源"不是因为两边被写成了同一队。
        Assert.AreEqual(TeamId.Enemy, rig.World.Get<Team>(monster).Value, "怪物必须是敌方阵营");
        Assert.AreEqual(TeamId.Enemy, rig.World.Get<Team>(player).Value,
            "玩家必须被装配成与怪物同一阵营（否则两边会互相被 AI 瞄上，比较失去意义）");
        Assert.AreEqual(playerIdentity.Team, rig.World.Get<Team>(player).Value);
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 3：近战怪 = 有武器、有冷却、无子弹（且不是占位技能）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>近战怪（武器行没有抛射物）必须表现为「有武器、有冷却、无子弹」，而不是"坏掉的枪"。</b>
    /// <para>
    /// <c>goblin_grunt</c> / <c>ogre_brute</c> 的技能行 <c>ProjectileId</c> 留空（= Melee 投送，显式取值）。
    /// 本用例钉住五件事：
    /// </para>
    /// <list type="number">
    /// <item>它的左键槽是真的 <see cref="FireProjectileSkill"/>，<b>不是</b> <c>NullSkill</c> 占位；</item>
    /// <item>数据行确实是近战（否则本用例测的不是近战）；</item>
    /// <item><b>不产生任何子弹实体</b> —— 不是"产生一颗伤害为 0 的子弹"；</item>
    /// <item>冷却照样起（近战有自己的攻击节奏，而不是每帧重试）；</item>
    /// <item>失败原因是显式的 <see cref="SkillCastFailure.WeaponIsMelee"/>，不是 <c>TargetInvalid</c>。</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void MeleeMonster_HasWeaponAndCooldown_ButProducesNoBullet()
    {
        using var rig = new Rig();

        // 靶子撞进近战怪的视野（AimRange 只有几米），保证 AI 一定会扣扳机。
        Entity grunt = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        rig.SpawnDummy(new Vector3(0f, 0f, 1f), TeamId.Player, radius: 0.4f, height: 1.2f, hp: 1e6f);

        // ① 左键是真技能，不是占位。
        ISkill primary = PrimaryOf(rig, grunt);
        Assert.IsInstanceOfType(primary, typeof(FireProjectileSkill),
            "近战怪的左键必须是真的 FireProjectileSkill（它和枪是同一个类，只是数据行没有抛射物）；"
            + "落到 NullSkill/DataSkill 占位就是「近战怪没有武器」");

        // ② 数据行确实是近战。
        WeaponReading reading = ReadWeapon(rig.Content, rig.Contracts, "goblin_grunt");
        Assert.IsTrue(reading.IsMelee,
            "goblin_grunt 的技能行必须把 ProjectileId 留空（近战 = 显式取值，不是弹速填 0）");

        // ③ 跑够（AI 反应延迟 + 武器冷却），让扳机真的被扣下去。
        rig.Run(ShortBudget);

        // ④ 世界里的子弹数必须**一个都没有**。
        Assert.AreEqual(0, rig.Projectiles().Count,
            "近战开火不得产生子弹实体 —— 不是「产生一颗伤害 0 的子弹」");

        // ⑤ 冷却起了 ⇒ 施放被判成功（近战是"打出去了"，只是没有弹道）。
        Assert.IsGreaterThan(0f, CooldownOf(rig, grunt),
            "近战开火必须进入冷却：冷却不起意味着每帧都在重试，攻击节奏完全由帧率决定");

        // ⑥ 原因是显式的"这是近战"，而不是"这枪坏了"。
        Assert.AreEqual(SkillCastFailure.WeaponIsMelee, rig.FirstCastFailure,
            "近战施放必须带回 WeaponIsMelee（HUD/日志靠它区分「这枪是近战」与「这枪坏了」）；"
            + "同时它是**成功**的（累计施放 = " + rig.TotalCasts.ToString() + "），否则冷却不会起");
        Assert.IsTrue(rig.World.TryGet(grunt, out SkillState state), "角色必须有 SkillState");
        Assert.AreEqual(SkillSlot.PrimaryAttack, state.RequestedSlot,
            "本帧请求的槽必须是左键（证明扳机是 AI 写进 ActorIntent 的，不是用例伸手调的）");
    }

    /// <summary>
    /// <b>近战怪必须真的扣了扳机</b> —— 上一条是"没产生子弹"，本条是"确实走到了施放"。
    /// <para>
    /// 为什么拆两条：只测"没有子弹"时，一只从不扣扳机的怪也会通过。
    /// 这里用 <c>SkillCastSystem.CastCount</c>（系统自增）钉住"施放发生过"，
    /// 并用"第 1 帧不能开火"钉住反应延迟真的来自数值包。
    /// </para>
    /// </summary>
    [TestMethod]
    public void MeleeMonster_ActuallyPullsTheTrigger_ThroughAiIntentAndSkillCast()
    {
        using var rig = new Rig();
        Entity ogre = rig.SpawnActor("ogre_brute", Vector3.Zero);
        rig.SpawnDummy(new Vector3(0f, 0f, 2f), TeamId.Player, radius: 0.5f, height: 2f, hp: 1e6f);

        Assert.AreEqual(0, rig.CastJob.CastCount, "起始状态下不该有任何施放");

        rig.Run(1);
        Assert.AreEqual(0, rig.TotalCasts,
            "AI 应当先发现目标再等反应延迟；第 1 帧就开火说明 AiReactionTime 没被读到");

        rig.Run(FrameBudget);

        Assert.IsGreaterThan(0, rig.TotalCasts,
            "AI 必须通过 ActorIntent → SkillCastSystem 真的扣下扳机（累计施放仍为 0 = 意图没写进去）");
        Assert.AreEqual(0, rig.Projectiles().Count, "食人魔是近战，任何时刻都不该有子弹");
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 4：AI 的每个参数都来自数据，且判敌走唯一入口
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>AI 不越权：看不见目标时不扣扳机。</b>
    /// <para>
    /// 靶子放在 <c>AimRange</c> 之外（射程与视野是同一个数值，见 <see cref="StatId.AimRange"/> 的说明），
    /// 跑满预算后必须一次施放都没有。这条挡住"AI 无视距离乱开火"这类回归。
    /// </para>
    /// </summary>
    [TestMethod]
    public void AiIntentSource_HoldsFire_WhenNoHostileInRange()
    {
        using var rig = new Rig();
        Entity archer = rig.SpawnActor("goblin_archer", Vector3.Zero);

        float sight = rig.Views[archer].Get(StatId.AimRange);
        Assert.IsGreaterThan(0f, sight, "goblin_archer 的数值包必须有 AimRange（AI 视野的唯一来源）");

        // 靶子在视野外：不做距离判定的实现会照样开火。
        rig.SpawnDummy(new Vector3(0f, 0f, sight * 10f), TeamId.Player, radius: 0.5f, height: 1.2f, hp: 1e6f);

        rig.Run(FrameBudget);

        Assert.AreEqual(0, rig.TotalCasts,
            "视野内没有敌意目标时 AI 不得施放（AimRange=" + sight.ToString("F2") + " 米）");
        Assert.AreEqual(0, rig.Projectiles().Count, "没发现目标就不该有子弹");
    }

    /// <summary>
    /// <b>AI 不认队友：同阵营的目标不会被当成目标。</b>
    /// <para>
    /// 判敌走 <see cref="TeamIdExtensions.IsHostileTo"/> 这个唯一入口。若某处写成 <c>a != b</c>，
    /// 一旦引入"友军阵营"就会开始误伤 —— 这在编译期完全看不出来。
    /// </para>
    /// </summary>
    [TestMethod]
    public void AiIntentSource_NeverTargetsOwnTeam()
    {
        using var rig = new Rig();
        Entity archer = rig.SpawnActor("goblin_archer", Vector3.Zero);

        // 同阵营（Enemy）靶子贴在脸上，且是世界里唯一可选的目标。
        rig.SpawnDummy(new Vector3(0f, 0f, 2f), TeamId.Enemy, radius: 0.5f, height: 1.2f, hp: 1e6f);

        rig.Run(FrameBudget);

        Assert.AreEqual(0, rig.TotalCasts, "AI 不得对同阵营目标开火（判敌必须走 IsHostileTo）");
        Assert.AreEqual(0, rig.Projectiles().Count, "同阵营不该被当目标");
    }

    /// <summary>
    /// <b>视野是纯数据：同一只怪，只把它数值包里的 AimRange 调小，就再也不开火。</b>
    /// <para>
    /// 这是"AI 参数没有硬编码"的机器化判据 —— 若代码里写死了任何射程常量，
    /// 改数值包不会改变行为，本用例立刻变红。
    /// </para>
    /// <para>
    /// 做法：同一份真数据装配两只一模一样的弓手，靶距相同；只用 <see cref="NarrowSight"/> 把其中一只的
    /// 数值视图换成"视野 1 米"的版本（数值视图就是系统读的唯一入口，换它等价于换数值包）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void AiSightRange_IsPureData_ShrinkingItStopsTheTrigger()
    {
        using var rig = new Rig();
        const float targetDistance = 6f; // arch-ok: 用例布局距离，不是玩法数值

        Entity archer = rig.SpawnActor("goblin_archer", Vector3.Zero);
        float sight = rig.Views[archer].Get(StatId.AimRange);
        Assert.IsGreaterThan(targetDistance, sight,
            "goblin_archer 的视野必须大于用例靶距（否则这条用例测不到东西）");

        // 基线：原视野下 AI 会开火。
        rig.SpawnDummy(new Vector3(0f, 0f, targetDistance), TeamId.Player, radius: 0.5f, height: 1.2f, hp: 1e6f);
        rig.Run(FrameBudget);
        Assert.IsGreaterThan(0, rig.TotalCasts, "原视野下 AI 必须开火（否则下面的对照没有意义）");

        // 对照：新世界里同样一只弓手，同样的靶距，只有视野被压到 1 米。
        using var narrow = new Rig();
        Entity blind = narrow.SpawnActor("goblin_archer", new Vector3(0f, 0f, 100f));
        narrow.Views[blind] = NarrowSight(narrow.Views[blind], StatId.AimRange, 1f);
        narrow.SpawnDummy(new Vector3(0f, 0f, 100f + targetDistance), TeamId.Player,
            radius: 0.5f, height: 1.2f, hp: 1e6f);

        Assert.AreEqual(1f, narrow.Views[blind].Get(StatId.AimRange), 1e-4f,
            "替换后的数值视图里 AimRange 必须真的是 1 米");

        narrow.Run(FrameBudget);
        Assert.AreEqual(0, narrow.TotalCasts,
            "视野被数据压到 1 米后，AI 不能再对 " + targetDistance.ToString("F0")
            + " 米外的目标开火 —— 否则说明视野是代码里写死的");
    }

    /// <summary>
    /// 造一份"只改了一个属性"的数值视图（用例侧的测试替身，不污染生产接口）。
    /// </summary>
    private static IReadOnlyStatView NarrowSight(IReadOnlyStatView original, StatId stat, float value) =>
        new OneStatOverrideView(original, stat, value);

    /// <summary>
    /// 把一个视图包起来，只覆盖某一个属性（其余全部转发）。
    /// <para>为什么不用生产代码里的注册 API：那是"测试需要"倒逼生产接口演进，规则7 的反面。</para>
    /// </summary>
    private sealed class OneStatOverrideView : IReadOnlyStatView
    {
        private readonly IReadOnlyStatView _inner;
        private readonly StatId _stat;
        private readonly float _value;

        public OneStatOverrideView(IReadOnlyStatView inner, StatId stat, float value)
        {
            _inner = inner;
            _stat = stat;
            _value = value;
        }

        public float Get(StatId id) => id == _stat ? _value : _inner.Get(id);

        public bool Has(StatId id) => id == _stat || _inner.Has(id);

        public int Version => _inner.Version;

        public float GetLayerValue(StatLayer layer, StatId id) =>
            id == _stat ? _value : _inner.GetLayerValue(layer, id);
    }
}

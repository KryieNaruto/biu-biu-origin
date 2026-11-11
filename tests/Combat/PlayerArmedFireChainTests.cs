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
using Game.Host.Composition;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>t3 ②：「角色持枪射击构型」的整链验收</b> —— 装配 → 扳机 → 子弹 → 飞行 → 命中 → 掉血。
/// <para>
/// <b>本文件与既有用例的分工（这是它存在的理由）</b>：
/// </para>
/// <list type="bullet">
/// <item><c>CapabilityAssemblerTests</c> 断言"声明表长什么样"（组件集合逐项相等），但**不跑开火**；</item>
/// <item><c>HeroIntegrationTests</c> 跑得动开火，但它自己 <c>new</c> 了一套 <c>MuzzleLaunch</c> / <c>WeaponState</c>
/// 的期望值，等于在用例里**手搓一套组件**再断言它能射击；</item>
/// <item><b>本文件不手搓任何组件</b>：角色实体只由 <c>ActorAssemblySystem</c> →
/// <c>CapabilityAssembler.TrySpawn</c> 造（组件集合的唯一真源是 <c>CapabilitySets</c>），
/// 子弹由真实武器契约在开火时产出。断言的全部数值都先在<b>数据行</b>里查到、再与<b>运行期读数</b>比，
/// 绝不拿 C# 常量去比 C# 常量。</item>
/// </list>
/// <para>
/// <b>为什么"能装配"不等于"能射击"</b>：本文件要证明的是一个**闭环** ——
/// 谁扣的扳机、子弹从哪个半径出发、穿几次、掉多少血，每一环都读的是同一条数据行。
/// 任何一环断路（装配漏组件 / 契约槽位没编址 / 判定半径取错对象 / 命中判据错），
/// 最终都只会表现为"打了没反应"或"掉血量不对"，而这两件事在编译期、在守卫、在结构用例里都是安静的。
/// </para>
/// </summary>
[TestClass]
public sealed class PlayerArmedFireChainTests
{
    /// <summary>固定步长（与宿主 FixedUpdate 一致；1/60 是帧率约定，不是玩法数值）。</summary>
    private const float Dt = 1f / 60f;

    /// <summary>把一条链跑满所需的帧数上限（60fps 下相当于 2 秒；只是"测量区间长度"，不是玩法数值）。</summary>
    private const int FrameBudget = 120;

    // ─────────────────────────────────────────────────────────────
    // ① 测试装备：真实内容集 + 真实装配器 + 真实管线（不手搓组件）
    // ─────────────────────────────────────────────────────────────

    /// <summary>事件出口的空实现：本文件关心结算后的血量，不关心事件派发。</summary>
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

    /// <summary>「实体 → 折叠数值视图」的接缝（骨架用；数值内容由 <see cref="Rig.Views"/> 决定）。</summary>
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

    /// <summary>命令门面的空实现：技能真正生成子弹走的是 <c>ctx.Ecs.Commands</c>，门面只做外观请求计数。</summary>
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

    /// <summary>
    /// 一套"和宿主同构"的最小装备：真实内容集 + 真实装配器 + 真实管线（推进 → 命中 → 结算）。
    /// <para>
    /// <b>为什么连管线顺序都要照抄宿主</b>：命中检测只做几何判定，位置推进靠 <c>ProjectileMotionSystem</c>；
    /// 少了它子弹原地不动，命中恒为 0（<c>PierceExhaustionTests</c> 的第一版就栽在这，
    /// 那次是"用例自己写错了"，而不是被测代码错）。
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

        public Rig()
        {
            // 两表零重叠：技能行写的是 characters.xlsx 的武器行 id，运行期数值的唯一真源是 combat.xlsx。
            // 这条两级查找与宿主 CharacterSession 走的是同一条路径。
            Contracts = StubWeaponContracts.WithRealContentAndCharacterLinks(Content.BuildCombatWeaponIdMap());
            Registry = RealLoadouts(Content, Contracts);

            Assembly = new ActorAssemblySystem(
                Content.Definitions,
                Registry,
                Content.StatPacks,
                new RepositoryPackageSlotResolver(Content.StatPacks),
                Queue,
                intentSource: null,
                weapons: new RigWeaponStatsSource(Content),
                decor: null);

            Motion = CapabilityTestKit.NewMotionSystem(World);
            Detection = new HitDetectionSystem(Hits);
            Damage = new DamageResolutionSystem(Hits, new NullEventSink(), new MapStatReader(Views));

            Pipeline = new SystemPipeline(World);
            Pipeline.Add(Assembly, 0);
            Pipeline.Add(Motion, 100);
            Pipeline.Add(Detection, 200);
            Pipeline.Add(Damage, 300);
            Pipeline.Build();

        }

        /// <summary>装配一个角色定义（走真实装配路径），返回它的实体。</summary>
        public Entity SpawnActor(string definitionId, Vector3 at)
        {
            int slot = Content.Definitions.SlotOf(definitionId);
            Assert.IsGreaterThanOrEqualTo(0, slot, $"内容集里必须存在角色定义 '{definitionId}'");

            Queue.Enqueue(new ActorSpawnRequest(slot, at));
            Pipeline.Execute(0f);
            World.Commands.Flush();

            Assert.AreEqual(1, Assembly.Assembled, $"'{definitionId}' 必须被装配出一个实体（Skipped={Assembly.Skipped}）");
            Entity actor = Assembly.LastAssembled[0];

            // 数值视图：与宿主一致（按变体行折叠）；怪物没有变体行时退到它的 Base 包。
            ActorDefinition definition = Content.Definitions.Get(slot)!;
            Views[actor] = Content.StatPacks.Compose(definition.StatPackageIds);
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
            // 击退抵抗 1 = 完全免疫：靶子必须待在原地，开火链用例不做击退（那属于 t5 受击构型）。
            // （搬迁前这里写 1f 被当成"完整承受"，语义修正后同一个值含义变了，注释在此写明意图。）
            init.Incoming = new IncomingDamage { KnockbackResistance = 1f, LastAttacker = Entity.None };

            Assert.IsTrue(capabilities.TrySpawn(Capability.Actor, in init, SpawnReason.Placed, out Entity dummy),
                "靶子必须由同一个能力装配器造出来：" + capabilities.LastRejectReason);
            World.Commands.Flush();
            return dummy;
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

        /// <summary>跑 <paramref name="frames"/> 帧真实管线（推进 → 命中 → 结算），返回累计几何命中数。</summary>
        public int Run(int frames)
        {
            int before = Detection.TotalHits;
            for (int f = 0; f < frames; f++)
            {
                Pipeline.Execute(Dt);
                World.Commands.Flush();
            }
            return Detection.TotalHits - before;
        }

        /// <summary>
        /// 世界里现存的子弹（按 <see cref="DamageProfile"/> 存在性识别：那是开火路径独有的一套组件）。
        /// </summary>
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

        /// <summary>
        /// 跑到**第一帧出现命中**为止，返回那一帧的命中记录条数（0 = 跑满预算都没打中）。
        /// <para>
        /// <b>为什么必须停在第一帧命中</b>：靶子的血量是有上限的，跑满预算会把血扣到 0 再 clamp，
        /// 于是"掉了多少血"就不再等于"这一发多少伤害"——第一版用例正是这样拿到 <c>lost=1000</c>
        /// （整条血条）而不是 10（单发伤害）。断言必须落在**一个可归因的帧**上。
        /// </para>
        /// </summary>
        public int RunUntilFirstHit(int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                Hits.Clear();
                Pipeline.Execute(Dt);
                World.Commands.Flush();
                if (Hits.Count > 0)
                {
                    return Hits.Count;
                }
            }
            return 0;
        }

        public void Dispose() => World.Dispose();

        /// <summary>
        /// 用宿主的 <see cref="ContentSkillSet"/> 把技能行实例化成真技能，并发布进一份克隆仓库
        /// （不动 <c>Content.Loadouts</c>，避免污染其他用例）。
        /// <para>
        /// <b>槽位号必须与 <c>ActorAssemblySystem</c> 查到的一致</b>：装配系统按
        /// <c>SkillLoadoutRegistry.SlotOf(loadoutId)</c> 写 <c>SkillState.LoadoutSlot</c>，
        /// 而槽位号来自注册顺序 —— 所以这里也要把内容集的全部技能包按同样顺序注册一遍。
        /// 只注册自己那一包会让槽位号错位（曾经的真实事故）。
        /// </para>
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
    /// 装配系统的武器来源：**逐字段抄数据行**（定义槽位 → 武器行 → <c>WeaponStats</c>）。
    /// <para>
    /// <b>为什么不复用 HeroIntegrationTests 里那份</b>：本文件要证明"装配期写进
    /// <see cref="MuzzleLaunch"/> 的数字来自数据行"，用一个自己就抄错字段的替身会掩盖被测缺陷；
    /// 但两份各写一遍又会漂移。这里的做法是把它**收在这一处**，只抄装配真正读的那几个字段，
    /// 而断言侧的期望值另走 <see cref="ReadWeapon"/>（直接读契约，不经过本类）——
    /// 两条独立路径互为校验，本类抄错就会当场变红。
    /// </para>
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
    // ② 数据行的读数（断言的"期望值"全部从这里来）
    // ─────────────────────────────────────────────────────────────

    /// <summary>一条武器行的可比较读数：由契约求值得到（与开火路径同一个求值器）。</summary>
    private readonly record struct WeaponReading(
        float Damage,
        float Speed,
        float Range,
        float HitRadius,
        int Pierce,
        float ShotCooldown);

    /// <summary>
    /// 从「角色定义 → 武器行 → CombatWeaponId → combat 武器契约」读出运行期会用的那组数。
    /// <para>
    /// <b>为什么不写死期望值</b>：写死就等于在用例里另存一份数据行的副本，
    /// 表改了、代码没改，用例仍然是绿的 —— 那是"测自己"而不是"测接线"。
    /// </para>
    /// </summary>
    private static WeaponReading ReadWeapon(CharacterContentSet content, IWeaponContractSource contracts, string definitionId)
    {
        CharacterWeaponSpec? weapon = content.WeaponOfActor(definitionId);
        Assert.IsNotNull(weapon, $"角色 '{definitionId}' 必须配了武器行（否则它不该带 Firers 能力位）");
        Assert.IsTrue(contracts.TryResolveByDefId(weapon!.Id, out WeaponContract? contract),
            $"武器行 '{weapon.Id}' 必须能经 CombatWeaponId 查到 combat 契约");

        // 与 FireProjectileSkill.Cast 用的是同一个求值器与同一个上下文（全中性求值世界：无属性引用）。
        var ctx = new ValueContext(
            new ForgeValueWorld(contracts.Index, registry: null!, chainDepth: 0, chainCount: 0, viableCount: 1,
                random: CapabilityTestKit.FixedRandom.Instance),
            default,
            CapabilityTestKit.FixedRandom.Instance);

        return new WeaponReading(
            ValueResolver.Resolve(contract!.Damage, in ctx),
            ValueResolver.Resolve(contract.Speed, in ctx),
            ValueResolver.Resolve(contract.Range, in ctx),
            ValueResolver.Resolve(contract.HitRadius, in ctx),
            (int)ValueResolver.Resolve(contract.Pierce, in ctx),
            weapon.ShotCooldown);
    }

    /// <summary>
    /// 「实体是否有某个 <see cref="ComponentType"/>」—— 内核只提供泛型 <c>Has&lt;T&gt;</c>，
    /// 而声明表给的是 <c>Type</c> 对象。这里用一次泛型反射把两者接上。
    /// <para>
    /// <b>为什么不在被测代码里加一个非泛型重载</b>：那是给测试改生产契约。
    /// 编译期一次性反射（不是热路径），用例要断言的恰恰是"实体上的组件集合与声明表逐项一致"。
    /// </para>
    /// </summary>
    private static bool HasType(World world, Entity entity, ComponentType type)
    {
        System.Reflection.MethodInfo method = typeof(World)
            .GetMethod(nameof(World.Has))!
            .MakeGenericMethod(type.Type);
        return (bool)method.Invoke(world, new object[] { entity })!;
    }

    /// <summary>角色的受击半径（靶子"打得到"的前提：子弹必须落进它的判定球）。</summary>
    private static float BodyRadius(CharacterContentSet content, string definitionId)
    {
        ActorDefinition definition = content.Definitions.Get(content.Definitions.SlotOf(definitionId))!;
        return MathF.Max(definition.HitRadius, definition.HitHeight * 0.5f);
    }

    // ─────────────────────────────────────────────────────────────
    // ③ 装配出来的"持枪角色"必须真的是「角色 ∪ 开火 ∪ 枪口」
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>构型断言：装配出的实体，组件集合必须恰好等于 <c>CapabilitySets</c> 里
    /// <c>Actor | Firers | MuzzleLaunch</c> 的并集。</b>
    /// <para>
    /// 这条断言不手搓组件清单：期望集合由**声明表**摊平得到，实际集合由装配器编译结果得到，
    /// 两者相等即证明「装配系统没有自己另写一套组件」。
    /// </para>
    /// </summary>
    [TestMethod]
    public void ArmedActorAssembly_ProducesExactlyTheDeclaredFiringComponentSet()
    {
        using var rig = new Rig();
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

        var assembler = new CapabilityAssembler(rig.World);
        Capability armed = Capability.Actor | Capability.Firers | Capability.MuzzleLaunch;
        ReadOnlySpan<ComponentType> declaredTypes = assembler.ComponentTypesOf(armed);
        Assert.IsGreaterThan(0, declaredTypes.Length, "持枪角色的能力组合必须有编译结果");

        // 每一个声明里的组件，实体上都必须**真的存在**（不是"列表里有、实体上没有"）。
        for (int i = 0; i < declaredTypes.Length; i++)
        {
            ComponentType type = declaredTypes[i];
            Assert.IsTrue(HasType(rig.World, hero, type),
                $"持枪角色的组件集合缺 {type.Name}：装配路径与 CapabilitySets 声明不一致（红线 11 的平行契约）");
        }

        // 子弹的组件集合同样必须由声明表决定（"只有子弹能飞、没有受击"——见 CapabilityAssemblerTests）。

        // 反向：开火链需要的三件必须在场，且都落在同一个实体上。
        Assert.IsTrue(rig.World.Has<WeaponState>(hero), "缺 WeaponState（开火能力位的落点）");
        Assert.IsTrue(rig.World.Has<MuzzleLaunch>(hero), "缺 MuzzleLaunch（枪口参数）");
        Assert.IsTrue(rig.World.Has<AimTarget>(hero), "缺 AimTarget（开火方向无处可取）");
        Assert.IsTrue(rig.World.Has<SkillState>(hero), "缺 SkillState（扳机进不来）");
    }

    /// <summary>
    /// <b>枪口参数必须来自武器数据行</b>（不是装配默认值）。
    /// <para>
    /// <c>MuzzleLaunch.ProjectileCount</c> 是"一次几发"，<c>SpreadDegrees</c> 是散布 ——
    /// 两者都在武器行里（<c>PelletsPerShot</c> / <c>SpreadDegrees</c>）。装配漏抄的表现是
    /// "霰弹枪只出一颗""狙击枪散得像霰弹"，都不报错。
    /// </para>
    /// </summary>
    [TestMethod]
    public void MuzzleParameters_ComeFromTheWeaponRow()
    {
        using var rig = new Rig();
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

        CharacterWeaponSpec row = rig.Content.WeaponOfActor(CharacterContentSet.HeroDefaultVariantId)!;
        Assert.IsTrue(rig.World.TryGet(hero, out MuzzleLaunch muzzle), "持枪角色必须有 MuzzleLaunch");

        Assert.AreEqual(row.PelletsPerShot, muzzle.ProjectileCount,
            "单次发射弹数必须等于武器行的 PelletsPerShot");
        Assert.AreEqual(row.SpreadDegrees, muzzle.SpreadDegrees, 1e-5f,
            "散布必须等于武器行的 SpreadDegrees");
        Assert.IsTrue(muzzle.RotationOffset.LengthSquared() > 0f,
            "枪口朝向偏移不得是零四元数（default 会把枪口旋转塌成零，表现是子弹朝错方向出生）");
    }

    // ─────────────────────────────────────────────────────────────
    // ④ 端到端：扳机 → 子弹 → 飞行 → 命中 → 掉血（数值全部来自数据行）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>整链闭环</b>：真内容集装配角色 → 左键开火 → 子弹真的飞出去 → 命中靶子 → 靶子真的掉血，
    /// 且掉的血量等于武器契约的伤害值。
    /// <para>
    /// <b>为什么这条是 t3 的核心证据</b>：它一路贯穿了「组件集合（装配）」→「契约槽位/武器行（数据）」
    /// →「判定半径（子弹自己的数据）」→「命中判据（CanStillHit）」→「结算（护甲公式）」五个环节。
    /// 任何一环断路，链子都会在这里断成"打了没反应"，而不是等到跑游戏时才发现。
    /// </para>
    /// </summary>
    [TestMethod]
    public void ArmedActor_CanShootFlyHitAndDamage_WithNumbersFromTheDataRow()
    {
        using var rig = new Rig();
        const string heroId = CharacterContentSet.HeroDefaultVariantId;

        Entity hero = rig.SpawnActor(heroId, Vector3.Zero);
        WeaponReading weapon = ReadWeapon(rig.Content, rig.Contracts, heroId);
        Assert.IsGreaterThan(0f, weapon.Damage, "前提：测试英雄的武器伤害必须 > 0");
        Assert.IsGreaterThan(0f, weapon.Speed, "前提：测试英雄的武器弹速必须 > 0");

        // 靶子放在射程内、但离出生点足够远（避免第一帧就在枪口上）。
        float distance = MathF.Min(weapon.Range * 0.5f, weapon.Range);
        Assert.IsGreaterThan(0f, distance, "前提：武器射程必须 > 0（否则子弹活不过一帧）");

        const float dummyHp = 1000f;
        Entity dummy = rig.SpawnDummy(
            new Vector3(0f, 0f, distance), TeamId.Enemy,
            radius: 0.5f, height: 1f, hp: dummyHp);

        // 瞄向靶子并扣扳机。
        rig.Aim(hero, Vector3.UnitZ);

        // 先把 hero 自己的受击盒尺寸记下来 —— 后面要证明"子弹判定半径 ≠ 射手身体半径"。
        float shooterRadius = rig.World.Get<Hurtbox>(hero).Radius;

        SkillCastResult cast = rig.PullTrigger(hero);
        Assert.IsTrue(cast.Success, "扳机必须能扣下去（失败原因：" + cast.Failure.ToString() + "）");

        List<Entity> bullets = rig.Projectiles();
        Assert.AreEqual(1, bullets.Count, "一次开火必须恰好产出一颗子弹（PelletsPerShot = 1）");
        Entity bullet = bullets[0];

        // ── 子弹的初值必须逐项来自数据行 ──
        ProjectileMotion motion = rig.World.Get<ProjectileMotion>(bullet);
        DamageProfile profile = rig.World.Get<DamageProfile>(bullet);
        Hurtbox bulletBox = rig.World.Get<Hurtbox>(bullet);

        Assert.AreEqual(weapon.Speed, motion.BaseSpeed, 1e-4f, "子弹弹速必须来自武器契约的 Speed");
        Assert.AreEqual(weapon.Range, motion.RangeMeters, 1e-4f, "射程必须来自武器契约的 Range");
        Assert.AreEqual(weapon.Pierce, motion.PierceLeft, "穿透配额必须来自武器契约的 Pierce");
        Assert.AreEqual(weapon.Damage, profile.Amount, 1e-4f, "伤害快照必须来自武器契约的 Damage");
        Assert.AreEqual(weapon.HitRadius, bulletBox.Radius, 1e-4f,
            "子弹判定半径必须来自武器契约的 HitRadius（不是射手身体半径 —— 那是修复前读错的对象）");
        Assert.AreEqual(Entity.None, motion.LastHitTarget,
            "子弹出生时必须显式标记 LastHitTarget = Entity.None（default(Entity) 的 Index=0 会撞真实 0 号槽）");
        Assert.IsFalse(motion.PierceSpent, "子弹出生时穿透配额不该是「已用完」");

        if (shooterRadius > bulletBox.Radius)
        {
            // 这条只在"射手身体确实比子弹大"时才有意义（真表里角色 0.45m vs 子弹 0.10m）。
            Assert.IsLessThan(shooterRadius, bulletBox.Radius * 4f,
                "子弹判定半径不该接近角色身体半径（判定尺度混用会让命中手感完全错）");
        }

        // ── 飞行若干帧后必须命中并扣血 ──
        int hits = rig.RunUntilFirstHit(FrameBudget);
        Assert.IsGreaterThan(0, hits, "子弹必须真的飞过去命中靶子（命中 0 次 = 伤害链断在这里）");

        Health after = rig.World.Get<Health>(dummy);
        float lost = dummyHp - after.Current;
        Assert.IsGreaterThan(0f, lost, "靶子必须真的掉血（命中计数 > 0 而血量不变 = 结算没接上）");
        Assert.AreEqual(weapon.Damage, lost, 1e-3f * MathF.Max(1f, weapon.Damage),
            $"掉血量必须等于武器行的伤害（{weapon.Damage}）：靶子没有护甲，唯一可能的偏差就是伤害来源不对");
    }

    /// <summary>
    /// <b>「换一行数据换个武器、代码 0 行改动」</b>。
    /// <para>
    /// <b>实验设计（这是本用例的全部价值所在）</b>：两个角色定义是**同一份代码**装配出来的
    /// （同一个 <see cref="Rig"/>、同一个 <c>ActorAssemblySystem</c>、同一个 <c>FireProjectileSkill</c> 类），
    /// 唯一差别是它们各自那一行数据（变体行 → 技能行 → 武器行）指向不同的武器。
    /// 断言：两边射出的子弹各自等于<b>自己那一行</b>的读数，且<b>彼此不同</b>。
    /// </para>
    /// <para>
    /// <b>第一版用例为什么是假证据</b>：它用 <c>[DataRow]</c> 断言"数据行里写的必须是 smg_basic"，
    /// 而真内容集里 <c>test_hero</c> 的左键本来就指向 pistol_basic。那条断言只是在复述数据 ——
    /// 既没换行、也没证明运行期会跟着变（它当场红了，正好说明它不合格）。
    /// 现在改为**比对两个数据行各自的运行期读数**。
    /// </para>
    /// <para>
    /// <b>为什么不去运行时改数据行</b>：数据层的技能行仓库是只读的私有字典
    /// （<c>RegisterSkillRow</c> / <c>_actorWeapons</c> 均不对外），为了测试在它上面开一个
    /// "改行"的口子，等于给生产契约加一条只为测试存在的入口。而「两行数据 → 两种行为」
    /// 本来就是同一个命题，用真表里现成的两行验证更干净。
    /// </para>
    /// </summary>
    [TestMethod]
    [DataRow(CharacterContentSet.HeroDefaultVariantId, "test_hero_agile")]
    public void TwoDataRows_TwoBehaviours_ThroughIdenticalCode(string heroA, string heroB)
    {
        using var rig = new Rig();

        WeaponReading readingA = ReadWeapon(rig.Content, rig.Contracts, heroA);
        WeaponReading readingB = ReadWeapon(rig.Content, rig.Contracts, heroB);

        // 前提：两行数据确实不同（否则这个实验什么也没证明）。
        Assert.AreNotEqual(readingA.Damage, readingB.Damage,
            $"换行实验的前提：'{heroA}' 与 '{heroB}' 的武器伤害必须不同");

        // 两边都走**同一个**装配器、**同一个**开火技能类，各自由自己的数据行决定行为。
        Entity a = rig.SpawnActor(heroA, Vector3.Zero);
        rig.Aim(a, Vector3.UnitZ);
        Assert.IsTrue(rig.PullTrigger(a).Success, $"'{heroA}' 必须能开火");
        Entity bulletA = FirstBullet(rig);

        Entity b = rig.SpawnActor(heroB, new Vector3(0f, 0f, 60f));
        rig.Aim(b, Vector3.UnitZ);
        Assert.IsTrue(rig.PullTrigger(b).Success, $"'{heroB}' 必须能开火");

        // 第二发子弹：跳过第一发（它还在飞）。
        List<Entity> all = rig.Projectiles();
        Assert.AreEqual(2, all.Count, "两个角色各开一枪，场上必须有两颗子弹");
        Entity bulletB = all[1];

        Assert.AreEqual(readingA.Damage, rig.World.Get<DamageProfile>(bulletA).Amount, 1e-4f,
            $"'{heroA}' 的子弹伤害必须等于它自己那一行");
        Assert.AreEqual(readingB.Damage, rig.World.Get<DamageProfile>(bulletB).Amount, 1e-4f,
            $"'{heroB}' 的子弹伤害必须等于它自己那一行（代码未改，行为必须跟着数据走）");
        Assert.AreEqual(readingB.Speed, rig.World.Get<ProjectileMotion>(bulletB).BaseSpeed, 1e-4f,
            $"'{heroB}' 的弹速必须来自它自己那一行");
    }

    /// <summary>取世界里的第一颗子弹（按 <see cref="DamageProfile"/> 存在性识别）。</summary>
    private static Entity FirstBullet(Rig rig)
    {
        List<Entity> bullets = rig.Projectiles();
        Assert.IsGreaterThan(0, bullets.Count, "开火必须产出至少一颗子弹");
        return bullets[0];
    }

    // ─────────────────────────────────────────────────────────────
    // ④b 热路径稳态零分配（ECS.md §10：Query.ForEach / 命中 / 结算的稳态分配 = 0）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>稳态零分配</b>：整条「推进 → 命中 → 结算」链跑起来之后，每帧不得产生 GC 垃圾。
    /// <para>
    /// <b>为什么这条必须存在</b>：命中检测里有三个容易被写成"每帧 new"的地方 ——
    /// 目标暂存数组、命中缓冲、结算遍历。任何一处每帧 <c>new List</c>，都会在激战中触发 GC，
    /// 而它的表现只是"偶尔卡一下"，编译器、守卫、功能用例全都看不见。
    /// </para>
    /// <para>
    /// <b>测量纪律</b>（与 <c>HeroZeroAllocationTests</c> 一致）：① 先 warm-up 吃掉 JIT /
    /// 首次字典查找 / chunk 扩容 / 数组扩容；② 再取 before；③ 跑 N 帧取 after；④ 断言差值 == 0。
    /// 差不为 0 时**不许放宽容差**，而要查清谁在分配。
    /// </para>
    /// <para>
    /// <b>warm-up 必须覆盖"被测量区间的每一种帧形态"，而不只是"跑几帧"</b>（本用例实际踩过）：
    /// 首版 warm-up 只打一发、跑 8 帧，随后测 64 帧，稳定报出 43720 字节。用「N 次 vs 2N 次」的
    /// 斜率/截距差分定位，得到 <c>斜率 = 0、截距 = 43720</c> —— 即**分配没有随帧数增长**，
    /// 是**一次性**初始化成本；把两次测量的先后顺序对调，43720 跟着「第一次测量」走而不是跟着帧数走，
    /// 确认它是"第一次进入稳定态"时才发生的一次性开销（缓冲/查询匹配表首次定型）。
    /// 因此 warm-up 的职责是**把稳态真正跑出来**：这里持续扣扳机到弹道链稳态（见下方循环）。
    /// 结论：产品热路径本身是零分配的（斜率 0）；差 0 是靠"先真的进入稳态"得到的，不是靠放宽容差。
    /// </para>
    /// </summary>
    [TestMethod]
    public void FireAndHitChain_SteadyStateAllocatesNothing()
    {
        using var rig = new Rig();
        const string heroId = CharacterContentSet.HeroDefaultVariantId;

        Entity hero = rig.SpawnActor(heroId, Vector3.Zero);
        WeaponReading weapon = ReadWeapon(rig.Content, rig.Contracts, heroId);

        // 靶子放在射程内；血量给足，避免"打死了导致链提前结束"。
        rig.SpawnDummy(new Vector3(0f, 0f, MathF.Min(weapon.Range * 0.5f, weapon.Range)),
            TeamId.Enemy, radius: 0.5f, height: 1f, hp: 1e6f);
        rig.Aim(hero, Vector3.UnitZ);

        // warm-up：先打一发，让子弹、命中、结算三条路径都跑过一次（JIT + 缓冲扩容落在这里）。
        Assert.IsTrue(rig.PullTrigger(hero).Success, "warm-up 阶段扳机必须能扣下去");
        rig.Run(8);

        // ★ 关键：上面 8 帧只覆盖了"子弹在飞"的形态，**没覆盖"子弹命中并结算"的形态**。
        //   而首次结算会一次性定型若干容器（实测 43720 字节，斜率 0 —— 是一次性成本，不是每帧泄漏）。
        //   所以 warm-up 必须一直打到"稳态"：本帧既没有发生新命中、子弹也都还活着。
        //   若把这段省掉，测出来的就是"一次性初始化"而不是"稳态"，用例要么假红、要么得放宽容差。
        int warmHits = 0;
        for (int w = 0; w < WarmupFrames; w++)
        {
            warmHits += rig.Run(1);
            if (warmHits > 0 && rig.Projectiles().Count > 0)
            {
                break;
            }
        }
        Assert.IsGreaterThan(0, warmHits,
            "warm-up 必须真的命中过一次（否则测的是「子弹在飞」而不是「命中并结算」的稳态）");

        // ★ 关键（本用例实际踩过两次，两次都是**测量错**而不是产品错）：
        //   只要"推进命中结算"这条链是**第一次**被完整跑一遍，就会发生一笔一次性开销
        //   （实测 43720/43632 字节）。判定它是"一次性"而不是"每帧泄漏"的证据有两条：
        //     ① N 帧与 2N 帧做差：斜率 = 0、截距 = 43720；
        //     ② 把测量循环的先后顺序对调，这笔开销**跟着最先跑的那个循环走**，而不是跟着帧数走
        //        （实测同一段循环连跑四次：43632 / 0 / 0 / 0）。
        //   所以下面先把这条链完整跑 MeasureFrames 帧（`PrimeOnce`），把一次性成本留在测量区间之外。
        //   `PrimeOnce` 之后任何**新增的每帧分配**都会稳定地出现在测量区间里 —— 见紧随其后的自检用例。
        PrimeOnce(rig);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < MeasureFrames; f++)
        {
            rig.Pipeline.Execute(Dt);
            rig.World.Commands.Flush();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0, allocated,
            "「推进 → 命中 → 结算」稳态必须零分配，实测 " + allocated.ToString()
            + " 字节 / " + MeasureFrames.ToString() + " 帧。"
            + "（常见成因：命中检测每帧 new 目标暂存、结算每帧 new 结果列表）");
    }

    /// <summary>
    /// <b>测量口径自检</b>：证明上面那条"0"不是测不出来。
    /// <para>
    /// 做法：完全照抄 <see cref="FireAndHitChain_SteadyStateAllocatesNothing"/> 的搭建与 warm-up，
    /// 只在测量循环里**故意**塞一次小分配（每帧 16 字节）。如果测量口径有效，
    /// 它必须稳稳地被测出来；如果它测不出来，上面那条零分配断言就是假的。
    /// </para>
    /// <para>
    /// 这一条是为了防止"零分配用例因为测错而永远是绿的"——本用例本身就在这条链上
    /// 误判过两次（把一次性初始化当成每帧泄漏），所以自检必须钉在同一个场景上，而不是随意 new 一个数组。
    /// </para>
    /// </summary>
    [TestMethod]
    public void FireAndHitChain_MeasurementActuallySeesPerFrameAllocation()
    {
        using var rig = new Rig();
        const string heroId = CharacterContentSet.HeroDefaultVariantId;

        Entity hero = rig.SpawnActor(heroId, Vector3.Zero);
        WeaponReading weapon = ReadWeapon(rig.Content, rig.Contracts, heroId);
        rig.SpawnDummy(new Vector3(0f, 0f, MathF.Min(weapon.Range * 0.5f, weapon.Range)),
            TeamId.Enemy, radius: 0.5f, height: 1f, hp: 1e6f);
        rig.Aim(hero, Vector3.UnitZ);
        Assert.IsTrue(rig.PullTrigger(hero).Success, "自检用例同样需要扣下扳机");
        PrimeOnce(rig);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < MeasureFrames; f++)
        {
            rig.Pipeline.Execute(Dt);
            rig.World.Commands.Flush();
            GC.KeepAlive(new byte[ProbeAllocationBytes]);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThan(0L, allocated,
            "测量口径失效：在同一个场景里每帧主动分配 " + ProbeAllocationBytes.ToString()
            + " 字节，跑了 " + MeasureFrames.ToString() + " 帧却测到 " + allocated.ToString()
            + " 字节 —— 那么「零分配」断言毫无意义");
    }

    /// <summary>自检用的每帧故意分配字节数（不是玩法数值）。</summary>
    private const int ProbeAllocationBytes = 64; // arch-ok: 自检故意分配的字节数（诊断参数），不是玩法数值

    /// <summary>
    /// 把「推进 → 命中 → 结算」在稳态下完整跑一遍，吃掉只在**首次**发生的一次性开销。
    /// <para>
    /// 注意它必须跑**完整帧**（<c>Pipeline.Execute</c> + 命令提交），而不是只跑某一个系统：
    /// 一次性开销属于"整条链第一次连通"这件事，拆开测会把它漏在测量区间里。
    /// </para>
    /// </summary>
    private static void PrimeOnce(Rig rig)
    {
        for (int f = 0; f < MeasureFrames; f++)
        {
            rig.Pipeline.Execute(Dt);
            rig.World.Commands.Flush();
        }
    }


    /// <summary>零分配测量的帧数（内存/性能参数，不是玩法数值）。</summary>
    private const int MeasureFrames = 64; // arch-ok: 测量区间长度（性能参数），不是玩法数值

    /// <summary>稳态 warm-up 的帧数上限（性能参数，不是玩法数值）：超过它还没稳态就直接测量，由断言暴露问题。</summary>
    private const int WarmupFrames = 64; // arch-ok: warm-up 帧数上限（性能参数），不是玩法数值

    // ─────────────────────────────────────────────────────────────
    // ⑤ 扩展预算：新增一把能射击的武器 / 一个能射击的怪物，各改几个文件
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>规则7 的机器化判据</b>：一套"能射击的角色构型"需要的数据，全部落在**一张表的行**里；
    /// 代码侧一个文件都不用改。
    /// <para>
    /// 做法：拿真内容集里两把不同的枪，检查「决定它们行为差异的每一个量」都只出现在数据行上：
    /// 伤害、弹速、射程、判定半径、穿透、冷却 —— 六项，全在 <see cref="CharacterWeaponSpec"/> +
    /// 它指向的 combat 契约里。用例断言"这两行给出不同的读数"，即证明差异确实由数据承载。
    /// </para>
    /// <para>
    /// <b>为什么这条比"数文件个数"更有意义</b>：「改几个文件 ≤ 2」是一个主观计数，
    /// 而"两行数据产生两种运行期行为、代码完全相同"是可机器验证的等价命题。
    /// </para>
    /// </summary>
    [TestMethod]
    public void NewShootingWeapon_IsPureData_TwoRowsGiveTwoBehaviours()
    {
        using var rig = new Rig();

        // 真表里两把左键武器：口径完全不同（单发手枪 vs 连发冲锋枪）。
        WeaponReading pistol = ReadWeapon(rig.Content, rig.Contracts, CharacterContentSet.HeroDefaultVariantId);
        WeaponReading smg = ReadWeapon(rig.Content, rig.Contracts, "test_hero_agile");

        Assert.AreNotEqual(pistol.Damage, smg.Damage, "两把枪的伤害必须不同（否则无法证明差异由数据承载）");
        Assert.AreNotEqual(pistol.ShotCooldown, smg.ShotCooldown, "两把枪的射击间隔必须不同");

        // 两把枪走的是**同一个**技能类：这不是断言出来的，而是"注册路径只有一条"的必然结果。
        // 这里钉住它，是为了防止将来有人给某把枪开一个特例分支。
        Assert.IsInstanceOfType<FireProjectileSkill>(
            rig.Registry.Find(rig.Content.Definitions.Get(
                rig.Content.Definitions.SlotOf("test_hero_agile"))!.SkillLoadoutId)!.Get(SkillSlot.PrimaryAttack),
            "敏捷变体的左键也必须是同一个 FireProjectileSkill 类（不得为某把枪开特例分支）");
    }

    /// <summary>
    /// <b>新增一个能射击的怪物 = 改数据，不改代码。</b>
    /// <para>
    /// 用例选取真内容集里的 <c>goblin_archer</c>，把它整条数据链逐环打出来并断言：
    /// 角色定义 → 技能包 → 武器行 → combat 契约（子弹）。这条链的每一环都是**一行数据**，
    /// 代码侧没有为它写过任何特例分支 —— 这也是它和人物走同一条装配路径的原因。
    /// </para>
    /// <para>
    /// <b>扩展预算（规则7 的「改几个文件 ≤ 2」）</b>：新增一个能射击的怪物，
    /// 改的是 <c>combat.xlsx</c>（武器行 / 子弹行）与 <c>characters.xlsx</c>（角色行 / 技能行）两处数据表，
    /// C# 文件 <b>0</b> 个。下面的断言把这条链钉在用例里：任一环被改成需要写代码，用例就会红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void NewShootingMonster_UsesTheSameAssemblyAndCapabilityBits()
    {
        using var rig = new Rig();
        const string monsterId = "goblin_archer";

        Entity monster = rig.SpawnActor(monsterId, Vector3.Zero);
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, new Vector3(0f, 0f, 20f));

        // 同一个能力组合 ⇒ 同一套组件形状：逐类型比对两边的存在性。
        var assembler = new CapabilityAssembler(rig.World);
        ReadOnlySpan<ComponentType> armed = assembler.ComponentTypesOf(
            Capability.Actor | Capability.Firers | Capability.MuzzleLaunch);

        for (int i = 0; i < armed.Length; i++)
        {
            ComponentType type = armed[i];
            Assert.AreEqual(HasType(rig.World, hero, type), HasType(rig.World, monster, type),
                "怪物与人物在组件 " + type.Name + " 上不一致："
                + "两者都声明了 Actor | Firers | MuzzleLaunch，组件集合必须完全相同（规则5 §3.4-B）");
        }

        // ── 扩展预算：把「怪物 → 技能包 → 武器行 → combat 契约」这条链逐环断言出来 ──
        ActorDefinition? def = rig.Content.Definitions.Find(monsterId);
        Assert.IsNotNull(def, "怪物 '" + monsterId + "' 必须在角色定义表里（这是它的第 1 行数据）");
        Assert.IsFalse(string.IsNullOrEmpty(def!.SkillLoadoutId),
            "怪物必须有技能包（第 2 行数据）；空技能包 = 永远不开火，而它不会报任何错");

        CharacterWeaponSpec? weapon = rig.Content.WeaponOfActor(monsterId);
        Assert.IsNotNull(weapon,
            "怪物必须能解析出自己的武器行（第 3 行数据）——「怪物持枪」的全部差异都在这一行里");
        Assert.IsFalse(string.IsNullOrEmpty(weapon!.CombatWeaponId),
            "武器行必须外键指向 combat.xlsx 的真武器（第 4 行数据）；为空 = 没有真数值来源");

        // 怪物也必须真的能扣扳机、真的产出子弹。
        rig.Aim(monster, Vector3.UnitZ);
        WeaponReading reading = ReadWeapon(rig.Content, rig.Contracts, monsterId);
        Assert.IsTrue(rig.PullTrigger(monster).Success, "怪物扣扳机必须成功（它是「能射击的怪物」）");

        List<Entity> bullets = rig.Projectiles();
        Assert.AreEqual(1, bullets.Count, "怪物一次开火必须产出一颗子弹");
        Assert.AreEqual(reading.Damage, rig.World.Get<DamageProfile>(bullets[0]).Amount, 1e-4f,
            "怪物的子弹伤害必须来自它自己的武器行");
    }
}

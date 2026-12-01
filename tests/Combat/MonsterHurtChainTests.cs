using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using BiuBiuOrigin.Tests.Characters;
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
/// <b>t5 构型：怪物受击（扣血 / 无敌帧 / 闪白 / 击退 / 死亡）。</b>
/// <para>
/// 本文件要证明的一句话是：<b>「受击」是能力，不是角色类型。</b>怪物与玩家装的是同一套组件、
/// 跑的是同一条 <c>IncomingDamageSystem → HitDetectionSystem → DamageResolutionSystem</c> 链，
/// 差异只在数值包那一行。
/// </para>
/// <para>
/// <b>⚠ 取数源与生产现状的差异（读本文件的人必须先知道这一条）</b>：
/// 本文件的台架经 <c>CharacterXlsxBinder</c> 读 <c>data/excel/characters.xlsx</c> <b>真表</b>取期望值，
/// 而**生产运行期当前仍走 <c>CharacterContentSet.BuildBuiltinV1()</c>（手写副本）** ——
/// <c>TrainingRoomScene.cs:164</c> / <c>DungeonDebugScene.cs:884</c> 都是这么建的，
/// <c>CharacterXlsxBinder</c> 只存在于 <c>tests/</c> 下。
/// </para>
/// <para>
/// 所以：<b>本文件通过 ≠ 游戏里已经在读表</b>。这里验的是"表里的数是对的、受击链照它跑"，
/// 「<c>characters.xlsx</c> → 生产运行期」这条接线是 t6 的活，缺口登记在 ARCHITECTURE §26.9。
/// 用真表而不是内置副本，正是因为内置副本会随同步进度漂移 —— 拿它当期望值等于"拿实现验实现"。
/// </para>
/// <para>
/// <b>为什么用例不手搓一条 <see cref="HitRecord"/> 就算完</b>：手搓记录只能证明"结算系统会扣血"，
/// 证明不了"受击是一套搭在能力位上的组件集合"。所以主用例走完整链路
/// （开火 → 飞行 → 命中检测 → 结算），只有需要精确控制"一帧内落几发"时才直接往
/// <see cref="HitBuffer"/> 里追加记录 —— 那是**注入**，不是**替代**：注入之后仍然由真的
/// <see cref="DamageResolutionSystem"/> 结算。
/// </para>
/// <para>
/// <b>参数一律从数值包读</b>：护甲 / 软化常数 / 无敌帧 / 闪白 / 击退抵抗都经 <see cref="IActorStatReader"/>
/// 从真表的 <c>StatPacks</c> 折出来，用例的期望值也走同一个仓库算 —— 两条独立路径互为校验。
/// 系统里任何一个写死的数字都会让这些断言变红。
/// </para>
/// </summary>
[TestClass]
public sealed class MonsterHurtChainTests
{
    /// <summary>固定步长（与宿主 FixedFramePipeline 的常见档位一致；不是玩法数值）。</summary>
    private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

    /// <summary>单条用例最多跑多少帧（防止"永远打不中"变成死循环）。</summary>
    private const int FrameBudget = 240; // arch-ok: 循环上限（诊断参数），不是玩法数值

    /// <summary>浮点比较容差（单精度经多次乘除后的合理误差，不是玩法数值）。</summary>
    private const float Tolerance = 1e-4f; // arch-ok: 浮点比较容差（数值稳健性参数），不是玩法数值

    // ─────────────────────────────────────────────────────────────
    // ① 记账事件出口：把"发生了什么事"记下来，供断言读
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 记录型事件出口。<see cref="HostEventSink"/> 是业务层窄接口，系统只声明"发生了一件事"，
    /// 不知道事件去哪 —— 用例正好用它把事件**逐条记账**，从而断言"发生了几次"而不是"最终状态是什么"。
    /// <para>
    /// <b>为什么必须记账而不是只看血量</b>：「一次命中恰好扣一次血」与「两次命中各扣一半」的最终血量
    /// 可能相同，只有事件条数能区分。"死亡只发生一次"同理 —— 血量 clamp 到 0 之后再看血量永远是 0，
    /// 看不出它被杀了几次。
    /// </para>
    /// </summary>
    private sealed class RecordingEventSink : HostEventSink
    {
        /// <summary>每条伤害事件的 (目标, 伤害值)。</summary>
        public readonly List<(Entity Target, float Amount)> DamageEvents = new();

        /// <summary>每条几何命中事件的 (来源, 目标)。</summary>
        public readonly List<(Entity Source, Entity Target)> HitEvents = new();

        /// <summary>每条击杀事件的 (死者, 凶手)。</summary>
        public readonly List<(Entity Victim, Entity Killer)> KillEvents = new();

        /// <summary>每条攻击事件的 (来源, 槽位)。</summary>
        public readonly List<(Entity Source, SkillSlot Slot)> AttackEvents = new();

        public void RaiseDamageApplied(ActorHandle source, ActorHandle target, float amount, bool isCrit, DamageType type,
            int effectSlot, float hitStopMs, float shakeIntensity) =>
            DamageEvents.Add((target.Id, amount));

        public void RaiseHit(ActorHandle source, ActorHandle target, float x, float y, float z, DamageType type) =>
            HitEvents.Add((source.Id, target.Id));

        public void RaiseActorKilled(ActorHandle victim, ActorHandle killer, DamageType type) =>
            KillEvents.Add((victim.Id, killer.Id));

        public void RaiseActorAttacked(ActorHandle source, SkillSlot slot) =>
            AttackEvents.Add((source.Id, slot));

        public void RaiseLifetimeExpired(ActorHandle entity)
        {
        }

        public void RaiseEntityDestroyed(ActorHandle entity)
        {
        }

        /// <summary>清账（每条用例在自己的观测窗口开始时调）。</summary>
        public void Reset()
        {
            DamageEvents.Clear();
            HitEvents.Clear();
            KillEvents.Clear();
            AttackEvents.Clear();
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
    // ② 台架：受击方与攻击方都走真实装配路径
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 一条真管线：<c>ActorIntentSystem</c>(0) → <c>ActorAssemblySystem</c>(10) → <c>SkillCastSystem</c>(20)
    /// → 移动(50) → 子弹推进(100) → <c>IncomingDamageSystem</c>(150) → 命中检测(200) → 伤害结算(300)。
    /// <para>
    /// <b>顺序即契约</b>（<c>IncomingDamageSystem</c> 类注释写明）：先推进受击窗口 → 再判几何命中 → 再结算伤害。
    /// 本台架的排序刻意与生产管线一致，否则"无敌帧这一帧到底生效在命中前还是命中后"会随排序漂移。
    /// </para>
    /// </summary>
    private sealed class Rig : IDisposable
    {
        public readonly World World = new World();

        /// <summary>
        /// 内容源 = <b>characters.xlsx 真表</b>（经 <c>CharacterXlsxBinder</c>），不是内置副本。
        /// <para>
        /// <b>为什么必须读真表</b>：本任务的验收条件是"无敌帧/闪白/击退的数值来自数据"。
        /// 若台架用 <c>CharacterContentSet.BuildBuiltinV1()</c>（手写副本），那验的就是副本里写死的常量 ——
        /// 表改坏了照样绿，等于没验。用真表才有"改表即变"的可证伪性。
        /// </para>
        /// <para>
        /// 顺带钉住一个比数据更深的东西：生产运行期（<c>TrainingRoomScene</c> / <c>DungeonDebugScene</c>）
        /// 目前**仍然用 <c>BuildBuiltinV1()</c>**，`characters.xlsx` 还没有接进生产。
        /// 本台架走 binder 是有意的：本任务先保证「表里的数是对的」，生产接线归 t6。
        /// </para>
        /// </summary>
        public readonly CharacterContentSet Content;

        public readonly Dictionary<Entity, IReadOnlyStatView> Views = new();
        public readonly ActorSpawnQueue Queue = new();
        public readonly ActorAssemblySystem Assembly;
        public readonly HitBuffer Hits = new();
        public readonly RecordingEventSink Events = new();
        public readonly SystemBase Motion;
        public readonly MovementSystem Movement;
        public readonly IncomingDamageSystem Incoming;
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
            Content = CharacterXlsxBinder.Build(FindCharactersXlsx());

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
            Movement = new MovementSystem();
            Motion = CapabilityTestKit.NewMotionSystem(World);
            Incoming = new IncomingDamageSystem();
            Detection = new HitDetectionSystem(Hits);
            Damage = new DamageResolutionSystem(Hits, Events, new MapStatReader(Views));

            Pipeline = new SystemPipeline(World);
            Pipeline.Add(Intents, 0);
            Pipeline.Add(Assembly, 10);
            Pipeline.Add(CastJob, 20);
            Pipeline.Add(Movement, 50);
            Pipeline.Add(Motion, 100);
            Pipeline.Add(Incoming, 150);
            Pipeline.Add(Detection, 200);
            Pipeline.Add(Damage, 300);
            Pipeline.Build();
        }

        /// <summary>本台架已经推进过的帧数。</summary>
        public int Frames { get; private set; }

        /// <summary>
        /// 装配一个角色定义（走真实装配路径），返回它的实体与它的数值视图。
        /// <para>受击方与攻击方调的是<b>同一个方法</b> —— 这正是"受击是能力不是角色类型"的落点。</para>
        /// </summary>
        public Entity SpawnActor(string definitionId, Vector3 at, TeamId? teamOverride = null)
        {
            int slot = Content.Definitions.SlotOf(definitionId);
            Assert.IsGreaterThanOrEqualTo(0, slot, $"内容集里必须存在角色定义 '{definitionId}'");

            Queue.Enqueue(new ActorSpawnRequest(slot, at, teamOverride));
            Assembly.Tick(0f);
            World.Commands.Flush();

            Assert.AreEqual(1, Assembly.Assembled,
                $"'{definitionId}' 必须被装配出一个实体（Skipped={Assembly.Skipped}, 队列剩余={Queue.Pending}）");
            Entity actor = Assembly.LastAssembled[Assembly.LastAssembled.Count - 1];

            ActorDefinition definition = Content.Definitions.Get(slot)!;
            Views[actor] = Content.StatPacks.Compose(definition.StatPackageIds);
            return actor;
        }

        /// <summary>
        /// 玩家的"扣扳机"：写 <c>ActorIntent</c>（等价于宿主里的 <c>CursorAimInputSource</c>）。
        /// <para><b>为什么不让用例直接 Cast</b>：见 t4 的同一处说明 —— 走意图才是真路径。</para>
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

        /// <summary>
        /// 往命中缓冲里**注入**一条命中记录（精确控制"这一帧落几发"）。
        /// <para>
        /// 注入之后仍然由真的 <see cref="DamageResolutionSystem"/> 结算 —— 本方法不扣血、不写任何组件。
        /// 需要这种东西的场景只有一类：同一帧内多颗子弹同时落到同一个目标，用真实飞行去凑帧序既慢又不稳。
        /// </para>
        /// </summary>
        public void InjectHit(Entity target, float rawDamage, Entity attacker)
        {
            Assert.IsTrue(World.TryGet(target, out Transform3 transform), "被注入命中的目标必须有位置");
            var record = new HitRecord(
                projectile: target,
                shooterIndex: attacker.IsNone ? -1 : attacker.Index,
                shooterGeneration: attacker.IsNone ? 0 : attacker.Generation,
                target: target,
                position: transform.Position,
                damage: rawDamage,
                critical: false,
                damageType: DamageType.Kinetic,
                weaponSlot: DamageProfile.NoSourceWeapon,
                step: Frames + 1);
            Hits.Add(record);

            // 记一笔"这条是注入的"：SettleOnly 每帧会清掉命中检测的残留记录，
            // 但注入的记录必须留给那一次结算 —— 见 SettleOnly 的说明。
            _injected.Add(record);
        }

        /// <summary>本帧注入、还没被结算掉的命中记录。</summary>
        private readonly List<HitRecord> _injected = new();

        /// <summary>推进 <paramref name="frames"/> 帧真实管线。</summary>
        public void Run(int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                Step();
            }
        }

        /// <summary>
        /// 只跑"推进受击窗口 → 结算伤害"这两步，不跑命中检测、不跑开火。
        /// <para>用于精确验证注入记录被结算的次数与时机，避免飞行/时序混进来。</para>
        /// </summary>
        public void SettleOnly()
        {
            //   真实管线的入口是 `Step()`（它每帧先 Hits.Clear()），这里对齐它。
            //   ⚠ 只清**命中检测自己产出**的那些记录：`Hits` 是共享缓冲区，而 `Damage` 结算的
            //     正是它。第一版在这里直接 Hits.Clear()，把用例刚注入的记录也一起清掉了，
            //     于是每帧都是"零条记录被结算"（全部用例红在"一条伤害事件都没有"）。
            //     所以注入记录先挪到 `_injected`，清完再把它们放回去，结算完自然被下次清空。
            var injected = new List<HitRecord>(_injected);
            Hits.Clear();
            for (int i = 0; i < injected.Count; i++)
            {
                Hits.Add(injected[i]);
            }
            _injected.Clear();
            Incoming.Tick(Dt);
            Damage.Tick(Dt);
            Frames++;
        }

        /// <summary>
        /// 只跑"推进受击窗口"这一步（灌入 <paramref name="frames"/> 帧）。
        /// <para>用来把无敌帧/闪白计时器走完，而不让期间的命中检测/结算干扰观测。</para>
        /// </summary>
        public void AdvanceTimers(int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                Incoming.Tick(Dt);
            }
        }

        /// <summary>只跑移动系统（把 <see cref="Velocity"/> 积分成位移），不含任何战斗逻辑。</summary>
        public void RunPipelineOnly(int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                Movement.Tick(Dt);
                World.Commands.Flush();
            }
        }

        /// <summary>
        /// 对 <paramref name="target"/> 施加一次<b>真实路径</b>的击退：写一份 <c>IncomingDamage</c>
        /// 的"最近被谁打过"快照，然后让 <see cref="IncomingDamageSystem"/> 自己把它换算成速度。
        /// <para>
        /// <b>为什么不直接改 <c>Velocity</c></b>：那样测的是本用例自己的赋值语句，
        /// 而不是"抵抗比例 → 速度"这段真逻辑（方向搞反了也照样绿）。
        /// </para>
        /// <para>
        /// 攻击者需要一个 <c>DamageProfile.Knockback</c> 作为击退力度来源 —— 这是数据（武器行）在
        /// 运行期的落点。这里给它挂一份最小的 <c>DamageProfile</c> 只为了让系统读到那个力度。
        /// </para>
        /// </summary>
        public void Knockback(Entity target, Entity attacker, float strength)
        {
            Assert.IsTrue(World.TryGet(target, out IncomingDamage incoming),
                "被击退的目标必须有 IncomingDamage 组件");

            // 攻击者身上的"击退力度"快照（真实来源是武器行的 Knockback 列）。
            World.Set(attacker, new DamageProfile
            {
                Amount = 0f,
                Critical = false,
                CriticalMultiplier = 1f,
                Type = DamageType.Kinetic,
                SourceWeaponSlot = DamageProfile.NoSourceWeapon,
                SourceWeapon = Entity.None,
                Knockback = strength,
                // 这里只借 Knockback 测击退，不播命中表现；显式 NoneSlot，避免默认 0 撞合法槽位。
                EffectSlot = ContentIndex.NoneSlot,
                HitStopMs = 0f,
                ShakeIntensity = 0f,
            });

            incoming.LastAttacker = attacker;
            incoming.LastHitStep = Frames + 1;

            // ★ 只推进**一帧**，而且只推进这一次。
            //   第一版这里 tick 了两次（本行一次 + 方法末一次），击退速度当场翻倍
            //   （用例实测 14.4 = 8×(1−0.1)×2，期望 7.2）—— 台架多推一帧和系统算错一次
            //   在断言眼里长得一模一样，所以这里必须自己说清"只算一次"。
            //   同一条约束在系统侧：`IncomingDamage.LastHitStep <= 0` 才是"没有待处理击退"，
            //   一次受击只有一个 LastHitStep，所以每帧最多被施加一次。
            World.Set(target, incoming);
            World.Commands.Flush();
            Incoming.Tick(Dt);

            // 清零快照（= 消耗掉这次"待处理击退"），否则后续任何一次 Tick 都会再推一次。
            if (World.TryGet(target, out IncomingDamage consumed))
            {
                consumed.LastHitStep = 0;
                World.Set(target, consumed);
                World.Commands.Flush();
            }
        }

        /// <summary>实体当前速度的模长（没有 Velocity 组件则失败）。</summary>
        public float SpeedOf(Entity actor)
        {
            Assert.IsTrue(World.TryGet(actor, out Velocity velocity), "角色必须有 Velocity 组件");
            return velocity.Linear.Length();
        }

        /// <summary>实体当前位置。</summary>
        public Vector3 PositionOf(Entity actor)
        {
            Assert.IsTrue(World.TryGet(actor, out Transform3 transform), "角色必须有 Transform3 组件");
            return transform.Position;
        }

        private void Step()
        {
            Hits.Clear();
            Pipeline.Execute(Dt);
            World.Commands.Flush();
            Frames++;
        }

        /// <summary>目标当前血量（没有 Health 组件则失败）。</summary>
        public float HpOf(Entity actor)
        {
            Assert.IsTrue(World.TryGet(actor, out Health health), "目标必须有 Health 组件");
            return health.Current;
        }

        /// <summary>目标当前生死状态。</summary>
        public DeathState DeathOf(Entity actor)
        {
            Assert.IsTrue(World.TryGet(actor, out DeathState death), "目标必须有 DeathState 组件");
            return death;
        }

        /// <summary>目标当前受击状态。</summary>
        public IncomingDamage IncomingOf(Entity actor)
        {
            Assert.IsTrue(World.TryGet(actor, out IncomingDamage incoming), "目标必须有 IncomingDamage 组件");
            return incoming;
        }

        /// <summary>目标的数值视图（期望值从这里推，与运行期读的是同一份折叠结果）。</summary>
        public IReadOnlyStatView StatsOf(Entity actor) => Views[actor];

        public void Dispose() => World.Dispose();

        /// <summary>
        /// 从测试输出目录往上找工程根，再定位 <c>data/excel/characters.xlsx</c>。
        /// <para>与 <c>CharacterXlsxParityTests</c> 用的是同一套定位逻辑（Excel 是唯一真源，表不在就整条用例失败而不是跳过）。</para>
        /// </summary>
        private static string FindCharactersXlsx()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
                {
                    string path = Path.Combine(dir.FullName, "data", "excel", "characters.xlsx");
                    Assert.IsTrue(File.Exists(path),
                        "找不到 characters.xlsx：" + path + "。它必须在工程根的 data/excel/ 下（Excel 是唯一真源）。");
                    return path;
                }
                dir = dir.Parent;
            }
            Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
            return string.Empty;
        }

        /// <summary>用宿主的 <see cref="ContentSkillSet"/> 把技能行实例化成真技能，发布进一份克隆仓库。</summary>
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

    /// <summary>装配系统的武器来源：逐字段抄数据行（定义槽位 → 武器行 → <c>WeaponStats</c>）。</summary>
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
    // 命题：受击是能力 —— 怪物与玩家装的是同一套组件
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>玩家与怪物装的是同一套受击组件集合。</b>
    /// <para>
    /// 期望集合由<b>声明表</b>摊平得到（<c>CapabilitySets</c> 的 <c>IncomingDamage</c> / <c>Health</c> /
    /// <c>HitVolume</c> 三个能力位），实际集合由实体本身得到 —— 两边对比即证明装配没有给怪物另写一套。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PlayerAndMonster_ShareTheSameHurtComponentSet()
    {
        using var rig = new Rig();
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
        Entity goblin = rig.SpawnActor("goblin_grunt", new Vector3(0f, 0f, 5f));

        // 构造装配器只是为了让它把能力表编译一遍并把 ComponentType 注册进世界；
        // 期望集合本身取自声明表 CapabilitySets.Sets（见下方注释）。
        _ = new CapabilityAssembler(rig.World);

        // 期望集合 = 声明表里这三个原子位各自的组件集合求并集。
        //
        // ★ 为什么不是 ComponentTypesOf(IncomingDamage|Health|HitVolume)：
        //   那个接口按**精确能力组合键**查「已经编译过的组合」，而 `Compile` 只为
        //   `CompositeCapabilities()` 里的**真实造物配方**编表（人物配方 / 怪物配方 / 子弹配方…），
        //   随手拼出来的三合一组合不在其中 → 返回空 span。
        //   第一版就是这么写的，于是本用例红在「声明表里必须真的有…」，看起来像能力表缺了东西，
        //   实际是查询口径错了。原子位一定在 DeclaredSets 里（Compile 的第 ① 步就强制每一位都有声明行）。
        var hurt = new List<ComponentType>();
        foreach (Capability bit in new[] { Capability.IncomingDamage, Capability.Health, Capability.HitVolume })
        {
            Assert.IsTrue(CapabilitySets.Sets.TryGetValue(bit, out Type[]? declared),
                "能力位 " + bit + " 必须在声明表 CapabilitySets.Sets 里有落点（缺一行 = 该位永远造不出东西）");
            foreach (Type type in declared!)
            {
                ComponentType componentType = rig.World.Registry.Register(type);
                if (!hurt.Contains(componentType))
                {
                    hurt.Add(componentType);
                }
            }
        }

        Assert.IsGreaterThan(0, hurt.Count, "声明表里必须真的有「可受击」这套组件集合");
        foreach (ComponentType type in hurt)
        {
            Assert.AreEqual(
                HasType(rig.World, hero, type),
                HasType(rig.World, goblin, type),
                "组件 " + type.Name + " 在玩家与怪物之间不一致：两者都声明了受击能力位，"
                + "组件集合必须完全相同（规则5 §3.4-B 漏配）");
            Assert.IsTrue(HasType(rig.World, goblin, type),
                "怪物缺组件 " + type.Name + " —— 它声明了受击能力位，这件不能少");
        }
    }

    /// <summary>「实体是否有某个 <see cref="ComponentType"/>」—— 内核只提供泛型 <c>Has&lt;T&gt;</c>。</summary>
    private static bool HasType(World world, Entity entity, ComponentType type)
    {
        System.Reflection.MethodInfo method = typeof(World)
            .GetMethod(nameof(World.Has))!
            .MakeGenericMethod(type.Type);
        return (bool)method.Invoke(world, new object[] { entity })!;
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 1：命中 → 扣血，护甲公式 dmg*K/(K+armor)
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>一次命中按护甲公式扣一次血，且扣完的无敌帧/闪白时长等于数值包里的值。</b>
    /// <para>
    /// 期望值不是写死的常数，而是从<b>真表</b>的 <c>StatPacks</c> 折出来再套
    /// <see cref="ArmorFormula.Apply"/> —— 与运行期走的是同一个纯函数、同一份数据，
    /// 但两条独立的读取路径（用例直接问仓库 / 系统经 <see cref="IActorStatReader"/>），互为校验。
    /// </para>
    /// </summary>
    [TestMethod]
    public void OneHit_DeductsHealthOnce_ThroughArmorFormula()
    {
        using var rig = new Rig();
        // 食人魔：Armor=25 / ArmorK=100（真表值）—— 选它是因为护甲不为 0，公式才真的被检验到。
        Entity ogre = rig.SpawnActor("ogre_brute", Vector3.Zero);
        IReadOnlyStatView stats = rig.StatsOf(ogre);

        float armor = stats.Get(StatId.Armor);
        float armorK = stats.Get(StatId.ArmorK);
        Assert.IsGreaterThan(0f, armor, "食人魔必须有非零护甲，否则这条用例检验不到护甲公式");
        Assert.IsGreaterThan(0f, armorK, "ArmorK 必须来自数据且为正");

        float raw = ogreRawDamage; // arch-ok: 用例注入的原始伤害值，用来验证公式而非玩法平衡
        // T48 起数值包带抗性：期望值必须走与运行期相同的修正链（抗性 Order=200 → 护甲 Order=300），
        // 从目标数值包读 ResistKinetic 而不是写死系数 —— 抗性配错时可调数据而非改用例。
        float resist = stats.Get(StatId.ResistKinetic);
        Assert.IsGreaterThan(0f, resist, "食人魔的 ResistKinetic 必须来自数据且为正，否则这条用例检验不到抗性环");
        float expected = ArmorFormula.Apply(raw * (1f - resist), armor, armorK);
        // MSTest 口径：IsLessThan(upperBound, value) = value 必须 < upperBound（边界参数在前）。
        Assert.IsLessThan(raw, expected, "有护甲时落在血量上的伤害必须小于原始伤害");

        float hpBefore = rig.HpOf(ogre);
        rig.Events.Reset();
        rig.InjectHit(ogre, raw, Entity.None);
        rig.SettleOnly();

        Assert.AreEqual(1, rig.Events.DamageEvents.Count,
            "一次命中必须恰好产生一条伤害事件（多一条 = 重复结算）");
        Assert.AreEqual(ogre, rig.Events.DamageEvents[0].Target, "伤害事件的目标必须是这只怪");
        Assert.AreEqual(expected, rig.Events.DamageEvents[0].Amount, Tolerance,
            $"事件里的伤害必须是护甲公式的结果 {expected}（armor={armor}, K={armorK}, raw={raw}），"
            + "不是原始伤害、也不是别的什么数");
        Assert.AreEqual(hpBefore - expected, rig.HpOf(ogre), Tolerance,
            "扣掉的血量必须等于护甲公式的结果");
    }

    /// <summary>用例注入的原始伤害（固定的检验输入，不是玩法数值）。</summary>
    private const float ogreRawDamage = 50f; // arch-ok: 用例的检验输入值，用来验证公式而非玩法平衡

    /// <summary>
    /// <b>同一帧内多颗子弹落到同一个目标，只扣一次血。</b>
    /// <para>
    /// 这是"重复结算"最典型的形状：割草游戏里一帧几十条命中记录压在同一个怪身上，
    /// 若结算系统每条都扣，一只 40 血的哥布林会被"同时到来的 3 发"扣 3 次 —— 而血量 clamp 到 0
    /// 之后看起来只是"死了"，看不出它被多扣了。所以这里数的是**事件条数**，不是最终血量。
    /// </para>
    /// <para>
    /// 期望：第一条生效后目标进入无敌帧（<c>HurtInvulnTime &gt; 0</c>），后续记录在结算侧被忽略。
    /// </para>
    /// </summary>
    [TestMethod]
    public void SameFrameMultipleHits_DeductHealthExactlyOnce()
    {
        using var rig = new Rig();
        Entity goblin = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        IReadOnlyStatView stats = rig.StatsOf(goblin);

        Assert.IsGreaterThan(0f, stats.Get(StatId.HurtInvulnTime),
            "这条用例依赖「受击后进入无敌帧」—— 哥布林的 HurtInvulnTime 必须来自数据且为正");

        float hpBefore = rig.HpOf(goblin);
        rig.Events.Reset();

        // 三发同时到来（同一帧、同一个目标）。
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.InjectHit(goblin, hitDamage, Entity.None);
        Assert.AreEqual(3, rig.Hits.Count, "三发必须都进了命中缓冲（否则测的不是重复结算）");

        rig.SettleOnly();

        Assert.AreEqual(1, rig.Events.DamageEvents.Count,
            "三发同一帧到达，只应结算一次 —— 多结算一次就说明无敌帧没有挡住后续命中");
        Assert.AreEqual(1, rig.Damage.AppliedLastFrame, "AppliedLastFrame 应为 1");
        Assert.AreEqual(2, rig.Damage.IgnoredLastFrame,
            "另外两条必须被**显式**忽略并计数（静默丢弃会让表现层以为它们打中了）");
        Assert.AreEqual(hpBefore - rig.Events.DamageEvents[0].Amount, rig.HpOf(goblin), Tolerance,
            "血量只应被扣一次");
    }

    /// <summary>用例注入的单发伤害（固定的检验输入，不是玩法数值）。</summary>
    private const float hitDamage = 5f; // arch-ok: 用例的检验输入值，用来验证结算次数而非玩法平衡

    // ─────────────────────────────────────────────────────────────
    // 命题 2：无敌帧 —— 时长来自数据，窗口内不扣血
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>无敌帧时长来自数值包；窗口内再打不扣血，窗口过去后又能打。</b>
    /// <para>
    /// 三个断言分别钉住三件事：
    /// </para>
    /// <list type="number">
    /// <item>受击后 <c>InvulnerableRemaining</c> 等于 <c>InvulnDuration</c>，而 <c>InvulnDuration</c>
    ///       等于数值包里的 <c>HurtInvulnTime</c>（系统里写死就红）；</item>
    /// <item>无敌窗口内再注入命中：血量不变、伤害事件不增；</item>
    /// <item>窗口结束后再注入：血量继续掉（否则就是"被打一次后永远无敌"）。</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void InvulnerabilityWindow_LastsExactlyTheDataDuration_AndBlocksDamage()
    {
        using var rig = new Rig();
        Entity goblin = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        IReadOnlyStatView stats = rig.StatsOf(goblin);
        float dataInvuln = stats.Get(StatId.HurtInvulnTime);
        Assert.IsGreaterThan(0f, dataInvuln, "哥布林的 HurtInvulnTime 必须来自数据且为正");

        // ① 第一次命中：无敌帧被拉满到数据值。
        rig.Events.Reset();
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        IncomingDamage afterFirst = rig.IncomingOf(goblin);
        Assert.AreEqual(dataInvuln, afterFirst.InvulnerableDuration, Tolerance,
            "无敌帧总时长必须等于数值包里的 HurtInvulnTime（系统里写死就红）");
        Assert.IsGreaterThan(0f, afterFirst.InvulnerableRemaining, "刚受击时必须处于无敌帧内");

        // ② 无敌窗口内再打 —— 不扣血、不发伤害事件。
        //
        // ★ 为什么数「增量」而不是数绝对值：第一版写的是 Assert.AreEqual(1, IgnoredLastFrame)。
        //   ① 那一下**生效后**目标立刻进入无敌帧，于是**同一次** SettleOnly 里紧接着的
        //   （命中检测产出的）那几条记录就已经被判为"无敌帧内"而计进 Ignored 了 ——
        //   所以生效一次时 Ignored 不一定是 1。绝对值随命中检测产几条记录而漂，
        //   真正要钉的是"这一发被显式忽略了"，形状是**增量**。
        float hpMid = rig.HpOf(goblin);
        int eventsMid = rig.Events.DamageEvents.Count;
        int ignoredBefore = rig.Damage.IgnoredLastFrame;
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        Assert.AreEqual(hpMid, rig.HpOf(goblin), Tolerance,
            "无敌帧内不该掉血");
        Assert.AreEqual(eventsMid, rig.Events.DamageEvents.Count,
            "无敌帧内不该产生伤害事件 —— 连\"打中了但不掉血\"的音效都不该出");
        Assert.AreEqual(0, rig.Damage.AppliedLastFrame,
            "这一帧不应该有任何伤害真正落地");
        Assert.AreEqual(ignoredBefore + 1, rig.Damage.IgnoredLastFrame,
            $"这一发必须被结算侧**显式**忽略并计数（IgnoredLastFrame 应从 {ignoredBefore} 增到 {ignoredBefore + 1}）"
            + "—— 静默丢弃会让表现层以为它打中了");

        // ③ 等无敌帧走完（多跑一帧，避免浮点边界），再打 —— 必须又能掉血。
        int framesToWait = (int)MathF.Ceiling(dataInvuln / Dt) + 1;
        for (int f = 0; f < framesToWait; f++)
        {
            rig.Incoming.Tick(Dt);
        }
        Assert.AreEqual(0f, rig.IncomingOf(goblin).InvulnerableRemaining,
            $"等了 {framesToWait} 帧（{framesToWait * Dt:F3}s > HurtInvulnTime {dataInvuln}s）后无敌帧必须结束");

        float hpBeforeSecond = rig.HpOf(goblin);
        int eventsBeforeSecond = rig.Events.DamageEvents.Count;
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        Assert.AreEqual(eventsBeforeSecond + 1, rig.Events.DamageEvents.Count,
            "无敌帧结束后必须能再次被结算（否则就是\"被打一次后永远无敌\"）");
        Assert.IsLessThan(hpBeforeSecond, rig.HpOf(goblin), "无敌帧结束后再挨打必须掉血");
        // ↑ MSTest 口径：IsLessThan(upperBound, value) = value 必须 < upperBound（下界参数在前）。
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 3：闪白时长来自数据
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>受击闪白时长来自数值包，不来自代码。</b>
    /// <para>
    /// 搬迁前 <c>FlashDuration</c> 是**死字段**（装配期写 0，之后永不变）—— 而且更糟的是：
    /// 数值包里压根没有 <c>HitFlashDuration</c> 这一行，所以它等价于"游戏里从来没有闪白"。
    /// 本用例同时钉住两件事：① 值等于数据；② 它会随时间递减（不是写一次就不动）。
    /// </para>
    /// </summary>
    [TestMethod]
    public void FlashDuration_ComesFromData_AndDecays()
    {
        using var rig = new Rig();
        Entity goblin = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, new Vector3(3f, 0f, 0f));

        float goblinData = rig.StatsOf(goblin).Get(StatId.HitFlashDuration);
        float heroData = rig.StatsOf(hero).Get(StatId.HitFlashDuration);
        Assert.IsGreaterThan(0f, goblinData,
            "哥布林的 HitFlashDuration 必须来自数据且为正 —— 配成 0 等于这只怪永远不闪白");
        Assert.AreNotEqual(goblinData, heroData,
            "玩家与哥布林的闪白时长必须不同，否则证明不了这个值真的来自各自的数值包"
            + "（都一样只能说明某处写死了同一个常量）");

        rig.Events.Reset();
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        IncomingDamage flash = rig.IncomingOf(goblin);
        Assert.AreEqual(goblinData, flash.FlashDuration, Tolerance,
            "闪白总时长必须等于数值包里的 HitFlashDuration");
        Assert.AreEqual(goblinData, flash.FlashRemaining, Tolerance,
            "受击瞬间闪白剩余必须被拉满");

        // 递减：跑 2 帧后剩余应减少 2*Dt（而不是停在原值——停住就是死字段）。
        rig.Incoming.Tick(Dt);
        rig.Incoming.Tick(Dt);
        Assert.AreEqual(goblinData - 2f * Dt, rig.IncomingOf(goblin).FlashRemaining, Tolerance,
            "闪白剩余必须随时间递减；不递减说明它又变回了死字段");
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 4：击退速度来自数据，且按体型分档
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>击退速度来自「武器行的击退力度 × (1 - 数值包的抵抗比例)」。</b>
    /// <para>
    /// 同时钉住方向：<c>KnockbackResist</c> 是<b>抵抗比例</b>（0 = 完整承受，1 = 完全免疫）。
    /// 搬家前的代码把它当"承受系数"乘（<c>push * res</c>），方向与字段名相反；
    /// 而真表里该字段一直是 0（借的 ArmorFlat 零配置），于是"永远推不动"被当成"功能没做"。
    /// </para>
    /// <para>
    /// 食人魔（resist=0.75）被推的距离必须**严格小于**哥布林（resist=0.10）——
    /// 这一条如果反了，就说明公式又退回成承受系数了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Knockback_DistanceComesFromData_AndHeavierMonsterMovesLess()
    {
        using var rig = new Rig();

        Entity goblin = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        Entity ogre = rig.SpawnActor("ogre_brute", new Vector3(10f, 0f, 0f));

        float goblinResist = rig.StatsOf(goblin).Get(StatId.KnockbackResist);
        float ogreResist = rig.StatsOf(ogre).Get(StatId.KnockbackResist);
        Assert.IsGreaterThan(goblinResist, ogreResist,
            "食人魔的击退抵抗必须高于哥布林（数值包分档：重体型更抗推）");

        // 攻击者：站在两个目标中间，让"推离方向"明确（+Z 推哥布林、−Z 推食人魔）。
        Entity shooter = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, new Vector3(5f, 0f, -2f));

        float knockbackStrength = knockbackOfWeapon; // arch-ok: 用例的检验输入值，用来验证公式而非玩法平衡
        Vector3 goblinFrom = rig.World.TryGet(goblin, out Transform3 gt) ? gt.Position : default;
        Vector3 ogreFrom = rig.World.TryGet(ogre, out Transform3 ot) ? ot.Position : default;

        rig.Knockback(goblin, shooter, knockbackStrength);
        rig.Knockback(ogre, shooter, knockbackStrength);

        float goblinSpeed = rig.SpeedOf(goblin);
        float ogreSpeed = rig.SpeedOf(ogre);

        float goblinExpected = knockbackStrength * (1f - goblinResist);
        float ogreExpected = knockbackStrength * (1f - ogreResist);
        Assert.AreEqual(goblinExpected, goblinSpeed, Tolerance,
            $"哥布林获得的速度必须是 力度×(1−抵抗) = {knockbackStrength}×(1−{goblinResist}) = {goblinExpected}");
        Assert.AreEqual(ogreExpected, ogreSpeed, Tolerance,
            $"食人魔获得的速度必须是 力度×(1−抵抗) = {knockbackStrength}×(1−{ogreResist}) = {ogreExpected}");
        Assert.IsLessThan(goblinSpeed, ogreSpeed,
            "食人魔（抗推 0.75）获得的速度必须**小于**哥布林（抗推 0.10）—— "
            + "如果反过来，说明公式把抵抗当成了承受系数（方向搞反）");

        // 走一步看位移：速度经 MovementSystem 积分，位移 = 速度 × dt。
        rig.RunPipelineOnly(1);
        float goblinMoved = Vector3.Distance(rig.PositionOf(goblin), goblinFrom);
        float ogreMoved = Vector3.Distance(rig.PositionOf(ogre), ogreFrom);
        Assert.IsLessThan(goblinMoved, ogreMoved,
            $"食人魔实际位移({ogreMoved:F3}m)必须小于哥布林({goblinMoved:F3}m) —— 位移是玩家能直接看到的那一层");
        Assert.IsGreaterThan(0f, ogreMoved, "食人魔也必须被推动一点（抵抗 1.0 才完全不推）");
    }

    /// <summary>用例注入的击退力度（米/秒，固定的检验输入，不是玩法数值）。</summary>
    private const float knockbackOfWeapon = 8f; // arch-ok: 用例的检验输入值，用来验证公式而非玩法平衡

    // ─────────────────────────────────────────────────────────────
    // 命题 5：死亡只发生一次
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>血量归零时死亡恰好发生一次；死亡后再打不再扣血、不再发击杀事件。</b>
    /// <para>
    /// 三个断言：
    /// </para>
    /// <list type="number">
    /// <item>致死那一下就死，<c>DeathState</c> 写对（原因 = <see cref="DeathCause.Damaged"/>，步数 ≥ 1）；</item>
    /// <item>同一帧再来两发：血量停在 0（不会被扣成负数）、伤害事件不增、击杀事件仍是 1 条；</item>
    /// <item>跨帧再来一发：依然什么都不发生（死亡是终态）。</item>
    /// </list>
    /// </summary>
    [TestMethod]
    public void Death_HappensExactlyOnce_AndBlocksFurtherDamage()
    {
        using var rig = new Rig();
        Entity goblin = rig.SpawnActor("goblin_grunt", Vector3.Zero);
        float hp = rig.HpOf(goblin);
        Assert.IsGreaterThan(0f, hp, "哥布林必须带着正血量出生（真表值）");

        rig.Events.Reset();

        // 一发打死：原始伤害取得足够大，保证过护甲后仍超过当前血量。
        float lethal = hp * 100f; // arch-ok: 用例的检验输入值，只为确保致死，不是玩法数值
        rig.InjectHit(goblin, lethal, Entity.None);
        rig.SettleOnly();

        DeathState dead = rig.DeathOf(goblin);
        Assert.IsTrue(dead.IsDead, "血量打光后必须进入死亡状态");
        Assert.AreEqual(DeathCause.Damaged, dead.Cause,
            "死因必须是 Damaged（用 None 置死会让 IsDead/Cause 的不变量当场裂开）");
        Assert.IsGreaterThanOrEqualTo(1, dead.DiedStep, "死亡步计数从 1 起（0 留给「未死」）");
        Assert.AreEqual(0f, rig.HpOf(goblin), Tolerance, "致死时血量必须停到 0，不留负数");
        Assert.AreEqual(1, rig.Events.KillEvents.Count, "致死必须恰好发一次击杀事件");
        Assert.AreEqual(goblin, rig.Events.KillEvents[0].Victim, "击杀事件的死者必须是这只怪");

        // 同一帧再来两发。
        int damageEventsAtDeath = rig.Events.DamageEvents.Count;
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        Assert.AreEqual(0f, rig.HpOf(goblin), Tolerance, "死了之后血量不能继续掉（更不能掉成负数）");
        Assert.AreEqual(damageEventsAtDeath, rig.Events.DamageEvents.Count,
            "死后不该再产生伤害事件");
        Assert.AreEqual(1, rig.Events.KillEvents.Count, "死亡只能发生一次 —— 击杀事件不能重复");

        // 跨帧再来一发（绕过无敌帧：死亡不是靠无敌帧挡的）。
        for (int f = 0; f < 30; f++)
        {
            rig.Incoming.Tick(Dt);
        }
        Assert.IsTrue(rig.DeathOf(goblin).IsDead, "死亡是终态，不会自己复活");
        rig.InjectHit(goblin, hitDamage, Entity.None);
        rig.SettleOnly();

        Assert.AreEqual(damageEventsAtDeath, rig.Events.DamageEvents.Count,
            "死亡状态必须挡住后续命中 —— 不许因为无敌帧过期就又能扣血");
        Assert.AreEqual(1, rig.Events.KillEvents.Count, "击杀事件数必须始终是 1");
    }

    // ─────────────────────────────────────────────────────────────
    // 命题 6：受击是能力 —— 玩家与怪物走同一条链
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>同一套受击组件、同一条结算链，作用于玩家和怪物时行为完全相同。</b>
    /// <para>
    /// 做法：把同一份"注入命中 → 结算"喂给玩家和怪物，断言两者的<b>行为形状</b>一致
    /// （都恰好扣一次、都进入无敌帧、血量都按各自护甲公式掉）。
    /// 数值不同是应该的（各自的数值包不同），<b>流程不同才是缺陷</b>。
    /// </para>
    /// <para>
    /// 这条用例里没有 <c>if (isMonster)</c>：两个实体由同一个 <c>SpawnActor</c> 造出、
    /// 被同一个 <see cref="DamageResolutionSystem"/> 结算。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PlayerAndMonster_HurtThroughTheSameChain()
    {
        using var rig = new Rig();
        Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
        Entity goblin = rig.SpawnActor("goblin_grunt", new Vector3(5f, 0f, 0f));

        foreach ((string label, Entity actor) in new[] { ("玩家", hero), ("怪物", goblin) })
        {
            IReadOnlyStatView stats = rig.StatsOf(actor);
            // T48 起数值包带抗性：玩家 ResistKinetic=0.10、怪物各不相同，期望值必须按各自数值包算，
            // 否则「同一流程、不同数值」会看起来像一个写死的系数。
            float resist = stats.Get(StatId.ResistKinetic);
            float expected = ArmorFormula.Apply(
                hitDamage * (1f - resist), stats.Get(StatId.Armor), stats.Get(StatId.ArmorK));
            float hpBefore = rig.HpOf(actor);

            rig.Events.Reset();
            rig.InjectHit(actor, hitDamage, Entity.None);
            rig.SettleOnly();

            Assert.AreEqual(1, rig.Events.DamageEvents.Count,
                label + "：一次命中必须恰好一条伤害事件");
            Assert.AreEqual(expected, rig.Events.DamageEvents[0].Amount, Tolerance,
                label + "：伤害必须是护甲公式的结果");
            Assert.AreEqual(hpBefore - expected, rig.HpOf(actor), Tolerance,
                label + "：扣血必须与伤害事件一致");

            IncomingDamage incoming = rig.IncomingOf(actor);
            Assert.AreEqual(stats.Get(StatId.HurtInvulnTime), incoming.InvulnerableDuration, Tolerance,
                label + "：无敌帧时长必须来自它自己的数值包");
            Assert.IsGreaterThan(0f, incoming.InvulnerableRemaining,
                label + "：受击后必须进入无敌帧");

            // 窗口内再打：两边都必须被挡住。
            float hpMid = rig.HpOf(actor);
            rig.InjectHit(actor, hitDamage, Entity.None);
            rig.SettleOnly();
            Assert.AreEqual(hpMid, rig.HpOf(actor), Tolerance,
                label + "：无敌帧内不该掉血（玩家与怪物同规则）");
        }
    }
}

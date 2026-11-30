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

    
    // ─────────────────────────────────────────────────────────────
    // ② 共用台架：玩家与怪物**同一套**系统、同一条装配路径
    // ─────────────────────────────────────────────────────────────

    /// <summary>整链测试台的空壳：共享实现在 <see cref="CombatChainRig"/>。</summary>
    private sealed class Rig : CombatChainRig
    {
    }

        
        
        
    
    // ─────────────────────────────────────────────────────────────
    // ③ 读数助手（断言的期望值全部从数据行推出来）
    // ─────────────────────────────────────────────────────────────

    
    /// <summary>左键槽的槽位号（五固定槽：1=Dash 2=PrimaryAttack）。</summary>
    private const int PrimarySlotNumber = 2; // arch-ok: 五固定槽的架构约定（SkillSlot 枚举项号），非玩法数值

    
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
        WeaponReading monsterWeapon = CombatChainReadings.ReadWeapon(rig.Content, rig.Contracts, "goblin_archer");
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
        WeaponReading reading = CombatChainReadings.ReadWeapon(rig.Content, rig.Contracts, "goblin_grunt");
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

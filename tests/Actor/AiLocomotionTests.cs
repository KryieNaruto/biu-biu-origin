using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Skills;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Actor;

/// <summary>
/// <b>AI 移动测试（T38）</b>：把「目标 → 移动意图 → 速度 → 位移 → 墙体阻挡」整条链跑起来，
/// 钉住三件事：
/// <list type="number">
/// <item><b>AiTarget 的唯一写入口是意图采集</b> —— 看得见就写目标、看不见且记忆过期就显式清成
///   <see cref="Entity.None"/>；移动系统只读它，不自己索敌。</item>
/// <item><b>追击会停在 PreferredRange 上</b> —— 不是一路贴脸，也不是永远追不上；且全程不穿墙。</item>
/// <item><b>分离会把贴在一起的同阵营 AI 推开</b> —— 不给 SeparationRadius 就会叠成一坨。</item>
/// </list>
/// <para>
/// 为什么用真实 <see cref="World"/> + 真实系统（而不是给系统喂假数据）：本任务要证明的正是「接线对不对」，
/// 单独测一个纯函数证明不了组件有没有按帧写入、管线顺序有没有把意图吃成速度。
/// </para>
/// </summary>
[TestClass]
public sealed class AiLocomotionTests
{
    /// <summary>固定步长（帧率档位，不是玩法数值）。</summary>
    private const float Dt = 1f / 60f;

    /// <summary>格边长 1 米：让「格中心 x+0.5」「1 米正好一格」的算术一目了然。</summary>
    private const float Cell = 1f;

    /// <summary>追击用例的推进帧数：15 秒足够从 19 米外走到 5 米处。</summary>
    private const int ChaseFrames = 900; // arch-ok: 循环上限（诊断参数），不是玩法数值

    /// <summary>分离用例的推进帧数：1 秒足够把 0.2 米推开。</summary>
    private const int SeparationFrames = 60; // arch-ok: 循环上限（诊断参数），不是玩法数值

    // ─────────────────────────────────────────────────────────────
    // 测试替身
    // ─────────────────────────────────────────────────────────────

    /// <summary>按实体 + StatId 直接给值的数值读取器（同时满足移动/瞄准/AI 三个窄接口）。</summary>
    private sealed class EntityStats : IActorStatReader, IMoveStatReader, IAimStatReader
    {
        private readonly Dictionary<Entity, Dictionary<StatId, float>> _values = new();

        public void Set(Entity entity, StatId stat, float value)
        {
            if (!_values.TryGetValue(entity, out Dictionary<StatId, float>? map))
            {
                map = new Dictionary<StatId, float>();
                _values[entity] = map;
            }
            map[stat] = value;
        }

        public bool HasStats(Entity entity) => _values.ContainsKey(entity);

        public float Read(Entity entity, StatId stat, float fallback) =>
            _values.TryGetValue(entity, out Dictionary<StatId, float>? map) && map.TryGetValue(stat, out float v)
                ? v : fallback;

        public float MoveSpeed(Entity entity, float fallback) => Read(entity, StatId.MoveSpeed, fallback);

        public float AccelerationSeconds(Entity entity, float fallback) => Read(entity, StatId.MoveAccelTime, fallback);

        public float TurnResponseSeconds(Entity entity, float fallback) => Read(entity, StatId.TurnResponseTime, fallback);

        public float AimRangeMeters(Entity entity, float fallback) => Read(entity, StatId.AimRange, fallback);
    }

    // ─────────────────────────────────────────────────────────────
    // 测试 1：AiTarget 的唯一写入口是意图采集，且目标过期会被清成 None
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>看得见 → 写目标；看不见且记忆耗尽 → 显式清成 <see cref="Entity.None"/>。</b>
    /// <para>
    /// 这条钉住「感知只有一处」：<see cref="AiLocomotionSystem"/> 只读 <see cref="AiTarget"/>，
    /// 绝不自己索敌；因此目标的生命周期必须完全由意图采集（<see cref="ActorIntentSystem"/>）决定。
    /// 若移动系统私自保留过期目标，怪会朝着早已离开的玩家一路走 —— 而且编译、日志都发现不了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void IntentCollection_WritesAiTargetComponent_AndClearsOnForget()
    {
        using var world = new World();
        var stats = new EntityStats();

        // 玩家（目标）：有阵营、有位置，才会被 AiIntentSource 的敌对查询看到。
        Entity player = world.Create(
            new ActorIdentity { Kind = ActorKind.Player, Team = TeamId.Player, Control = ControlScheme.PlayerInput },
            new Transform3 { Position = new Vector3(5f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
            new Team { Value = TeamId.Player });
        world.Commands.Flush();

        // AI 怪物：ActorIdentity/ActorIntent/Transform3 是意图采集查询的形状；Team 供敌对判定；
        // AiTarget 是「目标落成组件」的载体（移动系统只读的那一个）。
        Entity monster = world.Create(
            new ActorIdentity { Kind = ActorKind.Monster, Team = TeamId.Enemy, Control = ControlScheme.Ai },
            new ActorIntent(),
            new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One });
        world.Set(monster, new Team { Value = TeamId.Enemy });
        world.Set(monster, new AiTarget());
        world.Commands.Flush();

        stats.Set(monster, StatId.AimRange, 100f);
        stats.Set(monster, StatId.AiReactionTime, 0f);
        stats.Set(monster, StatId.AiTargetMemory, 0.5f);
        stats.Set(monster, StatId.AiAimHeight, 0f);

        var ai = new AiIntentSource(world, stats);
        var intents = new ActorIntentSystem(NullIntentSource.Instance, ai, NullIntentSource.Instance);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(intents, 0);
        pipeline.Build();

        pipeline.ExecuteGroup(UpdateGroup.PreUpdate, Dt);
        world.Commands.Flush();

        Assert.AreEqual(player, world.Get<AiTarget>(monster).Target,
            "AI 盯上目标后，AiTarget 组件必须由意图采集写出（移动系统只读它，不允许自己索敌）");

        // 玩家瞬移到视野外（AimRange=100），推进 40 帧 ≈ 0.667 秒 > 记忆 0.5 秒。
        Transform3 far = world.Get<Transform3>(player);
        far.Position = new Vector3(10000f, 0f, 0f);
        world.Set(player, far);
        for (int i = 0; i < 40; i++)
        {
            pipeline.ExecuteGroup(UpdateGroup.PreUpdate, Dt);
            world.Commands.Flush();
        }

        Assert.AreEqual(Entity.None, world.Get<AiTarget>(monster).Target,
            "目标离开视野且记忆过期后，AiTarget 必须被显式清成 Entity.None（不能保留过期目标）");
    }

    // ─────────────────────────────────────────────────────────────
    // 测试 2：追到 PreferredRange 就停，且全程不进墙
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>直线追击会停在 PreferredRange，而不是贴脸或永不抵达；每一步都在可走格内。</b>
    /// <para>
    /// 用真实地图实体 + <see cref="TileCollisionSystem"/> 跑 900 个固定步：若移动意图没写出去，
    /// 怪原地不动、距离恒为 19 米；若没有距离刹车，怪会一路撞到玩家身上（distance ≈ 0）；
    /// 若撞墙回滚没接上，位置会落进墙体格。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Monster_ChasesToPreferredRange_WithoutEnteringWalls()
    {
        var stats = new EntityStats();
        Rig rig = BuildRig(stats, BoxedArt(CorridorWidth, CorridorHeight));

        Entity player = SpawnPlayer(rig.World, new Vector3(20.5f, 0f, 1.5f));
        Entity monster = SpawnChaser(rig.World, new Vector3(1.5f, 0f, 1.5f), player);
        ConfigureChaser(stats, monster, preferredRange: 5f, separationRadius: 0f);

        bool everDriven = false;
        for (int i = 0; i < ChaseFrames; i++)
        {
            Step(rig);
            everDriven |= rig.AiMove.DrivenCount > 0;

            Vector3 p = rig.World.Get<Transform3>(monster).Position;
            int cx = (int)MathF.Floor(p.X);
            int cz = (int)MathF.Floor(p.Z);
            Assert.IsTrue(rig.Spawn.IsWalkable(cx, cz),
                $"怪物进入了墙体格 ({cx},{cz}) —— 移动意图必须经过 TileCollisionSystem 的阻挡");
        }

        Vector3 final = rig.World.Get<Transform3>(monster).Position;
        Vector3 target = rig.World.Get<Transform3>(player).Position;
        float dx = final.X - target.X;
        float dz = final.Z - target.Z;
        float distance = MathF.Sqrt((dx * dx) + (dz * dz));

        Assert.IsTrue(everDriven,
            "AiLocomotionSystem 必须真的写出过移动意图（DrivenCount 从未 > 0 = 系统空转）");
        Assert.IsTrue(distance >= 4.5f && distance <= 5.5f,
            $"15 秒内怪物必须停在 PreferredRange=5 ±10% 内，实际距离 {distance:0.000} 米");
    }

    // ─────────────────────────────────────────────────────────────
    // 测试 3：分离把贴在一起的同阵营 AI 推开
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>两只相距 0.2 米的 AI 在 SeparationRadius=2 下必须被推开。</b>
    /// <para>
    /// 没有分离时它们会沿着同一方向一路叠在一起（距离恒为 0.2 甚至更小）；有分离时，
    /// 邻域斥力叠加到追击方向上，60 帧后距离必须变大。同时钉住推开的位移仍在可走格内。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Separation_PushesNeighbouringMonstersApart()
    {
        var stats = new EntityStats();
        Rig rig = BuildRig(stats, BoxedArt(ArenaWidth, ArenaHeight));

        Entity player = SpawnPlayer(rig.World, new Vector3(20.5f, 0f, 5.5f));
        Entity a = SpawnChaser(rig.World, new Vector3(5.5f, 0f, 5.5f), player);
        Entity b = SpawnChaser(rig.World, new Vector3(5.5f, 0f, 5.7f), player);
        ConfigureChaser(stats, a, preferredRange: 0f, separationRadius: 2f);
        ConfigureChaser(stats, b, preferredRange: 0f, separationRadius: 2f);

        float d0 = PlanarDistance(
            rig.World.Get<Transform3>(a).Position,
            rig.World.Get<Transform3>(b).Position);

        for (int i = 0; i < SeparationFrames; i++)
        {
            Step(rig);
        }

        Vector3 pa = rig.World.Get<Transform3>(a).Position;
        Vector3 pb = rig.World.Get<Transform3>(b).Position;
        float d1 = PlanarDistance(pa, pb);

        Assert.IsTrue(d1 > d0,
            $"分离必须把相邻 AI 推开：初始距离 {d0:0.000} 米，60 帧后 {d1:0.000} 米");

        Assert.IsTrue(rig.Spawn.IsWalkable((int)MathF.Floor(pa.X), (int)MathF.Floor(pa.Z)),
            "被分离推开的 A 必须仍在可走格内");
        Assert.IsTrue(rig.Spawn.IsWalkable((int)MathF.Floor(pb.X), (int)MathF.Floor(pb.Z)),
            "被分离推开的 B 必须仍在可走格内");
    }

    // ─────────────────────────────────────────────────────────────
    // 台架
    // ─────────────────────────────────────────────────────────────

    private sealed class Rig
    {
        public World World = null!;
        public MapTileSpawnSystem Spawn = null!;
        public AiLocomotionSystem AiMove = null!;
        public SystemPipeline Pipeline = null!;
    }

    /// <summary>追击/分离用例的走廊宽度（格）：28 格够放一只怪与 20 米外的玩家。</summary>
    private const int CorridorWidth = 28; // arch-ok: 用例布局尺寸，不是玩法数值

    /// <summary>走廊高度（格）：上下各一排墙，中间可走。</summary>
    private const int CorridorHeight = 4; // arch-ok: 用例布局尺寸，不是玩法数值

    /// <summary>分离用例的场地宽度（格）。</summary>
    private const int ArenaWidth = 28; // arch-ok: 用例布局尺寸，不是玩法数值

    /// <summary>分离用例的场地高度（格）：要给 z=5.5 附近留出可走的纵深。</summary>
    private const int ArenaHeight = 12; // arch-ok: 用例布局尺寸，不是玩法数值

    /// <summary>四周一圈墙、中间全地面的方盒地图。</summary>
    private static string[] BoxedArt(int width, int height)
    {
        string border = new string('#', width);
        string floor = "#" + new string('.', width - 2) + "#";
        var art = new string[height];
        art[0] = border;
        for (int i = 1; i < height - 1; i++)
        {
            art[i] = floor;
        }
        art[height - 1] = border;
        return art;
    }

    /// <summary>建世界 + 意图采集之外的全部移动链，并把字符画摊成地图实体。</summary>
    private static Rig BuildRig(EntityStats stats, params string[] art)
    {
        var world = new World();
        var spawn = new MapTileSpawnSystem(Cell);
        var aiMove = new AiLocomotionSystem(stats);
        var moveAim = new MoveAimSystem(stats, stats);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(spawn, 0);
        pipeline.Add(aiMove, 10);
        pipeline.Add(moveAim, 20);
        pipeline.Add(new MovementSystem(), 30);
        pipeline.Add(new TileCollisionSystem(spawn, Cell), 40);

        DungeonMap map = DungeonMap.FromArt(art);
        spawn.Load(in map);

        var rig = new Rig
        {
            World = world,
            Spawn = spawn,
            AiMove = aiMove,
            Pipeline = pipeline,
        };

        pipeline.Build();
        // 摊图：MapTileSpawnSystem 在 Update 组、走命令缓冲，执行组后必须 Flush 才有格子实体。
        pipeline.ExecuteGroup(UpdateGroup.Update, Dt);
        world.Commands.Flush();
        return rig;
    }

    /// <summary>推进一个固定步并提交命令。</summary>
    private static void Step(Rig rig)
    {
        rig.Pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
        rig.World.Commands.Flush();
    }

    /// <summary>造一个玩家目标（有位置、有阵营；不参与移动链）。</summary>
    private static Entity SpawnPlayer(World world, Vector3 position)
    {
        Entity player = world.Create(
            new ActorIdentity { Kind = ActorKind.Player, Team = TeamId.Player, Control = ControlScheme.PlayerInput },
            new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One },
            new Team { Value = TeamId.Player });
        world.Commands.Flush();
        return player;
    }

    /// <summary>
    /// 造一只 AI 追击怪：挂齐移动链所需组件（ActorIdentity/Transform3/Velocity/MoveIntent/Hurtbox/
    /// IncomingDamage/AimTarget/Team/AiTarget）。<paramref name="target"/> 直接写进 AiTarget，等价于「意图采集已盯上它」。
    /// </summary>
    private static Entity SpawnChaser(World world, Vector3 position, Entity target)
    {
        Entity monster = world.Create(
            new ActorIdentity { Kind = ActorKind.Monster, Team = TeamId.Enemy, Control = ControlScheme.Ai },
            new Transform3 { Position = position, Rotation = Quaternion.Identity, Scale = Vector3.One },
            new Velocity { Linear = Vector3.Zero, Angular = Vector3.Zero });
        world.Set(monster, new MoveIntent());
        world.Set(monster, new Hurtbox { Radius = 0.45f, Height = 1.2f });
        world.Set(monster, new IncomingDamage());
        world.Set(monster, new AimTarget
        {
            Direction = Vector3.UnitX,
            Point = position + Vector3.UnitX,
            HasTarget = true,
        });
        world.Set(monster, new Team { Value = TeamId.Enemy });
        world.Set(monster, new AiTarget { Target = target });
        world.Commands.Flush();
        return monster;
    }

    /// <summary>给追击怪填移动/AI 数值（全部来自数值包；测试里直接给值）。</summary>
    private static void ConfigureChaser(EntityStats stats, Entity monster, float preferredRange, float separationRadius)
    {
        stats.Set(monster, StatId.MoveSpeed, 4f);
        stats.Set(monster, StatId.MoveAccelTime, 0f);
        stats.Set(monster, StatId.TurnResponseTime, 0f);
        stats.Set(monster, StatId.PreferredRange, preferredRange);
        stats.Set(monster, StatId.SeparationRadius, separationRadius);
        stats.Set(monster, StatId.AimRange, 100f);
    }

    /// <summary>地面平面距离（忽略高度差，与 AiLocomotionSystem 的口径一致）。</summary>
    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
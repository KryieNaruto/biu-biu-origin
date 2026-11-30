using System;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NVector3 = System.Numerics.Vector3;

namespace BiuBiuOrigin.Tests.Actor;

/// <summary>
/// <b>墙体阻挡测试</b>：用真实 <see cref="World"/> + <see cref="MovementSystem"/> + <see cref="TileCollisionSystem"/>
/// 逐固定步推进，断言「走进不可走格的人被回滚 / 卡在墙里的人被挪出来」。
/// <para>
/// <b>为什么必须带 MovementSystem</b>：<see cref="TileCollisionSystem"/> 只在实体<b>已经进入不可走格</b>之后才介入
/// （当前格可走时直接跳过）。所以测试要先让 MovementSystem 把速度积分成新位置，再让碰撞系统回滚它 ——
/// 少了前者，实体永远停在格子中心，测到的只是「没动」，证明不了阻挡接线是对的。
/// </para>
/// <para>
/// <b>格宽为什么取 1 米</b>：让「格中心 (x+0.5)」「走一步 1 米正好跨进邻格」的算术一目了然；
/// 真实场景用的是 <c>DungeonOptions.TileSizeMetersDefault</c>。
/// </para>
/// </summary>
[TestClass]
public sealed class TileCollisionSystemTests
{
    private const float Dt = 1f / 60f;
    private const float Cell = 1f;

    /// <summary>一步正好走 1 米（= 一格）：60 m/s × (1/60) s。</summary>
    private const float StepSpeed = 60f;

    private sealed class Rig
    {
        public World World = null!;
        public MapTileSpawnSystem Spawn = null!;
        public TileCollisionSystem Collision = null!;
        public SystemPipeline Pipeline = null!;
    }

    /// <summary>建世界 + 管線，并把字符画摊成地图实体（执行一帧 Update 后即可查询格类型）。</summary>
    private static Rig BuildRig(params string[] art)
    {
        var world = new World();
        var spawn = new MapTileSpawnSystem(Cell);
        var collision = new TileCollisionSystem(spawn, Cell);
        var pipeline = new SystemPipeline(world);
        pipeline.Add(spawn, 0);
        pipeline.Add(new MovementSystem(), 1);
        pipeline.Add(collision, 2);

        DungeonMap map = DungeonMap.FromArt(art);
        spawn.Load(in map);

        var rig = new Rig { World = world, Spawn = spawn, Collision = collision, Pipeline = pipeline };

        // 摊图：MapTileSpawnSystem 在 Update 组、内部走命令缓冲，所以执行组后必须 Flush 才有实体。
        pipeline.ExecuteGroup(UpdateGroup.Update, Dt);
        world.Commands.Flush();
        return rig;
    }

    /// <summary>造一个带 Transform/Velocity/Hurtbox 的实体；<paramref name="damageable"/> 决定是否挂 IncomingDamage。</summary>
    private static Entity Spawn(Rig rig, NVector3 position, NVector3 velocity, bool damageable)
    {
        Entity entity = rig.World.Create(
            new Transform3
            {
                Position = position,
                Rotation = System.Numerics.Quaternion.Identity,
                Scale = NVector3.One,
            },
            new Velocity { Linear = velocity, Angular = NVector3.Zero },
            new Hurtbox { Radius = 0.5f, Height = 1f });

        // 内核 Create 只到 3 元泛型；第 4 个组件（受击窗口）用 Set 补齐：子弹不挂它，人物挂它。
        if (damageable)
        {
            rig.World.Set(entity, new IncomingDamage());
        }

        rig.World.Commands.Flush();
        return entity;
    }

    /// <summary>推进一个固定步并提交命令。</summary>
    private static void Step(Rig rig)
    {
        rig.Pipeline.ExecuteGroup(UpdateGroup.FixedUpdate, Dt);
        rig.World.Commands.Flush();
    }

    private static NVector3 Position(Rig rig, Entity entity)
        => rig.World.Get<Transform3>(entity).Position;

    /// <summary>三面墙围住一格地面：中心 (1,1) 是唯一可走格，四邻全是墙。</summary>
    private static Rig WalledRoom() => BuildRig("###", "#.#", "###");

    [TestMethod]
    public void MoveIntoWallX_IsBlocked()
    {
        Rig rig = WalledRoom();
        Entity hero = Spawn(rig, TileGridSpace.Center(1, 1, Cell), new NVector3(StepSpeed, 0f, 0f), damageable: true);

        Step(rig);

        NVector3 p = Position(rig, hero);
        // 撞 +X 墙：X 回滚到格中心 1.5，仍留在 (1,1)。
        Assert.AreEqual(1.5f, p.X, 0.01f, "撞 +X 墙后 X 应回滚到起始格中心，而不是留在墙里");
        Assert.AreEqual(1.5f, p.Z, 0.01f, "撞 +X 墙不应改变 Z");
        Assert.AreEqual(1, rig.Collision.BlockedCount, "撞墙应被计数一次");
    }

    [TestMethod]
    public void MoveIntoWallZ_IsBlocked()
    {
        Rig rig = WalledRoom();
        Entity hero = Spawn(rig, TileGridSpace.Center(1, 1, Cell), new NVector3(0f, 0f, StepSpeed), damageable: true);

        Step(rig);

        NVector3 p = Position(rig, hero);
        Assert.AreEqual(1.5f, p.X, 0.01f, "撞 +Z 墙不应改变 X");
        Assert.AreEqual(1.5f, p.Z, 0.01f, "撞 +Z 墙后 Z 应回滚到起始格中心");
        Assert.AreEqual(1, rig.Collision.BlockedCount, "撞墙应被计数一次");
    }

    [TestMethod]
    public void MoveIntoObstacle_IsBlocked()
    {
        // 右边一格是障碍（X），不是墙 —— 两者都属于不可走格。
        Rig rig = BuildRig("###", "#.X", "###");
        Entity hero = Spawn(rig, TileGridSpace.Center(1, 1, Cell), new NVector3(StepSpeed, 0f, 0f), damageable: true);

        Step(rig);

        NVector3 p = Position(rig, hero);
        Assert.AreEqual(1.5f, p.X, 0.01f, "撞障碍后 X 应回滚，而不是走进障碍格");
        Assert.AreEqual(1, rig.Collision.BlockedCount, "撞障碍应被计数一次");
    }

    [TestMethod]
    public void MoveIntoOutOfGrid_IsBlocked()
    {
        // 整张图都是地面：最右一格 (2,1) 再往 +X 就是图外（同样不可走）。
        Rig rig = BuildRig("...", "...", "...");
        Entity hero = Spawn(rig, TileGridSpace.Center(2, 1, Cell), new NVector3(StepSpeed, 0f, 0f), damageable: true);

        Step(rig);

        NVector3 p = Position(rig, hero);
        Assert.AreEqual(2.5f, p.X, 0.01f, "走出图外应被回滚到最右格内，而不是跑到图外");
        Assert.AreEqual(2, (int)MathF.Floor(p.X / Cell), "最终 X 格号应仍是 2");
        Assert.AreEqual(1, rig.Collision.BlockedCount, "出图应被计数一次");
    }

    [TestMethod]
    public void BulletWithoutIncomingDamage_IsNotBlocked()
    {
        // 子弹同样带 Hurtbox，但没有 IncomingDamage —— 它必须能飞出去，不能被钉在墙格里。
        Rig rig = WalledRoom();
        NVector3 start = TileGridSpace.Center(2, 1, Cell); // 墙格中心
        Entity bullet = Spawn(rig, start, NVector3.Zero, damageable: false);

        Step(rig);

        NVector3 p = Position(rig, bullet);
        Assert.AreEqual(start.X, p.X, 0.001f, "无 IncomingDamage 的实体不应被挪动");
        Assert.AreEqual(start.Z, p.Z, 0.001f, "无 IncomingDamage 的实体不应被挪动");
        Assert.AreEqual(0, rig.Collision.BlockedCount, "子弹不应被计为被阻挡");
    }

    [TestMethod]
    public void StuckInsideWall_IsRelocatedToWalkable()
    {
        // 直接把人物摆进墙格中心：回滚救不了它，必须挪到最近的可走格 (1,1)。
        Rig rig = WalledRoom();
        Entity hero = Spawn(rig, TileGridSpace.Center(2, 1, Cell), NVector3.Zero, damageable: true);

        Step(rig);

        NVector3 p = Position(rig, hero);
        Assert.AreEqual(1.5f, p.X, 0.01f, "卡在墙里的人物应被挪到最近可走格的中心 X");
        Assert.AreEqual(1.5f, p.Z, 0.01f, "卡在墙里的人物应被挪到最近可走格的中心 Z");
        Assert.AreEqual(1, rig.Collision.BlockedCount, "卡墙救援应被计数一次");
    }
}
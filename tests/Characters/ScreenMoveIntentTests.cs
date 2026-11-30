using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    // ==================================================================
    // ScreenMoveIntentSystem：屏幕基意图 → 世界方向
    // ==================================================================
    //
    // 钉住三件事：
    // ① 玩家输入实体的意图按相机基旋成世界方向（W/S 不在系统里，只验证「右/前」两个世界向量）；
    // ② AI / 脚本实体的 MoveIntent 不被覆盖（玩家与怪物各写各的来源）；
    // ③ 没有可用相机（Valid=0）时一个实体都不驱动。
    // ==================================================================

    [TestClass]
    public sealed class ScreenMoveIntentTests
    {
        private const float Dt = 1f / 60f;

        private static Entity MakeCameraFrame(World world, Vector3 right, Vector3 forward, byte valid)
        {
            return world.Create(new CameraFrame { Right = right, Forward = forward, Valid = valid });
        }

        private static Entity MakeMover(
            World world,
            ControlScheme control,
            int moveX,
            int moveY,
            Vector3 initialVelocity,
            float initialMagnitude)
        {
            var identity = new ActorIdentity { Control = control };
            var intent = new ActorIntent { MoveX = moveX, MoveY = moveY };
            Entity entity = world.Create(identity, intent);
            world.Set(entity, new MoveIntent { Velocity = initialVelocity, Magnitude = initialMagnitude });
            return entity;
        }

        private static ScreenMoveIntentSystem Run(World world, Entity cameraFrame)
        {
            var pipeline = new SystemPipeline(world);
            var system = new ScreenMoveIntentSystem(cameraFrame);
            pipeline.Add(system, 0);
            pipeline.Build();
            pipeline.Execute(Dt);
            return system;
        }

        [TestMethod]
        public void PlayerInput_RotatesScreenIntentIntoWorldDirection()
        {
            using var world = new World();
            Entity camera = MakeCameraFrame(world, Vector3.UnitX, Vector3.UnitZ, valid: 1);
            Entity player = MakeMover(world, ControlScheme.PlayerInput, 65536, 0, Vector3.Zero, 0f);

            ScreenMoveIntentSystem system = Run(world, camera);

            MoveIntent move = world.Get<MoveIntent>(player);
            Assert.AreEqual(new Vector3(1f, 0f, 0f), move.Velocity, "MoveX=+1 应映射到相机的屏幕右方向");
            Assert.AreEqual(1f, move.Magnitude, 1e-5f);
            Assert.AreEqual(1, system.DrivenCount, "只有写出了非零意图才计入 DrivenCount");
        }

        [TestMethod]
        public void AiMoveIntent_IsNotOverwritten()
        {
            using var world = new World();
            Entity camera = MakeCameraFrame(world, Vector3.UnitX, Vector3.UnitZ, valid: 1);
            Vector3 aiVelocity = new(0.5f, 0f, 0.5f);
            Entity ai = MakeMover(world, ControlScheme.Ai, 65536, 0, aiVelocity, 0.5f);

            ScreenMoveIntentSystem system = Run(world, camera);

            MoveIntent move = world.Get<MoveIntent>(ai);
            Assert.AreEqual(aiVelocity, move.Velocity, "AI 的 MoveIntent 由它自己的来源负责，不能被本系统覆盖");
            Assert.AreEqual(0.5f, move.Magnitude, 1e-5f);
            Assert.AreEqual(0, system.DrivenCount);
        }

        [TestMethod]
        public void InvalidCameraFrame_DrivesNothing()
        {
            using var world = new World();
            Entity camera = MakeCameraFrame(world, Vector3.Zero, Vector3.Zero, valid: 0);
            Entity player = MakeMover(world, ControlScheme.PlayerInput, 65536, 0, Vector3.Zero, 0f);

            ScreenMoveIntentSystem system = Run(world, camera);

            MoveIntent move = world.Get<MoveIntent>(player);
            Assert.AreEqual(Vector3.Zero, move.Velocity, "没有可用相机时不应驱动任何实体");
            Assert.AreEqual(0f, move.Magnitude, 1e-5f);
            Assert.AreEqual(0, system.DrivenCount);
        }
    }
}
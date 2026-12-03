using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	// ==================================================================
	// 冲刺系统的机制验收（T210 后）
	// ==================================================================
	//
	// T210 用户裁定「清单外直接删功能」：DashSpeedMul / DashDuration 不再是 StatId，
	// 冲刺的时长与倍率已按常量收口。因此原先「技能读数值包」的那组用例整体删除，
	// 这里只保留**不需要任何 StatId** 的系统层行为：
	//   ① DashSystem 在冲刺窗口内把 Velocity 顶成 Direction × Speed；
	//   ② 窗口结束后移除 DashState 并把 Velocity 归零；
	//   ③ 没人冲刺时系统什么都不做。
	// 这三条正是「冲刺会不会变成无限速度 / 会不会滑冰」的唯一判据，且不依赖被删的数值列。
	// ==================================================================

	[TestClass]
	public sealed class DashSkillTests
	{
		private const float Dt = 1f / 60f;

		/// <summary>建一个带位置与速度的实体（DashSystem 的查询只要求 DashState + Velocity）。</summary>
		private static World NewWorldWithHero(out Entity hero)
		{
			var world = new World(chunkCapacity: 64);
			hero = world.Create(
				new Transform3
				{
					Position = Vector3.Zero,
					Rotation = Quaternion.Identity,
					Scale = Vector3.One,
				},
				new Velocity { Linear = Vector3.Zero, Angular = Vector3.Zero });
			world.Commands.Flush();
			return world;
		}

		[TestMethod]
		public void DashSystem_MovesEntityAlongDashDirection()
		{
			World world = NewWorldWithHero(out Entity hero);

			// 手工挂一个朝 +X 的冲刺（绕开技能层，单独验证系统层）。
			Vector3 start = world.Get<Transform3>(hero).Position;
			world.Set(hero, new DashState
			{
				Remaining = 0.2f,
				Duration = 0.2f,
				Direction = Vector3.UnitX,
				Speed = 20f,
			});

			// 顺序要紧：DashSystem 写 Velocity，MovementSystem 用 Velocity 积分位置。
			var dash = new DashSystem();
			var move = new MovementSystem();
			var pipeline = new SystemPipeline(world);
			pipeline.Add(dash, 0);
			pipeline.Add(move, 1);
			pipeline.Build();

			for (int i = 0; i < 12; i++)
			{
				pipeline.Execute(Dt);
			}

			Vector3 end = world.Get<Transform3>(hero).Position;
			float moved = Vector3.Distance(start, end);

			Assert.IsTrue(end.X > start.X, $"朝 +X 冲刺后 X 必须增大（起 {start.X:F2} 止 {end.X:F2}）");
			Assert.IsTrue(moved > 1.5f, $"冲刺 0.2s × 20m/s 应当移动数米，实际只动了 {moved:F2}m");
			Assert.IsTrue(Math.Abs(end.Z - start.Z) < 0.05f, "冲刺方向必须严格沿 Direction，不应有横向漂移");
		}

		[TestMethod]
		public void DashSystem_EndsAndRemovesComponent_AtConfiguredDuration()
		{
			World world = NewWorldWithHero(out Entity hero);
			world.Set(hero, new DashState
			{
				Remaining = 0.1f,
				Duration = 0.1f,
				Direction = Vector3.UnitX,
				Speed = 10f,
			});

			var dash = new DashSystem();
			var move = new MovementSystem();
			var pipeline = new SystemPipeline(world);
			pipeline.Add(dash, 0);
			pipeline.Add(move, 1);
			pipeline.Build();

			// 0.1s @ 60fps ≈ 6 帧；跑 10 帧保证越过终点。
			// FinishedCount 是**每帧重置**的（它描述"这一帧结束了几个"），所以要跨帧累加。
			int totalFinished = 0;
			for (int i = 0; i < 10; i++)
			{
				pipeline.Execute(Dt);
				totalFinished += dash.FinishedCount;
			}

			Assert.IsFalse(world.TryGet<DashState>(hero, out _),
				"时长到了之后 DashState 必须被移除（否则实体会永远被顶在冲刺速度上）");
			Assert.IsTrue(totalFinished >= 1, $"系统应当记录到一次冲刺结束（累计 {totalFinished}）");
			Assert.AreEqual(0f, world.Get<Velocity>(hero).Linear.Length(), 1e-4f,
				"冲刺结束后必须把 Velocity 归零，否则会像踩在冰上继续滑行");
		}

		[TestMethod]
		public void DashSystem_IsNoOp_WhenNobodyIsDashing()
		{
			// 系统是**无条件注册**的，所以必须证明"没人冲的时候它什么都不做"，
			// 否则它会变成所有角色的隐性速度覆盖（悄悄改坏普通走动）。
			World world = NewWorldWithHero(out Entity hero);
			world.Set(hero, new Velocity { Linear = new Vector3(1f, 0f, 0f), Angular = Vector3.Zero });

			var dash = new DashSystem();
			var move = new MovementSystem();
			var pipeline = new SystemPipeline(world);
			pipeline.Add(dash, 0);
			pipeline.Add(move, 1);
			pipeline.Build();

			for (int i = 0; i < 5; i++)
			{
				pipeline.Execute(Dt);
			}

			Assert.AreEqual(0, dash.DashingCount, "没人冲刺时不该有实体被顶速度");
			Assert.AreEqual(0, dash.FinishedCount);
			Assert.IsFalse(world.TryGet<DashState>(hero, out _), "系统不该凭空给别人挂 DashState");
			Assert.AreEqual(1f, world.Get<Velocity>(hero).Linear.X, 1e-4f,
				"普通移动速度不得被 DashSystem 改动");
		}
	}
}
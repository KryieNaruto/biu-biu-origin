using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Horde;
using Game.Spawn.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 群潮追击 <see cref="HordeChaseSystem"/> 的验收用例。
/// <para>
/// <b>这里没有一条断言依赖"玩家真的在动"</b>：玩家只是一个静止目标，本用例要证明的是
/// 「<c>HordeChaseSystem</c> 把目标写进 <see cref="AiTarget"/>，下游移动链据此缩短距离」——
/// 目标没被写进去时，<c>AiLocomotionSystem</c> 会让怪站住，距离一动不动。
/// </para>
/// <para>
/// 移速 / 追击距离 / 加速响应都由用例内的读取器给出（生产环境来自数值包）。
/// </para>
/// </summary>
[TestClass]
public sealed class HordeChaseTests
{
	/// <summary>固定步长（与宿主 FixedUpdate 一致；帧率约定，不是玩法数值）。</summary>
	private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

	/// <summary>用例里的移速（米/秒）—— 测试接缝的输入，不是生产数值。</summary>
	private const float MoveSpeed = 4f; // arch-ok: 测试接缝的输入值

	/// <summary>用例里的初始距离（米）—— 布局参数。</summary>
	private const float StartDistance = 40f; // arch-ok: 用例布局距离

	/// <summary>跑多少帧后检查距离（1 秒）。</summary>
	private const int Frames = 60; // arch-ok: 用例观测窗口

	/// <summary>60 帧内至少要缩短这么多米（4 m/s × 1 s 的一半，留足余量）。</summary>
	private const float MinShrink = 2f; // arch-ok: 用例判据，不是玩法数值

	[TestMethod]
	public void HordeChasesPlayer_AndDistanceShrinks()
	{
		using var world = new World();

		Entity player = CreatePlayer(world, Vector3.Zero);
		Entity monster = CreateMonster(world, new Vector3(0f, 0f, StartDistance));

		var stats = new StubStats();
		var chase = new HordeChaseSystem();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(chase, 19);
		pipeline.Add(new AiLocomotionSystem(stats), 100);
		pipeline.Add(new MoveAimSystem(stats, stats), 110);
		pipeline.Add(new MovementSystem(), 120);
		pipeline.Build();

		float before = Distance(world, player, monster);

		for (int frame = 0; frame < Frames; frame++)
		{
			pipeline.Execute(Dt);
			world.Commands.Flush();
		}

		Assert.IsTrue(world.TryGet(monster, out AiTarget target), "群潮怪必须有 AiTarget");
		Assert.AreEqual(player, target.Target, "HordeChaseSystem 必须把目标钉在玩家身上（否则怪不会动）");

		float after = Distance(world, player, monster);
		Assert.IsTrue(before - after >= MinShrink,
			"60 帧内距离必须缩短至少 " + MinShrink + " 米，实际 " + (before - after) + " 米（"
			+ before + " → " + after + "）。距离不变 = 目标没写进 AiTarget，或下游移动链没消费它。");
	}

	[TestMethod]
	public void WithoutPlayer_TargetStaysNone()
	{
		using var world = new World();
		Entity monster = CreateMonster(world, new Vector3(0f, 0f, StartDistance));

		var chase = new HordeChaseSystem();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(chase, 19);
		pipeline.Build();

		for (int frame = 0; frame < Frames; frame++)
		{
			pipeline.Execute(Dt);
			world.Commands.Flush();
		}

		Assert.IsTrue(world.TryGet(monster, out AiTarget target), "群潮怪必须有 AiTarget");
		Assert.IsTrue(target.Target.IsNone, "世界里没有玩家时，目标必须保持 None（不得凭空指向一个实体）");
		Assert.AreEqual(0, target.MemoryRemaining, "没有玩家时不得留下目标记忆");
		Assert.AreEqual(0, chase.DrivenCount, "没有玩家时不应有任何一个群潮怪被驱动");
	}

	private static Entity CreatePlayer(World world, Vector3 at)
	{
		var transform = new Transform3 { Position = at };
		var identity = new ActorIdentity
		{
			Kind = ActorKind.Player,
			Team = TeamId.Player,
			Control = ControlScheme.PlayerInput,
		};
		return world.Create(transform, identity);
	}

	private static Entity CreateMonster(World world, Vector3 at)
	{
		var transform = new Transform3 { Position = at };
		var identity = new ActorIdentity
		{
			Kind = ActorKind.Monster,
			Team = TeamId.Enemy,
			Control = ControlScheme.Ai,
		};

		Entity monster = world.Create(transform, identity);
		world.Set(monster, new Velocity());
		world.Set(monster, new AiTarget { Target = Entity.None });
		world.Set(monster, new MoveIntent());
		world.Set(monster, new AimTarget { Direction = Vector3.UnitZ, HasTarget = true });
		world.Set(monster, new HordeTag { Entity = monster, Power = 1f });
		return monster;
	}

	private static float Distance(World world, Entity a, Entity b)
	{
		Vector3 delta = world.Get<Transform3>(b).Position - world.Get<Transform3>(a).Position;
		delta.Y = 0f;
		return delta.Length();
	}

	/// <summary>
	/// 数值读取器的测试替身：同时满足三个读取接口（生产环境由数值包仓库实现）。
	/// 只提供"够跑一条移动链"的数，不含任何玩法判断。
	/// </summary>
	private sealed class StubStats : IActorStatReader, IMoveStatReader, IAimStatReader
	{
		public float Read(Entity entity, StatId stat, float fallback) => stat switch
		{
			StatId.PreferredRange => 1f,
			StatId.SeparationRadius => 0f,
			_ => fallback,
		};

		public bool HasStats(Entity entity) => true;

		public float MoveSpeed(Entity entity, float fallback) => HordeChaseTests.MoveSpeed;

		public float AccelerationSeconds(Entity entity, float fallback) => 0f;

		public float TurnResponseSeconds(Entity entity, float fallback) => 0f;

		public float AimRangeMeters(Entity entity, float fallback) => Read(entity, StatId.AimRange, fallback);
	}
}
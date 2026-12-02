using System;
using System.Collections.Generic;
using System.Numerics;
using BiuBiuOrigin.Tests.Combat;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Spawn.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// <b>T126：离屏群潮只算数据、不落地模型</b> —— 群潮怪出生不带 <see cref="View"/>，
/// 靠近玩家时由 <see cref="HordeViewGateSystem"/> 补回；<see cref="View"/> 与
/// <see cref="ViewAppearance"/> 永不出现单边。
/// </summary>
[TestClass]
public sealed class HordeViewGateTests
{
	/// <summary>用例布局参数（不是玩法数值；真值来自宿主对 HordeViewGateSystem 的构造入参）。</summary>
	private const float RevealRadius = 10f; // arch-ok: 用例布局参数，不是玩法数值

	/// <summary>固定步长（帧率约定，不是玩法数值）。</summary>
	private const float Dt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

	// ─────────────────────────────────────────────────────────────
	// ① 出生：群潮怪没有 View，但两侧都有 ViewAppearance
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void HordeSpawn_DefersViewButKeepsAppearance()
	{
		using var rig = new CombatChainRig();

		Entity normal = rig.SpawnActor("goblin_grunt", Vector3.Zero);
		Entity horde = rig.SpawnActor(
			"goblin_grunt", new Vector3(2f, 0f, 0f), isHorde: true, hordePower: 1f);

		Assert.IsTrue(rig.World.Has<View>(normal), "普通怪出生必须带 View（视图桥据此租节点）");
		Assert.IsFalse(rig.World.Has<View>(horde), "群潮怪出生不得带 View（离屏只算数据）");
		Assert.IsTrue(rig.World.Has<ViewAppearance>(normal), "普通怪必须有 ViewAppearance");
		Assert.IsTrue(rig.World.Has<ViewAppearance>(horde), "群潮怪必须保留 ViewAppearance（外观已备好）");
	}

	// ─────────────────────────────────────────────────────────────
	// ② 进屏门：只补半径内的群潮怪
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Gate_RevealsOnlyInsideRadius()
	{
		var setup = BuildGateWorld();
		using World world = setup.World;

		var run = RunGate(world);

		Assert.IsTrue(world.Has<View>(setup.Near), "半径内的群潮怪必须被补回 View");
		Assert.IsFalse(world.Has<View>(setup.Far), "半径外的群潮怪不得被补回 View");
		Assert.AreEqual(1, run.Gate.RevealedCount, "本帧只应补回一只");
	}

	// ─────────────────────────────────────────────────────────────
	// ③ 门不动普通怪：已有 View 的非群潮实体保持原样
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Gate_DoesNotTouchNormalActors()
	{
		using var world = new World();
		var assembler = new CapabilityAssembler(world);

		Spawn(assembler, Vector3.Zero, TeamId.Player);
		Entity normal = Spawn(assembler, new Vector3(1f, 0f, 0f), TeamId.Enemy);
		world.Commands.Flush();

		var run = RunGate(world);

		Assert.IsTrue(world.Has<View>(normal), "普通怪本来就有 View");
		Assert.AreEqual(0, world.Get<View>(normal).Slot, "普通怪的 View.Slot 不得被改写");
		Assert.AreEqual(0, run.Gate.RevealedCount, "没有群潮标记的实体不得被门处理");
	}

	// ─────────────────────────────────────────────────────────────
	// ④ 幂等：已进屏的群潮怪下一帧不会再补一次
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void Gate_IsIdempotent()
	{
		var setup = BuildGateWorld();
		using World world = setup.World;

		var run = RunGate(world);
		Assert.IsTrue(world.Has<View>(setup.Near), "第一帧半径内必须补回 View");

		run.Pipeline.Execute(Dt);
		world.Commands.Flush();

		Assert.AreEqual(0, run.Gate.RevealedCount, "已进屏的群潮怪下一帧不得重复补 View");
		Assert.IsTrue(world.Has<View>(setup.Near), "重复跑一帧后 View 仍在");
	}

	// ─────────────────────────────────────────────────────────────
	// ⑤ 配对不变式：任何有 View 的实体都必须有 ViewAppearance
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void PairInvariant_ViewImpliesAppearance()
	{
		var setup = BuildGateWorld();
		using World world = setup.World;

		RunGate(world);

		var viewers = new List<Entity>();
		world.Query<View>().ForEach<View>((Span<View> views) =>
		{
			for (int i = 0; i < views.Length; i++)
			{
				viewers.Add(views[i].Owner);
			}
		});

		Assert.IsGreaterThan(0, viewers.Count, "进屏后必须至少有一个带 View 的实体");
		for (int i = 0; i < viewers.Count; i++)
		{
			Assert.IsTrue(
				world.Has<ViewAppearance>(viewers[i]),
				"有 View 的实体必须有 ViewAppearance（不允许单边）");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// 台架
	// ─────────────────────────────────────────────────────────────

	private sealed class GateWorld
	{
		public World World = null!;
		public Entity Near;
		public Entity Far;
	}

	/// <summary>1 个玩家 + 半径内/外各一只「已剥掉 View 的群潮怪」。</summary>
	private static GateWorld BuildGateWorld()
	{
		var world = new World();
		var assembler = new CapabilityAssembler(world);

		Spawn(assembler, Vector3.Zero, TeamId.Player);
		Entity near = Spawn(assembler, new Vector3(RevealRadius - 1f, 0f, 0f), TeamId.Enemy);
		Entity far = Spawn(assembler, new Vector3(RevealRadius + 1f, 0f, 0f), TeamId.Enemy);
		world.Commands.Flush();

		// 手动把两只怪变成群潮并剥掉 View（出生路径的真实效果）。
		world.Commands.Set(near, new HordeTag { Entity = near, Power = 1f });
		world.Commands.Remove<View>(near);
		world.Commands.Set(far, new HordeTag { Entity = far, Power = 1f });
		world.Commands.Remove<View>(far);
		world.Commands.Flush();

		Assert.IsFalse(world.Has<View>(near), "台架：半径内群潮怪必须已剥掉 View");
		Assert.IsFalse(world.Has<View>(far), "台架：半径外群潮怪必须已剥掉 View");

		return new GateWorld { World = world, Near = near, Far = far };
	}

	/// <summary>建一条只含进屏门的管线，跑一帧并提交命令，返回该系统与管线（便于再跑一帧）。</summary>
	private static (HordeViewGateSystem Gate, SystemPipeline Pipeline) RunGate(World world)
	{
		var gate = new HordeViewGateSystem(RevealRadius);
		var pipeline = new SystemPipeline(world);
		pipeline.Add(gate, 0);
		pipeline.Build();
		pipeline.Execute(Dt);
		world.Commands.Flush();
		return (gate, pipeline);
	}

	private static Entity Spawn(CapabilityAssembler assembler, Vector3 at, TeamId team)
	{
		SpawnInit init = SpawnInit.At(at, team);
		init.Identity = new ActorIdentity { Team = team };
		Assert.IsTrue(
			assembler.TrySpawn(Capability.Actor, in init, SpawnReason.Placed, out Entity entity),
			"最小实体必须能被装配：" + assembler.LastRejectReason);
		return entity;
	}
}
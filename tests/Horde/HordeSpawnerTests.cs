using System;
using System.Collections.Generic;
using System.IO;
using Game.Actor;
using Game.Core.Horde;
using Game.Spawn.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 群潮刷怪器 <see cref="HordeSpawner"/> 与生成请求契约的验收用例。
/// <para>
/// 全部用真源 <c>config/horde.json</c>，不在这里抄任何曲线/半径 —— 规则值只在数据里改。
/// 假网格：20×20 全可走、全部 <c>roomSlot=3</c>、格边长 6 米，玩家固定在 <c>(60,0,60)</c>。
/// </para>
/// </summary>
[TestClass]
public sealed class HordeSpawnerTests
{
	private const int GridWidth = 20;
	private const int GridHeight = 20;
	private const float CellSize = 6f;
	private const int PlayerRoom = 3;
	private static readonly System.Numerics.Vector3 PlayerPosition = new System.Numerics.Vector3(60f, 0f, 60f);

	private static HordeRules? _rules;

	private static HordeRules Rules => _rules ??= LoadRules();

	private static string? _json;

	private static string ShippedJson => _json ??= ReadShippedJson();

	[TestMethod]
	public void Advance_600Seconds_AliveTracksMinIntegralCap()
	{
		HordeGrid grid = MakeGrid();
		var spawner = new HordeSpawner(Rules, grid);
		var batch = new List<HordeSpawn>();

		float dt = 1f / 60f;
		const int totalTicks = 600 * 60;
		int[] checkpoints = { 180, 360, 540, 600 };
		int nextCheckpoint = 0;
		double integral = 0d;
		int lastTotal = 0;

		for (int tick = 1; tick <= totalTicks; tick++)
		{
			// 本用例把「全部已生成」当作仍然存活：实际生成数 = 同时刻的存活数，
			// 于是 allowed = floor(maxAlive) - 已生成，生成数被两条上界同时夹住。
			spawner.Advance(dt, PlayerPosition, spawner.TotalSpawned, batch);
			integral += Rules.SpawnRatePerSecond.Evaluate(spawner.ElapsedSeconds) * dt;

			Assert.IsTrue(spawner.TotalSpawned >= lastTotal, "累计生成数不得回退（monotonic）。");
			lastTotal = spawner.TotalSpawned;

			if (nextCheckpoint < checkpoints.Length && tick == checkpoints[nextCheckpoint] * 60)
			{
				float t = spawner.ElapsedSeconds;
				int expected = Math.Min(
					(int)integral,
					(int)MathF.Floor(Rules.MaxAlive.Evaluate(t)));
				int actual = spawner.TotalSpawned;

				Assert.IsTrue(actual <= expected,
					"t=" + t + " 生成数 " + actual + " 不得超过预算/上限 " + expected + "。");
				Assert.IsTrue(expected - actual <= 1,
					"t=" + t + " 生成数 " + actual + " 落后预算/上限 " + expected + " 超过 1。");
				nextCheckpoint++;
			}
		}

		Assert.AreEqual(checkpoints.Length, nextCheckpoint, "四个检查点都必须跑到。");
	}

	[TestMethod]
	public void AllSpawns_InPlayerRoom_OffScreen_AndInBounds()
	{
		HordeGrid grid = MakeGrid();
		var spawner = new HordeSpawner(Rules, grid);
		var batch = new List<HordeSpawn>();

		float dt = 1f / 60f;
		int collected = 0;

		for (int tick = 0; tick < 120 * 60; tick++)
		{
			spawner.Advance(dt, PlayerPosition, 0, batch);
			for (int i = 0; i < batch.Count; i++)
			{
				HordeSpawn spawn = batch[i];
				int x = (int)MathF.Floor(spawn.Position.X / CellSize);
				int z = (int)MathF.Floor(spawn.Position.Z / CellSize);

				Assert.IsTrue(x >= 0 && x < GridWidth, "落点 x 越界：" + x);
				Assert.IsTrue(z >= 0 && z < GridHeight, "落点 z 越界：" + z);
				Assert.AreEqual(PlayerRoom, grid.RoomSlotOf(x, z), "落点必须在玩家所在房间。");
				Assert.IsTrue(grid.IsWalkable(x, z), "落点必须可行走。");

				float distance = System.Numerics.Vector3.Distance(spawn.Position, PlayerPosition);
				Assert.IsTrue(distance >= Rules.OffScreenRadiusMeters,
					"落点距玩家 " + distance + " 米，小于屏外半径 " + Rules.OffScreenRadiusMeters + "。");
				collected++;
			}
		}

		Assert.IsTrue(collected > 0, "120 秒内应当至少刷出一只怪。");
	}

	[TestMethod]
	public void Power_MatchesCurveWithinVariance()
	{
		HordeGrid grid = MakeGrid();
		var spawner = new HordeSpawner(Rules, grid);
		var batch = new List<HordeSpawn>();

		float dt = 1f / 60f;
		int checkedCount = 0;

		for (int tick = 0; tick < 120 * 60; tick++)
		{
			spawner.Advance(dt, PlayerPosition, 0, batch);
			float curve = Rules.PowerMul.Evaluate(spawner.ElapsedSeconds);

			for (int i = 0; i < batch.Count; i++)
			{
				float relative = MathF.Abs(batch[i].Power / curve - 1f);
				Assert.IsTrue(relative <= Rules.PowerVariance + 1e-3f,
					"强度相对误差 " + relative + " 超过浮动比例 " + Rules.PowerVariance + "。");
				checkedCount++;
			}
		}

		Assert.IsTrue(checkedCount > 0, "120 秒内应当至少刷出一只怪以检查强度。");
	}

	[TestMethod]
	public void SameSeed_SameSequence()
	{
		HordeGrid grid = MakeGrid();
		var first = new HordeSpawner(Rules, grid, seed: 4242);
		var second = new HordeSpawner(Rules, grid, seed: 4242);
		var batchA = new List<HordeSpawn>();
		var batchB = new List<HordeSpawn>();

		float dt = 1f / 60f;
		for (int tick = 0; tick < 60 * 60; tick++)
		{
			first.Advance(dt, PlayerPosition, 0, batchA);
			second.Advance(dt, PlayerPosition, 0, batchB);

			Assert.AreEqual(batchA.Count, batchB.Count, "同种子同 tick 的刷怪数必须一致。");
			for (int i = 0; i < batchA.Count; i++)
			{
				Assert.AreEqual(batchA[i].CharacterId, batchB[i].CharacterId);
				Assert.AreEqual(batchA[i].Position, batchB[i].Position);
				Assert.AreEqual(batchA[i].Power, batchB[i].Power);
			}
		}
	}

	[TestMethod]
	public void Advance_DropsBudgetWhenAtCap()
	{
		HordeGrid grid = MakeGrid();
		var spawner = new HordeSpawner(Rules, grid);
		var batch = new List<HordeSpawn>();

		float dt = 1f / 60f;
		for (int tick = 0; tick < 300 * 60; tick++)
		{
			// 存活数恒等于「推进后时刻」的存活上限：allowed 永远为 0。
			int cap = (int)MathF.Floor(Rules.MaxAlive.Evaluate(spawner.ElapsedSeconds + dt));
			spawner.Advance(dt, PlayerPosition, cap, batch);

			Assert.AreEqual(0, batch.Count, "达到存活上限时不得再刷怪。");
			Assert.AreEqual(0, spawner.TotalSpawned, "达到存活上限期间累计生成数必须保持 0。");
		}
	}

	[TestMethod]
	public void ActorSpawnRequest_DefaultIsNotHorde()
	{
		var request = new ActorSpawnRequest(0, default);

		Assert.IsFalse(request.IsHorde, "普通生成请求不得被当作群潮。");
		Assert.AreEqual(1f, request.HordePower, "默认强度倍率必须为 1。");
	}

	/// <summary>20×20 全可走、全部属于 <see cref="PlayerRoom"/> 的假网格。</summary>
	private static HordeGrid MakeGrid() =>
		new HordeGrid(
			GridWidth,
			GridHeight,
			CellSize,
			roomSlotOf: (x, z) => PlayerRoom,
			walkable: (x, z) => true);

	private static HordeRules LoadRules() => HordeRules.Parse(ShippedJson);

	/// <summary>从测试输出目录向上找工程根，读 <c>config/horde.json</c>（与 HordeRulesTests 同一路径策略）。</summary>
	private static string ReadShippedJson()
	{
		DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
			{
				string path = Path.Combine(dir.FullName, "config", "horde.json");
				Assert.IsTrue(File.Exists(path), "找不到 horde.json：" + path + "。它必须在工程根的 config/ 下。");
				return File.ReadAllText(path);
			}
			dir = dir.Parent;
		}

		Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
		return string.Empty;
	}
}
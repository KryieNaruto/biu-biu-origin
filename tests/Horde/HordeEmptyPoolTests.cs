using System.Collections.Generic;
using System.Numerics;
using Game.Core.Horde;
using Game.Spawn.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 「<c>monsters: []</c> 是合法配置」的回归用例：空怪物池不抛异常，刷怪器也永不产出。
/// <para>
/// T171 最小原型把怪物池清空后，若 <see cref="HordeRules.Validate"/> 仍要求非空，
/// 场景 <c>_Ready</c> 会在 <c>SetMap</c> 之前抛，随后每帧 NullReferenceException。
/// </para>
/// </summary>
[TestClass]
public sealed class HordeEmptyPoolTests
{
	private const string EmptyPoolJson = @"{
  ""run"": { ""durationSeconds"": 900, ""seed"": 12345 },
  ""curves"": {
    ""spawnRatePerSecond"": [[0, 0.4], [900, 6.0]],
    ""maxAlive"":            [[0, 12],  [900, 140]],
    ""powerMul"":            [[0, 1.0], [900, 3.2]]
  },
  ""spawn"": {
    ""offScreenRadiusMeters"": 28.0,
    ""revealRadiusMeters"": 24.0,
    ""maxSpawnAttempts"": 24,
    ""powerVariance"": 0.08
  },
  ""monsters"": []
}";

	[TestMethod]
	public void EmptyMonsterPool_ParsesAndValidates()
	{
		HordeRules rules = HordeRules.Parse(EmptyPoolJson);

		rules.Validate();

		Assert.AreEqual(0, rules.TotalWeight);
		Assert.AreEqual(0, rules.Monsters.Count);
	}

	[TestMethod]
	public void EmptyMonsterPool_SpawnerNeverSpawns()
	{
		HordeRules rules = HordeRules.Parse(EmptyPoolJson);
		rules.Validate();

		var grid = new HordeGrid(20, 20, 6f, (x, z) => 3, (x, z) => true);
		var spawner = new HordeSpawner(rules, grid);
		var position = new Vector3(60f, 0f, 60f);
		var results = new List<HordeSpawn>();

		for (int tick = 0; tick < 600 * 60; tick++) // arch-ok: 探针时长（测试用）
		{
			spawner.Advance(1f / 60f, position, 0, results); // arch-ok: 探针时长（测试用）
		}

		Assert.AreEqual(0, spawner.TotalSpawned);
		Assert.AreEqual(0, results.Count);
	}
}
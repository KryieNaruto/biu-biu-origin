using System;
using System.IO;
using System.Text.Json.Nodes;
using Game.Core.Horde;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Horde;

/// <summary>
/// 群潮真源 <c>config/horde.json</c> 与 <see cref="HordeRules"/> / <see cref="PiecewiseCurve"/>
/// 的验收用例。
/// <para>
/// 钉住三件事：曲线求值口径（帧间插值 + 两端夹紧）、真源 JSON 能被严格解析并自洽、
/// 非法配置必须明确抛错而不是静默兜底。权重选择不带 <see cref="Random"/>，故可确定断言。
/// </para>
/// </summary>
[TestClass]
public sealed class HordeRulesTests
{
	private static HordeRules? _rules;

	/// <summary>真源 JSON 解析出来的规则（懒加载，多个用例共用）。</summary>
	private static HordeRules Rules => _rules ??= LoadRules();

	[TestMethod]
	public void Curve_ThreePoints_InterpolatesAndClamps()
	{
		var curve = new PiecewiseCurve((0f, 0f), (10f, 100f), (20f, 0f));

		Assert.AreEqual(50f, curve.Evaluate(5f), 1e-4f, "5s 应落在 0 与 100 的中点");
		Assert.AreEqual(50f, curve.Evaluate(15f), 1e-4f, "15s 应落在两次插值的中点");
		Assert.AreEqual(100f, curve.Evaluate(10f), 1e-4f, "关键帧上应取原值");
		Assert.AreEqual(0f, curve.Evaluate(-5f), 1e-4f, "首帧之前必须夹紧到首值");
		Assert.AreEqual(0f, curve.Evaluate(25f), 1e-4f, "末帧之后必须夹紧到末值");
	}

	[TestMethod]
	public void Rules_ShippedJson_ParsesAndValidates()
	{
		Rules.Validate();
		Assert.AreEqual(12345, Rules.Seed, "真源 run.seed 必须解析为 12345");
		Assert.AreEqual(900f, Rules.DurationSeconds, 1e-4f, "真源时长应为 900 秒");
	}

	[TestMethod]
	public void Rules_ShippedCurves_EvaluateAtKeyframes()
	{
		Assert.AreEqual(0.4f, Rules.SpawnRatePerSecond.Evaluate(0f), 1e-4f, "t=0 刷新率");
		Assert.AreEqual(2.5f, Rules.SpawnRatePerSecond.Evaluate(300f), 1e-4f, "t=300 刷新率");
		Assert.AreEqual(6.0f, Rules.SpawnRatePerSecond.Evaluate(900f), 1e-4f, "t=900 刷新率");

		Assert.AreEqual(12f, Rules.MaxAlive.Evaluate(0f), 1e-4f, "t=0 存活上限");
		Assert.AreEqual(55f, Rules.MaxAlive.Evaluate(300f), 1e-4f, "t=300 存活上限");
		Assert.AreEqual(140f, Rules.MaxAlive.Evaluate(900f), 1e-4f, "t=900 存活上限");

		Assert.AreEqual(1.0f, Rules.PowerMul.Evaluate(0f), 1e-4f, "t=0 强度倍率");
		Assert.AreEqual(1.6f, Rules.PowerMul.Evaluate(300f), 1e-4f, "t=300 强度倍率");
		Assert.AreEqual(3.2f, Rules.PowerMul.Evaluate(900f), 1e-4f, "t=900 强度倍率");
	}

	[TestMethod]
	public void Parse_MissingSpawnRateCurve_ThrowsFormatException()
	{
		string json = MutateShipped(root => root["curves"]!.AsObject().Remove("spawnRatePerSecond"));

		FormatException ex = Assert.ThrowsExactly<FormatException>(() => HordeRules.Parse(json));
		StringAssert.Contains(ex.Message, "spawnRatePerSecond", "异常消息必须带出缺失字段名");
	}

	[TestMethod]
	public void Validate_NonIncreasingTime_Throws()
	{
		string json = MutateShipped(root => root["curves"]!["spawnRatePerSecond"]![1]![0] = 0.0);

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void Validate_NegativeValue_Throws()
	{
		string json = MutateShipped(root => root["curves"]!["maxAlive"]![0]![1] = -1.0);

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void Validate_FirstFrameNotZero_Throws()
	{
		string json = MutateShipped(root => root["curves"]!["powerMul"]![0]![0] = 10.0);

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void Validate_RevealRadiusNotLessThanOffScreen_Throws()
	{
		string json = MutateShipped(root => root["spawn"]!["revealRadiusMeters"] = 28.0);

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void Validate_EmptyMonsters_Throws()
	{
		string json = MutateShipped(root => root["monsters"] = new JsonArray());

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void Validate_ZeroWeight_Throws()
	{
		string json = MutateShipped(root => root["monsters"]![0]!["weight"] = 0);

		HordeRules rules = HordeRules.Parse(json);
		Assert.ThrowsExactly<InvalidOperationException>(() => rules.Validate());
	}

	[TestMethod]
	public void PickMonster_WeightedSelectionIsDeterministic()
	{
		Assert.AreEqual(100, Rules.TotalWeight, "真源权重之和应为 100");
		Assert.AreEqual("goblin_grunt", Rules.PickMonster(0).CharacterId, "roll=0 必须选第一个");
		Assert.AreEqual("ogre_brute", Rules.PickMonster(99).CharacterId, "roll=TotalWeight-1 必须选最后一个");
	}

	/// <summary>从测试输出目录向上找工程根，读 <c>config/horde.json</c>。</summary>
	private static HordeRules LoadRules() => HordeRules.Parse(ReadShippedJson());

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

	private static string MutateShipped(Action<JsonObject> mutate)
	{
		string original = ReadShippedJson();
		JsonObject root = JsonNode.Parse(original)!.AsObject();
		mutate(root);
		string replaced = root.ToJsonString();
		Assert.AreNotEqual(original, replaced, "对 JSON 的修改必须生效");
		return replaced;
	}
}
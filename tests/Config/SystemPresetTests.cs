using Game.Core.Feedback;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Config;

/// <summary>
/// 系统预设解析的回归：合法值全读对；空文本 / 坏 JSON / 缺字段 / 非法值都**逐字段**回退默认值，
/// 且每一条回退都必须出现在 <see cref="SystemPresetConfig.Warnings"/> 里。
/// <para>
/// 这里的数值全部是<b>测试参数，不是产品数值</b> —— 断言的是「解析器按输入搬运」，不是「默认值应该多大」。
/// </para>
/// </summary>
[TestClass]
public sealed class SystemPresetTests
{
	private const float Delta = 1e-6f;

	[TestMethod]
	public void Parse_ValidJson_ReadsAllFields()
	{
		// 测试参数，不是产品数值。
		const string json = """
		{
			"schemaVersion": 1,
			"screenShake": {
				"referenceDamage": 30,
				"minScale": 0.4,
				"maxScale": 2.5,
				"critScale": 1.2,
				"traumaPerHit": 0.5,
				"traumaDecayPerSecond": 3.5,
				"traumaExponent": 1.5,
				"maxAmplitudeMeters": 0.2,
				"amplitudeJitter": 0.2,
				"frequencyHz": 20
			}
		}
		""";

		SystemPresetConfig config = SystemPresetConfig.Parse(json);

		Assert.AreEqual(0, config.Warnings.Count);
		Assert.AreEqual(30f, config.ScreenShake.ReferenceDamage, Delta);
		Assert.AreEqual(0.4f, config.ScreenShake.MinScale, Delta);
		Assert.AreEqual(2.5f, config.ScreenShake.MaxScale, Delta);
		Assert.AreEqual(1.2f, config.ScreenShake.CritScale, Delta);
		Assert.AreEqual(0.5f, config.ScreenShake.TraumaPerHit, Delta);
		Assert.AreEqual(3.5f, config.ScreenShake.TraumaDecayPerSecond, Delta);
		Assert.AreEqual(1.5f, config.ScreenShake.TraumaExponent, Delta);
		Assert.AreEqual(0.2f, config.ScreenShake.MaxAmplitudeMeters, Delta);
		Assert.AreEqual(0.2f, config.ScreenShake.AmplitudeJitter, Delta);
		Assert.AreEqual(20f, config.ScreenShake.FrequencyHz, Delta);
	}

	[TestMethod]
	public void Parse_EmptyText_FallsBackToDefaultsWithWarning()
	{
		SystemPresetConfig config = SystemPresetConfig.Parse(string.Empty);

		Assert.IsTrue(config.Warnings.Count > 0);
		AssertDefaults(config.ScreenShake);
	}

	[TestMethod]
	public void Parse_BadJson_FallsBackToDefaultsWithWarning()
	{
		SystemPresetConfig config = SystemPresetConfig.Parse("{ this is not json ");

		Assert.IsTrue(config.Warnings.Count > 0);
		AssertDefaults(config.ScreenShake);
	}

	[TestMethod]
	public void Parse_MissingFields_FallBackOnlyThoseFields()
	{
		// 测试参数，不是产品数值：只给两项，其余八个字段应各自回退。
		const string json = """
		{
			"screenShake": {
				"referenceDamage": 40,
				"traumaPerHit": 0.5
			}
		}
		""";

		SystemPresetConfig config = SystemPresetConfig.Parse(json);

		Assert.AreEqual(40f, config.ScreenShake.ReferenceDamage, Delta);
		Assert.AreEqual(0.5f, config.ScreenShake.TraumaPerHit, Delta);
		Assert.AreEqual(SystemPresetDefaults.MinScale, config.ScreenShake.MinScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.MaxScale, config.ScreenShake.MaxScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.CritScale, config.ScreenShake.CritScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.TraumaDecayPerSecond, config.ScreenShake.TraumaDecayPerSecond, Delta);
		Assert.AreEqual(SystemPresetDefaults.TraumaExponent, config.ScreenShake.TraumaExponent, Delta);
		Assert.AreEqual(SystemPresetDefaults.MaxAmplitudeMeters, config.ScreenShake.MaxAmplitudeMeters, Delta);
		Assert.AreEqual(SystemPresetDefaults.AmplitudeJitter, config.ScreenShake.AmplitudeJitter, Delta);
		Assert.AreEqual(SystemPresetDefaults.FrequencyHz, config.ScreenShake.FrequencyHz, Delta);
		// 缺 8 个字段 → 8 条回退说明。
		Assert.AreEqual(8, config.Warnings.Count);
	}

	[TestMethod]
	public void Parse_InvalidValues_FallBackPerFieldWithWarnings()
	{
		// 测试参数，不是产品数值：10 个字段全部非法，应各自回退、共 10 条说明。
		const string json = """
		{
			"screenShake": {
				"referenceDamage": -1,
				"minScale": -1,
				"maxScale": 0.1,
				"critScale": 0,
				"traumaPerHit": -1,
				"traumaDecayPerSecond": 0,
				"traumaExponent": 0,
				"maxAmplitudeMeters": -1,
				"amplitudeJitter": 2,
				"frequencyHz": 0
			}
		}
		""";

		SystemPresetConfig config = SystemPresetConfig.Parse(json);

		AssertDefaults(config.ScreenShake);
		// maxScale=0.1 小于 minScale 回退后的默认值 0.3，因此也判为越界。
		Assert.AreEqual(10, config.Warnings.Count);
	}

	[TestMethod]
	public void Parse_NonNumericField_FallsBackThatField()
	{
		// 测试参数，不是产品数值：字符串 "NaN" 在 JSON 里不是数值 → 只回退 frequencyHz。
		const string json = """
		{
			"screenShake": {
				"referenceDamage": 30,
				"minScale": 0.4,
				"maxScale": 2.5,
				"critScale": 1.2,
				"traumaPerHit": 0.5,
				"traumaDecayPerSecond": 3.5,
				"traumaExponent": 1.5,
				"maxAmplitudeMeters": 0.2,
				"amplitudeJitter": 0.2,
				"frequencyHz": "NaN"
			}
		}
		""";

		SystemPresetConfig config = SystemPresetConfig.Parse(json);

		Assert.AreEqual(SystemPresetDefaults.FrequencyHz, config.ScreenShake.FrequencyHz, Delta);
		Assert.AreEqual(30f, config.ScreenShake.ReferenceDamage, Delta);
		Assert.AreEqual(1, config.Warnings.Count);
	}

	[TestMethod]
	public void Parse_FrequencyZero_FallsBackToDefault()
	{
		// 测试参数，不是产品数值。
		const string json = """
		{
			"screenShake": {
				"referenceDamage": 30,
				"minScale": 0.4,
				"maxScale": 2.5,
				"critScale": 1.2,
				"traumaPerHit": 0.5,
				"traumaDecayPerSecond": 3.5,
				"traumaExponent": 1.5,
				"maxAmplitudeMeters": 0.2,
				"amplitudeJitter": 0.2,
				"frequencyHz": 0
			}
		}
		""";

		SystemPresetConfig config = SystemPresetConfig.Parse(json);

		Assert.AreEqual(SystemPresetDefaults.FrequencyHz, config.ScreenShake.FrequencyHz, Delta);
		Assert.IsTrue(config.Warnings.Count > 0);
	}

	private static void AssertDefaults(in ScreenShakePreset preset)
	{
		Assert.AreEqual(SystemPresetDefaults.ReferenceDamage, preset.ReferenceDamage, Delta);
		Assert.AreEqual(SystemPresetDefaults.MinScale, preset.MinScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.MaxScale, preset.MaxScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.CritScale, preset.CritScale, Delta);
		Assert.AreEqual(SystemPresetDefaults.TraumaPerHit, preset.TraumaPerHit, Delta);
		Assert.AreEqual(SystemPresetDefaults.TraumaDecayPerSecond, preset.TraumaDecayPerSecond, Delta);
		Assert.AreEqual(SystemPresetDefaults.TraumaExponent, preset.TraumaExponent, Delta);
		Assert.AreEqual(SystemPresetDefaults.MaxAmplitudeMeters, preset.MaxAmplitudeMeters, Delta);
		Assert.AreEqual(SystemPresetDefaults.AmplitudeJitter, preset.AmplitudeJitter, Delta);
		Assert.AreEqual(SystemPresetDefaults.FrequencyHz, preset.FrequencyHz, Delta);
	}
}
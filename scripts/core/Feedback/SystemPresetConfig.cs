using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Game.Core.Feedback;

// ─────────────────────────────────────────────────────────────────────────────
// system_presets.json（系统预设）的解析器。
//
// 为什么**软失败**：这些是通用表现参数（震屏、闪屏一类），不是玩法数值。策划在局外手改时
// 一个手误（少个逗号、把 0.05 写成 "0.05"）不应该让游戏起不来 —— 应该照常跑、用兜底值，
// 同时在日志里说清楚哪一项退回了默认。
//
// 但「软失败」不等于「静默失败」：每一条回退都会写进 <see cref="SystemPresetConfig.Warnings"/>，
// 由宿主层一次性打出来。要能被看见，才配叫软失败。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// 屏幕上表现的**兜底默认值**：唯一真源。JSON 里没写、写坏或越界时，逐字段回到这里。
/// <para>
/// 数值刻意与 <c>config/system_presets.json</c> 保持一致 —— 前者是运行时兜底，后者是策划可调的真源。
/// 它们都是表现参数，不参与任何玩法结算。
/// </para>
/// </summary>
public static class SystemPresetDefaults
{
	/// <summary>震屏基准伤害（与伤害飘字同口径）。</summary>
	public const float ReferenceDamage = 20f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>震屏幅度档位下限。</summary>
	public const float MinScale = 0.3f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>震屏幅度档位上限。</summary>
	public const float MaxScale = 3.0f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>暴击在档位基础上的叠乘系数。</summary>
	public const float CritScale = 1.4f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>基准伤害档位 1.0 的命中累积多少 trauma。</summary>
	public const float TraumaPerHit = 0.38f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>每秒衰减的 trauma 量（1.0 约等于 0.25 秒清空）。</summary>
	public const float TraumaDecayPerSecond = 4.0f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>trauma → 幅度的指数（&gt; 1 让轻击更轻、重击更重）。</summary>
	public const float TraumaExponent = 2.0f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>震动幅度的绝对上限（米）。</summary>
	public const float MaxAmplitudeMeters = 0.15f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>每次触发在幅度上的随机抖动比例（0..1，0.25 = ±25%）。</summary>
	public const float AmplitudeJitter = 0.25f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）

	/// <summary>噪声基频（Hz）。</summary>
	public const float FrequencyHz = 8.5f; // arch-ok: 表现参数默认值（纯表现，不参与玩法结算）
}

/// <summary>
/// 屏幕震动的**一组预设**（10 个字段；由 JSON 的 <c>screenShake</c> 段读入）。
/// <para>零 Godot 依赖：可在无引擎进程里直接断言解析结果。</para>
/// </summary>
public readonly record struct ScreenShakePreset(
	float ReferenceDamage,
	float MinScale,
	float MaxScale,
	float CritScale,
	float TraumaPerHit,
	float TraumaDecayPerSecond,
	float TraumaExponent,
	float MaxAmplitudeMeters,
	float AmplitudeJitter,
	float FrequencyHz)
{
	/// <summary>全部字段取兜底默认值（等价于「文件缺失 / 整段写坏」）。</summary>
	public static ScreenShakePreset Default => new(
		SystemPresetDefaults.ReferenceDamage,
		SystemPresetDefaults.MinScale,
		SystemPresetDefaults.MaxScale,
		SystemPresetDefaults.CritScale,
		SystemPresetDefaults.TraumaPerHit,
		SystemPresetDefaults.TraumaDecayPerSecond,
		SystemPresetDefaults.TraumaExponent,
		SystemPresetDefaults.MaxAmplitudeMeters,
		SystemPresetDefaults.AmplitudeJitter,
		SystemPresetDefaults.FrequencyHz);
}

/// <summary>
/// <c>config/system_presets.json</c> 的解析产物：一组预设 + 解析过程中产生的**每一条回退说明**。
/// </summary>
public sealed class SystemPresetConfig
{
	private const int SchemaVersionCurrent = 1; // arch-ok: 结构性常量（配置 schema 版本）

	private SystemPresetConfig(ScreenShakePreset screenShake, IReadOnlyList<string> warnings)
	{
		ScreenShake = screenShake;
		Warnings = warnings;
	}

	/// <summary>屏幕震动预设。</summary>
	public ScreenShakePreset ScreenShake { get; }

	/// <summary>解析期的回退说明（空 = 全部字段都读到了合法值）。</summary>
	public IReadOnlyList<string> Warnings { get; }

	/// <summary>
	/// 解析 JSON 文本；**永不抛异常**（失败逐字段退回 <see cref="ScreenShakePreset.Default"/>）。
	/// </summary>
	/// <param name="json">JSON 文本；空 / 坏语法都会退化成默认值 + 告警。</param>
	public static SystemPresetConfig Parse(string json)
	{
		var warnings = new List<string>();

		if (string.IsNullOrWhiteSpace(json))
		{
			warnings.Add("system_presets 内容为空，全部使用默认值。");
			return new SystemPresetConfig(ScreenShakePreset.Default, warnings);
		}

		JsonDocument doc;
		try
		{
			doc = JsonDocument.Parse(json, new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip,
			});
		}
		catch (JsonException ex)
		{
			warnings.Add("system_presets JSON 语法错误：" + ex.Message);
			return new SystemPresetConfig(ScreenShakePreset.Default, warnings);
		}

		using (doc)
		{
			JsonElement root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				warnings.Add("system_presets 根节点不是对象，全部使用默认值。");
				return new SystemPresetConfig(ScreenShakePreset.Default, warnings);
			}

			// schemaVersion 只做提示：读到别的版本仍按当前字段集解析（多出来的字段被忽略）。
			if (root.TryGetProperty("schemaVersion", out JsonElement versionElement)
				&& (versionElement.ValueKind != JsonValueKind.Number
					|| !versionElement.TryGetInt32(out int version)
					|| version != SchemaVersionCurrent))
			{
				warnings.Add("system_presets schemaVersion 不是 "
					+ SchemaVersionCurrent.ToString(CultureInfo.InvariantCulture)
					+ "，继续按当前字段集解析。");
			}

			if (!root.TryGetProperty("screenShake", out JsonElement shakeElement)
				|| shakeElement.ValueKind != JsonValueKind.Object)
			{
				warnings.Add("system_presets 缺少 screenShake 对象，屏幕震动全部使用默认值。");
				return new SystemPresetConfig(ScreenShakePreset.Default, warnings);
			}

			// 逐字段：缺失 / 类型不对 / 非有限 / 越界 → 只回退该字段，并各记一条说明。
			float referenceDamage = ReadValidated(
				shakeElement, "referenceDamage", SystemPresetDefaults.ReferenceDamage, warnings,
				static v => v > 0f, "> 0");
			float minScale = ReadValidated(
				shakeElement, "minScale", SystemPresetDefaults.MinScale, warnings,
				static v => v >= 0f, ">= 0");
			float maxScale = ReadValidated(
				shakeElement, "maxScale", SystemPresetDefaults.MaxScale, warnings,
				v => v >= minScale, ">= minScale");
			float critScale = ReadValidated(
				shakeElement, "critScale", SystemPresetDefaults.CritScale, warnings,
				static v => v > 0f, "> 0");
			float traumaPerHit = ReadValidated(
				shakeElement, "traumaPerHit", SystemPresetDefaults.TraumaPerHit, warnings,
				static v => v >= 0f, ">= 0");
			float traumaDecayPerSecond = ReadValidated(
				shakeElement, "traumaDecayPerSecond", SystemPresetDefaults.TraumaDecayPerSecond, warnings,
				static v => v > 0f, "> 0");
			float traumaExponent = ReadValidated(
				shakeElement, "traumaExponent", SystemPresetDefaults.TraumaExponent, warnings,
				static v => v > 0f, "> 0");
			float maxAmplitudeMeters = ReadValidated(
				shakeElement, "maxAmplitudeMeters", SystemPresetDefaults.MaxAmplitudeMeters, warnings,
				static v => v >= 0f, ">= 0");
			float amplitudeJitter = ReadValidated(
				shakeElement, "amplitudeJitter", SystemPresetDefaults.AmplitudeJitter, warnings,
				static v => v >= 0f && v <= 1f, "0..1");
			float frequencyHz = ReadValidated(
				shakeElement, "frequencyHz", SystemPresetDefaults.FrequencyHz, warnings,
				static v => v > 0f, "> 0");

			var preset = new ScreenShakePreset(
				referenceDamage, minScale, maxScale, critScale,
				traumaPerHit, traumaDecayPerSecond, traumaExponent,
				maxAmplitudeMeters, amplitudeJitter, frequencyHz);
			return new SystemPresetConfig(preset, warnings);
		}
	}

	/// <summary>
	/// 读一个浮点字段并校验；任何不合格都退回 <paramref name="fallback"/> 并记一条说明。
	/// </summary>
	private static float ReadValidated(
		JsonElement obj,
		string name,
		float fallback,
		List<string> warnings,
		Func<float, bool> isValid,
		string expected)
	{
		if (!obj.TryGetProperty(name, out JsonElement element))
		{
			warnings.Add("screenShake 缺少 " + name + "，已用默认值 " + Format(fallback) + "。");
			return fallback;
		}
		if (element.ValueKind != JsonValueKind.Number
			|| !element.TryGetSingle(out float raw)
			|| !float.IsFinite(raw))
		{
			warnings.Add("screenShake." + name + " 不是有限数值，已用默认值 " + Format(fallback) + "。");
			return fallback;
		}
		if (!isValid(raw))
		{
			warnings.Add("screenShake." + name + "=" + Format(raw) + " 越界（应 "
				+ expected + "），已用默认值 " + Format(fallback) + "。");
			return fallback;
		}
		return raw;
	}

	private static string Format(float value)
		=> value.ToString("0.###", CultureInfo.InvariantCulture);
}
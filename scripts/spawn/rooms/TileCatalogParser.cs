using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Game.Spawn.Rooms;

// ─────────────────────────────────────────────────────────────────────────────
// tile_catalog.json 的解析器。
//
// 关键取舍：**解析失败绝不抛异常**，而是退化成「空表 + 告警」。
// 理由：这张表是策划在局外手改的（用户明确说「样式是在局外调整，然后重新运行查看」），
// 一个手误（拼错枚举名、少个逗号）不该让整个游戏起不来 —— 应该让场景照常跑起来、白盒兜底、
// 同时在日志里把原因说清楚。这与 config/decor_catalog.json 的「找不到就用空目录」是同一套策略。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>把 <c>tile_catalog.json</c> 的文本解析成 <see cref="TileCatalog"/>。</summary>
public static class TileCatalogParser
{
	/// <summary>解析 JSON 文本；永不抛异常（失败返回空表 + 告警）。</summary>
	/// <param name="json">JSON 文本。</param>
	/// <returns>解析产物；<see cref="TileCatalog.Rules"/> 可能为空。</returns>
	public static TileCatalog Parse(string json)
	{
		var warnings = new List<string>();

		if (string.IsNullOrWhiteSpace(json))
		{
			warnings.Add("tile_catalog 内容为空。");
			return new TileCatalog { Warnings = warnings };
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
			warnings.Add("tile_catalog JSON 语法错误：" + ex.Message);
			return new TileCatalog { Warnings = warnings };
		}

		using (doc)
		{
			JsonElement root = doc.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				warnings.Add("tile_catalog 根节点不是对象。");
				return new TileCatalog { Warnings = warnings };
			}

			int schemaVersion = ReadInt(root, "schemaVersion", 0);
			if (schemaVersion != TileCatalog.SchemaVersionCurrent)
			{
				warnings.Add("tile_catalog schemaVersion="
					+ schemaVersion.ToString(CultureInfo.InvariantCulture)
					+ "，本程序支持 "
					+ TileCatalog.SchemaVersionCurrent.ToString(CultureInfo.InvariantCulture) + "。");
			}

			var defaults = new TileCatalog();
			float metersPerCell = ReadFloat(root, "metersPerCell", defaults.MetersPerCell);
			float humanHeight = ReadFloat(root, "humanHeightMeters", defaults.HumanHeightMeters);

			ValidateScale(metersPerCell, humanHeight, warnings);

			var rules = new List<TileRule>();
			if (root.TryGetProperty("rules", out JsonElement rulesElement) && rulesElement.ValueKind == JsonValueKind.Array)
			{
				int index = 0;
				foreach (JsonElement item in rulesElement.EnumerateArray())
				{
					TileRule? rule = ParseRule(item, index, warnings);
					if (rule is not null)
					{
						rules.Add(rule);
					}
					index++;
				}
			}
			else
			{
				warnings.Add("tile_catalog 缺少 rules 数组。");
			}

			// 物件视觉规则（可选）：缺省不告警，物件走 PropStyleDefaults 兜底。
			var propRules = new List<PropRule>();
			if (root.TryGetProperty("propRules", out JsonElement propRulesElement) && propRulesElement.ValueKind == JsonValueKind.Array)
			{
				int propIndex = 0;
				foreach (JsonElement item in propRulesElement.EnumerateArray())
				{
					PropRule? propRule = ParsePropRule(item, propIndex, warnings);
					if (propRule is not null)
					{
						propRules.Add(propRule);
					}
					propIndex++;
				}
			}

			return new TileCatalog
			{
				MetersPerCell = metersPerCell,
				HumanHeightMeters = humanHeight,
				Rules = rules,
				PropRules = propRules,
				Warnings = warnings,
			};
		}
	}

	private static void ValidateScale(float metersPerCell, float humanHeight, List<string> warnings)
	{
		if (!(metersPerCell > 0f))
		{
			warnings.Add("metersPerCell 必须 > 0，当前 "
				+ metersPerCell.ToString(CultureInfo.InvariantCulture) + "。");
		}
		if (!(humanHeight > 0f))
		{
			warnings.Add("humanHeightMeters 必须 > 0，当前 "
				+ humanHeight.ToString(CultureInfo.InvariantCulture) + "。");
		}
		if (!(metersPerCell > 0f) || !(humanHeight > 0f))
		{
			return;
		}

		// 无量纲指标落区间检查：这是「视觉是否和谐」的唯一可自动判定的口子。
		float ratio = metersPerCell / humanHeight;
		if (ratio < TileScaleBands.MinReasonable || ratio > TileScaleBands.MaxReasonable)
		{
			warnings.Add("一格 ≈ "
				+ ratio.ToString("0.0", CultureInfo.InvariantCulture)
				+ " 个人高，超出常用区间 ["
				+ TileScaleBands.MinReasonable.ToString("0.0", CultureInfo.InvariantCulture) + ", "
				+ TileScaleBands.MaxReasonable.ToString("0.0", CultureInfo.InvariantCulture)
				+ "]，地砖可能看不出是地砖。");
		}
	}

	private static TileRule? ParseRule(JsonElement item, int index, List<string> warnings)
	{
		if (item.ValueKind != JsonValueKind.Object)
		{
			warnings.Add("rules[" + index.ToString(CultureInfo.InvariantCulture) + "] 不是对象，已跳过。");
			return null;
		}

		string kindName = ReadString(item, "cellKind", string.Empty);
		if (!Enum.TryParse(kindName, ignoreCase: true, out DungeonCellKind kind))
		{
			warnings.Add("rules[" + index.ToString(CultureInfo.InvariantCulture)
				+ "] 未知 cellKind=\"" + kindName + "\"（可用："
				+ string.Join("/", Enum.GetNames(typeof(DungeonCellKind))) + "），已跳过。");
			return null;
		}

		RoomCategory[] categories = ParseCategories(item, "rules["
			+ index.ToString(CultureInfo.InvariantCulture) + "]", warnings);

		TileModelEntry[] models = ParseModels(item, index, warnings, "rules["
			+ index.ToString(CultureInfo.InvariantCulture) + "]",
			TileStyleDefaults.RgbaFor(kind),
			TileStyleDefaults.HeightRatioFor(kind),
			TileStyleDefaults.SunkenFor(kind));
		if (models.Length == 0)
		{
			warnings.Add("rules[" + index.ToString(CultureInfo.InvariantCulture)
				+ "]（" + kindName + "）没有 models，已跳过。");
			return null;
		}

		(float scaleMin, float scaleMax) = ReadScaleRange(item);
		if (scaleMin > scaleMax)
		{
			warnings.Add("rules[" + index.ToString(CultureInfo.InvariantCulture)
				+ "] scaleRange 上下限颠倒，已交换。");
			(scaleMin, scaleMax) = (scaleMax, scaleMin);
		}

		return new TileRule
		{
			CellKind = kind,
			RoomCategories = categories,
			Weight = ReadInt(item, "weight", 1),
			Models = models,
			ScaleMin = scaleMin,
			ScaleMax = scaleMax,
			Rotation = ParseRotation(ReadString(item, "rotationY", "free"), index, warnings),
		};
	}

	private static PropRule? ParsePropRule(JsonElement item, int index, List<string> warnings)
	{
		string ownerLabel = "propRules[" + index.ToString(CultureInfo.InvariantCulture) + "]";
		if (item.ValueKind != JsonValueKind.Object)
		{
			warnings.Add(ownerLabel + " 不是对象，已跳过。");
			return null;
		}

		string kindName = ReadString(item, "propKind", string.Empty);
		if (!Enum.TryParse(kindName, ignoreCase: true, out DungeonPropKind kind))
		{
			warnings.Add(ownerLabel + " 未知 propKind=\"" + kindName + "\"（可用："
				+ string.Join("/", Enum.GetNames(typeof(DungeonPropKind))) + "），已跳过。");
			return null;
		}

		RoomCategory[] categories = ParseCategories(item, ownerLabel, warnings);

		TileModelEntry[] models = ParseModels(item, index, warnings, ownerLabel,
			PropStyleDefaults.RgbaFor(kind),
			PropStyleDefaults.HeightRatioFor(kind),
			PropStyleDefaults.SunkenFor(kind));
		if (models.Length == 0)
		{
			warnings.Add(ownerLabel + "（" + kindName + "）没有 models，已跳过。");
			return null;
		}

		return new PropRule
		{
			Kind = kind,
			Variant = ReadInt(item, "variant", -1),
			RoomCategories = categories,
			Weight = ReadInt(item, "weight", 1),
			Models = models,
		};
	}

	private static RoomCategory[] ParseCategories(JsonElement item, string ownerLabel, List<string> warnings)
	{
		if (!item.TryGetProperty("roomCategories", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<RoomCategory>();
		}

		var list = new List<RoomCategory>();
		foreach (JsonElement c in arr.EnumerateArray())
		{
			string name = c.GetString() ?? string.Empty;
			if (Enum.TryParse(name, ignoreCase: true, out RoomCategory category))
			{
				list.Add(category);
			}
			else
			{
				warnings.Add(ownerLabel + " 未知房型 \"" + name + "\"，已忽略该项。");
			}
		}
		return list.ToArray();
	}

	/// <summary>
	/// 解析一个 <c>models</c> 数组，缺省 / 空数组都返回空数组（由调用方决定是否跳过）。
	/// <para>颜色 / 高度 / 下沉缺省时按调用方传入的兜底值补齐（地块走 TileStyleDefaults，物件走 PropStyleDefaults）。</para>
	/// </summary>
	private static TileModelEntry[] ParseModels(
		JsonElement item,
		int index,
		List<string> warnings,
		string ownerLabel,
		uint fallbackColor,
		float fallbackHeight,
		bool fallbackSunken)
	{
		var models = new List<TileModelEntry>();
		if (item.TryGetProperty("models", out JsonElement modelsElement) && modelsElement.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement m in modelsElement.EnumerateArray())
			{
				if (m.ValueKind == JsonValueKind.Object)
				{
					models.Add(new TileModelEntry
					{
						Path = ReadString(m, "path", string.Empty),
						Weight = ReadInt(m, "weight", 1),
						Scale = ReadFloat(m, "scale", 1f),
						ColorRgba = ParseColor(m, fallbackColor, ownerLabel, warnings),
						HeightRatio = ReadFloat(m, "height", fallbackHeight),
						Sunken = ReadBool(m, "sunken", fallbackSunken),
					});
				}
			}
		}
		return models.ToArray();
	}

	private static TileRotationMode ParseRotation(string text, int index, List<string> warnings)
	{
		if (string.IsNullOrEmpty(text) || string.Equals(text, "free", StringComparison.OrdinalIgnoreCase))
		{
			return TileRotationMode.Free;
		}
		if (string.Equals(text, "none", StringComparison.OrdinalIgnoreCase))
		{
			return TileRotationMode.None;
		}
		if (string.Equals(text, "step90", StringComparison.OrdinalIgnoreCase))
		{
			return TileRotationMode.Step90;
		}
		warnings.Add("rules[" + index.ToString(CultureInfo.InvariantCulture)
			+ "] 未知 rotationY=\"" + text + "\"（可用 none/step90/free），已按 free 处理。");
		return TileRotationMode.Free;
	}

	private static (float Min, float Max) ReadScaleRange(JsonElement item)
	{
		if (item.TryGetProperty("scaleRange", out JsonElement arr)
			&& arr.ValueKind == JsonValueKind.Array
			&& arr.GetArrayLength() >= 2)
		{
			return (arr[0].GetSingle(), arr[1].GetSingle());
		}
		return (1f, 1f);
	}

	/// <summary>
	/// 读一个模型条目的白盒颜色；没写或写坏都退回调用方给的兜底色，**绝不抛异常**。
	/// <para>接受 <c>#RRGGBB</c> / <c>#RRGGBBAA</c> / 不带 <c>#</c> 三种写法；6 位时 alpha 补 FF。</para>
	/// </summary>
	private static uint ParseColor(JsonElement model, uint fallback, string ownerLabel, List<string> warnings)
	{
		if (!model.TryGetProperty("color", out JsonElement element) || element.ValueKind == JsonValueKind.Null)
		{
			return fallback;
		}

		string raw = element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : string.Empty;
		string hex = raw.StartsWith("#", StringComparison.Ordinal) ? raw.Substring(1) : raw;
		if (hex.Length == 6)
		{
			hex += "FF";
		}
		if (hex.Length == 8
			&& uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
		{
			return rgba;
		}

		warnings.Add(ownerLabel + " color=\"" + raw + "\" 不是合法十六进制颜色，已用默认色。");
		return fallback;
	}

	private static bool ReadBool(JsonElement e, string name, bool fallback)
		=> e.TryGetProperty(name, out JsonElement v)
			&& (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
			? v.GetBoolean()
			: fallback;

	private static string ReadString(JsonElement e, string name, string fallback)
		=> e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
			? v.GetString() ?? fallback
			: fallback;

	private static int ReadInt(JsonElement e, string name, int fallback)
		=> e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int r)
			? r
			: fallback;

	private static float ReadFloat(JsonElement e, string name, float fallback)
		=> e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out float r)
			? r
			: fallback;
}

/// <summary>
/// 「一格几个人高」的常用区间。
/// <para>
/// 依据：俯视角射击（吸血鬼幸存者 / 土豆兄弟一类）里，玩家视野需要同时容纳若干格地砖才算"场地"，
/// 而人物不能小到看不清；2.0~3.5 是这个品类的事实区间。2026-12-08 用户把下限下调到 1.0（一格≈一个人高），当前真表 ratio=1.0 属有意为之。超出即告警，但不阻止运行——
/// 它只是提示，不是硬约束。
/// </para>
/// </summary>
public static class TileScaleBands
{
	/// <summary>区间下限。</summary>
	public const float MinReasonable = 1f; // arch-ok: 视觉区间判据（无量纲），非玩法数值

	/// <summary>区间上限。</summary>
	public const float MaxReasonable = 3.5f; // arch-ok: 视觉区间判据（无量纲），非玩法数值
}

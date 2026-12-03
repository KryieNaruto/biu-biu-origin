using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Game.Core;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// <b>progression 内容源的运行期唯一入口</b>：从 <c>data/generated/progression.json</c> 读出
/// 词条（Affixes）+ 可选奖励（Options：遗物 / 升级 / 装备）两张只读表。
/// <para>
/// <b>Affixes 是本项目唯一的词条表</b>：<c>ActionKind=ModifyStat</c> 的被动属性增量进入本类的
/// <see cref="Affixes"/> 字典；其余 <c>ActionKind</c>（行为词条）在此被跳过，由 <c>ContentBinder</c> →
/// <c>AffixTriggerSystem</c> 消费。<see cref="Relics"/> / <see cref="LevelUps"/> / <see cref="Equipments"/>
/// 只能引用被动词条，引用行为词条即抛中文异常。
/// </para>
/// <para>
/// <b>唯一来源 = <c>data/generated/progression.json</c></b>（由 <c>data/excel/progression.xlsx</c>
/// 经 <c>tools/data_pipeline/gen_content_json.py</c> 派生）。运行期不读 <c>.xlsx</c>，
/// 也不持有任何内置副本 —— 数据只有一条链：xlsx → 生成物 → 本类。
/// </para>
/// <para>
/// <b>为什么不复用 <see cref="GeneratedContentSet"/></b>：它的 <c>KnownDocuments</c> 只登记
/// characters / combat；progression 是本任务新增的第三份生成物，且本类只需要两张表的强类型投影，
/// 不需要 <c>ContentSet</c> 那套绑定。JSON 形状（四行表头反射出的 <c>sheets[表名].rows</c>）
/// 与其它生成物完全一致。
/// </para>
/// <para>
/// <b>失败怎么办</b>：文件缺失 / 版本不符 / 缺表 / 缺列 / 词条外键断链一律抛
/// <see cref="ContentLoadException"/>，消息带绝对路径、表名、行号与具体 Id。
/// 绝不返回空表假装「内容还没做」。
/// </para>
/// </summary>
public sealed class ProgressionContentTable
{
	/// <summary>生成物文件名主干（<c>progression.json</c>）。</summary>
	private const string DocumentName = "progression";

	/// <summary>progression.xlsx 的 <c>_Meta.SchemaVersion</c>（表结构版本；T196 起为 4）。</summary>
	private const int ExpectedSchemaVersion = 4;

	private readonly Dictionary<string, AffixContent> _affixes;
	private readonly Dictionary<string, RelicContent> _relics;
	private readonly Dictionary<string, LevelUpContent> _levelUps;
	private readonly Dictionary<string, EquipmentContent> _equipments;

	private ProgressionContentTable(
		Dictionary<string, AffixContent> affixes,
		Dictionary<string, RelicContent> relics,
		Dictionary<string, LevelUpContent> levelUps,
		Dictionary<string, EquipmentContent> equipments)
	{
		_affixes = affixes;
		_relics = relics;
		_levelUps = levelUps;
		_equipments = equipments;
	}

	/// <summary>词条表：<c>AffixId → (StatId, Value)</c>；只含 <c>ModifyStat</c> 被动词条（行为词条被跳过）。</summary>
	public IReadOnlyDictionary<string, AffixContent> Affixes => _affixes;

	/// <summary>遗物表：<c>RelicId → AffixId[]</c>。</summary>
	public IReadOnlyDictionary<string, RelicContent> Relics => _relics;

	/// <summary>升级奖励表：<c>LevelUpId → (AffixId[], Weight)</c>。</summary>
	public IReadOnlyDictionary<string, LevelUpContent> LevelUps => _levelUps;

	/// <summary>装备表：<c>EquipmentId → (WeaponId, AffixId[])</c>。</summary>
	public IReadOnlyDictionary<string, EquipmentContent> Equipments => _equipments;

	/// <summary>按 Id 取词条；未知 Id 返回 <c>false</c>（不是异常）。</summary>
	public bool TryGetAffix(string id, out AffixContent affix) => _affixes.TryGetValue(id, out affix!);

	/// <summary>按 Id 取遗物；未知 Id 返回 <c>false</c>（不是异常）。</summary>
	public bool TryGetRelic(string id, out RelicContent relic) => _relics.TryGetValue(id, out relic!);

	/// <summary>按 Id 取升级奖励；未知 Id 返回 <c>false</c>（不是异常）。</summary>
	public bool TryGetLevelUp(string id, out LevelUpContent levelUp) => _levelUps.TryGetValue(id, out levelUp!);

	/// <summary>按 Id 取装备；未知 Id 返回 <c>false</c>（不是异常）。</summary>
	public bool TryGetEquipment(string id, out EquipmentContent equipment) => _equipments.TryGetValue(id, out equipment!);

	/// <summary>
	/// 构建运行期内容源（**唯一创建点**）：从默认生成物目录
	/// <c>&lt;仓库根&gt;/data/generated/progression.json</c> 加载。
	/// </summary>
	public static ProgressionContentTable Build()
	{
		return Build(Path.Combine(GeneratedContentSet.DefaultDirectory(), DocumentName + ".json"));
	}

	/// <summary>
	/// 从指定生成物文件构建（测试与宿主可以显式指定路径，避免依赖 CWD / 默认目录）。
	/// </summary>
	public static ProgressionContentTable Build(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			throw new ContentLoadException("progression 生成物路径为空：必须给出 progression.json 的路径。");
		}

		if (!File.Exists(path))
		{
			throw new ContentLoadException(string.Concat(
				"找不到 progression 生成物文件：", path, "\n",
				"  → 生成物由 data/excel/progression.xlsx 派生，缺失说明还没跑生成器：\n",
				"    & $py -B tools\\data_pipeline\\gen_progression_xlsx.py\n",
				"    & $py -B tools\\data_pipeline\\gen_content_json.py"));
		}

		JsonDocument document;
		try
		{
			document = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions
			{
				CommentHandling = JsonCommentHandling.Disallow,
				AllowTrailingCommas = false,
				MaxDepth = 64,
			});
		}
		catch (JsonException error)
		{
			throw new ContentLoadException(string.Concat("progression 生成物不是合法 JSON：", path, "\n  ", error.Message), error);
		}

		using (document)
		{
			JsonElement root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				throw new ContentLoadException(string.Concat("progression 生成物根节点必须是对象：", path));
			}

			int schemaVersion = RequireInt(root, GeneratedContentSchema.SchemaVersionProperty, path);
			if (schemaVersion != ExpectedSchemaVersion)
			{
				throw new ContentLoadException(string.Concat(
					"progression 表结构版本不匹配：", path, "\n",
					"  生成物 schemaVersion=", schemaVersion.ToString(CultureInfo.InvariantCulture),
					"，本运行期支持 ", ExpectedSchemaVersion.ToString(CultureInfo.InvariantCulture), "。\n",
					"  → 表结构变了但本类还没跟上，禁止静默降级。"));
			}

			int formatVersion = RequireInt(root, GeneratedContentSchema.FormatVersionProperty, path);
			if (formatVersion != GeneratedContentSchema.GeneratorFormatVersion)
			{
				throw new ContentLoadException(string.Concat(
					"progression 生成物格式版本不匹配：", path, "\n",
					"  生成物 formatVersion=", formatVersion.ToString(CultureInfo.InvariantCulture),
					"，本运行期支持 ", GeneratedContentSchema.GeneratorFormatVersion.ToString(CultureInfo.InvariantCulture), "。\n",
					"  → 请重跑 gen_content_json.py，并确认两侧的 JSON 形状一致。"));
			}

			if (!root.TryGetProperty(GeneratedContentSchema.SheetsProperty, out JsonElement sheets)
				|| sheets.ValueKind != JsonValueKind.Object)
			{
				throw new ContentLoadException(string.Concat(
					"progression 生成物缺少 `sheets` 对象：", path));
			}

			Dictionary<string, AffixContent> affixes = ParseAffixes(
				RequireRows(sheets, "Affixes", path), path, out HashSet<string> behaviorAffixIds);
			ParseOptions(
				RequireRows(sheets, "Options", path), path, affixes, behaviorAffixIds,
				out Dictionary<string, RelicContent> relics,
				out Dictionary<string, LevelUpContent> levelUps,
				out Dictionary<string, EquipmentContent> equipments);
			return new ProgressionContentTable(affixes, relics, levelUps, equipments);
		}
	}

	private static Dictionary<string, AffixContent> ParseAffixes(
		JsonElement rows, string path, out HashSet<string> behaviorAffixIds)
	{
		var result = new Dictionary<string, AffixContent>(StringComparer.Ordinal);
		var seen = new HashSet<string>(StringComparer.Ordinal);
		behaviorAffixIds = new HashSet<string>(StringComparer.Ordinal);
		int index = 0;
		foreach (JsonElement row in rows.EnumerateArray())
		{
			index++;
			string context = RowContext(path, "Affixes", index);
			string id = RequireText(row, "AffixId", context);
			if (id.Length == 0)
			{
				throw new ContentLoadException(string.Concat(context, " 的「AffixId」为空。"));
			}
			if (!seen.Add(id))
			{
				throw new ContentLoadException(string.Concat(context, " 的「AffixId」重复：", id, "。"));
			}

			string actionText = RequireText(row, "ActionKind", context);
			if (!Enum.TryParse(actionText, ignoreCase: false, out AffixAction action)
				|| !string.Equals(Enum.GetName(typeof(AffixAction), action), actionText, StringComparison.Ordinal))
			{
				throw new ContentLoadException(string.Concat(
					context, " 的「ActionKind」取值「", actionText, "」不是 AffixAction 成员。"));
			}

			string triggerText = RequireText(row, "Trigger", context);
			if (!Enum.TryParse(triggerText, ignoreCase: false, out AffixTrigger trigger)
				|| !string.Equals(Enum.GetName(typeof(AffixTrigger), trigger), triggerText, StringComparison.Ordinal))
			{
				throw new ContentLoadException(string.Concat(
					context, " 的「Trigger」取值「", triggerText, "」不是 AffixTrigger 成员。"));
			}

			if (action != AffixAction.ModifyStat)
			{
				if (trigger == AffixTrigger.Passive)
				{
					throw new ContentLoadException(string.Concat(
						context, " 是行为词条（ActionKind=", actionText, "），Trigger 不能是 Passive。"));
				}
				// 行为词条的字段由 ContentBinder / AffixTriggerSystem 消费；数值折叠不碰它。
				behaviorAffixIds.Add(id);
				continue;
			}

			if (trigger != AffixTrigger.Passive)
			{
				throw new ContentLoadException(string.Concat(
					context, " 是 ModifyStat 词条，Trigger 必须是 Passive，实际「", triggerText, "」。"));
			}

			string statText = RequireText(row, "StatId", context);
			if (!Enum.TryParse(statText, ignoreCase: false, out StatId statId)
				|| statId == StatId.None
				|| !string.Equals(Enum.GetName(typeof(StatId), statId), statText, StringComparison.Ordinal))
			{
				throw new ContentLoadException(string.Concat(
					context, " 的「StatId」取值「", statText, "」不是可配置的 StatId 成员",
					"（None 是哨兵，不能写进表；必须是 StatId 枚举里的名字）。"));
			}

			float value = RequireFloat(row, "Value", context);
			bool amplifiesDamage = OptionalBool(row, "AmplifiesDamage");
			result.Add(id, new AffixContent(id, statId, value, amplifiesDamage));
		}
		return result;
	}

	/// <summary>
	/// 解析 <c>Options</c> 表：一张表按 <c>Type</c> 分派到三份强类型字典。
	/// <para>Type 取值域 = <see cref="OptionType"/>：<c>Relic</c> / <c>LevelUp</c> / <c>Equipment</c>。
	/// 未知 Type 一律抛中文异常（带行号与值），绝不静默丢弃。</para>
	/// </summary>
	private static void ParseOptions(
		JsonElement rows, string path,
		IReadOnlyDictionary<string, AffixContent> affixes,
		IReadOnlySet<string> behaviorAffixIds,
		out Dictionary<string, RelicContent> relics,
		out Dictionary<string, LevelUpContent> levelUps,
		out Dictionary<string, EquipmentContent> equipments)
	{
		relics = new Dictionary<string, RelicContent>(StringComparer.Ordinal);
		levelUps = new Dictionary<string, LevelUpContent>(StringComparer.Ordinal);
		equipments = new Dictionary<string, EquipmentContent>(StringComparer.Ordinal);

		var seen = new HashSet<string>(StringComparer.Ordinal);
		int index = 0;
		foreach (JsonElement row in rows.EnumerateArray())
		{
			index++;
			string context = RowContext(path, "Options", index);
			string id = RequireId(row, context);
			if (!seen.Add(id))
			{
				throw new ContentLoadException(string.Concat(context, " 的「Id」重复：", id, "。"));
			}

			OptionType type = RequireOptionType(row, context);
			Rarity rarity = OptionalRarity(row, context);
			string[] affixIds = RequireAffixIds(row, context, affixes, behaviorAffixIds);

			switch (type)
			{
				case OptionType.Relic:
					relics.Add(id, new RelicContent(id, affixIds, rarity));
					break;

				case OptionType.LevelUp:
				{
					float weight = RequireFloat(row, "Weight", context);
					levelUps.Add(id, new LevelUpContent(id, affixIds, weight, rarity));
					break;
				}

				case OptionType.Equipment:
				{
					string grantWeaponId = RequireText(row, "GrantWeaponId", context).Trim();
					if (grantWeaponId.Length == 0)
					{
						throw new ContentLoadException(string.Concat(
							context, " 的「GrantWeaponId」为空：Type=", OptionType.Equipment, " 必须绑定一把真实武器。"));
					}
					equipments.Add(id, new EquipmentContent(id, grantWeaponId, affixIds, rarity));
					break;
				}

				default:
					throw new ContentLoadException(string.Concat(
						context, " 的「Type」不是已知的可选奖励类型（合法值：",
						string.Join(" / ", Enum.GetNames(typeof(OptionType))), "）。"));
			}
		}
	}

	private static string RequireId(JsonElement row, string context)
	{
		string id = RequireText(row, "Id", context);
		if (id.Length == 0)
		{
			throw new ContentLoadException(string.Concat(context, " 的「Id」为空。"));
		}
		return id;
	}

	/// <summary>
	/// 读取 <c>Affixes</c> 列。**空是合法值**（装备可以不带任何词条）：列缺失、JSON null、
	/// 空串、全空白一律视为空数组；只有非空内容才逐项闭合到 <c>Affixes.AffixId</c>。
	/// </summary>
	private static string[] RequireAffixIds(
		JsonElement row, string context,
		IReadOnlyDictionary<string, AffixContent> affixes,
		IReadOnlySet<string> behaviorAffixIds)
	{
		if (row.ValueKind != JsonValueKind.Object)
		{
			throw new ContentLoadException(string.Concat(context, " 必须是对象。"));
		}

		string raw;
		if (!row.TryGetProperty("Affixes", out JsonElement column) || column.ValueKind == JsonValueKind.Null)
		{
			return Array.Empty<string>();
		}
		raw = column.ValueKind == JsonValueKind.String ? column.GetString() ?? string.Empty : column.GetRawText();
		if (string.IsNullOrWhiteSpace(raw))
		{
			return Array.Empty<string>();
		}

		string[] parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var result = new string[parts.Length];
		for (int i = 0; i < parts.Length; i++)
		{
			string affixId = parts[i];
			if (behaviorAffixIds.Contains(affixId))
			{
				throw new ContentLoadException(string.Concat(
					context, " 的「Affixes」引用了行为词条：", affixId,
					"（ActionKind != ModifyStat）—— 被动折叠只能引用 ModifyStat 词条。"));
			}
			if (!affixes.ContainsKey(affixId))
			{
				throw new ContentLoadException(string.Concat(
					context, " 的「Affixes」引用了不存在的词条：", affixId,
					"（必须命中 Affixes.AffixId）。"));
			}
			result[i] = affixId;
		}
		return result;
	}

	/// <summary>
	/// 读取 <c>Type</c> 列（必填）：非空且必须是 <see cref="OptionType"/> 的成员，否则抛中文异常。
	/// </summary>
	private static OptionType RequireOptionType(JsonElement row, string context)
	{
		const string column = "Type";
		string text = RequireText(row, column, context).Trim();
		if (text.Length == 0)
		{
			throw new ContentLoadException(string.Concat(context, " 的「", column, "」为空。"));
		}
		if (!Enum.TryParse(text, ignoreCase: false, out OptionType value)
			|| !string.Equals(Enum.GetName(typeof(OptionType), value), text, StringComparison.Ordinal))
		{
			throw new ContentLoadException(string.Concat(
				context, " 的「Type」取值「", text, "」不是 OptionType 成员（可用：",
				string.Join(" / ", Enum.GetNames(typeof(OptionType))), "）。"));
		}
		return value;
	}

	/// <summary>读取 <c>Rarity</c> 列（可空）：缺失 / null / 空白 → <see cref="Rarity.None"/>；非法值抛异常。</summary>
	private static Rarity OptionalRarity(JsonElement row, string context)
	{
		const string column = "Rarity";
		string? text = OptionalText(row, column);
		if (text is null)
		{
			return Rarity.None;
		}
		if (!Enum.TryParse(text, ignoreCase: false, out Rarity value)
			|| !string.Equals(Enum.GetName(typeof(Rarity), value), text, StringComparison.Ordinal))
		{
			throw new ContentLoadException(string.Concat(
				context, " 的「Rarity」取值「", text, "」不是 Rarity 成员（可用：",
				string.Join(" / ", Enum.GetNames(typeof(Rarity))), "）。"));
		}
		return value;
	}

	/// <summary>
	/// 读取可空布尔列（如 <c>AmplifiesDamage</c>）：缺失 / null / 空白 → <c>false</c>；
	/// 接受 TRUE/FALSE/1/0（JSON 布尔值同义）。
	/// </summary>
	private static bool OptionalBool(JsonElement row, string column)
	{
		if (row.ValueKind != JsonValueKind.Object
			|| !row.TryGetProperty(column, out JsonElement element)
			|| element.ValueKind == JsonValueKind.Null)
		{
			return false;
		}
		if (element.ValueKind == JsonValueKind.True)
		{
			return true;
		}
		if (element.ValueKind == JsonValueKind.False)
		{
			return false;
		}

		string raw = element.ValueKind == JsonValueKind.String
			? element.GetString() ?? string.Empty
			: element.GetRawText();
		string text = raw.Trim();
		if (text.Length == 0)
		{
			return false;
		}
		if (bool.TryParse(text, out bool value))
		{
			return value;
		}
		if (text == "1")
		{
			return true;
		}
		if (text == "0")
		{
			return false;
		}
		throw new ContentLoadException(string.Concat(
			column, " 列 '", text, "'：无法解析为布尔（TRUE/FALSE/1/0/空）。"));
	}

	/// <summary>读取可空的单值文本列（如 <c>Rarity</c>）：缺失 / null / 空白 → <c>null</c>。</summary>
	private static string? OptionalText(JsonElement row, string column)
	{
		if (row.ValueKind != JsonValueKind.Object
			|| !row.TryGetProperty(column, out JsonElement element)
			|| element.ValueKind == JsonValueKind.Null)
		{
			return null;
		}
		string raw = element.ValueKind == JsonValueKind.String
			? element.GetString() ?? string.Empty
			: element.GetRawText();
		return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
	}

	private static JsonElement RequireRows(JsonElement sheets, string sheetName, string path)
	{
		if (!sheets.TryGetProperty(sheetName, out JsonElement sheet) || sheet.ValueKind != JsonValueKind.Object)
		{
			throw new ContentLoadException(string.Concat(
				"progression 生成物缺少表「", sheetName, "」：", path,
				"（Sheet 名 = 表名；缺表说明 xlsx 或生成器不同步）。"));
		}
		if (!sheet.TryGetProperty(GeneratedContentSchema.RowsProperty, out JsonElement rows)
			|| rows.ValueKind != JsonValueKind.Array)
		{
			throw new ContentLoadException(string.Concat(
				"progression 生成物的表「", sheetName, "」缺少 `rows` 数组：", path));
		}
		return rows;
	}

	private static string RequireText(JsonElement row, string column, string context)
	{
		if (row.ValueKind != JsonValueKind.Object)
		{
			throw new ContentLoadException(string.Concat(context, " 必须是对象。"));
		}
		if (!row.TryGetProperty(column, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
		{
			throw new ContentLoadException(string.Concat(context, " 的列「", column, "」为空。"));
		}
		return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
	}

	private static float RequireFloat(JsonElement row, string column, string context)
	{
		if (!row.TryGetProperty(column, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
		{
			throw new ContentLoadException(string.Concat(context, " 的列「", column, "」为空。空 ≠ 0。"));
		}
		float parsed;
		if (value.ValueKind == JsonValueKind.Number)
		{
			parsed = value.GetSingle();
		}
		else if (value.ValueKind == JsonValueKind.String
			&& float.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
		{
			// 字符串数字也接受（Excel 同一列可能混着两种），下面统一做有限性检查。
		}
		else
		{
			throw new ContentLoadException(string.Concat(context, " 的列「", column, "」不是数值：", value.GetRawText()));
		}

		if (!float.IsFinite(parsed))
		{
			throw new ContentLoadException(string.Concat(context, " 的列「", column, "」必须是有限数值，实际 ", value.GetRawText(), "。"));
		}
		return parsed;
	}

	private static int RequireInt(JsonElement root, string property, string path)
	{
		if (!root.TryGetProperty(property, out JsonElement value)
			|| value.ValueKind != JsonValueKind.Number
			|| !value.TryGetInt32(out int number))
		{
			throw new ContentLoadException(string.Concat(
				"progression 生成物的 `", property, "` 必须是整数：", path));
		}
		return number;
	}

	private static string RowContext(string path, string table, int index) =>
		string.Concat(path, " 的 ", table, " 第 ", index.ToString(CultureInfo.InvariantCulture), " 行");
}

/// <summary>
/// 一条词条：唯一原子效果 = 一项属性 + 一个值。
/// <para>只承载 <c>ModifyStat</c> 被动词条；行为词条在被解析时跳过、不构成本类实例。</para>
/// </summary>
public sealed class AffixContent
{
	internal AffixContent(string id, StatId statId, float value, bool amplifiesDamage)
	{
		Id = id;
		StatId = statId;
		Value = value;
		AmplifiesDamage = amplifiesDamage;
	}

	/// <summary>词条 id（= progression.xlsx/Affixes.AffixId）。</summary>
	public string Id { get; }

	/// <summary>被修改的属性。</summary>
	public StatId StatId { get; }

	/// <summary>数值（倍率型按比例，其余按绝对值）。</summary>
	public float Value { get; }

	/// <summary>是否「增伤类」：决定增量是否被 DamageBonusMul 放大（= progression.xlsx/Affixes.AmplifiesDamage）。</summary>
	public bool AmplifiesDamage { get; }
}

/// <summary>一个遗物：若干词条的组装。</summary>
public sealed class RelicContent
{
	internal RelicContent(string id, string[] affixIds, Rarity rarity)
	{
		Id = id;
		AffixIds = affixIds;
		Rarity = rarity;
	}

	/// <summary>遗物 id（= progression.xlsx/Options.Id，Type = <see cref="OptionType.Relic"/>）。</summary>
	public string Id { get; }

	/// <summary>引用的词条 id 列表（已在构造期逐个闭合到 Affixes）。</summary>
	public IReadOnlyList<string> AffixIds { get; }

	/// <summary>稀有度（= Options.Rarity；None = 未配置）。</summary>
	public Rarity Rarity { get; }
}

/// <summary>一个升级奖励候选：若干词条 + 抽取权重。</summary>
public sealed class LevelUpContent
{
	internal LevelUpContent(string id, string[] affixIds, float weight, Rarity rarity)
	{
		Id = id;
		AffixIds = affixIds;
		Weight = weight;
		Rarity = rarity;
	}

	/// <summary>升级奖励 id（= progression.xlsx/Options.Id，Type = <see cref="OptionType.LevelUp"/>）。</summary>
	public string Id { get; }

	/// <summary>引用的词条 id 列表（已在构造期逐个闭合到 Affixes）。</summary>
	public IReadOnlyList<string> AffixIds { get; }

	/// <summary>抽取权重。</summary>
	public float Weight { get; }

	/// <summary>稀有度（= Options.Rarity；None = 未配置）。</summary>
	public Rarity Rarity { get; }
}

/// <summary>一件装备：绑定一把武器 + 若干词条。</summary>
public sealed class EquipmentContent
{
	internal EquipmentContent(string id, string weaponId, string[] affixIds, Rarity rarity)
	{
		Id = id;
		WeaponId = weaponId;
		AffixIds = affixIds;
		Rarity = rarity;
	}

	/// <summary>装备 id（= progression.xlsx/Options.Id，Type = <see cref="OptionType.Equipment"/>）。</summary>
	public string Id { get; }

	/// <summary>绑定的武器行 id（= Options.GrantWeaponId → combat.xlsx/Weapons.Id；建表期由校验器闭合）。</summary>
	public string WeaponId { get; }

	/// <summary>引用的词条 id 列表（已在构造期逐个闭合到 Affixes）。</summary>
	public IReadOnlyList<string> AffixIds { get; }

	/// <summary>稀有度（= Options.Rarity；None = 未配置）。</summary>
	public Rarity Rarity { get; }
}
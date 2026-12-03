using System;
using System.Collections.Generic;

namespace Game.Data;

/// <summary>一个外观包的运行期纯值描述（只读 Id / ModelPath / Scale / TintHex / 动画 / 命中 / 销毁特效）。</summary>
public readonly struct VisualPackSpec
{
	/// <summary>构造一条外观包描述。</summary>
	public VisualPackSpec(
		string id,
		string modelPath,
		float scale,
		string animClips,
		string hitVisual = "",
		string deathVisual = "",
		string tintHex = "")
	{
		Id = id;
		ModelPath = modelPath ?? string.Empty;
		Scale = scale;
		AnimClips = animClips ?? string.Empty;
		HitVisual = hitVisual ?? string.Empty;
		DeathVisual = deathVisual ?? string.Empty;
		TintHex = tintHex ?? string.Empty;
	}

	/// <summary>外观包 id（= <c>combat.xlsx / ArtPacks.Id</c>）。</summary>
	public string Id { get; }

	/// <summary>模型路径；空串 = 白模（有意没有模型）。</summary>
	public string ModelPath { get; }

	/// <summary>模型缩放。</summary>
	public float Scale { get; }

	/// <summary>动画片段映射文本（空 = 按状态同名匹配）。</summary>
	public string AnimClips { get; }

	/// <summary>命中特效 id（= Effects.Id；空 = 不配）。T198 起命中特效的唯一来源。</summary>
	public string HitVisual { get; }

	/// <summary>销毁特效 id（= Effects.Id；空 = 不配）。</summary>
	public string DeathVisual { get; }

	/// <summary>染色（<c>#RRGGBB</c>；空 = 不染色；只作用于白模）。</summary>
	public string TintHex { get; }
}

/// <summary>
/// 预设 → 数据 → 模型链里 **combat 侧外观包的唯一读取入口**：<c>combat.xlsx / ArtPacks</c>
/// 的 Id → 纯值外观描述。
/// <para>
/// <b>为什么与 <see cref="CharacterVisualPack"/> 分开</b>：同一张 <c>ArtPacks</c> 被两处消费 ——
/// <see cref="CharacterContentSet"/> 把它解析成带 VisualSlot / Palette 的
/// <see cref="CharacterVisualPack"/>（人物表现），这里解析成怪物/武器/子弹共用的纯值描述。
/// T192 起外观包只有这一张表，不再有第二份同名 Sheet。
/// </para>
/// <para>
/// 本类零 Godot 依赖，测试工程直接编译它，可在无引擎进程里验证「改表即改外观」。
/// </para>
/// </summary>
public sealed class CombatVisualPackCatalog
{
	/// <summary>空目录（未加载 combat 表时的默认值；不是"合法内容"，查询一律返回 false）。</summary>
	public static CombatVisualPackCatalog Empty { get; } =
		new(new Dictionary<string, VisualPackSpec>(StringComparer.Ordinal));

	private readonly Dictionary<string, VisualPackSpec> _packs;

	private CombatVisualPackCatalog(Dictionary<string, VisualPackSpec> packs)
	{
		_packs = packs;
	}

	/// <summary>外观包数量。</summary>
	public int Count => _packs.Count;

	/// <summary>按 id 查外观包；<paramref name="id"/> 为 null/空 或不存在返回 false。</summary>
	public bool TryGet(string id, out VisualPackSpec spec)
	{
		if (string.IsNullOrEmpty(id))
		{
			spec = default;
			return false;
		}
		return _packs.TryGetValue(id!, out spec);
	}

	/// <summary>
	/// 从 <c>combat.xlsx / ArtPacks</c> 生成物表构建目录。
	/// <para>缺列、空 Id、重复 Id、非正 Scale 一律抛 <see cref="ContentLoadException"/>（中文 + 表/行/列/实际值）。</para>
	/// </summary>
	public static CombatVisualPackCatalog FromSheet(GeneratedContentSheet sheet)
	{
		if (sheet is null)
		{
			throw new ContentLoadException("combat/ArtPacks 表为 null，无法构建外观包目录。");
		}

		RequireColumn(sheet, "Id");
		RequireColumn(sheet, "ModelPath");
		RequireColumn(sheet, "Scale");

		var packs = new Dictionary<string, VisualPackSpec>(StringComparer.Ordinal);
		for (int i = 0; i < sheet.Rows.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = string.Concat("combat/ArtPacks 第 ", (i + 1).ToString(), " 行");

			string id = row.Text("Id");
			if (string.IsNullOrWhiteSpace(id))
			{
				throw new ContentLoadException(string.Concat(
					where, " 的列「Id」为空：外观包 id 不能为空。"));
			}
			if (packs.ContainsKey(id))
			{
				throw new ContentLoadException(string.Concat(
					where, " 的列「Id」重复：'", id, "'。外观包 id 在表内必须唯一。"));
			}

			string modelPath = row.Text("ModelPath");
			float scale = row.Float("Scale", where);
			if (scale <= 0f)
			{
				throw new ContentLoadException(string.Concat(
					where, " 的列「Scale」必须大于 0，实际值 ", scale.ToString(System.Globalization.CultureInfo.InvariantCulture), "。"));
			}

			// AnimClips 是可选列：老合成表/老生成物没有它时按「空映射」处理，不破坏既有调用方。
			string animClips = sheet.HasColumn("AnimClips") ? row.Text("AnimClips") : string.Empty;
			// T198：命中/销毁特效是可选新列；缺列 = 不配，不是数据错误。
			string hitVisual = sheet.HasColumn("HitVisual") ? row.Text("HitVisual") : string.Empty;
			string deathVisual = sheet.HasColumn("DeathVisual") ? row.Text("DeathVisual") : string.Empty;
			// TintHex 同为可选新列：缺列 = 不染色，不是数据错误。
			string tintHex = sheet.HasColumn("TintHex") ? row.Text("TintHex") : string.Empty;

			packs.Add(id, new VisualPackSpec(
				id: id, modelPath: modelPath, scale: scale, animClips: animClips,
				hitVisual: hitVisual, deathVisual: deathVisual, tintHex: tintHex));
		}

		return new CombatVisualPackCatalog(packs);
	}

	private static void RequireColumn(GeneratedContentSheet sheet, string column)
	{
		if (!sheet.HasColumn(column))
		{
			throw new ContentLoadException(string.Concat(
				"combat/ArtPacks 缺列 '", column, "'：表头里必须有 Id / ModelPath / Scale 三列。"));
		}
	}
}
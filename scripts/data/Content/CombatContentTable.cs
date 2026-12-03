using System;
using System.Collections.Generic;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// <b>combat 内容源的运行期唯一入口</b>：从 <c>data/generated/combat.json</c> 读出五张表，
/// 绑成 <see cref="ContentSet"/>，并在同一个对象里把 <see cref="ContentIndex"/> 建好注册完
/// （ARCHITECTURE §26.11 A'）。
/// <para>
/// <b>唯一来源 = <c>data/generated/combat.json</c></b>（由 <c>data/excel/combat.xlsx</c> 经
/// <c>tools/data_pipeline/gen_content_json.py</c> 派生）。运行期不读 <c>.xlsx</c>（ARCH §4.8 第 1 条），
/// 也不持有任何内置副本 —— 数据只有一条链：xlsx → 生成物 → 本类。
/// </para>
/// <para>
/// 例外：词条（<c>Affixes</c> / <c>AffixLinks</c>）来自 <c>progression</c> 生成物（<c>progression.xlsx</c>），
/// 其余表（Tags / Objects / Weapons / Projectiles / Effects）来自 combat。
/// </para>
/// <para>
/// <b>行号是生成物行序</b>：生成器按整行字典序排序后落盘，因此 <see cref="ContentRow.RowNumber"/>
/// 与 Excel 物理行号不对应。绑定器报错里的「第 N 行」只能用于定位生成物，真实单元格定位由
/// 编辑器 / 校验器负责（<c>validate_content_xlsx.py</c> 会直接报 Excel 行号）。
/// </para>
/// <para>
/// <b>为什么放在 <c>scripts/data/Content/</c> 而不是 <c>scripts/host/</c></b>：
/// <c>tests/BiuBiuOrigin.Tests.csproj</c> **不编译 <c>scripts/host/**</c>**，
/// 放进 host 就等于"抽了但一行都测不到"。本文件不 <c>using Godot</c>，是纯数据，测试工程直接编译。
/// </para>
/// <para>
/// <b>失败怎么办</b>（captain 裁定 3）：生成物缺失 / 版本不符 / 数据错误一律**抛**
/// （<see cref="ContentLoadException"/> / <see cref="ContentException"/>），
/// 不降级、不"少注册几个物件"。数据错误必须当场炸给改表的人。
/// </para>
/// </summary>
public sealed class CombatContentTable
{
	/// <summary>combat 生成物文件名主干（<c>combat.json</c>），也是 <c>RequireSheet</c> 的文档名。</summary>
	private const string DocumentName = "combat";

	/// <summary>progression 生成物文件名主干：词条表已统一迁到这里。</summary>
	private const string ProgressionDocumentName = "progression";

	private readonly ContentSet _set;

	private CombatContentTable(ContentSet set)
	{
		_set = set;
		Index = new ContentIndex { Name = DocumentName };
		// 编址必须**完整**：物件、武器、子弹各自建索引之后，装配期才能把 ContentRef 翻译成槽位号。
		// 顺序有意义：物件先登记（物件会顺手登记它携带的契约），再把"没有物件引用"的契约补登记
		// —— 这段顺序与 ContentBinder 内部的收口逻辑一致，这里只是把结果搬进运行期索引。
		for (int i = 0; i < set.Index.ObjectCount; i++)
		{
			ObjectArchetype? archetype = set.Index.GetObject(i);
			if (archetype is not null)
			{
				Index.RegisterObject(archetype);
			}
		}
		for (int i = 0; i < set.Index.WeaponCount; i++)
		{
			WeaponContract? weapon = set.Index.GetWeapon(i);
			if (weapon is not null && Index.WeaponSlotOf(weapon.DefId) == ContentIndex.NoneSlot)
			{
				Index.RegisterWeapon(weapon);
			}
		}
		for (int i = 0; i < set.Index.ProjectileCount; i++)
		{
			ProjectileContract? projectile = set.Index.GetProjectile(i);
			if (projectile is not null && Index.ProjectileSlotOf(projectile.DefId) == ContentIndex.NoneSlot)
			{
				Index.RegisterProjectile(projectile);
			}
		}
		for (int i = 0; i < set.Index.EffectCount; i++)
		{
			EffectContract? effect = set.Index.GetEffect(i);
			if (effect is not null && Index.EffectSlotOf(effect.DefId) == ContentIndex.NoneSlot)
			{
				Index.RegisterEffect(effect);
			}
		}
		for (int i = 0; i < set.Index.ArtPackCount; i++)
		{
			ArtPackContract? artPack = set.Index.GetArtPack(i);
			if (artPack is not null && Index.ArtPackSlotOf(artPack.DefId) == ContentIndex.NoneSlot)
			{
				Index.RegisterArtPack(artPack);
			}
		}

		// 词条也必须复制进运行期索引：CombatContentTable.Index 是新对象，不是 set.Index 的别名。
		for (int i = 0; i < set.Index.AffixCount; i++)
		{
			AffixContract? affix = set.Index.GetAffix(i);
			if (affix is not null)
			{
				Index.RegisterAffix(set.Index.AffixIdOf(i), affix.Value);
			}
		}
	}

	/// <summary>运行期内容索引（物件 / 武器 / 子弹 / 命中特效四张编址表，热路径只做数组下标）。</summary>
	public ContentIndex Index { get; }

	/// <summary>绑定结果（规则值、位矩阵、熔炉簇都在这上面）。</summary>
	public ContentSet Set => _set;

	/// <summary>
	/// 构建运行期内容源（**唯一创建点**）：从默认生成物目录 <c>&lt;仓库根&gt;/data/generated</c> 加载。
	/// 生成物缺失抛带中文指引的 <see cref="ContentLoadException"/>；数据错误抛 <see cref="ContentException"/>。
	/// </summary>
	public static CombatContentTable Build()
	{
		GeneratedContentSet generated = GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory());
		return Build(generated);
	}

	/// <summary>
	/// 从已加载的生成物构建（测试与宿主可以显式指定目录，避免依赖 <see cref="GeneratedContentSet.DefaultDirectory"/>）。
	/// </summary>
	public static CombatContentTable Build(GeneratedContentSet generated)
	{
		if (generated is null)
		{
			throw new ArgumentNullException(nameof(generated), "combat 生成物不能为 null。");
		}

		ContentSet set = ContentBinder.BuildFrom(
			Table(generated.RequireSheet(DocumentName, "Tags")),
			Table(generated.RequireSheet(DocumentName, "Objects")),
			Table(generated.RequireSheet(DocumentName, "Weapons")),
			Table(generated.RequireSheet(DocumentName, "Projectiles")),
			effects: Table(generated.RequireSheet(DocumentName, "Effects")),
			affixes: Table(generated.RequireSheet(ProgressionDocumentName, "Affixes")),
			affixLinks: Table(generated.RequireSheet(ProgressionDocumentName, "AffixLinks")),
			artPacks: Table(generated.RequireSheet(DocumentName, "ArtPacks")));
		return new CombatContentTable(set);
	}

	/// <summary>
	/// 把生成物里的一张表包成 <see cref="ContentTable"/>：列序照搬生成物，单元格取
	/// <see cref="GeneratedContentRow.String"/>（空值统一成 <see cref="string.Empty"/>），
	/// 行号按生成物行序从 <see cref="FirstDataRow"/> 起连续编号。
	/// </summary>
	internal static ContentTable Table(GeneratedContentSheet sheet)
	{
		if (sheet is null)
		{
			throw new ArgumentNullException(nameof(sheet), "生成物的表不能为 null。");
		}

		IReadOnlyList<string> columns = sheet.Columns;
		var contentRows = new ContentRow[sheet.Count];
		for (int r = 0; r < sheet.Count; r++)
		{
			var map = new Dictionary<string, string>(columns.Count, StringComparer.Ordinal);
			for (int c = 0; c < columns.Count; c++)
			{
				string column = columns[c];
				map[column] = sheet.Rows[r].String(column) ?? string.Empty;
			}
			contentRows[r] = new ContentRow(sheet.Name, r + FirstDataRow, map);
		}
		return new ContentTable(sheet.Name, columns, contentRows);
	}

	/// <summary>
	/// 把一份「列名 + 字符串行」的原始数据包成 <see cref="ContentTable"/>（行号从 6 起）。
	/// <para>保留给测试里直接喂字符串行的场景；运行期走生成物重载。</para>
	/// </summary>
	internal static ContentTable Table(string name, string[] columns, string[][] rows)
	{
		if (columns is null || rows is null)
		{
			throw new ArgumentNullException(nameof(columns), "combat 表的列定义与行数据都不能为 null。");
		}

		var contentRows = new ContentRow[rows.Length];
		for (int r = 0; r < rows.Length; r++)
		{
			string[] cells = rows[r];
			if (cells.Length != columns.Length)
			{
				throw new ContentException(string.Concat(
					"combat 表 '", name, "' 第 ", (r + FirstDataRow).ToString(),
					" 行的列数（", cells.Length.ToString(), "）与表头（", columns.Length.ToString(), "）不一致。"));
			}
			var map = new Dictionary<string, string>(columns.Length, StringComparer.Ordinal);
			for (int c = 0; c < columns.Length; c++)
			{
				map[columns[c]] = cells[c];
			}
			contentRows[r] = new ContentRow(name, r + FirstDataRow, map);
		}
		return new ContentTable(name, columns, contentRows);
	}

	/// <summary>数据行的起始编号（四行表头 + <c>#data</c> 标记之后）。</summary>
	internal const int FirstDataRow = 6; // arch-ok: 表结构常量（Excel 行号偏移），不是玩法数值
}
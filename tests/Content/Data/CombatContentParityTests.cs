using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Game.Core.Content;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <b>combat 生成物 ↔ 真 <c>combat.xlsx</c> 的一致性</b>（ARCHITECTURE §26.11 A'）。
/// <para>
/// 运行期只读 <c>data/generated/combat.json</c>（由 <c>combat.xlsx</c> 经
/// <c>tools/data_pipeline/gen_content_json.py</c> 派生）。生成器一旦写错列、漏行或写错单元格，
/// 运行期拿到的就是错数据 —— 而没有任何运行期代码会去读 xlsx，所以这条链必须由本用例钉住：
/// <b>真 xlsx 解析出的字符串网格</b> 与 <b>生成物里的表</b> 必须是同一个多重集合（multiset）。
/// </para>
/// <para>
/// <b>判据</b>：列清单逐项相同（含顺序）；行按「列序展开成字符串数组」比较 ——
/// 空单元格统一成空串、数值按 <c>InvariantCulture</c> 的 <c>double</c> 归一、布尔统一成 TRUE/FALSE，
/// 然后两边排序、逐项比对，差异一次性全列出来。行序不参与比较：生成器按整行字典序落盘，
/// 与 Excel 物理行序本来就不同。
/// </para>
/// <para>
/// 另外再从两边各走一次 <see cref="ContentBinder.BuildFrom"/>，比对绑定结果的
/// 物件数 / 武器数 / 子弹数 / 每个物件的能力位与外观槽位 —— 光比字符串不够，
/// 绑定路径本身出错（列名漂移）时字符串可以一模一样。
/// </para>
/// </summary>
[TestClass]
public sealed class CombatContentParityTests
{
	/// <summary>生成物文件名主干（<c>combat.json</c>）。</summary>
	private const string CombatDocument = "combat";

	/// <summary>仓库根（从测试程序集目录向上找带 <c>BiuBiuOrigin.csproj</c> 的那层）。</summary>
	private static string RepoRoot()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
			{
				return dir.FullName;
			}
			dir = dir.Parent;
		}
		throw new AssertFailedException("守卫失效：找不到仓库根（含 BiuBiuOrigin.csproj 的目录）。");
	}

	private static string CombatXlsxPath() => Path.Combine(RepoRoot(), "data", "excel", "combat.xlsx");

	private static string GeneratedDirectory() => Path.Combine(RepoRoot(), "data", "generated");

	// ─────────────────────────────────────────────────────────────
	// ① 多重集合比对：真 xlsx ↔ 生成物
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	[DataRow("Weapons")]
	[DataRow("Projectiles")]
	[DataRow("Effects")]
	public void GeneratedCombat_MatchesRealXlsx_AsMultiset(string sheet)
	{
		string path = CombatXlsxPath();
		Assert.IsTrue(File.Exists(path), "找不到真表 '" + path + "'：一致性比对没有基准。");

		GeneratedContentSet generated = GeneratedContentSet.Load(GeneratedDirectory());
		GeneratedContentSheet generatedSheet = generated.RequireSheet(CombatDocument, sheet);

		using XlsxGrid xlsx = XlsxGrid.Open(path);
		string[] realColumns = xlsx.Columns(sheet);

		// ① 列清单必须一字不差（列名漂移会让绑定器读错列，而字符串行可以看起来完全正常）。
		CollectionAssert.AreEqual(realColumns, ToArray(generatedSheet.Columns),
			"表 '" + sheet + "' 的列清单与生成物不一致（顺序也算）：xlsx 改了列但没重跑生成器，或生成器漏列。");

		// ② 两边都展开成「列序字符串数组」，再归一化成可排序的行键。
		List<string[]> realRows = CanonicalizeRows(xlsx.DataRows(sheet), realColumns.Length);
		var generatedRows = new List<string[]>(generatedSheet.Count);
		for (int r = 0; r < generatedSheet.Count; r++)
		{
			var cells = new string[generatedSheet.Columns.Count];
			for (int c = 0; c < cells.Length; c++)
			{
				cells[c] = generatedSheet.Rows[r].String(generatedSheet.Columns[c]) ?? string.Empty;
			}
			generatedRows.Add(cells);
		}
		List<string[]> canonicalGenerated = CanonicalizeRows(generatedRows, generatedSheet.Columns.Count);

		var realKeys = new List<string>(realRows.Count);
		for (int r = 0; r < realRows.Count; r++)
		{
			realKeys.Add(RowKey(realRows[r]));
		}
		var generatedKeys = new List<string>(canonicalGenerated.Count);
		for (int r = 0; r < canonicalGenerated.Count; r++)
		{
			generatedKeys.Add(RowKey(canonicalGenerated[r]));
		}

		// ③ 多重集合差：把差异**一次性全列出来**，而不是第一处就断。
		List<string> mismatches = MultisetDifferences(realKeys, generatedKeys);
		Assert.AreEqual(0, mismatches.Count,
			"表 '" + sheet + "' 有 " + mismatches.Count.ToString() + " 行与生成物不一致"
			+ "（改了 xlsx 就要重跑 gen_content_json.py）：\n  "
			+ string.Join("\n  ", mismatches));
	}

	/// <summary>
	/// 把行数组归一化：每格先做 <see cref="CanonicalCell"/>，再把行补齐 / 截断到列数。
	/// </summary>
	private static List<string[]> CanonicalizeRows(IReadOnlyList<string[]> rows, int columnCount)
	{
		var result = new List<string[]>(rows.Count);
		for (int r = 0; r < rows.Count; r++)
		{
			string[] source = rows[r];
			var cells = new string[columnCount];
			for (int c = 0; c < columnCount; c++)
			{
				cells[c] = CanonicalCell(c < source.Length ? source[c] : string.Empty);
			}
			result.Add(cells);
		}
		return result;
	}

	/// <summary>
	/// 单元格归一化：空 → 空串；布尔 → <c>TRUE</c>/<c>FALSE</c>（生成物里是 JSON <c>true</c>/<c>false</c>）；
	/// 数值 → <c>InvariantCulture</c> 的 <c>double</c> 往返表示（于是 <c>1</c> 与 <c>1.0</c> 同值，
	/// <c>0.07</c> 与 xlsx 里的 <c>0.07000000000000001</c> 也同值）；其余保持原样。
	/// <para>这条口径与既有 <c>SameNumber</c> 判据等价：只放宽数值的书写形式，不放宽取值。</para>
	/// </summary>
	private static string CanonicalCell(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return string.Empty;
		}
		if (bool.TryParse(value, out bool flag))
		{
			return flag ? "TRUE" : "FALSE";
		}
		if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
		{
			// -0.0 与 0.0 按 double.Equals 是同一个数；"R" 会给出 "-0"，这里统一掉。
			return number == 0 ? "0" : number.ToString("R", CultureInfo.InvariantCulture);
		}
		return value;
	}

	/// <summary>一行 → 可排序的比较键（用不会出现在数据里的分隔符拼起来）。</summary>
	private static string RowKey(string[] cells) => string.Join("\u001F", cells);

	/// <summary>
	/// 以多重集合语义求差：<paramref name="expected"/>（xlsx）有而 <paramref name="actual"/>（生成物）
	/// 没有的行，以及反过来多出来的行。返回可读差异清单（排序后，便于稳定复现）。
	/// </summary>
	private static List<string> MultisetDifferences(List<string> expected, List<string> actual)
	{
		var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
		for (int i = 0; i < expected.Count; i++)
		{
			remaining.TryGetValue(expected[i], out int count);
			remaining[expected[i]] = count + 1;
		}

		var extraInActual = new List<string>();
		for (int i = 0; i < actual.Count; i++)
		{
			if (remaining.TryGetValue(actual[i], out int count) && count > 0)
			{
				remaining[actual[i]] = count - 1;
			}
			else
			{
				extraInActual.Add(actual[i]);
			}
		}

		var differences = new List<string>();
		foreach (KeyValuePair<string, int> pair in remaining)
		{
			for (int i = 0; i < pair.Value; i++)
			{
				differences.Add("xlsx 有、生成物没有：" + DisplayRow(pair.Key));
			}
		}
		for (int i = 0; i < extraInActual.Count; i++)
		{
			differences.Add("生成物有、xlsx 没有：" + DisplayRow(extraInActual[i]));
		}
		differences.Sort(StringComparer.Ordinal);
		return differences;
	}

	private static string DisplayRow(string key) => string.Concat("[", key.Replace('\u001F', '|'), "]");

	/// <summary>
	/// <b>T244 表头契约（T211 基线 + 子弹投送参数）</b>：每张业务表的列清单必须与「化繁为简」后的清单逐项一致（顺序也算）。
	/// <para>不依赖生成物，直接钉住 Excel 真源，防止清单外的旧列被加回来。</para>
	/// </summary>
	[TestMethod]
	[DataRow("Weapons")]
	[DataRow("Projectiles")]
	[DataRow("Effects")]
	[DataRow("ArtPacks")]
	public void CombatSheetHeaders_MatchT211ColumnList(string sheet)
	{
		string[] expected;
		switch (sheet)
		{
			case "Weapons":
				expected = new[]
				{
					"Id", "DisplayKey", "Trigger", "Delivery", "DamageType", "Rarity", "BaseDamage", "FireInterval",
					"FireRateMul", "ProjectileSpeed", "Range", "ProjectileRef", "ArtPack", "Affixes",
"SkillLoadout", "MagazineSize", "PelletsPerShot", "SpreadDegrees", "ScatteredPellets", "PierceCount", "BounceCount", "Note", "BasePackage",
				};
				break;
			case "Projectiles":
				expected = new[] { "Id", "DisplayKey", "Motion", "Radius", "ArtPack", "Note" };
				break;
			case "Effects":
				expected = new[] { "Id", "ArtPack", "Lifetime", "Note" };
				break;
			case "ArtPacks":
				expected = new[]
				{
					"Id", "ModelPath", "Scale", "AnimClips", "HitVisual", "DeathVisual", "Note",
				};
				break;
			default:
				Assert.Fail("未登记的 Sheet：" + sheet);
				return;
		}

		using XlsxGrid xlsx = XlsxGrid.Open(CombatXlsxPath());
		CollectionAssert.AreEqual(expected, xlsx.Columns(sheet),
			"Sheet '" + sheet + "' 的列清单与 T211 新 schema 不一致（顺序也算）。");
	}

	// ─────────────────────────────────────────────────────────────
	// ② 绑定结果比对：两边各绑一次，核对结构性结果
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <b>绑定结果必须一致</b>：从真 xlsx 与从生成物各走一次 <see cref="ContentBinder.BuildFrom"/>，
	/// 物件 / 武器 / 子弹 / 特效的数量、每个物件的 Id、能力位、受击尺寸、外观槽位必须逐项相同。
	/// <para>
	/// 为什么在"多重集合"之外还要这一条：字符串一致**不代表**绑定路径正确 —— 若列名被同时改错
	/// （例如都写成 <c>ObjectId</c>），字符串比对全绿，但绑定器读到的是错误的列。
	/// </para>
	/// </summary>
	[TestMethod]
	public void GeneratedCombat_BindsToTheSameContentSet_AsRealXlsx()
	{
		using XlsxGrid xlsx = XlsxGrid.Open(CombatXlsxPath());

		ContentSet fromXlsx = ContentBinder.BuildFrom(
			xlsx.ToTable("Weapons"), xlsx.ToTable("Projectiles"),
			effects: xlsx.ToTable("Effects"), artPacks: xlsx.ToTable("ArtPacks"));
		ContentSet fromGenerated = CombatContentTable.Build().Set;

		Assert.AreEqual(fromXlsx.Index.WeaponCount, fromGenerated.Index.WeaponCount, "武器契约数量必须一致");
		Assert.AreEqual(fromXlsx.Index.ProjectileCount, fromGenerated.Index.ProjectileCount, "子弹契约数量必须一致");
		Assert.AreEqual(fromXlsx.Index.EffectCount, fromGenerated.Index.EffectCount, "命中特效契约数量必须一致");
		Assert.AreEqual(fromXlsx.Index.ArtPackCount, fromGenerated.Index.ArtPackCount, "外观包数量必须一致");

		// 行序不可比：xlsx 按表内行序，生成物按首列排序。统一按 DefId 查找。
		for (int i = 0; i < fromGenerated.Index.WeaponCount; i++)
		{
			WeaponContract generated = fromGenerated.Index.GetWeapon(i)!;
			int xlsxSlot = fromXlsx.Index.WeaponSlotOf(generated.DefId);
			Assert.AreNotEqual(ContentIndex.NoneSlot, xlsxSlot, "生成物多出武器 '" + generated.DefId + "'");
			WeaponContract expected = fromXlsx.Index.GetWeapon(xlsxSlot)!;

			Assert.AreEqual(expected.Trigger, generated.Trigger, "武器 '" + generated.DefId + "' 的 Trigger 必须一致");
			Assert.AreEqual(expected.Delivery, generated.Delivery, "武器 '" + generated.DefId + "' 的 Delivery 必须一致");
			Assert.AreEqual(expected.ProjectileRef.Id, generated.ProjectileRef.Id,
				"武器 '" + generated.DefId + "' 的 ProjectileRef 必须一致");
			Assert.AreEqual(expected.ArtPack, generated.ArtPack, "武器 '" + generated.DefId + "' 的 ArtPack 必须一致");
			Assert.AreEqual(expected.FireInterval, generated.FireInterval, 1e-6f,
				"武器 '" + generated.DefId + "' 的 FireInterval 必须一致");
			Assert.AreEqual(expected.DisplayKey, generated.DisplayKey,
				"武器 '" + generated.DefId + "' 的 DisplayKey 必须一致");
			Assert.AreEqual(expected.FireRateMul, generated.FireRateMul, 1e-6f,
				"武器 '" + generated.DefId + "' 的 FireRateMul 必须一致");
			Assert.AreEqual(expected.BaseDamage, generated.BaseDamage, 1e-6f,
				"武器 '" + generated.DefId + "' 的 BaseDamage 必须一致");
		}

		for (int i = 0; i < fromGenerated.Index.ProjectileCount; i++)
		{
			ProjectileContract generated = fromGenerated.Index.GetProjectile(i)!;
			int xlsxSlot = fromXlsx.Index.ProjectileSlotOf(generated.DefId);
			Assert.AreNotEqual(ContentIndex.NoneSlot, xlsxSlot, "生成物多出子弹 '" + generated.DefId + "'");
			ProjectileContract expected = fromXlsx.Index.GetProjectile(xlsxSlot)!;

			Assert.AreEqual(expected.Motion, generated.Motion, "子弹 '" + generated.DefId + "' 的 Motion 必须一致");
			Assert.AreEqual(expected.DisplayKey, generated.DisplayKey,
				"子弹 '" + generated.DefId + "' 的 DisplayKey 必须一致");
			Assert.AreEqual(expected.ArtPack, generated.ArtPack, "子弹 '" + generated.DefId + "' 的 ArtPack 必须一致");
			Assert.AreEqual(expected.Radius, generated.Radius, 1e-6f,
				"子弹 '" + generated.DefId + "' 的 Radius 必须一致");
		}

		for (int i = 0; i < fromGenerated.Index.EffectCount; i++)
		{
			EffectContract generated = fromGenerated.Index.GetEffect(i)!;
			int xlsxSlot = fromXlsx.Index.EffectSlotOf(generated.DefId);
			Assert.AreNotEqual(ContentIndex.NoneSlot, xlsxSlot, "生成物多出命中特效 '" + generated.DefId + "'");
			EffectContract expected = fromXlsx.Index.GetEffect(xlsxSlot)!;

			Assert.AreEqual(expected.LifetimeSeconds, generated.LifetimeSeconds, 1e-6f,
				"特效 '" + generated.DefId + "' 的 Lifetime 必须一致");
			Assert.AreEqual(expected.ArtPack, generated.ArtPack, "特效 '" + generated.DefId + "' 的 ArtPack 必须一致");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// ③ 运行期索引必须被真正填满（不是"建了个空 Index 就算收口"）
	// ─────────────────────────────────────────────────────────────

	[TestMethod]
	public void CombatContentTable_BuildsRuntimeIndexWithEveryContract()
	{
		CombatContentTable content = CombatContentTable.Build();

		// 最小可玩原型的确切规模：1 把武器 / 1 颗子弹（T197 起没有物件层）。
		Assert.AreEqual(1, content.Index.WeaponCount, "运行期索引应只有 1 把武器契约");
		Assert.AreEqual(1, content.Index.ProjectileCount, "运行期索引应只有 1 颗子弹契约");

		// 生产里真会被用到的那几行必须能按 id 查到槽位号（这也是"ID 链路真的接上了"的最小判据）。
		Assert.IsGreaterThanOrEqualTo(0, content.Index.WeaponSlotOf("rifle_202"), "rifle_202 必须在武器索引里");
		Assert.IsGreaterThanOrEqualTo(0, content.Index.ProjectileSlotOf("proj_bullet_102"), "proj_bullet_102 必须在子弹索引里");

		// 反向：不存在的 id 必须返回 NoneSlot，而不是 0（0 是合法的第一个槽位）。
		Assert.AreEqual(ContentIndex.NoneSlot, content.Index.WeaponSlotOf("no_such_weapon"));
	}

	/// <summary>
	/// <b>Effects 表 → 契约 → 外观包引用</b>的整条编号链：Effects 行绑成契约（Id 即主键）、
	/// <c>ArtPacks.HitVisual/DeathVisual</c> 能按 ContentRef 命中特效槽位。
	/// <para>光有字符串一致不算数 —— 这条用例才证明「命中时真能查到手感参数」。</para>
	/// </summary>
	[TestMethod]
	public void CombatContentTable_BindsEffectsAndWeaponImpactRefs()
	{
		CombatContentTable content = CombatContentTable.Build();
		ContentIndex index = content.Index;

		Assert.AreEqual(1, index.EffectCount, "Effects 表应只绑定出 fx_impact_light 一条契约");

		EffectContract? light = index.GetEffect(index.EffectSlotOf("fx_impact_light"));
		Assert.IsTrue(light is not null, "fx_impact_light 必须能按 id 查到");
		Assert.AreEqual("fx_impact_light", light!.DefId,
			"T197 起 EffectContract 的主键就是 Effects.Id（不再经过 Objects.ObjectDefId）");

		// T198：Weapons 只剩 ArtPack 引用；命中特效的唯一来源是发射方产物的外观包。
		WeaponContract rifle = index.GetWeapon(index.WeaponSlotOf("rifle_202"))!;
		Assert.AreEqual("vp_weapon_rifle", rifle.ArtPack,
			"rifle_202 的 ArtPack 必须指向 vp_weapon_rifle");

		ArtPackContract? bulletPack = index.GetArtPack(index.ArtPackSlotOf("vp_proj_bullet_small"));
		Assert.IsNotNull(bulletPack, "vp_proj_bullet_small 必须能按 id 查到");
		Assert.AreEqual("fx_impact_light", bulletPack!.HitVisual.Id,
			"子弹外观包的 HitVisual 必须指向 fx_impact_light");

		ArtPackContract? heroPack = index.GetArtPack(index.ArtPackSlotOf("lit_test_hero"));
		Assert.IsNotNull(heroPack, "lit_test_hero 必须能按 id 查到");
		Assert.AreEqual("fx_impact_light", heroPack!.DeathVisual.Id,
			"人物外观包的 DeathVisual 必须指向 fx_impact_light");
	}

	private static string[] ToArray(IReadOnlyList<string> values)
	{
		var array = new string[values.Count];
		for (int i = 0; i < values.Count; i++)
		{
			array[i] = values[i];
		}
		return array;
	}

	/// <summary>
	/// 极简 xlsx 网格读取器（**仅测试工程**，复用既有的 <see cref="XlsxReader"/>）。
	/// <para>
	/// 它把「四行表头 + <c>#data</c> 标记 + 数据行」的口径收成三个方法：
	/// 表头取第 1 行，数据行是 <c>#data</c> 之后的所有非空、非注释行。
	/// </para>
	/// </summary>
	private sealed class XlsxGrid : IDisposable
	{
		private readonly XlsxReader _reader;

		private XlsxGrid(XlsxReader reader) => _reader = reader;

		public static XlsxGrid Open(string path) => new XlsxGrid(XlsxReader.Open(path));

		/// <summary>第 1 行即表头。</summary>
		public string[] Columns(string sheet)
		{
			string[][] grid = _reader.ReadSheet(sheet);
			Assert.IsTrue(grid.Length > 0, "表 '" + sheet + "' 是空的。");
			return grid[0];
		}

		/// <summary>数据行：<c>#data</c> 标记之后，且首列非空、不是 <c>#</c> 注释行（与生成器口径一致）。</summary>
		public List<string[]> DataRows(string sheet)
		{
			string[][] grid = _reader.ReadSheet(sheet);
			// 行宽以表头为准：openpyxl 重存 xlsx 时会省略行尾连续空单元格的 <c> 节点，
			// 数据行因此可能比表头短，但那些格子语义上就是空字符串，不是镜像漂移。
			// 这里补空到表头宽度；比表头更宽的行保留原样（多出的单元格是真实漂移，要被发现）。
			int headerWidth = grid.Length > 0 ? grid[0].Length : 0;
			var rows = new List<string[]>();
			bool inData = false;
			for (int r = 0; r < grid.Length; r++)
			{
				string[] row = grid[r];
				string first = row.Length > 0 ? (row[0] ?? string.Empty).Trim() : string.Empty;
				if (!inData)
				{
					if (string.Equals(first, "#data", StringComparison.Ordinal))
					{
						inData = true;
					}
					continue;
				}
				if (first.Length == 0 || first.StartsWith("#", StringComparison.Ordinal))
				{
					continue;
				}
				int width = Math.Max(headerWidth, row.Length);
				if (row.Length == width)
				{
					rows.Add(row);
				}
				else
				{
					var padded = new string[width];
					for (int c = 0; c < width; c++)
					{
						padded[c] = string.Empty;
					}
					Array.Copy(row, padded, row.Length);
					rows.Add(padded);
				}
			}
			Assert.IsTrue(inData, "表 '" + sheet + "' 里找不到 '#data' 标记行（四行表头规约被破坏了）。");
			return rows;
		}

		/// <summary>给 <see cref="ContentBinder.BuildFrom"/> 用的表（列名取表头，行从 <c>#data</c> 之后开始）。</summary>
		public ContentTable ToTable(string sheet)
		{
			string[] columns = Columns(sheet);
			List<string[]> rows = DataRows(sheet);
			var contentRows = new ContentRow[rows.Count];
			for (int r = 0; r < rows.Count; r++)
			{
				var map = new Dictionary<string, string>(StringComparer.Ordinal);
				for (int c = 0; c < columns.Length; c++)
				{
					map[columns[c]] = c < rows[r].Length ? rows[r][c] ?? string.Empty : string.Empty;
				}
				contentRows[r] = new ContentRow(sheet, r + 6, map);
			}
			return new ContentTable(sheet, columns, contentRows);
		}

		public void Dispose()
		{
			// XlsxReader 内部按需打开 zip；它没有实现 IDisposable，这里保持对称的空实现。
		}
	}
}
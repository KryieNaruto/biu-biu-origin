using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <b>ArtPacks 的 ModelPath ↔ 归一化资产</b>（T73 / T192 合并后）：直接读真 xlsx，钉住「外观包接的是
/// <c>assets/models/</c> 下的 .glb，且 Scale 为正」以及「白模包必须保持为空」两条契约。
/// <para>
/// <b>为什么读真表</b>：<c>data/generated/</c> 是 gitignore 的派生物，用它做基准等于测生成物而不是
/// 数据真源；而生成器改了 ModelPath 却忘了跑、或手改 xlsx 留下半截，都会在这里变红。
/// </para>
/// </summary>
[TestClass]
public sealed class VisualPackModelWiringTests
{
	private const string ModelPrefix = "res://assets/models/";
	private const string ModelSuffix = ".glb";
	private const string XlsxFileCombat = "combat.xlsx";

	/// <summary>有模型的 4 个包（武器 + 投射物 + 英雄 + 假人；T192 起同在 combat/ArtPacks）。</summary>
	private static readonly string[] ModelIds =
	{
		"vp_weapon_rifle", "vp_proj_bullet_small", "lit_test_hero", "vp_dummy",
	};

	/// <summary>刻意保持白模的唯一包：vp_none。</summary>
	private static readonly string[] EmptyIds =
	{
		"vp_none",
	};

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

	private static string XlsxPath(string fileName) => Path.Combine(RepoRoot(), "data", "excel", fileName);

	[TestMethod]
	public void ModelPacks_ReferenceNormalizedAssets_AndScaleIsPositive()
	{
		VisualPackSheet sheet = VisualPackSheet.Read(XlsxFileCombat);

		var problems = new List<string>();
		foreach (string id in ModelIds)
		{
			PackRow? row = sheet.Find(id);
			if (row is null)
			{
				problems.Add(string.Concat(XlsxFileCombat, " 的 ArtPacks 缺少包 '", id, "'（Id 列找不到，期望存在）"));
				continue;
			}

			string modelPath = sheet.Cell(row, "ModelPath");
			if (!modelPath.StartsWith(ModelPrefix, StringComparison.Ordinal) || !modelPath.EndsWith(ModelSuffix, StringComparison.Ordinal))
			{
				problems.Add(string.Concat(
					XlsxFileCombat, " ArtPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『ModelPath』（", id, "）：期望 '", ModelPrefix, "*.glb'，实际='", modelPath, "'"));
			}

			string scaleText = sheet.Cell(row, "Scale");
			if (!float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) || scale <= 0f)
			{
				problems.Add(string.Concat(
					XlsxFileCombat, " ArtPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『Scale』（", id, "）：期望可解析的正数，实际='", scaleText, "'"));
			}
		}

		Assert.AreEqual(0, problems.Count,
			"ArtPacks 的模型接线有 " + problems.Count.ToString(CultureInfo.InvariantCulture) + " 处不符：\n  "
			+ string.Join("\n  ", problems));
	}

	[TestMethod]
	public void NonModelPacks_StayEmpty()
	{
		var problems = new List<string>();

		// 5 行都来自合并后的 combat/ArtPacks：期望集合之外（只剩 vp_none）的包必须保持没有模型。
		VisualPackSheet sheet = VisualPackSheet.Read(XlsxFileCombat);
		foreach (string id in EmptyIds)
		{
			PackRow? row = sheet.Find(id);
			if (row is null)
			{
				problems.Add(string.Concat(XlsxFileCombat, " 的 ArtPacks 缺少包 '", id, "'（期望存在且 ModelPath 为空）"));
			}
		}

		var expected = new HashSet<string>(ModelIds, StringComparer.Ordinal);
		foreach (PackRow row in sheet.Rows)
		{
			string id = sheet.Cell(row, "Id");
			if (expected.Contains(id))
			{
				continue;
			}
			string modelPath = sheet.Cell(row, "ModelPath");
			if (modelPath.Length != 0)
			{
				problems.Add(string.Concat(
					XlsxFileCombat, " ArtPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『ModelPath』（", id, "）：该包不在期望集合内，期望为空，实际='", modelPath, "'"));
			}
		}

		Assert.AreEqual(0, problems.Count,
			"白模包必须保持为空（仅 vp_none 无模型），但有 " + problems.Count.ToString(CultureInfo.InvariantCulture) + " 处不符：\n  "
			+ string.Join("\n  ", problems));
	}

	[TestMethod]
	public void MigratedPacks_PinFieldValues()
	{
		// T192 把 lit_test_hero / vp_dummy 从 characters.xlsx/VisualPacks 合并进 combat.xlsx/ArtPacks，
		// 逐字段钉住迁移后的真表取值：合并时静默丢字段（AnimClips/Note 变空）必须变红。
		// T211 已删除 TintHex 列（染色交由外观包之外的表现层），这里不再钉它。
		VisualPackSheet sheet = VisualPackSheet.Read(XlsxFileCombat);

		(string id, string clips, string note)[] expected =
		{
			("lit_test_hero", "idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death",
				"标准变体：hero_humanoid（1.8m）"),
			("vp_dummy", "idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death",
				"训练假人：与勇者同模型 hero_humanoid，动画映射同 lit_test_hero"),
		};

		foreach ((string id, string clips, string note) in expected)
		{
			PackRow? row = sheet.Find(id);
			if (row is null)
			{
				Assert.Fail(string.Concat("combat.xlsx/ArtPacks 缺少迁移后的包 '", id, "'"));
				continue;
			}
			Assert.AreEqual(clips, sheet.Cell(row, "AnimClips").Trim(), string.Concat(id, ".AnimClips"));
			Assert.AreEqual(note, sheet.Cell(row, "Note").Trim(), string.Concat(id, ".Note"));
		}
	}

	/// <summary>一行数据 + 它在 Excel 里的真实行号（1 起始，便于与策划看到的行号对齐）。</summary>
	private sealed class PackRow
	{
		public PackRow(int excelRow, string[] cells)
		{
			ExcelRow = excelRow;
			Cells = cells;
		}

		public int ExcelRow { get; }

		public string[] Cells { get; }
	}

	/// <summary><c>ArtPacks</c> 表的解析结果：列名 → 列号 + 数据行（<c>#data</c> 之后）。</summary>
	private sealed class VisualPackSheet
	{
		private readonly Dictionary<string, int> _columnOf;
		private readonly List<PackRow> _rows;

		private VisualPackSheet(Dictionary<string, int> columnOf, List<PackRow> rows)
		{
			_columnOf = columnOf;
			_rows = rows;
		}

		public IReadOnlyList<PackRow> Rows => _rows;

		public static VisualPackSheet Read(string fileName)
		{
			string path = XlsxPath(fileName);
			Assert.IsTrue(File.Exists(path), "找不到真表 '" + path + "'：模型接线没有基准。");

			string[][] grid = XlsxReader.Open(path).ReadSheet("ArtPacks");
			Assert.IsTrue(grid.Length > 0, "表 'ArtPacks' 是空的。");

			var columnOf = new Dictionary<string, int>(StringComparer.Ordinal);
			string[] header = grid[0];
			for (int c = 0; c < header.Length; c++)
			{
				if (!string.IsNullOrEmpty(header[c]))
				{
					columnOf[header[c]] = c;
				}
			}

			var rows = new List<PackRow>();
			bool inData = false;
			for (int r = 0; r < grid.Length; r++)
			{
				string[] cells = grid[r];
				if (!inData)
				{
					if (cells.Length > 0 && string.Equals(cells[0], "#data", StringComparison.Ordinal))
					{
						inData = true;
					}
					continue;
				}
				if (cells.Length == 0 || string.IsNullOrEmpty(cells[0]) || string.Equals(cells[0], "#data", StringComparison.Ordinal))
				{
					continue;
				}
				rows.Add(new PackRow(r + 1, cells));
			}

			Assert.IsTrue(inData, "表 'ArtPacks' 里找不到 '#data' 标记行（四行表头规约被破坏了）。");
			return new VisualPackSheet(columnOf, rows);
		}

		public PackRow? Find(string id)
		{
			foreach (PackRow row in _rows)
			{
				if (string.Equals(Cell(row, "Id"), id, StringComparison.Ordinal))
				{
					return row;
				}
			}
			return null;
		}

		public string Cell(PackRow row, string columnName)
		{
			if (!_columnOf.TryGetValue(columnName, out int column))
			{
				throw new AssertFailedException("表 'ArtPacks' 缺少列 '" + columnName + "'（表头漂移）。");
			}
			return column < row.Cells.Length ? row.Cells[column] : string.Empty;
		}
	}
}
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <b>VisualPacks 的 ModelPath ↔ 归一化资产</b>（T73）：直接读真 xlsx，钉住「外观包接的是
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
	private const string XlsxFileCharacters = "characters.xlsx";

	/// <summary>combat 侧有模型的 19 个包（6 个 actor + 8 个武器 + 5 个投射物）。</summary>
	private static readonly string[] CombatModelIds =
	{
		"vp_hero_humanoid", "vp_goblin_humanoid", "vp_npc_merchant", "vp_ogre_turret",
		"vp_slime_skull", "vp_slime_bomb",
		"vp_weapon_pistol", "vp_weapon_smg", "vp_weapon_revolver", "vp_weapon_bow",
		"vp_weapon_rifle", "vp_weapon_sniper", "vp_weapon_club", "vp_weapon_orb",
		"vp_proj_bullet_small", "vp_proj_bullet_heavy", "vp_proj_arrow",
		"vp_proj_bomb", "vp_proj_energy",
	};

	/// <summary>characters 侧引用同一人物模型的 5 个变体包。</summary>
	private static readonly string[] CharacterModelIds =
	{
		"lit_test_hero", "lit_test_hero_tank", "lit_test_hero_agile",
		"lit_test_hero_lucky", "lit_test_hero_elemental",
	};

	/// <summary>combat 侧刻意保持白模的包：只剩 vp_none（5 个投射物已接真实模型）。</summary>
	private static readonly string[] CombatEmptyIds =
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

	[DataTestMethod]
	[DataRow(XlsxFileCombat)]
	[DataRow(XlsxFileCharacters)]
	public void ModelPacks_ReferenceNormalizedAssets_AndScaleIsPositive(string fileName)
	{
		string[] expectedIds = fileName == XlsxFileCombat ? CombatModelIds : CharacterModelIds;
		VisualPackSheet sheet = VisualPackSheet.Read(fileName);

		var problems = new List<string>();
		foreach (string id in expectedIds)
		{
			PackRow? row = sheet.Find(id);
			if (row is null)
			{
				problems.Add(string.Concat(fileName, " 的 VisualPacks 缺少包 '", id, "'（Id 列找不到，期望存在）"));
				continue;
			}

			string modelPath = sheet.Cell(row, "ModelPath");
			if (!modelPath.StartsWith(ModelPrefix, StringComparison.Ordinal) || !modelPath.EndsWith(ModelSuffix, StringComparison.Ordinal))
			{
				problems.Add(string.Concat(
					fileName, " VisualPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『ModelPath』（", id, "）：期望 '", ModelPrefix, "*.glb'，实际='", modelPath, "'"));
			}

			string scaleText = sheet.Cell(row, "Scale");
			if (!float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) || scale <= 0f)
			{
				problems.Add(string.Concat(
					fileName, " VisualPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『Scale』（", id, "）：期望可解析的正数，实际='", scaleText, "'"));
			}
		}

		Assert.AreEqual(0, problems.Count,
			"VisualPacks 的模型接线有 " + problems.Count.ToString(CultureInfo.InvariantCulture) + " 处不符：\n  "
			+ string.Join("\n  ", problems));
	}

	[TestMethod]
	public void NonModelPacks_StayEmpty()
	{
		var problems = new List<string>();

		// ① combat：只有 vp_none 必须保持没有模型（5 个投射物包已接真实模型）。
		VisualPackSheet combat = VisualPackSheet.Read(XlsxFileCombat);
		foreach (string id in CombatEmptyIds)
		{
			PackRow? row = combat.Find(id);
			if (row is null)
			{
				problems.Add(string.Concat(XlsxFileCombat, " 的 VisualPacks 缺少包 '", id, "'（期望存在且 ModelPath 为空）"));
				continue;
			}
			string modelPath = combat.Cell(row, "ModelPath");
			if (modelPath.Length != 0)
			{
				problems.Add(string.Concat(
					XlsxFileCombat, " VisualPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『ModelPath』（", id, "）：期望为空，实际='", modelPath, "'"));
			}
		}

		// ② characters：不允许出现期望集合之外的包带模型（防止以后误配）。
		var expected = new HashSet<string>(CharacterModelIds, StringComparer.Ordinal);
		VisualPackSheet characters = VisualPackSheet.Read(XlsxFileCharacters);
		foreach (PackRow row in characters.Rows)
		{
			string id = characters.Cell(row, "Id");
			if (expected.Contains(id))
			{
				continue;
			}
			string modelPath = characters.Cell(row, "ModelPath");
			if (modelPath.Length != 0)
			{
				problems.Add(string.Concat(
					XlsxFileCharacters, " VisualPacks 第 ", row.ExcelRow.ToString(CultureInfo.InvariantCulture),
					" 行 『ModelPath』（", id, "）：该包不在期望集合内，期望为空，实际='", modelPath, "'"));
			}
		}

		Assert.AreEqual(0, problems.Count,
			"白模包必须保持为空（combat 侧只有 vp_none，characters 侧仅期望集合外），但有 " + problems.Count.ToString(CultureInfo.InvariantCulture) + " 处不符：\n  "
			+ string.Join("\n  ", problems));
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

	/// <summary><c>VisualPacks</c> 表的解析结果：列名 → 列号 + 数据行（<c>#data</c> 之后）。</summary>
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

			string[][] grid = XlsxReader.Open(path).ReadSheet("VisualPacks");
			Assert.IsTrue(grid.Length > 0, "表 'VisualPacks' 是空的。");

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

			Assert.IsTrue(inData, "表 'VisualPacks' 里找不到 '#data' 标记行（四行表头规约被破坏了）。");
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
				throw new AssertFailedException("表 'VisualPacks' 缺少列 '" + columnName + "'（表头漂移）。");
			}
			return column < row.Cells.Length ? row.Cells[column] : string.Empty;
		}
	}
}
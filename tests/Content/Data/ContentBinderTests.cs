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
/// 「内容数据层」的验收用例：<c>combat.xlsx</c> → 运行期 <see cref="WeaponContract"/> /
/// <see cref="ProjectileContract"/> 等。
/// <para>
/// <b>T197 起 <c>Objects</c> 表已删除</b>：武器 / 子弹 / 特效各自就是内容表的一行，
/// 不再有「物件原型」这一层。本文件因此只保留「武器 → 子弹」的引用解析与数值绑定用例；
/// 原来基于 Objects 的位矩阵 / 外观包 / 重复 id 用例随表一起删除。
/// </para>
/// <para>
/// <b>为什么这些用例读真 xlsx 而不是手写内容</b>：本任务的核心承诺是「策划改表 → 运行时对象随之改变」。
/// 每个用例都从 <c>data/excel/*.xlsx</c> 出发，改一格就重新绑定，于是"改表即生效"是被证明的而不是被声称的。
/// </para>
/// </summary>
[TestClass]
public sealed class ContentBinderTests
{
	/// <summary>仓库里真表的位置（相对测试输出目录向上找到仓库根）。</summary>
	private static string ExcelRoot => Path.Combine(RepositoryRoot(), "data", "excel");

	private static string CombatPath => Path.Combine(ExcelRoot, "combat.xlsx");

	// ─────────────────────────────────────────────────────────────
	// 1. 读表器：业务表都能读出来
	// ─────────────────────────────────────────────────────────────

	/// <summary>XlsxReader 能读出 combat.xlsx 的业务表，且表头与数据行在真实行号上。</summary>
	[TestMethod]
	public void XlsxReader_ReadsAllBusinessSheetsOfCombatWorkbook()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);

		string[] expected = { "Weapons", "Projectiles", "Effects", "ArtPacks" };
		for (int i = 0; i < expected.Length; i++)
		{
			Assert.IsTrue(reader.HasSheet(expected[i]), "combat.xlsx 缺少 Sheet '" + expected[i] + "'。");
			ContentTable table = ReadTable(reader, expected[i]);
			Assert.IsTrue(table.Rows.Count > 0, "Sheet '" + expected[i] + "' 没有数据行。");
			Assert.IsTrue(table.Columns.Count > 0, "Sheet '" + expected[i] + "' 没有表头。");
			// 四行表头 + #data 标记 = 数据从第 6 行起（docs/rules/04 §5.2）。
			Assert.AreEqual(6, table.Rows[0].RowNumber, "Sheet '" + expected[i] + "' 的数据应从 Excel 第 6 行开始。");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// 2. 真实表全量绑定：零外键缺失
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 绑定真 <c>combat.xlsx</c>：0 外键缺失（任何一处引用拼错都会在这里抛中文异常），
	/// 并且武器 / 子弹与表里的行数一致。
	/// </summary>
	[TestMethod]
	public void Binder_BindsRealWorkbookWithoutForeignKeyMisses()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable weapons = ReadTable(reader, "Weapons");
		ContentTable projectiles = ReadTable(reader, "Projectiles");

		ContentSet set = ContentBinder.BuildFrom(weapons, projectiles);

		Assert.AreEqual(weapons.Rows.Count, set.Index.WeaponCount, "武器数应与 Weapons 表数据行数一致。");
		Assert.AreEqual(projectiles.Rows.Count, set.Index.ProjectileCount, "子弹数应与 Projectiles 表数据行数一致。");

		// 每个子弹都要能从 id 走回自己的槽位，再取回同一个 Def。
		for (int i = 0; i < projectiles.Rows.Count; i++)
		{
			string id = projectiles.Rows[i].Get("Id").Trim();
			int slot = set.Index.ProjectileSlotOf(id);
			Assert.IsTrue(slot >= 0, "子弹 '" + id + "' 在内容索引里找不到槽位。");
			Assert.AreEqual(id, set.Index.GetProjectile(slot)!.DefId, "槽位号与子弹 id 不对应。");
		}
	}

	// ─────────────────────────────────────────────────────────────
	// 3. 契约：武器把数值列解析成 float
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// T147 数据扁平化后真表无规则值表达式：<c>rifle_202</c> 的 FireInterval / BaseDamage
	/// 都是字面量，应直接绑成 float 并保留原值；T211 起另有 Rarity 枚举列与 Affixes 列表列。
	/// </summary>
	[TestMethod]
	public void WeaponContract_BindsFlattenedNumbersAsFloats()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable weapons = ReadTable(reader, "Weapons");
		ContentSet set = BuildRealSet();
		int slot = set.Index.WeaponSlotOf("rifle_202");
		Assert.IsTrue(slot >= 0, "rifle_202 应存在于 Weapons 表。");
		WeaponContract rifle = set.Index.GetWeapon(slot)!;

		Assert.AreEqual("rifle_202", rifle.DefId, "武器 DefId 应与表里 Id 一致。");
		Assert.AreEqual(12f, rifle.BaseDamage, "BaseDamage 字面量 12 应保留原值。");
		Assert.AreEqual(0.14f, rifle.FireInterval, "FireInterval 字面量 0.14 应保留原值。");
		Assert.AreEqual(Rarity.Common, rifle.Rarity, "Rarity 列应绑成枚举（真表 rifle_202 为 Common）。");
		Assert.AreEqual("item.rifle_202", rifle.DisplayKey, "DisplayKey 列应原样读进契约。");
		Assert.AreEqual(1f, rifle.FireRateMul, "FireRateMul 字面量 1.0 应保留原值。");
		Assert.AreEqual("rifle_202_stats", rifle.StatPackageId,
			"T242：Weapons.BasePackage 应绑进契约（真表 rifle_202 = rifle_202_stats）。");

		// ProjectileRef 现在指向 Projectiles.Id（T197：不再经过 Objects 这层）。
		Assert.AreEqual("proj_bullet_102", rifle.ProjectileRef.Id,
			"rifle_202 的 ProjectileRef 应解析到 Projectiles.Id = proj_bullet_102。");

		// ArtPack 逐字来自本行（可选列；缺列 = 空串）。
		ContentRow row = FindRow(weapons, "rifle_202");
		Assert.AreEqual(OptionalCell(row, "ArtPack"), rifle.ArtPack, "ArtPack 列应原样读进契约。");
	}

	// ─────────────────────────────────────────────────────────────
	// 4. 契约：子弹以 Projectiles.Id 为主键
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// <c>proj_bullet_102</c> 的运动学枚举列必须绑成期望值，且契约主键就是 Projectiles.Id
	/// （T197：引用列与契约主键口径一致，否则 ContentIndex.ProjectileSlotOf 恒返回 NoneSlot）。
	/// </summary>
	[TestMethod]
	public void ProjectileContract_UsesProjectilesIdAsPrimaryKey()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");
		ContentSet set = BuildRealSet();

		int slot = set.Index.ProjectileSlotOf("proj_bullet_102");
		Assert.IsTrue(slot >= 0, "proj_bullet_102 应存在于 Projectiles 表。");
		ProjectileContract bullet = set.Index.GetProjectile(slot)!;

		Assert.AreEqual("proj_bullet_102", bullet.DefId, "子弹 DefId 应等于 Projectiles.Id。");
		Assert.AreEqual(ProjectileMotionKind.Straight, bullet.Motion, "Motion 列应绑成枚举。");
		Assert.AreEqual(0.05f, bullet.Radius, "Radius 列应绑成 float（真表 proj_bullet_102 为 0.05）。");
		Assert.AreEqual("proj.bullet_102", bullet.DisplayKey, "DisplayKey 列应原样读进契约。");

		ContentRow row = FindRow(projectiles, "proj_bullet_102");
		Assert.AreEqual(OptionalCell(row, "ArtPack"), bullet.ArtPack, "ArtPack 列应原样读进契约。");
	}

	// ─────────────────────────────────────────────────────────────
	// 4b. T211：Weapons.Affixes 列表 / 非法 Rarity
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// T211：<c>Weapons.Affixes</c> 是逗号分隔的 AffixId 列表，绑定后应逐项解析出来。
	/// </summary>
	[TestMethod]
	public void WeaponContract_ParsesAffixesList()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");
		ContentTable weapons = Mutate(
			ReadTable(reader, "Weapons"), "rifle_202", "Affixes", "affix_test_a,affix_test_b");
		ContentTable affixes = BuildAffixTable("affix_test_a", "affix_test_b");

		ContentSet set = ContentBinder.BuildFrom(weapons, projectiles, affixes: affixes);
		WeaponContract rifle = set.Index.GetWeapon(set.Index.WeaponSlotOf("rifle_202"))!;

		CollectionAssert.AreEqual(
			new[] { "affix_test_a", "affix_test_b" },
			new List<string>(rifle.AffixIds),
			"Affixes 列应按逗号拆成列表，顺序与表里一致。");
	}

	/// <summary>T211：Rarity 是枚举列，非法成员必须在装配期抛中文异常（不能静默落到 default）。</summary>
	[TestMethod]
	public void WeaponContract_InvalidRarity_Throws()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");
		ContentTable broken = Mutate(ReadTable(reader, "Weapons"), "rifle_202", "Rarity", "NotARarity");

		ContentException ex = Assert.ThrowsExactly<ContentException>(
			() => ContentBinder.BuildFrom(broken, projectiles));

		Assert.IsTrue(ex.Message.Contains("Rarity", StringComparison.Ordinal),
			"报错应点名 Rarity，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("NotARarity", StringComparison.Ordinal),
			"报错应回显原文，实际：" + ex.Message);
	}

	// ─────────────────────────────────────────────────────────────
	// 5. 「策划改表 → 运行时改变」闭环
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 改一格 <c>BaseDamage</c> 后重新绑定，<see cref="WeaponContract.Damage"/> 跟着变。
	/// <para>
	/// 这是本任务最重要的一条：它证明数值<u>没有</u>被编译器内联成常量，读路径确实走了绑定产物。
	/// </para>
	/// </summary>
	[TestMethod]
	public void DesignerEdit_ChangesBoundWeaponDamage()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");

		// 把 rifle_202 的 BaseDamage 从 12 改成 42。
		ContentTable edited = Mutate(ReadTable(reader, "Weapons"), "rifle_202", "BaseDamage", "42");

		ContentSet before = ContentBinder.BuildFrom(ReadTable(reader, "Weapons"), projectiles);
		ContentSet after = ContentBinder.BuildFrom(edited, projectiles);

		float damageBefore = before.Index.GetWeapon(before.Index.WeaponSlotOf("rifle_202"))!.BaseDamage;
		float damageAfter = after.Index.GetWeapon(after.Index.WeaponSlotOf("rifle_202"))!.BaseDamage;

		Assert.AreEqual(12f, damageBefore, "改表前 rifle_202 的 BaseDamage 应为 12。");
		Assert.AreEqual(42f, damageAfter, "改表后 rifle_202 的 BaseDamage 应为 42（绑定器必须读表而不是读常量）。");
		Assert.AreNotEqual(damageBefore, damageAfter, "改一格表应改变运行时数值。");
	}

	// ─────────────────────────────────────────────────────────────
	// 6. 错误路径：外键缺失 / 列名拼错
	// ─────────────────────────────────────────────────────────────

	/// <summary>外键拼错：报错必须同时点名两张表与缺失的 id，否则策划不知道去哪儿改。</summary>
	[TestMethod]
	public void MissingForeignKey_ThrowsExceptionNamingBothTables()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");

		// rifle_202 的 ProjectileRef 指向不存在的子弹。
		ContentTable broken = Mutate(ReadTable(reader, "Weapons"), "rifle_202", "ProjectileRef", "proj_does_not_exist");

		ContentException ex = Assert.ThrowsExactly<ContentException>(
			() => ContentBinder.BuildFrom(broken, projectiles));

		Assert.IsTrue(ex.Message.Contains("proj_does_not_exist", StringComparison.Ordinal),
			"报错应点名缺失的目标 id，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("Weapons", StringComparison.Ordinal),
			"报错应点名来源表 Weapons，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("Projectiles", StringComparison.Ordinal),
			"报错应点名目标表 Projectiles，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("外键", StringComparison.Ordinal),
			"报错应说明是外键问题，实际：" + ex.Message);
	}

	/// <summary>数值列写坏（<c>'abc'</c>）：报错必须带"表名 行号 列名 原文"。</summary>
	[TestMethod]
	public void MalformedRuleValue_ReportsTableRowColumnAndText()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		ContentTable projectiles = ReadTable(reader, "Projectiles");

		ContentTable broken = Mutate(ReadTable(reader, "Weapons"), "rifle_202", "FireInterval", "abc");

		ContentException ex = Assert.ThrowsExactly<ContentException>(
			() => ContentBinder.BuildFrom(broken, projectiles));

		Assert.IsTrue(ex.Message.Contains("Weapons", StringComparison.Ordinal), "报错应含表名，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("行", StringComparison.Ordinal), "报错应含行号，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("FireInterval", StringComparison.Ordinal), "报错应含列名，实际：" + ex.Message);
		Assert.IsTrue(ex.Message.Contains("abc", StringComparison.Ordinal), "报错应含原文，实际：" + ex.Message);
	}

	// ─────────────────────────────────────────────────────────────
	// 7. 读路径零分配
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 热路径读取（索引 Get）在稳定状态下<u>不分配</u>：
	/// 这正是"表里的字符串在装配期全部翻成 int 槽位"的意义所在。
	/// </summary>
	[TestMethod]
	public void HotPathReads_AllocateZeroBytes()
	{
		ContentSet set = BuildRealSet();
		int projectileSlot = set.Index.ProjectileSlotOf("proj_bullet_102");
		int weaponSlot = set.Index.WeaponSlotOf("rifle_202");

		// 预热：JIT 与首次访问的分配都在测量前完成。
		for (int i = 0; i < 100; i++)
		{
			GC.KeepAlive(set.Index.GetProjectile(projectileSlot));
			GC.KeepAlive(set.Index.GetWeapon(weaponSlot));
		}

		long before = GC.GetAllocatedBytesForCurrentThread();
		WeaponContract? weaponSink = null;
		ProjectileContract? projectileSink = null;
		for (int i = 0; i < 10000; i++)
		{
			weaponSink = set.Index.GetWeapon(weaponSlot);
			projectileSink = set.Index.GetProjectile(projectileSlot);
		}
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreEqual(0L, allocated, "热路径读取分配了 " + allocated.ToString(CultureInfo.InvariantCulture) + " 字节。");
		Assert.AreNotEqual(null, weaponSink, "循环不应被优化掉。");
		Assert.AreNotEqual(null, projectileSink, "循环不应被优化掉。");
		GC.KeepAlive(weaponSink);
		GC.KeepAlive(projectileSink);
	}

	// ─────────────────────────────────────────────────────────────
	// 辅助
	// ─────────────────────────────────────────────────────────────

	private static ContentSet BuildRealSet()
	{
		XlsxReader reader = XlsxReader.Open(CombatPath);
		return ContentBinder.BuildFrom(
			ReadTable(reader, "Weapons"),
			ReadTable(reader, "Projectiles"));
	}

	/// <summary>按 Id 找一行；找不到返回一个空行会断言失败。</summary>
	private static ContentRow FindRow(ContentTable table, string id)
	{
		for (int i = 0; i < table.Rows.Count; i++)
		{
			if (string.Equals(table.Rows[i].Get("Id").Trim(), id, StringComparison.Ordinal))
			{
				return table.Rows[i];
			}
		}
		Assert.Fail("表 '" + table.Name + "' 里找不到 id '" + id + "' 的行。");
		return null!;
	}

	/// <summary>可选列：缺列与空值都返回空串（与 ContentBinder.OptionalCell 同口径）。</summary>
	private static string OptionalCell(ContentRow row, string column) =>
		row.Has(column) ? row.Get(column).Trim() : string.Empty;

	/// <summary>造一张最小 Affixes 表（ModifyStat/Passive），供 Weapons.Affixes 引用解析。</summary>
	private static ContentTable BuildAffixTable(params string[] affixIds)
	{
		string[] columns =
		{
			"AffixId", "ActionKind", "Trigger", "StatId", "Value", "Target",
			"ConditionTags", "CooldownSeconds", "MaxTriggers", "Priority", "Note",
		};
		var rows = new List<ContentRow>(affixIds.Length);
		for (int i = 0; i < affixIds.Length; i++)
		{
			var cells = new Dictionary<string, string>(StringComparer.Ordinal);
			for (int c = 0; c < columns.Length; c++)
			{
				cells[columns[c]] = string.Empty;
			}
			cells["AffixId"] = affixIds[i];
			cells["ActionKind"] = "ModifyStat";
			cells["Trigger"] = "Passive";
			cells["StatId"] = "Hp";
			cells["Value"] = "1";
			rows.Add(new ContentRow("Affixes", i + 6, cells));
		}
		return new ContentTable("Affixes", columns, rows);
	}

	/// <summary>
	/// 把 xlsx 的一张 Sheet 转成 <see cref="ContentTable"/>：第 1 行是字段名，第 6 行起是数据。
	/// <para>跳过 <c>#data</c> 标记行与四行表头（docs/rules/04 §5.2），行号保留 Excel 真实行号。</para>
	/// </summary>
	private static ContentTable ReadTable(XlsxReader reader, string sheetName)
	{
		string[][] grid = reader.ReadSheet(sheetName);
		var columns = new List<string>();
		if (grid.Length > 0)
		{
			for (int c = 0; c < grid[0].Length; c++)
			{
				string name = grid[0][c].Trim();
				if (name.Length > 0)
				{
					columns.Add(name);
				}
			}
		}

		var rows = new List<ContentRow>();
		for (int r = DataStartRowIndex; r < grid.Length; r++)
		{
			string[] line = grid[r];
			bool any = false;
			for (int c = 0; c < line.Length; c++)
			{
				if (!string.IsNullOrWhiteSpace(line[c]))
				{
					any = true;
					break;
				}
			}
			if (!any)
			{
				continue;
			}

			var cells = new Dictionary<string, string>(StringComparer.Ordinal);
			for (int c = 0; c < columns.Count && c < line.Length; c++)
			{
				cells[columns[c]] = line[c] ?? string.Empty;
			}
			rows.Add(new ContentRow(sheetName, r + 1, cells));
		}
		return new ContentTable(sheetName, columns, rows);
	}

	/// <summary>
	/// 复制一张表并改一格：返回新表，原表不动（"改表后重新绑定"的闭环靠它构造）。
	/// </summary>
	private static ContentTable Mutate(ContentTable table, string rowId, string column, string newValue)
	{
		var rows = new List<ContentRow>(table.Rows.Count);
		bool touched = false;
		for (int i = 0; i < table.Rows.Count; i++)
		{
			ContentRow row = table.Rows[i];
			if (!touched && string.Equals(row.Get("Id").Trim(), rowId, StringComparison.Ordinal))
			{
				var cells = new Dictionary<string, string>(StringComparer.Ordinal);
				for (int c = 0; c < table.Columns.Count; c++)
				{
					string name = table.Columns[c];
					cells[name] = string.Equals(name, column, StringComparison.Ordinal) ? newValue : row.Get(name);
				}
				rows.Add(new ContentRow(table.Name, row.RowNumber, cells));
				touched = true;
				continue;
			}
			rows.Add(row);
		}
		Assert.IsTrue(touched, "辅助方法 Mutate 没找到 id '" + rowId + "' 的行。");
		return new ContentTable(table.Name, table.Columns, rows);
	}

	/// <summary>数据行在 <see cref="XlsxReader.ReadSheet"/> 网格里的 0 起始下标（跳过 4 行表头 + #data）。</summary>
	private const int DataStartRowIndex = 5; // arch-ok: 四行表头 + #data 标记行，docs/rules/04 §5.2 表格式

	/// <summary>从测试输出目录向上找到含 <c>data/excel</c> 的仓库根。</summary>
	private static string RepositoryRoot()
	{
		DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null)
		{
			if (Directory.Exists(Path.Combine(dir.FullName, "data", "excel")))
			{
				return dir.FullName;
			}
			dir = dir.Parent;
		}
		throw new DirectoryNotFoundException("从 '" + AppContext.BaseDirectory + "' 向上找不到含 data/excel 的仓库根。");
	}
}
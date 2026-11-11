using System;
using System.Collections.Generic;
using System.IO;
using Game.Core.Content;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data;

/// <summary>
/// <b>combat 内容镜像 ↔ 真 <c>combat.xlsx</c> 的逐单元格比对</b>（ARCHITECTURE §26.11 A'）。
/// <para>
/// <b>为什么这条用例是 A' 成立的前提</b>：运行期不能读 <c>.xlsx</c>（§4.8 第 1 条），而
/// <c>data/generated/</c> 至今不存在（§4.1），所以 <c>CombatContentTableData</c> 是 combat 表在运行期
/// 的**内置镜像**。镜像与真表之间如果没有机器可查的一致性，它就是**第二份会漂移的真源** ——
/// 正是本轮要消灭的东西。`CharacterContentSet` 之所以能这么活下来，全靠
/// <c>CharacterXlsxParityTests</c> 逐字段钉住；combat 侧必须有等价的一份。
/// </para>
/// <para>
/// <b>判据</b>：**任何一个单元格改了而镜像没跟上 ⇒ 用例红**。比对的是
/// 「真 xlsx 解析出的字符串网格」与「镜像数据字面量」，逐表、逐行、逐列、逐字符串。
/// 另外再从两边各走一次 <see cref="ContentBinder.BuildFrom"/>，比对绑定结果的
/// 物件数 / 武器数 / 子弹数 / 每个物件的能力位与外观槽位 —— 光比字符串不够，
/// 绑定路径本身出错（列名漂移）时字符串可以一模一样。
/// </para>
/// </summary>
[TestClass]
public sealed class CombatContentParityTests
{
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

    /// <summary>四张表的名字（与 Sheet 名一致）。</summary>
    private static readonly string[] Sheets = { "Tags", "Objects", "Weapons", "Projectiles" };

    // ─────────────────────────────────────────────────────────────
    // ① 逐单元格比对：真 xlsx ↔ 镜像字面量
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    [DataRow("Tags")]
    [DataRow("Objects")]
    [DataRow("Weapons")]
    [DataRow("Projectiles")]
    public void CombatMirror_MatchesRealXlsx_CellByCell(string sheet)
    {
        string path = CombatXlsxPath();
        Assert.IsTrue(File.Exists(path), "找不到真表 '" + path + "'：镜像比对没有基准。");

        using XlsxGrid xlsx = XlsxGrid.Open(path);
        string[] realColumns = xlsx.Columns(sheet);
        List<string[]> realRows = xlsx.DataRows(sheet);

        (string[] mirrorColumns, string[][] mirrorRows) = MirrorOf(sheet);

        // ① 列清单必须一字不差（列名漂移会让绑定器读错列，而字符串行可以看起来完全正常）。
        CollectionAssert.AreEqual(realColumns, mirrorColumns,
            "表 '" + sheet + "' 的列清单与镜像不一致（真表改了表头，镜像没跟上）。");

        // ② 行数一致。
        Assert.AreEqual(realRows.Count, mirrorRows.Length,
            "表 '" + sheet + "' 的数据行数不一致（真表 " + realRows.Count + " 行，镜像 " + mirrorRows.Length + " 行）。");

        // ③ 逐单元格比对：把差异**一次性全列出来**，而不是第一处就断（改表的人要一次看到全部漏改的格子）。
        var mismatches = new List<string>();
        for (int r = 0; r < realRows.Count; r++)
        {
            string[] real = realRows[r];
            string[] mirror = mirrorRows[r];
            if (real.Length != mirror.Length)
            {
                mismatches.Add(string.Concat(
                    sheet, " 第 ", (r + 6).ToString(), " 行列数 ", real.Length.ToString(),
                    " vs 镜像 ", mirror.Length.ToString()));
                continue;
            }
            for (int c = 0; c < real.Length; c++)
            {
                string a = real[c] ?? string.Empty;
                string b = mirror[c] ?? string.Empty;
                if (!string.Equals(a, b, StringComparison.Ordinal) && !SameNumber(a, b))
                {
                    mismatches.Add(string.Concat(
                        sheet, " 第 ", (r + 6).ToString(), " 行 『", realColumns[c], "』：真表='", a, "' 镜像='", b, "'"));
                }
            }
        }

        Assert.AreEqual(0, mismatches.Count,
            "表 '" + sheet + "' 有 " + mismatches.Count.ToString() + " 处单元格与镜像不一致（改了 xlsx 就要同步 CombatContentTableData.cs）：\n  "
            + string.Join("\n  ", mismatches));
    }

    private static (string[] Columns, string[][] Rows) MirrorOf(string sheet) => sheet switch
    {
        "Tags" => (CombatContentTableData.TagsColumns, CombatContentTableData.TagsRows),
        "Objects" => (CombatContentTableData.ObjectsColumns, CombatContentTableData.ObjectsRows),
        "Weapons" => (CombatContentTableData.WeaponsColumns, CombatContentTableData.WeaponsRows),
        "Projectiles" => (CombatContentTableData.ProjectilesColumns, CombatContentTableData.ProjectilesRows),
        _ => throw new AssertFailedException("未知的 Sheet：'" + sheet + "'（新增表时必须同时更新本用例）。"),
    };

    /// <summary>
    /// 两个单元格是否表示**同一个数**（数值列专用）。
    /// <para>
    /// <b>为什么需要它</b>：Excel 存的是 IEEE-754 双精度，同一个"0.07"在 xlsx 的 XML 里可能是
    /// <c>0.07000000000000001</c>；而镜像里写的是人能读懂的 <c>0.07</c>。两者是**同一个数**，
    /// 逐字符比对会把它误报成"漏改"。判据用 <c>double.TryParse</c> + 位相等（不是容差：
    /// 数值列要么完全一样，要么就是数据被改了 —— 容差会让"0.07 改成 0.0700001"漏过去）。
    /// </para>
    /// <para>非数值（或任一侧不是合法数值）时返回 <c>false</c>，按字符串差异处理。</para>
    /// </summary>
    private static bool SameNumber(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return false;
        }
        if (!double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x)
            || !double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double y))
        {
            return false;
        }
        return x.Equals(y);
    }

    // ─────────────────────────────────────────────────────────────
    // ② 绑定结果比对：两边各绑一次，核对结构性结果
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>绑定结果必须一致</b>：从真 xlsx 与从镜像各走一次 <see cref="ContentBinder.BuildFrom"/>，
    /// 物件 / 武器 / 子弹的数量、每个物件的 Id、能力位、受击尺寸、外观槽位必须逐项相同。
    /// <para>
    /// 为什么在"逐单元格"之外还要这一条：字符串一致**不代表**绑定路径正确 —— 若两张表的列名被同时改错
    /// （例如都写成 <c>ObjectId</c>），字符串比对全绿，但绑定器读到的是错误的列。
    /// </para>
    /// </summary>
    [TestMethod]
    public void CombatMirror_BindsToTheSameContentSet_AsRealXlsx()
    {
        using XlsxGrid xlsx = XlsxGrid.Open(CombatXlsxPath());

        ContentSet fromXlsx = ContentBinder.BuildFrom(
            xlsx.ToTable("Tags"), xlsx.ToTable("Objects"), xlsx.ToTable("Weapons"), xlsx.ToTable("Projectiles"));
        ContentSet fromMirror = CombatContentTable.Build().Set;

        Assert.AreEqual(fromXlsx.Index.ObjectCount, fromMirror.Index.ObjectCount, "物件数量必须一致");
        Assert.AreEqual(fromXlsx.Index.WeaponCount, fromMirror.Index.WeaponCount, "武器契约数量必须一致");
        Assert.AreEqual(fromXlsx.Index.ProjectileCount, fromMirror.Index.ProjectileCount, "子弹契约数量必须一致");

        for (int i = 0; i < fromXlsx.Index.ObjectCount; i++)
        {
            ObjectArchetype expected = fromXlsx.Index.GetObject(i)!;
            ObjectArchetype actual = fromMirror.Index.GetObject(i)!;

            Assert.AreEqual(expected.Id, actual.Id, "物件 #" + i + " 的 Id 必须一致");
            Assert.AreEqual(expected.Capabilities, actual.Capabilities,
                "物件 '" + expected.Id + "' 的能力位必须一致（Tags 列改了但镜像没跟上）");
            Assert.AreEqual(expected.VisualSlot, actual.VisualSlot,
                "物件 '" + expected.Id + "' 的外观槽位必须一致");
            Assert.AreEqual(expected.Radius, actual.Radius, 1e-6f, "物件 '" + expected.Id + "' 受击半径必须一致");
            Assert.AreEqual(expected.Height, actual.Height, 1e-6f, "物件 '" + expected.Id + "' 受击高度必须一致");

            // 四个 ContentRef（Weapon/Projectile/Actor/Effect）必须指向同一个目标。
            Assert.AreEqual(expected.WeaponContract?.DefId ?? string.Empty, actual.WeaponContract?.DefId ?? string.Empty,
                "物件 '" + expected.Id + "' 的武器引用必须一致");
            Assert.AreEqual(expected.ProjectileContract?.DefId ?? string.Empty, actual.ProjectileContract?.DefId ?? string.Empty,
                "物件 '" + expected.Id + "' 的子弹引用必须一致");
            Assert.AreEqual(expected.Actor.IsEmpty, actual.Actor.IsEmpty,
                "物件 '" + expected.Id + "' 的角色引用有无必须一致");
            Assert.AreEqual(expected.Effect.IsEmpty, actual.Effect.IsEmpty,
                "物件 '" + expected.Id + "' 的特效引用有无必须一致");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // ③ 运行期索引必须被真正填满（不是"建了个空 Index 就算收口"）
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void CombatContentTable_BuildsRuntimeIndexWithEveryContract()
    {
        CombatContentTable content = CombatContentTable.Build();

        Assert.IsGreaterThan(0, content.Index.ObjectCount, "运行期索引里必须有物件");
        Assert.IsGreaterThan(0, content.Index.WeaponCount, "运行期索引里必须有武器契约");
        Assert.IsGreaterThan(0, content.Index.ProjectileCount, "运行期索引里必须有子弹契约");

        // 生产里真会被用到的那几行必须能按 id 查到槽位号（这也是"ID 链路真的接上了"的最小判据）。
        Assert.IsGreaterThanOrEqualTo(0, content.Index.WeaponSlotOf("pistol_101"), "pistol_101 必须在武器索引里");
        Assert.IsGreaterThanOrEqualTo(0, content.Index.ProjectileSlotOf("bullet_101"), "bullet_101 必须在子弹索引里");
        Assert.IsGreaterThanOrEqualTo(0, content.Index.ObjectSlotOf("player_hero"), "player_hero 必须在物件索引里");

        // 反向：不存在的 id 必须返回 NoneSlot，而不是 0（0 是合法的第一个槽位）。
        Assert.AreEqual(ContentIndex.NoneSlot, content.Index.WeaponSlotOf("no_such_weapon"));
    }

    /// <summary>
    /// 极简 xlsx 网格读取器（**仅测试工程**，复用既有的 <see cref="XlsxReader"/>）。
    /// <para>
    /// 它把「四行表头 + <c>#data</c> 标记 + 数据行」的口径收成三个方法：
    /// 表头取第 1 行，数据行是 <c>#data</c> 之后的所有非空行。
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

        /// <summary>数据行：<c>#data</c> 标记之后，且首列非空。</summary>
        public List<string[]> DataRows(string sheet)
        {
            string[][] grid = _reader.ReadSheet(sheet);
            var rows = new List<string[]>();
            bool inData = false;
            for (int r = 0; r < grid.Length; r++)
            {
                string[] row = grid[r];
                if (!inData)
                {
                    if (row.Length > 0 && string.Equals(row[0], "#data", StringComparison.Ordinal))
                    {
                        inData = true;
                    }
                    continue;
                }
                if (row.Length == 0 || string.IsNullOrEmpty(row[0]) || string.Equals(row[0], "#data", StringComparison.Ordinal))
                {
                    continue;
                }
                rows.Add(row);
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
                    map[columns[c]] = c < rows[r].Length ? rows[r][c] : string.Empty;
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

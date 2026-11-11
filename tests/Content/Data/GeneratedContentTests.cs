using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content.Data
{
    /// <summary>
    /// **生成链回归**（t13 / ARCHITECTURE §4.10）：证明 <c>data/excel/*.xlsx</c> →
    /// <c>data/generated/*.json</c> → <see cref="GeneratedContentSet"/> 这条链真的通，
    /// 并且**失败时要响**（红线 15）。
    /// <para>
    /// 三组验收（与任务书一一对应）：
    /// </para>
    /// <list type="number">
    /// <item><b>生成物能被加载</b>：<see cref="Generated_LoadsEverySheetFromBothWorkbooks"/>；
    /// 外加「版本号 / 格式版本 / 无 BOM / LF / 幂等」四条格式契约。</item>
    /// <item><b>生成物与 xlsx 语义一致</b>：逐表逐行逐列与真 xlsx 比对，**不拿生成物跟生成物比** ——
    /// 真 xlsx 用测试侧独立的 <see cref="XlsxReader"/> 打开（与生成器完全无关的第二条读法）。</item>
    /// <item><b>加载失败/版本不匹配要报错</b>：缺目录、缺文件、版本不符、格式版本不符、未知表、
    /// 带 BOM、非法 JSON —— 七种坏输入全部断言「抛 <see cref="ContentLoadException"/> 且消息含关键信息」，
    /// 绝不接受「返回空内容集」。</item>
    /// </list>
    /// <para>
    /// <b>为什么不直接依赖磁盘上「已经存在」的 <c>data/generated/</c></b>：它是 gitignore 的派生物。
    /// 本组用一个私有临时目录，**每次从真 xlsx 现场生成再加载**，所以：
    /// ① 干净检出即可跑（不需要谁先跑过生成器）；② 顺带把「同一份 xlsx 重跑字节相同」的幂等契约测了；
    /// ③ 坏输入用例不会污染真生成物目录。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class GeneratedContentTests
    {
        private static string? _generatedDirectory;
        private static GeneratedContentSet? _content;

        /// <summary>现场生成的生成物目录（临时目录，整个测试类共用一次）。</summary>
        private static string GeneratedDirectory
        {
            get
            {
                if (_generatedDirectory is null)
                {
                    string directory = Path.Combine(Path.GetTempPath(),
                        "biubiu-generated-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(directory);
                    GeneratedContentTests_Generate(directory);
                    _generatedDirectory = directory;
                }
                return _generatedDirectory;
            }
        }

        private static GeneratedContentSet Content => _content ??= GeneratedContentSet.Load(GeneratedDirectory);

        /// <summary>调用生成器（DSH 自带 Python）把两份 xlsx 渲进指定目录。</summary>
        private static void GeneratedContentTests_Generate(string outDirectory)
        {
            string repoRoot = ProjectRoot();
            string script = Path.Combine(repoRoot, "tools", "data_pipeline", "gen_content_json.py");
            Assert.IsTrue(File.Exists(script), "找不到生成器：" + script);

            string? python = FindPython();
            if (python is null)
            {
                Assert.Inconclusive(string.Concat(
                    "本机找不到带 openpyxl 的 Python，无法现场生成 data/generated。",
                    "ARCHITECTURE §4.8：必须用 DSH 自带 Python（系统版没有 openpyxl）。",
                    "请设置环境变量 DOTNET_TEST_PYTHON 指向 E:\\.dsh\\dsh-runtimes\\dsh-primary-runtime\\dependencies\\python\\python.exe"));
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = python,
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("-B");
            startInfo.ArgumentList.Add(script);
            startInfo.ArgumentList.Add("--out");
            startInfo.ArgumentList.Add(outDirectory);

            using System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo)!;
            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();

            Assert.AreEqual(0, process.ExitCode, string.Concat(
                "生成器退出码非 0（", python, " ", script, " --out ", outDirectory, "）。\n",
                "stdout：", stdout, "\n",
                "stderr：", stderr));
        }

        /// <summary>找带 openpyxl 的 Python：先看环境变量，再试 DSH 自带路径，最后试 PATH 上的 python。</summary>
        private static string? FindPython()
        {
            var candidates = new List<string>();
            string? fromEnvironment = Environment.GetEnvironmentVariable("DOTNET_TEST_PYTHON");
            if (!string.IsNullOrEmpty(fromEnvironment))
            {
                candidates.Add(fromEnvironment);
            }
            // AGENTS.md §6 实测路径：系统 Python 无 openpyxl，DSH 自带的有。
            candidates.Add(@"E:\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe");
            candidates.Add("python");
            candidates.Add("python3");

            foreach (string candidate in candidates)
            {
                if (candidate.Contains(Path.DirectorySeparatorChar) && !File.Exists(candidate))
                {
                    continue;
                }
                try
                {
                    var probe = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = candidate,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    probe.ArgumentList.Add("-c");
                    probe.ArgumentList.Add("import openpyxl");
                    using System.Diagnostics.Process? process = System.Diagnostics.Process.Start(probe);
                    if (process is null)
                    {
                        continue;
                    }
                    process.StandardOutput.ReadToEnd();
                    process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode == 0)
                    {
                        return candidate;
                    }
                }
                catch (Exception)
                {
                    // 候选不存在 / 不可执行：继续试下一个。找不到 ===> Inconclusive（见调用点）。
                }
            }
            return null;
        }

        /// <summary>工程根（含 <c>BiuBiuOrigin.csproj</c> 的那一层）。</summary>
        private static string ProjectRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "BiuBiuOrigin.csproj")))
                {
                    return directory.FullName;
                }
                directory = directory.Parent;
            }
            Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
            return string.Empty;
        }

        /// <summary>真 xlsx 路径（测试侧独立读法，与生成器无关）。</summary>
        private static string XlsxPath(string fileName) =>
            Path.Combine(ProjectRoot(), "data", "excel", fileName);

        /// <summary>
        /// 把真 xlsx 的一张表读成「行 → 列 → 规范化字符串」，**独立于生成器**实现。
        /// <para>
        /// 「规范化」= 去掉首尾空白；数值统一走 <c>InvariantCulture</c> 的 <c>float</c> 往返，
        /// 于是 `1` 与 `1.0` 视为同值（Excel 里同一列可能混着整型与浮点，xlsx 本身不区分）。
        /// 这条口径**故意放宽类型、不放宽取值**：类型是加载器的事（它有 <c>Float</c>/<c>Int</c>），
        /// 而「表里写了什么」必须逐格相同。
        /// </para>
        /// </summary>
        private static List<Dictionary<string, string>> ReadSheetByCell(string fileName, string sheetName)
        {
            XlsxReader reader = XlsxReader.Open(XlsxPath(fileName));
            string[][] grid = reader.ReadSheet(sheetName);
            Assert.IsTrue(grid.Length > 5,
                string.Concat(fileName, "/", sheetName,
                    " 没有数据行（约定：前 4 行表头 + 第 5 行 #data，数据从第 6 行起）"));

            string[] header = grid[0];
            var rows = new List<Dictionary<string, string>>();
            for (int r = 5; r < grid.Length; r++)
            {
                string first = grid[r].Length > 0 ? (grid[r][0] ?? string.Empty).Trim() : string.Empty;
                if (first.Length == 0 || first.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int c = 0; c < header.Length; c++)
                {
                    string key = header[c] == null ? string.Empty : header[c].Trim();
                    if (key.Length == 0)
                    {
                        continue;
                    }
                    row[key] = NormalizeCell(c < grid[r].Length ? grid[r][c] : null);
                }
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>单元格规范化：空 → 空串；数值 → InvariantCulture 浮点往返；其余 → 去空白原样。</summary>
        private static string NormalizeCell(string? raw)
        {
            string text = raw == null ? string.Empty : raw.Trim();
            if (text.Length == 0)
            {
                return string.Empty;
            }
            if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal _))
            {
                double asDouble = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                return asDouble.ToString("R", CultureInfo.InvariantCulture);
            }
            return text;
        }

        /// <summary>`_Meta` 表读成 key → 规范化值。</summary>
        private static Dictionary<string, string> ReadMetaSheet(string fileName)
        {
            XlsxReader reader = XlsxReader.Open(XlsxPath(fileName));
            string[][] grid = reader.ReadSheet(GeneratedContentSchema.MetaSheetName);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int r = 1; r < grid.Length; r++)
            {
                string key = grid[r].Length > 0 ? (grid[r][0] ?? string.Empty).Trim() : string.Empty;
                if (key.Length == 0 || key.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                entries[key] = NormalizeCell(grid[r].Length > 1 ? grid[r][1] : null);
            }
            return entries;
        }

        // ════════════════════════════════════════════════════════════════════════
        // ① 生成物能被加载
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// 生成物能被加载，且**两张 xlsx 的所有表都在**。
        /// <para>
        /// 断言的是「表清单 = xlsx 里的 Sheet 清单」而不是硬编码一串表名：新增一张 Sheet 时，
        /// 本用例自动跟着变绿（规则 7），而不是要人回来补一行 —— 那样迟早忘。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Generated_LoadsEverySheetFromBothWorkbooks()
        {
            GeneratedContentSet content = Content;

            foreach ((string document, string fileName) in new[]
                     {
                         ("characters", "characters.xlsx"),
                         ("combat", "combat.xlsx"),
                     })
            {
                XlsxReader reader = XlsxReader.Open(XlsxPath(fileName));
                var expected = new List<string>(reader.SheetNames);
                expected.Sort(StringComparer.Ordinal);

                var actual = new List<string>(content.SheetNamesOf(document));
                actual.Sort(StringComparer.Ordinal);

                CollectionAssert.AreEqual(expected, actual, string.Concat(
                    "生成物 ", document, ".json 的表清单与 ", fileName, " 的 Sheet 清单不一致。",
                    "生成器按 Sheet 名遍历，两边必须一一对应。"));
            }

            // 至少抽查几张关键表非空 —— 「全空表」也算加载成功，那是假绿。
            foreach ((string document, string sheet) in new[]
                     {
                         ("characters", "Characters"),
                         ("characters", "StatPacks"),
                         ("characters", "SkillLoads"),
                         ("characters", "Weapons"),
                         ("characters", "VariantAssembly"),
                         ("combat", "Tags"),
                         ("combat", "Objects"),
                         ("combat", "Weapons"),
                         ("combat", "Projectiles"),
                     })
            {
                GeneratedContentSheet found = content.RequireSheet(document, sheet);
                Assert.IsGreaterThan(0, found.Count,
                    string.Concat("生成物 ", document, "/", sheet, " 是空的 —— 表存在但没数据，属于坏生成物。"));
            }

            // 「表名 = Sheet 名」是 §4.3 的口径，但**作用域是工作簿**：
            // characters.xlsx 与 combat.xlsx 都带 `_Meta` / `StatPacks` / `VisualPacks`。
            // 本用例顺带钉住这条：跨文档同名的三张表各自独立可查，且内容确实不同（不是复制粘贴）。
            GeneratedContentSheet charactersStatPacks = content.RequireSheet("characters", "StatPacks");
            GeneratedContentSheet combatStatPacks = content.RequireSheet("combat", "StatPacks");
            Assert.AreNotEqual(charactersStatPacks.Count, combatStatPacks.Count,
                "两份 StatPacks 的行数一样 —— 要么是巧合到可疑，要么两张表被接到了同一份数据上。");
        }

        /// <summary>
        /// **版本与格式契约**：生成物的 <c>schemaVersion</c> 必须等于真 xlsx 的 <c>_Meta.SchemaVersion</c>，
        /// 且等于运行期期望值；<c>formatVersion</c> 必须等于运行期支持值。
        /// <para>这条把「生成器 / 真表 / 运行期」三个版本号钉在一起 —— 任意一处单方面 +1 都会红。</para>
        /// </summary>
        [TestMethod]
        public void Generated_SchemaVersionMatchesXlsxMetaAndRuntime()
        {
            GeneratedContentSet content = Content;

            foreach ((string document, string fileName) in new[]
                     {
                         ("characters", "characters.xlsx"),
                         ("combat", "combat.xlsx"),
                     })
            {
                Dictionary<string, string> meta = ReadMetaSheet(fileName);
                Assert.IsTrue(meta.ContainsKey(GeneratedContentSchema.MetaSchemaVersionKey),
                    string.Concat(fileName, "/", GeneratedContentSchema.MetaSheetName, " 里没有 ",
                        GeneratedContentSchema.MetaSchemaVersionKey, " 一行。"));

                string metaText = meta[GeneratedContentSchema.MetaSchemaVersionKey];
                Assert.IsTrue(int.TryParse(metaText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int metaVersion),
                    string.Concat(fileName, " 的 SchemaVersion 不是整数：", metaText));

                Assert.AreEqual(metaVersion, content.SchemaVersions[document], string.Concat(
                    "生成物 ", document, ".json 的 schemaVersion 与 ", fileName, " 的 _Meta.SchemaVersion 不一致。",
                    "生成器不能自己编版本号。"));

                Assert.IsTrue(GeneratedContentSchema.ExpectedSchemaVersions.TryGetValue(document, out int expected),
                    string.Concat("运行期没有登记 ", document, " 的期望 schemaVersion。"));
                Assert.AreEqual(expected, metaVersion, string.Concat(
                    "运行期期望的 ", document, " schemaVersion 是真表的 _Meta.SchemaVersion 不一致：",
                    "表结构变了，C# 读取代码（GeneratedContentSchema.ExpectedSchemaVersions）还没跟上。"));
            }

            // formatVersion 只有生成物里有（它是 JSON 形状的版本，不是 Excel 的）。
            string charactersRaw = File.ReadAllText(Path.Combine(GeneratedDirectory, "characters.json"), Encoding.UTF8);
            using JsonDocument document2 = JsonDocument.Parse(charactersRaw);
            Assert.AreEqual(GeneratedContentSchema.GeneratorFormatVersion,
                document2.RootElement.GetProperty(GeneratedContentSchema.FormatVersionProperty).GetInt32(),
                "生成物的 formatVersion 与 GeneratedContentSchema.GeneratorFormatVersion 不一致。");
        }

        /// <summary>
        /// **幂等契约**（ARCHITECTURE §4.8）：同一份 xlsx 生成两次，字节完全相同；
        /// 且落盘编码是 UTF-8 **无 BOM**、换行是 **LF**。
        /// <para>
        /// 为什么值得一条用例：生成物如果不稳定，`git status` 会永远脏、评审无法看 diff，
        /// 于是「改表 → 重新生成 → 看差异」这条唯一的人工复核路径就断了。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Generated_IsByteIdenticalAcrossRuns_AndUtf8WithoutBom()
        {
            string second = Path.Combine(Path.GetTempPath(), "biubiu-generated-repeat-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(second);
            try
            {
                GeneratedContentTests_Generate(second);

                foreach (string name in new[] { "characters.json", "combat.json" })
                {
                    byte[] first = File.ReadAllBytes(Path.Combine(GeneratedDirectory, name));
                    byte[] again = File.ReadAllBytes(Path.Combine(second, name));
                    Assert.IsTrue(first.AsSpan().SequenceEqual(again), string.Concat(
                        name, " 两次生成的字节不同 —— 生成器不幂等（排序 / 浮点格式化 / 时间戳有一处不稳定）。"));

                    Assert.IsFalse(first.Length >= 3 && first[0] == 0xEF && first[1] == 0xBB && first[2] == 0xBF,
                        name + " 带 UTF-8 BOM；ARCHITECTURE §4.10 D7 要求无 BOM。");
                    Assert.IsFalse(first.AsSpan().IndexOf((byte)'\r') >= 0,
                        name + " 里有 CR；生成物统一用 LF，否则同一份内容在 Windows/Linux 上 hash 不同。");
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(second, recursive: true);
                }
                catch (IOException)
                {
                    // 清理失败不影响断言结果。
                }
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // ② 生成物与 xlsx 语义一致
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// **逐表逐行逐列**比对：生成物 ↔ 真 xlsx。
        /// <para>
        /// 两个方向都查：① 表里有的行，生成物必须有且取值相同；② 生成物有的行，表里必须有
        /// （防「生成器凭空造行」）。行数也要相等 —— 少了行是丢数据，多了行是编数据。
        /// </para>
        /// <para>
        /// <b>这条用例为什么不可省</b>：生成器是 Python、加载器是 C#，两边各有自己的读表实现。
        /// 只测「加载器能读生成器写的东西」等于测「两边一起错」—— 必须有一把**独立的第三方尺子**
        /// （测试侧 <see cref="XlsxReader"/>）同时量住两端。这正是 §4.1.1 那条历史教训的复刻。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Generated_EveryCellMatchesXlsx()
        {
            GeneratedContentSet content = Content;

            foreach ((string document, string fileName) in new[]
                     {
                         ("characters", "characters.xlsx"),
                         ("combat", "combat.xlsx"),
                     })
            {
                XlsxReader reader = XlsxReader.Open(XlsxPath(fileName));
                foreach (string sheetName in reader.SheetNames)
                {
                    GeneratedContentSheet sheet = content.RequireSheet(document, sheetName);
                    string context = string.Concat(fileName, "/", sheetName);

                    if (string.Equals(sheetName, GeneratedContentSchema.MetaSheetName, StringComparison.Ordinal))
                    {
                        Dictionary<string, string> meta = ReadMetaSheet(fileName);
                        GeneratedContentRow metaRow = sheet.Rows[0];
                        foreach (KeyValuePair<string, string> entry in meta)
                        {
                            Assert.IsTrue(metaRow.Has(entry.Key),
                                string.Concat(context, " 的 `_Meta` 缺少键「", entry.Key, "」。"));
                            Assert.AreEqual(entry.Value, NormalizeCell(metaRow.String(entry.Key)), string.Concat(
                                context, " 的 `_Meta.", entry.Key, "` 取值不一致。"));
                        }
                        continue;
                    }

                    List<Dictionary<string, string>> expected = ReadSheetByCell(fileName, sheetName);

                    // ① 行数相同（少了 = 丢行，多了 = 造行）
                    Assert.AreEqual(expected.Count, sheet.Count, string.Concat(
                        context, " 的行数不一致：xlsx ", expected.Count.ToString(CultureInfo.InvariantCulture),
                        " 行，生成物 ", sheet.Count.ToString(CultureInfo.InvariantCulture), " 行。"));

                    // ② 逐行（两侧都按首列排好序，生成器与测试用同一口径：先首列再全列字典序）
                    expected.Sort(CompareRows);
                    var actual = new List<Dictionary<string, string>>(sheet.Count);
                    foreach (GeneratedContentRow row in sheet.Rows)
                    {
                        var cells = new Dictionary<string, string>(StringComparer.Ordinal);
                        foreach (string column in row.Columns)
                        {
                            cells[column] = NormalizeCell(row.String(column));
                        }
                        actual.Add(cells);
                    }
                    actual.Sort(CompareRows);

                    for (int i = 0; i < expected.Count; i++)
                    {
                        Dictionary<string, string> want = expected[i];
                        Dictionary<string, string> got = actual[i];
                        string id = want.TryGetValue(sheet.Columns.Count > 0 ? sheet.Columns[0] : "Id", out string? v)
                            ? v : string.Empty;
                        foreach (KeyValuePair<string, string> cell in want)
                        {
                            Assert.IsTrue(got.ContainsKey(cell.Key),
                                string.Concat(context, " 第 ", (i + 1).ToString(CultureInfo.InvariantCulture),
                                    " 行（", id, "）缺列「", cell.Key, "」。"));
                            Assert.AreEqual(cell.Value, got[cell.Key], string.Concat(
                                context, " 第 ", (i + 1).ToString(CultureInfo.InvariantCulture),
                                " 行（", id, "）列「", cell.Key, "」不一致：",
                                "xlsx =「", cell.Value, "」，生成物 =「", got[cell.Key], "」。"));
                        }
                        Assert.AreEqual(want.Count, got.Count, string.Concat(
                            context, " 第 ", (i + 1).ToString(CultureInfo.InvariantCulture),
                            " 行（", id, "）的列数不一致：xlsx ", want.Count.ToString(CultureInfo.InvariantCulture),
                            " 列，生成物 ", got.Count.ToString(CultureInfo.InvariantCulture), " 列。"));
                    }
                }
            }
        }

        /// <summary>行的全列字典序比较（与生成器 <c>read_sheet</c> 的 <c>_sort_key</c> 同口径）。</summary>
        private static int CompareRows(Dictionary<string, string> left, Dictionary<string, string> right)
        {
            var leftValues = new List<string>(left.Values);
            var rightValues = new List<string>(right.Values);
            int shared = Math.Min(leftValues.Count, rightValues.Count);
            for (int i = 0; i < shared; i++)
            {
                int order = string.CompareOrdinal(leftValues[i], rightValues[i]);
                if (order != 0)
                {
                    return order;
                }
            }
            return leftValues.Count.CompareTo(rightValues.Count);
        }

        /// <summary>
        /// 生成物里的 <c>Columns</c> 必须与真 xlsx 的第 1 行表头**逐列同名同序**。
        /// <para>
        /// 上一组用例比的是「每行有哪些列」，本组补的是「列序也是信息」——审核要能对着 Excel 看 diff。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Generated_ColumnOrderMatchesXlsxHeaderRow()
        {
            GeneratedContentSet content = Content;

            foreach ((string document, string fileName) in new[]
                     {
                         ("characters", "characters.xlsx"),
                         ("combat", "combat.xlsx"),
                     })
            {
                XlsxReader reader = XlsxReader.Open(XlsxPath(fileName));
                foreach (string sheetName in reader.SheetNames)
                {
                    if (string.Equals(sheetName, GeneratedContentSchema.MetaSheetName, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string[][] grid = reader.ReadSheet(sheetName);
                    var expected = new List<string>();
                    foreach (string? header in grid[0])
                    {
                        string name = header == null ? string.Empty : header.Trim();
                        if (name.Length > 0)
                        {
                            expected.Add(name);
                        }
                    }

                    var actual = new List<string>(content.RequireSheet(document, sheetName).Columns);
                    CollectionAssert.AreEqual(expected, actual, string.Concat(
                        fileName, "/", sheetName, " 的列名/列序与生成物不一致。"));
                }
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // ③ 加载失败 / 版本不匹配要报错，而不是静默用空数据（红线 15）
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>目录不存在 → 抛，且消息里给出绝对路径与「怎么生成」。</summary>
        [TestMethod]
        public void Load_MissingDirectory_ThrowsWithHowToGenerate()
        {
            string missing = Path.Combine(Path.GetTempPath(), "biubiu-no-such-dir-" + Guid.NewGuid().ToString("N"));
            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(missing));
            StringAssert.Contains(error.Message, "找不到生成物目录");
            StringAssert.Contains(error.Message, "gen_content_json.py",
                "报错必须告诉人用哪条命令生成，否则看到的人只知道「缺文件」不知道「怎么补」。");
        }

        /// <summary>
        /// 目录在、但某个文件缺失 → 抛（**不**退回「只加载剩下那一半」）。
        /// <para>只加载一半最危险：`characters.json` 在、`combat.json` 不在时，人物能造出来但武器数值全是空。</para>
        /// </summary>
        [TestMethod]
        public void Load_MissingOneFile_ThrowsInsteadOfPartialContent()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, keep: "characters.json");
            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "找不到生成物文件");
            StringAssert.Contains(error.Message, "combat.json");
        }

        /// <summary>空目录（一个文件都没有）→ 抛，绝不返回空内容集。</summary>
        [TestMethod]
        public void Load_EmptyDirectory_ThrowsInsteadOfEmptyContentSet()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, keep: null);
            Assert.ThrowsExactly<ContentLoadException>(() => GeneratedContentSet.Load(sandbox.Path));
        }

        /// <summary>
        /// <c>schemaVersion</c> 不符 → 抛，消息里**两个数字都在**。
        /// <para>
        /// 这是「版本不匹配」的核心用例：报错必须同时给出「生成物是多少」与「运行期支持多少」，
        /// 否则看到的人得自己去翻两处代码才知道差在哪。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Load_SchemaVersionMismatch_ThrowsWithBothNumbers()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, tamper: (name, root) =>
            {
                if (name != "characters.json")
                {
                    return;
                }
                root[GeneratedContentSchema.SchemaVersionProperty] = JsonSerializer.SerializeToElement(999);
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "表结构版本不匹配");
            StringAssert.Contains(error.Message, "999");
            StringAssert.Contains(error.Message,
                GeneratedContentSchema.ExpectedSchemaVersions["characters"].ToString(CultureInfo.InvariantCulture));
        }

        /// <summary><c>formatVersion</c> 不符（生成器改了 JSON 形状）→ 抛。</summary>
        [TestMethod]
        public void Load_FormatVersionMismatch_Throws()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, tamper: (name, root) =>
            {
                if (name != "combat.json")
                {
                    return;
                }
                root[GeneratedContentSchema.FormatVersionProperty] = JsonSerializer.SerializeToElement(999);
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "生成物格式版本不匹配");
        }

        /// <summary>
        /// 未知根属性 → 抛（ADR D6）。
        /// <para>静默忽略新字段 = 数据被悄悄丢掉；那是红线 13「数据列无运行期读取方」的变体。</para>
        /// </summary>
        [TestMethod]
        public void Load_UnknownRootProperty_ThrowsWhenLoadAndWhenFind()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, tamper: (name, root) =>
            {
                if (name != "characters.json")
                {
                    return;
                }
                root["surpriseColumn"] = JsonSerializer.SerializeToElement("谁加的？");
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "surpriseColumn");
        }

        /// <summary>
        /// 行里出现列清单没声明的列 → 抛（生成物自相矛盾，拒绝加载）。
        /// <para>这比「忽略那一列」安全：说明生成器的 <c>columns</c> 与 <c>rows</c> 两条写出路径分叉了。</para>
        /// </summary>
        [TestMethod]
        public void Load_RowCellOutsideColumns_Throws()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, tamper: (name, root) =>
            {
                if (name != "combat.json")
                {
                    return;
                }
                JsonElement sheets = root[GeneratedContentSchema.SheetsProperty];
                JsonElement tags = sheets.GetProperty("Tags");
                JsonElement firstRow = tags.GetProperty(GeneratedContentSchema.RowsProperty)[0];
                var mutated = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (JsonProperty property in firstRow.EnumerateObject())
                {
                    mutated[property.Name] = property.Value.Clone();
                }
                mutated["GhostColumn"] = "不该存在";

                var rows = new List<Dictionary<string, object?>>();
                foreach (JsonElement row in tags.GetProperty(GeneratedContentSchema.RowsProperty).EnumerateArray())
                {
                    rows.Add(ReferenceEquals(row, firstRow) || row.GetRawText() == firstRow.GetRawText()
                        ? mutated
                        : ToDictionary(row));
                }

                var rebuilt = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [GeneratedContentSchema.ColumnsProperty] = CloneStrings(
                        tags.GetProperty(GeneratedContentSchema.ColumnsProperty)),
                    [GeneratedContentSchema.RowsProperty] = rows,
                };
                ReplaceSheet(root, "Tags", rebuilt);
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "GhostColumn");
        }

        /// <summary>
        /// 带 BOM 的生成物 → 抛。
        /// <para>
        /// 为什么单独一条：BOM 是「有人拿别的工具重写过这个文件」的指纹。
        /// 若 <c>JsonDocument</c> 恰好能容错吞掉它，我们就永久失去了这条线索（§4.10 D7）。
        /// </para>
        /// </summary>
        [TestMethod]
        public void Load_FileWithUtf8Bom_Throws()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, rawTransform: (name, bytes) =>
            {
                if (name != "characters.json")
                {
                    return bytes;
                }
                var withBom = new byte[bytes.Length + 3];
                withBom[0] = 0xEF;
                withBom[1] = 0xBB;
                withBom[2] = 0xBF;
                Array.Copy(bytes, 0, withBom, 3, bytes.Length);
                return withBom;
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "BOM");
        }

        /// <summary>非法 JSON → 抛（包装内因，不吞异常）。</summary>
        [TestMethod]
        public void Load_MalformedJson_Throws()
        {
            using var sandbox = new Sandbox(GeneratedDirectory, rawTransform: (name, bytes) =>
            {
                if (name != "combat.json")
                {
                    return bytes;
                }
                return Encoding.UTF8.GetBytes("{ this is not json");
            });

            ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
                () => GeneratedContentSet.Load(sandbox.Path));
            StringAssert.Contains(error.Message, "不是合法 JSON");
        }

        // ════════════════════════════════════════════════════════════════════════
        // ④ 唯一入口（红线 11）：BuildBuiltinV1 不许被非测试代码调用
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// **`BuildBuiltinV1()` 只许被测试调用** —— ARCHITECTURE §4.10.3 的裁定落地成机器判据。
        /// <para>
        /// 它的身份是「测试用兜底 + 生成物对照尺」，不是运行期入口。运行期入口是
        /// <see cref="GeneratedContentSet"/>。一旦有人把兜底副本接回宿主（那就是两套内容来源并存，
        /// 红线 11），本用例立刻红 —— 免得这条裁定只活在文档里、慢慢过期。
        /// </para>
        /// <para>
        /// 扫描口径：`scripts/` 下，**排除** `scripts/data/**`（内容集自己所在层）与
        /// `scripts/host/composition/**`（组合根里纯数据组装，如需读取也算数据层），
        /// 其余全部不许出现调用点。注释里提到它（比如解释为什么不许用）不算违规。
        /// </para>
        /// </summary>
        [TestMethod]
        public void BuildBuiltinV1_IsOnlyCalledFromTests()
        {
            string root = ProjectRoot();
            var offenders = new List<string>();
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "scripts"), "*.cs",
                         SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.StartsWith("scripts/data/", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (string line in File.ReadLines(file))
                {
                    string trimmed = line.TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)
                        || trimmed.StartsWith("///", StringComparison.Ordinal)
                        || trimmed.StartsWith("*", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    if (line.Contains("BuildBuiltinV1(", StringComparison.Ordinal))
                    {
                        offenders.Add(relative + "：" + line.Trim());
                    }
                }
            }

            Assert.AreEqual(0, offenders.Count, string.Concat(
                "ARCHITECTURE §4.10.3 裁定：`CharacterContentSet.BuildBuiltinV1()` 是**测试用兜底副本**，",
                "运行期唯一内容入口是 `GeneratedContentSet`。下面这些非数据层位置又把它接回来了",
                "（= 两套内容来源并存，红线 11）：\n  ", string.Join("\n  ", offenders),
                "\n  → 运行期请改调 GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory())。"));
        }

        // ════════════════════════════════════════════════════════════════════════
        // 沙箱：复制一份真生成物到临时目录，然后按需篡改
        // ════════════════════════════════════════════════════════════════════════

        /// <summary>把一个「坏掉的生成物目录」做成真实文件树，供失败路径用例读取。</summary>
        private sealed class Sandbox : IDisposable
        {
            public Sandbox(
                string source,
                string? keep = "*",
                Action<string, Dictionary<string, JsonElement>>? tamper = null,
                Func<string, byte[], byte[]>? rawTransform = null)
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                    "biubiu-sandbox-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);

                try
                {
                    foreach (string file in Directory.EnumerateFiles(source, "*.json"))
                    {
                        string name = System.IO.Path.GetFileName(file);
                        if (keep != "*" && !string.Equals(name, keep, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        byte[] bytes = File.ReadAllBytes(file);
                        if (rawTransform is not null)
                        {
                            bytes = rawTransform(name, bytes);
                        }
                        else if (tamper is not null)
                        {
                            var root = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                            using (JsonDocument parsed = JsonDocument.Parse(bytes))
                            {
                                foreach (JsonProperty property in parsed.RootElement.EnumerateObject())
                                {
                                    root[property.Name] = property.Value.Clone();
                                }
                            }
                            tamper(name, root);
                            var options = new JsonWriterOptions { Indented = true };
                            using var buffer = new MemoryStream();
                            using (var writer = new Utf8JsonWriter(buffer, options))
                            {
                                writer.WriteStartObject();
                                foreach (KeyValuePair<string, JsonElement> entry in root)
                                {
                                    writer.WritePropertyName(entry.Key);
                                    entry.Value.WriteTo(writer);
                                }
                                writer.WriteEndObject();
                            }
                            bytes = buffer.ToArray();
                        }

                        File.WriteAllBytes(System.IO.Path.Combine(Path, name), bytes);
                    }
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            /// <summary>沙箱目录绝对路径。</summary>
            public string Path { get; }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(Path, recursive: true);
                }
                catch (IOException)
                {
                    // 清理失败不影响断言结果（临时目录由系统兜底）。
                }
            }
        }

        private static Dictionary<string, object?> ToDictionary(JsonElement element)
        {
            var result = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                result[property.Name] = property.Value.Clone();
            }
            return result;
        }

        private static List<string> CloneStrings(JsonElement array)
        {
            var result = new List<string>();
            foreach (JsonElement item in array.EnumerateArray())
            {
                result.Add(item.GetString() ?? string.Empty);
            }
            return result;
        }

        private static void ReplaceSheet(Dictionary<string, JsonElement> root, string sheetName,
            Dictionary<string, object?> rebuilt)
        {
            JsonElement sheets = root[GeneratedContentSchema.SheetsProperty];
            var newSheets = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (JsonProperty property in sheets.EnumerateObject())
            {
                newSheets[property.Name] = string.Equals(property.Name, sheetName, StringComparison.Ordinal)
                    ? rebuilt
                    : ToDictionary(property.Value);
            }
            root[GeneratedContentSchema.SheetsProperty] = JsonSerializer.SerializeToElement(newSheets);
        }
    }
}

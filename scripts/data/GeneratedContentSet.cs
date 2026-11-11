using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Game.Data;

/// <summary>
/// 生成物的**格式契约常量**（`data/generated/*.json`）。ARCHITECTURE §4.10 的唯一数值声明点。
/// <para>
/// <b>为什么单独一个类而不是散在加载器里</b>：生成器（Python）与加载器（C#）两侧都引用同一批
/// 键名与版本号，散着写迟早漂移。原话是「改了 JSON 形状就要 +1 并同步」——只有一处能 +1，
/// 才可能真做到。生成器侧的对应常量在 <c>tools/data_pipeline/gen_content_json.py</c> 顶部
/// （<c>GENERATOR_FORMAT_VERSION</c> / <c>SCHEMA_VERSION_KEY</c>），两侧由
/// <c>GeneratedContentTests</c> 逐值比对。
/// </para>
/// </summary>
public static class GeneratedContentSchema
{
    /// <summary>生成器格式版本（JSON **形状**的版本）。改形状必须 +1 并同步生成器。</summary>
    public const int GeneratorFormatVersion = 1;

    /// <summary>根对象里「Excel 表结构版本」的键（值来自 `_Meta.SchemaVersion`）。</summary>
    public const string SchemaVersionProperty = "schemaVersion";

    /// <summary>根对象里「生成器格式版本」的键。</summary>
    public const string FormatVersionProperty = "formatVersion";

    /// <summary>根对象里「这份生成物来自哪个 xlsx」的键（相对仓库根，POSIX 分隔符）。</summary>
    public const string SourceFileProperty = "sourceFile";

    /// <summary>根对象里「哪一行命令生成的」的键（错误信息里直接告诉人怎么重建）。</summary>
    public const string GeneratorProperty = "generator";

    /// <summary>根对象里「Sheet 名 → 表内容」的键。</summary>
    public const string SheetsProperty = "sheets";

    /// <summary>表内容对象里的列名数组键。</summary>
    public const string ColumnsProperty = "columns";

    /// <summary>表内容对象里的行数组键。</summary>
    public const string RowsProperty = "rows";

    /// <summary>`_Meta` 表里「SchemaVersion」这一项的名字。</summary>
    public const string MetaSchemaVersionKey = "SchemaVersion";

    /// <summary>`_Meta` 表的名字（它的形状与其他表不同，见生成器 <c>read_meta_sheet</c>）。</summary>
    public const string MetaSheetName = "_Meta";

    /// <summary>
    /// 本次运行期支持的 Excel 表结构版本，按生成物文件名分。
    /// <para>
    /// <b>与生成器是同一个数的两个读者</b>：`validate_content_xlsx.py` 的 <c>SCHEMA_VERSIONS</c>
    /// 是构建期的期望值，这里是运行期的期望值；两处必须一致，由 `GeneratedContentTests` 直接
    /// 打开真表与生成物比对（不是 C# 常量与 C# 常量比 —— 那是历史教训，见 §4.1.1）。
    /// </para>
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> ExpectedSchemaVersions =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "characters", 6 },
            { "combat", 2 },
        };
}

/// <summary>
/// 生成物加载失败。**所有失败都是这个类型、都带中文说明、都带绝对路径或具体数字**。
/// <para>
/// <b>为什么不返回 <c>null</c> / 空内容集</b>：红线 15 —— `null` / 空容器不许同时表示
/// 「合法取值」与「未配置」。运行期拿不到内容时必须<u>停</u>，而不是拿空表跑出一个
/// 「人不会动、枪不出弹」的假场景（那是本工程最贵的一类静默失效，见 §4.10）。
/// </para>
/// </summary>
public sealed class ContentLoadException : Exception
{
    /// <summary>构造一条中文失败说明。</summary>
    public ContentLoadException(string message) : base(message)
    {
    }

    /// <summary>构造一条带内因的中文失败说明。</summary>
    public ContentLoadException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>
/// 从一份生成物 JSON **机械投影**出来的一行数据（字符串值 + 原始类型）。
/// <para>
/// <b>为什么加载器不直接用 <c>CharacterContentSet</c></b>：那个类是「运行时仓库的填充器」，
/// 方法签名是**强类型**的（<c>StatId</c> / <c>ActorKind</c> …）。把 JSON 的字符串翻成枚举
/// 这一步是「数据格式 ↔ C# 类型」的接缝，必须单独被测（每个枚举成员都要有实现，红线 14），
/// 所以它落在本文件，而不是埋在 <c>Register*</c> 的调用点里。
/// </para>
/// </summary>
public sealed class GeneratedContentRow
{
    private readonly Dictionary<string, JsonElement> _cells;

    internal GeneratedContentRow(Dictionary<string, JsonElement> cells)
    {
        _cells = cells;
    }

    /// <summary>该行有哪些列（顺序 = 生成物里的列序）。</summary>
    public IEnumerable<string> Columns => _cells.Keys;

    /// <summary>列是否存在且取值非空。</summary>
    public bool Has(string column) =>
        _cells.TryGetValue(column, out JsonElement value) && value.ValueKind != JsonValueKind.Null;

    /// <summary>取字符串列；空值返回 <c>null</c>。</summary>
    public string? String(string column)
    {
        if (!_cells.TryGetValue(column, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
    }

    /// <summary>取字符串列；空值返回 <see cref="string.Empty"/>（表里「空」对运行期就是空串）。</summary>
    public string Text(string column) => String(column) ?? string.Empty;

    /// <summary>取数值列。JSON 数字与数字字符串都接受（Excel 里同一列可能混着两者）。</summary>
    public float Float(string column, string context)
    {
        if (!_cells.TryGetValue(column, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            throw new ContentLoadException(string.Concat(
                context, " 的列「", column, "」为空。空 ≠ 0（tools/data_pipeline/README.md §2 硬规则 4）。"));
        }
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetSingle();
        }
        if (value.ValueKind == JsonValueKind.String
            && float.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
        {
            return parsed;
        }
        throw new ContentLoadException(string.Concat(context, " 的列「", column, "」不是数值：", value.GetRawText()));
    }

    /// <summary>取整数列（同上，数字与数字字符串都接受；小数会被拒绝而不是静默截断）。</summary>
    public int Int(string column, string context)
    {
        if (!_cells.TryGetValue(column, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
        {
            throw new ContentLoadException(string.Concat(context, " 的列「", column, "」为空。"));
        }
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
        {
            return number;
        }
        if (value.ValueKind == JsonValueKind.String
            && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }
        throw new ContentLoadException(string.Concat(context, " 的列「", column, "」不是整数：", value.GetRawText()));
    }
}

/// <summary>生成物里的一张表（`data/generated/*.json` 的 <c>sheets[&lt;表名&gt;]</c>）。</summary>
public sealed class GeneratedContentSheet
{
    private readonly List<GeneratedContentRow> _rows;

    internal GeneratedContentSheet(string name, IReadOnlyList<string> columns, List<GeneratedContentRow> rows)
    {
        Name = name;
        Columns = columns;
        _rows = rows;
    }

    /// <summary>表名（= xlsx 的 Sheet 名，ARCHITECTURE §4.3 的口径）。</summary>
    public string Name { get; }

    /// <summary>列名（顺序 = Excel 里的列序）。</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>数据行（顺序 = 生成器排序后的稳定顺序，不是 Excel 行序）。</summary>
    public IReadOnlyList<GeneratedContentRow> Rows => _rows;

    /// <summary>行数。</summary>
    public int Count => _rows.Count;

    /// <summary>该表是否含某一列（用于「生成器加了列但加载器没读」的机器检查）。</summary>
    public bool HasColumn(string column)
    {
        for (int i = 0; i < Columns.Count; i++)
        {
            if (string.Equals(Columns[i], column, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// **运行期唯一的内容入口**：把 `data/generated/*.json` 读成可查询的、带版本校验的表集合。
/// <para>
/// <b>ADR</b>：形状、加载时机、缺文件/版本不符的语义全部写在 ARCHITECTURE §4.10。
/// 本类的三条纪律：
/// </para>
/// <list type="number">
/// <item><b>绝不静默降级</b>：文件缺失、版本不符、未知列、未知表 —— 一律抛
/// <see cref="ContentLoadException"/>，消息带绝对路径 / 两边数字，够人直接动手修。</item>
/// <item><b>不依赖引擎</b>：本文件在 <c>scripts/data/</c>（不是 <c>scripts/host/</c>），
/// 因此被 <c>tests/BiuBiuOrigin.Tests.csproj</c> 直接编译，可以在**没有 Godot** 的进程里测。</item>
/// <item><b>不读 xlsx</b>：§4.8 铁律。生成物是唯一的输入；xlsx 只被 Python 管线与测试读。</item>
/// </list>
/// <para>
/// <b>表名的作用域 = 工作簿</b>（不是全局）：两份 xlsx 都带 `_Meta`，`StatPacks` / `VisualPacks`
/// 也在两个文件里各有一份（同构但内容不同 —— 前者是角色数值，后者是武器/子弹数值）。
/// 所以查询必须是 <see cref="RequireSheet(string, string)"/> 两段式。
/// 曾经写成「跨文档压平成一张表」，结果加载第一份合法生成物就撞名字 —— 那不是坏数据，
/// 是**契约定错了**：把两个命名空间合并成一个，等于凭空造出一个「重名 = 错误」的新约束。
/// </para>
/// </summary>
public sealed class GeneratedContentSet
{
    /// <summary>文件名主干 → 期望表结构版本（见 <see cref="GeneratedContentSchema"/>）。</summary>
    private static readonly string[] KnownDocuments = { "characters", "combat" };

    private readonly Dictionary<string, Dictionary<string, GeneratedContentSheet>> _documents;

    private GeneratedContentSet(
        string rootDirectory,
        Dictionary<string, Dictionary<string, GeneratedContentSheet>> documents,
        Dictionary<string, int> schemaVersions)
    {
        RootDirectory = rootDirectory;
        _documents = documents;
        SchemaVersions = schemaVersions;
    }

    /// <summary>生成物所在目录（绝对路径；错误信息与诊断输出用）。</summary>
    public string RootDirectory { get; }

    /// <summary>每份生成物读到的 <c>schemaVersion</c>（键 = 文件名主干，如 <c>characters</c>）。</summary>
    public IReadOnlyDictionary<string, int> SchemaVersions { get; }

    /// <summary>已加载的生成物名（如 <c>characters</c> / <c>combat</c>）。</summary>
    public IEnumerable<string> Documents => _documents.Keys;

    /// <summary>某一份生成物里的表名清单。</summary>
    public IReadOnlyCollection<string> SheetNamesOf(string documentName)
    {
        if (!_documents.TryGetValue(documentName, out Dictionary<string, GeneratedContentSheet>? sheets))
        {
            throw new ContentLoadException(string.Concat(
                "生成物「", documentName, "」没有加载。已加载：", DescribeDocuments(),
                "。期望的文件名主干：characters / combat。"));
        }
        return new List<string>(sheets.Keys).AsReadOnly();
    }

    /// <summary>
    /// 按「生成物 + 表名」取表；不存在返回 <c>null</c>。
    /// <para>推荐用 <see cref="RequireSheet(string, string)"/> —— 说得出自己要哪张表，就不该容忍它消失。</para>
    /// </summary>
    public GeneratedContentSheet? Find(string documentName, string sheetName)
    {
        if (string.IsNullOrEmpty(documentName) || string.IsNullOrEmpty(sheetName))
        {
            return null;
        }
        if (!_documents.TryGetValue(documentName, out Dictionary<string, GeneratedContentSheet>? sheets))
        {
            return null;
        }
        return sheets.TryGetValue(sheetName, out GeneratedContentSheet? sheet) ? sheet : null;
    }

    /// <summary>按「生成物 + 表名」取表，**不存在即抛**（报错里列出该生成物现有的表）。</summary>
    public GeneratedContentSheet RequireSheet(string documentName, string sheetName)
    {
        GeneratedContentSheet? sheet = Find(documentName, sheetName);
        if (sheet is not null)
        {
            return sheet;
        }

        if (!_documents.ContainsKey(documentName))
        {
            throw new ContentLoadException(string.Concat(
                "生成物「", documentName, "」没有加载。已加载：", DescribeDocuments(), "。"));
        }

        var names = new List<string>(_documents[documentName].Keys);
        names.Sort(StringComparer.Ordinal);
        throw new ContentLoadException(string.Concat(
            "生成物「", documentName, "」里没有表「", sheetName, "」。它现有：", string.Join(", ", names),
            "。若这是新增的 Sheet，请确认 xlsx 里有它、并重跑 gen_content_json.py。"));
    }

    private string DescribeDocuments()
    {
        var names = new List<string>(_documents.Keys);
        names.Sort(StringComparer.Ordinal);
        return names.Count == 0 ? "（无）" : string.Join(", ", names);
    }

    /// <summary>
    /// **加载入口**：读 <paramref name="directory"/> 下的 <c>characters.json</c> / <c>combat.json</c>。
    /// <para>
    /// 失败语义（ARCHITECTURE §4.10 的 D4~D6）：
    /// <list type="bullet">
    /// <item>目录不存在 / 某个文件不存在 → 抛，消息里给出**绝对路径**与**怎么生成**；</item>
    /// <item><c>schemaVersion</c> 与本运行期期望不符 → 抛，消息里给出**两个数字**；</item>
    /// <item><c>formatVersion</c> 不符 / 未知根属性 / 未知表形状 → 抛；</item>
    /// <item>JSON 语法错误 → 包一层抛（内因保留）。</item>
    /// </list>
    /// </para>
    /// </summary>
    public static GeneratedContentSet Load(string directory)
    {
        if (string.IsNullOrEmpty(directory))
        {
            throw new ContentLoadException("GeneratedContentSet.Load 收到空的目录参数：必须给出 data/generated 的路径。");
        }

        string root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new ContentLoadException(string.Concat(
                "找不到生成物目录：", root, "\n",
                "  → 生成物不入 git（.gitignore），干净检出后必须先生成一次：\n",
                "    & $py -B tools\\data_pipeline\\gen_content_json.py"));
        }

        var documents = new Dictionary<string, Dictionary<string, GeneratedContentSheet>>(StringComparer.Ordinal);
        var versions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string documentName in KnownDocuments)
        {
            string path = Path.Combine(root, documentName + ".json");
            Dictionary<string, GeneratedContentSheet> sheets = LoadDocument(path, documentName, out int schemaVersion);
            documents.Add(documentName, sheets);
            versions.Add(documentName, schemaVersion);
        }

        return new GeneratedContentSet(root, documents, versions);
    }

    /// <summary>读一份生成物并校验版本。返回 <c>Sheet 名 → 表</c>。</summary>
    private static Dictionary<string, GeneratedContentSheet> LoadDocument(
        string path, string documentName, out int schemaVersion)
    {
        schemaVersion = 0;
        if (!File.Exists(path))
        {
            throw new ContentLoadException(string.Concat(
                "找不到生成物文件：", path, "\n",
                "  → 生成物由 data/excel/*.xlsx 派生、且不入 git，缺失说明还没跑生成器：\n",
                "    & $py -B tools\\data_pipeline\\gen_content_json.py"));
        }

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            // 生成器写的是无 BOM UTF-8（ADR D7）；带 BOM 说明有人手改过或用别的工具重写了。
            throw new ContentLoadException(string.Concat(
                "生成物带 UTF-8 BOM：", path, "\n",
                "  → 生成物必须是 UTF-8 无 BOM（ARCHITECTURE §4.10 D7）。请重新生成，不要手改。"));
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
                MaxDepth = 64,
            });
        }
        catch (JsonException error)
        {
            throw new ContentLoadException(string.Concat("生成物不是合法 JSON：", path, "\n  ", error.Message), error);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ContentLoadException(string.Concat("生成物根节点必须是对象：", path));
            }

            RejectUnknownProperties(root, path,
                GeneratedContentSchema.SchemaVersionProperty,
                GeneratedContentSchema.FormatVersionProperty,
                GeneratedContentSchema.SourceFileProperty,
                GeneratedContentSchema.GeneratorProperty,
                GeneratedContentSchema.SheetsProperty);

            int formatVersion = RequireInt(root, GeneratedContentSchema.FormatVersionProperty, path);
            if (formatVersion != GeneratedContentSchema.GeneratorFormatVersion)
            {
                throw new ContentLoadException(string.Concat(
                    "生成物格式版本不匹配：", path, "\n",
                    "  生成物 formatVersion=", formatVersion.ToString(CultureInfo.InvariantCulture),
                    "，本运行期支持 ", GeneratedContentSchema.GeneratorFormatVersion.ToString(CultureInfo.InvariantCulture), "。\n",
                    "  → 生成器与运行期的 JSON 形状不同。请重跑 gen_content_json.py；若两侧都刚改过，",
                    "确认 GeneratedContentSchema.GeneratorFormatVersion 已同步。"));
            }

            schemaVersion = RequireInt(root, GeneratedContentSchema.SchemaVersionProperty, path);
            if (!GeneratedContentSchema.ExpectedSchemaVersions.TryGetValue(documentName, out int expected))
            {
                throw new ContentLoadException(string.Concat(
                    "没有登记生成物「", documentName, "」的期望 schemaVersion。",
                    "新增 xlsx 必须在 GeneratedContentSchema.ExpectedSchemaVersions 里登记期望版本。"));
            }
            if (schemaVersion != expected)
            {
                throw new ContentLoadException(string.Concat(
                    "Excel 表结构版本不匹配：", path, "\n",
                    "  生成物 schemaVersion=", schemaVersion.ToString(CultureInfo.InvariantCulture),
                    "（来自 ", GeneratedContentSchema.MetaSheetName, ".", GeneratedContentSchema.MetaSchemaVersionKey, "），",
                    "本运行期支持 ", expected.ToString(CultureInfo.InvariantCulture), "。\n",
                    "  → 表结构变了但运行期还没跟上。先重跑 gen_content_json.py；仍不符则要同步改",
                    " GeneratedContentSchema.ExpectedSchemaVersions 与 C# 读取代码（禁止静默降级）。"));
            }

            if (!root.TryGetProperty(GeneratedContentSchema.SheetsProperty, out JsonElement sheetsElement)
                || sheetsElement.ValueKind != JsonValueKind.Object)
            {
                throw new ContentLoadException(string.Concat(
                    "生成物缺少 `", GeneratedContentSchema.SheetsProperty, "` 对象：", path));
            }

            var sheets = new Dictionary<string, GeneratedContentSheet>(StringComparer.Ordinal);
            foreach (JsonProperty sheetProperty in sheetsElement.EnumerateObject())
            {
                string sheetName = sheetProperty.Name;
                if (sheets.ContainsKey(sheetName))
                {
                    throw new ContentLoadException(string.Concat("生成物里表「", sheetName, "」出现两次：", path));
                }
                sheets.Add(sheetName, ReadSheet(sheetName, sheetProperty.Value, path));
            }

            if (sheets.Count == 0)
            {
                // 「零张表」永远是坏文件，不是合法内容（红线 15）。
                throw new ContentLoadException(string.Concat(
                    "生成物 `", GeneratedContentSchema.SheetsProperty, "` 是空的：", path,
                    " —— 空的生成物必然不是合法内容，拒绝加载。"));
            }

            if (!sheets.ContainsKey(GeneratedContentSchema.MetaSheetName))
            {
                throw new ContentLoadException(string.Concat(
                    "生成物缺少 `", GeneratedContentSchema.MetaSheetName, "` 表：", path,
                    " —— 没有它就无法确认 schemaVersion 的来源。"));
            }

            return sheets;
        }
    }

    /// <summary>读一张表；`_Meta` 是键值对象，其余是 <c>{columns, rows}</c>。</summary>
    private static GeneratedContentSheet ReadSheet(string sheetName, JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ContentLoadException(string.Concat("生成物里的表「", sheetName, "」必须是对象：", path));
        }

        if (string.Equals(sheetName, GeneratedContentSchema.MetaSheetName, StringComparison.Ordinal))
        {
            // `_Meta`：{Key: Value} 的扁平对象。渲成「一列 Key 一列 Value 的单行」以便统一查询。
            var columns = new List<string>();
            var cells = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                columns.Add(property.Name);
                cells.Add(property.Name, property.Value.Clone());
            }
            return new GeneratedContentSheet(sheetName, columns,
                new List<GeneratedContentRow> { new GeneratedContentRow(cells) });
        }

        RejectUnknownProperties(element, path + " / " + sheetName,
            GeneratedContentSchema.ColumnsProperty, GeneratedContentSchema.RowsProperty);

        if (!element.TryGetProperty(GeneratedContentSchema.ColumnsProperty, out JsonElement columnsElement)
            || columnsElement.ValueKind != JsonValueKind.Array)
        {
            throw new ContentLoadException(string.Concat(
                "生成物里的表「", sheetName, "」缺少 `", GeneratedContentSchema.ColumnsProperty, "` 数组：", path));
        }

        var columnsList = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement column in columnsElement.EnumerateArray())
        {
            if (column.ValueKind != JsonValueKind.String)
            {
                throw new ContentLoadException(string.Concat("表「", sheetName, "」的列名必须是字符串：", path));
            }
            string name = column.GetString() ?? string.Empty;
            if (name.Length == 0)
            {
                throw new ContentLoadException(string.Concat("表「", sheetName, "」出现了空列名：", path));
            }
            if (!seen.Add(name))
            {
                throw new ContentLoadException(string.Concat(
                    "表「", sheetName, "」的列名重复：", name, "（", path, "）"));
            }
            columnsList.Add(name);
        }

        if (!element.TryGetProperty(GeneratedContentSchema.RowsProperty, out JsonElement rowsElement)
            || rowsElement.ValueKind != JsonValueKind.Array)
        {
            throw new ContentLoadException(string.Concat(
                "生成物里的表「", sheetName, "」缺少 `", GeneratedContentSchema.RowsProperty, "` 数组：", path));
        }

        var rows = new List<GeneratedContentRow>();
        foreach (JsonElement rowElement in rowsElement.EnumerateArray())
        {
            if (rowElement.ValueKind != JsonValueKind.Object)
            {
                throw new ContentLoadException(string.Concat("表「", sheetName, "」的行必须是对象：", path));
            }

            var cells = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (JsonProperty cell in rowElement.EnumerateObject())
            {
                if (!seen.Contains(cell.Name))
                {
                    // 「生成器加了列但加载器没读」会在这里红 —— 否则就是一列死数据（红线 13）。
                    throw new ContentLoadException(string.Concat(
                        "表「", sheetName, "」的行里有一列不在 `",
                        GeneratedContentSchema.ColumnsProperty, "` 里：", cell.Name, "（", path, "）。",
                        "生成物自相矛盾，拒绝加载。"));
                }
                cells.Add(cell.Name, cell.Value.Clone());
            }
            rows.Add(new GeneratedContentRow(cells));
        }

        return new GeneratedContentSheet(sheetName, columnsList, rows);
    }

    /// <summary>根/表对象只允许已知属性：多一个就报错（ADR D6）。</summary>
    private static void RejectUnknownProperties(JsonElement element, string context, params string[] allowed)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            bool known = false;
            for (int i = 0; i < allowed.Length; i++)
            {
                if (string.Equals(property.Name, allowed[i], StringComparison.Ordinal))
                {
                    known = true;
                    break;
                }
            }
            if (!known)
            {
                throw new ContentLoadException(string.Concat(
                    context, " 里出现未知属性「", property.Name, "」。已知属性：",
                    string.Join(", ", allowed),
                    "。生成器与运行期不同步（多出来的字段会被静默丢掉，所以这里直接拒绝）。"));
            }
        }
    }

    /// <summary>取一个必须是整数的根属性。</summary>
    private static int RequireInt(JsonElement root, string property, string path)
    {
        if (!root.TryGetProperty(property, out JsonElement element))
        {
            throw new ContentLoadException(string.Concat("生成物缺少 `", property, "`：", path));
        }
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int number))
        {
            return number;
        }
        throw new ContentLoadException(string.Concat(
            "生成物的 `", property, "` 必须是整数，实际是 ", element.GetRawText(), "：", path));
    }

    /// <summary>
    /// 生成物目录的**默认位置**：`&lt;仓库根&gt;/data/generated`。
    /// <para>
    /// 从程序集位置向上找 `BiuBiuOrigin.csproj`（与测试里的 <c>ProjectRoot()</c> 同一套约定），
    /// 因此**不依赖当前工作目录** —— 在 Godot 里 CWD 是项目根，在 `dotnet test` 里是 `tests/bin/...`，
    /// 靠 CWD 相对路径会两边不一致（这类「换个人跑就红」的坑本工程踩过，故显式钉住）。
    /// </para>
    /// </summary>
    public static string DefaultDirectory()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BiuBiuOrigin.csproj")))
            {
                return Path.Combine(directory.FullName, "data", "generated");
            }
            directory = directory.Parent;
        }

        // 找不到工程根就退回「相对 CWD」并**如实报出来**，不装作知道。
        throw new ContentLoadException(string.Concat(
            "从 ", AppContext.BaseDirectory, " 向上找不到 BiuBiuOrigin.csproj，",
            "无法定位 data/generated。请显式传目录给 GeneratedContentSet.Load(directory)。"));
    }

    /// <summary>
    /// 快速诊断用的一行摘要（宿主启动日志打这一行，人一眼看出「加载的是哪一版」）。
    /// </summary>
    public string Describe()
    {
        var builder = new StringBuilder();
        builder.Append("生成物 ").Append(RootDirectory).Append("：");
        var names = new List<string>(_documents.Keys);
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            if (i > 0)
            {
                builder.Append("；");
            }
            builder.Append(names[i])
                .Append("(schemaVersion=")
                .Append(SchemaVersions[names[i]].ToString(CultureInfo.InvariantCulture))
                .Append(", ").Append(_documents[names[i]].Count.ToString(CultureInfo.InvariantCulture))
                .Append(" 张表)");
        }
        return builder.ToString();
    }
}

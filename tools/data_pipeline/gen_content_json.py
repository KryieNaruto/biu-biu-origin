#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""gen_content_json.py —— Excel → `data/generated/*.json` 生成器（ARCHITECTURE §4.10 ADR 的实现）。

一句话
======
把 `data/excel/characters.xlsx`、`data/excel/combat.xlsx` 与 `data/excel/progression.xlsx`
的**全部 Sheet 原样**渲成一份
可 diff、可机读、带 `schemaVersion` 的 JSON，供 `Game.Data.GeneratedContentSet` 在运行期加载。

为什么是 JSON 而不是 `.tres` / `.bin`
------------------------------------
见 ARCHITECTURE §4.10.2（ADR 的 D1）：① 零第三方依赖、零引擎依赖 —— 运行期加载器不进 `scripts/host/`，
所以必须能在**没有 Godot** 的测试进程里读；② 与 `_Meta.SchemaVersion` 同构，评审一眼看出版本；
③ `git diff` 能看懂；④ `ResourceLoader` 会在无引擎环境下直接抛，把「可测」这条路堵死。

不做什么（写清楚，免得后来者以为漏了）
------------------------------------
* **不重新实现表结构解析**：4 行表头 / `#data` 起始行 / 注释行跳过的口径直接 import
  `validate_content_xlsx.py` 里的常量与函数（规则5：同一概念只有一个声明点）。
* **不做类型转换**：`int`/`float`/`enum:`/`规则值` 一律按 Excel 里的**原值**写出去，不做归一化。
  转换是**加载器**的事（它知道 `StatId` 是哪种枚举），生成器只负责「表里是什么，文件里就是什么」。
  这条边界让「生成物 ↔ xlsx」可以用一条恒等式断言（见 `tests/Content/Data/GeneratedContentTests`）。
* **不写时间戳**：写了就不是幂等的（§4.8）。见 `_meta` 里只有 `schemaVersion` / `sourceFile`。

幂等契约（ARCHITECTURE §4.8 硬要求）
-----------------------------------
同一份 xlsx 重跑，产出**逐字节相同**：
  * 根对象键序固定；Sheet 按 `SHEET_ORDER`（先 `_Meta`，再按 xlsx 里的真实顺序）；
  * 行按首列 id 的字典序（`str` 走 code point 序，稳定且与 locale 无关）；
  * 同一 id 的多行（如 `StatPacks` 的同一个包）按 `(列 2, 列 3, …)` 全列字典序；
  * 浮点用 `repr()` 的最短往返表示（Excel 存的是 IEEE754 double，`json.dumps` 默认就是这个）；
  * `ensure_ascii=False`（中文原样，不写 `\\uXXXX`）、UTF-8 **无 BOM**、**LF**、`indent=2`。

用法
----
    & $py -B tools\\data_pipeline\\gen_content_json.py            # 生成 data/generated/*.json
    & $py -B tools\\data_pipeline\\gen_content_json.py --check    # 只校验生成物是否与 xlsx 同步（不写盘，dry-run）
    & $py -B tools\\data_pipeline\\gen_content_json.py --out DIR  # 换个输出目录（测试用）

退出码：0 = 成功；1 = 有错误（错误信息是中文，格式与校验器一致）。
"""

from __future__ import annotations

import argparse
import io
import json
import os
import sys

# ── 复用校验器的表结构口径（不另写一份，避免两条解析规则漂移）──────────────────
_HERE = os.path.dirname(os.path.abspath(__file__))
if _HERE not in sys.path:
    sys.path.insert(0, _HERE)

import validate_content_xlsx as vcx  # noqa: E402  (必须先把 _HERE 放进 sys.path)

#: 生成器自己的格式版本。**改了 JSON 形状就要 +1**，并同步 `GeneratedContentSchema.CSharpFormatVersion`。
#: 注意：它和 `_Meta.SchemaVersion` **不是**同一个东西 ——
#:   * `_Meta.SchemaVersion` = **Excel 表结构**的版本（策划加了列 = +1），由 `_Meta` 提供；
#:   * `formatVersion`          = **生成物 JSON 形状**的版本（生成器改了写法 = +1），由本文件提供。
#: 加载器两个都校验：前者对 `ContentSchemaVersion`，后者对 `GeneratedJsonFormatVersion`。
GENERATOR_FORMAT_VERSION = 1

#: 要生成的工作簿：(生成物文件名, xlsx 路径)。
#: **加一张 Excel 表要改几个文件？**（规则7 扩展点）
#:   ① 这个列表（若新增的是**新 xlsx 文件**）→ 1 个文件
#:   ② `tests/*` 的 `GENERATED_SHEETS` 期望表清单 → 1 个文件
#: 若只是在**已有** xlsx 里加一张 Sheet：**0 个**（生成器按 Sheet 名遍历，不列举）。
WORKBOOKS: tuple[tuple[str, str], ...] = (
    ("characters", os.path.join("data", "excel", "characters.xlsx")),
    ("combat", os.path.join("data", "excel", "combat.xlsx")),
    ("progression", os.path.join("data", "excel", "progression.xlsx")),
)

#: 生成物 schema 版本 ← 工作簿 `_Meta.SchemaVersion`。加载器按这个键读。
SCHEMA_VERSION_KEY = "SchemaVersion"
_META_SHEET = "_Meta"

#: 数据起始标记（A 列写这个，数据从下一样开始）。行号复用校验器的 `MARKER_ROW`。
DATA_MARKER = "#data"

REPO_ROOT = os.path.abspath(os.path.join(_HERE, "..", ".."))


class ContentGenError(RuntimeError):
    """生成期错误（中文消息，直接打印给策划看）。"""


# ────────────────────────────────────────────────────────────────────────────
# 读表
# ────────────────────────────────────────────────────────────────────────────


def _cell_text(value) -> str:
    """把单元格值渲成稳定的字符串键（只用于排序与 id 提取，不进生成物）。"""
    if value is None:
        return ""
    if isinstance(value, bool):
        return "TRUE" if value else "FALSE"
    if isinstance(value, float):
        return repr(value)
    return str(value)


def _sort_key(row: list) -> tuple:
    """行的稳定排序键：先首列（id），再全列字典序。

    为什么需要第二级：`StatPacks` 里同一个 `PackId` 有多行（一个属性一行），
    只按首列排 → 行间相对次序取决于 openpyxl 的返回顺序（实际上稳定，但依赖实现细节）。
    全列排序把「同一包内按 Layer→StatId 字典序」变成显式契约，于是 diff 稳定、评审可读。
    """
    return tuple(_cell_text(v) for v in row)


def read_meta_sheet(workbook) -> dict:
    """读 `_Meta`（**形状与其他表不同**：2 列 `Key`/`Value`，无 4 行表头、无 `#data` 标记行）。

    `_Meta` 是「这张工作簿自己的元信息」，不是内容表，因此渲成对象而非行数组
    （`{"SchemaVersion": 6, "Owner": "…"}`），加载器直接按键取。
    """
    worksheet = workbook[_META_SHEET]
    columns = {_cell_text(worksheet.cell(1, c).value).strip(): c
               for c in range(1, (worksheet.max_column or 0) + 1)}
    if "Key" not in columns or "Value" not in columns:
        raise ContentGenError("Sheet「%s」必须有两列 `Key` / `Value`（第 1 行表头）。" % _META_SHEET)

    entries = {}
    key_column = columns["Key"]
    value_column = columns["Value"]
    for r in range(2, (worksheet.max_row or 0) + 1):
        key = _cell_text(worksheet.cell(r, key_column).value).strip()
        if not key or key.startswith("#"):
            continue
        entries[key] = worksheet.cell(r, value_column).value
    return entries


def read_sheet(workbook, sheet_name: str) -> dict:
    """读一张 Sheet → `{"columns": [...], "rows": [{col: value}]}`（ARCH §4.10.2 的顶层形状）。

    表结构口径（4 行表头 + `#data`）**完全复用** `validate_content_xlsx.py`：
      * 第 1 行 = 字段名（CamelCase），第 2 行 = 类型，第 3/4 行 = 中文名/备注；
      * 数据从 `#data` 标记行**之后**开始；
      * `#` 开头的行是注释；整行空行跳过（但校验器会提醒删掉，这里同样跳过）。
    本函数**只负责搬**，不校验 —— 校验是 `validate_content_xlsx.py` 的职责。
    """
    worksheet = workbook[sheet_name]
    max_row = worksheet.max_row
    max_col = worksheet.max_column
    if max_row < 1 or max_col < 1:
        raise ContentGenError("Sheet「%s」是空的。" % sheet_name)

    columns = [_cell_text(worksheet.cell(1, c).value).strip() for c in range(1, max_col + 1)]
    if not columns[0]:
        raise ContentGenError("Sheet「%s」第 1 行第 1 列（字段名）为空。" % sheet_name)

    data_start = None
    for r in range(1, max_row + 1):
        first = _cell_text(worksheet.cell(r, 1).value).strip()
        if first == DATA_MARKER:
            data_start = r + 1
            break
    if data_start is None:
        raise ContentGenError(
            "Sheet「%s」缺少数据起始标记行（第 %d 行 A 列写 `%s`）。"
            "表结构约定见 tools/data_pipeline/README.md §2。"
            % (sheet_name, vcx.MARKER_ROW, DATA_MARKER)
        )

    raw_rows: list[list] = []
    for r in range(data_start, max_row + 1):
        values = [worksheet.cell(r, c).value for c in range(1, max_col + 1)]
        first = _cell_text(values[0]).strip()
        if first.startswith("#"):
            continue
        if all(_cell_text(v).strip() == "" for v in values):
            continue
        raw_rows.append(values)

    raw_rows.sort(key=_sort_key)

    rows = []
    for values in raw_rows:
        row = {}
        for col_index, column in enumerate(columns):
            if not column:
                # 空列名 = 表右边缘的格式化残留。**跳过但不静默**：交给校验器去报。
                continue
            row[column] = values[col_index]
        rows.append(row)

    return {"columns": [c for c in columns if c], "rows": rows}


def read_schema_version(workbook, source_file: str) -> int:
    """从 `_Meta` 读 `SchemaVersion`。读不到就报错 —— 缺版本号不许当成 0/1（红线 15）。"""
    if _META_SHEET not in workbook.sheetnames:
        raise ContentGenError("%s 缺少 `%s` 表，无法确定 schemaVersion。" % (source_file, _META_SHEET))
    worksheet = workbook[_META_SHEET]
    for r in range(1, worksheet.max_row + 1):
        key = _cell_text(worksheet.cell(r, 1).value).strip()
        if key == SCHEMA_VERSION_KEY:
            value = worksheet.cell(r, 2).value
            if value is None or _cell_text(value).strip() == "":
                raise ContentGenError("%s/%s 的 %s 为空。" % (source_file, _META_SHEET, SCHEMA_VERSION_KEY))
            try:
                return int(value)
            except (TypeError, ValueError):
                raise ContentGenError(
                    "%s/%s 的 %s 不是整数：%r。" % (source_file, _META_SHEET, SCHEMA_VERSION_KEY, value)
                )
    raise ContentGenError("%s/%s 找不到 `%s` 行。" % (source_file, _META_SHEET, SCHEMA_VERSION_KEY))


# ────────────────────────────────────────────────────────────────────────────
# 生成
# ────────────────────────────────────────────────────────────────────────────


def build_document(xlsx_path: str, out_name: str) -> dict:
    """把一份工作簿变成生成物文档（纯函数，不碰磁盘写）。"""
    import openpyxl  # 延迟 import：--help 与 --check 的失败路径也要能在无 openpyxl 时给出人话

    if not os.path.isfile(xlsx_path):
        raise ContentGenError(
            "找不到 Excel 真源：%s\n  → 生成物由 data/excel/*.xlsx 派生，没有真源就无从生成。" % xlsx_path
        )

    workbook = openpyxl.load_workbook(xlsx_path, data_only=True)
    try:
        schema_version = read_schema_version(workbook, xlsx_path)

        # Sheet 顺序：先 `_Meta`，其余按 xlsx 里的真实顺序（策划看得懂，diff 也稳）。
        sheet_names = [_META_SHEET] + [s for s in workbook.sheetnames if s != _META_SHEET]
        sheets = {}
        for sheet_name in sheet_names:
            if sheet_name == _META_SHEET:
                sheets[sheet_name] = read_meta_sheet(workbook)
            else:
                sheets[sheet_name] = read_sheet(workbook, sheet_name)
    finally:
        workbook.close()

    return {
        "schemaVersion": schema_version,
        "formatVersion": GENERATOR_FORMAT_VERSION,
        "sourceFile": os.path.relpath(xlsx_path, REPO_ROOT).replace(os.sep, "/"),
        "generator": "tools/data_pipeline/gen_content_json.py",
        "sheets": sheets,
    }


def document_to_bytes(document: dict) -> bytes:
    """文档 → 落盘字节（UTF-8 无 BOM、LF、`indent=2`、键序 = 插入序）。

    `sort_keys=False` 是刻意的：根对象的键序与 `columns` 的列序**都是信息**
    （列序 = Excel 里的列序，评审要能对着 Excel 看）；行序则已经在 `read_sheet` 里排好。
    """
    text = json.dumps(document, ensure_ascii=False, indent=2, sort_keys=False)
    return (text + "\n").encode("utf-8")


def generate(out_dir: str, check_only: bool = False) -> int:
    """生成（或 `--check` 模式下比对）全部生成物。返回退出码。"""
    targets = []
    for out_name, rel_xlsx in WORKBOOKS:
        xlsx_path = os.path.join(REPO_ROOT, rel_xlsx)
        targets.append((out_name, xlsx_path))

    errors: list[str] = []
    pending: list[tuple[str, bytes]] = []
    for out_name, xlsx_path in targets:
        try:
            document = build_document(xlsx_path, out_name)
        except ContentGenError as error:
            errors.append(str(error))
            continue
        pending.append((os.path.join(out_dir, out_name + ".json"), document_to_bytes(document)))

    if errors:
        for message in errors:
            print("[错误] " + message)
        return 1

    if check_only:
        stale = []
        for path, payload in pending:
            actual = None
            if os.path.isfile(path):
                with io.open(path, "rb") as handle:
                    actual = handle.read()
            if actual != payload:
                stale.append(path)
        if stale:
            for path in stale:
                print("[错误] 生成物与 xlsx 不同步（或不存在）：%s" % path)
            print("  → 跑一次 `& $py -B tools\\data_pipeline\\gen_content_json.py` 重建。")
            return 1
        print("OK: %d 个生成物与 xlsx 同步" % len(pending))
        return 0

    if not os.path.isdir(out_dir):
        os.makedirs(out_dir, exist_ok=True)
    for path, payload in pending:
        with io.open(path, "wb") as handle:
            handle.write(payload)
        print("生成 %s（%d 字节）" % (path, len(payload)))
    print("OK: %d 个生成物" % len(pending))
    return 0


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(
        description="Excel → data/generated/*.json（ARCHITECTURE §4.10）",
    )
    parser.add_argument("--out", default=os.path.join(REPO_ROOT, "data", "generated"),
                        help="输出目录（默认 <仓库>/data/generated）")
    parser.add_argument("--check", action="store_true",
                        help="只比对、不写盘：生成物与 xlsx 不同步则退出码 1")
    args = parser.parse_args(argv)
    try:
        return generate(os.path.abspath(args.out), check_only=args.check)
    except ContentGenError as error:
        print("[错误] " + str(error))
        return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

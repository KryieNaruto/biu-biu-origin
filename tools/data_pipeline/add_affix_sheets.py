"""给已存在的 data/excel/combat.xlsx **补建** Affixes / AffixLinks 两张表（T130 词条内核）。

为什么不直接跑 gen_combat_xlsx.py：那个脚本会从纯数据字面量重建整个工作簿，覆盖策划
在 xlsx 里的既有修改。本脚本只做增量：**表已存在就跳过**，不存在才用 gen 那边同一套
列定义 / 数据 / `sheet()` 写表头样式与冻结窗格，保证两张表长得和别处一致。

幂等：可反复运行，已存在的表一个字节都不动；也不碰 `_Meta.SchemaVersion`。

用法（在仓库任意目录均可）：
    python tools/data_pipeline/add_affix_sheets.py
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import load_workbook

# 复用生成器的唯一真源：列定义、数据字面量、写表逻辑（含表头样式/列宽/冻结窗格）
sys.path.insert(0, str(Path(__file__).resolve().parent))
import gen_combat_xlsx  # noqa: E402

XLSX = Path(__file__).resolve().parents[2] / "data" / "excel" / "combat.xlsx"

# (Sheet 名, 数据) —— 列定义统一从 gen_combat_xlsx.COLUMNS 取
SHEETS = (
    ("Affixes", gen_combat_xlsx.AFFIXES),
    ("AffixLinks", gen_combat_xlsx.AFFIX_LINKS),
)


def main() -> int:
    if not XLSX.exists():
        print(f"[错误] 找不到 {XLSX}，先跑 gen_combat_xlsx.py 建表", file=sys.stderr)
        return 2

    wb = load_workbook(XLSX)
    written: list[tuple[str, int]] = []
    for title, data in SHEETS:
        if title in wb.sheetnames:
            print(f"[跳过] {title} 已存在（{len(data)} 行数据未写入）")
            continue
        gen_combat_xlsx.sheet(wb, title, gen_combat_xlsx.COLUMNS[title], data)
        written.append((title, len(data)))

    if not written:
        print("没有需要新建的表，文件未改动。")
        return 0

    wb.save(XLSX)
    print(f"已保存 {XLSX}")
    for title, n in written:
        print(f"  {title}: 新建，写入 {n} 行数据")
    return 0


if __name__ == "__main__":
    sys.exit(main())
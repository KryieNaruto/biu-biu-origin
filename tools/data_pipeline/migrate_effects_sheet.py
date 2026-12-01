"""一次性迁移：给 `data/excel/combat.xlsx` 补 T48 的三处数据（幂等）。

为什么要迁移脚本而不是重跑 `gen_combat_xlsx.py`：
`combat.xlsx` 是**手改真源**，重跑生成器会用脚本字面量把整张表覆盖回去，
手改内容全部丢失。所以增量改动必须走一个「只补缺、不重写」的脚本。

本脚本只做三件事，且每一件都先看表现状：
  ① `Effects` 表不存在才创建（T48 命中特效表，2 行）；
  ② `Weapons` 没有 `ImpactEffect` 列才追加（29 列，按 Weapons.Id 回填值）；
  ③ `StatPacks` 缺哪条 `(PackId, StatId)` 才补哪条（4 个怪物包 × 抗性/尸体延迟）。

列定义与数据一律从 `gen_combat_xlsx.py` 取（COLUMNS / EFFECTS / WEAPONS / STAT_PACKS），
保证「迁移后的表」与「将来从零重建的表」是同一份形状，不会两处漂移。

用法（必须用 DSH 自带 python，系统 python 没有 openpyxl）：
    python tools/data_pipeline/migrate_effects_sheet.py
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import load_workbook
from openpyxl.styles import Alignment, Font
from openpyxl.utils import get_column_letter

import gen_combat_xlsx as gen

PIPELINE_DIR = Path(__file__).resolve().parent
EXCEL_DIR = PIPELINE_DIR.parents[1] / "data" / "excel"
OUT = EXCEL_DIR / "combat.xlsx"

# 需要补「三抗 + 尸体延迟」的四个怪物 Base 包
MONSTER_PACKS = ("slime_401_base", "slime_402_base", "slime_403_base", "goblin_shaman_base")
BASE_RESIST_STATS = ("ResistKinetic", "ResistEnergy", "ResistFire", "CorpseDelay")


def _s(v) -> str:
    return "" if v is None else str(v).strip()


def _write_header_cell(ws, row: int, col: int, value, font_size: int = 10) -> None:
    """复刻 `gen_combat_xlsx.sheet()` 的表头样式（填充 + 字体 + 自动换行）。"""
    cell = ws.cell(row=row, column=col, value=value)
    cell.fill = gen.HEADER_FILL if row == 1 else (gen.TYPE_FILL if row == 2 else gen.NOTE_FILL)
    cell.font = Font(bold=(row == 1), color="FFFFFF" if row == 1 else "000000", size=font_size)
    cell.alignment = Alignment(wrap_text=True, vertical="top")


def _header_index(ws) -> "dict[str, int]":
    """第 1 行字段名 → 1 基列号。"""
    return {_s(ws.cell(row=1, column=c).value): c
            for c in range(1, (ws.max_column or 0) + 1)
            if _s(ws.cell(row=1, column=c).value)}


def _add_effects_sheet(wb) -> bool:
    if "Effects" in wb.sheetnames:
        return False
    cols = gen.COLUMNS["Effects"]
    ws = wb.create_sheet("Effects")
    for r in range(1, 5):
        for c, column in enumerate(cols, start=1):
            _write_header_cell(ws, r, c, column[r - 1])
    ws.cell(row=5, column=1, value="#data")
    for i, row in enumerate(gen.EFFECTS):
        for c, value in enumerate(row, start=1):
            ws.cell(row=6 + i, column=c, value=value)
    for c in range(1, len(cols) + 1):
        ws.column_dimensions[get_column_letter(c)].width = 22
    ws.freeze_panes = "A6"
    return True


def _add_impact_effect_column(wb) -> bool:
    ws = wb["Weapons"]
    hdr = _header_index(ws)
    if "ImpactEffect" in hdr:
        return False

    column = gen.COLUMNS["Weapons"][-1]
    if column[0] != "ImpactEffect":
        raise SystemExit("FATAL: gen_combat_xlsx.COLUMNS['Weapons'] 的最后一列不是 ImpactEffect，"
                         "本迁移脚本按「追加到最后一列」实现，列序变了必须同步改这里。")
    col = (ws.max_column or 0) + 1
    for r in range(1, 5):
        _write_header_cell(ws, r, col, column[r - 1])

    # 武器行 → 命中特效（取生成器行末字段，保证与将来重建的表一致）
    by_id = {_s(row[0]): row[-1] for row in gen.WEAPONS}
    for r in range(6, (ws.max_row or 0) + 1):
        wid = _s(ws.cell(row=r, column=1).value)
        if not wid or wid.startswith("#"):
            continue
        ws.cell(row=r, column=col, value=by_id.get(wid, ""))
    ws.column_dimensions[get_column_letter(col)].width = 22
    return True


def _add_monster_resist_rows(wb) -> "list[tuple[str, str]]":
    ws = wb["StatPacks"]
    hdr = _header_index(ws)
    pid_col = hdr.get("PackId", 1)
    stat_col = hdr.get("StatId", 3)

    existing: "set[tuple[str, str]]" = set()
    for r in range(6, (ws.max_row or 0) + 1):
        pid = _s(ws.cell(row=r, column=pid_col).value)
        if pid:
            existing.add((pid, _s(ws.cell(row=r, column=stat_col).value)))

    wanted = {(row[0], row[2]): row for row in gen.STAT_PACKS
              if row[0] in MONSTER_PACKS and row[2] in BASE_RESIST_STATS}
    expect = {(pid, stat) for pid in MONSTER_PACKS for stat in BASE_RESIST_STATS}
    lost = sorted(expect - set(wanted))
    if lost:
        raise SystemExit(f"FATAL: gen_combat_xlsx.STAT_PACKS 缺少这些行，迁移无从取值：{lost}")

    added: "list[tuple[str, str]]" = []
    for key in sorted(wanted):
        if key in existing:
            continue
        row = wanted[key]
        r = (ws.max_row or 0) + 1
        for c, value in enumerate(row, start=1):
            ws.cell(row=r, column=c, value=value)
        added.append(key)
    return added


def main() -> int:
    if not OUT.is_file():
        print(f"[错误] 找不到 {OUT}", file=sys.stderr)
        return 1

    # 生成器列定义 ↔ 数据行宽自检：不一致时静默错位比直接失败危险得多
    for name, data in (("Effects", gen.EFFECTS),
                       ("Weapons", gen.WEAPONS),
                       ("StatPacks", gen.STAT_PACKS)):
        width = len(gen.COLUMNS[name])
        for i, row in enumerate(data, start=1):
            if len(row) != width:
                print(f"[错误] gen_combat_xlsx.{name} 第 {i} 行 {len(row)} 列，期望 {width} 列",
                      file=sys.stderr)
                return 2

    wb = load_workbook(OUT)
    changed: "list[str]" = []
    if _add_effects_sheet(wb):
        changed.append("新建 Effects 表（2 行）")
    if _add_impact_effect_column(wb):
        changed.append("Weapons 追加 ImpactEffect 列")
    added = _add_monster_resist_rows(wb)
    if added:
        changed.append(f"StatPacks 补 {len(added)} 行：" + "、".join(f"{p}.{s}" for p, s in added))

    if not changed:
        print(f"{OUT} 已是最新，无需修改（幂等）")
        return 0

    wb.save(OUT)
    print(f"已迁移 {OUT}")
    for line in changed:
        print(f"  · {line}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
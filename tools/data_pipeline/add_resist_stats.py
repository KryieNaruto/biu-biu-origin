"""给 characters.xlsx / StatPacks 的 12 个 Base 数值包补「T37 遗留数值」（2026-12-01）。

补的四项（每个 Base 包各 4 行）：
  ResistKinetic / ResistEnergy / ResistFire —— 三种伤害类型的抗性（比例，负值 = 易伤）
  CorpseDelay                              —— 伤害致死后的尸体回收倒计时（秒；0 = 不自动回收）

为什么单独一个脚本而不是重跑 gen_characters_xlsx.py
--------------------------------------------------
`data/excel/characters.xlsx` 是**手改真源**（AGENTS.md 铁规 4），近期有人直接在 xlsx 上
改过数值；用生成器从零重建会把这些手改全部覆盖掉。所以本脚本只做**按 (PackId, StatId)
的 upsert**（有则改、无则追加），重复跑结果一致，不碰其它任何一格。

同步关系（缺一个 CharacterXlsxParityTests 就红）：
  ① 本脚本写进 characters.xlsx；
  ② tools/data_pipeline/gen_characters_xlsx.py 的 StatPacks 字面量（从零重建的种子）；
  ③ scripts/data/CharacterContentSet.cs 的 BuildBuiltinV1()（运行时内置副本）。
Growth 层包（player_growth_demo / test_hero_growth）不加。

表结构：前 4 行表头、第 5 行 `#data`、数据从第 6 行；列 PackId | Layer | StatId | Value。
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import load_workbook

CHARS = Path(__file__).resolve().parents[2] / "data" / "excel" / "characters.xlsx"
FIRST_DATA_ROW = 6

# (PackId, ResistKinetic, ResistEnergy, ResistFire, CorpseDelay)
RESIST_STATS: "list[tuple[str, float, float, float, float]]" = [
    ("player_base",              0.10, 0.10, 0.10, 1.5),
    ("test_hero_base",           0.10, 0.10, 0.10, 1.5),
    ("test_hero_tank_base",      0.35, 0.15, 0.20, 1.5),
    ("test_hero_agile_base",     0.10, 0.20, 0.10, 1.5),
    ("test_hero_lucky_base",     0.15, 0.15, 0.15, 1.5),
    ("test_hero_elemental_base", 0.05, 0.35, 0.35, 1.5),
    ("chosen_base",              0.10, 0.10, 0.10, 1.5),
    ("goblin_base",              0.00, 0.10, 0.00, 2.0),
    ("goblin_archer_base",       0.05, 0.10, 0.00, 2.0),
    ("ogre_base",                0.30, 0.00, 0.10, 3.0),
    ("slime_base",               0.20, 0.00, -0.25, 1.5),
    ("slime_bomb_base",          0.00, 0.00, 0.50, 1.0),
]

STAT_COLUMNS = ("ResistKinetic", "ResistEnergy", "ResistFire", "CorpseDelay")


def _header(ws) -> "dict[str, int]":
    return {str(ws.cell(row=1, column=c).value): c
            for c in range(1, ws.max_column + 1)
            if ws.cell(row=1, column=c).value}


def _last_data_row(ws) -> int:
    """最后一条真正有数据的行号；空表返回 FIRST_DATA_ROW - 1。

    不用 ws.max_row：表里可能有带样式但无值的行，追加到 max_row+1 会留空洞。
    """
    for r in range(ws.max_row, FIRST_DATA_ROW - 1, -1):
        if any(ws.cell(row=r, column=c).value not in (None, "")
               for c in range(1, ws.max_column + 1)):
            return r
    return FIRST_DATA_ROW - 1


def _find_row(ws, hdr, pack_id: str, stat_id: str) -> "int | None":
    for r in range(FIRST_DATA_ROW, ws.max_row + 1):
        if (str(ws.cell(row=r, column=hdr["PackId"]).value or "").strip() == pack_id
                and str(ws.cell(row=r, column=hdr["StatId"]).value or "").strip() == stat_id):
            return r
    return None


def upsert(ws, pack_id: str, stat_id: str, value: float) -> str:
    """按 (PackId, StatId) upsert 一行；返回 'updated' / 'appended'。"""
    hdr = _header(ws)
    for col in ("PackId", "Layer", "StatId", "Value"):
        if col not in hdr:
            raise SystemExit(f"[错误] StatPacks 表没有列「{col}」")

    row = _find_row(ws, hdr, pack_id, stat_id)
    if row is None:
        row = max(_last_data_row(ws) + 1, FIRST_DATA_ROW)
        ws.cell(row=row, column=hdr["PackId"], value=pack_id)
        ws.cell(row=row, column=hdr["Layer"], value="Base")
        ws.cell(row=row, column=hdr["StatId"], value=stat_id)
        action = "appended"
    else:
        action = "updated"
    ws.cell(row=row, column=hdr["Value"], value=value)
    return action


def main() -> int:
    wb = load_workbook(CHARS)
    ws = wb["StatPacks"]

    appended = updated = 0
    for pack_id, kinetic, energy, fire, corpse in RESIST_STATS:
        values = (kinetic, energy, fire, corpse)
        for stat_id, value in zip(STAT_COLUMNS, values):
            action = upsert(ws, pack_id, stat_id, value)
            if action == "appended":
                appended += 1
            else:
                updated += 1

    wb.save(CHARS)
    print(f"[ok] StatPacks: {len(RESIST_STATS)} 个 Base 包补 ResistKinetic/Energy/Fire + CorpseDelay"
          f"（追加 {appended} 行，更新 {updated} 行）")
    print(f"wrote {CHARS}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
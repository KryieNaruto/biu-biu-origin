"""生成 data/excel/progression.xlsx —— 局外成长 / 局内遗物 / 升级 / 装备的数据真源。

契约见 docs/architecture/CONTENT_LAYERS.md：**词条（Affix）是唯一原子效果**，
`Options` 表只是「词条怎么组装」。运行期只读 data/generated/progression.json，
xlsx 由本脚本生成、由策划直接改（改完重跑 gen_content_json.py）。

Sheets:
  Affixes     统一词条：ModifyStat 被动属性增量 或 行为动作（触发事件+条件+动作）
  Options     可选奖励：遗物 / 升级选项 / 装备，用 Type 列（OptionType 枚举）区分
  _Meta       schema 版本

为什么用脚本生成 Excel：4 行表头（字段名/类型/中文名/备注）是硬约定，手搓易漏；
脚本保证第一次就合规，重复运行幂等。生成后 **Excel 就是唯一真源**。

用法:
    & $py -B tools\\data_pipeline\\gen_progression_xlsx.py
    & $py -B tools\\data_pipeline\\gen_progression_xlsx.py --out 某目录\\progression.xlsx
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill

ROOT = Path(__file__).resolve().parents[2] / "data" / "excel"
OUT = ROOT / "progression.xlsx"

# v3（T193）：Equipments.WeaponId 直接引用 combat.xlsx/Weapons.Id（characters.xlsx/Weapons 删除）。
# v4（T196）：Relics + LevelUps + Equipments 合并为 Options（Type 用 OptionType 枚举）；删除 AffixLinks。
# v5（T208）：技能 = 词条 + 视觉表现。Affixes 新增 4 条技能动作词条
#             （Dash / WeaponAttack / SwapWeapon / Reload，Trigger=OnCast），供 characters.xlsx/Skills 引用。
SCHEMA_VERSION = 4

HEADER_FILL = PatternFill("solid", fgColor="1F4E78")
NOTE_FILL = PatternFill("solid", fgColor="DDEBF7")
TYPE_FILL = PatternFill("solid", fgColor="F2F2F2")

# 表名 → 列定义。校验器（validate_content_xlsx.py）直接 import 本变量，
# 所以「列定义」只有这一份，生成器与校验器不会漂移。
COLUMNS: "dict[str, list[tuple[str, str, str, str]]]" = {
    "Affixes": [
        ("AffixId", "string", "词条id", "小写下划线，全局唯一；被 Options.Affixes 与 Actors.Affixes 引用"),
        ("ActionKind", "enum:AffixAction", "动作类型", "ModifyStat=被动属性增量（走数值折叠）；SpawnActor/SpawnProjectile/Heal/Knockback/Dash/WeaponAttack/SwapWeapon/Reload=事件行为（走触发系统）。同一行只能属于一类"),
        ("Trigger", "enum:AffixTrigger", "触发事件", "ModifyStat 必须是 Passive；行为动作必须是 OnHit/OnExpire/OnCast"),
        ("StatId", "enum:StatId", "属性id", "仅 ActionKind=ModifyStat 必填；其余留空"),
        ("Value", "float", "值", "ModifyStat 必须是字面量数值；Heal/Knockback 直接用字面量（规则值层已在 T162 删除）"),
        ("Target", "string", "目标物件", "Spawn* 必填，指向 combat.xlsx/Projectiles.Id（T197：Objects 表已删除）；其余留空"),
        ("ConditionTags", "string", "条件标签", "逗号分隔 TagId，空=无条件；ModifyStat 留空"),
        ("AmplifiesDamage", "bool", "增伤词条", "TRUE = 该词条增量参与 DamageBonusMul 放大；原 tag.affix_damage 语义"),
        ("CooldownSeconds", "float", "冷却秒", ">=0；0=每次都触发；ModifyStat 写 0"),
        ("MaxTriggers", "int", "最大触发次数", ">=-1；-1=无限；ModifyStat 写 -1"),
        ("Priority", "int", "优先级", "同一事件按此排序；默认 0"),
        ("Note", "string", "备注", "人读说明"),
    ],
    # T196：可选奖励唯一表。Type 用 OptionType 枚举表达，
    # 原来的 Relics / LevelUps / Equipments 三张表的差异只在这三列上按 Type 表达。
    "Options": [
        ("Id", "string", "奖励id", "小写下划线，全局唯一；装备行同时是 Actors.StartingEquipment 的引用目标"),
        ("Type", "enum:OptionType", "奖励类型", "Relic/LevelUp/Equipment"),
        ("Rarity", "enum:Rarity", "稀有度", "Common/Uncommon/Rare/Legendary；空 = 未配置"),
        ("Affixes", "string", "词条列表", "逗号分隔的 AffixId；至少 1 条，每个都必须存在于 Affixes 且为 ModifyStat"),
        ("Weight", "float", "抽取权重", "仅 Type=LevelUp 必填，>=0；其余行留空"),
        ("GrantWeaponId", "string", "授予武器id", "仅 Type=Equipment 必填，指向 combat.xlsx/Weapons.Id；其余行留空"),
        ("Note", "string", "备注", "人读说明"),
    ],
}

# 表名 → (列定义, 数据行)。校验器预览比对用；不写进 xlsx。
SHEETS: "dict[str, tuple[list, list]]" = {}


def sheet(wb, title: str, rows: "list[tuple[str, str, str, str]]", data: "list[list]"):
    """写一张表：4 行表头 + `#data` 标记行 + 数据行。"""
    SHEETS[title] = (list(rows), list(data))
    ws = wb.create_sheet(title)
    for r in range(1, 5):
        for c, column in enumerate(rows, start=1):
            cell = ws.cell(row=r, column=c, value=column[r - 1])
            cell.fill = HEADER_FILL if r == 1 else (TYPE_FILL if r == 2 else NOTE_FILL)
            cell.font = Font(bold=(r == 1), color="FFFFFF" if r == 1 else "000000", size=10)
            cell.alignment = Alignment(wrap_text=True, vertical="top")
    ws.cell(row=5, column=1, value="#data")
    for i, row in enumerate(data):
        for c, value in enumerate(row, start=1):
            ws.cell(row=6 + i, column=c, value=value)
    for c in range(1, len(rows) + 1):
        ws.column_dimensions[ws.cell(row=1, column=c).column_letter].width = 24
    ws.freeze_panes = "A6"
    return ws


def main(out: "Path | None" = None) -> int:
    """生成 progression.xlsx；``out`` 缺省写 ``data/excel/progression.xlsx``。"""
    out_path = OUT if out is None else Path(out)
    wb = Workbook()
    wb.remove(wb.active)

    sheet(
        wb,
        "Affixes",
        COLUMNS["Affixes"],
        [
            ["affix_belief", "ModifyStat", "Passive", "DamageMul", 0.2, "", "", True, 0, -1, 0, "信念：伤害 +20%（被动折叠）"],
            ["affix_belief_ii", "ModifyStat", "Passive", "DamageMul", 0.5, "", "", True, 0, -1, 0, "信念 II：伤害 +50%（被动折叠）"],
            ["affix_damage_amp", "ModifyStat", "Passive", "DamageBonusMul", 0.3, "", "", True, 0, -1, 0, "增伤强化：其它增伤类词条效果 +30%"],
            # ── T208：技能动作词条（Trigger=OnCast，由 characters.xlsx/Skills 引用）──
            ["affix_skill_dash", "Dash", "OnCast", "", 0, "", "", False, 0, -1, 0, "技能动作：冲刺（给施放者挂 DashState）"],
            ["affix_skill_weapon_attack", "WeaponAttack", "OnCast", "", 0, "", "", False, 0, -1, 0, "技能动作：用当前武器攻击一次"],
            ["affix_skill_swap_weapon", "SwapWeapon", "OnCast", "", 0, "", "", False, 0, -1, 0, "技能动作：切换到下一把武器"],
            ["affix_skill_reload", "Reload", "OnCast", "", 0, "", "", False, 0, -1, 0, "技能动作：把当前武器备弹补满"],
        ],
    )

    sheet(
        wb,
        "Options",
        COLUMNS["Options"],
        [
            # Id, Type, Rarity, Affixes, Weight, GrantWeaponId, Note
            ["relic_belief", "Relic", "", "affix_belief", "", "", "遗物·信念"],
            ["levelup_belief_ii", "LevelUp", "", "affix_belief_ii", 1.0, "", "升级·信念 II"],
            # ★ T193：武器唯一真源 = combat.xlsx/Weapons —— 装备行直接授予 rifle_202。
            ["equip_ak47", "Equipment", "", "affix_belief", "", "rifle_202",
             "AK47：发射普通子弹（combat 武器 rifle_202），词条·信念"],
        ],
    )

    meta = wb.create_sheet("_Meta")
    meta.append(["Key", "Value"])
    meta.append(["SchemaVersion", SCHEMA_VERSION])
    meta.append(["Owner", "design(策划编辑区)"])
    meta.append(["Source", "唯一真源；生成物在 data/generated/，禁止手改"])
    for c in range(1, 3):
        meta.cell(row=1, column=c).fill = HEADER_FILL
        meta.cell(row=1, column=c).font = Font(bold=True, color="FFFFFF")

    out_path.parent.mkdir(parents=True, exist_ok=True)
    wb.save(out_path)
    if out is None:      # 校验器驱动的预览跑不打印，免得混进校验器输出
        print(f"wrote {out_path}")
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="生成 data/excel/progression.xlsx")
    parser.add_argument("--out", default=None, help="输出路径（默认 data/excel/progression.xlsx）")
    args = parser.parse_args()
    sys.exit(main(Path(args.out) if args.out else None))
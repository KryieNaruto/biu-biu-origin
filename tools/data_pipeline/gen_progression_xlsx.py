"""生成 data/excel/progression.xlsx —— 局外成长 / 局内遗物 / 升级 / 装备的数据真源。

契约见 docs/architecture/CONTENT_LAYERS.md：**词条（Affix）是唯一原子效果**，
其余四张表只是「词条怎么组装」。运行期只读 data/generated/progression.json，
xlsx 由本脚本生成、由策划直接改（改完重跑 gen_content_json.py）。

Sheets:
  Affixes     统一词条：ModifyStat 被动属性增量 或 行为动作（触发事件+条件+动作）
  AffixLinks  行为词条 → 宿主
  Relics      局内遗物：一行 = 一个遗物，引用若干词条
  LevelUps    局内升级奖励：一行 = 一个候选，引用若干词条 + 权重
  Equipments  局外装备：一行 = 一件装备，绑定一把武器 + 若干词条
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

SCHEMA_VERSION = 2

HEADER_FILL = PatternFill("solid", fgColor="1F4E78")
NOTE_FILL = PatternFill("solid", fgColor="DDEBF7")
TYPE_FILL = PatternFill("solid", fgColor="F2F2F2")

# 表名 → 列定义。校验器（validate_content_xlsx.py）直接 import 本变量，
# 所以「列定义」只有这一份，生成器与校验器不会漂移。
COLUMNS: "dict[str, list[tuple[str, str, str, str]]]" = {
    "Affixes": [
        ("AffixId", "string", "词条id", "小写下划线，全局唯一；被 Relics/LevelUps/Equipments.Affixes 与 AffixLinks.AffixId 引用"),
        ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
        ("ActionKind", "enum:AffixAction", "动作类型", "ModifyStat=被动属性增量（走数值折叠）；SpawnActor/SpawnProjectile/Heal/Knockback=事件行为（走触发系统）。同一行只能属于一类"),
        ("Trigger", "enum:AffixTrigger", "触发事件", "ModifyStat 必须是 Passive；行为动作必须是 OnHit/OnExpire"),
        ("StatId", "enum:StatId", "属性id", "仅 ActionKind=ModifyStat 必填；其余留空"),
        ("Value", "float", "值", "ModifyStat 必须是字面量数值；Heal/Knockback 直接用字面量（规则值层已在 T162 删除）"),
        ("Target", "string", "目标物件", "Spawn* 必填，指向 combat.xlsx/Objects.Id；其余留空"),
        ("ConditionTags", "string", "条件标签", "逗号分隔 TagId，空=无条件；ModifyStat 留空"),
        ("CooldownSeconds", "float", "冷却秒", ">=0；0=每次都触发；ModifyStat 写 0"),
        ("MaxTriggers", "int", "最大触发次数", ">=-1；-1=无限；ModifyStat 写 -1"),
        ("Priority", "int", "优先级", "同一事件按此排序；默认 0"),
        ("Note", "string", "备注", "人读说明"),
    ],
    # 行为词条挂在哪个宿主上（被动 ModifyStat 词条不挂宿主，由 Relics/LevelUps/Equipments 引用）
    "AffixLinks": [
        ("OwnerKind", "enum:AffixOwnerKind", "宿主类型", "Projectile / Weapon"),
        ("OwnerId", "string", "宿主id", "Projectile→combat.xlsx/Projectiles.Id；Weapon→combat.xlsx/Weapons.Id"),
        ("Slot", "int", "槽位", "0..3，同一 owner 内唯一；每个 owner 最多 4 条"),
        ("AffixId", "string", "词条id", "指向 Affixes.AffixId；必须是行为类词条（不能挂 ModifyStat）"),
        ("Note", "string", "备注", "人读说明"),
    ],
    "Relics": [
        ("Id", "string", "遗物id", "小写下划线，全局唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
        ("Affixes", "string", "词条列表", "逗号分隔的 AffixId；每个都必须存在于 Affixes"),
        ("Note", "string", "备注", "人读说明"),
    ],
    "LevelUps": [
        ("Id", "string", "升级奖励id", "小写下划线，全局唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
        ("Affixes", "string", "词条列表", "逗号分隔的 AffixId；每个都必须存在于 Affixes"),
        ("Weight", "float", "权重", ">0 的抽取权重；0 会让该候选永远抽不到"),
        ("Note", "string", "备注", "人读说明"),
    ],
    "Equipments": [
        ("Id", "string", "装备id", "小写下划线，全局唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
        ("WeaponId", "string", "武器id", "指向 characters.xlsx/Weapons.Id；必须是真实存在的武器行"),
        ("Affixes", "string", "词条列表", "逗号分隔的 AffixId；每个都必须存在于 Affixes"),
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
            ["affix_belief", "affix.belief", "ModifyStat", "Passive", "DamageMul", 0.2, "", "", 0, -1, 0, "信念：伤害 +20%（被动折叠）"],
            ["affix_belief_ii", "affix.belief_ii", "ModifyStat", "Passive", "DamageMul", 0.5, "", "", 0, -1, 0, "信念 II：伤害 +50%（被动折叠）"],
            ["affix_expire_spawn_slime", "", "SpawnActor", "OnExpire", "", 0, "slime_401", "", 0, 1, 0, "追踪箭寿终时孵化一只史莱姆（A/B 种子）"],
            ["affix_hit_heal_5", "", "Heal", "OnHit", "", 5, "", "", 0, -1, 0, "命中后给开火者回 5 点血"],
            ["affix_hit_knock_3", "", "Knockback", "OnHit", "", 3, "", "", 0, -1, 0, "命中后给目标水平冲量 3"],
        ],
    )

    sheet(
        wb,
        "AffixLinks",
        COLUMNS["AffixLinks"],
        [
            ["Projectile", "proj_bullet_501", 0, "affix_hit_heal_5", "能量弹命中回复开火者 5 点血"],
            ["Projectile", "proj_bullet_501", 1, "affix_hit_knock_3", "能量弹命中推开目标"],
            ["Projectile", "proj_bullet_501", 2, "affix_expire_spawn_slime", "能量弹寿终孵化史莱姆"],
        ],
    )

    sheet(
        wb,
        "Relics",
        COLUMNS["Relics"],
        [
            ["relic_belief", "relic.belief", "affix_belief", "遗物·信念"],
        ],
    )

    sheet(
        wb,
        "LevelUps",
        COLUMNS["LevelUps"],
        [
            ["levelup_belief_ii", "levelup.belief_ii", "affix_belief_ii", 1.0, "升级·信念 II"],
        ],
    )

    sheet(
        wb,
        "Equipments",
        COLUMNS["Equipments"],
        [
            # ★ T150：武器真源改向 characters.xlsx/Weapons —— ak47 行由
            #   tools/data_pipeline/migrate_variant_progression.py 幂等补入（数值暂借
            #   pistol_legacy，combat 契约仍走 rifle_202）。
            ["equip_ak47", "equip.ak47", "ak47", "affix_belief",
             "AK47：发射普通子弹（combat 契约 rifle_202），词条·信念"],
            # ★ T160：把现有 5 个变体的 VariantAssembly.Weapon 迁成出生装备。
            # 运行期玩家的武器**只**从 StartingEquipment 解析，So 这些行是它们能开火的前提。
            ["equip_pistol_basic", "equip.pistol_basic", "pistol_basic", "",
             "T160 由 VariantAssembly.Weapon 迁移"],
            ["equip_cannon_heavy", "equip.cannon_heavy", "cannon_heavy", "",
             "T160 由 VariantAssembly.Weapon 迁移"],
            ["equip_smg_light", "equip.smg_light", "smg_light", "",
             "T160 由 VariantAssembly.Weapon 迁移"],
            ["equip_ricochet_lucky", "equip.ricochet_lucky", "ricochet_lucky", "",
             "T160 由 VariantAssembly.Weapon 迁移"],
            ["equip_orb_elemental", "equip.orb_elemental", "orb_elemental", "",
             "T160 由 VariantAssembly.Weapon 迁移"],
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
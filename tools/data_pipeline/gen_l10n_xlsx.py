"""生成 data/excel/l10n.xlsx —— 全项目唯一的中文名真源（2026-11-06）。

⚠️ **历史骨架，勿重跑**：Tags/combat DisplayKey 已随 T204/T203 删除，
本脚本仅保留作历史骨架（重跑会用旧骨架覆盖手改内容）。

为什么单独一个文件
------------------
`combat.xlsx` / `characters.xlsx` 的 `DisplayKey` 列**明文规定不写中文**（见两张表的第 4 行备注），
它是**本地化 key**，不是显示名。所以中文名必须另有一张表，且：

  · 图鉴（`gen_codex.py`）读它 → 策划改完名字重跑图鉴就能看到；
  · 将来的游戏 UI 读它 → **同一份数据，两个消费方**，不会出现"图鉴叫飞弹、游戏里叫炮弹"。

为什么不写死在 Python 里
------------------------
写进脚本 = 中文名变成代码常量，违反规则 4（数值/文案走 Excel）。而且加一个新武器就得改脚本。

表结构
------
一把 `Key` 覆盖三类 key，前缀决定查谁：

| Key 前缀 | 例子 | 谁在用 |
|---|---|---|
| `actor.*` | `actor.slime_401` | `Actors.DisplayKey` |
| `item.*` | `item.pistol_101` | `combat.xlsx/Weapons.DisplayKey` |
| `proj.*` | `proj.bullet_101` | `combat.xlsx/Projectiles.DisplayKey` |
| `fx.*` | `fx.muzzle_small` | `combat.xlsx/Effects.DisplayKey` |
| 枚举名 | `Kinetic` / `Pierce` / `Semi` | 表里的枚举单元格（`Motion` / `Trigger` …） |

枚举名那一类是**图鉴直接要显示但我没有本地化 key** 的，所以复用枚举值本身当 key。
（`Tags` 表与 `TagId` 已在 T204 删除，`tag.*` 前缀不再需要。）
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "data" / "excel" / "l10n.xlsx"

SCHEMA_VERSION = 1

# ═══════════════════════════════════════════════════════════════════════════
# 1. 物体显示名（key = DisplayKey）
# ═══════════════════════════════════════════════════════════════════════════
OBJECTS = [
    # 人物
    ("actor.player_hero",         "初代勇者"),
    ("actor.test_hero",           "标准测试者"),
    ("actor.test_hero_tank",      "重甲测试者"),
    ("actor.test_hero_agile",     "敏捷测试者"),
    ("actor.test_hero_lucky",     "幸运测试者"),
    ("actor.test_hero_elemental", "元素测试者"),
    ("actor.chosen_hero",         "天选者"),
    # 怪物
    ("actor.goblin_grunt",        "哥布林杂兵"),
    ("actor.goblin_archer",       "哥布林弓手"),
    ("actor.goblin_shaman",       "哥布林萨满"),
    ("actor.ogre_brute",          "食人魔重锤"),
    ("actor.slime_401",           "分裂史莱姆"),
    ("actor.slime_402",           "爆裂史莱姆"),
    ("actor.slime_403",           "自爆史莱姆"),
    ("char.training_dummy",       "训练假人"),
    # 武器
    ("item.pistol_101",           "制式手枪"),
    ("item.smg_102",              "速射手枪"),
    ("item.revolver_103",         "重型左轮"),
    ("item.bow_201",              "猎弓"),
    ("item.rifle_202",            "突击步枪"),
    ("item.sniper_203",           "狙击步枪"),
    ("item.club_401",             "巨力木棒"),
    ("item.orb_501",              "法术法球"),
    # 子弹
    ("proj.bullet_101",           "标准弹"),
    ("proj.bullet_102",           "穿透弹"),
    ("proj.bullet_103",           "重弹"),
    ("proj.arrow_202",            "穿甲箭"),
    ("proj.bullet_201",           "追踪弹"),
    ("proj.bullet_301",           "爆炸弹"),
    ("proj.bullet_501",           "能量弹"),
    ("proj.bullet_hero_pistol",   "手枪弹"),
    ("proj.bullet_hero_cannon",   "重炮弹"),
    ("proj.bullet_hero_smg",      "冲锋枪弹"),
    ("proj.bullet_hero_ricochet", "幸运弹"),
    ("proj.bullet_hero_orb",      "元素球"),
    # 特效
    ("fx.muzzle_small",           "枪口火焰"),
    ("fx.hit_spark",              "命中火花"),
    ("fx.bomb_burst",             "爆炸爆散"),
]

# ═══════════════════════════════════════════════════════════════════════════
# 2. 枚举值（key = 枚举成员名，直接出现在表里的单元格）
# ═══════════════════════════════════════════════════════════════════════════
ENUMS = [
    # Trigger（武器触发方式）
    ("Auto",          "全自动"), ("Semi",     "半自动"),
    ("Charge",        "蓄力"),   ("Hold",     "按住"),   ("Triggered", "触发"),
    ("Manual",        "手动"),
    # Delivery（投送方式）
    ("Projectile",    "投射物"), ("Melee",    "近战"),
    # ProjectileMotion（运动方式）
    ("Straight",      "直线"),   ("Orbit",    "环绕"),   ("Wave",   "波浪"),
    ("Boomerang",     "回旋"),   ("Spiral",   "螺旋"),   ("Anchor", "锚定"),
    # DamageType 等共用
    ("None",          "无"),
    # ActorKind
    ("Player",        "玩家"),   ("Monster",  "怪物"),   ("Elite",  "精英"),
    ("Boss",          "首领"),   ("Summon",   "召唤物"), ("Destructible", "可破坏物"),
    # TeamId
    ("Enemy",         "敌方"),   ("Neutral",  "中立"),
    # ControlScheme
    ("PlayerInput",   "玩家操控"), ("Ai",     "AI 操控"), ("Script", "脚本操控"),
    # SkillKind
    ("data",          "数据技能"), ("fire_projectile", "发射子弹"),
    # SkillSlot
    ("Dash",          "冲刺"),   ("PrimaryAttack", "左键攻击"), ("WeaponSwap", "切武器"),
    ("Signature",     "大招"),   ("Interact", "交互"),
    # AI 行为（后续会用到）
    ("Aggressive",    "主动"),   ("Defensive", "防守"),  ("Passive", "被动"),
    ("Patrol",        "巡逻"),   ("Flee",     "逃跑"),
]

# ═══════════════════════════════════════════════════════════════════════════
# 3. 括号里显示的单位 / 图标（图鉴用，纯展示）
# ═══════════════════════════════════════════════════════════════════════════
UNITS = [
    ("unit.hp",        "生命"),
    ("unit.mana",      "法力"),
    ("unit.armor",     "护甲"),
    ("unit.speed",     "移速"),
    ("unit.damage",    "伤害"),
    ("unit.rate",      "射速"),
    ("unit.range",     "射程"),
]

COLUMNS = ["Key", "Zh", "Note"]


def main() -> int:
    wb = Workbook()
    ws = wb.active
    ws.title = "L10n"

    # 四行表头，与其它主题文件一致：字段名 / 类型 / 中文名 / 备注
    ws.append(COLUMNS)
    ws.append(["string", "string", "string"])
    ws.append(["键", "中文名", "给策划看的说明（可空）"])
    ws.append(["★ 唯一真源：图鉴与游戏 UI 都读这里。前缀 actor./item./proj./fx. 或枚举名",
               "★ 直接把中文写在这里，改完重跑 gen_codex.py 即可看到",
               "留空即可；只在语义容易误解时填"])
    ws.append(["#data"])  # 第 5 行：#data 数据起始标记

    row = len(COLUMNS) and 6
    for key, zh in OBJECTS:
        ws.append([key, zh, None])
    for key, zh in ENUMS:
        ws.append([key, zh, None])
    for key, zh in UNITS:
        ws.append([key, zh, None])

    # 样式
    head_fill = PatternFill("solid", fgColor="1F4E79")
    for c in range(1, len(COLUMNS) + 1):
        cell = ws.cell(row=1, column=c)
        cell.font = Font(bold=True, color="FFFFFF")
        cell.fill = head_fill
        cell.alignment = Alignment(horizontal="center", vertical="center")
    for c in range(1, len(COLUMNS) + 1):
        ws.cell(row=3, column=c).font = Font(bold=True)
        ws.cell(row=4, column=c).alignment = Alignment(wrap_text=True, vertical="top")
    for r in range(1, ws.max_row + 1):
        ws.cell(row=r, column=1).alignment = Alignment(vertical="center")
        ws.cell(row=r, column=2).alignment = Alignment(vertical="center")
    ws.column_dimensions["A"].width = 30
    ws.column_dimensions["B"].width = 20
    ws.column_dimensions["C"].width = 50
    ws.row_dimensions[4].height = 42
    ws.freeze_panes = "A6"

    # _Meta
    meta = wb.create_sheet("_Meta")
    meta.append(["Key", "Value"])
    meta.append(["SchemaVersion", SCHEMA_VERSION])
    meta.append(["Owner", "design(策划编辑区)"])
    meta.append(["Source", "手工维护；tools/data_pipeline/gen_l10n_xlsx.py 仅在首次生成时使用"])

    OUT.parent.mkdir(parents=True, exist_ok=True)
    wb.save(OUT)
    total = len(OBJECTS) + len(ENUMS) + len(UNITS)
    print(f"[ok] {OUT}")
    print(f"     物体 {len(OBJECTS)} · 枚举 {len(ENUMS)} · 单位 {len(UNITS)} = {total} 条")
    return 0


if __name__ == "__main__":
    sys.exit(main())

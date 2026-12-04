"""生成 data/excel/characters.xlsx —— 角色抽象的数据真源（v9）。

为什么用脚本生成 Excel 而不是让策划手动建：表头 4 行（字段名/类型/中文名/备注）是本项目的
硬约定（ARCHITECTURE.md §4.2），手搓容易漏；脚本生成保证第一次就合规，重复运行幂等。
生成之后 **Excel 就是唯一真源**，改数值请直接改 xlsx（或本脚本后重跑），不要改 data/generated/。

Sheets:
  Actors           角色定义：每个可生成角色一行（类型 + 阵营 + 控制 + 数值包 + 技能包 + 装配模块 + 外观/镜头）
  StatPacks        数值包：每行 = 某个包在某一层里的一项数值（(PackId, Layer, StatId) 唯一）
  Skills           技能：每行 = 一个技能（若干词条 + 视觉表现），被 SkillLoads.SkillId 引用
  SkillLoads       技能包：每行 = 某个包在某槽位装哪个技能（只存 SkillId，行为由该技能的词条决定）
  CameraPacks      镜头包：跟随参数
  _Meta            schema 版本

  武器表不在本文件：唯一真源 = combat.xlsx/Weapons（T193 删除 characters.xlsx/Weapons）。

v9 变更（T195）：Characters + Assemblies + VariantAssembly 合并为 Actors（每个可生成角色一行）。

v4 变更（相对 v3）：
  - SkillLoads 的 ProjectileId 列（原为「武器行 id」）拆成两列：
      WeaponId     = 哪把枪（武器行 id，查 Weapons.Id 拿伤害/弹速/射程）
      ProjectileId = 子弹长什么样（抛射物外观 id，只给射击技能/命令门面用）
    原因：v1 用武器 id 兼作子弹外观 id，两者都是 string，编译期毫无报错，
    运行期表现为「外观按不存在的抛射物查表」。拆开后抛射物表将来独立不必再动技能行形状。
    硬约束：同一行 WeaponId != ProjectileId（值故意不同），数据校验会打中文警告。

T171：砍到最小可玩原型（初代勇者 first_hero + AK47）。本脚本只保留被引用的那几行，
其余全部删除；列定义 / 四行表头 / _Meta 不变。
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill

ROOT = Path(__file__).resolve().parents[2] / "data" / "excel"
OUT = ROOT / "characters.xlsx"

# v6：CameraPacks 新增 LookAheadRatio / LookAheadMaxMeters，FollowLerp 改名为 FollowRatePerSecond（与运行时语义对齐）
# v7（T192）：VisualPacks 表迁到 combat.xlsx/ArtPacks（外观唯一真源）。
# v8（T193）：删除 Weapons 表，武器唯一真源=combat.xlsx/Weapons；SkillLoads/VariantAssembly 直接引用 combat 武器 id。
# v9（T195）：Characters+Assemblies+VariantAssembly 合并为 Actors（每个可生成角色一行）。
# v10（T209）：删除 InputPacks 表与 Actors.EquipmentPackage/VisualSlot/InputPack、SkillLoads.ProjectileId、CameraPacks.Height/FovDegrees。
# v11（T210）：StatPacks 固定面 58→15（新增 KnockbackPower），SkillLoads 删除 ManaCost（法力系统整体删除）。
# v12（T208）：新增 Skills 表（技能 = 词条 + 视觉表现）；SkillLoads 收缩为 LoadoutId/Slot/SkillId/CooldownSeconds/Note。
# v13（T221）：Skills 新增 Action 列（技能动作回归技能表）；Affixes 只收可设数值的词条。
SCHEMA_VERSION = 13

HEADER_FILL = PatternFill("solid", fgColor="1F4E78")
NOTE_FILL = PatternFill("solid", fgColor="DDEBF7")
TYPE_FILL = PatternFill("solid", fgColor="F2F2F2")

# 表名 → (列定义, 数据行)。`sheet()` 写入时顺带登记一份，供构建期校验器读
# （validate_content_xlsx.py 的 `_preview_generated_rows` 拿它做「生成器 vs xlsx」的枚举列比对）。
# 不写进 xlsx、不参与生成结果，只是把 main() 的调用实参留一个只读出口。
SHEETS: "dict[str, tuple[list, list]]" = {}


def sheet(wb, title: str, rows: list[tuple[str, str, str, str]], data: list[list]):
    """写一张表：4 行表头（字段名/类型/中文名/备注）+ `#data` 标记行 + 数据行。"""
    SHEETS[title] = (list(rows), list(data))
    ws = wb.create_sheet(title)
    for r in range(1, 5):
        for c, column in enumerate(rows, start=1):
            cell = ws.cell(row=r, column=c, value=column[r - 1])
            cell.fill = HEADER_FILL if r == 1 else (TYPE_FILL if r == 2 else NOTE_FILL)
            cell.font = Font(bold=(r == 1), color="FFFFFF" if r == 1 else "000000", size=10)
            cell.alignment = Alignment(wrap_text=True, vertical="top")
    ws.cell(row=5, column=1, value="#data")  # 数据起始标记行，便于人眼阅读
    for i, row in enumerate(data):
        for c, value in enumerate(row, start=1):
            ws.cell(row=6 + i, column=c, value=value)
    for c in range(1, len(rows) + 1):
        ws.column_dimensions[ws.cell(row=1, column=c).column_letter].width = 22
    ws.freeze_panes = "A6"
    return ws


def main(out: "Path | None" = None) -> int:
    """生成 characters.xlsx。``out`` 缺省时写 ``data/excel/characters.xlsx``。"""
    out_path = OUT if out is None else Path(out)
    wb = Workbook()
    wb.remove(wb.active)

    # ─────────────────────────────── Actors ───────────────────────────────
    # v9（T195）：Characters + Assemblies + VariantAssembly 合并为一张表。
    # 每个可生成角色一行，装配模块（原 Assemblies.Modules ∪ VariantAssembly.ExtraModules）
    # 与外观/镜头/手柄（原 VariantAssembly 各列）同在这一行，避免同 id 跨三张表对不齐。
    sheet(
        wb,
        "Actors",
        [
            ("Id", "string", "角色id", "小写下划线，全局唯一；= ActorDefinition.Id"),
            ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
            ("DisplayName", "string", "显示名", "HUD 中文覆写；空 = 用 DisplayKey 的 l10n"),
            ("VariantTag", "string", "变体标签", "HUD 小字，如「变体 · 重甲」；空串 = 不画"),
            ("Group", "string", "装配分组", "隐式装配分组；同组共享 Modules 语义"),
            ("Kind", "enum:ActorKind", "角色类型", "Player/Monster/Elite/Boss/Summon/Destructible"),
            ("DefaultTeam", "enum:TeamId", "默认阵营", "怪物与角色同源，靠这一列区分敌我"),
            ("Control", "enum:ControlScheme", "控制方案", "PlayerInput/Ai/Script；夺舍只改这个"),
            ("Modules", "string", "模块集合",
             "装配模块 ∪ 变体追加模块（逗号分隔的 CharacterModuleSet 成员；宿主按它挂系统族）"),
            ("BasePackage", "string", "基础数值包", "必填，指向 StatPacks.Base"),
            ("GrowthPackage", "string", "成长数值包", "可空"),
            ("SkillLoadout", "string", "技能包", "指向 SkillLoads.LoadoutId"),
            ("Weapon", "string", "武器行", "指向 combat.xlsx/Weapons.Id；空 = 不带武器"),
            ("VisualPack", "string", "外观包", "指向 combat.xlsx/ArtPacks.Id"),
            ("CameraPack", "string", "镜头包", "指向 CameraPacks.Id；空 = 用默认"),
            ("Affixes", "string", "词条列表",
             "逗号分隔 AffixId；该人物常驻的被动技能/词条"),
            ("StartingEquipment", "string", "出生装备",
             "指向 progression.xlsx/Equipments.Id；空 = 空手，不能攻击"),
            ("HitRadius", "float", "受击半径", "米"),
            ("HitHeight", "float", "受击高度", "米"),
            ("Note", "string", "备注", "说明这个角色为什么这么配"),
        ],
        [
            ["first_hero", "char.first_hero", "初代勇者", "变体 · 标准", "hero", "Player", "Player",
             "PlayerInput",
             "move_standard,aim_cursor,fire_primary,input_cursor,camera_ortho_topdown,hud_character",
             "first_hero_base", "first_hero_growth", "first_hero_kit", "rifle_202", "lit_test_hero",
             "follow_std", "affix_belief", "equip_ak47", 0.45, 1.8,
             "初代勇者（测试人物装配）"],
            ["test_dummy", "char.training_dummy", "训练假人", "测试对象", "dummy", "Monster", "Enemy",
             "Script",
             "move_standard,aim_cursor",
             "dummy_base", "", "dummy_kit", "", "vp_dummy", "follow_dummy", "", "",
             0.45, 1.8, "训练假人"],
        ],
    )

    # ─────────────────────────────── StatPacks ───────────────────────────────
    stat_pack_columns = [
        ("PackId", "string", "数值包id", "同一 PackId 的多行 = 同一层的多个数值"),
        ("Layer", "enum:StatLayer", "层", "Base/Growth；Base 是绝对值，Growth 是差量"),
        ("StatId", "enum:StatId", "属性id", "必须存在于 StatId 枚举；号段规则见 docs/rules/05"),
        ("Value", "float", "值", "倍率型(以 Mul 结尾)默认 1.0"),
    ]
    stat_pack_data = [
        # ★ T210/T221 固定面：每个角色数值包都写满 16 个 StatId（缺省值写 0 / 1），
            #   这样「没配」与「配成 0」不再混为一谈（红线 15）。
            #   KnockbackPower 是新增「击退强度」（Base=1.0、Growth=0）。
            #   MagazineSizeAdd 是 T221 新增「弹匣容量加成」（Base=0、Growth=0）。
            # ── first_hero_base（Base 绝对值）──
            ["first_hero_base", "Base", "Armor", 6],
            ["first_hero_base", "Base", "ArmorK", 100],
            ["first_hero_base", "Base", "CritChance", 0.05],
            ["first_hero_base", "Base", "CritMultiplier", 1.75],
            ["first_hero_base", "Base", "Damage", 0],
            ["first_hero_base", "Base", "DamageBonusMul", 1],
            ["first_hero_base", "Base", "DamageMul", 1],
            ["first_hero_base", "Base", "HpMax", 120],
            ["first_hero_base", "Base", "HurtInvulnTime", 0.6],
            ["first_hero_base", "Base", "KnockbackPower", 1.0],
            ["first_hero_base", "Base", "KnockbackResist", 0.35],
            ["first_hero_base", "Base", "Luck", 3],
            ["first_hero_base", "Base", "LuckMul", 1],
            ["first_hero_base", "Base", "MagazineSizeAdd", 0],
            ["first_hero_base", "Base", "MoveSpeed", 5.2],
            ["first_hero_base", "Base", "MoveSpeedMul", 1],
            # ── first_hero_growth（Growth 差量）──
            ["first_hero_growth", "Growth", "Armor", 0],
            ["first_hero_growth", "Growth", "ArmorK", 0],
            ["first_hero_growth", "Growth", "CritChance", 0],
            ["first_hero_growth", "Growth", "CritMultiplier", 0],
            ["first_hero_growth", "Growth", "Damage", 0],
            ["first_hero_growth", "Growth", "DamageBonusMul", 0],
            ["first_hero_growth", "Growth", "DamageMul", 0],
            ["first_hero_growth", "Growth", "HpMax", 10],
            ["first_hero_growth", "Growth", "HurtInvulnTime", 0],
            ["first_hero_growth", "Growth", "KnockbackPower", 0],
            ["first_hero_growth", "Growth", "KnockbackResist", 0],
            ["first_hero_growth", "Growth", "Luck", 0],
            ["first_hero_growth", "Growth", "LuckMul", 0],
            ["first_hero_growth", "Growth", "MagazineSizeAdd", 0],
            ["first_hero_growth", "Growth", "MoveSpeed", 0],
            ["first_hero_growth", "Growth", "MoveSpeedMul", 0],
            # ── rifle_202_stats（T241：武器自带的「人物属性」包；Growth = 增量，0 = 不改变持有者）──
            #   顺序必须与 first_hero_base 的 StatId 顺序一致，编辑器自检据此断言「武器与人物基础数值组件标签一致」。
            ["rifle_202_stats", "Growth", "Armor", 0],
            ["rifle_202_stats", "Growth", "ArmorK", 0],
            ["rifle_202_stats", "Growth", "CritChance", 0],
            ["rifle_202_stats", "Growth", "CritMultiplier", 0],
            ["rifle_202_stats", "Growth", "Damage", 0],
            ["rifle_202_stats", "Growth", "DamageBonusMul", 0],
            ["rifle_202_stats", "Growth", "DamageMul", 0],
            ["rifle_202_stats", "Growth", "HpMax", 0],
            ["rifle_202_stats", "Growth", "HurtInvulnTime", 0],
            ["rifle_202_stats", "Growth", "KnockbackPower", 0],
            ["rifle_202_stats", "Growth", "KnockbackResist", 0],
            ["rifle_202_stats", "Growth", "Luck", 0],
            ["rifle_202_stats", "Growth", "LuckMul", 0],
            ["rifle_202_stats", "Growth", "MagazineSizeAdd", 0],
            ["rifle_202_stats", "Growth", "MoveSpeed", 0],
            ["rifle_202_stats", "Growth", "MoveSpeedMul", 0],
    ]
    # dummy_base = first_hero_base 的克隆：只覆盖假人需要的 4 项，其余与 first_hero_base 一致。
    _dummy_overrides = {
        "HpMax": 100000,
        "HurtInvulnTime": 0,
        "KnockbackResist": 1,
        "MoveSpeed": 0,
    }
    for _pack, _layer, _stat, _value in tuple(stat_pack_data):
        if _pack == "first_hero_base" and _layer == "Base":
            stat_pack_data.append(
                ["dummy_base", _layer, _stat, _dummy_overrides.get(_stat, _value)]
            )
    sheet(wb, "StatPacks", stat_pack_columns, stat_pack_data)

    # ─────────────────────────────── Skills ───────────────────────────────
    # T221：技能 = 动作（Action）+ 可挂载的词条（只收可设数值的修正）+ 视觉表现。
    # 动作属于技能本身（换弹/射击/冲刺/切枪），不是词条 —— 它没有可调数值。
    sheet(
        wb,
        "Skills",
        [
            ("Id", "int", "技能id", "技能主键，> 0；被 SkillLoads.SkillId 引用（0 = 留空，沿用旧语义）"),
            ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
            ("Action", "enum:SkillAction", "技能动作",
             "None/WeaponAttack/Dash/SwapWeapon/Reload；动作属于技能，不属于词条"),
            ("Affixes", "string", "词条列表",
             "逗号分隔的 progression.xlsx/Affixes.AffixId；只收可设数值的修正（非 ModifyStat 以外的行为词条）且 Trigger=OnCast；空 = 无"),
            ("Vfx", "string", "视觉表现", "指向 combat.xlsx/Effects.Id；空 = 无特效"),
            ("Note", "string", "备注", "人读说明"),
        ],
        [
            # Id, DisplayKey, Action, Affixes, Vfx, Note
            [1002, "skill.dash", "Dash", "", "", "冲刺（Shift）"],
            [1112, "skill.fire", "WeaponAttack", "", "", "武器攻击（左键）"],
            [1202, "skill.swap", "SwapWeapon", "", "", "切换武器（Q）"],
            [1309, "skill.signature", "None", "", "", "角色独有技能（R，当前为空）"],
            [1402, "skill.interact", "None", "", "", "交互（F，当前为空）"],
            [1502, "skill.reload", "Reload", "", "", "换弹：补满当前武器弹匣"],
            [1009, "skill.none", "None", "", "", "假人无技能（Dash）"],
            [1119, "skill.none", "None", "", "", "假人无技能（PrimaryAttack）"],
            [1219, "skill.none", "None", "", "", "假人无技能（WeaponSwap）"],
            [1319, "skill.none", "None", "", "", "假人无技能（Signature）"],
            [1419, "skill.none", "None", "", "", "假人无技能（Interact）"],
        ],
    )

    # ─────────────────────────────── SkillLoads ───────────────────────────────
    # 槽位号：1=Dash 2=PrimaryAttack 3=WeaponSwap 4=Signature 5=Interact
    # T208：技能行为由 Skills.Affixes 决定，技能包只声明「哪个槽装哪个技能 + 冷却」。
    sheet(
        wb,
        "SkillLoads",
        [
            ("LoadoutId", "string", "技能包id", "指向 Actors.SkillLoadout"),
            ("Slot", "enum:SkillSlot", "槽位", "Dash/PrimaryAttack/WeaponSwap/Signature/Interact"),
            ("SkillId", "int", "技能id", "指向 Skills.Id；0 = 该槽留空"),
            ("CooldownSeconds", "float", "冷却", "秒；本行覆盖技能默认冷却"),
            ("Note", "string", "备注", "说明这个槽为什么这么配"),
        ],
        [
            ["first_hero_kit", "Dash", 1002, 1.2, "冲刺（Shift）"],
            ["first_hero_kit", "PrimaryAttack", 1112, 0.14, "瞄准射击（左键）"],
            ["first_hero_kit", "WeaponSwap", 1202, 1.0, "切换武器（Q）"],
            ["first_hero_kit", "Signature", 1309, 12.0, "角色独有技能（R）"],
            ["first_hero_kit", "Interact", 1402, 1.0, "交互（F）"],
            ["dummy_kit", "Dash", 1009, 0, "假人无技能"],
            ["dummy_kit", "PrimaryAttack", 1119, 0, "假人无技能"],
            ["dummy_kit", "WeaponSwap", 1219, 0, "假人无技能"],
            ["dummy_kit", "Signature", 1319, 0, "假人无技能"],
            ["dummy_kit", "Interact", 1419, 0, "假人无技能"],
            ["rifle_kit", "Signature", 1502, 1.5, "武器自带：换弹"],
        ],
    )

    # ─────────────────────────────── CameraPacks ───────────────────────────────
    sheet(
        wb,
        "CameraPacks",
        [
            ("Id", "string", "镜头包id", "指向 Actors.CameraPack"),
            ("Distance", "float", "距离", "米"),
            ("FollowRatePerSecond", "float", "跟随收敛速率",
             "每秒收敛速率，必须 > 0；越大越跟手（帧率无关）。"
             "★不是每帧 lerp 系数：代码按 1-exp(-rate*dt) 算，填 0.14 会慢到几乎不动"),
            ("LookAheadRatio", "float", "瞄准偏移幅度",
             "按可视高度的比例；0 = 不偏移。越大准星方向看得越远"),
            ("LookAheadMaxMeters", "float", "瞄准偏移上限",
             "米；0 = 不封顶。防止大视野下偏移把角色推出屏幕"),
        ],
        [
            ["follow_std", 12.0, 10.0, 0.18, 1.6],
            ["follow_dummy", 12.0, 10.0, 0.18, 1.6],
        ],
    )

    # Meta：schema 版本（ARCHITECTURE §4.2 校验点 ④）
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
    if out is None:      # 预览跑（校验器驱动）不打印，免得混进校验器的输出
        print(f"wrote {out_path}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
"""生成 data/excel/characters.xlsx —— 角色抽象的数据真源（v4）。

为什么用脚本生成 Excel 而不是让策划手动建：表头 4 行（字段名/类型/中文名/备注）是本项目的
硬约定（ARCHITECTURE.md §4.2），手搓容易漏；脚本生成保证第一次就合规，重复运行幂等。
生成之后 **Excel 就是唯一真源**，改数值请直接改 xlsx（或本脚本后重跑），不要改 data/generated/。

Sheets:
  Characters       角色定义：类型 + 默认阵营 + 控制方案 + 数值包组合 + 技能包
  StatPacks        数值包：每行 = 某个包在某一层里的一项数值（(PackId, Layer, StatId) 唯一）
  SkillLoads       技能包：每行 = 某个包在某槽位装哪个技能（含 Kind/WeaponId/ProjectileId）
  Assemblies       装配：模块集合（哪些系统族参与）
  VariantAssembly  变体：一行 = 一个可玩变体（数值包组合 + 技能包 + 武器 + 外观/镜头/手柄）
  VisualPacks      外观包：模型/材质/尺寸
  CameraPacks      镜头包：跟随参数
  InputPacks       手柄包：灵敏度/死区
  Weapons          武器表：伤害/弹速/射程/散布/暴击/弹丸数
  _Meta            schema 版本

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
SCHEMA_VERSION = 6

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

    # ─────────────────────────────── Characters ───────────────────────────────
    sheet(
        wb,
        "Characters",
        [
            ("Id", "string", "角色id", "小写下划线，全局唯一；= ActorDefinition.Id"),
            ("DisplayKey", "string", "显示名key", "本地化 key，不写中文"),
            ("Kind", "enum:ActorKind", "角色类型", "Player/Monster/Elite/Boss/Summon/Destructible"),
            ("DefaultTeam", "enum:TeamId", "默认阵营", "怪物与角色同源，靠这一列区分敌我"),
            ("Control", "enum:ControlScheme", "控制方案", "PlayerInput/Ai/Script；夺舍只改这个"),
            ("BasePackage", "string", "基础数值包", "必填，指向 StatPacks.Base"),
            ("GrowthPackage", "string", "成长数值包", "可空"),
            ("EquipmentPackage", "string", "装备数值包", "可空"),
            ("SkillLoadout", "string", "技能包", "指向 SkillLoads.LoadoutId"),
            ("HitRadius", "float", "受击半径", "米"),
            ("HitHeight", "float", "受击高度", "米"),
            ("VisualSlot", "int", "视图槽位", "表现层选模型用；逻辑层不解释"),
        ],
        [
            ["first_hero", "char.first_hero", "Player", "Player", "PlayerInput",
             "first_hero_base", "first_hero_growth", "", "first_hero_kit", 0.45, 1.8, 1],
            ["test_dummy", "char.training_dummy", "Monster", "Enemy", "Script",
             "dummy_base", "", "", "dummy_kit", 0.45, 1.8, 1],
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
        # ★ T129 固定面：每个角色数值包都写满 57 个 StatId（缺省值写 0 / 1），
            #   这样「没配」与「配成 0」不再混为一谈（红线 15）。
            # ── first_hero_base（Base 绝对值）──
            ["first_hero_base", "Base", "AiAimHeight", 0],
            ["first_hero_base", "Base", "AiReactionTime", 0],
            ["first_hero_base", "Base", "AiTargetMemory", 0],
            ["first_hero_base", "Base", "AimRange", 18],
            ["first_hero_base", "Base", "Armor", 6],
            ["first_hero_base", "Base", "ArmorFlat", 0],
            ["first_hero_base", "Base", "ArmorK", 100],
            ["first_hero_base", "Base", "CorpseDelay", 1.5],
            ["first_hero_base", "Base", "CritChance", 0.05],
            ["first_hero_base", "Base", "CritMultiplier", 1.75],
            ["first_hero_base", "Base", "Damage", 0],
            ["first_hero_base", "Base", "DamageMul", 1],
            ["first_hero_base", "Base", "DashDuration", 0.18],
            ["first_hero_base", "Base", "DashSpeedMul", 2.2],
            ["first_hero_base", "Base", "Dexterity", 6],
            ["first_hero_base", "Base", "DexterityMul", 1],
            ["first_hero_base", "Base", "HitFlashDuration", 0.15],
            ["first_hero_base", "Base", "Hp", 120],
            ["first_hero_base", "Base", "HpMax", 120],
            ["first_hero_base", "Base", "HurtInvulnTime", 0.6],
            ["first_hero_base", "Base", "KnockbackResist", 0.35],
            ["first_hero_base", "Base", "Luck", 3],
            ["first_hero_base", "Base", "LuckMul", 1],
            ["first_hero_base", "Base", "Mana", 80],
            ["first_hero_base", "Base", "ManaMax", 80],
            ["first_hero_base", "Base", "ManaRegenPerSec", 4],
            ["first_hero_base", "Base", "MoveAccelTime", 0.12],
            ["first_hero_base", "Base", "MoveSpeed", 5.2],
            ["first_hero_base", "Base", "MoveSpeedMul", 1],
            ["first_hero_base", "Base", "PreferredRange", 0],
            ["first_hero_base", "Base", "ProjectileBounce", 0],
            ["first_hero_base", "Base", "ProjectileGravity", 0],
            ["first_hero_base", "Base", "ProjectileHomingSpeed", 0],
            ["first_hero_base", "Base", "ProjectileLifeTime", 0],
            ["first_hero_base", "Base", "ProjectileRadius", 0],
            ["first_hero_base", "Base", "ResistEnergy", 0.1],
            ["first_hero_base", "Base", "ResistFire", 0.1],
            ["first_hero_base", "Base", "ResistKinetic", 0.1],
            ["first_hero_base", "Base", "SeparationRadius", 0],
            ["first_hero_base", "Base", "Stamina", 100],
            ["first_hero_base", "Base", "StaminaMax", 100],
            ["first_hero_base", "Base", "StaminaRegenPerSec", 12],
            ["first_hero_base", "Base", "Strength", 5],
            ["first_hero_base", "Base", "StrengthMul", 1],
            ["first_hero_base", "Base", "TurnResponseTime", 0.1],
            ["first_hero_base", "Base", "WeaponChargeTime", 0],
            ["first_hero_base", "Base", "WeaponCritChance", 0],
            ["first_hero_base", "Base", "WeaponCritMultiplier", 1],
            ["first_hero_base", "Base", "WeaponDamage", 0],
            ["first_hero_base", "Base", "WeaponFireRate", 0],
            ["first_hero_base", "Base", "WeaponKnockback", 0],
            ["first_hero_base", "Base", "WeaponPierce", 0],
            ["first_hero_base", "Base", "WeaponProjectileCount", 0],
            ["first_hero_base", "Base", "WeaponProjectileSpeed", 0],
            ["first_hero_base", "Base", "WeaponRange", 0],
            ["first_hero_base", "Base", "WeaponRecoil", 0],
            ["first_hero_base", "Base", "WeaponSpread", 0],
            # ── first_hero_growth（Growth 差量）──
            ["first_hero_growth", "Growth", "AiAimHeight", 0],
            ["first_hero_growth", "Growth", "AiReactionTime", 0],
            ["first_hero_growth", "Growth", "AiTargetMemory", 0],
            ["first_hero_growth", "Growth", "AimRange", 0],
            ["first_hero_growth", "Growth", "Armor", 0],
            ["first_hero_growth", "Growth", "ArmorFlat", 0],
            ["first_hero_growth", "Growth", "ArmorK", 0],
            ["first_hero_growth", "Growth", "CorpseDelay", 0],
            ["first_hero_growth", "Growth", "CritChance", 0],
            ["first_hero_growth", "Growth", "CritMultiplier", 0],
            ["first_hero_growth", "Growth", "Damage", 0],
            ["first_hero_growth", "Growth", "DamageMul", 0],
            ["first_hero_growth", "Growth", "DashDuration", 0],
            ["first_hero_growth", "Growth", "DashSpeedMul", 0],
            ["first_hero_growth", "Growth", "Dexterity", 0],
            ["first_hero_growth", "Growth", "DexterityMul", 0],
            ["first_hero_growth", "Growth", "HitFlashDuration", 0],
            ["first_hero_growth", "Growth", "Hp", 0],
            ["first_hero_growth", "Growth", "HpMax", 10],
            ["first_hero_growth", "Growth", "HurtInvulnTime", 0],
            ["first_hero_growth", "Growth", "KnockbackResist", 0],
            ["first_hero_growth", "Growth", "Luck", 0],
            ["first_hero_growth", "Growth", "LuckMul", 0],
            ["first_hero_growth", "Growth", "Mana", 0],
            ["first_hero_growth", "Growth", "ManaMax", 0],
            ["first_hero_growth", "Growth", "ManaRegenPerSec", 0],
            ["first_hero_growth", "Growth", "MoveAccelTime", 0],
            ["first_hero_growth", "Growth", "MoveSpeed", 0],
            ["first_hero_growth", "Growth", "MoveSpeedMul", 0],
            ["first_hero_growth", "Growth", "PreferredRange", 0],
            ["first_hero_growth", "Growth", "ProjectileBounce", 0],
            ["first_hero_growth", "Growth", "ProjectileGravity", 0],
            ["first_hero_growth", "Growth", "ProjectileHomingSpeed", 0],
            ["first_hero_growth", "Growth", "ProjectileLifeTime", 0],
            ["first_hero_growth", "Growth", "ProjectileRadius", 0],
            ["first_hero_growth", "Growth", "ResistEnergy", 0],
            ["first_hero_growth", "Growth", "ResistFire", 0],
            ["first_hero_growth", "Growth", "ResistKinetic", 0],
            ["first_hero_growth", "Growth", "SeparationRadius", 0],
            ["first_hero_growth", "Growth", "Stamina", 0],
            ["first_hero_growth", "Growth", "StaminaMax", 0],
            ["first_hero_growth", "Growth", "StaminaRegenPerSec", 0],
            ["first_hero_growth", "Growth", "Strength", 1],
            ["first_hero_growth", "Growth", "StrengthMul", 0],
            ["first_hero_growth", "Growth", "TurnResponseTime", 0],
            ["first_hero_growth", "Growth", "WeaponChargeTime", 0],
            ["first_hero_growth", "Growth", "WeaponCritChance", 0],
            ["first_hero_growth", "Growth", "WeaponCritMultiplier", 0],
            ["first_hero_growth", "Growth", "WeaponDamage", 0],
            ["first_hero_growth", "Growth", "WeaponFireRate", 0],
            ["first_hero_growth", "Growth", "WeaponKnockback", 0],
            ["first_hero_growth", "Growth", "WeaponPierce", 0],
            ["first_hero_growth", "Growth", "WeaponProjectileCount", 0],
            ["first_hero_growth", "Growth", "WeaponProjectileSpeed", 0],
            ["first_hero_growth", "Growth", "WeaponRange", 0],
            ["first_hero_growth", "Growth", "WeaponRecoil", 0],
            ["first_hero_growth", "Growth", "WeaponSpread", 0],
    ]
    # dummy_base = first_hero_base 的克隆：只覆盖假人需要的 5 项，其余与 first_hero_base 一致。
    _dummy_overrides = {
        "Hp": 100000,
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

    # ─────────────────────────────── SkillLoads ───────────────────────────────
    # 槽位号：1=Dash 2=PrimaryAttack 3=WeaponSwap 4=Signature 5=Interact
    sheet(
        wb,
        "SkillLoads",
        [
            ("LoadoutId", "string", "技能包id", "指向 Characters.SkillLoadout"),
            ("Slot", "enum:SkillSlot", "槽位", "Dash/PrimaryAttack/WeaponSwap/Signature/Interact"),
            ("SkillId", "int", "技能id", "指向 Skills 表主键；0 = 该槽留空"),
            ("CooldownSeconds", "float", "冷却", "秒；本行覆盖技能默认冷却；射击技能必须 == 武器行 ShotCooldown"),
            ("ManaCost", "float", "法力消耗", "本行覆盖技能默认消耗"),
            ("Kind", "enum:SkillKind", "实现种类", "fire_projectile=投射物射击 / dash=冲刺（参数读数值包 DashSpeedMul·DashDuration，不写在本表） / data=占位（施放不产出）。数据层只声明种类，实例化由宿主 ISkillFactory 做"),
            ("WeaponId", "string", "武器行id", "哪把枪（指向 Weapons.Id）；查伤害/弹速/射程用。非射击技能留空"),
            ("ProjectileId", "string", "子弹外观id", "子弹长什么样（如 proj_pistol_basic），只给射击技能/命令门面用。非射击技能留空。不得与 WeaponId 填成一样"),
            ("Note", "string", "备注", "说明这个槽为什么这么配"),
        ],
        [
            ["first_hero_kit", "Dash", 1002, 1.2, 8, "dash", "", "", "冲刺（Shift）"],
            ["first_hero_kit", "PrimaryAttack", 1112, 0.12, 0, "fire_projectile", "ak47", "proj_pistol_basic", "瞄准射击（左键）"],
            ["first_hero_kit", "WeaponSwap", 1202, 1.0, 0, "weapon_swap", "", "", "切换武器（Q）"],
            ["first_hero_kit", "Signature", 1309, 12.0, 25, "data", "", "", "角色独有技能（R）"],
            ["first_hero_kit", "Interact", 1402, 1.0, 0, "data", "", "", "交互（F）"],
            ["dummy_kit", "Dash", 1009, 0, 0, "data", "", "", "假人无技能"],
            ["dummy_kit", "PrimaryAttack", 1119, 0, 0, "data", "", "", "假人无技能"],
            ["dummy_kit", "WeaponSwap", 1219, 0, 0, "data", "", "", "假人无技能"],
            ["dummy_kit", "Signature", 1319, 0, 0, "data", "", "", "假人无技能"],
            ["dummy_kit", "Interact", 1419, 0, 0, "data", "", "", "假人无技能"],
        ],
    )

    # ─────────────────────────────── Assemblies ───────────────────────────────
    sheet(
        wb,
        "Assemblies",
        [
            ("Id", "string", "装配id", "一组变体共用的模块集合；如 hero"),
            ("Note", "string", "备注", "这个装配代表什么"),
            ("Modules", "string", "模块集合", "逗号分隔的 CharacterModuleSet 成员；宿主按它挂系统族"),
        ],
        [
            ["hero", "测试人物装配", "move_standard,aim_cursor,fire_primary,input_cursor,camera_ortho_topdown,hud_character"],
            ["dummy", "训练假人", "move_standard,aim_cursor"],
        ],
    )

    # ──────────────────────────── VariantAssembly ────────────────────────────
    sheet(
        wb,
        "VariantAssembly",
        [
            ("Id", "string", "变体id", "全局唯一；= ActorDefinition.Id"),
            ("AssemblyId", "string", "所属装配", "指向 Assemblies.Id"),
            ("DisplayName", "string", "显示名", "HUD 用中文，如「测试人物」"),
            ("VariantTag", "string", "变体标签", "HUD 小字，如「变体 · 重甲」；空串 = 不画"),
            ("BasePackage", "string", "基础数值包", "必填，指向 StatPacks.Base"),
            ("SkillLoadout", "string", "技能包", "指向 SkillLoads.LoadoutId"),
            ("GrowthPackage", "string", "成长数值包", "可空"),
            ("EquipmentPackage", "string", "装备数值包", "可空"),
            ("Weapon", "string", "武器行", "指向 Weapons.Id；空 = 不带武器"),
            ("VisualPack", "string", "外观包", "指向 VisualPacks.Id"),
            ("CameraPack", "string", "镜头包", "指向 CameraPacks.Id；空 = 用默认"),
            ("InputPack", "string", "手柄包", "指向 InputPacks.Id；空 = 用默认"),
            ("ExtraModules", "string", "变体额外模块", "逗号分隔；与装配模块取并集"),
            ("Affixes", "string", "词条列表",
             "逗号分隔 AffixId；该人物常驻的被动技能/词条"),
            ("StartingEquipment", "string", "出生装备",
             "指向 progression.xlsx/Equipments.Id；空 = 空手，不能攻击"),
        ],
        [
            ["first_hero", "hero", "初代勇者", "变体 · 标准", "first_hero_base", "first_hero_kit",
             "first_hero_growth", "", "ak47", "lit_test_hero", "follow_std", "pad_std", "",
             "affix_belief", "equip_ak47"],
            ["test_dummy", "dummy", "训练假人", "测试对象", "dummy_base", "dummy_kit",
             "", "", "", "vp_dummy", "follow_std", "pad_std", "", "", ""],
        ],
    )

    # ─────────────────────────────── VisualPacks ───────────────────────────────
    sheet(
        wb,
        "VisualPacks",
        [
            ("Id", "string", "外观包id", "指向 VariantAssembly.VisualPack"),
            ("ModelPath", "string", "模型路径",
             "项目资源路径；★ 空 = 暂用白模（构建期校验磁盘真实存在）"),
            ("Scale", "float", "缩放", "1.0 = 原始大小，必须 > 0"),
            ("TintHex", "string", "染色", "#RRGGBB；空 = 不染色"),
            ("AnimClips", "string", "动画片段映射",
             "state=clip 逗号分隔（idle/walk/run/attack/hurt/dead）；空 = 按状态同名匹配；"
             "片段名可只写骨骼前缀后的尾巴（如 Idle、Idle_Atta）"),
            ("Note", "string", "备注", "人读说明"),
        ],
        [
            ["lit_test_hero", "res://assets/models/hero_humanoid.glb", 1.0, None,
             "idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death",
             "标准变体：hero_humanoid（1.8m）"],
            ["vp_dummy", "res://assets/models/hero_humanoid.glb", 1.0, None, "",
             "训练假人（白模，不染色）"],
        ],
    )

    # ─────────────────────────────── CameraPacks ───────────────────────────────
    sheet(
        wb,
        "CameraPacks",
        [
            ("Id", "string", "镜头包id", "指向 VariantAssembly.CameraPack"),
            ("Distance", "float", "距离", "米"),
            ("Height", "float", "高度", "米"),
            ("FollowRatePerSecond", "float", "跟随收敛速率",
             "每秒收敛速率，必须 > 0；越大越跟手（帧率无关）。"
             "★不是每帧 lerp 系数：代码按 1-exp(-rate*dt) 算，填 0.14 会慢到几乎不动"),
            ("FovDegrees", "float", "视场角", "度"),
            ("LookAheadRatio", "float", "瞄准偏移幅度",
             "按可视高度的比例；0 = 不偏移。越大准星方向看得越远"),
            ("LookAheadMaxMeters", "float", "瞄准偏移上限",
             "米；0 = 不封顶。防止大视野下偏移把角色推出屏幕"),
        ],
        [
            ["follow_std", 12.0, 9.0, 10.0, 55, 0.18, 1.6],
        ],
    )

    # ─────────────────────────────── InputPacks ───────────────────────────────
    sheet(
        wb,
        "InputPacks",
        [
            ("Id", "string", "手柄包id", "指向 VariantAssembly.InputPack"),
            ("LookSensitivity", "float", "视角灵敏度", "倍率"),
            ("StickDeadZone", "float", "摇杆死区", "0~1"),
            ("AimAssistStrength", "float", "瞄准辅助强度", "0~1"),
        ],
        [
            ["pad_std", 1.0, 0.18, 0.35],
        ],
    )

    # ─────────────────────────────── Weapons ───────────────────────────────
    sheet(
        wb,
        "Weapons",
        [
            ("Id", "string", "武器id", "行 id（可读）；VariantAssembly.Weapon / SkillLoads.WeaponId 指向它"),
            ("WeaponId", "int", "武器数字主键", "全局唯一，方便存档/网络用整数"),
            ("Damage", "float", "单发伤害", "点"),
            ("BulletSpeed", "float", "弹速", "米/秒"),
            ("RangeMeters", "float", "射程", "米"),
            ("SpreadDegrees", "float", "散布", "度；0 = 完全精准"),
            ("CriticalChance", "float", "武器暴击率", "与 StatId.CritChance 相加"),
            ("CriticalMultiplier", "float", "武器暴击倍率", "**必须 ≥ 1.0**（1.0 = 暴击不加成）。代码是 Damage * CriticalMultiplier，填 0.5 会让暴击比不暴击还轻，填 0 = 暴击零伤害。与 StatId.CritMultiplier 相加后 -1"),
            ("ProjectileRadius", "float", "弹丸半径", "米"),
            ("ShotCooldown", "float", "射击冷却", "秒；必须 == SkillLoads 左键行 CooldownSeconds"),
            ("PelletsPerShot", "int", "单次弹丸数", "1 = 单发；>1 = 霰弹"),
            ("CombatWeaponId", "string", "combat武器行",
             "指向 combat.xlsx/Weapons.Id —— 运行期武器数值的唯一真源。本表裸浮点列只服务冷却校验与存档整数主键"),
        ],
        [
            ["ak47", 100103, 18.0, 22.0, 24.0, 1.5, 0.05, 1.75, 0.10, 0.12, 1, "rifle_202"],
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
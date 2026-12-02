"""构建期数据校验器（纯 Python 读 xlsx，不依赖 C#）。

用法（必须用 DSH 自带 python，系统 python 没有 openpyxl）:
    E:\\.dsh\\dsh-runtimes\\dsh-primary-runtime\\dependencies\\python\\python.exe tools\\data_pipeline\\validate_content_xlsx.py

做什么:
  · 把 data/excel/*.xlsx 里所有 Sheet 按「四行表头 + #data 标记行」读进来；
  · 表结构 / 类型 / 枚举 / 外键 / 能力位一致 / Tags 位阵 / 规则值语法 / StatPacks / 引用回环 逐项检查；
  · 任何一条失败：打印**全部**中文错误（源文件 / Sheet / 行列 / 期望 / 实际），exit 1；
  · 全部通过：打印一行 `OK: <n> 项检查通过`，exit 0。

错误格式（docs/rules/04-data-driven.md §9.2）:
    [错误] <文件>/<Sheet> 第<R>行<列字母>列（<Id>.<字段>）: <中文说明>
  R 是 Excel 真实行号（含 4 行表头 + 1 行 #data 标记偏移：数据从第 6 行开始）。

设计约束:
  · 列清单从 gen_combat_xlsx.py import（唯一来源），生成器改列 → 校验器自动跟上；
  · 规则值是字符串，这里做**真解析**（正则 + 数值 + StatId/TagId 存在性 + 合理范围），不是只判非空；
  · 所有错误收集完再以退出码 1 结束；不抛栈。
"""
from __future__ import annotations

import ast
import importlib.util
import json
import re
import struct
import sys
import tempfile
from pathlib import Path

from openpyxl import load_workbook
from openpyxl.utils import get_column_letter

PIPELINE_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = PIPELINE_DIR.parents[1]
EXCEL_DIR = PROJECT_ROOT / "data" / "excel"

HEADER_ROWS = 4          # 字段名 / 类型 / 中文名 / 备注
MARKER_ROW = 5           # `#data` 标记行
FIRST_DATA_ROW = 6       # 数据从第 6 行开始

SHEETS_OF_FILE = {
    # v2（2026-11-09）：新增 VisualPacks（模型/材质外观包）
    # T48：新增 Effects（命中特效：存活 / 顿帧 / 震屏）
    "combat.xlsx": ["Tags", "Objects", "Weapons", "Effects", "Projectiles", "StatPacks",
                    "VisualPacks", "_Meta"],
    # v4（hero-1）新增：装配 / 变体 / 外观 / 镜头 / 手柄 / 英雄武器
    "characters.xlsx": ["Characters", "StatPacks", "SkillLoads", "Assemblies", "VariantAssembly",
                        "VisualPacks", "CameraPacks", "InputPacks", "Weapons", "_Meta"],
    # T144：词条（Affixes）是唯一原子效果；遗物 / 升级 / 装备只是词条组装（CONTENT_LAYERS.md）
    "progression.xlsx": ["Affixes", "AffixLinks", "Relics", "LevelUps", "Equipments", "_Meta"],
}

# 各主题文件当前的 SchemaVersion（改表结构必须同时改这里 + gen_*.py 的 SCHEMA_VERSION + C# 读取）
SCHEMA_VERSIONS = {
    "combat.xlsx": 2,
    "characters.xlsx": 6,
    "progression.xlsx": 2,
}

# ★ 外观包表（combat.xlsx 与 characters.xlsx **同名同构**，共用这一份列定义与同一套校验器）。
#   这正是「同一套解析器」的落点：两文件各有一张 VisualPacks，列集合必须一模一样。
VISUAL_PACK_COLUMNS: "list[tuple[str, str, str, str]]" = [
    ("Id", "string", "外观包id", "表现层选模型/材质；本表唯一"),
    ("ModelPath", "string", "模型路径", "项目资源路径（如 res://art/...）；★ 空 = 暂用白模，构建期校验磁盘真实存在"),
    ("Scale", "float", "缩放", "1.0 = 原始大小，必须 > 0"),
    ("TintHex", "string", "染色", "#RRGGBB；空 = 不染色"),
    ("AnimClips", "string", "动画片段映射",
     "state=clip 逗号分隔（idle/walk/run/attack/hurt/dead）；空 = 按状态同名匹配；"
     "片段名可只写骨骼前缀后的尾巴（如 Idle、Idle_Atta）"),
    ("Note", "string", "备注", "人读说明"),
]

# characters.xlsx 的表头（保持向后兼容：这张表由 gen_characters_xlsx.py 生成，列清单镜像自它）
CHARACTERS_COLUMNS: "dict[str, list[tuple[str, str, str, str]]]" = {
    "Characters": [
        ("Id", "string", "角色id", "小写下划线，全局唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key"),
        ("Kind", "enum:ActorKind", "角色类型", "Player/Monster/Elite/Boss/Summon/Destructible"),
        ("DefaultTeam", "enum:TeamId", "默认阵营", "TeamId"),
        ("Control", "enum:ControlScheme", "控制方案", "PlayerInput/Ai/Script"),
        ("BasePackage", "string", "基础数值包", "必填"),
        ("GrowthPackage", "string", "成长数值包", "可空"),
        ("EquipmentPackage", "string", "装备数值包", "可空"),
        ("SkillLoadout", "string", "技能包", "指向 SkillLoads.LoadoutId"),
        ("HitRadius", "float", "受击半径", "米"),
        ("HitHeight", "float", "受击高度", "米"),
        ("VisualSlot", "int", "视图槽位", "表现层用"),
    ],
    "StatPacks": [
        ("PackId", "string", "数值包id", "同 PackId 多行 = 同一层多个数值"),
        ("Layer", "enum:StatLayer", "层", "Base/Growth/Equipment/Buff/Temporary"),
        ("StatId", "enum:StatId", "属性id", "必须在 StatId 枚举内"),
        ("Value", "float", "值", "倍率型默认 1.0"),
    ],
    "SkillLoads": [
        ("LoadoutId", "string", "技能包id", "指向 Characters.SkillLoadout"),
        ("Slot", "enum:SkillSlot", "槽位", "Dash/PrimaryAttack/WeaponSwap/Signature/Interact"),
        ("SkillId", "int", "技能id", "0 = 留空"),
        ("CooldownSeconds", "float", "冷却", "秒"),
        ("ManaCost", "float", "法力消耗", "本行覆盖技能默认消耗"),
        ("Kind", "enum:SkillKind", "实现种类", "fire_projectile / data"),
        ("WeaponId", "string", "武器行id", "哪把枪；非射击技能留空"),
        ("ProjectileId", "string", "子弹外观id", "非射击技能留空；不得与 WeaponId 相同"),
        ("Note", "string", "备注", "说明"),
    ],
    # ── v4 新增（hero-1：变体装配 / 外观 / 镜头 / 手柄 / 英雄武器）──
    "Assemblies": [
        ("Id", "string", "装配id", "一组变体共用的模块集合"),
        ("Note", "string", "备注", "这个装配代表什么"),
        ("Modules", "string", "模块集合", "逗号分隔的 CharacterModuleSet 成员"),
    ],
    "VariantAssembly": [
        ("Id", "string", "变体id", "一行 = 一个可玩变体"),
        ("AssemblyId", "string", "装配id", "指向 Assemblies.Id"),
        ("DisplayName", "string", "显示名", "人读名字"),
        ("VariantTag", "string", "变体标签", "变体分类"),
        ("BasePackage", "string", "基础数值包", "指向 StatPacks.PackId"),
        ("SkillLoadout", "string", "技能包", "指向 SkillLoads.LoadoutId"),
        ("GrowthPackage", "string", "成长数值包", "可空"),
        ("EquipmentPackage", "string", "装备数值包", "可空"),
        ("Weapon", "string", "武器", "指向 Weapons.Id"),
        ("VisualPack", "string", "外观包", "指向 VisualPacks.Id"),
        ("CameraPack", "string", "镜头包", "指向 CameraPacks.Id"),
        ("InputPack", "string", "手柄包", "指向 InputPacks.Id"),
        ("ExtraModules", "string", "附加模块", "额外挂的模块"),
        # T150：局外人物两列（真源是 characters.xlsx；数据由 migrate_variant_progression.py 维护）
        ("Affixes", "string", "词条列表",
         "逗号分隔 AffixId；该人物常驻的被动技能/词条"),
        ("StartingEquipment", "string", "出生装备",
         "指向 progression.xlsx/Equipments.Id；空 = 空手，不能攻击"),
    ],
    "VisualPacks": VISUAL_PACK_COLUMNS,
    "CameraPacks": [
        ("Id", "string", "镜头包id", "指向 VariantAssembly.CameraPack"),
        ("Distance", "float", "距离", "米"),
        ("Height", "float", "高度", "米"),
        ("FollowRatePerSecond", "float", "跟随收敛速率", ">0，每秒（不是每帧 lerp 系数）"),
        ("FovDegrees", "float", "视场角", "米"),
        ("LookAheadRatio", "float", "瞄准偏移幅度", ">=0，按可视高度比例"),
        ("LookAheadMaxMeters", "float", "瞄准偏移上限", ">=0，米（0 = 不封顶）"),
    ],
    "InputPacks": [
        ("Id", "string", "手柄包id", "指向 VariantAssembly.InputPack"),
        ("LookSensitivity", "float", "转向灵敏度", "倍率"),
        ("StickDeadZone", "float", "摇杆死区", "0..1"),
        ("AimAssistStrength", "float", "辅助瞄准强度", "0..1"),
    ],
    "Weapons": [
        ("Id", "string", "武器行id", "指向 SkillLoads.WeaponId"),
        ("WeaponId", "int", "武器数值id", "运行时武器数值槽位"),
        ("Damage", "float", "伤害", "单发伤害"),
        ("BulletSpeed", "float", "弹速", "米/秒"),
        ("RangeMeters", "float", "射程", "米"),
        ("SpreadDegrees", "float", "散布", "度"),
        ("CriticalChance", "float", "暴击率", "0..1"),
        ("CriticalMultiplier", "float", "暴击倍率", ">1"),
        ("ProjectileRadius", "float", "子弹半径", "米"),
        ("ShotCooldown", "float", "射击间隔", "秒"),
        ("PelletsPerShot", "int", "每次弹丸数", ">=1"),
        ("CombatWeaponId", "string", "combat武器行",
         "指向 combat.xlsx/Weapons.Id；运行期武器数值的唯一真源。非空时必须命中该表（外键闭合检查）"),
    ],
}

# l10n.xlsx 的列：四行表头约定与其它主题表一致（字段名 / 类型 / 中文名 / 备注）
L10N_COLUMNS = [
    ("Key",  "string", "键",     "actor./item./proj./fx./tag. 前缀，或枚举名"),
    ("Zh",   "string", "中文名", "★ 直接把中文写在这里"),
    ("Note", "string", "备注",   "可空；只在语义容易误解时填"),
]


# ════════════════════════════════════════════════════════════════════════════
# 0. 已知词表（与 C# / 设计口径对齐；新增枚举成员时改这里 + 改生成器的第 2 行类型）
# ════════════════════════════════════════════════════════════════════════════

ENUMS: "dict[str, list[str]]" = {
    "TagCategory": ["Kind", "Stat", "Element", "Ability", "Trigger"],
    # ★ 标签轴：强化 / 图鉴 / 筛选按轴取范围（RuntimeTagAxes 的 TagFamily）
    "TagTier": ["Logic", "Identity"],
    "TagFamily": ["Kind", "WeaponKind", "ProjectileKind", "Element", "Ability", "Trigger",
                  "Rarity", "Race", "Role", "Effect",
                  # 标识层轴
                  "Loot", "Attract", "Faction", "Theme", "Aura", "Craft"],
    "TagGroup": ["None", "ObjectKind", "WeaponKind", "ProjectileKind", "Element", "Ability", "Chain",
                 "Trigger", "Rarity", "Race", "Role", "Effect"],
    "WeaponTrigger": ["Auto", "Semi", "Burst", "Charge", "Hold", "Triggered", "Manual"],
    "WeaponDelivery": ["Instant", "Projectile", "Beam", "Melee", "Aura", "SpawnActor", "Throw"],
    "WeaponAimKind": ["Forward", "AimPoint", "AimLock", "Orbit", "RandomSpread", "Grid",
                      "TargetSeek", "Ground", "ScreenEdge", "AroundSelf", "Cursor"],
    "ProjectileMotion": ["Straight", "Homing", "Orbit", "Wave", "Boomerang", "Falling",
                         "Spiral", "Anchor"],
    "ProjectileHitPolicy": ["Single", "Pierce", "Bounce", "Splash", "Explode", "Chain",
                            "Return", "Ignore"],
    "ProjectileDeath": ["None", "SpawnEffect", "SpawnProjectile", "SpawnActor", "Explode",
                        "Inherit"],
    "DamageType": ["None", "Kinetic", "Energy", "Fire"],
    "TeamId": ["Neutral", "Player", "Enemy"],
    "StatLayer": ["Base", "Growth", "Equipment", "Buff", "Temporary"],
    # ★ StatId：成员全集**不手抄**，由下面（STAT_IDS 定义之后）回填成
    #   `scripts/core/StatId.cs` 解析出的真清单。
    #   为什么不在这里写死：手抄清单已经漂移过两次（HitFlashDuration 1057 / KnockbackResist 1061，
    #   见 `_load_stat_id_values` 的注释）—— 两份手写清单永远会漂移。
    #   为什么仍然要**登记这个名字**：`StatPacks.StatId` 列的类型行写着 `enum:StatId`，
    #   而 `read_sheet` 的结构④要求「enum: 后面的名字必须在 ENUMS 里」，否则整张表读不进来。
    #   历史病历（t11 之前）：这里写的是空表 `"StatId": []`，于是「登记项」与「真实白名单」
    #   是两份不同的东西，而 `as_enum` 拿到空表会判定「任何值都不匹配」——
    #   一个既不能放行也没人用的登记项。现在它在启动时被填成真清单，且由
    #   `ENUM_FAMILY_ALTERNATE_PATH` 公开声明「本族走 STAT_IDS 成员集校验，不走 as_enum」。
    "StatId": [],
    # characters.xlsx 用到
    "ActorKind": ["Player", "Monster", "Elite", "Boss", "Summon", "Destructible"],
    "ControlScheme": ["PlayerInput", "Ai", "Script"],
    "SkillSlot": ["Dash", "PrimaryAttack", "WeaponSwap", "Signature", "Interact"],
    # ★ 2026-11-12（t11）：原来只有 data / fire_projectile，漏了 dash ——
    #   而表里 7 行真的写着 dash、运行期 `ContentSkillFactory.KindDash` 也真的实现了它。
    #   两者不一致不报错的原因见 `validate_skillloads` 里 Kind 那一段的注释。
    "SkillKind": ["data", "fire_projectile", "dash", "weapon_swap"],
    # T130 词条系统（Affixes / AffixLinks）
    "AffixTrigger": ["OnHit", "OnExpire", "Passive"],
    "AffixAction": ["SpawnActor", "SpawnProjectile", "Heal", "Knockback", "ModifyStat"],
    "AffixOwnerKind": ["Projectile", "Weapon"],
}

# 标签「组 → 轴」的唯一例外映射（其余情况下 Family 必须等于 Group）。
# ObjectKind 组在 TagFamily 里登记为 Kind（枚举里没有 ObjectKind，而「对象种类」就是 Kind 轴）；
# Chain 组属于 Ability 轴（熔炉链递推是一种能力）。
TAG_GROUP_TO_FAMILY: "dict[str, str]" = {
    "ObjectKind": "Kind",
    "Chain": "Ability",
}

# ── 「枚举族 → 谁在用」的两个台账（t11 引入，见 §0.1 的元检查）────────────────
#
# ★ 这两个字典是**声明**，不是豁免：它们本身也要被检查（见 `check_enum_wiring`）——
#   · 台账里登记了、但那一路校验其实没跑 → 报错（防止台账腐烂成骗人的白名单，同 DEAD_COLUMN_EXEMPTIONS）；
#   · 代码里有一条 `as_enum(..., "X")` 但 X 不在 ENUMS → 报错（打错族名会让 `allowed` 变成 []
#     而 `as_enum` 对空白名单是「任何值都不匹配」，表面看是「查了」，实际是全线报错或全线放行）。

# ① 走 `as_enum` 校验的枚举族 → 需要**哪张表在本次运行里被真正读到**才认为它接上了线。
#    为什么需要这个映射：`as_enum` 的调用点在具体 `validate_*` 函数里，而那些函数只有在
#    对应表读成功后才被调用（表缺失时 main 提前 return / 该函数跳过）。也就是说
#    「有一行 as_enum 代码」≠「这条校验今天真的跑了」。只做 AST 检查会得到一个永远为真的假检查。
ENUM_FAMILY_WIRED_BY_SHEET: "dict[str, set[str]]" = {
    # 一张表被两个键引用（"Tags" / "StatPacks"）是**有意的**：两张主题文件各有一张同名表，
    # 两张表读到即算接上（validate_statpacks 对 combat 与 characters 各调一次）。
    "TagFamily":         {"Tags"},
    "TagCategory":       {"Tags"},
    "TagGroup":          {"Tags"},
    "WeaponTrigger":     {"Weapons"},
    "WeaponDelivery":    {"Weapons"},
    "WeaponAimKind":     {"Weapons"},
    "DamageType":        {"Weapons"},
    "TeamId":            {"Weapons", "Characters"},
    "ProjectileMotion":  {"Projectiles"},
    "ProjectileHitPolicy": {"Projectiles"},
    "ProjectileDeath":   {"Projectiles"},
    "StatLayer":         {"StatPacks"},
    "ActorKind":         {"Characters"},
    "ControlScheme":     {"Characters"},
    "SkillSlot":         {"SkillLoads"},
    # ★ t11 补上的那一格：Kind 列从此真的被 as_enum 读过。
    "SkillKind":         {"SkillLoads"},
    # T130 词条系统
    "AffixTrigger":      {"Affixes"},
    "AffixAction":       {"Affixes"},
    "AffixOwnerKind":    {"AffixLinks"},
}

# ② **不**走 `as_enum`、但确有专门校验路径的枚举族 → 说明为什么，并指明那条路径在哪。
#    这里登记的族必须**不在** ENUM_FAMILY_WIRED_BY_SHEET 里，且 ENUMS 里也不能有它的登记项
#    （有登记项却不被 as_enum 用 = 那句白名单没生效，正是 t11 要消灭的形态）。
ENUM_FAMILY_ALTERNATE_PATH: "dict[str, str]" = {
    "TagTier": (
        "Tags.Tier 列：白名单由**运行期绑定器**把关 —— ContentBinder.LoadRules 用 "
        "TagTiers.Parse 解析，认不出直接抛 ContentException（scripts/data/Content/ContentBinder.cs）；"
        "工具里由 check_tag_tiers 查「层与轴自洽 + 标识层不得影响玩法」。"
        "上游校验器不重复做词表比对：合法值只有 Logic/Identity，多抄一份词表就是第二处漂移源。"),
    "StatId": (
        "StatPacks.StatId 列：成员全集从 scripts/core/StatId.cs 解析（STAT_IDS），"
        "由 validate_statpacks 逐行比对（含 `_suggest` 拼写提示）；不经过 as_enum 只是因为"
        "它的白名单是**运行时从 C# 真源算出来的**，而不是本文件里的一张字面量表。"
        "ENUMS['StatId'] 在启动时被填成同一份 STAT_IDS，两者不再可能不一致。"),
}

# ③ 「表名 → 生成器脚本」。表若是**脚本生成**的，校验器会在跑一次生成器的**内存预览**
#    （对生成器的 ROWS 做类型比对）时覆盖到它，此时不需要「运行期 as_enum 调用点」这一层证据。
TABLE_GENERATORS: "dict[str, Path]" = {
    "combat.xlsx": PIPELINE_DIR / "gen_combat_xlsx.py",
    "characters.xlsx": PIPELINE_DIR / "gen_characters_xlsx.py",
    "progression.xlsx": PIPELINE_DIR / "gen_progression_xlsx.py",
}


# ── 标签分层（Tier）──────────────────────────────────────────────────────────
# 逻辑功能层：决定玩法行为（能力位 / 配方字 / 元素抗性 / 范围索引），代码会消费
# 标识层：只做归属 / 吸引 / 主题 / 共鸣匹配，代码不消费，可以随手加
IDENTITY_FAMILIES = {"Loot", "Attract", "Faction", "Theme", "Aura", "Craft"}
LOGIC_FAMILIES = {
    "Kind", "WeaponKind", "ProjectileKind", "Element", "Ability",
    "Trigger", "Rarity", "Race", "Role", "Effect",
}

def family_tier(family: str) -> str:
    """轴 → 应有的层名。"""
    if family in IDENTITY_FAMILIES:
        return "Identity"
    if family in LOGIC_FAMILIES:
        return "Logic"
    return ""

# ── StatId 全名集 + 数值：**从 StatId.cs 解析，不再手抄** ──────────────────
# 历史教训（t5）：这张表原是手抄的副本，StatId.cs 每加一个成员就得记得在这里补一行。
# 事实上漏过两次 —— HitFlashDuration(1057) 先加进 StatId.cs 却没登记，于是它成了
# 「表里写不了、代码却在读」的死列（红线 13），直到真往表里填才暴露；KnockbackResist(1061)
# 则是加进代码的同一刻又漏了一次。**两份手写清单永远会漂移**，所以改成从 C# 真源解析。
#
# 为什么解析 C# 而不是让 C# 生成一份 json：校验器的唯一职责是「拒绝不合规的数据」，
# 它必须能独立运行、不依赖先跑构建；一旦依赖生成物，忘了重新生成就会拿旧清单校验新表，
# 那正是漂移换了个地方复发。解析源码则永远读的是当前真源，且不需要额外产物与维护成本。
#
# 解析规则只认「枚举体里的 名字 = 字面量」这一种形状（含尾随逗号）。
# 这是刻意的：StatId.cs 里没有任何计算式成员，若将来出现，本解析会直接抛错而不是猜。
_STAT_ID_CS = PIPELINE_DIR.parent.parent / "scripts" / "core" / "StatId.cs"

_STAT_ENUM_RE = re.compile(r"public\s+enum\s+StatId\s*:\s*ushort\s*\{(.*?)\n\}", re.DOTALL)
_STAT_MEMBER_RE = re.compile(r"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)\s*,?\s*$", re.MULTILINE)


def _load_stat_id_values(cs_path: Path = _STAT_ID_CS) -> "dict[str, int]":
    """从 ``scripts/core/StatId.cs`` 解析出 ``{成员名: 数值}``。

    只取 ``StatId`` 这个枚举体（``StatIdRanges`` 里的号段常量不是属性 id，必须排除）。
    ``None`` 是哨兵（0 = 无属性），**不登记** —— 表里写 ``stat:None`` 永远是错误。
    """
    if not cs_path.is_file():
        raise SystemExit(
            "FATAL: 找不到 StatId 真源 " + str(cs_path) + "\n"
            "       校验器不再手抄 StatId 清单，必须能读到 scripts/core/StatId.cs。")
    body = cs_path.read_text(encoding="utf-8-sig")
    enum_match = _STAT_ENUM_RE.search(body)
    if enum_match is None:
        raise SystemExit(
            "FATAL: 在 " + str(cs_path) + " 里没找到 `public enum StatId : ushort { ... }`。\n"
            "       若枚举声明形状变了，请同步更新 _STAT_ENUM_RE / _STAT_MEMBER_RE。")

    values: "dict[str, int]" = {}
    for name, raw in _STAT_MEMBER_RE.findall(enum_match.group(1)):
        if name == "None":
            continue  # 哨兵，不是可配置属性
        value = int(raw)
        if value in values.values():
            raise SystemExit(
                "FATAL: StatId.cs 里数值 " + str(value) + " 被两个成员占用（" + name + " 与其前一个）。\n"
                "       同一数值两个名字会让数值包静默串值。")
        values[name] = value

    if not values:
        raise SystemExit(
            "FATAL: 从 " + str(cs_path) + " 解析出的 StatId 成员为空。\n"
            "       这几乎一定是解析规则与源码形状不匹配，不要放行（空清单会让所有 stat: 引用静默通过）。")
    return values


STAT_ID_VALUES: "dict[str, int]" = _load_stat_id_values()
STAT_IDS = set(STAT_ID_VALUES)

# ★ t11：`ENUMS["StatId"]` 在启动时被填成从 C# 真源解析出来的那一份。
#   为什么要回填而不是在 ENUMS 里另写一份：`StatPacks.StatId` 列的**真实**白名单是 STAT_IDS，
#   而 ENUMS 里那个空表只是为了让 `read_sheet` 的结构④认为「这个枚举族登记过」。
#   两处各存一份 = 「登记项」与「实际使用的白名单」可能不一致，正是本任务要消灭的形态。
#   回填之后 `ENUMS["StatId"] is STAT_IDS`，物理上不可能不一致。
ENUMS["StatId"] = sorted(STAT_IDS)

RULE_LITERAL_RE = re.compile(r"^-?\d+(?:\.\d+)?$")
RULE_STAT_RE = re.compile(r"^stat:([A-Za-z][A-Za-z0-9_]*)(?:([+-])(\d+(?:\.\d+)?)(%?))?$")
RULE_WSTAT_RE = re.compile(
    r"^wstat:([A-Za-z][A-Za-z0-9_]*)(?:([+-])(\d+(?:\.\d+)?)(%?))?(?:\((-?\d+(?:\.\d+)?)\))?$")
RULE_FLAGS_RE = re.compile(r"^flags:([a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*){0,2})$")
RULE_BARE_RE = re.compile(r"^(chain:depth|chain:count|viable:count|perf)$")
RULE_RAND_RANGE_RE = re.compile(r"^rand:(-?\d+(?:\.\d+)?)~(-?\d+(?:\.\d+)?)$")
RULE_RAND_SCALE_RE = re.compile(r"^rand:(-?\d+(?:\.\d+)?)\+(\d+(?:\.\d+)?)$")

# 规则值列的合理范围：(最小, 最大, 允许等于最小, 允许等于最大, 单位)
# 只对「能算出典型值」的形态检查（字面量 / rand），stat:/wstat:/flags: 运行期才知道。
RULE_RANGES: "dict[str, tuple[float, float, bool, bool, str]]" = {
    "FireInterval": (0.0, 60.0, False, True, " 秒"),
    "BaseDamage": (-1000.0, 100000.0, True, True, " 点"),
    "ProjectileSpeed": (0.0, 1000.0, True, True, " 米/秒"),
    "Range": (0.0, 500.0, True, True, " 米"),
    "SpreadDeg": (0.0, 360.0, True, True, " 度"),
    "Count": (0.0, 100.0, True, True, " 个"),
    "Pierce": (0.0, 100.0, True, True, " 次"),
    "Bounce": (0.0, 100.0, True, True, " 次"),
    "Knockback": (0.0, 1000.0, True, True, " 米/秒"),
    "Recoil": (-100.0, 100.0, True, True, " 米"),
    "HitRadius": (0.0, 50.0, True, True, " 米"),
    "Lifetime": (0.0, 120.0, False, True, " 秒"),
    "ChargeTime": (0.0, 30.0, True, True, " 秒"),
    "WindupTime": (0.0, 10.0, True, True, " 秒"),
    "ActiveTime": (0.0, 10.0, True, True, " 秒"),
    "RecoveryTime": (0.0, 10.0, True, True, " 秒"),
    "Speed": (0.0, 1000.0, True, True, " 米/秒"),
    "Radius": (0.0, 50.0, True, True, " 米"),
    "Damage": (-1000.0, 100000.0, True, True, " 点"),
    "Gravity": (-1000.0, 1000.0, True, True, " 米/秒²"),
    "HomingTurn": (0.0, 3600.0, True, True, " 度/秒"),
}

ID_RE = re.compile(r"^[a-z][a-z0-9_.]{1,47}$")       # 表内业务 Id（Objects/Weapons/… 允许带点）
TAG_ID_RE = re.compile(r"^tag\.[a-z][a-z0-9_]*$")      # Tags.TagId 必须带 `tag.` 前缀
PACK_ID_RE = re.compile(r"^[a-z][a-z0-9_]{1,47}$")     # 数值包 id（与 characters.xlsx 口径一致）


# ════════════════════════════════════════════════════════════════════════════
# 1. 错误收集
# ════════════════════════════════════════════════════════════════════════════

class Report:
    """收集全部错误；`passes` 是「成功过的检查项数」，最后打印成 `OK: N 项检查通过`。"""

    def __init__(self) -> None:
        self.errors: "list[str]" = []
        self.warnings: "list[str]" = []
        self.passes = 0

    def ok(self) -> None:
        self.passes += 1

    def warn(self, where: str, message: str) -> None:
        """不中断构建的提醒（例如「这个簇只有 1 个候选，配簇没意义」）。

        仍然计入 `passes`：warning 是「能跑但很可能不是你的本意」，不是「表坏了」。
        """
        self.warnings.append(f"[提醒] {where}: {message}")
        self.passes += 1

    def err(self, where: str, message: str) -> None:
        self.errors.append(f"[错误] {where}: {message}")

    def cell(self, file: str, sheet: str, row: int, col: int, key: str, field: str,
             message: str) -> None:
        """§9.2 格式：文件/Sheet 第R行C列（Id.字段）: 中文说明。"""
        letter = get_column_letter(col) if col > 0 else "?"
        subject = f"（{key}.{field}）" if key else (f"（.{field}）" if field else "")
        self.errors.append(f"[错误] {file}/{sheet} 第{row}行{letter}列{subject}: {message}")


# ════════════════════════════════════════════════════════════════════════════
# 2. 表读取
# ════════════════════════════════════════════════════════════════════════════

def _blank(v) -> bool:
    return v is None or (isinstance(v, str) and v.strip() == "")


def _s(v) -> str:
    return "" if v is None else str(v).strip()


class Table:
    """一张表：第 1 行字段名 → 列下标；数据行原文（类型转换在各校验函数里做）。"""

    def __init__(self, file: str, name: str, fields: "list[str]",
                 rows: "list[tuple[int, list]]", generated: bool = False) -> None:
        self.file = file
        self.name = name
        self.fields = fields
        self.rows = rows
        # 这张表的内容是**生成器脚本产出的**（见 TABLE_GENERATORS）。生成的表在写进 xlsx 之前
        # 就已经过了「生成器自己的类型/枚举比对」，见 check_enum_wiring 的第二路证据。
        self.generated = generated
        self.col_of = {f: i for i, f in enumerate(fields)}
        self.by_id: "dict[str, tuple[int, list]]" = {}
        for row_no, cells in rows:
            if cells and isinstance(cells[0], str) and cells[0]:
                self.by_id.setdefault(cells[0].strip(), (row_no, cells))

    def cell(self, cells: "list", field: str):
        i = self.col_of.get(field, -1)
        return None if i < 0 or i >= len(cells) else cells[i]

    def col(self, field: str) -> int:
        """1-based 列号（报错用）。"""
        return self.col_of.get(field, -1) + 1

    def at(self, field: str) -> int:
        """0-based 列下标（取 cells 用）。"""
        return self.col_of.get(field, -1)


def read_sheet(report: Report, path: Path, sheet: str,
               expected: "list[tuple[str, str, str, str]]") -> "Table | None":
    """按四行表头约定读一张表；结构错误直接记录并返回 None。"""
    file = path.name
    wb = load_workbook(path, data_only=True)
    if sheet not in wb.sheetnames:
        report.err(f"{file}/{sheet}", "缺少该 Sheet（Sheet 名 = 表名，改名 = 断链）")
        return None
    ws = wb[sheet]

    merged = [str(r) for r in ws.merged_cells.ranges]
    if merged:
        report.err(f"{file}/{sheet}", f"禁止合并单元格（解析器无法可靠还原）：{merged}")
        return None

    n_expected = len(expected)
    expected_fields = [c[0] for c in expected]
    expected_types = [c[1] for c in expected]

    # 第 1 行字段名（只读到期望列数，多余的列单独处理）
    actual_fields = [_s(ws.cell(row=1, column=c).value) for c in range(1, max(n_expected, ws.max_column or 0) + 1)]
    while actual_fields and not actual_fields[-1]:
        actual_fields.pop()

    # ── 结构① 四行表头齐全 ──
    for r in range(HEADER_ROWS):
        if r == 0:
            continue  # 字段名行下面单独做集合比对
        row_vals = [_s(ws.cell(row=r + 1, column=c).value) for c in range(1, n_expected + 1)]
        if not any(row_vals):
            report.err(f"{file}/{sheet}", f"第 {r + 1} 行表头为空（四行表头：字段名/类型/中文名/备注）")
            return None
        empty_cols = [f for f, v in zip(expected_fields, row_vals) if not v]
        if empty_cols:
            report.err(f"{file}/{sheet} 第{r + 1}行",
                       f"以下字段的第 {r + 1} 行表头为空：{empty_cols}")
            return None

    # ── 结构② 字段名集合与期望一致（缺列 / 多列都报错）──
    miss = [f for f in expected_fields if f not in actual_fields]
    extra = [f for f in actual_fields if f not in expected_fields]
    for f in miss:
        report.err(f"{file}/{sheet} 第1行",
                   f"缺少列「{f}」（期望列集合见 tools/data_pipeline/gen_combat_xlsx.py 的 COLUMNS）")
    for f in extra:
        report.err(f"{file}/{sheet} 第1行",
                   f"多出未登记的列「{f}」（新增字段必须同时改：生成器 COLUMNS → C# Def 属性 → ARCHITECTURE）")
    if miss or extra:
        return None

    # ── 结构③ Id 必须在第 1 列（docs/rules/04 §5.1）──
    if expected_fields[0] != "Id" and "Id" in actual_fields:
        report.err(f"{file}/{sheet} 第1行",
                   f"「Id」必须在第 1 列（现在是第 {actual_fields.index('Id') + 1} 列）")
        return None
    if expected_fields[0] == "Id" and actual_fields[0] != "Id":
        report.err(f"{file}/{sheet} 第1行", f"第 1 列必须是「Id」，实际是「{actual_fields[0]}」")
        return None

    # ── 结构④ 类型行与期望一致 + 枚举已登记 ──
    for f, want in zip(expected_fields, expected_types):
        c = actual_fields.index(f) + 1
        got = _s(ws.cell(row=2, column=c).value)
        if got != want:
            report.err(f"{file}/{sheet} 第2行{get_column_letter(c)}列",
                       f"字段「{f}」的类型写作「{got}」，期望「{want}」")
        for enum_name in re.findall(r"enum:(\w+)", want):
            if enum_name not in ENUMS:
                report.err(f"{file}/{sheet} 第2行{get_column_letter(c)}列",
                           f"字段「{f}」引用了未登记的枚举「{enum_name}」（先登记进校验器 ENUMS）")

    # ── 结构⑤ `#data` 标记行 ──
    marker = _s(ws.cell(row=MARKER_ROW, column=1).value)
    if marker != "#data":
        report.err(f"{file}/{sheet} 第{MARKER_ROW}行A列",
                   f"缺少 `#data` 数据起始标记行（期望 A{MARKER_ROW} = \"#data\"，实际 \"{marker}\"）")
        return None
    overflow = [_s(ws.cell(row=MARKER_ROW, column=c).value) for c in range(2, (ws.max_column or 0) + 1)]
    if any(overflow):
        report.err(f"{file}/{sheet} 第{MARKER_ROW}行",
                   f"`#data` 行只允许 A 列有内容，其余列应为空（实际 {overflow}）")

    # ── 读数据行 ──
    rows: "list[tuple[int, list]]" = []
    for r in range(FIRST_DATA_ROW, (ws.max_row or 0) + 1):
        cells = [ws.cell(row=r, column=c).value for c in range(1, n_expected + 1)]
        if all(_blank(v) for v in cells):
            continue
        if _s(cells[0]).startswith("#"):
            continue  # 注释行（docs/rules/04 §5.1）
        for c in range(n_expected + 1, (ws.max_column or 0) + 1):
            if not _blank(ws.cell(row=r, column=c).value):
                report.cell(file, sheet, r, c, _s(cells[0]), "",
                            f"第 {n_expected + 1} 列之后不应有内容（本表只有 {n_expected} 列）")
        if _blank(cells[0]):
            report.cell(file, sheet, r, 1, "", "Id", "「Id」不能为空（整行为空请直接删除该行）")
            continue
        rows.append((r, cells))

    return Table(file, sheet, expected_fields, rows,
                 generated=(file in TABLE_GENERATORS))


# ════════════════════════════════════════════════════════════════════════════
# 3. 类型 / 枚举 / 外键 / 规则值
# ════════════════════════════════════════════════════════════════════════════

def as_int(report: Report, t: Table, row: int, field: str, key: str, v, required: bool = False):
    col = t.col(field)
    if _blank(v):
        if required:
            report.cell(t.file, t.name, row, col, key, field, "必填，不能为空")
        return None
    if isinstance(v, bool):
        report.cell(t.file, t.name, row, col, key, field, f"期望整数，实际是布尔 {v!r}")
        return None
    if isinstance(v, int):
        report.ok()
        return v
    if isinstance(v, float):
        if v.is_integer():
            report.ok()
            return int(v)
        report.cell(t.file, t.name, row, col, key, field, f"期望整数，实际 {v!r}（小数请改用 float 列）")
        return None
    s = _s(v)
    if re.fullmatch(r"[+-]?\d+", s):
        report.ok()
        return int(s)
    report.cell(t.file, t.name, row, col, key, field, f"期望整数，实际 {v!r}")
    return None


def as_float(report: Report, t: Table, row: int, field: str, key: str, v, required: bool = False):
    col = t.col(field)
    if _blank(v):
        if required:
            report.cell(t.file, t.name, row, col, key, field, "必填，不能为空")
        return None
    if isinstance(v, bool):
        report.cell(t.file, t.name, row, col, key, field, f"期望浮点，实际是布尔 {v!r}")
        return None
    if isinstance(v, (int, float)):
        f = float(v)
        if f != f or f in (float("inf"), float("-inf")):
            report.cell(t.file, t.name, row, col, key, field, f"浮点不能是 NaN/Inf，实际 {v!r}")
            return None
        report.ok()
        return f
    s = _s(v)
    if re.fullmatch(r"[+-]?\d+(?:\.\d+)?", s):
        report.ok()
        return float(s)
    report.cell(t.file, t.name, row, col, key, field, f"期望浮点，实际 {v!r}")
    return None


def check_float_range(report: Report, t: Table, row: int, field: str, key: str, value) -> None:
    """数值列解析成 float 后再查一次 RULE_RANGES 的合理范围（工程口径，不随规则层删除）。"""
    rng = RULE_RANGES.get(field)
    if value is None or rng is None:
        return
    lo, hi, allow_lo, allow_hi, unit = rng
    bad = (value < lo or value > hi or (value == lo and not allow_lo)
           or (value == hi and not allow_hi))
    if bad:
        lo_txt = ("[" if allow_lo else "(") + f"{lo:g}"
        hi_txt = f"{hi:g}" + ("]" if allow_hi else ")")
        report.cell(t.file, t.name, row, t.col(field), key, field,
                    f"值 {value:g}{unit} 超出合理范围 {lo_txt}, {hi_txt}")
    else:
        report.ok()


def as_bool(report: Report, t: Table, row: int, field: str, key: str, v):
    if _blank(v):
        return None
    s = _s(v).upper()
    if s in ("TRUE", "FALSE"):
        report.ok()
        return s == "TRUE"
    report.cell(t.file, t.name, row, t.col(field), key, field,
                f"期望布尔（写 TRUE / FALSE），实际 {v!r}")
    return None


def as_enum(report: Report, t: Table, row: int, field: str, key: str, v, enum_name: str):
    if _blank(v):
        return None
    allowed = ENUMS.get(enum_name, [])
    s = _s(v)
    for candidate in allowed:
        if candidate.lower() == s.lower():
            if candidate != s:
                # 大小写不敏感但生成物会规范化：提醒一下，不算失败
                report.ok()
            else:
                report.ok()
            return candidate
    report.cell(t.file, t.name, row, t.col(field), key, field,
                f"「{s}」不是 {enum_name} 的成员（允许：{'/'.join(allowed)}）")
    return None


def as_string(report: Report, t: Table, row: int, field: str, key: str, v, required: bool = False) -> str:
    if _blank(v):
        if required:
            report.cell(t.file, t.name, row, t.col(field), key, field, "必填，不能为空")
        return ""
    if not isinstance(v, str):
        report.cell(t.file, t.name, row, t.col(field), key, field,
                    f"期望字符串，实际是 {type(v).__name__} {v!r}（Id 不能是纯数字）")
        return ""
    report.ok()
    return v.strip()


def as_id(report: Report, t: Table, row: int, field: str, key: str, pattern=None,
          pattern_note: str = "") -> None:
    pat = pattern or ID_RE
    if pat.match(key):
        report.ok()
    else:
        note = pattern_note or "小写字母开头，仅小写字母/数字/下划线（允许 . 分段），2~48 字符"
        report.cell(t.file, t.name, row, t.col(field), key, field,
                    f"Id 格式非法「{key}」（{note}）")


def _suggest(needle: str, pool) -> str:
    """便宜的拼写提示：共同前缀最长且 ≥3 的候选。"""
    nd = needle.lower().replace("-", "_")
    best, best_score = "", 0
    for cand in pool:
        c = cand.lower()
        if c == nd:
            return cand
        prefix = 0
        for a, b in zip(c, nd):
            if a != b:
                break
            prefix += 1
        if prefix >= 3 and prefix > best_score:
            best, best_score = cand, prefix
    return best


def as_ref(report: Report, t: Table, row: int, field: str, key: str, v,
           target: "set[str] | dict[str, object] | None", target_name: str,
           required: bool = False) -> str:
    s = _s(v)
    if not s:
        if required:
            report.cell(t.file, t.name, row, t.col(field), key, field, "必填，不能为空")
        return ""
    if target is None:
        return s
    if s in target:
        report.ok()
        return s
    hint = _suggest(s, target)
    report.cell(t.file, t.name, row, t.col(field), key, field,
                f"引用的「{s}」在 {target_name} 里不存在" + (f"（是否想写 {hint}?）" if hint else ""))
    return s


# ── 规则值解析 ──────────────────────────────────────────────────────────────

def parse_rule_value(text: str):
    """真解析一条规则值。返回 (错误说明, 形态)。错误说明为空串 = 合法。"""
    if RULE_LITERAL_RE.match(text):
        return "", "literal"

    m = RULE_STAT_RE.match(text)
    if m:
        stat, sign, amount, pct = m.groups()
        if stat not in STAT_IDS:
            hint = _suggest(stat, STAT_IDS)
            return f"stat: 后面的「{stat}」不是已知 StatId" + (f"（是否想写 {hint}?）" if hint else ""), "stat"
        if sign and not pct:
            return (f"stat: 的 ± 是**百分比层**，必须带 %：写 stat:{stat}{sign}{amount}%"
                    f"（想要绝对值请写数字字面量）"), "stat"
        return "", "stat"

    m = RULE_WSTAT_RE.match(text)
    if m:
        stat, sign, amount, pct, _default = m.groups()
        if stat not in STAT_IDS:
            hint = _suggest(stat, STAT_IDS)
            return f"wstat: 后面的「{stat}」不是已知 StatId" + (f"（是否想写 {hint}?）" if hint else ""), "wstat"
        if sign and not pct:
            return f"wstat: 的 ± 加成必须带 %（如 wstat:WeaponDamage+20%）", "wstat"
        return "", "wstat"

    m = RULE_FLAGS_RE.match(text)
    if m:
        return "", "flags"

    if RULE_BARE_RE.match(text):
        return "", "bare"

    m = RULE_RAND_SCALE_RE.match(text)
    if m:
        base, frac = float(m.group(1)), float(m.group(2))
        if not (0.0 <= frac <= 1.0):
            return (f"rand:a+b 的 b 是抖动比例（0~1），{frac:g} 非法；"
                    f"「基础值 ±50%」请写 rand:{m.group(1)}+0.5，"
                    f"「a 到 b 的均匀区间」请写 rand:a~b"), "rand_scale"
        return "", "rand_scale"

    m = RULE_RAND_RANGE_RE.match(text)
    if m:
        lo, hi = float(m.group(1)), float(m.group(2))
        if hi < lo:
            return f"rand:a~b 要求 a<=b（实际 {lo:g}~{hi:g}）", "rand_range"
        return "", "rand_range"

    return (f"无法解析的规则值「{text}」；合法写法：12.5 / -5 / stat:MoveSpeed / "
            f"stat:Damage+20% / wstat:WeaponDamage(5) / flags:pierce / chain:depth / "
            f"chain:count / viable:count / perf / rand:2~3 / rand:10+0.5"), ""


def estimate_rule_value(text: str):
    """规则值的「典型值」（范围检查用）：字面量取字面量，rand 取上界，其余返回 None。"""
    if RULE_LITERAL_RE.match(text):
        return float(text)
    m = RULE_RAND_SCALE_RE.match(text)
    if m:
        base, frac = float(m.group(1)), float(m.group(2))
        return base * (1.0 + frac) if base >= 0 else base * (1.0 - frac)
    m = RULE_RAND_RANGE_RE.match(text)
    if m:
        return float(m.group(2))
    return None


def check_rule_cell(report: Report, t: Table, row: int, field: str, key: str, v,
                    tags: "set[str] | None") -> str:
    """校验一格规则值。返回形态名（空串 = 不合法）。"""
    col = t.col(field)
    if _blank(v):
        report.cell(t.file, t.name, row, col, key, field,
                    "规则值列不能为空；「没有效果」请显式写 0（空 = 未填，0 = 明确为零，语义不同）")
        return ""
    text = _s(v)
    err, kind = parse_rule_value(text)
    if err:
        report.cell(t.file, t.name, row, col, key, field, err)
        return ""
    report.ok()

    if kind == "flags" and tags is not None:
        tag = text[len("flags:"):]
        if tag not in tags:
            hint = _suggest(tag, tags)
            report.cell(t.file, t.name, row, col, key, field,
                        f"flags: 后面的「{tag}」不是 Tags 表里的 TagId"
                        + (f"（是否想写 {hint}?）" if hint else ""))
            return ""
        report.ok()

    est = estimate_rule_value(text)
    rng = RULE_RANGES.get(field)
    if est is not None and rng is not None:
        lo, hi, allow_lo, allow_hi, unit = rng
        bad = (est < lo or est > hi or (est == lo and not allow_lo)
               or (est == hi and not allow_hi))
        if bad:
            lo_txt = ("[" if allow_lo else "(") + f"{lo:g}"
            hi_txt = f"{hi:g}" + ("]" if allow_hi else ")")
            report.cell(t.file, t.name, row, col, key, field,
                        f"典型值 {est:g}{unit} 超出合理范围 {lo_txt}, {hi_txt}（原文「{text}」）")
            return ""
        report.ok()
    return kind


def check_recipe(report: Report, t: Table, row: int, key: str, field: str, v,
                 tags: "dict[str, int]") -> None:
    """Recipe：8 个 TagId 连接成 64 位配方字；空 = 不进熔炉。

    ★ 分隔符：设计稿写「用 . 连接」，但 TagId 本身带 `tag.` 前缀，用 `.` 会与前缀撞车
    （tag.pistol.tag.kinetic 无法切分）。因此**分隔符定为 `.`，但切成 token 时按 `tag.`
    前缀切**：`tag.a.tag.b...` → 8 段。同时兼容显式分隔符 `|`（`tag.a|tag.b|...`），
    推荐后者——它没有歧义，人能一眼数清段数。
    """
    s = _s(v)
    if not s:
        return
    col = t.col(field)
    if "|" in s:
        parts = [p.strip() for p in s.split("|")]
    else:
        m = re.match(r"^((?:tag\.[a-z][a-z0-9_]*)+)$", s)
        parts = re.findall(r"tag\.[a-z][a-z0-9_]*", s) if m else [s]
    if len(parts) != 8:
        report.cell(t.file, t.name, row, col, key, field,
                    f"配方必须是 8 个 TagId（64 位配方字 = 8 段 × 8 位），实际 {len(parts)} 段：「{s}」；"
                    f"推荐用 | 分隔，如 tag.pistol|tag.kinetic|…（共 8 段）")
        return
    bad = [p for p in parts if p not in tags]
    if bad:
        hint = ", ".join(f"{p}→{_suggest(p, tags)}" for p in bad if _suggest(p, tags))
        report.cell(t.file, t.name, row, col, key, field,
                    f"配方里的 TagId 不存在：{bad}" + (f"（是否想写 {hint}）" if hint else ""))
        return
    no_bit = [p for p in parts if tags[p] == -1]
    if no_bit:
        report.cell(t.file, t.name, row, col, key, field,
                    f"配方里的 tag 没有配方位（BitMask = -1，不进配方字）：{no_bit}")
        return
    report.ok()


# ════════════════════════════════════════════════════════════════════════════
# 4. 逐表校验
# ════════════════════════════════════════════════════════════════════════════

def validate_tags(report: Report, t: Table) -> "dict[str, int]":
    """Tags：TagIndex 从 0 连续、BitMask ∈ [0,63]∪{-1} 且非 -1 唯一。返回 {TagId: BitMask}。"""
    seen: "dict[str, int]" = {}
    index_owner: "dict[int, str]" = {}
    mask_owner: "dict[int, str]" = {}
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "TagId", key, TAG_ID_RE,
              "TagId 必须形如 tag.<小写名>，如 tag.pistol（小写字母开头，仅小写字母/数字/下划线）")
        if key in seen:
            report.cell(t.file, t.name, row, t.col("TagId"), key, "TagId",
                        f"TagId 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row

        idx = as_int(report, t, row, "TagIndex", key, t.cell(cells, "TagIndex"), required=True)
        if idx is not None:
            if idx < 0:
                report.cell(t.file, t.name, row, t.col("TagIndex"), key, "TagIndex",
                            f"不能为负（实际 {idx}）")
            elif idx in index_owner:
                report.cell(t.file, t.name, row, t.col("TagIndex"), key, "TagIndex",
                            f"TagIndex {idx} 与「{index_owner[idx]}」重复")
            else:
                index_owner[idx] = key
                report.ok()

        as_enum(report, t, row, "Family", key, t.cell(cells, "Family"), "TagFamily")
        as_enum(report, t, row, "Category", key, t.cell(cells, "Category"), "TagCategory")
        as_enum(report, t, row, "Group", key, t.cell(cells, "Group"), "TagGroup")

        mask = as_int(report, t, row, "BitMask", key, t.cell(cells, "BitMask"), required=True)
        if mask is not None:
            if mask == -1:
                report.ok()
            elif 0 <= mask <= 63:
                if mask in mask_owner:
                    report.cell(t.file, t.name, row, t.col("BitMask"), key, "BitMask",
                                f"位 {mask} 已被「{mask_owner[mask]}」占用（非 -1 的 BitMask 必须唯一）")
                else:
                    mask_owner[mask] = key
                    report.ok()
            else:
                report.cell(t.file, t.name, row, t.col("BitMask"), key, "BitMask",
                            f"取值应为 0..63 或 -1，实际 {mask}")

        as_string(report, t, row, "Note", key, t.cell(cells, "Note"))

    # TagIndex 必须正好是 0..n-1 的一个排列
    n = len(t.rows)
    got = set(index_owner)
    expect = set(range(n))
    if got != expect:
        missing = sorted(expect - got)
        out = sorted(got - expect)
        detail = []
        if missing:
            detail.append(f"缺少 {missing}")
        if out:
            detail.append(f"超出范围 {out}")
        report.err(f"{t.file}/{t.name} 第{FIRST_DATA_ROW}行起",
                   f"TagIndex 必须从 0 连续递增、不允许空洞或跳跃（共 {n} 个 tag，应为 0..{n - 1}）："
                   + "，".join(detail))
    else:
        report.ok()

    # ★ 按字段名取 BitMask，不按列号：多轴标签扩展在 Family 处插入了新列，
    #   写死 c[4] 会在列结构变化后静默读成 Category → 全部 tag 变成没有配方位。
    return {_s(c[0]): _int_or(t.cell(c, "BitMask"), -1) for _, c in t.rows}


def check_tag_tiers(report: Report, t: Table) -> None:
    """标签分层纪律：层与轴自洽 + **标识层不得影响玩法**。

    标识层（Loot / Attract / Faction / Theme / Aura / Craft）只用于归属与吸引匹配。
    一旦它占了配方位或产生了能力位，它就偷偷变成了逻辑标签 —— 这里把这条路堵死。
    """
    for row, cells in t.rows:
        key = _s(cells[0])
        tier = _s(t.cell(cells, "Tier"))
        family = _s(t.cell(cells, "Family"))
        group = _s(t.cell(cells, "Group"))
        bitmask = _int_or(t.cell(cells, "BitMask"), -1)

        expected = family_tier(family)
        if expected and tier != expected:
            report.cell(t.file, t.name, row, t.col("Tier"), key, "Tier",
                        f"轴「{family}」属于 {expected} 层，Tier 却写着「{tier}」")

        if tier == "Identity":
            if group != "None":
                report.cell(t.file, t.name, row, t.col("Group"), key, "Group",
                            f"标识层标签的 Group 必须是 None（否则会产出能力位），实际「{group}」")
            if bitmask != -1:
                report.cell(t.file, t.name, row, t.col("BitMask"), key, "BitMask",
                            f"标识层标签的 BitMask 必须是 -1（不得进配方字），实际 {bitmask}")
        report.ok()


def check_tag_families(report: Report, t: Table) -> "dict[str, str]":
    """标签轴一致性（多轴标签扩展）：返回 {TagId: Family}。

    · **Family 与 Group 的关系**：Group 是「实现分组」——`ObjectKind` 组决定 Capability 位；
      Family 是「索引轴」——强化 / 图鉴 / 筛选按轴取范围。同一个 tag 两者必须指向同一件事，
      所以只有**一个**历史遗留例外：`ObjectKind` 组在 TagFamily 里登记为 `Kind`
      （枚举里没有 `ObjectKind` 这个名字，而"对象种类"就是 Kind 轴）。
      `Chain` 组是 Ability 轴的分组（熔炉链递推属于能力）。
    · **同轴互斥**的轴见 <see cref="check_tag_axes_per_object"/>。
    """
    family_of: "dict[str, str]" = {}
    for row, cells in t.rows:
        key = _s(cells[0])
        family = _s(t.cell(cells, "Family"))
        group = _s(t.cell(cells, "Group"))
        family_of[key] = family
        if not family or not group:
            continue

        # ★ 标识层标签**不进 Group↔Family 对照**：它们的 Group 恒为 None（不产出能力位），
        #   而 Family 是标识轴（Loot/Attract/...）。两者本来就是两回事，不该要求相等。
        #   标识层的强约束改由 check_tag_tiers 把关（Group 必须 None、BitMask 必须 -1）。
        if family in IDENTITY_FAMILIES:
            report.ok()
            continue

        expected = TAG_GROUP_TO_FAMILY.get(group, group)
        if family != expected:
            report.cell(t.file, t.name, row, t.col("Family"), key, "Family",
                        f"Family「{family}」与 Group「{group}」不一致：组「{group}」应属于轴「{expected}」"
                        f"（Family 是索引轴，Group 是实现分组，对同一个 tag 必须指向同一件事）")
        else:
            report.ok()
    return family_of


def check_tag_axes_per_object(report: Report, obj_t: Table, tag_family: "dict[str, str]") -> None:
    """每个物体的「同轴互斥」检查。

    唯一性轴（Kind / WeaponKind / ProjectileKind / Element / Rarity / Race / Role / Effect）
    每个物体最多命中一个标签：稀有度不可能既是普通又是稀有，族裔不可能既是哥布林又是史莱姆。
    **Ability 轴刻意不互斥**（穿透 + 弹跳 + 分裂可以叠在同一个弹上），这正是 ECS 组合的意义。
    """
    # Race 是**分层轴**（祖先 tag.humanoid + 具体 tag.goblin 可以同时命中），不在这里；
    # 这样「对人形增伤」能命中哥布林，「对哥布林增伤」只命中哥布林。
    exclusive = {"Kind", "WeaponKind", "ProjectileKind", "Element", "Rarity", "Role", "Effect"}
    for row, cells in obj_t.rows:
        key = _s(cells[0])
        by_family: "dict[str, list[str]]" = {}
        for name in _tag_list(t_cell(obj_t, cells, "Tags")):
            family = tag_family.get(name)
            if family:
                by_family.setdefault(family, []).append(name)
        bad = False
        for family, names in by_family.items():
            if family in exclusive and len(names) > 1:
                report.cell(obj_t.file, obj_t.name, row, obj_t.col("Tags"), key, "Tags",
                            f"同轴「{family}」命中了 {len(names)} 个标签 {names}：该轴是互斥轴，"
                            f"一个物体只能有一个（想表达叠加效果的请用 Ability 轴的标签）")
                bad = True
        if not bad:
            report.ok()


def validate_structure_only(report: Report, t: Table) -> None:
    """结构表（v4 的 Assemblies / VariantAssembly / 各种 Pack / 英雄 Weapons）：只校验结构。

    这些表的业务外键由 C# 加载期校验器（tests/Characters/CharacterXlsxBinder）负责，
    那里的报错能直接指到「缺哪个包」。本函数确认 Id 非空且格式合法。
    """
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if not key:
            report.cell(t.file, t.name, row, 1, "", "Id", "「Id」不能为空（整行为空请直接删除该行）")
        else:
            report.ok()


# 规范动画状态键：VisualPacks.AnimClips 只认这六个（大小写不敏感，统一转小写）。
ANIM_STATES = ("idle", "walk", "run", "attack", "hurt", "dead")


def _glb_animation_names(path: Path) -> "list[str] | None":
    """读 .glb 的 JSON chunk，返回动画名列表；不是 glb / 读不了返回 None。

    glb 布局：12 字节头 `<4sII`（magic 必须是 b"glTF"）+ 若干 chunk，每个 chunk 头
    `<I4s`（长度 + 类型）。只读第一个 JSON chunk，够拿到 animations 列表。
    任何 IO/格式问题都返回 None（调用方据此降级为「无法确认」，不判错）。
    """
    try:
        with path.open("rb") as f:
            header = f.read(12)
            if len(header) < 12:
                return None
            magic, _version, _length = struct.unpack("<4sII", header)
            if magic != b"glTF":
                return None
            chunk_header = f.read(8)
            if len(chunk_header) < 8:
                return None
            chunk_len, chunk_type = struct.unpack("<I4s", chunk_header)
            if chunk_type != b"JSON":
                return None
            payload = f.read(chunk_len)
        if len(payload) < chunk_len:
            return None
        data = json.loads(payload.decode("utf-8"))
        animations = data.get("animations", [])
        return [str(a.get("name", "")) for a in animations if isinstance(a, dict)]
    except (OSError, struct.error, ValueError, UnicodeDecodeError):
        return None


def _clip_matches(animation_name: str, clip: str) -> bool:
    """片段名匹配：全等 / 以 |clip 结尾 / 按 '|' 分段全等。

    第三种兼容「片段名在中间、尾部被截断」的导出器，例如
    CharacterArmature|CharacterArmature|CharacterArmature|Death|CharacterArmature|Dea。
    """
    return animation_name == clip or animation_name.endswith("|" + clip) or clip in animation_name.split("|")


def _resolve_asset_path(model_path: str) -> "Path | None":
    """把表里的模型路径解析成磁盘上的真实路径；解析不了返回 None。

    Godot 的 `res://` 就是项目根 → 剥掉前缀后在 PROJECT_ROOT 下找。
    也接受 `素材/...` 这种项目根相对写法（charsacters.xlsx 老数据用过）。
    纯资源名（不含 `/` 也不含 `.glb` 等扩展名）视为「内置名」，无法查磁盘，返回 None。
    """
    p = model_path.strip().replace("\\", "/")
    if p.startswith("res://"):
        p = p[len("res://"):]
    elif p.startswith("user://") or p.startswith("uid://"):
        return None          # 引擎内部路径，不是磁盘文件
    if not p:
        return None
    return PROJECT_ROOT / p


def validate_visual_packs(report: Report, vt: "Table | None") -> "set[str]":
    """外观包表：Scale > 0 / TintHex 形如 #RRGGBB / ★ 模型路径必须真实存在 /
    ★ AnimClips 是「状态→片段」映射且映射里的片段必须真实存在于模型。

    这是本轮最关键的一条检查：正是因为「模型路径存在性」从未被校验过，
    `res://素材/Characters/TestHero.glb` 这个根本不存在的路径才能一路潜伏到运行时，
    加载失败后再静默退回白模胶囊，没有任何人发现。

    **ModelPath 可空**：空 = 「这个包有意没有模型」（如 `vp_none`）。见函数内注释。

    **AnimClips 语义**：`state=clip` 逗号分隔，状态键只认 idle/walk/run/attack/hurt/dead；
    空 = 按状态同名匹配。片段名允许只写骨骼前缀之后的尾巴（如 `Idle`、`Idle_Atta`），
    存在性按「全等 / 以 `|clip` 结尾 / 按 `|` 分段全等」判定；能读到 glb 时据此报告缺失片段，
    读不到则只提醒「无法确认」。

    返回 `(所有包 id, 其中没有模型的包 id)`——后者给 `check_object_visuals` 用。
    """
    ids: "set[str]" = set()
    no_model: "set[str]" = set()
    if vt is None:
        return ids, no_model

    seen: "dict[str, int]" = {}
    for row, cells in vt.rows:
        key = _s(cells[0])
        as_id(report, vt, row, "Id", key)
        if key in seen:
            report.cell(vt.file, vt.name, row, vt.col("Id"), key, "Id",
                        f"Id 重复（与第 {seen[key]} 行相同）")
        else:
            seen[key] = row
            report.ok()
        ids.add(key)

        # ── 模型路径：★ 磁盘存在性（可空 = 「这个包有意没有模型」）──
        #
        # 空 ModelPath 是**一等公民**，不是漏填：`vp_none` 就是靠它表达
        # 「这个物件有意没有模型」（特效/纯逻辑物件）。配合 `Objects.VisualPack` 必填，
        # 「有意为空」与「忘了填」在数据上永远可区分 —— 前者写 vp_none，后者根本不过检查。
        model_path = as_string(report, vt, row, "ModelPath", key, t_cell(vt, cells, "ModelPath"))
        if model_path:
            resolved = _resolve_asset_path(model_path)
            if resolved is None:
                report.err(f"{vt.file}/{vt.name} 第{row}行{get_column_letter(vt.col('ModelPath'))}列"
                           f"（{key}.ModelPath）",
                           f"无法解析为磁盘路径：「{model_path}」"
                           f"（必须是 res://素材/... 形式；引擎内部路径查不了存在性）")
            elif not resolved.is_file():
                # 给出最接近的候选，帮策划一眼看出是打错字还是文件根本没进库
                hint = _suggest_similar_asset(model_path)
                report.err(f"{vt.file}/{vt.name} 第{row}行{get_column_letter(vt.col('ModelPath'))}列"
                           f"（{key}.ModelPath）",
                           f"模型文件在磁盘上不存在：「{model_path}」"
                           f"（已按 res:// = 项目根 解析为「{resolved}」）"
                           f"{hint}")
            else:
                report.ok()
        else:
            # 无模型的包，Scale/TintHex/AnimClips 全是死字段，填了纯属误解
            report.ok()
            no_model.add(key)
            for dead in ("TintHex", "AnimClips"):
                if as_string(report, vt, row, dead, key, t_cell(vt, cells, dead)):
                    report.cell(vt.file, vt.name, row, vt.col(dead), key, dead,
                                f"这个外观包没有 ModelPath（有意无模型），"
                                f"「{dead}」无从生效 —— 请清空，或给包补上模型")

        # ── 缩放必须 > 0 ──
        scale = as_float(report, vt, row, "Scale", key, t_cell(vt, cells, "Scale"), required=True)
        if scale is not None:
            if scale <= 0:
                report.cell(vt.file, vt.name, row, vt.col("Scale"), key, "Scale",
                            f"缩放必须 > 0（实际 {scale:g}）；0 或负数会让模型塌成一点或镜像翻转")
            else:
                report.ok()

        # ── 染色 #RRGGBB（可空）──
        tint = as_string(report, vt, row, "TintHex", key, t_cell(vt, cells, "TintHex"))
        if tint and not re.fullmatch(r"#[0-9A-Fa-f]{6}", tint):
            report.cell(vt.file, vt.name, row, vt.col("TintHex"), key, "TintHex",
                        f"必须是 #RRGGBB 形式（实际「{tint}」）；空 = 不染色")
        else:
            report.ok()

        # ── 动画片段映射：state=clip 逗号分隔；空 = 按状态同名匹配 ──
        #    合法状态键只有 ANIM_STATES 六个；片段名允许只写骨骼前缀后的尾巴（如 Idle、
        #    Idle_Atta），存在性按「全等 或 以 |clip 结尾」判定。
        clips = as_string(report, vt, row, "AnimClips", key, t_cell(vt, cells, "AnimClips"))
        if not clips:
            # 空 = 按状态同名匹配（合法）
            report.ok()
        elif not model_path:
            # 无模型包：AnimClips 是死字段，上面「无模型包不许有死字段」检查已报，不重复
            report.ok()
        else:
            mapping: "dict[str, str]" = {}
            bad_items: "list[str]" = []
            for index, item in enumerate((x.strip() for x in clips.split(",")), start=1):
                if not item:
                    continue
                state, sep, clip_name = item.partition("=")
                state = state.strip().lower()
                clip_name = clip_name.strip()
                problem = ""
                if not sep:
                    problem = f"第 {index} 项「{item}」缺少 '='，期望 state=clip"
                elif state not in ANIM_STATES:
                    problem = (f"第 {index} 项「{item}」状态键「{state}」非法，"
                               f"合法状态：{'/'.join(ANIM_STATES)}")
                elif not clip_name:
                    problem = f"第 {index} 项「{item}」片段名为空"
                elif not re.fullmatch(r"[A-Za-z0-9_.|: -]+", clip_name):
                    problem = (f"第 {index} 项「{item}」片段名含非法字符"
                               f"（允许字母/数字/_ . | : 空格 -）")
                elif state in mapping:
                    problem = f"第 {index} 项「{item}」状态键「{state}」重复"
                if problem:
                    bad_items.append(problem)
                else:
                    mapping[state] = clip_name
            if bad_items:
                report.cell(vt.file, vt.name, row, vt.col("AnimClips"), key, "AnimClips",
                            "格式错误：" + "；".join(bad_items) + "。"
                            f"期望 state=clip 逗号分隔，合法状态：{'/'.join(ANIM_STATES)}")
                continue
            report.ok()
            # 片段必须真实存在于模型：能读到 glb 时判定，读不到只提醒
            resolved = _resolve_asset_path(model_path)
            if resolved is None or not resolved.is_file():
                # 模型路径解析/存在性已在上面的 ModelPath 检查报错，这里不重复
                pass
            else:
                names = _glb_animation_names(resolved)
                if names is None:
                    report.warn(
                        f"{vt.file}/{vt.name} 第{row}行（{key}.AnimClips）",
                        f"无法读取模型「{model_path}」的动画清单，无法确认片段是否存在")
                else:
                    missing = [f"{state}={clip}" for state, clip in mapping.items()
                               if not any(_clip_matches(n, clip) for n in names)]
                    if missing:
                        available = sorted({seg for n in names for seg in n.split("|") if seg})
                        report.err(
                            f"{vt.file}/{vt.name} 第{row}行{get_column_letter(vt.col('AnimClips'))}列"
                            f"（{key}.AnimClips）",
                            f"动画片段在模型里不存在：{missing}；"
                            f"模型「{model_path}」可用片段名：{available}")
                    else:
                        report.ok()

    # 表内「同一路径 + 同一染色 + 同一缩放」的重复包 = 冗余（不算错，只提醒）
    sig: "dict[tuple, str]" = {}
    for row, cells in vt.rows:
        key = _s(cells[0])
        s = (_s(t_cell(vt, cells, "ModelPath")), _s(t_cell(vt, cells, "Scale")),
             _s(t_cell(vt, cells, "TintHex")))
        if s in sig and s[0]:
            report.warn(f"{vt.file}/{vt.name} 第{row}行（{key}）",
                        f"与「{sig[s]}」的 ModelPath/Scale/TintHex 完全相同，"
                        f"两个外观包视觉上一模一样（改 TintHex 或 Scale 才有区分意义）")
        else:
            sig.setdefault(s, key)
        report.ok()
    return ids, no_model


def _suggest_similar_asset(model_path: str) -> str:
    """在素材库里找同名/近名的 .glb，帮策划定位打错的路径。"""
    name = _s(model_path).replace("\\", "/").rsplit("/", 1)[-1]
    if not name:
        return ""
    stem = name[:-4] if name.lower().endswith(".glb") else name
    asset_root = PROJECT_ROOT / "素材"
    if not asset_root.is_dir():
        return ""
    exact, same_stem, loose = [], [], []
    for p in asset_root.rglob("*.glb"):
        rel = p.relative_to(PROJECT_ROOT).as_posix()
        if p.name == name:
            exact.append(rel)
        elif p.stem == stem:
            same_stem.append(rel)
        elif stem and stem.lower() in p.stem.lower():
            loose.append(rel)
    if exact:
        return f"；素材库里有同名文件：res://{exact[0]}"
    if same_stem:
        return f"；同名（不同扩展名）：res://{same_stem[0]}"
    if loose:
        return f"；名字相近的候选：res://{loose[0]}"
    if stem:
        return f"；素材库里没有任何文件名包含「{stem}」，请确认资产是否已导入 素材/"
    return ""



    try:
        return int(v)
    except (TypeError, ValueError):
        return default


def _int_or(v, default: int) -> int:
    try:
        return int(v)
    except (TypeError, ValueError):
        return default


def validate_objects(report: Report, t: Table, tags: "dict[str, int]") -> None:
    """Objects 逐行类型 / Tags 存在 / StatPacks 五段格式 / 尺寸。外键与能力位在后面专门校验。"""
    seen: "dict[str, int]" = {}
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if key in seen:
            report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                        f"Id 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row

        as_string(report, t, row, "DisplayKey", key, t.cell(cells, "DisplayKey"), required=True)

        names = _tag_list(t.cell(cells, "Tags"))
        bad = False
        for name in names:
            if name not in tags:
                hint = _suggest(name, tags)
                report.cell(t.file, t.name, row, t.col("Tags"), key, "Tags",
                            f"未知 TagId「{name}」" + (f"（是否想写 {hint}?）" if hint else ""))
                bad = True
            else:
                report.ok()
        if len(set(names)) != len(names):
            report.cell(t.file, t.name, row, t.col("Tags"), key, "Tags", f"标签重复：{names}")
            bad = True
        if not names:
            # 允许：纯表现物体（特效）不带任何标签 —— 运行时 Capability 落子为 None。
            report.ok()
        if not bad:
            report.ok()

        as_string(report, t, row, "Cluster", key, t.cell(cells, "Cluster"))

        raw_sp = _s(t.cell(cells, "StatPacks"))
        sp_ok = True
        if raw_sp:
            parts = raw_sp.split(";")
            if len(parts) != 5:
                report.cell(t.file, t.name, row, t.col("StatPacks"), key, "StatPacks",
                            f"必须 5 段（Base;Growth;Equipment;Buff;Temporary），"
                            f"实际 {len(parts)} 段：「{raw_sp}」")
                sp_ok = False
            else:
                report.ok()
                for i, seg in enumerate(parts):
                    seg = seg.strip()
                    if seg and not PACK_ID_RE.match(seg):
                        report.cell(t.file, t.name, row, t.col("StatPacks"), key, "StatPacks",
                                    f"第 {i + 1} 段的包名「{seg}」格式非法")
                        sp_ok = False
        _ = sp_ok

        as_string(report, t, row, "RenderId", key, t.cell(cells, "RenderId"))
        for f in ("Radius", "Height"):
            v = as_float(report, t, row, f, key, t.cell(cells, f))
            if v is not None and v < 0:
                report.cell(t.file, t.name, row, t.col(f), key, f, f"不能为负（实际 {v}）")
            elif v is not None:
                report.ok()
        as_string(report, t, row, "Note", key, t.cell(cells, "Note"))


def _object_capabilities(tag_names: "list[str]", tag_group: "dict[str, str]") -> "set[str]":
    """把 `Objects.Tags` 翻成能力位名集合（小写比较）。

    口径与 `scripts/data/Content/ContentBinder.cs` 的 `LoadTagGroups` 完全一致：
      · `Group == ObjectKind` → tag 名最后一段就是能力位名（`tag.weapon` → `Weapon`）；
      · 其它组 → 组名就是能力位名（`Effect` 组 → `EffectBurst`，由 C# 侧该位承载）。
    唯一新增的是把 `Effect` 组显式映射到 `EffectBurst` —— 它就是这个组的能力位名字，
    不维护第二份 tag 名单。
    """
    caps: "set[str]" = set()
    for name in tag_names:
        group = tag_group.get(name, "")
        if not group:
            continue   # 未知标签已由 validate_objects 报过
        if group == "ObjectKind":
            caps.add(name.rsplit(".", 1)[-1].lower())
        elif group == _EFFECT_TAG_GROUP:
            caps.add(EFFECT_CAPABILITY.lower())
        else:
            caps.add(group.lower())
    return caps


def validate_effects(report: Report, t: Table, obj_t: Table,
                     obj_tag_map: "dict[str, list[str]]",
                     tag_group: "dict[str, str]") -> "set[str]":
    """Effects（T48 命中特效表）逐行校验，返回本表 Id 集合供 Weapons.ImpactEffect 外键用。

    规则：
      · Id 必填、本表唯一；
      · ObjectId 必填、指向 `Objects.Id`，且该物件必须解析出 `EffectBurst` 能力位
        （即身上挂了 Group=Effect 的标签）—— 否则「命中特效」会指向一个不是特效的物件，
        运行期表现层拿它去播特效只会静默什么也不发生；
      · Lifetime > 0（0 秒特效永远看不见）；
      · HitStopMs >= 0（0 = 不顿帧，合法）；
      · ShakeIntensity ∈ [0, 1]（0 = 不震屏）。
    """
    seen: "dict[str, int]" = {}
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if key in seen:
            report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                        f"Id 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row

        obj = as_ref(report, t, row, "ObjectId", key, t.cell(cells, "ObjectId"),
                     obj_t.by_id, "Objects", required=True)
        if obj and obj in obj_tag_map:
            caps = _object_capabilities(obj_tag_map[obj], tag_group)
            if EFFECT_CAPABILITY.lower() not in caps:
                report.cell(t.file, t.name, row, t.col("ObjectId"), key, "ObjectId",
                            f"Objects「{obj}」没有 {EFFECT_CAPABILITY} 能力位"
                            f"（它的 Tags 里没有 Group=Effect 的标签，实际 {obj_tag_map[obj]}）"
                            f"—— Effects 行必须指向一个特效物件，否则表现层没有可播的东西")
            else:
                report.ok()

        lifetime = as_float(report, t, row, "Lifetime", key, t.cell(cells, "Lifetime"),
                            required=True)
        if lifetime is not None:
            if lifetime <= 0:
                report.cell(t.file, t.name, row, t.col("Lifetime"), key, "Lifetime",
                            f"必须 > 0（实际 {lifetime:g}）：0 秒特效永远看不见")
            else:
                report.ok()

        hit_stop = as_float(report, t, row, "HitStopMs", key, t.cell(cells, "HitStopMs"),
                            required=True)
        if hit_stop is not None:
            if hit_stop < 0:
                report.cell(t.file, t.name, row, t.col("HitStopMs"), key, "HitStopMs",
                            f"不能为负（实际 {hit_stop:g}；0 = 不顿帧）")
            else:
                report.ok()

        shake = as_float(report, t, row, "ShakeIntensity", key,
                         t.cell(cells, "ShakeIntensity"), required=True)
        if shake is not None:
            if not (0.0 <= shake <= 1.0):
                report.cell(t.file, t.name, row, t.col("ShakeIntensity"), key,
                            "ShakeIntensity",
                            f"必须在 0..1（实际 {shake:g}；0 = 不震屏）")
            else:
                report.ok()

        as_string(report, t, row, "Note", key, t.cell(cells, "Note"))
    return set(seen)


def validate_weapons(report: Report, t: Table, obj_tags: "dict[str, list[str]]",
                     tags: "dict[str, int]",
                     effect_ids: "set[str] | None" = None) -> "set[str]":
    seen: "dict[str, int]" = {}
    ids: "set[str]" = set()
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if key in seen:
            report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                        f"Id 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row
        ids.add(key)

        obj = as_ref(report, t, row, "ObjectId", key, t.cell(cells, "ObjectId"),
                     obj_tags, "Objects", required=True)
        if obj and obj in obj_tags and "tag.weapon" not in obj_tags[obj]:
            report.cell(t.file, t.name, row, t.col("ObjectId"), key, "ObjectId",
                        f"Objects「{obj}」的 Tags 不含 tag.weapon（实际 {obj_tags[obj]}）")

        as_enum(report, t, row, "Trigger", key, t.cell(cells, "Trigger"), "WeaponTrigger")
        delivery = as_enum(report, t, row, "Delivery", key, t.cell(cells, "Delivery"), "WeaponDelivery")
        weapon_floats = {}
        for f in ("FireInterval", "BaseDamage", "ProjectileSpeed", "Range", "SpreadDeg",
                  "Count", "Pierce", "Bounce", "Knockback", "Recoil", "HitRadius",
                  "Lifetime", "ChargeTime", "WindupTime", "ActiveTime", "RecoveryTime"):
            value = as_float(report, t, row, f, key, t.cell(cells, f), required=True)
            check_float_range(report, t, row, f, key, value)
            weapon_floats[f] = value
        as_enum(report, t, row, "Aim", key, t.cell(cells, "Aim"), "WeaponAimKind")

        # ★ attack-timeline：近战必须有判定窗口（前摇结束后要有判定窗口产出命中）。
        active_value = weapon_floats.get("ActiveTime")
        if delivery == "Melee" and active_value is not None and active_value <= 0:
            report.cell(t.file, t.name, row, t.col("ActiveTime"), key, "ActiveTime",
                        "Delivery=Melee 时判定窗口必须 > 0（前摇结束后要有判定窗口产出命中）")

        pref = as_ref(report, t, row, "ProjectileRef", key, t.cell(cells, "ProjectileRef"), obj_tags,
                      "Objects")
        if delivery == "Projectile" and not pref:
            report.cell(t.file, t.name, row, t.col("ProjectileRef"), key, "ProjectileRef",
                        "Delivery=Projectile 时必须填 ProjectileRef（否则打出去的是空子弹）")
        if pref and pref in obj_tags and "tag.projectile" not in obj_tags[pref]:
            report.cell(t.file, t.name, row, t.col("ProjectileRef"), key, "ProjectileRef",
                        f"Objects「{pref}」的 Tags 不含 tag.projectile（实际 {obj_tags[pref]}）")

        as_ref(report, t, row, "ActorRef", key, t.cell(cells, "ActorRef"), obj_tags, "Objects")
        as_ref(report, t, row, "EffectRef", key, t.cell(cells, "EffectRef"), obj_tags, "Objects")

        # ★ T48：ImpactEffect → Effects.Id 外键闭合（空 = 这把武器没有命中特效）。
        impact = as_string(report, t, row, "ImpactEffect", key, t.cell(cells, "ImpactEffect"))
        if impact and effect_ids is not None and impact not in effect_ids:
            hint = _suggest(impact, effect_ids)
            report.cell(t.file, t.name, row, t.col("ImpactEffect"), key, "ImpactEffect",
                        f"引用的命中特效「{impact}」在 Effects.Id 里不存在"
                        + (f"（是否想写 {hint}?）" if hint else ""))

        as_enum(report, t, row, "DamageType", key, t.cell(cells, "DamageType"), "DamageType")
        as_enum(report, t, row, "TeamLayer", key, t.cell(cells, "TeamLayer"), "TeamId")
        as_bool(report, t, row, "InheritWeaponStats", key, t.cell(cells, "InheritWeaponStats"))

        cdl = as_int(report, t, row, "ChainDepthLimit", key, t.cell(cells, "ChainDepthLimit"),
                     required=True)
        if cdl is not None:
            if cdl < 1:
                report.cell(t.file, t.name, row, t.col("ChainDepthLimit"), key, "ChainDepthLimit",
                            f"必须 >= 1（实际 {cdl}）")
            else:
                report.ok()
        shrink = as_float(report, t, row, "ChainShrink", key, t.cell(cells, "ChainShrink"))
        if shrink is not None:
            if not (0.0 <= shrink <= 1.0):
                report.cell(t.file, t.name, row, t.col("ChainShrink"), key, "ChainShrink",
                            f"必须在 0..1（每深一层乘一次，实际 {shrink}）")
            else:
                report.ok()

        check_recipe(report, t, row, key, "Recipe", t.cell(cells, "Recipe"), tags)
        as_string(report, t, row, "Note", key, t.cell(cells, "Note"))
    return ids


def validate_projectiles(report: Report, t: Table, obj_tags: "dict[str, list[str]]",
                         tags: "dict[str, int]") -> "set[str]":
    seen: "dict[str, int]" = {}
    ids: "set[str]" = set()
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if key in seen:
            report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                        f"Id 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row
        ids.add(key)

        obj = as_ref(report, t, row, "ObjectId", key, t.cell(cells, "ObjectId"),
                     obj_tags, "Objects", required=True)
        if obj and obj in obj_tags and "tag.projectile" not in obj_tags[obj]:
            report.cell(t.file, t.name, row, t.col("ObjectId"), key, "ObjectId",
                        f"Objects「{obj}」的 Tags 不含 tag.projectile（实际 {obj_tags[obj]}）")

        as_enum(report, t, row, "Motion", key, t.cell(cells, "Motion"), "ProjectileMotion")
        as_enum(report, t, row, "HitPolicy", key, t.cell(cells, "HitPolicy"),
                "ProjectileHitPolicy")
        as_enum(report, t, row, "OnExpire", key, t.cell(cells, "OnExpire"), "ProjectileDeath")

        for f in ("Speed", "Radius", "Lifetime", "Damage", "Pierce", "Bounce",
                  "Gravity", "HomingTurn"):
            value = as_float(report, t, row, f, key, t.cell(cells, f), required=True)
            check_float_range(report, t, row, f, key, value)

        for f in ("OnHitProjectile", "OnHitActor", "OnExpireProjectile", "OnExpireActor"):
            as_ref(report, t, row, f, key, t.cell(cells, f), obj_tags, "Objects")

        mcd = as_int(report, t, row, "MaxChainDepth", key, t.cell(cells, "MaxChainDepth"),
                     required=True)
        if mcd is not None:
            if mcd < 1:
                report.cell(t.file, t.name, row, t.col("MaxChainDepth"), key, "MaxChainDepth",
                            f"必须 >= 1（实际 {mcd}）")
            else:
                report.ok()

        check_recipe(report, t, row, key, "Recipe", t.cell(cells, "Recipe"), tags)
        as_string(report, t, row, "Note", key, t.cell(cells, "Note"))
    return ids


def validate_statpacks(report: Report, t: Table, packs: "dict[str, dict[str, set[str]]]") -> None:
    """StatPacks：StatId 白名单 / Layer 合法 / (PackId, Layer, StatId) 唯一 / **一个 PackId 只能占一层**。

    顺带把结果填进 packs = {PackId: {Layer: {StatId}}}，供外键与能力位检查复用。

    ★ 为什么强制「一个 PackId 只能占一层」：
    运行时的 `StatPackageRepository.Register` 以 **PackId 为唯一键**（`Dictionary<string,
    StatPackageLayer>`），一个 PackId 只能存一层。若表里同一个 PackId 同时出现 Base 与 Growth
    两行，建模会得到两个 `StatPackageLayer`（同 id、不同 layer），注册时直接抛
    「数值包 id 重复」。也就是说这是**数据表达不了的形状**，必须在建表期拦下，
    而不是等到运行期崩在装配阶段（那时离「改了哪行 Excel」已经很远）。

    真要做「同名包分层」，那是数据模型变更：键改成 (PackId, Layer)，同时 `Compose` /
    `Find` / `GetLayerValue` 三个入口一并改。在那之前，**不同层请用不同的 PackId**
    （例如 `hero_base` / `hero_growth`），这也是现有 31 个包的写法。
    """
    seen: "dict[tuple[str, str, str], int]" = {}
    # PackId -> 首次出现的 (Layer, 行号)；用来抓「同 id 跨层」
    layer_of_pack: "dict[str, tuple[str, int]]" = {}
    for row, cells in t.rows:
        pid = _s(cells[0])
        if not pid:
            report.cell(t.file, t.name, row, 1, "", "PackId", "必填，不能为空")
            continue
        as_id(report, t, row, "PackId", pid)

        layer = as_enum(report, t, row, "Layer", pid, t.cell(cells, "Layer"), "StatLayer")

        stat = _s(t.cell(cells, "StatId"))
        if not stat:
            report.cell(t.file, t.name, row, t.col("StatId"), pid, "StatId", "必填，不能为空")
        elif stat not in STAT_IDS:
            hint = _suggest(stat, STAT_IDS)
            report.cell(t.file, t.name, row, t.col("StatId"), pid, "StatId",
                        f"「{stat}」不是已知 StatId（新增属性必须先加进 scripts/core/StatId.cs "
                        f"与本校验器的 STAT_ID_VALUES）" + (f"（是否想写 {hint}?）" if hint else ""))
        else:
            # ★ 2026-11-12（t11）：这里补一句 report.ok()。
            #   原来自始至终没有这一行 —— 也就是说：「StatId 在词表里」这个成功**从来没被计数过**。
            #   这一列的表头写着 `enum:StatId`，却既不在 ENUMS 里、成功也不算一项检查，
            #   grep 表头会以为「有枚举校验」，实际只有失败路径存在。同一个形态的第二个实例。
            report.ok()

        value = as_float(report, t, row, "Value", pid, t.cell(cells, "Value"), required=True)
        if value is not None:
            report.ok()
            # ★ T129：倍率型属性写 0 只在 **Base 层** 是错误。
            #   Base 是绝对值层，Mul 的中性值是 1.0，写 0 会让结果恒为 0；
            #   差量层（Growth/Equipment/Buff/Temporary）按层相加，Mul 的 0 才是中性值
            #   —— 给差量层补 1.0 会叠成 2×（Base 的 1.0 + 差量的 1.0）。
            base_layer = layer or _s(t.cell(cells, "Layer"))
            if base_layer == "Base" and (stat.endswith("Mul") or "CritMultiplier" in stat) and value == 0:
                report.cell(t.file, t.name, row, t.col("Value"), pid, "Value",
                            f"Base 层的倍率型属性 {stat} 写成 0 会让结果恒为 0（「无加成」应写 1）")

        k = (pid, layer or _s(t.cell(cells, "Layer")), stat)
        if k in seen:
            report.cell(t.file, t.name, row, t.col("StatId"), pid, "StatId",
                        f"同一 (PackId={k[0]}, Layer={k[1]}, StatId={k[2]}) 重复"
                        f"（第 {seen[k]} 行已出现）")
        else:
            seen[k] = row

        # ★ 一个 PackId 只能占一层（见函数 docstring 的「数据表达不了的形状」说明）
        raw_layer = layer or _s(t.cell(cells, "Layer"))
        if raw_layer:
            first = layer_of_pack.get(pid)
            if first is None:
                layer_of_pack[pid] = (raw_layer, row)
            elif first[0] != raw_layer:
                report.cell(t.file, t.name, row, t.col("Layer"), pid, "Layer",
                            f"PackId「{pid}」已作为 {first[0]} 层出现在第 {first[1]} 行，"
                            f"此处又写成 {raw_layer} 层 —— 同一 PackId 不能跨层"
                            f"（运行期仓库以 PackId 为唯一键，注册时会报「数值包 id 重复」）。"
                            f"请拆成两个 PackId，如「{pid}_base」与「{pid}_{raw_layer.lower()}」")
            else:
                report.ok()

        if layer and stat in STAT_IDS:
            packs.setdefault(pid, {}).setdefault(layer, set()).add(stat)


def check_statpack_surface(report: Report, t: Table) -> None:
    """★ T129：角色/怪物数值包是**通用固定项** —— 每个 (PackId, Layer) 的 StatId 集合
    必须等于 StatId 全集（scripts/core/StatId.cs 的正整数成员，按数值升序）。

    【为什么】缺行在运行期被 `StatPackageRepository.Compose` 读成 0；对倍率属性（*Mul）
    0 会把结果恒乘成 0，对加算属性 0 虽等价于「无加成」，但「没配」与「配成 0」从此无法
    区分（红线 15）。固定面的意义就是让每个包对每个属性都有一个**显式**取值。

    【只查 characters.xlsx】combat.xlsx 的 StatPacks 是武器/子弹的数值包，它们的固定面
    由 Weapons/Projectiles 的列表达，不走这条规则。

    【一个包报一条】缺 20 个属性时报 20 条会淹没有效信息；这里点名前 5 个 + 总缺数。
    """
    # 固定面与 tools/data_pipeline/complete_statpacks.py 必须是同一个定义：
    #   排除 None / Reserved*（Reserved900 是号段占位，不是可配置属性）。
    ordered = [name for name, _ in sorted(STAT_ID_VALUES.items(), key=lambda kv: kv[1])
               if not name.startswith("Reserved")]
    groups: "dict[tuple[str, str], set[str]]" = {}
    first_row: "dict[tuple[str, str], int]" = {}
    for row, cells in t.rows:
        pid = _s(cells[0])
        layer = _s(t.cell(cells, "Layer"))
        if not pid or not layer:
            continue  # 必填缺失已由 validate_statpacks 报过，不重复刷屏
        key = (pid, layer)
        first_row.setdefault(key, row)
        groups.setdefault(key, set())
        stat = _s(t.cell(cells, "StatId"))
        if stat:
            groups[key].add(stat)

    for key in sorted(groups):
        pid, layer = key
        missing = [name for name in ordered if name not in groups[key]]
        if not missing:
            report.ok()
            continue
        head = "、".join(missing[:5])
        more = "" if len(missing) <= 5 else f" …（共 {len(missing)} 项）"
        report.cell(t.file, t.name, first_row[key], t.col("StatId"), pid, "StatId",
                    f"数值包「{pid}」（{layer} 层）的固定面不完整：缺 {len(missing)} 个属性"
                    f"（{head}{more}）。角色/怪物数值包必须是 StatId 全集的固定项："
                    f"缺的项运行期读成 0，倍率属性（*Mul）会被恒乘成 0，"
                    f"其余属性则「没配」与「配成 0」不可区分（红线 15）。"
                    f"请用 tools/data_pipeline/complete_statpacks.py 补齐")


# ★ 2026-11-11（t5 怪物受击构型）：受击反馈「成组三件套」。
#
# 为什么必须在建表期卡「要么都有、要么都没有」：
# 运行期 `ActorAssemblySystem` 对这三个字段一律 `stats.Get(...)` 无兜底地读，
# 而 `IReadOnlyStatView.Get` 对**未配置的属性返回 0**。偏偏 0 在这三个字段上都是**合法取值**：
#   · HurtInvulnTime = 0    → 受击后不无敌（连击型玩法会用到）
#   · HitFlashDuration = 0  → 这只怪不闪白
#   · KnockbackResist = 0   → 完整承受击退（一打就飞）
# 于是「没配」与「配成 0」在运行期**完全同义**（红线 15）。游戏里的表现不是报错，而是
# 「闪白从来没有出现过」「击退从来没有生效过」——本项目实测就是这么躺了两轮没人发现。
# 校验器是唯一能在"改了哪行 Excel"还近的时候把这件事说清楚的地方。
HURT_FEEDBACK_GROUP = ("HurtInvulnTime", "HitFlashDuration", "KnockbackResist")

# ★ 2026-11-12（t12）：冲刺数值成组存在。
# 病历：`characters.xlsx/StatPacks` 里这两行**一行都没有**（`player_base` 尤其典型），
# 而 `SkillLoads` 有 7 行 `Kind=dash`。运行期 `DashSkill.StatOf` 读不到时返回 0f，于是
# `CanCast` 的 `DurationOf(ctx) <= 0f` 恒成立 —— 按 Shift 永远冲不起来，
# 不报错、不写日志、HUD 无提示，只进 `SkillCastSystem` 的 `skipped`。
# 和上面那组是同一个病：**「未配置」与「合法值 0」共用同一个返回值**（红线 15）。
# 差别在于这里连"有列没人读"都不是 —— 是"表里根本没有这两行"。
DASH_STAT_GROUP = ("DashSpeedMul", "DashDuration")

# ★ 2026-11-30（T48）：角色 Base 数值包的「三抗 + 尸体延迟」四件套。
# 病历与上面两组同形：伤害管线按 DamageType 读 Resist*，致死时读 CorpseDelay，
# 读不到时 `IReadOnlyStatView.Get` 一律回退 0 —— 而 0 在抗性上是合法值（无抗性）、
# 在 CorpseDelay 上也是合法值（不自动回收），于是「没配」与「配成 0」不可区分（红线 15）。
RESIST_STATS = ("ResistKinetic", "ResistEnergy", "ResistFire")
BASE_RESIST_GROUP = RESIST_STATS + ("CorpseDelay",)

# Effects 行指向的物体必须具备的能力位。C# 侧 `ObjectCapability.EffectBurst` 由
# Tags 里 Group=Effect 的标签落子；这里用与 `ContentBinder.CapabilityFromGroupName`
# 相同的「组 → 能力位」口径解析，不另外维护一份 tag 名单（那是第二处漂移源）。
EFFECT_CAPABILITY = "EffectBurst"
_EFFECT_TAG_GROUP = "Effect"


def validate_hurt_feedback_group(report: Report, t: Table, packs: "dict[str, dict[str, set[str]]]") -> None:
    """受击反馈三件套成组存在性检查（任意一层出现其一，就必须三件齐全）。

    只看**有 HurtInvulnTime 的包**作为触发器：这三个字段里只有它是搬迁前就有的，
    历史包天然带上它；另外两个是 t5 新增的。要求"有旧的就必须有新的"，
    才能保证老包不会因为"忘了补新列"而静默退化成 0。

    行号取该包第一次出现 HurtInvulnTime 的那一行，方便直接跳到表里改。
    """
    first_row: "dict[str, int]" = {}
    for row, cells in t.rows:
        pid = _s(cells[0])
        if pid and _s(t.cell(cells, "StatId")) == "HurtInvulnTime":
            first_row.setdefault(pid, row)

    for pid, row in first_row.items():
        present = set()
        for stats in packs.get(pid, {}).values():
            present |= stats
        missing = [s for s in HURT_FEEDBACK_GROUP if s not in present]
        if missing:
            report.cell(t.file, t.name, row, t.col("StatId"), pid, "StatId",
                        f"数值包「{pid}」配了 HurtInvulnTime，却缺少 {('、'.join(missing))} —— "
                        f"受击反馈三件套（{'、'.join(HURT_FEEDBACK_GROUP)}）必须成组存在。"
                        f"缺的那个在运行期会被读成 0，而 0 在这三个字段上都是合法取值，"
                        f"于是「没配」与「配成 0」不可区分（红线 15），表现是"
                        f"「闪白/击退从未生效」且不报任何错")
        else:
            report.ok()


def validate_dash_kit_stats(report: Report, sl_t: Table,
                            char_t: Table, chsp_t: Table,
                            char_packs: "dict[str, dict[str, set[str]]]") -> None:
    """★ 冲刺数值成组存在性（t12）：任一 `SkillLoads` 行 `Kind=dash` ⇒
    该技能包的**所有使用者**的数值包都必须同时具备 DashSpeedMul 与 DashDuration 且 > 0。

    【病历】`characters.xlsx/StatPacks` 里 `DashSpeedMul` / `DashDuration` **一行都没有**，
    而 `SkillLoads` 有 7 行 `Kind=dash`。运行期 `DashSkill.DurationOf` 读不到 → `StatOf` 返回 0f
    → `CanCast` 里 `DurationOf(ctx) <= 0f` 恒成立 → **按 Shift 永远冲不起来**，
    不抛异常、不写日志、HUD 也没提示，只进 `SkillCastSystem` 的 `skipped`。
    四道门（build / test / guard / validator）当时**全绿**，因为没有任何一道门问过
    「这个技能包说自己是 dash，它真的冲得起来吗」。

    【为什么判据是「Kind=dash」而不是「备注里写了冲锋」】备注是给人看的，不能当契约：
    `ogre_kit.Signature` 的备注写着「冲锋（精英独有）」，但它的 Kind 是 `data`（占位、不产出），
    表和代码在「不做」这件事上是一致的 —— 那属于**有意不实现**，不该被拦。
    「暂缺」与「永远不做」的分界只能由 Kind 这一列表达，这正是要求 B 的落点。

    【为什么看「所有使用者」而不是只看技能包本身】数值在**角色行**上（`Characters.BasePackage`），
    技能包本身不带数值。同一个技能包被多个角色引用时，任意一个缺数值都会静默失效，
    所以按 `SkillLoadout` 反查 `Characters` 里的全部引用者逐个检查。

    【行号指向哪】错误报在**数值包**那一行（不是 SkillLoads 行）：要改的地方是 StatPacks。
    包一行都没有时（本次病历的形态），退回报在 `characters.xlsx/Characters` 里
    该角色那一行的 `BasePackage` 列上 —— 那里才是「应填而未填」的位置。
    """
    dash_kits = {_s(cells[0]) for row, cells in sl_t.rows
                 if _s(t_cell(sl_t, cells, "Kind")) == "dash" and _s(cells[0])}
    if not dash_kits:
        return

    # ── ① 谁在用这些技能包：`Characters` 是角色定义表（BasePackage + SkillLoadout 同在一行），
    #    **表侧反查**，不靠"SkillLoads 有这行就算有人在用"这种假设。
    #    ⚠ 刻意**不**拿 `VariantAssembly` 当使用者：它是 5 行的**测试人物变体清单**，
    #    只覆盖 test_hero 系列；把它当全集会得出「player_kit / chosen_kit 没有使用者」的
    #    假结论（实测过，就是这条把检查器写错了两次）。谁真的用这个包，只有 Characters 说了算。
    users: "dict[str, list[tuple[int, str, str]]]" = {}
    for row, cells in char_t.rows:
        cid = _s(cells[0])
        loadout = _s(t_cell(char_t, cells, "SkillLoadout"))
        if not cid or loadout not in dash_kits:
            continue
        users.setdefault(loadout, []).append(
            (row, cid, _s(t_cell(char_t, cells, "BasePackage"))))

    # ── ② 表侧一个使用者都查不到 ⇒ 这条 Kind=dash 是死的，必须报 ──
    for kit in sorted(dash_kits):
        if not users.get(kit):
            report.cell(sl_t.file, sl_t.name, _row_of_loadout(sl_t, kit),
                        sl_t.col("Kind"), kit, "Kind",
                        f"技能包「{kit}」声明了 `dash`，但 `characters.xlsx/Characters` 里"
                        f"**没有任何角色的 SkillLoadout 指向它** —— 这条技能永远不会被装配，"
                        f"冲刺数值也就无从校验。要么给某个角色接上它，要么删掉这一行")

    # ── ③ 逐个使用者检查成组性 + 正值（同一个包被多个角色引用时只报一次，不刷屏）──
    seen_pack: "set[str]" = set()
    for kit in sorted(users):
        for row, cid, base in users[kit]:
            if not base:
                report.cell(char_t.file, char_t.name, row, char_t.col("BasePackage"),
                            cid, "BasePackage",
                            f"角色「{cid}」的技能包「{kit}」有 `Kind=dash` 的行，"
                            f"但这一行**没有配 BasePackage** —— 冲刺的时长/倍率读的是数值包，"
                            f"没有数值包 ⇒ 读成 0 ⇒ 永远冲不起来（红线 15）")
                continue
            if base in seen_pack:
                continue
            seen_pack.add(base)

            present: "set[str]" = set()
            for stats in char_packs.get(base, {}).values():
                present |= stats

            missing = [s for s in DASH_STAT_GROUP if s not in present]
            if missing:
                # 包一行都没有 ⇒ 报在角色行（应填而未填的位置）；有行但缺一个 ⇒ 报在包的行上。
                prow = _first_row_of_pack(chsp_t, base)
                if prow is None:
                    report.cell(char_t.file, char_t.name, row, char_t.col("BasePackage"),
                                cid, "BasePackage",
                                f"角色「{cid}」的技能包「{kit}」有 `Kind=dash` 的行，"
                                f"但数值包「{base}」里**没有** {('、'.join(missing))} —— "
                                f"冲刺时长读成 0，`DashSkill.CanCast` 恒返回 false，"
                                f"按 Shift 永远没反应且不报任何错（红线 15）。"
                                f"请在 characters.xlsx/StatPacks 给「{base}」补 "
                                f"{('、'.join(f'{s} > 0' for s in missing))}")
                else:
                    report.cell(chsp_t.file, chsp_t.name, prow, chsp_t.col("StatId"),
                                base, "StatId",
                                f"数值包「{base}」缺少 {('、'.join(missing))}，"
                                f"而角色「{cid}」的技能包「{kit}」声明了 `Kind=dash` —— "
                                f"冲刺时长读成 0 ⇒ `DashSkill.CanCast` 恒 false ⇒ 永远冲不起来"
                                f"（红线 15）。冲刺数值必须成组存在："
                                f"{('、'.join(DASH_STAT_GROUP))}")
                continue

            # 有行还不够：<= 0 同样是「不能冲」，而 0 是这对字段的合法取值区间外、
            # 又恰是「未配置」的回退值 —— 必须显式拦下（红线 15）。
            bad = []
            for stat in DASH_STAT_GROUP:
                v = _pack_value(chsp_t, base, stat)
                if v is not None and v <= 0:
                    bad.append(f"{stat}={v:g}")
            if bad:
                report.cell(chsp_t.file, chsp_t.name, _row_of_pack_stat(chsp_t, base, bad[0].split("=")[0]),
                            chsp_t.col("Value"), base, "Value",
                            f"数值包「{base}」的冲刺数值必须 > 0，实际 {('、'.join(bad))} —— "
                            f"0 / 负值会让 `DashSkill.CanCast` 恒 false（永远冲不起来），"
                            f"而「没配」也回退成 0，两者不可区分（红线 15）")
            else:
                report.ok()


def _pack_table(pack_id: str, chsp_t: Table, csp_t: Table) -> "Table | None":
    """数值包落在哪张 StatPacks 表里（characters.xlsx 优先，再查 combat.xlsx）。"""
    if _first_row_of_pack(chsp_t, pack_id) is not None:
        return chsp_t
    if _first_row_of_pack(csp_t, pack_id) is not None:
        return csp_t
    return None


def validate_character_base_resist_group(report: Report, char_t: Table,
                                         chsp_t: Table, csp_t: Table,
                                         char_packs: "dict[str, dict[str, set[str]]]",
                                         combat_packs: "dict[str, dict[str, set[str]]]") -> None:
    """★ 角色 Base 数值包的「三抗 + 尸体延迟」四件套成组存在（T48）。

    【病历】伤害管线按 `DamageType` 读 `ResistKinetic/ResistEnergy/ResistFire`，
    致死时读 `CorpseDelay`。`IReadOnlyStatView.Get` 对未配置属性返回 0，而 0 在这四项上
    都是**合法取值**（无抗性 / 不自动回收）——「没配」与「配成 0」在运行期完全同义（红线 15）。
    表现是「火抗从来没生效」「尸体永远不回收」且不报任何错。

    【判据】只看 `Characters.BasePackage` 引用到的包（谁真的被当角色装配，谁就必须有）：
      · 四行必须同时存在，缺哪个就在错误里点名哪个；
      · `Resist*` ∈ [-1, 1]（负值 = 易伤）；`CorpseDelay >= 0`；
      · 包可能落在 characters.xlsx 或 combat.xlsx 的 StatPacks 里，两张表合起来查。

    【行号指向哪】包存在时报在**数值包那一行**（要改的是 StatPacks）；包整个不存在时
    由 `validate_characters` 报过，这里不重复刷屏。
    """
    # 同一个 BasePackage 被多个角色引用时只查一次
    users: "dict[str, tuple[int, str]]" = {}
    for row, cells in char_t.rows:
        cid = _s(cells[0])
        base = _s(t_cell(char_t, cells, "BasePackage"))
        if cid and base and base not in users:
            users[base] = (row, cid)

    for pid in sorted(users):
        _row, cid = users[pid]
        if pid not in char_packs and pid not in combat_packs:
            continue  # 包不存在 → validate_characters 已报「Base 层缺失」

        present: "set[str]" = set()
        for src in (char_packs, combat_packs):
            for stats in src.get(pid, {}).values():
                present |= stats

        table = _pack_table(pid, chsp_t, csp_t)
        if table is None:
            continue  # 集合与表不一致（理论上不会发生），不在这里制造假错

        missing = [s for s in BASE_RESIST_GROUP if s not in present]
        if missing:
            report.cell(table.file, table.name, _first_row_of_pack(table, pid) or 1,
                        table.col("StatId"), pid, "StatId",
                        f"数值包「{pid}」（角色「{cid}」的 Base 包）缺少 "
                        f"{'、'.join(missing)} —— 三抗 + 尸体延迟必须成组存在"
                        f"（{'、'.join(BASE_RESIST_GROUP)}）；缺的项运行期读成 0，"
                        f"而 0 在这四项上都是合法值，「没配」与「配成 0」不可区分（红线 15）")
            continue

        bad = False
        for stat in BASE_RESIST_GROUP:
            v = _pack_value(table, pid, stat)
            if v is None:
                continue  # 非数值已由 validate_statpacks 报过
            prow = _row_of_pack_stat(table, pid, stat)
            if stat in RESIST_STATS:
                if not (-1.0 <= v <= 1.0):
                    report.cell(table.file, table.name, prow, table.col("Value"), pid, "Value",
                                f"数值包「{pid}」的 {stat}={v:g} 越界：抗性必须在 -1..1"
                                f"（0 = 无抗性，1 = 免疫，负值 = 易伤）")
                    bad = True
            elif v < 0:
                report.cell(table.file, table.name, prow, table.col("Value"), pid, "Value",
                            f"数值包「{pid}」的 {stat}={v:g} 不能为负（0 = 不自动回收）")
                bad = True
        if not bad:
            report.ok()


def _row_of_loadout(t: Table, loadout_id: str) -> int:
    """`SkillLoads` 里某技能包第一行的行号（用于把错误指到 Kind 那一行）。"""
    for row, cells in t.rows:
        if _s(cells[0]) == loadout_id:
            return row
    return 1


def _row_of_pack_stat(t: Table, pack_id: str, stat: str) -> int:
    """数值包里 `(包, 属性)` 那一行的行号；找不到退回该包第一行。"""
    for row, cells in t.rows:
        if _s(cells[0]) == pack_id and _s(t.cell(cells, "StatId")) == stat:
            return row
    return _first_row_of_pack(t, pack_id) or 1


def _first_row_of_pack(t: Table, pack_id: str) -> "int | None":
    """数值包里该包第一次出现的行号；整个包不存在返回 None。"""
    for row, cells in t.rows:
        if _s(cells[0]) == pack_id:
            return row
    return None


def _pack_value(t: Table, pack_id: str, stat: str) -> "float | None":
    """读「某包某属性」的数值原值（含层信息不参与判断：任意一层给了正值即可）。

    为什么取「最后一层的值」：运行期 `Compose` 对 Base 层取绝对值、其余层取差量；
    这里只想回答「这个字段配了没有 / 是不是 0」，取到第一个非空原值就够。
    """
    for row, cells in t.rows:
        if _s(cells[0]) == pack_id and _s(t.cell(cells, "StatId")) == stat:
            v = _as_plain_float(t.cell(cells, "Value"))
            if v is not None:
                return v
    return None


def validate_camera_packs(report: Report, t: Table) -> None:
    """CameraPacks：Id 唯一 / FollowRatePerSecond > 0 / LookAheadRatio >= 0 / LookAheadMaxMeters >= 0。

    ★ 为什么 FollowRatePerSecond 一定要 > 0：
    代码里 `TopDownCameraRig.Convergence` 用 `1 - exp(-rate * dt)` 计算每帧推进比例。
    rate = 0 时该式恒为 0 —— 相机永远停在原地不跟随，而**不会报任何错**（画面只是不动）。
    这正是本项目反复踩到的「静默失效」类型，必须在建表期拦下。

    ★ 为什么这里卡 <= 0 而不是卡 0..1：
    旧表头写「0~1，越大越跟手」，诱导策划填 0.14。但代码一直把它当**每秒速率**用，
    填 0.14 等于「每秒只收敛 13%」——开局几乎不动，看起来像相机坏了。
    照 0..1 去校验等于把这个 bug 固化下来，所以这里改按物理量纲校验。
    """
    seen: "dict[str, int]" = {}
    for row, cells in t.rows:
        pid = _s(cells[0])
        if not pid:
            report.cell(t.file, t.name, row, 1, "", "Id", "必填，不能为空")
            continue
        as_id(report, t, row, "Id", pid)

        if pid in seen:
            report.cell(t.file, t.name, row, t.col("Id"), pid, "Id",
                        f"镜头包 id 重复（首次出现在第 {seen[pid]} 行）")
        else:
            seen[pid] = row

        rate = as_float(report, t, row, "FollowRatePerSecond", pid,
                        t.cell(cells, "FollowRatePerSecond"))
        if rate is None or rate <= 0:
            raw = t.cell(cells, "FollowRatePerSecond")
            hint = ""
            if rate is not None and 0 < rate < 1:
                hint = ("；这个值看起来像「每帧 lerp 系数」——本列是**每秒**收敛速率，"
                        "填 0.14 会让相机几乎不跟随。镜头手感典型值在 7~14 之间")
            report.cell(t.file, t.name, row, t.col("FollowRatePerSecond"), pid,
                        "FollowRatePerSecond", f"必须 > 0（当前 {raw!r}）" + hint)
        else:
            report.ok()

        ratio = as_float(report, t, row, "LookAheadRatio", pid,
                         t.cell(cells, "LookAheadRatio"))
        if ratio is None or ratio < 0:
            report.cell(t.file, t.name, row, t.col("LookAheadRatio"), pid,
                        "LookAheadRatio",
                        f"必须 >= 0（0 = 不偏移；负值会让镜头往瞄准反方向跑，当前 {t.cell(cells, 'LookAheadRatio')!r}）")
        else:
            report.ok()

        maxm = as_float(report, t, row, "LookAheadMaxMeters", pid,
                        t.cell(cells, "LookAheadMaxMeters"))
        if maxm is None or maxm < 0:
            report.cell(t.file, t.name, row, t.col("LookAheadMaxMeters"), pid,
                        "LookAheadMaxMeters",
                        f"必须 >= 0（0 = 不封顶；当前 {t.cell(cells, 'LookAheadMaxMeters')!r}）")
        else:
            report.ok()


def validate_characters(report: Report, t: Table, packs: "dict[str, dict[str, set[str]]]",
                        loadouts: "dict[str, set[str]]") -> None:
    """characters.xlsx 的 Characters 表（向后兼容）。"""
    seen: "dict[str, int]" = {}
    for row, cells in t.rows:
        key = _s(cells[0])
        as_id(report, t, row, "Id", key)
        if key in seen:
            report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                        f"Id 重复（第 {seen[key]} 行已出现）")
        else:
            seen[key] = row

        as_string(report, t, row, "DisplayKey", key, t.cell(cells, "DisplayKey"), required=True)
        as_enum(report, t, row, "Kind", key, t.cell(cells, "Kind"), "ActorKind")
        as_enum(report, t, row, "DefaultTeam", key, t.cell(cells, "DefaultTeam"), "TeamId")
        as_enum(report, t, row, "Control", key, t.cell(cells, "Control"), "ControlScheme")

        base = _s(t.cell(cells, "BasePackage"))
        if not base:
            report.cell(t.file, t.name, row, t.col("BasePackage"), key, "BasePackage",
                        "必填，指向 StatPacks 的 Base 层（缺 Base 包 = 装配时被跳过）")
        elif base not in packs or "Base" not in packs[base]:
            report.cell(t.file, t.name, row, t.col("BasePackage"), key, "BasePackage",
                        f"StatPacks 里没有「{base}」的 Base 层")
        else:
            report.ok()

        for f, layer in (("GrowthPackage", "Growth"), ("EquipmentPackage", "Equipment")):
            v = _s(t.cell(cells, f))
            if not v:
                continue
            if v not in packs or layer not in packs[v]:
                report.cell(t.file, t.name, row, t.col(f), key, f,
                            f"StatPacks 里没有「{v}」的 {layer} 层")
            else:
                report.ok()

        loadout = _s(t.cell(cells, "SkillLoadout"))
        if loadout:
            if loadout not in loadouts:
                report.cell(t.file, t.name, row, t.col("SkillLoadout"), key, "SkillLoadout",
                            f"SkillLoads 里没有技能包「{loadout}」")
            else:
                report.ok()

        for f in ("HitRadius", "HitHeight"):
            v = as_float(report, t, row, f, key, t.cell(cells, f))
            if v is not None:
                if v < 0:
                    report.cell(t.file, t.name, row, t.col(f), key, f, f"不能为负（实际 {v}）")
                else:
                    report.ok()
        as_int(report, t, row, "VisualSlot", key, t.cell(cells, "VisualSlot"))


def validate_skillloads(report: Report, t: Table, loadouts: "dict[str, set[str]]",
                        weapon_ids: "set[str] | None" = None,
                        projectile_ids: "set[str] | None" = None) -> None:
    seen: "dict[tuple[str, str], int]" = {}
    for row, cells in t.rows:
        lid = _s(cells[0])
        if not lid:
            report.cell(t.file, t.name, row, 1, "", "LoadoutId", "必填，不能为空")
            continue
        as_id(report, t, row, "LoadoutId", lid)
        slot = as_enum(report, t, row, "Slot", lid, t.cell(cells, "Slot"), "SkillSlot")

        # ★ 2026-11-12（t11）：Kind 列**以前从来没被校验过**。
        #
        # 病历：`ENUMS["SkillKind"]` 里只写了 data / fire_projectile，而表里 7 行真的是 `dash`
        # （运行期 `ContentSkillFactory.KindDash` 也真的实现了 dash）。校验器却一路 OK:5380，
        # 因为 `validate_skillloads` 从头到尾没有对这一列调用过一次 `as_enum` ——
        # **白名单登记得对不对根本不影响结果，因为它压根没被读过**。
        # 这是红线 14 的典型形态：「校验器声称自己有白名单，实际那句话没生效」。
        #
        # 为什么必须在建表期查，而不是等运行期：
        # `ContentSkillSet.Build` 把认不出的 Kind 交给 `ISkillFactory`，工厂对未知种类返回
        # `NullSkill`（占住槽位、冷却照走、施放不产出），只把它记进 `skipped` 列表。
        # 也就是说写错一个字母的后果是「这个槽按下去没反应」——不抛异常、控制台干净、最难排查。
        kind = as_enum(report, t, row, "Kind", lid, t.cell(cells, "Kind"), "SkillKind")

        as_int(report, t, row, "SkillId", lid, t.cell(cells, "SkillId"), required=True)
        for f in ("CooldownSeconds", "ManaCost"):
            v = as_float(report, t, row, f, lid, t.cell(cells, f))
            if v is not None:
                if v < 0:
                    report.cell(t.file, t.name, row, t.col(f), lid, f, f"不能为负（实际 {v}）")
                else:
                    report.ok()
        weapon_id = as_string(report, t, row, "WeaponId", lid, t.cell(cells, "WeaponId"))
        proj_id = as_string(report, t, row, "ProjectileId", lid, t.cell(cells, "ProjectileId"))

        # ★ 外键闭合（2026-11-12 补）：SkillLoads.WeaponId 必须指向 characters.xlsx/Weapons.Id。
        #
        # 为什么必须在建表期查，而不是等运行期：这条链是「角色持枪射击构型」的命门 ——
        # 技能包说"我用这把枪"，但 Weapons 表里没有这一行时，运行期查不到武器数值，
        # 表现是**开火没反应 / 伤害为 0**，不报错、不抛异常，控制台干净，最难排查。
        #
        # 真实案例：test_hero_elemental_kit 的 WeaponId='orb_elemental' 指向一行**在 Weapons 表里不存在**
        # 的武器。这个断链在 5377 项检查全绿的版本里存活了很久，因为本函数当时根本没查这一列。
        if weapon_id and weapon_ids is not None:
            as_ref(report, t, row, "WeaponId", lid, weapon_id, weapon_ids,
                   f"{t.file}/Weapons（Id 列）")

        # 同理：ProjectileId 指向 combat.xlsx/Projectiles.Id（子弹外观契约）。
        # 空值 = 非射击技能，允许；非空必须闭合。
        #
        # ★ 故意不查 ProjectileId 的外键：它的语义是「子弹**长什么样**」—— 一个**外观/抛射物定义 id**，
        #   由 FireProjectileSkill 透传给命令门面 `SpawnProjectile(projectileId, …)` 决定外观，
        #   并不是对 combat.xlsx/Projectiles 行的引用（见 CharacterAssemblySpec 的注释：
        #   「曾经 v1 用武器 id 兼作子弹外观 id，两者都是 string 所以编译期毫无报错」）。
        #   实测：proj_pistol_basic / proj_cannon_heavy / proj_spit_slime 等 7 个值在 combat 里都不存在，
        #   而游戏正常开火 —— 说明它确实不是外键。若强行按外键校验会得到 7 条假错误，
        #   把真问题（下面这条 WeaponId 断链）淹没在噪音里。

        if slot:
            k = (lid, slot)
            if k in seen:
                report.cell(t.file, t.name, row, t.col("Slot"), lid, "Slot",
                            f"同一技能包的槽位「{slot}」重复（第 {seen[k]} 行已出现）")
            else:
                seen[k] = row
            loadouts.setdefault(lid, set()).add(slot)


# ════════════════════════════════════════════════════════════════════════════
# 5. 跨表：外键 / 能力位一致 / 引用回环 / 数值包闭合
# ════════════════════════════════════════════════════════════════════════════

def _tag_list(v) -> "list[str]":
    return [s.strip() for s in _s(v).split(",") if s.strip()]


def check_character_weapon_combat_ref(report: Report, w_t: Table,
                                      combat_weapon_ids: "set[str]") -> None:
    """characters.xlsx/Weapons.CombatWeaponId 的外键闭合。

    运行期武器数值的唯一真源是 combat.xlsx/Weapons；本列说明"这张表的武器行指向 combat 的哪一行"。
    非空时必须命中 combat 的 Id —— 查不到就是断链（运行期会抛 ContentException），
    必须在建表期报出来，而不是等到开火时表现为"打了没反应"。
    空值 = 该武器本轮尚无 combat 对应行（允许），但非空的行必须全部闭合。
    """
    for row, cells in w_t.rows:
        key = _s(cells[0])
        if not key:
            continue
        as_ref(report, w_t, row, "CombatWeaponId", key,
               t_cell(w_t, cells, "CombatWeaponId"), combat_weapon_ids, "combat.xlsx/Weapons")


# ★ 2026-11-12：`Weapons.ShotCooldown` 与 `SkillLoads` 左键行 `CooldownSeconds` 必须相等。
#
# 为什么这是**数据语言自己写下来的**约束，而不是我加的新规矩 —— 两张表的表头原文就是：
#   · Weapons.ShotCooldown      → 「秒；必须 == SkillLoads 左键行 CooldownSeconds」
#   · SkillLoads.CooldownSeconds→ 「秒；本行覆盖技能默认冷却；射击技能必须 == 武器行 ShotCooldown」
# 同一份数值被拆到两张表，表头要求它们相等；校验器此前**一条都没查**，于是两边可以各自漂移。
#
# 真实案例（本轮 t10 抓到）：player_kit 的 CooldownSeconds 0.15 vs pistol_basic 的 ShotCooldown
# 原本写的是 0.12 —— 两边不等，5372 项检查照样全绿。
# 运行期症状不是报错，而是**镜像里谁覆盖谁**：`CharacterContentSet.RegisterMonsterKit` 用
# `weapon.ShotCooldown` 建技能行并原地替换槽位，于是 `RegisterLoadout` 里明明写着 0.12 的那一槽
# 被 0.15 静默覆盖，策划改表 → 实际射速不动。这种「改了没反应」最难排查，必须在建表期红。
#
# ★ 本检查的**覆盖边界**（必须说清，否则会被误当成万能）：
#   它只能查「SkillLoads 里有行带非空 WeaponId 引用某武器」的那些武器。`club_goblin` /
#   `bow_goblin` / `maul_ogre` 三行的左键槽在 SkillLoads 里 **WeaponId 是空的**（那些 kit 的
#   Kind 写的是 data），所以**本检查管不到它们**；这三行的冷却对齐靠回归用例
#   `CharacterXlsxParityTests.EveryWeapon_FromXlsx_MatchesBuiltinFieldByField`（表 vs 镜像逐字段）守着。
#   换言之：数值一致性有两条防线，一条是这里的跨表检查，一条是 parity 用例，缺一不可。
#
# 判据（可机读，不硬编码任何行）：
#   对 `SkillLoads` 里**每一行**，若它带非空 `WeaponId`，取 `Weapons` 中该 id 的那一行，
#   比较两边的冷却值；不等即报错，报错文本同时指出**两张表各自的行号与列**。
#   · 只查带 `WeaponId` 的行 —— 这正是表头说的「射击技能」（冲刺/切武器/交互/大招没有武器行）。
#   · `WeaponId` 空 = 不是射击技能，表头那句「射击技能必须 ==」对它不成立，跳过是对的。
#   · 浮点比较用绝对容差 EPS_COOLDOWN，因为 xlsx 存的是 IEEE754 双精度，
#     0.15 这类值读回来可能是 0.15000000000000002；容差 1e-6 远小于任何有意义的射速差异
#     （最快的 0.08 与次快 0.12 相差 0.04，比容差大 4 个数量级）。
EPS_COOLDOWN = 1e-6


def _as_plain_float(v):
    """只做「能读成浮点吗」的判断，**不往 report 里记检查项**（类型错误由各表的类型校验负责）。

    刻意不复用 `as_float`：那个函数每读一个合法值就 `report.ok()` 一次，
    会让「检查项总数」随本函数的实现细节浮动，也会把同一列数两遍。
    """
    if v is None or isinstance(v, bool):
        return None
    if isinstance(v, (int, float)):
        f = float(v)
        return None if (f != f or f in (float("inf"), float("-inf"))) else f
    s = _s(v)
    return float(s) if re.fullmatch(r"[+-]?\d+(?:\.\d+)?", s) else None


def check_weapon_cooldown_matches_skillload(report: Report, w_t: Table,
                                            sl_t: Table) -> None:
    """`Weapons.ShotCooldown` == 引用它的 `SkillLoads` 行的 `CooldownSeconds`。

    两张表的表头各自都写着「必须相等」，这里把它变成一条真正的检查。
    详见上方 ★ 注释里的真实案例。
    """
    weapon_rows = {_s(cells[0]): (row, cells) for row, cells in w_t.rows if _s(cells[0])}

    for row, cells in sl_t.rows:
        lid = _s(cells[0])
        if not lid:
            continue
        weapon_id = _s(t_cell(sl_t, cells, "WeaponId"))
        if not weapon_id:
            continue  # 非射击技能：表头那句约束对它不成立
        if weapon_id not in weapon_rows:
            continue  # 外键问题，validate_skillloads 已经报过，这里不重复报
        w_row, w_cells = weapon_rows[weapon_id]

        skill_cd = _as_plain_float(t_cell(sl_t, cells, "CooldownSeconds"))
        weapon_cd = _as_plain_float(t_cell(w_t, w_cells, "ShotCooldown"))
        if skill_cd is None or weapon_cd is None:
            continue  # 空白/非数值由各自的类型检查负责，这里不抢着报

        if abs(skill_cd - weapon_cd) <= EPS_COOLDOWN:
            report.ok()
            continue

        report.cell(
            sl_t.file, sl_t.name, row, sl_t.col("CooldownSeconds"), lid, "CooldownSeconds",
            f"与武器行不一致：本行 {skill_cd}，而 {w_t.file}/{w_t.name} 第 {w_row} 行"
            f"「{weapon_id}」的 ShotCooldown 是 {weapon_cd}。"
            f"两张表的表头都要求这两个值相等 —— 请把其中一处改成同一个数"
            f"（真源是策划填的技能包冷却，通常改武器行对齐本行）。"
            f"不修的运行期症状：镜像 RegisterMonsterKit/RegisterHeroKit 用武器行冷却建技能行并"
            f"原地替换槽位，实际射速会静默变成 {weapon_cd}，改了本表也不生效。")


def check_object_refs(report: Report, obj_t: Table, weapon_ids: "set[str]",
                      projectile_obj_ids: "set[str]") -> None:
    """Objects 四个引用列的外键校验。

    · Weapon → Weapons.Id
    · Projectile → **Objects.Id**（不是 Projectiles.Id）：物体原型是唯一真源，
      Projectiles 只是叠加在某个 Objects 上的契约；因此这里既查 Objects 存在性，
      也要求该物体确实被某个 Projectiles 行引用（否则填了也拿不到子弹契约）。
    · Actor / Effect → Objects.Id
    """
    for row, cells in obj_t.rows:
        key = _s(cells[0])
        as_ref(report, obj_t, row, "Weapon", key, t_cell(obj_t, cells, "Weapon"),
               weapon_ids, "Weapons")
        proj = as_ref(report, obj_t, row, "Projectile", key, t_cell(obj_t, cells, "Projectile"),
                      obj_t.by_id, "Objects")
        if proj and proj in obj_t.by_id and proj not in projectile_obj_ids:
            report.cell(obj_t.file, obj_t.name, row, obj_t.col("Projectile"), key, "Projectile",
                        f"Objects「{proj}」没有被任何 Projectiles 行引用（没有子弹契约）")
        as_ref(report, obj_t, row, "Actor", key, t_cell(obj_t, cells, "Actor"),
               obj_t.by_id, "Objects")
        as_ref(report, obj_t, row, "Effect", key, t_cell(obj_t, cells, "Effect"),
               obj_t.by_id, "Objects")


def t_cell(t: Table, cells: "list", field: str):
    return t.cell(cells, field)


def check_capabilities(report: Report, obj_t: Table, weapon_obj: "dict[str, int]",
                       projectile_obj: "dict[str, int]") -> None:
    """能力位一致：Objects.Tags 含 tag.weapon ⇔ 被某 Weapons 行引用；tag.projectile 同理；
    含 tag.actor ⇔ StatPacks 的 Base 段非空。"""
    for row, cells in obj_t.rows:
        key = _s(cells[0])
        names = _tag_list(t_cell(obj_t, cells, "Tags"))
        col = obj_t.col("Tags")
        has_w = "tag.weapon" in names
        has_p = "tag.projectile" in names
        has_a = "tag.actor" in names

        kinds = [n for n in ("tag.actor", "tag.weapon", "tag.projectile") if n in names]
        if len(kinds) > 1:
            report.cell(obj_t.file, obj_t.name, row, col, key, "Tags",
                        f"一个物体不能同时命中多个 ObjectKind 标签：{kinds}"
                        f"（运行时按「命中的 ObjectKind → Capability 位」落子，必须唯一）")
        else:
            report.ok()

        if has_w != (key in weapon_obj):
            if has_w:
                report.cell(obj_t.file, obj_t.name, row, col, key, "Tags",
                            f"带 tag.weapon，但 Weapons 表里没有任何一行的 ObjectId = {key}"
                            f"（这个物体拿不到武器契约）")
            else:
                report.cell(obj_t.file, obj_t.name, row, col, key, "Tags",
                            f"Weapons 表第 {weapon_obj[key]} 行把「{key}」当武器用，"
                            f"但它的 Tags 里没有 tag.weapon")
        else:
            report.ok()

        if has_p != (key in projectile_obj):
            if has_p:
                report.cell(obj_t.file, obj_t.name, row, col, key, "Tags",
                            f"带 tag.projectile，但 Projectiles 表里没有任何一行的 ObjectId = {key}")
            else:
                report.cell(obj_t.file, obj_t.name, row, col, key, "Tags",
                            f"Projectiles 表第 {projectile_obj[key]} 行把「{key}」当子弹用，"
                            f"但它的 Tags 里没有 tag.projectile")
        else:
            report.ok()

        raw_sp = _s(t_cell(obj_t, cells, "StatPacks"))
        parts = raw_sp.split(";") if raw_sp else []
        base = parts[0].strip() if len(parts) == 5 else ""
        if has_a:
            # 只有 tag.actor 的物体以「非空 Base 段」作为「这是个角色」的证据。
            if not base:
                report.cell(obj_t.file, obj_t.name, row, obj_t.col("StatPacks"), key, "StatPacks",
                            "带 tag.actor 的物体必须有非空 Base 段（否则装配出来没血没速度）")
            else:
                report.ok()
        else:
            # 武器/子弹/纯特效也能带 Base 数值包：数值挂在物体上，契约（Weapons/Projectiles）
            # 用 wstat:* 去读它。这是「子弹数值也能引用武器数值」的前提，因此不判错。
            report.ok()


def check_clusters(report: Report, obj_t: Table) -> None:
    """熔炉簇校验（Cluster + ClusterWeight）。

    熔炉按 `Cluster` 分组，在同簇候选里**按 `ClusterWeight` 加权随机**挑一个替换。
    所以一条簇必须满足：
      ① `ClusterWeight` 必填且 > 0（权重 <= 0 的候选永远选不中 / 会让随机数除零）；
      ② 同簇的物件**能力位一致** —— 它们会被互相替换，至少都要带同一个 ObjectKind 标签
         （全 projectile / 全 weapon / 全 actor / 全为纯表现）。混装 = 子弹被换成怪物；
      ③ 单候选簇给 warning（不算错）：一个簇只有 1 个候选时，无论权重多少都是它，玩法上等于没配簇。
    """
    if obj_t.at("Cluster") < 0 or obj_t.at("ClusterWeight") < 0:
        return  # 表结构检查已经报过缺列，这里不重复刷屏

    kinds_of = ("tag.actor", "tag.weapon", "tag.projectile")
    clusters: "dict[str, list[tuple[int, list, str, float | None, tuple]]]" = {}

    for row, cells in obj_t.rows:
        key = _s(cells[0])
        names = _tag_list(t_cell(obj_t, cells, "Tags"))
        capability = tuple(sorted(n for n in kinds_of if n in names))
        cluster = _s(t_cell(obj_t, cells, "Cluster"))

        # ① 权重本身
        w = as_float(report, obj_t, row, "ClusterWeight", key,
                     t_cell(obj_t, cells, "ClusterWeight"), required=True)
        if w is not None and w <= 0:
            report.cell(obj_t.file, obj_t.name, row, obj_t.col("ClusterWeight"), key, "ClusterWeight",
                        f"熔炉权重必须 > 0（实际 {w:g}）；同簇内按权重加权随机，"
                        f"写 0 或负数会让这个候选永远选不中")
        else:
            report.ok()

        if not cluster:
            if w is not None and abs(w - 1.0) > 1e-9:
                report.cell(obj_t.file, obj_t.name, row, obj_t.col("ClusterWeight"), key, "ClusterWeight",
                            f"没有填 Cluster（不参与熔炉），ClusterWeight={w:g} 无意义；建议写 1")
            else:
                report.ok()
            continue

        clusters.setdefault(cluster, []).append((row, cells, key, w, capability))

    # ② 同簇能力位一致 + ③ 单候选 warning
    for cluster, members in sorted(clusters.items()):
        caps = {m[4] for m in members}
        if len(caps) > 1:
            detail = "；".join(
                f"{m[2]}={'/'.join(m[4]) if m[4] else '（纯表现，无 ObjectKind）'}"
                for m in members)
            # 只报一次（挂在最后一个成员行上），否则一个坏簇会刷满整屏 N 行同样的错。
            row, _cells, key, _w, _cap = members[-1]
            report.cell(obj_t.file, obj_t.name, row, obj_t.col("Cluster"), key, "Cluster",
                        f"簇「{cluster}」里的候选能力位不一致，熔炉会把它们互换，"
                        f"但它们的 ObjectKind 不同（{detail}）；"
                        f"同簇必须都是同一种物体（例：全 projectile）")
        else:
            report.ok()

        if len(members) == 1:
            row, _c, key, _w, _cap = members[0]
            report.warn(f"{obj_t.file}/{obj_t.name} 第{row}行{get_column_letter(obj_t.col('Cluster'))}列"
                        f"（{key}.Cluster）",
                        f"簇「{cluster}」只有 1 个候选，"
                        f"加权随机的结果恒定，配簇没有意义（可留空或再补候选）")
        else:
            report.ok()


def check_object_visuals(report: Report, obj_t: Table, combat_vp: "set[str]",
                         chars_vp: "set[str]", packs_with_model: "set[str] | None" = None) -> None:
    """Objects 的外观列：**每个物件必须恰好有一个外观包**，且外键闭合。

    `VisualPack` 可以指向 **两个文件里任意一张** VisualPacks（两张表同名同构），
    所以外键闭合要把 combat.xlsx 与 characters.xlsx 的 Id 合起来查。

    设计口径（2026-11-09 收敛）：外观只走「外观包」这一条路。
    曾经并存过 `AssetPath`（直连模型路径）与 `AssetAnim`（默认动画名）两个旁路列，
    结果同一概念出现三种写法、`Objects` 表里必然长出「有的有、有的没有」——
    已删除这两列，模型路径/缩放/色调/动画全部收进 `VisualPacks`。

    「这个物件没有模型」不再用留空表达，而是引用 `vp_none`（包里 ModelPath 留空）：
    **有意为空** 与 **忘了填** 因此在数据上永远可区分，下面这条必填检查才有意义。
    """
    if obj_t.at("VisualPack") < 0:
        return
    all_packs = combat_vp | chars_vp
    no_model_packs = packs_with_model if packs_with_model is not None else set()

    for row, cells in obj_t.rows:
        key = _s(cells[0])

        # ── VisualPack → VisualPacks.Id（必填）──
        pack = as_string(report, obj_t, row, "VisualPack", key, t_cell(obj_t, cells, "VisualPack"))
        if not pack:
            report.cell(obj_t.file, obj_t.name, row, obj_t.col("VisualPack"), key, "VisualPack",
                        "没有配外观包。每个物件都必须恰好指向一个外观包："
                        "有模型的指向真包，特效/纯逻辑物件指向 vp_none")
            continue
        if pack not in all_packs:
            hint = ""
            lowered = pack.lower()
            near = sorted(p for p in all_packs if lowered in p.lower() or p.lower() in lowered)[:3]
            if near:
                hint = f"（是否想写：{' / '.join(near)}）"
            report.cell(obj_t.file, obj_t.name, row, obj_t.col("VisualPack"), key, "VisualPack",
                        f"引用的外观包「{pack}」在 combat.xlsx 与 characters.xlsx 的 "
                        f"VisualPacks 里都不存在{hint}")
            continue

        report.ok()

        # ── 指到「没有模型」的包时，这个物件能不能真的没模型 ──
        #
        # 反向兜底：没有模型的人物/武器/子弹，玩家将永远看不见它 ——
        # 而这类错配**不会**在任何别的地方报错，是纯静默失效。
        # 判据用能力位：有 Actor/Weapon/Projectile 位的物件最终必须在 3D 里出现。
        #
        # ★ 2026-11-09 口径调整：这条从 `err` 降为 `warn`。
        #   原因：用户决定「先全部用白模，占位不要用 res://素材/ 路径，后续挑好资产再填」。
        #   若仍报错，26 个物件会全红、整个校验直接失败，等于谁也干不了活；
        #   而彻底删掉这条又会丢掉「谁还在等资产」的追踪——正是这次踩过的坑。
        #   降级后：白模能跑，同时每个待配模型的物件留一条 [提醒]，回填 ModelPath 后自动消失。
        if pack in no_model_packs and _object_needs_visible_body(obj_t, cells):
            report.warn(f"{obj_t.file}/{obj_t.name} 第{row}行（{key}.VisualPack）",
                        f"这个物件有能力位（Actor/Weapon/Projectile 之一），需要在 3D 中可见，"
                        f"但外观包「{pack}」没有 ModelPath —— 当前回退白模。"
                        f"挑好资产后把路径填进该包的 ModelPath 列即可")
        else:
            report.ok()


def _object_needs_visible_body(obj_t: Table, cells) -> bool:
    """这个物件是否**必须在 3D 里出现**（人物 / 武器 / 子弹）。

    只用能力位判断，不看 Id 命名——命名是给人看的，能力位才是运行期真相。
    能力列缺失（老表）时保守返回 False，不制造假错。
    """
    for column in ("Actor", "Weapon", "Projectile"):
        if obj_t.at(column) < 0:
            continue
        if _s(t_cell(obj_t, cells, column)):
            return True
    return False


def check_reference_cycles(report: Report, obj_t: Table) -> None:
    """Objects 的 Weapon/Projectile/Actor/Effect 四列构成的有向图不能有环。

    「高自由度拼装」允许任意组合（子弹带武器、子弹里出怪、怪拿起子弹…），但环会让加载期
    构造器无限递归、熔炉无限递推，属于构建期必须挡住的结构错误。
    """
    edges: "dict[str, list[tuple[str, int, str]]]" = {}
    for row, cells in obj_t.rows:
        key = _s(cells[0])
        for f in ("Weapon", "Projectile", "Actor", "Effect"):
            v = _s(t_cell(obj_t, cells, f))
            if v:
                edges.setdefault(key, []).append((v, row, f))

    WHITE, GREY, BLACK = 0, 1, 2
    color: "dict[str, int]" = {}
    stack: "list[str]" = []

    def dfs(node: str):
        """返回 (环, 触发行, 触发字段) 或 None。"""
        color[node] = GREY
        stack.append(node)
        for nxt, row, field in edges.get(node, []):
            if nxt not in edges:
                continue
            c = color.get(nxt, WHITE)
            if c == GREY:
                i = stack.index(nxt) if nxt in stack else 0
                return stack[i:] + [nxt], row, field
            if c == WHITE:
                got = dfs(nxt)
                if got:
                    return got
        stack.pop()
        color[node] = BLACK
        return None

    for node in list(edges):
        if color.get(node, WHITE) == WHITE:
            got = dfs(node)
            if got:
                chain, row, field = got
                key = _s(_row_cells(obj_t, row)[0]) if row else ""
                report.cell(obj_t.file, obj_t.name, row, obj_t.col(field), key, field,
                            f"引用成环：{' → '.join(chain)}"
                            f"（加载期构造器会无限递归；把环上某一条引用清空即可）")
                return
    report.ok()


def _row_cells(obj_t: Table, row: int) -> "list":
    for r, cells in obj_t.rows:
        if r == row:
            return cells
    return [""]


def check_object_statpacks(report: Report, obj_t: Table,
                           char_packs: "dict[str, dict[str, set[str]]]",
                           combat_packs: "dict[str, dict[str, set[str]]]") -> None:
    """Objects.StatPacks 五段里的每个非空包名，必须在 characters.xlsx / combat.xlsx 的 StatPacks 里存在。"""
    known = set(char_packs) | set(combat_packs)
    for row, cells in obj_t.rows:
        key = _s(cells[0])
        parts = _s(t_cell(obj_t, cells, "StatPacks")).split(";")
        if len(parts) != 5:
            continue  # 已由逐行校验报过
        for i, seg in enumerate(parts):
            seg = seg.strip()
            if not seg:
                continue
            if seg in known:
                report.ok()
            else:
                hint = _suggest(seg, known)
                report.cell(obj_t.file, obj_t.name, row, obj_t.col("StatPacks"), key, "StatPacks",
                            f"第 {i + 1} 段的数值包「{seg}」在 characters.xlsx / combat.xlsx 的 "
                            f"StatPacks 里都不存在" + (f"（是否想写 {hint}?）" if hint else ""))


def check_weapon_has_base_pack(report: Report, w_t: Table, obj_t: Table,
                               char_packs: "dict[str, dict[str, set[str]]]",
                               combat_packs: "dict[str, dict[str, set[str]]]") -> None:
    """武器应有 Base 数值包（wstat:* 的落点）；缺 Base 时 wstat 全部回落默认值，多半是漏填。"""
    known = set(char_packs) | set(combat_packs)
    for row, cells in w_t.rows:
        key = _s(cells[0])
        obj = _s(t_cell(w_t, cells, "ObjectId"))
        if obj not in obj_t.by_id:
            continue
        parts = _s(t_cell(obj_t, obj_t.by_id[obj][1], "StatPacks")).split(";")
        base = parts[0].strip() if len(parts) == 5 else ""
        if not base:
            report.cell(w_t.file, w_t.name, row, w_t.col("ObjectId"), key, "ObjectId",
                        f"Objects「{obj}」没有 Base 数值包：本行所有 wstat:* 都会回落到括号默认值")
        elif base in known:
            report.ok()


def check_projectile_has_base_pack(report: Report, p_t: Table, obj_t: Table,
                                   char_packs: "dict[str, dict[str, set[str]]]",
                                   combat_packs: "dict[str, dict[str, set[str]]]") -> None:
    """子弹应有 Base 数值包（ProjectileLifeTime / Damage … 的落点）。"""
    known = set(char_packs) | set(combat_packs)
    for row, cells in p_t.rows:
        key = _s(cells[0])
        obj = _s(t_cell(p_t, cells, "ObjectId"))
        if obj not in obj_t.by_id:
            continue
        parts = _s(t_cell(obj_t, obj_t.by_id[obj][1], "StatPacks")).split(";")
        base = parts[0].strip() if len(parts) == 5 else ""
        if not base and any(k.startswith("Projectile") for k in known):
            report.cell(p_t.file, p_t.name, row, p_t.col("ObjectId"), key, "ObjectId",
                        f"Objects「{obj}」没有 Base 数值包：弹体数值（寿命/半径/弹跳）无处可填")
        else:
            report.ok()


# ════════════════════════════════════════════════════════════════════════════
# 7. 死数据列检查（红线 13：「数据列无运行期读取方」）
# ════════════════════════════════════════════════════════════════════════════
#
# ── 为什么要在这里做，而不是靠人肉 review ──
# 红线 13 说的是：表里有一列**有人在填**，但 `scripts/` 里没有任何运行期代码把它的值读出来用。
# 这种列最坏的地方是「完全不报错」：表看着有数、编译绿、测试绿、跑起来就是没效果。
# 人工 review 靠不住 —— 同一个概念在 C# 里往往有 3~4 处出现（属性声明 / 构造参数 / 赋值 / 注释），
# 按「列名出现过几次」去判会把纯声明的列误判成有消费方（实测 `CriticalChance` 在 scripts/ 里
# 有 13 处命中，而它正是本轮要抓的死列之一）。所以判据必须是**机器可判定的**，不是数量。
#
# ── 「有没有消费方」的机器判据（四种形状任一成立即算**有消费方**）──
#   (A) 字符串键 —— 列名以字符串字面量形式被「取值函数」接受：
#       `Rule(row, "Damage")` / `ParseIntCell(row, "BitMask")` / `Required(row, "PackId")` …
#       （函数名单见 `_KEY_ARG_FUNCS`），或该字面量出现在列清单数组初始化里。
#   (B) 标识符读取 —— 列名处于**读取位置**：
#       ① `X.` / `X[`（X 自己是接收者）；
#       ② `obj.X` 且它不是「同行赋值语句的右值来源」（见 `_identifier_reads` 的注释）。
#       声明（`public T X { get; }`）、直接赋值（`X = …`）、纯出现都**不算**。
#   (C) 转存进组件字段 —— `Lhs = obj.X`，且 `Lhs` 这个字段**另有一处真正的读取点**
#       （由 `_component_field_is_read` 判）。`ProjectileCount = weapon.PelletsPerShot` 属此类。
#   (C') 作为构造实参 —— `obj.X` 传进某个类型，该类型把它存进「有人读」的形参/字段
#       （由 `_ctor_arg_used_in_file` + `_ctor_param_name` 判，必须**整文件跨行**匹配）。
#
# ★ 为什么不能只按「列名出现几次」或「出现过读取位置」判 —— 本轮实测的两个反例：
#   · `SpreadDegrees = weapon.SpreadDegrees`（→ `MuzzleLaunch.SpreadDegrees`）与
#     `ProjectileCount = weapon.PelletsPerShot`（→ `MuzzleLaunch.ProjectileCount`）
#     **上游写法完全相同**，区别只在下游有没有人读那个目标字段 → 必须走 (C) 的下一跳。
#   · `ProjectileMotion.RangeMeters` 与 `CharacterWeaponSpec.RangeMeters` 是**两个不同结构
#     的同名字段**；只按名字匹配会把 `characters.xlsx/Weapons.RangeMeters` 误判成活的
#     （真正喂 `ProjectileMotion.RangeMeters` 的是 `contract.Range` = combat.xlsx，不是它）。
#     所以 (B) 的判定天然只能给出「疑似有消费方」，最终结论要靠本表的豁免清单来收敛 ——
#     清单是**人工确认过的结论**，且每次运行都打印（被看见的豁免）。
#
# 于是：**某一列 A/B/C/C' 全部不成立，且它在表里至少有一个非空单元格 → 死列**。
#
# ── 唯一豁免渠道（「被看见的豁免」）──
# 已经确认是死列、但本轮不修的那些，**登记在下面的 DEAD_COLUMN_EXEMPTIONS 里**，
# 每条必须写清「为什么暂时没有消费方」+「预计由哪个任务补」。校验器每次运行都会把整份清单
# 打印出来（不是静默跳过），并且反查：清单里若有**表里已不存在的列/表**，直接报错
# （防止删表改名后清单腐烂成一张骗人的白名单）。

# ── 怎么从「表/列」映射到「C# 里怎么读到它」──
# 关键事实（本轮实测，决定了整个判据的形状）：本工程读 xlsx 的两条通道都是**按列名字符串**取值，
# 不是按 C# 标识符：
#   ① `scripts/data/Content/ContentBinder.cs`：`Rule(row, "Damage")` / `ParseIntCell(row, "BitMask")`
#      —— 列名是**字符串实参**；
#   ② `tests/Characters/CharacterXlsxBinder.cs`（装配层，运行期内容由 `CharacterContentSet` 镜像：
#      `new CharacterWeaponSpec(...)` 的位置实参 / `Damage = value` 这类成员写入）。
# 所以「有消费方」有**两种**机器可判定的形状，任一种成立即算：
#   (A) 字符串键：`scripts/**` 里有一处非注释的字符串字面量 `"<列名>"`，且该字面量被用作
#       **取值函数的实参**（`Rule(`, `Required(`, `Optional`, `Parse*Cell(`, `Cell(`, `ReadSheet(`,
#       `GetColumn(`, `IndexOf(` … 见 `_KEY_ARG_FUNCS`），或出现在列清单数组初始化（`string[] { "A", "B" }`）里；
#   (B) 标识符读取：`scripts/**` 里该标识符处于**读取位置**（成员访问 `.` / 索引 `[`）。
#       声明（`public T X { get;`）、赋值（`X =`）、构造位置实参（`new T(…, x, …)`）都**不算**
#       —— 这正是「镜像副本填了数、没人用」的典型长相。
# 「出现过几次」永远不是判据（实测 `CriticalChance` 在 scripts/ 里 13 处命中，全是声明/赋值）。
#
# 列名与 C# 标识符不一致的列在这里显式登记（只影响形状 B；形状 A 用表头原文匹配）。
COLUMN_IDENTIFIER_OVERRIDES: "dict[tuple[str, str], list[str]]" = {
    # characters.xlsx/VisualPacks：表头 `Scale` 在 C# 里叫 `ModelScale`（避免与节点缩放混淆）
    ("characters.xlsx", "Scale"): ["ModelScale"],
    # characters.xlsx/CameraPacks：表的 `Height` 是正交相机可视高度，C# 侧叫 `Distance`；
    # 表的 `FovDegrees` 在 C# 侧是俯仰角 `PitchDeg`。两处都只是改名，不是另一个概念。
    ("characters.xlsx", "Height"): ["Distance"],
    ("characters.xlsx", "FovDegrees"): ["PitchDeg"],
    # characters.xlsx/VariantAssembly：表列 `Weapon` 在 C# 侧是 `WeaponRowId`
    ("characters.xlsx", "Weapon"): ["WeaponRowId"],
    # 同表的引用列在 C# 侧统一加了 `Id` 后缀（`CharacterVariantSpec.CameraPackId` /
    # `InputPackId`），值就是表里的包 id，是同一个概念。
    ("characters.xlsx", "CameraPack"): ["CameraPackId"],
    ("characters.xlsx", "InputPack"): ["InputPackId"],
}

# 「同名但长在别的结构体上」——只影响死列检查的形状 C 下一跳，不影响任何数据含义。
#
# 为什么需要这张表：死列检查问的是「这一列的值最终有没有人读」。当前实现靠**字段名**去下游找读取点，
# 于是同名字段会被张冠李戴。实测的确切例子：
#   · characters.xlsx/Weapons.RangeMeters 被写进 `WeaponStats.RangeMeters`
#     （`CharacterSession.cs:1346` `RangeMeters = w.RangeMeters,`），该字段**全仓零读取**；
#   · 而 `ProjectileMotion.RangeMeters` 是被读的（`ProjectileMotionSystem.cs:191`
#     `bool rangeOver = motion.RangeMeters > 0f && motion.Traveled >= motion.RangeMeters;`），
#     但它的来源是 combat.xlsx 的 `contract.Range`（`FireProjectileSkill.cs:183/326`），
#     与 characters.xlsx 无关。
# 纯按名字判 ⇒ 这一列被误判成"活列"，正好漏掉本轮要抓的死列。
#
# 每条都必须写明「为什么两者无关」；这是**判据修正**，不是放行白名单 ——
# 它只排除「名字撞车」，不豁免任何真的没人读的列。
SAME_NAME_OTHER_STRUCT: "dict[tuple[str, str, str], str]" = {
    # 三键 = (文件, 表, 列) → 需要排除在外的「同名但无关的结构体」
    ("characters.xlsx", "Weapons", "RangeMeters"): "ProjectileMotion",
}

# 形状 A 的「取值函数」名单：字符串字面量作为这些函数的实参 = 在按列名取数。
# 名单是**判据的一部分**，写在代码里而不是靠人记（新增一类读取函数时改这里）。
_KEY_ARG_FUNCS = (
    "Rule(", "Required(", "OptionalCell(", "Optional(",
    "ParseIntCell(", "ParseFloatCell(", "ParseBoolCell(", "ParseEnumCell(",
    "ParseEnumOrCell(",
    # `*CellOr` 是带缺省值的同名家族（`ParseIntCellOr(row, "ChainDepthLimit", 0)`），
    # 名字里含 `ParseIntCell` 但接的是 `Or(` 而不是 `( `，子串匹配对不上 —— 必须显式列出。
    "ParseIntCellOr(", "ParseFloatCellOr(", "ParseBoolCellOr(", "ParseEnumOrCellOr(",
    "Cell(", "ReadSheet(", "GetColumn(", "ColumnOf(", "IndexOf(",
    "t_cell(", "as_string(", "as_ref(", "as_int(", "as_float(",
    # 本工程 `ContentRow` 的按列名取值 API（`row.Get("Cluster")` / `row.Has("ClusterWeight")` /
    # `row.WhereOf("BitMask")`）—— 这才是 scripts/ 里最常见的「读某一列」的写法。
    "Get(", "Has(", "WhereOf(",
    # `ContentBinder` 的引用解析：`ResolveRef(row, "ProjectileRef", RefDomain.Objects)` ——
    # 第二个实参就是列名，值被解析成 `ContentRef`。漏掉它会把 ProjectileRef/ActorRef/EffectRef
    # 三列误判成死列（实测踩过）。
    "ResolveRef(",
    # `CharacterAssemblySpec` 的包引用校验：`CheckPack(owner, "BasePackage", variant.BasePackageId, …)`
    # —— 第二个实参是列名，第三个实参是该列的值，是真读取。
    "CheckPack(",
)
_RESULT_LITERAL_RE = re.compile(r'"([A-Za-z_][A-Za-z0-9_]*)"')

# ── 豁免清单：能被看见的豁免，不是被藏起来的豁免 ──
# 键 = (文件, 表, 列)。值 = (为什么暂时没有消费方, 预计由哪个任务补)。
# ★ 每条都必须能回答「谁在读这个值」这个问题；答不上来就不该进这张表。
DEAD_COLUMN_EXEMPTIONS: "dict[tuple[str, str, str], tuple[str, str]]" = {
    # ── characters.xlsx/Weapons：只有 3 列是死列（**不是 6 列**，依据见下）──
    #
    # 这 3 列的运行期路径：`CharacterContentSet` 登记 → `CharacterSession.ContentWeaponStatsSource`
    # 写进 `WeaponStats` 组件 → **之后无人读**。实测依据（`IWeaponReader` 在全仓 0 个调用方，
    # `weapon.BulletSpeed` / `w.RangeMeters` 等去掉 CharacterSession 装配点后 0 处读取位置）。
    #
    # ★ 为什么不是 6 列 —— 与 captain 口径的差异，已用运行期代码核实：
    #   · `ShotCooldown`：`CharacterSkillSpec.CooldownSeconds → SkillCastSystem` 冷却门控，**是活的**；
    #   · `PelletsPerShot`：`MuzzleLaunch.ProjectileCount → FireProjectileSkill:225` 决定弹数，**是活的**；
    #   · `SpreadDegrees`：`MuzzleLaunch.SpreadDegrees → FireProjectileSkill:218 → ApplySpread`，**是活的**。
    #   这三列与 `BulletSpeed` 在**写法上同形**，唯一区别是下游有没有人读那个目标字段 ——
    #   所以判据必须是「沿着转存链看下游」，不能只看这一行（这正是上面 (C)/(C') 的理由）。
    ("characters.xlsx", "Weapons", "BulletSpeed"):
        ("弹速的唯一真源是 combat.xlsx/Weapons.ProjectileSpeed："
         "`FireProjectileSkill` 用 `contract.Speed` 定弹速，从不读 `WeaponStats.BulletSpeed`",
         "待「武器数值收敛到 combat 单源」任务（ARCH §26.9-3 债务项）"),
    ("characters.xlsx", "Weapons", "RangeMeters"):
        ("射程的唯一真源是 combat.xlsx/Weapons.Range：`FireProjectileSkill:183` 读 `contract.Range`，"
         "再经 `SpawnProjectile → ProjectileMotion.RangeMeters` 传下去；"
         "`WeaponStats.RangeMeters` 同名但**不是那条链的一环**，从不被读",
         "待「武器数值收敛到 combat 单源」任务（ARCH §26.9-3 债务项）"),
    ("characters.xlsx", "Weapons", "ProjectileRadius"):
        ("弹丸半径的唯一真源是 combat.xlsx/Weapons.HitRadius：开火时读 `contract.HitRadius`"
         "（`FireProjectileSkill:201`），`WeaponStats.ProjectileRadius` 从不被读",
         "待「武器数值收敛到 combat 单源」任务（ARCH §26.9-3 债务项）"),
    ("characters.xlsx", "Weapons", "CriticalChance"):
        ("暴击走**角色数值包**（`StatId.CritChance`，`FireProjectileSkill:214`），"
         "武器表这一列不在那条链上",
         "待「武器数值收敛到 combat 单源」任务（ARCH §26.9-3 债务项）"),
    ("characters.xlsx", "Weapons", "CriticalMultiplier"):
        ("同上：暴击倍率走 `StatId.CritMultiplier`（`FireProjectileSkill:215`），本列不读",
         "待「武器数值收敛到 combat 单源」任务（ARCH §26.9-3 债务项）"),

    # ── 备注列：全工程的统一约定是「给人看的说明」，运行期永不读取 ──
    # 它们**不是**「忘了接」的债，而是**有意不接**：删掉会丢掉策划写下的解释。
    # 逐表登记（而不是给 `Note` 设一条通配）是为了让「哪个表的 Note 还存在」随时可数。
    ("combat.xlsx", "Tags", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("combat.xlsx", "Objects", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("combat.xlsx", "Weapons", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("combat.xlsx", "Projectiles", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("combat.xlsx", "Effects", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("combat.xlsx", "VisualPacks", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("characters.xlsx", "SkillLoads", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("characters.xlsx", "VisualPacks", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("characters.xlsx", "Assemblies", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("progression.xlsx", "Affixes", "DisplayKey"):
        ("本地化 key：当前由编辑器/表校验使用，运行期尚未接线（不是漏填）", "图鉴/UI 接 DisplayKey 时移除"),
    ("progression.xlsx", "Affixes", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),
    ("progression.xlsx", "AffixLinks", "Note"):
        ("备注列：给人看的说明，运行期不读（有意不接，不是漏接）", "—（长期保留）"),

    # ── combat.xlsx/Weapons.Recoil：读取方在 T152 被删除 ──
    # `WeaponContract.Recoil` 全仓零读取（只有 ContentBinder 写入），T152 按「零读取方死字段」删除。
    # 列本身保留到数据清理任务一起删，避免本轮同时改生成器行宽（16 列 × 8 行）。
    ("combat.xlsx", "Weapons", "Recoil"):
        ("运行期字段 `WeaponContract.Recoil` 已在 T152 删除；本列当前无读取方",
         "T153 收口规则层后删除该列（生成器 COLUMNS + 数据行同步）"),

    # ── combat.xlsx 的配方/链式两列：`ContentBinder` 里只有**声明**，没有调用点 ──
    # 实测：`ParseRecipeList` 与 `RecipeOf` 在全仓 **0 个调用方**（含 `RecipeOf` 自己也没人调）。
    # 也就是说这一列的解析函数写好了、但整条链没接上 —— 属于真正的「读了但没用」。
    ("combat.xlsx", "Weapons", "Recipe"):
        ("解析函数 `ContentBinder.ParseRecipeList` 存在但**全仓 0 个调用方**（配方字链未接线）",
         "待「熔炉配方字接线」任务（与 ARCH §17 熔炉 ForgeRules 一并）"),
    ("combat.xlsx", "Projectiles", "Recipe"):
        ("同上：`ParseRecipeList` 无调用方", "待「熔炉配方字接线」任务（与 ARCH §17 熔炉 ForgeRules 一并）"),

    # ── VariantAssembly.AssemblyId：值恒等于 Assemblies 表唯一那行 `hero` ──
    # `CharacterContentSet` 直接用 `HeroAssemblyId` 常量建装配，从不读这一列。
    ("characters.xlsx", "VariantAssembly", "AssemblyId"):
        ("运行期用 `CharacterContentSet.HeroAssemblyId` 常量直接建装配，从不读这一列；"
         "表里这一列恒为 `hero`，尚无第二个装配",
         "待「多装配 / 角色-装配分离」任务"),

    # ── T150 局外人物两列：数据先落地，运行期门控由 T151 接 ──
    ("characters.xlsx", "VariantAssembly", "Affixes"):
        ("T150 只补数据层；`CharacterVariantSpec` 尚未读取该列",
         "T151「初代勇者运行期门控」（词条折叠 + 出生装备）"),
    ("characters.xlsx", "VariantAssembly", "StartingEquipment"):
        ("T150 只补数据层；`CharacterVariantSpec` 尚未读取该列",
         "T151「初代勇者运行期门控」（词条折叠 + 出生装备）"),

    # ── InputPacks 的 3 列：`CharacterInputPack` 根本没有对应字段 ──
    # 镜像里 `CharacterInputPack` 存的是 5 个 action 名（MoveAction/AimAxisAction/…），
    # 与这 3 列（手感标量）**不是同一个概念** —— 真正的「无镜像载体」，不是漏接。
    ("characters.xlsx", "InputPacks", "LookSensitivity"):
        ("`CharacterInputPack` 没有对应字段（它存的是 action 名，不是手感标量）："
         "本列无镜像载体，属真实缺失而非漏接",
         "待「输入手感接入」任务（需先给 `CharacterInputPack` 补标量字段）"),
    ("characters.xlsx", "InputPacks", "StickDeadZone"):
        ("同上：`CharacterInputPack` 无死区字段", "待「输入手感接入」任务"),
    ("characters.xlsx", "InputPacks", "AimAssistStrength"):
        ("同上：`CharacterInputPack` 无瞄准辅助字段", "待「输入手感接入」任务"),
}


def _strip_cs_comments(line: str) -> str:
    """剥掉一行 C# 的行注释与文档注释（制表符保留，位置不移动）。"""
    cut = line.find("//")
    return line if cut < 0 else line[:cut]


def _key_literal_used(line: str, field: str) -> bool:
    """形状 A：这一行里 `"<field>"` 这个字符串字面量**被当作列名取数**。

    两种接受形状（都要求字面量本身完整、不被相邻字符粘连）：
      · 出现在 `_KEY_ARG_FUNCS` 里某个函数的实参位置：`Rule(row, "Damage")`；
      · 出现在列清单数组初始化里：`string[] Cols = { "Id", "ObjectId", ... }`
        （判定：该行含 `{` 或 `= {`，且整行的字符串字面量不止这一个 —— 列清单就是一堆字符串）。
    """
    needle = '"' + field + '"'
    at = line.find(needle)
    while at >= 0:
        # 字面量完整：它前面一个引号之前不是标识符字符（防 `"xDamage"`）
        if at > 0 and (line[at - 1].isalnum() or line[at - 1] == "_"):
            at = line.find(needle, at + 1)
            continue
        head = line[:at]
        if any(fn in head for fn in _KEY_ARG_FUNCS):
            return True
        if ("{" in line or "= {" in line) and len(_RESULT_LITERAL_RE.findall(line)) > 1:
            return True
        at = line.find(needle, at + 1)
    return False


_MEMBER_ACCESS_PUNCT = (".", "[")
# 赋值 `Lhs = Rhs`（`==` 是比较=读取，故用 `=(?!=)` 排除）。
# Lhs 允许带类型前缀（`float spread = …`），也允许 `obj.Prop = …`（取最后一段作字段名）。
_ASSIGN_LHS_RE = re.compile(
    r"(?<![A-Za-z0-9_.=!<>+\-*/%&|^?])"
    r"(?:[A-Za-z_][A-Za-z0-9_.<>\[\]]*\s+)?"
    r"([A-Za-z_][A-Za-z0-9_]*)\s*=(?!=)\s*(.*)$")
# `obj.field` —— 取出「被读的字段名」与「承载它的对象」
_MEMBER_OF_RE = re.compile(r"[A-Za-z_][A-Za-z0-9_]*\s*\.\s*(?P<field>[A-Za-z_][A-Za-z0-9_]*)")
# `new TypeName(` 及其后的实参（`[^()]*` 内允许换行：本工程的构造调用常跨行书写）
_CTOR_ARG_RE = re.compile(r"new\s+(?P<type>[A-Za-z_][A-Za-z0-9_.]*)\s*\((?P<args>[^()]*)\)")
# `Name(args)` —— 用于判「某个标识符有没有出现在取值函数的实参里」
_CALL_RE = re.compile(r"\b([A-Za-z_][A-Za-z0-9_]*)\s*\(([^()]*)\)")
# `private const string XxxColumn = "列名";` —— 列名被提成常量后再传给取值函数
_COLUMN_CONST_RE = re.compile(
    r"const\s+string\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*\"([A-Za-z_][A-Za-z0-9_]*)\"")
_IDENT_CHAR_RE = re.compile(r"[A-Za-z0-9_]")


def _identifier_reads(line: str, ident: str) -> bool:
    """形状 B：`ident` 在这一行是否处于**读取位置**。

    两种接受形状（任一条成立即算「有人把这个值读出来用」）：
      ① 接收者位置：`ident.` / `ident[`；
      ② 成员取值：`obj.ident`，且 `ident` **不是本行赋值的来源**。

    ★ ②为什么要排除「本行赋值来源」：这是被实测逼出来的。
      `SpreadDegrees = weapon.SpreadDegrees`（→ `MuzzleLaunch.SpreadDegrees`，下游无人读）
      与 `ProjectileCount = weapon.PelletsPerShot`（→ `MuzzleLaunch.ProjectileCount`，
      被 `FireProjectileSkill` 消费）在**语法上是同一种写法**，单看一行分不出来。
      所以「转存进字段」这一类统一走形状 C / C' 的下一跳去判；形状 B 只认
      「读出来直接用」的样子（`if (skill.CooldownSeconds <= 0f)`、
      `float ratio = remaining / skill.CooldownSeconds;`、`new DataSkill(…, row.CooldownSeconds, …)`）。

    **不接受**：声明（`public T X { get;`）、直接赋值（`X = …`）、纯出现。
    """
    assignment_rhs = None
    m = _ASSIGN_LHS_RE.search(line)
    if m:
        lhs_name = m.group(1)
        member = _MEMBER_OF_RE.match(m.group(2).lstrip())
        # 只有「**同名字段** = obj.ident」这种纯转存才算赋值来源；
        # `SpreadDegrees = weapon.SpreadDegrees` → 转存（走形状 C 判下一跳）；
        # `float spread = muzzle.SpreadDegrees` / `float cost = skill.ManaCost`
        # → 读出来赋给**别的**变量（局部量/另一个字段），下游会不会用是下一跳的事，
        #   但对「这个字段有没有人读」而言，**这里就是一处读取**。
        if member and member.group("field") == ident and lhs_name == ident:
            assignment_rhs = m.start(2)
    start = 0
    while True:
        at = line.find(ident, start)
        if at < 0:
            return False
        start = at + len(ident)
        after_at = at + len(ident)
        # 词边界：前后不能是标识符字符（否则 `Damage` 会匹配到 `BaseDamage`）
        before = line[at - 1] if at > 0 else " "
        after = line[after_at] if after_at < len(line) else " "
        if (before.isalnum() or before == "_") or (after.isalnum() or after == "_"):
            continue
        # ① 接收者位置
        if line[after_at:].lstrip()[:1] in _MEMBER_ACCESS_PUNCT:
            return True
        # ② 成员取值 `obj.ident`，但不是「本行赋值的来源」
        if before == "." and (assignment_rhs is None or at < assignment_rhs):
            return True
        # 其余形状（`ident = …` 赋值、`T ident;` 声明、`new T(…, ident, …)` 构造实参、纯出现）一律不算


def _field_flows_to_reader(line: str, ident: str) -> bool:
    """形状 C：`obj.ident` 的取值在这一行**被转存进一个有名组件字段**，且那个字段有人读。

    `ProjectileCount = weapon.PelletsPerShot` 的写法：`ident` 后面除了 `,` / 运算符没有别的，
    左边是 `Lhs =` 或 `Lhs =` 在 `{ … }` 初始化器里 —— 值被写进组件 `Lhs`。
    只判「有没有写进组件」仍然不够（`SpreadDegrees = weapon.SpreadDegrees` 同形），
    所以真正去重的是下一跳：`Lhs` 必须能走到一个**读取点**。
    这一跳由 `_component_field_is_read` 完成；本函数只负责找出 `Lhs` 候选。
    """
    for m in _ASSIGN_LHS_RE.finditer(line):
        rhs = m.group(2)
        # RHS 必须以 `obj.ident` 开头（允许 `weapon.PelletsPerShot > 0 ? …` 这类后续运算）
        if not _MEMBER_OF_RE.match(rhs, 0):
            continue
        if _MEMBER_OF_RE.match(rhs, 0).group("field") != ident:
            continue
        return True
    return False


def _assign_targets(line: str, ident: str) -> "list[str]":
    """找出本行里 `Lhs = …obj.ident…` 的 `Lhs`（「这个值被存进了哪个组件字段」）。"""
    out: "list[str]" = []
    for m in _ASSIGN_LHS_RE.finditer(line):
        rhs = m.group(2)
        hit = _MEMBER_OF_RE.match(rhs, 0)
        if hit and hit.group("field") == ident:
            out.append(m.group(1))
    return out


def _ctor_arg_consumed_in_file(joined: str, ident: str,
                               sources: "dict[Path, list[str]]") -> "Path | None":
    """形状 C'：`obj.ident` 作为**构造实参**传进某个类型，且那个类型把这个实参存进
    「有人读的」字段/属性。

    为什么必须单独判：`new CharacterSkillSpec(…, weapon.ShotCooldown, …)` 里
    `ShotCooldown` 不是接收者、也没有 `Lhs =`，前三种形状全都看不见它 —— 但它确实是
    「武器表的这一列被读出来、交给了技能冷却」。实测若漏掉这一形状，`ShotCooldown`
    会被判死，而运行期 `SkillCastSystem` 明确用它做冷却门控。

    ★ **必须整文件拼接后再匹配**：本工程的构造调用与 record 声明都是多行写法
      （`new CharacterSkillSpec(attackSkillId, …,` 换行才到实参；
       `public readonly record struct CharacterSkillSpec(\n int SkillId,\n …`），
      逐行正则一个都匹配不到 —— 这是「按行扫描」这个做法的硬边界，实测踩过。
    对齐方式：按**实参位置**把值对到构造声明的形参名，形参名再交给
    `_component_field_is_read` 判下一跳。
    """
    for m in _CTOR_ARG_RE.finditer(joined):
        type_name, args = m.group("type"), m.group("args")
        hit = _find_member_of(args, ident)
        if hit is None:
            continue
        index = _ctor_arg_index(args, hit)
        if index is None:
            continue
        param = _ctor_param_name(type_name, index, sources)
        if param is None:
            continue
        found = _component_field_is_read(param, sources)
        if found is not None:
            return found
    return None


def _find_member_of(args: str, ident: str) -> "int | None":
    """在 `args` 里找 `obj.ident`，返回 `ident` 的起始偏移；找不到返回 None。"""
    for m in _MEMBER_OF_RE.finditer(args):
        if m.group("field") == ident:
            return m.start("field")
    return None


def _ctor_arg_index(args: str, pos: int) -> "int | None":
    """`args[pos]` 是第几个顶层实参（按括号深度为 0 的逗号切分）。"""
    depth = 0
    index = 0
    for ch in args[:pos]:
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
        elif ch == "," and depth == 0:
            index += 1
    return index


def _ctor_param_name(type_name: str, index: int,
                     sources: "dict[Path, list[str]]") -> "str | None":
    """回查 `type_name` 的构造声明，取第 `index` 个形参的名字（构造实参 → 形参 → 字段）。

    ★ 也必须跨行：record struct 的形参列表常写成
      `public readonly record struct CharacterSkillSpec(\n int SkillId,\n … float CooldownSeconds,…`。
    所以先把整个文件拼成一串再匹配，匹配到之后剥掉注释只是为了不再被 `//` 干扰。
    """
    simple = type_name.rsplit(".", 1)[-1]
    head = re.compile(r"(?:public|internal|private|protected)?\s*"
                      r"(?:readonly\s+)?(?:record\s+struct\s+|class\s+|struct\s+)?"
                      + re.escape(simple) + r"\s*\(")
    for path, lines in sources.items():
        text = _joined_source(lines)
        if simple not in text:
            continue
        for m in head.finditer(text):
            depth = 0
            end = -1
            for i in range(m.end() - 1, len(text)):
                if text[i] == "(":
                    depth += 1
                elif text[i] == ")":
                    depth -= 1
                    if depth == 0:
                        end = i
                        break
            if end < 0:
                continue
            params = text[m.end():end]
            if not params.strip():
                continue
            parts = _split_top_level(params)
            if index >= len(parts):
                return None
            name = parts[index].split("=")[0].split()[-1].strip().lstrip("@")
            return name or None
    return None


def _joined_source(lines: "list[str]") -> str:
    """把一个文件的源码行拼成一整串（保留换行，注释已剥）。用于跨行匹配。"""
    return "\n".join(_strip_cs_comments(line) for line in lines)


def _split_top_level(params: str) -> "list[str]":
    """按括号深度 0 的逗号切分形参列表。"""
    out: "list[str]" = []
    depth = 0
    cur: "list[str]" = []
    for ch in params:
        if ch in "([{<":
            depth += 1
        elif ch in ")]}>":
            depth -= 1
        if ch == "," and depth == 0:
            out.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    if cur:
        out.append("".join(cur))
    return out


def _component_field_is_read(lhs: str, sources: "dict[Path, list[str]]",
                             exclude_type: "str | None" = None) -> "Path | None":
    """`lhs` 这个组件字段在 scripts/** 里有没有**真正的读取点**。

    「读取点」= 该字段处于 `X.lhs` / `lhs.` / `lhs[` 位置，且**不是**本行自己的写入。
    字段名太泛（`Offset` / `RotationOffset` / `Damage`…）会造成误判，所以额外要求
    「除写入行之外至少还有一处」reads —— 只有写入没有读取 = 写了个没人用的字段。

    ★ **`exclude_type`（接收者类型限定，2026-11-12 补）**：同名字段长在不同结构体上是**两回事**。
      实测的确定例子：`ProjectileMotion.RangeMeters` 被 `ProjectileMotionSystem:191`
      读来做射程耗尽判定，而 `characters.xlsx/Weapons.RangeMeters` 写进的是
      `WeaponStats.RangeMeters`（`CharacterSession:1346`），该字段**全仓无人读**。
      两者都叫 RangeMeters；纯按名字判会把这一列判成"活列"，正好漏掉本轮要抓的死列。

      判据（机器可判）：读取行的接收者变量的**全部声明类型**里都不含 `exclude_type`
      ⇒ 这条读取与目标结构体无关，不计入。
      `_var_types_in` 从 `T name = …` 与形参 `in T name` 收集；变量名有多种声明类型时
      （如 `weapon` 在本仓有 5 种）保守当作"可能是目标类型"，**不排除** —— 宁可漏报，
      也不误伤活列。
    """
    write_sites: "set[tuple[Path, int]]" = set()
    read_sites: "list[tuple[Path, int]]" = []
    needle = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(lhs) + r"(?![A-Za-z0-9_])")
    var_types = _var_types_in(sources) if exclude_type else {}
    for path, lines in sources.items():
        for idx, line in enumerate(lines):
            code = _strip_cs_comments(line)
            if not needle.search(code):
                continue
            if _identifier_reads(code, lhs):
                if exclude_type and _read_by_excluded_type(code, lhs, var_types, exclude_type):
                    continue
                read_sites.append((path, idx))
            elif _ASSIGN_LHS_RE.search(code):
                write_sites.add((path, idx))
    # 至少一处读取，且读取点不全是「读进来又存回同名」的自我传递
    for path, idx in read_sites:
        if (path, idx) not in write_sites:
            return path
    return None


def _var_types_in(sources: "dict[Path, list[str]]") -> "dict[str, set[str]]":
    """收集「变量名 → 它在本仓里出现过的声明类型集合」。

    来源两种，都是机器可判的语法形状：
      · 局部声明 `WeaponStats weapon = …;` / `var x = new WeaponStats { … };`
      · 形参声明 `in MuzzleLaunch muzzle,` / `ProjectileMotion motion`
    同名变量在不同文件里可能是不同类型，所以值是**集合**；判定时保守处理：
    只有当某个变量名的所有声明类型都是 `exclude_type`（或不含目标类型）时才排除 ——
    宁可多算消费方（漏报），也不误伤活列（假红）。
    """
    decl = re.compile(
        r"(?<![A-Za-z0-9_])"
        r"(?P<type>[A-Z][A-Za-z0-9_]*)"
        r"\s+(?:in\s+)?(?P<name>[a-z_][A-Za-z0-9_]*)\s*(?=[=;,)\n])")
    # 本仓所有枚举名：先扫一遍 `enum X` 声明，采集结果里**剔除**枚举 ——
    # 否则 `ProjectileMotionKind motion = …` 这种枚举形参会让 `motion` 被记成
    # {ProjectileMotion, ProjectileMotionKind}，`exclude_type` 判据（"全部声明类型都不含目标"）
    # 就永远为假，`RangeMeters` 的误判也就永远修不掉（实测踩过）。
    enum_names = {
        m.group(1)
        for lines in sources.values()
        for line in lines
        for m in [re.search(r"(?<![A-Za-z0-9_])enum\s+([A-Za-z_][A-Za-z0-9_]*)",
                            _strip_cs_comments(line))]
        if m
    }
    out: "dict[str, set[str]]" = {}
    for lines in sources.values():
        for line in lines:
            code = _strip_cs_comments(line)
            for m in decl.finditer(code):
                type_name = m.group("type")
                if type_name in enum_names:
                    continue
                out.setdefault(m.group("name"), set()).add(type_name)
    return out


def _read_by_excluded_type(line: str, ident: str,
                           var_types: "dict[str, set[str]]", exclude_type: str) -> bool:
    """本行对 `ident` 的读取，接收者是否全都是 `exclude_type` 的实例。

    `motion.RangeMeters > 0f && motion.Traveled >= motion.RangeMeters`：
    接收者 `motion` 的声明类型是 `ProjectileMotion` → 与 `WeaponStats.RangeMeters` 无关 → 排除。
    若一行里既有排除类型的读、又有别的读，则**不算排除**（保守：宁可算活）。
    """
    saw_other = False
    saw_excluded = False
    for m in re.finditer(r"(?<![A-Za-z0-9_])(?P<recv>[A-Za-z_][A-Za-z0-9_]*)\s*\.\s*"
                         + re.escape(ident) + r"(?![A-Za-z0-9_])", line):
        recv = m.group("recv")
        types = var_types.get(recv)
        # 接收者的声明类型里含 `exclude_type` ⇒ 这条读取发生在「同名但无关」的结构体上，排除之。
        # 若变量名有多种声明类型（`weapon` 在本仓有 5 种），只要含 exclude_type 就排 ——
        # 宁可漏报（把真死列当活列），也不误伤活列（把活列判死会造成假红）。
        if types and exclude_type in types:
            saw_excluded = True
        else:
            saw_other = True
    return saw_excluded and not saw_other


def _key_ident_used(line: str, ident: str) -> bool:
    """形状 A2：常量名 `ident` 出现在 `_KEY_ARG_FUNCS` 里某个函数的**实参**位置。

    用于「列名被提成 `const string XxxColumn = "列名"` 之后，把常量名传给取值函数」的写法
    （`ParseFloatCellOr(row, ClusterWeightColumn, ClusterWeightDefault)`）。
    """
    for m in _CALL_RE.finditer(line):
        if not any(m.group(1) + "(" == fn for fn in _KEY_ARG_FUNCS):
            continue
        if re.search(r"(?<![A-Za-z0-9_])" + re.escape(ident) + r"(?![A-Za-z0-9_])", m.group(2)):
            return True
    return False


def _collect_script_sources(scripts_dir: Path) -> "dict[Path, list[str]]":
    """读 `scripts/**/*.cs` 全部源码行（含注释；判定时逐行剥注释），按文件分组。"""
    sources: "dict[Path, list[str]]" = {}
    if not scripts_dir.is_dir():
        return sources
    for path in sorted(scripts_dir.rglob("*.cs")):
        try:
            sources[path] = path.read_text(encoding="utf-8-sig").splitlines()
        except OSError:
            continue
    return sources


def _column_has_consumer(field: str, idents: "list[str]",
                         sources: "dict[Path, list[str]]",
                         exclude_type: "str | None" = None) -> "Path | None":
    """该列在 scripts/** 里是否存在至少一处消费方（形状 A / B / C / C'）；有则返回命中文件。"""
    key_needle = '"' + field + '"'
    # 形状 A 的间接写法：列名先赋给一个 `const string XxxColumn = "<列名>"`，再被 `row.Get(XxxColumn)` 用。
    # 这种情况字符串字面量本身不在取值函数的实参位置上，必须先把常量名找出来、当成「等价列名」。
    idents = list(idents)
    for path, lines in sources.items():
        for line in lines:
            m = _COLUMN_CONST_RE.search(_strip_cs_comments(line))
            if m and m.group(2) == field:
                idents.append(m.group(1))
    # 形状 C 的候选：(被写入的组件字段) —— 先收集，再统一去查下一跳
    pending_lhs: "list[str]" = []
    # 变量名 → 声明类型（只在需要排除「同名不同结构」时算一次，别在循环里反复扫全仓）
    var_types = _var_types_in(sources) if exclude_type is not None else {}
    for path, lines in sources.items():
        for line in lines:
            if key_needle not in line and not any(i in line for i in idents):
                continue
            code = _strip_cs_comments(line)
            # (A) 列名以字符串字面量当「取值函数」的实参
            if _key_literal_used(code, field):
                return path
            # (A2) 列名被提成常量后，常量名本身当了取值函数的实参：
            #      `ParseFloatCellOr(row, ClusterWeightColumn, …)`
            #      （判据：`XxxColumn` 这个标识符出现在 `_KEY_ARG_FUNCS` 里某个函数的实参位置）
            for i in idents:
                if i != field and _key_ident_used(code, i):
                    return path
            # (B) 列名（或同名成员）自己是接收者：`Damage.…` / `Damage[`
            #     ★ 也要受 `exclude_type` 约束：`motion.RangeMeters` 这种「同名但长在别的结构体上」
            #     的读取不能算本列的消费方（见 `SAME_NAME_OTHER_STRUCT` 的说明）。
            for i in idents:
                if not _identifier_reads(code, i):
                    continue
                if exclude_type is not None and _read_by_excluded_type(
                        code, i, var_types, exclude_type):
                    continue
                return path
            # (C) `obj.ident` 被转存进组件字段 —— 候选先攒着，下一跳再判
            #     ★ 同样受 `exclude_type` 约束：`bool rangeOver = motion.RangeMeters > 0f`
            #     里的 `motion` 是 ProjectileMotion，不是本表产出的结构体，
            #     不能把 `rangeOver` 当成「本列被转存进了一个有人读的字段」。
            for i in idents:
                if exclude_type is not None and _read_by_excluded_type(code, i, var_types, exclude_type):
                    continue
                pending_lhs.extend(_assign_targets(code, i))

        # (C') `obj.ident` 作为构造实参 —— 必须整文件匹配（构造调用/record 声明都跨行）
        text = _joined_source(lines)
        if any(i in text for i in idents):
            for i in idents:
                hit_path = _ctor_arg_consumed_in_file(text, i, sources)
                if hit_path is not None:
                    return hit_path

    # (C) 的下一跳：写进的那个组件字段，必须有一个「不是本行写入」的读取点。
    # 这一跳决定 `PelletsPerShot`（→ MuzzleLaunch.ProjectileCount，被 FireProjectileSkill 读）
    # 算活，而 `SpreadDegrees`（→ MuzzleLaunch.ProjectileCount 之外的 MuzzleLaunch.SpreadDegrees，
    # 无人读）算死 —— 两者上游写法完全一样，区别只在下游。
    for lhs in dict.fromkeys(pending_lhs):
        hit = _component_field_is_read(lhs, sources, exclude_type=exclude_type)
        if hit is not None:
            return hit
    return None


def check_dead_columns(report: Report, tables: "list[Table]",
                       scripts_dir: "Path | None" = None) -> None:
    """红线 13 的自动检查点：表里有非空数据、但 `scripts/**` 里没有任何读取方的列 = 死列。

    · 表清单**不需要硬编码** —— 调用方把这次读到的所有 `Table` 传进来即可，新加一张表自动被覆盖；
    · 列清单也**不需要硬编码** —— 每张表的全部列都会被检查，新加一列自动被覆盖；
    · 判据见本段开头的说明块（形状 A 字符串键 / 形状 B 标识符读取）；
    · 已经在 `DEAD_COLUMN_EXEMPTIONS` 里登记的列不报错，但会被**打印**出来（见 `_print_exemptions`）；
    · 豁免清单里若有表里已不存在的 「表/列」，直接报错 —— 防止清单腐烂成骗人的白名单。
    """
    scripts_dir = scripts_dir or (PROJECT_ROOT / "scripts")
    sources = _collect_script_sources(scripts_dir)
    if not sources:
        report.err("scripts/", "找不到任何 C# 源码：死列检查（红线 13）无法进行。"
                              "这不是「没问题」，而是「查不了」—— 必须修好路径再跑。")
        return

    seen_columns: "set[tuple[str, str, str]]" = set()

    for t in tables:
        # 哪些列真的有人填（全列空白的列不检查：那是「还没开始用」，不是「死数据列」）
        filled: "dict[str, int]" = {}
        for row, cells in t.rows:
            for field in t.fields:
                value = t.cell(cells, field)
                if not _blank(value):
                    filled.setdefault(field, row)

        for field in t.fields:
            if field not in filled:
                continue
            key = (t.file, t.name, field)
            seen_columns.add(key)

            idents = COLUMN_IDENTIFIER_OVERRIDES.get((t.file, field), [field])
            exclude_type = SAME_NAME_OTHER_STRUCT.get((t.file, t.name, field))
            if _column_has_consumer(field, idents, sources, exclude_type) is not None:
                report.ok()
                continue

            if key in DEAD_COLUMN_EXEMPTIONS:
                report.ok()
                continue

            first_row = filled[field]
            col = t.col(field)
            report.cell(t.file, t.name, first_row, col, "", field,
                        f"死数据列（红线 13）：本列有非空数据（首次出现在第 {first_row} 行），"
                        f"但 scripts/ 下没有任何代码**读取**它。\n"
                        f"          判据（两种形状任一成立即算有消费方）：\n"
                        f"            A 字符串键：`Rule(row, \"{field}\")` / `ParseIntCell(row, \"{field}\")` "
                        f"这类「字符串字面量当列名取数」的实参；\n"
                        f"            B 标识符读取：{', '.join(idents)} 出现在读取位置（成员访问 `.` / 索引 `[`），"
                        f"声明 / 赋值 / 构造位置实参都不算。\n"
                        f"          三条出路任选其一：① 补上运行期读取方；"
                        f"② 把这一列从表里删掉（生成器 COLUMNS 同步删）；"
                        f"③ 确认本轮不修，就登记进 validate_content_xlsx.py 的 "
                        f"DEAD_COLUMN_EXEMPTIONS（必须写清「为什么暂时没有消费方」+「预计由哪个任务补」）。")

    # 反查：豁免清单里不能有「表里已不存在」的条目（防止清单腐烂）
    for (file, sheet, field) in sorted(DEAD_COLUMN_EXEMPTIONS):
        key = (file, sheet, field)
        if key in seen_columns:
            continue
        report.err(f"{file}/{sheet}",
                   f"DEAD_COLUMN_EXEMPTIONS 里有已失效的豁免：列「{field}」在本表里不存在或全列空白。"
                   f"请从 validate_content_xlsx.py 的豁免清单删掉这条 —— "
                   f"一张会腐烂的白名单比没有白名单更危险。")


# ════════════════════════════════════════════════════════════════════════════
# 5.5 元检查：枚举族「登记了却没校验」（红线 14，t11）
# ════════════════════════════════════════════════════════════════════════════
#
# ── 扫描口径（这几行就是「以后怎么重跑这个扫描」的全部内容）───────────────────
#
# 要查的病：一个枚举族**被声明为白名单**，但**从来没有值真的走过那条白名单**。
# 它有两种长相，对应两道证据：
#
#   【证据一 · 静态】AST 真的数一遍 `as_enum(...)` 的调用点。
#     判据：源码里必须存在 `as_enum(<7 个实参>, "族名")` 形状的调用（族名是字符串字面量第 7 实参）。
#     为什么不用 grep：grep 分不清「定义」与「使用」（`def as_enum(` 本身也命中），
#     也数不出某个族到底有几处；t10 那次 grep `ShotCooldown` 命中的全是注释。
#     为什么必须 AST：把 `as_enum(report, t, row, "Kind", ...)` 整行注释掉之后，
#     grep 照样命中（注释里也有这串字），AST 不会。
#
#   【证据二 · 运行期】本次运行里，那个族对应的表**真的被读到了**。
#     为什么光有证据一不够：`as_enum` 的调用点在 `validate_*` 里，而那些函数只有对应表
#     读成功后才被调用（读失败 → main 提前 return 或该函数跳过）。
#     「有一行调用代码」≠「这条校验今天真的跑过」——只查证据一会得到一个**永远为真的假检查**，
#     正是本任务明令禁止的东西。所以还要看 `ENUM_FAMILY_WIRED_BY_SHEET[族]` 里的表
#     在本次运行中是否都进了 `read_ok`。
#
#   两张「不是病但看着像」的表也要一并覆盖，否则检查会误报：
#     ① 生成器产出的表（`TABLE_GENERATORS`）：数据进 xlsx 之前已经过生成器的类型比对，
#        `_preview_generated_rows` 就是那道比对在本次运行里的复现 —— 跑通了就算接上线。
#     ② 合法走**另一条路径**的族（`ENUM_FAMILY_ALTERNATE_PATH`）：必须写明那条路径在哪。
#        登记项本身也要反查（腐烂检查）。
#
# 反向要求（同样重要，否则「检查通过」可能只是因为清单被改窄了）：
#   · `ENUMS` 里的每个族，必须**恰好**落在「ENUM_FAMILY_WIRED_BY_SHEET」或
#     「ENUM_FAMILY_ALTERNATE_PATH」之一里 —— 两边都不在 = 登记了没人管（报错）；
#     两边都在 = 台账自相矛盾（报错）。所以想把一个族从检查里摘掉，只能在
#     `ENUM_FAMILY_ALTERNATE_PATH` 里公开写明理由，不能悄悄漏掉。
#   · 台账里出现 `ENUMS` 里没有的族 = 台账腐烂（报错）。
#   · 代码里 `as_enum(..., "X")` 的 X 不在 `ENUMS` = 打错族名（报错）：
#     `allowed` 会变成 `[]`，`as_enum` 对空白名单是「任何非空值都不匹配」，表现是全线报错或全线放行。

_ENUM_FAMILY_ARG_INDEX = 6   # as_enum(report, t, row, field, key, v, enum_name)

# 生成器的「列定义」变量名：表名 → 变量。用来把 `enum:` 类型的列映射回它们的枚举族。
# gen_combat_xlsx.COLUMNS 是 dict[str, list[列]]；gen_characters_xlsx 用 ROWS（数据）+ 本模块的
# CHARACTERS_COLUMNS（列定义）。两边都要覆盖，否则「声明了 enum: 却没人校验」的列会漏网。
_GENERATOR_COLUMN_VARS = ("COLUMNS", "ROWS", "HEADER")


def _enum_families_in_columns() -> "dict[tuple[str, str], str]":
    """(表名, 列名) → 该列声明的枚举族。

    来源是**生成器的列定义**（唯一真源），而不是本模块里另外抄的一份：
    `CHARACTERS_COLUMNS` 是 characters.xlsx 的列定义（生成器不导出它的列清单）。
    """
    out: "dict[tuple[str, str], str]" = {}
    for sheet, cols in CHARACTERS_COLUMNS.items():
        for field, kind, _zh, _note in cols:
            m = re.fullmatch(r"enum:(\w+)", kind)
            if m:
                out[(f"{sheet}", field)] = m.group(1)
    for file, gen_path in TABLE_GENERATORS.items():
        if not gen_path.is_file():
            continue
        mod = _load_pipeline_module(gen_path)
        for var in _GENERATOR_COLUMN_VARS:
            spec = getattr(mod, var, None)
            if not isinstance(spec, dict):
                continue
            for sheet, cols in spec.items():
                if not isinstance(cols, (list, tuple)):
                    continue
                for col in cols:
                    if not (isinstance(col, (list, tuple)) and len(col) >= 2):
                        continue
                    field, kind = col[0], col[1]
                    if not (isinstance(field, str) and isinstance(kind, str)):
                        continue
                    m = re.fullmatch(r"enum:(\w+)", kind.strip())
                    if m:
                        out[(sheet, field)] = m.group(1)
    return out


def _load_pipeline_module(path: Path):
    """按文件路径 import 一个同目录脚本（不污染 sys.modules，可重复调用）。"""
    name = f"_pipeline_probe_{path.stem}"
    spec = importlib.util.spec_from_file_location(name, path)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"找不到 {path}")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def _as_enum_call_sites() -> "list[tuple[int, str]]":
    """AST 扫出本文件里所有 `as_enum(...)` 调用点 → [(行号, 枚举族名)]。

    族名不是字符串字面量时记作 ``"<非字面量>"`` 并单独报错：动态族名等于白名单不可审计。
    """
    tree = ast.parse(Path(__file__).read_text(encoding="utf-8-sig"))
    sites: "list[tuple[int, str]]" = []
    for node in ast.walk(tree):
        if not (isinstance(node, ast.Call) and isinstance(node.func, ast.Name)
                and node.func.id == "as_enum"):
            continue
        args = node.args
        if len(args) > _ENUM_FAMILY_ARG_INDEX and isinstance(args[_ENUM_FAMILY_ARG_INDEX], ast.Constant) \
                and isinstance(args[_ENUM_FAMILY_ARG_INDEX].value, str):
            sites.append((node.lineno, args[_ENUM_FAMILY_ARG_INDEX].value))
        else:
            sites.append((node.lineno, "<非字面量>"))
    return sites


def _preview_generated_rows(report: Report) -> "set[tuple[str, str]]":
    """对生成器的数据行做一次**内存预览比对**，返回「列类型真的被比对过」的 (表名, 列名)。

    为什么不写进 xlsx 再比对：本校验器必须能独立跑、不依赖先执行生成器（改了生成器忘了重建，
    读到的就是旧表）。预览直接用生成器内存里的数据，永远是当前真源。
    为什么生成器的这一路也要计数：`gen_*.py` 的数据行是**手写的 Python 字面量**，
    它们与 xlsx 之间的漂移，只有把两份都在手上才看得见。
    """
    checked: "set[tuple[str, str]]" = set()
    gen_path = PIPELINE_DIR / "gen_characters_xlsx.py"
    mod = _load_pipeline_module(gen_path)
    sheets = getattr(mod, "SHEETS", None)
    if not isinstance(sheets, dict) or not sheets:
        # SHEETS 只在 main() 运行时才被填（它登记的是 main 里的调用实参），所以这里驱动一遍。
        # 写到临时目录：读真源，但不碰真表。
        with tempfile.TemporaryDirectory() as td:
            mod.main(Path(td) / "characters.preview.xlsx")
        sheets = getattr(mod, "SHEETS", None)
    if not isinstance(sheets, dict) or not sheets:
        # 取不到 = 查不了。明确报错，绝不静默跳过（否则这条检查会悄悄变成永远为真）。
        report.err("tools/data_pipeline/gen_characters_xlsx.py",
                   "生成器跑完一遍 main() 后仍然没有 SHEETS（表名 → (列定义, 数据行)），"
                   "枚举列覆盖检查无法进行。这不是「没问题」，而是「查不了」—— "
                   "请在生成器的 sheet() 里登记。")
        return checked

    for sheet, (cols, data) in sorted(sheets.items()):
        enum_cols = [(f, k) for f, k, *_ in cols if isinstance(k, str) and k.startswith("enum:")]
        if not enum_cols:
            continue
        index = {f: i for i, (f, *_rest) in enumerate(cols)}
        for ri, row in enumerate(data):
            excel_row = ri + FIRST_DATA_ROW    # 四行表头 + `#data` 标记行，1 基
            values = row if isinstance(row, (list, tuple)) else []
            key = _s(values[0]) if values else ""
            for field, kind in enum_cols:
                family = kind[len("enum:"):]
                i = index[field]
                raw = values[i] if i < len(values) else None
                if _blank(raw):
                    continue
                if family not in ENUMS:
                    report.cell(gen_path.name, sheet, excel_row, i + 1, key, field,
                                f"列类型声明为 enum:{family}，但这个枚举族没有登记进校验器 ENUMS —— "
                                f"生成器写出去的值没有任何白名单可依")
                    continue
                allowed = ENUMS[family]
                if _s(raw) not in allowed:
                    report.cell(gen_path.name, sheet, excel_row, i + 1, key, field,
                                f"「{_s(raw)}」不是 {family} 的成员"
                                f"（允许：{'/'.join(allowed)}）")
                else:
                    report.ok()
                checked.add((sheet, field))
    return checked


def check_enum_wiring(report: Report, tables: "list[Table]") -> None:
    """元检查：每个枚举族都必须真的被某条校验消费（见本节开头的扫描口径）。"""
    sites = _as_enum_call_sites()
    used_by_code: "dict[str, list[int]]" = {}
    for line, family in sites:
        used_by_code.setdefault(family, []).append(line)

    # ① 族名必须是字面量且已登记
    for line, family in sites:
        if family == "<非字面量>":
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"第 {line} 行的 as_enum 用了**非字面量**的枚举族名。"
                       f"动态族名让白名单不可审计，请改成字符串字面量。")
        elif family not in ENUMS:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"第 {line} 行的 as_enum 引用了未登记的枚举族「{family}」。"
                       f"as_enum 对空白名单是「任何非空值都不匹配」，等于全线报错或全线放行。")
        else:
            report.ok()

    # ② 台账不得腐烂：登记项必须真的存在
    for family in sorted(ENUM_FAMILY_WIRED_BY_SHEET):
        if family not in ENUMS:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"ENUM_FAMILY_WIRED_BY_SHEET 里登记了 ENUMS 中不存在的族「{family}」——"
                       f"台账腐烂，请删掉这一条。")
    for family in sorted(ENUM_FAMILY_ALTERNATE_PATH):
        if family not in ENUMS:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"ENUM_FAMILY_ALTERNATE_PATH 里登记了 ENUMS 中不存在的族「{family}」——"
                       f"台账腐烂，请删掉这一条。")
        if family in ENUM_FAMILY_WIRED_BY_SHEET:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"族「{family}」同时登记在 ENUM_FAMILY_WIRED_BY_SHEET 与 "
                       f"ENUM_FAMILY_ALTERNATE_PATH —— 两条台账自相矛盾。")

    # ③ 本次运行里真正读到过的表
    read_ok = {(t.name, t.generated) for t in tables}

    def _sheet_reached(sheet: str) -> bool:
        return any(name == sheet for (name, _gen) in read_ok)

    # ④ 逐个族验收
    for family in sorted(ENUMS):
        in_wired = family in ENUM_FAMILY_WIRED_BY_SHEET
        in_alt = family in ENUM_FAMILY_ALTERNATE_PATH

        if not in_wired and not in_alt:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"枚举族「{family}」登记在 ENUMS 里，但**既没有任何 as_enum 调用点，"
                       f"也没有登记替代路径** —— 这就是「白名单登记了却没生效」（红线 14）。"
                       f"两条出路：① 让它真的被校验（在对应 validate_* 里加 as_enum 调用，"
                       f"再把族登记进 ENUM_FAMILY_WIRED_BY_SHEET）；"
                       f"② 若它确实走别的校验路径，登记进 ENUM_FAMILY_ALTERNATE_PATH 并写明路径在哪。")
            continue

        if in_alt:
            if not used_by_code:
                pass
            report.ok()
            continue

        lines = used_by_code.get(family, [])
        if not lines:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"枚举族「{family}」在 ENUM_FAMILY_WIRED_BY_SHEET 里声称有人校验，"
                       f"但本文件里**找不到任何 `as_enum(..., \"{family}\")` 调用点** —— "
                       f"白名单登记了却没生效（红线 14）。要么补上调用，要么把它从台账里删掉。")
            continue

        sheets = ENUM_FAMILY_WIRED_BY_SHEET[family]
        missing = sorted(s for s in sheets if not _sheet_reached(s))
        if missing:
            report.err("tools/data_pipeline/validate_content_xlsx.py",
                       f"枚举族「{family}」声称由表 {sorted(sheets)} 校验，"
                       f"但本次运行只读到 {sorted({n for (n, _g) in read_ok})}，"
                       f"表 {missing} 没被读到 —— 那条 as_enum 今天根本没跑。"
                       f"「有调用代码」不等于「校验真的跑了」。")
            continue
        report.ok()

    # ⑤ 反向：声明了 enum: 的列必须落在一个「登记了族」且「本次真的被验证」的族上
    declared = _enum_families_in_columns()
    previewed = _preview_generated_rows(report)
    for (sheet, field), family in sorted(declared.items()):
        if family not in ENUMS:
            report.err(f"{sheet} 第2行",
                       f"列「{field}」类型声明为 enum:{family}，但该族没登记进 ENUMS。")
            continue
        reached = (family in ENUM_FAMILY_ALTERNATE_PATH
                   or (family in ENUM_FAMILY_WIRED_BY_SHEET
                       and all(_sheet_reached(s) for s in ENUM_FAMILY_WIRED_BY_SHEET[family]))
                   or (sheet, field) in previewed)
        if not reached:
            report.err(f"{sheet} 第2行",
                       f"列「{field}」声明为 enum:{family}，但这个枚举族本次**没有任何一条校验跑过**；"
                       f"也没有出现在生成器预览比对里（{sorted(previewed)}）。"
                       f"枚举列没人查 = 表头那句话没生效。")
        else:
            report.ok()


# ════════════════════════════════════════════════════════════════════════════
# 6. 主流程
# ════════════════════════════════════════════════════════════════════════════

def load_columns():
    """从生成器 import 列清单（唯一来源），避免「生成器列」「校验器列」两处漂移。"""
    spec = importlib.util.spec_from_file_location(
        "gen_combat_xlsx", PIPELINE_DIR / "gen_combat_xlsx.py")
    if spec is None or spec.loader is None:
        raise RuntimeError("找不到 tools/data_pipeline/gen_combat_xlsx.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def check_sheet_names(report: Report, path: Path) -> None:
    """每张 Sheet 都必须登记过，_Meta 必须在（文档里没有第五种主题文件）。"""
    file = path.name
    wanted = SHEETS_OF_FILE.get(file)
    if wanted is None:
        report.err(file, "未登记的 Excel 主题文件（docs/architecture/ARCHITECTURE.md §4.3 只有 "
                         "characters/combat/presentation/progression 四个主题文件）")
        return
    wb = load_workbook(path, read_only=True, data_only=True)
    names = list(wb.sheetnames)
    wb.close()
    for name in wanted:
        if name not in names:
            report.err(f"{file}", f"缺少 Sheet「{name}」（Sheet 名 = 表名）")
        else:
            report.ok()
    extra = [n for n in names if n not in wanted]
    if extra:
        report.err(f"{file}", f"出现未登记的 Sheet {extra}（新表必须先登记进 ARCHITECTURE §4.3 与本校验器）")


def check_meta(report: Report, path: Path, expected_version: int) -> None:
    file = path.name
    wb = load_workbook(path, data_only=True)
    if "_Meta" not in wb.sheetnames:
        return  # 已由 check_sheet_names 报过
    ws = wb["_Meta"]
    kv: "dict[str, object]" = {}
    for row in ws.iter_rows(min_row=2, max_col=2, values_only=True):
        if row and row[0]:
            kv[_s(row[0])] = row[1]
    for required in ("SchemaVersion", "Owner", "Source"):
        if required not in kv:
            report.err(f"{file}/_Meta", f"缺少键「{required}」")
        else:
            report.ok()
    if "SchemaVersion" in kv:
        try:
            v = int(kv["SchemaVersion"])
        except (TypeError, ValueError):
            report.err(f"{file}/_Meta", f"SchemaVersion 必须是整数，实际 {kv['SchemaVersion']!r}")
            return
        if v != expected_version:
            report.err(f"{file}/_Meta",
                       f"SchemaVersion = {v}，管线期望 {expected_version}"
                       f"（版本不符必须显式升级并同步 C# SchemaVersions）")
        else:
            report.ok()


def _l10n_namespace(key: str) -> str:
    """给 key 分命名空间，决定「同名中文」要不要报提醒。

    `tag.*` → 标签（同名 = 玩家真分不清）
    `actor./item./proj./fx.*` → 物件（同名 = 两张卡长得一样）
    裸标识（枚举名）→ 枚举（与标签同名是正常的，如 Pierce 与 tag.pierce 都叫"穿透"）
    """
    for p in ("tag.", "actor.", "item.", "proj.", "fx."):
        if key.startswith(p):
            return "object" if p != "tag." else "tag"
    return "enum"


def validate_l10n(report: Report, path: Path,
                  referenced: "dict[str, str]") -> None:
    """校验 `l10n.xlsx`：中文名唯一、非空、且**覆盖所有被引用的 key**。

    这张表很容易出两类静默问题：
      · `Key` 重复 —— openpyxl 建字典时后一条覆盖前一条，图鉴会显示其中一个，没人发现；
      · 中文名留空 / 只填空格 —— 图鉴退化成显示英文 key，看起来「像还没做」而不是「填错了」。

    `referenced` = {key: 谁引用它}，用来报「缺中文名」时告诉策划到底缺哪条。
    """
    file = path.name
    if not path.exists():
        report.err(file, "缺少 l10n.xlsx（全项目中文名真源；图鉴与游戏 UI 都读它）")
        return
    t = read_sheet(report, path, "L10n", L10N_COLUMNS)
    if t is None:
        return

    seen: "dict[str, int]" = {}
    zh_owner: "dict[str, str]" = {}   # 中文名 → 第一次占用它的 key
    for row, cell in t.rows:
        key = _s(t_cell(t, cell, "Key"))
        zh = _s(t_cell(t, cell, "Zh"))
        if not key:
            continue
        if key in seen:
            report.err(f"{file}/L10n 第{row}行", f"「Key」重复：{key}（首次出现在第 {seen[key]} 行）")
        else:
            seen[key] = row
            report.ok()
        if not zh.strip():
            report.err(f"{file}/L10n 第{row}行", f"「Zh」为空：{key}（不会显示名，图鉴会退回英文 key）")
        else:
            report.ok()
        # 中文名重名：只在**同一命名空间内**才算问题。
        #   · 标签之间同名 → 玩家真的分不清（两个"近战"）
        #   · 枚举与标签同名 → 正常且必要（Pierce 与 tag.pierce 都该叫"穿透"）
        #   · 物件同名 → 两张卡片名字一样（两个"制式手枪"）
        # 所以按命名空间分桶，不同桶之间不比较。
        ns = _l10n_namespace(key)
        if zh:
            owner_key = zh_owner.get(zh)
            if owner_key is not None and _l10n_namespace(owner_key) == ns:
                report.warn(f"{file}/L10n 第{row}行",
                            f"中文名「{zh}」与 {owner_key} 相同（同一类命名空间里重名，玩家会分不清）")
            elif owner_key is None:
                zh_owner[zh] = key
        # 中文名里混进英文 id 写法，多半是复制粘贴没改
        if zh and re.fullmatch(r"[A-Za-z0-9_.]+", zh):
            report.warn(f"{file}/L10n 第{row}行",
                        f"中文名「{zh}」看起来仍是英文标识，是否忘了翻译")

    # ── 覆盖性：被引用的 key 必须都有中文名 ──
    for key in sorted(referenced):
        if key not in seen:
            report.err(f"{file}/L10n", f"缺少中文名：{key}（被 {referenced[key]} 引用）")
        else:
            report.ok()


def collect_l10n_refs(combat: Path, chars: Path) -> "dict[str, str]":
    """扫出「图鉴与 UI 会显示、因此必须有中文名」的全部 key。

    只收**确定会显示**的：DisplayKey 与 Tags.TagId。枚举名与人物武器 id 由图鉴的
    `l10n.missing` 记账兜底（那两者是软引用，加一个新枚举不该让构建失败）。
    """
    refs: "dict[str, str]" = {}
    wb = load_workbook(combat, data_only=True)

    def hdr_of(ws) -> "dict[str, int]":
        return {_s(ws.cell(row=1, column=c).value): c
                for c in range(1, ws.max_column + 1) if ws.cell(row=1, column=c).value}

    if "Objects" in wb.sheetnames:
        ws = wb["Objects"]
        hdr = hdr_of(ws)
        if "DisplayKey" in hdr:
            for r in range(6, ws.max_row + 1):
                dk = _s(ws.cell(row=r, column=hdr["DisplayKey"]).value)
                if dk:
                    refs.setdefault(dk, f"Objects.{_s(ws.cell(row=r, column=hdr.get('Id', 1)).value)}")

    if "Tags" in wb.sheetnames:
        ws = wb["Tags"]
        hdr = hdr_of(ws)
        if "TagId" in hdr:
            for r in range(6, ws.max_row + 1):
                tid = _s(ws.cell(row=r, column=hdr["TagId"]).value)
                if tid:
                    refs.setdefault(tid, f"Tags.{tid}")

    wb2 = load_workbook(chars, data_only=True)
    if "Characters" in wb2.sheetnames:
        ws = wb2["Characters"]
        hdr = hdr_of(ws)
        if "Id" in hdr:
            for r in range(6, ws.max_row + 1):
                cid = _s(ws.cell(row=r, column=hdr["Id"]).value)
                if not cid:
                    continue
                dk = _s(ws.cell(row=r, column=hdr["DisplayKey"]).value) if "DisplayKey" in hdr else ""
                # 人物表里 DisplayKey 可能为空 → 按约定回退查 actor.<Id>
                refs.setdefault(dk or f"actor.{cid}", f"Characters.{cid}")
    return refs


def _split_affixes(v) -> "list[str]":
    """Affixes 列是逗号分隔的 AffixId 列表；空串 = 没有词条。"""
    return [p.strip() for p in _s(v).split(",") if p.strip()]


def validate_progression(report: Report, affix_t: Table, affixlink_t: Table,
                         relic_t: Table, levelup_t: Table, equip_t: Table,
                         tag_ids: "set[str]", object_ids: "set[str]",
                         weapon_ids: "set[str] | dict[str, object]",
                         character_weapon_ids: "set[str] | dict[str, object] | None",
                         projectile_ids: "set[str]") -> None:
    """progression.xlsx：一张统一词条表 + AffixLinks + 三个组装表。

    统一词条按 ActionKind 分两类，同一行只能属于一类：
      · ModifyStat + Trigger=Passive：被动属性增量。StatId 必填、Value 必须是字面量数值、
        Target/ConditionTags 必须为空、CooldownSeconds=0、MaxTriggers=-1。
      · SpawnActor/SpawnProjectile/Heal/Knockback + Trigger=OnHit/OnExpire：行为词条。
        StatId 必须为空；Spawn* 的 Target 必须闭合到 Objects；Value 用规则值；
        CooldownSeconds>=0、MaxTriggers>=-1。
    Relics/LevelUps/Equipments 与 AffixLinks 只能引用 ModifyStat 词条。

    外键口径：`AffixLinks.OwnerKind=Weapon` 的 OwnerId 是 **combat 契约武器**（Projectiles/Weapons 同源），
    而 `Equipments.WeaponId` 自 T150 起指向 **characters.xlsx/Weapons.Id**（武器真源在人物表）。
    """
    affix_kind: "dict[str, str]" = {}
    for row, cells in affix_t.rows:
        key = _s(affix_t.cell(cells, "AffixId"))
        if not key:
            report.cell(affix_t.file, affix_t.name, row, affix_t.col("AffixId"), "",
                        "AffixId", "必填，不能为空")
            continue
        as_id(report, affix_t, row, "AffixId", key)
        if key in affix_kind:
            report.cell(affix_t.file, affix_t.name, row, affix_t.col("AffixId"), key,
                        "AffixId", "AffixId 重复")
        affix_kind[key] = ""

        as_string(report, affix_t, row, "DisplayKey", key, affix_t.cell(cells, "DisplayKey"))

        action = as_enum(report, affix_t, row, "ActionKind", key,
                         affix_t.cell(cells, "ActionKind"), "AffixAction")
        trigger = as_enum(report, affix_t, row, "Trigger", key,
                          affix_t.cell(cells, "Trigger"), "AffixTrigger")
        stat_raw = _s(affix_t.cell(cells, "StatId"))
        target = _s(affix_t.cell(cells, "Target"))
        cond_raw = _s(affix_t.cell(cells, "ConditionTags"))

        if action == "ModifyStat":
            affix_kind[key] = "ModifyStat"
            if trigger != "Passive":
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("Trigger"), key,
                            "Trigger", "ActionKind=ModifyStat 的 Trigger 必须是 Passive")
            if not stat_raw:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("StatId"), key,
                            "StatId", "ActionKind=ModifyStat 时 StatId 必填（且不能是 None）")
            else:
                as_enum(report, affix_t, row, "StatId", key, stat_raw, "StatId")
            as_float(report, affix_t, row, "Value", key,
                     affix_t.cell(cells, "Value"), required=True)
            if target:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("Target"), key,
                            "Target", "ActionKind=ModifyStat 时 Target 必须为空")
            if cond_raw:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("ConditionTags"), key,
                            "ConditionTags", "ActionKind=ModifyStat 时 ConditionTags 必须为空")
            cd = as_float(report, affix_t, row, "CooldownSeconds", key,
                          affix_t.cell(cells, "CooldownSeconds"), required=True)
            if cd is not None and cd != 0:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("CooldownSeconds"), key,
                            "CooldownSeconds", f"ActionKind=ModifyStat 时冷却必须为 0，实际 {cd:g}")
            elif cd is not None:
                report.ok()
            mt = as_int(report, affix_t, row, "MaxTriggers", key,
                        affix_t.cell(cells, "MaxTriggers"), required=True)
            if mt is not None and mt != -1:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("MaxTriggers"), key,
                            "MaxTriggers", f"ActionKind=ModifyStat 时 MaxTriggers 必须为 -1，实际 {mt}")
            elif mt is not None:
                report.ok()
            as_int(report, affix_t, row, "Priority", key,
                   affix_t.cell(cells, "Priority"), required=True)

        elif action in ("SpawnActor", "SpawnProjectile", "Heal", "Knockback"):
            affix_kind[key] = "Behavior"
            if trigger not in ("OnHit", "OnExpire"):
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("Trigger"), key,
                            "Trigger", "行为动作的 Trigger 必须是 OnHit 或 OnExpire")
            if stat_raw:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("StatId"), key,
                            "StatId", "只有 ActionKind=ModifyStat 能填 StatId")
            if cond_raw:
                for tag in [p.strip() for p in cond_raw.split(",") if p.strip()]:
                    if tag not in tag_ids:
                        hint = _suggest(tag, tag_ids)
                        report.cell(affix_t.file, affix_t.name, row, affix_t.col("ConditionTags"), key,
                                    "ConditionTags",
                                    f"条件标签「{tag}」不存在于 Tags 表"
                                    + (f"（是否想写 {hint}?）" if hint else ""))
                    else:
                        report.ok()

            value = affix_t.cell(cells, "Value")
            if action in ("SpawnActor", "SpawnProjectile"):
                if not target:
                    report.cell(affix_t.file, affix_t.name, row, affix_t.col("Target"), key,
                                "Target", f"ActionKind={action} 时 Target 必填，必须指向 Objects.Id")
                elif target not in object_ids:
                    hint = _suggest(target, object_ids)
                    report.cell(affix_t.file, affix_t.name, row, affix_t.col("Target"), key,
                                "Target", f"Target「{target}」不存在于 Objects.Id"
                                + (f"（是否想写 {hint}?）" if hint else ""))
                else:
                    report.ok()
                if not _blank(value):
                    check_rule_cell(report, affix_t, row, "Value", key, value, tag_ids)
            else:
                if target:
                    report.cell(affix_t.file, affix_t.name, row, affix_t.col("Target"), key,
                                "Target", f"ActionKind={action} 时 Target 必须为空")
                check_rule_cell(report, affix_t, row, "Value", key, value, tag_ids)

            cd = as_float(report, affix_t, row, "CooldownSeconds", key,
                          affix_t.cell(cells, "CooldownSeconds"), required=True)
            if cd is not None and cd < 0:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("CooldownSeconds"), key,
                            "CooldownSeconds", f"冷却必须 >= 0（0 = 每次都触发），实际 {cd:g}")
            elif cd is not None:
                report.ok()
            mt = as_int(report, affix_t, row, "MaxTriggers", key,
                        affix_t.cell(cells, "MaxTriggers"), required=True)
            if mt is not None and mt < -1:
                report.cell(affix_t.file, affix_t.name, row, affix_t.col("MaxTriggers"), key,
                            "MaxTriggers", f"必须 >= -1（-1 = 无限），实际 {mt}")
            elif mt is not None:
                report.ok()
            as_int(report, affix_t, row, "Priority", key,
                   affix_t.cell(cells, "Priority"), required=True)

        as_string(report, affix_t, row, "Note", key, affix_t.cell(cells, "Note"))

    # ── AffixLinks：宿主/槽位/词条外键；只能挂行为词条 ──
    used: "dict[tuple[str, str, int], int]" = {}
    counts: "dict[tuple[str, str], int]" = {}
    for row, cells in affixlink_t.rows:
        owner_id = _s(affixlink_t.cell(cells, "OwnerId"))
        raw_kind = _s(affixlink_t.cell(cells, "OwnerKind"))
        if not raw_kind:
            report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("OwnerKind"), owner_id,
                        "OwnerKind", "必填，不能为空")
        owner_kind = as_enum(report, affixlink_t, row, "OwnerKind", "",
                             affixlink_t.cell(cells, "OwnerKind"), "AffixOwnerKind")
        if not owner_id:
            report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("OwnerId"), "",
                        "OwnerId", "必填，不能为空")
        elif owner_kind == "Projectile" and owner_id not in projectile_ids:
            hint = _suggest(owner_id, projectile_ids)
            report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("OwnerId"), owner_id,
                        "OwnerId", f"Projectile 宿主「{owner_id}」不存在于 Projectiles.Id"
                        + (f"（是否想写 {hint}?）" if hint else ""))
        elif owner_kind == "Weapon" and owner_id not in weapon_ids:
            hint = _suggest(owner_id, weapon_ids)
            report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("OwnerId"), owner_id,
                        "OwnerId", f"Weapon 宿主「{owner_id}」不存在于 Weapons.Id"
                        + (f"（是否想写 {hint}?）" if hint else ""))
        elif owner_id:
            report.ok()

        slot = as_int(report, affixlink_t, row, "Slot", owner_id,
                      affixlink_t.cell(cells, "Slot"), required=True)
        if slot is not None:
            if slot < 0 or slot > 3:
                report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("Slot"), owner_id,
                            "Slot", f"Slot 必须在 0..3（定长 4 槽），实际 {slot}")
            key = (owner_kind or "", owner_id, slot)
            if key in used:
                report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("Slot"), owner_id,
                            "Slot", f"同一宿主「{owner_id}」的 Slot {slot} 重复（第 {used[key]} 行已出现）")
            else:
                used[key] = row
                report.ok()
            ckey = (owner_kind or "", owner_id)
            counts[ckey] = counts.get(ckey, 0) + 1

        affix_id = _s(affixlink_t.cell(cells, "AffixId"))
        if affix_id and affix_kind.get(affix_id) == "ModifyStat":
            report.cell(affixlink_t.file, affixlink_t.name, row, affixlink_t.col("AffixId"), affix_id,
                        "AffixId",
                        f"词条「{affix_id}」是 ModifyStat（被动属性增量），由数值折叠消费，"
                        "不能挂到行为宿主（AffixLinks 只能指向行为词条）")
        else:
            as_ref(report, affixlink_t, row, "AffixId", owner_id,
                   affixlink_t.cell(cells, "AffixId"), affix_kind, "Affixes", required=True)
        as_string(report, affixlink_t, row, "Note", owner_id, affixlink_t.cell(cells, "Note"))

    for (kind, owner), n in sorted(counts.items()):
        if n > 4:
            report.err(f"{affixlink_t.file}/{affixlink_t.name}",
                       f"宿主 {kind}「{owner}」挂了 {n} 条词条，超过每 owner 最多 4 条")

    # ── Relics / LevelUps / Equipments：只能引用 ModifyStat 词条 ──
    for t in (relic_t, levelup_t, equip_t):
        seen: "dict[str, int]" = {}
        for row, cells in t.rows:
            key = _s(t.cell(cells, "Id"))
            if not key:
                report.cell(t.file, t.name, row, t.col("Id"), "", "Id", "必填，不能为空")
                continue
            as_id(report, t, row, "Id", key)
            if key in seen:
                report.cell(t.file, t.name, row, t.col("Id"), key, "Id",
                            f"Id 重复（第 {seen[key]} 行已出现）")
            else:
                seen[key] = row
                report.ok()

            affixes = _split_affixes(t.cell(cells, "Affixes"))
            for affix_id in affixes:
                if affix_id not in affix_kind:
                    report.cell(t.file, t.name, row, t.col("Affixes"), key, "Affixes",
                                f"引用的词条「{affix_id}」在 Affixes.AffixId 里不存在")
                elif affix_kind[affix_id] != "ModifyStat":
                    report.cell(t.file, t.name, row, t.col("Affixes"), key, "Affixes",
                                f"词条「{affix_id}」是行为词条（ActionKind != ModifyStat），"
                                "不能被遗物/升级/装备引用（被动折叠只接受 ModifyStat 词条）")
                else:
                    report.ok()

            if t is levelup_t:
                as_float(report, t, row, "Weight", key,
                         t.cell(cells, "Weight"), required=True)
            if t is equip_t:
                as_ref(report, t, row, "WeaponId", key,
                       t.cell(cells, "WeaponId"), character_weapon_ids,
                       "characters.xlsx/Weapons.Id", required=True)


def main(argv: "list[str]") -> int:
    report = Report()
    gen = load_columns()
    combat_path = EXCEL_DIR / "combat.xlsx"
    chars_path = EXCEL_DIR / "characters.xlsx"
    progression_path = EXCEL_DIR / "progression.xlsx"

    if not combat_path.exists():
        print(f"[错误] 找不到 {combat_path}；请先运行 tools/data_pipeline/gen_combat_xlsx.py",
              file=sys.stderr)
        return 1
    if not chars_path.exists():
        print(f"[错误] 找不到 {chars_path}", file=sys.stderr)
        return 1
    if not progression_path.exists():
        print(f"[错误] 找不到 {progression_path}；"
              f"请先运行 tools/data_pipeline/gen_progression_xlsx.py", file=sys.stderr)
        return 1

    for path in (combat_path, chars_path, progression_path):
        check_sheet_names(report, path)
        check_meta(report, path, SCHEMA_VERSIONS.get(path.name, gen.SCHEMA_VERSION))

    # ── l10n.xlsx：中文名（图鉴与游戏 UI 的唯一真源）──
    # 覆盖性检查放在最后做：需要先知道 combat/characters 里引用了哪些 key。
    l10n_path = EXCEL_DIR / "l10n.xlsx"
    l10n_refs = collect_l10n_refs(combat_path, chars_path)

    # ── combat.xlsx ──
    tags_t = read_sheet(report, combat_path, "Tags", gen.COLUMNS["Tags"])
    obj_t = read_sheet(report, combat_path, "Objects", gen.COLUMNS["Objects"])
    w_t = read_sheet(report, combat_path, "Weapons", gen.COLUMNS["Weapons"])
    e_t = read_sheet(report, combat_path, "Effects", gen.COLUMNS["Effects"])
    p_t = read_sheet(report, combat_path, "Projectiles", gen.COLUMNS["Projectiles"])
    csp_t = read_sheet(report, combat_path, "StatPacks", gen.COLUMNS["StatPacks"])
    cvp_t = read_sheet(report, combat_path, "VisualPacks", gen.COLUMNS["VisualPacks"])

    # ── characters.xlsx（向后兼容：四个业务 Sheet 一起校验）──
    ct_t = read_sheet(report, chars_path, "Characters", CHARACTERS_COLUMNS["Characters"])
    chsp_t = read_sheet(report, chars_path, "StatPacks", CHARACTERS_COLUMNS["StatPacks"])
    sl_t = read_sheet(report, chars_path, "SkillLoads", CHARACTERS_COLUMNS["SkillLoads"])

    # ── progression.xlsx（词条 → 遗物 / 升级 / 装备；列定义从生成器 import）──
    prog_cols = _load_pipeline_module(PIPELINE_DIR / "gen_progression_xlsx.py").COLUMNS
    affix_t = read_sheet(report, progression_path, "Affixes", prog_cols["Affixes"])
    al_t = read_sheet(report, progression_path, "AffixLinks", prog_cols["AffixLinks"])
    relic_t = read_sheet(report, progression_path, "Relics", prog_cols["Relics"])
    levelup_t = read_sheet(report, progression_path, "LevelUps", prog_cols["LevelUps"])
    equip_t = read_sheet(report, progression_path, "Equipments", prog_cols["Equipments"])

    # v4 结构表：read_sheet 已覆盖「列集合 + 类型 + 枚举」，这里再确认 Id 合法
    chars_vp_t = None
    chars_cam_t = None
    chars_w_t = None
    chars_asm_t = None
    chars_va_t = None
    chars_in_t = None
    for name in ("Assemblies", "VariantAssembly", "VisualPacks", "CameraPacks", "InputPacks", "Weapons"):
        v4_t = read_sheet(report, chars_path, name, CHARACTERS_COLUMNS[name])
        if v4_t is not None:
            # VisualPacks 在下面单独走 validate_visual_packs（要查磁盘存在性 + Scale/TintHex）
            if name == "VisualPacks":
                chars_vp_t = v4_t
            elif name == "Weapons":
                chars_w_t = v4_t
                validate_structure_only(report, v4_t)
            elif name == "CameraPacks":
                # 镜头包除结构外还有手感参数的量纲约束（收敛速率 > 0 等）
                chars_cam_t = v4_t
                validate_structure_only(report, v4_t)
                validate_camera_packs(report, v4_t)
            else:
                if name == "Assemblies":
                    chars_asm_t = v4_t
                elif name == "VariantAssembly":
                    chars_va_t = v4_t
                elif name == "InputPacks":
                    chars_in_t = v4_t
                validate_structure_only(report, v4_t)

    # ── 外观包（两张同名同构表共用同一套校验器，含 ★ 模型路径磁盘存在性）──
    combat_vp_ids, combat_no_model = validate_visual_packs(report, cvp_t)
    chars_vp_ids, chars_no_model = validate_visual_packs(report, chars_vp_t)

    if any(t is None for t in (tags_t, obj_t, w_t, e_t, p_t, csp_t, ct_t, chsp_t, sl_t,
                               affix_t, al_t, relic_t, levelup_t, equip_t)):
        return _finish(report)

    tags = validate_tags(report, tags_t)
    tag_family = check_tag_families(report, tags_t)
    check_tag_tiers(report, tags_t)
    tag_group = {_s(c[0]): _s(t_cell(tags_t, c, "Group")) for _, c in tags_t.rows}
    obj_tag_map = {_s(c[0]): _tag_list(t_cell(obj_t, c, "Tags")) for _, c in obj_t.rows}

    validate_objects(report, obj_t, tags)
    # ★ T48：Effects 表（命中特效）。返回的 Id 集合供 Weapons.ImpactEffect 做外键闭合。
    effect_ids = validate_effects(report, e_t, obj_t, obj_tag_map, tag_group)
    weapon_ids = validate_weapons(report, w_t, obj_tag_map, tags, effect_ids)
    projectile_ids = validate_projectiles(report, p_t, obj_tag_map, tags)
    # ★ T153：一张统一词条表（ModifyStat 被动折叠 + 行为动作），并校验两个消费者各自的引用侧。
    # ★ T150：Equipments.WeaponId 的外键指向 characters.xlsx/Weapons.Id（武器真源在人物表）；
    #   AffixLinks 的 Weapon 宿主仍是 combat 契约武器，继续用上面刚建好的 weapon_ids。
    character_weapon_ids = chars_w_t.by_id if chars_w_t is not None else None
    validate_progression(report, affix_t, al_t, relic_t, levelup_t, equip_t,
                         set(tags), set(obj_tag_map), weapon_ids, character_weapon_ids,
                         projectile_ids)

    char_packs: "dict[str, dict[str, set[str]]]" = {}
    combat_packs: "dict[str, dict[str, set[str]]]" = {}
    validate_statpacks(report, csp_t, combat_packs)
    validate_statpacks(report, chsp_t, char_packs)
    # ★ T129：角色/怪物数值包必须是 StatId 全集的固定面（只查 characters.xlsx；
    #   combat.xlsx 的固定面由 Weapons/Projectiles 列表达）。
    check_statpack_surface(report, chsp_t)
    # ★ 受击反馈三件套成组存在性（t5）：两张表的数值包都要查 ——
    #   角色装配走 characters，物件/契约造人走 combat，任一侧漏配都会静默退化成 0。
    validate_hurt_feedback_group(report, csp_t, combat_packs)
    validate_hurt_feedback_group(report, chsp_t, char_packs)
    loadouts: "dict[str, set[str]]" = {}
    validate_skillloads(report, sl_t, loadouts,
                        chars_w_t.by_id if chars_w_t is not None else None,
                        p_t.by_id if p_t is not None else None)
    validate_characters(report, ct_t, char_packs, loadouts)
    # ★ 冲刺数值成组存在（t12）：任一 SkillLoads 行 Kind=dash ⇒ 其使用者的数值包
    #   必须有 DashSpeedMul 与 DashDuration 且 > 0。病历见 validate_dash_kit_stats 的 docstring。
    validate_dash_kit_stats(report, sl_t, ct_t, chsp_t, char_packs)
    # ★ T48：角色 Base 包的三抗 + 尸体延迟四件套。缺项运行期读成 0，
    #   而 0 在四项上都是合法值 —— 「没配」与「配成 0」不可区分（红线 15）。
    validate_character_base_resist_group(report, ct_t, chsp_t, csp_t, char_packs, combat_packs)

    # ── 跨表 ──
    weapon_obj = {_s(t_cell(w_t, c, "ObjectId")): r for r, c in w_t.rows
                  if _s(t_cell(w_t, c, "ObjectId"))}
    projectile_obj = {_s(t_cell(p_t, c, "ObjectId")): r for r, c in p_t.rows
                      if _s(t_cell(p_t, c, "ObjectId"))}
    check_object_refs(report, obj_t, weapon_ids, set(projectile_obj))
    # ★ 2026-11-11（captain 裁定 3）：characters.xlsx/Weapons.CombatWeaponId 的外键闭合。
    #   运行期武器数值的唯一真源是 combat.xlsx/Weapons；这一列是两表之间的关联键，
    #   查不到 = 断链（运行期会抛 ContentException），必须在建表期报出来。
    check_character_weapon_combat_ref(report, chars_w_t, weapon_ids)
    # ★ 2026-11-12：Weapons.ShotCooldown == 引用它的 SkillLoads 行 CooldownSeconds
    #   （两张表各自的表头都写了这句，此前一条都没查 —— 见 check_weapon_cooldown_matches_skillload 注释）
    if chars_w_t is not None and sl_t is not None:
        check_weapon_cooldown_matches_skillload(report, chars_w_t, sl_t)
    check_capabilities(report, obj_t, weapon_obj, projectile_obj)
    check_tag_axes_per_object(report, obj_t, tag_family)
    check_clusters(report, obj_t)
    check_object_visuals(report, obj_t, combat_vp_ids, chars_vp_ids,
                         combat_no_model | chars_no_model)
    check_reference_cycles(report, obj_t)
    check_object_statpacks(report, obj_t, char_packs, combat_packs)
    check_weapon_has_base_pack(report, w_t, obj_t, char_packs, combat_packs)
    check_projectile_has_base_pack(report, p_t, obj_t, char_packs, combat_packs)

    # ── l10n.xlsx：中文名（放最后，此时引用清单才完整）──
    validate_l10n(report, l10n_path, l10n_refs)

    # ── 死数据列（红线 13）──
    # 表清单 = 「本次读成功了的全部业务表」，**不硬编码**：新增一张表只要进了这个列表就自动被查，
    # 新增一列也一样。_Meta / l10n 这类纯元数据表不在其中（它们不是玩法数据）。
    dead_scan_tables: "list[Table]" = [
        t for t in (tags_t, obj_t, w_t, e_t, p_t, csp_t, cvp_t,
                    affix_t, al_t,
                    ct_t, chsp_t, sl_t, chars_vp_t, chars_cam_t, chars_w_t,
                    chars_asm_t, chars_va_t, chars_in_t)
        if t is not None
    ]
    check_dead_columns(report, dead_scan_tables)

    # ── 枚举族「登记了却没校验」（红线 14）──
    # 放在最后：此时所有表都读过了，才能回答「那条 as_enum 今天真的跑了吗」。
    check_enum_wiring(report, dead_scan_tables)

    return _finish(report)


def _print_exemptions() -> None:
    """把**整份**死列豁免清单逐条打印出来 —— 豁免是被看见的，不是被藏起来的。

    为什么每次运行都打全量而不是「只打本次命中的」：豁免清单是「已知债务台账」，
    读者需要一眼看到「现在总共有多少列没人读、各自欠哪个任务」，而不是只看到今天路过的那几条。
    最后一行固定是 `OK: …`（见 `_finish`），所以这段必须打在它之前。
    """
    if not DEAD_COLUMN_EXEMPTIONS:
        return
    print(f"[豁免] 死数据列豁免清单（共 {len(DEAD_COLUMN_EXEMPTIONS)} 列，"
          f"登记在 tools/data_pipeline/validate_content_xlsx.py 的 DEAD_COLUMN_EXEMPTIONS）：")
    for (file, sheet, field), (why, todo) in sorted(DEAD_COLUMN_EXEMPTIONS.items()):
        print(f"[豁免]   {file}/{sheet}.{field} —— 为什么暂时没有消费方：{why}；预计补齐：{todo}")


def _finish(report: Report) -> int:
    if report.errors:
        for e in report.errors:
            print(e)
        for w in report.warnings:
            print(w)
        _print_exemptions()
        print(f"共 {len(report.errors)} 个错误，构建中止（data/excel）")
        return 1
    # 提醒不中断构建，但一定要让策划看见。★ 先逐条列提醒，最后一行固定是 `OK: …`，
    # 这样 `... | Select-Object -Last 2` 之类的取尾用法永远拿到「提醒 + 结论」，不会被截断。
    for w in report.warnings:
        print(w)
    _print_exemptions()
    print(f"OK: {report.passes} 项检查通过")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

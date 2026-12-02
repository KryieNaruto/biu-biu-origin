"""编辑器控件与列语义的唯一声明点（外键 / 列表引用 / 颜色 / 枚举域）。

- 外键：单值 id，下拉选项取目标列现有值。
- 列表引用：英文逗号分隔的多值，不能做单值下拉。
- 颜色：``#RRGGBB`` 取色器，空 = 不染色。
- 枚举域**不手抄第二份**：从 ``validate_content_xlsx.py`` 的 ``ENUMS`` 字面量读取，
  运行期回填的空域（如 ``StatId``）由调用方回退为「该列现有值去重」。
"""
from __future__ import annotations

import ast
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
VALIDATOR = ROOT / "tools" / "data_pipeline" / "validate_content_xlsx.py"

#: 词条表的唯一真源位置；T153 会把它们迁到 progression.xlsx，届时只改这三行。
AFFIX_FILE = "progression"
AFFIX_DEFS_SHEET = "Affixes"
AFFIX_LINKS_SHEET = "AffixLinks"

#: (文件, Sheet, 列) -> [(目标文件, 目标 Sheet, 目标列), ...]
FOREIGN_KEYS = {
    # ── characters ────────────────────────────────────────────────
    ("characters", "Characters", "BasePackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "Characters", "GrowthPackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "Characters", "EquipmentPackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "Characters", "SkillLoadout"): [("characters", "SkillLoads", "LoadoutId")],
    ("characters", "VariantAssembly", "AssemblyId"): [("characters", "Assemblies", "Id")],
    ("characters", "VariantAssembly", "BasePackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "VariantAssembly", "GrowthPackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "VariantAssembly", "EquipmentPackage"): [("characters", "StatPacks", "PackId")],
    ("characters", "VariantAssembly", "SkillLoadout"): [("characters", "SkillLoads", "LoadoutId")],
    ("characters", "VariantAssembly", "Weapon"): [("characters", "Weapons", "Id")],
    ("characters", "VariantAssembly", "VisualPack"): [("characters", "VisualPacks", "Id")],
    ("characters", "VariantAssembly", "CameraPack"): [("characters", "CameraPacks", "Id")],
    ("characters", "VariantAssembly", "InputPack"): [("characters", "InputPacks", "Id")],
    # T150：局外人物两列。Affixes 是多值列表（同时登记在 LIST_REFS），
    # StartingEquipment 是单值外键。
    ("characters", "VariantAssembly", "Affixes"): [("progression", "Affixes", "AffixId")],
    ("characters", "VariantAssembly", "StartingEquipment"): [("progression", "Equipments", "Id")],
    ("characters", "Weapons", "CombatWeaponId"): [("combat", "Weapons", "Id")],
    ("characters", "SkillLoads", "WeaponId"): [("characters", "Weapons", "Id")],
    ("characters", "SkillLoads", "ProjectileId"): [("combat", "Projectiles", "Id")],
    # ── combat ────────────────────────────────────────────────────
    ("combat", "Objects", "Weapon"): [("combat", "Weapons", "Id")],
    ("combat", "Objects", "Projectile"): [("combat", "Projectiles", "Id")],
    ("combat", "Objects", "Actor"): [("combat", "Objects", "Id")],
    ("combat", "Objects", "Effect"): [("combat", "Effects", "Id")],
    ("combat", "Objects", "VisualPack"): [("combat", "VisualPacks", "Id")],
    ("combat", "Weapons", "ObjectId"): [("combat", "Objects", "Id")],
    ("combat", "Weapons", "ProjectileRef"): [("combat", "Projectiles", "Id")],
    ("combat", "Weapons", "ActorRef"): [("combat", "Objects", "Id")],
    ("combat", "Weapons", "EffectRef"): [("combat", "Effects", "Id")],
    ("combat", "Weapons", "ImpactEffect"): [("combat", "Effects", "Id")],
    ("combat", "Projectiles", "ObjectId"): [("combat", "Objects", "Id")],
    ("combat", "Projectiles", "OnHitProjectile"): [("combat", "Projectiles", "Id")],
    ("combat", "Projectiles", "OnExpireProjectile"): [("combat", "Projectiles", "Id")],
    ("combat", "Projectiles", "OnHitActor"): [("combat", "Objects", "Id")],
    ("combat", "Projectiles", "OnExpireActor"): [("combat", "Objects", "Id")],
    ("combat", "Effects", "ObjectId"): [("combat", "Objects", "Id")],
    # ── progression（T144 生成；缺失时列富集自动回退空候选） ──────────
    # ★ T150：武器真源改向 characters.xlsx/Weapons（combat.xlsx 只承载战斗契约）。
    ("progression", "Equipments", "WeaponId"): [("characters", "Weapons", "Id")],
    ("progression", "Relics", "Affixes"): [("progression", "Affixes", "AffixId")],
    ("progression", "LevelUps", "Affixes"): [("progression", "Affixes", "AffixId")],
    ("progression", "Equipments", "Affixes"): [("progression", "Affixes", "AffixId")],
    # ── T153 统一词条：行为链接 ──────────────────────────────────
    (AFFIX_FILE, AFFIX_LINKS_SHEET, "AffixId"): [(AFFIX_FILE, AFFIX_DEFS_SHEET, "AffixId")],
    (AFFIX_FILE, AFFIX_DEFS_SHEET, "Target"): [("combat", "Objects", "Id")],
}

#: 英文逗号分隔的多值列（不做单值下拉）。
#: 同时在 FOREIGN_KEYS 登记目标的列，候选值取自目标列（如 Affixes → AffixId）。
LIST_REFS = {
    ("characters", "VariantAssembly", "Affixes"),
    ("combat", "Objects", "Tags"),
    ("combat", "Objects", "StatPacks"),
    ("progression", "Relics", "Affixes"),
    ("progression", "LevelUps", "Affixes"),
    ("progression", "Equipments", "Affixes"),
}

#: ``#RRGGBB`` 取色器列。
COLOR_COLUMNS = {
    ("characters", "VisualPacks", "TintHex"),
    ("combat", "VisualPacks", "TintHex"),
}

_NUMBER_TYPES = ("int", "int32", "int64", "float", "double", "number", "decimal")


def _base_type(type_str) -> str:
    return (type_str or "").split(":", 1)[0].strip().lower()


def load_enum_domains() -> dict:
    """读校验器源码里的 ``ENUMS`` 字面量。解析失败返回空 dict（绝不抛）。"""
    try:
        tree = ast.parse(VALIDATOR.read_text(encoding="utf-8"))
    except (OSError, SyntaxError, UnicodeDecodeError):
        return {}

    for node in tree.body:
        if isinstance(node, ast.AnnAssign):
            target, value = node.target, node.value
        elif isinstance(node, ast.Assign):
            target = node.targets[0] if node.targets else None
            value = node.value
        else:
            continue
        if not (isinstance(target, ast.Name) and target.id == "ENUMS" and value is not None):
            continue
        try:
            data = ast.literal_eval(value)
        except (ValueError, SyntaxError):
            return {}
        if isinstance(data, dict):
            return {
                str(key): [str(item) for item in (values or [])]
                for key, values in data.items()
            }
        return {}
    return {}


def editor_kind(file, sheet, column, type_str) -> str:
    """返回 ``color | bool | enum | fk | ref-list | number | text``。"""
    key = (file, sheet, column)
    if key in COLOR_COLUMNS:
        return "color"

    base = _base_type(type_str)
    if base in ("bool", "boolean"):
        return "bool"
    if base == "enum" and ":" in (type_str or ""):
        return "enum"
    # 多值列优先于外键：同一条目同时登记在 LIST_REFS 与 FOREIGN_KEYS 时，
    # 语义是「多值列表，候选来自目标列」。
    if key in LIST_REFS:
        return "ref-list"
    if key in FOREIGN_KEYS:
        return "fk"
    if base in _NUMBER_TYPES:
        return "number"
    return "text"


# ── 列富集（唯一实现；server 与 entity 共用） ─────────────────────────────
def column_values(workbook, file_key, sheet_name, column_name):
    """目标列现有非空值，按出现顺序去重（用于外键/枚举回退候选）。"""
    try:
        sheet_model = workbook.sheet(file_key, sheet_name)
    except (KeyError, ValueError):
        return []
    column = next((c for c in sheet_model.columns if c["name"] == column_name), None)
    if column is None:
        return []
    values = []
    seen = set()
    for row in sheet_model.rows:
        raw = row["values"][column["index"] - 1]
        if raw is None:
            continue
        text = str(raw).strip()
        if not text or text in seen:
            continue
        seen.add(text)
        values.append(text)
    return values


def ref_list_values(workbook, file_key, sheet_name, column_name):
    """逗号分隔多值列 → 单个 token 去重（datalist 候选）。"""
    values = []
    seen = set()
    for cell in column_values(workbook, file_key, sheet_name, column_name):
        for token in cell.split(","):
            token = token.strip()
            if token and token not in seen:
                seen.add(token)
                values.append(token)
    return values


def editor_options(workbook, sheet_model, column, editor, enum_domains):
    """按 editor 类型返回 (options, targets)。targets 仅外键列有。"""
    key = (sheet_model.file, sheet_model.sheet, column["name"])
    if editor == "enum":
        name = column["type"].split(":", 1)[1].strip()
        options = enum_domains.get(name, [])
        if not options:
            options = column_values(workbook, key[0], key[1], key[2])
        return options, None
    if editor == "fk":
        options = []
        seen = set()
        targets = []
        for target_file, target_sheet, target_column in FOREIGN_KEYS.get(key, []):
            targets.append({
                "file": target_file,
                "sheet": target_sheet,
                "column": target_column,
            })
            for value in column_values(workbook, target_file, target_sheet, target_column):
                if value not in seen:
                    seen.add(value)
                    options.append(value)
        return options, targets
    if editor == "ref-list":
        targets = FOREIGN_KEYS.get(key)
        if not targets:
            return ref_list_values(workbook, key[0], key[1], key[2]), None
        options = []
        seen = set()
        for target_file, target_sheet, target_column in targets:
            for value in column_values(workbook, target_file, target_sheet, target_column):
                if value not in seen:
                    seen.add(value)
                    options.append(value)
        return options, None
    return [], None


def enrich_column(workbook, sheet_model, column, enum_domains, catalog):
    """返回 dict(column) + editor/options/(targets)/optionMeta。

    ``catalog`` 只用于显示层元数据（``option_meta`` / ``enum_meta``），
    本模块不 import display，避免循环依赖。
    """
    editor = editor_kind(
        sheet_model.file, sheet_model.sheet, column["name"], column["type"]
    )
    options, targets = editor_options(
        workbook, sheet_model, column, editor, enum_domains
    )
    enriched = dict(column)
    enriched["editor"] = editor
    enriched["options"] = options
    if targets is not None:
        enriched["targets"] = targets
    if editor == "fk":
        enriched["optionMeta"] = catalog.option_meta(
            sheet_model.file, sheet_model.sheet, enriched
        )
    elif editor == "enum":
        name = column["type"].split(":", 1)[1].strip()
        enriched["optionMeta"] = catalog.enum_meta(name)
    return enriched
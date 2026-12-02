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
}

#: 英文逗号分隔的多值列（不做单值下拉）。
LIST_REFS = {
    ("combat", "Objects", "Tags"),
    ("combat", "Objects", "StatPacks"),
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
    if key in FOREIGN_KEYS:
        return "fk"
    if key in LIST_REFS:
        return "ref-list"
    if base in _NUMBER_TYPES:
        return "number"
    return "text"
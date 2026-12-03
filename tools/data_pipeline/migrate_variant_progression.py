#!/usr/bin/env python3
"""一次性、幂等地把「初代勇者 + AK47 装备」补进 data/excel/characters.xlsx。

⚠ T195 后角色表已合并为 `Actors`（Characters + Assemblies + VariantAssembly），
  本脚本仅作历史参考，**勿运行**。当前内容真源见 `data/excel/characters.xlsx/Actors`。

为什么是脚本而不是手改 xlsx：本表是**唯一真源**，手改容易漏掉四行表头约定；
而重跑 ``gen_characters_xlsx.py`` 会把编辑器里已经改过的内容全部覆盖掉。
所以这里用 openpyxl 直接改真表，且每一步都按「列名 / 主键」判存在，跑第二次零 diff。

做什么（T150，只碰数据层，不改运行期）：
  1. VariantAssembly 追加 ``Affixes`` / ``StartingEquipment`` 两列；
  2. StatPacks 克隆 ``test_hero_base`` / ``test_hero_growth`` 为 ``first_hero_*``；
  3. Characters 克隆 ``test_hero`` 为 ``first_hero``（只改 Id / DisplayKey）；
  4. VariantAssembly 克隆 ``test_hero`` 为 ``first_hero``（改用 first_hero_* 包 / ak47 / 词条 / 出生装备）；
  5. Weapons 克隆 ``pistol_legacy`` 为 ``ak47``（WeaponId = 现有最大值 + 1）；
  6. SkillLoads 克隆 ``test_hero_kit`` 为 ``first_hero_kit``（左键换 ak47，保留普通子弹）；
  7. l10n 补 ``char.first_hero = 初代勇者``（Characters.DisplayKey 走 l10n，表中不写中文）。

用法:
    python tools/data_pipeline/migrate_variant_progression.py

upsert 语义：目标值不存在则补、存在但与目标不一致则校正；第二次运行应为 no-op。
"""
from __future__ import annotations

import os
import sys
from pathlib import Path

from openpyxl import load_workbook
from openpyxl.utils import get_column_letter

ROOT = Path(__file__).resolve().parents[2] / "data" / "excel"
CHARS = ROOT / "characters.xlsx"
L10N = ROOT / "l10n.xlsx"

DATA_START = 6          # 四行表头 + 第 5 行 `#data`

# 追加列：(字段名, 类型, 中文名, 备注)
VARIANT_NEW_COLUMNS = [
    ("Affixes", "string", "词条列表",
     "逗号分隔 AffixId；该人物常驻的被动技能/词条"),
    ("StartingEquipment", "string", "出生装备",
     "指向 progression.xlsx/Equipments.Id；空 = 空手，不能攻击"),
]

# first_hero_kit 的固定技能号段（T150）。固定而非 max+1，保证重跑不漂移。
# 运行期契约：SkillId = 1000 + 段号*100 + 序号，段号零基、等于「槽位-1」 ——
#   槽1 Dash=10xx / 槽2 PrimaryAttack=11xx / 槽3 WeaponSwap=12xx /
#   槽4 Signature=13xx / 槽5 Interact=14xx。
# 取值是各段当前的空闲号（已核对：10xx 只用 1001；11xx 用 1101-1111；
# 12xx 只用 1201；13xx 用 1301-1308；14xx 只用 1401）。
FIRST_HERO_SKILL_IDS = {
    "Dash": 1002,
    "PrimaryAttack": 1112,
    "WeaponSwap": 1202,
    "Signature": 1309,
    "Interact": 1402,
}

# T160：现有变体的 VariantAssembly.Weapon → StartingEquipment 迁移映射。
# T171 砍到最小原型后，旧变体（pistol_basic / cannon_heavy / smg_light / ricochet_lucky /
# orb_elemental）连同它们的 equip_* 行已删除，映射表随之清空。
# 出现映射表以外的武器 id 仍 FATAL —— 静默跳过等于让它空手，用户看不出来。
WEAPON_TO_EQUIPMENT: "dict[str, str]" = {}

# T171：最小原型保留的 DisplayKey。l10n 不是生成器维护的表（gen_l10n_xlsx.py 只在首次
# 生成时用过），所以裁剪放在本迁移脚本里做：只留这些 key + 全部 `tag.*`
# （Tags 表 62 条标签未删，校验器要求每个 TagId 都有中文名）。
L10N_KEEP_KEYS = {
    "char.first_hero",
    "char.training_dummy",
    "equip.ak47",
    "affix.belief",
    "affix.belief_ii",
    "relic.belief",
    "levelup.belief_ii",
    "item.rifle_202",
    "proj.bullet_102",
    "fx.muzzle_small",
    "fx.hit_spark",
}

# 槽位 → 段号（零基）。用于自检 SkillId 有没有写错段。
SLOT_SEGMENT = {
    "Dash": 0,
    "PrimaryAttack": 1,
    "WeaponSwap": 2,
    "Signature": 3,
    "Interact": 4,
}


def _s(value) -> str:
    return "" if value is None else str(value).strip()


def _blank(value) -> bool:
    return value is None or (isinstance(value, str) and value.strip() == "")


def _header_index(ws) -> "dict[str, int]":
    index: "dict[str, int]" = {}
    for col in range(1, (ws.max_column or 0) + 1):
        name = _s(ws.cell(row=1, column=col).value)
        if name:
            index[name] = col
    return index


def _last_data_row(ws) -> int:
    last = DATA_START - 1
    for row in range(DATA_START, (ws.max_row or 0) + 1):
        if any(not _blank(ws.cell(row=row, column=col).value)
               for col in range(1, (ws.max_column or 0) + 1)):
            last = row
    return last


def _find_row(ws, field: str, value: str):
    index = _header_index(ws)
    col = index.get(field)
    if col is None:
        return None
    for row in range(DATA_START, _last_data_row(ws) + 1):
        if _s(ws.cell(row=row, column=col).value) == value:
            return row
    return None


def _clone_row(ws, source_row: int, overrides: "dict[str, object]") -> int:
    """把 ``source_row`` 整行复制到数据区末尾，再用 overrides 覆盖指定列。"""
    index = _header_index(ws)
    target_row = _last_data_row(ws) + 1
    for col in range(1, (ws.max_column or 0) + 1):
        ws.cell(row=target_row, column=col, value=ws.cell(row=source_row, column=col).value)
    for field, value in overrides.items():
        col = index.get(field)
        if col is None:
            # 说明性/未来字段可能不在表里 —— 忽略而不是中止整次迁移（Note 就是这种）。
            print(f"WARN: 表里没有列「{field}」，已忽略该 override")
            continue
        ws.cell(row=target_row, column=col, value=value)
    return target_row


def _cell_of(ws, row: int, field: str):
    col = _header_index(ws).get(field)
    return None if col is None else ws.cell(row=row, column=col).value


def _find_where(ws, criteria: "dict[str, str]"):
    """按多个等值条件找第一行；任一条件列不存在则返回 None。"""
    index = _header_index(ws)
    cols = [(index.get(field), value) for field, value in criteria.items()]
    if any(col is None for col, _ in cols):
        return None
    for row in range(DATA_START, _last_data_row(ws) + 1):
        if all(_s(ws.cell(row=row, column=col).value) == _s(value)
               for col, value in cols):
            return row
    return None


def _ensure_overrides(ws, row: int, overrides: "dict[str, object]") -> "list[str]":
    """把 overrides 逐列写进已存在的 row，只写与目标值不同的列；返回实际校正的字段名。"""
    index = _header_index(ws)
    changed: "list[str]" = []
    for field, value in overrides.items():
        col = index.get(field)
        if col is None:
            print(f"WARN: 表里没有列「{field}」，已忽略该 override")
            continue
        if _s(ws.cell(row=row, column=col).value) == _s(value):
            continue
        ws.cell(row=row, column=col, value=value)
        changed.append(field)
    return changed


def _rows_where(ws, field: str, value: str) -> "list[int]":
    index = _header_index(ws)
    col = index.get(field)
    if col is None:
        return []
    return [row for row in range(DATA_START, _last_data_row(ws) + 1)
            if _s(ws.cell(row=row, column=col).value) == value]


def _migrate_weapon_to_equipment(ws) -> "list[str]":
    """T160：Weapon 非空、StartingEquipment 空的变体补 ``equip_<weapon>``。

    幂等：只处理空值行，已有 StartingEquipment 的行原样保留（first_hero 就是这种）。
    映射表以外的武器 id 直接 FATAL —— 静默跳过等于让它空手，用户看不出来。
    """
    index = _header_index(ws)
    for required in ("Id", "Weapon", "StartingEquipment"):
        if required not in index:
            raise SystemExit(
                f"FATAL: VariantAssembly 缺少必需列「{required}」，无法迁移出生装备")
    changed: "list[str]" = []
    for row in range(DATA_START, _last_data_row(ws) + 1):
        variant_id = _s(ws.cell(row=row, column=index["Id"]).value)
        weapon = _s(ws.cell(row=row, column=index["Weapon"]).value)
        current = _s(ws.cell(row=row, column=index["StartingEquipment"]).value)
        if not variant_id or not weapon or current:
            continue
        equipment = WEAPON_TO_EQUIPMENT.get(weapon)
        if equipment is None:
            raise SystemExit(
                f"FATAL: 变体 {variant_id} 的武器「{weapon}」没有对应的装备 id。"
                "请在 WEAPON_TO_EQUIPMENT 里显式登记，或在 progression.xlsx/Equipments 建行，"
                "不要让它静默变成空手。")
        ws.cell(row=row, column=index["StartingEquipment"], value=equipment)
        changed.append(f"{variant_id} → {equipment}")
    return changed


def _clone_statpack(ws, source_pid: str, new_pid: str) -> int:
    """按 (PackId, Layer, StatId) 幂等克隆一个数值包的全部行；返回新增行数。

    已存在的项不重写（数值包属于策划可调数据，脚本只负责补齐缺项）；
    若新包存在但缺 StatId，仅打印 WARN —— 57 项全集由校验器兜底。
    """
    index = _header_index(ws)
    if any(f not in index for f in ("PackId", "Layer", "StatId")):
        raise SystemExit("FATAL: StatPacks 缺少 PackId / Layer / StatId 列")
    existing = {(_s(ws.cell(row=r, column=index["PackId"]).value),
                 _s(ws.cell(row=r, column=index["Layer"]).value),
                 _s(ws.cell(row=r, column=index["StatId"]).value))
                for r in range(DATA_START, _last_data_row(ws) + 1)}
    source_rows = _rows_where(ws, "PackId", source_pid)
    added = 0
    for source in source_rows:
        key = (new_pid, _s(_cell_of(ws, source, "Layer")),
               _s(_cell_of(ws, source, "StatId")))
        if key in existing:
            continue
        _clone_row(ws, source, {"PackId": new_pid})
        existing.add(key)
        added += 1
    present = {_s(_cell_of(ws, row, "StatId")) for row in _rows_where(ws, "PackId", new_pid)}
    expected = {_s(_cell_of(ws, row, "StatId")) for row in source_rows}
    missing = expected - present
    if missing:
        print(f"WARN: StatPacks.{new_pid} 缺 {len(missing)} 项 StatId（校验器会兜底报错）")
    return added


def _clone_skillload(ws, source_lid: str, new_lid: str,
                     slot_targets: "dict[str, dict]"):
    """upsert 一个技能包：缺行则克隆，已有行则校正目标值。

    ``slot_targets`` = {槽位名: 目标字段}，例如 ``{"PrimaryAttack": {"SkillId": 1203, ...}}``。
    返回 (added 行数, [(Slot, 被校正字段名列表)])。幂等键 ``(LoadoutId, Slot)``。
    """
    index = _header_index(ws)
    if "LoadoutId" not in index or "Slot" not in index:
        raise SystemExit("FATAL: SkillLoads 缺少 LoadoutId / Slot 列")
    added = 0
    updated: "list[tuple[str, list[str]]]" = []
    for source in _rows_where(ws, "LoadoutId", source_lid):
        slot = _s(_cell_of(ws, source, "Slot"))
        if slot_targets and slot not in slot_targets:
            raise SystemExit(
                f"FATAL: 源技能包 {source_lid} 的槽位「{slot}」不在目标号段里，"
                "继续克隆会沿用旧 SkillId 造成串号。")
        overrides: "dict[str, object]" = {"LoadoutId": new_lid}
        overrides.update(slot_targets.get(slot, {}))
        existing_row = _find_where(ws, {"LoadoutId": new_lid, "Slot": slot})
        if existing_row is None:
            _clone_row(ws, source, overrides)
            added += 1
        else:
            fields = _ensure_overrides(ws, existing_row, overrides)
            if fields:
                updated.append((slot, fields))
    return added, updated


def _assert_skill_ids_free(ws, loadout_id: str) -> None:
    """固定号段若被其它技能包占用则 FATAL —— 换号必须是显式决定，不能静默漂移。"""
    # 先自检「号段与槽位一致」：SkillId 的段号必须等于「槽位-1」。
    # 1202 写在 Dash 行会让加载器按 WeaponSwap 段解析并在 CharacterContentSet 里直接抛错。
    for slot, skill_id in FIRST_HERO_SKILL_IDS.items():
        segment = skill_id // 100 - 10
        expected = SLOT_SEGMENT.get(slot)
        if expected is None or segment != expected:
            raise SystemExit(
                f"FATAL: 技能号 {skill_id} 属于段 {segment}，"
                f"但槽位 {slot} 应使用段 {expected}"
                "（契约：SkillId = 1000 + 段号*100 + 序号，段号 = 槽位 - 1）。")
    index = _header_index(ws)
    if "SkillId" not in index or "LoadoutId" not in index:
        raise SystemExit("FATAL: SkillLoads 缺少 SkillId / LoadoutId 列")
    occupied: "dict[str, set[str]]" = {}
    for row in range(DATA_START, _last_data_row(ws) + 1):
        lid = _s(ws.cell(row=row, column=index["LoadoutId"]).value)
        sid = _s(ws.cell(row=row, column=index["SkillId"]).value)
        if sid and lid != loadout_id:
            occupied.setdefault(sid, set()).add(lid)
    clashes = [(str(sid), sorted(occupied[str(sid)]))
               for sid in FIRST_HERO_SKILL_IDS.values() if str(sid) in occupied]
    if clashes:
        detail = "；".join(f"{sid} 已被 {lids} 占用" for sid, lids in clashes)
        raise SystemExit(
            f"FATAL: {loadout_id} 的固定技能号段冲突：{detail}。"
            "请显式改号（同时改 FIRST_HERO_SKILL_IDS 与 C# 镜像），勿静默换号。")


def _as_float(value):
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def _ensure_columns(ws, specs) -> "list[str]":
    """缺哪列补哪列（追加在现有最后列之后）；已存在的列跳过。返回本次新增的字段名。"""
    index = _header_index(ws)
    added: "list[str]" = []
    for field, kind, zh, note in specs:
        if field in index:
            continue
        col = (max(index.values()) if index else 0) + 1
        ws.cell(row=1, column=col, value=field)
        ws.cell(row=2, column=col, value=kind)
        ws.cell(row=3, column=col, value=zh)
        ws.cell(row=4, column=col, value=note)
        ws.column_dimensions[get_column_letter(col)].width = 22
        last = _last_data_row(ws)
        for row in range(DATA_START, last + 1):
            if any(not _blank(ws.cell(row=row, column=c).value) for c in range(1, col)):
                ws.cell(row=row, column=col, value="")
        index[field] = col
        added.append(field)
    return added


def _max_int(ws, field: str) -> int:
    index = _header_index(ws)
    col = index.get(field)
    if col is None:
        return 0
    best = 0
    for row in range(DATA_START, _last_data_row(ws) + 1):
        raw = ws.cell(row=row, column=col).value
        try:
            value = int(raw)
        except (TypeError, ValueError):
            continue
        best = max(best, value)
    return best


def _save(wb, path: Path) -> None:
    """原子保存：先写同目录临时文件，再替换真表（中途失败不会留下半个 xlsx）。"""
    tmp = path.with_name(path.name + ".tmp")
    wb.save(tmp)
    os.replace(tmp, path)


def _ensure_l10n(key: str, zh: str, note: str) -> str:
    """l10n 缺少该 key 时补一行；返回 added / skipped。"""
    if not L10N.is_file():
        return "skipped（找不到 l10n.xlsx）"
    wb = load_workbook(L10N)
    if "L10n" not in wb.sheetnames:
        return "skipped（l10n.xlsx 里没有 L10n Sheet）"
    ws = wb["L10n"]
    if _find_row(ws, "Key", key) is not None:
        return "skipped"
    index = _header_index(ws)
    row = _last_data_row(ws) + 1
    for field, value in (("Key", key), ("Zh", zh), ("Note", note)):
        col = index.get(field)
        if col is not None:
            ws.cell(row=row, column=col, value=value)
    _save(wb, L10N)
    return "added"


def _trim_l10n() -> str:
    """把 l10n 裁到最小集：``L10N_KEEP_KEYS`` + 全部 ``tag.*``；返回 removed/no-op 说明。

    幂等：只删不补，重跑第二次 zero diff。列按表头名取，不假设固定列序。
    """
    if not L10N.is_file():
        return "skipped（找不到 l10n.xlsx）"
    wb = load_workbook(L10N)
    if "L10n" not in wb.sheetnames:
        return "skipped（l10n.xlsx 里没有 L10n Sheet）"
    ws = wb["L10n"]
    index = _header_index(ws)
    if "Key" not in index:
        return "skipped（L10n 缺少 Key 列）"
    key_col = index["Key"]
    removed = 0
    # 从下往上删，避免行号位移。
    for row in range(_last_data_row(ws), DATA_START - 1, -1):
        key = _s(ws.cell(row=row, column=key_col).value)
        if not key:
            continue
        if key in L10N_KEEP_KEYS or key.startswith("tag."):
            continue
        ws.delete_rows(row)
        removed += 1
    if not removed:
        return "no-op"
    _save(wb, L10N)
    return f"removed {removed} 行"


def main() -> int:
    if not CHARS.is_file():
        raise SystemExit(f"FATAL: 找不到 {CHARS}")

    wb = load_workbook(CHARS)
    report: "list[str]" = []
    changed = False

    # ── 1. VariantAssembly 追加两列 ──
    if "VariantAssembly" not in wb.sheetnames:
        raise SystemExit("FATAL: characters.xlsx 里没有 VariantAssembly Sheet")
    va = wb["VariantAssembly"]
    added_cols = _ensure_columns(va, VARIANT_NEW_COLUMNS)
    if added_cols:
        changed = True
        report.append(f"VariantAssembly 列: added {added_cols}")
    else:
        report.append("VariantAssembly 列: skipped（已存在）")

    # ── 2. StatPacks：first_hero 自己的 Base / Growth（各自 57 项全集）──
    if "StatPacks" not in wb.sheetnames:
        raise SystemExit("FATAL: characters.xlsx 里没有 StatPacks Sheet")
    sp = wb["StatPacks"]
    for source_pid, new_pid in (("test_hero_base", "first_hero_base"),
                                ("test_hero_growth", "first_hero_growth")):
        if not _rows_where(sp, "PackId", source_pid):
            # T171：test_hero_* 已从最小集删除，此时不再克隆（first_hero_* 由生成器直接产出）。
            report.append(f"StatPacks.{new_pid}: skipped（源包 {source_pid} 不存在）")
            continue
        added = _clone_statpack(sp, source_pid, new_pid)
        if added:
            changed = True
            report.append(f"StatPacks.{new_pid}: added {added} 行")
        else:
            report.append(f"StatPacks.{new_pid}: skipped（已存在）")

    # ── 3. Characters.first_hero（upsert）──
    if "Characters" not in wb.sheetnames:
        raise SystemExit("FATAL: characters.xlsx 里没有 Characters Sheet")
    ct = wb["Characters"]
    for required in ("Id", "DisplayKey", "BasePackage", "GrowthPackage", "SkillLoadout"):
        if required not in _header_index(ct):
            raise SystemExit(f"FATAL: Characters 缺少必需列「{required}」，无法校正 first_hero")
    char_targets = {
        "Id": "first_hero",
        "DisplayKey": "char.first_hero",
        "BasePackage": "first_hero_base",
        "GrowthPackage": "first_hero_growth",
        "SkillLoadout": "first_hero_kit",
    }
    existing = _find_row(ct, "Id", "first_hero")
    if existing is None:
        source = _find_row(ct, "Id", "test_hero")
        if source is None:
            # T171：克隆源已删；first_hero 由 gen_characters_xlsx.py 直接产出。
            report.append("Characters.first_hero: skipped（缺源 test_hero）")
        else:
            _clone_row(ct, source, char_targets)
            changed = True
            report.append("Characters.first_hero: added")
    else:
        fields = _ensure_overrides(ct, existing, char_targets)
        if fields:
            changed = True
            report.append(f"Characters.first_hero: updated {fields}")
        else:
            report.append("Characters.first_hero: no-op")

    # ── 4. VariantAssembly.first_hero（upsert）──
    variant_targets = {
        "Id": "first_hero",
        "DisplayName": "初代勇者",
        "BasePackage": "first_hero_base",
        "GrowthPackage": "first_hero_growth",
        "SkillLoadout": "first_hero_kit",
        "Weapon": "ak47",
        "Affixes": "affix_belief",
        "StartingEquipment": "equip_ak47",
    }
    existing = _find_row(va, "Id", "first_hero")
    if existing is None:
        source = _find_row(va, "Id", "test_hero")
        if source is None:
            # T171：克隆源已删；first_hero 由 gen_characters_xlsx.py 直接产出。
            report.append("VariantAssembly.first_hero: skipped（缺源 test_hero）")
        else:
            _clone_row(va, source, variant_targets)
            changed = True
            report.append("VariantAssembly.first_hero: added")
    else:
        fields = _ensure_overrides(va, existing, variant_targets)
        if fields:
            changed = True
            report.append(f"VariantAssembly.first_hero: updated {fields}")
        else:
            report.append("VariantAssembly.first_hero: no-op")

    # ── 4.5 T160：现有变体 Weapon → StartingEquipment（幂等）──
    migrated = _migrate_weapon_to_equipment(va)
    if migrated:
        changed = True
        report.append("VariantAssembly.StartingEquipment: migrated "
                      + "; ".join(migrated))
    else:
        report.append("VariantAssembly.StartingEquipment: no-op")

    # ── 5. Weapons.ak47（upsert；WeaponId 只在新建时分配）──
    if "Weapons" not in wb.sheetnames:
        raise SystemExit("FATAL: characters.xlsx 里没有 Weapons Sheet")
    wt = wb["Weapons"]
    existing = _find_row(wt, "Id", "ak47")
    if existing is None:
        source = _find_row(wt, "Id", "pistol_legacy")
        if source is None:
            # T171：pistol_legacy 已删；ak47 由 gen_characters_xlsx.py 直接产出。
            report.append("Weapons.ak47: skipped（缺源 pistol_legacy）")
        else:
            new_id = _max_int(wt, "WeaponId") + 1
            _clone_row(wt, source, {
                "Id": "ak47",
                "WeaponId": new_id,
                "CombatWeaponId": "rifle_202",
            })
            changed = True
            report.append(f"Weapons.ak47: added（WeaponId={new_id}）")
    else:
        fields = _ensure_overrides(wt, existing, {"CombatWeaponId": "rifle_202"})
        if fields:
            changed = True
            report.append(f"Weapons.ak47: updated {fields}")
        else:
            report.append("Weapons.ak47: no-op")

    # ── 6. SkillLoads：first_hero_kit（upsert；左键换 ak47，保留普通子弹）──
    if "SkillLoads" not in wb.sheetnames:
        raise SystemExit("FATAL: characters.xlsx 里没有 SkillLoads Sheet")
    sl = wb["SkillLoads"]
    ak47_row = _find_row(wt, "Id", "ak47")
    ak47_shot = _as_float(_cell_of(wt, ak47_row, "ShotCooldown")) if ak47_row else None
    if ak47_shot is None:
        # T171：ak47 行由生成器直接产出；缺行时不再 FATAL，只宣告跳过。
        report.append("SkillLoads.first_hero_kit: skipped（ak47 不存在，无法对齐 ShotCooldown）")
    else:
        _assert_skill_ids_free(sl, "first_hero_kit")
        slot_targets = {slot: {"SkillId": skill_id}
                        for slot, skill_id in FIRST_HERO_SKILL_IDS.items()}
        slot_targets["PrimaryAttack"].update({
            # 表头要求「射击技能 CooldownSeconds == 武器行 ShotCooldown」，克隆/校正时一并改写。
            "WeaponId": "ak47",
            "ProjectileId": "proj_pistol_basic",
            "CooldownSeconds": ak47_shot,
        })
        added, updated = _clone_skillload(sl, "test_hero_kit", "first_hero_kit", slot_targets)
        if added:
            changed = True
            report.append(f"SkillLoads.first_hero_kit: added {added} 行")
        for slot, fields in updated:
            changed = True
            report.append(f"SkillLoads.first_hero_kit[{slot}]: updated {fields}")
        if not added and not updated:
            report.append("SkillLoads.first_hero_kit: no-op")

    report.append("ak47: 数值暂借 pistol_legacy，combat 契约 rifle_202")

    if changed:
        _save(wb, CHARS)

    # ── 7. l10n：Characters.DisplayKey 的中文名 ──
    l10n_result = _ensure_l10n("char.first_hero", "初代勇者", "初代勇者（正式主角）")
    report.append(f"l10n.char.first_hero: {l10n_result}")
    if l10n_result == "added":
        changed = True

    # ── 7.1 l10n 裁剪：最小原型只留用到的 key + 全部 tag.* ──
    trim_result = _trim_l10n()
    report.append(f"l10n.trim: {trim_result}")
    if not trim_result.startswith(("no-op", "skipped")):
        changed = True

    for line in report:
        print(line)
    if not changed:
        print("no-op")
    return 0


if __name__ == "__main__":
    sys.exit(main())
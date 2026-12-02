"""实体视图后端：把分散在多个 Sheet 的行聚合成「人物 / 怪物 / 武器 / 子弹 / 技能」。

只读，不写盘。每个 Field 直接指回它的源单元格
``(file, sheet, Excel 物理行, 1-based 数字列)``，前端可据此就地编辑；
被多个实体共用的行通过 ``sharedBy`` 暴露其它实体 id。

列富集与 server 共用 ``schema_rules.enrich_column``，不另写一套。
"""
from __future__ import annotations

try:
    import model as model_mod
    import schema_rules
    from display import DisplayCatalog
except ImportError:  # 以包方式导入时（测试）
    from . import model as model_mod
    from . import schema_rules
    from .display import DisplayCatalog

#: 词条表位置别名：来源见 schema_rules，避免在本文件散落字面量。
AFFIX_FILE = schema_rules.AFFIX_FILE
AFFIX_DEFS_SHEET = schema_rules.AFFIX_DEFS_SHEET
AFFIX_LINKS_SHEET = schema_rules.AFFIX_LINKS_SHEET

#: 五族的固定标题与顺序。
_FAMILY_TITLES = (
    ("characters", "人物"),
    ("monsters", "怪物"),
    ("weapons", "武器"),
    ("projectiles", "子弹"),
    ("skills", "技能"),
)


# ── 基础读表帮助 ─────────────────────────────────────────────────────────
def _text(value) -> str:
    if value is None:
        return ""
    return str(value).strip()


def _get_sheet(workbook, file_key, sheet_name):
    try:
        return workbook.sheet(file_key, sheet_name)
    except (KeyError, ValueError):
        return None


def _col(sheet_model, name):
    if sheet_model is None:
        return None
    return next((c for c in sheet_model.columns if c["name"] == name), None)


def _cell(row_record, column):
    if row_record is None or column is None:
        return None
    return row_record["values"][column["index"] - 1]


def _sheet_rows(sheet_model, rid):
    """第一列（id 列）等于 ``rid`` 的全部行（StatPacks/SkillLoads 可能多行）。"""
    if sheet_model is None or not rid:
        return []
    return [
        row for row in sheet_model.rows
        if row["values"] and _text(row["values"][0]) == rid
    ]


def _sheet_row(sheet_model, rid):
    rows = _sheet_rows(sheet_model, rid)
    return rows[0] if rows else None


# ── owners 索引（sharedBy） ──────────────────────────────────────────────
def _register(owners, file_key, sheet_name, row_record, entity_id):
    key = (file_key, sheet_name, row_record["row"])
    owners.setdefault(key, set()).add(entity_id)


# ── Field 构造 ──────────────────────────────────────────────────────────
def _field_options(enriched):
    editor = enriched.get("editor")
    if editor not in ("enum", "fk", "ref-list"):
        return []
    if editor == "ref-list":
        return [{"value": token, "label": token, "details": []}
                for token in enriched.get("options") or []]
    meta = enriched.get("optionMeta") or {}
    out = []
    for value in enriched.get("options") or []:
        entry = meta.get(value) or {}
        out.append({
            "value": value,
            "label": entry.get("label") or value,
            "details": list(entry.get("details") or []),
        })
    return out


def _field(workbook, sheet_model, row_record, column, enum_domains, catalog,
           label=None, readonly=False):
    """一个源单元格 → Field dict；``readonly`` 时 editor 覆盖为 ``readonly``。"""
    enriched = schema_rules.enrich_column(
        workbook, sheet_model, column, enum_domains, catalog
    )
    editor = enriched.get("editor") or "text"
    options = _field_options(enriched)
    if readonly:
        editor = "readonly"
        options = []
    return {
        "label": label or column.get("label") or column.get("name") or "",
        "value": _cell(row_record, column),
        "file": sheet_model.file,
        "sheet": sheet_model.sheet,
        "row": row_record["row"],
        "column": column["index"],
        "editor": editor,
        "type": column.get("type", ""),
        "options": options,
        "sharedBy": [],
        "readonly": readonly,
        "key": "%s|%s|%d|%d" % (
            sheet_model.file, sheet_model.sheet, row_record["row"], column["index"]
        ),
    }


def _named_fields(workbook, sheet_model, row_record, names, enum_domains,
                  catalog, readonly_names=()):
    fields = []
    for name in names:
        column = _col(sheet_model, name)
        if column is None:
            continue
        fields.append(_field(
            workbook, sheet_model, row_record, column, enum_domains, catalog,
            readonly=name in readonly_names,
        ))
    return fields


def _all_column_fields(workbook, sheet_model, row_record, enum_domains, catalog):
    """整行每一列做成 Field；第 1 列（id）只读。"""
    fields = []
    for column in sheet_model.columns:
        fields.append(_field(
            workbook, sheet_model, row_record, column, enum_domains, catalog,
            readonly=column["index"] == 1,
        ))
    return fields


# ── 数值包展开 ──────────────────────────────────────────────────────────
def _expand_pack(workbook, catalog, enum_domains, owners, entity_id, pack_id):
    """PackId → StatPacks 每个 StatId 一个 Field（先 characters 再 combat）。"""
    if not pack_id:
        return []
    for file_key in ("characters", "combat"):
        sheet_model = _get_sheet(workbook, file_key, "StatPacks")
        rows = _sheet_rows(sheet_model, pack_id)
        if not rows:
            continue
        value_column = _col(sheet_model, "Value")
        stat_column = _col(sheet_model, "StatId")
        if value_column is None:
            return []
        fields = []
        for row in rows:
            _register(owners, file_key, "StatPacks", row, entity_id)
            stat_id = _text(_cell(row, stat_column)) if stat_column else ""
            label = catalog.stat_label(stat_id) if stat_id else (
                value_column.get("label") or "属性"
            )
            fields.append(_field(
                workbook, sheet_model, row, value_column,
                enum_domains, catalog, label=label,
            ))
        return fields
    return []


# ── 角色（人物 / 怪物共用） ──────────────────────────────────────────────
_CHARACTER_IDENTITY = (
    "Id", "DisplayKey", "Kind", "DefaultTeam", "Control", "HitRadius", "HitHeight",
)


def _character_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "characters", "Characters")
    if sheet is None:
        return [{"title": "身份", "fields": []}, {"title": "基础数值", "fields": []},
                {"title": "技能", "fields": []}, {"title": "外观", "fields": []},
                {"title": "词条", "fields": []}]

    _register(owners, "characters", "Characters", row_record, entity_id)
    sections = [{
        "title": "身份",
        "fields": _named_fields(
            workbook, sheet, row_record, _CHARACTER_IDENTITY,
            enum_domains, catalog, readonly_names=("Id",),
        ),
    }]

    base_id = _text(_cell(row_record, _col(sheet, "BasePackage")))
    sections.append({
        "title": "基础数值",
        "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, base_id),
    })

    growth_id = _text(_cell(row_record, _col(sheet, "GrowthPackage")))
    if growth_id:
        sections.append({
            "title": "成长数值",
            "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, growth_id),
        })

    equip_id = _text(_cell(row_record, _col(sheet, "EquipmentPackage")))
    if equip_id:
        sections.append({
            "title": "装备数值",
            "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, equip_id),
        })

    skill_fields = _named_fields(
        workbook, sheet, row_record, ("SkillLoadout",), enum_domains, catalog
    )
    loadout_id = _text(_cell(row_record, _col(sheet, "SkillLoadout")))
    if loadout_id:
        loads = _get_sheet(workbook, "characters", "SkillLoads")
        for load_row in _sheet_rows(loads, loadout_id):
            _register(owners, "characters", "SkillLoads", load_row, entity_id)
    sections.append({"title": "技能", "fields": skill_fields})

    sections.append({
        "title": "外观",
        "fields": _character_appearance(
            workbook, catalog, enum_domains, owners, entity_id, sheet, row_record
        ),
    })
    sections.append({"title": "词条", "fields": []})
    return sections


def _character_appearance(workbook, catalog, enum_domains, owners, entity_id,
                          char_sheet, char_row):
    va = _get_sheet(workbook, "characters", "VariantAssembly")
    variant_row = _sheet_row(va, entity_id) if va is not None else None
    if variant_row is None:
        slot_col = _col(char_sheet, "VisualSlot")
        if slot_col is None:
            return []
        return [_field(
            workbook, char_sheet, char_row, slot_col, enum_domains, catalog,
            label="外观槽位（无变体装配，只读）", readonly=True,
        )]

    _register(owners, "characters", "VariantAssembly", variant_row, entity_id)
    fields = _named_fields(
        workbook, va, variant_row, ("VisualPack", "CameraPack", "InputPack"),
        enum_domains, catalog,
    )

    for column_name, target_sheet, prefix in (
        ("VisualPack", "VisualPacks", "外观 · "),
        ("CameraPack", "CameraPacks", "相机 · "),
        ("InputPack", "InputPacks", "输入 · "),
    ):
        column = _col(va, column_name)
        pack_id = _text(_cell(variant_row, column)) if column else ""
        if not pack_id:
            continue
        pack_sheet = _get_sheet(workbook, "characters", target_sheet)
        pack_row = _sheet_row(pack_sheet, pack_id)
        if pack_row is None:
            continue
        _register(owners, "characters", target_sheet, pack_row, entity_id)
        for pack_column in pack_sheet.columns:
            if pack_column["index"] == 1:  # 跳过 Id
                continue
            fields.append(_field(
                workbook, pack_sheet, pack_row, pack_column, enum_domains, catalog,
                label=prefix + (pack_column.get("label") or pack_column["name"]),
            ))

    weapon_column = _col(va, "Weapon")
    weapon_id = _text(_cell(variant_row, weapon_column)) if weapon_column else ""
    if weapon_id:
        weapon_sheet = _get_sheet(workbook, "characters", "Weapons")
        weapon_row = _sheet_row(weapon_sheet, weapon_id)
        if weapon_row is not None:
            _register(owners, "characters", "Weapons", weapon_row, entity_id)
    return fields


# ── 仅出现在 combat/Objects 的怪物 ───────────────────────────────────────
_OBJECT_IDENTITY = (
    "Id", "DisplayKey", "Tags", "Cluster", "ClusterWeight", "Radius", "Height", "Note",
)


def _object_monster_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "combat", "Objects")
    if sheet is None:
        return [{"title": "身份", "fields": []}]

    _register(owners, "combat", "Objects", row_record, entity_id)
    sections = [{
        "title": "身份",
        "fields": _named_fields(
            workbook, sheet, row_record, _OBJECT_IDENTITY,
            enum_domains, catalog, readonly_names=("Id",),
        ),
    }]

    raw = _text(_cell(row_record, _col(sheet, "StatPacks")))
    parts = raw.split(";") if raw else []
    base_id = parts[0].strip() if len(parts) > 0 else ""
    growth_id = parts[1].strip() if len(parts) > 1 else ""
    equip_id = parts[2].strip() if len(parts) > 2 else ""

    sections.append({
        "title": "基础数值",
        "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, base_id),
    })
    if growth_id:
        sections.append({
            "title": "成长数值",
            "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, growth_id),
        })
    if equip_id:
        sections.append({
            "title": "装备数值",
            "fields": _expand_pack(workbook, catalog, enum_domains, owners, entity_id, equip_id),
        })

    sections.append({"title": "技能", "fields": []})
    sections.append({
        "title": "外观",
        "fields": _named_fields(
            workbook, sheet, row_record, ("VisualPack",), enum_domains, catalog
        ),
    })
    sections.append({"title": "词条", "fields": []})
    return sections


# ── 词条（Affixes / AffixLinks） ─────────────────────────────────────────
AFFIX_MAX_LINKS = 4
AFFIX_DETAILS = (
    ("Trigger", "触发"), ("ActionKind", "动作"), ("Target", "目标"),
    ("Value", "数值"), ("CooldownSeconds", "冷却秒"), ("MaxTriggers", "最大次数"),
)


def affix_link_rows(workbook, owner_kind, owner_id):
    """AffixLinks 中 OwnerKind/OwnerId 匹配的行，按 Slot 数字升序。空 owner_id 返回 []。"""
    if not owner_id:
        return []
    sheet = _get_sheet(workbook, AFFIX_FILE, AFFIX_LINKS_SHEET)
    if sheet is None:
        return []
    kind_col = _col(sheet, "OwnerKind")
    id_col = _col(sheet, "OwnerId")
    if kind_col is None or id_col is None:
        return []
    rows = [
        row for row in sheet.rows
        if _text(_cell(row, kind_col)) == owner_kind
        and _text(_cell(row, id_col)) == owner_id
    ]
    slot_col = _col(sheet, "Slot")

    def slot_key(row):
        raw = _cell(row, slot_col) if slot_col else None
        try:
            return int(raw)
        except (TypeError, ValueError):
            return 10 ** 9

    rows.sort(key=slot_key)
    return rows


def affix_used_slots(workbook, owner_kind, owner_id):
    """返回已占用的 Slot 整数列表（解析失败的行忽略）。"""
    sheet = _get_sheet(workbook, AFFIX_FILE, AFFIX_LINKS_SHEET)
    slot_col = _col(sheet, "Slot") if sheet is not None else None
    used = []
    for row in affix_link_rows(workbook, owner_kind, owner_id):
        raw = _cell(row, slot_col) if slot_col else None
        try:
            used.append(int(raw))
        except (TypeError, ValueError):
            continue
    return used


def first_free_affix_slot(used_slots):
    """0..3 中最小的空闲槽；满则返回 None。"""
    used = set(used_slots)
    for slot in range(AFFIX_MAX_LINKS):
        if slot not in used:
            return slot
    return None


def _affix_section(workbook, catalog, enum_domains, owners, entity_id,
                   owner_kind, owner_id):
    links = affix_link_rows(workbook, owner_kind, owner_id)
    affixes = _get_sheet(workbook, AFFIX_FILE, AFFIX_DEFS_SHEET)
    links_sheet = _get_sheet(workbook, AFFIX_FILE, AFFIX_LINKS_SHEET)
    slot_col = _col(links_sheet, "Slot")
    affix_col = _col(links_sheet, "AffixId")

    fields = []
    for link_row in links:
        raw_slot = _cell(link_row, slot_col) if slot_col else None
        try:
            slot = int(raw_slot)
        except (TypeError, ValueError):
            slot = 0

        if slot_col is not None:
            fields.append(_field(
                workbook, links_sheet, link_row, slot_col, enum_domains, catalog,
                label="词条%d 槽位" % slot, readonly=True,
            ))
        if affix_col is not None:
            fields.append(_field(
                workbook, links_sheet, link_row, affix_col, enum_domains, catalog,
                label="词条%d 词条" % slot,
            ))

        affix_id = _text(_cell(link_row, affix_col)) if affix_col else ""
        affix_row = _sheet_row(affixes, affix_id)
        if affix_row is None:
            continue
        _register(owners, AFFIX_FILE, AFFIX_DEFS_SHEET, affix_row, entity_id)
        for column_name, cn in AFFIX_DETAILS:
            column = _col(affixes, column_name)
            if column is None:
                continue
            fields.append(_field(
                workbook, affixes, affix_row, column, enum_domains, catalog,
                label="词条%d %s" % (slot, cn),
            ))

    count = len(links)
    if not owner_id:
        hint = "该宿主没有关联行，无法挂词条"
    elif count > AFFIX_MAX_LINKS:
        hint = "该宿主已挂 %d 条词条，超过 %d 条上限；请先删除多余行" % (
            count, AFFIX_MAX_LINKS)
    elif count == AFFIX_MAX_LINKS:
        hint = "该宿主已挂满 %d 条词条" % AFFIX_MAX_LINKS
    else:
        hint = ""

    options = [
        {
            "value": affix_id,
            "label": meta.get("label") or affix_id,
            "details": list(meta.get("details") or []),
        }
        for affix_id, meta in catalog.row_meta(
            AFFIX_FILE, AFFIX_DEFS_SHEET
        ).items()
    ]

    return {
        "title": "词条",
        "fields": fields,
        "affix": {
            "ownerKind": owner_kind,
            "ownerId": owner_id,
            "count": count,
            "max": AFFIX_MAX_LINKS,
            "canAdd": bool(owner_id) and count < AFFIX_MAX_LINKS,
            "options": options,
            "hint": hint,
        },
    }


# ── 武器 / 子弹 ─────────────────────────────────────────────────────────
def _weapon_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    char_weapons = _get_sheet(workbook, "characters", "Weapons")
    combat_weapons = _get_sheet(workbook, "combat", "Weapons")
    objects = _get_sheet(workbook, "combat", "Objects")

    _register(owners, "characters", "Weapons", row_record, entity_id)
    sections = [{
        "title": "角色武器",
        "fields": _all_column_fields(
            workbook, char_weapons, row_record, enum_domains, catalog
        ),
    }]

    combat_id = _text(_cell(row_record, _col(char_weapons, "CombatWeaponId")))
    combat_row = _sheet_row(combat_weapons, combat_id)
    if combat_row is not None:
        _register(owners, "combat", "Weapons", combat_row, entity_id)
        sections.append({
            "title": "战斗武器",
            "fields": _all_column_fields(
                workbook, combat_weapons, combat_row, enum_domains, catalog
            ),
        })

    object_id = _text(_cell(combat_row, _col(combat_weapons, "ObjectId"))) if combat_row else ""
    object_row = _sheet_row(objects, object_id)
    if object_row is not None:
        _register(owners, "combat", "Objects", object_row, entity_id)
        sections.append({
            "title": "物件",
            "fields": _all_column_fields(
                workbook, objects, object_row, enum_domains, catalog
            ),
        })

    sections.append(_affix_section(
        workbook, catalog, enum_domains, owners, entity_id, "Weapon", combat_id
    ))
    return sections


def _projectile_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "combat", "Projectiles")
    objects = _get_sheet(workbook, "combat", "Objects")

    _register(owners, "combat", "Projectiles", row_record, entity_id)
    sections = [{
        "title": "子弹",
        "fields": _all_column_fields(
            workbook, sheet, row_record, enum_domains, catalog
        ),
    }]

    object_id = _text(_cell(row_record, _col(sheet, "ObjectId")))
    object_row = _sheet_row(objects, object_id)
    if object_row is not None:
        _register(owners, "combat", "Objects", object_row, entity_id)
        sections.append({
            "title": "物件",
            "fields": _all_column_fields(
                workbook, objects, object_row, enum_domains, catalog
            ),
        })

    sections.append(_affix_section(
        workbook, catalog, enum_domains, owners, entity_id, "Projectile", entity_id
    ))
    return sections


# ── 技能包 ──────────────────────────────────────────────────────────────
def _skill_sections(workbook, catalog, enum_domains, owners, entity_id, rows):
    sheet = _get_sheet(workbook, "characters", "SkillLoads")
    fields = []
    if sheet is not None:
        slot_column = _col(sheet, "Slot")
        skip = ("LoadoutId", "Slot")
        for row in rows:
            _register(owners, "characters", "SkillLoads", row, entity_id)
            slot = _text(_cell(row, slot_column)) if slot_column else ""
            slot_label = catalog.slot_label(slot)
            for column in sheet.columns:
                if column["name"] in skip:
                    continue
                label = "%s %s" % (slot_label, column.get("label") or column["name"])
                fields.append(_field(
                    workbook, sheet, row, column, enum_domains, catalog, label=label,
                ))
    return [{"title": "技能", "fields": fields}, {"title": "词条", "fields": []}]


# ── 组装 ────────────────────────────────────────────────────────────────
def _add_entity(family, entity_id, sections, meta):
    entry = meta.get(entity_id) or {}
    label = entry.get("label") or entity_id
    family["list"].append({
        "id": entity_id,
        "label": label,
        "description": entry.get("description") or "",
        "details": list(entry.get("details") or []),
    })
    family["forms"][entity_id] = {
        "id": entity_id,
        "label": label,
        "sections": sections,
    }


def build_entities(workbook, catalog, enum_domains):
    """返回五族实体视图。``sharedBy`` 在全部实体构建完后统一回填。"""
    owners = {}
    families = {key: {"title": title, "list": [], "forms": {}}
                for key, title in _FAMILY_TITLES}

    # 人物 / 怪物（Characters）
    char_sheet = _get_sheet(workbook, "characters", "Characters")
    char_meta = catalog.row_meta("characters", "Characters")
    char_rows = []
    char_ids = set()
    if char_sheet is not None:
        id_column = _col(char_sheet, "Id")
        kind_column = _col(char_sheet, "Kind")
        for row in char_sheet.rows:
            rid = _text(_cell(row, id_column)) if id_column else ""
            if not rid:
                continue
            char_ids.add(rid)
            kind = _text(_cell(row, kind_column)) if kind_column else ""
            char_rows.append((rid, kind, row))

    for rid, kind, row in char_rows:
        if kind == "Player":
            _add_entity(
                families["characters"], rid,
                _character_sections(workbook, catalog, enum_domains, owners, rid, row),
                char_meta,
            )
    for rid, kind, row in char_rows:
        if kind != "Player":
            _add_entity(
                families["monsters"], rid,
                _character_sections(workbook, catalog, enum_domains, owners, rid, row),
                char_meta,
            )

    # 怪物（仅 combat/Objects 的 tag.actor）
    objects_sheet = _get_sheet(workbook, "combat", "Objects")
    objects_meta = catalog.row_meta("combat", "Objects")
    if objects_sheet is not None:
        id_column = _col(objects_sheet, "Id")
        tags_column = _col(objects_sheet, "Tags")
        for row in objects_sheet.rows:
            rid = _text(_cell(row, id_column)) if id_column else ""
            if not rid or rid in char_ids:
                continue
            tags = _text(_cell(row, tags_column)) if tags_column else ""
            if "tag.actor" not in tags:
                continue
            _add_entity(
                families["monsters"], rid,
                _object_monster_sections(
                    workbook, catalog, enum_domains, owners, rid, row
                ),
                objects_meta,
            )

    # 武器
    weapon_sheet = _get_sheet(workbook, "characters", "Weapons")
    weapon_meta = catalog.row_meta("characters", "Weapons")
    if weapon_sheet is not None:
        id_column = _col(weapon_sheet, "Id")
        for row in weapon_sheet.rows:
            rid = _text(_cell(row, id_column)) if id_column else ""
            if not rid:
                continue
            _add_entity(
                families["weapons"], rid,
                _weapon_sections(workbook, catalog, enum_domains, owners, rid, row),
                weapon_meta,
            )

    # 子弹
    projectile_sheet = _get_sheet(workbook, "combat", "Projectiles")
    projectile_meta = catalog.row_meta("combat", "Projectiles")
    if projectile_sheet is not None:
        id_column = _col(projectile_sheet, "Id")
        for row in projectile_sheet.rows:
            rid = _text(_cell(row, id_column)) if id_column else ""
            if not rid:
                continue
            _add_entity(
                families["projectiles"], rid,
                _projectile_sections(
                    workbook, catalog, enum_domains, owners, rid, row
                ),
                projectile_meta,
            )

    # 技能（按 LoadoutId 分组，保持首次出现顺序）
    loads_sheet = _get_sheet(workbook, "characters", "SkillLoads")
    loads_meta = catalog.row_meta("characters", "SkillLoads")
    if loads_sheet is not None:
        groups = {}
        for row in loads_sheet.rows:
            if not row["values"]:
                continue
            rid = _text(row["values"][0])
            if not rid:
                continue
            groups.setdefault(rid, []).append(row)
        for rid, rows in groups.items():
            _add_entity(
                families["skills"], rid,
                _skill_sections(workbook, catalog, enum_domains, owners, rid, rows),
                loads_meta,
            )

    # sharedBy 回填：该源行还出现在哪些实体里。
    for family in families.values():
        for entity_id, form in family["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    key = (field["file"], field["sheet"], field["row"])
                    field["sharedBy"] = sorted(
                        owners.get(key, set()) - {entity_id}
                    )

    return families


# ── 自检 ────────────────────────────────────────────────────────────────
def _value_equal(left, right):
    if left is None:
        return right is None or (isinstance(right, str) and right == "")
    if right is None:
        return isinstance(left, str) and left == ""
    if isinstance(left, bool) or isinstance(right, bool):
        return left == right
    if isinstance(left, (int, float)) and isinstance(right, (int, float)):
        return abs(float(left) - float(right)) < 1e-9
    return left == right


def _check_field(workbook, field):
    try:
        sheet_model = workbook.sheet(field["file"], field["sheet"])
    except (KeyError, ValueError):
        return "Sheet 不存在 %s/%s" % (field["file"], field["sheet"])
    column = field["column"]
    if not (1 <= column <= len(sheet_model.columns)):
        return "列号越界 %d（共 %d 列）" % (column, len(sheet_model.columns))
    row = next(
        (r for r in sheet_model.rows if r["row"] == field["row"]), None
    )
    if row is None:
        return "行不存在 %d" % field["row"]
    actual = row["values"][column - 1]
    if not _value_equal(actual, field["value"]):
        return "值不符 第%d行第%d列 表=%r Field=%r" % (
            field["row"], column, actual, field["value"]
        )
    return None


def affix_selftest(workbook, entities):
    """词条区自检；0 = 通过，失败打印中文原因并返回 1。不写盘。"""
    sections = []
    try:
        for key in ("weapons", "projectiles"):
            family = entities.get(key) or {}
            forms = family.get("forms") or {}
            if not forms:
                print("[affix selftest] %s 没有实体，无法验证词条区" % key)
                return 1
            for entity_id, form in forms.items():
                found = None
                for section in form.get("sections") or []:
                    if section.get("title") == "词条":
                        found = section
                        break
                if found is None:
                    print("[affix selftest] %s/%s 缺少「词条」分区" % (key, entity_id))
                    return 1
                sections.append((key, entity_id, found))
    except Exception as exc:
        print("[affix selftest] 遍历词条区失败：%s" % exc)
        return 1

    if not any(section.get("fields") for _, _, section in sections):
        print("[affix selftest] 所有「词条」分区都是空的（期望 proj_bullet_501 有词条）")
        return 1

    for key, entity_id, section in sections:
        for field in section.get("fields") or []:
            reason = _check_field(workbook, field)
            if reason:
                print("[affix selftest] %s/%s 词条字段失败：%s"
                      % (key, entity_id, reason))
                return 1

    target = None
    for key, entity_id, section in sections:
        affix = section.get("affix") or {}
        if affix.get("count") == 3:
            target = (key, entity_id, affix)
            break
    if target is None:
        print("[affix selftest] 找不到挂 3 条词条的武器/子弹实体")
        return 1

    key, entity_id, affix = target
    owner_kind = affix.get("ownerKind")
    owner_id = affix.get("ownerId")
    free = first_free_affix_slot(affix_used_slots(workbook, owner_kind, owner_id))
    if free != 3:
        print("[affix selftest] %s/%s 下一个空闲槽应为 3，实际 %r"
              % (key, entity_id, free))
        return 1
    if first_free_affix_slot([0, 1, 2, 3]) is not None:
        print("[affix selftest] 满槽时 first_free_affix_slot 应返回 None")
        return 1

    print("affix=ok")
    return 0


def entity_selftest():
    """0 = 通过；失败打印中文原因并返回 1。不写盘。"""
    try:
        workbook = model_mod.WorkbookModel().load()
        catalog = DisplayCatalog(workbook)
        enum_domains = schema_rules.load_enum_domains()
        entities = build_entities(workbook, catalog, enum_domains)
    except Exception as exc:
        print("[entity selftest] 构建失败：%s" % exc)
        return 1

    expectations = (
        ("characters", 5, ">="),
        ("weapons", 13, "=="),  # T150 新增 ak47
        ("projectiles", 7, "=="),
        ("monsters", 5, ">="),
        ("skills", 10, ">="),
    )
    for key, expected, op in expectations:
        count = len(entities[key]["list"])
        ok = count >= expected if op == ">=" else count == expected
        if not ok:
            print("[entity selftest] %s 实体数 %d，期望 %s %d"
                  % (key, count, op, expected))
            return 1

    for key, _ in _FAMILY_TITLES:
        for entity_id, form in entities[key]["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    reason = _check_field(workbook, field)
                    if reason:
                        print("[entity selftest] %s/%s 失败：%s"
                              % (key, entity_id, reason))
                        return 1

    code = affix_selftest(workbook, entities)
    if code != 0:
        return 1

    print("entity=ok")
    return 0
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
    if editor not in ("enum", "fk", "ref-list", "asset"):
        return []
    if editor == "asset":
        return [
            {"value": path, "label": path.rsplit("/", 1)[-1], "details": []}
            for path in enriched.get("options") or []
        ]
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
        "columnName": column.get("name"),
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
    """PackId → StatPacks 每个 StatId 一个 Field（T183 起数值包只存在于 characters.xlsx）。"""
    if not pack_id:
        return []
    sheet_model = _get_sheet(workbook, "characters", "StatPacks")
    rows = _sheet_rows(sheet_model, pack_id)
    if not rows:
        return []
    value_column = _col(sheet_model, "Value")
    stat_column = _col(sheet_model, "StatId")
    if value_column is None:
        return []
    fields = []
    for row in rows:
        _register(owners, "characters", "StatPacks", row, entity_id)
        stat_id = _text(_cell(row, stat_column)) if stat_column else ""
        label = catalog.stat_label(stat_id) if stat_id else (
            value_column.get("label") or "属性"
        )
        fields.append(_field(
            workbook, sheet_model, row, value_column,
            enum_domains, catalog, label=label,
        ))
    return fields


# ── 角色（人物 / 怪物共用；T195 起 Actors 一行即全部） ─────────────────
_CHARACTER_IDENTITY = (
    "Id", "DisplayKey", "DisplayName", "VariantTag", "Group",
    "Kind", "DefaultTeam", "Control", "Modules", "HitRadius", "HitHeight",
)


def _character_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "characters", "Actors")
    if sheet is None:
        return [{"title": "身份", "fields": []}, {"title": "基础数值", "fields": []},
                {"title": "技能", "fields": []}, {"title": "外观", "fields": []},
                {"title": "词条", "fields": []}]

    _register(owners, "characters", "Actors", row_record, entity_id)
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
    sections.append({
        "title": "词条",
        "fields": _named_fields(
            workbook, sheet, row_record, ("Affixes", "StartingEquipment"),
            enum_domains, catalog,
        ),
    })
    return sections


def _art_pack_fields(workbook, catalog, enum_domains, owners, entity_id,
                     sheet, row_record, column_name="ArtPack"):
    """把某行引用的 ArtPacks 行展开成完整外观字段。

    与人物页「外观 · …」同一套字段/标签前缀：实体页不该只看到一个外键。
    引用为空或目标行不存在时返回 []（不抛）。
    """
    column = _col(sheet, column_name)
    pack_id = _text(_cell(row_record, column)) if column else ""
    if not pack_id:
        return []
    pack_sheet = _get_sheet(workbook, "combat", "ArtPacks")
    pack_row = _sheet_row(pack_sheet, pack_id)
    if pack_row is None:
        return []
    _register(owners, "combat", "ArtPacks", pack_row, entity_id)
    fields = []
    for pack_column in pack_sheet.columns:
        if pack_column["index"] == 1:  # 跳过 Id
            continue
        fields.append(_field(
            workbook, pack_sheet, pack_row, pack_column, enum_domains, catalog,
            label="外观 · " + (pack_column.get("label") or pack_column["name"]),
        ))
    return fields


def _character_appearance(workbook, catalog, enum_domains, owners, entity_id,
                          char_sheet, char_row):
    """外观：T195 后 VisualPack/CameraPack/Weapon 都在 Actors 同一行。"""
    fields = _named_fields(
        workbook, char_sheet, char_row, ("VisualPack", "CameraPack"),
        enum_domains, catalog,
    )

    fields.extend(_art_pack_fields(
        workbook, catalog, enum_domains, owners, entity_id,
        char_sheet, char_row, "VisualPack",
    ))

    camera_column = _col(char_sheet, "CameraPack")
    camera_id = _text(_cell(char_row, camera_column)) if camera_column else ""
    if camera_id:
        camera_sheet = _get_sheet(workbook, "characters", "CameraPacks")
        camera_row = _sheet_row(camera_sheet, camera_id)
        if camera_row is not None:
            _register(owners, "characters", "CameraPacks", camera_row, entity_id)
            for pack_column in camera_sheet.columns:
                if pack_column["index"] == 1:  # 跳过 Id
                    continue
                fields.append(_field(
                    workbook, camera_sheet, camera_row, pack_column,
                    enum_domains, catalog,
                    label="相机 · "
                    + (pack_column.get("label") or pack_column["name"]),
                ))

    weapon_column = _col(char_sheet, "Weapon")
    weapon_id = _text(_cell(char_row, weapon_column)) if weapon_column else ""
    if weapon_id:
        weapon_sheet = _get_sheet(workbook, "combat", "Weapons")
        weapon_row = _sheet_row(weapon_sheet, weapon_id)
        if weapon_row is not None:
            _register(owners, "combat", "Weapons", weapon_row, entity_id)
    return fields


# ── 武器 / 子弹 ─────────────────────────────────────────────────────────
def _weapon_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "combat", "Weapons")

    _register(owners, "combat", "Weapons", row_record, entity_id)
    sections = [{
        "title": "武器",
        "fields": _all_column_fields(
            workbook, sheet, row_record, enum_domains, catalog
        ),
    }]
    sections.append({
        "title": "外观",
        "fields": _art_pack_fields(
            workbook, catalog, enum_domains, owners, entity_id, sheet, row_record),
    })
    return sections


def _projectile_sections(workbook, catalog, enum_domains, owners, entity_id, row_record):
    sheet = _get_sheet(workbook, "combat", "Projectiles")

    _register(owners, "combat", "Projectiles", row_record, entity_id)
    sections = [{
        "title": "子弹",
        "fields": _all_column_fields(
            workbook, sheet, row_record, enum_domains, catalog
        ),
    }]
    sections.append({
        "title": "外观",
        "fields": _art_pack_fields(
            workbook, catalog, enum_domains, owners, entity_id, sheet, row_record,
            "ArtPack"),
    })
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

    # 人物 / 怪物（T195：Actors 一行即角色定义 + 装配 + 变体）
    char_sheet = _get_sheet(workbook, "characters", "Actors")
    char_meta = catalog.row_meta("characters", "Actors")
    char_rows = []
    if char_sheet is not None:
        id_column = _col(char_sheet, "Id")
        kind_column = _col(char_sheet, "Kind")
        for row in char_sheet.rows:
            rid = _text(_cell(row, id_column)) if id_column else ""
            if not rid:
                continue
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

    # 武器（combat.xlsx/Weapons 是唯一真源）
    weapon_sheet = _get_sheet(workbook, "combat", "Weapons")
    weapon_meta = catalog.row_meta("combat", "Weapons")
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


def _option_counts(workbook):
    """Options 按 Type 计数；缺表返回 None（调用方跳过）。"""
    sheet = _get_sheet(workbook, "progression", "Options")
    type_col = _col(sheet, "Type") if sheet is not None else None
    if sheet is None or type_col is None:
        return None
    counts = {"Relic": 0, "LevelUp": 0, "Equipment": 0}
    for row in sheet.rows:
        type_id = _text(_cell(row, type_col))
        if type_id in counts:
            counts[type_id] += 1
    return counts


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
        ("characters", 1, ">="),
        ("weapons", 1, "=="),
        ("projectiles", 1, "=="),
        ("monsters", 1, ">="),
        ("skills", 1, ">="),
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

    # 漂移断言：实体只要引用了非空外观包（ArtPack/VisualPack），
    # 表单里就必须出现展开后的「外观 · 」字段；否则等于只给用户一个外键。
    for key, _ in _FAMILY_TITLES:
        for entity_id, form in entities[key]["forms"].items():
            fields = [f for s in form["sections"] for f in s["fields"]]
            has_pack = any(
                f.get("columnName") in ("ArtPack", "VisualPack")
                and _text(f.get("value"))
                for f in fields
            )
            expanded = any(f["label"].startswith("外观 · ") for f in fields)
            if has_pack and not expanded:
                print("[entity selftest] %s/%s 引用了外观包但没有展开外观字段"
                      % (key, entity_id))
                return 1

    counts = _option_counts(workbook)
    if counts is not None:
        for type_id, count in counts.items():
            if count != 1:
                print("[entity selftest] Options %s 行数 %d，期望 1"
                      % (type_id, count))
                return 1

    print("entity=ok")
    return 0
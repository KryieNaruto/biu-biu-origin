"""实体视图后端：把分散在多个 Sheet 的行聚合成「人物 / 怪物 / 武器 / 子弹 / 技能」。

只读，不写盘。每个 Field 直接指回它的源单元格
``(file, sheet, Excel 物理行, 1-based 数字列)``，前端可据此就地编辑。
组件定义见 ``components.py``；每个实体只编辑自己的数据行。

列富集与 server 共用 ``schema_rules.enrich_column``，不另写一套。
"""
from __future__ import annotations

try:
    import components
    import model as model_mod
    import schema_rules
    from components import DELIVERY_MODULES
    from display import DisplayCatalog
except ImportError:  # 以包方式导入时（测试）
    from . import components
    from . import model as model_mod
    from . import schema_rules
    from .components import DELIVERY_MODULES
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
def _expand_pack(workbook, catalog, enum_domains, pack_id):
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


def _character_sections(workbook, catalog, enum_domains, row_record):
    sheet = _get_sheet(workbook, "characters", "Actors")
    if sheet is None:
        return [{"title": "身份", "fields": []}, {"title": "基础数值", "fields": []},
                {"title": "技能", "fields": []}, {"title": "外观", "fields": []},
                {"title": "词条", "fields": []}]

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
        "fields": _expand_pack(workbook, catalog, enum_domains, base_id),
    })

    growth_id = _text(_cell(row_record, _col(sheet, "GrowthPackage")))
    if growth_id:
        sections.append({
            "title": "成长数值",
            "fields": _expand_pack(workbook, catalog, enum_domains, growth_id),
        })

    skill_fields = _named_fields(
        workbook, sheet, row_record, ("SkillLoadout",), enum_domains, catalog
    )
    sections.append({"title": "技能", "fields": skill_fields})

    sections.extend(_character_appearance_sections(
        workbook, catalog, enum_domains, sheet, row_record
    ))
    sections.append({
        "title": "词条",
        "fields": _named_fields(
            workbook, sheet, row_record, ("Affixes", "StartingEquipment"),
            enum_domains, catalog,
        ),
    })
    return sections


def _component_section(workbook, catalog, enum_domains, component_key, row_id):
    """按组件注册表渲染一段表单；row_id 为空或目标行不存在时返回 None。

    字段落点 = 该实体自己的组件数据行（外观包 / 相机包），不指向别的实体。
    """
    spec = components.COMPONENTS.get(component_key)
    if spec is None or not row_id:
        return None
    sheet = _get_sheet(workbook, spec["file"], spec["sheet"])
    if sheet is None:
        return None
    row = _sheet_row(sheet, row_id)
    if row is None:
        return None
    fields = []
    for name in spec["fields"]:
        column = _col(sheet, name)
        if column is None:
            continue
        field = _field(
            workbook, sheet, row, column, enum_domains, catalog,
            label=spec["title"] + " · " + (column.get("label") or name),
        )
        field["component"] = component_key
        fields.append(field)
    return {"title": spec["title"], "fields": fields, "component": component_key}


def _character_appearance_sections(workbook, catalog, enum_domains,
                                   char_sheet, char_row):
    """外观段：VisualPack / CameraPack 外键 + 各自的组件数据行。"""
    fk_fields = _named_fields(
        workbook, char_sheet, char_row, ("VisualPack", "CameraPack"),
        enum_domains, catalog,
    )

    visual_id = _text(_cell(char_row, _col(char_sheet, "VisualPack")))
    app = _component_section(
        workbook, catalog, enum_domains, "appearance", visual_id,
    )
    sections = [{
        "title": "外观",
        "fields": fk_fields + (app["fields"] if app else []),
    }]

    camera_id = _text(_cell(char_row, _col(char_sheet, "CameraPack")))
    cam = _component_section(
        workbook, catalog, enum_domains, "camera", camera_id,
    )
    if cam:
        sections.append(cam)
    return sections


# ── 武器 / 子弹 ─────────────────────────────────────────────────────────
def _delivery_module(delivery):
    """投送方式 → (全部模块字段并集, 该投送方式的模块或 None)。

    未登记的投送方式返回 (set(), None)，武器段照常渲染全部列。
    """
    all_names = set()
    for spec in DELIVERY_MODULES.values():
        all_names.update(spec.get("fields") or ())
    return all_names, DELIVERY_MODULES.get(delivery)


def _weapon_sections(workbook, catalog, enum_domains, row_record):
    sheet = _get_sheet(workbook, "combat", "Weapons")

    delivery = _text(_cell(row_record, _col(sheet, "Delivery")))
    module_fields, module = _delivery_module(delivery)

    # 「武器」段只放不属于任何投送方式模块、且不是 T241 属性包入口的列，保持原列顺序；Id 仍只读。
    base_fields = [
        _field(
            workbook, sheet, row_record, column, enum_domains, catalog,
            readonly=column["index"] == 1,
        )
        for column in sheet.columns
        if column["name"] not in module_fields and column["name"] != "BasePackage"
    ]
    sections = [{"title": "武器", "fields": base_fields}]

    # T241：武器包含「人物包含的属性」——与人物页同一套数值组件（StatPacks 行）。
    stat_fields = _named_fields(
        workbook, sheet, row_record, ("BasePackage",), enum_domains, catalog
    )
    base_id = _text(_cell(row_record, _col(sheet, "BasePackage")))
    stat_fields.extend(_expand_pack(workbook, catalog, enum_domains, base_id))
    sections.append({"title": "基础数值", "fields": stat_fields})

    if module and module.get("fields"):
        sections.append({
            "title": module["title"],
            "fields": _named_fields(
                workbook, sheet, row_record, module["fields"],
                enum_domains, catalog,
            ),
        })

    pack_id = _text(_cell(row_record, _col(sheet, "ArtPack")))
    app = _component_section(
        workbook, catalog, enum_domains, "appearance", pack_id,
    )
    sections.append(app or {"title": "外观", "fields": []})
    return sections


def _projectile_sections(workbook, catalog, enum_domains, row_record):
    sheet = _get_sheet(workbook, "combat", "Projectiles")

    sections = [{
        "title": "子弹",
        "fields": _all_column_fields(
            workbook, sheet, row_record, enum_domains, catalog
        ),
    }]
    pack_id = _text(_cell(row_record, _col(sheet, "ArtPack")))
    app = _component_section(
        workbook, catalog, enum_domains, "appearance", pack_id,
    )
    sections.append(app or {"title": "外观", "fields": []})
    return sections


# ── 技能包 ──────────────────────────────────────────────────────────────
def _skill_sections(workbook, catalog, enum_domains, rows):
    sheet = _get_sheet(workbook, "characters", "SkillLoads")
    fields = []
    if sheet is not None:
        slot_column = _col(sheet, "Slot")
        skip = ("LoadoutId", "Slot")
        for row in rows:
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


# ── 组件包归属（T237/T240）────────────────────────────────────────────────
def _component_owners(families):
    """组件包 → 引用它的实体 id 集合（外观包 / 相机包）。一个包应只被一个实体引用。"""
    owners = {}
    for key in ("characters", "monsters", "weapons", "projectiles"):
        for entity_id, form in families[key]["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    if field.get("columnName") not in ("VisualPack", "ArtPack", "CameraPack"):
                        continue
                    pack = _text(field.get("value"))
                    if pack:
                        owners.setdefault(pack, set()).add((key, entity_id))
    return owners


def build_entities(workbook, catalog, enum_domains):
    """返回五族实体视图。"""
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
                _character_sections(workbook, catalog, enum_domains, row),
                char_meta,
            )
    for rid, kind, row in char_rows:
        if kind != "Player":
            _add_entity(
                families["monsters"], rid,
                _character_sections(workbook, catalog, enum_domains, row),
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
                _weapon_sections(workbook, catalog, enum_domains, row),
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
                    workbook, catalog, enum_domains, row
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
                _skill_sections(workbook, catalog, enum_domains, rows),
                loads_meta,
            )

    # T237/T240：一个外观包/相机包只能属于一个实体——先统计归属，再把「别人的包」从外键下拉里藏掉。
    component_owner = _component_owners(families)
    for key in ("characters", "monsters", "weapons", "projectiles"):
        for entity_id, form in families[key]["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    if field.get("columnName") not in ("VisualPack", "ArtPack", "CameraPack"):
                        continue
                    current = _text(field.get("value"))
                    field["options"] = [
                        option for option in field.get("options") or []
                        if option["value"] == current
                        or not component_owner.get(option["value"])
                        or (key, entity_id) in component_owner[option["value"]]
                    ]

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

    # 断言一：同一组件（appearance）在四族里渲染出的字段签名必须完全一致。
    # 人物页把外观组件与外键合并在同一段，故按字段上的 component 标记取签名。
    baseline = None
    for key in ("characters", "monsters", "weapons", "projectiles"):
        for form in entities[key]["forms"].values():
            for section in form["sections"]:
                component_fields = [
                    f for f in section["fields"]
                    if f.get("component") == "appearance"
                ]
                if not component_fields:
                    continue
                signature = tuple(
                    (f["columnName"], f["label"], f["editor"], f["type"])
                    for f in component_fields
                )
                if baseline is None:
                    baseline = signature
                elif signature != baseline:
                    print("[entity selftest] 外观组件在 %s 与基准不一致" % key)
                    return 1

    # T241：武器与人物共用「基础数值」组件——同一组 StatId 标签，顺序一致。
    def _stat_labels(family_key):
        for form in entities[family_key]["forms"].values():
            for section in form["sections"]:
                if section.get("title") == "基础数值":
                    labels = [f["label"] for f in section["fields"]
                              if f.get("columnName") == "Value"]
                    if labels:
                        return labels
        return None

    character_stats = _stat_labels("characters")
    weapon_stats = _stat_labels("weapons")
    if character_stats and weapon_stats and character_stats != weapon_stats:
        print("[entity selftest] 武器与人物「基础数值」组件标签不一致")
        return 1

    # 断言二：外观/相机数据行不允许被多个实体共享（每个实体只编辑自己的行）。
    owners = {}
    for key in ("characters", "monsters", "weapons", "projectiles"):
        for entity_id, form in entities[key]["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    if field.get("component") not in ("appearance", "camera"):
                        continue
                    row_key = (field["file"], field["sheet"], field["row"])
                    owners.setdefault(row_key, set()).add((key, entity_id))
    for row_key, ids in owners.items():
        if len(ids) > 1:
            print("[entity selftest] 外观/相机数据行被多个实体共享：%s" % (row_key,))
            return 1

    # T237/T240：外键下拉里不得出现「已被其他实体占用」的外观包/相机包。
    component_owner = _component_owners(entities)
    for key in ("characters", "monsters", "weapons", "projectiles"):
        for entity_id, form in entities[key]["forms"].items():
            for section in form["sections"]:
                for field in section["fields"]:
                    if field.get("columnName") not in ("VisualPack", "ArtPack", "CameraPack"):
                        continue
                    for option in field.get("options") or []:
                        option_owners = component_owner.get(option["value"])
                        if option_owners and (key, entity_id) not in option_owners:
                            print(
                                "[entity selftest] %s/%s 的外键下拉包含其他实体"
                                "占用的外观包/相机包 %s" % (key, entity_id, option["value"])
                            )
                            return 1

    # 断言三：投送方式专属参数模块（注册表驱动，新增投送方式只改 components.DELIVERY_MODULES）。
    delivery_domain = set(enum_domains.get("WeaponDelivery") or ())
    weapons_sheet = _get_sheet(workbook, "combat", "Weapons")
    weapon_columns = (
        {c["name"] for c in weapons_sheet.columns}
        if weapons_sheet is not None else set()
    )
    module_fields = set()
    title_fields = {}
    for delivery, spec in DELIVERY_MODULES.items():
        # a. 注册表 key 必须是 WeaponDelivery 的合法枚举成员
        if delivery not in delivery_domain:
            print("[entity selftest] 投送方式模块 %r 不在 WeaponDelivery 枚举内（%s）"
                  % (delivery, sorted(delivery_domain)))
            return 1
        fields = tuple(spec.get("fields") or ())
        title_fields[spec.get("title")] = fields
        for name in fields:
            # b. 模块字段必须是 combat/Weapons 的真实列
            if name not in weapon_columns:
                print("[entity selftest] 投送方式模块 %r 的字段 %r 不是 combat/Weapons 的列"
                      % (delivery, name))
                return 1
            module_fields.add(name)

    # c. 模块字段只出现在标题匹配的段里且各一次；非模块列不得混进模块段。
    for entity_id, form in entities["weapons"]["forms"].items():
        row = _sheet_row(weapons_sheet, entity_id)
        delivery = _text(_cell(row, _col(weapons_sheet, "Delivery")))
        selected = DELIVERY_MODULES.get(delivery) or {}
        selected_fields = set(selected.get("fields") or ())
        selected_title = selected.get("title")
        seen = {}
        for section in form["sections"]:
            title = section.get("title")
            is_module_section = title in title_fields
            allowed = set(title_fields.get(title) or ())
            for field in section["fields"]:
                name = field.get("columnName")
                if is_module_section:
                    if name not in allowed:
                        print("[entity selftest] 武器 %s 的 %r 段出现不属于该模块的字段 %r"
                              % (entity_id, title, name))
                        return 1
                    seen[name] = seen.get(name, 0) + 1
                elif name in module_fields:
                    print("[entity selftest] 武器 %s 的模块字段 %r 出现在非模块段 %r"
                          % (entity_id, name, title))
                    return 1
        for name in module_fields:
            expected = 1 if name in selected_fields else 0
            if seen.get(name, 0) != expected:
                print("[entity selftest] 武器 %s 的模块字段 %r 出现 %d 次，期望 %d 次"
                      % (entity_id, name, seen.get(name, 0), expected))
                return 1
        if selected_fields:
            section = next(
                (s for s in form["sections"] if s.get("title") == selected_title), None
            )
            names = {f.get("columnName") for f in (section["fields"] if section else [])}
            if section is None or not selected_fields <= names:
                print("[entity selftest] 武器 %s 的 %r 段字段不全（缺 %r）"
                      % (entity_id, selected_title, sorted(selected_fields - names)))
                return 1

    # d. 真实武器行 rifle_202：Projectile 含「子弹参数」五字段；视作 Melee 时该段不出现。
    rifle = entities["weapons"]["forms"].get("rifle_202")
    if rifle is None:
        print("[entity selftest] 缺少真实武器行 rifle_202")
        return 1
    bullet_section = next(
        (s for s in rifle["sections"] if s.get("title") == "子弹参数"), None
    )
    if bullet_section is None:
        print("[entity selftest] rifle_202（Delivery=Projectile）缺少「子弹参数」段")
        return 1
    bullet_names = {f.get("columnName") for f in bullet_section["fields"]}
    missing = set(DELIVERY_MODULES["Projectile"]["fields"]) - bullet_names
    if missing:
        print("[entity selftest] rifle_202 的「子弹参数」段缺字段 %r" % (sorted(missing),))
        return 1

    rifle_row = _sheet_row(weapons_sheet, "rifle_202")
    delivery_column = _col(weapons_sheet, "Delivery")
    if rifle_row is None or delivery_column is None:
        print("[entity selftest] 无法构造 Melee 检查：rifle_202 行或 Delivery 列缺失")
        return 1
    fake_row = dict(rifle_row)
    fake_row["values"] = list(rifle_row["values"])
    fake_row["values"][delivery_column["index"] - 1] = "Melee"
    melee_sections = _weapon_sections(workbook, catalog, enum_domains, fake_row)
    if any(s.get("title") == "子弹参数" for s in melee_sections):
        print("[entity selftest] Delivery=Melee 时仍渲染了「子弹参数」段")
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
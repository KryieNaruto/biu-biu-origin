"""预设显示层：把表里的英文 id 翻成中文，并提供悬浮数值元数据。

这一层**不改数据、不写盘**，只做「读表 → 生成展示信息」：
- 中文名优先取 ``config/preset_display.json`` 的 ``names`` 覆盖；
- 其次按 Sheet 语义回退：Note / DisplayKey→l10n / DisplayName / 派生规则 / 原 id；
- 悬浮 details 从目标行本身取列值（最多 60 条，避免超大响应）。

零第三方依赖：只用标准库 + openpyxl（读 xlsx）。
"""
from __future__ import annotations

import json
from pathlib import Path

from openpyxl import load_workbook

try:
    import model as model_mod
    import schema_rules
except ImportError:  # 以包方式导入时（测试）
    from . import model as model_mod
    from . import schema_rules

ROOT = model_mod.ROOT

#: 单行悬浮 details 的条数上限，防止个别大 Sheet 把响应撑爆。
MAX_DETAILS = 60

#: 派生规则会特殊处理的 Sheet（没有「一个 id 一行」的天然标签）。
_DERIVED_SHEETS = ("StatPacks", "SkillLoads")


def _text(value) -> str:
    """单元格值 → 去空白字符串（None 视为空串）。"""
    return "" if value is None else str(value).strip()


def _fmt(value) -> str:
    """数字展示：整数值去掉 ``.0`` 尾巴，其余原样。"""
    if value is None:
        return ""
    if isinstance(value, bool):
        return "是" if value else "否"
    if isinstance(value, float) and value.is_integer():
        return str(int(value))
    return str(value).strip()


class DisplayCatalog:
    """一张工作簿的显示目录；构造后按需缓存各 Sheet 的行与 id 索引。"""

    def __init__(self, workbook_model, root=None):
        self.workbook = workbook_model
        self.root = Path(root) if root is not None else ROOT
        self.cfg = self._load_config()
        self.l10n = self._load_l10n()
        self._row_cache = {}
        self._meta_cache = {}
        self._owners = None

    # ── 配置 / 本地化 ────────────────────────────────────────────────────
    def _load_config(self):
        """读 display 配置；缺失或非法一律回退空 dict（不抛）。"""
        try:
            data = json.loads((self.root / "config" / "preset_display.json").read_text(encoding="utf-8"))
        except (OSError, ValueError, UnicodeDecodeError):
            return {}
        return data if isinstance(data, dict) else {}

    def _load_l10n(self):
        """读 l10n.xlsx 的 L10n Sheet：第 6 行起，A 列 Key、B 列中文。"""
        path = self.root / "data" / "excel" / "l10n.xlsx"
        try:
            wb = load_workbook(path, read_only=True, data_only=True)
        except (OSError, ValueError, KeyError):
            return {}
        try:
            ws = wb["L10n"] if "L10n" in wb.sheetnames else wb.worksheets[0]
            table = {}
            for row in ws.iter_rows(min_row=6, max_col=2, values_only=True):
                key = _text(row[0]) if row else ""
                if not key:
                    continue
                table[key] = _text(row[1]) if len(row) > 1 else ""
            return table
        except Exception:  # 坏表也只当没有中文，绝不影响编辑器启动
            return {}
        finally:
            try:
                wb.close()
            except Exception:
                pass

    # ── 行索引 ──────────────────────────────────────────────────────────
    def _rows(self, file, sheet):
        """``{id: [行记录, ...]}``；第一列即 id（StatPacks/SkillLoads 会一 id 多行）。"""
        key = (file, sheet)
        if key in self._row_cache:
            return self._row_cache[key]
        if sheet == "_Meta":
            self._row_cache[key] = {}
            return {}
        try:
            sheet_model = self.workbook.sheet(file, sheet)
        except (KeyError, ValueError):
            self._row_cache[key] = {}
            return {}

        names = [c["name"] for c in sheet_model.columns]
        index = {}
        for row in sheet_model.rows:
            values = row["values"]
            rid = _text(values[0]) if values else ""
            if not rid:
                continue
            record = {"_row": row["row"]}
            for i, name in enumerate(names):
                record[name] = values[i] if i < len(values) else None
            index.setdefault(rid, []).append(record)
        self._row_cache[key] = index
        return index

    def _get(self, record, name):
        return record.get(name)

    # ── 名字覆盖 / 派生 owner ───────────────────────────────────────────
    def _override(self, file, sheet, rid):
        """``names`` 覆盖：支持扁平 ``{id: 中文}`` 或 ``{"file/sheet": {id: 中文}}``。"""
        names = self.cfg.get("names")
        if not isinstance(names, dict):
            return None
        value = names.get(rid)
        if isinstance(value, str) and value.strip():
            return value.strip()
        nested = names.get("%s/%s" % (file, sheet))
        if isinstance(nested, dict):
            value = nested.get(rid)
            if isinstance(value, str) and value.strip():
                return value.strip()
        return None

    def _owner_maps(self):
        """扫 Actors（T195 合并表），建 ``PackId → [owner…]`` 与 ``LoadoutId → [owner…]``。"""
        if self._owners is not None:
            return self._owners
        packs = {}
        loadouts = {}

        def add(mapping, key, owner):
            bucket = mapping.setdefault(key, [])
            if owner not in bucket:
                bucket.append(owner)

        for rid, records in self._rows("characters", "Actors").items():
            if not records:
                continue
            record = records[0]
            owner = (_text(record.get("DisplayName"))
                     or self.l10n.get(_text(record.get("DisplayKey"))) or rid)
            for column in ("BasePackage", "GrowthPackage", "EquipmentPackage"):
                pack_id = _text(record.get(column))
                if pack_id:
                    add(packs, pack_id, owner)
            loadout_id = _text(record.get("SkillLoadout"))
            if loadout_id:
                add(loadouts, loadout_id, owner)
        self._owners = (packs, loadouts)
        return self._owners

    # ── 标签 / 描述 ─────────────────────────────────────────────────────
    def _label(self, file, sheet, rid, records):
        override = self._override(file, sheet, rid)
        if override:
            return override

        record = records[0] if records else {}
        note = _text(record.get("Note"))
        display_key = _text(record.get("DisplayKey"))
        display_name = _text(record.get("DisplayName"))

        # 数值包 / 技能包：Note 是「每行备注」而不是包名，必须走派生。
        if sheet in _DERIVED_SHEETS:
            return self._derived_label(sheet, rid, records)

        # 人物：显示名 key 是显式约定的唯一名字来源。
        if sheet == "Actors":
            # T195 合并行：DisplayName 是 HUD 中文覆写，优先于 l10n(DisplayKey)。
            return display_name or self.l10n.get(display_key) or note or rid

        if sheet == schema_rules.AFFIX_DEFS_SHEET:
            if note:
                return note
            action = self._enum_label("AffixAction", _text(record.get("ActionKind")))
            trigger = self._enum_label("AffixTrigger", _text(record.get("Trigger")))
            derived = "·".join(part for part in (action, trigger) if part)
            return derived or rid

        # 其它表：人读备注优先，其次显示名，最后 id。
        return note or self.l10n.get(display_key) or display_name or rid

    def _derived_label(self, sheet, rid, records):
        record = records[0] if records else {}
        packs, loadouts = self._owner_maps()

        if sheet == "StatPacks":
            layer = self.layer_label(_text(record.get("Layer")))
            owners = packs.get(rid, [])
            if not owners:
                return "%s（%s数值包）" % (rid, layer)
            if len(owners) == 1:
                return "%s 的%s数值包" % (owners[0], layer)
            return "%s等 %d 个的%s数值包" % (owners[0], len(owners), layer)

        if sheet == "SkillLoads":
            owners = loadouts.get(rid, [])
            count = len(records)
            if not owners:
                return "%s（%d 条技能）" % (rid, count)
            if len(owners) == 1:
                return "%s 的技能包（%d 条）" % (owners[0], count)
            return "%s等 %d 个的技能包（%d 条）" % (owners[0], len(owners), count)

        return rid

    def _description(self, file, sheet, rid, records):
        record = records[0] if records else {}
        if sheet == "StatPacks":
            layer = self.layer_label(_text(record.get("Layer")))
            return "%s · %d 项属性" % (layer, len(records))
        if sheet == "SkillLoads":
            return "%d 条技能" % len(records)
        if sheet == "Actors":
            parts = [
                self._enum_label("ActorKind", _text(record.get("Kind"))),
                self._enum_label("TeamId", _text(record.get("DefaultTeam"))),
            ]
            return " · ".join(part for part in parts if part)
        if file == "combat" and sheet in ("Weapons", "Projectiles", "Effects"):
            parts = []
            key = _text(record.get("DisplayKey"))
            art = _text(record.get("ArtPack"))
            if key:
                parts.append("显示名：" + (self.l10n.get(key) or key))
            if art:
                parts.append("外观包：" + art)
            return " · ".join(parts)
        if sheet == schema_rules.AFFIX_DEFS_SHEET:
            parts = []
            trigger = self._enum_label("AffixTrigger", _text(record.get("Trigger")))
            if trigger:
                parts.append("触发：" + trigger)
            action = self._enum_label("AffixAction", _text(record.get("ActionKind")))
            if action:
                parts.append("动作：" + action)
            target = _text(record.get("Target"))
            if target:
                parts.append("目标：" + target)
            value = _fmt(record.get("Value"))
            if value:
                parts.append("数值：" + value)
            return " · ".join(parts)
        return _text(record.get("Note"))

    def _ref_label(self, file, sheet, rid):
        """引用 id → 目标行的中文 label；空/缺失回退 id，不抛。"""
        if not rid:
            return ""
        entry = self.row_meta(file, sheet).get(rid)
        return entry.get("label") if entry else rid

    def _ref_details(self, file, sheet, rid):
        """引用 id → 目标行的 details（用于人物行内嵌数值包属性）。"""
        if not rid:
            return []
        entry = self.row_meta(file, sheet).get(rid)
        return list(entry.get("details") or []) if entry else []

    # ── 悬浮明细 ────────────────────────────────────────────────────────
    def _details(self, file, sheet, rid, records):
        out = []

        def add(label, value):
            text = _fmt(value)
            if text:
                out.append([label, text])

        if sheet == "StatPacks":
            # 同一 PackId 的全部行 = 该包的完整属性表。
            for record in records:
                out.append([
                    self.stat_label(_text(record.get("StatId"))),
                    _fmt(record.get("Value")),
                ])
        elif sheet == "SkillLoads":
            for record in records:
                slot = self.slot_label(_text(record.get("Slot")))
                kind = self.skill_kind_label(_text(record.get("Kind")))
                parts = [kind] if kind else []
                cooldown = _fmt(record.get("CooldownSeconds"))
                if cooldown:
                    parts.append("冷却 %ss" % cooldown)
                mana = _fmt(record.get("ManaCost"))
                if mana:
                    parts.append("法力 %s" % mana)
                note = _text(record.get("Note"))
                if note:
                    parts.append(note)
                out.append([slot or "槽位", " · ".join(parts)])
        elif sheet == "Actors":
            # T195 合并行：角色定义 + 装配 + 变体引用全在同一行。
            record = records[0]
            add("类型", self._enum_label("ActorKind", _text(record.get("Kind"))))
            add("阵营", self._enum_label("TeamId", _text(record.get("DefaultTeam"))))
            add("控制", self._enum_label("ControlScheme", _text(record.get("Control"))))
            add("显示名", record.get("DisplayName"))
            add("变体标签", record.get("VariantTag"))
            add("装配分组", record.get("Group"))
            add("模块", record.get("Modules"))
            base = _text(record.get("BasePackage"))
            add("基础数值包", self._ref_label("characters", "StatPacks", base))
            add("成长数值包", self._ref_label(
                "characters", "StatPacks", _text(record.get("GrowthPackage"))))
            add("技能包", self._ref_label(
                "characters", "SkillLoads", _text(record.get("SkillLoadout"))))
            add("武器", self._ref_label(
                "combat", "Weapons", _text(record.get("Weapon"))))
            add("外观包", self._ref_label(
                "combat", "ArtPacks", _text(record.get("VisualPack"))))
            add("相机包", self._ref_label(
                "characters", "CameraPacks", _text(record.get("CameraPack"))))
            add("输入包", self._ref_label(
                "characters", "InputPacks", _text(record.get("InputPack"))))
            add("受击半径", record.get("HitRadius"))
            add("受击高度", record.get("HitHeight"))
            out.extend(self._ref_details("characters", "StatPacks", base))
        elif file == "combat" and sheet == "Weapons":
            add("显示名", record_value(records, "DisplayKey"))
            add("外观包", record_value(records, "ArtPack"))
            add("伤害", record_value(records, "BaseDamage"))
            add("触发", self._enum_label("WeaponTrigger", _text(records[0].get("Trigger"))))
            add("投递", self._enum_label("WeaponDelivery", _text(records[0].get("Delivery"))))
            add("射程", record_value(records, "Range"))
            add("射击间隔", record_value(records, "FireInterval"))
            add("弹速", record_value(records, "ProjectileSpeed"))
            add("穿透", record_value(records, "Pierce"))
            add("弹数", record_value(records, "PelletsPerShot"))
            add("子弹", record_value(records, "ProjectileRef"))
        elif sheet == "Projectiles":
            add("显示名", record_value(records, "DisplayKey"))
            add("外观包", record_value(records, "ArtPack"))
            add("运动", self._enum_label("ProjectileMotion", _text(records[0].get("Motion"))))
            add("速度", record_value(records, "Speed"))
            add("半径", record_value(records, "Radius"))
            add("伤害", record_value(records, "Damage"))
            add("寿命", record_value(records, "Lifetime"))
            add("穿透", record_value(records, "Pierce"))
        elif sheet == "ArtPacks":
            add("模型", record_value(records, "ModelPath"))
            add("缩放", record_value(records, "Scale"))
            add("动画", record_value(records, "AnimClips"))
            add("击中特效", record_value(records, "HitVisual"))
            add("死亡特效", record_value(records, "DeathVisual"))
            add("备注", record_value(records, "Note"))
        elif sheet == "Tags":
            add("家族", self._enum_label("TagFamily", _text(records[0].get("Family"))))
            add("组", self._enum_label("TagGroup", _text(records[0].get("Group"))))
            add("分类", record_value(records, "Category"))
            add("说明", record_value(records, "Note"))
        elif sheet == "Effects":
            add("显示名", record_value(records, "DisplayKey"))
            add("外观包", record_value(records, "ArtPack"))
            add("寿命", record_value(records, "Lifetime"))
            add("顿帧", record_value(records, "HitStopMs"))
            add("震屏", record_value(records, "ShakeIntensity"))
            add("备注", record_value(records, "Note"))
        elif sheet == schema_rules.AFFIX_DEFS_SHEET:
            add("触发", self._enum_label(
                "AffixTrigger", _text(record_value(records, "Trigger"))))
            add("动作", self._enum_label(
                "AffixAction", _text(record_value(records, "ActionKind"))))
            add("目标", record_value(records, "Target"))
            add("数值", record_value(records, "Value"))
            add("冷却秒", record_value(records, "CooldownSeconds"))
            add("最大次数", record_value(records, "MaxTriggers"))
            add("条件", record_value(records, "ConditionTags"))
            add("备注", record_value(records, "Note"))

        return out[:MAX_DETAILS]

    # ── 对外接口 ────────────────────────────────────────────────────────
    def row_meta(self, file, sheet):
        """``{id: {label, description, details}}``，覆盖该 Sheet 的全部数据行。"""
        key = (file, sheet)
        if key in self._meta_cache:
            return self._meta_cache[key]
        meta = {}
        for rid, records in self._rows(file, sheet).items():
            meta[rid] = {
                "label": self._label(file, sheet, rid, records),
                "description": self._description(file, sheet, rid, records),
                "details": self._details(file, sheet, rid, records),
            }
        self._meta_cache[key] = meta
        return meta

    def option_meta(self, file, sheet, column):
        """下拉/外键的 ``{value: meta}``。

        ``column`` 可以是列名字符串，也可以是 server 的「已富集列对象」（含
        ``options`` / ``targets``）。字符串模式不做选项过滤；对象模式按
        ``options`` 过滤到实际候选值。外键列会解析到目标 Sheet 的 row_meta。
        """
        options = None
        targets = None
        if isinstance(column, dict):
            options = column.get("options")
            targets = column.get("targets")
            column_name = _text(column.get("name"))
        else:
            column_name = _text(column)

        if targets is None:
            targets = schema_rules.FOREIGN_KEYS.get((file, sheet, column_name))

        sources = [(file, sheet)]
        if targets:
            sources = []
            for target in targets:
                if isinstance(target, dict):
                    sources.append((target.get("file"), target.get("sheet")))
                else:
                    sources.append((target[0], target[1]))

        merged = {}
        for src_file, src_sheet in sources:
            for rid, meta in self.row_meta(src_file, src_sheet).items():
                merged.setdefault(rid, meta)

        if options is not None:
            allowed = {_text(option) for option in options}
            merged = {rid: meta for rid, meta in merged.items() if rid in allowed}
        return merged

    def enum_meta(self, type_name):
        """枚举值 → ``{label, description, details}``；未登记时返回空 dict。

        ``StatId`` 没有独立的 ``enums`` 表，成员来自 ``stats``——这里特判，
        让「属性 id」与其它枚举一样能直接喂给前端下拉。
        """
        if type_name == "StatId":
            # 属性 id 的成员清单来自校验器（scripts/core/StatId.cs 解析结果），
            # 中文来自 config 的 stats；两边取并集，缺中文回退原 id。
            stats = self.cfg.get("stats")
            stats = stats if isinstance(stats, dict) else {}
            members = {}
            try:
                for stat_id in schema_rules.load_enum_domains().get("StatId") or []:
                    members[_text(stat_id)] = None
            except Exception:
                pass
            for stat_id in stats:
                members[_text(stat_id)] = None
            return {
                stat_id: {"label": _text(stats.get(stat_id)) or stat_id,
                          "description": "", "details": []}
                for stat_id in members
                if stat_id
            }

        enums = self.cfg.get("enums")
        if not isinstance(enums, dict):
            return {}
        value = enums.get(type_name)
        if not isinstance(value, dict):
            return {}
        return {
            member: {"label": _text(label) or member,
                     "description": "", "details": []}
            for member, label in value.items()
        }

    def _enum_label(self, type_name, value):
        """枚举值 → 中文 label；未登记/空值回退原值。"""
        if not value:
            return ""
        entry = self.enum_meta(type_name).get(value)
        if isinstance(entry, dict):
            return entry.get("label") or value
        return str(entry or value)

    def stat_label(self, stat_id):
        return self.cfg.get("stats", {}).get(stat_id, stat_id)

    def layer_label(self, layer):
        return self.cfg.get("layers", {}).get(layer, layer)

    def slot_label(self, slot):
        return self.cfg.get("slots", {}).get(slot, slot)

    def skill_kind_label(self, kind):
        return self.cfg.get("skillKinds", {}).get(kind, kind)


def record_value(records, column):
    """取一行记录的列值（records 恒非空；供 details 用）。"""
    if not records:
        return ""
    return records[0].get(column)


def selftest():
    """显示层自检；返回 0 = 通过，失败打印原因并返回 1。"""
    try:
        workbook = model_mod.WorkbookModel().load()
        catalog = DisplayCatalog(workbook)

        meta = catalog.row_meta("characters", "StatPacks")
        pack = meta.get("first_hero_base")
        if not pack:
            print("[display selftest] StatPacks 缺少 first_hero_base")
            return 1
        if "数值包" not in pack.get("label", ""):
            print("[display selftest] first_hero_base label 不含「数值包」：%s" % pack.get("label"))
            return 1
        if len(pack.get("details") or []) < 5:
            print("[display selftest] first_hero_base details 少于 5 条：%d"
                  % len(pack.get("details") or []))
            return 1
        if catalog.stat_label("Hp") != "生命":
            print("[display selftest] stat_label(Hp) != 生命：%s" % catalog.stat_label("Hp"))
            return 1
        actor = catalog.enum_meta("ActorKind").get("Player")
        if not isinstance(actor, dict) or actor.get("label") != "玩家":
            print("[display selftest] enum_meta(ActorKind).Player.label != 玩家")
            return 1
        stat = catalog.enum_meta("StatId").get("Hp")
        if not isinstance(stat, dict) or stat.get("label") != "生命":
            print("[display selftest] enum_meta(StatId).Hp.label != 生命")
            return 1
        options = catalog.option_meta("characters", "Actors", "BasePackage")
        if not options.get("first_hero_base", {}).get("label"):
            print("[display selftest] Actors.BasePackage 候选缺少 first_hero_base 的 label")
            return 1

        # ── 显示配置漂移断言（T202）：校验器 ENUMS 的每个成员都要有中文 ──
        def _enum_label(domain, member):
            if domain == "StatLayer":
                return catalog.layer_label(member)
            if domain == "SkillSlot":
                return catalog.slot_label(member)
            if domain == "SkillKind":
                return catalog.skill_kind_label(member)
            return catalog.enum_meta(domain).get(member, {}).get("label", "")

        domains = schema_rules.load_enum_domains()
        for domain, members in domains.items():
            for member in members:
                label = _enum_label(domain, member)
                if not label or label == member:
                    print("[display selftest] 枚举缺少中文：%s.%s" % (domain, member))
                    return 1
        # T202：StatId 域在 load_enum_domains() 里是空列表（运行期回填），单独校验在用属性。
        statpacks = workbook.sheet("characters", "StatPacks")
        stat_col = next((c for c in statpacks.columns if c["name"] == "StatId"), None)
        if stat_col is None:
            print("[display selftest] StatPacks 缺少 StatId 列")
            return 1
        for row in statpacks.rows:
            stat_id = _text(row["values"][stat_col["index"] - 1])
            if stat_id and catalog.stat_label(stat_id) == stat_id:
                print("[display selftest] StatId 缺少中文：%s" % stat_id)
                return 1

        configured = set((catalog.cfg.get("enums") or {}).keys())
        stale = configured - set(domains)
        if stale:
            print("[display selftest] 失效枚举族：%s" % ",".join(sorted(stale)))
            return 1
    except Exception as exc:
        print("[display selftest] 异常：%s" % exc)
        return 1

    print("display=ok")
    return 0
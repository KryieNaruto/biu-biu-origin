"""场景页数据：``config/dungeon_generation.json`` 的表单模型与原子保存。

JSON 是地牢生成参数的唯一真源（``DungeonGenerationPreset`` 直接读它）。
本模块只做两件事：把 JSON 摊平成「分组 + 叶子字段」供前端渲染；按叶子路径写回并校验。
写盘走「备份原字节 → 校验 → 写 → 失败还原」，与 ``model.save_atomic`` 同口径。
"""
from __future__ import annotations

import hashlib
import json
import re
from pathlib import Path

try:  # server.py 把本目录塞进 sys.path 后按顶层模块导入
    from model import ROOT
except ImportError:  # 作为包导入时的兜底
    from .model import ROOT

#: 相对仓库根的真源文件。
DUNGEON_FILE = "config/dungeon_generation.json"
TILE_FILE = "config/tile_catalog.json"
TILE_TITLE = "地块与物件外观"

#: 颜色字段的合法写法（6/8 位十六进制，必须带 #）。
_COLOR_RE = re.compile(r"^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")

#: 顶层键 → 中文标题；缺失时回退键名。
_TILE_LABELS = {
    "schemaVersion": "schemaVersion",
    "_comment": "说明",
    "_styleDoc": "风格说明",
    "_scaleDoc": "尺度说明",
    "_scaleDocMeters": "尺度说明（米）",
    "_propStyleDoc": "物件风格说明",
    "metersPerCell": "每格边长（米）",
    "humanHeightMeters": "人物高度（米）",
    "rules": "地块规则",
    "propRules": "物件规则",
}

#: 场景页的分组顺序与标题（唯一声明点）。
_SECTIONS = [
    ("scene", "场景默认值"),
    ("rolls", "随机区间（左闭右开）"),
    ("fixed", "固定参数"),
    ("map", "地图配置"),
    ("props", "物件配置"),
]

#: 整数尺寸类字段：必须 > 0。
_INT_SIZE_PATHS = {"scene.sizeDefault", "props.BuildingMinRoomSide"}
#: 浮点尺寸类字段：必须 > 0（HTML min 用正的小数表达「> 0」）。
_FLOAT_SIZE_PATHS = {"fixed.CellSizeMeters"}

#: path → 中文 label；缺失时回退 path（新字段不会因此报错）。
_LABELS = {
    # scene
    "scene.sizeDefault": "默认尺寸",
    "scene.fusePercentDefault": "默认融合百分比",
    # rolls（下界/上界后缀由代码拼接）
    "rolls.RoomCountTarget": "房间数",
    "rolls.RoomCountTolerance": "房间数容差",
    "rolls.HiddenRooms": "隐藏房间数",
    "rolls.MaxSpecials": "特殊房间上限",
    "rolls.MinBossDepth": "最小 BOSS 深度",
    "rolls.LoopDistance": "环路距离",
    "rolls.MaxGap": "最大间距",
    "rolls.ObstacleDensityPercent": "障碍密度百分比",
    "rolls.ObstacleClearance": "障碍间距",
    "rolls.BuildingsPerRoom": "每房间建筑数",
    "rolls.BuildingMaxSide": "建筑最大边长",
    "rolls.RewardsPerRoom": "每房间奖励数",
    "rolls.BreakablesPerRoom": "每房间可破坏物数",
    "rolls.SolidsPerRoom": "每房间实体数",
    "rolls.PropClearance": "物件间距",
    "rolls.RoomSideMaxExtra": "房间边长额外上限",
    "rolls.TrapsPerRoom": "每房间陷阱数",
    # fixed
    "fixed.MinSpecials": "最少特殊房间数",
    "fixed.MinGap": "最小间距",
    "fixed.RoomsPerStep": "每步房间数",
    "fixed.SpecialOnCriticalPathChance": "关键路径特殊房概率",
    "fixed.MinHiddenDepth": "最小隐藏深度",
    "fixed.CellSizeMeters": "单元格边长（米）",
    "fixed.HiddenRewardMultiplier": "隐藏房奖励倍率",
    "fixed.SpecialRoomExtraSide": "特殊房间额外边长",
    # map
    "map.Margin": "边缘留白",
    "map.StartRoomObstacleScale": "起始房间障碍比例",
    "map.BossRoomObstacleScale": "BOSS 房间障碍比例",
    "map.FuseMaxExtraSteps": "融合额外步数上限",
    "map.ReportedRouteCount": "上报路线数",
    # props
    "props.BuildingMinRoomSide": "建筑最小房间边长",
    "props.DoorClearance": "门口间距",
    "props.PlaceInStartRoom": "允许放在起始房间",
}


def _is_number(value) -> bool:
    """排除 bool（它是 int 的子类）。"""
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def _type_of(value) -> str:
    if isinstance(value, bool):
        return "bool"
    if isinstance(value, int):
        return "int"
    if isinstance(value, float):
        return "float"
    if isinstance(value, str):
        return "string"
    return "string"


def _label(path) -> str:
    if path in _LABELS:
        return _LABELS[path]
    if path.startswith("rolls.") and path.count(".") == 1:
        key = path.split(".", 1)[1]
        return _LABELS.get("rolls." + key, key)
    return path


def _add_constraints(field, key, bound, bounds):
    """按业务约束补 min/max；没有约束就什么都不加。"""
    if field["type"] not in ("int", "float"):
        return
    if key == "scene.fusePercentDefault":
        field["min"] = 0
        field["max"] = 100
    elif key == "fixed.SpecialOnCriticalPathChance":
        field["min"] = 0
        field["max"] = 1
    elif key in _INT_SIZE_PATHS:
        field["min"] = 1
    elif key in _FLOAT_SIZE_PATHS:
        field["min"] = 0.0001
    elif bound == "min":
        field["min"] = 0
        if _is_number(bounds.get("max")):
            field["max"] = bounds["max"]
    elif bound == "max":
        if _is_number(bounds.get("min")):
            field["min"] = bounds["min"]
    else:
        field["min"] = 0


def _read_document():
    path = ROOT / DUNGEON_FILE
    try:
        text = path.read_text(encoding="utf-8")
    except FileNotFoundError:
        raise ValueError("找不到 %s" % DUNGEON_FILE)
    except OSError as exc:
        raise ValueError("读取 %s 失败：%s" % (DUNGEON_FILE, exc))
    try:
        data = json.loads(text)
    except ValueError as exc:
        raise ValueError("%s 不是合法 JSON：%s" % (DUNGEON_FILE, exc))
    if not isinstance(data, dict):
        raise ValueError("%s 顶层必须是 JSON 对象" % DUNGEON_FILE)
    return data


def load_dungeon_form() -> dict:
    """把地牢生成 JSON 摊平成表单；读取/解析失败抛中文异常。"""
    data = _read_document()
    sections = []
    for section_id, title in _SECTIONS:
        raw_section = data.get(section_id)
        if not isinstance(raw_section, dict):
            continue
        fields = []
        if section_id == "rolls":
            for key, bounds in raw_section.items():
                if not isinstance(bounds, dict) or "min" not in bounds or "max" not in bounds:
                    raise ValueError("rolls.%s 必须是包含 min/max 的对象" % key)
                base_label = _label("rolls." + key)
                for bound, suffix in (("min", " 下界"), ("max", " 上界")):
                    value = bounds[bound]
                    field = {
                        "path": "rolls.%s.%s" % (key, bound),
                        "label": base_label + suffix,
                        "type": _type_of(value),
                        "value": value,
                    }
                    _add_constraints(field, "rolls." + key, bound, bounds)
                    fields.append(field)
        else:
            for key, value in raw_section.items():
                if isinstance(value, (dict, list)):
                    continue  # 非叶子（未来若嵌套）暂不展示
                path = "%s.%s" % (section_id, key)
                field = {
                    "path": path,
                    "label": _label(path),
                    "type": _type_of(value),
                    "value": value,
                }
                _add_constraints(field, path, None, None)
                fields.append(field)
        sections.append({"id": section_id, "title": title, "fields": fields})
    return {
        "id": "dungeon_generation",
        "title": "地牢生成",
        "file": DUNGEON_FILE,
        "sections": sections,
    }


def _leaf_parent(data, path):
    parts = path.split(".")
    node = data
    for part in parts[:-1]:
        if not isinstance(node, dict) or part not in node:
            raise ValueError("未知字段：%s" % path)
        node = node[part]
    key = parts[-1]
    if not isinstance(node, dict) or key not in node:
        raise ValueError("未知字段：%s" % path)
    if isinstance(node[key], (dict, list)):
        raise ValueError("字段 %s 不是可编辑的叶子" % path)
    return node, key


def _coerce(field_type, value, path):
    """按原值类型转换；不合法抛中文错误。"""
    if field_type == "bool":
        if isinstance(value, bool):
            return value
        text = str(value).strip().lower()
        if text in ("true", "1", "yes", "是"):
            return True
        if text in ("false", "0", "no", "否"):
            return False
        raise ValueError("字段 %s 需要布尔值，收到「%s」" % (path, value))
    if field_type == "int":
        if isinstance(value, bool):
            raise ValueError("字段 %s 需要整数，收到「%s」" % (path, value))
        if isinstance(value, int):
            return value
        if isinstance(value, float):
            if not value.is_integer():
                raise ValueError("字段 %s 需要整数，不接受小数「%s」" % (path, value))
            return int(value)
        text = str(value).strip()
        try:
            return int(text, 10)
        except (TypeError, ValueError):
            raise ValueError("字段 %s 需要整数，收到「%s」" % (path, value))
    if field_type == "float":
        if isinstance(value, bool):
            raise ValueError("字段 %s 需要数字，收到「%s」" % (path, value))
        try:
            return float(value)
        except (TypeError, ValueError):
            raise ValueError("字段 %s 需要数字，收到「%s」" % (path, value))
    return "" if value is None else str(value)


def _validate(data, original_schema):
    """全部通过才允许落盘；任何一项不满足抛中文错误。"""
    if data.get("schemaVersion") != original_schema:
        raise ValueError("schemaVersion 不允许修改")

    rolls = data.get("rolls")
    if not isinstance(rolls, dict):
        raise ValueError("缺少 rolls 配置")
    for key, bounds in rolls.items():
        if not isinstance(bounds, dict):
            raise ValueError("rolls.%s 必须是对象" % key)
        low, high = bounds.get("min"), bounds.get("max")
        if not _is_number(low) or not _is_number(high):
            raise ValueError("rolls.%s 的 min/max 必须是数字" % key)
        if low < 0:
            raise ValueError("rolls.%s 下界不能小于 0" % key)
        if low > high:
            raise ValueError("rolls.%s 下界不能大于上界（%s > %s）" % (key, low, high))

    scene = data.get("scene") or {}
    size_default = scene.get("sizeDefault")
    if not _is_number(size_default) or size_default <= 0:
        raise ValueError("scene.sizeDefault 必须大于 0")
    fuse = scene.get("fusePercentDefault")
    if not _is_number(fuse) or not 0 <= fuse <= 100:
        raise ValueError("scene.fusePercentDefault 必须在 0~100 之间")

    fixed = data.get("fixed") or {}
    chance = fixed.get("SpecialOnCriticalPathChance")
    if not _is_number(chance) or not 0 <= chance <= 1:
        raise ValueError("fixed.SpecialOnCriticalPathChance 必须在 0~1 之间")
    cell = fixed.get("CellSizeMeters")
    if not _is_number(cell) or cell <= 0:
        raise ValueError("fixed.CellSizeMeters 必须大于 0")

    # 其余数值非负。
    for section_id in ("scene", "fixed", "map", "props"):
        section = data.get(section_id)
        if not isinstance(section, dict):
            continue
        for key, value in section.items():
            if _is_number(value) and value < 0:
                raise ValueError("%s.%s 不能为负数" % (section_id, key))


def _restore(path, raw):
    try:
        path.write_bytes(raw)
    except OSError:
        pass


def apply_dungeon_edits(edits) -> dict:
    """按叶子路径写回并原子保存；失败还原原字节并返回 ``{ok:false,error}``。"""
    if not isinstance(edits, list):
        return {"ok": False, "error": "sceneEdits 必须是数组"}

    path = ROOT / DUNGEON_FILE
    try:
        raw = path.read_bytes()
    except FileNotFoundError:
        return {"ok": False, "error": "找不到 %s" % DUNGEON_FILE}
    except OSError as exc:
        return {"ok": False, "error": "读取 %s 失败：%s" % (DUNGEON_FILE, exc)}
    try:
        data = json.loads(raw.decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as exc:
        return {"ok": False, "error": "%s 不是合法 JSON：%s" % (DUNGEON_FILE, exc)}
    if not isinstance(data, dict):
        return {"ok": False, "error": "%s 顶层必须是 JSON 对象" % DUNGEON_FILE}

    original_schema = data.get("schemaVersion")
    applied = 0
    try:
        for edit in edits:
            if not isinstance(edit, dict):
                raise ValueError("编辑项必须是对象")
            leaf = edit.get("path")
            if not isinstance(leaf, str) or not leaf:
                raise ValueError("编辑项缺少 path")
            if leaf == "schemaVersion":
                raise ValueError("schemaVersion 不允许修改")
            node, key = _leaf_parent(data, leaf)
            node[key] = _coerce(_type_of(node[key]), edit.get("value"), leaf)
            applied += 1

        _validate(data, original_schema)

        text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
        try:
            path.write_text(text, encoding="utf-8")
        except OSError as exc:
            raise ValueError("写入 %s 失败：%s" % (DUNGEON_FILE, exc))
    except ValueError as exc:
        _restore(path, raw)
        return {"ok": False, "error": str(exc)}
    except Exception as exc:  # 任何意外都必须还原，不能留半坏的文件
        _restore(path, raw)
        return {"ok": False, "error": "保存场景配置失败：%s" % exc}

    return {
        "ok": True,
        "output": "已保存 %s（%d 项）" % (DUNGEON_FILE, applied),
        "changed_files": [DUNGEON_FILE],
    }


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def scene_selftest() -> int:
    """返回 0 = 通过；失败打印中文原因并返回 1。结束时文件逐字节还原。"""
    try:
        form = load_dungeon_form()
    except Exception as exc:
        print("[scene_selftest] 加载失败：%s" % exc)
        return 1

    field_count = sum(len(section.get("fields", [])) for section in form["sections"])
    if field_count < 30:
        print("[scene_selftest] 表单字段数不足 30，实际 %d" % field_count)
        return 1

    path = ROOT / DUNGEON_FILE
    raw = path.read_bytes()
    before = _sha256(raw)
    try:
        data = json.loads(raw.decode("utf-8"))
        current_max = data["rolls"]["RoomCountTarget"]["max"]
        target = current_max + 1

        result = apply_dungeon_edits(
            [{"path": "rolls.RoomCountTarget.max", "value": target}]
        )
        if not result.get("ok"):
            print("[scene_selftest] 合法修改被拒：%s" % result.get("error"))
            return 1

        reread = json.loads(path.read_text(encoding="utf-8"))
        written = reread["rolls"]["RoomCountTarget"]["max"]
        if written != target:
            print("[scene_selftest] 写回值不符：期望 %r，实际 %r" % (target, written))
            return 1

        after_valid = _sha256(path.read_bytes())
        bad = apply_dungeon_edits(
            [{"path": "rolls.RoomCountTarget.min", "value": target + 1}]
        )
        if bad.get("ok"):
            print("[scene_selftest] 非法修改（下界 > 上界）居然保存成功")
            return 1
        if _sha256(path.read_bytes()) != after_valid:
            print("[scene_selftest] 非法修改后文件未被还原")
            return 1
    except Exception as exc:
        print("[scene_selftest] 自检异常：%s" % exc)
        return 1
    finally:
        _restore(path, raw)

    if _sha256(path.read_bytes()) != before:
        print("[scene_selftest] 自检结束时文件未还原")
        return 1

    print("scene=ok")
    return 0


# ── 地块/物件外观（config/tile_catalog.json） ───────────────────────────

def _tile_label(key) -> str:
    return _TILE_LABELS.get(key, key)


def _tile_readonly(key) -> bool:
    """``_`` 开头的说明字段与 schemaVersion 只读。"""
    return key == "schemaVersion" or key.startswith("_")


def _join_key(path, key) -> str:
    return key if not path else "%s.%s" % (path, key)


def _join_index(path, index) -> str:
    return "%s[%d]" % (path, index)


def _tile_field(label, value, path) -> dict:
    last = path.rsplit(".", 1)[-1]
    last_key = last.split("[", 1)[0]
    if isinstance(value, str) and "color" in last_key.lower():
        field_type = "color"
    else:
        field_type = _type_of(value)
    field = {"path": path, "label": label, "type": field_type, "value": value}
    if _tile_readonly(last_key):
        field["readonly"] = True
    return field


def _card_title(value, index) -> str:
    if isinstance(value, dict):
        for key in ("cellKind", "propKind", "kind", "name", "path"):
            name = value.get(key)
            if isinstance(name, str) and name.strip():
                return "%s #%d" % (name, index + 1)
    return "[%d]" % (index + 1)


def _tile_node(title, value, path) -> dict:
    """递归容器：对象→fields/items，数组→items 卡片（models 单独归组）。"""
    node = {"title": title, "path": path, "fields": [], "items": [], "models": []}
    if isinstance(value, dict):
        for key, child in value.items():
            child_path = _join_key(path, key)
            if isinstance(child, (dict, list)):
                list_node = _tile_node(key, child, child_path)
                if key == "models":
                    node["models"].extend(list_node["items"])
                else:
                    node["items"].append(list_node)
            else:
                node["fields"].append(_tile_field(key, child, child_path))
    elif isinstance(value, list):
        for index, child in enumerate(value):
            child_path = _join_index(path, index)
            node["items"].append(_tile_node(_card_title(child, index), child, child_path))
    else:
        node["fields"].append(_tile_field(title, value, path))
    return node


def _read_tile_document():
    path = ROOT / TILE_FILE
    try:
        text = path.read_text(encoding="utf-8")
    except FileNotFoundError:
        raise ValueError("找不到 %s" % TILE_FILE)
    except OSError as exc:
        raise ValueError("读取 %s 失败：%s" % (TILE_FILE, exc))
    try:
        data = json.loads(text)
    except ValueError as exc:
        raise ValueError("%s 不是合法 JSON：%s" % (TILE_FILE, exc))
    if not isinstance(data, dict):
        raise ValueError("%s 顶层必须是 JSON 对象" % TILE_FILE)
    return data


def load_tile_form() -> dict:
    """把 tile_catalog 递归摊成 sections/items/models/fields；读取失败抛中文异常。"""
    data = _read_tile_document()
    sections = []
    for key, value in data.items():
        node = _tile_node(_tile_label(key), value, key)
        sections.append({
            "id": key,
            "title": _tile_label(key),
            "path": key,
            "fields": node["fields"],
            "items": node["items"],
            "models": node["models"],
        })
    return {
        "id": "tile_catalog",
        "title": TILE_TITLE,
        "file": TILE_FILE,
        "sections": sections,
    }


def _parse_path(path) -> list:
    """``a.b[0].c[1].d`` → ["a","b",0,"c",1,"d"]。"""
    if not isinstance(path, str) or not path:
        raise ValueError("编辑项缺少 path")
    tokens = []
    i = 0
    length = len(path)
    while i < length:
        ch = path[i]
        if ch == ".":
            i += 1
            continue
        if ch == "[":
            end = path.find("]", i)
            if end < 0:
                raise ValueError("路径格式错误：%s" % path)
            raw = path[i + 1:end]
            if not raw.isdigit():
                raise ValueError("路径格式错误：%s" % path)
            tokens.append(int(raw))
            i = end + 1
            continue
        j = i
        while j < length and path[j] not in ".[":
            j += 1
        key = path[i:j]
        if not key:
            raise ValueError("路径格式错误：%s" % path)
        tokens.append(key)
        i = j
    if not tokens:
        raise ValueError("路径格式错误：%s" % path)
    return tokens


def _last_key(tokens) -> str:
    for token in reversed(tokens):
        if isinstance(token, str):
            return token
    return ""


def _resolve_leaf(data, tokens, path):
    node = data
    for token in tokens[:-1]:
        if isinstance(node, dict):
            if not isinstance(token, str) or token not in node:
                raise ValueError("未知字段：%s" % path)
            node = node[token]
        elif isinstance(node, list):
            if not isinstance(token, int) or token < 0 or token >= len(node):
                raise ValueError("未知字段：%s" % path)
            node = node[token]
        else:
            raise ValueError("未知字段：%s" % path)

    last = tokens[-1]
    if isinstance(node, dict):
        if not isinstance(last, str) or last not in node:
            raise ValueError("未知字段：%s" % path)
    elif isinstance(node, list):
        if not isinstance(last, int) or last < 0 or last >= len(node):
            raise ValueError("未知字段：%s" % path)
    else:
        raise ValueError("未知字段：%s" % path)

    if isinstance(node[last], (dict, list)):
        raise ValueError("字段 %s 不是可编辑的叶子" % path)
    return node, last


def apply_tile_edits(edits) -> dict:
    """按路径写回 tile_catalog.json；失败还原原字节并返回 ``{ok:false,error}``。"""
    if not isinstance(edits, list):
        return {"ok": False, "error": "tileEdits 必须是数组"}

    path = ROOT / TILE_FILE
    try:
        raw = path.read_bytes()
    except FileNotFoundError:
        return {"ok": False, "error": "找不到 %s" % TILE_FILE}
    except OSError as exc:
        return {"ok": False, "error": "读取 %s 失败：%s" % (TILE_FILE, exc)}
    try:
        data = json.loads(raw.decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as exc:
        return {"ok": False, "error": "%s 不是合法 JSON：%s" % (TILE_FILE, exc)}
    if not isinstance(data, dict):
        return {"ok": False, "error": "%s 顶层必须是 JSON 对象" % TILE_FILE}

    original_schema = data.get("schemaVersion")
    applied = 0
    try:
        for edit in edits:
            if not isinstance(edit, dict):
                raise ValueError("编辑项必须是对象")
            leaf = edit.get("path")
            tokens = _parse_path(leaf)
            for token in tokens:
                if isinstance(token, str) and _tile_readonly(token):
                    raise ValueError("字段 %s 为只读，不能修改" % leaf)
            node, key = _resolve_leaf(data, tokens, leaf)
            field_type = _type_of(node[key])
            value = _coerce(field_type, edit.get("value"), leaf)

            if isinstance(node[key], str) and "color" in _last_key(tokens).lower():
                if not isinstance(value, str) or not _COLOR_RE.match(value):
                    raise ValueError(
                        "字段 %s 必须是 #RRGGBB 或 #RRGGBBAA 颜色，收到「%s」"
                        % (leaf, edit.get("value"))
                    )
                value = value.upper()

            if _is_number(value) and value < 0 and _last_key(tokens) != "variant":
                raise ValueError("字段 %s 不能为负数" % leaf)

            node[key] = value
            applied += 1

        if data.get("schemaVersion") != original_schema:
            raise ValueError("schemaVersion 不允许修改")

        text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
        try:
            path.write_text(text, encoding="utf-8")
        except OSError as exc:
            raise ValueError("写入 %s 失败：%s" % (TILE_FILE, exc))
    except ValueError as exc:
        _restore(path, raw)
        return {"ok": False, "error": str(exc)}
    except Exception as exc:  # 任何意外都必须还原
        _restore(path, raw)
        return {"ok": False, "error": "保存地块外观失败：%s" % exc}

    return {
        "ok": True,
        "output": "已保存 %s（%d 项）" % (TILE_FILE, applied),
        "changed_files": [TILE_FILE],
    }


def _count_tile_fields(node) -> int:
    total = len(node.get("fields", []))
    for child in node.get("items", []):
        total += _count_tile_fields(child)
    for child in node.get("models", []):
        total += _count_tile_fields(child)
    return total


def tile_selftest() -> int:
    """返回 0 = 通过；失败打印中文原因并返回 1。结束时文件逐字节还原。"""
    try:
        form = load_tile_form()
    except Exception as exc:
        print("[tile_selftest] 加载失败：%s" % exc)
        return 1

    field_count = sum(_count_tile_fields(section) for section in form["sections"])
    if field_count <= 20:
        print("[tile_selftest] 字段数不足 20，实际 %d" % field_count)
        return 1

    path = ROOT / TILE_FILE
    raw = path.read_bytes()
    before = _sha256(raw)
    try:
        data = json.loads(raw.decode("utf-8"))
        floor_index = None
        for index, rule in enumerate(data.get("rules") or []):
            if not isinstance(rule, dict) or rule.get("cellKind") != "Floor":
                continue
            models = rule.get("models") or []
            if models and isinstance(models[0], dict) and "color" in models[0]:
                floor_index = index
                break
        if floor_index is None:
            print("[tile_selftest] 找不到可编辑的 Floor 颜色")
            return 1

        target = "rules[%d].models[0].color" % floor_index
        result = apply_tile_edits([{"path": target, "value": "#00FF00"}])
        if not result.get("ok"):
            print("[tile_selftest] 合法颜色修改被拒：%s" % result.get("error"))
            return 1

        reread = json.loads(path.read_text(encoding="utf-8"))
        written = reread["rules"][floor_index]["models"][0]["color"]
        if written != "#00FF00":
            print("[tile_selftest] 写回值不符：期望 #00FF00，实际 %r" % written)
            return 1

        after_valid = _sha256(path.read_bytes())
        bad = apply_tile_edits([{"path": target, "value": "red"}])
        if bad.get("ok"):
            print("[tile_selftest] 非法颜色（red）居然保存成功")
            return 1
        if _sha256(path.read_bytes()) != after_valid:
            print("[tile_selftest] 非法颜色后文件未被还原")
            return 1
    except Exception as exc:
        print("[tile_selftest] 自检异常：%s" % exc)
        return 1
    finally:
        _restore(path, raw)

    if _sha256(path.read_bytes()) != before:
        print("[tile_selftest] 自检结束时文件未还原")
        return 1

    print("tiles=ok")
    return 0
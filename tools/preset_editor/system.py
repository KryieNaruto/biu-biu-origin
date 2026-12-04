"""系统预设页数据：``config/system_presets.json`` 的表单模型与原子保存。

JSON 是系统级预设（目前只有屏幕震动）的唯一真源，运行期由
``scripts/host/SystemPresetLoader.cs`` 读入 ``Game.Core.Feedback.SystemPresetConfig``。
本模块只做两件事：把 JSON 摊平成「分组 + 叶子字段」供前端渲染；按叶子路径写回并校验。
字段清单与取值合法性以 ``SystemPresetConfig`` 为准，两边不得各自漂移。
写盘走「备份原字节 → 校验 → 写 → 失败还原」，与 ``model.save_atomic`` 同口径。
"""
from __future__ import annotations

import hashlib
import json
import math

try:  # server.py 把本目录塞进 sys.path 后按顶层模块导入
    from model import ROOT
except ImportError:  # 作为包导入时的兜底
    from .model import ROOT

#: 相对仓库根的真源文件。
SYSTEM_FILE = "config/system_presets.json"
TITLE = "系统预设"

#: 屏幕震动字段的唯一声明点：中文标签 + 合法区间 + HTML 步长。
#: ``positive=True`` 表示契约要求严格 > 0（``min`` 只是输入框的可见下界）。
_SCREEN_SHAKE_FIELDS = [
    {"key": "referenceDamage", "label": "基准伤害", "min": 0.0001, "max": 1000000000.0, "step": 1.0, "positive": True},
    {"key": "minScale", "label": "档位下限", "min": 0.0, "max": 10.0, "step": 0.05},
    {"key": "maxScale", "label": "档位上限", "min": 0.0, "max": 100.0, "step": 0.05},
    {"key": "critScale", "label": "暴击叠乘", "min": 0.0001, "max": 100.0, "step": 0.05, "positive": True},
    {"key": "traumaPerHit", "label": "单次累积 trauma", "min": 0.0, "max": 1.0, "step": 0.01},
    {"key": "traumaDecayPerSecond", "label": "每秒衰减 trauma", "min": 0.0001, "max": 100.0, "step": 0.1, "positive": True},
    {"key": "traumaExponent", "label": "幅度指数", "min": 0.0001, "max": 20.0, "step": 0.1, "positive": True},
    {"key": "maxAmplitudeMeters", "label": "绝对上限（米）", "min": 0.0, "max": 100.0, "step": 0.01},
    {"key": "amplitudeJitter", "label": "幅度抖动（0..1）", "min": 0.0, "max": 1.0, "step": 0.01},
    {"key": "frequencyHz", "label": "基频（Hz）", "min": 0.0001, "max": 1000.0, "step": 0.5, "positive": True},
]

#: path → 字段声明；只认这里列出的路径，其余一律拒绝。
_FIELDS_BY_PATH = {
    "screenShake." + spec["key"]: spec for spec in _SCREEN_SHAKE_FIELDS
}


def _is_number(value) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def _to_number(path, value):
    """只接受有限数字；bool / 字符串 / NaN / inf 一律拒绝。"""
    if not _is_number(value):
        raise ValueError("字段 %s 需要数字，收到「%s」" % (path, value))
    number = float(value)
    if not math.isfinite(number):
        raise ValueError("字段 %s 必须是有限数字" % path)
    # 整数原样保留，避免把一个 20 写成 20.0 造成无谓的 diff。
    return value if isinstance(value, int) else number


def _check_range(path, value, spec):
    if spec.get("positive"):
        if value <= 0:
            raise ValueError("字段 %s 必须大于 0" % path)
    elif value < spec["min"]:
        raise ValueError("字段 %s 不能小于 %s" % (path, spec["min"]))
    if value > spec["max"]:
        raise ValueError("字段 %s 不能大于 %s" % (path, spec["max"]))


def load_system_form() -> dict:
    """读真源并摊平成 ``{title, sections}``；文件缺失/损坏返回 ``{error}`` 不抛。"""
    path = ROOT / SYSTEM_FILE
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except FileNotFoundError:
        return {"error": "找不到 %s" % SYSTEM_FILE}
    except (OSError, ValueError, UnicodeDecodeError) as exc:
        return {"error": "读取 %s 失败：%s" % (SYSTEM_FILE, exc)}
    if not isinstance(data, dict):
        return {"error": "%s 顶层必须是 JSON 对象" % SYSTEM_FILE}
    shake = data.get("screenShake")
    if not isinstance(shake, dict):
        return {"error": "%s 缺少 screenShake 配置" % SYSTEM_FILE}

    fields = []
    for spec in _SCREEN_SHAKE_FIELDS:
        raw = shake.get(spec["key"])
        fields.append({
            "path": "screenShake." + spec["key"],
            "label": spec["label"],
            "type": "float",
            "min": spec["min"],
            "max": spec["max"],
            "step": spec["step"],
            "value": raw if _is_number(raw) else None,
        })
    return {
        "title": TITLE,
        "sections": [{"id": "screenShake", "title": "屏幕震动", "fields": fields}],
    }


def _validate(data, original_schema):
    """全部通过才允许落盘；任何一项不满足抛中文错误。"""
    if data.get("schemaVersion") != original_schema:
        raise ValueError("schemaVersion 不允许修改")
    shake = data.get("screenShake")
    if not isinstance(shake, dict):
        raise ValueError("缺少 screenShake 配置")

    values = {}
    for spec in _SCREEN_SHAKE_FIELDS:
        path = "screenShake." + spec["key"]
        value = _to_number(path, shake.get(spec["key"]))
        _check_range(path, value, spec)
        values[spec["key"]] = value

    if values["maxScale"] < values["minScale"]:
        raise ValueError(
            "screenShake.maxScale 不能小于 minScale（%s < %s）"
            % (values["maxScale"], values["minScale"])
        )


def _restore(path, raw):
    try:
        path.write_bytes(raw)
    except OSError:
        pass


def apply_system_edits(edits) -> dict:
    """按叶子路径写回并原子保存；失败还原原字节并返回 ``{ok:false,error}``。"""
    if not isinstance(edits, list):
        return {"ok": False, "error": "systemEdits 必须是数组"}

    path = ROOT / SYSTEM_FILE
    try:
        raw = path.read_bytes()
    except FileNotFoundError:
        return {"ok": False, "error": "找不到 %s" % SYSTEM_FILE}
    except OSError as exc:
        return {"ok": False, "error": "读取 %s 失败：%s" % (SYSTEM_FILE, exc)}
    try:
        data = json.loads(raw.decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as exc:
        return {"ok": False, "error": "%s 不是合法 JSON：%s" % (SYSTEM_FILE, exc)}
    if not isinstance(data, dict):
        return {"ok": False, "error": "%s 顶层必须是 JSON 对象" % SYSTEM_FILE}

    original_schema = data.get("schemaVersion")
    applied = 0
    try:
        shake = data.get("screenShake")
        if not isinstance(shake, dict):
            raise ValueError("缺少 screenShake 配置")

        for edit in edits:
            if not isinstance(edit, dict):
                raise ValueError("编辑项必须是对象")
            leaf = edit.get("path")
            if not isinstance(leaf, str) or not leaf:
                raise ValueError("编辑项缺少 path")
            if leaf == "schemaVersion" or not leaf.startswith("screenShake."):
                raise ValueError("不支持的字段路径：%s" % leaf)
            spec = _FIELDS_BY_PATH.get(leaf)
            if spec is None:
                raise ValueError("不支持的字段路径：%s" % leaf)
            value = _to_number(leaf, edit.get("value"))
            _check_range(leaf, value, spec)
            shake[spec["key"]] = value
            applied += 1

        _validate(data, original_schema)

        text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
        try:
            path.write_text(text, encoding="utf-8")
        except OSError as exc:
            raise ValueError("写入 %s 失败：%s" % (SYSTEM_FILE, exc))
    except ValueError as exc:
        _restore(path, raw)
        return {"ok": False, "error": str(exc)}
    except Exception as exc:  # 任何意外都必须还原，不能留半坏的文件
        _restore(path, raw)
        return {"ok": False, "error": "保存系统预设失败：%s" % exc}

    return {
        "ok": True,
        "output": "已保存 %s（%d 项）" % (SYSTEM_FILE, applied),
        "changed_files": [SYSTEM_FILE],
    }


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def system_selftest() -> int:
    """返回 0 = 通过；失败打印中文原因并返回 1。结束时文件逐字节还原。"""
    path = ROOT / SYSTEM_FILE
    try:
        start_raw = path.read_bytes()
    except OSError as exc:
        print("[system selftest] 读取失败：%s" % exc)
        return 1
    start_sha = _sha256(start_raw)

    form = load_system_form()
    if "error" in form:
        print("[system selftest] %s" % form["error"])
        return 1
    field_count = sum(len(section.get("fields", [])) for section in form["sections"])
    if field_count != 10:
        print("[system selftest] 字段数应为 10，实际 %d" % field_count)
        return 1

    try:
        result = apply_system_edits([
            {"path": "screenShake.traumaPerHit", "value": 0.5},
        ])
        if not result.get("ok"):
            print("[system selftest] 合法修改被拒绝：%s" % result.get("error"))
            return 1
        saved = json.loads(path.read_text(encoding="utf-8"))
        if abs(float(saved["screenShake"]["traumaPerHit"]) - 0.5) > 1e-9:
            print("[system selftest] 合法修改未落盘（traumaPerHit != 0.5）")
            return 1

        before_illegal = _sha256(path.read_bytes())
        result = apply_system_edits([
            {"path": "screenShake.traumaPerHit", "value": -1},
        ])
        if result.get("ok"):
            print("[system selftest] 非法值 -1 未被拒绝")
            return 1
        if _sha256(path.read_bytes()) != before_illegal:
            print("[system selftest] 非法值被拒绝但文件已改变")
            return 1

        result = apply_system_edits([
            {"path": "screenShake.unknownField", "value": 1},
        ])
        if result.get("ok"):
            print("[system selftest] 未知字段路径未被拒绝")
            return 1
    finally:
        _restore(path, start_raw)

    if _sha256(path.read_bytes()) != start_sha:
        print("[system selftest] 结束时文件未还原")
        return 1

    print("[system selftest] 字段 10 项；合法写入 / 非法拒绝 / 未知路径拒绝 / 逐字节还原 ok")
    return 0
"""预设编辑器的数据模型：读 xlsx → 改单元格 → 校验 → 重新生成（原子保存）。

真源不变：``data/excel/*.xlsx`` 仍是唯一数值真源，本模块只负责就地改单元格。
保存路径是所有写盘的**唯一入口**：先备份、再写、再跑校验/生成，任何一步失败都还原。
"""
from __future__ import annotations

import hashlib
import os
import re
import subprocess
import sys
import time
from pathlib import Path

from openpyxl import load_workbook

ROOT = Path(__file__).resolve().parents[2]

#: 只允许编辑这三个工作簿。键即编辑请求里的 ``file``。
EDITABLE_FILES = {
    "characters": "data/excel/characters.xlsx",
    "combat": "data/excel/combat.xlsx",
    "progression": "data/excel/progression.xlsx",
}

#: 允许缺失的工作簿：``progression.xlsx`` 由 T144 生成，编辑器必须容忍它还没落地。
OPTIONAL_FILES = {"progression"}

#: 运行期生成物（由 gen_content_json.py 写入），保存失败时一并还原。
GENERATED_FILES = {
    "characters": "data/generated/characters.json",
    "combat": "data/generated/combat.json",
    "progression": "data/generated/progression.json",
}

#: 业务 Sheet 的四行表头 + #data 标记行（1-based Excel 行号）。
HEADER_ROWS = 4
MARKER_ROW = 5
FIRST_DATA_ROW = 6

VALIDATE_SCRIPT = "tools/data_pipeline/validate_content_xlsx.py"
GENERATE_SCRIPT = "tools/data_pipeline/gen_content_json.py"

#: 校验器错误行：``[错误] characters.xlsx/Characters 第6行F列（player_hero.BasePackage）: 说明``
_ERROR_LINE_RE = re.compile(
    r"^\[错误\]\s+"
    r"(?P<file>[^\s/]+?\.xlsx)/"
    r"(?P<sheet>[^\s]+?)\s+"
    r"第(?P<row>\d+)行(?P<column>[A-Za-z]+)列"
    r"（(?P<ref>[^）]*)）\s*[:：]\s*(?P<message>.+)$"
)

#: 只把可编辑工作簿的错误暴露给前端。
_ERROR_FILES = {"characters", "combat", "progression"}

#: 热重载代次戳：运行期（scripts/host/ContentReloadWatcher.cs）轮询它，变化即重载场景。
#: 只写时间戳，不写内容；生成器非原子写，所以运行期**不**看 JSON 的 mtime。
RELOAD_STAMP = ROOT / "data" / "generated" / ".reload-stamp"


def _write_reload_stamp():
    """保存成功后写一次代次戳（原子替换：先写临时文件，再 os.replace）。

    热重载是尽力而为：写戳失败**不能**回滚已经成功的保存，故异常在此吞掉。
    """
    directory = RELOAD_STAMP.parent
    tmp = directory / ".reload-stamp.tmp"
    try:
        directory.mkdir(parents=True, exist_ok=True)
        tmp.write_text(str(time.time_ns()), encoding="utf-8")
        os.replace(tmp, RELOAD_STAMP)
    except OSError:
        pass


def parse_validation_errors(text) -> list:
    """把校验器输出里的错误行解析成结构化定位项；不匹配/其它文件的行忽略。"""
    errors = []
    if not text:
        return errors
    for line in str(text).splitlines():
        match = _ERROR_LINE_RE.match(line.strip())
        if not match:
            continue
        file_key = match.group("file")[:-len(".xlsx")]
        if file_key not in _ERROR_FILES:
            continue
        ref = match.group("ref")
        if "." in ref:
            row_id, field = ref.split(".", 1)
        else:
            row_id, field = ref, ""
        errors.append({
            "file": file_key,
            "sheet": match.group("sheet"),
            "row": int(match.group("row")),
            "column": match.group("column"),
            "id": row_id,
            "field": field,
            "message": match.group("message").strip(),
        })
    return errors


def _text(value) -> str:
    """单元格值 → 字符串（None 视为空串）。"""
    return "" if value is None else str(value)


def _is_blank(value) -> bool:
    return value is None or (isinstance(value, str) and value.strip() == "")


def _column(sheet, name):
    """按列名取列定义；缺列返回 None。"""
    return next((c for c in sheet.columns if c["name"] == name), None)


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class SheetModel:
    """一张 Sheet 的表头与数据行（行号保留 Excel 真实行号，行身份 = 物理行号）。"""

    def __init__(self, file, sheet, is_meta, columns, rows):
        self.file = file
        self.sheet = sheet
        self.is_meta = is_meta
        self.columns = columns
        self.rows = rows

    @property
    def first_data_row(self) -> int:
        return 2 if self.is_meta else FIRST_DATA_ROW


class WorkbookModel:
    """两个真表的内存模型 + 原子保存。"""

    def __init__(self):
        self.workbooks = {}
        self._sheets = {}
        #: 本次加载时缺失的可选工作簿（如尚未落地的 progression.xlsx）。
        self.missing = set()

    # ── 读取 ────────────────────────────────────────────────────────────
    def load(self):
        self.workbooks = {}
        self._sheets = {}
        self.missing = set()
        for key, rel in EDITABLE_FILES.items():
            path = ROOT / rel
            if not path.exists():
                if key in OPTIONAL_FILES:
                    self.missing.add(key)
                    continue
                raise FileNotFoundError("找不到数据文件：%s" % rel)
            wb = load_workbook(path)
            self.workbooks[key] = wb
            for name in wb.sheetnames:
                self._sheets[(key, name)] = self._parse_sheet(key, name, wb[name])
        return self

    def _parse_sheet(self, key, name, ws) -> SheetModel:
        is_meta = name == "_Meta"
        max_col = ws.max_column or 0

        # 第 1 行有值的「连续」列；遇到第一个空表头即停止。
        last_col = 0
        for c in range(1, max_col + 1):
            if _is_blank(ws.cell(row=1, column=c).value):
                break
            last_col = c

        columns = []
        for c in range(1, last_col + 1):
            columns.append({
                "index": c,
                "name": _text(ws.cell(row=1, column=c).value),
                "type": "" if is_meta else _text(ws.cell(row=2, column=c).value),
                "label": "" if is_meta else _text(ws.cell(row=3, column=c).value),
                "note": "" if is_meta else _text(ws.cell(row=4, column=c).value),
            })

        first = 2 if is_meta else FIRST_DATA_ROW
        max_row = ws.max_row or (first - 1)
        rows = []
        for r in range(first, max_row + 1):
            values = [ws.cell(row=r, column=c).value for c in range(1, last_col + 1)]
            if all(_is_blank(v) for v in values):
                continue
            first_value = values[0] if values else None
            if isinstance(first_value, str) and first_value.strip().startswith("#"):
                continue
            rows.append({"row": r, "values": values})

        return SheetModel(key, name, is_meta, columns, rows)

    def sheet(self, file, name) -> SheetModel:
        key = self._file_key(file)
        try:
            return self._sheets[(key, name)]
        except KeyError:
            raise KeyError("未知 Sheet：%s/%s" % (key, name))

    @staticmethod
    def _file_key(file) -> str:
        if file in EDITABLE_FILES:
            return file
        if isinstance(file, str) and file.endswith(".xlsx"):
            for key, rel in EDITABLE_FILES.items():
                if rel.endswith(file):
                    return key
        raise ValueError("未知文件：%r（只允许 characters / combat / progression）" % (file,))

    # ── 写入 ────────────────────────────────────────────────────────────
    def apply_edits(self, edits):
        """把 edits 写进内存里的工作簿（不落盘）。"""
        self._apply_edits(self.workbooks, self._sheets, edits)

    def apply_appends(self, appends):
        """把 appends 追加到内存里各 Sheet 的末尾（不落盘）。"""
        self._apply_appends(self.workbooks, self._sheets, appends)

    def _apply_appends(self, workbooks, sheets, appends):
        for append in appends:
            if not isinstance(append, dict):
                raise ValueError("追加项必须是对象")
            key = self._file_key(append.get("file"))
            name = append.get("sheet")
            if key not in workbooks:
                raise ValueError("工作簿未加载：%s" % key)
            if name not in workbooks[key].sheetnames:
                raise ValueError("未知 Sheet：%s/%s" % (key, name))

            values = append.get("values")
            if not isinstance(values, list):
                raise ValueError("values 必须是数组")

            sm = sheets[(key, name)]
            if len(values) > len(sm.columns):
                raise ValueError(
                    "%s/%s 追加值 %d 个，超过列数 %d"
                    % (key, name, len(values), len(sm.columns))
                )

            worksheet = workbooks[key][name]
            row = (worksheet.max_row or 0) + 1
            for offset, value in enumerate(values):
                column = sm.columns[offset]
                converted = self._convert(
                    column["type"], value, key, name, row, column["name"]
                )
                worksheet.cell(row=row, column=column["index"]).value = converted

    def _apply_edits(self, workbooks, sheets, edits):
        for edit in edits:
            if not isinstance(edit, dict):
                raise ValueError("编辑项必须是对象")
            key = self._file_key(edit.get("file"))
            name = edit.get("sheet")
            if key not in workbooks:
                raise ValueError("工作簿未加载：%s" % key)
            if name not in workbooks[key].sheetnames:
                raise ValueError("未知 Sheet：%s/%s" % (key, name))

            sm = sheets[(key, name)]
            column = edit.get("column")
            col = next((c for c in sm.columns if c["name"] == column), None)
            if col is None:
                raise ValueError("未知列：%s/%s.%s" % (key, name, column))

            row = edit.get("row")
            if isinstance(row, bool) or not isinstance(row, int):
                raise ValueError("行号必须是整数：%r" % (row,))
            if row < sm.first_data_row:
                raise ValueError(
                    "%s/%s 第 %d 行不是数据行（数据从第 %d 行开始）"
                    % (key, name, row, sm.first_data_row)
                )

            value = self._convert(col["type"], edit.get("value"), key, name, row, column)
            workbooks[key][name].cell(row=row, column=col["index"]).value = value

    @staticmethod
    def _convert(type_str, value, key, name, row, column):
        """按第 2 行类型转换；空串/None 原样保留。"""
        if value is None:
            return None
        base = (type_str or "").split(":", 1)[0].strip().lower()
        try:
            if base in ("int", "int32", "int64"):
                if isinstance(value, bool):
                    raise ValueError
                return int(float(value))
            if base in ("float", "double", "number", "decimal"):
                return float(value)
            if base in ("bool", "boolean"):
                return WorkbookModel._to_bool(value)
        except (TypeError, ValueError):
            raise ValueError(
                "%s/%s 第 %d 行 %s 的值「%s」不是合法的 %s"
                % (key, name, row, column, value, type_str or "字符串")
            )
        # string / enum:* / 规则值 / 空类型 → 字符串
        if isinstance(value, str):
            return value
        return str(value)

    @staticmethod
    def _to_bool(value):
        if isinstance(value, bool):
            return value
        if isinstance(value, (int, float)):
            return bool(value)
        text = str(value).strip().lower()
        if text in ("true", "1", "yes", "是"):
            return True
        if text in ("false", "0", "no", "否", ""):
            return False
        raise ValueError

    # ── 原子保存 ────────────────────────────────────────────────────────
    def save_atomic(self, edits, generate=True, appends=None):
        """改表 → 校验 →（可选）生成；任何一步失败都还原到调用前。"""
        if not isinstance(edits, list):
            return {"ok": False, "error": "edits 必须是数组"}
        if appends is None:
            appends = []
        if not isinstance(appends, list):
            return {"ok": False, "error": "appends 必须是数组"}

        touched = []
        try:
            for item in list(edits) + list(appends):
                key = self._file_key((item or {}).get("file"))
                if key not in touched:
                    touched.append(key)
        except (ValueError, AttributeError, TypeError) as exc:
            return {"ok": False, "error": str(exc)}

        snapshot = self._snapshot(self._save_paths(touched))
        try:
            try:
                fresh = WorkbookModel()
                fresh.load()
                fresh.apply_edits(edits)
                fresh.apply_appends(appends)
                for key in touched:
                    fresh.workbooks[key].save(ROOT / EDITABLE_FILES[key])
            except PermissionError as exc:
                self._restore(snapshot)
                return {"ok": False, "error": "文件被占用，请先关闭 Excel 后重试（%s）" % exc}
            except (ValueError, KeyError) as exc:
                self._restore(snapshot)
                return {"ok": False, "error": str(exc)}
            except Exception as exc:  # 保存阶段的未知异常也要还原
                self._restore(snapshot)
                return {"ok": False, "error": "保存失败：%s" % exc}

            code, output = self._run_script(VALIDATE_SCRIPT)
            if code != 0:
                self._restore(snapshot)
                return {
                    "ok": False,
                    "stage": "validate",
                    "output": output,
                    "errors": parse_validation_errors(output),
                }

            if generate:
                code, gen_output = self._run_script(GENERATE_SCRIPT)
                if code != 0:
                    self._restore(snapshot)
                    return {"ok": False, "stage": "generate", "output": gen_output}
                # 校验 + 生成都成功后才写代次戳；任何失败/还原路径都不写。
                _write_reload_stamp()

            changed = [Path(EDITABLE_FILES[k]).as_posix() for k in touched]
            if generate:
                changed += [Path(rel).as_posix() for rel in GENERATED_FILES.values()]
            return {"ok": True, "output": self._last_line(output), "changed_files": changed}
        except Exception:
            self._restore(snapshot)
            raise

    def _save_paths(self, touched):
        paths = [ROOT / EDITABLE_FILES[k] for k in touched]
        paths += [ROOT / rel for rel in GENERATED_FILES.values()]
        return paths

    def _all_paths(self):
        paths = [ROOT / rel for rel in EDITABLE_FILES.values()]
        paths += [ROOT / rel for rel in GENERATED_FILES.values()]
        return paths

    @staticmethod
    def _snapshot(paths):
        snap = {}
        for path in paths:
            path = Path(path)
            snap[str(path)] = path.read_bytes() if path.exists() else None
        return snap

    @staticmethod
    def _restore(snapshot):
        for name, data in snapshot.items():
            path = Path(name)
            if data is None:
                if path.exists():
                    path.unlink()
            else:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)

    @staticmethod
    def _run_script(rel):
        proc = subprocess.run(
            [sys.executable, str(ROOT / rel)],
            cwd=str(ROOT),
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
        )
        output = (proc.stdout or "") + (proc.stderr or "")
        return proc.returncode, output

    @staticmethod
    def _last_line(text):
        lines = [line.strip() for line in text.splitlines() if line.strip()]
        return lines[-1] if lines else ""

    # ── 自检 ────────────────────────────────────────────────────────────
    def selftest(self):
        """返回 0 = 通过；失败打印中文原因并返回 1。结束时磁盘逐字节不变。"""
        try:
            self.load()
        except Exception as exc:
            print("[selftest] 加载失败：%s" % exc)
            return 1

        if not self._selftest_structure():
            return 1
        try:
            try:
                from .categories import CATEGORIES
            except ImportError:
                from categories import CATEGORIES
        except Exception:
            CATEGORIES = []
        required = sum(len(wb.sheetnames) for wb in self.workbooks.values())
        print("sheets=%d categories=%d coverage=ok" % (required, len(CATEGORIES)))

        if not self._selftest_valid_edit():
            return 1
        print("valid_edit=ok")

        if not self._selftest_invalid_edit():
            return 1
        print("invalid_restored=ok")
        return 0

    def _selftest_structure(self):
        # 动态统计：新增 Sheet/工作簿不应让自检变红；真正的覆盖检查在 coverage()。
        total = sum(len(wb.sheetnames) for wb in self.workbooks.values())

        try:
            try:
                from .categories import CATEGORIES, coverage
            except ImportError:
                from categories import CATEGORIES, coverage
        except Exception as exc:
            print("[selftest] 无法导入 categories：%s" % exc)
            return False

        # 期望数量由页签引用的真实 (file, sheet) 集合推导，避免阈值随工作表增删而失准。
        expected = len(coverage())
        if total < expected:
            print("[selftest] 已加载 Sheet 总数异常偏小：%d（应至少 %d）" % (total, expected))
            return False

        if len(CATEGORIES) != 7:
            print("[selftest] 页签数不是 7，实际 %d" % len(CATEGORIES))
            return False

        covered = coverage()
        missing = []
        for key, wb in self.workbooks.items():
            for name in wb.sheetnames:
                if name == "_Meta":  # 元数据表只读，不作为业务页签要求
                    continue
                if (key, name) not in covered:
                    missing.append("%s/%s" % (key, name))
        if missing:
            print("[selftest] 未被任何页签覆盖的 Sheet：%s" % ", ".join(missing))
            return False
        return True

    def _find_cell(self, sheet, row_number, column_name):
        col = next((c for c in sheet.columns if c["name"] == column_name), None)
        if col is None:
            return None, None, "找不到列 %s" % column_name
        row = next((r for r in sheet.rows if r["row"] == row_number), None)
        if row is None:
            return None, None, "找不到第 %d 行数据" % row_number
        return col, row["values"][col["index"] - 1], None

    def _selftest_valid_edit(self):
        snapshot = self._snapshot(self._all_paths())
        try:
            if "progression" in self.missing:
                print("[selftest] progression 缺失，跳过合法编辑")
                return True
            sheet = self.sheet("progression", "Options")
            type_col, weight_col = _column(sheet, "Type"), _column(sheet, "Weight")
            if type_col is None or weight_col is None:
                print("[selftest] 合法编辑准备失败：Options 缺少 Type / Weight 列")
                return False
            target_row = next((
                row for row in sheet.rows
                if _text(row["values"][type_col["index"] - 1]) == "LevelUp"
                and not _is_blank(row["values"][weight_col["index"] - 1])
            ), None)
            if target_row is None:
                print("[selftest] 找不到带 Weight 的升级选项行，无法做合法编辑自检")
                return False
            current = target_row["values"][weight_col["index"] - 1]

            base = (weight_col["type"] or "").split(":", 1)[0].strip().lower()
            if base in ("int", "int32", "int64"):
                new_value = int(current) + 1
            else:
                new_value = round(float(current) + 0.01, 4)
            path = ROOT / EDITABLE_FILES["progression"]
            before = _sha256(path.read_bytes())

            result = self.save_atomic(
                [{
                    "file": "progression",
                    "sheet": "Options",
                    "row": target_row["row"],
                    "column": "Weight",
                    "value": new_value,
                }],
                generate=True,
            )
            if not result.get("ok"):
                print("[selftest] 合法保存失败：%s"
                      % (result.get("error") or result.get("output")))
                return False
            if "OK:" not in result.get("output", ""):
                print("[selftest] 校验器未输出 OK：%s" % result.get("output"))
                return False
            if _sha256(path.read_bytes()) == before:
                print("[selftest] 合法编辑后 xlsx 字节未变化")
                return False

            check = WorkbookModel().load()
            check_sheet = check.sheet("progression", "Options")
            _, written, error = self._find_cell(check_sheet, target_row["row"], "Weight")
            if error or written is None or abs(float(written) - float(new_value)) > 1e-9:
                print("[selftest] 写回值不符：期望 %r，实际 %r" % (new_value, written))
                return False
            return True
        except Exception as exc:
            print("[selftest] 合法编辑自检异常：%s" % exc)
            return False
        finally:
            self._restore(snapshot)

    def _selftest_invalid_edit(self):
        snapshot = self._snapshot(self._all_paths())
        try:
            if "progression" in self.missing:
                print("[selftest] progression 缺失，跳过非法编辑")
                return True
            sheet = self.sheet("progression", "Options")
            type_col = _column(sheet, "Type")
            if type_col is None or not sheet.rows:
                print("[selftest] 非法编辑准备失败：Options 缺少 Type 列或数据行")
                return False
            target_row = sheet.rows[0]

            path = ROOT / EDITABLE_FILES["progression"]
            before = _sha256(path.read_bytes())

            result = self.save_atomic(
                [{
                    "file": "progression",
                    "sheet": "Options",
                    "row": target_row["row"],
                    "column": "Type",
                    "value": "BogusOption",
                }],
                generate=False,
            )
            if result.get("ok"):
                print("[selftest] 非法编辑居然保存成功")
                return False
            if _sha256(path.read_bytes()) != before:
                print("[selftest] 非法编辑后 xlsx 未被还原")
                return False
            return True
        except Exception as exc:
            print("[selftest] 非法编辑自检异常：%s" % exc)
            return False
        finally:
            self._restore(snapshot)


#: progression.xlsx 的两张业务表（T196：Options 合并遗物/升级/装备）。
PROGRESSION_SHEETS = ("Affixes", "Options")

#: Options.Type 的合法取值与「哪一类才必填」的列。
OPTION_TYPES = {
    "Relic": None,
    "LevelUp": "Weight",
    "Equipment": "GrantWeaponId",
}


def progression_selftest():
    """progression.xlsx 自检：缺失时打印 ``progression=skipped`` 并返回 0；存在时校验两表。"""
    path = ROOT / EDITABLE_FILES["progression"]
    if not path.exists():
        print("progression=skipped")
        return 0

    try:
        workbook = WorkbookModel().load()
    except Exception as exc:
        print("[selftest] progression 加载失败：%s" % exc)
        return 1
    if "progression" not in workbook.workbooks:
        print("[selftest] progression.xlsx 存在但未被加载")
        return 1

    for name in PROGRESSION_SHEETS:
        try:
            sheet = workbook.sheet("progression", name)
        except (KeyError, ValueError):
            print("[selftest] progression 缺少 Sheet：%s" % name)
            return 1
        if not sheet.columns:
            print("[selftest] progression/%s 没有列" % name)
            return 1
        if any(not _text(column["name"]).strip() for column in sheet.columns):
            print("[selftest] progression/%s 存在空列名" % name)
            return 1
        if not sheet.rows:
            print("[selftest] progression/%s 没有数据行" % name)
            return 1
        for row in sheet.rows:
            if len(row["values"]) != len(sheet.columns):
                print("[selftest] progression/%s 第 %d 行列数不符"
                      % (name, row["row"]))
                return 1
            if not _parseable_row(sheet.columns, row["values"]):
                print("[selftest] progression/%s 第 %d 行存在无法解析的单元格"
                      % (name, row["row"]))
                return 1

    code = _options_selftest(workbook)
    if code != 0:
        return code

    print("progression=ok")
    return 0


def _options_selftest(workbook):
    """Options：三类各至少一行；Type 合法；Weight / GrantWeaponId 按 Type 条件必填。"""
    try:
        sheet = workbook.sheet("progression", "Options")
    except (KeyError, ValueError):
        print("[selftest] progression 缺少 Options")
        return 1
    type_col = _column(sheet, "Type")
    if type_col is None:
        print("[selftest] progression/Options 缺少 Type 列")
        return 1

    seen = {name: 0 for name in OPTION_TYPES}
    for row in sheet.rows:
        type_id = _text(row["values"][type_col["index"] - 1])
        if type_id not in OPTION_TYPES:
            print("[selftest] progression/Options 第 %d 行 Type 未知：%r"
                  % (row["row"], type_id))
            return 1
        seen[type_id] += 1
        required = OPTION_TYPES[type_id]
        if not required:
            continue
        required_col = _column(sheet, required)
        if required_col is None:
            print("[selftest] progression/Options 缺少 %s 列" % required)
            return 1
        if _is_blank(row["values"][required_col["index"] - 1]):
            print("[selftest] progression/Options 第 %d 行（%s）缺少 %s"
                  % (row["row"], type_id, required))
            return 1

    for type_id, count in seen.items():
        if count == 0:
            print("[selftest] progression/Options 缺少 %s 行" % type_id)
            return 1
    return 0


_NUMERIC_BASES = ("int", "int32", "int64", "float", "double", "number", "decimal")


def _parseable_row(columns, values):
    """按第 2 行类型尝试解析每个非空单元格（只认数值/bool，其余按字符串）。"""
    for column, value in zip(columns, values):
        if _is_blank(value):
            continue
        base = (column.get("type") or "").split(":", 1)[0].strip().lower()
        try:
            if base in _NUMERIC_BASES:
                float(value)
            elif base in ("bool", "boolean"):
                WorkbookModel._to_bool(value)
        except (TypeError, ValueError):
            return False
    return True
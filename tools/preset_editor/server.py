"""预设编辑器服务：stdlib ThreadingHTTPServer，静态文件 + /api/*（无第三方依赖）。"""
from __future__ import annotations

import argparse
import functools
import json
import sys
import threading
import urllib.parse
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

_HERE = Path(__file__).resolve().parent
if str(_HERE) not in sys.path:
    sys.path.insert(0, str(_HERE))

import categories as categories_mod  # noqa: E402
import display as display_mod  # noqa: E402
import entity as entity_mod  # noqa: E402
import model as model_mod  # noqa: E402
import publish as publish_mod  # noqa: E402
import scene as scene_mod  # noqa: E402
import schema_rules  # noqa: E402
import system as system_mod  # noqa: E402

ROOT = model_mod.ROOT
STATIC_DIR = _HERE / "static"
TILE_CATALOG = ROOT / "config" / "tile_catalog.json"
MAX_BODY_BYTES = 10 * 1024 * 1024

#: /assets/ 下允许回传的扩展名 → Content-Type（glTF 及其贴图/二进制附件）。
_ASSET_CONTENT_TYPES = {
    ".glb": "model/gltf-binary",
    ".gltf": "model/gltf+json",
    ".bin": "application/octet-stream",
    ".png": "image/png",
}

#: 串行化保存：ThreadingHTTPServer 下并发保存会互相覆盖磁盘上的临时状态。
_SAVE_LOCK = threading.Lock()


def _json_default(value):
    return str(value)


def _read_tile_catalog():
    try:
        return json.loads(TILE_CATALOG.read_text(encoding="utf-8"))
    except FileNotFoundError:
        return {"error": "找不到 config/tile_catalog.json"}
    except (OSError, ValueError) as exc:
        return {"error": "读取 config/tile_catalog.json 失败：%s" % exc}


def _json_source(file_key, sheet_name):
    """JSON 来源页签；读取失败只标记该 source 的 error，不 500。"""
    source = {"file": file_key, "sheet": sheet_name}
    if file_key == "json:dungeon_generation":
        try:
            source["scene"] = scene_mod.load_dungeon_form()
        except Exception as exc:
            source["error"] = "读取地牢生成配置失败：%s" % exc
        return source
    if file_key == "json:tile_catalog":
        try:
            source["scene"] = scene_mod.load_tile_form()
        except Exception as exc:
            source["error"] = "读取地块外观失败：%s" % exc
        return source
    if file_key == "json:system_presets":
        try:
            source["system"] = system_mod.load_system_form()
        except Exception as exc:
            source["error"] = "读取系统预设失败：%s" % exc
        return source
    catalog = _read_tile_catalog()
    source["json"] = catalog
    if isinstance(catalog, dict) and catalog.get("error"):
        source["error"] = catalog["error"]
    return source


def _restore_bytes(path, data):
    try:
        path.write_bytes(data)
    except OSError:
        pass


def _restore_all(backups):
    """按备份还原已写过的文件；None 表示文件原本不存在。"""
    for name, data in backups.items():
        path = Path(name)
        if data is None:
            try:
                path.unlink()
            except OSError:
                pass
        else:
            _restore_bytes(path, data)


def _sheet_payload(sheet_model):
    return {
        "file": sheet_model.file,
        "sheet": sheet_model.sheet,
        "is_meta": sheet_model.is_meta,
        "columns": sheet_model.columns,
        "rows": sheet_model.rows,
    }


def _enrich_columns(workbook, sheet_model, enum_domains, catalog):
    """逐列走 ``schema_rules.enrich_column``（与 entity 视图共用唯一实现）。"""
    return [
        schema_rules.enrich_column(workbook, sheet_model, column, enum_domains, catalog)
        for column in sheet_model.columns
    ]


def build_model_payload():
    workbook = model_mod.WorkbookModel().load()
    catalog = display_mod.DisplayCatalog(workbook)
    enum_domains = schema_rules.load_enum_domains()
    all_sheets = {}
    result_categories = []
    payload_cache = {}

    def sheet_payload(file_key, sheet_name):
        cache_key = (file_key, sheet_name)
        if cache_key not in payload_cache:
            sheet_model = workbook.sheet(file_key, sheet_name)
            payload = _sheet_payload(sheet_model)
            payload["columns"] = _enrich_columns(
                workbook, sheet_model, enum_domains, catalog
            )
            payload["rowMeta"] = catalog.row_meta(file_key, sheet_name)
            payload_cache[cache_key] = payload
        return payload_cache[cache_key]

    for category in categories_mod.CATEGORIES:
        entry = {
            "id": category["id"],
            "title": category["title"],
            "advanced": bool(category.get("advanced")),
            "sources": [],
        }
        for source in category["sources"]:
            file_key = source["file"]
            sheet_name = source["sheet"]
            if file_key.startswith("json:"):
                entry["sources"].append(_json_source(file_key, sheet_name))
                continue
            source_wb = workbook.workbooks.get(file_key)
            if source_wb is None or sheet_name not in source_wb.sheetnames:
                # progression.xlsx 可能尚未落地（T144 并行）：只标记该来源缺失。
                entry["sources"].append({
                    "file": file_key,
                    "sheet": sheet_name,
                    "missing": True,
                    "error": "表未生成（等待 T144）：%s"
                             % model_mod.EDITABLE_FILES.get(file_key, file_key),
                })
                continue
            payload = sheet_payload(file_key, sheet_name)
            entry["sources"].append(payload)
            all_sheets["%s/%s" % (file_key, sheet_name)] = payload
        result_categories.append(entry)
    return {
        "ok": True,
        "categories": result_categories,
        "sheets": all_sheets,
        "enumDomains": enum_domains,
        "entities": entity_mod.build_entities(workbook, catalog, enum_domains),
    }


class EditorHandler(SimpleHTTPRequestHandler):
    def _send_json(self, payload):
        body = json.dumps(payload, ensure_ascii=False, default=_json_default).encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _path(self):
        return self.path.split("?", 1)[0]

    def _send_not_found(self):
        body = b"not found"
        self.send_response(404)
        self.send_header("Content-Type", "text/plain; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def _serve_asset(self, path):
        """/assets/ 下的模型 / 贴图 / 二进制文件；越界或不存在一律 404。"""
        decoded = urllib.parse.unquote(path)
        content_type = _ASSET_CONTENT_TYPES.get(Path(decoded).suffix.lower())
        if content_type is None:
            return self._send_not_found()
        assets_root = (ROOT / "assets").resolve()
        try:
            target = (ROOT / decoded.lstrip("/")).resolve()
        except OSError:
            return self._send_not_found()
        if not target.is_relative_to(assets_root) or not target.is_file():
            return self._send_not_found()
        try:
            data = target.read_bytes()
        except OSError:
            return self._send_not_found()
        self.send_response(200)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "max-age=60")
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        path = self._path()
        if path.startswith("/assets/"):
            return self._serve_asset(path)
        try:
            if path == "/api/health":
                return self._send_json({"ok": True})
            if path == "/api/model":
                return self._send_json(build_model_payload())
        except Exception as exc:
            return self._send_json({"ok": False, "error": "读取模型失败：%s" % exc})
        return super().do_GET()

    def do_POST(self):
        if self._path() == "/api/publish":
            try:
                length = int(self.headers.get("Content-Length") or 0)
                body = {}
                if length > 0:
                    if length > MAX_BODY_BYTES:
                        return self._send_json({"ok": False, "error": "请求体超过 10MB 上限"})
                    raw = self.rfile.read(length)
                    if raw:
                        body = json.loads(raw.decode("utf-8"))
                if not isinstance(body, dict):
                    return self._send_json({"ok": False, "error": "请求体必须是 JSON 对象"})
                dry_run = bool(body.get("dryRun", False))
                with _SAVE_LOCK:
                    result = publish_mod.publish(ROOT, dry_run=dry_run)
                return self._send_json(result)
            except (ValueError, UnicodeDecodeError) as exc:
                return self._send_json({"ok": False, "error": "请求解析失败：%s" % exc})
            except Exception as exc:
                return self._send_json({"ok": False, "error": "发布失败：%s" % exc})
        if self._path() != "/api/save":
            return self._send_json({"ok": False, "error": "未知接口：%s" % self._path()})
        try:
            length = int(self.headers.get("Content-Length") or 0)
            if length <= 0:
                return self._send_json({"ok": False, "error": "请求体为空"})
            if length > MAX_BODY_BYTES:
                return self._send_json({"ok": False, "error": "请求体超过 10MB 上限"})
            raw = self.rfile.read(length)
            body = json.loads(raw.decode("utf-8"))
            if not isinstance(body, dict):
                return self._send_json({"ok": False, "error": "请求体必须是 JSON 对象"})
            edits = body.get("edits")
            scene_edits = body.get("sceneEdits")
            tile_edits = body.get("tileEdits")
            system_edits = body.get("systemEdits")
            if edits is None:
                edits = []
            if scene_edits is None:
                scene_edits = []
            if tile_edits is None:
                tile_edits = []
            if system_edits is None:
                system_edits = []
            if not isinstance(edits, list):
                return self._send_json({"ok": False, "error": "edits 必须是数组"})
            if not isinstance(scene_edits, list):
                return self._send_json({"ok": False, "error": "sceneEdits 必须是数组"})
            if not isinstance(tile_edits, list):
                return self._send_json({"ok": False, "error": "tileEdits 必须是数组"})
            if not isinstance(system_edits, list):
                return self._send_json({"ok": False, "error": "systemEdits 必须是数组"})

            raw_appends = body.get("appends")
            if raw_appends is None:
                raw_appends = []
            if not isinstance(raw_appends, list):
                return self._send_json({"ok": False, "error": "appends 必须是数组"})
            appends = list(raw_appends)

            if not edits and not scene_edits and not tile_edits and not system_edits and not appends:
                return self._send_json({"ok": False, "error": "没有要保存的修改"})
            generate = bool(body.get("generate", True))
            with _SAVE_LOCK:
                backups = {}
                results = []

                # 顺序固定：场景 → 地块 → 系统预设 → xlsx；后者失败时还原前面已写的文件。
                json_jobs = (
                    (scene_edits, scene_mod.DUNGEON_FILE, scene_mod.apply_dungeon_edits),
                    (tile_edits, scene_mod.TILE_FILE, scene_mod.apply_tile_edits),
                    (system_edits, system_mod.SYSTEM_FILE, system_mod.apply_system_edits),
                )
                for job_edits, rel_path, apply_fn in json_jobs:
                    if not job_edits:
                        continue
                    job_path = ROOT / rel_path
                    try:
                        backups[str(job_path)] = job_path.read_bytes()
                    except OSError:
                        backups[str(job_path)] = None
                    result = apply_fn(job_edits)
                    if not result.get("ok"):
                        _restore_all(backups)
                        return self._send_json(result)
                    results.append(result)

                if edits or appends:
                    result = model_mod.WorkbookModel().save_atomic(
                        edits, generate=generate, appends=appends
                    )
                    if not result.get("ok"):
                        _restore_all(backups)
                        if backups:
                            result["error"] = (
                                (result.get("error") or "保存失败")
                                + "；场景/地块修改已还原"
                            )
                        return self._send_json(result)
                    results.append(result)

                if len(results) == 1:
                    final = results[0]
                else:
                    output = "；".join(
                        part for part in (item.get("output") for item in results) if part
                    )
                    changed_files = []
                    for item in results:
                        changed_files.extend(item.get("changed_files", []))
                    final = {
                        "ok": True,
                        "output": output,
                        "changed_files": changed_files,
                    }
                return self._send_json(final)
        except (ValueError, UnicodeDecodeError) as exc:
            return self._send_json({"ok": False, "error": "请求解析失败：%s" % exc})
        except Exception as exc:
            return self._send_json({"ok": False, "error": "保存失败：%s" % exc})

    def log_message(self, fmt, *args):
        sys.stderr.write("[preset-editor] %s - %s\n" % (self.address_string(), fmt % args))


def main(argv=None):
    parser = argparse.ArgumentParser(description="BiuBiuOrigin 预设编辑器")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8765)
    parser.add_argument("--selftest", action="store_true", help="跑模型自检后退出")
    args = parser.parse_args(argv)

    if args.selftest:
        code = model_mod.WorkbookModel().selftest()
        if code != 0:
            return code
        code = model_mod.progression_selftest()
        if code != 0:
            return code
        code = scene_mod.scene_selftest()
        if code != 0:
            return code
        code = scene_mod.tile_selftest()
        if code != 0:
            return code
        code = display_mod.selftest()
        if code != 0:
            return code
        code = entity_mod.entity_selftest()
        if code != 0:
            return code
        code = system_mod.system_selftest()
        print("system=%s" % ("ok" if code == 0 else "FAIL"))
        if code != 0:
            return code
        code = publish_mod.publish_selftest()
        if code != 0:
            return code
        return 0

    handler = functools.partial(EditorHandler, directory=str(STATIC_DIR))
    server = ThreadingHTTPServer((args.host, args.port), handler)
    print("预设编辑器: http://%s:%d  (root=%s)" % (args.host, args.port, ROOT), flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
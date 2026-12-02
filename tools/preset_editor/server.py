"""预设编辑器服务：stdlib ThreadingHTTPServer，静态文件 + /api/*（无第三方依赖）。"""
from __future__ import annotations

import argparse
import functools
import json
import sys
import threading
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

_HERE = Path(__file__).resolve().parent
if str(_HERE) not in sys.path:
    sys.path.insert(0, str(_HERE))

import categories as categories_mod  # noqa: E402
import model as model_mod  # noqa: E402

ROOT = model_mod.ROOT
STATIC_DIR = _HERE / "static"
TILE_CATALOG = ROOT / "config" / "tile_catalog.json"
MAX_BODY_BYTES = 10 * 1024 * 1024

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


def _sheet_payload(sheet_model):
    return {
        "file": sheet_model.file,
        "sheet": sheet_model.sheet,
        "is_meta": sheet_model.is_meta,
        "columns": sheet_model.columns,
        "rows": sheet_model.rows,
    }


def build_model_payload():
    workbook = model_mod.WorkbookModel().load()
    all_sheets = {}
    result_categories = []
    for category in categories_mod.CATEGORIES:
        entry = {"id": category["id"], "title": category["title"], "sources": []}
        for source in category["sources"]:
            file_key = source["file"]
            sheet_name = source["sheet"]
            if file_key.startswith("json:"):
                entry["sources"].append({
                    "file": file_key,
                    "sheet": sheet_name,
                    "json": _read_tile_catalog(),
                })
                continue
            payload = _sheet_payload(workbook.sheet(file_key, sheet_name))
            entry["sources"].append(payload)
            all_sheets["%s/%s" % (file_key, sheet_name)] = payload
        result_categories.append(entry)
    return {"ok": True, "categories": result_categories, "sheets": all_sheets}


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

    def do_GET(self):
        path = self._path()
        try:
            if path == "/api/health":
                return self._send_json({"ok": True})
            if path == "/api/model":
                return self._send_json(build_model_payload())
        except Exception as exc:
            return self._send_json({"ok": False, "error": "读取模型失败：%s" % exc})
        return super().do_GET()

    def do_POST(self):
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
            if not isinstance(edits, list):
                return self._send_json({"ok": False, "error": "edits 必须是数组"})
            generate = bool(body.get("generate", True))
            with _SAVE_LOCK:
                result = model_mod.WorkbookModel().save_atomic(edits, generate=generate)
            return self._send_json(result)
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
        return model_mod.WorkbookModel().selftest()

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
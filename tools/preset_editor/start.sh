#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
# 默认监听 0.0.0.0:仅本机开发用;Windows 浏览器访问 WSL 的 127.0.0.1 不通,0.0.0.0 实测可以。
# 不想暴露到局域网可手动传 --host 127.0.0.1。
exec python3 tools/preset_editor/server.py --host 0.0.0.0 "$@"
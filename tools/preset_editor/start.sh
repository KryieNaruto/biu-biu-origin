#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
# 默认监听 0.0.0.0:仅本机开发用;便于本机/局域网浏览器访问。
# 只想本机访问(不暴露到局域网)可手动传 --host 127.0.0.1。
# 注:旧注释提到的「Windows 浏览器访问 WSL 127.0.0.1 不通」属迁移前的历史环境。
exec python3 tools/preset_editor/server.py --host 0.0.0.0 "$@"
#!/usr/bin/env bash
# publish_and_build.sh —— 任务做完后一条命令:推送 main → Windows 拉取 → Windows 编译
# 用法: ./tools/publish_and_build.sh
# 可用环境变量覆盖: REPO_ROOT WIN_REPO DOTNET
set -euo pipefail

# ---- 变量(可被环境变量覆盖) ----
: "${REPO_ROOT:=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)}"
: "${WIN_REPO:=/mnt/e/workspace/myspace/godot_game/biu-biu-origin}"
: "${DOTNET:=/mnt/c/Program Files/dotnet/dotnet.exe}"

# Windows 侧 git 统一前缀(规避 /mnt/e 仓库的 dubious ownership)
WIN_GIT=(git -c safe.directory='*' -C "$WIN_REPO")

# ---- 预检:任一失败 exit 1,不动任何远端 ----
echo "[publish] 预检 ..."
cd "$REPO_ROOT"

branch="$(git rev-parse --abbrev-ref HEAD)"
if [ "$branch" != "main" ]; then
  echo "错误:当前分支为 '$branch',必须在 main 上执行。" >&2
  exit 1
fi

if [ -n "$(git status --porcelain)" ]; then
  echo "错误:工作区不干净,请先提交或暂存改动。" >&2
  exit 1
fi

if ! git fetch origin; then
  echo "错误:git fetch origin 失败。" >&2
  exit 1
fi

if ! git merge-base --is-ancestor origin/main HEAD; then
  echo "错误:main 落后于 origin/main,先 rebase。" >&2
  exit 1
fi

local_head="$(git rev-parse HEAD)"
origin_head="$(git rev-parse origin/main)"
short="$(git rev-parse --short HEAD)"

# ---- 推送(失败 exit 2) ----
if [ "$local_head" = "$origin_head" ]; then
  echo "[publish] push 跳过:无新提交可推送"
else
  echo "[publish] push origin main ..."
  if ! git push origin main; then
    echo "错误:git push origin main 失败。" >&2
    exit 2
  fi
fi

# ---- Windows 拉取(失败 exit 3) ----
echo "[publish] windows pull ..."
if ! "${WIN_GIT[@]}" pull --ff-only origin main; then
  echo "错误:Windows 检出拉取失败($WIN_REPO)。" >&2
  exit 3
fi

win_head="$("${WIN_GIT[@]}" rev-parse HEAD)"
local_head="$(git rev-parse HEAD)"   # 重申:确保对比的是最新本地 HEAD
if [ "$win_head" != "$local_head" ]; then
  echo "错误:Windows 检出 HEAD($win_head)与本地 HEAD($local_head)不一致。" >&2
  exit 3
fi

# ---- 编译(失败 exit 4) ----
echo "[publish] build ..."
build_log="$(mktemp)"
trap 'rm -f "$build_log"' EXIT

build_ok=0
if ( cd "$WIN_REPO" && "$DOTNET" build ) > "$build_log" 2>&1; then
  build_ok=1
fi

# 过滤输出:只显示命中关键字的行
grep -E 'error|Error|Build succeeded|Build FAILED|警告|Warning\(s\)' "$build_log" || true

if [ "$build_ok" -ne 1 ]; then
  echo "错误:Windows 侧 dotnet build 失败。原始输出尾部 30 行:" >&2
  tail -n 30 "$build_log" >&2
  exit 4
fi

# ---- 汇总(格式固定,方便 agent 引用) ----
win_short="${win_head:0:7}"
echo "[publish] ok commit=$short windows=$win_short build=ok"
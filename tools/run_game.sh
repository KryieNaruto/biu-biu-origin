#!/usr/bin/env bash
# run_game.sh —— 不经过 Godot 编辑器，直接独立运行本项目场景。
#
# 独立进程运行没有编辑器自身的渲染/调试开销，因此帧率通常比在编辑器里按 F5 更高。
#
# 用法:
#   tools/run_game.sh [场景别名|场景相对路径] [传给 Godot 的额外参数...]
#
# 场景别名:
#   main          → scenes/main/DungeonGame.tscn     (省略参数时的默认值)
#   greybox       → scenes/debug/GreyboxArena.tscn
#   training      → scenes/debug/TrainingRoom.tscn
#   hordesim      → scenes/debug/HordeSim2D.tscn
#   dungeonmap2d  → scenes/debug/DungeonMap2D.tscn
#
# 示例:
#   tools/run_game.sh                          # 运行默认主场景
#   tools/run_game.sh greybox --print-fps      # 运行灰盒场景并打印帧率
#   tools/run_game.sh scenes/debug/GreyboxArena.tscn --print-fps
#
# Godot 可执行文件查找顺序: 环境变量 $GODOT > PATH 中的 godot > $HOME/bin/godot

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# —— 定位 Godot 可执行文件 ——
if [[ -n "${GODOT:-}" ]]; then
	GODOT_BIN="$GODOT"
elif command -v godot >/dev/null 2>&1; then
	GODOT_BIN="$(command -v godot)"
elif [[ -x "$HOME/bin/godot" ]]; then
	GODOT_BIN="$HOME/bin/godot"
else
	echo "错误: 找不到 Godot 可执行文件。请设置环境变量 \$GODOT，或把 godot 放进 PATH。" >&2
	exit 1
fi

# —— 解析场景参数: 别名映射, 否则当作相对 ROOT 的路径 ——
TARGET="${1:-main}"
case "$TARGET" in
	main)         SCENE_PATH="scenes/main/DungeonGame.tscn" ;;
	greybox)      SCENE_PATH="scenes/debug/GreyboxArena.tscn" ;;
	training)     SCENE_PATH="scenes/debug/TrainingRoom.tscn" ;;
	hordesim)     SCENE_PATH="scenes/debug/HordeSim2D.tscn" ;;
	dungeonmap2d) SCENE_PATH="scenes/debug/DungeonMap2D.tscn" ;;
	*)            SCENE_PATH="$TARGET" ;;
esac

# —— 校验场景文件存在 ——
if [[ ! -f "$ROOT/$SCENE_PATH" ]]; then
	echo "错误: 场景文件不存在: $ROOT/$SCENE_PATH" >&2
	exit 1
fi

# —— 运行: 第一个参数之后的所有参数原样透传给 Godot ——
# 先 shift 掉场景参数, 再用 "$@" 透传; 无参数时不能直接 shift(会返回非零导致 set -e 退出)
if (( $# > 0 )); then
	shift
fi
exec "$GODOT_BIN" --path "$ROOT" "$SCENE_PATH" "$@"

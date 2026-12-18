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
#   tools/run_game.sh greybox --disable-vsync --max-fps 60   # 高负载机器上避免 vsync 量化掉帧
#
# 启动前资产门禁:
#   默认先运行 tools/check_runtime_assets.py，角色引用的外观包缺模型时中止启动
#   （运行期遇到缺模型只会静默回退三棱柱/箭头）。临时排查可加 --skip-asset-check
#   跳过门禁；该参数只用于本脚本，不会透传给 Godot。
#
# Godot 可执行文件查找顺序: 环境变量 $GODOT > PATH 中的 godot > $HOME/bin/godot

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# —— 剥离门禁逃生口参数: --skip-asset-check 只给本脚本用, 不透传给 Godot ——
# 遇到 "--" 即停止剥离: "--" 及其后的参数全部原样透传, 避免未来游戏参数同名被误剥。
SKIP_ASSET_CHECK=0
SEEN_SEPARATOR=0
ARGS=()
for arg in "$@"; do
	if [[ "$SEEN_SEPARATOR" -eq 0 ]]; then
		if [[ "$arg" == "--" ]]; then
			SEEN_SEPARATOR=1
			ARGS+=("$arg")
			continue
		fi
		if [[ "$arg" == "--skip-asset-check" ]]; then
			SKIP_ASSET_CHECK=1
			continue
		fi
	fi
	ARGS+=("$arg")
done
set -- "${ARGS[@]}"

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

# —— 运行前模型资产门禁 (T265) ——
# 角色引用的 ArtPack 缺 glb 时, 运行期只会静默回退三棱柱/箭头; 这里把它变成启动前明确失败。
# 退出码区分: 2 = data/generated 缺失/损坏（先跑数据管线）; 1 = 确实缺模型资产。
if [[ "$SKIP_ASSET_CHECK" -eq 0 ]]; then
	ASSET_RC=0
	python3 "$ROOT/tools/check_runtime_assets.py" --root "$ROOT" || ASSET_RC=$?
	if [[ "$ASSET_RC" -eq 2 ]]; then
		echo "[run_game] data/generated 缺失或损坏，请先运行 python3 tools/data_pipeline/gen_content_json.py" >&2
		exit 2
	elif [[ "$ASSET_RC" -ne 0 ]]; then
		echo "[run_game] 已中止启动，请先补齐模型资产（临时排查可加 --skip-asset-check 跳过门禁）。" >&2
		exit 1
	fi
fi

# —— 高负载提示: 避免把外部机器负载误判为游戏卡顿 ——
# 60Hz 垂直同步下，任一帧越过 16.6ms 会被量化成 30fps；当本机被其它重活（编译/安卓模拟器等）
# 占满时，即便游戏每帧仅数 ms，vsync-on 也会表现为 30~45fps 抖动。此处仅提示，不阻断运行。
if [[ -r /proc/loadavg ]]; then
	LOAD1="$(cut -d' ' -f1 /proc/loadavg)"
	NCORES="$(nproc 2>/dev/null || echo 1)"
	if awk -v l="$LOAD1" -v n="$NCORES" 'BEGIN{exit !(l > n*0.7)}'; then
		printf '%s\n' \
			"[run_game] 提示: 当前负载 load=${LOAD1}（${NCORES} 核），后台重活（编译/模拟器等）较多时，vsync 可能把帧率量化到 30fps。" \
			"[run_game]        若画面发卡而游戏并不慢，可先关闭后台重活，或改用: tools/run_game.sh <场景> --disable-vsync --max-fps 60" >&2
	fi
fi

# —— 运行: 第一个参数之后的所有参数原样透传给 Godot ——
# 先 shift 掉场景参数, 再用 "$@" 透传; 无参数时不能直接 shift(会返回非零导致 set -e 退出)
if (( $# > 0 )); then
	shift
fi
exec "$GODOT_BIN" --path "$ROOT" "$SCENE_PATH" "$@"

#!/usr/bin/env bash
# =============================================================================
#  build_native.sh —— GDExtension 一键构建（Ubuntu/Linux，bash 版）
# =============================================================================
#  这是 native/build_native.ps1（遗留 Windows/MSVC 流程）的 bash 等价物。
#  与 Windows 版的差异：
#    - 不需要 vcvars64：Linux 直接用系统 gcc/g++
#    - 不需要 Godot 导出 gdextension_interface.h：godot-cpp 自带 API
#    - 每个构建配置使用独立的单配置 Ninja 目录（build-linux-debug / build-linux-release）
#
#  用法：
#    native/build_native.sh            # 依次构建 Debug 与 Release
#    native/build_native.sh Debug      # 只构建 Debug
#    native/build_native.sh Release    # 只构建 Release
#
#  可用环境变量覆盖：
#    GODOTCPP_REPO   godot-cpp 仓库地址（网络不稳可换镜像）
# =============================================================================

set -euo pipefail

# --- 仓库根：脚本位于 native/，上一级即仓库根 ------------------------------
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

# --- 钉死的事实（与 AGENTS.md §6 保持一致）---------------------------------
GODOTCPP_REPO="${GODOTCPP_REPO:-https://gh-proxy.com/https://github.com/godotengine/godot-cpp}"
GODOTCPP_COMMIT="e103d348c4b2d8df7b819126d855e19381cb9a87"
GODOTCPP_API_VERSION="4.7"

LIB_DIR="$ROOT/native/gdextension/libgodot-cpp"
BIN_DIR="$ROOT/addons/biu_biu_native/bin"

# --- 辅助输出 --------------------------------------------------------------
step() { printf '\n==> %s\n' "$*"; }
die()  { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

# --- 第 0 步：检查工具链 ----------------------------------------------------
step '检查工具链（cmake / ninja / python3）'
for tool in cmake ninja python3; do
    if ! command -v "$tool" >/dev/null 2>&1; then
        die "未找到 $tool，请先安装或在 PATH 中提供（例如 cmake/ninja 可用 pipx 安装）"
    fi
done
printf 'cmake   : %s\n' "$(command -v cmake)"
printf 'ninja   : %s\n' "$(command -v ninja)"
printf 'python3 : %s\n' "$(command -v python3)"

# --- 第 1 步：准备 godot-cpp 并锁定 commit ----------------------------------
step "准备 godot-cpp，锁定 commit $GODOTCPP_COMMIT"
if [ ! -d "$LIB_DIR/.git" ]; then
    printf 'godot-cpp 缺失，浅克隆 master 分支 ...\n'
    git clone --depth 1 --branch master "$GODOTCPP_REPO" "$LIB_DIR"
fi

head="$(git -C "$LIB_DIR" rev-parse HEAD)"
printf 'godot-cpp 当前 HEAD : %s\n' "$head"
if [ "$head" != "$GODOTCPP_COMMIT" ]; then
    printf '警告：HEAD 与锁定 commit 不一致，正在抓取并检出 ...\n'
    git -C "$LIB_DIR" fetch --depth 1 origin "$GODOTCPP_COMMIT"
    git -C "$LIB_DIR" checkout --detach "$GODOTCPP_COMMIT"
    head="$(git -C "$LIB_DIR" rev-parse HEAD)"
    printf 'godot-cpp 现在 HEAD : %s\n' "$head"
fi

# --- 第 2 步：决定要构建的配置列表 ------------------------------------------
# 第一个参数为 Debug/Release 时只构建该配置，否则两者都构建。
configs=()
if [ "$#" -ge 1 ]; then
    case "$1" in
        Debug|Release)
            configs=("$1")
            ;;
        *)
            die "无效的构建配置 '$1'（只允许 Debug 或 Release）"
            ;;
    esac
else
    configs=(Debug Release)
fi

# --- 第 3 步：逐配置构建（单配置 Ninja）-------------------------------------
artifacts=()
for cfg in "${configs[@]}"; do
    # 配置名转小写，得到 build-linux-debug / build-linux-release
    cfg_lower="$(printf '%s' "$cfg" | tr '[:upper:]' '[:lower:]')"
    builddir="$ROOT/native/build-linux-${cfg_lower}"

    step "配置 CMake（$cfg）→ $builddir"
    cmake -S "$ROOT/native" -B "$builddir" -G Ninja \
        -DCMAKE_MAKE_PROGRAM="$(command -v ninja)" \
        -DCMAKE_BUILD_TYPE="$cfg" \
        -DGODOTCPP_API_VERSION="$GODOTCPP_API_VERSION"

    step "构建（$cfg，并行 $(( $(nproc) )) 路）"
    cmake --build "$builddir" -j "$(nproc)"

    step "校验产物（$cfg）"
    so="$BIN_DIR/biu_biu_native.linux.${cfg}.x86_64.so"
    if [ ! -f "$so" ]; then
        printf '预期路径 : %s\n' "$so" >&2
        printf '实际目录内容：\n' >&2
        ls -l "$BIN_DIR" >&2 || true
        die "未在 .gdextension 期望的位置找到产物（$so）"
    fi
    artifacts+=("$so")
done

# --- 第 4 步：成功摘要 ------------------------------------------------------
step '构建完成，生成产物：'
for so in "${artifacts[@]}"; do
    size="$(stat -c '%s' "$so" 2>/dev/null || printf '?')"
    printf '  %s  (%s bytes)\n' "$so" "$size"
done
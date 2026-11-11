#!/usr/bin/env python3
"""Regenerate build/step1.bat and build/step2a.bat from `ninja -t commands`.

WHY THIS FILE EXISTS
--------------------
The hand-maintained step1.bat used to contain only 8 cl.exe invocations for
19 translation units.  gltf_loader.cpp, fbx_loader*.cpp, texture.cpp,
wic_*.cpp, scanner.cpp and model_data.cpp were never compiled, yet lib.exe
re-packed av_core.lib from the stale .obj files and all.bat still printed
ALLDONE.  Seven rounds of self-test output identical numbers because no source
edit ever reached the binary.  See ARCHITECTURE.md §24.12.3.

The fix is to derive the command list from Ninja (the single source of truth
for the build) instead of maintaining it by hand, so it cannot drift from
CMakeLists.txt again.

NOTE: this script lives OUTSIDE build/ on purpose.  `.gitignore` line 164
ignores `tools/*/build/`, so the previous copy was silently never committed and
was lost on a routine cleanup.  Keep it next to CMakeLists.txt, which is tracked.

USAGE
-----
    cd tools/asset_viewer2/build
    python ../mksteps.py            # rewrite step1.bat / step2a.bat
    python ../mksteps.py --check    # exit 1 if the files on disk are stale

Requires: a configured build dir (CMakeCache.txt present) so that
`ninja -t commands` can answer.  Run it after any CMakeLists.txt change.
"""

import os
import re
import subprocess
import sys

# Absolute tools, matching AGENTS.md §6.  Kept explicit so the script does not
# depend on PATH (cl.exe is not on PATH without vcvars64.bat).
NINJA = r"D:\env\ninja\ninja.exe"
CMAKE_DIR = r"D:\env\cmake\cmake-3.31.12-windows-x86_64\bin"

# Expected number of translation units.  The list itself is DERIVED from Ninja
# (see discover_units) rather than maintained by hand -- a hand-written list is
# precisely what broke in §24.12.3.  This count is only a sanity assertion: if
# CMakeLists.txt legitimately gains or loses a source file, update the number
# here so the change is a deliberate, reviewable edit.
EXPECTED_UNIT_COUNT = 20  # 19 -> 20: src/core/shot_png.cpp (--shot 截图回读诊断) 加入 av_core

# NOTE: no link-flag injection here by design.  dbghelp.lib and /DEBUG
# /OPT:NOICF are declared in CMakeLists.txt (target_link_libraries /
# target_link_options) so Ninja already emits them.  An earlier version of this
# script patched them into the generated command line instead, which does not
# work: CMake's `vs_link_exe` re-synthesizes the linker command from its own
# flags, so anything spliced into the wrapper is silently discarded and the link
# fails with LNK2019 on every Sym* call.  Fix the build description, not the
# generated script.



def die(msg):
    sys.stderr.write("mksteps: " + msg + "\n")
    sys.exit(1)


def run_commands(build_dir):
    """Return the full command list Ninja would run, in dependency order."""
    try:
        out = subprocess.check_output(
            [NINJA, "-t", "commands"], cwd=build_dir, stderr=subprocess.STDOUT
        )
    except FileNotFoundError:
        die("ninja not found at " + NINJA)
    except subprocess.CalledProcessError as exc:
        die("`ninja -t commands` failed (is the build dir configured?)\n"
            + exc.output.decode("utf-8", "replace"))
    text = out.decode("utf-8", "replace").replace("\r\n", "\n")
    return [line for line in text.split("\n") if line.strip()]


def find_compile(commands, unit):
    """The cl.exe command line that compiles `unit`."""
    needle = unit.replace("/", "\\")
    hits = [c for c in commands if c.rstrip().endswith(needle)]
    if not hits:
        # Ninja sometimes emits forward slashes; retry leniently.
        hits = [c for c in commands if unit in c.replace("\\", "/")]
    if not hits:
        die("no compile rule found for %s -- is it listed in CMakeLists.txt?"
            % unit)
    return hits[-1]


def discover_units(commands):
    """Every .cpp that Ninja compiles, as a path relative to the project root.

    Derived rather than hard-coded: a unit that exists in CMakeLists.txt but is
    missing here would silently never be compiled, which is the exact failure
    documented in ARCHITECTURE.md §24.12.3.
    """
    units = set()
    for cmd in commands:
        if "-c " not in cmd:
            continue
        m = re.search(r"asset_viewer2[\\/](src[\\/][^\s]+\.cpp)\s*$", cmd)
        if m:
            units.add(m.group(1).replace("\\", "/"))
    found = sorted(units)
    if len(found) != EXPECTED_UNIT_COUNT:
        die("found %d translation units, expected %d -- CMakeLists.txt changed.\n"
            "  found: %s\n  Update EXPECTED_UNIT_COUNT only after confirming the "
            "new file list is intended."
            % (len(found), EXPECTED_UNIT_COUNT, ", ".join(found)))
    return found


def link_once(commands, target, needle, must_contain=()):
    """The single command that links/archives `target`.

    Substring matching alone is unsafe, and that is not hypothetical: asking for
    the `av_core.lib` archive with needle "lib" matched CMake's
    `cmake -E vs_link_exe ...` line, because "vs_link_exe" contains "lib".
    Result: step1.bat never ran lib.exe, the .lib files were never re-archived
    from the fresh .obj files, and the exe link silently resolved against stale
    objects -- the exact §24.12.3 failure this script exists to prevent.

    So every candidate must also contain each string in `must_contain`
    (e.g. "lib.exe" for archives, "link.exe" for executables).
    """
    hits = [c for c in commands
            if needle in c and all(m in c for m in must_contain)]
    if not hits:
        die("no rule found for %s (needle=%r, must_contain=%r)"
            % (target, needle, tuple(must_contain)))
    # LAST match: ninja lists archive steps before the link step, so an earlier
    # hit for "av_gpu" would be av_core's archive line.
    return hits[-1]


def render(build_dir, commands):
    units = discover_units(commands)
    lines = ["@echo off", "", "cd /d " + build_dir, ""]

    # --- step1: every translation unit, then both static libraries ----------
    step1 = list(lines)
    for unit in units:
        step1.append(find_compile(commands, unit))
        # A self-test that reads stale .obj is worse than no self-test.
        step1.append("if errorlevel 1 exit /b 1")
        step1.append("")
    # ★ av_imgui 必须在这里归档。它不在 discover_units() 里（那是链接进 exe 的
    #   翻译单元清单，imgui 只进静态库），早先只有 av_core/av_gpu 两行，于是
    #   凡是没有事先把 av_imgui.lib 建出来的构建目录，链接必然
    #   `LNK1181 无法打开输入文件 av_imgui.lib` —— 而且只有换到全新 build 目录
    #   才会暴露（老目录里旧 lib 一直在）。判据：本目录新增 target 时列表漏了它，
    #   症状就是「编译全过、链接找不到 lib」。
    for lib in ("av_core.lib", "av_gpu.lib", "av_imgui.lib"):
        step1.append(link_once(commands, lib, lib, must_contain=("lib.exe",)))
        step1.append("if errorlevel 1 exit /b 1")
        step1.append("")
    # imgui 的 .obj 编译必须排在归档之前，而 ninja 给的 lib.exe 行只引用 obj，
    # 不负责编译它们。这里把 av_imgui 目标本身交给 ninja 一次（幂等：已最新则
    # 什么也不做），确保归档时 obj 一定存在且是最新的。
    imgui_cmds = [c for c in commands if "av_imgui.dir" in c and "/Fo" in c]
    if imgui_cmds:
        step1.insert(len(lines), "call %s av_imgui.lib" % NINJA)
        step1.insert(len(lines) + 1, "if errorlevel 1 exit /b 1")
        step1.insert(len(lines) + 2, "")

    # --- step2a: link the exe, compile shaders ------------------------------
    step2 = list(lines)
    step2.append(link_once(commands, "asset_viewer2.exe", "asset_viewer2.exe",
                           must_contain=("link.exe",)))
    step2.append("if errorlevel 1 exit /b 1")
    step2.append("")
    # `ninja -t commands` emits a single combined glslc rule (cmd.exe chaining
    # two invocations), so match on the -fshader-stage flag rather than on the
    # compiler name -- the name appears only once, mid-line.
    shaders = [c for c in commands if "-fshader-stage" in c]
    if not shaders:
        die("no glslc rule found -- shaders would never be recompiled")
    for shader in shaders:
        step2.append(shader)
        step2.append("if errorlevel 1 exit /b 1")
        step2.append("")

    return ("\r\n".join(step1) + "\r\n", "\r\n".join(step2) + "\r\n")


def main():
    build_dir = os.path.abspath(os.getcwd())
    if not os.path.isfile(os.path.join(build_dir, "CMakeCache.txt")):
        die("run this from the build dir (no CMakeCache.txt in %s)" % build_dir)

    commands = run_commands(build_dir)
    unit_count = len(discover_units(commands))
    step1, step2 = render(build_dir, commands)

    targets = [("step1.bat", step1), ("step2a.bat", step2)]
    check_only = "--check" in sys.argv[1:]

    stale = []
    for name, text in targets:
        path = os.path.join(build_dir, name)
        current = None
        if os.path.isfile(path):
            with open(path, "r", encoding="utf-8", newline="") as fh:
                current = fh.read()
        if current != text:
            stale.append(name)
            if not check_only:
                with open(path, "w", encoding="utf-8", newline="") as fh:
                    fh.write(text)

    if check_only:
        if stale:
            print("mksteps: STALE -> " + ", ".join(stale))
            return 1
        print("mksteps: up to date")
        return 0

    if stale:
        print("mksteps: wrote " + ", ".join(stale))
    else:
        print("mksteps: up to date")
    print("  step1  : %d compile units + 2 libraries" % unit_count)
    print("  step2a : 1 link + shaders")
    return 0


if __name__ == "__main__":
    sys.exit(main())

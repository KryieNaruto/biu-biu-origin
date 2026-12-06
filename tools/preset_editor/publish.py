"""一键发布：只提交数据文件，再调 ``tools/publish_and_build.sh``（push → Windows 拉取 → 编译）。

编辑器只负责「预设数据」，所以发布前必须证明工作区里除了数据文件没有别的改动——
否则 ``git add`` 会把代码 / 文档一起卷进提交，Windows 侧拉到的就不是纯数据变更。
"""
from __future__ import annotations

import os
import subprocess
import sys
import time
from pathlib import Path
from types import SimpleNamespace

#: 三个允许随数据一起发布的 config 文件（其余 config 一律拒绝）。
ALLOWED_CONFIGS = {
    "config/dungeon_generation.json",
    "config/tile_catalog.json",
    "config/system_presets.json",
}

_PUBLISH_SCRIPT = "tools/publish_and_build.sh"


def is_allowed_data_path(path: str) -> bool:
    normalized = path.replace("\\", "/")
    if normalized in ALLOWED_CONFIGS:
        return True
    return normalized.startswith("data/excel/") and normalized.endswith(".xlsx")


def parse_porcelain_z(raw: bytes) -> list[str]:
    """解析 ``git status --porcelain -z``；rename/copy 的额外原路径字段被消费掉。

    ``-z`` 下 rename 条目是 ``XY NEW\\0OLD\\0``（与普通格式的 ``OLD -> NEW`` 顺序相反），
    所以 X/Y 为 R/C 时必须跳过紧跟的第二个字段，只返回新路径。
    """
    parts = raw.split(b"\0")
    paths = set()
    index = 0
    while index < len(parts):
        entry = parts[index]
        index += 1
        if not entry:
            continue
        text = entry.decode("utf-8", "surrogateescape")
        if len(text) < 4:
            continue
        status = text[:2]
        paths.add(text[3:])
        if status[0] in "RC" or status[1] in "RC":
            index += 1  # 跳过原路径字段
    return sorted(paths)


def collect_changes(repo_root: Path, runner=subprocess.run) -> tuple[list[str], list[str]]:
    """返回 ``(data_paths, other_paths)``；other 含代码、文档、未跟踪文件。"""
    completed = runner(
        ["git", "status", "--porcelain", "-z"],
        cwd=str(repo_root),
        capture_output=True,
    )
    if completed.returncode != 0:
        stderr = completed.stderr or b""
        if isinstance(stderr, bytes):
            stderr = stderr.decode("utf-8", "replace")
        raise RuntimeError(stderr.strip() or "git status 失败")
    raw = completed.stdout or b""
    if isinstance(raw, str):
        raw = raw.encode("utf-8", "surrogateescape")
    data_paths = []
    other_paths = []
    for path in parse_porcelain_z(raw):
        if is_allowed_data_path(path):
            data_paths.append(path)
        else:
            other_paths.append(path)
    return data_paths, other_paths


def stage_name(returncode: int) -> str:
    """``publish_and_build.sh`` 的退出码 → 阶段名。"""
    if returncode == 0:
        return "ok"
    return {1: "precheck", 2: "push", 3: "windows-pull", 4: "build", 5: "data"}.get(
        returncode, "publish"
    )


def _git(runner, args, repo_root):
    completed = runner(args, cwd=str(repo_root), capture_output=True, text=True)
    output = (completed.stdout or "") + (completed.stderr or "")
    return completed.returncode, output


def _git_line(runner, args, repo_root):
    completed = runner(args, cwd=str(repo_root), capture_output=True, text=True)
    if completed.returncode != 0:
        raise RuntimeError((completed.stderr or "").strip() or "git 命令失败")
    return (completed.stdout or "").strip()


def publish(
    repo_root: Path,
    python_executable: str | None = None,
    dry_run: bool = False,
    runner=subprocess.run,
    timeout: int = 900,
) -> dict:
    """提交数据改动并发布；任何失败都返回 dict，不向 HTTP 层抛异常。"""
    repo_root = Path(repo_root)
    if os.name != "posix":
        return {
            "ok": False,
            "stage": "platform",
            "error": "同步远端仅支持 WSL/Linux 启动（publish_and_build.sh 依赖 /mnt/e 与 /mnt/c）。",
        }

    try:
        branch = _git_line(runner, ["git", "rev-parse", "--abbrev-ref", "HEAD"], repo_root)
    except (OSError, RuntimeError) as exc:
        return {"ok": False, "stage": "precheck", "error": "读取当前分支失败：%s" % exc}
    if branch != "main":
        return {
            "ok": False,
            "stage": "precheck",
            "error": "当前分支为 '%s'，同步远端必须在 main 上执行。" % branch,
        }

    try:
        data_paths, other_paths = collect_changes(repo_root, runner=runner)
    except (OSError, RuntimeError) as exc:
        return {"ok": False, "stage": "precheck", "error": "读取工作区状态失败：%s" % exc}
    if other_paths:
        preview = "、".join(other_paths[:5])
        return {
            "ok": False,
            "stage": "precheck",
            "error": "工作区还有非数据改动：%s。请先提交或处理后再同步。" % preview,
            "other": other_paths,
        }

    if dry_run:
        return {
            "ok": True,
            "dryRun": True,
            "files": data_paths,
            "command": _PUBLISH_SCRIPT,
        }

    commit = None
    if data_paths:
        rc, output = _git(runner, ["git", "add", "--"] + data_paths, repo_root)
        if rc != 0:
            return {"ok": False, "stage": "commit", "output": output}
        stamp = time.strftime("%Y-%m-%d %H:%M")
        message = "preset-editor: 同步预设数据 %s" % stamp
        rc, output = _git(runner, ["git", "commit", "-m", message], repo_root)
        if rc != 0:
            return {"ok": False, "stage": "commit", "output": output}
        try:
            commit = _git_line(runner, ["git", "rev-parse", "--short", "HEAD"], repo_root)
        except (OSError, RuntimeError) as exc:
            return {"ok": False, "stage": "commit", "error": "读取提交号失败：%s" % exc}

    env = dict(os.environ)
    env["PYTHON"] = python_executable or sys.executable
    env["REPO_ROOT"] = str(repo_root)
    try:
        completed = runner(
            ["bash", _PUBLISH_SCRIPT],
            cwd=str(repo_root),
            env=env,
            capture_output=True,
            text=True,
            timeout=timeout,
        )
    except subprocess.TimeoutExpired:
        return {"ok": False, "stage": "timeout", "error": "发布超时（>%d 秒）。" % timeout}
    except OSError as exc:
        return {"ok": False, "stage": "publish", "error": str(exc)}

    rc = completed.returncode
    output = ((completed.stdout or "") + (completed.stderr or ""))[-8000:]
    result = {
        "ok": rc == 0,
        "stage": stage_name(rc),
        "returncode": rc,
        "output": output,
    }
    if commit:
        result["commit"] = commit
    return result


def _fake_runner(branch: str, status: bytes, calls: list):
    def runner(args, **kwargs):
        calls.append(list(args))
        if args[1] == "rev-parse":
            return SimpleNamespace(returncode=0, stdout=branch + "\n", stderr="")
        if args[1] == "status":
            return SimpleNamespace(returncode=0, stdout=status, stderr=b"")
        return SimpleNamespace(returncode=0, stdout="", stderr="")

    return runner


def publish_selftest() -> int:
    """纯函数 + fake runner 自检，不跑 git / 网络 / 发布脚本。"""
    try:
        raw = (
            b" M data/excel/combat.xlsx\0"
            b"?? data/excel/new.xlsx\0"
            b"R  config/system_presets.json\0config/system_presets.old.json\0"
            b" M scripts/Foo.cs\0"
        )
        parsed = parse_porcelain_z(raw)
        expected = sorted({
            "data/excel/combat.xlsx",
            "data/excel/new.xlsx",
            "config/system_presets.json",
            "scripts/Foo.cs",
        })
        assert parsed == expected, parsed

        assert is_allowed_data_path("data/excel/combat.xlsx")
        assert is_allowed_data_path("config/dungeon_generation.json")
        assert is_allowed_data_path("config/tile_catalog.json")
        assert not is_allowed_data_path("data/excel/combat.txt")
        assert not is_allowed_data_path("scripts/Foo.cs")

        assert stage_name(0) == "ok"
        assert stage_name(1) == "precheck"
        assert stage_name(2) == "push"
        assert stage_name(3) == "windows-pull"
        assert stage_name(4) == "build"
        assert stage_name(5) == "data"
        assert stage_name(9) == "publish"

        # dry_run：只有数据改动 → 返回 files，且绝不调用发布脚本。
        calls = []
        runner = _fake_runner("main", b" M data/excel/combat.xlsx\0", calls)
        result = publish(Path("/tmp/fake-repo"), dry_run=True, runner=runner)
        assert result.get("ok") is True and result.get("dryRun") is True, result
        assert result.get("files") == ["data/excel/combat.xlsx"], result
        assert all(call[0] != "bash" for call in calls), calls

        # 非数据改动 → precheck 拒绝，runner 同样不跑发布脚本。
        calls = []
        runner = _fake_runner("main", b" M scripts/Foo.cs\0", calls)
        result = publish(Path("/tmp/fake-repo"), dry_run=True, runner=runner)
        assert result.get("ok") is False, result
        assert result.get("stage") == "precheck", result
        assert result.get("other") == ["scripts/Foo.cs"], result
        assert all(call[0] != "bash" for call in calls), calls

        # 非 main 分支 → precheck 拒绝。
        calls = []
        runner = _fake_runner("session/x", b"", calls)
        result = publish(Path("/tmp/fake-repo"), dry_run=True, runner=runner)
        assert result.get("ok") is False and result.get("stage") == "precheck", result
    except Exception as exc:  # noqa: BLE001 - 自检把所有异常折成一行动报告
        print("publish=FAIL: %s" % exc)
        return 1
    print("publish=ok")
    return 0


if __name__ == "__main__":
    sys.exit(publish_selftest())
#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""运行前模型资产门禁：检查角色引用的外观包是否真的有 glb。

判据（与 docs/architecture/ARCHITECTURE.md §54.7.1 对齐）：
  - data/generated/combat.json 的 ArtPacks 表提供 Id / ModelPath；
  - data/generated/characters.json 的 Actors 表提供 VisualPack 引用；
  - ModelPath 为空 / null → 跳过（vp_none 的「有意无模型」语义）；
  - 模型文件缺失且包被任何角色引用 → ERROR（运行期会静默回退三棱柱/箭头）；
  - 模型文件缺失但未被角色引用（武器/子弹等，箭头回落属既定设计）→ WARNING；
  - Actors.VisualPack 引用了 ArtPacks 中不存在的包 Id → ERROR（角色外观引用悬空）；
  - 生成物缺失或 JSON 损坏 → 环境错误，提示先运行数据管线；
  - 有角色引用却一条 ModelPath 都没检查到 → 环境错误（生成物结构漂移，防止假通过）。

退出码：0 通过（可带 WARNING）；1 存在 ERROR；2 环境/输入错误。

用法：
  python3 tools/check_runtime_assets.py [--root <repo>] [--self-test]
"""

from __future__ import annotations

import argparse
import io
import json
import sys
import tempfile
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
COMBAT_JSON = "data/generated/combat.json"
CHARACTERS_JSON = "data/generated/characters.json"
ART_SHEET = "ArtPacks"
ACTOR_SHEET = "Actors"
REGEN_HINT = "python3 tools/data_pipeline/gen_content_json.py"


class AssetCheckError(Exception):
    """输入/生成物层面的环境错误（对应退出码 2）。"""


def _load_rows(root: Path, rel_path: str, sheet: str):
    """读取生成物某张表的 rows；缺失/坏 JSON/结构不符一律抛 AssetCheckError。"""
    path = root / rel_path
    if not path.is_file():
        raise AssetCheckError(
            f"生成物缺失: {path}\n"
            f"        先运行 {REGEN_HINT} 生成 {rel_path}，再执行资产门禁。"
        )
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as exc:
        raise AssetCheckError(f"无法读取生成物 {path}: {exc}") from exc
    try:
        rows = data["sheets"][sheet]["rows"]
    except (KeyError, TypeError) as exc:
        raise AssetCheckError(
            f"生成物 {path} 缺少 sheets.{sheet}.rows —— 结构与门禁约定不一致（{exc}）。"
        ) from exc
    if not isinstance(rows, list):
        raise AssetCheckError(f"生成物 {path} 的 sheets.{sheet}.rows 不是数组。")
    return rows


def _resolve_model_path(root: Path, model: str) -> Path:
    """把 res:// 前缀映射到仓库根；其余按相对路径处理。"""
    rel = model[len("res://"):] if model.startswith("res://") else model
    return root / rel


def _print_entry(out, level: str, pack_id: str, model: str, target: Path,
                 reason: str, suggestion: str) -> None:
    print(f"[{level}] 外观包 {pack_id} 的模型缺失", file=out)
    print(f"        数据写: {model}", file=out)
    print(f"        磁盘:   {target}", file=out)
    print(f"        原因:   {reason}", file=out)
    print(f"        建议:   {suggestion}", file=out)


def run_check(root: Path, out=sys.stdout) -> int:
    """执行门禁；返回 0/1/2。所有输出写入 out，便于自检捕获。"""
    try:
        art_rows = _load_rows(root, COMBAT_JSON, ART_SHEET)
        actor_rows = _load_rows(root, CHARACTERS_JSON, ACTOR_SHEET)
    except AssetCheckError as exc:
        print(f"[资产门禁] 环境错误: {exc}", file=out)
        return 2

    actor_refs = set()
    for row in actor_rows:
        if not isinstance(row, dict):
            continue
        pack = row.get("VisualPack")
        if pack is None:
            continue
        pack = str(pack).strip()
        if pack:
            actor_refs.add(pack)

    art_pack_ids = set()
    errors = []
    warnings = []
    checked = 0
    for row in art_rows:
        if not isinstance(row, dict):
            continue
        pack_id = str(row.get("Id") or "").strip()
        if pack_id:
            art_pack_ids.add(pack_id)
        model = row.get("ModelPath")
        if model is None:
            continue
        model = str(model).strip()
        if not model:
            # vp_none 语义：显式声明「永远不要模型」，不是缺资产。
            continue
        checked += 1
        target = _resolve_model_path(root, model)
        if target.is_file():
            continue
        entry = (pack_id or "(空 Id)", model, target)
        if pack_id in actor_refs:
            errors.append(entry)
        else:
            warnings.append(entry)

    # 角色引用悬空：Actors.VisualPack 指向 ArtPacks 里根本不存在的包 Id。
    missing_refs = sorted(actor_refs - art_pack_ids)

    print(f"[资产门禁] 角色外观包 {len(actor_refs)} 个；检查 {checked} 条模型路径。", file=out)

    for pack_id in missing_refs:
        print(f"[ERROR] Actors.VisualPack 引用了不存在的外观包 {pack_id}", file=out)
        print("        原因:   combat.json 的 ArtPacks 没有该 Id，角色外观引用悬空", file=out)
        print("        建议:   在 combat.xlsx 的 ArtPacks 补齐该行，或改 Actors.VisualPack 指向已存在的包", file=out)

    for pack_id, model, target in errors:
        _print_entry(
            out, "ERROR", pack_id, model, target,
            "被 Actors.VisualPack 引用；运行期会静默回退三棱柱/箭头",
            "从 素材/ 同步后运行 tools/art/normalize_models.py，或补齐 assets/models/ 下文件",
        )
    for pack_id, model, target in warnings:
        _print_entry(
            out, "WARNING", pack_id, model, target,
            "未被角色引用（武器/子弹等），箭头回落属既定设计",
            "若该包将用于角色，请补齐 assets/models/ 下文件；否则可忽略",
        )

    if missing_refs or errors:
        print(
            f"[资产门禁] 未通过：{len(missing_refs) + len(errors)} 个 ERROR，"
            f"{len(warnings)} 个 WARNING；请先修正数据/补齐模型资产。",
            file=out,
        )
        return 1

    # 假通过防护：有角色引用，却一条 ModelPath 都没检查到，说明生成物结构漂移
    # （ModelPath 列名变了 / 行不是对象），此处的「通过」不可信。
    if actor_refs and checked == 0:
        print(
            f"[资产门禁] 环境错误: 有 {len(actor_refs)} 个角色外观包引用，但 ArtPacks 中"
            "没有任何可检查的 ModelPath —— 生成物结构异常（ModelPath 列名漂移或行结构不符）。",
            file=out,
        )
        print(f"        请先运行 {REGEN_HINT} 重新生成 combat.json 后重试。", file=out)
        return 2

    if warnings:
        print(f"[资产门禁] 通过（{len(warnings)} 个 WARNING 不阻断启动）。", file=out)
    else:
        print("[资产门禁] 通过：所有被引用的模型路径均存在。", file=out)
    return 0


def _write_rows(root: Path, art_rows, actor_rows) -> None:
    """按给定行写最小生成物，供自检构造各种正常/异常形状。"""
    gen = root / "data" / "generated"
    gen.mkdir(parents=True, exist_ok=True)
    (gen / "combat.json").write_text(
        json.dumps({"sheets": {ART_SHEET: {"rows": art_rows}}}, ensure_ascii=False),
        encoding="utf-8",
    )
    (gen / "characters.json").write_text(
        json.dumps({"sheets": {ACTOR_SHEET: {"rows": actor_rows}}}, ensure_ascii=False),
        encoding="utf-8",
    )


def _write_fixture(root: Path, actor_pack: str, weapon_pack: str, actor_id: str) -> None:
    """在临时目录造一份最小生成物：一个角色包 + 一个非角色包。"""
    _write_rows(
        root,
        art_rows=[
            {"Id": actor_pack, "ModelPath": "res://assets/models/hero.glb"},
            {"Id": weapon_pack, "ModelPath": "res://assets/models/weapon.glb"},
        ],
        actor_rows=[{"Id": actor_id, "VisualPack": actor_pack}],
    )


def _touch(root: Path, rel: str) -> None:
    path = root / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(b"glTF")


def _capture(root: Path):
    buf = io.StringIO()
    code = run_check(root, out=buf)
    return code, buf.getvalue()


def run_self_test() -> int:
    failures = []

    def check(name: str, cond: bool) -> None:
        print(f"[self-test] {name}: {'ok' if cond else 'FAIL'}")
        if not cond:
            failures.append(name)

    with tempfile.TemporaryDirectory(prefix="asset-check-") as td:
        root = Path(td)
        _write_fixture(root, "hero_pack", "weapon_pack", "first_hero")

        # 夹具 1：角色包缺模型 → ERROR → exit 1
        code, out = _capture(root)
        check(
            "夹具1 角色缺模型 → exit 1 + ERROR",
            code == 1 and "[ERROR]" in out and "hero_pack" in out,
        )

        # 夹具 2：角色包存在、只有武器包缺 → WARNING → exit 0
        _touch(root, "assets/models/hero.glb")
        code, out = _capture(root)
        check(
            "夹具2 仅非角色缺模型 → exit 0 + WARNING",
            code == 0
            and "[WARNING]" in out
            and "weapon_pack" in out
            and "[ERROR]" not in out,
        )

        # 夹具 3：全部存在 → exit 0
        _touch(root, "assets/models/weapon.glb")
        code, out = _capture(root)
        check(
            "夹具3 全部存在 → exit 0",
            code == 0 and "[WARNING]" not in out and "[ERROR]" not in out,
        )

        # 夹具 4：生成物缺失 → exit 2（干净检出常见，不能误报缺模型）
        (root / "data" / "generated" / "characters.json").unlink()
        code, out = _capture(root)
        check(
            "夹具4 生成物缺失 → exit 2 + 重新生成提示",
            code == 2 and "gen_content_json.py" in out,
        )

    # 夹具 5：角色引用 ArtPacks 中不存在的包 → ERROR → exit 1
    with tempfile.TemporaryDirectory(prefix="asset-check-") as td:
        root = Path(td)
        _write_rows(
            root,
            art_rows=[
                {"Id": "weapon_pack", "ModelPath": "res://assets/models/weapon.glb"},
            ],
            actor_rows=[{"Id": "first_hero", "VisualPack": "ghost_pack"}],
        )
        _touch(root, "assets/models/weapon.glb")
        code, out = _capture(root)
        check(
            "夹具5 角色引用不存在的包 → exit 1 + 点名缺失包 id",
            code == 1 and "[ERROR]" in out and "ghost_pack" in out,
        )

    # 夹具 6：ModelPath 列名漂移导致 checked==0 → exit 2（防止假通过）
    with tempfile.TemporaryDirectory(prefix="asset-check-") as td:
        root = Path(td)
        _write_rows(
            root,
            art_rows=[
                {"Id": "hero_pack", "Model": "res://assets/models/hero.glb"},
            ],
            actor_rows=[{"Id": "first_hero", "VisualPack": "hero_pack"}],
        )
        code, out = _capture(root)
        check(
            "夹具6 结构漂移 checked==0 → exit 2 + 重新生成提示",
            code == 2 and "gen_content_json.py" in out and "[ERROR]" not in out,
        )

    # 夹具 7：同一模型被角色与非角色共用 → 分级正确（ERROR + WARNING）→ exit 1
    with tempfile.TemporaryDirectory(prefix="asset-check-") as td:
        root = Path(td)
        shared = "res://assets/models/shared.glb"
        _write_rows(
            root,
            art_rows=[
                {"Id": "hero_pack", "ModelPath": shared},
                {"Id": "weapon_pack", "ModelPath": shared},
            ],
            actor_rows=[{"Id": "first_hero", "VisualPack": "hero_pack"}],
        )
        code, out = _capture(root)
        check(
            "夹具7 共用缺失模型 → ERROR(角色)+WARNING(非角色) exit 1",
            code == 1
            and "[ERROR]" in out
            and "hero_pack" in out
            and "[WARNING]" in out
            and "weapon_pack" in out,
        )

    if failures:
        print(f"[self-test] 失败 {len(failures)} 项: {', '.join(failures)}")
        return 1
    print("[self-test] 全部通过")
    return 0


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="运行前模型资产门禁")
    parser.add_argument(
        "--root", default=None, help="仓库根目录（默认脚本上级目录）"
    )
    parser.add_argument(
        "--self-test", action="store_true", help="用临时夹具验证门禁判定逻辑"
    )
    args = parser.parse_args(argv)

    if args.self_test:
        return run_self_test()

    root = Path(args.root).resolve() if args.root else REPO_ROOT
    return run_check(root)


if __name__ == "__main__":
    sys.exit(main())
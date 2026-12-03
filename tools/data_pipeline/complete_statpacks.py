"""把 characters.xlsx/StatPacks 补齐为「StatId 全集的固定面」。

★ T195 备注：数值包的**按域必填集**（Vitals / Move / Combat / Weapon / Projectile /
Ai / Hurt / Resist / Dash）唯一声明点是 ``validate_content_xlsx.py`` 的
``STAT_DOMAINS`` / ``REQUIRED_DOMAINS``。本脚本仍按**全集**补默认值 ——
全集是任何域必填集的超集，补出来的包必然满足校验；若将来要按域精简，只改校验器，
不要在这里再造一份域表（两份手写清单一定会漂移）。

背景（T129）：角色/怪物的数值包从此是**通用固定项** —— 每个 (PackId, Layer)
都必须包含 scripts/core/StatId.cs 里的全部属性，缺的按约定补默认值。
这样「没配」不再是一个隐式状态：任何属性在任何包里都有明确的取值。

用法（用 DSH 自带 python，系统 python 没有 openpyxl）:
    python tools\\data_pipeline\\complete_statpacks.py             # 补齐并保存
    python tools\\data_pipeline\\complete_statpacks.py --dry-run   # 只报告缺多少
    python tools\\data_pipeline\\complete_statpacks.py --verify    # 只读校验，不完整 exit 1

缺省值约定:
    · 属性名以 ``Mul`` 结尾 → 1.0（倍率型的中性值）
    · 其余属性 → 0           （加算型的中性值）

为什么是 append 而不是插入:
    编辑器（tools/preset_editor）按**物理行号**定位已有行。在中间插入会把后面所有行
    整体下移一行，编辑器/人手里的行号全部错位。追加到表尾则既有行号保持不变，
    且新行连续、容易 diff。

为什么 Mul 默认 1.0:
    运行期 `StatPackageRepository.Compose` 对未配置属性返回 0。对加算属性来说 0 是
    中性值（与现状等价）；但对倍率属性来说 0 会把结果恒乘成 0 —— 补 1.0 才是「无加成」。
    所以补齐 Mul 不是改变语义，而是修正一个本来就会让倍率恒为零的缺省。
"""
from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

from openpyxl import load_workbook

PROJECT_ROOT = Path(__file__).resolve().parents[2]
XLSX_PATH = PROJECT_ROOT / "data" / "excel" / "characters.xlsx"
STAT_ID_CS = PROJECT_ROOT / "scripts" / "core" / "StatId.cs"

SHEET = "StatPacks"
FIRST_DATA_ROW = 6          # 前 4 行表头 + 第 5 行 `#data`
REQUIRED_COLUMNS = ("PackId", "Layer", "StatId", "Value")

# 与 validate_content_xlsx.py 的解析规则保持一致：只认「名字 = 字面量」成员。
_ENUM_RE = re.compile(r"public\s+enum\s+StatId\s*:\s*ushort\s*\{(.*?)\n\}", re.DOTALL)
_MEMBER_RE = re.compile(r"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)\s*,?\s*$", re.MULTILINE)


def load_stat_names() -> "list[str]":
    """从 StatId.cs 解析**正整数**成员，按数值升序返回名字列表。"""
    if not STAT_ID_CS.is_file():
        raise SystemExit(f"FATAL: 找不到 StatId 真源 {STAT_ID_CS}")
    body = STAT_ID_CS.read_text(encoding="utf-8-sig")
    match = _ENUM_RE.search(body)
    if match is None:
        raise SystemExit(
            f"FATAL: 在 {STAT_ID_CS} 里没找到 `public enum StatId : ushort {{ ... }}`。\n"
            "       若枚举声明形状变了，请同步更新 _ENUM_RE / _MEMBER_RE。")

    values: "dict[str, int]" = {}
    for name, raw in _MEMBER_RE.findall(match.group(1)):
        value = int(raw)
        if name == "None" or name.startswith("Reserved") or value <= 0:
            # 哨兵 / 号段占位（Reserved900 只是占位，不是可配置属性）/ 非正整数成员
            # （号段常量不在枚举体里，也不会被匹配）
            continue
        values[name] = value
    if not values:
        raise SystemExit(
            f"FATAL: 从 {STAT_ID_CS} 解析出的 StatId 成员为空 —— 解析规则与源码形状不匹配。")
    return [name for name, _ in sorted(values.items(), key=lambda kv: kv[1])]


def is_multiplier(stat_name: str) -> bool:
    """与 validate_content_xlsx.py 的倍率判定**完全同形**，两边不许各自演化。

    `CritMultiplier` / `WeaponCritMultiplier` 虽不以 `Mul` 结尾，但语义是倍率：
    写成 0 会把暴击伤害恒乘成 0。判定只要一边改成只看 `endswith("Mul")`、另一边
    还留着 `in "CritMultiplier"`，迁移出来的默认值就会与校验器互相打架（实测 17 条假错）。
    """
    return stat_name.endswith("Mul") or "CritMultiplier" in stat_name


def default_value(layer: str, stat_name: str):
    """按层取缺省值。

    Base 层是**绝对值**：倍率属性（见 is_multiplier）的中性值是 1.0，其余是 0。
    非 Base 层（Growth / Equipment / Buff / Temporary）是**差量层**，运行期按层相加：
    给倍率属性补 1.0 会叠成 2×（Base 的 1.0 + 差量的 1.0），所以差量层一律补 0（无加成）。
    """
    if layer == "Base" and is_multiplier(stat_name):
        return 1.0
    return 0


def _is_zero(v) -> bool:
    try:
        return float(v) == 0.0
    except (TypeError, ValueError):
        return False


def find_base_multiplier_zeros(ws, cols: "dict[str, int]"):
    """列出「Base 层 + 倍率属性 + Value 为 0」的行（幂等收敛修复的目标）。

    返回 ``[(行号, PackId, Layer, StatId)]``。空 Value / 非数值不算 0 ——
    那些行由 validate_content_xlsx.py 报「必填」，迁移脚本不替它猜。
    """
    hits = []
    for row in range(FIRST_DATA_ROW, (ws.max_row or 0) + 1):
        pack = _text(ws.cell(row=row, column=cols["PackId"]).value)
        if not pack or pack.startswith("#"):
            continue
        if _text(ws.cell(row=row, column=cols["Layer"]).value) != "Base":
            continue
        stat = _text(ws.cell(row=row, column=cols["StatId"]).value)
        if not stat or not is_multiplier(stat):
            continue
        if _is_zero(ws.cell(row=row, column=cols["Value"]).value):
            hits.append((row, pack, "Base", stat))
    return hits


def _text(v) -> str:
    return "" if v is None else str(v).strip()


def _column_map(ws) -> "dict[str, int]":
    """第 1 行字段名 → 列号（1-based）。按表头取列，不硬编码列顺序。"""
    headers = {}
    for c in range(1, (ws.max_column or 0) + 1):
        name = _text(ws.cell(row=1, column=c).value)
        if name:
            headers[name] = c
    missing = [name for name in REQUIRED_COLUMNS if name not in headers]
    if missing:
        raise SystemExit(
            f"FATAL: {XLSX_PATH.name}/{SHEET} 第 1 行缺少列 {missing}；"
            f"实际表头 {sorted(headers)}")
    return headers


def collect_groups(ws, cols: "dict[str, int]"):
    """读全部数据行，返回 ({(PackId, Layer): {StatId}}, {(PackId, Layer): 首次行号})。

    行范围按约定的物理布局：第 6 行起是数据；空行与 `#` 注释行跳过。
    """
    groups: "dict[tuple[str, str], set[str]]" = {}
    first_row: "dict[tuple[str, str], int]" = {}
    for row in range(FIRST_DATA_ROW, (ws.max_row or 0) + 1):
        pack = _text(ws.cell(row=row, column=cols["PackId"]).value)
        if not pack or pack.startswith("#"):
            continue
        layer = _text(ws.cell(row=row, column=cols["Layer"]).value)
        if not layer:
            # 必填缺失由 validate_content_xlsx.py 报；这里不分组，免得凭空造出一个错误包。
            continue
        key = (pack, layer)
        first_row.setdefault(key, row)
        groups.setdefault(key, set())
        stat = _text(ws.cell(row=row, column=cols["StatId"]).value)
        if stat:
            groups[key].add(stat)
    return groups, first_row


def missing_stats(present: "set[str]", all_stats: "list[str]") -> "list[str]":
    return [name for name in all_stats if name not in present]


def main(argv: "list[str]") -> int:
    parser = argparse.ArgumentParser(description="补齐 characters.xlsx/StatPacks 的固定面")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--dry-run", action="store_true", help="只打印缺项数量，不写盘")
    mode.add_argument("--verify", action="store_true", help="只读校验，不完整则 exit 1")
    args = parser.parse_args(argv)

    if not XLSX_PATH.is_file():
        print(f"[错误] 找不到 {XLSX_PATH}", file=sys.stderr)
        return 1

    all_stats = load_stat_names()
    wb = load_workbook(XLSX_PATH)          # 不用 read_only：需要写盘
    if SHEET not in wb.sheetnames:
        print(f"[错误] {XLSX_PATH.name} 缺少 Sheet「{SHEET}」", file=sys.stderr)
        return 1
    ws = wb[SHEET]
    cols = _column_map(ws)
    groups, _first_row = collect_groups(ws, cols)

    # ── --verify：只读，任一包不完整或 Base 倍率为 0 即失败 ──
    if args.verify:
        zero_hits = find_base_multiplier_zeros(ws, cols)
        for row, pack, layer, stat in zero_hits:
            print(f"[非法] {pack}/{layer}: {stat}=0（Base 层倍率属性应为 1.0，第 {row} 行）")
        incomplete = 0
        for (pack, layer) in sorted(groups):
            miss = missing_stats(groups[(pack, layer)], all_stats)
            if not miss:
                continue
            incomplete += 1
            sample = "、".join(miss[:5])
            more = "" if len(miss) <= 5 else f" …（共 {len(miss)} 项）"
            print(f"[缺失] {pack}/{layer}: 缺 {len(miss)} 项：{sample}{more}")
        if incomplete or zero_hits:
            print(f"statpack-surface=incomplete packs={incomplete} "
                  f"zero_multipliers={len(zero_hits)}")
            return 1
        print("statpack-surface=ok")
        return 0

    # ── --dry-run：只报告 ──
    if args.dry_run:
        zero_count = len(find_base_multiplier_zeros(ws, cols))
        total = 0
        for (pack, layer) in sorted(groups):
            miss = missing_stats(groups[(pack, layer)], all_stats)
            total += len(miss)
            print(f"{pack}/{layer}: 缺 {len(miss)} 项")
        print(f"总计：{len(groups)} 个包，待补 {total} 行")
        print(f"将修复 Base 层倍率为 0 的行：{zero_count} 行")
        return 0

    # ── 收敛修复（幂等）：Base 层倍率属性的 0 → 1.0 ──
    #   第一次迁移若用旧的「只看 endswith(Mul)」判定，CritMultiplier 类会被补成 0；
    #   这里把它们改回 1.0。第二次运行 0 行可修，repaired=0。
    zero_hits = find_base_multiplier_zeros(ws, cols)
    for row, _pack, _layer, _stat in zero_hits:
        ws.cell(row=row, column=cols["Value"], value=1.0)
    repaired = len(zero_hits)

    # ── 默认：追加写入（绝不插入中间行、绝不改既有单元格）──
    next_row = (ws.max_row or 0) + 1
    appended = 0
    for (pack, layer) in sorted(groups):
        for stat in missing_stats(groups[(pack, layer)], all_stats):
            ws.cell(row=next_row, column=cols["PackId"], value=pack)
            ws.cell(row=next_row, column=cols["Layer"], value=layer)
            ws.cell(row=next_row, column=cols["StatId"], value=stat)
            ws.cell(row=next_row, column=cols["Value"], value=default_value(layer, stat))
            next_row += 1
            appended += 1

    if appended or repaired:
        wb.save(XLSX_PATH)
    print(f"packed={len(groups)} packs, appended={appended} rows, repaired={repaired}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
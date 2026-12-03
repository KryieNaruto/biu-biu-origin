"""图鉴原型生成器：把 combat.xlsx + characters.xlsx 渲染成一张可浏览的 HTML 图鉴。

两个用途
--------
1. **快速数值预览** —— 策划改完表，跑一次就能看到全部数字，不用开引擎。
2. **真正图鉴的原型** —— 未来的游戏内图鉴要显示哪些字段、按什么分组，
   先在这里把信息层级定下来，再搬进 UI。

T197 起 `Objects` 表已删除：武器 / 子弹 / 特效各自是 typed 表，
显示名走各自的 `DisplayKey`，外观走 `ArtPack`（指向 combat.xlsx/ArtPacks.Id）。

用法
----
    python tools/data_pipeline/gen_codex.py [--out docs/codex/index.html]
"""
from __future__ import annotations

import argparse
import html
import sys
from pathlib import Path

from openpyxl import load_workbook

ROOT = Path(__file__).resolve().parents[2]
EXCEL = ROOT / "data" / "excel"
DEFAULT_OUT = ROOT / "docs" / "codex" / "index.html"

FIRST_DATA_ROW = 6



# ─────────────────────────────────────────────────────────────── 本地化

class L10n:
    """中文名查询。真源是 data/excel/l10n.xlsx（规则4：文案也走 Excel）。

    `DisplayKey` 列明文规定「不写中文」，所以中文名集中在一张表里，
    **图鉴和将来的游戏 UI 读同一份** —— 不会出现"图鉴叫飞弹、游戏里叫炮弹"。

    查不到时**原样返回 key** 并在生成时打一条警告，绝不静默变成空白
    （图鉴上出现一个英文 key 是最好的缺名提示）。
    """

    def __init__(self, path: Path) -> None:
        self.map: "dict[str, str]" = {}
        self.missing: "set[str]" = set()
        if not path.exists():
            print(f"[warn] 找不到 {path}；图鉴将显示英文 key", file=sys.stderr)
            return
        _, rows = read_rows(load_workbook(path)["L10n"])
        for r in rows:
            k, zh = r.get("Key"), r.get("Zh")
            if k and zh:
                self.map[str(k).strip()] = str(zh).strip()

    def __call__(self, key: object) -> str:
        """查中文名；查不到返回原 key 并记账。"""
        if key is None or key == "":
            return "—"
        k = str(key).strip()
        zh = self.map.get(k)
        if zh is None:
            self.missing.add(k)
            return k
        return zh

    def tag(self, name: str) -> str:
        """标签名：表里存的是 `tag.xxx`，调用方传进来的是去前缀的 `xxx`。"""
        return self("tag." + name)


# ─────────────────────────────────────────────────────────────── 读表

def read_rows(ws) -> "tuple[dict[str, int], list[dict[str, object]]]":
    """四行表头 + `#data` 标记行 + 从第 6 行开始的数据。"""
    hdr = {}
    for c in range(1, ws.max_column + 1):
        v = ws.cell(row=1, column=c).value
        if v:
            hdr[str(v)] = c
    rows = []
    for r in range(FIRST_DATA_ROW, ws.max_row + 1):
        vals = {name: ws.cell(row=r, column=col).value for name, col in hdr.items()}
        if any(v not in (None, "") for v in vals.values()):
            rows.append(vals)
    return hdr, rows


def num(v) -> str:
    """数值单元格 → 展示串；None/空 → '—'。"""
    if v is None or v == "":
        return "—"
    if isinstance(v, float):
        return f"{v:g}"
    return html.escape(str(v))


def build_loadouts(skill_rows: "list[dict[str, object]]") -> "dict[str, str]":
    """LoadoutId → 左键槽的 WeaponId。图鉴要在人物卡片上显示"这人用什么枪"。"""
    out: "dict[str, str]" = {}
    for r in skill_rows:
        if str(r.get("Slot")) == "PrimaryAttack" and r.get("WeaponId"):
            out[str(r.get("LoadoutId"))] = str(r.get("WeaponId"))
    return out


# ─────────────────────────────────────────────────────────────── 渲染小组件

def chip(text: str, color: str | None = None, tag: str | None = None) -> str:
    style = f' style="--c:{color}"' if color else ""
    extra = f' data-tag="{html.escape(tag)}"' if tag else ""
    return f'<span class="chip"{style}{extra}>{html.escape(text)}</span>'


def stat(label: str, value) -> str:
    return (f'<div class="stat"><span class="k">{html.escape(label)}</span>'
            f'<span class="v">{num(value)}</span></div>')


def card(title: str, title_en: str, subtitle: str, chips: str,
         stats: "list[tuple[str, object]]", note: str = "",
         accent: str | None = None) -> str:
    """一张图鉴卡。`title` 中文名（大字号），`title_en` 英文 id（小字，便于对表）。

    `accent` 决定卡片左侧色条：有稀有度用稀有度色，否则用元素色，再否则不染色。
    """
    body = "".join(stat(k, v) for k, v in stats)
    note_html = f'<p class="note">{html.escape(note)}</p>' if note else ""
    search = html.escape(f"{title} {title_en} {subtitle}".lower())
    style = f' style="--c:{accent}"' if accent else ""
    return f'''<article class="card" data-search="{search}" data-chips="{html.escape(chips)}"{style}>
  <header><h3>{html.escape(title)}</h3><code class="id">{html.escape(title_en)}</code></header>
  <div class="sub">{html.escape(subtitle)}</div>
  <div class="chips">{chips}</div>
  <div class="stats">{body}</div>
  {note_html}
</article>'''


# ─────────────────────────────────────────────────────────────── 主流程

def build(out_path: Path) -> int:
    combat = load_workbook(EXCEL / "combat.xlsx")
    chars = load_workbook(EXCEL / "characters.xlsx")
    l10n = L10n(EXCEL / "l10n.xlsx")

    _, weapons = read_rows(combat["Weapons"])
    _, projectiles = read_rows(combat["Projectiles"])
    _, effects = read_rows(combat["Effects"])
    _, chars_rows = read_rows(chars["Actors"])
    _, sp_rows = read_rows(chars["StatPacks"])
    _, skill_rows = read_rows(chars["SkillLoads"])

    # T193：武器唯一真源 = combat.xlsx/Weapons（characters.xlsx/Weapons 已删除）。
    weapon_by_id = {str(w["Id"]): w for w in weapons if w.get("Id")}
    loadouts = build_loadouts(skill_rows)

    packs: "dict[str, dict[str, object]]" = {}
    for r in sp_rows:
        p = str(r.get("PackId") or "")
        if p and str(r.get("Layer")) == "Base":
            packs.setdefault(p, {})[str(r.get("StatId"))] = r.get("Value")

    # 人物：Kind=Player
    hero_cards = []
    for c in chars_rows:
        if str(c.get("Kind")) != "Player":
            continue
        pack = packs.get(str(c.get("BasePackage")), {})
        # 冲刺：没配 DashDuration 按代码语义就是「冲不了」，图鉴明确标红而不是显示 —，否则像缺数据
        dash_mul, dash_dur = pack.get("DashSpeedMul"), pack.get("DashDuration")
        if dash_dur in (None, ""):
            dash_txt = "未配置（不能冲刺）"
        else:
            dash_txt = f'{num(dash_mul)}× / {num(dash_dur)} 秒'
        stats = [
            ("生命", pack.get("Hp")), ("法力", pack.get("Mana")),
            ("护甲", pack.get("Armor")), ("移速", pack.get("MoveSpeed")),
            ("暴击率", pack.get("CritChance")), ("暴击倍率", pack.get("CritMultiplier")),
            ("幸运", pack.get("Luck")),
            ("冲刺", dash_txt),
        ]
        # 这个人物的左键武器：从 SkillLoads 里找 PrimaryAttack 槽的 WeaponId
        kit_id = str(c.get("SkillLoadout") or "")
        weapon_id = loadouts.get(kit_id)
        if weapon_id and weapon_id in weapon_by_id:
            w = weapon_by_id[weapon_id]
            stats += [("武器", l10n(weapon_id)), ("武器伤害", w.get("BaseDamage")),
                      ("武器冷却", w.get("FireInterval"))]
        chips = chip(l10n(c.get("Kind")), "#5DD97A")
        title = str(c.get("DisplayName") or "") or l10n(c.get("DisplayKey"))
        hero_cards.append(card(title, str(c["Id"]),
                               str(c.get("SkillLoadout") or ""), chips, stats))
    hero_html = "\n".join(hero_cards)

    monster_cards = []
    for c in chars_rows:
        if str(c.get("Kind")) not in ("Monster", "Elite", "Boss"):
            continue
        pack = packs.get(str(c.get("BasePackage")), {})
        kind_zh = l10n(c.get("Kind"))
        title = str(c.get("DisplayName") or "") or l10n(c.get("DisplayKey"))
        monster_cards.append(card(
            title, str(c["Id"]),
            f'{kind_zh} · {l10n(c.get("DefaultTeam"))}',
            chip(kind_zh, "#D97A3F"),
            [("生命", pack.get("Hp")), ("护甲", pack.get("Armor")),
             ("移速", pack.get("MoveSpeed")), ("力量", pack.get("Strength")),
             ("受击无敌", pack.get("HurtInvulnTime")),
             ("受击半径", c.get("HitRadius"))]))
    monster_html = "\n".join(monster_cards)

    hw_cards = []
    for hid, hw in weapon_by_id.items():
        art = str(hw.get("ArtPack") or "")
        key = hw.get("DisplayKey")
        hw_cards.append(card(
            l10n(key) if key else l10n(hid), hid, f"外观包 {art or '—'}",
            chip(art) if art else "", [
                ("伤害", hw.get("BaseDamage")), ("弹速", hw.get("ProjectileSpeed")),
                ("射程", hw.get("Range")), ("散布°", hw.get("SpreadDeg")),
                ("冷却", hw.get("FireInterval")), ("弹丸数", hw.get("PelletsPerShot")),
                ("子弹", hw.get("ProjectileRef"))], str(hw.get("Note") or "")))
    hw_html = "\n".join(hw_cards)

    prop_cards = []
    for p in projectiles:
        pid = str(p.get("Id") or "")
        if not pid:
            continue
        art = str(p.get("ArtPack") or "")
        key = p.get("DisplayKey")
        prop_cards.append(card(
            l10n(key) if key else l10n(pid), pid,
            f"{l10n(p.get('Motion'))} · 外观包 {art or '—'}",
            chip(art) if art else "", [
                ("速度", p.get("Speed")), ("半径", p.get("Radius")),
                ("伤害", p.get("Damage")), ("存活", p.get("Lifetime")),
                ("穿透", p.get("Pierce"))], str(p.get("Note") or "")))
    prop_html = "\n".join(prop_cards)

    fx_cards = []
    for e in effects:
        eid = str(e.get("Id") or "")
        if not eid:
            continue
        art = str(e.get("ArtPack") or "")
        key = e.get("DisplayKey")
        fx_cards.append(card(
            l10n(key) if key else l10n(eid), eid, f"外观包 {art or '—'}",
            chip(art) if art else "", [
                ("存活", e.get("Lifetime")), ("顿帧ms", e.get("HitStopMs")),
                ("震屏", e.get("ShakeIntensity"))], str(e.get("Note") or "")))
    fx_html = "\n".join(fx_cards)

    total = len(chars_rows) + len(weapon_by_id) + len(prop_cards) + len(fx_cards)
    page = TEMPLATE.format(
        heroes=hero_html, monsters=monster_html,
        hero_weapons=hw_html, projcards=prop_html, fxcards=fx_html,
        count=total, n_hero=len(hero_cards), n_mon=len(monster_cards),
        n_hw=len(weapon_by_id), n_prop=len(prop_cards), n_fx=len(fx_cards))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(page, encoding="utf-8")
    print(f"[ok] 图鉴已生成：{out_path}")
    print(f"     人物 {len(hero_cards)} · 怪物 {len(monster_cards)} · "
          f"武器数值 {len(weapon_by_id)} · 子弹 {len(prop_cards)} · 特效 {len(fx_cards)}")
    print(f"     本地化条目 {len(l10n.map)} 条")
    if l10n.missing:
        miss = sorted(l10n.missing)
        print(f"[warn] {len(miss)} 个 key 缺中文名（已原样显示英文）：", file=sys.stderr)
        for m in miss:
            print(f"         - {m}", file=sys.stderr)
    return 0


TEMPLATE = """<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>BiuBiuOrigin · 图鉴原型</title>
<style>
  :root {{
    --bg:#11131a; --panel:#1a1d27; --line:#2a2f3d; --fg:#e6e8ee;
    --dim:#8b93a7; --accent:#5B9BD5;
  }}
  * {{ box-sizing:border-box; }}
  body {{
    margin:0; background:var(--bg); color:var(--fg);
    font:14px/1.6 "Segoe UI","Microsoft YaHei",sans-serif;
  }}
  header.top {{
    position:sticky; top:0; z-index:10; background:rgba(17,19,26,.95);
    backdrop-filter:blur(8px); border-bottom:1px solid var(--line);
    padding:14px 24px; display:flex; align-items:center; gap:16px; flex-wrap:wrap;
  }}
  header.top h1 {{ font-size:16px; margin:0; font-weight:600; }}
  header.top .meta {{ color:var(--dim); font-size:12px; }}
  input#q {{
    margin-left:auto; background:var(--panel); border:1px solid var(--line);
    color:var(--fg); padding:7px 12px; border-radius:8px; width:240px;
    font-size:13px; outline:none;
  }}
  input#q:focus {{ border-color:var(--accent); }}
  main {{ padding:24px; max-width:1500px; margin:0 auto; }}
  section {{ margin-bottom:38px; }}
  section > h2 {{
    font-size:14px; text-transform:uppercase; letter-spacing:.12em;
    color:var(--dim); border-bottom:1px solid var(--line);
    padding-bottom:8px; margin:0 0 16px; font-weight:600;
  }}
  section > h2 .cnt {{ color:var(--accent); margin-left:8px; }}
  .grid {{ display:grid; grid-template-columns:repeat(auto-fill,minmax(280px,1fr)); gap:14px; }}
  .card {{
    background:var(--panel); border:1px solid var(--line); border-radius:12px;
    padding:14px 16px; transition:border-color .15s, transform .15s;
  }}
  .card:hover {{ border-color:var(--accent); transform:translateY(-2px); }}
  .card header {{ display:flex; align-items:baseline; gap:8px; flex-wrap:wrap; }}
  .card h3 {{ margin:0; font-size:15px; font-weight:600; }}
  /* 英文 id 是给策划对表用的副标题，必须小、灰、等宽 —— 不能和中文名抢视觉 */
  .card .id {{
    color:var(--dim); font-size:10.5px; opacity:.75;
    font-family:ui-monospace,Consolas,monospace; letter-spacing:.02em;
  }}
  .card .sub {{ color:var(--dim); font-size:11px; }}
  /* 中文名左侧的色条 = 稀有度/阵营的快速识别，卡片悬停时提亮 */
  .card {{ border-left:3px solid var(--c,var(--line)); }}
  .chips {{ margin:8px 0 10px; display:flex; gap:5px; flex-wrap:wrap; }}
  .chip {{
    font-size:11px; padding:2px 8px; border-radius:99px;
    border:1px solid var(--c,#3a4053); color:var(--c,#aab1c4);
    background:color-mix(in srgb, var(--c,#3a4053) 12%, transparent);
  }}
  .stats {{ display:grid; grid-template-columns:1fr 1fr; gap:3px 14px; }}
  .stat {{ display:flex; justify-content:space-between; gap:8px; font-size:12.5px; }}
  .stat .k {{ color:var(--dim); }}
  .stat .v {{ font-variant-numeric:tabular-nums; font-weight:600; }}
  .note {{ margin:10px 0 0; font-size:11.5px; color:var(--dim); border-top:1px dashed var(--line); padding-top:8px; }}
  .hidden {{ display:none !important; }}
  footer {{ color:var(--dim); font-size:12px; text-align:center; padding:30px 0 60px; }}
</style>
</head>
<body>
<header class="top">
  <h1>BiuBiuOrigin 图鉴原型</h1>
  <span class="meta">共 {count} 条 · 名字读 l10n.xlsx · 数值直读 Excel</span>
  <input id="q" placeholder="搜索中文名 / 英文 id / 标签…">
</header>
<main>
  <section id="sec-heroes"><h2>人物 <span class="cnt">{n_hero}</span></h2><div class="grid">
  {heroes}
  </div></section>

  <section id="sec-monsters"><h2>怪物 <span class="cnt">{n_mon}</span></h2><div class="grid">
  {monsters}
  </div></section>

  <section id="sec-heroweapons"><h2>人物武器 <span class="cnt">{n_hw}</span></h2><div class="grid">
  {hero_weapons}
  </div></section>

  <section id="sec-proj"><h2>子弹 <span class="cnt">{n_prop}</span></h2><div class="grid">
  {projcards}
  </div></section>

  <section id="sec-fx"><h2>特效 <span class="cnt">{n_fx}</span></h2><div class="grid">
  {fxcards}
  </div></section>

  <footer>由 tools/data_pipeline/gen_codex.py 生成 · 名字改 data/excel/l10n.xlsx · 数值改 combat.xlsx / characters.xlsx</footer>
</main>
<script>
const q = document.getElementById('q');
q.addEventListener('input', () => {{
  const s = q.value.trim().toLowerCase();
  document.querySelectorAll('.card').forEach(c => {{
    const hay = (c.dataset.search || '') + ' ' + (c.dataset.chips || '');
    c.classList.toggle('hidden', s !== '' && !hay.includes(s));
  }});
  document.querySelectorAll('section').forEach(sec => {{
    const any = [...sec.querySelectorAll('.card')].some(c => !c.classList.contains('hidden'));
    sec.classList.toggle('hidden', !any);
  }});
}});
</script>
</body>
</html>
"""


def main(argv: "list[str]") -> int:
    ap = argparse.ArgumentParser(description="生成 HTML 图鉴原型")
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT)
    args = ap.parse_args(argv)
    return build(args.out)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

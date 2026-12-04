"""生成 data/excel/combat.xlsx —— 战斗内容的「一张表装全部配方」数据真源（v1）。

为什么用脚本生成 Excel 而不是让策划手动建：表头 4 行（字段名/类型/中文名/备注）+ 第 5 行
`#data` 起始标记是本项目的硬约定（docs/rules/04-data-driven.md §5.2），手搓容易漏；脚本生成保证
第一次就合规。**重复运行结果一致（幂等）**：所有 Sheet 都从同一份纯数据字面量重建。

生成之后 **Excel 就是唯一真源**：改数值请直接改 xlsx（或改本脚本后重跑 gen 再覆盖）。
禁止手改 data/generated/。

Sheets（Sheet 名 = 表名，见 docs/architecture/ARCHITECTURE.md §4.3）:
  Weapons     武器契约：怎么发射、发射什么、伤害多少（时序/伤害等数值均为 float 列）
  Effects     命中特效契约：存活时长（被 ArtPacks.HitVisual / DeathVisual 按行引用）
  Projectiles 子弹契约：怎么飞、碰撞半径（数值同样为 float 列）
  ArtPacks    外观包（模型/缩放/动画/击中特效/死亡特效）
  _Meta       SchemaVersion / Owner / Source / Updated

★ T197：`Objects` 表已删除。它曾经是「人物/怪物/武器/子弹同源」的原型表，但能力位推导与
  四引用拼装链路已下线；现在武器/子弹/特效各自是 typed 表，靠 `ArtPack` 表达外观，
  不再经由一个通用 Objects.Id 中转。

设计要点（给后面接手的程序看）:
  · Weapons.ProjectileRef 指向 **Projectiles.Id**（发射的子弹契约，不是武器自己的 Id）。
  · Weapons/Projectiles/Effects 都有 `ArtPack`（外观包，指向 ArtPacks.Id）。
  · Weapons.Projectiles 的数值列已扁平化为 float（T152）；规则值语法与其求值环境已在 T153 删除。
  · VisualPacks.AnimClips 是「**规范动画状态 → 模型里的动画片段名**」的映射，写 `state=clip`、
    逗号分隔，合法状态键只有 idle/walk/run/attack/hurt/dead。空 = 按状态同名匹配。
    片段名**允许只写骨骼前缀之后的尾巴**（如 `Idle`、`Idle_Atta`）：运行期与构建期都按
    「全等 或 以 `|clip` 结尾」匹配，所以数据里不写那一长串骨骼前缀（Godot 的动画名常带
    `Armature|...` 前缀，且会被导出器截断到 63 字符，写全名反而更容易打错）。
"""
from __future__ import annotations

import sys
from pathlib import Path

from openpyxl import Workbook
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter

ROOT = Path(__file__).resolve().parents[2] / "data" / "excel"
OUT = ROOT / "combat.xlsx"

# v2（2026-11-09）：新增 VisualPacks 表；Objects 追加 VisualPack 列（外观唯一入口）。
# v7（T147）：Weapons/Projectiles 数值已扁平化为字面量；规则值表达式仅剩解析器兼容，T152/T153 删除。
# v3（T183）：删除死表 StatPacks 与 Objects 的 StatPacks/RenderId 两列（运行期零读取）。
# v4（T192）：VisualPacks 由 characters.xlsx 合并进来并改名 ArtPacks（外观唯一真源）。
# v5（T193）：Weapons 吸收 PelletsPerShot 与 ArtPack（characters.xlsx/Weapons 删除）。
# v6（T194）：Projectiles 收缩为 Id/ObjectId/Motion/Speed/Radius/Lifetime/Damage/Pierce/Note；删除命中策略/弹射/范围伤害/事件派生列。
# v7（T198）：ArtPacks 新增 HitVisual/DeathVisual；Weapons 删除 EffectRef/ImpactEffect（命中特效唯一来源=ArtPack.HitVisual）。
# v8（T196）：Tags 新增 OptionType 轴，供 progression.xlsx/Options 的 Type 列复用标签轴。
# v9（T197）：删除 Objects 表与能力位推导；Weapons 删 ObjectId/ActorRef、ProjectileRef 改指 Projectiles.Id、新增 DisplayKey；
#             Projectiles/Effects 删 ObjectId、新增 DisplayKey/ArtPack。
# v10（T211）：Weapons 收缩为 Trigger/Delivery/DamageType + Rarity + 五数值 + ProjectileRef/ArtPack + Affixes；
#              Projectiles 收缩为 Id/Motion/Radius/ArtPack/Note（新增 Radius 碰撞半径、删 Lifetime）；
#              Effects 删 HitStopMs/ShakeIntensity；ArtPacks 删 TintHex。
# v11（T212）：Weapons 加 DisplayKey/FireRateMul；Projectiles 加 DisplayKey。
# v12（T208）：Weapons 加 SkillLoadout/MagazineSize（武器可挂技能包 + 弹匣容量）。
# v13（T241/T244）：Weapons 新增 BasePackage（武器自带人物属性包）；再新增 PelletsPerShot/SpreadDegrees/ScatteredPellets/PierceCount/BounceCount（子弹投送专用参数）。
SCHEMA_VERSION = 13

HEADER_FILL = PatternFill("solid", fgColor="1F4E78")
NOTE_FILL = PatternFill("solid", fgColor="DDEBF7")
TYPE_FILL = PatternFill("solid", fgColor="F2F2F2")

# ── 列清单（第 1 行字段名, 第 2 行类型, 第 3 行中文名, 第 4 行备注）──────────────────
# ★ 这里是字段名的唯一来源：校验器 validate_content_xlsx.py 从本文件 import 这几张表，
#   保证「生成器写的列」与「校验器要求的列」永远一致，不会两处漂移。
COLUMNS: "dict[str, list[tuple[str, str, str, str]]]" = {
    "ArtPacks": [
        ("Id", "string", "外观包id", "表现层选模型/材质；本表唯一"),
        ("ModelPath", "string", "模型路径", "项目资源路径（如 res://art/...）；★ 空 = 暂用白模，构建期校验磁盘真实存在"),
        ("Scale", "float", "缩放", "1.0 = 原始大小，必须 > 0"),
        ("AnimClips", "string", "动画片段映射", "state=clip 逗号分隔（idle/walk/run/attack/hurt/dead）；空 = 按状态同名匹配；片段名可只写骨骼前缀后的尾巴（如 Idle、Idle_Atta）"),
        ("HitVisual", "string", "击中特效", "指向 Effects.Id；空 = 无。命中时播放（有弹体看子弹包，近战/即时看武器包）"),
        ("DeathVisual", "string", "销毁/死亡特效", "指向 Effects.Id；空 = 无。子弹销毁 / 人物死亡时播放"),
        ("Note", "string", "备注", "人读说明"),
    ],
    "Weapons": [
        ("Id", "string", "武器id", "小写下划线，本表唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key，如 item.rifle_202；不写中文"),
        ("Trigger", "enum:WeaponTrigger", "触发方式", "Auto/Semi/Charge/Hold/Triggered/Manual"),
        ("Delivery", "enum:WeaponDelivery", "投送方式", "Projectile/Melee"),
        ("DamageType", "enum:DamageType", "伤害类型", "None/Kinetic/Energy/Fire"),
        ("Rarity", "enum:Rarity", "稀有度", "None/Common/Uncommon/Rare/Legendary"),
        ("BaseDamage", "float", "基础伤害", "数字"),
        ("FireInterval", "float", "射击间隔", "秒"),
        ("FireRateMul", "float", "攻速倍率", ">0；有效射击间隔 = FireInterval / FireRateMul，1.0 = 原速"),
        ("ProjectileSpeed", "float", "弹速", "米/秒"),
        ("Range", "float", "射程", "米"),
        ("ProjectileRef", "string", "发射的子弹", "指向 combat.xlsx/Projectiles.Id；Delivery=Projectile 时必填"),
        ("ArtPack", "string", "外观包", "指向 ArtPacks.Id；武器模型/缩放的唯一来源，必填"),
        ("Affixes", "string", "词条列表", "逗号分隔 AffixId；只允许 ModifyStat 词条，空 = 无"),
        ("SkillLoadout", "string", "武器技能包", "指向 characters.xlsx/SkillLoads.LoadoutId；空 = 该武器不带技能"),
        ("MagazineSize", "int", "弹匣容量", "-1 = 无限；> 0 = 每匣发数"),
        ("PelletsPerShot", "int", "弹道数量", "每次开火生成的子弹数；>=1；默认 1"),
        ("SpreadDegrees", "float", "散射角度", "扇面总角度（度）；0 = 不散射；范围 0..360"),
        ("ScatteredPellets", "int", "散射颗数", "其中随机偏移的颗数；0..PelletsPerShot"),
        ("PierceCount", "int", "穿透次数", "命中后可继续穿透的目标数；0 = 命中即消失；0..100"),
        ("BounceCount", "int", "弹射次数", "命中后折向附近其他敌人的次数；0 = 不弹射；0..100"),
        ("Note", "string", "备注", "人读说明"),
        ("BasePackage", "string", "属性包", "指向 characters.xlsx/StatPacks.PackId；武器自带的「人物属性」（HpMax/Armor/.../HurtInvulnTime），增量叠加到持有者"),
    ],
    "Effects": [
        ("Id", "string", "特效id", "小写字母开头；本表唯一，被 ArtPacks.HitVisual / DeathVisual 引用"),
        ("ArtPack", "string", "外观包", "指向 ArtPacks.Id；纯表现的特效可指向 vp_none"),
        ("Lifetime", "float", "存活时长", "秒；必须 > 0（表现层到点回收）"),
        ("Note", "string", "备注", "人读说明"),
    ],
    "Projectiles": [
        ("Id", "string", "子弹id", "小写下划线，本表唯一"),
        ("DisplayKey", "string", "显示名key", "本地化 key，如 proj.bullet_102；不写中文"),
        ("Motion", "enum:ProjectileMotion", "运动方式", "Straight/Wave/Boomerang/Orbit/Spiral/Anchor"),
        ("Radius", "float", "碰撞半径", "米；必须 > 0"),
        ("ArtPack", "string", "外观包", "指向 ArtPacks.Id；子弹模型/缩放的唯一来源，必填"),
        ("Note", "string", "备注", "人读说明"),
    ],
}

# ── 数据 ──────────────────────────────────────────────────────────────────────

# 每行：Id, ModelPath, Scale, AnimClips, HitVisual, DeathVisual, Note
# ★ 2026-12-01（T73）已挑选并接入 19 个包的真实模型（14 个 actor/武器 + 5 个投射物，
#    `assets/models/`，由 `tools/art/normalize_models.py` 从 `素材/` 归一化产出）；
#    只剩 `vp_none` 为白模（显式声明「永远不要模型」，非遗漏）。新增模型只回填 ModelPath 一格（Scale/AnimClips/Note 按需，其它列不动）。
# ★ 包壳全部保留（20 个），只为当「桶键」用：每个包仍然表达「这一类的物件将来该长什么」。
#    ★ 不要把这些包合并成一个 vp_none：合并会丢掉分类信息，以后挑资产时得重新分类一遍。
# ★ AnimClips = 「规范动画状态 → 片段名」映射（`state=clip` 逗号分隔，状态键只能是
#    idle/walk/run/attack/hurt/dead；空 = 按状态同名匹配）。片段名可只写**骨骼前缀之后的尾巴**
#    （如 `Idle`、`Idle_Atta`）：构建期与运行期都按「全等 或 以 `|clip` 结尾」匹配。
#    ★ 这个映射仅对**有动画的模型**有意义；无模型/无动画的包一律留空。
# ★ AnimClips 依赖模型才生效，模型为空时必须一并留空
#    ——校验器有「无模型包不许有死字段」的检查，填了会报错。
# ★ ModelPath 为空 = 「这个包暂时没有模型」，运行期回退白模。
ART_PACKS: list[list] = [
    ["vp_none", "", 1.0, "", "", "",
     "★ 永远不要模型：特效/纯逻辑物件指这里。与「暂时没模型」的区别是它显式声明、且校验器认它"],
    ["vp_weapon_rifle", "res://assets/models/weapon_rifle.glb", 1.0, "", "fx_impact_light", "",
     "突击步枪：Assault Rifle（归一化到 0.85m）"],
    ["vp_proj_bullet_small", "res://assets/models/proj_bullet_small.glb", 1.0, "", "fx_impact_light", "", "小子弹：Coin 归一化到 0.12m"],
    ["lit_test_hero", "res://assets/models/hero_humanoid.glb", 1.0,
     "idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death",
     "fx_impact_light", "fx_impact_light",
     "标准变体：hero_humanoid（1.8m）"],
    ["vp_dummy", "res://assets/models/hero_humanoid.glb", 1.0,
     "idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death",
     "fx_impact_light", "fx_impact_light",
     "训练假人：与勇者同模型 hero_humanoid，动画映射同 lit_test_hero"],
]

# 每行：Id, DisplayKey, Trigger, Delivery, DamageType, Rarity, BaseDamage, FireInterval,
#       FireRateMul, ProjectileSpeed, Range, ProjectileRef, ArtPack, Affixes, SkillLoadout, MagazineSize,
#       PelletsPerShot, SpreadDegrees, ScatteredPellets, PierceCount, BounceCount, Note, BasePackage
WEAPONS: list[list] = [
    ["rifle_202", "item.rifle_202", "Auto", "Projectile", "Kinetic", "Common", "12", "0.14",
     "1.0", "28", "24", "proj_bullet_102", "vp_weapon_rifle", None, "rifle_kit", 30,
     1, 0, 0, 0, 0,
     "突击步枪：常见长枪", "rifle_202_stats"],
]

# 每行：Id, ArtPack, Lifetime, Note
# ★ 命中特效被 ArtPacks.HitVisual / DeathVisual 按行引用。
EFFECTS: list[list] = [
    ["fx_impact_light", "vp_none", 0.25, "普通命中火花（手枪/步枪/弓）"],
]

# 每行：Id, DisplayKey, Motion, Radius, ArtPack, Note
PROJECTILES: list[list] = [
    ["proj_bullet_102", "proj.bullet_102", "Straight", 0.05, "vp_proj_bullet_small", "冲锋枪弹：命中即消耗"],
]


def sheet(wb: Workbook, title: str, columns: list[tuple[str, str, str, str]], data: list[list]):
    """写一张表：4 行表头（字段名/类型/中文名/备注，**每列一条**）+ `#data` 标记行 + 数据行。

    注意：columns 是「每列一条」的四元组列表 → 第 1 行是字段名、第 2 行是类型……，
    所以这里是按**行**逐行写（4 行 × N 列），不是把四元组当行 append。
    """
    ws = wb.create_sheet(title)
    for r in range(1, 5):
        for c, column in enumerate(columns, start=1):
            cell = ws.cell(row=r, column=c, value=column[r - 1])
            cell.fill = HEADER_FILL if r == 1 else (TYPE_FILL if r == 2 else NOTE_FILL)
            cell.font = Font(bold=(r == 1), color="FFFFFF" if r == 1 else "000000", size=10)
            cell.alignment = Alignment(wrap_text=True, vertical="top")
    # 数据起始标记行，便于人眼阅读（校验器据此确认表头就是 4 行）
    ws.cell(row=5, column=1, value="#data")
    for i, row in enumerate(data):
        for c, value in enumerate(row, start=1):
            ws.cell(row=6 + i, column=c, value=value)
    for c in range(1, len(columns) + 1):
        ws.column_dimensions[get_column_letter(c)].width = 22
    ws.freeze_panes = "A6"
    return ws


def main() -> int:
    # 生成前自检「每个引用都闭合」这一条太强，交给 validate_content_xlsx.py；
    # 这里只做最便宜的一致性检查：行宽与列数一致（否则 openpyxl 会静默错位）。
    for title, rows in (("Weapons", WEAPONS),
                        ("Effects", EFFECTS), ("Projectiles", PROJECTILES),
                        ("ArtPacks", ART_PACKS)):
        width = len(COLUMNS[title])
        for i, row in enumerate(rows, start=6):
            if len(row) != width:
                print(f"[错误] {title} 第 {i} 行有 {len(row)} 列，期望 {width} 列", file=sys.stderr)
                return 2

    wb = Workbook()
    wb.remove(wb.active)

    sheet(wb, "Weapons", COLUMNS["Weapons"], WEAPONS)
    sheet(wb, "Effects", COLUMNS["Effects"], EFFECTS)
    sheet(wb, "Projectiles", COLUMNS["Projectiles"], PROJECTILES)
    sheet(wb, "ArtPacks", COLUMNS["ArtPacks"], ART_PACKS)

    # Meta：schema 版本（ARCHITECTURE §4.2 校验点 ④）
    meta = wb.create_sheet("_Meta")
    meta.append(["Key", "Value"])
    meta.append(["SchemaVersion", SCHEMA_VERSION])
    meta.append(["Owner", "design(策划编辑区)"])
    meta.append(["Source", "唯一真源；生成物在 data/generated/，禁止手改"])
    meta.append(["Updated", "2026-12-03"])
    for c in range(1, 3):
        meta.cell(row=1, column=c).fill = HEADER_FILL
        meta.cell(row=1, column=c).font = Font(bold=True, color="FFFFFF")

    OUT.parent.mkdir(parents=True, exist_ok=True)
    wb.save(OUT)
    print(f"wrote {OUT}")
    print(f"  Weapons={len(WEAPONS)} "
          f"Effects={len(EFFECTS)} Projectiles={len(PROJECTILES)} "
          f"ArtPacks={len(ART_PACKS)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
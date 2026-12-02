"""九个页签 → 数据来源的分组（唯一声明点）。

页签不手写字段清单：每个来源都是一张完整 Sheet，列/行由 model.py 直接解析。
``advanced=True`` 的类别只出现在「高级模式」（原始 sheet 视图），其余为常规页签。
scene 页签的来源是两份可编辑 JSON：``config/dungeon_generation.json``（见 scene.py 的
``load_dungeon_form``）与 ``config/tile_catalog.json``（见 ``load_tile_form``）。
"""
from __future__ import annotations

try:
    import schema_rules
except ImportError:  # 以包方式导入时（测试）
    from . import schema_rules

#: characters.xlsx 的 10 张 Sheet（含 _Meta）。
_CHARACTERS_SHEETS = [
    "Characters",
    "StatPacks",
    "SkillLoads",
    "Assemblies",
    "VariantAssembly",
    "VisualPacks",
    "CameraPacks",
    "InputPacks",
    "Weapons",
    "_Meta",
]

CATEGORIES = [
    {
        "id": "characters",
        "title": "人物",
        "advanced": True,
        "sources": [{"file": "characters", "sheet": name} for name in _CHARACTERS_SHEETS],
    },
    {
        "id": "scene",
        "title": "场景",
        "advanced": True,
        # file 以 json: 前缀标记「不是 xlsx 真表」，coverage() 不计入。
        "sources": [
            {"file": "json:dungeon_generation", "sheet": "dungeon_generation"},
            {"file": "json:tile_catalog", "sheet": "tile_catalog"},
        ],
    },
    {
        "id": "monsters",
        "title": "怪物",
        "advanced": True,
        # 含 _Meta 只为「来源表切换」能覆盖 combat 的全部 Sheet，不参与怪物筛选。
        "sources": [
            {"file": "combat", "sheet": name}
            for name in ("Objects", "StatPacks", "VisualPacks", "Tags", "_Meta")
        ],
    },
    {
        "id": "weapons",
        "title": "武器",
        "advanced": True,
        "sources": [
            {"file": "combat", "sheet": "Weapons"},
            {"file": "combat", "sheet": "Objects"},
            {"file": "characters", "sheet": "Weapons"},
        ],
    },
    {
        "id": "projectiles",
        "title": "子弹",
        "advanced": True,
        "sources": [
            {"file": "combat", "sheet": "Projectiles"},
            {"file": "combat", "sheet": "Effects"},
            {"file": "combat", "sheet": "Objects"},
        ],
    },
    {
        "id": "affixes",
        "title": "词条",
        "sources": [
            {"file": "progression", "sheet": "Affixes"},
            {"file": "progression", "sheet": "AffixLinks"},
        ],
    },
    {
        "id": "relics",
        "title": "遗物",
        "sources": [{"file": "progression", "sheet": "Relics"}],
    },
    {
        "id": "levelups",
        "title": "升级",
        "sources": [{"file": "progression", "sheet": "LevelUps"}],
    },
    {
        "id": "equipments",
        "title": "装备",
        "sources": [{"file": "progression", "sheet": "Equipments"}],
    },
]


def coverage():
    """所有被页签引用的 (file, sheet)，只统计真表文件（JSON 不参与）。"""
    return {
        (source["file"], source["sheet"])
        for category in CATEGORIES
        for source in category["sources"]
        if source["file"] in ("characters", "combat", "progression")
    }
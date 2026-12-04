"""组件注册表：字段结构的唯一声明点。

一个「组件」= 一组按顺序排列的列名；中文标签与控件类型仍由 xlsx 表头提供，
这里不抄第二份。人物 / 怪物 / 武器 / 子弹共用同一套 appearance 组件定义，
实体页按组件拼装，因此相同组件在不同页面天然渲染成同一个界面。

投送方式专属参数：新投送方式在这里的 ``DELIVERY_MODULES`` 加一条即可，
字段必须是 ``combat/Weapons`` 的真实列名。
"""
from __future__ import annotations

COMPONENTS = {
    "appearance": {
        "title": "外观",
        "file": "combat",
        "sheet": "ArtPacks",
        "fields": ("ModelPath", "Scale", "AnimClips", "HitVisual", "DeathVisual", "Note"),
    },
    "camera": {
        "title": "相机",
        "file": "characters",
        "sheet": "CameraPacks",
        "fields": ("Distance", "FollowRatePerSecond", "LookAheadRatio", "LookAheadMaxMeters"),
    },
}

#: 投送方式 → 专属参数模块（唯一声明点；key 必须是 WeaponDelivery 枚举成员）。
#: 模块字段按本表顺序渲染，不按 Weapons 表列顺序。
#: 新增投送方式只在这里加一条 + 在 combat.xlsx/Weapons 加列，实体页分支逻辑不用改。
DELIVERY_MODULES = {
    "Projectile": {
        "title": "子弹参数",
        "fields": ("PelletsPerShot", "SpreadDegrees", "ScatteredPellets", "PierceCount", "BounceCount"),
    },
    "Melee": {
        "title": "近战参数",
        "fields": (),
    },
}
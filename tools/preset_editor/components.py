"""组件注册表：字段结构的唯一声明点。

一个「组件」= 一组按顺序排列的列名；中文标签与控件类型仍由 xlsx 表头提供，
这里不抄第二份。人物 / 怪物 / 武器 / 子弹共用同一套 appearance 组件定义，
实体页按组件拼装，因此相同组件在不同页面天然渲染成同一个界面。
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
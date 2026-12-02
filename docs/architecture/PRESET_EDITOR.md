# 预设编辑器（Preset Editor）设计

> 建立日期: 2026-12-02 ｜ 状态: 设计定稿，按 T111–T117 实施
> 入口: `tools/preset_editor/` ｜ 关联: [ARCHITECTURE.md](ARCHITECTURE.md) §4（数据驱动）

## 1. 意图

策划/开发需要在浏览器里集中调整**全部预设参数**，而不是在 Excel 里逐表翻找。编辑器按
**人物 / 场景 / 怪物 / 武器 / 子弹** 五个页签组织，覆盖真表的**每一列**（不手写字段清单）。

真源不变：**`data/excel/*.xlsx` 仍是唯一数值真源**（规则 4）。
编辑器只负责「读真表 → 改单元格 → 校验 → 重新生成」，不引入第二份数据。

## 2. 目标 / 非目标

**目标**

- 五个页签覆盖 `characters.xlsx`（10 Sheet）与 `combat.xlsx`（8 Sheet）的全部行/列。
- 表头第 2/3/4 行（类型/中文名/备注）直接用于渲染，新增列自动出现在 UI。
- 保存是**原子的**：校验失败时文件还原，磁盘上不会留下半坏的表。
- 保存后自动跑 `gen_content_json.py`，运行期读到的就是刚改的值。
- 场景页可编辑地牢生成参数、`tile_catalog.json` 的地块/物件外观。

**非目标（v1）**

- 不做游戏内实时预览（后续可加「保存并启动灰盒」按钮）。
- 不编辑 `decor_catalog.json`（脚本生成物，只读展示）。
- 不编辑 `l10n.xlsx`（暂归构建期管线；后续作为第六页签或行内文案提示）。
- 不做多用户/鉴权（仅监听本机）。

## 3. 数据面

| 来源 | 内容 | 运行期是否生效 |
|---|---|---|
| `data/excel/characters.xlsx` | Characters / StatPacks / SkillLoads / Assemblies / VariantAssembly / VisualPacks / CameraPacks / InputPacks / Weapons | 是（经 `characters.json`） |
| `data/excel/combat.xlsx` | Tags / Objects / Weapons / Effects / Projectiles / StatPacks / VisualPacks | **T115 前否**（C# 静态镜像 `CombatContentTableData`）；T115 后是 |
| `config/dungeon_generation.json` | 地牢生成常量与随机区间 | T114 起是（`DungeonGenerationPreset` 唯一来源） |
| `config/tile_catalog.json` | 地块 / 物件白盒外观（颜色/高度/下沉/权重） | 是（`TileCatalogLoader`） |
| `config/decor_catalog.json` | 装饰素材目录 | 只读展示 |

xlsx 布局（`validate_content_xlsx.py:39-41`）：第 1 行字段名、第 2 行类型、第 3 行中文名、
第 4 行备注/约束、第 5 行 `#data`、第 6 行起数据。`_Meta` 例外（两列 Key/Value）。

## 4. 架构

```text
tools/preset_editor/
├─ server.py          # stdlib ThreadingHTTPServer；静态文件 + /api/*
├─ model.py           # xlsx 读取/写回（openpyxl）、类型转换、原子保存
├─ categories.py      # 五页签 → Sheet 分组 + 过滤器（Objects 按能力位分怪物/武器/子弹）
├─ scene.py           # dungeon_generation.json / tile_catalog.json 的 schema 与校验
├─ static/            # index.html + app.js + style.css（无框架）
├─ start.sh           # WSL/Linux 启动
├─ start.ps1          # Windows 启动
└─ README.md
```

### 4.1 读取

- `load_workbook(path)`（非只读），按 Sheet 解析 4 行表头与 `#data` 之后的全部行。
- 每列输出 `{name, type, label, note, columnIndex}`；每行输出 `{rowIndex, cells[]}`。
- 行身份 = **物理行号**（`StatPacks` 的 PackId+Layer+StatId 才唯一，首列不唯一）。

### 4.2 保存（原子）

1. 取全局锁；把本次涉及文件的原字节与 `data/generated/*.json` 备份到内存。
2. 按行号/列号写单元格；按第 2 行类型转换（int/float/bool/string，规则值保持字符串）。
3. 跑 `validate_content_xlsx.py`。
4. 绿 → 跑 `gen_content_json.py`；生成失败同样回滚。
5. 红 → 还原 xlsx 字节，返回校验器原始中文错误。
6. 返回 `{ok, validation, changedFiles}`。

### 4.3 五页签 → Sheet 映射

| 页签 | Sheet（含来源文件） |
|---|---|
| 人物 | characters：Characters / VariantAssembly / SkillLoads / StatPacks / VisualPacks / CameraPacks / InputPacks / Weapons / Assemblies |
| 怪物 | combat：Objects（Actor 能力位）/ StatPacks / VisualPacks / Tags |
| 武器 | combat：Weapons / Objects（Weapon 能力位）；characters：Weapons |
| 子弹 | combat：Projectiles / Objects（Projectile 能力位）/ Effects |
| 场景 | `config/dungeon_generation.json`、`config/tile_catalog.json`（rules + propRules）、`decor_catalog.json`（只读） |

每个页签提供「来源表切换」，未归类的 Sheet 也始终可达 —— **不留死角**。

### 4.4 控件

- `enum:` 类型 → 下拉；`bool` → 开关；颜色列（`TintHex`/`color`）→ 取色器。
- 外键列（`ObjectId`/`WeaponId`/`ProjectileRef`/`VisualPack`/`BasePackage`/`CombatWeaponId` 等）
  → 下拉，选项来自目标列现有值 + 空值。
- 其余 → 文本/数字输入；未知列兜底为文本框。

## 5. 场景参数数据化（T114）

新增 `config/dungeon_generation.json`，承载 `DungeonGenerationPreset` 现有常量与
`RollParams` 的随机区间（房间数/尺寸/融合率/隐藏房/间距/障碍密度/物件数量……）。
`DungeonGenerationPreset` 改为从该 JSON 构造 `DungeonConfig/DungeonMapConfig/DungeonPropConfig`，
两个宿主入口（`DungeonGameScene`、`DungeonMap2DPanel`）传同一份规则；缺文件直接抛，不静默回退。

## 6. 验证方式

- `python3 tools/preset_editor/server.py --selftest`：加载 18 张表、五类非空、合法/非法保存各一次并断言还原。
- `dotnet build` / `dotnet test tests\BiuBiuOrigin.Tests.csproj` / `tools/check_architecture.ps1`。
- A/B 探针：改一个值 → 重新生成 → headless 场景读数随之变化（见各任务验收）。

## 7. 人工检验点

安装/启动后由人判断：五个页签都能看到对应预设，任选一项修改并保存，页面提示校验通过，
Excel 中对应单元格确实变化。
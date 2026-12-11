# 预设编辑器（Preset Editor）设计

> 建立日期: 2026-12-02 ｜ 状态: 已实施（T111–T117）；T202 已与 T193–T198 化简后的 schema 对齐
> 入口: `tools/preset_editor/` ｜ 关联: [ARCHITECTURE.md](ARCHITECTURE.md) §4（数据驱动）

## 1. 意图

策划/开发需要在浏览器里集中调整**全部预设参数**，而不是在 Excel 里逐表翻找。编辑器按
**人物 / 怪物 / 武器 / 子弹 / 词条 / 选项 / 系统预设** 七个常规页签组织，覆盖真表的
**每一列**（不手写字段清单）；**场景**与**原始 sheet 视图**收进可切换的「高级模式」，功能保留。
（T196 起 `Relics / LevelUps / Equipments` 合并为 `Options`，按 `Type` 区分；`AffixLinks` 已删除。）

真源不变：**`data/excel/*.xlsx` 仍是唯一数值真源**（规则 4）。
编辑器只负责「读真表 → 改单元格 → 校验 → 重新生成」，不引入第二份数据。

## 2. 目标 / 非目标

**目标**

- 常规页签覆盖 `characters.xlsx`（Actors / StatPacks / SkillLoads / CameraPacks）、`combat.xlsx`（Weapons / Effects / Projectiles / ArtPacks）与 `progression.xlsx`（Affixes / Options）的全部行/列。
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
| `data/excel/characters.xlsx` | Actors / StatPacks / SkillLoads / CameraPacks | 是（经 `characters.json`） |
| `data/excel/combat.xlsx` | Weapons / Effects / Projectiles / ArtPacks | **T115 前否**（C# 静态镜像 `CombatContentTableData`）；T115 后是 |
| `config/dungeon_generation.json` | 地牢生成常量与随机区间 | T114 起是（`DungeonGenerationPreset` 唯一来源） |
| `config/tile_catalog.json` | 地块 / 物件白盒外观（颜色/高度/下沉/权重） | 是（`TileCatalogLoader`） |
| `config/system_presets.json` | 系统预设（目前只有屏幕震动 10 项） | 是（`SystemPresetLoader`；保存后重开场景生效） |
| `config/decor_catalog.json` | 装饰素材目录 | 只读展示 |

xlsx 布局（`validate_content_xlsx.py:39-41`）：第 1 行字段名、第 2 行类型、第 3 行中文名、
第 4 行备注/约束、第 5 行 `#data`、第 6 行起数据。`_Meta` 例外（两列 Key/Value）。

## 4. 架构

```text
tools/preset_editor/
├─ server.py          # stdlib ThreadingHTTPServer；静态文件 + /api/* + /assets/*（模型文件）
├─ model.py           # xlsx 读取/写回（openpyxl）、类型转换、原子保存
├─ categories.py      # 八类页签 → Sheet 分组（列/行由表头反射，不手写字段清单）
├─ scene.py           # dungeon_generation.json / tile_catalog.json 的 schema 与校验
├─ system.py          # system_presets.json 的 schema 与校验（屏幕震动 10 项）
├─ static/            # index.html + app.js + style.css（无框架）
├─ start.sh           # Linux/Ubuntu 启动（历史 Windows 侧曾直接调 DSH Python，见 README）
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

### 4.3 常规页签 → Sheet 映射

| 页签 | Sheet（含来源文件） |
|---|---|
| 人物 | characters：Actors / StatPacks / SkillLoads / CameraPacks |
| 怪物 | combat：ArtPacks（高级模式；怪物行在 Actors，按 `Kind` 过滤） |
| 武器 | combat：Weapons |
| 子弹 | combat：Projectiles / Effects |
| 词条 | progression：Affixes（`StatId` 复用中文下拉，`Value` 为增量） |
| 选项 | progression：Options（`Type` / `Rarity` → 枚举下拉；`Affixes` 多值 → AffixId；`GrantWeaponId` → combat/Weapons.Id） |
| 系统预设 | `config/system_presets.json`（屏幕震动：基准伤害 / 档位上下限 / 暴击叠乘 / 幅度 / 上限 / 时长 / 频率） |
| 高级模式 | 场景（`config/dungeon_generation.json`、`config/tile_catalog.json`）+ 以上各页签的原始 sheet 视图 |

`progression.xlsx` 由 T144 生成；**文件缺失时编辑器不崩溃**，对应页签显示
「表未生成（等待 T144）」，其余页签照常可用。`Options.Affixes` 在 `schema_rules.py`
同时登记 `LIST_REFS` 与 `FOREIGN_KEYS`：语义是逗号分隔多值，候选取自
`Affixes.AffixId`。`Type`（`OptionType`）与 `Rarity` 都是枚举列，候选来自校验器 `ENUMS`
（T204 起不再有 Tag 表）；`Weight` 仅升级行必填、`GrantWeaponId` 仅装备行必填，
由 `model.progression_selftest` 校验。

每个页签提供「来源表切换」，未归类的 Sheet 也始终可达 —— **不留死角**。

### 4.4 控件

- `enum:` 类型 → 下拉；`bool` → 开关；颜色列（`schema_rules.COLOR_COLUMNS`）→ 取色器
  （T211 删除 `ArtPacks.TintHex` 后暂无取色列）。
- 外键列（`GrantWeaponId`/`ProjectileRef`/`VisualPack`/`BasePackage` 等）
  → 下拉，选项来自目标列现有值 + 空值。
- 资源路径列（`schema_rules.ASSET_COLUMNS`，当前 `combat/ArtPacks.ModelPath`）
  → 下拉，候选是磁盘上的运行期模型 `assets/models/*.glb`（不是列里已有的值）；
  选项与当前值由浏览器端 three.js 实时渲染缩略图（`static/thumbs.js`，依赖离线 vendor 在
  `static/vendor/`），模型文件经同一服务的 `GET /assets/...` 回传。
  `assets/` 被 `.gitignore` 忽略：候选为空时下拉只剩「（空）」，先跑 `tools/art/normalize_models.py`
  把模型产出到 `assets/models/`。
- 其余 → 文本/数字输入；未知列兜底为文本框。
- **实体页按组件拼装（T236）**：外观 / 相机是**组件**，字段结构只有一份定义
  （`tools/preset_editor/components.py` 的 `COMPONENTS`：外观 = `ArtPacks` 六列，相机 = `CameraPacks` 四列）；
  人物 / 怪物（`Actors.VisualPack`/`CameraPack`）、武器（`Weapons.ArtPack`）、子弹（`Projectiles.ArtPack`）
  都调用同一个 `entity._component_section`，因此字段名、顺序、中文标签、控件类型完全一致。
  **数据与组件分离**：字段落点是各实体自己引用的外观包/相机包行，改一个实体不影响另一个；
  不再有「同源：…」共享行徽章。`entity_selftest` 两条断言：① 四族 appearance 字段签名一致；
  ② 同一外观/相机数据行不得被两个实体共享。**一个外观包/相机包只属于一个实体**；已被其他实体占用的包
  不会出现在外观包/相机包下拉里，要复用请先复制一行目标包表（`combat/ArtPacks` 或 `characters/CameraPacks`）。
- **武器包含「人物属性」组件（T241）**：武器页的「基础数值」与人物页是**同一套 StatId 组件**
  （HpMax/Armor/ArmorK/Damage/DamageMul/MoveSpeed/Luck/Crit/击退/受击无敌…，共 16 项），
  数据落在武器自己的 `BasePackage`（`characters.xlsx/StatPacks` 的 Growth 包）。
  运行期按增量叠加到持有者（人物 + 词条 + 武器）；`entity_selftest` 断言人物与武器的标签序列完全一致。

### 4.5 投送方式专属参数段（T244）

武器页的字段按「投送方式」分组成模块。唯一声明点是 `components.py` 的 `DELIVERY_MODULES`：

```python
DELIVERY_MODULES = {
    "Projectile": {"title": "子弹参数",
                   "fields": ("PelletsPerShot", "SpreadDegrees", "ScatteredPellets",
                              "PierceCount", "BounceCount")},
    "Melee":      {"title": "近战参数", "fields": ()},
}
```

- `entity._weapon_sections` 先渲染「武器」段（所有**不属于任何模块**的列），再按当前行的
  `Weapons.Delivery` 追加对应模块段；未登记的投送方式不会崩，只显示「武器」段。
- 字段顺序按注册表，不按表列顺序；中文标签/控件类型仍来自 xlsx 表头，不抄第二份。
- **新增投送方式 = 注册表加一条 + `combat.xlsx/Weapons` 加列**，`entity.py` 不用改分支。
- `entity_selftest` 钉住三条漂移：注册表 key 必须是 `WeaponDelivery` 的合法成员；模块字段必须是
  `Weapons` 的真实列；每把武器的模块字段只在标题匹配的段里出现一次，未选中的模块字段 0 次。
- 数据侧校验器同时要求：只有 `Delivery=Projectile` 的行才能填这五列，且
  `ScatteredPellets <= PelletsPerShot`、`SpreadDegrees ∈ [0,360]`、两个 Count ∈ [0,100]。

### 4.6 同步远端（T258）

`POST /api/publish`（实现：`publish.py`）：

- **前置**：平台是 WSL/Linux、当前分支 `main`、工作区除数据文件外无其它改动。
- **只提交白名单**：`data/excel/*.xlsx` + `config/{dungeon_generation,tile_catalog,system_presets}.json`；
  提交信息 `preset-editor: 同步预设数据 <时间>`。代码/文档等脏文件会让请求在提交前被拒绝。
- **执行**：`tools/publish_and_build.sh`（env 注入 `PYTHON=当前解释器`、`REPO_ROOT=仓库根`），
  回传输出尾 8000 字符。
- **返回**：`{ok, stage, returncode, commit?, output}`；`stage` 对应脚本退出码
  （1 precheck / 2 push / 3 windows-pull / 4 build / 5 data）。
- **dryRun**：`{"dryRun": true}` 只返回将要提交的文件与命令，不写 git、不跑脚本（自检 / 联调用）。
- **前端**：顶部「同步远端」→ 有脏先 `save()`（返回 Promise）→ 确认框 → POST；
  `server.py --selftest` 追加 `publish=ok`（纯函数 + fake runner，不跑 git/网络）。

## 5. 场景参数数据化（T114）


新增 `config/dungeon_generation.json`，承载 `DungeonGenerationPreset` 现有常量与
`RollParams` 的随机区间（房间数/尺寸/融合率/隐藏房/间距/障碍密度/物件数量……）。
`DungeonGenerationPreset` 改为从该 JSON 构造 `DungeonConfig/DungeonMapConfig/DungeonPropConfig`，
两个宿主入口（`DungeonGameScene`、`DungeonMap2DPanel`）传同一份规则；缺文件直接抛，不静默回退。

## 6. 验证方式

- `python3 tools/preset_editor/server.py --selftest`：加载 14 张表、八类页签非空、合法/非法保存各一次并断言还原；`progression.xlsx` 存在时追加两表检查（Affixes / Options，打印 `progression=ok`），不存在时打印 `progression=skipped` 且退出码仍为 0。显示层自检（T202 起）还会断言：校验器 `ENUMS` 的每个成员都有中文 label、`preset_display.json` 里没有已失效的枚举族（如 `AffixOwnerKind`）。
- `dotnet build` / `dotnet test tests/BiuBiuOrigin.Tests.csproj` / 架构守卫（遗留 `tools/check_architecture.ps1`）。当前 Ubuntu 已装 dotnet 10.0.405 / pwsh 7.7.1；build 与 test 已实测通过，守卫在 Linux 上因路径/基线口径误报（见根 `AGENTS.md` §7）。
- A/B 探针：改一个值 → 重新生成 → headless 场景读数随之变化（见各任务验收）。

## 7. 人工检验点

安装/启动后由人判断：七个常规页签都能看到对应预设，任选一项修改并保存，页面提示校验通过，
Excel 中对应单元格确实变化。

## 8. 启动与工作流

```bash
# 当前环境 Ubuntu 24.04（仓库根）
./tools/preset_editor/start.sh          # 默认 0.0.0.0:8765
# 本机浏览器打开 http://localhost:8765
```

- 依赖 `openpyxl` / `XlsxWriter`：当前 Ubuntu 的 `python3` 已装（openpyxl 3.1.5 / XlsxWriter 3.3.5，用户站点；也可用 venv `~/venvs/biu-tools`）。
- 默认绑 `0.0.0.0` 便于本机/局域网访问；只需本机时可传 `--host 127.0.0.1`。（历史 WSL 环境注：Windows 浏览器访问 WSL 的 `127.0.0.1` 不通，故曾必须 `0.0.0.0`。）
- 自检：`python3 tools/preset_editor/server.py --selftest`，输出
  `sheets=15 categories=8 coverage=ok / valid_edit=ok / invalid_restored=ok / progression=ok|skipped /
  scene=ok / tiles=ok / display=ok / entity=ok / system=ok`。
- 保存后数据链路：写 `data/excel/*.xlsx` 或 `config/*.json` → 校验 → 生成 `data/generated/*.json`。
- 要让运行中的游戏读到新数据：从同一检出启动 Godot 即可（运行期只读 `data/generated/`）。需要远端共享时 `git push origin main`。
  历史流程中的 `./tools/publish_and_build.sh`（同步到 Windows 检出并编译）在当前 Ubuntu 环境**不适用**，需有 Windows 构建机。

## 9. 已验证范围（2026-12-02，T111–T116）

| 任务 | 证据 |
|---|---|
| T111 底座 | `--selftest` 三项；18 张表；非法保存逐字节还原 |
| T112 五页签 | headless Chrome DOM：页签顺序 人物/场景/怪物/武器/子弹；Actors 23 数据列 + 行号 |
| T113 类型控件 | `enumDomains.ActorKind` 6 项；`BasePackage=fk`、`TintHex=color`；非法保存返回结构化 `errors` |
| T114 场景生成 | 改 `RoomCountTarget.max` 11→7 → headless `roomRange=[6,11)`→`[6,7)` |
| T115 combat 生效 | 改 `smg_102.BaseDamage` 6→26 → 怪物开火探针 `damageSum` 15.28→44.15 |
| T116 场景外观 | 改 Floor 模型 `height` 0.06→0.3 → headless `buckets` 13→21；非法颜色拒绝 |

## 10. 非目标与已知边界

- **l10n.xlsx 暂不编辑**：`DisplayKey` 仍是字符串引用；改显示文案仍走 `data/excel/l10n.xlsx`。
- **不做增删行**：v1 只改现有预设的参数（用户原话是「调整预设等所有的参数」）。新增一行仍可在 Excel 里做。
- **tile 颜色的实际显示**：正式 3D 场景的 tile 颜色由 `RoomStyleTilePalette` 按房型注入，
  `tile_catalog.json` 的 `color` 只在无调色板注入时兜底；`height/sunken/weight` 与 `propRules` 仍由本表决定。
- **运行期行号**：T115 后 combat 绑定错误的「第 N 行」是生成物行序，不是 Excel 物理行；
  真实单元格定位看编辑器或 `validate_content_xlsx.py`。

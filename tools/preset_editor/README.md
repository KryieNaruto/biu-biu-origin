# 预设编辑器（tools/preset_editor）

浏览器里集中调整 `data/excel/characters.xlsx`、`data/excel/combat.xlsx` 与
`data/excel/progression.xlsx` 的全部预设参数。
真源仍是这些 xlsx：编辑器只负责「读表 → 改单元格 → 校验 → 重新生成」，不引入第二份数据。
`progression.xlsx` 由 T144 生成；**文件缺失时对应页签显示「表未生成（等待 T144）」**，其余页签照常可用。

当前覆盖 T111–T117 的全部编辑能力，并已对齐 T193–T198 化简后的内容模型：
`characters.xlsx` 只剩 Actors / StatPacks / SkillLoads / CameraPacks，
`combat.xlsx` 只剩 Weapons / Effects / Projectiles / ArtPacks，
`progression.xlsx` 只剩 Affixes / Options。

## 依赖

- Python 3.9+
- `openpyxl`（**当前 Ubuntu 的系统 `python3` 未安装**；迁移待补，用 `python3 -m pip install openpyxl XlsxWriter`，见 `tools/data_pipeline/README.md`）

## 启动

当前环境（Ubuntu 24.04）：

```bash
./tools/preset_editor/start.sh
# 或显式指定参数
bash tools/preset_editor/start.sh --port 8765
```

默认监听 **`0.0.0.0:8765`**，本机浏览器打开 `http://localhost:8765` 即可。
`0.0.0.0` 会把端口暴露到局域网；只想本机使用可手动传 `--host 127.0.0.1`。

> 历史 Windows 环境曾用 DSH 自带 Python（`E:\.dsh\...\python.exe`，自带 openpyxl）；该路径在 Ubuntu 上无效。

## 数据生效链路

编辑器改完不会自动影响运行中的游戏，需按这条链路让新数据真正生效：

1. **编辑器保存**：写 `data/excel/*.xlsx`（及场景 / 地块 config JSON）；
2. **校验 → 生成**：保存时自动跑 `validate_content_xlsx.py`，通过后跑 `gen_content_json.py` 生成 `data/generated/*.json`；
3. **提交合并**：把 xlsx / config 改动提交并合并回 `main`（`data/generated/` 被 gitignore，不入库）；
4. **运行**：从同一检出启动 Godot 即读到新数据（运行期只读 `data/generated/`，不读 xlsx）；
5. **推送（如需共享/人验）**：`git push origin main`。历史流程中的 `./tools/publish_and_build.sh`（push → Windows 检出拉取 → Windows 编译）在 Ubuntu 迁移后**不再适用**，见下节。

## 同步远端（历史：发布到 Windows）

> **环境（2026-12-11）**：当前开发机已迁到 Ubuntu，无 Windows 检出与 dotnet，本节流程**不适用于当前机器**，保留为历史记录。
> 现在需要远端同步时直接 `git push origin main`；`tools/publish_and_build.sh` 的 Windows 拉取/编译阶段需有可用的 Windows 构建机。

顶部「同步远端」按钮把「提交合并 + 发布」合成一次点击（仅遗留 WSL/Linux + Windows 构建机环境可用）：

1. 页面有未保存修改时，先走一次正常保存（校验 + 生成）；
2. 只把 `data/excel/*.xlsx` 与 `config/{dungeon_generation,tile_catalog,system_presets}.json` 的改动提交到当前 `main`；
   工作区若有代码/文档等其他脏文件，会**拒绝**并在页面报出文件名（防止把非数据改动卷进发布）；
3. 跑 `tools/publish_and_build.sh`：push `origin main` → Windows 检出 `pull --ff-only` → 同步 `data/generated/*.json` → Windows 侧 `dotnet build`；
4. 页面状态栏显示末行 `[publish] ok commit=… windows=… build=ok`；失败时显示阶段（precheck/push/windows-pull/build/data）与原始输出尾部。

前提：编辑器所在检出在 `main`、网络可用、Windows 检出无本地改动。发布是**对外操作**（推送 GitHub 并在 Windows 编译），点击前有确认框。

## UI

页面按常规页签组织：**人物 / 怪物 / 武器 / 子弹 / 词条 / 选项 / 系统预设**；
「高级模式」勾选后追加**场景**页签与各页签的**原始 sheet 视图**（保留全部列）。页签与来源表由
`/api/model` 动态生成，不硬编码字段清单。

覆盖范围：人物页（`characters.xlsx` 的 Actors / StatPacks / SkillLoads 等；T195 起三表合并为 Actors）、场景页
（地牢生成参数 + 地块/物件外观两份 config JSON，高级模式）、怪物/武器/子弹页（`combat.xlsx`
对应 Sheet）、词条/选项页（`progression.xlsx` 的 `Affixes` / `Options`；T196 起
`Relics / LevelUps / Equipments` 合并为 `Options`，按 `Type` 区分，`AffixLinks` 已删除）、
系统预设页（`config/system_presets.json` 的屏幕震动参数，与场景页同一条 JSON 表单链路）。
**`l10n.xlsx` 暂不在编辑器内编辑**。

- 左侧列出当前页签的全部来源表（Sheet 名 + 行数），点击切换；右侧为全列网格，
  表头显示中文名（第 3 行）与类型（第 2 行），悬停可看备注（第 4 行）。
- **点击单元格**即可修改：数字列给数字输入框，其余为文本；`Enter` 或失焦提交，
  `Esc` 取消。改回原值会自动从待保存列表移除，脏单元格高亮为黄色。
- 颜色列自动换取色器（可清空），`enum:` 列与外键列自动换下拉（外键选项来自目标列现有值），
  逗号分隔的列表引用列提供候选提示。校验失败时底部错误可点击，直接跳到对应页签并高亮该行。
- **实体页按组件拼装**：外观 / 相机是**组件**，字段定义只有一份
  （`tools/preset_editor/components.py`），人物 / 怪物 / 武器 / 子弹页用同一个渲染函数，
  因此界面字段名、顺序、中文标签、控件类型完全一致。数据是每个实体自己的外观包/相机包行，
  **改一个实体不影响另一个**；不再有「同源：…」共享行徽章。**一个外观包/相机包只属于一个实体**；
  已被其他实体占用的包不会出现在外观包/相机包下拉里，要复用请先复制一行目标包表
  （`combat/ArtPacks` 或 `characters/CameraPacks`）。
- **武器自带人物属性（T241）**：武器页的「基础数值」段与人物页是同一套 StatId 组件
  （`characters/StatPacks` 行，层 = Growth 增量）；`Weapons.BasePackage` 选包，属性增量叠加到持有者。
- 资源路径列（当前 `combat/ArtPacks.ModelPath`）换成**素材下拉**：候选是磁盘上的
  `assets/models/*.glb`，选项与当前值用浏览器端 three.js 实时渲染缩略图（`static/thumbs.js`，
  three.js 离线 vendor 在 `static/vendor/`，不联网）。`assets/` 被 `.gitignore` 忽略，
  换机器后先跑 `tools/art/normalize_models.py` 产出模型，否则候选为空。
- 顶部搜索框按任意列子串过滤（大小写不敏感），并显示「可见 / 总」行数。
- 「保存」按钮（或 `Ctrl/Cmd+S`）提交全部待保存改动，语义与 `POST /api/save`
  一致：**原子保存**——先校验，失败则磁盘原样还原并在底部红色显示校验器中文错误；
  成功则自动重新生成 `data/generated/*.json` 并刷新表格。
- **场景页可编辑地牢生成参数**（`config/dungeon_generation.json`）：按「场景默认值 / 随机区间 /
  固定参数 / 地图配置 / 物件配置」分组渲染表单，修改后点「保存」直接写回该 JSON。
  随机区间按**左闭右开**的 `min`/`max` 成对展示与保存，保存前校验 `0 <= min <= max`。
- **地块/物件外观可编辑**（`config/tile_catalog.json`）：按 JSON 结构递归渲染——对象→字段、
  数组→卡片，路径形如 `rules[0].models[0].color`；颜色字段按 `#RRGGBB`/`#RRGGBBAA` 校验，
  `_` 开头的说明字段与 `schemaVersion` 只读。保存直接写回该 JSON。
- **系统预设可编辑**（`config/system_presets.json`）：屏幕震动的 10 个参数按「屏幕震动」分组
  渲染，只接受有限数字，`referenceDamage` / `critScale` / `durationSeconds` / `frequencyHz`
  必须 > 0，其余 ≥ 0 且 `maxScale >= minScale`；保存直接写回该 JSON。

## 自检

```bash
python3 tools/preset_editor/server.py --selftest
```

检查：三个工作簿共 14 张 Sheet、八类页签全覆盖；在 `progression/Options` 做一次合法编辑
（升级行的 `Weight` 递增）并断言校验器输出 `OK:`；再做一次非法编辑（`Type` 指向不存在的
`BogusOption`）并断言文件被逐字节还原。随后检查 `progression.xlsx`：存在则断言
两表（Affixes / Options）都有列与数据行，且 Options 的 `Relic/LevelUp/Equipment`
各一行、`Type` 合法、`Weight`（升级）与 `GrantWeaponId`（装备）按 `Type` 条件必填，打印
`progression=ok`；不存在则打印 `progression=skipped` 且退出码仍为 0。随后跑场景自检：加载 `config/dungeon_generation.json`
（字段数 ≥ 30），做一次合法改区间上界并读回确认，再做一次 `min > max` 的非法改并断言
被拒、文件字节不变。最后跑地块自检：加载 `config/tile_catalog.json`（字段数 > 20），把某个
Floor 的 `color` 改为 `#00FF00` 并读回，断言非法颜色 `red` 被拒且文件字节不变。
自检结束后磁盘内容与开始时一致（含 `data/generated/`、场景 JSON 与地块 JSON）。
随后跑显示层自检（见下节）：断言 `player_base` 的中文名含「数值包」、details ≥ 5 条、
`HpMax → 最大生命`、`ActorKind.Player → 玩家`，并断言校验器 `ENUMS` 的每个成员都有中文 label、
`preset_display.json` 里没有已失效的枚举族，最后打印 `display=ok`。
最后跑系统预设自检：断言字段数为 10，做一次合法修改（`traumaPerHit = 0.5`）并读回确认，
再做一次非法值（`-1`）与未知路径并断言被拒、文件字节不变，逐字节还原后打印 `system=ok`。

## 显示层（id → 中文 + 悬浮数值）

`config/preset_display.json` 是 **id → 中文的唯一映射表**，编辑器下拉候选与悬浮窗优先读它：

- `stats`：15 个 `StatId` 的中文名（T210 收敛后仅保留 `HpMax`、`Damage`、`Luck` 等 15 项）；
- `layers` / `slots` / `skillKinds`：数值包层、技能槽位、技能实现种类；
- `enums`：各枚举族的成员中文（`ActorKind`、`WeaponTrigger`、`ProjectileMotion`…）；
- 可选的 `names`：对任意 id 的直接中文覆盖。

**缺失时按行回退**（不抛错）：`preset_display.json` 缺项 → 目标行的 `Note`（中文）→
`DisplayKey` 经 `data/excel/l10n.xlsx` 翻译 → `DisplayName` → 派生规则 → 原 id。
派生规则覆盖没有天然名字的表：数值包显示为「<拥有者> 的<层>数值包」，技能包显示为
「<拥有者> 的技能包（N 条）」。

`/api/model` 每个 Sheet payload 新增 `rowMeta`（`id → {label, description, details}`），
外键/枚举列新增 `optionMeta`（候选值 → 中文 label + details）。`details` 是该行的
关键数值清单（数值包逐属性、技能包逐槽位、武器/子弹/外观包逐字段），最多 60 条；
数值来源就是目标行本身，不引入第二份数据。

**命中特效列（T198）**：`ArtPacks.HitVisual/DeathVisual` 指向 `combat.xlsx/Effects.Id`（空 = 无），
编辑器外观包详情展示这两列；`Weapons` 已删除 `EffectRef/ImpactEffect`，命中特效的唯一来源是外观包。

**T202 字段同步**：补 `OptionType`、`ModifyStat`（AffixAction）、
`Passive`（AffixTrigger）枚举中文；删除失效的 `AffixOwnerKind`；移除武器/子弹页恒空的
「词条」分区（`AffixLinks` 已删）。显示层自检现在会把「校验器有、显示配置没有」判为失败。

## 保存语义（原子）

`POST /api/save` 的 `{edits:[{file, sheet, row, column, value}], generate:true}` 依次执行：

1. 备份本次触及的 xlsx 与 `data/generated/*.json`；
2. 按表头第 2 行类型转换后写单元格；
3. 跑 `validate_content_xlsx.py`；
4. 绿 → 跑 `gen_content_json.py`（`generate:false` 时跳过）；
5. 任一步失败 → 还原全部备份字节，返回失败原因（`stage` 标明是校验还是生成）。

因此磁盘上不会留下「半坏的表」。

## API

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/health` | `{ok:true}` |
| GET | `/api/model` | 八个页签及其来源；scene 页签返回地牢生成与地块外观两份可编辑表单，system 页签返回系统预设表单 |
| POST | `/api/save` | 原子保存 xlsx（`edits`）与/或地牢生成（`sceneEdits`）、地块外观（`tileEdits`）、系统预设（`systemEdits`），见上 |
| GET | `/assets/...` | 运行期模型/贴图（仅 `assets/` 内、仅 `.glb/.gltf/.bin/.png`），给缩略图渲染与素材下拉用 |
| GET | 其它 | `static/` 下的静态文件，`/` 返回 `index.html` |
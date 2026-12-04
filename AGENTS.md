# AGENTS.md — BiuBiuOrigin 开发契约

> 本文件是**项目唯一的启动入口**。任何人（包括 AI agent）在动手写代码前必须先读完本文件。
> 版本: v7 ｜ 建立日期: 2026-11-03 ｜ 最后更新: 2026-11-09（GDExtension Debug 产物 + Godot 扫描目录豁免） ｜ 状态: ECS 骨架已落地（内核 + 宿主 + 首批系统）；**角色抽象已落地**（数值包组合 + 五槽技能包 + 玩家怪物同源）；**基础物件抽象已落地**（武器/子弹/怪物同源 `ObjectArchetype` + 熔炉组合 + `combat.xlsx` + 零分配铸造工厂）；**第一个可玩人物已落地**（`test_hero` + 三个纯数据变体：WASD 移动 / 左键瞄准射击 / 真子弹 / HUD 全量数值）；仓库已入 git 并推送 GitHub；多会话并行工作流（规则8）已建立
> 版本: v7 ｜ 建立日期: 2026-11-03 ｜ 最后更新: 2026-11-09（2D 自绘图随窗口缩放 + 窗口视口修复 + 数值包跨层校验） ｜ 状态: ECS 骨架已落地（内核 + 宿主 + 首批系统）；**角色抽象已落地**（数值包组合 + 五槽技能包 + 玩家怪物同源）；**基础物件抽象已落地**（武器/子弹/怪物同源 `ObjectArchetype` + 熔炉组合 + `combat.xlsx` + 零分配铸造工厂）；**第一个可玩人物已落地**（`test_hero` + 三个纯数据变体：WASD 移动 / 左键瞄准射击 / 真子弹 / HUD 全量数值）；仓库已入 git 并推送 GitHub；多会话并行工作流（规则8）已建立
> 版本: v8 ｜ 建立日期: 2026-11-03 ｜ 最后更新: 2026-12-02（预设编辑器 T111–T117：`tools/preset_editor/` 本地网页，页签含 人物/场景/怪物/武器/子弹/词条/选项/系统预设；xlsx 4 行表头反射 + 原子保存（校验失败逐字节还原）+ 场景 JSON 表单；T115 删除 combat 静态镜像，两侧统一读 `data/generated/`）｜ 状态: 编辑器可编辑全部预设参数

---

## 0. 三十秒速读

| 你会被问 | 答案 |
|---|---|
| 这是什么项目 | 俯视角射击肉鸽，Godot 4.7.2 (.NET 10)，风格 Stylized Low-Poly Toybox，手感优先 |
| 运行时架构 | **数据导向 ECS**（自研 `Game.Core.Ecs`：archetype 列式 + unmanaged 组件 + SystemBase 系统 + 帧末命令提交），详见 `docs/architecture/ECS.md` |
| 写代码用什么 | **C# 为主**；渲染与热点路径用 **C++ GDExtension**；特效用**自研 shader**；**UI 层之外禁止 GDScript** |
| 数值放哪 | **Excel 是唯一真源**，构建期生成 `data/generated/`；代码里出现游戏数值 = 违规 |
| 开工流程 | 先想抽象 → 再想扩展点 → 才写实现（`docs/rules/03`、`06`） |
| 收工流程 | 编译通过 → 架构守卫无 error → **就地覆盖更新** `docs/architecture/ARCHITECTURE.md`（`docs/rules/07`） |
| 多会话并行 | **每个任务都开自己的临时工作空间（git worktree），禁止在 main 上直接改，干完必须合并回 main**（含总架构师；`docs/rules/08` §2.0） |

---

## 1. 开工前的固定动作（强制顺序，不得跳步）

```
① 读本文件 AGENTS.md
② 读 docs/architecture/ARCHITECTURE.md 的相关章节（先看「0. 一页速览」和「变更日志」）
③ 读本次任务对应的 docs/rules/NN-*.md 全文
④ 跑 .\tools\env.ps1 -Verify 确认环境（Godot / dotnet / 离线 NuGet / cmake / python）
   注意：输出里的 PEND（csproj/native/data 目录未创建）属正常「待落地」，只有 FAIL 才需要处理
⑤ 在任务描述中写下三件套：边界 · 抽象 · 扩展点（规则5）
⑥ 才开始写代码
```

> **第 ⓿ 步（任何任务的第一步，无条件）：** 开一个会话工作空间，**禁止**在项目根（`main`）直接开工。
> ```powershell
> .\tools\session.ps1 start -Name <会话名>     # 例：skill-takeover
> cd ..\.worktrees\<会话名>                     # ★ 之后所有操作都在这个目录里
> ```
> **强制口径（总架构师裁定 2026-11-11）**：只要执行任务就必须新开 worktree，不看改动大小、不看是否并发、**总架构师自己也不例外**；做完**必须** `commit → finish` 合并回 `main` 再收工。没有「单人单会话可跳过」的豁免。
> 详见 [docs/rules/08-parallel-sessions.md](docs/rules/08-parallel-sessions.md) §2.0（M1~M5，含「共享文件禁止 `git add -A`、必须逐文件暂存」）。

> 停在第 ② 步就卡住，说明 ARCHITECTURE.md 没维护好 —— 先把它补上，再开工。

> **写玩法代码前的额外一步（2026-11-03 起强制）：** 本工程的运行时玩法**跑在数据导向 ECS 上**（`Game.Core.Ecs`，见 [docs/architecture/ECS.md](docs/architecture/ECS.md)）。
> 动手前必须读完 `ECS.md` 的 §1 七条判定（J1~J7）与 §4.2 组件类别表；**任何新增玩法逻辑 = 新增一个 `SystemBase` 子类，而不是往组件里加方法、也不是新写一个 `class Actor`**。

---

## 2. 八条铁规（摘要，全文见 `docs/rules/`）

| # | 规矩 | 一句话判据 | 全文 | 自动检查 |
|---|---|---|---|---|
| 1 | 除 UI 层外禁止 GDScript | `*.gd` 只允许出现在 `scripts/ui/**` 等白名单 | [01-gdscript-ban.md](docs/rules/01-gdscript-ban.md) | GS001 GS002 |
| 2 | 逻辑用 C#，渲染/性能用 C++ GDExtension，特效自研 shader | 先问「这是不是每帧热路径」，是才考虑下沉 C++ | [02-tech-selection.md](docs/rules/02-tech-selection.md) | GS003 GS004 |
| 3 | 任务完成必须**覆盖更新**架构大纲 | 改的是 `ARCHITECTURE.md` 本身 + 追加一行变更日志 | [07-definition-of-done.md](docs/rules/07-definition-of-done.md) | GS006 |
| 4 | 所有数值走文件 / Excel / 插件可视化修改 | 代码里出现 `1.5f` 这种玩法数值 = 违规 | [04-data-driven.md](docs/rules/04-data-driven.md) | GS005 |
| 5 | 先抽象，不许临时搭建 | 开工第一件事是写接口，不是写实现；**且概念的契约必须唯一且齐备**（一个概念只有一份组件集合/一个入口 · 同类产物必带同一套组件 · 每列数据有读取方 · 每个枚举成员有实现），判据见 [03 §3.4](docs/rules/03-abstract-first.md) 与 §6.1 契约完备四问 | [03-abstract-first.md](docs/rules/03-abstract-first.md) | 人工审查清单 + 工厂层用例 |
| 6 | 人物/怪物数值封装成包，可互相赋值 | 一切都是 `StatPackage` 的不同组合 | [05-numeric-package.md](docs/rules/05-numeric-package.md) | 人工审查 |
| 7 | 必须可扩展，新增功能不大改 | 「新增一种 X 要改几个文件？」答案 ≤ 2 | [06-extensibility.md](docs/rules/06-extensibility.md) | 人工审查 |
| 8 | **每个任务都开 worktree，禁止在 `main` 上直接改，完成后必须合并回 `main`** | 本次任务的**全部**文件改动是否都发生在 `session/<会话名>` 分支的独立 worktree 里，且已 `finish` 回 `main`？在 `main` 上直接写 = 违规（无并发豁免、总架构师同样适用）。**且 `finish` 前 worktree 内测试必须全绿**（`finish` 的 `[2/5]` 步骤硬卡，红则 exit 9 拒绝合并；裸 `dotnet test` 只 restore 是假绿，必须带 `tests\BiuBiuOrigin.Tests.csproj`） | [08-parallel-sessions.md](docs/rules/08-parallel-sessions.md) §2.0 | `tools/session.ps1` + 人工审查 |

---

## 3. 红线清单（违反即打回，不讨论）

1. ❌ 在 UI 层以外新建 `*.gd`、在 `.tscn` 里挂 GDScript。
2. ❌ 在 C# 逻辑代码里写死游戏数值（伤害、血量、速度、射速、冷却、颜色、尺寸、持续时间、特效参数……）。
3. ❌ 复制粘贴另一处逻辑来「快速实现」，而不是先找/抽公共抽象。
4. ❌ 另建 `ARCHITECTURE_v2.md` 之类的平行文档代替就地更新。
5. ❌ 在 `scripts/ui/` 里调用 `Game.Combat` / `Game.Skill` 的结算逻辑（UI 只能读数据和发事件）。
6. ❌ 直接手改 `data/generated/` 下的文件（改 Excel 后重新生成）。
7. ❌ 修改引擎源码（默认不允许；确需时走 [02-tech-selection.md](docs/rules/02-tech-selection.md) 的 fork 流程并记录引擎版本）。
8. ❌ **在 `main` 分支上直接开发**（任何情况下，无并发豁免、总架构师同样适用）；或在两个会话里同时改同一批文件却不各自开 worktree；或做完任务不合回 `main`；或用 `git add -A` 把不属于本任务的共享文件改动（`ARCHITECTURE.md` / `AGENTS.md` / `*.xlsx`）卷进提交。
9. ❌ 把会话 worktree 建在项目根内部（会让 Godot 把两份工作树都当项目导入，`.godot/` 互相打架）。
10. ❌ `git push --force` 到 `main`，或删除尚未合并的会话分支。
11. ❌ **同一概念并存 2+ 套组件集合 / 2+ 条执行管线**（「平行契约」，规则5 §3.4-A）。
12. ❌ **同类产物带不同组件**（「漏配」，§3.4-B）：例如子弹有 `View` 没有 `ViewAppearance`、特效两样都无，只有人物是齐的。
13. ❌ **数据列无运行期读取方**（「死数据列」，§3.4-C）：只有生成器/校验器读过不算。
14. ❌ **枚举成员无实现，或用静默 `default: return false;` 把"未实现"伪装成"不该发生"**（§3.4-D）。
15. ❌ **用 `0`/`""`/`null` 兼做"合法取值"与"未配置"**（§3.4.2）：必须用与所有合法值不撞的哨兵。

---

## 4. 白名单登记表（唯一放行渠道）

放行规则由 `config/architecture-rules.json` 驱动，**每一行放行都必须在这里登记理由**，否则视为违规。

| 放行对象 | 允许语言 | 理由 | 登记人 | 日期 |
|---|---|---|---|---|
| `scripts/ui/**` | GDScript / C# | 规则1 原文允许「UI 层」——HUD、菜单、弹窗、飘字 | Lead | 2026-11-03 |
| `addons/**` | 任意 | 第三方插件与自研编辑器工具，不参与运行时玩法 | Lead | 2026-11-03 |
| `tools/probes/**` | GDScript | 只读探针（截帧、相机、色板验证），不进游戏 | Lead | 2026-11-03 |
| `tools/asset_viewer/**` | C++ | 旧版素材查看器，独立桌面程序，不链接 Godot | Lead | 2026-11-06 |
| `tools/asset_viewer2/**` | C++ | **3D 素材查看器**（Vulkan + ImGui），独立桌面程序，有自己的 `main()` 与 Vulkan 设备，与引擎零交互；放进 `native/` 会污染 GDExtension 构建（见 ARCHITECTURE §24.1） | Lead | 2026-11-06 |
| `tools/preset_editor/**` | Python / HTML / JS | 本地网页预设编辑器，不参与运行时；只读写 `data/excel/*.xlsx` 与 `config/*.json`，并调用 `tools/data_pipeline` 校验/生成 | Lead | 2026-12-02 |

> 新增放行：改 JSON + 在本表加一行 + 在对应 rules 文档说明，三处缺一不可。

---

## 5. 目录契约（谁写谁读）

```text
biu-biu-origin/
├─ AGENTS.md                  ← 你正在读的入口契约
├─ .claude/skills/            ← AI 工作流技能（session-workflow / drive-task）
├─ project.godot              ← 由 Godot 编辑器维护，AI 不手改（除明确要求）
├─ BiuBiuOrigin.csproj        ← 由 Godot 生成（Sdk=Godot.NET.Sdk/4.7.2），不要手删
├─ nuget.config               ← ★ 离线源（只指向 E:\Godot\GodotSharp\Tools\nupkgs），禁止联网拉包
├─ config/
│   └─ architecture-rules.json ← 架构守卫配置（放行白名单唯一来源）
├─ scripts/                   ← C# 游戏逻辑（Godot 场景脚本也放这里）
│   ├─ core/        界面无关的基础设施：接口、事件、数学、随机、池
│   │   └─ ecs/     ★ ECS 内核（Game.Core.Ecs）：World/Archetype/Query/Pipeline/CommandBuffer + 官方组件
│   ├─ host/        ★ ECS 宿主（Game.Host）：唯一允许 using Godot 的 ECS 边界（WorldHost/帧管线/桥接/视图池）
│   ├─ data/        数据层：Resource 定义、Excel 生成物的加载与校验
│   ├─ actor/       系统族：移动/AI/生命周期（ECS）
│   ├─ combat/      系统族：命中检测、伤害结算、反馈（HitStop/白闪/击退）（ECS）
│   ├─ skill/       系统族：技能装配、冷却门控、夺舍（ECS）
│   ├─ spawn/       系统族：刷怪、波次、房间编排（ECS）
│   └─ ui/          ★唯一允许 GDScript 的目录，只做展示，不做结算
├─ 素材/                      ← 美术素材库（.glb 模型/骨骼动画/Synty 风格资源），**只读**，不手改
├─ scenes/                    ← .tscn（场景里挂的脚本路径指向 scripts/ 下的 C#）
├─ data/
│   ├─ excel/        ★策划编辑区（唯一真源）
│   │   ├─ characters.xlsx   人物/怪物/主动技能/人物侧数值
│   │   ├─ combat.xlsx       武器/子弹/特效
│   │   ├─ progression.xlsx  ★词条 + 局外人物/遗物/升级/装备（见 CONTENT_LAYERS.md）
│   │   └─ l10n.xlsx         本地化名字
│   └─ generated/    由 tools/data_pipeline 生成，禁止手改、可随时重建
├─ shaders/                   ← 自研 .gdshader（uniform 必须可被外部 .tres 配置）
├─ native/                    ← C++ GDExtension
│   ├─ gdextension/  libgodot-cpp（godot-cpp master + 锁定 hash）+ gdextension_interface.h
│   ├─ include/      对 C# 暴露的 C 布局头（EcsBatchLayout 等）
│   └─ src/          C++ 实现
├─ addons/                    ← 编辑器插件（可视化调参工具、导入插件）
├─ tools/
│   ├─ data_pipeline/        Excel → tres/json 生成器（Python）
│   ├─ check_architecture.ps1 架构守卫（收工前必跑）
│   ├─ check_all.ps1         一键校验（build + 守卫 + 测试）
│   ├─ env.ps1               环境探测
│   ├─ session.ps1           ★多会话工作空间管理（规则8：start/commit/finish/stop）
│   ├─ publish_and_build.sh  ★一键交付（push main → Windows 检出拉取 → Windows 侧编译）
│   ├─ fix_godot_scan_dirs.ps1 ★补齐构建目录的 .gdignore（防 Godot 误导入 .obj）
│   ├─ preset_editor/        ★预设编辑器（本地网页；人物/场景/怪物/武器/子弹/系统预设）
│   └─ probes/               只读探针
├─ tests/                     C# 测试工程（引用主工程，dotnet test / dotnet run 一键跑）
└─ docs/
    ├─ rules/                01~08 规矩全文
    ├─ tasks/                ★每任务一个 <ID>.md（frontmatter 存状态，tools/tasks.py 的唯一写入对象）
    ├─ tasks.md              ★任务看板（由 tools/tasks.py 生成，禁止手改；/drive-task 的唯一任务真源）
    ├─ architecture/
    │   ├─ ARCHITECTURE.md   ★架构大纲（收工必须更新，唯一入口）
    │   └─ ECS.md            ★ECS 数据导向实现的全部形状（ARCHITECTURE 的下游章节）
    └─ prompts/              任务提示词模板（复制给 AI 用）

../.worktrees/<会话名>/        ← ★会话工作空间（git worktree），在项目根【之外】
                                  各会话独立分支 session/<会话名>，共享同一个 .git 对象库
                                  规则8 强制要求；不随主仓提交，各 worktree 自己 build
```

---

## 6. 技术栈事实（本机实测，勿凭记忆猜）

| 项 | 值 |
|---|---|
| 引擎 | `E:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe`（4.7.2.stable.mono） |
| 渲染 | Godot 4.7 Forward+，Windows 走 **d3d12**；物理为 **Jolt** |
| .NET | SDK **10.0.401**，目标框架 `net10.0` |
| NuGet | **离线源** `E:\Godot\GodotSharp\Tools\nupkgs`（含 Godot.NET.Sdk 4.7.2 / GodotSharp 4.7.2 / Godot.SourceGenerators 4.7.2） |
| 构建工具 | CMake `D:\env\cmake\cmake-3.31.12-windows-x86_64\bin\cmake.exe`，Ninja `D:\env\ninja\ninja.exe` |
| vcpkg | `D:\vcpkg`（**注意**：其 `godot-cpp` port 只有 4.4，与引擎 4.7.2 不匹配，**不要用**） |
| godot-cpp | **没有 `4.7` 分支**（上游 4.x 分支最多到 4.5，2026-11-03 实测）。正确做法：`master` 分支 + **锁定 commit hash** + `-DGODOTCPP_API_VERSION=4.7`（master 内置 `extension_api-4-7.json`）。详见 `native/README.md` |
| MSVC | Visual Studio 18 Community；`cl.exe` **不在 PATH**，构建前必须先调 `vcvars64.bat` |
| Python | 系统版**无** openpyxl；请使用 DSH 自带 `python.exe`（自带 openpyxl 3.1.5 / XlsxWriter 3.2.9） |
| Shell | PowerShell **5.1**（脚本禁用 PS7 专有语法：`??`、三元 `?:`、`-Parallel`） |
| C# 缩进 | **Tab（宽 4）**，由根目录 `.editorconfig` 的 `[*.cs] indent_style = tab` 锁定；Godot 编辑器默认 `convert_indent_on_save=true` 会把 .cs 重排成 tab —— 与仓库标准一致，不要再把整文件改回空格 |

> 引擎升级 = 改本表 + 改 `ARCHITECTURE.md` §9 + 变更日志一行。

---

## 7. 收工前的固定动作（Definition of Done，详见规则7）

```powershell
dotnet build                          # 1. C# 编译零错误
.\tools\check_architecture.ps1        # 2. 架构守卫零 error（GS001~GS007）
# 3. 逐项勾选 docs/rules/07-definition-of-done.md 的检查表
# 4. 就地覆盖更新 docs/architecture/ARCHITECTURE.md + 追加一行变更日志 + 刷新文件头时间戳
```

只跑 1、2 不更新 3、4 的任务，视为**未完成**。

**多会话并行时，收工顺序变成 7 步（规则8）：**

```powershell
# 在这个会话的 worktree 目录里做 1~4（不是项目根！）
dotnet test tests\BiuBiuOrigin.Tests.csproj   # 测试全绿才允许合并（规则8 M6）
.\tools\session.ps1 commit -Name <会话名> -Message "<一句话说清改了什么>"
.\tools\session.ps1 finish -Name <会话名>   # 内含 [2/5] 测试门禁 → rebase → merge --no-ff 回 main
# 合并完成后再回项目根复跑一次构建与守卫，确认 merge 没引入新问题
.\tools\session.ps1 stop   -Name <会话名>   # 清理 worktree 与分支
```

> `finish` **不会**替你跑架构守卫（避免工具替你决定要不要 `-UpdateBaseline`），合并后的复跑必须人来做。
> `finish` **会**替你跑测试并**硬拦**：测试不过就 `exit 9`，`main` 一个字节都不动。`-SkipTests` 只用于明确不适用测试的会话（如纯文档），且输出会留下「合并未附带测试通过证据」的记录。

---

## 8. 想让 AI 干活时怎么用

1. 复制 [docs/prompts/task-prompt-template.md](docs/prompts/task-prompt-template.md) 的模板，填空后丢给 agent。
2. agent 会自动按 §1 的开工顺序读本文件 → ARCHITECTURE.md → 对应 rules。
3. 交付时检查它是否真的走了 §7 收工动作（尤其 `check_architecture.ps1` 与 ARCHITECTURE.md 的变更日志）。

推荐一轮任务的生命周期：

```text
模板提示词 → 开工五问 → 抽象先行 → 数据表先行 → 实现 → 自测 → 架构守卫 → 更新架构大纲 → 汇报
```

---

## 9. 文档索引

| 文档 | 用途 |
|---|---|
| [docs/rules/01-gdscript-ban.md](docs/rules/01-gdscript-ban.md) | GDScript 禁令与 UI 层边界 |
| [docs/rules/02-tech-selection.md](docs/rules/02-tech-selection.md) | C# / C++ / shader / 渲染管线选型矩阵 |
| [docs/rules/03-abstract-first.md](docs/rules/03-abstract-first.md) | 抽象优先流程与通用接口清单 |
| [docs/rules/04-data-driven.md](docs/rules/04-data-driven.md) | Excel 数据驱动与字段规约 |
| [docs/rules/05-numeric-package.md](docs/rules/05-numeric-package.md) | StatPackage 数值包与互相赋值 |
| [docs/rules/06-extensibility.md](docs/rules/06-extensibility.md) | 可扩展性判据与「夺舍」走查 |
| [docs/rules/07-definition-of-done.md](docs/rules/07-definition-of-done.md) | 任务完成定义与架构大纲更新 SOP |
| [docs/rules/08-parallel-sessions.md](docs/rules/08-parallel-sessions.md) | ★多会话并行工作流（worktree 临时工作空间、合并主线、冲突处理） |
| [.claude/skills/session-workflow/SKILL.md](.claude/skills/session-workflow/SKILL.md) | ★会话工作流技能（worktree → finish 测试门禁 → stop → push） |
| [.claude/skills/drive-task/SKILL.md](.claude/skills/drive-task/SKILL.md) | ★需求驱动开工技能（`/drive-task`：拆解 → 看板 → 申领 → 验收） |
| [docs/tasks.md](docs/tasks.md) | ★任务看板（由 `tools/tasks.py` 自动生成，禁止手改；唯一任务真源） |
| [tools/tasks.py](tools/tasks.py) | ★任务看板唯一写入入口（add/claim/set/remove/list/show/board/--self-test） |
| `docs/tasks/<ID>.md` | 任务详情（每个任务一个文件，frontmatter 存 id/title/status/owner/updated） |
| [docs/architecture/ARCHITECTURE.md](docs/architecture/ARCHITECTURE.md) | ★架构大纲（每任务必更，唯一入口） |
| [docs/architecture/ECS.md](docs/architecture/ECS.md) | ★ECS 数据导向实现的全部形状（七条判定 / 组件规范 / 内核 API / 一帧顺序 / 引擎边界 / 性能路线） |
| [docs/architecture/CONTENT_LAYERS.md](docs/architecture/CONTENT_LAYERS.md) | ★分层内容模型：词条（StatId,+Value）→ 局外人物 / 遗物 / 升级 / 装备四系统 → 运行时折叠 |
| [docs/architecture/PRESET_EDITOR.md](docs/architecture/PRESET_EDITOR.md) | ★预设编辑器设计与用法（多页签、原子保存、数据生效链路） |
| [tools/preset_editor/README.md](tools/preset_editor/README.md) | 预设编辑器启动/自检/API 说明 |
| [docs/prompts/task-prompt-template.md](docs/prompts/task-prompt-template.md) | 任务提示词模板 |
| [config/architecture-rules.json](config/architecture-rules.json) | 架构守卫配置（放行白名单） |
| [native/README.md](native/README.md) | GDExtension 构建复现（godot-cpp hash、vcvars64、接口头生成） |

---

## 10. 变更日志

| 日期 | 版本 | 任务 | 变更摘要 |
|---|---|---|---|
| 2026-12-02 | v8 | **预设编辑器（T111–T117）** | 新增 `tools/preset_editor/`：纯 Python（openpyxl）+ 本地网页，五页签覆盖 `characters.xlsx` 10 Sheet 与 `combat.xlsx` 8 Sheet 的**全部行/列**（4 行表头反射，不手写字段清单），并编辑 `config/dungeon_generation.json` 与 `config/tile_catalog.json`。保存为原子操作：备份→写→`validate_content_xlsx.py`→`gen_content_json.py`，失败逐字节还原。T115 删除 combat 的 C# 静态镜像，人物/怪物/武器/子弹修改统一经生成物进入运行期；T114 把地牢随机/固定参数数据化。发布脚本新增「校验→生成→推送→Windows 拉取→同步生成物→编译」。详见 `docs/architecture/PRESET_EDITOR.md` 与 ARCHITECTURE §58 | `tools/preset_editor/**`、`config/dungeon_generation.json`、`scripts/spawn/rooms/DungeonGenerationRules.cs`、`scripts/data/Content/CombatContentTable.cs`、`tools/publish_and_build.sh`、`docs/architecture/ARCHITECTURE.md`、`docs/architecture/PRESET_EDITOR.md` |
| 2026-11-03 | v1 | 立规矩 | 建立 7 条开发规约、架构守卫、环境探测、架构大纲、提示词模板；工程为 Godot 4.7.2-mono 空壳 |
| 2026-11-03 | v1 | ECS 架构立骨架（Lead 定稿） | 运行时架构定为**数据导向 ECS**：新增 `docs/architecture/ECS.md` 为唯一 ECS 形状真源（七条判定 J1~J7、archetype 列式 + unmanaged 组件、SystemBase 系统族、帧末命令提交、`Game.Host` 作为唯一引擎边界）；目录契约新增 `scripts/core/ecs/`、`scripts/host/`、`tests/`、`nuget.config`；§6 技术栈**事实订正**：godot-cpp 无 4.7 分支 → master + 锁 hash + `-DGODOTCPP_API_VERSION=4.7`，cl.exe 需 vcvars64；新增 ECS 开工前置（§1） | `AGENTS.md`、`docs/architecture/ECS.md`、`docs/architecture/ARCHITECTURE.md`、`BiuBiuOrigin.csproj`、`nuget.config` |
| 2026-11-03 | v2 | ECS 骨架落地验收 | **ECS 内核 + 宿主 + 首批系统全部落地并通过验收**：`scripts/core/ecs/`（14 文件内核）、`scripts/host/`（七阶段管线/视图池/事件队列/桥接）、`scripts/actor`+`scripts/spawn`（3 系统）、`tests/`（63 用例全绿）、`tools/check_all.ps1` 一键校验；修复 4 个真实内核缺陷（原型签名碰撞、命令值错位、预留实体误判、csproj glob 吞产物）。`ARCHITECTURE.md` §0/§1.1/§2.3/§3.2.0/§6.1.1/§10/§13 就地更新 | `AGENTS.md`、`docs/architecture/ARCHITECTURE.md`、`scripts/**`、`tests/**`、`tools/check_all.ps1`、`BiuBiuOrigin.csproj` |
| 2026-11-04 | v3 | 规则8 多会话并行 + 仓库入库 | **新增第 8 条铁规「多会话并行，每会话开临时工作空间，完成后合并主线」**：新增 `docs/rules/08-parallel-sessions.md`（6 步标准流程 / 主线纪律 / 冲突处理 / `ARCHITECTURE.md` 合并特例 / 8 条反例 / 会话命名规范）；新增 `tools/session.ps1`（start/list/status/commit/finish/stop，34 条断言自测全绿）；`07` 检查表追加 ⑦ 合并到主线；本文件 §0/§1/§2/§3/§5/§7/§9 同步；**git 仓库初始化并推送 `https://github.com/KryieNaruto/biu-biu-origin`**（首个提交 276 文件 / 2.75 MB），`.gitignore` 修正三处会污染仓库的规则（`libgodot-cpp` 嵌套仓库、`tools/*/bin\|obj` 缓存、`!tools/**` 过度放行） | `AGENTS.md`、`docs/rules/08-parallel-sessions.md`、`docs/rules/07-definition-of-done.md`、`tools/session.ps1`、`config/architecture-rules.json`、`.gitignore` |
| 2026-11-06 | v5 | **基础物件抽象落地（武器/子弹/怪物同源）** | **新增 `ARCHITECTURE.md` §17**：人物/怪物/武器/子弹**不是四个类**，而是同一个 `ObjectArchetype`（`combat.xlsx` 的 `Objects` 一行）——差异只在 ① `ObjectCapability` 能力位（`[Flags]`，可任意组合）② 四个 `ContentRef` 引用（Weapon/Projectile/Actor/Effect，**谁都能指向任何 Objects.Id**）③ 位矩阵 + 规则值。**规则值 `ValueRef`**（10 种来源）让「子弹继承武器属性」= 表里写 `wstat:WeaponDamage(5)`，代码 0 行；**熔炉 `ForgeRules`** 64 位配方字 × 簇内加权轮盘，纯 `ReadOnlySpan` 零分配（用例断言 1000 次迭代 0 字节）；**工厂等价性**——武器射子弹/武器射怪物/子弹炸开再射子弹/子弹变怪物在 `EcsObjectFactory.TryCast` 里是同一段代码；**`combat.xlsx`** 6 Sheet + `validate_content_xlsx.py` 2217 项构建期检查 + 零第三方包 `XlsxReader` 读真表的回归（改表→运行期变化可证）。**明确不做**：碰撞/空间划分/伤害结算（游戏逻辑）。修 6 个静默失效 bug。测试 101 → 174，守卫 0/0。§2.3 矩阵补 `Game.Core.Content` 子命名空间；`ECS.md` 升 v2（组件表 + 零分配约定）。**开工注意**：新增武器/子弹/怪物只改 `data/excel/combat.xlsx`，不得改 `scripts/combat/**` | `AGENTS.md`、`docs/architecture/ARCHITECTURE.md`、`docs/architecture/ECS.md`、`scripts/core/Content/**`、`scripts/core/StatId.cs`、`scripts/combat/**`、`scripts/data/Content/**`、`data/excel/combat.xlsx`、`data/excel/characters.xlsx`、`tools/data_pipeline/**`、`tests/Content/**`、`tests/BiuBiuOrigin.Tests.csproj` |
| 2026-11-05 | v4 | **角色抽象（Character）落地** | **新增 `ARCHITECTURE.md` §15 角色抽象**：角色 = 「五层数值包 + 一个技能包 + 阵营/控制两个标签」的 ECS 组合，玩家与怪物**同一组件集合**（`Transform3/Team/Health/Mana/Hurtbox/ActorIdentity/SkillState/ActorIntent`），差异只在数据行。① 数值：`StatId` 追加法力/护甲/力量·敏捷·幸运号段；`StatPackageRepository.Compose` 严格按规则6 折叠（Base 绝对值 + 四层差量，`GetLayerValue` 保留单层读取）。② 技能：`SkillSlot` 五固定槽（Shift 冲刺 / 左键射击 / Q 切武器 / R 独有 / F 交互），`SkillCastSystem` 每帧只消费一个槽，门控 `CanCast→Cast→扣法力→起冷却`，失败原因入组件供 HUD/音效反馈。③ 组合：`ActorSpawnRequest` 是唯一造人入口，**夺舍 = 改 `ControlOverride`/`TeamOverride` 两个字段**；组件只存槽位号不存引用（J2）。④ 策划可改：`data/excel/characters.xlsx`（Characters/StatPacks/SkillLoads，四行表头）为唯一真源，`CharacterContentSet` 提供逐项一致的运行时副本兜底，9 条回归用例钉住「表 ↔ 运行时」。⑤ 引擎边界：`PlayerInputIntentSource` 是唯一碰 `Input` 的地方，把 InputMap action 翻成 `InputIntent`（Q16 定点），故玩家/AI/回放共用同一代码路径。**测试 63 → 101 全绿**，架构守卫 0 error / 0 warning | `AGENTS.md`、`docs/architecture/ARCHITECTURE.md`、`scripts/core/**`、`scripts/actor/**`、`scripts/skill/**`、`scripts/data/**`、`scripts/host/control/**`、`scripts/host/DungeonDebugScene.cs`、`project.godot`、`data/excel/characters.xlsx`、`tools/data_pipeline/gen_characters_xlsx.py`、`tests/Characters/**`、`tests/BiuBiuOrigin.Tests.csproj` |
| 2026-11-05 | v5 | **第一个可玩人物 `test_hero` 落地** | **在 ECS + 角色抽象之上把一个人物真正做出来**（`ARCHITECTURE.md` 新增 §18）：① **组合根** `scripts/host/composition/`（`ISkillFactory`/`ContentSkillFactory`/`ContentSkillSet`/`NullSkill`）——「数据行 `kind` → 技能实现类」的唯一定义点，刻意不 `using Godot`，测试工程直接编译；② **人物会话** `scripts/host/CharacterSession.cs`——把出生/意图/装配/技能/移动/瞄准/视图/HUD 收成一个可 `Tick` 的单元，`DungeonDebugScene` 支持 `--hero`/`--hero-variant=`/`--hero-fire`/角色特写截图；③ **四个变体纯数据**（标准/重甲/敏捷/幸运），换变体只改 xlsx 一行，C# 0 行改动；④ **修复四个静默失效的接线**：玩家实体发现死循环（人物不出生）、技能包注册表槽位号错位（按左键永不开枪）、`DataSkill` 占位不生成子弹、意图覆盖方向写错（在管线前写组件会被意图系统抹掉）；⑤ **HUD** 显示 HP/法力/耐力/护甲减伤/移速/暴击/瞄准角/五技能槽，护甲减伤口径修正为 `armor/(armor+k)`；⑥ `TypeSet.MaxComponentCount` 16 → 64（人物 12 类组件超原上限导致运行时崩溃）；**测试 101 → 219 全绿**，架构守卫 0 error / 0 warning | `scripts/host/CharacterSession.cs`、`scripts/host/composition/**`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/control/PlayerInputIntentSource.cs`、`scripts/host/view/**`、`scripts/host/bridge/**`、`scripts/core/ecs/TypeSet.cs`、`scripts/core/ecs/Actors/ActorRegistries.cs`、`scripts/actor/**`、`scripts/combat/**`、`scripts/skill/**`、`scripts/data/**`、`scripts/ui/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`project.godot` |
| 2026-11-09 | v8 | **2D 自绘图随窗口自动缩放** | 修「拖动窗口渲染画面仍不变大变小」（`DungeonMap2D` 场景）。上一版只修了 `stretch/mode`（视口跟着窗口变），**没修画在视口里的 2D 内容**：地图是 `Node2D` 在 `ScrollContainer` 里逐格 `DrawRect`，格子固定 16px，且 `Node2D` 没有布局尺寸 → `ScrollContainer` 拿 `GetRect()` 当内容大小 → 图撑大滚动区、永远刚好装下，缩不小也放不大。修复：`FitToViewport` **用父容器 `Size`** 算格子像素并 `clamp`，`_Process` 轮询；滑条一动即关 `AutoFit` 交出控制权。新增探针 `tools/probes/dungeon_map_autofit_probe.gd`：四种窗口下 14.64→37.14px 全部铺满；**撤掉改动后恒为 16px、2 个失败**。守卫 0/0，测试 357/357。详见 `ARCHITECTURE.md` §7.5.2 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DPanel.cs`、`tools/probes/dungeon_map_autofit_probe.gd`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-06 | v7 | **数值包跨层校验 + 窗口缩放修复** | ① `validate_content_xlsx.py` 新增「同一 PackId 不能跨层」（`ARCHITECTURE.md` §4.3.1）：运行期仓库以 PackId 为唯一键，同 id 跨层注册必抛「数值包 id 重复」，属数据表达不了的形状，建表期拦下。现有 31 包全合规，为预防性约束；**刻意不改运行期键**为 `(PackId, Layer)`。② 修「拖动窗口不改变渲染画面」（§7.5.1）：`window/stretch/mode` 由 `canvas_items` → `disabled` 并补 1600×900 基准，根因是前者把画面钉死在引擎默认 1152×648。新增只读探针 `tools/probes/viewport_resize_probe.gd` 实测对照：旧 4/4 失败、新 4/4 通过。**经验**：stretch 配错不报任何错，只静默缩放，编译/日志/守卫均无法发现，必须靠读回尺寸的探针钉住。 | `tools/data_pipeline/validate_content_xlsx.py`、`project.godot`、`tools/probes/viewport_resize_probe.gd`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-06 | v8 | **3D 素材查看器 `tools/asset_viewer2/` 落地** | **独立的 Vulkan + ImGui 桌面程序**，用来浏览 `素材/` 下的 3D 资产：① **渲染** `VkContext` 自管设备/交换链/render pass/depth，`RenderPipeline` 走推送常量（model/viewProj/normalMatrix/baseColorFactor/hasTex），片元做 3 点光照 + Reinhard + gamma；② **加载** glTF 走 cgltf（中文路径必须先用宽字符 API 读进内存再 `cgltf_parse`，`cgltf_parse_file` 的 `fopen` 会失败）、FBX 走自研二进制解析器（7200/7400/7500 全覆盖，70/70 通过）；③ **UI** 全屏视口 + 三个 ImGui 浮动面板（文件夹树 / 资产列表 / 检视器四页签），宽度按窗口比例自适应，中文字体从 `msyh.ttc` 加载并按 DPI 缩放；④ **修三个静默失效 bug**：(a) **矩阵约定**——CPU 行主序+行向量，`ToColumnMajor` 转置后 GLSL 必须写 `row_vector * mat4`，写成 `mat4 * vec4` 不报错但几何体飞出屏幕；(b) **过期 `.spv`**——`shaders/` 源目录里的旧 spv 被 POST_BUILD `copy_directory` 反复覆盖新编译结果，导致「改 shader 画面不变」，现改由 CMake 调 `glslc` 生成；(c) **交换链尺寸**——Windows 不返回 `OUT_OF_DATE_KHR`，改在 `BeginFrame` 主动比对 framebuffer 尺寸重建；⑤ **素材过滤**：纯碰撞体（`Collision` 目录 / `_Collision` 后缀）不入列表，371 → **358 资产 / 12 目录**，`loader_test` 358/358 全绿；⑥ 新增 `ARCHITECTURE.md` §24 与白名单登记（它是独立桌面程序，放 `native/` 会污染 GDExtension 构建）。发布物在 `dist/asset_viewer2/` | `tools/asset_viewer2/**`、`dist/asset_viewer2/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md`、`config/architecture-rules.json` |
| 2026-11-09 | v9 | **打开 Godot 报错清理：GDExtension Debug 产物 + 扫描目录豁免** | 用户打开编辑器刷 5 类 ERROR，逐条定位并根治：① **`GDExtension dynamic library not found`**——`.gdextension` 的 `[libraries]` 声明了 `windows.debug` / `windows.release` 两条路径，但 `addons/biu_biu_native/bin/` 里**只有 Release 版 dll**；编辑器走 debug 模板 → 找不到 `Debug.x86_64.dll` → `open_dynamic_library` 失败。**报错里显示的路径是 `.gdextension` 而不是 `.dll`，具有误导性**。修复：用 `native/build-debug`（`-DCMAKE_BUILD_TYPE=Debug`）编出 1.8 MB 的 Debug dll，两条路径都齐。② **`Couldn't read OBJ file ... .cpp.obj` + `Error importing`**——Godot 不读 `.gitignore`，把 `tools/asset_viewer2/build/CMakeFiles/**/*.cpp.obj` 当成 3D 模型去做 OBJ 导入。修复：给所有「非 Godot 产物 + 扩展名会被误判」的目录放空文件 `.gdignore`（`native/build`、`native/build-debug`、`tools/asset_viewer{,2}/build`、`tools/asset_viewer{,2}/dist`、`dist/`、`libgodot-cpp`）。③ **踩坑记录（重要）**：那些构建目录本身被 `.gitignore` 排除，而 **git 无法用 `!` 规则重新包含「被排除目录内的文件」**——所以 `.gdignore` 永远进不了库，只在本机有效。新增 `tools/fix_godot_scan_dirs.ps1`（`-Check` 退出码 10 表示缺失）作为幂等补齐手段，并在 `tools/env.ps1 -Verify` 增加 `.gdignore` 检查项（optional，不阻塞）。④ 顺带修掉仓库一处**残留脏索引**：`AGENTS.md` 与 `ARCHITECTURE.md` 停在 `UU`（both modified）状态却没有任何冲突标记，是早期 `stash pop` 冲突被文本解决后未 `git add` 遗留的；核对「工作区相对 ours 为纯新增」后解除。**验证**：`--headless --import` 错误行数 **0**（修复前 6 行）；`dotnet build` 0 错 0 警；`dotnet test` **372/372**；架构守卫 `new=0 existing=0 errors=0 warnings=0` | `native/build-debug/**`、`addons/biu_biu_native/bin/biu_biu_native.windows.Debug.x86_64.dll`、`tools/fix_godot_scan_dirs.ps1`、`tools/env.ps1`、`AGENTS.md`、`.gitignore`、各构建目录 `.gdignore` |
| 2026-11-09 | v10 | **3D 素材查看器 UI 改为 DockSpace 停靠布局** | 用户要求「UI 改成 Docker（DockSpace），imgui 带了」。① **换源码**：本机 `Mine/EasyPainter/vendor/imgui` 与 `ThirdLib/imgui` **都是 master 分支，没有 DockSpace API**，改 vendored 官方 `docking` 分支（1.93.1 WIP，约 3.8 MB，含 `imgui_internal.h`——DockBuilder 在内部头里）到 `tools/asset_viewer2/third_party/imgui/`。② **布局**：三栏 DockSpace（左 28% 文件夹树+资产列表 / 中 3D 视口 / 右 30% 检查器+统计），面板全部 `ImGui::Begin(名字)` 停靠、可拖拽浮动、**持久化到工作目录 `av2_layout.ini`**，菜单「重置布局」调 `RequestDockLayoutReset()` 重建。③ **关键设计决策**：中央**不用** `PassthruCentralNode` 空节点，而是停靠一个 `NoBackground` 的 `3D 视口` 窗口占住中央并上报矩形——`PassthruCentralNode` 要求中央为空，用户一旦把面板拖进中央就会盖住 3D。`DrawUi(..., ViewportRect*)` 把矩形交给 `app.cpp`，`vkCmdSetViewport` / `vkCmdSetScissor` 按它下刀，画完 ImGui 前恢复全屏。④ **踩坑**：`set(IMGUI_DIR ... CACHE PATH ...)` **漏了 `FORCE`** 时 `build/CMakeCache.txt` 会一直指着别的 ImGui，报一堆 `error C2039: "DockBuilderRemoveNode": 不是 "ImGui" 的成员`；已补 `FORCE` + 配置期断言（无 `imgui_internal.h` 直接 `FATAL_ERROR`）。⑤ **验证**（截图逐像素量）：客户区 1598×984，实测左 **451px = 28.2%** / 视口 **798px = 49.9%** / 右 **349px = 21.8%**，与代码设定一致；视口内 y=200 与 y=750 几何像素数为 0、y=500 峰值 628px，确认模型正确落在视口中央且未被面板遮挡；`loader_test` **358/358**；架构守卫 `errors=0`，且 `tools/asset_viewer2` **零命中**（仅另一会话的 `CharacterContentSet.cs` 有 5 条既有 GS005 warning）。`ARCHITECTURE.md` §24.2/24.3/24.4/24.6 就地更新 | `tools/asset_viewer2/third_party/imgui/**`、`tools/asset_viewer2/CMakeLists.txt`、`tools/asset_viewer2/src/ui/{ui_main.h,ui_main.cpp}`、`tools/asset_viewer2/src/app.{h,cpp}`、`dist/asset_viewer2/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-10 | v12 | **全部先跑白模：占位路径清零** | 用户决定：「先全部用白模即可，占位不要使用"素材"的路径，后续需要挑选让如项目资源文件夹中。」① `combat.xlsx` 20 个 + `characters.xlsx` 4 个 = **24 个外观包 `ModelPath` 全部留空**，`TintHex`/`AnimClips` 一并清空（死字段），`Scale` 保留；② **包壳全部保留**当桶键，`Objects.VisualPack` 的 26 条引用一条未改——以后只改 `ModelPath` 一格即可回填，不合并成 `vp_none` 是为了不丢分类信息；③ `vp_none` 语义收敛为「永远不要模型」；④ 校验器「有能力位物件必须有模型」由 error **降为提醒**（否则全白模后 26 个物件全红、校验直接失败，但删掉又丢追踪）——**「暂时没有」要能被看见，「永远没有」要能被声明，都不能靠空着表达**；⑤ 改生成器而非手改 xlsx。校验 4510 项通过；build 0/0；`ContentBinder` 20 用例全绿；守卫 errors=0。详见 `ARCHITECTURE.md` §17.10.1 | `tools/data_pipeline/gen_combat_xlsx.py`、`tools/data_pipeline/gen_characters_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`data/excel/combat.xlsx`、`data/excel/characters.xlsx`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | v14 | **规则8 强制化：每个任务必须开 worktree、禁止直接改 main、完成后必须合并回 main（总架构师裁定）** | 用户以总架构师身份立下工作区硬约束，落地方式是把约束写进「入口契约」而不只是规则文档：① `docs/rules/08` 新增 **§2.0 强制口径 M1~M5**（M1 每个任务开新 worktree / M2 禁止在 `main` 上直接修改，取消旧 §12「唯一会话可不开」豁免 / M3 完成后必须合并回 `main` / M4 禁止 `git add -A`，共享文件逐文件暂存 / M5 总架构师自身同样受约束），并同步 §0 速读表、§2.4 提交纪律、§8 反例 9~11、§12 常见问题、变更日志 v1.2；§5 路径示例盘符订正为 `E:`。② 本文件：§0 速读行、§1 第 ⓿ 步（由「有第二个会话才做」改为**无条件第一步**，删掉「单人单会话时可跳过」）、§2 铁规 8 判据、§3 红线 8（补三条违规长相）同步。③ **本轮改动自身也按新规矩执行**：在 `session/worktree-rule` 工作树的干净检出上修改——主工作树长期脏、共享文档里混着他人半成品，旧流程 `git add -A` 会把这些一起提交。 | `docs/rules/08-parallel-sessions.md`、`AGENTS.md` |
| 2026-11-11 | v15 | **3D 素材查看器：FBX 语义层重写（骨骼/绑定姿态/贴图/动画）** | 用户报三个缺陷：「模型旋转是固定世界 Y」「没有动画播放器」「FBX 没有纹理 + character 是 T 形且头盔相距特别远」。本轮把 FBX 加载从「只读节点 Lcl」升级为完整语义层（新增 `src/loaders/fbx_loader2.cpp`，旧 `fbx_loader.cpp` 退化为纯二进制解析器），修掉五个**不报错、只表现为数据不对**的静默失效：① **`alen` 是元素个数不是字节数**——按字节读会让 `Vertices` 少 8 倍、`KeyTime` 只剩 0.75 个元素，动画全空；② **`uid` 用 `double` 中转丢精度**——64 位 uid 超 2^53 后转回差几十，所有 `Connections` 查表静默失配；③ **`BindPose` 是第 3 个属性不是 `Properties70`**——`isBind` 恒 0 导致绑定姿态整段丢弃，正是「T 形 + 头盔飞走」的根因（修复后 `Head` 世界矩阵 `t=(0,156.91,-0.48)`）；④ **`d|X` 只有 3 个字符**，判断写成 `>= 4` 把三条轴全漏掉，动画轨道一条建不起来；⑤ **贴图路径是美术本机 PSD**（`U:\...\xxx_A_2k.psd`），磁盘上是 `xxx.png`，改为剥变体后缀的模糊匹配且**只接受唯一命中**。另加几何尺度自愈（`Characters.fbx` 男性头发顶点被放大 110 倍而 `GeometricScaling` 仍是 1）。**验证**：`loader_test` **358/358**；贴图资产 **74 → 129**；动画资产 12 → 13；`Characters.fbx` `texs=1 skins=2 clips=1`、bbox 收敛到人体尺度、`verdict: clean`。详见 `ARCHITECTURE.md` §24.9 | `tools/asset_viewer2/src/loaders/fbx_loader2.{h,cpp}`、`tools/asset_viewer2/src/loaders/fbx_loader.{h,cpp}`、`tools/asset_viewer2/src/loaders/loader.cpp`、`tools/asset_viewer2/src/loaders/gltf_loader.cpp`、`tools/asset_viewer2/src/core/model_data.h`、`tools/asset_viewer2/src/core/anim.{h,cpp}`、`tools/asset_viewer2/tests/probe_one.cpp`、`tools/asset_viewer2/CMakeLists.txt`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-09 | v11 | **模型属性收敛为唯一入口（VisualPack）** | 用户问「角色/怪物/武器/子弹是否有模型属性？能在 3D 中看到资产吗？」，并发现真表里「有的有、有的没有」而追问「当时没抽象吗？」。**诚实结论**：`RenderId` 一直都在，抽象没缺；真缺陷是**同一概念并存三条写入路径**（`VisualPack` / `AssetPath` / 都不填）→ **没有唯一入口**。按用户决定「删掉 AssetPath/AssetAnim，全部走 VisualPack」：① `ObjectArchetype` / `ContentBinder` / `combat.xlsx` / 生成器 / 校验器全部删掉两列，只剩 `VisualPackId`；② **「有意没有模型」变成取值**——三个 `fx_*` 填新包 `vp_none`（`ModelPath` 留空），「有意为空」与「忘了填」从此可区分；③ 校验器新增 Objects.VisualPack **必填** + 外键闭合 + **有 Actor/Weapon/Projectile 能力位的物件不许指向无模型包**，检查数 2217 → **4553，exit 0**；④ 补 26 个物件外观包（20 包，新增 `vp_slime_skull` / `vp_slime_bomb` / `vp_none`）；⑤ 四个用例钉住（含「每行都有且只有一个真实存在的包」），测试 **374 通过**。**如实说明**：视图层未接（用户要求本轮只补字段与绑定），武器/子弹在 3D 里仍不渲染；素材库无怪物/子弹素材，食人魔→炮台、史莱姆→骷髅/炸弹、子弹→矿石/金币/宝石为**占位**，`VisualPacks.Note` 逐条写明。详见 `ARCHITECTURE.md` §17.10 | `scripts/core/Content/ObjectArchetype.cs`、`scripts/data/Content/ContentBinder.cs`、`data/excel/combat.xlsx`、`data/excel/l10n.xlsx`、`tools/data_pipeline/**`、`tests/Content/Data/ContentBinderTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v16 | **3D 素材查看器：相机拖拽模式 + GPU 蒙皮 + 动画播放器（三个缺陷全部结清）** | 用户报的三个缺陷「① 鼠标左右移动不是左右旋转模型而是固定世界 Y 旋转 ② 没有动画播放器 ③ FBX 没纹理 / 人物 T 形且头盔相距特别远」本轮全部结清（③ 的数据侧在 v15 / §24.9）。① **相机语义**：左右拖拽转的永远是 `view` 的 `yaw`、模型一格没动，模型自带偏移时看起来就像「转世界」。改为具名模式 `CameraDragMode::SpinModel`（默认，模型绕自身竖直轴自转）/ `Orbit`（相机公转），上下拖拽两种模式都仍是 `pitch_`，旋转中心恒为包围盒中心。② **GPU 蒙皮**：顶点第二路绑定 `GpuSkinVertex`（32 B，`uvec4 joints` + `vec4 weights`）+ 只读 SSBO；静态网格填 `kNoSkinVertex`，shader 按 `wsum > 1e-6` 分流，**同一套管线同时服务静态与蒙皮网格**。③ **最硬的坑**：`vkCmdBindDescriptorSets(descriptorSetCount=3)` 与 `VkPipelineLayoutCreateInfo.setLayoutCount=1` 不一致时驱动会去读不存在的 set 1/2 → `0xC0000005`，而 Windows 事件日志只给 `模块 unknown / 偏移 0x0`；现在 `setLayouts_[3]` 三套独立布局（set0 贴图 / set1 joints / set2 矩阵）与 `setLayoutCount = 3` 严格对应。④ 池必须带 `FREE_DESCRIPTOR_SET_BIT` 且 `ReleaseModelDescriptors` 要把 storage 集一并归还，否则反复选蒙皮模型会耗尽池（与 §24.7.3 同形）；`GpuModel::Upload` 的 `vkMapMemory` 返回值补检查，堵掉潜伏空指针。⑤ **自检全部改成读数值而非看画面**：`--selftest-anim` 推进时间后读回骨骼矩阵与包围盒顶部高度作差（`matrixDelta=0.488279`），不靠截图判断「动没动」。**验证**：`--selftest-camera` / `--selftest-anim` / `--selftest-thumb`（358/358）/ `--stress 60` / `loader_test` 358/358 全部 `CODE=0`；全新重建 0 错 0 警；架构守卫 `tools/asset_viewer2` 零命中。详见 `ARCHITECTURE.md` §24.10 | `tools/asset_viewer2/src/gpu/vk_pipeline.{h,cpp}`、`tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/gpu/thumb_renderer.cpp`、`tools/asset_viewer2/src/core/anim.{h,cpp}`、`tools/asset_viewer2/src/ui/asset_cache.cpp`、`tools/asset_viewer2/src/ui/ui_main.cpp`、`tools/asset_viewer2/src/app.cpp`、`tools/asset_viewer2/src/main.cpp`、`tools/asset_viewer2/shaders/model.vert`、`tools/asset_viewer2/CMakeLists.txt`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v17 | **3D 素材查看器：四元数 360° 自由旋转 + 无阈值缩放 + 动画几何自检（两个缺陷结清）** | 用户报「视角旋转有阈值！缩放有阈值。使用四元数，360 度自由旋转」与「动画有了，但模型极度扭曲」。① **相机改为两颗四元数分开累积** `World = pitchQ * yawQ`：yaw 只绕世界 +Y（只由左右拖改）、pitch 只绕世界 +X（只由上下拖改），`Clamp()` 只夹距离、角度一格不夹 —— 旧版把 pitch 夹在 ±83°「拖到头就停、反向拖还要先还债」的阈值消失。复合顺序**必须是 `pitchQ * yawQ`**：另一种顺序会让 pitch 的转轴逐帧被 yaw 转过，实测 40 次 20px 上下拖把 `up.x` 推到 0.56（画面被拧歪、模型斜着翻），正确顺序恒为 5.5e-17。实测 `pitchJump=[10.000..10.000]` `tilt=1.71e-06` `reverseDiff=3.58e-07`。② **缩放删掉 0.125 格量子累加器**：它把触控板连续给的 0.01 增量逐个丢弃（每个都进不了累加器），正是用户说的「滚十几下没反应」= 阈值；改为按原值指数缩放（`pow(k,a)*pow(k,b)==pow(k,a+b)` 数学等价），实测 `stepRatio=2.0000` 无平台。③ `--selftest-anim` 增加**蒙皮后顶点几何**判定 —— 矩阵在变只证明骨架在动，证明不了模型没被拖散；现在把整套 LBS 在 CPU 上跑一遍量 `edgeRatio`（刚体≈1）/`nan`/`bboxSize`，实测 `1.0000 / 0 / 346.534`。④ **记两个「假通过」的坑**：`all.bat` 里多行 `cl.exe` 的返回码只反映最后一行，中间编译失败仍打印 `ALLDONE` 并复用旧 exe（本轮因此白跑近十轮自检，已改成逐阶段 `errorlevel` 检查 + 日志 `findstr` 兜底）；`io.MouseDelta` 会在 ImGui `NewFrame` 里被 `MousePos - MousePosPrev` **无条件重算**，自检必须把 `MousePos` 置 `-FLT_MAX` 才写得住。自检 5/5（`[SpinModel]`/`[Orbit]`/`[Free360]`/`[RotAxis]`/`[Zoom]`），`--selftest-anim`/`--selftest-thumb`(358/358)/`--stress 60`/`loader_test`(358/358) 全部 `CODE=0`，守卫 `errors=0`。详见 `ARCHITECTURE.md` §24.11 | `tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/app.{h,cpp}`、`tools/asset_viewer2/build/all.bat`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-11 | v18 | **规则8 新增 M6：worktree 跑测试通过后，再合入 `main`** | 用户裁定「worktree跑测试通过后，再合入main」。落地为**工具硬门禁**而非口头纪律：① `tools/session.ps1 finish` 插 `[2/5]` 步骤，在 rebase/merge 之前于 worktree 内跑 `dotnet test tests\BiuBiuOrigin.Tests.csproj`，不过则 `exit 9` 并 `return`，**main 一个字节都不动**（实测：注入失败用例 → exit 9、main 停在原提交；移除后 → `测试全绿，允许合并。` 正常走到 rebase/merge）；② 顺带堵死**假绿**——裸 `dotnet test` 在项目根只 restore 就 exit 0，门禁固定显式传测试工程路径；③ 新增 `-SkipTests` 开关，仅用于明确不适用测试的纯文档会话，且输出留下「合并未附带测试通过证据」记录。§2 规则8 判据、§7 收工流程、`08-parallel-sessions.md` §2.0 M6/§2 流程/§8 反例12/§12 三条问答/§13 变更日志 v1.3 同步 | `tools/session.ps1`、`AGENTS.md`、`docs/rules/08-parallel-sessions.md` |
| 2026-11-12 | v19 | **3D 素材查看器：滚轮「最大值」+ Anne.glb 斧头/人物比例（两个缺陷结清 + 一个构建假成功根因）** | 用户报「滚轮仍然有最大值！导致我的模型显示不全」与「Anne.glb 这个一开始加载的模型，为什么斧头这么小，人物这么巨大？」。① **「滚轮有最大值」不是灵敏度而是近平面裁剪**：`zNear = distance_*0.01` 随距离变大，滚到最远（`radius_*40`）时 `zNear=0.4` 而模型半径 1 —— 40% 半径落在近平面之前被裁掉。远限抬到 `radius_*200`、`zNear` 下限压到 `1e-4`（两处必须一起改），实测 `nearGap=197.0000` `farRatio=200.00`。② **斧头/人物不是大小不同而是两套坐标系**：`Weapon_DoubleAxe` 无 skin、父链带 `CharacterArmature.scale=100`（行列式≈1e6），`Cube.117` 有 skin、顶点已在 IBM 空间。新增 `ModelData::meshDraws` 按网格求世界矩阵；蒙皮网格默认单位阵并用 `SkinnedBindScale()` 实测 IBM 平移包围盒与顶点包围盒的比例（实测 `ratio=1.0037`≈1）兜底；非蒙皮网格挂在骨骼下时按行列式比（差 1e3 以上）折回骨骼空间；归一化基准取**蒙皮网格**尺寸而非全体最大值；**蒙皮标记必须单独走一趟**（Anne.glb 斧头是 mesh0、人物是 mesh1，边遍历边判断会让折叠分支永远进不去）。实测 `ratio=0.4425`（双刃斧占人体 44%）。③ 修两个静默坑：`BuildMeshDraws` 曾写在 `cgltf_free(data)` **之后**（读已释放的 `data->nodes[].skin`，蒙皮识别全部失败）；`meshDraws` 改为逐 primitive 后渲染端仍用 `p.mesh` 索引会错位。④ **本轮最重要的发现**：手写的 `step1.bat` 只有 8 条 `cl.exe`，19 个编译单元里 `gltf_loader.cpp`/`fbx_loader*.cpp`/`texture.cpp` 等 **11 个从未被编译**，`lib.exe` 拿旧 `.obj` 重新打包仍打印 `ALLDONE` —— 前七轮自检输出一模一样、改代码毫无反应，全因修改没进过二进制。现由新增的 `build/mksteps.py` 从 `ninja -t commands` 生成 `step1.bat`/`step2a.bat`，并给每条命令加 `if errorlevel 1 exit /b 1`。**验证**：`--selftest-camera` **7/7**、`--selftest-anim`（`edgeRatio=1.0000` `nan=0`）、`--selftest-thumb` 358/358、`--stress 60`、`loader_test` 358/358 全部 `CODE=0`。详见 `ARCHITECTURE.md` §24.12 | `tools/asset_viewer2/src/loaders/gltf_loader.cpp`、`tools/asset_viewer2/src/core/model_data.h`、`tools/asset_viewer2/src/gpu/vk_pipeline.cpp`、`tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/app.{h,cpp}`、`tools/asset_viewer2/build/{all.bat,mksteps.py,step1.bat,step2a.bat}`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-12 | v20 | **构建描述回归 CMakeLists（`dbghelp` / `/DEBUG`）+ `mksteps.py` 迁出被忽略目录 + 修复 `meshDraws` 下标** | 本轮收尾时发现三处「看起来对、实际没接上」的问题，全部属于 v19 那类静默失效：① **`mksteps.py` 从未入库**——它原本写在 `build/` 里，而 `.gitignore:164` 忽略 `tools/*/build/`，所以它是仓库外孤本；我在清理临时文件时把它删了。现迁到 `tools/asset_viewer2/mksteps.py`（与受管的 `CMakeLists.txt` 同目录）并改为**从 Ninja 推导编译单元清单**（`EXPECTED_UNIT_COUNT = 19` 只作哨兵），因为恢复时凭记忆手写的清单实测多 2 项（`math3d.cpp` / `av_util.cpp`）、少 2 项（`ui/asset_cache.cpp` / `ui/ui_main.cpp`）——正是 §24.12.3 缺陷本身。② **`dbghelp.lib` 与 `/DEBUG /OPT:NOICF` 从生成脚本搬回 `CMakeLists.txt`**：CMake 的 `cmake -E vs_link_exe` 会用自身参数**重新合成** link 命令行，往外层 wrapper 拼接的内容会被静默丢弃，连拼三处（结尾引号外 / `cd .` 里 / `link.exe ... &&` 之间）都无效，`link.txt` 回显的命令行里根本没有这几个参数，链接依旧 `LNK2019 __imp_SymInitialize`。放进 `target_link_libraries` + `target_link_options` 后 Ninja 自己就带上了。③ **渲染端 `md.meshDraws[p.mesh]` → `md.meshDraws[pi]`**：v19 把 `meshDraws` 改成与 primitive 一一对应，索引若仍用 `p.mesh`，多 primitive 网格会取错行（Anne.glb 两个网格都是单 primitive，故未暴露）。**验证**：`--selftest-camera` **7/7**（`nearGap=197.0000` `farRatio=200.00` `ratio=0.4425`）、`--selftest-anim`（`edgeRatio=1.0000` `nan=0`）、`--selftest-thumb` 358/358、`--stress 60`、`loader_test` 358/358 全部 `CODE=0`；架构守卫 `errors=0`。详见 `ARCHITECTURE.md` §24.12.3 | `tools/asset_viewer2/mksteps.py`、`tools/asset_viewer2/CMakeLists.txt`、`tools/asset_viewer2/src/gpu/vk_pipeline.cpp`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-12 | v21 | **3D 素材查看器：滚轮限位二修（「摄像机滚轮有上限！」）+ 构建脚本第二起同形事故** | 用户第二次报「摄像机滚轮有上限！」。上一版（v19）把远限从 `radius*40` 抬到 `radius*200` 解决了**近平面裁剪**，但**限位本身仍撞得太早**——实测旧实现从默认视角出发近端 **19 格**、远端 **32 格**就撞死，而且近端 0.265→0.233 **一格直接跨过 0.25 限位**，是「啪」地硬停、毫无连续性，这正是「有上限」最刺眼的形式。① **换判据而不是继续拉大数字**：远端改挂**深度精度**——D32 下 `d/(d-zNear)` 在 `zNear=d*0.01` 时恒为 1.0026、**与 d 无关**，真正的可见性判据只有 `d > zNear+radius`，故取 `radius*1000`（45° 视角下 d=1000 的模型只占 1/414 视口高度，已远超实用极限）；近端改挂**观察需求**——`radius*0.1` 时视点已在模型内、看到的是内壁，且距限位还剩 8 格连续。两个常数先落 `kMinDistPerRadius`/`kMaxDistPerRadius`，再经 `OrbitCamera::ZoomStepPerNotch()`/`MinDistancePerRadius()`/`MaxDistancePerRadius()` 暴露给自检，**自检不许自己抄 0.88 或 1000**。② **自检 `[ZoomRange]` 判据从「距离够大」改成「滚轮格数够多 + 末格不许跳」**：格数是用户唯一能感知的量；门槛远 ≥40 / 近 ≥20 格（旧实现 32/19 会被判红），并要求末格前后距离比 < 3。实测 `farRolls=46(expect 45.4) nearRolls=27 lastStepJump=1.08`，格数与解析值吻合说明每格都真的生效。③ **第二起 §24.12.3 同形事故**：`mksteps.py` 取静态库命令写成 `link_once(commands, "lib", "av_core.lib")`，子串 `"lib"` 先命中了 `cmake -E vs_link_exe`（"vs_link_exe" 含 "lib"），于是 `step1.bat` **从未执行过 `lib.exe`**、`.lib` 从未用新 `.obj` 重新打包，链接静默用旧对象——症状是 19 条 `cl.exe` 全成功、`ALLDONE` 照打，但改 `camera.cpp` 后 exe 里的字符串不更新。现为 `link_once` 增加 `must_contain`（归档传 `("lib.exe",)`、exe 传 `("link.exe",)`）。**判据**：`av_gpu.lib` 的 mtime 必须比 `camera.cpp.obj` 新。**验证**：`--selftest-camera` **7/7**、`--selftest-anim`（`edgeRatio=1.0000` `nan=0`）、`--selftest-thumb` 358/358、`--stress 60`、`loader_test` 358/358 全部 `CODE=0`；守卫 `errors=0`。详见 `ARCHITECTURE.md` §24.12.5 | `tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/app.cpp`、`tools/asset_viewer2/mksteps.py`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-12 | v22 | **3D 素材查看器：Anne.glb「斧头极小 / 人物巨大 / 人物扭曲」三缺陷结清** | 用户报「Anne.glb 是第一次加载的模型，其是一个人和一个斧头。斧头极小，人物极大！人物扭曲。」。上一版（v19）已把斧头/人物拆成两套坐标系、让自检 `[MeshScale] ratio=0.4425` 通过，**但画面依旧全错**。本轮挖出**四条独立缺陷**，每条都能单独毁掉画面：① **归一化基准量的是未蒙皮顶点** —— 蒙皮网格（人物 `Cube.117`）原始顶点停在绑定姿态空间只有 `0.019`，旧代码直接拿它量尺寸，于是 `worldExtent = max(斧头 0.85, 人物 0.019) = 0.85`，基准取成了斧头，`unit=2.35` 把人物缩到 `0.045`；改为先跑**绑定姿态 LBS** 再用蒙皮后坐标量尺寸与包围盒。② **行列式折回分支前提失效** —— ①修好后「蒙皮网格 meshWorld 是单位阵」不再成立，`cbrt(skinnedDet/thisDet)` 反而把斧头缩成 `0.0106`（自检 `[MeshScale] ratio=0.0053` 判红、画面上斧头缩成一个点），删除后 `axe edge=1.0573 ratio=0.5287` OK。③ **`kRenderExtent` 与 `MakeFitMatrix` 目标尺度不一致** —— loader 写 `1.0`、渲染端契约是 `2.0`，两边各自看都对，叠加净放大 2 倍且无任何日志；统一为 `2.0f` 后 `MakeFitMatrix` 成为恒等变换。④ **相机框的是 fit 之前的包围盒**（画面空白直接原因）—— `fit` 已把中心搬到原点，相机却看 `(-0.022, 0.958, 0.143)`，模型在上方偏出半屏（`ndcY=[-0.033 1.531]`）；改为把 `MakeFitMatrix` 作用后的八个角点重新求包围盒交给 `FrameBounds`，修后 `camTarget=(0,0,0)`、`ndcY=[-0.771 0.723]` 完整落在 ±1 内。**方法记**：纸面上 `fit`/`spin`/`viewProj`/`camTarget` 全打出来**看起来都对**，定案靠把真实顶点沿「顶点→蒙皮→mesh 矩阵→modelMatrix→viewProj」整条链跑一遍、打印 NDC 区间 —— **矩阵值对 ≠ 几何位置对**。**验证**：`--selftest-anim` OK（`edgeRatio=1.0000 nan=0`）、`--selftest-thumb` **358/358**、`--stress 60` `CODE=0`、`loader_test` **358/358**；样张 `Axe Double` / `Armor Metal` NDC 全部正确满框。**如实说明**：`--selftest-camera` 的 `[Orbit]`/`[Free360]`/`[RotAxis]`/`[DragAxis]` **四项为红**，已用 `git stash` 对比确认**在本次改动前就同样失败**（源于 §24.11 四元数重写），属独立回归；Anne.glb 画面中人物仍是低头弓身的绑定姿态（非扭曲）且构图偏下，属后续观感优化。详见 `ARCHITECTURE.md` §24.12.6 | `tools/asset_viewer2/src/loaders/gltf_loader.cpp`、`tools/asset_viewer2/src/app.cpp`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-12 | v25 | **3D 素材查看器：拖拽转轴 = 摄像机自己的 X/Y 轴（用户第三次报，首次对症）** | 用户原话：「水平拖动后，上下拖动……这时候还是物体X轴旋转，那不就相当于摄像机Z轴旋转嘛？？？我最开始就说了，我需要旋转永远都是摄像机的XYZ三个轴。」——**用户自己点出了病因**，而我前三次修的都是别的症状（固定世界 Y → 四元数 gimbal → pitch 用屏幕轴），一次都没动那条错误的**主轴选择**。① **真缺陷**：两条增量四元数挂在**物体自身轴**上（`dPitch` 绕 `q` 的右轴、`dYaw` 绕 `q` 的前向），横拖一次物体 X 轴就随之转走，此后竖拖绕「物体 X」转，观众看到的是**绕视线自转**。现改为增量**只由摄像机轴构造**：`dCam = Rot(camX, dPitch)·Rot(camY, dYaw)`、`q ← dCam·q`，两根都是固定轴，结构上不可能换轴。② **坑一：共轭是错的** —— `q⁻¹·dCam·q` 看着像「把摄像机空间的增量送回世界空间」，实际把两条腿各转 180°，症状是 `[Free360]` 每步只报 `5.000°`（期望 10）、竖拖时头顶完全不动。③ **坑二：量角器本身是坏的** —— `QuatSameOrientation()` 返回的是单位四元数的**弦长** `|a-b| = 2·sin(θ/4)`，自检却按 `2·asin(chord/2)` 用，**恒得真实角度的一半**（θ=10° ⇒ chord=0.087239 已用 Python 数值钉住）。`[Free360]` 长期判红「旋转被夹/有损」，其实旋转没错、是自检算错。新增 `OrbitCamera::AngleDegrees(a,b)` = `4·asin(chord/2)` 作唯一量角入口。④ **`[DragAxis]` 重写为直接反解转轴**：两个探针方向在当前姿态下跟随模型，取拖拽前后位移向量之叉积即转轴，再与摄像机轴比夹角；**探针不能放坐标轴上**（绕 X 转时 +X 点不动、叉积退化，实测报 `999` 表示解不出）。**验证**：`--selftest-camera` **8/8** `CODE=0`，实测横拖→摄像机Y `gap=0.000°`、竖拖→摄像机X `gap=0.000°`、**先横后竖→摄像机X `gap=0.000°`**（三次转角均 50.00°）；`--selftest-anim`（`matrixDelta=0.515989` `edgeRatio=1.0000` `nan=0`）、`--selftest-thumb` **358/358**、`--stress 60`、`loader_test` **358/358** 全部 `CODE=0`。**同时结清 v22 遗留的 4 项红**（`[Orbit]`/`[Free360]`/`[RotAxis]`/`[DragAxis]` 现已全绿）。**方法记**：自检红不一定是功能坏，也可能是**自检自己算错一个因子**——本轮两件事同时发生，先修量角器才看得到 `0.000°` 这种干净结论。详见 `ARCHITECTURE.md` §24.12.8 | `tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/app.cpp`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-12 | v26 | **3D 素材查看器：旋转轴跟着模型跑而不是跟着屏幕跑（「旋转时会改变旋转轴」）** | 用户报「鼠标从左往右，一开始是模型从左往右旋转；鼠标上下转一下之后，从左往右拖动，模型就是对着屏幕朝内的轴旋转了」。**根因只有一行**：`OrbitCamera::Orbit()` 取转轴用的是**模型自身**的姿态矩阵 `const Mat cur = q.ToMatrix();`。SpinModel 模式下相机恒不动、模型在转，所以 `cur` 的 row2 随模型翻转一起转，而真正的屏幕法线由**相机**决定、恒为 `(0,0,-1)`。实测横拖转轴偏离屏幕法线 **0.0000° / 30.0000° / 60.0000° / 90.0000°**（对应竖拖 0/60/120/180px）—— 90° 那一档就是用户说的「对着屏幕朝内的轴自转」。修复：转轴一律取自 `CameraOrientation()` 的 row0（屏幕右轴）/ row2（屏幕法线）。**这个缺陷前后被误判九轮**：前九版自检都在找一个「屏幕方位角转身前后不变」的不变量，而**那个不变量不存在** —— 屏幕方位角是三维转动在二维上的投影，本来就随翻转量漂移；实测四个候选参照物全部漂（世界 +Y 在 tilt=180 投影退化为一点 `atan2(0,0)`；世界 +X 走 45.905/30.790/0；屏幕内向量+透视坐标左右同号 +11.930；屏幕内向量+正交坐标 −50→−47.5→−40.3→−30）。**正解是把判据挂在定义上而不是观测量上**：横拖的后应用增量四元数 Δq 应满足 `θ = 2·acos(|Δq.w|) = 50.000°` 且 `Δq.xyz ∥ 屏幕法线`，这条精确等式一上就当场抓到真缺陷。顺带修掉 `Log()` 落点随启动方式漂移的坑（改为写 exe 自身目录，此前「自检退出码 0 却找不到日志」曾被误判为卡死）。**验证**：`--selftest-camera` **9/9**（`axisErr=0.0000` `stepAngleErr=0.0000` `spun=[50.000..50.000]`）、`--selftest-anim`（`edgeRatio=1.0000` `nan=0`）、`--selftest-thumb` 358/358、`--stress 60`、`loader_test` 358/358 全部 `CODE=0`。详见 `ARCHITECTURE.md` §24.12.7 | `tools/asset_viewer2/src/gpu/camera.{h,cpp}`、`tools/asset_viewer2/src/app.{h,cpp}`、`tools/asset_viewer2/src/main.cpp`、`tools/asset_viewer2/src/core/shot_png.{h,cpp}`、`tools/asset_viewer2/CMakeLists.txt`、`tools/asset_viewer2/mksteps.py`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-11-30 | v27 | **AI 工作流技能化：复刻 god-paint 的技能入口** | 把 god-paint 的工作流从「靠人记得读规则文档」改成「Skill 自动触发」：① 新增 `.claude/skills/session-workflow/SKILL.md`——规则8 M1~M6 的可执行摘要（main 唯一主干、每任务一个 worktree、commit → finish 测试门禁 → main 复跑 → stop → push），含 WSL 无 PowerShell 时的 git 等价命令与「未执行就如实上报」；② 新增 `.claude/skills/drive-task/SKILL.md`——`/drive-task <需求>` 需求驱动闭环（读入口 → 拆 3~7 个可验收任务 → 写看板 → 申领 → worktree → 分工实现 → DoD → 合并推送），保留 god-paint 的两条核心纪律：能自动核验的不推给人、人工检验点只写最终效果；③ 新增 `docs/tasks/BOARD.md` 作为唯一任务真源（纯 markdown，不引入 `tasks.py`/hook）；④ `AGENTS.md` §5 目录契约与 §9 文档索引登记三个新入口。**刻意不做**：不复制 god-paint 的 `hipaint-ui-reference` / `module-ui`（其 UI 框架与反编译参考属于另一工程）、`device-connect`（本工程无 Android 真机链路）、`branch-release`（本工程无 `dev_*`/`v_*` 发版拓扑，分支模型是 main + session worktree）。 | `.claude/skills/session-workflow/SKILL.md`、`.claude/skills/drive-task/SKILL.md`、`docs/tasks/BOARD.md`、`AGENTS.md` |
| 2026-12-02 | v28 | **任务看板可读化：BOARD 只留未完成，done 归档** | 用户「当前的任务看板是人看的吗」。原 `docs/tasks/BOARD.md` 是 148 行 × 8 列的单张大表，单元格里塞 200~750 字整段说明，且 5 行因单元格内含裸 `|` 把表格撑断（状态列被解析成「用户『子弹一旦往上飘…』」），19 个 `todo` + 8 个 `review` 埋在 121 个 `done` 后面。改为：① BOARD 只放未完成任务——`进行中` / `待人验` / `待开工` 三张四列短表放一屏，每个任务一节「任务详情」（依赖/会话/来源/验收/备注）；② 121 个 `done` 逐字迁到新增 `docs/tasks/ARCHIVE.md`（按 ID 排序，验收标准/备注全文保留，无一条丢失）；③ 顺带修复 5 行被裸 `|` 打断的表格；④ `.claude/skills/drive-task/SKILL.md` 的「写看板」改为短表 + 详情小节，收尾置 `done` 时整节搬到 ARCHIVE；⑤ `AGENTS.md` §5/§9 登记 ARCHIVE.md。**刻意不做**：不删任何验收/备注文本，不做脚本化看板（仍纯 markdown）。 | `docs/tasks/BOARD.md`、`docs/tasks/ARCHIVE.md`、`.claude/skills/drive-task/SKILL.md`、`AGENTS.md` |
| 2026-12-02 | v29 | **看板脚本化：全量复刻 god-paint `tools/tasks.py`** | v27 刻意「不引入 tasks.py」是错的：看板靠手改持续漂移（已完成任务挂在待开工、表格与详情对不上）。① 原样复刻 `tools/tasks.py` 与其数据模型：每个任务一个 `docs/tasks/<ID>.md`（frontmatter: id/title/version/status/owner/updated/link），`docs/tasks.md` 由脚本生成、**禁止手改**；现有 150 个任务（21 未完成 + 129 已完成）全量迁入，旧 `BOARD.md` / `ARCHIVE.md` 删除。② 命令与 god-paint 一致：`add/claim/set/remove/list/show/board/--self-test`，看板按 `doing → review → todo → done` 排序。③ 唯一主机适配：`GIT_SYNC = False`——本仓库规则8 要求改动在 worktree 内由 session 流程提交合并，脚本自动 pull/commit/push 会绕过测试门禁与提交前缀约定；开关保留，置 True 即恢复原行为。④ `drive-task` 第 3 步、`session-workflow` 收工自检改成只走脚本。 | `tools/tasks.py`、`docs/tasks.md`、`docs/tasks/*.md`、`.claude/skills/drive-task/SKILL.md`、`.claude/skills/session-workflow/SKILL.md`、`AGENTS.md` |
| 2026-12-03 | v38 | **预设编辑器字段同步（T202）** | 化简（T193–T198）后编辑器配置与 schema 漂移收口：`config/preset_display.json` 补齐校验器 `ENUMS` 全部成员中文（`OptionType`/`ModifyStat`/`Passive`/`TagCategory`/`TagTier`）与在用 12 个 `StatId`，删除失效枚举族 `AffixOwnerKind`；`display.selftest` 新增漂移断言（ENUMS 成员缺中文、显示配置含失效枚举族、StatPacks 在用 StatId 缺中文都判红）；删除武器/子弹页恒空的「词条」分区；README / PRESET_EDITOR 的 Sheet 数 16→15 并移除 `Objects`/`characters.Weapons` 引用。编辑器 selftest 全 ok | `config/preset_display.json`、`tools/preset_editor/{display,entity}.py`、`tools/preset_editor/README.md`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md` |
| 2026-12-03 | v39 | **战斗字段收口：武器行唯一数值真源 + 删死列（T203）** | `Weapons` 删 `DisplayKey/Aim/TeamLayer/InheritWeaponStats/ChainDepthLimit/ChainShrink`，`Projectiles` 只留 `Id/ArtPack/Motion/Lifetime/Note`，`Effects` 删 `DisplayKey`；`WeaponAimKind` 整枚举、`WeaponTrigger.Burst`、`WeaponDelivery` 五个未实现成员下线；首发与词条派生子弹统一从源武器 `WeaponState.ContractSlot` 取伤害/弹速/穿透/半径/击退；寿命/运动方式改读 `Projectiles.Lifetime/Motion`。validator 2845 项、build 0/0、test **671/671**、守卫 errors=0 | `data/excel/combat.xlsx`、`scripts/core/Content/**`、`scripts/data/Content/ContentBinder.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/{Factory/ContentSpawner,Factory/EcsObjectFactory,WeaponFireRules}.cs`、`tools/data_pipeline/**`、`tools/preset_editor/display.py`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-03 | v40 | **成长域收口：删 Tags、Options 改枚举、词条增伤显式化（T204）** | `combat.xlsx/Tags` 整表删除；`progression.xlsx/Affixes` 删 `DisplayKey`、`Tags` → `AmplifiesDamage` bool；`Options` 删 `DisplayKey`，`Type`/`Rarity` 改 `OptionType`/`Rarity` 枚举；删除 `ContentRules/TagFamily/TagTier/TagGroup/TagCategory`；`ContentBinder` 去掉 Tags 参数与 `Rules`；`AffixContent` 直接读 `AmplifiesDamage`；预设编辑器删 Tags 页签、显配置同步。validator `OK: 2032`、build 0/0、test **658/658**、守卫 errors=0 | `data/excel/{combat,progression}.xlsx`、`scripts/core/Content/{ProgressionEnums,ContentRules,TagFamily}.cs`、`scripts/data/Content/{ContentBinder,CombatContentTable,ProgressionContentTable}.cs`、`scripts/host/ui/EquipmentPanel.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-03 | v41 | **角色域收口：删 InputPacks 与 Actors 死列（T209）** | `characters.xlsx` 删除 `InputPacks` 整表（schema 9→10）、`Actors.EquipmentPackage/VisualSlot/InputPack`、`SkillLoads.ProjectileId`、`CameraPacks.Height/FovDegrees`；删除 `CharacterInputPack` 与输入包仓库；`CharacterSkillSpec.ProjectileId` 下线，子弹外观唯一来源 = `WeaponContract.Projectile`；`ActorDefinition.VisualSlot`/`CharacterCameraPack.HeightMeters/FovDegrees` 删除。validator `OK: 2015`、build 0/0、test **658/658**、守卫 errors=0 | `data/excel/characters.xlsx`、`scripts/data/{CharacterContentSet,CharacterAssemblySpec,GeneratedContentSet}.cs`、`scripts/core/Actors/IReadOnlyStatView.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/composition/{ContentSkillFactory,ContentSkillSet,ISkillFactory}.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-03 | v42 | **死代码清除：下线已删概念的残留路径（T205）** | 删除 `EcsObjectFactory/IObjectFactory` 与 7 个一次性数据脚本；下线 `ICommandSink.SpawnProjectile`、`WeaponState.TeamLayer`、`CastRequest.RecipeTagIndex`、`RefDomain.Weapons`、`AffixAction.SpawnActor`；`WeaponFireRules` 默认分支改为抛异常；`ObjectArchetype.cs` → `ContentRef.cs`；`gen_l10n_xlsx.py` 删除 `tag.*` 与已删枚举条目。build 0/0、test **658/658**、守卫 errors=0 | `scripts/combat/Factory/{EcsObjectFactory,IObjectFactory}.cs`（删除）、`scripts/core/Skills/ICommandSink.cs`、`scripts/host/{CharacterSession,control/HostSkillContext}.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/{CastRequest,CombatComponents,WeaponFireRules}.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/core/Content/{AffixContract,ContentRef}.cs`、`tools/data_pipeline/**`、`tests/**` |
| 2026-12-03 | v43 | **伤害结算正确性：按步游标 + 派生子弹统一入口（T206）** | `DamageResolutionSystem` 增加按固定步消费游标，掉帧多固定步时同一批命中只结算一次；`ContentSpawner` 派生子弹统一乘 `StatScale.DamageMul` × 角色 `DamageMul` 并按 `CritChance/CritMultiplier` 掷骰快照；`CharacterSession` 注入 stats/random。新增跨两步只扣一次血的回归用例。build 0/0、test **659/659**、守卫 errors=0 | `scripts/combat/DamageResolutionSystem.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/DamagePipelineTests.cs` |
| 2026-12-03 | v44 | **美术接入闭环：怪物/特效样式、染色、命中特效单源（T207）** | 怪物/精英按自身 `ArtPacks` 注册（模型/缩放/染色/动画），无模型才回落箭头；特效键 = `EffectBase + 契约槽位`，`RegisterEffectStyles` 让 `Effects.ArtPack` 生效；`VisualPackSpec` 新增 `TintHex`（仅白模）；`ActorFxDirector` 只播死亡特效，命中特效唯一播放点为攻方 `ImpactEventSystem`；空模型武器回落箭头。build 0/0、test **659/659**、守卫 errors=0 | `scripts/data/CombatVisualPacks.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/host/CharacterSession.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/host/view/ActorFxDirector.cs`、`tools/data_pipeline/gen_combat_xlsx.py`、`tests/**` |
| 2026-12-03 | v46 | **旧组件/旧状态清除（T212 收尾）** | 删除 `MuzzleLaunch`/`WeaponStats`/弹药/蓄力/相位余量/`PierceLeft`/`HitStop`/`Shake`/`Mana`/`TintHex` 兼容层；武器存在性改为契约槽位查询；`ActorKind` 与 `Capability` 死成员下线；validator 934、build 0/0、test 592/592、守卫 errors=0 | `scripts/actor/**`、`scripts/combat/**`、`scripts/host/**`、`scripts/core/{Capability,ActorKind}.cs`、`tests/**`、`tools/**`、`docs/architecture/**` |
| 2026-12-03 | v45 | **本轮字段清洗收尾：名字/攻速倍率/稀有度/武器词条接线（T212）** | `Weapons` 补 `DisplayKey`/`FireRateMul`（15 列），`Projectiles` 补 `DisplayKey`（6 列），combat schema 10→11；有效间隔 = `FireInterval / FireRateMul`；武器摘要显示名字+稀有度；`ReapplyPlayerProgression` 折入武器 `Affixes`；清理 44 个已删 StatId、编辑器/图鉴死字段，删除 `add_resist_stats.py`。validator 934、build 0/0、test **613/613**、守卫 errors=0 | `data/excel/combat.xlsx`、`scripts/core/Content/{WeaponContract,ProjectileContract}.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/skill/WeaponTriggerSystem.cs`、`scripts/host/CharacterSession.cs`、`scripts/data/CharacterSelectCatalog.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**` |
| 2026-12-03 | v37 | **删除 Objects 与能力位推导（T197，承接 T148）** | `combat.xlsx/Objects` 整表删除；`Weapons/Projectiles/Effects` 各自带 `DisplayKey`/`ArtPack`，`Weapons.ProjectileRef→Projectiles.Id`；删除 `ObjectArchetype/ObjectCapability/CapabilityBinder/ObjectTagGrid/ContentWorld` 与 object 索引；造物改走显式 `Capability.Bullet/EffectBurst/Actor`；Tags 表与 `Capability/CapabilitySets/Assembler` 保留。validator/build/test/编辑器 selftest/守卫全绿 | `data/excel/combat.xlsx`、`scripts/core/Content/**`、`scripts/data/Content/**`、`scripts/combat/**`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/CharacterSession.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/**` |
| 2026-12-03 | v36 | **可选奖励合并为 Options + 删除 AffixLinks（T196）** | `progression.xlsx` 的 `Relics`+`LevelUps`+`Equipments` 合并为 `Options`（Type 用新 `OptionType` 标签轴、Rarity 复用 Rarity 轴；Weight/GrantWeaponId/Affixes 条件必填，schema 4）；`AffixLinks` 删除；运行期三字典按 Type 分派、`TryGet*` API 不变，装备面板显示 Rarity。validator/build/test/编辑器 selftest/守卫全绿 | `data/excel/{progression,combat,l10n}.xlsx`、`scripts/data/Content/**`、`scripts/core/Content/TagFamily.cs`、`scripts/host/ui/EquipmentPanel.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/**` |
| 2026-12-03 | v35 | **角色表合并为 Actors + 数值包按域必填（T195）** | `characters.xlsx` 的 `Characters`+`Assemblies`+`VariantAssembly` 合并为 `Actors`（23 列，schema 9；`Group` 隐式装配、`Modules` 为并集）；运行期 `FillActors` 一行同时注册定义/装配/变体，`Assemblies` API 不变；校验器 StatPacks 固定面改为 `(Kind, Layer)` 域必填集（唯一声明点在校验器）。validator/build/test/编辑器 selftest/守卫全绿 | `data/excel/characters.xlsx`、`scripts/data/**`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v34 | **ArtPacks 四字段：击中/销毁 + ImpactEffect 迁移（T198）** | `ArtPacks` 新增 `HitVisual`/`DeathVisual`（→ `Effects.Id`，schema 6→7），删除 `Weapons.EffectRef/ImpactEffect`；命中特效唯一来源 = 发射方 ArtPack（有弹体看子弹包、近战/即时看武器包）；子弹销毁按自身 DeathVisual；人物/怪物受击/死亡由 `ActorFxDirector` 按自身 ArtPack 播放。新增 `ArtPackContract` 进 `ContentIndex`，`ViewAppearance.ArtPackSlot`（-1 哨兵）。**验证**：validator 2921 项、build 0/0、test **700/700**、守卫 errors=0 | `data/excel/combat.xlsx`、`scripts/core/Content/**`、`scripts/data/**`、`scripts/combat/**`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/**`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v33 | **子弹表收缩：Projectiles 只留 9 列（T194）** | `Projectiles` 收缩为 `Id/ObjectId/Motion/Speed/Radius/Lifetime/Damage/Pierce/Note`，删除 `HitPolicy/OnExpire/Bounce/Gravity/HomingTurn/OnHit*/OnExpire*/MaxChainDepth` 与 T200/T201 新增的 `BounceRadius/AreaRadius/AreaDamageScale`（schema 5→6）；`Weapons.Bounce` 死列删除。运行期删除 `ProjectileHitPolicy`/`ProjectileDeath` 枚举与契约字段、`AreaDamage`/`ProjectileTargeting`、`EcsObjectFactory.TrySpawnDeath`、`ContentBinder.SynthesizeLegacyDeathAffixes`；命中恢复「打中一次 → 按 Pierce 配额继续或结束」，T190 的穿透耗尽销毁保留。**验证**：validator 2916 项、build 0/0、test **692/692**、守卫 errors=0。详见 `ARCHITECTURE.md` §26.9/§26.15 | `data/excel/{combat,l10n}.xlsx`、`scripts/core/Content/*.cs`、`scripts/combat/**`、`scripts/data/Content/ContentBinder.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v32 | **弹道目标锁：阵亡重选与移动目标提前量（T201）** | `ProjectileMotion` 新增 `Team`（发射阵营快照）、`LockedTarget`（显式 `Entity.None`）、`BounceCommitted`（Bounce 首中后才进入跟踪）；新增 `ProjectileTargeting` 作为目标有效性唯一判据（活 / 未死 / 有 `IncomingDamage` / 非无敌 / 敌对）与提前量瞄准（目标 `Velocity × 距离/弹速`）。`ProjectileMotionSystem.UpdateTargetLock` 每步用 `IncomingDamage+Team+Transform3+DeathState` 四列扫描：锁定目标阵亡/失效时在 `BounceRadius`（Homing 无限）内重选最近有效目标，无备选则清锁沿原方向继续（不追尸体、不立即死亡）；Bounce 即时跟踪，Homing 仍受 `HomingTurnDegrees` 限速。**验证**：build 0/0、test **717/717**（新增 10 例）、守卫 errors=0。详见 `ARCHITECTURE.md` §26.16 | `scripts/combat/ProjectileTargeting.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/combat/HitDetectionSystem.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`tests/Combat/{ProjectileTargetingTests,HitPolicyTests,ProjectileMotionTests}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v31 | **弹道命中策略运行期结算（T200）** | `ProjectileHitPolicy` 八成员首次全部有执行分支：`Single` / `Pierce` / `Bounce`（命中后折向 `BounceRadius` 内最近的其他敌对目标）/ `Splash` / `Explode` / `Chain` / `Return` / `Ignore`，`ConsumeHit` 的 `default` 直接抛异常。数据侧 `combat.xlsx/Projectiles` 新增 `BounceRadius` / `AreaRadius` / `AreaDamageScale`（schema 4→5），并新增演示内容 `bullet_bounce` + `proj_bullet_bounce`（Bounce=3 / 8m）；范围伤害统一走新增的 `AreaDamageBuffer` + `AreaDamageSystem`（Splash/Explode/Chain 唯一展开点，排命中之后、结算之前），改向由命中系统请求、`ProjectileMotionSystem` 落成 `Velocity` + `Rotation`。**验证**：build 0/0、test **709/709**、校验 3022 项、守卫 errors=0。详见 `ARCHITECTURE.md` §26.15 | `scripts/combat/HitPolicy/AreaDamage.cs`、`scripts/combat/HitDetectionSystem.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/core/Content/ProjectileContract.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/host/CharacterSession.cs`、`data/excel/*.xlsx`、`tools/data_pipeline/*.py`、`tests/Combat/HitPolicyTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v30 | **灰盒四假人 + 装备界面 + 编辑器热更（T175–T178）** | 用户三件事：① **灰盒 4 个假人正方形站位**——`TrainingRoomScene` 抽出 `SpawnDummyAt/DummySpawnPoint`，`GreyboxArenaScene` 以 `DummyOffsetCells*0.5` 为半边长投 4 个 `test_dummy`，自检 `actors=5/5 monsters=4/4`；② **装备界面（Tab）**——装备 / 遗物 / 升级选项 / 被动技能四分区，全部按 `progression` 内容表生成，装备可穿/卸、遗物可获得、升级可选、被动显示生效状态与 `DamageMul`；底层新增 `ProgressionRunState`（零 Godot）+ `CharacterSession.TryEquip/Unequip/AddRelic/ChooseLevelUp`，词条整体替换、装备/卸下走 `WeaponState.HasPendingSwap`；③ **预设编辑器保存后热更**——保存成功（校验+生成 exit 0）后原子写 `data/generated/.reload-stamp`，游戏侧 `ContentReloadWatcher` 每 0.5s 轮询并重载当前场景（不原地重建内容集、不轮询 JSON mtime）。验证：build 0/0、test 695/695、守卫 errors=0；`ARCHITECTURE.md` 新增 §14.12.9 / §58 热更段 / §63。 | `scripts/host/{ProgressionRunState,ContentReloadWatcher}.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/ui/EquipmentPanel.cs`、`scripts/data/CharacterContentSet.cs`、`scripts/core/Content/ContentReloadStamp.cs`、`scripts/host/debug/{GreyboxArenaScene,TrainingRoomScene}.cs`、`scripts/host/DungeonGameScene.cs`、`tools/preset_editor/model.py`、`tests/Host/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v46 | **本轮字段清洗续篇：武器相位复位 / 击退单链 / 删除死字段（T213）** | `WeaponTriggerSystem` 每帧把 `WeaponState.Phase == Active` 归 `Idle`（`Active` 是当帧标记，修掉单发武器打一发后卡死）；`HitRecord.Knockback` 由攻方写、`DamageResolutionSystem` 用 `KnockbackFormula.Impulse` 统一换算成 `IncomingDamage.LastKnockbackImpulse`（近战/派生子弹同一条链）；删除 `VisualPackSpec.TintHex`、`ArtPackContract.ModelPath/Scale/AnimClips`、`ProjectileMotion.PierceLeft/PierceSpent`。build 0/0、test **612/612**、守卫 errors=0 | `scripts/combat/**`、`scripts/skill/WeaponTriggerSystem.cs`、`scripts/core/Content/ArtPackContract.cs`、`scripts/data/**`、`scripts/host/CharacterSession.cs`、`tests/Combat/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v47 | **死系统收尾：顿帧震屏 / 法力链 / 孤儿文件 / 两条数值接线（T214）** | 删除顿帧震屏整条死管线（`CombatFeedbackState`、`HitStopMs`/`ShakeIntensity` 三层载荷、相机 shake、冻结插值），保留闪白与击退；删除法力链（`Mana` 组件/`ManaRegenSystem`/装配注册/HUD 颜色）；删除零引用 `CastRequest.cs`、`CoreText.cs`、`DamageType.IsElemental`；`StatId.MoveSpeedMul` 接进 `MoveAimSystem`，`StatId.Damage` 作为平坦攻击力接进三处武器伤害入口。build 0/0、test **606/606**、守卫 errors=0 | `scripts/core/**`、`scripts/combat/**`、`scripts/actor/**`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/**`、`scripts/ui/CharacterHudSkin.cs`、`scenes/ui/character_hud_skin.tres`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v48 | **技能 = 词条 + 视觉；人物/武器可挂载（T208）** | `characters.xlsx` 新增 `Skills` 表（`Id/DisplayKey/Affixes/Vfx/Note`），`SkillLoads` 收缩为 `LoadoutId/Slot/SkillId/CooldownSeconds`；`Weapons` 新增 `SkillLoadout/MagazineSize`；`AffixAction` 增 `Reload/WeaponAttack/Dash/SwapWeapon`、`AffixTrigger.OnCast`、`AffixOwnerKind.Skill`；运行期只剩 `AffixSkill`（词条施放 + Vfx），`Kind/NullSkill` 下线；武器技能包按槽覆盖人物技能包，装备变更后重建；`Reload` 有单测。validator 1029、build 0/0、test **593/593**、守卫 errors=0 | `data/excel/*.xlsx`、`scripts/core/Content/**`、`scripts/data/**`、`scripts/skill/AffixSkill.cs`、`scripts/host/composition/**`、`scripts/host/CharacterSession.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/combat/Affix/AffixActionExecutor.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/**` |
| 2026-12-03 | v49 | **外观选择与表现修复（T218/T219）** | ① **编辑器素材下拉**：`ArtPacks.ModelPath` 改为下拉，候选 = 磁盘上的 `assets/models/*.glb`；选项与当前值由浏览器端 three.js 实时渲染缩略图（`static/thumbs.js`，three.js 0.160.0 离线 vendored 到 `static/vendor/`），模型经新增 `GET /assets/...` 回传（仅 `assets/` 内、仅 `.glb/.gltf/.bin/.png`，越界 404）。② **三角占位**：新增 `ActorBodyShape.None`，特效注册传 `None`——无模型特效不再回落三角棱柱，`vp_none` 真正隐形；角色/子弹/敌人仍走箭头回退。③ **假人动画**：`vp_dummy` 的 `AnimClips` 补齐为与 `lit_test_hero` 相同映射，`CharacterContentSet` 兜底同步，idle/walk/hurt/dead 可解析。validator 1031、build 0/0、test 593/593、守卫 errors=0 | `scripts/host/{GameViewOptions.cs,CharacterSession.cs,view/ActorViewDirector.cs}`、`scripts/data/CharacterContentSet.cs`、`data/excel/combat.xlsx`、`tools/data_pipeline/gen_combat_xlsx.py`、`tools/preset_editor/**`、`tests/Content/Data/VisualPackModelWiringTests.cs`、`docs/architecture/{ARCHITECTURE.md,PRESET_EDITOR.md}` |
| 2026-12-03 | v50 | **实体页外观字段统一（T220）** | 人物/怪物/武器/子弹的实体页共用 `entity._art_pack_fields`，把引用的 `combat/ArtPacks` 行展开成完整外观字段（模型路径/缩放/动画片段映射/击中特效/销毁·死亡特效/备注），外键保留用于切换外观包；`entity_selftest` 新增「引用非空外观包却没展开外观字段」漂移断言；共享行徽章改为具名「同源：…」。编辑器 selftest 全 ok、validator 1031；C# 未改（沿用 build 0/0 / test 593/593 / 守卫 errors=0） | `tools/preset_editor/entity.py`、`tools/preset_editor/static/app.js`、`tools/preset_editor/README.md`、`docs/architecture/{ARCHITECTURE.md,PRESET_EDITOR.md}` |
| 2026-12-03 | v51 | **动作归技能、词条只收可设数值（T221）** | 用户裁定「换弹/射击/冲刺/切枪是技能动作，不是词条；词条只收能设数值的东西」。① `characters.xlsx/Skills` 新增 `Action` 枚举列（`None/WeaponAttack/Dash/SwapWeapon/Reload`，schema 12→13），`progression.xlsx/Affixes` 删掉 `affix_skill_*` 四条动作词条、新增 `affix_magazine_plus`（`MagazineSizeAdd +10`）。② `AffixAction` 收缩回 `SpawnProjectile/Heal/Knockback/ModifyStat`；`AffixSkill` 改为「动作 → 词条 → 视觉」，新增 `ReloadSkill`。③ 新增 `StatId.MagazineSizeAdd`（数值包固定面 15→16）与 `WeaponMagazine.Capacity`，**删除缓存的 `WeaponState.AmmoMax`**（容量现算）。validator **1040**、build 0/0、test **594/594**、守卫 errors=0 | `data/excel/*.xlsx`、`scripts/**`、`tools/data_pipeline/**`、`tests/**`、`docs/architecture/**` |
| 2026-12-04 | v52 | **系统预设：震屏参数数据化 + 编辑器新页（T229/T230）** | `config/system_presets.json` 成为屏幕震动参数真源（软失败 + 逐字段回退 + 警告），运行期在 `CharacterSession` 构造时覆盖 `GameViewOptions`（优先级 系统预设 > .tres > 代码默认）；默认震感下调（幅度 0.05m / 上限 0.15m / 0.14s / 16Hz）；预设编辑器新增「系统预设」页（第八类页签），原子保存 + 范围校验 + 失败逐字节还原；build 0/0、test 621/621、守卫 errors=0、编辑器 selftest `system=ok` | `config/system_presets.json`、`scripts/core/Feedback/SystemPresetConfig.cs`、`scripts/host/{SystemPresetLoader,GameViewOptions,CharacterSession}.cs`、`tests/Config/SystemPresetTests.cs`、`tools/preset_editor/{system,categories,server,model}.py`、`tools/preset_editor/static/app.js`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md`、`AGENTS.md` |
| 2026-12-04 | v53 | **震屏手感重做：trauma 模型 + 噪声扰动（T232）** | 每次命中累积 trauma（伤害归一化 × traumaPerHit，暴击叠乘）并每秒衰减；幅度 = maxAmp × trauma²（上限 0.15m）；三层不成整数比正弦噪声 + 每次触发随机相位/±25% 抖动 + 40ms 节流，基频 8.5Hz；参数改为 `config/system_presets.json` 10 项并同步编辑器；修复状态机 Tick 被相机分支吞掉的假零；build 0/0、test 632/632、守卫 errors=0、探针 shakePeak=0.108 ok=True | `scripts/core/Feedback/{ScreenShakeStyles,SystemPresetConfig}.cs`、`scripts/host/view/ScreenShakeState.cs`、`scripts/host/{GameViewOptions,CharacterSession}.cs`、`config/system_presets.json`、`tests/Feedback/ScreenShakeStyleTests.cs`、`tests/Config/SystemPresetTests.cs`、`tools/preset_editor/system.py`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md`、`AGENTS.md` |

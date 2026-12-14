---
name: drive-task
description: 输入需求后自动拆解为 3~7 个可独立验收的任务、写入 docs/tasks.md（由 tools/tasks.py 生成）并申领第一个开始执行。用法：/drive-task <需求描述>。拆解、排期、看板、开工、验收、合并、推送的完整闭环（当前 Ubuntu 24.04 / bash + git）；有「人工检验点」的改动（人物/场景/手感等）合并后 push origin main，再交人验。
---

# /drive-task · 需求驱动开工

用户输入：`/drive-task <需求描述>`

配套：`session-workflow`（worktree 与合并）、`AGENTS.md`（入口契约）、`docs/rules/07`（收工定义）。

## 硬规则（违反即停下上报）

0. **不在 main 上开工**。每个任务通过 `session-workflow` 开独立 worktree；一个任务一个 worktree。
1. **看板是唯一任务真源**：`docs/tasks.md` 由 `tools/tasks.py` 从 `docs/tasks/<ID>.md` 生成，**禁止手改**；拆出来的任务必须先 `tasks.py add` 再动手；
   没有验收标准的任务视为非法任务，不得申领。
2. **开工前读入口，不通读代码**：`AGENTS.md` → `docs/architecture/ARCHITECTURE.md` 相关章节 →
   本次对应的 `docs/rules/NN-*.md`；玩法改动另读 `docs/architecture/ECS.md` 的 J1~J7。
3. **一个任务一次只申领一个**，做完（含合并、推送、停 worktree）再申领下一个；
   不许并行开两条任务分支抢同一批文件。
4. **团队模式：主会话只协调、不碰细节（见文末 G2）**。代码内容交给 `deepseek-coder`，
   需求分析/定位交给 `Explore`、方案评审交给子 agent，编译/测试派 `verify-green`，
   长日志派 `log-analyzer`，git 操作可派 `git-ops`；主会话只派单、汇总、汇报，
   不得自己读代码分析、审 diff 或代写。
5. **能自动核验的不推给人**：命令可判定、脚本可断言、编译/测试、diff 范围、数据校验 →
   agent 自己跑，把命令与原始输出贴进回报，不占人工检验点。
6. **人工检验点只写最终效果**：在哪个界面 → 做什么 → 肉眼看到什么。
   禁止写类名、函数名、文件路径、命令、提交号；需要懂实现才能判断的项，改写成自动项或删掉。
7. **需要人给结论的改动，先合入 main 并推送，再交人验**：
   人验的结论必须对应 main 上一个提交，不许让人去验只存在于 worktree / `session/*` 分支上的东西。
   交付顺序固定：`merge --no-ff 回 main → git push origin main`（历史 `./tools/publish_and_build.sh`
   会额外做 Windows 检出拉取与编译，当前 Ubuntu 环境不适用）；
   推送失败就停下如实上报，不许强推。
8. **每次触发 `/drive-task`，先拉取最新代码**：第一条命令是
   `git fetch origin && git pull --rebase origin main`。拉取失败（离线 / 冲突）就**停下如实上报**，
   禁止在过期的 main 上开工；worktree 必须从**刚拉过的** main 建出。

## 步骤

### 1. 定位上下文（定点读取，禁止整包通读）

- `AGENTS.md` §0 / §1 / §2 / §7
- `ARCHITECTURE.md` 的相关章节（先看 §0 一页速览，再按需读章节）
- 本任务对应的 `docs/rules/`；玩法逻辑加读 `ECS.md`
- 数据改动先确认 `data/excel/` 真源与生成链路（规则4）

### 2. 拆解（3~7 个可独立验收的任务）

每个任务写清：

- **ID**：`T1`、`T2`…（同日/同需求内唯一；跨需求接续编号）
- **标题**
- **验收标准**：一条，可执行、可判定（「跑 X 得到 Y」「HUD 显示 Z」「测试 N 通过」）
- **来源**：ARCHITECTURE 章节号 / rules / 用户原话要点
- **依赖**：阻塞关系（无则留空）

拆不动的地方不要猜：只拆能拆的，剩余写进任务描述并问用户一次。

### 3. 写看板（只走脚本，禁止手改）

看板与任务详情由 `tools/tasks.py` 维护（复刻 god-paint）：每个任务一个 `docs/tasks/<ID>.md`，
`docs/tasks.md` 是生成物。**不要**直接编辑这两个地方的任何文件。

```bash
python3 tools/tasks.py add --id T123 --title "标题" --accept "一条可执行、可判定的标准" \
    --link "ARCHITECTURE §x / 用户原话" --status todo
python3 tools/tasks.py claim T123 --owner <会话名>      # todo → doing
python3 tools/tasks.py list [--status todo]             # 还剩什么
python3 tools/tasks.py show T123                        # 详情全文
python3 tools/tasks.py set T123 --status review         # 合并后待人验
python3 tools/tasks.py set T123 --status done           # 人验通过
```

- 状态只用：`todo` / `doing` / `review` / `done`（看板按此排序，done 沉底）。
- 脚本不碰 git：改动随任务在 worktree 内提交、合并。
- 看板改动不要手改，也**不要**在 main 上直接跑脚本。

### 4. 确认并申领

把拆解结果原样贴给用户（ID / 标题 / 验收 / 依赖），然后按
**依赖顺序 → 优先级 → ID 字典序**选第一个，状态改 `doing`。

### 5. 开工（先拉最新代码，再开 worktree）

```bash
git pull --rebase origin main      # ← 每次 /drive-task 必做；拉不到就停下上报
git worktree add ../.worktrees/<会话名> -b session/<会话名> main
cd ../.worktrees/<会话名>
```

（当前 Ubuntu 24.04：上述即标准流程；`tools/session.ps1` 是遗留 PowerShell 包装，当前未安装 pwsh。
工作目录名与分支名建议带任务 ID。）

实现分工：

| 要做的事 | 交给谁 |
|---|---|
| 写/改代码、测试用例、重构 | `deepseek-coder`（给绝对路径 + 工作目录） |
| 编译 / 跑测试 / 装机验证 | `verify-green` |
| 长日志 / 崩溃栈 / CI 输出 | `log-analyzer` |
| 提交 / 合并 / 推送 / 分支 | `git-ops` |
| 代码 ↔ 文档漂移核对 | `doc-verifier` |

主会话职责：派单、收集子 agent 结论、向用户汇报；定位、`git diff` 落点核对、
语法/编译/测试的分层判断都由对应子 agent 完成并给出证据。
语法自检通过 ≠ 编译通过 ≠ 测试通过，三者分开报告。

### 6. 收工（规则7 DoD）

在 worktree 内：

```bash
dotnet build
pwsh -File tools/check_architecture.ps1        # 遗留 PowerShell；当前 Ubuntu 未安装 pwsh，迁移待补齐
dotnet test tests/BiuBiuOrigin.Tests.csproj
```

> 当前 Ubuntu 24.04 开发机**尚未安装 dotnet / Godot / pwsh**（迁移待补齐）；命令与路径按 Linux 写法给出，
> 工具补齐后可直接执行。

- 覆盖更新 `docs/architecture/ARCHITECTURE.md` 相关章节 + §11 变更日志追加一行 + 刷新文件头时间戳。
- 数据改动：改 Excel 后重新生成，禁止手改 `data/generated/`。
- 逐文件暂存，提交信息前缀 = 会话名。

### 7. 合并 + 推送 + 停工作区

```bash
# 在 worktree 内：先跑测试门禁，再 rebase 合回 main
dotnet test tests/BiuBiuOrigin.Tests.csproj
git fetch origin && git rebase origin/main
git switch main && git merge --no-ff session/<会话名>
git worktree remove ../.worktrees/<会话名> && git branch -d session/<会话名>
# 回 main 复跑 dotnet build（+ 守卫，pwsh 补齐后）
```

**有「人工检验点」的改动（人物/场景/手感等要看效果）→ 合并后推送，交人验**：

```bash
# 在 main 项目根
git push origin main
```

- 顺序固定：**先合 main → 推送 → 才请人验**。人验的对象只能是 main 上的提交。
- `tools/publish_and_build.sh`（push → Windows 检出 pull → Windows 编译）是**历史流程**，当前 Ubuntu 环境不适用。
- 推送失败：停下如实上报；禁止强推。

看板状态：先 `python3 tools/tasks.py set <ID> --status review`；全部检验点通过后 `set <ID> --status done`。
**没有人工检验点的任务**，自动核验通过即可置 `done`，不必停下等人。

### 8. 回报（固定格式）

1. 任务 ID / 标题 / 最终状态
2. **自动核验证据**：逐条「命令 → 实际输出 / 退出码」
3. **人工检验点表**（仅当存在必须人判断的项）：

   | # | 检验点（在哪点、做什么） | 预期结果 | 人工结果 |
   |---|---|---|---|
   | 1 | … | … | ☐ |

4. main 上的提交号
5. **人工核验交付证据**（有人工检验点时必填）：推送结果 + `git log --oneline -1 origin/main`
   （应等于第 4 项的提交号；失败则写失败原因）
6. 改动文件清单 + `git status --short`（应为空）
7. 未执行项如实写「未执行」及原因

## 失败处理

| 情况 | 做法 |
|---|---|
| 文档里查不到该功能点 | 不猜；回用户确认是新增功能还是文档缺漏 |
| 验收标准写不出可判定形式 | 拆到能拆的为止，剩余问用户一次 |
| `deepseek-coder` 回报改了但不通过编译 | 派 `verify-green` 拿根因，再派 `deepseek-coder` 修；不许主线代写 |
| 测试红 | 只回该任务修；不许带红合并、不许 `-SkipTests` 绕过 |
| 人工检验点存在且未回填 | 不许自判 `done`，停下等人 |
| 检验点失败 | 回该任务修复并重走第 6~8 步；不许开下一个任务 |
| 需求涉及数值 | 先改 `data/excel/` 真源再生成；代码里出现数值 = 违规 |
| 改动跨多个任务 | 拆开；一个任务一个 worktree，共享文件逐文件暂存 |

## 全局运行规则（2026-12-14 起，优先级最高）

> 本节与上文任何条款冲突时，以本节为准（尤其覆盖「主线职责」「停下等人工回填」「不要用 AVD 掩盖」等旧表述）。

### G1 无人值守时段：自行裁定

- 无人值守时段：每日 **12:00–14:00**、**21:30–次日 09:00**（本机本地时间，当前 UTC+8）。
- 时段内所有任务由 agent **自行裁定**推进，不得因等待用户确认、人工回填或人工检验点而停工：
  - 能自动判定的验收（编译、测试、断言、日志、diff、LSP）→ agent 直接跑、直接下结论；
  - 必须人眼判断的项 → 按现有证据自行给出「agent 裁定结论」，同时在回报中标记
    「待人工复核（无人值守）」，继续推进后续任务，不阻塞；
  - 看板状态可继续流转；需要人工确认才能 `done` 的，可先按自有证据置 `done` 并记录待复核，
    或在下一个有人时段开始时补交人工复核清单。
- 时段外恢复「停下等人工回填」的原有节奏；跨时段时，在回报里单独列出
  「无人值守自行裁定清单」：做了什么、依据是什么、哪些结论待人工复核。
- **自行裁定不等于放宽红线**：禁止 force-push 基线、禁止绕过测试门、禁止手改看板、
  禁止伪造证据等硬规则继续有效；拿不准且无法自动验证的高风险操作（删除数据、改公共分支等）
  仍按失败处理表停下记录，等有人时段再处理。

### G2 团队模式：主会话只协调与汇报

- **任何需求都必须使用团队模式（多 agent 协作）交付**，不接受单 agent 串行包办。
- 主会话**禁止参与任何细节工作**：技术性需求分析（可行性/方案/影响面）、代码定位、方案评审、写码、测试、代码评审、
  diff 复核，全部派给子 agent；需要更多算力时由子 agent 再派孙 agent（子孙 agent 同样适用）。
- 主会话只做三件事：
  1. 编排会话：拆解需求为可派发的任务，选择并派出子 agent，等待/汇总它们的结论；
  2. 调度看板：按本技能流程调用 `tools/tasks.py`（纯记录/状态流转，不做技术判断）；
  3. 向用户汇报最终结果：任务状态、证据链接、阻塞项、待人工复核项。
- 主会话**不得**自己读代码做分析、不得自己写/改代码、不得自己跑编译测试、不得自己审 diff。
  子 agent 结论互相矛盾或证据不足时，派新的子 agent 复核，而不是主会话下场裁决。
- 每个子 agent 的派单必须写明：绝对路径/工作目录、任务目标、验收标准、禁止事项，
  并要求回报「做了什么 + 证据（命令与输出 / 文件:行号）+ 结论 + 遗留项」。

### G3 天工台同步：先合并，再同步

- 与天工台关联的任务，本地看板与远端天工台**必须同步**，不允许只留本地。
- **先合并再同步**：按「需求 / 任务线」粒度建任务，拆出的子步骤写进同一任务的
  验收清单 / 描述 / 记录，**不要**为每个子步骤单独建任务、单独推天工台；
  禁止在远端看板制造巨量细碎任务。
- 同一需求只对应一个天工台工作项；发现远端已有重复项时，合并到保留项并关闭/标注重复，
  不再新增。
- 同步入口优先用项目既有机制（如本仓库已有的 `tools/tasks.py sync`、天工台 MCP 工作项工具；以本仓库实际存在的入口为准）；
  同步失败按项目既有策略记录 pending 并**在最终回报中如实列出**，不得静默丢弃或谎报已同步。
- 远端标题/状态以合并后的本地任务为准，避免同一需求出现多条重复远端任务。

### G4 安装测试：真机或 AVD 均可

- 安装测试支持 **真机** 与 **AVD（模拟器）** 两种方式，按可用性选择，不得因没有真机而阻塞任务。
- 选择顺序：真机空闲 → 优先真机；真机被占用 / 不可用 / 无人值守时段 → 用 AVD；
  两者都不可用才停下上报，并写清卡点。
- 回报中必须注明本次验证的设备类型：`真机 <型号>` 或 `AVD <名称>`；
  AVD 的结论不得冒充真机结论，涉及触控/性能/厂商 ROM 差异的项要注明「模拟器结论」。
- 安装入口仍走项目既有脚本/命令；AVD 场景下同样使用项目部署入口指向模拟器设备。
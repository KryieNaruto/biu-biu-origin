---
name: session-workflow
description: 开工 / 提交 / 合并 / 推送前必读。本工程唯一主干是 main，每个任务必须开独立 git worktree（../.worktrees/<会话名>，分支 session/<会话名>），禁止在 main 上直接改；收工顺序 commit → 测试门禁 → merge --no-ff 回 main → main 复跑 → 清理 worktree → push。当前环境为 Ubuntu 24.04，命令以 bash + git 原生为准（遗留 PowerShell/session.ps1 流程仅作等价说明）。用户说「开工、继续做、提交、合并、推送、发版」时触发。
---

# 会话工作流：main 唯一主干 + worktree 隔离

**触发**：任何要改文件的任务开始前；用户说「提交」「合并」「推送」「发版」。

> 规则全文：`docs/rules/08-parallel-sessions.md` §2.0（M1~M6）。本技能是它的可执行摘要，冲突以规则文档为准。

## 分支表（只有这两层，别发明新拓扑）

| 分支 | 放什么 |
|---|---|
| `main` | **唯一主干**，只接合并提交；禁止直接提交源码 |
| `session/<会话名>` | 每个任务一条，检出在 `../.worktrees/<会话名>/` |

- 没有 `dev_*` / `v_*` / `feat/*` / 长期开发分支。
- 一个任务一个 worktree，任务做完即合并并删除；**不攒分支**。
- 命名：小写连字符，能一眼看出任务，如 `skill-takeover`、`dungeon-regen-fix`。

## 硬规则（违反即打回）

1. **M1 每个任务开新 worktree**：本任务的所有文件改动只能落在 `../.worktrees/<会话名>/` 内。
2. **M2 禁止在 main 上直接改**：主工作树的 `git status` 不得出现本任务的未提交改动；「先改完再补 worktree」违规。
3. **M3 做完必须合回 main**：走完 `commit → 测试门禁 → merge --no-ff → main 复跑 → 清理 worktree`；停在 `session/*` 上不合 = 未完成。
4. **M4 禁止 `git add -A`**：共享文件（`AGENTS.md`、`docs/architecture/ARCHITECTURE.md`、`docs/rules/**`、`data/excel/*.xlsx`、`config/architecture-rules.json`）必须逐文件暂存并复核 diff，只提交属于本任务的部分。
5. **M6 测试门禁在合并前**：在 worktree 内跑 `dotnet test tests/BiuBiuOrigin.Tests.csproj`，红则**禁止合并**，`main` 一个字节都不动。（遗留 `tools/session.ps1 finish` 的 `[2/5]` 步骤做同一件事，测试不过 `exit 9`。）
6. **禁止 `git push --force` 到 main**；禁止删除未合并的会话分支。

## 标准流程（Ubuntu 24.04 / bash + git）

> 2026-12-11 起当前环境为 Ubuntu 24.04。下列 bash + git 命令是**当前规范流程**；`tools/session.ps1` 为遗留 PowerShell（需 pwsh，当前未安装），仅在装有 PowerShell 的旧环境可用。

```bash
# ① 在项目根（main）开会话
git worktree add ../.worktrees/<会话名> -b session/<会话名> main

# ② 进入 worktree，之后所有读写 / 编译 / 守卫都在这里
cd ../.worktrees/<会话名>

# ③ 收工自检（规则7 + 规则3）
dotnet build                                          # dotnet 当前未安装（迁移待补齐）
pwsh -File tools/check_architecture.ps1               # 遗留 PowerShell，需 pwsh（当前未安装）
dotnet test tests/BiuBiuOrigin.Tests.csproj           # 合并前必须全绿；当前 dotnet 未安装
python3 tools/tasks.py set <ID> --status review       # 任务状态只走脚本，不手改看板
# 覆盖更新 docs/architecture/ARCHITECTURE.md + 追加变更日志一行

# ④ 逐文件暂存后提交（不要 git add -A）
git add <逐文件>
git commit -m "<会话名>: <一句话说清改了什么>"

# ⑤ 合并回 main（合并前测试必须全绿 = M6 门禁）
# 先在会话 worktree 内 rebase 到最新 main
git fetch origin && git rebase origin/main            # main 前进过才需要
# 再回项目根合并
cd <项目根>
git merge --no-ff session/<会话名>

# ⑥ 回项目根复跑构建与守卫，确认 merge 没引入新问题
dotnet build
pwsh -File tools/check_architecture.ps1

# ⑦ 清理 worktree 与分支
git worktree remove ../.worktrees/<会话名>
git branch -d session/<会话名>

# ⑧ 推送到远端（需要人验或共享时）
git push origin main
```

- 测试门禁（M6）**在合并前**执行：worktree 内 `dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿才允许 `git merge`。当前 dotnet 未安装时，必须在回报里如实写「未执行测试」。
- 架构守卫**不随合并自动跑**（避免工具替人决定要不要 `-UpdateBaseline`），合并后的复跑必须由人/agent 执行。
- 纯文档会话可不跑测试，但须如实注明「未执行测试」；有代码改动的会话不许跳。
- worktree 名字已存在时 `git worktree add` 会失败；用 `git worktree list` 查看，不要换名重来。
- 遗留等价：`tools/session.ps1 start/commit/finish/stop`（PowerShell 5.1，需 pwsh）；它内部的测试门禁等价于上面的第 ⑤ 步。

## 人工核验交付（当前 Ubuntu：合并后推送）

**触发条件**：本任务有「人工检验点」（例如人物/场景做完要人看效果），或用户说「完成后推送」。

顺序固定，缺一不可：

1. 先合入 `main`（`git merge --no-ff`）。
2. 确认测试门禁：合并前已在 worktree 内跑过 `dotnet test tests/BiuBiuOrigin.Tests.csproj`（当前 dotnet 未安装则如实注明「未执行」）。
3. 在 **main 项目根**推送：
   ```bash
   git fetch origin && git rebase origin/main   # 如落后
   git push origin main
   ```
   人验对象是 **main 上的提交**：推送后用 `git log --oneline -1` 回报目标提交。

> **遗留流程**：`./tools/publish_and_build.sh` 会 `git push origin main` → Windows 检出 `pull --ff-only` → Windows 侧 `dotnet build`，默认 Windows 路径 `E:\workspace\myspace\godot_game\biu-biu-origin`。当前开发机已迁到 Ubuntu、无 Windows 检出与 dotnet，该脚本的 Windows 拉取/编译阶段**不适用**，保留仅作历史记录；如需继续用它，必须先有可用的 Windows 构建机与 `dotnet`。

**硬约束**：

- 人验的对象必须是 **main 上的提交**。禁止让人去验 worktree / `session/*` 分支。
- 推送失败（网络 / 认证 / 远端分叉）：**停下如实上报**，禁止 `push --force`。
- 推送前确认 push URL 也是代理（见「常见坑」的 `Operation too slow` 一行）；fetch 走代理、push 走直连是默认坑。

## Ubuntu 原生命令（当前标准流程）

上面的「标准流程」就是 Ubuntu 24.04 的规范流程，核心 git 操作速查：

```bash
cd <repo-root>
git worktree add ../.worktrees/<会话名> -b session/<会话名> main
cd ../.worktrees/<会话名>
# …本任务所有改动…

git add <逐文件>
git commit -m "<会话名>: <一句话>"
dotnet test tests/BiuBiuOrigin.Tests.csproj          # 合并前门禁；dotnet 当前未安装
git fetch origin && git rebase origin/main           # 在 worktree 内 rebase；main 前进过才需要
cd <repo-root>
git merge --no-ff session/<会话名>
# 复跑构建 / 守卫（dotnet 当前未安装则如实上报）
git worktree remove ../.worktrees/<会话名>
git branch -d session/<会话名>
git push origin main                                  # 有远端/人验需求时
```

- 无法跑 `dotnet build` / 架构守卫 / `dotnet test` 时，**如实上报「未执行」**；不许把未跑写成通过。当前 dotnet、pwsh 均未安装，架构守卫尚无 bash 等价。
- 无代码改动的纯文档任务可不跑测试，但仍应在环境具备时跑架构守卫。

## 常见坑

| 症状 | 处理 |
|---|---|
| 在 main 上 `git status` 有本任务改动 | 违规。先把改动移到 worktree 再继续，不要在 main 上提交 |
| `finish` 在 `[2/5]` 失败 (`exit 9`) | 测试红。回 worktree 修，不许 `-SkipTests` 绕过 |
| `rebase` 冲突 | 在 `session/*` 上解决；复杂冲突 `git rebase --abort` 停下上报，不要瞎选一边 |
| `start` 报会话已存在 | 用 `status` / `list` 查看，复用或 `stop` 后再建，不要换名 |
| 共享文件被别的会话改过 | 逐文件 `git add` + `git diff --cached` 复核；不确定归属的改动留在工作区并上报 |
| 推送被拒 | 先 `git fetch origin && git rebase origin/main`，再推；**禁止强推 main** |
| `push` 报 `Operation too slow` / `GnuTLS recv error (-110)` | 本网络**直连 github.com 不可用**（fetch 已走代理，push 若还是直连就会失败）。把 push URL 也指向代理：`git remote set-url --push origin https://gh-proxy.com/https://github.com/KryieNaruto/biu-biu-origin`，再 push。仍失败就停下如实上报 |
| 【遗留】Windows 侧 `pull` 报 `dubious ownership` | 仅旧 Windows 检出/`/mnt/e` 场景：`git -c safe.directory='*' -C <path>`。当前 Ubuntu 主检出通常不需要 |
| 【遗留】Windows 侧 `pull` 报 `index.lock: File exists` | 仅旧 Windows 检出场景：先确认没有 git 进程在跑，再重试；不要随手删锁 |
| 【遗留】Windows 侧 `pull` 报本地改动/分叉 | 仅旧 Windows 检出场景：停下如实上报，**禁止** `reset --hard` / `checkout -- .` 覆盖 |
| 有「人工检验点」却只合了 main 没推 | 违规。必须 push `main`，并回报 `git log --oneline -1` 证明目标提交；旧流程中再让 Windows 检出拉取到同一提交 |
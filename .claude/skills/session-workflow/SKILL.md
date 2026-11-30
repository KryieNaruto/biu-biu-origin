---
name: session-workflow
description: 开工 / 提交 / 合并 / 推送前必读。本工程唯一主干是 main，每个任务必须开独立 git worktree（../.worktrees/<会话名>，分支 session/<会话名>），禁止在 main 上直接改；收工顺序 commit → finish（内含测试门禁）→ main 复跑 → stop → **有「人工检验点」的改动自动 push 并让 Windows 侧检出拉取**。用户说「开工、继续做、提交、合并、推送、发版」时触发。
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
3. **M3 做完必须合回 main**：走完 `commit → finish → main 复跑 → stop`；停在 `session/*` 上不合 = 未完成。
4. **M4 禁止 `git add -A`**：共享文件（`AGENTS.md`、`docs/architecture/ARCHITECTURE.md`、`docs/rules/**`、`data/excel/*.xlsx`、`config/architecture-rules.json`）必须逐文件暂存并复核 diff，只提交属于本任务的部分。
5. **M6 测试门禁在合并前**：`finish` 的 `[2/5]` 会在 worktree 内跑 `dotnet test tests\BiuBiuOrigin.Tests.csproj`，红则 `exit 9`，`main` 一个字节都不动。
6. **禁止 `git push --force` 到 main**；禁止删除未合并的会话分支。

## 标准流程（Windows / PowerShell 5.1，项目规范环境）

```powershell
# ① 在项目根（main）开会话
.\tools\session.ps1 start -Name <会话名>

# ② 进入 worktree，之后所有读写 / 编译 / 守卫都在这里
cd ..\.worktrees\<会话名>

# ③ 收工自检（规则7 + 规则3）
dotnet build
.\tools\check_architecture.ps1
dotnet test tests\BiuBiuOrigin.Tests.csproj
# 覆盖更新 docs/architecture/ARCHITECTURE.md + 追加变更日志一行

# ④ 逐文件暂存后提交（不要 git add -A）
.\tools\session.ps1 commit -Name <会话名> -Message "<会话名>: <一句话说清改了什么>"

# ⑤ 合并回 main（内含变基 + 测试门禁）
.\tools\session.ps1 finish -Name <会话名>

# ⑥ 回项目根复跑构建与守卫，确认 merge 没引入新问题
cd ..\..
dotnet build
.\tools\check_architecture.ps1

# ⑦ 清理 worktree 与分支
.\tools\session.ps1 stop -Name <会话名>

# ⑧ 需要人工核验的改动（人物/场景/手感等要看效果）：合并 main 后**自动**推送
git push origin main

# ⑨ 让 Windows 侧检出拉取最新 main（人在 Windows 上开 Godot 验收）
git -c safe.directory='*' -C /mnt/e/workspace/myspace/godot_game/biu-biu-origin pull --ff-only
git -c safe.directory='*' -C /mnt/e/workspace/myspace/godot_game/biu-biu-origin log --oneline -1
```

- `finish` **只做本地合并，不推送**。
- `finish` **不跑架构守卫**（避免工具替人决定要不要 `-UpdateBaseline`），合并后的复跑必须由人/agent 执行。
- 纯文档会话才能用 `-SkipTests`，且输出会留下「合并未附带测试通过证据」的记录；有代码改动的会话不许跳。
- `start` 打印 worktree 绝对路径；名字已存在时拒绝创建，不要换名重来。

## 人工核验交付（自动推送 + Windows 侧拉取）

**触发条件**：本任务有「人工检验点」（例如人物/场景做完要人看效果），或用户说「完成后自动推送、Windows 侧拉取」。

顺序固定，缺一不可：

1. 先合入 `main`（`finish` 或 `git merge --no-ff`）。
2. `git push origin main` —— **不再等用户点名「推送」**；有检验点就必须推。
3. 拉取 Windows 侧检出，让人在 Windows 上开 Godot 验收：
   ```bash
   WIN_REPO=/mnt/e/workspace/myspace/godot_game/biu-biu-origin
   git -c safe.directory='*' -C "$WIN_REPO" pull --ff-only
   git -c safe.directory='*' -C "$WIN_REPO" log --oneline -1
   ```
   Windows 路径：`E:\workspace\myspace\godot_game\biu-biu-origin`。

**硬约束**：

- 人验的对象必须是 **main 上的提交**。禁止让人去验 worktree / `session/*` 分支。
- 推送前确认 push URL 也是代理（见「常见坑」的 `Operation too slow` 一行）；fetch 走代理、push 走直连是默认坑。
- 从 WSL 访问 `/mnt/e` 的仓库必须带 `-c safe.directory='*'`，否则 git 报 `dubious ownership`。
- 推送或拉取失败（网络 / 认证 / Windows 工作区有本地改动 / 分叉）：**停下如实上报**，
  禁止 `push --force`、禁止在 Windows 侧 `reset --hard` 或 `checkout -- .` 覆盖别人的改动。
- 拉取后回报里必须带上 Windows 检出的 `log --oneline -1`，证明确实停在目标提交。

## WSL / Linux 等价命令（本机无 PowerShell / dotnet 时）

本仓库主检出在 WSL 时，`tools/session.ps1` 跑不了。用等价的 git 操作，**不得因此在 main 上直接改**：

```bash
cd <repo-root>
git worktree add ../.worktrees/<会话名> -b session/<会话名> main
cd ../.worktrees/<会话名>
# …本任务所有改动…

git add <逐文件>
git commit -m "<会话名>: <一句话>"
git fetch origin && git rebase origin/main          # main 前进过才需要
cd <repo-root>
git merge --no-ff session/<会话名>
# 复跑构建 / 守卫（Windows 侧执行）
git worktree remove .worktrees/<会话名>
git branch -d session/<会话名>

# 有「人工检验点」的改动（人物/场景/手感等）：自动推送 + Windows 侧拉取
git push origin main
git -c safe.directory='*' -C /mnt/e/workspace/myspace/godot_game/biu-biu-origin pull --ff-only
git -c safe.directory='*' -C /mnt/e/workspace/myspace/godot_game/biu-biu-origin log --oneline -1
```

- WSL 侧无法跑 `dotnet build` / `check_architecture.ps1` / `dotnet test` 时，**如实上报「未执行」**，并在 Windows 项目根补跑；不许把未跑写成通过。
- 无代码改动的纯文档任务可不跑测试，但仍要跑架构守卫（如果环境具备）。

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
| Windows 侧 `pull` 报 `dubious ownership` | 从 WSL 访问 `/mnt/e` 的仓库必须带 `git -c safe.directory='*' -C <path>` |
| Windows 侧 `pull` 报 `index.lock: File exists` | 先确认没有 git 进程在跑（可能只是瞬时占用），再重试；不要随手删锁 |
| Windows 侧 `pull` 报本地改动/分叉 | 停下如实上报，让用户先处理 Windows 工作区；**禁止** `reset --hard` / `checkout -- .` 覆盖 |
| 有「人工检验点」却只合了 main 没推 | 违规。必须 push，并让 Windows 检出拉取到同一提交后再交人验 |
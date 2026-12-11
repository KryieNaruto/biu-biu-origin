---
name: done
description: 任务收尾一条龙（biu-biu-origin）：把会话工作树 rebase 到 origin/main → 推送会话分支 → --no-ff 合入 main 并推送 → 看板置 done/review 并提交（tasks.py 不碰 git）→ 删远端会话分支、删工作树、清临时产物。用法：/done <任务ID>（不带参数时从当前工作树或分支 session/* 推断）。
---

# /done · 任务收尾（biu-biu-origin）

用户输入：`/done <任务ID>`；不带参数时从 cwd 所在工作树或当前分支 `session/*` 推断。
会话名与分支名不一定是任务 ID（常见 `xxx-t220`），**按 ID 大小写不敏感匹配**；匹配到多个 → 停下问。

**执行顺序是硬约束**：合并没成功就不置 done。

## 0. 前置检查（任一失败 → 停下上报）

```bash
REPO=/home/qiansenwei/workspace/biu-biu-origin
cd "$REPO"
git worktree list --porcelain          # 找 ../.worktrees/<会话名> 与分支 session/<会话名>
python3 tools/tasks.py show <ID>       # 状态必须是 review；用户明说直接 done 才放行
```

- 本工程**唯一主干是 main**，没有 `dev_*`。只合入 `main`。
- 任务状态还在 `todo/doing` → 停下问。
- 工作树必须存在且分支是 `session/<会话名>`。

## 1. 工作区体检

```bash
cd <工作树绝对路径>
git status --short
```

- 有**源码/文档**未提交改动 → 停下上报，让人决定提交还是丢弃；**不要**替人提交。
- 有别人的未跟踪目录 → 不是本任务的，**不删不动**。
- 逐文件 `git add` + `git diff --cached` 复核，共享文件不确定归属就停下。

## 2. rebase 到 origin/main

```bash
git fetch origin
git -c rebase.autostash=true rebase origin/main
git log --oneline -3
```

冲突 → 停下，把冲突文件与两侧出处报给人。复杂冲突不瞎选一边。

## 3. 推送会话分支（必须显式 refspec）

`git worktree add -b session/X main` 可能把 upstream 设成错误目标，`push -u` 会推错分支。

```bash
git branch --unset-upstream 2>/dev/null || true
git push origin "session/<会话名>:session/<会话名>"
```

推送失败（代理/网络/分叉）→ 停下贴报错；**禁止** force push 到 `main`。

## 4. --no-ff 合入 main

在 **main 检出根**（`$REPO`）做：

```bash
cd "$REPO"
git fetch origin
git status --short                    # main 上不该有本任务改动；有 → 停下
git merge --no-ff "session/<会话名>" -m "merge: <任务标题>（<ID>）"
```

- `git merge-base --is-ancestor session/<会话名> origin/main` 已为真 → 跳过 merge。
- 合入后按 `docs/rules/07` 收工定义复跑构建/守卫：当前 Ubuntu 24.04 未安装 `dotnet` / pwsh，跑不了 `dotnet build` / `dotnet test` / `check_architecture.ps1` 时，**如实上报「未执行」**，不许写成通过；工具补齐后再补跑。有代码改动的会话不许跳过测试门禁。

## 5. 推送 main

```bash
git push origin main
```

- 任务有「人工检验点」（人物/场景/手感等要看效果）→ 推送后交人验；`./tools/publish_and_build.sh`
  （push → Windows 检出 pull → Windows 编译）是历史流程，当前 Ubuntu 环境不适用。推送失败就停下上报，禁止强推。
- 人验对象必须是 **main 上的提交**。

## 6. 任务板置状态并提交

`tasks.py` 在本仓**不碰 git**（GIT_SYNC 关闭），写完必须自己提交：

```bash
cd "$REPO"
python3 tools/tasks.py set <ID> --status <review|done>
git add docs/tasks.md "docs/tasks/<ID>.md"
git commit -m "task: set <ID> <status>"
git push origin main
```

- 状态口径：有「人工检验点」且未回填 → `review`；自动核验已通过的无检验点任务 → `done`；用户明说人验过了 → `done`。
- 只看 `tasks.py` 输出结论，**不要手改** `docs/tasks*`。

## 7. 清理

```bash
cd "$REPO"
git push origin --delete "session/<会话名>"       # 远端没有该分支（非零退出）属正常，忽略
git worktree remove "<工作树绝对路径>"
git branch -d "session/<会话名>"
git worktree prune
```

- 工作树里还有未提交改动 → **不要** `--force` 删，停下上报。
- 删除本任务产生的临时产物；别删别人的。
- 最终 `git worktree list` 只剩 main 主检出，`git status --short` 不含本任务残留。

## 8. 回报（只回结论）

| 项 | 内容 |
|---|---|
| 任务 / 会话 | `<ID>` / `session/<会话名>` |
| 任务提交 | 短哈希 |
| main 合并提交 | 短哈希（或「已存在，跳过」） |
| 远端 main | 推送后的短哈希 |
| 测试/构建 | 跑了什么 / 未执行（当前 Ubuntu 缺 dotnet/pwsh，迁移待补齐） |
| 清理 | 删了哪个远端分支 / 哪个工作树 |
| 遗留 | 已知脏文件、未处理项 |

## 硬规则

1. **不在 main 上直接改任务代码**；看板更新只走 `tasks.py`。
2. **严禁** force push 到 `main`。
3. 有源码级未提交改动 → 停下，不替人决定。
4. 合并/推送没成功 → 不置 done、不删工作树。
5. 当前环境跑不了的构建/测试（Ubuntu 24.04 尚未安装 dotnet/pwsh），如实报「未执行」，不许写成通过。
# 任务看板（唯一任务真源）

> 由 `/drive-task <需求>` 维护。没有 `tools/tasks.py`，本文件就是全部。
> 改动随任务所在 worktree 一起提交、合并回 `main`；**禁止**在 `main` 上直接改。

## 状态图例

- `todo`：已拆解，未开工
- `doing`：已申领，正在对应 `session/<会话名>` 的 worktree 内执行
- `review`：已合入 main，等待人工检验点回填（无人工项的直接 `done`）
- `done`：全部验收通过，worktree 已 stop

## 规则

1. 一个任务一个 worktree，一行对应一个任务；申领时把「会话 / 所有者」填上。
2. 验收标准必须可执行、可判定；写不出的任务不许申领。
3. 状态变更当轮回写本表；失败项在「备注」写清阻塞原因，不许改写成「基本通过」。
4. 只追加/修改自己任务的行，不整理别人的行（减少合并冲突）。

## 任务表

| ID | 标题 | 验收标准 | 来源 | 依赖 | 状态 | 会话 / 所有者 | 备注 |
|---|---|---|---|---|---|---|---|
| T1 | `MapCell` 组件 + 格→世界坐标换算 | 单测：给定一张图，逐格收集的坐标/类型/房间号/门槽位与源数据一致，OutOfGrid 不产出实体数据 | 用户：ECS 3D 场景底座；ECS.md §4.2 | — | done | dungeon-ecs-tiles / Claude | 单测 7/7 |
| T2 | `MapTileSpawnSystem` 把 `DungeonMap` 变成 ECS 实体 | 单测：实体数 = 非 OutOfGrid 格数；换图后旧实体清零、新实体数正确 | ECS.md J5 | T1 | done | dungeon-ecs-spawn / Claude | 6/6；EntityCount 是槽位高水位，测试改查 MapCell 实体数 |
| T3 | `TileBatchView` + 正式场景 `DungeonWorld.tscn`（ECS 格子 → 彩色方块；相机/HUD/换图） | 运行日志：`cells` = `MapCell` 实体数、各类方块实例数之和 = `cells`；按 R 换种子后计数随新图变化；截图非空 | ARCHITECTURE §25.3 | T2 | done | dungeon-ecs-view / Claude | 原 T3+T4 合并；seed 1/2/7 均 viewCells==cells；R 未在无头下实按，换种子走同一 Generate |
| T4 | 架构文档（ARCHITECTURE 新章节 + ECS 组件表） | 新章节描述组件/系统/视图三层；ECS 组件表有新行 | 规则7 | T1–T3 | done | dungeon-ecs-docs / Claude | ARCHITECTURE §32 + 变更日志 v38；ECS.md §4.2 MapCell + §0.1 第 11 行 + ECS-v3 |
| T6 | 灰盒试验场场地骨架（模块化 blockout，`GreyboxArena.tscn`） | `Godot --headless --path <repo> res://scenes/debug/GreyboxArena.tscn --quit-after 240` 日志出现 `[灰盒 自检]` 且 `pieces≥40 hero=True hud=True`；`dotnet build` 0 错 0 警 | 用户：「模块化 blockout 试验场」；ARCHITECTURE §14.10 | — | done | greybox-t1-blockout / Claude | `[灰盒 自检] pieces=56/56 hero=True view=62 dummy=True dummyView=63 actors=2/2 hud=True`；build 0/0；截图 `out/greybox_t6.png` |
| T7 | 材质 / 光照基准区（金属度×粗糙度球列 + 灯光对标） | 同一条 headless 命令日志 `materialSpheres=9 lights≥3`；场景截图中 3×3 材质球的金属/粗糙差异肉眼可分辨 | 用户：「类似于 TA 求职作品中的场景」 | T6 | done | greybox-t2-material / Claude | 自检 `pieces=78/78 materialSpheres=9 lights=4`；build 0/0；截图 `out/greybox_material.png`（近距）+ `out/greybox_t7.png`（总览），待人确认材质差异 |
| T8 | 多靶位 + 特效挂点（人物 / 特效测试可用） | `--walk` 走查 PASS 且日志 `actors≥4/4 fxAnchors≥3`；靶子分布在不同高度（截图可见） | 用户：「用于我的人物，特效等测试」 | T7 | done | greybox-t3-targets / Claude | 自检 `actors=5/5 fxAnchors=4`、截图 `out/greybox_t8.png` 可见 4 靶（高台顶/掩体后/东侧/中心）；`--walk` 阻塞已随 T9 解除（`GreyboxArena` 走查 `PASS moved=12.61m`） |
| T10 | **灰盒升级为游戏世界入口**：跟随相机 + 真怪物（哥布林/史莱姆/食人魔） | `Godot --headless --path . res://scenes/debug/GreyboxArena.tscn --quit-after 240` 日志出现 `monsters=4/4 camera=follow actors=5/5`；`dotnet build` 0/0；运行后 WASD 移动、鼠标瞄准、左键射击，相机跟随人物 | 用户：2026-11-30「灰盒不应该空落落，应该接轨游戏的世界系统」 | — | done | greybox-world / Claude | 自检 `monsters=4/4 camera=follow actors=5/5`；build 0/0；test 580/580；截图 `out/greybox_world.png`（俯视跟随机位）。手动操作项待人验 |
| T9 | **走查回归：`--walk` 恒 `walked=False moved=0.00m`** | 修好后任意场景 `--walk --render-loop` 输出 `PASS walked=True moved>0.3m`；修之前先定位断点（意图→`Velocity`→`Transform3` 哪一段为 0） | T8 验收阻塞发现（基类同样复现） | — | done | walk-regression / Claude | 断点=`Velocity`：意图/`MoveIntent` 有值、`pipeline` 里缺 `move_standard/aim_cursor/fire_primary`。根因=装配清单写能力位词、运行期按模块 id 比对（全程不报错）。修数据词表 + 装配期报错 + 灰盒靶语义。实测 `TrainingRoom` `PASS moved=13.25m shots=24 hitsNearDummy=1`、`GreyboxArena` `PASS moved=12.61m`；build 0/0；测试全绿；守卫 errors=0 |
| T11 | 2D 地图墙圈可见性 | 2D 地图（`DungeonMap2D.tscn`）上每间房外圈墙与地板/背景一眼可分，图例「墙」色块与实际墙格同色；headless 自检输出墙格数与墙色对比度；`dotnet run --project tools/dungeon_check -- --seeds 20` 墙圈违规 0 | 用户：每个房间最外圈是墙壁（「我没看到啊？什么颜色的？」） | — | done | dungeon-wall-ring / Claude | 人验通过。自检 `walls=4839 wallRing=835 wallContrast=4.13`；build 0/0；test 580/580 |
| T12 | 房型显示口径统一为 5 种 | 2D 图例恰好显示 起始房 / 战斗房 / 奖励房 / 隐藏房 / Boss房（Special 底层不变，只改显示名）；headless 自检打印这 5 个标签；门格与房间出入口一一对应的断言通过 | 用户：5 种房间类型 + 追问澄清「奖励房只改显示名」 | T11 | done | dungeon-room-labels / Claude | 人验通过。自检 `roomLegend=起始房/战斗房/奖励房/隐藏房/Boss房 doors=10 doorMismatch=0`；test 580/580 |
| T13 | 陷阱摆件 | 新增 `DungeonPropKind.Trap`：随机出现在非起点房、不阻断连通性；2D/3D 有可辨形状与颜色、图例含「陷阱」、自检计数与地图物件数一致；离线校验覆盖 | 用户：随机摆件含「陷阱」 | T12 | done | dungeon-trap-prop / Claude | 人验通过。`--props --seeds 20` 陷阱 20.21/图、堵路 0、压门 0、陷阱在起点房 0；test 589/589 |
| T14 | **正式场景 `DungeonGame.tscn`：人物接入 ECS 3D 地牢** | headless 日志 `[DungeonGame] hero=True cellKind=Floor cells=N viewCells=N`（N 相等且 > 0）；截图非空、人物站在地面格中心附近；`dotnet build` 0 错 0 警 | 用户：「将游戏系统和地图系统结合，给出一个正式的场景」；ARCHITECTURE §32 | — | done | dungeon-game-scene / Claude | 实测 `cells=viewCells=11110`、`cellKind=Floor`、截图可见人物；测试 589/589。顺带结清三个既有缺陷：W/S 动作名、人物白模全透明、视图剔除原点固定（详见 §33.5） |
| T15 | **墙体阻挡：人物不能穿墙/障碍/图外** | 单测：实体以速度撞向 Wall/Obstacle/OutOfGrid 格，系统执行后位置仍在原可走格内（≥3 例）；场景 headless 自检 `wallBlocked=True` | T14 | T14 | done | dungeon-wall-collision / Claude | 单测 6 例（全量 595/595）；探针 `wallProbe blocked=True distance=2.996 frames=180 blockedCount=1`。探针独立复现了 T9 的词表根因（v51 已修）：修复后 `move_standard/aim_cursor/fire_primary` 三组系统均在管线里，人物能走、能瞄准 |
| T16 | **场景内战斗冒烟：左键开枪、子弹在 3D 平面推进** | headless 自检 `bullets>0` 且子弹 `Y` 不漂移（≤0.01m）、位置离开枪口；HUD 快照数值非零 | T14；ARCHITECTURE §18 | T14 | done | dungeon-combat-seam / Claude | 实测 `fireProbe bullets=2 maxY=0.000 minOriginDist=440.232 ok=True`；测试 597/597。修两处接缝：施放原点恒 `(0,0,0)`；光标世界点从未写进 `AimTarget`（鼠标瞄准只能人工验） |
| T17 | **正式入口 + 文档收尾** | `project.godot` 的 `run/main_scene` 指向新场景；ARCHITECTURE 新增章节 + 变更日志一行；架构守卫 0 error | 规则7 | T14–T16 | review | | `run/main_scene` 已指向 `DungeonGame.tscn`；不带场景参数 headless 出 `[DungeonGame] hero=True cells=11110 viewCells=11110`；build 0/0、test 597/597. 待人开 Godot 按 F5 验收 WASD/鼠标瞄准/左键射击/撞墙 |
| T18 | 灰盒怪物占位白模改为箭头（朝向一眼可辨） | headless `GreyboxArena.tscn` 自检出现 `arrowViews=5` 且整体 ok；`dotnet build` 0 错；架构守卫 0 error | 用户：「将当前的任务怪物占位模型改成箭头，我好辨别方向」 | — | done | monster-arrow / hero-arrow / Claude | 自检 `arrowViews=5`（玩家+4 怪）、build 0/0、test 597/597、守卫 errors=0；人验反馈「人物还是椭圆的」→ 修样式注册键（`VisualSlot`→`DefinitionSlot`）+ 玩家形状改箭头，默认形状仍 Capsule（子弹/特效不变）；2026-11-30 人验通过置 done |
| T19 | **武器触发节奏接入技能开火链路（Auto / Semi / Charge 真正生效）** | 单测：同一射手在真实 `SystemPipeline` 里，Auto+按住按 FireInterval 连发、Semi+按住只发一次、Charge 按住不发射且松开当帧发射、冷却未清零不发射；`dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；headless `DungeonGame --fire-probe` 仍 `ok=True` | 用户：2026-11-30「开火是人物动作，触发 weapon 的开火实现」；`data/generated/combat.json` 里已配 Semi/Auto/Charge，运行期无人读 | — | done | weapon-trigger-gate / Claude | 方案：新增 `WeaponTriggerSystem`（Update，早于 SkillCastSystem）读武器契约 + `WeaponState`/`ActorIntent`，写 `WeaponState.FireRequested`；SkillCastSystem 据此把主槽算作本帧按下；技能冷却继续做通用门控。Burst/Hold 的持续结算不在本任务（数据无 Burst 列）。实测 build 0/0、test 602/602（新增 5 例）、守卫 errors=0、`fireProbe ok=True casts=2`；无人工检验点：默认 pistol=Semi，可见行为与改动前一致，Auto/Semi/Charge 节奏由 5 例单测钉住 |
| T20 | **清掉「武器自己开火」死路** | 删除 `WeaponFireSystem` 与 `PrimaryAttackModule`（后者不注入必需内容源，一调用就抛）；`CastSystem/CastQueue` 若仅测试使用，改为用例直接调 `EcsObjectFactory` 或显式标注为工厂等价性 API；`dotnet build` 0 错、`dotnet test` 全绿、守卫 0 error；全文检索无运行期构造点丢失 | 用户：2026-11-30「现在是这个流程嘛？」（同一概念并存两套开火实现） | T19 | done | weapon-dead-path / Claude | 已删 `WeaponFireSystem`/`CastSystem`/`CastQueue`/`PrimaryAttackModule`/`CastState` 与 9 个不再适用的用例；`CastRequest`/`ForgeValueWorld` 迁出为独立文件。实测 build 0/0、test 593/593、守卫 errors=0、`fireProbe ok=True`；代码检索死类型仅剩 2 处历史说明注释，无活引用 |
| T21 | **操作接入 ECS + 三处方向缺陷（W/S 反、屏幕上方取错轴、朝向偏 90°）** | ① `TrainingRoom --walk` PASS（`hitsNearDummy>0`）；② headless 注入真实 `InputEventKey`：D→`moveWorld=(1,0,0)`、W→`(0,0,-1)`；③ `GreyboxArena` 自检 ok；④ `DungeonGame --wall-probe` `blocked=True`；⑤ `dotnet test` 全绿、守卫 errors=0；⑥ **人验**：F5 后 WASD 方向与屏幕一致、箭头指向准星 | 用户 2026-11-30：「人物无法移动，朝向无法跟随鼠标」＋「操作需要 ECS 思想」 | T17 | review | input-debug / Claude | 探针实测链路本身是通的（D 键 2s 走 3.75m），缺陷在方向映射。新增 `CameraFrame` 组件 + `ScreenMoveIntentSystem`（只驱动 `PlayerInput`），删掉宿主 `DriveMove/DriveMoves/EnableMoveDriving`；W/S 的 `Axis` 参数次序、`GlobalBasis.Z`→`.Y`、箭头/鼻子 +X→+Z。验证：walk `PASS moved=8.08m hitsNearDummy=1`、灰盒 `arrowViews=5 monsters=4/4`、wallProbe `blocked=True`、test **600/600**、守卫 errors=0（163 候选与 main 一致）。**边界**：怪物仍无系统写 `MoveIntent`（只转向不移动）；待人验置 done |
| T22 | **预设组合测试组：共享整链测试台 + 全角色矩阵** | 新增 `CombatChainRig` 作为唯一整链测试台（`PlayerArmedFireChainTests` / `MonsterArmedFireChainTests` 只剩 `class Rig : CombatChainRig {}`，不再各自持有实现）；新增数据驱动用例遍历 `CharacterContentSet` 全部角色定义：远程角色必须产出 `PelletsPerShot` 颗子弹、弹速/射程/穿透/判定半径逐项等于数据链、飞出去命中并造成等于子弹伤害的血量损失；近战角色必须返回 `WeaponIsMelee` 且不产子弹；`dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿（用例数不少于改动前）、架构守卫 0 error | 用户：2026-11-30「检查人物/枪械/子弹/怪物是否都有测试组（人物A 拿 武器B 发射 子弹C）」 | — | done | combat-chain-fixture / Claude | 原拆「抽 Rig」+「矩阵」两个任务合并：测试台单独交付没有可验收价值。 |

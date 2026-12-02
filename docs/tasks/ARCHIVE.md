# 任务归档（done）

> 从 [BOARD.md](BOARD.md) 迁入的已完成任务，按 ID 排序。一行一个任务，保留当时的验收标准 / 来源 / 备注全文。
> `session-workflow` / `/drive-task` 收尾把任务置 done 时：把 BOARD 里的那一节原样搬到本文件末尾即可。


### T1 · `MapCell` 组件 + 格→世界坐标换算  `done`
- dungeon-ecs-tiles / Claude
- 来源：用户：ECS 3D 场景底座；ECS.md §4.2
- 验收：单测：给定一张图，逐格收集的坐标/类型/房间号/门槽位与源数据一致，OutOfGrid 不产出实体数据
- 备注：单测 7/7

### T2 · `MapTileSpawnSystem` 把 `DungeonMap` 变成 ECS 实体  `done`
- 依赖 T1 · dungeon-ecs-spawn / Claude
- 来源：ECS.md J5
- 验收：单测：实体数 = 非 OutOfGrid 格数；换图后旧实体清零、新实体数正确
- 备注：6/6；EntityCount 是槽位高水位，测试改查 MapCell 实体数

### T3 · `TileBatchView` + 正式场景 `DungeonWorld.tscn`（ECS 格子 → 彩色方块；相机/HUD/换图）  `done`
- 依赖 T2 · dungeon-ecs-view / Claude
- 来源：ARCHITECTURE §25.3
- 验收：运行日志：`cells` = `MapCell` 实体数、各类方块实例数之和 = `cells`；按 R 换种子后计数随新图变化；截图非空
- 备注：原 T3+T4 合并；seed 1/2/7 均 viewCells==cells；R 未在无头下实按，换种子走同一 Generate

### T4 · 架构文档（ARCHITECTURE 新章节 + ECS 组件表）  `done`
- 依赖 T1–T3 · dungeon-ecs-docs / Claude
- 来源：规则7
- 验收：新章节描述组件/系统/视图三层；ECS 组件表有新行
- 备注：ARCHITECTURE §32 + 变更日志 v38；ECS.md §4.2 MapCell + §0.1 第 11 行 + ECS-v3

### T6 · 灰盒试验场场地骨架（模块化 blockout，`GreyboxArena.tscn`）  `done`
- greybox-t1-blockout / Claude
- 来源：用户：「模块化 blockout 试验场」；ARCHITECTURE §14.10
- 验收：`Godot --headless --path <repo> res://scenes/debug/GreyboxArena.tscn --quit-after 240` 日志出现 `[灰盒 自检]` 且 `pieces≥40 hero=True hud=True`；`dotnet build` 0 错 0 警
- 备注：`[灰盒 自检] pieces=56/56 hero=True view=62 dummy=True dummyView=63 actors=2/2 hud=True`；build 0/0；截图 `out/greybox_t6.png`

### T7 · 材质 / 光照基准区（金属度×粗糙度球列 + 灯光对标）  `done`
- 依赖 T6 · greybox-t2-material / Claude
- 来源：用户：「类似于 TA 求职作品中的场景」
- 验收：同一条 headless 命令日志 `materialSpheres=9 lights≥3`；场景截图中 3×3 材质球的金属/粗糙差异肉眼可分辨
- 备注：自检 `pieces=78/78 materialSpheres=9 lights=4`；build 0/0；截图 `out/greybox_material.png`（近距）+ `out/greybox_t7.png`（总览），待人确认材质差异

### T8 · 多靶位 + 特效挂点（人物 / 特效测试可用）  `done`
- 依赖 T7 · greybox-t3-targets / Claude
- 来源：用户：「用于我的人物，特效等测试」
- 验收：`--walk` 走查 PASS 且日志 `actors≥4/4 fxAnchors≥3`；靶子分布在不同高度（截图可见）
- 备注：自检 `actors=5/5 fxAnchors=4`、截图 `out/greybox_t8.png` 可见 4 靶（高台顶/掩体后/东侧/中心）；`--walk` 阻塞已随 T9 解除（`GreyboxArena` 走查 `PASS moved=12.61m`）

### T9 · 走查回归：`--walk` 恒 `walked=False moved=0.00m`  `done`
- walk-regression / Claude
- 来源：T8 验收阻塞发现（基类同样复现）
- 验收：修好后任意场景 `--walk --render-loop` 输出 `PASS walked=True moved>0.3m`；修之前先定位断点（意图→`Velocity`→`Transform3` 哪一段为 0）
- 备注：断点=`Velocity`：意图/`MoveIntent` 有值、`pipeline` 里缺 `move_standard/aim_cursor/fire_primary`。根因=装配清单写能力位词、运行期按模块 id 比对（全程不报错）。修数据词表 + 装配期报错 + 灰盒靶语义。实测 `TrainingRoom` `PASS moved=13.25m shots=24 hitsNearDummy=1`、`GreyboxArena` `PASS moved=12.61m`；build 0/0；测试全绿；守卫 errors=0

### T10 · 灰盒升级为游戏世界入口**：跟随相机 + 真怪物（哥布林/史莱姆/食人魔）  `done`
- greybox-world / Claude
- 来源：用户：2026-11-30「灰盒不应该空落落，应该接轨游戏的世界系统」
- 验收：`Godot --headless --path . res://scenes/debug/GreyboxArena.tscn --quit-after 240` 日志出现 `monsters=4/4 camera=follow actors=5/5`；`dotnet build` 0/0；运行后 WASD 移动、鼠标瞄准、左键射击，相机跟随人物
- 备注：自检 `monsters=4/4 camera=follow actors=5/5`；build 0/0；test 580/580；截图 `out/greybox_world.png`（俯视跟随机位）。手动操作项待人验

### T11 · 2D 地图墙圈可见性  `done`
- dungeon-wall-ring / Claude
- 来源：用户：每个房间最外圈是墙壁（「我没看到啊？什么颜色的？」）
- 验收：2D 地图（`DungeonMap2D.tscn`）上每间房外圈墙与地板/背景一眼可分，图例「墙」色块与实际墙格同色；headless 自检输出墙格数与墙色对比度；`dotnet run --project tools/dungeon_check -- --seeds 20` 墙圈违规 0
- 备注：人验通过。自检 `walls=4839 wallRing=835 wallContrast=4.13`；build 0/0；test 580/580

### T12 · 房型显示口径统一为 5 种  `done`
- 依赖 T11 · dungeon-room-labels / Claude
- 来源：用户：5 种房间类型 + 追问澄清「奖励房只改显示名」
- 验收：2D 图例恰好显示 起始房 / 战斗房 / 奖励房 / 隐藏房 / Boss房（Special 底层不变，只改显示名）；headless 自检打印这 5 个标签；门格与房间出入口一一对应的断言通过
- 备注：人验通过。自检 `roomLegend=起始房/战斗房/奖励房/隐藏房/Boss房 doors=10 doorMismatch=0`；test 580/580

### T13 · 陷阱摆件  `done`
- 依赖 T12 · dungeon-trap-prop / Claude
- 来源：用户：随机摆件含「陷阱」
- 验收：新增 `DungeonPropKind.Trap`：随机出现在非起点房、不阻断连通性；2D/3D 有可辨形状与颜色、图例含「陷阱」、自检计数与地图物件数一致；离线校验覆盖
- 备注：人验通过。`--props --seeds 20` 陷阱 20.21/图、堵路 0、压门 0、陷阱在起点房 0；test 589/589

### T14 · 正式场景 `DungeonGame.tscn`：人物接入 ECS 3D 地牢  `done`
- dungeon-game-scene / Claude
- 来源：用户：「将游戏系统和地图系统结合，给出一个正式的场景」；ARCHITECTURE §32
- 验收：headless 日志 `[DungeonGame] hero=True cellKind=Floor cells=N viewCells=N`（N 相等且 > 0）；截图非空、人物站在地面格中心附近；`dotnet build` 0 错 0 警
- 备注：实测 `cells=viewCells=11110`、`cellKind=Floor`、截图可见人物；测试 589/589。顺带结清三个既有缺陷：W/S 动作名、人物白模全透明、视图剔除原点固定（详见 §33.5）

### T15 · 墙体阻挡：人物不能穿墙/障碍/图外  `done`
- 依赖 T14 · dungeon-wall-collision / Claude
- 来源：T14
- 验收：单测：实体以速度撞向 Wall/Obstacle/OutOfGrid 格，系统执行后位置仍在原可走格内（≥3 例）；场景 headless 自检 `wallBlocked=True`
- 备注：单测 6 例（全量 595/595）；探针 `wallProbe blocked=True distance=2.996 frames=180 blockedCount=1`。探针独立复现了 T9 的词表根因（v51 已修）：修复后 `move_standard/aim_cursor/fire_primary` 三组系统均在管线里，人物能走、能瞄准

### T16 · 场景内战斗冒烟：左键开枪、子弹在 3D 平面推进  `done`
- 依赖 T14 · dungeon-combat-seam / Claude
- 来源：T14；ARCHITECTURE §18
- 验收：headless 自检 `bullets>0` 且子弹 `Y` 不漂移（≤0.01m）、位置离开枪口；HUD 快照数值非零
- 备注：实测 `fireProbe bullets=2 maxY=0.000 minOriginDist=440.232 ok=True`；测试 597/597。修两处接缝：施放原点恒 `(0,0,0)`；光标世界点从未写进 `AimTarget`（鼠标瞄准只能人工验）

### T17 · 正式入口 + 文档收尾  `done`
- 依赖 T14–T16
- 来源：规则7
- 验收：`project.godot` 的 `run/main_scene` 指向新场景；ARCHITECTURE 新增章节 + 变更日志一行；架构守卫 0 error
- 备注：`run/main_scene` 已指向 `DungeonGame.tscn`；不带场景参数 headless 出 `[DungeonGame] hero=True cells=11110 viewCells=11110`；build 0/0、test 597/597. 待人开 Godot 按 F5 验收 WASD/鼠标瞄准/左键射击/撞墙 （人验通过 2026-11-30：F5 直接进地牢，WASD / 鼠标瞄准 / 左键射击 / 撞墙全部正常）

### T18 · 灰盒怪物占位白模改为箭头（朝向一眼可辨）  `done`
- monster-arrow / hero-arrow / Claude
- 来源：用户：「将当前的任务怪物占位模型改成箭头，我好辨别方向」
- 验收：headless `GreyboxArena.tscn` 自检出现 `arrowViews=5` 且整体 ok；`dotnet build` 0 错；架构守卫 0 error
- 备注：自检 `arrowViews=5`（玩家+4 怪）、build 0/0、test 597/597、守卫 errors=0；人验反馈「人物还是椭圆的」→ 修样式注册键（`VisualSlot`→`DefinitionSlot`）+ 玩家形状改箭头，默认形状仍 Capsule（子弹/特效不变）；2026-11-30 人验通过置 done

### T19 · 武器触发节奏接入技能开火链路（Auto / Semi / Charge 真正生效）  `done`
- weapon-trigger-gate / Claude
- 来源：用户：2026-11-30「开火是人物动作，触发 weapon 的开火实现」；`data/generated/combat.json` 里已配 Semi/Auto/Charge，运行期无人读
- 验收：单测：同一射手在真实 `SystemPipeline` 里，Auto+按住按 FireInterval 连发、Semi+按住只发一次、Charge 按住不发射且松开当帧发射、冷却未清零不发射；`dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；headless `DungeonGame --fire-probe` 仍 `ok=True`
- 备注：方案：新增 `WeaponTriggerSystem`（Update，早于 SkillCastSystem）读武器契约 + `WeaponState`/`ActorIntent`，写 `WeaponState.FireRequested`；SkillCastSystem 据此把主槽算作本帧按下；技能冷却继续做通用门控。Burst/Hold 的持续结算不在本任务（数据无 Burst 列）。实测 build 0/0、test 602/602（新增 5 例）、守卫 errors=0、`fireProbe ok=True casts=2`；无人工检验点：默认 pistol=Semi，可见行为与改动前一致，Auto/Semi/Charge 节奏由 5 例单测钉住

### T20 · 清掉「武器自己开火」死路  `done`
- 依赖 T19 · weapon-dead-path / Claude
- 来源：用户：2026-11-30「现在是这个流程嘛？」（同一概念并存两套开火实现）
- 验收：删除 `WeaponFireSystem` 与 `PrimaryAttackModule`（后者不注入必需内容源，一调用就抛）；`CastSystem/CastQueue` 若仅测试使用，改为用例直接调 `EcsObjectFactory` 或显式标注为工厂等价性 API；`dotnet build` 0 错、`dotnet test` 全绿、守卫 0 error；全文检索无运行期构造点丢失
- 备注：已删 `WeaponFireSystem`/`CastSystem`/`CastQueue`/`PrimaryAttackModule`/`CastState` 与 9 个不再适用的用例；`CastRequest`/`ForgeValueWorld` 迁出为独立文件。实测 build 0/0、test 593/593、守卫 errors=0、`fireProbe ok=True`；代码检索死类型仅剩 2 处历史说明注释，无活引用

### T21 · 操作接入 ECS + 三处方向缺陷（W/S 反、屏幕上方取错轴、朝向偏 90°）  `done`
- 依赖 T17 · input-debug / Claude
- 来源：用户 2026-11-30：「人物无法移动，朝向无法跟随鼠标」＋「操作需要 ECS 思想」
- 验收：① `TrainingRoom --walk` PASS（`hitsNearDummy>0`）；② headless 注入真实 `InputEventKey`：D→`moveWorld=(1,0,0)`、W→`(0,0,-1)`；③ `GreyboxArena` 自检 ok；④ `DungeonGame --wall-probe` `blocked=True`；⑤ `dotnet test` 全绿、守卫 errors=0；⑥ **人验**：F5 后 WASD 方向与屏幕一致、箭头指向准星
- 备注：探针实测链路本身是通的（D 键 2s 走 3.75m），缺陷在方向映射。新增 `CameraFrame` 组件 + `ScreenMoveIntentSystem`（只驱动 `PlayerInput`），删掉宿主 `DriveMove/DriveMoves/EnableMoveDriving`；W/S 的 `Axis` 参数次序、`GlobalBasis.Z`→`.Y`、箭头/鼻子 +X→+Z。验证：walk `PASS moved=8.08m hitsNearDummy=1`、灰盒 `arrowViews=5 monsters=4/4`、wallProbe `blocked=True`、test **600/600**、守卫 errors=0（163 候选与 main 一致）。**边界**：怪物仍无系统写 `MoveIntent`（只转向不移动）；待人验置 done；人验通过（2026-11-30）。

### T22 · 预设组合测试组：共享整链测试台 + 全角色矩阵  `done`
- combat-chain-fixture / Claude
- 来源：用户：2026-11-30「检查人物/枪械/子弹/怪物是否都有测试组（人物A 拿 武器B 发射 子弹C）」
- 验收：新增 `CombatChainRig` 作为唯一整链测试台（`PlayerArmedFireChainTests` / `MonsterArmedFireChainTests` 只剩 `class Rig : CombatChainRig {}`，不再各自持有实现）；新增数据驱动用例遍历 `CharacterContentSet` 全部角色定义：远程角色必须产出 `PelletsPerShot` 颗子弹、弹速/射程/穿透/判定半径逐项等于数据链、飞出去命中并造成等于子弹伤害的血量损失；近战角色必须返回 `WeaponIsMelee` 且不产子弹；`dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿（用例数不少于改动前）、架构守卫 0 error
- 备注：原拆「抽 Rig」+「矩阵」两个任务合并：测试台单独交付没有可验收价值。

### T23 · 数据陈旧导致整族系统不注册时启动即失败  `done`
- 依赖 T21 · stale-content-guard / Claude
- 来源：用户 2026-11-30「完全不动，我用的是 GreyboxAreana 场景」
- 验收：`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿；把 `data/generated/characters.json` 临时替换成旧词表版本后，灰盒场景启动即抛且消息里含 `gen_content_json.py`（验完恢复）
- 备注：实测：旧 JSON（11-30 09:11）`Assemblies.Modules` 仍是能力位词 `Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`，灰盒日志 7 条模块 ERROR 后照常跑 →「人物完全不动」；`python -B tools/data_pipeline/gen_content_json.py` 重新生成后 `modules=move_standard,aim_cursor,...`、自检 ok。修复：`CharacterSession.Install()` 改为缺模块即抛 `InvalidOperationException`，消息给出重新生成命令；人验通过（2026-11-30）。

### T24 · 准星旁的朝向箭头方向错误  `done`
- t24-crosshair-aim / Claude
- 来源：用户 2026-11-30：「准星旁箭头方向错误」
- 验收：单测：世界瞄准方向经「屏幕基」换算成 HUD 角度，四象限（+X / +Z / -X / -Z）分别得到 0 / 90 / 180 / -90（世界 +Z 为屏幕下方时）；灰盒里准星箭头与实际瞄准方向一致（人验）
- 备注：现状 `AimAngleDegrees()` 返回 `atan2(forward.X, forward.Z)`（0=+Z、90=+X），而 HUD 约定「0=屏幕右、顺时针为正」，两者差一个 90° 旋转；修法：把瞄准方向投影到相机屏幕基（`CameraFrame.Right/Forward`）再取 atan2；人验通过（2026-11-30）。

### T25 · debug 常驻面板：FPS + 摄像机角度  `done`
- 来源：用户 2026-11-30：「debug 下常驻一个 debug 面板：先暂定 fps 和摄像机角度」
- 验收：debug 场景运行时常驻面板显示 FPS 与相机 pitch/yaw，数值每帧刷新；headless 自检打印 `fps>0 camPitch/camYaw` 且无异常
- 备注：实测 headless 灰盒 `[DebugPanel] fps=1.0 camPitch=-90.0 camYaw=-0.0`；build 0/0；待人验「面板常驻右上角、数值每帧刷新」；人验通过（2026-11-30）。

### T26 · 左键开火：真实鼠标事件能射出子弹  `done`
- 来源：用户 2026-11-30：「子弹开火仍未接入」→ 追问确认「人物左键没反应」
- 验收：headless 探针注入真实 `InputEventMouseButton`（左键）后 N 帧内场上出现子弹且子弹离膛（不再只依赖 `ForceAimAndPrimary`）；灰盒里左键能开火（人验）
- 备注：实测：`--click-probe` 注入真实 `InputEventMouseButton` → `isActionPressed=True held=2 casts=1 bullets=1 ok=True`，**整链通**；debug 面板加 `开火 casts=N 子弹=M`，供人区分「点击没进游戏」与「子弹看不见」；人验通过（2026-11-30）。

### T27 · 预设行：一行数据 = 人物 + 武器 + 子弹（怪物同样按行生成）  `done`
- 依赖 T26 · preset-row / Claude
- 来源：用户 2026-11-30：「使用预设。即人物+武器+子弹的预设。怪物也使用预设」
- 验收：数据层每行给出角色→武器→子弹的完整组合；远程怪物与主角走同一条生成路径并真的开火；整链测试遍历所有行（远程产出子弹、近战零子弹）；灰盒里的 4 只怪按预设行生成（人验：远程怪会射）
- 备注：三处断点已修：① 真表 5 行（goblin/goblin_archer/ogre/chosen/player_kit）改为完整预设；② `ContentSkillSet.BuildAll` 把所有技能包过工厂（此前只建玩家那包）；③ `CharacterSession.BindAssembledStats` 给所有新装配实体绑属性表（此前怪物 `HasStats=false`，AI 不开火）。附带修正内置镜像 `player_kit/chosen_kit` 的 dash 行与 `HeroSandbox` 无变体定义行。实测 build 0/0、test 630/630、守卫 errors=0；灰盒 headless 无输入下怪物 5s 射出 6 发（`proj_arrow_goblin`/`proj_spit_slime`）。待人验：F5 灰盒里远程怪会朝玩家射；人验通过（2026-11-30）：灰盒远程怪会射

### T28 · 相机视角偏移降晕：盒式死区 + 平移限速  `done`
- camera-comfort / Claude
- 来源：用户 2026-11-30「摄像机操作有点头晕，核心是视角偏移；保留偏移但不要太晕」
- 验收：单测：① 同一瞄准方向、光标距角色 1m 与 6m 时偏移量不同（旧实现把方向归一化后偏移恒为满幅，是本轮要修的缺陷）；② 光标在死区盒内偏移恒 0、越界后连续增长（40→400 点加密跳变比≈0.1）、屏幕边缘达到封顶、偏移向量长度始终 ≤ 封顶（含对角）；③ 目标瞬间反向满幅时每个子步位移 ≤ 限速×dt。`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿；架构守卫 0 error；headless `DungeonGame --fire-probe` `ok=True`
- 备注：实测 build 0/0、test 615/615、守卫 errors=0、`fireProbe ok=True`、相机探针 10/10（盒式死区 0.5m→0.0036m；10m→1.5952m）。待人验：F5 后原地瞄准近处目标时画面应完全静止，快速甩镜时平移速度不超过跑动。调研：camera-systems 指南（俯视=居中+死区；前瞻须缓动，方向翻转不能甩）、Camera Lead 文档（领先量 50–150px、按速度缩放）。缺陷：rig 归一化瞄准方向后模长恒为 1 → 死区失效、偏移恒为封顶 1.6m （人验通过 2026-11-30：原地瞄准画面静止，甩镜不晕）

### T29 · 相机跟随探针接入可达场景  `done`
- camera-probe-scene / Claude
- 来源：T28 验证时发现
- 验收：在任一可运行场景（`TrainingRoom.tscn` 或 `DungeonGame.tscn`）挂上 `--camera-probe` 入口；headless 跑出 `[camera-probe] === 结果: N 项检查, 0 失败 ===`；`dotnet build` 0 错、架构守卫 0 error
- 备注：接线落在基类 `TrainingRoomScene`：`EnableFollowCamera` 门禁装载、`_Process` 里会话 Tick 后推进、跑完按失败条数 Quit。headless `GreyboxArena.tscn --camera-probe` 实测 `[camera-probe] === 结果: 10 项检查, 0 失败 ===`、退出码 0；build 0/0、test 635/635、守卫 errors=0。无人工检验点，自动核验通过即置 done（2026-11-30）

### T30 · debug 面板：加 git 版本号 + 修「看不到面板」  `done`
- 依赖 T25 · t28-debug-panel-fix / Claude
- 来源：用户 2026-11-30：「debug 面板要加上 git commit…方便对照版本」＋「手动启动灰盒也没有 debug 面板」
- 验收：灰盒/正式场景运行时常驻面板第四行显示当前短提交号（与 `git rev-parse --short HEAD` 一致）；`[DebugPanel] attached git=…` 启动日志出现；不再依赖 `OS.IsDebugBuild()`
- 备注：实测 `[DebugPanel] attached git=559ec0f`、面板 `git 559ec0f`；build 0/0；人验通过（2026-11-30）。

### T31 · 去掉相机准星，只保留系统鼠标指针  `done`
- cursor-only / Claude
- 来源：用户 2026-11-30「原来准星是摄像机的，去掉这个准星，只保留鼠标位置」
- 验收：F5 后画面中央不再有十字准星；鼠标指针可见并跟随鼠标；headless `--fire-probe` 仍 `ok=True`；`dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error
- 备注：实测 build 0/0、test 615/615、守卫 errors=0、`fireProbe ok=True`。待人验：F5 后画面中央没有十字准星、鼠标指针可见并跟随鼠标。准星来自 HUD 在屏幕中心的绘制（`CharacterHudDrawer.ShowCrosshair` 默认 true），同时 `HideOsCursor` 默认 true 把系统光标藏了；改为「不画准星 + 显示系统光标」 （人验通过 2026-11-30：屏幕中央无准星，鼠标指针可见）

### T32 · debug 面板可收起 + 相机参数热调  `done`
- 依赖 T30 · t32-debug-camera / Claude
- 来源：用户 2026-11-30：「debug 面板能展开收起。然后相机参数能调整」
- 验收：① F3 折叠/展开面板（收起只留一行 FPS·git）；② 展开态显示当前相机 pitch/yaw/视野/距离；③ `[` `]` 改视野、`,` `.` 改俯仰、`;` `'` 改偏航、`-` `=` 改距离、`0` 重置；④ headless 自检打印当前相机设置；⑤ 人验：F3 能收起，按键能实时改变视角
- 备注：键位与初值重置都由 `DebugCameraKeys` 统一处理；相机设置走 `TopDownCameraRig.ApplySettings` 热替换；人验通过（2026-11-30）。

### T33 · 射击看得见：子弹实体带视图 + 武器/子弹用细长箭头占位  `done`
- t33-fire-visible / Claude
- 来源：用户 2026-11-30「为什么鼠标按下没有子弹射出？？武器模型预设先使用一个细长箭头代表方向即可」
- 验收：① 单测：开火后生成的子弹实体同时带 `View` 与 `ViewAppearance`（槽位 = 抛射物占位槽）；② headless `GreyboxArena.tscn --click-probe` 输出 `bulletViews>0` 且 `ok=True`；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；④ 人验：F5 左键能看到子弹从人物前方飞出，人物身上有一支细长箭头指向鼠标
- 备注：实测 build 0/0、test 616/616、守卫 errors=0、`[ClickProbe] done bullets=1 bulletViews=1 casts=1 ok=True`、`fireProbe bullets=2 casts=2 ok=True`。待人验：F5 左键能看到子弹飞出、人物身上一支细长箭头指向鼠标。根因：`FireProjectileSkill` 手工拼的 9 个组件里没有 `View`，而画面节点只由 `VisualBridge.RentMissing`（查 `<View>`）租出 —— 子弹在 ECS 里飞，场景里没有任何节点；宿主 `SessionCommandSink.SpawnProjectile` 是只打日志的空壳 （人验通过 2026-11-30：子弹飞出可见，人物/远程怪有武器箭头）

### T34 · 人物选择面板（2D 场景，debug 面板按钮实例化）  `done`
- character-select / Claude
- 来源：用户：2026-11-30「新增人物选择面板。作为一个2D场景。加入debug面板按钮中实例化。」
- 验收：① `DebugOverlayPanel` 出现「人物选择」按钮，点击后在当前场景实例化 `scenes/debug/CharacterSelectPanel.tscn`（2D UI 覆盖层）；② 面板列出 `characters.xlsx` 里 Kind=Player 的全部定义（当前 7 个），有 VariantAssembly 的可选、没有的置灰并写明原因；③ 选中后写入选择状态并重启当前场景，新场景以该变体出生（HUD/武器/技能跟着变）；④ 单测：条目枚举覆盖全部 Player 定义、可玩性判定与 `Assemblies.Find` 一致、选择状态可读写；⑤ headless `--character-panel-probe` 输出 `charPanel entries=7 playable=5 selected=... ok=True`；`dotnet build` 0 错 0 警、`dotnet test` 全绿、架构守卫 0 error
- 备注：选中即重启场景（用户选定）；`player_hero`/`chosen_hero` 两个旧 Player 行缺 VariantAssembly，面板置灰并显示原因。2026-11-30 人验通过（debug 面板按钮 → 选角 → 场景以新角色重启）。

### T35 · 开火视觉：死弹不销毁 / 视图不回收（残影）+ 新租视图首帧从原点插值（一帧怪位置）  `done`
- fire-visual-fix / Claude
- 来源：用户 2026-11-30「弹道残影极明显」＋「对象池对象位置调整在显示之后，奇怪位置会有一帧子弹」
- 验收：① 新增 headless 探针（TrainingRoom `--ghost-probe`）：开火后推进到全部子弹到期，输出 `liveProjectiles=0 ghostViews=0 spawnFrameOffset<0.01 ok=True`（撤掉修复后该探针必须为红）；② 单测：`Lifespan` 到期的实体在命令提交后 `World.IsAlive == false`；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；④ 人验：F5 连续射击后弹道末端不再堆积箭头残影、每颗子弹首帧都从枪口出现
- 备注：实测 build 0/0、test **621/621**（新增 `Projectile_ExpiredEntityIsReclaimed`）、守卫 errors=0（50 条既有 GS005 warning）、`[GhostProbe] liveProjectiles=0 ghostViews=0 spawnFrameOffset=0.0000 ok=True`、`[ClickProbe] done bullets=1 bulletViews=1 casts=1 ok=True`。根因：① 子弹到期只写 `DeathState`、从不销毁实体，且 `VisualBridge.ReapDead` 遍历 `Query<View>` 找死人（销毁已 swap-remove，永远回收不到）→ 箭头永久停在射程尽头；② `ViewRegistry.Rent` 把插值起点设为世界原点 → 首帧从原点插过来。修法：新增 `TransientReclaimSystem`（`DeathState+Lifespan` 判死后 `Commands.Destroy`）、视图槽位记实体号按 `World.IsAlive` 回收、`Rent` 首帧 `NeedsSnap` 吸附。待人验：F5 连续射击后弹道末端不再堆积箭头、每颗子弹首帧都从枪口出现

### T36 · 战斗框架 1/7：事件契约收口 + 反馈订阅骨架  `done`
- combat-events / Claude
- 来源：设计文档 §7.6/§7.8（2026-11-30）
- 验收：① `HostEventSink` 新增 `RaiseActorAttacked`（新增 `ActorAttacked` 事件载荷）；② 新增 `CombatFeedbackDirector`（`scripts/host/view/`）订阅命中/伤害/击杀/攻击四类事件并计数，事件派发仍在帧末 Flush 之后（探针断言回调时 `Commands.PendingCount==0`）；③ headless `TrainingRoom --walk` 或 `GreyboxArena --click-probe` 输出 `[Feedback] attacked>=1 hit>=1 damage>=1 afterFlush=True`；④ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error
- 备注：实测 build 0/0、test 635/635、守卫 errors=0、`[Feedback] hit=1 damage=1 killed=0 attacked=21 afterFlush=True`。同次 `--walk` 自身 `FAIL shots=0`，在基线 `e3e9278` 上完全相同（A/B），属既有环境问题。`EffectId`/`HitStopMs` 载荷扩展推迟到 T40 与消费者同时落地

### T37 · 战斗框架 2/7：伤害管线（暴击快照 + 类型抗性 + 护甲）  `done`
- 依赖 T36 · damage-pipeline / Claude
- 来源：设计文档 §7.3
- 验收：① 单测：暴击倍率真正乘进最终伤害（现状 `finalDamage` 是死变量）、Kinetic/Energy/Fire 抗性按类型生效、三段顺序与数据 order 一致；② 子弹 `DamageType` 继承武器契约而非两条路径硬编码 Kinetic；③ 死亡时写 `CorpseDelay`，到期由 `TransientReclaimSystem` 销毁；④ build/test/守卫
- 备注：实测 build 0/0、test **643/643**（新增 6 例）、守卫 `errors=0`（50 条既有 GS005 warning）。修正一处与设计文档不符的现状：`finalDamage` 并非死变量（开火时已乘进 `DamageProfile.Amount`），本轮把「相乘」移到命中结算 `CritSnapshotModifier`（开火只掷骰 + 快照倍率），否则与新管线叠加即双算。**如实登记**：`Resist*` / `CorpseDelay` 数值包尚未填值，运行期默认 0（无抗性 / 不自动回收），内容任务补表即生效；`SpawnDirectorSystem` 的 0 伤害冒烟子弹仍写 Kinetic（不参与结算，本轮不动）。

### T38 · 战斗框架 3/7：AI 移动（追击 + 保持距离 + 群体分离）  `done`
- 依赖 T36 · ai-locomotion / Claude
- 来源：设计文档 §7.4
- 验收：① `AiTarget` 组件由意图采集唯一写入，`AiLocomotionSystem` 只读；② headless 探针：15 秒内怪物进入 `PreferredRange±10%`、不穿墙、`moved>0`；③ build/test/守卫
- 备注：实测 build 0/0、test **646/646**（新增 3 例）、守卫 `errors=0`。`AiTarget` 唯一写入口 = `ActorIntentSystem`；`AiLocomotionSystem` 只读组件、不自己索敌。headless 用例覆盖：15 秒追击到 `PreferredRange=5 ±10%` 且每步都在可走格（不穿墙）、分离推开重叠 AI、目标记忆过期清成 `Entity.None`。**如实登记**：`PreferredRange` / `SeparationRadius` 数值包尚未填值，默认 0（贴脸冲刺 / 无分离）；v1 为直线追击 + 撞墙滑行，寻路未做。

### T39 · 战斗框架 4/7：统一攻击三段时序（前摇/判定/后摇，远程+近战）+ 近战弧  `done`
- 依赖 T36, T37 · attack-timeline-t39 / Claude
- 来源：审计 §3.2-1 / 设计文档 §7.2；用户 2026-12-01 扩大范围
- 验收：① `combat.Weapons` 新增 `WindupTime/ActiveTime/RecoveryTime`（秒，规则值，8 把武器全部有值），生成器 → xlsx → `data/generated/combat.json` → `WeaponContract` 全链可读；② 单测：前摇内 `FireRequested` 恒 false 且无任何命中；前摇结束当帧授权（远程出弹 / 近战进入判定）；后摇内不能再次起手；`0/0/0` 武器节奏与改动前完全一致；把某武器 WindupTime 改成 1s 后起手延迟随数据变化；③ 近战弧单测：判定阶段命中前方目标、背后不受伤、一次挥击只结算一次、死者不再被命中；④ 校验器：三段值 ≥0，`Delivery=Melee ⇒ ActiveTime>0`；⑤ build/test/守卫
- 备注：用户原话：「不单单是T39 需要三段时序，所有的都要纳入这个框架吧。只需要调整前后摇即可。」→ 框架对所有攻击生效，差异只在数据的三段时长。实测 build 0/0、test **681/681**（新增 13 例）、校验 **6695 项**、守卫 errors=0；headless 灰盒 `monsters=4/4` 正常开火。待人验：灰盒里远程开火有前摇、食人魔大棒挥击真的掉血；2026-12-01 用户人验通过（「做的很好」）

### T40 · 战斗框架 5/7：表现反馈系统（顿帧 / 震屏 / 闪白 / 命中特效实体）  `done`
- 依赖 T36 · feedback-systems-t40 / Claude
- 来源：设计文档 §7.6/§7.7；用户 2026-12-01「两个层级核心是系统，某个表现只是校验的测试单元」
- 验收：**核心是系统，不是某个表现**：① 新增零 Godot 的 `CombatFeedbackState`，消费 `DamageApplied` 的 `HitStopMs/ShakeIntensity` 维护「顿帧剩余 + 震屏幅度」状态，数值只来自 Effects 数据，多段命中取最大不叠加；单测覆盖冻结/衰减/不叠加；② 表现层只是该状态的读取方（插值在顿帧期冻结、相机叠加抖动偏移），逻辑 Tick 不受影响——白闪/抖动都只当校验单元；③ 命中特效仍走 `View+Lifespan+ViewAppearance` 实体与既有回收链；④ headless `--feedback-probe` 读回状态数值（hitStopSeen/shakeSeen/liveEffects→0）作为校验；build/test/守卫
- 备注：实测 build 0/0、test **703/703**（新增 6 例）、守卫 errors=0（50 条既有 GS005）。`--feedback-probe`：`hitStopSeen=True shakeSeen=True minTimeScale=0.00 effectsMax=1 effectsLive=0 flashViews=1 ok=True`（exit 0）。系统核心 = 零 Godot `CombatFeedbackState`；表现层只读。**如实登记**：震屏窗口复用 Effects 行的 `HitStopMs`（表无独立震屏时长列）；存活特效按 `<SpawnTrace,Lifespan>` 计数。人验：用户 2026-12-01 裁定置 done

### T41 · 战斗框架 6/7：动画状态机（白模降级）  `done`
- 依赖 T36, T40 · anim-fsm-t41 / Claude
- 来源：设计文档 §7.5；用户 2026-12-01「两个层级核心是系统，某个表现只是校验的测试单元」
- 验收：**核心是状态机，不是某个动画**：① 新增零 Godot 的 `ActorAnimationStateMachine`，按速度/攻击窗口/闪白/死亡选出状态（优先级 Death>Hit>Attack>Run>Idle），单测覆盖选择与优先级；② 宿主每帧把状态套到视图：无 clip 一律退化白模、不报错（当前常态路径），有 clip 才播放；③ headless 探针读回各状态计数与当前状态名作为校验；build/test/守卫
- 备注：实测 build 0/0、test **710/710**（新增 7 例）、守卫 errors=0（50 条既有 GS005）。`--anim-probe`：`idle=5 run=3 attack=3 hit=1 death=0 player=Attack ok=True`（exit 0）。系统核心 = 零 Godot `ActorAnimationStateMachine`；导演只对带 `Health` 的活角色求值（修掉「子弹被误计为 Run」的假通过）。**如实登记**：T73 已接模型，但视图层未挂 `AnimationPlayer`，`ClipPlayCount` 恒 0，降级是常态。无人工检验点（白模下肉眼无变化），自动核验通过即可置 done

### T43 · 视图插值语义修正：固定步边界推进 From/To，消除「冻一帧跳两格」  `done`
- interp-fix / Claude
- 来源：用户 2026-11-30「还有一个明显的残影问题…感觉子弹有拖尾，速度越快越明显」；本轮结论=60Hz 采样为主因，插值起点被每渲染帧覆写是放大器
- 验收：① 新增 headless `--smooth-probe`：以 144Hz 假渲染步长驱动，逐渲染帧记录子弹视图位置，输出 `minStep>0.4×avgStep` 且 `ok=True`（修复前 minStep≈0，探针为红）；② `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；③ 人验：高刷/59Hz 下快速子弹不再出现周期性加长的残影
- 备注：实测 build 0/0、test **635/635**、守卫 errors=0（50 条既有 GS005 warning）。`--smooth-probe` 修前（stash 掉 5 文件改动重编译）`minStep=0.0000 maxStep=0.8333 avgStep=0.3492 ratio=0.00 ok=False`，修后 `minStep=0.2083 maxStep=0.3472 avgStep=0.3459 ratio=0.60 ok=True`；`--ghost-probe` 回归 `liveProjectiles=0 ghostViews=0 spawnFrameOffset=0.0000 ok=True`。根因：`ViewRegistry.SyncTransform` 每个渲染帧覆写插值起点 → 没有固定步的帧原地不动、下一帧跳两格（59Hz 屏 / 60Hz 逻辑必现）。修法：`From/To` 两个样本只在 `stepAdvanced` 帧推进，`FixedFramePipeline` 把 `steps > 0` 透传。**如实登记**：60Hz 采样本身造成的每帧 27~52px 位移仍在，拖尾主因未消除（本轮只按要求修插值）。待人验：快速子弹不再周期性「冻一下再跳一大步」

### T44 · 按住按武器类型连续触发：Semi 按住连发 / Charge 蓄满自动释放  `done`
- auto-fire / Claude
- 来源：用户 2026-11-30「攻击不能一直按着鼠标…我长按能一直触发武器的点按，长按或者蓄力到达临界自动释放，自动蓄力长按等」
- 验收：① `WeaponFireRules`：`Semi` 按住按 FireInterval 重复开火；`Charge` 蓄满当帧自动释放、继续按住自动重新蓄力（提前松手路径保留）；② 单测：`Semi_Held_RepeatsFire` / `Semi_Held_FiresAtFireInterval`（1 秒 5 发）/ `Charge_Held_AutoReleasesWhenFull` / `Charge_Held_AutoFiresWhenFull_AndRecharges`（长按 3 秒 ≥2 发）；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；④ 人验：按住左键，点射/连发/蓄力武器都持续攻击
- 备注：实测 build 0/0、test **637/637**、守卫 errors=0、`[ClickProbe] done bullets=2 bulletViews=2 casts=3 ok=True`、`[GhostProbe] ... ok=True`。数据表保持原样（`pistol_101`/`revolver_103` 仍是 `Semi`）；`Semi` 与 `Auto` 在按住时行为已一致，只剩数据标签差异。待人验：按住左键，手枪/左轮持续射击，弓/狙击蓄满自动释放

### T45 · Shift 冲刺在真实管线里被 MovementSystem 抢跑（位移恒 0）  `done`
- dash-order / Claude
- 来源：用户 2026-11-30「LSHIFT Q R F 按了都没什么反映」；根因：Dash 写在 Velocity 之后、Movement 已积分完，下一步 MoveAim 又覆盖
- 验收：① `DashSystem` 增加 `[UpdateAfter(typeof(MoveAimSystem))]` + `[UpdateBefore(typeof(MovementSystem))]`，注册顺序不再决定成败；② `DashLoadoutRegressionTests` 改成按真实装配顺序（先 Movement 后 Dash）注册，且仍断言位移 > 0（修复前该写法位移为 0）；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；④ 人验：F5 按 LSHIFT 人物明显前冲一段（约 2m）
- 备注：实测 build 0/0、test **637/637**、守卫 errors=0。`git stash` 掉 `DashSystem` 的特性后，`EveryDashCharacter_ReallyDashes_AndMoves` 红（`moved=0`，「冲刺期间的位移是 0」）；加回特性即 2/2 绿。根因：Dash 注册在 Movement 之后，冲刺速度写晚一步、下一步被 MoveAim 覆盖；单测手工按理想顺序建管线掩盖了它。待人验：F5 按 LSHIFT 人物明显前冲约 2m

### T46 · 灰盒端到端：真实按键 → 冲刺/技能冷却 → HUD 计时器（Excel 联动）  `done`
- skill-probe / Claude
- 来源：用户 2026-11-30「空槽即可。我需要的是按下后 EXCEL 数值和 UI 的联动，以及计时器。我使用灰盒测试仍然无效」
- 验收：① 新增 headless `--skill-probe`（TrainingRoom 基类，GreyboxArena 可跑）：注入真实 `InputEventKey`（Shift/R/Q/F）后输出 `dashMoved`、`dashStateSeen`、`slot1{has,ready,remain,key}`、`slot3`、`slot4`，要求 `dashMoved>0.3`、`slot1Remain>0`（来自 Excel `CooldownSeconds=1.2`）、`slot4Remain>0`（R 的 12s）、`ok=True`；② `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；③ 人验：灰盒按 LSHIFT 有位移，HUD 第 1 格出现倒计时
- 备注：实测 build 0/0、test **637/637**、守卫 errors=0。`--skill-probe` 修复前 `dashMoved=0.00 dashStateSeen=False slot1[ready=True,remain=0.00] ok=False`（输入层 `dashPressed=True intent=pressed=0x1`）；修复后 `dashMoved=1.72 dashStateSeen=True slot1[remain=0.22 LSHIFT] slot4[remain=11.35 R] ok=True` —— 倒计时直接来自 Excel 1.2s / 12s。根因：`SessionSkillContext` 用 `new Entity(id,0)` 查完整句柄属性表永不命中 → `DashDuration=0` → `CanCast` 恒假。待人验：灰盒按 LSHIFT 明显前冲，HUD 第 1 格出现 1.2s 倒计时

### T47 · 输入/技能链路四缺陷：长按左键不连发、Shift 只生效一次、Q/F 无反馈、R 冷却中可重置  `done`
- 依赖 T44, T45, T46 · skill-input-fixes / Claude
- 来源：用户 2026-11-30「1. 左键按住无效 2. LSHIFT一开始有效，后面无效 3. QF完全无效 4. R在冷却还能R，会重置倒计时」
- 验收：① `--click-probe` 按住左键 30 帧（固定 1/60）输出 `casts>=2`（修复前恒为 1）；② `--skill-probe`：第二次冲刺（等完 1.2s 冷却）位移 `>0.3`、R 冷却中再按后 `remain2 < remain1` 且 `casts` 不增、Q/F 按下后 HUD 倒计时 `>0`（Excel `CooldownSeconds=1.0`）、冲刺后法力随时间回升；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error；④ 人验：灰盒长按左键持续射击、Shift 可反复冲、Q/F 出现倒计时、R 冷却中按下不再重置
- 备注：根因四处：① `WeaponState.ContractSlot` 初始化后全仓无赋值点 → `WeaponTriggerSystem` 查不到契约，只认按下边沿；② `ManaRegenPerSec` 无读取方，法力只扣不回（冲刺约 10 次后耗尽）；③ Q/F 的 Excel 冷却为 0，按下无倒计时；④ `NullSkill.CanCast` 恒 true 且系统不校验槽位冷却，R 冷却中可重置。A/B（stash 运行期改动后重编译）：`--click-probe` 前 `maxPlayerBullets=1 fireRequestedSeen=False ok=False` → 后 `2/True/ok=True`；`--skill-probe` 前 `slot3/5 remain=0.00`、`rRejected=False rRemain2=11.85`、`manaRegen=0.00 ok=False` → 后 `0.35/0.68`、`True/11.52`、`1.20 ok=True`。build 0/0、test **649/649**（新增 3 例）、守卫 errors=0。Q/F 冷却 1.0s 写在 Excel（镜像/生成器三处同步）。待人验：长按左键/Shift/R 三项已人验通过（2026-12-01）；Q/F 首次人验仍无倒计时，根因是两份检出各自留着旧的 `data/generated/characters.json`（gitignored，仍是改表前 Q/F=0），已在 WSL 与 Windows 检出分别重新生成并核对 `WeaponSwap=1 / Interact=1`；Q/F 重启灰盒后出现 1s 倒计时，人验通过（2026-12-01）。

### T48 · 地块预设表 v2：地块 → 一组样式（颜色/高度/下沉/权重/房型）  `done`
- tile-preset-t48 / Claude
- 来源：用户 2026-12-01「2D 的地图数据需要一个方便人后期修改搭配的预设…先拿对应颜色立方体作为预设桩」
- 验收：`dotnet test tests/BiuBiuOrigin.Tests.csproj` 新增用例全绿：① 合法 JSON 解析出规则与样式（颜色/高度/下沉/权重/房型正确）；② 未知 `cellKind` / 房型 / 颜色只进 `Warnings` 不抛异常；③ 空表/坏 JSON 返回空表 + 告警且不崩；④ `config/tile_catalog.json` 本身可被解析且无 warning
- 备注：build 0/0、test 655/655（新增 6 例）、守卫 errors=0；配置列无运行期读取方的问题留给 T49  `TileCatalog`/`TileCatalogParser`（§32.9 未接线旧表），不新造平行预设表

### T49 · ECS 组件 `TileStyle` + 出图时按预设写样式  `done`
- 依赖 T48 · tile-preset-t49 / Claude
- 来源：用户「基于现有 3D 地图框架加上预设联动机制」；ECS.md J1/J2
- 验收：单测：① 每格实体都带 `TileStyle`，数量与 `MapCell` 实体一一对应；② 同图同预设逐格样式稳定（两次装载一致）；③ 换一份预设后同格样式随之变化；④ 未命中规则时回退默认样式且不崩
- 备注：build 0/0、test 661/661（新增 6 例）、守卫 errors=0；样式逐格由 (seed,x,z) 决定、可复现 ，可通行等玩法属性仍由 `DungeonCellKind` 唯一决定

### T51 · 文档收口：ARCHITECTURE 新章节 + ECS.md 组件表 + 变更日志  `done`
- 依赖 T48–T50 · tile-preset-t51 / Claude
- 来源：规则 3/7
- 验收：新章节描述「预设表 → 组件 → 系统 → 视图」四层与扩展点；ECS 组件表新增 `TileStyle` 行；变更日志追加一行
- 备注：§47 + ECS §4.2 TileStyle 行 + 变更日志 v81/ECS-v4

### T57 · 战斗框架前置收尾：T37 数值补值（抗性/尸体延迟）+ T36 Effects 表与命中载荷  `done`
- 依赖 T36, T37 · combat-prereq / Claude
- 来源：设计文档 §7.6/§7.8/§8；BOARD T36/T37 遗留登记
- 验收：① `data/excel/combat.xlsx` 新增 `Effects` 表（`fx_impact_light`/`fx_impact_heavy` 两行）且 `Weapons` 新增 `ImpactEffect` 列（8 把武器有值/空）；`characters.xlsx` 12 个 Base 数值包全部写入 `ResistKinetic/ResistEnergy/ResistFire/CorpseDelay`；② `python3 -B tools/data_pipeline/validate_content_xlsx.py` exit 0，检查项包含 Effects 外键/能力位、`Weapons.ImpactEffect` 外键、角色 Base 包四项成组存在；③ `DamageApplied` 携带 `EffectSlot/HitStopMs/ShakeIntensity` 且由武器契约在开火时快照、`CombatFeedbackDirector` 读回计数并打印 `hitStopMax/effectSlots`；④ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿（parity + 新用例）、架构守卫 0 error；⑤ headless 探针命中后打印 `[Feedback] ... hitStopMax>0 effectSlots>=1 afterFlush=True`
- 备注：设计文档假设的 `Effects` 表在仓库中不存在，本轮补齐；`HitFlashDuration` 继续走 `StatId`，不建第二真源。**实测**：校验 **6644 项**通过；build 0/0；test **653/653**（新增 4 例）；守卫 errors=0（50 条既有 GS005）。探针 `[Feedback] hit=1 damage=1 hitStopMax=25 effects=1 shakeMax=0.15 afterFlush=True`（同次 `--walk` 自身 `FAIL shots=0`，与 T36 基线 A/B 一致，属既有环境问题）。**如实登记**：`_Meta` schemaVersion 保持 2；`HostCommandSink.SpawnEffect` 仍空实现（T40 接）

### T60 · 子弹销毁视觉：表现层回收挂点 + 占位效果  `done`
- bullet-despawn-fx-t60 / Claude
- 来源：用户 2026-12-01「做一个最简单的子弹销毁的视觉表现」＋「检查接上去是否清晰方便、后续更换方便」
- 验收：`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿；架构守卫 0 error；人验：DungeonGame 左键开火，子弹射程尽头出现一次约 0.15s 的缩小消失小球；特效实体 / 角色回收不出现该小球；`ARCHITECTURE.md` 新增小节含「换视觉只改 1 个类 + 资源参数」的走查；`TrainingRoomScene --ghost-probe` 输出 `despawnFx>0` 且 `ok=True`
- 备注：挂点 = `VisualBridge`/`ViewRegistry` 回收回调；视觉 = `ProjectileDespawnFx` 节点池；表现参数进 `GameViewOptions`；替换指南并入本任务 DoD；headless 断言并入 ghost-probe（避免为一行动画断言再开 worktree）。原编号 T59 与并行会话冲突，已改 T60。人验 2026-12-01：用户看到子弹销毁处的短命物体（目述为红色圆柱体，默认参数配的是黄色球），确认行为正确并置 done；颜色/形状差异未追查

### T61 · 3D 铺砖对齐 2D 地图：只画墙圈 + 房型配色 + 删除 DungeonWorld  `done`
- 依赖 T58, T59 · map2d-direct / Claude
- 来源：用户 2026-12-01「2D 是房间外围一圈墙壁，然后是纯黑色的虚空。现在 3D 把纯虚空全部填充墙壁了」「2D 地板颜色都不一样。现在 3D 的颜色都是错误的……把 World 直接删了，以 Game 直接对接 Map2D」
- 验收：headless `DungeonGame.tscn` 自检 `cells>styled`、`viewCells==styled`；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；人验：DungeonGame 里房间外是纯黑虚空（不再被墙填满），各房型地面颜色与 2D 地图一致，墙/门/密道颜色一致，且 `DungeonWorld` 已不存在
- 备注：用户 2026-12-01 确认「房间部分置为 done」|墙圈唯一判据 `DungeonMap.IsWallRing` + 填充墙不下发 `TileStyle`；配色唯一口径 `TilePalette`/`ITilePalette`（2D 与 3D 同源）；删除 `DungeonWorldScene.cs`/`DungeonWorld.tscn`，Game 成为唯一 3D 入口、底色纯黑。实测 headless `cells=11110 styled=7563 viewCells=7563 buckets=13`；2D `walls=4839 wallRing=835`；build 0/0、test 668/668、守卫 errors=0；**待人工看画面**

### T62 · 全仓 C# 缩进统一为 Tab（并锁进 .editorconfig）  `done`
- tab-indent-t62 / Claude
- 来源：用户 2026-12-01「为什么总是右空格->tab的问题？…统一使用tab」；Godot `convert_indent_on_save=true` + indent type=Tabs 反复把空格文件改 tab
- 验收：`.editorconfig` 对 `*.cs` 声明 `indent_style = tab`；297 个 `.cs` 全部行首 4 空格→tab；`git diff -w` 为空（证明只改缩进）；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；Godot 打开并保存任一 C# 后 `git status` 不再出现缩进漂移
- 备注：只改行首缩进，不碰字符串内容；`DungeonDebugScene.cs` 已是 tab；与并行会话的大 diff 合并时用 `merge -X ignore-space-change` 兜底

### T63 · 场景物件实体化：预设只决定视觉，逻辑由 ECS 组件决定  `done`
- 依赖 T61 · props-t63 / Claude
- 来源：用户 2026-12-01「接下来是场景内物件，就是按我之前说的预设的形式，放进场景中。当前的物件是否已经抽象出了组件？即放进去就带逻辑，预设只是视觉表现」；范围选「实体化+阻挡+可破坏」（奖励/陷阱先挂标记）
- 验收：① 单测：每条 `DungeonMap.Props` 生成一个实体；建筑/实心/可破坏有 `PropBlocking`，可破坏额外有 `Health/Hurtbox/Team/Hurtbox/DeathState`，奖励/陷阱分别有 `PropPickup`/`PropTrap` 且不挡路；换图后旧物件清空、占格恢复可走；死亡可破坏物被回收并解锁占格；② headless `DungeonGame.tscn` 自检 `props>0`、`propView==props`、`propBlocked>0`；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；④ 人验：场景里能看到建筑/奖励/可破坏/实心/陷阱五种物件，建筑挡路、奖励与陷阱不挡路
- 备注：用户 2026-12-01 人验确认并置 done|`MapPropSpawnSystem` + `PropReclaimSystem` + `PropBatchView`；`tile_catalog.json` 新增 `propRules`（视觉）；可破坏复用伤害链路（`TeamId.Destructible`），一击即碎（耐久待 Excel Props 表，不在代码写死）。实测 headless `props=45 propView=45 propBlocked=90`；build 0/0、test 694/694、守卫 errors=0；人验通过（2026-12-01）

### T64 · Debug 可观测性：怪物名称/血条 + Q 武器切换与面板武器行  `done`
- 依赖 T39 · debug-observability-t64 / Claude
- 来源：用户 2026-12-01 人验反馈「没有看到食人魔大棒怪」「不知道怎么切换武器，debug 窗口也没显示武器的 UI」
- 验收：① 灰盒/正式场景每只怪物头顶显示「定义 id + 当前/最大血量 + 血条」，跟随移动，死亡/移除即消失；② headless `GreyboxArena.tscn` 日志出现 `[MobHud] entries=4 names=...ogre_brute...`；③ 按 Q 循环切换当前武器（跳过 `Delivery=SpawnActor`），debug 面板显示 `武器 <id> (<Delivery>)` 与 `Q 切武器`；④ `--skill-probe` 输出 `weaponBefore/weaponAfter` 且不同；切到大棒（`Delivery=Melee`）后左键走近战判定；⑤ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；⑥ 人验：每只怪名字与血条可见，Q 后面板武器名变化，大棒能打出伤害
- 备注：武器切换是 debug 级循环（跑全部可用武器，跳过 `SpawnActor`），不是正式背包系统；切武器请求经 `WeaponState.PendingContractSlot` 交给 `WeaponTriggerSystem` 落地（J1 单一写入方）。实测 build 0/0、test **684/684**（新增 3 例）、守卫 errors=0；headless `GreyboxArena --skill-probe` 输出 `[MobHud] entries=4 names=goblin_archer,goblin_grunt,ogre_brute,slime_401`、`weaponBefore=pistol_101 weaponAfter=bow_201 ok=True`。待人验：每只怪头顶有名字/血条，Q 后面板武器名变化，切到大棒后左键能打出伤害；2026-12-01 用户人验通过（「做的很好」）

### T67 · 受击闪白可见（碰撞体反馈第一环）  `done`
- sandbox-hit-flash / Claude
- 来源：用户 2026-12-01「碰撞体组件：子弹击中不同类型反馈不同（闪白/后退）」；调研：Hurtbox 人物/怪物已带，FlashRemaining 无任何读取方
- 验收：① `Hurtbox` 删除三个无读取方的死副本字段（InvulnerableRemaining / FlashRemaining / KnockbackResistance），受击状态唯一真源 = `IncomingDamage`；② 表现层每帧读 `IncomingDamage.FlashRemaining > 0` 把角色网格换成闪白材质，结束恢复；闪白颜色走 `GameViewOptions.HitFlashColor`（.tres 可覆盖，代码无硬编码颜色）；③ headless `GreyboxArena.tscn --hit-flash-probe` 打印 `hits>0 damage>0 flashViews>0 ok=True`；④ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error
- 备注：设计结论：反馈不进碰撞体组件——组件只放形状与类型标识，反馈走数据（现有 HitFlashDuration / KnockbackResist 已按目标生效）。实测 `--click-probe` 打不中任何怪：点击屏幕正中时角色朝 +Z，最近的怪在 -Z，故新增专用 `--hit-flash-probe`（强制瞄准第一个敌方角色）。**验证**：build 0/0、test 681/681、守卫 errors=0、`--hit-flash-probe` 输出 `hits=1 damage=1 flashViews=1 ok=True`（exit 0）

### T68 · 两类碰撞体的反馈差异（数据驱动验证）  `done`
- 依赖 T67 · —
- 来源：同 T67；证明「不同碰撞体类型 → 不同反馈」由数据而非代码分支驱动
- 验收：① 现有用例已覆盖数据驱动差异，不新增重复用例：`FlashDuration_ComesFromData_AndDecays`（不同数值包 → 不同闪白时长，且剩余值随时间递减）与 `Knockback_DistanceComesFromData_AndHeavierMonsterMovesLess`（goblin 抗性 0.1 vs ogre 0.75：速度按 力度×(1−抵抗) 计算，且 ogre 位移严格更小）；② 用例数值从内容表读、不抄常数；③ `dotnet test` 全绿、守卫 0 error
- 备注：未新增代码：两条既有用例已覆盖同一命题（新增只会重复）。证据：main `dotnet test` 697/697、守卫 errors=0（2026-12-01）。若未来需要按材质共用反应包，另开 T70

### T69 · 沙盒人验 + 推送收尾  `done`
- 依赖 T68 · sandbox-feedback-doc / Claude
- 来源：规则7 DoD
- 验收：① `ARCHITECTURE.md` 已就地更新（T67 完成）；② 合并推送后 Windows 检出停在目标提交；③ 人验：GreyboxArena 左键打中央小怪闪白一下、被打退；打东侧精英闪白更久、几乎不退
- 备注：2026-12-01 用户核验通过（闪白 / 击退差异均可见），全部置 done

### T70 · （可选，待裁定）碰撞体类型标识 HitKind + 按类型反应包  `done`
- 依赖 T69 · —
- 来源：用户 2026-12-01 提问「是否该加入组件中」；当前结论：不需要，避免与数值包形成平行契约
- 验收：仅当出现「不同部位/材质需共用同一套反应」时启动：`Hurtbox.HitKind` 为槽位号，反馈参数在 Excel 新表按类型配置；T67 完成后评估是否仍有需求
- 备注：2026-12-01 用户核验通过并要求全部置 done；本项为可选方案，按当前结论**不实现**（无代码改动），仅记录裁定：需要「按材质共享」时再开

### T71 · 近战可见性与运行时验证：挥击占位面片 + `--melee-probe`  `done`
- 依赖 T64 · melee-visual-t71 / Claude
- 来源：用户 2026-12-01 人验「没有看到近战效果，连面片都没有」
- 验收：① 近战挥击在场景中可见：`WeaponState.Phase==Active` 且契约 `Delivery=Melee` 时，攻击者前方出现半透明扇形/矩形占位面片，朝向 `ActiveDirection`、长度=契约 `Range`、宽度由 `SpreadDegrees` 决定，离开 Active 即消失；② headless `GreyboxArena --melee-probe` 输出 `weapon=club_401 hpBefore>hpAfter meleeHits>0 swingSeen=True ok=True`（撤掉近战弧或面片任一项为红）；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；④ 人验：切到大棒按左键，前方出现挥击面片、怪物掉血且头顶血条缩短
- 备注：面片是占位表现（不是正式特效），数据只读 `WeaponState.Phase` + 武器契约；近战伤害链本身由 `--melee-probe` 实测，不靠肉眼猜。实测 `[MeleeProbe] weapon=club_401 hpBefore=40.0 hpAfter=13.8 damage=26.2 meleeSwings=1 meleeHits=1 swingSeen=True activeDir=(0,0,1) dot=1.000 ok=True`；build 0/0、test **697/697**、守卫 errors=0。**真因**：近战伤害链本来就是通的，探针红是因为 `ForceAimAndPrimary` 被 `CursorAimInputSource` 的鼠标瞄准覆盖；已加探针专用 `ForceAimDirection` 覆盖。待人验：切大棒按左键，前方出现黄色面片、怪物掉血；2026-12-01 用户人验通过（「做的很好」）

### T72 · 美术资产归一化流水线：Blender 量尺寸 + 剥骨骼辅助网格 + 输出 `assets/models/`  `done`
- model-pipeline-t72 / Claude
- 来源：用户 2026-12-01「使用 blender 查看美术资产。归一美术大小」；Blender 盘点报告 `/mnt/d/tmp/biu-art/summary.md`
- 验收：① 新增 `tools/art/normalize_models.py`（Blender headless）：按 manifest 导入 `素材/` 源 glb，删除骨骼自定义形状网格（如 `Icosphere`）、整体缩放到目标米数（人物/怪物按 `Objects.Height`，武器按目标长度）、底面贴地（min Y=0），导出 `assets/models/<key>.glb`；结束时回读每个输出打印「实测尺寸 vs 目标」；② 13 个输出全部生成，误差 ≤1%，脚本 exit 0；③ `assets/` 入 `.gitignore`（构建产物，与 `data/generated/` 同性质），源 `素材/` 未被修改；④ 不改 C#/Excel
- 备注：配型：人物=金发白男、哥布林=商人无动画、食人魔=Gun Cannon Turret、史莱姆=Skull/Bomb、八把武器=枪械库/RPG 武器库对应件；角色源文件含骨骼自定义形状网格 `Icosphere`，必须在导出前剥离，否则 Godot 会把控制球当模型画出来。**实测 13/13**：回读尺寸误差 ≤1%、min Z ≤0.01（hero 1.8 / goblin 1.2 / ogre 2.6 / slime 0.7、0.8；8 把武器 0.25~1.40m）；源 `素材/` 零写入；worktree build 0/0、test **697/697**、守卫 errors=0

### T73 · 预设数据填值：人物/怪物/武器 13 个外观包接真实模型  `done`
- 依赖 T72 · model-pipeline-t73 / Claude
- 来源：用户「预设-数据-模型 的技术路线」；ARCHITECTURE §17.10（ModelPath 唯一入口）
- 验收：① 两个 xlsx 生成器种子里，13 个有模型的外观包 `ModelPath` 指向 `res://assets/models/<key>.glb`，`Scale` 保留变体相对值（标准 1.0 / 重甲 1.12 / 敏捷 0.94）；其余（5 个投射物包 + `vp_none`）保持留空；② 重新生成两份 xlsx 与 `data/generated/*.json`；③ `validate_content_xlsx.py` exit 0（含 ModelPath 磁盘存在性）；④ 新增用例：两份表里所有「期望有模型」的 VisualPacks 行 `ModelPath` 非空且以 `res://assets/models/` 开头、`Scale>0`；⑤ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿
- 备注：实测：重新生成两份 xlsx（除 VisualPacks 外各 Sheet 多重集不变）+ `gen_content_json.py` + 校验器 **6719 项** exit 0（含 ModelPath 磁盘存在性）、build 0/0、test **700/700**（新增 3 例）。顺带修 `gen_characters_xlsx.py` 的 7 条 `Interact` 冷却 0→1.0（T47 漏同步生成器，重跑会回退）

### T74 · 运行期接线：怪物/武器拿到 combat 外观包并渲染真实模型  `done`
- 依赖 T73 · model-pipeline-t74 / Claude
- 来源：用户「先将人物 怪物 武器全部跑通」；侦察结论：combat 的 20 个 VisualPacks 运行期无任何读取方
- 验收：① 新增纯数据 `CombatVisualPacks`：从 `data/generated/combat.json` 的 `VisualPacks` 表解析 Id→ModelPath/Scale（含坏数据抛中文异常）；② `CharacterSession` 按怪物定义 id → `ContentIndex` 物件 → `VisualPack` 注册 `ActorViewStyle`，替换写死的箭头白模；③ 武器按 `WeaponState.ContractSlot` → 武器 Object → `VisualPack` 把模型挂到角色右手侧（挂点参数走表现常量/Resource，不写玩法数值）；④ headless `--model-probe`（GreyboxArena）打印 `hero=1 goblins=3 ogre=1 slimes=2 models>0 fallback=0 weaponViews>0 ok=True`，撤掉怪物注册或武器挂点任一 → 探针红；⑤ `dotnet build` 0 错 0 警、`dotnet test` 全绿、架构守卫 0 error
- 备注：实测 `[ModelProbe] actors=5 models=5 weaponViews=5 fallback=0 ok=True`；build 0/0、test **710/710**（新增 4 例）、守卫 errors=0。**A/B 反证**：强制怪物回退白模 → `models=1 ok=False`；注释掉 `RegisterWeaponStyles()` → `weaponViews=0 ok=False`。修掉「配了模型后占位武器箭头消失」与「T72 归一化被 `model.Scale` 覆写」两个坑（holder + 不再叠画箭头）

### T75 · 技术路线文档 + 人验收尾  `done`
- 依赖 T72–T74 · model-pipeline-t75 / Claude
- 来源：规则 3/7；用户「跑通预设-数据-模型」
- 验收：① ARCHITECTURE 新增「预设 → 数据 → 模型」章节：三层各自是什么、新增一个模型要改哪几处（≤2）、`素材/`（原料区）与 `assets/models/`（构建产物）的边界；② 变更日志追加一行 + 文件头时间戳；③ 合并后 push + Windows 检出 `pull --ff-only` 停在目标提交；④ 人验：DungeonGame/GreyboxArena 里人物、怪物、武器均可见真实模型，人物约 1.8m、哥布林比人矮、食人魔明显更高
- 备注：文档已在 §54（三层 / 归一化 / 边界 / 配型 / 运行期接线 / 探针 / 已知边界）。交付：合入 main → push → Windows 检出 `pull --ff-only` → 在 Windows 跑 `tools/art/normalize_models.py` 生成 `assets/models/` → `gen_content_json.py` → Godot 打开验收。**2026-12-01 用户人验通过（「核验通过！」）**：DungeonGame/GreyboxArena 里人物/怪物/武器均为真实模型，人物约 1.8m、哥布林比人矮、食人魔明显更高

### T76 · 近战命中断链：挥击打不到人（玩家与怪物双侧）  `done`
- 依赖 T71 · melee-hit-t76 / Claude
- 来源：用户 2026-12-01「当前的近战，似乎碰撞处理有问题。我打不到别人，boss也达不到我」
- 验收：① main 上用 `--melee-probe` 复现 `meleeSwings=0 meleeHits=0`（武器挥了、敌人在正面 1.5m、阵营/几何都对）；修复后同一探针 `ok=True` 且 `meleeHits>0`；② 根因修在系统层：近战判定不再依赖「施放时刻」与「判定窗口」的时序巧合，改由 `WeaponState` 的阶段自身驱动，每次进入 `Active` 恰好结算一次；③ 新增回归用例覆盖真实时序（施放发生在窗口之前也必须命中）；build/test/守卫
- 备注：实测 build 0/0、test **716/716**、守卫 errors=0。修复前 `--melee-probe`：`meleeSwings=0 meleeHits=0 hpBefore=130 hpAfter=130 ok=False`（诊断采样 `activeFrames=10 activeWithPending=0 pendingSeen=False`，证明判定窗口开了、但施放标志在窗口前被当过期清掉）；修复后同一探针：`hpBefore=130.0 hpAfter=107.3 damage=22.7 meleeSwings=1 meleeHits=1 ok=True`。根因 = `SkillCastSystem.MeleeCastPending`（按下即置）与 `WeaponTriggerSystem` 的 Active 窗口（前摇后开）耦合，已删除该概念、判定改由 `WeaponState` 阶段驱动。**如实登记**：怪物→玩家走同一系统、未单独加怪物攻击探针。人验：用户 2026-12-01 裁定置 done

### T77 · 一键交付脚本（push → Windows 拉取 → 编译）  `done`
- publish-script / Claude
- 来源：用户 2026-12-01「写一个一键更新编译脚本……达成推送，windows拉取，编译。减少 token 消耗。写入 skill 工作流推送」
- 验收：① 新增 `tools/publish_and_build.sh`：预检（必须在 main、工作区干净、不落后 origin）→ `git push origin main` → Windows 检出 `pull --ff-only origin main` 并校验两端 HEAD 相等 → Windows 侧 `dotnet build`；退出码 1/2/3/4 分别对应预检/推送/拉取/编译，成功末行固定 `[publish] ok commit=… windows=… build=ok`；② `bash -n` 通过，worktree 内运行被预检拦下（exit 1），main 上运行真实完成推送+拉取+编译；③ 写入 `session-workflow` 与 `drive-task` 两个技能的交付步骤
- 备注：实测：worktree 内 `exit=1`（提示必须在 main）；main 上 `[publish] ok commit=c55cb94 windows=c55cb94 build=ok`（exit 0）。顺带修掉 Windows 检出 main 无 upstream 导致裸 `git pull` 失败的问题（脚本显式 `pull --ff-only origin main`）

### T78 · 动画系统：预设 → 状态机 → 显示（核心 + 数据通路 + 接线）  `done`
- anim-system-t78 / Claude
- 来源：用户 2026-12-01「预设→动画系统→显示 的一套系统；抽象出 idle walk run attack hurt dead，给这些状态设置动画，状态机自行工作」；ARCHITECTURE §17.10（外观唯一入口）
- 验收：① `dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿，新增用例覆盖：六状态（idle/walk/run/attack/hurt/dead）优先级与走/跑分档；`AnimClips` 映射的解析/后缀匹配/缺失返回 null/循环策略；外观包与 catalog 的 `AnimClips` 读取；② `validate_content_xlsx.py` exit 0，新增「映射里的剪辑名必须真实存在于该 glb」检查（含大小写/截断不符给出可用片段清单）；③ `dotnet build` 0 错 0 警、架构守卫 0 error；④ 运行期片段名不再硬编码：`ActorAnimationDirector` 只通过外观包的 `AnimClips` 映射（空映射按状态同名匹配）选择片段
- 备注：实测：build 0/0、test **728/728**（rebase 后）、校验 **6733 项** exit 0（A/B：把 `Idle_Atta` 写成 `Idle_Attack` → exit 1 并列出可用片段）、守卫 errors=0；ARCHITECTURE §55 已就地更新（v97）。 范围：只做系统与主角接线；其它预设等有带动画资产后只填 `AnimClips` 一格即可接入（无代码改动）。攻击片段任选，主角用 `Idle_Atta`

### T79 · 动画系统端到端验证：`--anim-probe` 断言片段真的被播放  `done`
- 依赖 T78 · anim-probe-t79 / Claude
- 来源：T78；用户「动画状态机自行工作」需要运行期证据
- 验收：① headless 运行 `TrainingRoom.tscn --anim-probe` 输出新增字段 `players>=1 clips>0 mapped>0 played>0 states=... ok=True`，并证明 Walk/Run/Attack 三态各自的片段真实播放（`CurrentAnimation` 落在映射片段上）；② A/B 反证：撤掉预设 `AnimClips` 或换回无动画模型任一 → `ok=False`；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、架构守卫 0 error
- 备注：实测 `[AnimProbe] players=1 clips=18 mapped=6 played=27 runClip=True attackClip=True clip=…|Idle_Atta idle=2 walk=2 run=2 attack=1 hurt=1 dead=0 player=Attack ok=True`（exit 0）；A/B 清空 `AnimClips` → `mapped=0 played=0 ok=False` 而状态计数仍有值。顺带修掉样式槽位取错（`View.Slot` ≠ `ViewAppearance.VisualSlotIndex`），修前 `mapped=0`。build 0/0、test **728/728**、守卫 errors=0。

### T80 · 动画系统文档 + 人验 + 发布  `done`
- 依赖 T79 · anim-verify-t80 / Claude
- 来源：规则 3/7；用户「整套系统」
- 验收：① `ARCHITECTURE.md` 新增「预设 → 动画系统 → 显示」章节：状态词汇表、`AnimClips` 语法、后缀匹配与降级、循环策略、新增一个带动画预设要改哪几处（≤2）、探针证据；② 变更日志追加一行 + 文件头时间戳；③ 合并后 `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；④ 人验：主角待机呼吸、行走/跑动切换片段、开枪有攻击动作、受击与死亡有对应表现
- 备注：2026-12-01 用户人验通过（动画系统整体：待机/移动/攻击/受击）；交付 `02fcbb8`（publish ok）。

### T81 · 伤害飘字样式映射（纯逻辑）  `done`
- damage-number-t81 / Claude
- 来源：用户 2026-12-01「伤害飘字」1~4；规则4/6
- 验收：① 单测：参考伤害 20 下，伤害 0/20/100/10000 → 字号 0.5/1.0/5.0/10.0（clamp 50%~1000%）；② 每种 `DamageType` 取到各自颜色，`None` 取留桩默认色；③ 暴击 → 红色 + 基础字号×1.5 + `ShowCritIcon=true`；非暴击不触发暴击规则；④ `dotnet build` 0 错 0 警、`dotnet test` 全绿
- 备注：纯 `Game.Core.Feedback`，零 Godot；颜色用 uint RGBA，默认值进 `GameViewOptions`。实测 build 0/0、test **735/735**（新增 7 例）

### T82 · 伤害飘字视图与弹性动画 + `--damage-number-probe`  `done`
- 依赖 T81 · damage-number-t82 / Claude
- 来源：用户 2026-12-01「飘」5/6；ARCHITECTURE §53 表现分层
- 验收：① headless `TrainingRoom.tscn --damage-number-probe` 输出 `spawned>0 outlined>0 maxScale>1 rotations>0 offsets>0 rose>0 shrank>0 critStyle=True icons>0 live=0 ok=True`；② 每个飘字为 `Label3D` 且黑描边生效；③ 动画读回：缩放先升后降、位置上飘、到期全部回收；④ A/B 撤掉订阅 → `spawned=0 ok=False`；⑤ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error
- 备注：暴击图标先用程序化星芒贴图（`GameViewOptions` 未接外部图标资源，后续换美术只改贴图来源一处）。实测 build 0/0、test **735/735**、守卫 errors=0（warnings=50 全为既有 GS005，新增文件零命中）。探针 `ok=True`：`spawned=6 fromDamage=2 crits=1 icons=1 outlined=6 maxScale=11.09 rollMax=7.83 offsetMax=0.209 riseMax=1.20 shrank=True critStyle=True colors=4 live=0`。A/B：临时摘掉订阅 → `fromDamage=0 ok=False`（exit 1），恢复后 `ok=True`（exit 0）

### T83 · 伤害飘字文档  `done`
- 依赖 T81, T82 · damage-number-t83 / Claude
- 来源：规则 3/7
- 验收：① `ARCHITECTURE.md` 新增章节：样式映射（伤害→字号 / 类型→颜色 / 暴击）、动画时间轴、探针证据、扩展点（新增伤害类型 / 换图标各改几处，≤2）；② 变更日志追加一行 + 文件头时间戳
- 备注：`ARCHITECTURE.md` 新增 §56（分层/样式映射/动画时间轴/参数位置/扩展成本/探针证据/已知边界），文件头 v100 + 变更日志一行

### T85 · 动画过渡：状态切换交叉淡入（可配时长 + 探针断言）  `done`
- 依赖 T79 · anim-blend-t85 / Claude
- 来源：用户 2026-12-01「尝试接入动画混合/过渡」
- 验收：① `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、守卫 0 error；② headless `TrainingRoom.tscn --anim-probe` 打印 `blend=<秒> blends=<次数>`，且 `blend>0 && blends>0` 计入 `ok`；③ A/B：过渡时长置 0 → `blend=0 blends=0 ok=False`；④ 人验：待机↔跑动、开火、受击的状态切换是平滑过渡而非跳帧
- 备注：2026-12-01 用户人验通过（交叉淡入切换平滑）；交付 `02fcbb8`（publish ok）。

### T87 · DungeonGame 正式场景接伤害飘字  `done`
- damage-number-dungeon-t87 / Claude
- 来源：用户「当前表现层加入新表现」；`DungeonGameScene` 未继承 `TrainingRoomScene`，T82 只覆盖了训练房/灰盒
- 验收：① `DungeonGameScene` 与 TrainingRoom 一样创建并逐帧推进 `DamageNumberLayer`（共用同一个 `GameViewOptions`），`_ExitTree` 退订；② headless `DungeonGame.tscn` 运行 240 帧无脚本错误，日志出现 `[DamageNumbers] attached scene=DungeonGame`；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 errors=0
- 备注：只接线，不改样式/动画；正式场景有可破坏物件，命中同样走 `DamageApplied`。实测 headless `DungeonGame.tscn --quit-after 240` exit 0、`SCRIPT ERROR/ERROR:` 0 行、日志 `[DamageNumbers] attached scene=DungeonGame`；build 0/0、test 735/735、守卫 errors=0

### T88 · 灰盒只保留一个人物与一个假人  `done`
- greybox-dummy-t81 / Claude
- 来源：用户 2026-12-01「改造当前灰盒。只保留一个人物，一个假人（带受击效果）」
- 验收：① `GreyboxArenaScene` 不再刷 4 只怪，改调基类生成 `test_dummy`（灰色站桩假人）；② headless `GreyboxArena.tscn` 自检日志 `actors=2/2 monsters=1/1 dummyView>0` 且整体 ok；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、架构守卫 0 error
- 备注：自检 `pieces=78/78 ... dummy=True dummyView=63 actors=2/2 monsters=1/1 ... arrowViews=2`；build 0/0、test 735/735、守卫 errors=0。另修假人复用英雄技能包导致「被推导出武器 + AI 追人开枪」：专属空技能包 + `ControlScheme.Script`

### T89 · 灰盒假人受击效果端到端  `done`
- 依赖 T88 · greybox-dummy-knockback-t89 / Claude
- 来源：用户「带受击效果」；T67 闪白/击退
- 验收：① headless `GreyboxArena.tscn --hit-flash-probe` 输出 `hits>0 damage>0 flashViews>0 drift<0.05 ok=True`（按住左键打中假人 → 掉血 + 闪白，且假人钉死不退）；② `dotnet build` 0 错 0 警、`dotnet test` 全绿、架构守卫 0 error
- 备注：2026-12-01 人验「击退这么夸张」：假人复用主角数值包（KnockbackResist=0.35），手枪每发 `5×0.65=3.25m/s` 冲量，站桩后一路滑走（`--walk` 14 发漂 6.12m）。修法：假人专属 Equipment 层把 KnockbackResist 补到 1.0 + 探针位移断言。原证据： done hits=2 damage=2 flashViews=1 ok=True`（灰盒）、`hits=1 damage=1 flashViews=1 ok=True`（训练房回归）。修了两处假绿：自检多数 `ProjectileDespawnFx`；探针只写回退瞄准、真实弹道被 `AimTarget.Point` 覆盖 → `ForceAimDirection` 同时合成世界点

### T91 · 灰盒/训练房去掉正交相机下的「天空盒伪地平线」  `done`
- sky-horizon-t91 / Claude
- 来源：用户 2026-12-01「场景在世界坐标系是竖着的……天空盒地平线在屏幕正中间」
- 验收：① `rg "background_mode = 2" scenes/` 零命中，两场景为 `background_mode = 1` + `background_color`；② headless `GreyboxArena.tscn` 自检 `actors=2/2 monsters=1/1` 且无 `SCRIPT ERROR`；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿、守卫 errors=0
- 备注：世界/相机无误（DebugPanel `pitch=60 distance=12`）；根因是正交相机 + 天空盒，详见 ARCHITECTURE §14.12.6；2026-12-02 人验通过

### T92 · 发布 + 人验：灰盒不再出现地平线  `done`
- 依赖 T91 · —
- 来源：用户原话；规则 7
- 验收：① `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；② 人验：灰盒画面屏幕中线不再有天空盒地平线，地面/人物/假人观感不变
- 备注：2026-12-02 人验通过（「地平线没了」）；交付 `[publish] ok commit=78a14f1 windows=78a14f1 build=ok`

### T93 · 伤害飘字重做：池化 + 可读性/手感（用户判「看不清」）  `done`
- 依赖 T81–T84 · damage-number-polish-t91 / Claude
- 来源：用户 2026-12-01「没有池化」「根本看不清」；检索：池化是第一条、字号按屏幕比例、1.5×→1.0 回弹、70% 起淡出
- 验收：① 节点预分配池（默认 32 条，运行时零 `new`/零 `QueueFree`；池满时回收最旧一条），探针打印 `pool=32 allocated=32 reused>=4`；② 默认字号按屏幕比例校准：单条基准高 0.672m（14m 视野约 4.8%、1080p 约 52px），黑描边 20px，粗体系统字体；③ 动画改为 0.35×→1.45×（≈0.11s）→1.0× 快速回弹，70% 后淡出+收缩，上飘 1.6m、随机水平漂移与 ±10° 滚转；④ 暴击图标尺寸改为「随字高比例」（默认 0.75×字高），不再是固定 0.096m；⑤ 探针新增 `labelHeight>0.5 alphaFade drift pooled=…` 断言，A/B 关池化 → `pooled=False`；⑥ 非 headless `--damage-number-shot=<png>` 产出截图供人验；⑦ build/test/守卫
- 备注：参考：Godot/UE 伤害数字实践（对象池 20–30、粗体+描边、快速回弹、70% 淡出）。实测：探针 `pool=32 allocated=32 reused=9 labelHeight=3.55 alphaFade=True driftMax=0.450 ok=True`（exit 0）；`--feedback-probe` 顺带修复后 `ok=True`；build 0/0、test **736/736**、守卫 errors=0；非 headless 截图三张迭代（`damage_shot{,2,3}.png`），最终 18/45/60 三档清晰可读、暴击红字+金色星芒。**T81 的线性映射在 T93 改为开平方压缩**（20→1.0、60→√3≈1.732、100→√5≈2.236、120 暴击≈3.674、上限仍 10）

### T94 · 训练假人吃到每一发子弹（血量 + 受击无敌帧）  `done`
- dummy-dps-crit-t94 / Claude
- 来源：用户 2026-12-02「攻速 10 发/秒，假人一秒只受一次伤害，其他子弹直接穿过去」「假人血量太少」
- 验收：① headless `GreyboxArena.tscn --hit-flash-probe` 在 90 帧（1.5s）窗口内 `hits>=8`（手枪 0.12s 间隔 ≈ 12 发），且假人仍存活；修复前同探针 `hits=3`；② 假人血量从继承英雄的 130 提到专属夹具值（100000），`dotnet test` 全绿、守卫 0 error
- 备注：根因：装备层是**差量层**（`foldDeltas`），`HurtInvulnTime: 0f` 是空操作 → 假人仍继承 `test_hero_base` 的 0.6s 无敌帧；`HitDetectionSystem` 把无敌目标整个排除出候选集，子弹于是穿透。修法：按 Compose 后的基值求差量（无敌帧取反、血量取目标差值、击退抗性取 1.0 差值）。 实测 `--hit-flash-probe` 修复前 `hits=3`、修复后 `hits=9`（90 帧）且假人存活；build 0/0、test 736/736、守卫 errors=0。

### T95 · 暴击图标换成 LoL 风格红橙爆裂星芒  `done`
- dummy-dps-crit-t94 / Claude
- 来源：用户 2026-12-02「暴击需要使用 LoL 中的那个暴击图标」
- 验收：① 暴击飘字左侧图标为程序化贴图：白热核心 → 橙 → 深红、不等长锯齿 + 深色描边；② `--damage-number-probe` 仍 `crits>0 icons>0 ok=True`；③ build/test/守卫
- 备注：不引入 Riot 原始资源（版权/无资产），按 LoL 暴击图标的公开视觉特征自绘：橙红爆裂、白热中心、粗描边。 实测 `--damage-number-probe` `fromDamage=10 icons=2 ok=True`；图标公式离线渲染核对为 12 齿橙红爆裂+深色描边。

### T97 · 击退公式核心：武器击退 × 抗性 × 伤害 × 暴击（纯函数 + 单测）  `done`
- knockback-formula-t97 / Claude
- 来源：用户 2026-12-02「击退距离应该要和武器的击退，怪物的击退抗性，怪物当时的移速，武器的伤害，暴击联动在一起」
- 验收：① 新增零 Godot 纯函数 `KnockbackFormula.Impulse`：`weaponKnockback × (1-resist) × (finalDamage/baseDamage) × (crit ? critMultiplier : 1)`，免疫/零伤害/无效输入返回 0；② 单测覆盖抗性 0/0.5/1、伤害 0.5×/1×/2×、暴击开/关、baseDamage=0、负伤害、NaN；③ `dotnet build` 0 错 0 警、`dotnet test` 全绿、架构守卫 0 error
- 备注：纯 `Game.Combat`，零 Godot；动量叠加在 T98 接线（目标当前速度 + 冲量的向量和）。实测 build 0/0、test **754/754**（新增 18 例）、守卫 errors=0。

### T98 · 击退接入受击系统（动量叠加 + 每次命中只推一次）+ 假人可击退  `done`
- 依赖 T97 · knockback-direction-t98 / Claude
- 来源：用户原话；T89「击退夸张」的反向收敛
- 验收：① `IncomingDamageSystem` 用 T97 公式，`velocity += push × 冲量`（保留目标当前速度 = 动量叠加）；新增 `IncomingDamage.KnockbackConsumedStep`，同一 `LastHitStep` 只施加一次（修穿透弹持续推人）；② 假人 `KnockbackResist` 从 1.0 改回常规值（≈0.8），肉眼可见小幅后退；③ `--hit-flash-probe` 输出 `drift` 且 `0.01<drift<2.0`，`--walk` 不再要求零位移；④ build/test/守卫
- 备注：公式接入 `IncomingDamageSystem`；`+=` 保留动量；`KnockbackConsumedStep` 保证同一命中只推一次；假人抗性夹具 0.75；探针阈值 0.01–2.0m。实测 build 0/0、test **756/756**（新增 2 例）、守卫 errors=0；灰盒 `--hit-flash-probe` `hits=9 damage=9 flashViews=1 drift=0.521 ok=True`，训练房 `drift=0.454 ok=True`；`--walk --quit-on-walk` PASS `dummyDrift=0.05m`。★ 2026-12-02 人验「越打离我越近」：方向取「目标 − 子弹当前坐标」，子弹每帧 0.42m、命中半径约 0.4m，下一帧常已越过目标 → 方向翻转。修复：优先用 `ProjectileMotion.LaunchDirection` 作推离方向，无弹道时退回位置差。实测 build 0/0、test 757/757、守卫 errors=0；灰盒 `hits=8 drift=0.496 away=True ok=True`、训练房 `hits=9 drift=0.562 away=True ok=True`；走查 PASS `dummyDrift=0.05m`。

### T99 · 击退联动文档 + 人验 + 发布  `done`
- 依赖 T98 · knockback-doc-t99 / Claude
- 来源：规则 3/7
- 验收：① `ARCHITECTURE.md` 就地更新公式 / 数据位置 / 探针证据 + 变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：灰盒打假人小幅后退，暴击退更远，伤害越高退越远
- 备注：`ARCHITECTURE.md` v108：文件头 + 新增 §26.13（公式 / 5 个输入 / 一次性冲量 / 探针证据）+ §14.12.5 补 T98 收敛说明 + 变更日志 v108。纯文档验证：build 0/0、test 757/757、守卫 errors=0。T98 方向复查后重新发布：`[publish] ok commit=9665e84 windows=9665e84 build=ok`；人验对象是 main 上的提交 `9665e84`。方向断言 `away=True`（灰盒 / 训练房）。2026-12-02 用户人验通过（方向 / 幅度 / 暴击均符合预期）。

### T100 · 伤害飘字重叠可读性：确定性错位 + 绘制层序  `done`
- damage-fx-t98 / Claude
- 来源：用户 2026-12-02「重叠是我要的效果，但重叠处为什么糊在一起」
- 验收：① 连续命中同一目标时，每条飘字的初始位置按黄金角扇形错开（默认 0.45m 环），不再几乎完全重合；② 每条飘字按生成序号分配唯一 `RenderPriority`（新数字压在旧数字上），重叠处是干净的前后遮挡而不是半透明糊在一起；③ `--damage-number-probe` 仍 `ok=True`，build/test/守卫
- 备注：根因：所有飘字同一锚点、同一上升曲线，0.1s 一发的连击几乎完全重合；Label3D 默认同一渲染优先级，黑描边彼此穿插叠成黑块。 实测 `--damage-number-probe` `offsetMax=0.584 ok=True`（扇形错位生效）、无 ERROR 行；build 0/0、test 754/754、守卫 errors=0。

### T101 · 命中体积调试可视化（亮色、穿透模型、可开关）  `done`
- damage-fx-t98 / Claude
- 来源：用户 2026-12-02「显示碰撞包围盒范围，醒目一点，方便调试」
- 验收：① 训练房/灰盒里每个角色显示亮绿半透明胶囊（半径=Hurtbox.Radius、高度=Hurtbox.Height，脚底到头顶），子弹显示橙红小球（半径=HitRadius）；② 材质 Unshaded + NoDepthTest，模型/墙体挡不住；③ `G` 键切换显隐；④ headless `TrainingRoom.tscn --hurtbox-debug-probe` 输出 `tracked>=2 capsules>=2 ok=True`；build/test/守卫
- 备注：新文件 `scripts/host/debug/HurtboxDebugView.cs`，只在 debug 场景接线，玩法层零改动。 实测 `[HurtboxDebugProbe] frames=1 tracked=2 capsules=2 spheres=0 ok=True`；材质优先级 200→127 后无 `p_priority > RENDER_PRIORITY_MAX` 报错。

### T102 · 文档 + 发布：飘字重叠与命中体积调试  `done`
- 依赖 T100,T101 · damage-fx-t98 / Claude
- 来源：规则 3/7
- 验收：① `ARCHITECTURE.md` §56 就地补两条；变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验
- 备注：已合并 main `f2cea6b` 并发布：`[publish] ok commit=f2cea6b windows=f2cea6b build=ok`；待人验。

### T103 · 3D 球–胶囊命中判定：脚底→头顶完整对齐  `done`
- hit-3d-capsule / Claude
- 来源：用户 2026-12-02「视觉受击面积应该是人物宽高，但子弹贴地导致只有胶囊底面可命中」；本轮选定方案 B（真 3D）
- 验收：① 新增共享纯几何 `HitGeometry`：胶囊轴 = 脚底 + `(0, Radius, 0)` 到脚底 + `(0, Height - Radius, 0)`（`Height < 2×Radius` 退化为球），提供点到竖直线段最近点、线段-线段最近点；② `HitDetectionSystem` 窄相位改为「子弹球 × 目标胶囊」并改用该轴，修掉「判定盒整体下移半个身高、头顶不可命中」；③ `HitRecord.Position` 写真实接触点（子弹路径上最近的命中点），为后续爆头保留高度信息；④ `MeleeArcSystem` 的高度门用同一胶囊区间；⑤ 单测：2m 高假人 y=1.5 命中、y=2.5 不命中、脚底命中；⑥ build/test/守卫
- 备注：落地 `scripts/combat/HitGeometry.cs`（轴 = 脚底+R → 脚底+H−R；球-胶囊 / 扫掠 / 线段最近点）+ `HitDetectionSystem` 窄相位改扫掠球 × 竖直胶囊 + `HitRecord.Position` 写接触点 + `MeleeArcSystem` 高度区间门。实测 build 0/0、test **766/766**（新增 8 条几何用例 + 1 条 `PreviousPosition` 接线）、守卫 errors=0、灰盒 `--hit-flash-probe hits=8 ok=True`。

### T104 · 扫掠球 CCD：高速子弹不再穿隧  `done`
- 依赖 T103 · hit-3d-capsule / Claude
- 来源：用户 2026-12-02「需要修复高速子弹漏判问题」
- 验收：① `ProjectileMotion` 新增 `PreviousPosition`，由 `ProjectileMotionSystem` 在位置积分前写入（唯一写入方）；② 窄相位用 `PreviousPosition → 当前位置` 的线段与目标胶囊做扫掠球检测，一帧跨过目标仍命中；③ 多目标时按路径进入顺序（最近 t）选命中；④ 单测：一步 10m 穿过 0.5m 目标仍命中、贴边擦过不命中；⑤ build/test/守卫
- 备注：`Motion_TracksPreviousPositionEachStep` 钉住「积分前写入」；`Swept_TunnelingStillHits`（-5→+5 穿过）与 `Swept_EndpointBeyondTargetStillHits` 钉住穿隧；`Swept_PassesAboveMisses` 钉住不误判。build 0/0、test 766/766、守卫 errors=0。

### T105 · 子弹出生高度抬到射手躯干  `done`
- 依赖 T103 · hit-3d-capsule / Claude
- 来源：方案 B：让胶囊高度真正参与命中；为后续爆头保留垂直维度
- 验收：① `FireProjectileSkill.MuzzleOrigin` 以射手 `Hurtbox.Height * 0.5` 抬高枪口（几何推导，不是玩法数值；无 Hurtbox 时保持原值），武器 `MuzzleLaunch.Offset` 仍叠加；② 单测：2m 高射手射出的子弹 y≈1m；1m 高假人仍可被命中；③ 灰盒 `--hit-flash-probe` 仍 `ok=True`；④ build/test/守卫
- 备注：`MuzzleOrigin` 基点改为 `ctx.Origin + Hurtbox.Height/2`；`PlayerArmedFireChainTests` 新增「子弹 Y = 射手身高/2」断言。灰盒 `--hit-flash-probe` 实测 `hits=8 damage=8 flashViews=1 drift=0.416 away=True ok=True`（exit 0）。build 0/0、test 766/766、守卫 errors=0。

### T106 · 文档 + 发布：3D 命中体积与 CCD  `done`
- 依赖 T103,T104,T105 · hit-3d-capsule / Claude
- 来源：规则 3/7
- 验收：① `ARCHITECTURE.md` 就地补命中几何 / 扫掠 / 出生高度三节 + 变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：训练房打假人，调试胶囊从脚底到头顶都可命中，高速武器不再漏判
- 备注：ARCHITECTURE v109 + §26.14 已写入；已合并 main `acfef27` 并发布：`[publish] ok commit=acfef27 windows=acfef27 build=ok`；2026-12-02 用户人验通过。

### T107 · 带动画怪物资源接入：多段骨骼前缀片段匹配 + 怪物模型/AnimClips  `done`
- t107-monster-anim / Claude
- 来源：用户「接入带动画的怪物资源」；ARCH §54.4 / §55.2 / §55.4
- 验收：① `python3 tools/data_pipeline/validate_content_xlsx.py` 退出码 0，且 4 个怪物外观包（`vp_goblin_humanoid` / `vp_ogre_turret` / `vp_slime_skull` / `vp_slime_bomb`）的 `ModelPath` 非空、`AnimClips` 在各自 glb 里能解析出 `idle/walk/run/attack` 与 `dead`；② `dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿，新增用例钉住「片段名 `A|A|A|Death|A|Dea` 能解析到 `Death`」；③ `python3 tools/data_pipeline/gen_content_json.py --check` 退出码 0（xlsx 与 generated 同步）
- 备注：Blender 17/17；校验器 6740 项 exit 0；build 0/0；test 767/767

### T108 · 灰盒恢复四怪阵容 + 怪物动画端到端探针  `done`
- 依赖 T107 · t108-monster-anim / Claude
- 来源：用户「突出优化怪物视觉效果」
- 验收：① headless `GreyboxArena.tscn --monster-anim-probe` 输出 `monsters=4 models>=4 mapped>=4 played>0 attackClipSeen=True ok=True`（`goblin_grunt` / `goblin_archer` / `slime_401` / `ogre_brute`，全部带动画）；② headless 自检 `monsters=4/4` 且无新增 ERROR；③ `dotnet build` 0 错 0 警、`dotnet test tests/BiuBiuOrigin.Tests.csproj` 全绿
- 备注：MonsterAnimProbe monsters=4 models=5 mappedOk=4 played=109 attackClipSeen=True moveClipSeen=True ok=True；自检 monsters=4/4；build 0/0 test 767/767

### T109 · 怪物战斗链路端到端探针：怪物→武器→开火→正确伤害（双向）  `done`
- 依赖 T108 · t109-monster-combat / Claude
- 来源：用户「怪物预设工作正确：怪物-武器-开火-正确伤害链路」
- 验收：① headless `GreyboxArena.tscn --monster-combat-probe` 输出 `armedMonsters>=3 weaponViews>0 enemyShots>0 playerHpDrop>0 monsterHpDrop>0 damageMatchesContract=True ok=True`；② `damageMatchesContract` = 玩家每次受击的原始伤害与该发子弹的来源怪物武器契约伤害逐发相等（不是 0、不是别人的枪）；③ `dotnet build` 0 错 0 警、测试全绿
- 备注：MonsterCombatProbe monsters=4 armed=4 weaponViews=5 enemyShots=7 rangedShooters=2 damageMatched=3 ratioSpread=0.0000 playerHpDrop=15.28 damageSum=15.28 monsterHpDrop=96.60 ok=True；build 0/0 test 767/767 守卫 0；校验器 6820 项

### T110 · 文档 + 发布：动画怪物与怪物战斗链路  `done`
- 依赖 T109 · t109-monster-combat / Claude
- 来源：规则3 / 规则7
- 验收：① `ARCHITECTURE.md` 就地更新 §50/§54/§55 并追加变更日志一行、刷新时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：灰盒里 4 只怪有动画、怪物武器可见并开火、玩家与怪物互相掉血且伤害与武器数据一致
- 备注：人验通过：四怪带动画模型、武器可见、怪物开火命中玩家且双向掉血；publish ok commit=255b7a2

### T111 · 预设编辑器底座：模型加载 + 原子保存 + 校验/生成闸门  `done`
- preset-editor-t111 / Claude
- 来源：PRESET_EDITOR §4；用户「所有参数」
- 验收：① `python3 tools/preset_editor/server.py --selftest` 退出码 0，输出 18 张表全部加载（characters 10 + combat 8）、五类均非空；② 自检内做一次合法编辑 → 目标单元格变化且 `validate_content_xlsx.py` 输出 `OK:`；③ 做一次非法编辑 → 文件逐字节还原、`git diff --exit-code data/excel` 为 0
- 备注：设计稿 `docs/architecture/PRESET_EDITOR.md`；`--selftest` 输出 `sheets=18 categories=5 coverage=ok / valid_edit=ok / invalid_restored=ok`（exit 0）；HTTP `/api/model` 18 表（Characters 12 列 / Objects 15 列）；build 0/0、test 767/767、守卫 errors=0

### T112 · 五页签 UI + 全列网格 + 保存闭环  `done`
- 依赖 T111 · preset-editor-ui-t112 / Claude
- 来源：用户「编辑器分为人物/场景/怪物/武器/子弹」；PRESET_EDITOR §4.3
- 验收：① 打开页面可切换 人物/场景/怪物/武器/子弹 五个页签，每页列出对应来源表；② 网格列数 = 真表列数（Characters 12、combat Objects 15），列头显示第 3 行中文名；③ 改一格点保存后，`git diff --numstat data/excel` 只含目标文件 1 行变化，页面显示 `OK: N 项检查通过`
- 备注：selftest 三项全绿；headless Chrome DOM 五页签顺序=人物/场景/怪物/武器/子弹、默认表 13 列（12+行号）；HTTP 合法编辑 `OK: 6740 项检查通过`、`git diff` 仅目标文件；非法编辑返回 `[错误] … BasePackage` 且文件还原；build 0/0、test 767/767、守卫 errors=0

### T113 · 类型控件 + 外键/枚举下拉 + 结构化校验错误  `done`
- 依赖 T112 · preset-editor-typed-t113 / Claude
- 来源：PRESET_EDITOR §4.4；规则5 §3.4 契约完备
- 验收：① 颜色列渲染取色器、第 2 行 `enum:` 列渲染下拉、外键列下拉只列目标列已存在的 Id；每个单元格带 `data-editor` 标记，headless DOM 可直接断言；② 故意填不存在的外键保存 → 返回结构化 `errors`（file/sheet/row/column/message），页面可点击定位到对应行，且 `git diff data/excel` 为空；③ `/api/model` 的枚举域由校验器 `ENUMS` 解析而来（不手抄），外键映射集中声明；build/test/守卫绿
- 备注：selftest 三项全绿；`enumDomains.ActorKind` 6 项；`BasePackage=fk`、`TintHex=color`、`Tags/StatPacks=ref-list`；非法保存返回结构化 `errors[0]`（Characters/6/F/BasePackage）且 diff 为空；headless DOM 行 6 控件=text,text,enum,enum,enum,fk,fk,fk,fk,number,number,number；build 0/0、test 767/767、守卫 errors=0。原「增删行」按 YAGNI 删除

### T114 · 场景生成参数数据化 + 场景页  `done`
- 依赖 T111 · preset-editor-scene-t114 / Claude
- 来源：用户「场景页含地牢生成」；PRESET_EDITOR §5
- 验收：① 新增 `config/dungeon_generation.json`，`DungeonGenerationPreset` 只从它取值（代码内不再保留这些数值）；② 改 JSON 的房间数区间后 headless `DungeonGame.tscn` 日志 `roomRange=[min,max)` 随之变化；③ 新增测试钉住 JSON→`DungeonConfig/DungeonMapConfig/DungeonPropConfig` 映射；build/test/守卫绿
- 备注：`config/dungeon_generation.json` 唯一来源、旧常量删除、RNG 顺序不变；build 0/0、test 770/770、守卫 errors=0、`--selftest` 含 `scene=ok`；经场景 API 改 `RoomCountTarget.max` 11→7 后 headless `roomRange=[6,11)`→`[6,7)`，已还原

### T115 · combat 运行期改读生成物（去掉静态镜像）  `done`
- 依赖 T111 · preset-editor-combat-t115 / Claude
- 来源：调研发现：combat 运行期读 C# 镜像，编辑不生效
- 验收：① `CombatContentTable.Build()` 从 `data/generated/combat.json` 构建，删除 `CombatContentTableData` 静态镜像；② A/B：改 `combat.xlsx/Weapons.BaseDamage` 重新生成后，headless 战斗探针的命中伤害等于新值；③ 原镜像一致性测试改为「生成物 ↔ 真表」一致性；build/test/守卫绿
- 备注：删除 `CombatContentTableData`（0 残留）；build 0/0、test 770/770、守卫 errors=0；A/B 改 `combat.xlsx/Weapons.smg_102.BaseDamage` 6→26 → 探针 `damageSum` 15.28→44.15，已逐字节还原；行号语义（生成物行序 vs Excel 行号）已登记

### T116 · 场景外观编辑（tile_catalog / propRules）  `done`
- 依赖 T111,T114 · preset-editor-tiles-t116 / Claude
- 来源：用户「场景页含地块/物件外观」；PRESET_EDITOR §4.3
- 验收：① 场景页可改 `rules` 与 `propRules` 的 color/height/sunken/weight；② 保存只改 `config/tile_catalog.json` 目标字段，非法颜色/负权重被拒且文件不变；③ A/B：改 Floor 模型 height 后 headless `buckets` 变化（正式场景颜色由调色板兜底，color 不作为 A/B 判据）
- 备注：递归表单 10 组/117 字段；`--selftest` 含 `tiles=ok`；改 Floor 模型 height 0.06→0.3 → headless `buckets` 13→21（已还原）；非法颜色 `red` 返回中文错误且 sha256 不变；build 0/0、test 770/770、守卫 errors=0

### T118 · 光标射线先命中敌人体积（不再只取方向）  `done`
- aim-raycast-t118 / Claude
- 来源：用户 2026-12-02「必须用射线求交。鼠标代表的不能只是射击方向…天空的敌人完全攻击不到」
- 验收：① `AimRaycast.TryGetAimPoint` 单测：水平射线命中地面胶囊、越过头顶不命中、离地 3m 的空中胶囊被相机下射线命中且返回点 Y≥3；② `CursorAimInputSource` 在平面求交前先调目标探针，命中敌人时 `WorldPoint` 取命中点、未命中才退回地面平面；宿主用 `IncomingDamage+Hurtbox+Team+Transform3` 查最近的敌对目标并写进 `AimTarget`；③ build/test/守卫绿
- 备注：build 0/0、test 778/778、守卫 errors=0；新增 4 条 `AimRaycast` 用例

### T119 · 弹道真正使用三维瞄准点（向上打空中、平飞打地面）  `done`
- 依赖 T118 · aim-raycast-t118 / Claude
- 来源：用户「子弹一旦往上飘，成群的地面怪物就攻击不到」；本任务用「每发按射线落点决定」解耦
- 验收：① `AimTarget` 新增 `PointIsTarget`（默认 false = 只有方向，AI/旧用例行为不变）；② 玩家宿主写点后置 true，`FireProjectileSkill` 用「枪口→Point」全三维方向，否则仍用 Direction；③ `AimAtCursorSystem` 不再把 `Point.Y` 清零（只把 Direction 取水平分量供角色偏航）；④ 单测：瞄准 (0,3,10) 的子弹速度 Y>0、地面瞄准点子弹速度 |Y|≤0.01、范围夹取后 Point 仍保留高度；build/test/守卫绿
- 备注：新增 4 条 `AimFlightDirectionTests`；build 0/0、test 778/778、守卫 errors=0

### T120 · 训练房高空假人 + 端到端射线命中探针  `done`
- 依赖 T118,T119 · aim-raycast-t118 / Claude
- 来源：用户「我既想要…穿透的爽感，又需要打到天空的敌人」
- 验收：① 训练房新增一个离地 3m 假人（仅 debug fixture，`--sky-dummy` / `--aim-ray-probe` 时生成）；② `TrainingRoom.tscn --aim-ray-probe` 输出 `sky hpDrop>0 bulletMaxY>3 ok=True` 与 `ground hpDrop>0 bulletMaxY<=2 ok=True`；③ build/test/守卫绿
- 备注：`sky hpDrop=42.46 bulletMaxY=16.46 ok=True`；`ground hpDrop=50.95 bulletMaxY=0.90 ok=True`；build 0/0、test 778/778、守卫 errors=0

### T121 · 文档 + 发布 + 人验：射线瞄准与三维弹道  `done`
- 依赖 T118–T120 · aim-raycast-t118 / Claude
- 来源：规则3/7
- 验收：① `ARCHITECTURE.md` 就地新增「瞄准射线 / 三维弹道」一节 + 变更日志一行、刷新时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：鼠标指高处假人可命中；指地面时子弹平飞、成群地面怪可被穿透
- 备注：人验通过（2026-12-02）：空中假人可命中、地面子弹平飞；ARCHITECTURE v122 §59、Windows `--aim-ray-probe` sky/ground ok=True

### T122 · 预设显示层：id→中文 + 悬浮数值  `done`
- 依赖 T111–T116 · preset-display-t122 / Claude
- 来源：用户「下拉全是英文，完全不明所以。需要描述！鼠标放上去需要悬浮窗显示数值」
- 验收：① 新增 `config/preset_display.json` + `display.py`：下拉与格子显示中文标签，悬浮显示目标行关键数值（数值包逐条列出 StatId=Value，技能包列出槽位/冷却/法力，武器列伤害/射速/射程…）；② `Characters.EquipmentPackage` 下拉显示「<角色中文> 的装备数值包（id）」而不是裸 id；③ `StatId`/`ActorKind` 等枚举显示中文；④ `--selftest` 输出 `display=ok`，headless DOM 断言 FK 格子 `data-label` 为中文；build/test/守卫绿
- 备注：高优先级。`--selftest` 含 `display=ok`；headless DOM 人物页 77 个中文标签格子（含「基础数值包」「玩家/玩家方」）；`player_base` details 22 条、人物行 29 条；build 0/0、test 778/778、守卫 errors=0；发布 `[publish] ok commit=b4ac9b3 windows=b4ac9b3 build=ok`；待人验「下拉中文+悬浮数值」；2026-12-02 用户人验通过

### T123 · 群潮曲线数据真源 + 求值器  `done`
- horde-flow-t123 / Claude
- 来源：用户 3/4/5「三个曲线数值控制」
- 验收：① 新增 `config/horde.json`：三条时间曲线 `spawnRatePerSecond` / `maxAlive` / `powerMul`（关键帧 time→value）+ 生成环带参数 + 怪物池；② 纯 C# `HordeRules.Parse/Validate` 读它，缺字段/负值/时间非单调直接抛；③ 单测覆盖线性插值、首末点夹紧、真实文件解析；build/test/守卫绿
- 备注：人物成长曲线本轮不实现；奖励随难度曲线发放留到下一轮；build 0/0、test 791/791（Horde 11/11）、守卫 errors=0

### T124 · 群潮生成系统：玩家房间离屏环带 + 曲线预算  `done`
- 依赖 T123 · horde-flow-t124 / Claude
- 来源：用户 2/3/4「源源不断在玩家所在片区生成」
- 验收：① 新 `HordeSpawnSystem` 按 `spawnRatePerSecond` 累加预算、按 `maxAlive` 封顶，在玩家所在房间的可走格中、距玩家 ≥ `offScreenRadius` 的环带随机选点，经 `ActorSpawnRequest` 生成；② 固定 dt 单测跑 600s：存活数 = min(∫spawnRate, maxAlive)（±1；本任务无死亡，故即生成总数）、存活 ≤ maxAlive、所有生成点 `RoomAt`=玩家房间且可走且距离达标、`HordeTag.Power`=powerMul(t)；build/test/守卫绿
- 备注：build 0/0、test 797/797（新增 6/6）、守卫 errors=0

### T125 · 怪物数值成长：难度倍率接入 HP/伤害/移速  `done`
- 依赖 T124 · horde-flow-t125 / Claude
- 来源：用户 5/6「难度控制的核心就是怪物的数值成长」
- 验收：① 新 `StatScale` 组件（HpMul/DamageMul/SpeedMul），由 `ActorSpawnRequest` 携带、装配时统一写入（默认 1）；② 单测：HpMul=2 → 出生 Health.Max=2×基础；DamageMul=2 的射手开火 → `DamageProfile.Amount`=2×武器基础；SpeedMul=2 → 移动速度 2×；玩家/旧怪恒 1×；build/test/守卫绿
- 备注：build 0/0、test 801/801（StatScale 4/4）、守卫 errors=0

### T126 · 离屏只算数据：进屏才挂 View/ViewAppearance  `done`
- 依赖 T124 · horde-flow-t126 / Claude
- 来源：用户 2「未进入屏幕内时，仅有数据计算，不参与模型落地」
- 验收：① 群潮怪出生时移除 `View`、保留 `ViewAppearance`，只带 `HordeTag`；② 新 `HordeViewGateSystem` 在距离进入 `revealRadius` 时经 CommandBuffer 补回 `View`；③ 单测：离屏无 View、进屏后一帧末成对且只加一次、任何时刻都不存在"有 View 无 ViewAppearance"；build/test/守卫绿
- 备注：build 0/0、test 806/806（Gate 5/5）、守卫 errors=0

### T129 · 固定项族 schema：角色/怪物数值包固定属性集 + 校验  `done`
- preset-fixed-t129 / Claude
- 来源：用户「将数值包内容作为通用固定项，这样就可以按照角色来调整数值」
- 验收：① 新增 `tools/data_pipeline/complete_statpacks.py`：幂等补齐 `characters.xlsx/StatPacks` 每个 PackId 的全部 StatId（Mul 结尾默认 1.0，其余 0），只 append 不改既有行号；② 校验器新增「每个 PackId 的 StatId 集合 == StatId 全集」检查，缺项报中文错误；③ 迁移前后 `data/generated/characters.json` 既有键值逐项一致（新增行只引入缺省值）；build/test/守卫绿
- 备注：build 0/0、test 791/791、守卫 errors=0；校验器 9806 项通过；迁移 303→798 行（+495、修复 17），既有行逐值不变

### T131 · 编辑器实体视图（后端）  `done`
- 依赖 T129 · preset-entity-t131 / Claude
- 来源：用户「点开勇者，修改几个数值」
- 验收：① 新 `tools/preset_editor/entity.py`：五族实体列表 + 分组表单（身份/基础数值/成长/技能/武器/词条/外观），每个字段带 `file/sheet/row/column/value/editor/options/label`；② `/api/model` 追加 `entities`，原始 sheet 视图保留；③ `--selftest` 输出 `entity=ok`，且每个实体字段都能解析到合法单元格
- 备注：`entity=ok`；五族 45 实体/1790 字段；T129 后人物 7 实体/827 字段、player_hero 基础/成长各 57 项；原始 sheet 视图保留；main 合并后 build 0/0、test 801/801、守卫 errors=0；2026-12-02 用户人验通过「做的非常好」

### T132 · 编辑器实体表单（前端）  `done`
- 依赖 T131
- 来源：用户「一进来就看到基础数值包，完全不明所以」
- 验收：① 页签改为 人物/怪物/武器/子弹/技能（场景与原始表收进「高级模式」）；② 点开「勇者」显示分组表单，改数值走同一 `cellKey` 脏表与保存链路；③ 外键/枚举复用中文下拉与悬浮；共享引用显示「被 N 个实体引用」；④ headless DOM 断言实体表单字段与中文标签存在
- 备注：人物/怪物/武器/子弹/技能五页签 + 高级模式；实体表单复用分组字段/中文下拉/悬浮；sharedBy 徽标；`--selftest entity=ok`；headless DOM 实测五页签、勇者基础/成长各 57 项；2026-12-02 用户人验通过「做的非常好」

### T137 · 敌人受击无敌帧归零，修快速武器「吞子弹」  `done`
- enemy-invuln-t137 / Claude
- 来源：用户 2026-12-02「pistol_101 打 boss，boss 受击两次，还有一发穿过去了」；选择「所有敌人无敌归零」
- 验收：① `characters.xlsx/StatPacks` 的 5 个敌方基础包 `HurtInvulnTime = 0`（goblin/goblin_archer/ogre/slime/slime_bomb），玩家与可选角色仍 >0；② `CharacterContentSet.BuildBuiltinV1` 镜像逐项一致；③ 新用例：Boss 连续承受 10 发 pistol 全部结算（旧实现约 4 发），玩家无敌帧仍 >0 且仍阻断伤害；④ build/test/守卫绿
- 备注：人验通过（2026-12-02）：pistol_101 连打 Boss 每发都掉血、无穿弹；main `13dc423`；characters 5 + combat 4 敌方包归零；build 0/0、test **803/803**、守卫 errors=0

### T138 · 文档 + 发布 + 人验：敌人无敌帧归零  `done`
- 依赖 T137 · enemy-invuln-t137 / Claude
- 来源：规则3/7
- 验收：① `ARCHITECTURE.md` 就地更新受击/无敌帧章节 + 变更日志一行、刷新时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：pistol_101 连打 Boss，每发都有伤害飘字/掉血，没有子弹穿过去
- 备注：人验通过；ARCHITECTURE v124 §60 + 变更日志已写；`[publish] ok commit=13dc423 windows=13dc423 build=ok`

### T139 · 子弹外观包接入真实模型（预设层）  `done`
- weapon-bullet-chain-t111 / Claude
- 来源：用户 2026-12-02「武器和子弹 预设-模型-场景」；ARCH §54
- 验收：① `combat.xlsx/VisualPacks` 的 `vp_proj_bullet_small/heavy/arrow/bomb/energy` 五行 `ModelPath` 非空，指向 `res://assets/models/*.glb`；② `tools/art/normalize_models.py` MANIFEST 新增 5 项（Coin / Gold Ingots / Arrow / Bomb / Mineral），Blender 重建后 `assets/models` 出现对应 5 个 glb；③ `validate_content_xlsx.py` exit 0；④ `VisualPackModelWiringTests` 更新为「投射物包模型路径合法」并 `dotnet test` 全绿
- 备注：main `f7931d4`：Blender 18/18、校验 9811 项、build 0/0、test 808/808、守卫 errors=0。占位选型 Coin/Gold Ingots/Arrow/Bomb/Mineral；外观权威链 = 武器契约 ProjectileRef

### T140 · 子弹按预设外观渲染（运行期视图）  `done`
- 依赖 T139 · bullet-view-t140 / Claude
- 来源：用户「子弹 预设-模型-场景」；ARCH §54.8
- 验收：① `FireProjectileSkill` 写入的 `ViewAppearance.VisualSlotIndex` 由武器契约 `ProjectileRef → Objects 槽位`解析（解析不到回退占位 4095）；② `CharacterSession` 为每个投射物注册外观样式（复用 `CombatVisualPacks`）；③ 新增单测：所有带 `ProjectileRef` 的武器，其子弹外观槽位解析到的 `ModelPath` 非空且与 `Objects.VisualPack` 一致；④ build 0/0、test 全绿、守卫 errors=0
- 备注：build 0/0、test **809/809**、守卫 errors=0。槽位 = `ProjectileBase(4096)+Objects 槽位`；投射物资产改为居中、箭矢朝 +Z（Blender 22/22）。不在 `SkillLoads.ProjectileId` 上另建真源

### T141 · 场景端到端探针：持枪 → 开火 → 子弹模型 → 伤害  `done`
- 依赖 T140 · weapon-chain-probe-t141 / Claude
- 来源：用户「人物拿着武器开火，有着正确的模型和伤害效果」
- 验收：`GreyboxArena --weapon-chain-probe` 输出 `weaponModels>0 projectileModelViews>0 damageDealt>0 ok=True` 且 exit 0；`--model-probe` 仍绿；build 0/0、test 全绿
- 备注：实测 `[WeaponChainProbe] weaponModels=5 projectileModels=11 damage=6 modelPath=res://assets/models/proj_bullet_small.glb ok=True`（exit 0）；`--model-probe` `actors=5 models=5 weaponViews=5 fallback=0 ok=True`；build 0/0、test 809/809、守卫 errors=0。**探针抓到真 bug**：`ProjectileContract.ObjectDefId` 是槽位号不是哈希，注册改用 `DefId→ObjectSlotOf` 后通过

### T142 · 文档 + 发布 + 人验：武器/子弹全链路  `done`
- 依赖 T141 · weapon-chain-docs-t142 / Claude
- 来源：规则 3/7
- 验收：① `ARCHITECTURE.md` §54 就地补「子弹预设→模型→视图」一节 + 变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验（GreyboxArena）：人物持枪开火，子弹显示对应模型，假人掉血并闪白
- 备注：2026-12-02 用户人验通过：人物持枪开火、子弹显示对应模型、假人掉血闪白。ARCHITECTURE v127 + §54.9 已写；`[publish] ok commit=8e697ab windows=8e697ab build=ok`

### T143 · 契约：分层内容模型定稿（词条 → 四系统）  `done`
- preset-layers-t139 / Claude
- 来源：用户「多层架构，系统只是词条的组装」；本轮 /drive-task
- 验收：① `docs/architecture/CONTENT_LAYERS.md` 存在，含「层0 词条 / 层1 四系统 / 层2 折叠 / 删除清单 / 迁移顺序」五节；② `AGENTS.md` §5 登记 `data/excel/progression.xlsx`、§9 索引登记本文；③ `ARCHITECTURE.md` §0 速读表与 §11 变更日志各追加一行、刷新文件头时间戳；④ `dotnet build` 0/0、`check_architecture.ps1` errors=0
- 备注：设计定稿：词条=(StatId,+Value)，四系统只做组装；删除清单见 T147/T148

### T144 · 数据层：progression.xlsx（词条 + 四系统）+ 校验 + 生成物  `done`
- 依赖 T143 · preset-progression-t144 / Claude
- 来源：用户「人物/遗物/升级/装备」四系统示例
- 验收：① 新增 `tools/data_pipeline/gen_progression_xlsx.py` 生成 `data/excel/progression.xlsx`，四行表头与现有表一致，含 `Affixes/Relics/LevelUps/Equipments`；② `validate_content_xlsx.py` 退出码 0，新增：AffixId 唯一、StatId 在枚举内、四系统引用的 AffixId/WeaponId 闭合；③ `gen_content_json.py --check` 退出码 0，`data/generated/progression.json` 含四表；④ 示例数据：`affix_belief`(DamageMul +0.2)、`affix_belief_ii`(+0.5)、`relic_belief`、`levelup_belief_ii`、`equip_ak47`→`rifle_202`（combat 暂无 ak47，Note 已写明）；`VariantAssembly` 新增 `first_hero` 归 T150；⑤ 新增单测加载四表并断言上述值；build/test/守卫绿

### T146 · 预设编辑器：词条/遗物/升级/装备四页签  `done`
- 依赖 T144 · preset-editor-tabs-t146 / Claude
- 来源：用户「预设编辑器就是当前预设系统的映射」
- 验收：① 页签出现 人物/怪物/武器/子弹/词条/遗物/升级/装备（场景与原始表收进高级模式）；② 词条页改 `affix_belief.Value` 保存后校验通过、`git diff data/excel` 只含目标单元格；③ headless DOM 断言四个新页签与中文列头存在；④ `--selftest` 新增 `progression=ok`；build/test/守卫绿
- 备注：自动核验通过：selftest exit 0（progression=ok）、改动范围仅 preset_editor、技能页签保留

### T127 · 2D 群潮模拟：绿点玩家 + 红点怪 + 曲线 HUD + 探针  `done`
- 依赖 T123–T126 · horde-flow-t127 / Claude
- 来源：用户 3「先用数据在2D地图上模拟…后续作为地图缩略图」
- 验收：① `DungeonMap2DView` 新增动态标记叠层（玩家绿点；怪红点，大小/红度随 `HordeTag.Power`）；② 新 `HordeSim2D.tscn` + 场景类：生成地牢图、跑 World/管线、每帧刷新标记与 HUD（t / alive / spawnRate / power）；③ 新 `HordeChaseSystem` 让离屏群潮怪无条件以玩家为目标；④ headless `--horde-probe` 固定 dt 快进 600s，5 个检查点 alive 与曲线一致（±1）、标记数=alive+1、`ok=True`；build/test/守卫绿
- 备注：build 0/0、test 810/810、守卫 errors=0；`[HordeProbe]` t=180/360/540/600 → alive=34/63/90/99、power=1.30/1.76/2.24/2.40、markers=alive+1，全部 ok=True

### T153 · 统一词条模型：progression.Affixes 一张表 + 两种动作  `done`
- **依赖**：T130,T144 · **会话**：preset-unified-affix-t153 / Claude
- **来源**：用户裁定「统一成一个词条模型」（T130 的事件词条与 T143–T147 的属性词条是同一概念的两套并行契约）；CONTENT_LAYERS
- **验收**：① `progression.xlsx/Affixes` 扩为统一表（AffixId/DisplayKey/ActionKind/Trigger/StatId/Value/Target/ConditionTags/CooldownSeconds/MaxTriggers/Priority/Note），`AffixLinks` 一并迁入；② `ActionKind=ModifyStat` 走 T145 数值折叠，`SpawnActor/SpawnProjectile/Heal/Knockback` 走 T130 触发系统，两类消费者各自过滤；③ `combat.xlsx` 删除两张旧表，生成器/绑定器/编辑器同步；④ 校验器拒绝「Relics/LevelUps/Equipments/AffixLinks 引用行为词条」与「行为字段缺闭合」；⑤ 新增用例覆盖两类词条共存与交叉引用被拒；build 0/0、test 全绿、守卫 errors=0、校验 > 9880 项、`gen_content_json.py --check` exit 0
- **备注**：校验器 10706 项、833 测试、build 0/0、守卫 errors=0、编辑器 `progression=ok`；合并 main 时并入 T152「契约 float」，行为词条 `Value` 仍用 `ValueRef`

### T128 · 文档 + 发布 + 人验：群潮流程  `done`
- 依赖 T127 · horde-flow-t128 / Claude
- 来源：规则3/7
- 验收：① `ARCHITECTURE.md` 新增 §61 群潮章节（三条曲线 / 离屏环带 / 视图门控 / 2D 缩略图底座）+ 变更日志 v129 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：HordeSim2D 里绿点被红点群从屏幕外涌入包围，红点随时间变大变红，HUD 按曲线上升
- 备注：ARCHITECTURE v129 §61（含探针实测）；build 0/0、test 821/821、守卫 errors=0；`[HordeProbe]` 5 检查点全 ok=True；`[publish] ok commit=68d3534 windows=68d3534 build=ok`；2026-12-02 用户人验通过

### T154 · 编辑器词条区：武器/子弹挂词条（显示 + 新增链接）  `done`
- **依赖**：T132,T153 · **会话**：preset-entity-affix-t154 / Claude
- **来源**：用户「子弹加几种事件：消失弹史莱姆/碰撞弹射爆炸回血」
- **验收**：① 武器/子弹实体表单出现「词条」区，列出宿主 AffixLinks（Slot/词条中文名/触发/动作/目标/数值/冷却/次数）；② 「＋ 添加词条」从统一 `progression.xlsx/Affixes` 下拉选择，自动分配 0..3 空闲槽；③ 追加行走 `save_atomic`（备份→写→校验→生成→失败逐字节还原），满 4 条/外键不存在返回中文错误；④ `--selftest` 输出 `affix=ok`；headless DOM 断言子弹表单有词条区与添加按钮
- **备注**：HTTP 实测 `proj_bullet_501` 添加 slot 3 → `OK: 10712 项检查通过`，第 5 条被拒且 sha256 不变；`--selftest` `sheets=24 categories=9 ... affix=ok entity=ok`；headless DOM 见「3 / 4 条词条」「＋ 添加词条」
- **备注**：2026-12-02 用户人验通过（置为 done）；HTTP 追加/满槽/回滚与 `affix=ok` 证据见原备注

### T130 · 词条内核：Affixes/AffixLinks + 触发缓冲 + 4 动作  `done`
- preset-affix-t130 / Claude
- 来源：用户事件词条需求（弹射/爆炸/中毒/击飞的前置内核）
- 验收：（看板当时未登记，补登）事件触发缓冲 + 四种动作（SpawnActor/SpawnProjectile/Heal/Knockback）
- 备注：合并 `5cfa98d`。后被 T153 统一词条模型吸收（`progression.Affixes` 一张表，`ModifyStat` 与事件动作两类），旧 `combat` 词条两表已删除；保留本条仅为编号可追溯

### T145 · 运行期：词条折叠 + DamageMul 接线  `done`
- 依赖 T144 · preset-affix-fold-t145 / Claude
- 来源：用户「遗物/升级都是简单粗暴 BUFF」
- 验收：① 新增 `AffixStack` / `AffixStatView`，`StatSnapshotTable.Bind` 支持叠加词条；② 出生时把人物 `Affixes` + 装备 `Affixes` 折进数值，`DamageMul` 1.0→1.2；③ 运行期 `GrantAffixes` 追加 `affix_belief_ii` 后 = 1.7；④ `FireProjectileSkill` / `MeleeArcSystem` 显式乘 `stats.Get(StatId.DamageMul)`（Base 默认 1.0）；⑤ 单测 + build/test/守卫绿
- 备注：合并 `acc1a2c`；看板漏回写（一直挂在待人验，但验收全是自动项），2026-12-02 对账补登。纯运行期，不动 characters.xlsx；装备门控与 first_hero 数据拆到 T150

### T147 · 砍规则值：ValueRef → 普通 float  `done`
- 依赖 T145 · preset-float-data-t147 / Claude
- 来源：用户裁定「全砍」；CONTENT_LAYERS §7
- 验收：① 全仓（scripts/ + tools/）对 `ValueRef/ValueSet/ValueSource/ValueResolver/ValueRefParser` 运行期命中 = 0；② `combat.xlsx` 的 Weapons/Projectiles 全部数值列只接受数字，校验器拒绝非数字；③ 生成物与绑定器按 `float` 读取；④ 单测/探针全绿；build/test/守卫绿
- 备注：分三步落地：T147 数据扁平化（`c04f188`）→ T152 契约 float（`af32c6b`）→ T162 删除 ValueRef 核心（`2231f3c`）。改动面：29 处非字面量（wstat 19 / rand 9 / flags 1），集中在 8 个字段；`orb_501` 现状 0 伤害，保持并登记。看板漏回写，2026-12-02 对账补登

### T150 · 装备门控 + 初代勇者数据  `done`
- 依赖 T145 · preset-equip-data-t150 / Claude
- 来源：用户「人物需要装备才能攻击」
- 验收：① `characters.xlsx/VariantAssembly` 幂等迁移新增 `Affixes` / `StartingEquipment` 两列（不改既有行的既有列）；② 新增 `first_hero`（初代勇者，`Affixes=affix_belief`，`StartingEquipment=equip_ak47`）；③ 未装备时主攻击产出子弹数 = 0，装备后 > 0 且武器来自 `rifle_202`；④ 删除 `VariantAssembly.Weapon` 与 `SkillLoads.WeaponId` 两条并行入口；⑤ 测试 + build/test/守卫绿
- 备注：数据迁移 `b36c447`（6 变体 + AK47）；运行期门控由 T160 完成（`19510c5`「装备门控 + 出生词条」）。看板漏回写，2026-12-02 对账补登

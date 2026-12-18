# 任务看板（自动生成，勿手改）

> 唯一写入方式：`python3 tools/tasks.py <add|claim|set|board>`
> 详情：`docs/tasks/<ID>.md`

## T · 任务

| ID | 任务 | 状态 | 版本 | 负责人 | 提交 |
|---|---|---|---|---|---|
| T1 | `MapCell` 组件 + 格→世界坐标换算 | done | — | dungeon-ecs-tiles | c4f8eea |
| T10 | 灰盒升级为游戏世界入口**：跟随相机 + 真怪物（哥布林/史莱姆/食人魔） | done | — | greybox-world | 993a9fa |
| T100 | 伤害飘字重叠可读性：确定性错位 + 绘制层序 | done | — | damage-fx-t98 | f2cea6b |
| T101 | 命中体积调试可视化（亮色、穿透模型、可开关） | done | — | damage-fx-t98 | f2cea6b |
| T102 | 文档 + 发布：飘字重叠与命中体积调试 | done | — | damage-fx-t98 | 352cca1 |
| T103 | 3D 球–胶囊命中判定：脚底→头顶完整对齐 | done | — | hit-3d-capsule | acfef27 |
| T104 | 扫掠球 CCD：高速子弹不再穿隧 | done | — | hit-3d-capsule | — |
| T105 | 子弹出生高度抬到射手躯干 | done | — | hit-3d-capsule | acfef27 |
| T106 | 文档 + 发布：3D 命中体积与 CCD | done | — | hit-3d-capsule | 529d661 |
| T107 | 带动画怪物资源接入：多段骨骼前缀片段匹配 + 怪物模型/AnimClips | done | — | t107-monster-anim | — |
| T108 | 灰盒恢复四怪阵容 + 怪物动画端到端探针 | done | — | t108-monster-anim | d97e9fc |
| T109 | 怪物战斗链路端到端探针：怪物→武器→开火→正确伤害（双向） | done | — | t109-monster-combat | 255b7a2 |
| T11 | 2D 地图墙圈可见性 | done | — | dungeon-wall-ring | 182c606 |
| T110 | 文档 + 发布：动画怪物与怪物战斗链路 | done | — | t109-monster-combat | 2913386 |
| T111 | 预设编辑器底座：模型加载 + 原子保存 + 校验/生成闸门 | done | — | preset-editor-t111 | 238742d |
| T112 | 五页签 UI + 全列网格 + 保存闭环 | done | — | preset-editor-ui-t112 | cedda7e |
| T113 | 类型控件 + 外键/枚举下拉 + 结构化校验错误 | done | — | preset-editor-typed-t113 | 389bffe |
| T114 | 场景生成参数数据化 + 场景页 | done | — | preset-editor-scene-t114 | d9572f6 |
| T115 | combat 运行期改读生成物（去掉静态镜像） | done | — | preset-editor-combat-t115 | dc4bd86 |
| T116 | 场景外观编辑（tile_catalog / propRules） | done | — | preset-editor-tiles-t116 | 42380d1 |
| T117 | 文档 + 启动脚本 + 发布 | done | — | preset-editor-docs-t117 / Claude | 6ec9a0e |
| T118 | 光标射线先命中敌人体积（不再只取方向） | done | — | aim-raycast-t118 | e54a2e4 |
| T119 | 弹道真正使用三维瞄准点（向上打空中、平飞打地面） | done | — | aim-raycast-t118 | — |
| T12 | 房型显示口径统一为 5 种 | done | — | dungeon-room-labels | 182c606 |
| T120 | 训练房高空假人 + 端到端射线命中探针 | done | — | aim-raycast-t118 | b4ac9b3 |
| T121 | 文档 + 发布 + 人验：射线瞄准与三维弹道 | done | — | aim-raycast-t118 | 67aa3f7 |
| T122 | 预设显示层：id→中文 + 悬浮数值 | done | — | preset-display-t122 | 4d3963c |
| T123 | 群潮曲线数据真源 + 求值器 | done | — | horde-flow-t123 | 2064d67 |
| T124 | 群潮生成系统：玩家房间离屏环带 + 曲线预算 | done | — | horde-flow-t124 | f480ab2 |
| T125 | 怪物数值成长：难度倍率接入 HP/伤害/移速 | done | — | horde-flow-t125 | 8d9fff3 |
| T126 | 离屏只算数据：进屏才挂 View/ViewAppearance | done | — | horde-flow-t126 | 33caddc |
| T127 | 2D 群潮模拟：绿点玩家 + 红点怪 + 曲线 HUD + 探针 | done | — | horde-flow-t127 | 2892e85 |
| T128 | 文档 + 发布 + 人验：群潮流程 | done | — | horde-flow-t128 | 66309db |
| T129 | 固定项族 schema：角色/怪物数值包固定属性集 + 校验 | done | — | preset-fixed-t129 | bc10647 |
| T13 | 陷阱摆件 | done | — | dungeon-trap-prop | 182c606 |
| T130 | 词条内核：Affixes/AffixLinks + 触发缓冲 + 4 动作 | done | — | preset-affix-t130 | 071645c |
| T131 | 编辑器实体视图（后端） | done | — | preset-entity-t131 | 486bc89 |
| T132 | 编辑器实体表单（前端） | done | — |  | 486bc89 |
| T133 | 词条动作扩展：弹射/爆炸/中毒/击飞 | todo | — | — | — |
| T134 | 技能独立表 Skills + 技能页 | done | — | — | 3414ba5 |
| T135 | 新增实体（模板克隆） | todo | — | — | — |
| T136 | 文档 + 发布 + 人验：实体视图与词条 | todo | — | — | — |
| T137 | 敌人受击无敌帧归零，修快速武器「吞子弹」 | done | — | enemy-invuln-t137 | 665acb5 |
| T138 | 文档 + 发布 + 人验：敌人无敌帧归零 | done | — | enemy-invuln-t137 | 665acb5 |
| T139 | 子弹外观包接入真实模型（预设层） | done | — | weapon-bullet-chain-t111 | f7931d4 |
| T14 | 正式场景 `DungeonGame.tscn`：人物接入 ECS 3D 地牢 | done | — | dungeon-game-scene | 2923af9 |
| T140 | 子弹按预设外观渲染（运行期视图） | done | — | bullet-view-t140 | 0eacf92 |
| T141 | 场景端到端探针：持枪 → 开火 → 子弹模型 → 伤害 | done | — | weapon-chain-probe-t141 | ba00c5a |
| T142 | 文档 + 发布 + 人验：武器/子弹全链路 | done | — | weapon-chain-docs-t142 | 40080ba |
| T143 | 契约：分层内容模型定稿（词条 → 四系统） | done | — | preset-layers-t139 | 17c91ba |
| T144 | 数据层：progression.xlsx（词条 + 四系统）+ 校验 + 生成物 | done | — | preset-progression-t144 | d421671 |
| T145 | 运行期：词条折叠 + DamageMul 接线 | done | — | preset-affix-fold-t145 | 071645c |
| T146 | 预设编辑器：词条/遗物/升级/装备四页签 | done | — | preset-editor-tabs-t146 | 123e183 |
| T147 | 砍规则值：ValueRef → 普通 float | done | — | preset-float-data-t147 | 071645c |
| T148 | 砍能力位/熔炉：Objects → 类型化表 | todo | — | — | f193a64 |
| T149 | 文档 + 发布 + 人验：分层内容模型 | todo | — | — | — |
| T15 | 墙体阻挡：人物不能穿墙/障碍/图外 | done | — | dungeon-wall-collision | 97bda8d |
| T150 | 装备门控 + 初代勇者数据 | done | — | preset-equip-data-t150 | 071645c |
| T151 | 收缩 `ObjectDefId` 语义不一致（weapon/projectile=槽位，effect=哈希） | todo | — | — | — |
| T153 | 统一词条模型：progression.Affixes 一张表 + 两种动作 | done | — | preset-unified-affix-t153 | 3af5d49 |
| T154 | 编辑器词条区：武器/子弹挂词条（显示 + 新增链接） | done | — | preset-entity-affix-t154 | c521dab |
| T16 | 场景内战斗冒烟：左键开枪、子弹在 3D 平面推进 | done | — | dungeon-combat-seam | d363777 |
| T163 | 2D 群潮：可见范围圈 + 怪点内外圈着色 | done | — | horde-sim-visibility-t163 / Claude | 08b9b90 |
| T164 | 2D 群潮：玩家 WASD 可控移动 | done | — | horde-sim-input-t164 / Claude | 08b9b90 |
| T165 | 2D 群潮：ECS 数值碰撞（人物/怪不穿墙） | done | — | horde-sim-collision-t165 / Claude | 08b9b90 |
| T166 | 2D 群潮：右侧难度曲线面板（显示 + 编辑 + 应用/保存） | done | — | horde-curve-derived-t166 / Claude | 08b9b90 |
| T167 | 契约 ValueSet → float（原 T152） | done | — | preset-float-contract-t152 / Claude | 89990b2 |
| T168 | 装备门控 + 出生词条（原 T160） | done | — | preset-equip-gate-t160 / Claude | — |
| T169 | 删除 ValueRef 核心（原 T162） | done | — | preset-remove-valueref-t162 / Claude | — |
| T17 | 正式入口 + 文档收尾 | done | — |  | be00c36 |
| T170 | 删除熔炉/配方/簇/位矩阵/空数值层（原 T163b） | done | — | preset-strip-forge-t163 / Claude | 89990b2 |
| T171 | 砍到最小原型：初代勇者 + AK47 + 普通子弹 + 四条 progression | done | — | preset-minimal-t171 / Claude | 4d0c5c4 |
| T172 | 把训练假人做成怪物预设（怪物页可见、场景走数据装配） | done | — | preset-dummy-monster-t172 / Claude | 4d0c5c4 |
| T173 | HordeSim2D 空怪物池启动崩溃（地图不显示 + 每帧 NRE） | done | — | horde-empty-pool-t173 / Claude | 08b9b90 |
| T174 | 预设编辑器：选中行高亮 | done | — | preset-editor-rowhl-t174 / Claude | 10d7be6 |
| T175 | 灰盒：4 个训练假人按正方形分散站立 | done | — | greybox-four-dummies-t175 | d8b5d9c |
| T176 | 装备/遗物/升级/被动：运行期持有状态与授予接口 | done | — | equip-state-t176 | d8b5d9c |
| T177 | 装备界面：装备/遗物/升级/被动四分区面板 | done | — | equip-panel-t177 | d8b5d9c |
| T178 | 预设编辑器保存后实时热更：代次戳 → 游戏自动重载场景 | done | — | content-hot-reload-t178 | d8b5d9c |
| T179 | 文档 + 发布 + 人验：四假人 / 装备界面 / 热更 | done | — | docs-publish-t179 | 9f21a2c |
| T18 | 灰盒怪物占位白模改为箭头（朝向一眼可辨） | done | — | monster-arrow / hero-arrow | 4bf7853 |
| T180 | 新增「增伤放大」属性与词条：所有增伤类效果 +30%（折叠层） | done | — | damage-amp-t180 | e2b82a5 |
| T181 | 伤害链路端到端：增伤放大词条经开火真实抬高子弹伤害 | done | — | damage-amp-t181 | ac2acbb |
| T182 | 词条标签：Affixes 加 Tags 列 + tag.affix_damage（流派分类基础） | done | — | affix-tags-t182 | c3a03bd |
| T183 | 增伤放大改为标签驱动，删除 StatId 白名单 | done | — | affix-tag-amp-t183 | db98c65 |
| T19 | 武器触发节奏接入技能开火链路（Auto / Semi / Charge 真正生效） | done | — | weapon-trigger-gate | e031176 |
| T190 | 子弹穿透耗尽后立即消失（视觉不再穿过敌人） | done | — | bullet-pierce-despawn-t190 | — |
| T191 | 删战斗侧死表/死列：combat.StatPacks + Objects.StatPacks/RenderId | done | — | preset-slim-t183 | 6eecf96 |
| T192 | VisualPacks 合并为单张 ArtPacks（纯表合并，零行为） | done | — | preset-slim-t192 | c5c3188 |
| T193 | 武器单一真源：删 characters.xlsx/Weapons | done | — | preset-slim-t193 | 064729c |
| T194 | 子弹表收缩：删零生产读取列 | done | — | preset-slim-t194 | 44b1434 |
| T195 | Actors 合表 + 数值面按域必填 | done | — | preset-slim-t195 | 7964f3f |
| T196 | Options 统一：Relics/LevelUps/Equipments 合并 | done | — | preset-slim-t196 | 2ce0d27 |
| T197 | 删 Objects/Tags 位矩阵与能力位（承接 T148） | done | — | preset-slim-t197 | 758567f |
| T198 | ArtPacks 四字段：击中/销毁 + ImpactEffect 迁移 | done | — | preset-slim-t198 | 7de436f |
| T199 | 子弹出生首帧幽灵扫掠：PreviousPosition 未初始化 + 命中检测先于推进 | done | — |  | c301528 |
| T2 | `MapTileSpawnSystem` 把 `DungeonMap` 变成 ECS 实体 | done | — | dungeon-ecs-spawn | cb98b71 |
| T20 | 清掉「武器自己开火」死路 | done | — | weapon-dead-path | 3eda0cb |
| T200 | 弹道命中策略运行期结算（HitPolicy 8 成员） | done | — | projectile-hit-policies | 4215075 |
| T201 | 弹道目标锁：阵亡重选与移动目标提前量（Bounce/Homing 共用） | done | — | bounce-target-lock | 4215075 |
| T202 | 预设编辑器字段同步：对齐 T193–T198 化简后的内容模型 | done | — | preset-editor-sync-t202 | 4d332d9 |
| T203 | 战斗字段收口：武器行唯一数值真源 + 删死列 | done | — | field-combat-t203 | d56ea84 |
| T204 | 成长域收口：删 Tags、Options 改枚举、词条增伤显式化 | done | — | field-growth-t204 | 37f5ccf |
| T205 | 已删概念死代码清除 | done | — | field-deadcode-t205 | 2c421fb |
| T206 | 伤害结算正确性：按步游标 + 派生子弹统一入口 | done | — | field-damage-t206 | b66cef1 |
| T207 | 美术接入闭环：怪物/特效样式、染色、命中特效单源 | done | — | field-art-t207 | 04db290 |
| T208 | 技能 = 词条 + 视觉；人物/武器可挂载 | done | — | skill-affix-t208 | 3414ba5 |
| T209 | 角色域收口：删 InputPacks 与 Actors 死列 | done | — | field-character-t209 | 8a79447 |
| T21 | 操作接入 ECS + 三处方向缺陷（W/S 反、屏幕上方取错轴、朝向偏 90°） | done | — | input-debug | 1b8ceb1 |
| T210 | 人物数值面按原始清单收口：StatPacks 58 → 15 | done | — | field-stats-t210 | 75ce01a |
| T211 | 战斗表按原始清单收口：武器/子弹/特效只留清单内字段 | done | — | field-combat-t211 | bb39774 |
| T212 | 本轮字段清洗收尾：新列接线、旧反馈不回退、死字段清零 | done | — | field-cleanup-t212 | 3414ba5 |
| T213 | T211 行为退化与死字段收尾 | done | — | field-deadcode-t213 | 3865674 |
| T214 | T210/T211 死系统收尾：顿帧震屏、Mana 链、孤儿 CastRequest | done | — | field-deadcode-t214 | 23b5b35 |
| T215 | 武器相位与充能死字段清理：PhaseRemaining / PhaseDuration / ChargeElapsed / Recoil / SpreadSeed | done | — |  | 3414ba5 |
| T218 | 预设编辑器：外观路径素材下拉框 + 浏览器实时缩略图 | done | — | visual-config-t218 | — |
| T219 | 表现修复：无模型特效不再画三角占位；假人外观包补动画映射 | done | — | visual-config-t218 | — |
| T22 | 预设组合测试组：共享整链测试台 + 全角色矩阵 | done | — | combat-chain-fixture | a9be09b |
| T220 | 实体页外观字段统一：武器/子弹页展开 ArtPacks 行 | done | — | appearance-fields-t220 | — |
| T221 | 词条只收可设数值；技能动作回归技能表 | done | — |  | ac9c336 |
| T222 | 幸运一击：Luck 驱动概率 + 武器沿用人物词条 | done | — | lucky-strike-t222 | — |
| T223 | 通用震屏：按伤害归一化 + 暴击加成 | done | — | screen-shake-t223 | — |
| T224 | 幸运一击表现：全屏闪屏 + 幸运飘字 | done | — | lucky-fx-t224 | — |
| T225 | 文档 + 发布 + 人验：震屏/闪屏/幸运一击 | done | — | docs-release-t225 | — |
| T226 | 修：武器技能包从未覆盖人物技能槽（R 键仍是大招空壳） | done | — |  | 403faf8 |
| T229 | 系统预设运行时：config/system_presets.json 驱动震屏 + 默认值下调 | done | — | system-presets-t226 | — |
| T23 | 数据陈旧导致整族系统不注册时启动即失败 | done | — | stale-content-guard | 1b8ceb1 |
| T230 | 预设编辑器新增「系统预设」页（编辑 system_presets.json） | done | — | system-editor-t230 | — |
| T231 | 文档 + 发布 + 人验：系统预设与震感调优 | done | — | docs-release-t231 | — |
| T232 | 震屏手感重做：trauma 累积 + 平滑噪声扰动 + 降频/节流 | done | — | shake-trauma-t232 | 31e7460 |
| T233 | 文档 + 发布 + 人验：震屏手感重做 | done | — | docs-release-t233 | 31e7460 |
| T236 | 编辑器组件化：同一组件一份定义、一套界面 | done | — |  | — |
| T237 | 外观包归属：一个外观包只能属于一个实体 | done | — | pack-owner-t237 | c61d296 |
| T238 | 引擎数值两源叠加修复 | done | — | numeric-stack-t234 | 49a8fb4 |
| T239 | 同源组件化：文档 + 发布 + 人验 | done | — | docs-release-t239 | 660b144 |
| T24 | 准星旁的朝向箭头方向错误 | done | — | t24-crosshair-aim | 1b8ceb1 |
| T240 | 相机包归属：一个相机包只能属于一个实体 | done | — | pack-owner-t240 | 3cb08e5 |
| T241 | 武器包含人物属性：数据 + 编辑器同一套数值组件 | done | — | weapon-stats-t241 | 9bd2a26 |
| T242 | 运行时：武器属性叠加进持有者 | done | — | weapon-stack-t242 | 9bd2a26 |
| T243 | 武器属性组件：文档 + 发布 + 人验 | done | — | weapon-docs-t243 | 2880815 |
| T244 | 投送模块数据 + 编辑器抽象：Weapons 五个子弹参数 | done | — | bullet-delivery | — |
| T245 | 开火链：弹道数量 + 散射角度 + 散射颗数 | done | — | bullet-delivery | — |
| T246 | 命中链：穿透次数 + 弹射次数 | done | — | bullet-delivery | — |
| T247 | 文档 + 发布 + 人验：子弹投送模块 | done | — | bullet-delivery | — |
| T248 | 删除零引用文件与死符号（第一批） | done | — | dead-code-batch1-t248 | 98954b7 |
| T249 | 删除不可达的旧 3D 地牢构建器集群 | done | — | dungeon-legacy-t249 | 1f21964 |
| T25 | debug 常驻面板：FPS + 摄像机角度 | done | — |  | 1b8ceb1 |
| T250 | 删除行为词条槽（AffixLinks）死链路 | done | — | affix-slots-t250 | 997119c |
| T251 | 删除仅测试使用的重复实现 | done | — | test-dup-t251 | 8d4bd1f |
| T252 | 清理写只读组件与字段 | done | — | write-only-t252 | 944dda4 |
| T253 | 数据/配置/文档残留收口 | done | — | config-docs-t253 | 0f6419d |
| T254 | 数据列收口：删除无运行期读取方的 DisplayKey 列 | done | — | displaykey-t254 | 1f284f7 |
| T255 | 弹射选敌：目标池 + 运行时统计组件（性能前置优化） | done | — | bounce-target-pool | f22e73d |
| T256 | 文档 + 发布 + 人验：弹射目标池 | todo | — | bounce-target-pool | — |
| T257 | 稳态零分配用例：warm-up 改为按稳态判定（适配慢弹速） | done | — | alloc-warmup | bf451d3 |
| T258 | 预设网页一键同步远端（发布到 Windows） | done | — | preset-publish-t258 | ffbc9f3 |
| T259 | 弹射不能弹回打过的敌人：子弹命中历史（环形 8 槽） | done | — | bounce-hit-history | 1e8499c |
| T26 | 左键开火：真实鼠标事件能射出子弹 | done | — |  | 1b8ceb1 |
| T260 | Sim2D 群潮池接回训练假人 | done | — | horde-dummy-t260 | ee79c42 |
| T261 | 3D 场景格边长倍率 0.3：每格 6.0m → 1.8m | done | — | cell-scale-t260 | 030d56e |
| T262 | 编译 Linux GDExtension .so 并登记，消除 linux.x86_64 加载失败报错 | done | — | ubuntu-gdext-fps | — |
| T263 | 提供独立运行脚本(灰盒/主场景) + 编辑器F5与独立运行帧率对照文档 | review | — | fps-run | a898aea |
| T264 | 测试人物恢复带动画三维模型（资产缺失修复） | done | — | hero-anim-model | b8b957c |
| T265 | 模型缺失前置门禁：外观包 ModelPath 文件不存在时明确失败 | done | — | hero-anim-model | — |
| T266 | 文档 + 发布 + 人验：测试人物动画模型 | review | — |  | — |
| T27 | 预设行：一行数据 = 人物 + 武器 + 子弹（怪物同样按行生成） | done | — | preset-row | 5ffafd5 |
| T28 | 相机视角偏移降晕：盒式死区 + 平移限速 | done | — | camera-comfort | 91d3629 |
| T29 | 相机跟随探针接入可达场景 | done | — | camera-probe-scene | 49c4237 |
| T3 | `TileBatchView` + 正式场景 `DungeonWorld.tscn`（ECS 格子 → 彩色方块；相机/HUD/换图） | done | — | dungeon-ecs-view | a66e67b |
| T30 | debug 面板：加 git 版本号 + 修「看不到面板」 | done | — | t28-debug-panel-fix | 1b8ceb1 |
| T31 | 去掉相机准星，只保留系统鼠标指针 | done | — | cursor-only | 91d3629 |
| T32 | debug 面板可收起 + 相机参数热调 | done | — | t32-debug-camera | 1b8ceb1 |
| T33 | 射击看得见：子弹实体带视图 + 武器/子弹用细长箭头占位 | done | — | t33-fire-visible | 91d3629 |
| T34 | 人物选择面板（2D 场景，debug 面板按钮实例化） | done | — | character-select | d33be16 |
| T35 | 开火视觉：死弹不销毁 / 视图不回收（残影）+ 新租视图首帧从原点插值（一帧怪位置） | done | — | fire-visual-fix | 80d3974 |
| T36 | 战斗框架 1/7：事件契约收口 + 反馈订阅骨架 | done | — | combat-events | eaae172 |
| T37 | 战斗框架 2/7：伤害管线（暴击快照 + 类型抗性 + 护甲） | done | — | damage-pipeline | eda731a |
| T38 | 战斗框架 3/7：AI 移动（追击 + 保持距离 + 群体分离） | done | — | ai-locomotion | f0766da |
| T39 | 战斗框架 4/7：统一攻击三段时序（前摇/判定/后摇，远程+近战）+ 近战弧 | done | — | 依赖 T36, T37 · attack-timeline-t39 | f860bd3 |
| T4 | 架构文档（ARCHITECTURE 新章节 + ECS 组件表） | done | — | dungeon-ecs-docs | 095ef3d |
| T40 | 战斗框架 5/7：表现反馈系统（顿帧 / 震屏 / 闪白 / 命中特效实体） | done | — | feedback-systems-t40 | 0246186 |
| T41 | 战斗框架 6/7：动画状态机（白模降级） | done | — | 依赖 T36, T40 · anim-fsm-t41 | c8b6a79 |
| T42 | 战斗框架 7/7：整链探针 + 架构文档收口 | todo | — | — | fa10fac |
| T43 | 视图插值语义修正：固定步边界推进 From/To，消除「冻一帧跳两格」 | done | — | interp-fix | e3e9278 |
| T44 | 按住按武器类型连续触发：Semi 按住连发 / Charge 蓄满自动释放 | done | — | auto-fire | bde2f13 |
| T45 | Shift 冲刺在真实管线里被 MovementSystem 抢跑（位移恒 0） | done | — | dash-order | 9121f88 |
| T46 | 灰盒端到端：真实按键 → 冲刺/技能冷却 → HUD 计时器（Excel 联动） | done | — | skill-probe | 0cc2beb |
| T47 | 输入/技能链路四缺陷：长按左键不连发、Shift 只生效一次、Q/F 无反馈、R 冷却中可重置 | done | — | 依赖 T44, T45, T46 · skill-input-fixes | 2cb4090 |
| T48 | 地块预设表 v2：地块 → 一组样式（颜色/高度/下沉/权重/房型） | done | — | tile-preset-t48 | — |
| T49 | ECS 组件 `TileStyle` + 出图时按预设写样式 | done | — | tile-preset-t49 | — |
| T50 | 视图按样式合批 + 场景接线 | done | — | tile-preset-t50 / Claude | 5f9e112 |
| T51 | 文档收口：ARCHITECTURE 新章节 + ECS.md 组件表 + 变更日志 | done | — | tile-preset-t51 | — |
| T52 | `flags:` 值源接进开火路径（消掉 3 个 0 伤害预设） | todo | — | — | 24c13e4 |
| T53 | 死亡端闭环：死者不再开火/施法、尸体按数据回收 | todo | — | — | — |
| T54 | 子弹两条生成路径组件统一 + `ContentSlot` 哨兵 | todo | — | — | — |
| T55 | 命中缓冲跨固定步重放 + HUD 护甲公式分叉 | todo | — | — | — |
| T56 | 无读取方数据列 / 死代码清理（或接线） | done | — | — | 3414ba5 |
| T57 | 战斗框架前置收尾：T37 数值补值（抗性/尸体延迟）+ T36 Effects 表与命中载荷 | done | — | 依赖 T36, T37 · combat-prereq | 26fc685 |
| T58 | DungeonGame 正式场景接地块预设 + 相机俯角 90°→60°（看得到立方体） | done | — | tile-game-preset-t57 / Claude | — |
| T59 | 3D 地块最基础光照：方向光 + 环境光 + 受光材质（看清立方体） | done | — | tile-light-t59 / Claude | 3962af7 |
| T6 | 灰盒试验场场地骨架（模块化 blockout，`GreyboxArena.tscn`） | done | — | greybox-t1-blockout | 1accea6 |
| T60 | 子弹销毁视觉：表现层回收挂点 + 占位效果 | done | — | bullet-despawn-fx-t60 | c337db6 |
| T61 | 3D 铺砖对齐 2D 地图：只画墙圈 + 房型配色 + 删除 DungeonWorld | done | — | 依赖 T58, T59 · map2d-direct | 996bfb3 |
| T62 | 全仓 C# 缩进统一为 Tab（并锁进 .editorconfig） | done | — | tab-indent-t62 | 5319833 |
| T63 | 场景物件实体化：预设只决定视觉，逻辑由 ECS 组件决定 | done | — | props-t63 | a3114dc |
| T64 | Debug 可观测性：怪物名称/血条 + Q 武器切换与面板武器行 | done | — | debug-observability-t64 | f860bd3 |
| T67 | 受击闪白可见（碰撞体反馈第一环） | done | — | sandbox-hit-flash | 0bc6a3e |
| T68 | 两类碰撞体的反馈差异（数据驱动验证） | done | — |  | 15dd658 |
| T69 | 沙盒人验 + 推送收尾 | done | — | sandbox-feedback-doc | c7242ad |
| T7 | 材质 / 光照基准区（金属度×粗糙度球列 + 灯光对标） | done | — | greybox-t2-material | 993a9fa |
| T70 | （可选，待裁定）碰撞体类型标识 HitKind + 按类型反应包 | done | — |  | c7242ad |
| T71 | 近战可见性与运行时验证：挥击占位面片 + `--melee-probe` | done | — | melee-visual-t71 | f860bd3 |
| T72 | 美术资产归一化流水线：Blender 量尺寸 + 剥骨骼辅助网格 + 输出 `assets/models/` | done | — | model-pipeline-t72 | ef6d03f |
| T73 | 预设数据填值：人物/怪物/武器 13 个外观包接真实模型 | done | — | model-pipeline-t73 | 4115460 |
| T74 | 运行期接线：怪物/武器拿到 combat 外观包并渲染真实模型 | done | — | model-pipeline-t74 | 11c63b9 |
| T75 | 技术路线文档 + 人验收尾 | done | — | model-pipeline-t75 | bd89e6b |
| T76 | 近战命中断链：挥击打不到人（玩家与怪物双侧） | done | — | melee-hit-t76 | a2ecc38 |
| T77 | 一键交付脚本（push → Windows 拉取 → 编译） | done | — | publish-script | 9dfdea4 |
| T78 | 动画系统：预设 → 状态机 → 显示（核心 + 数据通路 + 接线） | done | — | anim-system-t78 | 67f9834 |
| T79 | 动画系统端到端验证：`--anim-probe` 断言片段真的被播放 | done | — | anim-probe-t79 | a41db5c |
| T8 | 多靶位 + 特效挂点（人物 / 特效测试可用） | done | — | greybox-t3-targets | 993a9fa |
| T80 | 动画系统文档 + 人验 + 发布 | done | — | anim-verify-t80 | 5d307b7 |
| T81 | 伤害飘字样式映射（纯逻辑） | done | — | damage-number-t81 | 35ba9a5 |
| T82 | 伤害飘字视图与弹性动画 + `--damage-number-probe` | done | — | damage-number-t82 | 099bc01 |
| T83 | 伤害飘字文档 | done | — | 依赖 T81, T82 · damage-number-t83 | 673c053 |
| T84 | 伤害飘字人验 + 发布 | done | — | board-t84-review / Claude | c46804c |
| T85 | 动画过渡：状态切换交叉淡入（可配时长 + 探针断言） | done | — | anim-blend-t85 | 5d307b7 |
| T86 | （可选）连续移动混合：AnimationTree BlendSpace1D | todo | — | — | — |
| T87 | DungeonGame 正式场景接伤害飘字 | done | — | damage-number-dungeon-t87 | 02d1a77 |
| T88 | 灰盒只保留一个人物与一个假人 | done | — | greybox-dummy-t81 | — |
| T89 | 灰盒假人受击效果端到端 | done | — | greybox-dummy-knockback-t89 | — |
| T9 | 走查回归：`--walk` 恒 `walked=False moved=0.00m` | done | — | walk-regression | 930b406 |
| T90 | 灰盒改造文档 + 人验 + 发布 | done | — | greybox-dummy-t81 / Claude | 3fc805e |
| T91 | 灰盒/训练房去掉正交相机下的「天空盒伪地平线」 | done | — | sky-horizon-t91 | eebbcdc |
| T92 | 发布 + 人验：灰盒不再出现地平线 | done | — |  | eebbcdc |
| T93 | 伤害飘字重做：池化 + 可读性/手感（用户判「看不清」） | done | — | damage-number-polish-t91 | 50f64b1 |
| T94 | 训练假人吃到每一发子弹（血量 + 受击无敌帧） | done | — | dummy-dps-crit-t94 | de7833f |
| T95 | 暴击图标换成 LoL 风格红橙爆裂星芒 | done | — | dummy-dps-crit-t94 | de7833f |
| T96 | 文档 + 发布：假人受击与暴击图标 | done | — | dummy-dps-crit-t94 / Claude | a0b3b88 |
| T97 | 击退公式核心：武器击退 × 抗性 × 伤害 × 暴击（纯函数 + 单测） | done | — | knockback-formula-t97 | be52723 |
| T98 | 击退接入受击系统（动量叠加 + 每次命中只推一次）+ 假人可击退 | done | — | knockback-direction-t98 | d78a59b |
| T99 | 击退联动文档 + 人验 + 发布 | done | — | knockback-doc-t99 | 88276dc |

统计：todo 13 / doing 0 / review 2 / done 227
分类：T todo 13

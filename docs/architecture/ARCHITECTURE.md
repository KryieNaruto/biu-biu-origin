# BiuBiuOrigin 架构大纲

> 状态: v207  最后更新: 2026-12-18（**运行前模型资产门禁（T265，会话 hero-anim-model）**：把 T264 的「模型缺失只静默回退三棱柱」变成启动前明确失败。① 新增 `tools/check_runtime_assets.py`（纯 stdlib）：读 `data/generated/combat.json` 的 `ArtPacks.Id/ModelPath` 与 `characters.json` 的 `Actors.VisualPack`，`ModelPath` 为空/null 跳过（`vp_none` 语义）；`res://` 映射到仓库根后文件不存在时，**被角色引用 = ERROR（exit 1）**，**未被角色引用（武器/子弹等，箭头回落属既定设计）= WARNING（仍 exit 0）**；生成物缺失/JSON 损坏 = 环境错误（exit 2，提示先跑 `gen_content_json.py`）；`--self-test` 用临时夹具验证四组退出码。② `tools/run_game.sh` 在启动 Godot 前自动调用门禁，不过则打印「已中止启动，请先补齐模型资产」并退出；新增 `--skip-asset-check` 逃生口且不透传给 Godot。③ `tools/art/README_STANDIN_HERO.md` 补门禁说明。详见 §54.7.1）
> 上一版: v206  最后更新: 2026-12-18（**模型资产缺失的静默回退 + CC0 替身模型（T264，会话 hero-anim-model）**：根因是 `assets/` 整目录被 `.gitignore` 忽略、`素材/` 又不随仓库分发，干净检出没有 `assets/models/hero_humanoid.glb`；数据表与绑定链全对，`ResourceLoader` 加载失败后运行期**静默回退三棱柱**、无任何报错，于是“测试人物没模型”看起来像逻辑 bug。① `.gitignore` 把 `assets/` 改为「放行目录 + 只放行 `assets/models/hero_humanoid.glb`」的例外模式，把 CC0 替身模型（Quaternius Cube Guy，1.8m / 32 骨 / 18 段动画，sha256 `786f7b41…ae79d7e`）入库；② 新增 `tools/art/fbx_to_glb.mjs`（three@0.160.1 headless FBX→GLB）与 `tools/art/README_STANDIN_HERO.md`（来源/命令/缩放 0.0067/SHA/片段清单）；③ `lit_test_hero`/`vp_dummy` 的 `AnimClips` 由 `attack=Idle_Atta` 改为 `attack=Idle_Attack`（`AnimationClipMap` 不做前缀匹配，旧值解析为 null）；④ `VisualPackModelWiringTests` 新增生成物与 glb 二进制头断言。原版素材恢复后 `normalize_models.py` 会覆盖同名文件。未改玩法数值）
> 上一版: v205  最后更新: 2026-12-14（**run_game.sh 高负载提示 + 帧率复测（T263 续）**：游戏本体 `--disable-vsync` 实测 **373–716fps（1.4–2.7ms/帧）**，非 CPU/GPU 瓶颈；用户所报 **30–40fps** 系**别的项目**重活（安卓模拟器 `qemu ... swiftshader_indirect` ≈1173%≈12 核 + `llvm-obfuscator`/`sha256sum`/`python3` 混淆流水线 + 一个卡死的 `import`(ImageMagick)）叠加 C++ 编译的 26 个 `cc1plus` 把 load 冲到 **≈50**、再被 60Hz vsync 量化所致；负载降至 **≈11** 后 vsync-on 灰盒实测 **50–60fps**（去首帧 87.5% ≥55fps）达标。`tools/run_game.sh` 启动时按 `/proc/loadavg > 核数×0.7` 向 stderr 打印**非阻断**提示，避免再次误判。**未改任何游戏数值/逻辑**；`dotnet test` 见同批门禁）
> 上一版: v204  最后更新: 2026-12-13（**独立运行脚本 + 编辑器 F5 与独立运行帧率对照（T263）**：新增 `tools/run_game.sh`；复核确认初版「编辑器开销」判断错误——游戏本体 `--disable-vsync` 达 240–430fps，真正根因是整机 load≈50 的外部重活 + 60Hz vsync 量化。详见 §11 变更日志 v204）
> 上一版: v200  最后更新: 2026-12-11（**环境说明迁移到 Ubuntu 24.04（去掉 Windows/WSL 假设）**：当前开发机为 Ubuntu 24.04，`dotnet` / Godot / clang / ccache / pwsh 未安装（迁移待补齐），cmake/ninja 由 pipx 提供（cmake 4.5.1 / ninja 1.13.2）；AGENTS §1/§5/§6/§7、rules/02/07/08、ARCHITECTURE §0/§1.1/§7/§16/§18/§19/§24/§31/§58、ECS §10、skills 与 tools README/脚本头注释已改为 Ubuntu 事实；`nuget.config` 离线源的 Windows 路径标为迁移阻塞；代码逻辑、第三方与历史记录未改）
> 上一版: v199  最后更新: 2026-12-08（**3D 场景格边长倍率 0.3（T261）**：用户「场景太大了，每个 2D 方格代表的 3D 面积大过头了，设置一个倍率。初始 0.3」——`config/tile_catalog.json` 的 `metersPerCell` 6.0 → 1.8（= 6.0 × 0.3），2D 模拟场景兜底常量 `DungeonOptions.TileSizeMetersDefault` 同步 1.8f；`cellPerHuman = 1.8 / 1.8 = 1.0`（一格≈一个人高），`TileScaleBands.MinReasonable` 2.0 → 1.0 以匹配用户选定值；真表解析 0 告警、build 0/0、test 全绿、守卫 errors=0）
> 上一版: v198  最后更新: 2026-12-08（**Sim2D 群潮池接回训练假人（T260）**：用户报「Sim2D 模拟游戏难度没有怪物数据」。根因是 T171 把 `config/horde.json` 的 `monsters` 清空为 `[]`，探针同步改成断言 0 怪。修复：怪物池接回 `test_dummy`（weight 1）；`--horde-probe` 改按 `min(∫生成速率, maxAlive) ±1` 核对存活/累计生成。实测 t=0/180/360/540/600 → monsters=0/34/63/90/99、markers=alive+1，全 ok=True；build 0/0、test 633/633、守卫 errors=0）
> 上一版: v197  最后更新: 2026-12-06（**弹射不回头：子弹命中历史（T259）**：用户报「弹到下一个敌人后居然弹回上一个」。根因是只记 `LastHitTarget`，A→B 后 A 的 `BounceHits` 仍为 0（只是被直接命中），于是再次成为首选。`ProjectileMotion` 新增 `HitHistory`（`[InlineArray(8)]`，非托管定长、零分配），`ProjectileHitHistory` 为唯一读写入口；命中去重与弹射选敌都按历史排除已打过的目标。新增 A→B→C 不回头与「离开后压回旧目标不重复命中」两条回归。test **633/633**、build 0 errors、守卫 errors=0）
> 上一版: v196  最后更新: 2026-12-06（**预设网页一键同步远端（T258）**：预设编辑器新增「同步远端」按钮与 `POST /api/publish`——先保存未落盘修改，再只提交 `data/excel/*.xlsx` 与三个 config，随后跑 `tools/publish_and_build.sh`（push → Windows pull → 同步生成物 → build）；含 dryRun 与 `publish=ok` 自检）
> 上一版: v195  最后更新: 2026-12-06（**删除无运行期读取方的 Skill/Projectile DisplayKey（T254）**：`characters.xlsx/Skills.DisplayKey` 与 `combat.xlsx/Projectiles.DisplayKey` 无任何运行期读取方，两列删除；characters/combat schema 13→14；`WeaponContract.DisplayKey` 与 `Actors.DisplayKey/DisplayName` 保留；build 0/0、validator 1157 项、编辑器 selftest 全 ok、test **631/631**、守卫 errors=0）
> 上一版: v194  最后更新: 2026-12-06（**数据/配置/文档残留收口（T253）**：删除 `Affixes` 的 `Trigger/ConditionTags/CooldownSeconds/MaxTriggers/Priority` 五列并升 progression schema 4→5；校验器 `ActorKind` 收紧到 Player/Monster/Elite、`TeamId` 补 `Destructible`；`preset_display` 删除失效枚举（ActorKind Boss/Summon/Destructible、AffixAction 四个已迁走的动作）；`architecture-rules.json` 删除已不存在的 `tools/asset_viewer/**`；修正 `ECS.md`/`rules/04`/`rules/05`/`native` 的失效路径与生成物描述；build 0/0、validator 通过、编辑器 selftest 通过、守卫 errors=0）
> 上一版: v193  最后更新: 2026-12-06（**清理写只读组件与字段（T252）**：删除 `StatLayerSlots`（只写不读）、`RoomMember` 与整条孤立的房间内容生成链（`DefaultRoomContentSpawner`/`RoomContentDispatcher`/`RoomBuildContext`）、`SkillState.RequestedHold`、`IncomingDamage.LastDamageAmount`、`SpawnTrace.Reason/SpawnStep`、`ContentSlot.ObjectSlot`，以及 `VisualPackSpec`/`CharacterVisualPack` 上重复的命中/销毁特效与染色载体（运行期只读 `ArtPackContract`）；build 0/0、test **631/631**、守卫 errors=0）
> 上一版: v192  最后更新: 2026-12-06（**删除仅测试使用的重复实现（T251）**：`HostSkillContext`（生产 0 引用，已被 `SessionSkillContext` 取代）与 `TileLayoutBuilder`/`TileLayout`/`TilePlacement`（生产 0 引用，旧 3D 铺砖决策层）连同 `tests/Rooms/TileLayoutTests.cs` 一并删除；build 0/0、test 全绿、守卫 errors=0）
> 上一版: v191  最后更新: 2026-12-06（**稳态零分配用例：warm-up 覆盖子弹寿命（T257）**：用户把弹速调到 10 后 `FireAndHitChain_SteadyStateAllocatesNothing` 报 50960 字节。逐帧探针确认只有测量第 10 帧非零、目标池查询 64 次分配 0 字节——是一次性 chunk 扩容而非每帧泄漏；根因是 warm-up 固定 64 帧短于子弹寿命（射程/弹速=2.4s）。改为 `PrimeFrames=256` 后恢复 0 分配。test **649/649**、守卫 errors=0）
> 上一版: v190  最后更新: 2026-12-06（**删除行为词条槽与事件触发链（T250）**：`AffixLinks` 表已在 T196 删除，但其运行期槽位（`WeaponContract/ProjectileContract.AffixSlot0..3/AffixCount`）与 `AffixTriggerSystem`/`ProjectileExpireBuffer` 一直空转——本轮整条删除，同时下线 `AffixTrigger`/`AffixOwnerKind`、条件位集与 `ProjectileMotionSystem` 的寿终派生；保留 `AffixContract`/`AffixActionExecutor` 供技能施放词条，`ModifyStat` 折叠不动。build 0/0、test **639/639**、守卫 errors=0）
> 上一版: v189  最后更新: 2026-12-06（**弹射选敌目标池（T255）**：弹射选敌从「每次命中扫全员」改成**空间索引 + 目标统计**。① 新增组件 `TargetCombatStats`（被伤害次数 / 被弹射次数 / 离人物距离），与 `IncomingDamage` 同属 `Capability.IncomingDamage` 能力行，装配期一次成型；② 新增 `TargetPool`（4m 均匀网格，XZ 平面，每固定步 O(n) 重建、查询只扫接触点覆盖格）与 `TargetPoolSystem`（FixedUpdate，命中检测之前）；③ 弹射判据改为「**弹射次数最少 → 离开火者最近 → 槽位号小**」，候选仍限制在接触点→武器射程内，跳过刚命中与尸体；④ `DamageResolutionSystem` 写 `DamageHits`、`HitDetectionSystem` 写 `BounceHits`；⑤ 新增 8 例测试，含「1 万目标单次查询考察候选数 <1000」的确定性性能护栏。build 0 errors、test **649/649**、守卫 errors=0）
> 上一版: v188  最后更新: 2026-12-06（**删除不可达的旧 3D 地牢构建器集群（T249）**：`DungeonDebugScene` 无任何 `.tscn` 挂载（主场景是 `DungeonGame.tscn`），整条 3D 白盒构建链——`DungeonSceneBuilder`/`BoardGeometry`/`BoardFraming`/`DungeonCellSet`/`DungeonTilePieces`/`DungeonTileView`/`DungeonRoomView`/`DungeonLayoutProvider`/`DungeonGeometry`/`DungeonRoomSpecResource`/`DungeonDecorCatalog`/`DebugCameraSelfCheck`——连同 `config/decor_catalog.json` 与 `tools/decor_catalog/**` 一并删除；`DungeonOptions` 收缩为仅保留 `TileSizeMetersDefault`；build 0/0、test 全绿、守卫 errors=0）
> 上一版: v187  最后更新: 2026-12-06（**死代码清理第一批（T248）**：删除数据大清洗后残留的零引用文件与死符号——`ObjectPool`/`IPoolable`、`ContentRegistry`、`Delegates.cs`、`DungeonMapRegenTimer`、`VisualSlot` 枚举、`Rigid`、`EntityEquality`、`RoomCandidate`、`ContentIndex` 技能注册表与 7 个无调用查找方法、`AffixContract.Id/DefHash`、各扩展类的未用成员与 ECS 诊断 API；build 0/0、test **641/641**、守卫 errors=0）
> 上一版: v186  最后更新: 2026-12-04（**子弹投送参数（T244–T246）**：子弹类武器新增「弹道数量 / 散射角度 / 散射颗数 / 穿透次数 / 弹射次数」。数据 `Weapons` schema 13（与 T241 的 `BasePackage` 同版）；编辑器 `DELIVERY_MODULES` 注册表按投送方式渲染专属参数段；运行期 `ProjectileDeliveryParams` + `BulletSpread` 实现多发/扇面（独立随机子流），`ProjectileMotion` 配额与改向请求由命中系统写、推进系统消费；validator `OK: 1070`、编辑器 selftest 全 ok、build 0/0、test **639/639**、守卫 errors=0）
> 上一版: v185  最后更新: 2026-12-04（**武器包含人物属性（T241/T242）**：按用户 2026-12-02 化繁为简清单第 3 条补漏——「武器包含名字/类型/稀有度/**人物包含的属性**/伤害/射程/弹速/攻速及倍率/被动/词条/子弹」。① `combat.xlsx/Weapons` 新增 `BasePackage` → `characters.xlsx/StatPacks.PackId`，新增 `rifle_202_stats`（Growth 差量，16 项全 0）。② 编辑器武器页新增「基础数值」段，与人物页是**同一套 StatId 组件**（`entity_selftest` 断言标签序列一致）。③ 运行期 `WeaponContract.StatPackageId` + `WeaponStatEntries`：出生/换枪时把武器属性包作**增量叠加**进持有者数值视图，卸下即消失（人物 + 词条 + 武器三层叠加）。validator **1187**、编辑器 selftest 全 ok、build 0/0、test **634/634**）
> 上一版: v183  最后更新: 2026-12-04（**相机包归属（T240）**：补齐 T237 的同类问题——`Actors.CameraPack` 原先 `first_hero` 与 `test_dummy` 共用 `follow_std`，改勇者相机会连带改假人。① `characters.xlsx/CameraPacks` 新增 `follow_dummy`（同参数），`test_dummy` 改指它；`CharacterContentSet` 内置镜像同步。② `validate_content_xlsx.py` 的归属检查泛化为 `check_component_ownership`，覆盖 `VisualPack`/`CameraPack`/`Weapons.ArtPack`/`Projectiles.ArtPack`/`Effects.ArtPack`（`vp_none` 白名单）。③ 编辑器外键下拉过滤与 `entity_selftest` 覆盖相机包。validator `OK: 1055`、编辑器 selftest 全 ok、build 0/0、test **632/632**）
> 上一版: v182  最后更新: 2026-12-04（**震屏手感重做：trauma 模型 + 平滑噪声扰动 + 降频（T232）**：每次命中累积 0..1 的 trauma 并每秒衰减 4.0，幅度 = maxAmp × trauma²（上限 0.15m 与伤害脱钩）；三层不成整数比正弦噪声 + 每次触发随机相位/±25% 幅度抖动 + 40ms 节流，基频 8.5Hz；连续开火收敛到低幅余震而不是逐发满震；参数仍走 `config/system_presets.json`（10 项）与预设编辑器；build 0/0、test **632/632**、守卫 errors=0；探针 shakeTriggers=11 shakePeak=0.108 shakeCap=0.150 ok=True）
> 上一版: v181  最后更新: 2026-12-04（**同源收口：外观包归属 + 数值两源叠加（T237/T238）**：① **一个外观包只能属于一个实体**——`validate_content_xlsx.py` 新增 `check_artpack_ownership`（`vp_none` 白名单），编辑器外键下拉隐藏其他实体占用的包，`entity_selftest` 断言下拉不含他人包；② **数值两源叠加**——同一 affix 跨人物/装备/遗物来源不再按 id 去重（出生 `DamageMul=1.4` 不会在打开装备面板后回退 `1.2`）；`HpMax` 词条/装备变化回写 `Health.Max`（当前值按增量平移）；走路/冲刺/HUD 共用 `MoveSpeedComposition`（基础 × `StatScale.SpeedMul` × `MoveSpeedMul`）；`GetLayerValue(Growth)` 返回真实差量。**验证**：validator `OK: 1044`、编辑器 selftest 全 ok、build 0/0、test **630/630**）
> 上一版: v179  最后更新: 2026-12-04（**预设编辑器组件化（T236）**：新增 `tools/preset_editor/components.py` 作为组件字段结构的唯一声明点（外观 → `ArtPacks` 六列、相机 → `CameraPacks` 四列）；人物/怪物/武器/子弹页改用同一个 `_component_section` 按注册表渲染，字段名/顺序/中文标签/控件类型四族一致；删除 `sharedBy` 共享行徽章与「改动同时生效」提示，`entity_selftest` 改为「四族外观签名一致 + 同一外观数据行不得被两个实体共享」两条断言。编辑器 selftest 全 ok（`entity=ok`，exit 0）；仅 Python/前端，无 C# 改动）
> 上一版: v178  最后更新: 2026-12-04（**系统预设 + 预设编辑器「系统预设」页（T229/T230）**：`config/system_presets.json` 成为屏幕震动参数真源（缺失/非法逐字段回退 `SystemPresetDefaults` + 警告），`CharacterSession` 构造时覆盖 `GameViewOptions`（优先级 系统预设 > .tres > 代码默认，四个场景统一）；默认震感下调（幅度 0.12→0.05m、上限 0.45→0.15m、时长 0.18→0.14s、频率 18→16Hz）；编辑器新增第八类页签「系统预设」，原子保存 + 范围校验 + 失败逐字节还原；build 0/0、test **621/621**、守卫 errors=0；探针 shakePeak 0.240→0.100，A/B 比值 2.00；编辑器 selftest `system=ok`）
> 上一版: v176  最后更新: 2026-12-04（**武器技能包真的覆盖人物槽（T226）**：`CharacterSession.ResolveWeaponLoadoutId` 的回退不再读恒为空的 `Variant.StartingWeaponId`，改走内容层唯一武器入口 `WeaponOfActor`；解析抽成无引擎纯函数 `SkillLoadoutResolution.WeaponLoadoutIdOf`；玩家**出生后重建一次**技能包。症状：`first_hero` 装备 `rifle_202`（`SkillLoadout=rifle_kit`，Signature→1502 换弹 1.5s）却一直按到人物包的 1309 空大招（12s）。test **614/614**）
> 上一版: v175  最后更新: 2026-12-04（**通用震屏 + 幸运一击（T222–T224）**：`DamageApplied.IsLucky` 与 `LuckyStrikeRules`（Luck 百分数 → 概率，LuckMul 加伤档位，开火掷骰随快照飞）；通用震屏按伤害 sqrt 归一化 + 暴击叠乘 + `MaxAmplitudeMeters` 绝对上限，params 在 `GameViewOptions`「屏幕震动」；幸运一击全屏闪屏 `ScreenFlashLayer` + 飘字幸运样式；build 0/0、test **611/611**、守卫 errors=0，探针 `luckyStyle=True luckyFlashes=1 flashPeak=0.350 shakeTriggers=11 ok=True`）
> 上一版: v173  最后更新: 2026-12-03（**动作归技能、词条只收数值（T221）**：`characters.xlsx/Skills` 新增 `Action` 枚举列（`None/WeaponAttack/Dash/SwapWeapon/Reload`），`AffixAction` 删除这四个成员；`AffixSkill` 执行「动作 → 词条 → 视觉」，换弹改为 `ReloadSkill`；新增 `StatId.MagazineSizeAdd`（+1070 追加区）与 `WeaponMagazine.Capacity`，删除缓存的 `WeaponState.AmmoMax`，容量改为「武器行 + 弹匣词条」现算；validator 1040、build 0/0、test **594/594**、守卫 errors=0）
> 上一版: v172  最后更新: 2026-12-03（**实体页外观字段统一（T220）**：人物/怪物/武器/子弹的实体页共用 `entity._art_pack_fields`，把引用的 `combat/ArtPacks` 行**展开成完整外观字段**（模型路径 / 缩放 / 动画片段映射 / 击中特效 / 销毁·死亡特效 / 备注）；外键控件保留用于切换外观包。`entity_selftest` 新增漂移断言：引用非空外观包却没有 `外观 · ` 展开字段即判红。共享行的徽章从「被 N 个实体引用」改为具名「同源：…」。编辑器 selftest 全 ok、validator 1031；C# 未改，沿用 build 0/0、test 593/593）
> 上一版: v171  最后更新: 2026-12-03（**外观选择与表现修复（T218/T219）**：① 预设编辑器的 `ArtPacks.ModelPath` 改为**素材下拉**，候选 = 磁盘上的运行期模型 `assets/models/*.glb`；选项与当前值用浏览器端 three.js 实时渲染缩略图（`static/thumbs.js` + 离线 vendor `static/vendor/`），模型经新增 `GET /assets/...` 回传，越界/非白名单后缀一律 404。② 新增 `ActorBodyShape.None`——**无模型的特效不再回落三角棱柱占位**，`vp_none` 真正隐形（特效注册传 `None`，角色/子弹/敌人仍走箭头回退）。③ `vp_dummy` 补上与 `lit_test_hero` 相同的 `AnimClips` 映射（`CharacterContentSet` 兜底同步），假人的 idle/walk/hurt/dead 动画可解析。validator 1031、build 0/0、test 593/593、守卫 errors=0）
> 上一版: v170  最后更新: 2026-12-03（**技能 = 词条 + 视觉（T208）**：`characters.xlsx` 新增 `Skills` 表（`Id/DisplayKey/Affixes/Vfx/Note`，schema 12），`SkillLoads` 收缩为 `LoadoutId/Slot/SkillId/CooldownSeconds`；`Weapons` 新增 `SkillLoadout`/`MagazineSize`；新增 `AffixAction.Reload/WeaponAttack/Dash/SwapWeapon` 与 `AffixTrigger.OnCast`、`AffixOwnerKind.Skill`；运行期只剩 `AffixSkill`（按词条施放 + Vfx），`Kind`/`NullSkill`/`skillKinds` 全部下线；装配期武器技能包按槽覆盖人物技能包，装备变更后重建。validator 1029、build 0/0、test **593/593**、守卫 errors=0）
> 上一版: v169  最后更新: 2026-12-03（**旧组件/旧状态清除（T212 收尾）**：删除 `MuzzleLaunch` 组件与能力位、`WeaponStats` DTO（武器存在性改最小 `TryGetWeaponContractSlot` 查询）、弹药/蓄力/相位余量、`PierceLeft/PierceSpent`、`HitStop/Shake` 反馈链、`Mana` 组件、`TintHex` 读口；`ActorKind` 删除 Boss/Summon/Destructible，`ControlScheme.None`、`Capability.Forgeable` 下线；validator 934、build 0/0、test 592/592、守卫 errors=0）
> 上一版: v168  最后更新: 2026-12-03（**T210/T211 死系统收尾（T214）**：① 删除顿帧/震屏整条管线（事件/组件字段、`CombatFeedbackState`、相机 `SetShakeOffset`、冻结插值与灰盒探针），保留闪白与击退；② 删除法力链（`Mana` 组件、`ManaRegenSystem`、`SpawnInit.Mana`、HUD Mana/Stamina 颜色）；③ 删除零引用孤儿 `CastRequest.cs` / `CoreText.cs` / `DamageType.IsElemental`；④ 把 `StatId.MoveSpeedMul` 与 `StatId.Damage` 接进运行期（移速乘法 / 武器平坦攻击力）。build 0/0、test **606/606**、守卫 errors=0）
> 上一版: v167  最后更新: 2026-12-03（**本轮字段清洗续篇（T213）**：① `WeaponState.Phase` 每帧归 `Idle`——`Active` 是**当帧**标记而非持久态，修掉单发武器只打一发就永久卡 Active、无法再开火；② **击退后半段合并为一条链**：`HitRecord.Knockback` 由攻方写（近战读 `StatId.KnockbackPower`、派生子弹沿用武器击退），`DamageResolutionSystem` 用 `KnockbackFormula.Impulse` 统一换算成 `IncomingDamage.LastKnockbackImpulse`，消费方不再各算一套；③ 删除白模染色 `VisualPackSpec.TintHex`；`ArtPackContract` 去掉 `ModelPath/Scale/AnimClips`（美术资源唯一来源 = `ArtPacks` 表）；④ 删除 `ProjectileMotion.PierceLeft/PierceSpent` 残留穿透状态。build 0/0、test **612/612**、守卫 errors=0）
> 上一版: v166  最后更新: 2026-12-03（**本轮字段清洗收尾（T212）**：`Weapons` 补回 `DisplayKey`（名字）与 `FireRateMul`（攻速倍率），`Projectiles` 补 `DisplayKey`；`Weapons.Rarity` 接入武器摘要，`Weapons.Affixes` 折进玩家属性表；清理 44 个已删 StatId、编辑器/图鉴旧字段；validator 934、build 0/0、test **613/613**、守卫 errors=0）
> 上一版: v165  最后更新: 2026-12-03（**人物数值面收口（T210）**：`StatId` 58→15（`HpMax/Armor/ArmorK/Damage/DamageMul/DamageBonusMul/MoveSpeed/MoveSpeedMul/Luck/LuckMul/CritChance/CritMultiplier/KnockbackResist/KnockbackPower/HurtInvulnTime`）；**清单外一律删功能**而不是置零——法力/耐力/力量·敏捷/`ArmorFlat`/`Weapon*`/`Projectile*`/AI 参数/移动手感/冲刺参数/三抗/`CorpseDelay`/`HitFlashDuration` 全部下线；`SkillLoads.ManaCost` 删除；剩余时序按常量冻结（尸体回收 1.5s）；默认伤害修正链只剩 暴击快照(100) → 护甲(300)。测试侧清单/数值包/伤害链/冲刺用例同步，并新增「每包恰好 15 行」「法力不再存在」「三抗不参与伤害」三类可失败断言）
> 上一版: v164  最后更新: 2026-12-03（**美术接入闭环（T207）**：怪物/精英按自身 `ArtPack` 注册模型/缩放/染色/动画；特效键 = `EffectBase + 契约槽位` 并按 `Effects.ArtPack` 注册样式；`TintHex` 进入 `VisualPackSpec`（仅白模）；命中特效统一由攻方 `ImpactEventSystem` 播放；空模型武器注册箭头回退；build 0/0、test **659/659**、守卫 errors=0）
> 上一版: v163  最后更新: 2026-12-03（**伤害结算正确性（T206）**：`DamageResolutionSystem` 增加按步消费游标，掉帧跑多固定步时同一批命中只结算一次；派生子弹与首发共用武器基础值 + `StatScale` + 角色 `DamageMul` + 暴击快照；build 0/0、test **659/659**、守卫 errors=0）
> 上一版: v162  最后更新: 2026-12-03（**死代码清除（T205）**：删除 7 个一次性数据脚本与 `EcsObjectFactory/IObjectFactory`；下线 `ICommandSink.SpawnProjectile`、`WeaponState.TeamLayer`、`CastRequest.RecipeTagIndex`、`RefDomain.Weapons`、`AffixAction.SpawnActor`；`WeaponFireRules` 默认分支改为抛异常；`ObjectArchetype.cs` 更名 `ContentRef.cs`；build 0/0、test **658/658**、守卫 errors=0）
> 上一版: v161  最后更新: 2026-12-03（**角色域收口（T209）**：`characters.xlsx` 删除 `InputPacks` 整表与 `CharacterInputPack`；删除 `Actors.EquipmentPackage/VisualSlot/InputPack`、`SkillLoads.ProjectileId`、`CameraPacks.Height/FovDegrees`；`characters` schema 9→10；校验器 2015 项、build 0/0、test **658/658**、守卫 errors=0）
> 上一版: v160  最后更新: 2026-12-03（**成长域收口（T204）**：`combat.xlsx/Tags` 整表删除；`progression.xlsx/Options.Type` 与 `Rarity` 改为 `OptionType`/`Rarity` 枚举；`Affixes.Tags` 收敛为 `AmplifiesDamage` bool（原 `tag.affix_damage` 语义显式化）；删除 `ContentRules/TagFamily` 与 `Affixes/Options.DisplayKey`；校验器 2032 项、build 0/0、test **658/658**、守卫 errors=0）
> 上一版: v159  最后更新: 2026-12-03（**战斗字段收口（T203）**：武器行成为伤害/弹速/穿透/判定半径唯一真源；`Projectiles` 只留 `Id/ArtPack/Motion/Lifetime/Note`；删除 `Weapons.Aim/DisplayKey/TeamLayer/InheritWeaponStats/ChainDepthLimit/ChainShrink`、三表 `DisplayKey`、`Projectiles.Speed/Radius/Damage/Pierce`；`WeaponAimKind` 整枚举、`WeaponTrigger.Burst`、`WeaponDelivery` 五个未实现成员下线；词条派生子弹改从源武器 `WeaponState.ContractSlot` 取同一套数值。validator 2845 项、build 0/0、test **671/671**、守卫 errors=0）
> 上一版: v158  最后更新: 2026-12-03（**预设编辑器字段同步（T202）**：`config/preset_display.json` 补齐校验器 `ENUMS` 全部成员中文（`OptionType`/`ModifyStat`/`Passive`/`TagCategory`/`TagTier`）与在用 12 个 `StatId`，删除失效枚举族 `AffixOwnerKind`；`display.selftest` 新增「校验器有、显示配置无」漂移断言（含在用 StatId）；删除武器/子弹页恒空的「词条」分区；README/PRESET_EDITOR 的 Sheet 数与已删表引用同步为 15 张 / 无 Objects。编辑器 selftest 全 ok）
> 上一版: v157  最后更新: 2026-12-03（**删除 Objects 与能力位推导（T197，承接 T148）**：`combat.xlsx/Objects` 整表删除；`Weapons/Projectiles/Effects` 各自带 `DisplayKey`/`ArtPack`；`Weapons.ProjectileRef` 改指 `Projectiles.Id`；删除 `ObjectArchetype`/`ObjectCapability`/`CapabilityBinder`/`ObjectTagGrid`/`ContentWorld` 与 ContentIndex 的 object 索引；`Capability/CapabilitySets/Assembler` 与 Tags 表保留。validator/build/test/编辑器 selftest/守卫全绿）
> 上一版: v156  最后更新: 2026-12-03（**可选奖励合并为 Options + 删除 AffixLinks（T196）**：`Relics`+`LevelUps`+`Equipments` → `progression.xlsx/Options`（Type 用新 `OptionType` 标签轴、Rarity 复用 Rarity 轴；Weight/GrantWeaponId/Affixes 条件必填）；`AffixLinks` 表删除，运行期三字典改由 `Options` 按 Type 分派，`TryGet*` API 不变；装备面板显示 Rarity。validator/build/test/编辑器 selftest/守卫全绿）
> 上一版: v155  最后更新: 2026-12-03（**角色表合并为 Actors + 数值包按域必填（T195）**：`Characters`+`Assemblies`+`VariantAssembly` 合并为 `characters.xlsx/Actors`（每个可生成角色一行，`Group` 隐式装配、`Modules` 为装配∪变体并集）；运行期 `FillActors` 一行同时注册定义/装配/变体，`Assemblies` API 不变；StatPacks 固定面由「58 项全集」改为校验器内 `(Layer, Kind)` 的域必填集。validator/build/test/守卫全绿）
> 上一版: v154  最后更新: 2026-12-03（**ArtPacks 四字段与特效唯一来源（T198）**：`ArtPacks` 新增 `HitVisual`/`DeathVisual`（→ `Effects.Id`）；删除 `Weapons.EffectRef/ImpactEffect`，命中特效唯一来源 = 发射方 ArtPack（有弹体看子弹包、近战/即时看武器包）；子弹销毁走自身 DeathVisual；人物/怪物受击/死亡由 `ActorFxDirector` 订阅事件按自身 ArtPack 播放。`ArtPackContract` 进入 `ContentIndex`，`ViewAppearance` 增加 `ArtPackSlot`。validator/build/test/守卫全绿）
> 上一版: v153  最后更新: 2026-12-03（**子弹表收缩（T194）**：`Projectiles` 只保留 `Id/ObjectId/Motion/Speed/Radius/Lifetime/Damage/Pierce/Note`；删除 HitPolicy/OnExpire/Bounce/Gravity/HomingTurn/OnHit*/OnExpire*/MaxChainDepth 及 T200 新增的 BounceRadius/AreaRadius/AreaDamageScale 共 13 列；T200/T201 的命中策略、范围伤害、弹射目标锁整体回退；`Weapons.Bounce` 死列一并删除。validator/build/test/守卫全绿）
> 上一版: v152  最后更新: 2026-12-03（**弹道目标锁：阵亡重选与移动目标提前量（T201）**：`ProjectileMotion` 新增 `Team` / `LockedTarget` / `BounceCommitted`；`ProjectileTargeting` 成为目标有效性唯一判据（活/未死/有受击/非无敌/敌对）并提供 Velocity 提前量；Bounce 首中后锁定跟踪，目标阵亡/失效时在 `BounceRadius` 内重选、无备选沿原方向继续；Homing 复用同一套锁并修掉追尸体/友军。新增 10 例测试。build 0/0、test **717/717**、守卫 errors=0）
> 上一版: v151  最后更新: 2026-12-03（**武器单一真源（T193）**：删除 `characters.xlsx/Weapons`，`combat.xlsx/Weapons` 成为唯一真源；`PelletsPerShot`/`ArtPack` 迁入 combat；三处引用直接写 combat 武器 id；`CombatWeaponId` 两级查找与 `CharacterWeaponSpec` 删除；射速统一 `FireInterval=0.14`）
> 上一版: v150  最后更新: 2026-12-03（**弹道命中策略运行期结算（T200）**：`ProjectileHitPolicy` 八个成员首次全部有执行分支；`Bounce`/`BounceRadius`/`AreaRadius`/`AreaDamageScale` 接入数据与运行期；新增 `HitPolicy/AreaDamage.cs`（`AreaDamageBuffer` + `AreaDamageSystem`）；新增演示内容 `bullet_bounce` + `proj_bullet_bounce`。build 0/0、test **709/709**、校验 3022 项、守卫 errors=0）
> 上一版: v149  最后更新: 2026-12-03（**子弹出生首帧幽灵扫掠修复（T199）**：用户报「站在假人同一水平线上朝反方向射击仍消费了击中，黄色小球在人物面前一闪」。根因：`HitDetectionSystem` 与 `ProjectileMotionSystem` 之间没有定序，命中检测按注册顺序先执行；子弹出生后第一步 `ProjectileMotion.PreviousPosition` 仍是默认 `(0,0,0)`，命中检测把「世界原点 → 枪口」当成本帧扫掠线段，打中站在这条连线上的目标（Pierce=0 时当场置死，表现为子弹在枪口消失）。修法：① 命中检测加 `[UpdateAfter(typeof(ProjectileMotionSystem))]`，恢复「先推进、再判定」；② 三个铸造点（`FireProjectileSkill` / `ContentSpawner` / `SpawnDirectorSystem`）出生时显式写 `PreviousPosition = 出生点`。回归用例 `SpawnFrame_SweepStartsAtSpawnPoint_NotWorldOrigin`（修复前 hits=1 / 修复后 0）。build 0/0、test **699/699**、守卫 errors=0）
> 上一版: v148  最后更新: 2026-12-03（**外观包合并为单张 combat.ArtPacks（T192）**：characters.xlsx 的 `VisualPacks` 与 combat.xlsx 的 `VisualPacks` 合并为单张 `combat.xlsx/ArtPacks`（5 行），characters 侧删除；运行期外观包唯一入口统一到 `CharacterContentSet.CombatVisualPacks`，诊断文案改指 ArtPacks；validator 新增 `VariantAssembly.VisualPack → ArtPacks.Id` 跨工作簿外键；validator/build/test/守卫全绿）
> 上一版: v147  最后更新: 2026-12-02（**删除 combat 侧死表/死列（T191）**：删除 `combat.xlsx/StatPacks` 表与 `Objects.StatPacks` / `Objects.RenderId` 两列；characters 侧数值包体系不变。同步生成器、校验器注释、数据管线 README、策划手册与 `PRESET_EDITOR.md`；validator/build/test/守卫全绿）
> 上一版: v146  最后更新: 2026-12-02（**子弹穿透耗尽即销毁（T190）**：用户报「子弹只伤害第一个敌人，视觉上却穿过去」。两个独立根因：① 玩家开火只读 `Weapons.Pierce`（`rifle_202 = 0`），子弹行 `Projectiles.Pierce = 2` 在该路径不生效；② 配额耗尽后没有任何系统销毁子弹（`PierceSpent` 只有命中检测自己写/读），子弹继续飞到寿命/射程尽头。修法：`HitDetectionSystem` 在 `ConsumeHit` 之后若 `PierceSpent` 为真则 `DeathResolution.KillDeferred(..., DeathCause.Despawned, ...)`，由 `TransientReclaimSystem` 当帧回收并触发 §39.6 销毁特效；无限穿透（`PierceLeft == Infinite`）不受影响。口径按用户裁定：穿透以**武器行**为准。合并 T183 后复跑：build 0/0、test **699/699**、守卫 errors=0）
> 上一版: v145  最后更新: 2026-12-02（**增伤放大改为标签驱动，删除 StatId 白名单（T183）**：`AffixEntry` 新增 `AmplifiesDamage`（来源 = `Affixes.Tags` 是否含 `tag.affix_damage`，由 `AffixContent.AmplifiesDamage` 计算），随词条一路传进 `AffixStatView`；`Get` 按条目拆分「未打标增量」与「打标增量」，只放大打标部分，放大器自己不放大自己。`StatIdExtensions.IsDamageBonusStat` 整个删除——属性不再决定是否被放大，未打标的 `DamageMul` 词条保持纯加法。例：打标 0.2 + 放大 0.3 → 1.26；未打标 0.2 → 1.2。新增两条折叠用例（未打标不放大 / 同属性打标与未打标共存）与数据断言；build 0/0、test **698/698**、守卫 errors=0）
> 上一版: v144  最后更新: 2026-12-02（**词条标签：Affixes 加 Tags 列 + tag.affix_damage（T182）**：`progression.xlsx/Affixes` 新增 `Tags` 列（逗号分隔 TagId），三条 `ModifyStat` 词条都带 `tag.affix_damage`；`combat.xlsx/Tags` 新增该标签（TagIndex 62 / Logic / Ability 轴 / BitMask -1）并补 l10n「增伤」；`gen_*` 三个生成器同步，校验器新增「标签必须存在于 Tags 表」与「ModifyStat 必须至少一个标签」两条硬约束。运行期 `AffixContent.Tags` 装载，装备面板「被动技能」区显示标签；**现有 +30% 折叠判定不变**（仍按 StatId 白名单），标签作为后续流派聚合的数据契约。A/B：清空 `affix_belief.Tags` 后校验器当场 exit 1。build 0/0、test **696/696**、校验 3015 项、编辑器 selftest 全绿、守卫 errors=0）
> 上一版: v143  最后更新: 2026-12-02（**灰盒四假人 + 游戏内装备界面 + 编辑器保存后热更（T175–T178）**：① 灰盒改为 1 名玩家 + 4 个 `test_dummy` 正方形四角站位，半边长由场景导出参数 `DummyOffsetCells` 推导，自检 `actors=5/5 monsters=4/4`；② 新增 `ProgressionRunState` 与 `CharacterSession.TryEquip/Unequip/AddRelic/ChooseLevelUp`，装备/遗物/升级/被动共用「人物常驻 + 装备 + 遗物 + 升级」一套词条栈，整体替换后重算一次；装备/卸下沿 `WeaponState.HasPendingSwap` 落地（空手可覆盖出生武器）；③ 新增 `EquipmentPanel`（Tab 开关）：装备/遗物/升级选项/被动四分区，全部按 `progression` 内容表生成；④ 编辑器保存成功（校验+生成 exit 0）后原子写 `.reload-stamp`，游戏侧 `ContentReloadWatcher` 每 0.5s 轮询并 `ReloadCurrentScene`，改表保存即可看到效果。build 0/0、test **695/695**、守卫 errors=0）
> 上一版: v142  最后更新: 2026-12-02（**增伤放大词条（T180/T181）**：新增 `StatId.DamageBonusMul`（追加区 1068，基底 1.0）——它不直接加伤害，而是把**其它增伤类属性的词条增量**再乘一次，作用面唯一登记在 `StatIdExtensions.IsDamageBonusStat`（`DamageMul` / `CritChance` / `CritMultiplier`）。`AffixStatView.Get` 先累加增量、再按 `DamageBonusMul`（`1 + 词条增量`）放大，只放大增量不放大 Base；本视图没有放大词条时直接返回原值，旧行为逐字节不变。数据侧 `progression.xlsx` 新增 `affix_damage_amp`（+0.3），`characters.xlsx` 全部数值包补齐 `DamageBonusMul=1.0` 固定面。例：`DamageMul` 增量 0.2 → `1.0 + 0.2×1.3 = 1.26`）
> 上一版: v141  最后更新: 2026-12-02（**预设编辑器：选中行高亮（T174）**：网格点击任意单元格后整行高亮（`tr.row-selected`），左侧行号列加 2px 强调条；hover 提供轻提示；选中状态按 `file/sheet + 行号` 记住，保存/重渲染后保持；`td:not(.dirty)` 保证脏单元格黄底不被覆盖）
> 上一版: v140  最后更新: 2026-12-02（**训练假人成为怪物预设（T172）**：假人从 `TrainingRoomScene` 的代码临时注册改为数据行——`Characters` 新增 `test_dummy`（Kind=Monster / Enemy / Script / `dummy_base` / `dummy_kit`），独立 `dummy` 装配 + `test_dummy` 变体 + `vp_dummy` 外观；`dummy_base` 为 10 万血、0 无敌帧、不可击退、移速 0 的训练靶。编辑器「怪物」页出现「训练假人」；灰盒仍按定义 id 生成。build 0/0、test **677/677**、校验 2965 项、编辑器 selftest 全绿）
> 状态: v139  最后更新: 2026-12-02（**空怪物池不再崩溃（T173）**：`monsters: []` 收敛为显式合法值 = 本局不刷怪；`HordeRules.Validate` 不再拒绝空池，`HordeSpawner` 空池直接返回且不积压预算；`HordeSim2DScene` 改为**先建图 SetMap、再读群潮规则**，规则失败时地图仍可见并在 HUD 显示错误，`_Process` 在未初始化时不再空转；HUD 标注 `pool=EMPTY(不刷怪)`。新增 2 个空池回归用例；三个探针在空池下仍全 `ok=True`、120 帧无 ERROR；build 0/0、test 676/676、守卫 errors=0）
> 上一版: v138  最后更新: 2026-12-02（**最小可玩原型（T171）**：内容集砍到用户点名的四件事——`first_hero`（初代勇者）+ `ak47`（装备，`rifle_202` 契约）+ 普通子弹 `bullet_102` + `affix_belief`/`affix_belief_ii`/`relic_belief`/`levelup_belief_ii`。删除其余人物变体、测试怪物、其它武器/子弹/特效、事件词条与 `AffixLinks` 数据；灰盒收缩为「勇者 + 一个训练假人」；群潮场景/测试随怪物池一起移除。数据校验 2424 项、build 0/0、test **665/665**、编辑器 selftest 全绿）
> 状态: v137  最后更新: 2026-12-02（**难度曲线面板修正（T166）**：用户澄清「人能改的只有生成速率和难度倍率」——面板收敛为两条可编辑曲线 + 一条只读推导曲线（理论累计怪物总数 `∫spawnRate dt`，由 `HordeCumulative` 梯形积分，用于估总体难度）；`maxAlive` 不再由面板编辑，仍由 `config/horde.json` 决定。新增 4 个累计积分单测；三个探针回归全 `ok=True`、非探针 120 帧无 ERROR；build 0/0、test 824/824、守卫 errors=0）
> 上一版: v136  最后更新: 2026-12-02（**2D 群潮难度曲线面板（T166）**：右侧面板实时画三条时间曲线（生成速率 / 存活上限 / 难度倍率），第一张叠累计总数参考线；关键帧可拖点改值、双击加点、右键删点；「应用并重开」把三条曲线**只替换**回 `config/horde.json` 的 curves 数组（其余字节不动）并重载场景。曲线编辑形状抽成纯逻辑 `HordeCurveDraft`（校验完全复用 `PiecewiseCurve.Validate`），新增 5 个单测；三个探针回归全 `ok=True`、非探针 120 帧无 ERROR；build 0/0、test 820/820、守卫 errors=0）
> 上一版: v135  最后更新: 2026-12-02（**2D 群潮 ECS 数值碰撞（T165）**：碰撞不放 3D 物理，跑在 2D 数值阶段——`MapTileSpawnSystem` 把地图摊成格子实体，`TileCollisionSystem` 在 `MovementSystem` 之后按 `MapCells.IsWalkable` 回滚/滑墙，与 3D 主场景同一份系统；`--horde-collision-probe` 顶墙 20s 实测 `allWalkable=True blockedTotal=197`；`--horde-input-probe` / `--horde-probe` 回归全 `ok=True`；build 0/0、test 815/815、守卫 errors=0）
> 上一版: v134  最后更新: 2026-12-02（**2D 群潮玩家输入（T164）**：2D 场景接入 `PlayerInputIntentSource` + `ScreenMoveIntentSystem`，用一个固定 `CameraFrame` 实体（屏幕右=+X、屏幕上方=-Z）把 WASD 翻成世界方向；`--horde-input-probe` 用 `Input.ActionPress(W)` 推进 30 步，实测 delta=(0,-2.6)、`moved/dirOk/walkable=True`；`--horde-probe` 回归全 `ok=True`；build 0/0、test 829/829、守卫 errors=0）
> 上一版: v133  最后更新: 2026-12-02（**分层内容模型二阶段（T150/T152/T160/T162/T163）**：① 初代勇者 `first_hero` 独立数值/技能包 + `ak47` + 装备迁移（6 变体）；② 武器/子弹契约 `ValueSet`→`float`，Rules 语言彻底删除（`ValueContext`/`ValueRefParser`/`ForgeValueWorld`/`WeaponValues`）；③ 装备门控：玩家武器只来自 `StartingEquipment`，人物+装备词条加法叠加（`first_hero`+AK47 = 1.4）；④ 删除熔炉/配方/簇/位矩阵/自适应/权威/`StatLayer` 三个空层，净删约 1900 行。build 0/0、test **812/812**、守卫 errors=0）
> 上一版: v132  最后更新: 2026-12-02（**2D 群潮可见范围（T163）**：`HordeVisibility.IsInRange` 统一 2D 着色与 3D `HordeViewGateSystem` 的进屏口径（`距离 <= revealRadiusMeters`）；`DungeonMap2DView` 新增可见范围圈（半透明填充 + 描边），`MapMarker` 格坐标由 int 改连续 float（玩家移动不再按格跳变）；范围内怪 = 红点、范围外 = 橙点；`--horde-probe` 600s 实测 inRange=0/30/61/89/97、全部 `ok=True`；build 0/0、test 829/829、守卫 errors=0）
> 上一版: v131  最后更新: 2026-12-02（**统一词条模型（T153）**：`progression.xlsx/Affixes` 成为唯一词条表，`ActionKind` 区分 `ModifyStat+Passive`（被动属性增量 → `ProgressionContentTable` + `AffixFold`）与 `SpawnActor/SpawnProjectile/Heal/Knockback+OnHit/OnExpire`（行为动作 → `ContentBinder` + `AffixTriggerSystem`）；`AffixLinks` 一并迁入。`combat.xlsx` 删除两张旧表；校验器统一建表期规则（两类交叉引用均报中文错误）。同时并入 main 的 T152「契约 float」（Weapon/Projectile 构造函数与绑定改 `ParseFloatCell`，affix 槽位保留）；build 0/0、test 833/833、校验 10706 项、守卫 errors=0）
> 上一版: v130  最后更新: 2026-12-02（**T130 词条内核**：`combat.xlsx` 新增 `Affixes`/`AffixLinks`，一行 = 触发事件 + 条件标签 + 动作 + 参数；首批 OnHit/OnExpire × SpawnActor/SpawnProjectile/Heal/Knockback。运行期由 `ProjectileExpireBuffer` + `AffixTriggerSystem` + `AffixActionExecutor` 单一路径执行；legacy `OnExpire*` 列在绑定期编译成词条。`Capability.Bullet` 补 `HitVolume`。实测 811 测试、校验器 9880 项、build 0/0、守卫 errors=0）
> 状态: v129  最后更新: 2026-12-02（**群潮流程（T123–T127）**：`config/horde.json` 三条时间曲线（`spawnRatePerSecond` / `maxAlive` / `powerMul`）驱动玩家房间屏外环带生成；`StatScale` 把难度倍率接到 HP/伤害/移速；群潮出生只算数据、进屏补 `View`；2D `HordeSim2D.tscn --horde-probe` 600s 实测 alive=0/34/63/90/99、power=1.00/1.30/1.76/2.24/2.40 全 `ok=True`；build 0/0、test 810/810、守卫 errors=0）
> 上一版: v128  最后更新: 2026-12-02（**规则值扁平化第 1/3 步（T147）**：`gen_combat_xlsx.py` 把 Weapons/Projectiles 的 29 处规则值表达式全部改成字面量（wstat→括号默认值、rand→首值、flags→0），列类型保持 `规则值`；重新生成 `combat.xlsx`。行为等价的依据：生产 `ForgeValueWorld.TryWeaponStat` 恒 false、`Flags` 恒 0、无随机源时 `rand` 返回首值。12/12 抽查逐项一致；build 0/0、test 819/819、校验 9860 项、守卫 errors=0）
> 上一版: v127  最后更新: 2026-12-02（**武器/子弹 预设→模型→场景全链路（T139–T141）**：① 5 个投射物外观包接真实模型（Coin / Gold Ingots / Arrow / Bomb / Mineral，Blender 22/22），投射物归一化改为**几何居中 + 箭矢绕 X +90° 指向 +Z**（人物/武器仍底面贴地）；② `FireProjectileSkill` 的外观槽位由武器契约 `ProjectileRef → Objects 槽位` 解析为 `ProjectileBase(4096)+槽位`，`CharacterSession.RegisterProjectileStyles` 用同一算法注册，解析不到才回退占位箭头 4095；③ 新增 `GreyboxArena --weapon-chain-probe` 实测 `weaponModels=5 projectileModels=11 damage=5 modelPath=res://assets/models/proj_bullet_small.glb ok=True`；build 0/0、test **814/814**、守卫 errors=0。**探针抓到真 bug**：`ProjectileContract.ObjectDefId` 是 Objects 槽位号不是哈希（与 `EffectContract` 相反），注册改用 `DefId` 解析；遗留语义不一致登记为 T151）
> 上一版: v126  最后更新: 2026-12-02（**词条运行期折叠 + DamageMul 接线（T145）**：新增 `AffixEntry` / `AffixStatView` / `AffixFold`（`Final = Base + Σ词条增量`，空词条返回原视图）；`StatSnapshotTable` 增加 per-entity 词条容器与 `GrantAffixes`，授予时从原始数值包重 Compose 再叠加，技能侧经 `ViewOfActorId` 立即读到新值；`FireProjectileSkill` / `MeleeArcSystem` 显式乘 `StatId.DamageMul`（默认 1.0，此前该属性零读取方）。A/B 实测：删掉乘法行，集成用例期望 12 实际 10 当场变红；build 0/0、test **819/819**、守卫 errors=0）
> 上一版: v125  最后更新: 2026-12-02（**分层内容模型定稿（T143）**：新增 `docs/architecture/CONTENT_LAYERS.md` 作为唯一真源——**词条 = `(StatId, +Value)` 是唯一原子效果**；局外人物 / 遗物 / 局内升级 / 装备四张系统表只是词条的组装；运行期 `Final = Base + Σ词条增量`。用户裁定「全砍」：T147 删 `ValueRef` 规则值、T148 删 `ObjectCapability` 能力位/熔炉/配方/簇，数值列回归 `float`、物件拆成类型化表。新增 `data/excel/progression.xlsx`；预设编辑器映射为八个页签）
> 上一版: v124  最后更新: 2026-12-02（**敌人受击无敌帧归零（T137）**：pistol_101 0.12s 连射被 `ogre_base` 的 0.3s 无敌帧挡住，每 3 发只结算 1 发——用户报「Boss 受击两次，还有一发穿过去」。9 个敌方数值包（characters 5 + combat 4）`HurtInvulnTime=0`，玩家/可选角色保留 0.6s；同一颗子弹仍由 `CanStillHit` 防重复。新增 `RapidPistol_EveryShotSettles_OnBoss`：10 发至少 9 发结算；test 803/803、build 0/0、守卫 errors=0）
> 上一版: v123  最后更新: 2026-12-02（**T129 数值包固定面**：`characters.xlsx/StatPacks` 的每个 `(PackId, Layer)` 必须是 **57 项 StatId 全集**（排除 `None`/`Reserved*`）——Base 层倍率属性（`*Mul` 与 `CritMultiplier`）缺省 1.0、其余 0；差量层（Growth/Equipment/Buff/Temporary）一律 0。新增 `complete_statpacks.py`（幂等 append + Base 倍率 0→1.0 收敛修复）与校验器 `check_statpack_surface`；实测 303→798 行（+495、修复 17）、既有行逐值不变、校验 9806 项通过。人物实体视图据此可把每个数值包摊成「每属性一个字段」）
> 上一版: v122  最后更新: 2026-12-02（**瞄准探针口径 + 技能子弹内容槽位（T120 修复）**：① `AimRaycast` 命中后取胶囊轴中点（躯干中心），地面目标保持平飞、空中目标向上；② `--aim-ray-probe` 按 `LaunchDirection.Y` 区分空中/地面弹，不依赖阶段切换时序；③ 修 `FireProjectileSkill` 未写 `ContentSlot` 导致每发子弹寿终额外派生追踪箭（默认 0 撞合法槽位 0）。实测 `sky hpDrop=42.46 bulletMaxY=16.46 ok=True` / `ground hpDrop=50.95 bulletMaxY=0.90 ok=True`；build 0/0、test 780/780、守卫 errors=0）
> 上一版: v121  最后更新: 2026-12-02（**预设显示层 T122**：`config/preset_display.json` 提供 id→中文（49 个 StatId + 14 个枚举族），`display.py` 派生「<角色> 的基础/成长/装备数值包」「技能包（N 条）」并生成悬浮 details；API 每表加 `rowMeta`、每列加 `optionMeta`；UI 自定义 combobox（中文标签 + 选项悬浮数值）+ 格子中文标签。实测人物页 77 个格子显示中文（「初代勇者 的基础数值包」「玩家/玩家方」），`player_base` details 22 条、人物行 29 条）
> 上一版: v120  最后更新: 2026-12-02（**预设编辑器交付（T117）**：`./tools/preset_editor/start.sh` 默认绑 `0.0.0.0:8765` （Windows 浏览器访问 WSL 的 127.0.0.1 不通）；`publish_and_build.sh` 新增数据闸门（校验→生成，exit 5）与「生成物同步到 Windows 检出」；AGENTS 白名单/索引、架构守卫 ignore 登记。编辑器功能 T111–T116 全部合入 main）
> 上一版: v119  最后更新: 2026-12-02（**瞄准射线与三维弹道（T118–T120）**：光标从「方向」改为「相机射线落点」——先与敌对受击胶囊求交，命中点带高度；未命中才退回地面平面。`AimTarget.PointIsTarget` 区分真实世界点与只有方向；`FireProjectileSkill` 用「枪口→Point」三维方向；地面点抬到射手躯干高度保持平飞，穿透仍由武器 `Pierce` 决定。训练房 `--aim-ray-probe` 实测 `sky hpDrop=42.46 bulletMaxY=16.46 ok=True` / `ground hpDrop=50.95 bulletMaxY=0.90 ok=True`。build 0/0、test 778/778、守卫 errors=0）
> 上一版: v118  最后更新: 2026-12-02（**场景外观编辑（T116）**：`config/tile_catalog.json` 在编辑器场景页可递归编辑（10 组/117 字段，rules/propRules/每个 model 全覆盖）；颜色校验 `#RRGGBB(AA)`，非法值拒绝且文件不变。A/B 实测：改 Floor 模型 height 0.06→0.3 后 headless `buckets` 13→21（正式场景颜色由 RoomStyleTilePalette 兜底，height/sunken/weight 仍由本表决定））
> 上一版: v117  最后更新: 2026-12-02（**combat 运行期改读生成物（T115）**：删除 239 行 C# 静态镜像 `CombatContentTableData`，`CombatContentTable.Build()` 改为 `GeneratedContentSet.Load` + `RequireSheet("combat", …)`；parity 用例改成「生成物 ↔ 真 xlsx 多重集」+「两边绑定结果按 Id 对齐」。A/B 实测：改 `combat.xlsx/Weapons.smg_102.BaseDamage` 6→26 后怪物开火探针 `damageSum` 15.28→44.15）
> 上一版: v116  最后更新: 2026-12-02（**地牢生成参数数据化（T114）**：`config/dungeon_generation.json` 成为唯一真源；`DungeonGenerationRules`（零 Godot）解析 17 个随机区间 + 8 个固定值 + 地图/物件默认值；`For(seed,size,fuse,rules)` 删除旧 3 参重载，RNG 调用顺序不变；两个宿主从 `res://` 装载；headless 日志新增 `roomRange=[min,max)`，A/B 实测 `[6,11)`→`[6,7)`。预设编辑器场景页可改这份 JSON）
> 上一版: v115  最后更新: 2026-12-02（**预设编辑器 T113 类型控件**：颜色列取色器、`enum:` 下拉、单值外键下拉；枚举域由校验器 `ENUMS` 经 `ast` 解析（不手抄），外键映射集中在 `schema_rules.py`；校验失败返回结构化 `errors`（file/sheet/row/column/message），页面点击可定位到行。headless DOM 实测 Characters 行 6 控件 = text,text,enum,enum,enum,fk,fk,fk,fk,number,number,number）
> 上一版: v114  最后更新: 2026-12-02（**§14.12.8 怪物战斗链路探针（T109）**：AI 瞄准只写 `ActorIntent`、射击/转向读 `AimTarget` 的分叉导致怪物所有子弹朝 +Z 飞 —— AI 意图现在落成同一 `AimTarget`；五个怪物 Base 包补 `PreferredRange`/`SeparationRadius`，不再贴脸叠堆。新增 `--monster-combat-probe`：`monsters=4 armedMonsters=4 weaponViews=5 enemyShots=7 rangedShooters=2 damageMatched=3 ratioSpread=0.0000 damageMatchesContract=True playerHpDrop=15.28 damageSum=15.28 hpAccounting=True monsterHpDrop=96.60 monsterHits=13 ok=True`。build 0/0、test 767/767、守卫 errors=0、校验器 6820 项 exit 0）
> 上一版: v113  最后更新: 2026-12-02（**预设编辑器 T112 五页签 UI**：`tools/preset_editor/static/` 落地原生 JS 界面——人物/场景/怪物/武器/子弹五页签、来源表切换、全列可编辑网格、搜索、脏值计数、Ctrl/Cmd+S 保存；成功后刷新模型，校验失败原样展示中文错误并保留脏值（磁盘已由后端还原）。headless Chrome 实测五页签与 13 列（Characters 12 + 行号）正确渲染）
> 上一版: v112  最后更新: 2026-12-02（**预设编辑器 T111 底座**：新增 `tools/preset_editor/` 本地网页编辑器与设计稿 `docs/architecture/PRESET_EDITOR.md`。真源仍是 `data/excel/*.xlsx`；编辑器按 4 行表头反射出人物/场景/怪物/武器/子弹五页签，保存 = 写单元格 → 校验 → 生成，失败逐字节还原。自检 `sheets=18 categories=5 coverage=ok / valid_edit=ok / invalid_restored=ok`）
> 上一版: v111  最后更新: 2026-12-02（**§14.12.7 灰盒恢复四怪 + 怪物动画探针（T108）**：灰盒重新生成 goblin_grunt / goblin_archer / slime_401 / ogre_brute 四只带动画怪物，走同一 `ActorSpawnRequest`；新增 `--monster-anim-probe` 断言每个怪物解析到片段、真的播到 Attack 且在走/跑（`monsters=4 models=5 mappedOk=4 played=109 attackClipSeen=True moveClipSeen=True ok=True`）；恢复怪物后修好 `--hit-flash-probe`（目标 AI 停住/抗性 0/无敌帧 0/每帧重瞄）与灰盒自检（视图槽计数）。build 0/0、test 767/767、守卫 errors=0）
> 上一版: v110  最后更新: 2026-12-02（**§54.5/§55 带动画怪物资源（T107）**：四个怪物外观包改指海盗包带动画模型（Skeleton / Pirate Captain / Sharky / Mako），`AnimClips` 六态全映射；`AnimationClipMap.Resolve` 新增「按 `|` 分段全等」第三档，接住 `…|Death|CharacterArmature|Dea` 这类片段名在中间且尾部截断的导出；归一化对 actor 删除自带的 `Weapon_*` 烘焙武器网格。Blender 17/17、校验器 6740 项 exit 0、build 0/0、test 767/767）
> 上一版: v109  最后更新: 2026-12-02（**§26.14 3D 命中几何（T103–T105）**：用户指出「视觉受击面积应是人物宽高，但子弹贴地，只有胶囊底面可命中」，并选定「真 3D」方案、要求顺带修高速子弹漏判。① 新增零 Godot 纯几何 `HitGeometry`：胶囊轴 = 脚底 + `(0,R,0)` → 脚底 + `(0,H−R,0)`，球-胶囊 / 扫掠球-胶囊 / 线段最近点；`HitDetectionSystem` 改为「子弹本帧位移线段 × 竖直胶囊」，修掉判定盒整体下移半个身高、头顶不可命中；② `ProjectileMotion` 新增 `PreviousPosition`（推进系统积分前写入），扫掠判定覆盖一帧跨过目标的穿隧；③ 子弹出生点抬到射手躯干 `脚底 + Hurtbox.Height/2`，竖直维度真正参与命中；④ `MeleeArcSystem` 高度门改为区间重叠；命中记录写接触点，为后续爆头保留高度。build 0/0、test 766/766（新增 9 例）、守卫 errors=0；灰盒 `--hit-flash-probe` `hits=8 drift=0.416 away=True ok=True`）
> 上一版: v108  最后更新: 2026-12-02（**T98 复查：击退方向翻转（人验「越打离我越近」）**：推离方向原先取「目标 − 子弹当前坐标」，子弹单帧位移 0.42m 与命中半径约 0.4m 同量级，下一帧常已越过目标 → 方向翻转。改为优先用子弹的 `ProjectileMotion.LaunchDirection`（枪口 → 目标），无弹道（近战/脚本）才退回位置差，发射方向为零时也退回位置差；俯视角压平 Y。`--hit-flash-probe` 新增 `away=True` 断言（位移必须远离玩家），并新增「子弹越过目标后仍沿发射方向推」回归用例；build 0/0、test 757/757、守卫 errors=0）
> 上一版: v107  最后更新: 2026-12-02（**§26.13 击退冲量公式（T97–T98）**：用户要求「击退距离和武器击退、怪物抗性、当时移速、武器伤害、暴击联动」。新增零 Godot 纯函数 `KnockbackFormula.Impulse` = 武器击退 × (1−抵抗) × (实际伤害/武器基伤) × (暴击 ? 暴击倍率 : 1)；受击系统 `velocity += push × 冲量`（动量叠加，不清零重设），新增 `KnockbackConsumedStep` 保证同一发命中只推一次（穿透弹不再每帧推）。训练假人抗性夹具改 0.75；`--hit-flash-probe` `hits=9 damage=9 flashViews=1 drift=0.521 ok=True`（灰盒）/ `drift=0.454`（训练房），`--walk` `dummyDrift=0.05m`；build 0/0、test 756/756、守卫 errors=0）
> 上一版: v106  最后更新: 2026-12-02（**T100/T101 飘字重叠可读性 + 命中体积调试视图**：① 用户反馈「重叠是我要的，但重叠处糊在一起」——连续命中同点同轨迹、`Label3D` 又共用同一 `RenderPriority`，黑描边互相穿插成一块；改为按生成序号的**黄金角扇形错位**（`DamageNumberStaggerMeters` 默认 0.45m，与随机偏移叠加）+ 唯一 `RenderPriority`（`100 + id % 24`，图标 +1，≤127），重叠保留但每条可分辨。② 新增 `HurtboxDebugView`：角色亮绿半透明胶囊（脚底→头顶）、子弹橙红小球，Unshaded + `NoDepthTest` + `RenderPriority=127` 穿透模型常驻最前，`G` 键切换；headless `--hurtbox-debug-probe` 实测 `tracked=2 capsules=2 ok=True`，修复了材质优先级 200 越界报错。build 0/0、test 754/754、守卫 errors=0）
> 上一版: v105  最后更新: 2026-12-02（**T94/T95 训练假人连续受击 + LoL 风格暴击图标**：① 用户报「10 发/秒只受一次伤害、其余子弹穿过去」——根因是 `Equipment` 是**差量层**，假人数值包里写 `HurtInvulnTime: 0f` 是空操作，仍继承英雄的 0.6s 无敌帧，`HitDetectionSystem` 把无敌目标整个排除出候选集，子弹因此穿透；改为按 Compose 后的基值求差量把无敌帧真正归零，并把假人血量提到 100000，`--hit-flash-probe` 1.5s 窗口命中 **3 → 9**、假人仍存活；② 暴击图标换成程序化 LoL 风格 12 齿爆裂星芒（白热核心 → 橙 → 深红 + 深色描边，128px），默认白色 `Modulate` 使用贴图原色；`--damage-number-probe` `fromDamage=10 icons=2 ok=True`；build 0/0、test 736/736、守卫 errors=0）
> 上一版: v104  最后更新: 2026-12-01（**§56 伤害飘字重做（T93）**：用户判「没池化、根本看不清」。① 节点**对象池 32 条**预创建，运行时只复用不 new/不 QueueFree，池满回收最旧；② 字号按屏幕比例校准（基准 0.672m，14m 视野约 4.8%、1080p 约 52px），粗体系统字体 + 20px 黑描边；③ 字号映射改**开平方压缩** `clamp(sqrt(伤害/20), 50%, 1000%)`，大伤害不再糊满屏幕；④ 0.35×→1.45×（≈0.11s）→1.0× 快速回弹，70% 后淡出+收缩，上飘 1.6m + 随机水平漂移与 ±10° 滚转；⑤ 暴击星芒随字高 0.75×、金黄、抬到画面前方；⑥ 顺带修掉 headless 探针「外层瞄准源覆盖内层」导致 `--feedback-probe` 长期打空。实测探针 `pool=32 allocated=32 reused=9 labelHeight=3.55 ok=True`、`--feedback-probe ok=True`；build 0/0、test 736/736、守卫 errors=0）
> 上一版: v103  最后更新: 2026-12-01（**T91 正交相机下的天空盒伪地平线（§14.12.6）**：用户报「场景在世界坐标系是竖着的……天空盒地平线在屏幕正中间」。世界与相机都没错（地面在 XZ 平面、相机是正交俯视）；错的是灰盒/训练房的 `Environment` 用 `ProceduralSkyMaterial`（`background_mode = 2`）。正交投影的视线互相平行，Godot 按屏幕坐标反投影重建的天空方向落在「垂直于视线」的平面里，世界 y=0 那一圈恒映射到屏幕水平中线 → 画面正中多出一条假地平线，与俯角无关。两个 debug 场景改为纯色背景（`background_mode = 1` + `background_color`），`sky` 资源保留给 `ambient_light_source = 3` 取环境光，观感不变）
> 上一版: v102  最后更新: 2026-12-01（**T89 追加：训练假人钉死不退**：人验「击退这么夸张」——假人复用主角数值包 `KnockbackResist=0.35`，手枪每发 `5×0.65=3.25m/s` 冲量，站桩后一路滑走（`--walk` 14 发漂 6.12m）。改为假人专属 `Equipment` 层数值包把 `KnockbackResist` 补到 >1（完全免疫），`--hit-flash-probe` 新增 `drift<0.05m` 断言。实测 `drift=0.000`、`dummyDrift=0.00m`；build 0/0、test 735/735、守卫 errors=0）
> 上一版: v101  最后更新: 2026-12-01（**§14.12.5 灰盒回到「一人物一假人」（T88–T89）**：灰盒 `SpawnDummy` 不再刷 4 只怪，直接复用基类站桩假人；假人改为专属空技能包 + `ControlScheme.Script`，不再被反推武器、不被 AI 驱动移动/开火；自检 `actors=2/2 monsters=1/1`；顺带修 `CountActorGuests` 误数子弹销毁特效池与受击探针瞄准接缝（`ForceAimDirection` 合成世界点）。build 0/0、test 735/735、守卫 errors=0、两场景 `--hit-flash-probe` ok=True）
> 上一版: v100  最后更新: 2026-12-01（**§56 伤害飘字（T81/T82）**：`DamageApplied` → 目标头顶 `Label3D` 飘字——黑描边；字号 = clamp(伤害/参考伤害, 50%, 1000%)；颜色按 `DamageType`（`None` 走留桩色）；暴击红色 ×1.5 + 程序化星芒图标；阻尼弹簧弹入 → 上飘 → 收缩淡出，带随机滚转与水平偏移。规则在零 Godot 的 `DamageNumberStyles.Resolve`，参数全在 `GameViewOptions`「伤害飘字」组；`--damage-number-probe` 实测 `spawned=6 fromDamage=2 crits=1 icons=1 outlined=6 maxScale=11.09 riseMax=1.20 shrank=True critStyle=True colors=4 live=0 ok=True`，A/B 摘订阅 → `fromDamage=0 ok=False`。build 0/0、test 735/735、守卫 errors=0）
> 上一版: v99  最后更新: 2026-12-01（**§55.3 动画过渡（T85）**：状态切换改为交叉淡入 —— `AnimationPlayer.Play(clip, customBlend)`，时长 = `GameViewOptions.AnimBlendSeconds`（默认 0.12s，0 = 硬切，`.tres` 可覆盖）；`--anim-probe` 新增 `blend`/`blends` 断言，实测 `blend=0.12 blends=24 ok=True`，A/B 置 0 → `blend=0.00 blends=0 ok=False`。build 0/0、test 735/735、守卫 errors=0）
> 上一版: v98  最后更新: 2026-12-01（**§55.5 动画端到端探针（T79）**：`--anim-probe` 现在同时断言「状态机在变」与「引擎片段真的被播」——移动阶段必须播到 `Run` 映射片段、开火阶段必须播到 `Attack` 映射片段；顺带修掉样式槽位取错（`View.Slot` 视图池租用号 ≠ `ViewAppearance.VisualSlotIndex` 外观包槽位），修前 `mapped=0`、修后 `players=1 clips=18 mapped=6 played=27 runClip=True attackClip=True ok=True`；A/B 清空 `AnimClips` → `mapped=0 played=0 ok=False`。build 0/0、test 728/728、守卫 errors=0）
> 上一版: v97  最后更新: 2026-12-01（**§55 动画系统（T78）**：预设 `VisualPacks.AnimClips`（`state=clip`）→ 六状态机（`Idle/Walk/Run/Attack/Hurt/Dead`）→ `ActorAnimationDirector` 按外观包解析真实片段并播放；删除硬编码片段名，循环策略与走/跑阈值全部数据/资源化；构建期校验「映射片段必须存在于 glb」。build 0/0、test 729/729、校验 6733 项、守卫 errors=0）
> 上一版: v96  最后更新: 2026-12-01（**T76 近战判定改由武器阶段驱动（时序解耦）**：用户报「近战打不到人，boss 也打不到我」。根因是两个互不相关的时序被当成一件事——`SkillCastSystem` 在按下左键那一渲染帧置 `SkillState.MeleeCastPending`，`WeaponTriggerSystem` 要等前摇（大棒 0.35s）走完才进 `Active`；`MeleeArcSystem` 每个固定步看到「标志在、窗口没开」就按过期清掉，窗口真正打开时技能已在冷却不会重新置位 —— 前摇 > 0 的近战武器必然 0 次判定，玩家与怪物同一条路径所以双方都打不到。修法：删掉 `MeleeCastPending` 整个概念，判定只认 `Delivery==Melee && Phase==Active && !MeleeHitDone`（`MeleeHitDone` 由 `EnterActive` 每窗口清零），施放事件与判定彻底解耦。`--melee-probe` 实测修复前 `meleeSwings=0 meleeHits=0 ok=False`、修复后 `hpBefore=130.0 hpAfter=107.3 damage=22.7 meleeSwings=1 meleeHits=1 ok=True`；build 0/0、test 716/716、守卫 errors=0。）
> 上一版: v95  最后更新: 2026-12-01（**一键交付脚本 `tools/publish_and_build.sh`**：任务合入 main 后一条命令完成「push main → Windows 检出 `pull --ff-only origin main` → Windows 侧 `dotnet build`」；预检（必须在 main、工作区干净、不落后 origin）不过就在触碰远端前退出；退出码 1 预检 / 2 推送 / 3 拉取 / 4 编译；成功末行固定 `[publish] ok commit=… windows=… build=ok`。已写入 `session-workflow` 与 `drive-task` 两个技能的交付步骤）
> 上一版: v94  最后更新: 2026-12-01（**§55 动画状态机 T41（白模降级）**：核心是零 Godot 的 `ActorAnimationStateMachine`——按 `Velocity` / `WeaponState.Phase` / `IncomingDamage.FlashRemaining` / `DeathState.IsDead` 选出 Idle/Run/Attack/Hit/Death（优先级 Death>Hit>Attack>Run>Idle）；宿主 `ActorAnimationDirector` 每帧只对「有 `Health` 的活角色」求值（子弹/特效不再被误计为 Run/Attack），有 `AnimationPlayer` + 对应片段才播，无播放器一律静默降级。`--anim-probe` 实测 `idle=5 run=3 attack=3 hit=1 death=0 player=Attack ok=True`。build 0/0、test 710/710、守卫 errors=0）
> 上一版: v93  最后更新: 2026-12-01（**§54.8 运行期接线 T74**：`combat.VisualPacks` 有了运行期读取方（`CombatVisualPackCatalog`），怪物按「定义 id → Objects → VisualPack」注册真实外观，武器按契约槽位把模型挂到角色右手（yaw −90°，位置按角色显示身高比例）；模型实例化改走 holder，**不再覆写 glb 根节点上的归一化缩放**；新增 `--model-probe`，实测 `actors=5 models=5 weaponViews=5 fallback=0 ok=True`，撤掉怪物注册 → `models=1` 红、撤掉武器注册 → `weaponViews=0` 红。
> 上一版: v92  最后更新: 2026-12-01（**§54.6 预设数据接线 T73**：`combat.xlsx` 的 14 个外观包（6 actor + 8 武器）与 `characters.xlsx` 的 5 个英雄变体包全部填上 `res://assets/models/<key>.glb`；英雄变体仍用 `Scale` 1.0/1.12/0.94 表达体型差；5 个投射物包与 `vp_none` 保持白模。顺带把 `gen_characters_xlsx.py` 里 7 条 `Interact` 冷却从 0 补齐到 1.0s（T47 只改了真表、生成器漏同步，重跑会回退）。校验 6719 项通过，新增 3 条用例钉住「模型包路径/Scale」与「白模包必须为空」。）
> 上一版: v91  最后更新: 2026-12-01（**§53 表现反馈系统 T40：顿帧 / 震屏 / 闪白 / 命中特效实体**：核心是零 Godot 的 `CombatFeedbackState` 状态机——消费 `DamageApplied` 的 `HitStopMs/ShakeIntensity`，多段命中取最大不叠加、震屏线性衰减、顿帧冻结视图插值 alpha；表现层（相机偏移、插值）只是状态读取方，逻辑 Tick 完全不受影响。`--feedback-probe` 实测 `hitStopSeen=True shakeSeen=True minTimeScale=0.00 effectsMax=1 effectsLive=0 flashViews=1 ok=True`。build 0/0、test 703/703、守卫 errors=0）
> 上一版: v90  最后更新: 2026-12-01（**§52 美术资产归一化流水线 T72**：`素材/` 原始 glb → Blender headless 归一化（actor 按身高、weapon 按最长边缩放到目标米数，底面贴地，剥离 Blender glTF 导入器生成的 `Icosphere` 骨骼显示辅助网格）→ `assets/models/<key>.glb`（构建产物，`assets/` 不入库）→ Excel `VisualPacks.ModelPath` 引用。13 个模型全部通过回读自检（尺寸误差 ≤1%、min Z ≤0.01）。缩放烘在导出 glb 的 `NormalizedRoot` 根节点上，视图层实例化后必须用 holder 承载 Scale，不能覆写实例根。）
> 上一版: v89  最后更新: 2026-12-01（**§51 近战可见性与运行时探针 T71**：用户报「没有看到近战效果，连面片都没有」。① 新增 `MeleeSwingFx`：`WeaponState.Phase==Active` 且契约 `Delivery=Melee` 时，在攻击者前方画贴地半透明 `PlaneMesh`（长度=契约 `Range`、宽度由 `SpreadDegrees` 决定），离开 Active 即回收；② 新增 headless `--melee-probe`：Q 切到大棒 → 钉到最近敌人 1.5m 后方 → 强制瞄准（经 `CursorAimInputSource.ForceAimDirection`，因为鼠标瞄准源会覆盖内层 `ForceAimAndPrimary`）→ 按住左键，实测 `hpBefore=40 → hpAfter=13.8 damage=26.2 swingSeen=True ok=True`；③ 代码里不需要修近战伤害链——伤害一直是对的，红的是探针瞄准。build 0/0、test 697/697、守卫 errors=0）
> 上一版: v88  最后更新: 2026-12-01（**§50 Debug 可观测性 T64**：debug 场景每只敌方角色头顶显示「定义 id + 当前/最大血量 + 血条」（`CharacterSession.CollectMonsterDebugInfo` → `MobDebugHud`，过滤 `Team=Enemy`，含 Elite/Boss）；Q 在 `Delivery=Projectile/Melee` 的武器间循环切换（`WeaponSwapSkill` → `WeaponState.PendingContractSlot` 请求 → `WeaponTriggerSystem` 落地），debug 面板显示「武器 id (Delivery)  Q 切武器」；`FireProjectileSkill` 近战判据改看契约 `Delivery`。build 0/0、test 684/684、守卫 errors=0；headless `[MobHud] entries=4` + `[SkillProbe] weaponBefore=pistol_101 weaponAfter=bow_201 ok=True`；**T67 受击闪白可见：`Hurtbox` 瘦身为纯几何 + 表现层读 `IncomingDamage.FlashRemaining`**：① 删除 `Hurtbox` 上三个无读取方的死副本字段（`InvulnerableRemaining` / `FlashRemaining` / `KnockbackResistance`），受击状态唯一真源 = `Game.Combat.IncomingDamage`，与 §26.5 早已定下的「瘦身为纯几何」对齐；② 新增 `ActorViewDirector.ApplyHitFlash`：每帧把正在闪白的实体视图子树所有 `MeshInstance3D.MaterialOverride` 换成 `GameViewOptions.HitFlashColor` 的无光照纯色材质，闪白结束清外观缓存让下一次 `ApplyAll` 按原外观重建；③ 灰盒新增 `--hit-flash-probe`：强制瞄准最近敌人开火，采样 `FlashingViewCount` 并要求真实命中/伤害。反馈参数仍在数据里：闪白时长 = `StatId.HitFlashDuration`，击退 = `Weapons.Knockback × (1 - StatId.KnockbackResist)`。）
> 上一版: v87  最后更新: 2026-12-01（**T62 全仓 C# 缩进统一 Tab + `.editorconfig` 锁定**：Godot 编辑器 `convert_indent_on_save=true` + indent=Tabs 会在保存任何 `.cs` 时把整文件空格转 tab，反复产生纯空白 diff（Windows 检出已有两次 stash）。既然标准定为 Tab：`.editorconfig` 对 `*.cs` 声明 `indent_style=tab`，295 个文件行首 4 空格→tab（只改行首，多行字符串内容逐行断言未动）。build 0/0、test 668/668、守卫 errors=0）
> 上一版: v86  最后更新: 2026-12-01（**§48 统一攻击三段时序 T39**：所有武器（远程+近战）共用 `Idle→Windup→Active→Recovery` 状态机，三段时长来自 `combat.xlsx/Weapons` 的 `WindupTime/ActiveTime/RecoveryTime`（秒，规则值，8 把武器全部有值）；远程在 Active 起始帧出弹，近战由新增 `MeleeArcSystem` 在 Active 窗口内做扇形判定并写同一条 `HitBuffer → DamageResolutionSystem`；`SkillState.MeleeCastPending` 跨帧持久避免高刷丢挥击。build 0/0、test 681/681、校验 6695 项、守卫 errors=0）
> 上一版: v85  最后更新: 2026-12-01（**§39.6 T60 子弹销毁视觉**：新增表现层回收挂点 —— `VisualBridge` 租出时按 `ProjectileMotion` 标记子弹视图，`ViewRegistry.ReapDead` 归还前回调 `ProjectileDespawnFx.Play`，在销毁点播 0.15s 缩小小球；战斗层零改动，换视觉只改 1 个类 + `GameViewOptions` 参数。build 0/0、test 665/665、守卫 errors=0、ghost-probe `despawnFx=6 ok=True`）
> 上一版: v84  最后更新: 2026-12-01（**§47.10 T59：3D 地块最基础光照**：`TileBatchView` 材质由 `Unshaded` 改回受光（PerPixel），两款 3D 场景共用 `TileSceneLighting.Attach`（纯色背景 + 环境光 + 不投影方向光）；`DungeonGame` 的人物同步切到受光（`GameViewOptions.LightingDisabled=false`），避免「地块有光、人物纯平」。headless 两场景 `viewCells=cells`、无脚本错误；build 0/0、test 665/665、守卫 errors=0）
> 上一版: v83  最后更新: 2026-12-01（**§47.9 T58：DungeonGame 正式场景接预设 + 相机俯角 90°→60°**：用户报「用的是 DungeonGame…还是平面，一点立方体都没有」。两处根因：① `DungeonGameScene` 没装载 `tile_catalog.json`，样式全走兜底，视觉与改动前逐像素相同；② `CharacterContentSet.DefaultCameraPitchDegrees=90`（正俯视），只能看到方块顶面。修后 headless `styles=8 catalogRules=7 pitch=60.0 viewCells=cells`；build 0/0、test 665/665、守卫 errors=0）> 上一版: v82  最后更新: 2026-12-01（**§6.8.1/§6.9 战斗框架前置收尾 T57**：补上设计文档假设但仓库中不存在的 `Effects` 表（`ObjectId/Lifetime/HitStopMs/ShakeIntensity`）与 `Weapons.ImpactEffect` 引用；`DamageApplied` 携带 `EffectSlot/HitStopMs/ShakeIntensity`（开火时从武器契约快照、命中只读），`CombatFeedbackDirector` 读回并打印 `hitStopMax/effects/shakeMax`；同时补齐 12 个角色 Base 包 + 4 个 combat 怪物包的 `Resist*`/`CorpseDelay`。校验 6644 项通过、build 0/0、test 653/653、守卫 errors=0）
> 上一版: v81  最后更新: 2026-12-01（**§47 地块预设 → `TileStyle` → 按样式合批 T48–T51**：2D 地图格的外观不再硬编码在视图里。`config/tile_catalog.json` 是唯一预设真源（地块类型 × 房型 → 一组样式：颜色/高度/下沉/权重）；`TileCatalogParser` 解析成零 Godot 的 `TileCatalog`；`MapTileSpawnSystem` 换图时按 `(seed,x,z)` 哈希加权为每格写 `TileStyle` 组件；`TileBatchView` 只读 `<TileStyle, Transform3>`，按「颜色+高度+下沉」分桶，每种样式一次 draw call。实测 headless `cells=11110 viewCells=11110 buckets=8`；A/B 改 Floor 颜色 `#8C8C99→#00FF00` 后同计数变色。build 0/0、test 661/661、守卫 errors=0）
> 上一版: v80  最后更新: 2026-12-01（**T47 收尾：Q/F 倒计时缺口的真因是运行期生成物未重建**：代码与 Excel 已是 1.0s，但 `data/generated/` 被 gitignore，各检出仍读改表前的 `characters.json`（Q/F=0）。已在 WSL 与 Windows 检出分别重新生成并核对 `WeaponSwap=1 / Interact=1`；T35/T43/T44/T45/T46 人验通过置 done，T47 待重验 Q/F）
> 上一版: v79  最后更新: 2026-11-30（**§46 输入/技能链路四缺陷 T47**：`WeaponState.ContractSlot` 全仓无赋值 → 武器门控查不到契约，按住左键只发一发；`ManaRegenPerSec` 无读取方 → 冲刺约 10 次后法力耗尽、永久放不出；`NullSkill.CanCast` 恒 true 且系统不校验槽位冷却 → R 冷却中可再放并把 12s 倒计时重置；Q/F 占位行冷却为 0 → 按下无倒计时。修：装配期写真实契约槽位、新增 `ManaRegenSystem`、`SkillCastSystem` 通用冷却门控、Q/F 数据冷却改 1s。`--click-probe` `maxPlayerBullets=1→2 fireRequestedSeen=False→True`；`--skill-probe` `slot3/5 remain 0.00→0.35/0.68`、`rRemain2 11.85→11.52`、`manaRegen 0.00→1.20`；build 0/0、test 649/649、守卫 errors=0）
> 上一版: v78  最后更新: 2026-11-30（**§45 技能属性表按实体号查（Shift 冲刺真正可放）+ 灰盒技能链探针 T46**：`SessionSkillContext` 原来用 `new Entity(id, 0)` 查完整句柄字典，generation=0 永远 miss → `DashSkill` 读不到 `DashDuration`、`CanCast` 恒假，按 Shift 永不冲刺（这就是上一轮修好顺序后灰盒仍「无反应」的原因）。`StatSnapshotTable` 新增按 `Entity.Index` 的旁路表与 `ViewOfActorId`，技能上下文改用它。新增 headless `--skill-probe`（真实 `InputEventKey` Shift/R/Q → HUD 快照）：`dashMoved=1.72 dashStateSeen=True slot1[remain=0.22 LSHIFT] slot4[remain=11.35 R] ok=True`（剩余秒数直接来自 Excel 1.2s / 12s）。build 0/0、test 637/637、守卫 errors=0）
> 上一版: v76  最后更新: 2026-11-30（**§43 按住按武器类型连续触发 T44**：玩家按住左键时按武器的 `Trigger` 持续触发 —— `Semi` 按住按 FireInterval 重复开火（不再要求点按）、`Auto` 不变、`Charge` 蓄满自动释放且继续按住自动重新蓄力；`Trigger` 仍保留为武器类型标签。数据表保持原样（`pistol_101`/`revolver_103` 回到 `Semi`）。build 0/0、test 637/637、守卫 errors=0、`--click-probe` / `--ghost-probe` 绿）
> 上一版: v75  最后更新: 2026-11-30（**§6.8 战斗事件契约收口 T36**：新增 `ActorAttacked` 事件（`SkillCastSystem` 成功施放时发出，含近战）与 `CombatFeedbackDirector` 订阅骨架（命中/伤害/击杀/攻击四类）；`CharacterSession` 注入 `AppEvents` 并在 `CommandFlush` 之后派发；订阅方用 `Commands.PendingCount == 0` 自检时序。headless `[Feedback] hit=1 damage=1 attacked=21 afterFlush=True`；build 0/0、test 635/635、守卫 errors=0）
> 上一版: v74  最后更新: 2026-11-30（**§42 视图插值语义修正 T43**：`ViewRegistry.SyncTransform` 每个渲染帧都把插值起点覆写成当前位置，59Hz 屏 / 60Hz 逻辑下出现「冻一帧再跳两格」的断续残影，把快速子弹的拖尾放大。改为只在**固定步真正执行过**的渲染帧推进 `From/To` 两个样本（`FixedFramePipeline` 把 `steps > 0` 透传给视图桥），首帧 `NeedsSnap` 语义保留。新增 headless `--smooth-probe`：修前 `minStep=0.0000 maxStep=0.8333 ratio=0.00 ok=False`，修后 `minStep=0.2083 maxStep=0.3472 ratio=0.60 ok=True`；build 0/0、test 635/635、守卫 errors=0、`--ghost-probe` 回归绿）
> 上一版: v73  最后更新: 2026-11-30（**§41 相机跟随探针接入可运行场景 T29**：`--camera-probe` 的宿主场景 `DungeonDebug.tscn` 早已删除，探针从任何 `.tscn` 都不可达。改为在基类 `TrainingRoomScene` 用 `EnableFollowCamera` 门禁装载 `CameraFollowSelfCheck`，`GreyboxArena.tscn` 继承即自动可用；`_Process` 里会话 Tick 后推进，跑完按失败条数 `Quit`。headless 实测 `[camera-probe] === 结果: 10 项检查, 0 失败 ===`，build 0/0、test 635/635、守卫 errors=0）
> 上一版: v72  最后更新: 2026-11-30（**§40 预设行 T27**：一行数据 = 人物 + 武器 + 子弹。真表 `goblin/goblin_archer/ogre/chosen` 左键从 `Kind=data` 占位改成 `fire_projectile` + 武器 + 子弹，`player_kit` 补子弹外观 id；宿主补三处静默断点：`ContentSkillSet.BuildAll` 把**所有**技能包过工厂、`BindAssembledStats` 给所有新装配实体绑属性表（AI 感知参数）、内置镜像补 `player_kit/chosen_kit` 的 dash 行。灰盒 headless 实测怪物开火（`proj_arrow_goblin`/`proj_spit_slime`）。build 0/0、test 630/630、守卫 errors=0）
> 上一版: v71  最后更新: 2026-11-30（**§39 开火视觉收口 T35**：死弹只置死从不销毁、视图池回收路径结构失效 → 弹道末端堆积箭头「残影」；新租视图首帧从世界原点插值 → 一帧怪位置。新增 `TransientReclaimSystem`（`DeathState + Lifespan` 判死后销毁）、`ViewRegistry` 槽位记实体号用 `World.IsAlive` 复核回收、`Rent` 首帧 `NeedsSnap` 吸附；新增 `--ghost-probe`。build 0/0、test 621/621、守卫 errors=0、`[GhostProbe] liveProjectiles=0 ghostViews=0 spawnFrameOffset=0.0000 ok=True`）
> 上一版: v70  最后更新: 2026-11-30（**§38 人物选择面板 T34**：debug 面板新增「人物选择」按钮，点击实例化 2D 场景 `scenes/debug/CharacterSelectPanel.tscn`；清单来自 `CharacterSelectCatalog`（只收 Player，可玩 = 有 VariantAssembly 行），选中后写 `CharacterSelectionState` 并重启当前场景，`DungeonGameScene` / `TrainingRoomScene` 以该变体重建会话；build 0/0、test 620/620、守卫 errors=0、headless `charPanel entries=7 playable=5 selected=test_hero ok=True`）
> 上一版: v69  最后更新: 2026-11-30（**§37 射击可见性 T33**：`FireProjectileSkill` 造的子弹补 `View` + `ViewAppearance`（保留槽位 `VisualSlotIds.ProjectilePlaceholder`），宿主注册细长箭头占位外观；角色身上按 `WeaponState` 挂武器箭头。根因是子弹只有 ECS 实体、没有任何视图节点，所以"开火了但看不见"。build 0/0、test 616/616、`--click-probe bulletViews=1 ok=True`、`fireProbe ok=True`）
> 上一版: v68  最后更新: 2026-11-30（**§33.12 追加 T31**：去掉屏幕中心的相机准星，只保留系统鼠标指针；`ShowCrosshair=false` + `HideOsCursor=false`，build 0/0、test 615/615、`fireProbe ok=True`）
> 上一版: v67  最后更新: 2026-11-30（§33.13.1 面板加 git 版本号 + 去掉 IsDebugBuild 门槛，T30）
> 上一版: v67  最后更新: 2026-11-30（**§33.13.1 面板加 git 版本号 + 去掉 IsDebugBuild 门槛（T30）**：面板第四行显示当前短提交号；`ResolveGitCommit()` 解析 `.git`（目录 / worktree 的 `.git` 文件 + commondir + packed-refs）；创建条件只看 `ShowDebugPanel`；实测 `git 559ec0f`）
> 上一版: v66  最后更新: 2026-11-30（**§15.8 相机视野偏移降晕 T28**：旧实现把瞄准方向归一化后偏移恒为封顶 1.6m（死区从未生效），一次左右扫镜画面横移 3.2m、峰值 9.4 m/s ≈ 角色跑速的两倍。改为**光标世界点**输入 + **盒式死区**（屏幕中央 45% 矩形内相机不动）+ **平移限速**（4.8 m/s）；单测 D 组重写并新增 G 组 4 例，全量 615/615；相机探针 10/10）
> 上一版: v65  最后更新: 2026-11-30（§33.14 左键开火探针 `--click-probe` + 面板 `开火 casts/子弹` 计数）
> 上一版: v64  最后更新: 2026-11-30（§33.13 常驻 debug 面板：FPS + 摄像机 pitch/yaw，灰盒/训练房/正式场景自动挂载，headless 自检 `[DebugPanel]`）
> 上一版: v63  最后更新: 2026-11-30（§33.12 准星朝向箭头：HUD 角度改用相机屏幕基换算，新增 `AimScreenAngle` + 4 例单测，612/612）
> 上一版: v62  最后更新: 2026-11-30（**§33.11 数据陈旧必须大声失败**：`CharacterSession.Install()` 里「装配清单声明了模块但管线没注册」由 `GD.PushError` 改为**启动即抛** `InvalidOperationException`，消息里直接给出 `python -B tools/data_pipeline/gen_content_json.py` 修复命令。旧检出里 `data/generated/` 是旧词表 JSON（该目录不入 git），静默表现就是「人物完全不动」；实测修复前灰盒日志 `modules=Stat,Skill,...` + 7 条 ERROR，重新生成后 `modules=move_standard,aim_cursor,...`、自检 ok）
> 上一版: v61  最后更新: 2026-11-30（**§36 预设组合测试组 T22**：抽出共享整链测试台 `CombatChainRig`（两份各约 220 行的私有 `Rig` 合一，净减 222 行），新增 `PresetCombatChainTests` —— 遍历 `CharacterContentSet` 全部 12 个角色行跑「装配→扳机→子弹→飞行→命中→掉血」；远程逐项断言弹速/射程/穿透/判定半径来自数据链，近战断言 `WeaponIsMelee` 且零子弹。build 0/0、test 605/605、守卫 errors=0）
> 上一版: v60  最后更新: 2026-11-30（**§33.11 操作接入 ECS**：宿主只写一帧的 `CameraFrame`（屏幕右 / 屏幕上方，世界水平单位向量），新增 `ScreenMoveIntentSystem`（`[Module("move_standard")]`、FixedUpdate、排在 `MoveAimSystem` 之前）把「玩家输入」实体的屏幕基意图旋成世界方向；删除宿主里的 `DriveMove/DriveMoves/EnableMoveDriving/_moveDriven`。同时修三处方向缺陷：W/S 反了（`Axis` 参数次序）、「屏幕上方」误用相机 `GlobalBasis.Z`（正俯视时退化为零向量）、占位箭头/鼻子的前方是 +X 而逻辑约定是 +Z。实测 D→`(1,0,0)`、W→`(0,0,-1)`，各走 3.7m；build 0/0，test 600/600）
> 上一版: v59  最后更新: 2026-11-30（**§35 死路清理 T20**：删除 `WeaponFireSystem` / `CastSystem` / `CastQueue` / `PrimaryAttackModule` / `CastState` 与对应测试；`CastRequest` 与 `ForgeValueWorld` 迁出为独立文件；运行期开火只剩 §34 一条链路。build 0/0、test 593/593、守卫 errors=0、`fireProbe ok=True`）
> 上一版: v58  最后更新: 2026-11-30（**§34 开火链路收敛**：新增 `WeaponTriggerSystem`，把 `Trigger/FireDelay/ChargeTime` 从仅测试路径接回正式管线——写 `WeaponState.FireRequested`，由 `SkillCastSystem` 翻译成主槽施放；Auto 按住连发 / Semi 边沿单发 / Charge 松手发射生效；build 0/0、test 602/602、守卫 errors=0、`fireProbe ok=True`）
> 上一版: v57  最后更新: 2026-11-30（**§14.12.4 占位白模 = 箭头（第二轮）**：人验反馈「人物还是椭圆的」→ 玩家样式的注册键改为 `_assembly.DefinitionSlot`（与 `ViewAppearance.VisualSlotIndex` 同源，修掉潜在匹配缺陷），`BuildViewStyle` 的玩家形状改为 `Arrow`；默认形状仍 `Capsule`（子弹/特效不变）；灰盒自检口径 `arrowViews == ExpectedActors`（玩家 + 4 怪 = 5））
> 上一版: v56  最后更新: 2026-11-30（**§33.9 正式入口 T17**：`project.godot` 设 `run/main_scene=res://scenes/main/DungeonGame.tscn`，F5 直接进正式场景；不带场景参数 headless 仍出 `[DungeonGame] hero=True cells=11110 viewCells=11110`。§33.10 登记剩余债务：Props 未实体化 / 碰撞不看半径 / 子弹不撞墙 / 换图保留运行期状态）
> 上一版: v55  最后更新: 2026-11-30（**§33.8 战斗接缝 T16**：`SkillCastSystem` 的施放原点由恒 `(0,0,0)` 改为施放者 `Transform3.Position`；宿主每帧把光标世界点写进 `AimTarget`。`--fire-probe` 实测 `bullets=2 maxY=0.000 minOriginDist=440.232 ok=True`；新增 2 例原点单测，全量 597/597）
> 上一版: v54  最后更新: 2026-11-30（**§14.12.4 怪物占位白模 = 箭头**：新增 `ActorBodyShape.Arrow`（三角棱柱，箭尖朝 +X，原点同 Box/Capsule）+ `CharacterSession.RegisterEnemyPlaceholderStyles()` 按 `ActorDefinition.Kind`（Monster/Elite）给定义槽位注册箭头样式；箭头自带朝向、跳过「鼻子」，占位材质双面渲染。灰盒自检 `monsterArrows=4`；build 0/0、test 589/589、守卫 errors=0）
> 上一版: v53  最后更新: 2026-11-30（**§33.7 墙体阻挡 T15**：新增 `TileCollisionSystem`（FixedUpdate、MovementSystem 之后，只挡有 `IncomingDamage` 的角色、不挡子弹），按轴回滚 + 卡墙自愈；场景 `--wall-probe` 实测 `blocked=True distance=2.996 blockedCount=1`。**探针独立复现了 T9 的根因**（`Assemblies.Modules` 写能力位词而宿主只认模块 id，移动/瞄准/命中三组系统从未装配）；该根因已由 T9/v51 修掉，本任务验证修复后三组系统确实在管线里）
> 上一版: v52  最后更新: 2026-11-30（**§7.5.2 ⑦ 第五类摆件：陷阱**：`DungeonPropKind.Trap` 走同一条摆放管线（`TrapSalt` 独立随机流、不参与连通性检查、不进起点房），2D 画红色叉号、3D 用 `Bear Trap` 模型；顺带修掉建筑字符 `B` 与 Boss 房型字符冲突（自检把 1215 个 Boss 地板数成建筑）。实测 `--props --seeds 20` 陷阱 20.21/图、堵路 0、压门 0、陷阱在起点房 0；test 589/589）
> 上一版: v51  最后更新: 2026-11-30（**§14.10.4 走查回归 T9 根治**：`--walk` 恒 `walked=False moved=0.00m` 的根因是`characters.xlsx` 的 `Assemblies.Modules` 写的是能力位词（`Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`），而运行期按模块 id 比对（`move_standard` / `aim_cursor` / `fire_primary`），于是移动/瞄准/射击系统族整族没进管线；数据改写成模块 id + `CharacterSession` 对「清单写了但没人注册」的模块在装配期报错。实测 `TrainingRoom` / `GreyboxArena` 两个场景 `--walk` 均 `PASS walked=True moved>12m`）
> 上一版: v50  最后更新: 2026-11-30（**§7.5.2 ⑥ 房型图例 5 种 · 门格一致性自检**：`RoomCategory.Special` 的显示名改为「奖励房」，五种房型标签收敛到 `RoomLegendEntries` 单一来源；自检新增 `roomLegend=` / `doors=` / `doorMismatch=`（每扇布局门必须在图上有 Door 格且 DoorSlot 指回同一扇）。实测 `roomLegend=起始房/战斗房/奖励房/隐藏房/Boss房 doors=10 doorMismatch=0`，`--props` 奖励 10.79/图、压门 0、压非地面 0）
> 上一版: v49  最后更新: 2026-11-30（**§33 正式游戏场景 `DungeonGame.tscn`**：人物/战斗整块 `CharacterSession` 与地图 `MapTileSpawnSystem` 跑在**同一个 `World`、同一条管线**上——人物出生在离地图中心最近的 `Floor` 格、跟随相机与 HUD 由会话自建、每帧先 `Tick` 后 `_view.Sync`；`MapTileSpawnSystem` 新增按格坐标查格子的稠密索引。顺带结清三个既有缺陷（W/S 动作名不匹配 / 人物白模全透明隐身 / 视图剔除原点固定在原点）。自检 `hero=True cellKind=Floor cells=11110 viewCells=11110`）
> 上一版: v48  最后更新: 2026-11-30（**§7.5.2 ⑤ 墙圈只画一圈**：人验发现「整片背景都成了墙色」——生成器整张画布先填墙，上一版把全部墙格都画了出来。改为只画八邻域贴着房间地面的那一圈墙（`IsWallRing`），深处填充不画、露出纯黑；自检新增 `wallRing=`。实测 `walls=4839 wallRing=835 wallContrast=4.13`，build 0/0、test 580/580）
> 上一版: v47  最后更新: 2026-11-30（**§7.5.2 ⑤ 2D 地图墙圈可见性**：墙圈几何本就正确（`dungeon_check --map` 20 种子漏墙 0/20、占地圈非墙 0/264），但 `WallColor` 默认 `#21242B` 直接画在视口灰底上，肉眼几乎不可见。改为「先铺地图底色 + 墙格整格填满 + 内嵌亮边」；自检新增 `walls=` / `wallContrast=`（WCAG），实测 `walls=4839 wallContrast=3.86`，build 0 错 0 警，test 580/580）
> 上一版: v46  最后更新: 2026-11-30（**§14.12.3 灰盒升级为游戏世界入口**：`EnableFollowCamera` 门控让 `CharacterSession` 的 `TopDownCameraRig` 接管机位；4 个测试假人换成真怪物（`goblin_grunt` / `goblin_archer` / `slime_401` / `ogre_brute`），走同一条 `ActorSpawnRequest` 造人路径并吃会话内置的 `AiIntentSource`；自检 `monsters=4/4 camera=follow actors=5/5`）
> 上一版: v45  最后更新: 2026-11-30（**§14.12.2 多靶位 + 特效挂点**：高台顶 / 掩体后 / 场地东侧各一个假人（共 4 靶），4 个 `Marker3D` 挂点进 `fx_anchor` 组并开放 `FxAnchor(name)` 查询；自检 `actors=5/5 fxAnchors=4`。**如实登记**：`--walk` 走查在基类 `TrainingRoom` 上同样 `walked=False moved=0.00m`，属 main 上既有回归，另立 T9）
> 上一版: v44  最后更新: 2026-11-30（**§14.12.1 材质 / 光照基准区**：北侧 3×3 材质球（列=金属度 0/0.5/1 × 行=粗糙度 0.1/0.5/0.9，每球独立材质）+ 9 底座 + 3 块粗糙度对照板 + 补光/轮廓光/材质区聚光三盏灯；自检 `materialSpheres=9 lights=4`，`pieces=78/78`）
> 上一版: v43  最后更新: 2026-11-30（**§32 ECS 3D 地图场景**：2D 地牢网格逐格变成 ECS 实体（`MapCell` + `Transform3`），`MapTileSpawnSystem` 换图、`TileBatchView` 按格类型分桶画彩色方块，正式场景 `scenes/main/DungeonWorld.tscn`；地牢生成参数抽成 `DungeonGenerationPreset` 供 2D 面板与 3D 场景共用。实测 seed 1/2/7 均 `viewCells == cells`，截图见 §32.6）
> 上一版: v42  最后更新: 2026-11-30（**§14.12 灰盒试验场 `GreyboxArena.tscn`**：训练房只换场地——24m blockout（网格地面 / 高台 / 斜坡 / 台阶 / 立柱 / 掩体箱 / 人高标尺）+ 近 3/4 机位与掠射光；人物 / 假人 / HUD / 走查全部沿用 `TrainingRoomScene`，自检 `pieces=56/56 hero=True actors=2/2 hud=True`）
> 上一版: v41  最后更新: 2026-11-30（**§4.8.1 测试临时目录的唯一入口 `TestScratch`**：十三个 `Generated_*`/`Load_*` 用例集体 `Access to the path … denied`，真因不是路径——该环境 .NET 进程令牌缺完整性级别组（`S-1-16-*`），CLR 的**任何**写盘操作一律 `E_ACCESSDENIED`，而同机 `pwsh`/`cmd` 照常可写；`TestScratch` 逐根真写探测后再落盘，另加契约用例**读源码**禁止任何人绕过它直接调 `Path.GetTempPath`；`dotnet test` 由 13 红 → **563/563 全绿**）
> 上一版: v40  最后更新: 2026-11-30（**§31 AI 工作流技能化：god-paint 技能入口复刻**：新增 `.claude/skills/session-workflow`（规则8 M1~M6 的可执行摘要：main 唯一主干 / 每任务一个 worktree / commit → finish 测试门禁 → main 复跑 → stop → push，含 WSL 的 git 等价命令）与 `.claude/skills/drive-task`（`/drive-task <需求>`：拆 3~7 个可验收任务 → 写 `docs/tasks/BOARD.md` → 申领 → worktree → 分工实现 → DoD → 合并推送）；保留「能自动核验的不推给人、人工检验点只写最终效果」两条纪律。**刻意不搬**：god-paint 的 `hipaint-ui-reference` / `module-ui` / `device-connect` / `branch-release` 均绑定其 Android + HiPaint + `dev_*` 发版拓扑，与本工程 Godot/ECS 栈无关。纯文档改动，未编译/未跑测试（WSL 无 dotnet/pwsh））
> 上一版: v39  最后更新: 2026-11-14（**§30.7 重新生成必须真的重掷 · 房间不再是正方形**：用户两条要求「重新生成没有变化」「房间不应该是纯正方形，可以是任意形状的SDF函数」。① **种子里没有按钮**是 v5 的真缺陷 —— `seed` 只是两个滑条的纯函数，按「重新生成」等于重画同一张图；加 `_reroll` 作第三随机源，按钮必变、滑条仍可复现（旧公式 5 次按键→1 张图，新公式→5 张；真机 `regen[...]=True`）；② 房间在下游本来就只以 `RoomDraft.Cells` 的形式存在，所以「任意形状」是**加法**：`GrowIrregularShape` 在主矩形外再并 1~2 个 Box/Ellipse 副基元，墙圈/门/连通性/道具一行未改；③ 长出形状踩到的五个坑（脖子尖端 → `KeepLargestOrthogonalComponent`、残留尾巴 → `PruneDanglingCells`、用 `Bounds` 而非真实格 → `CellsBounds`、越过走廊带 → `SetClipBounds`、接缝空洞 → `SealHolesAgainst` + `SealId` 仲裁）；④ **一次量错自己的教训**：`MeasureFootprints` 拿地图坐标比布局坐标（`maxD` 恒 0、判据形同虚设），修好坐标后剩下的破圈 100% 是斜角相切 —— 与墙圈体检口径不一致所致，补 `IsDiagonalOnlyContact` 归零。200 种子 **连通性 0/200、漏墙 0/200、占地圈非墙 0/2646**、**非正方形 392/392 纯正方形 0**；测试 560/560；守卫 errors=0）
> 上一版: v38  最后更新: 2026-11-14（**§30.6 面板只留两个变量 · 房间下限 10 · 墙圈计入尺寸**：用户三条要求「右侧可变量太多了，全部改成随机无法拖动；场景大小可以设置；房间大小也是随机的吗？」「房间最小就是10格子」「如果生成是10x10的房间，实际显示计算应该加入墙壁，变成12x12，上下左右各多出1行作为墙壁」。① 面板只剩**场景大小（96）**与**融合率（50%）**两个滑条，其余全部由 `RollParams` 掷骰；② `RoomSideFloor = 10`，融合率同时抬下限与上限（10→16 / 14→22），实测融合房数 0→40/40；③ 墙圈是**结构性的**（画布先填墙、只挖 `room.Cells`），实测 `--fuse 0` 档「地板 10×10 → 占地 12×12 的房间数 = 24」、占地边长从 12 起；④ 新增验收指标「每个房间四周恰好一圈墙」（逐房间逐格八方向），200 种子 **漏墙样本 0/200、占地圈非墙 0/1523**；⑤ `tools/dungeon_check` 默认配置同步到 96×96，否则量的是装不下最小房间的老场景 ...[+299 chars]... 材料：`FreeSizeRoomDungeonPlanner.cs` / `DungeonConfig.cs` / `DungeonMap2DPanel.cs` / `tools/dungeon_check/**`）：用户打回 v3「怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制」，并给出机制口径「房间大小随机，融合率随机，如果融合率抽到了融合，则房间大小随机往可以融合的大小上靠近」。**去掉宏格**：每间房独立抽宽抽高（不要求正方形）、正交相邻直接判定、MST 连边；融合改为「按 FuseChance 掷骰 → 抽中就把房间平移贴边 → 格子并集（L 形自然长出来）」。挖出四个真缺陷：① 工具的 BuildConfig 没写 RoomSideMin/Max → 每间房恒为 4×4，且漏写 FuseChance → **融合一次都没触发过**（报告里没有指标，看不出来）；② DungeonOptions 的 RoomSideMin/Max 忘了绑默认值；③ MST 度数 ≤ 4 **不足以保证每面墙一个门**（L 形房同一罗盘方向可能有两个凹口邻居）→ Kruskal 加 wallTaken 方向约束；④ 贴边平移会撞第三间房 → 加并集包围盒冲突检查 + 连通性门限 + 重试后期收窄融合率。删除 v3 的 PointRoomDungeonPlanner.cs / RectMacroGrid.cs。验收 200 种子 **200/200**、不同边长 34 种、宽≠高 1018/1124、融合房 669；测试 560/560；守卫 errors=0）
> 上一版: v37  最后更新: 2026-11-13（**§30 自由尺寸房间 + 融合率驱动靠拢：v4 重写**：用户打回 v3「怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制」，并给出机制口径「房间大小随机，融合率随机，如果融合率抽到了融合，则房间大小随机往可以融合的大小上靠近」。**去掉宏格**：每间房独立抽宽抽高（不要求正方形）、正交相邻直接判定、MST 连边；融合改为「按 FuseChance 掷骰 → 抽中就把房间平移贴边 → 格子并集（L 形自然长出来）」。材料：`FreeSizeRoomDungeonPlanner.cs` / `RoomDraft.cs` / `RoomPlannerParts.cs` / `DungeonLayout.cs` / `DungeonMapBuilder.cs` / `RectMacroGrid.cs`。验收 200 种子 **200/200**、不同边长 34 种、宽≠高 1018/1124、融合房 669；测试 560/560；守卫 errors=0）
> 上一版: v35  最后更新: 2026-11-12（**§28 点房间地牢生成（SDF 并集 + 六步流程）：推翻 v1 全部房间算法重写**：用户判定上一版「完全失败」，钦定六步（随机房中心 → 随机房大小并外圈补墙 → 中心距 < 两边长之和 + 2 即融合 → 随机房间属性 → 随机奖励物件 → 就近连边、门开在墙中间）。三条澄清把设计从「矩形 + 生长期」整体换掉：① **形状走 SDF**（`SdfKind.Box/Ellipse`，并集 = `min`，融合 = 追加 primitive + `RecomputeBounds` + `Rasterize`），以后加形状只加一个 `SdfKind`；② **融合率控制「靠多近」而不是「融不融」**（相交必融，`RequiredClearance = round((1-fuse)*4)`）；③ **门取 SDF 边界上离目标房最近的点**（`RoomDoor.Cell` + `NearestBoundaryCell`）。**挖出并结清四类事故**：`Bounds` 是**半开区间**（`x1-x0`，写成 `+1` 会让面积/融合判据恒假且零报错）、**包围盒 ≠ 真实形状**（一律按 `room.Cells` 走，新增 `DistanceToRoom`）、**死角判据度数语义不一致**（`IsWalkable` 而非 `!= Wall`）、**重连种子取错**（改为全场单遍、以起点房中心为种子）。**布局合法 ≠ 地图可玩**——`Plan()` 内建 `Build()` + `Inspect()` 门禁，任何问题换随机分叉重试。**隐藏房退化为普通房间**，`CheckHiddenIsolation` 降为休眠诊断并移出 `Validate`。v1 `BranchDungeonPlanner`（2105 行）**删除**。验收：build 0/0、测试 **560/560**、`dungeon_check` 200 种子全部断言通过、5 档融合率 × 80 种子 = 400 图 `plan fail = 0 / map problems = 0`、守卫 `errors=0`）
> 上一版: v34  最后更新: 2026-11-12（**§14.8.1b 2D 房间独立封闭 + 贴紧概率融合**：用户否定上一版「共享一道墙」方案，改为元气骑士式「每个房间独立封闭」，并新增贴紧融合——「如果紧贴，就融合房间，可以多个房间融合」。① 墙环含四角（`0<dx<2 && 0<dz<2`），画布初始全 `Wall`、`margin` 硬下限 `WallRingCells=1`；② **间隙 0 的语义是「合并」不是「贴住」**，`N=1/2` 拓扑上无法铺通道（`N=3` 最小可行），`MinOpenGapCells=3` 为硬门，`MinRoomGap` 默认 3 / `MaxRoomGap` 4；③ 生长期 `TryFuseGeometry` 以「并集面积 == 面积和（无洞）」为唯一合法性条件，`Draft.AddFused` 原位替换、`Count` 不增长；④ **一轮静默失效**：面积判据按闭区间写 `w=x1-x0+1`，而 `Bounds` 是半开区间 → 面积判据恒假、融合永不发生且零报错，改为 `w=x1-x0` 后立刻出现 `8x4`/`4x8` 巨房间；⑤ 顺带修 `CarveWalk` 丢中段挖开（走廊格 4404→46、连通性全挂）与 owner 感知。验收：150 种子 → 房间 1213 / **融合巨房间 70** / 四项几何检查全 0 / 失败种子 0；测试 **560/560**，守卫 `errors=0`）
> 上一版: v33  最后更新: 2026-11-12（**§24.12.9 上下拖方向颠倒 + 「轴对 ≠ 方向对」**：修完转轴后用户立刻报「上下旋转颠倒了」。根因是 `dPitchRad` 的符号——本工程 `FromQuat` 是标准右手矩阵，但 `TransformPoint` 走**行向量 `v*M`**（等价转置），净效果与四元数名义方向相反，所以「绕 +X 转正角」在屏幕上倒向与直觉相反。**`[DragAxis]` 没抓到是因为 `axisGapDeg()` 对点积取了 `abs()`——只判轴、不判转向，轴对方向反照样全绿**。现增加方向判据：往下拖 `up.z` 必须为正（实测 `down.z=+0.7660 up.z=-0.7660`）。**过程记**：我第一次用手写 Python 探针"验证"了错误符号，因为探针的 `TransformPoint` 写成 `M*v` 转置形式、与工程 `v*M` 不一致——**照自己以为的公式复刻只会得到自己想要的答案**；定案靠逐行精确复刻 `math3d.h` 后重算。`--selftest-camera` **8/8** `CODE=0`，全套 `CODE=0`）
> 上一版: v30  最后更新: 2026-11-12（**§25.8 无光照模式：只保留模型/材质本身颜色**：用户要求「去掉当前场景的所有光照，只保留原始模型颜色」。落地为开关 `DungeonOptions.LightingDisabled`（默认 true）——`ApplyEnvironment` 把环境光/反射源设为 Disabled、**太阳节点从场景树移除**、所有材质改走 `ShadingModeEnum.Unshaded`（像素 = `AlbedoColor` 原值）；同一开关下发到 `GameViewOptions`，角色/准星/子弹一起关。像素验证：同一棋盘同相机，开灯 2035 种颜色，关灯 **3 种**。）
> 上一版: v29  最后更新: 2026-11-12（**§24.12.3 构建描述回归 CMakeLists**：收尾时发现 `mksteps.py` 写在 `build/` 里而 `.gitignore:164` 忽略该目录 —— 它是仓库外孤本、被我清理时删掉了；同时发现 `dbghelp.lib` / `/DEBUG` 靠往生成脚本上打补丁是无效的（`cmake -E vs_link_exe` 会重新合成 link 命令行，拼接内容被静默丢弃），二者现都放回 `CMakeLists.txt`。另修渲染端 `md.meshDraws[p.mesh]` → `[pi]`）
> 状态: v28  最后更新: 2026-11-12（**§24.12 3D 素材查看器：滚轮「最大值」+ Anne.glb 斧头/人物比例**：用户报「滚轮仍然有最大值！导致我的模型显示不全」「Anne.glb 为什么斧头这么小，人物这么巨大」。① 「滚轮有最大值」**不是灵敏度问题而是近平面裁剪**——`zNear = distance_*0.01` 跟着距离一起变大，滚到最远（`radius_*40`）时 `zNear=0.4` 而模型半径 1，整个模型 40% 被裁掉；远限抬到 `radius_*200`、`zNear` 下限压到 `1e-4`，实测 `nearGap=197.0000` `farRatio=200.00`。② 斧头/人物**不是大小不同而是两套坐标系**：`Weapon_DoubleAxe` 无 skin、父链带 `scale=100`（行列式≈1e6），`Cube.117` 有 skin、顶点已在 IBM 空间；新增 `ModelData::meshDraws` 按网格求世界矩阵，蒙皮网格默认单位阵并用 `SkinnedBindScale()` 实测比例兜底，非蒙皮网格挂在骨骼下时按行列式比折回骨骼空间，归一化基准取**蒙皮网格**尺寸，且**蒙皮标记必须单独走一趟**（否则 mesh0 的斧头在 mesh1 被标记前就下结论）。实测 `ratio=0.4425`（双刃斧占人体 44%，合理）。③ 修掉两个静默坑：`BuildMeshDraws` 曾写在 `cgltf_free` 之后（读已释放内存）、`meshDraws` 改为逐 primitive 后渲染端仍用 `p.mesh` 索引。④ **本轮最重要的发现**：`step1.bat` 只有 8 条 `cl.exe`，19 个编译单元里 `gltf_loader.cpp` 等 **11 个从未被编译**，`lib.exe` 拿旧 `.obj` 重新打包仍打印 `ALLDONE` —— 前十几轮自检白跑；现由 `build/mksteps.py` 从 `ninja -t commands` 生成，并给每条命令加 `errorlevel` 门禁。自检 **7/7**，全套 `CODE=0`）
> 状态: v31  最后更新: 2026-11-12（**§14.8.1 2D 房间被墙包住：共享边 = 一道墙 + 一个门洞**：用户报「每个房间不是全封闭的，灰色的墙理论上应该包住整个房间」。**根因不是没画墙，是墙被通道替换**——DungeonMapBuilder 第 2 步对每条链路 FillLine(..., Corridor)，而 TryLinkSegment 取的正是「两房共享墙那一列/行」，整条共享边被刷成 Corridor 色（比 Wall 亮，读作「浅灰的墙」），**8 格通道 + 1 格门，没有一格是墙**。按用户裁定修复（允许贴边、贴边共用一道墙、没贴边处必须有墙）：第 2 步整段删除、画布初填的 Wall 保留，门照旧写 Door，新增 SealLinkGaps 只在门没落墙线时补**一格**门洞。实测 7 种子：共享边非墙格 **95/95 条从「整条」降到 0**；Corridor 格数**全部归零**；DungeonMapCheck 问题数 7/7 **仍为 0**。同类经验：按「外一圈必须全 Wall」量出的 1000 个「洞」全是误报（贴边处外围是邻居自己的地板），ToArt() 打的是房型符号 c $ h B 不是 , . #）
> 状态: v27  最后更新: 2026-11-12（**§24.11 3D 素材查看器：四元数自由旋转 + 无阈值缩放 + 动画几何自检**：用户报「视角旋转有阈值！缩放有阈值。使用四元数，360 度自由旋转」与「动画有了，但模型极度扭曲」。① 相机改为**两颗四元数分开累积** `World = pitchQ * yawQ`（yaw 绕世界 +Y 只由左右拖改、pitch 绕世界 +X 只由上下拖改），`Clamp()` 只夹距离、角度一格不夹 → 旧版「pitch 夹 ±83° 拖到头就停」的阈值消失，实测 40 次 20px 上下拖 `pitchJump=[10.000..10.000]`、`tilt=1.71e-06`、`reverseDiff=3.58e-07`；复合顺序**必须是 `pitchQ * yawQ`**（另一种顺序实测把 `up.x` 推到 0.56，画面被拧歪）；② 缩放删掉 `0.125` 量子累加器——它把触控板的 `0.01` 增量**逐个丢弃**，正是阈值来源；改为按原值指数缩放（`stepRatio=2.0000`，无平台）；③ `--selftest-anim` 增加**蒙皮后顶点几何**判定（`edgeRatio≈1.0` / `nan=0` / `bboxSize`），不再只比矩阵；④ 记录三个**测试脚手架**假失败根因（`io.MouseDelta` 被 ImGui 重算、`PitchDegrees()` 非线性、可逆性基线取错位置）与 `all.bat` 的**假成功**（多行 `cl.exe` 只看最后一行返回码 → 打了 `ALLDONE` 却仍是旧二进制，本轮曾因此白跑近十轮自检）。自检 5/5，全套 `CODE=0`，守卫 `errors=0`）
> 上一版: v34  最后更新: 2026-11-12（**§27 调试自由漫游摄像机 + 启动报错根治**：用户要「Debug 摄像机，启用后自由漫游」。① `DungeonDebug.tscn` 一进场景就炸在「找不到变体 test_hero」——`BuildFromGenerated` 只读了 9 张生成表里的 4 张，`Assemblies`/`VariantAssembly`/`VisualPacks`/`CameraPacks`/`InputPacks` 从未被读、`Assemblies.Resolve` 从未被调，现在补齐；② `SkillId` 段位解码把 `1401` 算成 slot 4（百位是**零基**段号 + 地板除），改为 `serial = offset % 100` 再换算，并用 `SkillLoads.Slot` 列交叉校验；③ 「槽位非法」与「kind 未实现」两类告警从此分开，不再用一句 `skipped` 把「行丢了」说成「行在但没实现」；④ 新增 §27：`DebugCameraOptions`（数值全走 Resource）+ `DebugFreeCamera`（四态状态机）+ `--debug-camera-probe` **18 项**引擎内自检 + `--debug-camera` / F10 热切换，启用时**同时**挂起棋盘跟拍与会话随拍（否则两套相机抢 `Current`，症状是「按 W 没反应」）；⑤ 飞行数学下沉到零引擎的 `DebugFlight` 并写 11 条裸用例 —— **立刻抓到两处方向错误**（按 W 会倒退、旋转符号与 `Forward` 相反）。测试 559 → **560 全绿**，build 0/0，守卫 `new=0 existing=0 errors=0`）
> 上一版: v31 最后更新: 2026-11-12（**§24.11 3D 素材查看器：四元数自由旋转 + 无阈值缩放 + 动画几何自检**：用户报「视角旋转有阈值！缩放有阈值。使用四元数，360 度自由旋转」与「动画有了，但模型极度扭曲」。① 相机改为**两颗四元数分开累积** `World = pitchQ * yawQ`（yaw 绕世界 +Y 只由左右拖改、pitch 绕世界 +X 只由上下拖改），`Clamp()` 只夹距离、角度一格不夹 → 旧版「pitch 夹 ±83° 拖到头就停」的阈值消失，实测 40 次 20px 上下拖 `pitchJump=[10.000..10.000]`、`tilt=1.71e-06`、`reverseDiff=3.58e-07`；复合顺序**必须是 `pitchQ * yawQ`**（另一种顺序实测把 `up.x` 推到 0.56，画面被拧歪）；② 缩放删掉 `0.125` 量子累加器——它把触控板的 `0.01` 增量**逐个丢弃**，正是阈值来源；改为按原值指数缩放（`stepRatio=2.0000`，无平台）；③ `--selftest-anim` 增加**蒙皮后顶点几何**判定（`edgeRatio≈1.0` / `nan=0` / `bboxSize`），不再只比矩阵；④ 记录三个**测试脚手架**假失败根因（`io.MouseDelta` 被 ImGui 重算、`PitchDegrees()` 非线性、可逆性基线取错位置）与 `all.bat` 的**假成功**（多行 `cl.exe` 只看最后一行返回码 → 打了 `ALLDONE` 却仍是旧二进制，本轮曾因此白跑近十轮自检）。自检 5/5，全套 `CODE=0`，守卫 `errors=0`）
> 状态: v26  最后更新: 2026-11-12（**t12 冲刺静默失效结清**：`characters.xlsx/StatPacks` 里 `DashSpeedMul` / `DashDuration` **一行都没有**，而 `SkillLoads` 有 7 行 `Kind=dash` —— `DashSkill.CanCast` 的 `DurationOf(ctx) <= 0f` 恒成立，**按 Shift 永远冲不起来**，且 build/test/guard/validator 四道门全绿（`0` 同时表示「合法值」与「未配置」，红线 15）。修法三处：① `player_base` 补 `2.2 / 0.18`（生成器 + C# 镜像两边同步，parity 逐值钉住）；② 新增 `validate_dash_kit_stats`（`Kind=dash` ⇒ 使用者数值包必须有这两行且 > 0）；③ 新增 `DashLoadoutRegressionTests` 直接断言「真实装配后 CanCast 为 true 且位移 > 0」；检查数 6079 → **6102**、用例 508 → **510**。同轮踩到并修掉两个"我以为"（把 `VariantAssembly` 当使用者全集；按对象类型而非 `Kind` 扫角色）。详见 §26.9-11。
> 状态: v26  最后更新: 2026-11-12（**§24.10 3D 素材查看器：相机拖拽模式 + GPU 蒙皮 + 动画播放器**：① 用户报的「鼠标左右移动转的不是模型而是固定世界 Y」被确认为**语义错位**而非参数bug——旧实现只转 `view` 的 `yaw`，模型一格没动；现在 `CameraDragMode::SpinModel`（默认，模型绕自身轴自转）与 `Orbit`（相机公转）是**两个具名模式**，`--selftest-camera` 用两个独立视角证明 `dModelYaw`/`dCamYaw` 各自为 0.8 而另一方为 0；② 动画播放器落地（clip 下拉/播放暂停/进度/速度/循环），采样 T/R/S 三条曲线 × 24.9 的 `bindWorld` 求出 `skinMat`；③ **GPU 蒙皮踩到最硬的一个坑**：`vkCmdBindDescriptorSets(descriptorSetCount=3)` 与 `VkPipelineLayoutCreateInfo.setLayoutCount=1` 不一致，驱动读不存在的 set 1/2 → `0xC0000005`，Windows 事件日志只有 `模块 unknown / 偏移 0x0`；管线改为**三个独立 setLayout**（set0 贴图 / set1 joints / set2 矩阵）+ 池必须带 `FREE_DESCRIPTOR_SET_BIT` 且 storage 集要归还；④ 顺手堵住 `GpuModel::Upload` 里 `vkMapMemory` 返回值未检查的潜伏空指针。**自检全绿**：`--selftest-camera` / `--selftest-anim`（`matrixDelta=0.488279`）/ `--selftest-thumb`（358/358）/ `--stress 60` / `loader_test` 358/358 全部 `CODE=0`）
> 上一版: v31（**§14.8.1 3D 素材查看器：四元数自由旋转 + 无阈值缩放 + 动画几何自检**：用户报「视角旋转有阈值！缩放有阈值。使用四元数，360 度自由旋转」与「动画有了，但模型极度扭曲」。① 相机改为**两颗四元数分开累积** `World = pitchQ * yawQ`（yaw 绕世界 +Y 只由左右拖改、pitch 绕世界 +X 只由上下拖改），`Clamp()` 只夹距离、角度一格不夹 → 旧版「pitch 夹 ±83° 拖到头就停」的阈值消失，实测 40 次 20px 上下拖 `pitchJump=[10.000..10.000]`、`tilt=1.71e-06`、`reverseDiff=3.58e-07`；复合顺序**必须是 `pitchQ * yawQ`**（另一种顺序实测把 `up.x` 推到 0.56，画面被拧歪）；② 缩放删掉 `0.125` 量子累加器——它把触控板的 `0.01` 增量**逐个丢弃**，正是阈值来源；改为按原值指数缩放（`stepRatio=2.0000`，无平台）；③ `--selftest-anim` 增加**蒙皮后顶点几何**判定（`edgeRatio≈1.0` / `nan=0` / `bboxSize`），不再只比矩阵；④ 记录三个**测试脚手架**假失败根因（`io.MouseDelta` 被 ImGui 重算、`PitchDegrees()` 非线性、可逆性基线取错位置）与 `all.bat` 的**假成功**（多行 `cl.exe` 只看最后一行返回码 → 打了 `ALLDONE` 却仍是旧二进制，本轮曾因此白跑近十轮自检）。自检 5/5，全套 `CODE=0`，守卫 `errors=0`）
> 上一版: v26（**t12 冲刺静默失效结清**：`characters.xlsx/StatPacks` 里 `DashSpeedMul` / `DashDuration` **一行都没有**，而 `SkillLoads` 有 7 行 `Kind=dash` —— `DashSkill.CanCast` 的 `DurationOf(ctx) <= 0f` 恒成立，**按 Shift 永远冲不起来**，且 build/test/guard/validator 四道门全绿（`0` 同时表示「合法值」与「未配置」，红线 15）。修法三处：① `player_base` 补 `2.2 / 0.18`（生成器 + C# 镜像两边同步，parity 逐值钉住）；② 新增 `validate_dash_kit_stats`（`Kind=dash` ⇒ 使用者数值包必须有这两行且 > 0）；③ 新增 `DashLoadoutRegressionTests` 直接断言「真实装配后 CanCast 为 true 且位移 > 0」；检查数 6079 → **6102**、用例 508 → **510**。同轮踩到并修掉两个"我以为"（把 `VariantAssembly` 当使用者全集；按对象类型而非 `Kind` 扫角色）。详见 §26.9-11。
> 上一版: v26（**§24.10 3D 素材查看器：相机拖拽模式 + GPU 蒙皮 + 动画播放器**：① 用户报的「鼠标左右移动转的不是模型而是固定世界 Y」被确认为**语义错位**而非参数bug——旧实现只转 `view` 的 `yaw`，模型一格没动；现在 `CameraDragMode::SpinModel`（默认，模型绕自身轴自转）与 `Orbit`（相机公转）是**两个具名模式**，`--selftest-camera` 用两个独立视角证明 `dModelYaw`/`dCamYaw` 各自为 0.8 而另一方为 0；② 动画播放器落地（clip 下拉/播放暂停/进度/速度/循环），采样 T/R/S 三条曲线 × 24.9 的 `bindWorld` 求出 `skinMat`；③ **GPU 蒙皮踩到最硬的一个坑**：`vkCmdBindDescriptorSets(descriptorSetCount=3)` 与 `VkPipelineLayoutCreateInfo.setLayoutCount=1` 不一致，驱动读不存在的 set 1/2 → `0xC0000005`，Windows 事件日志只有 `模块 unknown / 偏移 0x0`；管线改为**三个独立 setLayout**（set0 贴图 / set1 joints / set2 矩阵）+ 池必须带 `FREE_DESCRIPTOR_SET_BIT` 且 storage 集要归还；④ 顺手堵住 `GpuModel::Upload` 里 `vkMapMemory` 返回值未检查的潜伏空指针。**自检全绿**：`--selftest-camera` / `--selftest-anim`（`matrixDelta=0.488279`）/ `--selftest-thumb`（358/358）/ `--stress 60` / `loader_test` 358/358 全部 `CODE=0`）
> 上上版: v25（**t11 枚举族「登记了却没校验」根治 + 元检查防复发**：① `SkillLoads.Kind` 的表头写着 `enum:SkillKind`，`ENUMS` 却漏登记 `dash`、且 `validate_skillloads` **从没对这一列调用过 `as_enum`** —— 校验器一路 `OK: 5380` 全绿的原因不是「白名单写错」，而是**那句话压根没被读过**（红线 14，与 t10 的 `ShotCooldown` 表头同形）；运行期症状沉默：未知 Kind 落成 `NullSkill`、只进 `skipped`，表现是「这个槽按下去没反应」；② 顺带扫出 `StatId`（`ENUMS` 里恒为空表、真实白名单是另一份 `STAT_IDS`、且成功路径从未被计数）与 `TagTier`（确走运行期绑定器另一条路径，公开登记替代路径）；③ **新增元检查 `check_enum_wiring`**：用 `ast` 数 `as_enum` 调用点（不用 grep）+ 验证对应表本次真的被读到（只查前者会得到永远为真的假检查）+ 两条台账双向反查防腐烂 + 「`enum:` 列必须落到真的被验证过的族」反向兜底，扫描口径写进代码注释；④ 三条变异自证全实跑（正向/反向/孤儿），每次先过 `ast.parse()` 语法闸门 —— **崩溃不是报错**；检查数 5380 → **6079**；⑤ 同轮发现不实现：`player_base` 缺 `DashSpeedMul`/`DashDuration` 两行 → `player_hero` 冲刺永不生效且不报错（红线 15，已报排期，**已于 t12 结清**）。详见 §26.9-7）
> 上一版: v22（**退出期 RID 泄漏根治：`PackedScene.Pack` 是复制不是收养 —— 模板节点打包后必须 `Free()`**；训练房与 DungeonDebug 两个场景全部零泄漏）
> 上一版: v20（**§14.10 训练房验收：假人转正为 ECS 实体 + 按秒回放走查（PASS/FAIL/INCONCLUSIVE 三态）+ 八个「不报错只表现不对」的失效根治（补：HUD 扇形三角化静默丢块 → 改走 CanvasItemAddTriangleArray；`AddModule` 返回值误当「装没装上」判据 → 改问 `HasModule`）**；意图采集与速度积分改为声明式模块，MovementSystem 补 [Module] 后「清单装了实际没装」在装配期即抛错）＋ **§15.4.1 技能行三件套补齐**（怪物与旧版角色左键从 `NullSkill` 永不开火 → 真 `FireProjectileSkill` + 武器行 + 子弹，新增 `WeaponOfActor` 统一入口与回归用例）
> 上一版: v19（§25 3D 方砖关卡：统一 6m 方砖 + 中房占屏 200% 取景）
> 上一版: v18（P1~P4 文档/数据一致性修复：§15.5「代码 0 行」的真实前提 + §15.6 数量订正；§4.1 `data/generated/` 不存在、禁令属将来规则的现状口径；§14.5 `progression.xlsx` 不存在、地牢真源今天就是 `DungeonOptions`；`characters.xlsx` 补齐 3 个镜像独有角色使双向 parity 归零）  维护规则: 每个任务完成后**就地覆盖更新**本文件（SOP 见 `docs/rules/07-definition-of-done.md`），禁止另建 `ARCHITECTURE_v2.md`
> 上一版: v18（§14.11 3D 铺砖层：2D 网格 → MultiMesh 批量铺装 + 表驱动换模型 + 尺度基数归一人物；§15.8 相机跟随手感：临界阻尼弹簧 + 鼠标方向可调偏移；§14.10 训练房 3D 测试场景；§17.11 「抽象没贯彻到底」全面体检 + 契约硬规则；§17.10.1 全部先跑白模：`ModelPath` 一律留空、占位路径清零；§17.10 模型属性收敛为唯一入口 `VisualPack`；§7.5.2 2D 自绘图随窗口缩放；§24 素材查看器 UI 改 DockSpace 停靠布局；§23 本地化中文名真源 `l10n.xlsx`；§14.8 调参面板 SpinBox→可左右拖动滑块；§14.9 物件随机生成 + 2D 图例带色；§4.3.1 数值包跨层约束 + §7.5.1 窗口视口配置）
> 读取顺序: 本文件 → 相关章节 → `docs/rules/01~07` → 如有代码再读对应源文件

> **给第一个读到这里的人（人或 AI agent）：** 这是本工程的**唯一**架构真源。工程已从「空壳」进入 **ECS 骨架落地**阶段：`scripts/core/`（基础件 + ECS 内核）、`scripts/host/`（引擎边界）、`scripts/actor|spawn/`（首批系统族）、`tests/`（63 用例）、`native/`（GDExtension 骨架）均已建立；`data/`（Excel 数据层）仍待落地。各节仍按**四段式**写：`现状 / 目标 / 约束 / 下一步`。看到「待落地」不代表没想清楚，而是**已定好形状、只等第一个任务去填**。
>
> **ECS 的形状不在本文件里。** 实体/组件/系统/查询/命令缓冲/一帧阶段的**全部约定**见 [ECS.md](ECS.md)（七条判定 J1~J7、组件规范、内核 API、帧顺序、引擎边界、性能路线）。本文件的职责是**登记边界与汇总**：§2.2 分层、§2.3 引擎边界、§3.2 接口清单、§6.2 战斗顺序怎么落在 ECS 上、§13 ECS 落地汇总。**两者冲突时以 ECS.md 为准并回来改本文件。**
>
> **三条硬原则：** ① **数据驱动**——数值来自 Excel → 生成物，代码里不许出现数值字面量（规则4）；② **抽象先行**——先有接口和扩展点，再写实现，禁止复制粘贴式实现（规则5、规则7）；③ **文档即契约**——任务改动了架构形状就**就地覆盖**对应章节（规则3）。
>
> **怎么读这份文件**（按任务类型的完整路由见 `docs/rules/07-definition-of-done.md` §8.2）：
> - 读全局：§0 → §11 变更日志 → §12 待办
> - 写数值/数据：§4 §5；写战斗/技能：§2 §3 §6；写渲染/特效：§7 §9
> - 写 UI：§8；写工具链：§4 §1；做性能优化：§9 §2

> **维护者必读（GS006 判定规则，已与 `tools/check_architecture.ps1` 对齐）：**
> ① **时间戳**：守卫取**正文前 40 行内、自上而下遇到的第一个** `YYYY-MM-DD` 作为「最后更新」，并允许其它日期存在。所以改**文件头第一行那个 `最后更新:`** 即可，它靠在最前面就一定是首选；但**不要把任何日期写进它前面的行**（第 1~3 行），否则会被误取。
> ② **变更日志标题**：接受 `## 变更日志`、`## 11. 变更日志`、`## 11、变更日志` 等写法（守卫用正则匹配，编号前缀可有可无，分隔符支持 `.` `,` `)` `、`）。本文件统一用带编号的 `## 11. 变更日志`，与 §0~§10、§12 保持一致。
> ③ **改法**：用 Edit 就地改对应章节，**不要**整篇重写（会覆盖掉同时进行的改动）。
> ④ **唯一真源**：以上两条以 `tools/check_architecture.ps1` 的实际实现为准，本文与 `docs/rules/07-definition-of-done.md` §5.4/§5.5 只做说明；两者不一致时改文档去对齐脚本。
>
> 本文件任何章节的「下一步」都不是承诺，而是当前最优排期；按实际情况改并留日志。

## 0. 一页速览（TL;DR）

| 项目 | 内容 |
|---|---|
| 2026-11-30 | v62 | **数据陈旧必须大声失败（§33.11 追加）** | 用户报「人物完全不动」。根因不是代码：`data/generated/characters.json` 是旧生成物（该目录不入 git），`Assemblies.Modules` 仍是能力位词 `Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`，移动/瞄准/输入系统族整族没注册；`Install()` 只打一行 `GD.PushError` 就带着半套系统继续跑。改为**缺模块直接抛** `InvalidOperationException`，消息写明「旧生成物」这一最常见原因与重新生成命令，把「玩法坏掉」变成「起不来 + 怎么修」。实测：修复前灰盒日志 `modules=Stat,Skill,...` + 7 条 ERROR 后照常运行；`python -B tools/data_pipeline/gen_content_json.py` 重新生成后 `modules=move_standard,aim_cursor,...`、自检 ok | `scripts/host/CharacterSession.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v59 | **死路清理：删掉「武器自己开火」的第二条链路（§35，T20）** | T19 把节奏接回技能路径后，`WeaponFireSystem` / `CastSystem` / `CastQueue` / `PrimaryAttackModule` / `CastState` 在运行期已无构造点，仅测试或彼此引用。① 删除 5 个类型与 `WeaponFireSystemTests`（7 例）；`CastRequest` 迁到 `scripts/combat/CastRequest.cs`（工厂 API 入参，去掉无用的 `Toward`），`ForgeValueWorld` 从 `CastSystem.cs` 迁到 `scripts/combat/ForgeValueWorld.cs`（`ContentSpawner` / `WeaponValues` / `FireProjectileSkill` 仍在用）；② `CombatFactoryTests` 删除 2 个 CastSystem 用例、Rig 去掉队列；`ContentPlayLoopTests` 改为直调 `EcsObjectFactory.TryCast`；③ 文档中「已删除系统仍是现行链路」的表述改为 `WeaponTriggerSystem`，历史设计段（§17.4/§17.5/§26.4/§26.5）加注「T20 更新」。实测 build 0/0、test **593/593**、守卫 errors=0、`fireProbe ok=True casts=2`；代码检索死类型仅剩 2 处历史说明注释。 | `scripts/combat/CastSystem.cs`、`CastQueue.cs`、`WeaponFireSystem.cs`、`scripts/skill/PrimaryAttackModule.cs`、`scripts/combat/CombatComponents.cs`、`scripts/combat/CastRequest.cs`、`scripts/combat/ForgeValueWorld.cs`、`scripts/combat/ForgeRules.cs`、`scripts/combat/WeaponValues.cs`、`scripts/combat/Factory/{CapabilitySets,IObjectFactory}.cs`、`scripts/skill/WeaponTriggerSystem.cs`、`tests/Combat/WeaponFireSystemTests.cs`、`tests/Content/{Factory/CombatFactoryTests,Data/ContentPlayLoopTests}.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v58 | **开火链路收敛：Trigger/FireDelay/ChargeTime 接回技能路径（§34，T19）** | 用户问「开火是人物动作，触发 weapon 的开火实现，现在是这个流程嘛？」——查证：正式场景只走技能路径，武器三列只有仅测试使用的 `WeaponFireSystem` 在读。① 新增 `WeaponTriggerSystem`（Update、`[UpdateBefore(SkillCastSystem)]`、模块 `fire_primary`）：读 `WeaponContract` + `WeaponState`/`ActorIntent`，经 `WeaponFireRules.Evaluate` 写 `WeaponState.FireRequested`，并成为冷却/蓄力/弹药的唯一写入方；② `SkillCastSystem` 在授权时把主槽并入本帧 pressed；③ `CombatPipelinePlan.FireModuleSystems` 登记新系统（六个缺一不可），无内容源时与 `ProjectileMotionSystem` 同列缺件；④ 明确不做：Burst 仍单发（表无列）、Hold 无持续结算。实测 build 0/0、test **602/602**（新增 5 例）、守卫 errors=0、`fireProbe ok=True casts=2`。 | `scripts/skill/WeaponTriggerSystem.cs`、`scripts/skill/SkillCastSystem.cs`、`scripts/combat/CombatComponents.cs`、`scripts/combat/CombatPipelinePlan.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/WeaponTriggerSystemTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 工程名 | BiuBiuOrigin（`config/name="BiuBiuOrigin"`，C# 程序集 `BiuBiuOrigin`） |
| 引擎 | Godot **4.7.2.stable.mono**（`~/bin/godot`），.NET SDK **10.0.405**（`~/.dotnet/dotnet`），`net10.0`；均已在 Ubuntu 24.04 实测可用 |
| 渲染 | `Forward Plus`（Forward+）；当前 Ubuntu 24.04 走默认 **Vulkan**，`project.godot` 仍保留历史 Windows 驱动覆盖 `d3d12`（迁移待统一） |
| 物理 | `Jolt Physics`（`physics/3d/physics_engine`） |
| 玩法类型 | 3D 俯视角射击肉鸽（Roguelike / 割草），手感和打击感优先 |
| 美术风格 | Stylized Low-Poly Toybox（参考 *Go-Go Town!*） |
| 运行时架构 | **数据导向 ECS**（自研 `Game.Core.Ecs`）：archetype 列式存储 + `unmanaged` 组件 + `SystemBase` 系统族 + 帧末命令提交。**形状真源是 [ECS.md](ECS.md)**，本文只做汇总与边界登记 |
| 主语言 | **C#**（全部游戏逻辑），命名空间 7 层：`Game.Core/Data/Combat/Actor/Skill/UI/Native`（ECS 内核在 `Game.Core.Ecs`，引擎边界在 `Game.Host`） |
| 性能语言 | **C++ GDExtension**，位于 `native/`，仅用于热路径 / 渲染 / 引擎能力扩展 |
| 脚本例外 | **GDScript 仅在 UI 层**（`scripts/ui/**`）允许，其余全项目禁止（规则1，守卫 GS001） |
| 数值真源 | **Excel `.xlsx`** → `tools/data_pipeline/` → `data/generated/`（`.tres` + index JSON）；运行期只读生成物 |
| 内容分层 | **词条 = `(StatId, +Value)` 是唯一原子效果**；局外人物 / 遗物 / 局内升级 / 装备只是词条的组装。真源见 [CONTENT_LAYERS.md](CONTENT_LAYERS.md)；四系统的表在 `data/excel/progression.xlsx` |
| 架构守卫 | `tools/check_architecture.ps1`（检查项 GS001~GS007）+ `tools/check_all.ps1`（四步一键：build ×2 → 守卫 → 测试 → 200-seed 地牢性质校验）。**两者均为遗留 PowerShell 脚本**；pwsh 7.7.1 已装可启动，但脚本按 Windows 路径/基线口径匹配，Linux 上会把 `tools/probes/**`、`tools/asset_viewer2/**` 等白名单误判为违规（2026-12-11 实测 `new=315 / errors=72`），暂不能作为合并门禁，且尚无 bash 等价入口 |
| 目录骨架 | `scripts/ scenes/ data/ shaders/ native/ addons/ tools/ tests/ docs/` |
| 完成定义 | 6 步检查表见 `docs/rules/07-definition-of-done.md`，最后一步必是**覆盖更新本文件** |
| 开发期工具 | `tools/asset_viewer/` **素材快查看器**：独立 Win32 exe（CMake+MSVC+D3D11/D2D，**零第三方依赖**），双击扫全量 371 个 `.glb`/`.fbx` 看缩略图与动画，**不进游戏**（见 §16） |
| 当前阶段 | **v7：ECS 骨架 + 房间/地牢 + 角色抽象 + 素材查看器 + 基础物件抽象 + 第一个可玩人物均已落地**：① 基础物件抽象（武器/子弹/怪物同源 `ObjectArchetype` + 熔炉组合 + `combat.xlsx` + 零分配铸造工厂）；② 第一个可玩人物 `test_hero`（标准 + 三个纯数据变体：重甲/敏捷/幸运）——WASD 移动、鼠标左键瞄准射击、真子弹生成与命中、HUD 全量数值显示；人物 = 「数值包 + 技能包 + 模块集合」的 ECS 拼接，换变体只改 `characters.xlsx` 一行（0 行 C# 改动）；③ 素材查看器全量 371/371 验收通过。素材层当前为 Box 白模（用户已确认先白模后换资源）；五槽技能中仅左键为真实现，其余四槽仍是占位 |

**一句话**：C# 写逻辑、Excel 出数值、C++ 兜性能、GDScript 只碰 UI、每个任务收工就回来改这份文件。

---

## 1. 工程结构（目录树 + 每个目录的职责 + 谁可以写）

### 1.1 现状（2026-11-03，ECS 骨架落地后）

**已落地**（可直接 `dotnet build` / `dotnet test` / 跑冒烟场景）：

```text
biu-biu-origin/
├── project.godot                          # 引擎配置（mono/Jolt；Windows 驱动覆盖 d3d12 为历史配置，Ubuntu 走默认 Vulkan）
├── BiuBiuOrigin.csproj                    # ★手工建立（引擎 --build-solutions 在本机不落盘）
├── nuget.config                           # ★离线源（Linux：/home/qiansenwei/opt/godot-4.7.2-mono/Godot_v4.7.2-stable_mono_linux_x86_64/GodotSharp/Tools/nupkgs）
├── config/architecture-rules.json         # 守卫配置
├── scripts/
│   ├── core/                              # 界面无关基础件（零 Godot 依赖）
│   │   ├── Events/ Handles/ Pool/ Random/ # 事件总线 / ActorHandle / 对象池 / 确定性随机
│   │   └── ecs/                           # ★ECS 内核（Game.Core.Ecs）
│   │       ├── World.cs Archetype.cs Entity.cs Query.cs
│   │       ├── CommandBuffer.cs SystemBase.cs SystemPipeline.cs
│   │       ├── TypeSet.cs EntityIndex.cs ComponentTypeRegistry.cs
│   │       ├── attributes/                # [Identity] [UpdateInGroup] [UpdateAfter] [UpdateBefore]
│   │       └── components/OfficialComponents.cs  # 11 个官方组件
│   ├── host/                              # ★唯一允许 using Godot 的游戏层（Game.Host）
│   │   ├── WorldHostOptions.cs            # [GlobalClass] Resource：全部可调数值
│   │   ├── FixedFramePipeline.cs          # 一帧七阶段（ECS.md §6 的唯一落地处）
│   │   ├── HostEventQueue.cs              # 帧内缓冲 → 帧末统一派发
│   │   ├── CommandFlushSystem.cs          # 本帧唯一结构化变更点
│   │   ├── ViewRegistry.cs                # 视图池（实体 → Node3D）
│   │   └── bridge/{TransformBridge,VisualBridge}.cs
│   ├── actor/                             # 系统族：Movement / Lifetime
│   └── spawn/                             # 系统族：SpawnDirector + SpawnSettings + ViewModel
├── tests/                                 # ★63 用例（不依赖 Godot 的进程里跑）
│   ├── Kernel/ Layering/ Determinism/ Allocation/
│   └── BiuBiuOrigin.Tests.csproj
├── native/                                # C++ GDExtension（godot-cpp master + 锁 hash）
│   ├── gdextension/ include/ src/ build/
│   └── README.md                          # 构建复现步骤
├── addons/biu_biu_native/                 # GDExtension 产物（DLL + .gdextension）
└── tools/{check_architecture.ps1, check_all.ps1, env.ps1}
```

**仍待落地**：`data/excel/`（Excel 唯一真源）、`data/generated/`、`tools/data_pipeline/`、`scripts/combat/`、`scripts/skill/`、`scripts/ui/`、`shaders/`。

> ⚠ **`BiuBiuOrigin.csproj` 必须手维护**：本机 Godot `--headless --build-solutions` 不写 `.csproj`/`.sln`。已建立的关键配置是 `DefaultItemExcludes` 排除 `.godot/**` 与 `tests/**`——否则 MSBuild 产物 `*.AssemblyInfo.cs` 会被 glob 二次编译，报 CS0579「特性重复」。改动此文件后务必跑一次 `dotnet build` 验证。

### 1.2 目标目录树（v1 约定，任务可增补，但必须回写本节）

```text
biu-biu-origin/
├── project.godot                    # 只由 Lead / 明确的引擎配置任务修改
├── BiuBiuOrigin.csproj              # Godot 自动生成的 .csproj（由 engine 生成；不手改、不手删）
├── AGENTS.md                        # 给 agent 的启动契约（Lead 维护）
├── config/
│   └── architecture-rules.json      # ★ 守卫配置：allowGDScript / ignore / 数值白名单 / 分层（唯一放行渠道）
├── docs/
│   ├── architecture/
│   │   ├── ARCHITECTURE.md          # 本文（架构唯一真源，就地覆盖）
│   │   └── .guard-baseline.json     # 守卫基线，由 check_architecture.ps1 -UpdateBaseline 生成
│   ├── rules/                       # 01~07 规则正文
│   ├── guides/                      # 操作型指南（怎么加一张表、怎么建 native 模块…）
│   └── prompts/                     # 任务提示词模板
├── scripts/                         # ★ C# 唯一主根（namespace Game.*）
│   ├── core/                        # Game.Core    基础件：接口、事件总线、对象池、随机、数学
│   ├── data/                        # Game.Data    配置源、Resource 定义、存档、schema
│   ├── combat/                      # Game.Combat  伤害结算、命中、状态效果
│   ├── actor/                       # Game.Actor   Actor 表现体、移动、生命周期
│   ├── skill/                       # Game.Skill   技能装配与释放
│   ├── spawn/                       # Game.Spawn  刷怪、波次、房间生成（肉鸽骨架）
│   └── ui/                          # Game.UI      ★ 唯一允许 .gd 的目录
├── scenes/                          # 场景（.tscn / .tres 场景资源）；挂 C# 脚本
├── data/
│   ├── excel/                       # ★ 数值唯一真源（.xlsx），人工/策划编辑
│   └── generated/                   # ★ 构建期生成物（.tres + index JSON），禁止手改
├── shaders/                         # gdshader（命名 <feature>_<pass>.gdshader）
├── native/                          # ★ C++ GDExtension（唯一允许 C++ 的根）
│   ├── gdextension/
│   │   ├── gdextension_interface.h
│   │   └── libgodot-cpp/            # git submodule，godot-cpp 分支 4.7
│   ├── src/                         # .cpp 实现
│   ├── include/                     # .h/.hpp 公开头
│   └── build/                       # CMake 构建产物（gitignore）
├── addons/                          # 编辑器插件与第三方（biu_biu_editor/, biu_biu_native/）
├── tools/                           # ★ 构建期工具（不进游戏运行时）
│   ├── data_pipeline/               # Python：Excel → data/generated/
│   ├── check_architecture.ps1       # 架构守卫（GS001~GS007）
│   ├── env.ps1                      # 环境探测
│   └── probes/                      # 一次性探针脚本（允许 GDScript 的例外区）
└── tests/                           # 测试工程与测试数据
```

### 1.3 每个目录的职责 / 所有者 / 准入规则

| 目录 | 职责 | 语言 | 谁可以写 | 禁写 |
|---|---|---|---|---|
| 2026-12-02 | v124 | **敌人受击无敌帧归零，修快速武器「吞子弹」（T137）** | 用户「pistol_101 打 boss，boss 受击两次，还有一发穿过去了」。根因：`pistol_101` FireInterval 0.12s，`ogre_base` 的 `HurtInvulnTime=0.3s`，`HitDetectionSystem` 把无敌目标整颗排除出候选集，每 0.3s 只结算 1 发，其余子弹穿过。按用户选择「所有敌人无敌归零」：`characters.xlsx/StatPacks` 的 goblin/goblin_archer/ogre/slime/slime_bomb + `combat.xlsx/StatPacks` 的 goblin_shaman/slime_401/402/403 共 9 个敌方包 `HurtInvulnTime=0`；玩家与可选角色保留 0.4~0.8s。内置镜像 `CharacterContentSet.BuildBuiltinV1` 与 3 个生成器同步，校验器 9806 项、`gen_content_json.py --check` exit 0。测试：重写 3 处旧无敌帧用例（玩家仍挡/敌人各结算），新增 `RapidPistol_EveryShotSettles_OnBoss`（10 发 ≥9 发结算，旧实现约 4 发）。build 0/0、test 803/803、守卫 errors=0。详见 §60 |
| 2026-12-02 | v123 | **数值包固定面：角色/怪物每包覆盖 StatId 全集（T129）** | 用户「将数值包内容作为通用固定项，这样就可以按照角色来调整数值」。① `complete_statpacks.py`：从 `StatId.cs` 解析 57 项固定面（排除 `None`/`Reserved*`），幂等 append 缺失行（Base 倍率 `*Mul`/`CritMultiplier` → 1.0，差量层一律 0——差量层补 1.0 会叠成 2×），并把 Base 层倍率 0 收敛修复为 1.0。② `validate_content_xlsx.py` 新增 `check_statpack_surface`：每包报一条缺项；原「倍率不得为 0」规则改为仅 Base 层生效。③ 迁移 303→798 行（+495、修复 17），既有行逐值不变；生成物 2 份同步、编辑器 `--selftest` 六项全绿；build/test/守卫见任务回报。详见 §4.3.2 |
| 2026-11-06 | v9 | **标签分层：逻辑功能层 / 标识层** | **新增 §20 标签分层**：标签拆成两层 —— `Logic`（决定玩法行为，代码消费，加之前先想规则）与 `Identity`（不做判定，只做归属/吸引/主题匹配，随手加）。① **表**：`Tags` 表新增 `Tier` 列；标识层 6 轴（Loot / Attract / Faction / Theme / Aura / Craft）共 22 个标签，tag 40 → 62。② **道具互相吸引**：`Attract` 轴是**可叠加**轴，被吸物与吸引源各挂自己的类型，交集非空即被吸引 —— **代码不认识具体名字，C# 0 行改动**就能加一种新磁铁。③ **硬约束（机器保证）**：标识标签 `BitMask` 必须 -1（否则进配方字 = 偷偷影响玩法）、`Group` 必须 `None`（否则产出能力位），由校验器 `check_tag_tiers` + `ContentBinder` 双向把关；`TagGroup` 词表新增 `None` 成员。④ **运行期 API**：`TierOf / TagsOfTier / TierMask` + `TagFamilies.TierOf(axis)`。⑤ **踩坑**：`TagId` 只允许单段 `tag.<名>`，`tag.loot.ammo` 非法 → 统一扁平写法 —— `tag.loot_ammo`；`ObjectBitMatrix.Mask(row, tag)` 第二参是 **tag 下标**不是 word；62 个 tag 已跨两个 word，印证「轴索引不受 BitMask 32 位上限约束」。**测试 354 → 358 全绿**（TagFamilyTests 11 → 15 条），校验 3258 → 3540 项，守卫 error 0。| `data/excel/combat.xlsx`、`scripts/core/Content/TagFamily.cs`、`scripts/core/Content/ObjectBitMatrix.cs`、`scripts/data/Content/ContentBinder.cs`、`tools/data_pipeline/migrate_tag_tiers.py`、`tools/data_pipeline/gen_combat_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`tools/data_pipeline/README.md`、`tests/Content/Data/TagFamilyTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-06 | v8 | **标签轴（TagFamily）：以轴为范围索引内容** | **新增 §19 标签轴**：给所有内容挂上「轴」这一层索引坐标系 —— 物体是点、标签是坐标值、轴是坐标系。① **表**：`Tags` 表新增 `Family` 列（10 轴：Kind / WeaponKind / ProjectileKind / Element / Ability / Trigger / Rarity / Race / Role / Effect），tag 17 → 40。② **互斥性由轴决定**：`Ability` **刻意不互斥**（穿透+弹跳+分裂叠在一颗弹上，正是 ECS 组合的主战场）；`Race` 是**分层轴**（祖先 `tag.humanoid` ⊃ 具体 `tag.goblin`），于是「对人形增伤」能打到哥布林。③ **运行期**：`ContentRules` 新增 `FamilyOf / TagsOfFamily / FamilyMask / PackMask`，「命中某轴任一标签」= **一次按位与**，不认识任何具体 tag 名。④ **约束**：`Family` 只做索引、**不改变能力位**（能力位仍只看 `Group`），故标签重构不碰工厂判定；绑定器对认不出的轴名**当场报错**而非静默落 None。⑤ **修两个静默失效**：校验器按**列号**取 `BitMask`（插列后全部读成 -1 → 30 条错），改为按**字段名**取；生成器 `TAGS` 的 `BitMask` 曾全 -1，重跑覆盖 `combat.xlsx` 清零了 bit 0~15，已写回并给出回填脚本。**测试 219 → 354 全绿**（新增 11 条 `TagFamilyTests`），守卫 error 0。| `data/excel/combat.xlsx`、`scripts/core/Content/TagFamily.cs`、`scripts/core/Content/ObjectBitMatrix.cs`、`scripts/data/Content/ContentBinder.cs`、`tools/data_pipeline/gen_combat_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`tools/data_pipeline/fix_tag_bitmasks.py`、`tools/data_pipeline/migrate_tags_multiaxis.py`、`tests/Content/Data/TagFamilyTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| `scripts/core/` | 零依赖基础件：接口、事件、池、随机 | C# | 任意任务；**接口改动必须回写第 3 节** | Godot API 重度使用（core 应可脱离 Node 测试） |
| `scripts/data/` | 配置读取、生成物加载、存档、schema 校验 | C# | 数据类任务 | 数值字面量（全部来自生成物） |
| `scripts/combat/` | 命中、伤害修正、结算、状态 | C# | 战斗类任务 | 直接操作 UI/输入 |
| `scripts/actor/` | Actor 表现体、移动驱动、可视化描述 | C# | 角色类任务 | 直接读 Excel（必须走 `IConfigSource`） |
| `scripts/skill/` | 技能装配、目标选取、释放时序 | C# | 技能类任务 | 复制粘贴战斗逻辑（必须调用 Combat） |
| `scripts/spawn/` | 刷怪、波次、房间/关卡生成 | C# | 肉鸽流程类任务 | 硬编码出怪表 |
| `scripts/ui/` | HUD、菜单、提示 | **C# 优先，允许 .gd** | UI 类任务 | 引用 `Game.Combat/Actor/Skill/Spawn`、`Native.`（GS004） |
| `scenes/` | 场景与预制体 | `.tscn` | 任意任务 | 挂 `.gd` 脚本（规则1） |
| `data/excel/` | 数值真源 | `.xlsx` | 数值/策划任务 | 手改生成物替代真源 |
| `data/generated/` | 生成物 | `.tres` / `.json` | **只有 `tools/data_pipeline/`** | 人工编辑（会被覆盖） |
| `shaders/` | 着色器 | `.gdshader` | 渲染/特效任务 | 硬编码 uniform 值（应由 `.tres` 喂） |
| `native/` | GDExtension 实现 | C++ | native 类任务（GS003 强制） | 放 C#/GDScript |
| `addons/` | 编辑器插件/第三方 | 混合 | 编辑器工具任务 | 业务逻辑常驻 |
| `tools/` | 构建期脚本（不进游戏） | PS1/Python | 工具链任务 | 被游戏运行时引用 |
| `tests/` | 测试 | C# | 任意任务 | 依赖具体场景才能跑 |
| `config/` | 守卫配置与项目级常量 | JSON | 工具链/Lead 任务 | 业务逻辑 |
| `docs/` | 规则、架构、指南 | Markdown | **任意任务（架构章节就地覆盖）** | 另建 `ARCHITECTURE_v2.md` |

### 1.4 约束

- **`.cs` 必须全部在 `scripts/` 下**，程序集/命名空间以 `Game.` 开头（GS007）。其他目录出现 `Game.*` 编译单元会被记为分层告警。
- **C++ 只能在 `native/`**（GS003，error 级）。
- `data/generated/` 与 `data/excel/` 是**真源 + 派生物**的配对，生成物不得手工编辑、不得作为 PR 的实质内容。
- `.godot/`、`obj/`、`bin/`、`native/build/`、`native/gdextension/libgodot-cpp/` 一律 gitignore。

### 1.5 下一步

| # | 动作 | 归属 |
|---|---|---|
| 1 | 建空目录 + `.gitkeep`：`scripts/{core,data,combat,actor,skill,spawn,ui}`、`scenes/`、`data/{excel,generated}`、`shaders/`、`tests/` | 第一个落地任务 |
| 2 | 首次 `dotnet build` 生成 `BiuBiuOrigin.csproj`，确认以 `scripts/` 为编译根 | 第一个 C# 任务 |
| 3 | 目录一旦新增/改名，**立刻回写本节表格** | 改动者本人 |

---

## 2. 分层与依赖规则（允许的依赖方向箭头图 + 禁止的反向依赖）

### 2.1 现状

无任何代码，因此无违规。守卫 GS003/GS004/GS007 已设计好检查点，等代码出现后开始生效。

### 2.2 目标：六层单向依赖

```text
                ┌──────────────────────────────────────────────┐
     (表现/入口) │  scenes/  .tscn  ──────────┐                  │
                │  scripts/spawn  (Game.Spawn)│                 │
                │  scripts/skill  (Game.Skill)│                 │
                │  scripts/ui     (Game.UI)   │                 │
                └─────────────┬───────────────┘                 │
                              │ 只允许向下                        │
                              ▼                                   │
                ┌──────────────────────────────┐                 │
                │  scripts/actor (Game.Actor)  │                 │
                └──────────────┬───────────────┘                 │
                               ▼                                  │
                ┌──────────────────────────────┐                 │
                │  scripts/combat (Game.Combat)│                 │
                └──────────────┬───────────────┘                 │
                               ▼                                  │
                ┌──────────────────────────────┐                 │
                │  scripts/data  (Game.Data)   │                 │
                └──────────────┬───────────────┘                 │
                               ▼                                  │
                ┌──────────────────────────────┐                 │
                │  scripts/core  (Game.Core)   │  ← 零业务依赖    │
                └──────────────────────────────┘                 │
                               ▲                                  │
                               │ 仅通过 Game.Core 中登记的        │
                               │ 接口 + Game.Native 门面调用      │
                ┌──────────────┴───────────────┐                 │
                │  native/  (Game.Native)      │                 │
                │  C++ GDExtension             │                 │
                └──────────────────────────────┘                 │
                                                                │
                    图例：A ──▶ B 表示「A 可以 using B」。         │
                    反向箭头 = 违规。                            │
                └──────────────────────────────────────────────┘
```

简化成一条链（与任务描述一致）：

```text
Native ─▶ Combat ─▶ Actor ─▶ Data ─▶ Core        （向下单向）
UI / Skill / Spawn ──(只向下)──▶ Actor / Combat / Data / Core
```

> 说明：`Game.Native` 是 C++ 侧暴露的门面（如 `Native.CombatSolver`），**只有 `Game.Combat` 允许 `using Game.Native`**，其余层必须经 Combat 的接口转调。这保证「下沉 C++」时可以只改一处。

### 2.3 允许 / 禁止矩阵

| 行（使用方） \ 列（被使用方） | `Game.Core` | `Game.Data` | `Game.Combat` | `Game.Actor` | `Game.Skill` | `Game.Spawn` | `Game.UI` | `Game.Native` |
|---|---|---|---|---|---|---|---|---|
| `Game.Core` | — | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| `Game.Data` | ✅ | — | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |
| `Game.Combat` | ✅ | ✅ | — | ❌ | ❌ | ❌ | ❌ | ✅（唯一） |
| `Game.Actor` | ✅ | ✅ | ✅ | — | ❌ | ❌ | ❌ | ❌ |
| `Game.Skill` | ✅ | ✅ | ✅ | ✅ | — | ❌ | ❌ | ❌ |
| `Game.Spawn` | ✅ | ✅ | ✅ | ✅ | ✅ | — | ❌ | ❌ |
| `Game.UI` | ✅（只读接口） | ✅（只读 DTO） | ❌ | ❌ | ❌ | ❌ | — | ❌ |
| `Game.Native` | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | — |
| **`Game.Host`** | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅（唯二） |
| **`Game.Core.Ecs`** | ✅ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |

> **`Game.Core.Content`（2026-11-06 新增，`scripts/core/Content/`）是 `Game.Core` 的子命名空间**，
> 与 `Game.Core.Ecs` 同级：**谁都可以用它**（`Game.Data` / `Game.Combat` / `Game.Actor` / UI 只读视图），
> 它自己只依赖 `Game.Core`（`StatId`/`DamageType`/`TeamId`/`IRandomProvider`）与 `Game.Core.Actors`（`StatPackageIds`）。
> 因此 `Game.Data` 读 Excel 绑出 `ObjectArchetype`/`WeaponContract` 是**合法方向**（Data → Core），
> 而 `Game.Combat` 铸造时也只读这些契约、**不反向依赖 Game.Data**（契约全在 Core，工厂吃 `ContentIndex`）。
> 这也解释了为什么 `tests/` 能在无引擎进程里直接测「Excel → 契约 → 铸造」整条链（§17.6）。

**两条 ECS 专属硬约束（`Game.Host` 与 `Game.Core.Ecs`，2026-11-03 定稿）：**

1. **`Game.Host`（`scripts/host/**`）是唯一允许 `using Godot` 的 ECS 边界。** 它可以依赖所有游戏层，但没有别的层可以依赖它——业务系统一律不接受 `Node`/`Resource`/`Vector3` 参数，只接受普通 C# 值对象（数值由宿主从 `WorldHostOptions` 读出后注入，见 §13.3）。守卫 GS007 的白名单里 `Game.Host` 单独放行 `Godot`。
2. **`Game.Core.Ecs` 是 `Game.Core` 的子命名空间，不得依赖任何业务命名空间。** 它同时也是「不含引擎类型」的：内核里只有 `System.Numerics.Vector3/Quaternion`，测试工程因此可以在**不加载 Godot 的进程**里跑（`tests/` 用 `<Compile Include="..\scripts\core\**\*.cs">` 而不是 `ProjectReference`，正是为了绕开 GodotSharp 的运行时依赖）。
3. `Game.Native` 的左下角全部为 ❌，但 ECS 批量求解器（§9.4）是「Core 登记接口 → Host 注入实现 → Native 提供加速」的翻转依赖，**不是** Core 直连 Native。

### 2.4 禁止的反向依赖与典型违规

| 违规 | 例子 | 守卫 | 正确做法 |
|---|---|---|---|
| 2026-12-02 | v129 | **群潮流程：三条时间曲线 + 离屏环带生成 + 数值成长 + 2D 模拟（T123–T127）** | 用户要「吸血鬼幸存者类」的持续群潮：① 新 `config/horde.json`（`spawnRatePerSecond` / `maxAlive` / `powerMul` 三条关键帧曲线 + 屏外/进屏半径 + 怪物权重池），纯 C# `HordeRules`/`PiecewiseCurve` 严格解析与插值；② `HordeSpawnSystem` 在玩家所在房间的可走格、距玩家 ≥ 屏外半径处按预算生成，`maxAlive` 封顶时清零预算，同种子同序列；③ `HordeChaseSystem` 解决「AI 视距 3.5~14m 而出生点 28m 外」导致的站桩；④ 新 `StatScale` 组件（Capability.Health）把难度倍率接到装配期 HP、开火/近战伤害、MoveAim 移速；⑤ 群潮出生移除 `View` 保留 `ViewAppearance`，`HordeViewGateSystem` 进屏补回；⑥ `HordeSim2D.tscn` 绿点玩家/红点怪（大小与红度随 power）+ `--horde-probe` 600s 固定步长探针。实测 `[HordeProbe]` t=0/180/360/540/600 → alive=0/34/63/90/99、power=1.00/1.30/1.76/2.24/2.40，全 `ok=True`；build 0/0、test 810/810、守卫 errors=0。详见 §61 | `config/horde.json`、`scripts/core/Horde/**`、`scripts/spawn/Horde/**`、`scripts/actor/StatScale.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/actor/MoveAimSystem.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/MeleeArcSystem.cs`、`scripts/combat/Factory/CapabilitySets.cs`、`scripts/combat/Factory/CapabilityAssembler.cs`、`scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/HordeSim2DScene.cs`、`scenes/debug/HordeSim2D.tscn`、`tests/Horde/**`、`docs/architecture/ECS.md`、`docs/tasks/BOARD.md`、`docs/tasks/ARCHIVE.md`、`docs/architecture/ARCHITECTURE.md` |
| UI 依赖逻辑层 | `scripts/ui/hud.cs` 里 `using Game.Combat` | **GS004**（warning） | UI 只吃 `Core` 里定义的只读视图接口 / `Data` 的 DTO |
| UI 直连 native | `scripts/ui/hud.gd` 里 `Native.xxx` | **GS004** | 通过 UI 自己的适配层拿已算好的结果 |
| Core 反向依赖 | `Game.Core` 里 `using Game.Data` | 人工评审 | 把共享类型下沉进 Core |
| Combat 依赖表现 | Combat 里 `GetNode<Node3D>()`、播放粒子 | 规则7 评审 | Combat 只发事件（`DamageApplied`），由 Actor/表现层订阅 |
| Actor 直读 Excel | `FileAccess.Open("res://data/excel/...")` | 人工评审 | 必须经 `IConfigSource` |
| 逻辑散进 .tscn 脚本 | 场景里挂 `.gd` 当逻辑 | **GS001**（error） | 挂 `.cs` |

> **GS004 的实际判据**（来自 `config/architecture-rules.json` + `check_architecture.ps1`）：
> `scripts/ui/**` 内允许 `using Game.Core` / `using Game.Data`（只读视图与 DTO），
> 禁止出现 `Native.` 以及 `Game.Combat` / `Game.Actor` / `Game.Skill` / `Game.Spawn` 的引用。

### 2.5 约束

- 依赖方向是**编译期硬约束**：一旦发现要反向，说明抽象位置错了，**挪接口到 `Game.Core`**，不要加 `InternalsVisibleTo` 之类的后门。
- 跨层通信优先用事件，而不是回调引用（见 6.5）。事件类型定义在 `Game.Core`。
- `Game.Core` 不得 `using Godot` 的核心逻辑类（`Node`、`Node3D` 等）——它要能在纯 .NET 测试里跑。
- **`Game.Host` 不得反向被业务层引用**：业务系统若发现自己「需要一个 Node」，说明该职责属于表现层（桥接器），把数据留在组件里、让宿主去读。这条是从「ECS 内核必须零引擎依赖」推出来的必然结论，不是额外约束。

### 2.6 下一步

1. ~~第一个 C# 任务落 `scripts/core/`~~ ✅ 已完成（`Game.Core` + `Game.Core.Ecs` + `Game.Host` 三层都已落地）。
2. ~~在 `config/architecture-rules.json` 里把分层白名单固化（GS007 使用）~~ ✅ 已固化，守卫 0 违规。
3. 出现第一个「需要反向依赖」的真实需求时，**先回写本节 + 第 3 节接口表**，再写实现。
4. **下一步**：`scripts/combat/` 落地时，确认它会同时依赖 `Game.Actor`（读 Transform）与 `Game.Core.Ecs`（发命令），并回写本矩阵新增一行。

---

## 3. 核心抽象与接口清单

### 3.1 现状

**全部未落地**（0 个接口存在）。本节是权威清单：新增接口必须登记在此，附职责/实现者/任务。

### 3.2 接口清单（v1）

> **权威来源**：方法签名以 `docs/rules/03-abstract-first.md` §4.1 与 §4.1.1 为准，本节是它的**下游镜像**。
> 两处不一致时：**改本节去对齐 03**，不要反过来改 03；改签名 = 架构变更，须走 Lead 仲裁。
> 下表 `签名（v1）` 列就是实现时要逐字对齐的契约。

| 接口名 | 职责 | 签名（v1） | 声明位置 | 实现位置 | 实现者（计划） | 已落地? |
|---|---|---|---|---|---|---|
| `IDamageable` | 接受伤害 | `bool TryApplyDamage(in DamageEvent dmg)` | `Game.Combat`<br>`scripts/combat/` | `Game.Actor`<br>`scripts/actor/` | `Actor`、`DestructibleProp` | ❌ 未落地 |
| `IAttacker` | 发起伤害（通常与 `IDamageable` 不同主体） | `DamageEvent BuildDamage(IStatProvider src, in DamageSpec spec)` | `Game.Combat`<br>`scripts/combat/` | `Game.Actor`<br>`scripts/actor/` | `Actor`、`Turret` | ❌ 未落地 |
| `IDamageModifier` | 在结算管线中改伤害 | `void Modify(ref DamageEvent dmg, DamagePhase phase)` | `Game.Combat`<br>`scripts/combat/` | `Game.Combat`、`Game.Skill`<br>`scripts/combat/`、`scripts/skill/` | 词条/护甲/暴击/元素 | ❌ 未落地 |
| `IActor` | 可被瞄准的东西，**夺舍的唯一写入口** | `IActor Handle { get; }`<br>`IStatProvider Stats { get; }`<br>`IVisualDescriptor Visual { get; }`<br>`TeamId Team { get; }`<br>`bool IsAlive { get; }`<br>`bool TryApplyTakeover(in TakeoverSpec spec)` | `Game.Actor`<br>`scripts/actor/` | `Game.Actor`<br>`scripts/actor/` | `Actor`（`Node3D` 表现体 + 纯逻辑壳） | ❌ 未落地 |
| `ISkill` | 一段可释放的技能逻辑（**纯数据契约**：`Id`/`Cooldown`/`TargetRule`/`EffectRef`） | `SkillId Id { get; }`<br>`bool CanCast(in SkillContext ctx)`<br>`SkillCastResult Cast(in SkillContext ctx)`<br>`void Tick(float dt, in SkillContext ctx)` | **`Game.Data`**<br>`scripts/data/` | `Game.Skill`<br>`scripts/skill/` | `SkillRuntime`、`SoulHarvestSkill` | ❌ 未落地 |
| `ISkillTarget` | 技能作用对象句柄 | `SkillTargetKind Kind { get; }`<br>`bool TryResolve<T>(out T target)` | **`Game.Data`**<br>`scripts/data/` | `Game.Skill`<br>`scripts/skill/` | `SelfTarget`、`ActorTarget`、`AreaTarget` | ❌ 未落地 |
| **`ISkillCaster`** | 技能持有、预检、释放与替换的唯一入口；Actor 承载，驱动逻辑在 `scripts/skill/`。技能列表的**受控替换通路**（装备/天赋/夺舍都走这里，不许直接改 `_skills`） | `IReadOnlyList<ISkill> Skills { get; }`<br>`bool CanCast(SkillId id)`<br>`bool TryCast(SkillId id, in SkillContext ctx)`<br>`void TickSkills(float dt, in SkillContext ctx)`<br>`bool TryReplaceSkills(IReadOnlyList<ISkill> skills)` | **`Game.Data`**<br>`scripts/data/` | `Game.Skill`<br>`scripts/skill/` | `Actor`（实现类在 `scripts/actor/`，驱动逻辑在 `scripts/skill/`） | ❌ 未落地（✅ 签名已定稿，见 03 §4.1 仲裁要点 C） |
| `IMovementDriver` | 移动输入 → 速度解算（可替换：地面/飞行/追击/被夺舍） | `Vector3 Resolve(Vector3 desired, float dt)` | `Game.Actor`<br>`scripts/actor/` | `Game.Actor`、`Game.Spawn`<br>`scripts/actor/`、`scripts/spawn/` | `PlayerInputDriver`、`ChaseDriver`、`KnockbackDriver` | ❌ 未落地 |
| `IProjectile` | 子弹生命周期钩子 | `void OnSpawn(ProjectileDef def, ImpactContext ctx)`<br>`void OnHit(IActor victim, in HitInfo hit)`<br>`void OnExpire()` | `Game.Combat`<br>`scripts/combat/` | `Game.Combat`<br>`scripts/combat/` | `BulletEntity`、`HitscanShot` | ❌ 未落地 |
| `IStatProvider` | **数值包的唯一对外读口** | `StatPackage Current { get; }`<br>`float Get(StatId id)`<br>`StatPackage GetLayer(StatLayer layer, string slotId = "")`<br>`IReadOnlyList<ISkill> Skills { get; }`<br>`event Action<StatLayerId> LayersChanged` | `Game.Data`<br>`scripts/data/` | `Game.Actor`<br>`scripts/actor/` | `Actor`、`EquipmentSlot`、`BuffStack` | ❌ 未落地 |
| `IConfigSource` | 生成物加载与版本校验 | `T Get<T>(string table, string key) where T : Resource`<br>`IReadOnlyList<string> Ids(string table)`<br>`int SchemaVersion(string table)` | `Game.Data`<br>`scripts/data/` | `Game.Data`<br>`scripts/data/` | `GeneratedConfigSource` | ❌ 未落地 |
| **`IVisualDescriptor`** | **外观描述符（正式接口）**：换装/换外观的唯一通道，渲染层不感知「画的是玩家还是怪物」 | `CharacterDef Def { get; }`<br>`ProjectileDef ProjectileStyle { get; }`<br>`EffectDef MuzzleFx { get; }`<br>`float Scale { get; }`<br>`void ApplySlot(int slot, CharacterDef overrideDef)`<br>`void ResetAll()` | `Game.Actor`<br>`scripts/actor/` | `Game.Actor`<br>`scripts/actor/` | `ActorVisualDescriptor` | ❌ 未落地 |
| `IRandomProvider` | 可播种随机（决定论回放） | `int NextInt(int minInc, int maxExc)`<br>`float NextFloat()`<br>`IRandomProvider Fork(int salt)` | `Game.Core`<br>`scripts/core/` | `Game.Core`<br>`scripts/core/` | `DeterministicRandom`（xorshift，`Fork`/`ForkFromCurrent` 双语义） | ✅ 已落地 `scripts/core/Random/` |
| `IBuildStep` | 构建期流水线步骤（导入脚本内部契约） | `string Name { get; }`<br>`BuildResult Run(BuildContext ctx)` | `Game.Data`<br>`scripts/data/` | `Game.Data`、`tools/data_pipeline/` | 各 pipeline 步骤 | ❌ 未落地 |

> **v1 仲裁结论（2026-11-03）：**
> - **`IVisualDescriptor` 已从候选转为正式接口**。它是「夺舍」等外观替换玩法的抽象基石：`IActor` 持有它、渲染层只消费它，因此**新增一种外观 = 0 个代码文件**（规则7）。职责边界守死：只描述外观（模型/配色/尺寸/挂点/子弹样式/枪口特效），**不持有**数值、技能、阵营、生命值；唯一写入口是 `ApplySlot`/`ResetAll`，由 `IActor.TryApplyTakeover` 调用。
> - **`ISkill` / `ISkillTarget` 的声明下沉到 `Game.Data`**，实现留在 `scripts/skill/`。原因：`IStatProvider.Skills` 的类型是 `IReadOnlyList<ISkill>`，而 `IStatProvider` 声明在 `Game.Data`；若 `ISkill` 声明在 `Game.Skill`，则 `Game.Data` 必须 `using Game.Skill` → 违反 §2.3 分层矩阵。**纪律**：`ISkill` 签名里不得出现任何引擎 `Node` 或表现类型。
> - **`IActor.TryApplyTakeover(in TakeoverSpec spec) : bool`**：夺舍可能失败（目标不可夺、免疫、已在进行中），用 `TryXxx` + `bool` 而非抛异常，与项目 `Is/Try` 风格一致。
> - **`ApplySlot` 的槽位改用 `int` 号段** `ApplySlot(int slot, CharacterDef overrideDef)`：原 `VisualSlot` 枚举在 T248 随死代码删除，运行期实际使用 `ViewAppearance.VisualSlotIndex`（int）；`CharacterDef` 仍是 Excel 生成物、可在编译期校验。

#### `ISkillCaster` 归属（Lead 仲裁 #6 已收口，不再是缺口）

> **历史**：`docs/rules/03-abstract-first.md` §3.2.3 的代码样例里 `Actor` 声明实现 `ISkillCaster`，但早期 03 §4.1 全集表里没有它，属**悬空接口**。
> **现状**：已由 design-writer 在 **03 §4.1 作为第 15 个正式接口定义**（含仲裁要点 C），本表签名与之逐字一致，**正式定义以 03 §4.1 为准**。
> **与 ARCH 早期草案的差异**：① 新增 `CanCast` 做预检，与 `TryCast` 拆成「先问后放」，与 `IActor.TryApplyTakeover` 同一范式；② 逐个 `TickSkill(id, dt)` 改为批量 `TickSkills(dt)`，避免每帧 N 次虚调用 + N 次冷却表查找；③ 新增 `TryReplaceSkills` 作为技能列表的**受控替换通路口**——否则装备/天赋模块会直接改 `_skills`，绕过夺舍造成「Base 层是怪物、技能是玩家」的不一致态。
> **两通路纪律**：`IActor.TryApplyTakeover` 内部改 `_skills` = 夺舍专用的四者同事务替换；`ISkillCaster.TryReplaceSkills` = 非夺舍的技能增删，**夺舍中一律返回 false**。外部模块永远不得用后者做半套替换。

**建议但未定编号的候选接口**（由各任务决定是否落地，落地后移入上表）：

| 候选 | 可能职责 | 备注 |
|---|---|---|
| `IEffectSpawner` | 特效请求入口（白闪/粒子统一入口） | 见 6.5、7.4 |
| `ISaveable` | 存档参与方 | 见 4.7 存档契约 |

### 3.2.0 ECS 侧已落地类型（`Game.Core.Ecs` / `Game.Host`，2026-11-03）

> 这些是**运行时骨架**的契约，不与上面的玩法层接口混列。形状细节见 [ECS.md](ECS.md) §5。

| 类型 | 职责 | 关键签名 | 位置 | 已落地? |
|---|---|---|---|---|
| `World` | 原型集合 + 实体索引 + 组件存储的唯一持有者 | `Create<T>(in T)` / `Destroy(Entity)` / `Query<T0,T1>()` / `CommandBuffer Commands` / `WorldStats Stats` | `scripts/core/ecs/World.cs` | ✅ |
| `Entity` | **句柄**（值类型 `{Index, Generation}`），不是对象 | `IsAlive` / `IsNone` / `static Entity None` | `Entity.cs` | ✅ |
| `Query` | 创建时匹配原型、**增量纳入新建原型**、稳态零分配遍历 | `ForEach<T0,T1>(in ISpanAction<T0,T1>)` / `Count` / `With<T>()` / `Without<T>()` | `Query.cs` | ✅ |
| `CommandBuffer` | 帧内收集结构化变更，帧末按写入顺序一次性提交 | `CreateDeferred(IReadOnlyList<ComponentType>)` / `Set<T>(Entity, in T)` / `Destroy(Entity)` / `Flush()` / `PendingCount` | `CommandBuffer.cs` | ✅ |
| `SystemBase` | 系统唯一基类（读 `World`、实现 `OnExecute(dt)`） | `abstract void OnExecute(float dt)` / `virtual string Name` | `SystemBase.cs` | ✅ |
| `SystemPipeline` | 按 `[UpdateInGroup]`/`[UpdateAfter]`/`[UpdateBefore]` 拓扑排序后分组执行 | `ExecuteGroup(UpdateGroup, float dt)` / `SystemAt(int)` | `SystemPipeline.cs` | ✅ |
| `ISpanAction<T0..T3>` | **零分配**的 chunk 级遍历回调（拿 `Span<T>` 直改内存） | `void Execute(Span<T0>, Span<T1>, int count)` | `SpanIteration.cs` | ✅ |
| `TypeSet` / `ComponentTypeRegistry` | 组件签名与注册表（签名必须规范唯一，见 §13.5） | `TypeSet.ContainsAll(in TypeSet)` / `Register<T>()` | `TypeSet.cs` | ✅ |
| `FixedFramePipeline` | **一帧七阶段的唯一落地处**（宿主侧） | `Tick(double frameDeltaSeconds, float timeScale)` / `LastPhases` | `scripts/host/FixedFramePipeline.cs` | ✅ |
| `WorldHostOptions` | 宿主全部可调数值的 `[GlobalClass] Resource`（Excel 落地前的合法载体） | `[Export]` 字段 + `Validate()` | `scripts/host/WorldHostOptions.cs` | ✅ |
| `HostEventQueue` | 帧内缓冲事件、帧末统一 `EventBus.Publish` | `Enqueue(in T)` / `DispatchAll(EventBus)` | `scripts/host/HostEventQueue.cs` | ✅ |
| `ViewRegistry` | 实体 → `Node3D` 的视图池（ECS 侧只存 `View.Slot` 这个 int） | `Rent(...)` / `Return(int)` / `SyncTransform(...)` | `scripts/host/ViewRegistry.cs` | ✅ |

> **`HostEventQueue` 为什么在 Host 而不在 Core**：`EventBus.Publish` 是**同步立即派发**——core 不该知道「帧边界」这个概念。而 ECS.md §6 要求「Flush 之后、视图桥之前」统一派发，这是**宿主的时间图职责**。所以「帧内排队的容器」放 Host，「事件总线本身」留 Core。**Lead 裁决，改动需先回写本节。**

### 3.2.1 声明位置 vs 实现位置（为什么分两列）

| 概念 | 放哪 | 判据 |
|---|---|---|
| **声明位置**（interface 定义在哪个命名空间） | 依赖它的**最底层** | 下层不能用上层类型，所以声明必须在「所有使用方都能看到」的层 |
| **实现位置**（class 文件放在哪个目录） | 业务归属层 | 实现体是具体业务，放它所属的层 |

例：`ISkill` 声明在 `Game.Data`（因为 `IStatProvider.Skills` 的类型是 `IReadOnlyList<ISkill>`，而 `IStatProvider` 在 Data），实现 `SkillRuntime` 在 `scripts/skill/`（因为它是技能业务）。
**判定口诀：声明看「谁最底层要用」，实现看「这是谁的业务」。**

> **声明位置的唯一真源**是 `docs/rules/03-abstract-first.md` §4.1.2。改声明位置 = 架构变更，必须同步回写本节 §2.3 矩阵 + §3.2 表 + 03 文档，走 Lead 仲裁。
> **禁止的捷径**：用 `InternalsVisibleTo`、把接口复制一份到上层、或在 `Game.Data` 里 `using Game.Skill`。

### 3.3 抽象层次约定（与规则5 一致）

| 场景 | 用什么 | 理由 |
|---|---|---|
| 跨模块能力契约 | C# `interface` | 可 mock、可多实现、可 default method 演进 |
| 共享字段 + 少量公共实现 | `abstract class` | 仅在确有多态基类需求时使用，**继承深度 ≤ 2** |
| 纯数据 | `sealed record struct` / `sealed record` | 值语义，零 GC 友好，肉鸽快照/回放必需 |
| 可变行为组合 | `interface` + 组合（Composition） | 肉鸽海量组合，深继承会爆炸 |
| 数据定义（配置） | `Resource`（`[GlobalClass]`，`[Tool]`） | 可在检查器可视化编辑（规则4） |
| 引擎层扩展 | GDExtension 注册的 `ClassDB` 类型 | 只在 `native/` |

### 3.4 约束

- **先查表再动手**：新任务开工先读本节，能复用就复用，不能复用的新接口**必须**登记进 3.2，并在任务 PR/汇报里说明。
- 接口放 `Game.Core`，除非它依赖特定层数据（那就放该层，全名写在表里）。
- 接口方法演进用 C# 默认接口方法（`default`）而不是改所有实现（规则7 兼容性）。
- 接口一旦被 ≥2 个模块使用，**禁止**在下游层再定义同名同义接口（复制粘贴式抽象）。

### 3.5 下一步

1. 第一个 Combat 任务先落 `IDamageable` + `IAttacker` + `IDamageModifier` 三件套（同一任务的「抽象先行」环节）。
2. 第一个 Data 任务落 `IConfigSource` + `IStatProvider`。
3. 每次落地把上表「已落地?」改成 ✅ 并填任务名 —— 这是 07 文档第 ⑥ 步的强制项。

---

## 4. 数据流与管线（Excel → 导入脚本 → 生成物 → 运行时 → 存档）

### 4.1 现状

**已落地**：`data/excel/characters.xlsx`（Actors / StatPacks / **Skills** / SkillLoads / CameraPacks + `_Meta`）、
`data/excel/combat.xlsx`（Weapons / Effects / Projectiles / ArtPacks + `_Meta`）与
`data/excel/progression.xlsx`（Affixes / Options + `_Meta`）；
`tools/data_pipeline/` 下已有 `validate_content_xlsx.py`（构建期校验器）与三个表生成器。

~~**仍缺**：`data/generated/` 及 xlsx → 生成物的转换器。~~ → **2026-11-12（t13）已补**：
`tools/data_pipeline/gen_content_json.py` 产出 `data/generated/{characters,combat}.json`，
`Game.Data.GeneratedContentSet` 是它的运行期唯一入口。**序列化格式、加载时机、缺文件/版本不符的语义
写在 §4.10（ADR）**，本节只描述现状。

> ⚠️ **目录口径**：`data/generated/` **不入 git**（`.gitignore` 第 45 行），因此干净检出后它**不存在**，
> 必须先跑一次生成器：`python3 -B tools/data_pipeline/gen_content_json.py`（当前 Ubuntu 的 `python3` 缺 openpyxl，迁移待补）。
> 加载器对「文件不存在」的策略是**抛中文异常**，不是静默空内容（§4.10 D4）。
> **（2026-11-12 t13 订正）** 上一条「不存在」已过期，但**「禁止手改 `data/generated/`」从今天起是真规则**。
> 今天的真实链路有两条、且共用同一批注册方法（不是两套管线，见 §4.10.3）：
> **① 运行期**：`data/excel/*.xlsx` → `gen_content_json.py` → `data/generated/*.json` → `GeneratedContentSet`；
> **② 测试兜底**：`CharacterContentSet.BuildBuiltinV1()`（C# 内置副本，**禁止**被 `scripts/host/**` 调用）。
> 「表 ↔ 镜像」的一致性仍由双向回归用例钉住（`CharacterXlsxParityTests`），改表不同步镜像会直接红；
> 新增的 `GeneratedContentTests` 再把「生成物 ↔ 内置副本」钉一遍，于是三条腿互相证伪。

#### 4.1.1 「表 = 运行时」的证据链（2026-11-05 补强）

数据驱动最危险的不是"没做"，而是**看起来做了、实际没接上**。本工程用两条链证明真源真的生效：

| 链路 | 证据 | 注入验证 |
|---|---|---|
| **战斗内容**（combat.xlsx） | `tests/Content/Data/ContentBinderTests` 用 `XlsxReader` **直接解析真表**并断言运行期对象 | 是（改表 → 断言失败） |
| **角色内容**（characters.xlsx） | `tests/Characters/CharacterXlsxParityTests` 打开真表，与内置副本**逐字段、逐数值**比对 | **是**（改 `player_base.Hp` → 精确报出「预期 120、实际 999」） |

> ⚠️ **历史教训（必须记住）**：在这两组用例之前，`CharacterContentRegressionTests` 的注释声称"与
> characters.xlsx 逐行对应"，但它**从不打开 xlsx**，比对的是 C# 常量与 C# 常量。
> 它与 C# 自己完全自洽，因此永远不可能失败 —— 这类"假守护"比没有测试更危险，
> 因为它会让人以为已经安全。**任何声称守护跨层一致性的用例，必须真的触碰另一层；否则不算数。**
>
> 该组用例已改为只声称"内置副本自身自洽"，并显式声明不能证明什么。

**边界不变**：运行期代码仍然**不得**读取 `.xlsx`（§4.8）；`XlsxReader` 只存在于测试工程，
它是 CI 里的尺子，不是运行时依赖。

### 4.2 目标数据流全图

```text
┌─────────────────────── 设计期（人 / Excel） ────────────────────────┐
│                                                                     │
│  data/excel/*.xlsx   ← 按【主题】分文件；一个文件内一张表 = 一个 Sheet │
│    characters.xlsx   → Sheets: Characters / Status                  │
│    combat.xlsx       → Sheets: Weapons / Projectiles / Skills        │
│    presentation.xlsx → Sheets: Effects / Triggers                   │
│    progression.xlsx  → Sheets: Growth / Formula / Waves / Loot       │
│                                                                     │
│  统一约定（每个 Sheet 都相同）：                                      │
│    ├─ Sheet 名 = 表名（Characters/Weapons/Projectiles/Effects/       │
│    │            Skills/Triggers/Status/Growth/Formula/Waves/Loot）    │
│    ├─ 第1行: 字段名 CamelCase（= C# 属性名）                         │
│    ├─ 第2行: 类型 int/float/string/bool/color/resource/curve/enum…   │
│    ├─ 第3行: 中文显示名（编辑器内展示用）                             │
│    └─ 第4行: 备注 / 取值域 / 外键说明                                │
└────────────────────────────┬────────────────────────────────────────┘
                             │  （唯一真源，禁止在代码里写死数值）
                             ▼
                 ╔═══════════════════════════════╗
                 ║ 校验点 ①  表结构校验           ║  tools/data_pipeline/
                 ║ - 表头非空、类型合法、重名      ║  校验失败 → 中断构建，
                 ║ - 报错格式：表名/行/列/期望/实际 ║  中文错误信息
                 ╚═══════════════╤═══════════════╝
                                 ▼
                 ╔═══════════════════════════════╗
                 ║ 校验点 ②  字段级校验           ║
                 ║ - 必填、范围、枚举值存在        ║
                 ║ - 颜色格式 #RRGGBB / Color      ║
                 ║ - 曲线/资源的 res:// 路径可达   ║
                 ╚═══════════════╤═══════════════╝
                                 ▼
                 ╔═══════════════════════════════╗
                 ║ 校验点 ③  跨表外键校验          ║
                 ║ - Characters.weaponIds → Weapons.id ║
                 ║ - Skills.effectId → Effects.id  ║
                 ║ - 缺失外键 = 构建失败           ║
                 ╚═══════════════╤═══════════════╝
                                 ▼
                 ╔═══════════════════════════════╗
                 ║ 校验点 ④  schema 版本一致性     ║
                 ║ - 每张表写 schema_version       ║
                 ║ - 与 pipeline 期望版本不符即报错 ║
                 ╚═══════════════╤═══════════════╝
                                 ▼
┌────────────────── 生成期（tools/data_pipeline/，Python） ──────────┐
│  data/generated/                                                    │
│  ├── characters/<id>.tres     ← CharacterDef : Resource             │
│  ├── weapons/<id>.tres        ← WeaponDef : Resource                │
│  ├── projectiles/<id>.tres    ← ProjectileDef : Resource            │
│  ├── effects/<id>.tres        ← EffectDef : Resource                │
│  ├── skills/<id>.tres         ← SkillDef : Resource                 │
│  └── index/<table>.json       ← { schemaVersion, entries:{id:path} } │
│                                  （启动期一次加载，供 id 查询）       │
└────────────────────────────┬────────────────────────────────────────┘
                             ▼
                 ╔═══════════════════════════════╗
                 ║ 校验点 ⑤  生成物自检           ║
                 ║ - .tres 可被 Godot 解析          ║
                 ║ - index 条目数 == .tres 文件数   ║
                 ║ - 无孤儿文件 / 无重复 id         ║
                 ╚═══════════════╤═══════════════╝
                                 ▼
┌──────────────────────── 运行期（C#） ──────────────────────────────┐
│  GeneratedConfigSource : IConfigSource                             │
│    - 启动时加载 index/*.json，校验 schemaVersion                    │
│    - 懒加载 .tres（ResourceLoader.Load<T>）                        │
│    - 版本不符 → 中文报错并停止（不许静默降级）                      │
│          │                                                          │
│          ▼                                                          │
│  运行时实例（可变副本）                                              │
│    ActorRuntime  ── 由 CharacterDef + StatPackage 构造               │
│    WeaponRuntime ── 由 WeaponDef 构造                                │
│          │                                                          │
│          ▼  数值变化只走 StatPackage（值语义，见第 5 节）            │
│  SaveService  → user://saves/<slot>.json                            │
│    { saveVersion, seed, runState, actors[{defId, statSnapshot,…}] } │
└────────────────────────────────────────────────────────────────────┘
```

### 4.3 Excel 文件组织（v1 统一口径，不得随意新增文件）

**规则：按主题分文件，一个文件内一张表 = 一个 Sheet，Sheet 名 = 表名。**

| Excel 文件 | 主题 | 内含 Sheet（表名） | 主要读者 | 谁维护 |
|---|---|---|---|---|
| `data/excel/characters.xlsx` | 角色本体 | `Actors`、`StatPacks`、`Skills`、`SkillLoads`、`CameraPacks` | 策划 / 角色任务 | 数值任务 |
| `data/excel/combat.xlsx` | 战斗玩法 | `Weapons`、`Projectiles`、`Effects`、`ArtPacks` | 战斗 / 技能任务 | 战斗任务 |
| `data/excel/progression.xlsx` | 成长与流程 | `Affixes`、`Options` | 肉鸽流程任务 | 数据任务 |

**新增一张表怎么办（唯一合法路径）：**
1. 先判断它属于哪个主题 → 加进对应 `.xlsx` 的**新 Sheet**（`characters` / `combat` / `progression`）。
2. 只有当新表明显不属于以上四个主题时，才允许新建一个主题文件（如将来的 `audio.xlsx`），并在本表追加一行。
3. 无论哪种，都要同步：pipeline 注册 → `data/generated/index/` → 本表 → 变更日志。

**禁止：**
- ❌ 用英文单复数混用命名文件（统一**小写复数**主题名：`characters.xlsx` 而不是 `Character.xlsx`）。
- ❌ 一个 `.xlsx` 里塞两个同义 Sheet（如 `Weapon` 和 `Weapons` 并存）。
- ❌ 把 Sheet 名改成与表名不一致（pipeline 按 Sheet 名定位表，改名 = 断链）。
- ❌ **同一个 `PackId` 出现在两个不同的 `Layer`**（见下方「数值包 id 与层是一对多，不是一个 id 多层」）。

#### 4.3.1 数值包 id 与层：**一个 `PackId` 只能占一层**

规则 6 要求数值包分五层折叠（`Base` 绝对值 + `Growth`/`Equipment`/`Buff`/`Temporary` 四层差量）。
但这**不意味着同一个包名可以分好几层写**：

```text
✅ 正确（不同层用不同 id，装配时按列引用）
   hero_base    Base      Hp 120
   hero_base    Base      Mp 50
   hero_growth  Growth    Hp 10
   Characters.GrowthPackage = hero_growth

❌ 错误（同一个 id 想同时当 Base 和 Growth）
   hero  Base    Hp 120
   hero  Growth  Hp 10
```

**为什么禁止**：运行时的 `StatPackageRepository` 以 **`PackId` 为唯一键**
（`Dictionary<string, StatPackageLayer>`），一个 id 只能存一层。上面这种写法会构造出两个
同 id 不同 layer 的对象，注册时直接抛「数值包 id 重复」——也就是说这是**数据表达不了的形状**。
在 Excel 侧拦下的成本 ≈ 0；等它流到运行期，报错会发生在装配阶段，离「改了哪行表」已经很远。

**校验落点**：`tools/data_pipeline/validate_content_xlsx.py` 的 `validate_statpacks()`，
报错会指明「已作为 X 层出现在第 N 行」并建议拆分命名（`hero_base` / `hero_growth`）。
当前 31 个包全部合规（0 个跨层），这条是**预防性约束**。

> 如果将来真需要「同名包分层」，那是**数据模型变更**：键改成 `(PackId, Layer)`，
> 同时 `Compose` / `Find` / `GetLayerValue` 三个入口一并改，并按规则 7 评估扩展成本。
> 在那之前，按层拆名字。


### 4.3.2 数值包固定面：角色/怪物每个包必须覆盖 StatId 全集

**规则（T129）**：`characters.xlsx/StatPacks` 中每个 `(PackId, Layer)` 的 `StatId` 集合必须等于
`scripts/core/StatId.cs` 的正整数成员全集（排除哨兵 `None` 与号段占位 `Reserved*`，当前 57 项）。
缺一行不再表示「没配」，而是建表错误。

**缺省值的层语义**：

| 层 | 语义 | 倍率属性（`*Mul` / `CritMultiplier`）缺省 | 其余属性缺省 |
|---|---|---|---|
| `Base` | 绝对值（覆盖） | **1.0** | 0 |
| `Growth` / `Equipment` / `Buff` / `Temporary` | 差量（相加） | **0**（中性值） | 0 |

差量层绝不能补 1.0：折叠公式是 `Final = Base + Σ 差量`，补 1.0 会把倍率叠成 2×。

**为什么**：运行期缺行读 0（`StatPackageRepository.PackageView.Get`），于是「没配」与「配成 0」
不可区分（红线 15）；对倍率属性，0 还会把结果恒乘成 0。固定面让每个包对每个属性都有一个**显式**
取值，也让预设编辑器可以把长表摊成「每属性一个字段」的实体表单。

**落地**：

- `tools/data_pipeline/complete_statpacks.py`：幂等补齐缺失行（只 append，不改既有行号）；
  并把 Base 层倍率为 0 的行收敛修复为 1.0（`repaired=N`，第二次运行 `repaired=0`）。
- `validate_content_xlsx.py::check_statpack_surface`：每个包报一条中文错误（缺几个 + 前 5 个）。
- 只查 `characters.xlsx`；`combat.xlsx` 的武器/子弹固定面由 `Weapons`/`Projectiles` 的固定列表达。
- 迁移实测：303 → 798 行（+495、修复 17），既有 303 行逐值不变；校验器 9806 项通过。

### 4.4 各段的校验点汇总表

| 校验点 | 位置 | 失败策略 | 负责脚本 |
|---|---|---|---|
| ① 表结构 | pipeline 读表后 | 中断，列出表/行/列 | `tools/data_pipeline/` |
| ② 字段级 | pipeline 转换前 | 中断，逐条列出 | 同上 |
| ③ 跨表外键 | pipeline 写盘前 | 中断，指出两表两 id | 同上 |
| ④ schema 版本 | pipeline 开始 + 结束 | 中断 | 同上 |
| ⑤ 生成物自检 | pipeline 写盘后 | 中断并回滚生成目录 | 同上 |
| ⑥ 数值包跨层 | pipeline 转换前 | 中断，指出两行行号 | 同上（§4.3.1） |
| ⑥ 运行期版本 | `GeneratedConfigSource` 启动 | 抛中文异常，禁止降级 | `Game.Data` |
| ⑦ 存档版本 | `SaveService` 读档 | 不兼容则提示并拒绝载入 | `Game.Data` |

### 4.5 生成物 vs 手改

| 文件 | 允许手改 | 说明 |
|---|---|---|
| `data/excel/*.xlsx` | ✅ | **唯一真源** |
| `data/generated/**` | ❌ | 每次构建重生成，手改必被覆盖；已在 `.gitignore` |
| `scenes/*.tres`（表现类资源，如材质/曲线） | ✅ | 表现类可直接在检查器调（规则4 的三条路径之一） |
| `shaders/*.gdshader` | ✅ | uniform 值由 `.tres` 喂，不在 shader 里写死 |

### 4.6 数据对象分类（决定「谁可以改」）

| 类别 | 例子 | 编辑入口 | 生成 | 运行时可变? |
|---|---|---|---|---|
| 平衡数值 | 伤害/血量/射速/冷却/掉落权重 | Excel | → `.tres` | ❌ 只读 |
| 表现参数 | 颜色/粒子数/描边宽度/Curve | Excel 或检查器 | → `.tres` | ❌ 只读 |
| 资源引用 | 模型/贴图/音频路径 | 检查器 | 引用式 | ❌ 只读 |
| 运行时状态 | 当前 HP、Buff 栈 | 代码 | — | ✅ 走 `StatPackage` |
| 存档 | 种子、进度、背包 | 代码 | — | ✅ `SaveService` |

### 4.7 存档契约（v1 草案）

```text
user://saves/<slot>.json
{
  "saveVersion": 1,
  "schemaVersion": "1.0",        // 与生成物 schema 对应，决定了 defId 是否可解析
  "seed": 123456789,             // 肉鸽种子，配合 IRandomProvider 可复现整局
  "run":  { "floor": 3, "roomIndex": 7, "elapsedMs": 812340 },
  "actors": [
    { "defId": "goblin_01", "hp": 34, "stats": { "MoveSpeed": 120.0, ... } }
  ]
}
```

- 存档只存 **defId + 差量**，不存整份 Resource（避免版本爆炸）。
- `schemaVersion` 不匹配 → 拒绝载入并提示，**禁止**猜测映射。
- 回放/预测依赖 `seed` + 确定性随机（`IRandomProvider`）。

### 4.8 约束

- **运行期代码不得读取 `.xlsx`**，只读 `data/generated/`。
- pipeline 必须是**幂等**的：同一份 Excel 重跑产出完全相同（排序稳定、浮点格式化固定）。
- pipeline 使用 DSH 自带 Python（含 `openpyxl`）；**系统 Python 没有 openpyxl**，不要依赖。
- 生成物 schema 变更必须同时改：Excel 表头 → 生成器 → C# `Resource` 类 → 本文件 4.2/4.3 → 变更日志。
- **测试里的临时目录只能走 `tests/TestScratch.cs`**（见 4.8.1）。

### 4.8.1 测试临时目录的唯一入口（`TestScratch`，2026-11-30）

**触发它的现象**：`Generated_*` / `Load_*` 十三个用例集体
`UnauthorizedAccessException: Access to the path '…\Temp\biubiu-generated-…' is denied`，
而且 **10 毫秒内就失败、目录根本没被创建** —— 看着像「临时目录被占用」或「路径太长」，两条都是死胡同。

**真因不在路径，在进程**：该环境下 .NET 进程令牌里**没有完整性级别组**（`S-1-16-*` 缺失），
于是 CLR 发起的**任何**文件创建/写入都返回 `0x80070005 (E_ACCESSDENIED)`。
实测对照（同一台机器、同一用户、同一路径）：

| 发起方 | `Directory.CreateDirectory` / `File.WriteAllText` |
|---|---|
| `pwsh` / `cmd.exe` | **成功** |
| .NET 控制台程序（net10 **和** net8、从 CLI 启动或从 `cmd` 启动） | **一律 E_ACCESSDENIED** |
| .NET 读已有文件 | **成功**（读不受限） |

所以「PowerShell 能建、测试建不了」不是权限配错，而是**写权限只对 .NET 进程缺失**。

**对策**：`tests/TestScratch.cs` 是「测试往哪儿写」的**唯一**入口，它不假定某个根可用，
而是**逐个根真写一个探针文件**再定：

1. 环境变量 `BIUBIU_TEST_TMP`（人工兜底）
2. `Path.GetTempPath()`
3. 工程根下的 `.testtmp/`（`.gitignore` 已忽略）

第一个写成功的即为 `TestScratch.Root`；全都不行时抛一条带**逐根失败原因**的异常，
而不是让十三个用例各自报「拒绝访问」。对外三个方法：`NewDirectory(prefix)`（建好）、
`NewPath(prefix)`（只算路径不建 —— 「缺失目录」类用例依赖这点）、`TryDelete(path)`。

**钉法**：`TestScratchContractTests.OnlyTestScratch_MayCallGetTempPath()` **读源码**，
断言 `tests/` 下除 `TestScratch*.cs` 外没有任何文件出现 `GetTempPath`
（实测：故意放一个 `_TempOffender.cs` → 立即红并点名该文件）。
另两条用例把「根真的可写」「`NewPath` 真的不建」也钉住。

> 教训同 §30.7.4：**报错信息指向的位置，往往不是问题所在**。
> 「Access to the path … is denied」把注意力全引到路径上，而真正缺席的是令牌里的一个 SID。

### 4.9 下一步

| # | 动作 | 产出 |
|---|---|---|
| 1 | 定 4 张首发表的最小字段集：`Characters` / `Weapons` / `Projectiles` / `Effects` | `data/excel/` |
| 2 | 写 pipeline 骨架：`read → validate① ② ③ ④ → emit → validate⑤`，先支持 `--dry-run` | `tools/data_pipeline/` |
| 3 | 落 `CharacterDef` / `WeaponDef` / `ProjectileDef` / `EffectDef` 四个 `[GlobalClass] Resource` | `scripts/data/` |
| ~~4~~ | ~~落 `GeneratedConfigSource : IConfigSource` + index 加载 + 版本校验~~ → **已由 §4.10 的 `GeneratedContentSet` 落地**（格式选 JSON 而非 `.tres` + index，理由见 §4.10.2） | `scripts/data/` |
| 5 | 第一个 `SaveService`（哪怕只存 seed 和楼层） | `scripts/data/` |

### 4.10 ADR：`data/generated/` 的序列化格式与加载时机（2026-11-12 定稿，t13）

> 本节是**决策**，不是描述。写在实现之前、由实现来兑现；任何偏离本节的实现都算违约，
> 要改本节 + 变更日志才能动。

#### 4.10.1 决策一览（先看这张表）

| 决策点 | 裁定 | 一句话理由 |
|---|---|---|
| D1 生成物格式 | **JSON**（`data/generated/*.json`，UTF-8 **无 BOM**，LF） | 与 `_Meta.SchemaVersion` 同构可读、可 `git diff`、零第三方依赖；`.tres` 要 `ResourceLoader`（引擎依赖），运行期加载器就无法在无引擎测试里跑 |
| D2 加载入口 | **`Game.Data.GeneratedContentSet.Load(string folder)`**（`scripts/data/GeneratedContentSet.cs`） | `tests/BiuBiuOrigin.Tests.csproj` 不编译 `scripts/host/**`，放宿主里等于不可测 |
| D3 加载时机 | **显式调用**：组合根（`DungeonDebugScene` / `TrainingRoomScene`）与测试各调一次，**不在静态构造 / `[ModuleInitializer]` 里偷偷加载** | 数据来自磁盘，何时读是宿主的决策；隐式读盘会让"文件缺失"变成"运行时第一次用才炸" |
| D4 缺文件 | **抛 `ContentLoadException`（中文，带绝对路径）**，**绝不**返回空内容集 | 红线 15：`0`/`null`/空容器不许兼做「合法」与「未配置」 |
| D5 版本不符 | **抛 `ContentLoadException`**，报出「生成物 `schemaVersion=6` / 本运行期支持 `6`」两边数字 | 同 D4。`data/excel/*.xlsx/_Meta.SchemaVersion` 是版本来源，`GeneratedContentSchema.ExpectedSchemaVersion` 是运行期唯一常量 |
| D6 未知字段 / 未知表 | **报错**（`JsonUnmappedMemberHandling.Disallow`；未知表名直接抛） | 生成物里多出一列说明「生成器与运行期不同步」，静默忽略 = 数据被悄悄丢掉（红线 13 的变体） |
| D7 排序 / 幂等 | 表内**按首列 id 字典序**、包内属性按 `StatId` 数值升序、浮点统一 `repr` 最短往返表示、`ensure_ascii=False`、无尾随空格 | §4.8 幂等要求：同一份 xlsx 重跑必须**字节相同**，否则 `git status` 永远脏、评审无法看 diff |
| D8 `data/generated/` 是否入库 | **不入库**（`.gitignore` 已排除），但**必须能被一条命令重建**，且构建/测试要在文件缺失时**说人话** | 生成物是派生物；真源是 `data/excel/*.xlsx`。缺文件不是「运行时容错」而是「你还没跑生成器」——所以只报错、不兜底 |
| D9 `CharacterContentSet.BuildBuiltinV1()` 的裁决 | **降级为「测试用兜底 / 生成物对照尺」，不再是唯一入口；运行期唯一入口是 `GeneratedContentSet`** | 详见 §4.10.3 —— 这条是本 ADR 里唯一需要论证取舍的决策 |

#### 4.10.2 D1/D2/D3/D6/D7 的落地形状

```text
data/excel/characters.xlsx ⟶ tools/data_pipeline/gen_content_json.py
                              ├─ 复用 validate_content_xlsx.py 的 4 行表头 / #data 口径（不另写解析）
                              ├─ 读 _Meta.SchemaVersion → 写进每个生成物的顶层
                              └─ 稳定排序 + 无 BOM + LF  ⟶ data/generated/characters.json
                              　　　　　　　　　　　　　　　   data/generated/combat.json

data/generated/characters.json  ⟶ GeneratedContentSet.Load("data/generated")  [C#，无引擎依赖]
                                  ├─ 缺文件        → ContentLoadException（含绝对路径 + 怎么生成）
                                  ├─ schemaVersion ≠ 期望 → ContentLoadException（含两个数字）
                                  └─ 逐表 RegisterPack / RegisterLoadout / RegisterCharacter …
                                     走的是 CharacterContentSet 现有的逐行方法（同一条代码路径）
```

生成物顶层形状（每张表都在 `sheets` 下按**表名 = Sheet 名**分节，与 §4.3 的口径一致）：

```json
{
  "schemaVersion": 6,
  "source": "data/excel/characters.xlsx",
  "generator": "tools/data_pipeline/gen_content_json.py",
  "sheets": {
    "Characters": { "columns": ["…"], "rows": [ { "id": "player_hero", "…": "…" } ] },
    "StatPacks":  { "columns": ["…"], "rows": [ … ] }
  }
}
```

**为什么 `columns` 也写进去**：生成物是「可 diff 的表快照」，而不是「给某个 C# 类定制的 DTO」。
带上列名，评审一眼能看出这一版生成了哪些列；运行期加载器则按列名取值（`JsonElement` 查键），
**未知列直接报错**（D6），因此「生成器加了列但加载器没读」会在第一次加载就红，而不是变成死数据列（红线 13）。

**加载时机（D3）的具体答案 —— 谁在什么时候调**：

| 调用方 | 时机 | 失败时 |
|---|---|---|
| `scripts/host/DungeonDebugScene.cs` / `scripts/host/debug/TrainingRoomScene.cs` | 场景 `_Ready()` 里、装配角色之前，**一次** | 抛出去 → 场景不启动（宁可开不了，也不要拿空内容集跑出一个「人不会动」的假场景） |
| 测试 | 需要真内容的用例里各自调用 | 抛出去 → 用例红，并在消息里给出「跑哪条命令重建」 |

> **不允许**的写法（写在这里是为了让 review 能直接判）：在 `CharacterContentSet` 的静态构造里加载；
> 在某个首次访问才触发的 `Lazy<T>` 里加载；`try { Load() } catch { return 空; }`。

#### 4.10.3 D9：`BuildBuiltinV1()` 怎么处理（**唯一入口裁定**，红线 11）

**结论：保留，但改身份。—— 它是「生成物对照尺」，不再是运行期唯一入口。**

三条事实决定了它是保留而不是删除：

1. **它现在是 510 个用例里约 20 处的输入**（`tests/Characters/*`、`tests/Combat/*`、`tests/Determinism/*`、
   `tests/Allocation/*`），也是 `CharacterXlsxParityTests` 的**被比对一方**。删掉它 = 同时删掉
   「表 ↔ 运行期」这条唯一的防漂移机制（§4.1.1）。那是把守卫拆掉换绿灯，不接。
2. **生成物是派生物、且不入库**（D8）。如果运行期唯一入口是生成物，那么「克隆仓库 → `dotnet test`」
   就必须先跑 Python 生成器；在没有 Python 的机器上，整套测试会从「能跑」变成「跑不了」。
   用 `BuildBuiltinV1()` 当测试的确定性输入，是让测试**不依赖外部进程**的唯一手段。
3. **两条路径共用同一批注册方法**（`RegisterPack` / `RegisterLoadout` / `RegisterCharacterRow` /
   `SkillRowOf` …）—— 也就是说它们**不是两套管线**，而是**同一套管线的两个数据源**。
   红线 11 禁的是「2+ 条执行管线」，这里只有一条。

**那「唯一入口」怎么保证不被违反**：靠一条机器可判的边界 ——

> **`GeneratedContentSet` 是运行期唯一的内容入口；`BuildBuiltinV1()` 只允许被 `tests/**` 调用。**

落地方式是在 `BuildBuiltinV1()` 的文档注释里写死这条口径，并由
`tests/Content/Data/GeneratedContentTests.BuildBuiltinV1_IsOnlyCalledFromTests`
扫 `scripts/host/**`、`scripts/actor/**`、`scripts/combat/**`、`scripts/skill/**`
（即除 `scripts/data/**` 与 `tests/**` 之外的一切）里是否还出现 `BuildBuiltinV1(` 调用来钉住。
宿主迁到 `GeneratedContentSet` 之后，任何人不小心把兜底副本接回运行期，用例立刻红。

**什么时候可以真正删掉 `BuildBuiltinV1()`**（写清退出条件，避免这段变成永久豁免）：

- 生成器进入**构建期**（即 `dotnet build` 之前自动跑，或 CI 第一步强制跑），且生成物在测试环境里必然存在；
- `CharacterXlsxParityTests` 的比对对象从「内置副本」改成「生成物」（同一份 xlsx 的两个读者仍然互相证伪）；
- 以上两条都成立时，`BuildBuiltinV1()` 的「确定性输入」价值消失，才删。

#### 4.10.4 本节做什么 / 不做什么

**做**：格式定死、加载器落在 `scripts/data/`、缺文件与版本不符的报错语义、稳定排序与幂等、
`BuildBuiltinV1()` 的身份裁定、以及三类回归用例（生成物能加载 / 生成物与 xlsx 语义一致 / 失败要响）。

**不做（如实说明）**：`CameraPacks`
**仍然建不起 parity**（§4.1.1 与 `CharacterXlsxParityTests` 里那条用例的前提没变，
它与运行期结构是**不同词汇**，见 §26.9）。生成物会把原始行**照原样**带过去，
并且**要求运行期有读取方**（否则加载器报错），但「表里的 `Stat,Skill,Weapon,…` 与运行期
`CharacterModuleSet` 的 6 个模块词怎么对应」仍然是未决问题（OQ，见 §4.10.5）。

#### 4.10.5 未决问题（登记，不在本轮装懂）

| # | 问题 | 现状 | 谁裁 |
|---|---|---|---|
| OQ-1 | `Assemblies.Modules`（7 个能力位词）↔ `CharacterModuleSet`（6 个模块词）无对应 | 生成物保留原始字符串；运行期**不做映射**，只在 `CharacterAssemblyRepository` 里按变体行落模块 | captain |
| OQ-2 | ~~`InputPacks`（摇杆手感参数）与 `CharacterInputPack`（InputMap 动作名）零交集~~ | **T209 已删除该表与 `CharacterInputPack`，问题关闭** | — |
| OQ-3 | `VisualPacks.ModelPath` 全空（白模决定，§17.10.1）后，`CharacterVisualPack` 的 `ModelPath` 是唯一真源还是 combat 侧 `VisualPack`？ | 两处都留；生成物不合并 | captain |

---

## 5. 数值系统（StatPackage 分层：Base/Growth/Equipment/Buff/Temporary）

### 5.1 现状

未落地。设计意图已定，具体 C# 骨架见 `docs/rules/05-numeric-package.md` 提供的参考实现。

### 5.2 目标：分层数值包（Layer Fold）

```text
            ┌────────────── StatPackage 层栈（自下而上叠加） ──────────────┐
            │                                                            │
            │  Temporary  临时层   ← 限时 Buff、场景修饰（如「中毒中」）   │
            │  Buff       增益层   ← 可叠加 buff 栈，每层一个 StatPackage  │
            │  Equipment  装备层   ← 武器/护甲/饰品各自的 StatPackage      │
            │  Growth     成长层   ← 等级、投入点、升华                   │
            │  Base       基础层   ← 来自 CharacterDef（Excel）           │
            │                                                            │
            └────────────── Final = Fold(Base, Growth, Equip, Buff, Temp) ┘
                                     │
                                     ▼
                          StatCalculator / DamageResolver
                          （数值计算的唯一入口，公式来自 Formula 表）
```

| 层 | 来源 | 可变性 | 谁写 | 「夺舍」时的行为 |
|---|---|---|---|---|
| Base | `CharacterDef`（Excel） | 不可变值 | 数据任务 | **被整体替换**为目标怪的 Base |
| Growth | 玩家成长数据 | 不可变值（产生新包） | 角色任务 | 保留（玩家的成长仍是玩家的） |
| Equipment | 装备槽 | 不可变值 | 装备任务 | 保留 |
| Buff | Buff 管理器 | 不可变值栈 | 战斗任务 | 保留（按 buff 的 `keepOnPossess` 决定） |
| Temporary | 场景/技能临时修饰 | 不可变值 | 技能/战斗任务 | 保留 |

> 「夺舍怪物技能」= 取目标 `Base` 包替换自己的 `Base`，其余层原样保留。这正是规则6「数值封装成包、能互相赋值」要的能力。
>
> **所有层的对外类型一律是只读视图 `IReadOnlyStatBlock`**，不是 `StatBlock`。见 §5.4.1 与 `docs/rules/05-numeric-package.md` §6.1.1 ——
> **对外必须只读视图（`IReadOnlyList` / 只读属性 + 只读索引器），可变性只在内部构建器，任何外部模块不得持有可写引用。**

### 5.3 运算契约（与规则5/6 的对应）

| 操作 | 语义 | 对应规则 |
|---|---|---|
| `Copy()` | 深拷贝为新包 | 规则6（可互相赋值） |
| `Combine(other)` | 同层叠加，返回**新包**（不原地改） | 规则6 |
| `AssignFrom(other)` | 同 schema 整包替换某层 | 规则6（「夺舍」） |
| `AssignFromWithDefaults(other)` | 跨 schema：缺的属性取默认、未知属性保留、**不抛异常** | 规则6 |
| `Delta(from, to)` | 差量，用于存档/回放/预测 | 规则6 |
| `ToDictionary()/FromDictionary()` | 存档序列化 | 规则4（可配置持久化） |
| `Fold(layers)` | 分层折叠为 Final | 规则5 |

### 5.4 硬约束

- **StatPackage 是值语义**：任何修改都产生新包。禁止 `package.MoveSpeed += 10f`（违规）。
- **数值公式只有两个入口**：`StatCalculator`（算 Final）与 `DamageResolver`（算伤害）。别处出现 `* 1.5f` 一律视为硬编码违规（GS005 会报）。
- 公式本身也来自 Excel（`progression.xlsx` 的 `Formula` Sheet（`formulaId / expression / 参数名列表 / 说明`）），代码只做求值。
- **StatId 枚举只加不改**：追加新 id 必须走「预留号段 + 追加到末尾」，禁止重排（存档兼容）。
- 双端映射：C# 枚举 ↔ Excel 字符串 ↔ （UI 需要时）GDScript 常量，映射表集中在一个文件。
- 未知属性策略：读取时保留，写入时忽略，序列化时带上 —— 这是跨版本存档不炸的唯一办法。

### 5.4.1 【硬要求】StatPackage 的对外暴露必须是只读视图 `IReadOnlyStatBlock`

> **规则原文（实现必须逐字满足）：**
> **`StatPackage` 的对外暴露必须是只读视图（`IReadOnlyList` / 只读属性 + 只读索引器），可变性只存在于内部构建器；任何外部模块不得持有可写引用。**
> 完整表述与五条落法见 `docs/rules/05-numeric-package.md` §6.1.1（**权威来源**），本节是它的架构侧摘要。

| 项 | 约定 |
|---|---|
| 对外存储类型 | **`IReadOnlyStatBlock`**（只读接口），**不是** `StatBlock` |
| 对外索引器 | `float this[StatId id] { get; }` —— **无 setter** |
| 集合字段 | 一律 `IReadOnlyList<T>` / `IReadOnlyDictionary<K,V>`（如 `IReadOnlyDictionary<string,float> UnknownStats`） |
| 可变性唯一位置 | 内部构建器 `StatPackageBuilder` / `StatBlock.SetUnsafe`，两者 **`internal`**，不出 `Game.Data` 程序集 |
| 数组字段 | `RawValues` 只能 `internal`；公开面返回 `ReadOnlySpan<float>` 或拷贝，**不得**返回 `float[]` |
| Fold 结果 | `Final` 是**独立的**不可变 `StatBlock`，不得直接把某层的数组当 Final 返回 |

**为什么这条是硬要求 —— 防止夺舍后原怪物的数值包被共享引用悄悄改掉：**

```text
玩家夺舍史莱姆 → 取到 slimeDef.Base 这个 StatPackage 引用
若 StatPackage 暴露可写的 Values / RawValues：
  ① 战斗系统给"玩家"扣 15 点 Hp，写入落到共享的 Base 层
  ② 实际改到 slimeDef.Base（Excel 生成物！）
  ③ 场景里所有史莱姆血量变成 40-15=25；data/generated 的 .tres 在内存中被污染
  ④ 回滚夺舍时"快照"也已被污染 → 玩家血量回到错误值
```

这类 bug **静默、跨实体、不可复现**（取决于夺舍顺序），排查成本极高。只读视图在**编译期**消灭它：外部没有可写句柄，只能走 `With()` / `AssignFrom*` 产生新包。
**配套纪律**：`Code Review` 时 grep `public .*\[\]|public Dictionary|public .*List<`（限于 `Game.Data`），出现即可写泄漏嫌疑。

### 5.5 下一步

1. 落 `StatId` 枚举 + `StatPackage`（record，对外 `IReadOnlyStatBlock`）+ `IStatProvider`（第一个数值任务）。
2. 落 `StatPackageBuilder`（`internal` 构建器）+ 只读视图接口，并写单测证明「外部无法写入」（`tests/`）。
3. 落 `StatSerializer`（Dictionary 往返）+ 单测（`tests/`）。
4. 落 `StatCalculator` + `progression.xlsx` 的 `Formula` Sheet 最小字段集。
5. 把「Final 计算」接入 Actor 运行时实例，并写一个可视化调试面板（编辑器插件）。

---

## 6. 战斗与技能管线（一帧内伤害结算顺序）

### 6.1 现状

**骨架已落地，结算逻辑未落地。** 已存在：`scripts/actor/MovementSystem.cs`（FixedUpdate 积分 `Transform3.Position += Velocity.Linear * dt`）、`scripts/actor/LifetimeSystem.cs`（Update 递减 `Lifetime.Remaining`，到期**投递销毁命令**而非直接销毁）、`scripts/spawn/SpawnDirectorSystem.cs`（Update 按配置生成子弹实体）。**`scripts/combat/` 仍是空目录**——下面 §6.2 的七步尚未实现。

### 6.1.1 这七步怎么落在 ECS 上（**2026-11-03 新增，必读**）

§6.2 的「步骤」是**逻辑顺序**，ECS 的「阶段」是**时间槽位**，两者不是一一对应。映射关系如下，这也是 `scripts/combat/` 落地时的实现蓝图：

| §6.2 步骤 | 落进哪个 `UpdateGroup` | 系统形态 | 结构化变更怎么处理 |
|---|---|---|---|
| 1 意图收集 | `PreUpdate` | `SystemBase`，写「意图组件」或直接写命令 | 不创建实体，只写组件值 |
| 2 命中检测 | `FixedUpdate` | `Query<Hurtbox, Transform3>` + 遍历后写命令 | 命中判定只读；命中结果进 `HitEvent`（`HostEventQueue`） |
| 3 伤害上下文 | `FixedUpdate` | 纯计算系统（无结构变更） | 不进命令缓冲 |
| 4 伤害修正链 | `FixedUpdate` | `IDamageModifier` 按 `order` 升序；**每步返回新 `StatPackage`**（§5.4 值语义） | 不进命令缓冲 |
| 5 结算 | `Update` | 写 `Health` 组件值 + 投递销毁命令 | **必须以命令形式**——可能致死 |
| 6 事件广播 | **Flush 之后** | `HostEventQueue.DispatchAll(EventBus)` | 此时世界结构已稳定 |
| 7 反馈 | 视图桥阶段 | `TransformBridge` / `VisualBridge`（Host 层） | 只读 ECS 数据，不写回 |

> **为什么命中检测放 `FixedUpdate` 而结算放 `Update`**：命中检测要积分位移、必须恒定 dt（确定性）；结算涉及「打得死不死」，一帧内只该判一次，放 `Update`。这个拆分让「同 seed 同结果」在位移层面成立，而结算策略（暴击、斩杀）可以有帧级随机。
>
> **纪律**：`scripts/combat/` 里的系统**不得**自己 `World.Create`/`Destroy`——一律 `World.Commands`。这条由 `tests/Kernel/ChunkAndPipelineTests.StructuralChange_InsideForEach_Throws` 守护。

### 6.2 目标：单帧结算顺序

```text
 一帧（60fps 预算 16.6ms）内，Combat 阶段的固定顺序 —— 顺序本身就是契约
 ┌──────────────────────────────────────────────────────────────────────┐
 │ 步骤 1  意图收集                                                      │
 │   玩家输入 / AI 决策 / 技能施放请求  →  攻击意图队列                  │
 │   扩展点：IMovementDriver、ISkill.CanCast                             │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 2  命中检测                                                      │
 │   Hitscan：射线（PhysicsDirectSpaceState3D）                          │
 │   Projectile：抛射物推进（每帧位移 + 扫掠检测，防穿透）                │
 │   扩展点：IProjectile；命中掩码/层由 Def 提供                          │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 3  伤害上下文构建                                                │
 │   DamageContext { attackerStats, weaponDef, 基础伤害, 暴击判定,        │
 │                   命中部位, 元素类型, 时间戳 }                        │
 │   暴击/命中率走 IRandomProvider（可复现）                             │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 4  伤害修正链（IDamageModifier 按 Def 的 order 升序）              │
 │   基础 → 攻击加成 → 暴击 → 元素克制 → 目标护甲/减伤 → 易伤 → 封顶     │
 │   扩展点：注册新的 IDamageModifier（0 个文件改动，纯数据 + 一次注册）  │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 5  结算                                                          │
 │   IDamageable.ApplyDamage(final) → 更新 StatPackage（产生新包）       │
 │   产出 DamageResult { 实际伤害, 是否致死, 是否暴击, 目标 id }          │
 │   扩展点：结算策略（普通/斩杀/固定伤害/百分比）                        │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 6  事件广播                                                      │
 │   DamageApplied / ActorKilled / StatChanged  （C# event，见 6.5）     │
 │   订阅方：飘字、伤害统计、成就、吸血、连锁反应                         │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 7  反馈（表现层，只读事件，不回写逻辑）                           │
 │   白闪/受击闪 → 击退位移 → 粒子 → 飘字 → 音效                        │
 │   扩展点：IEffectSpawner（T214：顿帧/震屏管线已删）                   │
 ├──────────────────────────────────────────────────────────────────────┤
 │ 步骤 8  清理                                                          │
 │   对象池回收 IProjectile / 粒子；死亡实体延迟到帧末销毁（防遍历失效）  │
 └──────────────────────────────────────────────────────────────────────┘
```

### 6.3 每个环节的扩展点

| 环节 | 扩展点 | 扩展方式 | 改动成本（规则7 判据） |
|---|---|---|---|
| 意图 | `IMovementDriver` / `ISkill` | 实现接口 + 数据引用 | 1 文件 |
| 命中 | `IProjectile` 实现 / 命中层配置 | 新实现 + 新 `ProjectileDef` | 1~2 文件 |
| 伤害上下文 | Def 字段（暴击系数字段化） | Excel 加列 | 0 代码文件 |
| 修正链 | `IDamageModifier` 实现 + 注册 | 新实现 + 1 次注册 | 1 文件 |
| 结算 | 结算策略枚举 / 策略接口 | 加枚举值 + 策略实现 | 1~2 文件 |
| 事件 | 新事件类型 + 新订阅者 | 不触碰 Combat | 1 文件 |
| 反馈 | `IEffectSpawner` / 表现配置 | 新特效资源 + `EffectDef` | 0 代码文件 |

### 6.4 打击感约定（手感优先）

> **T214**：顿帧（HitStop）整条管线已删除 —— 数据列 `Effects.HitStopMs` 在 T211 删除后，运行期只剩恒 0 在流动，`CombatFeedbackState` 没有任何非零输入。**震屏已按 T223 重新落地**（数据走 `GameViewOptions` 表现参数组，不再读 `Effects` 列）。当前保留的打击感反馈是**白闪**、**击退**与**震屏**。

| 项 | 约定 |
|---|---|
| 白闪 | 材质参数（`shader_parameter/flash_amount`），由 `IEffectSpawner` 驱动，秒表在表现层 |
| 击退 | 力度 = `StatId.KnockbackPower`，由攻方随命中记录传入，`DamageResolutionSystem` 按 `KnockbackFormula.Impulse` 算成 `IncomingDamage.LastKnockbackImpulse`；`IncomingDamageSystem` 只施加、不回查攻击者 |
| 震屏 | 只对**玩家造成的伤害**触发（`DamageApplied.Source` = 玩家实体）。**trauma 模型**：每次命中把 `traumaPerHit × sqrt(伤害/基准)` 累积进 `trauma`（夹 0..1、暴击叠乘），每秒按 `traumaDecayPerSecond` 衰减；当前幅度 = `maxAmplitudeMeters × trauma^traumaExponent`，乘一个 ±`amplitudeJitter` 的随机抖动后**再按上限硬夹**。方向是三层不成整数比的正弦噪声（1 : 2.13 : 4.31，基频 `frequencyHz`）叠加，每次触发重掷相位；同一帧多段命中由 40ms 节流去重。连续命中靠累积与衰减收敛到有限峰值，停火后自然归零。规则在 `Game.Core.Feedback.ScreenShakeStyles`（零 Godot），状态与相机偏移在 `Game.Host`。参数真源 = `config/system_presets.json`（系统预设），缺失或非法字段回退 `SystemPresetDefaults` |
| 逻辑与表现 | 逻辑层永远照常 Tick；没有时间缩放，也就不存在「逻辑被表现冻结」的耦合 |

### 6.5 事件分工

| 场景 | 用什么 | 例子 |
|---|---|---|
| 纯逻辑、跨模块、无 Node | **C# `event`**（定义在 `Game.Core`） | `DamageApplied`、`StatChanged`、`WaveCleared` |
| 需要连到场景树 / 检查器连线 / 编辑器可见 | **Godot `Signal`** | `Actor.hp_changed`、`UI.button_clicked` |
| 数据配置驱动的「何时触发」 | **事件表**（Excel `Triggers`） | 技能触发条件、掉落规则 |

> 规则：**逻辑事件不经过 Node**（否则无法单测、无法脱离场景跑）。Node 只在表现层做信号中转。

### 6.6 约束

- Combat 层**不持有** `Node` 引用（除物理查询用到的 `PhysicsDirectSpaceState3D` 句柄，需经注入）。
- 单帧内**禁止**遍历中增删集合：死亡与生成统一进延迟队列，帧末处理。
- 修正链顺序由数据 `order` 字段决定，不靠代码注册顺序。
- 伤害计算**确定性强**：同 seed + 同输入 → 同结果（回放/预测前提）。

### 6.7 下一步

1. 落「秒杀测试场景」：一个胶囊靶子 + 一发子弹，跑通步骤 1→8 的最小闭环。
2. 落 `DamageContext` / `DamageResult` / `IDamageModifier` / `IDamageable`。
3. 落白闪 + 击退两个反馈，参数全部走数据表。
4. 把「夺舍」作为第一个**复合技能**验证扩展性（见 `docs/rules/06-extensibility.md`）。

### 6.8 事件契约：状态与事件两条通道（T36 落地）

战斗层与表现层之间只允许两样东西通过：**组件状态**（每帧只读）与**帧末事件**（离散、只读）。

| 事件 | 发出点 | 载荷 | 表现层用途 |
|---|---|---|---|
| `ActorAttacked` | `SkillCastSystem` 成功施放（含近战） | `Source` / `Slot` | 攻击动作、挥击音效 |
| `HitEvent` | `ImpactEventSystem`（几何命中） | `Source` / `Target` / 位置 / `DamageType` | 命中特效 |
| `DamageApplied` | `DamageResolutionSystem`（结算后） | `Amount` / `IsCrit` / `Type` / `EffectSlot` / `IsLucky` | 飘字、命中特效、幸运一击闪屏、统计 |
| `ActorKilled` | `DamageResolutionSystem`（置死） | `Victim` / `Killer` | 死亡演出、掉落 |

时序由宿主保证：系统通过 `HostEventSink` 只入队，`FixedFramePipeline` 在 `CommandFlush` 之后调用 `Dispatch` 一次。
`CombatFeedbackDirector`（`scripts/host/view/`）订阅四类事件，并用 `Commands.PendingCount == 0` 自检派发时序
（headless 探针输出 `afterFlush=True`）。

**纪律**：
- 表现层只读事件，不回写组件、不建删实体；唯一例外是视图号回写（见 ECS.md §7.3）。
- 事件载荷只带实体 id / 数值 / 枚举，不带 Node 或托管引用。
- 新增事件必须走 `HostEventSink` + `HostEventQueue` 同一条路；禁止系统直接 `EventBus.Publish`。

> 设计全貌见 `docs/superpowers/specs/2026-11-30-combat-framework-design.md`（分层契约与 F1~F7 任务切分）。

#### 6.8.1 命中表现数据：`Effects` 表 + 开火快照（T57 落地）

`combat.xlsx` 新增 `Effects` 表：`Id | ObjectId | Lifetime | HitStopMs | ShakeIntensity | Note`；
`Weapons` 新增 `ImpactEffect`（→ `Effects.Id`，空 = 无命中特效）。

| 纪律 | 落点 |
|---|---|
| 命中特效的全部参数来自 `Effects` 行 | 实体（`ObjectId`）、寿命、顿帧毫秒、震屏强度；代码里没有「命中火花」字面量 |
| 快照随弹飞 | 开火时 `DamageProfile.EffectSlot/HitStopMs/ShakeIntensity` 从武器契约解析，经 `HitRecord` 原样进 `DamageApplied`；命中阶段不查表、不重掷 |
| 有真实读取方 | `ImpactEventSystem` 按 `EffectSlot` 取 `EffectContract` → `SpawnEffect`；`CombatFeedbackDirector` 累计 `hitStopMax/effects/shakeMax`（T40 表现层消费） |
| 哨兵不用 0 | 无特效 = `ContentIndex.NoneSlot`（-1）；0 是合法槽位 |
| 不建第二真源 | `HitFlashDuration` 继续走 `StatId` 数值包，不进 `Effects` 表 |

### 6.9 伤害管线：暴击快照 → 类型抗性 → 护甲（T37 落地）

`HitRecord` 携带**开火那一刻**的快照：`Damage`（基础伤害）、`Critical`、`CriticalMultiplier`、`DamageType`。
命中结算（`DamageResolutionSystem`）只消费快照，不重掷随机、不回查武器。

```text
HitRecord（基础伤害 + 暴击快照 + 类型）
  → IDamageModifier[]（构造期按 Order 升序）
      100 CritSnapshotModifier   骰子已在开火时掷过，这里只应用倍率（<=1 视为无加成）
      200 ResistanceModifier     ResistKinetic / ResistEnergy / ResistFire —— 三档都生效（含 Kinetic）
      300 ArmorModifier          ArmorFormula.Apply(armor, ArmorK)，唯一护甲实现
  → Health（唯一写入方）→ DamageApplied / ActorKilled（帧末事件）
```

| 项 | 契约 |
|---|---|
| 暴击 | 开火时掷一次并快照（`DamageProfile.Critical/CriticalMultiplier`）；结算只应用，**不重掷**，不会双算 |
| 抗性 | `StatId.ResistKinetic/ResistEnergy/ResistFire`；比例 0..1，0 = 无抗性（未配置同义），>=1 = 免疫，负值 = 易伤 |
| 护甲 | 仍由 `ArmorFormula` 唯一实现（HUD 与结算共用一个函数） |
| 伤害类型 | `FireProjectileSkill` 与 `ContentSpawner` 都从武器契约/链上一段子弹继承 `DamageType`；代码里不再有 `Kinetic` 常量 |
| 尸体回收 | 致死时 `StatId.CorpseDelay > 0` ⇒ 命令写 `Lifespan`；`TransientReclaimSystem` 只回收「已死且（非伤害致死 或 寿命已走完）」的实体 |

**扩展点**：新增修正（易伤/斩杀/吸血）= 一个 `IDamageModifier` 实现 + 一个 `Order`，结算系统不改。
**数据现状（T57 已补）**：12 个角色 Base 包 + 4 个 combat 怪物包均已配置 `Resist*` / `CorpseDelay`
（例：食人魔 `ResistKinetic=0.30`、分裂史莱姆 `ResistFire=-0.25`、`CorpseDelay` 1.0~3.0s）。
校验器新增「角色 Base 包四项成组存在 + 取值范围」检查，防止退化回 0。

#### 6.9.1 幸运一击：开火掷骰、随快照飞、结算不重掷（T222）

| 项 | 契约 |
|---|---|
| 概率 | `clamp(Luck × 0.01, 0, 1)`——`StatId.Luck` 是**百分数**（数据里 `3` 即 3%） |
| 加伤档位 | `StatId.LuckMul`（基底 1.0）：幸运一击时 `<= 1` 按 1 处理（无加成），`> 1` 才乘进伤害快照 |
| 掷骰时机 | 开火/挥击那一刻掷一次，与暴击**共用同一个随机源**（远程 `ctx.World.Random`，近战/派生子弹注入的 `_random`）；随 `DamageProfile.Lucky → HitRecord.Lucky` 飞，命中结算**不重掷** |
| 与暴击的关系 | 两者**相互独立**、各掷各的骰，可同时触发；最终伤害同时乘上幸运倍率与暴击倍率 |
| 唯一规则入口 | `Game.Combat.LuckyStrikeRules`（零 Godot）：`ChanceOf(luck)` / `TryRoll(luck, luckMultiplier, random, out damageMultiplier)` |

幸运倍率在开火时直接乘进伤害快照（与 `StatId.DamageMul` 同口径）；幸运标志随快照传播到 `DamageApplied.IsLucky`，供闪屏等反馈读取。人物数值视图（`AffixFold`）已包含词条，而武器伤害入口本就从该视图读属性，所以「人物词条 → 武器」天然复用（`tests/Combat/LuckyStrikeTests.cs` 用 `CombatChainRig` + `AffixFold` 钉住）。

### 6.10 AI 移动：目标落成组件，移动只读（T38 落地）

AI 被拆成**三层，决策与执行不同系统**：

| 层 | 系统 / 组件 | 职责 | 输出 |
|---|---|---|---|
| 感知 | `AiIntentSource` | 最近敌意、目标记忆、反应延迟、瞄准、扳机 | `InputIntent`（与玩家同形） |
| 目标 | `ActorIntentSystem` → `AiTarget` 组件 | 把「这一帧认谁」落成数据 | `AiTarget { Target, MemoryRemaining }` |
| 移动 | `AiLocomotionSystem`（新） | 保持 `PreferredRange`：远则接近、近则后退；`SeparationRadius` 内群体分离 | 世界空间 `MoveIntent` |

之后与玩家完全同路：`MoveIntent → MoveAimSystem → MovementSystem → TileCollisionSystem`。

**硬规则**：
- `AiTarget` 的**唯一写入口**是 `ActorIntentSystem`（意图采集出口）；`AiLocomotionSystem` 只读组件，
  **绝不自己重新索敌**（否则就是两个感知源，反应延迟/记忆/视野会两边各算一遍）。
- 目标丢失写 `Entity.None` 而不是移除组件（值写，不触发 chunk 迁移）。
- 移动侧不引入新数值常量：径向强度 = `clamp((dist - PreferredRange) / dist, -1, 1)`，
  分离权重 = `1 - d / SeparationRadius`，合并后整体限幅到 1。
- 参数全部走数值包：`StatId.PreferredRange`（0 = 一路贴脸）、`StatId.SeparationRadius`（0 = 关闭分离）。

**v1 上限**：直线追击 + 撞墙滑行（`TileCollisionSystem` 已有）。只有实测「贴墙卡死」才上网格 BFS/A*；
届时新增纯函数 + `AiLocomotionSystem` 里一个分支，不改 `MoveIntent` 契约。分离用「每帧预收集一次 AI 位置表」，
不是 O(n²) 的世界重扫。
**数据现状**：数值包尚未配置 `PreferredRange` / `SeparationRadius`，默认 0（贴脸冲刺 / 无分离）；
内容任务补表值即生效。

---

## 7. 渲染与特效架构

### 7.1 现状

| 项 | 值 | 来源 |
|---|---|---|
| 渲染器 | `Forward Plus`（Forward+） | `project.godot` → `config/features` |
| 当前驱动 | Ubuntu 24.04 走默认 **Vulkan**（引擎在 Linux 无覆盖时自动选择） | `rendering/rendering_device/driver` |
| Windows 驱动（历史配置） | `d3d12` | `rendering/rendering_device/driver.windows` |
| 拉伸模式 | `canvas_items` + `aspect=expand` | `display/window/stretch` |
| 物理 | `Jolt Physics` | `physics/3d/physics_engine` |
| 自定义 shader | 0 个 | — |
| GDExtension | 未建立 | — |

### 7.2 目标：三级升级路径（成本从低到高，**禁止跳级**）

```text
 级别 0  引擎现成能力（默认，绝大多数情况够用）
   |   标准材质 / StandardMaterial3D / 内置后处理（SSAO/SDFGI/Glow/DoF）
   |   GPUParticles3D、MultiMesh 实例化、WorldEnvironment
   ▼  什么时候升级：需要「多个标准 pass 的组合」但引擎没有现成开关
 级别 1  引擎扩展点（优先！不碰引擎源码）
   |   CompositorEffect（Godot 4）→ 在渲染管线中插入自定义 RD pass
   |   RenderingServer / RenderingDevice 直接建 RID（纹理、compute、buffer）
   |   自定义 gdshader（空间/画布）+ 材质参数动画
   ▼  什么时候升级：CompositorEffect 无法表达（需要改渲染管线的 pass 顺序/内部实现）
 级别 2  引擎 fork（最后手段，需 Lead 批准）
   |   记录：fork 分支名、基线版本 4.7.2-stable、patch 清单、能否上游化
   |   必须在 native/ 或 tools/ 留下 patch 与重建说明
```

| 级别 | 判定条件 | 代码位置 | 审批 |
|---|---|---|---|
| 0 引擎现成 | 能通过材质/环境/实例化达成 | `shaders/`、`scenes/` | 无需 |
| 1 扩展点 | 需要自定义 pass 或 RD 资源，但**不改引擎内部** | `shaders/` + 必要时 `native/` | 任务内自决，回写本节 |
| 2 fork | 必须改引擎 C++ 内部 | 引擎 fork 仓 + `native/` | **Lead 仲裁** |

### 7.3 Shader 清单（v1，全部「未落地」）

| 名字 | 用途 | 文件 | uniform 来源 | 状态 |
|---|---|---|---|---|
| `toybox_lit.gdshader` | 低多边形玩具质感主体（硬边 + 柔和 GI） | `shaders/toybox_lit.gdshader` | `MaterialDef`（Excel→`.tres`） | ❌ 未落地 |
| `outline_pass.gdshader` | 描边（法线外扩 / 屏幕空间） | `shaders/outline_pass.gdshader` | 描边宽度/颜色 ← `EffectDef` | ❌ 未落地 |
| `hit_flash.gdshader` | 受击白闪/染色 | `shaders/hit_flash.gdshader` | `flash_amount`、`flash_color` ← `EffectDef` | ❌ 未落地 |
| `dither_fade.gdshader` | 死亡/刷新溶解（玩具碎块消散） | `shaders/dither_fade.gdshader` | 噪声贴图、阈值曲线 ← `EffectDef` | ❌ 未落地 |
| `ground_grid.gdshader` | 地面网格/房间边界提示 | `shaders/ground_grid.gdshader` | 颜色、线宽 ← `Palette` | ❌ 未落地 |
| `post_color_grade.gdshader` | 色调映射/色彩分级（CompositorEffect 内） | `shaders/post_color_grade.gdshader` | LUT 纹理、强度 ← `EnvironmentDef` | ❌ 未落地 |

> **命名铁律**：`<feature>_<pass>.gdshader`（规则2）。
> **uniform 铁律**：所有可调参数必须是 `uniform`，由 `.tres` 或代码注入，**禁止**在 shader 里写死数值（规则4）。

### 7.4 特效架构

```text
 逻辑层（Combat/Actor）只发事件，从不直接播粒子
        │  C# event: DamageApplied / ActorKilled / ActorSpawned
        ▼
 IEffectSpawner （表现层门面，Game.Actor 或独立 VFX 模块）
        │  按 EffectDef 查表：粒子资源 / 材质闪 / 震屏 / HitStop / 音效 / 飘字
        ▼
 EffectDef (.tres, 由 Excel Effects 表生成)
    ├── particleScene  : PackedScene（GPUParticles3D）
    ├── flashMaterial  : Material
    ├── hitStopMs      : float
    ├── knockback      : float
    ├── shakeIntensity : float
    └── sfxId          : String
```

约束：**表现层单向消费**——特效不得回写战斗数值；同一帧同一目标的多条伤害事件需要合并（避免叠爆闪光）。

### 7.5 约束

- 渲染相关代码若进 C#，只允许**配置与调用**；真正的逐帧 pass 逻辑进 `native/`（GS003）。
- 不允许在 `_Process` 里每帧 `new` 任何 RD 资源，RID 生命周期必须显式管理。
- 任何新增 shader 必须登记到 7.3 表，并写清 uniform 来源。
- 当前 Ubuntu 24.04 开发机走默认 **Vulkan** RHI；`project.godot` 的 Windows 驱动覆盖仍是历史 `d3d12`（迁移待统一）。写 shader 优先使用通用 `gdshader` 特性，不绑定单一 RHI。

#### 7.5.1 窗口 → 视口：**`stretch/mode` 必须是 `disabled`**

`project.godot` 的 `[display]` 段：

```ini
window/size/viewport_width=1600
window/size/viewport_height=900
window/size/resizable=true
window/stretch/mode="disabled"
window/stretch/aspect="expand"
```

**为什么不能用 `canvas_items`**（2026-11-06 用户实测 bug，已修）：
`stretch/mode="canvas_items"` 的语义是「把内容渲染到一张**固定基准分辨率**的画布，再缩放贴到窗口」。
一旦没显式写 `viewport_width/height`，基准就落到引擎默认的 **1152×648**，于是：

| 拖到的窗口 | 实际 3D 视口 | 现象 |
|---|---|---|
| 1280×720 | 1152×648 | 画面被放大 |
| 1920×1080 | **1152×648** | 窗口变大了，画面**一点没变**，只是被拉伸 |
| 1280×1024 | 1152×921 | 只有高度跟着动，宽度锁死 |

**这就是「拖动窗口不修改渲染画面」的根因**：视口尺寸被钉死，相机看到的范围自然不变。

**为什么本项目可以直接关掉 stretch**：本作是纯 3D 俯视射击，HUD 是**自绘 `Control`**
（`CharacterHudDrawer` 在 `_Draw` 里按自身 `Size` 重建几何，本来就会自适应），
不存在需要像素级缩放的 UI 栅格图。关掉之后 `视口尺寸 == 窗口尺寸`，窗口多大就渲染多大。

> **相机视野仍独立控制**：`TopDownCameraRig` 用 `KeepAspect = Height` + 正交 `Size`
> 决定「看到多大一片世界」。窗口变宽 → 横向看到更多（正确行为）；想改视野范围改 `OrthoHeight`，
> 不要改 stretch。

**回归探针**：`tools/probes/viewport_resize_probe.gd`（只读探针，规则1 白名单 `tools/probes/**`）。
带窗运行（**不能加 `--headless`**，没有 DisplayServer 就没有窗口可测）：

```bash
# 当前 Ubuntu 未安装 Godot（迁移待补齐）；安装后（或沿用 Windows 引擎命令时的等价写法）：
godot --path . --script tools/probes/viewport_resize_probe.gd
```

它把窗口依次设成 1280×720 / 1920×1080 / 1280×1024 / 800×450，每次读回
`root.get_visible_rect().size`，断言**视口 == 窗口**。实测对照：
`canvas_items` 下 **4/4 失败**（视口恒为 1152×648），`disabled` 下 **4/4 通过**。

> **这类 bug 编译、日志、架构守卫都发现不了**——stretch 配错不报任何错，只是静默缩放。
> 所以必须靠「设尺寸 → 读回尺寸 → 比对」的探针来钉住，不能只靠肉眼。

#### 7.5.2 窗口 → 2D 自绘图：**`Node2D` 子节点拿不到布局尺寸**

`stretch/mode` 修好只保证「视口跟着窗口变」，**不代表画在视口里的东西也跟着变**。
`DungeonMap2D` 的地图是 `DungeonMap2DView`（`Node2D`）用 `DrawRect` 逐格画的，格子边长固定 `16px`，
所以窗口拉大时**已经铺满的视口里插进一片空白，图本身一像素没变**。

根因在容器协议上，不在绘制代码：

| 事实 | 后果 |
|---|---|
| `Node2D` **没有**布局尺寸（`Size` 属于 `Control`） | `ScrollContainer` 只能拿 `GetRect()` 当内容大小 |
| 内容大小 = 图的像素尺寸 | 图放大 → 内容变大 → 滚动区跟着变大 |
| 滚动区永远「刚好装下」图 | **图既缩不小也放不大**，形成自洽的死结 |

正确做法是**用父容器自己的 `Size` 当可视区**——它才是真正的窗口，`ScrollContainer`
自己的尺寸由 `HBoxContainer` 布局决定，与内容无关：

```csharp
// 在 _Process 里轮询，而不是订阅信号：
// ScrollContainer 尺寸变化 → 子节点变化，两者都不保证发出可用信号，
// 每帧一次比较 + 极少次 QueueRedraw，成本可忽略。
Godot.Control? host = GetParent() as Godot.Control;
FitToViewport(host.Size);   // clamp(min(可用宽/格数, 可用高/格数), 下限, 上限)
```

三个配套决定：

1. **上限 `MaxCellPixels=40`**：小地图在 4K 窗口里无限放大只会变成马赛克块，夹上限后居中显示。
2. **滑条一动就关掉 `AutoFit`**：手动调过像素 = 用户接管，之后窗口缩放不再覆盖他的选择。
3. **`SetValueNoSignal` 回填滑条**：自动算出的值要反映到 UI 上，但不能再触发一次「用户改了滑条」。

**④ 右侧图例列（2026-11-11）**：图例原先压在地图下方、三行横排、字号 11，
用户反馈「标注字太小」并要求「不要放到底部，放到地图右侧，那里空了一大片」。

| 项 | 改前 | 改后 | 为什么 |
|---|---|---|---|
| 位置 | 地图下方（`y = 地图高 + 18`） | **地图右侧空白列**（`x = 地图宽 + LegendTopGap`） | 右侧本就空着整列；放下方会抬高整张图，还把图例挤成一条横带 |
| 排布 | 三行横排 | **竖排**：标题 → 分隔线 → 「房型 / 格子」组 → 「物件」组 → 分隔线 → 4 条统计 | 竖排一行一项，不受窗口宽度影响，窄窗口也不会换行错位 |
| 字号 | `11`（写死在 `DrawString`，列宽按「一字≈字号」估） | **`DebugUiStyle.FontLegend = 20`**；列宽用 `Font.GetStringSize` **实测**最长一行 | 写死列宽在字号放大后会把「不可破坏 / 秘密通道」裁掉半截，而**裁掉不报错** |
| 缩放算式 | 只给滚动条与下方图例让高度 | **横向让出图例列**：`(可视宽 − 滚动条 − LegendMinColumnWidth − LegendTopGap) / 地图宽` | 不让宽度，图例列会伸出可视区被 `ScrollContainer` 裁掉，并逼出横向滚动条 |
| 底板 | 无（文字直接浮在窗口底色上） | **不透明深底** `LegendPanelColor` | 半透明底板实测整列平均亮度只有 51/255，与窗口灰底糊成一片 |

自检断言（无图形环境也能验）：`DungeonMap2DDebugScene` 打印
`legend[rightOfMap=True inside=True x=403-663 of 1192] legendFont=20`——
**「图例在右侧」这种改动最坏的长相是「画到视口外去了」：画面空白、日志全绿**，所以要断言位置，而不只是断言「画过了」。

实测：1600×900（地图 12×28 格）→ 图 = 379×884 px、图例列 x∈[403,663]、文字行高 20–22 px；
1920×1080 → 图 = 456×1064 px、图例列 x∈[480,740]。`dungeon_map_autofit_probe.gd` 四种窗口 **4/4 通过**。

实测探针 `tools/probes/dungeon_map_autofit_probe.gd`（12×28 格地图）：

| 窗口 | 可视区 | 格子 | 图尺寸 |
|---|---|---|---|
| 800×450 | 452×450 | 14.64 px | 176×410 |
| 1280×720 | 932×720 | 24.29 px | 291×680 |
| 1600×900 | 1252×900 | 30.71 px | 369×860 |
| 1920×1080 | 1572×1080 | 37.14 px | 446×1040 |

四个尺寸全部「装得下」，且**大窗口格子必大于小窗口**（探针把这条写成断言）。
对照实验：撤掉改动后格子恒为 `16.00px`、图恒为 `192×448`，探针报 2 个失败——
说明它测的是真行为，不是自我确认。

**⑤ 墙圈可见性（2026-11-30）**：墙圈几何一直是正确的 —— `DungeonMapBuilder` 先整张画布填墙、再只挖房间本体，
`tools/dungeon_check --map` 实测 20 种子 **漏墙样本 0/20、占地圈不是墙 0/264**。但 2D 视图里
`WallColor` 默认是 `#21242B`，直接画在视口默认灰底上，用户反馈「我没看到啊？什么颜色的？」——
**规则实现了 ≠ 规则看得见**。修法不改生成器，只给墙一个稳定的对照面：

| 改动 | 值 | 为什么 |
|---|---|---|
| 先铺地图底色 `MapBackgroundColor` | `0.04 / 0.045 / 0.06` | 墙色与「视口默认灰」（随主题变）解耦，对比度可被算出来 |
| 墙格整格填满 | `cell`（不再留 `cell-1` 缝隙） | 一圈墙成为**连续实心带**；留缝时每格都是孤岛，环读不出来 |
| 只画贴着房间的那一圈墙 | `IsWallRing`：八邻域内有房间地面 | 生成器是「整张画布先填 Wall、再挖房间」，全画出来整片背景都成了墙色；深处填充不画，露出纯黑 |
| 墙格内嵌亮边 `WallEdgeColor` | `0.55 / 0.60 / 0.72` | 墙沿与地板交界一眼可辨，且不改变墙体主色 |

自检新增两项（无图形环境也能判定）：`walls=`（地图里墙格总数，为 0 即报错）与
`wallContrast=`（WCAG 相对亮度对比度 `(L1+0.05)/(L2+0.05)`，低于 3.0 直接 `PushWarning`）。
实测 `walls=4839 wallContrast=3.86`。**图例「墙」色块取自同一个 `WallColor`**，改色不会出现「图例与地图不同色」。

**⑥ 房型图例与门的显示口径（2026-11-30）**：用户点名的五种房间是 起始房 / 战斗房 / **奖励房** / 隐藏房 / Boss 房。

| 口径 | 做法 | 为什么 |
|---|---|---|
| 「奖励房」显示名 | `RoomCategory.Special` 的标签改为「奖励房」 | 底层枚举是存档/回放协议值，`只加不改`；奖励房与特殊房是同一个拓扑职责，只改人看的名字 |
| 标签唯一来源 | `RoomLegendEntries`（标签 → 类别）同时驱动图例绘制、列宽测量与自检打印 | 图例写一套、自检比另一套，分叉时两边都不会报错 |
| 「门」摆件 | **复用现有的 `DungeonCellKind.Door` + `RoomDoor`**，不新增第二种门 | 门是拓扑的一部分（开在哪面墙、通向谁），另造随机门会让同一概念有两份数据 |
| 「可以吃」 | **复用 `DungeonPropKind.Reward`**（可拾取、永不堵路） | 已有类型足以表达；新增 Edible 只会多一条与 Reward 重叠的摆放规则 |

自检新增三项：`roomLegend=`（必须等于五连串）、`doors=`（Door 格数）、`doorMismatch=`
（逐门用 `DoorCell` 反查 `KindAt==Door && DoorAt==d`，任何一扇对不上即报警）。
实测 `roomLegend=起始房/战斗房/奖励房/隐藏房/Boss房 doors=10 doorMismatch=0`；
`dungeon_check --props --seeds 20`：奖励 10.79/图、**物件压门 0、压非地面 0、通路未被堵死**。

**⑦ 第五类摆件：陷阱（2026-11-30）**：用户点名的摆件是「可破坏 / 不可破坏 / 可以吃 / 陷阱 / 门」。前四类与门都已有对应概念
（`Breakable` / `Solid` / `Reward` / `DungeonCellKind.Door`），只有陷阱是新增，因此只加一个枚举值，不新起一套摆件架构。

| 关注点 | 做法 | 为什么 |
|---|---|---|
| 摆放 | `DungeonPropPlanner` 末尾调用现有 `PlaceSingles`，独立随机流 `TrapSalt` | 加新类型不推后既有建筑/奖励序列；「陷阱」不是新的摆放约束 |
| 通行 | 与 `Reward` 一样**不挡路**：`requireConnectivity:false`，`DungeonCellSet` 也不把它变障碍 | 陷阱是踩上去触发，不是墙；若按阻挡物算，校验器与玩法会各说各话 |
| 起点房 | 沿用 `ShouldDecorate`（`PlaceInStartRoom=false`） | 出生点周围保持清爽；`PropCheck` 增加独立断言 |
| 2D 表现 | 红色叉号（两条对角线），图例「陷阱」 | 形状与圆点/方块/菱形区分，小屏和色弱也能认 |
| 3D 表现 | `DungeonTilePieces.TrapPieceName = "Bear Trap"`，高度比例 0.18，颜色 0.86/0.28/0.20 | 素材库里已有 `Bear Trap.glb`，不新造模型 |
| 数据 | `DungeonPropConfig.TrapsEnabled/TrapsPerRoom`、`DungeonOptions.PropTraps*`、`DungeonGenerationPreset` 的 `TrapsPerRoom` 掷骰 | 与其它摆件同一套可调参数 |

**同时修掉的静默缺陷**：字符画里 `B` 同时是「建筑摆件」和「Boss 房地板」的符号，
无头自检把 1215 个 Boss 地板数成了建筑（`props(B=1215 ...)`）。建筑字符改为 `D`，
自检改数 `D`/`t`；实测同一张图 `props(D=35 ... t=0)`，数量与 `DungeonMap.Props` 对得上。

实测：`dungeon_check --props --seeds 20` → 陷阱 **20.21/图**、物件堵死通路 0、压门 0、压非地面 0、**陷阱在起点房 0**；
`dotnet test` **589/589**、`dotnet build` 0/0、守卫 `errors=0`。

### 7.6 下一步

1. 先做**级别 0** 的 Toybox 观感基线：一套 `toybox_lit.gdshader` + `WorldEnvironment` 预设，跑通一个可看场景。
2. 做 `hit_flash.gdshader`（最常用、收益最高）。
3. 做 `outline_pass.gdshader`（Stylized 风格核心）。
4. 做第一个 `CompositorEffect`（后处理：色彩分级或 SSAO 调优），验证级别 1 通路。
5. 决定是否建 GDExtension 骨架（第一个「必须下沉」需求的触发器，见 9.4）。

---

## 8. UI 层（唯一允许 GDScript 的层）

### 8.1 现状

未落地，`scripts/ui/` 不存在。

### 8.2 目标：UI 的分界

```text
┌──────────────────────── 逻辑层（Game.Combat / Actor / Skill） ──────┐
│  HP、冷却、Buff 状态、伤害数字、波次进度 —— 真值在这里                │
└──────────────────────────────▲───────────────────────────────────────┘
                               │ 只读事件 + 只读 DTO / 视图接口
┌──────────────────────────────┴───────────────────────────────────────┐
│                     UI 适配层（scripts/ui/，C# 优先）                │
│  - 订阅事件（C# event 或 Godot Signal）                              │
│  - 把数据转成可显示字符串/进度条数值/图标 id                          │
│  - 节流（伤害数字合并、道具栏 0.1s 刷新）                             │
└──────────────────────────────▲───────────────────────────────────────┘
                               │ 只做「展示 / 输入采集」，不含规则
┌──────────────────────────────┴───────────────────────────────────────┐
│              UI 表现层（Control 节点 / .tscn / 可选 .gd）             │
│  - 布局、动画（Tween）、本地化、输入绑定                               │
│  - 纯布局脚本允许 .gd（白名单 scripts/ui/**，规则1）                  │
└──────────────────────────────────────────────────────────────────────┘
```

### 8.3 允许与禁止

| 允许 | 禁止 |
|---|---|
| `scripts/ui/**` 内使用 `.gd` 做**纯布局/纯动画/纯编辑器工具** | 在任何其他目录使用 `.gd`（GS001 error） |
| UI 层读取 `Game.Core` 的只读视图接口、`Game.Data` 的只读 DTO | `using Game.Combat` / `Game.Actor` / `Game.Skill` / `Game.Spawn`（GS004 warning） |
| UI 层用 Godot `Signal` 连场景树 | UI 直接改战斗数值、直接调 Combat 结算 |
| 同一子目录内统一一种语言 | 同一子目录 `.gd` 与 `.cs` 混用（GS002） |
| 编辑器插件（`addons/biu_biu_editor/`）用 C# `[Tool]` | UI 层引用 `Native.` 原生类（GS004） |

### 8.4 语言选型（UI 层内部）

| UI 子域 | 推荐 | 理由 |
|---|---|---|
| HUD（血量/弹药/冷却） | **C#** | 需要订阅逻辑事件、做节流，C# 类型安全 |
| 菜单 / 设置 / 存档选择 | **C#** | 与存档服务交互 |
| 纯视觉布局小部件（图标高亮动画、描边按钮） | **.gd 允许** | 无逻辑，改动快，热迭代 |
| 编辑器可视化调参面板 | **C# `[Tool]`** | 需要访问 `Game.Data` 类型 |
| 调试覆盖层（性能计数） | **.gd 允许** 或 C# | 非正式功能 |

### 8.5 约束

- **UI 不持有真值**：UI 显示的一切都必须来自逻辑层事件/DTO，UI 侧不缓存可写状态（除纯表现状态如动画进度）。
- **节流**：伤害飘字/血条变化必须合并刷新，避免每帧刷新 100 个 `Label`。
- **本地化**：可见文本不硬编码中文/英文，走本地化 key（`tr()`），key 与 Excel 的显示名列对应。
- **UI 性能预算见 9.2**，超了就降刷新频率而不是加线程。

### 8.6 下一步

1. 建 `scripts/ui/` 与 `scenes/ui/` 骨架，落第一个 HUD（血量 + 当前武器）。
2. 定义 `IHudDataSource` 只读接口（放 `Game.Core`），UI 只依赖它。
3. 定义本地化 key 规范，并在 Excel 显示名列落地。
4. 编辑器调参面板（`addons/biu_biu_editor/`）—— 让「数值/颜色/特效可视化修改」闭环（规则4）。

---

## 9. 性能基线与预算

### 9.1 现状

无任何可测内容，本节是**待验证的目标基线**。

### 9.2 目标预算（60fps @1080p，单帧 16.6ms）

| 阶段 | 预算 (ms) | 说明 |
|---|---|---|
| 逻辑 Tick（C#，Actor/Combat/Skill/Spawn） | **≤ 4.0** | 超了先优化，仍超则下沉 C++ |
| 物理（Jolt） | **≤ 2.0** | 大量抛射物时飙升，重点监控 |
| 动画 / 骨骼 | **≤ 2.0** | |
| 渲染提交（主线程） | **≤ 3.0** | 剔除、材质切换、多线程命令 |
| GPU | **≤ 10.0** | 与总预算重叠，实际以 GPU 帧时间为准 |
| UI | **≤ 1.0** | |
| 预留余量 | **≥ 2.0** | 突发特效、GC、加载 |

### 9.3 规模目标（v1 假设，可实测调整）

| 指标 | 目标上限 | 备注 |
|---|---|---|
| 同屏敌人 | **200** | 割草手感底线；超过走 C++/MultiMesh/Job 化 |
| 同屏抛射物 | **500** | 高频小实体的主压力点 |
| 同屏粒子系统 | **60** | GPUParticles3D，合并发射 |
| 命中事件/帧 | **300** | >300 需批处理伤害结算 |
| 帧率 | **1080p 稳定 60** | 不达标的优化顺序见 9.5 |

### 9.4 C# GC 分配预算与「何时下沉 C++」判据（★ 本章节为**唯一真源**）

> **★ 唯一真源声明**：本节（含 9.2 帧预算、9.3 规模目标、9.4 GC 预算与下沉判据）是**性能阈值的唯一真源**。
> `docs/rules/02-tech-selection.md` 等其他文档**只引用、不复制**具体数字——它们写「阈值见 `ARCHITECTURE.md` §9.2~§9.4」，避免两处数值打架。
> 调整阈值 = 改本节 + 变更日志留一行；**不要**去改 02 文档里的数字。

**GC 分配预算：**

| 指标 | 预算 | 判据 |
|---|---|---|
| 稳态每帧托管分配 | **≤ 32 KB/帧** | 超过 64 KB/帧 → 必须查分配热点 |
| 单帧 GC0 次数 | **≤ 1** | 连续多帧 GC0 → 立即修 |
| 每次 Tick 中 `new` 对象数 | **≤ 8**（热路径） | 超了就上对象池 / `record struct` |
| 单帧 C# 逻辑耗时占比 | **≤ 40%** 帧时间 | **> 50% 且已验证无分配可省 → 下沉 C++（规则2 判据）** |
| 单次热路径方法调用 | **< 10,000 次/帧** | **> 10,000 次/帧 → 考虑 C++ 批量实现** |
| 批量实体 | **< 200 个** | **≥ 200 且逐帧遍历 → 考虑 C++/MultiMesh** |

> **下沉判据总表（规则2 **唯一依据**，02 文档只引用不复制）**：
>
> | 触发条件（任一满足） | 动作 |
> |---|---|
> | 单帧热路径方法调用 > 10,000 次 | 考虑 C++ |
> | 批量实体 ≥ 200 且需要逐帧计算 | 考虑 C++ |
> | 需要 `RenderingDevice` / `RenderingServer` 直接操作 | **必须** C++（或在 CompositorEffect/`RenderingServer` C# 绑定可用时优先用绑定） |
> | 需要逐帧修改渲染管线 / 自定义 pass 内部实现 | **必须** C++（级别 1 或 2） |
> | Profiler 显示 C# 逻辑占比 > 50% | 下沉 C++ |
> | 稳态分配 > 64 KB/帧 | **先修分配**，不要急着下沉 |
>
> 这些阈值是**初始假设**，实测后在本节调整，并在变更日志留一行。
> **改这里的数字 = 全工程判据同步生效**；02 文档若出现与本节不一致的数字，**以本节为准**（并让维护 02 的人删掉重复数字）。

### 9.5 测量与优化顺序

1. **先测再改**：`Performance` 面板 + Godot Profiler + .NET `dotnet-trace`；
2. 优化顺序：**分配 → 算法 → 批处理/池 → 数据布局 → 语言下沉**（越往后越贵）；
3. 每次性能任务结束，把实测数字回写本节（「实测值」列）。

| 指标 | 目标 | 实测值 | 测于（任务/日期） |
|---|---|---|---|
| 逻辑 Tick | ≤ 4.0 ms | 待测 | — |
| GC 分配 | ≤ 32 KB/帧 | 待测 | — |
| 同屏敌人 200 帧率 | ≥ 60 | 待测 | — |

### 9.6 下一步

1. 建性能基线场景（`tests/` 或 `scenes/debug/`）：200 敌人 + 500 抛射物，可一键跑并在 HUD 显示帧时间。
2. 接一个 C# 侧分配计数器（`GC.GetAllocatedBytesForCurrentThread()`）到调试覆盖层。
3. 第一次实测后回写 9.5 的「实测值」列。

---

## 10. 已知技术债与风险

| # | 类型 | 描述 | 影响 | 缓解措施 | 状态 |
|---|---|---|---|---|---|
| R1 | 风险 | ~~工程完全空壳~~ **已关闭**：ECS 骨架（内核 + 宿主 + 首批系统）已落地，63 测试全绿 | — | — | **已关闭 2026-11-03** |
| R2 | 风险 | **`godot-cpp` 版本错配**：vcpkg port 只有 4.4 | GDExtension 无法编译 | ✅ **已解决**：上游**没有 4.7 分支**（4.x 分支最多到 4.5）。改为 `master` + **锁定 commit hash** + `-DGODOTCPP_API_VERSION=4.7`（master 内置 `extension_api-4-7.json`）。详见 `native/README.md` | **已关闭 2026-11-03** |
| R3 | 风险 | **GDExtension API json 未生成** | 首次 native 构建会阻塞 | ✅ **已绕开**：不需要 `--dump-extension-api`，godot-cpp master 自带 `extension_api-4-7.json`；`gdextension_interface.h` 用 `--dump-gdextension-interface` 生成（**写到 `--path` 根目录而非 cwd**，142,425 B 已就位） | **已关闭 2026-11-03** |
| R4 | 风险 | **d3d12 单 RHI**：只验证过 d3d12，若某 shader 依赖 Vulkan 特性会踩坑 | shader 返工 | 优先用通用 `gdshader` 特性；确需 Vulkan 特性时先评估切换 RHI 成本 | 开放 |
| R5 | 风险 | **.NET 10 + Godot 4.7.2 组合较新** | SDK 行为差异、`net10.0` 目标框架兼容 | 依赖本地离线 NuGet 源（`Godot.NET.Sdk.4.7.2` / `GodotSharp.4.7.2` / `Godot.SourceGenerators.4.7.2`），禁止公网拉包 | 开放 |
| R6 | 技术债 | **UI 层允许 GDScript 是双刃剑** | 语言分裂，逻辑易漏进 `.gd` | GS001/GS002/GS004 守卫 + 8.4 选型表 + 评审 | 开放 |
| R7 | 技术债 | **数据管线未实现**，Excel 真源为空 | 规则4 无法验证 | 第 4.8 节 5 步落地 | 开放 |
| R8 | 技术债 | **生成物路径 `data/generated/` 需在 `.gitignore`** | 若漏掉会污染仓库 | env-tools 任务已在 `.gitignore` 中处理，落地后复核 | 部分处理 |
| R9 | 风险 | **肉鸽确定性**：随机数分散使用会导致回放/种子不可复现 | 存档、日种子榜失效 | 全工程随机只经 `IRandomProvider`（第 3 节），禁用 `GD.Randf()` / `System.Random` 直接调用 | 开放 |
| R10 | 技术债 | **性能基线与实体上限均为假设值**（9.3/9.4） | 过早优化或过晚发现瓶颈 | 首次性能任务实测后回写 9.5 表 | 开放 |
| R11 | 技术债 | ~~无自动化测试~~ **已部分解决**：`tests/` 63 用例（内核/分层/确定性/零分配四类）+ `tools/check_all.ps1` 一键（build → 守卫 → test） | 仍缺 CI 串联 | 接 CI 只差一条流水线配置 | 🟡 部分关闭 |
| R12 | 风险 | **旧原型 `biu-biu`（全 GDScript，17 个 .gd）易被误抄** | 违反规则1 | 只读参考；禁止拷贝代码进本仓库（规则1 明文） | 开放 |
| R13 | 技术债 | **`scripts/core/ecs/components/OfficialComponents.cs` 把 11 个官方组件放在同一个文件**（ECS.md §4.2 要求「组件按名寻址」，文件粒度未约定） | 寻址不受影响；但「新增组件改几个文件」的走查答案会从 1 变成「1 个文件里的第 N 个 struct」 | 组件数 < 50 时保持现状（便于对照契约表）；超过后按用途拆 `components/transform/`、`components/combat/` 等子目录 | 开放（有意为之） |
| R14 | 技术债 | **`BiuBiuOrigin.csproj` 需手工维护**：本机 Godot `--build-solutions` 不写 `.csproj`/`.sln` | 引擎升级时需手工跟 SDK 版本；`DefaultItemExcludes` 写错会立刻 CS0579 | 已在 csproj 内注释写明原因与两个必排除目录（`.godot/**`、`tests/**`）；每次改此文件后必须 `dotnet build` 验证 | 开放 |
| R15 | 风险 | **ECS 批量求解器（C++）尚未接通**：`native/` 只有骨架与 `EcsBatchLayout` 头文件 | 性能路线 B/C 无法验证 | 先用纯 C# `ForEachJob` 跑满基线（§9.3 的 500 抛射物），实测不达标再下沉（规则2 判据） | 开放 |

---

## 26. 能力组合：能力 = 组件集合的**唯一声明点**（契约草稿，2026-11-11）

> **本章状态：契约草稿（DRAFT），代码 0 行。** 本章只钉**形状与签名**，实现由 engineer 按 §26.11 的实现清单落地；
> 落地完成后由实现方回写 §26.1「现状」与 §11 变更日志。
> **一句话**：`Capability` 是一个 `[Flags]` 位集；**每个位恰好对应一套固定的组件集合**；这套集合**只在一处声明**
> （`CapabilitySets`），**只在一次 `Create` 里被使用**（`CapabilityAssembler.Spawn`）。于是「新增一种能力」
> = 加一个位 + 加一行组件集合，系统代码 0 行或 ≤2 个文件（规则7 预算）。

### 26.1 现状（今天真实长什么样，含证据路径）

**结论：能力位已经有了，但它只活在「数据表 + 契约对象」里，进了 ECS 就消失。**

| # | 现状 | 证据（worktree `session/ecs-cap`，基线 `fceb76c`） |
|---|---|---|
| 1 | 数据侧有 7 个能力位：`Actor/Weapon/Projectile/Emitter/Trigger/Consumable/Structure`，`[Flags]`，注释明确写了「可任意组合」 | `scripts/core/Content/ObjectArchetype.cs:21-46` |
| 2 | 绑定时**只有 3 个位**被真正解释（`tag.actor`/`tag.weapon`/`tag.projectile` 各自决定一件事），`Emitter/Trigger/Consumable/Structure` 是**没人读的位**（这正是 §3.4-D「成员闭合」要拦的东西） | `scripts/data/Content/ContentBinder.cs`、`combat.xlsx/Tags.Group` |
| 3 | **运行期没有任何组件表达「这个实体有什么能力」**：系统只能靠「有没有某个组件」猜；能力与组件之间**没有一份可断言的映射** | 全仓 `grep capability` → `scripts/` 内 0 命中 |
| 4 | 「一类产物的组件集合」被**硬编码在 3 处**：`ContentSpawner` 的 3 个构造期数组 / `ActorAssemblySystem` 的 `List<ComponentType>` / `TrainingRoomScene` 的手搓实体 | `scripts/combat/Factory/ContentSpawner.cs:52-79`、`scripts/actor/ActorAssemblySystem.cs:324-350` |
| 5 | **平行契约（红线 11）已经成立**：子弹有三套组件集合（`ProjectileState` 契约式 / `Projectile` 命中快照式 / 「俩都没挂」的技能式），两条推进管线（`ProjectileSystem` vs `ProjectileAdvanceSystem`）并存，生产跑一条、契约测试跑另一条 | `scripts/combat/CombatComponents.cs:26-346`、`ProjectileSystem.cs`、`ProjectileAdvanceSystem.cs`、`CharacterSession.cs:396-413` |
| 6 | **漏配（红线 12）已经成立，但只落在契约路径**（2026-11-11 reviewer 订正适用范围）：`ContentSpawner.TrySpawnProjectile` 造出的子弹**没有 `Projectile`（命中快照）组件**，而 `HitDetectionSystem` 的查询是 `Query<Projectile, Transform3>` → **契约路径**（`ContentSpawner` + `CastSystem`/`EcsObjectFactory`）造的子弹在几何上永远打不中人。**现网生产路径（`FireProjectileSkill`）写了 `Projectile`，玩家/怪物开枪是能打中的** —— 两者不能混为一谈。子弹还白挂着一个 `Hurtbox`，等于「子弹能打到别的子弹」 | `ContentSpawner.cs:52-61`、`HitDetectionSystem.cs:79-81`、`FireProjectileSkill.cs:191-238` |
| 7 | **受击契约的字段被并发写**：`Hurtbox` 同时装「形状（Radius/Height）」与「受击状态（无敌帧/闪白/击退抗性）」，写入方至少 3 个（工厂、装配系统、将来的受击系统） | `scripts/core/ecs/components/OfficialComponents.cs:236-255`、`ActorAssemblySystem.cs:407-415` |
| 8 | **「0 兼做两种含义」（红线 15）已成立**：`WeaponState.AmmoMax <= 0` = 「不限弹」，而 `AmmoCurrent` 同时用 0 = 打空；`Hurtbox.FlashRemaining = 0` 既可能是「没闪白」也可能是「还没生成过」；`ProjectileState.Damage` / `Critical` / `DamageType` 在契约路径**从不写**，留着 default(0)（T221 起 `AmmoMax` 已删除，容量改为 `WeaponMagazine.Capacity` 派生，本条只剩历史意义） | `CombatComponents.cs:32-53`、`ContentSpawner.cs:131-150` |
| 9 | **「n 次原型迁移」已成立**：`ContentSpawner` 每造一个实体走 `CreateDeferred` 1 次 + `Set` 6~7 次（每次 `Set` 新组件都可能触发一次原型迁移） | `ContentSpawner.cs:122-159` |
| 10 | 数据侧已有但运行期**零读取**的列：`Weapons.SpreadDeg/Knockback/Recoil/HitRadius/Lifetime/Pierce/Bounce/Count`、`Projectiles.Pierce/Bounce` 的消费只在局部。（历史项：`characters.xlsx/Weapons` 与 `combat.xlsx/Weapons` 两张武器表并存的问题已由 T193 合并解决，见 §26.9-3） | `tools/data_pipeline/gen_combat_xlsx.py:91-121` |

> 上述 10 条里，第 5/6/8/9 条**全都是「没有唯一声明点」的直接后果**：没有一处地方能回答
> 「一颗子弹到底该带什么」，于是每条路径各自回答一次，答案各不相同。

### 26.2 目标（钉死成签名级契约）

#### 26.2.1 能力枚举 `Capability`（唯一位定义点）

```csharp
// scripts/core/Capability.cs  —— Game.Core（零 Godot、零上层依赖）
namespace Game.Core;

/// <summary>
/// 实体能力位。<b>一个位 = 一套固定组件集合</b>，集合的唯一声明点在
/// <c>Game.Combat.Factory.CapabilitySets</c>（§26.2.2）。
/// <para>
/// <b>为什么放在 Game.Core 而不用既有的 ObjectCapability</b>：ECS 里每个系统族
/// （Game.Combat / Game.Actor / Game.Skill / Game.Host）都要读它，而 Game.Core 是唯一不被任何族
/// 反向依赖的层（docs/architecture/ECS.md §3 分层矩阵）；ObjectCapability 是「内容作者视角」（Excel 能填什么），
/// Capability 是「运行期装配视角」（实体能做什么）—— 两者是<b>两个概念、两条契约</b>，不是同一概念的两种写法；
/// 它们的翻译恰好是 1 对 1 且可断言（§26.2.5）。
/// </para>
/// <para>显式赋位、只加不改：位值会进存档/回放快照，改动会让旧存档错位。</para>
/// </summary>
[System.Flags]
public enum Capability : uint
{
    /// <summary>无任何能力（数据错误或纯表现物件）。</summary>
    None = 0,

    /// <summary>有身份与出生位置：任何东西都得先「在世界里存在」。</summary>
    Presence = 1u << 0,

    /// <summary>可被世界命令移动（速度/意图/击退都从这里进来）。</summary>
    Mover = 1u << 1,

    /// <summary>有朝向目标（光标、锁定目标、AI 目标）。</summary>
    Aimer = 1u << 2,

    /// <summary>能开火：有武器状态与冷却。</summary>
    Firers = 1u << 3,

    /// <summary>开出的是「枪口发射」：需要枪口偏移 + 发射方向 + 散布。</summary>
    MuzzleLaunch = 1u << 4,

    /// <summary>产物会飞：需要弹道运动学参数。</summary>
    ProjectileMotion = 1u << 5,

    /// <summary>产出伤害：需要伤害快照（伤害/暴击/类型/来源武器）。</summary>
    OutgoingDamage = 1u << 6,

    /// <summary>能挨打：需要受击状态（无敌帧/闪白/击退抗性/最近伤害来源）。</summary>
    IncomingDamage = 1u << 7,

    /// <summary>有生死：血量 + 死亡状态。</summary>
    Health = 1u << 8,

    /// <summary>
    /// 有可被命中的**形状**（几何体）。与 <see cref="IncomingDamage"/> 分开：场景物有形状但不能挨打。
    /// <para>
    /// <b>为什么叫 <c>HitVolume</c> 而不叫 <c>Hurtbox</c></b>（2026-11-11 契约定稿，t1 预审 A1）：
    /// 组件 <c>Hurtbox</c> 与能力位若同名，在同时 <c>using Game.Core;</c> + <c>using Game.Core.Ecs;</c> 的文件里
    /// 读代码无法区分「位」和「组件」；更糟的是本能力被瘦身成「只有形状」之后，子弹**带组件却不带这个位**，
    /// 名字会说谎。能力位表达「我要一个命中体积」，组件表达「体积多大」，两者各叫各的名字。
    /// </para>
    /// </summary>
    HitVolume = 1u << 9,

    /// <summary>有阵营与数值包。</summary>
    Affiliation = 1u << 10,

    /// <summary>受意图驱动（玩家输入 / AI / 回放）。</summary>
    IntentDriven = 1u << 11,

    /// <summary>有技能包与五槽冷却。</summary>
    SkillCaster = 1u << 12,

    /// <summary>会被渲染（视图租约 + 外观）。</summary>
    Feedback = 1u << 13,

    /// <summary>纯表现产物（特效飘字）：只活一段时长，无判定、无伤害。</summary>
    Effect = 1u << 14,

    /// <summary>会老化消失（所有非持久实体都带它，子弹的弹道寿命也由它兜底）。</summary>
    Lifetime = 1u << 15,

    /// <summary>可作为熔炉产物被选中（与 Observer 互斥，见 §26.3 约束⑤）。</summary>
    Forgeable = 1u << 16,
}
```

#### 26.2.2 唯一声明点：`CapabilitySets`（一张静态表）

```csharp
// scripts/combat/Factory/CapabilitySets.cs  —— Game.Combat.Factory
namespace Game.Combat.Factory;

/// <summary>
/// <b>能力 → 组件集合的唯一声明点。</b>全工程只有这一个类能回答「某个能力位由哪些组件兑现」。
/// <para>
/// <b>为什么它不能是接口 + 多实现</b>（规则5 §3.4-A）：一旦允许「每个产物族各交一份表」，
/// 就退回到今天的 3 处硬编码，测试（契约式）与生产（技能式）会再次各自漂移 —— 这正是红线 11 的成因。
/// 所以它是 <c>static readonly</c> 的单例表，多态在<b>数据</b>（能力位组合）里，不在<b>表</b>里。
/// </para>
/// <para>
/// <b>为什么组件按能力逐项列出（而不是按产物列出）</b>：按产物列（子弹/怪物/特效各一套）会让
/// 「子弹也要挨打」这种组合变成第三套列表；按能力列，`Projectile | IncomingDamage` 的并集自动成立，
/// 与 §17 的「能力位可任意组合」同构。
/// </para>
/// <para>
/// <b>注册期 vs 运行期</b>：本表在 <see cref="Compile"/> 里一次性把 <see cref="System.Type"/> 翻成
/// <see cref="ComponentType"/> 并做闭包/互斥/尺寸断言；热路径只读编译结果（零反射、零分配）。
/// </para>
/// </summary>
public static class CapabilitySets
{
    /// <summary>按能力位声明组件集合（未列出的位 = 无组件，编译期报错要求显式写空）。</summary>
    public static readonly IReadOnlyDictionary<Capability, Type[]> Sets;

    /// <summary>互斥对：同时出现即断言失败（防「子弹也是角色」这类静默组合）。</summary>
    public static readonly IReadOnlyList<(Capability A, Capability B)> Exclusions;

    /// <summary>必需伴随：出现 A 就必须出现 B（否则某系统会静默跳过它）。</summary>
    public static readonly IReadOnlyList<(Capability Requires, Capability Required)> Requirements;
}
```

**组件集合逐位说明（为什么是这一组，每一行都要能回答「少了它，哪个系统会静默跳过」）**：

| 能力位 | 组件集合 | 为什么在这一组（少了它的后果） |
|---|---|---|
| `Presence` | `Transform3`、`Team`、`View`、`ViewAppearance` | 位置是唯一真值（ECS.md §4.2）；`Team` 缺 → `HitDetectionSystem` 的 `Query<Hurtbox,Team,Transform3>` 看不见它、敌我判定无从谈起；`View`+`ViewAppearance` 必须成对（§17.11 的历史事故：只有其中一个 = 实体静默隐身）。**`Scale` 在 `Transform3` 里必须显式写 `Vector3.One`**（default 是 0 ⇒ 消失） |
| `Mover` | `Velocity`、`MoveIntent` | 缺 → 所有推进系统查不到它，实体「站着不动」且不报错。**`MoveIntent` 同属移动栈**：意图是输入（WASD/AI 写），速度是结果（移动系统写），只给其一等于「有结果没输入」或「有输入没落点」（实现时实测缺 `MoveIntent` 会让玩家按键无效） |
| `Aimer` | `AimTarget` | 缺 → `AimAtCursorSystem`/AI 没有落点，射击方向只剩 `ActorIntent.AimX/Y/Z` 一条来源（今天正是这个分叉） |
| `Firers` | `WeaponState` | `WeaponState` 是冷却/弹药/蓄力的唯一宿主；缺 → `WeaponTriggerSystem` 的 `Query<WeaponState, ActorIntent>` 看不见它，「枪在手但永远不开火」。**它定义在 `scripts/actor/`、消费在 `scripts/combat/`**，方向合法（只向下依赖）；本表因此必须放在 `Game.Combat.Factory`（不能放 `Game.Core`，否则 `Game.Core → Game.Actor` 反向依赖会被 `LayerDependencyTests` 判红） |
| `MuzzleLaunch` | `MuzzleLaunch`（新组件，§26.2.4） | 缺 → 枪口偏移/散布只能局部从 `AimOffset`/`SpreadDegrees` 现算，`SpreadDeg` 成为死列（§3.4-C） |
| `ProjectileMotion` | `ProjectileMotion`（新组件，§26.2.4） | 缺 → 「飞」无从谈起；今天它被塞进 `ProjectileState` 的 6 个字段里，与「命中快照」抢同一个组件 |
| `OutgoingDamage` | `DamageProfile`（新组件，§26.2.4） | 缺 → 命中时拿不到「开火那一刻」的伤害/暴击/类型快照，会退化成命中时再查武器（飞行期间换武器/加 Buff 会污染已飞出的子弹） |
| `IncomingDamage` | `Hurtbox`（瘦身为纯形状）、`IncomingDamage`（新组件，§26.2.4） | 缺 → 无敌帧/闪白/击退抗性无处可写；今天它们挤在 `Hurtbox` 里与形状字段共用一个组件的写入权 |
| `Health` | `Health`（官方）、`DeathState`（新组件，§26.2.4） | `Health` 已有 `IsDead`，但**死亡原因/死亡帧**无处记（击杀统计、死亡动画、复活都需要）；把 `IsDead` 迁到 `DeathState` 后 `Health` 只留「当前/上限」 |
| `Hurtbox` | `Hurtbox` | 有形状 ≠ 能挨打：场景物、子弹今天都挂了 `Hurtbox`，于是命中检测把它们也当目标 |
| `Affiliation` | `Team` | 阵营是「我属于谁」，缺 → 敌对判定失效（T214：`Mana` 组件随法力系统一并删除；T252：`StatLayerSlots` 写只读组件删除） |
| `IntentDriven` | `ActorIntent` | 缺 → 输入/AI 的意图写不进去，`WeaponTriggerSystem` 的 `Query<WeaponState, ActorIntent>` 直接把它排除 |
| `SkillCaster` | `SkillState`、`ActorIdentity`、`ActorTag` | 缺 → `SkillCastSystem` 不可见，五槽冷却不成立。`ActorIdentity` 回答「我是哪一行角色」，`ActorTag` 回答「我是哪个变体」（HUD 小字 / 批量回收 / 夺舍归组） |
| `Feedback` | `View`、`ViewAppearance`（与 `Presence` 同一对，幂等并集） | 表现层只租不解释；成对缺失 = 隐身 |
| `Effect` | `Lifetime`、`View`、`ViewAppearance` | 特效 = 「活一段时间的可见物」，形状/伤害/受击一律**不带** |
| `Lifetime` | `Lifetime`（官方） | 到期销毁的唯一依据；子弹的「射程到期」由 `ProjectileMotion` 自己判，二者共用实体但不共用字段（单写入者见 26.3④） |
| `Forgeable` | （无组件） | 纯粹的「可被熔炉选中」标记，由装配期读内容契约（`ContentRegistry` 已在 T163 删除）；**不占实体字段** |
| `Actor`（组合位） | `Presence｜Affiliation｜Mover｜Aimer｜IntentDriven｜SkillCaster｜Firers？｜Health｜IncomingDamage｜Hurtbox｜Feedback` | 人物与怪物**同一套**（§15 已定），差异只在数据行与是否带 `Firers` |
| `Weapon`（组合位） | `Presence｜Affiliation？｜Firers｜MuzzleLaunch｜SkillCaster？` | 枪是「会开火的东西」，不必然可挨打、不必然可移动 |
| `Projectile`（组合位） | `Presence｜Affiliation｜Mover｜OutgoingDamage｜ProjectileMotion｜Feedback｜Lifetime` | 子弹**默认不带** `Hurtbox/IncomingDamage/Health`：子弹不该能被打、不该有血。**但需要 `Mover`**：`Velocity` 是弹道积分与命中检测的输入（推进系统每步写回它）；这里的 `Mover` 不含意图解算 —— 子弹的速度由弹道系统独占写入（§26.6 写入方表） |
| `Effect`（组合位） | `Presence｜Effect｜Lifetime｜Feedback` | 特效**不带**形状/伤害/受击 |
| `Prop`（组合位） | `Presence｜Affiliation？｜Hurtbox？｜Health？｜IncomingDamage？` | 可破坏物 / 场景遮挡：有形状、可选有血，但不可移动、不可开火 |

> **表里为什么没有 `Actor`/`Weapon`/`Projectile` 这些「产物名」**：它们是**组合位**（`Actor = 若干原子位的并集`），
> 以 `Capability.Actor = Presence | Affiliation | Mover | Aimer | ...` 的形式在同一枚举里命名（编译期算出的常量，不新增类型）。
> 于是「新增一种产物」= 在枚举里加一个组合常量，`CapabilitySets` 一行都不改。

#### 26.2.3 唯一工厂入口：`CapabilityAssembler.Spawn`（一次 `Create`）

```csharp
// scripts/combat/Factory/CapabilityAssembler.cs  —— Game.Combat.Factory
namespace Game.Combat.Factory;

/// <summary>
/// <b>能力组合的唯一工厂入口</b>：给定能力位 + 一份<b>全部字段都填好</b>的初始值（<see cref="SpawnInit"/>），
/// 一次性建出实体。
/// <para>
/// <b>为什么必须是「一次 Create」而不是 Create 之后 n 次 Set</b>：内核的每次 `Set` 会添加组件 ⇒ 触发一次
/// 原型迁移（搬迁整行 chunk 数据）。今天的 `ContentSpawner` 是 1 次 `CreateDeferred` + 6~7 次 `Set`；
/// 能力组合只会让这个数字继续涨（子弹以后还要带伤害/枪口/受击）。一次 `CreateDeferred(组件表)` + 一次
/// 按列写初值，迁移次数恒为 0。
/// </para>
/// <para>
/// <b>为什么初值用「预分配缓冲」而不是泛型参数</b>：内核只提供 ≤3 元泛型重载，而子弹需要 9~12 个组件；
/// 用 <see cref="SpawnInit"/> 把值先写进缓冲、再按能力表的顺序一次性落地，能保持「零泛型爆炸 + 零装箱」。
/// </para>
/// </summary>
public sealed class CapabilityAssembler
{
    /// <summary>构造：编译能力表并做缺口/互斥/尺寸断言（失败立刻抛，不留到首帧）。</summary>
    public CapabilityAssembler(World world);

    /// <summary>
    /// 建一个实体：走 <c>World.Commands</c>（帧末落地，遍历期间调用安全）。返回的实体在提交前不可解引用。
    /// </summary>
    /// <param name="capabilities">能力位组合（未声明的位在编译期已断言）。</param>
    /// <param name="init">初值载体：每个组件一个字段，<b>缺一不可</b>（见 §26.3① 的补全语义）。</param>
    /// <param name="reason">产出原因（诊断/回放：技能开火 / 熔炉到期 / 刷怪 / 关卡摆放）。</param>
    /// <param name="produced">新建实体（帧末才真正存在）。</param>
    public bool TrySpawn(Capability capabilities, in SpawnInit init, SpawnReason reason, out Entity produced);

    /// <summary>只算「这个组合会用到哪些组件」，不建实体（断言/诊断/编辑器预览用）。</summary>
    public ReadOnlySpan<ComponentType> ComponentTypesOf(Capability capabilities);

    /// <summary>编译期断言结果（缺口/互斥/尺寸），首帧诊断为 0 才是健康的。</summary>
    public CapabilityAudit Audit { get; }

    /// <summary>本帧被拒绝的创建次数（能力组合不支持某产物时的计数，<b>恒为 0</b> 才健康）。</summary>
    public int RejectedCount { get; }
}
```

```csharp
// scripts/combat/Factory/SpawnInit.cs —— 初值载体（纯值类型，构造期一次预分配，稳态零分配）
namespace Game.Combat.Factory;

/// <summary>
/// 一次创建的初值：<b>每个组件一个字段</b>，缺省值全部取「显式无」的哨兵（§26.3②）。
/// 字段与 <see cref="CapabilitySets"/> 一一对应 —— 表里有的组件这里必有字段（编译期由用例钉住）。
/// </summary>
public struct SpawnInit
{
    public Transform3 Transform;          // Position/Rotation/Scale，Scale 必须 One
    public Team Team;                     // 阵营
    public Velocity Velocity;             // 仅 Mover
    public AimTarget Aim;                 // 仅 Aimer
    public WeaponState Weapon;            // 仅 Firers
    public MuzzleLaunch Muzzle;           // 仅 MuzzleLaunch
    public ProjectileMotion Motion;       // 仅 ProjectileMotion
    public DamageProfile Damage;          // 仅 OutgoingDamage
    public Hurtbox Hurtbox;               // 仅 Hurtbox（纯形状）
    public IncomingDamage Incoming;       // 仅 IncomingDamage
    public Health Health;                 // 仅 Health
    public DeathState Death;              // 仅 Health
    public Lifespan Lifetime;             // 仅 Lifetime（见 §26.2.4 的「寿命一分为二」）
    public View View;                     // 仅 Feedback
    public ViewAppearance Appearance;     // 仅 Feedback
    public ActorIntent Intent;            // 仅 IntentDriven
    public SkillState Skill;              // 仅 SkillCaster
    public ActorIdentity Identity;        // 仅 Affiliation/SkillCaster
}
```

#### 26.2.4 四个（+2 个配套）通用组件契约

> **命名纪律**：组件 = 裸 struct 名、**无 `Component/Data` 后缀**、**正好一个 `[Identity] Owner` 在第一位**、
> 零方法、零托管引用（ECS.md J2）。单位一律**米 / 秒 / 度 / 米每秒 / 度每秒**，与 §25 方砖米制一致。
> 「默认值来源」一律写 Excel 列名；**列名 = 唯一真源**，代码里不出现默认数值（规则4）。

**(a) `DamageProfile` —— 产出伤害的快照**

```csharp
// scripts/combat/Components/DamageComponents.cs
namespace Game.Combat;

/// <summary>产出伤害：开火/铸造那一刻定死，随产物一起飞，命中结算只读它（不再回查武器）。</summary>
public struct DamageProfile
{
    [Identity] public Entity Owner;

    /// <summary>单发伤害（未计护甲；已含暴击倍率）。</summary>
    public float Amount;
    /// <summary>本次是否暴击（开火瞬间掷一次骰）。</summary>
    public bool Critical;
    /// <summary>暴击倍率（1 = 不暴击；&gt;= 1 由数据保证）。</summary>
    public float CriticalMultiplier;
    /// <summary>伤害类型（抗性查表用）。</summary>
    public DamageType Type;
    /// <summary>来源武器槽位号（`ContentIndex` 武器表下标；-1 = 非武器产出，如环境/技能）。</summary>
    public int SourceWeaponSlot;
    /// <summary>来源武器实体（可为 <c>Entity.None</c>）。</summary>
    public Entity SourceWeapon;
    /// <summary>命中时的击退力度（米；0 = 不击退，由受击方按抗性换算）。</summary>
    public float Knockback;
    /// <summary>穿透剩余次数（0 = 命中即消耗；-1 保留给「无限穿透」，由数据显式配置）。</summary>
    public int PierceLeft;
}
```

| 项 | 契约 |
|---|---|
| 单位 | `Amount` 点、`Knockback` 米、`CriticalMultiplier` 倍、`PierceLeft` 次 |
| Excel 列 | `Weapons.BaseDamage`（→ `Amount`）/ `Weapons.Knockback` / `Weapons.Pierce` / `Weapons.DamageType`；暴击来自 `StatId.CritChance/CritMultiplier`（T193 起武器侧不再有暴击列）。**T203 起子弹行不再有伤害/穿透**：首发与词条派生子弹都从发射者 `WeaponState.ContractSlot` 的武器契约快照 |
| 默认值来源 | **没有任何代码内默认值**；装配期由 `ValueResolver.Resolve` 求值一次，缺列 ⇒ 数据校验期报错（不写 0） |
| 不变量 | ① `Critical ⇒ CriticalMultiplier >= 1`；② `Type != DamageType.None`（`None` 只用于「本产物不产伤害」，而这种产物**不带**本组件）；③ `SourceWeaponSlot < 0 ⇔ SourceWeapon == Entity.None`；④ 本组件**只在铸造期写一次**，运行期零写入方（命中系统只读） |
| 单写入方 | `CapabilityAssembler`（铸造系统经它调用） |

**(b) `IncomingDamage` —— 受击状态**

```csharp
/// <summary>受击状态：谁能打我、我现在能不能被打、我刚被谁打过。与 <see cref="Hurtbox"/>（形状）分开。</summary>
public struct IncomingDamage
{
    [Identity] public Entity Owner;

    /// <summary>无敌帧剩余（秒；&gt; 0 时命中检测直接跳过，连"打中不扣血"的音效都不出）。</summary>
    public float InvulnerableRemaining;
    /// <summary>无敌帧总时长（秒；= 0 表示这套数据没有无敌帧，「重置」时用它还原）。</summary>
    public float InvulnerableDuration;
    /// <summary>受击闪白剩余（秒；逻辑层不解释，表现层读）。</summary>
    public float FlashRemaining;
    /// <summary>闪白总时长（秒；= 0 = 本实体不闪白）。</summary>
    public float FlashDuration;
    /// <summary>击退抗性（0 = 完全免疫，1 = 完整承受）。</summary>
    public float KnockbackResistance;
    /// <summary>最近一次受击的来源实体（<c>Entity.None</c> = 从未受过击；「一次性伤害来源」的唯一出口）。</summary>
    public Entity LastAttacker;
    /// <summary>最近一次伤害快照（护甲前的数值；用于复活/统计/护盾回放）。</summary>
    /// <summary>最近一次受击的时间步（世界固定步计数；0 = 从未受击，步计数从 1 开始）。</summary>
    public int LastHitStep;
}
```

| 项 | 契约 |
|---|---|
| 单位 | 时间秒、抗性无量纲 0..1、伤害点、步整数 |
| Excel 列 | 无敌帧读 `StatId.HurtInvulnTime`（**已存在**）；闪白时长读 `StatId.HitFlashDuration`（**OQ-3 待补**，缺则装配失败而不是填 0）；`KnockbackResistance` 来自 `StatId.KnockbackResist`（过渡期回退 `ArmorFlat`，见 §26.9-4） |
| 默认值来源 | 装配期从数值包读；**没有数值包 ⇒ 装配失败**（不允许「0 就当没有」） |
| 不变量 | ① `InvulnerableRemaining <= InvulnerableDuration`、`FlashRemaining <= FlashDuration`；② `LastAttacker == Entity.None ⇔ LastHitStep == 0`；③ 写入方唯一：`IncomingDamageSystem`（受击结算）；装配期写初值不算运行期写入 |
| 单写入方 | `IncomingDamageSystem`（新，§26.6） |

**(c) `DeathState` —— 生死状态**

```csharp
/// <summary>死亡状态：是否已死 / 因何而死 / 死在第几步。与 <see cref="Health"/>（当前值/上限）分开。</summary>
public struct DeathState
{
    /// <summary>「未死」的显式取值：与任何 <see cref="Cause"/> 合法值不撞。</summary>
    public const byte NotDead = 0;

    [Identity] public Entity Owner;

    /// <summary>是否已被判定死亡（同一帧多颗子弹只结算一次）。</summary>
    public bool IsDead;
    /// <summary>死亡原因（<see cref="NotDead"/> = 未死；其余为 <see cref="DeathCause"/> 的取值）。</summary>
    public DeathCause Cause;
    /// <summary>死亡发生在第几步（0 = 未死；世界固定步计数）。</summary>
    public int DiedStep;
    /// <summary>击杀者（<c>Entity.None</c> = 非他人击杀：自杀/环境/数据清除）。</summary>
    public Entity Killer;
}

/// <summary>死亡原因枚举。**每个成员必须有实现**（§3.4-D）：无实现就删成员，不许落进静默 default。</summary>
public enum DeathCause : byte
{
    None = 0,        // 未死（= DeathState.NotDead）
    Damaged,         // 血量被打到 0
    OutOfBounds,     // 出界（关卡边界）
    Expired,         // 寿命到期
    Despawned,       // 主动销毁（换关/回收）
    Scripted,        // 剧情/调试强制
}
```

| 项 | 契约 |
|---|---|
| Excel 列 | 无数值列；`DeathState` 由 `Health` 派生（`Health.Current <= 0 ⇒ Damaged`）。死亡表现走 `VisualPacks.AnimClips` 的 `death` 剪辑 |
| 不变量 | ① `IsDead ⇔ Cause != None`；② `IsDead ⇒ DiedStep >= 1`；③ `!IsDead ⇒ DiedStep == 0 && Killer == Entity.None`；④ 只写一次（终态，不允许复活原地改：复活 = 新建实体） |
| 单写入方 | `DamageResolutionSystem`（受击侧结算）；过期/出界由各自系统调用其**同一个** `DeathResolution.Kill(...)` 静态入口 |

**(d) `MuzzleLaunch` —— 枪口发射参数**

```csharp
/// <summary>枪口发射：开火时的出生点、方向、散布。开火一刻求值一次后写进产物，之后不变。</summary>
public struct MuzzleLaunch
{
    [Identity] public Entity Owner;

    /// <summary>枪口在「朝向坐标系」里的偏移（米）：+Z 前、+X 右、+Y 上。零向量 = 枪口就是实体原点。</summary>
    public System.Numerics.Vector3 Offset;
    /// <summary>枪口朝向偏移（四元数；Identity = 与实体朝向一致，斜置枪管用）。</summary>
    public System.Numerics.Quaternion RotationOffset;
    /// <summary>散布全角（度；0 = 完全精准；开火时在 ±一半 内均匀取样）。</summary>
    public float SpreadDegrees;
    /// <summary>单次发射的弹数（1 = 单发；&gt;1 = 霰弹/连发档位）。</summary>
    public int ProjectileCount;
    /// <summary>后坐力（米；施给发射者，具体位移由移动系统按质量换算；0 = 无）。</summary>
    public float Recoil;
    /// <summary>本次开火的随机种子（开火瞬间从 <c>IRandomProvider</c> 取一次；回放靠它复现散布）。</summary>
    public uint SpreadSeed;
}
```

| 项 | 契约 |
|---|---|
| 单位 | 偏移米、角度度、弹数个、后坐力米 |
| Excel 列 | `Weapons.SpreadDeg`（→ `SpreadDegrees`）/ `Weapons.Count`（→ `ProjectileCount`）/ `Weapons.Recoil`；**枪口偏移与枪口旋转本轮补列** `Weapons.MuzzleOffset`（`vec3` 规则值）/ `Weapons.MuzzleRotation`（`quat` 规则值），见 §26.10 OQ-1 |
| 不变量 | ① `SpreadDegrees ∈ [0, 360)`；② `ProjectileCount >= 1`（近战/瞬时投送也按 1 处理，**不许用 0 表示「不发射」——那是「没有 Firers 位」**）；③ `SpreadDegrees > 0 ⇔ SpreadSeed != 0`；④ 本组件在「武器持有者」身上由装配写入，运行期**只读**；开火系统把散布结果写进产物的 `Transform3.Rotation`，不回写本组件 |
| 单写入方 | `CapabilityAssembler`（装配）；消费方 `FiringSystem` |

**(e) `ProjectileMotion` —— 弹道运动学**

```csharp
/// <summary>弹道运动学：速度/射程/重力/追踪/已飞距离。**唯一**的运动学真源（今天散落在 ProjectileState 的 6 个字段里）。</summary>
public struct ProjectileMotion
{
    [Identity] public Entity Owner;

    /// <summary>运动模式（Straight/Homing/Falling/Wave/Boomerang/Orbit/Spiral/Anchor）。</summary>
    public Game.Core.Content.ProjectileMotionKind Mode;
    /// <summary>发射瞬间的基准速率（米/秒）。所有模式围着它做加减。</summary>
    public float BaseSpeed;
    /// <summary>射程上限（米；&lt;= 0 = 只看寿命，不看射程）。</summary>
    public float RangeMeters;
    /// <summary>已飞距离（米；由 <c>ProjectileMotionSystem</c> 累加，唯一写入）。</summary>
    public float Traveled;
    /// <summary>重力加速度大小（米/秒²；仅 Falling 使用，方向固定 -Y，填负数 = 上升）。</summary>
    public float Gravity;
    /// <summary>追踪转向速率（度/秒；仅 Homing 使用；0 = 不追踪）。</summary>
    public float HomingTurnDegrees;
    /// <summary>发射瞬间的朝向（单位向量；Wave/Orbit/Spiral/Boomerang 的「原始轴」）。</summary>
    public System.Numerics.Vector3 LaunchDirection;
    /// <summary>已飞行时长（秒；Wave/Spiral 的相位、Anchor 的淡出用它）。</summary>
    public float Age;
    /// <summary>剩余穿透/弹跳次数（命中系统消费后递减；-1 = 无限，由数据显式配置）。</summary>
    public int PierceLeft;
    public int BounceLeft;
    /// <summary>熔炉链深度（顶层 0；子弹再射子弹 +1，防无限递归）。</summary>
    public int ChainDepth;
}
```

| 项 | 契约 |
|---|---|
| 单位 | 速度米/秒、距离米、重力米/秒²、转向度/秒、时间秒 |
| Excel 列 | `Projectiles.Motion`（→ `Mode`）/ `Lifetime`（→ `Lifespan`）；`Speed` / `Radius` / `Pierce` / `Range` 来自武器行（T203 起子弹行不再重复定义战斗数值）。**T206 起词条派生子弹与首发共用同一数值入口**：武器基础值 × `StatScale.DamageMul` × 角色 `StatId.DamageMul`，暴击在铸造时用同一掷骰规则快照 |
| 默认值来源 | 全部经 `ValueResolver.Resolve` **在发射瞬间求值一次**并写进组件（`rand:` 类规则不得每步重算 —— 会让弹道逐帧漂移） |
| 不变量 | ① `BaseSpeed > 0`（0 速度的产物不许存在：那是特效不是子弹）；② `Traveled >= 0` 且 `Traveled >= RangeMeters > 0 ⇒ 本步末销毁`；③ `Mode == Falling ⇔ Gravity != 0`；④ `Mode == Homing ⇔ HomingTurnDegrees > 0`；⑤ `LaunchDirection` 为**单位向量**；⑥ `PierceLeft/BounceLeft >= -1` |
| 单写入方 | `ProjectileMotionSystem`（推进+累加，唯一运行期写入方）；`MuzzleLaunch` 的散布在**铸造瞬间**定进 `Transform3.Rotation`，之后 `ProjectileMotion` 不再改朝向（Homing 除外，仍由同一系统写） |

**配套两个组件（为满足「不许并存两套契约」必须一起收敛）**

```csharp
/// <summary>寿命：把官方 <see cref="Lifetime"/> 的语义<b>显式化</b>为「一物一份」，并区分「射程到期」与「时间到期」。</summary>
public struct Lifespan
{
    [Identity] public Entity Owner;
    /// <summary>剩余秒数。</summary>
    public float RemainingSeconds;
    /// <summary>总秒数（重播/统计用）。</summary>
    public float TotalSeconds;
    /// <summary>到期原因（由 <c>LifespanSystem</c> 写进 <see cref="DeathState.Cause"/>）。</summary>
    public DeathCause ExpireCause;
}

/// <summary>产出记录：这次铸造是<b>谁、在什么时候、按什么能力组合</b>造出来的（诊断/回放/回归用例读它）。</summary>
public struct SpawnTrace
{
    [Identity] public Entity Owner;
    /// <summary>本实体的能力位组合（= 造它时传进来的位集；运行期只读）。</summary>
    public Capability Capabilities;
    /// <summary>产出原因。</summary>
    public SpawnReason Reason;
    /// <summary>创建发生在第几步。</summary>
    /// <summary>来源实体（子弹 = 射手；特效 = 触发者；<c>Entity.None</c> = 关卡摆放）。</summary>
    public Entity Source;
}
```

> **`SpawnTrace.Capabilities` 是「能力位进了 ECS」的唯一落点**：系统不再靠猜组件，可以直接
> `Query<SpawnTrace>().With(...)` 或读它做断言；它也是 §26.3① 那条「漏配断言」的运行时依据。

#### 26.2.5 `ObjectCapability → Capability` 的 1 对 1 翻译（数据 ↔ 运行期）

| Excel 能力位（`ObjectCapability`） | 运行期能力位（`Capability`） | 说明 |
|---|---|---|
| `Actor` | `Presence｜Affiliation｜Mover｜Aimer｜IntentDriven｜SkillCaster｜Health｜IncomingDamage｜Hurtbox｜Feedback` | 人物/怪物同源 |
| `Weapon` | `Presence｜Firers｜MuzzleLaunch｜SkillCaster？` | `SkillCaster` 仅当该行同时是 Actor |
| `Projectile` | `Presence｜Affiliation｜OutgoingDamage｜ProjectileMotion｜Feedback｜Lifetime` | 不带 `Hurtbox/IncomingDamage/Health` |
| `Emitter` | `Firers｜MuzzleLaunch`（无 `Presence` 时自动补 `Presence`） | 今天没人读的位，本轮**显式落地**（§3.4-D） |
| `Trigger` | **本轮抛中文异常**（`CapabilityBinder.Map` 遇 `Trigger` → `ContentException("能力位 Trigger 本轮未实现：触发是「事件 → 铸造」的数据行，不是组件集合；在实现之前不允许静默映射成 None")`） | 预审 A4 采纳：映射成 `None` 等于用「静默 default」吞掉一个枚举成员（红线 14）。`combat.xlsx` 当前无物件带 `Trigger` 位，所以抛异常不会误伤已有数据；将来真要用时再给它补一个能力位。 |
| `Consumable` | `Presence｜Lifetime｜Feedback` + `Prop` 可选 | |
| `Structure` | `Presence｜Affiliation？｜HitVolume｜Health？｜IncomingDamage？` | 不可移动、不可开火 |
| `None` | **断言失败**（`None` 物件只允许作为 `Effect`，否则数据错误） | 由 `CapabilityBinder.Map` 判（见下方「谁判 None」） |

**`ObjectCapability.None` 由谁判**（预审 A4）：`CapabilityBinder.Map` 收到 `None` 就抛中文异常；
唯一的放行路径是调用方**显式**走 `Capability.Forgeable`/`Effect` 组合位（§26.2.2 的 `Effect` 组合位自己带 `Presence`），
也就是「没有能力位的物件」必须由铸造方在装配期指名「我要它当特效」，不许靠"恰好什么都没填"推断。

**编译期防撞车**（预审 A1 的机器检查）：用例 `CapabilityMember_DoesNotCollideWithComponentOrNamespace` —
对 `Capability` 的每个成员名，断言它不等于任何 `unmanaged` 组件的类型名，也不等于 `Game.Actor` / `Game.Core` 里已有的命名空间末段。

**翻译的唯一入口**：`CapabilityBinder.Map(ObjectCapability) → Capability`（`scripts/data/Content/`），
由 `ContentBinder` 在绑定期调用；`combat.xlsx/Objects` 不新增列（数据侧零改动）。

### 26.3 五条硬约束（全部**机器可查**，不靠 Review 记性）

| # | 约束 | 机器可查手段（哪条用例/断言会红） |
|---|---|---|
| ① | **同类产物必带同一套组件**（规则5 §3.4-B）：子弹/怪物/特效/武器必须带 §26.2.2 表里声明的**全集**，漏配在**工厂层**断言，不是在渲染层 | `CapabilityAssembler` 构造期 `Audit`（编译期）+ 用例 `Assembler_EveryCapability_MatchesDeclaredSet`（造出每一种组合，断言 `World` 里组件种类**完全相等**，多一个少一个都红）+ `Spawner_ProjectileIsHittableAndHitsTargets`（端到端：契约路径造出的子弹必须真的能打中，这是今天 #6 漏配的直接回归） |
| ② | **显式「无」取值**（§3.4.2）：每一处「没有」都是与所有合法值不撞的哨兵，**不许 0/空串兼做两种含义** | 哨兵表（§26.8）+ 用例 `NoValue_Sentinels_DoNotCollide`（反射枚举所有组件的「无」常量，断言不与任何合法取值相撞）；已有反例（`AmmoMax<=0`、`FlashRemaining=0`、`WeaponId=0`）在本轮一并改为哨兵 |
| ③ | **一次 Create**：能力组合的所有组件写在**同一次** `CreateDeferred` 里，禁止「先建后补」 | 用例 `Assembler_MigratesZeroTimes`：`WorldStats` 的原型迁移计数在造 N 个实体前后**增量必须为 0**（今天的 `ContentSpawner` 是 6~7 次/实体，会红） |
| ④ | **每个组件有且只有一个写入方系统**：`CapabilitySets` 的每一行在文档里都登记「唯一写入方」；全仓同一组件出现 2 个 `World.Set` 写入点即违规 | 用例 `Writers_OnePerComponent`（扫描 `scripts/**` 里 `World.Set<X>`/`Commands.Set(entity, new X` 的调用点，对照 §26.7 写入方表）；文档侧由本节表格 + 实现时更新 `docs/architecture/ECS.md` §4.2「谁写」列 |
| ⑤ | **规则7 预算**：新增一种能力 = 1 个 `[Flags]` 位 + 1 行组件集合（+ 至多 1 个新组件 struct 与它的写入方系统），**系统代码 0 行或 ≤2 个文件** | 用例 `NewCapability_TouchesAtMostTwoFiles`：对比 `Capability` 枚举成员数与 `CapabilitySets` 行数是否相等（漏一行的位 = 编译期断言）；并在 PR 自检里填「新增一种能力的文件清单」（`docs/rules/06` §8 登记表） |

> 约束⑤的**验收口径**（避免自欺）：新增 `Capability.Burnable` 这类「纯数据型能力」= 0 个代码文件（位 + 行）；
> 新增 `Capability.PhysicsGrab` 这类需要新逻辑的能力 = 组件 1 个文件 + 系统 1 个文件 = **2 个文件**，且
> **不得修改** `CapabilityAssembler` / `CapabilitySets` 以外的既有文件。

### 26.4 一帧内的新顺序（能力系统挂在哪）

```text
PreUpdate        CastSystem          → CapabilityAssembler.TrySpawn（子弹/怪物/特效，一次 Create）
                 SkillCastSystem     → 五槽门控 → CastQueue
FixedUpdate      ProjectileMotionSystem（原 ProjectileAdvanceSystem 的更名）
                 HitDetectionSystem  几何命中 → HitBuffer（只写 IncomingDamage/ProjectileMotion 的"待消费"标记）
                 IncomingDamageSystem  ← 新：无敌帧/闪白/击退抗性推进 + 最近来源
                 DamageResolutionSystem← 新：读 HitBuffer + DamageProfile，扣 Health，写 DeathState
                 LifespanSystem       ← 新：唯一递减 Lifespan，到期 → DeathState.Cause=Expired
Update           FiringSystem        （原 WeaponFireSystem 的更名：只读 MuzzleLaunch）
                 FeedbackSystem      （原 ImpactEventSystem：读 DeathState/Flash 出发事件与特效）
```

> **T20 更新（2026-11-30）**：`CastSystem` / `CastQueue` / `WeaponFireSystem` 已删除，运行期开火只有一条链路（`ActorIntent → WeaponTriggerSystem → SkillCastSystem → FireProjectileSkill`，见 §34/§35）。下面的流程图保留为当时的设计记录。

顺序纪律：**伤害结算必须在命中检测之后、生命周期销毁之前**；`IncomingDamageSystem` 在命中检测**之前**
推进一步（否则「这一帧的无敌帧」到底算不算，会随系统顺序漂移）。

> **T206 更新**：`DamageResolutionSystem` 按**固定步游标**消费 `HitBuffer`，同一批命中只结算一次。
> 缓冲只在 Update 组的 `ImpactEventSystem` 清空，而一个渲染帧可能跑多个固定步；没有游标时同一批命中会被重复扣血
> （不报错，只表现为掉帧时伤害翻倍）。清空权仍唯一归表现层。

### 26.5 与既有组件的关系（谁保留 / 谁废弃 / 为什么 —— 红线 11）

| 既有组件 | 处置 | 理由（不许并存两套平行契约） |
|---|---|---|
| `Projectile`（hero-1 的命中快照） | **废弃** | 它的 11 个字段全部有归属：`Team→Team`、`Damage/Critical/DamageType/WeaponId→DamageProfile`、`Radius→Hurtbox`（作为「产物的几何形状」，见 §26.9-1）、`Speed/RangeMeters/Traveled→ProjectileMotion`、`Spent→` 改由 `ProjectileMotion.PierceLeft < 0` 派生、`ShooterIndex/ShooterGeneration→` 改存 `SpawnTrace.Source`（`Entity` 本身已含 index+generation，原先是「怕被当成句柄解引用」才拆成两个 int；现在由 `World.IsAlive` 复核）。**保留它就是保留第二套子弹契约** |
| `ProjectileState`（契约式） | **拆分后废弃** | 契约槽位 `ContractSlot` 与 `ArchetypeDefId` → 迁进 `SpawnTrace`（+ `ContentSlot`）；`Damage/Radius` → `DamageProfile`/`Hurtbox`；`Speed/RangeMeters/Traveled/Gravity/HomingTurn/BaseSpeed/Age/LaunchDirection→ProjectileMotion`；`Lifetime→Lifespan`；`Pierce/Bounce/ChainDepth→ProjectileMotion`；`Critical/DamageType/WeaponId→DamageProfile`；`Spent→` 派生。**拆分是为了让「命中快照」与「运动学」各自只有一个写入方** |
| `ProjectileSystem`（hero-1 推进） | **删除** | 与 `ProjectileAdvanceSystem` 是两条推进管线（同一颗子弹被推进两次 = 速度翻倍）。只保留一条，改名 `ProjectileMotionSystem` |
| `ProjectileAdvanceSystem` | **保留并改名** → `ProjectileMotionSystem` | 它是对的（固定步长 + 契约驱动 + 到期派生）；把「到期」同时写 `Lifespan/DeathState` 即可 |
| `WeaponState` | **保留** | 冷却与弹匣余量是「Firers」能力的运行时状态（`CooldownRemaining/AmmoCurrent`）；**弹匣容量是派生值**（`WeaponMagazine.Capacity`，T221 删除了缓存的 `AmmoMax`） |
| `WeaponStats` | **保留，降级为「装配期的中间产物」** | 它活在 `scripts/actor/`（被测试工程直接编译、不许引用 `Game.Data`），是「数据 → 组件」的接缝，出厂即被 `CapabilityAssembler` 拆进 `WeaponState`/`MuzzleLaunch`/`DamageProfile`；**不允许它在运行期被系统读取**（今天的 `FireProjectileSkill` 读它，是第二条开火路径的根） |
| `Hurtbox` | **保留，瘦身为「纯几何」** | 只留 `Radius/Height`（`Height=0` 表示纯球体）。`InvulnerableRemaining/FlashRemaining/KnockbackResistance` **迁进 `IncomingDamage`**；语义从「有 Hurtbox 就能挨打」改为「有 Hurtbox 才有形状」，**能不能挨打由 `IncomingDamage` 的存在表达**（于是子弹/场景物不再被命中检测当成目标） |
| `Health` | **保留，只留 `Current/Max`** | `IsDead` 迁进 `DeathState`（死亡原因/步数无处安放，且 `IsDead` 会被「过期销毁」误用） |
| `Lifetime`（官方） | **保留但只给「非游戏物件」用**（视图壳、调试实体）；游戏实体统一用 `Lifespan` | 今天 `ProjectileSystem` 与 `LifetimeSystem` **抢同一颗子弹**的寿命字段（注释里写明了这条坑）。`Lifespan` 让「谁递减」唯一 |
| `WeaponFireSystem` / `WeaponFireRules` / `WeaponValues` | **保留并改名** → `FiringSystem`（T20 落地时改为：`WeaponFireSystem` 删除；`WeaponFireRules` / `WeaponValues` 保留并接入 `WeaponTriggerSystem`） | 逻辑不变（触发方式/冷却/蓄力），只把枪口偏移与散布从「局部现算」改为读 `MuzzleLaunch` |

> **T67 落地（2026-12-01）**：`Hurtbox` 已按本表瘦身为纯几何（只剩 `Radius/Height`），三个死副本字段删除；受击窗口 / 闪白计时 / 击退抗性的唯一真源是 `IncomingDamage`。
> 表现层新增 `ActorViewDirector.ApplyHitFlash`：每帧读 `IncomingDamage.FlashRemaining`，把该视图子树的所有 `MeshInstance3D.MaterialOverride` 换成 `GameViewOptions.HitFlashColor` 的无光照纯色材质；闪白结束时清掉该视图的外观缓存条目，由下一次 `ApplyAll` 按原外观重建。
> **反馈参数一律不进组件**：闪白时长来自数值包 `StatId.HitFlashDuration`，击退来自 `Weapons.Knockback × (1 - StatId.KnockbackResist)`；颜色是可由 `.tres` 覆盖的表现参数。不同怪物类型因此天然有不同反馈（例如 `goblin` 0.05s / 抗性 0.1，`ogre` 0.10s / 抗性 0.75），不需要按类型写代码分支。

**内容槽位怎么办（`ContentSlot`）**：`ProjectileState.ContractSlot/ArchetypeDefId`、`WeaponState.ContractSlot/ArchetypeDefId`
这 4 个 int 统一迁到一个窄组件：

```csharp
/// <summary>内容槽位：这个实体对应内容表里的哪一行（装配期解析，运行期只读）。取代散落在各组件里的 *DefId。</summary>
public struct ContentSlot
{
    [Identity] public Entity Owner;
    public int ContractSlot;      // 能力相关契约下标（Weapon/Projectile 二选一，由能力位决定；-1 = 无）
    public Capability ContractKind; // 说明 ContractSlot 指向哪张表（只能是 Weapon 或 Projectile 位）
}
```

### 26.6 唯一写入方系统清单（约束④的落地表）

| 组件 | 唯一运行期写入方 | 只读者 |
|---|---|---|
| `Transform3` | `ProjectileMotionSystem`（子弹）/ `MovementSystem`（角色） | 其余全部 |
| `Velocity` | `MovementSystem` | 表现层插值、命中检测（不读） |
| `WeaponState` | `FiringSystem` | HUD |
| `MuzzleLaunch` | （装配写入，运行期零写入） | `FiringSystem` |
| `ProjectileMotion` | `ProjectileMotionSystem`（运动学 + `LockedTarget` 重选/清空）/ `HitDetectionSystem`（命中响应字段：`PierceLeft/PierceSpent/BounceLeft/BounceCommitted/ChainLeft/Returning/LastHitTarget/RedirectRequested/LockedTarget` 初值） | 表现层 |
| `DamageProfile` | （装配写入，运行期零写入） | `DamageResolutionSystem`、`FeedbackSystem` |
| `IncomingDamage` | `IncomingDamageSystem` | `HitDetectionSystem`（读无敌帧）、`FeedbackSystem` |
| `Health` | `DamageResolutionSystem` | HUD、`DeathState` 派生 |
| `DeathState` | `DeathResolution.Kill(...)`（唯一静态入口，被伤害/寿命/出界三处调用） | 表现层、回收系统 |
| `Lifespan` | `LifespanSystem` | HUD |
| `Hurtbox` | （装配写入，运行期零写入） | `HitDetectionSystem` |
| `Team` | 夺舍系统（唯一） | 命中检测 |
| `View` | `VisualBridge`（宿主） | — |
| `ViewAppearance` | `CapabilityAssembler`（装配写入） | `ActorViewDirector` |

### 26.7 扩展成本核对（规则7 实操数字）

| 我想做 | 改哪里 | 代码文件数 |
|---|---|---|
| 一颗「会爆炸、爆炸后射出碎片」的子弹 | **已不支持**：`Projectiles` 已无 `OnExpire/OnHit*` 派生列（T194）；派生只能走技能施放词条（`characters.xlsx/Skills.Affixes`） | — |
| 一只「持枪射击的怪物」 | `characters.xlsx` + `combat.xlsx/Objects` 加行 | **0** |
| 一只「会挨打的子弹」（弹幕对撞玩法） | `combat.xlsx/Objects.Tags` 给该行加 `tag.hurtable`（`Capability += IncomingDamage`） | **0** |
| 新增一种能力「灼烧」（伤害 Tick） | `Capability` 加一位 + `CapabilitySets` 加一行（组件 `BurnState`）+ 一个 `BurnSystem.cs` | **2**（规则7 预算上限） |
| 新增一种能力「击退」（无新状态） | `Capability` 加一位 + `CapabilitySets` 加一行 | **0**（复用 `Velocity`） |
| 新增一件武器 / 一个特效 | Excel 加行 | **0** |

### 26.8 显式「无」取值表（约束②的落地清单）

| 概念 | 哨兵 | 与哪些合法值不撞 |
|---|---|---|
| 无实体 | `Entity.None` | 所有真实实体 |
| 无内容槽位 | `ContentSlot.NoSlot = -1`（`ContractSlot` 使用） | 0 是合法下标 |
| 无限弹药 | `WeaponState.AmmoUnlimited = -1`（`WeaponMagazine.Capacity` 的返回值） | `AmmoCurrent >= 0` |
| 无限穿透/弹跳 | `-1` | `>= 0` 的剩余次数 |
| 非武器产出 | `DamageProfile.SourceWeaponSlot = -1` | 0 是合法武器下标 |
| 未死 | `DeathState.NotDead = 0`（`Cause == None`） | 其余 `DeathCause` 成员从 1 起 |
| 从未受击 | `LastAttacker = Entity.None` + `LastHitStep = 0`（步计数从 1 起） | — |
| 无外观 | `ViewAppearance.UnresolvedVisualSlot = -1`（已落地） | 0 是合法外观槽 |
| `None` 伤害类型 | `DamageType.None` **只允许**出现在「不带 `DamageProfile`」的实体上 | 带组件时由断言拒绝 |

### 26.9 已知取舍与坦白（不粉饰）

**§26.9-3（T193 结论）· 两张武器表已合并：`characters.xlsx/Weapons` 删除，`combat.xlsx/Weapons` 唯一真源**

- **数据**：`characters.xlsx/Weapons` 整表删除。`combat.xlsx/Weapons` 吸收 `PelletsPerShot`（→ `WeaponContract.MultiProjectile`）与 `ArtPack`（T197 删除 `Objects` 后成为武器外观唯一来源；本轮只落字段，运行期消费在 T197 接线）。
- **引用**：`VariantAssembly.Weapon`、`SkillLoads.WeaponId`、`Equipments.WeaponId` 三列的数据值直接改指 `combat.xlsx/Weapons.Id`（当前唯一值 `rifle_202`）；`CombatWeaponId` 关联列删除。
- **代码**：`ContentIndexWeaponContracts.TryResolveByDefId` 不再两级查找，一次 `WeaponSlotOf` 直查；`CharacterWeaponSpec` 类、`Assemblies.FindWeapon/RegisterWeapon`、`CharacterContentSet.BuildCombatWeaponIdMap` 全部删除。
- **装配期参数**：`WeaponStats` 收缩为纯 DTO（只剩 `SpreadDegrees` + `PelletsPerShot`），由 `ContentWeaponStatsSource` 从 `WeaponContract` 填；`IWeaponStatsSource` 形状不变。`IWeaponReader`/`ComponentWeaponReader`（全仓零调用方）删除。
- **选人面板**：`CharacterSelectCatalog.Build(content, IWeaponContractSource)`，伤害取 `WeaponContract.Damage`、冷却取 `WeaponContract.FireDelay`。
- **射速唯一真源**：`combat.xlsx/Weapons.FireInterval = 0.14`；`SkillLoads.CooldownSeconds` 必须与之相等，由校验器 `check_weapon_cooldown_matches_skillload` 跨表检查（现在比较 combat Weapons 与 SkillLoads 两张表，不再有中间表）。
- **历史补记**：旧的两级链时代曾登记 5 个零读取方列（`BulletSpeed`/`RangeMeters`/`CriticalChance`/`CriticalMultiplier`/`ProjectileRadius`）与「11 行 characters 映射 8 行 combat」的数值变化表；这些债务随整表删除一并消失，不再是现行状态。


**§26.9-7（2026-11-12 t11 落地）· 「枚举白名单登记了却没生效」+ 防止复发的元检查**

**病历（真实性最高优先级：这是本项目第二次抓到同一形态，且第一次就是 t10 的 `ShotCooldown`）**

`characters.xlsx/SkillLoads.Kind` 列的表头写着 `enum:SkillKind`，值域 `data / fire_projectile / dash`。
运行期完全支持 `dash`：`scripts/host/composition/ContentSkillFactory.cs:55` 定义 `KindDash = "dash"`，
`:76-79` 真的 `return new DashSkill(...)`；表里 **7 行** 写着 `dash`（`player_kit` / `test_hero_kit` /
`test_hero_tank_kit` / `test_hero_agile_kit` / `test_hero_lucky_kit` / `chosen_kit` / `test_hero_elemental_kit`，Slot 全是 `Dash`）。

但校验器 `ENUMS["SkillKind"]` 只有 `["data", "fire_projectile"]` —— **漏了 `dash`**，
而校验器却一路 `OK: 5380` 全绿。两件事同时成立，原因只有一个：

> **`validate_skillloads` 从头到尾没对 `Kind` 列调用过一次 `as_enum`。**
> 白名单登记得对不对**根本不影响结果，因为它压根没被读过**。

这正是红线 14 的形态：「校验器声称自己有白名单，实际那句话没生效」。
运行期症状是**沉默的**：`ContentSkillSet.Build` 把认不出的 Kind 交给工厂，工厂对未知种类返回
`NullSkill`（占住槽位、冷却照走、施放不产出），只把 SkillId 记进 `skipped` 列表。于是写错一个字母的后果是
「这个槽按下去没反应」—— 不抛异常、控制台干净、最难排查。

**逐条修复**

| # | 族 | 病 | 修法 |
|---|---|---|---|
| 1 | `SkillKind` | 白名单漏 `dash`，且 `Kind` 列无 `as_enum` | `ENUMS["SkillKind"]` 补 `dash`；`validate_skillloads` 里 `kind = as_enum(..., "SkillKind")` |
| 2 | `StatId` | `ENUMS["StatId"] = []`（一个恒空、永远匹配不上任何值的登记项），真实白名单是另一份 `STAT_IDS` | 启动时 `ENUMS["StatId"] = sorted(STAT_IDS)` 回填，两份在物理上不可能再不一致；`validate_statpacks` 补 `report.ok()`（此前「命中词表」这个**成功从未被计数**） |
| 3 | `TagTier` | 登记了，无 `as_enum` | **不是病**：白名单由运行期绑定器把关（`ContentBinder.LoadRules` 用 `TagTiers.Parse`，认不出直接抛 `ContentException`）；工具侧由 `check_tag_tiers` 查「层与轴自洽」。登记进 `ENUM_FAMILY_ALTERNATE_PATH` 并写明路径 |

**防复发：`check_enum_wiring`（元检查）**

A 里那句「扫一遍全仓同类缺口」如果只是一次性人工扫描，下一轮照样会复发。所以把它固化成每次运行都跑的检查。
**扫描口径写进了代码注释**（`validate_content_xlsx.py` 的 §5.5 开头），要点：

- **证据一（静态）**：用 `ast` 数 `as_enum(...)` 的调用点，取第 7 个实参（族名）。
  **不用 grep** —— grep 分不清「定义」与「使用」（`def as_enum(` 本身也命中），也数不出某个族有几处；
  注释掉一整行后 grep 照样命中（注释里也有那串字），`ast` 不会。
- **证据二（运行期）**：该族对应的表**本次真的被读到了**。
  只查证据一会得到**永远为真的假检查** —— `as_enum` 的调用点在 `validate_*` 里，而那些函数只有对应表
  读成功后才被调用。`ENUM_FAMILY_WIRED_BY_SHEET` 就是「族 → 需要哪张表被读到」这本账。
- **两条台账互相反查**：`ENUMS` 里每个族必须**恰好**落在「有 `as_enum`」或「登记了替代路径」之一；
  两边都不在 = 登记了没人管（报错），两边都在 = 台账自相矛盾（报错）。所以想摘掉一个族，
  只能在 `ENUM_FAMILY_ALTERNATE_PATH` 里公开写明理由，**不能悄悄漏掉**。
  台账里出现 `ENUMS` 中不存在的族 = 腐烂（报错，同 `DEAD_COLUMN_EXEMPTIONS` 的反查）。
- **反向**：每个声明为 `enum:` 的列，必须落在一个「登记了族」且「本次真的验证过」的族上；
  生成器的表若还没同步，就由**生成器内存预览比对**（`_preview_generated_rows`，跑一遍生成器写到临时目录）覆盖。

**自证（三条，全部实跑，输出已核对）**

1. 正向变异：把 `SkillLoads` 第 6 行（`player_kit`）的 `Kind` 改成 `dash_typo`
   → `[错误] characters.xlsx/SkillLoads 第6行F列（player_kit.Kind）: 「dash_typo」不是 SkillKind 的成员（允许：data/fire_projectile/dash）`，exit 1；
   还原后 `git status --porcelain data/excel/characters.xlsx` 为空、校验器回到 `OK: 6079`。
2. 反向变异：删掉 `validate_skillloads` 里那行 `as_enum(..., "SkillKind")`
   → `枚举族「SkillKind」在 ENUM_FAMILY_WIRED_BY_SHEET 里声称有人校验，但本文件里**找不到任何 as_enum(..., "SkillKind") 调用点**`，exit 1。
3. 孤儿变异：删掉 `ENUM_FAMILY_ALTERNATE_PATH["StatId"]`
   → `枚举族「StatId」登记在 ENUMS 里，但**既没有任何 as_enum 调用点，也没有登记替代路径**`，exit 1。

⚠️ 三次变异都先过 `ast.parse()` 语法闸门才跑：**崩溃不是报错**（本轮 captain 与我都踩过「字典语法改坏，
exit 1 其实是 `SyntaxError`」的坑，差点误判为「检查变红了」）。

检查数 **5380 → 6079**（多出来的主要是生成器预览的逐格枚举比对，以及 `StatPacks.StatId` 成功路径终于被计数）。

**同轮发现、本轮不实现（已报 captain 排期，不要以为它们在生效）**

1. **`DashSkill` 的数值来源是「表里没有列」而不是「有列没人读」**：`StatId.DashSpeedMul`(1055) /
   `DashDuration`(1056) 有真实读取方（`scripts/skill/DashSkill.cs:179/184`），但它们只存在于
   `StatPacks` 的行里，而 `player_base` 包**这两行都没有** —— 只有 `test_hero_*_base` 与 `chosen_base` 配了。
   `DashSkill.CanCast` 对 `DashDuration <= 0` 直接返回 `false`，于是 **`player_hero`（`player_kit`，`Kind=dash`）
   的冲刺按下去永远不生效**，且不报错。这是红线 15 的形态（未配置退化成合法取值）。修法应当是
   「技能包声明了 `Kind=dash` ⇒ 其角色的数值包必须同时有 `DashSpeedMul` 与 `DashDuration`」的构建期成组检查
   （对照 `validate_hurt_feedback_group` 的写法）。
2. **`ENUM_FAMILY_WIRED_BY_SHEET` 的「表名」两义未消除**：`characters.xlsx/StatPacks` 与
   `combat.xlsx/StatPacks` 同名，台账只能按表名记一次。目前两种读法都不漏报（`validate_statpacks`
   对两张表各调一次，两张都读到才算接上），但要改成按 `(文件名, 表名)` 记账，得先让 `Table` 带上文件名
   —— 属可扩展性整理，非本轮。
3. `ENUM_FAMILY_ALTERNATE_PATH` 里 `TagTier` 那一条的措辞尚未在 `check_tag_tiers` 里加交叉断言
   （例如「若 `TagTier` 被加进 `as_enum` 就必须同步删掉这条登记」），目前靠台账双向反查覆盖。


1. **`Hurtbox` 的双重语义只解决了一半**：本轮把它瘦身为纯形状，但子弹的「判定半径」仍然放在 `Hurtbox.Radius` 上
   —— 因为命中检测的查询 `Query<Hurtbox, Transform3>` 用它做几何。**没有新增 `HitSphere` 组件**是为了
   避免「同一颗子弹两个半径」，代价是「子弹有 Hurtbox 组件」这件事在字面上仍然成立（但**没有** `IncomingDamage`，
   所以它不会被打）。若将来要「弹幕对撞」，只需给该行加 `IncomingDamage` 位，不改命中检测。
   **2026-11-11 预审 A1 补充（能力位侧已修，组件侧登记为债务）**：能力位已从 `Hurtbox` 改名为 `HitVolume`，
   所以「能力位」与「组件」不再同名；但**组件本身仍叫 `Hurtbox`**，子弹带着它却没有对应能力位的字面矛盾依然存在。
   彻底解决 = 组件改名 `HitVolume`，牵动 `HitDetectionSystem` / `ActorAssemblySystem` / `ContentSpawner` /
   多个用例（≈8 个文件），**本轮不做**，登记为债务；改名的判据是「有人要对撞/弹幕时」。
2. **~~`WeaponStats` 与 `CharacterWeaponSpec` 暂不合并~~（T193 已结清）**：`CharacterWeaponSpec` 整类删除；
   `WeaponStats` 收缩为纯装配期 DTO（只剩 `SpreadDegrees` + `PelletsPerShot`），数值来自 `WeaponContract`。
3. **~~`combat.xlsx/Weapons` 与 `characters.xlsx/Weapons` 两张表并存~~（T193 已结清）**：`characters.xlsx/Weapons` 整表删除，
   `combat.xlsx/Weapons` 是唯一真源；三处入站引用直接写 combat 武器 id（见 §26.9-3）。
4. **`KnockbackResistance` 暂时回退 `StatId.ArmorFlat`**：真正的 `StatId.KnockbackResist` 要新增号段（规则5 §05），
   本轮用同一条读取路径、只换 id。
   **2026-11-11 t5 已结清**：新增 `StatId.KnockbackResist = 1061`，语义定为**抵抗比例**（`0` = 完整承受、`1` = 完全免疫，
   公式 `velocity += push * (1 - res)`），`ArmorFlat` 回退路径**整条删除**（留着它 = 给"没配就借护甲"留门）。
   搬迁前的代码写的是 `push * res`，把同一个字段当**承受系数**用 —— 方向与字段名、与 `OfficialComponents` 的注释都相反。
   之所以一直没人发现：真表里 `ArmorFlat` 零配置 ⇒ 恒 0 ⇒ 恒不挨推，"永远推不动"看起来像"这个功能还没做"。
5. **`TrainingRoom.tscn` headless 退出期有 RID 泄漏报错（已知，非本轮引入）**：
   ```
   ERROR: 1 RID allocations of type 'N17RendererSceneCull8InstanceE' were leaked at exit.
   ```
   已定位为「加载了 `TrainingRoom.tscn` + headless 退出」这一组合下的渲染资源回收时序问题：
   **不加 `--walk` 同样复现，而裸 `--quit` 不加载该场景时不复现** ⇒ 与本轮的能力组合 / 数据链路改动无关，
   `--walk` 跑出的战斗结论不受影响（它打印的 `PASS walked=...` 在泄漏报错之前就已输出）。**登记为已知问题，本轮不修。**
6. **（2026-11-11 t5 新增）`StatId` 与校验器的登记表是两份，靠人肉同步 —— 本次已全量对账，并给出治本方向**
   - **病灶**：`StatId.HitFlashDuration = 1057` 从 OQ-3 起就写在 `scripts/core/StatId.cs` 里，但**从未登记进**
     `tools/data_pipeline/validate_content_xlsx.py` 的 `STAT_ID_VALUES`。后果是**表里根本写不了这一行**
     （校验器报「不是已知 StatId」），而代码却在读它 —— 这正是红线 13（死数据列）的变种：
     **列写不进去、读取方却存在**。t5 补数据行时才撞出来，一次 28 条 error。
   - **这不是孤例，而是一类系统性问题**（captain 口径：「治一次比一次治一个」）。t5 做了**全量对账**：
     `StatId.cs` 共 **53** 个成员，校验器登记 **52** 个，差集只有 `None`（`0` = 未配置哨兵，**本就不该出现在表里**）；
     反向差集为空（校验器没有"代码里不存在的僵尸 id"）；**值不一致 0 条**。
     结论：**今天是干净的**，但这个干净是"人肉同步碰巧对了"的结果，没有任何机制保证明天还是对的。
   - **治本方向（t5 只登记，**t7 已落地**）**：`STAT_ID_VALUES` 应当**从 `StatId.cs` 生成**而不是手抄。
      **2026-11-11 t7 已做**：`validate_content_xlsx.py` 里的 52 行手抄字典整段删除，改为
      `_load_stat_id_values()` 在**模块加载时解析** `scripts/core/StatId.cs` 的 `StatId` 枚举体。
      选"解析源码"而不是"生成一份 json"的理由：**校验器必须能独立运行**，一旦依赖生成物，
      "忘了重新生成"就成了漂移的新复发点 —— 那只是把人肉同步换成了生成器同步；解析源码则永远
      读的是当前真源，也不需要额外产物。三处硬失败（找不到文件 / 枚举声明形状变了 / 解析出空清单），
      其中**空清单最危险**：它会让所有 `stat:` 引用静默通过。`None` 继续排除（哨兵），
      并新增"同一数值被两个成员占用"检查。7. **（2026-11-11 t5 新增）受击反馈三件组（HurtInvulnTime / HitFlashDuration / KnockbackResist）由校验器成组强制**
   - 校验器新增 `HURT_FEEDBACK_GROUP` 检查：**任一数值包出现 `HurtInvulnTime`，另外两个必须同时存在**。
     理由：这三者是同一个概念（"挨打之后会怎样"）的三个分量，只配一个等于另外两个静默为 0。
   - **这条检查一上线就抓到 4 个包**（`slime_401_base` / `slime_402_base` / `slime_403_base` / `goblin_shaman_base`
     在 `combat.xlsx` 里只有 `HurtInvulnTime`）—— 说明"预防性检查"不是空转，它抓的就是现存问题。
   - 本轮给 `characters.xlsx` 12 个包 + `combat.xlsx` 4 个包补齐了三件组，检查数 **5030 → 5238**。
8. **（2026-11-11 t5 新增）受击效果此前"数据里有、游戏里没有"的完整清单**
   搬迁前 `IncomingDamage` 的四个反馈字段全是**死字段**（装配期写一次、之后永不变化），加上数值表缺行，结果是：
   | 效果 | 之前为什么没发生 | 现在 |
   |---|---|---|
   | 无敌帧 | `InvulnerableRemaining` 装配后恒 0（`IncomingDamageSystem` 不递减） | 由 `StatId.HurtInvulnTime` 给、系统每帧递减 |
   | 闪白 | `FlashDuration` 数值表**整行不存在** ⇒ 恒 0 | 新增 `HitFlashDuration` 数据行（12+4 个包） |
   | 击退 | `KnockbackResistance` 借 `ArmorFlat`，而 `ArmorFlat` 全表零配置 ⇒ 恒 0 ⇒ 永远推不动 | 新增 `StatId.KnockbackResist`（抵抗比例）+ 数据行 |
   | 死亡 | `DeathState` 只在致死分支写，但"死后不许再扣血"没有守住 | 受击链用例钉住"死亡只发生一次、死后不再进受击流程" |
9. **（2026-11-11 t5 新增，内核级；2026-11-11 t7 复核逐句更正根因）`SystemPipeline.Build()` 统一初始化所有系统**
    - ⚠ **先读这段纠正**：本节初版把根因写成「懒初始化 ⇒ 后建的实体永远进不了查询 ⇒ 静默漏实体」。
      **那是错的。** `Query.EnsureFresh()`（`scripts/core/ecs/Query.cs`）在原型数变化时会自动增量
      `Refresh()`，后建的实体**照样能被看见** —— 实测"先 `Build()` 再建实体、跑一帧 `Execute()`"
      计数器拿到的实体数是**对的**；源码注释也明写过「只认构造时原型就是数据丢失级 bug」。
      **把错误根因留在文档里比 bug 本身更危险**，故误判过程原样留档（见下），但正确模型以本段为准。
    - **真正的病灶：初始化时机不确定 + `Tick` 绕过初始化。**
      `OnInitialize()`（建 Query 的地方）此前**只**由 `SystemPipeline.Execute` 在 `Tick` 前逐个懒触发，
      而 `SystemBase.Tick()` 本身**不调** `EnsureInitialized()`（旧实现直接转调 `OnExecute`）。
      于是任何**绕过 pipeline 直接驱动系统**的调用方 —— t5 受击链台架的 `SettleOnly` / `AdvanceTimers`
      就是逐个 `Tick` 的 —— 拿到的是 `_query` 那个**从未被赋值**的 null，在
      `IncomingDamageSystem.OnExecute` 的 `_query.ForEach` 处直接空引用。
      **症状是崩，不是「静默漏实体」。**
    - **实测取证（变异自证）**：注释掉 `SystemPipeline.cs` 的 `InitializeAll();` →
      `build-server shutdown` + 删 `tests/bin`、`tests/obj` → 干净重编译 → 全套 **1 红 / 504 绿**，
      红的就是 H1 那条哨兵 `Build_InitializesEverySystem_EvenTheOnesThatNeverExecute`。
    - ⚠ **同一变异在 M1 落地之前是 8 红 / 481 绿**（7 条 `MonsterHurtChainTests` + 刚写的 H1）。
      **这两个数字都留着，因为它们说的是两件不同的事，别当成用例退化**：
      M1 落地前 `Tick` 不调 `EnsureInitialized()`，那 7 条台架用例（`SettleOnly` / `AdvanceTimers` 逐个 `Tick`）
      直接撞上未赋值的 `_query`，真实失败点是 `IncomingDamageSystem.OnExecute` **L71 `_query.ForEach` 空引用**
      （堆栈经 `SystemBase.Tick` ← 台架 `SettleOnly`）；M1 给 `Tick` 补上 `EnsureInitialized()` 之后，
      **那 7 条被修点②兜住了**（它们验的是"链能跑通"，修点②让它跑得通），于是同一变异下只剩
      H1 这条**专守 `Build()` 那道门**的哨兵还红。**变红条数变少不是守得松了，是守卫分工变清楚了** ——
      修点① 由 H1 守（`Build()` 之后每个系统都得已初始化），修点② 由 `Tick_MakeSystemUsable_WithoutGoingThroughPipeline` 守。
      两者的独立性也用变异分别验过：只关①→ 只红 H1；只关②→ 只红 Tick 那条；两个都关→ 两者同红。
    - 而 `Execute()` 之所以显得"能自愈"，是因为它在逐系统 `Tick` 前补调了 `EnsureInitialized()`
      —— **这个自愈正是第一版用例假绿的成因**。
    - **修法（两条一起，缺一不可）**：
      ① `SystemPipeline.Build()` 末尾 `InitializeAll()` —— 把初始化时机与「谁先被执行」解耦；
      ② `SystemBase.Tick()` 开头补一次 `EnsureInitialized()`（幂等）—— 让「绕过 pipeline 直接 Tick」
      这条路径自己兜底，不再依赖 pipeline 是否已经跑过。
    - **影响面（内核改动）**：`Tick` 是所有 `SystemBase` 子类共同的执行入口。改动后**每个子类的
      Tick 路径都多一次 `EnsureInitialized()` 调用**，它靠 `if (_initialized) return;` 幂等早退，
      正常帧内就是一次布尔判断，无分配、无虚调用。真正的行为差异只出现在
      「系统此前从未被初始化」这一种情况下 —— 而那正是要修的。
    - **误判留档（保留，因为它比结论更值钱）**：排查时先后误判三次（归属守卫 → 执行器反查校正 →
      Query 可变性），第四次靠"在 `Execute` 里重建 Query 就好了"这个对照实验定位到**时机**而非**内容**。
      但即便定位到"时机"，初版把机制解释成"漏实体"**仍然是错的**：对照实验能证明"改动 X 有效"，
      **不能证明"X 有效的原因是我以为的那个"**。直到做变异自证、读到 `_query.ForEach` 那一行空引用，
      机制才被钉死。
    - **代价**：`Build()` 从"纯排序"变成"排序 + 初始化"，初始化期抛的异常（能力表自检等）会在 `Build` 时炸而不是首帧。
      这是**想要的**：早炸。

10. **（2026-11-11 t7 新增）"假绿"是怎么发生的 —— 以及一条必须遵守的验证纪律**
    - **事故**：t5 给 §26.9-9 配的用例 `TwoOppositeAssemblyOrders_SeeTheSameEntityCount` 号称
      "两个装配顺序看见的实体数必须一样"。reviewer 注释掉 `InitializeAll();` 后**它仍然绿**。
      原因：两个分支最后都调了 `pipeline.Execute(0f)`，而 `Execute()` 自己会补 `EnsureInitialized()` ——
      现象上把缺陷**自愈**掉了，比较的两个数都是"自愈之后"的数。**自变量根本没被分离。**
    - **修法**：断言移到 `Build()` 之后、`Execute()` **之前**，直接读 `system.IsInitialized`；
      另补一条不建 pipeline、不 `Build`、直接 `Tick` 的用例，覆盖修点②。
      两态实测：干净树 **505/505 绿**；注释掉 `InitializeAll();` 后**这条用例红**，全套 **1 红 / 504 绿**
      （同上：M1 落地**前**同一变异是 8 红 / 481 绿，那 7 条 `MonsterHurtChainTests` 现在被修点②兜住了，
      不是用例退化 —— 详见上一节的逐条说明）。
    - **验证纪律（血的教训，必须遵守）**：任何"红/绿"结论之前，必须先
      `dotnet build-server shutdown` + 删 `tests/bin`、`tests/obj` 再编译。
      实测过一次 `dotnet build` **增量缓存静默漏编了新用例** —— 类里只跑到 6 条测试，
      二进制里连用例名字符串都搜不到，屏幕上却显示"0 个错误"。
      **这条对变异自证同样适用，而且更致命**：自证的全部价值在于"变异一定被编译进去了"，
      缓存漏编会让自证本身变成一次假绿 —— 你以为证明了什么，其实什么都没跑。
    - **口径**：变异自证必须留下红/绿两态的具体数字（几条红、几条绿、失败在哪一行），
      不能只写"已自证"。

11. **（2026-11-12 t12 新增，已结清）`Kind=dash` 的角色按 Shift 永远冲不起来 —— 四道门全绿的那种病**

    **症状**：所有有冲刺槽的角色按 Shift 完全没反应，不报错、不写日志、HUD 也没提示，
    只进 `SkillCastSystem` 的 `skipped`。build / test / guard / validator **四道门当时全绿**（`OK: 6079`）。

    **证据链（三段，全部实测）**：
    1. `characters.xlsx/SkillLoads` 有 **7 行** `Kind=dash`：`player_kit` / `test_hero_kit` /
       `test_hero_tank_kit` / `test_hero_agile_kit` / `test_hero_lucky_kit` /
       `test_hero_elemental_kit` / `chosen_kit`。运行期 `ContentSkillFactory.KindDash` 也确实
       `new DashSkill(...)` —— **声明与实现都是真的**。
    2. `characters.xlsx/StatPacks` 共 243 行里，`DashSpeedMul` 与 `DashDuration` **一行都没有**
       （`player_base` 尤其典型：它缺，而 `player_kit` 的 Dash 槽真是 dash）。
    3. `scripts/skill/DashSkill.cs:179` `DurationOf` → `StatOf(ctx, StatId.DashDuration)`，
       而 `StatOf`（L189-193）取不到时返回 **0f**；`CanCast`（L105）写的是
       `DurationOf(ctx) <= 0f → return false`。于是 **DashDuration 缺行 ⇒ CanCast 恒 false**。

    **性质**：这不是「有列没人读」（红线 13），是更彻底的一层 —— **表里根本没有这两行**。
    `0` 同时承担了「合法数值 0」与「未配置」两种语义，正是红线 15。与 t5 的受击三件套、
    t10 的 `ShotCooldown` 表头谎言、t11 的枚举白名单是**同一个病根**：契约写在文档/表头里，
    但没有任何一道门去问「这句话是真的吗」。

    **为什么没有一道门会红**：`CanCast` 返回 `false` 被设计成"正常拒绝"（冷却/法力不够也走这条路），
    运行期把它归到 `skipped` —— 一个**合法的**失败通道。数据缺失因此长得和"玩家没按"一模一样。

    **修法（三处，缺一不可）**：
    1. **补数据**：`tools/data_pipeline/gen_characters_xlsx.py` 给 `player_base` 补
       `DashSpeedMul 2.2 / DashDuration 0.18`（与标准档 `test_hero_base` 对齐）。
       同时 `scripts/data/CharacterContentSet.cs` 的镜像逐项同步 —— 两个数值包的
       parity 由 `CharacterXlsxParityTests` 逐值钉住，只改一边测试立刻红。
    2. **补拦截**：`validate_content_xlsx.py` 新增 `validate_dash_kit_stats`：
       **任一 `SkillLoads` 行 `Kind=dash` ⇒ 该技能包在 `Characters` 里的所有使用者的数值包
       必须同时具备 `DashSpeedMul` 与 `DashDuration` 且 > 0**。缺一即 error，
       点名「表 / 第N行 / 列 / 角色名 / 包名」。
    3. **补回归**：新增 `tests/Characters/DashLoadoutRegressionTests.cs`，钉住
       「`Kind=dash` 的角色经真实装配后 `CanCast` 为 true，且 Tick 期间位移 > 0」。

    **判据的三个刻意的选择**：
    - **只用 `Kind` 触发，不看备注**。`ogre_kit.Signature` 的备注写着「冲锋（精英独有）」，
      但它那行技能（1302）是 `Kind=data`（占位、不产出）—— 表和代码在「不做」上是一致的，
      属于**有意不实现**，不该被拦。「暂缺」与「永远不做」的分界只能由 `Kind` 这一列表达。
      食人魔因此**刻意不补**冲刺数值（给它补上才是"配了没人读"的假配置），
      这一点在生成器与镜像里都写了注释。
    - **看所有使用者，不只看技能包本身**。数值在角色行（`Characters.BasePackage`）上，
      同一个包被多个角色引用时任意一个缺都会静默失效。
    - **报错行号指向数值包那一行**（要改的地方是 StatPacks）；包一行都没有时退回报在
      `Characters` 里该角色 `BasePackage` 列 —— 那里才是「应填而未填」的位置。

    **反向自证（实跑，且是语义红不是崩溃）**：删掉生成器里 `player_base` 的 `DashDuration` 行 →
    先过 `ast.parse` 语法闸门 → 重生成 xlsx → 校验器 **exit=1**，报：
    `[错误] characters.xlsx/StatPacks 第6行C列（player_base.StatId）: 数值包「player_base」缺少 DashDuration，
    而角色「player_hero」的技能包「player_kit」声明了 Kind=dash —— 冲刺时长读成 0 ⇒ DashSkill.CanCast 恒 false
    ⇒ 永远冲不起来（红线 15）`。全程无 `Traceback`/`SyntaxError`（崩溃会判为假红作废），
    还原后重跑回到 `OK: 6102`。

    **同一轮踩到并修掉的两个"我以为"**（记下来防止下个人再踩）：
    - 第一版把 `VariantAssembly` 当成技能包使用者全集 → 得出「`player_kit`/`chosen_kit` 没有使用者」
      的**两条假错误**。`VariantAssembly` 是 5 行的测试人物变体清单，角色定义表是 `Characters`。
    - 第一版回归用例按「Dash 槽里对象是不是 `DashSkill`」扫角色 → **扫出 0 个**。
      数据层 `SkillLoadout` 里装的是 `DataSkill` 占位（数据层不许引用 `Game.Skill`），
      真 `DashSkill` 由宿主工厂按 Kind 现造。判据必须是 `SkillRowOf(包, 槽号).Kind`。

    **检查数**：`OK: 6079 → 6102`（+23）；**用例数** 508 → **510**。

### 26.10 下一步 / 待定（owner：captain 裁定）

| # | 开放问题 | 建议裁定 |
|---|---|---|
| OQ-1 | `Weapons` 补 `MuzzleOffset`/`MuzzleRotation` 两列（规则值 `vec3`/`quat`） | 批准：否则 `MuzzleLaunch` 有一半字段无数据来源（§3.4-C） |
| OQ-2 | `Projectiles` 补 `Range` 列（批准时射程只在 `characters.xlsx/Weapons.RangeMeters`） | 批准：子弹自己的射程应在子弹行上（T193 后 weapons 侧也已有 `Range` 列） |
| OQ-3 | `StatPacks` 补 `StatId.HitFlashDuration`（闪白时长）。**注意 `StatId.HurtInvulnTime = 8` 已存在，无敌帧不用新加** | 批准新增 `HitFlashDuration`：否则 `IncomingDamage.FlashDuration` 无真源（把它留 0 就是红线 15） |
| OQ-4 | 两张武器表合并到 `combat.xlsx` | **已完成（T193）**：`characters.xlsx/Weapons` 删除，引用直接写 combat 武器 id |
| OQ-5 | `DeathCause.Scripted` 是否真需要 | 保留（调试/剧情），但**必须在 `DeathResolution` 里有分支**，否则违反 §3.4-D |
| OQ-6 | 章节号：本章临时占用 §26（§25 之后）。若会话合并时 §26 已被别人占用，**立即改号并在变更日志写明旧号**，禁止出现两份文档 | 合并前由 captain 复核 |

### 26.11 给 engineer 的实现清单（文件路径 + 类型名 + 构造函数签名）

> **总则**：本清单里**只有第 0 步是新增**，第 1~6 步都是「改已有文件的唯一入口」，每一步都可以单独编译通过。
> 全部改动落在 `session/ecs-cap` 分支的 worktree；`scripts/host/**` 的改动需 `-p:Configuration=Host` 才编译。

**第 0 步（新增，共 6 个文件）**

| # | 文件 | 类型名 | 构造/签名 | 备注 |
|---|---|---|---|---|
| 0.1 | `scripts/core/Capability.cs` | `enum Capability : uint` | — | §26.2.1 的位表；组合位（`Actor/Weapon/Projectile/Prop`）作为 `public const` 别名 |
| 0.2 | `scripts/combat/Components/DamageComponents.cs` | `struct DamageProfile`、`struct IncomingDamage`、`struct DeathState`、`enum DeathCause : byte` | 无构造函数（纯数据 struct） | §26.2.4 (a)(b)(c) |
| 0.3 | `scripts/combat/Components/LaunchComponents.cs` | `struct MuzzleLaunch`、`struct ProjectileMotion` | 无构造函数 | §26.2.4 (d)(e)；**`ProjectileMotion` 与 `Game.Core.Content.ProjectileMotionKind` 枚举同名前缀，枚举侧改名**（见 0.7） |
| 0.4 | `scripts/combat/Components/SpawnComponents.cs` | `struct Lifespan`、`struct SpawnTrace`、`struct ContentSlot`、`enum SpawnReason : byte` | 无构造函数 | §26.2.4 配套 |
| 0.5 | `scripts/combat/Factory/CapabilitySets.cs` | `static class CapabilitySets` | `public static readonly IReadOnlyDictionary<Capability, Type[]> Sets`、`Exclusions`、`Requirements` | 唯一声明点 |
| 0.6 | `scripts/combat/Factory/CapabilityAssembler.cs` | `sealed class CapabilityAssembler`、`struct SpawnInit`、`sealed class CapabilityAudit` | `public CapabilityAssembler(World world)`；`public bool TrySpawn(Capability capabilities, in SpawnInit init, SpawnReason reason, out Entity produced)`；`public ReadOnlySpan<ComponentType> ComponentTypesOf(Capability capabilities)`；`public CapabilityAudit Audit { get; }`；`public int RejectedCount { get; }`；`Audit` 字段：`Missing Components`/`Conflicts`/`TooManyComponents`/`IsHealthy` | 唯一工厂入口；构造期做 §26.3①② 的断言 |

**第 1 步（改数据映射，1 个文件）**

| 文件 | 改动 | 签名 |
|---|---|---|
| `scripts/data/Content/CapabilityBinder.cs`（新增） | `ObjectCapability → Capability` 的 1 对 1 翻译（§26.2.5） | `public static Capability Map(Game.Core.Content.ObjectCapability data)`；`public static bool TryMap(Game.Core.Content.ObjectCapability data, out Capability runtime, out string reason)` |
| `scripts/data/Content/ContentBinder.cs` | 绑定后**额外**算一次 `Capability` 并存进 `ObjectArchetype.Capabilities`（**新增属性**，不改既有属性） | `public Capability Capabilities` 加在 `ObjectArchetype`（`scripts/core/Content/ObjectArchetype.cs`） |

**第 2 步（收敛工厂，2 个文件）**

| 文件 | 改动 | 签名 |
|---|---|---|
| `scripts/combat/Factory/ContentSpawner.cs` | 三个「预建组件表 + 逐条 `Set`」改为「填 `SpawnInit` → `CapabilityAssembler.TrySpawn`」；`FillAppearanceBySlot` 保留为**唯一外观写入点**（挪进 `SpawnInit` 的装配） | `public bool TrySpawnProjectile(int projectileSlot, in SpawnInit init, out Entity produced)`；`public bool TrySpawnActor(int objectSlot, in SpawnInit init, out Entity produced)`；`public bool TrySpawnEffect(int objectSlot, in SpawnInit init, out Entity produced)` |
| `scripts/combat/Factory/EcsObjectFactory.cs` | 只调上面的新签名；`OnExpire` 的 `default:` 改为**抛异常并说明未实现**（§3.4-D） | `public bool TrySpawnDeath(in ProjectileMotion motion, in NVector3 position, in NVector3 direction, TeamId team, Entity source, Entity sourceWeapon, int chainDepth, out Entity produced)` |

**第 3 步（收敛推进与命中，3 个文件）**

| 文件 | 改动 |
|---|---|
| `scripts/combat/ProjectileAdvanceSystem.cs` → 改名 `ProjectileMotionSystem.cs`（类名 `ProjectileMotionSystem`） | 查询改为 `Query<ProjectileMotion, Velocity, Transform3, Lifespan>`；寿命递减写 `Lifespan.RemainingSeconds`（**不再碰官方 `Lifetime`**）；到期写 `DeathState` |
| `scripts/combat/ProjectileSystem.cs`（hero-1） | **删除** |
| `scripts/combat/HitDetectionSystem.cs` | 查询改为 `Query<DamageProfile, Hurtbox, ProjectileMotion, Transform3>`（**不再有 `Projectile`/`Spent`**）；目标侧 `Query<IncomingDamage, Hurtbox, Team, Transform3>`；命中后只写 `HitBuffer`（不再直接置 `Spent`，改为写 `ProjectileMotion.PierceLeft--`） |

**第 4 步（三个新系统，3 个文件）**

| 文件 | 类型 | 构造签名 |
|---|---|---|
| `scripts/combat/IncomingDamageSystem.cs` | `sealed class IncomingDamageSystem : SystemBase` | `public IncomingDamageSystem()`（`[UpdateInGroup(FixedUpdate)]`，排在 `HitDetectionSystem` 之前） |
| `scripts/combat/DamageResolutionSystem.cs` | `sealed class DamageResolutionSystem : SystemBase` | `public DamageResolutionSystem(HitBuffer hits)`（`[UpdateInGroup(FixedUpdate)]`，排在 `HitDetectionSystem` 之后） |
| `scripts/combat/DeathResolution.cs` | `static class DeathResolution` | `public static void Kill(World world, Entity target, DeathCause cause, Entity killer)`（唯一「置死」入口，命令缓冲版：`KillDeferred(CommandBuffer, ...)`） |
| `scripts/combat/LifespanSystem.cs` | `sealed class LifespanSystem : SystemBase` | `public LifespanSystem()`（`[UpdateInGroup(FixedUpdate)]`，排在伤害之后） |

**第 5 步（改名 + 接枪口，2 个文件）**

| 文件 | 改动 |
|---|---|
| `scripts/combat/WeaponFireSystem.cs` → `FiringSystem.cs`（类名 `FiringSystem`） | 查询 `Query<WeaponState, MuzzleLaunch, Transform3, Team>().With<ActorIntent>()`；`TryBuildRequest` 用 `MuzzleLaunch.Offset/RotationOffset/SpreadDegrees/ProjectileCount/SpreadSeed` 填 `CastRequest`（世界坐标枪口 + 已散布方向） |
| `scripts/combat/CastQueue.cs` | `CastRequest` 增加三个字段：`public readonly int SpreadSeed;`、`public readonly int ProjectileCount;`、`public readonly float Recoil;` + 对应构造参数（**加在末尾，保持既有调用点编译**） |

**第 6 步（装配与宿主接线，2 个文件）**

| 文件 | 改动 |
|---|---|
| `scripts/actor/ActorAssemblySystem.cs` | 手写的 `List<ComponentType>`（324-350 行）删除，改调 `CapabilityAssembler.TrySpawn(Capability.Actor [| Capability.Firers], in init, SpawnReason.Spawned, out entity)`；`Hurtbox` 只写 `Radius/Height`，`Invulnerable/Flash/Knockback` 写进 `IncomingDamage` |
| `scripts/host/CharacterSession.cs` | 发射阶段注册 `ProjectileMotionSystem`（**替代 `ProjectileSystem`**）+ `HitDetectionSystem` + `IncomingDamageSystem` + `DamageResolutionSystem` + `LifespanSystem` + `ImpactEventSystem`（注释里「若将来切到契约路线」的那段从此兑现） |

**第 7 步（用例，5 个文件，是本清单的验收）**

| 文件 | 断言 |
|---|---|
| `tests/Content/Factory/CapabilityAssemblerTests.cs` | `Assembler_EveryCapability_MatchesDeclaredSet`、`Assembler_MigratesZeroTimes`、`Assembler_UnsupportedCombination_IsRejectedNotSilent` |
| `tests/Content/Factory/AppearanceCoverageTests.cs`（扩） | 四种产物（子弹/怪物/特效/武器）**组件集合逐项相等** |
| `tests/Combat/ProjectilePipelineTests.cs` | 契约路径造的子弹**真的能打中**目标并扣血（今天 #6 的回归）；同一颗子弹**不被推进两次**（删除 `ProjectileSystem` 的回归） |
| `tests/Combat/DamageContractTests.cs` | 无敌帧窗口内命中数 = 0；`LastAttacker/LastHitStep` 不变量；`DeathState.IsDead ⇔ Cause != None` |
| `tests/Layers/WritersUniqueTests.cs` | `Writers_OnePerComponent`：全仓写入点对照 §26.6 表 |

**不要改的东西**：`docs/architecture/ARCHITECTURE.md` 以外的既有文档（ECS.md 的 §4.2「谁写」列由实现方在落地时补）、
`data/excel/*.xlsx`（OQ-1/2/3 未裁定前）、`tools/data_pipeline/**`、`scripts/skill/**` 的既有技能实现
（只允许把 `FireProjectileSkill` 读懂 `MuzzleLaunch` 之后的 `CastRequest` 适配掉，若需要则计入第 5 步的 2 文件预算）。

### 26.12 递交给实现方的裁定（2026-11-11，回应 engineer 的 A~F 六问）

> 本节是**对契约的正式回答**，与 §26.1~§26.11 同等效力；两者冲突时以本节为准，并回来改正前文。
> **实现顺序由此确定为串行**：`t1 落地（第 0~1 步）` → `t5 受击构型` → `t2 伤害结算` → `t4 射击构型` → `t6 ID 链路`。

**A. 声明点：静态表是唯一真源，来自表里的能力位只是「输入」，不是第二条路。** ✅ 采纳 engineer 的「两者合一」方案，但口径收死：

- `Capability`（运行期位，`Game.Core.Capability`）≠ `ObjectCapability`（数据侧位）。前者是**装配视角**，后者是**内容作者视角**；
  两者之间的翻译只有一处：`CapabilityBinder.Map`（第 1 步）。
- **组件集合只在 `CapabilitySets` 声明一次**；`ContentSpawner` 三段硬编码数组删除，改为消费 `CapabilityAssembler`。
  因此 `CapabilityAssembly.cs` / `CapabilityBindings.Of(...)` 这**两个候选名字都不要**，落点按 §26.11 的第 0.5 / 0.6 行。
- 唯一造实体入口的问题：**`CapabilityAssembler.TrySpawn` 是唯一入口**，`ContentSpawner` 与 `ActorAssemblySystem` 都是它的调用方
  （两个调用方、一份实现，不是两条管线）。用例 `Writers_OnePerComponent` 会钉住这一点。

**B. 伤害结算（t2）的三处口径**：

1. **护甲读谁**：走数值包仓库，**通过注入的委托**（与 `ForgeValueWorld.StatQuery` 同形），
   宿主给真实现、测试给桩 —— **组件里不许缓存护甲**（缓存就会出现「第二个写入方」）。口径 `armor/(armor+K)`，
   `K = StatId.ArmorK`，与 HUD `CharacterSession.BuildHudSnapshot` **同一实现**（抽公共纯函数，两处都调它）。
2. **致命一击不销毁**：`DamageResolutionSystem` 只写 `Health.Current` 与 `DeathState`（`IsDead/Cause/Killer/DiedStep`），
   **不投递 `Commands.Destroy`**；「死亡 → 销毁」留给表现/回收系统（死亡动画播完再收），这样回放与统计都不依赖销毁时机。
3. **事件走 `HostEventSink` 够用**：`DamageApplied` / `ActorKilled` 沿用 `HostEventSink`（它已在 `Actor` 层、不在 `Core`，
   与 `ImpactEventSystem` 一致）。**但系统本身不许 `using Godot`**：`DamageResolutionSystem` 只依赖 `HostEventSink` 这个抽象，
   保持可裸测。另外 `DamageResolutionSystem` 要**排在 `ImpactEventSystem` 之前**（§26.4 的帧顺序），
   因为 `ActorKilled` 事件可能触发特效/掉落，先扣除血再出表现，顺序才可推理。

**C. 受击构型（t5）**：✅ 采纳，两处修正：

- `Invuln`/`Flash`/`Knockback` 三个字段**迁进 `IncomingDamage`**（§26.2.4-b），`Hurtbox` 只留 `Radius/Height`。
  你提的 `HurtFeedbackSystem` 就是本文的 **`IncomingDamageSystem`**（`FixedUpdate`，排在 `HitDetectionSystem` 之前）——
  **不要另起第二个系统名**，否则写入方就变成两个。
- **`StatId` 落地前先核名**：本 worktree 里**只有** `StatId.HurtInvulnTime = 8`（无敌帧时长，已有，直接用），
  **没有**「闪白时长」对应的 `StatId`。所以落地时：无敌帧读 `HurtInvulnTime`；闪白时长按 §26.10 OQ-3 新增
  `StatId.HitFlashDuration`（新号段，不与既有值相撞），并与 `tools/data_pipeline/gen_characters_xlsx.py` 的 `StatPacks` 列同步（数据侧 1 行，代码 0 行）。
  **不许**把 `FlashDuration` 留成 0 当默认（那就是红线 15）。
- **击退强度取 `WeaponContract.Knockback`** ✅（今天 0 消费者的死列，正好在 `DamageProfile.Knockback` 落地时变成活列）。
  击退写进 `Velocity`、由 `MovementSystem` 积分，**不直接改位置** —— 这条与本文一致。

**D. 怪物 AI 意图源（t4）**：选中规则**不进 `CapabilitySets`**（它不是一个能力位，而是「怎么用 Aimer/Firers」的策略）。
落地为 `scripts/actor/MonsterArsenalAiSystem.cs`（`PreUpdate`），规则先做「最近敌对 + 射程内」，参数全部来自
`WeaponStats`/数值包。**扩展点**：选中策略抽成 `ITargetSelector`（1 个接口 + 1 个实现），将来加 LOS/朝向锥只加实现，不改系统。

**E. 近战怪与两条造人路径**：两条都**必须修，且都落在 t6**。

- `ActorAssemblySystem` 与 `ContentSpawner` 的双入口不一致 = §26.3① 的直接违规，t6 的验收之一就是它俩收敛到 `CapabilityAssembler`；
- 近战怪（`BulletSpeed=0`）左键永远失败：**不允许用 0 兼做「没有子弹」**（红线 15）。修法是「近战 = 武器行上 `ProjectileRef` 为空」这一**显式取值**，
  由 `FireProjectileSkill` 显式分支处理（返回 `WeaponIsMelee` 而非 `TargetInvalid`），`BulletSpeed` 只做弹速、不承担「有没有子弹」的语义。

**F. 落点与并行冲突**：t1 的契约**只落在** `docs/architecture/ARCHITECTURE.md`（§26 + §11 一行），**不碰任何代码文件**。
你可以安全地在 `scripts/combat/*`、`scripts/actor/ActorComponents.cs`、`scripts/data/CharacterContentSet.cs`、
`scripts/host/CharacterSession.cs` 里开工，唯一约束是「照着 §26.11 的文件路径与类型名落」，这样合并时不会有两套名字。
**但在 t1 的第 0 步（`Capability`/`CapabilitySets`/`CapabilityAssembler` 三个文件）落地前，请不要在 `scripts/combat/` 里
自造平行的能力表**——那正是红线 11。

---

### 26.13 击退冲量公式：5 个输入 + 一次命中只推一次（2026-12-02 落地，T97–T98）

**需求**（用户原话）：「击退距离应该要和武器的击退，怪物的击退抗性，怪物当时的移速，武器的伤害，暴击联动在一起。」

**唯一公式入口**：`scripts/combat/KnockbackFormula.cs` 的 `KnockbackFormula.Impulse`（零 Godot 纯标量函数；`IncomingDamageSystem.ApplyPendingKnockback` 是唯一调用方）：

```
冲量 = 武器击退 × (1 − 击退抵抗) × (本次实际伤害 / 武器基伤) × (暴击 ? max(1, 暴击倍率) : 1)
```

| 输入 | 运行期来源 | 语义 |
|---|---|---|
| 武器击退 | `DamageProfile.Knockback`（`combat.xlsx/Weapons.Knockback`，开火时快照） | 绝对力度；每把武器独立配 |
| 击退抵抗 | `IncomingDamage.KnockbackResistance`（数值包 `StatId.KnockbackResist`） | 抵抗比例，≥1 = 完全免疫 |
| 武器伤害 | `DamageProfile.Amount`（武器基伤快照） | 实际伤害相对武器基伤；类型抗性/护甲/暴击自然进入 |
| 暴击 | `DamageProfile.Critical / CriticalMultiplier` | 暴击在伤害之外**再乘一层**（用户裁定「额外乘算」） |
| 目标当时移速 | `Velocity.Linear`（系统层 `+=`） | 动量叠加：迎面冲来被抵消/打退，背身逃跑被推得更远；不清零重设 |

**推离方向**：优先用子弹的 `ProjectileMotion.LaunchDirection`（枪口 → 目标）；没有弹道组件（近战/脚本）或发射方向为零时退回「目标 − 攻击者位置差」；俯视角压平 Y。**不能用子弹下一帧坐标**：单帧位移（25 m/s × 1/60 ≈ 0.42m）与命中半径（约 0.4m）同量级，下一帧子弹常已越过目标中心，位置差方向会翻转 —— 人验表现就是「越打离我越近」。`--hit-flash-probe` 新增 `away=True` 断言（受击位移必须远离玩家），并新增回归用例 `Knockback_PushesAlongLaunchDirection_EvenIfProjectileOvershoots`。

**一次命中只推一次**：`IncomingDamage` 新增 `KnockbackConsumedStep`。`ApplyPendingKnockback` 读到有效 `DamageProfile` 后立刻把消费步记为当前 `LastHitStep`；穿透弹在目标体内继续存活时不会每帧重复施加（旧实现只能依赖「弹体恰好已销毁」）。

**退化输入**：武器击退 ≤0 / 抵抗 ≥1 / 基伤或实际伤害 ≤0 / NaN / 结果非有限 → 冲量 0（纯函数里统一兜底，不把非有限值塞进运动系统）。

**假人夹具**：`TrainingRoomScene.DummyKnockbackResistance = 0.75`（debug fixture，不是玩法数值），受击可见小幅后退但不会被推飞。

**验证**（headless，均 exit 0）：

```
[HitFlashProbe] done frames=90 hits=9 damage=9 flashViews=1 drift=0.521 ok=True   # GreyboxArena
[HitFlashProbe] done frames=90 hits=9 damage=9 flashViews=1 drift=0.454 ok=True   # TrainingRoom
[训练房 走查] PASS ... dummyDriftOk=True dummyDrift=0.05m
```

`dotnet build` 0/0、`dotnet test` 756/756（新增 18 条公式用例 + 2 条接入用例）、架构守卫 errors=0。

**扩展成本**：改公式只改 `KnockbackFormula.cs` 一处；改单把武器力度只改 `combat.xlsx/Weapons.Knockback`；改某类怪抗性只改数值包 `KnockbackResist`；新增一种「击退缩放来源」= 在公式里加一个输入 + 调用方传参（≤2 个文件）。

---

### 26.14 3D 命中几何：扫掠球 × 竖直胶囊 + 躯干出生高度（2026-12-02 落地，T103–T105）

**需求与术语**：用户指出「视觉受击面积应该是一个人物宽高，但子弹路径贴地，真正受击区域只有包围盒的圆形底面」。这不是单纯 bug，而是**碰撞降维**：3D 胶囊被一个水平运动平面切出一个圆盘。侧视游戏的「宽 × 高」hitbox 不能直接搬到俯视角；要让高度参与命中，必须让子弹在躯干高度飞行，并用真 3D 体积求交。用户选定**真 3D（方案 B）**，并要求顺带修高速子弹漏判（穿隧）。

**唯一几何入口**：`scripts/combat/HitGeometry.cs`（零 Godot、零分配、纯函数）。胶囊约定与 `Hurtbox` 一致：`Transform3.Position` 是**脚底**，`Radius` 是半径，`Height` 是从脚底到头顶的总高度。

| 函数 | 语义 |
|---|---|
| `CapsuleAxis(feet, R, H, out a, out b)` | 底球心 `feet+(0,R,0)`；顶球心 `feet+(0,max(H−R,R),0)`；`H ≤ 2R` 退化为球 |
| `SphereHitsCapsule(point, r, feet, R, H)` | 点到轴线段距离 ≤ `r + R` |
| `SweptSphereHitsCapsule(from, to, r, feet, R, H, out fraction)` | 子弹路径线段与胶囊轴线段最近距离 ≤ `r + R`；`fraction` = 路径上最近点参数，用于选最早命中与算接触点 |
| `ClosestPointsSegments(...)` | Ericson 实心线段最近点；两线段退化/平行均不产生 NaN |

**命中链路（`HitDetectionSystem`）**：

1. `ProjectileMotionSystem` 在每步位置积分**之前**写 `ProjectileMotion.PreviousPosition = transform.Position`（唯一写入方）。
2. 窄相位对每个目标做 `SweptSphereHitsCapsule(PreviousPosition, Position, 子弹半径, 目标脚底, 目标半径, 目标高度, out t)`。
3. 多目标取 `t` 最小者（路径上最早碰到）。
4. `HitRecord.Position` 写 `Lerp(PreviousPosition, Position, t)` = **接触点**，不再用帧末位置（高速弹可能已飞过目标）。接触点的 Y 保留下来，是后续爆头判定的高度基准。
5. 删除了旧的「`|ΔY| ≤ Height/2 + r` 竖直门 + 水平圆」近似：它把判定盒整体下移了半个身高，头顶不可命中。

**出生高度（`FireProjectileSkill.MuzzleOrigin`）**：子弹从 `ctx.Origin`（施放者脚底）抬高 `Hurtbox.Height * 0.5`（躯干中心，几何推导，不是玩法数值）；武器的 `MuzzleLaunch.Offset` 仍叠加在躯干基点上。没有 `Hurtbox` 的施放者保持原值。`SkillContext.Origin` 本身不变（仍是脚底，`SkillCastOriginTests` 钉住）。

**近战高度门（`MeleeArcSystem`）**：近战扇形在 `origin.Y` 高度、判定厚度 `hitRadius`；目标胶囊的竖直区间是 `[脚底, 脚底+Height]`。两者**区间重叠**才算候选，水平射程/扇形角仍由原逻辑负责。不要用「球-胶囊」去替代这个门——近战原点在攻击者脚底，球-胶囊会把射程内但水平较远的目标误杀。

**调试视图口径**：`HurtboxDebugView` 画的绿胶囊（中心 `脚底 + Height/2`、高 `Height`）与本次判定的几何体**完全一致**；以前它是「视觉盒」，判定是另一个下移半身的盒子，现在两者同一套数。

**爆头前瞻（本轮不实现）**：命中记录已有接触点高度；但子弹始终在固定高度水平飞行，所以要先有**垂直瞄准**（或按武器/技能指定出膛高度），爆头才能成立。届时只需在结算侧读 `HitRecord.Position.Y − 目标脚底 Y` 与头部区间比较，不改几何层。

**验证**：

```
[HitFlashProbe] done frames=90 hits=8 damage=8 flashViews=1 drift=0.416 away=True ok=True   # GreyboxArena
```

`dotnet build` 0/0、`dotnet test` **766/766**（新增 9 例：8 条几何 + 1 条 `PreviousPosition` 接线）、架构守卫 `errors=0`（50 条既有 GS005 warning，均为 UI 颜色字面量）。

**扩展成本**：新增受击体形状 = 在 `HitGeometry` 加一个函数 + 命中判定换调用（≤2 个文件）；新增命中区域（爆头/弱点）= 结算侧读接触点，几何层 0 改动；换子弹出生高度策略 = 只改 `MuzzleOrigin` 一处。

---

### 26.15 弹道命中策略运行期结算（HitPolicy 八成员，2026-12-03 落地，T200）——**已被 T194 撤销**

> **T194（2026-12-03）已整体回退本节**：`Projectiles.HitPolicy/OnExpire/Bounce/*/MaxChainDepth` 等 13 列与 `ProjectileHitPolicy`/`ProjectileDeath` 枚举、`AreaDamage`、`ProjectileTargeting` 全部删除。子弹恢复为「命中一次 → 按 `Pierce` 配额继续或结束」单一路径（T190 的穿透耗尽销毁保留）。以下为历史记录，不再反映当前代码。

**问题**：`Projectiles.HitPolicy` 与 `Bounce` 从骨架期起就在表里，但运行期零读取方：命中检测只认穿透配额，`BounceLeft` 只写不读，八成员中有七种策略没有执行分支（规则 5 §3.4-D 的违规形状）。T194/T56 曾计划把这两列当"死列"删除；本轮的正解是**让策略真正成为唯一分派点**，而不是删列。

**唯一分派点**：`HitDetectionSystem.ConsumeHit` 按 `ProjectileMotion.HitPolicy` 决定"这一发命中之后组件变成什么"；`CanStillHit` 只额外拒绝 `Ignore`。改向/掉头由 `RedirectRequested` 请求、`ProjectileMotionSystem` 在下一步落成 `Velocity`（速度的唯一写入方不变，Straight 模式的速度不会只改方向而不改速度）。`switch` 的 `default` 直接抛异常，禁止静默。

| 策略 | 命中后的行为 | 消耗字段 |
|---|---|---|
| `Single` | 直接伤害一次，弹体销毁 | — |
| `Pierce` | 直接伤害，配额减 1；归零销毁（原行为） | `PierceLeft/PierceSpent` |
| `Bounce` | 直接伤害；扣 1 次弹射，在 `BounceRadius` 内找最近的其他敌对目标折向并**锁定跟踪**（阵亡重选见 §26.16）；配额尽或找不到目标 → 销毁 | `BounceLeft` |
| `Splash` | 直接伤害 + 以接触点为心的范围伤害（排除主目标），销毁 | `AreaRadius/AreaDamageScale` |
| `Explode` | 不做直接命中，只在接触点做范围伤害（含主目标），销毁；飞行中未命中则在寿终点爆炸 | 同上 |
| `Chain` | 直接伤害 + 从接触点向最近 `ChainLeft` 个目标传递范围伤害（排除主目标），销毁 | `ChainLeft`（= `MaxChainDepth`）+ 范围列 |
| `Return` | 首次命中掉头、重置射程预算；返程再命中才销毁 | `Returning` |
| `Ignore` | 不进入命中判定，只受寿命/射程约束 | — |

**范围伤害的唯一管线**：`AreaDamageBuffer` 收请求（命中系统投递 Splash/Explode/Chain、推进系统投递 Explode 寿终），`AreaDamageSystem` 在 `HitDetectionSystem` / `ProjectileMotionSystem` 之后、`DamageResolutionSystem` 之前统一展开成 `HitRecord`，写回同一个 `HitBuffer`。范围目标口径与命中检测完全一致（`IncomingDamage+Hurtbox+Team+Transform3`、无敌帧跳过、敌我判定、球×胶囊几何）；`MaxTargets = 0` 不限、`> 0` 取最近 N 个（`Chain`）。`Explode` **不写直接命中记录**，否则主目标会同时吃直接伤害与爆炸伤害。

**数据**：`combat.xlsx/Projectiles` 新增 `BounceRadius` / `AreaRadius` / `AreaDamageScale`（schema 4→5）。校验器按策略收紧：`Bounce` 要求 `Bounce > 0 && BounceRadius > 0`；`Splash/Explode/Chain` 要求 `AreaRadius > 0 && AreaDamageScale > 0`。新增演示内容 `bullet_bounce` + `proj_bullet_bounce`（Bounce=3 / BounceRadius=8）：把武器的 `Projectile` 指过去即可试玩，默认步枪行为不变。

**验证**：`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **709/709**（新增 `HitPolicyTests` 9 例 + 真表绑定 1 例）；`validate_content_xlsx.py` **3022 项**通过；架构守卫 `errors=0`（50 条既有 GS005 warning，均为 UI 颜色字面量）。

**扩展成本**：新增一种命中策略 = `ProjectileHitPolicy` 加成员 + `ConsumeHit` 加分支（范围类复用 `AreaDamageBuffer`），1~2 个文件；新增一个范围参数 = 加一列 + 生成器/校验器/绑定器/契约各补一处读取方。

---

### 26.20 删除 Objects 与能力位推导（2026-12-03 落地，T197，承接 T148）

**数据**：`combat.xlsx/Objects` 整表删除。原 `Objects` 行的归宿：

| 原列 | 归宿 |
|---|---|
| `Id` | 各 typed 表自己的 `Id`（`Weapons.Id` / `Projectiles.Id` / `Effects.Id`） |
| `DisplayKey` | `Weapons.DisplayKey`（Projectiles/Effects 的在 T203/T254 删除） |
| `VisualPack` | `Weapons.ArtPack`（T193 已有）/ `Projectiles.ArtPack`（新增）/ `Effects.ArtPack`（新增） |
| `Projectile`（武器→子弹） | `Weapons.ProjectileRef` 改指 `Projectiles.Id` |
| `Tags` / `Radius` / `Height` / `Weapon/Actor/Effect` | 删除（运行期无对应消费；角色走 `Actors`，命中特效走 `ArtPacks.HitVisual/DeathVisual`） |

**运行期**：删除 `ObjectArchetype` / `ObjectCapability` / `CapabilityBinder` / `ObjectTagGrid` / `ContentWorld`；`ContentIndex` 不再有 object 索引；契约去掉 `ObjectDefId/Actor`。造物走显式 `Capability`：子弹 = `Capability.Bullet`、特效 = `Capability.EffectBurst`、角色 = `ActorAssemblySystem` 的 `Actor`/`Actor|Firers|MuzzleLaunch`。`WeaponContract.Projectile` 现在是 `ContentRef` 指向 `Projectiles.DefId`，用 `ProjectileSlotOf` 解析。

**保留**：`Capability` / `CapabilitySets` / `CapabilityAssembler`（组件集合的唯一声明点）；Tags 表已在 T204 删除。

**验证**：validator `OK: 2883` exit 0；build 0/0；test **675/675**（删除两个 Objects 专用测试文件）；编辑器 selftest 全 ok；守卫 errors=0。

### 26.19 可选奖励合并 `Options` + 删除 AffixLinks（2026-12-03 落地，T196）

`progression.xlsx` 只剩两张业务表：`Affixes`（唯一词条表）与 `Options`（可选奖励）。`Options` 列：`Id, Type, Rarity, Affixes, Weight, GrantWeaponId, Note`（`DisplayKey` 已在 T204 删除）。

- `Type` 取新标签轴 `OptionType` 的三个值：`tag.option_relic` / `tag.option_levelup` / `tag.option_equipment`（Tags 表 TagIndex 63–65，Family/Group=OptionType，BitMask=-1）。`TagFamily` 运行期枚举同步新增 `OptionType=17`。
- `Rarity` 取既有 Rarity 轴（`tag.common/uncommon/rare/legendary`，可空）。
- `Weight` 仅升级必填；`GrantWeaponId` 仅装备必填（→ `combat.xlsx/Weapons.Id`，运行期仍以 `EquipmentContent.WeaponId` 暴露）。
- 运行期 `ProgressionContentTable.ParseOptions` 按 Type 分派回原有三本字典，`TryGetRelic/LevelUp/Equipment` 与 `Relics/LevelUps/Equipments` 属性保持不变；`EquipmentPanel` 四区计数 1/1/1/3 不变，并在三类条目上显示 Rarity。
- `AffixLinks` 表删除（数据为空；`CombatContentTable` 不再要求该表，`ContentBinder` 的手工表入口保留给测试）。行为词条当前没有数据侧宿主——将来要恢复时，应先定义唯一入口（例如实体行的 Affixes 列或新表），不要再造第二套。 **T250** 进一步删除 `ContentBinder` 的手工 AffixLinks 入口、`AffixTriggerSystem`、`ProjectileExpireBuffer` 与全部宿主槽位字段。

**验证**：validator `OK: 2969` exit 0；build 0/0；test **700/700**；编辑器 selftest 全 ok；守卫 errors=0。

### 26.18 角色表合并 `Actors` + 数值包按域必填（2026-12-03 落地，T195）

**一行 = 一个可生成角色**：`characters.xlsx/Actors` 取代 `Characters` + `Assemblies` + `VariantAssembly` 三张表。T209 后列：`Id, DisplayKey, DisplayName, VariantTag, Group, Kind, DefaultTeam, Control, Modules, BasePackage, GrowthPackage, SkillLoadout, Weapon, VisualPack, CameraPack, Affixes, StartingEquipment, HitRadius, HitHeight, Note`（删除了 `EquipmentPackage/InputPack/VisualSlot`）。

- `Group` 是**隐式装配**（原 `Assemblies.Id`）；`Modules` = 原装配模块 ∪ 变体追加模块（数据侧合并好）。运行期 `FillActors` 首次见到某 Group 时注册装配，随后每行注册定义 + 变体；`CharacterAssemblyRepository` 的公开 API（`Get/Find/Assemblies/ViewsOf/Count`）不变。
- 三表同名列（`BasePackage/GrowthPackage/SkillLoadout`）只保留一份；不再需要跨表一致性校验。
- `DisplayName` 是 HUD 中文覆写，空则回退 `DisplayKey` 的 l10n。

**数值包按域必填**（T195）：`check_statpack_surface` 不再要求每个包覆盖全部 58 个 StatId，而是按 `Actors` 行的 `(Kind, Layer)` 查校验器内唯一声明的 `STAT_DOMAINS` / `REQUIRED_DOMAINS`，取域并集作为必填集（Player Base 含 Weapon/Projectile/Dash，Monster Base 含 Ai 等）。未引用包回退全量。受击三件套 / 冲刺二件套 / 三抗四件套三条叠加检查原样保留；运行期折叠路径未改。

**验证**：validator `OK: 2915` exit 0；build 0/0；test **700/700**；编辑器 selftest 全 ok；守卫 errors=0。

### 26.17 ArtPacks 四字段：模型/动画/击中/销毁（2026-12-03 落地，T198）

**统一入口**：`combat.xlsx/ArtPacks` 一行同时承载四类表现 —— `ModelPath`（模型）、`AnimClips`（动画）、`HitVisual`（击中特效）、`DeathVisual`（销毁/死亡特效）。后两列是 `Effects.Id` 外键，`Effects` 表继续承载存活时长/顿帧/震屏三参数。

**唯一来源**：
- 命中特效：**发射方产物**的 ArtPack。有弹体看子弹包（`Projectiles.ObjectId → Objects.VisualPack`），近战/即时看武器包（`Weapons.ArtPack`）。`Weapons.EffectRef/ImpactEffect` 两列已删除。
- 子弹销毁：自身 ArtPack.`DeathVisual`，由宿主视图回收回调（`ViewRegistry.ReapDead → VisualBridge → CharacterSession.OnProjectileDespawn`）在回收时生成特效实体；没配才退回旧缩小球。
- 人物/怪物受击与死亡：`ActorFxDirector` 订阅 `DamageApplied` / `ActorKilled`，按受害者 `ViewAppearance.ArtPackSlot` → 自身 ArtPack 的 `HitVisual`/`DeathVisual` 播放。

**运行期形状**：`ArtPackContract` 注册进 `ContentIndex`（`ArtPackSlotOf/GetArtPack`），`ViewAppearance.ArtPackSlot`（-1 = 未解析）把「实体属于哪个外观包」带进 ECS；命中快照仍走 `DamageProfile.EffectSlot`，命中阶段不查表。

**边界（如实）**：多个 `CharacterSession` 共用同一个 `AppEvents` 时会各订阅一次 `ActorFxDirector`，特效会按会话数重复；当前每个场景只建一个会话，不触发。若将来多会话共享总线，需要把导演上提到场景级。

**验证**：validator `OK: 2921` exit 0；build 0/0；test **700/700**（新增 `ArtPackFxTests` 7 例，含「子弹包优先于武器包」「近战取武器包」「一次命中只生成一次」「受击/死亡各一次」）；守卫 errors=0。

### 26.16 目标锁与阵亡重选（Bounce / Homing 共用，2026-12-03 落地，T201）——**已被 T194 撤销**

> **T194 已整体回退本节**：`ProjectileTargeting`、`ProjectileMotion.Team/LockedTarget/BounceCommitted/RedirectRequested` 与 Bounce/Homing 目标锁均已删除；`ProjectileMotionKind` 只保留 Straight/Wave/Boomerang/Orbit/Spiral/Anchor。以下为历史记录。

**问题**：T200 的 `Bounce` 只在命中瞬间朝"下一个目标当时的位置"算一次方向；之后目标阵亡、被销毁或高速移动，子弹仍沿旧方向飞，表现为"弹射到空地"或"追不上"。`Homing` 虽然是每步扫描，但只按 `IncomingDamage + Transform3` 找最近实体，会把尸体、友军、无敌目标当成目标。

**目标锁状态**（`ProjectileMotion`）：

| 字段 | 含义 |
|---|---|
| `Team` | 发射瞬间的阵营快照；目标敌我判定在热路径上直接读它，不再每步 `World.TryGet<Team>` |
| `LockedTarget` | 当前锁定目标（`Entity.None` 显式初始化，红线 15） |
| `BounceCommitted` | Bounce **首次命中后**才置 true；未置位时不允许提前抢锁，否则弹射弹从出膛就变成追踪弹 |

**唯一判据 `ProjectileTargeting`**：

- `IsValid(World, Entity, TeamId)`：非 `None`、`World.IsAlive`、有 `IncomingDamage`、`InvulnerableRemaining <= 0`、`DeathState.IsDead == false`、有 `Team` 时敌对。
- `IsValid(in IncomingDamage, in DeathState, targetTeam, bulletTeam)`：给零分配扫描用的列重载，与 World 版同一口径（无敌 / 尸体 / 敌对）。
- `AimPoint(world, target, from, speed)`：目标当前位置 + `Velocity × (距离 / 弹速)` 的提前量；没有 `Velocity` 退回当前位置。

**每步更新（`ProjectileMotionSystem.UpdateTargetLock`）**：

1. 4 列查询 `IncomingDamage + Team + Transform3 + DeathState`，`TargetScan` 直接读 chunk 列，不逐候选 `World.TryGet`。
2. 优先沿用 `LockedTarget`；目标失效（阵亡 / 无敌 / 销毁 / 换阵营）→ 在半径内重选最近有效目标（Bounce = `BounceRadius`，Homing = 无限），并排除 `LastHitTarget`。
3. 没有备选 → 清锁、沿当前方向继续飞；**不追尸体、不因此立即死亡**。
4. Bounce 每步把方向直接指向提前量瞄准点（即时跟踪）；Homing 仍受 `HomingTurnDegrees` 限速。
5. 目标阵亡无论发生在命中判定之前还是之后，下一步扫描都会自然切换；同时 `HitDetectionSystem` 与 `AreaDamageSystem` 在目标收集阶段跳过 `DeathState.IsDead`，尸体不会再被几何命中或吃溅射（否则弹射会白耗一次并从尸体位置改向）。

**验证**：`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **717/717**（新增 10 例：目标有效性/提前量 3 例、弹射阵亡重选/无备选继续/移动目标 3 例、追踪阵亡重选/忽略尸体友军 2 例、尸体不进命中/范围候选 2 例）；架构守卫 `errors=0`。

**扩展成本**：新增一种需要目标锁的弹道 = 在 `UpdateTargetLock` 的 `Mode` / `Policy` 判断里加一项（`ProjectileMotionSystem` 1 个文件）；目标有效性规则只改 `ProjectileTargeting` 一处。

### 26.21 子弹投送参数：弹道数量 / 散射 / 穿透 / 弹射（2026-12-04 落地，T244–T246）

**投送方式是有专属参数的**，不再把「子弹才有的字段」平铺成武器契约上的杂货柜。`WeaponDelivery.Projectile` 对应一个只读值类型 `ProjectileDeliveryParams`；将来新增近战扇形、光束等投送方式时，各自新增自己的 Params 结构，互不携带对方字段。

**数据（`combat.xlsx/Weapons`，schema 13）**：

| 列 | 类型 | 语义 | 缺省 |
|---|---|---|---|
| `PelletsPerShot` | int | 一次开火生成的子弹数（≥1） | 1 |
| `SpreadDegrees` | float | 散布扇面**总**角度（度，0..360）；0 = 不散射 | 0 |
| `ScatteredPellets` | int | 其中随机偏移的颗数（0..PelletsPerShot），其余沿瞄准方向精确飞行 | 0 |
| `PierceCount` | int | 还能额外穿透几个目标（0 = 命中即消失） | 0 |
| `BounceCount` | int | 命中后折向附近其他敌人的次数（0 = 不弹射） | 0 |

校验器强制：五列**只有 `Delivery=Projectile` 才能填**（其他投送方式必须留空，避免「配了但永不生效」的死数据）；`ScatteredPellets <= PelletsPerShot`；`SpreadDegrees ∈ [0,360]`；两个 Count ∈ [0,100]。

**编辑器（投送模块注册表）**：`tools/preset_editor/components.py` 的 `DELIVERY_MODULES` 是「投送方式 → 专属参数段」的唯一声明点。武器页先把不属于任何模块的列渲染成「武器」段，再按当前 `Delivery` 追加模块段（子弹 = 「子弹参数」五字段）。新增投送方式 = 注册表加一条 + xlsx 加列，`entity.py` 的分支逻辑不用改；`entity_selftest` 钉住「注册表 key 必须是合法枚举成员」「字段必须是真实列」「模块字段恰好出现一次」。

**运行期（ECS）**：

1. `ContentBinder` 把五列绑进 `WeaponContract.ProjectileParams`（`ProjectileDeliveryParams`，缺列/空值走缺省）。
2. `FireProjectileSkill` 一次施放循环 `BulletSpread.PelletCount` 次；前 `ScatteredPellets` 颗用 `RandomStreams.For(root, RandomSalt.Spread)` 的**独立子流**在 `±SpreadDegrees/2` 内偏转（不消费根流，暴击/幸运序列不受影响），其余颗精确沿瞄准方向。暴击/幸运每枪仍只掷一次，N 颗共享同一份伤害快照。
3. 出生时 `ProjectileMotion.PierceLeft/BounceLeft` 从契约快照（`FireProjectileSkill` 与 `ContentSpawner` 两条铸造路径同口径）。
4. `HitDetectionSystem` 命中后：先用 `LastHitTarget` 去重（同一目标只打一次），再按 `BounceLeft > 0 && 射程内存在其他敌人` → 写 `RedirectDirection/HasRedirect` 请求（不置死）；否则 `PierceLeft > 0` → 递减继续；都耗尽才置死。弹射目标 = 真实接触点出发、射程内最近的、未死亡的其他敌对目标。
5. `ProjectileMotionSystem` 是**唯一**消费改向请求并写 `Velocity/LaunchDirection/Transform3.Rotation` 的地方（J1）；`Straight` 分支不重算速度，所以必须在消费点显式写 `Velocity.Linear`。

**验证**：validator `OK: 1070` exit 0；编辑器 selftest 全 ok；build 0/0；test **639/639**（新增 `BulletDeliveryParamsTests` 2 例、`PierceBounceTests` 5 例）；架构守卫 errors=0。

**边界（如实）**：派生子弹（词条生成）仍每次只生成一颗；多发只作用于「扣扳机」的首发路径。弹射没有独立半径列，搜索范围复用武器 `Range`（避免新增无需求参数与魔法数）。

---

### 26.22 弹射选敌目标池：空间索引 + 目标统计组件（2026-12-06 落地，T255）

**问题**：`HitDetectionSystem` 的弹射分支原先是「命中后扫一遍全体目标快照」。子弹一多就是 O(子弹 × 目标)，上万怪物时最先炸的就是这里；而且它只按距离选敌，弹射会反复落到最近的那一个目标上。

**新增组件 `TargetCombatStats`**（`scripts/combat/Components/TargetCombatStats.cs`，unmanaged）：

| 字段 | 语义 | 唯一写入方 |
|---|---|---|
| `DamageHits` | 被伤害次数（实际扣血一次 +1） | `DamageResolutionSystem` |
| `BounceHits` | 被弹射次数（被选为弹射目标 +1） | `HitDetectionSystem` |
| `DistanceToPlayer` | 离最近存活玩家输入角色的距离（玩家阵营自身 = 0；无玩家 = +∞） | `TargetPoolSystem`（每固定步刷新） |

组件与 `IncomingDamage` **同生**：`CapabilitySets` 的 `[Capability.IncomingDamage]` 行同时声明两者，装配期一次成型（不产生第二次原型迁移）；`MapPropSpawnSystem` 的可破坏物件同步挂上。没有受击状态的实体（子弹 / 纯装饰）不带它，因此也不会进入弹射候选。

**目标池 `TargetPool`**（`scripts/combat/TargetPool.cs`）：

- 4m 边长的均匀网格（XZ 平面；`Dictionary<long,int>` 格头 + 并行数组 + 链表，稳态零分配）。每固定步由 `TargetPoolSystem` 做一次 **O(n)** 重建；同一步内的查询只看接触点覆盖到的少数格，复杂度与目标总数无关。
- 选敌判据（确定性）：**`BounceHits` 小者优先 → 离开火者近者优先 → 槽位号小者优先**。候选仍限制在「接触点 → 武器射程内」，这是物理上够得着的约束；跳过刚命中的目标与尸体。
- 查询只返回方向请求，运动落地仍归 `ProjectileMotionSystem`（J1 不变）。
- **弹射不回头（T259）**：只记「最近命中」时，A→B 之后 A 仍是「弹射次数最少」的候选（它只是被直接命中、没被弹射过），子弹会弹回 A。`ProjectileMotion` 增加命中历史 `HitHistory`（`[InlineArray(8)]` 定长 8 槽，非托管零分配；`ProjectileHitHistory` 是唯一读写入口）：命中检测去重与弹射选敌都按历史排除「本颗子弹打过的所有敌人」。环形写满后覆盖最旧——密集怪群连续弹射超过 8 次时最久远的目标会重新可选，属定长内存的上限。回归用例：A→B→C 必须选 C；离开后压回旧目标也不得重复命中。
- 性能观测：`CandidatesExamined` 暴露一次查询实际考察的候选数，测试用它钉住「1 万目标只碰几百个」。

**帧内顺序**：`TargetPoolSystem`（FixedUpdate，`[UpdateBefore(HitDetectionSystem)]`）→ `HitDetectionSystem` → `DamageResolutionSystem`；`CombatPipelinePlan.FireModuleSystems` 已登记（反向扫描测试会拦「新系统忘登记」）。

**验证**：build 0 errors；test **649/649**（新增 `BounceTargetPoolTests` 8 例：次数优先 / 距离 tie-break / 排除刚命中 / 跳过尸体 / 距离刷新 / 两条计数接线 / 1 万目标候选数上界）；架构守卫 errors=0。

**后续修正（T257，2026-12-06）**：`FireAndHitChain_SteadyStateAllocatesNothing` 在用户把弹速从 28 调到 10 后报 50960 字节。逐帧探针显示**只有测量第 10 帧非零**，且目标池 `Rebuild`/选敌查询各 64 次实测分配 **0 字节**——结论是测量区间里撞上了一次性的 chunk 扩容，不是目标池泄漏。根因：warm-up 固定 64 帧，而子弹寿命 = 射程 / 弹速（10 m/s → 2.4s ≈ 144 帧），没到稳态就开测。修正为 `PrimeFrames = 256`（≈4.27s，覆盖慢弹速），用例恢复 0 分配。

## 11. 变更日志

| 日期 | 版本 | 任务 | 变更摘要 |
|---|---|---|---|
| 2026-12-18 | v207 | **运行前模型资产门禁（T265，会话 hero-anim-model）** | 把「模型缺失只静默回退三棱柱/箭头」变成启动前明确失败。① 新增纯 stdlib 的 `tools/check_runtime_assets.py`：读 `data/generated/combat.json` 的 `ArtPacks.Id/ModelPath` 与 `characters.json` 的 `Actors.VisualPack`；`ModelPath` 为空/null 跳过（`vp_none` 语义），`res://` 映射到仓库根后判定——**被角色引用且文件缺失 = ERROR（exit 1）**，**未被角色引用（武器/子弹等，箭头回落属既定设计）缺文件 = WARNING（仍 exit 0）**；**Actors 引用了 ArtPacks 中不存在的包 Id = ERROR（exit 1，消息点名角色引用与缺失包 id）**；**生成物缺失 / JSON 损坏 / 结构漂移（有角色引用但一条 ModelPath 都没检查到，如列名漂移）= 环境错误（exit 2，提示先运行 `gen_content_json.py`）**。② `--self-test` 用临时夹具覆盖四组退出码，并新增「actor 引用悬空 → exit 1」「checked==0 结构漂移 → exit 2」「同一模型被 actor 与非 actor 共用 → ERROR+WARNING 分级、exit 1」。③ `tools/run_game.sh` 启动前自动跑门禁：`rc==2` 判定生成物缺失/损坏并 `exit 2`（不再误报缺资产），`rc==1` 才打印「请先补齐模型资产」并 `exit 1`；新增 `--skip-asset-check` 逃生口（不透传给 Godot），参数剥离遇 `--` 即停止，`--` 及其后参数原样透传。详见 §54.7.1 | `tools/check_runtime_assets.py`、`tools/run_game.sh`、`tools/art/README_STANDIN_HERO.md`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-18 | v206 | **模型资产缺失的静默回退 + CC0 替身模型（T264，会话 hero-anim-model）** | 用户报「测试人物没有模型」。根因：`assets/` 整目录被 `.gitignore` 忽略、`素材/` 又不随仓库分发，干净检出没有 `assets/models/hero_humanoid.glb`；数据表与绑定链全对，`ResourceLoader` 加载失败后运行期**静默回退三棱柱**、无任何报错。修复：① `.gitignore` 把 `assets/` 改为「放行目录 + 只放行 `assets/models/hero_humanoid.glb`」的例外模式，把 CC0 替身模型（Quaternius Cube Guy，1.8m / 32 骨 / 18 段动画，sha256 `786f7b41…ae79d7e`）入库；② 新增 `tools/art/fbx_to_glb.mjs`（three@0.160.1 headless FBX→GLB，写后校验产物存在且非空）与 `tools/art/README_STANDIN_HERO.md`（来源/命令/缩放 0.0067/SHA/片段清单，务必显式指定输出路径）；③ `lit_test_hero`/`vp_dummy` 的 `AnimClips` 由 `attack=Idle_Atta` 改为 `attack=Idle_Attack`（`AnimationClipMap` 不做前缀匹配，旧值解析为 null）并同步 `CharacterContentSet` 兜底镜像；④ `VisualPackModelWiringTests` 拆成「生成物契约」与「glb 存在 + 二进制头」两条独立用例（后者不依赖 `data/generated/`）；⑤ 灰盒自检 `arrowViews` 语义收敛为「真实回落到箭头占位形状的视图数」，`ok` 判据仍用 `actorViewSlots == ExpectedActors`。原版素材恢复后 `normalize_models.py` 会覆盖同名文件。未改玩法数值 | `assets/models/hero_humanoid.glb`、`.gitignore`、`tools/art/{fbx_to_glb.mjs,README_STANDIN_HERO.md}`、`scripts/data/CharacterContentSet.cs`、`tests/Content/Data/VisualPackModelWiringTests.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-14 | v205 | **run_game.sh 高负载提示 + 帧率复测（T263 续）** | 用户反馈「帧数 30–40 跳变，不符合要求」。**复测结论**：同一台机器把负载从上轮 ≈50 降到 **≈11** 后，独立运行灰盒 vsync-on 实测 **50–60fps**（去掉窗口首帧一次性 1000ms 卡顿后，14/16 秒 = **87.5% ≥55fps**，达验收线），`--disable-vsync` 不封顶更达 **373–716fps（≈1.4–2.7ms/帧）**——证明**游戏本体不是瓶颈**。当前 CPU 榜首是**别的项目**在跑：`qemu-system-x86_64 -avd paint_avd -gpu swiftshader_indirect`（软件渲染 **≈1173%≈12 核**）+ `llvm-obfuscator`/`sha256sum`/`python3` 混淆流水线各 100% + 一个卡死的 `import`(ImageMagick) 100%；上轮 30–40 正是这些**叠加 `NarutoSenki` 的 26 个 `cc1plus`** 把 load 冲到 **≈50**、再被 60Hz vsync 量化成半帧率 30fps 所致。为防再次被误判，`tools/run_game.sh` 启动时读 `/proc/loadavg`，当 `load > 核数×0.7` 时向 stderr 打印一行**非阻断**提示（说明 vsync 量化成因 + 建议 `--disable-vsync --max-fps 60` 或关闭后台重活）。**未改任何游戏数值/逻辑**。验证：`bash -n` 通过、伪造 `nproc=2` 时提示正确打印且 `exec` 继续、真实 28 核 load 7.59 时静默、真实灰盒采样达标。 | `tools/run_game.sh`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-13 | v204 | **独立运行脚本 + 编辑器 F5 与独立运行帧率对照（T263）** | 新增 `tools/run_game.sh`：不经编辑器直接运行场景（别名 `main/greybox/training/hordesim/dungeonmap2d`，额外参数原样透传给 Godot 以支持 `--print-fps`；godot 查找 `$GODOT` > PATH > `~/bin/godot`；相对场景路径按 `--path` 工程根解析）。**复核（2026-12-14，修正初版误判）**：初版把主因归为「编辑器 F5 开销」是**错的**。用 `--disable-vsync` 实测灰盒独立运行 **240–430fps**、GPU 仅 5%，证明游戏本身极轻（每帧约 3ms，非 CPU/GPU 瓶颈）。真正根因是**整机 CPU 被外部重活榨干 + 60Hz 垂直同步量化**：复测时本机 load average **≈50**（`NarutoSenki` C++ 构建 **26 个 `cc1plus`** + Android 模拟器 `qemu ... swiftshader_indirect` 约 **218% CPU** + IDE 索引 java/kotlin-lsp），此状态下 vsync-on 灰盒实测 **33/38/49/43fps**（即用户反馈的「30–40 跳变」）。60Hz 下任一帧越过 16.6ms 就被量化成半帧率 30fps。**结论：游戏不是瓶颈，机器空闲时 vsync-on 应稳定 60fps**。缓解：测试/游玩时暂停 Android 模拟器与 C++ 编译、让 IDE 索引跑完，或运行加 `--disable-vsync`（可配 `--max-fps 60` 避免空转高帧）。**未加任何游戏数值**。验证：`bash -n` 通过、`GODOT=/bin/echo` 干跑映射/透传正确、异 cwd 加载灰盒 `actors=5/5 monsters=4/4` 无加载失败、独立运行采样达标。 | `tools/run_game.sh`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-13 | v203 | **GDExtension Linux 构建落地（消除编辑器 linux.x86_64 报错 + 一键脚本）** | 用户 Ubuntu 上点 F5 反复报 `No GDExtension library found for current OS and architecture (linux.x86_64)` / `GDExtension dynamic library not found`。根因：`.gdextension` 的 `[libraries]` 只有 `windows.debug/release`，Linux 无对应键；且 `native/CMakeLists.txt` 只设了 Windows 用的 `RUNTIME_OUTPUT_DIRECTORY`、输出名硬编码 `windows`，Linux 的 `.so` 走 `LIBRARY_OUTPUT_DIRECTORY` 不会落到 `addons/bin`。修复：① `.gdextension` 增 `linux.debug.x86_64` / `linux.release.x86_64` 两键；② CMake 按 `WIN32/APPLE/else` 与 `CMAKE_SYSTEM_PROCESSOR` 推导 `platform/arch`，输出名改 `biu_biu_native.<platform>.<Cfg>.<arch>`，并补 `LIBRARY_OUTPUT_DIRECTORY`（含每档）指向 `addons/bin`，Linux `.so` 落点正确；③ 新增 `native/build_native.sh`（`build_native.ps1` 的 bash 等价：一键克隆 godot-cpp 到锁 commit `e103d34`→cmake+ninja 编 Debug/Release→校验产物），网络不稳可用 `GODOTCPP_REPO` 覆盖换镜像；④ `.gitignore` 忽略 `native/build-linux-*/`。**验证**：`native/build_native.sh` 端到端 exit 0，产出 Debug 6,579,288 B / Release 298,104 B 的 `.so`；`dotnet test` **636/636**。说明：该扩展注册的 `NativeEcsBatchSolverStub` 当前**未被 C# 使用**（报错本身不影响玩法），按用户要求补齐 Linux 构建以消除报错；FPS 观感问题另立任务。 | `addons/biu_biu_native/biu_biu_native.gdextension`、`native/CMakeLists.txt`、`native/build_native.sh`、`native/build_native.ps1`、`.gitignore`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-11 | v202 | **训练房相机正交正俯视（rescue-wip 续做）** | `TrainingRoomScene.FrameCameraToRoom` 改为正交(Orthogonal)正俯视：取景基准用房间边长×`OrthoHeightFactor`(1.25)、相机置于中心正上方（高度=边长×√2 保证裁剪面覆盖整屋）、`LookAt(Zero, Vector3.Forward)`。删除旧常量 `CameraBackFactor`/`CameraHeightFactor`。`GreyboxArenaScene` 仅更新一条失效注释，行为不变（其跟随 rig 每帧接管相机）。**未加每帧覆写**（会与跟随 rig 抢相机）。来源：备份 ref `origin/backup/windows-rescue-20261211`(c6f646e) 的未提交 WIP；其余候选改动经核对已在 main 落地或属已删除概念，未移植。**验证**：`dotnet build` 0 错误、`dotnet test` **636/636**；画面观感需在 Godot 里人验。 | `scripts/host/debug/{TrainingRoomScene,GreyboxArenaScene}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-11 | v201 | **工具链补齐 + NuGet 离线源切 Linux** | 当前 Ubuntu 24.04 补齐并实测：① dotnet SDK **10.0.405**（`~/.dotnet/dotnet`）、Godot **4.7.2.stable.mono**（`~/bin/godot`）、pwsh **7.7.1**（`~/bin/pwsh`）、openpyxl 3.1.5 / XlsxWriter 3.3.5 均可用；② `nuget.config` 的 `E:\Godot\GodotSharp\Tools\nupkgs` 改为 Linux 绝对路径 `/home/qiansenwei/opt/godot-4.7.2-mono/Godot_v4.7.2-stable_mono_linux_x86_64/GodotSharp/Tools/nupkgs`，保留 `<clear/>` 且继续禁止公网源；③ 先 `python3 -B tools/data_pipeline/gen_content_json.py` 生成 `data/generated`，再实测 `dotnet build` **0 错误**、`dotnet test tests/BiuBiuOrigin.Tests.csproj` **633/633 通过**；④ `pwsh -File tools/check_architecture.ps1` 可启动但 Linux 路径/基线口径误报（`new=315 / errors=72 / warnings=243`，exit 1），**脚本逻辑未改**，当前不作为合并门禁；⑤ `validate_content_xlsx.py` 报 4 个 `assets/models/*.glb` 不存在（素材目录未迁移的环境问题，非本次改动引入）。 | `nuget.config`、`AGENTS.md`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md`、`docs/rules/02-tech-selection.md`、`tests/README.md`、`tools/data_pipeline/README.md`、`docs/prompts/{QUICK-START,task-prompt-template}.md` |
| 2026-12-11 | v200 | **环境说明迁移到 Ubuntu 24.04（去掉 Windows/WSL 假设）** | 按当前开发机事实更新全部现行环境/构建/工具说明，不改代码逻辑与历史记录：① 现行事实——Ubuntu 24.04，gcc/g++/python3/node/npm/java/gradle/adb 可用，cmake/ninja 由 pipx 提供（4.5.1/1.13.2），**dotnet / Godot / clang / ccache / pwsh 未安装**（迁移待补齐）；② 口径统一为「未安装 = 迁移待补齐，未执行须如实注明」，Windows 10、d3d12、MSVC、`E:\`/`D:\` 路径改标「历史」；③ 构建/测试/会话流程改 bash + git 原生（**在会话 worktree 内 rebase origin/main → 回 main `merge --no-ff`**），`tools/*.ps1` 保留为遗留并加头注释；④ `nuget.config` 离线源仍指向 `E:\Godot\GodotSharp\Tools\nupkgs`，标为迁移阻塞（未凭记忆改路径）。**未执行** `dotnet build` / 架构守卫 / `dotnet test`（工具链缺失）。 | `AGENTS.md`、`docs/architecture/{ARCHITECTURE,ECS,PRESET_EDITOR}.md`、`docs/rules/{01,02,04,07,08}-*.md`、`docs/design/character-hud-contract.md`、`docs/modules/**`、`docs/prompts/*.md`、`tests/README.md`、`nuget.config`、`native/{CMakeLists.txt,build_native.ps1}`、`tools/**/README.md`、`tools/{check_all,check_architecture,env,fix_godot_scan_dirs,session}.ps1`、`tools/{publish_and_build.sh,preset_editor/start.sh}`、`.claude/skills/{session-workflow,drive-task,done}/SKILL.md` |
| 2026-12-08 | v199 | **3D 场景格边长倍率 0.3（T261）** | 用户：「场景太大了，每个 2D 方格代表的 3D 面积大过头了，设置一个倍率。初始 0.3」。① `config/tile_catalog.json` 的 `metersPerCell` 6.0 → **1.8**（6.0 × 0.3），`humanHeightMeters` 保持 1.8 ⇒ `cellPerHuman` 3.33 → 1.0（一格≈一个人高）；② `DungeonOptions.TileSizeMetersDefault` 6f → 1.8f，2D 模拟场景（HordeSim2D）与 3D 主场景继续共用同一尺度；③ `TileScaleBands.MinReasonable` 2f → 1f（原 2.0~3.5 参考区间不再覆盖用户选定的一格一人高）；④ `TileCatalogPresetTests` 真表断言 1.8 且 0 告警。**边界（如实登记）**：人物移速 5.2 m/s 是数据绝对值，格子变小后每秒跨过的格数由 0.87 → 2.9，手感需另调 `characters.xlsx`；`config/dungeon_generation.json` 的 `fixed.CellSizeMeters=2.0` 仍是写只读死字段（`DungeonConfig.CellSizeMeters` 无运行期读取方），本任务未接线。 | `config/tile_catalog.json`、`scripts/host/DungeonOptions.cs`、`scripts/host/debug/HordeSim2DScene.cs`、`scripts/spawn/rooms/TileCatalogParser.cs`、`tests/Rooms/TileCatalogPresetTests.cs`、`docs/architecture/{ARCHITECTURE,ROOM_3D_TILES}.md` |
| 2026-12-08 | v198 | **Sim2D 群潮池接回训练假人（T260）** | 用户「Sim2D 模拟游戏难度没有怪物数据」。根因：T171 把 `config/horde.json` 的 `monsters` 清空为 `[]`，`HordeSim2DScene` 的探针同步改成断言「0 怪」。修复：① 怪物池接回 `[{ "characterId": "test_dummy", "weight": 1 }]`（假人定义/数值包已在 `characters.xlsx`，刷怪与装配链路无需改）；② 探针检查点改按 `min(∫spawnRate, maxAlive(t)) ±1` 核对存活/累计生成，并要求 `markers == alive + 1`。**验证**：`[HordeProbe]` t=0/180/360/540/600 → monsters=0/34/63/90/99、power=1.000/1.300/1.760/2.240/2.400、markers=alive+1，全 `ok=True`；build 0/0、test **633/633**、守卫 errors=0。详见 §61.8 | `config/horde.json`、`scripts/host/debug/HordeSim2DScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/T260.md`、`docs/tasks.md` |
| 2026-12-06 | v197 | **弹射不回头：子弹命中历史（T259）** | 用户报「子弹击中鼠标指向的敌人后弹向下一个，第二次弹射居然弹回上一个」。根因：`ProjectileMotion` 只记最近一个目标（`LastHitTarget`）；A→B 后 A 的 `BounceHits` 仍为 0（它只是被直接命中、没被弹射过），按「弹射次数最少」又被选中。修正：新增定长命中历史 `EntityHitHistory`（`[InlineArray(8)]`，非托管、随组件复制、零分配）与唯一读写入口 `ProjectileHitHistory`；命中检测去重与 `TargetPool` 弹射选敌都改为按历史排除「本颗子弹打过的所有敌人」（环形 8 槽，写满覆盖最旧）。回归：A→B→C 必须选 C；离开后压回旧目标不得重复命中。**验证**：test **633/633**（新增 2 例）、build 0 errors、守卫 errors=0。详见 §26.22。 | `scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/ProjectileHitHistory.cs`、`scripts/combat/{TargetPool,HitDetectionSystem}.cs`、`tests/Combat/BounceTargetPoolTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v196 | **预设网页一键同步远端（T258）** | 预设编辑器新增「同步远端」按钮与 `POST /api/publish`。① 新增 `tools/preset_editor/publish.py`：解析 `git status --porcelain -z`（含 rename）、白名单过滤（`data/excel/*.xlsx` + 三个 config）、非数据改动拒绝、平台/分支预检、退出码→阶段映射（1 precheck/2 push/3 windows-pull/4 build/5 data）、dryRun；`publish_selftest` 用纯函数 + fake runner，不跑 git/网络。② `server.py` 新增 `/api/publish`（持 `_SAVE_LOCK`，支持空 body 与 dryRun），`--selftest` 追加 `publish=ok`。③ 前端 `index.html`/`app.js`：`save()` 改为返回 Promise，按钮先保存再发布，确认框 + 阶段化错误显示。**验证**：`py_compile` ok、`server.py --selftest` 全 ok（含 `publish=ok`）、`node --check app.js` ok、HTTP `/api/health` 200 与 `/api/publish` dryRun 路由可达（worktree 分支下正确返回 precheck）；**未执行真实 push/Windows 编译**（对外操作，留给人点按钮）。 | `tools/preset_editor/publish.py`（新建）、`tools/preset_editor/server.py`、`tools/preset_editor/static/{index.html,app.js}`、`tools/preset_editor/README.md`、`docs/architecture/{PRESET_EDITOR,ARCHITECTURE}.md` |
| 2026-12-06 | v195 | **删除无运行期读取方的 Skill/Projectile DisplayKey（T254）** | 红线 13 收口：`Skills.DisplayKey` 与 `Projectiles.DisplayKey` 只有解析/测试/图鉴生成器读取，运行期无消费方。① **数据**：`characters.xlsx/Skills` 与 `combat.xlsx/Projectiles` 各删 `DisplayKey` 列；characters/combat schema 13→14（`_Meta`、生成器、校验器、`GeneratedContentSet` 同步）。② **契约**：`SkillContract`/`ProjectileContract` 删 `DisplayKey` 属性与构造参数；`ContentBinder.ProjectileColumns`/`BindProjectile` 与 `CharacterContentSet` 的技能解析同步。③ **工具/测试**：生成器/校验器/`gen_codex.py`（子弹名回退 Id）/预设编辑器展示同步；`ContentBinderTests` 与 `CombatContentParityTests` 删子弹 DisplayKey 断言。**保留**：`WeaponContract.DisplayKey`（武器摘要）与 `Actors.DisplayKey/DisplayName`（HUD 名字）。**验证**：build 0/0、validator **1157** 项、编辑器 selftest 全 ok、test **631/631**、守卫 errors=0。 | `data/excel/{characters,combat}.xlsx`、`scripts/core/Content/{SkillContract,ProjectileContract}.cs`、`scripts/data/{CharacterContentSet,GeneratedContentSet}.cs`、`scripts/data/Content/ContentBinder.cs`、`tools/data_pipeline/{gen_characters_xlsx,gen_combat_xlsx,validate_content_xlsx,gen_codex}.py`、`tools/preset_editor/display.py`、`tests/Content/Data/{ContentBinderTests,CombatContentParityTests}.cs`、`tools/data_pipeline/README.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v194 | **数据/配置/文档残留收口（T253）** | 清掉数据大清洗后仍留在工具/配置/文档里的失效引用。① **校验器漂移**：`ENUMS["ActorKind"]` 去掉运行期已退役的 `Boss/Summon/Destructible`（C# 只实现 Player/Monster/Elite）；`ENUMS["TeamId"]` 补上 C# 已有的 `Destructible`；`gen_characters_xlsx.py` 表头说明与 `gen_codex.py` 怪物筛选同步。② **`Affixes` 死列删除**：`Trigger/ConditionTags/CooldownSeconds/MaxTriggers/Priority` 五列（T250 删除触发链后已无读取方）从 xlsx、`gen_progression_xlsx.py`、校验器、`ContentBinder.AffixColumns` 与 `ContentBinderTests` 一并删除；progression schema 4→5（`_Meta`、`SCHEMA_VERSIONS`、`ExpectedSchemaVersions` 同步）。
③ **预设编辑器显示配置**：`config/preset_display.json` 删除 `ActorKind.Boss/Summon/Destructible` 与 `AffixAction.Reload/WeaponAttack/Dash/SwapWeapon`（T221 已迁到 `SkillAction`），补 `TeamId.Destructible`。④ **架构守卫白名单**：删除指向已删除目录的 `tools/asset_viewer/**`。⑤ **失效文档路径**：`ECS.md` 的 `components/View.cs` → `OfficialComponents.cs`；`AGENTS.md`/`native/build_native.ps1` 的 `native/README.md` → `native/build_native.ps1`；`rules/04` 删除 `presentation.xlsx` 与 per-id `.tres`/`index/*.json`/`schema/*.json` 描述；`rules/05` 的 `scripts/data/StatId.cs` → `scripts/core/StatId.cs` 并删除不存在的 `statids.json`/`stat_ids.gd` 生成物；`data_pipeline/README` 与 `character-hud-contract.md` 加过期提示。**验证**：build 0/0、`validate_content_xlsx.py` 通过、预设编辑器 selftest 通过、架构守卫 errors=0。 | `tools/data_pipeline/{validate_content_xlsx,gen_characters_xlsx,gen_codex}.py`、`config/{preset_display,architecture-rules}.json`、`docs/architecture/{ARCHITECTURE,ECS}.md`、`docs/rules/{04-data-driven,05-numeric-package}.md`、`docs/design/character-hud-contract.md`、`docs/modules/{地编,ECS架构师}/README.md`、`tools/data_pipeline/README.md`、`AGENTS.md`、`native/build_native.ps1` |
| 2026-12-06 | v193 | **清理写只读组件与字段（T252）** | 删「只写不读」的组件/字段与 T249 后孤立的房间内容链。① **孤儿链**：`DefaultRoomContentSpawner`（含 `RoomMember`/`RoomContentSpawnConfig`）、`IRoomContentSpawner`、`RoomContentDispatcher`、`RoomBuildContext` 全部 0 引用，删除；`IRoomBuildContext` 接口保留。② **写只读组件**：`StatLayerSlots` 从 `OfficialComponents`/`CapabilitySets`/`CapabilityAssembler`/`ActorAssemblySystem` 全链删除。③ **纯写字段**：`SkillState.RequestedHold`、`IncomingDamage.LastDamageAmount`、`SpawnTrace.Reason/SpawnStep`、`ContentSlot.ObjectSlot`。④ **重复外观载体**：`VisualPackSpec.HitVisual/DeathVisual` 与 `CharacterVisualPack.ColorHex/HitVisual/DeathVisual` 删除——命中/死亡特效唯一来源仍是 `ArtPackContract`。**验证**：build 0/0、test **631/631**（删 1 条只为已删字段构造的用例）、架构守卫 errors=0。 | `scripts/spawn/rooms/DefaultRoomContentSpawner.cs`（删除）、`scripts/spawn/rooms/{IRoomContentPlanner,IRoomBuildContext}.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/combat/Factory/{CapabilitySets,CapabilityAssembler}.cs`、`scripts/actor/{ActorAssemblySystem,ActorComponents}.cs`、`scripts/combat/{Components/DamageComponents,Components/SpawnComponents,DamageResolutionSystem,KnockbackFormula,Factory/ContentSpawner}.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`scripts/data/{CombatVisualPacks,CharacterAssemblySpec,CharacterContentSet}.cs`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v192 | **删除仅测试使用的重复实现（T251）** | 侦察确认两处生产 0 引用、仅测试（或仅注释）提及的重复实现：① `HostSkillContext`（`scripts/host/control/`）生产 0 引用，`CharacterSession` 早已改用 `SessionSkillContext`；测试文件全部自建最小实现，只是注释里提到它。② `TileLayoutBuilder`/`TileLayout`/`TilePlacement`（`scripts/spawn/rooms/`）只被 `tests/Rooms/TileLayoutTests.cs` 使用，旧 3D 铺砖决策层已被 `MapTileSpawnSystem` → `TileBatchView` 取代（T249 删除渲染端后彻底悬空）。删除三个文件并修正 4 处测试注释；`TileCatalog`/`TileCatalogParser`/`TileCatalogLoader` 保留（当前铺砖管线仍用）。**验证**：build 0/0、test 全绿、架构守卫 errors=0。 | `scripts/host/control/HostSkillContext.cs`（删除）、`scripts/spawn/rooms/TileLayoutBuilder.cs`（删除）、`tests/Rooms/TileLayoutTests.cs`（删除）、`tests/Combat/{CombatChainRig,PlayerArmedFireChainTests,ArtPackFxTests}.cs`、`tests/Characters/HeroIntegrationTests.cs`、`docs/architecture/{ARCHITECTURE,ROOM_3D_TILES}.md` |
| 2026-12-06 | v191 | **稳态零分配用例：warm-up 覆盖子弹寿命（T257）** | 用户把弹速 28→10 后 `FireAndHitChain_SteadyStateAllocatesNothing` 稳定报 50960 字节。诊断：逐帧分配探针只有测量第 10 帧非零；`TargetPool.Rebuild` 与 `TrySelectBounceTarget` 各 64 次实测 **0 字节**——不是目标池泄漏，是测量区间内的一次性 chunk 扩容。根因：warm-up 固定 64 帧，而子弹寿命 = 射程/弹速（2.4s），慢弹速下没到稳态就开测。修正：新增 `PrimeFrames = 256`（≈4.27s）替代 `MeasureFrames` 做 warm-up，注释写明「必须覆盖子弹寿命」。**验证**：该用例与测量自检用例在用户数据（弹速 10）下通过；全量 test **649/649**；build 0 errors；守卫 errors=0。 | `tests/Combat/PlayerArmedFireChainTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v190 | **删除行为词条槽与事件触发链（T250）** | T196 删除了 `AffixLinks` 表，但运行期槽位与触发链一直空转：`Weapons/Projectiles` 的 `AffixSlot0..3/AffixCount` 永远为空，`AffixTriggerSystem` 收不到任何词条。① **删除整文件**：`scripts/combat/Affix/{AffixTriggerSystem,ProjectileExpireBuffer}.cs`、`tests/Content/AffixModelUnificationTests.cs`。② **契约收缩**：`AffixContract` 只留 `ActionKind/TargetObjectSlot/Value`，删 `AffixTrigger`/`AffixOwnerKind`/条件位集/冷却/次数/优先级；`WeaponContract`/`ProjectileContract` 删词条槽字段。③ **绑定层**：`ContentBinder` 删 `AffixLinkColumns`/`_affixSlotsByOwner`/`BindAffixLink`/`AffixSlotsOf` 与 `BuildFrom/BindAll` 的 `affixLinks` 参数；`BindAffix` 只读 `AffixId/ActionKind/Target/Value`，`ConditionTags` 非空即抛异常。④ **运行期**：`ProjectileMotionSystem` 不再持有寿终缓冲、到期只写死亡，构造改为无参；`CharacterSession` 与 `CombatPipelinePlan` 去掉触发系统注册；`ProgressionContentTable` 不再解析 `Trigger`。⑤ **保留**：`AffixContract`/`AffixAction`/`AffixActionExecutor`/`AffixSkill` 继续服务技能施放词条；`AffixFold` 数值折叠完全不动。**验证**：build 0/0、test **639/639**（删 2 条 AffixLinks 用例）、架构守卫 errors=0。**遗留**：`Affixes` 的 Trigger/CooldownSeconds/MaxTriggers/Priority 列已无读取方，随 T254 删列。 | `scripts/core/Content/{AffixContract,WeaponContract,ProjectileContract}.cs`、`scripts/data/Content/{ContentBinder,ProgressionContentTable}.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/combat/Affix/{AffixTriggerSystem.cs(删除),ProjectileExpireBuffer.cs(删除),AffixActionExecutor.cs}`、`scripts/combat/{CombatPipelinePlan,DamageResolutionSystem}.cs`、`scripts/host/CharacterSession.cs`、`tests/Content/AffixModelUnificationTests.cs`（删除）、`tests/Combat/{PierceBounceTests,CapabilityTestKit,ProjectileLifecycleTests,ProjectileMotionTests}.cs`、`tests/Content/Factory/CombatFactoryTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v189 | **弹射选敌目标池（T255）** | 用户要求「弹射优先找被弹射次数最少的敌人，并提前优化临近点查询（上万怪物）」。① 新增 unmanaged 组件 `TargetCombatStats`（`DamageHits`/`BounceHits`/`DistanceToPlayer`，每列唯一写入方），与 `IncomingDamage` 同属 `Capability.IncomingDamage` 能力行，装配期一次成型；`MapPropSpawnSystem` 的破坏物同步挂。② 新增 `TargetPool`：4m 均匀网格（XZ，`Dictionary<long,int>` + 并行数组 + 链表，稳态零分配），每固定步 O(n) 重建；查询只扫接触点覆盖格，与目标总数无关；`CandidatesExamined` 供测试观测。③ 弹射判据改为「`BounceHits` 最少 → 离开火者最近 → 槽位号小」，候选限制在接触点→武器射程内，跳过刚命中与尸体；改向仍只写请求、由 `ProjectileMotionSystem` 落地（J1）。④ `TargetPoolSystem` 进 Fire 模块（`UpdateBefore(HitDetectionSystem)`）并登记 `CombatPipelinePlan`；`DamageResolutionSystem` 写 `DamageHits`、`HitDetectionSystem` 写 `BounceHits`。**验证**：build 0 errors、test **649/649**（新增 `BounceTargetPoolTests` 8 例，含 1 万目标单查候选 <1000 的性能护栏）、守卫 errors=0。详见 §26.22。 | `scripts/combat/{TargetPool,TargetPoolSystem,HitDetectionSystem,DamageResolutionSystem,CombatPipelinePlan}.cs`、`scripts/combat/Components/TargetCombatStats.cs`、`scripts/combat/Factory/{CapabilityAssembler,CapabilitySets}.cs`、`scripts/spawn/rooms/MapPropSpawnSystem.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/{BounceTargetPoolTests,PierceBounceTests,HitGateTableTests,PierceExhaustionTests,CombatChainRig}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v188 | **删除不可达的旧 3D 地牢构建器集群（T249）** | 用户要求清理数据大清洗后残留的无用链路。侦察确认：`DungeonDebugScene`（1563 行）没有 `.tscn` 挂载、不是 `[GlobalClass]`、零 `new`，其整条 3D 白盒构建链只被彼此与它引用；主场景 `DungeonGame.tscn` 走 tile 管线（`MapTileSpawnSystem` → `TileBatchView` / `PropBatchView`）。① **删除 13 个 .cs**：`DungeonDebugScene`、`DungeonSceneBuilder`、`DungeonLayoutProvider`、`DungeonRoomView`、`DungeonTileView`、`DungeonTilePieces`、`DungeonCellSet`、`BoardGeometry`、`BoardFraming`、`DungeonGeometry`、`DungeonRoomSpecResource`、`DungeonDecorCatalog`、`DebugCameraSelfCheck`，连同 8 个 `.uid`。② **删除装饰目录链**：`config/decor_catalog.json`、`tools/decor_catalog/**`、`docs/artifacts/decor_catalog.md`（唯一消费者是被删的 `DungeonDecorCatalog`）。③ **收缩 `DungeonOptions`**：700+ 行 Resource 收敛为 `static class DungeonOptions { const TileSizeMetersDefault }`（主场景 / Horde 模拟仅用这一个常量；`DungeonRoomStyle` 是活的，保留）。④ 修正 `CharacterSession` / `DebugFreeCamera` / `DungeonMap2DDebugScene` / `GameViewOptions` 与 spawn 配置里的失效注释。**验证**：build 0 错 0 警、test 全绿、架构守卫 errors=0。**未做**：行为词条槽（T250）、测试用重复实现（T251）、写只读字段（T252）、配置/文档残留（T253）、`DisplayKey` 死列（T254）。 | `scripts/host/{DungeonDebugScene,DungeonSceneBuilder,DungeonLayoutProvider,DungeonRoomView,DungeonTileView,DungeonTilePieces,DungeonCellSet,BoardGeometry,BoardFraming,DungeonGeometry,DungeonRoomSpecResource,DungeonDecorCatalog,DungeonOptions}.cs`、`scripts/host/debug/DebugCameraSelfCheck.cs`（删除）、`scripts/host/CharacterSession.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/debug/{DebugFreeCamera,DungeonMap2DDebugScene}.cs`、`scripts/spawn/rooms/{DungeonConfig,DungeonMapConfig,GridContentPlanner,DungeonGenerationPreset}.cs`、`config/decor_catalog.json`（删除）、`tools/decor_catalog/**`（删除）、`docs/artifacts/decor_catalog.md`（删除）、`docs/modules/地编/README.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-06 | v187 | **死代码清理第一批（T248）** | 数据字段大清洗后残留的零引用链路第一批清除（来源：2026-12-06 五路侦察 + 全仓引用计数复核）。① **整文件删除**：`scripts/core/Pool/{ObjectPool,IPoolable}.cs`、`scripts/combat/ContentRegistry.cs`、`scripts/core/ecs/Delegates.cs`、`scripts/host/debug/DungeonMapRegenTimer.cs`、`scripts/core/VisualSlot.cs`、`tests/Content/FakeRandom.cs`、`tools/probes/training_room_shot.gd`，以及两个孤立 `.uid`。② **死符号**：`Rigid`、`EntityEquality`、`RoomCandidate`、`ContentIndex` 的整条技能注册表（`_skills`/`_skillBySlot`/`RegisterSkill`/`GetSkill`/`SkillSlotOf`/`SkillOf`/`SkillIdOf`/`SkillCount`）与 7 个无调用查找方法（`WeaponSlot`/`ProjectileSlot`/`EffectSlot`/`ArtPackSlot`/`AffixSlotOfHash`/`WeaponIdOf`/`ProjectileIdOf`）、`AffixContract.Id/DefHash`、`StatPackageIds.WithId`、`Capability.BitCount/HasAny`、`TeamId.AllowFriendlyFire/IsAllyOf`、`SkillSlot.ConfigurableCount/IsConfigurable`、`StatLayerId.BaseLayer/IsBase`、`ErrorCode.Unknown/EcsMisuse`、`SkillCastResult.OkNoCooldown`、`SkillLoadout.ClearCooldowns/WithSlotOverride`、`InputIntent.WasPressed/IsHeld`、ECS 诊断 API（`Archetype.EntityArray/ReplacePools/OnEntityAdded/OnEntityRemoved`、`TypeSet.Bits`、`Query.MatchedArchetypeCount/ForEachChunk`、`SystemPipeline.TryGetGroup`、`World.IsIterating/IsDisposed/ArchetypesSnapshot`、`ComponentTypeRegistry.TryGetByType/GetByType`、`IComponentPool.ComponentTypeData/FillIdentityRange`、`ComponentTypeInfo.Unregistered`）。③ **文档**：§3.2 删除 `IPoolable` 行、`ISpanAction` 落点改 `SpanIteration.cs`、`ApplySlot` 槽位改 `int`（原 `VisualSlot` 枚举已删）。**验证**：build 0 错 0 警（1 条既有 CS8602）、test **641/641**、架构守卫 errors=0。**未做**（后续任务）：旧 3D 地牢构建器（T249）、行为词条槽（T250）、测试用重复实现（T251）、写只读字段（T252）、配置/文档残留（T253）、`DisplayKey` 死列（T254）。 | `scripts/core/Pool/**`（删除）、`scripts/combat/ContentRegistry.cs`（删除）、`scripts/core/ecs/{Delegates,Entity,Archetype,TypeSet,Query,SystemPipeline,World,ComponentTypeRegistry,IComponentPool}.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/core/{VisualSlot.cs(删除),Capability,TeamId,SkillSlot,StatLayer,GameCoreException}.cs`、`scripts/core/{Content/ContentIndex,Content/AffixContract,Skills/SkillContracts,Skills/SkillLoadout,Actors/IReadOnlyStatView}.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/host/debug/DungeonMapRegenTimer.cs`（删除）、`scripts/spawn/rooms/IDungeonPlanner.cs`、`tests/Content/{FakeRandom.cs(删除),Data/ContentPlayLoopTests.cs}`、`tools/probes/training_room_shot.gd`（删除）、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v186 | **子弹投送参数（T244–T246）** | 子弹类武器新增「弹道数量 / 散射角度 / 散射颗数 / 穿透次数 / 弹射次数」五个参数。① 数据 `combat.xlsx/Weapons` schema 12→13；校验器只在 `Delivery=Projectile` 行要求五列并做列间约束。② 编辑器新增 `DELIVERY_MODULES` 注册表：武器页按投送方式追加专属参数段（子弹 = 「子弹参数」），新增投送方式只加注册表条目与 xlsx 列；`entity_selftest` 钉住枚举成员/真实列/出现次数。③ 运行期新增 `ProjectileDeliveryParams` 契约与 `BulletSpread` 纯数学：一次施放生成 N 颗、前 M 颗用独立 Spread 子流在扇面内偏转；`ProjectileMotion` 增加穿透/弹射配额与改向请求，`HitDetectionSystem` 命中后按「弹射 → 穿透 → 置死」推进，`ProjectileMotionSystem` 唯一消费改向请求并写速度（J1）。④ 新增 7 个用例（多发/扇面/不消费随机、穿透跨三目标、同目标去重、弹射选最近/改向消费）。**验证**：validator `OK: 1070`、编辑器 selftest 全 ok、build 0/0、test **639/639**、守卫 errors=0。详见 §26.21。 | `data/excel/combat.xlsx`、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx}.py`、`tools/preset_editor/{components,entity}.py`、`scripts/core/Content/WeaponContract.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/skill/{FireProjectileSkill,BulletSpread}.cs`、`scripts/combat/{HitDetectionSystem,ProjectileMotionSystem}.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`tests/Combat/{BulletDeliveryParamsTests,PierceBounceTests}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v185 | **武器属性叠加进持有者（T242）** | 武器自带的「人物属性」包真正生效：`WeaponContract` 新增 `StatPackageId`（`ContentBinder` 读 `Weapons.BasePackage`）；新增 `WeaponStatEntries.Append` 把该包每一行转成 `AffixEntry` 增量；`CharacterSession.BindStats`（出生武器）与 `ReapplyPlayerProgression`（换枪/卸下）把它追加到词条集合后再折叠。**语义**：最终 = 人物数值包 + 词条 + 武器属性包，全部叠加；卸下武器后其属性一起消失。新增用例 `WeaponStatEntriesTests`（1.0+0.2 / 6+4 叠加、空包 no-op）与真表绑定断言 `rifle_202.StatPackageId=rifle_202_stats`。**验证**：build 0/0、test **634/634**。 | `scripts/core/Content/WeaponContract.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/data/WeaponStatEntries.cs`（新建）、`scripts/host/CharacterSession.cs`、`scripts/data/CharacterContentSet.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`tests/Data/WeaponStatEntriesTests.cs`（新建）、`tests/Content/Data/{ContentBinderTests,CombatContentParityTests}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v184 | **武器拥有「人物属性」组件（T241）** | 用户指出化繁为简清单第 3 条做漏了：「武器包含……**人物包含的属性**」。① 数据：`combat.xlsx/Weapons` 末列新增 `BasePackage`（→ `characters.xlsx/StatPacks.PackId`）；`characters.xlsx/StatPacks` 新增 `rifle_202_stats`（Growth，16 项与人物固定面同序、默认 0）；生成器种子同步。② 编辑器：`entity._weapon_sections` 把 `BasePackage` 从武器段移出，新增「基础数值」段并用 `_expand_pack` 展开——与人物页同一套 16 项（护甲/暴击/伤害/生命/移速…）；`entity_selftest` 断言人物与武器的「基础数值」标签序列完全一致。③ 校验：`check_weapon_stat_packs` 闭合 `Weapons.BasePackage`，并把武器属性包纳入归属检查（一个武器一个包）。**验证**：validator `OK: 1187`、编辑器 selftest 全 ok。 | `data/excel/{combat,characters}.xlsx`、`tools/data_pipeline/{gen_combat_xlsx,gen_characters_xlsx,validate_content_xlsx}.py`、`tools/preset_editor/{entity.py,README.md}`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v183 | **相机包归属（T240）** | 补齐 T237 的同类问题：`Actors.CameraPack` 原先 `first_hero` 与 `test_dummy` 共用 `follow_std`，改勇者相机会连带改假人。① `characters.xlsx/CameraPacks` 新增 `follow_dummy`（同参数），`test_dummy` 改指它；生成器种子同步。② `validate_content_xlsx.py` 的归属检查泛化为 `check_component_ownership`，覆盖 `VisualPack`/`CameraPack`/`Weapons.ArtPack`/`Projectiles.ArtPack`/`Effects.ArtPack`（`vp_none` 白名单）。③ `CharacterContentSet` 内置镜像新增 `follow_dummy` 并让 dummy 使用；编辑器下拉过滤与 `entity_selftest` 覆盖相机包。**验证**：validator `OK: 1055`、编辑器 selftest 全 ok、build 0/0、test **632/632**。 | `data/excel/characters.xlsx`、`scripts/data/CharacterContentSet.cs`、`tools/data_pipeline/{gen_characters_xlsx,validate_content_xlsx}.py`、`tools/preset_editor/{entity.py,README.md}`、`docs/architecture/{PRESET_EDITOR,ARCHITECTURE}.md` |
| 2026-12-04 | v182 | **震屏手感重做：trauma 模型 + 噪声扰动 + 降频（T232）** | 用户反馈「太频繁、太单调」。旧模型每次命中开一段固定时长、16Hz 正弦位移，重叠取最大值 —— 连喷时每一发都把画面重置成同一个满幅开始、永不停止、分不出轻重。改为 **trauma 模型**：① 每次命中累积 trauma（`traumaPerHit × sqrt(伤害/基准)`，夹 0..1，暴击叠乘），每秒按 `traumaDecayPerSecond` 衰减；幅度 = `maxAmp × trauma^exponent`，乘 ±`amplitudeJitter` 后**再按上限硬夹**（抖动峰值否则会到 1.25×上限，破坏「绝对上限」契约）；方向由三层不成整数比的正弦噪声（1 : 2.13 : 4.31）叠加，每次触发重掷 6 个相位；同帧多段命中 40ms 节流去重。② 基频 16→8.5Hz；参数 8 项 → 10 项（删 `amplitudeMeters`/`durationSeconds`，增 `traumaPerHit`/`traumaDecayPerSecond`/`traumaExponent`/`amplitudeJitter`），JSON 与 `SystemPresetDefaults` 同步；预设编辑器「系统预设」页与 `system_selftest` 字段数 8→10。③ 单测重写：伤害→trauma、累加/衰减、trauma→幅度，以及「6 发/秒连开 2 秒峰值 < 0.75、停火 0.35 秒内归零」的收敛用例。**验证**：build 0/0、test 632/632、守卫 errors=0；headless 探针 shakeTriggers=11 shakePeak=0.108 shakeCap=0.150 ok=True；编辑器 selftest system=ok（10 项）。 | `scripts/core/Feedback/ScreenShakeStyles.cs`、`scripts/host/view/ScreenShakeState.cs`、`scripts/core/Feedback/SystemPresetConfig.cs`、`config/system_presets.json`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`tests/Feedback/ScreenShakeStyleTests.cs`、`tools/preset_editor/system.py`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v181 | **引擎数值两源叠加（T238）** | 用户裁定「数值使用两者叠加的」：① **词条跨来源不再去重**——`ProgressionRunState.CollectAffixIds` 原先用全局 `seen` 把同一 `affix_belief` 只保留一次（人物 + 装备 + 遗物三源只算一份），出生 `DamageMul=1.4`，装备面板一触发重算就掉回 `1.2`；改为**只在同一来源内去重、跨来源全部保留**。武器行 `Affixes` 也不再与人物词条集合去重。② **HpMax 回写真实生命**——新增 `HealthMaxSync.Apply`：`StatSnapshotTable.Rebuild` 算出 `view.Get(HpMax) × StatScale.HpMul` 后写回 `Health.Max`，当前值按上限增量平移并 clamp；此前词条给的 HpMax 只进 HUD、真实血量不变。③ **移速唯一口径**——新增 `MoveSpeedComposition.Compose(基础, StatScale.SpeedMul, MoveSpeedMul)`，走路（`MoveAimSystem`）/冲刺（`DashSkill`）/HUD 三处共用；冲刺与 HUD 不再漏乘两个倍率。④ **`GetLayerValue(Growth)` 返回真实差量**——`PackageView` 增加 `_growthValues`，删除未使用的 `foldDeltas` 形参。**验证**：新增 9 例（词条三源叠加、移速合成、生命上限回写、成长层原始值），build 0/0、test **630/630**、守卫 errors=0。 | `scripts/host/ProgressionRunState.cs`、`scripts/host/CharacterSession.cs`、`scripts/actor/MoveSpeedComposition.cs`（新建）、`scripts/actor/MoveAimSystem.cs`、`scripts/skill/DashSkill.cs`、`scripts/data/StatPackageRepository.cs`、`scripts/core/ecs/components/HealthMaxSync.cs`（新建）、`tests/Host/ProgressionRunStateTests.cs`、`tests/Actor/MoveSpeedCompositionTests.cs`（新建）、`tests/Actor/HealthMaxSyncTests.cs`（新建）、`tests/Characters/StatPackageLayerTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v180 | **一个外观包只能属于一个实体（T237）** | 「同源 = 同一数据结构」的边界收口：组件可以复用，**数据不能共享**。① `validate_content_xlsx.py` 新增 `check_artpack_ownership`：`Actors.VisualPack` / `Weapons.ArtPack` / `Projectiles.ArtPack` / `Effects.ArtPack` 中同一 `ArtPacks.Id` 被第二个实体引用即报错（`vp_none` 是显式「永远不要模型」哨兵，白名单放行）；validator **1044 项**通过。② 编辑器 `entity._appearance_owners` 统计归属，外键下拉隐藏已被其他实体占用的外观包；`entity_selftest` 新增「下拉不得包含他人占用的外观包」断言。③ 要复用外观请复制一行 `ArtPacks` 再改引用——这样改 A 不会影响 B。**验证**：validator `OK: 1044`、`python3 tools/preset_editor/server.py --selftest` 全 ok（`entity=ok`）。 | `tools/data_pipeline/validate_content_xlsx.py`、`tools/preset_editor/entity.py`、`tools/preset_editor/README.md`、`docs/architecture/PRESET_EDITOR.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v179 | **预设编辑器组件化：同一组件一份定义、一套界面（T236）** | 用户纠正「同源」语义：不是「改一处影响多处」，而是**同一数据结构（组件）复用、数据各自持有**。① 新增 `tools/preset_editor/components.py`：`COMPONENTS` 是字段结构的唯一声明点（外观 = `combat/ArtPacks` 六列，相机 = `characters/CameraPacks` 四列），只声明列名与顺序，中文标签/控件类型仍由 xlsx 表头提供。② 人物/怪物/武器/子弹页统一走 `entity._component_section`，四族的外观字段名/顺序/标签/编辑器类型完全一致。③ 删除 `sharedBy` 共享行徽章、`_register` 归属索引与「改动同时生效」提示；`entity_selftest` 改为两条断言：四族 appearance 字段签名一致、同一外观数据行不得被两个实体共享。**验证**：`python3 tools/preset_editor/server.py --selftest` 全 ok（末行 `entity=ok`，exit 0）；C#/数据未改，沿用合并态 build/test/守卫。 | `tools/preset_editor/components.py`（新建）、`tools/preset_editor/entity.py`、`tools/preset_editor/static/app.js`、`tools/preset_editor/static/style.css`、`tools/preset_editor/README.md`、`docs/architecture/PRESET_EDITOR.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v178 | **预设编辑器新增「系统预设」页（T230）** | 新增常规页签「系统预设」，编辑 `config/system_presets.json`（屏幕震动 8 项）：① 新增 `system.py`——字段清单与合法区间唯一声明（与 `Game.Core.Feedback.SystemPresetConfig` 同口径），只接受有限数字，`referenceDamage` / `critScale` / `durationSeconds` / `frequencyHz` 必须 > 0、其余 ≥ 0 且 `maxScale >= minScale`，白名单外路径拒绝，`schemaVersion` 不可改；沿用场景页的「备份原字节 → 校验 → 写 → 失败还原」原子保存。② 接线：`categories.py` 追加 `json:system_presets`；`server.py` 新增 `systemEdits`（顺序 场景→地块→系统预设→xlsx）与 `system_selftest`；`app.js` 使用独立 `systemDirty`，**不落进 `sceneEdits`**；`model.py` 页签数 7→8。**验证**：编辑器 selftest 全 ok（末行 `system=ok`）；真实 HTTP 保存往返 0.061→0.05 成功；`node --check` 通过；build 0/0、test 621/621、守卫 errors=0。 | `tools/preset_editor/system.py`、`tools/preset_editor/categories.py`、`tools/preset_editor/server.py`、`tools/preset_editor/model.py`、`tools/preset_editor/static/app.js`、`tools/preset_editor/README.md`、`docs/architecture/PRESET_EDITOR.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v177 | **系统预设：震屏参数数据化 + 默认震感下调（T229）** | `config/system_presets.json` 成为屏幕震动参数真源（软失败 + 逐字段回退 + 警告）；`CharacterSession` 构造时在 `BuildScreenShakeTuning` 之前覆盖 `GameViewOptions`；优先级 系统预设 > `.tres` > 代码默认；默认幅度 0.12→0.05m、上限 0.45→0.15m、时长 0.18→0.14s、频率 18→16Hz；单测覆盖解析/缺失/非法回退。**验证**：build 0/0、test 621/621、守卫 errors=0；探针基线 shakePeak=0.100（旧 0.240）；A/B amplitudeMeters 0.05→0.025 时 shakePeak 0.100→0.050（比值 2.00）；非法值 -1 回退默认不崩；文件 SHA 逐字节还原 | `config/system_presets.json`、`scripts/core/Feedback/SystemPresetConfig.cs`、`scripts/host/SystemPresetLoader.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`tests/Config/SystemPresetTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-04 | v176 | **武器技能包覆盖修复（T226）** | 现象：`first_hero` 装备 `rifle_202`（`rifle_kit`：Signature→1502 换弹 1.5s），按 R 却是人物包 `first_hero_kit` 的 1309 空大招、冷却 12s。根因两条：① `ResolveWeaponLoadoutId` 在玩家出生前回退读 `_assembly.Variant.StartingWeaponId` —— 该字段只在「构建期已注入 progression」时才有值，真实游戏里武器来自 `StartingEquipment`，它恒为空，于是武器技能包从不覆盖；② 玩家出生后没有任何地方重建技能包（`AttachRunState` 早于出生，`RebuildPlayerLoadout` 因 `_player.IsNone` 提前返回）。修复：回退改走唯一入口 `CharacterContentSet.WeaponOfActor`；解析抽成 `SkillLoadoutResolution.WeaponLoadoutIdOf`（无 Godot，3 条回归用例）；`ResolvePlayer` 在 `BindStats` 后调用 `RebuildPlayerLoadout()`。test **614/614**、守卫 errors=0 | `scripts/host/CharacterSession.cs`、`scripts/skill/SkillLoadoutResolution.cs`、`tests/Characters/SkillLoadoutResolutionTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v175 | **幸运一击表现：闪屏 + 幸运飘字（T224）** | 把 `DamageApplied.IsLucky` 接到表现层：① **幸运飘字**——`DamageNumberStyle` 新增 `IsLucky`，`DamageNumberTuning` 新增 `LuckyScaleMultiplier/LuckyColorRgba`，`Resolve` 改为「档位 → 暴击叠乘 → 幸运叠乘」，颜色优先级 **幸运 > 暴击红 > 类型色**，幸运不新增图标；倍率 NaN/0/负数只是不加成，绝不把字号乘成不可见。② **全屏闪屏**——新增 `Game.Host.ScreenFlashLayer`（`CanvasLayer`，层号 11，高于 HUD 低于调试面板；`MouseFilter=Ignore`），玩家幸运一击时铺满屏淡金 `ColorRect` 并按 `ScreenFlashDurationSeconds` 线性淡出；同帧多次触发只保留一个峰值，`PeakAlpha` 记录历史最大值供探针读回。③ **接线**——`CharacterSession` 把既有 `OnDamageForScreenShake` 扩为 `OnPlayerDamageFeedback`，**复用同一条 `DamageApplied` 订阅**分发震屏与闪屏（不新开第二条订阅）；`BuildPresentation` 在 HUD 早退之前无条件创建闪屏。④ **探针/测试**——`--damage-number-probe` 第 0 帧发布一条真实幸运伤害事件，读回 `luckyStyle/luckyFloaters/luckyFlashes/flashPeak`；`DamageNumberStyleTests` 由 7 例扩到 11 例（幸运放大/配色、暴击+幸运叠乘、`IsLucky` 透传、非法倍率降级）。**验证**：build 0/0、test **611/611**、守卫 errors=0；headless `--damage-number-probe`：`luckyStyle=True luckyFloaters=1 luckyFlashes=1 flashPeak=0.350 shakeTriggers=11 shakePeak=0.240 shakeCap=0.450 ok=True`。 | `scripts/core/Feedback/DamageNumberStyle.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/view/DamageNumberLayer.cs`、`scripts/host/view/ScreenFlashLayer.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Feedback/DamageNumberStyleTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v174 | **通用震屏（T223）** | 玩家造成的伤害触发通用震屏（敌人打玩家不震）：幅度 = `sqrt(伤害/参考伤害)` 夹档位 → 暴击叠乘 → 再按 `MaxAmplitudeMeters` 绝对封顶（后期上亿伤害也不会震飞屏幕），多次命中取最大值不累加、每次触发刷新时长，相位用黄金角常量（不新增随机源）。规则在零 Godot 的 `Game.Core.Feedback.ScreenShakeStyles`，运行期状态 `Game.Host.ScreenShakeState`，相机偏移 `TopDownCameraRig.SetShakeOffset` 纯平移不进弹簧；参数全部走 `GameViewOptions` 新增「屏幕震动」组（8 项，`.tres` 可覆盖）。探针 `[DamageNumberProbe]` 增 `shakeTriggers/shakePeak/shakeCap` 并纳入 ok 判据。**验证**：build 0/0、test **607/607**、守卫 errors=0；探针 `shakeTriggers=10 shakePeak=0.107 cap=0.450`。 | `scripts/core/Feedback/ScreenShakeStyles.cs`、`scripts/host/view/{ScreenShakeState,TopDownCameraRig}.cs`、`scripts/host/{GameViewOptions,CharacterSession}.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Feedback/ScreenShakeStyleTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v173 | **幸运一击（T222）** | `DamageApplied` 载荷新增 `bool IsLucky`（默认 false），`HostEventSink.RaiseDamageApplied` 同步多一个 `isLucky` 参数；新增零 Godot `LuckyStrikeRules`：`ChanceOf(luck) = clamp(luck × 0.01, 0, 1)`（Luck 百分数）、`TryRoll(luck, luckMultiplier, random, out damageMultiplier)`（`StatId.LuckMul` 基底 1.0，≤1 按 1）；开火/挥击时与暴击共用随机源掷一次并直接乘进伤害快照，幸运标志随 `DamageProfile.Lucky → HitRecord.Lucky → DamageApplied.IsLucky` 传播，命中结算不重掷；与暴击独立可叠加。**验证**：build 0/0、test 599→600 全绿、守卫 errors=0。 | `scripts/combat/LuckyStrikeRules.cs`、`scripts/core/Events/CoreEvents.cs`、`scripts/actor/HostEventSink.cs`、`scripts/host/AppEvents.cs`、`scripts/host/CharacterSession.cs`、`scripts/combat/{DamageResolutionSystem,MeleeArcSystem,HitDetectionSystem,CombatComponents,Components/DamageComponents,Factory/ContentSpawner}.cs`、`scripts/skill/FireProjectileSkill.cs`、`tests/Combat/{LuckyStrikeTests,CombatChainRig}.cs` |
| 2026-12-03 | v172 | **实体页外观字段统一（T220）** | ① **统一展开**：新增 `entity._art_pack_fields`，人物/怪物（`Actors.VisualPack`）、武器（`Weapons.ArtPack`）、子弹（`Projectiles.ArtPack`）的实体页都把目标 `ArtPacks` 行展开为 `外观 · 模型路径/缩放/动画片段映射/击中特效/销毁·死亡特效/备注`，不再只给一个外键；`_character_appearance` 复用它，`_weapon_sections` / `_projectile_sections` 各追加「外观」分区。② **漂移门禁**：`Field` 增加 `columnName`；`entity_selftest` 断言「引用非空外观包就必须出现 `外观 · ` 字段」。③ **徽章可读化**：共享行徽章从「被 N 个实体引用」改为具名「同源：初代勇者、训练假人」，tooltip 说明改动会同时生效。**验证**：编辑器 selftest 全 ok、validator `OK: 1031`；C#/数据未改，沿用合并态 build 0/0、test 593/593、守卫 errors=0。 | `tools/preset_editor/entity.py`、`tools/preset_editor/static/app.js`、`tools/preset_editor/README.md`、`docs/architecture/PRESET_EDITOR.md`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v171 | **外观选择与表现修复（T218/T219）** | ① **编辑器素材下拉**：`combat/ArtPacks.ModelPath` 命中原生 `asset` 控件（`schema_rules.ASSET_COLUMNS`），候选是磁盘上的 `assets/models/*.glb` 而不是列里已有值；下拉项与当前值由浏览器端 three.js 0.160.0 实时渲染缩略图（`static/thumbs.js`，离线 vendored 在 `static/vendor/`，不联网），模型文件经新增 `GET /assets/...` 由同一 Windows 服务回传（仅 `assets/` 内、仅 `.glb/.gltf/.bin/.png`，越界/其它后缀 404）。② **三角占位**：`ActorBodyShape` 新增 `None`——`ApplyTo` 在无模型且形状为 `None` 时不建白模，`BuildPrimitive` 双重防御，特效 `RegisterEffectStyles` 传 `None`，于是 `vp_none` 的命中特效真正隐形；角色/敌人/子弹/武器仍默认 `Arrow` 回退。③ **假人动画**：`vp_dummy` 的 `AnimClips` 补齐为与 `lit_test_hero` 相同映射（`idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death`），`CharacterContentSet` 运行期兜底同步；测试期望值同步。**验证**：validator `OK: 1031`、build 0/0、test **593/593**、守卫 errors=0（仅 50 条既有 GS005 warning）。 | `scripts/host/{GameViewOptions.cs,CharacterSession.cs,view/ActorViewDirector.cs}`、`scripts/data/CharacterContentSet.cs`、`data/excel/combat.xlsx`、`tools/data_pipeline/gen_combat_xlsx.py`、`tools/preset_editor/{schema_rules.py,entity.py,server.py,README.md}`、`tools/preset_editor/static/{app.js,index.html,style.css,thumbs.js,vendor/**}`、`tests/Content/Data/VisualPackModelWiringTests.cs`、`docs/architecture/{ARCHITECTURE.md,PRESET_EDITOR.md}`、`AGENTS.md` |
| 2026-12-03 | v173 | **动作归技能、词条只收可设数值（T221）** | 用户裁定「换弹/射击/冲刺/切枪是技能动作，不是词条；词条只收能设数值的东西」。① **数据**：`characters.xlsx/Skills` 由 5 列变 6 列（`Id/DisplayKey/Action/Affixes/Vfx/Note`，schema 12→13）；`progression.xlsx/Affixes` 删除 `affix_skill_dash/weapon_attack/swap_weapon/reload`，新增 `affix_magazine_plus`（`ModifyStat`/`MagazineSizeAdd`/`+10`）。② **契约**：新增 `SkillAction`（`None/WeaponAttack/Dash/SwapWeapon/Reload`）；`AffixAction` 收缩回 `SpawnProjectile/Heal/Knockback/ModifyStat`。③ **运行期**：`AffixSkill` 改为「执行技能动作 → 执行施放词条 → 播视觉」，动作失败即整体失败；新增 `ReloadSkill`（`AffixActionExecutor.Reload` 删除）；`ContentSkillFactory.CreateAction` 是 `SkillAction → ISkill` 的唯一分发表。④ **数值**：新增 `StatId.MagazineSizeAdd = 1070`（数值包固定面 15→16 项）；新增 `WeaponMagazine.Capacity(武器行 MagazineSize, 词条加成)`，**删除 `WeaponState.AmmoMax`** —— 开火门控与换弹都现算，换枪/装弹匣词条立刻生效。validator **1040**、build 0/0、test **594/594**、守卫 errors=0、编辑器 selftest 全 ok | `data/excel/{characters,progression}.xlsx`、`scripts/core/Content/{SkillContract,AffixContract}.cs`、`scripts/core/StatId.cs`、`scripts/combat/{CombatComponents,WeaponMagazine}.cs`、`scripts/combat/Affix/AffixActionExecutor.cs`、`scripts/skill/{AffixSkill,ReloadSkill,WeaponTriggerSystem}.cs`、`scripts/host/composition/{ContentSkillFactory,ISkillFactory}.cs`、`scripts/host/CharacterSession.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/data/{CharacterContentSet,GeneratedContentSet}.cs`、`tools/data_pipeline/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-03 | v170 | **技能 = 词条 + 视觉；人物/武器可挂载（T208）** | ① **数据**：`characters.xlsx` 新增 `Skills` 表（`Id/DisplayKey/Affixes/Vfx/Note`，11 行），schema 11→12；`SkillLoads` 收缩为 5 列（删 `Kind/WeaponId`）并新增 `rifle_kit`；`combat.xlsx/Weapons` 新增 `SkillLoadout`/`MagazineSize`（rifle_202=rifle_kit/30），schema 11→12；`progression.xlsx/Affixes` 新增 4 条技能动作词条（Trigger=OnCast）。② **契约**：新增 `SkillContract` 与 `ContentIndex` skills 注册；`WeaponContract` 增 `SkillLoadoutId/MagazineSize`；`AffixAction` 增 `Reload/WeaponAttack/Dash/SwapWeapon`，`AffixTrigger.OnCast`，`AffixOwnerKind.Skill`。③ **运行期**：`AffixSkill` 成为唯一技能实现；工厂不再按 `Kind` 分发，`NullSkill/NullSkillFactory` 删除；`Reload` 补满弹匣；`MagazineSize` 决定装配初值；`BuildRuntimeLoadout` 让**武器技能包按槽覆盖人物技能包**，`TryEquip/Unequip` 后重建（冷却表重置为已知代价）。④ **工具/测试**：生成器/校验器（Skills 外键、技能动作白名单、MagazineSize 非死列）、编辑器（Skills 页签 + 新外键 + 枚举中文）、`CombatChainRig` 夹具补 `ContractSlotOf`、新增 `AffixActionReloadTests`、删除 `SkillPlaceholderLoggingTests`。**验证**：validator `OK: 1029`、build 0/0、test **593/593**、守卫 errors=0、编辑器 selftest 全 ok。 | `data/excel/{characters,combat,progression}.xlsx`、`scripts/core/Content/**`、`scripts/data/**`、`scripts/skill/AffixSkill.cs`、`scripts/host/composition/**`、`scripts/host/CharacterSession.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/combat/Affix/AffixActionExecutor.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md`、`AGENTS.md` |
| 2026-12-03 | v169 | **旧组件/旧状态清除（T212 收尾）** | 删除 `MuzzleLaunch` 组件/能力位、`WeaponStats` DTO（武器存在性改为最小契约槽位查询）、弹药/蓄力/相位余量、`PierceLeft/PierceSpent`、`HitStop/Shake` 反馈链、`Mana` 组件、`TintHex` 读口；`ActorKind` 删 Boss/Summon/Destructible，`ControlScheme.None`、`Capability.Forgeable` 下线；测试/图鉴/README 同步。**验证**：validator `OK: 934`、build 0/0、test **592/592**、守卫 errors=0。 | `scripts/actor/**`、`scripts/combat/**`、`scripts/host/**`、`scripts/core/{Capability,ActorKind}.cs`、`tests/**`、`tools/data_pipeline/**`、`config/preset_display.json`、`docs/architecture/**` |
| 2026-12-03 | v168 | **死系统收尾：顿帧震屏 / 法力链 / 孤儿文件 / 两条数值接线（T214）** | ① **顿帧/震屏删除**：`DamageProfile`/`HitRecord`/`DamageApplied` 去掉 `HitStopMs`/`ShakeIntensity`，`ArtPackContract.TryResolveHitVisual` 单 out；删 `CombatFeedbackState`（含测试）与 `TopDownCameraRig.SetShakeOffset`；`CharacterSession` 的冻结插值与相机 shake 消费删除，视图插值无条件推进；灰盒探针去掉 `hitStopSeen/shakeSeen`。结论依据：数据列 T211 已删，解析端恒返回 0，整条链只剩 0 在流动。**保留**闪白与击退。② **法力链删除**：`Mana` 组件、`ManaRegenSystem.cs`、`SpawnInit.Mana` 与 `Affiliation` 组件集注册、`ActorAssemblySystem` 初始化、HUD `ManaColor/StaminaColor` 及 `.tres` 覆盖。③ **孤儿删除**：`scripts/combat/CastRequest.cs`、`scripts/core/CoreText.cs`（整类零引用）、`DamageTypeExtensions.IsElemental`。④ **数值接线**：`IMoveStatReader.MoveSpeedMul` 接入 `MoveAimSystem`（在 `StatScale.SpeedMul` 之后相乘）；`StatId.Damage` 作为平坦攻击力加到武器 `BaseDamage` 再乘倍率，三处入口（`FireProjectileSkill` / `MeleeArcSystem` / `ContentSpawner` 派生子弹）一致。**验证**：build 0/0、test **606/606**、守卫 errors=0（删除 `CombatFeedbackStateTests` 6 例）。 | `scripts/core/Events/CoreEvents.cs`、`scripts/core/Content/ArtPackContract.cs`、`scripts/core/DamageType.cs`、`scripts/core/CoreText.cs`（删除）、`scripts/core/Feedback/CombatFeedbackState.cs`（删除）、`scripts/combat/{CombatComponents,MeleeArcSystem,HitDetectionSystem,DamageResolutionSystem}.cs`、`scripts/combat/Components/DamageComponents.cs`、`scripts/combat/Factory/{ContentSpawner,CapabilityAssembler,CapabilitySets}.cs`、`scripts/combat/CastRequest.cs`（删除）、`scripts/actor/{ActorComponents,ActorAssemblySystem,ActorStatReading,MoveAimSystem,ManaRegenSystem}.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`scripts/host/{CharacterSession,AppEvents,debug/TrainingRoomScene,debug/HordeSim2DScene,view/CombatFeedbackDirector,view/TopDownCameraRig}.cs`、`scripts/actor/HostEventSink.cs`、`scripts/ui/CharacterHudSkin.cs`、`scenes/ui/character_hud_skin.tres`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v167 | **本轮字段清洗续篇：武器相位复位 / 击退单链 / 删除死字段（T213）** | ① **相位**：`WeaponTriggerSystem` 每帧先把 `WeaponState.Phase == Active` 归 `Idle` 并清 `MeleeHitDone`——`Active` 语义是「本帧刚出手」，旧实现只在部分路径复位，单发武器打一发后永久停在 `Active` 再也进不了 `Ready`。② **击退**：`HitRecord` 新增 `Knockback`（攻方填：近战读 `StatId.KnockbackPower`，派生子弹沿用武器行击退）；`DamageResolutionSystem` 统一用 `KnockbackFormula.Impulse` 算出 `IncomingDamage.LastKnockbackImpulse`（受 `KnockbackResistance` 与最终伤害影响），受击方只读这一个值，不再各自换算。③ **死字段**：删除 `VisualPackSpec.TintHex`（染色请求已由 T211 从数据侧移除）、`ArtPackContract.ModelPath/Scale/AnimClips`（`ArtPacks` 表已是唯一来源）、`ProjectileMotion.PierceLeft/PierceSpent`（穿透配额改由命中计数在 `HitDetectionSystem` 内闭环）。**验证**：build 0/0、test **612/612**、守卫 errors=0（warnings 249→50 为 baseline 口径）。 | `scripts/combat/{Components/LaunchComponents,CombatComponents,DamageResolutionSystem,HitDetectionSystem,IncomingDamageSystem,MeleeArcSystem}.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`scripts/skill/WeaponTriggerSystem.cs`、`scripts/core/Content/ArtPackContract.cs`、`scripts/data/{CombatVisualPacks,Content/ContentBinder}.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/{FireSkillReadsContractTests,PlayerArmedFireChainTests}.cs`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v166 | **本轮字段清洗收尾：名字/攻速倍率/稀有度/武器词条接线（T212）** | ① **数据**：`Weapons` 补 `DisplayKey`（名字，`item.rifle_202`）与 `FireRateMul`（攻速倍率，1.0 = 原速），15 列；`Projectiles` 补 `DisplayKey`（`proj.bullet_102`），6 列；combat schema 10→11。② **运行期**：`WeaponContract`/`ProjectileContract` 增加对应字段；`WeaponTriggerSystem` 有效间隔 = `FireInterval / FireRateMul`；`CharacterSession.CurrentWeaponSummary` 显示名字 + `[Rarity]`；`ReapplyPlayerProgression` 把当前武器 `Affixes` 折进玩家属性表（`PendingContractSlot` 优先、去重保序）；`CharacterSelectCatalog/Panel` 显示武器名与稀有度。③ **工具链**：`preset_display.json` 删除 44 个已删 StatId 与 `AffixAction.SpawnActor`；编辑器删除 `ManaCost/EquipmentPackage/InputPack` 死引用与 `Hp` 自检；图鉴删除已删字段读取；删除 `add_resist_stats.py`；README 同步。**验证**：validator `OK: 934` exit 0、build 0/0、test **613/613**、守卫 errors=0。 | `data/excel/combat.xlsx`、`scripts/core/Content/{WeaponContract,ProjectileContract}.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/data/GeneratedContentSet.cs`、`scripts/skill/WeaponTriggerSystem.cs`、`scripts/host/CharacterSession.cs`、`scripts/data/CharacterSelectCatalog.cs`、`scripts/host/debug/CharacterSelectPanel.cs`、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx,gen_codex}.py`、`tools/preset_editor/{display,entity}.py`、`config/preset_display.json`、`tools/**/README.md`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v165 | **人物数值面收口：StatId 58→15（T210）** | 用户裁定「严格按清单删」「清单外但在运行期被读取的直接删功能」。① **枚举**：`StatId` 由 58 项收缩为 15 项 —— `HpMax / Armor / ArmorK / Damage / DamageMul / DamageBonusMul / MoveSpeed / MoveSpeedMul / Luck / LuckMul / CritChance / CritMultiplier / KnockbackResist / KnockbackPower / HurtInvulnTime`；**清单外直接删功能**，不保留「置 0 的死列」——法力（`Mana/ManaMax/ManaRegenPerSec` 与法力回复/`NoMana` 门控）、耐力、力量/敏捷、`ArmorFlat`、`Weapon*`/`Projectile*`、AI 参数（`Ai*`/`AimRange`/`PreferredRange`/`SeparationRadius`）、移动手感（`MoveAccelTime`/`TurnResponseTime`）、冲刺参数（`DashDuration`/`DashSpeedMul`）、`CorpseDelay`/`HitFlashDuration`、三抗（`ResistKinetic/Energy/Fire`）全部下线。② **数据**：`SkillLoads.ManaCost` 删除，技能行只剩 `(slot, skillId, cooldown)`。③ **常量冻结值**：`CorpseDelay` 由 `DamageResolutionSystem.FrozenCorpseDelay = 1.5f` 承担；冲刺时长/倍率与受击闪白同理按各系统常量收口，不再可配。④ **伤害链**：默认修正只剩 `CritSnapshotModifier(100) → ArmorModifier(300)`，`ResistanceModifier` 删除，伤害类型不再带来减免。⑤ **测试**：`StatIdAppendZoneTests` 清单改 15 项并新增 `KnockbackPower`（含 `DeletedMembers_AreNotResurrected` 逐个反查）；新增 `StatPackContractTests` 三类可失败断言（每个数值包恰好 15 行且 StatId 全在清单内 / 法力成员在 `ISkill`/`SkillContext`/`StatId` 中都不再存在 / 三抗不参与伤害且默认链无抗性修正）；人物 parity 的逐值比对、`ManaCost` 断言、伤害管线护甲期望值（5000→4000）、1.5s 冻结常量、冲刺用例全部改到新契约。**如实说明**：本会话只落 `tests/**` 与文档，生产侧删改（`StatId`/`DamageModifiers`/`DamageResolutionSystem` 已就位，`DashSkill`/`SkillContracts`/`CharacterContentSet` 由并行任务落地）完成后方可复跑 build/test。 | `tests/Content/{StatIdAppendZoneTests,StatPackContractTests}.cs`、`tests/Characters/{HeroAssemblyTests,CharacterXlsxBinder,CharacterXlsxParityTests,DashSkillTests,DashLoadoutRegressionTests}.cs`、`tests/Combat/DamagePipelineTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v164 | **美术接入闭环：怪物/特效样式、染色、命中特效单源（T207）** | ① **怪物/精英**：`RegisterEnemyPlaceholderStyles` 改为按自身 `ArtPacks` 注册（模型/缩放/染色/动画），无 `ModelPath` 才回落箭头。② **特效**：`ContentSpawner.TrySpawnEffect` 写 `VisualSlotIds.EffectBase + effectSlot`；`CharacterSession` 新增 `RegisterEffectStyles`，`Effects.ArtPack` 终于生效。③ **染色**：`VisualPackSpec` 新增 `TintHex`，武器/子弹/怪物白模统一染色（glb 材质暂不染色，列备注已写明）。④ **命中特效单源**：`ActorFxDirector` 删除 `DamageApplied` 受击播放与 `HitVisuals`，只保留死亡特效；命中特效唯一播放点是攻方 `ImpactEventSystem`。⑤ **武器**：空模型不再跳过注册，回落箭头。**验证**：build 0/0、test **659/659**、守卫 errors=0。 | `scripts/data/CombatVisualPacks.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/host/CharacterSession.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/host/view/ActorFxDirector.cs`、`tools/data_pipeline/gen_combat_xlsx.py`、`tests/Combat/ArtPackFxTests.cs`、`tests/Content/Factory/AppearanceCoverageTests.cs`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v163 | **伤害结算正确性：按步游标 + 派生子弹统一入口（T206）** | ① **重复结算修复**：`DamageResolutionSystem` 增加 `_hitCursor`，按固定步消费 `HitBuffer`；掉帧一个渲染帧跑 2~4 个固定步时，同一批 `HitRecord` 只扣一次血（清空权仍唯一归 `ImpactEventSystem`）。② **派生子弹统一**：`ContentSpawner` 新增可选 `IActorStatReader`/`IRandomProvider`，伤害 = 武器基础值 × `damageScale` × `StatScale.DamageMul` × 角色 `StatId.DamageMul`，暴击按 `CritChance/CritMultiplier` 掷骰并快照进 `DamageProfile`；`CharacterSession` 注入 `_statReader`/`combatRandom`。③ **回归**：新增 `NonLethalHit_AcrossTwoFixedSteps_AppliesOnce`（100 血 + 10 伤害，两步后必须仍是 90）。**验证**：build 0/0、test **659/659**、守卫 errors=0。 | `scripts/combat/DamageResolutionSystem.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/DamagePipelineTests.cs`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v162 | **死代码清除：下线已删概念的残留路径（T205）** | ① **删除文件**：`EcsObjectFactory.cs` / `IObjectFactory.cs`（旧铸造路径，仅测试使用）；7 个一次性数据脚本（`add_affix_sheets` / `add_missing_l10n` / `fill_core_roster` / `fix_tag_bitmasks` / `migrate_tag_tiers` / `migrate_tags_multiaxis` / `migrate_variant_progression`）。② **下线成员**：`ICommandSink.SpawnProjectile`（只打日志的死路径）、`WeaponState.TeamLayer`、`CastRequest.RecipeTagIndex`、`RefDomain.Weapons`、`AffixAction.SpawnActor`。③ **fail-loud**：`WeaponFireRules` 的 `default` 从静默 `Idle` 改为抛 `ArgumentOutOfRangeException`。④ **命名**：`ObjectArchetype.cs` → `ContentRef.cs`（内容与文件名一致）。⑤ **工具**：`gen_l10n_xlsx.py` 删除 `tag.*` 与已删枚举条目，README 同步。**验证**：build 0/0、test **658/658**、守卫 errors=0。 | `scripts/combat/Factory/{EcsObjectFactory,IObjectFactory}.cs`（删除）、`scripts/core/Skills/ICommandSink.cs`、`scripts/host/{CharacterSession,control/HostSkillContext}.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/{CastRequest,CombatComponents,WeaponFireRules}.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/core/Content/{AffixContract,ContentRef}.cs`、`tools/data_pipeline/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`AGENTS.md` |
| 2026-12-03 | v161 | **角色域收口：删 InputPacks 与 Actors 死列（T209）** | ① **数据**：`characters.xlsx` 删除 `InputPacks` 整表（schema 9→10）、`Actors.EquipmentPackage/VisualSlot/InputPack`、`SkillLoads.ProjectileId`、`CameraPacks.Height/FovDegrees`。② **运行期**：删除 `CharacterInputPack` 与输入包仓库；`CharacterSkillSpec.ProjectileId` 下线，子弹外观唯一来源改为 `WeaponContract.Projectile`；`ActorDefinition.VisualSlot`、`CharacterCameraPack.HeightMeters/FovDegrees` 删除。③ **工具**：校验器/生成器/预设编辑器同步。**验证**：validator `OK: 2015` exit 0、build 0/0、test **658/658**、守卫 errors=0。 | `data/excel/characters.xlsx`、`scripts/data/{CharacterContentSet,CharacterAssemblySpec,GeneratedContentSet}.cs`、`scripts/core/Actors/IReadOnlyStatView.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/composition/{ContentSkillFactory,ContentSkillSet,ISkillFactory}.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md`、`AGENTS.md` |
| 2026-12-03 | v160 | **成长域收口：删 Tags、Options 改枚举、词条增伤显式化（T204）** | ① **数据**：`combat.xlsx/Tags` 整表删除（66 行）；`progression.xlsx/Affixes` 删 `DisplayKey`、`Tags` → `AmplifiesDamage`（bool）；`Options` 删 `DisplayKey`，`Type`/`Rarity` 改 `enum:OptionType`/`enum:Rarity`，数据值 `tag.option_*`/`tag.*` → `Relic/LevelUp/Equipment`、`Common/...`。② **运行期**：删除 `ContentRules`/`TagFamily`/`TagTier`/`TagGroup`/`TagCategory`；`ContentBinder` 去掉 Tags 参数与 `Rules`；`AffixContent.Tags` → `AmplifiesDamage`；`Options` 三字典改枚举分派；`EquipmentPanel` 稀有度改枚举展示。③ **工具**：校验器删 Tags 校验/标签台账，新增 `OptionType`/`Rarity` 枚举；预设编辑器删 Tags 页签、Type/Rarity 候选改枚举；显示配置同步。**验证**：validator `OK: 2032` exit 0、build 0/0、test **658/658**、守卫 errors=0。 | `data/excel/{combat,progression}.xlsx`、`scripts/core/Content/{ProgressionEnums,ContentRules,TagFamily}.cs`、`scripts/data/Content/{ContentBinder,CombatContentTable,ProgressionContentTable}.cs`、`scripts/host/ui/EquipmentPanel.cs`、`scripts/core/{StatId,Actors/AffixStatView}.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md`、`AGENTS.md` |
| 2026-12-03 | v159 | **战斗字段收口：武器行唯一数值真源 + 删死列（T203）** | ① **数据**：`Weapons` 删除 `DisplayKey/Aim/TeamLayer/InheritWeaponStats/ChainDepthLimit/ChainShrink`（26→20 列），`Projectiles` 只留 `Id/ArtPack/Motion/Lifetime/Note`（10→5 列），`Effects` 删 `DisplayKey`。② **枚举**：`WeaponAimKind` 整枚举删除（11 成员零实现）；`WeaponTrigger.Burst`（无串射状态机）与 `WeaponDelivery.Instant/Beam/Aura/SpawnActor/Throw`（无分支）下线，只剩 `Projectile/Melee`。③ **运行期**：`FireProjectileSkill` 的寿命/运动方式改读 `ProjectileContract.Lifetime/Motion`；`ContentSpawner` 派生子弹从 `SourceWeapon.WeaponState.ContractSlot` 读伤害/弹速/穿透/半径/击退/射程，接不上显式失败（不再生成 0 伤害子弹）；`EcsObjectFactory` 阵营只取请求值。④ **测试/工具**：10 个测试文件与预设编辑器/图鉴同步。**验证**：validator `OK: 2845` exit 0、build 0/0、test **671/671**、守卫 errors=0。详见 §6。 | `data/excel/combat.xlsx`、`scripts/core/Content/{WeaponContract,ProjectileContract,EffectContract}.cs`、`scripts/core/Content/WeaponAimKind.cs`（删除）、`scripts/data/Content/ContentBinder.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/{Factory/ContentSpawner,Factory/EcsObjectFactory,WeaponFireRules}.cs`、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx,gen_codex}.py`、`tools/preset_editor/display.py`、`config/preset_display.json`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md`、`AGENTS.md` |
| 2026-12-03 | v158 | **预设编辑器字段同步（T202）** | ① **显示配置**：`preset_display.json` 补 `OptionType`（TagFamily/TagGroup）、`ModifyStat`（AffixAction）、`Passive`（AffixTrigger）、`TagCategory`/`TagTier` 五个枚举族成员中文，补 `DamageMul`/`ArmorFlat` 等 12 个在用 `StatId` 中文；删除 T196 后失效的 `AffixOwnerKind`。② **漂移门禁**：`display.selftest` 遍历校验器 `ENUMS`，任何成员缺中文或 label 等于原 id 即判红；再断言 `preset_display.json` 不含已消失的枚举族；并对 `characters/StatPacks` 在用 `StatId` 逐个校验中文。③ **UI 清理**：删除 `entity.py` 中恒空的武器/子弹「词条」分区（`AffixLinks` 已删）。④ **文档**：README / PRESET_EDITOR 的 Sheet 数 16→15、移除 `Objects`/`characters.Weapons` 等已删表引用。**验证**：`server.py --selftest` 全 ok、build 0/0、test 675/675、守卫 errors=0。 | `config/preset_display.json`、`tools/preset_editor/{display,entity}.py`、`tools/preset_editor/README.md`、`docs/architecture/PRESET_EDITOR.md` |
| 2026-12-03 | v157 | **删除 Objects 与能力位推导（T197，承接 T148）** | ① **数据**：`Objects` 整表删除（schema 8→9）；`Weapons` 删 `ObjectId/ActorRef`、`ProjectileRef→Projectiles.Id`、加 `DisplayKey`；`Projectiles/Effects` 删 `ObjectId`、加 `DisplayKey/ArtPack`。② **运行期**：删除 `ObjectArchetype/ObjectCapability/CapabilityBinder/ObjectTagGrid/ContentWorld` 与 `ContentIndex` object 索引；契约删 `ObjectDefId/Actor`；造物改走显式 `Capability.Bullet/EffectBurst/Actor`；`ContentSpawner.TrySpawnEffect` 按 effectSlot、`TrySpawnActor` 删除。③ **校验器/工具**：Objects 校验全删，武器/子弹/特效外键与 DisplayKey/ArtPack 校验；Tags 的 Group/BitMask 登记历史豁免；图鉴/探针/预设编辑器同步。**验证**：validator 2883 项、build 0/0、test **675/675**、编辑器 selftest 全 ok、守卫 errors=0。详见 §26.20 | `data/excel/combat.xlsx`、`scripts/core/Content/**`、`scripts/data/Content/{ContentBinder,CombatContentTable}.cs`、`scripts/combat/**`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/CharacterSession.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-03 | v156 | **可选奖励合并为 Options + 删除 AffixLinks（T196）** | ① **数据**：`Relics`+`LevelUps`+`Equipments` → `Options`（8 列，schema 3→4）；`AffixLinks` 删除；Tags 新增 `OptionType` 轴与 3 个标签（combat schema 7→8）。② **运行期**：`ProgressionContentTable.ParseOptions` 按 Type 分派回三本字典，`TryGet*` API 不变；`CombatContentTable` 不再要求 AffixLinks；`TagFamily` 加 `OptionType`；`EquipmentPanel` 显示 Rarity。③ **工具**：生成器/校验器（Type/Rarity/Weight/GrantWeaponId 条件规则、StartingEquipment 只认装备类型）/图鉴/预设编辑器（三页并一页、自检 7 页签）。**验证**：validator 2969 项、build 0/0、test **700/700**、编辑器 selftest 全 ok、守卫 errors=0。详见 §26.19 | `data/excel/{progression,combat,l10n}.xlsx`、`scripts/data/Content/{ProgressionContentTable,CombatContentTable}.cs`、`scripts/data/GeneratedContentSet.cs`、`scripts/core/Content/TagFamily.cs`、`scripts/host/ui/EquipmentPanel.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS,PRESET_EDITOR}.md` |
| 2026-12-03 | v155 | **角色表合并为 Actors + 数值包按域必填（T195）** | ① **数据**：`Characters`+`Assemblies`+`VariantAssembly` 合并为 `Actors`（23 列，schema 8→9）；`Group` 隐式装配、`Modules` = 装配∪变体并集；两行 actor 数据无损迁移。② **运行期**：`CharacterContentSet.BuildFromGenerated` 三次读表改一次 `FillActors`，一行注册定义/装配/变体；`CharacterAssemblyRepository` 公开 API 不变；`GeneratedContentSet` characters 期望 9。③ **校验器**：`CHARACTERS_COLUMNS`/枚举台账/外键/死列扫描全部改 `Actors`；StatPacks 固定面由全集改为 `STAT_DOMAINS`+`REQUIRED_DOMAINS`（按 `(Kind, Layer)`），受击/冲刺/三抗叠加检查保留。④ **工具**：生成器、图鉴、预设编辑器（页签/外键/实体/展示/自检）同步；`fill_core_roster`/`migrate_variant_progression` 标记历史勿运行。**验证**：validator 2915 项、build 0/0、test **700/700**、编辑器 selftest 全 ok、守卫 errors=0。详见 §26.18 | `data/excel/characters.xlsx`、`scripts/data/{CharacterContentSet,CharacterAssemblySpec,GeneratedContentSet,CharacterSelectCatalog}.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md` |
| 2026-12-03 | v154 | **ArtPacks 四字段与特效唯一来源（T198）** | ① **数据**：`ArtPacks` 新增 `HitVisual`/`DeathVisual`（→ `Effects.Id`，schema 6→7）；删除 `Weapons.EffectRef/ImpactEffect`；`Weapons.ArtPack` 增加外键校验。② **契约/索引**：新增 `ArtPackContract` 并注册进 `ContentIndex`；`ViewAppearance` 增加 `ArtPackSlot`（-1 哨兵）；`VisualPackSpec`/`CharacterVisualPack` 同步两字段。③ **命中**：`FireProjectileSkill`/`ContentSpawner` 按「子弹包 HitVisual → 武器包 HitVisual」解析；`MeleeArcSystem` 用武器包；`ImpactEventSystem` 仍每命中记录生成一次。④ **销毁/受击/死亡**：子弹销毁走视图回收时的 DeathVisual（没配退回旧球）；新增 `ActorFxDirector` 订阅 `DamageApplied/ActorKilled` 播放受害者 HitVisual/DeathVisual。**验证**：validator 2921 项、build 0/0、test **700/700**、守卫 errors=0。详见 §26.17 | `data/excel/combat.xlsx`、`scripts/core/Content/{ArtPackContract,ContentIndex,WeaponContract}.cs`、`scripts/data/{CombatVisualPacks,CharacterAssemblySpec,CharacterContentSet}.cs`、`scripts/data/Content/{ContentBinder,CombatContentTable}.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/{MeleeArcSystem,ImpactEventSystem,Factory/ContentSpawner}.cs`、`scripts/host/{CharacterSession,ViewRegistry,bridge/VisualBridge,view/ActorFxDirector}.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v153 | **子弹表收缩：Projectiles 只留 9 列，T200/T201 命中策略整体回退（T194）** | ① **数据**：`Projectiles` 保留 `Id/ObjectId/Motion/Speed/Radius/Lifetime/Damage/Pierce/Note`；删除 `HitPolicy/OnExpire/Bounce/Gravity/HomingTurn/OnHitProjectile/OnHitActor/OnExpireProjectile/OnExpireActor/MaxChainDepth/BounceRadius/AreaRadius/AreaDamageScale`（schema 5→6）；删除演示内容 `bullet_bounce`（Objects 5→4、Projectiles 2→1）；`Weapons.Bounce` 死列一并删除。② **运行期**：删除 `ProjectileHitPolicy`/`ProjectileDeath` 枚举与契约字段；命中恢复为「打中一次 → 按 `Pierce` 配额继续或结束」（T190 的耗尽销毁保留）；删除 `AreaDamage`/`ProjectileTargeting`、`ProjectileMotion` 的策略/弹跳/锁定字段、`EcsObjectFactory.TrySpawnDeath` 与 `ContentBinder.SynthesizeLegacyDeathAffixes`；`ProjectileMotionKind` 只保留 Straight/Wave/Boomerang/Orbit/Spiral/Anchor。③ **工具**：生成器/校验器/图鉴/预设编辑器/展示配置同步；编辑器自检全绿。**验证**：validator `OK: 2916` exit 0、build 0/0、test **692/692**、守卫 errors=0。 | `data/excel/{combat,l10n}.xlsx`、`scripts/core/Content/{ProjectileContract,WeaponContract}.cs`、`scripts/combat/{HitDetectionSystem,ProjectileMotionSystem,CombatPipelinePlan}.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/Factory/{ContentSpawner,EcsObjectFactory}.cs`、`scripts/combat/Affix/AffixTriggerSystem.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/data/GeneratedContentSet.cs`、`scripts/host/CharacterSession.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`config/preset_display.json`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v152 | **弹道目标锁：阵亡重选与移动目标提前量（T201）** | 用户指出「弹射找到新目标后飞过去的过程中目标阵亡/高速移动」的问题：Bounce 原来只在命中瞬间算一次方向，目标死了/跑了就飞空；Homing 每步扫最近 `IncomingDamage` 实体会追尸体/友军。修法：① `ProjectileMotion` 新增 `Team`（发射阵营快照）、`LockedTarget`（Entity.None 显式初始化）、`BounceCommitted`（Bounce 首中后才允许跟踪）；② 新增 `ProjectileTargeting`：`IsValid(World/列数据)` 统一判定「活 / 未死 / 有 IncomingDamage / 非无敌 / 敌对」，`AimPoint` 用目标 `Velocity × 距离/弹速` 做提前量；③ `ProjectileMotionSystem.UpdateTargetLock` 每步用 4 列查询（IncomingDamage+Team+Transform3+DeathState）校验锁定目标，失效则在 BounceRadius（Homing 无限）内重选最近有效目标并排除 LastHitTarget，无备选清锁沿原方向继续（不追尸体、不立即死亡）；Bounce 即时跟踪、Homing 仍受 HomingTurn 限速。**验证**：build 0/0、test **717/717**（新增 10 例）、守卫 errors=0。详见 §26.16 | `scripts/combat/ProjectileTargeting.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/combat/HitDetectionSystem.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`tests/Combat/{ProjectileTargetingTests,HitPolicyTests,ProjectileMotionTests}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v151 | **武器单一真源：删除 characters.xlsx/Weapons，combat.xlsx/Weapons 成为唯一来源（T193）** | ① **数据**：`characters.xlsx/Weapons` 整表删除；`combat.xlsx/Weapons` 新增 `PelletsPerShot`（→ `WeaponContract.MultiProjectile`）与 `ArtPack`（→ `WeaponContract.ArtPack`，T197 删除 Objects 后接线）；三处入站引用（`VariantAssembly.Weapon` / `SkillLoads.WeaponId` / `Equipments.WeaponId`）数据值直接写 combat 武器 id（`rifle_202`），`CombatWeaponId` 列删除；射速唯一真源 = `FireInterval = 0.14`，`SkillLoads.CooldownSeconds` 同步 0.14。② **运行期**：删除 `CharacterWeaponSpec` 与 `Assemblies.FindWeapon/RegisterWeapon`、`CharacterContentSet.BuildCombatWeaponIdMap`；`ContentIndexWeaponContracts` 去掉两级查找；`WeaponStats` 收缩为装配期 DTO（`SpreadDegrees`/`PelletsPerShot`，来自 `WeaponContract`）；删除零调用方的 `IWeaponReader`/`ComponentWeaponReader`；`CharacterSelectCatalog.Build` 注入 `IWeaponContractSource` 读 `Damage`/`FireDelay`。③ **工具**：生成器/校验器外键全部改指 combat（含 `check_weapon_cooldown_matches_skillload` 改为比较 combat Weapons 与 SkillLoads）、预设编辑器武器页与三处 FK 同步。**验证**：validator `OK: 2941` exit 0、build 0/0、test 全绿、守卫 errors=0。 | `data/excel/*.xlsx`、`scripts/data/{CharacterAssemblySpec,CharacterContentSet,CharacterSelectCatalog}.cs`、`scripts/data/Content/{ContentBinder,ContentIndexWeaponContracts}.cs`、`scripts/host/{CharacterSession,debug/CharacterSelectPanel}.cs`、`scripts/actor/{ActorComponents,ActorStatReading}.cs`、`scripts/core/Content/WeaponContract.cs`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`tests/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v150 | **弹道命中策略运行期结算（T200）** | 用户「设计并接入弹射等一系列弹道相关逻辑」。`ProjectileHitPolicy` 八成员从「零运行期读取」改为全部有执行分支：`Single` 即死 / `Pierce` 原配额 / `Bounce` 命中后扣 1 次并在 `BounceRadius` 内折向最近的其他敌对目标 / `Splash` 直接 + 范围（排除主目标）/ `Explode` 只做范围（含主目标，未命中则寿终爆炸）/ `Chain` 直接 + 最近 `MaxChainDepth` 个 / `Return` 首次命中掉头、返程再命中销毁 / `Ignore` 不判定。① 数据：`Projectiles` 新增 `BounceRadius/AreaRadius/AreaDamageScale`（schema 4→5），校验器按策略收紧；新增演示内容 `bullet_bounce` + `proj_bullet_bounce`（Bounce=3 / 半径 8m）。② 组件：`ProjectileMotion` 增加策略快照与 `RedirectRequested`；改向由命中系统请求、推进系统落成 `Velocity` + `Rotation`（速度写入方不变）。③ 管线：新增 `AreaDamageBuffer` + `AreaDamageSystem`（Splash/Explode/Chain 唯一范围展开点，排命中之后、结算之前，写回同一 `HitBuffer`）。**验证**：build 0/0、test **709/709**、校验 3022 项、守卫 errors=0。详见 §26.15 | `scripts/combat/HitPolicy/AreaDamage.cs`、`scripts/combat/HitDetectionSystem.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/combat/Components/LaunchComponents.cs`、`scripts/combat/CombatPipelinePlan.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`scripts/core/Content/ProjectileContract.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/data/GeneratedContentSet.cs`、`scripts/host/CharacterSession.cs`、`data/excel/{combat,l10n}.xlsx`、`tools/data_pipeline/{gen_combat_xlsx,gen_l10n_xlsx,validate_content_xlsx,fill_core_roster}.py`、`tests/Combat/{HitPolicyTests,HitGateTableTests,PierceExhaustionTests}.cs`、`tests/Content/Data/{ContentBinderTests,CombatContentParityTests}.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-03 | v149 | **子弹出生首帧幽灵扫掠（T199）** | 用户报「站在假人同一水平线上朝反方向射击仍消费了击中，黄色小球在人物面前一闪」。根因：`HitDetectionSystem` 与 `ProjectileMotionSystem` 之间没有定序（注册顺序让命中检测先跑），子弹出生首帧 `PreviousPosition` 仍是默认 `(0,0,0)`，扫掠线段变成「世界原点 → 枪口」。修法：命中检测加 `[UpdateAfter(typeof(ProjectileMotionSystem))]` + 三个铸造点（`FireProjectileSkill` / `ContentSpawner` / `SpawnDirectorSystem`）出生时写 `PreviousPosition = 出生点`；回归用例 `SpawnFrame_SweepStartsAtSpawnPoint_NotWorldOrigin` 修复前 hits=1 / 修复后 0。build 0/0、test 699/699、守卫 errors=0 |
| 2026-12-03 | v148 | **VisualPacks 合并为单张 combat.ArtPacks（5 行），characters 侧删除；两边读取入口统一；validator/build/test/守卫全绿（T192）** | 两处 `VisualPacks` 表合一：`characters.xlsx` 侧删除，唯一真源改为 `combat.xlsx/ArtPacks`（`vp_none` / `vp_weapon_rifle` / `vp_proj_bullet_small` / `lit_test_hero` / `vp_dummy`）。① 运行期诊断文案 `CharacterAssemblySpec` 的 `AddUnique(..., "VisualPacks")` 改为 `"ArtPacks"`，缺 Id 错误明确指向 `combat.xlsx/ArtPacks`；`CharacterContentSet` 类注释同步。② `validate_content_xlsx.py` 新增 `VariantAssembly.VisualPack → ArtPacks.Id` 跨工作簿外键（`check_variant_visuals`），删除 `check_object_visuals` 里的 `all_packs = art_packs` 冗余别名。③ `VisualPackModelWiringTests` 新增 `MigratedPacks_PinFieldValues`，用真表钉住 `lit_test_hero` / `vp_dummy` 的 `TintHex` / `AnimClips` / `Note`；`CharacterXlsxParityTests` 注释缩进修正。④ 文档同步：data_pipeline README（characters=7 / combat=4）、PRESET_EDITOR、CONTENT_LAYERS、策划/地编 README、character-hud-contract、本文 §17.10/§18.2。**未动**：`HitVisual`/`DeathVisual`（T198）、`Effects`/`ImpactEffect`、玩法数值、xlsx/`data/generated`、历史变更日志。 | `scripts/data/CharacterAssemblySpec.cs`、`scripts/data/CharacterContentSet.cs`、`tools/data_pipeline/validate_content_xlsx.py`、`tests/Content/Data/VisualPackModelWiringTests.cs`、`tests/Characters/CharacterXlsxParityTests.cs`、`tools/data_pipeline/README.md`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR,CONTENT_LAYERS}.md`、`docs/modules/{策划,地编}/README.md`、`docs/design/character-hud-contract.md` |
| 2026-12-02 | v147 | **删除 combat 侧死表/死列（T191）** | 删除 `combat.xlsx/StatPacks` 表与 `Objects.StatPacks` / `Objects.RenderId` 两列；characters 侧数值包体系不变。同步生成器（`gen_combat_xlsx.py`）、校验器注释、数据管线 README、策划手册与 `PRESET_EDITOR.md`；§17.2 现状改为「已删除」。validator/build/test/守卫全绿。 | `data/excel/combat.xlsx`、`scripts/data/GeneratedContentSet.cs`、`scripts/data/Content/ContentBinder.cs`、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx}.py`、`tools/data_pipeline/README.md`、`docs/modules/策划/README.md`、`docs/architecture/{ARCHITECTURE,PRESET_EDITOR}.md`、`tests/Content/Data/{ContentBinderTests,GeneratedContentTests}.cs` |
| 2026-12-02 | v146 | **子弹穿透耗尽即销毁（T190）** | 用户报「子弹只伤害第一个敌人，视觉上是一条路穿过去的」。两个独立根因：① **只伤第一个** = 玩家开火走 `FireProjectileSkill`，穿透只读 `Weapons.Pierce`（`rifle_202 = 0`，语义「命中即耗尽」）；子弹行 `proj_bullet_102` 的 `Pierce=2` 只服务 `ContentSpawner` 的分裂/词条弹，玩家这条路径不读它。② **视觉穿过去** = `PierceSpent` 只有 `HitDetectionSystem` 自己写/读，没有任何系统据此销毁子弹；子弹只在寿命/射程到期时才死，于是打完第一个后继续飞完整条弹道。修法（1 文件 7 行）：`ConsumeHit` 之后若 `PierceSpent` 则 `DeathResolution.KillDeferred(..., DeathCause.Despawned, ...)`，`TransientReclaimSystem` 对非 `Damaged` 死因当帧回收，§39.6 的销毁特效在命中点播放；无限穿透不会置 `PierceSpent`。口径由用户裁定：**穿透以武器行为准**，不合并子弹行。**验证**：新增 `PierceExhaustionTests.Pierce_ExhaustedProjectileIsDespawnedImmediately`（Pierce=0 命中 1 次即 `IsDead=true`/`Cause=Despawned`），无限穿透用例补 `IsDead=false` 断言；build 0/0、test **697/697**、守卫 errors=0（50 条既有 GS005 warning）。 | `scripts/combat/HitDetectionSystem.cs`、`tests/Combat/PierceExhaustionTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v143 | **灰盒四假人 + 装备界面 + 编辑器热更（T175–T178）** | 用户三件事：灰盒 4 个假人正方形站位、装备/遗物/升级/被动四分区界面、预设编辑器实时热更。① **灰盒**：`TrainingRoomScene` 抽出 `SpawnDummyAt/DummySpawnPoint`；`GreyboxArenaScene.SpawnDummy` 以 `DummyOffsetCells*0.5` 为半边长投 4 个 `test_dummy`（同一 `ActorSpawnRequest` 路径）；自检 `ExpectedActors=5`、`monsters=4`。② **运行期状态**：`ProgressionRunState`（零 Godot）持有装备/遗物/升级；`CharacterSession.AttachRunState` 继承出生装备，`TryEquip/Unequip/AddRelic/ChooseLevelUp` 动作后 `ReplaceAffixes` 整体替换词条并重算；装备/卸下只写 `WeaponState.HasPendingSwap`，由 `WeaponTriggerSystem` 下一帧落地（空手用 `NoContractSlot` 覆盖出生武器）。③ **界面**：`EquipmentPanel`（Tab/Esc，Layer 130）按 `ProgressionContentTable` 生成四个分区，装备可穿/卸、遗物可获得、升级可选、被动显示生效状态与 `DamageMul`；两个宿主在会话构造后挂载。④ **热更**：`save_atomic` 校验+生成成功后原子写 `data/generated/.reload-stamp`；`ContentReloadWatcher` 每 0.5s 轮询，变化即 `ReloadCurrentScene`（不原地重建 `CharacterContentSet`，不用 JSON mtime）。**验证**：build 0/0（0 warning）、test **695/695**（新增 `ProgressionRunStateTests` 8 条、`ContentReloadStampTests` 5 条）、守卫 errors=0；灰盒无头自检与面板效果待人验。 | `scripts/host/ProgressionRunState.cs`、`scripts/host/CharacterSession.cs`、`scripts/data/CharacterContentSet.cs`、`scripts/host/ui/EquipmentPanel.cs`、`scripts/host/ContentReloadWatcher.cs`、`scripts/core/Content/ContentReloadStamp.cs`、`scripts/host/debug/{GreyboxArenaScene,TrainingRoomScene}.cs`、`scripts/host/DungeonGameScene.cs`、`tools/preset_editor/model.py`、`tests/Host/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v145 | **增伤放大改为标签驱动，删除 StatId 白名单（T183）** | 用户「把 +30% 的判定也改成标签驱动，禁用白名单机制」。① `AffixEntry` 新增 `AmplifiesDamage`（可选构造参，缺省 false，旧两参调用不改）；两处生产构造点（`CharacterSession.ResolveAffixEntries` / `CharacterContentSet.AppendAffixes`）改传 `affix.AmplifiesDamage`。② `AffixContent` 新增 `DamageBonusTag = "tag.affix_damage"` 常量与派生属性 `AmplifiesDamage`（`Tags` 是否含该标签），是**唯一**增伤分类入口。③ `AffixStatView.Get` 按条目累加：未打标增量纯加法、打标增量乘 `DamageBonusAmplifier()`；`StatId.DamageBonusMul` 自身跳过放大（否则 1.0+0.3 会变 1.39）。④ **删除** `StatIdExtensions.IsDamageBonusStat` 与 `StatId.cs` 里的属性白名单。⑤ 测试：既有放大用例的条目补 `amplifiesDamage: true`；新增「未打标不放大」「同属性打标与未打标共存（1.0+0.1×1.3+0.2=1.33）」两条；`ProgressionContentTests` 断言三条词条 `AmplifiesDamage=true`。**验证**：build 0/0、test **698/698**、校验 3015 项、守卫 errors=0。 | `scripts/core/Actors/AffixStatView.cs`、`scripts/core/StatId.cs`、`scripts/data/Content/ProgressionContentTable.cs`、`scripts/host/CharacterSession.cs`、`scripts/data/CharacterContentSet.cs`、`tests/Content/{AffixFoldTests,ProgressionContentTests,AffixModelUnificationTests}.cs`、`tests/Combat/AffixDamageIntegrationTests.cs`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-02 | v144 | **词条标签：Affixes 加 Tags 列 + tag.affix_damage（T182）** | 用户「我希望给这些东西打上标签，方便后续游戏流派的成型」。① **数据**：`progression.xlsx/Affixes` 在 `ConditionTags` 后新增 `Tags`（逗号分隔 TagId，用于流派聚合）；`affix_belief` / `affix_belief_ii` / `affix_damage_amp` 均填 `tag.affix_damage`。`combat.xlsx/Tags` 新增 `tag.affix_damage`（TagIndex=62 / Tier=Logic / Family=Ability / Group=Ability / BitMask=-1），l10n 补「增伤」。② **校验**：`validate_content_xlsx.py` 新增标签外键闭合 + 查重 + **`ModifyStat` 必须至少一个标签**（流派聚合的分类依据）。③ **运行期**：`ProgressionContentTable.ParseAffixes` 用 `OptionalCsv` 读 `Tags`，`AffixContent.Tags` 暴露；`EquipmentPanel` 被动区显示标签。④ **边界**：`ConditionTags` 是运行时命中条件、`Tags` 只是归属，两者语义不同；本轮**不改变**现有 +30% 的 StatId 白名单判定。**验证**：A/B 清空 `affix_belief.Tags` → 校验器 exit 1（第 6 行 I 列中文错误），还原即绿；build 0/0、test **696/696**、校验 3015 项、编辑器 selftest 全绿、守卫 errors=0。 | `data/excel/{progression,combat,l10n}.xlsx`、`scripts/data/Content/ProgressionContentTable.cs`、`scripts/host/ui/EquipmentPanel.cs`、`tools/data_pipeline/{gen_progression_xlsx,gen_combat_xlsx,gen_l10n_xlsx,validate_content_xlsx}.py`、`tests/Content/ProgressionContentTests.cs`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-02 | v142 | **增伤放大词条：所有增伤类效果 +30%（T180/T181）** | 用户「新增词条：将所有增伤类效果提升30%」+「伤害链路也要同步满足要求」。① **新属性** `StatId.DamageBonusMul = 1068`（追加区，基底 1.0）：不直接加伤害，只放大**其它增伤类属性的词条增量**；作用面唯一登记 `StatIdExtensions.IsDamageBonusStat`（`DamageMul` / `CritChance` / `CritMultiplier`——只收伤害链路真正读取的三项）。② **折叠**：`AffixStatView.Get` 改为 `Base + Σ增量 × (1 + Σ放大增量)`，只放大增量不放大 Base；本视图没有放大词条时直接返回旧算式，不读 inner。③ **数据**：`progression.xlsx` 新增 `affix_damage_amp`（ModifyStat/Passive/`DamageBonusMul`/0.3）+ l10n「增伤强化」；`complete_statpacks.py` 给 `characters.xlsx` 三个数值包补齐固定面 `DamageBonusMul=1.0`；生成器样例行同步。**验证**：① `AffixFoldTests` 新增 3 条（0.2 增量在 +0.3 下折叠为 1.26、暴击增量同样放大、手搓视图缺基底时按 1.0 兜底）。② **伤害链路** `AffixDamageIntegrationTests` 新增 A/B/C 三组真实开火对照（同枪同基础数值，唯一变量是词条）：B 只加 `DamageMul+0.2`、C 再加 `DamageBonusMul+0.3`，断言运行期 `DamageProfile.Amount` 的比值 = `(base+0.26)/base` 且 C 严格高于 B；**A/B 实测**把 `AffixStatView` 的放大分支短接后该用例当场变红，还原即绿。build 0/0、test **683/683**、校验 2997 项 exit 0、守卫 errors=0（新增文件零告警）。 | `scripts/core/StatId.cs`、`scripts/core/Actors/AffixStatView.cs`、`tests/Content/AffixFoldTests.cs`、`data/excel/{characters,progression,l10n}.xlsx`、`tools/data_pipeline/gen_progression_xlsx.py`、`docs/architecture/{ARCHITECTURE,CONTENT_LAYERS}.md` |
| 2026-12-02 | v141 | **预设编辑器：选中行高亮（T174）** | 用户「选中行后高亮行，不然看不清」。`static/app.js`：`state.selectedRow` 记录 `{sourceKey, row}`；`renderGrid` 给每个 `tr` 绑 click 写入并调用 `applyRowSelection`；新增 `sourceKey(file/sheet)`；`tbody` 填完后重放选中，保存/重渲染后仍高亮。`static/style.css`：`tbody tr:hover td:not(.dirty)` 轻提示、`tbody tr.row-selected td:not(.dirty)` 蓝色高亮、选中行 `.row-num` 加 `inset 2px` 强调条。**验证**：`server.py --selftest` exit 0（progression/entity/display 全绿）；无 headless DOM harness，行高亮行为待人验。 | `tools/preset_editor/static/app.js`、`tools/preset_editor/static/style.css`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v140 | **训练假人成为怪物预设（T172）** | 用户「将假人放入怪物行列」。① **数据**：`characters.xlsx/Characters` 新增 `test_dummy`（Monster / Enemy / Script / `dummy_base` / `dummy_kit` / 0.45×1.8）；`StatPacks` 新增 `dummy_base`（克隆 `first_hero_base`，覆盖 Hp/HpMax=100000、`HurtInvulnTime=0`、`KnockbackResist=1`、`MoveSpeed=0`）；`SkillLoads` 新增 `dummy_kit` 五槽 `data` 占位（1009/1119/1219/1319/1419）；`Assemblies` 新增 `dummy`（move_standard,aim_cursor）；`VariantAssembly` 新增 `test_dummy`；`VisualPacks` 新增 `vp_dummy`（hero_humanoid，不染色）。② **场景**：删除 `TrainingRoomScene.RegisterDummyVariant` 与相关常量，假人现在从内容集解析（`SpawnDummy`/`SpawnSkyDummy` 不变）；灰盒仍是「勇者 + 假人」。③ **编辑器**：怪物页出现「训练假人」（Kind=Monster），`monsters >= 1`。④ **测试**：新增 `DummyPresetTests` 3 条；通用「每个角色必须有枪」用例改为只约束 `Kind=Player` / 远程投射物行（假人是有意的无武器怪物）。**验证**：校验 2965 项、build 0/0、test **677/677**、编辑器 selftest 全绿。 | `tools/data_pipeline/{gen_characters_xlsx,gen_l10n_xlsx,migrate_variant_progression}.py`、`scripts/data/CharacterContentSet.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Characters/DummyPresetTests.cs`、`tests/{Combat/PresetRowGeneratedTests,Characters/PresetRowCompletenessTests,Content/Data/VisualPackModelWiringTests}.cs`、`tools/preset_editor/entity.py`、`data/excel/{characters,l10n}.xlsx`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v139 | **空怪物池不再崩溃：地图照常显示（T173）** | 用户报「启动 hordeSim2D 提示还没有地图、画面纯灰色」。根因：T171 最小原型把 `config/horde.json` 的 `monsters` 清成 `[]`，而 `HordeRules.Validate()` 仍要求非空 → `_Ready` 在 `SetMap` 之前抛异常（地图不显示），`_Process` 继续跑未初始化的 `_pipeline` → 每帧 `NullReferenceException`。修复：① `monsters: []` 定为**显式合法值**（本局不刷怪），`Validate` 移除非空要求；② `HordeSpawner.Advance` 空池直接返回、不积压预算、不调用 `PickMonster`；③ 场景 `_Ready` 改为先 `BuildMap`/`SetMap` 再读群潮规则，规则异常时地图仍可见并把错误写 HUD；④ 新增 `_initialized` 守卫，`_Process` 未初始化不空转；⑤ HUD 空池时追加 `pool=EMPTY(不刷怪)`。验证：新增 `HordeEmptyPoolTests` 2/2（空池可校验、spawner 600s 零产出不抛）；三个探针在空池下全 `ok=True`；非探针 120 帧无 ERROR；build 0/0、test **676/676**、守卫 errors=0 | `scripts/core/Horde/HordeRules.cs`、`scripts/spawn/Horde/HordeSpawner.cs`、`scripts/host/debug/HordeSim2DScene.cs`、`tests/Horde/HordeEmptyPoolTests.cs`、`docs/tasks/T173.md`、`docs/tasks.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v138 | **最小可玩原型：砍到用户点名的四件事（T171）** | 用户「删掉其余无关测试预设，只保留我说的最小原型」。**保留**：人物 `first_hero`（独立 `first_hero_base/growth/kit`，`affix_belief`，出生装备 `equip_ak47`）；装备 `equip_ak47` → `ak47` → combat 契约 `rifle_202`；普通子弹 `bullet_102`/`proj_bullet_102` + 枪口/命中特效；词条 `affix_belief`(+20%)、`affix_belief_ii`(+50%)；遗物 `relic_belief`；升级 `levelup_belief_ii`。**删除**：所有其它人物变体（test_hero 系列/player_hero/chosen_hero）、全部测试怪物与群潮怪物池、其它武器/子弹/特效、事件词条与 `AffixLinks` 数据、以及只测这些内容的测试文件（怪物/武器矩阵/群潮）。**场景**：灰盒 = `first_hero` + 一个训练假人；`HordeSim2D` 空池运行（`monsters=0`）；训练房与地牢默认变体改 `first_hero`。**结果**：数据校验 2424 项、build 0/0、test **665/665**、编辑器 selftest 全绿（`progression=ok`/`entity=ok`/`affix=skipped`）。**未做**：`Objects` 类型化拆表（T148）。 | `data/excel/{characters,combat,progression,l10n}.xlsx`、`tools/data_pipeline/**`、`scripts/data/CharacterContentSet.cs`、`scripts/host/**`、`tests/**`、`config/horde.json`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v137 | **难度曲线面板修正：两条可编辑 + 一条只读推导（T166）** | 用户澄清「人能修改的应该是生成速率和难度倍率；怪物总数是方便我看按当前生成速率图像，怪物总数怎么变化，用于估测总体难度」：① 面板去掉 `maxAlive` 第 3 条可编辑曲线（存活上限仍由 `config/horde.json` 决定，面板不写它）；② 「怪物总数」改为**只读推导曲线** `∫₀ᵗ spawnRate dx`，新纯逻辑 `HordeCumulative.TotalAt/Series`（梯形积分，不模拟 maxAlive 封顶），图右侧标注终值；③ 「应用并重开」只校验并写回 `spawnRatePerSecond` 与 `powerMul` 两个 key；④ 面板底部明示「maxAlive 仍由配置文件决定」。验证：build 0/0、test **824/824**（`HordeCumulativeTests` 4/4）、三个探针回归全 `ok=True`、非探针 120 帧无 ERROR、守卫 errors=0 | `scripts/core/Horde/HordeCumulative.cs`、`scripts/host/debug/HordeCurvePanel.cs`、`tests/Horde/HordeCumulativeTests.cs`、`docs/tasks/T166.md`、`docs/tasks.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v136 | **2D 群潮：右侧难度曲线面板（T166）** | 用户「右侧增加怪物生成数量曲线、怪物总数曲线、随时间可设置/难度曲线（怪物数值）都要可以设置，方便设置难度」：① 新 `HordeCurvePanel`（右侧宽 380）画三张时间曲线——`spawnRatePerSecond`（叠 `∫rate dt` 累计总数参考虚线）、`maxAlive`（场上存活上限）、`powerMul`（难度倍率）；② 关键帧可**拖点改值 / 双击加点 / 右键删点**，当前时间竖线随模拟推进；③ 「应用并重开」先 `HordeCurveDraft.Validate()`，再按 key + 方括号配对**只替换** `config/horde.json` 的三条 curves 数组（其余字节不动），写回后 `ReloadCurrentScene()`；④ 编辑形状抽成纯逻辑 `HordeCurveDraft`（`scripts/core/Horde/`）并给 `PiecewiseCurve` 加 `KeyframeAt`，5 个单测覆盖拷贝/有序插入/首帧保护/≥2 帧/夹紧。验证：build 0/0、test **820/820**（`HordeCurveDraftTests` 5/5）、三个探针回归全 `ok=True`、非探针 120 帧无 ERROR、守卫 errors=0 | `scripts/core/Horde/HordeCurveDraft.cs`、`scripts/core/Horde/PiecewiseCurve.cs`、`scripts/host/debug/HordeCurvePanel.cs`、`scripts/host/debug/HordeSim2DScene.cs`、`tests/Horde/HordeCurveDraftTests.cs`、`docs/tasks/T166.md`、`docs/tasks.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v135 | **2D 群潮：ECS 数值碰撞（T165）** | 用户问「碰撞交给 3D 做，还是在 2D 数值阶段算？」——**裁定 2D 数值阶段**：3D 只是同一份 `Transform3` 的显示，碰撞真源必须与「什么格能走」同源，且要可复现/可无头验证。落地：① `HordeSim2DScene` 管线新增 `MapTileSpawnSystem`（order 10，把 `DungeonMap` 摊成格子实体）与 `TileCollisionSystem`（order 130，`MovementSystem` 之后）；② 与 3D 主场景共用同一个碰撞系统，判据 `MapCells.IsWalkable`，玩家/群潮怪一视同仁（轴回滚 / 沿墙滑动 / 卡墙挪回最近可走格）；③ 新增 `--horde-collision-probe`：找 16 格内的墙，注入朝墙方向键 1200 个 1/60 步，每步断言落点可走并累计 `BlockedCount`。实测 `[HordeCollisionProbe] dir=right walls=1 allWalkable=True blockedTotal=197 final=(413.930,291.000) ok=True`；`--horde-input-probe` 与 `--horde-probe` 回归全 `ok=True`；build 0/0、test **815/815**、守卫 errors=0 | `scripts/host/debug/HordeSim2DScene.cs`、`docs/tasks/T165.md`、`docs/tasks.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v134 | **2D 群潮：玩家 WASD 可控移动（T164）** | 用户「人物可以控制移动」：① `HordeSim2DScene` 的 `ActorIntentSystem` 玩家意图源由 `NullIntentSource` 换成 `PlayerInputIntentSource`（唯一输入入口，ECS J4）；② 新增固定 `CameraFrame` 实体（`Right=+X`、`Forward=-Z`、`Valid=1`），管线加 `ScreenMoveIntentSystem`（order 99，在 `AiLocomotionSystem` 前）把 WASD 屏幕方向旋成世界方向；③ 新增无头探针 `--horde-input-probe`：`Input.ActionPress("actor_move_up")` 推进 30 个 1/60 步，断言位移 > 0、方向 = 世界 -Z、终点仍在可走格。实测 `[HordeInputProbe] before=(327.000,291.000) after=(327.000,288.400) delta=(0.000,-2.600) moved=True dirOk=True walkable=True ok=True`；`--horde-probe` 回归 5 个检查点全 `ok=True`；build 0/0、test **829/829**、守卫 errors=0 | `scripts/host/debug/HordeSim2DScene.cs`、`docs/tasks/T164.md`、`docs/tasks.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v133 | **分层内容模型二阶段：四系统落地 + 死设计清理（T150/T152/T160/T162/T163）** | ① **T150**：`VariantAssembly` 新增 `Affixes`/`StartingEquipment`；`first_hero` 拥有独立 `first_hero_base/growth/kit`（5 槽 SkillId 1002/1112/1202/1309/1402）与 `ak47`（`CombatWeaponId=rifle_202`）；5 个旧变体迁移为 `equip_*`；迁移脚本幂等 upsert。② **T152/T162**：`WeaponContract`/`ProjectileContract` 数值字段 `ValueSet`→`float`，删 10 个零读取方字段；删除 `ValueContext`/`ValueRefParser`/`ForgeValueWorld`/`WeaponValues` 与 19 条语言用例；事件词条层 `AffixContract.Value` 同步改 `float`（不恢复规则值）。③ **T160**：装备门控收进武器源——`CharacterContentSet.WeaponOfActor` 对 `Player` 返回 `StartingEquipment` 解析出的武器（空=null=不能攻击），怪物保留天生武器；出生词条折叠「人物 Affixes + 装备 Affixes」，`first_hero`+AK47 的 `DamageMul`=**1.4**（加法）。④ **T163**：删除 `ForgeRules`/`ContentRegistry` 熔炉链、`Recipe`/`Cluster`/`ClusterWeight` 列、`ObjectBitMatrix` 死位矩阵、`IsAdaptive`/`IsAuthoritative`、`ObjectArchetype.Tags` 位掩码、`StatLayer.Equipment/Buff/Temporary`；保留运行期 `Capability`/`CapabilityAssembler`、`Objects` 表、标签轴与新的 `ObjectTagGrid`/`ContentRules`。**验证**：校验 10550+ 项、build 0/0、test **812/812**、编辑器 `entity=ok`/`progression=ok`、守卫 errors=0。**未做**：`Objects` 拆成人物/怪物/武器/子弹类型化表（T148）——纯结构、零玩法变化，单独一轮。 | `data/excel/{characters,progression,combat}.xlsx`、`scripts/core/{Content,Actors}/**`、`scripts/combat/**`、`scripts/data/**`、`scripts/host/CharacterSession.cs`、`tests/**`、`tools/data_pipeline/**`、`tools/preset_editor/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v132 | **2D 群潮：可见范围圈 + 怪点内外圈着色（T163）** | 用户「在 2D 地图上显示人物可见范围；范围内红点、范围外橙点」：① 新增纯逻辑 `HordeVisibility.IsInRange(distance, radius)`（`<=` 算在范围内），与 3D `HordeViewGateSystem` 同一进屏口径，唯一真源是 `config/horde.json` 的 `spawn.revealRadiusMeters`；② `DungeonMap2DView` 新增 `SetVisibilityCircle/ClearVisibilityCircle` + `DrawVisibility`（半透明填充 + 描边，垫在标记点之下）；`MapMarker.CellX/CellZ` 由 `int` 改连续 `float` 格坐标，玩家/怪物圆点随位移平滑移动而不是整格跳；③ `HordeSim2DScene` 按玩家到怪距离选色（范围内沿用 power 红度、范围外恒定橙），探针输出追加 `inRange`。实测 `[HordeProbe]` t=0/180/360/540/600 → inRange=0/30/61/89/97，`markers == alive+1` 全部 `ok=True`；新增 3 个边界单测；build 0/0、test **829/829**、守卫 errors=0。详见 §61.8 | `scripts/core/Horde/HordeVisibility.cs`、`scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/HordeSim2DScene.cs`、`tests/Horde/HordeVisibilityTests.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v131 | **统一词条模型：一张 progression.Affixes + 两种 ActionKind（T153）** | 用户裁定「统一成一个词条模型」：T130 的事件词条与 T143–T147 的属性词条本是同一概念，却并存两套表/两条契约。① `progression.xlsx/Affixes` 扩为 12 列统一表：`ActionKind=ModifyStat + Trigger=Passive` 走 `ProgressionContentTable` + `AffixFold`；`SpawnActor/SpawnProjectile/Heal/Knockback + OnHit/OnExpire` 走 `ContentBinder` + `AffixTriggerSystem`，同一行只能属于一类。② `AffixLinks` 迁入 progression.xlsx；`combat.xlsx` 删除两张旧表（生成器同步）。③ 装配期分流：`ContentBinder.BindAffix` 跳过 `ModifyStat`、`BindAffixLink` 指向它即抛中文异常；`ProgressionContentTable` 反向跳过行为词条、`Relics/LevelUps/Equipments` 引用行为词条即抛。④ 校验器统一：两类字段闭合 + 两类交叉引用拒绝 + `Affixes`/`AffixLinks` 进死列扫描；progression schema 1→2。⑤ 编辑器词条页展示统一表（combat 侧旧表来源移除）。⑥ 并入 main 的 T152「契约 float」：Weapon/Projectile 数值字段改 float、绑定走 `ParseFloatCell`，同时保留两边的 affix 槽位；`Equipments.WeaponId` 采用 T150 的 characters 武器真源（ak47）。**验证**：新增 `UnifiedTable_ModifyStatFolds_BehaviorTriggers` 与 `AffixLinkToModifyStat_ThrowsChinese`；A/B 实测两条交叉引用均被校验器拒绝（中文错误）；build 0/0、test 833/833、校验 10706 项、守卫 errors=0。详见 §62 |
| 2026-12-02 | v130 | **词条内核：Affixes/AffixLinks + 触发缓冲 + 4 动作（T130）** | 用户「子弹消失：弹出史莱姆；子弹碰撞：弹射/爆炸/回血」。① `combat.xlsx` 新增 `Affixes`（触发/条件/动作/参数/冷却/次数/优先级）与 `AffixLinks`（宿主 Projectile/Weapon + 0..3 定长槽）；② `ProjectileExpireBuffer` + `AffixTriggerSystem` + `AffixActionExecutor` 单一路径，首批 SpawnActor/SpawnProjectile/Heal/Knockback；③ legacy `OnExpire*` 绑定期编译成词条，寿终只生成一次；④ `Capability.Bullet` 补 `HitVolume`，修「内容路径子弹永远打不中」；⑤ `stat:` 接开火者数值包、缺后端显式抛；示例词条挂无武器引用的 `proj_bullet_501`。**验证**：`AffixTriggerTests` 8/8；811 测试、校验器 9880 项、build 0/0、守卫 errors=0。详见 §62 |
| 2026-12-02 | v128 | **规则值扁平化第 1/3 步（T147）** | 用户裁定「全砍」后的第一步：`tools/data_pipeline/gen_combat_xlsx.py` 把 `Weapons`/`Projectiles` 数据行的 29 处表达式（wstat 19 / rand 9 / flags 1）改成字面量——`wstat:X(default)`→`default`、`flags:tag`→`0`、`rand:a+b`→`a`。**等价性依据**：生产路径 `ForgeValueWorld.TryWeaponStat` 恒 `false`（wstat 一直回落到括号默认值）、`Flags` 恒 `0`、无随机源时 `ValueResolver` 返回 `A`。列类型**保持 `规则值`**（数字字面量仍合法，校验强度不变）。`ContentBinderTests` 两条旧断言同步改为 `ValueSource.Literal`。**验证**：12/12 数值抽查与旧默认值一致；生成/校验（9860 项）/`--check` 全 exit 0；build 0/0、test **819/819**、守卫 errors=0。第 2 步 T152 改契约类型为 `float`，第 3 步 T153 删除解析器。 | `tools/data_pipeline/gen_combat_xlsx.py`、`data/excel/combat.xlsx`、`tests/Content/Data/ContentBinderTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v127 | **武器/子弹 预设→模型→场景全链路（T139–T141）** | 用户要求「开始走通武器和子弹 预设-模型-场景 整套链路，要包含逻辑」。① **数据/资产**：5 个投射物外观包填真实模型（Coin / Gold Ingots / Arrow / Bomb / Mineral），`normalize_models.py` 新增 `kind=projectile`——按最长边缩放后**几何居中**，`proj_arrow` 绕 X +90° 指向 +Z；人物/武器/怪物贴地口径不变。② **运行期**：`VisualSlotIds.ProjectileBase=4096`，`FireProjectileSkill` 按武器契约 `ProjectileRef→Objects 槽位` 写外观槽位（解析不到回退 4095），`CharacterSession.RegisterProjectileStyles` 用同一算法注册；每把投射物武器的 `ProjectileRef→Objects→VisualPack→ModelPath` 由用例钉住。③ **探针**：`GreyboxArena --weapon-chain-probe` 实测 `weaponModels=5 projectileModels=11 damage=5 modelPath=res://assets/models/proj_bullet_small.glb ok=True`；`--model-probe` 仍为 `actors=5 models=5 weaponViews=5 fallback=0 ok=True`。④ **探针抓到真 bug**：`ProjectileContract.ObjectDefId` 是 Objects 槽位号不是哈希（与 `EffectContract` 相反），照抄 effect 写法会让外观注册全落空（子弹静默回退箭头）；改用 `DefId` 解析，遗留语义不一致与内容工厂路径审计登记为 T151。build 0/0、test **814/814**、守卫 errors=0。详见 §54.9 | `scripts/skill/FireProjectileSkill.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tools/art/normalize_models.py`、`tools/data_pipeline/gen_combat_xlsx.py`、`data/excel/combat.xlsx`、`tests/Combat/ProjectileVisibilityTests.cs`、`tests/Content/Data/VisualPackModelWiringTests.cs`、`tests/Content/Data/CombatContentParityTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-02 | v126 | **词条运行期折叠 + DamageMul 接线（T145）** | 词条从「数据表」接进运行期：① 新增 `scripts/core/Actors/AffixStatView.cs`——`AffixEntry(StatId, Delta)`、`AffixStatView`（`Get` 在原视图上线性叠加，`Has` 取并集，`GetLayerValue` 委托）、`AffixFold.Apply`（空输入返回 inner 本身，不包一层）。② `StatSnapshotTable` 记住每个实体的原始 `StatPackageIds`，新增 per-entity 词条列表与 `GrantAffixes`；授予时**从原始包重 Compose** 再叠加全部词条，同步 `_views`/`_viewsByActorId`，因此 `SessionSkillContext.StatsOf` 立刻可见。③ `CharacterSession` 暴露 `ProgressionContent`（可空注入）与 `GrantAffixesById`（未注入/未知 id 抛中文异常，不静默跳过）。④ **修死属性**：`StatId.DamageMul` 此前零运行期读取方；`FireProjectileSkill` 与 `MeleeArcSystem` 现在显式乘它（默认 1.0，无词条时行为不变）。**A/B 证据**：集成用例读运行期 `DamageProfile.Amount`，删掉 `damage *= casterStats?.Get(StatId.DamageMul) ?? 1f;` 后期望 12 / 实际 10 变红，还原后 819/819 全绿。契约同步：运行期容器是 `StatSnapshotTable` 的列表而非 ECS 组件（避免原型迁移）。 | `scripts/core/Actors/AffixStatView.cs`、`scripts/host/CharacterSession.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/combat/MeleeArcSystem.cs`、`tests/Content/AffixFoldTests.cs`、`tests/Combat/AffixDamageIntegrationTests.cs`、`tests/Combat/CombatChainRig.cs`、`docs/architecture/CONTENT_LAYERS.md`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v125 | **分层内容模型定稿：词条 → 四系统（T143）** | 用户判定「目标太过未来，需要化繁为简」，并裁定删除范围「全砍」。新增 `docs/architecture/CONTENT_LAYERS.md` 作为唯一真源：① **词条（Affix）= `(StatId, +Value)` 是唯一原子效果**，`Value` 永远是增量，`*Mul` 属性基底 1.0；② 四个系统只是词条的具名组装——局外人物复用 `VariantAssembly`（加 `Affixes` / `StartingEquipment` 两列），遗物/升级/装备进新的 `data/excel/progression.xlsx`；③ 运行期 `Final = Base + Σ激活词条增量`，复用现有加法折叠，只有一个 `AffixStack` 组件；④ 删除清单：`ValueRef` 规则值（T147）、`ObjectCapability` 能力位 + 熔炉/配方/簇/位矩阵（T148）、`StatLayer` 三个空层、`VariantAssembly.Weapon`/`SkillLoads.WeaponId` 两条并行入口（T145）。迁移顺序 T144–T149 已写进看板与本文 §8，每步保持 build 0/0、test 全绿、守卫 0 error。 | `docs/architecture/CONTENT_LAYERS.md`、`AGENTS.md`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-02 | v122 | **瞄准探针口径 + 技能子弹内容槽位（T120 修复）** | ① `AimRaycast.TryGetAimPoint` 命中后返回胶囊轴中点（躯干中心），不再返回射线擦过的顶部/边缘 —— 俯视射线常擦头顶，旧实现会把地面目标瞄高、长射程下弹道抬头。② `--aim-ray-probe` 统计改为按 `LaunchDirection.Y > 0.25` 区分空中/地面弹，不再依赖「切换阶段时哪些子弹还在飞」的时序。③ **真实玩法 bug**：`FireProjectileSkill` 把 `ContentSlot` 放进组件清单却从未写值，默认全 0 被 `TryContractOf` 当成合法槽位 0（`arrow_202`），每发技能子弹寿终额外派生一枚 `bullet_201` 追踪箭；修为显式写 `NoSlot/NoSlot/None` 哨兵，并新增 `SkillBullet_ExplicitlyHasNoContentContract` 钉住。实测 `sky hpDrop=42.46 bulletMaxY=16.46 ok=True` / `ground hpDrop=50.95 bulletMaxY=0.90 ok=True`、`RayGrazesHead_AimsAtCapsuleCenter` 通过；build 0/0、test 780/780、守卫 errors=0。详见 §59.3/§59.8 |
| 2026-12-02 | v121 | **预设显示层：id→中文 + 悬浮数值（T122）** | 用户「下拉全是英文，完全不明所以。需要描述！鼠标放上去需要悬浮窗显示数值」。① 新增 `config/preset_display.json`：49 个 StatId、层/槽位/技能类型、14 个枚举族中文；作为 id→中文的唯一映射文件。② 新增 `display.py`：`row_meta` 派生「<owner中文> 的<层中文>数值包」「技能包（N 条）」；details 覆盖数值包逐属性、技能包逐槽位、武器/子弹/物件/外观/标签/特效/装配；Characters 追加 7 个基本字段 + BasePackage 的 22 条数值；`enum_meta("StatId")` 返回中文对象。③ `server.py`：每 Sheet 加 `rowMeta`，fk/enum 列加 `optionMeta`（统一 `{label,description,details}`）。④ UI：原生 `<select>` 换成自定义 combobox（中文标签 + id 小字、>12 项过滤、键盘导航、选项悬浮复用 `#hover-card`）；格子显示中文 + 原值，悬浮显示 details 两列表格。**验证**：`--selftest` 六项全绿（新增 `display=ok`）；headless DOM 人物页 77 个 `data-meta` 格子、`data-label` 含「基础数值包/玩家/玩家方」；API `player_base` details 22 条、人物行 29 条；build 0/0、test 778/778、守卫 errors=0。 |
| 2026-12-02 | v120 | **预设编辑器交付：启动/发布/白名单（T117）** | ① `start.sh` 默认 `--host 0.0.0.0`（实测 Windows Chrome 访问 WSL 的 127.0.0.1 不通、0.0.0.0 可以）；README 写明启动、五页签覆盖与数据生效链路。② `publish_and_build.sh`：预检后新增数据闸门（`validate_content_xlsx.py` → `gen_content_json.py`，失败 exit 5，并校验两份生成物存在）；Windows 拉取成功且 HEAD 一致后，把 `data/generated/*.json` 同步到 Windows 检出再编译（Windows 无 openpyxl，不能就地生成）。末行 `[publish] ok commit=… windows=… build=ok` 不变。③ `AGENTS.md` §0/§4/§5/§9/§10 登记编辑器；`config/architecture-rules.json` 的 ignore 增加 `tools/preset_editor/**`。④ `PRESET_EDITOR.md` 补启动/工作流/已验证范围/非目标（l10n、增删行、tile 颜色调色板兜底、运行期行号）。**验证**：编辑器 `--selftest` 五项全绿；build 0/0、test 770/770、守卫 errors=0；`publish_and_build.sh` 末行证据见任务回报。 |
| 2026-12-02 | v119 | **瞄准射线与三维弹道（T118–T120）** | 用户「鼠标代表的不能只是射击方向…天空的敌人完全攻击不到」。① 新增 `Game.Combat.AimRaycast`：相机射线 × 竖直受击胶囊（复用 `HitGeometry`），返回胶囊轴上的瞄准点与射线参数。② `CursorAimInputSource` 在平面求交前先调目标探针；宿主 `CharacterSession` 用 `Query<IncomingDamage,Hurtbox,Team,Transform3>` 取最近的敌对、非无敌胶囊并写进 `AimTarget.Point`；未命中敌人时把地面点抬到射手躯干高度。③ `AimTarget` 新增 `PointIsTarget`；`AimAtCursorSystem` 不再压平 `Point.Y`（Direction 只取水平分量）；`FireProjectileSkill` 用「枪口→Point」三维方向。④ 训练房新增高空假人（`--sky-dummy`）与 `--aim-ray-probe`：实测 `sky hpDrop=42.46 bulletMaxY=16.46 ok=True` / `ground hpDrop=50.95 bulletMaxY=0.90 ok=True`。build 0/0、test 778/778、守卫 errors=0。详见 §59 |
| 2026-12-02 | v118 | **场景外观编辑：tile_catalog 递归表单（T116）** | ① `scene.py` 新增 `load_tile_form()`：递归摊平 `rules/propRules/models`，对象→字段、数组→卡片，路径 `rules[0].models[0].color`；10 组/117 字段，不手写字段清单。② `apply_tile_edits`：路径解析支持 `a.b[0].c[1].d`；颜色强制 `#RRGGBB/#RRGGBBAA` 并大写；数值非负（`variant=-1` 例外）；`_` 说明字段与 `schemaVersion` 只读；原子写。③ `/api/save` 支持 `tileEdits`，固定顺序 场景→地块→xlsx，任意后续失败还原前面已写文件。④ UI：场景页 tile_catalog 由 `<pre>` 只读改为递归表单，颜色用文本框（兼容 8 位 alpha）。**验证**：`--selftest` 五项全绿（新增 `tiles=ok`）；改 Floor 模型 `height` 0.06→0.3 后 headless `buckets` 13→21、随后逐字节还原；非法颜色 `red` 返回中文错误且 sha256 不变；build 0/0、test 770/770、守卫 errors=0。**边界**：正式场景的 tile **颜色**由 `RoomStyleTilePalette` 注入兜底，编辑器改 color 只影响无调色板注入的路径；height/sunken/weight 与 propRules 仍然生效。 |
| 2026-12-02 | v117 | **combat 运行期改读生成物，删除静态镜像（T115）** | ① `CombatContentTable.Build()`：`GeneratedContentSet.Load(DefaultDirectory())` → `RequireSheet("combat", Tags/Objects/Weapons/Projectiles/Effects)` → `ContentBinder.BuildFrom`；新增 `Build(GeneratedContentSet)` 供测试显式指定；保留字符串行 `Table` 重载给测试。② 删除 `CombatContentTableData.cs`（239 行），全仓 0 残留引用；`scripts/host/CharacterSession.cs` 注释同步。③ 行号语义变更：生成物按整行排序落盘，`ContentRow.RowNumber` 只对应生成物行序；真实 Excel 单元格定位由编辑器/`validate_content_xlsx.py` 负责（已写进类注释）。④ parity 用例重写：列清单严格相等 + 行按多重集比较（空→""、数值按 double "R" 归一、布尔归一），绑定结果按 `Id` 对齐（不再按索引，生成物排序与 xlsx 行序不同）。**验证**：build 0/0、test **770/770**、守卫 errors=0、编辑器 `--selftest` 四项全绿；A/B 改 `smg_102.BaseDamage` 6→26 → headless `GreyboxArena --monster-combat-probe` 的 `damageSum` 15.28→44.15，随后逐字节还原。 |
| 2026-12-02 | v116 | **地牢生成参数数据化 + 场景页（T114）** | ① 新增 `config/dungeon_generation.json`：`scene`（默认 96 格 / 50% 融合率）、`rolls`（17 个左闭右开区间）、`fixed`（8 项）、`map`（5 项）、`props`（3 项）；数值与旧 C# 常量逐项一致。② 新增零 Godot 的 `DungeonGenerationRules`：`System.Text.Json` 解析，缺字段/类型错抛中文异常并带 JSON 路径；`Validate` 检查区间/范围。③ `DungeonGenerationPreset.For` 改为 4 参并删除旧重载，17 次 `NextInt` 的调用顺序原样保留；`DungeonGameScene`/`DungeonMap2DPanel` 从 `res://config/dungeon_generation.json` 装载，删除 `SceneSizeDefault/FusePercentDefault` 常量；headless 打印追加 `roomRange=[min,max)`。④ 预设编辑器新增 `scene.py`：把 JSON 摊平成 5 个 section/52 字段，保存为原子写（失败还原），`--selftest` 追加 `scene=ok`。**验证**：build 0/0、test **770/770**（新增 3 例）、守卫 errors=0；经场景 API 把 `RoomCountTarget.max` 11→7 后 headless `roomRange=[6,11)`→`[6,7)`，随后还原。 |
| 2026-12-02 | v115 | **预设编辑器类型控件 + 结构化校验错误（T113）** | ① 新增 `schema_rules.py`：`FOREIGN_KEYS`（20+ 条单值外键映射）、`LIST_REFS`（`Objects.Tags/StatPacks` 是逗号列表，保持文本框 + datalist）、`COLOR_COLUMNS`（`VisualPacks.TintHex`）；`load_enum_domains()` 用 `ast` 从校验器读 `ENUMS`，失败回退空域，**不产生第二份手抄清单**。② `/api/model` 每列带 `editor/options/targets`，外键选项来自目标列现有值；`bool/enum/fk` 渲染 `<select>`，颜色渲染取色器 + 清空，数字/文本保持输入框。③ `parse_validation_errors` 把 `[错误] file/Sheet 第N行X列（Id.Field）: msg` 解析成结构化 `errors`，页面渲染可点击列表，点击切页签/来源并滚动高亮目标行。**实测**：selftest 三项全绿；API `ActorKind=[Player,Monster,Elite,Boss,Summon,Destructible]`、`BasePackage.editor=fk`、`TintHex.editor=color`；非法保存返回 `errors[0]={sheet:Characters,row:6,column:F,field:BasePackage}` 且 `git diff data/excel` 为空；headless DOM 行 6 控件序列与预期一致。 |
| 2026-12-02 | v114 | **怪物战斗链路探针：AI 瞄准落成 AimTarget + 站位数值（T109）** | 用户「怪物预设工作正确：怪物-武器-开火-正确伤害链路」。① **根因1**：`ActorIntentSystem` 只把 AI 瞄准写进 `ActorIntent`，而 `FireProjectileSkill` 与 `MoveAimSystem` 读的是 `AimTarget.Direction`；怪物的 AimTarget 停在出生默认 +Z，于是「开火了但所有子弹朝 +Z 飞、玩家一滴血不掉」。修：AI 有非零瞄准意图时把归一化方向写进同一 `AimTarget`（`HasTarget=false`，AimAtCursor 不重算），转向与弹道共用唯一组件。② **根因2**：五个怪物 Base 数值包从未配 `PreferredRange` / `SeparationRadius`（读出 0）→ 怪物走到玩家脚下叠成一堆、朝正上方开枪。补数据（goblin 1.3/0.8、archer 7/0.8、ogre 1.8/1.4、slime 5/0.9、slime_bomb 6/0.9；xlsx + 内置镜像同步）。③ 新增 `--monster-combat-probe`：逐帧采样敌方子弹的 DamageProfile 快照，核对「原始伤害 × 暴击 × 恒定减伤 = 玩家实际掉血」、双向掉血、武器视图与 HP 记账。实测 `monsters=4 armedMonsters=4 weaponViews=5 enemyShots=7 rangedShooters=2 damageMatched=3 ratioSpread=0.0000 damageMatchesContract=True playerHpDrop=15.28 damageSum=15.28 hpAccounting=True monsterHpDrop=96.60 monsterHits=13 ok=True`。build 0/0、test 767/767、守卫 errors=0；校验器 6820 项 exit 0。详见 §14.12.8 |
| 2026-12-02 | v113 | **预设编辑器五页签 UI（T112）** | ① `static/index.html/app.js/style.css`：顶栏五页签（人物/场景/怪物/武器/子弹，顺序与用户口径一致）、左侧来源表列表（Sheet + 行数）、右侧全列网格；列头取第 3 行中文名、副标题为第 2 行类型、`title` 为第 4 行备注；点击单元格就地编辑，数字列用 number 输入，脏值黄底 + 顶栏计数，改回原值自动消除；搜索按任意列子串过滤。② 保存：POST `/api/save` → 成功刷新模型并显示 `OK:`；校验失败显示后端中文错误（磁盘已还原）且保留脏值。③ `server.py` 加保存互斥锁 + `Cache-Control: no-store`；场景页只读展示 `tile_catalog.json`。**实测**：selftest 三项全绿；headless Chrome DOM `tabs=人物/场景/怪物/武器/子弹`、默认表 13 列；HTTP 合法编辑 `OK: 6740 项检查通过` 且 `git diff` 仅目标文件，非法编辑返回 `[错误] ... BasePackage` 并还原。 |
| 2026-12-02 | v112 | **预设编辑器底座（T111）** | 新增 `tools/preset_editor/`（纯 Python + openpyxl，本地网页）与 `PRESET_EDITOR.md` 设计稿。① `model.py` 按 4 行表头（字段名/类型/中文名/备注）解析 characters 10 + combat 8 共 18 张表，行身份=Excel 物理行号；② `save_atomic`：备份→写单元格→`validate_content_xlsx.py`→`gen_content_json.py`，任一失败按字节还原（含 data/generated）；③ `categories.py` 五页签映射，`coverage()` 钉住 18 张表无死角；④ `server.py` 提供 `/api/model`、`/api/save`、`--selftest`。实跑：自检三项全绿、HTTP `/api/model` 返回 18 表 （Characters 12 列 / Objects 15 列）；selftest 后 `git diff data/excel` 为空、generated JSON sha256 与主检出一致。**未做**：五页签 UI（T112）、combat 静态镜像（T115）。 |
| 2026-12-02 | v111 | **灰盒恢复四怪 + 怪物动画端到端探针（T108）** | 用户「优化怪物视觉效果」。① 灰盒 `SpawnDummy` 恢复四只怪（`goblin_grunt` / `goblin_archer` / `slime_401` / `ogre_brute`），走同一 `ActorSpawnRequest` 路径；`ExpectedActors=5`、自检 `monsters=4/4`。② 新增 `--monster-anim-probe`：每个怪物条目解析到 ≥4 个片段、`played>0`、至少一只真的播到 Attack 映射片段且在走/跑；实测 `monsters=4 models=5 mappedOk=4 played=109 attackClipSeen=True moveClipSeen=True ok=True`。③ 恢复怪物后两个既有夹具先失效后修好：`--hit-flash-probe` 把目标 AI 停住、速度清零、击退抗性 0、无敌帧 0 并每帧重瞄（`hits=9 flashViews=1 drift=0.163 away=True ok=True`）；灰盒自检角色数改用 ECS 视图槽计数（子弹视图有一帧滞后）。build 0/0、test 767/767、守卫 errors=0。详见 §14.12.7 |
| 2026-12-02 | v110 | **带动画怪物资源接入：分段片段匹配 + 海盗包怪物模型（T107）** | 用户「接入带动画的怪物资源」。① `AnimationClipMap.Resolve` 新增第三档「按 `\|` 分段全等」：海盗包片段名是 `…\|Death\|CharacterArmature\|Dea`，片段名在中间且尾部被截断，旧的全等/后缀匹配一个都接不上（静默降级为不播动画）；校验器同规则并列出分段候选名。② 四个怪物外观包改指带动画模型：哥布林→Skeleton、食人魔→Pirate Captain、两种史莱姆→Sharky/Mako，`AnimClips` 六态全映射；`normalize_models.py` 新增 4 个 MANIFEST 条目。③ 归一化对 actor 删除源模型自带的 `Weapon_*` 烘焙武器网格：避免与运行期武器模型重叠，并修掉 Skeleton 回读 1.3669 / 目标 1.2 的身高口径漂移。**验证**：Blender 17/17 通过；校验器 6740 项 exit 0；build 0/0、test 767/767（新增 1 例）。详见 §54.5 / §55.2 / §55.6 |---|
| 2026-12-02 | v109 | **3D 命中几何：扫掠球 × 竖直胶囊 + 躯干出生高度（T103–T105）** | 用户指出「视觉受击面积应是人物宽高，但子弹贴地导致只有胶囊底面可命中」。① 新增零 Godot `HitGeometry`（胶囊轴 = 脚底+R → 脚底+H−R；球-胶囊 / 扫掠球-胶囊 / 线段最近点）；`HitDetectionSystem` 改为扫掠球 × 竖直胶囊，删除下移半身的 ±Height/2 竖直门；② `ProjectileMotion.PreviousPosition` 由推进系统积分前写入，扫掠覆盖高速子弹穿隧；③ 子弹出生点抬到射手躯干 `脚底 + Hurtbox.Height/2`；④ 近战高度门改区间重叠；⑤ 命中记录写接触点，为爆头保留高度。build 0/0、test 766/766（新增 9 例）、守卫 errors=0；灰盒 `--hit-flash-probe` `hits=8 drift=0.416 away=True ok=True`。详见 §26.14。 |
| 2026-12-02 | v108 | **T98 复查：击退方向翻转（人验「越打离我越近」）** | 推离方向原先取「目标 − 子弹当前坐标」；子弹单帧位移 0.42m 与命中半径约 0.4m 同量级，下一帧常已越过目标，位置差方向翻转。改为优先 `ProjectileMotion.LaunchDirection`（枪口 → 目标），无弹道/零方向才退回位置差，Y 压平。探针新增 `away=True`（位移必须远离玩家）+ 回归用例 `Knockback_PushesAlongLaunchDirection_EvenIfProjectileOvershoots`。实测 `--hit-flash-probe` 灰盒 `hits=8 drift=0.496 away=True ok=True` / 训练房 `hits=9 drift=0.562 away=True ok=True`；build 0/0、test 757/757、守卫 errors=0。 |
| 2026-12-02 | v107 | **击退冲量公式：5 个输入联动 + 一次命中只推一次（T97–T98）** | 用户「击退距离应该要和武器的击退，怪物的击退抗性，怪物当时的移速，武器的伤害，暴击联动在一起」。新增 `KnockbackFormula.Impulse` = 武器击退 × (1−抵抗) × (实际伤害/武器基伤) × (暴击 ? 倍率 : 1)；`IncomingDamageSystem` 用 `velocity += push × 冲量`（动量叠加），新增 `KnockbackConsumedStep` 去重（穿透弹不再每帧推）；假人抗性夹具 0.75。实测灰盒/训练房 `--hit-flash-probe` `hits=9 drift=0.521/0.454 ok=True`、`--walk` `dummyDrift=0.05m`；build 0/0、test 756/756、守卫 errors=0。详见 §26.13。 |
| 2026-12-02 | v106 | **T100/T101 飘字重叠可读性 + 命中体积调试视图** | 用户报「重叠是我要的效果，但重叠处糊在一起」+「显示碰撞包围盒范围，醒目一点」。① 飘字：连续命中同点同轨迹、所有 `Label3D` 共用同一 `RenderPriority`，黑描边互相穿插成块；改为黄金角扇形错位（`DamageNumberStaggerMeters` 默认 0.45m）+ 每条唯一 `RenderPriority`（`100 + id%24`，图标 +1，≤127）。② 新增 `HurtboxDebugView`：角色亮绿胶囊（脚底→头顶）、子弹橙红小球，Unshaded + NoDepthTest + `RenderPriority=127` 穿透模型，`G` 键切换；`--hurtbox-debug-probe` 实测 `tracked=2 capsules=2 ok=True`（并从 200 越界报错修正到 127）。build 0/0、test 754/754、守卫 errors=0。改动：`DamageNumberLayer.cs`、`GameViewOptions.cs`、`HurtboxDebugView.cs`（新建）、`TrainingRoomScene.cs`、本文档、`BOARD.md`。 |
| 2026-12-02 | v105 | **T94/T95 训练假人连续受击 + LoL 风格暴击图标** | 用户报「攻速 10 发/秒，假人一秒只受一次伤害，其他子弹穿过去」+「假人血量太少」+「暴击要用 LoL 的图标」。① **吞子弹根因**：假人的 `Equipment` 层是差量层，原来写 `HurtInvulnTime: 0f` 是空操作 → 仍继承英雄 0.6s 无敌帧，命中检测把无敌目标整排除、子弹穿透；改为按 `Compose(Base+Growth)` 基值求差量（无敌帧取负、血量取目标差、击退抗性取 1 的差），假人血量 100000。`--hit-flash-probe` 90 帧命中 **3 → 9**、`drift=0.000`、假人存活。② 暴击图标换成程序化 LoL 风格 12 齿爆裂星芒（白热核心 → 橙 → 深红 + 深色描边，128px），`DamageNumberCritIconColor` 默认白色以使用贴图原色。`--damage-number-probe` `fromDamage=10 icons=2 ok=True`；build 0/0、test 736/736、守卫 errors=0。 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/view/DamageNumberLayer.cs`、`scripts/host/GameViewOptions.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v104 | **T93 伤害飘字重做：对象池 + 可读性/手感** | 用户判「没有池化」「根本看不清」。① **池化**：`DamageNumberLayer` 在 `Initialize` 预创建 32 条完整节点（根/`Label3D`/`Sprite3D`），运行时只做赋值，结束只隐藏归还；池空回收最旧一条。② **可读性**：字号 96px × 像素 0.007 = 基准 0.672m（14m 正交视野约 4.8%，1080p 约 52px），`SystemFont` 粗体（Arial Black/Impact/Arial 回退）+ 20px 黑描边。③ **映射压缩**：`clamp(sqrt(伤害/参考伤害), 0.5, 10)`——线性会让 120 伤害暴击（6×1.5）糊满屏幕。④ **动画**：0.35×→1.45×（前 11%）→1.0×（25% 前回落），70% 后收缩到 0.35× 并 alpha→0；上飘 1.6m + 随机方向水平漂移 0.45m + ±10° 滚转（含 2° 摆动）。⑤ **暴击图标**：程序化 4 角星加粗，尺寸 = 字高×0.75、间距 ×0.06、金黄、局部 +Z 0.02 抬到数字前方。⑥ **探针**：两波预览强制复用，新增 `pool/allocated/reused/peakLive/labelHeight/alphaFade/driftMax` 判据；新增 `--damage-number-shot=<png>` 渲染截图。⑦ **顺带修**：`TickFeedbackProbe` 与 `TickDamageNumberProbe` 补 `ForceAimDirection`（外层瞄准源在 headless 下覆盖内层，导致两类探针长期 `fromDamage=0`）。实测 `[DamageNumberProbe] … pool=32 allocated=32 reused=9 labelHeight=3.55 ok=True`、`[FeedbackProbe] … ok=True`；build 0/0、test **736/736**、守卫 errors=0 |
| 2026-12-01 | v103 | **T91 正交相机下的天空盒伪地平线（灰盒/训练房 → 纯色背景）** | 用户报「场景在世界坐标系是竖着的……天空盒地平线在屏幕正中间」。① **结论**：世界与相机都没错——地面在 XZ 平面、相机是正交俯视（headless DebugPanel `pitch=60 camPitch=-60 distance=12 ortho=14`）；错的是背景。② **根因**：灰盒/训练房 `Environment` 用 `ProceduralSkyMaterial`（`background_mode = 2`），正交投影的平行视线让天空方向反投影落在「垂直于视线」的平面里，世界 y=0 恒映射到屏幕水平中线 → 假地平线永远在屏幕正中，与俯角无关；透视图不会有。③ **修法**：两个场景 `background_mode = 1`（Color）+ `background_color = Color(0.3, 0.33, 0.38, 1)`，`sky` 资源保留给 `ambient_light_source = 3` 取环境光。④ **判据**：`rg "background_mode = 2" scenes/` 零命中；headless 自检 `actors=2/2 monsters=1/1`；人验屏幕中线无地平线。**验证**：build 0/0、test 735/735、守卫 errors=0（50 条既有 GS005 warning）。| `scenes/debug/GreyboxArena.tscn`、`scenes/debug/TrainingRoom.tscn`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v102 | **T89 追加：训练假人钉死不退（人验「击退这么夸张」）** | 根因不是击退算错：假人复用主角数值包 `KnockbackResist=0.35`，手枪 `Knockback=5` → 每发 `5×(1-0.35)=3.25 m/s` 冲量；原先 AI 会走回来掩蔽，站桩后位移累计（`--walk` 14 发 `dummyDrift=6.12m`）。修法：`RegisterDummyVariant` 注册假人专属 `Equipment` 层数值包 `test_dummy_equipment`（`KnockbackResist` 差量 1.0 → 折叠后 >1，`IncomingDamageSystem` 直接免疫；`HurtInvulnTime`/`HitFlashDuration` 差量 0 保持不变），`ActorDefinition` 与变体 `equipmentPackageId` 同步；`--hit-flash-probe` 新增 `drift` 断言（`<0.05m` 才 ok）。**验证**：`[HitFlashProbe] done hits=3 damage=3 flashViews=1 drift=0.000 ok=True`（灰盒与研究房）、`--walk` `dummyDrift=0.00m`；build 0/0、test 735/735、守卫 errors=0。 | `scripts/host/debug/TrainingRoomScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v101 | **T88–T89 灰盒回到「一人物一假人」+ 假人受击效果** | 用户「改造当前灰盒。只保留一个人物，一个假人（带受击效果）」。① **场景**：`GreyboxArenaScene.SpawnDummy` 删掉 4 怪列表与落点，直接 `return base.SpawnDummy(content)`；`ExpectedActors` 5→2，自检 `monsters==4`→`==1`。② **假人真站桩**：`RegisterDummyVariant` 此前复用英雄技能包 + `ControlScheme.Ai`，`CharacterContentSet` 从技能包左键槽反推出 `pistol_basic`，AI 让它追玩家并开枪（实测 `dummyDrift=10.23m`、敌方子弹连发）；改为注册**专属空技能包** `SkillLoadout(DummyVariantId)`（`Resolve` 外键校验要求有行）+ `ControlScheme.Script`（`NullIntentSource`），定义与变体 loadout 同步，假人不再被推导出武器、不再受 AI 驱动，只保留受击闪白/击退。③ **两处假绿**：`CountActorGuests` 把 `Views` 根下的 `ProjectileDespawnFx` 池也当角色视图（恒多 1），按类型排除；`--hit-flash-probe` 只写 `ForceAimAndPrimary`，弹道优先读 `AimTarget.Point`（鼠标世界点）→ headless 永远打偏，`CursorAimInputSource.ForceAimDirection` 现在同时沿强制方向合成世界点并回调 `WorldPointChanged`，内外两层瞄准一致。**验证**：build 0/0、test **735/735**、守卫 errors=0；灰盒自检 `actors=2/2 monsters=1/1`；`GreyboxArena --hit-flash-probe` `hits=2 damage=2 flashViews=1 ok=True`、`TrainingRoom --hit-flash-probe` `hits=1 damage=1 flashViews=1 ok=True`。 | `scripts/host/debug/GreyboxArenaScene.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/view/CursorAimInputSource.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v100 | **T81/T82 伤害飘字：样式映射（纯逻辑）+ 弹性动画视图 + `--damage-number-probe`** | 用户「伤害飘字：黑描边 / 随伤害 50%~1000% / 随属性变色 / 暴击红色×1.5+图标 / 弹性上飘 / 随机旋转与偏移」。① **规则层**（零 Godot `Game.Core.Feedback.DamageNumberStyles`）：`clamp(伤害/参考伤害, 0.5, 10)`；`TypeColorsByDamageType[(int)Type]`，缺项或 `None` 走留桩色；暴击 = 档位×1.5（不二次夹）+ 暴击红 + `ShowCritIcon`。② **视图层** `DamageNumberLayer`：订阅 `DamageApplied`，锚点 = 目标 `Transform3 + Hurtbox.Height + 头顶偏移`；根 `Node3D` 负责朝向相机，子 `Label3D` 负责缩放——**刻意不用 `Label3D.Billboard`**（渲染期替换基向量会静默吃掉 `Scale`）。动画：0~55% 阻尼弹簧 `1-exp(-5u)cos(10u)`（过冲约 1.3），55%~70% 保持，70%~100% 收到 0.25 + alpha→0，全程 easeOutCubic 上飘；随机 ±8° 滚转与 ±0.18m 水平偏移。③ **参数** 全部进 `GameViewOptions`「伤害飘字」组（17 项）。④ **探针** `--damage-number-probe`：真实开火 + 4 条确定性预览（10 动能 / 20 能量 / 60 火焰 / 120 暴击），3s 读回 `spawned/fromDamage/crits/icons/outlined/maxScale/rollMax/offsetMax/riseMax/shrank/critStyle/colors/live`；实测 `ok=True`，A/B 临时摘订阅 → `fromDamage=0 ok=False`（exit 1）。build 0/0、test **735/735**、守卫 errors=0 |
| 2026-12-01 | v99 | **T85 动画过渡：状态切换交叉淡入 + 探针断言** | 用户「尝试接入动画混合/过渡」。① `GameViewOptions.AnimBlendSeconds`（默认 0.12s，`Range 0..1`，`.tres` 可覆盖，0 = 硬切）；② `ActorAnimationDirector.PlayClip` 改为 `Play(clip, customBlend)`：首次播放不计入，从已有片段切到另一片段且 blend>0 时记一次 `BlendTransitionCount`，`LastBlendSeconds` 记录实际用量；③ `--anim-probe` 新增 `blend=` / `blends=` 字段并计入 `ok`。**验证**：`[AnimProbe] … played=26 blend=0.12 blends=24 runClip=True attackClip=True … ok=True`；**A/B**：`AnimBlendSecondsDefault` 置 0 → `blend=0.00 blends=0 ok=False`（片段仍播，只有混合消失）；build 0/0、test 735/735、守卫 errors=0。**如实登记**：只做交叉淡入；连续移动混合（AnimationTree BlendSpace1D）登记为 T86，未实现。 | `scripts/host/GameViewOptions.cs`、`scripts/host/view/ActorAnimationDirector.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v98 | **T79 动画端到端探针：`--anim-probe` 断言引擎片段真的被播 + 修样式槽位取错** | ① `ActorAnimationDirector` 新增 `HasPlayerOf/ClipCountOf/ResolvedClipOf`；② `--anim-probe` 分两阶段：前 0.75s 强制前进（期望 `Run` 映射片段）、之后强制开火（期望 `Attack` 映射片段），判据 `hasPlayer && clips>0 && mapped>=5 && played && statesOk && runClipSeen && attackClipSeen`；③ **修真实接线 bug**：片段映射原来用 `View.Slot`（视图池租用号）去 `TryGetStyle`，而外观注册表以 `ViewAppearance.VisualSlotIndex` 为键 → 永远 miss、`mapped=0`；改为读 `ViewAppearance.VisualSlotIndex` 并在外观变化时使缓存失效。**验证**：`[AnimProbe] players=1 clips=18 mapped=6 played=27 runClip=True attackClip=True clip=…|Idle_Atta idle=2 walk=2 run=2 attack=1 hurt=1 dead=0 player=Attack ok=True`（exit 0）；**A/B**：清空 `AnimClips` → `mapped=0 played=0 runClip=False ok=False` 而状态计数仍有值；build 0/0、test 728/728、守卫 errors=0。 | `scripts/host/view/ActorAnimationDirector.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v96 | **T76 近战命中断链修复：判定改由 `WeaponState` 阶段驱动** | 用户报「当前的近战，似乎碰撞处理有问题。我打不到别人，boss 也达不到我」。① **复现**：`--melee-probe`（Q 切 `club_401` → 钉到敌人 1.5m 正前方 → 按住左键）在 main 上输出 `meleeSwings=0 meleeHits=0 swingSeen=True activeFrames=10`，敌人血量不变。② **根因**：判定触发依赖两个互不相关的时序——`SkillCastSystem` 在「按下左键那一渲染帧」置 `SkillState.MeleeCastPending=true`，而 `WeaponTriggerSystem` 要等前摇（大棒 `WindupTime=0.35s`）走完才进 `AttackPhase.Active`；`MeleeArcSystem` 每个固定步看到「标志在、阶段还不是 Active」就按过期清掉，0.35s 后窗口打开时技能已在冷却（`FireInterval`）不会重新置位 → **前摇 > 0 的近战武器永远 0 次判定**。玩家与怪物（`AiIntentSource` 同样按 `PrimaryAttack`）走完全相同的路径，所以双方都打不到人。③ **修法（系统层，不加标志）**：删除 `SkillState.MeleeCastPending` 整个概念（字段/写入/读取/过期清理/测试引用），`MeleeArcSystem` 攻击者查询收窄为 `WeaponState, Transform3, Team`，触发条件改为 `Delivery==Melee && Phase==Active && !MeleeHitDone`；`MeleeHitDone` 由 `WeaponTriggerSystem.EnterActive` 每个判定窗口清零，语义是「这个窗口还没结算过」——判定窗口本身就是系统状态，不需要额外的施放事件。④ **回归用例**：`EnteringActiveWindow_AlwaysSwingsOnce_EvenWithoutAnyCastEvent` 复现真实时序（Recovery 不命中 → 进入 Active 恰好命中一次且 `MeleeHitDone=true` → 同一窗口不重复）。**验证**：build 0/0、test **716/716**、守卫 errors=0；`--melee-probe` 修复后 `hpBefore=130.0 hpAfter=107.3 damage=22.7 meleeSwings=1 meleeHits=1 ok=True`。**如实登记**：怪物→玩家方向走同一系统、由探针的同一判据驱动，未单独加怪物攻击探针；`--melee-probe` 仍以玩家侧为验收对象。| `scripts/combat/MeleeArcSystem.cs`、`scripts/skill/SkillCastSystem.cs`、`scripts/actor/ActorComponents.cs`、`scripts/combat/CombatPipelinePlan.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/MeleeArcTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v97 | **T78 动画系统：预设 → 状态机 → 显示（六状态 + `AnimClips` 数据通路）** | 用户「需要的是预设→动画系统→显示 的这一套系统……抽象出 idle walk run attack hurt dead，给这些状态设置动画，状态机自行工作」。① 状态词汇表扩为六状态（`Idle/Walk/Run/Attack/Hurt/Dead`），优先级 `Dead>Hurt>Attack>Run>Walk>Idle`；走/跑阈值拆成 `AnimWalkSpeedThreshold`(0.05) / `AnimRunSpeedThreshold`(2.0)，都是 `.tres` 可覆盖的表现参数。② 新增零 Godot 的 `AnimationClipMap`：解析 `VisualPacks.AnimClips` 的 `state=clip` 文本，按「全等 / `\|clip` 后缀」在引擎片段列表里解析，空映射回退状态同名；循环策略 `Idle/Walk/Run` 循环、其余一次。③ 数据通路：`CharacterVisualPack` / `VisualPackSpec` 新增 `AnimClips`；`ActorViewStyle` 携带 `AnimationClipMap`；`ActorAnimationDirector` 删除硬编码片段名，按外观包解析并缓存（视图节点重建自动重解析），播放时写 `Animation.LoopMode`；新增 `CurrentClipOf/ResolvedStateCount/ResolvedEntityCount`。④ Excel：`combat.xlsx` 的 `vp_hero_humanoid` 与 `characters.xlsx` 5 个英雄变体包填 `idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death`（`Idle_Attack` 在 glb 里实际被截断为 `Idle_Atta`）。⑤ 校验器新增「映射片段必须真实存在于该 glb」检查（A/B：`Idle_Attack` → exit 1 并列出可用片段）。**验证**：校验 6733 项 exit 0、build 0/0、test 729/729（新增 19 例）、守卫 errors=0。**如实登记**：目前只有主角模型有骨骼动画，其余预设留空保持静态；端到端「片段真的在播」由 T79 的 `--anim-probe` 断言。 | `scripts/core/Animation/{ActorAnimationStateMachine,AnimationClipMap}.cs`、`scripts/data/{CharacterAssemblySpec,CharacterContentSet,CombatVisualPacks}.cs`、`scripts/host/{GameViewOptions,CharacterSession}.cs`、`scripts/host/view/{ActorViewDirector,ActorAnimationDirector}.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tools/data_pipeline/**`、`data/excel/*.xlsx`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v95 | **一键交付脚本 `tools/publish_and_build.sh`（push → Windows 拉取 → 编译）** | 用户「写一个一键更新编译脚本，方便每次任务执行完后直接运行脚本，达成推送、Windows 拉取、编译，减少 token 消耗，写入 skill 工作流推送」。① 新增 `tools/publish_and_build.sh`（WSL bash）：预检当前分支必须是 `main`、工作区干净、`git fetch origin` 成功且 HEAD 不落后 `origin/main`（任一失败在动远端前 `exit 1`）；② `git push origin main`（无新提交则跳过，失败 `exit 2`）；③ Windows 检出用 `pull --ff-only origin main` 显式拉取（该检出的 main 没有 upstream，裸 `git pull` 会报「There is no tracking information」——本轮实测踩到），随后校验两端 HEAD 相等，失败 `exit 3`；④ 在 Windows 检出用 Windows 的 `dotnet.exe` 编译，输出过滤为 error/warning/Build 结果行，失败打印尾部 30 行并 `exit 4`；成功末行固定 `[publish] ok commit=<短 hash> windows=<短 hash> build=ok`。路径与 dotnet 位置可用环境变量 `REPO_ROOT` / `WIN_REPO` / `DOTNET` 覆盖。脚本内不含 `add/commit/rebase/reset/--force`。同步更新 `.claude/skills/session-workflow/SKILL.md`（人工核验交付、WSL 等价命令）与 `.claude/skills/drive-task/SKILL.md`（硬规则 7 与第 7 步），交付步骤改为一条命令；`AGENTS.md` §5 目录契约登记该脚本。**验证**：`bash -n` 通过；合并后由脚本自身完成本轮推送、Windows 拉取与编译，末行 `[publish] ok ...` | `tools/publish_and_build.sh`（新建）、`.claude/skills/session-workflow/SKILL.md`、`.claude/skills/drive-task/SKILL.md`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-12-01 | v94 | **T41 动画状态机（白模降级：状态机是核心，动画只是校验单元）** | ① 新增零 Godot 的 `Game.Core.Animation.ActorAnimationStateMachine`：`Evaluate(isMoving, isDead, hasHitFlash, isAttacking)` 按 **Death > Hit > Attack > Run > Idle** 选状态；攻击窗口直接读 `WeaponState.Phase != Idle`，时长由 T39 三段数据决定，不新增参数。② 新增 `ActorAnimationDirector`（`scripts/host/view/`）：每帧遍历带 `View` 的实体，**只对带 `Health` 的活角色**建状态机（子弹/命中特效也有 `View+Velocity`，不过滤会把飞行子弹误判成 Run，属「假通过」）；有 `AnimationPlayer` 且含对应片段才 `Play`，找不到播放器/片段一律静默降级（当前全白模，这是常态路径）。③ 新增 headless `--anim-probe`：强制瞄准最近敌人开火，读回各状态计数与玩家状态名，实测 `idle=5 run=3 attack=3 hit=1 death=0 player=Attack ok=True`（exit 0）。**验证**：build 0/0、test **710/710**（新增 7 例）、守卫 errors=0（50 条既有 GS005 warning）。**如实登记**：当前仓库没有任何 `AnimationPlayer`/`AnimClip` 数据，`ClipPlayCount` 恒为 0；接入模型后只需给视图挂播放器并命名片段（idle/run/attack/hit/death），代码不改。 | `scripts/core/Animation/ActorAnimationStateMachine.cs`、`scripts/host/view/ActorAnimationDirector.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Animation/ActorAnimationStateMachineTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v93 | **T74 运行期接线：怪物/武器渲染真实模型 + `--model-probe`** | 用户「先将人物 怪物 武器全部跑通」。侦察结论：combat 侧 20 个 `VisualPacks` 此前**没有任何运行期读取方**，怪物外观写死箭头白模，武器只有占位箭头。本轮：① 新增 `CombatVisualPackCatalog`（`scripts/data/`，零 Godot）：从 `data/generated/combat.json` 的 `VisualPacks` 解析 Id→ModelPath/Scale，缺列/空 Id/重复 Id/非正 Scale 一律抛中文 `ContentLoadException`；`CharacterContentSet.BuildFromGenerated` 顺带构建并暴露 `CombatVisualPacks`。② 怪物：`BuildCombatViewStyle` 按「定义 id → `ContentIndex.ObjectSlotOf` → `ObjectArchetype.VisualPackId` → 目录」注册外观，没有模型才回退箭头白模。③ 武器：`RegisterWeaponStyles` 按武器契约槽位注册，`ActorViewDirector` 在角色视图根下挂 `WeaponModel`（位置按角色显示身高的 0.28/0.55/0.15 比例，yaw −90° 把源资产枪口 +X 转到游戏前向 +Z）；有真实武器模型时不再叠画占位箭头。④ **修归一化被擦掉**：`TryInstantiateModel` 改为 holder 包壳，缩放落 holder、**不写 glb 实例根的 Scale**（T72 把缩放烘在 `NormalizedRoot` 上）；模型视图的 root 保持单位缩放。⑤ `--model-probe`（灰盒）：等 30 帧后读回模型数/武器模型数/回退数，判据 `models ≥ actors && weaponViews > 0 && fallback == 0`。**验证**：build 0/0、test **710/710**（新增 4 例）、守卫 errors=0；`[ModelProbe] actors=5 models=5 weaponViews=5 fallback=0 ok=True`。**A/B 反证**：强制怪物回退白模 → `models=1 ok=False`；注释掉武器注册 → `weaponViews=0 ok=False`。 | `scripts/data/CombatVisualPacks.cs`（新建）、`scripts/data/CharacterContentSet.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Content/Data/CombatVisualPackCatalogTests.cs`（新建）、`tests/BiuBiuOrigin.Tests.csproj`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v92 | **T73 预设数据接线：14 + 5 个外观包填真实模型** | 用户「预设-数据-模型 的技术路线」。① `gen_combat_xlsx.py` 的 `VISUAL_PACKS`：6 个 actor 包（hero/goblin/npc/ogre/slime_skull/slime_bomb）与 8 个武器包的 `ModelPath` 指向 `res://assets/models/<key>.glb`，`Scale` 统一 1.0（归一化已烘进模型）；`vp_none` 与 5 个投射物包保持白模。② `gen_characters_xlsx.py`：5 个英雄变体包指向同一个 `hero_humanoid.glb`，`Scale` 保留 1.0 / 1.12 / 0.94 的变体体型差。③ **修种子漂移**：生成器里 7 条 `Interact`（F）冷却仍是 0，而真表已是 1.0s（T47 只改 xlsx、漏同步生成器）；重跑生成器会把 F 的 1s 冷却退回 0，本轮补齐并注明。④ 新增 `VisualPackModelWiringTests`（3 例）：直接读两份真 xlsx，钉住「模型包路径前缀 `res://assets/models/` + 后缀 `.glb` + Scale>0」与「白模包必须为空」。**验证**：重新生成两份 xlsx（除 VisualPacks 外各 Sheet 内容多重集不变）+ `gen_content_json.py` + 校验器 **6719 项** exit 0（含 ModelPath 磁盘存在性，依赖 `assets/models/` 已由 T72 脚本生成）；build 0/0、test **700/700**。 | `tools/data_pipeline/{gen_combat_xlsx,gen_characters_xlsx}.py`、`data/excel/{combat,characters}.xlsx`、`tests/Content/Data/VisualPackModelWiringTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v91 | **T40 表现反馈系统：顿帧 / 震屏 / 闪白 / 命中特效实体（系统是核心，表现只是校验单元）** | 用户口径「两个层级核心是系统，某个表现只是校验的测试单元」。① 新增零 Godot 的 `Game.Core.Feedback.CombatFeedbackState`：`Feed(HitStopMs, ShakeIntensity)` 维护顿帧剩余与震屏幅度（多段取最大、不叠加；震屏窗口复用同一 Effects 行的 `HitStopMs`，不新增数据列），`Tick` 衰减，`FreezeVisualAlpha` / `ShouldAdvanceInterpolation` 冻结视图插值——**逻辑管线照常按真实时间推进**。② 接线：`CombatFeedbackDirector` 把伤害载荷喂给状态机；`CharacterSession` 每帧 Tick 它，`SyncViews` 用冻结 alpha 推变换；`TopDownCameraRig.SetShakeOffset` 只平移相机、不改朝向；换算系数与频率走 `GameViewOptions`（`.tres` 可覆盖）。③ 命中特效仍由 `ImpactEventSystem → SessionCommandSink.SpawnEffect → ContentSpawner.TrySpawnEffect` 生成 `View+Lifespan+ViewAppearance` 实体，`TransientReclaimSystem` 回收——不新增第二条回收路径。④ 新增 headless `--feedback-probe`：强制瞄准最近敌人连续开火，读回状态数值而非看画面；实测 `hitStopSeen=True shakeSeen=True minTimeScale=0.00 effectsMax=1 effectsLive=0 flashViews=1 ok=True`（exit 0）。**验证**：build 0/0、test **703/703**（新增 6 例）、守卫 errors=0（50 条既有 GS005 warning）。**如实登记**：`CountLiveEffects` 按 `<SpawnTrace,Lifespan>` + `Capability.Effect` 计数（`TrySpawnEffect` 不写 `ContentSlot`）；震屏没有独立时长列，复用 Effects 行的 `HitStopMs`。 | `scripts/core/Feedback/CombatFeedbackState.cs`、`scripts/host/view/{CombatFeedbackDirector,TopDownCameraRig}.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Combat/CombatFeedbackStateTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v90 | **T72 美术资产归一化流水线：Blender 量尺寸 + 剥辅助网格 + 输出 `assets/models/`** | 用户要「使用 Blender 查看美术资产、归一美术大小」。新增 `tools/art/normalize_models.py`（Blender 5.2 headless）：按 `MANIFEST` 导入 `素材/` 源 glb，删掉 Blender glTF **导入器**自动生成的 `Icosphere` 骨骼显示辅助网格（它不在源 glb 里，Godot 看不到，但会把 Blender 侧包围盒量歪——本轮第一版回读自检因此把 1.8m 人物误判成 2.8m），actor 按世界 Z 缩放到目标身高、weapon 按最长边缩放到目标长度，底面 min Z 归零，缩放/抬升烘到 `NormalizedRoot` 空节点后导出 GLB；回读自检要求尺寸误差 ≤1%、贴地误差 ≤0.01。13 个输出全部通过（hero 1.8m / goblin 1.2 / ogre 2.6 / slime 0.7、0.8 / 8 把武器 0.25~1.40m）。`assets/` 入 `.gitignore`（构建产物，与 `data/generated/` 同性质，Godot 仍导入、不要 `.gdignore`）；源 `素材/` 未写。**边界**：本任务不碰 C#/Excel，运行期接线见 T73/T74。 | `tools/art/normalize_models.py`（新建）、`.gitignore`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v89 | **T71 近战可见性与运行时探针：挥击占位面片 + `--melee-probe`** | 用户人验「没有看到近战效果，连面片都没有」。① 表现：新增 `MeleeSwingFx`（Node3D）——每帧读 `CharacterSession.CollectMeleeSwingVisuals`（`WeaponState.Phase==Active` + 契约 `Delivery=Melee`），为每个攻击者画一块贴地半透明 `PlaneMesh`（长度=契约 `Range`、宽度=`2*range*tan(spread/2)`、朝向 `ActiveDirection`、`+0.06` 贴地抬升），离开 Active 即 `QueueFree`；`SwingCount` 供探针读。② 运行时验证：新增 headless `--melee-probe`——Q 轮换到 `club_401`（修复了“到达 club 时 Q 仍按住”的状态机 bug），把玩家钉到最近敌人后方 1.5m，**经 `CursorAimInputSource.ForceAimDirection` 强制瞄准**（诊断发现 `ForceAimAndPrimary` 只改内层源，真实意图源会用鼠标世界点覆盖它，导致探针一直挥向 `dot=-0.722` 的方向），按住左键 45 帧后读敌人 `Health.Current` 与 `MeleeSwingFx.SwingCount`。实测 `hpBefore=40.0 hpAfter=13.8 damage=26.2 meleeSwings=1 meleeHits=1 swingSeen=True ok=True`。③ 结论：**近战伤害链原本就是通的**（`meleeHits=1`、掉血 26.2），用户看不到的是表现；探针红是瞄准被覆盖，不是玩法 bug。**验证**：build 0/0、test **697/697**、守卫 errors=0。**如实登记**：`MeleeSwingFx.SwingCount` 在探针里报 20（多只近战 actor/重复出现计数），但只用于“出现过”判定；灰盒 `actors=6/5` 告警在基线同样存在。 | `scripts/host/{MeleeSwingInfo,CharacterSession}.cs`、`scripts/host/debug/{MeleeSwingFx,TrainingRoomScene}.cs`、`scripts/host/view/CursorAimInputSource.cs`、`scripts/combat/MeleeArcSystem.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v88 | **T64 Debug 可观测性：怪物名称/血条 + Q 武器切换 + 面板武器行** | 用户人验反馈「没有看到食人魔大棒怪」「不知道怎么切换武器，debug 窗口也没显示武器的 UI」。① 场景内 HUD：`CharacterSession.CollectMonsterDebugInfo` 查询 `ActorIdentity+Health+Transform3`、按 `Team=Enemy` 过滤（含 Elite/Boss），新增 `MobDebugHud`（Node3D）为每只怪建 `Label3D`（定义 id + 当前/最大血量）+ 背景/填充两条 `QuadMesh`（按 HP 比例左对齐缩放、Billboard），实体消失即回收；日志 `[MobHud] entries=N names=...`。② Q 切武器：`characters.xlsx/SkillLoads` 的 7 个英雄包 Q 行 `Kind=data→weapon_swap`（内置镜像/生成器/校验器同步），新增 `WeaponSwapSkill`（只接受 `Delivery=Projectile/Melee`，跳过 SpawnActor）；技能只把目标槽位写进 `WeaponState.HasPendingSwap/PendingContractSlot`（请求），`WeaponTriggerSystem` 下一帧落地并清阶段/冷却/蓄力（J1 单一写入方）。③ `FireProjectileSkill` 近战判据改为契约 `Delivery==Melee`，切到大棒后左键走近战弧。④ `DebugOverlayPanel` 增加「武器 <id> (<Delivery>)  Q 切武器」；`--skill-probe` 输出 `weaponBefore/weaponAfter`。**验证**：build 0/0、test **684/684**（新增 3 例切武器）、校验 6695 项、守卫 errors=0；headless `[MobHud] entries=4 names=...ogre_brute...`、`[SkillProbe] weaponBefore=pistol_101 weaponAfter=bow_201 ok=True`。**如实登记**：切武器是 debug 级循环（非正式背包）；`actors=6/5` 的灰盒告警在基线 c337db6 同样存在（T60 子弹销毁特效视图），与本轮无关。 | `scripts/host/{CharacterSession,MonsterDebugInfo}.cs`、`scripts/host/debug/{MobDebugHud,DebugOverlayPanel,TrainingRoomScene}.cs`、`scripts/skill/{WeaponSwapSkill,WeaponTriggerSystem,SkillCastSystem,FireProjectileSkill}.cs`、`scripts/combat/CombatComponents.cs`、`scripts/core/Skills/SkillContracts.cs`、`scripts/data/{CharacterAssemblySpec,CharacterContentSet}.cs`、`scripts/host/composition/ContentSkillFactory.cs`、`tools/data_pipeline/{gen_characters_xlsx,validate_content_xlsx}.py`、`data/excel/characters.xlsx`、`tests/Combat/WeaponSwapTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v88 | **T67 受击闪白可见（碰撞体反馈第一环）** | 用户问「碰撞体组件是否该带闪白/后退反馈」。结论：反馈不进组件——`Hurtbox` 只描述几何形状，受击窗口/闪白计时/击退抗性的唯一真源是 `IncomingDamage`。① 删除 `Hurtbox` 三个死副本字段（`DefaultRoomContentSpawner` 的三个常量一并删除）；② `ActorViewDirector.ApplyHitFlash` 每帧读 `IncomingDamage.FlashRemaining`，把视图子树所有 `MeshInstance3D.MaterialOverride` 换成 `GameViewOptions.HitFlashColor` 的无光照材质（颜色可由 `.tres` 覆盖）；闪白结束清 `_applied` 条目，下一次 `ApplyAll` 按原外观重建，不缓存每个网格的原材质；③ `CharacterSession.SyncViews` 在 `ApplyAll` 之后调用它，并暴露 `FlashingViewCount`；④ 灰盒新增 `--hit-flash-probe`（强制瞄准最近敌人开火，要求 `hits>0 && damage>0 && flashViews>0`）。验证：build 0/0、test 681/681、守卫 errors=0、`--hit-flash-probe` ok=True。 |
| 2026-12-01 | v87 | **T62 全仓 C# 缩进统一 Tab** | 用户问「为什么总是空格→tab？是我用 Godot 打开脚本导致的吗」。确认根因：Godot 编辑器 `text_editor/behavior/indent/type = 0`（Tabs）+ `text_editor/behavior/files/convert_indent_on_save = true`，在 Godot 内置编辑器里保存任何 `.cs` 都会把整文件缩进重排成 tab；`project.godot` 的行重排也证明工程被 Godot 保存过。Windows 检出里已有两条同因 stash。按用户决定统一为 Tab：① `.editorconfig` 新增 `[*.cs] indent_style = tab / indent_size = 4 / tab_width = 4`（原文件只有 `charset = utf-8`）；② 用「只改行首缩进」的脚本把 295/298 个 `.cs` 的每组行首 4 空格换成 tab，多行 verbatim/raw 字符串内部逐行断言未动（298 中 1 个已是 tab、2 个无缩进）；③ `git diff -w` 为空、脚本二次运行 0 改动。**验证**：build 0/0、test **668/668**、守卫 `errors=0`。**约定**：C# 缩进 = Tab（宽 4），Godot 的 `convert_indent_on_save` 保持开启也不会再产生漂移。 | `.editorconfig`、`AGENTS.md`、`scripts/**/*.cs`、`tests/**/*.cs`、`tools/**/*.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v86 | **T39 统一攻击三段时序（前摇/判定/后摇，远程+近战）+ 近战弧** | 用户裁定「不单单是 T39，所有攻击都纳入这个框架，只调前后摇」。① 数据：`combat.xlsx/Weapons` 新增 `WindupTime/ActiveTime/RecoveryTime`（秒，规则值），8 把武器全部有值；生成器/内置镜像/校验器/`WeaponContract` 五处同步，校验 **6695 项** exit 0，新增 `Delivery=Melee ⇒ ActiveTime>0`。② 运行期：`WeaponState` 新增 `AttackPhase + PhaseRemaining/PhaseDuration/ActiveDirection/MeleeHitDone`；`WeaponTriggerSystem` 改为「先推进、后起手」的三段状态机，零时长塌缩保证旧节奏逐帧不变；冷却仍从起手帧计。③ 近战：新增 `MeleeArcSystem`（FixedUpdate，排在 `DamageResolutionSystem` 之前），消费 `SkillState.MeleeCastPending`（跨帧持久，避免高刷下施放帧与固定步不同帧丢挥击）做扇形判定，命中统一写 `HitBuffer → DamageResolutionSystem`；`SkillCastSystem` 每帧重置 `CastThisFrame` 并在近战施放时置 pending。④ 注册进 `CombatPipelinePlan` 与 `CharacterSession`。**验证**：build 0/0、test **681/681**（新增 13 例）、守卫 errors=0。**如实登记**：时间轴按渲染帧推进；只有 `PrimaryAttack` 槽走该时间轴；近战扇形命中所有敌对目标。 | `data/excel/combat.xlsx`、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx}.py`、`scripts/data/Content/{CombatContentTableData,ContentBinder}.cs`、`scripts/core/Content/WeaponContract.cs`、`scripts/combat/{CombatComponents,WeaponValues,MeleeArcSystem,CombatPipelinePlan}.cs`、`scripts/skill/{WeaponTriggerSystem,SkillCastSystem}.cs`、`scripts/actor/ActorComponents.cs`、`scripts/host/CharacterSession.cs`、`tests/Combat/{AttackTimelineTests,MeleeArcTests}.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v86 | **T63：场景物件实体化（预设只决定视觉，逻辑由组件决定）** | 用户问「当前的物件是否已经抽象出了组件？即放进去就带逻辑，预设只是视觉表现」。**修前答案是没有**：`DungeonProp` 只是 `DungeonMap.Props` 里的数据，3D 不建实体、`TileCollisionSystem` 看不见它。本轮补齐：① `MapPropSpawnSystem` 把每条物件摊成 `<MapProp, Transform3, PropStyle>`；② 逻辑由组件存在性决定——建筑/实心/可破坏挂 `PropBlocking` 并写入 `MapTileSpawnSystem` 的占格叠加层（`IsWalkable` 直接生效），可破坏额外挂 `Health/Hurtbox/Team(Destructible)/DeathState/IncomingDamage` 复用现有伤害链路，奖励/陷阱只挂 `PropPickup`/`PropTrap`；③ `PropReclaimSystem` 回收死亡物件并解除占格（顺序必须在摊装之前，避免二次解除）；④ `tile_catalog.json` 新增 `propRules`（复用 model 的 color/height/sunken），只决定外观；⑤ `PropBatchView` 按样式合批，多格建筑用每实例缩放；同步时同时比对地图版本与存活数量。**实测**：headless `props=45 propView=45 propBlocked=90`；build 0/0、test **694/694**（新增 26 例）、守卫 `errors=0`。**边界**：可破坏本轮一击即碎（耐久待 Excel Props 表）；拾取/陷阱只有标记，逻辑下一轮。 | `scripts/spawn/rooms/PropComponents.cs`（新建）、`scripts/spawn/rooms/MapPropSpawnSystem.cs`（新建）、`scripts/spawn/rooms/PropReclaimSystem.cs`（新建）、`scripts/spawn/rooms/MapTileSpawnSystem.cs`、`scripts/spawn/rooms/TileCatalog.cs`、`scripts/spawn/rooms/TileCatalogParser.cs`、`scripts/spawn/rooms/DungeonMap.cs`、`scripts/core/TeamId.cs`、`scripts/host/PropBatchView.cs`（新建）、`scripts/host/DungeonGameScene.cs`、`config/tile_catalog.json`、`tests/Rooms/PropCatalogTests.cs`（新建）、`tests/Rooms/MapPropSpawnSystemTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md`、`docs/architecture/ECS.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v85 | **T60 子弹销毁视觉：表现层回收挂点 + 占位效果** | 子弹射程/寿命耗尽销毁时，在销毁点播一次 0.15s 缩小小球（占位）。挂点全在宿主表现层：① `VisualBridge` 在租出视图时查 `World.TryGet<ProjectileMotion>`，把「是不是子弹」记进 `ViewRegistry` 槽位（回收时实体行已删，无法再查）；② `ViewRegistry.ReapDead` 归还槽位前，若是子弹则以最后一步权威位置回调 `onProjectileDespawn`；③ 新增 `ProjectileDespawnFx`（预分配 `MeshInstance3D` 池，共享单位球/材质，只做缩放+隐藏，稳态零分配），由 `CharacterSession` 创建并传入 `Play`。**战斗层零改动**（规则 7）；换视觉 = 改 `GameViewOptions` 四个 Export 或重写 `ProjectileDespawnFx.Play` 一个方法。**验证**：build 0/0、test **665/665**、守卫 errors=0；`GreyboxArena.tscn --ghost-probe` → `liveProjectiles=0 ghostViews=0 despawnFx=6 spawnFrameOffset=0.0000 ok=True`。**边界**：子弹「命中即销毁」未实现，销毁点总在弹道末端；`DungeonDebugScene` 自建视图池未传 world，不播该特效。详见 §39.6。 | `scripts/host/view/ProjectileDespawnFx.cs`（新建）、`scripts/host/GameViewOptions.cs`、`scripts/host/ViewRegistry.cs`、`scripts/host/bridge/VisualBridge.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v85 | **T61：3D 铺砖对齐 2D 地图（只画墙圈 + 房型配色 + 删除 DungeonWorld）** | 用户反馈两处视觉错误：① 2D 只在房间外围画一圈墙、画布深处是黑虚空，3D 却把所有 Wall 都铺成方块；② 2D 地面按房型使用 `DungeonRoomStyleSet.FloorColor`（带棋盘格明暗），3D 地面却是 `tile_catalog.json` 的灰色桩。本轮把口径统一到 2D：① 新增 `DungeonMap.IsWallRing` 作为墙圈唯一判据，2D 视图删除私有副本、3D `MapTileSpawnSystem.ShouldRender` 对填充墙不下发 `TileStyle`（实体仍生成，碰撞/寻路不受影响）；② 新增 `TilePalette`（房型色 + 棋盘格 0.92 + 障碍压暗 0.65）作为 2D/3D 共用的唯一取色口径，宿主用 `RoomStyleTilePalette : ITilePalette` 把颜色注入 spawn 层（spawn 保持零 Godot）；③ 新增 `StyledCount` 作为视图对账指标（`SpawnedCount` 含不渲染的填充墙）；④ 删除平行入口 `DungeonWorldScene.cs` / `DungeonWorld.tscn`，`DungeonGame` 成为唯一 3D 入口，底色改纯黑与 2D 虚空一致。**实测**：headless `cells=11110 styled=7563 viewCells=7563 buckets=13`；2D 自检 `walls=4839 wallRing=835`；build 0/0、test **668/668**、守卫 `errors=0`。**边界**：`tile_catalog.json` 的 `color` 仅在无调色板注入时兜底，正式场景颜色不看它；`height`/`sunken` 仍由预设决定。 | `scripts/spawn/rooms/ITilePalette.cs`（新建）、`scripts/spawn/rooms/DungeonMap.cs`、`scripts/spawn/rooms/MapTileSpawnSystem.cs`、`scripts/host/TilePalette.cs`（新建）、`scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/spawn/rooms/DungeonGenerationPreset.cs`、`scripts/host/DungeonWorldScene.cs`（删除）、`scenes/main/DungeonWorld.tscn`（删除）、`tests/Rooms/TileStyleAssignmentTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v84 | **T59：3D 地块最基础光照（方向光 + 环境光 + 受光材质）** | 用户反馈「还是有点看不太出来」：斜俯视 60° 下，`Unshaded` 材质让方块的顶面与侧面完全同色，仍读不出高度。① `TileBatchView` 删除 `ShadingMode=Unshaded`，恢复 `PerPixel` 受光；② 新增 `TileSceneLighting.Attach(root, background)` 作为两款 3D 场景共用的唯一光照装配点：纯色背景 + 环境光（0.55，偏冷灰）+ 一盏方向光（1.2，`pitch=-55° yaw=-40°`），**阴影暂不开**（11000+ MultiMesh 实例，阴影代价大，本轮只要看得出立体）；③ `DungeonGameScene` 改用它并给人物下发 `GameViewOptions { LightingDisabled = false }`，保证地块/人物同一受光模型。headless `DungeonGame` / `DungeonWorld` 均 `viewCells=cells`、无脚本错误；build 0/0、test **665/665**、守卫 `errors=0`。**口径变化**：颜色仍编码地块类型，但受光后同一类型的顶/侧面会有明暗差——这是为读立体感有意放弃「纯色 = 类型」的严格一一对应。 | `scripts/host/TileSceneLighting.cs`（新建）、`scripts/host/TileBatchView.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/host/DungeonWorldScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v83 | **T58：DungeonGame 正式场景接预设 + 相机俯角 90°→60°** | 用户人验反馈「用的是 DungeonGame 场景，还是平面、一点立方体都没有」。定位两处根因并修复：① **正式场景没接预设**——`DungeonGameScene` 仍以单参构造 `MapTileSpawnSystem`、`TileBatchView` 也用默认格边长，`tile_catalog.json` 从未被装载，8 种样式退化成 4 种默认色，视觉与 T48 之前完全相同；现与 `DungeonWorldScene` 同源装载，格边长优先取 `metersPerCell`，碰撞/视图/出生点/换图挪人/墙体探针 6 处统一用 `_cellMeters`。② **相机是正俯视**——`CharacterContentSet.DefaultCameraPitchDegrees=90f`，立方体高度完全不可见；改为 `60f`（斜俯视，能看见墙立面）。**验证**：headless `DungeonGame.tscn` → `cells=11110 viewCells=11110 buckets=8 styles=8 catalogRules=7 pitch=60.0`；build 0/0、test **665/665**、守卫 `errors=0`。**边界**：俯角仍是代码常量（`CameraPacks` 表暂无该列），要做成策划可调需加表列（改 1 处）。 | `scripts/host/DungeonGameScene.cs`、`scripts/data/CharacterContentSet.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` || 2026-12-01 | v82 | **T57 战斗框架前置收尾：Effects 表 + 命中载荷（T36 遗留）+ 抗性/尸体延迟补值（T37 遗留）** | 设计文档 §7.6/§8 假设的 `Effects` 表在仓库中并不存在，`DamageApplied` 的 `EffectId/HitStopMs` 因此一直没有数据源。本轮补齐：① `combat.xlsx` 新增 `Effects`（`Id/ObjectId/Lifetime/HitStopMs/ShakeIntensity/Note`，两行轻/重命中）与 `Weapons.ImpactEffect` 引用；生成器种子、内置镜像、校验器（Id 唯一/外键/`EffectBurst` 能力位/取值域）五处同步。② 运行期新增 `EffectContract` + `ContentIndex.RegisterEffect/GetEffect/EffectSlotOf`；开火时 `FireProjectileSkill` / `ContentSpawner` 把 `EffectSlot/HitStopMs/ShakeIntensity` 快照进 `DamageProfile`，`HitDetectionSystem → HitRecord → DamageResolutionSystem → DamageApplied` 原样透传；`ImpactEventSystem` 按槽位请求 `SpawnEffect`，`CombatFeedbackDirector` 读回并打印 `hitStopMax/effects/shakeMax`。③ 12 个角色 Base 包 + 4 个 combat 怪物包补齐 `ResistKinetic/Energy/Fire` 与 `CorpseDelay`（`CharacterContentSet` 内置副本、两个生成器种子同步），校验器新增「四项成组存在 + 取值域」防退化。④ 伤害用例改为按目标数值包的抗性数据驱动算期望；稳态零分配用例的测试记账 sink 改为预分配数组。**验证**：`validate_content_xlsx.py` **6644 项**通过、build 0/0、test **653/653**（新增 4 例）、守卫 `errors=0`。**如实登记**：`_Meta` schemaVersion 保持 2（新表只做增量读取，未改任何既有列语义）；`HostCommandSink.SpawnEffect` 仍为空实现（另一条技能路径，T40 一并接）。 | `data/excel/{combat,characters}.xlsx`、`tools/data_pipeline/{migrate_effects_sheet,add_resist_stats}.py`（新建）、`tools/data_pipeline/{gen_combat_xlsx,gen_characters_xlsx,validate_content_xlsx}.py`、`scripts/core/Content/{EffectContract.cs（新建）,ContentIndex,WeaponContract}.cs`、`scripts/data/Content/{ContentBinder,CombatContentTable,CombatContentTableData}.cs`、`scripts/data/CharacterContentSet.cs`、`scripts/combat/{ImpactEventSystem,CombatComponents,HitDetectionSystem,DamageResolutionSystem,Components/DamageComponents}.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/core/Events/CoreEvents.cs`、`scripts/actor/HostEventSink.cs`、`scripts/host/{AppEvents,CharacterSession}.cs`、`scripts/host/view/CombatFeedbackDirector.cs`、`scripts/spawn/SpawnDirectorSystem.cs`、`tests/Combat/{CombatChainRig,MonsterHurtChainTests,PierceExhaustionTests,ProjectileLifecycleTests,HitPayloadTests（新建）}.cs`、`tests/Content/Data/{CombatContentParityTests,GeneratedContentTests}.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v81 | **T48–T51 地块预设 → `TileStyle` → 按样式合批** | 2D 地图格的「长什么样」从视图硬编码搬进预设表：① `config/tile_catalog.json` 的每条 model 增加 `color`/`height`/`sunken`（复用既有 `TileCatalog`/`TileCatalogParser` 未接线旧表，不造平行表），缺省走 `TileStyleDefaults`（取值与旧 `TileBatchView.ColorFor` 逐项一致）；② 新增 unmanaged 组件 `TileStyle`（`ColorRgba/HeightMeters/Sunken`，`[Identity] Owner` 首字段）；③ `MapTileSpawnSystem(float cellMeters, TileCatalog? catalog)` 换图时为每格按 `(seed,x,z)` 哈希加权选规则/样式，房型经 `MapCell.RoomSlot → RoomPlan.Category`，未命中回退默认；④ `TileBatchView` 改为只读 `<TileStyle, Transform3>`、按「颜色+高度+下沉」分桶（每样式一个 MultiMesh），删除 `ColorFor/HeightRatio/HeightOffset` 等旧硬编码；⑤ `DungeonWorldScene` 装载 `res://config/tile_catalog.json`，格边长优先取 `metersPerCell`，系统/视图/相机共用。**A/B 证据**：headless `cells=11110 viewCells=11110 buckets=8 styles=8 catalogRules=7`；Floor 颜色 `#8C8C99→#00FF00` 后 `colors` 段同计数变化、其余不变。build 0/0、test **661/661**（新增 12 例）、守卫 errors=0。**如实登记**：`path`/`scale`/`scaleRange`/`rotationY` 目前仅旧铺砖路径读取，新视图尚未使用（色块桩不需要），模型化时再接。 | `config/tile_catalog.json`、`scripts/spawn/rooms/TileCatalog.cs`、`scripts/spawn/rooms/TileCatalogParser.cs`、`scripts/spawn/rooms/TileStyle.cs`（新建）、`scripts/spawn/rooms/MapTileSpawnSystem.cs`、`scripts/host/TileBatchView.cs`、`scripts/host/DungeonWorldScene.cs`、`tests/Rooms/TileCatalogPresetTests.cs`（新建）、`tests/Rooms/TileStyleAssignmentTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md`、`docs/architecture/ECS.md`、`docs/tasks/BOARD.md` |
| 2026-12-01 | v80 | **T47 收尾：Q/F 倒计时的真因 = `data/generated` 未重建** | 用户人验「Q/F 仍然无倒计时」。代码与 Excel 均已把 Q/F 冷却改为 1.0s，但 `data/generated/` 是 gitignored 的**本地产物**：WSL 主检出与 Windows 检出的 `characters.json` 仍是改表前版本（Q/F=0），运行期读到的就是旧值。已在两处分别执行 `python -B tools/data_pipeline/gen_content_json.py` 并核对 `WeaponSwap=1 / Interact=1`。T35/T43/T44/T45/T46 人验通过，看板置 done；T47 保留 review，待重启灰盒重验 Q/F。 | `docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v79 | **T47 输入/技能链路四缺陷：长按左键不连发、Shift 只生效一次、Q/F 无倒计时、R 冷却可重置** | ① `WeaponState.ContractSlot` 初始化后全仓无任何赋值点，`WeaponTriggerSystem` 查不到契约 → 只认按下边沿；`IWeaponStatsSource.ContractSlotOf`（默认 -1，生产实现按 `CombatWeaponId` 查 `ContentIndex`）+ 装配期写入。② `ManaRegenPerSec` 无人读取（死数据列），法力只扣不回 → 新增 `ManaRegenSystem`（FixedUpdate，夹 Mana.Max，无条件注册并登记 `AlwaysOnSystems`）。③ Q/F 的 Excel 冷却为 0 → HUD 无倒计时；xlsx + `CharacterContentSet` 镜像 + `fill_core_roster.py` 三处同步改 1.0s。④ `NullSkill.CanCast` 恒 true + `SkillCastSystem` 不校验槽位冷却 → 通用冷却门控 + `NullSkill` 预检。**A/B 证据**：`--click-probe` 修复前 `maxPlayerBullets=1 fireRequestedSeen=False ok=False` → 后 `2/True/ok=True`；`--skill-probe` 修复前 `slot3/slot5 remain=0.00`、`rRejected=False rRemain2=11.85`、`manaRegen=0.00 ok=False` → 后 `0.35/0.68`、`True/11.52`、`1.20 ok=True`。build 0/0、test **649/649**（新增 3 例）、守卫 errors=0。 | `scripts/actor/ActorAssemblySystem.cs`、`scripts/actor/ManaRegenSystem.cs`（新建）、`scripts/host/CharacterSession.cs`、`scripts/skill/SkillCastSystem.cs`、`scripts/host/composition/ISkillFactory.cs`、`scripts/combat/CombatPipelinePlan.cs`、`scripts/data/CharacterContentSet.cs`、`data/excel/characters.xlsx`、`tools/data_pipeline/fill_core_roster.py`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Characters/HeroSystemsTests.cs`、`tests/Characters/SkillPlaceholderLoggingTests.cs`、`tests/Characters/ManaRegenSystemTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v77 | **T38 AI 移动：目标落成组件，移动只读（§6.10）** | AI 被拆成感知/目标/移动三层，决策与执行不同系统。① 新增 `AiTarget` 组件（`Target` + `MemoryRemaining`，`Entity.None` = 无目标），随 `Capability.IntentDriven` 装配；唯一写入口是 `ActorIntentSystem`（意图采集出口），数据来自 `AiIntentSource.TryGetTargetState`；目标丢失写 `Entity.None` 而不是移除组件（值写，零迁移）。② 新增 `AiLocomotionSystem`（`scripts/actor/`，`move_standard` 模块，`[UpdateBefore(MoveAimSystem)]`）：远则接近、近则后退（径向强度 `clamp((dist-preferred)/dist,-1,1)`，无新增数值常量）、`SeparationRadius` 内群体分离（每帧预收集一次 AI 位置表，非 O(n²) 世界重扫）；与玩家共用 `MoveIntent → MoveAim → Movement → TileCollision` 同一条链，区别只在写入口。③ `StatId` 追加 `PreferredRange`（0 = 贴脸）/`SeparationRadius`（0 = 关闭）；`CharacterSession` 在 `Move` 模块注册；`CombatPipelinePlan.NonCombatSystems` 登记（反向断言）。**验证**：build 0/0、test **646/646**（新增 3 例：AiTarget 由意图采集写入并过期清零 / 15 秒追击到 `PreferredRange±10%` 且全程不进墙格 / 分离把重叠 AI 推开）、守卫 `errors=0`。**数据现状**：数值包尚未配置 `PreferredRange`/`SeparationRadius`，默认 0，内容任务补值即生效。**v1 上限**：直线追击 + 撞墙滑行，寻路等实测贴墙卡死再上。 | `scripts/actor/AiLocomotionSystem.cs`（新建）、`scripts/actor/ActorComponents.cs`、`scripts/actor/AiIntentSource.cs`、`scripts/actor/ActorIntentSystem.cs`、`scripts/combat/Factory/CapabilitySets.cs`、`scripts/combat/CombatPipelinePlan.cs`、`scripts/core/StatId.cs`、`scripts/host/CharacterSession.cs`、`tests/Actor/AiLocomotionTests.cs`（新建）、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v76 | **T37 伤害管线：暴击快照 + 类型抗性 + 护甲（§6.9）** | ① 新增 `scripts/combat/DamageModifiers.cs`：`DamageContext` + `IDamageModifier` + 三个默认修正（`CritSnapshotModifier` 100 / `ResistanceModifier` 200 / `ArmorModifier` 300），`DamageResolutionSystem` 构造期按 `Order` 排序、结算期零分配遍历。② **修正一处与设计文档不符的现状**：`finalDamage` 并非死变量——开火时已经把暴击倍率乘进 `DamageProfile.Amount`；本轮把「相乘」移到命中结算（开火只掷骰 + 快照 `Critical/CriticalMultiplier`，`HitRecord` 增带倍率字段），否则与新管线叠加就是双算。③ 子弹 `DamageType` 继承收口：`FireProjectileSkill` 读 `contract.DamageType`；`ContentSpawner.TrySpawnProjectile` 新增必填 `damageType`；`EcsObjectFactory.TrySpawnDeath` 把链上一段 `DamageProfile.Type` 透传给派生子弹（分裂不改类型）。`SpawnDirectorSystem` 的 0 伤害冒烟子弹保持 Kinetic（不参与结算）。④ `StatId` 追加 `ResistKinetic/ResistEnergy/ResistFire`（三档都生效、含 Kinetic；0 = 无抗性、负值 = 易伤、>=1 免疫）与 `CorpseDelay`（>0 才在致死时写 `Lifespan`，复用 T35 唯一回收链；0/未配置 = 不自动回收，行为与旧版一致）。⑤ `TransientReclaimSystem` 只对「伤害致死且寿命未走完」的尸体跳过，子弹/特效死亡仍当帧回收。**数据现状**：数值包尚未配置 `Resist*`/`CorpseDelay`，默认 0（无抗性/不自动回收），内容任务补表值即生效。 | `scripts/combat/DamageModifiers.cs`（新建）、`scripts/combat/DamageResolutionSystem.cs`、`scripts/combat/CombatComponents.cs`、`scripts/combat/Components/DamageComponents.cs`、`scripts/combat/HitDetectionSystem.cs`、`scripts/combat/TransientReclaimSystem.cs`、`scripts/combat/Factory/{ContentSpawner,EcsObjectFactory}.cs`、`scripts/combat/ProjectileMotionSystem.cs`、`scripts/core/StatId.cs`、`scripts/skill/FireProjectileSkill.cs`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v75 | **T36 战斗事件契约收口：`ActorAttacked` + `CombatFeedbackDirector`** | 战斗层与表现层之间的第二条通道（帧末事件）接通。① `CoreEvents` 新增 `ActorAttacked(Source, Slot)`；`HostEventSink`/`AppEvents`/`HostEventQueue` 端到端补齐，`Dispatch` 在既有事件相对顺序不变的前提下追加派发；② `SkillCastSystem` 增加可选 `HostEventSink`，**成功施放（含 `SkillCastResult.Melee`）**时发一次攻击事件；③ 新增 `CombatFeedbackDirector`（`scripts/host/view/`，纯 C#）：订阅命中/伤害/击杀/攻击四类事件并计数，用 `() => world.Commands.PendingCount` 判定派发是否发生在 Flush 之后；④ `CharacterSession` 构造器新增可选 `appEvents`，注入后 `DispatchEvents()` 真正派发，并在 Dispose 退订；三处场景构造点（正式场景/训练房/地牢调试）接入。**验证**：build 0/0、test **635/635**、守卫 errors=0；headless 训练房 `[Feedback] hit=1 damage=1 killed=0 attacked=21 afterFlush=True`。**如实登记**：同次运行里训练房 `--walk` 自身 `FAIL shots=0`，在基线 `e3e9278` 上完全相同（A/B 复现），属既有环境/探针问题，与本任务无关。 | `scripts/core/Events/CoreEvents.cs`、`scripts/actor/HostEventSink.cs`、`scripts/host/AppEvents.cs`、`scripts/host/HostEventQueue.cs`、`scripts/skill/SkillCastSystem.cs`、`scripts/host/view/CombatFeedbackDirector.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Combat/CombatChainRig.cs`、`tests/Combat/MonsterHurtChainTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v70 | **人物选择面板：2D 场景 + debug 面板按钮实例化（§38，T34）** | 用户：「新增人物选择面板。作为一个2D场景。加入debug面板按钮中实例化。」① `DebugOverlayPanel` 新增「人物选择」按钮与 `CharacterSelectRequested` 事件（折叠时一并隐藏）；② 新增 2D 场景 `scenes/debug/CharacterSelectPanel.tscn`（CanvasLayer 120 + 脚本）与 `CharacterSelectPanel.cs`：`Create()` / `ToggleOn(owner)` / `TrySelect(id, reload)`，全屏遮罩 + 居中列表面板，UI 按数据行循环生成；③ 新增纯数据层 `scripts/data/CharacterSelectCatalog.cs`（只收 `ActorKind.Player`，`Playable = Assemblies.Find(id) != null`，HP/移速走 `StatPacks.Compose`，武器走 `WeaponOfActor`，按 Id 序数排序）与 `CharacterSelectionState`（跨 `ReloadCurrentScene` 传递选择）；④ 宿主接线：`DungeonGameScene` / `TrainingRoomScene` 订阅按钮事件、变体优先级 `选择状态 > 参数/Inspector`，并在 `_Process` 自检后支持 `--character-panel-probe`。当前 7 个 Player 行中 5 个可玩，`player_hero`/`chosen_hero` 缺 `VariantAssembly` 行置灰并显示原因。实测 build 0/0、test **620/620**（新增 4 条）、守卫 errors=0、headless `charPanel entries=7 playable=5 selected=test_hero ok=True`。 | `scenes/debug/CharacterSelectPanel.tscn`、`scripts/host/debug/CharacterSelectPanel.cs`、`scripts/host/debug/CharacterSelectionState.cs`、`scripts/host/debug/DebugOverlayPanel.cs`、`scripts/data/CharacterSelectCatalog.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/Characters/CharacterSelectCatalogTests.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v69 | **射击可见性：子弹带视图 + 武器占位箭头（§37，T33）** | 用户：「为什么鼠标按下没有子弹射出？？」＋「武器模型预设先使用一个细长箭头代表方向即可」。**根因**：左键一直能开火、ECS 里也确实生成了子弹（`casts=1 子弹=1`），但 `FireProjectileSkill.SpawnProjectile` 手工拼的 9 个组件里没有 `View`，而画面节点只由 `VisualBridge.RentMissing`（查 `<View>`）租出 —— 子弹在飞、场景里一个节点都没有，且计数/冷却/命中全部正常，属于静默失效。**修法**：① core 新增 `VisualSlotIds.ProjectilePlaceholder = 4095`（代码约定的保留外观槽位）；② 子弹组件补 `View` + `ViewAppearance`（槽位 = 占位上表）；③ 宿主 `RegisterProjectilePlaceholderStyle()` 把该槽位注册成 Arrow 白模，尺寸/颜色走 `GameViewOptions` 三个新 `[Export]`；④ `ActorViewDirector` 给「带 `WeaponState` 且 `ContractSlot != NoContractSlot`」的实体在视图根部挂一支 +Z 细长箭头当武器（长 2.4×身体半径），`hasWeapon` 混进外观缓存键；⑤ `--click-probe` 增 `bulletViews`（`View.Slot>0` 的子弹数），`ok` 要求 `bullets>0 && bulletViews>0`；⑥ 灰盒自检 `actors`/`arrowViews` 期望值改为 `ExpectedActors + 场上子弹数`（不开火时不变）。实测 build 0/0、test **616/616**（新增 `ProjectileVisibilityTests`）、守卫 `errors=0`（50 条既有 GS005）、`[ClickProbe] done bullets=1 bulletViews=1 casts=1 ok=True`、`fireProbe bullets=2 casts=2 ok=True`。 | `scripts/core/ecs/components/OfficialComponents.cs`、`scripts/skill/FireProjectileSkill.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`tests/Combat/ProjectileVisibilityTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v68 | **去掉相机准星，只保留系统鼠标指针（§33.12 追加，T31）** | 用户：「原来准星是摄像机的，去掉这个准星，只保留鼠标位置」。HUD 在**屏幕中心**画十字准星（`CharacterHudDrawer.ShowCrosshair` 默认 true），同时 `GameViewOptions.HideOsCursor` 默认 true 把系统指针藏了 —— 结果瞄准位置由一个「属于相机、不跟鼠标走」的图形表示。改为：`CharacterSession` 构造 HUD 时显式 `ShowCrosshair = false`，`HideOsCursor` 默认改 `false`，瞄准位置只由系统指针表示；§33.12 的朝向箭头随准星一起默认不绘制（换算与用例保留）。实测 build 0/0、test **615/615**、守卫 errors=0、`fireProbe ok=True`。 | `scripts/host/CharacterSession.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/view/HeroHudPanel.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v68 | **debug 面板折叠 + 相机热调 + 自由相机按钮（§33.15，T32）** | 用户：「debug 面板能展开收起」「相机参数能调整」「接入 debug 相机按钮，按下切换到 debug 漫游相机」。① `DebugOverlayPanel` 增 `Collapsed/ToggleCollapsed`（展开五行 + 按钮，收起单行）；② 新增 `DebugCameraKeys`（F3 / `[ ]` 视野 / `, .` 俯仰 / `; '` 偏航 / `- =` 距离 / `0` 重置）；③ `CharacterSession` 暴露 `CameraSettings` + `ApplyCameraSettings`（走 `TopDownCameraRig.ApplySettings`）；④ 新增 `DebugFreeCameraController`：按钮切换自由漫游，进入时 SuspendFollowCamera + ForceInput 冻结玩家，退出时恢复并重新应用正交投影（`SnapTo` 不会改回投影）。实测 headless 自检 `ortho=14.0 pitch=90.0 yaw=0.0 distance=12.0 freeCam=off`；窗口截图确认面板与按钮渲染。 | `scripts/host/debug/DebugOverlayPanel.cs`、`DebugCameraKeys.cs`、`DebugFreeCameraController.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/host/CharacterSession.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v67 | **debug 面板加 git 版本号 + 去掉 IsDebugBuild 门槛（§33.13.1，T30）** | `ResolveGitCommit()` 直接解析 `.git`（目录 / worktree 的 `.git` 文件 + `commondir` + `packed-refs`），面板第四行显示短哈希；创建条件改为只看 `[Export] ShowDebugPanel`，挂载时打印 `[DebugPanel] attached git=…`。实测 `git 559ec0f` 与 `git rev-parse --short HEAD` 一致。 | `scripts/host/debug/DebugOverlayPanel.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/DungeonGameScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v66 | **相机视野偏移降晕：盒式死区 + 平移限速（§15.8，T28）** | 用户：「摄像机操作有点头晕，核心是视角偏移；保留偏移但不要太晕」。**根因**：`TopDownCameraRig` 先把瞄准方向归一化再算偏移，模长恒为 1 → 死区永远被跨过、偏移恒为封顶 1.6m；一次左右扫镜画面横移 3.2m，临界阻尼弹簧（T=0.25s）峰值 ≈9.4 m/s，是角色跑速 4.8 m/s 的两倍，且站桩瞄准时角色没动画面却持续平移。**修法**：① 输入从「瞄准方向」改为**光标世界点相对角色的位移**（`CameraFeel.LookAheadOffset` 新签名，按半视野归一化）；② **盒式死区**：两轴各自先吃掉 `deadZoneRatio`（默认 0.45 = 屏幕中央 45% 矩形，相机绝对不动），越界后线性展开、屏幕边缘达到封顶；③ **平移限速**：新增 `CameraFeel.LimitStepSpeed`，偏移弹簧每个子步位移 ≤ `CameraLookAheadMaxSpeed`（4.8 m/s），`CameraRigSettings` 增 `LookAheadMaxSpeed`。`TopDownCameraRig.Tick/SnapTo` 改为接收光标点 + `hasCursor`；`CharacterSession` 传 `_cursorAim.WorldPoint/HasWorldPoint`（headless 无光标时保持上一帧）。单测 D 组按新口径重写（新增「距离驱动」回归：1m 与 6m 必须不同），新增 G 组 4 例（含弹簧+限速整链每步不超速）。实测 build 0/0、test **615/615**、守卫 errors=0、`fireProbe ok=True`、相机探针 **10/10**（盒式死区 0.5m→0.0036m；10m→1.5952m）。**如实登记**：`--camera-probe` 的宿主场景 `DungeonDebug.tscn` 已在 `25e6b68` 删除，探针目前从任何 tscn 不可达（新任务 T29）。 | `scripts/core/Camera/CameraFeel.cs`、`scripts/host/view/TopDownCameraRig.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/CameraFollowSelfCheck.cs`、`tests/Camera/CameraRigTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v65 | **左键开火：真实鼠标事件探针 + 面板计数（§33.14，T26）** | 用户：「人物左键没反应」。新增 `--click-probe`：`Input.ParseInputEvent` 注入真实 `InputEventMouseButton`，逐段读回动作状态 / `ActorIntent` / `WeaponState` / 子弹数；实测整链通（`isActionPressed=True held=2 casts=1 bullets=1 ok=True`）。debug 面板加 `开火 casts=N 子弹=M` 一行，让人一眼区分「点击没进游戏」与「子弹看不见」。 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/DebugOverlayPanel.cs`、`scripts/host/DungeonGameScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v64 | **常驻 debug 面板：FPS + 摄像机角度（§33.13，T25）** | 新增 `DebugOverlayPanel`（CanvasLayer + Label，右上角常驻、每帧原地覆写），`TrainingRoomScene`（含灰盒）与 `DungeonGameScene` 在 `OS.IsDebugBuild()` 时自动挂载；`TrainingRoomScene` 加 `[Export] ShowDebugPanel`。headless 灰盒实测 `[DebugPanel] fps=1.0 camPitch=-90.0 camYaw=-0.0`。 | `scripts/host/debug/DebugOverlayPanel.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`scripts/host/DungeonGameScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v63 | **准星朝向箭头偏 90°（§33.12，T24）** | 用户：「准星旁箭头方向错误」。HUD 的 `AimAngleDeg` 约定「0 = 屏幕右、顺时针为正」，而 `AimAngleDegrees()` 直接返回世界偏航角（0 = +Z、90 = +X）；正俯视时 +Z 是屏幕下方 ⇒ 箭头整体偏 90°。新增 `Game.Core.Camera.AimScreenAngle.Degrees()`（`sx=dot(aim,Right)`、`sy=-dot(aim,Forward)`、`atan2(sy,sx)`），屏幕基读 `CameraFrame`，相机转任意角度都对；带符号零归一避免 -180/180 漂移。新增 `AimScreenAngleTests` 4 例，全量 612/612。 | `scripts/core/Camera/AimScreenAngle.cs`、`scripts/host/CharacterSession.cs`、`tests/Characters/AimScreenAngleTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v61 | **预设组合测试组：人物A × 武器B × 子弹C 整链矩阵（§36，T22）** | 用户问「人物/枪械/子弹/怪物是否都有测试组」。核查结论：有整链用例，但**没有统一预设测试组**——两份 `Rig` 各 ~220 行重复，12 个角色行只有 2 个跑到命中掉血。① 抽出 `tests/Combat/CombatChainRig.cs`（怪物版超集 + 玩家版 `Aim`/`PullTrigger`，期望值统一走 `CombatChainReadings.ReadWeapon`），两个原文件只剩 `class Rig : CombatChainRig {}` 空壳，净减 222 行；② 新增 `tests/Combat/PresetCombatChainTests.cs`：`[DynamicData]` 枚举 `CharacterContentSet.BuildBuiltinV1().Definitions` 全部角色行（当前 12），远程断言 `ProjectileCount` 颗子弹 + 弹速/射程/穿透/判定半径逐项等于契约 + 飞出命中 + 掉血等于伤害快照，近战断言 `WeaponIsMelee` 且零子弹；新增角色只加数据行即自动覆盖。**已知边界**：`flags:` 伤害在本路径解析为 0（`ForgeValueWorld.Flags()` 恒 0），`orb_501` 驱动的 3 个角色绿着记录 0 伤害。实测 build 0/0、test **605/605**（+12）、守卫 errors=0。 | `tests/Combat/CombatChainRig.cs`、`tests/Combat/PresetCombatChainTests.cs`、`tests/Combat/PlayerArmedFireChainTests.cs`、`tests/Combat/MonsterArmedFireChainTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v60 | **操作接入 ECS + 三处方向缺陷（§33.11）** | 用户：「人物无法移动，朝向无法跟随鼠标」＋「操作需要 ECS 思想」。① **取证**：临时 `--input-probe` 注入真实 `InputEventKey` 并读回 `ActorIntent → MoveIntent → Transform3`，证明链路通（D 键 2s 走 3.75m），缺陷在方向映射。② **ECS 化**：新增 `CameraFrame` 组件（宿主每帧写屏幕右/屏幕上方的世界水平单位向量，`Valid=0` 表示无相机）与 `ScreenMoveIntentSystem`（`[Module("move_standard")]`、FixedUpdate、排在 `MoveAimSystem` 之前；只驱动 `ControlScheme.PlayerInput`），删除宿主 `DriveMove/DriveMoves/EnableMoveDriving/_moveDriven`；「哪些实体受键鼠控制」由组件表达，宿主不再维护清单。③ **修三处方向缺陷**：W/S 反了（`Axis(negative, positive)` 参数次序）；「屏幕上方」误用相机 `GlobalBasis.Z`（正俯视时投影退化为零，之前靠 1e-8 浮点残差才没坏），改为 `GlobalBasis.Y`；占位箭头箭尖与「鼻子」由 +X 改为 +Z（对齐 `MoveAimSystem.LookTowards` 的 +Z 前向约定）。④ 新增 `ScreenMoveIntentTests` 3 例并登记 `NonCombatSystems`。实测 D→`(1,0,0)`、W→`(0,0,-1)` 各 3.7m；build 0/0，test 600/600。**边界**：怪物仍无系统写 `MoveIntent`（只会转向不会移动）。 | `scripts/core/ecs/components/OfficialComponents.cs`、`scripts/actor/ScreenMoveIntentSystem.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/control/PlayerInputIntentSource.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/DungeonGameScene.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/combat/CombatPipelinePlan.cs`、`tests/Characters/ScreenMoveIntentTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v57 | **占位白模 = 箭头：玩家也改（§14.12.4 第二轮，T18 跟进）** | 人验反馈「当前的人物还是椭圆的！」。根因：`CharacterSession` 用外观包 `VisualSlot`（xlsx 无此列，恒 0）注册样式，而装配系统写进 `ViewAppearance.VisualSlotIndex` 的是 `DefinitionSlot`——**注册键与外观索引不同源**，玩家因此落到「未注册 → `DefaultBodyShape.Capsule`」分支；第一轮只给敌方定义槽位显式注册了箭头。修法：玩家样式的注册键改为 `_assembly.DefinitionSlot`（顺带修掉潜在匹配缺陷），`BuildViewStyle` 的玩家形状改为 `ActorBodyShape.Arrow`；`DefaultBodyShape` 保持 `Capsule`，子弹/特效等非角色外观不受影响。灰盒自检 `monsterArrows==4` 改为 `arrowViews==ExpectedActors`（玩家 + 4 怪 = 5）。 | `scripts/host/CharacterSession.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v54 | **怪物占位白模 = 箭头（§14.12.4，T18）** | 用户：「将当前的任务怪物占位模型改成箭头，我好辨别方向。」① `ActorBodyShape` 新增 `Arrow = 2`，`BuildArrowMesh` 生成三角棱柱（箭尖 +X、原点在几何中心，Z 半宽 = 半径；顶/底面绕序修正为法线朝外）；② `CharacterSession.RegisterEnemyPlaceholderStyles()` 按 `ActorDefinition.Kind`（Monster/Elite）给**定义槽位号**注册 `ActorViewStyle.Default(Arrow)`——装配系统把 `ViewAppearance.VisualSlotIndex` 写成 `DefinitionSlot`，此前敌方全部落到「未注册 → 默认胶囊」；人物不受影响；③ 箭头自带朝向，`BuildPrimitive` 对 Arrow 跳过「鼻子」；占位材质 `CullMode=Disabled` 双面渲染，避免手写绕序导致某侧不可见；④ 自检链路 `CountAppliedShape(Arrow)` → `ArrowBodyViewCount` → 灰盒 `monsterArrows=`，`ok` 要求 `monsterArrows == 4`。实测 `[灰盒 自检] pieces=78/78 materialSpheres=9 lights=4 hero=True view=59 dummy=True dummyView=60 actors=5/5 monsters=4/4 camera=follow fxAnchors=4 hud=True monsterArrows=4`；`dotnet build` 0 错 0 警、`dotnet test` **589/589**、守卫 `errors=0`（50 条既有 GS005 warning）。边界：训练房 `test_dummy` 同为 `ActorKind.Monster`，也显示为箭头。 | `scripts/host/GameViewOptions.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v52 | **第五类摆件：陷阱（§7.5.2 ⑦）** | 用户点名的摆件里只有「陷阱」是新增项（可破坏/不可破坏/可以吃/门都已有概念）。① `DungeonPropKind.Trap` 走同一条 `DungeonPropPlanner` 管线，独立随机流 `TrapSalt`，`requireConnectivity:false`（踩上去触发、不挡路），沿 `ShouldDecorate` 不进起点房；② `DungeonPropConfig` / `DungeonOptions` / `DungeonGenerationPreset` 全部加 `Traps*` 参数（随机 0~2/房）；③ 2D 画红色叉号 + 图例「陷阱」，3D 用素材库既有 `Bear Trap.glb`（高度 0.18），`DungeonCellSet` 把陷阱与奖励同列为可通行；④ `PropCheck` 新增陷阱计数与「陷阱在起点房」断言；⑤ **顺带修静默缺陷**：字符画 `B` 同时表示建筑和 Boss 地板，自检把 1215 个 Boss 地板数成建筑 —— 建筑改用 `D`。实测 `--props --seeds 20` 陷阱 20.21/图、堵路 0、压门 0、压非地面 0、陷阱在起点房 0；`dotnet test` 589/589、build 0/0、守卫 errors=0。 | `scripts/spawn/rooms/DungeonProp.cs`、`DungeonPropConfig.cs`、`DungeonPropPlanner.cs`、`DungeonMap.cs`、`DungeonGenerationPreset.cs`、`scripts/host/DungeonCellSet.cs`、`DungeonTilePieces.cs`、`DungeonTileView.cs`、`DungeonOptions.cs`、`scripts/host/debug/DungeonMap2DView.cs`、`DungeonMap2DDebugScene.cs`、`tools/dungeon_check/PropCheck.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v51 | **T9 走查回归根治：装配模块词表错配（§14.10.4）** | `--walk` 恒 `walked=False moved=0.00m`。三段探针一次定位：意图/`MoveIntent` 都有值而 `Velocity=0`，同行的 `pipeline=[...]` 显示只有输入采集与冲刺 —— `move_standard`/`aim_cursor`/`fire_primary` 整族没进管线。根因是 `Assemblies.Modules` 写能力位词（`Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`）而运行期按模块 id 比对，全程不报错；子弹也因此只生成不推进（`hitsNearDummy=0`）。修法：生成器改写模块 id 并重新生成 xlsx/json；`CharacterSession` 把 `camera_ortho_topdown`/`hud_character` 按约定登记为空模块，并对「清单有、管线无」的模块装配期 `PushError`；新增 `WalkRequiresDummyChecks`（灰盒的靶是会跑的怪物，不判「原地不动/挨打」）；顺带修掉走查报告每 1.5 s 重复输出的门闩缺失。实测 `TrainingRoom` `PASS moved=13.25m hitsNearDummy=1`、`GreyboxArena` `PASS moved=12.61m`（怪物移动属预期）；校验器 6102 项 exit 0；build 0 错 0 警；测试全绿；守卫 errors=0。 | `tools/data_pipeline/gen_characters_xlsx.py`、`data/excel/characters.xlsx`、`scripts/host/CharacterSession.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`scripts/data/CharacterContentSet.cs`、`tests/Characters/CharacterXlsxParityTests.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v50 | **房型图例 5 种 · 门格一致性自检（§7.5.2 ⑥）** | 用户点名五种房型并把「奖励房」定为特殊房的显示名。① `RoomLegendEntries` 成为五种标签的唯一来源：图例、列宽测量、自检打印都从这里取，`Special` 显示为「奖励房」（底层枚举不动，存档/回放不受影响）；② 「门」复用现有 `DungeonCellKind.Door` + `RoomDoor`，「可以吃」复用 `DungeonPropKind.Reward`，不新增第二套概念；③ 自检新增 `roomLegend=` / `doors=` / `doorMismatch=`，逐门反查 `DoorCell` 的 `KindAt`/`DoorAt`。实测 `roomLegend=起始房/战斗房/奖励房/隐藏房/Boss房 doors=10 doorMismatch=0`；`dungeon_check --props --seeds 20` 奖励 10.79/图、压门 0、压非地面 0；build 0/0、test 580/580、守卫 errors=0。 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v48 | **墙圈只画一圈（§7.5.2 ⑤）** | 人验失败：「只看到背景从灰黑变成灰蓝了，空的地方全被填充成墙了……空的地方直接填纯黑」。根因：`DungeonMapBuilder` 先把整张画布填 `Wall` 再只挖房间本体，上一版把所有 `Wall` 格都画成墙色，于是房间外的一切都成了墙。① 新增 `IsWallRing(x,z)`：墙格八邻域里至少一格是房间地面（`Floor && RoomAt>=0`）才算墙圈；② `DrawCells` 对非墙圈墙格直接 `continue`，露出的 `MapBackgroundColor` 改为纯黑；③ 自检新增 `wallRing=`（墙圈格数）与「没有任何墙圈格」警告。实测 `walls=4839 wallRing=835 wallContrast=4.13`；`dotnet build` 0/0、`dotnet test` 580/580、守卫 `errors=0`。 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v47 | **2D 地图墙圈可见性（§7.5.2 ⑤）** | 用户问「每个房间最外圈是墙壁 —— 我没看到啊？什么颜色的？」。**墙圈几何本就正确**（`dungeon_check --map --seeds 20`：漏墙样本 0/20、漏墙格 0、占地圈非墙 0/264、连通性 0/20），真缺陷是**可见性**：`DungeonMap2DView.WallColor` 默认 `#21242B`，贴在视口默认灰底上近乎不可辨。① 先按地图尺寸铺 `MapBackgroundColor`（0.04/0.045/0.06），让墙色有稳定对照面；② 墙格**整格填满**（不再留 `cell-1` 缝隙），一圈墙成为连续实心带；③ 墙格内嵌 `WallEdgeColor`（0.55/0.60/0.72）亮边。自检新增 `walls=` 与 `wallContrast=`（WCAG `(L1+0.05)/(L2+0.05)`，<3.0 报警），实测 `walls=4839 wallContrast=3.86`；`dotnet build` 0 错 0 警、`dotnet test` **580/580**、架构守卫 `errors=0`（50 条 warning 全在既有的 `DebugUiStyle.cs`）。 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v46 | **灰盒升级为游戏世界入口（§14.12.3）** | 用户：「灰盒不应该空落落，应该接轨游戏的世界系统；这个系统现在还有没有嘛？」查证：世界装配代码仍在（`CharacterSession` 内含 `TopDownCameraRig` + `AiIntentSource`），但旧入口 `scenes/main/DungeonDebug.tscn` 已在 `25e6b68` 被删、`project.godot` 无 `run/main_scene`，所以没有任何可运行入口。做法：`TrainingRoomScene` 新增 `protected virtual bool EnableFollowCamera`（默认 false，传给 `CharacterSession(enableCamera:)`），灰盒覆写为 true；固定 3/4 机位仅在未启用时执行。`SpawnDummy` 重写为 4 只真怪（goblin_grunt / goblin_archer / slime_401 / ogre_brute），落点中心/高台顶/掩体后/东侧，走同一条 `ActorSpawnRequest`，吃会话内置 AI。自检 `monsters=4/4 camera=follow actors=5/5`；build 0/0；test 580/580；守卫 errors=0。 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v45 | **灰盒试验场：多靶位 + 特效挂点（§14.12.2）** | `SpawnDummy` 改 `protected virtual`，灰盒场保留中心靶并追加高台顶 `(-6,2,-6)` / 掩体后 `(8,0,7.8)` / 场地东侧 `(6,0,3)` 三个靶（共 4 靶，同一 `ActorSpawnRequest` 造人路径）。`_Ready` 建 `FxAnchors` + 4 个 `Marker3D`（Muzzle / Impact_Center / Impact_Platform / Impact_Cover）进 `fx_anchor` 组，开放 `FxAnchor(name)` 查询；本轮不写任何 VFX。自检 `pieces=78/78 materialSpheres=9 lights=4 actors=5/5 fxAnchors=4`。**如实登记**：`--walk` 走查 `walked=False moved=0.00m`，基类 `TrainingRoom.tscn` 同样复现（非本次引入），另立 T9。 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v44 | **灰盒试验场：材质 / 光照基准区（§14.12.1）** | 北侧加 3×3 材质球（列=金属度 0/0.5/1 × 行=粗糙度 0.1/0.5/0.9，每球独立材质）+ 9 个底座 + 3 块粗糙度对照板 + 深色背景板；`.tscn` 加补光（冷）/轮廓光（暖）/材质区聚光三盏灯。自检新增 `materialSpheres=9 lights=4`，`pieces=78/78`。**踩坑**：`.tscn` 的 `Transform3D` 12 个数字是 basis 的**行**，`LabSpot` 按列理解导致光柱朝天——编译/自检全绿、只有截图能发现，已按 `Sun` 反推修正。`tools/probes/scene_shot.gd` 增加可选机位/注视点参数（向后兼容）用于近距验收。 | `scripts/host/debug/GreyboxArenaScene.cs`、`scenes/debug/GreyboxArena.tscn`、`tools/probes/scene_shot.gd`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v42 | **灰盒试验场 `GreyboxArena.tscn`（§14.12）** | 用户要求「搭建一个灰盒场景，用于我的人物、特效等测试，样子类似于 TA 求职作品中的场景」。做法是**只换场地、不新造装置**：`TrainingRoomScene.BuildGround/EmitSelfCheck` 改 `protected virtual` + 4 个 protected 只读访问器，新增 `GreyboxArenaScene : TrainingRoomScene` 只重写场地 / 自检 / 机位；新建 `scenes/debug/GreyboxArena.tscn`（24×24m，`RoomCells=24`）。场地 56 件：地板 1 + 2m 网格 22 + 墙 4 + 高台 1 + 斜坡 1 + 台阶 6 + 立柱 4 + 掩体箱 6 + 低墙 2 + 人高标尺 9，全部 `Piece_` 前缀，自检按前缀数真实节点与构建计数比对。人物 / 假人 / HUD / 走查**一行未改**（基类 `_Ready` 完成），0 行玩法逻辑。实测 headless `pieces=56/56 hero=True view=62 dummy=True dummyView=63 actors=2/2 hud=True`；`dotnet build` 0 错 0 警。 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/GreyboxArenaScene.cs`、`scenes/debug/GreyboxArena.tscn`、`docs/architecture/ARCHITECTURE.md`、`docs/tasks/BOARD.md` |
| 2026-11-30 | v41 | **测试临时目录唯一入口 `TestScratch`：修「测试写不了 %TEMP%」的假故障（§4.8.1）** | 现象：`Generated_*` / `Load_*` **13 个**用例集体 `System.UnauthorizedAccessException: Access to the path '…\Temp\biubiu-generated-…' is denied`，且**10ms 内失败、目录根本没被创建**——先怀疑过「临时目录被占用」「路径太长（现场确实有个 229 字符的残留目录名）」「ACL 写坏」，**三条全是死胡同**（ACL 显示 `H104003186\Administrator` FullControl，人工用 `New-Item` 建同一路径成功）。**真因在进程不在路径**：该环境 .NET 进程令牌缺完整性级别组（`S-1-16-*` 缺失），CLR 发起的任何文件创建/写入一律 `0x80070005 E_ACCESSDENIED`；同机 `pwsh`/`cmd.exe` 照常可写，.NET 读已有文件也正常（只有写被拒）。做了三组对照定案：net10 与 net8 一样失败（不是运行时版本）、从 CLI 与从 `cmd` 启动一样失败（不是 DSH 的 shell 管道）、`cmd /c mkdir` 成功而同路径 `File.WriteAllText` 失败（不是 ACL）。**对策**：新增 `tests/TestScratch.cs` 作为「测试往哪儿写」的**唯一**入口，不假定某个根可用，而是**逐根真写一个探针文件**再定 —— `BIUBIU_TEST_TMP` → `Path.GetTempPath()` → 工程根 `.testtmp/`（已入 `.gitignore`），全失败时抛一条带**逐根原因**的异常而不是让 13 个用例各自报「拒绝访问」。四个调用点收敛（`GeneratedContentTests` 的生成目录 / 重复生成目录 / `Sandbox` 构造 / 「缺失目录」用例改用 `NewPath` 只算不建）。**钉法**：`TestScratchContractTests.OnlyTestScratch_MayCallGetTempPath()` **读源码**断言 `tests/` 下除 `TestScratch*.cs` 外无 `GetTempPath`（故意放 `_TempOffender.cs` → 立即红并点名）；另两条钉「根真的可写」「`NewPath` 真的不建」。**实测**：修复前 `dotnet test` **13 红 / 547 绿**，修复后 **563/563 全绿**（新增 3 条契约用例）；`dotnet build` 0 警 0 错；守卫 `errors=0`。**教训同 §30.7.4**：报错指向的位置往往不是问题所在，「access to the path … is denied」把注意力全引到路径上，而真正缺席的是令牌里的一个 SID | `tests/TestScratch.cs`、`tests/TestScratchContractTests.cs`、`tests/Content/Data/GeneratedContentTests.cs`、`.gitignore`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v40 | **AI 工作流技能化（`.claude/skills`）** | 复刻 god-paint 的工作流入口为两个项目级 Skill：① `session-workflow`——把规则8 M1~M6 从「靠记得读文档」变成开工/合并时自动触发，含 Windows session.ps1 标准流程与 WSL 无 PowerShell 时的 git 等价命令（未执行项必须如实上报）；② `drive-task`——`/drive-task <需求>` 需求驱动闭环（读入口 → 拆 3~7 个可验收任务 → `docs/tasks/BOARD.md` → 申领 → 一个任务一个 worktree → deepseek-coder/verify-green 分工 → DoD → finish → push），并保留 god-paint 两条核心纪律「能自动核验的不推给人」「人工检验点只写最终效果」。新增 `docs/tasks/BOARD.md` 为唯一任务真源（纯 markdown，不引入 tasks.py/hook）。**不搬**：`hipaint-ui-reference`/`module-ui`（另一工程的 UI 框架与反编译参考）、`device-connect`（无 Android 真机链路）、`branch-release`（本工程分支模型是 main + session worktree，无 `dev_*`/`v_*`）。 | `.claude/skills/session-workflow/SKILL.md`、`.claude/skills/drive-task/SKILL.md`、`docs/tasks/BOARD.md`、`AGENTS.md` |
| 2026-11-14 | v39 | **重新生成真的重掷 · 房间任意形状（SDF 并集）（§30.7）** | 用户两条要求：「重新生成没有变化」「房间不应该是纯正方形，可以是任意形状的SDF函数」。① **「重新生成」在数学上是空操作**：`seed = (sceneSize*73856093) ^ (fusePct*19349663)`，按钮完全没参与 —— 两个滑条不动就永远算出同一张图，按钮等于重画。加 `_reroll` 作第三随机源（`^ reroll*83492791`），**按钮必换图、滑条路径不碰 reroll**（否则「拖回去」也会变图，那是另一种不可复现）。验收靠 `ReportRegenDiffers()` 连按三次比 `ExportArt()` 字符串 + 旧公式对照：旧 **5 次按键 → 1 张图**、新 **→ 5 张**；真机 headless 跑 `DungeonMap2D.tscn` 得 `regen[三次按键 art=(8645,8649,8832) …=True]`。② **「任意形状」是加法不是重写**：房间在下游只以 `RoomDraft.Cells`（栅格化格集合）存在，墙圈/门/连通性/道具都不知道矩形这回事，所以在源头 `GrowIrregularShape` 里往主矩形外再并 1~2 个 `Box`/`Ellipse` 副基元（重叠比 0.5 保证连通）即可，下游 **0 行改动**。③ **长出形状踩到的五个坑**（逐个实测红过）：副基元栅格化成一格宽的脖子尖端（123/200 种子）→ `KeepLargestOrthogonalComponent()`；残留 1 格尾巴 → `PruneDanglingCells()`；**用 `room.Bounds`（主矩形）而不用真实格的包围盒做融合判定** → `CellsBounds(...)` 全面替换；副基元越过走廊带贴死邻居（77/200）→ `SetClipBounds` 按四方向预算硬夹；并集接缝留空洞 → `SealHolesAgainst()` 逐圈往「碰自己不碰别人」的格长，**认领必须按 `SealId` 大者赢仲裁**（不仲裁则两房相撞或都不封，种子直接生成失败 123/200），且封完要再剪一次尾巴。④ **一次「量错自己」的教训**：`占地圈不是墙的房间` 卡在 246/2646 不降而墙圈体检是 0，打样本才发现「破圈格」指向的**是另一间房的地板**、两房互为对方的失败原因。两层原因：`DistanceToRoomCells` 收到的 `mx/mz` 是**地图坐标**却拿去比布局坐标 `room.Cells`，`maxD` 恒为 0 → `d > ring` 永不成立，判据形同虚设；修正后判据首次生效，剩下 32/392 全是**斜角相切**（`CountWallRingViolations` 早已放行 diagonal，`MeasureFootprints` 没同步口径），补 `IsDiagonalOnlyContact` 后归零。**246 个「缺陷」里 246 个是量错了，0 个是真的。** ⑤ `Translate`/`MergeFrom` 改为「移动基元与 clip 边界后重新栅格化」而非搬 `Cells` 数组（逐格平移会让跨房回滚把旧地板与新区间取并集，房间越滚越大乃至清空）。⑥ 新增形状统计：**「非正方形」392/392、多基元 86、单基元非正方形 306、纯正方形 0**。**实测**：`--seeds 200 --map` → 生成 200/200、连通性 0/200 不合格、漏墙样本 0/200 漏墙格 0、**占地圈非墙 0/2646**、占地边长从 **20** 起；`dotnet build` 0 警 0 错、`dotnet test` **560/560**、守卫 `errors=0` | `scripts/spawn/rooms/RoomDraft.cs`、`scripts/spawn/rooms/FreeSizeRoomDungeonPlanner.cs`、`scripts/host/debug/DungeonMap2DPanel.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs`、`tools/dungeon_check/MapCheck.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-14 | v38 | **面板只留两个变量 · 房间下限 10 格 · 墙圈计入尺寸（§30.6）** | 用户三条要求：「右侧可变量太多了，全部改成随机无法拖动。场景大小可以设置。房间大小我不是说也是随机吗？而且核心的融合率也没有体现出来」「房间最小就是10格子」「如果生成是10x10的房间，那么实际显示计算应该加入墙壁，变成12x12，上下左右各多出1行作为墙壁」。① **面板只剩两个滑条**：场景大小（48..160，默认 **96**）与融合率（0..100%，默认 50%）；房间数/尺寸/特殊房全部由 `RollParams(seed)` 掷骰，种子 = `(sceneSize*73856093) ^ (fusePct*19349663)`。② **`RoomSideFloor = 10`**（单间地板边长下限），**融合率同时抬下限与上限**：`GrowthCells(f) = round(f*6)`，`Min = 10 + G`、`Max = max(14, Min) + G` → 融合率 0/0.25/0.5/0.75/1 对应抽签区间 10..14 / 12..16 / 13..17 / 15..20 / 16..22；实测融合房数 0 → **40/40 种子全有融合**。③ **墙圈是结构性的**：画布先整张填 `Wall`、再只挖 `room.Cells` 成 `Floor`，播种容量按 `footprint = 地板 + RoomWallRingCells*2` 算 —— 所以 10×10 地板真的占 12×12。`--fuse 0` 档报告直接写出「地板 10×10 → 占地 12×12 的房间数 = **24**」，占地边长直方图从 **12** 起。④ **新增验收指标「每个房间四周恰好一圈墙」**（`MapCheck.CountWallRingViolations`）：逐房间逐格八方向探邻居，墙/障碍放行、门/秘道/走廊视为墙上开口放行、同房间地板放行、**其它房间的地板才算漏墙**；斜角单独豁免（SDF 凸角必然斜对）。配套 `MeasureFootprints` 直接在地图上量「地板包围盒 + 一圈墙」的占地。**实测**：`dungeon_check --seeds 200 --map` → 连通性 0/200 不合格、**漏墙样本 0/200、漏墙格 0、占地圈非墙 0/1523**；`ladder`（96/128 × 5 档 × 40 种子）10 格全绿 `planFail=0`。⑤ **工具默认配置同步**：`tools/dungeon_check` 的 `DungeonOptionsDefaults`/`BuildConfig` 从 24×24 / 40×40 改到 **96×96 / 房间 10..14** —— 旧的 24×24 连一间 12×12 的占地都放不下，工具全绿也不代表实机能开。**两处「拿错口径」的教训**：`RoomSalt` 存的是**布局数组下标**而非 `room.Id.Slot`（融合会把草稿从数组里删掉，两者此后不再相等），用槽位号比会把自家地板判成别人的（200/200 全红）；走廊是「墙上的洞」而不是漏光，第一版把它算进漏墙导致每条走廊转角都报错 | `scripts/spawn/rooms/DungeonConfig.cs`、`scripts/spawn/rooms/FreeSizeRoomDungeonPlanner.cs`、`scripts/host/debug/DungeonMap2DPanel.cs`、`tools/dungeon_check/MapCheck.cs`、`tools/dungeon_check/Program.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v33 | **2D 房间独立封闭 + 贴紧概率融合：间隙下限 3 → 0，0 即融合（§14.8.1b，取代 §14.8.1）** | 用户否定「共享一道墙」方案（原话：「没必要共用一道墙了，类似元气骑士的地牢，每个房间都是独立固定的房间，有墙壁围起来……如果紧贴，就融合房间，可以多个房间融合」）。① **墙环含四角**：`InRoomZocOf` 判据 `0<dx<2 && 0<dz<2`，画布初始全 `Wall`、只刷房间本体，墙角天然被包住；`margin` 硬下限 `WallRingCells=1`。② **间隙 0 的语义是「合并」不是「贴住」**：`N=1/2` 拓扑上不可能铺通道（`N=3` 才是最小可行值，因 `A地板→①A墙环→②邻房墙环→B地板`），故 `MinOpenGapCells=3` 为硬门、`HasTooNarrowGap` 在出口拒绝；`MinRoomGap` 默认 **3** / `MaxRoomGap` **4**。③ **生长期融合** `TryFuseGeometry`：两矩形并集面积 == 各自面积之和（无洞）才融合，`Draft.AddFused` 原位替换、**`Count` 不增长**。④ **一轮静默失效**：面积判据曾按闭区间写 `w=x1-x0+1`，而 `Bounds` 是半开区间 → `w*d > 面积和` 恒成立，**融合永远不发生且零报错**（实测 `area=40 sum=32`），改成 `w=x1-x0` 后立刻出现 `8x4`/`4x8` 巨房间；同一口径错误在本模块已踩第二次。⑤ **顺带修两个真缺陷**：`CarveWalk` 的 `if(!InRoomZoc(...)) return;` 让走廊中段从不被挖开（走廊格 4404→46、`AllRoomsReachable` 判几乎所有布局不连通）；`CarveWalk` 补回 owner 感知。**验收**：150 种子 × 24×24、间隙 3~4 → 房间 1213 / **融合巨房间 70** / 走廊 4331 / 墙洞 0 / 过窄 0 / 秘密错位 0 / 地图问题 0 / 失败种子 **0**；`dotnet test` **560/560**；build 0 错；守卫 `errors=0`。清理 `IsDoorHoleOf`/`RoomClearance`/`IsInsideRoom` 死代码，`DoorHole`/`FindOutsidePath` 收回 `private` | `scripts/spawn/rooms/BranchDungeonPlanner.cs`、`scripts/spawn/rooms/DungeonMapBuilder.cs`、`scripts/host/DungeonOptions.cs`、`tools/dungeon_check/Program.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v31 | **2D 房间被墙包住：共享边 = 一道墙 + 一个门洞（§14.8.1）** | 用户报「每个房间不是全封闭的，灰色的墙理论上应该包住整个房间」。**根因不是没画墙，是墙被通道替换**：DungeonMapBuilder 第 2 步对每条链路 FillLine(..., Corridor)，而 TryLinkSegment 取的正是「两房共享墙那一列/行」（`direction == East ? ax1 : ax0`），于是整条共享边被刷成 `Corridor` 色 `(0.62,0.63,0.66)`（比 `Wall` 的 `(0.13,0.14,0.17)` 亮，读作「浅灰的墙」）——**8 格通道 ` , ` + 1 格门 `+`，没有一格是墙**。`Corridor` 的注释（「门外的缓冲格，两房共存这一行」）说明设计意图一直是共享一道墙，实现从未做到。**修复按用户裁定**（「规划阶段允许房间贴边；没贴边的地方要有墙；贴边共用一个墙即可」）：① 第 2 步**整段删掉**，画布初填的 `Wall` 保留 → 两房共享那道墙；② 门照旧写 `Door`（门就是墙上的开口，本身可走）；③ 新增 `SealLinkGaps` 只在门**没落在墙线上**时才补**一格**门洞（`onlyIfWall: true`），正常贴边布局补 0 格。**实测（7 种子）**：非秘密链路共享边上的非墙格 **95/95 条从「整条」降到 0 格**；地图 `Corridor` 格数每种子数百 → **0**；`DungeonMapCheck.Inspect` 问题数 7/7 **仍为 0**（连通性没被墙打断，门格 22~38）。**测量口径的坑（如实记录）**：按「房间外一圈必须是 Wall」量出 1000 个「洞」全是**误报** —— 贴边那段外围是**邻居房间自己的地板**（如 R0 宽 12 / R1 宽 10，R1 覆盖的格 `roomSalt==0`），符合「贴边共用一道墙」；另 `ToArt()` 输出的是**房型符号** `c $ h B` 而非 `. , #`，看字符画别把 `c` 当走廊。**范围**：只改 2D 栅格化，3D 铺砖层与玩法寻路未动 | `scripts/spawn/rooms/DungeonMapBuilder.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v32 | **调试自由漫游摄像机（§27）+ 生成物接线全通** | 用户要「Debug 摄像机，启用后自由漫游」，同时报地牢调试场景启动即炸。① **启动报错根治**：`CharacterContentSet.BuildFromGenerated` 只读前 4 张表，`Assemblies`/`VariantAssembly`/`VisualPacks`/`CameraPacks`/`InputPacks` 五张**从未被读**、也从不调 `Assemblies.Resolve`，于是 `CharacterSession` 查 `test_hero` 得到「已解析的变体：〈尚未解析〉」。补齐五张表的填充与收尾 `Resolve`，并把「技能包必须在 Flush 之前按 builder 查表」这条前提放宽。② **`SkillId` 段位解码写错**：`1401` 被算成 slot 4（应 5）。`1000 + slot·100 + serial` 里百位是**零基**段号，且 `offset/100` 对 `1001` 得 0 是地板除；改为 `serial = offset % 100`、`slotNo = (offset - serial)/100`，返回 `slotNo + 1`，并用 `SkillLoads.Slot` 列做**交叉校验**（两说不一致即抛，不再静默取其一）。③ **日志不再说谎**：以前把「槽位号非法（行丢了）」与「kind 还没实现（行在、施放是空操作）」混成一条 `skipped`。`ContentSkillSet.BuildWithReport` 拆成 `skippedSlots` / `placeholderSlots`，两条告警各自说清后果。④ **调试自由漫游相机落地**（新增 §27）：`DebugCameraOptions`（全部数值走 Resource）+ `DebugFreeCamera`（四态状态机 `Inactive/Active/Disabled/Stalled`）+ `DebugCameraSelfCheck`（`--debug-camera-probe` **18 项**，全部读回 `Camera3D` 真实位姿）+ 宿主 `--debug-camera` / F10 热切换；启用时**同时**挂起棋盘跟拍与 `CharacterSession` 随拍——否则两套相机抢 `Current`，表现是「按 W 没反应」。⑤ **把飞行数学抽成零引擎的 `DebugFlight`**（`scripts/core/Camera/`）并写 11 条裸用例：宿主层不被测试工程编译，方向类错误只能靠“看画面”。**这层立刻兑现价值** —— 用例抓到并修正了**两处**方向错误：前进沿局部 `+Z`（按 W 会倒退）、绕 Y 旋转符号与 `Forward` 相反（yaw=+90° 时按 W 往 +X 飞）。**验证**：`dotnet build` 0 错 0 警；`dotnet test` 559 → **560 全绿**；`--debug-camera-probe` **18/18**；headless 主场景 120 帧 **0 ERROR**；架构守卫 `new=0 existing=0 errors=0 warnings=50`（50 条全为既有，本轮文件零命中） | `scripts/data/CharacterContentSet.cs`、`scripts/data/CharacterAssemblySpec.cs`、`scripts/host/composition/ContentSkillSet.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/DungeonDebugScene.cs`、`scripts/core/Camera/DebugFlight.cs`、`scripts/host/debug/DebugFreeCamera.cs`、`scripts/host/debug/DebugCameraOptions.cs`、`scripts/host/debug/DebugCameraSelfCheck.cs`、`project.godot`、`tests/Camera/DebugFlightTests.cs`、`tests/Characters/CharacterGeneratedPathTests.cs`、`tests/Characters/SkillPlaceholderLoggingTests.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v33 | **「加了 --debug-camera 却无法漫游」根因根治（§27.8）+ 键位接线自检补齐** | 用户报「我运行 DungeonDebug 无法漫游！」。**功能一行代码都没错，错在它从没被打开**：① **根因 `OS.GetCmdlineUserArgs()` 只返回 `--` 之后的参数** —— `godot --path . --debug-camera` 里的开关落在 `--` 之前，被归进 `OS.GetCmdlineArgs()`，`GetCmdlineUserArgs()` 返回**空数组**，`Array.IndexOf(...)>=0` 恒 false，相机永远不建，**不报错不告警日志连一行都没有**（实测 `ARGPROBE user=[] all=[--debug-camera] enabled=False`）。新增唯一入口 `DebugUserArguments()`（合并两段），全场景 **11 处**调用一律改走 `HasDebugArg` / `FindDebugArgValue`，覆盖 `--debug-camera` / `--debug-camera-probe` / `--debug-camera-height=` / `--hero-variant=` / `--shots` / `--shot-plain` / `--smoke-bullets` / `--hero-fire` / `--camera-probe`；**两种写法都认**，文档不再要求 `--`（旧 §27.5 写成 `-- --debug-camera` 恰好掩盖了这个缺陷）。② **第二接缝**：`Current=true` 只在创建那一刻成立，而 `BoardFraming.Apply` / `TopDownCameraRig.ApplyStaticProjection` / `TryFocusRoom` 三处每帧会写它；`TickDebugFreeCamera` 改为**每帧**复查 `if (!Current) MakeCurrent()`，并停掉会话跟随相机。③ **诊断行**：开启后每 60 帧打「live 相机名（调试相机在拍｜★ 不是调试相机，已被顶掉）+ 机位 + 投影」，三种失败长相（没启用 / 被顶掉 / 没输入）从此一眼可分。④ **补齐被漏掉的自检层**：原先八项全走 `SetPose`，注定看不见「按键没接线」。新增第 ⑨ 项**键位接线**，分两层 —— ① 动作→位移（`ActionPress`+`Tick`+读 `GlobalPosition`，**任何模式都判定**） ② 物理键→动作（`ParseInputEvent` 后查 `IsActionPressed`，**headless 下 SKIP**）。**踩坑记录**：headless 下 `ActionPress` 生效、失效的只有事件派发，一开始拿它当「输入可用」判据导致 headless 永远判红（真问题被淹没），改为直接**行为探测 `ParseInputEvent`**，不用 `DisplayServer.GetName()`（实测 `--display-driver windows` 会建真窗口而名字仍报 headless）。**验证**：窗口化 `PASS 前进动作按下后相机机位真的变了 \| Δ=6m strength=1 state=Active`、`21 项检查 0 失败`；headless 21 项 0 失败（1 项 SKIP）；`dotnet build` 0/0；`dotnet test` **560/560 全绿**；headless 主场景 120 帧 **0 ERROR**；架构守卫 `new=50 existing=0 errors=0 warnings=50`（与基线同，本轮文件零命中）。**同时修**：`tests/BiuBiuOrigin.Tests.csproj` 里 `scripts/core/Camera/DebugFlight.cs` 被 `CoreSourceGlob` 与单独 `Compile` 重复收录（`NETSDK1022`，v32 合并后测试工程整个编不过），删掉多余那条、保留说明注释 | `scripts/host/DungeonDebugScene.cs`、`scripts/host/debug/DebugCameraSelfCheck.cs`、`scripts/host/debug/DebugFreeCamera.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v35 | **点房间地牢生成：推翻全部房间算法重写（SDF 并集 + 六步流程，§28）** | 用户判定上一版「完全失败」，要求「推翻所有房间生成算法重来」，并钦定六步：①随机房中心 ②每房随机大小（边长 6 ⇒ 占 6×6，外圈再补一圈墙 ⇒ 7×7）③两中心距离 < 两边长之和 + 2 则融合 ④生成完毕再随机分配房间属性 ⑤再随机分配奖励等房内物件 ⑥最后就近连边（图状）、门开在墙中间。三条澄清把实现从「矩形 + 生长期」整体换掉：**(a) 形状走 SDF**——房间 = primitive 并集（`min`），融合 = 追加 primitive 后 `RecomputeBounds()` + `Rasterize()`，以后加形状只加一个 `SdfKind`；**(b) 融合率控制「靠多近」而不是「融不融」**——相交必融，`RequiredClearance = round((1 - FuseChance) * MaxClearanceCells)`，`FuseChance=1` 时平均 4.6 个巨房间属预期；**(c) 门取 SDF 边界上离目标房最近的点**——`RoomDoor.Cell` + `NearestBoundaryCell()` 在规划期算一次，一条链路两端可落在不同格。**四类「不报错只表现不对」的事故**：① `Bounds` 是**半开区间**，面积/融合判据写成 `x1-x0+1` 恒假且零报错；② **包围盒 ≠ 真实形状**——`RoomPlan` 新增 `Cells`/`Shapes`，填充/门洞/占位/连通一律按 `Cells` 走；③ **死角判据度数语义不一致**——统一为 `IsWalkable()`；④ **重连种子取错**——改为全场单遍、以起点房中心为种子。**布局合法 ≠ 地图可玩**：`Plan()` 内建 `Build()` + `Inspect()` 门禁，任何问题换随机分叉重试。**隐藏房退化为普通房间**，隔离检查移出 `Validate`。v1 `BranchDungeonPlanner`（2105 行）**删除**，5 处消费者切换；`DungeonOptions` 新增 `RoomSideMin/RoomSideMax/FuseChance`（默认 4/8/0.5）。**验收**：build 0/0、测试 **560/560**、`tools/dungeon_check` 200 种子「全部断言通过」（PlayerStart 200 / BossSpawn 200 / Reward 207 / Spawn 1032 / Prop 152）、5 档融合率 × 80 种子 = 400 图 `plan fail = 0` 且 `map problems = 0`、守卫 `new=50 existing=0 errors=0`（50 条 warning 全在他人 `DebugUiStyle.cs`，本轮文件零命中）。详见 §28 | `scripts/spawn/rooms/{PointRoomDungeonPlanner.cs,DungeonSdf.cs,RoomDraft.cs,DungeonLayout.cs,RoomHandles.cs,DungeonConfig.cs,DungeonMapBuilder.cs,DungeonMapCheck.cs,DungeonValidation.cs,GridContentPlanner.cs}`、`scripts/spawn/rooms/BranchDungeonPlanner.cs`（删除）、`scripts/host/{DungeonOptions.cs,DungeonDebugScene.cs,TileDebugScene.cs,debug/DungeonMap2DPanel.cs}`、`tools/dungeon_check/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v34 | **F1 热切换漫游（§27.9）** | 用户要求「我需要 F1 键启动漫游」。开关本来就有、绑在 F10 上，本轮把 F1 加成**主键**而非替换：`debug_free_camera` 同时绑 F1（`4194332`）与 F10（`4194341`），C# 只认动作名，**改键只动 `project.godot`、代码 0 行**（规则7 ≤2 文件）。顺手修两处静默失效：① **开关只挂在 `_UnhandledInput` 上**——那条路只有事件没被 HUD/人物输入/`TopDownCameraRig` 吃干净才走得到，现改 `_Process` 每帧 `IsActionJustPressed` 轮询 + 原路径保留，两条路互为备份；② `_UnhandledInput` 里 `_freeCamera!` 是空引用风险（`!` 靠调用方时序兜），改显式 `is not null`，且只在相机真的存在时才消费右键拖拽、不再 `return` 吞输入。**验证**：用 `InputMap.EventIsAction` 做纯数据比对（绕开 headless 不派发输入事件的坑）——`F1→动作=true`、`F10→动作=true`，并加**对照组 `J→动作=false`**（只测 F1 为真无法区分「绑好了」与「接受任意键」）。build 0/0，测试 **560/560**，守卫 `errors=0` 零命中，自检 **21/21**。**如实说明**：仍无法自动化证明真按物理 F1 后画面切换（抢不到窗口焦点），已证明 F1→动作→接管→位移三段各自成立，请手测。详见 `ARCHITECTURE.md` §27.9 | `project.godot`、`scripts/host/DungeonDebugScene.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v27 | **t13 `data/generated/` 生成链落地 + ADR（§4.10）** | **此前没有派生物**：运行期读 `CharacterContentSet` 的 C# 内置副本，xlsx 只被校验器与测试读。本轮四件事：① **生成器** `tools/data_pipeline/gen_content_json.py`：4 行表头 / `#data` 口径**复用校验器**（不另写一份解析），把两份 xlsx 的**全部 Sheet 原样**渲成 JSON（`columns` + `rows`，行按全列字典序、浮点 `repr` 最短往返、`ensure_ascii=False`、UTF-8 无 BOM / LF），**同一份 xlsx 重跑逐字节相同**（用例双向断言）；`--check` 可做「生成物是否与表同步」的 dry-run。② **加载器** `scripts/data/GeneratedContentSet.cs`（**运行期唯一内容入口**，落在 `scripts/data/` 而不是 `scripts/host/` —— 后者不被测试工程编译，验证不了失败路径）：缺目录 / 缺单个文件 / `schemaVersion` 不符 / `formatVersion` 不符 / 未知根属性 / 行里出现列清单外的列 / 带 BOM / 非法 JSON **七类坏输入全部抛中文 `ContentLoadException` 并带绝对路径与两边数字**，永不返回空内容集（红线 15）。③ **唯一入口裁定（红线 11）**：`BuildBuiltinV1()` **不删、降身份**为「测试用兜底 + 生成物对照尺」，运行期改由新增的 `CharacterContentSet.BuildFromGenerated()` 填充；两个宿主场景（`DungeonDebugScene` / `TrainingRoomScene`）迁到 `BuildFromGeneratedFiles()`。不删的理由写在 §4.10.3：它同时是 `CharacterXlsxParityTests` 的被比对方（删掉 = 拆掉「表 ↔ 运行期」唯一防漂移机制），且让 510 个用例不依赖外部 Python 进程；并给了**真正可删的退出条件**。机器判据：用例扫 `scripts/**`（排除 `scripts/data/**`）禁止 `BuildBuiltinV1(` 调用点。④ **踩到并修掉一个真缺陷（自测抓的）**：初版加载器把两份生成物的表压成一张全局「表名 → 表」，第一份合法生成物就撞 `_Meta` 重名 —— 不是坏数据，**是契约定错了**（`StatPacks`/`VisualPacks` 在两份 xlsx 里各有一份，同构不同内容）。改为**表名作用域 = 工作簿**（`RequireSheet(document, sheet)`），并加用例钉住「跨文档同名的三张表各自独立可查且内容不同」。**验收**：生成器 `--check` exit 0；`dotnet build` 0/0；`dotnet test` 510 → **525 全绿**（新增 15 条 `GeneratedContentTests`）；架构守卫 `new=50 existing=0 errors=0 warnings=50`（与基线同）；校验器 `OK: 6102`。**如实说明**：`Assemblies`/`VariantAssembly`/`VisualPacks`/`CameraPacks`/`InputPacks` 五张表**仍未接进运行期**（与运行期是不同词汇，无一一对应），登记为 §4.10.5 的 OQ-1/2/3 待裁；`data/generated/` 仍**不入 git**，干净检出后须先跑一次生成器。ADR 全文见 **§4.10**（D1~D9 决策表 + 加载时机表 + 未决项） | `tools/data_pipeline/gen_content_json.py`、`scripts/data/GeneratedContentSet.cs`、`scripts/data/CharacterContentSet.cs`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/debug/TrainingRoomScene.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`tests/Content/Data/GeneratedContentTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | t10 | **表↔镜像 parity 盲区补齐 + 死数据列机器判据 + 两处「文档说查了其实没查」订正** | ① **死数据列检查（红线 13）落地为机器判据**（`tools/data_pipeline/validate_content_xlsx.py`，新增约 700 行）：判据不硬编码任何列名，按「字符串键 / 标识符读取位置 / 转存到组件字段后下游是否有读取方」四种可机读形状判定；覆盖全部表全部列；19 条**被打印的豁免**（`DEAD_COLUMN_EXEMPTIONS`，每条写明「为什么暂时没有消费方 + 预计由哪个任务补」），且反查「清单里的列在表里已不存在」直接报错，防白名单腐烂。**变异自证**：删掉 `BulletSpeed` 一条豁免 → 校验器精确报「死数据列（红线 13）：本列有非空数据（首次出现在第 6 行），但 scripts/ 下没有任何代码读取它」exit=1 → 恢复后 `OK: 5380` exit=0。② **§26.9-3 订正：死列是 5 个不是 7 个** —— `SpreadDegrees`/`PelletsPerShot` 实测是活的（经 `MuzzleLaunch` 到 `FireProjectileSkill:218/225`），原文把它们列进死列是错的。③ **新增跨表检查 `check_weapon_cooldown_matches_skillload`**：两张表表头都写着「`Weapons.ShotCooldown` 必须 == `SkillLoads` 左键行 `CooldownSeconds`」，但此前**一条都没查**，两边已漂移（`player_kit` 0.15 vs `pistol_basic` 0.12，运行期症状是表里改了冷却不生效）。**变异自证**：改坏 `pistol_basic` → 校验器精确报出两处「与武器行不一致」并给出两表各自行号列号。**覆盖边界如实写明**：`club_goblin`/`bow_goblin`/`maul_ogre` 在 `SkillLoads` 里 `WeaponId` 为空，本检查管不到，靠 parity 用例守。④ **`CharacterXlsxParityTests` 补 3 条双向用例**（武器逐字段 / 技能包逐字段 / 五张无表侧读取器的表如实判「parity 未建立」），报错文本一律「哪张表哪一行哪个列、期望值 vs 实际值」；**parity 变异自证**：把镜像 `pistol_basic` 冷却改成 0.77 → 两条独立用例同时红。⑤ **修出的真实数据缺陷**：`orb_elemental` 断外键（`Characters` 与 `SkillLoads` 早就引用，`Weapons` 表漏行，运行期症状「元素变体按左键没反应」）、`VariantAssembly.test_hero_elemental` 与 `VisualPacks.lit_test_hero_elemental` 缺行、`player_kit` 镜像绑错武器（绑了 `pistol_legacy` 而真表是 `pistol_basic`）、`slime_kit`/`slime_bomb_kit` 镜像借用 `goblin_kit`/`ogre_kit` 的 SkillId（真表已给 1110/1111）。测试 505 → **508 全绿**；架构守卫 errors=0（reported=103 未变） | `tools/data_pipeline/validate_content_xlsx.py`、`tools/data_pipeline/gen_characters_xlsx.py`、`data/excel/characters.xlsx`、`scripts/data/CharacterContentSet.cs`、`tests/Characters/CharacterXlsxBinder.cs`、`tests/Characters/CharacterXlsxParityTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | 缺陷修复 | **有限穿透子弹「永不过期」的静默失效 + 两张武器表的玩家可感数值差异补全** | ① **真实缺陷修复**（`scripts/combat/HitDetectionSystem.cs`）：穿透归零的跳过判据写成 `if (motions[i].PierceLeft < ProjectileMotion.Infinite) continue;`，而 `Infinite = -1`，于是「`PierceLeft >= -1`」对 0/1/2/3 **全部成立** ⇒ 有限穿透的子弹**永不停止命中**，`Pierce=3` 实际打出 35 次。改为 `if (PierceLeft != Infinite && PierceLeft <= 0) continue;`。**反向自证**：把这个修复撤回去，`PierceExhaustionTests` 立刻 2 条红、`Pierce_InfiniteNeverExhausts` 仍绿 —— 证明修复只掐有限穿透（期望行为），**没有**把无限穿透一起掐死（若连无限穿透也跳过，那是新引入的静默失效）。新增 4 条用例（`Pierce=3` 恰好 3 次且第 4 个靶子打不到 / `PierceLeft` 每命中精确 −1 / 哨兵 −1 不与合法值 0 撞 / `Infinite` 五个靶子一个不漏），**接管**搬迁时删掉的旧 `Projectile.Spent` 那个行为保障。② §26.9-3 补齐 4 行**玩家可感**数值差异（`cannon_heavy` 55 伤 14 速 → `revolver_103` 22 伤 32 速「高伤变低伤、慢弹变快弹」；`ricochet_lucky` 暴击 0.52×2.25 → `smg_102` **暴击归零**，因暴击正好在 7 个死列里；`spit_slime` 5 伤 11 速 → `smg_102` 6 伤 22 速「弹速翻倍」；`pistol_basic` 20 伤 → `pistol_101` 10 伤「伤害腰斩」）+ 共用行理由（「共用 `smg_102` 的三把枪伤害仍不同，因为最终伤害来自角色 `WeaponDamage` 数值包，恰恰证明路径是对的」）；③ 登记 `TrainingRoom.tscn` headless 退出期 `N17RendererSceneCull8InstanceE` RID 泄漏为已知问题（不加 `--walk` 同样复现、裸 `--quit` 不复现，与本轮无关） | `scripts/combat/HitDetectionSystem.cs`、`tests/Combat/PierceExhaustionTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | 契约订正 | **能力组合落地后的表格与债补记** | ① §26.2.2 的位表按实现同步五处：`Mover += MoveIntent`、`Affiliation += Mana`、`SkillCaster += ActorIdentity/ActorTag`、`Projectile` 组合位 `+= Mover`（每条都写了「少了哪个系统会静默跳过」）；② §26.9-3 补记两张武器表的现状：新增关联列 `CombatWeaponId`（外键闭合），如实列出 `Damage/BulletSpeed/RangeMeters/SpreadDegrees/CriticalChance/CriticalMultiplier/ProjectileRadius` **7 列当前无运行期读取方**，OQ-4 合并时删除 | `docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | v21 | **§26 能力组合：能力 = 组件集合的唯一声明点（契约草稿，代码 0 行）** | 用户要求「以能力=组件集合作为唯一声明点，把 Excel 的 ID 关联数值转成运行期 ECS」。**诊断（带证据路径）**：能力位只活在 `ObjectCapability`（数据侧 7 位，其中 `Emitter/Trigger/Consumable/Structure` **零读取**），进 ECS 后消失；「一类产物带什么组件」硬编码在 3 处；于是已经长出**平行契约**（子弹三套组件 `Projectile`/`ProjectileState`/都没有 + 两条推进管线）与**漏配**（`ContentSpawner` 造的子弹没有 `Projectile` ⇒ `HitDetectionSystem` 永远打不中；子弹还白挂 `Hurtbox` ⇒ 子弹能打到子弹），以及「0 兼两义」（`AmmoMax<=0`、`FlashRemaining=0`）与「1 次 Create + 7 次 Set」的原型迁移。**契约**：① `Capability`（17 个原子位 + 4 个组合位）每位对应一张固定组件集合，**唯一声明点** `scripts/combat/Factory/CapabilitySets.cs`，**唯一工厂入口** `CapabilityAssembler.TrySpawn(capabilities, in SpawnInit, reason, out Entity)`（一次 `CreateDeferred`、零迁移）；② **五条硬约束逐一配机器检查**（组件集合完全相等 / 在工厂层断言 / 迁移数增量为 0 / 每组件唯一写入方 / 新增能力 ≤2 文件）；③ 四条组件字段表（`DamageProfile`、`IncomingDamage`、`DeathState`、`MuzzleLaunch`、`ProjectileMotion` + 配套 `Lifespan`/`SpawnTrace`/`ContentSlot`），每字段写明单位·Excel 列名·默认值来源·不变量；④ 与既有组件的裁定：`Projectile`/`ProjectileState`/`ProjectileSystem` **废弃**、`ProjectileAdvanceSystem`→`ProjectileMotionSystem`、`Hurtbox` **瘦身为纯几何**（受击三字段迁 `IncomingDamage`）、`Health` 只留当前/上限（`IsDead` 迁 `DeathState`）、`WeaponStats` 降级为装配中间产物；⑤ §26.11 给 engineer 的 7 步实现清单（文件路径 + 类型名 + 构造函数签名 + 5 个验收用例）；⑥ §26.12 裁定 engineer 的 A~F 六问（声明点=静态表为真源、伤害结算三口径、`IncomingDamageSystem` 并入受击、AI 选中策略走 `ITargetSelector`、近战「无子弹」用显式空引用而非 `BulletSpeed=0`、t1 只落文档）。**如实说明**：本章是**草稿**，未改任何代码；`StatId` 核名发现**只有** `HurtInvulnTime`，闪白时长需按 OQ-3 新增 `HitFlashDuration`。 | `docs/architecture/ARCHITECTURE.md` |
> 写法：一行一句话 + 影响文件列表。只记「架构形状变了什么」，不记实现细节。
> 不更新正文但改动了工程的任务（纯美术、纯调参、纯 bug 修复）也必须在此留一行，变更摘要里注明「未改架构」。

| 日期 | 版本 | 任务 | 变更摘要 | 影响文件 |
|---|---|---|---|---|
| 2026-11-11 | v23 | **t5 怪物受击构型：无敌帧/闪白/击退/死亡从"死字段"变成真功能** | `IncomingDamage` 的四个反馈字段此前**装配期写一次、之后永不变化**，加上数值表缺行，结果是"数据里有、游戏里没有"。本轮四件事各自落地并有独立用例：① **无敌帧**由 `StatId.HurtInvulnTime` 给、`IncomingDamageSystem` 每帧递减；② **闪白**新增 `StatId.HitFlashDuration` 并给 12+4 个数值包补数据行（此前**整行不存在**，恒 0）；③ **击退**新增 `StatId.KnockbackResist = 1061`，语义定为**抵抗比例**（0 = 完整承受、1 = 完全免疫，`velocity += push * (1 - res)`），**删除** `ArmorFlat` 回退路径 —— 搬迁前代码写的是 `push * res`（当承受系数用），方向与字段名相反，而 `ArmorFlat` 全表零配置所以"永远推不动"看起来像"功能没做"；④ **死亡**由用例钉住"只发生一次、死后不再进受击流程"。**数据侧**：`validate_content_xlsx.py` 新增 `HURT_FEEDBACK_GROUP` 成组检查（任一包有 `HurtInvulnTime` 则另外两个必须存在），**一上线就抓到 4 个现存包**（`slime_40{1,2,3}_base` / `goblin_shaman_base`），检查数 5030 → **5238**，exit 0。**内核级修正**：`SystemPipeline.Build()` 末尾新增 `InitializeAll()`，对全部系统统一调 `EnsureInitialized()` —— 此前查询是**懒初始化**的，"能看见哪些实体"取决于"第一次被执行时世界长什么样"，同一份装配代码换个顺序就**静默漏掉全部实体**（实测：受击链台架上 `AdvancedLastFrame == 0` 然后在 `Advance` 里空引用；排查中先后误判归属守卫/执行器反查/Query 可变性三次，最后靠"在 `Execute` 里重建 Query 就好了"的对照实验定位到**时机**）。**`StatId` ↔ 校验器全量对账**：53 个成员对 52 个登记，差集只有 `None`（哨兵，本不该进表），反向差集与值不一致均为 0 —— 今天干净但靠人肉同步，治本方向（从 `StatId.cs` 生成 `STAT_ID_VALUES`）登记为债务，下一轮任何新增 `StatId` 的任务必须先把生成做掉。**验证**：`dotnet build` **0 错 0 警**；`dotnet test` **487 通过 / 1 失败**，唯一失败是 `EveryStatPack_FromXlsx_MatchesBuiltinValueByValue`（16 vs 14 属性），红在 captain 正在同步的 `scripts/data/CharacterContentSet.cs`（**本任务未碰该文件**，已在 §26.9 登记）；架构守卫 `new=50 existing=0 errors=0 warnings=50` exit 0（与基线逐项一致）；`--walk` **PASS** `walked=True moved=8.01m shots=14 hitsNearDummy=1 dummyDrift=0.00m` | `scripts/combat/IncomingDamageSystem.cs`、`scripts/core/ecs/SystemPipeline.cs`、`scripts/core/StatId.cs`、`scripts/combat/Components/DamageComponents.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/core/ecs/components/OfficialComponents.cs`、`scripts/spawn/rooms/DefaultRoomContentSpawner.cs`、`tests/Combat/MonsterHurtChainTests.cs`（新增 8 用例）、`tests/Combat/{MonsterArmedFireChainTests,PierceExhaustionTests,PlayerArmedFireChainTests}.cs`、`tools/data_pipeline/{gen_characters_xlsx,gen_combat_xlsx,validate_content_xlsx}.py`、`data/excel/{characters,combat}.xlsx`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | v22 | **退出期 RID 泄漏根治（§14.10.3）：`PackedScene.Pack` 是复制不是收养** | 训练房退出时稳定报 `ERROR: 1 RID allocations of type '...RendererSceneCull8InstanceE' were leaked at exit`。`--verbose` 给出两条线索：`Leaked instance: MeshInstance3D:<id> - Node path:`（**空路径** = 从未进过场景树）与 `Orphan StringName: ViewShell`（视图池预制体的名字）。根因：`CharacterSession.BuildViewShellPrefab` 用 `new MeshInstance3D` 建模板节点再 `scene.Pack(shell)` —— **Pack 只是把节点树序列化复制进 PackedScene，不收养原始节点**，模板就成了无父孤儿，每次建会话漏一个（连带它的 Mesh RID）。修法：Pack 之后立刻 `shell.Free()`。**同一个 bug 还有第二处**：`DungeonDebugScene.BuildFallbackPrefab` 的冒烟子弹预制体同样 Pack 后丢模板，泄漏更重（MeshInstance3D + BoxMesh + StandardMaterial3D 三个）。两处一并修好，两个场景实测 **零泄漏**。**排查中试错的两处已如实降级注释**：① `CharacterSession.Dispose` 补 `_views?.Dispose()`、② `ViewRegistry.Dispose` 把 `QueueFree` 改 `Free` —— 边界实验证明它们**对本泄漏贡献为零**（撤掉后仍零泄漏），但它们是「运行期换图 / 重建会话」时的正确回收，故保留并把注释改成如实描述，不谎称修了泄漏。**方法论**：泄漏类问题必须靠 `--verbose` 的 `Node path` / `Orphan StringName` 定位，靠「改一处看报错消失」会把无关改动当成修复写进历史 | `scripts/host/CharacterSession.cs`、`scripts/host/ViewRegistry.cs`、`scripts/host/DungeonDebugScene.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | v17 | **训练房验收（§14.10 就地重写）：假人转正 + 走查 + 八个静默失效根治** | 用户要求「继续灰色测试场景：一个 player + 一个假人；3D 只用占位白膜不链 glb；复用已有 HUD」，并在 ops 卸载后要求继续验证。① **假人转正**：从"纯表现节点、子弹穿过去"的欠账改成真 ECS 实体（`test_dummy` 变体 → `ActorSpawnRequest` → 与玩家同一条装配路径，阵营 Enemy），宿主仍不碰 `World.Create`（J5）。② **走查机制**：`--walk` + `TrainingRoomDrive` 按秒伪造键鼠采样，跑「走→停→开火→横移」，结论三态 `PASS/FAIL/INCONCLUSIVE`；`--render-loop` 把无窗口帧率钉到 60。实测 `PASS walked=True moved=8.01m shots=14 hitsNearDummy=1 dummyInPlace=True`。③ **六个"不报错只表现不对"的失效全部根治**（详见 §14.10.2）：`View` 未注册 + `Query` 缺列越界导致人物隐形；`CursorAimInputSource` 丢弃移动输入；`MovementSystem` 从未进管线（速度有值、位置不动）；`ResolvePlayer` 取了最后一个交付实体（取成假人）；结算条件 `!= 0` 恒真永不收口；走查判定按房间中心而非出生点。④ **意图采集声明成模块**（`input_cursor/input_keyboard/input_gamepad`），`MovementSystem` 声明 `[Module("move_standard")]` —— 让"清单说装了、实际没装"在装配期就抛错。**验证**：`dotnet build` 0 错 0 警；架构守卫 `errors=0`；截帧/走查全绿 | `scripts/host/debug/TrainingRoomScene.cs`、`scripts/host/debug/TrainingRoomDrive.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/view/CursorAimInputSource.cs`、`scripts/host/ViewRegistry.cs`、`scripts/host/view/ActorViewDirector.cs`、`scripts/host/bridge/VisualBridge.cs`、`scripts/host/control/PlayerInputIntentSource.cs`、`scripts/actor/ActorIntentSystem.cs`、`scripts/actor/ActorAssemblySystem.cs`、`scripts/actor/ActorComponents.cs`、`scripts/actor/MovementSystem.cs`、`scripts/actor/MoveAimSystem.cs`、`scripts/core/ecs/Query.cs`、`scripts/core/Skills/SkillLoadout.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-11 | v19 | **3D 方砖关卡：2D 规则 → 统一方砖 + 中房占屏 200%** | 用户要求「基于 2D 规则表现为 3D 关卡、统一方砖大小、中房占屏 200%」。① **方砖契约** `BoardGeometry`：一格 = 一个立方体 = **6.0 m**（墙高同值），「格→米」只有一个换算点；`DungeonCellSet` 把 2D 的 `DungeonCellKind` 翻译成 3D 的 `DungeonTileKind`（唯一翻译表）。② **2D→3D 单向**：`DungeonSceneBuilder` 用同一种子重跑 `DungeonMapBuilder` + `DungeonPropPlanner`，得到与 2D 地图生成器**逐格一致**的图再出方砖；不在 3D 里另写一套摆放规则（规则5 §3.4-A）。③ **尺寸重定**：砖 6 m、中房 4×4=24 m、Boss 6×6=36 m、网格 16×16=96 m（原 12 m/2 格/11×11）。④ **取景** `BoardFraming`：相机从「把整层塞进屏幕」（一格 8 px、中房占屏 20%）改为「一屏看固定高度」，实测 1600×900 下**中房横向占屏 200%**、可见 12.0 m 宽 × 6.75 m 高 × 7.79 m 纵深，一格方砖 800×693 px；纵向 308% 是 16:9 下的几何必然（两轴同为 200% 需屏幕宽高比 1/sinθ=1.155）。⑤ **素材纪律**：整格障碍物只用地形类模型（建筑会穿插），模型统一盖房型材质（这批 glb 缺贴图，不盖是纯白）；缺失/headless 时退回同尺寸实体方块。⑥ **表现参数**：环境光 0.55→0.10、太阳 1.15→1.35、地面自发光 0.32→0.05、Filmic→Linear（原值把画面压成蓝灰且墙地不分，实测亮度 79.6% 挤在 140~180 一档；调整后 52% 落在 180~220、15% 落在 60 以下）。⑦ **冒烟子弹默认关闭**（120 颗自发光子弹盖掉半屏，地图无法验收）。⑧ 启动自检打印方砖数/相机/占屏比，横向偏离 ±1 个百分点即 `PushWarning`。**如实说明**：`dotnet test` 因沙箱 testhost 拒绝访问无法运行；规则8 的 worktree 因 `.worktrees/` 在沙箱写入范围外无法创建，改动落在 main 工作区。详见 §25 | `scripts/host/BoardGeometry.cs`、`scripts/host/BoardFraming.cs`、`scripts/host/DungeonCellSet.cs`、`scripts/host/DungeonTilePieces.cs`、`scripts/host/DungeonTileView.cs`、`scripts/host/DungeonSceneBuilder.cs`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/DungeonOptions.cs`、`scripts/host/DungeonGeometry.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-10 | v17 | **相机跟随手感：临界阻尼弹簧 + 鼠标方向可调偏移（§15.8）** | 用户要求「① 相机丝滑跟随人物，要有滑动感 ② 基于鼠标（射击方向）的可调参幅度偏移」。**修两个「配置了但没接」的老问题**：① `FollowLerp` 存的是**逐帧 lerp 系数**（0.14），却被当成**每秒速率**喂给 `1-exp(-rate*dt)` → 收敛仅 ~13%/s，相机几乎不动；② `LookAheadRatio`/`LookAheadMaxMeters` **只活在 Resource 上**，从未进 `CameraPackSettings`，Excel 改这两格零效果。**做法**：把数学拆成零引擎依赖的 `scripts/core/Camera/CameraFeel.cs`（`grep -c "using Godot"` = 0，故 `tests/` 那条「不引 GodotSharp 也能编 `scripts/core/**`」的结构性守卫继续成立），`TopDownCameraRig` 退化为薄壳。跟随改用**二阶临界阻尼弹簧**（zeta=1，解析解 `x' = target + (A+B*dt)*e^(-w*dt)`），位移严格单调、**过冲恒为 0**、任意 dt 稳定；瞄准偏移独立弹簧 + 死区（边界连续、`[dz,1]` 重映射到 `[0,1]`）+ 封顶。**数据层**：`CameraPacks` 5 列 → 7 列，`FollowLerp` **改名** `FollowRatePerSecond`（语义从「系数」变「速率」，改名而非加列，让旧调用点编译期就断），新增 `LookAheadRatio`/`LookAheadMaxMeters`；`follow_std 10.0/0.18/1.6`、`follow_heavy 7.0/0.14/1.4`、`follow_fast 14.0/0.24/2.0`。**踩坑（记下来别再犯）**：速度必须取自解析式，**禁止**用 `(x_next-x)/dt` 反推——后者在起步段把「位置被阻尼缩回的部分」当速度再喂回去（正反馈），实测 60 帧后发散到 **2,355,357**。**验证（两层）**：① 纯函数测试 26 用例全绿 + **4 个变异全部被抓**；其中「1 秒终点残差」原理上区分不了弹簧与固定 lerp（lerp 残差 1.5e-5 反而更小），**只有中段 0.15s 才暴露 1.27m 差异**，故帧率守卫职责交给三点检查。② 新增引擎内探针 `--camera-probe` 8 项全绿：人物移动 5m 后 `focus` 距新位置 **0.0029m**、瞄准 ±X 时偏移 **+1.5903/-1.5903**（摆动 3.1807m、不超 1.600m 上限）；同样做变异（改成跟出生点 → 偏差恰好 5.0000m；改成常数偏置 → 符号不变号 + 超上限）。**最关键的教训**：第一版探针让人物**静止**就断言「focus 贴着人物」，**变异测试骗过了它**——人物不动时「跟」与「不跟」观测值完全相同，必须**制造真实位移**才能让命题可判定。**已知债务（刻意不做）**：`CameraPacks.Height` 被灌进 `PitchDeg`、`FovDegrees` 从未被读——修它会改掉所有镜头俯仰角、污染本轮调参的因果判断，单独排期。**测试** 382 通过 / 3 失败，3 失败经 stash 纯净基线对照证实与相机无关（另一会话 `characters.xlsx` 在途改动）；架构守卫 **0 error / 0 warning** | `scripts/core/Camera/CameraFeel.cs`、`scripts/host/view/TopDownCameraRig.cs`、`scripts/host/GameViewOptions.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/debug/CameraFollowSelfCheck.cs`、`scripts/data/CharacterAssemblySpec.cs`、`scripts/data/CharacterContentSet.cs`、`data/excel/characters.xlsx`、`tools/data_pipeline/gen_characters_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`tests/Camera/CameraRigTests.cs`、`tools/probes/camera_follow_probe.gd`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-10 | v16 | **训练房（§14.10）：一间灰房 + 一个人 + 一个假人** | 用户要求「做一个3D测试场景，只有一个灰色房间，四面有墙，地板是斑马网格，一个人物，一个测试假人」。新增 `scenes/debug/TrainingRoom.tscn` + `scripts/host/debug/TrainingRoomScene.cs`（约 380 行）。① **场地**：`RoomCells×RoomCells`（默认 8×8、1m 格）逐格 `BoxMesh` 拼棋盘格地板（`(x+z)&1` 深浅灰交替），四面墙独立尺寸封住四角；房间大小/格数/墙高/配色**全部 `[Export]`** 可在 Inspector 改。② **人物**：整块交给 `CharacterSession` + `test_hero` 全套（复用组合根，不另写一个人），本场景 0 行玩法逻辑。③ **假人**：用户明确选「先只要站着的模型、打不动」→ 做成**纯表现节点**（胶囊身体 + 球头），**不进 ECS**、子弹直接穿过；这是**写在文档里的有意欠账**，要可打时换成 `ActorSpawnRequest` 即可。④ **素材**：全部几何体 + 纯色材质，**不引用 `素材/` 任何 `.glb`**，与 §17.10.1「全部先跑白模」一致。⑤ **两个坑**：`CharacterSession` 构造时自己装系统并调 `pipeline.Build()`（宿主再 `Add` 会重复移动/抛异常）；自检不能在 `_Ready` 数 `Player`（要到第一次 `Tick` 才出生，会误报「没出生」），改延迟 5 帧。**验证**：`dotnet build` 0 错 0 警；架构守卫 `new=0 existing=0 errors=0 warnings=0`；headless 实跑自检 `floors=64/64 walls=4/4 dummy=True parts=2 hero=True`。 | `scripts/host/debug/TrainingRoomScene.cs`、`scenes/debug/TrainingRoom.tscn`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-10 | v14 | **全部先跑白模：占位路径清零（§17.10.1）** | 用户看了 §17.10 交回的占位配型后决定：「先全部用白模即可，占位不要使用"素材"的路径，后续需要挑选让如项目资源文件夹中。」**上一轮的问题**：占位配型虽诚实标注，本质仍是用素材库原料区假装成品——`素材/` 是美术原料区，不是项目运行时资源，路径随时会挪动（历史上 `res://素材/Characters/TestHero.glb` 正因如此不存在却静默回退白模，长期无人发现）。**本轮收敛**：① `combat.xlsx` 20 个 + `characters.xlsx` 4 个 = **24 个外观包的 `ModelPath` 全部留空**，`TintHex`/`AnimClips` 一并清空（死字段），`Scale` 保留待模型回来生效；② **包壳（Id）全部保留**当桶键用，`Objects.VisualPack` 的 26 条引用一条未改——以后挑好资产**只改 `ModelPath` 一格**，不合并成 `vp_none` 是为了不丢「手枪≠子弹≠哥布林」的分类信息；③ `vp_none` 语义收敛为「★ **永远**不要模型」；④ **校验器第 ③ 条由 error 降为 `[提醒]`**：全白模后 26 个物件会全红、校验直接失败，但删掉又会丢掉「谁还在等资产」的追踪——降级后白模能跑，同时每个待配模型的物件留一条提醒，回填即消失。**原则**：「暂时没有」要能被看见（提醒清单），「永远没有」要能被声明（`vp_none`），两者都不能靠空着表达。⑤ 改动落在**生成器**（`gen_combat_xlsx.py`/`gen_characters_xlsx.py`）而非手改 xlsx，表由生成器重新产出。**验证**：校验 **4510 项通过** exit 0（含 23 条「等配模型」提醒）；`dotnet build` 0 错 0 警；`ContentBinder` 20 个用例全绿；全套 374 通过 / 2 失败（两条均为另一会话 `CharacterContentSet.cs` 在途改动，已用备份表对照复现，与本轮无关）；架构守卫 `errors=0`，5 条 GS005 全在 `CharacterContentSet.cs`（另一会话），本轮文件零命中 | `tools/data_pipeline/gen_combat_xlsx.py`、`tools/data_pipeline/gen_characters_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`data/excel/combat.xlsx`、`data/excel/characters.xlsx`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-09 | v13 | **模型属性收敛为唯一入口（§17.10）** | 用户问「角色/怪物/武器/子弹是否有模型属性？能在 3D 中看到资产吗？」，随后发现真表里「有的有、有的没有」并追问「当时没抽象吗？」。**诚实的答复**：`RenderId` 从 §17 起就在，抽象没缺；真缺陷是**同一概念有三条并存写入路径**（`VisualPack` / `AssetPath` / 都不填）而**没有唯一入口**。按用户决定「删掉 AssetPath/AssetAnim，全部走 VisualPack」收敛：① 从 `ObjectArchetype`、`ContentBinder`、`combat.xlsx`、生成器、校验器删掉两列，全工程只剩 `ObjectArchetype.VisualPackId`；② **「有意没有模型」变成取值而非空缺**——特效三个 `fx_*` 填新包 `vp_none`（`ModelPath` 留空），于是「有意为空」与「忘了填」在数据上永远可区分；③ 校验器三条新规则：`Objects.VisualPack` **必填**、外键闭合、**有 Actor/Weapon/Projectile 能力位的物件不许指向无模型包**（否则玩家永远看不见它且不报错）；`VisualPacks.ModelPath` 由必填改可空，但空包填 `TintHex`/`AnimClips` 报错（死字段）。检查数 2217 → **4553，exit 0**。④ 补齐 26 个物件的外观包（20 个包；新增 `vp_slime_skull` / `vp_slime_bomb` / `vp_none`）。⑤ 四个用例钉住，测试 **374 通过**（另 2 个失败是并行会话的 `characters.xlsx` 缺口，非本次）。**如实说明**：视图层未接（用户要求本轮只补字段与绑定），武器与子弹在 3D 里仍不渲染；素材库 301 个 `.glb` 无怪物/子弹素材，食人魔用炮台、史莱姆用骷髅/炸弹、子弹用小矿石/金币/宝石代替，`VisualPacks.Note` 逐条写明。另补 `l10n.xlsx` 缺的 `actor.player`。守卫 `new=5 existing=0 errors=0`（5 条 warning 全是并行会话 `CharacterContentSet.cs` 的既有 GS005）。 | `scripts/core/Content/ObjectArchetype.cs`、`scripts/data/Content/ContentBinder.cs`、`data/excel/combat.xlsx`、`data/excel/l10n.xlsx`、`tools/data_pipeline/gen_combat_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`tests/Content/Data/ContentBinderTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-09 | v12 | **「抽象没贯彻到底」全面体检 + 契约硬规则** | 用户发现「只有人物有模型，怪物/武器/子弹连字段都没有」并质问抽象为何没贯彻。**诊断**：抽象**不缺**，断的是"谁兑现"——`View`+`ViewAppearance` 组件与整套桥接都在且设计正确，但全项目唯一的外观注册调用只在 `CharacterSession.cs:308`（人物一条路）。**最值钱的证据链**：`combat.xlsx` 26 行全填 `VisualPack` → 校验器 4553 项全过（连磁盘文件都存在）→ `scripts/` 里运行期读取点 **= 0**。数据填满、校验通过、一个都不读。**为什么既有防线全没拦住**：编译器（组件合法只是没人 Set）、守卫 GS001~007（只查文件位置）、356 个测试（只测局部行为）、校验器（只验数据对不对不验有没有人用）、代码评审（单看每处都对，缺口在跨文件接缝）——**共同特征：每个局部都对，整体是断的**。**整改**：① 渲染接线收敛到唯一入口 `ContentSpawner.FillAppearanceBySlot`，三条产物路径（弹/人/特效）无条件经过；② 修掉真实陷阱——`VisualSlot` 默认 `0` 但 `0` 是合法外观号（"忘了配"与"配成第 0 号"运行期同义），改为显式哨兵 `UnresolvedVisualSlot = -1`；③ 新增 `AppearanceCoverageTests` 两条用例钉住"三种产物组件齐备"与"未配置仍带组件且可断言"；④ **规则升格为硬约束**：`docs/rules/03` 新增 §3.4「概念的唯一定义权」+ §6.1「契约完备四问」，`AGENTS.md` 规则5 判据扩充 + 红线新增第 11~15 条，四条硬规则 A单一契约 / B齐备原则 / C消费闭合 / D成员闭合。**如实说明（未修，已登记 §17.11.4）**：子弹仍有 4 套平行组件集合、`WeaponState` 死组件致生产与测试跑两条管线、`WeaponAimKind`(11)/`ProjectileHitPolicy`(8) 零消费者、`EcsObjectFactory.OnExpire` 静默吞 `Explode`/`Inherit`、`FireProjectileSkill.cs:202` 硬编码 `DamageType.Kinetic`、武器/子弹在 3D 里仍不渲染。测试 356 通过（另 3 条 `HeroAssembly_*` 是既有失败，与本次无关） | `scripts/combat/Factory/ContentSpawner.cs`、`scripts/core/Content/ObjectArchetype.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/core/Content/TagFamily.cs`、`tests/Content/Factory/AppearanceCoverageTests.cs`、`docs/rules/03-abstract-first.md`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-10 | v18 | **3D 铺砖层（§14.11）** | 2D 字符网格 → 3D 批量实例，表驱动换模型。① **决策层** `TileLayoutBuilder`（零 Godot，`DungeonMap` → 落点清单，15 例单测）；② **数据表** `config/tile_catalog.json`（块 → 一组模型加权随机 + 房型过滤 + 随机缩放/朝向，加风格 0 行 C#）；③ **表现层** `TileSceneRenderer` 按桶建 `MultiMesh`（1000 格 3 模型 = 3 draw call），表文件 mtime 变化自动热重载；④ **尺度口径**（用户定稿）归一化的是**人物模型**而非场景：`metersPerCell` / `humanHeightMeters` 两基数，派生 `cellPerHuman` 作唯一无量纲判据（常用 2.0~3.5）；**量化出根因**——现状 12m 格 / 1.1m 人 = 10.9 人高，即"一格十个人高"，且 `DungeonMap2DPanel` 注释声称的 2 米与真实默认值 12 从未对齐；⑤ **踩坑**：`TileCatalog.Find` 返回子集下标 ≠ 表内下标，混用会让墙取到地的模型且不报错，已改 `FindIndices` 并由单测钉住。测试 +15（387 通过），守卫 0 error。**刻意不改既有默认数值**以免干扰并行会话。 | `scripts/spawn/rooms/TileCatalog.cs`、`TileCatalogParser.cs`、`TileLayoutBuilder.cs`、`scripts/host/TileSceneRenderer.cs`、`TileCatalogLoader.cs`、`config/tile_catalog.json`、`tests/Rooms/TileLayoutTests.cs`、`tests/BiuBiuOrigin.Tests.csproj`、`docs/architecture/ROOM_3D_TILES.md`、`ARCHITECTURE.md` |
| 2026-11-09 | v12 | **「抽象没贯彻到底」全面体检 + 契约硬规则** | 用户发现「只有人物有模型，怪物/武器/子弹连字段都没有」并质问抽象为何没贯彻。**诊断**：抽象**不缺**，断的是"谁兑现"——`View`+`ViewAppearance` 组件与整套桥接都在且设计正确，但全项目唯一的外观注册调用只在 `CharacterSession.cs:308`（人物一条路）。**最值钱的证据链**：`combat.xlsx` 26 行全填 `VisualPack` → 校验器 4553 项全过（连磁盘文件都存在）→ `scripts/` 里运行期读取点 **= 0**。数据填满、校验通过、一个都不读。**为什么既有防线全没拦住**：编译器（组件合法只是没人 Set）、守卫 GS001~007（只查文件位置）、356 个测试（只测局部行为）、校验器（只验数据对不对不验有没有人用）、代码评审（单看每处都对，缺口在跨文件接缝）——**共同特征：每个局部都对，整体是断的**。**整改**：① 渲染接线收敛到唯一入口 `ContentSpawner.FillAppearanceBySlot`，三条产物路径（弹/人/特效）无条件经过；② 修掉真实陷阱——`VisualSlot` 默认 `0` 但 `0` 是合法外观号（"忘了配"与"配成第 0 号"运行期同义），改为显式哨兵 `UnresolvedVisualSlot = -1`；③ 新增 `AppearanceCoverageTests` 两条用例钉住"三种产物组件齐备"与"未配置仍带组件且可断言"；④ **规则升格为硬约束**：`docs/rules/03` 新增 §3.4「概念的唯一定义权」+ §6.1「契约完备四问」，`AGENTS.md` 规则5 判据扩充 + 红线新增第 11~15 条，四条硬规则 A单一契约 / B齐备原则 / C消费闭合 / D成员闭合。**如实说明（未修，已登记 §17.11.4）**：子弹仍有 4 套平行组件集合、`WeaponState` 死组件致生产与测试跑两条管线、`WeaponAimKind`(11)/`ProjectileHitPolicy`(8) 零消费者、`EcsObjectFactory.OnExpire` 静默吞 `Explode`/`Inherit`、`FireProjectileSkill.cs:202` 硬编码 `DamageType.Kinetic`、武器/子弹在 3D 里仍不渲染。测试 356 通过（另 3 条 `HeroAssembly_*` 是既有失败，与本次无关） | `scripts/combat/Factory/ContentSpawner.cs`、`scripts/core/Content/ObjectArchetype.cs`、`scripts/data/Content/ContentBinder.cs`、`scripts/core/Content/TagFamily.cs`、`tests/Content/Factory/AppearanceCoverageTests.cs`、`docs/rules/03-abstract-first.md`、`AGENTS.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-09 | v11 | **2D 自绘图随窗口自动缩放（§7.5.2）** | 用户反馈「拖动窗口渲染画面仍然不变大变小」，且是用 `DungeonMap2D` 场景测的——**上一版只修了视口，没修画在视口里的 2D 内容**。① 根因：地图由 `DungeonMap2DView`（`Node2D`）逐格 `DrawRect` 画在 `ScrollContainer` 里，格子边长固定 `16px`；`Node2D` 没有布局尺寸，`ScrollContainer` 只能拿 `GetRect()` 当内容大小 → **图放大就撑大滚动区，永远刚好装下，既缩不小也放不大**。② 修复：新增 `FitToViewport(available)`，**用父容器自身的 `Size`**（它才是真正的可视窗口）算格子像素，`clamp(min(可用宽/格数, 可用高/格数), 2, MaxCellPixels=40)`；在 `_Process` 里轮询而非订阅信号（尺寸变化不保证发可用信号），仅一次比较 + 极少次 `QueueRedraw`。③ 交互配套：滑条一动即置 `AutoFit=false`（用户接管），自动值用 `SetValueNoSignal` 回填滑条，避免「回填又触发一次用户改动」的循环。④ **探针** `tools/probes/dungeon_map_autofit_probe.gd` 断言「四种窗口尺寸下都装得下」+「大窗口格子必大于小窗口」：实测 14.64 → 24.29 → 30.71 → 37.14 px 全部通过；**撤掉改动后格子恒为 16.00px、探针 2 个失败**，证明它测的是真行为。守卫 `0/0`，测试 `357/357`。**经验**：视口修好 ≠ 内容跟着变；`Node2D` 放进 `ScrollContainer` 时必须显式指定滚动区尺寸，否则内容与滚动区互相撑大，永远看不到「装下」以外的状态。 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DPanel.cs`、`tools/probes/dungeon_map_autofit_probe.gd`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-09 | v11 | **技能行三件套补齐：怪物与旧版角色从「永不开火」到真能开火**（§15.4.1） | **用户要的「最基础的一套测试组件」落地**：人物有默认技能+武器、怪物有默认技能+武器、武器有默认子弹，三条链路各自打通且端到端可测。**根因（本工程最贵的一类静默失效）**：`SkillLoads` 的「骨架级」（`RegisterLoadout`）与「技能行级」（`Kind`/`WeaponId`/`ProjectileId`）是两级数据，而 `Kind→实现类` 的绑定**只发生在** `ContentSkillFactory`，数据层刻意不 `using Game.Skill`（规则1/4）故**无法自查**「这行没有 Kind」。于是 `player_hero`/`chosen_hero`/3 只怪物共 5 个角色的左键**全是 `Kind=data` 占位 → `NullSkill`**：冷却正常走完、`SkillState` 显示技能已施放、`CanCast` 全绿，**但一颗子弹都不出**，不报错、不掉帧、不崩溃，编译与 `check_architecture.ps1` 均发现不了。① **数据层**：新增 `CharacterContentSet.BuildMonsterArsenal()` 统一改写这 5 个角色的左键为 `fire_projectile` + 真武器行 + 子弹 id；`RegisterMonsterKit` 改为**只替换左键槽、逐槽原样保留其余槽位**（同一段代码既补五槽玩家也补单槽怪物，不假设该有几个槽）；新增 `WeaponOfActor(definitionId)` 作为「定义→武器」**唯一入口**（有 `VariantAssembly` 行走装配清单，其余查 `_actorWeapons` 登记表）。② **宿主侧**：`ContentWeaponStatsSource.TryResolve` 与测试桩同步改走 `WeaponOfActor` —— 旧写法对怪物调 `Assemblies.Get()` 会**直接抛异常**。③ **踩到的真坑（写进 §15.4.1 约定）**：`BuildMonsterArsenal()` **必须在 `BuildHeroV1()` 之前**调用，后者末尾的 `Assemblies.Resolve()` 会把武器行解析进变体视图，之后再 `RegisterWeapon` 让解析结果整体作废，症状是**全部**依赖变体查询的用例同时报「已解析的变体：〈尚未解析〉」（实测 **73 条**用例一起挂）。④ **近战怪（`goblin_grunt` 短棍 / `ogre_brute` 巨槌）刻意保留武器行、只把 `ProjectileId` 留空 + `BulletSpeed=0`**：让「武器→子弹**可空**（近战）」与「武器→子弹**漏配**（bug）」能被**分别断言**，而不是混在一条 null 检查里。⑤ **数据同步**：`characters.xlsx` Weapons 表补 5 行（100101 `pistol_legacy` / 100102 `orb_chosen` / 100201 `club_goblin` / 100202 `bow_goblin` / 100203 `maul_ogre`）+ SkillLoads 5 条左键行改写，保持 xlsx ↔ C# 镜像。⑥ **新增 `tests/Characters/MonsterArsenalTests.cs`（14 例）**：每只怪左键必须是 `FireProjectileSkill` 而非 `NullSkill`、远程怪必有子弹/近战怪必显式为空、武器 id 与数字主键全局唯一、`WeaponOfActor` 玩家怪物同一入口、**基础场景**（英雄 + 哥布林弓手同场装配出实体、阵营正确、各带真 `WeaponStats` 且数值逐字段对回数据行）。**测试 357 → 374 全绿**，守卫 0 error / 0 warning。**注意**：怪物现在有枪有子弹有伤害，但**还没有人会扣扳机**（`AiIntentSource` 未落地，见 §15.7 ③）。 | `docs/architecture/ARCHITECTURE.md`、`scripts/data/CharacterContentSet.cs`、`scripts/host/CharacterSession.cs`、`data/excel/characters.xlsx`、`tests/Characters/MonsterArsenalTests.cs`、`tests/Characters/HeroIntegrationTests.cs` |
| 2026-11-09 | v9 | **调参面板：数值控件换成可左右拖动的滑块** | 用户原话「数值改为左右拖动的滑块」。① `SpinBox` 只能点箭头/键盘输入，调参时视线在图、手要找小箭头，频繁打断看图；20 根控件全部换成 **`HSlider` + 定宽数值标签**（标签固定宽度，拖动时位数变化不让整列跳动），在地图旁边既能拖又能随时看到当前值。② 节流 `RebuildDebounceMs` **90 ms → 30 ms**：原值是给「点箭头一次跳一格」定的，连续拖动下明显发黏；实测重算平均 0.57 ms、稳态最差 8.92 ms（仍 < 一帧 16.6 ms），故可放宽到几乎每帧都算。③ **无头可验证**：自检新增 `sliders=` / `spinBoxes=` 计数并断言 `spinBoxes==0` —— 数的是场景树里真实存在的节点类型，不是「我写了 AddSlider 所以它是滑块」。实际结果 `sliders=20 spinBoxes=0`，并用临时探针验证「改值 → 6 帧内地图重画 `mapChanged=True`」链路通（探针已删除，不留诊断代码）。守卫 0 error | `docs/architecture/ARCHITECTURE.md`、`scripts/host/debug/DungeonMap2DPanel.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs` |
| 2026-11-07 | v8 | **物件随机生成（§14.9）+ 2D 图例带色** | 在 2D 栅格地图之上加一层**物件生成**，并修掉 2D 视图「图例没颜色」的体验缺陷。① **四类物件 = 四种放置规则**：`DungeonProp`（多格矩形 + `Kind` + `Variant`）、`DungeonPropConfig`（数量/尺寸/离墙，`With()` 派生 + `Validate()`）、`DungeonPropPlanner.Populate(in map, seed, cfg)` → **新地图**（`readonly struct` 值语义，原图不动）。顺序 **建筑 → 不可破坏 → 可破坏 → 奖励**（大件优先，否则大建筑被小物件饿死）；**可破坏在连通性上等同墙**（没子弹的玩家打不烂箱子），**奖励不挡路**（踩过去就捡）。② **两个真 bug**：(a) 四个阶段各建一张 `blocked` 掩码 ⇒ 建筑占的格在摆奖励时「看不见」，奖励可叠在建筑上、连通性检查拿的是残缺掩码；改为**一张掩码贯穿全部阶段**。(b) 校验器把 `Reward` 也算挡路 ⇒ 正常地图被判「堵死通路」；改为生成器与校验器**共用同一口径**。③ **离墙格数是「尽量」**：小房间两边各留 1 格后只剩 1 格，`TryPickOrigin` 逐格退让 `WallClearance→0`；房间边长 < `BuildingMinRoomSide` 直接不摆建筑（与其检验事后拒绝，不如挑选时排除）。④ **2D 视图**：图例从一行纯文字改为**每项先画真颜色色块再写名字**（色块取自 `DungeonRoomStyleSet`，换 `.tres` 自动同步）；四类物件用**形状**区分（建筑整块铺满+描边 / 奖励菱形 / 可破坏圆点 / 不可破坏小方块）；面板新增 6 根物件滑条；自检输出追加 `props(B/R/b/o)` 计数。⑤ **验收**：`dungeon_check --props --seeds 500` → 地图 500/500、建筑 5.65·奖励 5.80·可破坏 11.85·不可破坏 7.50、**堵路 0 / 压门 0 / 压非地面 0**；headless 自检 `props(B=26 R=6 b=12 o=8)`。守卫 0 error / 0 warning | `docs/architecture/ARCHITECTURE.md`、`scripts/spawn/rooms/{DungeonProp,DungeonPropConfig,DungeonPropPlanner,DungeonMap}.cs`、`scripts/host/debug/{DungeonMap2DView,DungeonMap2DPanel,DungeonMap2DDebugScene}.cs`、`tools/dungeon_check/{PropCheck.cs,DungeonCheck.csproj,Program.cs}` |
| 2026-11-09 | v8 | **数值包跨层校验 + 窗口缩放修复** | ① **Excel 校验器新增「同一 PackId 不能跨层」**（§4.3.1）：运行期 `StatPackageRepository` 以 PackId 为唯一键，同 id 写两层会构造出两个同 id `StatPackageLayer`，注册时抛「数值包 id 重复」——这是**数据表达不了的形状**，必须在建表期拦下。`validate_statpacks()` 记录 (Layer, 行号)，冲突时报「已作为 X 层出现在第 N 行」并建议拆成 `hero_base`/`hero_growth`。现有 31 个包全合规（0 跨层），属预防性约束；注入测试 4/4 双向往返通过（该报的报、不该报的不报）。**刻意不改运行期键**为 `(PackId, Layer)`——那要同时改 `Compose`/`Find`/`GetLayerValue`，收益不抵成本。② **修「拖动窗口不改变渲染画面」**（§7.5.1）：`window/stretch/mode` 由 `canvas_items` 改为 `disabled`，补 `viewport_width/height=1600×900`、`resizable=true`。根因：`canvas_items` 把内容渲染到**固定基准分辨率**，未显式指定时回落引擎默认 **1152×648**，故窗口怎么拖 3D 视口都恒为 1152×648。**这类 bug 编译/日志/守卫全发现不了**，故新增只读探针 `tools/probes/viewport_resize_probe.gd` 实测对照：旧配置 **4/4 失败**（视口锁死 1152×648），新配置 **4/4 通过**（视口 == 窗口）。相机 `KeepAspect=Height` 本就正确，非病因。 | `tools/data_pipeline/validate_content_xlsx.py`、`project.godot`、`tools/probes/viewport_resize_probe.gd`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-05 | v7 | **武器触发与弹道运动学：把纸面契约接上消费方** | **审计发现「契约有了、消费方缺失」**：`WeaponTrigger` 仅在 `ContentBinder` 被*解析*、**无任何系统读它**；`ProjectileAdvanceSystem` 只有一行 `pos += vel*dt`，故 `combat.xlsx` 里 `Homing`/`Falling`/`Wave` 三种子弹**全按直线飞**，`Gravity=9.8`、`HomingTurn=rand:…` 是死数据。① **新增 `WeaponFireSystem`**（`Update` 组，`UpdateAfter(SkillCastSystem)`）：七种 `WeaponTrigger` 的唯一消费者——`Auto` 按住连射 / `Semi` 边沿只打一发 / `Burst` 起手 / `Charge` 蓄力松手发射 / `Hold` 持续 / `Triggered`+`Manual` 不吃输入；弹药门控优先于一切；开火后立即起冷却与扣弹。② **判定抽成纯函数** `WeaponFireRules`（+`WeaponValues` 做 `ValueSet→标量`），使手感断言不必跑整个 `World`。③ **8 种 `ProjectileMotion` 全部实现**：`Homing`（罗德里格斯限速转向，查 `Query<Hurtbox,Transform3>` 最近目标）、`Orbit`、`Wave`、`Boomerang`、`Falling`、`Spiral`、`Anchor`、`Straight`；运动参数在**发射瞬间定一次**写入 `ProjectileState`（新增 `Motion/HomingTurn/Gravity/BaseSpeed/Age/LaunchDirection` 六字段），避免 `rand:` 逐帧漂移；缺发射者/目标时**退化为直线**而非 NaN。④ **修 1 个静默 bug**（记入 §17.9.3）：`ISpanAction` 执行器是 struct 按值传入，把扫描结果存在执行器身上导致 `Execute` 改的是副本 → `TryFindHomingTarget` 恒 false → 追踪弹静默退化为直线，**而既有测试全绿**（它们只用 `Straight`）。⑤ **新增 §17.9**（触发表 / 运动表 / 教训）；§17.7 补三行「明确不做」：`WeaponDelivery` 其余五种投送、`ProjectileHitPolicy` 运行时结算、`WeaponFireSystem` 尚未在 `DungeonDebugScene` 注册。**测试 179 → 225 全绿**（规则 22 + 运动学 11 + 集成 7），守卫 0 error / 0 warning | `scripts/combat/WeaponFireSystem.cs`、`scripts/combat/WeaponFireRules.cs`、`scripts/combat/WeaponValues.cs`、`scripts/combat/ProjectileAdvanceSystem.cs`、`scripts/combat/CombatComponents.cs`、`scripts/combat/Factory/ContentSpawner.cs`、`tests/Combat/WeaponFireRulesTests.cs`、`tests/Combat/WeaponFireSystemTests.cs`、`tests/Combat/ProjectileMotionTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-05 | v6 | **素材快查看器 v2：修复用户实测的 4 个 bug** | **用户第一轮实测报的 4 个 bug 全部修完并逐条验收**。① **滚轮后点击错位**（点到的资源不是点的那一个）：`CellRect()` 是绘制与命中的唯一真源，但 `RebuildFilter()` 会把 `scrollY_` 一起重置，导致重建后绘制偏移与命中偏移两个口径分叉 —— 改为**筛选重建时不重置滚动**（另有分支做钳制）。`probe_hit` 断言 14 个滚动位置 × 316 单元格 = **100.00% 命中，零错位**。② **模型不在面板正中 / 显示不全**：`CameraState::distance` 2.5→1.0 并按包围盒自适应；实测真 GUI 模型中心 (849,433) vs 预览区中心 (850,430)，**误差 3px**。③ **模型没有纹理**（见 §16.5 教训表该行，两个独立根因：贴图预览写死 32px 且 UV 只占图集 7.24% → 角色贴图只剩 8×9 像素；另有 123 个模型 `baseColorFactor` 极暗被"黑底兜底"换成随机灰）——修法：`kPreviewMaxEdge` **32→256** + 96MB 预算分级降级，黑底兜底阈值 0.02→0.0005，D3D 与 CPU 两条渲染路径各加**自适应曝光**。④ **没有动画与动画列表**（见 §16.5 该行：FBX 80 字符截断使 clip 名退化为 `Dea`/`Pun`/空串）——`NormalizeName` 改写为取中间完整非噪音段 + 新增 `StripDupSuffix`，Anne 的 14 条 clip 全名恢复；`probe_anim` 证明每个 clip 驱动 49~57 根骨骼、蒙皮覆盖 84.2% 顶点。**共享契约变更（详见新增 §16.9）**：`Vertex` 32→48 B（顶点色）、`GpuVertex` 64→80 B、`TextureInfo::preview` 32→256 px。**另修一个只在 `/MT` 静态版复现的堆破坏崩溃**（`printf` 里两个 `std::string` 临时量，`exit=0xC0000374`，稳定停在 `Bird.glb`）。**验收**：`loader_smoke` 371/371（`/MD` 与 `/MT` 双版）、`ui_selftest` 77/77、`render_regress` 301/301 可见、`thumb_sheet` 371/371 wall 21.61s @256px。`dist/` 已刷新（619KB，MD5 与构建产物一致） | `tools/asset_viewer/src/{model_data.h,glb_loader.cpp,fbx_loader.cpp,texture.h,texture.cpp,d3d_renderer.cpp,d3d_renderer.h,thumb_renderer.cpp,viewer_app.cpp,viewer_app.h}`、`tools/asset_viewer/tests/{loader_smoke.cpp,ui_selftest.cpp}`、`tools/asset_viewer/dist/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-05 | v5 | **角色真源证真：xlsx 直读比对** | **补上「Excel 唯一真源」缺失的自动证据**：新增 `tests/Characters/CharacterXlsxParityTests`（5 用例）——直接解析 `data/excel/characters.xlsx`，与内置副本**逐字段、逐数值**比对（Characters 9 列 + StatPacks 全部属性 + 能否装配成实体）。新增 `tests/Characters/CharacterXlsxBinder.cs`（复用既有 `XlsxReader`，零第三方依赖，报错带 Excel 真实行号）。`CharacterContentSet` 新增 `RegisterPackRow/RegisterCharacterRow/RegisterLoadoutRow/FlushStatPacks/FlushLoadouts`，使 xlsx 读取与内置副本**走同一代码路径**。**注入验证**：把表中 `player_base.Hp` 改为 999，测试精确报出「预期 120、实际 999」→ 证明不是假守护。修正 `CharacterContentRegressionTests` 里「与 xlsx 逐行对应」的**虚假注释**（它从不读 xlsx），改为显式声明只能证明"内置副本自洽"。§4.1 重写现状 + 新增 §4.1.1 证据链表与「假守护」教训。**发现待决问题**：`StatPackageRepository` 以包 id 为键，同包跨层会互相覆盖（当前数据未触发）。测试 174 → 179，守卫 0 error | `tests/Characters/CharacterXlsxParityTests.cs`、`tests/Characters/CharacterXlsxBinder.cs`、`tests/Characters/CharacterContentRegressionTests.cs`、`scripts/data/CharacterContentSet.cs`、`docs/architecture/ARCHITECTURE.md`
| 2026-11-06 | v5 | **基础物件抽象（武器/子弹/怪物同源 + 熔炉组合）落地** | **新增 §17 基础物件抽象**：人物/怪物/武器/子弹**不是四个类**，而是同一个 `ObjectArchetype`（= `combat.xlsx` 的 `Objects` 一行）——差异只在 ① `ObjectCapability` 能力位（`[Flags]`：Actor/Weapon/Projectile/Emitter/Trigger/Consumable/Structure，可任意组合）② 四个 `ContentRef` 引用（Weapon/Projectile/Actor/Effect，**谁都可以指向任何 Objects.Id**）③ 位矩阵 + 规则值。① **规则值 `ValueRef`**（10 种来源：Literal/Stat/WeaponStat/Flags/ChainDepth/ChainCount/ViableCount/Perf/RandomRange/RandomScaled）+ `ValueSet`（容量4，`Σabs×(1+Σpercent)` 层叠）——**「子弹继承武器属性」= 表里写 `wstat:WeaponDamage(5)`，代码 0 行**；② **熔炉 `ForgeRules`**：64 位配方字 × 簇内加权轮盘，纯静态只吃 `ReadOnlySpan`，**1000 次迭代 0 字节托管分配**（用例断言）；`ContentRegistry` 按「簇+槽位名」编址，`Purge(generation)` 回到不可变 `InitialDefId`；③ **工厂等价性**：武器射子弹 / 武器射怪物 / 子弹炸开再射子弹 / 子弹变成怪物，在 `EcsObjectFactory.TryCast` 里是**同一段代码**，差别只有契约里哪个引用非空 + `Delivery`/`OnExpire` 两个枚举（4 条端到端用例读真表钉住）；④ **策划可改（需求②）**：`combat.xlsx` 6 Sheet（Tags/Objects/Weapons/Projectiles/StatPacks/_Meta）+ `validate_content_xlsx.py` **2217 项构建期检查**（外键闭合、能力位一致、TagIndex 连续/BitMask 唯一、规则值语法真解析、**同簇能力位一致**、ClusterWeight>0）+ 零第三方包 `XlsxReader` 读真 xlsx 的绑定回归（「改表 → 运行期行为变」可证）；⑤ **明确不做**：碰撞/空间划分/伤害结算（游戏逻辑，`ProjectileAdvanceSystem` 只做积分+寿命，未实现分支显式计数不静默）；⑥ **修 6 个静默失效 bug**（记入 §17.8）：FNV-1a32 有符号哈希被当"空引用"判据（同一错误出现 3 处）、`Purge` 回不到初始态、`Projectiles` 行主键与引用列口径不一致致**所有枪静默打不出子弹**、`tag.projectile` 物件拿不到契约、`characters.xlsx` 表头被生成器转置。**测试 101 → 174 全绿**；架构守卫 0 error / 0 warning | `docs/architecture/ARCHITECTURE.md`、`scripts/core/Content/**`（ValueContext/ObjectArchetype/ObjectBitMatrix/WeaponContract/ProjectileContract/ContentWorld/ContentIndex/WeaponAimKind）、`scripts/core/StatId.cs`（+17 成员：武器 1030~1041、投射物 1050~1054）、`scripts/combat/**`（CombatComponents/ForgeRules/ContentRegistry/CastQueue/CastSystem/ProjectileAdvanceSystem/Factory）、`scripts/data/Content/**`（ContentBinder/ValueRefParser）、`data/excel/combat.xlsx`、`data/excel/characters.xlsx`（表头修复）、`tools/data_pipeline/{gen_combat_xlsx,validate_content_xlsx}.py`、`tools/data_pipeline/README.md`、`tests/Content/**`、`tests/BiuBiuOrigin.Tests.csproj` |
| 2026-11-05 | v4 | **素材快查看器（Asset Viewer）落地** | **新增 §16 素材快查看器**：独立 Win32 桌面程序（**不进游戏、不是 GDExtension**），CMake + MSVC + D3D11/Direct2D，**零第三方依赖**。① **边界**：加载器只吐 `ModelData` 纯数据、**不碰 D3D**，渲染器不碰文件格式 —— 故 `thumb_sheet` 能在无窗口环境复用同一套加载代码。② **格式**：自研 glTF 2.0（`.glb`）与 FBX 7.2/7.4/7.5 解析器，**自带 DEFLATE 解压器**（不为 FBX 压缩数组引 zlib）。③ **构建**：`av_core`/`av_ui` 静态库 + `asset_viewer`(WIN32) + `loader_smoke`/`ui_selftest`/`thumb_sheet`(CONSOLE) + `av_sheet` 自定义 target；`AV_STATIC_RUNTIME=ON` 走 `/MT` 免装 VC++ 运行库。④ **修复 8 处实打实缺陷**，全部写进 §16.5 教训表：Inflater 无输出上限致 42GB OOM、畸形 count 直接喂 `resize()`、FBX 子网格材质归一化口径不一致致死循环、`WM_NCCREATE` 期 `hwnd_` 未赋值致 `CreateWindowExW` 失败(errno=1400)、cmd 批处理中文参数变 `??`、`windows.h` 的 `DrawText` 宏污染 `d2d1.h`、多 slot 顶点布局触发 `0x80070057`、`MakeLookAt` z 轴取反致模型不可见。⑤ **验收**：`loader_smoke` 371/371、`thumb_sheet` 371/371（wall 4.56s @16 线程）、`ui_selftest` 77/77、`--shot=` 出图成功。⑥ **交付** `dist/` 单文件绿色版 + 中文启动器 + 使用说明 | `tools/asset_viewer/**`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-05 | v4 | **3D 默认配置回归修复（§14.8.1）** | 2D 层全绿时发现 `DungeonDebug.tscn` 加载即崩：`DungeonOptions` 默认 `8×8 / side=1` 装不下「四面留 1 格隔离带」的隐藏房，8 次重试全败。工具用另一套 `9×24/side=3` 所以一路绿 —— **测试覆盖面 ≠ 产品实际走的路**。修复三处：① `DungeonOptions` 默认放大到 `11×11 / side=2`；② `check_all.ps1` 新增 step 4b `--options`，用 3D 实机默认值再跑一遍同样的属性测试（500 种子全绿），从此「check_all 全绿」等于「游戏能开」；③ `TryPlaceHidden` 的候选位间距从 `RoomSide + ring` 改为 `max(宿主房实际边长, RoomSide) + ring`，起始/Boss 房更大时不再把候选位摆进宿主房里。新增 `tools/dungeon_check --options` 与 `DungeonOptionsDefaults()`。 | `tools/check_all.ps1`、`tools/dungeon_check/Program.cs`、`scripts/host/DungeonOptions.cs`、`scripts/spawn/rooms/BranchDungeonPlanner.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-05 | v4 | **2D 栅格地图层 + 实时调参面板（§14.8）** | **同一份 `DungeonLayout` 再投影出一张俯视 2D 格图**（正方形=房间格、颜色=房型/地砖、方块=障碍），把「哪里通、哪里堵」变成可目视、可程序化验证的东西；3D 白盒仍是唯一玩法路径，未被替换。① **栅格化**：新增 `DungeonMap`（`Kind[]`/`RoomSalt[]`/`DoorSlot[]` + `ToArt()/FromArt()`，字符图例 `#`墙 `.`地面 `+`门 `,`走廊 `X`障碍 `?`秘密通道 `S c $ h B` 房型）、`DungeonMapBuilder`（铺地→连廊→打门→挖秘密通道→撒障碍）、`DungeonMapConfig`（margin/障碍密度/离墙格数，不可变 `With()`）、`DungeonMapCheck`（泛洪可达、房间割裂、陷阱格、Boss 可达、隐藏房双不变量）。② **实时面板**：`scripts/host/debug/` 新增 `DungeonMap2DView`（逐格 `DrawRect`，地面色取自 `DungeonRoomStyleSet.FloorColor`，画图例与「起始→Boss 最短路」）、`DungeonMap2DPanel`（14 根滑条 + 随机种子 + 导出字符画，90 ms 节流）、`DungeonMap2DDebugScene`、`scenes/debug/DungeonMap2D.tscn`。③ **修掉 4 个真缺陷**：**坐标空间混淆**（布局坐标 vs 画布坐标，曾导致一批假报错，现一律走 `ToMapX/ToMapZ/RoomCenter/DoorCell`）；**隐藏房隔离检查自证为真**（用含秘密通道的泛洪判隔离 ⇒ 必然可达，100 图误报 37~58 张，改为用不含通道的泛洪判隔离 + 含通道的泛洪判可达）；**秘密通道挖不出来**（规划器原来自己写了一套 BFS，与 `CarveSecretPassage` 的过滤条件不一致；改为**拿真实 builder 干跑**同一份实现，并补上「主图走廊 + 门」两个漏项）；**隐藏房摆位无解**（宿主房逐个退让重试，规划失败率 46/1000 → 0/1000）。④ **性能实测**：重算一次平均 0.51 ms、稳态最差 3.25 ms，远低于一帧 16.6 ms，故「拖滑条实时重画」成立。⑤ **验收**：`--map --seeds 1000` → 房间图 1000/1000、连通性不合格 0/1000；`--seeds 10000` → 9997/10000、**连通性不合格 0/9997** | `docs/architecture/ARCHITECTURE.md`、`scripts/spawn/rooms/{DungeonMap,DungeonMapBuilder,DungeonMapConfig,DungeonMapCheck}.cs`、`scripts/spawn/rooms/BranchDungeonPlanner.cs`、`scripts/spawn/rooms/DungeonValidation.cs`、`scripts/host/debug/**`、`scenes/debug/DungeonMap2D.tscn`、`tools/dungeon_check/**` |
| 2026-11-05 | v4 | **角色抽象（Character）落地** | **新增 §15 角色抽象**：角色 = 「数值包组合 + 技能包 + 阵营/控制标签」的 ECS 实体，玩家与怪物**同一组件集合**，差异只在数据。① **数值**：`StatId` 追加 法力(1000 段)/护甲(1003 段)/力量·敏捷·幸运(1010 段)，五项基础资源 Hp/Mana/Armor + 三项属性 + 三项资源回复；`StatPackageRepository.Compose` 严格按规则6 折叠——Base 层**绝对值**、其余四层**差量叠加**，`GetLayerValue` 保留单层读取。② **技能**：`SkillSlot` 五个固定槽位（Dash=Shift / PrimaryAttack=左键 / WeaponSwap=Q / Signature=R / Interact=F），`SkillLoadout` 定长表按槽存技能并各自计冷却；`SkillCastSystem` 每帧只消费**一个**槽（意图优先级由 `IntentRules` 决定），门控顺序 `CanCast → Cast → 扣法力 → 起冷却`。③ **组合**：`ActorSpawnRequest(DefinitionSlot, Position, TeamOverride?, ControlOverride?)` 是唯一的造人入口——**夺舍 = 改 `ControlOverride`/`TeamOverride` 两个字段**，不需要任何新类型；`ActorIdentity` 只存槽位号（J2），不存引用。④ **策划可改**：`data/excel/characters.xlsx`（Characters / StatPacks / SkillLoads 三表，四行表头规范）为唯一真源；`CharacterContentSet` 提供与表逐项一致的运行时副本兜底，`CharacterContentRegressionTests` 用 9 条用例把「表 ↔ 运行时」钉死（每个角色都必须能真装配出来、玩家技能包五槽齐全、怪物与玩家同机制）。⑤ **引擎边界**：`PlayerInputIntentSource`（`scripts/host/control/`）把 InputMap action 翻成 `InputIntent`（Q16 定点方向），是唯一碰 `Input` 的地方；技能逻辑只认意图，故 AI/回放/玩家共用同一条代码路径。**测试 101 全绿**（新增 25 例） | `docs/architecture/ARCHITECTURE.md`、`scripts/core/{ActorKind,SkillSlot,StatId}.cs`、`scripts/core/{Actors,Skills}/**`、`scripts/actor/{ActorComponents,ActorRegistries,ActorIntentSystem,ActorAssemblySystem}.cs`、`scripts/skill/SkillCastSystem.cs`、`scripts/data/{StatPackageRepository,CharacterContentSet}.cs`、`scripts/host/control/**`、`scripts/host/DungeonDebugScene.cs`、`project.godot`、`data/excel/characters.xlsx`、`tools/data_pipeline/gen_characters_xlsx.py`、`tests/Characters/**` |
| 2026-11-04 | v3 | **房间与地牢系统（场景抽象）**，另含 4 处基础设施修复 | **新增 §14 房间与地牢**：四层切分（L1 值词汇 / L2 规划 / L3 生成 / L4 表现）、`IDungeonPlanner.Plan(config,seed,generation) → DungeonLayout` 的「一次掷骰、全链只读」模型、`RoomCategory` 七类（Start/Combat/Special/Hidden/Prototype/Boss/Safe）、6 条可执行不变式、与 ECS 的边界（房间不产生实体、L3 只走 `CommandBuffer`、`World→Node` 单向）。**落地**：`scripts/spawn/rooms/`（契约 + `BranchDungeonPlanner` + `GridContentPlanner` + `DefaultRoomContentSpawner` + `DungeonValidation`）、`scripts/host/Dungeon*`（`DungeonOptions`/`DungeonSceneBuilder`/`DungeonRoomView`/`DungeonDecorCatalog`/`DungeonDebugScene`）、`scenes/main/DungeonDebug.tscn`、`tools/dungeon_check/`（200-seed 性质校验）、`tools/decor_catalog/`（素材→装饰目录）。**基础设施修复**：① `BiuBiuOrigin.csproj` 的 `DefaultItemExcludes` 新增 `**/obj/**;**/bin/**;tools/**;tmp/**;build/**;out/**`——修掉「Godot.NET.Sdk 默认 glob 把 `.godot/mono/temp/obj/**/*.AssemblyInfo.cs` 当源码编进来」导致的 CS0579 自举式重复（本轮最贵的坑）；② `LifetimeSystem` 与 `VisualBridge` 把 `Query<Entity, T>` 改为 `Query<T>`、实体号改从组件 `[Identity] Owner` 取——`Entity` 是句柄不是组件列（J1），旧写法会让 `Register<Entity>()` 抛异常且 `SystemBase` 留在「半死」状态；③ `config/architecture-rules.json` 移除无源头的 `tools/decor_catalog/**` 放行、`.gd` 探针统一收进 `tools/probes/`；④ `tools/probes/` 目录此前只存在于白名单、实际未创建，本次补建。**未改架构**：GS005 清理（39 条 → 0，做法是把真·表现数值收进 `DungeonOptions`、把几何常量改成语义推导，而非加注释糊过去） | `docs/architecture/ARCHITECTURE.md`、`scripts/spawn/rooms/**`、`scripts/host/**`、`scripts/actor/LifetimeSystem.cs`、`scripts/host/bridge/VisualBridge.cs`、`scenes/main/DungeonDebug.tscn`、`BiuBiuOrigin.csproj`、`config/architecture-rules.json`、`config/decor_catalog.json`、`tools/dungeon_check/**`、`tools/decor_catalog/**`、`tools/probes/**`、`tests/Rooms/**`、`docs/artifacts/decor_catalog.md` |
| 2026-11-03 | v1 | 立规矩（规则体系建立） | 建立 7 条开发规矩与架构骨架：C# 主逻辑（`Game.*` 七层命名空间）、C++ GDExtension 于 `native/`、UI 层允许 GDScript、Excel 为数值唯一真源、架构守卫 GS001~GS007、完成定义 6 步检查表；本节所有「已落地」项均为空 | `docs/architecture/ARCHITECTURE.md`、`docs/rules/01-gdscript-ban.md`、`docs/rules/02-tech-selection.md`、`docs/rules/03-abstract-first.md`、`docs/rules/04-data-driven.md`、`docs/rules/05-numeric-package.md`、`docs/rules/06-extensibility.md`、`docs/rules/07-definition-of-done.md`、`tools/check_architecture.ps1`、`tools/env.ps1`、`docs/prompts/task-prompt-template.md`、`.gitignore`、`AGENTS.md` |
| 2026-11-03 | v1 | 立规矩（仲裁收口，本日第二次更新） | 收口仲裁：`IVisualDescriptor` 由候选转**正式接口**；`ISkill`/`ISkillTarget` 声明**下沉 `Game.Data`**、实现留 `scripts/skill/`；`IActor` 增加 `TryApplyTakeover(in TakeoverSpec) : bool`；§3.2 新增「声明位置 / 实现位置」两列；§4 统一 Excel **按主题分文件**口径（characters/combat/presentation/progression，Sheet 名=表名）；§9.4 标注为性能阈值**唯一真源**；文件头恢复常规排版、变更日志恢复 §11 编号 | `docs/architecture/ARCHITECTURE.md`、`docs/rules/03-abstract-first.md`、`docs/rules/04-data-driven.md`、`docs/rules/05-numeric-package.md`、`docs/rules/06-extensibility.md`、`docs/rules/07-definition-of-done.md` |
| 2026-11-03 | v1 | 立规矩（第四轮收口，本日第四次更新） | **`ISkillCaster` 悬空接口关闭**：§3.2 行更新为 03 §4.1 定稿签名（新增 `CanCast` 预检、`TickSkill(id,dt)`→批量 `TickSkills(dt)`、新增 `TryReplaceSkills` 受控通路），状态由「v1 待正式定义」改为「✅ 签名已定稿」；原「⚠️ 已知缺口」小节改写为「归属已收口」并补**两通路纪律**（`TryApplyTakeover` 内部改技能 = 夺舍专用；`TryReplaceSkills` 非夺舍、夺舍中返回 false）；03 §4.1.1 待仲裁项全部改标 ✅、03 补 `ISkillCaster` 为第 15 个正式接口、05 §8 补 `IStatProvider` 实现位置注释、06 修 2 处省略式 `ApplySlot` 槽位写法；06 §9.2 开放问题 OQ-1~OQ-9 **全部关闭** | `docs/architecture/ARCHITECTURE.md`、`docs/rules/03-abstract-first.md`、`docs/rules/05-numeric-package.md`、`docs/rules/06-extensibility.md` |
| 2026-11-03 | v2 | ECS 权重骨架落地 | **运行时架构由「纸面」转为「已实现」**：`scripts/core/ecs/`（内核 14 文件）、`scripts/host/`（七阶段管线 + 视图池 + 事件队列）、`scripts/actor`+`scripts/spawn`（3 个系统）、`tests/`（63 用例全绿）落地；§0 阶段改为 v2、§1.1 现状树重写、§2.3 矩阵新增 `Game.Host`/`Game.Core.Ecs` 两行并写明「Host 是唯一 using Godot 的游戏层」硬约束、§3.2.0 新增 ECS 类型清单、§6.1 现状更新 + 新增 §6.1.1「七步逻辑如何映射到 ECS 阶段」、§10 关闭 R1/R2/R3、R11 部分关闭、新增 R13~R15、**新增 §13 ECS 落地汇总**（含 4 条真炸过的缺陷复盘与填充顺序）；形状真源仍是 `docs/architecture/ECS.md` | `docs/architecture/ARCHITECTURE.md`、`docs/architecture/ECS.md`、`AGENTS.md` |
| 2026-11-05 | v7 | **第一个可玩人物 `test_hero` 落地** | **在 ECS + 角色抽象之上做出第一个真正可操作的人物**：新增 §16 记录全链路（Excel 数据行 → `CharacterContentSet` 镜像 → `ContentSkillSet` 实例化真技能 → `CharacterSession` 一条管线 → `VisualBridge`/`TransformBridge` → HUD 快照）。① **组合根**：新增 `scripts/host/composition/`（`ISkillFactory` / `NullSkillFactory` / `NullSkill` / `ContentSkillFactory` / `ContentSkillSet`），刻意不 `using Godot`，测试工程直接编译 —— 「数据行 kind → 技能实现类」的唯一定义点。② **人物会话**：新增 `scripts/host/CharacterSession.cs`，把「出生 + 意图 + 装配 + 技能 + 移动 + 瞄准 + 视图 + HUD」收成一个可 `Tick` 的单元；`DungeonDebugScene` 改为持有会话并支持 `--hero` / `--hero-variant=` / `--hero-fire` / 角色特写截图。③ **四个变体纯数据**：`test_hero`(标准) / `test_hero_tank`(重甲) / `test_hero_agile`(敏捷) / `test_hero_lucky`(幸运)，换变体只改 xlsx 一行，C# 0 行改动。④ **修复四个静默失效的接线**（详见 §16.4）：玩家实体发现死循环（人物不出生）、技能包注册表槽位号错位（按左键永不开枪）、`DataSkill` 占位不生成子弹、意图覆盖方向写错。⑤ **HUD**：`HudSnapshot`/`CharacterHudDrawer` 显示 HP/法力/耐力/护甲减伤/移速/暴击/瞄准角/五技能槽；护甲减伤口径修正为 `armor/(armor+k)`（曾显示 94%）。⑥ **测试 101 → 219 全绿**（新增 `HeroIntegrationTests` 端到端用例：按下左键 → 世界里真出现 `Projectile` 且弹速/射程/伤害/半径全部可追溯到武器行；新增 `RuntimeSkillRegistry_KeepsContentSlotNumbers` 钉住槽位号一致性，并做了变异验证确认它能抓到原 bug），架构守卫 0 error / 0 warning。⑦ ECS 内核：`TypeSet.MaxComponentCount` 16 → 64（人物 12 类组件超出原上限导致运行时崩溃）。 | \scripts/host/CharacterSession.cs\、\scripts/host/composition/**\、\scripts/host/DungeonDebugScene.cs\、\scripts/host/control/PlayerInputIntentSource.cs\、\scripts/ui/**\、\	ests/**\、\docs/architecture/ARCHITECTURE.md\ | `scripts/host/CharacterSession.cs`、`scripts/host/composition/**`、`scripts/host/DungeonDebugScene.cs`、`scripts/host/control/PlayerInputIntentSource.cs`、`scripts/host/view/**`、`scripts/host/bridge/**`、`scripts/ui/**`、`scripts/actor/**`、`scripts/combat/**`、`scripts/skill/**`、`scripts/data/**`、`scripts/core/ecs/TypeSet.cs`、`tests/**`、`docs/architecture/ARCHITECTURE.md`、`data/excel/characters.xlsx` |
| 2026-11-06 | v11 | **本地化：中文名真源 `l10n.xlsx`（图鉴全中文）** | **用户打开图鉴「全是英文」**——根因不是图鉴，而是**项目里从来没有中文名**：`DisplayKey` 明文规定不写中文（它是本地化 key），全仓库搜 `*loc*`/`*i18n*`/`*.csv` 零命中。**新增 §23**：① **`data/excel/l10n.xlsx` 作为名字的唯一真源**（167 条：物件 37 / 标签 62 / 枚举 55 / 单位 7 / 人物武器 5），四行表头 + `#data` 与其它主题表一致；**图鉴与将来的游戏 UI 读同一份**，杜绝「图鉴叫飞弹、游戏里叫炮弹」。② **图鉴中文名做主标题、英文 id 做副标题**（等宽小字，对表用），搜索索引收录中英文与标签三条路径。③ **校验器新增 5 类检查**（`validate_l10n` + `collect_l10n_refs`）：Key 重复 / Zh 为空 / **覆盖性（被引用的 key 必须有名字）** / 中文名仍是英文 / **同命名空间内重名**——检查项 4136 → **4569**。分命名空间是关键：`Pierce` 与 `tag.pierce` 都叫「穿透」是对的，第一版跨桶比较产生 12 条假阳性，淹没了真问题（`tag.melee` 与 `tag.short_range` 都叫「近战」）。④ **顺带修掉 DisplayKey 不一致的真 bug**：`player_hero` 在 `combat.xlsx` 是 `actor.player`、在 `characters.xlsx` 是 `actor.player_hero`；规范定为 `actor.<Id>`，已改齐。⑤ 图鉴加稀有度/元素色条、冲刺未配置时明确显示「未配置（不能冲刺）」而不是留白。**测试 372/372、构建 0/0、校验 4569 全绿、图鉴 0 条缺名警告**。**开工注意**：加任何新内容（人物/怪物/武器/子弹/标签）必须同步在 `l10n.xlsx` 加一行中文名，忘了校验器会报「缺少中文名：xxx（被 Yyy 引用）」 | `data/excel/l10n.xlsx`、`data/excel/combat.xlsx`、`tools/data_pipeline/gen_l10n_xlsx.py`、`tools/data_pipeline/add_missing_l10n.py`、`tools/data_pipeline/gen_codex.py`、`tools/data_pipeline/validate_content_xlsx.py`、`docs/codex/index.html`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-06 | v10 | **核心内容集：5 人物 / 5 怪物 / 5 武器 / 5 子弹 + 图鉴原型** | **补齐用户最初的「5+5+5+5」需求**（此前怪物只有 3 种、人物 4 行是同一模板的数值变体）。**没有新增任何类**——五个人的差异只有三处：① 能力位（Objects.Tags）② 数值包（StatPacks）③ 技能包→武器/子弹（SkillLoads.WeaponId），系统代码 0 行改动。人物补齐第 5 个 **	est_hero_elemental 元素法师**（70 血 / 180 蓝 / 追踪穿透分裂弹），与既有 4 个在「血/蓝/速/甲/暴击/冲刺手感」六维上两两反向，无严格上位关系。怪物补齐到 5 种（新增 slime_401 分裂、slime_403 爆散，走与人物**同一套**数值包+技能包路径，差别只在填了几个槽）。新增 5 把人物武器 + 5 条弹道（直飞/重击/穿透 2/弹跳 3/追踪穿透分裂），子弹物件首次真实使用标识层 Faction 轴（	ag.own_player）。**新增图鉴原型** 	ools/data_pipeline/gen_codex.py → docs/codex/index.html（直读两个 xlsx，按标签轴分栏配色，兼作数值快速预览与游戏内图鉴的信息层级原型）。新增幂等填充脚本 
ill_core_roster.py。**6 处坑写进 §22.9**（_upsert 必须自写主键、同 PackId 不能跨 Base/Growth 层、规则值列空≠0、VisualSlot 必填整数等）。测试 358 → **372 全绿**，校验器 3540 → **4126 项通过**。| data/excel/combat.xlsx、data/excel/characters.xlsx、scripts/data/CharacterContentSet.cs、	ools/data_pipeline/fill_core_roster.py、	ools/data_pipeline/gen_codex.py、	ools/data_pipeline/validate_content_xlsx.py、	ests/Characters/HeroAssemblyTests.cs、docs/codex/index.html、docs/architecture/ARCHITECTURE.md |
| 2026-11-11 | v18 | **2D 地图图例搬到右侧 + 字号 11→20（§7.5.2 ④）** | 用户反馈「标注字太小」「不要放到底部，放到地图右侧，那里空了一大片」。图例由「地图下方三行横排、字号 11、按『一字≈字号』估宽」改为「**地图右侧竖排一列**（分组标题 + 一项一行 + 统计行）、字号 `DebugUiStyle.FontLegend` = 20、列宽按字体实测」；`FitToViewport` **横向让出图例列**，否则图例被裁且逼出横向滚动条；底板改不透明深底（半透明版实测整列亮度仅 51/255）；场景自检新增 `legend[rightOfMap=… inside=…]` 断言。**验证**：1600×900 / 1920×1080 自检 `rightOfMap=True inside=True`、`legendFont=20`；像素量测 20 段文字行全落在右侧列内、行高 20–22px；`dungeon_map_autofit_probe.gd` 4/4 通过；`dotnet build` 0 错 0 警；架构守卫 errors=0 | `scripts/host/debug/DungeonMap2DView.cs`、`scripts/host/debug/DungeonMap2DPanel.cs`、`scripts/host/debug/DungeonMap2DDebugScene.cs`、`scripts/host/ui/DebugUiStyle.cs`、`docs/modules/地编/README.md` |
| 2026-11-12 | v25 | **枚举族「登记了却没校验」根治 + 元检查防复发（§26.9-7）** | **`characters.xlsx/SkillLoads.Kind` 的表头写着 `enum:SkillKind`，校验器 `ENUMS["SkillKind"]` 却只有 `data`/`fire_projectile`（漏 `dash`），而表里 7 行真的是 `dash`、运行期 `ContentSkillFactory.KindDash` 也真的实现了它 —— 校验器却一路 `OK: 5380` 全绿**。根因不是「白名单写错」，而是 **`validate_skillloads` 从没对 `Kind` 列调用过 `as_enum`：白名单对不对根本不影响结果，因为它压根没被读过**（红线 14；与 t10 的 `ShotCooldown` 表头那句同形）。运行期症状沉默：未知 Kind 落成 `NullSkill`，只进 `skipped`，表现是「这个槽按下去没反应」。① 补 `dash` + 真接上 `as_enum`；② 顺带扫出 `StatId`（`ENUMS` 里是恒空的 `[]`，真实白名单是另一份 `STAT_IDS`，且 `validate_statpacks` 连成功路径都没 `report.ok()` 计数）与 `TagTier`（确走运行期绑定器另一条路径，登记 `ENUM_FAMILY_ALTERNATE_PATH` 并写明出处）；③ **新增元检查 `check_enum_wiring`**：`ast` 数 `as_enum` 调用点（**不用 grep**——grep 分不清定义与使用、注释掉照样命中）+ 校验该族对应的表**本次真的被读到**（只查前者会得到永远为真的假检查），两条台账双向反查防腐烂，「声明为 `enum:` 的列必须落到真的被验证过的族」反向兜底；扫描口径写进代码注释（§5.5 开头）。检查数 **5380 → 6079**。**三条自证全实跑**：正向（`Kind` 改 `dash_typo` → 点名 `characters.xlsx/SkillLoads 第6行F列（player_kit.Kind）`，exit 1，还原后 `git status` 为空）、反向（删掉 `as_enum(..., "SkillKind")` → 元检查点名该族，exit 1）、孤儿（删掉 `StatId` 的替代路径登记 → 点名该族，exit 1）；三次变异都先过 `ast.parse()` 语法闸门 —— **崩溃不是报错**。**同轮发现不实现**：`player_base` 包没有 `DashSpeedMul`/`DashDuration` 两行，`DashSkill.CanCast` 对 `Duration<=0` 返回 false，于是 `player_hero` 的冲刺按下去永不生效且不报错（红线 15，已报 captain 排期）。`dotnet build` 0 错 0 警、测试 **508/508**、守卫 errors=0 | `tools/data_pipeline/validate_content_xlsx.py`、`tools/data_pipeline/gen_characters_xlsx.py`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v26 | **冲刺静默失效结清：`Kind=dash` 却冲不起来（§26.9-11）** | **所有有冲刺槽的角色按 Shift 完全没反应，不报错、不写日志、HUD 无提示，四道门（build/test/guard/validator）全绿 `OK: 6079`**。三段证据链：① `characters.xlsx/SkillLoads` 有 **7 行** `Kind=dash`，`ContentSkillFactory.KindDash` 也真的 `new DashSkill(...)`；② `characters.xlsx/StatPacks` 243 行里 **`DashSpeedMul` / `DashDuration` 一行都没有**（`player_base` 尤其典型）；③ `DashSkill.cs:179` `StatOf` 取不到返回 `0f`，`CanCast` 的 `DurationOf(ctx) <= 0f → return false` 因此恒成立。**性质**不是「有列没人读」，是「表里根本没有这两行」——`0` 同时承担「合法值」与「未配置」（红线 15），与 t5 受击三件套 / t10 `ShotCooldown` / t11 枚举白名单**同一病根**。**为什么没有门会红**：`CanCast==false` 被设计成正常拒绝通道，运行期归到 `skipped`，数据缺失与"玩家没按"长得一样。**修法三处**：① 生成器给 `player_base` 补 `DashSpeedMul 2.2 / DashDuration 0.18`，`CharacterContentSet` 镜像逐项同步（parity 逐值钉住，只改一边立刻红）；② `validate_content_xlsx.py` 新增 `validate_dash_kit_stats`——任一 `Kind=dash` 行 ⇒ 该技能包在 `Characters` 里**所有使用者**的数值包必须同时具备这两行且 > 0，缺一点名「表/第N行/列/角色/包」；③ 新增 `DashLoadoutRegressionTests` 钉住「真实装配后 `CanCast` 为 true，且 Tick 期间位移 > 0」。**三个刻意的判据**：只用 `Kind` 触发不看备注（`ogre_kit.Signature` 备注写「冲锋」但 `Kind=data`，属有意不实现，故食人魔**刻意不补**数值）；看所有使用者而非只看包；行号指向数值包那一行，包整行缺失时退回角色 `BasePackage` 列。**反向自证（语义红，非崩溃）**：删 `player_base` 的 `DashDuration` 行 → 先过 `ast.parse` → 重生成 → `[错误] characters.xlsx/StatPacks 第6行C列（player_base.StatId）: 数值包「player_base」缺少 DashDuration，而角色「player_hero」的技能包「player_kit」声明了 Kind=dash …（红线 15）`，exit=1，无 `Traceback`；还原后回到 `OK: 6102`。**同轮踩到并修掉两个"我以为"**：把 `VariantAssembly`（5 行测试变体清单）当使用者全集 → 2 条假错误；按 Dash 槽对象类型而非 `SkillRowOf(...).Kind` 扫角色 → 扫出 0 个（数据层装的是 `DataSkill` 占位）。检查数 **6079 → 6102**，用例 **508 → 510**。**未实施（如实记录）**：`ENUM_FAMILY_WIRED_BY_SHEET` 的 sheet 名跨文件撞键（`characters.xlsx/StatPacks` 与 `combat.xlsx/StatPacks`）当前无害（两侧都要求 `read_ok`），精确到文件需给 `Table` 加文件名字段，本轮不动 | `tools/data_pipeline/gen_characters_xlsx.py`、`tools/data_pipeline/validate_content_xlsx.py`、`data/excel/characters.xlsx`、`scripts/data/CharacterContentSet.cs`、`tests/Characters/DashLoadoutRegressionTests.cs`、`tests/Characters/CharacterXlsxParityTests.cs`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-12 | v30 | **无光照模式：只保留模型/材质本身颜色（§25.8）** | 用户要求「去掉当前场景的所有光照，只保留原始模型颜色」。落地为**开关** `DungeonOptions.LightingDisabled`（默认 true）而非把强度调 0：`ApplyEnvironment` 关灯分支把环境光/反射源设为 `Disabled`、**太阳节点从场景树移除**（留在树里即使能量为 0 仍参与阴影收集）；所有材质改走 `ShadingModeEnum.Unshaded`（像素 = `AlbedoColor` 原值）。同一开关下发到 `GameViewOptions`，角色白模/准星/冒烟子弹一起关，避免「地牢平色、人物带光」的自相矛盾；`Unshaded` 下忽略自发光（否则颜色算两遍）且不叠棋盘暗格（否则同一地面两种颜色）。**验证读像素不看画面**：同一棋盘同相机，开灯 2035 种颜色 / 亮度 26.7~177.7，关灯 **3 种颜色** / 110.3~167.3 —— 颜色数回不到个位数就说明还有光。**已知阻塞（非本改动引入）**：`BuildFromGenerated` 未接 `Assemblies`/`VariantAssembly`，`DungeonDebug` 用生成物启动报「找不到变体 test_hero」，main 上同样存在。测试 540/540，守卫 errors=0 |
| 2026-11-13 | v36 | **点房间地牢 v3 重写：宏格 + 块级 MST，道路不交叉 / 每面墙一门（§29）** | 用户拿测试图打回 v2：「1. 道路交叉 2. 每面墙有多个门」，要求「1. 道路不交叉 2. 每面墙只有一个门 3. 参考关键词，MST 房间最小生成树，正交嵌入平面图，平面图正交布局问题」。**换模型不是调参**——v2 的自由撒点 + 每条链路独立 Dijkstra，交叉是必然结果；同一侧墙长出两个门也是模型定义使然。① 新增 RectMacroGrid：地图切宏格，每格 = 方屋 + 自己一格墙 + 共享车道（StrideWidthCells = 4+1+1 = 6），相邻两房恒定隔「墙/共享车道/墙」3 格。② 边只取宏格相邻边、在**块级**邻接图上跑 Kruskal（平局按格序号）：网格图子图天然平面 ⇒ 走廊不交叉；度数 ≤ 4 ⇒ 每面墙至多一扇门。两条都是**结构性结论**，不靠后验检测。③ 融合改为「相邻宏格按融合率并块」（严格保留用户「只要相交就融合」的语义，并块形状就是任意形状）；❗ 每边概率必须是 p/2 而不是 p/(1-p)（p=0.5 时 = 1.0 → 整层并成一条，200 种子全败）。④ ❗ 并块必须用 AppendBridgeCells 补中间 3 格，否则一间 2×2 融合房是**四块互不相连的地板**，实测 200 种子 53 个抛异常 → 0。⑤ 门：一条链路两扇门在**两面不同的墙**上、各取共享墙中点；CarveLinkDoorHoles 两头各拉一条单宽轴对齐走廊打通（不需 BFS，几何已保证在同一条车道）。⑥ 校验器两处「按包围盒思考」改回按 RoomPlan.Cells 集合判（Overlaps / LinkDirectionWithGap + 新增 SpanOf）—— L 形房**包围盒相交、格子一格不碰**，旧判法会报假的「房间重叠」（12/200）。⑦ 	ools/dungeon_check 新增 CheckMapInvariants，**只读成品 DungeonMap**断言「走廊基格都在巷子带内」与「同房同朝向门格 ≤ 1」，不复用规划器内部逻辑（避免自己验自己）。**收尾清理**：删 DumpDbg 调试脚手架、无引用的 RoomMacroGraph.cs、.scratch/ 与各类 .zz* 临时产物。**验收**：200 种子 **200/200**、抛异常 0、不同布局 **200**、链路总数 1800 = 房间数 2000 − 200（每种子恰好 n−1，MST 成立）、门 3600 = 2×链路、走廊跑出巷子带 0、同墙多门 0；dotnet test **560/560**；dotnet build 0/0；守卫 errors=0 | scripts/spawn/rooms/RectMacroGrid.cs、scripts/spawn/rooms/PointRoomDungeonPlanner.cs、scripts/spawn/rooms/DungeonMapBuilder.cs、scripts/spawn/rooms/DungeonValidation.cs、	ools/dungeon_check/Program.cs、docs/architecture/ARCHITECTURE.md |
| 2026-11-13 | v37 | **自由尺寸房间 + 融合率驱动靠拢（v4，取代 §29 宏格）** | 用户打回 v3：「我一开始说的，如果房间是6x6的，那么生成需要占用7x7，应为外围一圈是墙壁。而却怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制。」机制口径：「房间大小随机，融合率随机，如果融合率抽到了融合，则房间大小随机往可以融合的大小上靠近。这个融合率后期也将作为角色等词条属性影响地图的。」① **去掉宏格**：新增 `FreeSizeRoomDungeonPlanner`，每间房独立抽宽/抽高（不要求 w==d），正交相邻直接判定，MST 连边——「道路不交叉 / 每面墙一个门」的真正来源是正交相邻 + 度数约束，宏格只是实现它的过硬手段。② **融合改为掷骰驱动**：所有房间对按中心距离排序，逐对掷 `FuseChance`；抽中就把 B 平移贴到 A 边（4 方向取位移最小且另一轴有重叠者），`MergeFrom` 取格子并集（L 形自然长出来）。融合率是一等配置，将来由角色词条驱动；实测单调：0→1199 房/0 融合，0.25→776/276，0.5→553/338，0.75→449/296，1.0→407/269。③ **挖出四个真缺陷**：(a) `tools/dungeon_check` 的 `BuildConfig()` 从没写 `RoomSideMin/Max`，`EffectiveRoomSideMin == Max == RoomSide == 4` ⇒ 每间房恒为 4×4 正方形；同一处还漏了 `FuseChance`（默认 0）⇒ **融合机制在整条工具链上一次都没触发过，而报告里没有任何一列在数融合，所以看起来是「通过」**。教训落成指标：报告新增「不同边长种数 / 宽≠高房间数 / 融合房数」三行。(b) `DungeonOptions.RoomSideMin/Max` 声明了却忘绑 `= *Default`，3D 实机同样退化成单一尺寸。(c) **MST 度数 ≤ 4 不足以保证「每面墙一个门」**：L 形/十字形房间在同一个罗盘方向上可能有两个凹口邻居，度数只有 2 也会让同一面墙开两扇门（seed 5 / fuse=1）⇒ Kruskal 增加 `wallTaken[room*4+direction]` 方向去重约束。(d) 贴边平移会把 B 扫过旁边的房间 ⇒ 50 种子里 45 种报「房间重叠 / 主出生图断连」⇒ 加并集包围盒冲突检查（碰撞即回滚）+ `LinkCount < RoomCount-1` 连通性门限 + 重试最后 1/4 次逐步收窄融合率（seed 27 / fuse=0.75 曾连续 32 次撞同一堵墙）。④ **删除 v3 死代码**：`PointRoomDungeonPlanner.cs`、`RectMacroGrid.cs`（红线 3）；`DefaultCategories()` 迁到共享部件 `RoomPlannerParts`，对外经新门面 `RoomTopologyDefaults.Categories()`（类保持 internal，否则 CS0051）。⑤ 计划器接入生产：`DungeonDebugScene` / `TileDebugScene` / `DungeonMap2DPanel` 三处全部换成 `FreeSizeRoomDungeonPlanner`。**验收**：200 种子 **200/200**、抛异常 0、不同布局 200、不同边长 **34 种**、宽≠高 **1018/1124**、融合房 **669**；`dotnet test` **560/560**；`dotnet build` 0 警 0 错；守卫 `errors=0 warnings=50`（全部来自另一会话的 `DebugUiStyle.cs`）。详见 `ARCHITECTURE.md` §30 |
| 2026-11-30 | v56 | **正式入口：`run/main_scene` 指向 `DungeonGame.tscn`（§33.9，T17）** | `project.godot` 的 `[application]` 增加 `run/main_scene="res://scenes/main/DungeonGame.tscn"` —— 此前该键为空，任何场景都要手填路径，正式场景实际上没有入口。验证：headless **不带场景参数**仍出 `[DungeonGame] hero=True variant=test_hero cell=(50,55) cellKind=Floor cells=11110 viewCells=11110`。§33.10 把剩余债务一次登记：Props 未实体化、碰撞只看格不看半径、子弹不撞墙、换图保留运行期状态。**验证**：`dotnet build` 0/0；`dotnet test` **597/597**；默认主场景 headless 启动成功；守卫 `errors=0` | `project.godot`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v55 | **战斗接缝：施放原点与鼠标瞄准（§33.8，T16）** | 两处「契约写好了但没人接」的断点。① **施放原点**：`SkillCastSystem` 的 `RefreshChunkOrigin(int)` 是空壳（把 `_originX/Y/Z` 写成 0）且**全仓 0 个调用点**，于是 `ctx.Origin` 恒为 `(0,0,0)`，所有子弹/特效从世界原点出膛——在原点附近看不出来，576m 大地图上是静默错误。改为在真正施放的分支里按施放者取 `World.TryGet(owner, out Transform3 t) ? t.Position : Vector3.Zero`，删掉死字段与空壳方法。② **鼠标瞄准**：`AimTarget` 的组件文档明确写「宿主把光标世界点写进 `Point` 并置 `HasTarget=true`，系统只做夹取/平滑」，但 `CharacterSession.OnWorldPointChanged` 是空实现，`Point` 从未被写、`Direction` 永远是装配初值 `+Z` —— 鼠标怎么动都朝同一方向开枪。在 `Tick` 的 ②（喂相机射线）与 ②b（移动驱动）之间新增 ②a：`_cursorAim.HasWorldPoint` 时写 `AimTarget.Point/HasTarget`（宿主是唯一写入方）。③ **场景探针 `--fire-probe`**：30 帧 `PressPrimaryForSmoke()` 走真实技能链路，统计 `Query<ProjectileMotion, Transform3>`：实测 `fireProbe bullets=2 maxY=0.000 minOriginDist=440.232 casts=2 ok=True`——子弹在人物附近出膛（离原点 440m 而非 0）、Y 恒 0。**验证**：`dotnet build` 0/0；`dotnet test` **597/597**（新增 2 例：`ctx.Origin` = 施放者位置、施放者移动后跟随）；守卫 `errors=0`。**如实登记**：headless 没有鼠标世界点，「鼠标动 → 子弹朝哪飞」只能人工在 Windows 上验；自动证据只覆盖到组件写入路径与技能消费 `ctx.Origin` | `scripts/skill/SkillCastSystem.cs`、`scripts/host/CharacterSession.cs`、`scripts/host/DungeonGameScene.cs`、`tests/Characters/SkillCastOriginTests.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v53 | **墙体阻挡 `TileCollisionSystem`（§33.7，T15）** | ① **碰撞**：新增 `scripts/actor/TileCollisionSystem.cs`（零 Godot）：`FixedUpdate` + `[UpdateAfter(MovementSystem)]`，查询 `<Transform3, Velocity, Hurtbox>` 但只处理带 `IncomingDamage` 的实体（子弹有 Hurtbox 却不该被钉住）；判据直接查 `MapTileSpawnSystem.IsWalkable`（与地图同一批 `<MapCell, Transform3>` 实体，不碰 Godot 物理）；用 `pos - vel*dt` 反推移动前位置做按轴回滚（不新增 `PreviousPosition` 组件）；回滚后仍卡在实体格里则 `TryFindNearestWalkable` 自愈。② **场景探针 `--wall-probe`**：在出生点附近按切比雪夫环找「贴着不可走格的可走格」，挪人过去后**伪造 180 帧朝墙输入**，走真实的「意图→移动→阻挡」链路；实测 `blocked=True distance=2.996 frames=180 from=(46,52) to=(46,52) blockedCount=1`。③ **探针独立复现了 T9 的根因**（已由 v51 修掉）：最初 `distance=0.000`，逐层打印看到 `MoveIntent=(-1,0) mag=1`、`hasAim=True`、`hudSpeed=5.2`，但 `Velocity` 恒 0；`PipelineDiagnostics` 里只有 `input_* / dash_impulse`，`move_standard/aim_cursor/fire_primary` 不在管线里 —— 词表错配导致三组系统从未装配。合并 v51 后同一探针立刻看到三组系统，并走出 `distance=2.996` 后撞墙停住。**合并处置**：本分支对词表的改动与 v51 重复，合并时取 main 版，只保留碰撞与探针。**验证**：`dotnet build` 0/0；`dotnet test` **595/595**（新增 6 例碰撞）；探针 `blocked=True`；守卫 `errors=0` | `scripts/actor/TileCollisionSystem.cs`、`tests/Actor/TileCollisionSystemTests.cs`、`scripts/host/DungeonGameScene.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v49 | **正式游戏场景 `DungeonGame.tscn`：人物/战斗接进 ECS 3D 地牢（§33，T14）** | 用户：「开始将游戏系统和地图系统结合，给出一个正式的场景」。① **装配**：`World` + `SystemPipeline` 先 `Add(MapTileSpawnSystem)`（**不 Build**），生成地图并取出生格后再 `new CharacterSession(同一 World、同一 pipeline…)`——会话构造时把角色系统族加进来并统一 `Build`；一个世界一帧一条管线，地图实体与角色实体共享同一次命令提交与帧序。② **出生**：`MapCells.TryFindSpawnCell` 取离地图中心最近的 `Floor`（无 Floor 退 Door/Corridor，距离并列取 index 最小）；`R` 换图时新墙可能压在玩家身上，索引要等下一帧 Tick 才重建，故置 `_relocatePending`、Tick 后用 `TryFindNearestWalkable` 挪人。③ **按格查地图**：`MapTileSpawnSystem` 新增稠密索引 `_cellEntities[z*width+x]`（存 `Commands.Create` 的预留句柄，查询前一律 `IsAlive`），开放 `TryGetCellKind` / `IsWalkable` / `TryFindNearestWalkable`，为 T11 碰撞提供**同一批 `<MapCell, Transform3>` 实体**的读口，不建第二套格子真源。④ **三个既有缺陷（都不是本场景引入）**：(a) **W/S 恒失效**——`PlayerInputIntentSource` 找 `actor_move_forward/back`，`project.godot` 只有 `actor_move_up/down`，改为 up/down；(b) **人物在任何场景里都看不见**——`BuildViewStyle` 在 `ColorHex` 为空时仍用 `Colored(...)`，而 `Colored` 硬写 `HasColor=true`，白模拿到 `(0,0,0,0)` 全透明材质（截图中心 94.7% 是地板色才暴露），改为把 `TryParseColor` 的结果真正传下去；(c) **距原点 >200m 的实体被永久剔除**——`TransformBridge` 的剔除原点固定在构造时的相机位置（当时在原点），576m 大地图上必然踩到，改为 `cullingOriginProvider` 每帧读相机位置。⑤ **为什么 `EnableMoveDriving` 必须显式接**：`DriveMoves()` 只驱动登记过的实体，全仓此前只有训练房走查探针调过，所以「按键只进 `ActorIntent`、`MoveIntent` 恒零、人不动」是常态（T9 的同一根因）。⑥ **截图时序**：视图桥首帧 `alpha=0`，人物位置第二帧才写对，而 `GetViewport().GetTexture().GetImage()` 读的是上一帧纹理——`--shot` 等 2 帧会拍到空画面，定到 10 帧。**验证**：`dotnet build` 0 错 0 警；`dotnet test` **589/589**；headless `[DungeonGame] hero=True variant=test_hero cell=(50,55) cellKind=Floor cells=11110 viewCells=11110 buckets=4`；`--shot` 截图可见红色胶囊人物站在地板格上；守卫 `errors=0`（worktree 无 baseline，50 条 warning 全为本工作树外既有项）。**未做**：墙体碰撞（T15）、鼠标瞄准/子弹原点（T16）、`run/main_scene`（T17） | `scripts/host/DungeonGameScene.cs`、`scenes/main/DungeonGame.tscn`、`scripts/spawn/rooms/MapCell.cs`、`scripts/spawn/rooms/MapTileSpawnSystem.cs`、`scripts/host/control/PlayerInputIntentSource.cs`、`scripts/host/bridge/TransformBridge.cs`、`scripts/host/CharacterSession.cs`、`tests/Rooms/MapCellWalkabilityTests.cs`、`docs/tasks/BOARD.md`、`docs/architecture/ARCHITECTURE.md` |
| 2026-11-30 | v38 | **ECS 3D 地图场景：2D 网格逐格变成实体，视图按类型画彩色方块（§32）** | 用户：「现在的地图 2D 版本已经完成。使用 ECS 的模式，基于这个 2D 数据，生成 3D 场景。场景暂时使用方块作为数据，颜色代表不同数据类型」，随后定调「这是正式场景的底座，后续所有地图都以这套系统运转」。① **组件** `MapCell`（Identity Owner / X / Z / Kind / RoomSlot / DoorSlot）+ `MapCells.Collect`（行优先、跳过 OutOfGrid）+ `TileGridSpace.Center`（格→世界坐标唯一换算点），零 Godot、测试工程直接编译。② **系统** `MapTileSpawnSystem`：`Load` 只记快照 + `Version++`，下一帧 OnExecute 一次性「收集旧 Owner → Commands.Destroy → Create + Set<Transform3>」，全部走帧末命令缓冲（J5）；没有新 Load 的帧不重复生成。③ **视图** `TileBatchView`：按 `DungeonCellKind` 分桶建 MultiMesh，版本没变不重建；材质 **Unshaded**（颜色即类型，受光会让同类型出现多种颜色）；几何比例地面 0.06 / 门 0.12 / 墙 0.55。④ **正式场景** `scenes/main/DungeonWorld.tscn`（`--seed` / `--shot` / HUD / R 换图），删除已无引用的 `TileDebugScene` / `TileSceneRenderer`。⑤ **关键修复**：`DungeonOptions` 默认值（24×24 / 4~8 格房）对 v4 规划器已失效，所有种子都抛「32 次尝试都没能生出合法地牢」；把 2D 面板的「种子 → 随机参数 → 三份 Config」抽成 `DungeonGenerationPreset`（零 Godot），2D 面板与 3D 场景共用，改规则只改一处。⑥ **两个口径坑**：`World.EntityCount` 是槽位高水位不是活实体数（换图后可能是旧+新，判断剩余格子必须查 `Query<MapCell>`）；`Entity.None` 的 index 是 -1，`default(Entity)=(0,0)` 的 `IsNone` 为 false 但已死，有效实体还要看 `Generation>0`。**验证**：seed 1/2/7 均 `viewCells == cells`（11110 / 12625 / 10500），seed 2 截图确认按类型上色；`dotnet build` 0 错 0 警；新增单测 7（MapCell）+ 6（SpawnSystem）+ 4（GenerationPreset）全绿；全量 577/580（3 个 `GeneratedPath_*` 因 `data/generated` 未生成，干净 main 上同样红）；守卫 `errors=0`。**未做**：Props 未实体化；旧 `tile_catalog.json` 路径仍存在但无场景使用；R 键无头下未实按 |
## 12. 待办与下一步（按优先级）

| 优先级 | 待办 | 产出位置 | 完工时必须回写本文件的章节 |
|---|---|---|---|
| **P0** | 建目录骨架 + `.gitkeep`；首次 `dotnet build` 生成 `BiuBiuOrigin.csproj` | `scripts/**`、`scenes/`、`data/`、`shaders/`、`tests/` | 1.2、1.3、11、12 |
| **P0** | 落 `Game.Core` 最小件：`IRandomProvider` + `IPoolable` + 事件类型骨架 | `scripts/core/` | 3.2、6.5、11 |
| **P0** | 数据管线 MVP：`characters.xlsx`(Characters/Status) + `combat.xlsx`(Weapons/Projectiles) + `presentation.xlsx`(Effects) → `.tres` + index，含校验点 ①~⑤ | `tools/data_pipeline/`、`data/excel/`、`data/generated/` | 4.2、4.3、4.9、10(R7)、11 |
| **P0** | 落 `CharacterDef/WeaponDef/ProjectileDef/EffectDef` 四个 `Resource` + `IConfigSource` | `scripts/data/` | 3.2、4.2、11 |
| **P1** | 战斗最小闭环：靶子 + 子弹 + `IDamageable`/`IAttacker`/`IDamageModifier` | `scripts/combat/`、`scripts/actor/` | 3.2、6.2、11 |
| **P1** | 数值系统：`StatId` + `StatPackage` + `StatCalculator`（公式读 `progression.xlsx` 的 `Formula` Sheet） | `scripts/data/`（`Game.Data`） | 3.2、5.2、5.3、11 |
| **P1** | 打击感反馈：HitStop + 白闪 + 击退（参数全部走 `EffectDef`） | `scripts/actor/`、`shaders/` | 6.4、7.3、11 |
| **P1** | 对象池（`IPoolable`）+ 抛射物池化 | `scripts/core/` | 3.2、9.4、11 |
| **P1** | **`IVisualDescriptor` 落地**（外观描述符 + `ApplySlot`），为「夺舍」换皮铺路 | `scripts/actor/`、`scripts/data/` | 3.2、8、11 |
| **P2** | Actor 系统：`IActor` + `IMovementDriver`（玩家/AI/击退三驱动）+ **`IActor.TryApplyTakeover`** | `scripts/actor/` | 3.2、11 |
| **P2** | 技能系统：`ISkill`/`ISkillTarget`（声明在 `Game.Data`、实现在 `scripts/skill/`）+ 第一个技能；`ISkillCaster` 签名已定稿（03 §4.1），开工直接实现即可 | `scripts/skill/`、`scripts/data/` | 3.2、6.3、11 |
| **P2** | 肉鸽骨架：种子、房间、波次（`Game.Spawn`） | `scripts/spawn/`、`progression.xlsx` 的 `Waves` Sheet | 4.7、11 |
| **P2** | **房间/地牢：门状态机（封锁/清场开锁/单向）落在新 `SystemBase` + `RoomState` 组件；多房间流式加载** | `scripts/spawn/`、`scripts/host/` | **14.7**、4.7、11 |
| **P2** | UI 骨架 + HUD（仅依赖只读接口） | `scripts/ui/`、`scenes/ui/` | 8.4、8.6、11 |
| **P2** | **「夺舍」验证任务**：走完 5 步（取 Base 包 + 取 ISkill 列表 + 换 IVisualDescriptor），验证规则6/7 设计成立 | `scripts/skill/`、`scripts/actor/`、`combat.xlsx` 的 `Skills` Sheet | 3.2、5.2、11 |
| **P3** | 渲染基线：`toybox_lit.gdshader` + 环境预设 | `shaders/`、`scenes/` | 7.3、11 |
| **P3** | 描边 + 受击闪 shader | `shaders/` | 7.3、11 |
| **P3** | 第一个 `CompositorEffect` 后处理 | `native/` 或 C# 绑定 | 7.2、7.3、11 |
| **P3** | GDExtension 骨架（需先 `--dump-extension-api`） | `native/`、`addons/biu_biu_native/` | 7.2、10(R2/R3)、11 |
| **P3** | 编辑器可视化调参插件 | `addons/biu_biu_editor/` | 8.6、11 |
| **P3** | 性能基线场景 + 实测回填 9.5 | `tests/` 或 `scenes/debug/` | 9.5、11 |
| **P3** | 一键校验（守卫 + build + 测试）接 CI | `tools/` | 10(R11)、11 |
| **P3** | **`EntityDestroyed` 事件的生产端**：目前 `World.Destroy` / `CommandBuffer.Flush` 销毁实体时**不广播任何事件**，导致 `EventBus.EntityDestroyed` 全工程只有声明没有生产者。视图池已不依赖它（§38：槽位记实体号 + `World.IsAlive` 自查），但统计 / 存档等消费方仍会各自扫存活状态；正解是内核销毁成功时发一次事件 | `scripts/core/ecs/`（`World`/`CommandBuffer`/`EventBus`） | 10、11 |

---

## 13. ECS 运行时骨架（落地汇总，2026-11-03）

> **本章是 [ECS.md](ECS.md) 的「施工验收报告」**，回答三个问题：**哪些落地了、踩了什么坑、后面怎么填**。契约形状一律以 ECS.md 为准，本章只记事实与教训。

### 13.1 落地清单

| 层 | 目录 / 文件 | 内容 | 验证方式 |
|---|---|---|---|
| 基础件 | `scripts/core/{Events,Handles,Pool,Random}/` | `EventBus`（8 类事件）、`ActorHandle`/`Actors`、`ObjectPool<T>`、`DeterministicRandom` | `tests/Determinism/`、`tests/Allocation/` |
| **ECS 内核** | `scripts/core/ecs/` | `World`、`Archetype`、`Entity`、`Query`、`CommandBuffer`、`SystemBase`、`SystemPipeline`、`TypeSet`、`ComponentTypeRegistry`、11 个官方组件 | `tests/Kernel/`（生命周期、chunk、管线、命令） |
| **宿主** | `scripts/host/` | `FixedFramePipeline`（七阶段）、`WorldHostOptions`、`HostEventQueue`、`CommandFlushSystem`、`ViewRegistry`、`TransformBridge`、`VisualBridge` | 编译 + 冒烟场景 |
| 系统族 | `scripts/actor/`、`scripts/spawn/` | `MovementSystem`（FixedUpdate 积分）、`LifetimeSystem`（到期投递销毁命令）、`SpawnDirectorSystem`（按配置生成） | 编译 + 冒烟场景 |
| 测试 | `tests/` | 63 用例：实体生命周期、chunk/管线、命令缓冲、分层约束、确定性、零分配 | `dotnet test` → **63/63 通过** |
| 工具 | `tools/check_all.ps1` | build → 守卫 → test 一键 | 退出码 |
| Native | `native/` | CMake + godot-cpp master + `EcsBatchLayout` 头 + stub | 产出 `addons/biu_biu_native/*.dll` |

**当前验证状态（2026-11-03 实测）**：

```text
dotnet build                              → 0 错误 0 警告
dotnet test tests\BiuBiuOrigin.Tests...   → 63 通过 / 0 失败
powershell tools\check_architecture.ps1   → new=0 existing=0 errors=0 warnings=0, exit 0
```

### 13.2 一帧七阶段（唯一实现处）

`scripts/host/FixedFramePipeline.Tick()` 是**阶段顺序的唯一落地处**，任何调整都是架构变更：

```text
PreUpdate → FixedUpdate×N → Update → LateUpdate → CommandFlush → 事件派发 → 视图桥
```

| 阶段 | 干什么 | 为什么必须在这个位置 |
|---|---|---|
| `PreUpdate` | 输入采集、随机子流推进 | 采集必须在所有决策之前；且不产生结构化变更 |
| `FixedUpdate ×N` | 位移积分、命中检测 | 吃**恒定 dt**（1/`FixedHz`），是「同 seed 同结果」的唯一来源 |
| `Update` | 计时、冷却、结算、投递生成/销毁命令 | 每帧一次；与固定步解耦 |
| `LateUpdate` | 数值同步、表现只读数据采集 | 在结算之后、提交之前，能读到本帧最终逻辑值 |
| `CommandFlush` | **本帧唯一允许结构化变更的时刻**（J5） | 所有 Span 已释放，此时迁移/新建 chunk 不会破坏遍历 |
| 事件派发 | `HostEventQueue.DispatchAll(EventBus)` | 世界结构已稳定，订阅方看到的是**一致快照** |
| 视图桥 | `VisualBridge` → `TransformBridge` | 只读 ECS 数据写 `Node3D`，不回写逻辑 |

> **`FixedUpdate` 不吃引擎 `_PhysicsProcess` 的 delta**：引擎物理步长由全局设置决定，改它等于改玩法，且回调时机不可控。宿主自持累积器，`_maxStepsPerFrame` 兜底防「补帧死亡螺旋」，超出的时间直接丢弃。

### 13.3 数字从哪里来（数据驱动的过渡态）

`WorldHostOptions`（`[GlobalClass] Resource`）承载 **13 个 `[Export]` 可调数值**：`FixedHz`、`MaxFixedStepsPerFrame`、`TimeScale`、`CullingDistance`、`ViewPrewarm`、`ProjectileLifetimeSeconds`、`ProjectileSpeedMin/Max`、`SpawnRadius/Height`、`ProjectileScale`、`StatsIntervalFrames`、`MinFramesToPass`。

**为什么这是合规的**：规则4 允许「文件 / Excel / 插件可视化修改」三条路径。Excel 未落地期间，`.tres` 资源文件 + Inspector 可视调参 = 「文件 + 可视化」两条都满足。系统侧只接收 `SpawnSettings` 这个**普通 C# 值对象**（`scripts/spawn/SpawnSettings.cs`），**不认识 `Resource`** —— 所以 Excel 落地后，只需在 `DataLayer` 里把 `SpawnSettings` 从 Excel 行填出来，**`SpawnDirectorSystem.cs` 一个字都不用改**（规则7：0 个文件改动）。

> 结构性常量（`Math.PI * 2`、浮点 eps、数组预分配容量）不属于玩法数值，已按守卫要求在行尾标注 `// arch-ok: <理由>`，共 26 处；覆盖后守卫 0 warning。

### 13.4 组件与系统的当前清单

**11 个官方组件**（`scripts/core/ecs/components/OfficialComponents.cs`，全部 `unmanaged struct` + 首个字段 `[Identity] Entity Owner`）：
`Transform3`、`Velocity`、`Team`、`Lifetime`、`Health`、`StatLayerSlots`、`Rigid`、`Projectile`、`TakeoverState`、`View`、`Hurtbox`

**3 个已落地系统**：

| 系统 | 组 | 职责 | 关键纪律 |
|---|---|---|---|
| `MovementSystem` | FixedUpdate | `Position += Linear * dt` | 只做线速度；转向交给别的系统 |
| `LifetimeSystem` | Update | `Remaining -= dt`，到期 → **投递** `Destroy` 命令 | 两遍扫描：先减法收进旁路数组，遍历结束后才投递命令（J5） |
| `SpawnDirectorSystem` | Update | 按 `TargetAliveCount` 每帧补满，走 `CreateDeferred` + 逐个 `Set` | 用 `_random.Fork(SpawnSalt)` 拿独立子流，别人多调一次随机不影响它 |

**新增一种实体 = 1 个文件**（在 `ViewModel.Components(world)` 里加一行静态列表 + 写它的生成函数）。

### 13.5 踩坑记录（**后面填内容前必读，这四条都是真炸过的**）

内核实现过程中暴露的四个真实缺陷，全部已修并有测试守护。**它们都属于「看起来能跑、结果是错的」类型**，所以必须写下来：

1. **原型签名碰撞（最严重）**：`TypeSet` 的签名折叠原本是 `hash = hash*31 + id` 且从 0 起算 → 单元素集合 `{k}` 折叠结果恒等于 `k`，于是 `{Pos}` 与 `{Vel}` 撞成同一个原型，实体被塞进**布局错误的 chunk**。修法：签名改为「先混入长度 + 黄金比例种子，再逐项乘黄金比例折叠」，并让 `TypeSet._hash` 与 `ComputeSignature` **共用同一函数**（两处不一致会导致「存进去」和「查出来」分叉）。
2. **命令值错位一位**：`CommandValueQueue.WriteInto` 原本只认 `logicalIndex == 0`（永远取队首），而 `Set<T>` 记录的是入队时的绝对下标 → 同一组件连续 Set 三条时后两条被静默丢弃。改为「按队首消费」；并且**命令被跳过时必须调 `SkipHead()`** 消费掉那个值，否则后续同组件命令整体错位。
3. **预留实体被误判为「已生成」**：`ReserveEntity` 占槽位后 `IsAlive` 即为 true，导致 `ExecuteDeferredCreate` 第一行就把它当重复命令跳过，**整批 `CreateDeferred` 全部失效**。修法：「已生成」的判据改为 `ArchetypeIndex != NoneArchetype`（是否已落进原型），而不是 `IsAlive`。
4. **`.csproj` glob 吞掉 MSBuild 产物**：`Godot.NET.Sdk` 的默认 `**/*.cs` 会收进 `.godot/mono/temp/obj/**/*.AssemblyInfo.cs`，报 8 条 CS0579「特性重复」。且 **`<Compile Remove>` 放在 Project 级 `ItemGroup` 里不生效**（SDK 在 target 阶段才加默认项）——必须用 `DefaultItemExcludes` 在求值阶段剔除，并在 target 阶段 `BeforeTargets="CoreCompile"` 再兜底一次。

> **方法论教训**：以上四条全部是**测试先红、人后修**。ECS 内核这种「内存布局 + 生命周期」密集的代码，**没有测试就等于没有实现** —— 63 个用例里每一个都至少在某个时刻抓到过一个真 bug。

### 13.6 下一步（填充顺序建议）

1. **`scripts/combat/`**：按 §6.1.1 的映射表落 `HitDetectionSystem`（FixedUpdate）+ `DamageResolveSystem`（Update）。这一步会首次用到 `Hurtbox`、`Health`、`Projectile` 三个组件。
2. **`scripts/data/` + `data/excel/`**：把 `WorldHostOptions` 的 13 个数值迁到 Excel，`SpawnSettings` 改由 `DataLayer` 填充 —— **这是验证「规则4 + 规则7 是否真的成立」的关键一步**；如果那时发现要改系统代码，说明这层的抽象没做对，要回来重做。
3. **`scripts/skill/`**：`ISkillCaster` 签名已定稿，可直接实现。
4. **性能实测**：跑满 §9.3 的 500 抛射物，回填 §9.5；不达标再考虑 `ForEachJob` 或 `IEcsBatchSolver` 下沉 C++（R15）。

---

## 14. 房间与地牢（场景抽象，2026-11-04 落地）

> **给下一个接手的人：** 这一节回答「场景长什么样、怎么随机、谁负责哪一段」。形状真源在代码里：
> `scripts/spawn/rooms/`（规划，零引擎依赖）+ `scripts/host/Dungeon*`（表现，唯一 `using Godot` 处）。
> 下面每条都写了「为什么这么切」，改之前先读理由。

### 14.1 现状（一句话）

**地牢 = 一张由纯值数据描述的图**。`IDungeonPlanner.Plan(config, seed, generation)` 产出
`DungeonLayout{ Rooms, Links, Doors, Start, Boss, Entrance }`，之后所有环节（校验、内容槽、装饰、ECS 生成、建场景）
都**只读这张图**、不再掷骰。同 seed → 逐字节相同的一张图（可回放、可复现 bug）。

```text
       DungeonConfig(纯值)          IRandomProvider(seed)
             │                            │
             ▼                            ▼
   ┌──────────────────┐         ┌─────────────────────┐
   │ IDungeonPlanner  │◀────────│ Fork(salt) 子流隔离 │
   └────────┬─────────┘         └─────────────────────┘
            ▼  DungeonLayout（不可变：房间/链路/门/锚点/深度/关键路径）
   ┌──────────────────┐
   │ DungeonValidation│  6 条不变式：不重叠 / 1起点1Boss / 门方向 / 主图连通 / 隐藏房只走密道 / 深度一致
   └────────┬─────────┘
            ▼
   ┌──────────────────┐      ┌──────────────────┐      ┌───────────────────┐
   │IRoomContentPlanner│────▶│  ContentSlot[]   │────▶│IRoomContentSpawner│──▶ CommandBuffer（J5）
   │（槽位：怪/道具/Boss/│      │（圆-圆不重叠）    │      │（按 RoomCategory） │      │
   │  玩家出生点）      │      └──────────────────┘      └───────────────────┘      ▼ 帧末 Flush
   └──────────────────┘                                                                 │
   ┌──────────────────┐      ┌──────────────────┐                                       │
   │ IRoomDecorLayout │────▶│ DecorPlacement[] │────▶ DungeonSceneBuilder ──▶ Node3D 树（Host 层，单向）
   └──────────────────┘      └──────────────────┘         （地面/墙/门洞/glb 装饰）
```

### 14.2 抽象层次（为什么分四层，而不是一个大 `LevelGenerator`）

| 层 | 类型 | 输入 → 输出 | 依赖 | 可测方式 | 规则7：新增什么要改几个文件 |
|---|---|---|---|---|---|
| **L1 值词汇** | `RoomCategory` / `RoomDirection` / `DoorKind` / `RoomId` / `GridOffset` / `RoomPlan` / `RoomLink` / `RoomDoor` / `DungeonLayout` | — | 零依赖（`unmanaged` 优先） | 编译期 | 新枚举值 = 1 文件（并同步 §14.3） |
| **L2 规划** | `IDungeonPlanner` / `IRoomContentPlanner` / `IRoomDecorLayout` | `DungeonConfig` + seed → 不可变数据 | `Game.Core`（随机源）+ L1 | **裸 .NET**（`tests/Rooms/`） | **新拓扑风格 = 1 文件**（实现 `IDungeonPlanner`）+ 装配 1 行 |
| **L3 生成** | `IRoomContentSpawner` + `RoomBuildContext` | 槽位 → `CommandBuffer` 命令 | L1 + `Game.Core.Ecs` | 直接用 `World` 跑 | **新房间内容 = 1 文件**（实现 `IRoomContentSpawner`）+ 装配 1 行 |
| **L4 表现** | `DungeonSceneBuilder` / `DungeonRoomView`（`scripts/host/`） | `DungeonLayout` + 槽位 → `Node3D` | 唯一允许 `using Godot` | Godot headless 跑 + 截图 | 新房型外观 = 数据（材质/模型表）0 代码 |

**为什么必须切在「L2 结束」**：随机的正确性只取决于 L1/L2；把它们做成纯函数后，
「跑 200 个 seed 全部通过 6 条不变式」这种性质测试才可能在毫秒级里做完（做法见 `tests/Rooms/`）。
一旦让规划器直接建节点，随机就成了「只能肉眼看的表演」。

**为什么不把房间做成 ECS 实体**：房间的生命周期是「一层」级别且整层不变，与逐帧实体是两个量级。
混进 `World` 会让 `Query` 多出几十个不参与每帧遍历的原型（J6 查询形状变脏），
且房间图需要「不可变、可序列化、可裸测」——这些都不是 ECS 组件的强项。房间里的**内容**
（怪、可破坏物、道具）仍然是 ECS 实体，由 L3 生成。

### 14.3 房间类型（用户点名的四类 + 三档扩展位）

| `RoomCategory` | 语义 | 拓扑约束 | 门规则 | v1 内容 |
|---|---|---|---|---|
| `Start` | 玩家出生点 | 恰好 1 个，在图中心附近 | 全部开放 | 1 个 `PlayerStart` 槽 + 少量刷怪槽 |
| `Combat` | 怪物房 | 随机池默认项 | 未清场时封锁 | 若干 `Spawn` 槽 |
| `Special` | 奖励/商店等特殊功能房 | ≥ `MinSpecialRooms`，**优先挂侧枝** | 开放 | `Prop` / `Interactable` / `Reward` 槽 |
| `Hidden` | 隐藏房 | 只能经 `DoorKind.Secret` 到达；`OnMainGraph=false` | 秘密通道不画门、不上地图 | `Reward` 槽 |
| `Prototype` | 原型测试房 | 数据里 `IncludeInRandom=false`，只能被显式指定 | 开放 | 可直出怪物/机关 |
| `Boss` | 关键路径终点 | 恰好 1 个，`Depth ≥ MinBossDepth` | 需清场 | 1 个 `BossSpawn`（房间最深处）+ 刷怪槽 |
| `Safe` | 安全房（存档点/教学） | 紧邻起点 | 默认开放 | 无怪 |

> **「新增一种房间」的正确做法**：如果是新的**拓扑职责** → 加一个 `RoomCategory` 值（1 文件 + 同步本表）；
> 如果只是同职责的新内容（新商店、新机关房）→ **加一行 `RoomCategorySpec`**（Archetype / 权重 / 是否进随机池），
> 规划器、生成器、建场景 **0 代码改动**。这正是规则7 表里「新关卡/波次 = 0 代码」的落地方式。

### 14.4 随机与「合理」的判据（不变式清单）

「合理」在这里**不是审美评价，是可执行的断言**；`DungeonValidation.Validate` 在规划完成后立刻跑，不过就抛中文异常（随机系统宁可当场炸）。

| # | 不变式 | 守护它的代码/测试 |
|---|---|---|
| 1 | 房间互不重叠、全部落在网格内 | `DungeonValidation` + 性质测试 |
| 2 | 恰好 1 起点、1 Boss；`Depth ≥ MinBossDepth` | 同上 |
| 3 | 每条链路两端贴边且朝向一致；每条链路正好 2 扇门 | `AdjacentLinkDirection` + `CheckDoors` |
| 4 | 主出生图从起点连通所有非隐藏房；`RoomPlan.Depth` == BFS 深度 | `CheckReachability` |
| 5 | 隐藏房只经 `IsSecret && !OnMainGraph` 的链路到达 | `CheckHiddenRooms` |
| 6 | 内容槽之间圆-圆不重叠，且离墙/离门有安全距离 | `GridContentPlanner` + 测试 |

确定性纪律：规划器内部只用注入的 `IRandomProvider`，且**每个子系统 Fork 自己的盐**（房间内容 / 装饰 / 门都各一条流）。
于是「给商店多掷一次随机」不会打乱「怪物编队」——这是同 seed 回放成立的必要条件。

### 14.5 与宿主的关系（ECS 边界）

- **房间不产生实体**。L3 只通过 `IRoomBuildContext.Commands`（= `World.Commands`）写生成命令，帧末 `CommandFlush` 落地（J5）。
- **节点不反写**。`DungeonSceneBuilder` 只读 `DungeonLayout`，`World → Node` 单向（ECS.md §7.1）。
- **数值进 Host 的两个入口**：`DungeonOptions : Resource`（可在 Inspector / `.tres` 调，规则4 的「可视化修改」路径）
  → `ToConfig()` → 纯 C# `DungeonConfig`。Excel 落地后，`ToConfig()` 改从 `progression.xlsx` 的 `Dungeon` Sheet 读，**规划器一行不改**。
  > ⚠️ **现状口径（2026-11-11 订正，见 `docs/MODULE_MAP.md` P4）**：`data/excel/progression.xlsx` **当前不存在**
  > （`data/excel/` 下只有 `characters.xlsx` / `combat.xlsx` / `l10n.xlsx`）。所以**今天地牢参数的唯一真源就是
  > `DungeonOptions`**，`progression.xlsx` 是**目标形态**、不是已存在的事实。本文 §14 中一切「从 progression.xlsx 读」
  > 的表述都应按「将来」理解；在那之前改地牢参数请改 `DungeonOptions` 默认值或其 `.tres`。

### 14.6 扩展点登记（新增 §3.2 之外的房间域接口）

| 接口 | 职责 | 声明/实现位置 | 已落地? |
|---|---|---|---|
| `IDungeonPlanner` | 种子 → `DungeonLayout`（唯一随机处） | `Game.Spawn.Rooms` / `scripts/spawn/rooms/` | ✅ v2：`PointRoomDungeonPlanner`（§28，v1 `BranchDungeonPlanner` 已删除） |
| `DungeonValidation` | 6 条不变式校验（静态类，非接口） | 同上 | ✅ |
| `IRoomContentPlanner` | 布局 → `ContentSlot[]` | 同上 | ✅ v1：`GridContentPlanner` |
| `IRoomContentSpawner` | 槽位 → 生成命令 | 同上 | ✅ v1：`DefaultRoomContentSpawner` |
| `IRoomDecorLayout` / `DecorCatalog` | 布局 → `DecorPlacement[]` | 同上 | ✅ 接口 + 目录；v1 实现最小 |
| `IRoomBuildContext` | 生成器能做的全部事（命令/随机/换算） | 同上 | ✅ `RoomBuildContext` |

### 14.7 约束与下一步

**约束**：① L2 不得 `using Godot`、不得 `new` 随机源；② L3 不得直接 `World.Create/Destroy`（J5）；③ 房间图不可变——需要「探索式增量生成」请另起类型，不要给 `DungeonLayout` 开可变开关；④ 所有尺寸/权重/数量进 `DungeonConfig` 或数据，代码里出现玩法数值 = 违规（GS005）。

**下一步**：① `progression.xlsx` 的 `Dungeon` Sheet 承载 `DungeonConfig` + 房型表，`DungeonOptions` 改为只读生成物；
② 门的状态机（封锁/清场开锁/单向）落在 `scripts/spawn/` 的新 `SystemBase`，房间运行时状态用组件（`RoomState{ RoomIndex, Cleared, Visited }`）表达；
③ 多房间流式加载（一次只建当前房 + 相邻房的视图，其余只留数据）——这是 100+ 房间时的必选项（§9 预算）。

### 14.8 2D 栅格地图层（2026-11-05 落地）：可目视、可验证的拓扑视图

> **为什么加这一层**：3D 白盒能走，但「哪里通、哪里堵」在 3D 里根本看不出来，
> 无法快速判断生成器是不是出了拓扑问题。于是把**同一份 `DungeonLayout`** 再投影成一张
> 俯视 2D 格图：**正方形 = 房间格，颜色 = 房型/地砖，方块 = 障碍**。它是「地图体检」的可视化，
> **不替代 3D**，也不碰 ECS —— 3D 仍是唯一玩法路径。

**四件落地物（都在 `scripts/spawn/rooms/` 与 `scripts/host/debug/`）**：

| 物 | 职责 | 位置 |
|---|---|---|
| `DungeonMap` | 只读栅格地图：`Kind[]`（格子类型）+ `RoomSalt[]`（属于哪间房）+ `DoorSlot[]`，char 化 `ToArt()/FromArt()` | `scripts/spawn/rooms/DungeonMap.cs` |
| `DungeonMapBuilder` | `DungeonLayout` → `DungeonMap`：铺地面 → **共享墙保持是墙** → 打门（唯一开口）→ 挖秘密通道 → 补门洞 → 撒障碍 | `scripts/spawn/rooms/DungeonMapBuilder.cs` |
| `DungeonMapConfig` | 栅格化的可调参数（margin / 障碍密度 / 离墙格数…），全部 `With()` 派生，不可变 | `scripts/spawn/rooms/DungeonMapConfig.cs` |
| `DungeonMapCheck` | 体检：泛洪可达性、房间是否被障碍割裂、陷阱格、Boss 可达、**隐藏房隔离 + 经秘密通道可达** | `scripts/spawn/rooms/DungeonMapCheck.cs` |

**字符图例**（`ToArt()` 与 `tools/dungeon_check --map --gallery N` 共用）：

| 字符 | 含义 | 字符 | 含义 |
|---|---|---|---|
| `#` | 墙 | `+` | 门 |
| `.` | 普通地面格 | `,` | 走廊（**正常布局下为 0 格**，只在门偏半格时补一格门洞，见 §14.8.2） |
| `X` | 障碍块 | `?` | 秘密通道 |
| `S` / `c` / `$` / `h` / `B` / `s` / `p` | 起始 / 战斗 / 特殊 / 隐藏 / Boss / 安全 / 原型 房的地面 | | |

**两个坐标空间（最容易踩的坑）**：`RoomPlan.Cell` 是**布局坐标**（可以是负数），
`DungeonMap` 是**画布坐标**（加过 `OriginX/OriginZ` 偏移）。**永远不要拿布局坐标直接当下标**，
一律走 `map.ToMapX/ToMapZ/RoomCenter/DoorCell`。这一条踩过：早期体检把布局坐标当画布下标，
导致「起始房跑到画布外」「房间被障碍割裂」「Boss 不可达」等一批假报错。

**隐藏房的两条不变量（必须同时成立，方向相反）**：

1. **隔离**：不挖通道时，从起始房泛洪**到不了**隐藏房（否则它就不是隐藏房）；
2. **可达**：算上秘密通道时，泛洪**到得了**隐藏房（否则它是死房间）。

这两条分别用**两次泛洪**判定（`includeSecretPassages` 为 false / true）。
**曾经的错误**：只用含通道的那次泛洪判隔离 —— 那样「必然可达」，这条检查等于没做，
100 个种子里有 37~58 张图被误报。**判隔离必须用不含通道的泛洪**。

**实时调参面板（需求原话「数值拖拉拽，实时拖拽查看地图生成结果」）**：

| 物 | 职责 | 位置 |
|---|---|---|
| `DungeonMap2DView` | `Node2D` 逐格 `DrawRect`，格子像素**按父容器尺寸自动铺满**（`AutoFit`，见 §7.5.2；滑条一动即接管）；地面色取自 `DungeonRoomStyleSet.Get(category).FloorColor`（换配色只改 `.tres`）；画图例、画「起始→Boss 最短路」高亮 | `scripts/host/debug/DungeonMap2DView.cs` |
| `DungeonMap2DPanel` | 20 根**可左右拖动的 `HSlider`**（地图形状 14 根 + 物件 6 根），每行「名字 + 滑块 + 当前值标签」；拖 30 ms 节流，松手立刻算 | `scripts/host/debug/DungeonMap2DPanel.cs` |
| `DungeonMap2DDebugScene` | 场景根：把 View 与 Panel 接起来；自检报告 `sliders=` / `spinBoxes=` 计数 | `scripts/host/debug/DungeonMap2DDebugScene.cs` |
| 场景 | `res://scenes/debug/DungeonMap2D.tscn`（左侧地图 / 右侧面板） | `scenes/debug/` |

**交互控件为什么是滑块而不是 SpinBox（2026-11-09 改）**：用户原话「数值改为左右拖动的滑块」。
`SpinBox` 只能点小箭头或键盘输入，调参时眼睛在图上、手要去找一个小箭头，频繁打断看图。
改用 `HSlider` + 旁边一个**定宽数值标签**（固定宽度，拖动时数字位数变化不会让整列跳动）。
节流同时从 90 ms 收到 **30 ms**：90 ms 是给「点箭头一次跳一格」定的，换成连续拖动后明显发黏；
实测重算一次平均 0.57 ms、稳态最差 8.92 ms，仍在一帧 16.6 ms 内，所以敢放宽到几乎每帧都能算。
自检里加 `sliders=` / `spinBoxes=` 两个计数并断言 `spinBoxes==0`——无头环境没有眼睛看面板，
「我写了 `AddSlider` 所以它一定是滑块」不算证据，数场景树里真实存在的节点类型才算。

**性能事实（本机实测，`dotnet run --project tools/dungeon_check -c Release -- --bench --seeds 500`）**：
重算一次 = 规划 + 栅格化 + 体检，**平均 0.51 ms，稳态最差 3.25 ms**，远低于一帧 16.6 ms
——所以「拖滑条实时重画」在性能上成立，不需要改成松手才算。

**验收证据（`tools/dungeon_check --map --seeds N`）**：

| 样本 | 房间图生成 | 2D 连通性不合格 |
|---|---|---|
| 1000 | 1000 / 1000 | 0 / 1000 |
| 10000 | 9997 / 10000 | **0 / 9997** |

#### 14.8.1 房间必须被墙包住：共享边是「一道墙 + 一个门洞」，不是一条通道（2026-11-12 修复）

> **⚠️ 本节方案已在同日被 [§14.8.1b](#1481b-房间独立封闭--贴紧概率融合2026-11-12-重构取代-1481-的共享一道墙) 取代。**
> 用户看过成品后改口：「没必要共用一道墙了……每个房间都是独立固定的房间，有墙壁围起来」，
> 并新增贴紧融合。本节保留为**历史记录**：它正确诊断了「根因不是没画墙，是墙被通道替换」，
> 也解释了为什么当时会误判出一千个洞；但它的**修复方案（共享一道墙）已不再采用**。

**现象（用户原话）**：「每个房间不是全封闭的，灰色的墙理论上应该包住整个房间」。
在 `DungeonMap2D.tscn` 里，两个房间贴边的地方整条都是浅灰色，看起来像墙但不是墙。

**根因**：`DungeonMapBuilder` 第 2 步对每条链路执行 `FillLine(..., DungeonCellKind.Corridor)`，
而 `TryLinkSegment` 取的那条线（`direction == East ? ax1 : ax0`）正是**房间 A 右边界那一列 =
本该是两房共享墙的那一列**。于是整条共享边被刷成 `Corridor` 色 `(0.62,0.63,0.66)` ——
和 `Wall` 色 `(0.13,0.14,0.17)` 相比它更亮，用户读作「浅灰的墙」。
**这条共享边从头到尾没有任何一格是墙**，8 格是通道 `,`、1 格是门 `+`。

**这不是「没画墙」，而是「墙被通道替换了」**。而语义上 `Corridor` 的注释写的是
「门外的缓冲格，两房共存这一行」—— 设计意图一直都是共享一道墙，实现从来没做到过。

**修复口径（用户裁定）**：规划阶段**允许房间贴边**；贴边处**共用一道墙即可**；
**没有贴边的地方必须有灰色墙格**。落到代码：

| 步骤 | 改前 | 改后 |
|---|---|---|
| 2 链路 | 整条共享边刷成 `Corridor` | **什么都不做** —— 画布初始的 `Wall` 保留，两房共享这道墙 |
| 3 门 | 门格写 `Door` | 不变（门就是墙上的那个开口，`Door` 本身可走） |
| 4.5 补门洞 | 不存在 | 仅当门**没有**落在墙线所属线段上时，才把墙线离两门中点最近的**一格**写成 `Door`（`onlyIfWall: true`） |

`SealLinkGaps` 保留 `TryLinkSegment` 的唯一用途：判断「这条共享墙的线段上有没有开口」。
**正常布局（两房贴边相邻）补出来是 0 格** —— 门天然落在共享墙上，房间被墙严严实实包住；
它只是不让「门偏半格」这种边缘情况把两个房间断开。

**实测证据（7 个种子，种子 0 起连续可用）**：

| 指标 | 改前 | 改后 |
|---|---|---|
| 非秘密链路共享边上的**非墙格** | 95/95 条链路**整条**非墙（样例行 `[,,,,+,,,,]`） | 95/95 条链路 **0 格**非墙 |
| 地图里 `Corridor` 格数 | 每种子数百格 | **0 格**（7/7 种子） |
| `DungeonMapCheck.Inspect` 问题数 | 0 | **0**（7/7 种子，连通性没被墙打断） |
| 门格数 | — | 22~38（每个门洞仍可走，房与房照样连得通） |

> **测量口径要小心（这一轮踩过）**：统计「房间边界外一圈有多少格不是墙」时，
> 贴边相邻的那一段外围**是邻居房间自己的地板**（例如 R0 宽 12、R1 宽 10，
> R1 覆盖的格 `roomSalt == 0`），它符合「贴边共用一道墙」的规则、不算洞。
> 我第一次按「外一圈必须全是 Wall」量出 1000 个「洞」，**全是误报**。
> 正确的判据只有一条：**两房共享的那条线上是不是墙**。

**`SymbolFor` 的坑**：`ToArt()` 输出的是**房型符号**（`c` 战斗、`$` 特殊、`h` 隐藏、`B` Boss…），
不是 `DungeonCellKinds.ToChar` 的 `.` `,` `#`。打印字符画时看到 `c` 别以为是走廊 ——
要看原始格类型必须读 `map.Kind[]`。
#### 14.8.1b 房间独立封闭 + 贴紧概率融合（2026-11-12 重构，**取代 14.8.1 的「共享一道墙」**）

用户看过 14.8.1 的成品后重新裁定：**不要共享墙**，改为元气骑士式「每个房间都是独立固定的房间，
四周被墙围起来」，并新增融合机制。原话：

> 没必要共用一道墙了，类似元气骑士的地牢，每个房间都是独立固定的房间，有墙壁围起来。
> 同时加入隐藏机制，两个房间可以有概率贴的很近，此时就融合成一个巨大房间。
> 那也就没必要必须留 3 格空隙了，改为 0~N 的随机空隙。如果紧贴，就融合房间，可以多个房间融合。

于是**间隙下限从「必须是 3」放宽到「可以是 0」**，但 0 有严格语义：**0 不是「贴在一起」，而是「合并」。**

##### 墙环口径：含四角

`InRoomZocOf` 把「本体外的第一圈」算作墙环，**四个角格也算**：

```csharp
bool body = dx <= 0 && dz <= 0;                                      // 本体（半开）
bool zoc  = !body && dx < OpenClearanceMin && dz < OpenClearanceMin; // 0<dx<2 && 0<dz<2
```

判据来自 `DungeonGridMath.Bounds`，它返回**半开区间** `X1 = Cell.X + Width`（与 `Overlaps` 同口径）。
**由它算宽度必须 `w = x1 - x0`，不能 `+1`** —— 这一处曾经让整个融合功能静默失效一整轮（见下）。

画布初始**全部是 `Wall`**，只有房间本体被刷成地板，所以「墙环」不需要单独画，它天然就是
画布留下的那圈墙。代价是**画布必须给每个房间留够 `WallRingCells = 1` 格**，
`margin = max(mapConfig.Margin, WallRingCells)` —— 调用方传 0 时墙角会被裁到画布外，这是硬下限不是可配项。

##### 间隙 → 门距的换算

间隙 `N` 的实际构成是：

```
A 地板 → ①A 的墙环 → ②紧邻方的墙环 → B 地板
```

也就是**真实最小间隙是 3**（中间至少 1 格自由走廊），而 `N = 2` 在拓扑上不可能：

| 间隙 N | 实际几何 | 可否铺通道 |
|---|---|---|
| 0 | 两个房间**融合成一个矩形**（见下） | 不需要，同一间房 |
| 1 | 墙环撞墙环，两墙之间 0 格 | ✗ 挖一格就同时凿穿两道墙 |
| 2 | 中间仅剩 0~1 格，且必有一格属于邻房墙环 | ✗ |
| **3** | **中间 1 格**，可作走廊 | ✓ 最小可行值 |
| ≥4 | 中间 ≥2 格 | ✓ |

故 `MinOpenGapCells = 3` 是几何硬门，`MinDoorToDoorCells = 4`（`门距 = 间隙 + 2`），
`HasTooNarrowGap` 在 `TryBuild` 出口处**拒绝**不达标布局，`MinRoomGap` 默认值取 **3**、`MaxRoomGap` 取 **4**。
`OpenTooNarrowGap` 只在生长阶段**推**房间往这个区间靠，它不是门禁；真正的门禁是 `HasTooNarrowGap`。

##### 生长期融合：面积判据

`TryGrowOne` 挪动候选房间使其贴边后，若 `gap == 0` 走融合分支：

```
TryFuseGeometry(origin, candidate, out fused)
  (x0,z0,x1,z1) = Union(origin.Bounds, candidate.Bounds)
  w = x1 - x0;  d = z1 - z0;                        // ← 半开口径，不 +1
  surface(w*d) == area(origin) + area(candidate)    // 无洞才允许融合
```

面积判据是融合的**唯一合法性条件**：两个矩形只有彼此贴住、拼起来仍是矩形（无空洞）时面积才守恒。
一旦有洞，`w*d > 面积和`，融合被拒、候选房间照旧按普通房间放进 `Draft`。

融合成功后 `Draft.AddFused` **原位替换**（`IndexOfRoom` + `WithSlot`），
所以 **`Draft.Count` 不增长** —— 融合是「两间变一间」，不是「多长一间」。

##### 一轮静默失效（值得记住）

面积判据一开始写成 `w = x1 - x0 + 1`，因为 `Bounds` 看着像闭区间。结果是
`w*d > 面积和` **恒成立**，融合永远不会发生 —— 而**没有任何报错**，
表现只是 `fused = 0`、房间数比预期多 1。实测那一轮：`area=40 sum=32`。
改成 `w = x1 - x0` 后立刻出现 `8x4`、`4x8` 的大房间。
**同一条「半开 vs 闭」口径错误，在本模块已经踩了两次**（`Overlaps`、`Union`），
凡是从 `Bounds`/`Union` 取边界的代码，都要在这里停下来确认一次。

##### 验收（150 种子 × 24×24，间隙 3~4）

| 指标 | 值 | 判据 |
|---|---|---|
| 房间总数 | 1213 | — |
| **融合出的巨房间** | **70** | 必须 > 0 |
| 走廊格数 | 4331 | 必须 > 0（连通） |
| req3 墙洞 | **0** | 必须 0 |
| req1 过窄通道 | **0** | 必须 0 |
| req2 秘密通道错位 | **0** | 必须 0 |
| `DungeonMapCheck` 问题 | **0** | 必须 0 |
| 失败种子 | **0** | 必须 0 |

**关键结论：融合房间存在时，三项几何要求（墙全包、通道不窄、秘密通道对齐）全部保持 0 洞**
—— 融合没有因为「两个房间变成一个」而放松任何一项检查。

##### 顺带修的两个真缺陷

1. **走廊只挖了墙环格**：`CarveWalk` 里曾有一句 `if (!InRoomZoc(...)) return;`，
   导致走廊中段（离任何房间都 ≥ 2 格）**从不被挖开**，全部保持 `Wall`。
   症状是走廊格从 4404 掉到 46、`AllRoomsReachable` 判几乎所有布局「房间不连通」。
   正确口径：**只拦截（a）房间本体和（b）第三个房间的墙环**，其余最短路径上的格子必须挖开
   （落在两个房间自己门外墙环上的写 `Door`，否则写 `Corridor`）。
2. **`CarveWalk` 丢掉了 owner 感知**：不区分「这格属于谁的门」就会在走廊旁再开一个洞。
   现在按 `ownerA`/`ownerB` 判定，`exitA`/`exitB` 若落在某个第三方的墙环上则不再挖穿。

**验收**：`dotnet test` **560/560**；build **0 错**；守卫 `new=50 existing=0 errors=0`（50 条为他人会话既有 GS005）。

#### 14.8.2 「工具全绿」≠「游戏能开」：一次真实回归（2026-11-05 修复）

**现象**：2D 层全部通过（10000 种子 0 失败）之后，`scenes/main/DungeonDebug.tscn` 一加载就报

```text
ERROR: 地牢调试场景初始化失败：System.InvalidOperationException:
地牢生成失败：连续 8 次尝试都没能生成一张合法的图
（最近一次原因：隐藏房找不到「不与任何房间贴边」的位置）
```

**根因**：`DungeonOptions` 的默认值是 `GridWidth/Height = 8, RoomSide = 1`，而
`tools/dungeon_check` 用的是另一套 `9×24 / side=3`。「隐藏房必须四面留 1 格隔离带」
（`DungeonValidation.CheckHiddenRooms`）在 8×8/side=1 下**根本不成立**：
房间只有 1 格，塞进 7 间房后，剩不下任何「四面都有墙」的空位。工具测的配置从不会有这个问题，
于是它一路绿。

**修复**（两处，缺一不可）：

1. 把 `DungeonOptions` 的默认值放大到 `11×11 / side=2`——让默认配置能真的容下一间隐藏房。
2. `tools/check_all.ps1` 新增 **step 4b**：`dungeon_check --options`，用**3D 实机那套默认值**再跑一遍同样的属性测试。
   从此「check_all 全绿」才真的等于「游戏能开」。

**顺带修正的算法缺陷**：`BranchDungeonPlanner.TryPlaceHidden` 原先用配置里的 `RoomSide` 算候选位间距，
但起始房/Boss 房比普通房大，用 `RoomSide` 会让候选位落进宿主房里。改为按
`max(宿主房实际边长, RoomSide) + ring` 计算，两头都不会错。

> **通用判据**：任何「用配置 A 测、用配置 B 上线」的场景，都必须有一道校验跑 B。
> 这不是纪律问题，是**测试的覆盖面和产品实际走的路不是同一条**——这类 bug 靠人看代码是看不出来的。

### 14.9 物件随机生成（2026-11-06 落地）：建筑 / 奖励 / 可破坏 / 不可破坏

> **需求原话**：「开始往其中加入建筑，奖励，不/可破坏物体的随机生成」。
> 这一层接在 2D 栅格之后、3D 实体之前：**先决定「什么摆在哪个格」，再由表现层决定「长什么样」**。

**四类物件 = 四种放置规则**（`scripts/spawn/rooms/DungeonProp.cs`）：

| 类型 | 占地 | 挡路 | 放置规则要点 |
|---|---|---|---|
| `Building` | 多格（2×2 起） | 是 | **最先摆**（大件优先，否则会被小物件饿死）；房间边长 < `BuildingMinRoomSide` 直接不摆 |
| `Solid`（不可破坏） | 1 格 | 是 | 摆完建筑后摆，参与连通性检查 |
| `Breakable`（可破坏） | 1 格 | **是** | 关键判断：**没有子弹的玩家打不烂箱子**，所以「可破坏」在连通性上等同于墙 |
| `Reward` | 1 格 | **否** | 踩过去就捡到，最后摆，不参与连通性检查 |

**新增三件落地物**：

| 物 | 职责 | 位置 |
|---|---|---|
| `DungeonProp` | `readonly struct`：`Kind` + 画布坐标矩形 + `RoomSlot` + `Variant`；`IsMultiCell` | `scripts/spawn/rooms/DungeonProp.cs` |
| `DungeonPropConfig` | 每类物件的数量/尺寸/离墙格数，全部 `With()` 派生 + `Validate()` | `scripts/spawn/rooms/DungeonPropConfig.cs` |
| `DungeonPropPlanner` | `Populate(in DungeonMap, seed, cfg)` → **新地图**（`readonly struct` 值语义，原图不动） | `scripts/spawn/rooms/DungeonPropPlanner.cs` |

**两条踩过的坑（都在 2026-11-06 修复）**：

1. **四个阶段曾经各建一张 `blocked` 掩码** —— 结果建筑占的格子在摆奖励时「看不见」，
   奖励可以叠在建筑上，而且连通性检查拿的是**残缺掩码**，摆出来的图和检查结论不一致。
   修法：**一张掩码贯穿全部阶段**。
2. **奖励被当成挡路** —— `tools/dungeon_check` 的校验口径把 `Reward` 也算作不可通行，
   于是一张完全正常的图被判「物件堵死通路」。修法：生成器与校验器**共用同一口径**——
   `Kind != Reward` 才挡路。两处口径不一致时排查成本极高，所以这条写进代码注释。

**离墙格数是「尽量」而不是「必须」**：小房间（3~4 格）两边各留 1 格后就只剩 1 格，什么都放不下。
`TryPickOrigin` 因此**逐格退让** `WallClearance → 0`。可放置性是硬约束，留白是软约束，冲突时后者让路。

**验收证据**（`tools/dungeon_check --props --seeds 500`，13×30 网格 / 房间边长 4）：

| 指标 | 结果 |
|---|---|
| 地图生成 | 500 / 500 |
| 平均每图 | 建筑 5.65 · 奖励 5.80 · 可破坏 11.85 · 不可破坏 7.50 |
| 物件堵死通路 | **0** |
| 物件压门 / 压非地面 | **0 / 0** |

**2D 视图同步升级**（用户反馈「注释没有颜色，看不出来什么颜色对应什么房间」）：
图例从「一行纯文字」改为**每一项先画一块真颜色再写名字**，色块直接取自 `DungeonRoomStyleSet`，
换 `.tres` 配色时图例自动跟着变；四类物件在图上用**形状**区分（建筑整块铺满并描边 / 奖励菱形 /
可破坏圆点 / 不可破坏小方块）——形状比颜色更可靠，色弱和小屏都认得出。

---

### 14.10 训练房（2026-11-10 落地）：一间灰房 + 一个人 + 一个假人

> **需求原话**：「现在做一个3D测试场景，场景中只有一个灰色房间，四面有墙，地板是斑马网格。一个人物，一个测试假人。」

**它解决的痛点**：地牢调试场景要跑整套「布局 → 栅格化 → 物件 → 视图」，一次 12×28 图、四类物件全上。
想安静看一个人物的前后左右、验证移动手感和子弹方向时，满屏都是干扰。
训练房只保留最小一片场地，**没有随机、没有生成、每次打开都是同一张图**。

**边界（本节最重要的一段）**：`TrainingRoomScene` 只做「摆场地 + 摆两个东西」，
**不碰** ECS 内核、不碰地牢生成、**0 行玩法逻辑**。
人物整块交给 `CharacterSession`（它自己管意图/技能/相机/HUD），所以调移速/伤害/血量仍然是改表，不是改这里。

| 组成 | 实现 | 为什么这么选 |
|---|---|---|
| 灰色房间 | `RoomCells × RoomCells`（默认 8×8）× `CellMeters`（默认 1m） | 房间大小是 Inspector 参数，不是常量 |
| 斑马网格地板 | **逐格** `MeshInstance3D` + `BoxMesh`，深/浅灰按 `(x+z)&1` 交替 | 逐格而非贴图：格数一变只改循环次数，格线天然对齐；用盒子而非 `PlaneMesh`：Plane 单面，侧看会消失 |
| 四面墙 | 4 面 `BoxMesh`，长度取「房间全长 + 墙厚」封住四角 | 墙高 `WallHeightMeters`（默认 2.4m）独立于格边长——按格比例算出来的墙会矮得像围栏 |
| 人物 | `CharacterSession` + `test_hero` 全套（WASD / 左键射击 / HUD） | 复用组合根，不另写一个人 |
| 测试假人 | 纯表现节点：`Node3D` + 胶囊（身体）+ 球（头），**不进 ECS** | 见下 |

**假人已经是真 ECS 实体（2026-11-11 起）**：早期为了让「先只看模型」最快落地，假人是纯表现节点，
子弹会穿过去（当时写明的欠账）。现在它走**和玩家同一条出生路径**：先在内容集里登记一行
「测试假人」变体（`test_dummy` / 外观包 `dummy_gray`，复用 `test_hero` 的数值包 / 技能包 / 受击盒），
再往**玩家所在的那个世界**的装配队列投递 `ActorSpawnRequest`（阵营覆盖 `TeamId.Enemy`）。
宿主**从不** `World.Create`（J5），也不拼第二条管线 —— 差异只在数据行。

**素材**：两个角色全部用几何体 + 纯色材质，**不引用 `素材/` 下任何 `.glb`**（玩家蓝、假人灰）。
与 §17.10.1「全部先跑白模」的决定一致：训练房不该依赖外部素材路径。

**自检（无头可验）**：`TrainingRoomScene.EmitSelfCheck()` 在出生落地后数**真实存在的对象**——
「没报错」不等于「东西真的在」，所以数的是地板格数 / 墙数 / 玩家视图号 / 假人视图号 / 角色数 / HUD 提交数。实测输出：

```text
[训练房 自检] room=8x8 cells cell=1.0m floors=64/64 walls=4/4 hero=True view=62 dummy=True dummyView=63 actors=2/2 hud=True/5
```

### 14.10.1 走查（无头/无人值守验证「人真的会动、枪真的打得中」）

自检只证明「东西在」，证明不了「东西能动」。所以训练房另有一条**按秒回放的时间轴走查**：
`--walk`（或 `user://training_room_walk` 请求文件）触发，`TrainingRoomDrive` 把「走 → 停 → 开火 → 横移」
写成关键帧，经 `PlayerInputIntentSource.ForceInput` **伪造一次键鼠采样** —— 下游（意图系统 → 移动/瞄准/射击 →
视图桥 → HUD）完全走真实路径，它证明的东西和「人真的按了一下 W」是同一件事。

```text
[训练房 走查] PASS walked=True moved=8.01m ... shots=14 hitsNearDummy=1 dummyInPlace=True dummyDrift=0.00m skippedKeys=0
```

结论**三态**：`PASS` / `FAIL` / `INCONCLUSIVE`。第三态不是宽容，是诚实 ——
无头默认不渲染、一帧能到 0.15 s，按秒写的时间轴会被整段跨过；这时输入本身不完整，
判 `FAIL` 等于把「测试环境不够细」记成「功能坏了」。带窗口跑时用 `--render-loop` 把帧率钉到 60。

### 14.10.2 走查揪出的八个「静默失效」（都不是报错，只是表现不对）

这一轮几乎所有时间花在这里，逐条记下来，因为它们全是**没有异常、没有日志、看起来完全正常**的失效：

| # | 现象 | 根因 | 修法 |
|---|---|---|---|
| ① | 人物隐形，屏幕上只剩 HUD | `ActorAssemblySystem` 只注册了 `ViewAppearance` 没注册 `View`；`Query.ForEach<T0>(in ISpanAction<T0>)` 在缺列时 `ColumnOf == -1` 直接索引越界 → 视图桥每帧抛异常，租节点 / 套外观整段没跑 | 补齐 `View` 注册 + 缺列跳过；`ActorViewDirector` 用带外观列的查询 |
| ② | 按什么键都不动，但鼠标左键能开枪 | `CursorAimInputSource.Poll` 只透传按键掩码，**把内层源的移动输入丢了** | 7 参构造，`MoveX/MoveY` 原样透传 |
| ③ | 意图对、速度对，人始终停在出生点 | `MoveAimSystem` 只写 `Velocity`，**没有任何系统把它积分成位置**（`MovementSystem` 从未被加进管线） | `MovementSystem` 声明 `[Module("move_standard")]`，与 `MoveAimSystem` 绑在同一模块注册 |
| ④ | 「玩家」是假的：位置永不变化、HUD 显示别人的血 | `ResolvePlayer` 取「装配系统本帧交付的**最后一个**实体」，而训练房同帧还生成了假人 | 按阵营（`Team.Value == Player`）反查，找不到就下一帧再看 |
| ⑤ | 走查永远不出报告 | 结算条件写成 `_walkEndFrames != 0`，而它的初值就是 `-1` → 条件恒真、`return` 永不执行 | 改成判「结算倒计时是否已排上」（`> 0`） |
| ⑥ | 走查报告说没走动，但人其实动了 | 判定按「离房间中心多远」算，假人站位一改（改到玩家正前方）就恒为失败 | 判定改成「离**出生点**多远」 |
| ⑦ | 日志每帧刷 `Invalid polygon data, triangulation failed.`，血条/冷却扇形整块不画 | HUD 用**扇形顶点**（扇心 + 弧点）调 `DrawPolygon`，它内部耳切三角化；弧点近似共线时三角化失败 → 整块**静默丢弃** | 扇形本来就是 `count-2` 个三角形，索引直接算：改走 `RenderingServer.CanvasItemAddTriangleArray` 提交显式索引，**不经过三角化** |
| ⑧ | `[Hero] 变体 test_hero 没有声明输入模块（input_cursor）` —— 但它明明声明了 | 判据看 `AddModule` 的返回值；系统在前面那句 `pipeline.Add` 里**已经进管线**，`AddModule` 对已注册系统只补模块标签、返回 0 → 判定恒假 | 判据改为 `pipeline.HasModule(moduleId)`（问「装上没有」，而不是「这次新装了几个」） |

**通用教训**：这八条没有一条会抛异常。`build` 绿、守卫绿、日志里全是正常行 —— 唯一的发现方式是
**对「可观测的量」下断言**（视图号 > 0、位移 ≥ 阈值、子弹离目标够近），而不是对「有没有异常」下断言。

**踩到的坑（记下来省下一次）**：`CharacterSession` 构造时会**自己**按变体模块拼装
移动/瞄准/射击系统，并在末尾调 `pipeline.Build()`。宿主**不能再 `pipeline.Add`**——
重复注册会让同一实体被移动两次，且 `Build()` 之后再 `Add` 直接抛异常。

### 14.10.3 退出期 RID 泄漏：`PackedScene.Pack` 是复制，不是收养

场景跑完退出时稳定报：

```text
ERROR: 1 RID allocations of type 'N17RendererSceneCull8InstanceE' were leaked at exit.
WARNING: 1 ObjectDB instance was leaked at exit (run with `--verbose` for details).
```

**定位方法**：加 `--verbose`，它会补出真正有用的两行 ——

```text
Leaked instance: MeshInstance3D:37597742724 - Node path:          ← 路径为空 = 从没进过场景树
Orphan StringName: ViewShell                                       ← 名字暴露了它从哪来
```

`Node path` 为空是决定性线索：泄漏的节点**从未被 `AddChild`**，所以它既不会被场景树连带销毁，
也不在视图池的槽位里（那些是会 AddChild 的）。`ViewShell` 指向 `BuildViewShellPrefab`。

**根因**：

```csharp
MeshInstance3D shell = new MeshInstance3D { Name = "ViewShell" };
PackedScene scene = new PackedScene();
scene.Pack(shell);          // ← 把 shell 的节点树"复制"进 PackedScene
                             //   打包完后 shell 仍然活着、没有父节点、也没有人再引用它
return scene;                //   真正的池节点是之后 scene.Instantiate() 出来的副本
```

**`PackedScene.Pack` 不是「收养这个节点」，而是「把这个节点树序列化一份」**。
打包之后模板节点必须自己 `Free()`。不 Free 就每建一次会话漏一个 `MeshInstance3D`（连带它的 Mesh RID）。

```csharp
Error packed = scene.Pack(shell);
shell.Free();               // ← 模板用完即弃；池节点由 Instantiate 产生，与它无关
```

**同一个 bug 的第二处**：`DungeonDebugScene.BuildFallbackPrefab` 的冒烟子弹预制体也是一模一样的写法，
而且因为模板上挂着 `BoxMesh` + `StandardMaterial3D`，漏的是**三个**对象（RID 报 `...DummyMesh` /
`...DummyMaterial`，`Leaked instance dependency: Bug - did not call instance_notify_deleted when freeing`）。

**修完实测**：两个场景 `--verbose` 下 `leaked` / `Orphan` 行数 **0**。

**一条方法论**：泄漏要靠 `--verbose` 的 `Node path` 与 `Orphan StringName` 定位。
本轮排查中我曾顺手加了「会话 Dispose 时释放视图池」和「视图池 `QueueFree`→`Free`」两处，
但边界实验（分别撤销后再跑）证明它们**对本泄漏贡献为零** —— 它们已保留，但注释如实写成
「运行期换图 / 重建会话时才需要」，不冒充修复。**「改了之后报错消失」不等于「改的那处就是原因」**，
必须做撤销对照。
**扩展点**：① 房间大小/格数/墙高/配色全部是 `[Export]`，Inspector 改；② 再加假人 → 多投递几条
`ActorSpawnRequest`（改一处调用，不碰系统）；③ 走查步序 → 改 `WalkTimeline` 关键帧。

### 14.10.4 T9 走查回归：装配清单的模块词与运行期模块 id 不是同一套（2026-11-30 根治）

**现象**：`--walk` 在 `TrainingRoom` 与 `GreyboxArena` 上都恒报
`FAIL walked=False moved=0.00m ... shots=18` —— 人物能开火、能出生、HUD 有数，就是一步不走。
v17 的八条静默失效（§14.10.2）都已修好，所以这不是旧病复发，而是**新一轮的同一类病**。

**定位（三段探针，不猜）**：在 `EmitWalkReport` 里把「意图 → `MoveIntent` → `Velocity` → `Transform3`」四段
各自打印出来，一次跑就分出哪一段是 0：

```text
drive=(1.000,0.000) world=(1.000,0.000,0.000) ai=(65536.000,0.000)
moveIntentVel=(1.000,0.000,0.000) moveMag=1.000 vel=(0.000,0.000,0.000) hasAim=true moveSpeed=5.200
pipeline=[input_cursor[ActorIntentSystem] input_keyboard[ActorIntentSystem] input_gamepad[ActorIntentSystem] dash_impulse[Dash] ]
```

意图写进去了、`DriveMove` 把屏幕基旋成世界向量了、`MoveIntent` 也有值，**但 `Velocity` 是 0**；
更关键的证据在同一行的 `pipeline=`：**管线里只有输入采集和冲刺，根本没有 `move_standard` / `aim_cursor` / `fire_primary`**。
人物能开火是因为技能施放（`SkillCastSystem`）挂在 rail 上、不走模块；子弹生成了但 `ProjectileMotion` 缺席，
所以 `hitsNearDummy=0` —— 一个根因，两个症状。

**根因**：`Assemblies.Modules` 列写的是**能力位词**
（`Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`），而 `CharacterSession.Install` 用
**运行期模块 id** 比对（`CharacterModules.Move = "move_standard"` 等）。两边词表不同 →
`modules.Contains(...)` 全 false → 三族系统一个都没挂上，而且**全程不报错**。
这个错配不是本次引入的：`CharacterContentSet` 的注释一度把「两者不做字的映射」写成了裁定，
`CharacterXlsxParityTests` 也把「词汇表根本不同」登记成已知缺口 —— 文档如实地记下了一个不能工作的状态。

**修法（三件事，都不改玩法逻辑）**：

1. **数据改词**：`tools/data_pipeline/gen_characters_xlsx.py` 的 hero 装配行改成运行期模块 id
   `move_standard,aim_cursor,fire_primary,input_cursor,camera_ortho_topdown,hud_character`
   （与内置副本 `BuildBuiltinV1` 的 `heroModules` 逐字一致），重新生成 `characters.xlsx` 与 `data/generated/*.json`。
   列定义本来就是「逗号分隔的 CharacterModuleSet 成员」，错的从来是值，不是列。
2. **让错配在装配期喊出来**：`camera_ortho_topdown` / `hud_character` 这两类表现层模块按管线约定以**空模块**登记
   （`AddModule(id, Array.Empty<SystemBase>())`，管线文档本来就是这么设计的），随后遍历 `modules.Ids`，
   任何「清单里有、管线里没有」的模块立刻 `GD.PushError`。下一次再有人写错词，启动日志第一屏就能看见，
   而不是等到走查发现人物不走。
3. **灰盒的靶不是固定靶**：`WalkRequiresDummyChecks` 默认 `true`（训练房固定假人：必须原地不动 + 子弹打到附近）；
   `GreyboxArenaScene` 覆写为 `false` —— 它的「靶」是 4 只会跑的怪物，AI 接管后本来就该移动、也该躲子弹，
   对它们判「不动 / 挨打」等于把正确行为记成失败。`dummyInPlace` / `dummyDrift` / `hitsNearDummy` 仍然打印成观测值。

**顺手修掉的两个副作用**：

- 走查报告曾每 ~1.5 s 重复输出一份（`_walkEndFrames` 结算后置 -1，`SampleWalk` 下一帧又满足收口条件）；
  加 `_walkReported` 一次性门闩。
- 诊断字段（`drive` / `ai` / `moveIntentVel` / `vel` / `pipeline` / `moveSpeed` / `accelTime`）保留在报告行里，
  下次再出「不动」只需跑一次走查，不必再补探针。

**验证**（同一台 Windows + Godot 4.7.2 headless，`--walk --render-loop --quit-on-walk`）：

```text
[训练房 走查] PASS walked=True moved=13.25m shots=24 hitsNearDummy=1 dummyInPlace=True
  pipeline=[... move_standard[MoveAim,Movement] aim_cursor[AimAtCursor] fire_primary[IncomingDamage,HitDetection,DamageResolution,ImpactEvent,ProjectileMotion] ...]
[训练房 走查] PASS walked=True moved=12.61m shots=22 dummyInPlace=False dummyDrift=8.48m   （GreyboxArena：怪物在跑，符合预期）
```

### 14.11 3D 铺砖层（2026-11-10 落地）：2D 网格 → 批量实例，表驱动换风格

**现状**。§14.8 的 `DungeonMap` 是逐格字符网格，但 3D 侧（`DungeonRoomView`）**按整间房画盒子几何**，
从不读这张网格——于是"按格铺模型"这件事在 3D 侧从未存在，换风格要改 C#，策划无法自己动手。
本节补上这条缺失的边，把 2D 网格按格翻译成 3D 模型阵列。

| 层 | 落地物 | 位置 |
|---|---|---|
| 表 | `TileCatalog` / `TileRule` / `TileModelEntry`；`TileCatalogParser`（JSON → 对象，**永不抛异常**，失败降级为空表+告警） | `scripts/spawn/rooms/TileCatalog*.cs` |
| 决策 | **T251 已删除**：`TileLayoutBuilder` 生产 0 引用；当前 3D 铺砖由 `MapTileSpawnSystem` 直接按 `TileCatalog` 落格 | — |
| 表现 | `TileSceneRenderer`：按 `(格子类型, 模型路径)` 分桶，每桶一个 `MultiMeshInstance3D`；`PollHotReload` 监听表文件 mtime 自动重建 | `scripts/host/TileSceneRenderer.cs` |
| 装载 | `TileCatalogLoader`（唯一碰 `FileAccess` 的地方，核心层只收文本） | `scripts/host/TileCatalogLoader.cs` |
| 数据 | `config/tile_catalog.json`（7 条默认规则，全白盒） | `config/` |
| 测试 | `TileLayoutTests` 随 T251 删除；`TileCatalog`/`Parser` 仍由铺砖管线用例覆盖 | — |

**三条设计决定**（都来自用户明确要求）：

1. **归一化的是人物，不是场景**。用户原话：「我人物模型大小不一，需要归一的是人物模型大小，而非场景。」
   于是表里带两个基数：`metersPerCell` 与 `humanHeightMeters`；人物模型按 `humanHeightMeters / 模型原始高度` 缩放，
   地砖天生按 `metersPerCell` 生成。派生指标 `cellPerHuman = metersPerCell / humanHeightMeters` 是判断视觉和谐的
   **唯一无量纲口径**；参考区间已按用户 2026-12-08 的裁定下调为 `1.0 ~ 3.5`（超区间告警但不阻断），
   当前真表取 `1.0`（一格≈一个人高）。
2. **全部批量渲染**。用户原话：「所有的都要批量渲染！」按桶建 `MultiMesh`，1000 格用 3 个模型 = 3 个 draw call。
   刻意不用 `GridMap`：它是一格一个 cell，编辑方便但不是批量路径。代价是不能在编辑器里点选单格，
   以"改表 + 重跑"换取样式迭代速度，符合用户的工作方式。
3. **样式在局外改，支持热重载**。表文件 mtime 变化 → 下一帧重建 MultiMesh。重建只碰表现层，
   不重建 `DungeonMap`、不动任何 ECS 组件，因此不会打断正在跑的角色与战斗。

**尺度问题的量化**（本次新发现）。现状 `CellSizeMeters=12`、`ActorBodyHeight=1.1`
⇒ `cellPerHuman ≈ 10.9`，即**一格有十个人高**——玩家在俯视角下完全看不出"地砖"，
这就是"视觉不和谐"的根因，不是审美问题而是基数选错了对象。
另发现 `DungeonMap2DPanel.cs` 的注释声称「一格 2 米，与 DungeonOptions 默认值一致」，
而真实默认值是 12，**两者从未对齐且无人发现**——正说明这个基数此前散落多处、没有唯一真源。
本轮**不改任何既有默认值**（避免干扰并行会话），而是把两个基数收进 `tile_catalog.json` 作唯一配置源。

**2026-12-08 定稿（T261）**：用户看过 3D 场景后裁定「场景太大了，每个 2D 方格代表的 3D 面积大过头了，
设置一个倍率。初始 0.3」。落地为 `metersPerCell` 6.0 → **1.8**（= 6.0 × 0.3），
`DungeonOptions.TileSizeMetersDefault` 同步 `1.8f`（2D 模拟场景与 3D 主场景继续共用同一尺度），
`TileScaleBands.MinReasonable` 2.0 → 1.0（原参考区间不再覆盖用户明确选定的一格一人高）。
此后这一格边长是 **2D 数据 → 3D 世界唯一的换算基数**；移速/视距等以米为绝对值的数据，
在格子变小后「每秒跨过的格数」会同比变多，手感另在 `characters.xlsx` / `config/horde.json` 中调整，不在本层硬编码。

**约束**。

| 约束 | 内容 |
|---|---|
| 碰撞真源 | 永远是 `DungeonMap.Kind[].IsSolid()`；3D 模型只是表现。**不许**让模型参与碰撞判定 |
| 分层 | 决策层零 `using Godot`（硬守卫：一旦有，测试工程立刻编译失败） |
| 单向 | `TileSceneRenderer` 只读数据建节点，不持有世界、不写组件（ECS.md §7.1） |
| 数值 | 模型路径与尺寸字面量不许进 C#（GS005）；几何比例常量必须带 `// arch-ok` |

**已知坑**：`TileCatalog.Find` 返回的是**命中的子集**，子集下标 ≠ 表内下标。
落点若记子集下标再回查 `catalog.Rules[]`，会取到别条规则的模型（表现为"墙长成地的样子"）且**不报任何错**。
因此查表一律走 `FindIndices`（返回表内真实下标）。本坑在开发中真实踩到并被单测钉住。

**下一步**：① 把 `cellPerHuman` 调进 2.0~3.5 并同步 2D 面板（需与其它会话协调默认值）；
② 素材到位后把表里的 `path` 从空串改成真 `.glb`（0 行 C# 改动）；
③ 与既有 `DungeonRoomView` 二选一或合并（当前并存）。

### 14.12 灰盒试验场（2026-11-30 落地）：训练房只换场地

**现状**。§14.10 的训练房是一间 8×8 灰房 + 一个人 + 一个假人，够验证「人会不会走、枪打不打中」，
但它固定俯视、场地是一块平面，看不出人物与高度差 / 掩体 / 光照的关系。

**做法**：不新造第二个场景装置，而是把「场地」从 `TrainingRoomScene` 里抽成可覆写的一步。

| 层 | 落地物 | 位置 |
|---|---|---|
| 基类 | `BuildGround()` / `EmitSelfCheck()` 改 `protected virtual`；新增 4 个 protected 只读访问器 | `scripts/host/debug/TrainingRoomScene.cs` |
| 场地 | `GreyboxArenaScene : TrainingRoomScene`，只重写 `BuildGround()` + `EmitSelfCheck()` + 机位 | `scripts/host/debug/GreyboxArenaScene.cs` |
| 场景 | `scenes/debug/GreyboxArena.tscn`（24×24m，`RoomCells=24`） | `scenes/debug/` |

**场地内容（56 件，全部 `Piece_` 前缀，自检按前缀数真实节点）**：地板 1、2m 网格线 22、
四面墙 4、中央高台 1（6×6×2）、斜坡 1（3m 宽，升 2m / 走 4m）、台阶 6、
立柱 4（r=0.4 h=3）、掩体箱 6（含一组叠放）、低掩体墙 2、人高标尺 9（立杆 + 0.25m 刻度 + 1.8m 橙色标记）。

**为什么人物 / 假人 / HUD 一行没重写**：它们全部由基类 `_Ready` 完成（`CharacterSession` 组合根 +
同一个 `ActorSpawnRequest` 装配路径），灰盒场 0 行玩法逻辑，符合 §14.10 的边界——场景只摆场地，不碰 ECS 内核。

**机位**：基类按整屋边长退到大俯视（24m 会退到 38m 高，人物只有几个像素），灰盒场在
`base._Ready()` 之后覆写为 3/4 侧俯视 `(13,10,18)` 看向 `(0,0.5,0)`。

**自检（无头环境唯一证据）**：

```
[灰盒 自检] pieces=56/56 hero=True view=62 dummy=True dummyView=63 actors=2/2 hud=True
```

`pieces` 数的是 `Ground` 根下真实 `Piece_*` 网格节点，与构建计数比对；角色 / 视图 / HUD 取法与基类一致。
同时写 `user://greybox_arena_selfcheck.txt`。

**已知取舍**：① 地面用 2m 网格线而不是 1m（56 件已够读，再密是噪声，且每件是独立 draw call）；
② 场地灰阶与机位是 `// arch-ok` 标过的表现常量，不进 Excel——它们是「测试场地长什么样」，不是玩法数值。

### 14.12.1 材质 / 光照基准区（同日落地）

灰盒场北侧（`z ≈ -8 ~ -10.4`）加一组可判读的材质基准，用来核对「同一光照下不同金属度 / 粗糙度长什么样」：

| 物 | 内容 | 判据 |
|---|---|---|
| 3×3 材质球 | 列 = 金属度 `{0, 0.5, 1}`，行 = 粗糙度 `{0.1, 0.5, 0.9}`；每球**独立** `StandardMaterial3D`（共用会被后写的覆盖） | 自检 `materialSpheres=9` |
| 底座 | 9 个 `CylinderMesh`（r=0.55 h=0.6），让球心固定在 y=1.1 | 计入 `pieces` |
| 对照板 | 3 块金属度恒 1、只变粗糙度（0.05 / 0.5 / 0.95）的板 | 截图可见高光宽窄变化 |
| 深色背景板 | 8×3×0.2，把球从灰地里衬出来 | — |
| 灯光 | `FillLight`（冷、前景）/ `RimLight`（暖、后景）/ `LabSpot`（聚光，斜照球列）；加上 `Sun` 共 4 盏 | 自检 `lights=4`（判据 ≥3） |

**踩坑（已修）**：Godot `.tscn` 里 `Transform3D` 的 12 个数字是 basis 的**行**，而节点 forward 是 `-Z` **列**。
`LabSpot` 初版按列理解写，结果光柱朝天上打、材质球全靠环境光——`layers` 全对、编译无错、自检 `lights=4` 照样通过，
**只有看截图才发现**。判据：拿同一文件的 `Sun` 反推——太阳的 forward 必须向下，说明 12 数字是行。

**验收证据**：`[灰盒 自检] pieces=78/78 materialSpheres=9 lights=4 hero=True ...`；
近距截图（`tools/probes/scene_shot.gd` 第 5/6 参数指定机位与注视点）可直接分辨三档金属度：

```
Godot --path . --script tools/probes/scene_shot.gd -- res://scenes/debug/GreyboxArena.tscn 1280 720 res://out/greybox_material.png 2.5,3.2,-4.2 0,1.1,-8.6
```

### 14.12.2 多靶位 + 特效挂点（同日落地）

**靶位**。`GreyboxArenaScene` 重写 `SpawnDummy()`（基类改 `protected virtual`）：先调基类保留中心假人，
再向**同一个世界**的装配队列追加 3 个 `ActorSpawnRequest`（阵营 Enemy，与玩家同一条造人路径）：

| 靶 | 位置 | 测什么 |
|---|---|---|
| 中心 | `(0, 0, 5)`（基类原有） | 水平射击、走查瞄准 |
| 高台顶 | `(-6, 2, -6)` | 高度差：子弹俯仰、上台阶后可打 |
| 掩体后 | `(8, 0, 7.8)` | 掩体遮挡关系 |
| 场地东侧 | `(6, 0, 3)` | 开阔地横向目标 |

`ActorSpawnRequest.Position` 的 **y 是落点（脚底）**，所以 `y=2` 正好站在高台顶面。

**特效挂点**。`_Ready` 末尾建 `FxAnchors` 根 + 4 个 `Marker3D`（`Muzzle` / `Impact_Center` /
`Impact_Platform` / `Impact_Cover`），全部加入 `fx_anchor` 组；对外入口：

```csharp
public Node3D? FxAnchor(string name)   // GetNodeOrNull("FxAnchors/" + name)
```

后续 VFX 系统只需按名字取挂点，不必知道场地形状；场景这边不写任何特效代码——本轮**只留靶位与挂点**（用户明确选择）。

**自检**：

```
[灰盒 自检] pieces=78/78 materialSpheres=9 lights=4 hero=True view=59 dummy=True dummyView=63 actors=5/5 fxAnchors=4 hud=True
```

**如实登记的阻塞**：`--walk` 走查在这台机器上 `walked=False moved=0.00m`（`shots` 正常、`dummyInPlace=True`），
**基类 `TrainingRoom.tscn` 同样复现**——不是灰盒场景引入的回归，单独立 **T9** 跟踪。

### 14.12.3 灰盒升级为游戏世界入口（2026-11-30 落地）

**背景**：用户指出「灰盒不应该空落落，应该接轨游戏的世界系统」。查证结果：世界装配的**代码**一直在
（`CharacterSession` 内含 `TopDownCameraRig` 跟随相机与 `AiIntentSource` 怪物 AI），但旧入口
`scenes/main/DungeonDebug.tscn` 已在提交 `25e6b68` 被删，`project.godot` 也没有 `run/main_scene`——
于是「人物 + 怪物 + 跟随相机」没有任何可运行入口。灰盒此前只用了 `CharacterSession` 的最小配置
（`enableCamera: false` + 固定假人），所以看起来是测试台而不是游戏关卡。

**做法**（不恢复旧场景、不搬 1564 行 `DungeonDebugScene`）：

| 改动 | 位置 |
|---|---|
| `protected virtual bool EnableFollowCamera => false`，并把它传给 `CharacterSession(enableCamera: …)` | `TrainingRoomScene` |
| 覆写为 `true`；固定 3/4 机位只在 `!EnableFollowCamera` 时执行 | `GreyboxArenaScene` |
| `SpawnDummy` 重写：按 `goblin_grunt` / `goblin_archer` / `slime_401` / `ogre_brute` 四个变体，
落点为中心空地 / 高台顶 / 掩体后 / 东侧，全部 `teamOverride: Enemy` | `GreyboxArenaScene` |
| 自检新增 `monsters = CountEnemiesForSelfCheck()`、`camera = follow/fixed` | 两个场景类 |

怪物不需要新代码就具备 AI：`CharacterSession` 的 `ActorIntentSystem` 已把 `AiIntentSource` 装在 AI 槽上，
于是怪物与玩家写进**同一组** `ActorIntent`，由同一个 `SkillCastSystem` 消费（§15 的「玩家怪物同源」）。

**自检**：

```
[灰盒 自检] pieces=78/78 materialSpheres=9 lights=4 hero=True view=59 dummy=True dummyView=60 actors=5/5 monsters=4/4 camera=follow fxAnchors=4 hud=True
```

**取舍**：① 怪物是固定 4 只、不是波次刷怪——本轮只要求「世界系统接上」，波次属于玩法，另立任务；
② `dummy` 字段保留为诊断日志但移出 `ok` 判据（已无 `test_dummy`）；
③ 跟随相机在 headless 下同样接管机位（`TopDownCameraRig` 只写 Transform/Projection/Current，不采样鼠标），
因此 T6~T8 的固定 3/4 截图不再代表当前运行画面——这是预期的「接轨游戏」。

### 14.12.4 占位白模 = 箭头（2026-11-30 落地，两轮）

**需求**（用户原话）：「将当前的任务怪物占位模型改成箭头，我好辨别方向。」

**第二轮（人验反馈）**：用户看到「当前的人物还是椭圆的！」——第一轮只给敌方定义槽位注册了箭头，玩家样式没有生效。
根因：`CharacterSession` 用外观包的 `VisualSlot`（xlsx 没有这一列，恒为 0）注册样式，而装配系统写进
`ViewAppearance.VisualSlotIndex` 的是 `DefinitionSlot`，**两者不同源**，于是玩家也落到「未注册 → 默认 `Capsule`」分支。
本轮把**玩家样式的注册键改成 `_assembly.DefinitionSlot`**（顺带修掉这个潜在的匹配缺陷），并在
`BuildViewStyle` 里把玩家白模形状设为 `Arrow`；`DefaultBodyShape` 仍为 `Capsule`，子弹 / 特效等非角色外观
不受影响。自检口径用 `actorViewSlots == ExpectedActors`（灰盒 5 = 玩家 + 4 怪）判在场角色视图；`arrowViews` 仅作「真实回落到箭头占位形状的视图数」输出（子弹视图形状也是箭头，故不绑定 ExpectedActors）。

**问题**：`ActorViewDirector` 的白模只有 `Box` / `Capsule` 两种，朝向靠一个细小的「鼻子」；
灰盒里 4 只怪物与人物同尺寸同形状，俯视下一眼分不出谁朝哪。

**做法**：

| 改动 | 位置 |
|---|---|
| 新增 `ActorBodyShape.Arrow = 2`；`BuildArrowMesh` 生成三角棱柱：**箭尖朝 +X**、原点在几何中心（与 Box/Capsule 同约定） | `ActorViewDirector` |
| `RegisterEnemyPlaceholderStyles()`：遍历角色定义，`Kind` 为 `Monster` / `Elite` 时按**定义槽位号**注册 `ActorViewStyle.Default(Arrow)` | `CharacterSession` |
| 箭头本身即朝向指示，`BuildPrimitive` 对 Arrow 跳过「鼻子」；占位材质 `CullMode = Disabled`（双面），避免手写三角形绕序导致某侧不可见 | `ActorViewDirector` |
| 自检入口 `CountAppliedShape(Arrow)` → `ArrowBodyViewCount`；灰盒自检输出 `arrowViews=` 表示「真实回落到箭头占位形状的视图数」（子弹也计入）；`ok` 判据用 `actorViewSlots == ExpectedActors`（玩家 + 4 怪），不再绑定 `arrowViews` | `ActorViewDirector` / `CharacterSession` / `GreyboxArenaScene` |

**为什么按定义槽位号注册**：装配系统把 `ViewAppearance.VisualSlotIndex` 统一写成
`ActorSpawnRequest.DefinitionSlot`（§15 的造人路径）。第一轮只给**敌方定义槽位**注册了箭头，玩家样式仍挂在
外观包 `VisualSlot` 上（与外观索引不同源、匹配不上）；第二轮把玩家注册键也改成 `DefinitionSlot` 并设为箭头，
于是玩家与敌方统一为箭头占位（规则7：新增一种占位形状 = 0 个其它文件改动）。

**朝向从哪来**：`MoveAimSystem` 把朝向写进 `Transform3.Rotation`，`TransformBridge` 驱动视图根节点，
所以箭头会跟着 AI 的瞄准方向转；不需要视图层再读一次瞄准方向。

**边界**：训练房的 `test_dummy` 定义同样是 `ActorKind.Monster`，因此也显示为箭头（同为敌方占位，口径一致）。

### 14.12.5 灰盒回到「一人物一假人」（2026-12-01 落地，T88–T89）

**需求**（用户原话）：「改造当前灰盒。只保留一个人物，一个假人（带受击效果）」。

**做法**：

| 改动 | 位置 |
|---|---|
| `SpawnDummy` 不再刷怪：直接 `return base.SpawnDummy(content)`，删除 `MonsterVariantIds` / `MonsterSpots` | `GreyboxArenaScene` |
| 自检结构计数随场景：`ExpectedActors=2`（玩家+假人）、`monsters==1`、日志模板 `monsters={n}/1` | `GreyboxArenaScene` |
| 假人改为**专属空技能包** `SkillLoadout(DummyVariantId)` + `ControlScheme.Script`，定义与变体 loadout 同步 | `TrainingRoomScene.RegisterDummyVariant` |

**假人此前并不站桩**：它复用英雄技能包（`test_hero_kit`）+ `ControlScheme.Ai`，`CharacterContentSet` 从技能包左键槽反推出
`pistol_basic`，`AiIntentSource` 让它追玩家并开枪（实测 `dummyDrift=10.23m`、敌方子弹连发）。改后它不再被推导出武器、
不再受 AI 驱动，只保留受击闪白/击退。空技能包是必须的：`CharacterAssemblySpec.Resolve` 会校验 `SkillLoadout` 外键。

**两处「假绿」顺带修掉**：

- `CountActorGuests` 把 `Views` 根下的子弹销毁特效池 `ProjectileDespawnFx` 也当角色视图（计数恒多 1）——
  现在按类型排除；`Views` 根下的纯表现节点不是角色。
- `--hit-flash-probe` 只写 `ForceAimAndPrimary`（`ActorIntent` 回退路径），而真实弹道优先读 `AimTarget.Point`（宿主每帧按鼠标世界点写入）；
  headless 没有鼠标，子弹永远打偏。`CursorAimInputSource.ForceAimDirection` 现在同时沿强制方向合成世界点并回调 `WorldPointChanged`，
  内外两层瞄准源一致（近战探针此前已踩过同一个坑）。

**假人钉死不退（T89 人验追加）**：假人复用主角数值包，`KnockbackResist=0.35`，手枪每发给它 `3.25 m/s` 冲量；
原先 AI 会走回原位掩盖，改成 `Script` 站桩后表现为一路滑走（`--walk` 14 发漂 6.12m）。
现在 `RegisterDummyVariant` 注册假人专属 `Equipment` 层数值包 `test_dummy_equipment`：`KnockbackResist` 差量 1.0（折叠后 >1，
`IncomingDamageSystem` 直接免疫），`HurtInvulnTime` / `HitFlashDuration` 差量 0（闪白与无敌帧不变）。
`--hit-flash-probe` 增加 `drift` 断言（`< 0.05m` 才 ok），`--walk` 的 `dummyDrift` 从 6.12m 归零。

> **T98 已收敛（2026-12-02）**：上面的「完全免疫」只是当时的止血。现在击退走
> `KnockbackFormula.Impulse`（武器击退 × 抵抗 × 实际伤害/基伤 × 暴击），假人夹具抗性改 `0.75`，
> 受击可见小幅后退但不被推飞（`--hit-flash-probe` `drift=0.454~0.521m`）。详见 §26.13。

**验证**：

```
[灰盒 自检] pieces=78/78 materialSpheres=9 lights=4 hero=True view=62 dummy=True dummyView=63 actors=2/2 monsters=1/1 camera=follow fxAnchors=4 hud=True arrowViews=2
[HitFlashProbe] done hits=3 damage=3 flashViews=1 drift=0.000 ok=True   # GreyboxArena
[HitFlashProbe] done hits=3 damage=3 flashViews=1 drift=0.000 ok=True   # TrainingRoom 回归
[训练房 走查] PASS ... dummyInPlace=True dummyDrift=0.00m
```

`dotnet build` 0 错 0 警；`dotnet test` 735/735；架构守卫 errors=0。

**T98 复验（2026-12-02，假人可击退后）**：同一探针 `hits=9 damage=9 flashViews=1 drift=0.521 ok=True`（灰盒）/
`drift=0.454 ok=True`（训练房）；`--walk --quit-on-walk` `PASS ... dummyDriftOk=True dummyDrift=0.05m`；
`dotnet test` 756/756、守卫 errors=0。

**边界**：灰盒仍是 debug 场景（`--quit-after` 自检、探针判据以日志 `ok=True/False` 为准），不是正式关卡；怪物/AI 能力仍在，
只是灰盒不再生成它们（新增关卡仍可复用 `ActorSpawnRequest`）。

### 14.12.6 正交相机下的「天空盒伪地平线」（2026-12-01 落地，T91）

**现象**（用户原话）：「这个场景似乎在世界坐标系是竖着的！！！！我的摄像机在 XZ 平面？而不是 Y 方向上！」「所有的东西看着都正常。但是我居然能看到天空盒的地平线在屏幕正中间」。

**结论：世界与相机都没有错。** 地面在 XZ 平面（`MapCell.CellToWorld` → `(x, 0, z)`），相机是 `TopDownCameraRig` 的正交俯视（pitch 60°，`DirectionToCamera` 的 +Y 分量 = `sin(pitch)`）。错的是**背景**。

**根因**：灰盒/训练房的 `WorldEnvironment` 用 `ProceduralSkyMaterial`（`background_mode = 2` = Sky）。正交相机的所有视线互相平行，Godot 渲染天空时按屏幕坐标反投影重建方向，重建结果落在「垂直于视线」的平面里（没有前向分量）。该平面与世界的交集就是世界高度 y=0 的方向 —— 在屏幕上恒为**水平中线**，于是天空的地平线被画在屏幕正中，与俯角无关。透视相机不会出现（方向是逐像素的真实视线）。

**修法**：两个 debug 场景的 Environment 改为纯色背景（`background_mode = 1` = Color + `background_color`），`sky` 资源保留 —— `ambient_light_source = 3`（Sky）仍从天空取环境光，观感不变，只是不再把天空画进背景。正式 3D 场景（`TileSceneLighting.Attach` / `DungeonDebugScene`）本来就只设 `BGMode.Color`，没有这个问题。

**判据**：

- `rg "background_mode = 2" scenes/` 零命中；
- headless 加载 `GreyboxArena.tscn` 仍输出完整自检（`actors=2/2 monsters=1/1`），无 `SCRIPT ERROR`；
- 人验：灰盒画面里屏幕中线不再有地平线，地面/人物/假人观感不变。

**边界**：以后新增「天空盒背景 + 正交相机」的 debug 场景会复现同一现象；要么用纯色背景，要么改用透视。这是场景/数据层修复，不碰相机数学。

**判据记**：这个现象很像「世界轴错了」（用户第一反应就是「摄像机在 XZ 平面」）。区分方法：如果世界真的竖着，**人物也会侧躺**、地面格的纵横比会变；而这里「所有东西看着都正常」，只有背景多了一条水平线 —— 说明问题在背景而不是几何。

### 14.12.7 灰盒恢复四怪 + 怪物动画端到端探针（2026-12-02 落地，T108）

**需求**（用户原话）：「开始优化怪物的视觉效果。1. 接入带动画的怪物资源 2. 怪物预设工作正确：怪物-武器-开火-正确伤害链路」。

**T108 只做第 1 步的场景侧**（动画资源本身在 T107 已接入）：灰盒 `SpawnDummy` 重新生成四只怪
（`goblin_grunt` / `goblin_archer` / `slime_401` / `ogre_brute`），全部走与玩家相同的
`ActorSpawnRequest` 路径；自检 `ExpectedActors=5`、`monsters=4/4`。角色视图数改用
「ECS 里 `ActorIdentity + View.Slot > 0` 的实体数」计算——可见节点数会被子弹视图的单帧挂接/回收滞后干扰。

**新增 `--monster-anim-probe`**（`GreyboxArena.tscn`）：等四只怪全部出生后，逐帧检查每个怪物在
`ActorAnimationDirector` 里有条目、解析到至少 `idle/walk/run/attack` 四个真实片段，并记录
「至少一只怪真的播到了 Attack 映射片段」与「至少一只怪在走/跑」。判据：
`monsters>=4 && mappedOk>=4 && played>0 && attackClipSeen && moveClipSeen`。
实测：`[MonsterAnimProbe] monsters=4 models=5 mappedOk=4 played=109 attackClipSeen=True moveClipSeen=True ok=True`；
自检 `actors=5/5 actorViews=5 monsters=4/4 arrowViews=5`。

**探针夹具修正（不是玩法改动）**：灰盒的目标现在会自己追人，两个既有夹具先失效后修好：

- `--hit-flash-probe` 先把目标 AI 置 `ControlScheme.Script`、速度清零、击退抗性置 0、无敌帧归零
  （保留闪白时长），并**每帧重瞄**——测的是闪白与击退方向，不是 AI 追击或抗性；
- 灰盒自检的角色数不再用可见节点数（子弹视图有一帧挂接/回收滞后），改用 ECS 视图槽计数。

### 14.12.8 怪物战斗链路探针：AI 瞄准落成 AimTarget + 站位数值（2026-12-02 落地，T109）

**需求**（用户原话）：「怪物预设工作正确：怪物-武器-开火-正确伤害链路」。

**探针 `--monster-combat-probe`**：灰盒四怪出生后锁定阵容（之后死掉的怪不再影响门控），逐帧：
① 采样新出现的敌方子弹的 `DamageProfile` 快照（射手 / 原始伤害 / 暴击）；
② 让玩家瞄准最近的活怪开火；③ 订阅 `DamageApplied`。结束判据：
- 四只怪都有武器契约（`WeaponState.ContractSlot >= 0`）、锁定阵容时武器视图数 ≥ 武装怪数；
- 至少两名单射怪（弓手 / 史莱姆）真的开火；
- 玩家每次受击都来自怪物，`最终伤害 = 原始伤害 × (暴击倍率) × 一个恒定减伤比例`（同一目标，比例波动 ≤ 0.05）；
- 玩家掉血 = 伤害事件之和（HP 记账）；玩家也把怪物打掉血。
实测：`monsters=4 armedMonsters=4 weaponViews=5 enemyShots=7 rangedShooters=2 damageMatched=3 ratioSpread=0.0000 damageMatchesContract=True playerHpDrop=15.28 damageSum=15.28 hpAccounting=True monsterHpDrop=96.60 monsterHits=13 ok=True`。

**根因 1（AI 瞄准与射击读的是两份数据）**：`ActorIntentSystem` 只把 AI 瞄准写进 `ActorIntent`；
而 `FireProjectileSkill.AimDirectionOf` 与 `MoveAimSystem` 读的是 `AimTarget.Direction`。
怪物出生时 `AimTarget` 是装配默认 `+Z`，之后无人更新 —— 于是「怪物开火了，但所有子弹朝 +Z 飞，玩家一滴血不掉」，
怪物也一直面朝 +Z。修法：AI 有非零瞄准意图时，把归一化方向写进**同一个** `AimTarget`
（`HasTarget=false`，让 `AimAtCursorSystem` 不拿 Point 重算/压平），转向与弹道从此共用唯一组件。

**根因 2（站位数值是死字段）**：`AiLocomotionSystem` 读 `StatId.PreferredRange` / `SeparationRadius`，
五个怪物 Base 包从未配这两项（读出 0）→ 怪物一路走到玩家脚下叠成一堆，瞄准方向退化成竖直。
补数据：goblin 1.3/0.8、archer 7.0/0.8、ogre 1.8/1.4、slime 5.0/0.9、slime_bomb 6.0/0.9
（`characters.xlsx` + `CharacterContentSet` 内置镜像同步；校验器 6820 项 exit 0）。

### 14.12.9 灰盒：四个训练假人正方形站位（2026-12-02 落地，T175）

**需求**（用户原话）：「灰盒增加4个假人，正方形分散站立」。

**做法**：

| 改动 | 位置 |
|---|---|
| 把「查定义槽位 → `ActorSpawnRequest` → `EnqueueSpawn`」抽成 `SpawnDummyAt(content, position)`，原 `SpawnDummy` 行为不变（仍投中心点一个） | `TrainingRoomScene` |
| 暴露只读中心点 `DummySpawnPoint`（`PlayerSpawnZ - DummyAheadMeters`） | `TrainingRoomScene` |
| 覆写 `SpawnDummy`：以 `DummyOffsetCells * 0.5f` 为半边长，在中心点 `(±h, 0, ±h)` 四角各投一个 `test_dummy`，全部走同一条出生路径 | `GreyboxArenaScene` |
| 自检：新增 `ExpectedDummies = 4`；`ExpectedActors = 1 + ExpectedDummies = 5`；断言 `monsters == ExpectedDummies`，日志模板 `actors={8}/5 monsters={12}/4` | `GreyboxArenaScene` |

**为什么不改数据表**：`characters.xlsx / combat.xlsx` 没有出生坐标/数量字段，`test_dummy` 是同一个数据定义；
站位是**场景布局参数**，由 `.tscn` 的 `DummyOffsetCells` 驱动（当前 2.0 → 1m 半边长），代码里不新增玩法数值。

**边界**：`--walk` / `--hit-flash-probe` 仍只盯「世界里第一个敌人」（`_dummy`），不逐个校验 4 个假人；
灰盒仍是 debug 场景，不是正式关卡。

## 15. 角色抽象（2026-11-05 落地）

> 本章回答一个问题：**「一个角色」到底是什么？** 答案：它不是一个类，而是
> **「五层数值包 + 一个技能包 + 阵营/控制两个标签」的 ECS 实体组合**。
> 玩家与怪物用**完全相同的组件集合**，区别只在数据行里填了什么。

### 15.1 现状

| 层 | 落地物 | 位置 |
|---|---|---|
| 值词汇 | `ActorKind`（Player/Monster/Elite/Boss/Summon/Destructible）、`ControlScheme`（PlayerInput/Ai/Script）、`SkillSlot`（5 槽）、`StatId` 追加号段 | `scripts/core/` |
| 数据契约 | `ActorDefinition`、`StatPackageIds`、`IReadOnlyStatView`、`IStatPackageRepository` | `scripts/core/Actors/` |
| 技能契约 | `ISkill` / `SkillContext` / `ISkillContext` / `SkillLoadout` / `InputIntent` / `IIntentSource` / `ICommandSink` | `scripts/core/Skills/` |
| 组件 | `ActorIdentity`、`SkillState`、`ActorIntent`（+ 既有 `Transform3`/`Team`/`Health`/`Hurtbox`） | `scripts/actor/ActorComponents.cs` |
| 系统 | `ActorIntentSystem`(PreUpdate) → `ActorAssemblySystem` → `SkillCastSystem`(Update) | `scripts/actor/`、`scripts/skill/` |
| 数据 | `characters.xlsx`（Characters / StatPacks / SkillLoads）+ `CharacterContentSet` 运行时副本 | `data/excel/`、`scripts/data/` |
| 引擎边界 | `PlayerInputIntentSource`（`HostSkillContext` 已随 T251 删除） | `scripts/host/control/` |
| 测试 | 25 例（抽象 17 + 内容一致性 9，含端到端装配） | `tests/Characters/` |

### 15.2 角色 = 8 个组件的组合

```text
[Transform3][Team][Health][Hurtbox][ActorIdentity][SkillState][ActorIntent]
     ↑ 位置      ↑ 阵营   ↑ 血量  ↑ 受击盒  ↑ 定义槽+控制  ↑ 技能槽状态  ↑ 本帧意图
```

**玩家与怪物的这一行完全相同**。差异只有两处，且都在数据里：

| 需求 | 实现 | 换阵营要改什么 |
|---|---|---|
| 怪物与角色同源，靠阵营区分 | `ActorIdentity.Team` 与 `ActorKind` **彼此独立**：`Kind` 只做标签（规则/AI/动画筛选），`Team` 才决定敌我 | 生成时传 `TeamOverride` —— 一行代码 |
| 夺舍 | `ControlScheme` 从 `Ai` 改成 `PlayerInput` | 生成/改造时传 `ControlOverride` —— **不新增任何类型** |

> 反例（禁止）：给怪物建 `class Monster`、给玩家建 `class Actor`，或在组件里加 `IsMonster` 布尔。

### 15.3 数值：五层包，Base 绝对 + 四层差量（规则 6）

```text
Final(stat) = Base[stat](绝对值) + Growth[stat] + Equipment[stat] + Buff[stat] + Temporary[stat]
```

- 每层一个 `StatPackageLayer(packId, StatLayer, [(StatId, value)])`；
- `IStatPackageRepository.Compose(StatPackageIds)` 折叠成一个只读视图（`Get` 拿最终值，`GetLayerValue(layer, stat)` 拿单层）；
- **同一个 `packId` 可被不同角色共用**（`player_base` 给玩家、`goblin_base` 给怪），也可互相赋值（给怪挂 `player_growth_demo` 试平衡）。
- 与 §5 的关系：§5 是规则与字段口径的**真源**，本章只是它在运行时的那一段落地。

### 15.4 技能：五个固定槽位 + 定长表

| 槽位 | 值 | 默认按键（InputMap action） | 语义 |
|---|---|---|---|
| `Dash` | 1 | Shift / `actor_dash` | 冲刺（位移类，无目标） |
| `PrimaryAttack` | 2 | 左键 / `actor_primary_attack` | 瞄准射击（最频繁，冷却最短） |
| `WeaponSwap` | 3 | Q / `actor_weapon_swap` | 切武器（改的是「下次射击用什么」） |
| `Signature` | 4 | R / `actor_signature` | **角色独有技能**（角色身份的核心表达） |
| `Interact` | 5 | F / `actor_interact` | 与场景交互（不产生伤害） |

**为什么是定长表而不是 `List<ISkill>`**：槽位是数组下标 → 冷却也是同长度数组 → 每帧只遍历 5 个 int 做减法，无分配、无字典查找；且「哪个键对应哪个技能」由数据固定，玩家改键改的是 InputMap 不是技能表。

**施放门控（`SkillCastSystem`）**：`意图 → 选槽（IntentRules 优先级）→ CanCast → Cast → 起冷却`，**每帧只消费一个槽**（防止一帧内 Shift+R 双触发）。失败原因写进 `SkillState.LastFailure`（NoSkill/Cooldown/TargetInvalid/Forbidden），HUD 与音效据此反馈——**失败也是数据**。T210 起法力系统整体删除（`NoMana` 与扣法力环节随之消失）。

#### 15.4.1 技能 = 动作 + 词条 + 视觉（T221 重写；T208 的「技能 = 词条」已纠正）

**动作与词条是两件事**：动作是技能的身份（换弹 / 打一发 / 冲一段 / 切枪），**没有可调数值**；
词条只描述「能设数值」的修正（伤害 +20%、弹匣 +10 发）。T208 曾把动作写成词条，结果是词条表里混着
两种东西 —— 既不能当数值表读，也回答不了「这个技能到底做什么」。

技能包数据仍是**两级**：

| 级 | 载体 | 提供什么 | 漏了会怎样 |
|---|---|---|---|
| 骨架 | `SkillLoads` 表（`LoadoutId / Slot / SkillId / CooldownSeconds`） | 哪个包、哪个槽、装哪个技能、冷却多少 | 该槽为空 |
| **技能本体** | `characters.xlsx/Skills`（`Id / DisplayKey / Action / Affixes / Vfx`） | `Action` = **技能动作**；`Affixes` = 施放时的数值/行为词条；`Vfx` = 施放特效 | `Action=None` 且无词条 = 空技能；`Vfx` 为空则没有施放特效 |

**动作与实现一一对应**（`Game.Core.Content.SkillAction` → `ContentSkillFactory.CreateAction`）：

| `SkillAction` | 执行方式 |
|---|---|
| `WeaponAttack` | 委托 `FireProjectileSkill` 用实体 `WeaponState.ContractSlot` 的武器契约攻击一次 |
| `Dash` | 委托 `DashSkill` 挂 `DashState` |
| `SwapWeapon` | 委托 `WeaponSwapSkill` 写切枪请求 |
| `Reload` | `ReloadSkill` 把 `AmmoCurrent` 补到**现算容量**（经 `ICommandSink.Add` 帧末落地） |
| `None` | 纯词条 / 纯视觉技能 |
| 其它 | 装配期抛 `ContentException`（枚举新增成员必须同步工厂） |

**词条归属**：`AffixOwnerKind.Skill`，技能词条必须是 `Trigger=OnCast` 的行为词条（`SpawnProjectile/Heal/Knockback`）。
数值修正（如 `MagazineSizeAdd`）挂在角色/武器/遗物/升级上，由数值折叠消费 —— **不再需要为一条数值改 C#**。

**弹匣容量是派生值，不缓存**：`WeaponMagazine.Capacity(武器行 MagazineSize, 施放者 MagazineSizeAdd)`。
`WeaponState` 只留 `AmmoCurrent`；开火门控（`WeaponTriggerSystem`）与换弹（`ReloadSkill`）都现算，
于是「换枪 / 装弹匣词条」立刻生效 —— 缓存一份就必然在某个变化点漏写，表现为「数据改了没反应」。

**人物 + 武器技能包**：`Actors.SkillLoadout` 提供人物五槽；`combat.xlsx/Weapons.SkillLoadout` 提供武器自带技能包（示例 `rifle_kit`：Signature→换弹）。装配期按槽位**武器覆盖人物**；`ReapplyPlayerProgression`（装备/卸下）会重建技能包并原地替换同 id 条目，冷却表随重建重置（已知代价，后续需要时再加冷却迁移）。

> 历史：2026-11-09 的「`Kind` 三件套」曾用一段 `RegisterMonsterKit` 把旧角色/怪物的左键槽改写为 `fire_projectile + WeaponId`；该机制随 T208 删除 —— 左键「会开火」现在由它挂的 `WeaponAttack` 词条表达。

#### 15.8.1 两个需求各自的机制

| 需求 | 机制 | 数据来源 |
|---|---|---|
| ① 丝滑跟随 | 二阶**临界阻尼弹簧**跟踪人物位置（不是逐帧 `lerp`） | `characters.xlsx` 的 `CameraPacks.FollowRatePerSecond` |
| ② 光标偏移（前瞻） | 把**光标相对角色的位移**投到**屏幕基**上，先过**盒式死区**再线性映射并封顶，最后过一个独立弹簧（带平移限速） | `CameraPacks.LookAheadRatio` / `LookAheadMaxMeters` + 资源里的死区 / 限速 |

**为什么不能用逐帧 `lerp`**：`a = lerp(a, b, k)` 的收敛速度**依赖帧率**——144fps 下比 60fps 快约 2.4 倍，
配置出来的「手感」换个显示器就变了。临界阻尼弹簧用解析解推进，任意 dt 下轨迹一致。

#### 15.8.2 分层：数学 / 表现 / 数据

```text
data/excel/characters.xlsx  CameraPacks 行（唯一真源）
        |  FollowRatePerSecond . LookAheadRatio . LookAheadMaxMeters
        v
scripts/data/CharacterAssemblySpec.cs   CharacterCameraPack（读表）
        v
scripts/host/GameViewOptions.cs         CameraPackSettings -> CameraRigSettings
        |                              （速率/秒 -> 平滑时间/秒：T = 1/rate）
        v
scripts/core/Camera/CameraFeel.cs       * 纯数学，零 using Godot，可裸测
        v
scripts/host/view/TopDownCameraRig.cs   薄壳：读节点、写 transform
```

**关键约束**：`CameraFeel.cs` **不得** `using Godot`。`tests/` 工程刻意不引用 GodotSharp，
它靠一条 glob 把 `scripts/core/**` 编进不依赖引擎的测试进程——这个文件一旦引入引擎依赖，
**整条结构性守卫就失效了**。判据：`grep -c "using Godot" scripts/core/Camera/CameraFeel.cs` 必须为 0。

#### 15.8.3 弹簧方程与「滑动感」从哪来

用**偏离量** `u = x - target` 推导（用误差量 `e = target - x` 会让 `e'(0) = -v`，翻车三次）：

```
u(0) = A = x0 - target ,  u'(0) = v0        ==>  B = v0 + wA,  w = 2/T
r = exp(-w*dt)
x' = target + (A + B*dt)*r
v' = (B - wA - wB*dt)*r
```

**必须用解析式取速度，禁止用 `(x_next - x)/dt` 反推**。后者在起步段交替输出 `161, 0, 150, 0, ...`
（把「位置被阻尼缩回的部分」当成速度再喂回去 = 正反馈），实测 60 帧后发散到 **2,355,357**。

「滑动感」来自**速度曲线而非位置曲线**：静止起步追 10m，`t=0.03s` 时速度已 53.1 m/s 而位置才挪 1.075m
（「犹豫」），`t=0.058s` 达峰值 61.0 m/s ≈ 理论 `0.736*e0/T = 61.33`，然后指数回落。
位置上是单调逼近，**过冲严格为 0**（实测 maxOver = -1.05e-5）。

#### 15.8.4 参数（策划只改这三格）

| 列 | 含义 | `follow_std` | `follow_heavy` | `follow_fast` |
|---|---|---|---|---|
| `FollowRatePerSecond` | 每秒收敛速率（越大越跟手） | 10.0 | 7.0 | 14.0 |
| `LookAheadRatio` | 偏移幅度 = 该比例 x 正交视野高 | 0.18 | 0.14 | 0.24 |
| `LookAheadMaxMeters` | 偏移封顶（米） | 1.6 | 1.4 | 2.0 |

表现层默认值：`CameraFollowSmoothTime = 0.12s`（约 0.3s 到位）、`CameraLookAheadSmoothTime = 0.25s`
（**刻意取跟随的 2 倍**：偏移稍滞后于鼠标才「顺手」，同速会晕）、`CameraLookAheadDeadZoneRatio = 0.45`
（**盒式死区**：屏幕中央 45% 的矩形内相机<u>完全不动</u>；死区边界连续，越界后线性展开，屏幕边缘达到封顶）、
`CameraLookAheadMaxSpeed = 4.8 m/s`（偏移平移速度封顶，取角色跑速量级）。

> **2026-11-30 修正（T28，用户报「镜头晕」）**：旧实现把瞄准方向**归一化**后再算偏移，而方向模长恒为 1
> —— `len` 永远跨过死区，**死区从未生效、偏移恒为封顶 1.6m**。一次左右扫镜 = 画面横移 3.2m，
> 临界阻尼弹簧（T=0.25s）的峰值速度约 **9.4 m/s**，是角色跑速（4.8 m/s）的两倍：站桩瞄准时角色没动，
> 画面却以两倍于跑动的速度持续平移 —— 这就是晕动的主因。修法三件套：
> ① **输入换成光标世界点**（模长就是距离），近处瞄准时偏移自然为 0；
> ② **盒式死区**（矩形、两轴各自吃掉），瞄准近处目标时相机绝对静止；
> ③ **平移限速** `LimitStepSpeed`，任何甩镜都不超过设定速度。

#### 15.8.5 怎么验证的（两层，缺一不可）

**第一层——纯函数测试**（`tests/Camera/CameraRigTests.cs`，29 用例，全绿）：

| 组 | 数 | 覆盖 |
|---|---|---|
| A 收敛性 | 4 | 1 秒到位 / 给足时间必到 / 不过冲 / 轨迹单调 |
| B 帧率无关性 | 3 | 60vs144 / **三点检查** / 30-60-240 三档 |
| C 稳定性 | 5 | dt=0.5 / dt=5 / dt=0 / dt<0 / smoothTime=0 |
| D 瞄准偏移（盒式死区） | 8 | 方向 / **距离驱动（回归）** / 封顶（含对角）/ 零光标 / 死区内外 / **死区连续性** |
| E 平滑 | 2 | 反向过渡 / 时间越长越慢 |
| F 收敛函数 | 3 | `Convergence` 帧率无关 / 非正值硬锁 / 极端 dt 有界 |
| G 平移限速 | 4 | 超限缩回并改写速度 / 未超限原样 / 0=不限速 / **弹簧+限速整链每步不超速** |

**做了变异测试证明用例真的能抓 bug**（4/4 被抓）：固定 `Lerp` 被三点检查抓到（0.15s 处 60fps=8.66
vs 144fps=9.93，**差 1.27m**）；去掉封顶、偏移取反、死区做成真台阶各被对应用例抓到。

> **经验**：「1 秒终点残差」这个指标**原理上**区分不了弹簧和固定 lerp —— 固定 lerp 跑满 1 秒后残差
> 1.5e-5，比正确实现还小。只有**中段**（0.15s）才暴露。所以帧率守卫的职责必须交给三点检查，
> 不要把收敛阈值收得极紧来「替代」它。

**第二层——引擎内探针**（`scripts/host/debug/CameraFollowSelfCheck.cs`，`--camera-probe`，8 项全绿）：

纯函数测试证明「数学对」，证明不了 `CharacterSession.Tick()` **真的把人物位置和鼠标方向喂给了相机**。
这条链路断了时画面照样能跑、日志照样干净（v11 那轮「配置了但没接」就是同类）。所以探针直接读
`Camera3D` 与 `TopDownCameraRig.Focus`：

| 检查 | 实测 |
|---|---|
| 正交投影生效 | `projection=Orthogonal size=14.000` |
| 聚焦点贴合人物 | `focus=(48,0,60)` vs 人物 `(48,0,60)`，**距 0.0000m** |
| 人物移动 5m 后相机跟过去 | `focus` 距新位置 **0.0029m** |
| 瞄准 +X / -X 横向分量反向 | **+1.5903 / -1.5903**，摆动 3.1807m |
| 偏移不超上限 | `1.5903 <= 1.600m` |

**同样做了变异测试**：把 `Tick(playerPos, ...)` 改成 `Tick(SpawnPosition, ...)` → 2 条 FAIL，偏差精确
等于 5.0000m；把偏移改成常数偏置 → 2 条 FAIL（符号不变号 + 超上限）。撤掉变异后 8/8 恢复。

> **踩坑记录（重要）**：第一版探针让人物**静止**就断言「focus 贴着人物」——**变异测试骗过了它**，
> 因为人物不动时「跟」和「不跟」的观测值完全相同。必须**制造真实位移**才能让「跟没跟上」成为可判定命题。
> 这是「测试看起来通过、其实没测」的典型，只能靠变异测试发现。

#### 15.8.6 已知债务（本轮刻意不做）

| 债务 | 说明 |
|---|---|
| `CameraPacks.Height` 被灌进 `PitchDeg` | 列口径错位：表里第 2 列叫 `Height`，但读出来赋给了 `PitchDegrees`；`FovDegrees` 列从未被读取。**修它会改掉所有镜头包的俯仰角**，会污染本轮手感调参的因果判断，故单独排期。当前实测生效俯仰角 = 61.17 度 |
| 相机不响应缩放 / 不撞墙 | 正交尺寸固定；无遮挡拉近（`ClampToBounds` 只管地图边界） |
| 无震屏 / 无 FOV 动态 | 留给战斗反馈系统 |
| `tools/probes/camera_follow_probe.gd` | 早期 GDScript 探针，已被 C# 探针取代（GDScript 版无法访问 ECS 人物）。保留作参考，不参与验收 |

**新增一个镜头包 / 改手感要动几个文件？** —— **1 个**：只改 `data/excel/characters.xlsx` 的
`CameraPacks` 一行。C# 0 行改动（规则 7 的判据）。

---

## 16. 素材快查看器（Asset Viewer，2026-11-05 落地）

> **环境说明（2026-12-11）**：本章描述的是 **Windows-only** 的旧版 Win32 工具（D3D11/D2D/WIC），
> 当前 Ubuntu 24.04 开发机**不构建、不运行**；保留作历史与格式说明。
>
> 本章回答一个问题：**「美术导入的模型长什么样、规格对不对」怎么快速自查？**
> 答案：一个独立的 Win32 桌面程序 `tools/asset_viewer/`，**不依赖引擎、不依赖第三方库**，
> 双击即用，全量 371 个模型 4.6 秒扫完。

### 16.1 为什么是独立程序（而不是编辑器插件）

| 约束 | 结论 |
|---|---|
| 素材全部是 `.glb` / `.fbx` | 需要 glTF 2.0 + FBX 7.2/7.4/7.5 的二进制解析 |
| 本机 **vcpkg 的 godot-cpp 只有 4.4**，与引擎 4.7.2 不匹配（见 §6） | 走 GDExtension 要额外引 SDK，代价大于收益 |
| 需求是「扫一遍看缩略图」，不进游戏 | **不该**进 `addons/`，也不该被 Godot 的导入流程拖慢 |
| 用户明确要求「单独程序 + CMake + MSVC」 | 独立 exe，与游戏工程解耦，可随时单独重编 |

因此放在 `tools/asset_viewer/`，是**开发期工具**，不是运行时组成。

### 16.2 技术选型：零第三方依赖

| 层 | 用什么 | 为什么 |
|---|---|---|
| 窗口 / 输入 | **Win32 原生** | 不需要任何 UI 框架 |
| 三维渲染 | **Direct3D 11**（`d3d11` + `dxgi` + `d3dcompiler`） | 系统自带 |
| 二维 UI / 文字 | **Direct2D + DirectWrite** | 系统自带，负责列表、信息面板、搜索框 |
| 图片解码 / 编码 | **WIC / Windowscodecs** | 读贴图、压 PNG 都用它 |
| glTF 解析 | **自研**（`glb_loader.cpp`） | 只需要读，不需要完整一致性 |
| FBX 解析 | **自研**（`fbx_loader.cpp`，含自带 **DEFLATE 解压器**） | FBX 压缩数组是 zlib，不想为它引 zlib |
| 矩阵 / 数学 | 自研 `mat::` 命名空间 | 约 200 行，够用 |

链接库：`d3d11 dxgi d2d1 dwrite windowscodecs d3dcompiler ole32 uuid shell32 shlwapi
comctl32 comdlg32 user32 gdi32 advapi32 oleaut32` —— **全是 Windows SDK 自带**。

### 16.3 模块契约（谁实现什么）

`tools/asset_viewer/src/model_data.h` 是**唯一共享契约**，所有模块只认它：

```text
Vertex     32B：pos(3f) + normal(3f) + uv(2f)           ← 与 D3D 输入布局一一对应
MeshData   顶点/索引 + materialIndex
Bone       名字、父索引、逆绑定矩阵、局部绑定变换
Clip       名字、时长、关键帧轨道（位置/旋转/缩放/时间）
TextureInfo 宽高 + BGRA 像素 + 来源路径 + 是否已解码
ModelData  网格列表 + 骨骼 + 动画片段 + 贴图 + 包围盒 + 统计（三角面/顶点/骨骼数）
namespace mat::  行优先 float[16]、行向量×矩阵、y-up 右手系
LoadGLB / LoadFBX / LoadModel ← 唯一加载入口（按扩展名分发）
RenderThumbnail               ← 离屏渲染一张缩略图（CPU 光栅，供批量出图）
```

**关键决定**：加载器**不碰 D3D**，只吐 `ModelData` 纯数据；渲染器不碰文件格式。
这条边界让 `thumb_sheet`（控制台批量出图）能复用同一套加载代码而不需要窗口。

### 16.4 构建目标一览（`CMakeLists.txt`）

| 目标 | 类型 | 作用 |
|---|---|---|
| `av_core` | STATIC | 加载器 + 数学 + 缩略图渲染（无窗口、无 D3D 依赖） |
| `av_ui` | STATIC | 窗口、D3D11 渲染、D2D 界面 |
| `asset_viewer` | **WIN32 exe** | 主程序 |
| `loader_smoke` | CONSOLE | 批量加载自检（不开窗口） |
| `ui_selftest` | CONSOLE | UI 逻辑自检（扫描 / 缓存 / 选择） |
| `thumb_sheet` | CONSOLE | 批量渲染缩略图，拼成 8×6 拼版 PNG + `index.txt` |
| `av_sheet` | 自定义 target | 一条命令跑 `thumb_sheet` 全量 |

**开关 `AV_STATIC_RUNTIME`（默认 OFF）**：置 ON 则 `/MT` 静态链接 MSVC 运行库，
产物**免装 VC++ Redistributable**，可单文件分发 —— `dist/` 里的正式版就是用它编的。

### 16.5 血泪教训（改动这里之前必读）

这几条都是**实际导致过崩溃/卡死**的，不是理论风险：

| 症状 | 根因 | 修法 |
|---|---|---|
| 全量 FBX 崩溃，进程内存涨到 **42GB** | `Inflater` 解码出错时产生海量「复制」符号，输出缓冲无限增长 | 按 **zlib 最大压缩比 1032:1** 由输入长度反算 `outLimit_`，`inflateBlock` / `inflateStored` 每个字节都校验 |
| 同上（第二道闸） | 畸形 `count` 直接喂给 `resize()` | `kMaxArrayElems = 16M` 硬上限 + 解压后 `raw.size() == count*elemSize` **严格相等** |
| FBX 子网格阶段**死循环**，卡在 `[MARK] 1174` | 材质索引归一化（`-1`→`0`）后比较口径不一致，`endTri` 一次不前进 | 两侧统一走 `normMat` lambda，且 `endTri` 初始化为 `t + 1` |
| `CreateWindowExW` 返回失败，`errno=1400` | `WM_NCCREATE` 里 `hwnd_` 尚未赋值就被 `HandleMessage` 使用 | `WM_NCCREATE` 分支**独占**：赋值 `hwnd_` 后直接 `return DefWindowProcW(...)`；其余消息仅在 `self->hwnd_ == hwnd` 时才走自定义处理 |
| 中文路径全部打不开 | `cmd` 批处理传给程序的参数会按代码页丢失中文（变成 `??`） | 程序侧用 `CommandLineToArgvW(GetCommandLineW())`；**验证时必须用 PowerShell `Start-Process` 传参，不要用 cmd 批处理** |
| `windows.h` 的 `#define DrawText` 污染 `d2d1.h` | 宏与 `ID2D1HwndRenderTarget::DrawTextW` 撞名 | `viewer_app.h` 里 `#undef DrawText` / `#undef DrawTextEx` |
| D3D 报 `0x80070057`（参数无效） | 顶点跨多个 slot | 单一 slot 0、64 字节交错顶点 |
| 模型不可见（只有背景） | `MakeLookAt` 的 z 轴取反 | `z = normalize(center - eye)`（指向观察方向） |
| **静态版 `/MT` 全量崩溃**（`exit=0xC0000374` 堆破坏，稳定停在 `Bird.glb`），动态版 `/MD` 一切正常 | `loader_smoke.cpp` 一行 `printf` 里同时写了 `ToLocal(...).c_str()` 与 `Utf8ToLocal(md.error).c_str()` —— **两个 `std::string` 临时量**，实参求值与析构顺序都未指定，指针悬垂。`/MD` 的堆布局侥幸没被覆盖，`/MT` 一换分配器就必崩 | 临时量先落到具名变量（`const std::string localName = ...`）。**教训：只要 `printf` 里出现 ≥2 个返回 `std::string` 的调用，就必须先具名** |
| **「模型没有纹理」**（用户报的 4 个 bug 之一） | ① 贴图预览被写死压到 **最长边 32px**（`kPreviewMaxEdge = 32`），而素材库 74 张贴图里有 **71 张是 1024×1024**；模型 UV 又只用到图集的一小块 —— Anne 只占 **7.24%**，压到 32px 后角色实际可用贴图只剩 **8×9 像素**，整张角色贴图 72 个像素，必然糊成一片纯色。② 另有 123/371 个模型的 `baseColorFactor` 极暗（`Armor Leather` = sRGB(0.110,0.060,0.041) → 线性(0.011,0.004,0.002)），灯光再足也只剩黑点 | ① `kPreviewMaxEdge` **32 → 256**（面积 64 倍，单张 256KB），并加 `kPreviewBudgetBytes = 96MB` 进程级预算，逼近上限时自动逐级降到 128/64/32。② D3D `PSMain` 与 CPU `thumb_renderer` 各加一段**自适应曝光**：线性亮度 < 0.16 时按亮度放大到 0.16（gain 上限 24），**只放大量、不动色相与相对明暗** |
| 动画列表名字显示成 `Dea` / `Pun` / `Swo` / 空串 | FBX 帧名有 **80 字符长度限制**，FBX2glTF 拼接后整条名字恰好 81 字符被截断，**最后一段全是残段**。原 `NormalizeName` 取"最后一个非空段"正好取到残段 | 改为**取中间那个完整的非噪音段**（跳过 `CharacterArmature` / `*Armature` / `Root` / `Mixamo` 等骨架名），并新增 `StripDupSuffix` 去掉 Blender 的 `.001` 后缀。修复后 Anne 的 14 条 clip 全部为 `Death/Duck/HitReact/Idle/Jump_Idle/Jump_Land/Jump/No/Punch/Run/Sword/Walk/Wave/Yes` |

### 16.6 验收基线（回归时对这些数字）

| 验收项 | 结果 |
|---|---|
| `loader_smoke` 全量（`/MD` 与 `/MT` 双版） | **371 ok / 0 fail**，avg 1.84~1.87ms；GLB 301/301、FBX 70/70 |
| `ui_selftest` | **77 通过 / 0 失败**（含 371 条目扫描、缓存命中 371/371） |
| `probe_hit`（bug 1 滚轮命中回归） | 14 个滚动位置 × 316 个单元格中心点，**命中率 100.00%，零错位** |
| `probe_anim`（bug 4 动画链路） | Anne 60 骨骼 / 14 clip，每 clip 驱动 **49~57 根骨骼**、135~533 个关键帧，蒙皮覆盖 **84.2%** 顶点；Pirate Captain 92.6%、Skeleton 86.6% |
| `render_regress`（全量可见性） | 301 个 glb 全部渲染出画面，`invisible(<1%)=2`（均为 Arrow/Claymore 类细长模型，属正常） |
| `asset_viewer.exe --shot=` | 成功导出 PNG（2282×1564）|
| 真实 GUI 像素统计 | 窗口 1415×937，全窗 **4413** 种颜色；主预览区模型中心 **(849,433)** vs 区域中心 **(850,430)**，**居中误差 3px** |
| 规模核对 | 88.3 万三角形 / 132.5 万顶点；**12** 个带动画模型全部正确解析 |
| 贴图信息量（bug 3 修复佐证） | 74 张贴图中 71 张为 1024×1024；Anne 的 UV 只占图集 7.24%，32px 预览下角色可用贴图仅 **8×9 px**，256px 下为 **64×73 px**（**64 倍**） |

### 16.7 交付形态

```text
tools/asset_viewer/dist/
├─ asset_viewer.exe         ← 单文件绿色版（619KB，/MT 静态运行库，无外部依赖）
├─ 启动素材查看器.bat        ← 双击即用；素材文件夹可拖到 bat 上切换目录
└─ 使用说明.md              ← 中文操作说明
```

`dist/` 整体被 `.gitignore` 的 `tools/*/dist/` 忽略 —— **产物不进版本库**，
任何时候用 `-DAV_STATIC_RUNTIME=ON` 重编即可。

### 16.8 扩展点（加一种格式要改几个文件？）

| 需求 | 改哪里 | 文件数 |
|---|---|---|
| 加一种模型格式（如 `.obj`） | ① `model_data.h` 声明 `LoadOBJ`；② 新写 `obj_loader.cpp`；③ `LoadModel` 里加一个 `if` | **3** |
| 加一种贴图格式 | `wic_decode.cpp` 的格式映射表 | **1** |
| 改缩略图配色 / 尺寸 | `ThumbOptions`（`bgTop`/`bgBottom` 等，已参数化） | **0** |
| 改界面布局 | `viewer_app.cpp` 的 `Layout` 结构体 | **1** |

### 16.9 共享契约：顶点与材质（2026-11-05 v2 修订）

**改这几个结构前必须同步所有加载器与两个渲染器**（`glb_loader` / `fbx_loader` / `d3d_renderer` / `thumb_renderer`）。

| 结构 | 字段变化 | 说明 |
|---|---|---|
| `av::Vertex` | **32 → 48 字节**，在 `u,v` 之后追加 `float r,g,b,a` | 顶点色。加载器在模型无 `COLOR_0` / `LayerElementColor` 时填 `(1,1,1,1)`，所以渲染端**无条件相乘**是安全的（乘法单位元） |
| `GpuVertex`（`d3d_renderer.cpp` 内部） | **64 → 80 字节**，`COLOR` 绑在 **slot 0 offset 32**（`R32G32B32A32_FLOAT`），`BLENDINDICES`/`BLENDWEIGHT` 顺延到 48 / 64 | 输入布局仍是单一 slot 交错顶点 |
| `av::TextureInfo::preview` | 最长边 **32 → 256**（`kPreviewMaxEdge`），新增预算 `kPreviewBudgetBytes = 96MB` 与 `PreviewBytesInUse()` | D3D 与 CPU 缩略图**都**读这份 preview，改一处两边同时生效 |

颜色合成顺序（D3D `PSMain` 与 CPU `RasterTri` **必须一致**）：

```text
base = baseColorFactor × 贴图(若有) × 顶点色 → pow(2.2) 转线性 → 自适应曝光 → 光照 → pow(1/2.2)
```

三条容易踩的坑：

1. **必须先把 sRGB 空间的三个因子乘完再统一做 gamma**，否则暗部会被压两次。
2. **`Vertex{}` 聚合初始化会把顶点色清成 0（黑）**，凡是手搓 `Vertex` 的地方（如内置占位立方体）都要显式填 `(1,1,1,1)`。
3. 「中性提亮」逻辑只对**既无贴图又无顶点色且 baseColor 为纯灰**的模型生效；一旦有顶点色就绝不能提亮，否则会把配色洗白。

---

## 17. 基础物件抽象：物体原型 + 熔炉组合（2026-11-06 落地）

> 本章回答一个问题：**「一把武器 / 一颗子弹 / 一个怪物」到底是什么？**
> 答案：它们**都不是四个类**，而是同一个 `ObjectArchetype` **同一张 Excel 表**的不同行；
> 差异只在 ① 能力位（`ObjectCapability`）② 挂在它身上的四个引用（武器/子弹/怪物/特效）
> ③ 位矩阵（属性 × 标签）与规则值（数值引用）里填了什么。
> **于是「武器射怪物 / 子弹是怪物 / 子弹带武器属性 / 武器带子弹属性」全部是填表，
> 运行时走的是同一段铸造代码。**

### 17.1 一句话结论与扩展性实测

| 我想做 | 改哪里 | 文件数 |
|---|---|---|
| 加一把武器 / 一颗子弹 / 一只怪 | `combat.xlsx`（Objects + Weapons 或 Projectiles + StatPacks 各加行） | **1** |
| 让"武器射出怪物" | `Weapons.Delivery=SpawnActor` + `ActorRef=某 Objects.Id` | **0** |
| 让"子弹炸开再射子弹 / 变成怪物" | `Projectiles.OnExpire=SpawnProjectile/SpawnActor` + `OnExpireProjectile/OnExpireActor` | **0** |
| 让"子弹继承武器的伤害/速度" | `Weapons.InheritWeaponStats=true`，规则值写 `wstat:WeaponDamage(5)` | **0** |
| 让"武器也带子弹属性"（自身可飞行） | Objects 行的 `Tags` 同时勾 `tag.weapon,tag.projectile`，能力位自动变 `Weapon|Projectile` | **0** |
| 新增一个"熔炉簇"（同类可互换的候选池） | `Objects.Cluster` + `ClusterWeight` 两列 | **0** |
| 新增一种规则值（第 10 种数值来源） | ① `ValueSource` 加枚举 ② `ValueResolver` 加一支 ③ 表解析加一支 | **3**（详见 §17.3） |

### 17.2 数据形状：一个 Archetype，四个引用，两个矩阵

```text
                ┌──────────────── ObjectArchetype（= Excel Objects 一行）───────────────┐
                │ Id / IdHash(FNV-1a32)  DisplayKey  Tags(位集)  ClusterSlot  ClusterWeight │
                │ StatPackageIds（T191 已删除 combat 侧，仅角色侧保留）   Radius/Height            │
                │ Weapon:ContentRef   Projectile:ContentRef   Actor:ContentRef   Effect:ContentRef
                └─────────┬───────────────┬───────────────────┬────────────────────┬─────┘
                          │               │                   │                    │
              ┌───────────▼──┐   ┌────────▼────────┐  ┌───────▼────────┐  ┌────────▼───────┐
              │ WeaponContract│   │ProjectileContract│  │  Actor 能力位  │  │  纯表现物件    │
              │ Trigger/Delivery│  │ Motion/HitPolicy │  │ Hurtbox+Health │  │ Capsability=None│
              │ Aim/DamageType │  │ OnExpire(→子弹/怪)│  │ +ActorIdentity │  │                │
              │ 13 个 ValueSet │  │ 9 个 ValueSet    │  └────────────────┘  └────────────────┘
              │ 2 个位矩阵     │  │ 1 个位矩阵       │
              └────────────────┘  └──────────────────┘
```

**为什么是「引用」而不是继承**：`ContentRef` 只存目标 id 的稳定哈希 + 权重（`DefId`/`Weight`/`HasTarget`），
所以「A 引用 B、B 又引用 A」（子弹射出枪、枪发射自己打的子弹）**不会在装配期形成环**；
组件里也能存（J2），热路径只做一次字典命中（装配期已转成 int 槽位号）。

**为什么能力位是 `[Flags]` 而不是枚举**：`Actor|Weapon`（会开枪的怪）、`Weapon|Projectile`（自己飞出去的枪）
都是合法的表取值；系统永远只问「你有 Weapon 位吗」，**全工程没有一处 `switch (kind)`**（J3）。

**两个位矩阵**：`ObjectBitMatrix`（行 = 物件，列 = 表 `Tags` Sheet 里的 tag）由策划在表里用
`Objects.Tags` 列勾出来；**代码里不出现任何具体 tag 名** —— 「哪些 tag 构成 Actor / Weapon / Projectile 能力位」
由 `Tags.Group` 列（`ObjectKind` 组）数据化映射。同一份矩阵被弹道、熔炉、规则值（`flags:xxx`）三处复用。

### 17.3 规则值 `ValueRef`：让"数值"也能拼装（用户需求①的数值半边）

**问题**：如果 `Weapons.BaseDamage` 是一个 float，那"子弹继承武器的伤害"就只能靠代码特判。
**做法**：所有玩法数值列都存**规则值字符串**，装配期解析成 10 种来源之一的 `ValueRef`：

| 表里写 | `ValueSource` | 含义 | 为什么需要它 |
|---|---|---|---|
| `12.5` | `Literal` | 字面量 | 大多数情况 |
| `stat:Dexterity` / `stat:Damage+30%` | `Stat` | 读**持有者**数值包的最终值 / 加百分比层 | 「武器数值 = 角色属性」 |
| `wstat:WeaponDamage(5)` | `WeaponStat` | 读**链上来源武器**的这个数值；来源缺失回落括号默认值 | **「子弹具有武器属性」的唯一实现** |
| `flags:tag.split` | `Flags` | 位矩阵该 tag 位 → 1/0 | 「弹幕因为带了 split 标签而分裂」 |
| `chain:depth` / `chain:count` | `ChainDepth/ChainCount` | 熔炉链深 / 本帧已链数 | 熔炉防无限自激 |
| `viable:count` / `perf` | `ViableCount/Perf` | 候选数 / 命中率 | 让数值感知"池子有多大、多能命中" |
| `rand:2~3` / `rand:10+0.5` | `RandomRange/RandomScaled` | 随机区间 / 基础值±抖动 | 手感随机，且走注入的 `IRandomProvider`（可回放） |

`ValueSet` 是容量 4 的定长集合，按 `Σabs × (1 + Σpercent)` 层叠 —— 于是一条武器数值可以由
「字面量 + 角色属性 + 武器继承 + 随机」四路叠加而成，**全部是数据，代码 0 行**。
求值只依赖 `ValueContext`（读 `IValueWorld` 的原始值 + `StatPackageIds`），稳态**零托管分配**（有断言钉住）。

### 17.4 熔炉 `ForgeRules` + 寄存器 `ContentRegistry`：高性能工厂的核心

「熔炉」= 给定**一条配方**（`ulong`，64 位，每位 = 一个 tag）与**一簇候选**，
在候选里挑出「命中配方 ∩ 可用 ∩ 加权随机」的那一个，产出 `ForgeResult(Outcome, SelectedDefId, Perf, MatchedCount)`。

```text
配置期（装配期，允许分配）                             运行期（每帧，零分配）
Excel Objects.Cluster / ClusterWeight    ─┐
Tags.BitMask → 64 位配方字               ─┼▶  ClusterCandidates{int[] objectSlots,
ContentBinder 摊平成扁平 int[]/float[]   ─┘        float[] weights, int[] viableCounts}
                                                          │
                                          ┌───────────────▼──────────────────┐
                                          │ ForgeRules.Evaluate(             │  ← 纯静态、无状态、
                                          │   recipeTag, defIds, tagMasks,   │    只吃 ReadOnlySpan
                                          │   weights, viableCounts, ctx)    │    （不 new ForgeCandidate[]）
                                          └───────────────┬──────────────────┘
                                                          ▼
                                          ContentRegistry.ResolveWithRegister(slotId, ctx, recipeTag, out result)
                                                          ▼
                                          EcsObjectFactory → ContentSpawner → World.Create(三张预建组件表)
```

| 设计点（用户需求③「工厂必须高性能，用对象池减少 GC」） | 落点 |
|---|---|
| 稳态**零托管分配** | `ForgeRules` 纯函数只吃 `ReadOnlySpan`；`WeaponTriggerSystem` 用 `ISpanAction` 逐 chunk 处理、只写 `WeaponState`；用例断言 1000 次迭代 `GC.GetAllocatedBytesForCurrentThread()` 增量为 **0** |
| 「对象池」在本层指**结构化缓冲池 + ECS 原型列式** | ECS 实体本身不是 Node，创建走 `World.Create`（chunk 复用）；`EcsObjectFactory` / `ContentSpawner` 的**预建组件表**随实体复用，不每发子弹重新拼结构。真正的 Node 侧 GC 在宿主层 `ViewRegistry`（另一任务） |
| 字符串不进热路径 | 所有 `id → int` 在装配期解析：`ObjectArchetype.IdHash`（FNV-1a32）、`ContentIndex` 槽位号、`ContentRef.DefId`；热路径只有数组下标 |
| 每个实体一份"寄存器" | `ContentRegistry` 按「簇 + 槽位名」编址（如 `weapon.slot.primary`），`TryBind` 装默认件，`ResolveWithRegister` 开炉覆盖，`Purge(generation)` 整代回收回**不可变的 `InitialDefId`** |

### 17.5 一帧内的铸造顺序

> **T20 更新（2026-11-30）**：`CastSystem` / `CastQueue` / `WeaponFireSystem` 已删除，运行期开火只有一条链路（`ActorIntent → WeaponTriggerSystem → SkillCastSystem → FireProjectileSkill`，见 §34/§35）。下面的流程图保留为当时的设计记录。

（怎么接进 §6 / §13.2 的七阶段）

```text
PreUpdate   CastSystem      消费 CastQueue → ValueContext → Resolve/Forge → EcsObjectFactory.TryCast
                            （CastRequest 由技能/输入/事件投递；本帧产物写进 LastProjectiles 环形缓冲）
FixedUpdate ProjectileAdvanceSystem   位置积分 + 寿命递减 + OnExpire 到期 → 再投递一次铸造
            （**本轮不做**）碰撞/伤害/命中特效 —— 明确属于游戏逻辑，见 §17.7
```

**四个"组合玩法"在代码里是同一段**：`EcsObjectFactory.TryCast` 只问「契约里哪个引用非空 +
`Delivery`/`OnExpire` 是什么」，于是

| 玩法 | 表 | 运行时 |
|---|---|---|
| 武器射子弹 | `Weapons.ProjectileRef` 非空 | `ContentSpawner.TrySpawnProjectile` |
| 武器射怪物 | `Weapons.ActorRef` 非空 + `Delivery=SpawnActor` | `ContentSpawner.TrySpawnActor`（产物带 `Hurtbox/Health`，**无** `ProjectileState`） |
| 子弹炸开再射子弹 | `Projectiles.OnExpire=SpawnProjectile` | `EcsObjectFactory.TrySpawnDeath`（`ChainDepth+1`） |
| 子弹变成怪物 | `Projectiles.OnExpire=SpawnActor` | `EcsObjectFactory.TrySpawnDeath`（产物是角色） |

### 17.6 策划怎么改（需求②）：两张表 + 一个校验器

```text
data/excel/
├─ characters.xlsx   ← 角色（Characters / StatPacks / SkillLoads）——见 §15
└─ combat.xlsx       ← 物件（Tags / Objects / Weapons / Projectiles / StatPacks / VisualPacks / _Meta）
   ├─ Tags          ← 位矩阵的"列定义"：TagId / TagIndex / Category / Group / BitMask
   ├─ Objects       ← ★唯一的物体原型表：人物/怪物/武器/子弹/特效全在这里
   │                   Id / Tags / Cluster / ClusterWeight / StatPacks / Weapon / Projectile / Actor / Effect
   │                   / RenderId / **VisualPack** / Radius / Height / Note
   ├─ VisualPacks   ← 外观包（模型路径 / 缩放 / 染色 / 动画剪辑）——见 §17.10
   ├─ Weapons       ← 武器契约（8 行 × 28 列，13 个规则值列）
   ├─ Projectiles   ← 子弹契约（7 行 × 20 列，8 个规则值列）
   └─ StatPacks     ← 武器/子弹自己的五层数值包（与 characters.xlsx 同构，合并进同一个仓库）
```

- 生成器 `tools/data_pipeline/gen_combat_xlsx.py` 保证四行表头（字段名/类型/中文名/备注）+ `#data` 标记行合规；
- **构建期闸门 `tools/data_pipeline/validate_content_xlsx.py`**：4553 项检查 —— 四行表头、类型、外键闭合
  （四个引用必须指向 `Objects.Id`）、能力位一致（`tag.weapon ⇔ 被 Weapons 引用`、`tag.projectile ⇔ 被 Projectiles 引用`、
  `tag.actor ⇔ Base 包非空`）、`TagIndex` 连续 + `BitMask` 唯一、**规则值语法真解析**、
  `StatPacks` 唯一性、**同簇能力位一致**（防"熔炉把子弹换成枪"）、`ClusterWeight>0`、
  **外观包必填 + 外键闭合 + `ModelPath` 磁盘存在性**（§17.10）；
- **闭环证明**：`ContentBinderTests` / `ValueRefParserTests` / `ContentPlayLoopTests` 直接用**零第三方包**的
  `XlsxReader` 读**真 xlsx** → 绑定 → 真 `EcsObjectFactory` 铸造成实体，验证"武器射出怪物""子弹到期生成子弹"
  "子弹变成怪物""改 `BaseDamage`/`ClusterWeight` 后运行期行为随之改变"。**运行期代码不读 xlsx**（§4.8 不变）。

### 17.7 边界与明确不做（本轮）

| 明确不做 | 归属 |
|---|---|
| 碰撞检测 / 空间划分 / BVH、伤害结算、命中特效、击退 | **游戏逻辑**，下一任务；`ProjectileAdvanceSystem` 只做运动学积分 + 寿命，`Explode`/`SpawnEffect` 到期行为**显式返回"未实现"并计入 `RejectCount`**，不静默吞 |
| Node 视图池与 `ViewRegistry` 绑定（"对象池减少 Node GC"的 Node 侧） | 宿主层任务 |
| 武器法力消耗列（`Weapons.ManaCost`） | ⚠️ 已知退化：`CastSystem` 暂以 `weapon.Count` 求值代替门控，表补列后改一行 |
| `Objects.ClusterWeight` 之外的分项权重（按 tag 加权的复杂熔炉） | 扩展点：`ForgeRules` 只吃加权数组，加权重来源 = 换 `ClusterCandidates` 的填充 |
| **`WeaponDelivery` 的 Instant / Beam / Melee / Aura / Throw** | 目前只有 `Projectile` 与 `SpawnActor` 被 `EcsObjectFactory` 消费；其余五种投送方式**填了也不生效**，接它们属于命中判定（游戏逻辑） |
| **`ProjectileHitPolicy` 的运行时结算** | 契约里 `Pierce`/`Bounce` 次数已被铸造进组件，但"命中后怎么扣"属碰撞/伤害结算，本轮无碰撞系统 |
| **`WeaponFireSystem` 在 `DungeonDebugScene` 里的注册** | 系统与测试已就绪（7 条集成用例全绿），但关卡侧尚未装配：真实场景里还没有"手持武器"的实体，接它要等角色生成链路（`SpawnCharacter` 目前零调用点） |

**约束**：① 契约层（`Game.Core.Content`）**零 `using Godot`、零上层依赖**；② 组件只存 int/值类型（J2），
所有 id 在装配期解析成 int 槽位号；③ 铸造**只能**在系统循环里发生，结构化变更走队列/命令缓冲（J3/J5）；
④ 新增物件**不得**改 `scripts/combat/**` —— 改不动它才是抽象成功的标志。

### 17.8 本轮踩到的 6 个真 bug（都是"静默失效"，改动这里前必读）

| # | 症状 | 根因 | 修法 |
|---|---|---|---|
| 1 | 策划改了表，游戏里一半物件"查不到" | `ContentRef.DefId` 是 **FNV-1a32 有符号哈希**，近一半是负数；用 `DefId < 0` 判空 → 那些物件被当成空引用 | 判空**只认** `ContentRef.HasTarget` / `.IsEmpty`，永不看符号 |
| 2 | 熔炉簇内互换全部失效、`ClusterOf` 恒空 | `ContentIndex.ObjectSlotOfHash` 前置判了 `hash >= 0` | 去掉符号判断，直接查字典 |
| 3 | 绑过一身装备后，`Purge` 回收不到装配初始态 | `Purge` 恢复到 `DefaultDefId`，而 `TryBind` 会覆写它 | `RegisterSlot` 增不可变 `InitialDefId`，`Purge` 恢复它 |
| 4 | **所有射击武器运行时静默打不出子弹** | `Projectiles` 行主键是 `proj_bullet_201`，但所有引用列填的是**物件 id** `bullet_201` → `ProjectileSlotOf` 恒 -1 → 工厂 `return false` | 契约 `DefId` 统一用 **`ObjectId`**；行主键只留表校验/调试 |
| 5 | 带 `tag.projectile` 的物件拿不到 `ProjectileContract` | 只认 `Objects.Projectile` 显式列，而 `bullet_101` 那列留空（靠 `Projectiles.ObjectId` 反向关联） | 双来源都认 + 加正向用例「每个 `tag.projectile` 物件都必须可达契约」 |
| 6 | `characters.xlsx` 的表头"横躺"，C# 读不了 | 生成器把「每列一条」的四元组当**行** `ws.append()` 写进去（转置） | 按列填格子；生成后用 openpyxl 打印第 1 行确认是 N 个字段名 |

> 共同教训：**数据层/契约层的错误不会抛异常，只会让功能静默失效**。所以宁可多写"正向可达性"用例
> （「每个 X 都必须能查到 Y」），也不要只写"负向会报错"用例。

加载器**只产出 `ModelData`**，所以新增格式不会波及渲染与 UI —— 这是 §16.3 那条边界带来的收益。

### 17.10 模型属性：外观只走「外观包」这一条路（2026-11-09 收敛）

> **T192（2026-12-03）现状**：两张 `VisualPacks`（`characters.xlsx` 4 行 + `combat.xlsx` 20 行）已合并为单张 `combat.xlsx/ArtPacks`（5 行），characters 侧删除；`Objects.VisualPack` 与 `VariantAssembly.VisualPack` 两个读取入口都指向它，validator 补跨工作簿外键。下文「2026-11-09 / 2026-11-10」段落保留为当时记录。

**问题**：用户问「当前的角色/怪物/武器/子弹，是否有模型属性？能在 3D 中看到资产吗？」——
答案是**有字段，但没有唯一入口**。`RenderId` 从 §17 起就存在（它只是给视图层选槽位的标识符，
**不是路径**，全工程没有任何代码能靠它找到磁盘模型），但「这个物件用哪个模型」当时有三条并存的写法：

| 写法 | 当时的意思 |
|---|---|
| `Objects.VisualPack` → `VisualPacks` | 走外观包（模型+缩放+染色+动画）|
| `Objects.AssetPath` | 直连 `.glb` 路径，绕过外观包 |
| 两个都不填 | 回落白模胶囊 |

于是真表里必然长出「有的有、有的没有」（怪物走包、史莱姆走直连路径、特效什么都不填），
同一个概念有三种答案。**抽象本身没缺，缺的是唯一入口。**

**收敛后的形状**（用户决定：「删掉 AssetPath/AssetAnim，全部走 VisualPack」；T192 起包表只剩 `combat.xlsx/ArtPacks`）：

```text
Objects.VisualPack  (必填)  ──→  combat.xlsx/ArtPacks.Id
                                    ├─ ModelPath  : 项目资源路径 / 空（空 = 暂用白模）
                                    ├─ Scale      : > 0
                                    ├─ TintHex    : #RRGGBB / 空
                                    └─ AnimClips  : 逗号分隔剪辑名 / 空
```

- **`AssetPath` / `AssetAnim` 两列已从表、生成器、`ContentBinder`、`ObjectArchetype` 全部删除**，
  全工程只剩 `ObjectArchetype.VisualPackId` 一个外观字段。
- **「有意没有模型」是一个取值，不是一个空缺**：特效/纯逻辑物件填 `vp_none`（该包 `ModelPath` 留空）。
  这样「有意为空」（`vp_none`）与「忘了填」（空串，校验器直接报错）在数据上**永远可区分**。
  这是本节最重要的一条口径 —— 只要允许留空，"留空"就同时背了两个含义，问题必然复发。
- 校验器三条新规则（`validate_content_xlsx.py`）：
  ① `Objects.VisualPack` **必填**；
  ② 外键必须落在 `combat.xlsx/ArtPacks` 里（T192 起外观包唯一来源）；`VariantAssembly.VisualPack` 走同一张表；
  ③ 有 `Actor`/`Weapon`/`Projectile` 能力位的物件指向无模型的包时，留一条 `[提醒]`
  （**2026-11-10 由 error 降为 warning**，理由见下节「全部先跑白模」）。
  另：`ArtPacks.ModelPath` 由必填改为可空，但空包若填了 `TintHex`/`AnimClips` 会报错（死字段）。
- 三个用例钉住：`Binder_EveryObject_HasExactlyOneExistingVisualPack`（每行都有且只有一个真实存在的包）、
  `Binder_TableWithoutVisualColumns_StillBindsWithEmptyVisualFields`（老表缺列仍能装配，规则7）、
  `Binder_VisualColumns_DoNotAffectLogicIdentity`（换模型不改 `IdHash`/`Capabilities`/四个引用）。

**本轮如实说明的两件事**（不粉饰）：

1. **视图层未接**：`ActorViewDirector` 仍按 `VisualPack.ModelPath → 白模 Box/Capsule` 的优先级渲染，
   且**武器与子弹在 3D 里根本不渲染**（`scripts/host/**` 没有 `ProjectileState` 的引用）。
   用户明确要求「先补字段与绑定，视图层保持现有白模」，故本轮只到数据层。
2. **部分配型是占位**：素材库 301 个 `.glb` 里**没有怪物素材、没有子弹素材**，所以
   食人魔用炮台、史莱姆用骷髅/炸弹、子弹用小矿石/金币/宝石代替，`VisualPacks.Note` 逐个写明了。
   → **这一条已被下节的「全部白模」决定取代，占位路径已全部清空。**

#### 17.10.1 全部先跑白模：`ModelPath` 一律留空（2026-11-10）

**用户决定**（原话）：「先全部用白模即可，占位不要使用"素材"的路径，后续需要挑选让如项目资源文件夹中。」

上一小节的占位配型虽然"诚实标注"了，但本质仍是**用素材库的东西假装成品**——素材库 `素材/`
是美术的原料区，不是项目运行时资源，路径随时会被挪动/清理，指过去就是埋雷
（历史上 `res://素材/Characters/TestHero.glb` 正因如此不存在却静默回退白模，长期无人发现）。

**收敛结果**：

| 项 | 决定 |
|---|---|
| `VisualPacks.ModelPath` | **全部 24 个包一律留空**（`combat.xlsx` 20 个 + `characters.xlsx` 4 个） |
| `TintHex` / `AnimClips` | 一并清空（依赖模型才生效，留着就是死字段，校验器会报错） |
| 包壳（Id 本身） | **全部保留**，只当「桶键」用 —— `Objects.VisualPack` 的 26 条引用一条都不用改 |
| `Scale` | **保留**，等模型回来直接生效 |
| `vp_none` | 语义改为「★ **永远**不要模型」（特效/纯逻辑物件），与「暂时没模型」区分 |

**为什么不把这些包全合并成 `vp_none`**：合并会丢掉「手枪 ≠ 子弹 ≠ 哥布林」的分类信息，
以后挑资产时得重新分类一遍。保留桶键，则回填时**只改 `ModelPath` 一格，其它列不动**。

**校验器口径随之调整**（这条很关键）：原第 ③ 条规则是 `error`——有 Actor/Weapon/Projectile
能力位的物件不许指向无模型的包。全部白模后，26 个物件会全红、整个校验直接失败，等于谁也干不了活；
而彻底删掉它又会丢掉「谁还在等资产」的追踪。**故降为 `[提醒]`**：白模能跑，
同时每个待配模型的物件留一条提醒，回填 `ModelPath` 后自动消失。

> 判断标准：**"暂时没有"要能被看见，"永远没有"要能被声明**。前者是 `[提醒]` 清单，
> 后者是 `vp_none`。两者都不能靠"空着"来表达 —— 这正是 §17.10 整节的立意。

**配套**：`gen_combat_xlsx.py` / `gen_characters_xlsx.py` 里的数据已改为空路径并在注释里写清缘由；
`combat.xlsx` / `characters.xlsx` 由生成器重新产出（不是手改）；校验 **4510 项通过**。

### 17.9 武器触发与弹道运动学（2026-11-05 补齐）

`weapon` / `projectile` 契约在 §17 建立时只是**纸面契约**：`WeaponTrigger` 仅在 `ContentBinder`
里被*解析*、从未被*消费*；`ProjectileAdvanceSystem` 只有一行 `position += velocity * dt`，
于是 `combat.xlsx` 里 `Homing`/`Falling`/`Wave` 三种子弹**全部按直线飞**，`Gravity=9.8`
与 `HomingTurn=rand:180+0.25` 是死数据。本节记录补齐后的形状。

#### 17.9.1 开火：`WeaponTrigger` 有了唯一消费者

| 触发方式 | 行为 | 关键实现点 |
|---|---|---|
| `Auto` | 按住即按 `FireDelay` 节奏连射 | 读 `HeldMask` |
| `Semi` | 边沿触发，按住只打一发 | 只读 `PressedMask`（与 Auto 的唯一区别） |
| `Burst` | 起手边沿，串内间隔由 `BurstInterval` | 串中再次按下不重置 |
| `Charge` | 按住累积 `ChargeElapsed`，松开才发射 | 从未蓄力就松手 = 不发 |
| `Hold` | 按住期间持续生效 | 供光束 / 护盾 |
| `Triggered` / `Manual` | 不响应直接输入 | 返回 `NotInputDriven`，由事件/脚本调 |

**分层**：`WeaponFireRules`（静态纯函数，只做判定）+ `WeaponValues`（`ValueSet` → 标量）+
`WeaponFireSystem`（读组件 → 调规则 → 回写组件 → 投递 `CastRequest`）。
把判定抽成纯函数是为了让"半自动按住只打一发"这类手感断言不必跑整个 `World` 就能验证。

**状态归属**：冷却 `WeaponState.CooldownRemaining` 与蓄力 `ChargeElapsed` 本来就存在于组件中
（此前无人维护），现在由 `WeaponFireSystem` 单一写入；`SkillCastSystem` 写的是 `SkillState`，
两者不争抢（J1）。

#### 17.9.2 弹道：8 种 `ProjectileMotion` 全部落地

| 运动 | 实现 | 依赖 |
|---|---|---|
| `Straight` | 匀速直线 | — |
| `Homing` | 限速转向（罗德里格斯公式，度/秒） | 需目标：`Query<Hurtbox, Transform3>` 最近者 |
| `Orbit` | 绕发射者圆周 | 需 `Source` |
| `Wave` | 沿原始轴前进 + 垂直正弦摆动 | `Age` |
| `Boomerang` | 按 `Age` 权重朝发射者折返 | 需 `Source` |
| `Falling` | 竖直方向叠加 `-Gravity × dt` | — |
| `Spiral` | 轴向推进 + 侧向螺旋外扩 | `Age` |
| `Anchor` | 原地不动（地雷 / 延时区域） | — |

**约定**：①`Velocity` 是派生量，运动学负责写完它，下游只读；②`Gravity` 填**加速度大小**
（表里 `9.8` = 下落 9.8 m/s²），方向由系统固定为 −Y；③依赖发射者/目标的运动在缺少
对应实体时**退化为直线**（不是报错，也不是 NaN）。

**运动参数在发射瞬间定一次**（`ContentSpawner` 写入 `ProjectileState` 的
`Motion/HomingTurn/Gravity/BaseSpeed/Age/LaunchDirection`），而不是每步重算契约值——
否则 `rand:` 随机项会让速度与角度逐帧漂移。

#### 17.9.3 本轮踩到的 bug：struct 执行器写不回结果

`ISpanAction` 的执行器是 **struct，按值传入 `Query.ForEach`**。我最初把追踪扫描的
`Best`/`Found` 存在执行器自己身上，`Execute` 里改的是那份**副本**，调用方读到的
永远是构造时的初值 → `TryFindHomingTarget` 恒返回 `false` → 追踪弹全部退化为直线，
而**所有既有测试仍然全绿**（它们只用 `Straight`）。

修法：把扫描结果存到**系统的字段**上（引用类型，跨调用可见），执行器只持有 `_owner`。
`ProjectileAdvanceSystem` 里另有一处 `PendingDeath` 缓冲用的是同一思路（定长数组 + 计数）。

> 教训与 §17.8 一致：**这类错误不抛异常，只会静默降级**。因此本轮的测试不写"不崩溃"，
> 而是写"**行为必须不同**"——`DifferentMotions_ProduceDifferentTrajectories` 收集 8 种运动的落点，
> 断言至少 6 条互不相同；哪个枚举值退化成直线，它会指名道姓地失败。

### 17.11 「抽象没贯彻到底」全面体检与整改（2026-11-09）

> **触发**：用户加完模型后质问——
> 「我让其他会话添加模型，居然发现只有人物有模型，其他的没有这个字段甚至。
> 这个理论上应该抽象出渲染，里面就可以理所当然地放模型路径了。
> 例如攻击应该是个 C，然后里面放不同的实现即可实现不同的攻击方式。
> 诸如此类的问题必须在项目初期就掐死！这一条抽象规则必须写进硬性 SKILL 中！」

#### 17.11.1 诊断：抽象**不缺**，断的是"谁来兑现"

体检结论与用户直觉略有出入，但**问题比想象的更隐蔽**：

| 层 | 抽象是否存在 | 是否接通 | 说明 |
|---|---|---|---|
| **渲染** | ✅ 在（`View` + `ViewAppearance` 组件、`ViewRegistry` / `VisualBridge` / `TransformBridge` / `ActorViewDirector`） | ❌ **只通了人物一条** | 全项目唯一的 `_viewDirector.Register(...)` 调用在 `CharacterSession.cs:308` |
| **攻击** | ⚠️ 在但**分裂成 4 套** | ❌ 生产跑一条、测试跑另一条 | `FireProjectileSkill`(5 组件) / `ContentSpawner`(5) / `SpawnDirectorSystem`(6) / `EcsObjectFactory` 互不相认 |

**关键证据链**（这条链是本次最值钱的发现）：

1. `combat.xlsx` 的 `Objects` 表，**26 行全部填了 `VisualPack`**；
2. `validate_content_xlsx.py` 还校验了 `ModelPath` 在磁盘上真实存在，**4553 项检查 exit 0**；
3. 但在 `scripts/` 里搜索 `VisualPackId`，**运行期读取点 = 0**（只有 `ObjectArchetype` / `ContentBinder` / `CharacterAssemblySpec` / `CharacterContentSet` 里的**赋值**）。

即：**数据填满了、校验通过了、运行期一个都不读**。
这比"字段缺失"更危险——字段在的时候，所有人（包括 AI）都以为它是通的。

#### 17.11.2 为什么既有防线全都没拦住

| 防线 | 为什么没报错 |
|---|---|
| 编译器 | 组件存在且类型正确，只是没人 `Set` 它 —— 语法完全合法 |
| 架构守卫 GS001~GS007 | 检查的是"文件放对没有"，不是"数据被消费没有" |
| 既有 356 个测试 | 测的是各自系统的局部行为，**没有一个测"产物出生后组件齐不齐"** |
| 数据校验器 | 只验"数据对不对"，不验"数据有没有人用" |
| 代码评审 | 单看每个文件都合理，缺口只在**跨文件的接缝**上 |

**共同特征：每个局部都对，整体是断的。** 这类缺陷只能靠**契约级**的断言抓住。

#### 17.11.3 整改（本轮已落地）

**① 渲染接线：把"谁来写外观"收敛到唯一入口**

`ContentSpawner`（子弹 / 人物 / 特效的**唯一**造实体入口）新增统一填充：

```csharp
private void FillAppearanceBySlot(Entity entity, int objectSlot)
{
    _world.Commands.Set(entity, new View { Slot = 0, Kind = 0, Dirty = true });
    ObjectArchetype? archetype = _index.GetObject(objectSlot);
    int visualSlot = archetype is null ? ContentIndex.NoneSlot : archetype.VisualSlot;
    int defHash    = archetype is null ? 0 : archetype.IdHash;
    _world.Commands.Set(entity, new ViewAppearance
    {
        VisualKey = defHash, VisualSlotIndex = visualSlot,
        PaletteSlot = ContentIndex.NoneSlot, Scale = 1f,
    });
}
```

三条调用路径（`TrySpawnProjectile` / `TrySpawnActor` / `TrySpawnEffect`）现在**无条件**经过它。
新增第四种产物时，只要走这个工厂就自动带齐视觉组件。

**② 修掉一个真实的设计陷阱：`0` 兼做"合法值"与"没配"**

`ObjectArchetype.VisualSlot` 原本默认 `0`，而 `0` 是**合法的外观槽位号**（宿主外观注册表从 0 编号）。
后果：`combat.xlsx` 里没填 `VisualPack` 的物件，与"填了第 0 号外观"的物件，在运行期**完全无法区分**——
表现层只能猜，结果是要么画成别人的样子，要么静默隐身。

改为显式哨兵，与既有的 `NoCluster = -1` / `ContentIndex.NoneSlot = -1` 对齐：

```csharp
public const int UnresolvedVisualSlot = -1;
```

「有意为白模」与「忘了配」从此是**两个可断言的值**，而不是同一个 0。

**③ 新增用例钉住契约**：`tests/Content/Factory/AppearanceCoverageTests.cs`

| 用例 | 断言什么 |
|---|---|
| `EverySpawnedEntity_CarriesViewAndAppearance` | 子弹 / 怪物 / 特效**三种产物都同时带** `View` + `ViewAppearance`，且外观槽位等于内容表里填的值 |
| `MissingVisualSlot_StillCarriesAppearance_MarkedUnresolved` | 内容表没配视觉槽位时，组件**仍然在**，只是槽位为 `-1`（区分"有意白模"与"忘了接"） |

> 守卫点刻意放在**工厂层**而不是渲染层：渲染层本来就是通用的（组件里有槽位就能画），
> 漏的永远是"谁往组件里写字"。

**④ 规则升格为硬约束**：`docs/rules/03-abstract-first.md` 新增 §3.4「概念的唯一定义权」与 §6.1「契约完备四问」，
`AGENTS.md` 规则 5 判据同步扩充，红线清单新增第 11~15 条。四条硬规则：

| # | 规则 | 判据 |
|---|---|---|
| A | **单一契约** | 「这个概念有几个地方在造？」必须是 1 |
| B | **齐备原则** | 「新加一种，它带的东西和老的完全一样吗？」 |
| C | **消费闭合** | 「这列谁在读？」只有生成器/校验器读过不算 |
| D | **成员闭合** | 「这几支谁处理？」静默 `default: return false;` 禁止 |

#### 17.11.4 如实说明：本轮**没有**做完的部分

以下问题**真实存在但本轮未修**，已登记，不得当作已完成：

1. **子弹仍有 4 套平行组件集合**（`FireProjectileSkill` / `ContentSpawner` / `SpawnDirectorSystem` / `EcsObjectFactory`）。
   本轮只统一了"视觉填充"，**运动/伤害/生命周期仍是各写各的**。这是最大的遗留项。
2. **`WeaponState` 是死组件**：`scripts/` 里从无构造，只在 `tests/Combat/WeaponFireSystemTests.cs:109` 出现。
   ⇒ 生产环境跑的是 `ProjectileSystem`，测试测的是 `WeaponFireSystem` + `ProjectileAdvanceSystem`，**两条不同的管线**。
3. **枚举空转**：`WeaponAimKind` 11 个成员、`ProjectileHitPolicy` 8 个成员，**运行期消费者均为 0**。
4. **静默吞分支**：`EcsObjectFactory.OnExpire` 的 `default: return false;` 把 `Explode` / `Inherit` 两类结果静默丢弃。
5. **硬编码数值**：`FireProjectileSkill.cs:202` 写死 `DamageType.Kinetic`，违反规则 4。
6. **`ActorAssemblySystem.cs:390` 覆写 `VisualSlotIndex`**，可能与工厂写入值冲突，需下一轮核对。
7. **`DefaultRoomContentSpawner` 设 `View` 但不设 `ViewAppearance`** —— 与本轮修的同类缺口，属另一条路径。
8. **武器/子弹在 3D 里仍不渲染**：本轮只保证"组件齐备"，**没有接表现层的实际绘制**。
   另按 v12 决定，`ModelPath` 当前全部留空（统一白模），接线完成前看不到模型属预期行为。

---

## 18. 第一个可玩人物（`test_hero`，2026-11-05 落地）

> 本章回答：**「在 ECS + 角色抽象之上，怎么把一个人物真正做出来」**——
> 数值从 Excel 来、能力靠模块拼接、操作走意图、表现走桥接，
> 整条链路没有一处「为这个人物特判」的代码。

### 18.1 一句话结论

**人物 = 数据行 × 模块集合。** 换一个变体（`test_hero` → `test_hero_tank`）只改 `characters.xlsx`
里的一行，C# 侧 **0 行改动**；四个变体（标准 / 重甲 / 敏捷 / 幸运）共用同一套系统。

### 18.2 分层落点（谁在做什么）

| 层 | 落地物 | 位置 | 职责边界 |
|---|---|---|---|
| 数据（真源） | `Actors` / `StatPacks` / `SkillLoads` / **`CameraPacks`** 四张表（武器在 `combat.xlsx / Weapons`，外观包在 `combat.xlsx / ArtPacks`） | `data/excel/characters.xlsx` | 策划唯一编辑区 | 策划唯一编辑区；`CameraPacks` 的镜头手感（跟随收敛速率 / 瞄准偏移幅度与上限）也在这里
| 数据（运行时镜像） | `CharacterContentSet`、`CharacterAssemblyRepository`、`CharacterVariantSpec`、`CharacterSkillSpec`、`CharacterModuleSet` | `scripts/data/` | 只做**读取与校验**，不认识技能实现类 |
| 组件 | `Transform3` `Team` `Health` `Hurtbox` `ActorIdentity` `SkillState` `ActorIntent` `MoveIntent` `AimTarget` `ViewAppearance` `ActorTag` | `scripts/actor/`、`scripts/combat/` | 全是 `unmanaged` 值类型，只存**槽位号/数值**，不存对象引用（J2）；`WeaponStats` 自 T193 起只是装配期 DTO，不是组件 |
| 系统 | `ActorIntentSystem`(PreUpdate) → `ActorAssemblySystem` → `SkillCastSystem` → `MoveAimSystem` / `AimAtCursorSystem` → `ProjectileSystem` / `HitDetectionSystem` / `ImpactEventSystem`(FixedUpdate) | `scripts/actor|skill|combat/` | 每帧纯函数式推进，不碰引擎 |
| 组合根 | `ContentSkillSet`（数据行 → 真技能对象）、`ContentSkillFactory`（`kind` → `ISkill`）、`ISkillFactory`/`NullSkill` | `scripts/host/composition/` | **唯一**知道「`fire_projectile` 意味着哪个类」的地方；刻意不 `using Godot`，所以测试工程能直接编译它 |
| 宿主 | `CharacterSession`（一个会话 = 一条管线 + 一个玩家 + 一套视图/HUD）、`DungeonDebugScene`（场景入口） | `scripts/host/` | 唯一允许 `using Godot` 的边界（J4） |
| 视图桥 | `VisualBridge` / `TransformBridge` / `ViewRegistry` / `ActorViewDirector` / `TopDownCameraRig` | `scripts/host/view/`、`scripts/host/bridge/` | ECS 组件 → 引擎节点，单向 |
| 输入 | `PlayerInputIntentSource`（键位 → `InputIntent` Q16 定点）、`CursorAimInputSource`（鼠标 → 世界点） | `scripts/host/control/` | 引擎输入只在这里出现 |
| UI | `HudModel` / `HudSnapshot` / `CharacterHudDrawer` / `CharacterHudSkin` | `scripts/ui/` | 只读快照 + 绘制，**不做结算**（红线 5） |

### 18.3 一帧的数据流（人物视角）

```
键盘/鼠标 ──► PlayerInputIntentSource ──► InputIntent（Q16 定点）
                                        │
CursorAimInputSource ─► AimTarget ──────┤
                                        ▼
                         ActorIntentSystem (PreUpdate)   意图 → ActorIntent 组件
                                        ▼
                         ActorAssemblySystem             ActorSpawnRequest → 12 个组件一次性拼好
                                        ▼
                         SkillCastSystem                 边沿判定 → CanCast → Cast → 扣法力 → 起冷却
                                        ▼  ICommandSink（帧末提交，J5）
                         ProjectileSystem / HitDetectionSystem (FixedUpdate)
                                        ▼  事件
                         AppEvents ──► HUD 快照 / 音效 / 飘字
                                        ▼
                         TransformBridge（插值）──► Godot 节点
```

### 18.4 四条关键接线（也是四个真实踩过的坑）

| # | 接线 | 踩的坑 | 现在的钉子 |
|---|---|---|---|
| ① | 玩家实体 discovery | `_stats.TryGetOwnerOfDefinition` 只由 `BindStats` 填充，而 `BindStats` 又依赖这个查询 → **死亡循环，人物永远不出生** | `ResolvePlayer()` 改读 `ActorAssemblySystem.LastAssembled[^1]`，再回调 `BindStats` |
| ② | 技能包**槽位号** | 宿主注册表只 `Register` 英雄自己那一个包 → 它的槽位是 0；而装配系统按 `Content.Loadouts`（含 `player_kit`/`goblin_kit`）解析出 5 → `SkillCastSystem` 每帧查不到包，**按左键永远不开枪、不报错** | 先镜像整个仓库保住槽位号，再 `SkillLoadoutRegistry.Replace` 原地换真实现；用例 `RuntimeSkillRegistry_KeepsContentSlotNumbers` |
| ③ | 技能种类绑定 | 数据层只能放 `DataSkill` 占位（它不许 `using Game.Skill`）→ 左键按下、冷却照走、法力照扣，**一颗子弹都没有** | `ContentSkillFactory` 按 `kind` 造 `FireProjectileSkill`；用例 `EndToEnd_PressingPrimarySpawnsRealProjectileFlyingDownAimDirection` |
| ④ | 意图**覆盖方向** | `ActorIntentSystem` 每帧用意图源采样**整体覆盖** `ActorIntent`；在管线前直接写组件会被静默抹掉 | 冒烟/回放一律走意图源的 `ForceInput` 通道（伪造一次采样），下游全走真实路径 |

> ①~④ 的共同点：**都是"不崩、不报错、日志干净，但功能静默失效"**。
> 这类问题只能靠跨层断言抓，不能靠肉眼跑一遍。

### 18.5 数值与变体（全部来自 Excel）

| 变体 | HP | 护甲 | 速度 | 暴击 | 武器 | DefinitionSlot |
|---|---|---|---|---|---|---|
| `test_hero`（测试人物·标准） | 120 (+10 成长) = 130 | 6 | 5.2 | 5% ×1.75 | `pistol_basic` 1101 | 5 |
| `test_hero_tank`（重甲） | 220 | 20 | 3.6 | — | `cannon_heavy` 1106 | 6 |
| `test_hero_agile`（敏捷） | 90 | — | 7.4 | — | `smg_light` 1107 | 7 |
| `test_hero_lucky`（幸运） | 110 | — | 5% | 15% ×2.0 | `ricochet_lucky` 1108 | 8 |

**护甲减伤口径（HUD 与战斗必须一致）**：`armor / (armor + armorK)`。
`test_hero` = 6/(6+100) ≈ **6%**（曾写成 `1 - armor/(armor+k)` → 显示 94%，已修正）。

**五槽技能（`SkillSlot`）**：`Dash`(Shift) / `PrimaryAttack`(左键) / `WeaponSwap`(Q) / `Signature`(R) / `Interact`(F)。
v1 只有左键是**真实现**（`fire_projectile`）；其余四行是 `kind=data` 的占位，
宿主日志会如实打印「跳过了 4 行」，而不是假装能用。

### 18.6 扩展成本（规则 7 实操核对）

| 我想做 | 要改的文件 | 数量 |
|---|---|---|
| 加一个变体（换血/换速/换枪） | `characters.xlsx` 加一行 | **1** |
| 让变体换一套技能包 | `characters.xlsx` + `SkillLoads` 加 5 行 | **1** |
| 加一种新技能种类（如 `cone_slash`） | `ISkill` 实现 + `ContentSkillFactory` 一个 `case` | **2** |
| 加一个新 HUD 字段 | `HudSnapshot` 加字段 + `CharacterHudDrawer` 画它 | **2** |
| 人物换外观白模 | 0（`VisualPack` 数据行指向视觉槽位） | **0** |

### 18.7 验证（可复现）

```bash
# 当前 Ubuntu 24.04 未安装 dotnet / Godot / pwsh（迁移待补齐）；安装后：
dotnet build                                          # 0 error / 0 warning
pwsh -File tools/check_architecture.ps1               # new=0 existing=0 fixed=0 errors=0 warnings=0（遗留 PowerShell）
dotnet test tests/BiuBiuOrigin.Tests.csproj           # 219/219 通过

# 无渲染冒烟：出生 + 出弹链路（headless 没有鼠标，故用 --hero-fire 伪造一次采样）
godot --path . --headless --quit-after 150 -- --hero --hero-fire
#   期望日志： [Hero] 出生 entity=... 血量上限=130 / 实体数随射击增长 / 施放=5

# 带截图的真渲染：
godot --path . --quit-after 200 -- --hero --hero-fire --shots
#   out/dungeon/hero_closeup.png  ← 角色特写（HUD + 玩家 + 子弹）
```

### 18.8 已知债务（不在本章解决）

1. `SpawnDirectorSystem` 给每颗子弹多挂一个 `View` 组件（组件种类上限已由 16 抬到 64，故未爆但仍在浪费）。
2. 交叉准心只有一处（HUD Drawer 画的屏幕中心），`ViewOptions.CrosshairVisible` 默认 false。
3. Excel ↔ C# 镜像的一致性**没有**自动化 `--verify`（靠 9 条回归用例钉住）。
4. 四个 `kind=data` 技能仍是 `NullSkill` 占位（**冲刺已实现，见 §19**；剩切武器 Q / 大招 R / 交互 F 三个）。
5. `Behavior/Action/Control` 三类 pack 只有数据、无系统消费（BehaviorSystem / spawn director 未落地）。
6. Spreadsheet 是手写生成脚本 `tools/data_pipeline/gen_characters_xlsx.py`，尚未接 `data/generated/`。

---

## 19. 冲刺技能（`dash`，2026-11-06 落地）

### 19.1 一句话结论

冲刺不是一个"技能类内部存计时器"的小功能，而是一条**完整的 ECS 能力链**：
数据行声明 `kind=dash` → 工厂造 `DashSkill` → 施放往命令缓冲排一条「给施放者挂 `DashState`」→ 帧末 `Flush` 真正挂上
→ `DashSystem` 在 `FixedUpdate` 里把 `Velocity` 顶成冲刺速度并倒计时 → 到期摘组件、速度归零。
**状态属于实体，不属于技能实例** —— 这是"同一技能包拼出四个变体"能成立的前提。

### 19.2 分层落点

| 层 | 文件 | 职责 |
|---|---|---|
| `Game.Core` | `StatId.DashSpeedMul = 1055`、`StatId.DashDuration = 1056` | 两个数值槽（追加区，不动既有号段） |
| `Game.Core` | `Skills/ICommandSink.Add<T>` | **门面扩展**：技能给已存在实体挂组件。带默认实现，已有 sink 实现 0 改动 |
| `Game.Actor` | `ActorComponents.DashState` | 冲刺的"定格值"：`Remaining` / `Duration` / `Direction` / `Speed` |
| `Game.Actor` | `DashSystem`（`[Module("dash_impulse")]`, `FixedUpdate`） | 顶速度 + 倒计时 + 到期清理 |
| `Game.Skill` | `DashSkill : ISkill` | 预检 + 施放（只发命令，不碰世界结构） |
| `Game.Data` | `CharacterSkillSpec.KindDash` + `CharacterSkillSpecs.KnownKinds` | 数据层的种类词表 |
| `Game.Host` | `ContentSkillFactory.KindDash` 分支 | 「种类 → 实现类」的唯一定义点 |
| `Game.Host` | `CharacterSession` 注册 `DashSystem` | 组合根接线 |
| 数据 | `characters.xlsx` `SkillLoads.Kind` + `StatPacks` 两行 | 唯一的真源 |

### 19.3 为什么这样切（三个真实的设计取舍）

**① 状态放组件，不放技能字段。**
`SkillLoadout` 里的 `ISkill` 实例是**被多个角色共享**的（一个技能包可以拼给任意变体）。
若把 `Remaining` 存在 `DashSkill` 的字段上，两个角色会互相覆盖计时器 —— 恰好毁掉规则7 的「拼接」能力。
放组件后每个实体各自持有自己的冲刺状态，天然隔离。

**② 方向与速度在开冲那一刻定格。**
`DashState.Direction` / `Speed` 是快照，`DashSystem` 每帧只按它铺速度、**不重读瞄准**。
否则鼠标抖动会让冲刺中途拐弯，手感变成"在冰上开车"。
方向来源优先级：**移动意图 > 瞄准方向** —— 跑着按 Shift 顺着跑的方向加速（这是玩家想要的）；
站着按则朝准心闪。速度 = `MoveSpeed × DashSpeedMul`，倍率让敏捷型自然冲得更远，不必逐变体填绝对值。

**③ `CanCast` 与 `Cast` 都要门控。**
契约规定 `SkillCastSystem` 先 `CanCast` 再 `Cast`，但 `Cast` 是公开 API（测试、AI、将来的连招系统都会直接调）。
第一次实现时 `Cast` 只做了"数据有效性"检查，结果**冲刺中再施放会叠加一层 `DashState`**：
速度翻倍、`Remaining` 重置成满值 = 无限速度。测试 `CanCast_WhileAlreadyDashing_IsRejected` 抓住了它。
结论：**门控必须由能力自己兜底**，不能依赖调用方守规矩；`Cast` 开头再问一次 `CanCast`，并按原因返回
`Cooldown` / `NoMana` / `TargetInvalid`。

### 19.4 一帧里的顺序（为什么 DashSystem 必须在 MoveAim 之后）

```
PreUpdate    InputIntentSource → ActorIntentSystem → SkillCastSystem(CanCast→Cast→Commands.Add<DashState>)
FixedUpdate  MoveAimSystem     写 Velocity（普通走动）
             DashSystem        ← 若身上有 DashState，覆盖 Velocity 为冲刺速度
             MovementSystem    Position += Velocity * dt
CommandFlush Commands.Add<DashState> 落地 → 下一帧 DashSystem 才看得见
```

`DashSystem` 与 `MoveAimSystem` 的分工是**严格单向**的：MoveAim 读意图写速度，Dash 在它之后把速度顶掉。
冲刺结束时**不需要任何复位代码** —— MoveAim 自然重新接管。但必须做一件事：
**把 `Velocity` 清零再摘组件**，否则 `MovementSystem` 会继续按冲刺速度积分，角色像踩在冰上滑出好几米。
这一条也是测试逼出来的：端到端位移 2.86m vs 理论 2.06m，多出来的 0.8m 就是滑行。

### 19.5 数据（真源 `data/excel/characters.xlsx`）

`SkillLoads`：1001 号冲刺行的 `Kind` 从 `data` 改为 `dash`（6 个技能包同时受益：4 个 hero 变体 + `player_kit` + `chosen_kit`）。
冷却/消耗仍是各自的行值（hero 1.2s / 8 法力）。

`StatPacks` 每变体追加两行：

| 变体 | `DashSpeedMul` | `DashDuration` | 冲刺距离（移速 × 倍率 × 时长） |
|---|---|---|---|
| `test_hero`（标准） | 2.2 | 0.18s | 5.2 × 2.2 × 0.18 ≈ **2.06 m** |
| `test_hero_tank`（重甲） | 1.8 | 0.22s | 3.6 × 1.8 × 0.22 ≈ **1.43 m** |
| `test_hero_agile`（敏捷） | 2.8 | 0.16s | 7.4 × 2.8 × 0.16 ≈ **3.32 m** |
| `test_hero_lucky`（幸运） | 2.4 | 0.18s | 5.4 × 2.4 × 0.18 ≈ **2.33 m** |
| `chosen_base`（怪物天选者） | 2.0 | 0.20s | 4.8 × 2.0 × 0.20 ≈ **1.92 m** |

**同一个 `DashSkill` 类、同一行技能数据，四个变体冲出四种手感** —— 这是 §18.6「加变体只改 1 个文件」
在"能力"维度上的兑现：冲刺参数没有新增任何 Excel 列。

### 19.6 扩展成本（规则 7 实操核对，本次实测）

| 我想做 | 要改的文件 | 数量 |
|---|---|---|
| 让某个变体冲得更远 | `characters.xlsx` 改一个 `DashDuration` 数值 | **1** |
| 给新变体加冲刺 | 技能包 1 行（`Kind=dash`）+ 数值包 2 行 | **1** |
| 加一种新的"有时限状态"技能（如翻滚无敌帧） | 新 `ISkill` + 新 `SystemBase` + `ContentSkillFactory` 一个 `case` | **3** |
| 既有的 sink / 技能实现 | **0 行改动**（`ICommandSink.Add` 带默认实现） | **0** |

### 19.7 验证（可复现）

```powershell
dotnet build                                          # 0 error
.\tools\check_architecture.ps1                        # new=0 existing=0 fixed=0 errors=0 warnings=0
cd tests; dotnet test                                 # 357/357 通过（新增 14 条冲刺用例）
```

14 条用例分四组：

| 组 | 用例 | 钉住什么 |
|---|---|---|
| 数据/工厂 | `DataRow_TestHeroKit_DashSlotIsKindDash`、`Factory_KindDash_ProducesRealDashSkill`、`KnownKinds_IncludesDash`、`AllFourVariants_HaveUsableDashStats`、`TwoVariants_DashDifferently_FromOneSharedSkillInstance` | 数据行真的指向 `dash`；四个变体数值齐全且互相有区分度 |
| 释放 | `Cast_PutsDashStateOnCaster_NotOnSkillInstance` | 状态落在实体上、时长/速度来自数值包 |
| 位移 | `DashSystem_MovesEntityAlongDashDirection`、`DashSystem_EndsAndRemovesComponent_AtConfiguredDuration`、`DashSystem_IsNoOp_WhenNobodyIsDashing` | 真的走了、到点就停、没人冲时零副作用 |
| 门控 | `CanCast_WhileAlreadyDashing_IsRejected`、`CanCast_OnCooldown_IsRejected`、`CanCast_InsufficientMana_IsRejected`、`CanCast_WithoutDashStats_IsRejected_NotSilentlyZeroSpeed` | 四种拒绝路径都不排命令 |
| 端到端 | `EndToEnd_CastThenSystem_ProducesExpectedDisplacement` | 位移 ≈ `MoveSpeed × DashSpeedMul × Duration`（±30%） |

无渲染冒烟（实测输出）：

```bash
godot --headless --path . -- --hero --hero-fire        # 当前 Ubuntu 未安装 Godot（迁移待补齐）
# [Hero] 技能包 test_hero_kit 实例化 5 个真技能（工厂=ContentSkillFactory）
# [DungeonDebug] 帧 540 ... HP=130/130 法力=80 护甲减伤=6% 施放=24
# [DungeonDebug] 退出：帧=600 实体=129
```

### 19.8 本次踩到的坑（供后来者少走）

1. **`AddModule` 强制 `[Module]` 声明**：系统进模块必须在类型上写 `[Module("...")]`，
   否则 `AddModule` 直接抛 `GameEcsException`。忘了它，Godot 侧的表现是 `_Ready` 抛异常后
   **场景空转、进程不退出**（不是崩溃，看起来像"卡住"）—— 排查时一定要看 stderr。
2. **`Query.ForEach<T0,T1>` 的 lambda 歧义**：`SpanAction` 委托重载与 `in ISpanAction` 重载同时存在，
   裸 lambda 被解析到后者并报 CS1503。修法：让系统类 `implements ISpanAction<T0,T1>`，
   构造时 `_step = this;`，稳态零分配（与 `ProjectileSystem` 同一手法）。
3. **`ICommandSink` 曾无法"给已存在实体挂组件"**：只有 Spawn/Destroy，没有 Add。
   这是"技能给自己挂一个有时限状态"的真实能力缺口，不是测试障碍 —— 用 default interface method 补上。
4. **Excel 与 C# 镜像必须同步**：改了 `gen_characters_xlsx.py` 却没改 `CharacterContentSet.cs`，
   `CharacterXlsxParityTests` 会逐字段报错（本次正是靠它发现 `chosen_base` 少两项）。

---

## 20. 标签轴：以「轴」为范围索引内容（2026-11-06 落地）

### 20.1 为什么要多加一层「轴」

原有标签只有 `TagId / TagIndex / Category / Group / BitMask`：一个物体身上挂十几个 tag，
但代码想问的问题**从来不是**「哪些物体挂了 `tag.pierce`」这种具体标签，而是：

- 强化要「所有**稀有**武器」→ 稀有的都有哪几个？表说了算
- 图鉴要按「**元素** / **能力** / **族裔**」分栏
- 元素抗性要「对**动能**类伤害减免」→ 动能类包含哪些
- 掉落要「**Rarity=common** 的候选池」

如果每个玩法自己去拼具体标签名，`tag.rare` 就会硬编码散落在 C# 各处 —— 新增一个稀有度等级要改 N 个文件，
违反规则 7。**轴（Family）就是把这些范围查询从「字符串拼装」变成「一次按位与」的那层索引。**

一句话：**物体是点，标签是坐标值，轴是坐标系。**

### 20.2 十个轴（`TagFamily`，Excel `Tags.Family` 列）

| 轴 | 语义 | 互斥 | 例 |
|---|---|---|---|
| `Kind` | 物体大类，**同时决定能力位** | ✅ | `tag.actor` / `tag.weapon` / `tag.projectile` |
| `WeaponKind` | 武器种类抽料 | ✅ | `tag.pistol` / `tag.rifle` / `tag.bow` / `tag.melee` |
| `ProjectileKind` | 弹体种类（选弹道运动学实现） | ✅ | `tag.homing` |
| `Element` | 伤害元素（抗性 / 元素联动） | ✅ | `tag.kinetic` / `tag.energy` / `tag.explosive` |
| `Ability` | **能力，可叠加轴** | ❌ | `tag.pierce` / `tag.bounce` / `tag.split` / `tag.summon` |
| `Trigger` | 触发时机（挂效果回调） | ✅ | `tag.volatile` |
| `Rarity` | 稀有度（掉落权重 / 图鉴配色） | ✅ | `tag.common` / `tag.uncommon` / `tag.rare` / `tag.legendary` |
| `Race` | **族裔，分层轴**（祖孙共存） | ❌ | 祖先 `tag.humanoid` ⊃ 具体 `tag.goblin` / `tag.slime` / `tag.ogre` |
| `Role` | 角色定位（波次编排 / AI 选型） | ✅ | `tag.hero` / `tag.grunt` / `tag.elite` / `tag.caster` |
| `Effect` | 特效类别（表现层选特效） | ✅ | `tag.muzzle` / `tag.hit` / `tag.burst` |

**两个「不互斥」是刻意的设计决定，不是遗漏：**

1. `Ability` 不互斥 —— 一颗弹同时「穿透 + 弹跳 + 分裂」正是 ECS 组合的主战场。
   一旦把它做成互斥，组合爆炸又退回成分类枚举。
2. `Race` 是分层轴 —— `tag.humanoid` 是祖先、`tag.goblin` 是具体。
   于是「对人形增伤」能打到哥布林，「对哥布林增伤」只命中哥布林，两条规则靠同一套索引都能写出来。
   若强制互斥，就得给每个族裔复制一份人形标记，祖先关系彻底丢失。

### 20.3 运行期形状

```text
combat.xlsx / Tags
  TagId     TagIndex   Family       Category  Group        BitMask
  tag.pierce   11      Ability      Kind      Ability      11
        │                     │
        │                     └─ 轴：索引坐标系（新增，本任务）
        └─ Group：能力位来源（原有，只认 ObjectKind）
              ↓ ContentBinder.LoadRules
ContentRules
  · TagNames / TagOf(name) / NameOf(id)          ← 原有
  · FamilyOf(id) → TagFamily                     ← 新增
  · TagsOfFamily(TagFamily) → IReadOnlyList<int> ← 新增：轴 → tag id 列表
  · FamilyMask(TagFamily, word) → int            ← 新增：整轴压成一个位掩码
  · PackMask(tags, word) → int                   ← 新增：条件「这几个之一」压成掩码
              ↓
ObjectBitMatrix  （行 = 物件槽位，位 = tag 下标）
              ↓
按轴筛选 = (matrix.Mask(row, 0) & rules.FamilyMask(TagFamily.Rarity)) != 0
                                    ↑ 一次 AND，不认识任何具体 tag 名
```

**热路径代价**：一次 `int` 与。`FamilyMask` 在加载期算好后可以直接缓存，逐帧零成本。
**零分配**：`TagsOfFamily` 返回加载期就建好的数组副本（`IReadOnlyList<int>`），不逐帧 new。

### 20.4 关键约束（三条）

1. **`Family` 只做索引，不改变能力位。** 能力位仍然只看 `Group`（`ObjectKind` → actor/weapon/projectile）。
   这样标签重构不会动到工厂的 `ObjectCapability` 判定，风险面被限制在「查询」一侧。
2. **绑定器对认不出的轴名当场报错**（不静默落 `None`）。静默落 None 会让这个 tag
   从所有按轴索引的玩法里消失 —— 这是最难查的一类失效，必须在加载期炸出来。
3. **位矩阵的 32 位上限与轴无关。** 只有需要「进配方字」的 tag 才占 `BitMask`（现有 16 个，bit 0~15）；
   轴标签可以远超 32 个（当前 40 个，只有 16 个有位）。轴索引走 `TagIndex` 的位，
   不受 `ContentBitLimits.TagBits` 约束。

### 20.5 扩展成本（规则 7 实操核对）

| 我想做 | 要改的文件 | 数量 |
|---|---|---|
| 加一个 tag（如「毒元素」） | `combat.xlsx` 的 `Tags` 加一行（`Family=Element`） | **1** |
| 加一个新轴（如「阵营」） | `Tags.Family` 枚举 + `TagFamily` 枚举 + 校验器词表 | **3** |
| 按新轴写一条强化 | 0（`FamilyMask` 直接可查） | **0** |
| 给物体补标签 | `combat.xlsx` 的 `Objects` 改一格 | **1** |

> 与 §17 的判据一致：**新增内容只改表**；只有新增**轴**这一级概念才要改代码，且是 3 处枚举。

### 20.6 验证（可复现）

```powershell
dotnet build                                          # 0 error
cd tests; dotnet test                                 # 354/354 通过（含 11 条 TagFamilyTests）
python tools/data_pipeline/validate_content_xlsx.py   # OK: 3258 项检查通过
```

`tests/Content/Data/TagFamilyTests.cs` 的 11 条用例分两类：
**合成用例**钉索引算法与边界（大小写、未知轴、互斥表、越界、掩码打包）；
**真实表用例**读 `combat.xlsx` 钉「表 → 运行期」链路 ——
后者才能证明 `Family` 列真的被读进来了（列名写错、读错列号都是静默失效）。
其中 `Binder_ReadsFamilyColumnFromRealWorkbook` 断言**真实表里没有任何 tag 落在 `None` 轴**，
这条断言就是 `Family` 列断链的报警器。

### 20.7 已知债务

1. `Category` 列（Kind/Stat/Element/Ability）与 `Family` 存在**语义重叠**：`Category` 是早期的粗分类，
   现已被 `Family` 全面覆盖。保留是为了不破坏老列；**新内容一律只填 `Family`**，`Category` 可视为历史遗留。
2. 轴目前只用于查询，**还没有消费方**（强化系统 / 图鉴 / 掉落池都未落地）。
   本章先把索引口径钉死，后续系统直接 `FamilyMask` 取范围，不再各自拼字符串。
3. `TagFamilies.Names`（C#）与校验器 `TAG_GROUP_TO_FAMILY` 是两处独立词表，
   靠 `Binder_ReadsFamilyColumnFromRealWorkbook` 与校验器的 `check_tag_families` 双向钉住。

### 20.8 本轮踩到的两个静默失效（已修，记录以防复发）

1. **校验器按列号取 `BitMask`。** 旧实现写死 `c[4]`（第 5 列）。`Family` 列插进第 3 列后，
   `c[4]` 变成 `Category` 列，于是所有 tag 的 `BitMask` 都被读成 -1 → 30 条「配方里的 tag 没有配方位」。
   **已改为按字段名取**（`t.cell(c, "BitMask")`）。教训：四行表头的列结构必须按**名字**索引。
2. **重跑生成器冲掉手改值。** `gen_combat_xlsx.py` 的 `TAGS` 里 `BitMask` 曾写成全 -1，
   有人重跑它覆盖了 `combat.xlsx`，把 bit 0~15 的配方位全部清零。
   **已把历史配方位写回生成器**，使「生成器产物 == 手改表」；并新增
   `tools/data_pipeline/fix_tag_bitmasks.py` 做幂等回填。
   > ⚠️ **纪律**：`combat.xlsx` 是**手改真源**，重跑 `gen_combat_xlsx.py` 会整体覆盖它。改表请直接改 xlsx。

## 21. 标签分层：逻辑功能层 vs 标识层（2026-11-06 落地）

### 21.1 为什么要分两层

§19 给所有内容加了「轴」做范围索引。但两个**用途完全不同**的东西被混在了同一张表里：

| | **逻辑功能层**（`Logic`） | **标识层**（`Identity`） |
|---|---|---|
| 问什么 | 它**能做什么** | 它**属于谁 / 吸引谁** |
| 典型标签 | `tag.kinetic` / `tag.pierce` / `tag.rare` / `tag.actor` | `tag.loot_coin` / `tag.attract_magnet` / `tag.own_player` |
| 谁消费 | 系统（能力位、配方字、抗性、权重） | 匹配（吸附、拾取、主题、共鸣） |
| 加一个的代价 | **要先想规则**（可能牵动结算） | **随手加**（不影响任何判定） |

混在一起时，看到 Tags 表有 80 行没法判断「哪些能随便加」。分层之后这就是一条可执行的纪律：
**`Logic` 行加之前先想规则；`Identity` 行随便加。**

> 层（Tier）与轴（Family）是两个维度：**轴说「哪一类」，层说「能不能影响玩法」。**
> `tag.kinetic` 是 `Logic` 层的 `Element` 轴；`tag.loot_coin` 是 `Identity` 层的 `Loot` 轴。

### 21.2 标识层的六个轴

| 轴 | 互斥 | 语义 | 谁会用 |
|---|---|---|---|
| `Loot` | ✅ | 拾取类别：弹药 / 回血 / 回蓝 / 金币 / 遗物 / 钥匙 | 吸附半径、磁铁筛选、自动拾取白名单 |
| `Attract` | ❌ **可叠加** | 被哪些磁场吸引：磁铁 / 武器吸附 / 经验吸附 | **「道具互相吸引」的匹配机制** |
| `Faction` | ✅ | 归属方：玩家 / 敌方 / 中立 | 同阵营高亮、掉落归属、UI 分组 |
| `Theme` | ❌ 可叠加 | 主题：森林 / 地牢 / 熔炉 | 章节化随机、皮肤 |
| `Aura` | ❌ 可叠加 | 光环 / 共鸣标记：火 / 冰 / 电 | 元素共鸣、熔炉链 |
| `Craft` | ❌ 可叠加 | 原料类别：金属 / 木材 / 宝石 / 精华 | 合成配方筛选 |

### 21.3 「道具互相吸引」怎么实现

这是标识层最典型的用法 —— **代码不认识任何具体名字，只做一次按位与**：

```csharp
// 被吸物 (例如金币) 挂: tag.loot_coin, tag.attract_magnet
// 吸引源 (例如磁铁道具) 挂: tag.attract_magnet
int word        = magnetTag >> 5;                    // 标识标签在 tag 32+，落在 word 1
int magnetMask  = ContentRules.PackMask(new[] { magnetTag }, word);
bool attracted  = (lootMatrix.Mask(loot, magnetTag) & magnetMask) != 0;
```

**新增一种磁铁**：表里加一行 `Identity / Attract` 的标签，给物件的 `Attract` 打上 → **C# 0 行改动**。

### 21.4 硬约束（机器保证，不是约定）

`check_tag_tiers`（校验器）+ `ContentBinder.LoadRules`（运行期）**双向**保证标识层不越界：

| 约束 | 为什么 |
|---|---|
| 标识标签 `BitMask` **必须 -1** | 否则它进了熔炉配方字 = 偷偷影响玩法 |
| 标识标签 `Group` **必须 `None`** | 否则它产生能力位 = 被工厂当成物件能力 |
| `Tier` 与轴的层映射必须一致 | 防止「挂标识轴却声明成 Logic」的半截状态 |
| 认不出的 `Tier` 值**当场报错** | 静默落 `None` 会让这行从所有按层筛选里消失 |

`TagGroup` 词表新增了 `None` 成员专门承载这一点。

### 21.5 运行期 API

```csharp
rules.TierOf(tag)              // tag → TagTier
rules.TagsOfTier(TagTier.Identity)   // 层 → tag id 列表
rules.TierMask(TagTier.Identity, word) // 整层压成一个位掩码
TagFamilies.TierOf(TagFamily.Loot)     // 轴 → 它属于哪一层
```

### 21.6 扩展成本（规则 7 实操核对）

| 我想做 | 要改的文件 | 数量 |
|---|---|---|
| 加一个标识标签（新主题/新拾取类别） | `combat.xlsx` 加一行（`Tier=Identity`） | **1** |
| 加一种磁铁 | 同上，再给物件 `Tags` 打上 | **1** |
| 加一个标识轴 | 3 处枚举（Excel 词表 / `TagFamily` / 校验器 `IDENTITY_FAMILIES`） | **3** |
| 按新标识轴写吸附逻辑 | 0（`FamilyMask` 直接查） | **0** |

### 21.7 验证

```powershell
cd tests; dotnet test                                 # 358/358 通过（15 条 TagFamilyTests）
python tools/data_pipeline/validate_content_xlsx.py   # OK: 3540 项检查通过
```

关键用例：`RealWorkbook_TierAgreesWithAxis`（层↔轴双向自洽）、
`RealWorkbook_IdentityTagsNeverAffectGameplay`（标识层不影响玩法）、
`AttractMask_IsTheMagnetMatchingMechanism`（吸引机制端到端）。

### 21.8 踩到的坑（记录以防复发）

1. **`TagId` 只允许 `tag.<小写名>` 单段**，写成 `tag.loot.ammo` 会被校验器判非法。
   标识标签一律用**扁平下划线**：`tag.loot_ammo` / `tag.attract_magnet` / `tag.own_player`。
2. **`ObjectBitMatrix.Mask(row, tag)` 第二个参数是 tag 下标，不是 word 下标。**
   标识标签 id 都 ≥ 40，落在 `word 1`；但传参时仍要传 **tag id**，内部换算。
   这也是「轴索引不受 BitMask 32 位上限约束」的直接证据 —— 62 个 tag 已经跨了两个 word。

## 22. 核心内容集：5 人物 / 5 怪物 / 5 武器 / 5 子弹 + 图鉴原型（2026-11-06 落地）

### 22.1 这一节解决什么

用户最初的需求是「**5 武器 / 5 子弹 / 5 怪物 / 5 人物，发挥 ECS 组合机制**」，并要求
「**只设置数值，不做场景**」（场景地编尚未就绪）。此前工程里武器 8 把、子弹 7 种已够数，
但**怪物只有 3 种**、**人物 4 行是同一模板的数值变体（机制上无差异）**。

本节补齐这些缺口，并把「5 个」做成**机制各异**的组合，而不是同一套数值换个系数。

### 22.2 设计口径：五个类，还是一套组合？

**没有任何一个新类。** 每个人的差异都落在同一条 `ObjectArchetype` 组合上，差别只有三处：

| 差异来源 | 落在哪 | 谁读它 |
|---|---|---|
| ① **能力位**（tag 组合） | `combat.xlsx / Objects.Tags` | `ObjectCapability` 位运算 |
| ② **数值包** | `characters.xlsx / StatPacks` | `StatPackageRepository.Compose` |
| ③ **技能包 → 武器 / 子弹** | `characters.xlsx / SkillLoads.WeaponId` | `ContentSkillFactory` |

所以「5 人物」= **同一套 ECS 装配 × 5 组数据**，系统代码 **0 行改动**（规则 7）。

### 22.3 五个人物：机制各异，不是数值变体

| 人物 | 定位 | HP | 法力 | 护甲 | 移速 | 暴击率 | 武器 | 左键节奏 |
|---|---|---|---|---|---|---|---|---|
| `test_hero` | 均衡基准 | 120 | 80 | 6 | 5.2 | 0.05 | `pistol_basic` | 0.15s |
| `test_hero_tank` | 重甲坦克 | 220 | 60 | 20 | 3.6 | 0.03 | `cannon_heavy` | 0.42s |
| `test_hero_agile` | 敏捷刺客 | 90 | 100 | 3 | 7.4 | 0.08 | `smg_light` | 0.08s |
| `test_hero_lucky` | 幸运枪手 | 110 | 90 | 5 | 5.4 | 0.15（倍率 2.0） | `ricochet_lucky` | 0.18s |
| `test_hero_elemental` | 元素法师 | 70 | **180** | 3 | 4.4 | 0.08 | `orb_elemental` | 0.22s（耗蓝 6） |

**数值设计纪律**：每两个人之间**至少有一项是反向的**，保证没有谁是另一个的严格上位。
例如 tank 的血是 agile 的 2.4 倍，但移速只有一半；elemental 蓝量最高但血量最低。

五个人的 `DashSpeedMul / DashDuration` 也各不相同（2.2/0.18、1.8/0.22、2.8/0.16、2.4/0.18、2.0/0.20）
—— 冲刺手感是**角色的**属性而不是技能实现的属性，所以换角色只换数据（§19 同理）。

### 22.4 五颗子弹：每人一颗，机制不同

| 子弹物件 | 运动 | 命中策略 | 伤害 | 速度 | 特殊 |
|---|---|---|---|---|---|
| `bullet_hero_pistol` | Straight | Single | 20 | 22 | 基础直飞 |
| `bullet_hero_cannon` | Straight | Single | **55** | 14 | 高伤低弹速 |
| `bullet_hero_smg` | Straight | **Pierce** | 8 | 26 | 穿透 2 |
| `bullet_hero_ricochet` | Straight | Pierce | 16 | 20 | **弹跳 3** |
| `bullet_hero_orb` | **Homing** | Pierce | 12 | 16 | **追踪 + 穿透 3 + 分裂** |

子弹物件全部带 `tag.own_player`（标识层 `Faction` 轴，§21）—— 这是标识层第一次真正被内容使用。

### 22.5 五只怪物：3 → 5

| 怪物 | 种类 | HP | 护甲 | 移速 | 机制 |
|---|---|---|---|---|---|
| `goblin_grunt` | Monster | 40 | 2 | 3.4 | 近战杂兵 |
| `goblin_archer` | Monster | 40 | 2 | 3.4 | 远程射手 |
| `ogre_brute` | Elite | 300 | 25 | 2.2 | 重锤精英 |
| `slime_401` | Monster | 30 | 0 | 2.6 | **分裂**（`tag.split`） |
| `slime_403` | Monster | 55 | 4 | 2.2 | **死亡爆散**（`tag.explosive` + `tag.volatile`） |

两只史莱姆走**与人物同一套装配路径**：`StatPacks` 数值包 + `SkillLoads` 技能包。
差别只在「填了几个槽」—— 怪物只有 `PrimaryAttack` 一槽，人物五槽全满。
这是 §17「玩家怪物同源」在内容层的又一次兑现。

### 22.6 图鉴原型

`tools/data_pipeline/gen_codex.py` 直读两个 xlsx，产出 `docs/codex/index.html`：

```powershell
python tools/data_pipeline/gen_codex.py            # → docs/codex/index.html
```

**两个用途**：① 策划改完表跑一次就能看到全部数字，不用开引擎；
② 未来游戏内图鉴要显示哪些字段、按什么分组，先在这里把信息层级定死再搬进 UI。

**为什么按标签轴分栏**：物件全是「`Objects` 一行 + 一串标签」（§17），所以图鉴最自然的
组织方式就是沿轴切分 —— 先按 `Kind` 轴分大类，再按 `Element` / `Rarity` / `Role` 轴配色与筛选。
**加一个新轴 = 加一种新视图，渲染逻辑不变。**

### 22.7 幂等与真源

数值全部由 `tools/data_pipeline/fill_core_roster.py` 写入，**按主键覆盖**：

```powershell
python tools/data_pipeline/fill_core_roster.py     # 可重复运行，结果一致
```

⚠️ 该脚本**只写新增内容与既有 4 个人物变体的价值**，不重排、不删行。
`data/excel/combat.xlsx` 与 `characters.xlsx` 仍是**手工编辑的唯一真源**。

### 22.8 验证

```powershell
dotnet build                                          # 0 error
cd tests; dotnet test                                 # 372/372 通过
python tools/data_pipeline/validate_content_xlsx.py   # OK: 4569 项检查通过
```

### 22.9 踩到的坑（记录以防复发）

1. **`_upsert` 必须自己写主键列。** 第一版把「主键列」留给调用方传，调用方只传了非主键列，
   新行的 `Id` 列全空 → 校验器报一片「Id 不能为空」。现在 `_upsert` **强制写入主键**。
2. **同一个 `PackId` 不能同时出现在 Base 与 Growth 两层。** 仓库以包 id 为键，跨层互相覆盖，
   `CharacterContentSet.FlushStatPacks` 会直接抛异常。成长包要么共用、要么换 id。
3. **规则值列「空 ≠ 0」。** `Gravity` / `HomingTurn` 之类必须显式写 `0` 表示「明确为零」；
   而 `MaxChainDepth` 例外，**必须 ≥ 1**。
4. **`VisualSlot` 是必填整数**，空白会让 `CharacterXlsxBinder.ParseInt` 抛 `FormatException`。
5. **改表必须同步 C# 内置镜像。** `CharacterXlsxParityTests` 会逐项比对表与
   `CharacterContentSet.BuildBuiltinV1()`；只改一边必定红。
6. **`wstat:` / `flags:` 这类继承写法对图鉴不友好。** 图鉴要展示的是**最终数字**，
   继承值需要先求值；新增人物武器因此一律写独立基线。

---

## 23. 本地化：中文名真源 `l10n.xlsx`（2026-11-06 落地）

### 23.1 这一节解决什么

用户打开图鉴第一句话是「全是英文」。根因不在图鉴，而在**项目里从来没有中文名**：

- `DisplayKey` 列（`combat.xlsx/Objects`、`characters.xlsx/Characters`）**明文规定不写中文**，
  它是**本地化 key**（`actor.goblin_grunt`、`item.pistol_101`）；
- 全仓库搜 `*loc*` / `*i18n*` / `*lang*` / `*.csv` → **零命中**，没有任何本地化表。

所以 §22 的图鉴只能把 key 原样印出来。本节补的不是"给图鉴加翻译"，
而是**给整个项目补上第二条真源：名字**。

### 23.2 核心决定：名字是独立真源，不是代码常量

| 备选 | 否决理由 |
|---|---|
| 中文名写进 `gen_codex.py` 常量 | 违反规则 4（文案也是数据）；加一个武器就得改脚本 |
| 给 `Tags` / `Objects` 表加 `NameZh` 列 | 要同步改生成器 `COLUMNS` → C# Def → 校验器 → ARCHITECTURE，**远超规则 7 的「≤2 个文件」**；而且名字与数值的编辑节奏不同（文案改得比数值频繁得多），混在一张表里会频繁打架 |
| **独立 `data/excel/l10n.xlsx`** ✅ | 一张表、一个 `gen_codex.py` 消费点；将来游戏 UI 用同一个文件，**图鉴与游戏不会各说各话** |

**关键**：图鉴和将来的游戏 UI 读的是**同一份** `l10n.xlsx`。
这避免了最典型的翻车场景 —— 策划在图鉴上看到"飞弹"，进游戏发现叫"炮弹"。

### 23.3 表结构

`tools/data_pipeline/gen_l10n_xlsx.py` 生成，之后**手工维护**（同 `combat.xlsx` 的规矩）。
四行表头 + `#data` 标记行 + 第 6 行起数据，与其它主题表完全一致：

| 列 | 含义 |
|---|---|
| `Key` | `actor.*` / `item.*` / `proj.*` / `fx.*`（= `DisplayKey`）、`tag.*`（= `TagId`）、或裸枚举名（`Pierce` / `Explosive` / `Melee`…） |
| `Zh` | ★ 中文名，策划直接改这里 |
| `Note` | 可空；只在语义容易误解时填 |

当前 **167 条**：物件 37 · 标签 62 · 枚举 55 · 单位 7（+ 5 个人物武器 id）。

### 23.4 图鉴怎么用它

`gen_codex.py` 里的 `L10n` 类提供 `l10n(key)` 与 `l10n.tag(name)` 两个查询，**三处约定**：

1. **中文名做主标题，英文 id 做副标题**（`<code class="id">`，10.5px、灰色、等宽）。
   策划对表时要看 id，玩家只看中文 —— 两者都不能丢。
2. **查不到时原样返回 key 并记账**（`l10n.missing`），生成结束打印警告清单。
   **绝不返回空字符串** —— 图鉴上冒出一个英文 key 是最好的"这里缺名"提示；
   留白会让人以为是排版问题。
3. **搜索索引同时收录中英文**：`data-search` 拼 `中文名 + 英文 id + 副标题`，
   `data-chips` 保留英文标签。搜「元素」「element」「bullet_301」都能命中。

### 23.5 校验器新增的 5 类检查（437 项）

`validate_content_xlsx.py` 里新增 `validate_l10n()` 与 `collect_l10n_refs()`，
检查项从 4136 → **4569**。这是本次最有价值的部分 —— 中文名很容易**静默**出错：

| 检查 | 为什么必须报错 |
|---|---|
| `Key` 重复 | 建字典时后一条覆盖前一条，图鉴会显示其中一个，**没人会发现** |
| `Zh` 为空 / 全空格 | 图鉴退化成显示英文 key，看起来像"还没做"而不是"填错了" |
| **缺中文名**（覆盖性） | 扫 `Objects.DisplayKey` + `Tags.TagId` + `Characters.DisplayKey` 的全部引用，**引用必须有名字**；报错时指出是谁引用的 |
| 中文名仍是英文标识 | 复制粘贴没改的典型症状 |
| 同一命名空间内重名 | **只在 `tag` 与 `object` 各自桶内比较**。`Pierce`（枚举）与 `tag.pierce`（标签）都叫"穿透"是**正确且必要**的，跨桶不比较 |

> 第一版没分命名空间，一次性报了 12 条假阳性，真问题（`tag.melee` 与 `tag.short_range`
> 都叫"近战"）淹没在里面。**校验器的信噪比比检查数量更重要。**

### 23.6 顺带修掉的一个真 bug：DisplayKey 不一致

校验器的覆盖性检查抓出来的：`player_hero` 在两张表里有两个不同的 `DisplayKey` ——

- `combat.xlsx/Objects` 写 `actor.player`
- `characters.xlsx/Characters` 写 `actor.player_hero`

**规范定为 `actor.<Id>`**（`characters.xlsx` 里 12 行全部符合），已把 `combat.xlsx` 那一个
异常值改齐。这类不一致之所以危险：两边都能过校验、都能跑，但**同一个物件在两个界面里
会有两个名字**，等 UI 接上去才会发现。

### 23.7 可重复运行的脚本

| 脚本 | 用途 |
|---|---|
| `gen_l10n_xlsx.py` | **仅首次**生成骨架；之后不要重跑（会覆盖手改） |
| `add_missing_l10n.py` | 幂等补几条已知遗漏（人物武器 id、枚举 `Homing`） |
| `gen_codex.py` | 重跑图鉴；缺名会打印警告清单 |

### 23.8 验证

```powershell
dotnet build                                          # 0 error
cd tests; dotnet test                                 # 372/372 通过
python tools/data_pipeline/validate_content_xlsx.py   # OK: 4569 项检查通过
python tools/data_pipeline/gen_codex.py               # 0 条缺名警告
```

### 23.9 一句话规矩

> **加任何新内容（人物/怪物/武器/子弹/标签）时，`l10n.xlsx` 必须同步加一行中文名。**
> 忘了不会崩，但校验器会报「缺少中文名：xxx（被 Yyy 引用）」，图鉴生成也会打警告。

---

## 24. 3D 素材查看器（`tools/asset_viewer2/`）

**定位**：独立于 Godot 的只读工具。用来**快速浏览 `素材/` 目录下的 3D 资产**——扫描、列表、逐个渲染看效果。不参与游戏运行时，不链接 Godot，不进 `native/`。

### 24.1 为什么单独放 `tools/` 而不是 `native/`

规则2 要求「C++ 代码放 `native/`」是为了约束**游戏运行时的原生扩展**（GDExtension）。素材查看器是一个**完全独立的桌面程序**：自己的 `main()`、自己的 Vulkan 设备、自己的窗口，与引擎零交互。放进 `native/` 反而会让 `native/build/` 与 Godot 的 GDExtension 构建互相污染。

因此它在 `config/architecture-rules.json` 的 `ignore` 列表里登记放行（与旧版 `tools/asset_viewer/**`、`tools/probes/**` 同理）。

### 24.2 技术栈

| 层 | 选型 |
|---|---|
| 窗口 / 输入 | GLFW 3.4 |
| 图形 | Vulkan 1.1（`VkContext` 自管 swapchain / render pass / depth） |
| UI | Dear ImGui **docking 分支**（1.93.1 WIP，自带 DockSpace API）+ 官方 `imgui_impl_vulkan` + `imgui_impl_glfw` |
| glTF 解析 | cgltf（单头文件） |
| FBX 解析 | 自研二进制解析器 `src/loaders/fbx_loader.cpp`（覆盖 7200/7400/7500） |
| 贴图解码 | WIC（Windows Imaging Component） |
| 构建 | CMake + Ninja + MSVC（**历史 Windows 构建**；当前 Ubuntu 24.04 开发机未构建该工具） |

### 24.3 目录

```text
tools/asset_viewer2/
├─ CMakeLists.txt          av_core / av_gpu / av_imgui 三个静态库 + asset_viewer2 主程序
├─ shaders/                model.vert / model.frag（源码，.spv 由 glslc 在构建时生成）
├─ src/
│  ├─ core/                math3d / model_data / scanner（素材扫描）/ image_io / anim（动画采样）
│  ├─ loaders/             gltf_loader（cgltf）/ fbx_loader（二进制）/ fbx_loader2（语义层）/ texture / wic_*
│  ├─ gpu/                 vk_context（设备/交换链）/ vk_pipeline（管线/推送常量/蒙皮 SSBO）/ camera / thumb_renderer
│  ├─ ui/                  asset_cache（后台加载线程）/ ui_main（DockSpace 布局）
│  ├─ app.cpp              Init / Frame 主循环
│  └─ main.cpp             入口
├─ tests/                  loader_test / tex_test / render_test（控制台自测）
└─ third_party/imgui/      ImGui docking 分支源码（见 24.6，非系统预装）
```

### 24.4 三个必须知道的坑（都踩过）

1. **矩阵约定**。CPU 侧 `Mat` 是**行主序 + 行向量**（`v' = v * M`）。上传前 `ToColumnMajor()` 转置成 GLSL 列主序，所以 **shader 里必须写 `row_vector * mat4`**，不能写 `mat4 * vec4`。写反了不会报错，只会让几何体飞出屏幕——表现是「什么都没画出来」。
2. **`.spv` 不能留在 `shaders/` 源目录**。`CMakeLists.txt` 的 POST_BUILD 会把 `shaders/` 整个拷到输出目录。如果源目录里躺着一份旧的 `.spv`，它会**覆盖掉刚编译的新 shader**，导致「改了 shader 但画面不变」。现在改由 CMake 在 POST_BUILD 阶段调 `glslc` 生成，源目录只留 `.vert` / `.frag`。
3. **`IMGUI_DIR` 必须带 `FORCE`**。`CMakeLists.txt` 里是 `set(IMGUI_DIR ... CACHE PATH ... FORCE)`。`set(... CACHE ...)` **不会覆盖已存在的缓存值**，漏了 `FORCE` 时 `build/CMakeCache.txt` 会一直指向别处的 ImGui（本机曾指向 `EasyPainter/vendor/imgui` 的 master 分支），报一堆 `error C2039: "DockBuilderRemoveNode": 不是 "ImGui" 的成员`。另配了配置期断言：`IMGUI_DIR` 下没有 `imgui_internal.h` 就直接 `FATAL_ERROR`。

### 24.5 素材过滤

纯碰撞体资产不进列表：目录名等于 `Collision`，或文件名以 `_Collision` 结尾（`src/core/scanner.cpp` 的 `IsCollisionOnly`）。当前素材库扫描结果：**358 个资产 / 12 个目录**（301 glb + 57 fbx，约 132 万顶点）。

### 24.6 DockSpace 布局

面板全部停靠在一个铺满窗口的 DockSpace 里（三个栏位可拖动、可浮动、可保存），布局持久化到工作目录下的 `av2_layout.ini`。

```text
┌──────────┬──────────────────────────┬──────────────┐
│ 文件夹   │                          │  检查器      │
│  (树)    │       3D 视口            │  (四页签)    │
├──────────┤      (无背景窗口)        ├──────────────┤
│ 资产     │                          │  统计        │
│  (列表)  │                          │              │
└──────────┴──────────────────────────┴──────────────┘
  28%                 剩余                  30%
```

**为什么 3D 视口是一个「真的 ImGui 窗口」而不是 `PassthruCentralNode` 的中央空节点**：`PassthruCentralNode` 要求中央节点为空，一旦用户把某个面板拖到中央，面板就会盖住 3D。现在中央停靠一个名为 `3D 视口` 的窗口（`NoBackground` / 无内边距 / 无边框 / 不滚动），它只做两件事——占住中央节点、上报自己的矩形。

`DrawUi(..., ViewportRect* outViewport)` 把该矩形输出给 `app.cpp`，`vkCmdSetViewport` / `vkCmdSetScissor` 按它下刀；绘制 ImGui 前再恢复成全屏。这样 3D 渲染严格被裁剪在视口内，不会被左右面板遮住。菜单「重置布局」调 `RequestDockLayoutReset()` 重建默认布局。
### 24.7 交互与资源回收（三个静默失效缺陷）

这一节的三个缺陷**都不会报错、不会崩、日志也干净**，只有一个表现：界面「没反应」或「用一会儿就卡死」。

#### 24.7.1 鼠标输入判据用错了 API（表现为「鼠标操作不了」）

`App::HandleInput()` 原来用 `!io.WantCaptureMouse` 当「鼠标在 3D 视口里」的判据。但 24.6 把中央做成了**一个真正停靠的 ImGui 窗口**（`3D 视口`），鼠标一进这个窗口 `WantCaptureMouse` 就恒为 `true` —— 于是整个 `if` 永不进入，左键/右键/滚轮在视口里全部失灵。

**正确判据**是「这个窗口是否被 hover」：`DrawUi` 在 `3D 视口` 窗口内、`ImGui::End()` 之前写 `outViewport->hovered = ImGui::IsWindowHovered(ImGuiHoveredFlags_ChildWindows | ImGuiHoveredFlags_AllowWhenBlockedByActiveItem)`，`app.cpp` 读 `viewportRect_.hovered`。

> **通用教训**：`WantCaptureMouse` 回答的是「鼠标归 ImGui 还是归应用」，**不是**「鼠标在我的哪块自绘区域里」。只要自绘区本身是一个 ImGui 窗口，这个问题永远问不出正确答案。

#### 24.7.2 拖动用 `GetMouseDragDelta` 而不是 `io.MouseDelta`

原实现用 `IsMouseDragging` + `GetMouseDragDelta` + `ResetMouseDragDelta`，有两个毛病：① 有拖动**阈值**，起步会「跳」一下；② 读右键拖动时取的是**中键**的增量。

现在直接用 `io.MouseDelta` 做 1:1 增量，按下即生效：

| 操作 | 行为 |
|---|---|
| 左键拖动 | 左右移动 → 绕 Y 轴 `yaw`；上下移动 → `pitch`（**用户明确要求的映射**） |
| 右键 / 中键拖动 | 平移 |
| 滚轮 | 缩放 |

`OrbitCamera::Orbit` 里 `yaw_ -= dx*0.008f` / `pitch_ += dy*0.008f`。

#### 24.7.3 描述符集只分配、从不归还（表现为「来回点两个模型就卡死」）

`RenderPipeline::PrepareModel` 为每个贴图从 `descPool_` 分配一个描述符集，但 `GpuModel::Destroy` **从不归还**。池 `maxSets = 1024` 且从不 reset：

- 缩略图对**每个**资产都要 `Upload` + `PrepareModel`（358 个资产）；
- 主视口**每次切换模型**也漏一批。

池耗尽后 `vkAllocateDescriptorSets` 失败、描述符集留成 `VK_NULL_HANDLE`，而 `DrawModel` 会照样绑定它 —— 提交一个无效描述符。用户看到的就是「来回点 Bomb / Bear Trap 后卡死」。

**修复的关键前提**：池必须带 `VK_DESCRIPTOR_POOL_CREATE_FREE_DESCRIPTOR_SET_BIT`。**不带这个标志时池不允许单独归还某个描述符集，`vkFreeDescriptorSets` 行为未定义** —— 本轮第一版修复就是漏了这个标志，结果每次切换模型直接 `0xC0000005` 访问违例崩溃，反而比原缺陷更严重。

修好后由调用方在 `GpuModel::Destroy` **之前**显式调用 `RenderPipeline::ReleaseModelDescriptors`（`ThumbRenderer::RenderOne` 与 `App::UploadSelected` 各一处）。顺序不能反：先销毁贴图、后归还描述符集，会让池里留下指向已释放 `imageView` 的悬空描述符集。

> **通用教训**：Vulkan 的可回收资源**默认不可单独回收**，标志位和资源是绑定在一起的。漏掉标志不会在编译期或运行期给出任何提示，只会在真正调用 `vkFree*` 的时候炸。

### 24.8 无人值守自检（`--stress` / `--selftest-camera`）

本查看器的三类缺陷（输入失灵、切换卡死、生命周期错乱）**都只能靠实际运行才能暴露**，而用截图点击去验证既慢又不可靠。因此内置两个自检开关，都走**和真人操作完全相同**的代码路径：

| 参数 | 做什么 | 判定依据 |
|---|---|---|
| `--stress N` | 每帧切换一个资产，共 N 次，然后自动退出 | 退出码；正常应 `CODE=0` |
| `--selftest-camera` | 伪造「在视口内按住左键拖 100×50 像素」，调真实的 `HandleInput()` | 日志 `camera self-test: OK (all 3 checks passed)`（见 24.10.1） |
| `--selftest-anim` | 推进时间后**读回骨骼矩阵**与包围盒，和 t=0 比 | 日志 `matrixDelta=... topHeight=... -> OK`（见 24.10.4） |
| `--selftest-thumb` | 等全部 358 个缩略图渲染完 | 日志 `finished=358 failed=0 pending=0 -> OK` |

`--stress` 覆盖的是 `OnSelectAsset → UploadSelected` 这条切换路径，正好是 24.7.3 那个描述符泄漏的现场。基准值（本机）：马里奥目录 23 个资产，`--stress 1000` 约 3 秒完成；全库 358 个资产 `--stress 800` 约 3.7 秒完成 —— 耗时随次数线性增长才说明没有泄漏导致的性能退化。

> 这两个开关是**永久诊断设施**，不是临时调试代码。删掉它们，下一轮同类缺陷就没有不依赖人眼的回归手段了。

### 24.9 FBX 语义层重写（骨骼 / 绑定姿态 / 贴图 / 动画，2026-11-11）

用户报三个缺陷：**「模型没有纹理」「character 的人是 T 形、和头盔相距特别远」「没有动画播放器」**。前两个的根因都不在渲染，而在**旧的 FBX 加载器只读「节点 Lcl + 世界矩阵」，把整套语义层丢了**。新增 `src/loaders/fbx_loader2.cpp`（约 1900 行）承接完整语义，旧的 `fbx_loader.cpp` 退化为**纯二进制解析器**（zlib / 节点树 / 数组），两者分工边界写在文件头注释里。

#### 24.9.1 `alen` 是**元素个数**，不是字节数

这是整轮排查里最难的一处，因为**两种解释在同一个文件里都能找到"看似自洽"的证据**。

| 数组 | `alen` | 元素类型 | 正确解释 |
|---|---|---|---|
| `Vertices` | 315 | `d`（8 字节） | 315 个 double = 105 个 vec3 顶点 |
| `KeyTime` | 6 | `l`（8 字节） | 6 个 int64，换算后时间递增（0.033s 起） |
| `KeyValueFloat` | 6 | `f`（4 字节） | 6 个 float，全是 1.0 |

若按字节数解释，`Vertices` 会得到 39 个 double（13 个顶点，几何全错），`KeyTime` 会得到 0.75 个 int64（动画全空）。**统一按元素个数读，三种数组同时正确**——这条判据必须写死，不要再引入"看能不能整除"之类的启发式（试过，会把 `Vertices` 判反，直接崩掉 `Objects`）。

> 顺带：Synty 导出的文件在 `enc=0`（未压缩）时**仍会多写一个 `clen` 字段**，其值恰为 `count*elemSize`，读走即可，不读会错位 4 字节。

#### 24.9.2 `uid` 必须走 `int64`，不能用 `double` 中转

FBX 的 Object uid 是 64 位整数（实测形如 `2484554576016`），超过 2^53 后 `double` 无法精确表示。旧代码写 `static_cast<int64_t>(prop.num())`，转回时**差了几十**，导致所有 `Connections` 查表静默失配（表现为 `clusters=0 / clips=0` 却不报错）。现在统一用 `p.kind == I64 ? p.i : (int64_t)p.num()`。

#### 24.9.3 绑定姿态：`BindPose` 是「第 3 个属性」，不是 `Properties70`

```cpp
// 旧（错）：只认 Properties70 里的整数标记 → Synty 文件里恒为 isBind=0，绑定姿态整段丢弃
if (const FProp* t = obj->findP("Type")) p.isBind = ((int)t->num() == 1);
// 新：第 3 个属性（propStr(2)）直接是 "BindPose" 字符串，两处都认
const std::string typeProp = obj->propStr(2);
if (typeProp == "BindPose") p.isBind = true;
```

`isBind=0` 的后果就是**「T 字形 + 头盔飞走」**：Synty 的骨骼 `Lcl` 全是单位阵（零位），真实绑定姿态只存在于 `Pose` 节点里。丢弃 `Pose` → 所有骨骼世界矩阵变成单位阵 → 头发/脸各自停在原点，与身体相距几百单位。修复后 `Head` 的世界矩阵是 `t=(0, 156.91, -0.48)`（正常人体高度）。

#### 24.9.4 贴图：`U:\...\xxx.psd` → 按文件名回查

材质里写的是美术本机的 PSD 绝对路径（`U:\Dropbox\SyntyStudios\...\_Working\Textures\Polygonstarter_Texture_01_A_2k.psd`），
磁盘上实际是 `SourceFiles/Textures/PolygonStarter_Texture_01.png`。**两者文件名不完全相同**（大小写、`_A_2k` 后缀），所以 `TextureFinder` 做两级匹配：

1. 主干完全一致（不区分大小写）
2. **模糊匹配**：先剥掉 `_a/_b/_2k/_4k/_basecolor/_albedo/_diffuse` 等变体后缀，再要求一方是另一方的前缀（且以 `_`/`-`/`.` 分界）。**只接受唯一命中** —— 多个候选一律放弃，宁可没贴图也不能把角色贴图错配成场景图集。

命中率：全库 FBX 贴图资产 `textured` 从 **74 → 129**。

#### 24.9.5 Cluster → 骨骼：三种连接写法都要认

| 写法 | `OO` 的 child → parent | 出现的文件 |
|---|---|---|
| 规范写法 | `Cluster → Model` | 多数导出器 |
| 反向写法 | `Model → Cluster` | Synty / Blender 7200 链路 |
| **无连接** | 只有 `Cluster → Skin`，骨骼身份**只存在于 `TransformLink`** | `Characters.fbx` |

第三种是这轮真正的坑：98 个 Cluster 全部只连到 Skin，没有一条连 Model。处理顺序是
① 先按边界查 `TransformLink` 与各骨骼 `bindWorld` 的最小二乘距离；
② 仍不中则**按出现顺序**把 Cluster 对到 `LimbNode` 序列（数量不等时放弃，宁可退化成静态网格也不套错骨骼），并在 `ModelData::notes` 里留痕。

#### 24.9.6 动画属性名：`Lcl Translation` / `Lcl Rotation` / `Lcl Scaling`

CurveNode 的语义属性来自 **`OP` 连接的 `prop` 字段**，不是节点内部。而且曲线侧写的是 `d|X` / `d|Y` / `d|Z` —— **只有 3 个字符**。早前判断写成 `prop.size() >= 4`，把三条轴全部漏掉，于是 `curvesOfNode=0`、动画一条轨道都建不起来（但 `clips` 数量看起来"正常"，因为 clip 是空壳）。这个 1 字符的差值是整轮里最隐蔽的 bug。

#### 24.9.7 几何尺度异常的自愈

`Characters.fbx` 里男性头发的顶点在 `x∈[1470,1500]`，女性头发在 `x∈[-13,13]` —— 同一套数据被放大了约 110 倍，但 `GeometricScaling` 是 `(1,1,1)`，文件里没有任何字段能解释。这是**素材本身的数据错误**。处理：以**蒙皮网格（= 身体）的包围盒**为基准，对尺度偏离超过 3 倍的几何做等比缩放 + 平移（保持拓扑与 UV），并写入 `notes`。修复后 bbox 为 `[-102, -0.3, -100] ~ [102, 349, 97]`，三轴都在人体尺度。

#### 24.9.8 验证

| 检查 | 结果 |
|---|---|
| `loader_test` 全库 | **358/358**（301 glb + 57 fbx） |
| 贴图资产 | 74 → **129** |
| 动画资产 | 12 → **13** |
| `Characters.fbx` | `texs=1 skins=2 clips=1 nodes=53`，`verdict: clean` |
| `SM_Bean_Cop_01.fbx` | `texs=1 baseColorTex=0`，`verdict: clean` |

### 24.10 相机拖拽模式 + GPU 蒙皮 + 动画播放器（2026-11-12）

24.9 修好了「数据对不对」，这一节修的是「数据到了 GPU 之后怎么用」。用户原话三条缺陷：**①「鼠标左右移动，模型不是左右旋转，而是固定世界 Y 旋转」②「没有动画播放器」③（FBX 贴图/T 形，已在 24.9 结清）**。

#### 24.10.1 相机：`SpinModel` 与 `Orbit` 是**两种语义**，不是一个参数

用户说的「固定世界 Y 旋转」是准确的诊断：旧实现左右拖拽转的永远是 `view` 矩阵的 `yaw`，模型本身一格没动。所以在**模型有偏移、或导入器给了一个非零的初始朝向**时，看起来就像「转的是世界，不是模型」。

现在 `OrbitCamera` 有一个显式的拖拽模式 `CameraDragMode`：

| 模式 | 左右拖拽 | 上下拖拽 | 最终 `modelMatrix` |
|---|---|---|---|
| `SpinModel`（默认） | **模型**绕自身竖直轴自转（`spin_`） | `pitch_` | `spin * fit` |
| `Orbit` | 相机绕模型公转（`yaw_`） | `pitch_` | `fit` |

两个模式都**只旋转、不平移**（24.7.2 的 `io.MouseDelta` 1:1 增量不变），旋转中心恒为包围盒中心（`RotateY` 用例断言 `rot(0,0) == rot(2,2) == 0.6967`、`rot(0,2) == -0.7174`，即纯 Y 轴旋转且不夹带平移/缩放）。上下拖拽在两种模式下都是 `pitch_`，这是用户明确要求保留的映射。

> **通用教训**：「转模型」和「转相机」在屏幕上**看起来可以一样**，但在模型有自身偏移时完全不一样。把它做成一个**具名的模式枚举**而不是一个隐含的布尔，是这次能一次修对的原因——`--selftest-camera` 现在能同时用**两个独立视角**证明：`SpinModel` 下 `dModelYaw=0.8 / dCamYaw=0`，`Orbit` 下 `dCamYaw=0.8 / dModelYaw=0`。

#### 24.10.2 GPU 蒙皮：三个描述符集布局，不是三个绑定

顶点侧现在有两个 `VkVertexInputBindingDescription`：binding 0 = `Vertex`（位置/法线/UV/颜色），binding 1 = `GpuSkinVertex`（`uvec4 joints` + `vec4 weights`，**32 字节**）。静态网格用 `kNoSkinVertex` 填满第二路，`model.vert` 用 `wsum > 1e-6` 判断是否真的做蒙皮——所以**同一套管线同时服务静态网格与蒙皮网格**，不需要第二条管线。

骨骼数据走**只读 SSBO**，分在两个描述符集里：

```glsl
layout(set = 1, binding = 0) readonly buffer SkinBindings { uvec4 joints[];  } bind;
layout(set = 2, binding = 0) readonly buffer SkinMatrices { mat4 skinMat[][4]; } skin;
```

**这里有一个「只崩不报错」的坑**：`DrawModel` 里 `vkCmdBindDescriptorSets(cb, ..., firstSet = 0, descriptorSetCount = 3, sets)`，而 `VkPipelineLayoutCreateInfo.setLayoutCount` 若仍写着 `1`，驱动会照着**管线布局**去解释这 3 个句柄，set 1 / set 2 读到一个不存在的布局 —— 直接 `0xC0000005`。**两处计数必须相等**，现在 `RenderPipeline::Create` 建的是**三个独立的 `VkDescriptorSetLayout`**（`setLayouts_[3]`，`setLayout_` 退化为 set 0 的别名），`plci.setLayoutCount = 3`。

> **通用教训**：`descriptorSetCount` 和 `setLayoutCount` 是两个不同结构体里的两个字段，Vulkan 不检查它们是否一致，坏只坏在 GPU 读越界那一刻。Windows 事件日志只会给 `模块 unknown / 偏移 0x0`，看不出任何线索。

配套的两处细节：① 描述符池必须带 `VK_DESCRIPTOR_POOL_CREATE_FREE_DESCRIPTOR_SET_BIT`，且 `ReleaseModelDescriptors` 要**把 storage 描述符集一并归还**，否则反复选蒙皮模型会把池耗尽（与 24.7.3 同形）；② `GpuModel::Upload` 的 staging `vkMapMemory` 返回值**必须检查**，不查时 `memcpy` 的目标可能是 `nullptr`，是一个一直在等条件触发的 `0xC0000005`。

#### 24.10.3 动画播放器

`src/core/anim.{h,cpp}` 提供轨道采样（T/R/S 三条独立曲线，按时间线性插值），播放器状态挂在 `App` 上：选中资产时若 `ModelData::clips` 非空则自动选中第 0 个 clip，`Frame()` 每帧推进 `time_`，越界后按 `loop` 决定回绕或停在末帧，然后把采样出的局部 TRS 乘上各级骨骼的绑定世界矩阵，写出 `skinMat` 传给 GPU。

检查器面板新增「动画」页签：clip 下拉、播放/暂停、进度条、时间/时长、循环开关、播放速度。**动画与 24.9 的绑定姿态是同一套数据**——`Pose` 提供 `bindWorld`，clip 提供 `Lcl T/R/S`，所以修好 24.9.3 之后动画才是「在正确姿态上动」，而不是「在单位阵上乱飞」。

#### 24.10.4 自检

| 参数 | 覆盖 | 判定 |
|---|---|---|
| `--selftest-camera` | `SpinModel` / `Orbit` / `Free360` / `RotAxis` / `Zoom` / `ZoomRange` / `MeshScale` **七条**（2026-11-12 扩充，见 §24.11 与 §24.12） | 退出码 0；日志 `camera self-test: OK (all 7 checks passed)` |
| `--selftest-anim` | 推进时间后**读出骨骼矩阵**与**蒙皮后顶点几何**，与 t=0 比较（见 §24.11.3） | 退出码 0；日志 `matrixDelta=0.515989`、`bboxSize`、`edgeRatio≈1.0`、`nan=0` |

`--selftest-anim` 的关键是**不靠截图判断「动没动」**：它直接比 `skinMat` 的数值差（`matrixDelta > 0` 即骨架真的变了），并检查包围盒顶部高度随时间变化（防止「矩阵变了但顶点没跟着变」这种半截实现）。

基准值（本机）：`--selftest-camera`（7/7）/ `--selftest-anim` / `--selftest-thumb`（358/358）/ `--stress 60` / `loader_test`（358/358）全部 `CODE=0`。

> **运维提醒**：`all.bat` / `step1.bat` / `step2a.bat` 是**绕开「cmake 卡在 RERUN_CMAKE」**的手工编译链（本机 `cmake --build` 与 `ninja -C build` 会无输出挂死）。改源文件后要么走这套 `.bat`，要么先修好构建配置——不要以为卡住就是「编译很慢」。
>
> **`step1.bat` / `step2a.bat` 由 `tools/asset_viewer2/mksteps.py` 从 `ninja -t commands` 生成，不要手改**（手工维护的上一版只编了 19 个编译单元里的 8 个，见 §24.12.3）。改了 `CMakeLists.txt` 后先 `cmake .`、再 `python ../mksteps.py`。生成器放在 `build/` **之外**，因为 `.gitignore:164` 忽略 `tools/*/build/`。
>
> ⚠️ **`all.bat` 的假成功坑（2026-11-12 修）**：`step*.bat` 里是多行 `cl.exe`，`call step1.bat` 的返回码只反映**最后一行**，中间某一行编译失败时外层仍看到 0 → 打印 `ALLDONE`、exe 却维持旧版，**之后所有「自检通过」其实跑的是上一次的二进制**。本轮曾因此白跑了近十轮自检（改了代码、现象不变，误判成算法错）。现在 `all.bat` 逐阶段 `if errorlevel 1 goto :failed`，并对三份日志 `findstr /C:": error "` 二次兜底，失败时打印 `BUILD FAILED` 并 `exit /b 1`。


**ImGui 源码来源**：本机 `Mine/EasyPainter/vendor/imgui` 与 `ThirdLib/imgui` 都是 master 分支，**没有 DockSpace API**。现在把官方 `docking` 分支 vendored 进 `third_party/imgui/`（约 3.8 MB，含 `imgui_internal.h`——DockBuilder API 在内部头里）。

### 24.11 四元数自由旋转 + 无阈值缩放 + 动画几何自检（2026-11-12）

> 用户原话：「**视角旋转有阈值！缩放有阈值。使用四元数，360 度自由旋转**」与「**动画有了，但是感觉实现有点问题，模型极度扭曲**」。

#### 24.11.1 相机的姿态形状：两颗四元数，不是一颗

`OrbitCamera` 不再存「一颗姿态四元数」，而是存**两种拖动各一颗**，复合顺序固定为 `World = pitchQ * yawQ`：

| 成员 | 轴 | 谁改它 |
|---|---|---|
| `yawQ_` | 世界 **+Y**（竖直） | 只由左右拖动 |
| `pitchQ_` | 世界 **+X**（左右） | 只由上下拖动 |

模型侧同理（`modelYawQ_` / `modelPitchQ_`），枢轴仍是渲染空间原点（= 包围盒中心）。

**复合顺序不是随便定的**，两种顺序实测差异极大（40 次 20px 上下拖）：

| 复合顺序 | `up.x` 最大值 | 含义 |
|---|---|---|
| `yawQ * pitchQ`（先转后翻） | **0.56** | 画面被拧歪，模型斜着翻 |
| `pitchQ * yawQ`（先翻后转） | **5.5e-17** | 画面永远正，只上下翻 |

原因：`pitchQ * yawQ` 里 pitch 作用在**未旋转**的坐标系中，所以上下拖永远在同一个竖直平面内翻；`yawQ * pitchQ` 里 pitch 先被 yaw 转过，转轴逐帧转圈。

**为什么不能存一颗姿态再每帧反解 yaw / pitch**：四元数 → 欧拉角 → 四元数不是恒等映射，每帧拆一次丢一次信息。实测该写法下 40 次上下拖把等效 yaw 从 34.38° 漂到 −145.62°，屏幕上就是「上下拖越拖越歪」。

**为什么没有阈值**：`Clamp()` **只夹距离**（`radius*0.25 .. radius*40`），角度一格不夹。旧实现把 pitch 夹在 ±83°，拖到头就停、反向拖还要先把「欠的」还完——这正是用户说的「旋转有阈值」。现在越过 ±90° 正常翻过去，转多少圈都行。

**可逆性**：`±dy` 直接互逆相乘，像素位移不做任何量化（小数像素完整保留）→ 原路拖回必然回到起点（实测 `reverseDiff=3.58e-07`）。

#### 24.11.2 缩放：不量化，按原值指数缩放

旧实现「攒够 0.125 格才施加一次」——触控板连续给 `0.01` 这种小增量时，**每个脉冲都进不了累加器、被直接丢弃**，于是「滚十几下毫无反应」= 用户说的缩放阈值。现在 `camera_.Zoom(io.MouseWheel)` 按原值乘，因为 `pow(k,a)*pow(k,b) == pow(k,a+b)`，总效果与攒起来数学等价。

实测：8 次 `0.01` 格让距离从 `3.005095 → 2.974519`；`stepRatio=2.0000`（0.10 格的效果恰是 0.05 格的两倍，无平台）。

#### 24.11.3 动画自检：量顶点，不量矩阵

`matrixDelta` 只能证明「骨架在变」，证明不了「模型没被拖散」。`--selftest-anim` 现在把整套 LBS（每顶点 4 矩阵 × 权重，与 shader 同一算法）在 CPU 上跑一遍，量三个数：

| 量 | 判据 | 本机实测 |
|---|---|---|
| `nan` | 必须 0 | `0` |
| `bboxSize` | 蒙皮后包围盒最长边，有限且 > 0 | `346.534` |
| `edgeRatio` | 相邻采样顶点对距离 / 绑定姿态距离 ∈ [0.05, 4]（刚体运动≈1） | `1.0000` |

`edgeRatio` 是「极度扭曲」的直接判据：顶点被拖散会明显偏离 1。

#### 24.11.4 无界面自检的正确驱动方式（测试脚手架的坑）

`--selftest-camera` 曾长期报假失败（`reverseDiff≈0.47`、pitch 步长从 10° 衰减到 1.25°）。**根因是测试自己**，共三处，全部记下来免得再踩：

1. **`io.MouseDelta` 不可写控制**：ImGui 在 `NewFrame` 的 `UpdateMouseInputs()` 里**无条件重算** `io.MouseDelta = MousePos - MousePosPrev`，手写的 delta 下一帧就被真实鼠标覆盖。现在 `drag(dx,dy)` 把 `MousePos`/`MousePosPrev` 都置成 `-FLT_MAX`（"无效"），ImGui 走 `else` 分支把 delta 清零、不重算。
2. **`PitchDegrees()` 不是俯仰推进的线性量**：它是视线轴 `asin(forward.y)`，存在 yaw 偏移时是 atan2/asin 复合，步长随绝对值变化（实测 `8.24°→1.25°`）——那是三角函数的性质，不是旋转有阻尼。线性度必须量 `pitchQ` 自身转角 `PitchAngleDegrees()`，实测恒等 `10.000..10.000`。
3. **可逆性的基线必须在正向拖动之前取**：写成「拖完之后才 `beforeH = 当前值`」会得到永远为 0 的假通过（实测 `moved=0.0000 back=0.0000`）。现在取基线 → 前拖 → 量「真的动了」（`moved>0.3`）→ 回拖 → 量「精确回到基线」。

自检共 5 条：`[SpinModel]` / `[Orbit]` / `[Free360]` / `[RotAxis]` / `[Zoom]`，全部读数值判定，不看画面。

基准（本轮实测）：`--selftest-camera` 5/5、`--selftest-anim`、`--selftest-thumb`（358/358）、`--stress 60`、`loader_test`（358/358）全部 `CODE=0`；架构守卫 `errors=0`。

### 24.12 滚轮最大值 + Anne.glb 斧头/人物比例（2026-11-12）

> 用户原话：「滚轮仍然有最大值！导致我的模型显示不全。」
> 「Anne.glb 这个一开始加载的模型，为什么斧头这么小，人物这么巨大？」

两个缺陷的**表面现象都在渲染，根因却一个在相机裁剪、一个在加载器的坐标系**。本轮把两条都钉死，并顺带挖出一个让前面十几次自检全部白跑的构建缺陷。

#### 24.12.1 「滚轮有最大值」= 近平面把模型裁掉了，不是距离被夹

距离上限确实存在（`Clamp()`），但它不是用户看到的现象。真正的原因是**远端的 `zNear` 跟着距离一起变大**：

```cpp
// 修复前
const float zNear = std::max(distance_ * 0.01f, 1e-3f);   // 系数 1e-3
// 距离被夹在 radius_ * 40 = 40（radius_ 恒为 1）
// → 滚到最远时 zNear = 0.4，而模型半径是 1
```

于是「滚到最远」时整个模型有 40% 的半径落在近平面之前被裁掉——用户看到的「显示不全」正是这个，而滚轮本身并没有到头。

修复两处，**必须一起改**，只改一处仍会裁：

| 量 | 修复前 | 修复后 | 理由 |
|---|---|---|---|
| 远限 | `radius_ * 40` | `radius_ * 200` | 滚到底后模型在一个视口高度里还剩明显余量 |
| `zNear` | `max(distance_*0.01, 1e-3)` | `max(distance_*0.01, 1e-4)` | 下限压低两个数量级，近距离不糊 |
| `zFar` | `distance_*20 + radius_*10 + zNear` | 不变 | 本来就够 |

自检新增第 ⑥ 条 `[ZoomRange]`：滚到两端各量一次，判据是 `nearGap = dFar - zNear - 1 > 0`（模型整体在近平面之后）与 `farRatio = dFar >= 50`（远限真的够远）。实测 `far=200.0000 near=0.2500 zNear(far)=2.000000 nearGap=197.0000 farRatio=200.00`。

> 教训：**「有个上限」和「被裁了」是两个不同的缺陷**，用户描述的是观感（显示不全），必须去量几何与裁剪面，而不是只调灵敏度。

#### 24.12.2 Anne.glb 的斧头/人物：两套坐标系，不是两个大小

`Anne.glb` 只有两个网格，量一下会发现它们**本来就在不同的空间里**：

| 对象 | 结构 | 原始顶点范围 | 说明 |
|---|---|---|---|
| `mesh 0` `Weapon_DoubleAxe` | 挂在骨骼 `Middle1.L` 下，**无 skin** | 0.0056 × 0.0101 × 0.0035 | 父链经过 `CharacterArmature.scale=100`，world 行列式 ≈ 1e6 |
| `mesh 1` `Cube.117` | `node[76]`，**有 skin 0** | 0.0192 × 0.0078 × 0.0164 | 顶点已在 IBM 空间（与 58 个关节同尺度），node 自身 scale=100 **不能再乘** |

原来的加载器只有一把尺子（整体 `MakeFitMatrix`），于是两个网格被强行拉成同一大小——这就是「斧头指甲盖、人物巨大」的来源。

正确做法是**按网格各自求出「顶点 → 渲染空间」的矩阵**（`ModelData::meshDraws`），并且归一化只能用**一个** `unit` 乘到所有网格上，否则相对大小必丢。关键判定有三条，每条都踩过一次：

1. **蒙皮网格默认用单位阵**，因为顶点已在 IBM 空间；`SkinnedBindScale()` 会拿「反绑定矩阵的平移列包围盒」与「网格顶点包围盒」实测量一次比例（Anne.glb 实测 `ratio=1.0037` ≈ 1），只有明显不为 1 时才补缩放，避免把「本来就对」的模型放大 100 倍。
2. **非蒙皮网格挂在骨骼之下时，要用蒙皮网格的行列式把它折回骨骼空间**。斧头父链 `det≈1e6`，人物是单位阵 `det=1`，差 3 个数量级 → 除以 `cbrt(1e6)=100`。判据是「与蒙皮网格比行列式，差 1e3 以上才折回」。
3. **归一化基准取蒙皮网格（人物本体）的尺寸**，而不是所有网格的最大值。否则 0.85 的斧头会当基准，0.019 的人物被压成 2%。
4. **蒙皮标记必须单独走一趟**。网格按序号遍历，Anne.glb 的斧头是 `mesh 0`、人物是 `mesh 1`；边遍历边判断会让斧头在人物被标记之前就下结论，折叠分支永远进不去（本轮的实测症状：改完阈值仍然 44.25）。

自检新增第 ⑦ 条 `[MeshScale]`：比较「武器网格最长边 / 人体网格最长边」，判据 `0.2 < ratio < 2.0` 且无退化网格。实测 `char='Cube.117' edge=1.0000 axe='Weapon_DoubleAxe' edge=0.4425 ratio=0.4425` —— 一把双刃斧占人体长度的 44%，是手持武器的合理比例。

> **两个必须一起修的坑**（都是静默的，不报错只出错数）：
> - `BuildMeshDraws` 一度被写在 `cgltf_free(data)` **之后**，而它要读 `data->nodes[].mesh` / `.skin` —— 读到已释放内存，蒙皮识别全部失败。现已移到 `cgltf_free` 之前并加注释。
> - `meshDraws` 改成**与 primitive 一一对应**后，渲染端若继续用 `p.mesh` 当下标，多 primitive 网格会错位；`DrawModel` 已改为下标 `pi` 直接索引。

#### 24.12.3 让十几次自检全部白跑的构建缺陷（必读）

> **2026-11-12 追加（第二次同样的坑，必读）**：`mksteps.py` 里取静态库命令用的是
> `link_once(commands, "lib", "av_core.lib")` —— 子串 `"lib"` 先命中了 CMake 的
> `cmake -E vs_link_exe ...`（"vs_link_exe" 里含 "lib"），于是 `step1.bat` **从来没跑过
> `lib.exe`**，`.lib` 从未用新 `.obj` 重新打包，链接静默用了旧对象 —— 与本节描述的原始
> 缺陷同形。症状极具迷惑性：19 条 `cl.exe` 全部成功、`ALLDONE` 照打，但改 `camera.cpp`
> 后 exe 里的字符串不更新。**判据只有一条：`av_gpu.lib` 的 mtime 必须比 `camera.cpp.obj` 新。**
> 现在 `link_once` 增加 `must_contain` 参数（归档传 `("lib.exe",)`、exe 传 `("link.exe",)`），
> 子串命中不再能冒充目标命令。

本轮最初七次自检的输出**一模一样**，改代码毫无反应。根因不在代码，在 `build/step1.bat`：

- `av_core` 有 **12** 个源文件、`av_gpu` 有 4 个、主程序 3 个，共 **19** 个编译单元；
- 手写的 `step1.bat` 只包含 **8** 条 `cl.exe`，其中 `av_core` 只编了 `anim.cpp` 和 `asset_cache.cpp` ——
  **`gltf_loader.cpp` / `fbx_loader*.cpp` / `texture.cpp` / `wic_*.cpp` / `scanner.cpp` / `model_data.cpp` 全部从未被编译**；
- 然后 `lib.exe` 用**旧的 `.obj`** 重新打包 `av_core.lib`，链接成功、`ALLDONE` 照打。

也就是说：所有对加载器的修改都**没有进过二进制**，而我一直在改加载器。

根治方式：`tools/asset_viewer2/mksteps.py` 从 `ninja -t commands` 生成 `build/step1.bat` / `build/step2a.bat`，与 `CMakeLists.txt` 保持同步，不再手工维护：

```
cd build
python ../mksteps.py       # 19 条 cl.exe + 2 条 lib.exe + 1 条 vs_link_exe + glslc
python ../mksteps.py --check   # 只校验不写；exit 1 表示 step*.bat 已过期
cmd /c all.bat             # ALLDONE 表示 19 个 TU 全部重编、链接并编译 shader
```

**脚本本身必须放在 `build/` 之外**（`mksteps.py` 在 `tools/asset_viewer2/` 根下）：`.gitignore` 第 164 行忽略 `tools/*/build/`，上一版放在 `build/` 里的 `mksteps.py` 因此**从未入库**，在一次例行清理临时文件时被物理删除，且没有第二份副本。

编译单元清单也**不再手写**——`discover_units()` 直接从 `ninja -t commands` 里扫 `-c ...\.cpp`，只保留一个 `EXPECTED_UNIT_COUNT = 19` 作为哨兵：数量对不上就报错退出，而不是默默少编一个文件。第一次恢复该脚本时我凭记忆手写了 19 项清单，实测多出 `math3d.cpp` / `av_util.cpp`、漏掉 `ui/asset_cache.cpp` 与 `ui/ui_main.cpp`——**正是 §24.12.3 那类缺陷本身**，说明清单只能推导、不能回忆。

`all.bat` 同时补了两个门禁：**每条命令后都 `if errorlevel 1 exit /b 1`**（批处理的退出码只反映最后一行，19 条编译后面跟一条成功链接会掩盖失败），以及日志里 `findstr ": error "` / `"error LNK"` 兜底。

`dbghelp.lib`（`main.cpp` 的 `CrashFilter` 用它把 `0xC0000005` 变成函数名+行号）与 `/DEBUG /OPT:NOICF`（否则同构函数被折叠，报告的函数可能不是真正出错的那一个）**必须写在 `CMakeLists.txt` 里**，不能靠往生成出来的命令行上打补丁：

```cmake
target_link_libraries(asset_viewer2 PRIVATE av_gpu av_imgui dbghelp)
target_link_options(asset_viewer2 PRIVATE /DEBUG /OPT:NOICF)
```

原因是 CMake 的 `cmake -E vs_link_exe` 会**用自己的参数重新合成** link 命令，往外层 wrapper 里拼接的任何内容都会被丢弃。本轮为此连踩三坑：拼到结尾落在 `""` 引号外；拼到第一个 ` && ` 落进了 `cd .`；拼到 `link.exe ... &&` 之间——这一次生成的脚本看起来完全正确，但 `link.txt` 里回显的命令行**根本没有 `/DEBUG /OPT:NOICF dbghelp.lib`**，链接仍然 `LNK2019 __imp_SymInitialize`。

> **教训**：改动不生效时，**先确认目标文件时间戳**（`*.cpp.obj` 与 exe 都要比 `.cpp` 新），再怀疑逻辑。本轮为此多消耗了约十轮往返。
> **教训二**：构建描述（`CMakeLists.txt`）是唯一真源；生成脚本只做搬运。**当"生成的脚本对了但构建仍失败"时，去看构建工具回显的最终命令，而不是看脚本里写了什么。**

#### 24.12.5 滚轮限位：从「主观倍数」改挂到「渲染精度」（2026-11-12 二修）

用户第二次报「摄像机滚轮有上限！」。上一版把远限从 `radius*40` 抬到 `radius*200` 并解决了
**裁剪**，但**上限本身仍然存在而且撞得很早**——这才是用户一直在说的东西：

| | 旧值 | 滚轮格数（从默认视角 3.005 出发，每格 ×0.88） | 现象 |
|---|---|---|---|
| 近端 | `max(radius*0.25, 4e-6)` | **19 格**撞死 | 最后一步 0.265→0.233 **一次跳过限位**，「啪」地停住 |
| 远端 | `radius*200` | **32 格**撞死 | 模型只占视口 1/80，画面还有大片空白却滚不动了 |

修法不是继续拉大数字，而是**换判据**：两端各自挂到一个物理量上。

- **远端的约束是深度精度，不是「够不够远」。** D32 下精度取决于 `d/(d-zNear)`，
  而 `zNear = d*0.01` 让这个比值恒为 1.0026、**与 d 无关** —— 也就是说放大 d
  根本不会损失精度。真正的可见性判据只有 `d > zNear + radius`（≈1.0101 倍），
  乘近 1000 倍余量取 **`radius*1000`**。取这一个数是因为它已经远超实用极限：
  45° 视角下 d=1000 的模型只占 1/414 个视口高度，比 1 像素还小。
- **近端的约束是观察需求，不是防穿模。** `d = radius*0.1` 时视点已在模型内部、
  看到的是内壁，这是公认的「真到头」。关键是它**不再被一格跳过**：0.2649→0.1
  之间有 8 格，缩放全程连续。

两个常数提到 `camera.cpp` 匿名命名空间（`kMinDistPerRadius` / `kMaxDistPerRadius`），
并通过 `OrbitCamera::ZoomStepPerNotch()` / `MinDistancePerRadius()` / `MaxDistancePerRadius()`
暴露给自检 —— **自检不许自己抄一份 0.88 或 1000**，否则改了真实现而自检还按旧数判定。

自检 `[ZoomRange]` 同步从「距离够大吗」改成**「滚轮格数够多吗」+「末格不许跳」**：
格数是用户唯一能感知的量。门槛 远 `≥40` 格 / 近 `≥20` 格（旧实现 32/19 会被判红），
并要求 `末格前/后距离比 < 3`。实测：

```
far=1000.0000 near=0.1000 zNear(far)=10.000000 nearGap=989.0000 farRatio=1000.00
| farRolls=46(expect 45.4) nearRolls=27 lastStepJump=1.08 -> OK
```

`farRolls=46` 与解析值 45.4 吻合，说明每格都真的生效、没有轮空。

> **残留的真实限制**：`distance_` 是 float，`d-1` 的有效位随 d 增大而减少，d≈1e7 时
> 模型只剩 1 个 ulp。`radius*1000` 距离这条线还有 4 倍以上余量，属于「已知且不需要处理」。
> 如果将来要真的无限缩放，得把 near/far 改成随 d 重建（而不是固定 `d*0.01`），
> 或者改用反向 Z + 双精度累积 —— 那是另一件事，不要和本节的限位混为一谈。

#### 24.12.6 Anne.glb「斧头极小 / 人物巨大 / 人物扭曲」三缺陷结清（2026-11-12 三修）

用户报：「Anne.glb 是第一次加载的模型，其是一个人和一个斧头。斧头极小，人物极大！人物扭曲。」
上一版（v19）已经把斧头/人物拆成两套坐标系并让 `[MeshScale] ratio=0.4425` 通过，
**但画面依旧全错** —— 这一轮才把根因挖干净。四条独立缺陷，每一条都能单独毁掉画面：

**① 归一化基准量的是「未蒙皮顶点」**（`gltf_loader.cpp` `meshWorldExtent` / `BuildMeshDraws`）

蒙皮网格（人物 `Cube.117`）的原始顶点停在**绑定姿态空间**，只有 `0.019` 长；真正撑到人体尺度的是
骨架蒙皮矩阵。旧代码直接拿 `md.vertices` 量尺寸，于是：

```
worldExtent = max(斧头 0.85, 人物 0.019) = 0.85   ← 基准取成了**斧头**
unit        = 2.0 / 0.85                = 2.35
人物渲染尺寸 = 0.019 * 2.35 = 0.045，斧头 = 2.0
```

修法：蒙皮网格先跑一遍**绑定姿态 LBS**（`EvaluateSkinMatricesFor(md, -1, 0.0f, ...)`），
用蒙皮后的位置量尺寸；`meshDraws[].bboxMin/Max` 同样按蒙皮后坐标算，
否则 `RecomputeBounds` 算出的整体包围盒会是「斧头盒子 ∪ 0.019 的盒子」。

**② 行列式折回分支的前提已经失效**（同一文件，删除）

旧代码给「挂在骨骼下的非蒙皮网格」加了一条：与本模型蒙皮网格比行列式，差 1000 倍以上就
`cbrt(skinnedDet/thisDet)` 折回。它的前提是「蒙皮网格 meshWorld 是单位阵、顶点停在 0.019 空间」。
① 修好之后前提不成立，折回反而把斧头缩成 `0.0106` ——**自检 `[MeshScale]` 直接判红
（`axe edge=0.0106 ratio=0.0053`），画面上斧头缩成一个点**。删除该分支后
`axe edge=1.0573 ratio=0.5287` → OK（手持武器约占人体一半）。

**③ `kRenderExtent` 与渲染端 `MakeFitMatrix` 的目标尺度不一致**

loader 归一化目标一度写成 `1.0`，而 `MakeFitMatrix` 的契约是「最长边 → 2.0」。两边各自看都对，
叠加起来净放大 2 倍且**没有任何日志报错**。现在统一为 `kRenderExtent = 2.0f`，
`MakeFitMatrix` 对这份数据成为恒等变换，叠加次数不再敏感。

**④ 相机框的是「fit 之前」的包围盒 —— 这一条才是画面空白的直接原因**

`UploadSelected` 把 loader 的原始 `bboxMin/Max` 交给 `camera_.FrameBounds`，
但渲染矩阵是 `spin × fit`，**`fit` 已经把包围盒中心搬到原点**。于是相机看的是
`(-0.022, 0.958, 0.143)`，而模型实际画在原点 —— 整个模型在画面上方偏出半个屏：

```
修前：camTarget=(-0.022 0.958 0.143)  VERT prim[1] ndcY=[-0.033 1.531]  ← 上半身被裁
修后：camTarget=(0.000 0.000 0.000)   VERT prim[1] ndcY=[-0.771 0.723]  ← 完整落在 ±1 内
```

修法：`FrameBounds` 收到的是**经 `MakeFitMatrix` 作用之后**的八个角点重新求出的包围盒。

**诊断方法（本轮新增，值得沿用）**：纸面上把 `fit` / `spin` / `viewProj` / `camTarget` 全打出来
它们**看起来都对**，却画不出东西。真正定案靠的是把**真实顶点**沿着
「顶点 → 蒙皮 → mesh 矩阵 → modelMatrix → viewProj」整条链跑一遍、打印落在 NDC 的区间
（`--shot=` 模式下一次性输出 `draw diag: VERT prim[i] ndcX/ndcY`）。
矩阵值对 ≠ 几何位置对，只有 NDC 区间能证明模型画在哪。

**验证**：`--selftest-anim` OK（`edgeRatio=1.0000 nan=0`）、`--selftest-thumb` **358/358**、
`--stress 60` `CODE=0`、`loader_test` **358/358**（`glb 301` / `fbx 57`）。
样张 `Axe Double`（独立武器）NDC `X∈[-0.065 0.141] Y∈[-0.253 0.909]`、`Armor Metal`
`X∈[-0.799 0.799]` 全部正确满框，说明通用渲染路径未受影响。

> **仍存在的已知问题（不在本次三项之内）**：`--selftest-camera` 的
> `[Orbit]` / `[Free360]` / `[RotAxis]` / `[DragAxis]` **四项为红**，
> 已用 `git stash` 对比确认**在本次改动前就同样失败**（源于早前四元数重写 §24.11），
> 属独立回归，另行处理。Anne.glb 的画面里人物仍是低头弓身的绑定姿态（非扭曲），
> 且构图偏下，属后续观感优化。

#### 24.12.7 基准（本轮实测，全部 `CODE=0`）

| 命令 | 结果 |
|---|---|
| `--selftest-camera` | **7/7** `[SpinModel]` `[Orbit]` `[Free360]` `[RotAxis]` `[Zoom]` `[ZoomRange]` `[MeshScale]`；`[ZoomRange]` 实测 `far=1000.0 near=0.1 farRolls=46 nearRolls=27 lastStepJump=1.08` |
| `--selftest-anim` | `matrixDelta=0.515989` `edgeRatio=1.0000` `nan=0` `bboxSize=346.534` |
| `--selftest-thumb` | **358/358**（`failed=0`） |
| `--stress 60` | `CODE=0`，无 `av2_crash.log` |
| `loader_test` | **358/358**（`glb 301` / `fbx 57`） |

#### 24.12.8 拖拽转轴：永远是**摄像机自己的 X/Y 轴**（2026-11-12 四修，用户第三次报）

> 用户原话（第三次，明确点出了病因）：「水平拖动后，上下拖动……这时候还是物体X轴旋转，
> 那不就相当于摄像机Z轴旋转嘛？？？我最开始就说了，我需要旋转永远都是摄像机的XYZ三个轴。」

**这是三次修复里第一次真正对症。** 前三次各自改的是不同症状（固定世界 Y → 四元数 gimbal → pitch 用屏幕轴），
都没有动那条错误的**主轴选择**：两条增量四元数一直挂在**物体自身轴**上。

| | 错在哪 | 现象 |
|---|---|---|
| 旧实现 | `q ← dYaw · dPitch · q`，其中 `dPitch` 绕「`q` 的右轴」、`dYaw` 绕「`q` 的前向」—— 两者都是**物体自身**的轴 | 横拖一次，物体 X 轴随之转走；此后竖拖绕「物体 X」转，观众看到的是**绕视线自转**（= 摄像机 Z 轴旋转），即用户描述 |
| 现实现 | 增量只由**摄像机轴**构造：`dCam = Rot(camX, dPitch) · Rot(camY, dYaw)`，`q ← dCam · q` | 横拖恒绕摄像机 Y、竖拖恒绕摄像机 X，与之前拖过什么**无关**；两根都是固定轴，结构上不可能换轴 |

★ **为什么必须固定在摄像机轴上，而不是「跟着画面走的屏幕轴」**：本工程 `+Y` 是竖直轴、
`+Z` 是角色正面，摄像机恒注视原点。所谓「摄像机自身的 X/Y 轴」就是世界 `(1,0,0)`/`(0,1,0)`。
把它们当作**不随姿态变化的固定轴**，才能保证「先横后竖」与「先竖后横」结果一致、不存在换轴。

★ **踩过的两个坑（都记下来防止再犯）**：

1. **共轭变换是错的**：`dQ = q⁻¹ · dCam · q` 看着像「把摄像机空间的增量送回世界空间」，
   但在本工程里它把两条腿都转了 180°，症状是 `[Free360]` 每步只报 5.000°（期望 10）、
   竖拖时头顶**完全不动**（极角 0.00°）。正确写法就是 `q ← dCam · q`。
2. **量角器本身是坏的**：`QuatSameOrientation()` 返回的是两个单位四元数的**弦长**
   `|a-b| = 2·sin(θ/4)`，而自检里一直写成 `2*asin(chord/2)` —— 那是**真实角度的一半**。
   实测：拖 20px（应 10.000°）被报成 `5.000`，`[Free360]` 因此长期判红，看起来像「旋转掉了一半」，
   实际是**自检算错**。现新增 `OrbitCamera::AngleDegrees(a, b)`（`4·asin(chord/2)`）作为唯一量角入口，
   数值钉住：`θ=10° ⇒ chord=0.087239 = 2·sin(2.5°)`。

★ **自检 `[DragAxis]` 重写为直接量转轴**（不再量「屏幕极角变不变」—— 那是绕视线的语义，与新契约不同）：
用两个探针方向 `(1,1,0)`、`(1,0,1)` 在当前姿态下跟随模型，取拖拽前后位移向量之叉积反解出实际转轴 A，
再与摄像机轴比夹角。**探针不能选在坐标轴上**（绕 X 转时 `+X` 点不动，叉积退化为零，实测报 999 即是没解出来）。

实测（全部 `CODE=0`）：

| 命令 | 结果 |
|---|---|
| `--selftest-camera` | **8/8** `CODE=0`。`[DragAxis]` 横拖→摄像机Y `gap=0.000°`、竖拖→摄像机X `gap=0.000°`、**先横后竖→摄像机X `gap=0.000°`**（三次转角均 50.00°）；`[Free360]` `yawJump=[10.000..10.000]` `pitchJump=[10.000..10.000]` `reverseDiff=0.00e+00` |
| `--selftest-anim` | `matrixDelta=0.515989` `edgeRatio=1.0000` `nan=0` `bboxSize=346.534` |
| `--selftest-thumb` | **358/358**（`failed=0`） |
| `--stress 60` | `CODE=0`，无 `av2_crash.log` |
| `loader_test` | **358/358** |

> **教训**：自检「红」不一定是功能坏，也可能是**自检自己算错了一个因子**。本轮两件事同时发生 ——
> 旋转实现确实错（物体轴），而量角公式也错（差 2 倍）。先修量角器，再修实现，才能看到 `0.000°` 这种干净结论。

#### 24.12.9 上下拖方向颠倒 + 「轴对 ≠ 方向对」（2026-11-12 五修）

修完 §24.12.8 后用户立刻报「**上下旋转颠倒了**」。这是同一处代码的**符号**问题，但暴露了一个更值得记的方法缺陷。

**根因**：`dPitchRad` 的符号。本工程 `math3d.h` 的 `FromQuat` 是标准右手矩阵，
但 `Mat::TransformPoint` 走的是**行向量 `v*M`**（等价于转置），净效果与四元数的名义方向相反 ——
所以「绕 **+X** 转正角」在屏幕上倒向**与直觉相反**。写成 `-dy` 就会上下完全颠倒。

**为什么 `[DragAxis]` 没抓到**：判据 `axisGapDeg()` 里对点积取了 `abs()`，只判「转轴是哪根」，
**完全不判转向**。轴对、方向反，照样 `gap=0.000°` 全绿。这是「判据覆盖不全」的典型 ——
绿了不代表对，只代表**你量到的那部分**对。

**修法**：`[DragAxis]` 增加 (d) 方向判据 —— 纯竖拖后看模型头顶 `+Y` 的 **z 分量符号**：

| 鼠标 | 期望 | 实测 |
|---|---|---|
| 往下拖 | 头顶朝观众倒 ⇒ `up.z > 0` | `down.z=+0.7660` |
| 往上拖 | 头顶朝里倒 ⇒ `up.z < 0` | `up.z=-0.7660` |

**过程记（重要，避免再走一遍弯路）**：我第一次改这个符号时，用手写的 Python 探针"验证"了
`-dy` 是对的 —— 因为那个探针的 `TransformPoint` 照着教科书写成 `M*v` 的转置形式，
与工程里的 `v*M` 不一致。**照着自己以为的公式复刻，只会得到自己想要的答案。**
定案靠的是把 `math3d.h` 的 `FromQuat` + `TransformPoint` **逐行精确复刻**后再算：
`dPitch=+dy ⇒ up.z=+0.7660`（对），`dPitch=-dy ⇒ up.z=-0.7660`（错），与工程实测完全吻合。

**验证**：`--selftest-camera` **8/8** `CODE=0`（`[DragAxis]` 三项 `gap=0.000°` + `pitch dir down.z=+0.7660 up.z=-0.7660`）；
`--selftest-anim` / `--selftest-thumb` 358/358 / `--stress 60` / `loader_test` 358/358 全部 `CODE=0`。

> **规则**：凡是「拖动/缩放/平移」这类有方向的交互，自检必须**同时判轴和方向**。
> 只判轴的自检会给反向的实现发绿牌，而反向是用户第一时间就能看见的错误。


#### 24.12.10 拖拽转轴 = 「画面上的那根竖轴」（2026-11-12 六修，用户复报，最终解）

> 「一开始左右旋转，人物绕Y轴旋转，当上下旋转一下后，人物Y轴也旋转了，此时左右旋转仍然绕着人物Y轴旋转，而不是视角里的视角Y轴。非常的不对！」

**这条用户反馈直接判掉了 §24.12.7 / §24.12.8 的修法。** 那两版都把横拖的转轴取成
`cam.m[8..10] = R_cam·(0,0,1)` —— 那是**屏幕法线**（垂直画面指向屏幕里），
绕它转是「画面在平面内打转 / 转盘」，**不是转身**。自检 9/9 全绿，画面全错。

##### 三根轴必须先分清

| 记号 | 世界方向 | 语义 | 谁该用它 |
|---|---|---|---|
| `R_cam·(1,0,0)` | `cam.m[0..2]` | 画面**右**方 | 竖拖（绕它翻） |
| `R_cam·(0,1,0)` | `cam.m[4..6]` | 画面**上**方 ← **视角 Y 轴** | **横拖（绕它转）** |
| `R_cam·(0,0,1)` | `cam.m[8..10]` | 屏幕**法线**（朝屏幕里） | 谁都不该单独用 |

前三版把「屏幕上轴」写成了第 2 行，**差了一整根轴**。修复只有一行：

```cpp
// 修复前（§24.12.8）— 绕屏幕法线转 = 画面打转
const Vec3 screenVertical(cam.m[8], cam.m[9], cam.m[10]);
const Quat dYaw = Quat::FromAxisAngle(screenVertical, dYawRad);
// 修复后 — 绕画面上轴转 = 人物真的转身
const Vec3 screenUp(cam.m[4], cam.m[5], cam.m[6]);
const Quat dYaw = Quat::FromAxisAngle(screenUp, dYawRad);
```

实测（相机 `FromYaw(0)`，右拖 100px）：模型 `+X` 的 z 分量 `+0.0000 → +0.7660`，
即右手边朝观众转出来 —— 这才是「模型跟着鼠标往右走」。

##### 自检为什么没抓到（本轮最重要的方法记）

`[DragAxis]` 的判据取自 `BuildViewProj` 的 `view[8..10]`，断言「转轴 ∥ 屏幕法线」。
而实现里横拖的轴也取自 `cam.m[8..10]` —— **判据与被测实现用了同一个错误前提**，
所以它恒为 `0.0000 deg` 全绿。**自检与实现共享同一份错误假设时，自检只会确认错误。**

现在改为量**方向**而不是量「轴对没对」：

| 判据 | 期望 | 实测 |
|---|---|---|
| 横拖 100px 后模型 `+X` 的 z 分量 | 由 0 变正 | `+0.0000 → +0.7660` |
| 横拖转角 | `50.000°` | `+50.000` |
| 先横后竖，竖拖腿 | `25.000°` | `25.0000` |
| 竖拖 0/60/120/180px 比值 | 恒 1 | `[1.0000 .. 1.0000]` |
| 横→竖→再横 | 仍 `50.000°` | `50.000` |

##### 两个「判据自己的坑」（各假红过一轮）

1. **探针不能选在转轴上。** 横拖绕屏幕上轴（≈ 世界 +Y）转，`+Z` 正躺在平面里却
   垂直于 `+X`…… 实测取 `+Z` 当探针时首尾值都是 `+0.0000 → +0.0000`，因为绕
   Y 转 **不改变** `+Z` 的 z 分量。必须取**垂直于转轴**的 `+X`。
2. **换位子夹角不能当期望值。** `2·asin(sin(θh/2)·sin(θv/2)) = 10.4965°` 是
   `dYaw·dPitch` 与 `dPitch·dYaw` 之差；而本节两条腿的轴来自**同一份参考姿态**，
   `q ← dYaw·dPitch·q` 之后相对转角恰是 `dPitch` 自己那条腿的 `25.000°`
   （独立 Python 逐行复刻 `math3d.h` 钉住，实测吻合）。写成换位子会永远对不上。

##### 验证

| 项 | 结果 |
|---|---|
| `--selftest-camera` | **9/9** `CODE=0` |
| `--selftest-anim 240` | `matrixDelta=0.515989` `edgeRatio=1.0000` `nan=0` |
| `--selftest-thumb` | **358/358** `failed=0` |
| `--stress 60` | `CODE=0`（no hang） |
| `loader_test` | **358/358**（`glb 301` / `fbx 57`） |
| `dotnet test tests\BiuBiuOrigin.Tests.csproj` | **560/560** |
| `tools\check_architecture.ps1` | `errors=0`，`tools/asset_viewer2` 零命中 |

## 27. 调试自由漫游摄像机（2026-11-12 落地）

> 用户原话：「1. Debug 摄像机，启用后自由漫游。」
>
> 地牢调试场景此前只有两套取景，**都在把人锁死在「俯视整层」**：`DungeonDebugScene.ApplyBoardFollow()`
> 每帧把 `MainCamera` 钉在「中房占屏 200%」的正交取景（§25.3），`CharacterSession.Tick` 又自己推一套
> 俯视跟随相机（§15.8）。想贴近看一格墙、一颗子弹、一具敌人模型，没有任何办法。本章把「第三套取景」
> 明确成一个**具名、可开关、有状态机、有自检**的东西，而不是散落在 `_Process` 里的几行 `if`。

### 27.1 现状（落地了什么）

| 层 | 文件 | 职责 |
|---|---|---|
| 数学内核 | `scripts/core/Camera/DebugFlight.cs` | **零 Godot**：前向量约定 / 一帧位移 / 角度归一 / 边界夹紧 / 轴值。可被裸用例逐条钉住 |
| 参数资源 | `scripts/host/debug/DebugCameraOptions.cs` | **全部可调数值的唯一出处**（速度 / 倍率 / 灵敏度 / 俯仰上下限 / 视场角 / 起始高度 / 活动范围 / 键位名），`Resource` + `[Export]`，可在 Inspector / `.tres` 覆盖；`Validate()` 对「范围写反 / 速度非正」当场抛错 |
| 控制器 | `scripts/host/debug/DebugFreeCamera.cs` | 只做引擎侧三件事：读 `Input`、写 `Camera3D`、把状态暴露给自检。四态状态机 `Inactive/Active/Disabled/Stalled` |
| 自检探针 | `scripts/host/debug/DebugCameraSelfCheck.cs` | `--debug-camera-probe`，**18 项**，每项都读回 `Camera3D` 的真实位姿，不认 `State` |
| 宿主接线 | `scripts/host/DungeonDebugScene.cs` | `DebugFreeCameraEnabled`（`[Export]`）/ `--debug-camera` / `--debug-camera-height=` / **F1 或 F10** 热切换；启用时**同时**挂起棋盘跟拍与会话跟拍 |

### 27.2 状态机（为什么不写成几个 bool）

| 状态 | 含义 | 谁能读出来 |
|---|---|---|
| `Inactive` | 本帧没有接管 | 相机不是你接的 |
| `Active` | 已接管，**本帧收到了输入** | 真的在飞 |
| `Disabled` | 已接管，本帧**没有任何输入** | 相机原地不动（配置正常、人没按） |
| `Stalled` | 已接管，但**一个输入通道都没注册** | 接了但按不动 = **接线缺陷** |

`Disabled` 与 `Stalled` 必须分开：前者是「人没按」，后者是「键位没注册」。
把两者合成一个 `bool IsMoving`，排查时只能靠「多按几次试试」，而这正是本仓反复出现的一类静默失效。

### 27.3 坐标约定（一次写死，不许再各写各的）

右手系、**-Z 是正前方**、+Y 朝上：

| 输入 | 结果 |
|---|---|
| `Forward(0, 0)` | `(0, 0, -1)` |
| `Forward(+90, 0)` | `(-1, 0, 0)`（绕 +Y 逆时针） |
| `Forward(0, -45)` | `(0, -√0.5, ·)`（pitch 负值 = **低头**） |
| `Step(yaw=90, forward=1)` | 位移沿 **-X**（「往哪看就往哪走」） |
| `Step(yaw=任意, rise=1)` | 位移沿 **+Y**（竖直分量**不吃** yaw） |

**这两条必须在纯函数层被钉住**：它们的错法都不会报错 ——
把 yaw 方向写反，症状是**按 A 往右飞**；把「每帧固定距离」写死，症状是**换 144Hz 显示器就变快**；
把「前进」写成局部 `+Z`，症状是**按 W 倒退**。宿主层（`scripts/host/**`）**不被测试工程编译**，
所以这些算术如果留在宿主里，只能靠「看画面」。

> **本轮实证**：把 `DebugFlight` 抽出来的第一次运行，11 条用例当场抓到**两处**方向错误 ——
> 前进写成局部 `+Z`（按 W 会倒退）、绕 Y 旋转符号与 `Forward` 相反（yaw=+90° 按 W 往 +X 飞）。
> 这两处在宿主里都不会编译失败、不会抛异常，只会在人肉试玩时表现为「方向怪怪的」。

### 27.4 混叠与挂起（本功能唯一的「接线风险点」）

启用调试相机时**必须同时**处理下面三处，否则表现是「按 W 没反应」而不是报错：

1. `DungeonDebugScene._Process` 改走 `TickDebugFreeCamera`，**跳过** `ApplyBoardFollow()`；
2. `CharacterSession.SuspendFollowCamera(reason)` 让 `TopDownCameraRig` 不再每帧写 `Current`；
3. 把 `Camera3D.Projection` 切成**透视**（正交相机贴近不放大，凑近看就是本功能的全部意义）。

三处缺任意一处，症状都是「两套相机抢 `Current`」——画面在两者之间抖动，或者干脆被钉死不动。

### 27.5 键位与用法

```text
F1                       开 / 关调试自由漫游相机（运行时热切换，主键）
F10                      同上（兼容旧习惯；F1 与 F10 是同一动作的两个绑定）
W A S D                  沿相机水平朝向飞（yaw 旋转，不是世界轴）
Q / E                    世界竖直轴下降 / 上升（不吃 yaw）
Shift（actor_dash）      加速（× BoostMultiplier）
右键拖拽                 转视角（左键仍是人物瞄准，不抢）
```

命令行：

```powershell
& $godot --headless --path . --debug-camera --debug-camera-probe   # 21 项自检（headless 下 1 项 SKIP）
& $godot --path . --debug-camera --debug-camera-height=60          # 以 60 米高开机位启动
```

> ⚠️ **`--` 不是必需的，也别只写在 `--` 后面** —— 见 §27.8：本场景的开关**两种写法都认**。

**热切换键位表在 `project.godot`，不在代码里**：`debug_free_camera` 动作同时绑 F1（`4194332`）与
F10（`4194341`），C# 只认动作名 `DebugCameraToggleAction`。想再加/改键只动 `project.godot`，代码 0 行改动——
满足规则7「新增一种 X 要改几个文件 ≤ 2」。

飞行键**不新增 InputMap 动作**：飞行复用地牢调试场景已有的
`actor_move_*` / `actor_aim_*` / `actor_dash`。理由：新增动作要手改 `project.godot`（引擎维护文件），
而这些动作在本场景里本来就没被人物占用（人物是 WASD 移动 + 鼠标瞄准）。

### 27.6 自检为什么不模拟按键

`Input.ParseInputEvent` 在 headless 下**完全不派发事件**（实测：事件解析不报错，`IsActionPressed` 恒为 false），
结果还依赖键位表、窗口焦点与帧时序，失败时很难判断「是键位没接上」还是「相机算错了」。
因此前八项探针直接调 `SetPose` / `ReceiveMouseLook` 这类**确定性入口**，验相机本体的数学与写回。

**但纯确定性入口会漏掉最难发现的一类缺陷** —— 见 §27.8：当初就是八项全绿、功能全废。
故补第 ⑨ 项「键位接线」，分两层验（详见 §27.8.4）。探针全部读**数值**
（`GlobalPosition` / `GlobalBasis.Z` 点积 / `Projection`），不看画面。

### 27.8 「加了 --debug-camera 却无法漫游」的根因（2026-11-12 二修）

用户原话：「我运行 DungeonDebug 无法漫游！」。**功能其实一行代码都没错**，错在它从没被打开。

#### 27.8.1 根因：`OS.GetCmdlineUserArgs()` 只返回 `--` 之后的参数

Godot 把命令行切成两段：

- `OS.GetCmdlineArgs()` —— 全部参数；
- `OS.GetCmdlineUserArgs()` —— **只有 `--` 分隔符之后**的那些（Godot 的「用户参数」约定）。

所以 `godot --path . --debug-camera` 里的 `--debug-camera` 落在 `--` **之前**，
`GetCmdlineUserArgs()` 返回**空数组**，`Array.IndexOf(...) >= 0` 恒为 false，相机永远不建。
**不报错、不告警、日志里连一行都没有** —— 正是本仓反复吃亏的那种静默失效（§24.12 / §26.9 同形）。

实测证据（临时探针打印，用完即删）：

```text
[DungeonDebug] ARGPROBE user=[] all=[--debug-camera] enabled=False
```

**修法**：新增唯一入口 `DebugUserArguments()`（合并「用户参数」+「引擎参数」），
全场景 11 处 `OS.GetCmdlineUserArgs()` 一律改走 `HasDebugArg(name)` / `FindDebugArgValue(prefix)`：
`--debug-camera` / `--debug-camera-probe` / `--debug-camera-height=` / `--hero-variant=` /
`--shots` / `--shot-plain` / `--smoke-bullets` / `--hero-fire` / `--camera-probe`。

> **教训**：文档把用法写成 `-- --debug-camera`（旧 §27.5 就是这么写的）**恰好掩盖了这个缺陷** ——
> 照文档抄能跑，按直觉写就不跑，而且两种都不报错。现在两种写法都认，文档也不再要求 `--`。

#### 27.8.2 第二个接缝：三处代码会抢 `Camera3D.Current`

即便相机建出来了，`Current = true` 也只在**创建那一刻**成立。本场景有三处会主动写它：

| 位置 | 何时 |
|---|---|
| `BoardFraming.Apply`（经 `ApplyBoardFollow`） | 每帧 |
| `TopDownCameraRig.ApplyStaticProjection`（经 `CharacterSession.Tick`） | 每帧 |
| `TryFocusRoom` 的 `cam.MakeCurrent()` | 截图路径 |

任何一处在本帧之后执行，画面就回到俯视，而**调试相机自己的数学完全正确**（八项自检照样全绿）。
修法：`TickDebugFreeCamera` 每帧检查 `if (!_freeCameraNode.Current) MakeCurrent();`，并停掉会话跟随相机。

#### 27.8.3 诊断行（现在能一眼分辨三种失败长相）

开启漫游后每 60 帧打一行，把「画面上到底是哪把相机」与机位并排写出来：

```text
[DungeonDebug] 漫游：state=Disabled pos=72.00,30.00,60.84 yaw=0.0 pitch=-35.0 | live=DebugFreeCamera（调试相机在拍） 投影=Perspective
```

- **没有这一行** → 压根没启用（参数没解析到，即 §27.8.1）；
- `live=MainCamera（★ 不是调试相机，已被顶掉）` → 启用后被抢（即 §27.8.2）；
- `state=Disabled` → 已接管但本帧没输入，**按 WASD 时应变 `Active` 且 `pos` 跟着变**。

#### 27.8.4 第 ⑨ 项自检：键位接线（这次漏掉的正是它）

前八项全绿而功能全废，说明**自检的覆盖面本身有洞**。补的一项分两层：

| 层 | 做法 | 钉住什么 | headless |
|---|---|---|---|
| ① 动作 → 位移 | `Input.ActionPress(action)` + `Tick` + 读 `GlobalPosition` | `MoveForwardAction` 指的动作名真能驱动位移 | ✅ 判定 |
| ② 物理键 → 动作 | `Input.ParseInputEvent(W 按下)` 后查 `IsActionPressed` | InputMap 里确有「W → 该动作」映射 | ⏭ SKIP |

**headless 的分层是有意为之**：`ActionPress` 在 headless 下**是生效的**，失效的只有事件派发（层②）。
一开始拿 `ActionPress` 当「输入是否可用」的判据，导致 headless 永远判红、真问题被淹没 ——
这个坑本轮真踩过一次，故判据改为**直接探测 `ParseInputEvent` 本身**（可证伪的行为探测；
不用 `DisplayServer.GetName()`：实测加 `--display-driver windows` 后引擎会建真窗口而名字仍报 headless）。

窗口化实测：`PASS 前进动作按下后相机机位真的变了 | Δ=6m strength=1 state=Active`，`21 项检查，0 失败`。

#### 27.8.5 排查方法记（比结论更该被复用）

1. **先证明「功能有没有被打开」，再查「功能算得对不对」。** 日志里缺一句「已启用」就直接指向参数解析，
   比读相机数学快一个数量级。
2. **自检全绿 ≠ 功能可用。** 要问「这些检查有没有哪一条能看见用户看到的那个症状」——
   八项都走 `SetPose`，就注定看不见「按键没接线」。
3. **headless 与窗口化必须分开下结论**：headless 收不到输入事件，任何依赖输入事件的断言在那里都是假绿/假红。
4. 临时探针打完就删；本轮 `ARGPROBE` / `KEYDIAG` 两处诊断代码用完即清除，未留在提交里。

### 27.9 F1 热切换（2026-11-12 三修）

用户要求「我需要 F1 键启动漫游」。

#### 27.9.1 改了什么

开关**本来就有**，绑在 F10 上；本轮把 F1 加成**主键**而非替换 F10：

| 项 | 改前 | 改后 |
|---|---|---|
| `debug_free_camera` 绑定 | F10（`4194341`） | **F1（`4194332`）+ F10**，同一动作两个绑定 |
| 轮询位置 | 只在 `_UnhandledInput` | `_Process` 每帧**也**轮询 + `_UnhandledInput` 保留 |
| 右键拖拽转视角 | `EnsureDebugCameraStarted()` 返回 true 时 `return`，**直接吞掉本来就不该吞的输入** | 只在「相机真的存在」时才消费 |

**为什么两种键都留着而不是二选一**：F1 是用户要的；F10 已写在旧文档与别处习惯里，删掉等于悄悄改他人操作习惯。
两个绑定落在**同一个动作**上，所以没有第二套开关逻辑，C# 只认 `DebugCameraToggleAction` 这个名字。

#### 27.9.2 顺手修掉的两处静默失效

1. **只在 `_UnhandledInput` 里轮询，等于把开关挂在「有没有人往这个节点送输入事件」上。**
   `_UnhandledInput` 只有在事件一路没被别处消费干净时才会走到本节点；本场景的 HUD、人物输入、
   `TopDownCameraRig` 都可能先把事件吃掉。`_Process` 里的 `Input.IsActionJustPressed` 是**轮询式**的，
   不依赖事件路由是否走到本节点。两条路互为备份，任一条通就能开。
2. **`_UnhandledInput` 里 `_freeCamera!` 是空引用风险。** 原代码 `if (EnsureDebugCameraStarted()) return;`
   后面直接 `_freeCamera!.ReceiveMouseLook(...)`——这个 `!` 是靠调用方时序兜的，一旦某条路径让
   `_freeCamera` 为空而函数仍返回 true，就是运行时 `NullReferenceException`。改为显式 `is not null` 判断。

#### 27.9.3 怎么验证「F1 真的绑上了」

**不用 `Input.ParseInputEvent`**（见 §27.6/§27.8.4：headless 下它不派发）。改用 `InputMap` 的**纯数据比对**：

```csharp
InputMap.EventIsAction(new InputEventKey { PhysicalKeycode = Key.F1, Pressed = true },
                       "debug_free_camera")   // → true
```

探针实测输出（打完即删，未进提交）：

```text
action exists = True
  key #1 physical=4194332 name=F1
  key #2 physical=4194341 name=F10
bound key count = 2
F1  matches action = True
F10 matches action = True
J   matches action = False   (expect false)   ← 对照组：证明不是「任何键都认」
```

**最后那行对照组是本项的关键**：只测 F1 返回 true，无法区分「F1 绑好了」与「这个动作接受任意键」。
加一个必须为 false 的 J，才让这条断言可证伪。

#### 27.9.4 验证结果

| 项 | 结果 |
|---|---|
| `dotnet build` | 0 警告 0 错误 |
| `dotnet test tests\BiuBiuOrigin.Tests.csproj` | **560/560 通过** |
| `check_architecture.ps1` | `new=50 existing=0 errors=0`（全部是既有 GS005 基线，本轮零命中） |
| `--debug-camera-probe`（headless） | **21 项，0 失败**（1 项 SKIP = headless 不派发输入事件，预期内） |
| F1 InputMap 绑定 | F1 → 动作 = true，对照组 J → 动作 = false |

> **如实说明**：本轮仍无法在自动化里证明「真按下物理 F1 后画面切换」——
> 系统焦点抢不到游戏窗口（`SetForegroundWindow` 恒返回他人窗口），注入按键到不了游戏。
> 已证明的是**三段拼得上**：① F1 → `debug_free_camera` 动作（`EventIsAction` = true）；
> ② 动作 → 相机接管（`--debug-camera` 走同一 `BuildDebugFreeCameraIfWanted`，自检 21/21）；
> ③ 相机接管 → 位移（`Δ=6m state=Active`）。真实按键请手测确认。

### 27.7 约束与下一步

1. **本类不许有自己的数值常量**：速度、灵敏度、上下限只能来自 `DebugCameraOptions`（规则4）。
   探针里的「输入机位 / 输入角度」是**测试输入**不是玩法数值，已各自 `arch-ok` 标注。
2. **数学一律走 `DebugFlight`**：`DebugFreeCamera` 里再出现三角函数或矩阵旋转即算违规（那正是 §27.3 的坑）。
3. **新增键位改资源，不改代码**：`DebugCameraOptions` 的动作名都是 `[Export]` 字段。
4. 下一步（未做）：把小地图 / 房间名 HUD 叠到调试相机上；支持「锁定到某个实体」跟随观察；记录并回放关键机位。

---

## 25. 3D 方砖关卡：2D 规则 → 统一方砖（2026-11-11 落地）

> **T249（2026-12-06）已删除本节描述的整条实现链路**：`DungeonDebugScene` 无任何 `.tscn` 挂载（主场景 `scenes/main/DungeonGame.tscn`），`DungeonSceneBuilder` / `BoardGeometry` / `BoardFraming` / `DungeonCellSet` / `DungeonTilePieces` / `DungeonTileView` / `DungeonRoomView` / `DungeonLayoutProvider` / `DungeonGeometry` / `DungeonRoomSpecResource` / `DungeonDecorCatalog` / `DebugCameraSelfCheck` 全部不可达，已连同 `config/decor_catalog.json`、`tools/decor_catalog/**` 删除。当前 3D 关卡走 `DungeonGameScene` 的 tile 管线（`MapTileSpawnSystem` → `TileBatchView` / `PropBatchView`）。本节以下内容仅作历史设计记录，不再对应现有代码。

> 用户原话：「已有 2D 生成规则。基于 2D 规则，将 2D 表现为实际的 3D 关卡场景。
> 注意，这里需要你去统一场景方砖大小，后续我会将人物根据你的方砖大小归一，你需要设计好地图大小。
> 我希望一个中等房间占屏幕大小 200%。」

### 25.1 现状（落地了什么）

| 层 | 文件 | 职责 |
|---|---|---|
| 几何契约 | `scripts/host/BoardGeometry.cs` | **方砖 = 一格 = 一个轴对齐立方体**。「格 → 米」的唯一换算点 |
| 取景契约 | `scripts/host/BoardFraming.cs` | 「中房占屏 200%」→ 相机 `Size` 的唯一换算点 |
| 翻译 | `scripts/host/DungeonCellSet.cs` | `DungeonCellKind`（2D 规则口径）→ `DungeonTileKind`（3D 表现口径）+ 物件落格 |
| 模型表 | `scripts/host/DungeonTilePieces.cs` | 砖类型/物件类型 → 目录里的模型名 + 归一化规则 |
| 建场景 | `scripts/host/DungeonTileView.cs` | 逐格出方块、合并网格、摆模型、门框、房间地标 |
| 接线 | `DungeonSceneBuilder.TryBuildTileBoard` | 用**同一种子**重跑 `DungeonMapBuilder` + `DungeonPropPlanner`，再交给方砖视图 |

**数据流（单向，无回边）**：

```
DungeonLayout ──(同种子)──> DungeonMapBuilder.Build ──> DungeonPropPlanner.Populate ──> DungeonMap
                                                                                          │
                                                              DungeonCellSet.FromMap ◄─────┘
                                                                        │
                                                    DungeonTileView.Build（BoardGeometry 定米制）
                                                                        │
                                                                     Node3D 场景
```

**为什么 3D 要重跑一次 2D 栅格化**：障碍、物件、走廊只存在于 `DungeonMap` 里，3D 建场景器手上只有布局。
用同一个种子重跑同一套规则，得到的是**逐格一致**的图；若在 3D 里另写一套摆放规则，就是「同一概念两条真源」（规则5 §3.4-A）。

### 25.2 方砖尺寸契约（人物归一的基准）

| 量 | 值 | 来源 |
|---|---|---|
| 方砖边长 | **6.0 米** | `DungeonOptions.TileSizeMeters` / `TileSizeMetersDefault` |
| 一砖几格 | 1（方砖 = 地图格） | `CellSizeCells` |
| 墙高 | 6.0 米 = 1 个立方体高 | 默认取「等于方砖」 |
| 地面板厚 | 0.72 米（方砖 × 0.12） | `BoardGeometry.FloorThicknessRatio` |
| 中房 | **4 × 4 格 = 24 × 24 米** | `RoomSide` / `RoomSideDefault` |
| 起始房 | 4 × 4 格 | `StartRoomSideDefault` |
| Boss 房 | 6 × 6 格 = 36 × 36 米 | `BossRoomSideDefault` |
| 地图网格 | **16 × 16 格 = 96 × 96 米** | `GridWidth/HeightDefault` |

**6 米怎么来的**（不是拍脑袋）：

1. 素材归一化倍数落在 **1.5~5 倍**（目录里整格障碍物 `Rock` 高 1.57 m、`Rock-KvXSMwoftt` 高 0.61 m，
   放大到 6 m 分别是 3.8 倍和 9.8 倍；建筑类地标按 0.8~0.95 格归一在 1.5~5 倍）。
   再小（如 2.3 m = 5 英尺 × 1.5）会让整格障碍物放大 20~38 倍，剖面撕裂、法线错乱。
2. 一个中房 24 米，在 1600×900 / 俯角 60° 下正好是 **2 屏宽**，与「占屏 200%」自洽。
3. 角色数值全是米制（`characters.xlsx` 的 `MoveSpeed`、`combat.xlsx` 的 `ProjectileRadius`），
   方砖用米制 ⇒ 「人物按方砖归一」= 「人物按米归一」，不会出现两套单位。

**素材选择纪律**：整格障碍物一律用**地形类**模型（`Rock-BvlfuHFAuI` / `Rock`），不用建筑——
建筑素材自带屋顶/门窗比例，放大 3 倍塞满一格会互相穿插；建筑只作为**房间中央地标**出现。
模型一律盖房型材质（`DungeonTilePieces.ApplyMaterial`）：这批 glb 多数没有内嵌贴图，
不盖就是一片纯白（实测 60% 画面是 192~224 的亮色）。

### 25.3 取景契约（「中房占屏 200%」的严格解释）

投影公式（正交相机，俯角 θ，屏幕宽高比 ar）：

| 量 | 公式 | 1600×900 / θ=60° 的值 |
|---|---|---|
| 横向可见 | `Size · ar` | 12.00 m |
| 纵向可见 | `Size` | 6.75 m |
| 地面纵深可见 | `Size / sinθ` | 7.79 m |
| 中房横向占屏 | `24 / (Size·ar)` | **200%** |
| 中房纵向占屏 | `24·sinθ / Size` | 308% |
| 一格方砖在屏幕上 | 800 px 宽 × 693 px 高 | 屏幕几乎被 2 列 × 1.3 排砖铺满 |

**「200%」按横向判**（用户说「占屏幕大小」最常指宽度）。纵向必然更大是**几何约束不是实现取舍**：
要让两轴都正好 200%，屏幕宽高比必须是 `1/sinθ = 1.155`，而 16:9 是 1.778。
`CameraVisibleMetersOverride` 可以手工把 `Size` 钉死（此时纵向=200%、横向=130%），两轴只能二选一。

**为什么不再「把整层塞进屏幕」**：96×96 米塞进 1600×900 时一格只有 8 像素、中房占屏 20%，
玩家既看不清方砖、也没法把人物按方砖归一。现在一屏只看约 **2 列 × 1.3 排**砖。

**相机每帧重算**（`DungeonDebugScene.ApplyBoardFollow`）：窗口尺寸变化会改 ar，而 ar 参与取景算式；
每帧重算保证「拖窗口 → 中房仍占 200%」，不需要额外监听 resize。

### 25.4 自检（不靠肉眼）

启动日志会打三行可核对的数字（`DungeonDebugScene.PrintBoardSelfCheck`）：

```
[方砖] 方砖表 13x15 地面=81 墙=60 门=14 障碍=20 走廊=13 秘密=7 | 包围盒=(78, 6, 90) 砖边长=6.0m
       | 地面砖=108 墙/障碍(模型)=80 墙/障碍(方块)=0 门=14 物件=25 地标=8
[方砖自检] 中房 4格=24.0m | 可见 宽12.0m 高6.8m 纵深7.8m | 占屏 横200% 纵308% | 砖=6.0m 墙高=6.0m 塑形=0.866
[方砖自检] 相机=MainCamera 投影=Orthogonal 位置=(39, 14.691343, 38.25) 视口=1600x900 整层=(78, 6, 90)
```

横向占屏偏离期望超过 ±1 个百分点 → `PushWarning`。

### 25.5 约束

1. **方砖边长只有一个出处**（`TileSizeMeters`）。任何地方再写 `* 6f` 或 `* cellSize` 都算违规。
2. **2D → 3D 只有一个翻译入口**：`DungeonCellSet.FromMap`。新增格类型只改
   `DungeonCellKinds`（2D）与 `DungeonTileView`（3D表现），中间翻译表唯一。
3. **一次性只保留一条主线**：`DungeonOptions.UseTileBoard` 默认 true（方砖路径）；
   旧的 `DungeonRoomView` 房间盒子几何保留可切回，但它**不读 2D 图的障碍/物件**，
   两条路径不是「同样正确的两种画法」，而是「新主线 + 旧对照」。
4. 方砖建模**必须在 headless 下也能出来的兜底**：模型缺失 → 同尺寸实体方块（`BlockingBlocks` 计数可查）。
5. **冒烟子弹默认关闭**（`SpawnSmokeBullets` 默认 false）：120 颗自发光子弹会盖掉半个屏幕，
   这让「地图长什么样」无法验收。需要时加 `--smoke-bullets`。

### 25.6 调过的表现参数（都是可在 Inspector 覆盖的默认值）

| 参数 | 旧 | 新 | 原因 |
|---|---|---|---|
| `AmbientEnergyDefault` | 0.55 | 0.10 | 0.55 把一切压成蓝灰 (145,175,187)，墙和地面分不开 |
| `SunEnergyDefault` | 1.15 | 1.35 | 阴影侧需要主光拉开明暗 |
| `RoomEmissiveEnergyDefault` | 0.32 | 0.05 | 叠加后地面过曝成 (255,209,169) |
| `TonemapMode` | Filmic | Linear | Filmic 抬中间调，把相邻房型压成同一个亮色 |

调整后亮度分布：0-60 占 15%、60-100 占 4%、180-220 占 52%（墙/地面两层分明），
图里 82.6% 是前景（不再是大片背景色）。

### 25.8 无光照模式：只保留模型/材质本身的颜色（2026-11-11 落地）

用户要求：「去掉当前场景的所有光照，只保留原始模型颜色」。落地为**一个开关**而不是一组强度值。

| 项 | 值 | 说明 |
|---|---|---|
| `DungeonOptions.LightingDisabled` | `true` | 默认关灯；`false` 回到「太阳 + 环境光」老表现 |
| `GameViewOptions.LightingDisabled` | `true` | 由场景在 `_Ready` 里按地牢选项**统一下发** |
| 材质着色 | `ShadingModeEnum.Unshaded` | 像素 = `AlbedoColor` 原值，不乘光照、不吃阴影 |

**为什么不把强度调成 0，而是删节点**：`AmbientLightEnergy=0` 只是把环境光贡献压到零，环境反射、
`ReflectedLightSource`、以及别人后来新建的裸材质仍会被点亮，等于光照没关干净。
`ApplyEnvironment` 的关灯分支因此显式做四件事：① 环境光 `Disabled` ② 反射源 `Disabled`
③ 色调映射保持 `Linear`（无光照时它是恒等映射）④ **把 `Sun` 节点从场景树里移除并 `QueueFree`**。
太阳节点留在树里即使 `LightEnergy=0` 也会被当成「还有灯」，且仍参与阴影收集。

**为什么必须同时关人物**：地牢平色、人物却带光照，画面会自相矛盾。`DungeonDebugScene` 把
`DungeonOptions.LightingDisabled` 下发到 `GameViewOptions`（`ActorViewDirector` 的角色白模材质）、
准星与冒烟子弹占位材质，保证同一帧内所有材质都在同一个着色模式下。

**棋盘暗格在关灯后不叠**：`DungeonMaterialSet` 的 `CheckerShade`（0.9）原本是为了在光照下区分相邻格；
无光照时再乘一次会让同一块地面出现两种颜色，所以 `Unshaded` 分支传 `0f`。
门板提亮（`DoorColorLightening`）属于**颜色数据**而非光照，保留。

**自发光在无光照下被忽略而不是叠加**：`Unshaded` 下像素就是反照率，再乘自发光等于把颜色算两遍。
`CreateSurface(color, emissive, unshaded)` 在 `unshaded` 时**直接忽略** `emissive` 并在 XML 注释里写明，
避免出现「调了自发光强度却看不出变化」这种静默失效。

**验证（读像素，不看画面）**：同一份方砖棋盘、同一相机，只切 `LightingDisabled`：

| | 不同颜色数 | 亮度 min/max | 亮度标准差 |
|---|---|---|---|
| 开灯 | **2035** | 26.7 / 177.7 | 48.0 |
| 关灯 | **3** | 110.3 / 167.3 | 11.5 |

关灯后画面只剩 3 种颜色 = 房型调色板里的 3 个原色，**没有一个中间色调**；只要还有任何一盏灯，
同一材质的朝向差异就会产生上千种明暗，颜色数不可能回到个位数。这条是「光照真的没了」的判据。

> **已知阻塞（与本改动无关，记录在案）**：`CharacterContentSet.BuildFromGenerated` 未接
> `Assemblies` / `VariantAssembly` 两张表（见 §4.10.5 的 OQ-1/2/3 与本文 §4.10），
> 导致 `DungeonDebug` 用生成物启动时报「找不到变体 'test_hero'。已解析的变体：<尚未解析>」，
> 场景起不来。该缺陷在 `main` 上同样存在，不是本改动引入；本轮的像素验证因此走独立探针
> （直接构造位图 + 关灯），不依赖角色链路。


### 25.7 下一步

- 人物按方砖归一：把 `characters.xlsx` 里的碰撞半径/身高改到「一砖 6 米」的尺度上（本任务只定了砖，没改人物）。
- 方砖贴图：现在模型只提供形状、颜色来自数据；`TileAspectIsotropic` 决定方砖是否在屏幕上是正方形。
- 门板开合：当前门只画门框（两立柱），开合表现仍由 `DungeonRoomView.SetDoorBlocks` 那条旧路径负责。

## 28. 点房间地牢生成（SDF 并集 + 六步流程，2026-11-12 落地）

> 用户原话：「这个任务完全失败了。现在开始，推翻所有房间生成算法重来。」
> 旧的 `BranchDungeonPlanner`（2105 行：生长 / 平移 / 矩形融合 / 秘密通道 / 隐藏房隔离）**整个删除**，改由
> `PointRoomDungeonPlanner` + `DungeonSdf` + `RoomDraft` 实现。本节每个小节都对应一条**用户明确说过的话**；
> 标 ⚠ 的是「不做就会静默出错」的坑。

### 28.1 用户钦定的六步（就是实现的六步）

| # | 用户原话 | 实现位置 | 关键取值 |
|---|---|---|---|
| ① | 「先给出随机房间中心。」 | `PointRoomDungeonPlanner.Scatter` | `CenterTries = 800`；中心先只保证彼此不小于 `RoomSideMin`，允许后续融合 |
| ② | 「根据房间中心……生成随机的房间大小，例如房间 #1，大小 6，则房间占据 6x6，此时外圈再补一层墙壁，最终占用 7x7。」 | 同上 + `DungeonConfig.EffectiveRoomSideMin/Max` | 边长取 `[4, 8]`（`DungeonOptions` 默认 4/8）；**墙由画布统一铺**（初全 `Wall`，只有房间格刷 `Floor`），所以「外圈一层墙」不需要单独画 |
| ③ | 「当两个房间中心的距离小于两个房间的大小之和 + 2，此时合并房间成为大房间。」 | `Fuse` | `dist < (sideA + sideB)/2 + 2` 判相交 → **无条件下融合**（见 28.3） |
| ④ | 「房间生成完毕后，再开始随机分配房间属性」 | `AssignCategories` | 权重 Start 0 / Combat 6 / Special 2 / Hidden 1 / Boss 0；Start 取离地图中心最近、Boss 取离 Start 最远，这两类**先定死再掷其余** |
| ⑤ | 「然后开始随机分配奖励等房间内物体。」 | `AttachAnchors` + `GridContentPlanner` | 锚点按房型给的类别表落位；具体物件由既有生成器消费，本节不改其规则 |
| ⑥ | 「此时开始连接房间，房间连接为就近连接，类似图。房门在墙壁中间」 | `BuildGraph` → `AddLink` | 每侧最多 2 条边（`MaxLinksPerSide = 2`）；全部链路皆 `NearestBoundaryCell` 落点 |

### 28.2 形状用 SDF，不用矩形（澄清之一）

> 用户：「任意形状都可以，使用 SDF 函数表达式计算。后续可以增加更多形状的房间，融合也更好做。只要相交就融合为一个房间。」

- 一个房间 = `SdfPrimitive[]` 的**并集**，并集距离 = 各 primitive 的 `min`（`DungeonSdf.SignedDistance`）。
- `SdfKind` 目前两个成员：`Box = 0`、`Ellipse = 1`；**未知 `SdfKind` 直接抛异常**，不静默退化成矩形（红线 14）。
- **融合 = 追加 primitive 列表**，随后 `RecomputeBounds()`（重算包围盒）+ `Rasterize()`（重算格集合）。
  `SdfPrimitive.CenterX/CenterZ` 存的是**绝对格坐标**而非相对量，所以融合时两个列表直接拼接即可，无需重新归一。
- **`RoomPlan` 因此拆成两样东西**：`Shapes`（SDF 原语，真源）与 `Footprint`（**只是包围盒**，用于粗筛与落位），
  外加 `Cells`（栅格化结果，见 28.5）。新增形状 = 加一个 `SdfKind` + 在 `DistanceOf` 里加一式，其余零改动。

### 28.3 融合率控制的是「靠多近」，不是「融不融」（澄清之二）

> 用户：「隐藏房无需额外设置规则，全部统一规则。新增融合率：融合率越大，房间融合机率越大，即房间挨的更近。反之越远。」

- **相交就融合，没有概率门**：`dist < (sideA + sideB)/2 + 2` 即融。这正是 ③ 的原话，不能打折。
- 于是「融合率」只能作用在**摆放时要求的最小空隙**上：
  `RequiredClearance = round((1 - FuseChance) * MaxClearanceCells)`，`MaxClearanceCells = 4`。
  `FuseChance` 越大 → 空隙越小 → 挨得更近 → 融合概率自然变大。
- 两个极端取值必须写清，否则会被当成 bug：
  - `FuseChance = 1` → 空隙 0 → 房间可紧贴甚至重叠 → 实测平均 **4.6 个房间**（大量巨房间），**预期行为**；
  - `FuseChance = 0` → 空隙 4 → 基本不融合。
- ⚠ 隐藏房**没有任何特殊规则**（用户明确要求）：和其他房一样随机摆放、一样掷属性、一样走就近连边。

### 28.4 门开在 SDF 边界上（澄清之三）

> 用户：「以 SDF 边界实际位置为准：在房间边界上取距离目标房间最近的点」

- `RoomDraft.NearestBoundaryCell(targetX, targetZ)`：边界格 = **自己拥有、且 4 邻中至少一个不属于自己**的格；
  取到目标点最近的那个，距离相同按 `PackKey` 打破平局（保证同种子同结果）。
- 结果写进 `RoomDoor.Cell`（`GridOffset`）+ `RoomDoor.HasCell`，**规划期只算一次**；
  `DungeonMapBuilder.DoorCell` 优先用它，没有才回退旧矩形推导（供手搓的假布局使用）。
- ⚠ **一条链路两端可以落在不同格**：A 的边界最近点与 B 的边界最近点一般不同，这是**故意的** ——
  通道就在两个落点之间铺。别为了「门成对」强行取同一格，那会在斜向/椭圆房间里把门开进墙里。

### 28.5 「包围盒」与「真实形状」必须分开（本轮挖出的四类事故）

四类全是**不报错、只表现不对**，根子都是「按包围盒思考」：

1. ⚠ **`DungeonGridMath.Bounds` 是半开区间**：`X1 = Cell.X + Width`，宽度是 `x1 - x0` 而**不是** `x1 - x0 + 1`。
   面积/相交判据一旦写成 `+1`，融合判据会**恒假**且零报错（上一版 `TryFuseGeometry` 就这么翻车过）。
2. ⚠ **填充、门洞、占位、连通一律按 `room.Cells` 走**，不按 `Footprint`。为此新增
   `DungeonMapBuilder.DistanceToRoom(in DungeonLayout, in RoomPlan, x, z)` = 到最近 `Cells` 格的切比雪夫距离
   （`Cells` 为空时回退包围盒，仅供手搓假布局）。`IsInsideAnyRoom` / `InRoomZocOf` / `TouchesAnyRoom` /
   `DoorHoleFor` / `ScatterObstacles` 全部改成它的不同阈值。
3. ⚠ **「度数」语义两端必须一致**：`DungeonMapBuilder` 原先按 `!= Wall` 数邻居、`DungeonMapCheck` 按
   `IsWalkable()` 数，两者对「墙上的门」判定不同 → 同一张图一边说干净、一边说有死角。统一为后者。
4. ⚠ **重连的种子取错了**：原实现按房间各自从一道墙缝起 BFS，挖出的通路既不通起点也修不好死角。
   现改为 `ReconnectAfterObstacles` **全场单遍**、以**起点房中心**为种子：① 不可达可走格 → `Wall`；
   ② 陷阱格（度数 ≤ 1 且 `kind == Floor`）→ 拆掉一个相邻 `Obstacle`；最多 64 轮，数组与队列复用。

### 28.6 栅格化门禁：布局合法 ≠ 地图可玩

- `Plan()` 的流程是 `TryBuild()` → `ValidateOwn()` → **`DungeonMapBuilder.Build()` + `DungeonMapCheck.Inspect()`**。
  只要地图有问题（死角、房间被障碍切块、房间走不到），就丢掉这次结果、**换一个随机分叉重试**（`SaltRetry`），
  最多 `DefaultMaxAttempts = 24` 次，全败才抛 `InvalidOperationException` 并带上最后一次的错误。
- 因此**「`Plan()` 返回的布局保证能建出干净地图」是一条可依赖的契约**；调用方再建一次得到同一张图（确定性）。
- 这条门禁是本轮最重要的产物之一：前几轮「布局检查全绿、地图一跑就卡」的返工，本质都是**少了一道从布局到地图的实测**。

### 28.7 隐藏房：从「特殊」变成「普通」

- 用户要求「隐藏房无需额外设置规则，全部统一规则」，所以：
  - `DungeonValidation.Validate` **不再**调用 `CheckHiddenIsolation`（方法保留为 `public` 休眠诊断，
    注释写明「新规则与之相悖」）；
  - `CheckHiddenRooms` 只要求隐藏房**至少有 1 条链路**（不再是「必须有秘密通道、不得接入主图」）；
  - 深度检查跳过声明了 `RoomPlan.UnreachableDepth` 的房间。
- `DungeonMapCheck.HiddenRoomsIsolated` 现在表示「隐藏房可达」，即**期望为可达**。
- ⚠ 任何要求「隐藏房必须孤立/保密」的检查都必须留在 `Validate` 之外；它与现规则矛盾，留在里面只会制造假红。

### 28.8 数据与调参

| 项 | 位置 | 默认 | 说明 |
|---|---|---|---|
| 房间边长 | `DungeonOptions.RoomSideMin/Max` | 4 / 8 | 经 `DungeonConfig.EffectiveRoomSideMin/Max` 夹取 |
| 融合率 | `DungeonOptions.FuseChance` | 0.5 | 见 28.3；改这一格就能从「一堆独立小房」调成「一片大厅」 |
| 房间数 | `DungeonConfig` 既有字段 | 随地图大小 | `PickRoomCount` 按面积与边长区间反推，夹在可行区间 |
| 地图大小 / Boss 深度 | `DungeonConfig` | 既有 | 本轮未改语义 |

- 房间属性与奖励物件仍然**只由数据给权重**，代码里没有新增任何玩法阈值字面量。

### 28.9 验收

- `dotnet build BiuBiuOrigin.csproj`：**0 错误 0 警告**（`BranchDungeonPlanner` 删除后它那条 `CS0219` 一并消失）。
- `dotnet test tests\BiuBiuOrigin.Tests.csproj`：**560/560 全绿**（须先跑 `tools/data_pipeline/gen_content_json.py`，
  否则干净检出缺 `data/generated/` 会有 3 条环境性失败）。
- `tools/dungeon_check`（200 种子）：`全部断言通过，无失败明细。`
  —— `PlayerStart 200 / BossSpawn 200 / Reward 207 / Spawn 1032 / Prop 152`。
- 融合率扫描：`0.0 / 0.25 / 0.5 / 0.75 / 1.0` × 80 种子 = **400 张图**，`plan fail = 0`、`map problems = 0`。
- `tools/check_architecture.ps1`：`new=50 existing=0 fixed=0 errors=0 warnings=50`，50 条 warning 全来自
  `scripts/host/ui/DebugUiStyle.cs`（他人会话的 UI 颜色字面量，本轮零命中）。

### 28.10 未做 / 下一步

- 只实现了 `Box` 与 `Ellipse` 两种 `SdfKind`；圆角矩形、胶囊、多边形等只要加一个成员 + 一式距离函数。
- `RoomCategory.Prototype` 仍无权重（沿用上一版，未接内容）。
- 门板开合表现仍走 `DungeonRoomView.SetDoorBlocks` 旧路径；本轮只保证**门的落点**正确。
- 走廊仍是直线铺设：两端落点不同时按「先横后竖」走，未做绕障。

## 29. 矩形房间 + 宏格 + 最小生成树（v3 重写，2026-11-13 落地）
>
> ⚠ **已被 §30 取代。** v3 满足了「道路不交叉 / 每面墙一个门」，但代价是**全图统一边长 + 必然正方形**，
> 用户否决：「怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制。」
> v3 的 `PointRoomDungeonPlanner.cs` 与 `RectMacroGrid.cs` 已随 v4 删除（红线 3 不留死代码）。
> 保留下来的结论只有一条：**「不交叉 / 一门一面墙」来自正交相邻 + MST，不来自宏格**（见 §30.2）。

## 30. 自由尺寸房间 + 融合率驱动靠拢（v4 重写，2026-11-13 落地）

> 用户打回 v3 的原话：「我一开始说的，如果房间是6x6的，那么生成需要占用7x7，应为外围一圈是墙壁。
> 而却怎么都是方方正正的正方形，没有那种随机性。我想要的是自由大小，这样才有概率触发融合房间机制。」
> 并补充了机制口径：「房间大小随机，融合率随机，如果融合率抽到了融合，则房间大小随机往可以融合的大小上靠近。
> 这个融合率后期也将作为角色等词条属性影响地图的。」

### 30.1 为什么推翻宏格，以及宏格到底保证了什么

v3 把「走廊不交叉 + 每面墙一个门」实现成了**宏格对齐**的副产品。但这两条要求的真正来源是：

| 要求 | 真正的结构来源 | 宏格是否必要 |
|---|---|---|
| 道路不交叉 | **正交相邻**：两房只在「一轴重叠、另一轴隔一段」时才有唯一的狭长走廊带，带与带互不相交 | ❌ 不必要 |
| 每面墙一个门 | **度数 ≤ 4 且每个罗盘方向至多一条边**（MST + 方向去重） | ❌ 不必要 |

宏格是「保证正交相邻」的一种**过硬**手段，它顺手把「房间尺寸自由」也一起否掉了。
v4 因此去掉宏格，改成「**尺寸随机抽 → 正交相邻直接判定 → MST 连边**」。

### 30.2 v4 的形状（`FreeSizeRoomDungeonPlanner`）

```text
① 抽房间数（TargetRoomCount ± RoomCountTolerance）
② SeedFreeSized：每间房**独立**抽宽、抽高（EffectiveRoomSideMin..Max，**不要求 w == d**），
   按 ceil(sqrt(n)) 的方阵分配格子，格内随机偏移 0..SeedJitterCells 格
③ FuseByChance：所有房间对按中心距离排序，逐对掷 FuseChance
     抽中 → TrySnapAndMerge：把 B 平移贴到 A 边上（4 个方向取位移最小、且另一轴有重叠的那个）
            → 校验①仍是正交相邻 ②并集包围盒没压到第三间房 → a.MergeFrom(b)（格子取并集，L 形自然长出来）
④ AssignCategories（Start/Boss 各一，其余按权重） ⑤ AttachAnchors ⑥ BuildGraph + Assemble
```

**融合率是玩法可调的一等配置**（`DungeonConfig.FuseChance`，`DungeonOptions.FuseChance`），
将来直接由角色词条驱动。实测单调性（100 种子/档，`--fuse`）：

| FuseChance | 房间总数 | 融合房数 |
|---|---|---|
| 0 | 1199 | 0 |
| 0.25 | 776 | 276 |
| 0.5 | 553 | 338 |
| 0.75 | 449 | 296 |
| 1.0 | 407 | 269 |

### 30.3 这一版踩到的四个真缺陷（都不是调参能解决的）

1. **尺寸区间根本没被用上**。`tools/dungeon_check` 的 `BuildConfig()` 从来没写 `RoomSideMin/Max`，
   于是 `EffectiveRoomSideMin == EffectiveRoomSideMax == RoomSide == 4`：**每间房都被夹成 4×4 正方形**。
   同一处还漏了 `FuseChance`（取默认 0）——所以「融合机制」在整条工具链上**一次都没被触发过**，
   而报告里看不出来（没有任何一列在数融合）。教训：**没有指标的「实现了」等于没实现**，
   现在报告新增「不同边长种数 / 宽≠高房间数 / 融合房数」三行，缺一项就报警。
2. **`DungeonOptions.RoomSideMin/Max` 声明了却忘记绑默认值**（`= RoomSideMinDefault` 漏写），
   3D 实机上也一律退化成 `RoomSide`。已补。
3. **MST 的度数 ≤ 4 不足以保证「每面墙一个门」**。L 形/十字形房间在**同一个罗盘方向上可能有两个凹口邻居**
   （东侧上段、东侧下段各贴一间），度数只有 2 也会让东墙开出两扇门（实测 seed 5 / fuse=1）。
   修法：Kruskal 里加一条 `wallTaken[room*4 + direction]` 约束，两个端点各自的朝向都必须没被占用。
4. **融合必须检查撞车**。贴边是把 B 整体平移一段距离，途中会扫过旁边的房间；
   不检查就会出现「融合房压在第三间房身上」（50 种子里 45 种报 `房间重叠` / `主出生图断连`）。
   修法：试贴后先验并集包围盒不踩任何其它活房间，踩了就回滚。
   另加一道 `layout.LinkCount < layout.RoomCount - 1` 的连通性门限（MST 必须真的连上每一间），
   以及**重试后期逐步收窄融合率**（最后 1/4 次尝试从 1.0 线性降到 ~0）：
   高融合率下房间数可能塌到 4 间散在 40×40 上、正交关系一次都建不起来（实测 seed 27 / fuse=0.75
   连续 32 次撞同一堵墙）。融合率是偏好，不是「宁可生不出地图也要融合」。

### 30.4 一处「重排」的设计反复（记录以备将来）

融合让房间变少，剩余房间若停在原格子会隔出大片空地 → 正交关系消失。
v4 早期版本试过 `Relayout`（按剩余房间数重新铺）和 `Repack`（居中塞进新槽位），
两者都会**破坏已融合的并集形状**：把合并出来的 L 形房整体平移到新槽位，它就和周围房间错开了，
实测 `fuse=0.5` 从 PASS 变成 PASS 但 `fuse=1` 房间总数掉到 0（全被挤出边界）。
**最终没有重排**，改用 ③ 的重试降级兜底。若将来要重排，前提是「重排后仍逐格校验正交相邻」。

### 30.5 验收

200 种子 **200/200**、抛异常 0、不同布局 200、不同边长 **34 种**、宽≠高房间 **1018/1124**、
融合房 **669**；`dotnet test` **560/560**；`dotnet build` 0 警 0 错；架构守卫 `errors=0`（50 warnings
全部来自于另一会话的 `scripts/host/ui/DebugUiStyle.cs`，与本任务无关）。

### 30.6 v5：面板只留两个变量 · 房间下限 10 · 墙圈计入尺寸（2026-11-14）

用户三条要求（原话）：

1. 「右侧可变量太多了。修改一下，全部改成随机无法拖动。场景大小可以设置。房间大小我不是说也是随机吗？
   而且核心的融合率也没有体现出来」
2. 「房间最小就是10格子」
3. 「我之前说的最核心的墙壁，也没有体现出来，我说了如果生成是10x10的房间，那么实际显示计算应该加入墙壁，
   变成12x12，上下左右各多出1行作为墙壁。」

#### 30.6.1 面板只剩两个滑条（`DungeonMap2DPanel`）

「可变量太多」不是界面问题，是**契约问题**：面板上每个滑条都是一个「用户会在意」的承诺，而房间数、
房间尺寸、特殊房数量都该由融合率和随机决定。现在只剩：

| 滑条 | 范围 | 默认 | 为什么保留 |
|---|---|---|---|
| 场景大小 | 48..160 格（步进 1） | **96** | 唯一真正需要人定的是「这一层有多大」 |
| 融合率 | 0..100%（显示），0..1（配置） | 50% | 用户点名的核心机制，必须能直接拖 |

其余全部由 `RollParams(seed)` 掷出（`SaltRolled = 0x7A11`），种子 =
`(sceneSize * 73856093) ^ (int)(fuse * 100 * 19349663)`，所以「同尺寸同融合率 = 同一张图」，
换场景大小或融合率就是另一张图。**默认场景从 56 提到 96** 是被尺寸下限逼出来的（见 30.7.2）：
房间下限 10 + 两侧墙圈 = 12 占地，56×56 连 8 间房都摆不下。

#### 30.6.2 房间下限 10 格，融合率抬高上限

`DungeonConfig.RoomSideFloor = 10`（单间地板边长下限，不含墙圈）。
融合率的作用从「只给上限」改成**同时抬下限和上限**：

```csharp
GrowthCells(f) = f <= 0 ? 0 : (int)(f * FuseSizeGrowthCells + 0.5f);   // FuseSizeGrowthCells = 6
EffectiveRoomSideMin = RoomSideFloor + GrowthCells(f);                    // 10 → 16
EffectiveRoomSideMax = max(RoomSideMax, EffectiveRoomSideMin) + GrowthCells(f);  // 14 → 22
```

用户口径「融合率越高越容易融合，房间尺寸理应越大容易相交」→ 抽中的房间本来就更大，
相邻两间更容易对面贴边。实测（`ladder`，96 与 128 两档网格 × 40 种子）：

| 融合率 | 房间地板边长（抽签区间） | 单间实测边长 | 融合房数/40 种子 |
|---|---|---|---|
| 0.00 | 10..14 | 10..13 | 0 |
| 0.25 | 12..16 | 12..26 | 40 |
| 0.50 | 13..17 | 13..17 | 40 |
| 0.75 | 15..20 | 15..20 | 40 |
| 1.00 | 16..22 | 16..21 | 40 |

**尺寸区间是「抽签」不是「夹紧」**：早先版本先抽 `[lo, hi]` 再 `clamp` 到格子容量，
结果所有房间都撞在上界上（实测「每间房都恰好 10×10」「恒为 16×16」）。现在把**采样上界**
先压到 `cellCapW`，再 `NextInt`。

#### 30.6.3 墙圈计入尺寸：10×10 地板 = 12×12 占地

用户要的是「生成 10×10 的房间，实际显示是 12×12」。落地方式是**结构性**的而不是加法式的：

- `DungeonConfig.RoomWallRingCells = 1`：单间地板四周各一圈墙。
- `DungeonMapBuilder` 先用 `Wall` 填满整张画布，再**只把 `room.Cells` 挖成 `Floor`** ——
  所以墙圈不是「额外画上去的」，而是「没被挖掉的」。地板挖多大，墙圈就在外面留多厚。
- 播种时按 `footprint = loSide + RoomWallRingCells * 2` 算容量，所以 96×96 场景装的是
  「12×12 的占地」而不是「10×10 的地板」。

实测两条互为印证的证据（`tools/dungeon_check`）：

```text
含墙占地：1523 间房，地板格 + 2 = 占地边长（边长×间数：15×646，16×800，17×677，18×446，19×200，32×77，63×77，79×123）
占地圈不是墙的房间：0 / 1523（每间房的占地圈都是实心墙/门洞）
```

`--fuse 0` 档（房间只抽 10..14 的原始区间）报告里直接写出
**「地板 10×10 → 占地 12×12 的房间数：24」**，占地边长分布从 **12** 起（= 地板 10 + 2）。

#### 30.6.4 新增的体检指标：每个房间四周恰好一圈墙

这是本轮唯一新增的**验收**手段，因为「看整张画布的外框」根本证不了这件事 —— 外框只有一圈，
而墙必须包住**每一间**房。`MapCheck.CountWallRingViolations` 逐房间逐格检查：

对 `room.Cells` 里每个地板格，取它八个方向的地图邻居（偏移量必须加在**布局空间**再 `ToMapX/Z` 换算，
否则整圈探针会一起偏出去），放行三类：

| 邻居 | 含义 | 处理 |
|---|---|---|
| `Wall` / `Obstacle` | 墙 | ✅ 正常 |
| `Door` / `SecretPassage` / `Corridor` | 墙上的**开口** | 放行并计入「门/秘道开口」 |
| 同房间地板（`RoomSalt == r`） | 还是这间房 | ✅ 正常 |
| 其它房间的 `Floor` | 两房地板直接贴在一起 | ❌ 漏墙 |

斜角单独处理：房间是 SDF 并集，凸角上与邻居斜对是**几何必然**，中间那两格各自都是墙、走不过去，
不算漏光。

> **两个踩过的坑（都是「拿错口径」，不是几何错）**
> ① `RoomSalt` 存的是房间在**布局数组里的下标**（`DungeonMapBuilder` 写的是循环变量 `r`），
>    不是 `room.Id.Slot`。自由尺寸布局会把被融合的草稿从数组里删掉，融合之后下标与槽位号就对不上 ——
>    用 `Id.Slot` 比会把「自己房间的格子」判成别人的，实测整片地板误报漏墙（200/200 样本全红）。
> ② 第一版把 `Corridor` 当漏光，于是每条走廊的转角都报错；走廊本来就是「墙上的洞」，
>    真正的漏光是**地板直接贴着地板**。

### 30.6.5 v5 验收

`dungeon_check --seeds 200 --map`（96 场景 / 融合率 0.5）：

```text
房间图生成尝试：200 / 200（失败 0）
连通性不合格：0 / 200（全部通过）
房间墙圈：漏墙样本 0 / 200，漏墙格 0，门/秘道开口 12984（每间房四周都是完整一圈墙）
占地圈不是墙的房间：0 / 1523（每间房的占地圈都是实心墙/门洞）
RESULT: 2D 地图连通性、房间墙圈与含墙占地全部通过。
```

`ladder`（网格 96 与 128 × 融合率 0/0.25/0.5/0.75/1 × 40 种子）10 格全绿、`planFail=0`，
融合房数在高融合率档恒为 40/40（见 30.6.2 表）。
`tools/dungeon_check` 的两套默认配置（`DungeonOptionsDefaults` / `BuildConfig`）已从
24×24 / 40×40 同步到 **96×96 / 房间 10..14**，否则工具量的是「装不下最小房间的老场景」，
全绿也不代表实机能开。

### 30.7 v6：重新生成必须真的重掷 · 房间不再是正方形（2026-11-14）

用户两条要求（原话）：

1. 「重新生成没有变化」
2. 「房间不应该是纯正方形，可以是任意形状的SDF函数」

#### 30.7.1 「重新生成没有变化」= 种子是滑条的纯函数

旧种子只有两个输入：

```csharp
int seed = (sceneSize * 73856093) ^ ((int)_fuseChance.Value * 19349663);
```

面板上的按钮**没有参与种子计算**，所以只要两个滑条不动，`RebuildNow()` 每次都重算同一个种子、
得到逐字节相同的地图 —— 按钮在数学上等于「重画一遍刚才那张图」。

修复是把「第几次按」当成第三个随机源：

```csharp
private int _reroll;                                     // 每按一次 重新生成 +1
private static int MakeSeed(int sceneSize, int fusePercent, int reroll)
    => unchecked((sceneSize * 73856093) ^ (fusePercent * 19349663) ^ (reroll * 83492791));
```

**两条要求必须同时成立，所以只能改一个方向**：

- 按钮 → `PressRegenerate()` → `RebuildNow(true)`，`_reroll` 自增，必然是新图；
- 滑条 → 防抖后的 `OnAnyValueChanged()` → `RebuildNow()`（`reroll` 不变），
  于是「同尺寸同融合率 = 同一张图」的可复现性没被破坏。

把 `_reroll` 也卷进滑条路径会立刻让「拖一下再拖回来」变成另一张图 —— 那是另一种形式的不可复现。

验收不靠肉眼，`DungeonMap2DDebugScene.ReportRegenDiffers()` 把 `ExportArt()` 连按三次取三份
字符串比对，并且对**旧公式**跑同一套探针做对照：

```text
旧公式：5 次按键 → 1 张不同的图
新公式：5 次按键 → 5 张不同的图
真机（--headless 跑 DungeonMap2D.tscn）：regen[三次按键 art=(8645,8649,8832) …=True]
```

#### 30.7.2 房间形状 = SDF 基元并集，不是矩形

「任意形状」不是往 `DungeonMapBuilder` 里加特例，而是**在源头上让形状不只有一块基元**。
`RoomDraft` 本来就是 SDF 并集语义（`DungeonSdf.SignedDistance` 取各基元最小值），
只是 v4/v5 每间房只 append 了一个 Box，于是并集退化成矩形。

新增 `GrowIrregularShape(draft, budgets, rng)`：在主矩形之外再 append 1~2 个副基元
（`Box` / `Ellipse`，`LobeShapeKinds = 2`）贴在主矩形某条边上，重叠比例 `LobeOverlapRatio = 0.5`
保证并集是连通的。

**为什么下游一行都不用改**：墙圈、门、连通性、道具摆放读的都是 `RoomDraft.Cells`（栅格化后的格集合），
它们从来不知道房间是不是矩形。形状的自由度只在这一层，于是「任意形状」是**加法**而不是重写。

#### 30.7.3 长出形状后必然踩到的五个坑（每一个都实测红过）

副基元在 SDF 空间里天然连通，但栅格化到格子网格后会碎掉。按出现顺序：

| 现象 | 实测规模 | 根因 | 对策 |
|---|---|---|---|
| 致命死角格 | 123/200 种子 | 副基元栅格化成一格宽的「脖子」尖端 | `KeepLargestOrthogonalComponent()`（BFS 4 连通只留最大块） |
| 死角格（残留） | 同上 | 上一步之后仍有 1 格孤零零的尾巴 | `PruneDanglingCells()`（反复删 ≤1 个同房间邻居的格） |
| 占地圈不是墙 | 246/1523 房间 | 用 `room.Bounds`（主矩形）而不是**真实格**的包围盒做融合判定 | `CellsBounds(...)` 全面替换 `Bounds` |
| 副基元越过走廊带 | 77/200 种子 | 房间顶满格子时仍从边沿长出 | `SetClipBounds(...)` 按四方向 `budgets[]` 硬夹 |
| 形状接缝留空洞 | — | 并集交界的凹角里留下不属于任何房间的格 | `SealHolesAgainst()` 逐圈往「碰自己不碰别人」的格长 |

`SealHolesAgainst` 里有两个必须做对的细节：

1. **认领要有仲裁**：两间房同时想封同一格时若都长、或都回滚，前者两间房相撞、后者谁都没封上
   → 种子直接生成失败（实测 123/200）。用 `SealId`（原房间序号 + 1）**大者赢**，
   确定且总量守恒。
2. **封完要再剪一次**：封洞会补出新的 1 格尾巴，所以 `PruneDanglingCells()` 必须在封完之后再跑一次。

另外 `Translate` / `MergeFrom` 也改成了「移动基元与 clip 边界后重新栅格化」而不是搬 `Cells` 数组：
逐格平移会让跨房间回滚把旧地板和新区间取并集，房间越滚越大乃至清空。

#### 30.7.4 一处**量错自己**的教训：占地判据的坐标系

修好形状后 `占地圈不是墙的房间` 一直在 **246/2646** 附近不再下降，而墙圈体检是 0。
把失败样本打出来才发现：一个房间「圈上非墙格」指向的**是另一间房的地板**，
且两间房互为对方的失败原因 —— 也就是说这不是漏洞，是两个判据对同一个几何事实给了两种结论。

根因有两层：

1. **坐标系混用**（真 bug）：`DistanceToRoomCells` 收到的 `mx/mz` 是**地图坐标**，
   而它拿去比的是布局坐标 `room.Cells[c].X`。两套原点之差加查表偏移一混合，
   实测 `maxD` 恒为 0 —— 于是每一格都被当成「贴着本体」，`d > ring` 那行永远不成立，
   判据形同虚设。修正后判据第一次真正生效，立刻暴露出第二批（32/392）真实结果。
2. **口径不一致**（不是 bug）：判据生效后剩下的破圈全部是**斜角相切**。
   `CountWallRingViolations` 早已按「斜角必然存在、中间两格各自是墙、走不过去」放行 diagonal，
   而 `MeasureFootprints` 没有同步这个口径。补上 `IsDiagonalOnlyContact` 后归零。

> 教训：**同一个几何事实不能有两套判据**。两份检查给出不同答案时，先问「哪一份的口径是对的」，
> 而不是去改生成器 —— 本轮 246 个「缺陷」里有 246 个是量错了，0 个是真的。

#### 30.7.5 形状采样轮次

单次形状采样有 `ShapeRounds = 4` 轮（`SeedBestIrregular`，用 `rng.Fork(SaltShape + round)`），
按 `ShapeScore`（单成员房间的包围盒面积 − 实际格数之和）取最优。分数越低 = 凹得越多 = 越不像矩形。

### 30.8 v6 验收

`dungeon_check --seeds 200 --map`（96 场景 / 融合率 0.5）：

```text
房间图生成尝试：200 / 200（失败 0）
连通性不合格：0 / 200（全部通过）
房间墙圈：漏墙样本 0 / 200，漏墙格 0，门/秘道开口 24583（每间房四周都是完整一圈墙）
含墙占地：2646 间房，地板格 + 2 = 占地边长（20×123，21×646，22×877，23×923，24×1692，25×646，26×77，27×154，28×77，30×77）
占地圈不是墙的房间：0 / 2646（每间房的占地圈都是实心墙/门洞）
房间形状：「非正方形」392 / 392，其中多基元 86，单基元非正方形 306，纯正方形 0
RESULT: 2D 地图连通性、房间墙圈与含墙占地全部通过。
```

- **占地边长从 20 起**：地板下限 10 格 + 两侧墙圈 = 20，用户「10×10 实际占 12×12」的口径在新形状下依然成立
  （边长只增不减，因为副基元只会往外长）。
- **非正方形 392/392、纯正方形 0**：判据是「包围盒内被占满且宽=高」才算正方形；
  一个凹角或一根副基元就不可能满足。（形状统计在 30 条种子 392 间房上量；200 条种子的
  `--map` 报告同时印刷形状行，但上表的 392 来自 30 种子那一次运行。）
- 其余门禁：`dotnet build` 0 警 0 错；`dotnet test` **560/560**；`check_architecture.ps1`
  `errors=0`（50 条 GS005 全在 `scripts/host/ui/DebugUiStyle.cs`，属另一会话的既有 warning）。

### 30.9 未做 / 下一步

- 走廊宽度仍固定 1 格（`RoomPlannerParts.CorridorBand`）。
- 环路仍未做：树没有环。
- 融合后**不重排**（见 30.4），因此融合率高时地图会变小、房间更挤——这是当前折中。

> 用户拿实际测试图打回 v2：「问题如下：1. 道路交叉 2. 每面墙有多个门。」
> 修改要求：「1. 道路不交叉 2. 每面墙只有一个门 3. 参考关键词，MST 房间最小生成树，正交嵌入平面图，平面图正交布局问题」。
>
> **这不是调参，是换模型。** §28 的自由撒点 + 独立最短路那一套，根上就无法满足这两条：
> ① 每条链路的走廊各自 Dijkstra 搜出来，两条走廊穿过同一片空地就必然交叉；
> ② 每个房间每侧最多连 2 条边、每条边开一个门，同一面墙自然长出两个门。
> 所以要满足，只能让**边的选取**和**走廊的位置**在结构上就被锁死。§28 的六步流程、SDF 并集、
> 隐藏房无特权、栅格化门禁**全部保留**，改的是「房间怎么摆、边怎么连、门怎么开」。

### 29.1 宏格：让几何先于随机

新增 `RectMacroGrid`（`readonly struct`，纯几何，无随机）。

- 地图切成 `Columns × Rows` 个**宏格**，每个宏格 = 一间房的基础占地。
- 一个宏格内部固定是 `[方屋 RoomCellWidth][自己右侧一格墙][共享车道 CorridorWidth]`，
  即 `StrideWidthCells = RoomCellWidth + WallThickness + CorridorWidth = 4 + 1 + 1 = 6`。
- 于是**相邻两个宏格之间恒定是「A 的墙 / 共享车道 / B 的墙」三格**，那条车道是两房**共用**的。
- `MinRoomSide = WallThickness * 2 + 1 = 3`，`Validate()` 在构造时断言，不合法直接抛。

**这条几何约束就是「道路不交叉」的全部证明**：走廊只可能出现在某条共享车道上，
而共享车道两两不相交（每条车道属于且只属于一对相邻宏格），所以两条走廊在结构上不可能交叉。
不需要事后检测、不需要绕障、不需要重试。

### 29.2 最小生成树：让边的条数先于布局

- 节点 = **房间块**（见 29.3 的融合），边 = 块在宏格网格上相邻。
- 在**块级邻接图**上跑 Kruskal（平局按格子序号打破，保证确定性），得到最小生成树。
- 树性带来两条结论，正好是用户要的两条：
  - **平面**：网格图的子图天然平面 ⇒ 走廊不交叉；
  - **度数 ≤ 4**：一个房间最多 4 条树边 ⇒ 最多占 4 面墙 ⇒ **每面墙至多一扇门**。

⚠ 边必须建在**融合后的块**上，不能建在单格上。建在单格上时，融合过的房间内部那些相邻格
也会被当成「待连边」，MST 会跑进房间内部去连——实测会生成房间中间套房间的怪结构。

### 29.3 融合 = 相邻宏格随机并块

用户要求「只要相交就融合为一个房间」「任意形状都可以」。宏格里房间格互斥、相交不可能发生，
所以融合律等价改写为：**相邻宏格按融合率并成一间更大的房**（1×2、2×2、L 形、十字形都长得出）。

- `ClusterCells` 用并查集：对每一对相邻宏格掷一次 float（顺序固定：格序号升序 × 先右后下），
  按 `(Roll, A, B)` 排序后只合并 `Roll < perEdge` 的边。
- ⚠ **`perEdge` 不能等于 `mergeChance`**。一个 `n` 格的区域约有 `2n` 对相邻宏格，
  要使「融合率 `p`」对应「约 `p` 比例的格并进别处」，需要 `2n × q = p × n`，即 **`q = p / 2`**
  （`MergeEdgeChance` 的实现就是 `mergeChance * 0.5f`）。
  第一版写成 `p / (1 - p)`（`p=0.5` 时 = 1.0）→ 每一对相邻宏格都合并 → 整层并成一条大长条，
  实测 200 个种子全败在「宏格里摆不出至少 2 间连通的房间」。
- ⚠ **融合出来的房间必须是连通的**。宏格并块之后，块内两格之间隔着「墙 + 车道 + 墙」3 格，
  如果只把各格的方屋格子加进 `Cells`、不补中间那 3 格，一个 2×2 融合房会是**四块互不相连的地板**。
  实测表现为：一个 10×4 的 Boss 房，格子在 0~3 列与 6~9 列各一坨，两扇门全落在后一坨上，
  `ReconnectAfterObstacles` 又把前一坨填回 `Wall` → 「房间 Combat 从起点走不到」。
  修法是 `RectMacroGrid.AppendBridgeCells(cellA, cellB, target)`，在 `BuildPlacement` 里对块内所有
  `i<j` 补一次桥接格。修前 200 种子 53 个抛异常，修后 **0 个**。

### 29.4 门：一面墙一扇，开在墙中间

- 一条链路有**两扇门**、落在**两面不同的墙**上（`doorA` 在 A 的墙上，`doorB` 在 B 的墙上），
  中间隔着那条共享车道。所以「每面墙一个门」自然成立，不需要额外约束。
- 门的落点仍是用户原话要求的「墙壁中间」：取共享墙的中点格。
- `DungeonMapBuilder.CarveLinkDoorHoles` 负责在两处门洞之间打通：
  以两个门洞为端点各拉一条**单宽轴对齐**的走廊（沿 `holeA.Z` 横走、沿 `holeB.X` 竖走），
  `Write(..., DungeonCellKind.Corridor, onlyIfWall: true)` 只凿墙、不覆盖地板。
  ⚠ **两扇门之间必须真的打通**：车道不是自动连通的，少了这一步就是「门开着但走不过去」。
  但也不需要 BFS/Dijkstra——两头各一条直线就够，因为几何已经保证它们在同一条车道上。

### 29.5 包围盒 vs 真实格子：这次是校验器用错了

`RoomPlan.Cells` 的文档写着「凡是要判断『这一格是不是这间房的』，都必须用它，
用包围盒就会把凹角里的空格算进房间」。v2 的 `DungeonValidation` 有两处违反了它：

| 函数 | 原判据 | 后果 |
|---|---|---|
| `Overlaps` | 包围盒相交 | 两个 L 形/十字形房**包围盒相交、格子一格不碰**（凹角错开），被判成「房间重叠」。修桥接格之后 200 种子里有 12 个栽在这里 |
| `LinkDirectionWithGap` | 包围盒求邻接 | 凹角里的空格被当成房间，邻接朝向会判错 |

现在两边都有 `Cells` 时一律**格子集合求交 / 用格子包围盒**；只有手工构造的假布局缺 `Cells` 时
才退回矩形（此时「严格小于」判定保证贴边不算重叠）。新增 `SpanOf(room)` 作为唯一取区间入口。

### 29.6 验收（判据必须能失败）

`tools/dungeon_check` 新增 `CheckMapInvariants`，只读**成品 `DungeonMap`**，不复用规划器内部逻辑
（否则就是「同一份代码自己验自己」）：

1. **道路不交叉**：每个 `Corridor` 格都必须落在某条链路巷子带（向外各扩一格）内。
   一条走廊若横穿房间主体、或两条走廊在别处十字交叉，它的格子就会跑到所有巷子带之外。
2. **每面墙一个门**：数地图上的**门格**，同房间同朝向 > 1 即失败。门表说一扇、图里凿出两扇也能抓。

实测（200 种子）：

| 指标 | 值 |
|---|---|
| 通过 `DungeonValidation` | **200 / 200** |
| 生成抛异常 | 0 |
| 不同布局数 | **200**（每种子确实不同） |
| 链路总数 | 1800（= 房间数 2000 − 200，即每种子恰好 n−1，MST 成立） |
| 门总数 | 3600（= 2 × 链路，每条链路两扇门） |
| 走廊跑出巷子带 | 0 |
| 同墙多门 | 0 |

- `dotnet test tests\BiuBiuOrigin.Tests.csproj`：**560/560 全绿**。
- `dotnet build`：0 错误 0 警告。
- `tools/check_architecture.ps1`：`errors=0`，warning 全部来自他人会话的 `DebugUiStyle.cs`。

⚠ **排查时踩到的坑（值得单独记）**：`Program.Run()` 原先在种子循环**外面**造一次
`PointRoomDungeonPlanner` 和 `GridContentPlanner`。它们持有的是**有状态**的随机流，
连续喂不同 seed 等于从同一串随机数里接着取 → `不同布局数 = 1`，而地图看上去张张不同，
极难发现。现在每颗种子都新造，种子值直接进随机流派生（`PlannerSeed + seed`）。

### 29.7 未做 / 下一步

- 房间形状仍是轴对齐矩形（含矩形并块）；`SdfKind.Ellipse` 已实现但宏格布局下用不上，
  保留给将来「非宏格」的变体。
- 走廊宽度固定 1 格（`RectMacroGrid.CorridorWidth`）；加宽需同时改 `StrideWidthCells` 与桥接格数量。
- 环路（用户没要求）目前完全没有：树没有环，所以地图没有回环路线。若要，需在树上额外加
  「非树边」并保证它仍在巷子带内——可行，因为巷子带两两不相交。

## 31. AI 工作流技能（`.claude/skills/`，2026-11-30 落地）

把 god-paint 的「工作流技能」入口复刻到本工程。目标不是换掉规则文档，而是让 agent 在开工 / 合并 / 推送时**自动触发**既有规则，而不是靠记得去读。

### 31.1 技能清单

| 技能 | 对应 god-paint | 职责 |
|---|---|---|
| `.claude/skills/session-workflow/` | `branch-release` | 规则 8 M1~M6 的可执行摘要：`main` 唯一主干、每任务一个 worktree（`../.worktrees/<会话名>`，分支 `session/<会话名>`）、`commit → finish`（内含 `dotnet test tests/BiuBiuOrigin.Tests.csproj` 门禁）`→ main 复跑 → stop → push`；当前 Ubuntu 24.04 用 bash + git 原生命令（遗留 Windows PowerShell 脚本仅作对照） |
| `.claude/skills/drive-task/` | `drive-UI` | `/drive-task <需求>`：读入口 → 拆 3~7 个可验收任务 → 写看板 → 申领 → 开 worktree → 按分工实现（`deepseek-coder` / `verify-green` 等）→ DoD → 合并推送；保留「能自动核验的不推给人」「人工检验点只写最终效果」 |
| `docs/tasks/BOARD.md` | `tools/tasks.py` + `docs/tasks*` | 唯一任务真源。纯 markdown，不引入工具与 hook；随任务 worktree 提交、合并回 `main` |

### 31.2 刻意不搬

| god-paint 技能 | 不搬原因 |
|---|---|
| `hipaint-ui-reference` | 绑定 HiPaint 反编译产物，本工程无此参考对象 |
| `module-ui` | 绑定其 Compose `BasePanel/BaseContainer` 框架，本工程 UI 走 Godot + `scripts/ui/**` |
| `device-connect` | 绑定 Android 真机 / adb 通道，本工程无真机链路 |
| `branch-release` | 绑定 `dev_* / v_*` 发版拓扑；本工程分支模型是 `main` + `session/*` worktree，见 `docs/rules/08` |

### 31.3 与既有文档的关系

- 规则真源仍是 `docs/rules/08-parallel-sessions.md` 与 `docs/rules/07-definition-of-done.md`；技能只是它们的入口摘要，冲突以规则文档为准。
- `AGENTS.md` §1 的开工顺序不变；技能不替代读 `ARCHITECTURE.md` 与对应 `docs/rules/NN-*.md`。
- 新增技能 = 在 `.claude/skills/<name>/SKILL.md` 写 frontmatter（`name` / `description`）+ 正文，并在本节与 `AGENTS.md` §9 登记一行。

## 32. ECS 3D 地图场景：2D 网格 → 实体 → 彩色方块（2026-11-30 落地）

### 32.1 一句话

`DungeonMap` 里的**每个格子 = 一个 ECS 实体**（`MapCell` + `Transform3`）；3D 场景只读 ECS 数据，
按格子类型分桶画彩色方块。屏幕上的每一块方块背后都有实体，**表现与数据不会漂移**。

### 32.2 数据流（单向）

```text
seed ──► DungeonGenerationPreset.For ──► FreeSizeRoomDungeonPlanner ──► DungeonMapBuilder
                                                                      │
                                                                 DungeonMap（逐格）
                                                                      │
                                          MapTileSpawnSystem.Load ◄───┘
                                                      │（帧末 CommandBuffer）
                                                      ▼
                                          <MapCell, Transform3> 实体
                                                      │（只读查询）
                                                      ▼
                                     TileBatchView.Sync(version) ──► 每类一个 MultiMesh
                                                      │
                                                      ▼
                                        scenes/main/DungeonWorld.tscn
```

### 32.3 组件契约

`MapCell`（`scripts/spawn/rooms/MapCell.cs`，零 Godot，测试工程直接编译）：

| 字段 | 含义 |
|---|---|
| `[Identity] Entity Owner` | 首字段；内核写入，业务侧不填 |
| `int X` / `int Z` | 地图列 / 行 |
| `DungeonCellKind Kind` | 2D 格类型（墙/地/门/走廊/障碍/密道） |
| `int RoomSlot` / `int DoorSlot` | 房间槽位 / 门槽位（-1 = 无） |

- **位置**：`Transform3.Position = TileGridSpace.Center(x, z, cellMeters)`，即格中心、Y=0。
- **OutOfGrid 不产出实体**（`MapCells.Collect` 跳过）：图外格不是真实格子。
- `MapCells.Collect` 是「DungeonMap → 组件」的唯一入口，行优先、与 `DungeonMap.Index` 一致。

### 32.4 系统：`MapTileSpawnSystem`

- `Load(in DungeonMap)` 只记快照并 `Version++`；真正的实体变更发生在下一帧 `OnExecute`。
- 一次换图 = **先收集旧 `MapCell.Owner` → `Commands.Destroy` → `Collect` → `Commands.Create + Set<Transform3>`**，
  全部走 `World.Commands`，帧末统一落地（J5）。
- 用 `MapCell.Owner` 取实体号，不另存「我创建过哪些实体」——否则就是第二个真源。
- 没有新 `Load` 的帧什么都不做（重复生成会造成幽灵格子，有测试钉住）。

### 32.5 视图：`TileBatchView`

- 分桶键 = `DungeonCellKind`，每类一个 `MultiMeshInstance3D`；一种类型 = 一次 draw call。
- `Sync(mapVersion)`：版本没变直接返回；换图才清空重建。
- 材质为 `StandardMaterial3D` 默认 **`PerPixel` 受光**（T59 起；此前的 `Unshaded` 让立方体读不出高度）。
- 几何比例（相对格边长，表现常量）：地面/走廊 `0.06`（压在 y=0 下方一半）、门/密道 `0.12`、墙/障碍 `0.55`。
- 颜色**不在这里定义**：2D 与 3D 共用 `TilePalette`，按房型/格类型取色（见 §47.11）；
  `TileBatchView` 只按 `TileStyle.ColorRgba` 分桶。

### 32.6 场景：`DungeonGame.tscn`（原 `DungeonWorld.tscn` 已于 T61 删除）

- 唯一 3D 入口是 `scenes/main/DungeonGame.tscn`（根脚本 `DungeonGameScene`，地图 + 人物同一条管线）。
  `DungeonWorldScene.cs` / `DungeonWorld.tscn` 是早期「只有地图」的平行入口，口径与 Map2D 不一致，已删除。
- 本节 32.1~32.9 描述的 `MapTileSpawnSystem` / `TileBatchView` / 预设链路仍然成立；
  方块的**颜色**自 T61 起改由 2D 同源的 `TilePalette` 注入（见 §47.11），不再使用本节旧配色表。
- 命令行：`--seed=N`（默认 1）、`--shot=<绝对路径>`（存 PNG 后退出）；运行时 `R` 换一张、`Esc` 退出。
- 自检行（首帧打印一次）：

```text
[Tile3D] cells=<SpawnedCount> buckets=<LastBucketCount> viewCells=<LastCellCount> kinds=...
```

`viewCells != cells` 时追加 `PushWarning`。实测（Windows 侧 Godot 4.7.2）：

| seed | cells | buckets | kinds |
|---|---|---|---|
| 1 | 11110 | 4 | Corridor:2, Door:7, Floor:6871, Wall:4230 |
| 2 | 12625 | 4 | Corridor:78, Door:8, Floor:5659, Wall:6880 |
| 7 | 10500 | 4 | Corridor:30, Door:10, Floor:4662, Wall:5798 |

三次 `viewCells == cells`；seed 2 的渲染截图确认房间地面、墙、门（黄）、走廊（绿）都按类型上色。

### 32.7 共享生成预设：`DungeonGenerationPreset`

用户口径：「这是正式场景的底座，后续所有地图都以这套系统运转」。

`DungeonOptions` 的默认值（24×24 格 / 4~8 格房）是 v4 规划器之前的口径，**所有种子都会抛
「连续 32 次尝试没能生出合法地牢图」**。唯一能生成合法图的是 2D 面板 `DungeonMap2DPanel`，
它内部有一套「种子 → 随机参数 → 三份 Config」的规则。

因此把该规则抽成 `scripts/spawn/rooms/DungeonGenerationPreset.cs`（零 Godot）：

```csharp
DungeonGenerationPlan plan = DungeonGenerationPreset.For(seed, sceneSize, fusePercent);
// plan.Dungeon / plan.Map / plan.Props / plan.Describe
```

- 2D 面板与 3D 场景**都只调它**；改随机规则只改一处。
- `MakeSeed(sceneSize, fusePercent, reroll)` 保留原哈希：滑条值 ⊕ 重掷计数，按「重新生成」必换图。
- 3D 场景用 `SceneSize=96`、`FusePercent=50`（与 2D 面板滑条默认值对齐）。

### 32.8 口径与坑（必须知道）

1. **`World.EntityCount` 是槽位高水位，不是活实体数**（`EntityIndex._recordCount`，只在释放尾部槽位时缩小）。
   换图时 `Commands.Create` 先预留新槽位、再执行销毁，所以换完图 `EntityCount` 可能是旧值 + 新值。
   **判断地图还剩多少格必须查 `Query<MapCell>`**，不能看 `EntityCount`。
2. `Entity.None` 是 `(index=-1, generation=0)`；`default(Entity)` 是 `(0,0)`，`IsNone == false` 但已死。
   断言「实体有效」要同时看 `Generation > 0`（或直接用 `World.IsAlive`）。
3. 颜色与高度比例是**表现常量**（带 `// arch-ok:`），不是玩法数值；玩法数值仍只来自 Excel。
4. 视图只读 ECS，**不回写**；碰撞/寻路等玩法后续查同一批 `<MapCell, Transform3>` 实体。

### 32.9 本轮未做（登记在案）

- **Props 未实体化**：建筑 / 奖励 / 可破坏 / 不可破坏物件仍是 `DungeonMap.Props` 数组，不进 ECS。
- **旧铺砖表路径**：`TileCatalog` / `config/tile_catalog.json` 自 T48 起已接进正式场景，
  目前决定模型的 `height` / `sunken`（以及无调色板注入时的兜底色）；`path` / `scale` / `rotationY`
  仍未接线，模型化铺砖是后续选项（见 §47.11 的口径说明）。
- `R` 键换图在无头运行下未实按（无法注入输入）；换种子走的是同一个 `Generate()` 路径，
  已用 `--seed=1/2/7` 覆盖。

## 33. 正式游戏场景 `DungeonGame.tscn`：人物 / 战斗接进 ECS 3D 地牢（2026-11-30 落地）

### 33.1 一句话

`DungeonWorld` 只有地图，`CharacterSession` 只有人物。正式场景 = **同一个 `World` + 同一条 `SystemPipeline`**
上同时装 `MapTileSpawnSystem` 与按变体模块装配的角色系统族；地图与角色共享同一次命令提交与同一条帧序。
屏幕上的每块方块、每个人物的每一步，都还是 `<MapCell, Transform3>` / `<Transform3, Velocity>` 那两个真源。

### 33.2 装配顺序（顺序即契约）

```text
_Ready
 ├─ World + SystemPipeline；Add(MapTileSpawnSystem)          ← 只加、不 Build
 ├─ Generate()：DungeonGenerationPreset → Planner → DungeonMapBuilder → Load
 ├─ 出生格 = MapCells.TryFindSpawnCell(map, 地图中心)
 ├─ CharacterContentSet.BuildFromGeneratedFiles() + CombatContentTable.Build()
 ├─ Camera3D（MakeCurrent）                                   ← 构图交给会话的俯视跟随 rig
 ├─ new CharacterSession(同一 world、同一 pipeline, …)         ← 它 Add 角色系统并 Build
 │     └─ PlayerBorn += e => EnableMoveDriving(e)             ← 缺这一步 WASD 不动
 ├─ TileBatchView(world, Tiles, cellMeters)
 └─ 左下角地图信息 Label（人物 HUD 由会话自己建，两者不叠）

_Process(delta)
 ├─ _session.Tick(delta)         ← 七阶段管线 + 命令提交 + 视图桥 + 相机/准星/HUD
 └─ _view.Sync(_spawn.Version)   ← 必须在 Tick 之后：地图实体在帧末命令提交里才落地
```

命令行：`--seed=N`（默认 1）、`--variant=<id>`（默认 `test_hero`）、`--shot=<绝对路径>`（存图后退出）。
交互：`R` 换一张、`Esc` 退出。

### 33.3 出生点与换图挪人

- `MapCells.TryFindSpawnCell(in DungeonMap, preferredX, preferredZ, out x, out z)`：
  优先 `Floor`（真房间地面），整张图没有 Floor 才退到 `Door`/`Corridor`；
  欧氏**平方**距离最近，并列取 `z*Width+x` 最小 —— 同一张图 + 同一个偏好点永远同一格。
- `R` 换图：新图的墙可能正好压在玩家身上。格子索引要等**下一帧 Tick** 里才按新图重建，
  所以 `Generate()` 只置 `_relocatePending`，Tick 之后再用 `TryFindNearestWalkable` 把人挪到最近可走格。

### 33.4 按格坐标查地图：`MapTileSpawnSystem` 的稠密索引

索引 `_cellEntities[z*Width+x]` 存的是 `World.Commands.Create` 返回的**预留句柄**（帧末才落地），
每次换图整体重建；查询一律先 `IsAlive` 再读 `MapCell`，所以「预留未落地」「已销毁」「OutOfGrid」都会正确判为查不到。

| API | 语义 |
|---|---|
| `TryGetCellKind(x, z, out kind)` | 越界 / 无实体 / 实体已死 → false |
| `IsWalkable(x, z)` | 查到活格子且 `MapCells.IsWalkable(kind)`；越界一律 false |
| `TryFindNearestWalkable(x, z, maxRadius, …)` | 切比雪夫逐环、每环 z→x 升序，确定性 |

**为什么不另建一份格子真源**：`MapCell` 实体就是真源，索引只存实体句柄；碰撞/寻路以后查同一批实体（§32.8-4）。

### 33.5 本轮结清的四个既有缺陷（都不是本场景引入）

| # | 症状 | 根因 | 判据（怎么发现的） |
|---|---|---|---|
| 1 | 任何场景按 W/S 都没反应 | `PlayerInputIntentSource` 找 `actor_move_forward/back`，`project.godot` 只有 `actor_move_up/down` | `InputMap` 里根本没有那两个动作，`IsActionHeld` 恒 false 且不报错 |
| 2 | 所有场景里人物都**看不见**（HUD 正常） | `BuildViewStyle` 在 `ColorHex` 为空时仍用 `Colored(...)`，而 `Colored` 硬写 `HasColor=true` → 白模材质 `(0,0,0,0)` 全透明 | 截图中心区域 94.7% 是地板色；修正后红色胶囊可见 |
| 3 | 距世界原点 >200m 的实体永久隐藏 | `TransformBridge` 的剔除原点固定在**构造时**的相机位置（此时相机在原点），576m 大地图上必然踩到 | 出生在 `(303,0,333)`：`synced=1 culled=0`，节点却停在原点；改为 `cullingOriginProvider` 每帧读相机 |
| 4 | **人物不会移动、不会瞄准、子弹不飞、命中不结算** | `characters.xlsx/Assemblies.Modules` 写的是**能力位词**（`Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`），而宿主用 `modules.Contains(CharacterModules.Move)`（=`move_standard`）/`Aim`（=`aim_cursor`）/`Fire`（=`fire_primary`）判门。两侧词汇永不相等，于是**移动、瞄准、命中三组系统从来没被 Add 进管线**；宿主对未知模块名**静默忽略**，没有任何报错（**由 T9 任务在 v51 修掉**） | 探针里 `MoveIntent=(-1,0) mag=1`、`hasAim=True`，但 `Velocity` 恒 0；打印 `PipelineDiagnostics` 只看到 `input_* / dash_impulse`，`move_standard` 与 `aim_cursor` 不在其中。合并 v51 后同一探针立刻出现 `move_standard[MoveAim,Movement] aim_cursor[AimAtCursor] fire_primary[...]` |

> **方法记**：这四条都不是「本场景写错了」，而是**既有场景里一直存在、只是没人量过像素/动作名/系统清单**的静默失效。
> 第 2 条尤其典型：实体数、视图号、`hasView=True` 全部正确，唯独画面上什么都没有 —— 只能靠读像素定案。
> 第 4 条更隐蔽：意图、装配、技能全部"看起来正常"，唯独没有任何系统消费意图 —— **能证明"装了"的只有管线自己的系统清单**，
> 所以 `PipelineDiagnostics` 这类读数必须随场景一起留下（不是临时调试代码）。

### 33.6 自检与验证

```text
[Hero] 出生 entity=0:1 hasView=True rentedViews=1 pos=303.00,0.00,333.00 血量上限=130
[DungeonGame] hero=True variant=test_hero cell=(50,55) cellKind=Floor cells=11110 viewCells=11110 buckets=4 kinds=Corridor:2,Door:7,Floor:6871,Wall:4230
```

`--shot` 截图：人物（红色胶囊）站在地板格中心，左上角人物 HUD、左下角地图信息、右下角技能槽、屏幕中心准星。
**截图必须等 10 帧**：视图桥首帧 `alpha=0`，人物位置第二帧才写对，而 `GetViewport().GetTexture().GetImage()`
读到的是**上一帧**纹理 —— 等 2 帧会拍到人物还在原点的空画面（实测）。

### 33.7 墙体阻挡：`TileCollisionSystem`（T15 落地）

`scripts/actor/TileCollisionSystem.cs`，零 Godot，`[UpdateInGroup(FixedUpdate)]` + `[UpdateAfter(MovementSystem)]`：

- **查询** `<Transform3, Velocity, Hurtbox>`，但只处理**有 `IncomingDamage`** 的实体 —— 子弹同样带 `Hurtbox`，
  必须能飞出房间，不能被钉在墙上。
- **判据同源**：直接查 `MapTileSpawnSystem.IsWalkable`（§33.4），不碰 Godot 物理、不另建格子真源。
- **按轴回滚**：`MovementSystem` 先积分，本系统用 `pos - vel*dt` **反推移动前位置**（与积分公式互逆，零额外状态；
  另存 `PreviousPosition` 组件就是第二个真源）。墙在 X 轴 → 回退 X 并清零 `vel.X`，沿 Z 继续滑；
  斜撞墙角按速度分量大的一轴回退；两轴都撞则整体回退。
- **卡墙自愈**：回滚后仍在实体格里（换图后墙压在人物身上、被击退进墙）→ `TryFindNearestWalkable` 挪到最近可走格，
  否则之后每一轴都撞、会永久锁死。
- 半径暂不参与判定：6m 格下"位置留在格内"已足够；半格精度的胶囊贴墙留作后续项。

**验收**：
- 单测 `tests/Actor/TileCollisionSystemTests.cs` 6 例（X/Z/障碍/图外各一、子弹不阻挡、卡墙自愈），
  全量 **595/595**。
- 场景探针 `--wall-probe`：在出生点附近按切比雪夫环搜索「贴着不可走格的走格」，把人物挪过去、
  伪造 180 帧朝墙输入（走真实的意图→移动→阻挡链路），实测
  `wallProbe blocked=True distance=2.996 frames=180 target=(45,52) from=(46,52) to=(46,52) blockedCount=1` ——
  走了整整一格半径 3m 却仍停在原格，且碰撞系统确实拦过至少一帧。

### 33.8 战斗接缝：施放原点与鼠标瞄准（T16 落地）

两处「组件/契约都写好了，但没人接」的断点：

| 断点 | 修法 |
|---|---|
| `SkillCastSystem.RefreshChunkOrigin(int)` 是**空壳**（把三个字段写成 0）且全仓 0 个调用点 → `ctx.Origin` 恒为 `(0,0,0)`，所有子弹/特效从世界原点出膛 | `Execute` 里在真正施放的分支按施放者取：`World.TryGet(owner, out Transform3 t) ? t.Position : Vector3.Zero`；删掉死字段与空壳方法 |
| `AimTarget` 的组件文档写明「宿主写 `Point` 并置 `HasTarget`」，但 `CharacterSession.OnWorldPointChanged` 是空实现 → `Point` 从未被写、`Direction` 永远是装配初值 `+Z`，鼠标怎么动都朝同一方向 | `Tick` 的 ② 与 ②b 之间新增 ②a：`_cursorAim.HasWorldPoint` 时把世界点写进 `AimTarget.Point` 并置 `HasTarget=true`（宿主是唯一写入方，系统只做夹取/平滑） |

**验收**：`--fire-probe` 跑 30 帧 `PressPrimaryForSmoke()`（真实技能链路），实测
`fireProbe bullets=2 maxY=0.000 minOriginDist=440.232 casts=2 ok=True` —— 子弹在人物附近出膛（离原点 440m，不再是 0）、
Y 恒 0（水平面推进）。新增 2 个单测钉住「`ctx.Origin` = 施放者位置、且施放者移动后跟着变」，全量 **597/597**。

> **如实登记**：鼠标世界点在 headless 下不存在（没有窗口/鼠标射线），所以「鼠标怎么动、子弹就朝哪飞」只能由人工在 Windows 上验；
> 自动证据到此为止：组件写入路径 + 技能消费 `ctx.Origin` 都已钉住。

### 33.9 正式入口（T17 落地）

`project.godot` 的 `[application]` 增加：

```ini
run/main_scene="res://scenes/main/DungeonGame.tscn"
```

从现在起 **F5 打开的就是正式游戏场景**（此前 `run/main_scene` 为空，任何场景都得手填路径）。
验证方式：headless **不带场景参数**跑一次，仍出
`[DungeonGame] hero=True ... cells=11110 viewCells=11110`。

### 33.10 剩余债务（登记在案）

- **Props 未实体化**：建筑 / 奖励 / 可破坏物件仍是 `DungeonMap.Props`，不进 ECS（§32.9 同）。
- **碰撞只看格、不看半径**：人物位置留在格内即算合法，胶囊可以贴进墙面半格；6m 格下可接受，细分格宽前要补。
- **子弹不撞墙**：`TileCollisionSystem` 只处理带 `IncomingDamage` 的实体（子弹必须能飞出房间）；墙面对子弹的阻挡是后续玩法。
- **换图不重生成人物**：按 R 换图只把人物挪到最近可走格，血量/冷却等运行期状态保留（调试场景口径）。

### 33.11 操作接入 ECS：相机基组件 + 屏幕基移动系统（2026-11-30 落地）

**用户报告**：「人物无法移动，朝向无法跟随鼠标」＋「操作需要 ECS 思想」。

**取证方式（只读探针，判据读数值不看画面）**：临时 `--input-probe` 用 `Input.ParseInputEvent` 注入真实
`InputEventKey`（与 OS 按键走同一条 InputMap 匹配路径，不是 `Input.ActionPress` 的捷径），再读回
`ActorIntent → MoveIntent → Transform3` 与鼠标世界点。结论：**链路本身是通的**（D 键 2 s 走 3.75 m），
但方向与朝向有三处确定缺陷：

| 缺陷 | 现象 | 根因 | 修法 |
|---|---|---|---|
| W/S 相反 | 按 W 得到 `y = -1`，往屏幕下方走 | `ReadMove()` 把「前」传给了 `Axis(negative, positive)` 的 negative 参数 | 改为 `Axis(Back, Forward)` |
| 「屏幕上方」取错轴 | 正俯视时该向量靠 1e-8 浮点残差才没退化成零 | 用相机 `GlobalBasis.Z`（**相机背面**）当地面前向；俯角 90° 时它竖直向上，地面投影为零 | 改用 `GlobalBasis.Y`（相机上方）的水平投影——任何俯角都指向屏幕上方 |
| 朝向偏 90° | 箭头/鼻子指的方向与准星差 90° | 视图层把前方建在 **+X**，而 `MoveAimSystem.LookTowards` 的约定是 **+Z 为前** | `BuildArrowMesh` 箭尖改 +Z；「鼻子」挪到 +Z |

**ECS 化（用户第 2 条要求的落点）**：删除宿主里「逐实体补 `MoveIntent`」的
`DriveMove / DriveMoves / EnableMoveDriving / _moveDriven`，改成组件 + 系统：

```text
宿主（唯一碰相机的地方）                系统（零引擎依赖）
GlobalBasis.X / .Y ──► CameraFrame 实体 ──► ScreenMoveIntentSystem
                       (Right/Forward/Valid)   │ 只驱动 Control == PlayerInput
                                               ▼
                                         MoveIntent.Velocity/Magnitude
                                               ▼
                                    MoveAimSystem → Velocity → MovementSystem
```

- **`CameraFrame`**（`scripts/core/ecs/components/OfficialComponents.cs`）：屏幕右 / 屏幕上方（世界水平单位向量）
  + `Valid`。宿主每帧在 `_fixed.Tick` 之前写一次；没有相机时写 `Valid = 0`，系统据此整帧不驱动。
- **`ScreenMoveIntentSystem`**（`scripts/actor/`，`[Module("move_standard")]`、FixedUpdate、
  `[UpdateBefore(typeof(MoveAimSystem))]`）：读 `CameraFrame` + `ActorIntent`（Q16），写 `MoveIntent`。
  **只驱动 `ControlScheme.PlayerInput`**；AI / 脚本的 `MoveIntent` 由它们自己的来源负责，原样保留。
- 「哪些实体受键鼠控制」从此由组件（`ActorIdentity.Control`）表达，宿主不再维护实体清单；
  **新增一个受控实体，宿主 0 行改动**。
- 判据：`tests/Characters/ScreenMoveIntentTests.cs` 3 例（旋成世界方向 / AI 不被覆盖 / `Valid=0` 不驱动）；
  `CombatPipelinePlan.NonCombatSystems` 登记 `ScreenMoveIntentSystem`（反向断言「每个 `new XxxSystem()`
  都必须登记」会当场红）。

**实测**（`DungeonGame` headless + 真实 `InputEventKey`）：D → `moveWorld=(1,0,0)`（屏幕右）；
W → `drive=(0,1)`、`moveWorld=(0,0,-1)`（= 相机上方），两次各走 3.7 m。
`dotnet build` 0 错 0 警；`dotnet test` **600/600**。

**边界（如实登记）**：怪物目前没有任何系统写 `MoveIntent`（`AiIntentSource` 只写 `ActorIntent`），
所以它们会转向、不会移动；本系统刻意不碰 AI 实体，等 AI 移动系统落地时再补。

**为什么改成启动即抛（2026-11-30）**：用户报灰盒场景「人物完全不动」，根因不在代码——`data/generated/characters.json`
是旧生成物，`Assemblies.Modules` 还写着能力位词 `Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput`，于是
`move_standard` / `aim_cursor` / `fire_primary` 等模块全都没被注册，移动/瞄准/输入系统族**整族不运行**。
`Install()` 原来只对每个缺模块 `GD.PushError` 一行然后带着半套系统继续跑，表现为「能开火但不能走」直到这次
连开火也没了——玩的人只会说「操作坏了」，没人会去看日志。而 `data/generated/` 是 `.gitignore` 的生成物，
**旧检出的 JSON 不会随代码更新**，所以这个坑会随仓库被检出无数次。现在缺任何模块**直接抛
`InvalidOperationException`**，消息里点名缺的模块、说明「旧生成物」这一最常见原因，并给出
`python -B tools/data_pipeline/gen_content_json.py` 重新生成命令——把「玩法静默坏掉」变成「起不来 + 怎么修」。
实测：修复前灰盒日志 `modules=Stat,Skill,...` + 7 条模块 ERROR；重新生成后 `modules=move_standard,aim_cursor,...`、自检 ok。

### 33.12 准星旁的朝向箭头（2026-11-30 落地，T24）

**用户报告**：「准星旁箭头方向错误」。

**根因**：`HudModel.AimAngleDeg` 的约定是「0 = 屏幕右，顺时针为正」（屏幕坐标 Y 向下），
而 `CharacterSession.AimAngleDegrees()` 直接返回世界偏航角 `atan2(forward.X, forward.Z)`
（0 = 世界 +Z、+90 = +X）。正俯视时世界 +Z 是**屏幕下方**，于是箭头整体偏 90°。

**修法**：新增零引擎依赖的纯函数 `Game.Core.Camera.AimScreenAngle.Degrees(aimWorld, screenRight, screenUp)`：
` sx = dot(aim, Right)`、`sy = -dot(aim, Forward)`（`Forward` = 屏幕上，屏幕 Y 向下取反），
`angle = atan2(sy, sx)`。屏幕基直接读宿主每帧写好的 `CameraFrame`（§33.11），所以**相机转到任何角度都对**，
不依赖「世界 +Z 一定朝下」这种假设。带符号零（`-0`）在函数内归一，避免 `-180°/180°` 两个等价值在日志里漂。

**判据**：`tests/Characters/AimScreenAngleTests.cs` 覆盖四象限（+X/+Z/-X/-Z → 0/90/180/-90）、
相机转 90°、两类退化（零瞄准 / 零屏幕基）；全量 **612/612**。

> **2026-11-30 追加（T31）**：HUD 的屏幕中心准星（连同这支朝向箭头）**默认不再绘制** —— 用户要求「只保留鼠标位置」。`CharacterSession` 构造 HUD 时显式 `ShowCrosshair = false`，同时 `GameViewOptions.HideOsCursor` 默认改为 `false`，瞄准位置只由系统鼠标指针表示。本节的换算逻辑与用例保留，需要时把 `ShowCrosshair` 打开即可恢复。

### 33.13 常驻 debug 面板：FPS + 摄像机角度（2026-11-30 落地，T25）

**需求**（用户原话）：「debug 下常驻一个 debug 面板：先暂定 fps 和摄像机角度」。

**做法**：新增 `scripts/host/debug/DebugOverlayPanel.cs`（`CanvasLayer`，`Layer = 100` 压在 HUD 之上；
一个 `Label`，右上角、不接收输入、深色描边保证任何背景可读）。`Refresh(fps, pitch, yaw)` **原地覆写文本**，
不重建节点。数值来源：`Engine.GetFramesPerSecond()` 与 `_camera.GlobalRotationDegrees`（pitch = X、yaw = Y）。

**挂载点**：`TrainingRoomScene`（训练房 + 灰盒继承）与 `DungeonGameScene`，均在 `_Ready()` 末尾、
`OS.IsDebugBuild()` 为真时创建；`TrainingRoomScene` 另给 `[Export] ShowDebugPanel` 便于关掉。
自检统一走 `PrintDebugPanelSelfCheck()`（protected，灰盒覆写自检输出后也要调）。

**判据**：headless 灰盒日志
`[DebugPanel] fps=1.0 camPitch=-90.0 camYaw=-0.0 text=FPS 1.0|相机 pitch -90.0°  yaw -0.0°`；
窗口运行时面板常驻右上角、数值每帧刷新（人验）。

### 33.13.1 面板加上 git 版本号（2026-11-30，T30 跟进）

用户要「面板加 git commit，方便对照版本」。`DebugOverlayPanel.ResolveGitCommit()` 直接读仓库里的 `.git`：

- `.git` 是**目录**（普通检出）：读 `.git/HEAD` → `refs/heads/<branch>`；引用被 pack 时读 `.git/packed-refs`。
- `.git` 是**文件**（git worktree，即本工程的会话工作区）：读 `gitdir: <path>` 指向的实际目录，
  HEAD 在 worktree 私有目录、引用在 `commondir` 指向的公共仓库目录——两处都查。
- 读不到（例如导出包不带 `.git`）返回 `unknown`，面板照常显示。

同时把面板的创建条件从 `ShowDebugPanel && OS.IsDebugBuild()` 收敛为 `ShowDebugPanel`
（用户反馈「手动启动灰盒也没有面板」，不再依赖 `OS.IsDebugBuild()` 的取值），并在挂载时打一行
`[DebugPanel] attached git=<短哈希>`。实测面板第四行 `git 559ec0f` 与 `git rev-parse --short HEAD` 一致。

### 33.14 左键开火：真实鼠标事件探针 + 面板计数（2026-11-30 落地，T26）

**用户报告**：「人物左键没反应」（追问确认：既没子弹也没闪光；项目本身没有音效）。

**先取证再改**：新增 `--click-probe`（训练房/灰盒可用）。它用 `Input.ParseInputEvent` 注入**真实**
`InputEventMouseButton`（ButtonIndex = Left），然后逐段读回：

```
[ClickProbe] action events=2 kinds=InputEventMouseButton(button=1);InputEventJoypadButton;
[ClickProbe] f=5 isActionPressed=True isActionHeld=True intent=pressed=0 held=2 weapon=fireRequested=False cd=0.00 casts=1
[ClickProbe] done bullets=1 casts=1 ok=True
```

结论：**「真实鼠标事件 → 动作状态 → ActorIntent → WeaponTriggerSystem → SkillCastSystem → 子弹」整条链是通的**，
一次点击产 1 发子弹。也就是说代码侧没有断点；剩下的可能是「窗口没拿到点击」或「子弹太小看不见」。

**为了让这件事以后能自证**，debug 面板（§33.13）加了一行 `开火 casts=N  子弹=M`：
点一下左键，`casts` 与 `子弹` 各 +1 = 输入与开火都到了；数字不动 = 点击没进游戏（窗口焦点问题）。
`--click-probe` 本身保留为回归探针（真实鼠标事件必须至少产出一颗子弹）。

**如实登记的边界**：本轮没有改开火的视觉表现（子弹仍是默认白模胶囊）；如果面板数字在涨而屏幕上看不到，
那是「子弹太小/配色不显眼」的表现问题，不是开火没接上。

### 33.15 debug 面板收起/展开 + 相机参数热调 + 自由漫游相机按钮（2026-11-30 落地，T32）

**需求**（用户原话）：「debug 面板能展开收起。然后相机参数能调整」「同时接入 debug 相机按钮，按下后切换到 debug 漫游相机」。

**面板折叠**：`DebugOverlayPanel` 增加 `Collapsed` / `ToggleCollapsed()`。展开态 = 五行（FPS / 相机参数 / 开火 / git / 按键提示）+ 一个「自由相机：关/开」按钮；
收起态 = 单行 `FPS 59.8 · git 559ec0f · F3 展开`，按钮隐藏（高度 148 → 36）。文本右对齐，宽度固定 400px。

**相机热调**（`DebugCameraKeys`，按键走场景 `_UnhandledInput`）：

| 键 | 作用 |
|---|---|
| `F3` | 收起 / 展开面板 |
| `[` `]` | 正交可见高度 ∓/± 1m（2..80） |
| `,` `.` | 俯仰 ∓/± 5°（10..90） |
| `;` `'` | 偏航 ∓/± 5° |
| `-` `=` | 相机距离 ∓/± 1m（2..60） |
| `0` | 恢复启动时的机身设置 |

实现：`CharacterSession` 暴露 `CameraSettings`（读 `TopDownCameraRig.Settings`）与 `ApplyCameraSettings(in CameraRigSettings)`
（→ `TopDownCameraRig.ApplySettings` → `ApplyStaticProjection`），所以改完当帧生效，不重建任何东西。

**自由漫游相机**（`DebugFreeCameraController`，面板按钮触发，F1/F10 的 `debug_free_camera` 动作仍保留）：
- 进入：`SuspendFollowCamera` 停掉跟随装置 → `InputIntentSource.ForceInput(零意图)` 冻结玩家 → 用当前机位构造 `DebugFreeCamera`
  （自动切透视投影）；右键拖拽转视角（`ReceiveMouseLook`）。
- 退出：解除冻结 → `ResumeFollowCamera()` → **再 `ApplyCameraSettings(当前设置)`**。
  最后这步是必须的：`TopDownCameraRig.SnapTo()` 只写变换，不会把 `Perspective` 改回 `Orthogonal`，少了它会退出后一直是透视。

**判据**：headless 灰盒自检
`[DebugPanel] … ortho=14.0 pitch=90.0 yaw=0.0 distance=12.0 freeCam=off state=Inactive text=…|F3 收起 [ ]视野 , .俯仰 ; '偏航 - =距离 0重置`；
窗口截图（gl_compatibility）确认面板五行 + 「自由相机：关」按钮都渲染。人验：F3 折叠、按键改视角、按钮切自由相机。

**边界**：`TrainingRoomScene` 基类 `EnableFollowCamera = false`，其相机不是跟随装置，`CameraSettings` 为 null →
该场景只有 F3 与自由相机按钮生效；灰盒（覆写为 true）与 `DungeonGame` 全部生效。

## 34. 开火链路收敛：武器触发节奏接回技能路径（2026-11-30 落地）

### 34.1 一句话

仓库里曾经并存两套开火实现：正式场景走「技能路径」，但完全不读武器的 `Trigger / FireDelay / ChargeTime`；而读这三列的 `WeaponFireSystem` 只有测试构造过。本轮把三列接进正式管线，让「改表 → 手感变化」重新成立。

### 34.2 现在的链路（顺序即契约）

```text
ActorIntent(PressedMask/HeldMask)
  │
  ├─ WeaponTriggerSystem   Update，[UpdateBefore(SkillCastSystem)]，模块 fire_primary
  │    Query<WeaponState, ActorIntent>
  │    WeaponContract.Trigger/FireDelay/ChargeTime + WeaponState(冷却/蓄力/弹药)
  │    → WeaponFireRules.Evaluate
  │    → WeaponState.FireRequested（只在本帧为 true）
  │    → 推进冷却、累加蓄力、扣弹药
  │
  └─ SkillCastSystem   Update
       pressedMask |= 1 << (PrimaryAttack-1)   （当 FireRequested）
       → 槽位冷却 / 法力门控（通用，与武器无关）
       → FireProjectileSkill.Cast → Commands.CreateDeferred 子弹实体
```

- `WeaponState` 的冷却 / 蓄力 / 弹药 / `FireRequested` 只有一个运行期写入方：`WeaponTriggerSystem`（J1）。
- `SkillCastSystem` 只读一个布尔位，不知道 Auto / Semi / Charge 的区别；技能冷却与法力仍是通用门控。
- `FireProjectileSkill` 不感知 Trigger：它只管伤害 / 弹速 / 射程 / 穿透 / 散布与子弹铸造。

### 34.3 为什么不是「子弹是 weapon 的组件」「weapon 子类开火」

- **子弹是独立实体**（`DamageProfile / ProjectileMotion / Transform3 / Velocity / Lifespan / Hurtbox / Team / SpawnTrace / ContentSlot`），不是武器组件里的字段。组件是非托管定长值，不能持有实体（J2）；「射出子弹」= 生成新实体。
- **武器不是实体，也没有代码类**：它就是 `combat.xlsx` 的一行 `WeaponContract`；射手身上挂 `WeaponState`（契约槽位 + 节奏状态）与 `MuzzleLaunch`（枪口/散布/弹数）。
- **「开火是人物动作」保留**：输入 → `ActorIntent` → 技能槽；Trigger 只决定「这一帧允不允许」，不另起一条执行路径。

### 34.4 已生效 / 未生效（如实登记）

已生效：`Auto` 按住按 FireInterval 连发；`Semi` 边沿单发；`Charge` 按住蓄力、松开当帧发射；冷却与有限弹药阻挡。

未实现（不臆造）：
- `Burst` 仍是一次点击一发 —— `combat.xlsx/Weapons` 没有 BurstCount / BurstInterval 列，代码里不凭空造节奏；
- `Hold` 每 FireInterval 授权一次，没有「持续结算」；
- `Triggered / Manual` 仍不响应输入（由事件/脚本驱动，目前没有调用方）。

数据口径：技能行 `CooldownSeconds` 与武器 `FireInterval` 同时门控，有效射速 = 两者较大者；两处数值由策划保持一致（当前 `test_hero`：0.15 vs 0.12）。

### 34.5 验证

- 新增 `tests/Combat/WeaponTriggerSystemTests.cs` 5 例：Auto 按住 1 秒恰好 5 发（0.2s 间隔）、Semi 按住只 1 发、Charge 按住 0 发 / 松开 1 发、冷却内不授权、1 发弹夹打空后不再授权。
- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **602/602**；架构守卫 `errors=0`（50 条既有 GS005 warning）。
- Godot headless `-- --fire-probe`：`[DungeonGame] fireProbe bullets=2 maxY=0.000 minOriginDist=441.060 casts=2 ok=True`，退出码 0。
- 计划守卫：`WeaponTriggerSystem` 已登记进 `CombatPipelinePlan.FireModuleSystems`；缺 combat 内容源时与 `ProjectileMotionSystem` 一起出现在缺件清单。

### 34.6 剩余

- **T20**：删除 `WeaponFireSystem`（职责已被本系统取代）与 `PrimaryAttackModule`（未注入必需内容源，一调用就抛）；`CastSystem/CastQueue` 目前只被用例使用，需收敛为「工厂等价性 API」或改用例直调 `EcsObjectFactory`。
- **数据双源**：`FireInterval`（combat.xlsx）与 `SkillLoads.CooldownSeconds`（characters.xlsx）都在门控射速，长期应收敛到一处。


## 35. 死路清理：删掉「武器自己开火」的第二条链路（2026-11-30 落地，T20）

### 35.1 删了什么（运行期 0 构造点）

| 删除项 | 依据 |
|---|---|
| `scripts/combat/WeaponFireSystem.cs` | 触发节奏已由 `WeaponTriggerSystem`（§34）承担；`new WeaponFireSystem` 只在测试里出现 |
| `scripts/combat/CastSystem.cs` | 队列消费者（PreUpdate）；`new CastSystem` 只在测试里出现 |
| `scripts/combat/CastQueue.cs`（类） | 仅 `CastSystem` / `WeaponFireSystem` / 测试使用；`CastRequest` 值载荷迁出 |
| `scripts/skill/PrimaryAttackModule.cs` | 运行期无调用点，且 `CreateSkill()` 不注入必需的内容源，一调用就抛 |
| `CastState` 组件（`CombatComponents.cs`） | `CastSystem` 的诊断输出；删除后无写入方、无读取方 |
| `tests/Combat/WeaponFireSystemTests.cs`（7 例） | 被 `WeaponTriggerSystemTests` 取代 |
| `CombatFactoryTests` 的 2 个 CastSystem 用例 | 队列语义随 `CastQueue` 消失；工厂等价性仍由 `Factory_*` 用例覆盖 |

### 35.2 保留了什么

- `CastRequest` → `scripts/combat/CastRequest.cs`：`EcsObjectFactory.TryCast` 的入参（同步消费，不再需要队列）；删掉唯一调用方已消失的 `Toward(...)`。
- `ForgeValueWorld` → `scripts/combat/ForgeValueWorld.cs`：原定义在 `CastSystem.cs` 里，被 `ContentSpawner` / `WeaponValues` / `FireProjectileSkill` 使用；删除 `CastSystem` 时必须迁出，否则主工程编译失败（本轮验证实际抓到）。
- `EcsObjectFactory` / `ContentSpawner` / `CapabilityAssembler`：子弹到期派生（`ProjectileMotionSystem`）仍在走。
- `WeaponFireRules` / `WeaponValues`：纯规则，`WeaponTriggerSystem` 在用。
- `CombatFactoryTests` 的 `Factory_*` 与 `ContentPlayLoopTests`：直接调 `EcsObjectFactory.TryCast`，继续钉住「真表 → 实体组件集合」的等价性。

### 35.3 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **593/593**（比 T19 的 602 少 9：删除 7 + 2 个不再适用的用例）；架构守卫 `errors=0`。
- Godot headless `-- --fire-probe`：`fireProbe bullets=2 maxY=0.000 minOriginDist=437.735 casts=2 ok=True`，退出码 0。
- 代码检索 `CastSystem|CastQueue|WeaponFireSystem|PrimaryAttackModule|CastState`：`scripts/` 与 `tests/` 只剩两处**历史说明注释**（`CastRequest.cs` / `ForgeValueWorld.cs` 文件头），无任何活引用。

### 35.4 边界

- `CastRequest` 仍保留 `RecipeTagIndex` 等熔炉字段；当前运行期开火路径（`FireProjectileSkill`）不填它们，只有工厂用例与到期派生使用。这是内容层能力，不属于死路。
- 历史设计段（§17.4 / §17.5 / §26.4 / §26.5）保留原文并加注「T20 更新」，不把历史记录改写成今天的样子。

## 36. 预设组合测试组：人物A × 武器B × 子弹C 的整链矩阵（2026-11-30 落地，T22）

### 36.1 改动前的事实

「人物拿武器射子弹」的整链用例已有，但**没有统一的预设测试组**：

- 每个组合各写一条用例；`PlayerArmedFireChainTests`（919 行）与 `MonsterArmedFireChainTests`（869 行）**各自手搓一份约 220 行的 `Rig`**，加第三种组合就要复制第三份。
- 12 个角色行里只有 `test_hero` 与 `goblin_archer` 真正跑到「命中并掉血」；`test_hero_elemental` / `test_hero_lucky` / `test_hero_tank` / `player_hero` / `chosen_hero` / `slime_401` / `slime_403` 只到「出弹 + 数值比对」或仅数据层检查。

### 36.2 共享整链测试台 `tests/Combat/CombatChainRig.cs`

- `CombatChainRig`：以怪物版 `Rig` 为超集（含 `Ai` / `Intents` / `CastJob` / `Frames` / `TotalCasts` / `FirstCastFailure` / 带 `team/weapon/package` 覆写的 `SpawnActor`），并入玩家版独有的 `Aim` / `PullTrigger`。管线：`Intents(0) → Assembly(10) → CastJob(20) → Motion(100) → Detection(200) → Damage(300)`。
- `RunUntilFirstHit` 统一为「返回用掉的帧数，跑满未命中返回 -1」。
- 期望值的唯一来源：顶层 `WeaponReading`（9 字段超集）+ `CombatChainReadings.ReadWeapon(...)` —— 从「角色定义 → combat 武器 id → combat 武器契约」读运行期会用的那组数；用例不写死任何数值。
- 两个原测试文件各自只保留 `private sealed class Rig : CombatChainRig { }` 空壳。净减 222 行（-761 / +29 / +510）。

### 36.3 矩阵用例 `tests/Combat/PresetCombatChainTests.cs`

`[DynamicData]` 在类型加载时枚举 `CharacterContentSet.BuildBuiltinV1().Definitions` 的**全部角色行**（当前 12 个），每个 id 跑一次 `EveryPresetActor_RunsTheFullCombatChain_FromItsOwnDataRow`：

| 分支 | 判据 | 断言 |
|---|---|---|
| 近战 | 左键技能行 `ProjectileId` 为空（`WeaponReading.IsMelee`） | `Success=true`、`Failure=WeaponIsMelee`、场上零子弹 |
| 远程 | `ProjectileId` 非空 | 产出 `MuzzleLaunch.ProjectileCount` 颗子弹；每颗的 `BaseSpeed/RangeMeters/PierceLeft/Hurtbox.Radius` 逐项等于契约读数；子弹飞出去命中靶子；单发时靶子掉血等于该发 `DamageProfile.Amount` |

**AI 隔离**：矩阵用例在扣扳机前把 `ActorIdentity.Control` 临时改成 `PlayerInput`，避免 `AiIntentSource` 在同一帧重复扣扳机、干扰单发计量；「AI 自己发现目标开火」仍由 `MonsterArmedFireChainTests` 覆盖。

**扩展方式**：新增一个角色 = `characters.xlsx/Characters` 加一行（含技能包/武器行），矩阵自动多一条；**不改测试代码**。

### 36.4 已知边界（如实登记）

- `flags:` 类伤害在本路径解析为 0：`FireProjectileSkill` 的 `ForgeValueWorld.Flags()` 目前恒返回 0，所以 `orb_501`（`Damage = flags:tag.split`）驱动的 `chosen_hero` / `slime_403` / `test_hero_elemental` 能出弹、能命中，但伤害快照为 0。矩阵断言的是「掉血 == 快照」，因此这三条会绿着记录「0 伤害」；「flags 伤害接进开火路径」是独立任务，不在本轮。
- 开火路径读的是 **combat.xlsx/Weapons 行**（契约），不是 `combat.xlsx/Projectiles` 行；后者仍服务于 `EcsObjectFactory.TryCast` 的工厂等价性路径（§17）。
- 干净 worktree 首次跑测试前需要 `python3 -B tools/data_pipeline/gen_content_json.py` 生成 `data/generated/`（被 `.gitignore` 排除），否则 `CharacterGeneratedPathTests` 三条会红——这是环境前置，不是源码缺陷。

### 36.5 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **605/605**（原 593 + 矩阵 12 条）；架构守卫 `errors=0`。
- 矩阵 12 条动态数据逐条通过：`player_hero` / `goblin_grunt` / `goblin_archer` / `ogre_brute` / `chosen_hero` / `slime_401` / `slime_403` / `test_hero` / `test_hero_tank` / `test_hero_agile` / `test_hero_lucky` / `test_hero_elemental`。

## 37. 射击可见性：子弹带视图 + 武器占位箭头（2026-11-30 落地，T33）

### 37.1 一句话

左键一直能开火，但 3D 里看不见子弹：`FireProjectileSkill` 直接造子弹实体，组件清单里没有 `View`，而画面节点只由 `VisualBridge` 按 `<View>` 租出。补上 `View` + `ViewAppearance`（保留槽位 `VisualSlotIds.ProjectilePlaceholder = 4095`），宿主注册一支细长箭头当占位外观；同时给「身上有武器」的角色挂一支细长箭头表示朝向。

### 37.2 根因（为什么「有子弹但看不见」）

- 两条造弹路径：内容工厂 `ContentSpawner` 走 `FillAppearanceBySlot`，会写 `View` + `ViewAppearance`；技能路径 `FireProjectileSkill.SpawnProjectile` 是手工 `CreateDeferred` + `Set` 9 个组件，**没有** `View`。
- `VisualBridge.RentMissing` 只遍历 `<View>`；`ActorViewDirector.ApplyAll` 只遍历 `<View, ViewAppearance>` —— 两个都轮不到它，于是子弹在 ECS 里飞、场景里一个节点都没有。
- **完全静默**：`casts` / `子弹` 计数、冷却、命中、扣血全部正常；`--click-probe` 的 `bullets>0` 也是绿的（它数的是 ECS 实体，不是节点）。只有肉眼看画面才会发现。

### 37.3 修法

| 层 | 文件 | 改动 |
|---|---|---|
| core | `scripts/core/ecs/components/OfficialComponents.cs` | 新增 `VisualSlotIds.ProjectilePlaceholder = 4095`：代码约定的保留外观槽位（远高于 Excel 外观包号段，不会撞号） |
| skill | `scripts/skill/FireProjectileSkill.cs` | 子弹组件 9 → 11：`View` + `ViewAppearance`。`Slot = 0`（由视图桥分配），`VisualSlotIndex = VisualSlotIds.ProjectilePlaceholder` |
| host | `scripts/host/CharacterSession.cs` | `RegisterProjectilePlaceholderStyle()`：在该槽位注册 Arrow 白模；半宽/高度/颜色走 `GameViewOptions`（`ProjectileArrowRadius/Height/Color`，`[Export]` 可调） |
| host | `scripts/host/view/ActorViewDirector.cs` | **武器占位箭头**：`ApplyAll` 逐实体查 `WeaponState.ContractSlot != WeaponState.NoContractSlot` → 在视图根部挂一支 +Z 细长箭头（长 2.4×身体半径、粗细 0.16×、侧向 0.55×、前伸 0.4×）；`hasWeapon` 混进外观缓存键，装/卸武器会重建 |
| 诊断 | `scripts/host/debug/TrainingRoomScene.cs` | `--click-probe` 新增 `bulletViews`（子弹里 `View.Slot > 0` 的个数），`ok = bullets > 0 && bulletViews > 0` |
| 自检 | `scripts/host/debug/GreyboxArenaScene.cs` | 灰盒 `actors` / `arrowViews` 的期望值改为 `ExpectedActors + 场上子弹数`（不开火时是 0，行为不变） |

### 37.4 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **616/616**（新增 `tests/Combat/ProjectileVisibilityTests.cs`，钉住「子弹带 View + 占位外观槽位」）；架构守卫 `errors=0`（50 条既有 GS005 warning）。
- 灰盒 `scenes/debug/GreyboxArena.tscn --click-probe`：`[ClickProbe] done bullets=1 bulletViews=1 casts=1 ok=True`，自检无警告。
- 正式场景 `--fire-probe`：`fireProbe bullets=2 maxY=0.000 minOriginDist=441.895 casts=2 ok=True`。
- 干净 worktree 首次跑测试前需要 `python3 -B tools/data_pipeline/gen_content_json.py` 生成 `data/generated/`（已 gitignore）。

### 37.5 已知边界

- 子弹占位外观走**代码约定的保留槽位**，不读 Excel 外观包表；将来接真子弹外观（`combat.xlsx/Projectiles` 的 VisualPack）时，把 `FireProjectileSkill` 的槽位改成从契约解析，`VisualSlotIds` 即可删除。
- 武器箭头只挂在**白模分支**：有 `ModelPath` 的模型外观不挂 —— 这正是「先占位」的口径。
- `SessionCommandSink.SpawnProjectile` 仍是只打日志的空壳（外观已改由技能自己写组件）；等接特效/音效时再回填。

## 38. 人物选择面板：2D 场景 + debug 面板按钮实例化（2026-11-30 落地，T34）

### 38.1 交互

- 右上角 debug 面板在「自由相机」下方新增「人物选择」按钮（`DebugOverlayPanel.CharacterSelectRequested`）。
- 点击后由宿主把 `scenes/debug/CharacterSelectPanel.tscn` **实例化到当前场景**：`CanvasLayer`（`layer=120`）上的全屏 2D UI，深色遮罩吃掉鼠标点击，避免选人时误开火。
- 再次点按钮、点「关闭（Esc）」或按 Esc 都会关闭面板。
- 选中一个**可玩**角色 → 写 `CharacterSelectionState.SelectedVariantId` → `GetTree().ReloadCurrentScene()`。场景重启时 `DungeonGameScene` / `TrainingRoomScene` 用 `Override(fallback)` 读取该 id 构造 `CharacterSession`，相机/HUD/武器/技能全部按新变体重建。

### 38.2 数据来源（纯 C#，可裸进程测试）

`scripts/data/CharacterSelectCatalog.cs`：`CharacterSelectCatalog.Build(CharacterContentSet)`。

| 规则 | 实现 |
|---|---|
| 只收玩家 | `ActorDefinition.Kind == ActorKind.Player` |
| 可玩判定 | `content.Assemblies.Find(id) is not null`（有 VariantAssembly 行才生得出来） |
| 展示数值 | `StatPacks.Compose(def.StatPackageIds)` 取 `HpMax` / `MoveSpeed`；`WeaponOfActor(id)` 取武器 id / 伤害 / 冷却 |
| 不可玩说明 | `DisabledReason = "缺 VariantAssembly 装配行"`，面板置灰并显示 |
| 顺序 | 按 `Id` 序数排序，UI 与测试拿到同一顺序 |

当前内置内容：**7 个 Player 定义**，其中 **5 个** `test_hero` 变体有装配行可玩；`player_hero` / `chosen_hero` 缺 `VariantAssembly` 行，面板置灰。新增一个 Player 行并补装配行后，面板**自动多一条**，不改 UI 代码。

### 38.3 文件与接线

| 文件 | 职责 |
|---|---|
| `scenes/debug/CharacterSelectPanel.tscn` | 最小场景：`CanvasLayer` 根 + 脚本，UI 全在 C# 构建（行数随数据变化，不能写死在场景里） |
| `scripts/host/debug/CharacterSelectPanel.cs` | `Create()` / `ToggleOn(owner)` / `TrySelect(id, reload)`；`_Ready` 读清单建按钮；Esc 关闭 |
| `scripts/host/debug/CharacterSelectionState.cs` | 跨 `ReloadCurrentScene` 的静态选择；`Override(fallback)` |
| `scripts/host/debug/DebugOverlayPanel.cs` | 「人物选择」按钮 + `CharacterSelectRequested` 事件；折叠时一并隐藏 |
| `scripts/host/DungeonGameScene.cs` | 订阅事件；变体优先级 `选择状态 > --variant= > 默认`；`--character-panel-probe` |
| `scripts/host/debug/TrainingRoomScene.cs` | 订阅事件；`HeroVariantId` 经 `Override` 后交给 `CharacterSession` |

### 38.4 已知边界

- **选中 = 整场景重启**：当前地图/战斗进度会重新生成（用户选定；不重启的「即时换人」需要重绑相机/HUD/视图，改动面大，暂不做）。
- 只列 Player 定义，不列怪物；也不做 3D 预览（白模阶段）。
- `player_hero` / `chosen_hero` 是旧定义，缺 `VariantAssembly` 行，只能在面板里看到并置灰；把它们接进装配清单是独立的数据任务。

### 38.5 验证

- `dotnet build`（主工程）**0 错 0 警**；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **620/620**（新增 `CharacterSelectCatalogTests` 4 条）；架构守卫 `errors=0`（50 条既有 warning）。
- Godot headless：`-- --character-panel-probe` 输出
  `[DungeonGame] charPanel entries=7 playable=5 selected=test_hero ok=True`，退出码 0。
- 人工检验点：F5 打开 debug 面板 → 点「人物选择」→ 面板出现 → 点一个可玩角色 → 场景以该角色重启（HUD/武器变化）。

## 39. 开火视觉收口：死弹回收 + 视图池生命周期（2026-11-30 落地，T35）

### 39.1 一句话

开火后弹道末端会堆积一支支不动的箭头「残影」，且新子弹第一帧偶尔出现在远离枪口的怪位置。两个根因：(a) 子弹到期只被 `DeathState` 置死、**从不销毁实体**，死弹及其视图节点永久留在场上；(b) 视图池的回收函数遍历 ECS 的 `View` 列找已死实体，但 `World.Destroy` 会把组件行一起删掉，死实体根本不在查询结果里 —— 回收永远不生效；同一处 `Rent` 把插值起点初始化为世界原点，首帧从原点插过来。

### 39.2 根因

- `LifespanSystem` / `ProjectileMotionSystem` 都只投递 `DeathResolution.KillDeferred`（写 `DeathState`），ARCH §26.12-B2 把「销毁」留给回收系统 —— 但回收系统从未存在。子弹既没有 `Lifetime` 组件也不在 `LifetimeSystem` 的范围内，于是每开一枪就永久多一个实体。
- 死弹仍然带 `Transform3 + View`，`TransformBridge` 每帧继续把它同步到节点、`ApplyVisibility` 保持可见 → 箭头停在射程尽头；连续开火就沿弹道堆成一串。
- `VisualBridge.ReapDead` 用 `Query<View>` 遍历「活着的行」再查 `World.IsAlive(view.Owner)`，恒为真；`World.Destroy → Archetype.RemoveAt` 已经把死实体从列里 swap-remove 掉了。**这条路径结构上不可能回收任何槽位**，历史注释里"存活复核兜底"的说法不成立。
- `ViewRegistry.Rent` 把 `PreviousPosition` 设为 `(0,0,0)`，`TransformBridge` 首帧 `lerp(原点, 枪口, alpha)` → 一帧怪位置。

### 39.3 修法

| 层 | 文件 | 改动 |
|---|---|---|
| combat | `scripts/combat/TransientReclaimSystem.cs`（新） | 查 `DeathState + Lifespan`；遍历里收集、遍历后 `World.Commands.Destroy` 落地。`[UpdateInGroup(FixedUpdate)]` + `[UpdateAfter(ProjectileMotionSystem)]`，不挂模块、无条件注册（与 `LifespanSystem` 同口径）。角色有 `DeathState` 但通常无 `Lifespan`，尸体 / 死亡动画不受影响 |
| combat | `scripts/combat/CombatPipelinePlan.cs` | `AlwaysOnSystems` 登记 `TransientReclaimSystem` |
| host | `scripts/host/ViewRegistry.cs` | `Slot` 新增 `Owner`（租出时记实体号）与 `NeedsSnap`；新增 `ReapDead(World)`：按槽位自查 `World.IsAlive(Owner)`，死了就回空闲栈（可见性仍由帧末 `ApplyVisibility` 统一落盘）；`SyncTransform` 首帧直接采用权威位置 |
| host | `scripts/host/bridge/VisualBridge.cs` | `Rent(...)` 传 `view.Owner`；`ReapDead(World)` 委托 `ViewRegistry.ReapDead`；删除 `QueueRelease` / `FlushReleases` / `ReapProbe`（依赖「遍历 View 列找死人」的死路） |
| host | `scripts/host/CharacterSession.cs`、`scripts/host/DungeonDebugScene.cs` | 视图桥阶段改为「ReapDead(world) → RentMissing → ApplyAll → TransformBridge.Push → ApplyVisibility」，不再有释放队列；新增 `ViewInUseCount` 诊断 |
| 诊断 | `scripts/host/debug/TrainingRoomScene.cs` | 新增 `--ghost-probe`：按住左键打一发 → 固定 1/60s 步长推进 240 帧 → 断言 `liveProjectiles=0`、`ghostViews=0`、`spawnFrameOffset<0.01` |

### 39.4 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **621/621**（基线 620 + 本任务新增 `Projectile_ExpiredEntityIsReclaimed`：射程到期 + 回收系统后 `World.IsAlive == false`）；架构守卫 `errors=0`（50 条既有 GS005 warning）。
- `GreyboxArena.tscn --ghost-probe`：`[GhostProbe] liveProjectiles=0 ghostViews=0 spawnFrameOffset=0.0000 ok=True`。
- `GreyboxArena.tscn --click-probe`：`[ClickProbe] done bullets=1 bulletViews=1 casts=1 ok=True`（回归）。
- 干净 worktree 首次跑测试前需要 `python3 -B tools/data_pipeline/gen_content_json.py` 生成 `data/generated/`（已 gitignore）。

### 39.5 已知边界

- 角色（玩家 / 怪物）死后仍不销毁：它们没有 `Lifespan`，死亡 → 销毁要留给死亡动画 / 掉落，属后续任务。
- 视图回收从「实体存活复核」变成槽位自查，仍然是**每帧 O(槽位总数)** 的线性扫描（与 `ApplyVisibility` 同阶）；实体数上万时可改为按需队列，当前规模不需要。
- `EntityDestroyed` 事件仍无生产者（P3）；视图池已不再依赖它。

### 39.6 子弹销毁视觉：表现层回收挂点（2026-12-01 落地，T60）

**一句话**：子弹射程/寿命耗尽被销毁时，在销毁点播一次「小球缩到零」的占位特效；挂点在宿主表现层
（`ViewRegistry.ReapDead` → `VisualBridge`），战斗层对「描边要演什么」零知晓。

**数据流（单向）**

```text
TransientReclaimSystem（战斗层，只 Destroy 实体）
   → ViewRegistry.ReapDead（宿主，发现槽位 Owner 已不在世上）
   → onProjectileDespawn(最后一步权威位置)（表现层委托）
   → ProjectileDespawnFx.Play（纯表现：预分配 MeshInstance3D 池，缩放 + 隐藏）
```

- **身份判定在租出时**：`VisualBridge` 在 `View.Slot == 0` 时查 `World.TryGet<ProjectileMotion>`，
  把「是不是子弹」记进槽位。回收时实体行已删、查不到组件，所以必须在租出那一刻记下来。
- **为什么挂在视图池而不是加事件**：视图消失就是「子弹在画面上没了」的唯一定义点；用例不需要
  新增事件载荷、不需要改 `HostEventSink` 的每个实现。战斗层因此一行未改（规则 7 的正面结果）。
- **特效实体 / 角色不触发**：判定是 `ProjectileMotion` 组件存在性，命中特效（`EffectBurst`）
  与角色都没有它；已死亡但仍在场的尸体也没有。

**怎么换视觉（后续替换成本 = 1 个类 + 资源参数）**

| 想改成 | 改哪里 |
|---|---|
| 换形状/大小/时长/颜色 | 改 `GameViewOptions` 的「子弹销毁表现」四个 Export（Inspector/`.tres` 可调），C# 0 行 |
| 换整套表现（粒子、贴图、音效） | 重写 `ProjectileDespawnFx.Play(Vector3, Quaternion)`（或换一个同签名方法传给 `VisualBridge`），战斗层与视图池 0 行 |
| 区分更多销毁种类 | 槽位目前只记 `bool IsProjectile`；要分「命中销毁 / 到期销毁」需把 `DeathCause` 带进槽位，属后续任务 |

**验证**：build 0/0、test 665/665、守卫 errors=0；`GreyboxArena.tscn --ghost-probe` 实测 `[GhostProbe] liveProjectiles=0 ghostViews=0 despawnFx=6 spawnFrameOffset=0.0000 ok=True`（6 发子弹全部回收且各播一次特效；特效实体 / 怪物没有 `ProjectileMotion`，计数不增加）。人验在 `DungeonGame.tscn` 左键开火，子弹射程尽头出现一次约 0.15s 的缩小小球。

**已知边界**：① ~~子弹目前只会在射程/寿命耗尽时销毁；「命中即销毁」尚未实现~~ → 已由 §39.7 结清：穿透配额耗尽时当帧销毁，销毁点 = 命中点；未命中的子弹仍在射程/寿命耗尽时销毁。
② `DungeonDebugScene` 自建视图池时未传 `world`，该调试场景不播销毁特效（正式场景与训练房走 `CharacterSession`，已接）。
③ 特效池是节点的缩放动画，不是粒子；要拖尾/发光时重写 `Play` 即可，挂点不变。
### 39.7 命中耗尽即销毁：子弹不再「穿过敌人却不掉血」（2026-12-02 落地，T190）

**一句话**：子弹的穿透配额用完（`ProjectileMotion.PierceSpent == true`）后，当帧走
`DeathResolution.KillDeferred(..., DeathCause.Despawned, ...)` 置死，由 `TransientReclaimSystem`
当帧回收；不再带着「已经打不动任何人」的状态飞完剩余射程。

**用户症状**：子弹只伤害第一个敌人，视觉上却是一条直线穿过去。两个独立根因：
① 玩家开火走 `FireProjectileSkill`，穿透只读 `Weapons.Pierce`（`rifle_202 = 0`），
子弹行 `Projectiles.Pierce = 2` 在该路径不生效；
② 配额耗尽后没有任何系统销毁子弹（`PierceSpent` 只有 `HitDetectionSystem` 自己写/读），
子弹继续飞到寿命/射程尽头 —— 表现层看就是「穿过去」。

**修法（1 个文件 7 行）**：`HitDetectionSystem` 在 `ConsumeHit` 之后检查 `PierceSpent`，
真则 `KillDeferred(..., DeathCause.Despawned, ...)`。`Despawned` 是非 `Damaged` 死因，
`TransientReclaimSystem` 当帧回收（§39.6 的销毁特效照常在销毁点播放）。无限穿透
（`PierceLeft == Infinite`）不会把 `PierceSpent` 置真，因此不受影响。

**为什么不是通用的「命中即销毁」**：穿透 > 0 的子弹命中第一个目标后仍要继续飞；
销毁条件必须是「配额耗尽」而不是「发生命中」。

**口径选择（用户裁定）**：穿透以**武器行** `Weapons.Pierce` 为准（`rifle_202 = 0` → 只打第一个）；
子弹行 `Projectiles.Pierce` 只服务 `ContentSpawner` 生成的分裂/词条弹，不是玩家开火的真源。

**验证**：`PierceExhaustionTests.Pierce_ExhaustedProjectileIsDespawnedImmediately`（Pierce=0 命中 1 次即
`IsDead=true` / `Cause=Despawned`）+ 无限穿透用例补 `IsDead=false` 断言；build 0/0、test **697/697**、守卫 errors=0。

### 39.8 出生首帧幽灵扫掠：命中检测不再从世界原点起算（2026-12-03 落地，T199）

**一句话**：命中检测必须排在弹道推进之后，且子弹出生时就要把 `PreviousPosition` 写成出生点；
否则首帧会把组件默认的 `(0,0,0)` 当扫掠起点，凭空打中「世界原点 → 枪口」这条幽灵线段上的目标。

**用户症状**：站在与 `test_dummy` 同一水平线上、朝假人反方向射击，仍然「消费了一次命中」——
黄色小球（子弹本体）在人物面前一闪就消失。

**根因（两个条件同时成立）**：
① `CharacterSession` 按注册顺序装配 Fire 模块（`IncomingDamage → HitDetection → DamageResolution → ImpactEvent`，
之后才 `AddModule(..., _projectileMotion)`），而 `HitDetectionSystem` 与 `ProjectileMotionSystem` 之间
没有任何 `[UpdateAfter]`，拓扑排序按注册顺序回落 → **命中检测先跑**；
② `ProjectileMotion.PreviousPosition` 的运行时写入方是推进系统，子弹出生那一步它还没写过；
默认值 `(0,0,0)` 是**合法的世界坐标**（与「未配置」无法区分，红线 15 的同一形状）→
扫掠线段变成「世界原点 → 枪口」。玩家站在假人身后、恰在这条连线上时，朝反方向开枪也会命中。

**修法**：
- `HitDetectionSystem` 增加 `[UpdateAfter(typeof(ProjectileMotionSystem))]`：先推进（写 `PreviousPosition`）、
  再判定，扫掠线段恢复为本帧位移；未注册推进系统时该边自动跳过，不影响无战斗内容的变体；
- 三个子弹铸造点（`FireProjectileSkill` / `ContentSpawner` / `SpawnDirectorSystem`）出生时显式写
  `PreviousPosition = 出生点`——即使将来有系统在推进之后、判定之前造子弹，也不会再出现幽灵线段。

**验证**：`PierceExhaustionTests.SpawnFrame_SweepStartsAtSpawnPoint_NotWorldOrigin` —— 照抄生产注册顺序
（命中检测先注册），靶子放在原点到出生点的连线上，子弹朝反方向飞；修复前 `hits=1`，修复后 `hits=0` 且子弹存活。
build 0/0、test **699/699**、守卫 errors=0。

## 40. 预设行：一行数据 = 人物 + 武器 + 子弹（2026-11-30 落地，T27）

### 40.1 一句话

「角色能开火」不再靠宿主特判，而是收敛成**数据行的完整性**：`characters.xlsx/SkillLoads` 的左键行必须同时给出
`Kind=fire_projectile` + `WeaponId`（查伤害/弹速/射程的武器行）+ `ProjectileId`（远程非空、近战留空）。
本节点名的三处断点，任何一处都足以让「数据配了开火」在灰盒里变成「一颗子弹都不出、日志干净」。

### 40.2 三个断点（各自独立，缺一不可）

| # | 层 | 症状 | 修法 |
|---|---|---|---|
| 1 | 数据 | `goblin_kit / goblin_archer_kit / ogre_kit / chosen_kit` 左键是 `Kind=data` 占位；`player_kit` 的 `ProjectileId` 为空（运行期判成近战） | `tools/data_pipeline/gen_characters_xlsx.py` 改 5 行 → 重新生成 xlsx/json；校验器 6117 项通过 |
| 2 | 宿主·技能实例化 | `CharacterSession` 只对**玩家自己的**技能包调 `ISkillFactory`，其余技能包原样镜像自内容集（`DataSkill` 占位） | 新增 `ContentSkillSet.BuildAll(CharacterContentSet)` 作为唯一入口；`CharacterSession` 启动时调用；`CombatChainRig.RealLoadouts` 改为复用同一入口 |
| 3 | 宿主·属性快照 | `StatSnapshotTable` 只在玩家出生时 `Bind`，怪物 `HasStats == false` → `AiIntentSource.Poll` 直接返回默认意图（瞄准都不做） | 新增 `CharacterSession.BindAssembledStats()`：每帧给 `ActorAssemblySystem.LastAssembled` 里**所有**实体按自己的定义行绑属性表 |

### 40.3 判据（新增/加强的用例）

| 用例 | 钉住什么 |
|---|---|
| `PresetRowCompletenessTests.EveryCharacterRow_DeclaresCharacterWeaponProjectile` | 生成物每一行：左键 `fire_projectile` + `WeaponId` 外键闭合 + 远程武器 `ProjectileId` 非空 / 近战留空 |
| `PresetRowGeneratedTests.EveryGeneratedRow_RunsFullChain`（12 行 × DynamicData） | **生成物**每个角色跑完整链（装配→扳机→子弹→飞行→命中→掉血），与内置镜像共用 `PresetChainAssertions` |
| `PresetRowGeneratedTests.HostBuildAll_InstantiatesRealSkill_ForEveryRangedRow` | 宿主 `BuildAll` 对每个远程角色的左键产出真 `FireProjectileSkill`（钉住断点 2 的宿主接线） |
| `CharacterXlsxParityTests.EverySkillLoad_FromXlsx_MatchesBuiltinFieldByField` | 真表 `Kind / WeaponId / ProjectileId` 与 C# 镜像逐行一致（此前这三列被明确排除在 parity 之外，是两边长期分叉的缺口） |

`PresetCombatChainTests` 与 `PresetRowGeneratedTests` 的断言体已抽成 `tests/Combat/PresetChainAssertions.cs`，两份矩阵只换内容源，不复制判据。

### 40.4 同轮附带修正

- **内置镜像补齐 dash 行**：真表里 `player_kit` / `chosen_kit` 的 Dash 槽是 `Kind=dash`，镜像却由 `RegisterLoadout` 生成 `data` 占位 —— 新的 parity 用例当场抓到。新增 `RegisterDashRow(...)` 让这两个包的冲刺落到真 `DashSkill`。
- **`HeroSandbox.SpawnHero` 支持无变体定义行**：`player_hero` / `chosen_hero` 只有 Characters 定义、没有 `VariantAssembly` 行；测试台改为「有变体按变体行折叠，无变体按定义行折叠（与宿主 `BindAssembledStats` 同口径）」，`DashLoadoutRegressionTests` 因此真正覆盖到 7 个 `Kind=dash` 角色。

### 40.5 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **630/630**；架构守卫 `new=50 existing=0 errors=0 warnings=50`（GS005 基线不变）。
- 灰盒 headless（`--fixed-fps 60 --quit-after 300`，玩家无任何输入）：`[Combat] 子弹请求 id=proj_arrow_goblin 阵营=Enemy` ×3、`id=proj_spit_slime 阵营=Enemy` ×3 —— 全部来自怪物，证明预设行 + AI + 装配 + 技能实例化四段都通。
- 灰盒自检仍为 `actors=5/5 monsters=4/4 arrowViews=5`。

### 40.6 已知边界

- `ogre_kit` 的 Signature 1302 仍是 `kind=data`（冲锋技能未实现），不影响左键预设行。
- `ProjectileId` 是「子弹长什么样」的外观 id，**不是** `combat.xlsx/Projectiles` 的外键（校验器有意不查）；运行期数值一律来自武器契约（§36.4 同款口径）。
- 怪物没有 `VariantAssembly` 行：它挂哪套模块由会话的装配决定，武器关联走 `FillCharacters` 的「左键 `WeaponId` → `_actorWeapons`」唯一入口。

## 41. 相机跟随探针接入可运行场景（2026-11-30 落地，T29）

### 41.1 问题

`CameraFollowSelfCheck`（`--camera-probe`）证明的是「`CharacterSession.Tick` 真的把人物位置与光标方向喂给了相机」——
这条链路断掉时画面照跑、日志干净（漏调一次 = 相机冻住；focus 传错 = 跟到别处；方向恒零 = 前瞻永失效）。
但它的宿主 `DungeonDebugScene` 的场景 `DungeonDebug.tscn` 在 `25e6b68` 被删除后，探针本体还在、却**从任何 `.tscn` 都不可达**，
T28 的 10/10 是临时恢复场景跑出来的。

### 41.2 修法

只改 `scripts/host/debug/TrainingRoomScene.cs`（`TrainingRoom.tscn` 与 `GreyboxArena.tscn` 的共同基类）：

| 位置 | 改动 |
|---|---|
| 字段 | `_cameraProbe`（`CameraFollowSelfCheck?`） |
| `_Ready` | `EnableFollowCamera && _character != null && _camera != null && HasCommandLineFlag(CameraFollowSelfCheck.ArgName)` → 装载探针 |
| `_Process` | 会话 `Tick` 之后推进；`Tick()` 返回 true（跑完）→ `GetTree().Quit(Failures == 0 ? 0 : 1)` |

`EnableFollowCamera` 门禁是必须的：训练房不建 `TopDownCameraRig`（`CharacterSession` 的 `enableCamera=false`），
挂上去只会立刻 FAIL 并退出；灰盒 override 为 `true`，因此同一处接线两个场景都正确。

### 41.3 验证

- headless：`godot --headless --path . res://scenes/debug/GreyboxArena.tscn -- --camera-probe`
  → `[camera-probe] 已装载相机跟随自检（场景=GreyboxArena）`，随后
  `PASS 相机为正交投影` / `PASS 相机聚焦点贴近人物` / `PASS 相机跟随人物位移` /
  `PASS 瞄准偏移随鼠标方向变号` / `PASS 光标贴近角色时相机不偏移` 等 10 项，
  末行 `[camera-probe] === 结果: 10 项检查, 0 失败 ===`，退出码 0。
- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **635/635**；架构守卫 `errors=0`（GS005 基线 50 不变）。

### 41.4 已知边界

- 探针只在**启用跟随相机**的场景装载；训练房（固定机位）不跑它 —— 那里没有 `TopDownCameraRig` 可供断言。
- 探针自带阶段机（每阶段 60 帧 ≈ 1s），headless 下按真实帧长推进；需要约 5 个阶段的运行时间才会退出。

## 42. 视图插值语义修正：固定步边界推进样本（2026-11-30 落地，T43）

### 42.1 一句话

`ViewRegistry.SyncTransform` 原来**每个渲染帧**都把插值起点覆写成当前位置，于是「没有固定步的渲染帧」渲染位置原地不动、下一个有固定步的帧一次跳两格。显示器 59Hz / 逻辑 60Hz 时这种帧必然出现；快速子弹的断续残影因此被放大。改为：插值样本只在固定步真正执行过时推进（`From ← 上一 To`，`To ← 新权威值`），没有固定步的渲染帧只改变 `alpha`。

### 42.2 根因与测量

- 旧实现：`shown = PreviousPosition.Lerp(current, alpha)` 之后无条件 `PreviousPosition = current`。渲染帧没有固定步时 `current` 与 `PreviousPosition` 相等 → 位移 0；下一帧 `To` 前进一整步 → 一次大跳。
- 59Hz 显示 / 60Hz 逻辑、或任何「渲染帧多于逻辑步」的组合都会周期性触发；快速子弹每步位移大，跳跃在屏幕上非常显眼。
- 新增 `--smooth-probe`（144Hz 假渲染步长驱动、只统计**玩家自己**的子弹）实测对照：

| 版本 | 输出 |
|---|---|
| 修正前（临时 stash 掉 5 个文件的改动重编译） | `strides=105 minStep=0.0000 maxStep=0.8333 avgStep=0.3492 ratio=0.00 ok=False` |
| 修正后 | `strides=105 minStep=0.2083 maxStep=0.3472 avgStep=0.3459 ratio=0.60 ok=True` |

`minStep=0` 就是「冻结帧」；`maxStep` 从一整步（0.8333）降到接近平均（0.3472）说明样本不再跳格。

### 42.3 修法

| 层 | 文件 | 改动 |
|---|---|---|
| host | `scripts/host/ViewRegistry.cs` | `Slot.PreviousPosition/PreviousRotation` → `FromPosition/FromRotation + ToPosition/ToRotation`；`SyncTransform(..., bool stepAdvanced)`：只有 `stepAdvanced` 时 `From ← To`；`To` 每帧写权威值；`NeedsSnap` 首帧把两个样本都对齐到权威位置 |
| host | `scripts/host/bridge/TransformBridge.cs` | `Push(float alpha, bool stepAdvanced)`，透传给 `SyncTransform` |
| host | `scripts/host/FixedFramePipeline.cs` | 视图桥回调 `Action<float>` → `Action<float, bool>`，传 `steps > 0` |
| host | `scripts/host/CharacterSession.cs`、`scripts/host/DungeonDebugScene.cs` | `SyncViews` / lambda 加 `stepAdvanced` 参数 |
| 诊断 | `scripts/host/debug/TrainingRoomScene.cs` | 新增 `--smooth-probe`（144Hz 假渲染，逐渲染帧量视图位移，`minStep > 0.4×avgStep` 判绿）；`--ghost-probe` 与 `--smooth-probe` 的计数改成**只认玩家自己发射的子弹**（`SpawnTrace.Source == Player`）——T27 之后假人/怪物会持续开火，全局计数会误报 |

### 42.4 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **635/635**；架构守卫 `errors=0`（50 条既有 GS005 warning）。
- `--smooth-probe` 修前红 / 修后绿（见 42.2 表）。
- `--ghost-probe` 回归：`[GhostProbe] liveProjectiles=0 ghostViews=0 spawnFrameOffset=0.0000 ok=True`。
- 干净 worktree 首次跑测试前需要 `python3 -B tools/data_pipeline/gen_content_json.py` 生成 `data/generated/`（已 gitignore）。

### 42.5 已知边界（如实登记）

- 本次只消除「冻一帧跳两格」这个**放大器**。60Hz 显示 + 25~50 m/s 弹速下，每个显示帧本来就要推进 0.4~0.8m（正交视野 14m、900px 时约 27~52px），拖尾的**主因是时间采样率**，不会因此消失；要彻底消除只能做曳光拉伸或降低弹速（未做，用户本轮只要修插值）。
- `stepAdvanced` 是整条管线的帧级事实：一帧内跑多个固定步时，样本跨多步推进、插值把这段位移摊到下一渲染帧（比逐帧冻结更平滑，但不是逐固定步精确回放）。

## 43. 按住按武器类型连续触发（2026-11-30 落地，T44）

### 43.1 一句话

玩家按住左键时，武器按自己的 `Trigger` **持续触发**：`Semi` 按 FireInterval 重复开火（不必点按）、`Auto` 不变、`Charge` 蓄满即自动释放且继续按住会自动重新蓄力。`Trigger` 列保留为「武器类型」标签，不再是「玩家必须点按」的判据。

### 43.2 规则（`WeaponFireRules.Evaluate`）

| Trigger | 按住时 | 松开 |
|---|---|---|
| `Auto` | 冷却就绪即开火 | Idle |
| `Semi` | **改为与 Auto 同节奏重复开火**（用户裁定：长按应能一直触发点射型武器） | Idle |
| `Charge` | 蓄力；**蓄满当帧返回 Fire（自动释放）**，系统清零蓄力并起冷却，下一帧继续蓄力 → 长按 = 自动连续蓄力射击 | 已蓄过的提前松手仍可打出那一发 |
| `Burst` / `Hold` / `Triggered` / `Manual` | 语义不变 | — |

### 43.3 修法与验证

- 只改 `scripts/combat/WeaponFireRules.cs` 的 `Semi` / `Charge` 两个分支与类注释；`WeaponTriggerSystem` 无需改（它本来就在 `Fire` 时清零 `ChargeElapsed` 并起冷却）。
- 测试同步改为新语义：`Semi_Held_RepeatsFire` / `Semi_Held_FiresAtFireInterval`（按住 1 秒、间隔 0.2 秒 = 5 发）、`Charge_Held_AutoReleasesWhenFull` / `Charge_Held_AutoFiresWhenFull_AndRecharges`（长按 3 秒至少 2 发；提前松手路径保留）。
- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **637/637**；架构守卫 `errors=0`；`--click-probe` `bullets=2 bulletViews=2 casts=3 ok=True`；`--ghost-probe` 回归绿。
- 数据表未改：`pistol_101` / `revolver_103` 仍是 `Semi`（语义标签），按住连发由规则层统一保证。

### 43.4 已知边界

- `Semi` 与 `Auto` 在玩家按住时的行为已一致，区别只剩数据标签（AI 侧仍按各自 Trigger 解释）。
- 蓄力自动释放发生在「蓄满后的下一帧」（`Evaluate` 只看已累计时长，增量由系统在 Charging 分支累加），最多晚一帧。

## 44. Shift 冲刺在真实管线里位移恒 0（2026-11-30 落地，T45）

### 44.1 一句话

`DashSystem` 靠「每固定步把 `Velocity` 顶成冲刺速度」实现位移，但它在真实装配里注册在 `MovementSystem` **之后**：同一步里 `MoveAimSystem` 写速度 → `MovementSystem` 先用普通速度积分了位置 → `DashSystem` 才写冲刺速度；下一步 `MoveAimSystem` 又把它覆盖。净效果：**冲刺速度从未被积分，按 Shift 位移恒为 0**。

### 44.2 为什么单测一直是绿的

`DashLoadoutRegressionTests` 手工建管线时按「Dash 先、Movement 后」注册（注释也写着"顺序要紧"），于是测试里 Dash 的速度能被下一步 Movement 积分 —— 它验证的是**一个手工搭出来的理想顺序**，而不是宿主真实装配顺序。真实 `CharacterSession` 的注册顺序是 `ScreenMoveIntent → MoveAim → Movement → … → Dash`。

### 44.3 修法

| 文件 | 改动 |
|---|---|
| `scripts/actor/DashSystem.cs` | 类上新增 `[UpdateAfter(typeof(MoveAimSystem))]` + `[UpdateBefore(typeof(MovementSystem))]`：三者同在 `FixedUpdate` 组，拓扑排序把 Dash 排到 MoveAim 之后、Movement 之前，与注册顺序无关 |
| `tests/Characters/DashLoadoutRegressionTests.cs` | 位移层管线改为真实顺序：`MoveAimSystem(box.Stats, box.Stats)` → `MovementSystem` → `DashSystem`（Dash 最后注册，最差顺序） |

### 44.4 验证（撤掉特性必须变红）

- 加特性：`DashLoadoutRegressionTests` **2/2 通过**（全部 `Kind=dash` 角色都真的产生位移，量级 ≈ `MoveSpeed × DashSpeedMul × DashDuration`）。
- 临时 `git stash` 掉 `DashSystem.cs` 的特性再跑：`EveryDashCharacter_ReallyDashes_AndMoves` **失败**，消息为「冲刺期间的位移是 0 —— 整个链路…有一环没接上」；恢复后转绿。
- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **637/637**；架构守卫 `errors=0`。

### 44.5 已知边界

- 冲刺本身没有特效/音效/相机反馈，位移只有约 0.18s × 2.2 倍速 ≈ 2m；手感的「爽度」属于表现层任务，本轮只保证它真的发生。

## 45. 技能属性表按实体号查 + 灰盒技能链探针（2026-11-30 落地，T46）

### 45.1 一句话

上一轮（§44）把 `DashSystem` 的执行顺序修好后，灰盒里按 Shift 仍然纹丝不动。`--skill-probe`（真实键盘事件 + HUD 快照）定位到第二处断点：**技能上下文查属性表用了 `new Entity(id, 0)`**，而 `StatSnapshotTable` 以完整句柄（index + generation）为键 —— generation=0 永远 miss，`DashSkill` 读到 `DashDuration = 0`，`CanCast` 恒假，施放从未发生。R 槽能起 12s 冷却，反证输入层与 HUD/Excel 联动本身是通的。

### 45.2 修法

| 文件 | 改动 |
|---|---|
| `scripts/host/CharacterSession.cs` | `StatSnapshotTable` 新增 `_viewsByActorId`（键 = `Entity.Index`），`Bind` 时与完整句柄表同时写入；新增 `ViewOfActorId(int)`；`SessionSkillContext` 的 `statsOf` 回调由 `id => _stats.ViewOf(new Entity(id, 0))` 改为 `id => _stats.ViewOfActorId(id)` |
| `scripts/host/debug/TrainingRoomScene.cs` | 新增 `--skill-probe`：注入真实 `InputEventKey`（Shift / R / Q）→ 读 `ActorIntent` 掩码、玩家位移、`DashState`、`HudSnapshot.Skills` 的 `HasSkill/Ready/RemainingSeconds/KeyLabel` |

### 45.3 验证

- `--skill-probe`（GreyboxArena，headless）修复后：
  `[SkillProbe] dashMoved=1.72 dashStateSeen=True slot1[has=True,ready=False,remain=0.22,key=LSHIFT] slot3[has=True,ready=True,remain=0.00,key=Q] slot4[has=True,ready=False,remain=11.35,key=R] frames=61 ok=True`
  —— 位移来自冲刺；`slot1` 的倒计时来自 Excel `SkillLoads.CooldownSeconds=1.2`，`slot4` 来自 12s。
- 修复前同探针：`dashMoved=0.00 dashStateSeen=False slot1[ready=True,remain=0.00] ... ok=False`（输入层诊断行显示 `dashPressed=True intent=pressed=0x1`，证明输入没问题、被拒在施放门控）。
- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **637/637**；架构守卫 `errors=0`。

### 45.4 已知边界

- Q / R / F 仍由 `NullSkill` 占槽：按 R 会起 Excel 配的 12s 冷却但无效果。若希望它们显示为「空槽」，只需在 `RefreshHud` 的 `hasSkill` 里排除 `NullSkill`（本轮未做，等口径确认）。
- `--skill-probe` 与其它探针一样以日志 `ok=True/False` 判定，不改进程退出码。


## 46. 输入/技能链路四缺陷：长按不连发、Shift 只生效一次、Q/F 无倒计时、R 冷却可重置（2026-11-30 落地，T47）

### 46.1 一句话

灰盒人验报的四条现象是四个独立断点：① `WeaponState.ContractSlot` 初始化后**全仓没有任何赋值点**（恒为 `NoContractSlot`），`WeaponTriggerSystem` 查不到武器契约 → 只认按下边沿，按住左键不连发；② 数值列 `ManaRegenPerSec` **没有任何读取方**，法力只扣不回 → 冲刺约 10 次（80/8）后永久放不出；③ Q/F 是 `Kind=data` 占位且 Excel 冷却为 0 → 按下虽成功但无任何可见倒计时；④ `NullSkill.CanCast` 恒 `true`，且 `SkillCastSystem` 自己不校验槽位冷却 → R 冷却中再按会再施放一次并把 12s 倒计时重置。

### 46.2 修法

| 文件 | 改动 |
|---|---|
| `scripts/actor/ActorAssemblySystem.cs` | `IWeaponStatsSource` 新增默认方法 `ContractSlotOf(definitionSlot)`；`BuildInit` 把返回值写进 `WeaponState.ContractSlot`（默认 `NoContractSlot`，生产实现给真实槽位） |
| `scripts/host/CharacterSession.cs` | `ContentWeaponStatsSource` 接收 `ContentIndex`，按「combat 武器 id → `ContentIndex.WeaponSlotOf`」解析槽位；无条件注册 `ManaRegenSystem` |
| `scripts/actor/ManaRegenSystem.cs`（新建） | `FixedUpdate`，`Query<Mana>`，按 `StatId.ManaRegenPerSec` 每步回复并夹到 `Mana.Max`；不挂模块（regen=0 时纯空转） |
| `scripts/skill/SkillCastSystem.cs` | 构造 `SkillContext` 前加**通用冷却门控**：`loadout.CooldownRemaining(requested) > 0` → `LastFailure=Cooldown` + `RejectCount++` |
| `scripts/host/composition/ISkillFactory.cs` | `NullSkill.CanCast` 由恒 `true` 改为 `context.IsOffCooldown` |
| `scripts/combat/CombatPipelinePlan.cs` | `AlwaysOnSystems` 登记 `ManaRegenSystem`（反向断言要求） |
| `data/excel/characters.xlsx` + `CharacterContentSet.cs` + `fill_core_roster.py` | Q/F 占位行冷却 `0 → 1.0s`（数据真源 + C# 镜像 + 生成器三处同步；HUD 才有可见倒计时） |
| `scripts/host/debug/TrainingRoomScene.cs` | `--click-probe` 改固定 1/60 并断言 `maxPlayerBullets>=2 && fireRequestedSeen`；`--skill-probe` 扩到 150 帧：第二次冲刺、R 冷却中再按（`rRejected` + 剩余秒数递减）、Q/F 倒计时、法力回复窗口 |

### 46.3 验证（A/B）

`--click-probe`（GreyboxArena，headless）：
- 修复前：`done bullets=2 bulletViews=2 casts=4 maxPlayerBullets=1 fireRequestedSeen=False ok=False`
- 修复后：`done bullets=3 bulletViews=3 casts=5 maxPlayerBullets=2 fireRequestedSeen=True ok=True`

（`casts` 是全局计数、含怪物，所以判据用**玩家子弹峰值**与门控位 `FireRequested`；修复前按住 0.5s 只出 1 发。）

`--skill-probe`：
- 修复前：`dashMoved=1.72 dashMoved2=1.91 slot3[remain=0.00] slot5[remain=0.00] rRejected=False rRemain1=11.85 rRemain2=11.85 manaRegen=0.00 ok=False`
- 修复后：`dashMoved=1.72 dashMoved2=1.91 slot3[remain=0.35] slot5[remain=0.68] rRejected=True rRemain1=11.85 rRemain2=11.52 manaRegen=1.20 ok=True`

（`rRemain2 == rRemain1` 是「R 被重置到 12s 后再走 10 帧」的指纹；修复后按 1/60 递减为 11.52。Q/F 的 0.35/0.68 秒来自 Excel 新写的 1.0s。）

`dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **649/649**（新增 3 例：系统层冷却门控 / `NullSkill` 冷却预检 / 法力回复封顶）；架构守卫 `errors=0`（50 条既有 GS005 warning）。

### 46.4 已知边界

- `--skill-probe` 只冲两次；「冲刺放十次后失效」的根因证据是 `manaRegen=0.00 → 1.20`（修复前该列无人读取），不是靠跑十次去复现。
- Q/F 的 1.0s 是占位值，位于 Excel；以后做成真技能时按设计改表即可，代码 0 行。
- `NullSkill` 仍占槽（HUD 显示图标与倒计时）；是否显示成空槽仍是 §45.4 那条单独口径。


- **`data/generated/` 不入库**：改完 `data/excel/*.xlsx` 后，**每个检出**都要跑 `python -B tools/data_pipeline/gen_content_json.py`。否则代码/表已变、运行期仍读旧 JSON —— 本次 Q/F 首次人验「无倒计时」正是此因（Excel 已 1s，Windows 检出仍读旧的 0）。

## 47. 地块预设 → 组件 → 样式合批（2026-12-01 落地，T48–T51）

### 47.1 一句话

2D 地图格「长什么样」不再写死在视图里：`config/tile_catalog.json` 是唯一预设真源，
换图时系统把样式写进每格实体的 `TileStyle` 组件，视图只读组件并按样式合批画方块。

### 47.2 数据流（单向，无回边）

```text
config/tile_catalog.json
        │ TileCatalogParser.Parse（零 Godot；坏表只告警、不抛异常）
        ▼
TileCatalog（规则 = 地块类型 × 房型；样式 = color / height / sunken / 权重）
        │ MapTileSpawnSystem（换图时按 (seed,x,z) 哈希加权选规则与样式）
        ▼
<MapCell, TileStyle, Transform3> 实体
        │ TileBatchView.Sync(mapVersion)（只读，不回写）
        ▼
按 (颜色 + 高度 + 下沉) 分桶 → 每桶一个 MultiMeshInstance3D（一次 draw call）
```

### 47.3 策划怎么改（只改 JSON，0 行 C#）

`config/tile_catalog.json`，`rules` 每条 = 一类格子的一组样式：

| 字段 | 含义 |
|---|---|
| `cellKind` | `DungeonCellKind`（Floor/Corridor/Wall/Obstacle/Door/SecretPassage…） |
| `roomCategories` | 空数组 = 全部房型；填 `["Boss"]` 等即可让特定房型换样式 |
| `weight` | 同类格子多条规则同时命中时的轮盘权重 |
| `models[]` | 一组可选样式（同一条规则内按 `weight` 随机取） |
| `models[].color` | `#RRGGBB` / `#RRGGBBAA`（本轮色块桩的颜色） |
| `models[].height` | 方块高度 / 格边长（0.06 薄面板，0.55 高墙） |
| `models[].sunken` | true = 顶面贴 y=0（地面压在下方）；false = 底面贴 y=0（墙立在地上） |
| `models[].path` | 预留：真模型路径（当前新视图未使用，见 47.8） |

没填 `color/height/sunken` 时按格子类型走 `TileStyleDefaults` 兜底，取值与改造前
`TileBatchView.ColorFor` 逐项一致——所以老表不改也能跑，只是没有多样式。

### 47.4 组件与系统

`TileStyle`（`scripts/spawn/rooms/TileStyle.cs`，零 Godot，unmanaged，`[Identity] Owner` 首字段）：

| 字段 | 含义 |
|---|---|
| `uint ColorRgba` | 0xRRGGBBAA |
| `float HeightMeters` | 方块高度（米，已乘格边长） |
| `bool Sunken` | 顶点贴地方式 |

- **写入方唯一**：`MapTileSpawnSystem.OnExecute`，在 `Commands.Create` 同一批命令里 `Commands.Set<TileStyle>`（J5）。
- **怎么选**：`Hash(seed, x, z)` → 规则加权轮盘 → 样式加权轮盘。哈希是纯整数混合，
  与遍历顺序无关，所以**同一张图 + 同一份预设逐格稳定**（测试钉住）。
- **房型**：`MapCell.RoomSlot → DungeonLayout.Rooms[slot].Category`；没有布局/槽位越界退 `Undecided`。
- **没命中规则**：回退 `TileStyleDefaults.RgbaFor/HeightRatioFor/SunkenFor(kind)`，每格永远有样式。

### 47.5 视图与合批

- 查询只有 `<TileStyle, Transform3>`，**不再读 `MapCell`**：视图不解释玩法语义，只画数据。
- 分桶键 = `(ColorRgba, HeightMeters, Sunken)`。同色同高同下沉即使来自不同规则也合进一个 MultiMesh。
- 材质必须 `Unshaded`：颜色就是数据，受光会让同一颜色出现多种明暗。
- 版本没变不重建（`Sync(mapVersion)`），避免每帧重建 MultiMesh。

### 47.6 扩展成本（规则 7 核对）

| 要做的事 | 改几个文件 |
|---|---|
| 给某类地块加一种颜色/高度样式 | `config/tile_catalog.json`，**0 行 C#** |
| 让 Boss 房地面换样式 | 同上，加一条 `roomCategories: ["Boss"]`，**0 行 C#** |
| 新增一种地块类型 | `DungeonCellKind` + `TileStyleDefaults` 两处（枚举必须有默认样式），再在 JSON 加规则 |
| 接真模型 | 视图加一条「`path` 非空则用对应 Mesh，否则色块」分支（1 文件），表里填路径 |

### 47.7 验证（可复现）

```text
[Tile3D] cells=11110 buckets=8 viewCells=11110 styles=8 catalogRules=7
         colors=#595966:3368,#62626E:862,#737F73:2,#86868F:1794,#8A7A6A:938,#8C8C99:3511,#9494A0:628,#F2BF33:7
```

- `viewCells == cells`：每个地图格都被画出来（不漏格）。
- `buckets == styles`：每种样式一个 MultiMesh。
- **A/B**：把 Floor 的 `#8C8C99` 改成 `#00FF00` 重跑，`colors` 段变为 `#00FF00:3511`，其余颜色与计数不变。
- `dotnet build` 0/0；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **661/661**（新增 12 例）；守卫 `errors=0`。

### 47.8 已知边界（如实登记）

- **`path` / `scale` / `scaleRange` / `rotationY` 新视图未使用**：旧铺砖路径（`TileLayoutBuilder`/`DungeonTileView`）
  已随 T249/T251 删除，这些列目前没有运行期读取方；接真模型时必须在 `TileBatchView` 补分支，否则就是死列（红线 13）。
- **可通行等玩法属性不搬进样式表**：仍由 `DungeonCellKind` 唯一决定，避免同一概念两条真源。
- **旧铺砖路径已删除**：`TileLayoutBuilder`/`DungeonTileView` 随 T249/T251 下线；当前只剩 `MapTileSpawnSystem` → `TileBatchView` 一条运行期链路，仍共享 `TileCatalog` 数据结构。
- **没有自动像素判据**：WSL 下窗口版 Godot 起不来（240s 超时、无输出），本轮以 headless 自检 + 组件单测 + 颜色 A/B 代替截图读像素；人验直接开 `DungeonWorld.tscn` 看颜色分布。

### 47.9 T58 修正：正式场景 `DungeonGame` 接预设 + 相机俯角（2026-12-01）

用户人验对象是 `DungeonGame.tscn`，不是 `DungeonWorld.tscn`；第一轮只接了后者，于是「和之前没区别」。

| 根因 | 证据 | 修法 |
|---|---|---|
| `DungeonGameScene` 未装载 `tile_catalog.json`（`MapTileSpawnSystem` 单参构造、视图用默认格边长） | 修前 headless `buckets=4 styles=4`、颜色只有默认四色 | 与 `DungeonWorldScene` 同源装载；`_cellMeters` 统一用于 spawn / collision / 出生点 / 视图 / 换图挪人 / 墙体探针 6 处 |
| 正式镜头俯角写死 90°（正俯视） | 修前自检 `pitch=90.0`；正交俯视下只能看到方块顶面 | `CharacterContentSet.DefaultCameraPitchDegrees` 90 → 60（斜俯视，墙立面可见） |

修后 headless 自检：

```text
[DungeonGame] cells=11110 viewCells=11110 buckets=8 styles=8 catalogRules=7
              ... ortho=14.0 pitch=60.0 yaw=0.0 distance=12.0
```

**边界**：俯角仍是代码常量（`CameraPacks` 表暂无该列）；要做成策划可调，加一列后把 `DefaultCameraPitchDegrees` 换成 `row.Float("PitchDegrees", where)`（1 处）。

### 47.10 T59：最基础光照模型（2026-12-01）

| 项 | 值 / 做法 | 说明 |
|---|---|---|
| 桌面材质 | `StandardMaterial3D` 默认 `PerPixel` | 删掉了 `Unshaded`；顶面/侧面出现明暗差，立方体才读得出高度 |
| 方向光 | `DirectionalLight3D`，energy `1.2`，`pitch=-55° yaw=-40°` | 唯一主光；**不投影**（11000+ MultiMesh 实例，阴影代价大） |
| 环境光 | `AmbientSource.Color`，冷灰 `(0.58,0.62,0.72)`，energy `0.55` | 保证背光面不是纯黑 |
| 装配点 | `TileSceneLighting.Attach(root, background)` | 唯一 3D 入口 `DungeonGame` 使用；不要另行建灯 |
| 人物 | `GameViewOptions { LightingDisabled = false }`（仅 DungeonGame） | 地块与人物同一受光模型，否则「地块有光、人物纯平」 |

**口径变化（有意为之）**：原来「颜色 = 地块类型」要求 `Unshaded`；现在为了读立体感，同一类型在不同朝向会有明暗差。
颜色仍然编码类型，只是不再是逐像素一一对应。

**下一步（未做）**：阴影、描边、卡通分级；以及把光照参数挪进 `tile_catalog.json`（目前是 `TileSceneLighting` 里的表现常量）。
### 47.11 T61：3D 铺砖对齐 2D 地图（墙圈 / 房型配色 / 删除 DungeonWorld）（2026-12-01）

用户原话：「2D 是房间外围一圈墙壁，然后是纯黑色的虚空。现在 3D 把纯虚空全部填充墙壁了」
「2D 那个地板颜色都不一样。现在 3D 的颜色都是错误的……把 World 直接删了，以 Game 直接对接 Map2D」。
根因有两条：3D 把 2D `DrawCells` 里「不画的深填充墙」也铺成了方块；地面颜色来自
`tile_catalog.json` 的色块桩，而 2D 用的是 `DungeonRoomStyleSet` 的房型色。

| 项 | 唯一真源 | 3D 侧落点 |
|---|---|---|
| 墙圈判据 | `DungeonMap.IsWallRing(x, z)`：八邻域至少一格是 `Floor` 且 `RoomAt >= 0` | `MapTileSpawnSystem.ShouldRender`：填充墙不写 `TileStyle`，于是 `TileBatchView` 不建实例；实体照建（碰撞/寻路仍需要） |
| 地面/障碍配色 | `TilePalette`：房型 `DungeonRoomStyleSet.FloorColor` + 棋盘格 `0.92` + 障碍压暗 `0.65` | 宿主实现 `RoomStyleTilePalette : ITilePalette` 注入 spawn 层（spawn 仍零 Godot） |
| 墙/门/密道/走廊 | `TilePaletteColors.Default`（2D 视图导出色与 3D 共用同一份默认） | 同一注入路径 |
| 入口 | `scenes/main/DungeonGame.tscn` | `DungeonWorld.tscn` / `DungeonWorldScene.cs` 已删除；场景底色改为纯黑（与 2D 虚空一致） |

- **对账指标改为 `StyledCount`**：`SpawnedCount` 含不渲染的填充墙，`viewCells` 应等于 `StyledCount`。
- 实测（headless）：`[DungeonGame] cells=11110 styled=7563 viewCells=7563 buckets=13`；
  `[DungeonMap2D 自检] walls=4839 wallRing=835`。build 0/0、test 668/668、守卫 errors=0。
- **扩展成本**：新增房型颜色只改 `DungeonRoomStyleSet`（2D/3D 同时变）；新增格类型配色只改
  `TilePalette.ColorFor` + `TilePaletteColors`；两者都不需要改 `TileBatchView`。
- **边界（如实登记）**：`tile_catalog.json` 的 `color` 字段只在**没有注入调色板**时作为兜底
  （单测 / 旧路径）；正式场景的颜色不看它，模型 `height` / `sunken` 仍由预设决定。
---

## 48. 统一攻击三段时序（前摇 → 判定 → 后摇，远程 + 近战）（2026-12-01 落地，T39）

### 48.1 一句话

所有武器的「一次攻击」都是同一台状态机：`Idle → Windup → Active → Recovery → Idle`。三段时长全部来自 `combat.xlsx/Weapons` 的 `WindupTime / ActiveTime / RecoveryTime`（秒，规则值）；远程在进入 Active 的当帧出弹，近战在 Active 窗口内做一次扇形判定；代码里没有任何前摇/后摇/射速常量。

### 48.2 数据

| 列 | 含义 | 约束 |
|---|---|---|
| `WindupTime` | 前摇时长；0 = 瞬发 | ≥ 0 |
| `ActiveTime` | 判定窗口；远程通常 0（当帧出弹），近战必须 > 0 | ≥ 0；`Delivery=Melee ⇒ > 0`（校验器） |
| `RecoveryTime` | 后摇时长；0 = 无后摇 | ≥ 0 |

8 把武器的初值（保证 `windup+active+recovery ≤ FireInterval`，原有射速手感不变）：
pistol `0.02/0/0.05`、smg `0.015/0/0.03`、rifle `0.03/0/0.05`、revolver `0.05/0/0.15`、
bow `0.20/0/0.30`、sniper `0.20/0/0.30`、orb `0.30/0/0.40`、club `0.35/0.15/0.45`。

### 48.3 运行期状态机（唯一写入方）

`WeaponState` 新增 `Phase / PhaseRemaining / PhaseDuration / ActiveDirection / MeleeHitDone`；阶段字段的唯一写入方是 `WeaponTriggerSystem`：

```text
Idle --(输入+冷却允许)--> Windup --(前摇走完)--> Active --(窗口走完)--> Recovery --(后摇走完)--> Idle
```

- **先推进、后起手**：起手当帧写入的 `PhaseRemaining` 不会被本帧 dt 扣掉，新阶段从完整时长开始。
- 零时长塌缩：`windup=0` 当帧进 Active；`active=0` 当帧塌缩进 Recovery；`recovery=0` 当帧回 Idle。因此三段全 0 的武器与改动前逐帧一致（`ZeroTimings_PreserveOldCadence` 钉住）。
- 冷却仍从**起手帧**开始计（`FireInterval` 语义不变）；实际周期 = `max(FireInterval, windup+active+recovery)`。
- `ActiveDirection` 在进入 Active 时锁定，之后瞄准改变不影响这一挥。

### 48.4 近战弧（`MeleeArcSystem`）

- **触发（T76 / v96 改正）**：**只由武器阶段驱动** —— `Delivery==Melee && Phase==AttackPhase.Active && !MeleeHitDone`。`MeleeHitDone` 由 `WeaponTriggerSystem.EnterActive` 在每个判定窗口进入时清零，语义是「这个窗口还没结算过」；判定窗口本身就是系统状态，不需要额外的施放事件。
- **判定**：`MeleeArcSystem` 在 FixedUpdate、`DamageResolutionSystem` 之前，对 `Phase==Active && !MeleeHitDone` 的近战攻击者做一次水平扇形判定：距离 ≤ `Range + 目标半径`、角度 ≤ `SpreadDegrees/2`、竖直 ≤ `目标半高 + HitRadius`；命中的每个敌对目标写一条 `HitRecord`（`Projectile = Entity.None`）。
- 伤害/暴击/命中特效全部来自契约与角色数值包；结算仍走唯一的 `HitBuffer → DamageResolutionSystem`（不直接改 `Health`）。
- 一次挥击只结算一次：无论是否命中，结算后写 `MeleeHitDone=true`；窗口结束（离开 Active）不再触发，下一次攻击由 `EnterActive` 重新清零。
- **为什么删掉 `SkillState.MeleeCastPending`（T76）**：旧写法把两个互不相关的时序当成一件事——「施放」发生在按下左键那一渲染帧（`SkillCastSystem`），「判定窗口」发生在前摇之后（`WeaponTriggerSystem`）。`MeleeArcSystem` 看到「标志在、窗口还没开」就按过期清掉，于是**任何前摇 > 0 的近战武器都打不到人**（大棒前摇 0.35s；窗口打开时技能已在冷却，不会重新置位）。实测诊断：`activeFrames=10 activeWithPending=0 pendingSeen=False meleeSwings=0`。玩家与怪物走同一条路径，所以双方都打不到人。

### 48.5 扩展点（规则 7）

| 要做的事 | 改几个文件 |
|---|---|
| 调某把武器的前后摇 | `combat.xlsx/Weapons` 三列，**0 行 C#** |
| 新增一种近战判定形状（盒/锥） | `MeleeArcSystem` 内分支（1 文件） |
| 新增攻击类型（远程/近战之外的投送） | 在 `WeaponDelivery` 上分支；时间轴本身不改 |
| 让表现层播前摇/后摇动画 | 只读 `WeaponState.Phase/PhaseDuration`，不改状态机 |

### 48.6 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **681/681**（新增 13 例：时间轴 6 + 近战弧 7）。
- `validate_content_xlsx.py` **6695 项** exit 0（含 `Delivery=Melee ⇒ ActiveTime>0`）。
- 架构守卫 `errors=0`（50 条既有 GS005 warning）。
- A/B：`DataWindup_ChangesDelay` 把 `windup` 从 0.1 改成 0.5 后，首次开火从第 5~7 帧移到 28~32 帧（数据驱动可证）。
- headless `GreyboxArena.tscn --quit-after 240`：自检 `actors=5/5 monsters=4/4`、怪物正常开火，无新增 ERROR。

### 48.7 已知边界（如实登记）

- 时间轴按渲染帧推进（`WeaponTriggerSystem` 在 Update 组，与既有 `FireInterval` 冷却同一口径）；固定步的判定窗口由 `ActiveTime` 撑开，极低帧率下窗口可能只有一个固定步。
- 只有 `PrimaryAttack` 槽走这条攻击时间轴；冲刺/切武器/交互等非攻击技能不受影响。
- 近战一次挥击命中扇形内**所有**敌对目标（不是只打最近一个）；如需单体判定，在数据层加目标数上限。
- `MeleeArcSystem` 排除了已死目标与无敌帧目标；尸体回收仍由 `CorpseDelay`（T37/T57 数据）控制。
- 表现层尚未消费 `Phase`（前摇/后摇动画、HUD 进度条），归 T40/T41。

## 49. 场景物件：数据 → ECS 实体 → 组件决定逻辑（2026-12-01，T63）

### 49.1 一句话

`DungeonMap.Props` 的每条物件由 `MapPropSpawnSystem` 摊成一个 ECS 实体；**能不能挡路 / 挨打 / 拾取 / 触发
由组件存在性决定**；`tile_catalog.json` 的 `propRules` 只决定颜色/高度/下沉（视觉）。

### 49.2 数据流（单向）

```text
DungeonPropPlanner.Populate ──► DungeonMap.Props
                                      │
                         MapPropSpawnSystem.Load / OnExecute
                                      │（Commands.Create/Set，J5）
                                      ▼
                 <MapProp, Transform3, PropStyle>（+ 按分类的能力组件）
                                      │                         │
                     PropBatchView（只读）          MapTileSpawnSystem._propBlockers
                     （按颜色/高度/下沉合批）        （占格叠加层，IsWalkable 直接生效）
```

### 49.3 组件契约（逻辑 = 组件存在性）

| 物件分类 | 组件集合 | 语义 |
|---|---|---|
| `Building` | `MapProp + Transform3 + PropStyle + PropBlocking` | 多格占地、挡路 |
| `Solid` | 同上 | 挡路且（后续）不可破坏 |
| `Breakable` | 上述 + `Health + Hurtbox + Team(Destructible) + DeathState + IncomingDamage` | 复用现有命中/伤害/死亡链路 |
| `Reward` | `MapProp + Transform3 + PropStyle + PropPickup` | 不挡路；拾取逻辑下一轮 |
| `Trap` | `MapProp + Transform3 + PropStyle + PropTrap` | 不挡路；触发逻辑下一轮 |

- `MapProp` 存画布格坐标与 footprint（`X/Z/Width/Depth/RoomSlot/Variant`），位置真源仍是 `Transform3`（占地中心）。
- `PropBlocking` / `PropPickup` / `PropTrap` 是**标记组件**；系统不 `switch(Kind)`，只查组件。

### 49.4 系统与顺序

场景装配顺序（`DungeonGameScene._Ready`）：

```text
MapTileSpawnSystem    优先级 0   格实体 + 清空/重建占格叠加层
PropReclaimSystem     优先级 1   回收已死物件（解除占格 + Destroy）
MapPropSpawnSystem    优先级 2   摊装新图物件（清空占格 → 销毁旧实体 → 创建 + 登记占格）
TileCollisionSystem   优先级 3   人物移动后按 IsWalkable 回滚（含物件占格）
```

- **回收必须在摊装之前**：换图时若先摊装，旧的已死物件会在新图上被二次解除占格（可能误删新物件的占格）。
- `PropReclaimSystem` 只查 `<MapProp, DeathState>`；物件没有 `Lifespan`，因此不会与 `TransientReclaimSystem` 的子弹/尸体链重叠。
- 可破坏物件的 `Team` = `TeamId.Destructible`（枚举 16）：双方子弹都视为敌对目标；AI 目标查询要求 `ActorIdentity`，物件没有该组件，因此不会被怪物当成攻击目标。

### 49.5 预设：`propRules`（只决定视觉）

`config/tile_catalog.json` 新增 `propRules`，复用 `TileModelEntry` 的 `color/height/sunken/weight` 字段：

```json
"propRules": [
  { "propKind": "Building", "models": [ { "color": "#9E6B42", "height": 0.9, "sunken": false } ] },
  { "propKind": "Trap",     "models": [ { "color": "#F25238", "height": 0.04, "sunken": true } ] }
]
```

- `variant`（-1 = 任意）与 `roomCategories`（空 = 全部房型）用于细分样式。
- 缺省时回退 `PropStyleDefaults`（与 2D 地图的物件配色一致）。
- **逻辑数值不在这张表里**：挡路/可破坏/拾取/触发由组件决定，预设只回答「长什么样」。

### 49.6 视图：`PropBatchView`

- 只读 `<MapProp, PropStyle, Transform3>`，按 `(颜色, 高度, 下沉)` 分桶，每桶一个 MultiMesh（一次 draw call）。
- 多格建筑用**每实例非均匀缩放** `(Width, 1, Depth)` 覆盖 footprint，不需要为每种尺寸单独建桶。
- `Sync` 同时比对「地图版本」与「存活物件数」：物件被回收不会改变地图版本，只比版本会残留方块。

### 49.7 验证（可复现）

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **694/694**（新增 26 例）。
- headless `DungeonGame.tscn --quit-after 240`：
  `props=45 propView=45 propBlocked=90`，无「物件视图数 != 物件实体数」告警。
- 架构守卫 `errors=0`（50 条既有 GS005 warning）。

### 49.8 扩展成本（规则 7 核对）

- **新增一种视觉变体**：只改 `propRules`（0 行 C#）。
- **新增一种物件品种**：在现有分类下只改 `propRules` 的 `variant`。
- **新增一类逻辑**（例如「可推动」）：新增 1 个标记组件 + 1 个系统；`MapPropSpawnSystem` 只多一行挂载，`PropBatchView` 不改。

### 49.9 已知边界（如实登记）

- **可破坏物本轮一击即碎**：`Health.Current/Max = 0`（伤害链路要求组件存在；耐久数值属于玩法数值，
  待 `combat.xlsx` 增加 Props 表后接数据，不在代码里写死）。
- `PropPickup` / `PropTrap` 只有标记组件，拾取与陷阱触发**尚未实现**（下一轮）。
- `DamageResolutionSystem` 的 `ActorKilled` 事件对物件也会发出（victim 句柄 = 物件实体）；
  表现层若按事件统计击杀，需要自行按组件区分。
- 物件阻挡按**格**判定（与 `MapCells.IsWalkable` 同源），不做圆形体积碰撞。
- `propRules` 的颜色是 3D 白盒真源；2D 视图仍用自己的导出色（默认值与 `PropStyleDefaults` 对齐），
  改 `propRules` 只改 3D 外观。

---

## 50. Debug 可观测性：怪物头顶名称/血条 + Q 切武器（2026-12-01 落地，T64）

### 50.1 一句话

debug 场景里每只敌方角色头顶显示「定义 id + 当前/最大血量 + 血条」；按 Q 在可用武器间循环切换，debug 面板显示当前武器与「Q 切武器」提示。

### 50.2 怪物头顶 HUD

- **数据**：`CharacterSession.CollectMonsterDebugInfo(List<MonsterDebugInfo>)` 查询 `ActorIdentity + Health + Transform3`，按 **`Team=Enemy`** 过滤（含 `Elite`/`Boss`；玩家与中立不显示），名称取 `ActorDefinition.Id`，高度取 `Hurtbox.Height`。
- **视图**：`MobDebugHud : Node3D`，每只怪一组节点（`Label3D` + 背景条 `QuadMesh` + 填充条 `QuadMesh`）。血条按 `Hp/MaxHp` 比例缩放并左对齐补偿；全部 `Billboard` 朝向相机；实体消失（死亡/离场）即 `QueueFree`。
- **开关**：只在 `ShowDebugPanel` 打开的 debug 场景创建；纯表现层，只读快照。
- **日志**：怪物集合变化时打印 `[MobHud] entries=N names=...`（headless 验收证据）。

### 50.3 Q 切武器

- **数据**：`characters.xlsx/SkillLoads` 的 `WeaponSwap` 行 `Kind` 由 `data` 改为 `weapon_swap`（7 个英雄包；怪物没有该槽）。生成器、内置镜像、校验器 `SkillKind` 三处同步。
- **技能**：`WeaponSwapSkill` 从当前（或本帧待落地）槽位之后循环，只接受 `Delivery=Projectile/Melee`，跳过 `SpawnActor/Instant/Beam/Aura/Throw`；返回 `SkillCastResult.SwapWeapon(nextSlot)`。
- **落地（J1）**：`SkillCastSystem` 只写请求字段 `WeaponState.HasPendingSwap/PendingContractSlot`；`WeaponTriggerSystem` 下一帧改 `ContractSlot` 并清阶段/冷却/蓄力。这样技能层不碰计时字段，新武器不继承旧后摇。
- **近战**：`FireProjectileSkill` 的「是否近战」改为看**契约 `Delivery`**（不再看技能行 `ProjectileId` 是否为空），切到大棒后左键走 `MeleeArcSystem`。
- **面板**：`DebugOverlayPanel` 展开态增加「武器 `<id> (<Delivery>)`  Q 切武器」。

### 50.4 扩展点（规则 7）

| 要做的事 | 改几个文件 |
|---|---|
| 换成正式背包/武器栏 | `WeaponSwapSkill` 改读栏位数据；`WeaponState` 请求→落地链路不变 |
| 血条改真实 UI（Sprite3D/Control） | 只换 `MobDebugHud` 的节点构造 |
| 显示更多怪物信息（抗性/状态） | `MonsterDebugInfo` 加字段 + `MobDebugHud` 文本拼接 |

### 50.5 验证

- `dotnet build` 0 错 0 警；`dotnet test tests/BiuBiuOrigin.Tests.csproj` **684/684**（新增 3 例切武器）；`validate_content_xlsx.py` **6695 项**；守卫 `errors=0`。
- headless `GreyboxArena.tscn --skill-probe`：
  ```text
  [MobHud] entries=4 names=goblin_archer,goblin_grunt,ogre_brute,slime_401
  [SkillProbe] ... weaponBefore=pistol_101 weaponAfter=bow_201 ok=True
  ```
- **基线对照**：灰盒 `actors=6/5` 的「场景不完整」告警在未含本轮的 `c337db6` 上**同样存在**（T60 子弹销毁特效视图被计入角色视图），与本轮无关。

### 50.6 已知边界（如实登记）

- 切武器是 **debug 级循环**，不是正式背包：顺序取决于武器在 `ContentIndex` 的注册顺序（当前从手枪切到弓），且不保存、不按角色配置。
- 只接受 `Projectile` / `Melee`；生怪、即时、光束、光环、抛掷投送会被跳过。
- 血条只在 `ShowDebugPanel` 的 debug 场景出现；正式 UI 尚未接。

---

## 51. 近战可见性与运行时探针（2026-12-01 落地，T71）

### 51.1 一句话

近战伤害链本来就是通的；用户看不到的是**表现**。现在 Active 窗口内攻击者前方会画一块占位挥击面片，并新增 `--melee-probe` 从运行期真状态证明「掉血 + 面片出现过」。

### 51.2 挥击面片（`MeleeSwingFx`）

- **数据**：`CharacterSession.CollectMeleeSwingVisuals` 查询 `WeaponState + Transform3`，筛 `Phase==Active` 且契约 `Delivery=Melee`；`Range/SpreadDegrees` 走 `ValueResolver`（换近战武器面片随数据变）。
- **视图**：每个攻击者一块贴地 `PlaneMesh`（长度=`Range`、宽度=`2*range*tan(spread/2)`、最小 0.3m），朝向 `ActiveDirection`，半透明、无光照、关背面剔除与深度测试；离开 Active 即回收。`SwingCount` 记录「新出现一次挥击」，供探针读。
- **纯表现**：只读 ECS/契约，不写任何玩法状态；玩家与怪物共用（食人魔挥棒也能看到）。

### 51.3 `--melee-probe`

状态机：找最近敌人 → 每 65 帧注入 Q 直到 `club_401`（到达时补发 Q 释放，避免一直按住被切走）→ 把玩家钉到敌人后方 1.5m → 每帧强制瞄准并按住左键 → 45 帧后读敌人 `Health.Current` 与 `SwingCount`。

**关键诊断（本轮真因）**：`ForceAimAndPrimary` 只改内层 `PlayerInputIntentSource`，而玩家实际意图源是 `CursorAimInputSource`，它每帧用鼠标世界点**覆盖**瞄准。所以探针一开始 `activeDir=(-0.69,0,-0.72)`、`dot=-0.722`，挥向身后，`meleeHits=0`。新增 `CursorAimInputSource.ForceAimDirection(NVector3?)`（`_forcedAim ?? _aimDirection`）作为探针/测试的强制瞄准覆盖后，`activeDir=(0,0,1)`、`dot=1.000`、`meleeHits=1`、`damage=26.2`。**真实鼠标瞄准路径不受影响**。

### 51.4 验证

```text
[MeleeProbe] weapon=club_401 hpBefore=40.0 hpAfter=13.8 damage=26.2
             swingSeen=True swings=20 meleeSwings=1 meleeHits=1
             activeDir=(0.00,0.00,1.00) toEnemy=(0.00,0.00,1.00) dot=1.000
             playerTeam=Player enemyTeam=Enemy ok=True
```

- `dotnet build` 0/0；`dotnet test` **697/697**；守卫 `errors=0`。
- 人验：切到大棒按左键，前方出现黄色半透明面片，怪物头顶血条按 26.2 下降。

### 51.5 已知边界（如实登记）

- 面片是**占位矩形**，不是扇形/动画；正式特效归 T40/T41。
- `SwingCount` 在探针里报 20（多只近战 actor / 重复出现的计数），只用于「出现过」判定，不当作挥击次数。
- 灰盒 `actors=6/5` 告警在基线 `c337db6` 同样存在（T60 子弹销毁特效视图被计入角色视图），与本轮无关。

## 53. 表现反馈系统：闪白 / 命中特效（T40 落地；顿帧 / 震屏于 T214 删除）

> **T214 删除**：`CombatFeedbackState`、`CombatFeedbackDirector` 的顿帧/震屏统计、`TopDownCameraRig.SetShakeOffset`、
> `DamageApplied.HitStopMs/ShakeIntensity`、`DamageProfile/HitRecord` 的同名字段，以及灰盒探针里的 `hitStopSeen/shakeSeen`。
> 原因：数据列 `Effects.HitStopMs/ShakeIntensity` 在 T211 删除后，`ArtPackContract.TryResolveHitVisual` 恒返回 0，
> 整条链路只有 0 在流动 —— 留一条「看起来能调手感」的空管线比没有更容易骗人。
> 需要顿帧/震屏时按五处一起加：数据列 → 契约 → 事件载荷 → 状态机 → 读取方。

### 53.1 现状分层

| 层 | 东西 | 纪律 |
|---|---|---|
| `Game.Host.Presentation.CombatFeedbackDirector` | 订阅 `DamageApplied` / `HitEvent` / `ActorKilled`，只做计数与诊断摘要（hit/damage/killed/attacked/effects/afterFlush） | 只收不发，不写世界 |
| `CharacterSession` / `TransformBridge` | 视图插值按固定步无条件推进 | 逻辑 Tick 永远按真实 delta 推进，没有时间缩放 |

### 53.2 闪白与命中特效（唯一链路）

- 闪白：逻辑层唯一真源 `IncomingDamage.FlashRemaining`（`IncomingDamageSystem` 递减）；
  `ActorViewDirector.ApplyHitFlash` 每帧读它换材质（§50/T67）。
- 命中特效：`ImpactEventSystem → SessionCommandSink.SpawnEffect → ContentSpawner.TrySpawnEffect`
  生成 `View + Lifespan + ViewAppearance` 实体，`TransientReclaimSystem` 按 `Lifespan` 回收。
  **不新增第二条特效回收路径**。

### 53.3 已知边界（如实登记）

- `DamageApplied` 载荷只有 `Amount / IsCrit / Type / EffectSlot`；表现需要更多信息时，先加契约列再加载荷，不允许旁路读组件。
- `CountLiveEffects` 按 `<SpawnTrace, Lifespan>` + `Capability.Effect` 计数（`TrySpawnEffect` 不写 `ContentSlot`），
  只是探针用的诊断入口，不在热路径调用。
- 命中闪白是纯色材质替换，不是着色器脉冲；要做渐变亮度属于表现打磨，不改变本节契约。

## 54. 预设 → 数据 → 模型：美术资产归一化与外观包接线（2026-12-01，T72/T73）

### 54.1 三层各是什么

| 层 | 真源 | 落点 |
|---|---|---|
| **预设** | `data/excel/combat.xlsx` / `characters.xlsx` 的 `VisualPacks` | 一行 = 一个外观包：`Id / ModelPath / Scale / TintHex / AnimClips / Note` |
| **数据** | `data/generated/combat.json` / `characters.json` | 场景由 `CharacterContentSet.BuildFromGeneratedFiles()` 读入；`ModelPath` 原样交给表现层 |
| **模型** | `素材/`（第三方原料，只读、不入库） | `tools/art/normalize_models.py`（Blender headless）→ `assets/models/<key>.glb` |

`Objects.VisualPack`（combat 侧 26 行）与 `VariantAssembly.VisualPack`（characters 侧 5 行）是外观包的外键；物件/角色只存包 id，不存模型路径。

> **T207 更新（2026-12-03）**：外观注册补齐三处此前静默失效：
> ① 怪物/精英不再被 `RegisterEnemyPlaceholderStyles` 无条件覆盖成箭头，而是按自身 `ArtPacks` 注册（无 `ModelPath` 才回落箭头）；
> ② 特效实体不再永远走 `-1` 默认胶囊：`ContentSpawner.TrySpawnEffect` 写 `VisualSlotIds.EffectBase + effectSlot`，`CharacterSession.RegisterEffectStyles` 按 `Effects.ArtPack` 注册样式；
> ③ `TintHex` 进入 `VisualPackSpec`，武器/子弹/怪物白模都会染色（glb 材质暂不染色）；命中特效只由攻方 `ImpactEventSystem` 播放，`ActorFxDirector` 只负责死亡特效；空模型武器注册箭头回退，不再完全不可见。

### 54.2 为什么需要归一化

素材尺寸任意（人物原生高 2.65m、枪械最长边 6.3m），且 Blender 的 glTF 导入器会为带骨骼模型生成一个名为 `Icosphere` 的骨骼显示辅助网格——它不在源 glb 里、Godot 也看不到，但会把 Blender 侧的包围盒量歪。流水线统一解决三件事：

1. **尺寸**：`actor` 按 Blender 世界 Z（身高）缩放到目标米数；`weapon` 按最长边缩放到目标长度；
2. **贴地**：底面 min Z 归零；
3. **干净**：删除导入器辅助网格，只导出真实网格。

回读自检要求尺寸误差 ≤1%、贴地误差 ≤0.01，13 个输出全部通过。

### 54.3 产物与边界

- `assets/models/` 是**构建产物**（`assets/` 已入 `.gitignore`），与 `data/generated/` 同性质：可随时重建，不入库。Godot 仍需导入它（**不要**放 `.gdignore`）。
- 缩放/抬升烘在导出 glb 的 `NormalizedRoot` 节点上。**视图层实例化后必须用一层 holder 承载 `Scale`，不能直接改实例根的 `Scale`**，否则会把烘进去的归一化擦掉。
- 重建命令见 `tools/art/normalize_models.py` 顶部 docstring（`blender --background --factory-startup --python ... -- --assets-root <素材根>`）。

### 54.4 新增一个模型要改几处

1. `tools/art/normalize_models.py` 的 `MANIFEST` 加一行（key / 源路径 / 类型 / 目标米数）；
2. 对应 `VisualPacks` 行的 `ModelPath` 指向 `res://assets/models/<key>.glb`（改 xlsx 生成器种子）；
3. 跑一次 Blender 脚本 + `gen_content_json.py`。

**C# 0 行**（视图按 `ModelPath` 加载）。`Scale` 列留作运行期微调倍率：归一化后的模型为 1.0，英雄变体用 1.12 / 0.94 表达体型差。

### 54.5 本轮配型与目标尺寸

| key | 源（`素材/`） | 目标 |
|---|---|---|
| hero_humanoid | 卡通人物带全套动画/金发白男.glb | 1.8m 高 |
| goblin_humanoid | 卡通人物带全套动画/商人无动画.glb | 1.2m 高（NPC 商人，无动画） |
| ogre_turret | 炮台/Gun Cannon Turret.glb | 2.6m 高（旧占位，已不被外观包引用） |
| slime_skull | RPG武器/Skull.glb | 0.7m 高（旧占位，已不被外观包引用） |
| slime_bomb | 马里奥风格平台/Bomb.glb | 0.8m 高（旧占位，已不被外观包引用） |
| monster_skeleton | 海盗场景带动画/Skeleton.glb | 1.2m 高（哥布林三兄弟，带动画） |
| monster_captain | 海盗场景带动画/Pirate Captain.glb | 2.4m 高（食人魔精英，带动画） |
| monster_sharky | 海盗场景带动画/Sharky.glb | 1.0m 高（史莱姆·骷髅型，带动画） |
| monster_mako | 海盗场景带动画/Mako.glb | 1.2m 高（史莱姆·炸弹型，带动画） |
| weapon_pistol / revolver / smg / rifle / sniper / bow / club / orb | 枪械/*、RPG武器/* | 0.28 / 0.30 / 0.55 / 0.85 / 1.05 / 1.40 / 0.90 / 0.25m 长 |
| proj_bullet_small | RPG武器/Coin.glb | 0.12m 最长边（居中） |
| proj_bullet_heavy | RPG武器/Gold Ingots.glb | 0.18m 最长边（居中） |
| proj_arrow | RPG武器/Arrow.glb | 0.70m 最长边（居中；绕 X +90° 指 +Z） |
| proj_bomb | 马里奥风格平台/Bomb.glb | 0.30m 最长边（居中） |
| proj_energy | RPG武器/Mineral.glb | 0.15m 最长边（居中） |

朝向：人物源模型面朝 Blender −Y，导入 Godot 后即游戏前方 +Z；枪械枪口沿 +X，挂到角色右手时统一 yaw −90° 对齐 +Z。投射物在归一化阶段居中并（仅箭矢）转向 +Z，见 §54.9。

### 54.6 预设数据接线（T73）

- combat 侧 **19 个包**（6 actor + 8 武器 + 5 投射物）填入 `res://assets/models/<key>.glb`，`Scale` = 1.0；`vp_none` 是唯一「有意无模型」的白模包；
- characters 侧 **5 个英雄变体包**指向同一个 `hero_humanoid.glb`，`Scale` = 1.0 / 1.12 / 0.94 / 1.0 / 1.0；
- 投射物 5 个包的模型与归一化口径见 §54.9（T139–T141），不再保持白模；
- **种子漂移修复**：`gen_characters_xlsx.py` 里 7 条 `Interact`（F）冷却仍是 0，而真表已是 1.0s（T47 只改 xlsx、漏同步生成器）。不修的话，任何人重跑生成器都会把 F 的 1s 冷却退回 0；本轮补齐并在种子处注明；
- 用例 `VisualPackModelWiringTests`（3 例）直接读两份真 xlsx：模型包必须 `ModelPath` 前缀 `res://assets/models/`、后缀 `.glb`、`Scale>0`；白模包必须保持空。**验证**：校验器 6719 项 exit 0，build 0/0，test 700/700。

### 54.7 已知边界（如实登记）

- `assets/models/` 默认不入库：干净检出必须先跑一次 Blender 脚本，否则校验器报 ModelPath 不存在、运行期回退白模（与 `data/generated/` 的约定一致）。**唯一例外**是 `hero_humanoid.glb`（见 §54.7.1）。
- 特效仍为白模；投射物已接真实模型（§54.9）；动画播放器已接（见 §55）。
- 武器挂点/朝向由表现层常量决定（T74），尚未做成表列。

#### 54.7.1 模型资产缺失的静默回退与替身策略（T264，2026-12-18）

**这是本工程最容易误判的一类故障：模型缺失不报错。** 数据表 `ArtPacks.ModelPath` 写着
`res://assets/models/hero_humanoid.glb`、`ActorViewDirector` 的绑定链也完全正确，但只要磁盘上没有
这个 glb，`ResourceLoader.Load<PackedScene>` 返回 `null`，视图层就**静默回退到占位几何**（角色/敌人
是箭头或三棱柱、`vp_none` 更彻底地隐形）。编译、测试、架构守卫、`validate_content_xlsx.py` 都不会红
——症状只剩“人物看起来是个三棱柱”。测试人物 `first_hero` 就曾因此被误认为逻辑 bug：绑定一直是对的，
断的只是**二进制资产在不在**。

根因是两层资产约定叠加：① `素材/` 是只读的第三方素材库，**不随仓库分发**；② `assets/` 是
`tools/art/normalize_models.py` 的构建产物，默认被 `.gitignore` 整目录忽略。于是干净检出既没有源素材、
也没有归一化产物，glb 必然缺失。为此本轮：

| 改动 | 内容 |
|---|---|
| `.gitignore` 例外 | `assets/` 改为 `assets/*` + `!assets/models/` + `assets/models/*` + `!assets/models/hero_humanoid.glb`（顺序：先放行目录、再放行目录内单文件；git 不会进入被忽略的目录） |
| CC0 替身模型 | `assets/models/hero_humanoid.glb`（Quaternius Cube Guy，CC0；glTF 2.0 / 32 骨 / 18 段动画 / 高约 1.8m）入库，sha256 `786f7b41f71f4c34e82d3115b9c5b9d562c2e4748647b5368f30c6befae79d7e` |
| 可复现转换 | `tools/art/fbx_to_glb.mjs`（three@0.160.1 headless，polyfill 浏览器 API、剥离 headless 解不了的贴图、动画名取骨骼前缀后的尾巴、缩放 0.0067 → 1.8m）+ `tools/art/README_STANDIN_HERO.md`（来源/命令/片段清单） |
| 动画映射修正 | 替身模型的攻击片段名是 `Idle_Attack`（不是旧素材的 `Idle_Atta`）；`lit_test_hero` / `vp_dummy` 的 `AnimClips` 同步改正。`AnimationClipMap` 只做全等 / 后缀匹配 / 按竖线分段全等，**不做前缀匹配**，写错就是攻击时静默不播 |
| 回归门禁 | 生成物用例 `VisualPackModelWiringTests.GeneratedCombat_PinsHeroModelAndStandInAsset`：生成物里 `lit_test_hero.ModelPath` 与 `attack=Idle_Attack` 必须对；独立用例 `VisualPackModelWiringTests.HeroStandInGlb_ExistsAndHasGlbMagic`：仓库根 `assets/models/hero_humanoid.glb` 必须存在且前 4 字节为 `glTF`（不依赖 `data/generated/`，干净检出也会执行） |

**替身策略的边界**：替身只在“原版素材不可得”时保证绑定链可跑通，不代表最终美术。原版素材恢复后
运行 `tools/art/normalize_models.py` 会**覆盖同名文件**，把 `hero_humanoid.glb` 换回真实资产；届时
`fbx_to_glb.mjs` 与 `README_STANDIN_HERO.md` 可一并删除。新增模型仍走 §54.4 的三步，不需要为替身
加任何特殊分支。

**运行前资产门禁（T265，2026-12-18）**：上述「静默回退」现在由 `tools/check_runtime_assets.py`
在启动前拦截。它以 `data/generated/combat.json` 的 `ArtPacks`（`Id` / `ModelPath`）为检查面，
以 `data/generated/characters.json` 的 `Actors.VisualPack` 判定「是否被角色引用」：

- `ModelPath` 为空 / `null` → 跳过（`vp_none` 的「有意无模型」语义）；
- 被角色引用但文件不存在 → **ERROR**，退出码 1（运行期会静默变三棱柱/箭头）；
- 未被角色引用（武器/子弹等，箭头回落属既定设计）→ **WARNING**，仍退出码 0；
- 生成物缺失 / JSON 损坏 → **环境错误**，退出码 2，提示先运行 `tools/data_pipeline/gen_content_json.py`
  （干净检出没有生成物时不能误报成缺模型）。

`tools/run_game.sh` 在启动 Godot 前自动调用该脚本；门禁不过即打印「已中止启动，请先补齐模型资产」并退出。
临时排查可用 `--skip-asset-check` 跳过，该参数不会透传给 Godot。

### 54.8 运行期接线：怪物/武器渲染真实模型（T74）

#### 54.8.1 数据侧

`CombatVisualPackCatalog`（`scripts/data/CombatVisualPacks.cs`，零 Godot）是 combat 侧外观包的**唯一运行期读取入口**：

- 输入：`data/generated/combat.json` 的 `VisualPacks` 表（`GeneratedContentSet.RequireSheet("combat", "VisualPacks")`）；
- 输出：`Id → VisualPackSpec { ModelPath, Scale }`；
- 失败语义：缺列 / 空 Id / 重复 Id / `Scale <= 0` 一律抛中文 `ContentLoadException`（带表名 + 行号 + 列名 + 实际值），不静默降级。

`CharacterContentSet.BuildFromGenerated` 在读完 characters 侧外观包后构建它并暴露为 `CombatVisualPacks`；`BuildBuiltinV1`（测试兜底）保持空目录。

#### 54.8.2 怪物外观

`CharacterSession.BuildCombatViewStyle(definitionSlot, definitionId)`：

```
ActorDefinition.Id → ContentIndex.ObjectSlotOf(id) → ObjectArchetype.VisualPackId
                   → CharacterContentSet.CombatVisualPacks.TryGet(packId) → ActorViewStyle
```

注册键 = 定义槽位号（与 `ActorAssemblySystem` 写进 `ViewAppearance.VisualSlotIndex` 的值同源）。没有外观包或包里 `ModelPath` 为空时回退箭头白模。

#### 54.8.3 武器模型挂点

- `RegisterWeaponStyles()` 遍历 `ContentIndex.WeaponCount`，键 = **武器契约槽位号**（与 `WeaponState.ContractSlot` 同源），值 = 该武器 Object 的 `VisualPack` 样式；
- `ActorViewDirector.Apply` 每帧读 `WeaponState.ContractSlot` 并进入外观哈希 —— **换武器会触发重建**；
- 挂点：`WeaponModel` holder 挂在角色视图根下，位置 = 角色显示身高 × `(0.28, 0.55, 0.15)`，`RotationDegrees.Y = -90°`（源资产枪口沿 +X，转到游戏前向 +Z）；武器自身的归一化缩放落它自己的 holder，不继承角色缩放；
- 有真实武器模型时，白模回退路径**不再叠画**占位箭头。

#### 54.8.4 缩放口径（重要）

T72 把「缩放到目标米数 + 底面贴地」烘在导出 glb 的 `NormalizedRoot` 节点上。因此：

- 模型实例化必须套一层 holder，`ModelScale` 写在 **holder** 上，**绝不写 glb 实例根的 `Scale`**（写了就把归一化擦掉）；
- 有模型的视图，其 root 保持**单位缩放**；白模视图才把缩放写在 root 上。

#### 54.8.5 探针

`GreyboxArena --model-probe`：等 30 帧（出生 + 外观套完）后读回
`CharacterSession.ModelViewCount / WeaponViewCount / ModelFallbackCount`，判据：

```
models >= actors（玩家 + 敌方角色数） && weaponViews > 0 && fallback == 0
```

实测 `actors=5 models=5 weaponViews=5 fallback=0 ok=True`。
**A/B 反证**：强制怪物回退白模 → `models=1 ok=False`；注释掉 `RegisterWeaponStyles()` → `weaponViews=0 ok=False`。

#### 54.8.6 已知边界

- `_modelViews/_weaponViews` 只在重建时维护，视图池回收时不主动剔除；探针是静态场景读数，够用。
- 人物/怪物/武器的动画见 §55（本节只讨论模型接线）。
- 投射物已接真实模型（§54.9，T139–T141）；`--model-probe` 的 `models` 仍只统计角色模型，子弹模型由 `--weapon-chain-probe` 的 `projectileModels` 统计。

### 54.9 子弹外观：预设 → 模型 → 视图（2026-12-02，T139–T141）

**链路口径（唯一真源）**：

```
characters.xlsx/SkillLoads.WeaponId（= combat.xlsx/Weapons.Id）
  → combat.xlsx/Weapons.ProjectileRef（Objects.Id，如 bullet_101）
  → combat.xlsx/Objects.VisualPack（vp_proj_bullet_small）
  → combat.xlsx/VisualPacks.ModelPath（res://assets/models/proj_bullet_small.glb）
```

`SkillLoads.ProjectileId` 已在 T209 删除；子弹外观的唯一权威链是武器契约的 `ProjectileRef`（`WeaponContract.Projectile`）。**不要**在技能行上另建一套外观真源。

**运行期槽位**：

- `VisualSlotIds.ProjectileBase = 4096`；子弹外观槽位 = `4096 + Objects 槽位号`。内容表槽位只有几十个，与角色定义槽位 / 武器契约槽位 / 占位 4095 不冲突。
- `FireProjectileSkill.ResolveProjectileVisualSlot`：`contract.Projectile → ContentIndex.ObjectSlotOf`；解析不到才用 `ProjectilePlaceholder = 4095`（箭头回退）。
- `CharacterSession.RegisterProjectileStyles` 遍历 `ProjectileCount`，按 `projectile.DefId`（= `Projectiles.ObjectId`）解析同一个 Objects 槽位并注册；外观包没有模型时也注册箭头回退，避免子弹落到默认胶囊。

**资产归一化（`kind = "projectile"`）**：

- 按最长边缩放到目标尺寸；**几何中心平移到原点**（子弹实体位置 = 模型中心，不是底面贴地）；
- `proj_arrow` 额外绕 X 轴 +90°（源箭矢沿 Blender +Z 竖着，转后指向 Godot +Z）；其它投射物无明确前向，不转向；
- 人物 / 武器 / 怪物仍按原口径「底面贴地」，行为未变。

**探针**：`GreyboxArena --weapon-chain-probe`（真实开火 90 帧）实测
`weaponModels=5 projectileModels=11 damage=5 modelPath=res://assets/models/proj_bullet_small.glb ok=True`（exit 0）；
`--model-probe` 仍为 `actors=5 models=5 weaponViews=5 fallback=0 ok=True`。

**探针抓到的真 bug（记录以防复发）**：`ProjectileContract.ObjectDefId` 在当前绑定器里存的是 **Objects 槽位号**，而 `EffectContract.ObjectDefId` 存的是 FNV 哈希。最初照抄 effect 的 `ObjectSlotOfHash(...)` 写法，导致 0 个投射物外观注册成功、子弹模型为 0（不报错，只是回退箭头）。现统一从 `DefId` 解析；字段语义不一致与 `ContentSpawner` / `ContentRegistry` 中同类调用的审计登记为 T151。

**已知边界**：

- 每颗子弹仍可能触发一次 `PackedScene.Instantiate`（视图池按外观哈希复用：同类型子弹命中同一槽位时跳过重建）。高射速武器若出现卡顿，再做按外观路径的模型实例缓存。
- 投射物朝向目前只有 `proj_arrow` 在资产侧烘好；未做成 `VisualPacks` 表列。

## 55. 动画系统：预设 → 状态机 → 显示（2026-12-01 落地，T41 + T78）

> 口径：**系统是核心，某个具体动画只是校验单元**。三件事分开：
> ① 预设（Excel 一格文本）声明「哪个状态演哪段」；② 状态机把运行期组件压成六个规范状态；
> ③ 显示层把状态解析成引擎里真实存在的片段并播放。任何一层坏了，单测 / 校验器 / 探针能单独指认。

### 55.1 状态词汇表（纯逻辑，零 Godot）

`Game.Core.Animation.ActorAnimState`：`Idle / Walk / Run / Attack / Hurt / Dead`。
数据表用同名小写键 `idle/walk/run/attack/hurt/dead` 指代（`AnimationClipMap.DefaultNameOf`）。

`ActorAnimationStateMachine.Evaluate(isWalking, isRunning, isDead, isHurt, isAttacking)`：

| 优先级 | 状态 | 输入来源（表现层只读） |
|---|---|---|
| 1 | `Dead` | `DeathState.IsDead` |
| 2 | `Hurt` | `IncomingDamage.FlashRemaining > 0` |
| 3 | `Attack` | `WeaponState.Phase != AttackPhase.Idle`（时长天然由 T39 三段数据决定） |
| 4 | `Run` | `Velocity.Linear` 长度² > `AnimRunSpeedThreshold`² |
| 5 | `Walk` | `Velocity.Linear` 长度² > `AnimWalkSpeedThreshold`² |
| 6 | `Idle` | 以上都不满足 |

- 走/跑两个阈值都是表现参数（`GameViewOptions`，`.tres` 可覆盖）；状态机自己不存速度、不存计时器。
- 优先级理由同 T41：死亡必须被看见；受击打断攻击；攻击优先于跑动。

### 55.2 预设：`VisualPacks.AnimClips`（唯一配置入口）

一格文本，`state=clip` 逗号分隔，例如主角：

```text
idle=Idle,walk=Walk,run=Run,attack=Idle_Attack,hurt=HitReact,dead=Death
```

- **空 = 按状态同名匹配**（`idle`/`walk`/…），不报错：没配置不等于配置错误。
- **片段名可只写骨骼前缀后的尾巴**：glTF 导出的名字常是 `CharacterArmature|…|Idle`，
  且会被导出器截断到 63 字符（`Idle_Attack` 在 glb 里实际叫 `Idle_Atta`）。
  运行期按「全等 或 以 `|clip` 结尾 或 按 `|` 分段全等」匹配，数据里不写那串前缀。
  第三档（T107）兼容海盗包那种「片段名在中间、尾部被截断」的导出：
  `CharacterArmature|CharacterArmature|CharacterArmature|Death|CharacterArmature|Dea`
  里能解析出 `Death` / `HitReact` / `Punch`。
- **构建期校验**（`validate_content_xlsx.py`）：状态键合法且不重复；片段名必须真实存在于该 glb，
  报错时列出该模型去前缀后的可用片段名。这是唯一能在构建期抓到「片段拼错 → 运行期静默不播」的地方。
- **数据通路**：`combat.xlsx` / `characters.xlsx` 的 `VisualPacks` → 生成物 JSON →
  `VisualPackSpec.AnimClips` / `CharacterVisualPack.AnimClips` → `ActorViewStyle.Clips`（`AnimationClipMap`）
  → `ActorAnimationDirector`。

### 55.3 显示：`ActorAnimationDirector`

- 每帧只对带 `Health` 的活角色求值（子弹/特效也带 `View+Velocity`，不过滤会被误判成 `Run`）；
- 按实体缓存「视图根节点 → 播放器 → 每个状态解析出的片段」；换外观导致节点重建时自动重新解析；
- **片段映射按 `ViewAppearance.VisualSlotIndex` 取**，不是 `View.Slot`（视图池租用号）：
  两者不是同一个号，混用会让 `TryGetStyle` 永远 miss、映射恒为空（T79 实测：`players=1 clips=18 mapped=0`）。
- **循环策略**：`Idle/Walk/Run` 循环，`Attack/Hurt/Dead` 一次性；播放时写 `Animation.LoopMode`；
- **过渡（交叉淡入）**：状态切换调用 `AnimationPlayer.Play(clip, customBlend)`，时长 = `GameViewOptions.AnimBlendSeconds`（默认 0.12s，0 = 硬切，`.tres` 可覆盖）；首次播放没有可混合的源，不计入切换次数。
  连续移动混合（Idle↔Walk↔Run 按速度连续插值）需要 `AnimationTree`/`BlendSpace1D`，不在本轮范围，登记为 **T86**。
- **静默降级**：没有播放器 / 映射缺失 / 模型没有该片段 → 什么都不做，不刷日志；
- 诊断量：`CountOf` / `StateOf` / `CurrentClipOf` / `ResolvedStateCount` / `ResolvedEntityCount` / `ClipPlayCount` / `LastBlendSeconds` / `BlendTransitionCount`。
  它们让「状态真的在变」「映射真的解析到」「片段真的被播了」「切换真的带混合」四件事分别可被探针断言。

### 55.4 新增一个带动画的预设要改哪几处（≤2）

1. 把模型放进 `素材/`，跑 `tools/art/normalize_models.py` 生成 `assets/models/<key>.glb`（模型已存在则跳过）；
2. 在 `VisualPacks` 该行填 `ModelPath` 与该模型的 `AnimClips` 一格（空 = 按状态同名匹配）。

C# 0 行改动。怪物/武器当前资产没有骨骼动画，所以它们的 `AnimClips` 留空、保持静态模型；
以后换带动画资产时只填这一格即可接入同一套系统。

### 55.5 验证

- 单测：六状态优先级 / 走跑分档 / 映射解析（全等、后缀、缺失、非法项）/ 循环策略 / 外观包与 catalog 读取；
- 构建期：`validate_content_xlsx.py` 的片段存在性检查（A/B：把 `Idle_Attack` 写成 `Idle_Atta` → exit 1）；
- `--anim-probe`（T79）：分两个阶段——前 0.75s 强制前进（必须播到 `Run` 映射片段），
  之后切强制开火（必须播到 `Attack` 映射片段）；判据
  `hasPlayer && clips>0 && mapped>=5 && played && statesOk && runClipSeen && attackClipSeen`。
  实测 `[AnimProbe] players=1 clips=18 mapped=6 played=27 runClip=True attackClip=True
  clip=CharacterArmature|…|Idle_Atta idle=2 walk=2 run=2 attack=1 hurt=1 dead=0 player=Attack ok=True`。
  **A/B 反证**：把运行时 `AnimClips` 清空 → `mapped=0 played=0 runClip=False attackClip=False ok=False`，
  而状态计数仍有值——正好证明探针把「状态在变」与「片段被播」分开断言。
- 过渡：探针还断言 `blend>0 && blends>0`（带交叉淡入的状态切换次数）。
  实测 `blend=0.12 blends=24`；**A/B**：把 `AnimBlendSeconds` 默认值改为 0 → `blend=0.00 blends=0 ok=False`。

### 55.6 已知边界（如实登记）

- 主角与四类怪物（哥布林 / 食人魔 / 两种史莱姆）都带骨骼动画（T107）；武器与投射物仍为静态模型。
- 怪物动画片段来自海盗包的 `Skeleton` / `Pirate Captain` / `Sharky` / `Mako`。这些 glb 的动画名是
  「片段名在中间、尾部再重复一次且被截断」的形状（`…|Death|CharacterArmature|Dea`），
  靠 §55.2 的第三档「按 `|` 分段全等」接上；数据里仍只写 `Death` / `HitReact` / `Punch` / `Sword`。
- 海盗包人物模型自带一把烘焙武器网格（`Weapon_*`）；归一化时对 `actor` 删除，
  避免与运行期单独挂到手上的武器模型重叠，也避免身高口径量到武器上。
- 过渡只做「切换时交叉淡入」；连续移动混合（按速度在 Idle/Walk/Run 间插值）需要动画图，登记为 T86。
- 状态机按实体键控，实体回收后每帧清理；它不是 ECS 系统，**不写任何组件**（J4 单向）。
- 攻击状态读武器阶段，不区分挥击/蓄力；更细的演出需要数据提供动作分类。

## 56. 伤害飘字：伤害 → 样式 → 弹性动画 → 探针（2026-12-01 落地，T81/T82）

> 用户口径：数字要醒目带黑描边；大小随伤害（50%~1000%）；颜色随伤害属性（没有就留桩）；
> 暴击红色、放大 1.5 倍、前面带暴击图标；「飘」要从小弹大、从下到上、再从大变没了，
> 弹性要足；自身带轻微随机旋转，路线带轻微随机偏移。

### 56.1 一句话

一条 `DamageApplied` → 目标头顶生成一个 `Label3D`：黑描边、按伤害缩放、按 `DamageType` 上色、
暴击红色加大并带星芒；阻尼弹簧弹入 → 上飘 → 收缩淡出，滚转与水平位置每次随机。

### 56.2 分层（样式规则在 core，节点与动画在 host）

| 层 | 东西 | 纪律 |
|---|---|---|
| `Game.Core.Feedback.DamageNumberStyles` | 纯函数：`(amount, isCrit, isLucky, type, tuning)` → `(Scale, ColorRgba, ShowCritIcon, IsLucky)` | **零 Godot**；颜色用 `0xRRGGBBAA` 打包，可在无引擎测试进程里断言 |
| `GameViewOptions`「伤害飘字」组 | 参考伤害、字号上下限、暴击倍率/颜色、幸运倍率/颜色、各类型颜色、描边、时长、上飘、随机量、图标尺寸 | 全部 `.tres` / Inspector 可覆盖；代码里只有 `…Default` 常量 |
| `Game.Host.Presentation.DamageNumberLayer` | 订阅 `DamageApplied`、取锚点、建节点、推进动画、统计 | 只读事件与世界快照，**不写玩法状态**（J4 单向） |
| `Game.Host.ScreenFlashLayer` | 订阅方（`CharacterSession`）在玩家幸运一击时 `TriggerLuckyFlash`；整屏 `ColorRect` 线性淡出 | 屏幕空间表现，层号 11（盖住 HUD、不盖调试面板）；不参与任何结算 |
| `--damage-number-probe` | 真实开火 + 4 条确定性预览，3s 读回统计 | 判据全是数值，不靠截图 |

### 56.3 样式映射（唯一规则入口）

| 输入 | 规则 |
|---|---|
| 字号 | `clamp(sqrt(amount / ReferenceDamage), MinScale, MaxScale)`（**开平方压缩**：4 倍伤害只放大 2 倍，线性会让 6 倍伤害变成 6 倍字号、屏幕装不下）；默认参考伤害 20、50%~1000% |
| 颜色（非暴击） | `TypeColorsByDamageType[(int)type]`；数组为空 / 下标越界 / `None` 未配 → `FallbackColor`（**留桩**） |
| 暴击 | 字号 = 档位 × `CritScaleMultiplier`（默认 1.5，**不再二次夹**）；颜色 = 暴击红；`ShowCritIcon = true` |
| 幸运 | 字号 = 档位 × `LuckyScaleMultiplier`（默认 1.35，**不再二次夹**）；与暴击**可同时发生、两层叠乘**；颜色 = 幸运金（**优先于暴击红与类型色**）；`IsLucky = true`，**不新增图标**；倍率配成 NaN / 0 / 负数时只是不加成 |
| 数值显示 | 四舍五入取整，最小 1（`Label3D.Text`） |

`MinScale > MaxScale` 这类配反的数据会先归一化区间再夹，不抛异常；参考伤害 ≤ 0 时退回最小字号。

### 56.4 视图结构与动画时间轴

**对象池**：`Initialize` 时按 `DamageNumberPoolSize`（默认 32）一次性建好整池，每条结构固定：

```text
Node3D 根        位置 = 锚点 + 随机初偏移 + 上飘 + 漂移；每帧 Basis = 相机 Basis × 滚转（朝向相机）
└─ Label3D       黑描边；Scale 做弹入/收缩动画
   └─ Sprite3D   暴击时显隐的程序化 12 齿爆裂星芒（白热核心 → 橙 → 深红 + 深色描边；默认白色 Modulate），放在数字左侧
```

- 空闲放 `Stack<Floater> _free`，播放中放 `List<Floater> _active`（按生成时间排序）。
  `Spawn` 只从空闲池弹出并重启，**绝不 new 节点、绝不 QueueFree**；播放结束 `Root.Visible=false` 放回池。
- **池空时回收最旧的一条**（`_active[0]`）并重启，`RecycledOldestCount++`。只有 `Dispose()` 才释放整池节点。
- 探针可读统计：`PoolSize / AllocatedCount / ReusedCount / PeakLiveCount / RecycledOldestCount`。
- **锚点** = 目标 `Transform3.Position` 的 Y + `Hurtbox.Height` + `DamageNumberHeadOffsetMeters`（句柄过期静默丢弃）。
- **动画**（按生命周期百分比，主字高基准 0.672m = `FontSize 96 × PixelSize 0.007`）：
  - `0~11%`：`easeOutQuad` 从 0.35 冲到 **1.45**（快速回弹）；`11%~25%`：`easeOutCubic` 回落 1.0；之后保持 1.0。
  - `70%~100%`：尺寸 `×Lerp(1.0, 0.35, easeInQuad)`、`alpha=1-u`；**70% 之前 alpha 恒 1**（先保证可读）。
  - Y 轴按 `easeOutCubic(t)` 上飘 `DamageNumberRiseMeters`（默认 1.6m）；水平沿随机方向按 `easeOutQuad(t)`
    漂移 `DamageNumberDriftMeters`（默认 0.45m），路径是弧线而不是直线。
- **随机**：滚转 `±10°` + 生命周期内 `sin(2πt)×2°` 轻微摆动；水平初偏移 `±0.18m`，每个飘字独立。
- **暴击图标随字高缩放**：图标高度 = 当前字高 × `DamageNumberCritIconHeightRatio`（默认 0.75），
  间距 = 字高 × `DamageNumberCritIconGapRatio`（默认 0.06），放在数字左侧。
- **重叠可读性（T100）**：连续命中同一目标时，每条新飘字按生成序号做**黄金角扇形错位**
  （半径 `DamageNumberStaggerMeters`，默认 0.45m，与随机偏移叠加），并分配唯一 `RenderPriority`
  （`100 + id % 24`，图标 +1，均 ≤ Godot 的 `RENDER_PRIORITY_MAX = 127`）——新数字完整压住旧数字，
  黑色描边不再互相穿插叠成一块。重叠仍然存在（这是要的效果），但每一条都能分辨。
- **关键坑（已结构性规避）**：不要用 `Label3D.Billboard` + 节点 `Scale` 做动画。Billboard 在渲染期替换
  基向量，节点 Scale 会被**静默吃掉**——编译、日志、节点属性读回全都正常，只有画面不动。
  因此朝向由父节点 `Basis` 负责，缩放只写在子 `Label3D.Scale` 上。

### 56.5 参数在哪改

`GameViewOptions` →「伤害飘字」组（24 项）：`DamageNumberReferenceDamage`、`DamageNumberMinScale`、
`DamageNumberMaxScale`、`DamageNumberCritScale`、`DamageNumberCritColor`、`DamageNumberLuckyScale`、
`DamageNumberLuckyColor`、`DamageNumberFallbackColor`、
`DamageTypeColors[]`、`DamageNumberFontSize`、`DamageNumberPixelSize`、`DamageNumberOutlineSize`、
`DamageNumberOutlineColor`、`DamageNumberLifetime`、`DamageNumberRiseMeters`、
`DamageNumberRandomRollDegrees`、`DamageNumberRandomOffsetMeters`、`DamageNumberStaggerMeters`、
`DamageNumberHeadOffsetMeters`、`DamageNumberPoolSize`、`DamageNumberDriftMeters`、
`DamageNumberCritIconHeightRatio`、`DamageNumberCritIconGapRatio`、`DamageNumberCritIconColor`。
幸运闪屏另在「幸运闪屏」组：`ScreenFlashColor`、`ScreenFlashMaxAlpha`、`ScreenFlashDurationSeconds`、`ScreenFlashCanvasLayer`。

### 56.6 扩展成本（规则 7）

| 要做的事 | 改几处 |
|---|---|
| 新增一种伤害类型的颜色 | `DamageType` 枚举 + `GameViewOptions.DamageTypeColors` 数组（≤2；数组缺项自动走留桩色） |
| 换成正式暴击图标资源 | `DamageNumberLayer.CritBurstTexture()` 一处（或加一个 `Texture2D` 导出项） |
| 改「弹」的形状 | `DamageNumberLayer` 顶部曲线常量（`PopInEnd/PopOvershoot/SettleEnd/FadeStart/FadeEndScale/…`） |
| 改字体/描边粗细 | `GameViewOptions` 对应项，C# 0 行 |
| 调整同屏上限 | `GameViewOptions.DamageNumberPoolSize`，C# 0 行（池满自动回收最旧） |

### 56.7 验证（可复现）

- 单测（`tests/Feedback/DamageNumberStyleTests.cs`，7 例）：字号档位与夹取、类型取色与留桩、
  暴击 ×1.5 + 图标、暴击不二次夹、空/越界颜色数组、参考伤害为 0、Min/Max 配反。
- headless `TrainingRoom.tscn --damage-number-probe`（真实开火 + 4 条预览），实测：

  ```text
  [DamageNumberProbe] spawned=18 fromDamage=10 crits=2 icons=2 outlined=18 maxScale=5.29
                      rollMax=9.10 offsetMax=0.584 riseMax=1.60 shrank=True
                      critStyle=True colors=4 live=0 pool=32 allocated=32 reused=18 peakLive=10
                      recycledOldest=0 labelHeight=3.55 alphaFade=True driftMax=0.450 ok=True
  ```

- **A/B 反证**：临时摘掉 `DamageApplied` 订阅 → `spawned=4 fromDamage=0 … ok=False`（exit 1）；
  恢复订阅后 `ok=True`（exit 0）。证明 `fromDamage>0` 这条判据真的挂在实际事件链上。
- 假人连续受击（T94）：`GreyboxArena.tscn --hit-flash-probe` 固定 1/60 步长跑 90 帧（1.5s）——
  修复前 `hits=3`（0.6s 无敌帧让每 5 发只吃 1 发），修复后 `hits=9` 且假人存活（血量 100000）。
- `dotnet build` 0 错 0 警、`dotnet test` **736/736**、架构守卫 `errors=0`（50 条既有 GS005 warning，新增文件零命中）。

### 56.8 已知边界（如实登记）

- 同一帧多段伤害**各生成一条**飘字（不合并、不堆叠计数），重叠靠随机偏移缓解。
- 暴击图标是**程序化 LoL 风格 12 齿爆裂星芒**（不是 Riot 原始资源）；换正式美术只改 `CritBurstTexture()` 一处。
- 数字取整显示（无小数、无千分位）；治疗/护盾等非伤害事件不走这条链路。
- 已被池化：默认 32 条，初始化时一次性建好节点并轮转复用；池满（同屏超过 32 条）时回收**最旧的一条**，
  而不是继续分配——极端密集命中下最旧的数字会提前消失，这是有意的上限而不是缺陷。
- `Label3D.NoDepthTest = true`：数字永远画在角色/地形之前，避免被模型挡住。

### 56.9 训练假人夹具：连续受击（2026-12-02，T94）

训练房/灰盒的假人复用 `test_hero_base` + `test_hero_growth`，再挂 `test_dummy_equipment`（Equipment 层）。

- **差量层陷阱**：`StatPackageRepository` 的折叠规则是「Base 绝对值 + 其余层差量相加」。在 Equipment 层写
  `HurtInvulnTime: 0f` 不会关掉基值 0.6s，而是加 0 —— 假人仍然有无敌帧。
  `HitDetectionSystem` 对无敌目标不是「命中但忽略」，而是**直接排除出候选集**：子弹不会被消耗、继续飞，
  表现为「吞子弹 / 直接穿过去」。同理，写 `HitFlashDuration: 0f` 也是空操作。
- **修法**：`RegisterDummyVariant` 先用 `StatPacks.Compose(Base + Growth)` 取基值，再写差量：
  无敌帧 `-基值`（真正归零）、血量 `DummyMaxHealth - 基值`（夹具值 100000）、击退抗性 `1 - 基值`（完全免疫）；
  闪白不写（保留基值）。
- **验据**：`--hit-flash-probe` 90 帧窗口 `hits=9`（修复前 3）、`drift=0.000`、假人存活；
  `--damage-number-probe` 的 `fromDamage=10` 同时证明真实命中数上来了。

### 56.10 幸运一击表现：闪屏 + 幸运飘字（2026-12-03，T224）

`DamageApplied.IsLucky`（T222）现在有两条表现消费方，**共用 `CharacterSession` 那一条 `DamageApplied` 订阅**（`OnPlayerDamageFeedback`），
不新开第二条订阅 —— 否则「只表现玩家出手」的过滤条件会有两份，改一处必然漏一处。

| 表现 | 规则 | 参数 |
|---|---|---|
| 幸运飘字 | 字号在档位/暴击之后叠乘幸运系数；颜色取幸运金；暴击图标保留；`DamageNumberLayer.LuckyCount` 计数 | `DamageNumberLuckyScale`（1.35）、`DamageNumberLuckyColor`（`#ffd60a`） |
| 全屏闪屏 | `ScreenFlashLayer`（`CanvasLayer`）铺满屏 `ColorRect`，从 `ScreenFlashMaxAlpha` **线性**衰减到 0，结束隐藏；同帧多次触发只保留一个峰值；`PeakAlpha` 记录历史最大值（闪屏结束后仍可读） | `ScreenFlashColor`（`#fff3b0`）、`ScreenFlashMaxAlpha`（0.35）、`ScreenFlashDurationSeconds`（0.16） |

- **只对玩家造成的伤害触发**：与震屏同一条过滤（`payload.Source == _player`），敌人打玩家不闪。
- **层号 11**：高于 HUD（10），低于调试面板；`MouseFilter = Ignore`，不拦截输入。
- **闪屏与 HUD 开关无关**：`BuildPresentation` 在 `enableHud` 早退之前创建，headless 探针也能验证。
- **探针**：`--damage-number-probe` 在第 0 帧发布一条真实幸运伤害事件（80 是测试参数），
  读回 `luckyStyle / luckyFloaters / luckyFlashes / flashPeak` 并纳入 `ok` 判据；
  峰值必须持久，否则「闪屏已经结束」会被误判成「没闪过」。

## 57. 命中体积调试可视化（2026-12-02，T101）

> 用户口径：「显示碰撞包围盒范围，醒目一点，方便调试」。

### 57.1 一句话

`HurtboxDebugView` 每帧只读 `Hurtbox + Transform3`：角色画**亮绿半透明胶囊**（脚底 → 头顶），
子弹画**橙红小球**；Unshaded + `NoDepthTest` + `RenderPriority = 127`，模型/墙体挡不住；`G` 键切换显隐。

### 57.2 几何口径（画的就是判定数据）

| 对象 | 画法 |
|---|---|
| 角色（`Height > 0`） | 中心 = `Position.Y + Height/2`，高度 = `Height`，水平半径 = `Radius`（脚底到头顶的身体体积） |
| 子弹/纯球体（`Height = 0`） | 中心 = `Position`，半径 = `max(Radius, 0.03)`（极小判定也看得见） |

- `HitDetectionSystem` 的水平判据是**球-球**（`Radius + 子弹 Radius`），竖直判据是
  `|dy| ≤ Height/2 + 子弹半径`（以 `Position` 为中心）。当前俯视角下子弹 Y≈0，所以视图把胶囊画在
  「脚底 → 头顶」更直观；真正的平面判定半径就是 `Radius`。
- 颜色：角色 `(0.1, 1, 0.35, 0.22)`，子弹 `(1, 0.45, 0.1, 0.5)`；均为 `Unshaded + Alpha + CullMode.Disabled`。

### 57.3 节点与边界

- 共享单位 `CylinderMesh` / `SphereMesh`，靠节点 `Scale` 表达每个盒的大小；`MeshInstance3D` 复用到
  不够时才新建，多余节点只隐藏不销毁，`Dispose()` 才 `QueueFree`。
- **只在 debug 场景接线**：`TrainingRoomScene` 创建并每帧 `Tick`，`GreyboxArenaScene` 继承即生效；
  玩法层零改动（只读世界快照，J4 单向）。
- 材质 `RenderPriority = 127`（Godot 的 `RENDER_PRIORITY_MAX`）；写 200 会在运行期报
  `p_priority > RENDER_PRIORITY_MAX`——已在实测中踩到并改正。
- 颜色/透明度/节点上限/探针帧数都是 `HurtboxDebugView` 内部常量（调试夹具），不占 `GameViewOptions`。

### 57.4 验证

- headless `TrainingRoom.tscn --hurtbox-debug-probe`：

  ```text
  [HurtboxDebugProbe] frames=1 tracked=2 capsules=2 spheres=0 ok=True
  ```

  `tracked=2` = 玩家 + 假人；`capsules=2` = 两个角色都画成了胶囊；子弹的小球在开火时出现。
- 游戏内按 `G` 切换显隐；`--hit-flash-probe` / `--damage-number-probe` 均无 `ERROR:` 行。


---

## 58. 预设编辑器：xlsx 真源 ↔ 浏览器五页签（2026-12-02，T111–T117）

**定位**：`tools/preset_editor/` 是策划/开发用的本地网页编辑器，不参与运行期；真源仍是
`data/excel/*.xlsx`（规则4），编辑器只做「读真表 → 改单元格 → 校验 → 重新生成」。

**数据面**：characters.xlsx 10 Sheet、combat.xlsx 8 Sheet 全部通过 4 行表头
（字段名 / 类型 / 中文名 / 备注）反射成 UI，不手写字段清单；行身份 = Excel 物理行号；
`_Meta`（两列 Key/Value）单独处理。

**界面（T112）**：原生 JS，无框架。顶栏五页签按 人物/场景/怪物/武器/子弹 排列；左侧列出当前页签的来源表（Sheet 名 + 行数），右侧网格显示**全部列**（中文名/类型/备注直接来自表头 2~4 行）；点击单元格就地编辑，脏值黄底并计入顶栏，改回原值自动消除；搜索按任意列过滤；Ctrl/Cmd+S 保存。保存成功后刷新模型，校验失败时把校验器中文错误原样展示、保留未保存值（磁盘已由后端逐字节还原）。场景页当前只读展示 `tile_catalog.json`，编辑能力在 T114/T116 接入。

**保存语义（原子）**：备份 → openpyxl 写单元格 → `validate_content_xlsx.py` → `gen_content_json.py`；
任一失败按字节还原（含 `data/generated/`）。校验失败时磁盘不会留下半坏的表。

**五页签**：人物 / 场景 / 怪物 / 武器 / 子弹。场景页在 T114 接入
`config/dungeon_generation.json`，T116 接入 `config/tile_catalog.json`；`decor_catalog.json`
是脚本生成物，只读。未归类 Sheet 仍可从「来源表切换」到达，`coverage()` 在自检里钉住 18 张表无死角。

**场景生成参数（T114）**：`config/dungeon_generation.json` 是地牢随机/固定参数的唯一真源。编辑器场景页把它摊成 "场景默认值 / 随机区间 / 固定参数 / 地图配置 / 物件配置" 五组表单，保存走 `sceneEdits[{path,value}]`，按原值类型转换并校验 `0<=min<=max`、尺寸>0、融合率 0~100、概率 0~1；任何失败逐字节还原。运行期由零 Godot 的 `DungeonGenerationRules.Parse` 读取，两个宿主（3D 场景 / 2D 面板）同源。

**类型化编辑（T113）**：单值外键列（`BasePackage`/`VisualPack`/`ObjectId`/`ProjectileRef` 等）由 `schema_rules.py` 的 `FOREIGN_KEYS` 声明目标列，UI 只列目标列现有 Id；`enum:` 列的下拉选项来自校验器 `ENUMS`（`ast` 解析，`StatId` 空域回退该列现有值）；`TintHex` 用取色器（写回大写 `#RRGGBB`，可清空）；`Objects.Tags/StatPacks` 是逗号分隔列表，保持文本 + 候选提示。保存失败时后端把校验器行解析成 `errors[{file,sheet,row,column,id,field,message}]`，页面可点击定位到对应行。

**显示层（T122）**：`config/preset_display.json` 是 id→中文的唯一映射（StatId、枚举族、层/槽位/技能类型）；`display.py` 在缺映射时按「Note → DisplayKey→l10n → DisplayName → 派生」回退，数值包/技能包按 owner 派生中文名并汇总全部数值。API 每张表带 `rowMeta`（首列值 → 中文 + details），每个 fk/enum 列带 `optionMeta`；UI 用自定义 combobox 显示「中文标签 + id」并在悬停选项时弹出数值卡，表格格子同样显示中文并可悬浮。

**启动与交付（T117，2026-12-11 更新为 Ubuntu）**：当前 Ubuntu 24.04 开发机上运行 `./tools/preset_editor/start.sh`（默认 `0.0.0.0:8765`），本机浏览器打开 `http://localhost:8765`（依赖 `openpyxl`，系统 `python3` 尚未安装，迁移待补）。保存后在本机校验并生成 `data/generated/`，游戏与编辑器同处一个检出即可读到新数据；跨机共享直接 `git push origin main`。历史流程中的 `./tools/publish_and_build.sh`（WSL 校验生成 → 推送 → Windows 拉取 → Windows 编译）需要 Windows 构建机，当前环境**不适用**。

**场景外观（T116）**：`config/tile_catalog.json` 在场景页以递归表单编辑——顶层尺度、`rules` 每条地块样式的字段、每条规则下每个 model 的 `path/weight/scale/color/height/sunken`、`propRules` 同理，共 10 组/117 字段。颜色只接受 `#RRGGBB` 或 `#RRGGBBAA`（保存时大写），`schemaVersion` 与 `_` 开头的说明字段只读。注意正式 3D 场景的 tile **颜色**由 `RoomStyleTilePalette` 按房型注入（本表 color 只在无调色板时兜底），而 `height/sunken/weight` 与 `propRules` 的视觉仍由本表决定。

**运行期生效**：characters 与 combat 两侧都经 `data/generated/*.json` 进入运行期（T115 删除了 combat 的
C# 静态镜像），因此在编辑器里改人物/怪物/武器/子弹并保存后，重新生成物即生效；场景参数见 T114。

**验证**：`python3 tools/preset_editor/server.py --selftest` 输出
`sheets=18 categories=5 coverage=ok / valid_edit=ok / invalid_restored=ok`，退出码 0。

**保存后热更（T178）**：`WorkbookModel.save_atomic` 在「校验 exit 0 + `gen_content_json.py` exit 0」之后
**原子写** `data/generated/.reload-stamp`（内容为 `time.time_ns()`；先写 `.reload-stamp.tmp` 再 `os.replace`；
校验失败 / 生成失败 / 还原路径一律不写）。运行期 `ContentReloadWatcher`（`scripts/host/`，仅
`OS.IsDebugBuild()` 启用）每 0.5s 读一次戳，值变化即 `GetTree().ReloadCurrentScene()` ——
内容仍只在场景 `_Ready` 构建一次（`CharacterContentSet` 明确禁止二次构建），**重载场景是唯一安全的重建边界**。
刻意不轮询 JSON 的 mtime：生成器逐文件非原子写，mtime 在文件写完前就变了，会读到半文件。
**前提**：编辑器与游戏必须跑在**同一个检出**（共享同一份 `data/generated/`）；跨机/跨检出组合（例如
历史 WSL 编辑器 + Windows 游戏）需要另行同步生成物。纯逻辑判定 `ContentReloadStamp.ShouldReload`
放在 `scripts/core/Content/`，由 5 条单测钉住真值表（首帧/空值/相同值不重载，不同值重载）。

---

## 59. 瞄准射线与三维弹道：光标是「世界落点」而不是「方向」（2026-12-02，T118–T120）

### 59.1 一句话
鼠标不再只提供「往哪边打」：相机射线先与敌人的**竖直受击胶囊**求交，命中点就是瞄准世界点（带高度）；没命中敌人才退回地面平面。玩家的 `AimTarget.Point` 因此可以落在空中，子弹从枪口指向该点——**指哪打哪，包括空中**。

### 59.2 数据流（一帧）
```text
鼠标屏幕点
  → Camera3D.ProjectRayOrigin/Normal（正交俯视；宿主持有唯一引擎边界）
  → CharacterSession.ProbeAimTarget：Query<IncomingDamage,Hurtbox,Team,Transform3>
        取敌对、非无敌、射线最近命中的胶囊 → AimRaycast.TryGetAimPoint → 胶囊轴中点（躯干中心）
  → CursorAimInputSource：命中敌人则 WorldPoint = 命中点；否则与 y=AimPlaneHeight 求交
  → CharacterSession 写 AimTarget { Point, PointIsTarget = true }
        （没命中敌人时 Point.Y 抬到射手躯干高度 → 地面弹道保持水平）
  → AimAtCursorSystem：Point 按三维距离夹取（保留高度）；Direction 只取水平分量供角色偏航
  → FireProjectileSkill：PointIsTarget ? normalize(Point − 枪口) : Direction
  → ProjectileMotionSystem / HitDetectionSystem：原本就是三维积分 + 扫掠球 × 胶囊
```

### 59.3 三个契约
- **`AimTarget.PointIsTarget`**（默认 false）：true = `Point` 是真实世界瞄准点，弹道取「枪口 → Point」；false = 只有 `Direction` 有意义（AI 写的是「脚下 + 单位方向」的 1 米点，直接当弹道点会向下偏几十度）。AI / 旧调用方行为不变。
- **瞄准点取胶囊轴中点**：射线只负责「选中哪个目标」；命中后 `AimRaycast` 返回胶囊轴中点（躯干中心），不返回射线擦过的顶部/边缘。否则俯视射线通常擦到头顶，地面目标会被瞄高，长射程下弹道抬头；取中心后地面目标天然平飞、空中目标仍然向上。
- **地面点抬到躯干高度**：射线没有命中敌人时，与地面的交点在 `AimPlaneHeight`（0.6m），枪口在躯干（约 1m）。若直接用它，地面弹道会向下扎；宿主把 `Point.Y` 抬到射手 `Hurtbox.Height/2`，方向即水平，成群地面怪仍按武器 `Pierce` 穿透。

### 59.4 取舍：不需要在「穿地面」与「打空中」之间二选一
- 光标指地面 → 射线不命中敌人（或命中地面敌人）→ 弹道水平 → 穿透由武器数据 `Pierce` 决定；
- 光标指空中敌人 → 射线命中它的胶囊 → 弹道从枪口指向躯干中心，向上；
- 两者是**每一发按落点决定**的，不是角色/武器上的二选一开关。空中敌人挡在地面人群屏幕上方时，把光标移开它即可回到水平弹道。

### 59.5 训练房高空假人与运行时探针
- `TrainingRoom.tscn --sky-dummy`：在 `(5, 3, 玩家前方 4m)` 生成第二个假人（同一变体、同一 `ActorSpawnRequest`，仅脚底抬高）。`--aim-ray-probe` 会自动带上它。
- `TrainingRoom.tscn --aim-ray-probe`：用真实相机把空中假人躯干中心投影成屏幕点 → 相机射线 → `AimRaycast` 必须命中；把命中点强制给玩家开火，要求空中假人掉血且子弹最高点 > 3m；再用地面假人重复一次，要求掉血且子弹最高点 ≤ 2m。
- 实测（2026-12-02）：
  `[AimRayProbe] sky hpDrop=42.46 bulletMaxY=16.46 ok=True`
  `[AimRayProbe] ground hpDrop=50.95 bulletMaxY=0.90 ok=True`
- 单元证据：`AimRaycastTests`（水平命中 / 越顶不中 / 空中胶囊命中且保留高度 / 零方向不 NaN）+ `AimFlightDirectionTests`（瞄准点高于枪口 → V.Y>0；与枪口等高 → 平飞；PointIsTarget=false 无视 Point；AimAtCursor 夹取保留高度）。

### 59.6 扩展成本（规则 7）
- 新瞄准设备（手柄/触屏）：只换 `CursorAimInputSource` 这一层；`AimTarget` / 技能 / 命中链路 0 改动。
- 新目标形状：在 `AimRaycast` 换一个几何函数（与 `HitGeometry` 共用胶囊口径）。
- 新武器/穿透层数：只改 `combat.xlsx` 的 `Pierce` / `Range` / `HitRadius`，代码 0 行。

### 59.7 已知边界（如实登记）
- **没有墙体遮挡**：瞄准射线只做「胶囊求交」，不做地形/墙体遮挡；子弹本身也还没有墙体碰撞。隔着墙指敌人仍会瞄到它。
- **没有屏幕空间磁性吸附**：命中判据就是受击胶囊本身（半径来自数据），光标必须真的落在敌人身上；命中后瞄准点固定取躯干中心，不做逐帧跟随/候选评分。需要时再加一层候选评分，不改本链路。
- **近战不受影响**：`FireProjectileSkill` 在 `Delivery=Melee` 时提前返回，仍走 `AimTarget.Direction` 的水平朝向。
- **headless 鼠标不可用**：`--aim-ray-probe` 用 `Camera3D.UnprojectPosition` 合成屏幕点，验证的是相机射线 + 胶囊求交，不覆盖「真实鼠标坐标」这一层；后者由人验覆盖。
- **探针统计口径**：按发射方向的 Y 分量区分空中弹/地面弹（`LaunchDirection.Y > 0.25` 计入空中阶段，否则计入地面阶段），不依赖「切换阶段时哪些子弹还在飞」的时序；否则空中穿透弹继续飞到 16m+ 会污染地面 `bulletMaxY`。

### 59.8 顺手修掉的真实缺陷（运行时探针发现）
`FireProjectileSkill` 创建的子弹把 `ContentSlot` 放进组件清单却**从未写值**，默认全 0 被 `ProjectileMotionSystem.TryContractOf` 当成合法槽位 0（`arrow_202`），于是每发技能子弹寿终都额外派生一枚 `bullet_201` 追踪箭。探针的地面 `bulletMaxY` 因此被抬到 3m，看起来像「地面弹道抬头」，实际是派生弹污染。

修复：技能子弹显式写 `ObjectSlot = ContentSlot.NoSlot`、`ContractSlot = ContentSlot.NoSlot`、`ContractKind = Capability.None`（红线 15：默认值不能兼作合法取值）。`SkillBullet_ExplicitlyHasNoContentContract` 钉住三项哨兵值；`--aim-ray-probe` 的 `ground bulletMaxY` 从 3.01 回到 0.90。

---

## 60. 敌人受击无敌帧归零：快速武器不再「吞子弹」（2026-12-02，T137）

### 60.1 现象与根因
`pistol_101` 的 `FireInterval = 0.12s`；`ogre_brute` 的 Base 包 `HurtInvulnTime = 0.3s`。`HitDetectionSystem` 把无敌目标**整颗排除出候选集**，于是每 0.3s 只有 1 发能结算，其余子弹直接穿过 Boss——用户看到的「受击两次，还有一发穿过去」。

这不是瞄准/几何问题，而是目标无敌帧与射速的比值问题；T94/T95 在训练假人上已经遇到同一形状（「10 发/秒只受一次伤害，其他子弹穿过去」），当时只把假人的无敌帧归零。

### 60.2 决策（用户 2026-12-02 选择）
- **敌人（Monster / Elite / Boss / 所有非玩家角色）`HurtInvulnTime = 0`**：快速武器每一发都结算。
- **玩家保留 0.6s**：这是玩家的防御窗口；敌方子弹命中玩家时仍按无敌帧处理。
- **同一颗子弹重复命中同一目标**仍由命中检测的 `CanStillHit`（子弹身份 + `LastHitTarget`）拦住，不依赖目标无敌帧。

### 60.3 数据落点
- `characters.xlsx/StatPacks`：`goblin_base` / `goblin_archer_base` / `ogre_base` / `slime_base` / `slime_bomb_base` → 0。
- `combat.xlsx/StatPacks`：`goblin_shaman_base` / `slime_401_base` / `slime_402_base` / `slime_403_base` → 0。
- `CharacterContentSet.BuildBuiltinV1` 镜像同步；`gen_characters_xlsx.py` / `gen_combat_xlsx.py` / `fill_core_roster.py` 同步，避免下次重新生成回退到旧值。
- 校验：`validate_content_xlsx.py` 9806 项 exit 0；`gen_content_json.py --check`「2 个生成物与 xlsx 同步」。

### 60.4 行为契约（测试钉住）
- 敌人：同帧 3 发各结算一次（`EnemyWithoutIFrames_SameFrameMultipleHits_EachSettle`）。
- 玩家：同帧 3 发只结算一次（`PlayerSameFrameMultipleHits_DeductHealthExactlyOnce`）。
- 玩家：窗口内挡住、窗口结束后继续掉血（`PlayerInvulnerabilityWindow_LastsExactlyTheDataDuration_AndBlocksDamage`）。
- 连射：pistol 10 发打 Boss 至少 9 发结算（`RapidPistol_EveryShotSettles_OnBoss`）；旧 0.3s 无敌帧下约 4 发。
- 玩家与怪物仍走同一套 `IncomingDamageSystem → HitDetectionSystem → DamageResolutionSystem`；差异只在数值包。

### 60.5 扩展点 / 边界
- 未来某个 Boss 需要「阶段性无敌」：给它那一行 `HurtInvulnTime` 配正值即可（数据），但必须配可见反馈，否则又会像「吞子弹」。
- 玩家的 0.6s 无敌帧会让敌方子弹在窗口内穿过玩家——这是防御机制，不是本次改动对象。
- `HitDetectionSystem` 的「无敌目标不进候选集」语义没变；它现在只对玩家和显式配置了无敌帧的少数目标生效。
- 敌人无敌帧归零会让快速武器对怪 DPS 明显上升；这是用户选择的取舍，后续平衡用怪物的 Hp / 抗性调，不回退成「吞子弹」。

---

## 61. 群潮流程：三条时间曲线 → 离屏环带生成 → 数值成长 → 2D 模拟（2026-12-02，T123–T127）

### 61.1 一句话
一局游戏就是一条时间轴：`config/horde.json` 的三条曲线分别控制**每秒生成数**、**同屏存活上限**、**怪物数值倍率**；怪只在玩家所在房间、屏外环带生成，未进屏时只有 ECS 数据、不租 3D 视图；2D 模拟场景用绿点（玩家）/红点（怪物）验证「曲线 → 数量 → 强度」这条链。

### 61.2 数据真源：`config/horde.json`
| 块 | 字段 | 语义 |
|---|---|---|
| `run` | `durationSeconds` / `seed` | 整局时长；随机种子（同种子同序列） |
| `curves` | `spawnRatePerSecond` / `maxAlive` / `powerMul` | 三条 `[[t秒, 值], …]` 关键帧；帧间线性插值、两端夹紧 |
| `spawn` | `offScreenRadiusMeters` / `revealRadiusMeters` / `maxSpawnAttempts` / `powerVariance` | 生成环带、进屏半径、单次最多尝试格数、强度随机浮动 |
| `monsters` | `characterId` / `weight` | 怪物池；指向 `characters.xlsx` 的角色行（T260 起为 `test_dummy`，weight 1） |

**为什么是 `config/*.json` 而不是 Excel**：曲线是「关键帧数组」，不是表格行；与 `dungeon_generation.json` 同性质（关卡/节奏参数），走同一条严格解析 + `Validate()` 路径。怪物血量/伤害/移速仍在 Excel，JSON 只提供时间轴与倍率。

### 61.3 三条曲线（分别是哪三件事）
- `spawnRatePerSecond`：每秒生成数（数量曲线的“流入”）。
- `maxAlive`：同屏存活上限（数量曲线的“容量”）。实际存活 = `min(∫spawnRate, maxAlive)`；达到上限时预算清零，避免“上限一放开就一次性爆发”。
- `powerMul`：怪物 HP / 伤害倍率（难度曲线）。人物成长曲线本轮**不实现**；后续按难度曲线发奖励即可。

默认形状：0 分钟 0.4/s、12 只、1.0×；5 分钟 2.5/s、55 只、1.6×；10 分钟 5.0/s、100 只、2.4×；15 分钟 6.0/s、140 只、3.2×。前期稀疏、中期加压、后期数值继续上行。

### 61.4 系统与一帧顺序
| 阶段 | 系统 | 职责 |
|---|---|---|
| PreUpdate | `ActorIntentSystem` | 玩家/AI 意图 → `ActorIntent` / `AiTarget` |
| PreUpdate | `ActorAssemblySystem` | 消费 `ActorSpawnQueue` → 实体（玩家/怪物同路） |
| FixedUpdate | `HordeChaseSystem` | 群潮怪无条件把玩家设为 `AiTarget.Target`（现有 AI 只在 3.5~14m 视距内锁敌，出生点在 28m 外） |
| FixedUpdate | `HordeSpawnSystem` | 推进曲线 → 累加预算 → 在玩家房间屏外环带投递 `ActorSpawnRequest(isHorde:true, hordePower:…)` |
| FixedUpdate | `AiLocomotionSystem` → `MoveAimSystem` → `MovementSystem` | 目标 → 意图 → 速度 → 位置（与玩家同一条移动链） |
| 帧末 | `CommandBuffer.Flush` | 创建实体、挂 `HordeTag`、移除 `View` 等结构化变更 |

**接线纪律**：`CharacterSession` 在构造期注册系统并 `Build()`，所以自定义的 `HordeSpawnSystem` / `HordeChaseSystem` 必须在会话构造**之前** `pipeline.Add`，生成请求用 `ActorSpawnQueue` 注入（不要在 `Build()` 之后再 Add，会直接抛）。

### 61.5 生成规则
- 玩家所在房间：`DungeonMap.RoomAt(cellX, cellZ)`；只在该房间的**可走格**（`KindAt(...).IsWalkable()`）里选点。
- 屏外：落点与玩家距离 ≥ `offScreenRadiusMeters`；单次最多试 `maxSpawnAttempts` 格，找不到就放弃这一只（预算照扣，不积压）。
- 预算：`budget += spawnRate(t) * dt`，`n = min(floor(budget), maxAlive - alive)`；到上限时 `budget = 0`。
- 空怪物池：`monsters: []` 是**显式合法值**（本局不刷怪），`HordeSpawner.Advance` 直接返回且不积压预算；2D 场景照常显示地图与玩家，HUD 标注 `pool=EMPTY(不刷怪)`。场景启动顺序固定为**先建图/`SetMap`、再读群潮规则**——规则失败时地图仍在，错误写进 HUD，`_Process` 用 `_initialized` 守住不空转。T260 起当前配置接回 `test_dummy`，空池路径仍保留。
- 同种子同序列：`System.Random(rules.Seed)`，选怪、选格、强度浮动都来自它；单测逐项比对两只 spawner。
- 生成结果带 `HordeTag { Power }`（`Power` 已含 `±powerVariance` 浮动），供视图/HUD 用。

### 61.6 数值成长：`StatScale`
- 新组件 `StatScale { HpMul, DamageMul, SpeedMul }`，挂在 `Capability.Health` 上 —— **所有有血实体都有**，默认 `1/1/1`（装配器兜底，避免 0 倍率“站着不动、打 0 伤害”）。
- HP：装配期 `Health.Max/Current = 基础 HpMax × HpMul`。
- 伤害：`FireProjectileSkill` / `MeleeArcSystem` 解析完武器契约伤害后乘 `DamageMul`。
- 移速：`MoveAimSystem` 读到 `MoveSpeed` 后乘 `SpeedMul`（本轮群潮只放大 HP/伤害，移速保持 1）。
- 非群潮 `ActorSpawnRequest` 恒 `1/1/1`，现有玩家/训练假人行为不变。

### 61.7 离屏只算数据：`View` 门控
- 群潮出生时 `Remove<View>`，**保留 `ViewAppearance`**：视图桥只租有 `View` 的实体，所以离屏怪不占节点/模型。
- `HordeViewGateSystem`（FixedUpdate）在距离 ≤ `revealRadiusMeters` 时经命令缓冲补回 `View{Slot=0,Dirty=true}`，下一帧视图桥正常租节点。
- 契约：任何时刻都不存在「有 `View` 无 `ViewAppearance`」；两态分别是「外观已备好、未落地」与「已落地」。

### 61.8 2D 模拟与探针
- 场景 `scenes/debug/HordeSim2D.tscn` + `HordeSim2DScene`：按 `config/dungeon_generation.json` 生成地牢图（**不摆物件**），格宽 6m（与 3D 主场景一致）；最小 ECS 管线（无 `CharacterSession`、无视图桥）。
- 绘制：玩家绿点；怪物**在可见范围内 = 红点**（红色分量随 `HordeTag.Power` 增长），**范围外 = 橙点**；玩家周围画半透明可见范围圈。可见判据 `HordeVisibility.IsInRange(距离, revealRadiusMeters)` 与 3D `HordeViewGateSystem` 同口径（`<=` 算在范围内），真源只有 `config/horde.json`。`MapMarker` 存连续格坐标（float），移动是平滑的而不是整格跳。左上角 HUD 显示 `t / alive / spawned / spawnRate / power`。该视图即后续地图缩略图底座。
- 探针：`HordeSim2D.tscn --horde-probe` 固定 1/60 步长快进 600s，在 t=0/180/360/540/600 断言 `alive ≈ spawned ≈ min(∫rate, maxAlive) ±1`（生成请求本帧投递、下一帧装配的滞后）且 `markers == alive + 1`。**T260 起怪物池接回 `test_dummy`**，探针重新验证真实刷怪（此前空池版本断言的是 `monsters=0`）。实测（2026-12-08）：

```text
[HordeProbe] t=0.0   monsters=0  spawned=0  power=1.000 markers=1   ok=True
[HordeProbe] t=180.0 monsters=34 spawned=34 power=1.300 markers=35  ok=True
[HordeProbe] t=360.0 monsters=63 spawned=63 power=1.760 markers=64  ok=True
[HordeProbe] t=539.9 monsters=90 spawned=90 power=2.240 markers=91  ok=True
[HordeProbe] t=599.9 monsters=99 spawned=99 power=2.400 markers=100 ok=True
[HordeProbe] ok=True
```

- 玩家输入：`PlayerInputIntentSource` → `ActorIntent`（WASD 的屏幕方向）→ `ScreenMoveIntentSystem`（持有一个固定 `CameraFrame` 实体：`Right=+X`、`Forward=-Z`）→ `MoveIntent` → `MoveAimSystem` → `MovementSystem`，与 3D 主场景同一条移动链。探针 `--horde-input-probe` 用 `Input.ActionPress("actor_move_up")` 推进 30 步，断言 `moved/dirOk/walkable` 全 True。
- 碰撞：`MapTileSpawnSystem`（order 10）把 `DungeonMap` 摊成格子实体 → `TileCollisionSystem`（order 130，`MovementSystem` 之后）用 `MapCells.IsWalkable` 做轴回滚/沿墙滑动。探针 `--horde-collision-probe` 找一面 16 格内的墙、注入朝墙方向键 1200 步，断言每步落点均可走且 `BlockedCount > 0`（实测 `dir=right allWalkable=True blockedTotal=197`）。
- 难度曲线面板：非探针运行时右侧挂 `HordeCurvePanel`（宽 380，`scripts/host/debug/`）。**两条可编辑** = `spawnRatePerSecond`（生成速率）/ `powerMul`（难度倍率，接 HP/伤害/移速）；**一条只读推导** = 理论累计怪物总数 `∫₀ᵗ spawnRate dx`（`HordeCumulative`，不含 `maxAlive` 上限，用于估总体难度）。`maxAlive` 不在此面板编辑，仍由 `config/horde.json` 决定。关键帧可拖点改值、双击加点、右键删点（推导图不可编辑）；「应用并重开」先跑 `HordeCurveDraft.Validate()`（= `PiecewiseCurve.Validate`：首帧 0 / 严格递增 / 值非负 / ≥2 帧），再把**两条**曲线**按 key + 方括号配对**只替换 `config/horde.json` 的对应数组（其它字节与缩进不动），写回后 `ReloadCurrentScene()` 让运行期重新读配置。编辑形状抽成纯逻辑 `HordeCurveDraft`（`scripts/core/Horde/`，5 个单测），累计积分抽成纯逻辑 `HordeCumulative`（4 个单测）。
- 调试倍速：`--horde-speed=N`（1~60，默认 1）只放大 `_Process` 步长，便于人验在几十秒内看到后期红点；`--horde-probe` 不受影响（固定 1/60）。

### 61.9 扩展成本（规则 7）
- **调节奏/难度**：只改 `config/horde.json` 的关键帧（或直接在 2D 场景右侧曲线面板拖点 → 应用并重开），C# 0 行。
- **换怪物/权重**：改 `horde.json.monsters` + `characters.xlsx` 角色行，C# 0 行。
- **新增一个随难度成长的数值**：`StatScale` 加一个字段 + 一个读取方；不要在刷怪系统里写数值。
- **新增一种波次形态**：优先扩曲线/权重，而不是给 `HordeSpawnSystem` 加阵营/怪物特例分支。

### 61.10 已知边界（如实登记）
- 3D 主场景（`DungeonGameScene`）尚未接入 `HordeSpawnSystem` / `HordeChaseSystem` / `HordeViewGateSystem`；本轮交付的是可验证的 2D 模拟与系统本体，接入是下一步。
- 2D 模拟无战斗、无死亡，因此 `alive == spawned`；真实局内击杀后两者分离，`maxAlive` 会释放预算。
- 模拟里没有寻路：`HordeChaseSystem` + `AiLocomotionSystem` 是直线追击；但**碰撞已在 2D 数值阶段**——`MapTileSpawnSystem`（order 10）把地图摊成格子实体，`TileCollisionSystem`（order 130，`MovementSystem` 之后）按 `MapCells.IsWalkable` 做轴回滚/沿墙滑动。**不用 Godot 3D 物理**：3D 只是同一份 `Transform3` 的显示，碰撞真源必须与「什么格能走」同源。
- 人物成长曲线未做；奖励随 `powerMul` 发放是下一轮。

---

## 62. 统一词条系统（progression.xlsx: Affixes）

> T130 落地行为词条，T153 把它与被动属性词条**统一成一张表**。
> **T250（2026-12-06）删除了宿主词条槽与事件触发链**：`AffixLinks` 表、`WeaponContract/ProjectileContract.AffixSlot0..3/AffixCount`、
> `AffixTriggerSystem`、`ProjectileExpireBuffer`、`AffixTrigger`、`AffixOwnerKind` 与条件位集全部下线。
> 现在只剩两条路径：**ModifyStat 数值折叠** 与 **技能施放词条**（`characters.xlsx/Skills.Affixes` → `AffixSkill` → `AffixActionExecutor`）。

### 62.1 数据形状（统一表）

`progression.xlsx/Affixes`（一行 = 一条词条，**只能属于一类**）：

| 字段 | 类型 | 说明 |
|---|---|---|
| AffixId | string | 主键，小写下划线 |
| ActionKind | enum:AffixAction | `ModifyStat`（被动增量）/ `SpawnProjectile` / `Heal` / `Knockback` |
| StatId | enum:StatId | 仅 `ModifyStat` 必填；行为动作留空 |
| Value | float | `ModifyStat` 的增量；Heal/Knockback/SpawnProjectile 的参数 |
| Target | string | 仅 `SpawnProjectile` 必填 → `Projectiles.Id`；其余留空 |
| ConditionTags | string | **T250 起必须留空**：Tag 网格已在 T204 删除，绑定期非空直接抛中文异常 |
| AmplifiesDamage | bool | 仅 `ModifyStat`：增量是否参与 `DamageBonusMul` 放大 |
| Note | string | 备注（豁免死列检查） |

> `Trigger` / `ConditionTags` / `CooldownSeconds` / `MaxTriggers` / `Priority` 五列是已删除触发链的遗留列；
> **T253 已从 xlsx 删除并把 progression schema 升到 5**（生成器/校验器/契约同步）。

被动词条**不挂宿主**：由 `Options`（Type=`Relic` / `LevelUp` / `Equipment`）与 `Actors.Affixes` 通过逗号列表引用，
进入 `Final = Base + Σ词条增量` 的数值折叠。行为词条**只能挂在技能上**（`Skills.Affixes`），施放瞬间执行一次，
没有「命中 / 寿终」事件触发。

### 62.2 运行期两条路径（按 ActionKind 过滤）

```text
被动：progression.Affixes(ActionKind=ModifyStat) → ProgressionContentTable.Affixes → AffixFold
行为：progression.Affixes(ActionKind≠ModifyStat) → ContentBinder → ContentIndex
      → ContentSkillFactory.ResolveAffixes → AffixSkill.Cast → AffixActionExecutor
```

- **装配期分流**：`ContentBinder.BindAffix` 遇到 `ModifyStat` 只记录 id 并返回 null，不建 `AffixContract`；
  行为词条才进 `ContentIndex`。
- `ProgressionContentTable.ParseAffixes` 只把 `ModifyStat` 行进 `Affixes` 字典；行为词条跳过并记入
  `behaviorAffixIds`，`Options` / `Actors.Affixes` 引用它时抛中文异常。
- `AffixActionExecutor` 对 `ModifyStat` 显式抛异常（不去默认分支静默忽略），
  `SpawnProjectile` / `Heal` / `Knockback` 各有执行分支。
- **没有事件触发系统**：命中 / 寿终不再产生词条动作；`ProjectileMotionSystem` 到期只写死亡。

### 62.3 数值求值与边界

- `ModifyStat.Value` 是**增量**且必须是字面量；`DamageMul` 基底 1.0，`0.2` 即 +20%。
- **增伤放大（数据列驱动）**：`StatId.DamageBonusMul`（基底 1.0）只放大 **`AmplifiesDamage = TRUE` 的词条增量**。
  判定随词条走：`AffixContent.AmplifiesDamage` → `AffixEntry.AmplifiesDamage` → `AffixStatView.Get`
  按条目分开累加「未打标增量」与「打标增量」；旧的 StatId 白名单 `IsDamageBonusStat` 已删除。
  `affix_damage_amp(+0.3)` 把打标的 `DamageMul` +0.2 变成 +0.26（合计 1.26），未打标的 +0.2 仍是 +0.2；
  放大器自身不放大自己。没有放大词条时走原路径，不读 Base、结果逐字节不变。
- 行为 `Value` 是 `float`；`Target` 必须是已注册的 `Projectiles.Id`（绑定期闭合外键）。
- 枚举刻意只收已实现成员：新增 `AffixAction` 成员必须同时实现执行分支，否则绑定期直接抛异常（规则5 §3.4-D）。

### 62.4 当前数据与验收

- 当前 `progression.xlsx/Affixes` 4 行全部是 `ModifyStat`；`characters.xlsx/Skills.Affixes` 全部为空。
- `AffixFoldTests` / `AffixDamageIntegrationTests` 钉住数值折叠；`ContentBinderTests` 钉住绑定期分流。
- 当前 test **631/631**、build 0/0、validator 1171 项、守卫 errors=0。

### 62.5 已知边界

- 行为词条目前没有命中 / 寿终宿主。要恢复事件触发，**先定义唯一入口并回写本节**，不要恢复 `AffixLinks` 式的双轨。
- `Affixes.DisplayKey` 运行期尚无读取方（T254 处理）。

---

## 63. 装备界面与运行期持有状态（2026-12-02，T176/T177）

**一句话**：四系统（装备 / 遗物 / 局内升级 / 被动技能）的数据与折叠管线早已存在（§62 + `CONTENT_LAYERS.md`），
本轮补的是「**本局玩家持有什么**」的运行期状态与一个 Tab 面板；**不新增 Excel 表、不新增 ECS 组件**。

### 63.1 运行期持有状态（T176）

- `ProgressionRunState`（`scripts/host/`，零 `using Godot`，可裸测）：
  `EquippedEquipmentId` / `RelicIds` / `LevelUpIds` / `CanAttack`（装备是攻击唯一入口）/ `EquippedWeaponId`；
  `TryEquip` / `Unequip` / `AddRelic` / `ChooseLevelUp` / `CollectAffixIds(baseAffixIds)`。
  遗物与升级**幂等**（重复获得只保留一条），未知 id 返回 `false` 且状态不变。
- `CharacterSession.AttachRunState(state)`：接管时若 state 还没有装备，先继承
  `VariantAssembly.StartingEquipment`（`first_hero` → `equip_ak47`），**开局行为不变**；随后重算一次。
- **词条栈只有一份**：人物常驻（`VariantAffixIdsOf`，不含出生装备）+ 装备 + 遗物 + 升级
  → `CollectAffixIds` 按来源顺序去重 → `StatSnapshotTable.ReplaceAffixes`（**整体替换**，不再只增不减）。
  动作发生时重算一次，不在每帧求值。
- **武器**：`ContentWeaponStatsSource.ResolveWeapon` 先问运行期回调；空装备返回 `null`（空手）并**覆盖出生武器**。
  装备/卸下只写 `WeaponState.HasPendingSwap / PendingContractSlot`，由 `WeaponTriggerSystem` 下一帧落地
  （J1：计时字段的唯一写入方不变）；卸下写 `NoContractSlot = -1`。
- **边界**：出生即空手后再装备需要重载场景（实体上没有 `WeaponState` 可迁移）；多装备槽 / 背包 / 存档 / 掉落
  仍不做（`CONTENT_LAYERS.md` §9）。

### 63.2 装备界面（T177）

- `EquipmentPanel`（`scripts/host/ui/`，`CanvasLayer`，Layer 130）：**Tab 开关 / Esc 关闭**；
  全屏遮罩 `MouseFilter.Stop` 吃掉游戏点击，打开时不会误开火。
- 四个分区全部按 `ProgressionContentTable` 循环生成（规则7：新增一行自动出现，不改 UI 代码）：
  1. **装备**：`Id｜武器 WeaponId｜词条`，按钮「装备 / 卸下」；
  2. **遗物**：`Id｜词条`，按钮「获得 / 已拥有」；
  3. **升级选项**：`Id｜权重 Weight｜词条`，按钮「选择 / 已选择」；
  4. **被动技能**：当前 `DamageMul` 折叠值 + 每条词条 `StatId ±Value` 与「生效 / 未生效」。
- 挂载：`TrainingRoomScene` 与 `DungeonGameScene` 在 `new CharacterSession(...)` 之后调用
  `EquipmentPanel.Attach(this, session)`；面板在会话尚未接管时替它建 `ProgressionRunState`，
  因此**玩家出生前挂载也成立**（出生装备由 `AttachRunState` 继承）。
- **显示层限制（如实登记）**：`AffixContent` 运行期只保留 `Id / StatId / Value`，不含 `DisplayKey / Note`；
  所以在接入 l10n 之前，面板显示 id 而不是中文名。要显示中文名，先给 `ProgressionContentTable` 补字段并接线。

### 63.3 验证

- `ProgressionRunStateTests` 8 条：空手 → 装备 → 卸下、遗物/升级幂等、未知 id 不改状态、来源顺序去重。
- `ContentReloadStampTests` 5 条：首帧/空值/相同值不重载，不同值重载。
- build 0 error / 0 warning；test **695/695**；架构守卫 errors=0（新增 `EquipmentPanel.cs` GS005 零命中）。
- 人验：Tab 打开面板 → 装备/卸下 → 遗物获得 → 升级选择 → `DamageMul` 数值随词条变化。

# 任务看板（唯一任务真源）

> 由 `/drive-task <需求>` 维护。本文件只放**未完成**的任务（`doing` / `review` / `todo`）；
> `done` 的任务收在 [ARCHIVE.md](ARCHIVE.md)，要考古时 `rg 'T57' docs/tasks/`。
> 改动随任务所在 worktree 一起提交、合并回 `main`；**禁止**在 `main` 上直接改。

## 怎么读

1. 先看下面三张小表 —— 一屏就能看到还有什么活、谁在做、卡在哪。
2. 每个任务的验收标准 / 来源 / 备注在「任务详情」里同名小节，表格不放长文本。
3. 任务完成（人验通过）后，**整节**从本文件搬到 `ARCHIVE.md`，别在这里留 `done` 行。

## 状态图例

- `todo`：已拆解，未开工
- `doing`：已申领，正在对应 `session/<会话名>` 的 worktree 内执行
- `review`：已合入 main，等待人工检验点回填（无人工项的直接 `done`）
- `done`：全部验收通过，worktree 已 stop —— **只存在于 ARCHIVE.md**

## 规则

1. 一个任务一个 worktree，一行对应一个任务；申领时把「会话 / 所有者」填上。
2. 验收标准必须可执行、可判定；写不出的任务不许申领。
3. 状态变更当轮回写本表；失败项在「备注」写清阻塞原因，不许改写成「基本通过」。
4. 只追加/修改自己任务的行与小节，不整理别人的（减少合并冲突）。
5. 表格里只写短字段；验收标准 / 来源 / 备注一律写在「任务详情」小节里。

## 进行中（1）

| ID | 标题 | 依赖 | 会话 |
|---|---|---|---|
| T153 | 统一词条模型：progression.Affixes 一张表 + 两种动作 | T130,T144 | preset-unified-affix-t153 / Claude |

## 待人验（9）

| ID | 标题 | 依赖 | 会话 |
|---|---|---|---|
| T50 | 视图按样式合批 + 场景接线 | T49 | tile-preset-t50 / Claude |
| T58 | DungeonGame 正式场景接地块预设 + 相机俯角 90°→60°（看得到立方体） | T48–T51 | tile-game-preset-t57 / Claude |
| T59 | 3D 地块最基础光照：方向光 + 环境光 + 受光材质（看清立方体） | T58 | tile-light-t59 / Claude |
| T84 | 伤害飘字人验 + 发布 | T83 | board-t84-review / Claude |
| T90 | 灰盒改造文档 + 人验 + 发布 | T89 | greybox-dummy-t81 / Claude |
| T96 | 文档 + 发布：假人受击与暴击图标 | T94,T95 | dummy-dps-crit-t94 / Claude |
| T117 | 文档 + 启动脚本 + 发布 | T112–T116 | preset-editor-docs-t117 / Claude |
| T145 | 运行期：词条折叠 + DamageMul 接线 | T144 | preset-affix-fold-t145 / Claude |
| T128 | 文档 + 发布 + 人验：群潮流程 | T127 | horde-flow-t128 / Claude |

## 待开工（16）

| ID | 标题 | 依赖 | 会话 |
|---|---|---|---|
| T42 | 战斗框架 7/7：整链探针 + 架构文档收口 | T37–T41 | — |
| T52 | `flags:` 值源接进开火路径（消掉 3 个 0 伤害预设） | — | — |
| T53 | 死亡端闭环：死者不再开火/施法、尸体按数据回收 | combat-prereq（交付 CorpseDelay 数值） | — |
| T54 | 子弹两条生成路径组件统一 + `ContentSlot` 哨兵 | — | — |
| T55 | 命中缓冲跨固定步重放 + HUD 护甲公式分叉 | — | — |
| T56 | 无读取方数据列 / 死代码清理（或接线） | combat-prereq（先落地 ImpactEffect） | — |
| T86 | （可选）连续移动混合：AnimationTree BlendSpace1D | T85 | — |
| T133 | 词条动作扩展：弹射/爆炸/中毒/击飞 | T130 | — |
| T134 | 技能独立表 Skills + 技能页 | T129,T130 | — |
| T135 | 新增实体（模板克隆） | T132,T134 | — |
| T136 | 文档 + 发布 + 人验：实体视图与词条 | T129–T135 | — |
| T147 | 砍规则值：ValueRef → 普通 float | T145 | — |
| T148 | 砍能力位/熔炉：Objects → 类型化表 | T147 | — |
| T149 | 文档 + 发布 + 人验：分层内容模型 | T146,T148,T150 | — |
| T150 | 装备门控 + 初代勇者数据 | T145 | — |
| T151 | 收缩 `ObjectDefId` 语义不一致（weapon/projectile=槽位，effect=哈希） | T141 | — |

## 任务详情

### T50 · 视图按样式合批 + 场景接线
- **依赖**：T49 · **会话**：tile-preset-t50 / Claude
- **来源**：用户「尽可能合批渲染，避免渲染瓶颈」
- **验收**：headless `DungeonWorld.tscn` 自检输出 `viewCells=cells`、`buckets=样式种类数`；改预设颜色后重跑 headless，`colors=` 段由 `#8C8C99:3511` 变为新色同计数；`dotnet build` 0 错 0 警、架构守卫 0 error
- **备注**：每样式一个 MultiMesh；颜色/高度/下沉全部来自 `TileStyle` 组件；自动核验已过，**待人工检验场景颜色分布**

### T58 · DungeonGame 正式场景接地块预设 + 相机俯角 90°→60°（看得到立方体）
- **依赖**：T48–T51 · **会话**：tile-game-preset-t57 / Claude
- **来源**：用户 2026-12-01「我使用的是 DungeonGame 场景…还是平面，一点立方体都没有」
- **验收**：headless `DungeonGame.tscn` 自检 `catalogRules=7`、`styles>=6`、`viewCells=cells`、`pitch=60.0`；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；人验：F5 后墙是一圈有高度的深色立方体、地面三档灰、门黄色
- **备注**：根因：① DungeonGameScene 未装载 tile_catalog；② CharacterContentSet.DefaultCameraPitchDegrees=90（正俯视）。修后 headless `styles=8 catalogRules=7 pitch=60.0 viewCells=cells`；build 0/0、test 665/665、守卫 errors=0；待人工看画面

### T59 · 3D 地块最基础光照：方向光 + 环境光 + 受光材质（看清立方体）
- **依赖**：T58 · **会话**：tile-light-t59 / Claude
- **来源**：用户 2026-12-01「有点看不太出来，先加一个最基础的光照模型测试一下」
- **验收**：headless `DungeonGame.tscn`/`DungeonWorld.tscn` 正常出图（`viewCells=cells`、无脚本错误）；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error；人验：斜俯视下墙/方块能看到受光面与背光面，立体感明显
- **备注**：现状 `TileBatchView` 材质 `Unshaded`、场景无灯；改 PerPixel + DirectionalLight3D + 环境光，场景间共用一处。修后两场景 headless `viewCells=cells`、无脚本错误；build 0/0、test 665/665、守卫 errors=0；待人工看明暗

### T84 · 伤害飘字人验 + 发布
- **依赖**：T83 · **会话**：board-t84-review / Claude
- **来源**：用户原话；规则 7
- **验收**：① `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；② 人验：打怪出现带黑描边数字，伤害越大数字越大；暴击红字更大且带图标；数字从小弹大、上飘、收缩消失，带轻微随机角度与偏移
- **备注**：已合入 main 并发布；人验点见本轮回报。验收后由确认会话置 `done` 并回填 `[publish]` 行

### T90 · 灰盒改造文档 + 人验 + 发布
- **依赖**：T89 · **会话**：greybox-dummy-t81 / Claude
- **来源**：规则 3/7
- **验收**：① `ARCHITECTURE.md` 灰盒章节就地更新（只保留一人物一假人、自检与探针证据）；② 变更日志追加一行 + 文件头时间戳；③ 合并后 `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；④ 人验：灰盒里只有一个人物和一个假人，左键打假人只闪白/掉血、假人不位移
- **备注**：ARCHITECTURE §14.12.5 + v101 已就地更新；合并后跑 publish_and_build，人验对象是 main 上的提交

### T96 · 文档 + 发布：假人受击与暴击图标
- **依赖**：T94,T95 · **会话**：dummy-dps-crit-t94 / Claude
- **来源**：规则 3/7
- **验收**：① `ARCHITECTURE.md` §56 就地补图标与假人夹具说明、变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验
- **备注**：已合并 main `de7833f` 并发布：`[publish] ok commit=de7833f windows=de7833f build=ok`；待人验。

### T117 · 文档 + 启动脚本 + 发布
- **依赖**：T112–T116 · **会话**：preset-editor-docs-t117 / Claude
- **来源**：规则3/7
- **验收**：① `ARCHITECTURE.md` 就地新增编辑器章节 + 变更日志一行、刷新时间戳；`tools/preset_editor/README.md` 含 WSL/Windows 启动命令；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`，且脚本把最新 `data/generated/*.json` 同步到 Windows 检出（否则编辑器改表后游戏仍读旧生成物）；③ 人验：五个页签各改一项参数并保存，均提示校验通过且 Excel 对应单元格变化
- **备注**：自动项：`--selftest` 五项全绿；build 0/0、test 778/778、守卫 errors=0；bash -n 通过；发布证据待人验前填入

### T145 · 运行期：词条折叠 + DamageMul 接线
- **依赖**：T144 · **会话**：preset-affix-fold-t145 / Claude
- **来源**：用户「遗物/升级都是简单粗暴 BUFF」
- **验收**：① 新增 `AffixStack` / `AffixStatView`，`StatSnapshotTable.Bind` 支持叠加词条；② 出生时把人物 `Affixes` + 装备 `Affixes` 折进数值，`DamageMul` 1.0→1.2；③ 运行期 `GrantAffixes` 追加 `affix_belief_ii` 后 = 1.7；④ `FireProjectileSkill` / `MeleeArcSystem` 显式乘 `stats.Get(StatId.DamageMul)`（Base 默认 1.0）；⑤ 单测 + build/test/守卫绿
- **备注**：纯运行期，不动 characters.xlsx；装备门控与 first_hero 数据拆到 T150

### T42 · 战斗框架 7/7：整链探针 + 架构文档收口
- **依赖**：T37–T41
- **来源**：设计文档 §9/§10
- **验收**：① 新增 headless `--combat-probe`：AI 接近→攻击→命中→扣血→死亡→回收 全绿（撤掉任一环探针必红）；② `CombatPipelinePlan` 双向断言覆盖全部新系统；③ ARCHITECTURE 新增战斗框架章节 + 订正 §6.1「scripts/combat 是空目录」漂移 + 变更日志一行；build/test/守卫

### T52 · `flags:` 值源接进开火路径（消掉 3 个 0 伤害预设）
- **来源**：审计 §2.2-5 / §3.2-3 / §6-P0-4
- **验收**：`dotnet test` 新增用例：`chosen_hero` / `slime_403` / `test_hero_elemental` 三条预设行整链开火命中后目标掉血 > 0，且伤害等于 `flags:tag.split` 解析出的标签值（不是代码常量）；其余 preset 行伤害不变；`dotnet build` 0 错 0 警、架构守卫 0 error

### T53 · 死亡端闭环：死者不再开火/施法、尸体按数据回收
- **依赖**：combat-prereq（交付 CorpseDelay 数值）
- **来源**：审计 §3.2-2 / §3.2-6 / §6-P0-2
- **验收**：① 单测：实体置 `DeathState` 后 `ActorIntentSystem` 不再产出开火意图，`WeaponTriggerSystem` / `SkillCastSystem` 不再开火/施法；② 单测：`CorpseDelay>0` 的尸体到期被回收（实体不再存活）；③ headless `--combat-death-probe` 输出 `deadFire=False corpseReclaimed=True ok=True`，撤掉门控该探针为红；④ `Health.IsDead` 死字段删除或改为唯一死亡判据；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error

### T54 · 子弹两条生成路径组件统一 + `ContentSlot` 哨兵
- **来源**：审计 §2.2-2 / §3.2-6 / §6-P1-6,7
- **验收**：① 单测：契约路径（`Capability.Bullet`）生成的子弹带 `Hurtbox` 且能命中扣血；② 技能路径（`FireProjectileSkill`）与契约路径生成的子弹组件集合逐项相等（含 `ContentSlot`）；③ 技能子弹 `ContentSlot` 为实际槽位，未配置时写 `-1` 哨兵（不再落地 0/0）；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error

### T55 · 命中缓冲跨固定步重放 + HUD 护甲公式分叉
- **来源**：审计 §3.2-5 / §4.2-1 / §6-P1-5,7
- **验收**：① 单测：一个渲染帧执行 2 个固定步、目标无敌帧为 0 时，同一条命中只扣一次血；② HUD 减伤值等于 `ArmorFormula.Reduction`（负护甲按 0，与战斗层一致，不再内联第二份公式）；`dotnet build` 0 错 0 警、`dotnet test` 全绿、守卫 0 error

### T56 · 无读取方数据列 / 死代码清理（或接线）
- **依赖**：combat-prereq（先落地 ImpactEffect）
- **来源**：审计 §2.2-6 / §6-P2-10
- **验收**：① `combat.Weapons` 的 `EffectRef` / `InheritWeaponStats` / `ChainDepthLimit` / `ChainShrink` / `Recipe`，`Projectiles` 的 `HitPolicy` / `OnHitProjectile` / `OnHitActor` / `Recipe`，`combat.VisualPacks` 整表，`Weapons.SpreadDeg/Count` 双口径：每一项要么有运行期读取方 + 用例，要么从生成器 + xlsx + 解析层删除；② `EffectRef` 与 combat-prereq 新增的 `ImpactEffect` 合并成单一口径，不得并存；③ `validate_content_xlsx.py` exit 0、`dotnet test` 全绿、守卫 0 error

### T86 · （可选）连续移动混合：AnimationTree BlendSpace1D
- **依赖**：T85 · **会话**：—
- **来源**：用户「动画混合/过渡」的进一步解释
- **验收**：仅当需要 Idle↔Walk↔Run 按速度连续插值（而不是三段切换）时启动：用 `AnimationTree` + `AnimationNodeBlendSpace1D` 取代直接 `AnimationPlayer.Play`；本任务只登记，不申领
- **备注**：先做交叉淡入；连续混合需要动画图，成本高，按需再开

### T127 · 2D 群潮模拟：绿点玩家 + 红点怪 + 曲线 HUD + 探针
- **依赖**：T123–T126
- **来源**：用户 3「先用数据在2D地图上模拟…后续作为地图缩略图」
- **验收**：① `DungeonMap2DView` 新增动态标记叠层（玩家绿点；怪红点，大小/红度随 `HordeTag.Power`）；② 新 `HordeSim2D.tscn` + 场景类：生成地牢图、跑 World/管线/会话、每帧刷新标记与 HUD（t / alive / spawnRate / power）；③ 新 `HordeChaseSystem` 让离屏群潮怪无条件以玩家为目标（现有 AI 视野只有 3.5~14m，出生点在 28m 外）；④ headless `--horde-probe` 固定 dt 快进 600s，打印 t=0/180/360/540/600 的 alive/spawned/power，alive 与曲线一致（±1）、标记数=alive、`ok=True`；build/test/守卫绿（视觉人验在 T128）
- **备注**：build 0/0、test 810/810、守卫 errors=0；`--horde-probe` 5 检查点全 ok=True（t=180/360/540/600 alive=34/63/90/99，power=1.30/1.76/2.24/2.40）

### T128 · 文档 + 发布 + 人验：群潮流程
- **依赖**：T127
- **来源**：规则3/7
- **验收**：① `ARCHITECTURE.md` 就地新增群潮章节（三条曲线语义 / 离屏环带 / 视图门控 / 2D 缩略图底座）+ 变更日志一行 + 刷新时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：打开 HordeSim2D，绿点被红点群从屏幕外涌入包围，红点随时间变大变红，HUD 数值按曲线上升

### T133 · 词条动作扩展：弹射/爆炸/中毒/击飞
- **依赖**：T130
- **来源**：用户「弹射；爆炸；中毒；击飞」
- **验收**：① 弹射消费 `ProjectileMotion.BounceLeft`（命中后反射速度）；② 实现 `ProjectileHitPolicy.Splash` 半径伤害，移除工厂里的显式拒绝；③ 中毒 DOT 与击飞竖直冲量各一个新 unmanaged 组件 + tick 系统；④ 四项各有 headless A/B 与单测，每列有运行期读取方

### T134 · 技能独立表 Skills + 技能页
- **依赖**：T129,T130
- **来源**：用户「点开技能，新增几个技能，效果和伤害设置一下」
- **验收**：① 新增 `Skills` 表（SkillId 主键：DisplayKey/Kind/参数/效果词条），`SkillLoads` 改为引用 Skills.SkillId；② 运行期 `ContentSkillFactory` 从表读 kind，现有 4 种行为不变；③ 技能页可新增/编辑技能参数并挂词条；校验器外键闭合

### T135 · 新增实体（模板克隆）
- **依赖**：T132,T134
- **来源**：用户「新增几个武器/小怪/BOSS/子弹类型」
- **验收**：① 编辑器支持新增角色/怪物/武器/子弹/技能/词条：以现有行为模板克隆并 append 行（跨表自动补引用与数值包）；② 新增一个武器/子弹/怪物/技能/词条 → 校验通过 → 生成物含新行 → 探针可加载；③ 删除与拖拽排序不做

### T136 · 文档 + 发布 + 人验：实体视图与词条
- **依赖**：T129–T135
- **来源**：规则3/7
- **验收**：① `ARCHITECTURE.md` 就地新增「固定项 + 词条」章节，新增 `docs/architecture/AFFIX.md`，变更日志一行；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：点开勇者改数值保存生效；新增一颗子弹并挂「消失→史莱姆」词条，游戏内可观察

### T147 · 砍规则值：ValueRef → 普通 float
- **依赖**：T145
- **来源**：用户裁定「全砍」；CONTENT_LAYERS §7
- **验收**：① 全仓（scripts/ + tools/）对 `ValueRef/ValueSet/ValueSource/ValueResolver/ValueRefParser` 运行期命中 = 0；② `combat.xlsx` 的 Weapons/Projectiles 全部数值列只接受数字，校验器拒绝非数字；③ 生成物与绑定器按 `float` 读取；④ 单测/探针全绿；build/test/守卫绿
- **备注**：改动面已量：29 处非字面量（wstat 19 / rand 9 / flags 1），集中在 8 个字段；生产 `TryWeaponStat` 恒 false、`Flags` 恒 0，故 wstat→括号默认值、flags→0、rand→a 行为等价。14 个测试文件 + 3 个假世界；orb_501 现状 0 伤害，保持并登记

### T148 · 砍能力位/熔炉：Objects → 类型化表
- **依赖**：T147
- **来源**：用户裁定「全砍」；CONTENT_LAYERS §7
- **验收**：① `Objects` 表与 `ObjectCapability` / `CapabilityBinder` / `CapabilityAssembler` / `ForgeRules` / `Recipe` / `Cluster` / `ClusterWeight` / `IsAdaptive` / `IsAuthoritative` / `ObjectBitMatrix` 全仓零运行期命中；② 人物/怪物、武器、子弹、特效各表自带 `VisualPack/Radius/Height`，引用列带类型；③ 现有 4 个灰盒怪物、玩家开火、命中/伤害探针全绿；④ 测试全绿、守卫 0
- **备注**：已量：ObjectCapability 运行期仅 `ContentSpawner.cs:244` 真读一次（当前数据不命中）；`CapabilityBinder`/`ForgeRules`/`ResolveWithRegister` 全仓 0 运行期调用。**不要删运行期 `Capability`/`CapabilityAssembler`**。真实工作量：Objects↔Characters 合并（补 VisualPack/Radius/Height、补 goblin_shaman/slime_402）、Weapons/Projectiles/Effects 吸收物件字段、arrow_202 需 Projectiles.WeaponRef、校验器/编辑器同步

### T149 · 文档 + 发布 + 人验：分层内容模型
- **依赖**：T146,T148,T150
- **来源**：规则 3/7
- **验收**：① `ARCHITECTURE.md` 就地更新分层模型章节 + 变更日志 + 时间戳；② `./tools/publish_and_build.sh` 末行 `[publish] ok commit=… windows=… build=ok`；③ 人验：编辑器词条页把「信念」从 20% 改成 50%，游戏内伤害随之变化；不带装备时不能开火，装上 AK47 可以

### T150 · 装备门控 + 初代勇者数据
- **依赖**：T145
- **来源**：用户「人物需要装备才能攻击」
- **验收**：① `characters.xlsx/VariantAssembly` 幂等迁移新增 `Affixes` / `StartingEquipment` 两列（不改既有行的既有列）；② 新增 `first_hero`（初代勇者，Kind=Player，克隆 test_hero 的数值/技能/外观，`Affixes=affix_belief`，`StartingEquipment=equip_ak47`）；③ 未装备时主攻击产出子弹数 = 0，装备后 > 0 且武器来自 `rifle_202`；④ 删除 `VariantAssembly.Weapon` 与 `SkillLoads.WeaponId` 两条并行入口；⑤ 测试 + build/test/守卫绿
- **备注**：数据迁移必须幂等；若生成器会覆盖编辑器改动，用独立迁移脚本而非重跑 gen_characters

### T151 · 收缩 `ObjectDefId` 语义不一致（weapon/projectile=槽位，effect=哈希）
- **依赖**：T141 · **会话**：—
- **来源**：T141 探针发现（`RegisterProjectileStyles` 曾因此注册全落空、子弹模型为 0）
- **验收**：① `WeaponContract/ProjectileContract/ObjectDefId` 的字段注释与实际语义一致，或统一成同一种口径；② 审计 `ContentSpawner` / `ContentRegistry` 里对 weapon/projectile 调用 `ObjectSlotOfHash(contract.ObjectDefId)` 的路径，用探针或单测证明内容工厂路径能解析到 Objects；③ 若确认是潜伏缺陷，修成与 EffectContract 同一口径并补回归用例
- **备注**：当前技能路径已用 `DefId` 绕开；本条专清字段语义与内容工厂路径

### T153 · 统一词条模型：progression.Affixes 一张表 + 两种动作
- **依赖**：T130,T144 · **会话**：preset-unified-affix-t153 / Claude
- **来源**：用户裁定「统一成一个词条模型」（T130 的事件词条与 T143–T147 的属性词条是同一概念的两套并行契约）；CONTENT_LAYERS
- **验收**：① `progression.xlsx/Affixes` 扩为统一表（AffixId/DisplayKey/ActionKind/Trigger/StatId/Value/Target/ConditionTags/CooldownSeconds/MaxTriggers/Priority/Note），`AffixLinks` 一并迁入；② `ActionKind=ModifyStat` 走 T145 数值折叠，`SpawnActor/SpawnProjectile/Heal/Knockback` 走 T130 触发系统，两类消费者各自过滤；③ `combat.xlsx` 删除两张旧表，生成器/绑定器/编辑器同步；④ 校验器拒绝「Relics/LevelUps/Equipments/AffixLinks 引用行为词条」与「行为字段缺闭合」；⑤ 新增用例覆盖两类词条共存与交叉引用被拒；build 0/0、test 全绿、守卫 errors=0、校验 > 9880 项、`gen_content_json.py --check` exit 0

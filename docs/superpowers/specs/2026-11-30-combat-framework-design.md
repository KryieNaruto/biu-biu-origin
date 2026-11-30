# 战斗系统最小框架设计（2026-11-30）

> 状态：待批准。批准后才拆任务进 `docs/tasks/BOARD.md`，并按规则8 逐个开 worktree 实现。
> 决策来源：用户 2026-11-30「框架优先（B），最小框架要能完美处理移动 / 开火 / 受伤 / 伤害计算 /
> 碰撞 / 怪物寻址与攻击 / 动画演出 / 击中特效 / 表演 / 白闪顿帧」。

---

## 0. 一句话

**战斗逻辑全部住在不依赖引擎的 ECS 层；表现层只通过「组件状态」和「帧末事件」两条通道单向读取。
本轮把八条链路的缝全部打通，内容（具体怪物、数值、动画资产）后填。**

---

## 1. 为什么是现在

前置已就位：`test_hero` 可玩、WASD/鼠标瞄准/左键射击/子弹可见、人物×武器×子弹预设行（T27）、
命中检测与基础伤害结算（`HitDetectionSystem` / `DamageResolutionSystem`）。

但这些是**一条窄线**：玩家射远程子弹，打中静止目标，扣血。缺的四块恰好是战斗系统的主体：

| 缺口 | 后果 |
|---|---|
| 怪物不会移动 | 怪物站着挨打，没有战斗 |
| 近战/接触伤害没有结算 | 数据里的近战怪与近战武器是死的 |
| 没有表现反馈（闪白/顿帧/特效/动画） | 打中了看不出打中，手感为零 |
| 伤害公式只有护甲一段 | 暴击/元素字段存在但没被消费 |

---

## 2. 目标 / 非目标 / 反目标

### 目标（本轮框架必须覆盖）

1. 移动：玩家与 AI 共用同一条意图→速度→位移→撞墙链。
2. 开火：玩家与怪物共用同一条武器触发→技能施放→生成抛射物链。
3. 受伤：受击窗口、击退、闪白计时、死亡标记各有唯一写入方。
4. 伤害计算：基础→暴击→抗性→护甲，顺序由数据决定，可插入新修正。
5. 碰撞：墙体、抛射物×受击体、近战弧、接触伤害，四种判定统一产出命中记录。
6. 怪物 AI：索敌、追击、保持距离、开火/挥击，只写意图不直接改世界。
7. 动画演出：纯表现层状态机，缺资产时退化为白模且不报错。
8. 表现：命中特效、白闪、顿帧、震屏全部由帧末事件驱动，表现层不回写逻辑。

### 非目标（本轮明确不做）

- 联机、回放、时间倒流、快照双世界（只保留确定性纪律作为零成本前置）。
- 空间划分 / BVH（先测，逻辑 Tick 超预算再上）。
- 状态效果（Buff / DoT / 控制）、掉落、经验、关卡流程。
- 动画事件回流逻辑（攻击前摇帧触发伤害）。本轮攻击节奏只由数据毫秒决定。
- 用 Jolt 物理做角色/子弹碰撞。

### 反目标（做到这些算失败）

- 出现第二条开火链或第二条扣血链（T20 的教训）。
- 表现层直接改组件/实体（视图号回写除外，已登记）。
- 动画决定伤害判定时机，导致无资产时战斗不可测。
- 战斗系统落在 `scripts/host/**`（测试工程不编译该层 → 测试盲区）。

---

## 3. 现状盘点（已核对代码）

| 链路 | 状态 | 证据 |
|---|---|---|
| 输入→意图 | 玩家 + AI 都有 | `PlayerInputIntentSource` / `AiIntentSource`（最近敌意、记忆、反应延迟，全部走 StatId） |
| 意图→移动 | **仅玩家** | `MoveIntent` 的唯一写入方是 `ScreenMoveIntentSystem`（读 `CameraFrame`） |
| 移动→速度→位移 | 已通 | `MoveAimSystem` → `MovementSystem` |
| 墙体碰撞 | 已通（网格，非物理） | `TileCollisionSystem` |
| 武器节奏 | 已通 | `WeaponTriggerSystem`（Update，Before `SkillCastSystem`） |
| 技能施放/开火 | 已通 | `SkillCastSystem` + `EcsObjectFactory` |
| 抛射物推进 | 已通 | `ProjectileMotionSystem` |
| 抛射物×受击体 | 已通（球×球，暴力双层循环） | `HitDetectionSystem`（FixedUpdate，After `IncomingDamageSystem`） |
| 受击窗口/击退/闪白计时 | 状态已通 | `IncomingDamageSystem`，`IncomingDamage{Invulnerable, Flash, KnockbackResistance}` |
| 伤害结算 | 只有护甲一段 | `DamageResolutionSystem` → `ArmorFormula`；`Critical` 只被报告未被应用，`DamageType` 未进公式 |
| 死亡 | 只有标记 | `DeathState`；尸体/掉落/移除未定 |
| 事件出口 | 已通 | `HostEventSink`（窄接口）→ `AppEvents` → `HostEventQueue`（帧末派发） |
| 命中特效 | 命令已通，实现是空壳 | `ImpactEventSystem` → `ICommandSink.SpawnEffect`；`CharacterSession.cs:1717` 空实现 |
| 特效实体化能力 | 已有 | `ContentSpawner.TrySpawnEffect`，可复用 T35 回收链 |
| 白闪 | 计时在跑，无人读 | `FlashRemaining` 无视图读者 |
| 顿帧 | 参数存在，无人用 | `WorldHostOptions.TimeScale` 零引用 |
| 动画 | 完全没有 | 无 `AnimationPlayer` / clip 映射 |
| 近战 | 数据有，结算无 | `CharacterContentSet` 里近战怪无抛射物，「靠碰撞体结算」的系统不存在 |

> 文档漂移：`ARCHITECTURE.md` §6.1 仍写「`scripts/combat/` 是空目录」，实际已 5,450 行。
> 本轮收尾时一并订正。

---

## 4. 路线与取舍（已在对话中定案）

| 路线 | 做法 | 利 | 弊 | 结论 |
|---|---|---|---|---|
| A 全事件驱动（连位置也走事件） | 表现层订阅每个位移 | 表现层完全独立 | 事件洪流、丢帧永久错位 | 否 |
| **B 状态 + 事件双通道（选定）** | 连续量读组件；瞬时限事件 | 时序最少、可测、可重建视图 | 事件 schema 成契约 | **采用** |
| C 逻辑/表现双世界 | 快照、插值、回放 | 联机/回放 | 复杂度翻倍，无需求 | 否 |

**跨层只允许两样东西通过：组件（状态）与事件（离散）。** 这条是后续所有系统设计的判据。

---

## 5. 分层与五条硬契约

```text
L0 数据        data/excel/**  → data/generated/**（唯一真源，禁手改）
L1 战斗层      scripts/{core,actor,skill,combat}/**   ← 禁止 using Godot；被 tests 工程 glob 收进
L2 宿主桥      scripts/host/{bridge,control,Composition,EventQueue}  ← 唯一 using Godot
L3 表现层      scripts/host/view/**                   ← 只读组件 + 订阅事件
```

| # | 契约 | 判据 |
|---|---|---|
| R1 | 组件不持有 Node / 托管引用 / 世界外资源 | J1/J2；`TypeSet` 只收 unmanaged |
| R2 | 表现层只读，不写组件、不建/删实体 | 唯一例外：视图号回写，已在 `VisualBridge` 登记 |
| R3 | 事件只在帧末（Flush 之后）派发，且只带 id / 数值 / 枚举 | `HostEventQueue.DispatchAll` |
| R4 | 每个战斗系统必须能在 `tests` 里构造，且登记进 `CombatPipelinePlan`（双向断言） | 新系统忘了登记 → `dotnet test` 红 |
| R5 | 数值唯一真源是 `StatPackage` / `Effects` 表；组件不缓存派生值 | 护甲从 `IActorStatReader` 读（已踩过） |

---

## 6. 一帧的目标顺序（语义契约）

```text
PreUpdate    ActorIntent           采集意图（玩家输入源 / AI 决策）
             ↓
FixedUpdate  ScreenMoveIntent | AiLocomotion     写 MoveIntent（世界空间）
             MoveAim                              唯一的 MoveIntent → Velocity
             Movement                             唯一的位移积分
             TileCollision                        唯一的墙体解算
             IncomingDamage                       递减无敌/闪白，施加击退
             HitDetection                         唯一的几何命中判定 → HitBuffer
             DamageResolution                     唯一的扣血/置死/发事件
             ↓
Update       WeaponTrigger → SkillCast           唯一的开火链（生成抛射物）
             Lifespan
             ImpactEvent                          消费 HitBuffer 尾部：事件 + 特效命令
             TransientReclaim                     判死回收临时实体
             ↓
Flush        CommandFlush                         结构变更落地（世界在此稳定）
             ↓
表现         事件派发 → 视图租/还 → 插值/外观 → 动画/闪白 → 顿帧/震屏
```

> 实现落位以各系统现有 `[UpdateInGroup]` / `[UpdateBefore]` 为准；上表是必须保证的**语义顺序**，
> 由 `CombatPipelinePlan` 的双向断言钉住。

---

## 7. 八条链路的框架设计

### 7.1 移动

**框架形态**

- `InputIntent → ActorIntent` 是唯一的「意图采集」段：玩家与 AI 产出**同形**意图。
- `MoveIntent` 是**世界空间**期望速度（米/秒），两个只写入口：
  - 玩家：`ScreenMoveIntentSystem`（读 `CameraFrame`，屏幕基→世界）；
  - AI：新增 `AiLocomotionSystem`（读 AI 目标，直接写世界空间）。
- `MoveAimSystem` 是唯一把 `MoveIntent` 解析成 `Velocity` 的系统；
  `MovementSystem` 是唯一积分位置的系统；`TileCollisionSystem` 是唯一解算墙体的系统。
- 击退不另开通道：`IncomingDamageSystem` 往 `Velocity` 叠加（**已实现**）。

**扩展点**：新增位移方式（拉拽、击飞、传送）= 一个写 `Velocity` 或写 `Transform3` 的特例系统，
不改 `MoveIntent` 语义。

**验收**：headless 注入 AI 场景，怪物在 N 帧内接近玩家且不穿墙。

---

### 7.2 碰撞与命中

四种判定，**统一产物是 `HitRecord → HitBuffer`**：

| 判定 | 系统 | 形状 | 触发 |
|---|---|---|---|
| 墙体 | `TileCollisionSystem`（已有） | 网格 tile | 每固定步 |
| 抛射物×受击体 | `HitDetectionSystem`（已有） | 球×球（胶囊按半径近似） | 每固定步 |
| 近战挥击 | 新增 `MeleeArcSystem` | 前方扇形 / 球形（数据给角度与距离） | 前摇结束后的判定窗口内 |
| 贴身持续伤害 | 新增 `ContactDamageSystem` | 球×球重叠 | 按数据间隔 tick |

**近战为什么不做「碰到就掉血」**：挥击有前摇与判定窗口，玩家能靠走位躲；
接触伤害是另一类怪物（自爆/粘人）的独立配置。两者都用数据开关，不靠代码区分怪物类型。

**近战的时序载体**：施放近战技能时，`SkillCastSystem` 给攻击者挂一个 `MeleeSwing` 组件
（`{Phase, Remaining, Range, ArcDegrees, Damage, DamageType}`），阶段为
前摇 → 判定 → 后摇；`MeleeArcSystem` 在 FixedUpdate 只在「判定」阶段产出 `HitRecord`。
这既是「可躲」的实现，也让近战和远程共用同一条伤害链。

> 前摇/判定/后摇的毫秒数走数据。`SkillCastResult.Melee()` 被吞掉的问题由此解决：
> 施放结果转成组件，而不是只作为返回值消失。

**性能**：命中仍是 O(子弹 × 目标) 暴力双层循环（现有 `HitDetectionSystem` 的做法）。
阈值写死在这里：**逻辑 Tick 超过 §9.2 的 4ms 才引入均匀网格宽相**；
上宽相 = 新增一个 `SpatialGrid`，`HitDetectionSystem` 与 `MeleeArcSystem` 共用，不改变 `HitRecord` 契约。

**扩展点**：新判定形状（盒/锥）在近战系统内分支；新命中层（穿透/阻挡）给 `Hurtbox` 加数据 mask 列。

---

### 7.3 伤害计算

**目标管线**（`HitRecord` 之后）：

```text
HitRecord
  → DamageContext { baseAmount, isCrit, critMultiplier, type, target }
  → IDamageModifier[]（按数据 order 升序，每个返回新值）
  → final
  → Health（唯一写入方 = DamageResolutionSystem）
  → DamageApplied / ActorKilled（帧末事件）
```

**暴击在开火/施放时决定，在命中时应用**（已核对现状）：
`FireProjectileSkill` 已经掷了暴击并把结果快照进 `DamageProfile.Critical` / `CriticalMultiplier`，
但 `Amount` 存的是基础伤害、快照倍率**从未被乘进去**（`finalDamage` 是死变量）。
所以暴击不是「再加一个随机层」，而是**把已有快照应用掉**——不会双重结算。

**首轮三个 modifier**：

| 顺序 | Modifier | 输入 | 数据来源 |
|---|---|---|---|
| 1 | `CritSnapshotModifier` | `DamageProfile.{Critical, CriticalMultiplier}` | 施放时已算好的快照，**不再掷随机** |
| 2 | `ResistanceModifier` | `DamageType` → 目标抗性 | 目标 `StatId`（Kinetic / Energy / Fire 三档） |
| 3 | `ArmorModifier` | 护甲与软化常数 | 现有 `ArmorFormula.Apply` |

**必须收口的三处**：
- `DamageProfile.Critical` / `CriticalMultiplier` 现在只被「报告」，倍率没有乘进去；
- `DamageType` 现在不参与任何计算；且两条生成路径都**硬编码 `Kinetic`**——
  子弹必须继承武器契约的 `DamageType`（`orb_501` 是能量弹）；
- 抗性对**所有类型**生效（含 Kinetic），`DamageTypeExtensions.IsElemental` 只用于表现/VFX 分类，
  **不进伤害公式**，否则 Kinetic 抗性会变成死列。

**单一写入方**：`Health` 只由 `DamageResolutionSystem` 写；`DeathState` 也只由它写。
`IncomingDamage` 的受击窗口/闪白/击退状态只由 `IncomingDamageSystem` 推进。

**死亡后的生命周期**（本轮必须有，否则死者永远占着视图）：
`DamageResolutionSystem` 置死时同时写 `Lifespan = CorpseDelay`（数据），
`TransientReclaimSystem` 在到期后销毁实体；`HitDetectionSystem` / `MeleeArcSystem` /
`ContactDamageSystem` / `AiIntentSource` 一律跳过 `DeathState.IsDead == true` 的目标。
`ghostViews=0` 的判据改为「尸体延迟结束后为 0」。

**扩展点**：新增减伤/易伤/斩杀/吸血 = 一个 modifier 类 + 一行数据 order（1 个代码文件）。

---

### 7.4 怪物 AI

三层拆开，**决策与执行不同系统**：

| 层 | 系统 | 职责 | 输出 |
|---|---|---|---|
| 感知/决策 | `AiIntentSource`（已有） | 最近敌意、目标记忆、反应延迟、瞄准方向、扳机 | `InputIntent` + `AiTarget` 组件 |
| 移动 | 新增 `AiLocomotionSystem` | 保持 `PreferredRange`：太远接近、太近后退；群体分离 | 世界空间 `MoveIntent` |
| 攻击 | 已有 `SkillCastSystem` | 扳机 → 主槽技能 → 抛射物/近战弧 | 同玩家一条链 |

**目标必须落成组件，不能留在私有字典里**：`AiIntentSource` 现在把目标存在自己的
`Dictionary<Entity, AiMemory>` 里；若移动系统再去重新索敌，就会出现**两个感知源**（同一概念两套实现）。
所以新增 `AiTarget { Entity Target; float MemoryRemaining; }` 组件，由 `ActorIntentSystem`
（意图采集的唯一出口）写入，`AiLocomotionSystem` 只读。感知参数与移动参数全部走 `StatId`：

| 参数 | 用途 |
|---|---|
| `AiReactionTime` / `AiTargetMemory` / `AimRange` | 已有 |
| `PreferredRange` | 追击保持距离 |
| `SeparationRadius` | 群体分离 |
| `ContactDamage` / `ContactInterval` | 贴身伤害 |

**硬规则**：AI **不**直接生成子弹、**不**直接扣血、**不**直接销毁实体。
它只写意图；之后发生的一切与玩家完全同路径（这是 T27「怪物与玩家同一开火路径」的延续）。

**寻路**：v1 = 直线追击 + 撞墙滑行（`TileCollisionSystem` 已有）。
只有实测「怪物贴墙卡死」才上网格 BFS/A*；届时新增一个纯函数 `GridPath` + 在 `AiLocomotionSystem`
里加一个分支，**不改 `MoveIntent` 契约**。（`ponytail:` 标记该上限。）

**群体分离**：v1 用 O(n²) 邻域排斥，收益明显、代码十行；同 4ms 阈值再上网格。

---

### 7.5 动画演出

**定位：纯表现，永不驱动逻辑。**

- 逻辑层不新增任何动画组件/系统；攻击节奏来自数据（毫秒）。
- 表现层新增 `ActorAnimator`（`scripts/host/view/`），每视图一个状态选择器：

| 输入（只读） | 状态 |
|---|---|
| `Velocity` 幅值 / 是否有 `MoveIntent` | Idle / Run |
| 新增事件 `ActorAttacked`（技能施放成功） | Attack |
| `IncomingDamage.FlashRemaining > 0` | Hit |
| `DeathState.IsDead` | Death |

- clip 名来自视觉包 `AnimClips`（列已存在，v12 白模时清空）；格式由内容任务定。
- **缺 clip / 白模 → 退化为现有形状，不报错、不阻塞逻辑**（当前全部是白模，这是常态路径）。
- 动画事件回流逻辑（在某一帧造成伤害）**本轮不做**；将来要做必须走 `Command` 事件进入意图层，
  禁止 Node 直接写组件。

---

### 7.6 击中特效

**强制形态：特效 = ECS 实体**，不是表现层私有节点池。

- 创建的实体带 `View + Lifespan + ViewAppearance`，经 `ContentSpawner.TrySpawnEffect`（已有）创建；
- 生命周期复用 T35 的 `TransientReclaimSystem` 与视图池回收，**不新增第二条回收路径**；
- `CharacterSession.SpawnEffect` 的空壳改为「创建一个特效实体」；
- 命中特效 id / 寿命来自 `Effects` 表；`ImpactSettings` 不再传空串；
- **反馈参数由事件携带，不由订阅方猜**：`DamageApplied` 载荷增加 `EffectId`（int）与
  `HitStopMs`（float），在命中时从武器/特效数据解析好；表现层不按 `DamageType` 反查——
  同一类型的两个武器可以有不同手感。
- **同帧同目标合并**：同一目标同一帧多条命中，特效只生成一次，伤害事件照常逐条（伤害数字合并由 HUD 决定）。

**扩展点**：新增特效 = 表加一行 + 一个视觉包，0 代码。

---

### 7.7 白闪 / 顿帧 / 震屏

| 反馈 | 形态 | 位置 | 纪律 |
|---|---|---|---|
| 白闪 | **状态量** `IncomingDamage.FlashRemaining` | 逻辑递减（已有），表现每帧读 | 多段命中只重置计时，不叠加亮度 |
| 顿帧 | **只停表现时间**：宿主 `VisualTimeScale`，插值 alpha 与动画推进乘 0 | `TransformBridge` + `ActorAnimator` | 逻辑 Tick 照常；**禁止** `Engine.TimeScale`（会连带改冷却/输入/AI） |
| 震屏 | 表现层订阅 `DamageApplied`，按数据强度衰减 | `TopDownCameraRig` 的叠加层 | 不回写相机实体 |
| 命中音效 | 同一订阅点 | `CombatFeedbackDirector`（新增，唯一订阅入口） | 事件只读 |

顿帧时长、震屏强度、闪白时长全部来自 `Effects` / `StatPackage`，代码里不出现数值。

---

### 7.8 事件契约

沿用现有窄接口 `HostEventSink` → `AppEvents` → `HostEventQueue` → 帧末派发。

| 事件 | 状态 | 用途 |
|---|---|---|
| `DamageApplied` | 已有 | 伤害数字、震屏、音效、吸血 |
| `ActorKilled` | 已有 | 死亡演出、掉落、波次统计 |
| `ActorAttacked` | **新增** | 攻击动画、挥击音效、前摇提示 |

纪律：
- 只允许 `Notify`；`Command` 事件必须由接收方在下一阶段消费（`EventKind` 已定义）；
- 载荷只带实体 id / 数值 / 枚举，不带 Node、不带托管引用；
- 同一系统同一帧多条事件由订阅方合并，事件本身不去重；
- 新增事件字段必须向后兼容（订阅方不得假设字段刚被写入）。

---

## 8. 数据列清单（本轮需要的）

先查 `StatId` 已有号段，**能进数值包的就不加表列**，避免第二真源。

| 表 / 位置 | 列 | 用途 | 状态 |
|---|---|---|---|
| `StatId` | `CritChance` / `CritMultiplier` / `WeaponCritChance` / `WeaponCritMultiplier` | 暴击 | **已存在，不再加表列**；武器暴击走数值包层叠（规则6） |
| `Weapons` | `DamageType` | 抗性 | 已有，但两条生成路径都硬编码 Kinetic，要改为继承 |
| `StatId` | `ResistKinetic` / `ResistEnergy` / `ResistFire` | 伤害修正 | 新增（三种类型都生效，含 Kinetic） |
| `StatId` | `PreferredRange` / `SeparationRadius` | AI 移动 | 新增 |
| `StatId` | `ContactDamage` / `ContactInterval` | 贴身伤害 | 新增 |
| `StatId` | `CorpseDelay` | 死亡后实体保留时长 | 新增 |
| `Weapons` 或 `Skills` | `MeleeWindup` / `MeleeActive` / `MeleeRecovery`（毫秒） | 近战三段时序 | 新增（无动画资产也必须可配） |
| `Characters` | `AiReactionTime` / `AiTargetMemory` / `AimRange` | AI 感知 | 已有 |
| `Characters` | `AnimClips` | 动画映射 | 列已存在、值为空 |
| `Effects` | `ImpactEffectId` / `HitStopMs` / `ShakeIntensity` / `HitFlashDuration` | 反馈 | `HitFlashDuration` 已有，其余核对 |

改表一律走生成器 + 校验器，禁止手改 `data/generated/`。

---

## 9. 可测性与探针

1. **单测**：每个新系统在 `tests/` 里可构造（`scripts/combat/**` 已被 tests glob 收进）；
   AI 移动、近战弧、接触伤害、三个 modifier、回收各至少一例。
2. **整链探针**：新增 headless `--combat-probe`，按固定步推进：
   `AI 接近 → 挥击/开火 → 命中 → 扣血 → 死亡 → 视图回收`，输出计数
   （`moved>0 hits>0 damage>0 kills>0 liveProjectiles=0 ghostViews=0 ok=True`）。
   撤掉任一环节该探针必须变红。
3. **反向断言**：`CombatPipelinePlan` 的「`CharacterSession` 里每个 `new XxxSystem()` 都必须登记」
   继续生效；新增系统必须进 `FireModuleSystems` / `AlwaysOnSystems` / `NonCombatSystems` 之一。
4. **表现层数值探针**（不靠截图）：闪白计时读数、视觉时间缩放生效前后的位移差、特效实体数。

---

## 10. 任务切分（批准后写入 BOARD）

| ID | 标题 | 验收标准（草案） | 依赖 |
|---|---|---|---|
| F1 | 事件契约收口：`ActorAttacked` + 反馈订阅骨架 | `CombatFeedbackDirector` 订阅三类事件；单测断言事件派发顺序在 Flush 之后；`dotnet test` 全绿 | — |
| F2 | AI 移动：怪物会追击并保持距离 | headless 探针：15 秒内怪物接近玩家至 `PreferredRange±10%`，不穿墙，`moved>0` | — |
| F3 | 近战三段时序 + 近战弧 + 接触伤害 | 单测：前摇阶段不产生命中、判定阶段命中前方目标且背后不受伤、后摇不可再次命中；接触伤害按间隔触发且不叠加；`DeathState.IsDead` 的目标不被再次命中 | F1 |
| F4 | 伤害管线三 modifier + 类型收口 | 单测：暴击快照倍率真正乘进最终伤害、抗性按 Kinetic/Energy/Fire 生效、护甲顺序与数据 order 一致；子弹继承武器 `DamageType` 而非硬编码 Kinetic；死者获得 `CorpseDelay` 并在到期后回收 | — |
| F5 | 表现反馈：闪白 / 顿帧 / 震屏 / 特效实体 | headless 探针读回：闪白计时归零、顿帧期间逻辑位移不变而表现位移为 0、命中生成 1 个特效实体并在寿命后回收 | F1 |
| F6 | 动画状态机（白模降级） | 无 clip 时场景照常运行且 `ActorAnimator` 状态随速度/事件切换（探针读状态名）；有 clip 时播放 | F1 |
| F7 | 整链探针 + 文档收口 | `--combat-probe` 全绿；ARCHITECTURE 新增章节 + §6.1 漂移订正 + 变更日志；守卫 0 error | F2–F6 |

> 任务数量 = 7，符合 `/drive-task` 的 3~7。每个任务独立 worktree、独立可验收。
> 实现顺序建议：F1 → F4 → F2 → F3 → F5 → F6 → F7（先打通数据与契约，再填手感）。

---

## 11. 我替你做的裁量（都可推翻）

1. **不用 Jolt 做角色/子弹碰撞**——沿用网格 + 解析几何。理由：现有链路已通，引入物理会同时引入
   帧率相关性与确定性风险；规模到 200 怪再评估。
2. **顿帧不冻结逻辑**——只停表现时间。理由：冻结逻辑会让冷却、输入缓冲、AI 反应全部漂移，
   且与项目 §6.4 已有裁定冲突。
3. **特效必须是实体**——复用唯一回收链。理由：T35 的残影就是「两条生命周期」造成的。
4. **动画不驱动伤害判定**——数据毫秒决定节奏。理由：无动画资产时框架必须可测、可玩。
5. **先暴力后宽相**——4ms 阈值写在 §7.2。理由：提前上空间划分会把调试成本前置。
6. **伤害修正链先三个实现**——不建只有零个消费者的插件系统。
7. **近战走 `HitBuffer` 同一条链**——不新增第二条伤害入口。
8. **暴击在施放时掷、在命中时应用**——修正现状（倍率算了但没乘），不新增随机层，不会双算。
9. **AI 目标落成 `AiTarget` 组件**——不允许感知有两个来源（私有字典 + 移动系统各自索敌）。
10. **死者保留 `CorpseDelay` 后回收**——否则死者永远占着视图，`TransientReclaimSystem` 的判据也就漏了人。
11. **反馈参数由事件携带**（`EffectId` / `HitStopMs`）——订阅方不按 `DamageType` 猜手感。
12. **近战三段时序由数据毫秒驱动**——动画资产不是前提；动画只负责看起来像，不决定判定。

---

## 12. 批准后会发生什么

1. 把 §10 的 7 个任务写进 `docs/tasks/BOARD.md`（含验收标准与依赖）。
2. 按 `session-workflow` 逐个开 worktree，代码交给 `deepseek-coder`，验证交 `verify-green`。
3. 每个任务收尾：`dotnet build` / 架构守卫 / `dotnet test` / 覆盖更新 `ARCHITECTURE.md` / 变更日志。
# 里程碑审计：ECS 组合 / 伤害链路 / 分层 / 打击感（2026-12-01）

> 只读审计快照，不改代码。基线提交：`bb1b69f`（main，T49 已合入）。
> 审计期间 main 从 `933db4d` 前进到 `bb1b69f`；两者之间只有 `scripts/spawn/rooms/**`、`tests/Rooms/**`、`docs/tasks/BOARD.md` 变化，
> **不影响本审计涉及的 combat / skill / actor / host / core / data 结论**。

## 0. 基线证据

| 项 | 结果 |
|---|---|
| `dotnet build` | exit 0，**0 错 0 警** |
| `dotnet test tests/BiuBiuOrigin.Tests.csproj` | exit 0，**655 通过 / 0 失败** |
| `tools/check_architecture.ps1` | exit 0，**errors=0 / warnings=50**（全部为 `scripts/host/ui/DebugUiStyle.cs` 的 GS005 数值字面量警告，守卫按 warnings-only 放行） |

> 首跑曾出现 13 个生成物用例失败，根因是 Windows C: 盘仅剩 4.2 GB，生成器写临时目录报 `OSError: [Errno 28] No space left on device`。
> 清理 `%TEMP%\wsl-crashes` 等临时目录（C: 回升到 6.8 GB）后原样重跑即 655/655；未改源码。

## 1. 总表

| # | 检查项 | 结论 | 一句话 |
|---|---|---|---|
| 1 | ECS 组合 + 预设表 | ⚠️ 部分通过 | 人物/怪物/武器/子弹同源、数据引用自由；运行期组合是固定白名单；特效有数据无演出；预设表含死列 |
| 2 | 完整可用伤害链路 | ⚠️ 部分通过 | 远程投射物全链已通；近战无伤害；死亡后无表现/无回收且尸体能继续开火；3 个预设伤害恒为 0 |
| 3 | 渲染与战斗逻辑分离 | ✅ 基本通过 | 逻辑层零 Godot 且编译期强制；仅 HUD 内联复制了一份护甲公式 |
| 4 | 打击感 / Shader 扩展难度 | ❌ 当前较难（中等偏下） | 逻辑侧基础齐，表现侧几乎空白：0 shader、材质全局共享、特效入口空壳、无 VisualTimeScale |

---

## 2. 人物 / 技能 / 武器 / 弹药 / 伤害类型 / 特效的 ECS 组合性

### 2.1 成立的部分

- **同一个原型类型**：`ObjectArchetype` + `[Flags] ObjectCapability`，见 `scripts/core/Content/ObjectArchetype.cs:20-46`；人物/怪物/武器/子弹/特效不是五个类。
- **人物与怪物同一套组件**：`Capability.Actor = Presence | Affiliation | Mover | Aimer | IntentDriven | SkillCaster | Health | IncomingDamage | HitVolume | Feedback`（`scripts/core/Capability.cs:112-116`），差异只在数据行（`Control` / `DefaultTeam` / 数值包 / 是否额外带 `Firers`）。
- **组件集合唯一声明点**：`scripts/combat/Factory/CapabilitySets.cs:42-171`；并带互斥对（`Effect` 不许有 `Health` / `OutgoingDamage`）与必需伴随（`IncomingDamage ⇒ HitVolume` 等）。
- **技能**：五固定槽（`scripts/core/SkillSlot.cs:20-41`）+ `ISkillFactory`；新增一种技能 = 新增 1 个 `ISkill` 类 + 工厂 1 个 case（2 个文件）；未知 kind 退化为 `NullSkill` 占槽，不崩。
- **伤害类型**：`DamageType` 枚举（Kinetic / Energy / Fire）+ `IDamageModifier` 修正链；新增一种修正 = 1 个实现 + 1 个 `Order`，结算系统不改（`scripts/combat/DamageModifiers.cs`）。
- **预设表存在且是唯一真源**：`data/excel/characters.xlsx`（Characters / StatPacks / SkillLoads / Assemblies / VariantAssembly / Weapons / VisualPacks / CameraPacks / InputPacks）、`data/excel/combat.xlsx`（Tags / Objects / Weapons / Projectiles / StatPacks / VisualPacks）、`data/excel/l10n.xlsx`。
- **T27 预设行**：Characters 一行 + SkillLoads 左键行（`WeaponId` / `ProjectileId`）+ characters.Weapons 行（`CombatWeaponId`）+ combat 表行。新增角色/武器/子弹目前 **0 行代码**。

### 2.2 必须知道的限制

1. **“随意组合”只在数据引用层成立，运行期装配是白名单。**
   `CapabilityAssembler.cs:540-557` 只编译约 10 种能力组合（Actor / WeaponHolder / Armament / Bullet / EffectBurst / Prop / Actor|Firers / Actor|Firers|MuzzleLaunch / Armament|MuzzleLaunch / None）。
   数据里四个 `ContentRef` 可以任意指向任意 `Objects.Id`，但新的组合形状（如“能被打的子弹”）需要新能力位 + 新查询口径，改数据行无效。

2. **两条子弹生成路径组件不一致（同类产物不同组件）。**
   技能路径（`scripts/skill/FireProjectileSkill.cs:373-385`）手写了 `Hurtbox`；
   契约路径按 `Capability.Bullet`（`scripts/core/Capability.cs:131`）**不含 `HitVolume` / `Hurtbox`**，而 `CapabilityAssembler.cs:388-391` 只在有 `HitVolume` 位时才写 `Hurtbox`。
   命中检测要求子弹带 `Hurtbox`（`scripts/combat/HitDetectionSystem.cs:90-96`）。
   后果：契约路径造的子弹（以及 `OnExpire` 派生的第二段子弹）打不中人，且不报错。
   `CapabilityAssembler.cs:552-555` 已把这条登记为已知债务（“子弹带 Hurtbox 组件但不带 HitVolume 位”）。

3. **特效演出未接。**
   `combat.xlsx` 里有 `fx_hit_spark / fx_muzzle_small / fx_bomb_burst`，但 `ObjectCapability` 没有 Effect 位；
   `ContentSpawner.TrySpawnEffect` 在 `scripts/` 零调用；
   宿主 `SpawnEffect` 是空函数（`scripts/host/control/HostSkillContext.cs:119-122`、`scripts/host/CharacterSession.cs:1785-1789`）。
   **特效目前只是数据。**

4. **伤害类型“机制在、内容没配”。**
   `StatId.ResistKinetic / ResistEnergy / ResistFire` 已定义（`scripts/core/StatId.cs:250-256`），但 `data/generated/characters.json` 中 **0 行**；
   `combat.Weapons.DamageType` 只有 `Kinetic` / `Energy`，`Fire` 定义了但无数据使用。抗性链跑起来恒为默认 0。

5. **`flags:` 伤害恒为 0。**
   `scripts/combat/ForgeValueWorld.cs:101` 的 `Flags(byte tag) => 0`。
   `orb_501` 驱动的 3 个角色（`chosen_hero` / `slime_403` / `test_hero_elemental`）能出弹、能命中，但伤害快照为 0（ARCH §36.4 已登记）。

6. **预设表存在死列（解析了没有运行期读取方）。**
   - `combat.Weapons`：`EffectRef` / `InheritWeaponStats` / `ChainDepthLimit` / `ChainShrink` / `Recipe`；
   - `combat.Projectiles`：`HitPolicy` / `OnHitProjectile` / `OnHitActor` / `Recipe`；
   - `combat.VisualPacks` 整张表（运行期只加载 `characters.VisualPacks`）；
   - `combat.Weapons.SpreadDeg / Count` 与实际枪口读取点（`characters.Weapons.SpreadDegrees / PelletsPerShot`）重复。
   人工调参时改这些列不会生效。

7. **测试矩阵是“每条预设行跑自己的 A→B→C”的对角矩阵。**
   `tests/Combat/PresetCombatChainTests.cs` + `PresetRowGeneratedTests.cs` 覆盖 12 个角色各自的行；
   **没有**任意角色 × 武器 × 子弹的笛卡尔积用例。`CombatChainRig` 支持 `weaponOverride/packageOverride`，但无矩阵用例遍历。

---

## 3. 完整可用伤害链路

### 3.1 远程投射物：已端到端打通 ✅

```text
WeaponTriggerSystem（Trigger / FireDelay / Charge，玩家与 AI 共用 ActorIntent）
 → SkillCastSystem → FireProjectileSkill（开火瞬间掷暴击并快照）
 → 子弹实体（DamageProfile + ProjectileMotion + Hurtbox + Transform3）
 → HitDetectionSystem（纯 ECS 球/胶囊几何，无物理引擎）
 → HitBuffer → DamageResolutionSystem
 → CritSnapshot(100) → Resistance(200) → Armor(300)
 → Health（唯一运行期写入方）→ DeathResolution.Kill
 → 帧末事件：HitEvent / DamageApplied / ActorKilled
```

证据：`scripts/combat/HitDetectionSystem.cs:90-125`、`scripts/combat/DamageResolutionSystem.cs:124-177`、
`scripts/combat/DamageModifiers.cs`、`scripts/combat/ArmorFormula.cs:27-44`、`scripts/host/FixedFramePipeline.cs:227-232`。
时序有 `CombatFeedbackDirector` 的 `PendingCount == 0` 自检（`afterFlush=True`）。

### 3.2 不能称为“完整可用”的缺口（按严重度）

1. **近战伤害完全不存在（T39 todo）。**
   `FireProjectileSkill.cs:146-159` 的近战分支只起冷却、发 `ActorAttacked`，不生成任何判定。
   数据里 `club_401` = `Delivery=Melee`、`ProjectileRef=null`；`goblin_grunt`（木棒）与 `ogre_brute`（重砸）会挥空、永不掉血。
   无 `MeleeSwing` / 近战弧 / 贴身判定实现。

2. **死亡端未接线。**
   - 无任何死亡表现：`scripts/host/view/**` 与 `scripts/host/bridge/**` 不读 `DeathState`；
     `VisualBridge.ReapDead` 只按实体存活与否回收视图，与“死亡”无关。
   - `StatId.CorpseDelay` 未配置（0 行）→ 尸体永不回收（`DamageResolutionSystem.WriteCorpseLifespan` 只在 `> 0` 时挂 `Lifespan`）。
   - **死亡不阻断开火**：`ActorIntentSystem` / `AiIntentSource` / `WeaponTriggerSystem` / `SkillCastSystem` 均无 `DeathState` 检查；
     只有 `AiLocomotionSystem.cs:109/149/168` 检查。被击杀的远程怪会继续瞄准开火。

3. **3/12 预设伤害为 0**（`flags:` 未实现，见 §2.2-5）。

4. **抗性 / 尸体数值未配置**：机制在、数据空，类型克制目前不可观测。

5. **跨固定步重复消费命中缓冲（潜在）。**
   `DamageResolutionSystem` 在 `FixedUpdate` 读整条 `HitBuffer`（`DamageResolutionSystem.cs:110-114`），
   缓冲只在 `Update` 组的 `ImpactEventSystem` 清空；
   `FixedFramePipeline` 每渲染帧可执行 0..N 次 `FixedUpdate`，一个渲染帧跑 2 个固定步时会重放第 1 步记录。
   当前被无敌帧（所有数值包 `HurtInvulnTime > 0`）掩盖；无敌帧为 0 的目标会被双倍扣血。

6. **其他小债**
   - 技能子弹 `ContentSlot` 未赋值（`FireProjectileSkill.cs:434` 注册但 `:378-405` 从未 `Set`），落地值是 0/0，而“无槽位”哨兵应为 `-1`（`SpawnComponents.cs:97`）；
   - `Health.IsDead` 是死字段（无人写、无人读；只读它的人会得到“永远活着”）；
   - `DeathState` 不阻断行动（见上）。

---

## 4. 渲染与战斗逻辑分离

### 4.1 结论：成立，且有编译期强制

- `scripts/core|combat|skill|actor|data|spawn` 对 `using Godot;` **0 命中**；
  测试工程用 `Microsoft.NET.Sdk` 直接把这些目录源码编进来（`tests/BiuBiuOrigin.Tests.csproj`），一出现 Godot 依赖就编译失败；
  另有 `tests/Layering/Game_Core_Layering.cs`、`tests/Layering/LayerDependencyTests.cs`。
- 引擎边界在 `scripts/host/`（`scripts/ui/**` 也用 Godot，但这是规则 1 允许的 UI 层）。
- 视图层只读快照：`ActorViewDirector` 只读 `ViewAppearance` / `WeaponState`；
  唯一允许的宿主→ECS 回写是 `View.Slot`（`scripts/host/bridge/VisualBridge.cs:83`）；
  `TransformBridge.cs:116` 明确“只允许 ECS→Node”。
- UI 只吃宿主算好的 `HudSnapshot`，不引用 `Game.Combat/Actor/Skill`。

### 4.2 需要修的两处

1. **HUD 复制了一份护甲公式（真耦合）。**
   `scripts/host/CharacterSession.cs:1276-1278` 内联 `armor/(armor+K)`，
   而唯一实现是 `scripts/combat/ArmorFormula.Reduction`（`ArmorFormula.cs:27-44`）。
   边界行为已分叉：护甲为负时 HUD 会显示负减伤，战斗层按 0 处理。
   应改成调用 `ArmorFormula.Reduction`（一行）。
   > `ArmorFormula.Reduction` 目前只有 `ArmorFormula.Apply` 一个调用者；HUD 是第二份公式。

2. **文档漂移**
   - `docs/architecture/ECS.md:21/99/402` 仍写 `WorldHost : Node3D` / `ViewPool`；实际实现是 `CharacterSession` / `ViewRegistry`。
   - `docs/architecture/ARCHITECTURE.md:1162` 仍写 `stretch=canvas_items`；实际 `project.godot` 未写 `stretch/mode`（默认 `disabled`），§7.5.1 才是正确口径。

### 4.3 守卫覆盖

`tools/check_architecture.ps1` 的 GS001~GS007 中，**只有 GS004** 与“UI 不得引用战斗”直接相关，且是 **warning-only**；
“core 不得 using Godot / host.view 不得写 ECS / 逻辑不得 new 场景节点”没有守卫规则覆盖，靠测试工程与分层用例强制。
建议把这三条做成守卫规则（或至少在 GS004 里提升为 error），否则新会话仍可能靠“记得”而不是机器门禁。

---

## 5. 打击感 / Shader 扩展的顺畅度

### 5.1 已有能力

| 能力 | 状态 | 证据 |
|---|---|---|
| 固定步 + 视图插值 | ✅ | `scripts/host/FixedFramePipeline.cs:186-214`、`scripts/host/bridge/TransformBridge.cs:116-163` |
| 击退 | ✅ 完整 | `scripts/combat/IncomingDamageSystem.cs:121-170`（写 Velocity，受击方乘抗性） |
| 受击闪白**状态** | ✅ | `IncomingDamage.FlashRemaining/FlashDuration`（`DamageComponents.cs:104-107`）由 `IncomingDamageSystem.cs:103-110` 递减 |
| 镜头跟随 / 前瞻 | ✅ | `scripts/host/view/TopDownCameraRig.cs` + `scripts/core/Camera/CameraFeel.cs` |
| 事件时序 | ✅ | 帧末派发，`CombatFeedbackDirector` 自检 `afterFlush=True` |

### 5.2 缺失（全在表现侧）

| 能力 | 状态 | 证据 |
|---|---|---|
| HitStop 顿帧 | ❌ | 只有 `WorldHostOptions.cs:47-49` 的 `LogicTimeScale` 字段，两个场景都不传；且它缩放固定步累积器（`FixedFramePipeline.cs:164-165`），会**同时停逻辑**，与设计“只停表现”相反 |
| 震屏 | ❌ | 无实体、无参数（`GameViewOptions` 无 shake 字段） |
| 闪白渲染 | ❌ | 无视图读取 `FlashRemaining`，无 shader |
| 命中特效 | ❌ | `SpawnEffect` 两个宿主实现都是空函数；`ImpactSettings` 传空串（`CharacterSession.cs:523`） |
| Shader 资产 | ❌ | `shaders/` 目录不存在，全仓 0 个 `.gdshader`、0 个材质 `.tres`；ARCH §7.3 的 6 支 shader 全部“未落地” |
| 反馈订阅 | ⚠️ | `CombatFeedbackDirector` 自述“只计数、不做画面”的骨架 |

### 5.3 三个真实阻塞点

1. **数据→表现链路是断的。**
   没有 `Effects` 表；`DamageApplied` / `HitEvent` 载荷不带 `EffectId` / `HitStopMs` / `Shake`（`scripts/core/Events/CoreEvents.cs:35-66`）；
   `ImpactSettings` 恒空；`SpawnEffect` 空实现。即使配了 `fx_hit_spark`，游戏里也不会出现任何命中表现。

2. **材质模型不适合逐角色闪白。**
   角色材质是按颜色**全局共享缓存**的 `StandardMaterial3D`（`ActorViewDirector.cs:62,386-416`）。
   做闪白要先改成逐实例材质或实例 uniform——不是“增量调参”，是“先改材质策略，再写第一支 shader”。

3. **没有表现时钟。**
   插值 alpha 绑在逻辑累积器上，相机用未缩放的原始 dt（`CharacterSession.cs:848`）。
   顿帧/慢动作按设计落地需要新增 `VisualTimeScale`，并把插值/动画/相机接过去（跨 3~4 个核心文件）。

### 5.4 成本与调参闭环

- 加一个“命中闪白”约 **6~9 个文件**（Effects 表/校验器、事件载荷、订阅者、视图导演、宿主会话、新 shader + tres），**不需要改 ECS 内核**。
- 加粒子特效类似，但还要补外观资产（现有 `fx_*` 的 `VisualPack` 是 `vp_none`）。
- 调参闭环：xlsx → Python 生成器 → `data/generated/*.json` → 重启场景；**无热重载**，debug 面板只读 FPS/相机角度，无打击感参数滑杆。后期“大量调手感”会被这个循环拖慢。

---

## 6. 建议优先级

### P0（不补就不算“完整伤害链路”）

1. **T39 近战伤害**（三段时序 + 近战弧），否则一半怪物是木桩。
2. **死亡端闭环**：意图/技能加死亡门控、视图隐藏/回收、`CorpseDelay` 默认值、死亡事件消费。
3. **打通“数据→表现”**：`Effects` 表 + 事件载荷 + `SpawnEffect` 接线，先把 `fx_hit_spark` 放出来。
4. **`flags:` 伤害接进开火路径**（消掉 3 个 0 伤害预设）。

### P1（一致性 / 正确性）

5. HUD 改调 `ArmorFormula.Reduction`（一行）。
6. `Capability.Bullet` 与命中检测的 `Hurtbox` 契约对齐（或统一两条子弹生成路径的组件集合）。
7. `HitBuffer` 每个固定步结束后清空；技能子弹 `ContentSlot` 写 `-1` 哨兵。

### P2（扩展顺畅度）

8. 配 `Resist*` / `CorpseDelay` 数据，让伤害类型真正可观测。
9. 新增 `VisualTimeScale` + 打击感热调面板；角色材质改逐实例参数；再落 `hit_flash.gdshader`。
10. 清理无消费方的数据列与死代码（`CapabilityBinder` 死翻译点），或真正接线。

---

## 7. 审计方法与边界

- 只读审计；未修改任何源码，未改动 `data/excel/**`。
- 采用 4 个并行只读审计（伤害链路 / 分层 / 组合性与预设表 / 打击感扩展性）+ 主线定点复核（关键结论均回到源码 file:line 核对）。
- 构建/测试/守卫在 Windows dotnet 上执行（WSL interop），结果见 §0。
- 本报告是**快照**；`main` 后续合入新任务后，若涉及 combat / skill / actor / host / core / data，应重新审计对应条目。
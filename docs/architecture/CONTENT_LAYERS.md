# 分层内容模型：统一词条 → 四系统

> 状态: **设计定稿（2026-12-02，T143）；统一词条模型（2026-12-02，T153）** ｜ 唯一真源
> 上游：`ARCHITECTURE.md` §0 / §11。本文描述「游戏内容怎么分层」；与本文冲突的旧章节（§17 基础物件抽象、§26 能力组合）以本文为准，由 T147/T148 逐步删除旧形态。

---

## 0. 一句话

游戏内容只有两种东西：

1. **词条（Affix）**：一个原子效果，统一在一张 `progression.xlsx / Affixes` 表里。按 `ActionKind` 分两类：
   - **`ModifyStat` + `Trigger=Passive`**：对某个 `StatId` 的一个增量，例如「伤害 +20%」。由数值折叠消费。
   - **行为动作**（`SpawnProjectile` / `Heal` / `Knockback`）+ `Trigger=OnHit/OnExpire`：命中/寿终时执行，由 `AffixTriggerSystem` 消费。
2. **系统（System）**：一组**被动词条**的具名组装。系统**不定义效果**，只决定「谁、在什么时机、拿到哪些词条」。

四个系统是同一层并列的四张表：**局外人物 / 遗物 / 局内升级 / 装备**。它们之间没有继承关系，只有「引用同一批 ModifyStat 词条」这一种关系。行为词条不经过这四个系统；其数据侧宿主表 `AffixLinks` 已于 T196 删除（运行期仅为测试保留手工入口）。

> **T204 更新（2026-12-03）**：`combat.xlsx/Tags` 整表删除；`progression.xlsx/Options.Type` 与 `Rarity` 改为 `OptionType`/`Rarity` 枚举；`Affixes.Tags` 收敛为 `AmplifiesDamage` bool（原 `tag.affix_damage` 语义），`Affixes/Options.DisplayKey` 删除。

> **T203 更新（2026-12-03）**：`combat.xlsx` 的武器行是战斗数值唯一真源。`Weapons` 删 `DisplayKey/Aim/TeamLayer/InheritWeaponStats/ChainDepthLimit/ChainShrink`；`Projectiles` 只保留 `Id/ArtPack/Motion/Lifetime/Note`（伤害/弹速/穿透/半径/射程都从武器行取）；`Effects` 删 `DisplayKey`。

> **T197 更新（2026-12-03）**：`combat.xlsx / Objects` 已删除。武器/子弹/特效各自是 typed 行（`Weapons` / `Projectiles` / `Effects`），各带 `DisplayKey` 与 `ArtPack`；`Weapons.ProjectileRef` 直接指向 `Projectiles.Id`。能力位推导（`ObjectCapability` / `ObjectTagGrid` / `CapabilityBinder`）已删除，造物由 `Capability.Bullet/EffectBurst/Actor` 显式决定；Tags 表保留供 `Affixes.Tags` 与展示。

> **T196 更新（2026-12-03）**：`Relics` / `LevelUps` / `Equipments` 已合并为 `progression.xlsx / Options`（列：`Id, DisplayKey, Type, Rarity, Affixes, Weight, GrantWeaponId, Note`；`Type` 取 `tag.option_relic / tag.option_levelup / tag.option_equipment`，`Rarity` 取 Rarity 轴标签）。`AffixLinks` 表已删除（当前数据本就为空；运行期 `ContentBinder` 仍保留手工表入口供测试）。下文 §3.2–§3.4 保留为历史设计说明，字段以 `Options` 为准。

```
层 1  局外人物   遗物      局内升级    装备      宿主（T196 前为 AffixLinks）
        │         │           │         │                │
        └─────────┴─────┬─────┴─────────┘                │
                        ▼                                ▼
层 0        ModifyStat 词条 (StatId, +Value)      行为词条 (Trigger + ActionKind)
                        ▼                                ▼
层 2        数值折叠 Final = Base + Σ词条增量      AffixTriggerSystem + 动作执行器
```

**同一行只能属于一类**：`ActionKind=ModifyStat` 的行只进折叠；其余 ActionKind 的行只进触发系统。两个消费者各自按 `ActionKind` 过滤，不存在一行同时被两边消费。

---

## 1. 为什么改（现状的三条并行契约）

| 现状 | 问题 |
|---|---|
| `ObjectArchetype` 用 7 个能力位 + 4 个引用槽，一个物件可以同时是人物/武器/子弹 | 同一件事有多种写法；编辑器无法回答「这是什么」 |
| `ValueRef` 有 10 种取值来源（字面量/属性/武器属性/位矩阵/链深…） | 数值列不是数字，策划看不出填了什么；实际数据几乎全是字面量 |
| `ForgeRules` + `Recipe` 64 位配方字 + `Cluster` 簇 | 「武器射出子弹再变怪物」的组合自由，当前内容一种都没用 |
| `StatLayer` 五层，只有 Base / Growth 有数据 | 三个空层是纯预留 |
| 人物数值分散在 `Characters` / `VariantAssembly` / `StatPacks` / `SkillLoads` / `Weapons` | 改一个数值要先猜它在哪张表 |

本轮目标：**只保留「词条」这一种效果，和「四张系统表」这一层组装**；其余组合自由度删除。

---

## 2. 层 0：统一词条（`progression.xlsx / Affixes`）

| 列 | 类型 | 说明 |
|---|---|---|
| `AffixId` | string | 主键，小写下划线，全局唯一 |
| `DisplayKey` | string | 本地化 key，如 `affix.belief` |
| `ActionKind` | enum:AffixAction | `ModifyStat` = 被动属性增量；`SpawnProjectile` / `Heal` / `Knockback` = 行为动作 |
| `Trigger` | enum:AffixTrigger | `ModifyStat` 必须是 `Passive`；行为动作必须是 `OnHit` / `OnExpire` |
| `StatId` | enum | 仅 `ModifyStat` 必填，必须存在于 `Game.Core.StatId`；行为动作留空 |
| `Value` | float | `ModifyStat` 是字面量增量；`Heal` / `Knockback` 也是字面量（规则值层已在 T162 删除） |
| `Target` | string | 仅 `SpawnProjectile` 必填 → **`combat.xlsx/Projectiles.Id`**（T197 起 `Objects` 表已删除）；其余留空 |
| `ConditionTags` | string | 行为动作的逗号分隔 TagId（任一命中）；`ModifyStat` 留空 |
| `Tags` | string | **流派分类标签**：逗号分隔 TagId（如 `tag.affix_damage`）；`ModifyStat` 词条**必须至少 1 个**，行为词条可空 |
| `CooldownSeconds` | float | 行为动作 ≥0（0 = 每次）；`ModifyStat` 写 0 |
| `MaxTriggers` | int | 行为动作 ≥-1（-1 = 无限）；`ModifyStat` 写 -1 |
| `Priority` | int | 同一事件按小值先执行；默认 0 |
| `Note` | string | 人读说明 |

**契约**

1. **同一行只能属于一类**：`ModifyStat` 与行为动作互斥，靠 `ActionKind + Trigger` 的组合判定。
2. **`ModifyStat` 的 `Value` 永远是增量**，不是覆盖值。`DamageMul` 的基底是 1.0；`Value=0.2` 即 +20%。
3. **词条只有一张表**（`progression.xlsx / Affixes`）：`ModifyStat + Passive` 与行为动作（`SpawnProjectile/Heal/Knockback`，`OnHit/OnExpire`）是同一张表的另一类 `ActionKind`；**禁止另建第二张词条表**（用户 2026-12-02 裁定）。扩展列追加在这张表上，已有列保持语义不变。
4. **只有 `ModifyStat` 词条能进四个系统**（局外人物 / 遗物 / 升级 / 装备）。行为词条不能出现在 `Relics/LevelUps/Equipments.Affixes` 里。
5. **`ModifyStat` 的 `AffixId` 与 `StatId` 分离**：同一属性可以有许多词条（`belief` +0.2、`belief_ii` +0.5），它们叠加。
6. 行为动作的四个枚举成员都必须有执行分支；新增成员必须同时补 `AffixActionExecutor`（否则装配期抛异常，规则5 §3.4-D）。
7. **`Tags` 是给流派聚合用的分类标签**（与行为词条的 `ConditionTags` 语义不同：后者是运行时命中条件，前者只是归属）。
   `ModifyStat` 词条必须至少一个标签；目前只有 `tag.affix_damage`（增伤类）。运行期读 `AffixContent.Tags`，
   装备面板会把它显示在被动词条行上；后续流派规则按这些标签聚合，不必再按 StatId 猜分类。
8. **`DamageBonusMul` 是「增伤放大」**：它不直接加伤害，而是把**带 `tag.affix_damage` 的词条增量**再乘一次。
   判定是**词条级**的：`AffixContent.AmplifiesDamage`（= `Tags` 是否含 `tag.affix_damage`）随 `AffixEntry` 进入折叠；
   **旧的 StatId 白名单（`IsDamageBonusStat`）已删除**——属性本身不再决定是否被放大，未打标的 `DamageMul` 词条不会放大。
   基底 1.0；`Value=0.3` 即「增伤类效果 +30%」：打标增量 0.2 → `1.0 + 0.2 × 1.3 = 1.26`。
   只放大**词条增量**、不放大 Base；放大器自身（`DamageBonusMul`）不放大自己；没有放大词条时折叠行为逐字节不变。

**示例**

| AffixId | ActionKind | Trigger | StatId | Value | Target | Tags |
|---|---|---|---|---|---|---|
| `affix_belief` | `ModifyStat` | `Passive` | `DamageMul` | 0.2 | — | `tag.affix_damage` |
| `affix_belief_ii` | `ModifyStat` | `Passive` | `DamageMul` | 0.5 | — | `tag.affix_damage` |
| `affix_damage_amp` | `ModifyStat` | `Passive` | `DamageBonusMul` | 0.3 | — | `tag.affix_damage` |
| `affix_hit_heal_5` | `Heal` | `OnHit` | — | 5 | — | — |
| `affix_expire_spawn_bolt` | `SpawnProjectile` | `OnExpire` | — | 0 | `proj_bullet_102` | — |

### 2.0 Luck / LuckMul 的语义与「武器沿用人物词条」（T222）

- `StatId.Luck` = 幸运一击概率，**百分数**（`3` = 3%），运行期 `clamp(Luck × 0.01, 0, 1)`。
- `StatId.LuckMul` = 幸运一击的伤害倍率，基底 `1.0`，**>1 才加伤**（≤1 或非有限值按 `1` 处理）。
- 同一套参数同时适用于远程、近战与派生子弹：开火/挥击时掷一次，随伤害快照 `DamageProfile.Lucky` 一路传到 `DamageApplied.IsLucky`，结算阶段不重掷。
- **「武器沿用人物词条」的复用方向已经成立**：武器行只提供 `BaseDamage / ProjectileSpeed / Range / FireInterval`，伤害、暴击、击退、幸运全部在开火时从**射手的数值视图**读取；该视图 = `Base + Growth + 词条折叠`。所以给人物加一条 `ModifyStat / Passive / StatId=Luck` 的词条，武器/近战/派生子弹**自动享有**，C# 0 行改动。
- 证据：`tests/Combat/LuckyStrikeTests.cs` 用 `CombatChainRig` + `AffixFold` 把 Luck 抬到 100 / 降到 0，断言 `DamageProfile.Lucky` 与 `Amount` 跟着变（武器行数据一个字没改）。

---

## 2.1 行为词条的宿主：`progression.xlsx / AffixLinks`（T196 已删除）

> **历史说明（T196，2026-12-03）**：`AffixLinks` 表已删除，原列
> `OwnerKind / OwnerId / Slot / AffixId / Note` 不再存在。运行期 `ContentBinder` 仅为测试保留
> 手工表入口；数据侧不再有行为词条挂宿主的位置。被动词条仍由 `Actors.Affixes` /
> `Options.Affixes` / `Weapons.Affixes` 以逗号列表引用。

---

## 3. 层 1：四个系统

### 3.1 局外人物（复用 `characters.xlsx / VariantAssembly`）

不新增人物表。局外人物 = 现有的可玩人物行，**新增两列**：

| 新列 | 类型 | 说明 |
|---|---|---|
| `Affixes` | 逗号分隔 `AffixId` | 该人物常驻的被动词条（「携带技能·信念」就是这里的一组） |
| `StartingEquipment` | `Options.Id`（T196 前为 `Equipments.Id`） | 出生时装备的武器；空 = 空手，不能攻击 |

现有列继续生效：`BasePackage`（绝对基础数值）、`GrowthPackage`（成长）、`SkillLoadout`（主动技能五槽）、`VisualPack`、`CameraPack`、`InputPack`。

- **影响基础数值** = `BasePackage` 的绝对值 + `Affixes` 的增量。
- **调整携带技能** = `Affixes` 管被动，`SkillLoadout` 管主动；两者都只是「引用词条/技能行」，人物行不写效果。
- `VariantAssembly.Weapon` 在 T145 被 `StartingEquipment` 取代后删除。

### 3.2 遗物（`progression.xlsx / Relics`，T196 起为 `Options.Type=tag.option_relic`）

| 列 | 类型 | 说明 |
|---|---|---|
| `Id` | string | 主键 |
| `DisplayKey` | string | 本地化 key |
| `Affixes` | 逗号分隔 `AffixId` | 持有即生效 |
| `Note` | string | 人读说明 |

### 3.3 局内升级（`progression.xlsx / LevelUps`，T196 起为 `Options.Type=tag.option_levelup`）

| 列 | 类型 | 说明 |
|---|---|---|
| `Id` | string | 主键 |
| `DisplayKey` | string | 本地化 key |
| `Affixes` | 逗号分隔 `AffixId` | 选中后永久累计 |
| `Weight` | float | 随机抽取权重，必须 > 0 |
| `Note` | string | 人读说明 |

### 3.4 装备（`progression.xlsx / Equipments`，T196 起为 `Options.Type=tag.option_equipment`，列名 `GrantWeaponId`）

| 列 | 类型 | 说明 |
|---|---|---|
| `Id` | string | 主键 |
| `DisplayKey` | string | 本地化 key |
| `WeaponId` | `combat.xlsx / Weapons.Id` | 攻击手段的唯一来源 |
| `Affixes` | 逗号分隔 `AffixId` | 穿戴即生效（「AK47 词条·信念」就是这里） |
| `Note` | string | 人读说明 |

**装备门控**：没有 `StartingEquipment` / 没有穿戴装备时，主攻击技能不产出子弹。装备是攻击的唯一入口；`SkillLoads.WeaponId` 在 T208 随「技能 = 词条 + 视觉」删除，技能行只剩 `LoadoutId/Slot/SkillId/CooldownSeconds`，武器由实体 `WeaponState.ContractSlot` 提供。

### 3.5 示例数据（用户给定，T144 落地）

| 系统 | Id | 组装 |
|---|---|---|
| 局外人物 | `first_hero`（初代勇者） | `Affixes=affix_belief` |
| 遗物 | `relic_belief`（信念） | `Affixes=affix_belief` |
| 局内升级 | `levelup_belief_ii`（信念 II） | `Affixes=affix_belief_ii` |
| 装备 | `equip_ak47`（AK47） | `WeaponId=ak47`，`Affixes=affix_belief` |

---

## 4. 层 2：运行时折叠

```
Final[stat] = Base[stat] + Σ(所有激活词条的 Value)

# 带 AmplifiesDamage=true 的「增伤类」词条额外过一层放大：
Final[stat] = Base[stat] + Σ(未打标 Value) + Σ(打标 Value) × (1 + Σ DamageBonusMul 词条 Value)
```

**只放大带标记的词条增量**：Base 是「这个属性本来是多少」，不应被「增伤 +30%」改写；属性本身也不再是判据
——是否放大由 `Affixes.AmplifiesDamage` 决定（T204 删除 Tags 后这里是唯一分类入口），
所以同一属性上「打标」与「未打标」的增量可以共存、分别处理。

### 4.1 两源叠加（T238）

同一个词条 id 可以同时来自人物常驻、装备、遗物、升级、武器行。**跨来源不去重**：
`ProgressionRunState.CollectAffixIds` 只在**同一来源列表内**去重，四类来源各保留一份，
最终 `Σ Value` 全部叠加（`first_hero` 的人物信念 +0.2 与 `equip_ak47` 的信念 +0.2 → `DamageMul=1.4`，
打开装备面板触发重算后仍是 1.4，不会回退 1.2）。武器行 `Affixes` 同样不与人物词条集合去重。

两条派生规则：

- **HpMax 必须回写真实生命**：`StatSnapshotTable.Rebuild` 每次算完视图后，
  用 `HealthMaxSync.Apply` 把 `view.Get(HpMax) × StatScale.HpMul` 写回 `Health.Max`，
  当前值按同一增量平移并 clamp 到 `[0, Max]`——否则词条只在 HUD 上加血、真实血量不变。
- **移速只有一个口径**：`MoveSpeedComposition.Compose(基础 MoveSpeed, StatScale.SpeedMul, StatId.MoveSpeedMul)`，
  走路 / 冲刺 / HUD 三处必须调同一个函数；任何一处只读 `MoveSpeed` 都会产生「显示与实际不一致」。
- **武器属性是第三层（T241/T242）**：`combat.xlsx/Weapons.BasePackage` 指向人物侧的 `StatPacks` 包（Growth 差量）。
  出生武器在 `BindStats`、换枪/卸下在 `ReapplyPlayerProgression`，由 `WeaponStatEntries.Append`
  把该包每行转成 `AffixEntry` 追加进同一个词条容器。最终 =
  **人物 Base/Growth + 词条 + 武器属性包**，全部叠加；卸下武器后这一层随之消失。
  编辑器武器页的「基础数值」与人物页是同一套 StatId 组件（护甲/暴击/伤害/生命/移速…），各有各的值。

- 复用现有 `StatPackageRepository` 的加法折叠：Base 是绝对值，其余来源全部是增量。
- 四个来源只是「往同一个词条栈里追加」：

| 来源 | 何时进入栈 | 何时离开栈 |
|---|---|---|
| 局外人物 `Affixes` | 出生装配 | 不离开 |
| 局内升级 | 选中升级时 | 本局结束 |
| 遗物 | 获得时 | 本局结束（或丢失） |
| 装备 `Affixes` | 穿戴时 | 卸下时 |

- 运行期只有**一个词条容器**，不为四个系统各建一个：本轮落在 `StatSnapshotTable` 的 per-entity 列表（`List<AffixEntry>`），授予时重算一次视图。**不新增 ECS 组件、不做原型迁移**；等词条需要进存档或数量级上升时再升级为 `unmanaged` 组件。
- 数值变化时重算一次，不在每帧求值。

---

## 5. 数据文件布局

| 文件 | 表 | 职责 |
|---|---|---|
| `data/excel/characters.xlsx` | Actors / StatPacks / **Skills** / SkillLoads / CameraPacks | 人物与怪物（Actor）、**技能（= 动作 + 词条 + 视觉）**、技能包装配（Loadout）、人物侧数值与表现 |
| `data/excel/combat.xlsx` | Weapons / Projectiles / Effects / StatPacks / ArtPacks（T148 后不再有 Objects / Tags / Recipe） | 武器、子弹、特效，外观包唯一来源。**T244 起武器行带投送专属参数**（`PelletsPerShot/SpreadDegrees/ScatteredPellets/PierceCount/BounceCount`，只有 `Delivery=Projectile` 才填） |
| **`data/excel/progression.xlsx`** | **Affixes / Options** | 统一词条（被动 + 行为）与可选奖励（遗物/升级/装备三类，按 `Type` 区分） |
| `data/excel/l10n.xlsx` | 本地化 | 名字真源 |

生成物：`data/generated/{characters,combat,progression}.json`，由 `tools/data_pipeline/gen_content_json.py` 统一生成，**禁止手改**。

---

## 6. 预设编辑器映射

编辑器的页签 = 本文的层：

| 页签 | 来源表 |
|---|---|
| 人物 | `characters.xlsx / VariantAssembly`（+ 其 Characters 行） |
| 怪物 | `characters.xlsx / Characters`（Kind=Monster…） |
| 武器 | `combat.xlsx / Weapons` |
| 子弹 | `combat.xlsx / Projectiles` |
| **词条** | `progression.xlsx / Affixes` |
| **可选奖励** | `progression.xlsx / Options`（按 Type 分遗物/升级/装备） |
| 高级模式 | 原始 sheet 视图（保留全部列） |

词条页必须能回答两个问题：这个效果加在哪个属性上（`StatId` 中文 + 悬浮当前值），加多少（`Value` 直接是百分比/数值）。

---

## 7. 删除清单（用户裁定「全砍」）

| 删除对象 | 替代 | 落地任务 |
|---|---|---|
| `ValueRef` / `ValueSet` / `ValueSource` / `ValueResolver` / `ValueRefParser` | 数值列回归 `float` | T147 |
| `ObjectCapability` 7 个能力位 + `CapabilityBinder` | 类型化表：人物/怪物、武器、子弹、特效各一张。**保留运行期的 `Capability` 枚举与 `CapabilityAssembler`**——它们是 ECS 装配路径，与数据侧能力位无关 | T148 |
| `Objects` 通用表、4 个引用槽（Weapon/Projectile/Actor/Effect）的「任意指向」 | 各表自带 `VisualPack` / `Radius` / `Height`，列引用带类型。**`Objects` 的 actor 行要合入 `characters.xlsx/Characters`（该表当前缺这三列）；`goblin_shaman`/`slime_402` 只存在于 Objects，必须补进 Characters** | T148 |
| `ForgeRules` / `ForgeCandidate` / `ContentRegistry` 熔炉路径 | 直接引用，不做随机替换 | T148 |
| `Recipe` 64 位配方字 / `Tags.BitMask` / `ObjectBitMatrix` | 删除 | T148 |
| `Cluster` / `ClusterWeight` / `IsAdaptive` / `IsAuthoritative` | 删除 | T148 |
| `StatLayer` 的 `Equipment` / `Buff` / `Temporary` 三个空层 | 词条栈 | T148 |
| `VariantAssembly.Weapon` / `SkillLoads.WeaponId` | `Equipments` 是攻击唯一入口 | T145 |

**保留**：`ArtPacks`（外观包，唯一真源在 combat）、`CameraPacks`、`StatPacks`（Base/Growth）。`Tags` 与 `InputPacks` 已在 T204/T209 删除。

---

## 8. 迁移顺序

| 任务 | 内容 | 判据 |
|---|---|---|
| T143 | 本文 + 看板 + `AGENTS.md` 登记 | 文档存在、链接可达、守卫 0 |
| T144 | `progression.xlsx` 四表 + 校验 + 生成物 + C# 索引 | 校验 exit 0、生成物含四表、示例 4 条可加载 |
| T145 | `AffixStack` + 折叠 + 装备门控 | 单测：1.0 → 1.2 → 1.7；空手不能攻击 |
| T146 | 编辑器四个新页签 | headless DOM 断言 + 改词条保存生效 |
| T147 | 砍 `ValueRef` → `float` | 全仓零命中、测试全绿 |
| T148 | 砍能力位/熔炉 → 类型化表 | `Objects` 消失、探针全绿 |
| T149 | 文档 + 发布 + 人验 | `[publish] ok …` + 人验回填 |

每一步都必须保持 `dotnet build` 0 错、`dotnet test` 全绿、架构守卫 0 error；**删除类任务不允许带红合并**。

---

## 9. 明确不做（本轮）

- 行为词条的**动作扩展**（弹射 / 爆炸 / 中毒 / 击飞）与**持续时间类效果**。首批只实现 `SpawnProjectile` / `Heal` / `Knockback` / `ModifyStat`（T130；`SpawnActor` 已随 T197 删除）；新增成员必须同时补执行分支。
- 行为词条挂在**角色或技能**宿主上：T196 删除 `AffixLinks` 之前只收 `Projectile` / `Weapon`；T208 曾给 `AffixOwnerKind` 加 `Skill`，**T221 已删除该成员**：技能动作不再是词条：换弹/射击/冲刺/切枪由 `characters.xlsx/Skills.Action` 表达，技能词条只收 `Trigger=OnCast` 的行为词条（`SpawnProjectile/Heal/Knockback`）。
- 遗物/升级的**抽取 UI、掉落、背包、存档**。本轮只到「数据 + 运行时折叠 + 探针/单测」。
- **多装备槽**。先只有 `StartingEquipment` 一个武器槽。
- 人物/怪物与 `VariantAssembly` 的合表。留到 T148 一并评估。
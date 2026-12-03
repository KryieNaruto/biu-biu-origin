# 数据管线（tools/data_pipeline）· 策划改表手册

> **一句话**：这个目录是「Excel → 校验 → 生成物」的构建期工具。**你只需要改 `data/excel/*.xlsx`**，
> 改完跑一次校验和生成，绿了就提交；红了一条一条照着报错改。

| 文件 | 作用 |
|---|---|
| `gen_combat_xlsx.py` | 生成 `data/excel/combat.xlsx`（武器 / 子弹 / 特效 / 外观包） |
| `gen_characters_xlsx.py` | 生成 `data/excel/characters.xlsx`（角色 / 数值包 / 技能包 / 镜头包） |
| `gen_progression_xlsx.py` | 生成 `data/excel/progression.xlsx`（词条 / 遗物·升级·装备） |
| `gen_content_json.py` | ★ **生成 `data/generated/*.json`**（运行期唯一内容入口），见 §7 |
| `validate_content_xlsx.py` | ★ **构建期校验器**：所有 xlsx 全表校验，失败则中断构建 |
| `gen_codex.py` | 生成 `docs/codex/index.html` 图鉴（数值快速预览），见 §6 |

> ⚠️ **`.xlsx` 生成出来以后就是唯一真源**。之后请**直接改 Excel**，不要再跑生成器覆盖
> （生成器只负责「第一次就把表头建对」；重跑会把你手改的内容冲掉）。若确需调整表头列，
> 改生成器里 `COLUMNS` 的同一行，再重跑，然后把数据补回去。

---

## 1. 怎么跑（必须用 DSH 自带 Python）

系统自带的 Python **没有 openpyxl**，会直接报 `ModuleNotFoundError`。请用：

```powershell
# 项目根目录下
$py = "E:\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe"

# ① 校验（改完表必跑）
& $py -B tools\data_pipeline\validate_content_xlsx.py

# ② 生成运行期 JSON（改完表必跑）
& $py -B tools\data_pipeline\gen_content_json.py

# ③ 重新生成表（只在需要重建表头时跑，会覆盖手改内容！）
& $py -B tools\data_pipeline\gen_combat_xlsx.py
& $py -B tools\data_pipeline\gen_characters_xlsx.py
& $py -B tools\data_pipeline\gen_progression_xlsx.py
```

- 校验通过：只打印**一行** `OK: <n> 项检查通过`，退出码 0。
- 校验失败：打印**全部**中文错误，退出码 1。错误格式：

```text
[错误] combat.xlsx/Weapons 第6行F列（rifle_202.BaseDamage）: 数值「-5」超出合理范围 [0, 100000] 点
```

读法：**源文件 / Sheet 第几行 第几列（哪一行的哪个 Id.哪个字段）: 为什么错、该怎么写**。
`第6行` 是 **Excel 里的真实行号**（含上面 4 行表头 + 1 行 `#data`），直接在 Excel 里跳到那一格即可。

`gen_content_json.py --check` 只确认生成物有没有跟上表（不写盘，不同步则退出码 1）：

```powershell
& $py -B tools\data_pipeline\gen_content_json.py --check
```

---

## 2. 表结构约定（每张 Sheet 都一样）

```text
第 1 行  字段名（CamelCase，= C# 属性名）
第 2 行  类型（string / int / float / bool / enum:Xxx）
第 3 行  中文名（编辑器里给人看）
第 4 行  备注（取值域 / 外键说明）
第 5 行  #data          ← 数据起始标记，A 列写 #data，其余列必须空
第 6 行  第一条数据
```

硬规则（违反 = 校验失败）：

1. **Sheet 名 = 表名**。不要新增、不要改名、不要删 Sheet。
2. **不能有合并单元格**，不能插入/删除/移动列（列集合与顺序由生成器 + 校验器定死；要加列必须同时改生成器与 C# 表读取）。
3. **Id 必须在第 1 列**，全局稳定：小写字母开头，只能有小写字母/数字/下划线/点号（如 `rifle_202`、`proj_bullet_102`）。
4. **空 ≠ 0**。数值列留空 = 未配置，需要「没有效果」时显式写 `0`。
5. 以 `#` 开头的行会被当注释跳过；整行为空的行会被跳过（但请直接删除，别留空行）。

---

## 3. `combat.xlsx` —— 四张内容表 + `_Meta`（SchemaVersion = 10）

### 3.1 `Weapons` —— 武器契约（13 列）

| 列 | 类型 | 含义 |
|---|---|---|
| `Id` | string | 武器 id，本表唯一 |
| `Trigger` | enum `WeaponTrigger` | `Auto` / `Semi` / `Charge` / `Hold` / `Triggered` / `Manual` |
| `Delivery` | enum `WeaponDelivery` | `Projectile` / `Melee` |
| `DamageType` | enum `DamageType` | `None` / `Kinetic` / `Energy` / `Fire` |
| `Rarity` | enum `Rarity` | `None` / `Common` / `Uncommon` / `Rare` / `Legendary` |
| `BaseDamage` | float | 基础伤害 |
| `FireInterval` | float | 射击间隔（秒，> 0） |
| `ProjectileSpeed` | float | 弹速（米/秒） |
| `Range` | float | 射程（米） |
| `ProjectileRef` | string | 指向 `Projectiles.Id`；`Delivery=Projectile` 时必填 |
| `ArtPack` | string | 指向 `ArtPacks.Id`，武器模型/缩放的唯一来源，必填 |
| `Affixes` | string | 逗号分隔的 `AffixId`；只允许 `ModifyStat` 词条，空 = 无 |
| `Note` | string | 人读说明 |

> T211 起武器不再有 `ObjectId` / `EffectRef` / `ImpactEffect` / `SpreadDeg` / `PelletsPerShot` /
> `WindupTime` / `ActiveTime` / `RecoveryTime` / `Knockback` 等列；命中特效由 `ArtPacks.HitVisual` 决定。

### 3.2 `Projectiles` —— 子弹契约（5 列）

| 列 | 类型 | 含义 |
|---|---|---|
| `Id` | string | 子弹 id，本表唯一 |
| `Motion` | enum `ProjectileMotion` | `Straight` / `Wave` / `Boomerang` / `Orbit` / `Spiral` / `Anchor` |
| `Radius` | float | 碰撞半径（米，> 0） |
| `ArtPack` | string | 指向 `ArtPacks.Id`，子弹模型/缩放的唯一来源，必填 |
| `Note` | string | 人读说明 |

> T211 起子弹不再有 `Lifetime` / `Damage` / `Pierce` / `HitPolicy` / `Bounce*` / `Area*` 等列；
> 存活与命中行为由运行期按弹体能力结算。

### 3.3 `Effects` —— 命中/销毁特效契约（4 列）

| 列 | 类型 | 含义 |
|---|---|---|
| `Id` | string | 特效 id，本表唯一；被 `ArtPacks.HitVisual` / `DeathVisual` 引用 |
| `ArtPack` | string | 指向 `ArtPacks.Id`；纯表现特效可指向 `vp_none` |
| `Lifetime` | float | 存活时长（秒，> 0） |
| `Note` | string | 人读说明 |

> T211 起删除 `HitStopMs` / `ShakeIntensity`：顿帧与震屏不再由数据表配置。

### 3.4 `ArtPacks` —— 外观包（7 列）

| 列 | 类型 | 含义 |
|---|---|---|
| `Id` | string | 外观包 id，本表唯一 |
| `ModelPath` | string | 项目资源路径；**空 = 暂用白模**（`vp_none` = 永远不要模型） |
| `Scale` | float | 缩放，> 0 |
| `AnimClips` | string | `state=clip` 逗号分隔（idle/walk/run/attack/hurt/dead）；空 = 按状态同名匹配 |
| `HitVisual` | string | 命中特效，指向 `Effects.Id`；空 = 无 |
| `DeathVisual` | string | 销毁/死亡特效，指向 `Effects.Id`；空 = 无 |
| `Note` | string | 人读说明 |

> T211 起删除 `TintHex`（染色统一由模型/材质负责）。

---

## 4. `characters.xlsx` —— 四张表 + `_Meta`（SchemaVersion = 11）

### 4.1 `Actors` —— 角色定义 + 装配（一张表）

列：`Id`、`DisplayKey`、`DisplayName`、`VariantTag`、`Group`、`Kind`（`ActorKind`）、
`DefaultTeam`（`TeamId`）、`Control`（`ControlScheme`）、`Modules`、`BasePackage`、
`GrowthPackage`、`SkillLoadout`、`Weapon`、`VisualPack`、`CameraPack`、`Affixes`、
`StartingEquipment`、`HitRadius`、`HitHeight`、`Note`。

外键：

| 列 | 指向 |
|---|---|
| `BasePackage` / `GrowthPackage` | `characters.xlsx/StatPacks.PackId` |
| `SkillLoadout` | `characters.xlsx/SkillLoads.LoadoutId` |
| `Weapon` | `combat.xlsx/Weapons.Id` |
| `VisualPack` | `combat.xlsx/ArtPacks.Id` |
| `CameraPack` | `characters.xlsx/CameraPacks.Id` |
| `Affixes` | `progression.xlsx/Affixes.AffixId`（逗号分隔） |
| `StartingEquipment` | `progression.xlsx/Options.Id`（Type=Equipment） |

### 4.2 `StatPacks` —— 数值包（4 列）

| 列 | 类型 | 含义 |
|---|---|---|
| `PackId` | string | 数值包 id；同 `PackId` 多行 = 同一个包的多条属性 |
| `Layer` | enum `StatLayer` | `Base`（绝对值）/ `Growth`（差量） |
| `StatId` | enum `StatId` | 必须是 §5 的 15 项之一 |
| `Value` | float | 数值；倍率型默认 `1.0` |

### 4.3 `SkillLoads` —— 技能包（7 列）

列：`LoadoutId`、`Slot`（`SkillSlot`）、`SkillId`（int，0 = 留空）、`CooldownSeconds`、
`Kind`（`SkillKind`：`data` / `fire_projectile` / `dash` / `weapon_swap`）、`WeaponId`（指向 `combat.xlsx/Weapons.Id`）、`Note`。

> T212 起无 `ManaCost` 列；技能消耗法力已删除。

### 4.4 `CameraPacks` —— 镜头包（5 列）

列：`Id`、`Distance`、`FollowRatePerSecond`、`LookAheadRatio`、`LookAheadMaxMeters`。

---

## 5. `progression.xlsx` —— 两张表 + `_Meta`（SchemaVersion = 4）

### 5.1 `Affixes` —— 词条（12 列）

列：`AffixId`、`ActionKind`（`AffixAction`）、`Trigger`（`AffixTrigger`）、`StatId`（`StatId`）、
`Value`、`Target`、`ConditionTags`、`AmplifiesDamage`、`CooldownSeconds`、`MaxTriggers`、`Priority`、`Note`。

- `ActionKind` 只有 4 个现行成员：`SpawnProjectile` / `Heal` / `Knockback` / `ModifyStat`。
- `ModifyStat` 必须是 `Trigger=Passive`，`StatId` 必填，`Value` 为字面量增量。
- `SpawnProjectile` 的 `Target` 指向 **`combat.xlsx/Projectiles.Id`**（T197 起 `Objects` 表已删除）。
- `ConditionTags` 列保留，但 T204 起标签表已删除，该列应留空。
- **`AffixLinks` 表已删除**（T196）：词条通过 `Actors.Affixes` / `Options.Affixes` / `Weapons.Affixes` 直接挂到宿主上。

### 5.2 `Options` —— 可选奖励（7 列）

列：`Id`、`Type`（`OptionType`：`Relic` / `LevelUp` / `Equipment`）、`Rarity`（`Rarity`）、
`Affixes`（逗号分隔 `AffixId`）、`Weight`（仅 `LevelUp` 必填）、
`GrantWeaponId`（仅 `Equipment` 必填，指向 `combat.xlsx/Weapons.Id`）、`Note`。

---

## 6. StatId —— 现行 15 项

| StatId | 数值 | 含义 |
|---|---:|---|
| `HpMax` | 2 | 最大生命 |
| `HurtInvulnTime` | 8 | 受击无敌时间 |
| `MoveSpeed` | 100 | 移动速度 |
| `MoveSpeedMul` | 101 | 移速倍率 |
| `Damage` | 200 | 伤害 |
| `DamageMul` | 201 | 伤害倍率 |
| `CritChance` | 202 | 暴击率 |
| `CritMultiplier` | 203 | 暴击倍率 |
| `Armor` | 1003 | 护甲 |
| `ArmorK` | 1004 | 护甲软化常数 k |
| `Luck` | 1012 | 幸运 |
| `LuckMul` | 1015 | 幸运倍率 |
| `KnockbackResist` | 1061 | 击退抵抗 |
| `DamageBonusMul` | 1068 | 增伤放大倍率 |
| `KnockbackPower` | 1069 | 击退强度 |

> 真源是 `scripts/core/StatId.cs`。校验器启动时直接解析该文件，**不手抄清单**；
> 新增 StatId 要落在 `StatIdRanges.AppendStart`（1000）之上，已删号段永久不复用。

---

## 7. `data/generated/*.json` —— Excel 的派生物

> **一句话**：`data/excel/*.xlsx` 是**唯一真源**，`data/generated/*.json` 是从它派生的、
> 运行期唯一读的东西。**永远不要手改 `data/generated/`**（红线 6）。完整决策见
> [ARCHITECTURE §4.10](../../docs/architecture/ARCHITECTURE.md)。

### 7.1 什么时候要跑

```powershell
$py = "E:\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe"

# 改完表以后（生成运行期要用的 JSON）
& $py -B tools\data_pipeline\gen_content_json.py

# 只想确认生成物有没有跟上表（不写盘，不同步则退出码 1）
& $py -B tools\data_pipeline\gen_content_json.py --check
```

`data/generated/` 不入 git，所以刚 clone / 刚切分支要跑一次生成器；否则游戏起不来，
`GeneratedContentSet.Load` 会直接抛中文异常并告诉你跑哪条命令（不会拿空表假装启动）。

### 7.2 生成物长什么样

```json
{
  "schemaVersion": 10,
  "formatVersion": 1,
  "sourceFile": "data/excel/combat.xlsx",
  "generator": "tools/data_pipeline/gen_content_json.py",
  "sheets": {
    "Weapons": { "columns": ["Id", "..."], "rows": [{ "Id": "rifle_202", "...": "..." }] },
    "...": {}
  }
}
```

- **值原样搬运**：不做类型转换；转换是 C# 加载器的事。
- **稳定**：行按全列字典序、浮点最短往返、UTF-8 无 BOM、LF；同一份 xlsx 重跑逐字节相同。
- **表名作用域 = 工作簿**：查询用 `GeneratedContentSet.RequireSheet("combat", "Weapons")` 这种两段式。

---

## 8. 校验器都查什么

`validate_content_xlsx.py` 对每张表逐项检查，全部错误收集完再退出：

- **结构**：Sheet 集合、4 行表头、`#data` 标记行、列集合与顺序、Id 格式与唯一性、合并单元格。
- **类型**：`string` / `int` / `float` / `bool` / `enum:Xxx` 逐格解析。
- **枚举**：成员必须在 `ENUMS` 声明集内；`StatId` 直接对照 `StatId.cs`。
- **外键**：`ProjectileRef` / `ArtPack` / `HitVisual` / `DeathVisual` / `BasePackage` 等引用必须闭合。
- **数值范围**：`FireInterval`、`BaseDamage`、`ProjectileSpeed`、`Range`、`Lifetime` 做合理区间检查。
- **表间约束**：`Weapons.Delivery=Projectile` 必须有 `ProjectileRef`；`Options` 按 `Type` 检查 `Weight` / `GrantWeaponId`；`StatPacks` 同一包允许跨层但禁止同 `(PackId, Layer, StatId)` 重复。
- **死列/死表**：声明了列却没有任何运行期读取方、或枚举成员没有实现，都会被点名（红线 13/14）。

改表时只需记住：**报错会告诉你文件 / Sheet / Excel 真实行号 / 列字母 / Id.字段 / 期望值**。

---

## 9. 图鉴（`gen_codex.py`）

```powershell
python tools/data_pipeline/gen_codex.py      # → docs/codex/index.html，浏览器直接打开
```

直读三份 xlsx，展示人物 / 怪物 / 武器 / 子弹 / 特效的现行字段（生命 `HpMax`、护甲、移速、
暴击、武器伤害/弹速/射程/冷却、子弹半径、特效存活等），改表后重跑即可，不需要开引擎。

### 9.1 中文名：`l10n.xlsx`（名字的唯一真源）

| Key 形态 | 例子 | 谁在用 |
|---|---|---|
| `actor.*` / `item.*` / `proj.*` / `fx.*` | `actor.slime_401`、`item.rifle_202` | `Actors.DisplayKey`、`Weapons.Id` |
| 裸枚举名 | `Pierce`、`Kinetic`、`Semi` | 表里的枚举单元格 |

**加任何新内容（人物/怪物/武器/子弹/特效）时，必须同步加一行中文名。**
忘了不会崩，但校验器和 `gen_codex.py` 都会提醒。

> ⚠️ `gen_l10n_xlsx.py` 只在首次生成骨架时用一次，之后手工维护 `l10n.xlsx`；
> 重跑会覆盖手改内容（同 `combat.xlsx` 的规矩）。

---

## 10. 填表时的几个坑

| 坑 | 症状 | 正解 |
|---|---|---|
| 追加行不写主键列 | 校验器报一片「Id 不能为空」 | 主键列必须显式填 |
| 同 `PackId` 同层同 `StatId` 重复 | 校验器报重复行 | 合并成一行 |
| 数值列留空 | 「不能为空」 | 没有效果写 `0` |
| 只改 xlsx 不跑生成器 | 游戏里数值没变 | 跑 `gen_content_json.py` |
| 只改 xlsx 不改 C# 读取 | 死数据列检查点名 | 加列必须同时接消费方 |
| 武器 `Delivery=Projectile` 但 `ProjectileRef` 空 | 外键校验失败 | 补一个 `Projectiles.Id` |
| `Affixes.Target` 指向 `Objects` | 外键找不到 | 改指 `Projectiles.Id`（`Objects` 表已删除） |
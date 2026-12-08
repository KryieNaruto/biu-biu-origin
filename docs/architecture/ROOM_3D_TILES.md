# 3D 房间铺砖（Tile）设计

> **2026-12-06 失效提示**：本文描述的旧铺砖链路已删除——`TileLayoutBuilder`/`TileLayout`/`TilePlacement` 随 T251 删除，`TileSceneRenderer`/`DungeonTileView` 随 T249 删除。当前运行期只剩 `MapTileSpawnSystem` → `TileBatchView` / `PropBatchView`；`TileCatalog`/`TileCatalogParser`/`TileCatalogLoader` 仍在使用。以下内容仅作历史设计记录。


> 状态：**设计定稿；运行期已改走 ECS（2026-11-30）** ｜ 建立 2026-11-10
> 上游：`ARCHITECTURE.md` §14（房间/地牢）｜ 本文是它的下游「表现层」章节
>
> **2026-11-30 订正**：运行期 3D 铺砖已改为 **ECS 驱动**——`DungeonMap` 逐格变成
> `<MapCell, Transform3>` 实体，`TileBatchView` 只读实体画彩色方块，见 `ARCHITECTURE.md` §32。
> 本文的 `TileLayout` / `TileCatalog` / `config/tile_catalog.json` 路径**仍存在、仍有单测**，
> 但**没有场景使用它**；它保留为「以后要用真模型铺砖」的候选实现。新功能不要再接这条线。

---

## 0. 一句话

把已有的 2D 字符网格 `DungeonMap` 按格翻译成 3D 模型阵列，**"哪块长什么样"全部在局外的 JSON 表里**，
策划改表重启即可换风格；代码层只负责"查表 + 铺位置"。

---

## 1. 为什么需要这一层（现状缺口）

`DungeonLayout` 目前投影出**两条互不相通的支线**：

| 支线 | 产物 | 粒度 | 谁在用 |
|---|---|---|---|
| 2D | `DungeonMap`（`Kind[]`/`RoomSalt[]`/`DoorSlot[]`/`Props[]`） | **逐格** | 2D 调试面板、连通性体检 |
| 3D | `DungeonRoomView`（`MeshFromBoxes` 合并盒体） | **整间房** | 游戏主场景 |

**3D 侧不读 2D 网格**——它直接按房间矩形画墙和地面板。所以：

- "按格铺模型"这件事**在 3D 侧从未存在过**；
- 换风格要改 C#，策划无法自己动手；
- 2D 验过的连通性（门/走廊/障碍）与 3D 看到的不是一个东西，存在漂移风险。

本层补上这条缺失的边：**`DungeonMap` → 3D 铺砖**。

```text
DungeonLayout ──┬─→ DungeonMapBuilder ─→ DungeonMap（逐格） ─→ 【本层】TileLayout ─→ 3D 实例阵列
                └─→ DungeonSceneBuilder ─→ DungeonRoomView（整间房，存量保留）
```

---

## 2. 尺度：归一化的是**人物**，不是场景（用户定稿）

> 用户原话：「我人物模型大小不一，需要归一的是人物模型大小，而非场景。需要将这个抽象成配置，
> 即一格多少米 / 人物多高。方便统一的基数参考。」

这是本设计最重要的一条。**场景是参照系，人物向场景对齐**。

### 2.1 两个基数

| 基数 | 含义 | 默认 |
|---|---|---|
| `MetersPerCell` | 一格多少米（世界尺度基准） | 待定，见 §2.3 |
| `HumanHeightMeters` | "标准人"多高（人物归一化目标） | 待定，见 §2.3 |

派生：

```text
CellPerHumanHeight = MetersPerCell / HumanHeightMeters
```

即"一格等于几个人的高度"——这个比值才是判断视觉和谐的**无量纲指标**，
它不受单位制影响，改 MeterPerCell 时只需看它是否仍在合理区间。

### 2.2 人物模型归一化（不在本层实现，但本层定义口径）

任一人物 `.glb` 载入后，按其包围盒高度 `rawHeight` 求缩放：

```text
actorScale = HumanHeightMeters / rawHeight
```

于是**所有人物在世界里都是 `HumanHeightMeters` 高**，无论原始模型是 0.9 m 还是 18 m。
场景砖块不参与这个归一化——砖块天生就是按 `MetersPerCell` 生成/缩放的。

### 2.3 当前数值与建议

工程现状（已核实）：

| 项 | 值 | 出处 |
|---|---|---|
| `metersPerCell` | **1.8**（= 旧值 6.0 × 0.3 倍率，用户 2026-12-08 定） | `config/tile_catalog.json` |
| `humanHeightMeters` | 1.8 | `config/tile_catalog.json` |
| `DungeonOptions.TileSizeMetersDefault` | 1.8 | `scripts/host/DungeonOptions.cs` |
| `ActorBodyHeight` | 1.1 | `GameViewOptions.cs` |
| `ActorBodyRadius` | 0.35 | `GameViewOptions.cs` |

**当前口径**：一格 1.8 m、人物 1.8 m ⇒ `CellPerHumanHeight = 1.0`，即一格约等于一个人高。
这是用户 2026-12-08 看过 3D 场景后明确选定的值（0.3 倍率）；`TileScaleBands` 的参考区间已同步为 `1.0 ~ 3.5`。

> 历史：白盒阶段曾把两个基数收进 `tile_catalog.json` 作唯一配置源，并把 2D 模拟场景的兜底常量与 3D 主场景对齐；
> 本次只改这一个基数，不改任何换算代码。

---

## 3. 三层结构

### 3.1 层 ①：铺砖决策层（纯逻辑，零 Godot 依赖）

**输入**：`in DungeonMap`（2D 网格）＋ `TileCatalog`（表）＋ `seed`
**输出**：`TileLayout` —— 一组"某格 → 某条目 → 某个模型索引 + 缩放"，**不产生任何 Node**

```text
foreach 每个格子 (x, z):
    kind   = map.Kind[i]                     // Wall/Floor/Door/Corridor/Obstacle/Secret
    room   = map.RoomSalt[i]                 // 房间槽位（-1 = 走廊）
    cat    = room >= 0 ? layout.Rooms[room].Category : None
    rule   = catalog.Find(kind, cat)         // 查表（房型掩码过滤）
    if rule == null: 跳过（该格不铺）
    pick   = 加权轮盘选一个 entry            // 同种子同结果
    idx    = 在 entry.Models 里随机选一个
    emit TilePlacement(x, z, entry, idx, scale)
```

**为什么单独成层**：它可以被单元测试直接断言（不启引擎、不需素材），
也能给 2D 预览面板复用——**"表配得对不对"不必开 3D 就能验**。

### 3.2 层 ②：数据表 `config/tile_catalog.json`

复用 `config/decor_catalog.json` 已跑通的成熟形态（该表 101 条目、带权重/房型掩码/缩放/可用性降级）。

```jsonc
{
  "schemaVersion": 1,
  "metersPerCell": 4.0,          // 尺度基数 ①
  "humanHeightMeters": 1.8,      // 尺度基数 ②
  "rules": [
    {
      "cellKind": "Floor",       // DungeonCellKind 名字（只加不改）
      "roomCategories": ["Combat", "Start"],   // 空数组 = 全部房型
      "weight": 10,              // 同 kind 多条 rule 时的权重
      "models": [                // ★ 一个块对应一组模型
        { "path": "res://素材/tiles/floor_stone_01.glb", "weight": 8, "scale": 1.0 },
        { "path": "res://素材/tiles/floor_stone_02.glb", "weight": 2, "scale": 1.0 },
        { "path": "res://素材/tiles/floor_mossy.glb",    "weight": 1, "scale": 1.0 }
      ],
      "scaleRange": [0.95, 1.05],  // 可选：随机微缩放，破重复感
      "rotationY": "free"          // 可选：free | none | step90
    }
  ]
}
```

**策划怎么用**：

| 想做的事 | 改哪里 |
|---|---|
| 换地面风格 | 改 `Floor` 那条 rule 的 `models` 列表 |
| 让某房型用不同地砖 | 加一条 `roomCategories:["Boss"]` 的 rule |
| 调某模型出现频率 | 改它的 `weight` |
| 加一种全新格子 | 在 `rules` 里加 `cellKind`（枚举只加不改） |
| 调整体尺度 | 改 `metersPerCell` / `humanHeightMeters` |

**0 行 C# 改动**（规则7 达标）。

### 3.3 层 ③：表现层（MultiMesh 批量渲染）

> 用户明确要求：「所有的都要批量渲染！」「样式在局外调整，然后重新运行查看。

**按 `(模型路径, 材质)` 分桶**，每桶一个 `MultiMeshInstance3D`：

- 1000 格地面若用同 3 个模型 ⇒ **3 个 draw call**（而不是 1000 个 Node）；
- 每个实例只写 `Transform3D`（位置 + 绕 Y 旋转 + 缩放）；
- 白盒模式用 `BoxMesh` 占位，切真模型时只需改表里的 `path`。

**为什么不用 GridMap**：用户要求全批量；GridMap 本质是"一格一个 cell"，编辑方便但渲染路径不是批量优化重点。
代价是**不能在编辑器里点选单格**——通过"改表 + 重跑"来换取样式迭代，符合用户的工作方式。

---

## 4. 热重载（用户要求"更好"）

白盒阶段先做**成本最低且确实有用**的一档：

| 档位 | 做法 | 风险 | 本轮 |
|---|---|---|---|
| L1 | 监听 `tile_catalog.json` 的 `mtime`，变化即在下一帧重建 MultiMesh | 低：只重建表现层，不动玩法 | ✅ 做 |
| L2 | 监听 `.glb` 变化并重载模型 | 中：Godot 资源缓存需手动失效 | 预留接口 |
| L3 | 编辑器内实时预览 | 高：需 EditorPlugin | 不做 |

L1 的关键约束：**重建必须是纯表现操作**——不重建 `DungeonMap`、不重建 `TileLayout` 以外的任何东西，
因此不会打断正在跑的角色/战斗。这条与 ECS 单向原则一致（节点只被驱动，永不反向决定逻辑）。

---

## 5. 边界 · 抽象 · 扩展点（规则5 三件套）

### 边界

| 层 | 允许 | 禁止 |
|---|---|---|
| ① 决策层 | 只读 `DungeonMap` + 表，产出纯数据结构 | `using Godot`、创建 Node、写 ECS 组件 |
| ② 表 | JSON 数据 | 代码里出现模型路径或尺寸字面量 |
| ③ 表现层 | 建 `MultiMeshInstance3D`、读资源 | 反向修改地图/布局、参与碰撞判定 |

**碰撞真源仍是 `DungeonMap.Kind[].IsSolid()`**，3D 模型只是表现。这条必须写死：
否则「看得见的墙」和「走得过的格」会漂移，这是最难查的一类 bug。

### 抽象（先行）

```csharp
public interface ITileCatalog          // 表的口径（可换成 Excel 生成物）
{
    TileRule? Find(DungeonCellKind kind, RoomCategory category);
}

public readonly struct TilePlacement   // 决策层产物（纯数据）
{
    public int CellX { get; init; }
    public int CellZ { get; init; }
    public int RuleIndex { get; init; }
    public int ModelIndex { get; init; }
    public float Scale { get; init; }
    public float RotationY { get; init; }
}
```

### 扩展点

| 将来要加 | 改哪里 | 文件数 |
|---|---|---|
| 新地砖风格 | `tile_catalog.json` | **0** |
| 新格子类型 | 枚举加成员（只加不改）+ 表加 rule | 1（`DungeonMap.cs` 枚举） |
| 新房型 | `RoomCategory` 已有枚举 + 表加 rule | 0 |
| 真模型 | 表里填 `path` | 0 |
| 换渲染后端 | 实现新的 `ITileRenderer` | 1 |

---

## 6. 本轮交付（白盒）

1. `scripts/core/rooms/TileCatalog.cs` —— 表结构 + JSON 解析 + 查表（零 Godot）
2. `scripts/core/rooms/TileLayoutBuilder.cs` —— 决策层，`DungeonMap → TilePlacement[]`
3. `scripts/host/TileSceneRenderer.cs` —— MultiMesh 分桶铺装 + L1 热重载
4. `config/tile_catalog.json` —— 默认表（全部白盒 BoxMesh，路径留空）
5. 单测：表解析 / 同种子确定性 / 加权分布 / 房型过滤 / 每格必有落点
6. 一个可运行场景能看到 3D 房间

## 7. 明确不做（本轮）

- 不改任何既有默认数值（避免干扰并行会话）
- 不做 L2/L3 热重载
- 不做真实 `.glb` 加载（素材目录当前为空）
- 不替换既有 `DungeonRoomView`（先并存，验证后再决定是否切换）

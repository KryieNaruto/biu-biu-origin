# hero_humanoid.glb 替身模型（CC0）

## 为什么入库

`assets/models/` 本是 `tools/art/normalize_models.py` 从 `素材/` 产出的构建产物，默认被
`.gitignore` 忽略。但 `素材/` 是第三方素材库、不随仓库分发，于是**干净检出没有
`hero_humanoid.glb`**：数据表与绑定链全对，运行期 `ResourceLoader` 加载失败后静默回退三棱柱，
测试人物 `first_hero` 看起来“模型丢了却没有任何报错”（T264 定位）。

为让绑定链在任何机器上都能复现，把这一只 **CC0 替身模型** 作为 `.gitignore` 的显式例外入库
（规则见 `.gitignore` 中 `assets/*` / `!assets/models/hero_humanoid.glb` 四行）。

## 来源

- 资产：Quaternius「Cube Guy Character」（CC0）
- 源 zip：`/data/workspace/assets/zips/Cube Guy Character by Quaternius - K1IczhnvQ5.zip`

## 转换命令

```bash
# 依赖：three@0.160.1（临时目录安装即可，脚本不入依赖清单）
npm i three@0.160.1

# 输入 FBX → 输出 GLB，统一缩放到 1.8m 高（源模型身高约 268 单位，0.0067×1.8m）
node tools/art/fbx_to_glb.mjs <解压目录>/Cube Guy Character.fbx \
     assets/models/hero_humanoid.glb 0.0067
```

> **务必显式指定输出路径**（第二个参数）。省略时脚本默认写 `out.glb`，容易生成到当前工作目录
> 而不是 `assets/models/`，运维核对路径时会误以为转换失败。

转换脚本：`tools/art/fbx_to_glb.mjs`（在 Node 里 polyfill 浏览器 API、剥离无法在 headless
解码的贴图、把动画名归一化为骨骼前缀之后的尾巴、二进制 GLB 导出）。

## 产物

- 路径：`assets/models/hero_humanoid.glb`（glTF 2.0，32 骨，18 段动画，高约 1.8m）
- SHA-256：`786f7b41f71f4c34e82d3115b9c5b9d562c2e4748647b5368f30c6befae79d7e`

## 动画片段清单（`AnimClips` 只能写这里存在的名字）

`Idle`, `Walk`, `Run`, `Idle_Attack`, `Punch`, `HitReact`, `Death`, `Jump`, `Jump_Idle`,
`Jump_Land`, `Duck`, `Wave`, `Yes`, `No`, `Idle_Hold`, `Walk_Hold`, `Run_Hold`, `Run_Attack`

`combat.xlsx/ArtPacks` 里 `lit_test_hero` 与 `vp_dummy` 的映射为：

```
idle=Idle,walk=Walk,run=Run,attack=Idle_Attack,hurt=HitReact,dead=Death
```

> 注意：`AnimationClipMap` 按「全等 / `|clip` 后缀 / `|` 分段全等」匹配，**不做前缀匹配**。
> 写 `Idle_Atta` 不会命中 `Idle_Attack`，攻击时会静默降级（不播动画）。

## 运行前资产门禁

`tools/run_game.sh` 在启动 Godot 之前会先运行 `tools/check_runtime_assets.py`：角色引用的外观包若缺少
glb，会直接中止启动并列出缺失清单，而不是进游戏后静默变成三棱柱/箭头。临时排查时可加
`--skip-asset-check` 跳过门禁；该开关只用于定位问题，正常游玩/验收不要使用。

## 恢复原版素材

原版素材恢复后运行 `tools/art/normalize_models.py`（Blender headless）会**覆盖同名文件**，
把 `hero_humanoid.glb` 换回真实美术资产；届时可把本 README 与 `fbx_to_glb.mjs` 一并删除。
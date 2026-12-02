#!/usr/bin/env python3
"""美术素材 -> 运行期模型 的构建步骤。

`素材/` 下的 .glb 是第三方原始资产：尺寸任意、带骨骼控制球之类的辅助网格、底面未必贴地。
本脚本把它们统一归一化成「尺寸确定、底面贴 Blender 世界 Z=0、无辅助网格」的运行期模型，
输出到仓库的 `assets/models/<key>.glb`，供 Excel `VisualPacks.ModelPath` 引用。

约定：
- `素材/` 是只读的源素材，本脚本绝不写回。
- `assets/models/` 是构建产物（`assets/` 已被 .gitignore 忽略），可随时用本脚本重建。
- 归一化不修改源文件的网格数据，只通过一个 `NormalizedRoot` 空节点统一施加缩放与抬升。
- 「干净」= 去掉辅助网格；actor 还会删除源模型自带的 `Weapon_*` 烘焙武器网格，避免与运行期武器模型重叠。

运行方式（Windows 的 Blender 5.2，从 WSL 通过 /mnt 调用）：

    blender.exe --background --factory-startup --python <本脚本> -- \
        --assets-root <素材根目录> [--out <输出目录>]

WSL 调 Windows Blender 的完整示例（脚本与素材都在 WSL 里，用 \\wsl.localhost 形式给路径）：

    "/mnt/c/Program Files/Blender Foundation/Blender 5.2/blender.exe" \
        --background --factory-startup \
        --python "\\\\wsl.localhost\\Ubuntu\\home\\qiansenwei\\workspace\\.worktrees\\model-pipeline-t72\\tools\\art\\normalize_models.py" -- \
        --assets-root "\\\\wsl.localhost\\Ubuntu\\home\\qiansenwei\\workspace\\.worktrees\\model-pipeline-t72\\素材" \
        --out "\\\\wsl.localhost\\Ubuntu\\home\\qiansenwei\\workspace\\.worktrees\\model-pipeline-t72\\assets\\models"

素材若放在 Windows 盘上，直接给盘符路径即可：

    ... --python "...\\tools\\art\\normalize_models.py" -- \
        --assets-root "E:\\biu-biu-origin\\素材" --out "E:\\biu-biu-origin\\assets\\models"

`--out` 省略时默认取「脚本文件所在目录向上两级（tools/art -> 仓库根）再拼 assets/models」，
不依赖当前工作目录。退出码：全部成功 0，任一失败 1。
"""

import argparse
import math
import os
import sys

import bpy
from mathutils import Vector


# 归一化清单：key 也是输出文件名，source 相对 assets-root，顺序即处理/输出顺序。
MANIFEST = [
    {"key": "hero_humanoid", "source": "卡通人物带全套动画/金发白男.glb", "kind": "actor", "target": 1.8},
    {"key": "goblin_humanoid", "source": "卡通人物带全套动画/商人无动画.glb", "kind": "actor", "target": 1.2},
    {"key": "ogre_turret", "source": "炮台/Gun Cannon Turret.glb", "kind": "actor", "target": 2.6},
    {"key": "monster_skeleton", "source": "海盗场景带动画/Skeleton.glb", "kind": "actor", "target": 1.2},
    {"key": "monster_captain", "source": "海盗场景带动画/Pirate Captain.glb", "kind": "actor", "target": 2.4},
    {"key": "monster_sharky", "source": "海盗场景带动画/Sharky.glb", "kind": "actor", "target": 1.0},
    {"key": "monster_mako", "source": "海盗场景带动画/Mako.glb", "kind": "actor", "target": 1.2},
    {"key": "slime_skull", "source": "RPG武器/Skull.glb", "kind": "actor", "target": 0.7},
    {"key": "slime_bomb", "source": "马里奥风格平台/Bomb.glb", "kind": "actor", "target": 0.8},
    {"key": "weapon_pistol", "source": "枪械/Pistol.glb", "kind": "weapon", "target": 0.28},
    {"key": "weapon_revolver", "source": "枪械/Revolver.glb", "kind": "weapon", "target": 0.30},
    {"key": "weapon_smg", "source": "枪械/Submachine Gun.glb", "kind": "weapon", "target": 0.55},
    {"key": "weapon_rifle", "source": "枪械/Assault Rifle.glb", "kind": "weapon", "target": 0.85},
    {"key": "weapon_sniper", "source": "枪械/Sniper Rifle.glb", "kind": "weapon", "target": 1.05},
    {"key": "weapon_bow", "source": "RPG武器/Wooden Bow.glb", "kind": "weapon", "target": 1.40},
    {"key": "weapon_club", "source": "RPG武器/Doublesided Hammer.glb", "kind": "weapon", "target": 0.90},
    {"key": "weapon_orb", "source": "RPG武器/Mineral.glb", "kind": "weapon", "target": 0.25},
    # 投射物也接真实模型（5 个），不再保持白模；target 为其最长边尺寸。
    {"key": "proj_bullet_small", "source": "RPG武器/Coin.glb", "kind": "projectile", "target": 0.12},
    {"key": "proj_bullet_heavy", "source": "RPG武器/Gold Ingots.glb", "kind": "projectile", "target": 0.18},
    {"key": "proj_arrow", "source": "RPG武器/Arrow.glb", "kind": "projectile", "target": 0.70, "rotate_x_deg": 90.0},
    {"key": "proj_bomb", "source": "马里奥风格平台/Bomb.glb", "kind": "projectile", "target": 0.30},
    {"key": "proj_energy", "source": "RPG武器/Mineral.glb", "kind": "projectile", "target": 0.15},
]

SIZE_TOLERANCE = 0.01   # 回读尺寸与目标的相对误差上限
GROUND_TOLERANCE = 0.01  # 回读底面与世界 Z=0 的绝对误差上限


def parse_args():
    """只解析 `--` 之后的参数，前面的归 Blender 自己。"""
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []

    default_out = os.path.abspath(
        os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "assets", "models")
    )
    parser = argparse.ArgumentParser(description="把素材/ 下的 glb 归一化到 assets/models/")
    parser.add_argument("--assets-root", required=True, help="素材根目录")
    parser.add_argument("--out", default=default_out, help="输出目录，默认 <仓库根>/assets/models")
    return parser.parse_args(argv)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def import_glb(path):
    bpy.ops.import_scene.gltf(filepath=path)


def remove_helper_meshes():
    """删除骨骼自定义形状网格，以及这批源文件里名为 Icosphere 的控制球。

    Icosphere 是 Blender glTF 导入器在导入带骨骼模型时自动创建的骨骼显示辅助网格，
    源 glb 里根本没有它，Godot 也不会看到它；删它只是为了让 Blender 侧的包围盒口径不含辅助物。
    """
    custom_shapes = set()
    for obj in bpy.data.objects:
        if obj.type != "ARMATURE":
            continue
        for pose_bone in obj.pose.bones:
            if pose_bone.custom_shape is not None:
                custom_shapes.add(pose_bone.custom_shape)

    doomed = []
    for obj in list(bpy.context.scene.objects):
        if obj.type != "MESH":
            continue
        if obj in custom_shapes or obj.name.startswith("Icosphere"):
            doomed.append(obj)

    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    return len(doomed)


def remove_baked_weapons():
    """删除人物源模型里自带的烘焙武器网格（名字前缀 `Weapon_`）。

    海盗包的每个可动角色都烘了一把武器；运行期武器由外观包单独挂到手上，
    留着会与真实武器模型重叠，也会把 actor 的归一化身高口径量到武器上。
    只对 `kind == "actor"` 调用；`weapon` 类模型本身就是要保留的那把武器。
    """
    doomed = []
    for obj in list(bpy.context.scene.objects):
        if obj.type == "MESH" and obj.name.startswith("Weapon_"):
            doomed.append(obj)
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    return len(doomed)


def world_bounds():
    """当前场景所有 MESH 的世界空间包围盒（蒙皮网格取静态绑定姿态的 bound_box）。"""
    bpy.context.view_layer.update()
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    if not meshes:
        raise RuntimeError("场景里没有 MESH 对象")

    lo = Vector((math.inf, math.inf, math.inf))
    hi = Vector((-math.inf, -math.inf, -math.inf))
    for obj in meshes:
        for corner in obj.bound_box:
            world_corner = obj.matrix_world @ Vector(corner)
            for axis in range(3):
                lo[axis] = min(lo[axis], world_corner[axis])
                hi[axis] = max(hi[axis], world_corner[axis])
    return lo, hi


def measure_extent(size, kind):
    """actor 取身高(Z)，weapon 取最长边。"""
    if kind == "actor":
        return size.z
    return max(size.x, size.y, size.z)


def attach_to_root(scale, lo, hi, kind, rotate_x_deg=0.0):
    """把所有根对象挂到 NormalizedRoot 下，用根节点统一缩放。

    actor / weapon 保持原有行为：底面贴 Blender 世界 Z=0（`location.z = -min_z * scale`）。
    projectile 则把模型几何中心平移到原点（子弹实体位置即模型中心），并可选绕 X 轴转向
    （`rotate_x_deg`，源箭矢沿 +Z 竖着，需 +90° 落到 Blender -Y = Godot +Z 的运行期前方）。
    """
    scene = bpy.context.scene
    root = bpy.data.objects.new("NormalizedRoot", None)
    scene.collection.objects.link(root)
    bpy.context.view_layer.update()

    parent_inverse = root.matrix_world.inverted()
    for obj in list(scene.objects):
        if obj is root or obj.parent is not None:
            continue
        obj.parent = root
        obj.matrix_parent_inverse = parent_inverse

    root.scale = (scale, scale, scale)
    root.rotation_mode = "XYZ"
    if rotate_x_deg != 0.0:
        root.rotation_euler = (math.radians(rotate_x_deg), 0.0, 0.0)

    if kind == "projectile":
        bpy.context.view_layer.update()
        lo2, hi2 = world_bounds()
        center = (lo2 + hi2) * 0.5
        root.location = (-center.x, -center.y, -center.z)
    else:
        root.location = (0.0, 0.0, -lo.z * scale)


def export_glb(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=False,
        export_apply=False,
    )


def format_vec(vec):
    return "({:.4f}, {:.4f}, {:.4f})".format(vec.x, vec.y, vec.z)


def process_model(item, assets_root, out_dir):
    key = item["key"]
    kind = item["kind"]
    target = item["target"]
    source_path = os.path.join(assets_root, item["source"])
    out_path = os.path.join(out_dir, key + ".glb")

    reset_scene()
    import_glb(source_path)
    remove_helper_meshes()
    if kind == "actor":
        remove_baked_weapons()

    lo, hi = world_bounds()
    native_size = hi - lo
    native_extent = measure_extent(native_size, kind)
    if native_extent <= 0.0:
        raise RuntimeError("原生尺寸为 0，无法归一化")

    scale = target / native_extent
    out_size = native_size * scale
    attach_to_root(scale, lo, hi, kind, item.get("rotate_x_deg", 0.0))
    export_glb(out_path)

    # 回读自检：重新导入刚导出的文件，量世界包围盒
    reset_scene()
    import_glb(out_path)
    # 导入器会给带骨骼的模型再造一个 Icosphere 辅助网格，源 glb 里并不存在；
    # 不删掉它会把回读包围盒撑大，与首次处理的口径不一致。
    remove_helper_meshes()
    lo_again, hi_again = world_bounds()
    measured = measure_extent(hi_again - lo_again, kind)
    relative_error = abs(measured - target) / target
    if kind == "projectile":
        # 投射物居中对齐：回读包围盒中心到原点的距离
        center_again = (lo_again + hi_again) * 0.5
        anchor = "center={}".format(format_vec(center_again))
        anchor_bad = center_again.length > GROUND_TOLERANCE
    else:
        anchor = "min_z={:.4f}".format(lo_again.z)
        anchor_bad = abs(lo_again.z) > GROUND_TOLERANCE
    if relative_error > SIZE_TOLERANCE or anchor_bad:
        raise RuntimeError(
            "measured={:.4f} target={:.4f} {}".format(measured, target, anchor)
        )

    print(
        "[OK] {} source={} native={} scale={:.6f} out_size={} target={} measured={:.4f} {}".format(
            key,
            item["source"],
            format_vec(native_size),
            scale,
            format_vec(out_size),
            target,
            measured,
            anchor,
        ),
        flush=True,
    )


def main():
    args = parse_args()
    assets_root = os.path.abspath(args.assets_root)
    out_dir = os.path.abspath(args.out)
    print("[INFO] assets_root={}".format(assets_root), flush=True)
    print("[INFO] out={}".format(out_dir), flush=True)

    if not os.path.isdir(assets_root):
        print("[FAIL] assets-root 不存在: {}".format(assets_root), flush=True)
        sys.exit(1)

    successes = []
    failures = []
    for item in MANIFEST:
        try:
            process_model(item, assets_root, out_dir)
            successes.append(item["key"])
        except Exception as exc:  # 单个模型失败不中断整批
            print("[FAIL] {} {}".format(item["key"], exc), flush=True)
            failures.append(item["key"])

    print("=" * 60, flush=True)
    print("成功 {} / {}".format(len(successes), len(MANIFEST)), flush=True)
    if failures:
        print("失败列表: {}".format(", ".join(failures)), flush=True)
        sys.exit(1)
    print("全部归一化完成", flush=True)
    sys.exit(0)


if __name__ == "__main__":
    main()
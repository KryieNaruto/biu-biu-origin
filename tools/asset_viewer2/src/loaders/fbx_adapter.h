// FBX 适配层 —— 把旧版 fbx_loader 输出的 LegacyModelData 转成新的 av::ModelData。
//
// 为什么保留旧版：旧 FBX 解析器经过实测 70/70 通过（含 DEFLATE 解压、畸形数据防护、
// 子网格拆分等大量边界处理），重写风险远大于收益。本文件只做**结构翻译**，
// 不改动解析逻辑，因此旧解析器的正确性原样保留。
//
// 结构映射：
//   Legacy.MeshData.vertices  → ModelData.vertices（逐字段一致）
//   Legacy.MeshData.subMeshes → ModelData.primitives
//   Legacy.MeshData.materials → ModelData.materials（diffuseTex → baseColorTex）
//   Legacy.textures           → ModelData.textures
//   Legacy.bones[]            → ModelData.nodes[] + 一个 Skin
//   Legacy.skin[]             → 顶点骨骼权重（FBX 路径目前不参与 GPU 蒙皮，
//                               静态姿态渲染；动画数据保留在 clips 里供 UI 显示）
//   Legacy.clips[tracks]      → ModelData.clips[tracks]（矩阵关键帧 → 忽略，仅保留名字/时长）
#pragma once

#include <string>

#include "core/model_data.h"

namespace av {
namespace legacy {
struct ModelData;   // 见 legacy_model_shim.h
bool LoadFBX(const std::string& utf8Path, ModelData* out);
}  // namespace legacy

// 入口：加载 FBX 并转换成新结构
ModelData LoadFBXLegacy(const std::string& path);

}  // namespace av

// fbx_loader2.h —— FBX → av::ModelData 的语义层入口（骨骼 / BindPose / 贴图回查）
//
// 与 fbx_loader.h 的分工：那边只负责二进制 → 节点树（av::legacy），
// 这边负责节点树 → 通用模型数据（av::ModelData），与 glTF 走同一套轨道表示。
#pragma once

#include <cstdint>
#include <string>

#include "core/model_data.h"

namespace av {

struct FBXStats {
  std::uint32_t version = 0;
  bool zUp = false;            // 文件声明 UpAxis == 2
  double unitScale = 1.0;
  int models = 0;
  int geometries = 0;
  int materials = 0;
  int limbNodes = 0;           // type == LimbNode 的 Model 数（≈ 骨骼数）
  int poseNodes = 0;           // BindPose 覆盖的节点数（>0 说明「T 字修复」生效）
  int totalClusters = 0;       // Cluster 总数（>0 说明有骨骼蒙皮）
  int skinnedVertices = 0;
  int texturesResolved = 0;
  int animTracks = 0;
  bool doubleSided = true;
};

// utf8 路径。失败时 ModelData::error 非空。
ModelData LoadFBXModern(const std::string& utf8Path, FBXStats* statsOut);

}  // namespace av

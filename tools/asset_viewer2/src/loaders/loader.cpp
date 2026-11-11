// 加载入口分派。
//
// glb / gltf → cgltf（loaders/gltf_loader.cpp，已由 cgltf 实现）
// fbx       → 自研二进制解析（loaders/fbx_loader.cpp）+ 语义层（loaders/fbx_loader2.cpp）
//
// 为什么 FBX 走 fbx_loader2 而不是旧的 fbx_adapter：
//   旧路径把节点世界矩阵直接烘进顶点、不读 Deformer/Cluster/Pose，导致
//   「T 字 + 头盔飞走」「贴图全丢」「动画只有名字」。详见 fbx_loader2.cpp 文件头。
#include <algorithm>
#include <cstring>
#include <string>

#include "core/model_data.h"
#include "loaders/fbx_loader2.h"

namespace av {

// 在各自 .cpp 内实现
ModelData LoadGLTF(const std::string& path);
ModelData LoadFBXLegacy(const std::string& path);

namespace {
std::string LowerExt(const std::string& p) {
  const std::size_t dot = p.find_last_of('.');
  if (dot == std::string::npos) return {};
  std::string e = p.substr(dot);
  for (char& c : e) c = static_cast<char>(::tolower(static_cast<unsigned char>(c)));
  return e;
}
}  // namespace

ModelData LoadModel(const std::string& path) {
  const std::string ext = LowerExt(path);
  if (ext == ".glb" || ext == ".gltf") return LoadGLTF(path);
  if (ext == ".fbx") return LoadFBXModern(path, nullptr);

  ModelData md;
  md.path = path;
  md.error = "unsupported extension: " + ext;
  return md;
}

}  // namespace av

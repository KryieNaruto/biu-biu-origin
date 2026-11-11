// FBX 适配层实现 —— 把 av::legacy::ModelData 翻译成 av::ModelData。
//
// 只做结构搬运，不碰解析逻辑，因此旧解析器的正确性原样保留（原实测 70/70）。
#include <cstring>

#include "core/model_data.h"
#include "loaders/fbx_adapter.h"
#include "loaders/legacy_model_shim.h"

namespace av {

ModelData LoadFBXLegacy(const std::string& path) {
  ModelData out;
  out.path = path;

  legacy::ModelData old;
  if (!legacy::LoadFBX(path, &old)) {
    out.error = old.error.empty() ? "FBX parse failed" : old.error;
    return out;
  }

  // ---- 几何 ----
  out.vertices.reserve(old.mesh.vertices.size());
  for (const auto& v : old.mesh.vertices) {
    Vertex nv{};
    nv.px = v.px; nv.py = v.py; nv.pz = v.pz;
    nv.nx = v.nx; nv.ny = v.ny; nv.nz = v.nz;
    nv.u = v.u;   nv.v = v.v;
    nv.r = v.r;   nv.g = v.g; nv.b = v.b; nv.a = v.a;
    out.vertices.push_back(nv);
  }
  out.indices = old.mesh.indices;

  // ---- 子网格 → primitive ----
  out.primitives.reserve(old.mesh.subMeshes.size());
  for (const auto& sm : old.mesh.subMeshes) {
    Primitive p;
    p.indexStart = sm.indexOffset;
    p.indexCount = sm.indexCount;
    p.material = sm.materialIndex;
    out.primitives.push_back(p);
  }

  // ---- 材质 ----
  out.materials.reserve(old.mesh.materials.size());
  for (const auto& m : old.mesh.materials) {
    Material nm;
    nm.name = m.name;
    for (int c = 0; c < 4; ++c) nm.baseColor[c] = m.baseColor[c];
    nm.baseColorTex = m.diffuseTex;
    nm.doubleSided = m.doubleSided;
    nm.metallic = m.metallic;
    nm.roughness = m.roughness;
    out.materials.push_back(std::move(nm));
  }

  // ---- 贴图 ----
  out.textures.reserve(old.textures.size());
  for (const auto& t : old.textures) {
    TextureInfo nt;
    nt.name = t.name;
    nt.width = t.width;
    nt.height = t.height;
    nt.ok = t.ok;
    nt.previewW = t.previewW;
    nt.previewH = t.previewH;
    nt.preview = t.preview;
    out.textures.push_back(std::move(nt));
  }

  // ---- 骨骼 → 节点树 + 一个 Skin ----
  // 旧版的 bones 是扁平列表（带 parent 索引），新版用通用节点树表达。
  out.nodes.resize(old.bones.size());
  for (std::size_t i = 0; i < old.bones.size(); ++i) {
    Node& n = out.nodes[i];
    n.name = old.bones[i].name;
    n.parent = old.bones[i].parent;
    std::memcpy(n.localMatrix.data(), old.bones[i].local, sizeof(float) * 16);
    n.hasMatrix = true;
  }
  if (!old.bones.empty()) {
    Skin sk;
    sk.name = "fbx_skin";
    sk.joints.resize(old.bones.size());
    sk.inverseBindMatrices.resize(old.bones.size());
    for (std::size_t i = 0; i < old.bones.size(); ++i) {
      sk.joints[i] = static_cast<int>(i);
      std::memcpy(sk.inverseBindMatrices[i].data(), old.bones[i].bind, sizeof(float) * 16);
    }
    sk.skeleton = old.skinRootBone;
    out.skins.push_back(std::move(sk));
  }

  // 场景根：没有父节点的骨骼
  for (std::size_t i = 0; i < out.nodes.size(); ++i) {
    if (out.nodes[i].parent < 0) out.sceneNodes.push_back(static_cast<int>(i));
  }

  // ---- 动画：只保留名字与时长（FBX 的矩阵关键帧格式与新版 TRS 轨道不同，
  //      列表展示够用；FBX 素材本身不含骨骼动画素材，见素材库统计）----
  out.clips.reserve(old.clips.size());
  for (const auto& c : old.clips) {
    Clip nc;
    nc.name = c.name;
    nc.duration = static_cast<float>(c.duration);
    out.clips.push_back(std::move(nc));
  }

  out.RecomputeBounds();
  return out;
}

}  // namespace av

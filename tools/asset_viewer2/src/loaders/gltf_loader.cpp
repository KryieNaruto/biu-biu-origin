// glTF 2.0 / GLB 加载器 —— 基于 cgltf（单头文件，glTF 官方生态标准库）。
//
// 为什么用 cgltf 而不是自研：
//   旧版自研解析器在 material/anim/skin 上出过多次错（贴图采样、动画名截断、
//   顶点色丢失）。cgltf 是 glTF 规范的参考实现之一，被 Godot/Filament/raylib
//   等大量采用，规范覆盖度与边界处理都经过多年验证。
//
// 本文件只做「cgltf 数据 → av::ModelData」的翻译，不做任何图形 API 调用。
#define CGLTF_IMPLEMENTATION
#include "cgltf.h"

#include <cmath>
#include <cstring>
#include <vector>

#include "core/math3d.h"
#include "core/model_data.h"
#include "core/anim.h"
#include "loaders/wic_util.h"

namespace av {
namespace {

// 读取一个 accessor 的全部数据并展开成 flat float 数组。
// 用 cgltf 官方的 cgltf_accessor_read_float，它自动处理 stride / componentType /
// normalized 等所有规范细节，比手写指针运算可靠。
std::vector<float> ReadAccessorFloats(const cgltf_accessor* acc) {
  std::vector<float> out;
  if (!acc || acc->count == 0) return out;
  cgltf_size ncomp = 1;
  switch (acc->type) {
    case cgltf_type_scalar: ncomp = 1; break;
    case cgltf_type_vec2: ncomp = 2; break;
    case cgltf_type_vec3: ncomp = 3; break;
    case cgltf_type_vec4: ncomp = 4; break;
    case cgltf_type_mat4: ncomp = 16; break;
    default: return out;
  }
  out.resize(acc->count * ncomp);
  for (cgltf_size i = 0; i < acc->count; ++i) {
    cgltf_accessor_read_float(acc, i, &out[i * ncomp], ncomp);
  }
  return out;
}

// 纹理：从 cgltf_image 解码出 PNG/JPEG 的预览图。
// 这里不引第三方解码库，改用 Windows WIC（系统自带，无额外依赖）。
// 定义在文件末尾（需要 DecodeDataUri），这里只做前置声明。
bool DecodeImageToRGBA(const std::string& modelPath, const cgltf_image* img, int maxEdge,
                       TextureInfo& out);

const char* SafeStr(const char* s) { return s ? s : ""; }

// 贴图解码上限：主视图与缩略图共用一张。2048 覆盖素材库里的图集（多为 1024/2048）。
constexpr int kMaxTextureEdge = 2048;

// data:image/png;base64,xxxx → 原始字节
bool DecodeDataUri(const char* uri, std::vector<std::uint8_t>* out) {
  const char* comma = std::strchr(uri, ',');
  if (!comma) return false;
  const std::string head(uri, static_cast<std::size_t>(comma - uri));
  if (head.find("base64") == std::string::npos) return false;
  auto val = [](char c) -> int {
    if (c >= 'A' && c <= 'Z') return c - 'A';
    if (c >= 'a' && c <= 'z') return c - 'a' + 26;
    if (c >= '0' && c <= '9') return c - '0' + 52;
    if (c == '+') return 62;
    if (c == '/') return 63;
    return -1;
  };
  int acc = 0, bits = 0;
  for (const char* p = comma + 1; *p; ++p) {
    const int v = val(*p);
    if (v < 0) {
      if (*p == '=') break;
      continue;   // 跳过换行等空白
    }
    acc = (acc << 6) | v;
    bits += 6;
    if (bits >= 8) {
      bits -= 8;
      out->push_back(static_cast<std::uint8_t>((acc >> bits) & 0xFF));
    }
  }
  return !out->empty();
}

// 找到引用了 meshIndex 的节点用的 skin 下标（没有则 -1）。
// glTF 的 skin 挂在节点上而不是 mesh 上，所以必须反查一次。
int SkinForMesh(const cgltf_data* data, std::size_t meshIndex) {
  for (std::size_t i = 0; i < data->nodes_count; ++i) {
    const cgltf_node* n = &data->nodes[i];
    if (n->mesh && static_cast<std::size_t>(n->mesh - data->meshes) == meshIndex && n->skin) {
      return static_cast<int>(n->skin - data->skins);
    }
  }
  return -1;
}

// ---------------------------------------------------------------------------
// 逐网格世界矩阵
// ---------------------------------------------------------------------------
// ★ 这一步解决的是「Anne.glb 里斧头只有指甲盖大、人物巨大」这类问题。
//
//   glTF 里每个网格节点各有自己的节点变换（父链上的 scale/translation/rotation）。
//   Anne.glb 的两个网格：
//     mesh 0 'Weapon_DoubleAxe'  挂在 Middle1.L 下，祖先 CharacterArmature.scale = 100
//     mesh 1 'Cube.117'          挂在 RootNode 下，自己 scale = 100
//   顶点坐标却是 0.01 / 0.1 量级。若把它们当成只差一个「整模型归一化」，
//   两者会被同一个比例缩放，父链上的差异全部丢失 —— 斧头相对人体就被算错。
//
//   做法：对每个网格求出它**唯一引用节点**的世界矩阵（行向量 v' = v * M），
//   于是「网格之间的相对大小 = 各节点世界矩阵的行列式开立方之比」。
//   注意：骨骼蒙皮网格的顶点坐标本来就是「绑定姿态的模型空间」，
//   节点矩阵已经在 IBM 里参与计算，所以已被骨骼驱动的网格用单位阵，
//   否则会二次施加缩放（人物被放大 100 倍）。
Mat4 LocalMatrixOf(const cgltf_node* n) {
  if (n->has_matrix) {
    Mat4 m;
    std::memcpy(m.data(), n->matrix, sizeof(float) * 16);
    return m;
  }
  const Mat t = Translate(Vec3{n->translation[0], n->translation[1], n->translation[2]});
  const Mat rot = FromQuat(n->rotation[0], n->rotation[1], n->rotation[2], n->rotation[3]);
  const Mat s = Scale(Vec3{n->scale[0], n->scale[1], n->scale[2]});
  Mat4 out;
  ToFloat16(t * rot * s, out.data());
  return out;
}

// 行主序 4x4 相乘：out = a * b
Mat4 MulM(const Mat4& a, const Mat4& b) {
  Mat4 out{};
  for (int r = 0; r < 4; ++r)
    for (int c = 0; c < 4; ++c) {
      float s = 0.0f;
      for (int k = 0; k < 4; ++k) s += a[r * 4 + k] * b[k * 4 + c];
      out[r * 4 + c] = s;
    }
  return out;
}

// 世界矩阵的上 3x3 行列式绝对值 —— 均匀缩放时就是 scale^3，用来比较网格大小。
float Det3(const Mat4& m) {
  return std::fabs(
      m[0] * (m[5] * m[10] - m[6] * m[9]) -
      m[1] * (m[4] * m[10] - m[6] * m[8]) +
      m[2] * (m[4] * m[9] - m[5] * m[8]));
}

// 蒙皮网格的顶点未必真的在「绑定姿态空间」里，必须实测之后再决定要不要补一个缩放。
//
// glTF 规范说蒙皮矩阵是 `IBM * jointWorld`，隐含假设顶点已在绑定姿态坐标下。
// 但导出器常常把父节点的 scale 一起烘进了 jointWorld，而顶点没跟着放大 ——
// Anne.glb 就是这样：骨骼绑定姿态世界坐标高 **1.28** 单位，
// 网格顶点包围盒却只有 **0.008**，差 100 倍（顶点缺的正是 CharacterArmature.scale=100）。
//
// 判据不靠猜：反绑定矩阵的平移列就是「关节在绑定姿态下的世界位置」，把该 skin
// 的关节位置量出来取包围盒，再和网格顶点包围盒比 —— 两者的比值就是要补的缩放。
// 相等（比值≈1）说明顶点本来就在绑定姿态空间，补 1.0 即无操作。
float SkinnedBindScale(const cgltf_data* data, std::size_t meshIndex, ModelData& md,
                       const Mat4& nodeWorld) {
  const int skinIdx = SkinForMesh(data, meshIndex);
  if (skinIdx < 0 || skinIdx >= int(md.skins.size())) return 1.0f;
  const Skin& sk = md.skins[skinIdx];
  if (sk.inverseBindMatrices.empty()) return 1.0f;

  // 关节在绑定姿态下的世界位置 = IBM 的平移列（行主序，第 4 列 12/13/14）。
  Vec3 mn{1e30f, 1e30f, 1e30f}, mx{-1e30f, -1e30f, -1e30f};
  bool anyJoint = false;
  for (const Mat4& ibm : sk.inverseBindMatrices) {
    const float x = ibm[12], y = ibm[13], z = ibm[14];
    if (!std::isfinite(x) || !std::isfinite(y) || !std::isfinite(z)) continue;
    mn = Min(mn, Vec3{x, y, z});
    mx = Max(mx, Vec3{x, y, z});
    anyJoint = true;
  }
  if (!anyJoint) return 1.0f;
  const float jointExtent = std::max({mx.x - mn.x, mx.y - mn.y, mx.z - mn.z});

  // 网格顶点包围盒。
  Vec3 vmn{1e30f, 1e30f, 1e30f}, vmx{-1e30f, -1e30f, -1e30f};
  bool anyVert = false;
  for (const Primitive& p : md.primitives) {
    if (p.mesh != int(meshIndex)) continue;
    for (std::uint32_t k = 0; k < p.indexCount; ++k) {
      const std::uint32_t vi = md.indices[p.indexStart + k];
      if (vi >= md.vertices.size()) continue;
      const Vertex& v = md.vertices[vi];
      vmn = Min(vmn, Vec3{v.px, v.py, v.pz});
      vmx = Max(vmx, Vec3{v.px, v.py, v.pz});
      anyVert = true;
    }
  }
  if (!anyVert) return 1.0f;
  const float vertExtent = std::max({vmx.x - vmn.x, vmx.y - vmn.y, vmx.z - vmn.z});

  if (jointExtent <= 1e-9f || vertExtent <= 1e-9f) return 1.0f;
  const float ratio = jointExtent / vertExtent;

  // ★ 真正要比的是「顶点经过节点世界矩阵之后」的尺寸 —— 也就是 DCC 里看到的大小。
  //   Anne.glb：顶点 0.008、node76 缩放 100 → 0.78；关节在 IBM 空间只有 0.019。
  //   网格确实被骨骼驱动，但它被烘进了一个与关节不同的尺度（顶点比关节大 100 倍）。
  //   这种情况下正确做法不是再用单位阵，而是**直接用节点世界矩阵**把它缩回关节尺度；
  //   若两者本就一致（ratio≈1），节点矩阵带来的二次缩放才是错的，保持单位阵。
  const float nodeScale = std::cbrt(std::fabs(Det3(nodeWorld)));
  if (!std::isfinite(nodeScale) || nodeScale <= 1e-9f) return 1.0f;
  // 顶点乘上节点世界矩阵后的尺寸，与关节尺寸的比值就是该补的缩放。
  const float baked = jointExtent / (vertExtent * nodeScale);
  // 顶点本来就与关节同尺度（ratio≈1）：节点矩阵会二次缩放，必须用单位阵。
  if (std::fabs(1.0f - ratio) < 0.35f) return 1.0f;
  // 顶点比关节小 nodeScale 倍：直接套节点世界矩阵的比例。
  if (std::fabs(1.0f - baked) < 0.35f) return nodeScale;
  return 1.0f;
}

// 必须在 md.primitives / md.vertices / md.indices 都填完之后才能调用：
// 它既要按 primitive 记账，也要遍历顶点算包围盒。
void BuildMeshDraws(const cgltf_data* data, ModelData& md) {
  const std::size_t meshCount = md.meshes.size();
  std::vector<ModelData::MeshDraw> draws;

  // 1) 按 **primitive** 建绘制项，而不是按 mesh。
  //    Anne.glb 的 mesh 0 'Weapon_DoubleAxe' 与 mesh 1 'Cube.117' 恰好都是单 primitive，
  //    但把「网格序号」当绘制项序号写死，遇到多 primitive 的网格就会把
  //    第 2 个及以后的 primitive 的包围盒**并进第 1 个绘制项** —— 算出来的
  //    「相对大小」是错的，却不报任何错。这里让绘制项与 primitive 一一对应。
  std::vector<int> ownerNode(meshCount, -1);
  for (std::size_t ni = 0; ni < data->nodes_count; ++ni) {
    const cgltf_node* n = &data->nodes[ni];
    if (!n->mesh) continue;
    const std::size_t mi = static_cast<std::size_t>(n->mesh - data->meshes);
    if (mi < meshCount && ownerNode[mi] < 0) ownerNode[mi] = int(ni);
  }

  // 每个 mesh 的世界矩阵只算一次（同一 mesh 的多个 primitive 共用）。
  std::vector<Mat4> meshWorld(meshCount, Identity4());
  std::vector<bool> skinned(meshCount, false);

  // ① 先标出哪些网格被骨骼驱动。**必须单独一趟**：下面「非蒙皮网格折回骨骼空间」
  //    要用到全体蒙皮网格的信息，而网格是按序号遍历的 —— Anne.glb 的斧头是
  //    mesh 0、人物是 mesh 1，边遍历边判断会让斧头在人物被标记之前就下结论。
  for (std::size_t mi = 0; mi < meshCount; ++mi)
    if (ownerNode[mi] >= 0 && SkinForMesh(data, mi) >= 0) skinned[mi] = true;

  for (std::size_t mi = 0; mi < meshCount; ++mi) {
    if (ownerNode[mi] < 0) continue;   // 没人引用：保持单位阵
    // 已被骨骼驱动的网格：默认顶点就在绑定姿态空间，节点变换已经在 IBM 里
    // 参与计算，再乘一次会被二次缩放，所以用单位阵。**但这个默认并不总成立** ——
    // 用 SkinnedBindScale 实测关节空间与顶点空间的比例，明显不为 1 时才补缩放。
    if (skinned[mi]) {
      // ★ 父链世界矩阵仍然要算：下面要靠它判断「顶点空间」是不是就是这个节点空间。
      Mat4 world = Identity4();
      for (int ni = ownerNode[mi]; ni >= 0; ni = md.nodes[ni].parent) {
        Mat4 local;
        std::memcpy(local.data(), md.nodes[ni].localMatrix.data(), sizeof(float) * 16);
        world = MulM(local, world);
      }
      const float bs = SkinnedBindScale(data, mi, md, world);
      if (bs != 1.0f) {
        // 顶点不在真正的绑定姿态空间：补一个均匀缩放让两套坐标对上。
        Mat4 s = Identity4();
        s[0] = s[5] = s[10] = bs;
        meshWorld[mi] = s;
      }
      continue;
    }

    // ★ 父链世界矩阵。行向量约定下 v * M_root * M_child * ...，
    //   所以**祖先必须在左边**：world = local(ancestor) * world。
    //   旧写法 `world = world * local` 一边自底向上回溯一边右乘，
    //   得到的是把祖先放在最右边的反过来乘积 —— 平移与旋转会跑到错误的坐标系里。
    //   Anne.glb 这条链上矩阵都是单位阵，乘积顺序恰好可交换，所以症状没暴露；
    //   换成任何带旋转/平移的父链都会错位。
    Mat4 world = Identity4();
    int topNode = -1;
    for (int ni = ownerNode[mi]; ni >= 0; ni = md.nodes[ni].parent) {
      Mat4 local;
      std::memcpy(local.data(), md.nodes[ni].localMatrix.data(), sizeof(float) * 16);
      world = MulM(local, world);
      topNode = ni;
    }
    // ★ 这里**不再**做「与蒙皮网格比行列式、差三个数量级就缩回骨骼空间」的折回。
    //
    //   那个分支的前提是「蒙皮网格 meshWorld 是单位阵、顶点停在 0.019 空间」，
    //   而斧头的父链乘积含 CharacterArmature 的 scale=100（det≈1e6），于是要把
    //   斧头缩 100 倍才对得上。前提已经不成立了 —— 我们把蒙皮网格的顶点按绑定
    //   姿态 LBS 到了真实骨骼空间（人体 ≈1.9），那里斧头的父链世界矩阵本来就
    //   是同一套空间的正确结果（0.85）。再折回一次就把斧头缩成了 0.0106 ——
    //   自检 [MeshScale] 的 axe edge 正是这个数，画面上斧头缩成一个点。
    //
    //   判据（保留下来备查）：[MeshScale] 要求 ratio 落在 0.2~0.8 量级，
    //   即斧头约占人体 2~8 成；现在是 0.0106/2.0 = 0.0053，差两个数量级。
    (void)topNode;
    meshWorld[mi] = world;
  }

  // 2) 相对归一化。
  //
  //   目标：让所有网格处在同一个「渲染单位」里，同时保住它们彼此的相对大小。
  //   做法：对每个网格量出「顶点 × 网格矩阵」之后的世界尺寸，取最大者作为基准，
  //   让整个模型归一化到 ~1 单位，所有网格乘同一个 unit —— 相对大小因此被保住。
  // ★★ 蒙皮网格的顶点**不能直接用 md.vertices 量尺寸**。
  //
  //   蒙皮网格（人物 Cube.117）的原始顶点在「绑定姿态空间」，只有 ~0.019 长；
  //   真正撑到人体尺度的是**骨架蒙皮矩阵**（IBM x jointWorld）。上面 if (skinned[mi])
  //   分支把 meshWorld[mi] 设成单位阵，所以拿 0.019 当尺寸算归一化基准，结果是：
  //
  //     worldExtent = max(斧头 0.85, 人物 0.019) = 0.85   <- 基准取成了斧头
  //     unit        = 2.0 / 0.85                = 2.35
  //     人物渲染尺寸 = 0.019 * 2.35 = 0.045，斧头渲染尺寸 = 2.0
  //
  //   相机按整体 bbox 取景、渲染端再按最长边 2.0 归一，画面里就只剩一把斧头，
  //   人物小到只剩边缘碎块 —— 这正是「人不见了 / 人扭曲」的根因。
  //   所以蒙皮网格必须先跑一遍**绑定姿态 LBS**，用蒙皮后的位置去量。
  auto skinMatsForMesh = [&](std::size_t mi, std::vector<float>* outMats) -> bool {
    if (mi >= skinned.size() || !skinned[mi]) return false;
    if (!md.vertexSkin || md.vertexSkin->size() != md.vertices.size()) return false;
    EvaluateSkinMatricesFor(md, -1, 0.0f, outMats);
    return outMats->size() >= md.vertices.size() * 64;
  };
  // 取「蒙皮后的顶点 x 网格矩阵」= 该顶点最终落在渲染空间的位置。
  auto shadedPoint = [&](const Vertex& v, std::size_t vi, const Mat4& m,
                        const std::vector<float>& skinMats, bool hasSkin, float out[3]) {
    float x = v.px, y = v.py, z = v.pz;
    if (hasSkin) {
      const SkinBinding& sb = (*md.vertexSkin)[vi];
      float sx = 0.0f, sy = 0.0f, sz = 0.0f, wsum = 0.0f;
      if (sb.bound) {
        for (int k = 0; k < 4; ++k) {
          const float w = sb.weight[k];
          if (w <= 0.0f) continue;
          const float* sm = &skinMats[vi * 64 + k * 16];
          sx += (v.px * sm[0] + v.py * sm[4] + v.pz * sm[8] + sm[12]) * w;
          sy += (v.px * sm[1] + v.py * sm[5] + v.pz * sm[9] + sm[13]) * w;
          sz += (v.px * sm[2] + v.py * sm[6] + v.pz * sm[10] + sm[14]) * w;
          wsum += w;
        }
      }
      if (wsum > 1e-6f) { x = sx; y = sy; z = sz; }
    }
    const float* e = m.data();
    out[0] = x * e[0] + y * e[4] + z * e[8] + e[12];
    out[1] = x * e[1] + y * e[5] + z * e[9] + e[13];
    out[2] = x * e[2] + y * e[6] + z * e[10] + e[14];
  };
  auto meshWorldExtent = [&](std::size_t mi) -> float {
    const Mat4& m = meshWorld[mi];
    std::vector<float> skinMats;
    const bool skin = skinMatsForMesh(mi, &skinMats);
    Vec3 mn{1e30f, 1e30f, 1e30f}, mx{-1e30f, -1e30f, -1e30f};
    bool any = false;
    for (const Primitive& p : md.primitives) {
      if (p.mesh != int(mi)) continue;
      for (std::uint32_t k = 0; k < p.indexCount; ++k) {
        const std::uint32_t vi = md.indices[p.indexStart + k];
        if (vi >= md.vertices.size()) continue;
        float q[3];
        shadedPoint(md.vertices[vi], vi, m, skinMats, skin, q);
        mn = Min(mn, Vec3{q[0], q[1], q[2]});
        mx = Max(mx, Vec3{q[0], q[1], q[2]});
        any = true;
      }
    }
    if (!any) return 0.0f;
    return std::max({mx.x - mn.x, mx.y - mn.y, mx.z - mn.z});
  };

  // ★ 归一化的基准必须取「蒙皮网格（人物本体）」的尺寸，而不是所有网格的最大值。
  //
  //   Anne.glb 的斧头挂在骨骼 Middle1.L 下，父链带着 CharacterArmature 的 scale=100，
  //   于是斧头的**世界**尺寸是 0.85，而人物（顶点已在绑定姿态空间）只有 0.019 ——
  //   相差 44 倍。这不是「斧头画大了」，而是两套坐标系本来就不一样：
  //   骨骼的 IBM 空间里，斧头连同它的父链缩放才和人体同尺度。
  //   以人物为基准归一化，斧头按绑定姿态的相对比例落在手上，才是 DCC 里看到的画面。
  float worldExtent = 0.0f;
  bool haveSkinned = false;
  for (std::size_t mi = 0; mi < meshCount; ++mi) {
    if (!skinned[mi]) continue;
    const float e = meshWorldExtent(mi);
    if (e > worldExtent) { worldExtent = e; haveSkinned = true; }
  }
  if (!haveSkinned) {
    // 没有蒙皮网格：所有网格在同一套世界坐标里，按最大值归一化即可。
    for (std::size_t mi = 0; mi < meshCount; ++mi)
      worldExtent = std::max(worldExtent, meshWorldExtent(mi));
  }

  // 全模型基准尺寸 → 2.0 单位。
  //
  // ★ 目标必须是 2.0 而不是 1.0：渲染端 MakeFitMatrix 的契约就是「把整体 bbox
  //   的最长边归一化到 2.0（半径 1）」。两边各自写一套（这里 1.0、那边 2.0）的
  //   结果是净放大 2 倍，而且**两边代码看起来都对**、没有任何日志会报错。
  //   取同一个尺度后 MakeFitMatrix 对这份数据就是恒等变换，叠加次数不再敏感。
  constexpr float kRenderExtent = 2.0f;
  const float unit = worldExtent > 1e-9f ? kRenderExtent / worldExtent : 1.0f;

  draws.reserve(md.primitives.size());
  for (const Primitive& p : md.primitives) {
    if (p.indexCount == 0) continue;
    ModelData::MeshDraw d{};
    d.meshIndex = p.mesh;
    if (p.mesh >= 0 && p.mesh < int(meshCount)) d.modelMatrix = meshWorld[p.mesh];
    // 所有网格乘**同一个** unit —— 这才是「相对大小被保住」的前提。
    // 只缩放线性部分（3x3），平移列不能乘 —— 否则网格位置被拉走。
    for (int r = 0; r < 4; ++r)
      for (int c = 0; c < 3; ++c) d.modelMatrix[r * 4 + c] *= unit;
    draws.push_back(d);
  }

  // 3) 每个绘制项在「渲染空间」里的包围盒：拿它自己的顶点乘自己的矩阵重新算。
  //    渲染时整体 MakeFitMatrix 需要这些包围盒的并集，才能把全部网格框进画面。
  for (std::size_t di = 0; di < draws.size(); ++di) {
    ModelData::MeshDraw& d = draws[di];
    const Primitive& p = md.primitives[di];
    // ★ 与 meshWorldExtent 同理：蒙皮网格的 bbox 必须是**蒙皮后**的位置，
    //   否则 ModelData::RecomputeBounds 会把整体包围盒算成「斧头盒子 U 0.019 的盒子」，
    //   相机按它取景时人物同样被挤出画面。
    std::vector<float> skinMats;
    const bool skin = skinMatsForMesh(static_cast<std::size_t>(p.mesh), &skinMats);
    Vec3 mn{1e30f, 1e30f, 1e30f}, mx{-1e30f, -1e30f, -1e30f};
    for (std::uint32_t k = 0; k < p.indexCount; ++k) {
      const std::uint32_t vi = md.indices[p.indexStart + k];
      if (vi >= md.vertices.size()) continue;
      float q[3];
      shadedPoint(md.vertices[vi], vi, d.modelMatrix, skinMats, skin, q);
      mn = Min(mn, Vec3{q[0], q[1], q[2]});
      mx = Max(mx, Vec3{q[0], q[1], q[2]});
    }
    if (mn.x <= mx.x) {
      d.bboxMin[0] = mn.x; d.bboxMin[1] = mn.y; d.bboxMin[2] = mn.z;
      d.bboxMax[0] = mx.x; d.bboxMax[1] = mx.y; d.bboxMax[2] = mx.z;
    }
  }

  md.meshDraws = std::move(draws);

}

}  // namespace

ModelData LoadGLTF(const std::string& path) {
  ModelData md;
  md.path = path;

  // cgltf_parse_file 内部用 fopen，Windows 上不认 UTF-8 中文路径。
  // 所以自己用宽字符 API 读出字节，再喂给 cgltf_parse 的内存接口。
  std::vector<unsigned char> fileBytes;
  if (!img::ReadFileBytesUtf8(path, &fileBytes) || fileBytes.empty()) {
    md.error = "read file failed";
    return md;
  }

  cgltf_options opts{};
  cgltf_data* data = nullptr;
  cgltf_result r = cgltf_parse(&opts, fileBytes.data(), fileBytes.size(), &data);
  if (r != cgltf_result_success) {
    md.error = "cgltf_parse failed: " + std::to_string(static_cast<int>(r));
    return md;
  }
  // 加载外部 buffer。GLB 的内嵌 buffer 已在字节流中，无需此步；
  // 失败不致命（几何可能全在内嵌 buffer 里，读不到的 accessor 会被过滤）。
  cgltf_load_buffers(&opts, data, nullptr);

  // ---- 纹理 ----
  // 只解一次：多个 texture 常指向同一张 image。
  std::vector<int> imageToTex(data->images_count, -1);
  md.textures.resize(data->textures_count);
  for (std::size_t i = 0; i < data->textures_count; ++i) {
    TextureInfo& ti = md.textures[i];
    const cgltf_texture* tex = &data->textures[i];
    const cgltf_image* img = tex->image;
    ti.name = img && img->name ? std::string(img->name) : ("#tex" + std::to_string(i));
    if (!img) continue;
    const std::size_t ii = static_cast<std::size_t>(img - data->images);
    if (ii < imageToTex.size() && imageToTex[ii] >= 0) {
      // 复用之前解好的位图（preview 是 vector，拷贝一次即可）
      ti = md.textures[imageToTex[ii]];
      ti.name = md.textures[imageToTex[ii]].name;
      continue;
    }
    // 主视图需要全尺寸：2048 覆盖素材库里绝大多数图集，又不会吃掉太多显存。
    // 主视图与缩略图共用同一张：2048 对缩略图够用，对主视图也只占几 MB 显存。
    if (DecodeImageToRGBA(path, img, kMaxTextureEdge, ti)) {
      imageToTex[ii] = static_cast<int>(i);
    }
  }

  // ---- 材质 ----
  md.materials.resize(data->materials_count);
  for (std::size_t i = 0; i < data->materials_count; ++i) {
    const cgltf_material* m = &data->materials[i];
    Material& mat = md.materials[i];
    mat.name = SafeStr(m->name);
    if (m->has_pbr_metallic_roughness) {
      const auto& pbr = m->pbr_metallic_roughness;
      for (int c = 0; c < 4; ++c) mat.baseColor[c] = pbr.base_color_factor[c];
      mat.metallic = pbr.metallic_factor;
      mat.roughness = pbr.roughness_factor;
      if (pbr.base_color_texture.texture) {
        mat.baseColorTex = static_cast<int>(pbr.base_color_texture.texture - data->textures);
      }
      if (pbr.metallic_roughness_texture.texture) {
        mat.metallicRoughnessTex =
            static_cast<int>(pbr.metallic_roughness_texture.texture - data->textures);
      }
    }
    if (m->normal_texture.texture) {
      mat.normalTex = static_cast<int>(m->normal_texture.texture - data->textures);
    }
    mat.doubleSided = m->double_sided != 0;
    switch (m->alpha_mode) {
      case cgltf_alpha_mode_blend: mat.alphaBlend = true; break;
      case cgltf_alpha_mode_mask:
        mat.alphaMask = true;
        mat.alphaCutoff = m->alpha_cutoff;
        break;
      default: break;
    }
  }

  // ---- 节点 ----
  md.nodes.resize(data->nodes_count);
  for (std::size_t i = 0; i < data->nodes_count; ++i) {
    const cgltf_node* n = &data->nodes[i];
    Node& node = md.nodes[i];
    node.name = SafeStr(n->name);
    node.mesh = n->mesh ? static_cast<int>(n->mesh - data->meshes) : -1;
    node.skin = n->skin ? static_cast<int>(n->skin - data->skins) : -1;
    if (n->has_matrix) {
      std::memcpy(node.localMatrix.data(), n->matrix, sizeof(float) * 16);
      node.hasMatrix = true;
    } else {
      Mat t = Translate(Vec3{n->translation[0], n->translation[1], n->translation[2]});
      Mat rot = FromQuat(n->rotation[0], n->rotation[1], n->rotation[2], n->rotation[3]);
      Mat s = Scale(Vec3{n->scale[0], n->scale[1], n->scale[2]});
      ToFloat16(t * rot * s, node.localMatrix.data());
    }
    for (std::size_t c = 0; c < n->children_count; ++c) {
      md.nodes[n->children[c] - data->nodes].parent = static_cast<int>(i);
    }
  }

  // ---- 网格（把所有 primitive 展平进全局 vertex/index 数组）----
  md.meshes.resize(data->meshes_count);
  for (std::size_t mi = 0; mi < data->meshes_count; ++mi) {
    const cgltf_mesh* cm = &data->meshes[mi];
    Mesh& mesh = md.meshes[mi];
    mesh.name = SafeStr(cm->name);
    for (std::size_t pi = 0; pi < cm->primitives_count; ++pi) {
      const cgltf_primitive* prim = &cm->primitives[pi];
      if (prim->type != cgltf_primitive_type_triangles) continue;

      const cgltf_accessor* posAcc = nullptr;
      const cgltf_accessor* nrmAcc = nullptr;
      const cgltf_accessor* uvAcc = nullptr;
      const cgltf_accessor* colAcc = nullptr;
      const cgltf_accessor* jointsAcc = nullptr;
      const cgltf_accessor* weightsAcc = nullptr;
      for (std::size_t a = 0; a < prim->attributes_count; ++a) {
        const cgltf_attribute& attr = prim->attributes[a];
        switch (attr.type) {
          case cgltf_attribute_type_position: posAcc = attr.data; break;
          case cgltf_attribute_type_normal: nrmAcc = attr.data; break;
          case cgltf_attribute_type_texcoord:
            if (attr.index == 0) uvAcc = attr.data;
            break;
          case cgltf_attribute_type_color:
            if (attr.index == 0) colAcc = attr.data;
            break;
          case cgltf_attribute_type_joints:
            if (attr.index == 0) jointsAcc = attr.data;
            break;
          case cgltf_attribute_type_weights:
            if (attr.index == 0) weightsAcc = attr.data;
            break;
          default: break;
        }
      }
      if (!posAcc || posAcc->count == 0) continue;

      // 本 primitive 属于哪个 skin：由「引用这个 mesh 的节点」决定（glTF 规范里 skin 挂在节点上）。
      const int primSkin = SkinForMesh(data, mi);

      std::vector<float> pos = ReadAccessorFloats(posAcc);
      std::vector<float> nrm = ReadAccessorFloats(nrmAcc);
      std::vector<float> uv = ReadAccessorFloats(uvAcc);
      std::vector<float> col = ReadAccessorFloats(colAcc);
      std::vector<float> jointsFlat = ReadAccessorFloats(jointsAcc);
      std::vector<float> weightsFlat = ReadAccessorFloats(weightsAcc);

      const std::uint32_t vbase = static_cast<std::uint32_t>(md.vertices.size());
      const std::size_t vcount = posAcc->count;
      const std::size_t ncompPos = pos.size() / vcount;
      const std::size_t ncompNrm = nrm.empty() ? 0 : nrm.size() / vcount;
      const std::size_t ncompUv = uv.empty() ? 0 : uv.size() / vcount;
      const std::size_t ncompCol = col.empty() ? 0 : col.size() / vcount;

      for (std::size_t v = 0; v < vcount; ++v) {
        Vertex vert{};
        vert.px = pos[v * ncompPos + 0];
        vert.py = pos[v * ncompPos + 1];
        vert.pz = pos[v * ncompPos + 2];
        if (ncompNrm >= 3) {
          vert.nx = nrm[v * ncompNrm + 0];
          vert.ny = nrm[v * ncompNrm + 1];
          vert.nz = nrm[v * ncompNrm + 2];
        } else {
          vert.ny = 1.0f;
        }
        if (ncompUv >= 2) {
          vert.u = uv[v * ncompUv + 0];
          vert.v = uv[v * ncompUv + 1];
        }
        vert.r = vert.g = vert.b = vert.a = 1.0f;
        if (ncompCol >= 3) {
          vert.r = col[v * ncompCol + 0];
          vert.g = col[v * ncompCol + 1];
          vert.b = col[v * ncompCol + 2];
          vert.a = ncompCol >= 4 ? col[v * ncompCol + 3] : 1.0f;
        }
        md.vertices.push_back(vert);

        // 骨骼绑定：JOINTS_0 存的是「skin.joints 的下标」，不是节点下标。
        if (!md.vertexSkin) md.vertexSkin = std::make_shared<std::vector<SkinBinding>>();
        SkinBinding sb;
        const bool haveBinding = primSkin >= 0 && jointsFlat.size() >= (v + 1) * 4 &&
                                 weightsFlat.size() >= (v + 1) * 4;
        if (haveBinding) {
          sb.skin = primSkin;
          float wsum = 0.0f;
          for (int k = 0; k < 4; ++k) {
            sb.joint[k] = static_cast<int>(jointsFlat[v * 4 + k] + 0.5f);
            sb.weight[k] = weightsFlat[v * 4 + k];
            if (sb.weight[k] < 0.0f) sb.weight[k] = 0.0f;
            wsum += sb.weight[k];
          }
          if (wsum > 1e-8f) {
            for (int k = 0; k < 4; ++k) sb.weight[k] /= wsum;
            sb.bound = true;
          } else {
            sb.weight[0] = 1.0f;   // 全零权重：退化成单骨骼刚性绑定，避免顶点塌到原点
            sb.bound = true;
          }
        }
        md.vertexSkin->push_back(sb);
      }

      // 索引
      Primitive outPrim;
      outPrim.indexStart = static_cast<std::uint32_t>(md.indices.size());
      outPrim.material = prim->material ? static_cast<int>(prim->material - data->materials) : -1;
      outPrim.mesh = static_cast<int>(mi);

      if (prim->indices) {
        std::vector<float> idx = ReadAccessorFloats(prim->indices);
        for (float f : idx) md.indices.push_back(vbase + static_cast<std::uint32_t>(f));
      } else {
        for (std::uint32_t v = 0; v < static_cast<std::uint32_t>(vcount); ++v)
          md.indices.push_back(vbase + v);
      }
      outPrim.indexCount = static_cast<std::uint32_t>(md.indices.size()) - outPrim.indexStart;

      mesh.primitives.push_back(outPrim);
      md.primitives.push_back(outPrim);
    }
  }

  // ---- 蒙皮 ----
  md.skins.resize(data->skins_count);
  for (std::size_t i = 0; i < data->skins_count; ++i) {
    const cgltf_skin* cs = &data->skins[i];
    Skin& sk = md.skins[i];
    sk.name = SafeStr(cs->name);
    sk.skinning = true;
    sk.joints.resize(cs->joints_count);
    for (std::size_t j = 0; j < cs->joints_count; ++j)
      sk.joints[j] = static_cast<int>(cs->joints[j] - data->nodes);
    if (cs->inverse_bind_matrices) {
      std::vector<float> ibm = ReadAccessorFloats(cs->inverse_bind_matrices);
      sk.inverseBindMatrices.resize(cs->joints_count);
      for (std::size_t j = 0; j < cs->joints_count; ++j)
        std::memcpy(sk.inverseBindMatrices[j].data(), &ibm[j * 16], sizeof(float) * 16);
    } else {
      sk.inverseBindMatrices.resize(cs->joints_count);
    }
    if (cs->skeleton) sk.skeleton = static_cast<int>(cs->skeleton - data->nodes);

    // 顶点本来存的就是绑定姿态坐标，蒙皮矩阵只要 IBM*World，故 bindWorld 保持单位阵。
    sk.bindWorld.assign(sk.joints.size(), Identity4());
  }

  // ---- 动画 ----
  md.clips.resize(data->animations_count);
  for (std::size_t ai = 0; ai < data->animations_count; ++ai) {
    const cgltf_animation* ca = &data->animations[ai];
    Clip& clip = md.clips[ai];
    clip.name = SafeStr(ca->name);
    if (clip.name.empty()) clip.name = "clip" + std::to_string(ai);

    float maxT = 0.0f;
    for (std::size_t ci = 0; ci < ca->channels_count; ++ci) {
      const cgltf_animation_channel* ch = &ca->channels[ci];
      if (!ch->target_node || !ch->sampler) continue;

      TrackPath tp;
      switch (ch->target_path) {
        case cgltf_animation_path_type_translation: tp = TrackPath::Translation; break;
        case cgltf_animation_path_type_rotation: tp = TrackPath::Rotation; break;
        case cgltf_animation_path_type_scale: tp = TrackPath::Scale; break;
        case cgltf_animation_path_type_weights: tp = TrackPath::Weights; break;
        default: continue;
      }

      std::vector<float> times = ReadAccessorFloats(ch->sampler->input);
      std::vector<float> values = ReadAccessorFloats(ch->sampler->output);
      if (times.empty() || values.empty()) continue;

      Track track;
      track.targetNode = static_cast<int>(ch->target_node - data->nodes);
      track.path = tp;
      switch (ch->sampler->interpolation) {
        case cgltf_interpolation_type_step: track.interp = TrackInterp::Step; break;
        case cgltf_interpolation_type_cubic_spline: track.interp = TrackInterp::Cubic; break;
        default: track.interp = TrackInterp::Linear; break;
      }
      if (tp == TrackPath::Weights && track.interp == TrackInterp::Cubic) {
        // 权重通道本版不渲染变形目标，跳过以免 tangents 布局算错
        track.interp = TrackInterp::Linear;
      }

      const int ncomp = static_cast<int>(values.size() / times.size());
      if (ncomp <= 0) continue;

      const bool cubic = track.interp == TrackInterp::Cubic;
      track.keys.resize(times.size());
      if (cubic) track.tangentsInOut.assign(times.size() * 8, 0.0f);
      for (std::size_t k = 0; k < times.size(); ++k) {
        track.keys[k].t = times[k];
        if (!cubic) {
          for (int c = 0; c < 4 && c < ncomp; ++c) track.keys[k].v[c] = values[k * ncomp + c];
        } else {
          // CUBICSPLINE 输出是 [in0, v0, out0, in1, v1, out1, ...]
          const std::size_t base = k * 3 * static_cast<std::size_t>(ncomp);
          for (int c = 0; c < 4 && c < ncomp; ++c) {
            track.tangentsInOut[k * 8 + 0 + c] = values[base + c];
            track.keys[k].v[c] = values[base + ncomp + c];
            track.tangentsInOut[k * 8 + 4 + c] = values[base + 2 * ncomp + c];
          }
        }
        if (times[k] > maxT) maxT = times[k];
      }
      if (tp == TrackPath::Rotation) {
        for (KeyFrame& kf : track.keys) {
          const float n = std::sqrt(kf.v[0] * kf.v[0] + kf.v[1] * kf.v[1] + kf.v[2] * kf.v[2] +
                                    kf.v[3] * kf.v[3]);
          if (n > 1e-8f) { for (float& c : kf.v) c /= n; }
        }
      }
      clip.tracks.push_back(std::move(track));
    }
    clip.duration = maxT;
  }

  // ---- 场景根 ----
  if (data->scene) {
    for (std::size_t i = 0; i < data->scene->nodes_count; ++i)
      md.sceneNodes.push_back(static_cast<int>(data->scene->nodes[i] - data->nodes));
  } else {
    for (std::size_t i = 0; i < data->nodes_count; ++i)
      if (data->nodes[i].parent == nullptr) md.sceneNodes.push_back(static_cast<int>(i));
  }

  // ---- 逐网格绘制矩阵 ----
  // ★ 必须放在**所有**数据填完之后、且**在 cgltf_free 之前**：
  //   · BuildMeshDraws 要遍历 md.primitives / md.vertices / md.indices 算包围盒；
  //   · 它靠 SkinForMesh 判断「网格是否已被骨骼驱动」，而该判断读的是 **cgltf** 的
  //     节点->mesh / 节点->skin —— 这些指针在 cgltf_free 之后就失效了。
  //   第一版把这次调用写在了 cgltf_free 之后，于是 ownerNode 全是垃圾、
  //   蒙皮网格识别全部失败，症状是「人物被当成非蒙皮网格缩了 100 倍」，
  //   而且不报任何错（读到的是已经释放但还没被复用的内存）。
  BuildMeshDraws(data, md);

  cgltf_free(data);
  md.RecomputeBounds();
  return md;
}

// WIC 解码实现放在 wic_decode.cpp，这里只声明外部函数
bool WicDecodeToRGBA(const std::uint8_t* bytes, std::size_t size, int maxEdge,
                     int& outW, int& outH, std::vector<std::uint8_t>& outRGBA);

namespace {
bool DecodeImageToRGBA(const std::string& modelPath, const cgltf_image* img, int maxEdge,
                       TextureInfo& out) {
  const std::uint8_t* bytes = nullptr;
  std::size_t size = 0;
  std::vector<std::uint8_t> fileBytes;
  if (img->buffer_view && img->buffer_view->buffer && img->buffer_view->buffer->data) {
    const auto* base = static_cast<const std::uint8_t*>(img->buffer_view->buffer->data);
    bytes = base + img->buffer_view->offset;
    size = img->buffer_view->size;
  } else if (img->uri && img->uri[0]) {
    if (std::strncmp(img->uri, "data:", 5) == 0) {
      // data: URI —— 跳过 "data:...;base64," 头，解 base64
      if (!DecodeDataUri(img->uri, &fileBytes)) return false;
    } else {
      // 外部文件：相对 .gltf 所在目录
      const std::size_t slash = modelPath.find_last_of("\\/");
      const std::string dir = slash == std::string::npos ? std::string() : modelPath.substr(0, slash + 1);
      if (!img::ReadFileBytesUtf8(dir + img->uri, &fileBytes)) return false;
    }
    bytes = fileBytes.data();
    size = fileBytes.size();
  }
  if (!bytes || size == 0) return false;
  return WicDecodeToRGBA(bytes, size, maxEdge, out.previewW, out.previewH, out.preview) &&
         (out.ok = true);
}
}  // namespace

void ModelData::RecomputeBounds() {
  if (vertices.empty()) return;
  // ★ 有逐网格矩阵时，渲染空间的全域包围盒**完全由各网格决定**，原始顶点 bbox 不能参与。
  //   两者的尺子不同（后者没乘网格矩阵），混在一起取景就会偏。
  bool anyMesh = false;
  Vec3 mn{1e30f, 1e30f, 1e30f}, mx{-1e30f, -1e30f, -1e30f};
  for (const MeshDraw& d : meshDraws) {
    if (d.bboxMax[0] < d.bboxMin[0]) continue;   // 空网格
    anyMesh = true;
    mn = Min(mn, Vec3{d.bboxMin[0], d.bboxMin[1], d.bboxMin[2]});
    mx = Max(mx, Vec3{d.bboxMax[0], d.bboxMax[1], d.bboxMax[2]});
  }
  if (!anyMesh) {
    for (const Vertex& v : vertices) {
      mn = Min(mn, Vec3{v.px, v.py, v.pz});
      mx = Max(mx, Vec3{v.px, v.py, v.pz});
    }
  }
  bboxMin[0] = mn.x; bboxMin[1] = mn.y; bboxMin[2] = mn.z;
  bboxMax[0] = mx.x; bboxMax[1] = mx.y; bboxMax[2] = mx.z;
}

}  // namespace av

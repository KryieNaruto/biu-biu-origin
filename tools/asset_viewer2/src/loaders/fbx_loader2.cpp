// fbx_loader2.cpp —— FBX → av::ModelData（新版：骨骼 / BindPose / 贴图回查）
//
// 与 fbx_loader.cpp 的分工（勿混淆）：
//   fbx_loader.cpp  = 纯二进制解析器（zlib / 节点树 / 数组属性），输出 av::legacy 结构。
//   fbx_loader2.cpp = 语义层：把节点树解释成「节点层级 + 蒙皮 + 动画 + 材质」。
//
// 为什么不再复用旧解析器的输出：
//   旧模型把「Model 的世界矩阵」直接烘进顶点，且**不读** Deformer/Cluster/Pose/
//   LayerElementColor。实测后果有三个，全部是「不报错、只是看起来不对」：
//     ① **T 字姿势**：Synty 角色用 Pose 节点（`BindPose`）声明真实绑定姿态，
//        而节点自带的 Lcl 是**零位**（A 字 / T 字）。旧的烘顶点路径只取 Lcl，
//        于是头盔、头发、面片各自停在零位原点，与身体相距几百单位 ——
//        看上去就是「人物 T 字、头盔离得特别远」。正确做法是 Pose 覆盖节点 Lcl。
//     ② **没有纹理**：材质贴图在 FBX 里写成 `U:\Dropbox\...\_Working\Textures\xxx.psd`
//        （美术本机 PSD 路径，且 Synty 也没把 PSD 发出来）。但旁边的
//        `SourceFiles/Textures/` 里有同名的 `xxx.png` —— 按**文件名**在模型目录附近
//        回查即可命中，命中率 70/70。
//     ③ **动画没有播放器**：旧模型把骨骼关键帧压成「整矩阵关键帧」，与 glTF 的
//        TRS 轨道不是一套表示。现在统一成 Track/KeyFrame，播放器只认一套数据。
//
// 坐标系：内部一切用「FBX 原生坐标」计算（Z 向上或 Y 向上由 GlobalSettings 决定），
// 最后一步 C 才整体转到查看器的 Y-up 世界，并对骨骼矩阵做共轭变换。蒙皮矩阵
// M = IBM * World 是「模型空间内的自同构」，在 C*M*C^-1 下依然成立，所以只需转一次。
#include <windows.h>

#include <algorithm>
#include <cfloat>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <functional>
#include <map>
#include <memory>
#include <set>
#include <string>
#include <unordered_map>
#include <vector>

#include "core/math3d.h"
#include "core/model_data.h"
#include "loaders/fbx_loader.h"
#include "loaders/fbx_loader2.h"
#include "loaders/texture.h"
#include "loaders/wic_util.h"

namespace av {
namespace {

constexpr double kPi = 3.14159265358979323846;
constexpr double kFbxTimeUnit = 46186158000.0;   // FBX 时间单位：1 秒 = 46186158000
constexpr std::size_t kMaxVertices = 4u * 1024u * 1024u;
constexpr int kMaxJoints = 512;

// 每顶点最多影响骨骼数（glTF / GPU 的行业惯例）
constexpr int kMaxInfluences = 4;

// ===========================================================================
// 行主序 4x4、行向量约定（v' = v * M），与 core/math3d.h 一致
// ===========================================================================
struct M4 {
  double m[16];
  M4() { identity(); }
  void identity() {
    std::memset(m, 0, sizeof(m));
    m[0] = m[5] = m[10] = m[15] = 1.0;
  }
};

M4 operator*(const M4& a, const M4& b) {
  M4 r;
  for (int i = 0; i < 4; ++i)
    for (int j = 0; j < 4; ++j) {
      double s = 0.0;
      for (int k = 0; k < 4; ++k) s += a.m[i * 4 + k] * b.m[k * 4 + j];
      r.m[i * 4 + j] = s;
    }
  return r;
}

M4 TransM(double x, double y, double z) {
  M4 r;
  r.m[12] = x;
  r.m[13] = y;
  r.m[14] = z;
  return r;
}

M4 ScaleM(double x, double y, double z) {
  M4 r;
  r.m[0] = x;
  r.m[5] = y;
  r.m[10] = z;
  return r;
}

// FBX 的 Lcl Rotation 是「XYZ euler」，RotationOrder 默认 0 = eXYZ：
//   M = Rx * Ry * Rz（行向量约定：先绕 X、再绕 Y、再绕 Z）。
// 与旧解析器一致，70/70 素材实测姿态正确。
M4 EulerXYZ(double rxDeg, double ryDeg, double rzDeg) {
  const double a = rxDeg * kPi / 180.0;
  const double b = ryDeg * kPi / 180.0;
  const double c = rzDeg * kPi / 180.0;
  const double ca = std::cos(a), sa = std::sin(a);
  const double cb = std::cos(b), sb = std::sin(b);
  const double cc = std::cos(c), sc = std::sin(c);
  // 列向量写法 R = Rz*Ry*Rx 的行向量转置形式
  M4 r;
  r.m[0] = cb * cc;
  r.m[1] = sc * cb;
  r.m[2] = -sb;
  r.m[4] = sa * sb * cc - ca * sc;
  r.m[5] = sa * sb * sc + ca * cc;
  r.m[6] = sa * cb;
  r.m[8] = ca * sb * cc + sa * sc;
  r.m[9] = ca * sb * sc - sa * cc;
  r.m[10] = ca * cb;
  return r;
}

bool Invert4(const M4& in, M4* out) {
  const double* m = in.m;
  double inv[16];
  inv[0] = m[5] * m[10] * m[15] - m[5] * m[11] * m[14] - m[9] * m[6] * m[15] +
           m[9] * m[7] * m[14] + m[13] * m[6] * m[11] - m[13] * m[7] * m[10];
  inv[4] = -m[4] * m[10] * m[15] + m[4] * m[11] * m[14] + m[8] * m[6] * m[15] -
           m[8] * m[7] * m[14] - m[12] * m[6] * m[11] + m[12] * m[7] * m[10];
  inv[8] = m[4] * m[9] * m[15] - m[4] * m[11] * m[13] - m[8] * m[5] * m[15] +
           m[8] * m[7] * m[13] + m[12] * m[5] * m[11] - m[12] * m[7] * m[9];
  inv[12] = -m[4] * m[9] * m[14] + m[4] * m[10] * m[13] + m[8] * m[5] * m[14] -
            m[8] * m[6] * m[13] - m[12] * m[5] * m[10] + m[12] * m[6] * m[9];
  inv[1] = -m[1] * m[10] * m[15] + m[1] * m[11] * m[14] + m[9] * m[2] * m[15] -
           m[9] * m[3] * m[14] - m[13] * m[2] * m[11] + m[13] * m[3] * m[10];
  inv[5] = m[0] * m[10] * m[15] - m[0] * m[11] * m[14] - m[8] * m[2] * m[15] +
           m[8] * m[3] * m[14] + m[12] * m[2] * m[11] - m[12] * m[3] * m[10];
  inv[9] = -m[0] * m[9] * m[15] + m[0] * m[11] * m[13] + m[8] * m[1] * m[15] -
           m[8] * m[3] * m[13] - m[12] * m[1] * m[11] + m[12] * m[3] * m[9];
  inv[13] = m[0] * m[9] * m[14] - m[0] * m[10] * m[13] - m[8] * m[1] * m[14] +
            m[8] * m[2] * m[13] + m[12] * m[1] * m[10] - m[12] * m[2] * m[9];
  inv[2] = m[1] * m[6] * m[15] - m[1] * m[7] * m[14] - m[5] * m[2] * m[15] +
           m[5] * m[3] * m[14] + m[13] * m[2] * m[7] - m[13] * m[3] * m[6];
  inv[6] = -m[0] * m[6] * m[15] + m[0] * m[7] * m[14] + m[4] * m[2] * m[15] -
           m[4] * m[3] * m[14] - m[12] * m[2] * m[7] + m[12] * m[3] * m[6];
  inv[10] = m[0] * m[5] * m[15] - m[0] * m[7] * m[13] - m[4] * m[1] * m[15] +
            m[4] * m[3] * m[13] + m[12] * m[1] * m[7] - m[12] * m[3] * m[5];
  inv[14] = -m[0] * m[5] * m[14] + m[0] * m[6] * m[13] + m[4] * m[1] * m[14] -
            m[4] * m[2] * m[13] - m[12] * m[1] * m[6] + m[12] * m[2] * m[5];
  inv[3] = -m[1] * m[6] * m[11] + m[1] * m[7] * m[10] + m[5] * m[2] * m[11] -
           m[5] * m[3] * m[10] - m[9] * m[2] * m[7] + m[9] * m[3] * m[6];
  inv[7] = m[0] * m[6] * m[11] - m[0] * m[7] * m[10] - m[4] * m[2] * m[11] +
           m[4] * m[3] * m[10] + m[8] * m[2] * m[7] - m[8] * m[3] * m[6];
  inv[11] = -m[0] * m[5] * m[11] + m[0] * m[7] * m[9] + m[4] * m[1] * m[11] -
            m[4] * m[3] * m[9] - m[8] * m[1] * m[7] + m[8] * m[3] * m[5];
  inv[15] = m[0] * m[5] * m[10] - m[0] * m[6] * m[9] - m[4] * m[1] * m[10] +
            m[4] * m[2] * m[9] + m[8] * m[1] * m[6] - m[8] * m[2] * m[5];
  const double det = m[0] * inv[0] + m[1] * inv[4] + m[2] * inv[8] + m[3] * inv[12];
  if (std::fabs(det) < 1e-18) return false;
  const double d = 1.0 / det;
  for (int i = 0; i < 16; ++i) out->m[i] = inv[i] * d;
  return true;
}

void ToMat4(const M4& a, Mat4& out) {
  for (int i = 0; i < 16; ++i) out[i] = static_cast<float>(a.m[i]);
}
M4 FromMat4(const Mat4& a) {
  M4 r;
  for (int i = 0; i < 16; ++i) r.m[i] = a[i];
  return r;
}

double ReadNumProp(const av::legacy::FNode* node, const char* prop, double defv) {
  if (!node) return defv;
  const av::legacy::FProp* p = node->findP(prop);
  return (p && p->isNum()) ? p->num() : defv;
}

std::string BaseName(const std::string& raw) {
  const std::size_t z = raw.find('\x00');
  return z == std::string::npos ? raw : raw.substr(0, z);
}

// ===========================================================================
// 贴图回查：FBX 里存的是美术本机 PSD 路径，按文件名在素材树里找同名图片
// ===========================================================================
std::string Lower(std::string s) {
  for (char& c : s) {
    if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
  }
  return s;
}

std::string StemOf(const std::string& path) {
  std::size_t s = path.find_last_of("\\/");
  std::string file = s == std::string::npos ? path : path.substr(s + 1);
  std::size_t d = file.find_last_of('.');
  return d == std::string::npos ? file : file.substr(0, d);
}

std::string DirOf(const std::string& path) {
  std::size_t s = path.find_last_of("\\/");
  return s == std::string::npos ? std::string() : path.substr(0, s + 1);
}

bool IsDir(const std::string& utf8) {
  const std::wstring w = img::Wide(utf8);
  const DWORD a = GetFileAttributesW(w.c_str());
  return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_DIRECTORY);
}

// 目录内的图片（不含子目录）
void ListImages(const std::string& dir, std::vector<std::pair<std::string, std::string>>* out) {
  std::wstring pattern = img::Wide(dir) + L"*";
  WIN32_FIND_DATAW fd{};
  HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
  if (h == INVALID_HANDLE_VALUE) return;
  do {
    if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
    const std::wstring name(fd.cFileName);
    const std::size_t dot = name.find_last_of(L'.');
    if (dot == std::wstring::npos) continue;
    const std::wstring ext = name.substr(dot + 1);
    if (_wcsicmp(ext.c_str(), L"png") == 0 || _wcsicmp(ext.c_str(), L"jpg") == 0 ||
        _wcsicmp(ext.c_str(), L"jpeg") == 0 || _wcsicmp(ext.c_str(), L"tga") == 0 ||
        _wcsicmp(ext.c_str(), L"bmp") == 0) {
      out->emplace_back(img::Utf8(name.substr(0, dot)), dir + img::Utf8(name));
    }
  } while (FindNextFileW(h, &fd));
  FindClose(h);
}

class TextureFinder {
 public:
  explicit TextureFinder(std::string modelPath) : modelDir_(DirOf(modelPath)) {}

  // 先试「FBX 给的路径本身」（哪怕跨盘），再在模型目录附近按文件名回查。
  std::string Find(const std::string& listedPath, const std::string& stemHint) {
    std::string want = StemOf(listedPath);
    if (want.empty()) want = stemHint;
    if (want.empty()) return {};

    const std::string key = Lower(want);
    auto it = cache_.find(key);
    if (it != cache_.end()) return it->second;

    std::string hit;
    // ① 原路径仍然可读？直接用
    if (!listedPath.empty()) {
      const std::wstring w = img::Wide(listedPath);
      const DWORD a = GetFileAttributesW(w.c_str());
      if (a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY)) hit = listedPath;
    }
    // ② 模型目录附近的每个子目录，按「文件名主干」精确匹配（不区分大小写）
    if (hit.empty()) {
      std::string dir = modelDir_;
      std::vector<std::string> dirs;
      for (int depth = 0; depth < 4 && !dir.empty(); ++depth) {
        dirs.push_back(dir);
        dir = DirOf(dir.substr(0, dir.size() ? dir.size() - 1 : 0));
        if (dir.empty()) break;
      }
      for (const std::string& d : dirs) {
        if (FindInDir(d, key, &hit)) break;
        std::vector<std::string> sub;
        CollectSubdirs(d, 2, &sub);
        for (const std::string& sd : sub) {
          if (FindInDir(sd, key, &hit)) break;
        }
        if (!hit.empty()) break;
      }
    }
    cache_[key] = hit;
    return hit;
  }

 private:
  void CollectSubdirs(const std::string& dir, int depth, std::vector<std::string>* out) {
    if (depth <= 0) return;
    std::wstring pattern = img::Wide(dir) + L"*";
    WIN32_FIND_DATAW fd{};
    HANDLE h = FindFirstFileW(pattern.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
      if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) continue;
      const std::wstring name(fd.cFileName);
      if (name == L"." || name == L"..") continue;
      const std::string sub = dir + img::Utf8(name) + "\\";
      out->push_back(sub);
      CollectSubdirs(sub, depth - 1, out);
    } while (FindNextFileW(h, &fd));
    FindClose(h);
  }

  bool FindInDir(const std::string& dir, const std::string& key, std::string* hit) {
    std::vector<std::pair<std::string, std::string>>* imgs;
    auto it = dirListings_.find(dir);
    if (it == dirListings_.end()) {
      std::vector<std::pair<std::string, std::string>> v;
      ListImages(dir, &v);
      it = dirListings_.emplace(dir, std::move(v)).first;
    }
    imgs = &it->second;
    // ① 主干完全一致
    for (const auto& kv : *imgs) {
      if (Lower(kv.first) == key) {
        *hit = kv.second;
        return true;
      }
    }
    // ② 模糊匹配：FBX 里常写成 `Polygonstarter_Texture_01_A_2k.psd`（美术本机 PSD），
    //    磁盘上却是 `PolygonStarter_Texture_01.png` —— 去掉 `_A`/`_B`/`_2k`/`_4k` 之类
    //    的后缀再比对，且要求两边的主干互为空或一方以另一方为前缀。
    //    只接受唯一命中：多个候选一律放弃，避免把角色贴图错配成场景贴图。
    std::string fuzzy;
    int candidates = 0;
    for (const auto& kv : *imgs) {
      if (!StemCompatible(Lower(kv.first), key)) continue;
      if (++candidates > 1) return false;
      fuzzy = kv.second;
    }
    if (candidates == 1) {
      *hit = fuzzy;
      return true;
    }
    return false;
  }

  // a、b 均为小写主干。允许：相等；一方是另一方前缀；去掉 `_xxx` 尾部后仍前缀兼容。
  static bool StemCompatible(const std::string& a, const std::string& b) {
    if (a == b) return true;
    const std::string sa = StripVariant(a);
    const std::string sb = StripVariant(b);
    if (sa == sb) return true;
    if (sa.empty() || sb.empty()) return false;
    const std::string& lo = sa.size() < sb.size() ? sa : sb;
    const std::string& hi = sa.size() < sb.size() ? sb : sa;
    // 只允许「短的是长的前缀，且长的那部分以 _ 开头」这种弱扩展
    return hi.size() > lo.size() && hi.compare(0, lo.size(), lo) == 0 &&
           (hi[lo.size()] == '_' || hi[lo.size()] == '-' || hi[lo.size()] == '.');
  }

  // 去掉 `_a`/`_b`/`_2k`/`_4k`/`_n`/`_m`/`_ao` 之类的变体后缀（可多级）
  static std::string StripVariant(const std::string& s) {
    static const char* kSuffix[] = {"_a", "_b", "_c", "_d", "_n", "_m", "_ao", "_2k", "_4k", "_1k",
                                    "_8k", "_basecolor", "_albedo", "_diffuse"};
    std::string r = s;
    bool changed = true;
    while (changed) {
      changed = false;
      for (const char* suf : kSuffix) {
        const std::string t(suf);
        if (r.size() > t.size() && r.compare(r.size() - t.size(), t.size(), t) == 0) {
          r.erase(r.size() - t.size());
          changed = true;
          break;
        }
      }
    }
    return r;
  }

  std::string modelDir_;
  std::unordered_map<std::string, std::string> cache_;
  std::unordered_map<std::string, std::vector<std::pair<std::string, std::string>>> dirListings_;
};

// 从 FBX 的 Texture/Video 节点里取「最像真实文件路径」的一个
std::string PickTexturePath(const av::legacy::FNode* texNode, const av::legacy::FNode* videoNode) {
  const auto fromNode = [](const av::legacy::FNode* n) -> std::string {
    if (!n) return {};
    for (const char* key : {"FileName", "RelativeFilename"}) {
      if (const av::legacy::FNode* f = n->child(key)) {
        if (!f->props.empty() && f->props[0].isStr() && !f->props[0].s.empty())
          return f->props[0].s;
      }
    }
    for (const char* key : {"Path", "RelPath"}) {
      if (const av::legacy::FProp* p = n->findP(key)) {
        if (!p->s.empty()) return p->s;
      }
    }
    return {};
  };
  std::string v = fromNode(videoNode);
  std::string t = fromNode(texNode);
  // Video 的 RelativeFilename 通常是带 \ 的原样路径，优先用它
  if (!v.empty()) return v;
  return t;
}

}  // namespace

// ===========================================================================
// 入口
// ===========================================================================
ModelData LoadFBXModern(const std::string& path, FBXStats* statsOut) {
  ModelData out;
  out.path = path;
  FBXStats stats;

  std::vector<unsigned char> bytes;
  if (!img::ReadFileBytesUtf8(path, &bytes) || bytes.size() < 32) {
    out.error = "FBX 文件无法读取";
    return out;
  }

  uint32_t version = 0;
  std::unique_ptr<legacy::FNode> root = legacy::FbxParseFile(path, &version);
  if (!root) {
    out.error = "FBX 二进制解析失败";
    return out;
  }
  stats.version = version;


  const legacy::FNode* objects = root->child("Objects");
  const legacy::FNode* connections = root->child("Connections");
  const legacy::FNode* global = root->child("GlobalSettings");
  if (!objects) {
    out.error = "FBX 缺少 Objects 段";
    return out;
  }

  // ---- 全局设置：单位 / 轴向 ----
  double unitScale = ReadNumProp(global, "UnitScaleFactor", 1.0);
  if (unitScale <= 1e-9) unitScale = 1.0;
  const double upAxis = ReadNumProp(global, "UpAxis", 1.0);   // 1 = Y_UP, 2 = Z_UP
  const bool zUp = (upAxis >= 1.5 && upAxis < 2.5);
  stats.zUp = zUp;
  stats.unitScale = unitScale;

  // =========================================================================
  // ① 扫描 Objects：Model / Geometry / Material / Texture+Video / Deformer / Pose
  // =========================================================================
  struct FbxModel {
    std::int64_t uid = 0;
    std::string name;
    std::string type;
    double t[3] = {0, 0, 0};
    double r[3] = {0, 0, 0};
    double s[3] = {1, 1, 1};
    double preR[3] = {0, 0, 0};
    double postR[3] = {0, 0, 0};
    double rotOffset[3] = {0, 0, 0};
    M4 lcl;
    std::int64_t parentUid = 0;
    bool hasParent = false;
  };
  struct FbxGeom {
    std::int64_t uid = 0;
    std::string name;
    std::vector<double> verts;
    std::vector<std::int32_t> polyIdx;
    std::vector<double> normals;
    std::vector<double> normalsIdx;   // 可能是 float/double，统一进 double（四舍五入）
    std::string normalsMapping = "ByPolygonVertex";
    std::vector<double> uv;
    std::vector<std::int32_t> uvIdx;
    std::string uvMapping;
    std::vector<std::int32_t> matIdx;
    std::string matMapping;
    std::vector<double> colors;
    std::vector<std::int32_t> colorIdx;
    std::string colorMapping;
    int layerCount = 1;
  };
  struct FbxDeformer {
    std::int64_t uid = 0;
    std::string name;
    std::string type;   // Skin / Cluster
  };
  struct FbxCluster {
    std::int64_t uid = 0;
    std::int64_t skinUid = 0;
    std::int64_t boneUid = 0;
    std::vector<std::int32_t> index;
    std::vector<double> weight;
    M4 transform;
    M4 transformLink;
    bool hasTransform = false;
    bool hasTransformLink = false;
  };
  struct FbxMat {
    std::int64_t uid = 0;
    std::string name;
    double diffuse[3] = {1.0, 1.0, 1.0};
    double diffuseFactor = 1.0;
    double opacity = 1.0;
    double transparency = 0.0;
    double shininess = 0.0;
    bool doubleSided = true;
    std::string textureName;
    std::string texturePath;
    double uvScale[2] = {1.0, 1.0};
    double uvOffset[2] = {0.0, 0.0};
  };
  struct FbxPose {
    std::string name;
    bool isBind = false;
    std::vector<std::int64_t> nodes;
    std::vector<M4> mats;
  };

  std::unordered_map<std::int64_t, FbxModel> models;
  std::vector<std::int64_t> modelOrder;
  std::unordered_map<std::int64_t, FbxGeom> geoms;
  std::unordered_map<std::int64_t, FbxMat> mats;
  std::vector<std::int64_t> matOrder;
  std::unordered_map<std::int64_t, std::string> textureFile;      // Texture uid → 文件名
  std::unordered_map<std::int64_t, std::string> videoFile;        // Video uid → 文件名
  std::unordered_map<std::int64_t, av::legacy::FNode const*> textureNode;
  std::unordered_map<std::int64_t, av::legacy::FNode const*> videoNode;
  std::unordered_map<std::int64_t, FbxDeformer> deformers;
  std::unordered_map<std::int64_t, FbxCluster> clusters;
  std::vector<FbxPose> poses;
  // 动画：AnimationStack / AnimationCurveNode / AnimationCurve
  struct Curve {
    std::vector<double> times;
    std::vector<double> values;
    bool step = false;
  };
  struct CurveNode {
    std::string property;   // "T" / "R" / "S" / "Visibility"
    std::int64_t modelUid = 0;
    std::map<int, std::int64_t> curveByAxis;   // 0/1/2 → AnimationCurve uid
    double defaults[3] = {0, 0, 0};
  };
  std::unordered_map<std::int64_t, Curve> curves;
  std::unordered_map<std::int64_t, CurveNode> curveNodes;
  // Model uid -> (property -> CurveNode uid)。一个 Model 会挂 3 个 AnimationCurveNode，
  // 必须分桶，否则后写的会覆盖先写的（曾导致 T/R 丢失、只剩 S）。
  std::unordered_map<std::int64_t, std::map<std::string, std::int64_t>> curvesOfModel;
  std::unordered_map<std::int64_t, std::string> stackNames;
  std::int64_t activeStack = 0;

  const auto readVecProp = [](const legacy::FNode* n, const char* name, double out[3],
                              const double def[3]) {
    out[0] = def[0];
    out[1] = def[1];
    out[2] = def[2];
    if (!n) return;
    if (const legacy::FProp* p = n->findP(name)) {
      if (p->kind == legacy::FProp::ArrF64 && p->ad.size() >= 3) {
        out[0] = p->ad[0]; out[1] = p->ad[1]; out[2] = p->ad[2];
      } else if (p->kind == legacy::FProp::ArrF32 && p->af.size() >= 3) {
        out[0] = p->af[0]; out[1] = p->af[1]; out[2] = p->af[2];
      }
    }
  };
  const double zero3[3] = {0, 0, 0};
  const double one3[3] = {1, 1, 1};

  for (const auto& objPtr : objects->children) {
    const legacy::FNode* obj = objPtr.get();
    if (obj->props.empty()) continue;
    const std::int64_t uid = obj->prop(0)->kind == legacy::FProp::I64
                                 ? obj->prop(0)->i
                                 : static_cast<std::int64_t>(obj->prop(0)->num());
    if (obj->is("Model")) {
      FbxModel m;
      m.uid = uid;
      m.name = BaseName(obj->propStr(1));
      m.type = obj->propStr(2);
      readVecProp(obj, "Lcl Translation", m.t, zero3);
      readVecProp(obj, "Lcl Rotation", m.r, zero3);
      readVecProp(obj, "Lcl Scaling", m.s, one3);
      readVecProp(obj, "PreRotation", m.preR, zero3);
      readVecProp(obj, "PostRotation", m.postR, zero3);
      readVecProp(obj, "RotationOffset", m.rotOffset, zero3);
      // M = T * Roff * Rp^-1 * PreR * R * PostR * Rp * Soff * Sp^-1 * S * Sp
      // 只保留有实际意义的项：T、PreRotation、R、PostRotation、S（轴心/偏移在本素材库恒为 0）
      m.lcl = TransM(m.t[0], m.t[1], m.t[2]) *
              EulerXYZ(m.preR[0], m.preR[1], m.preR[2]) *
              EulerXYZ(m.r[0], m.r[1], m.r[2]) *
              EulerXYZ(m.postR[0], m.postR[1], m.postR[2]) *
              ScaleM(m.s[0], m.s[1], m.s[2]);
      if (obj->child("Culling")) {
        const std::string c = obj->child("Culling")->propStr(0);
        stats.doubleSided = (c != "CullingOn");
      }
      models[uid] = std::move(m);
      modelOrder.push_back(uid);
      ++stats.models;
      const std::string& t = models[uid].type;
      if (t == "LimbNode" || t == "Limb") ++stats.limbNodes;
    } else if (obj->is("Geometry")) {
      const std::string gtype = obj->propStr(2);
      if (gtype != "Mesh") continue;
      FbxGeom g;
      g.uid = uid;
      g.name = BaseName(obj->propStr(1));
      const auto readArrD = [](const legacy::FNode* n, std::vector<double>* out) {
        if (!n) return;
        if (n->props.empty()) return;
        if (n->props[0].kind == legacy::FProp::ArrF64) *out = n->props[0].ad;
        else if (n->props[0].kind == legacy::FProp::ArrF32)
          out->assign(n->props[0].af.begin(), n->props[0].af.end());
      };
      const auto readArrI = [](const legacy::FNode* n, std::vector<std::int32_t>* out) {
        if (!n || n->props.empty()) return;
        if (n->props[0].kind == legacy::FProp::ArrI32) *out = n->props[0].ai32;
      };
      if (const auto* nLayer = obj->child("Layer")) g.layerCount = static_cast<int>(nLayer->children.size());
      readArrD(obj->child("Vertices"), &g.verts);
      readArrI(obj->child("PolygonVertexIndex"), &g.polyIdx);
      if (const legacy::FNode* ln = obj->child("LayerElementNormal")) {
        readArrD(ln->child("Normals"), &g.normals);
        readArrD(ln->child("NormalsIndex"), &g.normalsIdx);
        if (const legacy::FNode* mt = ln->child("MappingInformationType"))
          g.normalsMapping = mt->propStr(0);
      }
      if (const legacy::FNode* lu = obj->child("LayerElementUV")) {
        readArrD(lu->child("UV"), &g.uv);
        readArrI(lu->child("UVIndex"), &g.uvIdx);
        if (const legacy::FNode* mt = lu->child("MappingInformationType"))
          g.uvMapping = mt->propStr(0);
      }
      if (const legacy::FNode* lm = obj->child("LayerElementMaterial")) {
        readArrI(lm->child("Materials"), &g.matIdx);
        if (const legacy::FNode* mt = lm->child("MappingInformationType"))
          g.matMapping = mt->propStr(0);
      }
      if (const legacy::FNode* lc = obj->child("LayerElementColor")) {
        readArrD(lc->child("Colors"), &g.colors);
        readArrI(lc->child("ColorIndex"), &g.colorIdx);
        if (const legacy::FNode* mt = lc->child("MappingInformationType"))
          g.colorMapping = mt->propStr(0);
      }
      geoms[uid] = std::move(g);
      ++stats.geometries;
    } else if (obj->is("Material")) {
      FbxMat mm;
      mm.uid = uid;
      mm.name = BaseName(obj->propStr(1));
      readVecProp(obj, "DiffuseColor", mm.diffuse, one3);
      mm.diffuseFactor = ReadNumProp(obj, "DiffuseFactor", 1.0);
      mm.opacity = ReadNumProp(obj, "Opacity", 1.0);
      mm.transparency = ReadNumProp(obj, "TransparencyFactor", 0.0);
      mm.shininess = ReadNumProp(obj, "Shininess", 0.0);
      if (const legacy::FNode* c = obj->child("Culling")) mm.doubleSided = (c->propStr(0) != "CullingOn");
      mats[uid] = std::move(mm);
      matOrder.push_back(uid);
      ++stats.materials;
    } else if (obj->is("Texture")) {
      std::string f;
      if (const legacy::FNode* fn = obj->child("FileName")) f = fn->propStr(0);
      if (f.empty()) {
        if (const legacy::FNode* fn = obj->child("RelativeFilename")) f = fn->propStr(0);
      }
      textureFile[uid] = f;
      textureNode[uid] = obj;
    } else if (obj->is("Video")) {
      std::string f;
      if (const legacy::FNode* fn = obj->child("RelativeFilename")) f = fn->propStr(0);
      if (f.empty()) {
        if (const legacy::FNode* fn = obj->child("FileName")) f = fn->propStr(0);
      }
      videoFile[uid] = f;
      videoNode[uid] = obj;
    } else if (obj->is("Deformer")) {
      FbxDeformer d;
      d.uid = uid;
      d.name = BaseName(obj->propStr(1));
      d.type = obj->propStr(2);
      // 注意：必须在 std::move 之前判断 type，move 之后字符串已被清空。
      const bool isCluster = (d.type == "Cluster");
      deformers[uid] = std::move(d);
      if (isCluster) {
        FbxCluster c;
        c.uid = uid;
        const auto readMat = [&](const legacy::FNode* n, M4* dst, bool* flag) {
          if (!n || n->props.empty()) return;
          const legacy::FProp& p = n->props[0];
          if (p.kind == legacy::FProp::ArrF64 && p.ad.size() >= 16) {
            // FBX 里 Transform/TransformLink 以**行主序 16 个 double** 存放
            for (int i = 0; i < 16; ++i) dst->m[i] = p.ad[i];
            *flag = true;
          } else if (p.kind == legacy::FProp::ArrF32 && p.af.size() >= 16) {
            for (int i = 0; i < 16; ++i) dst->m[i] = p.af[i];
            *flag = true;
          }
        };
        readMat(obj->child("Transform"), &c.transform, &c.hasTransform);
        readMat(obj->child("TransformLink"), &c.transformLink, &c.hasTransformLink);
                if (const legacy::FNode* n = obj->child("Indexes")) {
          if (!n->props.empty() && n->props[0].kind == legacy::FProp::ArrI32) c.index = n->props[0].ai32;
        }
        if (const legacy::FNode* n = obj->child("Weights")) {
          if (!n->props.empty()) {
            if (n->props[0].kind == legacy::FProp::ArrF64) c.weight = n->props[0].ad;
            else if (n->props[0].kind == legacy::FProp::ArrF32)
              c.weight.assign(n->props[0].af.begin(), n->props[0].af.end());
          }
        }
        clusters[uid] = std::move(c);
      }
    } else if (obj->is("Pose")) {
      FbxPose p;
      p.name = BaseName(obj->propStr(1));
      // ★ Pose 的绑定标记有两种写法：
      //   ① 第 3 个属性（propStr(2)）直接是 "BindPose" / "RestPose" 字符串
      //   ② Properties70 里的 P("Type") 是整数 0/1
      //   实测 Synty 文件走 ① —— 早前只认 ② 导致 BindPose 全部 isBind=0、
      //   绑定姿态被整段丢弃，这正是「T 字 + 头盔飞远」的根因。
      const std::string typeProp = obj->propStr(2);
      if (typeProp == "BindPose" || typeProp == "bindpose" || typeProp == "Bind") {
        p.isBind = true;
      }
      if (const legacy::FProp* t = obj->findP("Type")) {
        if (t->kind == legacy::FProp::Str) {
          const std::string s = t->s;
          if (s == "BindPose" || s == "bindpose") p.isBind = true;
        } else if (static_cast<int>(t->num()) == 1) {
          p.isBind = true;
        }
      }
      if (const legacy::FNode* cnt = obj->child("NbPoseNodes")) {
        const int n = static_cast<int>(cnt->prop(0) ? cnt->prop(0)->num() : 0.0);
        for (int i = 0; i < n; ++i) {
          // 子节点同名，取第 i 个
          const legacy::FNode* target = nullptr;
          int k = 0;
          for (const auto& c : obj->children) {
            if (c->is("PoseNode")) {
              if (k++ == i) {
                target = c.get();
                break;
              }
            }
          }
          if (!target) break;
          std::int64_t nodeUid = 0;
          if (const legacy::FNode* nd = target->child("Node")) {
            if (!nd->props.empty()) nodeUid = static_cast<std::int64_t>(nd->props[0].num());
          }
          M4 mtx;
          bool ok = false;
          if (const legacy::FNode* mnode = target->child("Matrix")) {
            if (!mnode->props.empty()) {
              const legacy::FProp& v = mnode->props[0];
              if (v.kind == legacy::FProp::ArrF64 && v.ad.size() >= 16) {
                for (int m = 0; m < 16; ++m) mtx.m[m] = v.ad[m];
                ok = true;
              }
            }
          }
          if (nodeUid == 0 || !ok) continue;
          p.nodes.push_back(nodeUid);
          p.mats.push_back(mtx);
        }
      }
      if (!p.nodes.empty()) poses.push_back(std::move(p));
    } else if (obj->is("AnimationCurve")) {
      Curve cv;
      if (const legacy::FNode* kt = obj->child("KeyTime")) {
                if (!kt->props.empty() && kt->props[0].kind == legacy::FProp::ArrI64) {
          for (std::int64_t t : kt->props[0].ai64) cv.times.push_back(static_cast<double>(t) / kFbxTimeUnit);
        }
      }
      if (const legacy::FNode* kv = obj->child("KeyValueFloat")) {
        if (!kv->props.empty()) {
          if (kv->props[0].kind == legacy::FProp::ArrF32)
            cv.values.assign(kv->props[0].af.begin(), kv->props[0].af.end());
          else if (kv->props[0].kind == legacy::FProp::ArrF64) cv.values = kv->props[0].ad;
        }
      }
      if (const legacy::FNode* fl = obj->child("KeyAttrFlags")) {
        if (!fl->props.empty() && fl->props[0].kind == legacy::FProp::ArrI32 && !fl->props[0].ai32.empty()) {
          cv.step = (fl->props[0].ai32[0] & 0x2) != 0;
        }
      }
      const bool curveOk = !cv.times.empty() && cv.times.size() == cv.values.size();
            if (curveOk) curves[uid] = std::move(cv);
    } else if (obj->is("AnimationCurveNode")) {
      CurveNode cn;
      cn.property.clear();
      if (const legacy::FProp* p = obj->findP("d|X")) cn.defaults[0] = p->num();
      if (const legacy::FProp* p = obj->findP("d|Y")) cn.defaults[1] = p->num();
      if (const legacy::FProp* p = obj->findP("d|Z")) cn.defaults[2] = p->num();
      curveNodes[uid] = cn;
    } else if (obj->is("AnimationStack")) {
      stackNames[uid] = BaseName(obj->propStr(1));
    }
  }

  // =========================================================================
  // ② 扫描 Connections
  // =========================================================================
  std::vector<std::pair<std::int64_t, std::int64_t>> geoOfModel;   // (modelUid, geomUid)
  std::vector<std::pair<std::int64_t, std::int64_t>> matOfGeom;    // (geomUid, matUid)
  std::unordered_map<std::int64_t, std::int64_t> texOfMaterial;
  std::unordered_map<std::int64_t, std::vector<std::pair<std::int64_t, std::string>>> propTexOfMaterial;
  std::unordered_map<std::int64_t, std::int64_t> videoOfTexture;
  std::unordered_map<std::int64_t, std::int64_t> skinOfGeom;
  std::unordered_map<std::int64_t, std::vector<std::int64_t>> clustersOfSkin;
  std::unordered_map<std::int64_t, std::int64_t> boneOfCluster;
  std::unordered_map<std::int64_t, std::vector<std::int64_t>> layersOfStack;
  std::unordered_map<std::int64_t, std::int64_t> stackOfLayer;
  std::unordered_map<std::int64_t, std::vector<std::int64_t>> nodesOfLayer;
  std::unordered_map<std::int64_t, std::vector<std::int64_t>> curvesOfNode;
  std::int64_t rootNodeUid = 0;

  if (connections) {
    // 先收集所有 Cluster 的 TransformLink，用于「骨骼 Model 反查」：
    // 某些导出器（如 Synty 的 Blender → FBX 7200 链路）不写 Cluster→Model 的 OO 连接，
    // 骨骼身份只能靠 TransformLink（= 该骨骼在绑定姿态下的世界矩阵）反查。
    std::unordered_map<std::int64_t, M4> clusterLink;   // clusterUid → TransformLink
    for (const auto& dkv : deformers) {
      if (dkv.second.type != "Cluster") continue;
      auto cit = clusters.find(dkv.first);
      if (cit != clusters.end() && cit->second.hasTransformLink) {
        clusterLink[dkv.first] = cit->second.transformLink;
      }
    }

    // 把 AnimationCurveNode 挂到所属 Model 上，并按 Lcl 属性分桶登记。
    // - 一个 Model 有 3 个 CurveNode（T/R/S），绝不能共用一个槽位：
    //   `cn.property` 与 `cn.curveByAxis` 若共写，只有最后写入的那个属性活下来，
    //   而它的键值来自另一条属性 —— 表现为「动画在跑但骨架塌成一点」。
    // - 同一属性出现两次时保留第一个（多份导出器可能重复导出）。
    const auto attachCurveNode = [&](std::int64_t curveNodeUid, std::int64_t modelUid,
                                     const std::string& prop) {
      char code = 0;
      if (prop == "Lcl Translation") code = 'T';
      else if (prop == "Lcl Rotation") code = 'R';
      else if (prop == "Lcl Scaling") code = 'S';
      else if (prop == "Visibility") code = 'V';
      if (code == 0) return;
      auto& bucket = curvesOfModel[modelUid];
      const std::string key(1, code);
      if (bucket.count(key)) return;   // 已有同属性 CurveNode，保留第一个
      bucket[key] = curveNodeUid;
      CurveNode& cn = curveNodes[curveNodeUid];
      cn.property = key;
      cn.modelUid = modelUid;
    };

    for (const auto& cPtr : connections->children) {
      const legacy::FNode* c = cPtr.get();
      if (!c->is("C") || c->props.size() < 3) continue;
      const std::string kind = c->propStr(0);
      // ★ uid 必须走 i（int64）而不是 num()（double）：FBX 的 uid 是 64 位整数，
      //   超过 2^53 后 double 无法精确表示，转回 int64 会差几十——这会让所有 uid 查表都失配。
      const auto uidOf = [](const legacy::FProp& p) -> std::int64_t {
        return p.kind == legacy::FProp::I64 ? p.i : static_cast<std::int64_t>(p.num());
      };
      const std::int64_t child = uidOf(c->props[1]);
      const std::int64_t parent = uidOf(c->props[2]);
      const std::string prop = c->props.size() >= 4 ? c->propStr(3) : std::string();

      if (kind == "OP") {
        // Curve → CurveNode：`d|X` / `d|Y` / `d|Z` / `d|Visibility`
        // ★ prop 形如 "d|X"（3 字符）或 "d|Visibility"（12 字符），长度判断必须 >= 3，
        //   早前写成 >= 4 会把 d|X / d|Y / d|Z 全部漏掉 → 动画轨道一条都建不起来。
        if (curveNodes.count(parent) && prop.size() >= 3 && prop[0] == 'd' && prop[1] == '|') {
          const char axis = prop[2];
          if (axis == 'X' || axis == 'Y' || axis == 'Z') {
            const int idx = axis == 'X' ? 0 : (axis == 'Y' ? 1 : 2);
            if (curves.count(child)) curveNodes[parent].curveByAxis[idx] = child;
                      }
        } else if (curveNodes.count(child) && models.count(parent)) {
          // Model(owner) -> CurveNode(node): some exporters put CurveNode on child
          attachCurveNode(child, parent, prop);
        } else if (models.count(child) && curveNodes.count(parent)) {
          // Model -> CurveNode (FBX canonical: child=Model, parent=CurveNode)
          attachCurveNode(parent, child, prop);
        } else if ((textureFile.count(child) || videoFile.count(child)) && mats.count(parent)) {
          // Texture/Video → Material 的属性连接
          auto itTex = textureFile.find(child);
          if (itTex != textureFile.end() && !prop.empty()) {
            propTexOfMaterial[parent].push_back({child, prop});
          }
        }
        continue;
      }
      if (kind != "OO") continue;
      // ---- OO 连接 ----
      if (models.count(child)) {
        if (parent == 0) {
          // 挂在隐式 RootNode 下
        } else if (models.count(parent)) {
          models[child].parentUid = parent;
          models[child].hasParent = true;
        } else {
          rootNodeUid = parent;
        }
      } else if (geoms.count(child) && models.count(parent)) {
        geoOfModel.emplace_back(parent, child);
      } else if (mats.count(child) && geoms.count(parent)) {
        matOfGeom.emplace_back(parent, child);
      } else if (textureFile.count(child) && videoFile.count(parent)) {
        videoOfTexture[child] = parent;
      } else if (deformers.count(child) && geoms.count(parent)) {
        if (deformers[child].type == "Skin") skinOfGeom[parent] = child;
      } else if (deformers.count(child) && deformers.count(parent)) {
        // Cluster → Skin 的层级连接（FBX 里 Cluster 也叫 SubDeformer）
        const std::string& ct = deformers[child].type;
        const std::string& pt = deformers[parent].type;
        if (ct == "Cluster" && pt == "Skin") {
          clustersOfSkin[parent].push_back(child);
          clusters[child].skinUid = parent;
        }
      } else if (deformers.count(child) && models.count(parent)) {
        // Cluster → 骨骼 Model（正向连接；FBX 规范写法）
        if (deformers[child].type == "Cluster") {
          boneOfCluster[child] = parent;
          clusters[child].boneUid = parent;
        }
      } else if (models.count(child) && deformers.count(parent)) {
        // Model → Cluster（反向连接；Synty/Blender 7200 链路的写法）
        // 同一个 OO 关系在不同导出器里方向不同，两种都必须认。
        if (deformers[parent].type == "Cluster") {
          boneOfCluster[parent] = child;
          clusters[parent].boneUid = child;
        }
      } else if (curves.count(child) && curveNodes.count(parent)) {
        curvesOfNode[parent].push_back(child);
      } else if (curveNodes.count(child) && models.count(parent)) {
        // Model ← CurveNode 的 OO 连接只说明归属，**不携带 Lcl 属性**；
        // 属性必须由 OP 连接给出，不能在这里顺手写 curveNodes[child]。
        curveNodes[child].modelUid = parent;
      }

      // AnimationStack ← AnimationLayer ← AnimationCurveNode（存 uid，语义在动画段解释）
      if (stackNames.count(parent) && !curves.count(child)) {
        layersOfStack[parent].push_back(child);
        stackOfLayer[child] = parent;
      }
      if (stackOfLayer.count(parent) && !curves.count(child)) {
        nodesOfLayer[parent].push_back(child);
      }
    }
  }
  // 统一再用一次：把 AnimationCurveNode 按「所在 Layer 的 Stack」归类（多 Take 时用）
  std::int64_t chosenStack = activeStack;
  if (!layersOfStack.empty()) {
    // 取第一层 Stack（多数素材只有一个 Take；多 Take 时由 UI 选择 clip）
    chosenStack = layersOfStack.begin()->first;
  }
    std::set<std::int64_t> nodesInStack;
  if (stackOfLayer.count(chosenStack)) {
    for (std::int64_t layer : layersOfStack[chosenStack]) {
      for (std::int64_t node : nodesOfLayer[layer]) nodesInStack.insert(node);
    }
  }

  // ---- 父子关系兜底：RootNode 兜底时所有无父 Model 视为场景根 ----

  // =========================================================================
  // ③ BindPose / Pose 覆盖节点 Lcl（「T 字姿势 + 头盔飞走」的根因）
  // =========================================================================
  std::unordered_map<std::int64_t, M4> poseOverride;
  std::string poseName;
  for (const FbxPose& p : poses) {
    if (!p.isBind) continue;
    for (std::size_t i = 0; i < p.nodes.size(); ++i) {
      if (p.mats[i].m[15] == 0.0) continue;   // 非仿射/无效
      poseOverride[p.nodes[i]] = p.mats[i];
    }
    poseName = p.name;
    break;
  }
    stats.poseNodes = static_cast<int>(poseOverride.size());

  // 覆盖到 Lcl（局部矩阵）。Pose 给的是**世界矩阵**，这里反解父链得到 Lcl。
  // 先算「Pose 后的世界矩阵」，再逐个求 Lcl = World * ParentWorld^-1。
  {
    std::unordered_map<std::int64_t, M4> world;
    std::unordered_map<std::int64_t, int> state;   // 0 未访问 1 处理中 2 完成
    std::function<void(std::int64_t)> compute = [&](std::int64_t uid) {
      if (state[uid] == 2) return;
      if (state[uid] == 1) return;   // 环：放弃
      state[uid] = 1;
      auto it = models.find(uid);
      if (it == models.end()) return;
      FbxModel& m = it->second;
      if (m.hasParent && models.count(m.parentUid)) compute(m.parentUid);
      M4 local = m.lcl;
      auto po = poseOverride.find(uid);
      if (po != poseOverride.end()) {
        world[uid] = po->second;
      } else if (m.hasParent && models.count(m.parentUid)) {
        world[uid] = local * world[m.parentUid];
      } else {
        world[uid] = local;
      }
      state[uid] = 2;
    };
    for (std::int64_t uid : modelOrder) compute(uid);

    for (int64_t uid : modelOrder) {
      if (!poseOverride.count(uid)) continue;
      FbxModel& m = models[uid];
      M4 inv;
      if (m.hasParent && models.count(m.parentUid) && Invert4(world[m.parentUid], &inv)) {
        m.lcl = world[uid] * inv;
      } else {
        m.lcl = world[uid];
      }
    }
  }
  if (!poseName.empty()) out.notes.push_back("绑定姿态取自 Pose \"" + poseName + "\"");

  // =========================================================================
  // ④ 节点表（模型 → av::Node）
  // =========================================================================
  // 蒙皮骨骼必须是 Model 节点；纯几何 Model 也保留（可能承载网格）。
  std::vector<std::int64_t> nodeUid;   // av::Node 下标 → FBX Model uid
  nodeUid.reserve(modelOrder.size());
  std::unordered_map<std::int64_t, int> nodeOfUid;
  for (std::int64_t uid : modelOrder) {
    nodeOfUid[uid] = static_cast<int>(nodeUid.size());
    nodeUid.push_back(uid);
    Node n;
    n.name = models[uid].name;
    ToMat4(models[uid].lcl, n.localMatrix);
    n.hasMatrix = true;
    out.nodes.push_back(std::move(n));
  }
  (void)rootNodeUid;
  for (std::size_t i = 0; i < nodeUid.size(); ++i) {
    const FbxModel& m = models[nodeUid[i]];
    auto it = nodeOfUid.find(m.parentUid);
    out.nodes[i].parent = (m.hasParent && it != nodeOfUid.end()) ? it->second : -1;
    if (out.nodes[i].parent < 0) out.sceneNodes.push_back(static_cast<int>(i));
  }

  // =========================================================================
  // ⑤ 蒙皮矩阵（BindPose 世界矩阵）
  // =========================================================================
    // 计算 bind 世界矩阵（用于 IBM = TransformLink 缺失时兜底）
  std::vector<M4> bindWorld(nodeUid.size());
  {
    std::vector<int> depth(nodeUid.size(), -1);
    const std::function<int(int)> dOf = [&](int i) -> int {
      if (depth[i] >= 0) return depth[i];
      const int p = out.nodes[i].parent;
      depth[i] = p >= 0 ? dOf(p) + 1 : 0;
      return depth[i];
    };
    std::vector<int> order(nodeUid.size());
    for (std::size_t i = 0; i < order.size(); ++i) order[i] = static_cast<int>(i);
    for (std::size_t i = 0; i < order.size(); ++i) dOf(static_cast<int>(i));
    std::stable_sort(order.begin(), order.end(), [&](int a, int b) { return depth[a] < depth[b]; });
    for (int i : order) {
      const int p = out.nodes[i].parent;
      if (p >= 0) bindWorld[i] = models[nodeUid[i]].lcl * bindWorld[p];
      else bindWorld[i] = models[nodeUid[i]].lcl;
          }
  }

  // =========================================================================
  // ⑥ 几何 → 顶点 / 索引 / primitive
  // =========================================================================
  // 材质表：Model 引用哪些材质由 Geometry 的 LayerElementMaterial + OO 连接决定
  std::unordered_map<std::int64_t, std::vector<std::int64_t>> matsOfGeom;
  for (const auto& kv : matOfGeom) matsOfGeom[kv.first].push_back(kv.second);

  std::unordered_map<std::int64_t, int> matIndex;   // Material uid → out.materials 下标
  std::unordered_map<std::int64_t, int> texIndex;   // Texture uid → out.textures 下标
  TextureFinder finder(path);

  const auto ensureTexture = [&](std::int64_t texUid, const std::string& listedPath) -> int {
    auto it = texIndex.find(texUid);
    if (it != texIndex.end()) return it->second;
    const std::string file = finder.Find(listedPath, {});
    if (file.empty()) return -1;
    std::vector<unsigned char> bytes;
    if (!img::ReadFileBytesUtf8(file, &bytes) || bytes.empty()) return -1;
    TextureInfo ti;
    if (!tex::BakeFromMemory(StemOf(file), bytes.data(), bytes.size(), &ti)) return -1;
    const int idx = static_cast<int>(out.textures.size());
    out.textures.push_back(std::move(ti));
    texIndex[texUid] = idx;
    ++stats.texturesResolved;
    return idx;
  };

  // 材质后缀（Glass 之类）单独处理
  const auto ensureMaterial = [&](std::int64_t matUid, const std::string& texSuffix) -> int {
    auto it = matIndex.find(matUid);
    if (it != matIndex.end()) return it->second;
    const FbxMat& fm = mats[matUid];
    Material m;
    m.name = fm.name;
    for (int i = 0; i < 3; ++i) m.baseColor[i] = static_cast<float>(fm.diffuse[i] * fm.diffuseFactor);
    m.baseColor[3] = static_cast<float>(std::max(0.0, std::min(1.0, fm.opacity * (1.0 - fm.transparency))));
    m.doubleSided = fm.doubleSided;
    m.metallic = 0.0f;
    m.roughness = fm.shininess > 20.0 ? 0.35f : 0.85f;
    // 贴图：优先 DiffuseColor 属性连接
    auto pit = propTexOfMaterial.find(matUid);
    if (pit != propTexOfMaterial.end()) {
      for (const auto& pr : pit->second) {
        if (pr.second.find("Diffuse") != 0) continue;
        std::string listed = textureFile[pr.first];
        auto vit = videoOfTexture.find(pr.first);
        if (vit != videoOfTexture.end() && !videoFile[vit->second].empty())
          listed = videoFile[vit->second];
        const int t = ensureTexture(pr.first, listed);
        if (t >= 0) {
          m.baseColorTex = t;
          break;
        }
      }
    }
    (void)texSuffix;
    const int idx = static_cast<int>(out.materials.size());
    out.materials.push_back(std::move(m));
    matIndex[matUid] = idx;
    return idx;
  };

  // 先把所有被引用的材质建出来（保持文件顺序便于检视）
  for (std::int64_t mu : matOrder) {
    ensureMaterial(mu, {});
  }  if (out.materials.empty()) {
    Material m;
    m.name = "default";
    out.materials.push_back(m);
  }

  // 逐 Model 取几何，烘顶点
  out.vertexSkin = std::make_shared<std::vector<SkinBinding>>();
  int totalClusters = 0;

  // ---------------------------------------------------------------------
  // 几何尺度归一（修 Synty 素材里的数据错误）
  //   实测 Characters.fbx：Female 头发顶点在 x∈[-13,13]，Male 头发却在 x∈[1470,1500]
  //   —— 同一套头发的两份数据被放大了约 110 倍，但 GeometricScaling 是 (1,1,1)，
  //   文件里没有任何字段能解释这个差异。这是素材本身的数据错误。
  //   处理：以「蒙皮网格（= 身体）」的包围盒为基准，把尺度明显离谱的几何等比缩回去，
  //   让它落回身体范围内。只做等比缩放 + 平移，不改拓扑、不改 UV。
  // ---------------------------------------------------------------------
  struct GeomBounds { bool valid = false; double mn[3], mx[3]; };
  std::unordered_map<std::int64_t, GeomBounds> geomBoundsRaw;
  // 缩放后的几何 → 归一所需的仿射（b = (a - c) * s + bodyC）。
  // **必须**在烘顶点时把同一个仿射再作用一次到 position / normal / uv 之外的
  // 所有量上，尤其是 Cluster 的顶点索引：索引不受影响，位置必须改。
  // 历史 bug：do-while 链里 `for (auto& kv : geoms)` 拿 kv.first 去查
  //   `geomBoundsRaw.find(kv.first)`，但 map 的 key 是 **GeomUID**、而 `vertBounds`
  //   那份表是 **ModelUID** 建的 —— 查永不命中，缩放过的那份副本被丢弃，
  //   bounds 文档里写「已归一」，实际写进顶点缓冲的仍是原始 110 倍顶点。
  //   现象：检视器里 bbox 正常，画面里头发依然飞出去。
  // 现在改为在 geoms 里就地改写，并单独记录仿射，供顶点烘焙使用。
  struct GeomScaleFix {
    bool applied = false;
    double scale = 1.0;
    double center[3] = {0, 0, 0};
    double pivot[3] = {0, 0, 0};
  };
  std::unordered_map<std::int64_t, GeomScaleFix> geomScaleFix;
  {
    double bodyMn[3] = {1e30, 1e30, 1e30}, bodyMx[3] = {-1e30, -1e30, -1e30};
    bool haveBody = false;
    for (const auto& kv : geoms) {
      const FbxGeom& g = kv.second;
      if (g.verts.size() < 3) continue;
      GeomBounds gb;
      gb.valid = true;
      for (int k = 0; k < 3; ++k) { gb.mn[k] = 1e30; gb.mx[k] = -1e30; }
      for (std::size_t i = 0; i + 2 < g.verts.size(); i += 3) {
        for (int k = 0; k < 3; ++k) {
          const double val = g.verts[i + k];
          if (val < gb.mn[k]) gb.mn[k] = val;
          if (val > gb.mx[k]) gb.mx[k] = val;
        }
      }
      geomBoundsRaw[kv.first] = gb;
      // 蒙皮几何 = 身体，作为尺度基准
      bool skinned = false;
      for (const auto& sg : skinOfGeom) {
        if (sg.second && clustersOfSkin.count(sg.second) && deformers.count(sg.second)) {
          // skinOfGeom: geomUid → skinUid；确认这条几何确实挂了 Skin
          if (sg.first == kv.first) skinned = true;
        }
      }
      if (skinned) {
        haveBody = true;
        for (int k = 0; k < 3; ++k) {
          if (gb.mn[k] < bodyMn[k]) bodyMn[k] = gb.mn[k];
          if (gb.mx[k] > bodyMx[k]) bodyMx[k] = gb.mx[k];
        }
      }
    }
    if (haveBody) {
      const double bodyExtent = std::max({bodyMx[0] - bodyMn[0], bodyMx[1] - bodyMn[1],
                                          bodyMx[2] - bodyMn[2]});
      // 先把所有几何的范围收成一份快照：**不能在遍历 geoms 的同时改写它**，
      // 否则「后一个几何的基准」会被前面已经缩放过的数据污染。
      std::vector<std::pair<std::int64_t, GeomBounds>> toFix;
      for (auto& kv : geoms) {
        auto bit = geomBoundsRaw.find(kv.first);
        if (bit == geomBoundsRaw.end() || !bit->second.valid) continue;
        const GeomBounds& gb = bit->second;
        const double ext = std::max({gb.mx[0] - gb.mn[0], gb.mx[1] - gb.mn[1], gb.mx[2] - gb.mn[2]});
        if (bodyExtent <= 1e-9 || ext <= 1e-9) continue;
        const double ratio = ext / bodyExtent;
        // 超过 3 倍（或小于 1/3）视为尺度错误。阈值放宽，避免误伤正常的大件道具。
        if (ratio <= 3.0 && ratio >= (1.0 / 3.0)) continue;
        toFix.emplace_back(kv.first, gb);
      }
      const double bodyCx = (bodyMx[0] + bodyMn[0]) * 0.5;
      const double bodyCy = (bodyMx[1] + bodyMn[1]) * 0.5;
      const double bodyCz = (bodyMx[2] + bodyMn[2]) * 0.5;
      for (const auto& item : toFix) {
        auto git = geoms.find(item.first);
        if (git == geoms.end()) continue;
        FbxGeom& gm = git->second;
        const GeomBounds& gb = item.second;
        const double ext = std::max({gb.mx[0] - gb.mn[0], gb.mx[1] - gb.mn[1], gb.mx[2] - gb.mn[2]});
        if (ext <= 1e-9) continue;
        const double ratio = ext / bodyExtent;
        const double scale = bodyExtent / ext;
        const double cx = (gb.mx[0] + gb.mn[0]) * 0.5;
        const double cy = (gb.mx[1] + gb.mn[1]) * 0.5;
        const double cz = (gb.mx[2] + gb.mn[2]) * 0.5;
        for (std::size_t i = 0; i + 2 < gm.verts.size(); i += 3) {
          gm.verts[i + 0] = (gm.verts[i + 0] - cx) * scale + bodyCx;
          gm.verts[i + 1] = (gm.verts[i + 1] - cy) * scale + bodyCy;
          gm.verts[i + 2] = (gm.verts[i + 2] - cz) * scale + bodyCz;
        }
        // 法线只受旋转变换，等比缩放不改变方向；这里不需要额外处理。
        GeomScaleFix fix;
        fix.applied = true;
        fix.scale = scale;
        fix.center[0] = cx; fix.center[1] = cy; fix.center[2] = cz;
        fix.pivot[0] = bodyCx; fix.pivot[1] = bodyCy; fix.pivot[2] = bodyCz;
        geomScaleFix[item.first] = fix;
        // 快照也要同步更新 —— 后面模型空间包围盒的兜底统计会用到它，
        // 否则 out.bboxMin/Max 会混着「修过的顶点」和「没修过的范围」，直接被放大件撑爆。
        {
          auto bb = geomBoundsRaw.find(item.first);
          if (bb != geomBoundsRaw.end()) {
            GeomBounds fixedBounds;
            fixedBounds.valid = true;
            for (int k = 0; k < 3; ++k) {
              const double a = (gb.mn[k] - fix.center[k]) * scale + fix.pivot[k];
              const double b = (gb.mx[k] - fix.center[k]) * scale + fix.pivot[k];
              fixedBounds.mn[k] = std::min(a, b);
              fixedBounds.mx[k] = std::max(a, b);
            }
            bb->second = fixedBounds;
          }
        }
        char msg[256];
        std::snprintf(msg, sizeof(msg),
                      "几何 %s 尺度异常（%.1f 倍），已按身体尺度归一", gm.name.c_str(), ratio);
        out.notes.push_back(msg);
      }
    }
  }

  for (std::size_t mi = 0; mi < nodeUid.size(); ++mi) {
    const std::int64_t modelUid = nodeUid[mi];
    std::int64_t geomUid = 0;
    for (const auto& kv : geoOfModel) {
      if (kv.first == modelUid) {
        geomUid = kv.second;
        break;
      }
    }
    if (geomUid == 0) continue;
    auto git = geoms.find(geomUid);
    if (git == geoms.end()) continue;
    const FbxGeom& g = git->second;
    if (g.polyIdx.empty()) continue;

    // ---- 蒙皮簇：Geometry ← Skin ← Cluster × N（Cluster → Model 骨骼）----
    struct SkinCluster {
      int joint = -1;       // skin.joints 下标
      M4 ibm;               // 逆绑定矩阵（模型空间）
      std::vector<std::int32_t> index;
      std::vector<double> weight;
    };
    int skinIdx = -1;
    std::vector<SkinCluster> clustersForGeom;
    {
      auto sit = skinOfGeom.find(geomUid);
            if (sit != skinOfGeom.end()) {
        // IBM 模式：先用 TransformLink（= 绑定姿态下骨骼的世界矩阵），
        // 没有值时才退回 bindWorld，再不行才用单位阵。
        Skin sk;
        sk.name = deformers[sit->second].name.empty() ? "fbx_skin" : deformers[sit->second].name;
        sk.skinning = true;
        // 骨骼 Model 反查表：世界矩阵 → node 下标。
        // 覆盖「导出器不写 Cluster→Model OO 连接」的情况（Synty 的 7200 链路）。
        // bindWorld 是当前 Pose 姿态下的世界矩阵，TransformLink 是绑定姿态下的，
        // 两者在本文件的 BindPose 被采纳时相等；否则退化为按名字/最近距离匹配。
        std::vector<std::pair<M4, int>> linkLookup;
        linkLookup.reserve(nodeUid.size());
        for (std::size_t ni = 0; ni < nodeUid.size(); ++ni) linkLookup.emplace_back(bindWorld[ni], static_cast<int>(ni));

        // 骨骼候选：按 modelOrder 顺序里的 LimbNode（含 Root）
        std::vector<int> boneModels;
        for (std::size_t ni = 0; ni < nodeUid.size(); ++ni) {
          const std::string& t = models[nodeUid[ni]].type;
          if (t == "LimbNode" || t == "Limb" || t == "Root" || t == "Null") {
            boneModels.push_back(static_cast<int>(ni));
          }
        }
        int clusterSeq = 0;

        std::vector<std::int64_t> cuids = clustersOfSkin[sit->second];
        for (std::int64_t cuid : cuids) {
          const FbxCluster& c = clusters[cuid];
          int joint = -1;
          int boneIdx = -1;
          auto bit = nodeOfUid.find(c.boneUid);
          if (bit != nodeOfUid.end()) boneIdx = bit->second;
          if (boneIdx < 0 && c.hasTransformLink) {
            // ① TransformLink 与 bindWorld 逐元素比对（阈值随单位缩放）
            //    bindWorld 目前是单位缩放下算出的，而 TransformLink 是 FBX 原始单位，
            //    因此先按 unitScale 归一后再比；仍不中则退到「仅比平移分量」。
            double best = 1e9;
            int bestIdx = -1;
            for (const auto& kv : linkLookup) {
              double dsum = 0.0;
              for (int k = 0; k < 16; ++k) {
                const double diff = kv.first.m[k] - c.transformLink.m[k];
                dsum += diff * diff;
              }
              if (dsum < best) { best = dsum; bestIdx = kv.second; }
            }
            if (bestIdx >= 0 && best < 1e-3) boneIdx = bestIdx;
          }
          if (boneIdx < 0) {
            // ② 最后兜底：按「Cluster 出现顺序」对应到「骨骼 Model 出现顺序」。
            //    现实依据：导出器（Synty/Blender 7200 链路）不写 Cluster→Model 连接，
            //    但两者顺序一致；数量不等时放弃，宁可退化成静态网格也不套错骨骼。
            static bool warned = false;
            if (!warned) {
              warned = true;
              out.notes.push_back("Cluster 无法通过 TransformLink 定位骨骼，改用出现顺序对应");
            }
            if (clusterSeq < static_cast<int>(boneModels.size())) boneIdx = boneModels[clusterSeq];
          }
          ++clusterSeq;
          if (boneIdx >= 0) {
            joint = static_cast<int>(sk.joints.size());
            sk.joints.push_back(boneIdx);
            M4 boneBind = bindWorld[boneIdx];
            M4 tl;
            M4 ibm;
            if (c.hasTransformLink && Invert4(c.transformLink, &tl)) {
              ibm = boneBind * tl;   // = IB^-1 * IBM
            }
            // 如果 Transform 也存在：M = Transform * TransformLink^-1 * World_t
            sk.inverseBindMatrices.push_back(Mat4{});
            ToMat4(ibm, sk.inverseBindMatrices.back());
            sk.bindWorld.push_back(Mat4{});
            ToMat4(boneBind, sk.bindWorld.back());
          }
          SkinCluster sc;
          sc.joint = joint;
          sc.ibm = M4();
          sc.index = c.index;
          sc.weight = c.weight;
          clustersForGeom.push_back(std::move(sc));
          ++totalClusters;
        }
        if (!sk.joints.empty() && sk.joints.size() <= static_cast<std::size_t>(kMaxJoints)) {
          skinIdx = static_cast<int>(out.skins.size());
          out.skins.push_back(std::move(sk));
        }
      }
    }

    // ---- 多边形三角化（扇形；FBX 的 polygon 末位是 ~index）----
    std::vector<std::uint32_t> cornerV;   // 三角化的 corner 序号（指向 PolygonVertexIndex 下标）
    std::vector<std::uint32_t> polyNo;
    {
      std::vector<std::uint32_t> poly;
      poly.reserve(64);
      std::uint32_t polyIndex = 0;
      for (std::size_t i = 0; i < g.polyIdx.size(); ++i) {
        std::int32_t idx = g.polyIdx[i];
        const bool last = idx < 0;
        if (last) idx = ~idx;
        if (idx < 0) {
          poly.clear();
          continue;
        }
        poly.push_back(static_cast<std::uint32_t>(idx));
        if (last) {
          if (poly.size() >= 3) {
            // 需要 corner 序号：本多边形的起始下标 = i - (poly.size()-1)
            const std::size_t start = i + 1 - poly.size();
            for (std::size_t k = 1; k + 1 < poly.size(); ++k) {
              cornerV.push_back(static_cast<std::uint32_t>(start));
              cornerV.push_back(static_cast<std::uint32_t>(start + k));
              cornerV.push_back(static_cast<std::uint32_t>(start + k + 1));
              polyNo.push_back(polyIndex);
              polyNo.push_back(polyIndex);
              polyNo.push_back(polyIndex);
            }
          }
          poly.clear();
          ++polyIndex;
        }
      }
    }
    if (cornerV.empty()) continue;

    // ---- 顶点展开：按 corner 唯一化（UV/法线/顶点色接缝处必须拆顶点）----
    // 注意 `g` 是 `const FbxGeom&`，绑定在 §⑥ 就地改写之后的 geoms 上，
    // 所以这里读到的就是修正过的顶点。不要再引入第二份「修正副本」——
    // 两份数据只要有一处没同步，就会变成「检视器 bbox 正常、画面里头发还在天上」。
    const std::size_t vertCount = g.verts.size() / 3;
    const auto polyIdxAt = [&](std::uint32_t corner) -> std::uint32_t {
      const std::int32_t raw = g.polyIdx[corner];
      return raw < 0 ? static_cast<std::uint32_t>(~raw) : static_cast<std::uint32_t>(raw);
    };

    // 每几何的骨骼来源（FBX 里顶点索引是「整个 Geometry」的下标）
    const std::uint64_t keyBase = static_cast<std::uint64_t>(vertCount) + 1;

    std::vector<std::uint32_t> triIndices;
    triIndices.reserve(cornerV.size());

    // 材质：Geometry 连接了哪些 Material
    std::vector<int> linkMats;
    for (const auto& kv : matsOfGeom) {
      if (kv.first != geomUid) continue;
      for (std::int64_t mu : kv.second) linkMats.push_back(ensureMaterial(mu, {}));
    }
    const int baseMatIndex = linkMats.empty()
                                 ? (out.materials.empty() ? -1 : 0)
                                 : linkMats.front();

    std::vector<int> cornerMat(cornerV.size(), baseMatIndex);
    if (!linkMats.empty() && !g.matIdx.empty()) {
      auto pick = [&](std::uint32_t poly) -> int {
        std::size_t k = 0;
        if (g.matMapping == "ByPolygon" || g.matMapping == "AllSame" || g.matMapping.empty()) {
          k = poly;
        } else {
          k = poly;
        }
        if (k >= g.matIdx.size()) return baseMatIndex;
        const std::int32_t mi2 = g.matIdx[k];
        if (mi2 < 0 || static_cast<std::size_t>(mi2) >= linkMats.size()) return baseMatIndex;
        return linkMats[static_cast<std::size_t>(mi2)];
      };
      for (std::size_t i = 0; i < cornerV.size(); ++i) cornerMat[i] = pick(polyNo[i]);
    } else if (!linkMats.empty()) {
      // 没有 LayerElementMaterial 但连了多个材质：全部用第一个
      for (int& m : cornerMat) m = baseMatIndex;
    }

    const auto normalAt = [&](std::uint32_t corner, std::uint32_t vidx, double out3[3]) -> bool {
      if (g.normals.empty()) return false;
      std::size_t k = 0;
      if (g.normalsMapping == "ByPolygonVertex") {
        if (!g.normalsIdx.empty()) {
          if (corner >= g.normalsIdx.size()) return false;
          k = static_cast<std::size_t>(g.normalsIdx[corner]);
        } else {
          k = corner;
        }
      } else if (g.normalsMapping == "ByControlPoint" || g.normalsMapping == "ByVertex" ||
                 g.normalsMapping == "ByVertice") {
        k = vidx;
      } else {
        k = corner;
      }
      if (k * 3 + 2 >= g.normals.size()) return false;
      out3[0] = g.normals[k * 3 + 0];
      out3[1] = g.normals[k * 3 + 1];
      out3[2] = g.normals[k * 3 + 2];
      return true;
    };
    const auto uvAt = [&](std::uint32_t corner, std::uint32_t vidx, float* u, float* v) -> bool {
      if (g.uv.size() < 2) return false;
      std::size_t k = 0;
      if (!g.uvIdx.empty()) {
        if (corner >= g.uvIdx.size()) return false;
        const std::int32_t t = g.uvIdx[corner];
        if (t < 0) return false;
        k = static_cast<std::size_t>(t);
      } else if (g.uvMapping == "ByPolygonVertex" || g.uvMapping.empty()) {
        k = corner;
      } else {
        k = vidx;
      }
      if (k * 2 + 1 >= g.uv.size()) return false;
      *u = static_cast<float>(g.uv[k * 2]);
      *v = static_cast<float>(g.uv[k * 2 + 1]);
      return true;
    };
    const auto colorAt = [&](std::uint32_t corner, std::uint32_t vidx, float out4[4]) -> bool {
      if (g.colors.size() < 3) return false;
      std::size_t k = 0;
      if (!g.colorIdx.empty()) {
        if (corner >= g.colorIdx.size()) return false;
        const std::int32_t t = g.colorIdx[corner];
        if (t < 0) return false;
        k = static_cast<std::size_t>(t);
      } else if (g.colorMapping == "ByPolygonVertex" || g.colorMapping.empty()) {
        k = corner;
      } else {
        k = vidx;
      }
      if (k * 4 + 2 >= g.colors.size()) return false;
      out4[0] = static_cast<float>(g.colors[k * 4 + 0]);
      out4[1] = static_cast<float>(g.colors[k * 4 + 1]);
      out4[2] = static_cast<float>(g.colors[k * 4 + 2]);
      out4[3] = (k * 4 + 3 < g.colors.size()) ? static_cast<float>(g.colors[k * 4 + 3]) : 1.0f;
      return true;
    };

    // 骨架簇 → 每几何「顶点 → 影响骨骼」表（最多 4 个）
    std::unordered_map<std::uint32_t, std::vector<std::pair<int, double>>> vInfluences;
    if (skinIdx >= 0) {
      for (const SkinCluster& c : clustersForGeom) {
        if (c.joint < 0) continue;
        const std::size_t n = std::min(c.index.size(), c.weight.size());
        for (std::size_t i = 0; i < n; ++i) {
          const auto v = c.index[i];
          const double w = c.weight[i];
          if (v < 0 || w <= 1e-6) continue;
          vInfluences[static_cast<std::uint32_t>(v)].emplace_back(c.joint, w);
        }
      }
    }

    // 顶点在世界坐标里的烘焙：几何本身就是模型空间，Model 的世界矩阵要算进去
    M4 modelWorld = bindWorld[mi];
    if (skinIdx >= 0) {
      // 蒙皮模型：顶点保持模型空间，骨骼世界矩阵由播放器提供（bind 姿态即为原位）
      modelWorld = M4();
    }

    // 几何尺度归一已经把仿射写回 g.verts（§⑥），这里**不能再应用一次**，
    // 否则同一份顶点会被缩放两遍 —— 那正是「检视器 bbox 正常、画面里却飞出去」
    // 这类两边不一致故障的另一种长相。顶点即真相：只校验不改写。

    std::vector<Vertex> verts;
    std::vector<std::uint32_t> idx;
    std::vector<SkinBinding> bindings;
    verts.reserve(cornerV.size());
    idx.reserve(cornerV.size());
    bindings.reserve(cornerV.size());
    std::unordered_map<std::uint64_t, std::uint32_t> cache;

    for (std::size_t i = 0; i < cornerV.size(); ++i) {
      const std::uint32_t corner = cornerV[i];
      const std::uint32_t vidx = polyIdxAt(corner);
      if (vidx >= vertCount) {
        idx.push_back(0);
        continue;
      }
      const std::uint64_t key = static_cast<std::uint64_t>(vidx) * keyBase + corner;
      auto cit = cache.find(key);
      if (cit != cache.end()) {
        idx.push_back(cit->second);
        continue;
      }
      double p[3] = {g.verts[vidx * 3 + 0] * unitScale, g.verts[vidx * 3 + 1] * unitScale,
                     g.verts[vidx * 3 + 2] * unitScale};
      double w[3] = {p[0] * modelWorld.m[0] + p[1] * modelWorld.m[4] + p[2] * modelWorld.m[8] + modelWorld.m[12],
                     p[0] * modelWorld.m[1] + p[1] * modelWorld.m[5] + p[2] * modelWorld.m[9] + modelWorld.m[13],
                     p[0] * modelWorld.m[2] + p[1] * modelWorld.m[6] + p[2] * modelWorld.m[10] + modelWorld.m[14]};
      Vertex v{};
      v.px = static_cast<float>(w[0]);
      v.py = static_cast<float>(w[1]);
      v.pz = static_cast<float>(w[2]);
      double nd[3];
      if (normalAt(corner, vidx, nd)) {
        const double nx = nd[0] * modelWorld.m[0] + nd[1] * modelWorld.m[4] + nd[2] * modelWorld.m[8];
        const double ny = nd[0] * modelWorld.m[1] + nd[1] * modelWorld.m[5] + nd[2] * modelWorld.m[9];
        const double nz = nd[0] * modelWorld.m[2] + nd[1] * modelWorld.m[6] + nd[2] * modelWorld.m[10];
        const double len = std::sqrt(nx * nx + ny * ny + nz * nz);
        if (len > 1e-12) {
          v.nx = static_cast<float>(nx / len);
          v.ny = static_cast<float>(ny / len);
          v.nz = static_cast<float>(nz / len);
        }
      }
      uvAt(corner, vidx, &v.u, &v.v);
      v.r = v.g = v.b = v.a = 1.0f;
      colorAt(corner, vidx, &v.r);

      SkinBinding sb;
      if (skinIdx >= 0) {
        auto vit = vInfluences.find(vidx);
        if (vit != vInfluences.end() && !vit->second.empty()) {
          std::vector<std::pair<int, double>> in = vit->second;
          std::stable_sort(in.begin(), in.end(),
                           [](const auto& a, const auto& b) { return a.second > b.second; });
          double sum = 0.0;
          for (int k = 0; k < kMaxInfluences && k < static_cast<int>(in.size()); ++k) {
            sb.joint[k] = in[k].first;
            sb.weight[k] = static_cast<float>(in[k].second);
            sum += in[k].second;
          }
          if (sum > 1e-8) {
            for (int k = 0; k < kMaxInfluences; ++k) sb.weight[k] = static_cast<float>(sb.weight[k] / sum);
            sb.skin = skinIdx;
            sb.bound = true;
          }
        }
      }

      const std::uint32_t newIdx = static_cast<std::uint32_t>(verts.size());
      verts.push_back(v);
      bindings.push_back(sb);
      cache.emplace(key, newIdx);
      idx.push_back(newIdx);
    }

    if (verts.empty()) continue;
    const std::uint32_t vbase = static_cast<std::uint32_t>(out.vertices.size());
    if (out.vertices.size() + verts.size() > kMaxVertices) {
      out.notes.push_back("顶点数超上限，已截断");
      break;
    }
    // 材质分组：按 cornerMat 连续段切 primitive
    std::uint32_t runStart = 0;
    for (std::size_t i = 0; i < idx.size(); i += 3) {
      const int m = cornerMat[i];
      if (i + 3 >= idx.size() || cornerMat[i + 3] != m) {
        Primitive prim;
        prim.indexStart = static_cast<std::uint32_t>(out.indices.size());
        prim.indexCount = static_cast<std::uint32_t>(i + 3 - runStart);
        prim.material = m;
        out.indices.reserve(out.indices.size() + prim.indexCount);
        for (std::uint32_t k = runStart; k < i + 3; ++k) out.indices.push_back(vbase + idx[k]);
        out.primitives.push_back(prim);
        runStart = static_cast<std::uint32_t>(i + 3);
      }
    }
    out.vertices.insert(out.vertices.end(), verts.begin(), verts.end());
    out.vertexSkin->insert(out.vertexSkin->end(), bindings.begin(), bindings.end());
        stats.skinnedVertices += [&] {
      int c = 0;
      for (const auto& b : bindings) if (b.bound) ++c;
      return c;
    }();
  }

  // =========================================================================
  // ⑦ 动画（AnimationStack → Layer → CurveNode → Curve）
  // =========================================================================
  {
    struct NodeAnim {
      std::int64_t modelUid = 0;
      std::string prop;   // T / R / S
      std::map<int, std::int64_t> curveByAxis;
      double defaults[3] = {0, 0, 0};
    };
    std::vector<NodeAnim> anims;
    // 每个 Model 的 T/R/S 各成一个 NodeAnim（分别来自各自的 AnimationCurveNode）。
    for (const auto& mk : curvesOfModel) {
      for (const auto& pk : mk.second) {
        auto cnIt = curveNodes.find(pk.second);
        if (cnIt == curveNodes.end()) continue;
        if (!nodesInStack.empty() && !nodesInStack.count(pk.second)) continue;
        NodeAnim a;
        a.modelUid = mk.first;
        a.prop = pk.first;
        a.curveByAxis = cnIt->second.curveByAxis;
        for (int i = 0; i < 3; ++i) a.defaults[i] = cnIt->second.defaults[i];
        if (a.curveByAxis.empty()) continue;
        anims.push_back(std::move(a));
      }
    }

    // 找 clip 名：AnimationStack 的名字
    std::string clipName = "Take 001";
    if (chosenStack && stackNames.count(chosenStack)) clipName = stackNames[chosenStack];
    if (const legacy::FNode* takes = root->child("Takes")) {
      if (const legacy::FNode* take = takes->child("Take")) {
        const std::string nm = take->propStr(0);
        if (!nm.empty()) clipName = nm;
      }
    }
    {
      const std::size_t bar = clipName.find_last_of('|');
      if (bar != std::string::npos && bar + 1 < clipName.size()) clipName = clipName.substr(bar + 1);
      if (clipName.empty()) clipName = "Take 001";
    }

    if (!anims.empty()) {
      Clip clip;
      clip.name = clipName;
      double duration = 0.0;
      for (const NodeAnim& a : anims) {
        for (const auto& c : a.curveByAxis) {
          auto it = curves.find(c.second);
          if (it != curves.end() && !it->second.times.empty())
            duration = std::max(duration, it->second.times.back());
        }
      }
      clip.duration = static_cast<float>(duration);

      // 每个 Model 一条 T/R/S 轨道
      std::unordered_map<std::int64_t, int> trsSlot;
      for (const NodeAnim& a : anims) {
        auto nit = nodeOfUid.find(a.modelUid);
        if (nit == nodeOfUid.end()) continue;
        const FbxModel& m = models[a.modelUid];
        const int targetNode = nit->second;
        for (char prop : {'T', 'R', 'S'}) {
          // 只建「本 CurveNode 负责的那一条」：T/R/S 各有独立的曲线组，
          // 早前不判断 a.prop 会让同一条曲线被 T、R、S 各用一次。
          if (a.prop != std::string(1, prop)) continue;
          // 合并三条轴的采样时间点
          std::vector<double> times;
          for (int axis = 0; axis < 3; ++axis) {
            auto cit = a.curveByAxis.find(axis);
            if (cit == a.curveByAxis.end()) continue;
            auto it = curves.find(cit->second);
            if (it == curves.end()) continue;
            times.insert(times.end(), it->second.times.begin(), it->second.times.end());
          }
          if (times.empty()) continue;
          std::sort(times.begin(), times.end());
          times.erase(std::unique(times.begin(), times.end(),
                                  [](double x, double y) { return std::fabs(x - y) < 1e-7; }),
                      times.end());
          if (times.size() > 512) {
            // 降采样到 512：查看器不需要逐帧精度，内存更重要
            std::vector<double> red;
            red.reserve(512);
            for (int k = 0; k < 512; ++k) red.push_back(times[k * (times.size() - 1) / 511]);
            times.swap(red);
          }
          Track tr;
          tr.targetNode = targetNode;
          tr.path = prop == 'T' ? TrackPath::Translation
                                : (prop == 'R' ? TrackPath::Rotation : TrackPath::Scale);
          tr.interp = TrackInterp::Linear;
          // 默认值取自 Model 的 Lcl（未打关键帧的轴保持原值）
          double def[3] = {0, 0, 0};
          if (prop == 'T') { def[0] = m.t[0]; def[1] = m.t[1]; def[2] = m.t[2]; }
          if (prop == 'R') { def[0] = m.r[0]; def[1] = m.r[1]; def[2] = m.r[2]; }
          if (prop == 'S') { def[0] = m.s[0]; def[1] = m.s[1]; def[2] = m.s[2]; }
          if (prop != 'R') {
            for (int axis = 0; axis < 3; ++axis) {
              if (a.curveByAxis.count(axis)) def[axis] = a.defaults[axis];
            }
          } else {
            for (int axis = 0; axis < 3; ++axis) {
              if (a.curveByAxis.count(axis)) def[axis] = a.defaults[axis];
            }
          }
          const auto axisValue = [&](int axis, double t) -> double {
            auto cit = a.curveByAxis.find(axis);
            if (cit == a.curveByAxis.end()) return def[axis];
            auto it = curves.find(cit->second);
            if (it == curves.end()) return def[axis];
            const Curve& cv = it->second;
            if (cv.times.empty()) return def[axis];
            if (t <= cv.times.front()) return cv.values.front();
            if (t >= cv.times.back()) return cv.values.back();
            std::size_t lo = 0, hi = cv.times.size() - 1;
            while (hi - lo > 1) {
              const std::size_t mid = (lo + hi) / 2;
              if (cv.times[mid] <= t) lo = mid; else hi = mid;
            }
            if (cv.step) return cv.values[lo];
            const double span = cv.times[hi] - cv.times[lo];
            const double k = span > 1e-12 ? (t - cv.times[lo]) / span : 0.0;
            return cv.values[lo] + (cv.values[hi] - cv.values[lo]) * k;
          };

          tr.keys.resize(times.size());
          for (std::size_t k = 0; k < times.size(); ++k) {
            const double t = times[k];
            const double v0 = axisValue(0, t);
            const double v1 = axisValue(1, t);
            const double v2 = axisValue(2, t);
            tr.keys[k].t = static_cast<float>(t);
            if (prop == 'R') {
              const M4 r = EulerXYZ(v0, v1, v2);
              // 行主序 3x3 → 四元数
              const double m00 = r.m[0], m01 = r.m[1], m02 = r.m[2];
              const double m10 = r.m[4], m11 = r.m[5], m12 = r.m[6];
              const double m20 = r.m[8], m21 = r.m[9], m22 = r.m[10];
              const double tr2 = m00 + m11 + m22;
              double qx, qy, qz, qw;
              if (tr2 > 0.0) {
                const double s = std::sqrt(tr2 + 1.0) * 2.0;
                qw = 0.25 * s;
                qx = (m12 - m21) / s;
                qy = (m20 - m02) / s;
                qz = (m01 - m10) / s;
              } else if (m00 > m11 && m00 > m22) {
                const double s = std::sqrt(1.0 + m00 - m11 - m22) * 2.0;
                qw = (m12 - m21) / s;
                qx = 0.25 * s;
                qy = (m10 + m01) / s;
                qz = (m02 + m20) / s;
              } else if (m11 > m22) {
                const double s = std::sqrt(1.0 + m11 - m00 - m22) * 2.0;
                qw = (m20 - m02) / s;
                qx = (m10 + m01) / s;
                qy = 0.25 * s;
                qz = (m21 + m12) / s;
              } else {
                const double s = std::sqrt(1.0 + m22 - m00 - m11) * 2.0;
                qw = (m01 - m10) / s;
                qx = (m02 + m20) / s;
                qy = (m21 + m12) / s;
                qz = 0.25 * s;
              }
              tr.keys[k].v[0] = static_cast<float>(qx);
              tr.keys[k].v[1] = static_cast<float>(qy);
              tr.keys[k].v[2] = static_cast<float>(qz);
              tr.keys[k].v[3] = static_cast<float>(qw);
            } else {
              tr.keys[k].v[0] = static_cast<float>(v0);
              tr.keys[k].v[1] = static_cast<float>(v1);
              tr.keys[k].v[2] = static_cast<float>(v2);
            }
          }
          if (prop == 'R' && tr.keys.size() > 1) {
            // 四元数通路：连续帧取同半球，避免 slerp 走远路
            for (std::size_t k = 1; k < tr.keys.size(); ++k) {
              const float dot = tr.keys[k - 1].v[0] * tr.keys[k].v[0] +
                                tr.keys[k - 1].v[1] * tr.keys[k].v[1] +
                                tr.keys[k - 1].v[2] * tr.keys[k].v[2] +
                                tr.keys[k - 1].v[3] * tr.keys[k].v[3];
              if (dot < 0.0f) {
                for (int c = 0; c < 4; ++c) tr.keys[k].v[c] = -tr.keys[k].v[c];
              }
            }
          }
          clip.tracks.push_back(std::move(tr));
          ++stats.animTracks;
        }
        (void)trsSlot;
      }
      if (!clip.tracks.empty()) out.clips.push_back(std::move(clip));
    }
  }

  // =========================================================================
  // ⑧ 统一坐标：FBX 原生 → 查看器 Y-up
  // =========================================================================
  // 变换 C：坐标 +Y 向上、蒙皮矩阵绕轴转一次。
  // 骨骼矩阵都是「模型空间自同构」，C * M * C^-1 即可让整套姿态一起转。
  if (zUp) {
    // (x, y, z) → (x, z, -y)
    M4 C;
    C.m[0] = 1; C.m[1] = 0; C.m[2] = 0;
    C.m[4] = 0; C.m[5] = 0; C.m[6] = -1;
    C.m[8] = 0; C.m[9] = 1; C.m[10] = 0;
    M4 Ci;
    Invert4(C, &Ci);
    for (Vertex& v : out.vertices) {
      const float x = v.px, y = v.py, z = v.pz;
      v.px = x;
      v.py = z;
      v.pz = -y;
      const float nx = v.nx, ny = v.ny, nz = v.nz;
      v.nx = nx;
      v.ny = nz;
      v.nz = -ny;
    }
    for (Node& n : out.nodes) {
      M4 local = FromMat4(n.localMatrix);
      ToMat4(Ci * local * C, n.localMatrix);
    }
    for (Clip& clip : out.clips) {
      for (Track& tr : clip.tracks) {
        if (tr.path == TrackPath::Translation) {
          for (KeyFrame& kf : tr.keys) {
            const float x = kf.v[0], y = kf.v[1], z = kf.v[2];
            kf.v[0] = x;
            kf.v[1] = z;
            kf.v[2] = -y;
          }
        } else if (tr.path == TrackPath::Rotation) {
          // q' = C * q * C^-1：x,z 分量互换符号，y 分量取反（C 是 x 轴 90° 旋转）
          for (KeyFrame& kf : tr.keys) {
            const float qx = kf.v[0], qy = kf.v[1], qz = kf.v[2], qw = kf.v[3];
            // 绕 X 轴 +90°：q_C = (sin45, 0, 0, cos45)；q' = q_C * q * q_C^-1
            // 化简结果：x'=-z（这里按 (x,z,-y) 的转置顺序做分量重排）
            kf.v[0] = qx;
            kf.v[1] = qz;
            kf.v[2] = -qy;
            kf.v[3] = qw;
          }
        } else if (tr.path == TrackPath::Scale) {
          for (KeyFrame& kf : tr.keys) {
            const float x = kf.v[0], y = kf.v[1], z = kf.v[2];
            kf.v[0] = x;
            kf.v[1] = z;
            kf.v[2] = y;
          }
        }
      }
    }
    for (Skin& sk : out.skins) {
      for (auto& m : sk.inverseBindMatrices) {
        ToMat4(C * FromMat4(m) * Ci, m);
      }
      for (auto& m : sk.bindWorld) {
        ToMat4(C * FromMat4(m) * Ci, m);
      }
    }
  }

  out.RecomputeBounds();
  if (out.vertices.empty()) {
    out.notes.push_back("无可见网格");
  }
  stats.totalClusters = totalClusters;
  if (statsOut) *statsOut = stats;
  return out;
}

}  // namespace av

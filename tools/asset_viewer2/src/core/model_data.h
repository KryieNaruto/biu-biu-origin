// 模型数据的唯一表示 —— 加载器输出、渲染器输入的共享契约。
//
// 设计约束（改动前必读）：
//   1. 本文件及其实现**不依赖任何图形 API**。纯 CPU 数据 + 标准库。
//      这样离屏缩略图生成可以在后台线程跑，不需要 Vulkan 设备。
//   2. 所有矩阵为**行主序 float[16]**，右乘（v' = v * M），Y 轴向上，右手系。
//      与 glTF 规范一致，加载器不做坐标系转换。
//   3. 颜色在**线性空间**。glTF 的 baseColorFactor 是线性值，
//      基底色贴图是 sRGB 编码，采样时由 GPU 的 sRGB image view 自动解码。
#pragma once

#include <array>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace av {

// 行主序 4x4。用 std::array 而非 C 数组，这样可以被 vector 容器正常持有。
using Mat4 = std::array<float, 16>;

inline Mat4 Identity4() { return {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1}; }

// 单个顶点。48 字节，与 GPU 顶点布局逐字节对应（见 gpu/mesh.h）。
struct Vertex {
  float px, py, pz;   // 位置
  float nx, ny, nz;   // 法线
  float u, v;         // 纹理坐标
  float r, g, b, a;   // 顶点色（线性，默认 1,1,1,1）
};
static_assert(sizeof(Vertex) == 48, "Vertex must be 48 bytes");

// 贴图。preview 是 RGBA8 缩略版本，用于缩略图渲染与 GPU 上传。
// 全尺寸图太大（1024x1024 x74 张 ≈ 300MB），预览版足够：
// 缩略图格子最大 256px，主视图贴图已单独全尺寸上传（见 gpu/texture.cpp）。
struct TextureInfo {
  std::string name;
  int width = 0;
  int height = 0;
  bool ok = false;
  bool srgb = true;                    // baseColor 为 sRGB；normal/ORM 为 false
  int previewW = 0;
  int previewH = 0;
  std::vector<std::uint8_t> preview;   // RGBA8，previewW*previewH*4 字节
};

// 材质。索引 -1 表示没有。
struct Material {
  std::string name;
  float baseColor[4] = {0.8f, 0.8f, 0.82f, 1.0f};  // 线性
  int baseColorTex = -1;      // → textures[]
  int normalTex = -1;
  int metallicRoughnessTex = -1;
  float metallic = 0.0f;
  float roughness = 0.85f;
  bool doubleSided = false;
  bool alphaBlend = false;
  bool alphaMask = false;
  float alphaCutoff = 0.5f;
};

// 关键帧。所有通道用同一种表示，未使用的分量忽略。
struct KeyFrame {
  float t = 0.0f;          // 秒
  float v[4] = {0, 0, 0, 0};  // 平移/缩放用 xyz；旋转用 xyzw 四元数；权重用 x
};

// 动画轨道。targetNode 指向节点索引，path 区分通道。
enum class TrackPath : std::uint8_t { Translation, Rotation, Scale, Weights };

// 采样插值方式。glTF 三选一；FBX 的 KeyAttrFlags 位 0x2 对应 Step，其余按 Linear。
enum class TrackInterp : std::uint8_t { Linear, Step, Cubic };

struct Track {
  int targetNode = -1;
  TrackPath path = TrackPath::Translation;
  TrackInterp interp = TrackInterp::Linear;
  std::vector<KeyFrame> keys;
  // 仅 Cubic 使用：每帧 8 个 float（in-tangent vec4 + out-tangent vec4），
  // 顺序为 keys[0].in, keys[0].out, keys[1].in, keys[1].out ...
  // 别的插值方式下为空，采样器据此走快速路径。
  std::vector<float> tangentsInOut;
};

struct Clip {
  std::string name;
  float duration = 0.0f;
  std::vector<Track> tracks;
};

// 节点。层级 + 静态变换。蒙皮网格通过 mesh 索引引用几何。
struct Node {
  std::string name;
  int parent = -1;
  int mesh = -1;             // → meshes[]
  int skin = -1;             // → skins[]
  Mat4 localMatrix = Identity4();
  bool hasMatrix = false;
};

// 一个绘制批次：连续索引 + 一个材质。
struct Primitive {
  std::uint32_t indexStart = 0;
  std::uint32_t indexCount = 0;
  int material = -1;
  // 所属网格（→ meshes[]）。渲染时用它查该网格自己的世界矩阵，
  // 让同一份模型里尺度不同的网格（例如角色 + 手里的小斧头）各自摆放。
  int mesh = -1;
};

struct Mesh {
  std::string name;
  std::vector<Primitive> primitives;
};

// 每个顶点的蒙皮绑定（与 ModelData::vertices 同序、等长）。
// 没有骨骼的模型整表为空 —— 这比「顶点里塞合法的 0 号骨骼 + 0 权重」干净：
// 0 号骨骼是**合法取值**，不能拿它兼做「未绑定」。
struct SkinBinding {
  int skin = -1;                                       // → skins[]
  int joint[4] = {-1, -1, -1, -1};                     // skin.joints 的下标
  float weight[4] = {0.0f, 0.0f, 0.0f, 0.0f};          // 权重和归一化到 1
  bool bound = false;
};

// 蒙皮。
struct Skin {
  std::string name;
  std::vector<int> joints;       // → nodes[]
  std::vector<Mat4> inverseBindMatrices;
  int skeleton = -1;             // 根节点索引
  // BindPose 的世界矩阵（行向量约定）。FBX 的几何顶点存的是**绑定姿态**下的坐标，
  // 每帧恢复位姿时用它保证「静止姿态 = 文件里看到的形态」。
  // 逐顶点烘焙模式（把绑定姿态烘进顶点）下这里是单位阵，蒙皮矩阵直接用 IBM*World。
  std::vector<Mat4> bindWorld;
  // false = 只做「逐顶点烘焙」的静态模型（FBX 的 Pose 修复走这条路），
  // true  = 走真正的骨骼蒙皮（glTF 与 FBX 的 Deformer/Cluster）。
  bool skinning = true;
};

// 整体模型。
struct ModelData {
  std::string path;
  std::string error;          // 非空表示加载失败

  std::vector<Vertex> vertices;
  std::vector<std::uint32_t> indices;
  std::vector<Primitive> primitives;
  std::vector<Material> materials;
  std::vector<TextureInfo> textures;
  std::vector<Mesh> meshes;
  std::vector<Node> nodes;
  std::vector<Skin> skins;
  std::vector<Clip> clips;
  std::vector<int> sceneNodes;   // 场景根节点
  // 每顶点骨骼绑定。与 vertices 同长；空 = 静态模型。
  std::shared_ptr<std::vector<SkinBinding>> vertexSkin;

  // 加载期发现但被修掉的问题（例如 FBX 的绑定姿态没叠加、贴图路径失效已按文件名替换）。
  // 只在检视器里展示，不参与渲染。
  std::vector<std::string> notes;

  // 包围盒（模型空间，Y 向上）
  float bboxMin[3] = {0, 0, 0};
  float bboxMax[3] = {0, 0, 0};

  bool ok() const { return error.empty(); }
  void RecomputeBounds();

  // ★ 每个网格有自己的世界矩阵与包围盒（渲染空间 = 顶点已烘好模型空间坐标）。
  //
  // 为什么必须有这张表，而不是「整份模型统一 MakeFitMatrix」：
  //   glTF 里每个网格节点各有自己的节点变换。Anne.glb 的两个网格分别在
  //   CharacterArmature(scale=100) 与 Cube.117(scale=100) 两个**相邻**节点下，
  //   顶点坐标却是 0.01 / 0.1 量级 —— 统一归一化会把两者按同一比例缩放，
  //   但父节点的 scale 若在顶点里没被烘进去，网格之间的**相对大小**就没了。
  //   逐网格归一化保住「每个网格内部」的比例，再按「相对整模型包围盒的体积/最长边」
  //   还原网格之间的真实大小关系，这样斧头不会被放大成和人一样大。
  struct MeshDraw {
    int meshIndex = -1;          // → meshes[]
    Mat4 modelMatrix = Identity4();   // 顶点 → 渲染空间（行向量，v' = v * M）
    float bboxMin[3] = {0, 0, 0};     // 该网格在**渲染空间**里的包围盒
    float bboxMax[3] = {0, 0, 0};
  };
  std::vector<MeshDraw> meshDraws;
};

// 加载入口。按扩展名分派。
ModelData LoadModel(const std::string& path);

}  // namespace av

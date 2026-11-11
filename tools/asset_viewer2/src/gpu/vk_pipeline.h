// 3D 模型渲染管线：顶点/索引缓冲、推送常量、蒙皮 SSBO、纹理描述符。
#pragma once

#include <vulkan/vulkan.h>

#include <cstdint>
#include <string>
#include <vector>

#include "core/model_data.h"
#include "gpu/vk_context.h"

namespace av {

// 推送常量（与 model.vert/frag 的 Push 块逐字节对应）
// 注意：GLSL 侧 mat4 是列主序，上传前需转置。
struct PushConstants {
  float model[16];
  float viewProj[16];
  float normalMatrix[16];
  float baseColorFactor[4];
  float misc[4];   // x = hasTexture, y = 曝光补偿, z = 是否蒙皮, w = 保留
};

// GPU 侧每顶点的蒙皮索引/权重。与 av::Vertex 分开存：
//   1) Vertex 是「模型数据契约」，不该因为渲染方案变化而改字节布局；
//   2) 静态模型不需要这份数据，分开存可以整块省略（省显存也省上传）。
// 布局与 shader 的 attribute 4/5/6 对应：uvec4 + vec4 + uint = 36 字节（再对齐到 4）。
//
// ★ 为什么要把 skinIndex 显式放进顶点而不是在 shader 里用 gl_VertexIndex：
//   管线走 vkCmdDrawIndexed，gl_VertexIndex 是**索引缓冲里的位置**，不是顶点编号。
//   直接拿它去查 skin.skinMat[] 会取到别的顶点的骨骼矩阵 —— 不报错，只让模型扭曲。
struct GpuSkinVertex {
  std::uint32_t joints[4] = {0, 0, 0, 0};
  float weights[4] = {0.0f, 0.0f, 0.0f, 0.0f};
  std::uint32_t skinIndex = 0;   // 该顶点在蒙皮矩阵表里的槽位（= 顶点序号）
};
static_assert(sizeof(GpuSkinVertex) == 36, "GpuSkinVertex must be 36 bytes");

// 静态 fallback：权重全 0 + 索引全 0。
// 着色器里 wsum<=1e-6 时直接退回 inPos，所以这些顶点完全不受蒙皮影响。
constexpr GpuSkinVertex kNoSkinVertex{};

class GpuTexture {
 public:
  bool Create(VkContext& ctx, const std::uint8_t* rgba, int w, int h, bool srgb);
  void Destroy(VkContext& ctx);

  VkImageView View() const { return view_; }
  VkSampler Sampler() const { return sampler_; }
  VkDescriptorSet DescriptorSet() const { return descSet_; }
  void SetDescriptor(VkDescriptorSet ds) { descSet_ = ds; }
  bool Valid() const { return view_ != VK_NULL_HANDLE; }

 private:
  VkImage image_ = VK_NULL_HANDLE;
  VkDeviceMemory mem_ = VK_NULL_HANDLE;
  VkImageView view_ = VK_NULL_HANDLE;
  VkSampler sampler_ = VK_NULL_HANDLE;
  VkDescriptorSet descSet_ = VK_NULL_HANDLE;
};

// 一个模型在 GPU 上的表示
class GpuModel {
 public:
  bool Upload(VkContext& ctx, const ModelData& md);
  void Destroy(VkContext& ctx);
  std::vector<GpuTexture>& Textures() { return textures_; }
  bool Valid() const { return vertexBuffer_ != VK_NULL_HANDLE; }

  VkBuffer VertexBuffer() const { return vertexBuffer_; }
  VkBuffer IndexBuffer() const { return indexBuffer_; }
  std::uint32_t IndexCount() const { return indexCount_; }

  // ---- 蒙皮 ----
  bool Skinned() const { return skinVertexBuffer_ != VK_NULL_HANDLE; }
  VkBuffer SkinVertexBuffer() const { return skinVertexBuffer_; }
  VkBuffer SkinMatrixBuffer() const { return skinMatrixBuffer_; }
  std::uint32_t VertexCount() const { return vertexCount_; }
  std::uint32_t SkinVertexCount() const { return skinVertexCount_; }
  std::uint32_t SkinMatrixCount() const { return skinMatrixCount_; }

  // 更新每顶点的骨骼索引/权重（只有换模型时才需要，播放期间不变）
  bool UploadSkinVertexBinding(VkContext& ctx, const std::vector<GpuSkinVertex>& bindings);
  // 每帧更新蒙皮矩阵表。矩阵数必须与 SkinMatrixCount() 一致。
  // 数据布局：outMats[v*64 + k*16]，即「每顶点 4 个 mat4」。
  bool UpdateSkinMatrices(VkContext& ctx, const std::vector<float>& matrices);

  // 两张 buffer 的最新描述符（由 RenderPipeline::PrepareModel 分配并写入）
  VkDescriptorSet SkinVertexDescriptor() const { return skinVertexDesc_; }
  VkDescriptorSet SkinMatrixDescriptor() const { return skinMatrixDesc_; }
  void SetSkinDescriptors(VkDescriptorSet v, VkDescriptorSet m) {
    skinVertexDesc_ = v;
    skinMatrixDesc_ = m;
  }

 private:
  friend class RenderPipeline;

  // 建一张 device-local + host-visible 的描述符缓冲（SSBO）。
  // 用 host-visible 是刻意的：蒙皮矩阵每帧都要写，走 staging 会多一次拷贝
  // 和一次 fence 等待；数据量很小（顶点数 × 256 字节，典型 7k 顶点 ≈ 1.8 MB），
  // 直接映射写入最省事。GPU 只读，访问模式与 UBO 相近。
  bool CreateHostBuffer(VkContext& ctx, VkDeviceSize size, VkBuffer* buf, VkDeviceMemory* mem,
                        void** mapped);
  // 按容量重建（不足才调）。旧缓冲会被 unmap→destroy→free，并记下新的容量。
  bool ReallocHostBuffer(VkContext& ctx, VkDeviceSize size, VkBuffer* buf, VkDeviceMemory* mem,
                         void** mapped, VkDeviceSize* capacityBytes);
  void WriteBuffer(const void* src, VkDeviceSize size, void* mapped);

  VkBuffer vertexBuffer_ = VK_NULL_HANDLE;
  VkDeviceMemory vertexMem_ = VK_NULL_HANDLE;
  VkBuffer indexBuffer_ = VK_NULL_HANDLE;
  VkDeviceMemory indexMem_ = VK_NULL_HANDLE;
  std::uint32_t indexCount_ = 0;
  std::uint32_t vertexCount_ = 0;
  std::vector<GpuTexture> textures_;

  // 蒙皮绑定（输入）：每顶点 4 个 uvec4+vec4，只在换模型时上传
  VkBuffer skinVertexBuffer_ = VK_NULL_HANDLE;
  VkDeviceMemory skinVertexMem_ = VK_NULL_HANDLE;
  void* skinVertexMapped_ = nullptr;
  std::uint32_t skinVertexCount_ = 0;
  // ★ 已分配容量（字节）。**必须记**：这两个 buffer 按「够用就复用、不够才重建」
  //   的方式管理，没有容量就无法判断「够不够」。早期写法是只看句柄是否为
  //   VK_NULL_HANDLE —— 于是 Upload() 里先用 vertices.size() 建好，
  //   UpdateSkinMatrices 再按同一个 size 写，看似正好；但只要有一次传入的
  //   数组比首次的大（例如先建了小的、后来换了更大的模型没走 Destroy），
  //   WriteBuffer 就会往**映射范围之外**写 —— 表现为随机 0xC0000005，
  //   而且崩的地方离出错的调用很远（堆被踩坏后才炸）。
  VkDeviceSize skinVertexBytes_ = 0;

  // 蒙皮矩阵（输出）：每顶点 4 个 mat4，每帧更新
  VkBuffer skinMatrixBuffer_ = VK_NULL_HANDLE;
  VkDeviceMemory skinMatrixMem_ = VK_NULL_HANDLE;
  void* skinMatrixMapped_ = nullptr;
  std::uint32_t skinMatrixCount_ = 0;
  VkDeviceSize skinMatrixBytes_ = 0;

  VkDescriptorSet skinVertexDesc_ = VK_NULL_HANDLE;
  VkDescriptorSet skinMatrixDesc_ = VK_NULL_HANDLE;
};

class RenderPipeline {
 public:
  // renderPass 由调用方提供。useDepth=false 时管线不带深度附件（缩略图用）。
  bool Create(VkContext& ctx, VkRenderPass renderPass, bool useDepth = true);
  void Destroy(VkContext& ctx);

  // 每帧调用：清空上一帧暂存的描述符集
  void BeginFrame(VkContext& ctx);

  // 上传模型后调用，为每个有效贴图分配描述符集，并（若有蒙皮）给两张 SSBO 分配描述符
  void PrepareModel(VkContext& ctx, GpuModel& model);

  // 归还模型占用的描述符集（不销毁 buffer/贴图）。
  // 必须在 GpuModel::Destroy **之前**调用，否则池里会留下指向已释放
  // imageView 的悬空描述符集。池带 FREE_DESCRIPTOR_SET_BIT，可以单独归还。
  void ReleaseModelDescriptors(VkContext& ctx, GpuModel& model);

  // 绘制整个模型。modelMatrix / viewProj 为**行主序** float[16]。
  // 蒙皮矩阵由 GpuModel 自己的 skinMatrixBuffer_ 提供，本函数不碰内容。
  //
  // ★ perPrimitiveModel（可选）：与 md.primitives 等长时，第 i 个 primitive 用
  //   perPrimitiveModel[i] 代替 modelMatrix。调用方负责把「逐网格矩阵 × 相机自转
  //   × MakeFitMatrix」**合成好**再传进来。
  //   为什么矩阵合成必须由调用方做、而不是本函数从 md.meshDraws 再乘一次：
  //   md.meshDraws[].bboxMin/Max **已经是** meshDraws[].modelMatrix 作用之后的结果，
  //   渲染端若再乘一次就是二次变换（角色被放大 52 倍、糊满视口）。
  //   矩阵只应被应用一次 —— 所以这里只接受「最终矩阵」，不接受「待叠加的增量」。
  void DrawModel(VkContext& ctx, VkCommandBuffer cb, GpuModel& model, const ModelData& md,
                 const float modelMatrix[16], const float viewProj[16], float exposure = 1.0f,
                 const std::vector<float>* perPrimitiveModel = nullptr);

  VkPipeline Pipeline() const { return pipeline_; }
  VkDescriptorSet WhiteDescriptor() const { return whiteTex_.DescriptorSet(); }
  const std::string& Error() const { return error_; }

 private:
  VkDescriptorSet AllocateSet(VkContext& ctx, int setIndex = 0);
  void WriteStorageBuffer(VkDescriptorSet ds, std::uint32_t binding, VkBuffer buf,
                          VkDeviceSize range);
  void WriteImage(VkDescriptorSet ds, std::uint32_t binding, const GpuTexture& tex);

  VkPipeline pipeline_ = VK_NULL_HANDLE;
  VkPipelineLayout layout_ = VK_NULL_HANDLE;
  // 三个独立的 set layout（贴图 / 蒙皮绑定 / 蒙皮矩阵）。
  // setLayout_ 保留为 set 0 的别名，白纹理那条老路径只用到它。
  VkDescriptorSetLayout setLayouts_[3] = {VK_NULL_HANDLE, VK_NULL_HANDLE, VK_NULL_HANDLE};
  VkDescriptorSetLayout setLayout_ = VK_NULL_HANDLE;
  VkDescriptorPool descPool_ = VK_NULL_HANDLE;
  VkDevice device_ = VK_NULL_HANDLE;   // 描述符写操作的缓存句柄（Create 时记下）
  GpuTexture whiteTex_;
  std::string error_;
};

}  // namespace av

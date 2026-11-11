// Vulkan 渲染管线实现。
#include "gpu/vk_pipeline.h"

#include <windows.h>

#include <cstddef>
#include <cstring>
#include <fstream>
#include <vector>

#include "loaders/wic_util.h"

namespace av {
namespace {

// 读 SPIR-V 文件（相对 exe 目录的 shaders/）
std::vector<std::uint32_t> ReadSpv(const std::string& relPath) {
  // 找 exe 所在目录
  char exePath[MAX_PATH] = {0};
  GetModuleFileNameA(nullptr, exePath, MAX_PATH);
  std::string dir(exePath);
  const std::size_t slash = dir.find_last_of("\\/");
  if (slash != std::string::npos) dir = dir.substr(0, slash + 1);
  const std::string full = dir + "shaders\\" + relPath;

  std::vector<unsigned char> bytes;
  if (!img::ReadFileBytesUtf8(full, &bytes) || bytes.size() % 4 != 0) return {};
  std::vector<std::uint32_t> words(bytes.size() / 4);
  std::memcpy(words.data(), bytes.data(), bytes.size());
  return words;
}

VkShaderModule CreateShaderModule(VkDevice dev, const std::vector<std::uint32_t>& code) {
  if (code.empty()) return VK_NULL_HANDLE;
  VkShaderModuleCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO;
  ci.codeSize = code.size() * 4;
  ci.pCode = code.data();
  VkShaderModule m = VK_NULL_HANDLE;
  if (vkCreateShaderModule(dev, &ci, nullptr, &m) != VK_SUCCESS) return VK_NULL_HANDLE;
  return m;
}

// 把行主序 mat（m[r*4+c]）转成 GLSL 期望的列主序（out[c*4+r]）
void ToColumnMajor(const float* in, float* out) {
  for (int r = 0; r < 4; ++r)
    for (int c = 0; c < 4; ++c) out[c * 4 + r] = in[r * 4 + c];
}

// 行主序 4x4 相乘：out = a * b（行向量约定下 v' = v * a * b）。
void MulRowMajor(const float* a, const float* b, float* out) {
  for (int r = 0; r < 4; ++r) {
    for (int c = 0; c < 4; ++c) {
      float s = 0.0f;
      for (int k = 0; k < 4; ++k) s += a[r * 4 + k] * b[k * 4 + c];
      out[r * 4 + c] = s;
    }
  }
}

// 4x4 逆转置（法线矩阵）
void InverseTranspose(const float* m, float* out) {
  // 计算 cofactor 矩阵后除以行列式。M 的上 3x3 就够，但保留 4x4 形状。
  float inv[16];
  const float* a = m;
  inv[0] = a[5]*a[10]*a[15] - a[5]*a[11]*a[14] - a[9]*a[6]*a[15] + a[9]*a[7]*a[14] + a[13]*a[6]*a[11] - a[13]*a[7]*a[10];
  inv[4] = -a[4]*a[10]*a[15] + a[4]*a[11]*a[14] + a[8]*a[6]*a[15] - a[8]*a[7]*a[14] - a[12]*a[6]*a[11] + a[12]*a[7]*a[10];
  inv[8] = a[4]*a[9]*a[15] - a[4]*a[11]*a[13] - a[8]*a[5]*a[15] + a[8]*a[7]*a[13] + a[12]*a[5]*a[11] - a[12]*a[7]*a[9];
  inv[12] = -a[4]*a[9]*a[14] + a[4]*a[10]*a[13] + a[8]*a[5]*a[14] - a[8]*a[6]*a[13] - a[12]*a[5]*a[10] + a[12]*a[6]*a[9];
  inv[1] = -a[1]*a[10]*a[15] + a[1]*a[11]*a[14] + a[9]*a[2]*a[15] - a[9]*a[3]*a[14] - a[13]*a[2]*a[11] + a[13]*a[3]*a[10];
  inv[5] = a[0]*a[10]*a[15] - a[0]*a[11]*a[14] - a[8]*a[2]*a[15] + a[8]*a[3]*a[14] + a[12]*a[2]*a[11] - a[12]*a[3]*a[10];
  inv[9] = -a[0]*a[9]*a[15] + a[0]*a[11]*a[13] + a[8]*a[1]*a[15] - a[8]*a[3]*a[13] - a[12]*a[1]*a[11] + a[12]*a[3]*a[9];
  inv[13] = a[0]*a[9]*a[14] - a[0]*a[10]*a[13] - a[8]*a[1]*a[14] + a[8]*a[2]*a[13] + a[12]*a[1]*a[10] - a[12]*a[2]*a[9];
  inv[2] = a[1]*a[6]*a[15] - a[1]*a[7]*a[14] - a[5]*a[2]*a[15] + a[5]*a[3]*a[14] + a[13]*a[2]*a[7] - a[13]*a[3]*a[6];
  inv[6] = -a[0]*a[6]*a[15] + a[0]*a[7]*a[14] + a[4]*a[2]*a[15] - a[4]*a[3]*a[14] - a[12]*a[2]*a[7] + a[12]*a[3]*a[6];
  inv[10] = a[0]*a[5]*a[15] - a[0]*a[7]*a[13] - a[4]*a[1]*a[15] + a[4]*a[3]*a[13] + a[12]*a[1]*a[7] - a[12]*a[3]*a[5];
  inv[14] = -a[0]*a[5]*a[14] + a[0]*a[6]*a[13] + a[4]*a[1]*a[14] - a[4]*a[2]*a[13] - a[12]*a[1]*a[6] + a[12]*a[2]*a[5];
  inv[3] = -a[1]*a[6]*a[11] + a[1]*a[7]*a[10] + a[5]*a[2]*a[11] - a[5]*a[3]*a[10] - a[9]*a[2]*a[7] + a[9]*a[3]*a[6];
  inv[7] = a[0]*a[6]*a[11] - a[0]*a[7]*a[10] - a[4]*a[2]*a[11] + a[4]*a[3]*a[10] + a[8]*a[2]*a[7] - a[8]*a[3]*a[6];
  inv[11] = -a[0]*a[5]*a[11] + a[0]*a[7]*a[9] + a[4]*a[1]*a[11] - a[4]*a[3]*a[9] - a[8]*a[1]*a[7] + a[8]*a[3]*a[5];
  inv[15] = a[0]*a[5]*a[10] - a[0]*a[6]*a[9] - a[4]*a[1]*a[10] + a[4]*a[2]*a[9] + a[8]*a[1]*a[6] - a[8]*a[2]*a[5];

  float det = a[0] * inv[0] + a[1] * inv[4] + a[2] * inv[8] + a[3] * inv[12];
  if (det == 0.0f) {
    std::memcpy(out, m, sizeof(float) * 16);
    return;
  }
  const float invDet = 1.0f / det;
  // out 是转置后的逆矩阵
  for (int r = 0; r < 4; ++r)
    for (int c = 0; c < 4; ++c) out[c * 4 + r] = inv[r * 4 + c] * invDet;
}

}  // namespace

// ---------------------------------------------------------------------------
// GpuTexture
// ---------------------------------------------------------------------------
bool GpuTexture::Create(VkContext& ctx, const std::uint8_t* rgba, int w, int h, bool srgb) {
  if (!rgba || w <= 0 || h <= 0) return false;
  const VkFormat fmt = srgb ? VK_FORMAT_R8G8B8A8_SRGB : VK_FORMAT_R8G8B8A8_UNORM;
  const VkDeviceSize bytes = static_cast<VkDeviceSize>(w) * h * 4;

  // 暂存缓冲（host visible）
  VkBuffer staging = VK_NULL_HANDLE;
  VkDeviceMemory stagingMem = VK_NULL_HANDLE;
  if (!ctx.CreateBuffer(bytes, VK_BUFFER_USAGE_TRANSFER_SRC_BIT,
                        VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                        &staging, &stagingMem)) {
    return false;
  }
  void* mapped = nullptr;
  vkMapMemory(ctx.Device(), stagingMem, 0, bytes, 0, &mapped);
  std::memcpy(mapped, rgba, static_cast<std::size_t>(bytes));
  vkUnmapMemory(ctx.Device(), stagingMem);

  if (!ctx.CreateImage2D(static_cast<std::uint32_t>(w), static_cast<std::uint32_t>(h), fmt,
                         VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT, &image_,
                         &mem_)) {
    vkDestroyBuffer(ctx.Device(), staging, nullptr);
    vkFreeMemory(ctx.Device(), stagingMem, nullptr);
    return false;
  }

  // 布局转换 + 拷贝
  VkCommandBuffer cb = ctx.BeginOneShot();
  VkImageMemoryBarrier barrier{};
  barrier.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
  barrier.oldLayout = VK_IMAGE_LAYOUT_UNDEFINED;
  barrier.newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
  barrier.srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
  barrier.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
  barrier.image = image_;
  barrier.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
  barrier.srcAccessMask = 0;
  barrier.dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
  vkCmdPipelineBarrier(cb, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0, 0,
                       nullptr, 0, nullptr, 1, &barrier);

  VkBufferImageCopy region{};
  region.bufferOffset = 0;
  region.bufferRowLength = 0;
  region.bufferImageHeight = 0;
  region.imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
  region.imageOffset = {0, 0, 0};
  region.imageExtent = {static_cast<std::uint32_t>(w), static_cast<std::uint32_t>(h), 1};
  vkCmdCopyBufferToImage(cb, staging, image_, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);

  barrier.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
  barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
  barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
  barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
  vkCmdPipelineBarrier(cb, VK_PIPELINE_STAGE_TRANSFER_BIT,
                       VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT, 0, 0, nullptr, 0, nullptr, 1,
                       &barrier);
  ctx.EndOneShot(cb);

  vkDestroyBuffer(ctx.Device(), staging, nullptr);
  vkFreeMemory(ctx.Device(), stagingMem, nullptr);

  view_ = ctx.CreateImageView(image_, fmt, VK_IMAGE_ASPECT_COLOR_BIT);

  VkSamplerCreateInfo si{};
  si.sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO;
  si.magFilter = VK_FILTER_LINEAR;
  si.minFilter = VK_FILTER_LINEAR;
  si.addressModeU = VK_SAMPLER_ADDRESS_MODE_REPEAT;
  si.addressModeV = VK_SAMPLER_ADDRESS_MODE_REPEAT;
  si.addressModeW = VK_SAMPLER_ADDRESS_MODE_REPEAT;
  si.anisotropyEnable = VK_TRUE;
  si.maxAnisotropy = 8.0f;
  si.borderColor = VK_BORDER_COLOR_INT_OPAQUE_BLACK;
  si.mipmapMode = VK_SAMPLER_MIPMAP_MODE_LINEAR;
  vkCreateSampler(ctx.Device(), &si, nullptr, &sampler_);

  return view_ != VK_NULL_HANDLE;
}

void GpuTexture::Destroy(VkContext& ctx) {
  if (sampler_) { vkDestroySampler(ctx.Device(), sampler_, nullptr); sampler_ = VK_NULL_HANDLE; }
  if (view_) { vkDestroyImageView(ctx.Device(), view_, nullptr); view_ = VK_NULL_HANDLE; }
  if (image_) { vkDestroyImage(ctx.Device(), image_, nullptr); image_ = VK_NULL_HANDLE; }
  if (mem_) { vkFreeMemory(ctx.Device(), mem_, nullptr); mem_ = VK_NULL_HANDLE; }
}

// ---------------------------------------------------------------------------
// GpuModel
// ---------------------------------------------------------------------------
bool GpuModel::Upload(VkContext& ctx, const ModelData& md) {
  // Upload 自带一次销毁（幂等：空对象时什么也不做）。
  // 调用方 UploadSelected 已经先 Destroy 过一次，这里是二重保险，
  // 保证任何路径进来都不会残留旧缓冲。
  Destroy(ctx);
  if (md.vertices.empty() || md.indices.empty()) return false;

  const VkDeviceSize vb = md.vertices.size() * sizeof(Vertex);
  const VkDeviceSize ib = md.indices.size() * sizeof(std::uint32_t);

  auto upload = [&](const void* src, VkDeviceSize size, VkBuffer* buf, VkDeviceMemory* mem,
                    VkBufferUsageFlags extra) {
    VkBuffer staging = VK_NULL_HANDLE;
    VkDeviceMemory stagingMem = VK_NULL_HANDLE;
    if (!ctx.CreateBuffer(size, VK_BUFFER_USAGE_TRANSFER_SRC_BIT,
                          VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                          &staging, &stagingMem)) {
      return false;
    }
    void* mapped = nullptr;
    // 返回值必须查：映射失败时 mapped 仍是 nullptr，紧接着的 memcpy
    // 就是「往地址 0 写」，表现为 0xC0000005 而不是任何 Vulkan 报错。
    if (vkMapMemory(ctx.Device(), stagingMem, 0, size, 0, &mapped) != VK_SUCCESS ||
        mapped == nullptr) {
      vkDestroyBuffer(ctx.Device(), staging, nullptr);
      vkFreeMemory(ctx.Device(), stagingMem, nullptr);
      return false;
    }
    std::memcpy(mapped, src, static_cast<std::size_t>(size));
    vkUnmapMemory(ctx.Device(), stagingMem);

    if (!ctx.CreateBuffer(size,
                          VK_BUFFER_USAGE_TRANSFER_DST_BIT | extra,
                          VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, buf, mem)) {
      vkDestroyBuffer(ctx.Device(), staging, nullptr);
      vkFreeMemory(ctx.Device(), stagingMem, nullptr);
      return false;
    }
    VkCommandBuffer cb = ctx.BeginOneShot();
    VkBufferCopy region{0, 0, size};
    vkCmdCopyBuffer(cb, staging, *buf, 1, &region);
    ctx.EndOneShot(cb);
    vkDestroyBuffer(ctx.Device(), staging, nullptr);
    vkFreeMemory(ctx.Device(), stagingMem, nullptr);
    return true;
  };

  if (!upload(md.vertices.data(), vb, &vertexBuffer_, &vertexMem_,
              VK_BUFFER_USAGE_VERTEX_BUFFER_BIT | VK_BUFFER_USAGE_INDEX_BUFFER_BIT)) {
    return false;
  }
  if (!upload(md.indices.data(), ib, &indexBuffer_, &indexMem_,
              VK_BUFFER_USAGE_INDEX_BUFFER_BIT | VK_BUFFER_USAGE_VERTEX_BUFFER_BIT)) {
    return false;
  }
  indexCount_ = static_cast<std::uint32_t>(md.indices.size());
  vertexCount_ = static_cast<std::uint32_t>(md.vertices.size());

  // ---- 蒙皮绑定 ----
  //
  // 静态模型也要建这两张 buffer：着色器里没有分支，统一走 SSBO。
  // 区别只在内容 —— 绑定全 0 权重、矩阵全单位阵（见下面的 fallback 填充）。
  std::vector<GpuSkinVertex> bindings(md.vertices.size(), kNoSkinVertex);
  // 每个顶点都要写上自己的槽位号，包括未绑定的顶点 —— 着色器用它查
  // skin.skinMat[inSkinIndex]，而那张表与顶点表逐项对齐。
  for (std::size_t i = 0; i < bindings.size(); ++i) {
    bindings[i].skinIndex = static_cast<std::uint32_t>(i);
  }
  if (md.vertexSkin) {
    const auto& vs = *md.vertexSkin;
    const std::size_t n = std::min(vs.size(), bindings.size());
    for (std::size_t i = 0; i < n; ++i) {
      const SkinBinding& sb = vs[i];
      if (!sb.bound) continue;
      for (int k = 0; k < 4; ++k) {
        const int j = sb.joint[k];
        bindings[i].joints[k] = j < 0 ? 0u : static_cast<std::uint32_t>(j);
        bindings[i].weights[k] = sb.weight[k] > 0.0f ? sb.weight[k] : 0.0f;
      }
    }
  }

  if (!UploadSkinVertexBinding(ctx, bindings)) return false;

  // 蒙皮矩阵：初值 = 绑定姿态（IBP 下的单位变换），播放器每帧覆盖。
  // 静态模型直接填单位阵。这里不依赖 anim 模块，保持 gpu 层不反向依赖求值器。
  {
    std::vector<float> ident(static_cast<std::size_t>(bindings.size()) * 64, 0.0f);
    for (std::size_t v = 0; v < bindings.size(); ++v) {
      for (int k = 0; k < 4; ++k) {
        float* m = &ident[v * 64 + k * 16];
        m[0] = m[5] = m[10] = m[15] = 1.0f;
      }
    }
    if (!UpdateSkinMatrices(ctx, ident)) return false;
  }

  // 贴图
  textures_.resize(md.textures.size());
  for (std::size_t i = 0; i < md.textures.size(); ++i) {
    const TextureInfo& t = md.textures[i];
    if (t.ok && !t.preview.empty() && t.previewW > 0 && t.previewH > 0) {
      textures_[i].Create(ctx, t.preview.data(), t.previewW, t.previewH, true);
    }
  }
  return true;
}

bool GpuModel::CreateHostBuffer(VkContext& ctx, VkDeviceSize size, VkBuffer* buf,
                                VkDeviceMemory* mem, void** mapped) {
  if (size == 0) size = 16;   // 不允许 0 字节 buffer
  *mapped = nullptr;
  if (!ctx.CreateBuffer(size, VK_BUFFER_USAGE_STORAGE_BUFFER_BIT,
                        VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                        buf, mem)) {
    return false;
  }
  if (vkMapMemory(ctx.Device(), *mem, 0, size, 0, mapped) != VK_SUCCESS) {
    vkDestroyBuffer(ctx.Device(), *buf, nullptr);
    vkFreeMemory(ctx.Device(), *mem, nullptr);
    *buf = VK_NULL_HANDLE;
    *mem = VK_NULL_HANDLE;
    return false;
  }
  return true;
}

void GpuModel::WriteBuffer(const void* src, VkDeviceSize size, void* mapped) {
  if (mapped == nullptr || src == nullptr || size == 0) return;
  std::memcpy(mapped, src, static_cast<std::size_t>(size));
}

// 按容量重建一个 host-visible buffer：先把旧的那份彻底释放（unmap → destroy → free），
// 再按新尺寸重新建。**必须先 vkDeviceWaitIdle**：旧 buffer 可能还被上一帧
// 提交的绘制命令读到，直接 destroy 属于「释放使用中的资源」。
bool GpuModel::ReallocHostBuffer(VkContext& ctx, VkDeviceSize size, VkBuffer* buf,
                                 VkDeviceMemory* mem, void** mapped,
                                 VkDeviceSize* capacityBytes) {
  if (*buf != VK_NULL_HANDLE) {
    vkDeviceWaitIdle(ctx.Device());
    if (*mapped != nullptr) {
      vkUnmapMemory(ctx.Device(), *mem);
      *mapped = nullptr;
    }
    vkDestroyBuffer(ctx.Device(), *buf, nullptr);
    vkFreeMemory(ctx.Device(), *mem, nullptr);
    *buf = VK_NULL_HANDLE;
    *mem = VK_NULL_HANDLE;
  }
  if (!CreateHostBuffer(ctx, size, buf, mem, mapped)) {
    *capacityBytes = 0;
    return false;
  }
  // CreateHostBuffer 内部会把 0 抬到 16，容量按实际分配量记。
  *capacityBytes = size == 0 ? 16 : size;
  return true;
}

bool GpuModel::UploadSkinVertexBinding(VkContext& ctx,
                                       const std::vector<GpuSkinVertex>& bindings) {
  skinVertexCount_ = static_cast<std::uint32_t>(bindings.size());
  if (skinVertexCount_ == 0) return true;
  const VkDeviceSize bytes = bindings.size() * sizeof(GpuSkinVertex);
  // 容量不足就必须重建：缓冲只增不减地复用，没记容量时这里会写到映射范围外。
  if (skinVertexBuffer_ == VK_NULL_HANDLE || skinVertexBytes_ < bytes) {
    if (!ReallocHostBuffer(ctx, bytes, &skinVertexBuffer_, &skinVertexMem_,
                           &skinVertexMapped_, &skinVertexBytes_)) {
      return false;
    }
  }
  WriteBuffer(bindings.data(), bytes, skinVertexMapped_);
  return true;
}

bool GpuModel::UpdateSkinMatrices(VkContext& ctx, const std::vector<float>& matrices) {
  skinMatrixCount_ = static_cast<std::uint32_t>(matrices.size() / 64);
  if (skinMatrixCount_ == 0) return true;
  const VkDeviceSize bytes = matrices.size() * sizeof(float);
  if (skinMatrixBuffer_ == VK_NULL_HANDLE || skinMatrixBytes_ < bytes) {
    if (!ReallocHostBuffer(ctx, bytes, &skinMatrixBuffer_, &skinMatrixMem_,
                           &skinMatrixMapped_, &skinMatrixBytes_)) {
      return false;
    }
  }
  WriteBuffer(matrices.data(), bytes, skinMatrixMapped_);
  return true;
}

void GpuModel::Destroy(VkContext& ctx) {
  // 释放前等 GPU 空闲。
  //
  // 切换模型发生在 UploadSelected 里，而它跑在每帧绘制流程的中间 ——
  // 上一帧提交的绘制命令可能仍在读 vertexBuffer_/indexBuffer_/贴图。
  // 直接 vkDestroyBuffer + vkFreeMemory 属于「释放使用中的资源」，
  // 是未定义行为（可能设备丢失）。
  if (ctx.Device() != VK_NULL_HANDLE) {
    vkDeviceWaitIdle(ctx.Device());
  }
  for (auto& t : textures_) t.Destroy(ctx);
  textures_.clear();
  if (vertexBuffer_) { vkDestroyBuffer(ctx.Device(), vertexBuffer_, nullptr); vertexBuffer_ = VK_NULL_HANDLE; }
  if (vertexMem_) { vkFreeMemory(ctx.Device(), vertexMem_, nullptr); vertexMem_ = VK_NULL_HANDLE; }
  if (indexBuffer_) { vkDestroyBuffer(ctx.Device(), indexBuffer_, nullptr); indexBuffer_ = VK_NULL_HANDLE; }
  if (indexMem_) { vkFreeMemory(ctx.Device(), indexMem_, nullptr); indexMem_ = VK_NULL_HANDLE; }
  indexCount_ = 0;
  vertexCount_ = 0;

  // 蒙皮缓冲：必须先 unmap 再 destroy/free
  if (skinVertexMapped_) {
    vkUnmapMemory(ctx.Device(), skinVertexMem_);
    skinVertexMapped_ = nullptr;
  }
  if (skinVertexBuffer_) {
    vkDestroyBuffer(ctx.Device(), skinVertexBuffer_, nullptr);
    skinVertexBuffer_ = VK_NULL_HANDLE;
  }
  if (skinVertexMem_) { vkFreeMemory(ctx.Device(), skinVertexMem_, nullptr); skinVertexMem_ = VK_NULL_HANDLE; }
  skinVertexCount_ = 0;
  skinVertexBytes_ = 0;   // 容量必须一起清零，否则复用对象时「够用」会误判

  if (skinMatrixMapped_) {
    vkUnmapMemory(ctx.Device(), skinMatrixMem_);
    skinMatrixMapped_ = nullptr;
  }
  if (skinMatrixBuffer_) {
    vkDestroyBuffer(ctx.Device(), skinMatrixBuffer_, nullptr);
    skinMatrixBuffer_ = VK_NULL_HANDLE;
  }
  if (skinMatrixMem_) { vkFreeMemory(ctx.Device(), skinMatrixMem_, nullptr); skinMatrixMem_ = VK_NULL_HANDLE; }
  skinMatrixCount_ = 0;
  skinMatrixBytes_ = 0;

  // 描述符句柄由 RenderPipeline::ReleaseModelDescriptors 归还，这里只清指针
  skinVertexDesc_ = VK_NULL_HANDLE;
  skinMatrixDesc_ = VK_NULL_HANDLE;
}

// ---------------------------------------------------------------------------
// RenderPipeline
// ---------------------------------------------------------------------------
bool RenderPipeline::Create(VkContext& ctx, VkRenderPass renderPass, bool useDepth) {
  VkDevice dev = ctx.Device();
  device_ = dev;

  // 描述符集布局：三个 **独立的 set**，每个只含一个 binding。
  //   set 0 / binding 0: 贴图（片段着色器采样）
  //   set 1 / binding 0: 每顶点骨骼索引/权重（顶点着色器只读 SSBO，换模型时才变）
  //   set 2 / binding 0: 每顶点蒙皮矩阵（顶点着色器只读 SSBO，每帧变）
  //
  // 为什么是三个 set 而不是一个 set 里三个 binding：贴图描述符集按模型各自
  // 分配，蒙皮两张表也是每模型一组，三者生命周期不完全同步。分成三个 set
  // 后换一张贴图不必重建蒙皮描述符。DrawModel 也因此一次绑定 3 个 set。
  //
  // ★ 这里曾经写成一个 set 三个 binding，但 pipeline layout 的
  // setLayoutCount 仍是 1，而 DrawModel 绑定 descriptorSetCount=3 ——
  // 驱动会去读 layout 里不存在的 set 1 / set 2，直接 0xC0000005
  // （--selftest-anim 选中有骨骼的模型必崩）。layout 与 bind 必须一起改，
  // 且要和 shaders/model.vert 里的 set 编号一致。
  VkDescriptorSetLayoutBinding bindings[3]{};
  bindings[0].binding = 0;
  bindings[0].descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  bindings[0].descriptorCount = 1;
  bindings[0].stageFlags = VK_SHADER_STAGE_FRAGMENT_BIT;
  bindings[1].binding = 0;
  bindings[1].descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
  bindings[1].descriptorCount = 1;
  bindings[1].stageFlags = VK_SHADER_STAGE_VERTEX_BIT;
  bindings[2].binding = 0;
  bindings[2].descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
  bindings[2].descriptorCount = 1;
  bindings[2].stageFlags = VK_SHADER_STAGE_VERTEX_BIT;

  for (int i = 0; i < 3; ++i) {
    VkDescriptorSetLayoutCreateInfo slci{};
    slci.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO;
    slci.bindingCount = 1;
    slci.pBindings = &bindings[i];
    if (vkCreateDescriptorSetLayout(dev, &slci, nullptr, &setLayouts_[i]) != VK_SUCCESS) {
      return false;
    }
  }
  setLayout_ = setLayouts_[0];   // 兼容只用到 set 0 的老路径（白纹理）

  VkPushConstantRange pcr{};
  pcr.stageFlags = VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT;
  pcr.offset = 0;
  pcr.size = sizeof(PushConstants);

  VkPipelineLayoutCreateInfo plci{};
  plci.sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO;
  plci.setLayoutCount = 3;
  plci.pSetLayouts = setLayouts_;
  plci.pushConstantRangeCount = 1;
  plci.pPushConstantRanges = &pcr;
  if (vkCreatePipelineLayout(dev, &plci, nullptr, &layout_) != VK_SUCCESS) return false;

  // 描述符池（先建，白纹理分配要用）
  //
  // 必须带 FREE_DESCRIPTOR_SET_BIT：不带这个标志时池不允许单独归还某个
  // 描述符集，vkFreeDescriptorSets 行为未定义（实测直接访问违例崩溃）。
  VkDescriptorPoolSize poolSizes[2]{};
  poolSizes[0].type = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  poolSizes[0].descriptorCount = 1024;
  poolSizes[1].type = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
  poolSizes[1].descriptorCount = 2048;   // 每模型 2 个（绑定表 + 矩阵表）
  VkDescriptorPoolCreateInfo dci{};
  dci.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO;
  dci.flags = VK_DESCRIPTOR_POOL_CREATE_FREE_DESCRIPTOR_SET_BIT;
  dci.maxSets = 2048;
  dci.poolSizeCount = 2;
  dci.pPoolSizes = poolSizes;
  if (vkCreateDescriptorPool(dev, &dci, nullptr, &descPool_) != VK_SUCCESS) return false;

  // 白纹理兜底（没有 baseColorTexture 的材质用它）
  {
    const std::uint8_t white[4] = {255, 255, 255, 255};
    whiteTex_.Create(ctx, white, 1, 1, false);
    if (whiteTex_.Valid()) {
      VkDescriptorSetAllocateInfo ai{};
      ai.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO;
      ai.descriptorPool = descPool_;
      ai.descriptorSetCount = 1;
      ai.pSetLayouts = &setLayouts_[0];
      VkDescriptorSet ds = VK_NULL_HANDLE;
      if (vkAllocateDescriptorSets(dev, &ai, &ds) == VK_SUCCESS) {
        whiteTex_.SetDescriptor(ds);
        VkDescriptorImageInfo dii{};
        dii.imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        dii.imageView = whiteTex_.View();
        dii.sampler = whiteTex_.Sampler();
        VkWriteDescriptorSet w{};
        w.sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
        w.dstSet = ds;
        w.dstBinding = 0;
        w.descriptorCount = 1;
        w.descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
        w.pImageInfo = &dii;
        vkUpdateDescriptorSets(dev, 1, &w, 0, nullptr);
      }
    }
  }

  // 顶点输入：binding 0 = 位置/法线/UV/顶点色，binding 1 = 骨骼索引/权重
  VkVertexInputBindingDescription vibs[2]{};
  vibs[0].binding = 0;
  vibs[0].stride = sizeof(Vertex);
  vibs[0].inputRate = VK_VERTEX_INPUT_RATE_VERTEX;
  vibs[1].binding = 1;
  vibs[1].stride = sizeof(GpuSkinVertex);
  vibs[1].inputRate = VK_VERTEX_INPUT_RATE_VERTEX;

  VkVertexInputAttributeDescription attrs[7]{};
  attrs[0] = {0, 0, VK_FORMAT_R32G32B32_SFLOAT, 0};
  attrs[1] = {1, 0, VK_FORMAT_R32G32B32_SFLOAT, offsetof(Vertex, nx)};
  attrs[2] = {2, 0, VK_FORMAT_R32G32_SFLOAT, offsetof(Vertex, u)};
  attrs[3] = {3, 0, VK_FORMAT_R32G32B32A32_SFLOAT, offsetof(Vertex, r)};
  attrs[4] = {4, 1, VK_FORMAT_R32G32B32A32_UINT, offsetof(GpuSkinVertex, joints)};
  attrs[5] = {5, 1, VK_FORMAT_R32G32B32A32_SFLOAT, offsetof(GpuSkinVertex, weights)};
  // location 6 = 蒙皮矩阵表的槽位。**不能省**：shader 里要拿它查 skin.skinMat[]，
  // 而 vkCmdDrawIndexed 下 gl_VertexIndex 是索引缓冲位置，不是顶点编号。
  attrs[6] = {6, 1, VK_FORMAT_R32_UINT, offsetof(GpuSkinVertex, skinIndex)};

  VkPipelineVertexInputStateCreateInfo vis{};
  vis.sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO;
  vis.vertexBindingDescriptionCount = 2;
  vis.pVertexBindingDescriptions = vibs;
  vis.vertexAttributeDescriptionCount = 7;
  vis.pVertexAttributeDescriptions = attrs;

  VkPipelineInputAssemblyStateCreateInfo ias{};
  ias.sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO;
  ias.topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST;

  VkPipelineViewportStateCreateInfo vps{};
  vps.sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO;
  vps.viewportCount = 1;
  vps.scissorCount = 1;

  VkPipelineRasterizationStateCreateInfo rs{};
  rs.sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO;
  rs.polygonMode = VK_POLYGON_MODE_FILL;
  rs.cullMode = VK_CULL_MODE_NONE;   // 素材里有大量反面薄片，不剔除背面
  rs.frontFace = VK_FRONT_FACE_COUNTER_CLOCKWISE;
  rs.lineWidth = 1.0f;

  VkPipelineMultisampleStateCreateInfo ms{};
  ms.sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO;
  ms.rasterizationSamples = VK_SAMPLE_COUNT_1_BIT;

  VkPipelineDepthStencilStateCreateInfo ds{};
  ds.sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO;
  ds.depthTestEnable = useDepth ? VK_TRUE : VK_FALSE;
  ds.depthWriteEnable = useDepth ? VK_TRUE : VK_FALSE;
  ds.depthCompareOp = VK_COMPARE_OP_LESS_OR_EQUAL;

  VkPipelineColorBlendAttachmentState cba{};
  cba.colorWriteMask = VK_COLOR_COMPONENT_R_BIT | VK_COLOR_COMPONENT_G_BIT |
                       VK_COLOR_COMPONENT_B_BIT | VK_COLOR_COMPONENT_A_BIT;
  cba.blendEnable = VK_FALSE;

  VkPipelineColorBlendStateCreateInfo cbs{};
  cbs.sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO;
  cbs.attachmentCount = 1;
  cbs.pAttachments = &cba;

  VkDynamicState dyn[] = {VK_DYNAMIC_STATE_VIEWPORT, VK_DYNAMIC_STATE_SCISSOR};
  VkPipelineDynamicStateCreateInfo dys{};
  dys.sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO;
  dys.dynamicStateCount = 2;
  dys.pDynamicStates = dyn;

  auto vertSpv = ReadSpv("model.vert.spv");
  auto fragSpv = ReadSpv("model.frag.spv");
  VkShaderModule vs = CreateShaderModule(dev, vertSpv);
  VkShaderModule fs = CreateShaderModule(dev, fragSpv);
  if (vs == VK_NULL_HANDLE || fs == VK_NULL_HANDLE) {
    error_ = "shader load failed (model.vert.spv / model.frag.spv)";
    if (vs) vkDestroyShaderModule(dev, vs, nullptr);
    if (fs) vkDestroyShaderModule(dev, fs, nullptr);
    return false;
  }

  VkPipelineShaderStageCreateInfo stages[2]{};
  stages[0].sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
  stages[0].stage = VK_SHADER_STAGE_VERTEX_BIT;
  stages[0].module = vs;
  stages[0].pName = "main";
  stages[1].sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
  stages[1].stage = VK_SHADER_STAGE_FRAGMENT_BIT;
  stages[1].module = fs;
  stages[1].pName = "main";

  VkGraphicsPipelineCreateInfo gpci{};
  gpci.sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO;
  gpci.stageCount = 2;
  gpci.pStages = stages;
  gpci.pVertexInputState = &vis;
  gpci.pInputAssemblyState = &ias;
  gpci.pViewportState = &vps;
  gpci.pRasterizationState = &rs;
  gpci.pMultisampleState = &ms;
  gpci.pDepthStencilState = useDepth ? &ds : nullptr;
  gpci.pColorBlendState = &cbs;
  gpci.pDynamicState = &dys;
  gpci.layout = layout_;
  gpci.renderPass = renderPass;
  gpci.subpass = 0;

  const VkResult r = vkCreateGraphicsPipelines(dev, VK_NULL_HANDLE, 1, &gpci, nullptr, &pipeline_);
  vkDestroyShaderModule(dev, vs, nullptr);
  vkDestroyShaderModule(dev, fs, nullptr);
  if (r != VK_SUCCESS) {
    error_ = "vkCreateGraphicsPipelines failed";
    return false;
  }
  return true;
}

void RenderPipeline::Destroy(VkContext& ctx) {
  whiteTex_.Destroy(ctx);
  if (pipeline_) { vkDestroyPipeline(ctx.Device(), pipeline_, nullptr); pipeline_ = VK_NULL_HANDLE; }
  if (layout_) { vkDestroyPipelineLayout(ctx.Device(), layout_, nullptr); layout_ = VK_NULL_HANDLE; }
  for (int i = 0; i < 3; ++i) {
    if (setLayouts_[i]) {
      vkDestroyDescriptorSetLayout(ctx.Device(), setLayouts_[i], nullptr);
      setLayouts_[i] = VK_NULL_HANDLE;
    }
  }
  setLayout_ = VK_NULL_HANDLE;
  if (descPool_) { vkDestroyDescriptorPool(ctx.Device(), descPool_, nullptr); descPool_ = VK_NULL_HANDLE; }
}

void RenderPipeline::BeginFrame(VkContext& ctx) { (void)ctx; }

VkDescriptorSet RenderPipeline::AllocateSet(VkContext& ctx, int setIndex) {
  if (setIndex < 0 || setIndex > 2 || setLayouts_[setIndex] == VK_NULL_HANDLE) {
    return VK_NULL_HANDLE;
  }
  VkDescriptorSetAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO;
  ai.descriptorPool = descPool_;
  ai.descriptorSetCount = 1;
  ai.pSetLayouts = &setLayouts_[setIndex];
  VkDescriptorSet ds = VK_NULL_HANDLE;
  if (vkAllocateDescriptorSets(ctx.Device(), &ai, &ds) != VK_SUCCESS) return VK_NULL_HANDLE;
  return ds;
}

void RenderPipeline::WriteImage(VkDescriptorSet ds, std::uint32_t binding, const GpuTexture& tex) {
  VkDescriptorImageInfo dii{};
  dii.imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
  dii.imageView = tex.View();
  dii.sampler = tex.Sampler();
  VkWriteDescriptorSet w{};
  w.sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
  w.dstSet = ds;
  w.dstBinding = binding;
  w.descriptorCount = 1;
  w.descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  w.pImageInfo = &dii;
  vkUpdateDescriptorSets(device_, 1, &w, 0, nullptr);
}

void RenderPipeline::WriteStorageBuffer(VkDescriptorSet ds, std::uint32_t binding, VkBuffer buf,
                                        VkDeviceSize range) {
  VkDescriptorBufferInfo dbi{};
  dbi.buffer = buf;
  dbi.offset = 0;
  dbi.range = range;
  VkWriteDescriptorSet w{};
  w.sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
  w.dstSet = ds;
  w.dstBinding = binding;
  w.descriptorCount = 1;
  w.descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
  w.pBufferInfo = &dbi;
  vkUpdateDescriptorSets(device_, 1, &w, 0, nullptr);
}

void RenderPipeline::PrepareModel(VkContext& ctx, GpuModel& model) {
  VkDevice dev = ctx.Device();
  device_ = dev;

  for (auto& t : model.Textures()) {
    if (!t.Valid() || t.DescriptorSet() != VK_NULL_HANDLE) continue;
    VkDescriptorSet ds = AllocateSet(ctx, 0);
    if (ds == VK_NULL_HANDLE) {
      // 分配失败（池耗尽）：**不能**留下 VK_NULL_HANDLE 就往下走 ——
      // DrawModel 会照样把这个空句柄绑进命令缓冲，提交无效描述符。
      // 这里保持 t 的描述符为 null，DrawModel 会回退到 whiteTex_。
      continue;
    }
    t.SetDescriptor(ds);
    WriteImage(ds, 0, t);
  }

  // ---- 蒙皮两张 SSBO 的描述符（set 1 / set 2，各自 binding 0）----
  //
  // 若无蒙皮缓冲（顶点数为 0 的极端情况），这里不分配；DrawModel 侧会读
  // SkinMatrixDescriptor()==NULL 并跳过绘制，而不是绑一个空句柄。
  model.SetSkinDescriptors(VK_NULL_HANDLE, VK_NULL_HANDLE);
  if (model.SkinVertexBuffer() != VK_NULL_HANDLE && model.SkinMatrixBuffer() != VK_NULL_HANDLE) {
    VkDescriptorSet vs = AllocateSet(ctx, 1);
    VkDescriptorSet ms = AllocateSet(ctx, 2);
    if (vs != VK_NULL_HANDLE && ms != VK_NULL_HANDLE) {
      WriteStorageBuffer(vs, 0, model.SkinVertexBuffer(),
                         VkDeviceSize(model.SkinVertexCount()) * sizeof(GpuSkinVertex));
      WriteStorageBuffer(ms, 0, model.SkinMatrixBuffer(),
                         VkDeviceSize(model.SkinMatrixCount()) * 64 * sizeof(float));
      model.SetSkinDescriptors(vs, ms);
    } else {
      // 回滚：只分配到一个时要把那个还回去，否则池会慢性泄漏
      if (vs != VK_NULL_HANDLE) vkFreeDescriptorSets(dev, descPool_, 1, &vs);
      if (ms != VK_NULL_HANDLE) vkFreeDescriptorSets(dev, descPool_, 1, &ms);
    }
  }
}

void RenderPipeline::ReleaseModelDescriptors(VkContext& ctx, GpuModel& model) {
  if (descPool_ == VK_NULL_HANDLE) return;
  // 每轮最多归还 64 个，避免按贴图数动态分配；正常模型贴图远少于此。
  VkDescriptorSet sets[64];
  std::uint32_t n = 0;
  auto flush = [&]() {
    if (n > 0) {
      vkFreeDescriptorSets(ctx.Device(), descPool_, n, sets);
      n = 0;
    }
  };
  for (auto& t : model.Textures()) {
    const VkDescriptorSet ds = t.DescriptorSet();
    if (ds == VK_NULL_HANDLE) continue;
    sets[n++] = ds;
    t.SetDescriptor(VK_NULL_HANDLE);
    if (n == 64) flush();
  }
  // 蒙皮描述符同样要归还 —— 少了这一步，反复点选骨骼模型会把
  // 2048 个 storage 描述符耗尽，之后新模型的蒙皮描述符分配失败、
  // 模型静默变成 T 形（不报错，看起来像「动画又不生效了」）。
  const VkDescriptorSet skin[2] = {model.SkinVertexDescriptor(), model.SkinMatrixDescriptor()};
  for (int i = 0; i < 2; ++i) {
    if (skin[i] == VK_NULL_HANDLE) continue;
    sets[n++] = skin[i];
    if (n == 64) flush();
  }
  flush();
  model.SetSkinDescriptors(VK_NULL_HANDLE, VK_NULL_HANDLE);
}

void RenderPipeline::DrawModel(VkContext& ctx, VkCommandBuffer cb, GpuModel& model,
                               const ModelData& md, const float modelMatrix[16],
                               const float viewProj[16], float exposure,
                               const std::vector<float>* perPrimitiveModel) {
  (void)ctx;
  if (!model.Valid() || model.IndexCount() == 0) return;
  // 蒙皮描述符缺失时整帧跳过：绑定空描述符会触发校验层报错并可能设备丢失。
  if (model.SkinVertexDescriptor() == VK_NULL_HANDLE ||
      model.SkinMatrixDescriptor() == VK_NULL_HANDLE) {
    return;
  }

  VkBuffer vbs[] = {model.VertexBuffer(), model.SkinVertexBuffer()};
  VkDeviceSize offsets[] = {0, 0};
  vkCmdBindVertexBuffers(cb, 0, 2, vbs, offsets);
  vkCmdBindIndexBuffer(cb, model.IndexBuffer(), 0, VK_INDEX_TYPE_UINT32);

  // 法线矩阵按 primitive 逐次计算（见下面的逐网格矩阵），这里不再统一预算。

  // 先画无贴图的部分，再画有贴图的（各自按 primitive 分段）
  auto& textures = model.Textures();

  // ★ 迭代器必须在整个循环期间保持有效：md.primitives 是 const 引用，
  //   但下面任何「可能让 vector 重新分配」的访问都会使 it/end 失效。
  //   这里用下标遍历而不是 range-for，把边界写成显式的 i < n，
  //   即便 md 是别人持有的对象也不会读越界。
  const std::size_t primCount = md.primitives.size();
  for (std::size_t pi = 0; pi < primCount; ++pi) {
    const Primitive& p = md.primitives[pi];
    if (p.indexCount == 0) continue;

    // ★ 逐网格变换：**由 loader 乘法，渲染端不再乘**。
    //
    //   历史（v19~v21 一直带着的错误）：这里曾把 `md.meshDraws[pi].modelMatrix`
    //   再乘一次到 modelMatrix 上，理由是「让角色和斧头各按各自尺度摆放」。
    //   但 loader 侧的 MeshDraw 定义是**一对**表示同一件事的数据：
    //     · modelMatrix   = 顶点 → 渲染空间（已含 unit 归一到 ~1 单位）
    //     · bboxMin/Max   = 该矩阵**作用之后**的包围盒（ModelData::RecomputeBounds
    //                       直接把它们当渲染空间全域包围盒）
    //   bbox 已经是「乘过 modelMatrix 的样子」，再乘一遍 modelMatrix 就是二次变换。
    //
    //   症状（用户报「斧头极小、人物极大」「人物扭曲」的真因）：
    //     · Cube.117 的 modelMatrix det≈1.4e5 ⇒ 立方根 52，角色被二次放大 52 倍，
    //       屏幕上只剩几片巨大的灰色面糊满视口；proj_probe 实测角色 NDC 角点到 ±44.8；
    //     · 斧头被放大**同一个** 52 倍，于是「斧头/人物」的比例反而没变 ——
    //       自检 [MeshScale] 量的正是比例，照样报 OK。**自检绿、画面全错。**
    //   （修复前实测 axe ndc x∈[-3.31,1.61]，char ndc x∈[-44.8,44.8]，
    //     ratio 仍是 0.4425 —— 这就是那条自检为何没能拦住它。）
    //
    //   现在：调用方（app.cpp）把「逐网格矩阵 × 相机自转 × MakeFitMatrix」合成好，
    //   通过 perPrimitiveModel 传进来；本函数只负责挑那一份、**不再叠加任何矩阵**。
    const float* primModel = modelMatrix;
    if (perPrimitiveModel && perPrimitiveModel->size() >= (pi + 1) * 16) {
      primModel = perPrimitiveModel->data() + pi * 16;
    }

    PushConstants push{};
    ToColumnMajor(primModel, push.model);
    ToColumnMajor(viewProj, push.viewProj);

    // 法线矩阵也从**合成后**的矩阵算，否则非均匀缩放会让光照错。
    float normalMat[16];
    InverseTranspose(primModel, normalMat);
    ToColumnMajor(normalMat, push.normalMatrix);

    const Material* mat = p.material >= 0 && p.material < (int)md.materials.size()
                              ? &md.materials[p.material]
                              : nullptr;
    float bc[4] = {1.0f, 1.0f, 1.0f, 1.0f};
    if (mat) {
      bc[0] = mat->baseColor[0];
      bc[1] = mat->baseColor[1];
      bc[2] = mat->baseColor[2];
      bc[3] = mat->baseColor[3];
    }
    std::memcpy(push.baseColorFactor, bc, sizeof(bc));

    // 绑定描述符集：有贴图用贴图，否则用白色兜底
    VkDescriptorSet set = whiteTex_.DescriptorSet();
    bool hasTex = false;
    if (mat && mat->baseColorTex >= 0 && mat->baseColorTex < (int)textures.size()) {
      if (textures[mat->baseColorTex].DescriptorSet() != VK_NULL_HANDLE) {
        set = textures[mat->baseColorTex].DescriptorSet();
        hasTex = true;
      }
    }
    push.misc[0] = hasTex ? 1.0f : 0.0f;
    push.misc[1] = exposure;
    // z 只是诊断标记（着色器不依赖它做分支：蒙皮的全部逻辑由权重和驱动，
    // 「有骨骼但顶点没绑定」和「静态模型」在着色器里是同一条路径）。
    push.misc[2] = md.vertexSkin && !md.vertexSkin->empty() ? 1.0f : 0.0f;
    push.misc[3] = 0.0f;

    vkCmdPushConstants(cb, layout_, VK_SHADER_STAGE_VERTEX_BIT | VK_SHADER_STAGE_FRAGMENT_BIT,
                       0, sizeof(PushConstants), &push);
    // 描述符 set 0 = 贴图，set 1 = 蒙皮绑定表，set 2 = 蒙皮矩阵表。
    // 三张都必须在**同一次** bind 里给出，否则校验层会报
    // "descriptor set 2 is not bound" / UAB 错误。
    // 这里 descriptorSetCount=3 必须与 Create 里的 setLayoutCount=3 一致。
    VkDescriptorSet sets[3] = {set, model.SkinVertexDescriptor(), model.SkinMatrixDescriptor()};
    vkCmdBindDescriptorSets(cb, VK_PIPELINE_BIND_POINT_GRAPHICS, layout_, 0, 3, sets, 0, nullptr);
    vkCmdDrawIndexed(cb, p.indexCount, 1, p.indexStart, 0, 0);
  }
}

}  // namespace av

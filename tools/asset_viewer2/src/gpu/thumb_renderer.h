// 缩略图离屏渲染器：把模型渲染进一张离屏 RGBA 纹理，交给 ImGui 显示。
//
// 为什么不用 CPU 软件渲染：371 个模型、132 万顶点，CPU 光栅化要几十秒且效果差。
// 这里用同一套 3D 管线渲染到离屏 framebuffer，一帧一个缩略图，GPU 上是毫秒级。
#pragma once

#include <vulkan/vulkan.h>

#include <cstdint>
#include <queue>
#include <unordered_map>
#include <unordered_set>

#include "core/model_data.h"
#include "gpu/vk_context.h"
#include "gpu/vk_pipeline.h"

namespace av {

class AssetCache;

// 一张渲染好的缩略图
struct ThumbTex {
  VkImage image = VK_NULL_HANDLE;
  VkDeviceMemory mem = VK_NULL_HANDLE;
  VkImageView view = VK_NULL_HANDLE;
  VkFramebuffer framebuffer = VK_NULL_HANDLE;
  VkDescriptorSet descSet = VK_NULL_HANDLE;
  int width = 0;
  int height = 0;
  bool ready = false;
};

class ThumbRenderer {
 public:
  bool Init(VkContext& ctx, RenderPipeline* pipeline, int thumbSize);
  void Shutdown(VkContext& ctx);

  // 请求为某资产渲染缩略图（去重，排队）
  void Request(int assetIndex);
  bool IsRequested(int assetIndex) const { return requested_.count(assetIndex) > 0; }

  // 主线程每帧调用：渲染最多 maxPerFrame 个待办。
  // 注意：内部会 BeginOneShot + 提交等待，所以要在主渲染通道外调用。
  void ProcessQueue(VkContext& ctx, AssetCache& cache, int maxPerFrame);

  VkDescriptorSet GetDescriptor(int assetIndex) const;
  VkImageView ImageView(int assetIndex) const;
  bool IsDone(int assetIndex) const;
  bool IsFailed(int assetIndex) const;

  std::size_t FinishedCount() const { return finished_; }
  std::size_t FailedCount() const { return failed_; }
  std::size_t PendingCount() const { return queue_.size(); }

  int Size() const { return size_; }

 private:
  struct Slot {
    ThumbTex tex;
    bool done = false;
    bool failed = false;
    // 「模型还没加载好」导致的暂时失败：允许重新排队。
    // 和真正损坏的模型（retryable=false）区分开，否则一个早到的请求
    // 就会让这张缩略图永久消失 —— 这正是「缩略图全部没有」的成因之一。
    bool retryable = false;
  };

  bool CreateSlot(VkContext& ctx, Slot& slot);

  // 缩略图专用渲染管线（render pass 与主视口不同）
  RenderPipeline thumbPipeline_;
  void RenderOne(VkContext& ctx, AssetCache& cache, int assetIndex);

  VkRenderPass renderPass_ = VK_NULL_HANDLE;
  VkDescriptorPool descPool_ = VK_NULL_HANDLE;
  VkDescriptorSetLayout descSetLayout_ = VK_NULL_HANDLE;
  VkSampler sampler_ = VK_NULL_HANDLE;
  RenderPipeline* pipeline_ = nullptr;
  int size_ = 128;

  std::queue<int> queue_;
  std::unordered_set<int> requested_;
  std::unordered_map<int, Slot> slots_;

  std::size_t finished_ = 0;
  std::size_t failed_ = 0;
};

}  // namespace av

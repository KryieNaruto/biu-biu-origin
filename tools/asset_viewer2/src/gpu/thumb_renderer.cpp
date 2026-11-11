#include "gpu/thumb_renderer.h"

#include <algorithm>
#include <cstdio>
#include <cstring>

#include "gpu/camera.h"
#include "ui/asset_cache.h"

namespace av {
namespace {

constexpr VkFormat kThumbFormat = VK_FORMAT_R8G8B8A8_UNORM;

}  // namespace

bool ThumbRenderer::Init(VkContext& ctx, RenderPipeline* pipeline, int thumbSize) {
  pipeline_ = pipeline;
  size_ = std::max(32, thumbSize);
  VkDevice dev = ctx.Device();

  // 缩略图 render pass：单色附件，最终布局 SHADER_READ_ONLY 方便采样
  VkAttachmentDescription color{};
  color.format = kThumbFormat;
  color.samples = VK_SAMPLE_COUNT_1_BIT;
  color.loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR;
  color.storeOp = VK_ATTACHMENT_STORE_OP_STORE;
  color.stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE;
  color.stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
  color.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
  color.finalLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;

  VkAttachmentReference colorRef{0, VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL};
  VkSubpassDescription subpass{};
  subpass.pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS;
  subpass.colorAttachmentCount = 1;
  subpass.pColorAttachments = &colorRef;

  VkSubpassDependency dep{};
  dep.srcSubpass = VK_SUBPASS_EXTERNAL;
  dep.dstSubpass = 0;
  dep.srcStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
  dep.dstStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
  dep.srcAccessMask = 0;
  dep.dstAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT;

  VkRenderPassCreateInfo rpci{};
  rpci.sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO;
  rpci.attachmentCount = 1;
  rpci.pAttachments = &color;
  rpci.subpassCount = 1;
  rpci.pSubpasses = &subpass;
  rpci.dependencyCount = 1;
  rpci.pDependencies = &dep;
  // 缩略图 render pass 和主渲染通道的附件格式不同，所以管线需要独立创建。
  // 这里直接构建一个兼容的 pipeline（见下方 mark）。
  if (vkCreateRenderPass(dev, &rpci, nullptr, &renderPass_) != VK_SUCCESS) return false;

  // 缩略图 render pass 与主视口不同，必须另建一份管线
  if (!thumbPipeline_.Create(ctx, renderPass_, /*useDepth=*/false)) return false;
  pipeline_ = &thumbPipeline_;

  // 描述符池 + 布局（ImGui 已经为它自己创建了池，我们需要一个独立的给缩略图采样）
  VkDescriptorSetLayoutBinding binding{};
  binding.binding = 0;
  binding.descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  binding.descriptorCount = 1;
  binding.stageFlags = VK_SHADER_STAGE_FRAGMENT_BIT;
  VkDescriptorSetLayoutCreateInfo slci{};
  slci.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO;
  slci.bindingCount = 1;
  slci.pBindings = &binding;
  if (vkCreateDescriptorSetLayout(dev, &slci, nullptr, &descSetLayout_) != VK_SUCCESS) return false;

  VkDescriptorPoolSize ps{};
  ps.type = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  ps.descriptorCount = 1024;
  VkDescriptorPoolCreateInfo pci{};
  pci.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO;
  pci.maxSets = 1024;
  pci.poolSizeCount = 1;
  pci.pPoolSizes = &ps;
  if (vkCreateDescriptorPool(dev, &pci, nullptr, &descPool_) != VK_SUCCESS) return false;

  VkSamplerCreateInfo sci{};
  sci.sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO;
  sci.magFilter = VK_FILTER_LINEAR;
  sci.minFilter = VK_FILTER_LINEAR;
  sci.addressModeU = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
  sci.addressModeV = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
  sci.addressModeW = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
  if (vkCreateSampler(dev, &sci, nullptr, &sampler_) != VK_SUCCESS) return false;

  return true;
}

bool ThumbRenderer::CreateSlot(VkContext& ctx, Slot& slot) {
  VkDevice dev = ctx.Device();
  const std::uint32_t s = static_cast<std::uint32_t>(size_);

  if (!ctx.CreateImage2D(s, s, kThumbFormat,
                         VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_SAMPLED_BIT,
                         &slot.tex.image, &slot.tex.mem)) {
    return false;
  }
  slot.tex.view = ctx.CreateImageView(slot.tex.image, kThumbFormat, VK_IMAGE_ASPECT_COLOR_BIT);
  if (slot.tex.view == VK_NULL_HANDLE) return false;

  VkFramebufferCreateInfo fci{};
  fci.sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO;
  fci.renderPass = renderPass_;
  fci.attachmentCount = 1;
  fci.pAttachments = &slot.tex.view;
  fci.width = s;
  fci.height = s;
  fci.layers = 1;
  if (vkCreateFramebuffer(dev, &fci, nullptr, &slot.tex.framebuffer) != VK_SUCCESS) return false;

  VkDescriptorSetAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO;
  ai.descriptorPool = descPool_;
  ai.descriptorSetCount = 1;
  ai.pSetLayouts = &descSetLayout_;
  if (vkAllocateDescriptorSets(dev, &ai, &slot.tex.descSet) != VK_SUCCESS) return false;

  VkDescriptorImageInfo dii{};
  dii.imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
  dii.imageView = slot.tex.view;
  dii.sampler = sampler_;
  VkWriteDescriptorSet w{};
  w.sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
  w.dstSet = slot.tex.descSet;
  w.dstBinding = 0;
  w.descriptorCount = 1;
  w.descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
  w.pImageInfo = &dii;
  vkUpdateDescriptorSets(dev, 1, &w, 0, nullptr);

  slot.tex.width = size_;
  slot.tex.height = size_;
  return true;
}

void ThumbRenderer::Request(int assetIndex) {
  // 已成功或已确认坏掉的资产不再重排；只有「模型还没加载好」这种
  // 可重试状态才允许再次进队（否则一次早到就把缩略图永久判死）。
  auto it = slots_.find(assetIndex);
  bool retryable = false;
  if (it != slots_.end()) {
    const Slot& s = it->second;
    if (s.done) return;
    if (s.failed && !s.retryable) return;
    retryable = s.failed && s.retryable;
  }
  // requested_ 只用来挡「已经在队列里还没处理」的重复请求。可重试失败
  // （模型还没加载完）必须允许重新入队，否则第一次早到就把缩略图永久判死：
  // requested_ 永不清除，Request 之后恒定 return，重试循环形同虚设。
  if (requested_.count(assetIndex) && !retryable) return;
  requested_.insert(assetIndex);
  queue_.push(assetIndex);
}

void ThumbRenderer::RenderOne(VkContext& ctx, AssetCache& cache, int assetIndex) {
  if (pipeline_ == nullptr) return;
  auto& slot = slots_[assetIndex];
  // 这次要重新判定，先把上一轮的可重试标记清掉；出错/失败计数同步回退，
  // 否则每次重试都会把 failed_ 加一遍，统计面板会越跑越大。
  if (slot.failed && slot.retryable) {
    slot.failed = false;
    slot.retryable = false;
    if (failed_ > 0) --failed_;
  }
  if (slot.tex.image == VK_NULL_HANDLE) {
    if (!CreateSlot(ctx, slot)) {
      slot.failed = true;
      slot.retryable = false;
      ++failed_;
      return;
    }
  }

  auto md = cache.Model(assetIndex);
  if (!md) {
    // 模型还在后台线程加载中 —— 这不是失败，是可重试的「还没到」。
    // 历史 bug：这里直接 slot.failed = true 且 Request() 有去重集合，
    // 一旦早于加载完成被排到，这张缩略图就永久缺失。
    slot.failed = true;
    slot.retryable = true;
    ++failed_;
    return;
  }
  if (!md->ok() || md->primitives.empty()) {
    slot.failed = true;
    slot.retryable = false;
    ++failed_;
    return;
  }

  // 上传到 GPU（缩略图渲染完就释放，避免 371 个模型常驻显存）
  GpuModel gpu;
  if (!gpu.Upload(ctx, *md)) {
    slot.failed = true;
    ++failed_;
    return;
  }
  if (pipeline_ == nullptr) {
    gpu.Destroy(ctx);
    slot.failed = true;
    slot.retryable = false;
    ++failed_;
    return;
  }
  pipeline_->PrepareModel(ctx, gpu);

  // 归一化矩阵 + 相机
  float boundsMin[3] = {md->bboxMin[0], md->bboxMin[1], md->bboxMin[2]};
  float boundsMax[3] = {md->bboxMax[0], md->bboxMax[1], md->bboxMax[2]};
  float modelMatrix[16] = {0};
  MakeFitMatrix(boundsMin, boundsMax, modelMatrix);

  OrbitCamera cam;
  cam.FrameBounds(boundsMin, boundsMax);
  float view[16], proj[16], viewProj[16];
  cam.BuildViewProj(1.0f, view, proj, viewProj);

  VkCommandBuffer cb = ctx.BeginOneShot();

  VkClearValue clear{};
  clear.color = {{0.16f, 0.17f, 0.20f, 1.0f}};
  VkRenderPassBeginInfo rbi{};
  rbi.sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO;
  rbi.renderPass = renderPass_;
  rbi.framebuffer = slot.tex.framebuffer;
  rbi.renderArea = {{0, 0}, {static_cast<std::uint32_t>(size_), static_cast<std::uint32_t>(size_)}};
  rbi.clearValueCount = 1;
  rbi.pClearValues = &clear;
  vkCmdBeginRenderPass(cb, &rbi, VK_SUBPASS_CONTENTS_INLINE);

  VkViewport vp{0, 0, static_cast<float>(size_), static_cast<float>(size_), 0.0f, 1.0f};
  VkRect2D sc{{0, 0}, {static_cast<std::uint32_t>(size_), static_cast<std::uint32_t>(size_)}};
  vkCmdSetViewport(cb, 0, 1, &vp);
  vkCmdSetScissor(cb, 0, 1, &sc);

  // 用的是缩略图专用管线（thumbPipeline_，无深度附件，R8G8B8A8），
  // 与它的 renderPass_ 完全匹配 —— 不是主管线，早期注释写反了。
  pipeline_->DrawModel(ctx, cb, gpu, *md, modelMatrix, viewProj);

  vkCmdEndRenderPass(cb);
  ctx.EndOneShot(cb);

  // 先归还描述符集，再销毁 buffer/贴图：顺序反了会让池里留下指向
  // 已释放 imageView 的悬空描述符集。
  pipeline_->ReleaseModelDescriptors(ctx, gpu);
  gpu.Destroy(ctx);

  slot.done = true;
  slot.tex.ready = true;
  ++finished_;
}

void ThumbRenderer::ProcessQueue(VkContext& ctx, AssetCache& cache, int maxPerFrame) {
  // 管线没建起来时整段跳过：RenderOne 会走 pipeline_->DrawModel / PrepareModel，
  // 对着空指针调成员函数在 Windows 上直接 0xC0000005（读到 this=0 的虚表）。
  if (pipeline_ == nullptr) return;
  int n = 0;
  while (!queue_.empty() && n < maxPerFrame) {
    const int idx = queue_.front();
    queue_.pop();
    RenderOne(ctx, cache, idx);
    ++n;
  }
}

VkDescriptorSet ThumbRenderer::GetDescriptor(int assetIndex) const {
  auto it = slots_.find(assetIndex);
  if (it == slots_.end() || !it->second.tex.ready) return VK_NULL_HANDLE;
  return it->second.tex.descSet;
}

VkImageView ThumbRenderer::ImageView(int assetIndex) const {
  auto it = slots_.find(assetIndex);
  if (it == slots_.end()) return VK_NULL_HANDLE;
  return it->second.tex.view;
}

bool ThumbRenderer::IsDone(int assetIndex) const {
  auto it = slots_.find(assetIndex);
  return it != slots_.end() && it->second.done;
}

bool ThumbRenderer::IsFailed(int assetIndex) const {
  auto it = slots_.find(assetIndex);
  // 只把「真正坏掉」的算失败；模型还在后台加载（retryable）不算，
  // 否则调用方会把它当成已定论的失败，永远不再重发请求。
  return it != slots_.end() && it->second.failed && !it->second.retryable;
}

void ThumbRenderer::Shutdown(VkContext& ctx) {
  VkDevice dev = ctx.Device();
  for (auto& kv : slots_) {
    auto& t = kv.second.tex;
    if (t.framebuffer) vkDestroyFramebuffer(dev, t.framebuffer, nullptr);
    if (t.view) vkDestroyImageView(dev, t.view, nullptr);
    if (t.image) vkDestroyImage(dev, t.image, nullptr);
    if (t.mem) vkFreeMemory(dev, t.mem, nullptr);
  }
  slots_.clear();
  if (sampler_) vkDestroySampler(dev, sampler_, nullptr);
  if (descPool_) vkDestroyDescriptorPool(dev, descPool_, nullptr);
  if (descSetLayout_) vkDestroyDescriptorSetLayout(dev, descSetLayout_, nullptr);
  thumbPipeline_.Destroy(ctx);
  if (renderPass_) vkDestroyRenderPass(dev, renderPass_, nullptr);
}

}  // namespace av

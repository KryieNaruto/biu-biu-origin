// Vulkan 上下文：实例 / 物理设备 / 逻辑设备 / 交换链 / 深度缓冲 / 命令池。
//
// 设计：一个类持有全部生命周期资源，用完即毁（RAII）。不引入 VMA ——
// 本程序的内存需求很小（单模型 + 数百张缩略图），直接用 vkAllocateMemory
// 配一个简单的「按需分配」策略即可，少一个依赖少一层风险。
#pragma once

#include <vulkan/vulkan.h>

#include <cstdint>
#include <string>
#include <vector>

namespace av {

class VkContext {
 public:
  bool Init(void* nativeWindow);
  void Shutdown();

  // 每帧调用：等待上一帧完成、重建交换链（若需要）
  void BeginFrame();
  void EndFrame();

  // 交换链状态
  bool AcquireNextImage();
  VkCommandBuffer CurrentCommandBuffer() const { return cmdBuffers_[frameIndex_]; }
  VkFramebuffer CurrentFramebuffer() const { return framebuffers_[imageIndex_]; }
  VkExtent2D SwapExtent() const { return extent_; }
  void SubmitAndPresent();

  // 资源访问
  VkDevice Device() const { return device_; }
  VkInstance Instance() const { return instance_; }
  VkPhysicalDevice PhysicalDevice() const { return phys_; }
  VkQueue GraphicsQueue() const { return graphicsQueue_; }
  VkQueue PresentQueue() const { return presentQueue_; }
  VkRenderPass RenderPass() const { return renderPass_; }
  VkSurfaceFormatKHR SurfaceFormat() const { return surfaceFormat_; }
  VkFormat DepthFormat() const { return depthFormat_; }
  std::uint32_t GraphicsQueueFamily() const { return graphicsFamily_; }
  std::uint32_t SwapImageCount() const { return static_cast<std::uint32_t>(images_.size()); }
  VkCommandPool CommandPool() const { return cmdPool_; }

  // ImGui 专用的描述符池（由 ImGui 后端管理；换链后不重建）
  VkDescriptorPool ImGuiDescriptorPool() const { return imguiPool_; }

  // 缓冲/内存辅助
  std::uint32_t FindMemoryType(std::uint32_t typeBits, VkMemoryPropertyFlags props) const;
  bool CreateBuffer(VkDeviceSize size, VkBufferUsageFlags usage, VkMemoryPropertyFlags props,
                    VkBuffer* buf, VkDeviceMemory* mem) const;
  bool CreateImage2D(std::uint32_t w, std::uint32_t h, VkFormat fmt, VkImageUsageFlags usage,
                     VkImage* img, VkDeviceMemory* mem) const;
  VkImageView CreateImageView(VkImage img, VkFormat fmt, VkImageAspectFlags aspect) const;
  // 一次性命令（上传用）：begin → 用户录制 → end → 提交 → 等待
  VkCommandBuffer BeginOneShot() const;
  void EndOneShot(VkCommandBuffer cb) const;

  // 把刚提交的交换链图像读回 CPU（诊断/自检用）。
  //
  // 为什么需要它：本工具的缺陷多次属于「编译过、不报错、画面错」，
  // 靠读日志和看数值只能猜，必须能把画面当成数据来断言。
  // 只能在 EndFrame() 之后、下一帧 BeginFrame() 之前调用：
  // 内部先 vkDeviceWaitIdle，保证 present 之前的写入已经完成。
  bool ReadbackSwapchain(std::vector<std::uint8_t>* rgba, int* outW, int* outH);

  bool Valid() const { return device_ != VK_NULL_HANDLE; }
  const std::string& Error() const { return error_; }

  static constexpr int kFramesInFlight = 2;

 private:
  bool CreateInstance(void* nativeWindow);
  bool PickPhysicalDevice();
  bool CreateLogicalDevice();
  bool CreateSwapchain();
  bool CreateRenderPass();
  bool CreateDepthResources();
  bool CreateFramebuffers();
  bool CreateCommandResources();
  bool CreateSyncObjects();
  bool CreateImGuiPool();
  void DestroySwapchainResources();
  bool RecreateSwapchain();

  void SetError(const std::string& e) { error_ = e; }

  void* window_ = nullptr;
  std::string error_;

  VkInstance instance_ = VK_NULL_HANDLE;
  VkDebugUtilsMessengerEXT debugMessenger_ = VK_NULL_HANDLE;
  VkSurfaceKHR surface_ = VK_NULL_HANDLE;
  VkPhysicalDevice phys_ = VK_NULL_HANDLE;
  VkDevice device_ = VK_NULL_HANDLE;

  std::uint32_t graphicsFamily_ = 0;
  std::uint32_t presentFamily_ = 0;
  VkQueue graphicsQueue_ = VK_NULL_HANDLE;
  VkQueue presentQueue_ = VK_NULL_HANDLE;

  VkSwapchainKHR swapchain_ = VK_NULL_HANDLE;
  VkFormat swapFormat_ = VK_FORMAT_UNDEFINED;
  VkExtent2D extent_{0, 0};
  VkSurfaceFormatKHR surfaceFormat_{};
  std::vector<VkImage> images_;
  std::vector<VkImageView> imageViews_;
  std::vector<VkFramebuffer> framebuffers_;

  VkFormat depthFormat_ = VK_FORMAT_UNDEFINED;
  VkImage depthImage_ = VK_NULL_HANDLE;
  VkDeviceMemory depthMem_ = VK_NULL_HANDLE;
  VkImageView depthView_ = VK_NULL_HANDLE;

  VkRenderPass renderPass_ = VK_NULL_HANDLE;
  VkCommandPool cmdPool_ = VK_NULL_HANDLE;
  VkDescriptorPool imguiPool_ = VK_NULL_HANDLE;
  std::vector<VkCommandBuffer> cmdBuffers_;

  std::vector<VkSemaphore> imageAvailable_;
  std::vector<VkSemaphore> renderFinished_;
  std::vector<VkFence> inFlight_;

  std::uint32_t frameIndex_ = 0;
  std::uint32_t imageIndex_ = 0;
  bool framebufferResized_ = false;
  bool imageAcquired_ = false;

 public:
  void NotifyResized() { framebufferResized_ = true; }
};

}  // namespace av

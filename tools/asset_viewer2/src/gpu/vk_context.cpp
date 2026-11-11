// Vulkan 上下文实现。
#include "gpu/vk_context.h"

#include <GLFW/glfw3.h>

#include <algorithm>
#include <cstring>
#include <set>

namespace av {
namespace {

#define VK_CHECK(expr, msg)                                                    \
  do {                                                                         \
    VkResult _r = (expr);                                                      \
    if (_r != VK_SUCCESS) {                                                    \
      error_ = std::string(msg) + " (VkResult=" + std::to_string((int)_r) + ")"; \
      return false;                                                            \
    }                                                                          \
  } while (0)

const char* kValidationLayers[] = {"VK_LAYER_KHRONOS_validation"};

bool QueueFamilySupportsPresent(VkPhysicalDevice dev, std::uint32_t family, VkSurfaceKHR surface) {
  VkBool32 supported = VK_FALSE;
  vkGetPhysicalDeviceSurfaceSupportKHR(dev, family, surface, &supported);
  return supported == VK_TRUE;
}

VkFormat FindDepthFormat(VkPhysicalDevice dev) {
  const VkFormat candidates[] = {VK_FORMAT_D32_SFLOAT, VK_FORMAT_D32_SFLOAT_S8_UINT,
                                 VK_FORMAT_D24_UNORM_S8_UINT};
  for (VkFormat f : candidates) {
    VkFormatProperties props;
    vkGetPhysicalDeviceFormatProperties(dev, f, &props);
    if (props.optimalTilingFeatures & VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT) return f;
  }
  return VK_FORMAT_D32_SFLOAT;
}

// 优先选 **UNORM** 而不是 SRGB。
//
// 原因：ImGui 的顶点色和字体纹理都是「已经 sRGB 编码」的字节值，我们的 3D 着色器
// 也在片元里手动做了 gamma（pow 1/2.2）。如果交换链用 _SRGB 格式，GPU 会再把输出
// 编码一次 -> 双重 gamma -> 整个画面发灰发暗（深色材质直接压成黑色，看起来
// 像「模型没渲染出来」）。用 UNORM 让所有颜色「所见即所写」。
VkSurfaceFormatKHR ChooseSurfaceFormat(const std::vector<VkSurfaceFormatKHR>& formats) {
  for (const auto& f : formats) {
    if (f.format == VK_FORMAT_B8G8R8A8_UNORM &&
        f.colorSpace == VK_COLOR_SPACE_SRGB_NONLINEAR_KHR) {
      return f;
    }
  }
  for (const auto& f : formats) {
    if (f.format == VK_FORMAT_B8G8R8A8_SRGB &&
        f.colorSpace == VK_COLOR_SPACE_SRGB_NONLINEAR_KHR) {
      return f;
    }
  }
  return formats.empty() ? VkSurfaceFormatKHR{} : formats[0];
}

VkPresentModeKHR ChoosePresentMode(const std::vector<VkPresentModeKHR>& modes) {
  for (VkPresentModeKHR m : modes) {
    if (m == VK_PRESENT_MODE_MAILBOX_KHR) return m;
  }
  return VK_PRESENT_MODE_FIFO_KHR;
}

// 设备扩展：交换链必须，其余按需
std::vector<const char*> GetRequiredDeviceExtensions(VkPhysicalDevice dev) {
  (void)dev;
  return {VK_KHR_SWAPCHAIN_EXTENSION_NAME};
}

}  // namespace

bool VkContext::Init(void* nativeWindow) {
  window_ = nativeWindow;
  if (!CreateInstance(nativeWindow)) return false;
  if (!PickPhysicalDevice()) return false;
  if (!CreateLogicalDevice()) return false;
  if (!CreateSwapchain()) return false;
  if (!CreateRenderPass()) return false;
  if (!CreateDepthResources()) return false;
  if (!CreateFramebuffers()) return false;
  if (!CreateCommandResources()) return false;
  if (!CreateSyncObjects()) return false;
  if (!CreateImGuiPool()) return false;
  return true;
}

bool VkContext::CreateInstance(void* nativeWindow) {
  VkApplicationInfo app{};
  app.sType = VK_STRUCTURE_TYPE_APPLICATION_INFO;
  app.pApplicationName = "Asset Viewer 2";
  app.applicationVersion = VK_MAKE_VERSION(2, 0, 0);
  app.pEngineName = "av2";
  app.engineVersion = VK_MAKE_VERSION(2, 0, 0);
  app.apiVersion = VK_API_VERSION_1_2;

  // GLFW 提供的实例扩展
  std::uint32_t glfwExtCount = 0;
  const char** glfwExts = glfwGetRequiredInstanceExtensions(&glfwExtCount);
  std::vector<const char*> exts(glfwExts, glfwExts + glfwExtCount);
  VkInstanceCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO;
  ci.pApplicationInfo = &app;
  ci.enabledExtensionCount = static_cast<std::uint32_t>(exts.size());
  ci.ppEnabledExtensionNames = exts.data();
  // 校验层（仅 Debug 构建时启用；Release 下不引入开销）
#ifdef _DEBUG
  for (const char* layer : kValidationLayers) exts.push_back(layer);
  ci.enabledLayerCount = 1;
  ci.ppEnabledLayerNames = kValidationLayers;
#endif

  VK_CHECK(vkCreateInstance(&ci, nullptr, &instance_), "vkCreateInstance failed");

  // 创建 surface（用 GLFW 的平台封装，自动处理 Win32）
  VkResult r = glfwCreateWindowSurface(instance_, static_cast<GLFWwindow*>(nativeWindow), nullptr,
                                       &surface_);
  if (r != VK_SUCCESS) {
    error_ = ("glfwCreateWindowSurface failed: " + std::to_string((int)r));
    return false;
  }
  return true;
}

bool VkContext::PickPhysicalDevice() {
  std::uint32_t count = 0;
  vkEnumeratePhysicalDevices(instance_, &count, nullptr);
  if (count == 0) {
    error_ = ("no Vulkan physical device");
    return false;
  }
  std::vector<VkPhysicalDevice> devs(count);
  vkEnumeratePhysicalDevices(instance_, &count, devs.data());

  int bestScore = -1;
  VkPhysicalDevice best = VK_NULL_HANDLE;

  for (VkPhysicalDevice dev : devs) {
    VkPhysicalDeviceProperties props;
    vkGetPhysicalDeviceProperties(dev, &props);

    // 找支持图形 + 呈现的队列族
    std::uint32_t qCount = 0;
    vkGetPhysicalDeviceQueueFamilyProperties(dev, &qCount, nullptr);
    std::vector<VkQueueFamilyProperties> queues(qCount);
    vkGetPhysicalDeviceQueueFamilyProperties(dev, &qCount, queues.data());

    int g = -1, p = -1;
    for (std::uint32_t i = 0; i < qCount; ++i) {
      if ((queues[i].queueFlags & VK_QUEUE_GRAPHICS_BIT) && g < 0) g = (int)i;
      if (QueueFamilySupportsPresent(dev, i, surface_) && p < 0) p = (int)i;
    }
    if (g < 0 || p < 0) continue;

    // 交换链格式/呈现模式非空
    std::uint32_t sc = 0, pm = 0;
    vkGetPhysicalDeviceSurfaceFormatsKHR(dev, surface_, &sc, nullptr);
    vkGetPhysicalDeviceSurfacePresentModesKHR(dev, surface_, &pm, nullptr);
    if (sc == 0 || pm == 0) continue;

    // 打分：独显优先
    int score = 1;
    if (props.deviceType == VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU) score = 1000;
    else if (props.deviceType == VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU) score = 500;

    if (score > bestScore) {
      bestScore = score;
      best = dev;
      graphicsFamily_ = (std::uint32_t)g;
      presentFamily_ = (std::uint32_t)p;
    }
  }

  if (best == VK_NULL_HANDLE) {
    error_ = ("no suitable Vulkan device (graphics+present+swapchain)");
    return false;
  }
  phys_ = best;
  return true;
}

bool VkContext::CreateLogicalDevice() {
  std::set<std::uint32_t> families = {graphicsFamily_};
  if (presentFamily_ != graphicsFamily_) families.insert(presentFamily_);

  std::vector<VkDeviceQueueCreateInfo> qcis;
  const float priority = 1.0f;
  for (std::uint32_t f : families) {
    VkDeviceQueueCreateInfo qci{};
    qci.sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO;
    qci.queueFamilyIndex = f;
    qci.queueCount = 1;
    qci.pQueuePriorities = &priority;
    qcis.push_back(qci);
  }

  std::vector<const char*> exts = GetRequiredDeviceExtensions(phys_);

  VkPhysicalDeviceFeatures features{};
  features.samplerAnisotropy = VK_TRUE;
  features.fillModeNonSolid = VK_TRUE;

  VkDeviceCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO;
  ci.queueCreateInfoCount = static_cast<std::uint32_t>(qcis.size());
  ci.pQueueCreateInfos = qcis.data();
  ci.enabledExtensionCount = static_cast<std::uint32_t>(exts.size());
  ci.ppEnabledExtensionNames = exts.data();
  ci.pEnabledFeatures = &features;

  VK_CHECK(vkCreateDevice(phys_, &ci, nullptr, &device_), "vkCreateDevice failed");
  vkGetDeviceQueue(device_, graphicsFamily_, 0, &graphicsQueue_);
  vkGetDeviceQueue(device_, presentFamily_, 0, &presentQueue_);
  return true;
}

bool VkContext::CreateSwapchain() {
  VkSurfaceCapabilitiesKHR caps;
  vkGetPhysicalDeviceSurfaceCapabilitiesKHR(phys_, surface_, &caps);

  std::uint32_t formatCount = 0;
  vkGetPhysicalDeviceSurfaceFormatsKHR(phys_, surface_, &formatCount, nullptr);
  std::vector<VkSurfaceFormatKHR> formats(formatCount);
  vkGetPhysicalDeviceSurfaceFormatsKHR(phys_, surface_, &formatCount, formats.data());

  std::uint32_t modeCount = 0;
  vkGetPhysicalDeviceSurfacePresentModesKHR(phys_, surface_, &modeCount, nullptr);
  std::vector<VkPresentModeKHR> modes(modeCount);
  vkGetPhysicalDeviceSurfacePresentModesKHR(phys_, surface_, &modeCount, modes.data());

  surfaceFormat_ = ChooseSurfaceFormat(formats);
  swapFormat_ = surfaceFormat_.format;
  const VkPresentModeKHR presentMode = ChoosePresentMode(modes);

  if (caps.currentExtent.width != UINT32_MAX) {
    extent_ = caps.currentExtent;
  } else {
    int w = 0, h = 0;
    glfwGetFramebufferSize(static_cast<GLFWwindow*>(window_), &w, &h);
    extent_.width = std::clamp(static_cast<std::uint32_t>(w), caps.minImageExtent.width,
                               caps.maxImageExtent.width);
    extent_.height = std::clamp(static_cast<std::uint32_t>(h), caps.minImageExtent.height,
                                caps.maxImageExtent.height);
  }

  std::uint32_t imageCount = caps.minImageCount + 1;
  if (caps.maxImageCount > 0) imageCount = std::min(imageCount, caps.maxImageCount);

  VkSwapchainCreateInfoKHR ci{};
  ci.sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR;
  ci.surface = surface_;
  ci.minImageCount = imageCount;
  ci.imageFormat = surfaceFormat_.format;
  ci.imageColorSpace = surfaceFormat_.colorSpace;
  ci.imageExtent = extent_;
  ci.imageArrayLayers = 1;
  // VK_IMAGE_USAGE_TRANSFER_SRC_BIT 是为截图（--shot）留的：ReadbackSwapchain 要
  // vkCmdCopyImageToBuffer 把交换链图像拷出来。缺这一个 flag 时校验层报
  // VUID-vkCmdCopyImageToBuffer-srcImage-00186，而且**报错不中断**——读回的会是
  // 未定义内容，看起来像「模型根本没画上」。加一个 flag 不影响渲染。
  ci.imageUsage = VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT;

  const std::uint32_t indices[] = {graphicsFamily_, presentFamily_};
  if (graphicsFamily_ != presentFamily_) {
    ci.imageSharingMode = VK_SHARING_MODE_CONCURRENT;
    ci.queueFamilyIndexCount = 2;
    ci.pQueueFamilyIndices = indices;
  } else {
    ci.imageSharingMode = VK_SHARING_MODE_EXCLUSIVE;
  }
  ci.preTransform = caps.currentTransform;
  ci.compositeAlpha = VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR;
  ci.presentMode = presentMode;
  ci.clipped = VK_TRUE;
  ci.oldSwapchain = VK_NULL_HANDLE;

  VK_CHECK(vkCreateSwapchainKHR(device_, &ci, nullptr, &swapchain_), "vkCreateSwapchainKHR failed");

  vkGetSwapchainImagesKHR(device_, swapchain_, &imageCount, nullptr);
  images_.resize(imageCount);
  vkGetSwapchainImagesKHR(device_, swapchain_, &imageCount, images_.data());

  imageViews_.resize(imageCount);
  for (std::size_t i = 0; i < images_.size(); ++i) {
    imageViews_[i] = CreateImageView(images_[i], swapFormat_, VK_IMAGE_ASPECT_COLOR_BIT);
    if (imageViews_[i] == VK_NULL_HANDLE) return false;
  }
  return true;
}

bool VkContext::CreateRenderPass() {
  VkAttachmentDescription color{};
  color.format = swapFormat_;
  color.samples = VK_SAMPLE_COUNT_1_BIT;
  color.loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR;
  color.storeOp = VK_ATTACHMENT_STORE_OP_STORE;
  color.stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE;
  color.stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
  color.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
  color.finalLayout = VK_IMAGE_LAYOUT_PRESENT_SRC_KHR;

  depthFormat_ = FindDepthFormat(phys_);
  VkAttachmentDescription depth{};
  depth.format = depthFormat_;
  depth.samples = VK_SAMPLE_COUNT_1_BIT;
  depth.loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR;
  depth.storeOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
  depth.stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE;
  depth.stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
  depth.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
  depth.finalLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL;

  VkAttachmentDescription attachments[] = {color, depth};

  VkAttachmentReference colorRef{0, VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL};
  VkAttachmentReference depthRef{1, VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL};

  VkSubpassDescription subpass{};
  subpass.pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS;
  subpass.colorAttachmentCount = 1;
  subpass.pColorAttachments = &colorRef;
  subpass.pDepthStencilAttachment = &depthRef;

  VkSubpassDependency dep{};
  dep.srcSubpass = VK_SUBPASS_EXTERNAL;
  dep.dstSubpass = 0;
  dep.srcStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT |
                     VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT;
  dep.srcAccessMask = 0;
  dep.dstStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT |
                     VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT;
  dep.dstAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT |
                      VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT;

  VkRenderPassCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO;
  ci.attachmentCount = 2;
  ci.pAttachments = attachments;
  ci.subpassCount = 1;
  ci.pSubpasses = &subpass;
  ci.dependencyCount = 1;
  ci.pDependencies = &dep;

  VK_CHECK(vkCreateRenderPass(device_, &ci, nullptr, &renderPass_), "vkCreateRenderPass failed");
  return true;
}

bool VkContext::CreateDepthResources() {
  if (!CreateImage2D(extent_.width, extent_.height, depthFormat_,
                     VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT, &depthImage_, &depthMem_)) {
    return false;
  }
  depthView_ = CreateImageView(depthImage_, depthFormat_, VK_IMAGE_ASPECT_DEPTH_BIT);

  return depthView_ != VK_NULL_HANDLE;
}

bool VkContext::CreateFramebuffers() {
  framebuffers_.resize(imageViews_.size());
  for (std::size_t i = 0; i < imageViews_.size(); ++i) {
    VkImageView attachments[] = {imageViews_[i], depthView_};
    VkFramebufferCreateInfo ci{};
    ci.sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO;
    ci.renderPass = renderPass_;
    ci.attachmentCount = 2;
    ci.pAttachments = attachments;
    ci.width = extent_.width;
    ci.height = extent_.height;
    ci.layers = 1;
    VK_CHECK(vkCreateFramebuffer(device_, &ci, nullptr, &framebuffers_[i]),
             "vkCreateFramebuffer failed");
  }
  return true;
}

bool VkContext::CreateCommandResources() {
  VkCommandPoolCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO;
  ci.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
  ci.queueFamilyIndex = graphicsFamily_;
  VK_CHECK(vkCreateCommandPool(device_, &ci, nullptr, &cmdPool_), "vkCreateCommandPool failed");

  cmdBuffers_.resize(kFramesInFlight);
  VkCommandBufferAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO;
  ai.commandPool = cmdPool_;
  ai.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
  ai.commandBufferCount = kFramesInFlight;
  VK_CHECK(vkAllocateCommandBuffers(device_, &ai, cmdBuffers_.data()),
           "vkAllocateCommandBuffers failed");
  return true;
}

bool VkContext::CreateSyncObjects() {
  VkSemaphoreCreateInfo si{};
  si.sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO;
  VkFenceCreateInfo fi{};
  fi.sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO;
  fi.flags = VK_FENCE_CREATE_SIGNALED_BIT;

  imageAvailable_.resize(kFramesInFlight);
  renderFinished_.resize(kFramesInFlight);
  inFlight_.resize(kFramesInFlight);
  for (int i = 0; i < kFramesInFlight; ++i) {
    VK_CHECK(vkCreateSemaphore(device_, &si, nullptr, &imageAvailable_[i]), "semaphore");
    VK_CHECK(vkCreateSemaphore(device_, &si, nullptr, &renderFinished_[i]), "semaphore");
    VK_CHECK(vkCreateFence(device_, &fi, nullptr, &inFlight_[i]), "fence");
  }
  return true;
}

bool VkContext::CreateImGuiPool() {
  // ImGui 后端自己管理这个池的内容；这里给它足够的资源和上限。
  VkDescriptorPoolSize sizes[] = {
      {VK_DESCRIPTOR_TYPE_SAMPLER, 1000},
      {VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, 1000},
      {VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE, 1000},
      {VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, 1000},
      {VK_DESCRIPTOR_TYPE_UNIFORM_TEXEL_BUFFER, 1000},
      {VK_DESCRIPTOR_TYPE_STORAGE_TEXEL_BUFFER, 1000},
      {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER, 1000},
      {VK_DESCRIPTOR_TYPE_STORAGE_BUFFER, 1000},
      {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC, 1000},
      {VK_DESCRIPTOR_TYPE_STORAGE_BUFFER_DYNAMIC, 1000},
      {VK_DESCRIPTOR_TYPE_INPUT_ATTACHMENT, 1000},
  };
  VkDescriptorPoolCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO;
  ci.flags = VK_DESCRIPTOR_POOL_CREATE_FREE_DESCRIPTOR_SET_BIT;
  ci.maxSets = 1000 * 11;
  ci.poolSizeCount = 11;  // sizes[] 共 11 项
  ci.pPoolSizes = sizes;
  return vkCreateDescriptorPool(device_, &ci, nullptr, &imguiPool_) == VK_SUCCESS;
}

static int g_recreateCount = 0;
void VkContext::BeginFrame() {
  // Windows 上 surface 的 currentExtent 在 DPI 缩放/窗口尺寸变化后可能仍是旧值，
  // 不会返回 VK_ERROR_OUT_OF_DATE_KHR。所以这里主动比对 framebuffer 实际尺寸，
  // 不一致就重建交换链——否则画面尺寸与实际客户区错位（右侧被裁、鼠标坐标偏移）。
  {
    int fw = 0, fh = 0;
    glfwGetFramebufferSize(static_cast<GLFWwindow*>(window_), &fw, &fh);
    if (fw > 0 && fh > 0 &&
        (static_cast<std::uint32_t>(fw) != extent_.width ||
         static_cast<std::uint32_t>(fh) != extent_.height)) {
      vkDeviceWaitIdle(device_);
      RecreateSwapchain();
    }
  }

  vkWaitForFences(device_, 1, &inFlight_[frameIndex_], VK_TRUE, UINT64_MAX);

  VkResult r = vkAcquireNextImageKHR(device_, swapchain_, UINT64_MAX, imageAvailable_[frameIndex_],
                                     VK_NULL_HANDLE, &imageIndex_);
  if (r == VK_ERROR_OUT_OF_DATE_KHR) {
    RecreateSwapchain();
    BeginFrame();
    return;
  }
  imageAcquired_ = true;
  vkResetFences(device_, 1, &inFlight_[frameIndex_]);

  VkCommandBuffer cb = cmdBuffers_[frameIndex_];
  vkResetCommandBuffer(cb, 0);
  VkCommandBufferBeginInfo bi{};
  bi.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO;
  vkBeginCommandBuffer(cb, &bi);
}

void VkContext::EndFrame() { SubmitAndPresent(); }

void VkContext::SubmitAndPresent() {
  VkCommandBuffer cb = cmdBuffers_[frameIndex_];
  vkEndCommandBuffer(cb);

  VkPipelineStageFlags waitStages[] = {VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT};
  VkSubmitInfo si{};
  si.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO;
  si.waitSemaphoreCount = 1;
  si.pWaitSemaphores = &imageAvailable_[frameIndex_];
  si.pWaitDstStageMask = waitStages;
  si.commandBufferCount = 1;
  si.pCommandBuffers = &cb;
  si.signalSemaphoreCount = 1;
  si.pSignalSemaphores = &renderFinished_[frameIndex_];
  vkQueueSubmit(graphicsQueue_, 1, &si, inFlight_[frameIndex_]);

  VkPresentInfoKHR pi{};
  pi.sType = VK_STRUCTURE_TYPE_PRESENT_INFO_KHR;
  pi.waitSemaphoreCount = 1;
  pi.pWaitSemaphores = &renderFinished_[frameIndex_];
  pi.swapchainCount = 1;
  pi.pSwapchains = &swapchain_;
  pi.pImageIndices = &imageIndex_;

  VkResult r = vkQueuePresentKHR(presentQueue_, &pi);
  if (r == VK_ERROR_OUT_OF_DATE_KHR || r == VK_SUBOPTIMAL_KHR || framebufferResized_) {
    framebufferResized_ = false;
    RecreateSwapchain();
  }
  frameIndex_ = (frameIndex_ + 1) % kFramesInFlight;
}

bool VkContext::ReadbackSwapchain(std::vector<std::uint8_t>* rgba, int* outW, int* outH) {
  if (!rgba || !outW || !outH || !imageAcquired_ || imageIndex_ >= images_.size()) return false;
  vkDeviceWaitIdle(device_);

  const std::uint32_t w = extent_.width, h = extent_.height;
  // 交换链格式可能是 BGRA8 或 RGBA8；两种都要能出来，否则写出的 PNG 会红蓝互换，
  // 看上去像「模型颜色不对」，实际只是通道顺序。
  const bool bgra = (surfaceFormat_.format == VK_FORMAT_B8G8R8A8_SRGB ||
                     surfaceFormat_.format == VK_FORMAT_B8G8R8A8_UNORM);
  const VkDeviceSize bytes = static_cast<VkDeviceSize>(w) * h * 4;

  VkBuffer buf = VK_NULL_HANDLE;
  VkDeviceMemory mem = VK_NULL_HANDLE;
  if (!CreateBuffer(bytes, VK_BUFFER_USAGE_TRANSFER_DST_BIT,
                    VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                    &buf, &mem)) {
    return false;
  }

  VkCommandBuffer cb = BeginOneShot();
  VkImageMemoryBarrier b{};
  b.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
  b.oldLayout = VK_IMAGE_LAYOUT_PRESENT_SRC_KHR;
  b.newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
  b.srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
  b.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
  b.image = images_[imageIndex_];
  b.subresourceRange = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
  b.srcAccessMask = VK_ACCESS_MEMORY_READ_BIT;
  b.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
  vkCmdPipelineBarrier(cb, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0,
                       0, nullptr, 0, nullptr, 1, &b);

  VkBufferImageCopy region{};
  region.imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
  region.imageExtent = {w, h, 1};
  vkCmdCopyImageToBuffer(cb, images_[imageIndex_], VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, buf, 1,
                         &region);

  b.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
  b.newLayout = VK_IMAGE_LAYOUT_PRESENT_SRC_KHR;
  b.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
  b.dstAccessMask = VK_ACCESS_MEMORY_READ_BIT;
  vkCmdPipelineBarrier(cb, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, 0,
                       0, nullptr, 0, nullptr, 1, &b);
  EndOneShot(cb);

  void* mapped = nullptr;
  bool ok = false;
  if (vkMapMemory(device_, mem, 0, bytes, 0, &mapped) == VK_SUCCESS && mapped) {
    const auto* src = static_cast<const std::uint8_t*>(mapped);
    rgba->resize(static_cast<std::size_t>(bytes));
    for (std::size_t i = 0; i < rgba->size(); i += 4) {
      (*rgba)[i + 0] = bgra ? src[i + 2] : src[i + 0];
      (*rgba)[i + 1] = src[i + 1];
      (*rgba)[i + 2] = bgra ? src[i + 0] : src[i + 2];
      (*rgba)[i + 3] = 255;
    }
    vkUnmapMemory(device_, mem);
    *outW = static_cast<int>(w);
    *outH = static_cast<int>(h);
    ok = true;
  }
  vkDestroyBuffer(device_, buf, nullptr);
  vkFreeMemory(device_, mem, nullptr);
  imageAcquired_ = false;
  return ok;
}

bool VkContext::RecreateSwapchain() {
  int w = 0, h = 0;
  glfwGetFramebufferSize(static_cast<GLFWwindow*>(window_), &w, &h);
  while (w == 0 || h == 0) {
    glfwGetFramebufferSize(static_cast<GLFWwindow*>(window_), &w, &h);
    glfwWaitEvents();
  }
  vkDeviceWaitIdle(device_);
  DestroySwapchainResources();
  if (!CreateSwapchain()) return false;
  if (!CreateDepthResources()) return false;
  if (!CreateFramebuffers()) return false;
  return true;
}

void VkContext::DestroySwapchainResources() {
  for (auto fb : framebuffers_) vkDestroyFramebuffer(device_, fb, nullptr);
  framebuffers_.clear();
  if (depthView_) { vkDestroyImageView(device_, depthView_, nullptr); depthView_ = VK_NULL_HANDLE; }
  if (depthImage_) { vkDestroyImage(device_, depthImage_, nullptr); depthImage_ = VK_NULL_HANDLE; }
  if (depthMem_) { vkFreeMemory(device_, depthMem_, nullptr); depthMem_ = VK_NULL_HANDLE; }
  for (auto iv : imageViews_) vkDestroyImageView(device_, iv, nullptr);
  imageViews_.clear();
  images_.clear();
  if (swapchain_) { vkDestroySwapchainKHR(device_, swapchain_, nullptr); swapchain_ = VK_NULL_HANDLE; }
}

void VkContext::Shutdown() {
  if (device_ == VK_NULL_HANDLE) return;
  vkDeviceWaitIdle(device_);
  DestroySwapchainResources();
  for (auto s : imageAvailable_) vkDestroySemaphore(device_, s, nullptr);
  for (auto s : renderFinished_) vkDestroySemaphore(device_, s, nullptr);
  for (auto f : inFlight_) vkDestroyFence(device_, f, nullptr);
  if (imguiPool_) vkDestroyDescriptorPool(device_, imguiPool_, nullptr);
  if (renderPass_) vkDestroyRenderPass(device_, renderPass_, nullptr);
  if (cmdPool_) vkDestroyCommandPool(device_, cmdPool_, nullptr);
  vkDestroyDevice(device_, nullptr);
  device_ = VK_NULL_HANDLE;
  if (surface_) vkDestroySurfaceKHR(instance_, surface_, nullptr);
  if (instance_) vkDestroyInstance(instance_, nullptr);
  instance_ = VK_NULL_HANDLE;
}

std::uint32_t VkContext::FindMemoryType(std::uint32_t typeBits,
                                        VkMemoryPropertyFlags props) const {
  VkPhysicalDeviceMemoryProperties mp;
  vkGetPhysicalDeviceMemoryProperties(phys_, &mp);
  for (std::uint32_t i = 0; i < mp.memoryTypeCount; ++i) {
    if ((typeBits & (1u << i)) && (mp.memoryTypes[i].propertyFlags & props) == props) return i;
  }
  return 0;
}

bool VkContext::CreateBuffer(VkDeviceSize size, VkBufferUsageFlags usage,
                             VkMemoryPropertyFlags props, VkBuffer* buf,
                             VkDeviceMemory* mem) const {
  VkBufferCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
  ci.size = size;
  ci.usage = usage;
  ci.sharingMode = VK_SHARING_MODE_EXCLUSIVE;
  if (vkCreateBuffer(device_, &ci, nullptr, buf) != VK_SUCCESS) return false;

  VkMemoryRequirements req;
  vkGetBufferMemoryRequirements(device_, *buf, &req);
  VkMemoryAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
  ai.allocationSize = req.size;
  ai.memoryTypeIndex = FindMemoryType(req.memoryTypeBits, props);
  if (vkAllocateMemory(device_, &ai, nullptr, mem) != VK_SUCCESS) {
    vkDestroyBuffer(device_, *buf, nullptr);
    *buf = VK_NULL_HANDLE;
    return false;
  }
  vkBindBufferMemory(device_, *buf, *mem, 0);
  return true;
}

bool VkContext::CreateImage2D(std::uint32_t w, std::uint32_t h, VkFormat fmt,
                              VkImageUsageFlags usage, VkImage* img,
                              VkDeviceMemory* mem) const {
  VkImageCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO;
  ci.imageType = VK_IMAGE_TYPE_2D;
  ci.extent = {w, h, 1};
  ci.mipLevels = 1;
  ci.arrayLayers = 1;
  ci.format = fmt;
  ci.tiling = VK_IMAGE_TILING_OPTIMAL;
  ci.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
  ci.usage = usage;
  ci.samples = VK_SAMPLE_COUNT_1_BIT;
  ci.sharingMode = VK_SHARING_MODE_EXCLUSIVE;
  if (vkCreateImage(device_, &ci, nullptr, img) != VK_SUCCESS) return false;

  VkMemoryRequirements req;
  vkGetImageMemoryRequirements(device_, *img, &req);
  VkMemoryAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
  ai.allocationSize = req.size;
  ai.memoryTypeIndex = FindMemoryType(req.memoryTypeBits, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
  if (vkAllocateMemory(device_, &ai, nullptr, mem) != VK_SUCCESS) {
    vkDestroyImage(device_, *img, nullptr);
    *img = VK_NULL_HANDLE;
    return false;
  }
  vkBindImageMemory(device_, *img, *mem, 0);
  return true;
}

VkImageView VkContext::CreateImageView(VkImage img, VkFormat fmt,
                                       VkImageAspectFlags aspect) const {
  VkImageViewCreateInfo ci{};
  ci.sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO;
  ci.image = img;
  ci.viewType = VK_IMAGE_VIEW_TYPE_2D;
  ci.format = fmt;
  ci.subresourceRange.aspectMask = aspect;
  ci.subresourceRange.baseMipLevel = 0;
  ci.subresourceRange.levelCount = 1;
  ci.subresourceRange.baseArrayLayer = 0;
  ci.subresourceRange.layerCount = 1;
  VkImageView view = VK_NULL_HANDLE;
  if (vkCreateImageView(device_, &ci, nullptr, &view) != VK_SUCCESS) return VK_NULL_HANDLE;
  return view;
}

VkCommandBuffer VkContext::BeginOneShot() const {
  VkCommandBufferAllocateInfo ai{};
  ai.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO;
  ai.commandPool = cmdPool_;
  ai.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
  ai.commandBufferCount = 1;
  VkCommandBuffer cb = VK_NULL_HANDLE;
  vkAllocateCommandBuffers(device_, &ai, &cb);

  VkCommandBufferBeginInfo bi{};
  bi.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO;
  bi.flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
  vkBeginCommandBuffer(cb, &bi);
  return cb;
}

void VkContext::EndOneShot(VkCommandBuffer cb) const {
  vkEndCommandBuffer(cb);
  VkSubmitInfo si{};
  si.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO;
  si.commandBufferCount = 1;
  si.pCommandBuffers = &cb;
  vkQueueSubmit(graphicsQueue_, 1, &si, VK_NULL_HANDLE);
  vkQueueWaitIdle(graphicsQueue_);
  vkFreeCommandBuffers(device_, cmdPool_, 1, &cb);
}

bool VkContext::AcquireNextImage() { return imageAcquired_; }

}  // namespace av

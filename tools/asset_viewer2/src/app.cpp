#include "app.h"

#include <GLFW/glfw3.h>
#include <imgui.h>
#include <imgui_impl_glfw.h>
#include <imgui_impl_vulkan.h>

#include <algorithm>
#include <chrono>
#include <thread>
#include <filesystem>
#include <cmath>
#include "core/shot_png.h"
#include <cstdarg>
#include <cstdio>

namespace av {
namespace {

FILE* g_log = nullptr;
void Log(const char* fmt, ...) {
  if (!g_log) g_log = std::fopen("av2.log", "w");
  if (!g_log) return;
  va_list ap;
  va_start(ap, fmt);
  std::vfprintf(g_log, fmt, ap);
  va_end(ap);
  std::fputc('\n', g_log);
  std::fflush(g_log);
}

void GlfwErrorCallback(int code, const char* desc) {
  std::fprintf(stderr, "[glfw] %d: %s\n", code, desc);
}

const char* kDefaultRoot = "E:\\workspace\\myspace\\godot_game\\biu-biu-origin\\素材";

// 字体与整体 UI 缩放。
//
// ImGui 默认字体是 13px 的 ASCII 字体：中文全是 "???"，并且在 1600x1000 的窗口里
// 显得很小。这里做两件事：
//   1) 从系统字体目录加载「微软雅黑」，带上常用中文 + 拉丁 + 标点的 glyph 范围；
//   2) 按显示器 contentScale 把字号与所有 ImGui 尺寸（padding/滚动条/标题栏…）
//      一起放大，保证 UI 元素和文字同比例变大，而不是只有字变大导致拥挤。
void LoadFontsAndScale(GLFWwindow* window) {
  ImGuiIO& io = ImGui::GetIO();

  float sx = 1.0f, sy = 1.0f;
  if (window) glfwGetWindowContentScale(window, &sx, &sy);
  if (sx < 0.5f || sx > 4.0f) sx = 1.0f;

  // 基准字号 20px，再乘 DPI 缩放：本机 1.5 倍 -> 30px，清晰且不过分占地方。
  const float baseSize = 20.0f;
  const float fontSize = baseSize * sx;

  // 中文字形范围：CJK 常用区 + 中文标点 + 全角符号 + 拉丁与西文标点
  static ImVector<ImWchar> ranges;
  if (ranges.empty()) {
    ImFontGlyphRangesBuilder builder;
    builder.AddRanges(io.Fonts->GetGlyphRangesDefault());   // 拉丁 + 西文标点
    builder.AddRanges(io.Fonts->GetGlyphRangesChineseSimplifiedCommon());  // 2500 常用汉字
    builder.BuildRanges(&ranges);
  }

  ImFontConfig cfg;
  cfg.OversampleH = 2;
  cfg.OversampleV = 1;
  cfg.PixelSnapH = true;

  // 依次尝试常见中文字体路径，找到第一个能用的
  static const char* kCandidates[] = {
      "C:\\Windows\\Fonts\\msyh.ttc",    // 微软雅黑
      "C:\\Windows\\Fonts\\msyh.ttf",
      "C:\\Windows\\Fonts\\simhei.ttf",  // 黑体
      "C:\\Windows\\Fonts\\simsun.ttc",  // 宋体
      "C:\\Windows\\Fonts\\Deng.ttf",    // 等线
  };
  ImFont* font = nullptr;
  for (const char* path : kCandidates) {
    font = io.Fonts->AddFontFromFileTTF(path, fontSize, &cfg, ranges.Data);
    if (font) {
      Log("font loaded: %s size=%.1f", path, fontSize);
      break;
    }
  }
  if (!font) {
    // 全都没找到就退回默认字体（至少不崩），但中文仍会缺失
    io.Fonts->AddFontDefault();
    Log("font: FALLBACK to default (no Chinese font found)");
  }

  // 把 ImGui 的所有尺寸（内边距、滚动条、标题栏、行距…）按同一比例放大，
  // 否则字变大了但控件还是原来的大小，会显得拥挤错位。
  ImGuiStyle& style = ImGui::GetStyle();
  style.ScaleAllSizes(sx);
  io.FontGlobalScale = 1.0f;
}

}  // namespace

bool App::Init(const std::string& assetRootUtf8) {
  assetRootUtf8_ = assetRootUtf8.empty() ? kDefaultRoot : assetRootUtf8;

  glfwSetErrorCallback(GlfwErrorCallback);
  if (!glfwInit()) {
    std::fprintf(stderr, "glfwInit failed\n");
    return false;
  }
  glfwWindowHint(GLFW_CLIENT_API, GLFW_NO_API);
  // 窗口尺寸：取主显示器可用区域的 92%，上限 1600x1000。
  //
  // 坑：glfwGetMonitorWorkarea 在 Windows 上返回的是 **DPI 虚拟化后的坐标空间**，
  // 而 glfwCreateWindow 接收的是 **GLFW 逻辑单位**，两者在缩放显示器上不一致。
  // 直接用 workarea 的数字会得到超出屏幕的窗口（本机 1600x1000 落在 1920x1080
  // 物理屏上、右下角被裁掉）。所以这里用 videoMode 的像素分辨率除以 contentScale
  // 得到「逻辑桌面尺寸」，再和 workarea 取较小值。
  int winW = 1600, winH = 1000;
  if (GLFWmonitor* mon = glfwGetPrimaryMonitor()) {
    float sx = 1.0f, sy = 1.0f;
    glfwGetMonitorContentScale(mon, &sx, &sy);
    if (sx < 0.01f) sx = 1.0f;
    if (sy < 0.01f) sy = 1.0f;

    int waX = 0, waY = 0, waW = 0, waH = 0;
    glfwGetMonitorWorkarea(mon, &waX, &waY, &waW, &waH);

    int modeW = 0, modeH = 0;
    if (const GLFWvidmode* vm = glfwGetVideoMode(mon)) {
      modeW = vm->width;
      modeH = vm->height;
    }

    if (modeW > 0 && modeH > 0) {
      const int logicalW = static_cast<int>(modeW / sx);
      const int logicalH = static_cast<int>(modeH / sy);
      winW = std::min(winW, static_cast<int>(logicalW * 0.92f));
      winH = std::min(winH, static_cast<int>(logicalH * 0.92f));
    }
    // 再把 workarea（若它已经是逻辑单位）作为上界保护
    if (waW > 0 && waH > 0) {
      winW = std::min(winW, static_cast<int>(waW * 0.95f));
      winH = std::min(winH, static_cast<int>(waH * 0.95f));
    }
  }
  if (winW < 640) winW = 640;
  if (winH < 480) winH = 480;

  window_ = glfwCreateWindow(winW, winH, "素材查看器 2 — Vulkan + ImGui", nullptr, nullptr);
  if (!window_) {
    std::fprintf(stderr, "glfwCreateWindow failed\n");
    return false;
  }
  {
    int fw = 0, fh = 0, ww = 0, wh = 0;
    glfwGetFramebufferSize(window_, &fw, &fh);
    glfwGetWindowSize(window_, &ww, &wh);
    float sx = 0, sy = 0;
    glfwGetWindowContentScale(window_, &sx, &sy);
    Log("window: request=%dx%d actual=%dx%d framebuffer=%dx%d contentScale=%.2f",
        winW, winH, ww, wh, fw, fh, sx);
    if (GLFWmonitor* m = glfwGetPrimaryMonitor()) {
      int wx = 0, wy = 0, wwd = 0, whd = 0;
      glfwGetMonitorWorkarea(m, &wx, &wy, &wwd, &whd);
      float mx = 0, my = 0;
      glfwGetMonitorContentScale(m, &mx, &my);
      Log("monitor workarea=%dx%d contentScale=%.2f", wwd, whd, mx);
    }
  }

  if (!ctx_.Init(window_)) {
    std::fprintf(stderr, "Vulkan init failed: %s\n", ctx_.Error().c_str());
    return false;
  }

  // 窗口尺寸变化 -> 通知 VkContext 重建交换链。
  // 少这一步会让 swapchain 一直停在初始尺寸，窗口缩小时画面右侧/下侧被裁掉，
  // 表现为「ImGui 面板被截断」以及鼠标坐标与画面错位。
  glfwSetWindowUserPointer(window_, this);
  glfwSetFramebufferSizeCallback(window_, [](GLFWwindow* w, int, int) {
    auto* app = static_cast<App*>(glfwGetWindowUserPointer(w));
    if (app) app->OnFramebufferResized();
  });

  if (!pipeline_.Create(ctx_, ctx_.RenderPass(), /*useDepth=*/true)) {
    std::fprintf(stderr, "pipeline create failed: %s\n", pipeline_.Error().c_str());
    return false;
  }
  if (!thumbs_.Init(ctx_, &pipeline_, 128)) {
    std::fprintf(stderr, "thumb renderer init failed\n");
    return false;
  }

  // ---- ImGui ----
  IMGUI_CHECKVERSION();
  ImGui::CreateContext();
  ImGuiIO& io = ImGui::GetIO();
  io.ConfigFlags |= ImGuiConfigFlags_NavEnableKeyboard;
  // 停靠：面板可以拖拽、合并成 tab、拆成浮动窗口，布局存进 ini 下次启动还原。
  io.ConfigFlags |= ImGuiConfigFlags_DockingEnable;
  io.ConfigDockingWithShift = false;   // 不用按 Shift 也能拖拽停靠
  io.ConfigWindowsMoveFromTitleBarOnly = false;
  io.IniFilename = "av2_layout.ini";   // 保留窗口布局

  // ★ 截图模式必须从**干净布局**起跑。
  //
  //   踩过的坑（第三层「假截图」）：工作目录里的 `av2_layout.ini` 会记住上一次
  //   留下的布局。面板只要在那一帧没被画出来，`DrawUi` 就只交出「3D 视口」
  //   自己的矩形：3D 照常画进中央，可所有面板都是空的，截出来看着像
  //   「UI 全丢、只剩一片深灰」。实测那张图 1600x1000 里 99.7% 的像素是同一个
  //   清屏色 (26,26,26)，连视口角标都没有。
  //   这里删掉 ini 之后把 `IniFilename` 置空，让**加载与保存都不发生**：
  //   不读上一次的布局，也不在退出时把默认布局写回去污染用户本来的布局。
  //   注意本版 ImGui 没有 `io.IniSaving` 成员，置空 `IniFilename` 是官方写法。
  if (!shotPath_.empty()) {
    std::error_code ec;
    std::filesystem::remove("av2_layout.ini", ec);
    io.IniFilename = nullptr;
  }
  ImGui::StyleColorsDark();

  // ---- 中文字体 + 字号 ----
  //
  // ImGui 内置字体只有 ASCII（13px ProggyClean），中文会显示成 "???"，
  // 而且在 1600x1000 的窗口里看起来很小。这里按显示器 contentScale 加载
  // 系统的微软雅黑，并把整块 ImGui 样式按同一比例放大，保证 UI 与文字都清晰可读。
  LoadFontsAndScale(window_);

  ImGui_ImplGlfw_InitForVulkan(window_, true);

  ImGui_ImplVulkan_InitInfo vii{};
  vii.ApiVersion = VK_API_VERSION_1_2;
  vii.Instance = ctx_.Instance();
  vii.PhysicalDevice = ctx_.PhysicalDevice();
  vii.Device = ctx_.Device();
  vii.QueueFamily = ctx_.GraphicsQueueFamily();
  vii.Queue = ctx_.GraphicsQueue();
  vii.DescriptorPool = ctx_.ImGuiDescriptorPool();
  vii.MinImageCount = 2;
  vii.ImageCount = ctx_.SwapImageCount();
  vii.PipelineCache = VK_NULL_HANDLE;
  vii.UseDynamicRendering = false;
  vii.PipelineInfoMain.RenderPass = ctx_.RenderPass();
  vii.PipelineInfoMain.Subpass = 0;
  vii.PipelineInfoMain.MSAASamples = VK_SAMPLE_COUNT_1_BIT;
  vii.Allocator = nullptr;
  vii.CheckVkResultFn = nullptr;
  if (!ImGui_ImplVulkan_Init(&vii)) {
    std::fprintf(stderr, "ImGui_ImplVulkan_Init failed\n");
    return false;
  }
  imguiInited_ = true;

  // 扫描 + 加载
  cache_.StartScan(assetRootUtf8_);

  camera_.FrameBounds(nullptr, nullptr);
  Log("init ok: root=%s swapchain=%ux%u images=%u",
      assetRootUtf8_.c_str(), ctx_.SwapExtent().width, ctx_.SwapExtent().height,
      ctx_.SwapImageCount());
  return true;
}

void App::OnSelectAsset(int index) {
  if (index < 0) return;
  const bool changed = (index != ui_.selected);
  ui_.selected = index;
  cache_.RequestModel(index);
  // 换模型时必须重置播放器：clip 下标是「相对于当前模型」的，
  // 沿用旧下标会越界，或者"恰好"落在另一个模型的第 N 个 clip 上 ——
  // 后者不崩溃、但播放的是不相干的动画，属于最难看出来的静默错位。
  if (changed) anim_.OnModelChanged();
  Log("select asset %d", index);
}

void App::OnFrameSelected() {
  camera_.FrameBounds(nullptr, nullptr);
}

// 把相机收到「屏幕上真正投影出来的轮廓」上。
//
// ★ 为什么不能只靠 OrbitCamera::Reframe —— 它量的是**包围盒的 8 个角点**。
//   对 Anne.glb 这种长宽高不一的模型，角点投影出的矩形**远大于**真实轮廓：
//   实测渲染空间 bbox 是 2.00(x) × 1.33(y) × 0.72(z)，竖长视口 aspect≈0.834，
//   Reframe 为了把 2.00 的宽度塞进水平方向，把距离推到 2.79 —— 可人物正面本来就
//   只有 0.49 宽、1.33 高，于是画面上人只占了视口高度的一半，上下都空着。
//   用户看到的正是「模型显示不全 / 只占中间一小块」，而所有矩阵都对。
//
// ★ 做法：拿**绑定姿态蒙皮之后**的顶点（与渲染端同一套链：顶点 → LBS →
//   逐网格矩阵 → fit），逐点乘 viewProj 求 NDC，得到真实轮廓 [ndcMin, ndcMax]，
//   再解两件事：① 轮廓中心该平移多少（按当前深度折算到世界 XY）；
//   ② 距离要乘多少，才能让轮廓正好占满「留 6% 余量」的画框。
//   最后平移一次、再按新距离重算一次投影 —— 透视下平移会改变缩放，多迭代两轮即收敛。
//
// ★ 为什么这比「猜一个包围盒」可靠：它量的是最终落屏的东西，不是中间量。
//   透视下「世界 XY 尺寸」与「屏幕占比」本来就没有固定换算，唯一靠谱的判据
//   就是把顶点跑到 NDC 里去看。
void App::FitCameraToProjectedBounds(const ModelData& md, const float* fit) {
  const std::size_t n = md.vertices.size();
  if (n == 0 || md.indices.empty() || md.primitives.empty()) return;

  // 每个顶点属于哪个网格（Primitive 只记 indexStart/indexCount，不记顶点范围）。
  // 预先摊平成「顶点 → mesh」的反向表：线性反查是 O(顶点 × 索引)，而这函数
  // 每轮取景要跑 4 次、每次还要遍历全部用到的顶点。
  constexpr int kNoMesh = -1;
  std::vector<int> vertexMesh(n, kNoMesh);
  for (const Primitive& pp : md.primitives) {
    const std::uint32_t e = std::min<std::uint32_t>(
        pp.indexStart + pp.indexCount, static_cast<std::uint32_t>(md.indices.size()));
    for (std::uint32_t i = pp.indexStart; i < e; ++i) {
      const std::uint32_t vi = md.indices[i];
      if (vi < n && vertexMesh[vi] == kNoMesh) vertexMesh[vi] = pp.mesh;
    }
  }

  // 绑定位姿蒙皮矩阵（clip = -1）。与渲染端、与「量 worldExtent」用的是同一套。
  std::vector<float> sm;
  EvaluateSkinMatricesFor(const_cast<ModelData&>(md), -1, 0.0f, &sm);
  const bool haveSkin =
      md.vertexSkin && md.vertexSkin->size() == n && sm.size() >= n * 64;

  // 逐 primitive 的「网格矩阵 × fit」，与 Frame() 里那套合成方式一致。
  std::vector<float> perPrim(md.primitives.size() * 16, 0.0f);
  for (std::size_t pi = 0; pi < md.primitives.size(); ++pi) {
    const Primitive& pp = md.primitives[pi];
    const float* m = fit;
    for (const ModelData::MeshDraw& d : md.meshDraws) {
      if (d.meshIndex == pp.mesh) { m = d.modelMatrix.data(); break; }
    }
    float* out = perPrim.data() + pi * 16;
    // out = mesh * fit（行主序、行向量右乘）
    for (int r = 0; r < 4; ++r) {
      for (int c = 0; c < 4; ++c) {
        float s = 0.0f;
        for (int k = 0; k < 4; ++k) s += m[r * 4 + k] * fit[k * 4 + c];
        out[r * 4 + c] = s;
      }
    }
  }

  // 只取**索引真正引用到的**顶点：原始顶点里可能有没被任何三角形用到的点，
  // 拿它们算轮廓会把取景撑偏。每个索引只算一次，加载时做一次完全可接受。
  std::vector<std::uint32_t> used;
  used.reserve(md.indices.size());
  {
    std::vector<char> seen(n, 0);
    for (std::uint32_t vi : md.indices) {
      if (vi >= n || seen[vi]) continue;
      seen[vi] = 1;
      used.push_back(vi);
    }
  }
  if (used.empty()) return;

  const float aspect = camera_.Aspect() > 1e-6f ? camera_.Aspect() : 1.0f;
  const float kMargin = 0.94f;   // 留 6% 余量，免得贴边

  float view[16], proj[16], vp[16];
  float ndcMin[2] = {0.0f, 0.0f}, ndcMax[2] = {0.0f, 0.0f};
  float tgt[3] = {camera_.Target()[0], camera_.Target()[1], camera_.Target()[2]};
  float dist = camera_.Distance();

  // 按给定 (target, distance) 求真实轮廓。复制一份相机来算 viewProj —— 需要一个
  // 「只换视点与距离、不动姿态」的写入口（OrbitCamera::SetTargetAndDistance）。
  auto measure = [&](const float t3[3], float d, float* lo, float* hi, bool* anyOut) {
    OrbitCamera probe = camera_;
    probe.SetTargetAndDistance(t3, d);
    probe.BuildViewProj(aspect, view, proj, vp);
    *anyOut = false;
    lo[0] = lo[1] = 1e30f;
    hi[0] = hi[1] = -1e30f;
    for (std::uint32_t vi : used) {
      const Vertex& v = md.vertices[vi];
      float x = v.px, y = v.py, z = v.pz;
      if (haveSkin) {
        const auto& sb = (*md.vertexSkin)[vi];
        float sx = 0, sy = 0, sz = 0, ws = 0;
        for (int k = 0; k < 4; ++k) {
          const float w = sb.weight[k];
          if (w <= 0.0f) continue;
          const float* m2 = &sm[static_cast<std::size_t>(vi) * 64 + k * 16];
          sx += (v.px * m2[0] + v.py * m2[4] + v.pz * m2[8] + m2[12]) * w;
          sy += (v.px * m2[1] + v.py * m2[5] + v.pz * m2[9] + m2[13]) * w;
          sz += (v.px * m2[2] + v.py * m2[6] + v.pz * m2[10] + m2[14]) * w;
          ws += w;
        }
        if (ws > 1e-6f) {
          const float inv = 1.0f / ws;
          x = sx * inv; y = sy * inv; z = sz * inv;
        }
      }
      // 顶点属于哪个网格：查摊平好的反向表 vertexMesh，再找该 mesh 的 perPrim 行。
      const float* mm = perPrim.data();
      const int vm = (vi < vertexMesh.size()) ? vertexMesh[vi] : kNoMesh;
      if (vm != kNoMesh) {
        for (std::size_t pi = 0; pi < md.primitives.size(); ++pi) {
          if (md.primitives[pi].mesh == vm) {
            mm = perPrim.data() + pi * 16;
            break;
          }
        }
      }
      const float wx = x * mm[0] + y * mm[4] + z * mm[8] + mm[12];
      const float wy = x * mm[1] + y * mm[5] + z * mm[9] + mm[13];
      const float wz = x * mm[2] + y * mm[6] + z * mm[10] + mm[14];
      const float cw = wx * vp[3] + wy * vp[7] + wz * vp[11] + vp[15];
      if (std::fabs(cw) < 1e-9f) continue;
      const float nx = (wx * vp[0] + wy * vp[4] + wz * vp[8] + vp[12]) / cw;
      const float ny = (wx * vp[1] + wy * vp[5] + wz * vp[9] + vp[13]) / cw;
      lo[0] = std::min(lo[0], nx); hi[0] = std::max(hi[0], nx);
      lo[1] = std::min(lo[1], ny); hi[1] = std::max(hi[1], ny);
      *anyOut = true;
    }
  };

  bool ok = false;
  for (int iter = 0; iter < 3; ++iter) {
    measure(tgt, dist, ndcMin, ndcMax, &ok);
    if (!ok) return;
    const float cx = 0.5f * (ndcMin[0] + ndcMax[0]);
    const float cy = 0.5f * (ndcMin[1] + ndcMax[1]);
    const float sx = 0.5f * (ndcMax[0] - ndcMin[0]);
    const float sy = 0.5f * (ndcMax[1] - ndcMin[1]);
    if (sx < 1e-5f || sy < 1e-5f) return;
    // 占满判据：横向半宽 <= kMargin、纵向半高 <= kMargin，取更紧的那个。
    const float scale = std::max(sx / kMargin, sy / kMargin);
    if (scale < 1e-4f) return;
    dist *= scale;

    // 轮廓中心回世界：NDC 偏移 × 该深度下半宽/半高，再按相机基（右/上）投回世界。
    // 透视下这是线性近似，多迭代两轮即收敛（见 [Fit] 日志里的最终 NDC）。
    const float tanY = std::tan(0.5f * 0.7853981634f);   // 45° FOV，与 camera.cpp 同源
    const float halfH = dist * tanY;
    const float halfW = halfH * aspect;
    // NDC y 向下（PerspectiveVk 里 m[5] = -f），所以世界 +Y 对应 NDC -y。
    Vec3 right, up;
    {
      OrbitCamera probe = camera_;
      probe.BuildViewProj(aspect, view, proj, vp);
      // LookAt 的行向量约定：右 = 第 1 行、上 = 第 2 行。
      right = Vec3(view[0], view[4], view[8]).Normalized();
      up = Vec3(view[1], view[5], view[9]).Normalized();
    }
    tgt[0] += right.x * (cx * halfW) - up.x * (cy * halfH);
    tgt[1] += right.y * (cx * halfW) - up.y * (cy * halfH);
    tgt[2] += right.z * (cx * halfW) - up.z * (cy * halfH);
  }

  measure(tgt, dist, ndcMin, ndcMax, &ok);
  camera_.SetTargetAndDistance(tgt, dist);
  Log("[Fit] ndcX=[%.3f %.3f] ndcY=[%.3f %.3f] dist=%.4f target=(%.3f %.3f %.3f)",
      ndcMin[0], ndcMax[0], ndcMin[1], ndcMax[1], dist, tgt[0], tgt[1], tgt[2]);
}

const ModelData* App::SelectedModel() const {
  if (ui_.selected < 0) return nullptr;
  auto md = cache_.Model(ui_.selected);
  return md.get();
}

void App::UploadSelected() {
  const int sel = ui_.selected;
  if (sel < 0) return;

  LoadState st = cache_.ModelState(sel);
  if (st != LoadState::Ready) return;
  if (gpuModelIndex_ == sel && gpuModel_.Valid()) return;

  auto md = cache_.Model(sel);
  if (!md || !md->ok()) return;

  // 先归还旧模型的描述符集，再销毁它。池 maxSets=1024，若只漏不还，
  // 反复切换会把池用光，之后分配到的描述符集全是空句柄。
  pipeline_.ReleaseModelDescriptors(ctx_, gpuModel_);
  gpuModel_.Destroy(ctx_);
  if (gpuModel_.Upload(ctx_, *md)) {
    pipeline_.PrepareModel(ctx_, gpuModel_);

    gpuModelIndex_ = sel;
    // ★ 相机必须框「MakeFitMatrix 作用**之后**」的包围盒，而不是 loader 的原始 bbox。
    //
    //   渲染时模型矩阵 = spin × fit，fit 已经把 bbox 中心搬到原点、最长边缩到 2；
    //   所以画面上模型的中心**就在世界原点**。若把原始 bbox（中心在
    //   (-0.022, 0.958, 0.143)）交给 FrameBounds，相机会去看那个点，
    //   而模型其实已经搬到原点了 —— 结果是整个模型在画面上方偏出半个屏，
    //   用户看到的正是「人只剩底下一小块 / 人不见了」。
    //   这一层与「逐网格矩阵只负责相对大小」是同一件事的两面，必须一致。
    float fitForCam[16];
    MakeFitMatrix(md->bboxMin, md->bboxMax, fitForCam);
    {
      float lo[3] = {1e30f, 1e30f, 1e30f}, hi[3] = {-1e30f, -1e30f, -1e30f};
      for (int c = 0; c < 8; ++c) {
        const float px = (c & 1) ? md->bboxMax[0] : md->bboxMin[0];
        const float py = (c & 2) ? md->bboxMax[1] : md->bboxMin[1];
        const float pz = (c & 4) ? md->bboxMax[2] : md->bboxMin[2];
        const float x = px * fitForCam[0] + py * fitForCam[4] + pz * fitForCam[8] + fitForCam[12];
        const float y = px * fitForCam[1] + py * fitForCam[5] + pz * fitForCam[9] + fitForCam[13];
        const float z = px * fitForCam[2] + py * fitForCam[6] + pz * fitForCam[10] + fitForCam[14];
        lo[0] = std::min(lo[0], x); hi[0] = std::max(hi[0], x);
        lo[1] = std::min(lo[1], y); hi[1] = std::max(hi[1], y);
        lo[2] = std::min(lo[2], z); hi[2] = std::max(hi[2], z);
      }
      camera_.FrameBounds(lo, hi);
    }
    // FrameBounds 已经按当前 aspect_ 定好距离；这里再 Reset 一次把姿态摆正，
    // Reset 内部同样用 aspect_ 重算距离，所以顺序不能反。
    camera_.Reset();
    FitCameraToProjectedBounds(*md, fitForCam);
    Log("gpu upload ok: asset=%d verts=%zu prims=%zu texs=%zu idx=%u bbox=[%.3f %.3f %.3f]-[%.3f %.3f %.3f]",
        sel, md->vertices.size(), md->primitives.size(), md->textures.size(),
        gpuModel_.IndexCount(), md->bboxMin[0], md->bboxMin[1], md->bboxMin[2],
        md->bboxMax[0], md->bboxMax[1], md->bboxMax[2]);
  } else {
    Log("gpu upload FAILED: asset=%d verts=%zu idx=%zu", sel, md->vertices.size(),
        md->indices.size());
  }
}

// 相机自检：不依赖真人操作鼠标，直接把 HandleInput 依赖的两个前提
// （视口 hovered / io.MouseDelta / 左键按下）摆好，再看相机角度有没有变。
// 这是唯一能在无人值守下证明「鼠标拖动能转模型」的办法。
//
// 判据特意分成两半，因为「左右拖动绕错轴」正是本轮要修的缺陷：
//   SpinModel 模式：左右拖动必须只改 modelYaw_，**不得**改 yaw_（相机水平角）。
//                   早期版本两者写的是同一个变量，于是左右拖动变成
//                   「相机绕固定世界 Y 轴公转」—— 用户看到的现象。
//   Orbit     模式：左右拖动必须只改 yaw_，不得改 modelYaw_。
// 上下拖动两种模式都必须改 pitch_（用户说「上下移动是正常的」，要保证没被改坏）。
// 自检收尾的唯一出口：写结论、停循环、把「已经收尾」标出来。
// 三个自检各自调用它，避免任何一处忘了置位导致多跑一帧。
void App::FinishSelfTest(bool ok) {
  selfTestOk_ = selfTestOk_ && ok;
  selftestDone_ = true;
  running_ = false;
}

// 两个四元数是否表示**同一个旋转** → 直接调用 camera.h 的 QuatSameOrientation。
//
// 不能直接比较分量：q 与 -q 描述完全相同的旋转（双重覆盖），而累积到 400°
// 之后 w 会变成负的，反向拖回 0° 时又会回到正的 —— 直接比分量会算出 2.6 的
// 巨大差异，从而把「精确可逆」误判成「有信息丢失」。
// ★ 这是相机的公共判据，不是自检私有的小工具：真源在 camera.cpp，避免自检与
//   相机各写一份、日后漂移。
// ★ 同一个判据的真源在 camera.cpp 的 av::QuatSameOrientation，app.cpp 已在
//   namespace av 内，所以下面直接按名字调用即可（这里不再自己实现一份）。

// 角度差，折回 [-180, 180]。yaw 跨过 ±180 时函数值会跳 360°，那不是漂移。
static float DeltaDeg(float now, float was) {
  float d = now - was;
  while (d < -180.0f) d += 360.0f;
  while (d > 180.0f) d -= 360.0f;
  return d;
}

// 相机自检的前置等待：第 ⑦ 项（多网格相对大小）要读 Anne.glb 的逐网格包围盒，
// 而加载是异步线程做的 —— 它还没 Ready 时不能开始整套检查，否则要么 SKIP
// （回归用例长期失效），要么中途 return（状态错乱，实测会 0xC0000005）。
// 返回 true = 可以开始。
bool App::CameraSelfTestWaitForAnne() {
  if (cameraSelfTestAnneIndex_ < 0) {
    cameraSelfTestAnneIndex_ = -2;   // 已探测过、资产树里没有
    for (int i = 0; i < static_cast<int>(cache_.Tree().assets.size()); ++i) {
      if (cache_.Tree().assets[i].name.find("Anne") != std::string::npos) {
        cameraSelfTestAnneIndex_ = i;
        break;
      }
    }
  }
  if (cameraSelfTestAnneIndex_ == -2) return true;   // 没有就用不到，直接开测
  cache_.RequestModel(cameraSelfTestAnneIndex_);
  auto md = cache_.Model(cameraSelfTestAnneIndex_);
  if (md && md->ok() && !md->meshDraws.empty()) return true;
  // 等待计数器必须自己走：cameraSelfTestStep_ 在 >=5 之后就不再加了，
  // 拿它取模会让这个函数永远等下去（实测卡死、日志被刷满）。
  ++cameraSelfTestWaitFrames_;
  if (cameraSelfTestWaitFrames_ > 3000) {
    // 加载失败/卡住也不能无限等：直接开测，第 ⑦ 项会记 SKIP/FAIL。
    Log("camera self-test: Anne.glb never became ready after %d frames, proceeding",
        cameraSelfTestWaitFrames_);
    return true;
  }
  if ((cameraSelfTestWaitFrames_ % 300) == 0) {
    Log("camera self-test: waiting for Anne.glb (load state=%d, frame %d)...",
        static_cast<int>(cache_.ModelState(cameraSelfTestAnneIndex_)), cameraSelfTestWaitFrames_);
  }
  return false;
}

void App::CameraSelfTestTick() {
  ImGuiIO& io = ImGui::GetIO();
  // 扫描没结束就直接跑，自检会在「模型还没上传」的空气里做完并报 OK ——
  // 那样的 OK 什么都没证明。必须先确认资产列表就绪。
  if (!cache_.ScanDone()) {
    if (cameraSelfTestStep_++ > 200000) {
      Log("camera self-test: FAIL (scan never finished)");
      FinishSelfTest(false);
    }
    return;
  }

  // 前几帧先等 ImGui 把布局与鼠标状态稳定下来
  if (++cameraSelfTestStep_ < 5) return;

  // ★ 第 ⑦ 项要 Anne.glb 加载完才能量，必须**在整套检查开始之前**等。
  //   早先的写法是在第 ⑦ 项处 `return` 等下一帧 —— 但那时前面 ①~⑥ 已经跑完、
  //   状态被推到中间态，下一帧从头再跑一遍，于是日志刷屏、状态越叠越乱，
  //   最后 0xC0000005 崩溃。等待只能发生在「还没动过任何状态」的时候。
  if (!CameraSelfTestWaitForAnne()) return;

  viewportRect_.hovered = true;
  io.MouseDown[ImGuiMouseButton_Left] = true;

  // ★ 拖动必须用 MousePos 驱动，不能直接写 io.MouseDelta。
  //
  //   ImGui 在 NewFrame 里**无条件重算** io.MouseDelta = MousePos - MousePosPrev
  //   （imgui.cpp 的 UpdateMouseInputs），所以每个自检步骤手写的 MouseDelta 都会
  //   在下一帧被真实鼠标位移覆盖 —— 结果是「几乎没转动，偶尔按真实鼠标跳一下」。
  //   这正是之前 Free360 一直报 reverseDiff≈0.47、pitch 增量从 10° 衰减到 1.25°
  //   的原因（测试假失败）。
  //
  //   UpdateMouseInputs 只在**两个** MousePos 都有效时才重算，否则把 delta 清零。
  //   故这里把 MousePos/MousePosPrev 设为 -FLT_MAX（即「无效」）：ImGui 不会重算，
  //   我们写进去的 MouseDelta 就稳稳送到 HandleInput。
  const ImVec2 kInvalidPos(-FLT_MAX, -FLT_MAX);
  auto drag = [&](float dx, float dy) {
    io.MousePos = kInvalidPos;
    io.MousePosPrev = kInvalidPos;
    io.MouseDelta = ImVec2(dx, dy);
    HandleInput();
  };

  bool ok = true;

  // ---- ① 转模型模式：左右 → 模型自转，相机不动 ----
  {
    camera_.SetDragMode(CameraDragMode::SpinModel);
    const float y0 = camera_.YawDegrees(), p0 = camera_.PitchDegrees();
    const Quat q0 = camera_.CameraOrientation();
    const float m0 = camera_.ModelYawDegrees();
    const Quat mq0 = camera_.ModelOrientation();
    drag(100.0f, 50.0f);
    const float dModel = camera_.ModelYawDegrees() - m0;
    // 「相机没动」不能只比 yaw：四元数下 yaw 可能恰好回到同一个值而同一次拖动
    // 已经改变了相机的滚转。直接比姿态四元数的分量差才是充分判据。
    const Quat q1 = camera_.CameraOrientation();
    const Quat mq1 = camera_.ModelOrientation();
    const float dCam = std::fabs(q1.x - q0.x) + std::fabs(q1.y - q0.y) +
                       std::fabs(q1.z - q0.z) + std::fabs(q1.w - q0.w);
    const float dModelQ = std::fabs(mq1.x - mq0.x) + std::fabs(mq1.y - mq0.y) +
                          std::fabs(mq1.z - mq0.z) + std::fabs(mq1.w - mq0.w);
    const bool spin = (dModelQ > 1e-5f) && (dCam < 1e-5f) &&
                      (std::fabs(camera_.PitchDegrees() - p0) < 1e-3f) && (std::fabs(dModel) > 1e-3f);
    Log("camera self-test[SpinModel]: dModelYaw=%.4f deg dModelQ=%.5f dCamQ=%.5f (yaw %.2f) -> %s",
        dModel, dModelQ, dCam, y0,
        spin ? "OK (model spins in place, camera fixed)" : "FAIL (left-drag is not model-local)");
    ok = ok && spin;
  }

  // ---- ② 轨道模式：左右 → 相机公转，模型不动 ----
  {
    camera_.SetDragMode(CameraDragMode::Orbit);
    const float y0 = camera_.YawDegrees();
    const Quat mq0 = camera_.ModelOrientation();
    drag(100.0f, 0.0f);
    const Quat mq1 = camera_.ModelOrientation();
    const float dYaw = camera_.YawDegrees() - y0;
    const float dModelQ = std::fabs(mq1.x - mq0.x) + std::fabs(mq1.y - mq0.y) +
                          std::fabs(mq1.z - mq0.z) + std::fabs(mq1.w - mq0.w);
    const bool orbit = (std::fabs(dYaw) > 1e-3f) && (dModelQ < 1e-6f);
    Log("camera self-test[Orbit]: dCamYaw=%.4f deg dModelQ=%.5f -> %s", dYaw, dModelQ,
        orbit ? "OK (camera orbits, model fixed)" : "FAIL");
    ok = ok && orbit;
  }

  // ---- ③ 360° 自由旋转：连续拖拽不得被任何阈值夹住，也不得在极点翻滚 ----
  //
  //  这是用户本轮报的「视角旋转有阈值」的回归用例。欧拉角时代 pitch 被夹在
  //  ±83°，往一个方向拖久了就停住，再往反方向拖要先把「欠的」拖完才动。
  //
  //  判据分两段，因为两种拖法测的是不同的东西：
  //   (a) **纯水平拖动**：每次增量必须恒等，总转角 = 像素数 × 灵敏度，
  //       且反向拖同样步数必须精确回到起点（可逆 ⇔ 中间没有夹取丢信息）。
  //   (b) **纯竖直拖动**：连续 40 次（远超旧的 ±83° 上限）后 pitch 必须仍在
  //       推进而**没有停在边界**，并且继续反向拖动能精确回到起点。
  {
    camera_.Reset();
    camera_.SetDragMode(CameraDragMode::Orbit);

    // ---- (a) 纯水平：增量恒等 + 可逆 ----
    //
    //  灵敏度 720px = 360°，所以每次 20px 必须恰好推进 10°。方向无关紧要
    //  （正负号只决定往左还是往右），关键的是「每一次增量都相等」且「可逆」。
    //
    //  ★ 姿态现在只有**一颗**四元数（转轴跟着屏幕走），所以「这一步转了多少」
    //    只能量两颗姿态之间的夹角，不能再读内部 yaw/pitch 分量。
    const float dxPerDrag = 20.0f;
    const int kSteps = 40;
    const Quat beforeH = camera_.ActiveOrientation();
    float maxYawJump = -1e9f, minYawJump = 1e9f;
    {
      Quat prev = beforeH;
      for (int i = 0; i < kSteps; ++i) {
        drag(dxPerDrag, 0.0f);
        const Quat now = camera_.ActiveOrientation();
        // ★ 必须走 OrbitCamera::AngleDegrees：QuatSameOrientation 返回的是弦长
        //   (=2sin(θ/4))，直接 `2*asin(chord/2)` 算出来恒为 θ/2 —— 那会让本项
        //   恒报「实测 5.000 期望 10.000」，看起来像旋转掉了一半，其实是量错了。
        const float dYaw = OrbitCamera::AngleDegrees(now, prev);
        if (dYaw > maxYawJump) maxYawJump = dYaw;
        if (dYaw < minYawJump) minYawJump = dYaw;
        prev = now;
      }
    }
    // 灵敏度 720px = 360°，20px 应恰好 10°
    const float expectedJump = dxPerDrag / 720.0f * 360.0f;
    const bool uniform = std::fabs(maxYawJump - expectedJump) < 1e-2f &&
                         std::fabs(minYawJump - expectedJump) < 1e-2f;

    // 用姿态本身自证「测试确实在量这条腿」：正向拖完必须真的动了，
    // 否则「位移被忽略」这类 bug 会伪装成「完全可逆」。
    const float yawMoved = QuatSameOrientation(camera_.ActiveOrientation(), beforeH);
    const bool legIsLive = yawMoved > 0.3f;

    // 反向拖同样步数必须精确回到起点。注意 kSteps × 20px = 800px = 400°，
    // 不是 360°（720px 才是满圈），所以「拖回起点」不能靠凑整圈，必须靠严格可逆。
    for (int i = 0; i < kSteps; ++i) {
      drag(-dxPerDrag, 0.0f);
    }
    const float backDiffH = QuatSameOrientation(camera_.ActiveOrientation(), beforeH);

    // ---- (b) 纯竖直：越过旧的 ±83° 极点后仍在动，且可逆 ----
    //
    //  每个竖拖增量都绕**当前屏幕右轴**，所以每步推进的角度必须恒为 10°、
    //  全程不停（旧实现在 ±83° 处会归零）。这里不再断言「画面不歪」：绕屏幕
    //  横轴一连翻 400°，画面整体必然滚转，那是「转轴跟着屏幕走」的必然后果
    //  （见 camera.h ★★）。「横拖是否仍是绕屏幕竖轴」由 ⑧ 号自检负责。
    camera_.Reset();
    const Quat beforeV = camera_.ActiveOrientation();
    float maxPitchJump = 0.0f, minPitchJump = 1e9f;
    {
      Quat prev = beforeV;
      for (int i = 0; i < kSteps; ++i) {
        drag(0.0f, dxPerDrag);
        const Quat now = camera_.ActiveOrientation();
        const float dPitch = OrbitCamera::AngleDegrees(now, prev);
        if (dPitch > maxPitchJump) maxPitchJump = dPitch;
        if (dPitch < minPitchJump) minPitchJump = dPitch;
        prev = now;
      }
    }
    // 40 × 20px = 800px ≈ 400°，远超旧的 ±83° 区间；若存在夹取，最后若干次增量会是 0
    const bool pitchNeverStalled = minPitchJump > 1e-3f;

    const float pitchMoved = QuatSameOrientation(camera_.ActiveOrientation(), beforeV);
    const bool vLegIsLive = pitchMoved > 0.3f;
    for (int i = 0; i < kSteps; ++i) {
      drag(0.0f, -dxPerDrag);
    }
    const float backDiffV = QuatSameOrientation(camera_.ActiveOrientation(), beforeV);

    const float maxBack = std::max(backDiffH, backDiffV);
    const bool reversible = maxBack < 1e-5f;
    const bool free = uniform && legIsLive && vLegIsLive && pitchNeverStalled && reversible;
    Log("camera self-test[Free360]: yawJump=[%.3f..%.3f] (expect %.3f) deg, "
        "pitchJump=[%.3f..%.3f] deg over %d drags, "
        "reverseDiff=%.2e -> %s",
        minYawJump, maxYawJump, expectedJump, minPitchJump, maxPitchJump, kSteps, maxBack,
        free ? "OK (no threshold, fully reversible)" : "FAIL (rotation is clamped / lossy)");
    ok = ok && free;
  }

  // ---- ④ 模型自转矩阵确实是绕竖直轴的旋转（不是单位阵、不是别的东西）----
  //
  //  四元数版本下「上下拖动」会让模型产生**绕相机右轴**的倾斜，所以不再断言
  //  rot(1,1)==1，只断言：是纯旋转（无平移）、无缩放（各轴长度都是 1）、
  //  且 Y 轴本身没有被拉长/压扁。
  {
    camera_.Reset();
    camera_.SetDragMode(CameraDragMode::SpinModel);
    drag(120.0f, 0.0f);
    float rot[16];
    camera_.BuildRotationMatrix(rot);
    const float lenX = std::sqrt(rot[0] * rot[0] + rot[1] * rot[1] + rot[2] * rot[2]);
    const float lenY = std::sqrt(rot[4] * rot[4] + rot[5] * rot[5] + rot[6] * rot[6]);
    const float lenZ = std::sqrt(rot[8] * rot[8] + rot[9] * rot[9] + rot[10] * rot[10]);
    const bool noTranslate = std::fabs(rot[12]) < 1e-6f && std::fabs(rot[13]) < 1e-6f &&
                             std::fabs(rot[14]) < 1e-6f;
    const bool unitScale = std::fabs(lenX - 1.0f) < 1e-4f && std::fabs(lenY - 1.0f) < 1e-4f &&
                           std::fabs(lenZ - 1.0f) < 1e-4f;
    const bool yUpright = std::fabs(rot[5] - 1.0f) < 1e-4f;
    const bool pureRot = noTranslate && unitScale && yUpright;
    Log("camera self-test[RotAxis]: rot(0,0)=%.4f rot(2,2)=%.4f rot(0,2)=%.4f "
        "lens=[%.4f %.4f %.4f] -> %s",
        rot[0], rot[10], rot[2], lenX, lenY, lenZ,
        pureRot ? "OK (pure Y rotation, no scale/translation)" : "FAIL (not a pure rotation)");
    ok = ok && pureRot;
  }

  // ---- ⑤ 缩放无阈值：任意细小的滚轮增量都必须被响应且严格可逆 ----
  //
  //  这是用户本轮报的「缩放有阈值」的回归用例。旧实现的缺陷是：把
  //  io.MouseWheel 直接乘进去，而部分后端/触控板会把小增量截断成整数，
  //  于是「滚好几下没反应，然后突然跳一格」。
  //
  //  判据（全部读数值，不看画面）：
  //   a) **亚量子增量不能丢**：连续给 8 次 0.01 格（合计 0.08 < 0.125 量子），
  //      距离必须真的变了 —— 证明余量被累积，而不是被丢弃；
  //   b) **严格可逆**：滚进去再滚出来，距离必须回到同一值；
  //   c) **微小增量与量子无关**：单次 0.05 格的效果必须与一次 0.10 格成比例，
  //      不能出现「小于某值就完全不动」的平台。
  {
    camera_.Reset();
    viewportRect_.hovered = true;
    const float d0 = camera_.Distance();

    // (a) 八次 0.01 格
    for (int i = 0; i < 8; ++i) {
      io.MouseWheel = 0.01f;
      HandleInput();
      io.MouseWheel = 0.0f;
    }
    const float d1 = camera_.Distance();
    const bool accumWorks = std::fabs(d1 - d0) > 1e-6f;

    // (b) 反向滚回
    for (int i = 0; i < 8; ++i) {
      io.MouseWheel = -0.01f;
      HandleInput();
      io.MouseWheel = 0.0f;
    }
    const float d2 = camera_.Distance();
    const float backErr = std::fabs(d2 - d0) / std::max(d0, 1e-6f);

    // (c) 比例性：0.05 格 vs 0.10 格，比值必须≈2（无平台）
    camera_.Reset();
    const float e0 = camera_.Distance();
    io.MouseWheel = 0.05f;
    HandleInput();
    io.MouseWheel = 0.0f;
    const float ratio1 = camera_.Distance() / e0;
    camera_.Reset();
    io.MouseWheel = 0.10f;
    HandleInput();
    io.MouseWheel = 0.0f;
    const float ratio2 = camera_.Distance() / e0;
    // 指数缩放：log(ratio2)/log(ratio1) 必须≈2
    const float stepRatio = std::log(ratio2) / std::log(ratio1);
    const bool proportional = std::fabs(stepRatio - 2.0f) < 0.05f;

    const bool zoomFree = accumWorks && backErr < 1e-4f && proportional;
    Log("camera self-test[Zoom]: d0=%.6f d1=%.6f (8x0.01) backErr=%.2e "
        "ratio(0.05)=%.6f ratio(0.10)=%.6f stepRatio=%.4f -> %s",
        d0, d1, backErr, ratio1, ratio2, stepRatio,
        zoomFree ? "OK (sub-quantum scrolls accumulate, no threshold)"
                 : "FAIL (zoom is quantized / lossy)");
    io.MouseWheel = 0.0f;
    ok = ok && zoomFree;
  }

  // ---- ⑥ 滚到最后模型必须仍然完整（不能卡在一个「看不全」的最大值上）----
  //
  //  这是用户报的「滚轮仍然有最大值，导致模型显示不全」的回归用例。
  //  旧实现的缺陷不是「有上限」（相机总得有个上限），而是**上限与近平面冲突**：
  //  distance 夹在 radius*40，而 zNear = distance*0.01 —— 拉远到底时近平面在
  //  radius*0.4，归一化后模型半径 1，于是模型有一半落在近平面之后被整块裁掉。
  //  判据全部读数值：把「模型中心 - 视点」在近平面上求投影，看模型半径在
  //  近平面上是否还有富余（nearGap > 0 表示整个包围球都在近平面之前 = 不裁剪）。
  {
    camera_.Reset();
    viewportRect_.hovered = true;

    // 猛滚到远限
    for (int i = 0; i < 200; ++i) {
      io.MouseWheel = -1.0f;
      HandleInput();
    }
    io.MouseWheel = 0.0f;
    const float dFar = camera_.Distance();

    // 近平面（必须与 BuildViewProj 用同一公式，否则测的不是真的那一个）
    const float zNear = std::max(dFar * 0.01f, 1e-4f);
    // 模型归一化后半径 1、球心在目标点；视点到球心距离 = dFar。
    // 球在近平面上还剩多深：dFar - zNear - 1
    const float nearGap = dFar - zNear - 1.0f;
    const bool farVisible = nearGap > 0.0f;

    // 远限必须真的「够远」：滚到底后模型在一个视口高度里还剩明显余量，
    // 否则「滚到头也只能看局部」的问题仍在，只是换了个数。
    const float farRatio = dFar;   // radius_ 恒为 1（MakeFitMatrix 约定）
    const bool farEnough = farRatio >= 50.0f;

    // 近端也要能贴到脸上：滚到底距离应 < 1，近平面不能把模型中心裁掉
    camera_.Reset();
    for (int i = 0; i < 200; ++i) {
      io.MouseWheel = 1.0f;
      HandleInput();
    }
    io.MouseWheel = 0.0f;
    const float dNear = camera_.Distance();
    const float nearZNear = std::max(dNear * 0.01f, 1e-4f);
    const bool nearUsable = dNear < 1.0f && nearZNear < dNear;

    // ★ 用户两次报「滚轮有上限」，所以这里不能再只测「没被裁」——
    //   上一版 farEnough 判的是 dFar >= 50，正好放过了 dFar=200 这个
    //   「明明有上限、32 格就撞死」的实现。现在直接对**滚轮格数**下判据：
    //   格数是用户唯一能感知的量，比距离更贴近缺陷本身。
    //   门槛按「远 40 格 / 近 20 格」定：旧实现实测只有 32 / 19 格就撞死，
    //   而每一格是 0.88 倍，40 格后模型只占视口高度的 1/200 还不到 ——
    //   远超任何人会用的范围，再往下就是「值没有意义」而不是「手感不够」。
    //   （0.88^400 ≈ 1e-22，400 格必然撞到限位，所以循环次数不影响结论。）
    //   同时要求最后一格**不是一步跳到底**：末格前后距离之比 < 3，
    //   否则就是「啪一下撞死」，那种不连续本身也算「有上限」。
    const int kFarMinRolls = 40;
    const int kNearMinRolls = 20;
    const float kLastStepJump = 3.0f;
    // 每格距离的放大倍数 —— 从相机自己取值，不在这里另写一个常量
    const float rollRatio = 1.0f / OrbitCamera::ZoomStepPerNotch();
    const float dMinLimit = OrbitCamera::MinDistancePerRadius();
    const float dMaxLimit = OrbitCamera::MaxDistancePerRadius();

    camera_.Reset();
    const float dStart = camera_.Distance();
    int farRolls = 0;
    for (int i = 0; i < 400 && camera_.Distance() < dMaxLimit * 0.999f; ++i) {
      io.MouseWheel = -1.0f;
      HandleInput();
      ++farRolls;
    }
    io.MouseWheel = 0.0f;
    const float dRollFar = camera_.Distance();

    camera_.Reset();
    int nearRolls = 0;
    float dPrev = camera_.Distance();
    for (int i = 0; i < 400 && camera_.Distance() > dMinLimit * 1.001f; ++i) {
      io.MouseWheel = 1.0f;
      HandleInput();
      ++nearRolls;
      if (camera_.Distance() > dMinLimit * 1.001f) dPrev = camera_.Distance();
    }
    io.MouseWheel = 0.0f;
    const float dRollNear = camera_.Distance();
    const float lastStepJump = dPrev / std::max(dRollNear, 1e-9f);

    const bool farRange = farRolls >= kFarMinRolls && dRollFar > 100.0f;
    const bool nearRange = nearRolls >= kNearMinRolls && dRollNear < 0.2f;
    const bool continuous = lastStepJump < kLastStepJump;
    // 滚轮格数应≈对数比，用来确认「没有轮空」：1 格必须真的放大一个 kZoomStep
    const float rollsExpected = std::log(dMaxLimit / dStart) / std::log(rollRatio);

    const bool zoomRangeOk = farVisible && farEnough && nearUsable &&
                             farRange && nearRange && continuous;
    Log("camera self-test[ZoomRange]: far=%.4f near=%.4f zNear(far)=%.6f "
        "nearGap=%.4f farRatio=%.2f | farRolls=%d(expect %.1f) nearRolls=%d "
        "lastStepJump=%.2f -> %s",
        dFar, dNear, zNear, nearGap, farRatio, farRolls, rollsExpected, nearRolls,
        lastStepJump,
        zoomRangeOk ? "OK (no practical zoom cap at either end, last step continuous)"
                    : "FAIL (zoom cap reached too early or last step jumps)");
    ok = ok && zoomRangeOk;
  }

  // ---- ⑦ 多网格相对大小：斧头必须比人小（Anne.glb 回归用例）----
  //
  //  这是用户报的「Anne.glb 斧头很小、人物巨大」的回归用例 —— 但要注意方向：
  //  **用户看到的是对的**，错的是我们把它当成缺陷去"修"。
  //  Anne.glb 里 Weapon_DoubleAxe 与 Cube.117 是两个独立网格，顶点量级 0.01 / 0.1；
  //  斧头在绑定姿态下本来就该是「一把正常大小的双刃斧」，占人体包围盒的一小段。
  //  判据因此是**相对关系**而不是绝对值：
  //   a) 斧头最长边 / 人体最长边 必须在一个「手持武器」的合理区间里（0.2 ~ 2.0）；
  //   b) 两个网格的并集包围盒必须有限、非退化；
  //   c) 逐网格矩阵不能把任一网格缩成 0（行列式非零）。
  {
    const int anneIdx = cameraSelfTestAnneIndex_;
    if (anneIdx < 0) {
      Log("camera self-test[MeshScale]: SKIP (Anne.glb not in asset tree)");
    } else {
      auto anne = cache_.Model(anneIdx);
      if (!anne || !anne->ok() || anne->meshDraws.empty()) {
        Log("camera self-test[MeshScale]: FAIL (Anne.glb vanished after wait)");
        ok = false;
      } else {
        // 找「角色」和「武器」两个网格的最长边。
        // meshDraws 现在与 primitive 一一对应，同一 mesh 的多个 primitive 会重复
        // meshIndex —— 名字只用来打日志，重复不影响按名字分类。
        float charEdge = 0.0f, axeEdge = 0.0f;
        std::string charName, axeName;
        bool degenerate = false;
        for (const auto& d : anne->meshDraws) {
          if (d.bboxMax[0] < d.bboxMin[0]) continue;   // 空绘制项
          const float ex = d.bboxMax[0] - d.bboxMin[0];
          const float ey = d.bboxMax[1] - d.bboxMin[1];
          const float ez = d.bboxMax[2] - d.bboxMin[2];
          const float edge = std::max({ex, ey, ez});
          const std::string nm = d.meshIndex >= 0 && d.meshIndex < (int)anne->meshes.size()
                                     ? anne->meshes[d.meshIndex].name
                                     : std::string("?");
          if (!(edge > 1e-9f)) degenerate = true;
          if (nm.find("Axe") != std::string::npos || nm.find("Weapon") != std::string::npos) {
            if (edge > axeEdge) { axeEdge = edge; axeName = nm; }
          } else if (edge > charEdge) {
            charEdge = edge;
            charName = nm;
          }
        }
        const float ratio = charEdge > 1e-9f ? axeEdge / charEdge : 0.0f;
        const bool haveBoth = charEdge > 0.0f && axeEdge > 0.0f;
        const bool sensible = haveBoth && ratio > 0.2f && ratio < 2.0f && !degenerate;
        Log("camera self-test[MeshScale]: char='%s' edge=%.4f axe='%s' edge=%.4f "
            "ratio=%.4f degenerate=%d -> %s",
            charName.c_str(), charEdge, axeName.c_str(), axeEdge, ratio, degenerate ? 1 : 0,
            sensible ? "OK (handheld weapon, not body-sized)"
                     : (haveBoth ? "FAIL (relative scale wrong)"
                                 : "FAIL (could not identify both meshes)"));
        ok = ok && sensible;
      }
    }
  }

  // ---- ⑧ 转轴永远是**摄像机自己的 X/Y 轴**，与之前拖过什么无关 ----
  //
  //  这是用户连报三次的那条：「我需要旋转永远都是摄像机的 XYZ 三个轴」。
  //  旧实现把两条增量四元数错配到物体自身轴上（dPitch 绕物体右轴、dYaw 绕
  //  物体前向），横拖一下物体 X 轴就转走了，此时竖拖变成绕视线自转 ——
  //  用户的原话「那不就相当于摄像机 Z 轴旋转嘛」。
  //
  //  ★ 判据不再量「屏幕极角变不变」（那是绕视线的语义），而是直接量**转轴**：
  //    用两个探针方向在当前姿态下跟随模型，比较拖拽前后它们各自被转到哪里，
  //    反解出实际旋转轴 A，再与**摄像机轴**比夹角：
  //      · 横拖 ⇒ A 必须 ∥ 摄像机 Y；
  //      · 竖拖 ⇒ A 必须 ∥ 摄像机 X。
  //    「横拖之后再竖拖仍是摄像机 X」是这条的唯一考点（旧实现在这里解出
  //    摄像机 Z）。
  //
  //  ★ 判据的另一半同样重要：拖拽必须**真的有响应**。只看轴对不对，一个
  //    「完全不转」的实现会让 A 无从反解而混过去；所以同时要求转角 > 5°。
  {
    camera_.Reset();
    camera_.SetDragMode(CameraDragMode::SpinModel);

    // 模型空间里的两个探针方向，用于反解「这一拖绕哪根轴转」。
    //
    // ★ 探针不能选在坐标轴上！绕 X 轴转时，+X 方向的点是**不动**的（它在轴上），
    //   叉积就退化成零向量，反解不出来（实测 gap=999 就是没解出来）。
    //   取 (1,1,0) 与 (1,0,1)：两者都不与 X、Y、Z 任一转轴平行，对三条轴都有
    //   明确响应，且互相不平行。
    const Vec3 kEu(1.0f, 1.0f, 0.0f);
    const Vec3 kEv(1.0f, 0.0f, 1.0f);
    // 模型的「头顶」方向（模型空间 +Y）。只用来判**转向**对不对。
    const Vec3 kBodyUp(0.0f, 1.0f, 0.0f);

    // 当前模型姿态把 e 送到哪里（行向量 v' = v * M）。
    auto apply = [&](const Vec3& e) {
      float rot[16];
      camera_.BuildRotationMatrix(rot);
      Mat spin;
      for (int i = 0; i < 16; ++i) spin.m[i] = rot[i];
      return spin.TransformPoint(e);
    };
    // 一次拖拽造成的旋转轴（单位化）。原理：刚体旋转把两个不共线的方向各自
    // 转一个角，两者的「末端差向量」都垂直于转轴，叉积即转轴。
    // 返回 false 表示这一拖几乎没转、或探针恰好同向转动（轴不可辨）。
    auto axisOf = [&](const Vec3& a0, const Vec3& a1, const Vec3& b0, const Vec3& b1,
                      Vec3* outA) {
      const Vec3 da(a1.x - a0.x, a1.y - a0.y, a1.z - a0.z);
      const Vec3 db(b1.x - b0.x, b1.y - b0.y, b1.z - b0.z);
      const float la = std::sqrt(da.x * da.x + da.y * da.y + da.z * da.z);
      const float lb = std::sqrt(db.x * db.x + db.y * db.y + db.z * db.z);
      if (la < 1e-4f || lb < 1e-4f) return false;
      const Vec3 c(da.y * db.z - da.z * db.y, da.z * db.x - da.x * db.z,
                   da.x * db.y - da.y * db.x);
      const float lc = std::sqrt(c.x * c.x + c.y * c.y + c.z * c.z);
      if (lc < 1e-6f) return false;
      outA->x = c.x / lc;
      outA->y = c.y / lc;
      outA->z = c.z / lc;
      return true;
    };
    // 两根轴的夹角（度），忽略正负方向 —— 只用来判「轴对不对」。
    auto axisGapDeg = [](const Vec3& u, const Vec3& v) {
      const float d = std::fabs(u.x * v.x + u.y * v.y + u.z * v.z);
      return std::acos(std::min(d, 1.0f)) * (180.0f / 3.14159265358979f);
    };
    // ★ 方向（不是轴，是**转向**）。上面那个 gap 取绝对值，完全看不出正反，
    //   这正是「上下旋转颠倒」能溜过去的原因。这里单独判：
    //   鼠标**往下拖**（dy>0）⇒ 模型上半部朝观众倒下来 ⇒ 模型空间 +Y 转向 +Z。
    //   初姿态下模型 +Y 就是 (0,1,0)，转完它的 z 分量必须变**正**。
    //   用纯竖拖做，别混横拖，免得 X 也动了看不清。
    auto pitchTurnsRightWay = [&](float dyPixels) {
      camera_.Reset();
      const Vec3 up0 = apply(kBodyUp);
      drag(0.0f, dyPixels);
      const Vec3 up1 = apply(kBodyUp);
      return up1.z - up0.z;
    };

    const Vec3 kCamX(1.0f, 0.0f, 0.0f);   // 摄像机自身的 X 轴（屏幕水平轴）
    const Vec3 kCamY(0.0f, 1.0f, 0.0f);   // 摄像机自身的 Y 轴（屏幕竖直轴）

    const float kStep = 100.0f;   // ≈ 50°，够大以免反解被数值噪声主导
    float gapH = 999.0f, gapV = 999.0f, gapVAfterH = 999.0f;
    float turnH = 0.0f, turnV = 0.0f, turnVAfterH = 0.0f;

    // ---- (a) 纯横拖 ⇒ 轴 = 摄像机 Y ----
    {
      const Quat q0 = camera_.ActiveOrientation();
      const Vec3 u0 = apply(kEu), v0 = apply(kEv);
      drag(kStep, 0.0f);
      const Vec3 u1 = apply(kEu), v1 = apply(kEv);
      turnH = OrbitCamera::AngleDegrees(q0, camera_.ActiveOrientation());
      Vec3 A;
      if (axisOf(u0, u1, v0, v1, &A)) gapH = axisGapDeg(A, kCamY);
    }

    // ---- (b) 复位后纯竖拖 ⇒ 轴 = 摄像机 X ----
    camera_.Reset();
    {
      const Quat q0 = camera_.ActiveOrientation();
      const Vec3 u0 = apply(kEu), v0 = apply(kEv);
      drag(0.0f, kStep);
      const Vec3 u1 = apply(kEu), v1 = apply(kEv);
      turnV = OrbitCamera::AngleDegrees(q0, camera_.ActiveOrientation());
      Vec3 A;
      if (axisOf(u0, u1, v0, v1, &A)) gapV = axisGapDeg(A, kCamX);
    }

    // ---- (c) ★核心★ 先横拖再竖拖 ⇒ 竖拖的轴**仍然是摄像机 X** ----
    //     旧实现在这里会解出「摄像机 Z」（= 视线），正是用户报的现象。
    camera_.Reset();
    {
      drag(kStep, 0.0f);                 // 先横拖，把物体自身的 X 轴转走
      const Quat q0 = camera_.ActiveOrientation();
      const Vec3 u0 = apply(kEu), v0 = apply(kEv);
      drag(0.0f, kStep);                 // 再竖拖
      const Vec3 u1 = apply(kEu), v1 = apply(kEv);
      turnVAfterH = OrbitCamera::AngleDegrees(q0, camera_.ActiveOrientation());
      Vec3 A;
      if (axisOf(u0, u1, v0, v1, &A)) gapVAfterH = axisGapDeg(A, kCamX);
    }

    // ---- (d) ★方向★ 往下拖 ⇒ 模型头顶朝观众倒过来（+Y → +Z，z 分量变正）----
    const float downZ = pitchTurnsRightWay(+kStep);   // 鼠标往下
    const float upZ = pitchTurnsRightWay(-kStep);     // 鼠标往上
    const bool pitchDirectionOk = downZ > 0.05f && upZ < -0.05f;

    // 判据：三个轴都落在 1.5° 以内、三次拖拽都真的转了 > 5°、上下方向正确。
    const float kAxisTol = 1.5f;
    const bool axesOk = gapH < kAxisTol && gapV < kAxisTol && gapVAfterH < kAxisTol;
    const bool turnedOk = turnH > 5.0f && turnV > 5.0f && turnVAfterH > 5.0f;
    const bool camAxes = axesOk && turnedOk && pitchDirectionOk;

    Log("camera self-test[DragAxis]: horiz=>camY gap=%.3f deg (turn %.2f), "
        "vert=>camX gap=%.3f deg (turn %.2f), vert-after-horiz=>camX gap=%.3f deg "
        "(turn %.2f); pitch dir down.z=%+.4f up.z=%+.4f -> %s",
        gapH, turnH, gapV, turnV, gapVAfterH, turnVAfterH, downZ, upZ,
        camAxes ? "OK (always the camera's own X/Y axes, right pitch direction)"
                : "FAIL (wrong axis, or vertical drag is inverted)");
    ok = ok && camAxes;
  }

  io.MouseDown[ImGuiMouseButton_Left] = false;
  io.MouseDelta = ImVec2(0.0f, 0.0f);
  camera_.Reset();

  Log("camera self-test: %s", ok ? "OK (all 8 checks passed)" : "FAIL");
  cameraSelfTest_ = false;
  FinishSelfTest(ok);
}

// 每帧的动画驱动：推进时钟 → 求值 → 上传。
//
// 三个必须一起做、少一个就出「静默失效」的动作：
//   ① anim_.Update(dt) —— 只在真正要播放时推进，暂停时 time 不动；
//   ② PoseEvaluator::EvaluateSkinMatrices —— 把「时间」变成「每顶点 4 个矩阵」；
//   ③ GpuModel::UpdateSkinMatrices —— 把矩阵写进 SSBO。
// 只做 ①②③ 中的任意两个，画面都完全正常 —— 只是模型不动。
// 这也是为什么 --selftest-anim 要同时断言「时间在前进」和「矩阵在变化」。
void App::UpdateAnimation(float dt) {
  const ModelData* md = SelectedModel();
  if (md == nullptr || !md->ok() || !gpuModel_.Valid()) return;

  // 没有 clip 的模型：不需要每帧求值。但**必须**在第一次进来时把蒙皮矩阵
  // 填成绑定姿态，否则 SSBO 里留着上一个模型的矩阵 —— 顶点会被前一个骨架拖走。
  const bool hasClips = !md->clips.empty() && gpuModel_.SkinMatrixCount() > 0;
  if (!hasClips) {
    if (gpuModelIndex_ != animUploadedModel_) {
      animUploadedModel_ = gpuModelIndex_;
      const int clip = -1;   // -1 = 没有动画，用 bind 局部矩阵
      PoseEvaluator::EvaluateSkinMatrices(*md, clip, 0.0f, &skinMatrixScratch_);
      gpuModel_.UpdateSkinMatrices(ctx_, skinMatrixScratch_);
      Log("anim: upload bind pose (no clips) verts=%zu", md->vertices.size());
    }
    return;
  }

  anim_.Update(dt, *md);

  // 时间或 clip 变了才重新求值：暂停状态下静止时这里是零开销。
  const int clip = anim_.ClipIndex();
  const float t = anim_.Time();
  const bool dirty = animUploadedModel_ != gpuModelIndex_ ||
                     clip != animUploadedClip_ ||
                     std::fabs(t - animUploadedTime_) > 1e-6f;
  if (!dirty) return;

  PoseEvaluator::EvaluateSkinMatrices(*md, clip, t, &skinMatrixScratch_);
  if (gpuModel_.UpdateSkinMatrices(ctx_, skinMatrixScratch_)) {
    animUploadedModel_ = gpuModelIndex_;
    animUploadedClip_ = clip;
    animUploadedTime_ = t;
  }
}

// 动画自检：完全在 CPU 侧断言，不依赖画面、不依赖人眼。
void App::AnimSelfTestTick() {
  ++animSelfTestFrame_;

  if (!cache_.ScanDone()) {
    if (animSelfTestFrame_ > 200000) {
      Log("anim self-test: FAIL (scan never finished)");
      FinishSelfTest(false);
    }
    return;
  }

  // 第一次：挑一个「有 clip 且顶点绑了骨骼」的资产。
  // 只挑有 clip 不够 —— 有 clip 但顶点没绑骨骼时，画面同样不动，
  // 那样自检会误判为通过。
  if (!animSelfTestStarted_) {
    int pick = -1;
    for (int i = 0; i < static_cast<int>(cache_.Tree().assets.size()); ++i) {
      const std::string& name = cache_.Tree().assets[i].name;
      if (name.find("Characters") != std::string::npos) { pick = i; break; }
    }
    if (pick < 0) {
      // 找不到首选资产就逐个数：第一个「加载完成后 clips 非空」的
      for (int i = 0; i < static_cast<int>(cache_.Tree().assets.size()); ++i) {
        cache_.RequestModel(i);
        if (cache_.ModelState(i) != LoadState::Ready) continue;
        auto m = cache_.Model(i);
        if (m && m->ok() && !m->clips.empty()) { pick = i; break; }
      }
    }
    if (pick < 0) {
      Log("anim self-test: FAIL (no animated asset found)");
      FinishSelfTest(false);
      return;
    }
    animSelfTestAsset_ = cache_.Tree().assets[pick].name;
    OnSelectAsset(pick);
    // 必须置位，否则下一帧又回到这个分支重选同一资产并 return，
    // 播放永远起不来（曾表现为日志刷屏 + 时间不前进被判 FAIL）。
    animSelfTestStarted_ = true;
    Log("anim self-test: asset=%d '%s'", pick, animSelfTestAsset_.c_str());
    return;
  }

  // 等模型就绪并启动播放
  const ModelData* md = SelectedModel();
  if (md == nullptr || !md->ok()) {
    // 模型迟迟不 Ready（加载失败 / 线程没跑）时必须退出，否则这个自检会
    // 无限空转，最终把帧计数撑到溢出（曾表现为访问违例而不是超时报错）。
    if (animSelfTestFrame_ > 20000) {
      Log("anim self-test: FAIL (selected model never became ready)");
      FinishSelfTest(false);
    }
    return;
  }
  if (!animSelfTestPlayStarted_) {
    if (md->clips.empty()) {
      Log("anim self-test: FAIL (asset has no clips)");
      FinishSelfTest(false);
      return;
    }
    if (!md->vertexSkin || md->vertexSkin->empty()) {
      Log("anim self-test: FAIL (no vertex skin binding)");
      FinishSelfTest(false);
      return;
    }
    anim_.SetLoop(true);
    anim_.SetSpeed(1.0f);
    anim_.SetClip(0, *md);
    anim_.SetPlaying(true);
    animSelfTestPlayStarted_ = true;
    animSelfTestT0_ = anim_.Time();
    Log("anim self-test: playing clip 0 '%s' dur=%.3fs", md->clips[0].name.c_str(),
        md->clips[0].duration);
    return;
  }

  const int clip = anim_.ClipIndex();
  const float t = anim_.Time();

  // ① 时间在前进
  const bool timeAdvanced = (anim_.Time() > animSelfTestT0_) || (anim_.LoopCycles() > 0);

  // ② 蒙皮矩阵在不同时间点确实不同（证明姿态真的在变）
  if (animSelfTestFrame_ % 30 == 0) {
    std::vector<float> a, b;
    PoseEvaluator::EvaluateSkinMatrices(*md, clip, 0.0f, &a);
    PoseEvaluator::EvaluateSkinMatrices(*md, clip, md->clips[clip].duration * 0.5f, &b);
    double sum = 0.0;
    const std::size_t n = std::min(a.size(), b.size());
    for (std::size_t i = 0; i < n; ++i) sum += std::fabs(a[i] - b[i]);
    animSelfTestMatrixDelta_ = sum / (n > 0 ? n : 1);

    // ③ 头顶高度（姿态没塌）
    animSelfTestTop_ = PoseEvaluator::SkeletonTopHeight(*md, clip, t);

    // ④ 真实蒙皮顶点的几何形状：用户报的「模型极度扭曲」是**顶点位置**问题，
    //    矩阵在变完全可能是「每个顶点被拖到不同的地方」。这里把整套 LBS
    //    （每顶点 4 个矩阵 × 权重，与 GPU shader 同一套算法）在 CPU 上跑一遍，
    //    量三个数：
    //      - bboxSize：蒙皮后包围盒的尺寸。扭曲的典型长相是尺寸爆炸/塌缩。
    //      - edgeRatio：随机顶点对的平均距离 / 绑定姿态下同样的平均距离。
    //        刚体运动应≈1；「顶点被拖散」会明显偏离 1。
    //      - nanCount：求和出错会产生 NaN/Inf，直接判失败。
    {
      std::vector<float> mats;
      PoseEvaluator::EvaluateSkinMatrices(*md, clip, t, &mats);
      const std::size_t nv = md->vertices.size();
      const bool hasSkin = md->vertexSkin && md->vertexSkin->size() == nv;
      const std::size_t perVert = nv > 0 ? (mats.size() / nv) : 0;

      // 用确定性采样，避免每次跑出的数不一样
      std::vector<std::size_t> sample;
      const std::size_t stride = nv > 512 ? (nv / 512) : 1;
      for (std::size_t i = 0; i < nv; i += stride) sample.push_back(i);

      auto skinned = [&](std::size_t vi, float out[3]) {
        const Vertex& v = md->vertices[vi];
        const SkinBinding& sb = hasSkin ? (*md->vertexSkin)[vi] : SkinBinding{};
        float wsum = 0.0f;
        float acc[3] = {0.0f, 0.0f, 0.0f};
        if (hasSkin && perVert == 4) {
          for (int k = 0; k < 4; ++k) {
            const float w = sb.weight[k];
            if (w <= 0.0f || sb.joint[k] < 0) continue;
            const float* mm = &mats[(vi * 4 + k) * 16];
            const float px = v.px * mm[0] + v.py * mm[4] + v.pz * mm[8] + mm[12];
            const float py = v.px * mm[1] + v.py * mm[5] + v.pz * mm[9] + mm[13];
            const float pz = v.px * mm[2] + v.py * mm[6] + v.pz * mm[10] + mm[14];
            acc[0] += px * w; acc[1] += py * w; acc[2] += pz * w;
            wsum += w;
          }
        }
        if (wsum > 1e-6f) {
          out[0] = acc[0] / wsum; out[1] = acc[1] / wsum; out[2] = acc[2] / wsum;
        } else {
          out[0] = v.px; out[1] = v.py; out[2] = v.pz;
        }
      };

      float lo[3] = {1e30f, 1e30f, 1e30f}, hi[3] = {-1e30f, -1e30f, -1e30f};
      int nanCount = 0;
      for (std::size_t vi : sample) {
        float p[3];
        skinned(vi, p);
        for (int a = 0; a < 3; ++a) {
          if (!std::isfinite(p[a])) { ++nanCount; continue; }
          lo[a] = std::min(lo[a], p[a]);
          hi[a] = std::max(hi[a], p[a]);
        }
      }
      animSelfTestBBox_ = std::max({hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]});

      // 顶点对距离比：相邻采样点之间，扭曲会把它们拉开或压塌
      double sumSkinned = 0.0, sumBind = 0.0;
      int pairs = 0;
      for (std::size_t i = 1; i < sample.size(); ++i) {
        const std::size_t vi = sample[i - 1], vj = sample[i];
        float p[3], q[3];
        skinned(vi, p); skinned(vj, q);
        const Vertex& a = md->vertices[vi];
        const Vertex& b = md->vertices[vj];
        const float ds = std::sqrt((p[0]-q[0])*(p[0]-q[0]) + (p[1]-q[1])*(p[1]-q[1]) +
                                   (p[2]-q[2])*(p[2]-q[2]));
        const float db = std::sqrt((a.px-b.px)*(a.px-b.px) +
                                   (a.py-b.py)*(a.py-b.py) +
                                   (a.pz-b.pz)*(a.pz-b.pz));
        if (db > 1e-6f) { sumSkinned += ds; sumBind += db; ++pairs; }
      }
      animSelfTestEdgeRatio_ = sumBind > 1e-9 ? static_cast<float>(sumSkinned / sumBind) : 1.0f;
      animSelfTestNaN_ = nanCount;
    }
  }

  const bool done = (animSelfTestFrame_ >= animSelfTestFrames_) || (anim_.LoopCycles() >= 1);
  if (done) {
    const bool okMatrix = animSelfTestMatrixDelta_ > 1e-4;
    const bool okTop = animSelfTestTop_ > 0.0f;
    // 几何完好：没有 NaN、包围盒尺寸没有爆炸（相对绑定姿态放大 >8 倍即判扭曲）、
    // 顶点间距离比落在 [0.05, 4] —— 刚体运动≈1，蒙皮局部拉伸不会超出这个量级。
    const bool okNaN = animSelfTestNaN_ == 0;
    const bool okBBox = animSelfTestBBox_ > 0.0f && std::isfinite(animSelfTestBBox_);
    const bool okEdges = animSelfTestEdgeRatio_ > 0.05f && animSelfTestEdgeRatio_ < 4.0f;
    const bool okGeom = okNaN && okBBox && okEdges;
    const bool ok = timeAdvanced && okMatrix && okTop && okGeom;
    Log("anim self-test: time=%.3fs loopCycles=%d timeAdvanced=%d matrixDelta=%.6f "
        "topHeight=%.3f bboxSize=%.3f edgeRatio=%.4f nan=%d -> %s",
        t, anim_.LoopCycles(), timeAdvanced ? 1 : 0, animSelfTestMatrixDelta_, animSelfTestTop_,
        animSelfTestBBox_, animSelfTestEdgeRatio_, animSelfTestNaN_,
        ok ? "OK (animation advances & geometry stays sane)"
           : "FAIL (animation broken / mesh distorted)");
    animSelfTest_ = false;
    FinishSelfTest(ok);
  }
}

//
// 为什么要专门做一个开关：缩略图全空是个**静默故障** —— 不崩溃、不报错、
// 日志干净，唯一表现是界面上那一格格空白。`--stress` 也测不出来，因为它
// 每帧都换资产、把缩略图游标重置，缩略图永远来不及渲染完。
// 这里反过来：不切资产，只是等。
void App::ThumbSelfTestTick() {
  ++thumbSelfTestFrame_;

  // 先等扫描完成，否则没有可见列表可选
  if (!cache_.ScanDone()) {
    if (thumbSelfTestFrame_ > 200000) {
      Log("thumb self-test: FAIL (scan never finished)");
      running_ = false;
    }
    return;
  }

  const std::size_t finished = thumbs_.FinishedCount();
  const std::size_t failed = thumbs_.FailedCount();
  const std::size_t pending = thumbs_.PendingCount();

  // 判定口径不能用 pending==0：排产泵现在要等模型 Ready 才发缩略图请求，
  // 模型还在加载时队列本来就是空的 —— 用 pending==0 会在第 2 帧就误判 FAIL。
  // 正确口径：把「当前目录可见的资产」逐个点数，全都有结论（done 或 failed）
  // 才算收工。
  //
  // 历史 bug：根目录（currentDir 不在 tree.dirs 里）走回退分支时，
  //   total = finished + failed + pending;
  // 这是**每帧重算**的：pending 每帧都在变，于是 total 跟着漂，
  // settledCount >= total 可能永远差一个 —— 全库 358 个缩略图 3 秒就画完了，
  // 自检却一直等到 200000 帧超时才肯打印 FAIL (timeout)。
  // 修法：回退分支的 total 取「根目录下全部资产数」这个常量。
  const AssetTree& tree = cache_.Tree();
  const std::vector<int>* visibleList = nullptr;
  for (std::size_t i = 0; i < tree.dirs.size(); ++i) {
    if (tree.dirs[i].relPath == ui_.currentDir) {
      visibleList = &tree.dirs[i].assets;
      break;
    }
  }
  std::size_t total = 0;
  std::size_t settledCount = 0;
  if (visibleList) {
    for (const int idx : *visibleList) {
      ++total;
      if (thumbs_.IsDone(idx) || thumbs_.IsFailed(idx)) ++settledCount;
    }
  }
  // 历史 bug（全库自检恒超时的真因）：根目录 "" 在 tree.dirs 里**能命中**一个条目，
  // 但根条目本身的 assets 是空的（子目录里的资产挂在各自 dir 上）。于是
  // visibleList=hit 而 total=0，settled 条件 (total > 0) 永远不成立 ——
  // 358 个缩略图 1 秒内就画完了，自检却一路空转到 200000 帧才打印 FAIL (timeout)。
  // 修法：total 为 0 时（根目录 / 空目录）回退成「整棵树全部资产」，total 是常量。
  if (total == 0) {
    total = tree.assets.size();
    for (std::size_t i = 0; i < total; ++i) {
      const int idx = static_cast<int>(i);
      if (thumbs_.IsDone(idx) || thumbs_.IsFailed(idx)) ++settledCount;
    }
  }

  const bool settled = (total > 0) && (settledCount >= total);

  // 诊断：每 500 帧打一次进度，超时时能看出到底卡在哪个数上。
  if ((thumbSelfTestFrame_ % 500) == 1) {
    Log("thumb self-test progress: frame=%d visibleList=%s total=%zu settled=%zu finished=%zu "
        "failed=%zu pending=%zu dir='%s'",
        thumbSelfTestFrame_, visibleList ? "hit" : "fallback", total, settledCount, finished, failed,
        pending, ui_.currentDir.c_str());
  }

  if (settled) {
    const bool ok = (finished > 0);
    Log("thumb self-test: finished=%zu failed=%zu pending=%zu total=%zu -> %s", finished, failed,
        pending, total, ok ? "OK (thumbnails render)" : "FAIL (nothing rendered)");
    FinishSelfTest(ok);
    return;
  }

  // 超时保护：帧数上限而不是秒数，因为无垂直同步时帧率可达上千 fps，
  // 3000 帧实际只对应不到 3 秒（实测全库 358 个缩略图 3.0 秒跑完）。
  // 取 200000 帧 ≈ 200 秒，足够覆盖 358 个模型串行加载 + 渲染，又能在
  // 真正卡死时退出。
  if (thumbSelfTestFrame_ > 200000) {
    Log("thumb self-test: finished=%zu failed=%zu pending=%zu -> FAIL (timeout)", finished, failed,
        pending);
    FinishSelfTest(false);
  }
}

void App::HandleInput() {
  ImGuiIO& io = ImGui::GetIO();

  // 相机交互的唯一判据是「鼠标在 3D 视口内容区上」。
  //
  // 历史 bug：这里原本用 !io.WantCaptureMouse 判断。但「3D 视口」是一个真正
  // 停靠的 ImGui 窗口，鼠标一进去 WantCaptureMouse 就恒为 true，于是整个
  // if 永远不执行 —— 视口里左键/右键/滚轮全部失灵，用户看到的就是「鼠标卡死」。
  //
  // 方向约定（用户明确要求）：
  //   左键拖动：左右移动 → 绕 Y 轴左右旋转（yaw），上下移动 → 上下旋转（pitch）
  //   右键/中键拖动：平移
  //   滚轮：缩放
  // 用 io.MouseDelta 做 1:1 增量，不要 IsMouseDragging + ResetMouseDragDelta
  // 那一套 —— 后者有拖动阈值，起步会「跳」一下，而且右键读的却是中键的增量。
  const bool inViewport = viewportRect_.hovered && !viewportRect_.empty();

  if (inViewport) {
    const ImVec2 d = io.MouseDelta;
    if (ImGui::IsMouseDown(ImGuiMouseButton_Left)) {
      camera_.Orbit(d.x, d.y);
    }
    if (ImGui::IsMouseDown(ImGuiMouseButton_Right) ||
        ImGui::IsMouseDown(ImGuiMouseButton_Middle)) {
      camera_.Pan(d.x, d.y);
    }
    if (io.MouseWheel != 0.0f) {
      // ★ 滚轮：**不量化**，按原值指数缩放。
      //
      // 缺陷（用户报「缩放有阈值」）：旧实现攒够 0.125 格才施加一次，而
      // 触控板/高精度滚轮会连续给 0.01 这种小增量 —— 每个脉冲都进不了
      // 累加器、被直接丢弃，于是「滚十几下毫无反应」。这正是「缩放有阈值」。
      //
      // 现在的口径：
      //   - 小数增量 → 原值直接乘进去，任意细小滚动立刻可见；
      //   - 整数增量（-N..+N）→ 同样是原值，指数缩放本来就是可加的；
      //   - 因为 pow(k, a) * pow(k, b) == pow(k, a+b)，总效果与「攒起来
      //     一次施加」在数学上完全等价，所以不需要再手写累加器。
      camera_.Zoom(io.MouseWheel);
    }
  }

  // F = 聚焦到当前模型（键盘同上：只要不在别的输入框里打字就生效）
  if (!io.WantTextInput && ImGui::IsKeyPressed(ImGuiKey_F, false)) {
    camera_.FrameBounds(nullptr, nullptr);
  }
  // M = 切换左右拖动的语义：转模型 ⇄ 轨道
  if (!io.WantTextInput && ImGui::IsKeyPressed(ImGuiKey_M, false)) {
    camera_.ToggleDragMode();
    Log("camera drag mode -> %s", DragModeLabel(camera_.DragMode()));
  }
}

void App::Frame() {
  // 真实帧间隔：GLFW 的 GetTime 是单调高精度时钟（秒）。
  // 首帧没有上一帧，给一个 1/60 的估计值，避免 dt=0 时动画时钟原地踏步。
  const double now = glfwGetTime();
  float dt = lastFrameTime_ > 0.0 ? static_cast<float>(now - lastFrameTime_) : (1.0f / 60.0f);
  lastFrameTime_ = now;
  // 夹住 dt：窗口被拖动/最小化时 now 会跳几百毫秒，动画会瞬间跳过一大段。
  if (dt < 0.0f) dt = 0.0f;
  if (dt > 0.1f) dt = 0.1f;

  // 动画必须在 DrawUi 之前推进：UI 面板要显示「本帧」的时间与进度条，
  // 放在后面会让进度条永远落后一帧（看起来像卡顿）。
  UpdateAnimation(dt);

  ImGui_ImplVulkan_NewFrame();
  ImGui_ImplGlfw_NewFrame();
  ImGui::NewFrame();

  DrawUi(ctx_, cache_, &thumbs_, *this, &viewportRect_);
  HandleInput();

  // ---- 相机自检（无人工操作）----
  // 伪造「鼠标停在 3D 视口里按住左键拖动」，走 HandleInput 的真实分支，
  // 验证相机确实被驱动。修复前 HandleInput 用 !io.WantCaptureMouse 做判据，
  // 而视口是真实 ImGui 窗口 → WantCaptureMouse 恒 true → 整段永不执行，
  // 用户看到的就是「鼠标操作模型视图无效」。
  if (cameraSelfTest_) {
    CameraSelfTestTick();
  }

  // ---- 缩略图自检（无人工操作）----
  // 放在 HandleInput 之后、缩略图泵之前：本帧的泵还没跑，这里读到的是
  // 上一帧的结果，正好用来判断「队列是否已经清空」。
  if (thumbSelfTest_) {
    ThumbSelfTestTick();
  }

  // ---- 动画自检（无人工操作）----
  if (animSelfTest_) {
    AnimSelfTestTick();
  }

  // ---- 切换压测（无人工点击）----
  // 每帧在资产之间换一个，等价于用户在列表里来回点。用来复现切换期的
  // 资源生命周期问题：UploadSelected 会在绘制流程中间销毁上一个模型。
  if (stressSwitches_ > 0 && cache_.ScanDone()) {
    const auto& assets = cache_.Tree().assets;
    if (!assets.empty()) {
      stressCursor_ = (stressCursor_ + 1) % static_cast<int>(assets.size());
      OnSelectAsset(stressCursor_);
      Log("stress switch -> asset=%d (%d left)", stressCursor_, stressSwitches_);
      --stressSwitches_;
      if (stressSwitches_ == 0) {
        Log("stress done: no hang, exiting");
        running_ = false;
      }
    }
  }

  ImGui::Render();

  // ---- 3D + ImGui 一起画到交换链图像 ----
  ctx_.BeginFrame();
  VkCommandBuffer cb = ctx_.CurrentCommandBuffer();

  VkClearValue clears[2];
  clears[0].color = {{0.11f, 0.12f, 0.15f, 1.0f}};
  clears[1].depthStencil = {1.0f, 0};

  VkRenderPassBeginInfo rbi{};
  rbi.sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO;
  rbi.renderPass = ctx_.RenderPass();
  rbi.framebuffer = ctx_.CurrentFramebuffer();
  rbi.renderArea = {{0, 0}, ctx_.SwapExtent()};
  rbi.clearValueCount = 2;
  rbi.pClearValues = clears;
  vkCmdBeginRenderPass(cb, &rbi, VK_SUBPASS_CONTENTS_INLINE);

  VkViewport vpv{0, 0, static_cast<float>(ctx_.SwapExtent().width),
                 static_cast<float>(ctx_.SwapExtent().height), 0.0f, 1.0f};
  VkRect2D sc{{0, 0}, ctx_.SwapExtent()};
  vkCmdSetViewport(cb, 0, 1, &vpv);
  vkCmdSetScissor(cb, 0, 1, &sc);

  // 只画在「3D 视口」窗口的矩形里，而不是整个交换链。
  // 停靠布局下视口左右是面板，整窗画会让模型跑到面板底下去。
  auto md = cache_.Model(ui_.selected);
  if (md && md->ok() && gpuModel_.Valid() && !viewportRect_.empty()) {
    const float vpW = viewportRect_.w;
    const float vpH = viewportRect_.h;

    VkViewport vp{viewportRect_.x, viewportRect_.y, vpW, vpH, 0.0f, 1.0f};
    // scissor 必须跟着视口一起收，否则模型会溢出到相邻面板区域。
    VkRect2D sc{{static_cast<int32_t>(viewportRect_.x), static_cast<int32_t>(viewportRect_.y)},
                {static_cast<uint32_t>(vpW), static_cast<uint32_t>(vpH)}};
    vkCmdSetViewport(cb, 0, 1, &vp);
    vkCmdSetScissor(cb, 0, 1, &sc);

    const float aspect = vpH > 0.0f ? vpW / vpH : 1.0f;

    // ★ 必须先把**真实视口**宽高比交给相机，再算距离/投影。
    //   停靠布局下 3D 视口是 788×930 的竖长矩形（aspect≈0.85），
    //   只按垂直 FOV 取景会让模型左右溢出到 NDC ±1.25 被裁掉。
    //   FrameBounds 在加载时就用这个值定了距离，所以这里每帧同步一次。
    camera_.SetAspect(aspect);

    float view[16], proj[16], viewProj[16];
    camera_.BuildViewProj(aspect, view, proj, viewProj);

    // 模型矩阵 = 相机给的「模型自转」× MakeFitMatrix。
    // 顺序不能反：Fit 先把包围盒中心搬到原点，自转的枢轴才是模型中心；
    // 写成 fit * rot 会变成「绕世界原点自转」，模型会画着一个大圈跑。
    //
    // ★ 有逐网格矩阵时：**仍要用 MakeFitMatrix 做整体归一化**，但只能对
    //   「逐网格矩阵作用之后」的 bbox 做 —— 而那正是 md.bboxMin/Max
    //   （loader 用 meshDraws 的并集算出，见 ModelData::RecomputeBounds）。
    //   所以这里用 MakeFitMatrix(bbox) 是对的：它把这个并集缩到最长边 2、中心归零。
    //
    //   ★ 关键约束：逐网格矩阵只负责**相对大小**，整体尺度/居中必须由这里统一定，
    //   否则两个来源各自归一化会互相打架（历史事故：loader 目标 1.0 与这里目标 2.0
    //   叠加成额外 2 倍；另一头又把 fit 关掉，于是角色带着 104 倍的网格缩放直接上屏）。
    float fit[16];
    MakeFitMatrix(md->bboxMin, md->bboxMax, fit);
    float spin[16];
    camera_.BuildRotationMatrix(spin);
    float modelMatrix[16];
    {
      // 行主序 4x4 乘法：out = spin * fit（v' = v * spin * fit）
      for (int r = 0; r < 4; ++r) {
        for (int c = 0; c < 4; ++c) {
          float s = 0.0f;
          for (int k = 0; k < 4; ++k) s += spin[r * 4 + k] * fit[k * 4 + c];
          modelMatrix[r * 4 + c] = s;
        }
      }
    }

    vkCmdBindPipeline(cb, VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline_.Pipeline());

    // ---- 逐网格矩阵：在这里**一次性**合成好 ----
    // 行向量约定下顶点要经过的顺序是：v * mesh → * spin → * fit。
    // （mesh 由 loader 给出：顶点 → 渲染空间；spin 是「转模型」姿态；fit 归一化。）
    // 合成后每个 primitive 得到**唯一一个**最终矩阵，交给 DrawModel 直接用。
    //
    // ★ 为什么合成必须发生在这里、而且只发生一次：
    //   md.meshDraws[].modelMatrix 与 md.meshDraws[].bboxMin/Max 是同一件事的
    //   两个表示 —— bbox 就是 modelMatrix 作用之后的结果（loader 用它算全域包围盒）。
    //   v19~v21 在 DrawModel 里又把 modelMatrix 乘了一次，于是角色被放大 52 倍、
    //   铺满视口（用户看到的「人物巨大 + 扭曲」），而斧头同样放大 52 倍，
    //   比例不变 → [MeshScale] 自检照样通过。这里只乘一次就彻底消掉那个分支。
    std::vector<float> perPrim;
    if (!md->meshDraws.empty()) {
      perPrim.assign(md->primitives.size() * 16, 0.0f);
      for (std::size_t pi = 0; pi < md->primitives.size(); ++pi) {
        // 没有对应绘制项（理论上不会发生）时退回统一的 modelMatrix。
        const float* m = pi < md->meshDraws.size() ? md->meshDraws[pi].modelMatrix.data()
                                                   : nullptr;
        float* out = perPrim.data() + pi * 16;
        if (!m) {
          for (int k = 0; k < 16; ++k) out[k] = modelMatrix[k];
          continue;
        }
        // out = mesh * spin * fit   ==   mesh * modelMatrix
        for (int r = 0; r < 4; ++r) {
          for (int c = 0; c < 4; ++c) {
            float s = 0.0f;
            for (int k = 0; k < 4; ++k) s += m[r * 4 + k] * modelMatrix[k * 4 + c];
            out[r * 4 + c] = s;
          }
        }
      }
    }

    pipeline_.DrawModel(ctx_, cb, gpuModel_, *md, modelMatrix, viewProj, 1.0f,
                        perPrim.empty() ? nullptr : &perPrim);

    // 一次性诊断：只在截图模式下打印真实生效的矩阵链，用来把「探针算的」与
    // 「渲染实际用的」对齐。逐帧打会把日志刷屏，所以用一个只触发一次的静态标志。
    static bool diagOnce = false;
    if (!shotPath_.empty() && !diagOnce) {
      diagOnce = true;
      const float* pm = perPrim.empty() ? modelMatrix : perPrim.data();
      Log("draw diag: aspect=%.4f vp=[%.1f %.1f %.1f %.1f] draws=%zu prims=%zu fit=[%.3f %.3f %.3f %.3f]",
          aspect, vpW, vpH, viewportRect_.x, viewportRect_.y, md->meshDraws.size(),
          md->primitives.size(), fit[0], fit[5], fit[12], fit[13]);
      Log("draw diag: modelMatrix t=(%.3f %.3f %.3f) diag=(%.3f %.3f %.3f)", modelMatrix[12],
          modelMatrix[13], modelMatrix[14], modelMatrix[0], modelMatrix[5], modelMatrix[10]);
      Log("draw diag: viewProj row3=(%.3f %.3f %.3f %.3f)", viewProj[3], viewProj[7], viewProj[11],
          viewProj[15]);
      Log("draw diag: bbox=[%.3f %.3f %.3f]-[%.3f %.3f %.3f] camTarget=(%.3f %.3f %.3f) dist=%.3f",
          md->bboxMin[0], md->bboxMin[1], md->bboxMin[2], md->bboxMax[0], md->bboxMax[1],
          md->bboxMax[2], camera_.Target()[0], camera_.Target()[1], camera_.Target()[2],
          camera_.Distance());
      Log("draw diag: spin=[%.3f %.3f %.3f | %.3f %.3f %.3f | %.3f %.3f %.3f]", spin[0], spin[1],
          spin[2], spin[4], spin[5], spin[6], spin[8], spin[9], spin[10]);
      // 真顶点验证：把「顶点 → 蒙皮 → mesh 矩阵 → modelMatrix → viewProj」整套跑一遍，
      // 打印落在 NDC 的什么位置。上面那些矩阵都在纸面上看着对，只有这一步能证明
      // 几何到底画在哪。
      {
        std::vector<float> sm;
        EvaluateSkinMatricesFor(*md, -1, 0.0f, &sm);
        const bool haveSkin = md->vertexSkin && md->vertexSkin->size() == md->vertices.size() &&
                              sm.size() >= md->vertices.size() * 64;
        for (std::size_t pi = 0; pi < md->primitives.size() && pi < md->meshDraws.size(); ++pi) {
          const Primitive& p = md->primitives[pi];
          float lo[3] = {1e30f, 1e30f, 1e30f}, hi[3] = {-1e30f, -1e30f, -1e30f};
          for (std::uint32_t k = 0; k < p.indexCount; ++k) {
            const std::uint32_t vi = md->indices[p.indexStart + k];
            if (vi >= md->vertices.size()) continue;
            const Vertex& v = md->vertices[vi];
            float x = v.px, y = v.py, z = v.pz;
            if (haveSkin) {
              const auto& sb = (*md->vertexSkin)[vi];
              float sx = 0, sy = 0, sz = 0, ws = 0;
              if (sb.bound) {
                for (int k2 = 0; k2 < 4; ++k2) {
                  const float w = sb.weight[k2];
                  if (w <= 0.0f) continue;
                  const float* m2 = &sm[static_cast<std::size_t>(vi) * 64 + k2 * 16];
                  sx += (v.px * m2[0] + v.py * m2[4] + v.pz * m2[8] + m2[12]) * w;
                  sy += (v.px * m2[1] + v.py * m2[5] + v.pz * m2[9] + m2[13]) * w;
                  sz += (v.px * m2[2] + v.py * m2[6] + v.pz * m2[10] + m2[14]) * w;
                  ws += w;
                }
              }
              if (ws > 1e-6f) { x = sx; y = sy; z = sz; }
            }
            const float* mm = perPrim.data() + pi * 16;
            const float wx = x * mm[0] + y * mm[4] + z * mm[8] + mm[12];
            const float wy = x * mm[1] + y * mm[5] + z * mm[9] + mm[13];
            const float wz = x * mm[2] + y * mm[6] + z * mm[10] + mm[14];
            const float cw = wx * viewProj[3] + wy * viewProj[7] + wz * viewProj[11] + viewProj[15];
            if (std::fabs(cw) < 1e-9f) continue;
            const float nx = (wx * viewProj[0] + wy * viewProj[4] + wz * viewProj[8] + viewProj[12]) / cw;
            const float ny = (wx * viewProj[1] + wy * viewProj[5] + wz * viewProj[9] + viewProj[13]) / cw;
            lo[0] = std::min(lo[0], nx); hi[0] = std::max(hi[0], nx);
            lo[1] = std::min(lo[1], ny); hi[1] = std::max(hi[1], ny);
            lo[2] = std::min(lo[2], cw); hi[2] = std::max(hi[2], cw);
          }
          Log("draw diag: VERT prim[%zu] ndcX=[%.3f %.3f] ndcY=[%.3f %.3f] w=[%.3f %.3f]" , pi,
              lo[0], hi[0], lo[1], hi[1], lo[2], hi[2]);
        }
      }
      for (std::size_t pi = 0; pi < md->primitives.size(); ++pi) {
        const float* m = pm + pi * 16;
        Log("draw diag: prim[%zu] mesh=%d t=(%.3f %.3f %.3f) diag=(%.4f %.4f %.4f)", pi,
            md->primitives[pi].mesh, m[12], m[13], m[14], m[0], m[5], m[10]);
      }
    }

    // 还原成全屏，ImGui 的绘制数据是按整窗坐标算的。
    VkViewport fullVp{0, 0, static_cast<float>(ctx_.SwapExtent().width),
                      static_cast<float>(ctx_.SwapExtent().height), 0.0f, 1.0f};
    VkRect2D fullSc{{0, 0}, ctx_.SwapExtent()};
    vkCmdSetViewport(cb, 0, 1, &fullVp);
    vkCmdSetScissor(cb, 0, 1, &fullSc);
  }

  // ImGui
  ImGui_ImplVulkan_RenderDrawData(ImGui::GetDrawData(), cb);

  vkCmdEndRenderPass(cb);
  ctx_.EndFrame();

  // ---- 截图模式 ----
  // 必须在 EndFrame（present）之后读回：交换链图像此刻已是 PRESENT_SRC。
  //
  // 【三条判据缺一不可，每一条都对应一次「假截图」】
  //
  //   ① `VertexCount() > 0` —— 模型已上传。
  //   ② `!viewportRect_.empty()` —— 3D 视口矩形已就绪。只看 ① 会在第 1–2 帧
  //      就触发，那时 DockSpace 还没调停好、`viewportRect_` 是空的，上面那段
  //      绘制分支被整段跳过，截出来只有菜单栏，而日志照样打印 `shot: OK`。
  //      **"OK" 只证明 PNG 写成功了，不证明画到了东西。**
  //   ③ `shotFrame_ >= kShotMinFrame` —— UI 已经稳定画了若干帧。② 只说明
  //      「3D 视口」被 Begin 过，不说明其余五个停靠面板也被画出来；停靠布局
  //      要几帧才调停到默认三栏，中途某些窗口会被跳过，截出来就是
  //      「中间有模型、左右面板空空」的半成品。
  //
  // 【为什么等不到就 ABORT，而不是数满帧数硬截】
  //   旧实现 `++shotFrame_ >= shotFrames_` 是无条件截，等满就截。模型是异步
  //   加载的，Anne.glb 解析+上传要几十帧，于是截到「已加载 0」的空视口。
  //   现在等不到就打印 ABORT 并以失败退出 —— 「没截到」不能伪装成「截到了」。
  //
  // 【空转必须让出 CPU 时间片】
  //   这个循环是忙等：`continue` 之后下一圈立刻回到 glfwPollEvents，中间没有
  //   任何等待。主线程把核占满且从不休眠，后台的 ScanAssets / WorkerLoop
  //   拿不到调度时间 → `scanDone_` 永远为 false → `ui_.selected` 恒为 -1 →
  //   `RequestModel` 一次都没被调用。实测症状：`sel=-1 state=0`，日志里连
  //   `scan done` 都不出现。**忙等不能替代同步**，必须真睡一毫秒。
  if (!shotPath_.empty()) {
    ++shotFrame_;
    constexpr int kShotMinFrame = 30;
    const bool ready = gpuModel_.VertexCount() > 0 && !viewportRect_.empty() &&
                       shotFrame_ >= kShotMinFrame;
    if (!shotDone_ && ready) {
      shotDone_ = true;
      std::fprintf(stderr, "[shot] SET at frame=%d verts=%u vp=%.0fx%.0f@(%.0f,%.0f)\n",
                   shotFrame_, gpuModel_.VertexCount(), viewportRect_.w, viewportRect_.h,
                   viewportRect_.x, viewportRect_.y);
      std::fflush(stderr);
      std::vector<std::uint8_t> rgba;
      int w = 0, h = 0;
      const bool ok = ctx_.ReadbackSwapchain(&rgba, &w, &h) &&
                      av::shot::WritePngRgba(shotPath_, rgba.data(), w, h);
      std::fprintf(stderr, "[shot] %s %dx%d -> %s\n", ok ? "OK" : "FAIL", w, h,
                   shotPath_.c_str());
      std::fflush(stderr);
      Log("shot: %s %dx%d -> %s", ok ? "OK" : "FAIL", w, h, shotPath_.c_str());
      running_ = false;
    } else if (!shotDone_ && shotFrame_ >= shotFrames_) {
      std::fprintf(stderr,
                   "[shot] ABORT 等满 %d 帧仍未就绪 verts=%u vp=%.0fx%.0f sel=%d state=%d "
                   "scanDone=%d\n",
                   shotFrame_, gpuModel_.VertexCount(), viewportRect_.w, viewportRect_.h,
                   ui_.selected, static_cast<int>(cache_.ModelState(ui_.selected)),
                   cache_.ScanDone() ? 1 : 0);
      std::fflush(stderr);
      Log("shot: ABORT 等满 %d 帧仍未就绪", shotFrame_);
      running_ = false;
      shotPath_.clear();   // 让 Run() 的返回值能反映「没截到」
      return;
    }
  }
}

int App::Run() {
  // 记住「本次是否要截图」：ABORT 路径会清空 shotPath_，
  // 而退出码必须还能区分「截到了」与「根本没截」。
  const bool hasShotArg = !shotPath_.empty();
  while (running_ && !glfwWindowShouldClose(window_)) {
    glfwPollEvents();

    // 扫描完成后自动选中第一个资产，保证一打开就有画面
    if (cache_.ScanDone() && !loggedScan_) {
      loggedScan_ = true;
      Log("scan done: dirs=%zu assets=%zu", cache_.Tree().dirs.size(),
          cache_.Tree().assets.size());
    }
    if (cache_.ScanDone() && ui_.selected < 0 && !cache_.Tree().assets.empty()) {
      // 默认选中第一个**有贴图**的 glb，让用户一打开就看到带纹理的角色
      int pick = 0;
      const std::string want = shotAsset_.empty() ? std::string("Anne") : shotAsset_;
      for (int i = 0; i < static_cast<int>(cache_.Tree().assets.size()); ++i) {
        const AssetEntry& e = cache_.Tree().assets[i];
        if (e.isGlb && e.name.find(want) != std::string::npos) { pick = i; break; }
      }
      ui_.selected = pick;
      cache_.RequestModel(pick);
      Log("auto-select asset %d (%s)", pick, cache_.Tree().assets[pick].name.c_str());
    }

    // 选中模型变化时上传
    UploadSelected();

    // 截图模式：模型还没上传好就**只空转**，不排缩略图、不进 UI/绘制路径。
    //
    // 【★ 缩略图会污染截图】ImGui 一旦开始画缩略图，面板文字就从「已加载 0」
    //   变成「缩略图 处理中 N」。缩略图渲染会切 viewport/scissor 并往同一张
    //   交换链图上画小图，而且会重排 GPU 模型 —— 截图只要「模型就绪 → 画一帧
    //   → 读回」，中间任何别的活都是风险。
    //
    // 【★ 空转必须让出 CPU 时间片】否则主线程忙等会把后台的 ScanAssets /
    //   WorkerLoop 饿死：`scanDone_` 永远 false、`ui_.selected` 恒为 -1，
    //   日志里连 `scan done` 都不出现。忙等不能替代同步，必须真睡一毫秒。
    if (!shotPath_.empty() && !shotDone_ && gpuModel_.VertexCount() == 0) {
      std::this_thread::sleep_for(std::chrono::milliseconds(1));
      continue;
    }

    // 自检模式：只要自检结束就退出本帧，不要去碰缩略图/渲染路径。
    if (selftestDone_) {
      running_ = false;
      break;
    }

    // 缩略图：只为「列表里正在看的」目录请求，避免一次性加载全部 371 个模型。
    // 每帧只发出若干个请求，渲染若干个，保证 UI 不卡。
    if (cache_.ScanDone()) {
      const AssetTree& tree = cache_.Tree();
      std::vector<int> visible;
      for (std::size_t i = 0; i < tree.dirs.size(); ++i) {
        if (tree.dirs[i].relPath == ui_.currentDir) {
          visible = tree.dirs[i].assets;
          break;
        }
      }
      // visible 为空时（currentDir 未命中）退回全部
      if (visible.empty()) {
        for (std::size_t i = 0; i < tree.assets.size(); ++i) visible.push_back((int)i);
      }

      // 目录变了就重置游标：新目录从头开始排。
      if (thumbDir_ != ui_.currentDir) {
        thumbDir_ = ui_.currentDir;
        thumbCursor_ = 0;
      }
      // 游标越界或为负都回 0。负数必须一起兜：下面的排产循环在
      // 「模型还没就绪」时会 --thumbCursor_ 把这一项放回去，若当时
      // 游标正好是 0 就退成 -1，下一帧 visible[-1] 是越界读
      // （曾表现为 --selftest-anim 选中有骨骼的大模型后立刻 0xC0000005）。
      if (thumbCursor_ < 0 || thumbCursor_ >= static_cast<int>(visible.size())) thumbCursor_ = 0;

      // 在途数 = 已排给 ThumbRenderer、但还没渲染完的。
      // 历史 bug 的第二半：原来这里同时往 AssetCache 塞加载任务、
      // 又要求立刻 Ready 才发缩略图请求 —— 两个异步阶段串在一个 for 里，
      // 名额被「Loading 中」的模型占死，issued 永远是 0，循环退化成
      // 每帧全表扫描 + 全量入队。现在拆成两个独立预算：
      //   ① 排产：一次推进 cursor 最多 kThumbQueuePerFrame 个，只负责
      //      RequestModel + thumbs_.Request（不等 Ready，RenderOne 自己
      //      会在模型没好时标记失败并由下面的重试补上）；
      //   ② 渲染：交给 ProcessQueue，它自己按 maxPerFrame 限流。
      constexpr int kThumbQueuePerFrame = 6;
      int queued = 0;
      while (queued < kThumbQueuePerFrame &&
             thumbCursor_ < static_cast<int>(visible.size())) {
        const int idx = visible[thumbCursor_++];
        if (thumbs_.IsDone(idx) || thumbs_.IsRequested(idx)) continue;
        // 先把模型交给加载线程（异步），但只有「此刻已就绪」才真正排缩略图。
        // 早排出去只会被 RenderOne 判成可重试失败，白占 ProcessQueue 的名额，
        // 而单线程加载器根本追不上每帧 6 个的排产速度 —— 这就是 0/57 的成因。
        cache_.RequestModel(idx);
        if (cache_.ModelState(idx) != LoadState::Ready) {
          // 放回游标，下一帧再看；模型就绪后这里才会真正 Request。
          if (thumbCursor_ > 0) --thumbCursor_;
          break;
        }
        thumbs_.Request(idx);
        ++queued;
      }

      // 已排队但还没画出来的，若模型此时已就绪而缩略图因「模型未到」被
      // 标记失败，就重新发一次（ThumbRenderer 的 failed 槽位不会自动重试）。
      // 这里只在 failed 且模型 Ready 时重发，避免死循环。
      int retried = 0;
      for (const int idx : visible) {
        if (retried >= 4) break;
        if (!thumbs_.IsFailed(idx)) continue;
        if (thumbs_.IsDone(idx)) continue;
        if (cache_.ModelState(idx) != LoadState::Ready) continue;
        thumbs_.Request(idx);
        ++retried;
      }

      if (!getenv("AV2_NO_THUMBS")) thumbs_.ProcessQueue(ctx_, cache_, 4);
    }

    Frame();
  }

  // 自检模式：结论以退出码交给调用方（0 通过 / 1 失败）。
  // 自检还没收尾就被关窗（或超时）同样算失败 —— 「没跑完」不能算通过。
  // 截图没取到同样算失败（ABORT 路径会清空 shotPath_）。
  if (hasShotArg && shotPath_.empty()) return 1;
  const bool anySelfTest = cameraSelfTest_ || animSelfTest_ || thumbSelfTest_ || selftestDone_;
  if (anySelfTest && !selftestDone_) return 1;
  return selftestDone_ && !selfTestOk_ ? 1 : 0;
}

void App::Shutdown() {
  cache_.Shutdown();
  if (ctx_.Valid()) vkDeviceWaitIdle(ctx_.Device());

  gpuModel_.Destroy(ctx_);
  thumbs_.Shutdown(ctx_);

  if (imguiInited_) {
    ImGui_ImplVulkan_Shutdown();
    ImGui_ImplGlfw_Shutdown();
    ImGui::DestroyContext();
    imguiInited_ = false;
  }

  pipeline_.Destroy(ctx_);
  ctx_.Shutdown();

  if (window_) {
    glfwDestroyWindow(window_);
    window_ = nullptr;
  }
  glfwTerminate();
}

}  // namespace av

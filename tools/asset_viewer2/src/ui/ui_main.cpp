#include "ui/ui_main.h"

#include <algorithm>
#include <cstdio>
#include <cstring>

#include "core/anim.h"
#include "gpu/camera.h"
#include "gpu/thumb_renderer.h"

// DockBuilder* 系列（程序化划分停靠布局）目前只放在内部头里，官方没有公开。
#include "imgui_internal.h"

namespace av {
namespace {

// ---------------------------------------------------------------------------
// 停靠布局
// ---------------------------------------------------------------------------
//
// 整窗只有一个 DockSpace 主机窗口。四个面板（文件夹 / 资产 / 检查器 / 统计）
// 全部停靠进去，用户可以任意拖拽、合并成 tab、拖出来变浮动窗口。
//
// 布局只在「第一次运行」或用户主动点「重置布局」时才程序化划分一次；
// 之后完全交给 ImGui 自己读写 av2_layout.ini，用户手动调过的布局不会被覆盖。

constexpr const char* kDockSpaceName = "##av2_dockspace";

// 面板名的唯一来源。停靠是靠窗口名匹配的，所以这些字符串必须和下面
// Begin(...) 里用的一字不差，改动时只改这里。
constexpr const char* kPanelTree = "文件夹";
constexpr const char* kPanelList = "资产";
constexpr const char* kPanelInspector = "检查器";
constexpr const char* kPanelStats = "统计";
constexpr const char* kPanelAnimator = "动画播放器";

// 3D 视口。它不是「空出来的中央区」，而是一个真正停靠在中央的 ImGui 窗口：
// 窗口本身不可见（NoBackground），只用来占位并给出精确矩形，模型就画进这个矩形里。
// 这样做而不是靠 PassthruCentralNode 透出后台，是因为后者要求中央节点上没有窗口，
// 一旦用户往中央拖进任何面板，3D 画面就会被盖掉；而现在中央永远属于视口窗口。
constexpr const char* kPanelViewport = "3D 视口";

// 三栏布局：左 = 导航（文件夹树 / 资产列表），中 = 3D 视口，右 = 信息（检查器 / 统计）。
void BuildDefaultLayout(ImGuiID dockId) {
  // 注意：DockBuilderRemoveNode 之后必须 AddNode，否则后续所有拆分都无效。
  ImGui::DockBuilderRemoveNode(dockId);
  ImGui::DockBuilderAddNode(dockId, ImGuiDockNodeFlags_DockSpace);
  ImGui::DockBuilderSetNodeSize(dockId, ImGui::GetMainViewport()->WorkSize);

  const float leftRatio = 0.28f;    // 左侧导航区宽度占比
  const float rightRatio = 0.30f;   // 右侧信息区宽度占比（检查器里有较长的中文文件名与路径）
  const float leftSplitY = 0.30f;   // 左侧「树 / 列表」上下比例：列表是主角，给更多高度
  const float rightSplitY = 0.62f;  // 右侧「检查器 / 统计」上下比例

  // 1) 先切出左栏，剩下的整体叫 rest
  ImGuiID left = 0;
  ImGuiID rest = dockId;
  ImGui::DockBuilderSplitNode(dockId, ImGuiDir_Left, leftRatio, &left, &rest);

  // 2) 再从 rest 里切出右栏，中间剩下的就是视口
  ImGuiID right = 0;
  ImGuiID center = rest;
  ImGui::DockBuilderSplitNode(rest, ImGuiDir_Right, rightRatio, &right, &center);

  ImGuiID leftTop = 0;
  ImGuiID leftBottom = 0;
  ImGui::DockBuilderSplitNode(left, ImGuiDir_Up, leftSplitY, &leftTop, &leftBottom);

  ImGuiID rightTop = 0;
  ImGuiID rightBottom = 0;
  ImGui::DockBuilderSplitNode(right, ImGuiDir_Up, rightSplitY, &rightTop, &rightBottom);

  ImGui::DockBuilderDockWindow(kPanelViewport, center);
  ImGui::DockBuilderDockWindow(kPanelTree, leftTop);
  ImGui::DockBuilderDockWindow(kPanelList, leftBottom);
  ImGui::DockBuilderDockWindow(kPanelInspector, rightTop);
  // 右下角：动画面板与统计合成一组 tab。动画面板排第一（默认显示）——
  //「没有动画播放器」是本轮要修的缺陷之一，默认看不见等于没修。
  ImGui::DockBuilderDockWindow(kPanelAnimator, rightBottom);
  ImGui::DockBuilderDockWindow(kPanelStats, rightBottom);

  // 视口是主区域，不让它被拖成 tab；分隔条也统一加一点透明，视觉上更连贯。
  ImGuiDockNode* centerNode = ImGui::DockBuilderGetNode(center);
  if (centerNode != nullptr) {
    centerNode->LocalFlags |= ImGuiDockNodeFlags_NoTabBar;
  }

  ImGui::DockBuilderFinish(dockId);
}

}  // namespace

namespace {

// 置位后，下一帧 DrawUi 会强制重建默认停靠布局。
// 对外入口是头文件里的 RequestDockLayoutReset()，这里只留状态。
bool g_resetLayoutNextFrame = false;

}  // namespace

// 主菜单栏里「重置布局」用：下一帧重新走一次 BuildDefaultLayout。
void RequestDockLayoutReset() { g_resetLayoutNextFrame = true; }

namespace {

// 递归绘制目录树。点中目录时把 relPath 写到 clickedDir 并返回 true。
bool DrawDirNode(const AssetTree& tree, int dirIndex, UiState& state, std::string* clickedDir) {
  const DirNode& node = tree.dirs[dirIndex];
  const std::string label =
      (node.name.empty() ? std::string("<root>") : node.name) + "  (" +
      std::to_string(node.totalAssets) + ")";

  ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags_OpenOnArrow |
                             ImGuiTreeNodeFlags_SpanAvailWidth |
                             ImGuiTreeNodeFlags_DefaultOpen;
  if (node.children.empty() && node.assets.empty()) flags |= ImGuiTreeNodeFlags_Leaf;
  const bool isSel = (state.currentDir == node.relPath);
  if (isSel) flags |= ImGuiTreeNodeFlags_Selected;

  ImGui::PushID(dirIndex);
  const bool open = ImGui::TreeNodeEx("##node", flags, "%s", label.c_str());
  bool hit = false;
  if (ImGui::IsItemClicked() && !ImGui::IsItemToggledOpen()) {
    *clickedDir = node.relPath;
    hit = true;
  }
  if (open) {
    for (int child : node.children) {
      if (DrawDirNode(tree, child, state, clickedDir)) hit = true;
    }
    ImGui::TreePop();
  }
  ImGui::PopID();
  return hit;
}

// 递归找当前目录节点
int FindDir(const AssetTree& tree, const std::string& relPath) {
  for (int i = 0; i < static_cast<int>(tree.dirs.size()); ++i) {
    if (tree.dirs[i].relPath == relPath) return i;
  }
  return 0;
}

std::string FormatSize(std::uint64_t bytes) {
  char buf[64];
  if (bytes >= 1024ull * 1024) {
    std::snprintf(buf, sizeof(buf), "%.1f MB", bytes / 1024.0 / 1024.0);
  } else if (bytes >= 1024) {
    std::snprintf(buf, sizeof(buf), "%.1f KB", bytes / 1024.0);
  } else {
    std::snprintf(buf, sizeof(buf), "%llu B", static_cast<unsigned long long>(bytes));
  }
  return buf;
}

bool ContainsFold(const std::string& hay, const std::string& needle) {
  if (needle.empty()) return true;
  auto lower = [](char c) { return (c >= 'A' && c <= 'Z') ? char(c - 'A' + 'a') : c; };
  if (needle.size() > hay.size()) return false;
  for (std::size_t i = 0; i + needle.size() <= hay.size(); ++i) {
    bool ok = true;
    for (std::size_t j = 0; j < needle.size(); ++j) {
      if (lower(hay[i + j]) != lower(needle[j])) { ok = false; break; }
    }
    if (ok) return true;
  }
  return false;
}

}  // namespace

ImTextureID MakeTexId(VkDescriptorSet set) {
  return static_cast<ImTextureID>(reinterpret_cast<std::uintptr_t>(set));
}

void DrawUi(VkContext& ctx, AssetCache& cache, ThumbRenderer* thumbs, UiHost& host,
            ViewportRect* outViewport) {
  UiState& st = host.State();
  const AssetTree& tree = cache.Tree();

  // 每帧先清空：视口窗口万一这一帧没被停靠系统画出来（例如被拖成浮动再收起），
  // 渲染层看到 empty() 就整帧跳过，不会拿上一帧的过期矩形去画。
  if (outViewport) *outViewport = ViewportRect{};

  // ---- 主菜单栏 ----
  if (ImGui::BeginMainMenuBar()) {
    if (ImGui::BeginMenu("视图")) {
      ImGui::MenuItem("文件夹树", nullptr, &st.showTree);
      ImGui::MenuItem("资产列表", nullptr, &st.showList);
      ImGui::MenuItem("检查器", nullptr, &st.showInspector);
      ImGui::MenuItem("动画播放器", nullptr, &st.showAnimator);
      ImGui::MenuItem("统计", nullptr, &st.showStats);
      ImGui::Separator();
      if (ImGui::MenuItem("重置布局")) {
        st.showTree = st.showList = st.showInspector = st.showStats = true;
        st.showAnimator = true;
        // 真正重建停靠树：只把窗口重新显示出来不够，用户拖乱的 dock 节点也得复位。
        RequestDockLayoutReset();
      }
      ImGui::EndMenu();
    }
    if (ImGui::BeginMenu("相机")) {
      // 两种拖拽模式互斥。默认「转模型」= 模型绕自身竖直轴转身，
      // 这是用户对一个素材查看器主界面的期望（左右拖动，模型原地转头）。
      OrbitCamera& cam = host.Camera();
      if (ImGui::MenuItem("转模型（左右拖动 = 模型原地转身）", "M",
                          cam.DragMode() == CameraDragMode::SpinModel)) {
        cam.SetDragMode(CameraDragMode::SpinModel);
      }
      if (ImGui::MenuItem("轨道（左右拖动 = 相机绕模型公转）", nullptr,
                          cam.DragMode() == CameraDragMode::Orbit)) {
        cam.SetDragMode(CameraDragMode::Orbit);
      }
      ImGui::Separator();
      ImGui::TextDisabled("右键/中键拖动 = 平移，滚轮 = 缩放");
      ImGui::EndMenu();
    }
    if (ImGui::BeginMenu("模型")) {
      if (ImGui::MenuItem("聚焦选中模型", "F", false, st.selected >= 0)) {
        st.requestFrameSelected = true;
      }
      if (ImGui::MenuItem("重新加载", nullptr, false, st.selected >= 0)) {
        st.requestReload = true;
      }
      ImGui::EndMenu();
    }
    // 右侧状态
    {
      char status[256];
      std::snprintf(status, sizeof(status), "资产 %zu | 已加载 %zu | 缩略图 %zu/%zu%s",
                    tree.assets.size(), cache.LoadedCount(), thumbs ? thumbs->FinishedCount() : 0,
                    thumbs ? thumbs->FinishedCount() + thumbs->PendingCount() : 0,
                    thumbs && thumbs->FailedCount() ? " (失败若干)" : "");
      const float w = ImGui::CalcTextSize(status).x;
      ImGui::SameLine(ImGui::GetWindowWidth() - w - 20.0f);
      ImGui::TextDisabled("%s", status);
    }
    ImGui::EndMainMenuBar();
  }

  // ---- 停靠主机 ----
  //
  // 整个视口铺满 DockSpace，菜单栏之外的区域全归它管。四个面板停靠进去之后，
  // ImGui 会自己处理拖拽、分隔条、tab 合并，我们不再手动 SetNextWindowPos/Size
  // （那样会和停靠系统打架，表现为面板位置每帧被互相抢占）。
  const ImGuiViewport* vp = ImGui::GetMainViewport();
  const ImGuiID dockId = ImGui::GetID(kDockSpaceName);

  // 首次运行：ini 里还没有这个 dock 节点，或者用户点了「重置布局」→ 程序化铺一次。
  if (g_resetLayoutNextFrame || ImGui::DockBuilderGetNode(dockId) == nullptr) {
    BuildDefaultLayout(dockId);
    g_resetLayoutNextFrame = false;
  }

  ImGui::SetNextWindowPos(vp->WorkPos);
  ImGui::SetNextWindowSize(vp->WorkSize);
  ImGui::SetNextWindowViewport(vp->ID);
  ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 0.0f);
  ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.0f);
  ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(0, 0));
  // 主机窗口本身不可见也不可交互（NoBackground/NoDocking/NoNavFocus），
  // 否则它会挡住 3D 视口左下角的空白区域并抢走鼠标。
  ImGui::Begin(kDockSpaceName, nullptr,
               ImGuiWindowFlags_NoTitleBar | ImGuiWindowFlags_NoCollapse |
                   ImGuiWindowFlags_NoResize | ImGuiWindowFlags_NoMove |
                   ImGuiWindowFlags_NoBringToFrontOnFocus | ImGuiWindowFlags_NoNavFocus |
                   ImGuiWindowFlags_NoDocking | ImGuiWindowFlags_NoBackground);
  ImGui::PopStyleVar(3);
  // 不再用 PassthruCentralNode：中央区由「3D 视口」窗口占住并自绘模型，
  // 透出后台反而会让清屏色和视口底色对不上。
  ImGui::DockSpace(dockId, ImVec2(0.0f, 0.0f), ImGuiDockNodeFlags_None);
  ImGui::End();

  // ---- 3D 视口：占住中央的不可见窗口，只负责给出矩形 ----
  //
  // 模型不在 ImGui 里画，而是由 app.cpp 用这里输出的矩形去 vkCmdSetViewport。
  // 所以这个窗口必须真正参与停靠（不能 NoDocking / 不能跳过 Begin），
  // 否则中央节点会退化成空节点，ImGui 会铺一层灰底把 3D 盖住。
  {
    // 视口窗口的关闭按钮等同于「隐藏后无法恢复」，所以干脆不要关闭按钮。
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(0, 0));
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.0f);
    ImGui::Begin(kPanelViewport, nullptr,
                 ImGuiWindowFlags_NoScrollbar | ImGuiWindowFlags_NoScrollWithMouse |
                     ImGuiWindowFlags_NoBackground | ImGuiWindowFlags_NoNavFocus);
    ImGui::PopStyleVar(2);

    // 左上角小字提示，告诉用户这块区域是渲染出来的而不是静态图。
    //
    // 注意：这里**不能**用 SetCursorPos 直接跳到内容区坐标。
    // ImGui 1.89 起废除了「用 SetCursorPos/SetCursorScreenPos 撑开父窗口边界」的
    // 老写法，只要光标被挪到当前窗口可见区之外（视口被拖得很小时 (10,8) 就落到外面），
    // 就会弹红色 DEBUG 提示框：
    //   "Code uses SetCursorPos()/SetCursorScreenPos() to extend window/parent boundaries."
    // 正确做法：先按内容区尺寸判断够不够放，再改用内容区相对坐标。
    const ImVec2 vpContent = ImGui::GetContentRegionAvail();
    if (vpContent.x > 140.0f && vpContent.y > 24.0f) {
      // 有 item 撑住，光标移动才是合法的；Dummy 先把内容区占出 10,8 的边距。
      ImGui::Dummy(ImVec2(10.0f, 8.0f));
      if (cache.ScanDone() && !host.SelectedModel()) {
        ImGui::TextDisabled("在左侧选择一个模型");
      } else if (host.SelectedModel() && !host.SelectedModel()->ok()) {
        ImGui::TextDisabled("模型加载失败");
      }
      // 拖拽模式的角标：用户靠它分辨「为什么模型不转 / 地盘不转」。
      // 直接画在视口左上角，不占面板空间。
      {
        const OrbitCamera& cam = host.Camera();
        char hint[96];
        std::snprintf(hint, sizeof(hint), "[%s]  右键拖动 = 平移   滚轮 = 缩放",
                      DragModeLabel(cam.DragMode()));
        ImGui::TextDisabled("%s", hint);
      }
    }

    const ImVec2 vpMin = ImGui::GetWindowPos();
    const ImVec2 vpSize = ImGui::GetWindowSize();
    if (outViewport) {
      outViewport->x = vpMin.x;
      outViewport->y = vpMin.y;
      outViewport->w = vpSize.x;
      outViewport->h = vpSize.y;
      // 只认「内容区」的悬停，排除标题栏与停靠分隔条 —— 否则拖窗口/拉分隔条时
      // 会顺带转动相机。必须在本帧 End() 之前查询，此时窗口仍是 CurrentWindow。
      outViewport->hovered = ImGui::IsWindowHovered(
          ImGuiHoveredFlags_ChildWindows | ImGuiHoveredFlags_AllowWhenBlockedByActiveItem);
    }
    ImGui::End();
  }

  // ---- 面板 1：文件夹树 ----
  if (st.showTree) {
    // 不再手动定位：停靠由 DockSpace 负责，位置/尺寸由 dock 节点决定。
    if (ImGui::Begin(kPanelTree, &st.showTree)) {
      if (!cache.ScanDone()) {
        ImGui::TextDisabled("扫描中…");
      } else if (tree.dirs.empty()) {
        ImGui::TextDisabled("扫描失败：目录为空");
      } else {
        ImGui::SetNextItemWidth(-1);
        ImGui::InputTextWithHint("##filter", "筛选…", st.filter, sizeof(st.filter));
        std::string clicked;
        if (DrawDirNode(tree, 0, st, &clicked)) {
          st.currentDir = clicked;
        }
      }
    }
    ImGui::End();
  }

  // ---- 面板 2：资产列表（列表布局，非网格）----
  if (st.showList) {
    if (ImGui::Begin(kPanelList, &st.showList)) {
      if (!cache.ScanDone()) {
        ImGui::TextDisabled("扫描中…");
      } else {
        // 只列当前目录的直接资产（树的父子关系靠点击切换）
        const int dirIdx = FindDir(tree, st.currentDir);
        std::vector<int> items;
        if (dirIdx >= 0 && dirIdx < static_cast<int>(tree.dirs.size())) {
          for (int a : tree.dirs[dirIdx].assets) {
            const AssetEntry& e = tree.assets[a];
            if (st.filter[0] == 0 || ContainsFold(e.name, st.filter)) items.push_back(a);
          }
        }
        ImGui::TextDisabled("%s  —  %zu 项", st.currentDir.empty() ? "<root>" : st.currentDir.c_str(),
                            items.size());
        ImGui::Separator();

        ImGuiListClipper clipper;
        clipper.Begin(static_cast<int>(items.size()));
        while (clipper.Step()) {
          for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; ++row) {
            const int assetIndex = items[row];
            const AssetEntry& e = tree.assets[assetIndex];
            ImGui::PushID(assetIndex);

            // 缩略图（48x48）
            const float th = 48.0f;
            if (thumbs) {
              VkDescriptorSet ds = thumbs->GetDescriptor(assetIndex);
              if (ds != VK_NULL_HANDLE) {
                ImGui::Image(MakeTexId(ds), ImVec2(th, th));
              } else {
                ImGui::Dummy(ImVec2(th, th));
              }
            } else {
              ImGui::Dummy(ImVec2(th, th));
            }
            ImGui::SameLine();

            const bool isSel = (st.selected == assetIndex);
            ImGui::AlignTextToFramePadding();
            if (ImGui::Selectable(e.name.c_str(), isSel, ImGuiSelectableFlags_AllowDoubleClick,
                                  ImVec2(0, th))) {
              host.OnSelectAsset(assetIndex);
              st.currentDir = e.relDir;
            }
            ImGui::SameLine();
            ImGui::TextDisabled("%s · %s", e.isGlb ? "glb" : "fbx", FormatSize(e.size).c_str());

            ImGui::PopID();
          }
        }
      }
    }
    ImGui::End();
  }

  // ---- 面板 3：检查器 ----
  if (st.showInspector) {
    if (ImGui::Begin(kPanelInspector, &st.showInspector)) {
      const ModelData* md = host.SelectedModel();
      if (!md) {
        ImGui::TextDisabled("未选择模型");
      } else if (!md->ok()) {
        ImGui::TextColored(ImVec4(1, 0.4f, 0.4f, 1), "加载失败");
        ImGui::TextWrapped("%s", md->error.c_str());
      } else {
        ImGui::Text("%s", md->path.c_str());
        ImGui::Separator();

        if (ImGui::BeginTabBar("inspector_tabs")) {
          if (ImGui::BeginTabItem("概览")) {
            ImGui::Text("顶点     %zu", md->vertices.size());
            ImGui::Text("三角     %zu", md->indices.size() / 3);
            ImGui::Text("材质     %zu", md->materials.size());
            ImGui::Text("贴图     %zu", md->textures.size());
            ImGui::Text("网格     %zu", md->meshes.size());
            ImGui::Text("节点     %zu", md->nodes.size());
            ImGui::Text("骨骼     %zu", md->skins.size());
            ImGui::Separator();
            ImGui::Text("包围盒");
            ImGui::Text("  min  %.3f %.3f %.3f", md->bboxMin[0], md->bboxMin[1], md->bboxMin[2]);
            ImGui::Text("  max  %.3f %.3f %.3f", md->bboxMax[0], md->bboxMax[1], md->bboxMax[2]);
            ImGui::EndTabItem();
          }
          if (ImGui::BeginTabItem("动画")) {
            if (md->clips.empty()) {
              ImGui::TextDisabled("无动画");
            } else {
              for (std::size_t i = 0; i < md->clips.size(); ++i) {
                const Clip& c = md->clips[i];
                ImGui::Text("%2zu. %s  %.2fs  %zu tracks", i + 1,
                            c.name.empty() ? "(unnamed)" : c.name.c_str(), c.duration,
                            c.tracks.size());
              }
            }
            ImGui::EndTabItem();
          }
          if (ImGui::BeginTabItem("材质")) {
            for (std::size_t i = 0; i < md->materials.size(); ++i) {
              const Material& m = md->materials[i];
              ImGui::PushID(static_cast<int>(i));
              ImGui::ColorButton("##c", ImVec4(m.baseColor[0], m.baseColor[1], m.baseColor[2], 1.0f),
                                 ImGuiColorEditFlags_NoTooltip, ImVec2(14, 14));
              ImGui::SameLine();
              ImGui::Text("%s", m.name.empty() ? "(unnamed)" : m.name.c_str());
              if (m.baseColorTex >= 0) {
                ImGui::SameLine();
                ImGui::TextDisabled("[tex %d]", m.baseColorTex);
              }
              ImGui::PopID();
            }
            ImGui::EndTabItem();
          }
          if (ImGui::BeginTabItem("贴图")) {
            for (std::size_t i = 0; i < md->textures.size(); ++i) {
              const TextureInfo& t = md->textures[i];
              ImGui::Text("%2zu. %s  %dx%d %s", i, t.name.c_str(), t.width, t.height,
                          t.ok ? "" : "(decode failed)");
            }
            ImGui::EndTabItem();
          }
          ImGui::EndTabBar();
        }
      }
    }
    ImGui::End();
  }

  // ---- 面板 4：动画播放器 ----
  //
  // 这个面板是「没有动画播放器」这条缺陷的正解。设计上有三条硬约束：
  //   ① 时间只有一个真源 —— AnimationState（在 app 里）。这里只读写它，
  //      绝不用 ImGui 自带的 time 或窗口局部变量累计。
  //   ② 拖动进度条时不能让播放时钟同时推进，否则手一松就被"吸"回去。
  //      用 st.animScrubbing 在两帧之间记住"正在拖"，期间强制 Seek。
  //   ③ 片段切换要重新钳时间：不同片段时长不同，旧时间落在新片段之外时
  //      AnimationState 会循环回来 —— 看起来像"切了片段但没反应"。
  if (st.showAnimator) {
    if (ImGui::Begin(kPanelAnimator, &st.showAnimator)) {
      AnimationState& anim = host.Anim();
      const ModelData* md = host.SelectedModel();

      if (!md || !md->ok()) {
        ImGui::TextDisabled("未选择模型");
      } else if (md->clips.empty()) {
        ImGui::TextDisabled("该模型没有动画片段");
        if (!md->skins.empty()) {
          ImGui::TextDisabled("（有 %zu 套骨骼，但没有 AnimationStack/动画通道）",
                              md->skins.size());
        }
      } else {
        // ---- 片段选择 ----
        const int cur = anim.ClipIndex();
        const Clip& clip = md->clips[static_cast<std::size_t>(
            std::min<int>(std::max<int>(cur, 0), static_cast<int>(md->clips.size()) - 1))];
        const float dur = clip.duration > 0.0f ? clip.duration : 0.0f;

        ImGui::SetNextItemWidth(-1);
        if (ImGui::BeginCombo("##clip", clip.name.empty() ? "(unnamed)" : clip.name.c_str())) {
          for (int i = 0; i < static_cast<int>(md->clips.size()); ++i) {
            const Clip& c = md->clips[static_cast<std::size_t>(i)];
            char label[320];
            std::snprintf(label, sizeof(label), "%2d. %s   %.2fs  %zu tracks", i + 1,
                          c.name.empty() ? "(unnamed)" : c.name.c_str(),
                          static_cast<double>(c.duration), c.tracks.size());
            if (ImGui::Selectable(label, i == cur)) {
              anim.SetClip(i, *md);
            }
          }
          ImGui::EndCombo();
        }

        // ---- 时间轴 ----
        //
        // 用 SliderFloat 而不是自绘：拖拽、双击输入、键盘微调全都免费拿到。
        // 拖动期间 playing 不变（用户可能想边播边看），但时钟推进被
        // animScrubbing 挡住 —— 见下面 UpdateAnimation 的调用顺序说明。
        float t = anim.Time();
        ImGui::SetNextItemWidth(-1);
        if (ImGui::SliderFloat("##time", &t, 0.0f, dur > 0.0f ? dur : 1.0f, "%.3f s")) {
          anim.Seek(t);
          st.animScrubbing = true;
        }
        if (ImGui::IsItemDeactivated()) st.animScrubbing = false;

        // 进度百分比 + 时长
        const float pct = dur > 0.0f ? (anim.Time() / dur) * 100.0f : 0.0f;
        ImGui::TextDisabled("%.3f / %.3f s  (%.1f%%)   循环 %d 次", static_cast<double>(anim.Time()),
                            static_cast<double>(dur), static_cast<double>(pct),
                            anim.LoopCycles());

        // ---- 播放控制 ----
        const float bh = ImGui::GetFrameHeight();
        if (ImGui::Button(anim.Playing() ? "暂停" : "播放", ImVec2(bh * 3.2f, bh))) {
          anim.Play();
        }
        ImGui::SameLine();
        if (ImGui::Button("停止", ImVec2(bh * 3.2f, bh))) anim.Stop();
        ImGui::SameLine();
        if (ImGui::Button("回到开头", ImVec2(bh * 5.2f, bh))) {
          anim.Seek(0.0f);
          anim.SetPlaying(false);
        }
        ImGui::SameLine();
        if (ImGui::Button("上一帧", ImVec2(bh * 4.2f, bh))) anim.StepFrame(-1, *md);
        ImGui::SameLine();
        if (ImGui::Button("下一帧", ImVec2(bh * 4.2f, bh))) anim.StepFrame(+1, *md);


        // ---- 选项 ----
        bool loop = anim.Loop();
        if (ImGui::Checkbox("循环", &loop)) anim.SetLoop(loop);
        ImGui::SameLine();
        float speed = anim.Speed();
        ImGui::SetNextItemWidth(bh * 4.0f);
        if (ImGui::SliderFloat("##speed", &speed, 0.05f, 3.0f, "%.2fx")) anim.SetSpeed(speed);

        ImGui::Separator();
        ImGui::TextDisabled("片段 %zu 个 · 骨骼 %zu 套 · 蒙皮顶点 %s",
                            md->clips.size(), md->skins.size(),
                            (md->vertexSkin && !md->vertexSkin->empty()) ? "有绑定" : "无绑定");
      }
    }
    ImGui::End();
  }

  // ---- 面板 5：统计 ----
  if (st.showStats) {
    if (ImGui::Begin(kPanelStats, &st.showStats)) {
      ImGui::Text("目录   %zu", tree.dirs.size());
      ImGui::Text("资产   %zu", tree.assets.size());
      ImGui::Text("已加载 %zu", cache.LoadedCount());
      if (thumbs) {
        ImGui::Text("缩略图 完成 %zu  失败 %zu  待处理 %zu", thumbs->FinishedCount(),
                    thumbs->FailedCount(), thumbs->PendingCount());
      }
    }
    ImGui::End();
  }
}

}  // namespace av

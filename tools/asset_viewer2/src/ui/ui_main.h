// ImGui 界面层。
//
// 布局（用户明确要求）：**DockSpace 停靠布局**
//   * 全窗一个 DockSpace，菜单栏之下的区域都由停靠系统管
//   * 左栏：文件夹树（上）/ 资产列表（下）
//   * 中栏：3D 视口 —— 一个不可见的 ImGui 窗口占位，模型由 app.cpp 画进它的矩形
//   * 右栏：检查器（上）/ 统计（下）
//   * 四个面板都可以拖拽、合并成 tab、拖出成浮动窗口；布局存 av2_layout.ini
//   * 「视图 → 重置布局」恢复默认三栏
#pragma once

#include <imgui.h>

#include <string>
#include <vector>

#include "gpu/vk_context.h"
#include "ui/asset_cache.h"

namespace av {

class ThumbRenderer;
class AnimationState;
class OrbitCamera;

// 界面每帧要读取的应用状态
struct UiState {
  // 当前选中的资产索引（-1 = 未选）
  int selected = -1;
  // 列表里当前浏览的目录（relPath，"" = 根）
  std::string currentDir;
  // 树面板的搜索过滤
  char filter[128] = {0};
  // 显示开关
  bool showTree = true;
  bool showList = true;
  bool showInspector = true;
  bool showStats = true;
  bool showAnimator = true;   // 右下角动画播放器（替换掉原来只有统计的那一格）
  // 请求的操作
  bool requestFrameSelected = false;
  bool requestReload = false;
  // 动画面板：时间轴拖动中（避免拖动时被播放器的 Update 抢回时间）
  bool animScrubbing = false;
};

// 3D 视口在窗口坐标系里的矩形（像素）。
// UI 层算出「3D 视口窗口」停靠后的实际位置，app.cpp 拿这个矩形去 vkCmdSetViewport/Scissor，
// 这样渲染区域和停靠布局天然一致 —— 用户拖动分隔条，视口跟着变，不需要另写同步逻辑。
struct ViewportRect {
  float x = 0.0f;
  float y = 0.0f;
  float w = 0.0f;
  float h = 0.0f;
  // 鼠标是否停在「3D 视口」窗口的**内容区**上（不含标题栏/滚动条/分隔条）。
  // 相机的鼠标交互只认这个，而不是 io.WantCaptureMouse —— 后者对视口窗口恒为
  // true，会把视口内的所有鼠标操作吞掉（历史 bug：视口里鼠标完全失灵）。
  bool hovered = false;

  bool empty() const { return w < 1.0f || h < 1.0f; }
};

// 应用级回调：UI 不直接操作 GPU，通过这个接口回到 app
struct UiHost {
  virtual ~UiHost() = default;
  virtual void OnSelectAsset(int index) = 0;
  virtual void OnFrameSelected() = 0;
  virtual const ModelData* SelectedModel() const = 0;
  virtual UiState& State() = 0;
  // 动画播放器与相机：UI 只读取状态、调用公开方法，不自己持有时钟。
  virtual AnimationState& Anim() = 0;
  virtual OrbitCamera& Camera() = 0;
};

// 绘制整个界面。outViewport 每帧被填入 3D 视口的矩形，供渲染层使用。
void DrawUi(VkContext& ctx, AssetCache& cache, ThumbRenderer* thumbs, UiHost& host,
            ViewportRect* outViewport);

// 请求下一帧重建默认停靠布局（菜单「重置布局」用）
void RequestDockLayoutReset();

// ImGui 纹理 ID 封装（缩略图描述符集）
ImTextureID MakeTexId(VkDescriptorSet set);

}  // namespace av

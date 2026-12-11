// 应用主体：GLFW 窗口 + Vulkan 上下文 + ImGui + 3D 视口。
#pragma once

#include <memory>
#include <string>

#include "core/anim.h"
#include "core/model_data.h"
#include "gpu/camera.h"
#include "gpu/vk_context.h"
#include "gpu/vk_pipeline.h"
#include "gpu/thumb_renderer.h"
#include "ui/asset_cache.h"
#include "ui/ui_main.h"

struct GLFWwindow;

namespace av {

class App : public UiHost {
 public:
  bool Init(const std::string& assetRootUtf8);
  // 返回进程退出码：普通运行恒为 0；自检模式下 0 = 全部通过，1 = 有失败。
  // 无人值守跑自检时只看得到退出码，看不到 av2.log。
  int Run();
  void Shutdown();

  // 压测：自动在资产间来回切换，N 次后自动退出。
  // 用来复现「来回点 Bomb / Bear Trap 就卡死」这类切换期资源生命周期问题，
  // 走的是和鼠标点击完全相同的那条代码路径（OnSelectAsset → UploadSelected），
  // 不需要人工点。
  void EnableSwitchStress(int times) { stressSwitches_ = times; }

  // 相机自检：报告当前视角，用于验证鼠标输入链路真的驱动了相机。
  float CameraYaw() const { return camera_.YawDegrees(); }
  float CameraPitch() const { return camera_.PitchDegrees(); }

  // 相机自检模式：伪造「鼠标在视口里按住左键拖动」，验证 Orbit 确实被调用。
  // 打印 yaw/pitch 变化量后退出。不需要真人操作鼠标。
  void EnableCameraSelfTest() { cameraSelfTest_ = true; }

  // 缩略图自检模式：不切资产，把当前目录的缩略图全部渲染到结束，
  // 打印 完成/失败/待处理 三个数字后退出。
  // 「缩略图全部没有」是个静默故障 —— 界面空白、日志无错，
  // 只能靠这条自检把 finished/failed 计数钉住。
  void EnableThumbSelfTest() { thumbSelfTest_ = true; }

  // 动画自检：不录像、不截图，纯 CPU 断言「时间在前进、顶点真的在动」。
  //   ① AnimationState 在 dt>0 时 time 单调增加，且跨过循环边界；
  //   ② 对同一 clip 在 t0 / t0+dur/4 / t0+dur/2 三次求值的蒙皮矩阵不相等
  //      （证明骨骼姿态真的变了，而不是每帧返回同一张表）；
  //   ③ 骨架头顶高度在动画中保持在同一量级（防止绑定姿态被丢掉后退化成「塌成一团」）。
  // 打印结论后退出，适合 CI / 无窗口环境下的无人值守验证。
  void EnableAnimSelfTest(int frames) {
    animSelfTest_ = true;
    animSelfTestFrames_ = frames > 0 ? frames : 240;
  }

  // 截图模式（临时诊断）：--shot=<png> [--shot-asset=<名字子串>] [--shot-frames=N]
  // 选中指定资产、按屏幕右键「俯视正面」视角画 N 帧后把交换链读回成 PNG 再退出。
  // 用途：把「画面长什么样」变成可断言的产物，而不是靠人眼描述。
  void EnableShot(const std::string& pngPath, const std::string& assetNeedle, int frames) {
    shotPath_ = pngPath;
    shotAsset_ = assetNeedle;
    shotFrames_ = frames > 0 ? frames : 3;
  }

  // UiHost
  void OnSelectAsset(int index) override;
  void OnFrameSelected() override;
  const ModelData* SelectedModel() const override;
  UiState& State() override { return ui_; }

 public:
  // GLFW framebuffer-size 回调转进来（成员函数才能碰私有 ctx_）
  void OnFramebufferResized() { ctx_.NotifyResized(); }

  // 动画播放器（UI 面板每帧读它；app 是唯一修改点）
  AnimationState& Anim() { return anim_; }
  OrbitCamera& Camera() { return camera_; }

 private:
  void Frame();
  void HandleInput();
  void UploadSelected();
  // 加载完成后把相机收到「屏幕上真正投影出来的轮廓」上（见 app.cpp 里的长注释）。
  // modelMatrix 必须是渲染端真正用的那个 modelMatrix（= spin × fit）；
  // aspectIn 必须是真实 3D 视口的宽高比（viewportRect_.w / .h）。
  void FitCameraToProjectedBounds(const ModelData& md, const float* modelMatrix,
                                  float aspectIn);
  // 每帧：推进动画时钟 → 求值蒙皮矩阵 → 写进 GPU SSBO
  void UpdateAnimation(float dt);
  void AnimSelfTestTick();

  struct GLFWwindow* window_ = nullptr;   // GLFW 类型在 av 命名空间外
  VkContext ctx_;
  RenderPipeline pipeline_;
  ThumbRenderer thumbs_;
  OrbitCamera camera_;
  // 滚轮余量累加器：不足一格的滚动先攒着，攒够量子再施加。
  // 直接消费 io.MouseWheel 会让小数增量被截断，表现为「滚几下没反应」（阈值手感）。
  float zoomAccum_ = 0.0f;
  AssetCache cache_;

  UiState ui_;

  // 3D 视口在窗口里的矩形，由 DrawUi 每帧填入（停靠布局决定）。
  // 渲染层用它设 viewport/scissor，保证模型只画在视口里、不压到面板下面。
  ViewportRect viewportRect_;

  // 当前选中模型的 GPU 副本
  GpuModel gpuModel_;
  int gpuModelIndex_ = -1;

  std::string assetRootUtf8_;
  bool imguiInited_ = false;
  bool running_ = true;
  bool loggedScan_ = false;
  bool loggedDraw_ = false;

  // 切换压测（0 = 关闭）。剩 N 次，每次选中不同资产。
  int stressSwitches_ = 0;
  int stressCursor_ = 0;
  bool cameraSelfTest_ = false;
  // 相机自检第 ⑦ 项要读 Anne.glb 的逐网格包围盒。加载是异步的，所以开测前先等它
  // Ready；索引缓存下来避免每帧重扫资产树。-2 = 已探测过且树里没有，-1 = 未探测。
  int cameraSelfTestAnneIndex_ = -1;
  // 等 Anne.glb 的独立帧计数（不能用 cameraSelfTestStep_ 取模：它在 >=5 后不再递增）
  int cameraSelfTestWaitFrames_ = 0;
  bool CameraSelfTestWaitForAnne();
  int cameraSelfTestStep_ = 0;
  void CameraSelfTestTick();

  // 缩略图自检：把当前目录的缩略图渲染完再退出。
  bool thumbSelfTest_ = false;
  int thumbSelfTestFrame_ = 0;
  void ThumbSelfTestTick();

  // 缩略图排产游标：记录「当前可见列表里下一批要排队的起点」。
  // 历史 bug：原来每帧都从 visible 头部重新扫、遇到未 Ready 的就不计数，
  // 结果每帧把整个列表（最多 358 个）全塞进加载队列，单线程 worker 永远
  // 追不上 —— 表现为「缩略图全部没有」。改成游标 + 在途上限。
  std::string thumbDir_;   // 游标所属目录，目录一变就重置
  std::size_t thumbCursor_ = 0;

  // ---- 动画 ----
  // 播放状态只在这里改：UI 面板调用 anim_ 的公开方法，app 负责 Update 与上传。
  AnimationState anim_;
  // 求值结果的暂存缓冲：复用避免每帧重新分配（7k 顶点 × 64 float ≈ 1.8 MB）
  std::vector<float> skinMatrixScratch_;
  // 动画时钟用真实帧间隔（GLFW 的 GetTime），不用固定步长 —— 否则 30/240hz
  // 显示器上播放速度会不一样。
  double lastFrameTime_ = 0.0;

  // 动画自检
  bool animSelfTest_ = false;
  // 自检收尾：自检一结束就跳出主循环，不去跑缩略图排产 / 绘制路径。
  // 自检只验 CPU 侧逻辑，继续多跑一帧既没有额外覆盖，还会把
  // 「切资产 → 缩略图 → 渲染」这条与自检无关的链路的退出时序搅进来。
  bool selftestDone_ = false;
  // 自检结论。日志里的 OK/FAIL 人眼看不见（进程是无人值守跑的），
  // 唯一可靠的判据是退出码 —— 这里把它攒起来，Run() 结束返回给 main。
  bool selfTestOk_ = true;
  void FinishSelfTest(bool ok);
  int animSelfTestFrames_ = 240;
  int animSelfTestFrame_ = 0;
  std::string animSelfTestAsset_;
  bool animSelfTestStarted_ = false;
  bool animSelfTestPlayStarted_ = false;
  float animSelfTestT0_ = 0.0f;
  double animSelfTestMatrixDelta_ = 0.0;
  float animSelfTestTop_ = 0.0f;
  // 动画自检的几何完好量（用户报「模型极度扭曲」的回归判据）
  float animSelfTestBBox_ = 0.0f;       // 蒙皮后包围盒最长边
  float animSelfTestEdgeRatio_ = 1.0f;  // 顶点对距离 / 绑定姿态距离
  int animSelfTestNaN_ = 0;             // 非有限坐标个数

  // 截图模式
  std::string shotPath_;
  std::string shotAsset_;
  int shotFrames_ = 3;
  int shotFrame_ = 0;
  bool shotDone_ = false;
  // 视口就绪后要补做一次取景：上传永远发生在第一帧，那时视口还是空的（aspect=1.0）。
  bool pendingRefit_ = false;

  // 上一帧已经写进 GPU 的动画状态，用来避免重复求值/重复上传
  int animUploadedModel_ = -1;
  int animUploadedClip_ = -1;
  float animUploadedTime_ = -1.0f;
};

}  // namespace av

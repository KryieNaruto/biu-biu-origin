// 轨道相机：绕模型中心旋转/缩放，自动贴合模型包围盒。
//
// ★ 旋转一律用**四元数**累积，不再用 yaw/pitch 两个标量。
//
// 为什么必须换成四元数（2026-11-12 用户报缺陷）：
//   ① 用户要求「360 度自由旋转」。欧拉角做不到：pitch 一旦被夹在 ±83°，
//      往上/往下拖到边界就停住，越界的那段鼠标位移被静默丢弃 —— 手感上就是
//      「旋转有阈值」。更糟的是被丢弃的位移**永远不会补回来**，于是反向拖回来
//      必须先把欠的还清，表现为「卡住一段时间才动」。
//   ② yaw/pitch 的球坐标在极点附近退化（gimbal lock），pitch 接近 ±90° 时
//      左右拖动会让画面绕视线翻滚，而不是绕竖直轴转。
//   现在改成：每次拖拽把增量换算成一个**绕相机局部轴的小角度四元数**，右乘到
//   当前姿态上。绕「相机自己的右轴」转 = 屏幕上的上下，绕「世界上轴」转 = 屏幕
//   左右，两者都与当前姿态无关，因此可以无限累积，也天然没有极点。
//
// 两种拖拽模式（用户在界面上切换，默认「转模型」）：
//   * Kind::SpinModel（转模型）—— 改变模型的姿态四元数，模型在原地自由转身，
//     背景与光源不动。
//   * Kind::Orbit（轨道）—— 改变相机的姿态四元数，相机绕原点自由公转。
// 两者旋转的是不同的对象，这才是两种模式的本质区别；早期版本只有后者，
// 用户看到的现象就是「左右拖动是绕固定的世界 Y 轴转，而不是模型自己转」。
//
// 模型坐标约定：渲染前一律乘 MakeFitMatrix（bbox 中心→原点、最长边→2 单位），
// 因此「模型中心」在渲染空间里恒为原点 (0,0,0)，自转的枢轴也就在原点。
#pragma once

#include <array>
#include <cmath>

#include "core/model_data.h"
#include "core/math3d.h"

namespace av {

enum class CameraDragMode {
  SpinModel = 0,   // 左右拖动 = 模型自由转身（默认）
  Orbit = 1,       // 左右拖动 = 相机绕过模型公转
};

const char* DragModeLabel(CameraDragMode m);
CameraDragMode NextDragMode(CameraDragMode m);

// 单位四元数 (x, y, z, w)。与 math3d.h 的 FromQuat 同一套约定：
// 行主序 + 行向量右乘，q 对应的旋转矩阵是 FromQuat(q)。
struct Quat {
  float x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f;

  // 轴角构造。axis 必须已归一化。
  static Quat FromAxisAngle(const Vec3& axis, float radians);
  // 绕世界 Y 轴（上下方向）旋转
  static Quat FromYaw(float radians);

  // 复合：先应用 this，再应用 rhs（与行向量矩阵相乘同序）
  Quat operator*(const Quat& rhs) const;
  Quat Conjugate() const { return {-x, -y, -z, w}; }
  Quat Normalized() const;
  // 转成行主序旋转矩阵（右乘约定）
  Mat ToMatrix() const;
  // 该四元数把 (0,0,1) 转到哪去 —— 即相机的「前方」世界方向
  Vec3 Forward() const;
};

class OrbitCamera {
 public:
  // 把相机对准模型包围盒：自动算距离、中心。重置视角（不影响 dragMode）。
  void FrameBounds(const float bmin[3], const float bmax[3]);

  // 鼠标拖拽。dx 向右为正、dy 向下为正（ImGui io.MouseDelta 的符号）。
  // 自由旋转：不做任何角度夹取，可连续转任意圈。
  void Orbit(float dxPixels, float dyPixels);
  void Zoom(float wheelDelta);
  void Pan(float dxPixels, float dyPixels);
  void Reset();

  // 滚轮一格的缩放倍数（distance *= kZoomStep^wheelDelta）。
  // 自检要靠它把「距离」翻译成用户能感知的「滚轮格数」，所以必须公开；
  // 但不能在自检里另抄一份常量 —— 那样迟早漂移。定义在 camera.cpp，
  // 返回的就是 Zoom()/Clamp() 真正在用的那几个 constexpr。
  static float ZoomStepPerNotch();
  // 距离限位的两端（相对模型半径）。自检用它们判断「上限是不是撞得太早」。
  static float MinDistancePerRadius();
  static float MaxDistancePerRadius();

  CameraDragMode DragMode() const { return dragMode_; }
  void SetDragMode(CameraDragMode m) { dragMode_ = m; }
  void ToggleDragMode() { dragMode_ = NextDragMode(dragMode_); }

  // 计算 viewProj（行主序，Vulkan 深度 0..1、Y 翻转）
  void BuildViewProj(float aspect, float outView[16], float outProj[16],
                     float outViewProj[16]) const;

  // 模型自身的姿态矩阵（行主序，作用于**渲染空间**里的模型，即 MakeFitMatrix 之后）。
  // 只有「转模型」模式会改变它；「轨道」模式下恒为单位阵。
  // 调用方应把它乘在 MakeFitMatrix 之前：model = rotation * fit。
  void BuildRotationMatrix(float out[16]) const;

  // 相机到目标点（渲染空间原点）的距离。
  float Distance() const { return distance_; }
  const float* Target() const { return target_; }

  // 只读访问（压测/自检用，验证鼠标输入真的驱动了旋转）
  const Quat& CameraOrientation() const { return camRotCache_; }
  const Quat& ModelOrientation() const { return modelRotCache_; }
  // 拆开的两颗姿态：World = pitchQ * yawQ。自检用它判断「可逆」——等效欧拉角或
  // 合成四元数都会在 |pitch|>90° 时产生 ±180° 的等价表示，直接比原始分量才可靠。
  // ★ 必须跟随 dragMode_：「转模型」模式下用户转的是 model*，不是 camera*。
  const Quat& YawQuat() const {
    return dragMode_ == CameraDragMode::SpinModel ? modelYawQ_ : yawQ_;
  }
  const Quat& PitchQuat() const {
    return dragMode_ == CameraDragMode::SpinModel ? modelPitchQ_ : pitchQ_;
  }
  // pitchQ 转过的总角度（无符号）。俯仰推进的**线性度**只能用它来量：
  // 视线俯仰角 asin(forward.y) 在存在 yaw 偏移时是 atan2/asin 复合，步长会
  // 随绝对值变化（实测 8.24°→1.25°），那是三角函数的性质，不是旋转有阻尼。
  float PitchAngleDegrees() const;
  // 由姿态四元数反解出的「等效 yaw / pitch」（角度），仅用于自检打印与 HUD 显示。
  // **不要**拿它做状态存储：从欧拉角反推四元数再前向推回去会丢信息。
  float YawDegrees() const;
  float PitchDegrees() const;
  // 倾斜：姿态整体是否被拧歪。含义是「屏幕上轴的 x 分量」——纯 yaw+pitch 组合下
  // 恒为 0（左右旋转 + 上下翻转都不会让画面歪），任何绕视线的滚转都会让它非零。
  // 这是判断「连续上下拖会不会把模型拧成螺旋」的正确依据。
  float TiltDegrees() const;
  float ModelYawDegrees() const;

 private:
  void Clamp();
  Vec3 CameraForward() const;
  Vec3 CameraRight() const;
  Vec3 CameraUp() const;

  // 两颗复合四元数合成最终姿态：World = pitchQ * yawQ
  // 「先 pitch 再 yaw」而不是反过来 —— 只有这样 up.x 才恒等于 0（画面永远正着），
  // 实测另一种顺序下连续上下拖会把 up.x 推到 0.56（画面被拧歪）。
  Quat CameraQuat() const { return (pitchQ_ * yawQ_).Normalized(); }
  Quat ModelQuat() const { return (modelPitchQ_ * modelYawQ_).Normalized(); }
  void RefreshCache() {
    camRotCache_ = CameraQuat();
    modelRotCache_ = ModelQuat();
  }

  float target_[3] = {0.0f, 0.0f, 0.0f};
  // ★ 姿态拆成两颗**复合**四元数：World = pitchQ * yawQ（先翻后转）。
  //   为什么不存一颗姿态再每帧拆出 yaw/pitch：四元数→欧拉角→四元数不是恒等，
  //   每帧拆一次就丢一次信息（实测 40 次上下拖后等效 yaw 从 34.38° 漂到 -145.62°，
  //   屏幕上看起来就是「上下拖的时候模型越拖越歪」）。分开存 = 漂移在结构上不存在。
  //   - yawQ   绕**世界竖直轴 +Y**（只由左右拖动改变）
  //   - pitchQ 绕**世界左右轴 +X**（只由上下拖动改变）
  //   复合顺序必须是 pitchQ * yawQ：pitch 作用在未旋转的坐标系里，所以
  //   「上下拖」永远在同一个竖直平面内翻，up.x 恒为 0，画面不会歪。
  Quat yawQ_ = Quat::FromYaw(0.6f);
  Quat pitchQ_;
  // 模型的姿态：模型自身在世界里的自由旋转（仅 SpinModel 模式累积），同样拆分。
  Quat modelYawQ_;
  Quat modelPitchQ_;
  float distance_ = 3.0f;
  // 模型半径，用于缩放限位。MakeFitMatrix 把最长边归一化到 2 单位，所以恒为 1；
  // 保留成员是因为限位与 zNear 都以它为相对基准（换归一化方式时自动跟随）。
  float radius_ = 1.0f;
  CameraDragMode dragMode_ = CameraDragMode::SpinModel;
  // 复合姿态的缓存：每次 Orbit/Reset 后刷新，供 const 访问器返回引用。
  // 只读用途（自检/压测），不参与渲染路径。
  Quat camRotCache_ = Quat::FromYaw(0.6f);
  Quat modelRotCache_;
};

// 生成模型的归一化矩阵：把 bbox 中心移到原点、按最长边缩放到 ~2 单位。
// 这样任意尺度的素材在同一个相机下都占满画面。
void MakeFitMatrix(const float bmin[3], const float bmax[3], float outMatrix[16]);

// 便捷重载：接受 std::array<float,3>
void MakeFitMatrix(const std::array<float, 3>& bmin, const std::array<float, 3>& bmax,
                   float outMatrix[16]);

}  // namespace av

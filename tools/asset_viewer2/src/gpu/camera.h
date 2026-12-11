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
//
// ★★ 转轴永远跟着**屏幕**走（2026-11-11 用户报缺陷，本轮二修）：
//   「旋转时会改变旋转轴！例如鼠标从左往右，一开始是模型从左往右旋转，当我
//    鼠标上下转一下后，从左往右拖动，模型就是对着屏幕朝内的轴旋转了。」
//
//   上一版把姿态存成 `World = pitchQ * yawQ`，其中 yawQ 恒绕**世界 +Y**、
//   pitchQ 恒绕**世界 +X**。这与用户的直觉在两步之后必然分叉：
//   一旦模型被竖拖翻倒，世界 +Y 在屏幕上已经指向屏幕里（甚至倒过来），
//   此时横拖 = 绕这根朝里的轴自转 —— 正是用户看到的现象。
//   「屏幕竖直轴」和「世界竖直轴」只有在还没被翻倒时才重合，把它记成常量
//   就是把「当前画面」错认成了「世界」。
//
//   正确做法：**每个拖拽增量都绕当前姿态下的屏幕轴**，
//     横拖 → 绕「屏幕竖直轴」= 当前姿态的 R·(0,0,1) 转；
//     竖拖 → 绕「屏幕右轴」 = 当前姿态的 R·(1,0,0) 转。
//   两根轴正交且都是**当前画面**的基向量，所以横竖互不换轴。
//   而当前姿态只有一颗四元数，所以这里只存**一颗**累积姿态：
//     q ← Δyaw(屏幕竖直轴) * Δpitch(屏幕右轴) * q
//   ★ 实测的复合规则是**右乘先发生**（M(a*b)=M(b)·M(a)），所以上式读作
//     「先按当前屏幕右轴翻，再按当前屏幕竖直轴转」；两根轴都取自同一份 q，
//     即「这个画面里的轴」。右乘 = 在画面自己的坐标系里转，转轴随画面一起走。
//
//   ★★★ 屏幕竖直轴 = 视线方向（屏幕法线），不是「画面里朝上」！
//     屏幕坐标系里 (1,0,0) 是**屏幕右**、(0,1,0) 是**屏幕上**；R 的第 0/2 行
//     只是「世界基向量被送到屏幕坐标的哪两根上」，它们都躺在**屏幕平面里**。
//     第 2 行 R·(0,0,1) 才是屏幕法线（朝屏幕里）。写「屏幕竖直轴」时若理解成
//     「画面里朝上的那条线」，就会把横拖做成平面内的旋转 —— 那正是本次
//     独立探针（metriccheck）暴露出来的错误语义，实测横拖 100px 后
//     世界 +Y 的屏幕方位角只转 49.7° 而非 90°，且在任意姿态下都不等于 50°。
//
//   ★ 三处写反过的记号（改代码前先看这几条）：
//     ① 屏幕竖直轴**不是**「右轴 × 上轴」—— 那个叉乘给的是视线方向朝反，
//        也不是 R 的第 0 行（屏幕右）。屏幕竖直轴就是 R 的第 2 行；
//     ② 不要「先翻再翻后用新姿态取竖轴」：一次拖拽的 x/y 两个分量必须用同一份
//        参考姿态构造增量，否则同帧内两个分量互相串；
//     ③ 不要按「左乘先发生」去推顺序 —— 实测是右乘先发生，[QuatOrder] 钉住它。
//
//   代价（必须写清楚，免得下一个人又「修」回去）：连续竖拖会让画面整体滚转，
//   up.x 不再恒为 0。这不是 bug —— 绕屏幕横轴翻本来就会把画面上轴翻到侧边，
//   就像把手机立在桌面上往前翻。用户要的是「鼠标方向 = 画面运动方向」，
//   而不是「画面永远正着」；两者不可兼得时以用户的鼠标直觉为准。
//
//   ★ 为什么「横拖必须绕屏幕法线」有一个一眼可验的判据（[DragAxis] 用它当主断言）：
//     世界 +Y 在屏幕平面内（未翻倒时朝上、方位 −90°）会被任意绕法线的转身
//     按同一角度带走，所以「横拖 100px ⇒ 世界 +Y 的屏幕方位角刚性转 ±50°」
//     是一个**与翻倒程度无关**的等式。绕屏幕右轴翻（俯仰）则会把世界 +Y
//     在屏幕上绕着屏幕竖直轴扫过去 —— 它的方位角随翻转量变化，
//     实测 60/120/180px 后是 −60.25/−30.25/0.00，与转身角无关。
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
#include <cstdint>

#include "core/model_data.h"
#include "core/math3d.h"

namespace av {

enum class CameraDragMode {
  SpinModel = 0,   // 左右拖动 = 模型自由转身（默认）
  Orbit = 1,       // 左右拖动 = 相机绕过模型公转
};

const char* DragModeLabel(CameraDragMode m);
CameraDragMode NextDragMode(CameraDragMode m);

// 某个顶点属于哪个 mesh。渲染端与取景都要「按顶点查逐网格矩阵」，而 ModelData
// 只有「primitive → mesh」这一层关系，反查必须走索引，否则就得凭空猜。
// 早返回：绝大多数模型只引用一次，扫到就结束；一个顶点被多个 primitive 引用时
// 取第一次出现的那条 —— 逐网格矩阵是按 mesh 索引的，同 mesh 的多个 primitive
// 得到的矩阵本来就一样，所以这不会丢信息。
inline std::uint32_t MeshOfVertex(const ModelData& md, std::uint32_t vi) {
  for (const Primitive& p : md.primitives) {
    for (std::uint32_t k = 0; k < p.indexCount; ++k) {
      if (md.indices[p.indexStart + k] == vi) return static_cast<std::uint32_t>(p.mesh);
    }
  }
  return md.primitives.empty() ? 0u : static_cast<std::uint32_t>(md.primitives[0].mesh);
}

// 单位四元数 (x, y, z, w)。与 math3d.h 的 FromQuat 同一套约定：
// 行主序 + 行向量右乘，q 对应的旋转矩阵是 FromQuat(q)。
struct Quat {  float x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f;

  // 轴角构造。axis 必须已归一化。
  static Quat FromAxisAngle(const Vec3& axis, float radians);
  // 绕世界 Y 轴（上下方向）旋转
  static Quat FromYaw(float radians);

  // 复合：**右乘先发生**。实测（自检 [QuatOrder]）：M(a*b) = M(b)·M(a)，
  // 且 (a*b) 作用在 +Z 上 = 「先 b 再 a」。与 math3d 的行向量约定一致。
  //
  //  ★ 这条被写反过两次，每次都在相机里留下「竖拖一下之后横拖换轴」的缺陷。
  //    以后别再靠直觉读代码：
  //      写 `dYaw * dPitch * q` 的意思是「先翻 dPitch，再转 dYaw」。
  //    自检 [QuatOrder] 会打印实测结论，改注释前先看它。
  Quat operator*(const Quat& rhs) const;
  Quat Conjugate() const { return {-x, -y, -z, w}; }
  Quat Normalized() const;
  // 转成行主序旋转矩阵（右乘约定）
  Mat ToMatrix() const;
  // 该四元数把 (0,0,1) 转到哪去 —— 即相机的「前方」世界方向
  Vec3 Forward() const;

  // 该四元数把任意方向 v 转到哪去（q·v·q⁻¹）。旋转方向的语义只有这一份实现。
  Vec3 Rotate(const Vec3& v) const;

  // 旋转**角度**（度）——两个姿态之间真正转了多少。
  //
  // ★ 为什么必须有它：QuatSameOrientation() 返回的是两个单位四元数之间的
  //   **弦长** |a-b|，它等于 2·sin(θ/4)（不是 2·sin(θ/2)）。自检里原先写
  //   `2*asin(d/2)` 把弦长当成了半角正弦，结果**恒等于真实角度的一半**：
  //   实测拖 20px（本应 10.000°）会被报成 5.000°，于是 [Free360] 判红。
  //   那不是旋转错了，是量角器错了。凡是需要「转了多少度」的地方一律走这里。
  static float AngleDegrees(const Quat& a, const Quat& b);
};

// 两个四元数描述的姿态差（无符号：q 与 -q 是同一个姿态）。
// 返回值 0 = 完全相同，1 = 至少相差 180°。
//
// 为什么不直接比分量：四元数有 ±q 的双重覆盖，同一个姿态可能一路沿着 q 累积、
// 也可能在归一化后翻号；分量差的绝对值会在符号翻转时给出 2.0 的假报警。
// 自检全部走这个函数比较姿态。
float QuatSameOrientation(const Quat& a, const Quat& b);

class OrbitCamera {
 public:
  // 把相机对准模型包围盒：自动算距离、中心。重置视角（不影响 dragMode）。
  void FrameBounds(const float bmin[3], const float bmax[3]);

  // 鼠标拖拽。dx 向右为正、dy 向下为正（ImGui io.MouseDelta 的符号）。
  // 自由旋转：不做任何角度夹取，可连续转任意圈；转轴恒为**当前屏幕轴**。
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
  // 两个姿态之间真正转过的**角度（度）**。自检量「这一步转了多少」只能用它 ——
  // QuatSameOrientation 返回的是弦长 (=2sin(θ/4))，直接当半角用会恒报一半。
  static float AngleDegrees(const Quat& a, const Quat& b);

  CameraDragMode DragMode() const { return dragMode_; }
  // ★ 切模式必须顺手刷一次姿态缓存：ActiveOrientation() 返回的是「当前模式那颗
  //   四元数」的缓存，只改 dragMode_ 不刷会让它继续交上上一个模式的姿态。
  void SetDragMode(CameraDragMode m) {
    dragMode_ = m;
    RefreshCache();
  }
  void ToggleDragMode() { SetDragMode(NextDragMode(dragMode_)); }

  // 视口宽高比（宽/高）。**必须在取景前告诉相机**，否则竖长视口下会按垂直
  // FOV 算距离 —— 而竖长视口真正先裁到模型的是**水平**方向。
  // 实测停靠布局的 3D 视口是 788×930（aspect≈0.85），只看 kFovY 时
  // 模型左右各溢出到 NDC ±1.25，即被裁掉两成宽度。
  void SetAspect(float aspect);
  float Aspect() const { return aspect_; }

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
  // ★ 「取景」唯一的写入口之一：只改视点与距离，**不动姿态**。
  //
  //   加载模型时要把相机收到「屏幕上真正投影出来的轮廓」上（见 app.cpp 的
  //   App::FitCameraToProjectedBounds）。那件事必须迭代：平移视点会通过透视
  //   改变缩放，缩放又反过来改变「该平移多少」。迭代过程中需要反复用「假如
  //   相机看 t、距离 d」去算 viewProj —— 这就要一个**不碰姿态**的写入口，
  //   否则每轮都得 Reset，姿态会被打断。
  //   距离仍走 Clamp：别绕开既有的限位口径（见 camera.cpp 的 Clamp 注释）。
  void SetTargetAndDistance(const float target[3], float distance) {
    for (int i = 0; i < 3; ++i) target_[i] = target[i];
    if (std::isfinite(distance) && distance > 1e-6f) distance_ = distance;
    Clamp();
    RefreshCache();
  }

  // 只读访问（压测/自检用，验证鼠标输入真的驱动了旋转）
  const Quat& CameraOrientation() const { return camRotCache_; }
  const Quat& ModelOrientation() const { return modelRotCache_; }
  // 当前模式正在被拖拽的那一颗累积姿态。
  // ★ 必须跟随 dragMode_：「转模型」模式下用户转的是 model*，不是 camera*。
  const Quat& ActiveOrientation() const {
    return dragMode_ == CameraDragMode::SpinModel ? modelRotCache_ : camRotCache_;
  }

  // 由姿态四元数反解出的「等效 yaw / pitch」（角度），仅用于自检打印与 HUD 显示。
  // **不要**拿它做状态存储：从欧拉角反推四元数再前向推回去会丢信息。
  float YawDegrees() const;
  float PitchDegrees() const;
  // 模型自身绕竖直轴净转过的角度（只看 +Z 基向量在水平面上的投影）。
  // 仅用于日志与 ① 号自检；姿态本身**不**按欧拉角存储。
  float ModelYawDegrees() const;

 private:
  void Clamp();
  Vec3 CameraForward() const;
  Vec3 CameraRight() const;
  Vec3 CameraUp() const;

  Quat CameraQuat() const { return camQ_; }
  Quat ModelQuat() const { return modelQ_; }

  // ★ 姿态缓存由两处刷新：每个改姿态的入口末尾都会走一次 Clamp()（Orbit /
  //   Zoom / Reset / FrameBounds 全都如此），切模式则走 SetDragMode() 自己刷。
  //   两处缺一，ActiveOrientation() 交出去的就是过期（或另一个模式的）四元数，
  //   而这类失效**不报错**：自检会安静地读到单位阵，日志里表现为
  //   pitchJump=[0.000..0.000] / `legV=0`，看起来像「旋转被夹死了」。
  //   所以新增任何改 dragMode_ / camQ_ / modelQ_ 的入口，都必须在这两个之一里。
  void RefreshCache() {
    camRotCache_ = camQ_;
    modelRotCache_ = modelQ_;
  }

  float target_[3] = {0.0f, 0.0f, 0.0f};
  // ★ 姿态各存**一颗**累积四元数，每步把屏幕轴的增量右乘进去。
  //   为什么不拆成 yawQ/pitchQ 分别存：那样必然有一根轴要挂在世界上，
  //   一旦画面被翻倒，「那根世界轴」在屏幕上就不再是竖直的（见文件头 ★★）。
  //   为什么不做「每帧四元数→欧拉角→四元数」：那不是恒等映射，每帧拆一次
  //   就丢一次信息（实测 40 次上下拖后等效 yaw 从 34.38° 漂到 -145.62°）。
  //   单颗累积既不会漂移，也不会出现 gimbal lock 或阈值。
  Quat camQ_ = Quat::FromYaw(0.6f);
  Quat modelQ_;
  float distance_ = 3.0f;
  // 模型包围球半径（bbox 对角线的一半）。MakeFitMatrix 把最长边归一化到 2，
  // 所以半径落在 [1, √3] 而不是恒为 1 —— 写死 1 会让细长模型被相机凑得太近。
  // 限位与 zNear 都以它为相对基准（换归一化方式时自动跟随）。
  float radius_ = 1.0f;
  // 视口宽高比，默认 1.6。app 每帧用真实的 3D 视口矩形调用 SetAspect 覆盖它。
  float aspect_ = 1.6f;
  CameraDragMode dragMode_ = CameraDragMode::SpinModel;
  // 姿态缓存：每次 Orbit/Reset/切模式后刷新，供 const 访问器返回引用。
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

// 把轴对齐包围盒的 8 个角点乘一个 4x4 矩阵，返回变换后的轴对齐包围盒。
//
// ★ 这是「归一化」这件事的**唯一出口**：MakeFitMatrix 会把 bbox 中心搬到原点、
//   最长边缩到 2，而相机必须框「变换之后」的盒子。
void TransformBounds(const float bmin[3], const float bmax[3], const float m[16],
                     float outMin[3], float outMax[3]);

}  // namespace av

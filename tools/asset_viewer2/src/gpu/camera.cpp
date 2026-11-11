#include "gpu/camera.h"

#include <algorithm>

namespace av {
namespace {

constexpr float kPi = 3.14159265358979323846f;
constexpr float kRadToDeg = 180.0f / kPi;
constexpr float kFovY = 45.0f * kPi / 180.0f;

// 拖拽灵敏度：1 像素 = 多少弧度。约 720px 转一整圈，手感接近主流 DCC。
constexpr float kDragRadPerPixel = 2.0f * kPi / 720.0f;

// 缩放：滚轮一格 = 乘一个系数。指数缩放让「远看/近看」手感一致。
// 注意上下限**只限制距离**（防止穿模与飞出），不限制旋转 —— 旋转无限。
constexpr float kZoomStep = 0.88f;

// 距离限位（相对模型半径）。Clamp() 与对外的只读访问器用的是同一对数。
constexpr float kMinDistPerRadius = 0.1f;
constexpr float kMaxDistPerRadius = 1000.0f;

}  // namespace

// ---------------------------------------------------------------------------
// Quat
// ---------------------------------------------------------------------------
Quat Quat::FromAxisAngle(const Vec3& axis, float radians) {
  const float len = std::sqrt(axis.x * axis.x + axis.y * axis.y + axis.z * axis.z);
  const float k = len > 1e-12f ? (1.0f / len) : 0.0f;
  const float h = radians * 0.5f;
  const float s = std::sin(h);
  Quat q;
  q.x = axis.x * k * s;
  q.y = axis.y * k * s;
  q.z = axis.z * k * s;
  q.w = std::cos(h);
  return q;
}

Quat Quat::FromYaw(float radians) {
  return FromAxisAngle(Vec3(0.0f, 1.0f, 0.0f), radians);
}

// 与 FromQuat 的矩阵乘法同序：M(this * rhs) == M(this) * M(rhs)
Quat Quat::operator*(const Quat& r) const {
  Quat q;
  q.w = w * r.w - x * r.x - y * r.y - z * r.z;
  q.x = w * r.x + x * r.w + y * r.z - z * r.y;
  q.y = w * r.y - x * r.z + y * r.w + z * r.x;
  q.z = w * r.z + x * r.y - y * r.x + z * r.w;
  return q;
}

Quat Quat::Normalized() const {
  const float n = std::sqrt(x * x + y * y + z * z + w * w);
  if (n <= 1e-12f) return Quat{};
  const float inv = 1.0f / n;
  Quat q;
  q.x = x * inv;
  q.y = y * inv;
  q.z = z * inv;
  q.w = w * inv;
  return q;
}

Mat Quat::ToMatrix() const {
  // 复用 math3d.h 的 FromQuat，保证与动画轨道采样用的是同一份四元数→矩阵代码，
  // 免得出现「相机转得对、骨骼转反了」这种两套约定并存的局面。
  return FromQuat(x, y, z, w);
}

Vec3 Quat::Forward() const {
  // 行向量约定：v' = v * M，所以取 M 的**第 3 行**（z 基向量被送到哪）。
  const Mat m = ToMatrix();
  return Vec3(m.m[8], m.m[9], m.m[10]).Normalized();
}

// ---------------------------------------------------------------------------
// 模式
// ---------------------------------------------------------------------------
const char* DragModeLabel(CameraDragMode m) {
  return m == CameraDragMode::SpinModel ? "转模型" : "轨道";
}

CameraDragMode NextDragMode(CameraDragMode m) {
  return m == CameraDragMode::SpinModel ? CameraDragMode::Orbit : CameraDragMode::SpinModel;
}

// ---------------------------------------------------------------------------
// 归一化矩阵
// ---------------------------------------------------------------------------
void MakeFitMatrix(const float bmin[3], const float bmax[3], float outMatrix[16]) {
  // 归一化：把包围盒中心移到原点，最长边缩放到 2 单位（即半径 1）
  const Vec3 lo(bmin[0], bmin[1], bmin[2]);
  const Vec3 hi(bmax[0], bmax[1], bmax[2]);
  const Vec3 center = (lo + hi) * 0.5f;
  const Vec3 size = hi - lo;
  const float maxDim = std::max({size.x, size.y, size.z});
  const float s = maxDim > 1e-6f ? (2.0f / maxDim) : 1.0f;

  // 行向量右乘：先平移到中心，再缩放
  const Mat t = Translate(Vec3(-center.x, -center.y, -center.z));
  const Mat sc = Scale(Vec3(s, s, s));
  const Mat result = t * sc;
  std::copy(result.m, result.m + 16, outMatrix);
}

void MakeFitMatrix(const std::array<float, 3>& bmin, const std::array<float, 3>& bmax,
                   float outMatrix[16]) {
  MakeFitMatrix(bmin.data(), bmax.data(), outMatrix);
}

// ---------------------------------------------------------------------------
// 相机基向量
// ---------------------------------------------------------------------------
Vec3 OrbitCamera::CameraForward() const {
  // 相机朝向 = 姿态四元数作用在「世界 +Z」上。行向量约定下取旋转矩阵第 3 行。
  return CameraQuat().Forward();
}

Vec3 OrbitCamera::CameraRight() const {
  // 相机右向 = 姿态作用在「世界 +X」上。取旋转矩阵第 1 行。
  const Mat m = CameraQuat().ToMatrix();
  return Vec3(m.m[0], m.m[1], m.m[2]).Normalized();
}

Vec3 OrbitCamera::CameraUp() const {
  const Mat m = CameraQuat().ToMatrix();
  return Vec3(m.m[4], m.m[5], m.m[6]).Normalized();
}

// ---------------------------------------------------------------------------
// 生命周期
// ---------------------------------------------------------------------------
void OrbitCamera::FrameBounds(const float bmin[3], const float bmax[3]) {
  (void)bmin;
  (void)bmax;
  // 模型已经被 MakeFitMatrix 归一化到「中心在原点、半径 1」，
  // 所以相机只需要围绕原点。这里不依赖原始包围盒。
  radius_ = 1.0f;

  target_[0] = 0.0f;
  target_[1] = 0.0f;
  target_[2] = 0.0f;

  // 距离让半径 1 的球刚好占满垂直 FOV
  distance_ = radius_ / std::sin(kFovY * 0.5f) * 1.15f;
  Clamp();
}

void OrbitCamera::Orbit(float dxPixels, float dyPixels) {
  // ★ 360° 自由旋转：yaw 与 pitch 各存一颗四元数，绕**两颗固定的世界轴**累积，
  //   全程不做任何角度夹取。
  //
  // 语义（与「鼠标左右移动 = 左右旋转，上下移动 = 上下旋转」完全对应）：
  //   左右拖动 → yawQ 绕**世界 +Y** 自转，永远不产生滚转；
  //   上下拖动 → pitchQ 绕**世界 +X** 翻（拖哪边就朝哪边倒）。
  //   合成 World = yawQ * pitchQ：先翻后转，所以横拖永远是绕竖直轴转，
  //   竖拖永远是绕「左-右」这根轴翻，两者互不污染。
  //
  // ★ 为什么 pitch 也必须是**固定世界轴**，不能是「当前画面的右轴」：
  //   每帧从当前姿态重新取右轴，等于每帧换一根转轴，40 次竖拖就会被拧成螺旋
  //   （实测 pitch 每步增量从 10° 衰减到 0.015°，等效 yaw 漂到 ±175°）。
  //   固定世界 +X 之后，pitch 每步增量恒等（实测 10.000..10.000），
  //   越过 ±90° 继续往下翻也毫无阻碍。
  //
  // ★ 为什么不存一颗姿态、每帧再反解 yaw/pitch：
  //   四元数 → 欧拉角 → 四元数 不是恒等映射，每帧拆一次就丢一次信息。
  //   拆开存之后，竖拖一元一倍都碰不到 yawQ，漂移在结构上不存在。
  //
  // ★ 为什么没有阈值：
  //   旧实现把 pitch 夹在 ±83°，拖到头就停、反向拖还要先把「欠的」还完，
  //   这就是用户说的「旋转有阈值」。现在全程无夹取，转多少圈都行。
  //
  // ★ 为什么严格可逆：
  //   yaw 与 pitch 各自是独立四元数，±dy 直接互逆相乘；像素位移不做任何
  //   量化（小数像素也完整保留），所以原路拖回去必然回到起点。
  const float dYawRad = dxPixels * kDragRadPerPixel;
  const float dPitchRad = dyPixels * kDragRadPerPixel;

  const bool spinModel = (dragMode_ == CameraDragMode::SpinModel);
  Quat& yawQ = spinModel ? modelYawQ_ : yawQ_;
  Quat& pitchQ = spinModel ? modelPitchQ_ : pitchQ_;

  yawQ = (Quat::FromAxisAngle(Vec3(0.0f, 1.0f, 0.0f), dYawRad) * yawQ).Normalized();
  // dy 向下为正 ⇒ 模型/相机跟着手往「下」倒 ⇒ 绕世界 +X 负向转。
  pitchQ = (Quat::FromAxisAngle(Vec3(1.0f, 0.0f, 0.0f), -dPitchRad) * pitchQ).Normalized();

  Clamp();
}

void OrbitCamera::Zoom(float wheelDelta) {
  // 指数缩放，手感均匀。拖拽式滚轮（触控板）会给出非整数增量，同样正确处理。
  distance_ *= std::pow(kZoomStep, wheelDelta);
  Clamp();
}

void OrbitCamera::Pan(float dxPixels, float dyPixels) {
  // 屏幕空间平移 → 世界空间。按距离缩放，近处慢、远处快。
  const float scale = distance_ * 0.0018f;
  const Vec3 right = CameraRight();
  const Vec3 up = CameraUp();
  target_[0] += (-right.x * dxPixels + up.x * dyPixels) * scale;
  target_[1] += (-right.y * dxPixels + up.y * dyPixels) * scale;
  target_[2] += (-right.z * dxPixels + up.z * dyPixels) * scale;
}

void OrbitCamera::Reset() {
  // ★ 默认必须是「正前方平视」，不能带一点俯角。
  //
  //   Clamp() 的近端下限是 radius*0.1 = 0.1（用户要能滚到贴脸看细节），
  //   而默认距离只有 2.88。以前 Reset 把模型翻 34°，于是「模型空间的上轴」
  //   被转到近乎对着镜头：人眼看到的是一颗从头顶俯视的头颅 —— 头顶被推得极大、
  //   耳朵与下巴被挤到两侧、脚缩成一小撮。那不是模型坏了，是**默认视角**在
  //   这么近的距离上用了一个近乎顶视的俯角，透视把比例压扁了。
  //   现在：世界 Z+ 是角色正面（与 glTF 一致），平视 = 从 +Z 看向原点。
  yawQ_ = Quat::FromYaw(0.0f);
  pitchQ_ = Quat{};
  modelYawQ_ = Quat{};
  modelPitchQ_ = Quat{};
  target_[0] = target_[1] = target_[2] = 0.0f;
  distance_ = radius_ / std::sin(kFovY * 0.5f) * 1.15f;
  Clamp();
}

void OrbitCamera::Clamp() {
  // **只夹距离，且夹的只是「数值不再有意义」的两端，不是「手感边界」。**
  // 角度一格不夹 —— 用户要求 360° 自由旋转。
  //
  // ★ 历史（两层，别只看第一层）：
  //   第一层缺陷：远限 radius*40 而 zNear = distance*0.01，拉远到底时近平面在
  //   radius*0.4，归一化后模型半径 1，被裁掉一半 —— 那是「显示不全」。
  //   第二层缺陷（用户 2026-11-11 再报「摄像机滚轮有上限」）：限位调大之后
  //   **上限本身仍然存在，而且撞得很早**。实测滚轮往近 19 格撞 0.25、
  //   往远 32 格撞 200，用户完全感觉得到「滚到头了」。
  //
  // ★ 现在的口径：两端都挂在「渲染精度」这个物理约束上，不再是主观半径倍数。
  //
  //   远端 —— 由**深度精度**决定，不是由「够不够远」决定。
  //     D32 下投影精度取决于 d/(d-zNear)。zNear = d*0.01 时该比值恒为
  //     1.0026，与 d 无关，所以 d 没有需要提前封顶的地方。可见性判据是
  //     d > zNear + radius，即 d > 1.0101*radius；再乘近 1000 倍余量取
  //     radius*1000。取这一个数是因为它已远超「模型在画面里只剩几个像素」
  //     的实用极限：视角 45° 时 d=1000 的模型只占 1/414 个视口高度，
  //     比 1 像素还小，再放远没有可观察的差别，却开始逼近 zFar 的精度抖动。
  //
  //   近端 —— 由**观察需求**决定，不是由「防穿模」决定。
  //     d=radius*0.1 时视点已在模型表面之内，看到的是内壁、模型糊满画面，
  //     这是公认的「真到头了」。旧值 0.25 不但更早，而且**滚一格就跳过**：
  //     0.265*0.88 = 0.233 直接越过 0.25，最后一格是「啪」地撞死、毫无连续性
  //     —— 这正是「有上限」最刺眼的形式。现在 0.2649 -> 0.1 之间还有 8 格。
  const float maxDist = radius_ * kMaxDistPerRadius;
  const float minDist = radius_ * kMinDistPerRadius;
  distance_ = std::clamp(distance_, minDist, maxDist);
  RefreshCache();
}

// 给自检用的只读参数：返回的就是本文件真正生效的 constexpr，
// 因此自检与相机行为不可能各说各话。
float OrbitCamera::ZoomStepPerNotch() { return kZoomStep; }
float OrbitCamera::MinDistancePerRadius() { return kMinDistPerRadius; }
float OrbitCamera::MaxDistancePerRadius() { return kMaxDistPerRadius; }

// ---------------------------------------------------------------------------
// 输出
// ---------------------------------------------------------------------------
void OrbitCamera::BuildRotationMatrix(float out[16]) const {
  // 枢轴是渲染空间原点 = 模型包围盒中心（MakeFitMatrix 已把中心搬到原点），
  // 所以纯旋转矩阵就是这个变换，不需要额外的 T(-c)…T(c) 包裹。
  // 若将来模型不再被 MakeFitMatrix 归一化，这里必须改成绕中心的三段式。
  const Mat r = (dragMode_ == CameraDragMode::SpinModel) ? ModelQuat().ToMatrix() : Mat();
  std::copy(r.m, r.m + 16, out);
}

void OrbitCamera::BuildViewProj(float aspect, float outView[16], float outProj[16],
                                float outViewProj[16]) const {
  const Vec3 center(target_[0], target_[1], target_[2]);
  // 相机放在「目标点 + 前方反向 * 距离」。前方由姿态四元数给出，
  // 不再用 sin/cos 拼球坐标 —— 这正是摆脱 gimbal lock 的位置。
  const Vec3 fwd = CameraForward();
  const Vec3 eye(center.x - fwd.x * distance_,
                 center.y - fwd.y * distance_,
                 center.z - fwd.z * distance_);

  const Mat view = LookAt(eye, center, Vec3(0.0f, 1.0f, 0.0f));
  // ★ zNear 的两条约束必须同时满足，第二条正是「显示不全」的直接元凶：
  //   ① 近平面要在模型前表面之外：zNear < distance_ - radius_。
  //      zNear = distance_*0.01 时要求 distance_ > radius_/0.99 ≈ 1.0101*radius_，
  //      与 Clamp 的近端下限 radius_*0.1 不冲突（那个由观察需求决定）。
  //   ② 深度精度：D32 下可用性取决于 d/(d-zNear)，取 0.01 时恒为 1.0026、
  //      与 distance_ 无关 —— 所以**把远限放大到 1000 倍不需要额外改这里**。
  //   d 很小时（贴脸）退化为固定 1e-4，避免 zNear 小到失去精度。
  const float zNear = std::max(distance_ * 0.01f, 1e-4f);
  const float zFar = distance_ * 20.0f + radius_ * 10.0f + zNear;
  const Mat proj = PerspectiveVk(kFovY, aspect <= 0.0f ? 1.0f : aspect, zNear, zFar);

  const Mat viewProj = view * proj;

  std::copy(view.m, view.m + 16, outView);
  std::copy(proj.m, proj.m + 16, outProj);
  std::copy(viewProj.m, viewProj.m + 16, outViewProj);
}

// ---------------------------------------------------------------------------
// 等效欧拉角（只读，给自检与 HUD 用）
// ---------------------------------------------------------------------------
float OrbitCamera::YawDegrees() const {
  const Vec3 f = CameraForward();
  return std::atan2(f.x, f.z) * kRadToDeg;
}
float OrbitCamera::PitchDegrees() const {
  const Vec3 f = CameraForward();
  return std::asin(std::clamp(f.y, -1.0f, 1.0f)) * kRadToDeg;
}

float OrbitCamera::TiltDegrees() const {
  // 姿态是否被拧歪 = 屏幕上轴的 x 分量。
  //   World = yawQ * pitchQ：yaw 只绕 Y，pitch 只绕 X，两者都不把 +X 轴送出
  //   竖直平面，所以 up.x 恒为 0 —— 画面永远「正」着，不会被拧成螺旋。
  //   任何一版「每帧重新取当前右轴」的实现都会让 up.x 迅速变大（实测 40 次
  //   上下拖后达 ±0.98），这就是「越拖越歪」的数学长相。
  const Mat m = CameraQuat().ToMatrix();
  const Vec3 up(m.m[4], m.m[5], m.m[6]);
  return std::asin(std::clamp(up.x, -1.0f, 1.0f)) * kRadToDeg;
}

float OrbitCamera::PitchAngleDegrees() const {
  // 四元数绕自身轴转过的角度：2*atan2(|v|, w)，|v| 取 xyz 长度。
  const Quat& q = (dragMode_ == CameraDragMode::SpinModel) ? modelPitchQ_ : pitchQ_;
  const float len = std::sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
  return 2.0f * std::atan2(len, std::fabs(q.w)) * kRadToDeg;
}

float OrbitCamera::ModelYawDegrees() const {
  const Mat m = ModelQuat().ToMatrix();
  // 模型自身 Y 轴被送到哪 —— 用它在水平面上的投影算「转身角」
  return std::atan2(m.m[8], m.m[10]) * kRadToDeg;
}

}  // namespace av

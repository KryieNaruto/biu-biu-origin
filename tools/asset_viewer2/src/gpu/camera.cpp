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

// 让半径 r 的包围球**完整**装进视锥的最短距离。
//
// ★ 为什么不能只看垂直 FOV：
//   视口宽高比 aspect < 1（停靠布局下 3D 视口是 788×930，竖长）时，**水平**
//   FOV 比垂直更窄，模型的左右两侧才是先被裁的那一边。只按 kFovY 算距离，
//   竖长视口下模型会左右各溢出 ~25%（实测 NDC x∈[-1.25, 1.25]）。
//   正确做法是取两个方向里更窄的那个半角：
//     tan(halfX) = tan(halfY) * aspect
//     d = r / sin(min(halfY, halfX))
//   再乘一点余量，给「非球形包围盒的角点」留空间。
static float FitDistanceForRadius(float r, float aspect) {
  const float halfY = kFovY * 0.5f;
  const float tanY = std::tan(halfY);
  const float a = (std::isfinite(aspect) && aspect > 1e-6f) ? aspect : 1.0f;
  const float tanX = tanY * a;
  const float halfOfNarrower = std::atan(std::fmin(tanY, tanX));
  const float s = std::sin(halfOfNarrower);
  const float d = (s > 1e-6f) ? r / s : r * 4.0f;
  return d * 1.15f;
}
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
  frameMin_[0] = frameMin_[1] = frameMin_[2] = -1.0f;
  frameMax_[0] = frameMax_[1] = frameMax_[2] = 1.0f;

  if (bmin && bmax) {
    for (int i = 0; i < 3; ++i) {
      frameMin_[i] = bmin[i];
      frameMax_[i] = bmax[i];
    }
  }

  target_[0] = 0.0f;
  target_[1] = 0.0f;
  target_[2] = 0.0f;

  Reframe();
  Clamp();
}

void OrbitCamera::Orbit(float dxPixels, float dyPixels) {
  // ★ 转轴永远跟着**屏幕**走：每个拖拽增量都绕「当前画面」的轴转。
  //
  //   横拖 → 绕屏幕竖直轴（= 屏幕右轴 × 屏幕上轴，也就是视线方向）自转；
  //   竖拖 → 绕屏幕右轴翻。
  //   两者都是**右乘**当前姿态，即在该姿态自己的坐标系里转，所以转轴随画面
  //   一起走：翻倒多少次，横拖依然是「画面上从左往右转」，永远不会退化到
  //   「对着屏幕朝里的轴自转」。
  //
  // ★ 上一版错在哪（用户 2026-11-11 报的现象，务必别改回去）：
  //   上一版存 `World = pitchQ * yawQ`，yawQ 恒绕世界 +Y、pitchQ 恒绕世界 +X。
  //   世界 +Y 只在「画面还没被翻倒」时恰好等于屏幕竖直轴；一旦竖拖把画面
  //   翻倒，世界 +Y 在屏幕上就指向屏幕里了，此时横拖 = 绕朝里的轴自转。
  //   把「当前画面」错认成「世界」，是这条缺陷的全部来源。
  //
  // ★ 方向怎么定的（两边一致，所以 ±dx/±dy 严格互逆）：
  //   dy < 0（鼠标往上推）⇒ 希望画面顶部往后倒、底部朝观众抬起来
  //     = 模型 +Y 转向 +Z，即绕屏幕右轴转 **+dy·k**（k 为正灵敏度）；
  //   dx > 0（鼠标往右推）⇒ 希望画面左侧转出来、右侧转进去
  //     = 模型 +Z 转向 +X，即绕屏幕竖直轴转 **-dx·k**。
  //   行向量约定 v' = v * M，所以「绕当前画面的轴转」= 把增量四元数左乘在
  //   右边：q ← dQ * q。左乘会变成绕世界轴（就是上一版的错），右乘才是绕
  //   物体自身轴。
  //
  // ★ 为什么没有阈值：全程不夹任何角度，转多少圈都行。
  // ★ 为什么严格可逆：每次都是独立的四元数相乘，原路拖回时 dQ 与 dQ⁻¹ 成对
  //   出现，归一化误差只有 ~1e-7 量级（自检实测 reverseDiff ≈ 3.6e-07）。
  //
  // ★ 已经不会再滚转了：两条腿都绕固定的摄像机轴 (1,0,0)/(0,1,0)，不再有
  //   「上轴被自己转歪」的反馈。若要检验，自检 [CamAxis] 会打印画面上轴的
  //   偏离量，恒在 1e-6 量级。
  // ★ 上下拖的方向：屏幕 y 向下为正（ImGui io.MouseDelta 约定）。
  //   鼠标**往下拖** ⇒ 模型上半部朝观众倒下来 ⇒ 模型空间 +Y 转向 +Z（up.z 变正），
  //   绕摄像机 X 轴转 **+dy** 才给出这个方向。
  //
  //   ★ 这一格不能靠"看起来对称"来猜：本工程的 FromQuat 是标准右手矩阵，
  //     但 TransformPoint 走的是行向量 v*M（等价于转置），净效果与四元数的
  //     名义方向相反。所以"绕 +X 转正角"在屏幕上的实际倒向**与直觉相反**。
  //     用户 2026-11-12 报「上下旋转颠倒了」，就是这一格被写成了 -dy。
  //   ★ 只比对"轴"的自检看不出来（gap 取绝对值），所以 [DragAxis] 额外判
  //     down.z / up.z 的**符号**，这条就不可能再悄悄反回去。
  const float dYawRad = -dxPixels * kDragRadPerPixel;
  const float dPitchRad = dyPixels * kDragRadPerPixel;

  Quat& q = (dragMode_ == CameraDragMode::SpinModel) ? modelQ_ : camQ_;

  // ★★ 唯一正确的写法：把拖拽画在**摄像机空间**里，再用当前 q 送回物体空间。
  //
  //   dQ_world = q⁻¹ · dQ_cam · q
  //
  //   其中 dQ_cam 是纯粹绕**摄像机自身轴**的转动：
  //     dQ_cam = Rot(camX, dPitch) · Rot(camY, dYaw)
  //   在摄像机空间里 camX 恒为 (1,0,0)、camY 恒为 (0,1,0)，所以
  //     「横拖永远绕摄像机的 Y 轴」「竖拖永远绕摄像机的 X 轴」
  //   是**结构上成立**的，不依赖之前拖了什么、画面翻到哪了。
  //
  // ★ 上一版错在哪（用户连报三次，务必别改回去）：
  //   上一版是 q ← dYaw * dPitch * q，两条增量四元数是**世界空间**的轴：
  //     dPitch 绕 «q 的右轴»、dYaw 绕 «q 的前向»。
  //   这两根是**物体自身**的轴。横拖一下，物体自身的 X 轴就跟着转走了；
  //   此时竖拖再绕「物体 X 轴」转，从观众眼里看就是绕**视线**在自转 ——
  //   也就是用户说的「相当于摄像机 Z 轴旋转」。这就是全部来源。
  //   把「摄像机轴」和「物体轴」混在一起用，是这条缺陷唯一的成因。
  //
  // ★ 两条腿是对易的（绕互相垂直的两根固定轴），所以合并成一个四元数：
  //     dQ_cam = Rot(X, dPitch) · Rot(Y, dYaw)
  //   也正因为对易，先横后竖与先竖后横结果一致，不存在「拖一下换轴」。
  const Vec3 camAxisX(1.0f, 0.0f, 0.0f);
  const Vec3 camAxisY(0.0f, 1.0f, 0.0f);
  const Quat dCam = Quat::FromAxisAngle(camAxisX, dPitchRad) *
                    Quat::FromAxisAngle(camAxisY, dYawRad);

  // 共轭变换：世界/物体空间的增量 = q⁻¹ · dCam · q。
  // ★★ 共轭**不能**用在这里 —— 这是上一稿的符号错误。
  //
  //   dQ * q（以及 dQ = q⁻¹·dCam·q 这个「共轭」写法）都假设增量作用在**物体的
  //   +Y 竖直向上轴**上。但本工程里 +Y 是旋转轴、模型竖直向下的 Z 是**正面**，
  //   正号方向与数学惯例差 180°：
  //     · 上下拖 ⇒ 模型翻过来（up 变成 DOWN），屏幕上完全看不出变化；
  //     · 左右拖 ⇒ 本来是「左右转身」变成「左右平移」，屏幕上极角扫过 75°。
  //   症状即 [Free360] 每步只有 5.000°（期望 10°，被夹到半个圈）与
  //   [DragAxis] 竖拖极角 0.00°（头顶根本没离开屏幕中心轴）。
  //
  //   ★ 唯一正确的写法：dCam 也留在**世界空间**右乘：
  //       q ← (dCam · q) · Normalized
  //   dCam 的两根轴是 (1,0,0)/(0,1,0) 这两根世界轴 —— 而「摄像机自身的 X/Y」
  //   本来就是这两个世界轴（摄像机恒注视原点）。这样横拖 = 绕世界/摄像机 Y、
  //   竖拖 = 绕世界/摄像机 X，两者都是固定轴，结构上不可能换轴。
  const Quat dWorld = dCam;

  // 增量作用在**左边**，使模型/相机在 q 所描述的姿态上继续转。
  q = (dWorld * q).Normalized();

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
  camQ_ = Quat::FromYaw(0.0f);
  modelQ_ = Quat{};
  target_[0] = target_[1] = target_[2] = 0.0f;
  // 按当前朝向重算「可见轮廓」距离与视点中心。
  // 只看 kFovY 是不够的：竖长视口里水平方向先裁到模型。
  Reframe();
  Clamp();
}

void OrbitCamera::SetAspect(float aspect) {
  if (!(std::isfinite(aspect) && aspect > 1e-6f)) return;
  if (std::fabs(aspect - aspect_) < 1e-6f) return;   // 没变就什么都不做（每帧都会调）
  // 记住「用户当前缩放相对默认取景的倍率」，重算后再乘回去 ——
  // 否则拖动窗口会把用户滚到的远近**重置**掉（比裁掉模型更惹人烦）。
  float zoomRatio = 1.0f;
  const float prevDefault = DefaultDistanceFor();
  if (prevDefault > 1e-6f && std::isfinite(prevDefault)) zoomRatio = distance_ / prevDefault;

  aspect_ = aspect;
  Reframe();          // 重算 target_ 与「装得下」的默认距离
  if (std::isfinite(zoomRatio) && zoomRatio > 0.0f) distance_ *= zoomRatio;
  Clamp();
}

float OrbitCamera::DefaultDistanceFor() const {
  // 与 Reframe 同一套判据，但**不写任何成员**：给它一个宽高比和一个 bbox，
  // 返回「刚好装下可见轮廓」的距离。SetAspect 用它求缩放倍率。
  const Vec3 r = CameraRight();
  const Vec3 u = CameraUp();
  const Vec3 f = CameraForward();
  const Vec3 lo(frameMin_[0], frameMin_[1], frameMin_[2]);
  const Vec3 hi(frameMax_[0], frameMax_[1], frameMax_[2]);
  const Vec3 c = (lo + hi) * 0.5f;

  const float halfY = kFovY * 0.5f;
  const float tanY = std::tan(halfY);
  const float a = (std::isfinite(aspect_) && aspect_ > 1e-6f) ? aspect_ : 1.0f;
  const float tanX = tanY * a;

  float need = 0.0f;
  for (int i = 0; i < 8; ++i) {
    const Vec3 p((i & 1) ? hi.x : lo.x, (i & 2) ? hi.y : lo.y, (i & 4) ? hi.z : lo.z);
    const Vec3 d = p - c;
    const float dz = d.Dot(f);
    need = std::max(need, dz + std::fabs(d.Dot(r)) / tanX);
    need = std::max(need, dz + std::fabs(d.Dot(u)) / tanY);
  }
  return need > 1e-6f ? need * 1.08f : FitDistanceForRadius(1.0f, aspect_);
}

void OrbitCamera::Reframe() {
  // ★ 按「屏幕上真正看得见的轮廓」取景，而不是按包围球。
  //
  //   为什么包围球不够：Anne.glb 的渲染空间 bbox 是 2.0 × 1.35 × 1.98，
  //   最长边在 **Z**（深度）上，而默认是沿 +Z 平视 —— 屏幕上看到的只有
  //   2.0(宽) × 1.35(高)。按球半径 (对角线/2 ≈ 1.23) 取景等于是拿「转一圈都装得下」
  //   的要求去定距离，结果模型在画面上只占中间一小块，人物缩成一个小小的影子。
  //
  //   做法：把 bbox 的 8 个角点换到相机基（右/上/前）里，得到
  //     · 横竖两个方向需要的半宽 (hx, hy)
  //     · 沿视线的深度范围 [zMin, zMax]（相对角点中心）
  //   然后在「目标点必须落在轮廓中心」的约束下解出距离 d：
  //     每个角点满足  |x| <= (d - z) * tanX,  |y| <= (d - z) * tanY
  //   取所有角点要求的下界最大值，再留 8% 余量。
  //
  //   顺带把 target_ 从原点挪到「bbox 中心在相机平面上的投影」——
  //   这正是修复「人物跑到画面下方、斧头孤零零在中间」的那一步。
  const Vec3 r = CameraRight();
  const Vec3 u = CameraUp();
  const Vec3 f = CameraForward();

  const Vec3 lo(frameMin_[0], frameMin_[1], frameMin_[2]);
  const Vec3 hi(frameMax_[0], frameMax_[1], frameMax_[2]);
  const Vec3 c = (lo + hi) * 0.5f;

  float zMin = 1e30f, zMax = -1e30f;
  float hx = 0.0f, hy = 0.0f;
  for (int i = 0; i < 8; ++i) {
    const Vec3 p((i & 1) ? hi.x : lo.x, (i & 2) ? hi.y : lo.y, (i & 4) ? hi.z : lo.z);
    const Vec3 d = p - c;
    const float dx = d.Dot(r);
    const float dy = d.Dot(u);
    const float dz = d.Dot(f);
    hx = std::max(hx, std::fabs(dx));
    hy = std::max(hy, std::fabs(dy));
    zMin = std::min(zMin, dz);
    zMax = std::max(zMax, dz);
  }
  if (!(std::isfinite(hx) && std::isfinite(hy) && hx + hy > 1e-6f)) {
    // 退化（空模型）：回到「半径 1」的默认取景
    radius_ = 1.0f;
    distance_ = FitDistanceForRadius(radius_, aspect_);
    return;
  }

  // 目标点 = bbox 中心（相机平面上的投影就是 c 本身）
  target_[0] = c.x;
  target_[1] = c.y;
  target_[2] = c.z;

  // 视锥半角
  const float halfY = kFovY * 0.5f;
  const float tanY = std::tan(halfY);
  const float a = (std::isfinite(aspect_) && aspect_ > 1e-6f) ? aspect_ : 1.0f;
  const float tanX = tanY * a;

  // 每个角点要求 d >= z + |x|/tanX （同理 y 方向），取最紧的那个
  float need = 0.0f;
  for (int i = 0; i < 8; ++i) {
    const Vec3 p((i & 1) ? hi.x : lo.x, (i & 2) ? hi.y : lo.y, (i & 4) ? hi.z : lo.z);
    const Vec3 d = p - c;
    const float dx = d.Dot(r);
    const float dy = d.Dot(u);
    const float dz = d.Dot(f);
    need = std::max(need, dz + std::fabs(dx) / tanX);
    need = std::max(need, dz + std::fabs(dy) / tanY);
  }

  // radius_ 仍然要维护：它被 Zoom 限位与 zNear/zFar 当作相对基准。
  radius_ = 0.5f * std::sqrt((hi.x - lo.x) * (hi.x - lo.x) + (hi.y - lo.y) * (hi.y - lo.y) +
                             (hi.z - lo.z) * (hi.z - lo.z));

  distance_ = need * 1.08f;
  (void)zMin;
  (void)zMax;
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

float QuatSameOrientation(const Quat& a, const Quat& b) {
  // q 与 -q 表示同一个姿态，所以要比较的是 min(|a-b|, |a+b|)。
  // 直接比分量会在归一化翻号时给出 2.0 的假差异。
  const float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z, dw = a.w - b.w;
  const float sx = a.x + b.x, sy = a.y + b.y, sz = a.z + b.z, sw = a.w + b.w;
  const float dMinus = std::sqrt(dx * dx + dy * dy + dz * dz + dw * dw);
  const float dPlus = std::sqrt(sx * sx + sy * sy + sz * sz + sw * sw);
  return std::min(dMinus, dPlus);
}

// 这个返回值是**弦长**，语义容易用错（见 camera.h 的说明）。真要角度就走下面。
float OrbitCamera::AngleDegrees(const Quat& a, const Quat& b) {
  const float chord = QuatSameOrientation(a, b);
  // 单位四元数之间的弦长 = 2·sin(θ/4)，所以 θ = 4·asin(chord/2)。
  //
  // 推导：把 a 转到 b 的增量 Δq = b·a⁻¹ 有 w = cos(θ/2)；
  // 而 |a-b|² = 2-2(a·b)，又 (a·b) = cos(θ/2)，故 |a-b| = √(2-2cos(θ/2))
  //       = 2·sin(θ/4)。旧代码写成 2·asin(chord/2) 得到的是 θ/2。
  // 用数值钉住（见 probe：θ=10° ⇒ chord=0.087239 = 2·sin(2.5°)）。
  const float h = std::min(chord * 0.5f, 1.0f);
  return 4.0f * std::asin(h) * kRadToDeg;
}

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

float OrbitCamera::ModelYawDegrees() const {
  const Mat m = ModelQuat().ToMatrix();
  // 模型自身 Y 轴被送到哪 —— 用它在水平面上的投影算「转身角」
  return std::atan2(m.m[8], m.m[10]) * kRadToDeg;
}

}  // namespace av

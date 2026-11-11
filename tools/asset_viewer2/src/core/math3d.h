// 最小数学库 —— 只含渲染必需的部分，不引 glm（避免又一个三方依赖）。
// 约定（全工程统一，不得混用）：
//   * 行主序 4x4：m[row*4 + col]
//   * 行向量右乘：v' = v * M
//   * 右手系，Y 向上
//   * 上传给 GLSL 前用 ToColumnMajor 转置（GLSL mat4 是列主序）
#pragma once

#include <cmath>
#include <cstring>

namespace av {

struct Vec3 {
  float x = 0, y = 0, z = 0;
  Vec3() = default;
  Vec3(float a, float b, float c) : x(a), y(b), z(c) {}
  Vec3 operator+(const Vec3& o) const { return {x + o.x, y + o.y, z + o.z}; }
  Vec3 operator-(const Vec3& o) const { return {x - o.x, y - o.y, z - o.z}; }
  Vec3 operator*(float s) const { return {x * s, y * s, z * s}; }
  Vec3& operator+=(const Vec3& o) { x += o.x; y += o.y; z += o.z; return *this; }
  Vec3& operator-=(const Vec3& o) { x -= o.x; y -= o.y; z -= o.z; return *this; }
  float Dot(const Vec3& o) const { return x * o.x + y * o.y + z * o.z; }
  Vec3 Cross(const Vec3& o) const {
    return {y * o.z - z * o.y, z * o.x - x * o.z, x * o.y - y * o.x};
  }
  float Length() const { return std::sqrt(x * x + y * y + z * z); }
  Vec3 Normalized() const {
    float l = Length();
    return l > 1e-8f ? Vec3{x / l, y / l, z / l} : Vec3{0, 0, 0};
  }
};

inline Vec3 Min(const Vec3& a, const Vec3& b) {
  return {a.x < b.x ? a.x : b.x, a.y < b.y ? a.y : b.y, a.z < b.z ? a.z : b.z};
}
inline Vec3 Max(const Vec3& a, const Vec3& b) {
  return {a.x > b.x ? a.x : b.x, a.y > b.y ? a.y : b.y, a.z > b.z ? a.z : b.z};
}

// 行主序 4x4。m[row*4 + col]。
struct Mat {
  float m[16];

  Mat() {
    std::memset(m, 0, sizeof(m));
    m[0] = m[5] = m[10] = m[15] = 1.0f;
  }
  static Mat Identity() { return Mat(); }

  // A * B（行主序右乘语义：v' = v * (A*B) = (v*A)*B）
  Mat operator*(const Mat& o) const {
    Mat r;
    for (int i = 0; i < 4; ++i) {
      for (int j = 0; j < 4; ++j) {
        float s = 0;
        for (int k = 0; k < 4; ++k) s += m[i * 4 + k] * o.m[k * 4 + j];
        r.m[i * 4 + j] = s;
      }
    }
    return r;
  }

  // 行向量变换：v' = [x y z 1] * M
  Vec3 TransformPoint(const Vec3& v) const {
    return {v.x * m[0] + v.y * m[4] + v.z * m[8] + m[12],
            v.x * m[1] + v.y * m[5] + v.z * m[9] + m[13],
            v.x * m[2] + v.y * m[6] + v.z * m[10] + m[14]};
  }

  // 列主序输出（GLSL mat4 期望列主序）
  void ToColumnMajor(float out[16]) const {
    for (int r = 0; r < 4; ++r)
      for (int c = 0; c < 4; ++c) out[c * 4 + r] = m[r * 4 + c];
  }
};

inline Mat Translate(const Vec3& t) {
  Mat r;
  r.m[12] = t.x; r.m[13] = t.y; r.m[14] = t.z;
  return r;
}

inline Mat Scale(const Vec3& s) {
  Mat r;
  r.m[0] = s.x; r.m[5] = s.y; r.m[10] = s.z;
  return r;
}

// 四元数 → 旋转矩阵（行主序，右乘）
inline Mat FromQuat(float x, float y, float z, float w) {
  Mat r;
  float xx = x * x, yy = y * y, zz = z * z;
  float xy = x * y, xz = x * z, yz = y * z;
  float wx = w * x, wy = w * y, wz = w * z;
  r.m[0] = 1 - 2 * (yy + zz); r.m[1] = 2 * (xy + wz);      r.m[2] = 2 * (xz - wy);      r.m[3] = 0;
  r.m[4] = 2 * (xy - wz);     r.m[5] = 1 - 2 * (xx + zz);  r.m[6] = 2 * (yz + wx);      r.m[7] = 0;
  r.m[8] = 2 * (xz + wy);     r.m[9] = 2 * (yz - wx);      r.m[10] = 1 - 2 * (xx + yy); r.m[11] = 0;
  r.m[12] = 0; r.m[13] = 0; r.m[14] = 0; r.m[15] = 1;
  return r;
}

inline void FromFloat16(const float* src, Mat& out) { std::memcpy(out.m, src, sizeof(out.m)); }
inline void ToFloat16(const Mat& in, float* dst) { std::memcpy(dst, in.m, sizeof(in.m)); }

// ---------------------------------------------------------------------------
// 投影 / 视图 —— 行主序、行向量右乘
// ---------------------------------------------------------------------------

// 透视投影（Vulkan 约定：NDC z ∈ [0,1]，Y 向下）
// 行向量约定 v' = [x y z 1] * M，其中 m[row*4+col]：
//   x_clip = x * (f/aspect)                              → m[0]
//   y_clip = -y * f                                      → m[5]
//   z_clip = z * zf/(zn-zf) + 1 * (zf*zn)/(zn-zf)        → m[10], m[14]
//   w_clip = z                                           → m[11]（第 2 行第 3 列）
// 除以 w 后 z_ndc ∈ [0,1]、y_ndc 向下，正好匹配 Vulkan 视口。
inline Mat PerspectiveVk(float fovYRadians, float aspect, float zNear, float zFar) {
  float f = 1.0f / std::tan(fovYRadians * 0.5f);
  Mat r;
  std::memset(r.m, 0, sizeof(r.m));
  r.m[0] = f / aspect;
  r.m[5] = -f;
  r.m[10] = zFar / (zNear - zFar);
  r.m[11] = -1.0f;   // w_clip = -z：LookAt 后场景在相机 -z，必须取负才是正的 w
  r.m[14] = (zFar * zNear) / (zNear - zFar);
  return r;
}

// 视图矩阵（行向量约定）：把世界坐标变到相机坐标
// 相机坐标系：+x 右，+y 上，+z 指向相机背后（即 -z 是视线方向）
inline Mat LookAt(const Vec3& eye, const Vec3& center, const Vec3& up) {
  Vec3 f = (center - eye).Normalized();   // 前向（视线）
  // 右向必须是 up × f，不能写成 f × up —— 右手系下二者符号相反。
  // 写反了不会报错，但相机会**镜像**：左右拖动时看到的是绕竖直轴反向旋转，
  // 视觉上表现得像「左右拖动变成绕 Z 轴转」，实则是水平角的正负整体翻转。
  Vec3 s = up.Cross(f).Normalized();      // 右向
  Vec3 u = f.Cross(s);                    // 上向
  Mat r;
  // 行向量右乘：v_cam = v_world * M
  r.m[0] = s.x;  r.m[1] = u.x;  r.m[2] = -f.x;  r.m[3] = 0;
  r.m[4] = s.y;  r.m[5] = u.y;  r.m[6] = -f.y;  r.m[7] = 0;
  r.m[8] = s.z;  r.m[9] = u.z;  r.m[10] = -f.z; r.m[11] = 0;
  r.m[12] = -s.Dot(eye);
  r.m[13] = -u.Dot(eye);
  r.m[14] = f.Dot(eye);
  r.m[15] = 1;
  return r;
}

}  // namespace av

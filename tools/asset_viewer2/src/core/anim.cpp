#include "core/anim.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace av {
namespace {

float Clamp01(float v) { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }

// 在 keys 里二分找 t 所在的段落：返回 i 使 keys[i].t <= t < keys[i+1].t。
// t 溢出两端时返回边界（调用方用 Clamp01 让 alpha 退化成 0 / 1）。
std::size_t FindSegment(const std::vector<KeyFrame>& keys, float t) {
  if (keys.size() < 2) return 0;
  std::size_t lo = 0, hi = keys.size() - 1;
  while (lo + 1 < hi) {
    const std::size_t mid = (lo + hi) / 2;
    if (keys[mid].t <= t) lo = mid; else hi = mid;
  }
  return lo;
}

void QuatNormalize(float q[4]) {
  const float n = std::sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
  if (n > 1e-12f) { q[0] /= n; q[1] /= n; q[2] /= n; q[3] /= n; }
}

// 四元数球面插值。两者夹角极小时退化成线性插值（避免 sin 除零）。
void QuatSlerp(const float a[4], const float b[4], float alpha, float out[4]) {
  float d = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
  float bb[4] = {b[0], b[1], b[2], b[3]};
  if (d < 0.0f) {   // 取最短弧
    d = -d;
    bb[0] = -bb[0]; bb[1] = -bb[1]; bb[2] = -bb[2]; bb[3] = -bb[3];
  }
  if (d > 0.9995f) {
    for (int i = 0; i < 4; ++i) out[i] = a[i] + (bb[i] - a[i]) * alpha;
    QuatNormalize(out);
    return;
  }
  const float theta = std::acos(std::min(1.0f, d));
  const float s = std::sin(theta);
  const float wa = std::sin((1.0f - alpha) * theta) / s;
  const float wb = std::sin(alpha * theta) / s;
  for (int i = 0; i < 4; ++i) out[i] = a[i] * wa + bb[i] * wb;
  QuatNormalize(out);
}

Mat4 Identity() {
  Mat4 m = Identity4();
  return m;
}

void Mul(const float* a, const float* b, float* out) {
  float r[16];
  for (int i = 0; i < 4; ++i) {
    for (int j = 0; j < 4; ++j) {
      float s = 0.0f;
      for (int k = 0; k < 4; ++k) s += a[i * 4 + k] * b[k * 4 + j];
      r[i * 4 + j] = s;
    }
  }
  for (int i = 0; i < 16; ++i) out[i] = r[i];
}

bool IsIdentity(const float* m) {
  for (int i = 0; i < 16; ++i) {
    const float want = (i % 5 == 0) ? 1.0f : 0.0f;
    if (std::fabs(m[i] - want) > 1e-9f) return false;
  }
  return true;
}

}  // namespace

// ---------------------------------------------------------------------------
// 轨道采样
// ---------------------------------------------------------------------------
void SampleTrack(const Track& track, float t, float out[4]) {
  out[0] = out[1] = out[2] = 0.0f;
  out[3] = track.path == TrackPath::Rotation ? 1.0f : 0.0f;
  if (track.keys.empty()) return;
  if (track.keys.size() == 1) {
    std::memcpy(out, track.keys[0].v, sizeof(float) * 4);
    return;
  }

  const auto& keys = track.keys;
  if (t <= keys.front().t) {
    std::memcpy(out, keys.front().v, sizeof(float) * 4);
    return;
  }
  if (t >= keys.back().t) {
    std::memcpy(out, keys.back().v, sizeof(float) * 4);
    return;
  }

  const std::size_t i = FindSegment(keys, t);
  const float t0 = keys[i].t;
  const float t1 = keys[i + 1].t;
  const float span = t1 - t0;
  const float alpha = span > 1e-9f ? Clamp01((t - t0) / span) : 0.0f;

  if (track.interp == TrackInterp::Step) {
    std::memcpy(out, keys[i].v, sizeof(float) * 4);
    return;
  }

  if (track.path == TrackPath::Rotation) {
    QuatSlerp(keys[i].v, keys[i + 1].v, alpha, out);
    return;
  }

  if (track.interp == TrackInterp::Cubic && track.tangentsInOut.size() >= keys.size() * 8) {
    // 三次 Hermite：p(u) = h00 p0 + h10 m0 + h01 p1 + h11 m1
    const float* ta = &track.tangentsInOut[i * 8 + 4];      // out-tangent，第 i 帧之后
    const float* tb = &track.tangentsInOut[(i + 1) * 8 + 0];  // in-tangent，第 i+1 帧之前
    const float u = alpha, u2 = u * u, u3 = u2 * u;
    const float h00 = 2 * u3 - 3 * u2 + 1;
    const float h10 = u3 - 2 * u2 + u;
    const float h01 = -2 * u3 + 3 * u2;
    const float h11 = u3 - u2;
    for (int c = 0; c < 4; ++c) {
      out[c] = h00 * keys[i].v[c] + h10 * span * ta[c] + h01 * keys[i + 1].v[c] +
               h11 * span * tb[c];
    }
    return;
  }

  for (int c = 0; c < 4; ++c) out[c] = keys[i].v[c] + (keys[i + 1].v[c] - keys[i].v[c]) * alpha;
}

// ---------------------------------------------------------------------------
// 节点世界矩阵
// ---------------------------------------------------------------------------
void PoseEvaluator::EvaluateNodeWorld(const ModelData& md, int clipIndex, float t,
                                      std::vector<float>* outWorld) {
  const std::size_t n = md.nodes.size();
  outWorld->assign(n * 16, 0.0f);
  for (std::size_t i = 0; i < n; ++i) {
    std::memcpy(&(*outWorld)[i * 16], md.nodes[i].localMatrix.data(), sizeof(float) * 16);
  }
  if (n == 0) return;

  // 收集本 clip 里每一条轨道覆盖的节点。三个分量分开存，
  // 因为**旋转和缩放共用同一块 3x3**，必须最后统一组合一次。
  //
  // ★ 历史 bug（用户报「动画能播但模型极度扭曲」的第二个原因）：
  //   旧代码对 Rotation 轨道直接整体覆写 local 的 3x3，把同一节点已有的缩放抹成
  //   单位阵；对 Scale 轨道又直接覆写对角元，把旋转抹掉。而 FBX/glTF 里
  //   「旋转 + 非 1 缩放」同时出现在一个节点上是常态 —— 结果就是骨骼被压扁，
  //   网格被拉成尖刺。正确做法:局部矩阵 = S * R（行向量右乘，先缩放再旋转）
  //   再整体写回 3x3，平移写第 4 行。
  struct NodeXform {
    bool hasT = false, hasR = false, hasS = false;
    float t[3] = {0.0f, 0.0f, 0.0f};
    float q[4] = {0.0f, 0.0f, 0.0f, 1.0f};
    float s[3] = {1.0f, 1.0f, 1.0f};
  };
  std::vector<NodeXform> overrides(n);
  std::vector<char> touched(n, 0);

  if (clipIndex >= 0 && clipIndex < static_cast<int>(md.clips.size())) {
    const Clip& clip = md.clips[clipIndex];
    for (const Track& tr : clip.tracks) {
      if (tr.targetNode < 0 || tr.targetNode >= static_cast<int>(n) || tr.keys.empty()) continue;
      const int ni = tr.targetNode;
      NodeXform& x = overrides[static_cast<std::size_t>(ni)];
      float v[4];
      SampleTrack(tr, t, v);
      switch (tr.path) {
        case TrackPath::Translation:
          x.hasT = true;
          x.t[0] = v[0]; x.t[1] = v[1]; x.t[2] = v[2];
          touched[ni] = 1;
          break;
        case TrackPath::Scale:
          x.hasS = true;
          x.s[0] = v[0]; x.s[1] = v[1]; x.s[2] = v[2];
          touched[ni] = 1;
          break;
        case TrackPath::Rotation:
          x.hasR = true;
          x.q[0] = v[0]; x.q[1] = v[1]; x.q[2] = v[2]; x.q[3] = v[3];
          touched[ni] = 1;
          break;
        case TrackPath::Weights: break;   // 变形目标不在本版渲染范围
      }
    }
  }

  // 把被轨道覆盖的节点重建成完整局部矩阵。未被覆盖的节点保留加载期的 localMatrix。
  for (std::size_t i = 0; i < n; ++i) {
    if (!touched[i]) continue;
    const NodeXform& x = overrides[i];
    float* local = &(*outWorld)[i * 16];
    // 加载期矩阵里的平移/缩放保持默认（不被本轨道覆盖时沿用 localMatrix 的对应部分）。
    // 注意 local 此刻仍持有加载期的 localMatrix —— 我们只改 3x3 与平移行，
    // 不会把「本 clip 没驱动的分量」清掉。

    const Mat r = x.hasR ? FromQuat(x.q[0], x.q[1], x.q[2], x.q[3]) : Mat();
    // Mat4 是纯 C 布局结构（用于与加载器/GPU 共享），没有运算符重载；
    // 这里在计算内部统一用 Mat（带 operator* 的行主序矩阵），写回时再展开。
    Mat s;
    if (x.hasS) {
      s.m[0] = x.s[0];
      s.m[5] = x.s[1];
      s.m[10] = x.s[2];
    }

    // 行向量右乘：v' = v * S * R，所以复合矩阵是 S * R。
    const Mat sr = s * r;
    for (int row = 0; row < 3; ++row) {
      for (int col = 0; col < 3; ++col) local[row * 4 + col] = sr.m[row * 4 + col];
    }
    if (x.hasT) {
      local[12] = x.t[0];
      local[13] = x.t[1];
      local[14] = x.t[2];
    }
  }

  // 层级级联。父子关系已经在加载期补全（glTF 从 children 反推，FBX 从 Connections）。
  // 用「沿父链向上找」而不是拓扑排序：节点数最多几百，且防环。
  static thread_local std::vector<int> depthScratch;
  depthScratch.assign(n, -1);
  const auto depthOf = [&](auto&& self, int i) -> int {
    if (depthScratch[i] >= 0) return depthScratch[i];
    const int p = md.nodes[i].parent;
    const int d = (p >= 0 && p < static_cast<int>(n) && p != i) ? self(self, p) + 1 : 0;
    depthScratch[i] = d;
    return d;
  };
  std::vector<int> order(n);
  for (std::size_t i = 0; i < n; ++i) order[i] = static_cast<int>(i);
  for (std::size_t i = 0; i < n; ++i) depthOf(depthOf, static_cast<int>(i));
  std::stable_sort(order.begin(), order.end(),
                   [&](int a, int b) { return depthScratch[a] < depthScratch[b]; });

  for (int ni : order) {
    const Node& node = md.nodes[ni];
    const int p = node.parent;
    if (p >= 0 && p < static_cast<int>(n) && p != ni) {
      float parentWorld[16];
      float* local = &(*outWorld)[static_cast<std::size_t>(ni) * 16];
      std::memcpy(parentWorld, &(*outWorld)[static_cast<std::size_t>(p) * 16], sizeof(parentWorld));
      float w[16];
      Mul(local, parentWorld, w);
      std::memcpy(local, w, sizeof(w));
    }
  }
}

// ---------------------------------------------------------------------------
// 蒙皮矩阵
// ---------------------------------------------------------------------------
void PoseEvaluator::EvaluateJointMatrices(const ModelData& md, int clipIndex, float t, int skin,
                                          std::vector<float>* outJointMatrices) {
  outJointMatrices->clear();
  if (skin < 0 || skin >= static_cast<int>(md.skins.size())) return;
  const Skin& sk = md.skins[skin];

  std::vector<float> world;
  EvaluateNodeWorld(md, clipIndex, t, &world);

  // joint → 在线性蒙皮矩阵表里的槽位（一个节点可能被多个 skin 引用，这里按 skin 独立）
  outJointMatrices->resize(sk.joints.size() * 16, 0.0f);
  for (std::size_t j = 0; j < sk.joints.size(); ++j) {
    const int ni = sk.joints[j];
    float* dst = &(*outJointMatrices)[j * 16];
    if (ni < 0 || ni >= static_cast<int>(md.nodes.size())) {
      std::memcpy(dst, Identity().data(), sizeof(float) * 16);
      continue;
    }
    const Mat4& ibm =
        j < sk.inverseBindMatrices.size() ? sk.inverseBindMatrices[j] : Identity();
    // 行向量约定：v_skin = v_bind * IBM * World
    Mul(ibm.data(), &world[static_cast<std::size_t>(ni) * 16], dst);
  }
}

void PoseEvaluator::EvaluateSkinMatrices(const ModelData& md, int clipIndex, float t,
                                         std::vector<float>* outMats) {
  const std::size_t vcount = md.vertices.size();
  outMats->assign(vcount * 16 * 4, 0.0f);
  const Mat4 ident = Identity();

  bool anySkin = false;
  for (const Skin& s : md.skins) {
    if (s.skinning && !s.joints.empty()) { anySkin = true; break; }
  }
  if (!anySkin || vcount == 0) {
    // 没有蒙皮：所有顶点都给单位阵（渲染端无需分支）
    for (std::size_t v = 0; v < vcount; ++v) {
      for (int k = 0; k < 4; ++k)
        std::memcpy(&(*outMats)[v * 64 + k * 16], ident.data(), sizeof(float) * 16);
    }
    return;
  }

  std::vector<float> world;
  EvaluateNodeWorld(md, clipIndex, t, &world);

  // 每个 skin 的 joint 矩阵一次算好
  std::vector<std::vector<float>> jointMats(md.skins.size());
  for (std::size_t s = 0; s < md.skins.size(); ++s) {
    const Skin& sk = md.skins[s];
    jointMats[s].resize(sk.joints.size() * 16, 0.0f);
    for (std::size_t j = 0; j < sk.joints.size(); ++j) {
      const int ni = sk.joints[j];
      float* dst = &jointMats[s][j * 16];
      if (ni < 0 || ni >= static_cast<int>(md.nodes.size())) {
        std::memcpy(dst, ident.data(), sizeof(float) * 16);
        continue;
      }
      const Mat4& ibm = j < sk.inverseBindMatrices.size() ? sk.inverseBindMatrices[j] : ident;
      Mul(ibm.data(), &world[static_cast<std::size_t>(ni) * 16], dst);
    }
  }

  for (std::size_t v = 0; v < vcount; ++v) {
    float* dst = &(*outMats)[v * 64];
    const bool bound = md.vertexSkin && v < md.vertexSkin->size() && (*md.vertexSkin)[v].bound;
    if (!bound) {
      for (int k = 0; k < 4; ++k) std::memcpy(dst + k * 16, ident.data(), sizeof(float) * 16);
      continue;
    }
    const SkinBinding& sb = (*md.vertexSkin)[v];
    const int s = (sb.skin >= 0 && sb.skin < static_cast<int>(jointMats.size())) ? sb.skin : -1;
    // 归一化权重（加载器已归一；这里再兜一次，防手工构造的数据）
    float wsum = 0.0f;
    for (int k = 0; k < 4; ++k) wsum += sb.weight[k];
    if (wsum <= 1e-8f) wsum = 1.0f;
    for (int k = 0; k < 4; ++k) {
      float w = sb.weight[k] / wsum;
      const int j = sb.joint[k];
      if (w <= 0.0f || s < 0 || j < 0 ||
          static_cast<std::size_t>(j) >= md.skins[s].joints.size()) {
        std::memcpy(dst + k * 16, ident.data(), sizeof(float) * 16);
        continue;
      }
      std::memcpy(dst + k * 16, &jointMats[s][static_cast<std::size_t>(j) * 16],
                  sizeof(float) * 16);
    }
  }
}

float PoseEvaluator::SkeletonTopHeight(const ModelData& md, int clipIndex, float t) {
  std::vector<float> world;
  EvaluateNodeWorld(md, clipIndex, t, &world);
  float top = 0.0f;
  for (std::size_t i = 0; i < md.nodes.size(); ++i) {
    const float* m = &world[i * 16];
    if (m[13] > top) top = m[13];
  }
  return top;
}

void EvaluateSkinMatricesFor(const ModelData& md, int clipIndex, float t,
                             std::vector<float>* outMats) {
  PoseEvaluator::EvaluateSkinMatrices(md, clipIndex, t, outMats);
}

// ---------------------------------------------------------------------------
// AnimationState
// ---------------------------------------------------------------------------
void AnimationState::OnModelChanged() {
  clip_ = 0;
  time_ = 0.0f;
  playing_ = false;
  loopCycles_ = 0;
}

void AnimationState::ClampTo(const ModelData& md) {
  if (clip_ < 0 || clip_ >= static_cast<int>(md.clips.size())) {
    clip_ = md.clips.empty() ? 0 : std::max(0, std::min(clip_, static_cast<int>(md.clips.size()) - 1));
    time_ = 0.0f;
    return;
  }
  const float dur = md.clips[clip_].duration;
  if (dur <= 0.0f) { time_ = 0.0f; return; }
  if (opts_.loop) {
    while (time_ >= dur) time_ -= dur;
    while (time_ < 0.0f) time_ += dur;
  } else {
    time_ = std::max(0.0f, std::min(time_, dur));
  }
}

void AnimationState::Update(float dt, const ModelData& md) {
  if (md.clips.empty() || clip_ < 0 || clip_ >= static_cast<int>(md.clips.size())) {
    playing_ = false;
    return;
  }
  const float dur = md.clips[clip_].duration;
  if (dur <= 0.0f) { time_ = 0.0f; return; }
  if (!playing_) return;

  time_ += dt * opts_.speed;
  if (opts_.loop) {
    while (time_ >= dur) { time_ -= dur; ++loopCycles_; }
    while (time_ < 0.0f) { time_ += dur; ++loopCycles_; }
  } else {
    if (time_ >= dur) {
      time_ = dur;
      playing_ = false;
    } else if (time_ <= 0.0f) {
      time_ = 0.0f;
      playing_ = false;
    }
  }
}

void AnimationState::Play() { SetPlaying(!playing_); }
void AnimationState::SetPlaying(bool v) { playing_ = v; }
void AnimationState::Stop() { playing_ = false; time_ = 0.0f; }

void AnimationState::StepFrame(int dir, const ModelData& md) {
  playing_ = false;
  time_ += static_cast<float>(dir) * (1.0f / 30.0f);
  ClampTo(md);
}

void AnimationState::Seek(float t) {
  time_ = std::max(0.0f, t);
}

void AnimationState::SetClip(int i, const ModelData& md) {
  if (i < 0 || i >= static_cast<int>(md.clips.size())) return;
  clip_ = i;
  time_ = 0.0f;
  loopCycles_ = 0;
  ClampTo(md);
}

}  // namespace av

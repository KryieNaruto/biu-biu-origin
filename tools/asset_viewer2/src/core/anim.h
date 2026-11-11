// 动画数据层 —— 不依赖任何图形 API，可被测试直接编译。
//
// 职责边界（改动前必读）：
//   ModelData.clips 是「数据」：通道 + 关键帧 + 节点索引 + 蒙皮权重，加载器负责填。
//   本文件是「求值」：给定时间 t，算出每个节点的世界矩阵，再算出每个顶点的
//   蒙皮矩阵供 GPU / 缩略图光栅器使用。它不知道 ImGui、Vulkan、窗口的存在，
//   所以 --selftest-anim 这类无人值守自检可以纯 CPU 断言「动画真的在动」。
//
// 矩阵约定与 core/math3d.h 完全一致：行主序、行向量右乘、Y 向上。
#pragma once

#include <cstdint>
#include <vector>

#include "core/math3d.h"
#include "core/model_data.h"

namespace av {

// 采样器插值方式（glTF 的 LINEAR / STEP / CUBICSPLINE），FBX 由加载器折算成
// LINEAR / STEP。关键帧向量里已经展开成「每帧一个值向量」的平铺布局，
// CUBICSPLINE 的切线三元组在加载期就被压回 Hermite 用。
enum class MeshBlend : std::uint8_t {
  Linear = 0,    // M' = Σ w_i * M_i
  DualQuat = 1,  // 双四元数（可选，默认关）
};

// FBX 的继承类型：影响「父骨骼带缩放时子骨骼缩放怎么继承」。
// 绝大多数素材是 RSrs（0），这里只对 2（Rrs，父缩放不传给子）做修正。
enum class JointTransformKind : std::uint8_t { Standard = 0, NoParentScale = 1 };

// 求值时钟：把「用户拖进度条 / 播放 / 倒放 / 步进」收敛成唯一入口。
// 所有播放状态只在这里改，UI 只调用这些方法。
class AnimationState {
 public:
  struct Options {
    bool loop = true;
    float speed = 1.0f;
    MeshBlend blend = MeshBlend::Linear;
  };

  void OnModelChanged();
  void Update(float dt, const ModelData& md);

  // ---- 用户操作 ----
  void Play();                 // 播放 / 暂停切换
  void SetPlaying(bool v);
  void Stop();                 // 回到 0 并暂停
  void StepFrame(int dir, const ModelData& md);  // 按 1/30 秒步进
  void Seek(float t);
  void SetSpeed(float s) { opts_.speed = s; }
  void SetLoop(bool v) { opts_.loop = v; }
  void SetClip(int i, const ModelData& md);

  // ---- 只读 ----
  int ClipIndex() const { return clip_; }
  float Time() const { return time_; }
  bool Playing() const { return playing_; }
  bool Loop() const { return opts_.loop; }
  float Speed() const { return opts_.speed; }
  int LoopCycles() const { return loopCycles_; }
  void ClearLoopCycles() { loopCycles_ = 0; }

 private:
  void ClampTo(const ModelData& md);

  Options opts_{};
  int clip_ = 0;
  float time_ = 0.0f;
  bool playing_ = false;
  int loopCycles_ = 0;   // 跨过循环边界的次数（自检用，证明时间真的在流逝）
};

class PoseEvaluator {
 public:
  // 在 t 秒时计算所有节点的世界矩阵（size = nodes.size() * 16）。
  // 不在任何动画通道里的节点用 bind 局部矩阵（FBX 是 BindPose，glTF 是节点 TRS）。
  static void EvaluateNodeWorld(const ModelData& md, int clipIndex, float t,
                                std::vector<float>* outWorld);

  // 把世界矩阵折成「每个蒙皮的 joint 矩阵」：jointMat = IBM_j * World_j（行向量右乘）。
  // 输出顺序与 md.skins[s].joints 一致，可直接喂给 GPU 的 joint 缓冲。
  static void EvaluateJointMatrices(const ModelData& md, int clipIndex, float t, int skin,
                                    std::vector<float>* outJointMatrices);

  // 每个顶点最多 4 个刚性蒙皮矩阵（GPU SSBO 的布局单位）。
  // 没绑骨骼的顶点给出单位阵 —— 渲染端不需要为静态模型开分支。
  static void EvaluateSkinMatrices(const ModelData& md, int clipIndex, float t,
                                   std::vector<float>* outMats);   // 16*4 floats/顶点

  // 采样骨架「头顶高度」：用来判断角色**是否还站直**（T 字姿势检测）。
  // 返回所有 joint 世界位置的 Y 最大值（模型空间）。空骨架返回 0。
  static float SkeletonTopHeight(const ModelData& md, int clipIndex, float t);
};

// 动画 API 的全部「动作」收口，供 src/anim_api.h 的薄封装调用。
// 这样 selftest / UI / 未来脚本走的是同一段代码。
void EvaluateSkinMatricesFor(const ModelData& md, int clipIndex, float t,
                             std::vector<float>* outMats);

// 采样一条轨道的值（按插值方式）。导出给测试与诊断工具用。
void SampleTrack(const Track& track, float t, float out[4]);

}  // namespace av

// 资产缓存：后台线程扫描 + 按需加载模型 + 缩略图生成。
// 关键点：所有重型 IO（读 .glb/.fbx、解贴图）都在 worker 线程，
// 主线程只取结果，保证 UI 永不卡顿。
#pragma once

#include <atomic>
#include <condition_variable>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

#include "core/model_data.h"
#include "core/scanner.h"

namespace av {

// 一个资产的加载状态
enum class LoadState { None, Loading, Ready, Failed };

class AssetCache {
 public:
  AssetCache();
  ~AssetCache();

  // 启动后台扫描（异步，不阻塞）
  void StartScan(const std::string& rootUtf8);

  // 扫描是否完成
  bool ScanDone() const { return scanDone_.load(); }
  // 扫描结果（仅 ScanDone() 后安全读取）
  const AssetTree& Tree() const { return tree_; }

  // 请求加载某资产的完整模型（异步）。返回后可用 Model() 查询状态。
  void RequestModel(int assetIndex);
  LoadState ModelState(int assetIndex) const;
  // 取模型（只在 LoadState::Ready 时非空；返回共享指针，主线程持有期间安全）
  std::shared_ptr<const ModelData> Model(int assetIndex) const;

  // 让出：处理后台完成队列，主线程每帧调用
  void Pump();

  // 等待所有进行中的任务结束（退出时调用）
  void Shutdown();

  std::size_t PendingCount() const { return pending_.load(); }
  std::size_t LoadedCount() const { return loaded_.load(); }

 private:
  void WorkerLoop();
  void ProcessModelTask(int index);

  struct Task {
    enum class Kind { Model } kind;
    int index;
  };

  // 扫描
  std::thread scanThread_;
  std::atomic<bool> scanDone_{false};
  // tree_ 由扫描线程写入、worker 线程读取，必须加锁。
  // 历史 bug：worker 线程无锁读 tree_.assets[i].path，与扫描线程的
  // `tree_ = std::move(t)` 竞争；读 std::string 成员时若撞上 realloc，
  // 会拿到已释放的指针 —— 表现为「点某个模型就卡死/崩溃」。
  mutable std::mutex treeMutex_;
  AssetTree tree_;

  // 任务队列
  std::thread worker_;
  mutable std::mutex queueMutex_;
  std::condition_variable queueCv_;
  std::vector<Task> queue_;
  bool quit_ = false;
  std::atomic<bool> shutdown_{false};
  std::atomic<std::size_t> pending_{0};
  std::atomic<std::size_t> loaded_{0};

  // 结果
  mutable std::mutex resultMutex_;
  std::unordered_map<int, LoadState> modelState_;
  std::unordered_map<int, std::shared_ptr<const ModelData>> models_;
};

}  // namespace av

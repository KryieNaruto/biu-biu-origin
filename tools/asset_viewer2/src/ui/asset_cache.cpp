#include "ui/asset_cache.h"

namespace av {

AssetCache::AssetCache() {
  worker_ = std::thread([this] { WorkerLoop(); });
}

AssetCache::~AssetCache() { Shutdown(); }

void AssetCache::StartScan(const std::string& rootUtf8) {
  scanThread_ = std::thread([this, rootUtf8] {
    AssetTree t;
    if (ScanAssets(rootUtf8, &t)) {
      std::lock_guard<std::mutex> lk(treeMutex_);
      tree_ = std::move(t);
    }
    // 必须先发布 tree_ 再置 scanDone_，否则主线程看到 done 时 tree_ 还没写完。
    scanDone_.store(true, std::memory_order_release);
  });
}

void AssetCache::RequestModel(int assetIndex) {
  {
    std::lock_guard<std::mutex> lk(resultMutex_);
    auto it = modelState_.find(assetIndex);
    if (it != modelState_.end() && it->second != LoadState::None) return;
    modelState_[assetIndex] = LoadState::Loading;
  }
  {
    std::lock_guard<std::mutex> lk(queueMutex_);
    queue_.push_back({Task::Kind::Model, assetIndex});
  }
  pending_.fetch_add(1);
  queueCv_.notify_one();
}

LoadState AssetCache::ModelState(int assetIndex) const {
  std::lock_guard<std::mutex> lk(resultMutex_);
  auto it = modelState_.find(assetIndex);
  return it == modelState_.end() ? LoadState::None : it->second;
}

std::shared_ptr<const ModelData> AssetCache::Model(int assetIndex) const {
  std::lock_guard<std::mutex> lk(resultMutex_);
  auto it = models_.find(assetIndex);
  return it == models_.end() ? nullptr : it->second;
}

void AssetCache::WorkerLoop() {
  for (;;) {
    Task task;
    {
      std::unique_lock<std::mutex> lk(queueMutex_);
      queueCv_.wait(lk, [this] { return quit_ || !queue_.empty(); });
      if (quit_ && queue_.empty()) return;
      task = queue_.front();
      queue_.erase(queue_.begin());
    }
    ProcessModelTask(task.index);
    pending_.fetch_sub(1);
  }
}

void AssetCache::ProcessModelTask(int index) {
  std::string path;
  {
    // 必须与 StartScan 的写入端互斥：扫描线程可能还在 tree_ = std::move(t)，
    // 无锁读 std::string 会拿到已释放的指针（→ 卡死/崩溃）。
    std::lock_guard<std::mutex> lk(treeMutex_);
    if (index >= 0 && index < static_cast<int>(tree_.assets.size())) {
      path = tree_.assets[index].path;
    }
  }

  auto md = std::make_shared<ModelData>();
  if (!path.empty()) {
    *md = LoadModel(path);
  } else {
    md->error = "asset index out of range";
  }

  std::lock_guard<std::mutex> lk(resultMutex_);
  if (md->ok()) {
    models_[index] = md;
    modelState_[index] = LoadState::Ready;
    loaded_.fetch_add(1);
  } else {
    modelState_[index] = LoadState::Failed;
  }
}

void AssetCache::Pump() {}

void AssetCache::Shutdown() {
  // 幂等：App::Shutdown 显式调一次，成员析构时 ~AssetCache 还会调一次。
  // quit_ 是普通 bool，重复走一遍 join 已 join 过的 thread 会在 libstdc++/MSVC
  // 里直接 std::terminate（= 0xC0000409），所以这里只允许执行一次。
  if (shutdown_.exchange(true)) return;
  {
    std::lock_guard<std::mutex> lk(queueMutex_);
    quit_ = true;
  }
  queueCv_.notify_all();
  if (worker_.joinable()) worker_.join();
  if (scanThread_.joinable()) scanThread_.join();
}

}  // namespace av

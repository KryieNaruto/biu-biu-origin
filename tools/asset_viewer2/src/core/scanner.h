// 素材扫描：递归目录，找出所有 .glb / .fbx。
//
// 与旧版的差别：这里同时返回目录树结构，供 ImGui 的文件夹树控件直接使用。
#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace av {

struct AssetEntry {
  std::string path;      // UTF-8 绝对路径
  std::string name;      // 文件名（不含扩展名）
  std::string relDir;    // 相对扫描根的目录（"\" 分隔，根为空串）
  std::uint64_t size = 0;
  bool isGlb = false;
};

// 目录树节点（用于 ImGui 树形展示）
struct DirNode {
  std::string name;            // 目录名
  std::string relPath;         // 相对扫描根（"" = 根）
  std::vector<int> children;   // 子目录索引
  std::vector<int> assets;     // → assets[] 索引
  int parent = -1;
  int totalAssets = 0;         // 含子目录的递归计数
};

struct AssetTree {
  std::string root;             // 扫描根（UTF-8）
  std::vector<AssetEntry> assets;
  std::vector<DirNode> dirs;    // dirs[0] 是根
};

// 递归扫描。失败（目录不存在）时返回 false，tree 里只有根节点。
bool ScanAssets(const std::string& rootUtf8, AssetTree* out);

}  // namespace av

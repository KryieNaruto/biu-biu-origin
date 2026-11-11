// 素材扫描实现。中文路径必须能正常处理 —— 全部走 UTF-16 API。
#include "core/scanner.h"

#include <windows.h>
#include <wchar.h>

#include <algorithm>
#include <cstring>
#include <functional>
#include <map>

namespace av {
namespace {

// 碰撞体资产不是用来「看」的：它们是 SourceFiles/FBX/Collision/ 下的 UCX/UBX 风格
// 简化盒，渲染出来只有一堆灰盒子，混在素材列表里纯属噪音。
// 判定规则：目录名等于 Collision，或文件名以 _Collision 结尾。
bool IsCollisionOnly(const std::wstring& relDir, const std::wstring& fileStem) {
  if (!relDir.empty()) {
    std::size_t pos = 0;
    while (pos <= relDir.size()) {
      const std::size_t sep = relDir.find_first_of(L"\\/", pos);
      const std::size_t end = (sep == std::wstring::npos) ? relDir.size() : sep;
      const std::wstring seg = relDir.substr(pos, end - pos);
      if (seg.size() == 9 &&
          _wcsnicmp(seg.c_str(), L"collision", 9) == 0) {
        return true;
      }
      if (sep == std::wstring::npos) break;
      pos = sep + 1;
    }
  }
  const std::wstring suffix = L"_collision";
  if (fileStem.size() >= suffix.size()) {
    const std::wstring tail = fileStem.substr(fileStem.size() - suffix.size());
    if (_wcsicmp(tail.c_str(), suffix.c_str()) == 0) return true;
  }
  return false;
}

std::string ToUtf8(const std::wstring& w) {
  if (w.empty()) return {};
  int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), nullptr, 0,
                              nullptr, nullptr);
  std::string s(static_cast<std::size_t>(n), '\0');
  WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()), &s[0], n, nullptr,
                      nullptr);
  return s;
}

std::wstring ToWide(const std::string& s) {
  if (s.empty()) return {};
  int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), nullptr, 0);
  std::wstring w(static_cast<std::size_t>(n), L'\0');
  MultiByteToWideChar(CP_UTF8, 0, s.c_str(), static_cast<int>(s.size()), &w[0], n);
  return w;
}

// 找目录在树里的索引，不存在则创建（保证父节点已创建）
int EnsureDir(AssetTree& tree, const std::wstring& relDirW) {
  if (relDirW.empty()) return 0;
  const std::string rel = ToUtf8(relDirW);
  for (std::size_t i = 0; i < tree.dirs.size(); ++i) {
    if (tree.dirs[i].relPath == rel) return static_cast<int>(i);
  }
  // 先建父目录
  std::wstring parentRel = relDirW;
  const std::size_t slash = parentRel.find_last_of(L"\\/");
  std::wstring ownName = relDirW;
  if (slash != std::wstring::npos) {
    parentRel = parentRel.substr(0, slash);
    ownName = ownName.substr(slash + 1);
  } else {
    parentRel.clear();
  }
  const int parentIdx = EnsureDir(tree, parentRel);

  DirNode node;
  node.name = ToUtf8(ownName);
  node.relPath = rel;
  node.parent = parentIdx;
  tree.dirs.push_back(std::move(node));
  const int idx = static_cast<int>(tree.dirs.size()) - 1;
  tree.dirs[parentIdx].children.push_back(idx);
  return idx;
}

}  // namespace

bool ScanAssets(const std::string& rootUtf8, AssetTree* out) {
  if (!out) return false;
  out->root = rootUtf8;
  out->assets.clear();
  out->dirs.clear();
  out->dirs.push_back(DirNode{});   // 根节点

  const std::wstring rootW = ToWide(rootUtf8);
  if (rootW.empty()) return false;

  // 用宽字符递归
  std::vector<std::wstring> stack;
  stack.push_back(L"");
  bool anyDir = false;

  while (!stack.empty()) {
    const std::wstring relDir = stack.back();
    stack.pop_back();

    std::wstring absDir = rootW;
    if (!relDir.empty()) absDir += L"\\" + relDir;
    absDir += L"\\*";

    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(absDir.c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) continue;
    anyDir = true;

    std::vector<std::wstring> subdirs;
    do {
      if (fd.cFileName[0] == L'.' &&
          (fd.cFileName[1] == L'\0' || (fd.cFileName[1] == L'.' && fd.cFileName[2] == L'\0'))) {
        continue;
      }
      if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
        std::wstring child = relDir.empty() ? std::wstring(fd.cFileName)
                                            : relDir + L"\\" + fd.cFileName;
        subdirs.push_back(child);
        continue;
      }
      // 判断扩展名
      const std::wstring fn(fd.cFileName);
      const std::size_t dot = fn.find_last_of(L'.');
      if (dot == std::wstring::npos) continue;
      std::wstring ext = fn.substr(dot);
      for (wchar_t& c : ext) c = static_cast<wchar_t>(towlower(c));

      const bool isGlb = (ext == L".glb" || ext == L".gltf");
      const bool isFbx = (ext == L".fbx");
      if (!isGlb && !isFbx) continue;
      // 纯碰撞体资产不入列表（见 IsCollisionOnly 注释）
      if (IsCollisionOnly(relDir, fn.substr(0, dot))) continue;

      AssetEntry e;
      std::wstring absFile = rootW + L"\\";
      if (!relDir.empty()) absFile += relDir + L"\\";
      absFile += fn;
      e.path = ToUtf8(absFile);
      e.name = ToUtf8(fn.substr(0, dot));
      e.relDir = ToUtf8(relDir);
      e.size = (static_cast<std::uint64_t>(fd.nFileSizeHigh) << 32) | fd.nFileSizeLow;
      e.isGlb = isGlb;

      const int dirIdx = EnsureDir(*out, relDir);
      const int assetIdx = static_cast<int>(out->assets.size());
      out->assets.push_back(std::move(e));
      out->dirs[dirIdx].assets.push_back(assetIdx);
    } while (FindNextFileW(h, &fd));
    FindClose(h);

    for (auto& s : subdirs) stack.push_back(std::move(s));
  }

  // 递归统计每个目录的资源数
  std::function<int(int)> count = [&](int idx) -> int {
    int n = static_cast<int>(out->dirs[idx].assets.size());
    for (int c : out->dirs[idx].children) n += count(c);
    out->dirs[idx].totalAssets = n;
    return n;
  };
  count(0);

  // 目录按名字排序，便于浏览
  for (auto& d : out->dirs) {
    std::sort(d.children.begin(), d.children.end(), [&](int a, int b) {
      return out->dirs[a].name < out->dirs[b].name;
    });
  }

  return anyDir;
}

}  // namespace av

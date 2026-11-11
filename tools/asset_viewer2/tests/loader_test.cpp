// loader_test —— 验证加载层（无图形依赖，纯控制台）。
//
// 用法：loader_test [素材根目录]
// 输出：每个文件的加载结果 + 汇总统计。
#include <windows.h>

#include <cstdio>
#include <string>

#include "core/model_data.h"
#include "core/scanner.h"

namespace {

std::string Narrow(const std::string& s) { return s; }

// 把 UTF-8 转成本地代码页输出（控制台是 GBK）
std::string ToConsole(const std::string& utf8) {
  if (utf8.empty()) return {};
  int n = MultiByteToWideChar(CP_UTF8, 0, utf8.c_str(), static_cast<int>(utf8.size()), nullptr, 0);
  std::wstring w(static_cast<std::size_t>(n), L'\0');
  MultiByteToWideChar(CP_UTF8, 0, utf8.c_str(), static_cast<int>(utf8.size()), &w[0], n);
  int m = WideCharToMultiByte(CP_ACP, 0, w.c_str(), static_cast<int>(w.size()), nullptr, 0, nullptr,
                              nullptr);
  std::string s(static_cast<std::size_t>(m), '\0');
  WideCharToMultiByte(CP_ACP, 0, w.c_str(), static_cast<int>(w.size()), &s[0], m, nullptr, nullptr);
  return s;
}

}  // namespace

int main(int argc, char** argv) {
  std::string root = "E:\\workspace\\myspace\\godot_game\\biu-biu-origin\\素材";
  if (argc > 1) root = argv[1];

  printf("scan root: %s\n", ToConsole(root).c_str());

  av::AssetTree tree;
  if (!av::ScanAssets(root, &tree)) {
    printf("SCAN FAILED\n");
    return 1;
  }
  printf("dirs=%zu assets=%zu\n\n", tree.dirs.size(), tree.assets.size());

  int ok = 0, fail = 0;
  int glbOk = 0, glbFail = 0, fbxOk = 0, fbxFail = 0;
  long long totalVerts = 0, totalTris = 0;
  int withTex = 0, withClip = 0, withVertexColor = 0;

  for (const auto& a : tree.assets) {
    av::ModelData md = av::LoadModel(a.path);
    if (md.ok() && !md.vertices.empty()) {
      ++ok;
      if (a.isGlb) ++glbOk; else ++fbxOk;
      totalVerts += (long long)md.vertices.size();
      totalTris += (long long)(md.indices.size() / 3);
      if (!md.textures.empty()) ++withTex;
      if (!md.clips.empty()) ++withClip;
      bool hasVC = false;
      for (const auto& v : md.vertices) {
        if (v.r < 0.999f || v.g < 0.999f || v.b < 0.999f) { hasVC = true; break; }
      }
      if (hasVC) ++withVertexColor;
    } else {
      ++fail;
      if (a.isGlb) ++glbFail; else ++fbxFail;
      printf("[FAIL] %-40s  %s\n", ToConsole(a.name).c_str(),
             ToConsole(md.error).c_str());
    }
  }

  printf("\n==== summary ====\n");
  printf("total   : ok=%d fail=%d\n", ok, fail);
  printf("glb     : ok=%d fail=%d\n", glbOk, glbFail);
  printf("fbx     : ok=%d fail=%d\n", fbxOk, fbxFail);
  printf("verts   : %lld   tris: %lld\n", totalVerts, totalTris);
  printf("textured: %d   animated: %d   vertexColor: %d\n", withTex, withClip, withVertexColor);

  return fail == 0 ? 0 : 2;
}

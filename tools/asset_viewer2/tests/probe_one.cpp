// probe_one —— 单文件诊断探针（开发期工具，不进发布物）
//
// 用途：给定一个 .glb/.gltf/.fbx 的绝对路径，完整跑一遍加载链路并把
// 「primitive -> material -> texture」的交叉引用全部打出来。当某个资产在
// 查看器里「一点就卡死」时，先用它确认数据本身是否合法，再决定去查 UI/GPU 侧。
//
// 两个必须注意的点：
//   1. main 的 argv 是 ANSI 代码页（中文 Windows 是 GBK），而加载器要 UTF-8。
//      直接传 argv[1] 会让中文路径永远「读文件失败」——所以这里用宽字符转换。
//   2. bbox 是相对单位（模型自带缩放），正常就是 0.00x 量级。
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>

#include "core/model_data.h"

namespace av {
ModelData LoadModel(const std::string& path);
}

namespace {

// 探针也用宽字符 API 读控制台路径，避免中文 argv 在无管道时被 code page 转坏
std::vector<std::wstring> GetArgsW() {
  std::vector<std::wstring> out;
  int argc = 0;
  LPWSTR* argv = ::CommandLineToArgvW(::GetCommandLineW(), &argc);
  if (!argv) return out;
  for (int i = 0; i < argc; ++i) out.emplace_back(argv[i]);
  ::LocalFree(argv);
  return out;
}

std::string WideToUtf8(const wchar_t* w) {
  if (!w) return {};
  int n = ::WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
  if (n <= 0) return {};
  std::string s(static_cast<std::size_t>(n - 1), '\0');
  ::WideCharToMultiByte(CP_UTF8, 0, w, -1, &s[0], n, nullptr, nullptr);
  return s;
}

// 返回 GBK/ACP 下的原始字节；若本身就是合法 UTF-8 则原样保留。
// PowerShell 传中文参数时给的是当前代码页，故先试 ACP 转 UTF-8。
std::string ArgToUtf8(const char* a) {
  if (!a || !*a) return {};
  // 先判断是否已经是合法 UTF-8 多字节序列（有高位字节且解码成功）
  bool hasHigh = false;
  for (const unsigned char* p = reinterpret_cast<const unsigned char*>(a); *p; ++p) {
    if (*p >= 0x80) { hasHigh = true; break; }
  }
  if (!hasHigh) return std::string(a);

  // 尝试 ACP -> UTF-16 -> UTF-8
  int wn = ::MultiByteToWideChar(CP_ACP, 0, a, -1, nullptr, 0);
  if (wn > 0) {
    std::wstring w(static_cast<std::size_t>(wn), L'\0');
    ::MultiByteToWideChar(CP_ACP, 0, a, -1, &w[0], wn);
    return WideToUtf8(w.c_str());
  }
  return std::string(a);
}

}  // namespace

int main(int argc, char** argv) {
  const auto wargs = GetArgsW();
  if (wargs.size() < 2) {
    std::printf("usage: probe_one <absolute-path-to-model>\n");
    return 2;
  }
  const std::string path = WideToUtf8(wargs[1].c_str());
  (void)argc;
  (void)argv;
  std::printf("probe path: %s\n", path.c_str());

  const auto t0 = std::chrono::steady_clock::now();
  av::ModelData md = av::LoadModel(path);
  const auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(
                      std::chrono::steady_clock::now() - t0)
                      .count();

  std::printf("elapsed=%lld ms\n", static_cast<long long>(ms));
  std::printf("ok=%d error=%s\n", md.ok() ? 1 : 0, md.error.c_str());
  std::printf("verts=%zu idx=%zu meshes=%zu nodes=%zu mats=%zu texs=%zu clips=%zu skins=%zu\n",
              md.vertices.size(), md.indices.size(), md.meshes.size(), md.nodes.size(),
              md.materials.size(), md.textures.size(), md.clips.size(), md.skins.size());

  // ---- 索引越界检查（GPU 绑定 index buffer 时越界会触发 device lost / 驱动假死） ----
  if (!md.indices.empty()) {
    std::uint32_t mx = 0;
    for (auto i : md.indices) {
      if (i > mx) mx = i;
    }
    std::printf("maxIndex=%u (vertexCount=%zu) %s\n", mx, md.vertices.size(),
                mx >= md.vertices.size() ? "<<< OUT OF RANGE" : "ok");
  }

  // ---- primitive / material / texture 交叉引用 ----
  // 这是「一点就卡死」最可能的来源：primitive 指向不存在的材质，或材质指向
  // 不存在的纹理，DrawModel 里少一个边界检查就是 UB。
  std::printf("--- primitives (%zu) ---\n", md.primitives.size());
  std::uint64_t sumIdx = 0;
  bool anyBad = false;
  for (std::size_t i = 0; i < md.primitives.size(); ++i) {
    const auto& p = md.primitives[i];
    sumIdx += p.indexCount;
    const bool badMat = p.material < -1 ||
                        (p.material >= 0 && static_cast<std::size_t>(p.material) >= md.materials.size());
    const bool badRange = static_cast<std::uint64_t>(p.indexStart) + p.indexCount > md.indices.size();
    if (badMat || badRange) anyBad = true;
    std::printf("  [%zu] indexStart=%u indexCount=%u material=%d %s%s\n", i, p.indexStart,
                p.indexCount, p.material, badMat ? "BAD_MATERIAL " : "",
                badRange ? "BAD_RANGE" : "");
  }
  std::printf("sum(indexCount)=%llu  indices=%zu  %s\n",
              static_cast<unsigned long long>(sumIdx), md.indices.size(),
              sumIdx == md.indices.size() ? "consistent" : "<<< MISMATCH");

  std::printf("--- materials (%zu) ---\n", md.materials.size());
  for (std::size_t i = 0; i < md.materials.size(); ++i) {
    const auto& m = md.materials[i];
    const bool badTex =
        m.baseColorTex >= 0 && static_cast<std::size_t>(m.baseColorTex) >= md.textures.size();
    if (badTex) anyBad = true;
    std::printf("  [%zu] name=\"%s\" baseColorTex=%d %s\n", i, m.name.c_str(), m.baseColorTex,
                badTex ? "<<< BAD_TEX" : "");
  }

  std::printf("--- textures (%zu) ---\n", md.textures.size());
  for (std::size_t i = 0; i < md.textures.size(); ++i) {
    const auto& t = md.textures[i];
    std::printf("  [%zu] name=\"%s\" ok=%d preview=%dx%d\n", i, t.name.c_str(), t.ok ? 1 : 0,
                t.previewW, t.previewH);
  }

  std::printf("bbox=[%g %g %g]-[%g %g %g]\n", md.bboxMin[0], md.bboxMin[1], md.bboxMin[2],
              md.bboxMax[0], md.bboxMax[1], md.bboxMax[2]);
  if (std::getenv("AV2_FBX_DEBUG") && !md.notes.empty()) {
    std::printf("--- notes (%zu) ---\n", md.notes.size());
    for (const auto& n : md.notes) std::printf("  %s\n", n.c_str());
  }
  std::printf("verdict: %s\n", anyBad ? "SUSPECT (引用不一致)" : "clean");
  return 0;
}

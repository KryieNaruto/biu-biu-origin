// 渲染数学自检：加载真实模型，验证「归一化 + 相机 + 投影」是否把顶点放进 NDC。
//
// 这是本工程的确定性验证手段（无法看图）。它直接复算 app.cpp / camera.cpp 的完整链路：
//   world = fit(vertex)  ->  clip = world * viewProj  ->  ndc = clip/w
// 输出每个模型可见顶点比例与 NDC 范围。比例 100%、NDC 覆盖画面的才是对的。
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

#include "core/math3d.h"
#include "core/model_data.h"
#include "core/scanner.h"

namespace {
// 与 camera.cpp 的 MakeFitMatrix 一致（这里内联，免得依赖 av_gpu）
void FitMatrix(const float bmin[3], const float bmax[3], float out[16]) {
  const av::Vec3 lo(bmin[0], bmin[1], bmin[2]);
  const av::Vec3 hi(bmax[0], bmax[1], bmax[2]);
  const av::Vec3 center = (lo + hi) * 0.5f;
  const av::Vec3 size = hi - lo;
  const float maxDim = std::max({size.x, size.y, size.z});
  const float s = maxDim > 1e-6f ? (2.0f / maxDim) : 1.0f;
  const av::Mat t = av::Translate(av::Vec3(-center.x, -center.y, -center.z));
  const av::Mat sc = av::Scale(av::Vec3(s, s, s));
  const av::Mat r = t * sc;
  std::copy(r.m, r.m + 16, out);
}
}  // namespace

namespace {

// 与 camera.cpp 的 BuildViewProj 完全一致
void BuildViewProj(float aspect, float yaw, float pitch, av::Mat* outViewProj) {
  const float kFovY = 45.0f * 3.14159265358979f / 180.0f;
  const float dist = 1.0f / std::sin(kFovY * 0.5f) * 1.15f;   // radius=1
  const float cp = std::cos(pitch);
  const av::Vec3 eye(dist * cp * std::sin(yaw), dist * std::sin(pitch),
                     dist * cp * std::cos(yaw));
  const av::Mat view = av::LookAt(eye, av::Vec3(0, 0, 0), av::Vec3(0, 1, 0));
  const av::Mat proj =
      av::PerspectiveVk(kFovY, aspect, std::max(dist * 0.01f, 1e-3f), dist * 20.0f + 10.0f);
  *outViewProj = view * proj;
}

}  // namespace

int main() {
  const std::string root = "E:\\workspace\\myspace\\godot_game\\biu-biu-origin\\素材";
  av::AssetTree tree;
  if (!av::ScanAssets(root, &tree)) {
    std::printf("scan failed\n");
    return 1;
  }
  std::printf("assets=%zu\n\n", tree.assets.size());

  // 复算 viewProj 一次，打印关键元素
  av::Mat vp;
  BuildViewProj(1600.0f / 950.0f, 0.6f, 0.35f, &vp);
  std::printf("viewProj[0]=%.3f [5]=%.3f [10]=%.3f [11]=%.3f\n\n", vp.m[0], vp.m[5], vp.m[10],
              vp.m[11]);

  int checked = 0, allInView = 0;
  int fails = 0;

  for (std::size_t i = 0; i < tree.assets.size() && checked < 25; ++i) {
    if (!tree.assets[i].isGlb) continue;
    av::ModelData md = av::LoadModel(tree.assets[i].path);
    if (!md.ok() || md.vertices.empty()) {
      std::printf("[%2zu] SKIP (load fail)\n", i);
      continue;
    }
    ++checked;

    float fit[16];
    FitMatrix(md.bboxMin, md.bboxMax, fit);
    av::Mat fitM;
    std::memcpy(fitM.m, fit, sizeof(fit));

    int total = 0, vis = 0;
    float minx = 9e9f, maxx = -9e9f, miny = 9e9f, maxy = -9e9f;
    const std::size_t stride = md.vertices.size() > 3000 ? md.vertices.size() / 3000 : 1;

    for (std::size_t vi = 0; vi < md.vertices.size(); vi += stride) {
      const av::Vertex& v = md.vertices[vi];
      av::Vec3 p = fitM.TransformPoint(av::Vec3(v.px, v.py, v.pz));
      const float cx = p.x * vp.m[0] + p.y * vp.m[4] + p.z * vp.m[8] + vp.m[12];
      const float cy = p.x * vp.m[1] + p.y * vp.m[5] + p.z * vp.m[9] + vp.m[13];
      const float cz = p.x * vp.m[2] + p.y * vp.m[6] + p.z * vp.m[10] + vp.m[14];
      const float cw = p.x * vp.m[3] + p.y * vp.m[7] + p.z * vp.m[11] + vp.m[15];
      ++total;
      if (cw <= 1e-6f) continue;
      const float nx = cx / cw, ny = cy / cw, nz = cz / cw;
      if (nx >= -1.0f && nx <= 1.0f && ny >= -1.0f && ny <= 1.0f && nz >= 0.0f && nz <= 1.0f) {
        ++vis;
        minx = std::min(minx, nx);
        maxx = std::max(maxx, nx);
        miny = std::min(miny, ny);
        maxy = std::max(maxy, ny);
      }
    }

    const double pct = total ? (vis * 100.0 / total) : 0.0;
    if (pct >= 99.0) {
      ++allInView;
    } else {
      ++fails;
    }
    const std::string name = tree.assets[i].name;
    std::printf("[%2zu] %-30s verts=%-6d vis=%3.0f%% ndc=[%+.2f,%+.2f]x[%+.2f,%+.2f]%s\n", i,
                name.c_str(), total, pct, minx, maxx, miny, maxy,
                pct >= 99.0 ? "" : "  <== OUT OF VIEW");
  }

  std::printf("\n全可见 %d / %d\n", allInView, checked);
  if (fails) std::printf("失败 %d 个\n", fails);
  return fails == 0 && checked > 0 ? 0 : 2;
}

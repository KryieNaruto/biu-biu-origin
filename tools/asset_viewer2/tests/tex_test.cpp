// 贴图链路诊断：确认 glb 里的贴图能否被解出来。
#include <cstdio>
#include <string>
#include <vector>

#include "core/model_data.h"
#include "core/scanner.h"

int main() {
  const std::string root =
      "E:\\workspace\\myspace\\godot_game\\biu-biu-origin\\素材";
  av::AssetTree tree;
  if (!av::ScanAssets(root, &tree)) {
    std::printf("scan failed\n");
    return 1;
  }
  std::printf("assets=%zu\n", tree.assets.size());

  int checked = 0;
  int withTextures = 0;
  int decodedOk = 0;
  int decodedFail = 0;

  for (std::size_t i = 0; i < tree.assets.size() && checked < 40; ++i) {
    if (!tree.assets[i].isGlb) continue;
    ++checked;
    av::ModelData md = av::LoadModel(tree.assets[i].path);
    if (!md.ok()) {
      std::printf("[%2d] LOAD FAIL %s : %s\n", (int)i, tree.assets[i].name.c_str(),
                  md.error.c_str());
      continue;
    }
    if (!md.textures.empty()) ++withTextures;
    int okCount = 0, failCount = 0;
    int maxW = 0, maxH = 0;
    for (const auto& t : md.textures) {
      if (t.ok) {
        ++okCount;
        ++decodedOk;
        if (t.previewW > maxW) maxW = t.previewW;
        if (t.previewH > maxH) maxH = t.previewH;
      } else {
        ++failCount;
        ++decodedFail;
      }
    }
    const std::string name = tree.assets[i].name;
    std::printf("[%2d] %-30s tex=%zu mat=%zu prims=%zu verts=%zu idx=%zu",
                (int)i, name.c_str(), md.textures.size(), md.materials.size(),
                md.primitives.size(), md.vertices.size(), md.indices.size());
    for (const auto& pr : md.primitives) {
      std::printf(" [%u+%u m%d]", pr.indexStart, pr.indexCount, pr.material);
    }
    for (std::size_t mi = 0; mi < md.materials.size() && mi < 4; ++mi) {
      const auto& m2 = md.materials[mi];
      std::printf("      mat%zu baseColor=[%.4f %.4f %.4f %.4f] tex=%d\n", mi,
                  m2.baseColor[0], m2.baseColor[1], m2.baseColor[2], m2.baseColor[3],
                  m2.baseColorTex);
    }
    std::printf("\n");
  }

  std::printf("\nchecked=%d withTextures=%d decodedOk=%d decodedFail=%d\n", checked, withTextures,
              decodedOk, decodedFail);
  return 0;
}

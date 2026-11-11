// 贴图解码与预览烘焙 —— 纯 CPU，不依赖图形 API。
//
// 为什么需要预览版：glb 内嵌图常是 512~2048 的图集，全尺寸图集 x74 张会吃掉
// 数百 MB。烘焙成最长边 256px 的预览图后，单个 256KB，总量约 18MB。
//
// 为什么是 256 而不是更小：模型 UV 通常只占图集的一小块（实测 Anne 只占 7.24%），
// 压到 32px 后角色实际可用贴图只剩 8x9 像素，必然糊成纯色 —— 这是旧版
// 「模型没有纹理」的根因。256px 下同一角色有 64x73 像素，信息量 64 倍。
#pragma once

#include <cstdint>
#include <string>
#include <vector>

#include "core/model_data.h"
#include "loaders/wic_util.h"

namespace av {
namespace tex {

// 预览图最长边（px）
constexpr int kPreviewMaxEdge = 256;

// 全部预览图的进程级内存上限；逼近时逐级降到 128/64/32
constexpr std::size_t kPreviewBudgetBytes = static_cast<std::size_t>(96) * 1024 * 1024;

std::size_t PreviewBytesInUse();

// 从内存字节解码（PNG/JPEG/...）并烘焙预览，填充 TextureInfo
bool BakeFromMemory(const std::string& name, const unsigned char* data, std::size_t size,
                    TextureInfo* out);

// 从已解码的 Bitmap 烘焙预览（不改动 src）
bool BakeFromBitmap(const img::Bitmap& src, TextureInfo* out);

// 双线性采样：uv 按 glTF 约定（原点左下）
void SampleRgba(const unsigned char* rgba, int w, int h, float u, float v, float outRGBA[4]);
void SamplePreview(const TextureInfo& t, float u, float v, float outRGBA[4]);

// 无贴图时的兜底底色：按名字哈希出一个低饱和色（不是随机灰！）
void FallbackColorForName(const std::string& name, float outRGB[3]);

}  // namespace tex
}  // namespace av

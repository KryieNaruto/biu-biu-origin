// PNG 落盘（诊断用，不依赖第三方库）。
// 只支持 RGBA8、无滤波、zlib 存储块（stored deflate）—— 体积大一点无所谓，
// 目的是「能把交换链读回来的人眼可看的文件」，不是发布级压缩。
#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace av {
namespace shot {

bool WritePngRgba(const std::string& utf8Path, const std::uint8_t* rgba, int w, int h);

}  // namespace shot
}  // namespace av

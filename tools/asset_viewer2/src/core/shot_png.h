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

// 读回 WritePngRgba 写出的文件（诊断用：直接量**用户看到的那张图**）。
// 只解本模块自己能写的格式（8bit RGBA、filter=0、stored deflate）；
// 其它压缩方式/滤波类型会返回 false 而不是猜。
bool ReadPngRgba(const std::string& utf8Path, std::vector<std::uint8_t>* outRgba, int* outW,
                 int* outH);

}  // namespace shot
}  // namespace av

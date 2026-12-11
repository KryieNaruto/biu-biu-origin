#include "core/shot_png.h"

#include <cstdio>
#include <cstring>

#include <windows.h>

namespace av {
namespace shot {
namespace {

std::uint32_t Crc32(const std::uint8_t* data, std::size_t n, std::uint32_t crc = 0xFFFFFFFFu) {
  static std::uint32_t table[256];
  static bool init = false;
  if (!init) {
    for (std::uint32_t i = 0; i < 256; ++i) {
      std::uint32_t c = i;
      for (int k = 0; k < 8; ++k) c = (c & 1) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
      table[i] = c;
    }
    init = true;
  }
  for (std::size_t i = 0; i < n; ++i) crc = table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
  return crc;
}

void PutBE32(std::vector<std::uint8_t>* v, std::uint32_t x) {
  v->push_back(static_cast<std::uint8_t>(x >> 24));
  v->push_back(static_cast<std::uint8_t>(x >> 16));
  v->push_back(static_cast<std::uint8_t>(x >> 8));
  v->push_back(static_cast<std::uint8_t>(x));
}

void Chunk(std::vector<std::uint8_t>* out, const char type[4],
           const std::vector<std::uint8_t>& data) {
  PutBE32(out, static_cast<std::uint32_t>(data.size()));
  const std::size_t start = out->size();
  out->insert(out->end(), type, type + 4);
  out->insert(out->end(), data.begin(), data.end());
  const std::uint32_t crc = Crc32(out->data() + start, out->size() - start) ^ 0xFFFFFFFFu;
  PutBE32(out, crc);
}

}  // namespace

bool WritePngRgba(const std::string& utf8Path, const std::uint8_t* rgba, int w, int h) {
  if (!rgba || w <= 0 || h <= 0) return false;

  // 原始扫描线：每行前 1 字节 filter=0
  std::vector<std::uint8_t> raw;
  raw.reserve(static_cast<std::size_t>(h) * (static_cast<std::size_t>(w) * 4 + 1));
  for (int y = 0; y < h; ++y) {
    raw.push_back(0);
    raw.insert(raw.end(), rgba + static_cast<std::size_t>(y) * w * 4,
               rgba + static_cast<std::size_t>(y + 1) * w * 4);
  }

  // zlib：2 字节头 + 存储块 + adler32
  std::vector<std::uint8_t> z;
  z.push_back(0x78);
  z.push_back(0x01);
  std::size_t pos = 0;
  while (pos < raw.size()) {
    const std::size_t n = std::min<std::size_t>(65535, raw.size() - pos);
    z.push_back(pos + n >= raw.size() ? 1 : 0);   // BFINAL
    z.push_back(static_cast<std::uint8_t>(n & 0xFF));
    z.push_back(static_cast<std::uint8_t>(n >> 8));
    z.push_back(static_cast<std::uint8_t>((~n) & 0xFF));
    z.push_back(static_cast<std::uint8_t>(((~n) >> 8) & 0xFF));
    z.insert(z.end(), raw.begin() + static_cast<std::ptrdiff_t>(pos),
             raw.begin() + static_cast<std::ptrdiff_t>(pos + n));
    pos += n;
  }
  std::uint32_t a = 1, b = 0;
  for (std::uint8_t c : raw) {
    a = (a + c) % 65521;
    b = (b + a) % 65521;
  }
  PutBE32(&z, (b << 16) | a);

  std::vector<std::uint8_t> png = {0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A};
  std::vector<std::uint8_t> ihdr;
  PutBE32(&ihdr, static_cast<std::uint32_t>(w));
  PutBE32(&ihdr, static_cast<std::uint32_t>(h));
  ihdr.push_back(8);   // bit depth
  ihdr.push_back(6);   // RGBA
  ihdr.push_back(0);
  ihdr.push_back(0);
  ihdr.push_back(0);
  Chunk(&png, "IHDR", ihdr);
  Chunk(&png, "IDAT", z);
  Chunk(&png, "IEND", {});

  // 宽字符写盘：路径里有中文时 fopen 会失败
  const int wn = ::MultiByteToWideChar(CP_UTF8, 0, utf8Path.c_str(), -1, nullptr, 0);
  if (wn <= 0) return false;
  std::wstring wp(static_cast<std::size_t>(wn), L'\0');
  ::MultiByteToWideChar(CP_UTF8, 0, utf8Path.c_str(), -1, &wp[0], wn);
  HANDLE fh = ::CreateFileW(wp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                            FILE_ATTRIBUTE_NORMAL, nullptr);
  if (fh == INVALID_HANDLE_VALUE) return false;
  DWORD written = 0;
  const bool ok = ::WriteFile(fh, png.data(), static_cast<DWORD>(png.size()), &written, nullptr) &&
                  written == png.size();
  ::CloseHandle(fh);
  return ok;
}

bool ReadPngRgba(const std::string& utf8Path, std::vector<std::uint8_t>* outRgba, int* outW,
                 int* outH) {
  if (!outRgba || !outW || !outH) return false;
  // 宽字符读盘：与写盘同理，路径里有中文时 fopen 会失败。
  const int wn = ::MultiByteToWideChar(CP_UTF8, 0, utf8Path.c_str(), -1, nullptr, 0);
  if (wn <= 0) return false;
  std::wstring wp(static_cast<std::size_t>(wn), L'\0');
  ::MultiByteToWideChar(CP_UTF8, 0, utf8Path.c_str(), -1, &wp[0], wn);
  HANDLE fh = ::CreateFileW(wp.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                            FILE_ATTRIBUTE_NORMAL, nullptr);
  if (fh == INVALID_HANDLE_VALUE) return false;
  LARGE_INTEGER size{};
  std::vector<std::uint8_t> buf;
  if (::GetFileSizeEx(fh, &size) && size.QuadPart > 0 && size.QuadPart < (1LL << 28)) {
    buf.resize(static_cast<std::size_t>(size.QuadPart));
    DWORD got = 0;
    if (!::ReadFile(fh, buf.data(), static_cast<DWORD>(buf.size()), &got, nullptr) ||
        got != buf.size()) {
      buf.clear();
    }
  }
  ::CloseHandle(fh);
  if (buf.size() < 8 + 25) return false;
  static const std::uint8_t kSig[8] = {0x89, 'P', 'N', 'G', 0x0D, 0x0A, 0x1A, 0x0A};
  if (std::memcmp(buf.data(), kSig, 8) != 0) return false;

  auto be32 = [&](std::size_t o) -> std::uint32_t {
    return (std::uint32_t(buf[o]) << 24) | (std::uint32_t(buf[o + 1]) << 16) |
           (std::uint32_t(buf[o + 2]) << 8) | std::uint32_t(buf[o + 3]);
  };

  int w = 0, h = 0;
  std::vector<std::uint8_t> zdata;
  std::size_t o = 8;
  while (o + 8 <= buf.size()) {
    const std::uint32_t len = be32(o);
    const char* type = reinterpret_cast<const char*>(&buf[o + 4]);
    if (o + 12 + len > buf.size()) return false;
    const std::uint8_t* data = &buf[o + 8];
    if (std::memcmp(type, "IHDR", 4) == 0 && len >= 13) {
      w = static_cast<int>(be32(o + 8));
      h = static_cast<int>(be32(o + 12));
      // bitdepth=8、colortype=6(RGBA)、无隔行
      if (data[8] != 8 || data[9] != 6 || data[12] != 0) return false;
    } else if (std::memcmp(type, "IDAT", 4) == 0) {
      zdata.insert(zdata.end(), data, data + len);
    } else if (std::memcmp(type, "IEND", 4) == 0) {
      break;
    }
    o += 12 + len;
  }
  if (w <= 0 || h <= 0 || zdata.size() < 6) return false;
  // zlib 头 2 字节 + 尾部 adler32 4 字节
  const std::size_t bodyEnd = zdata.size() - 4;
  std::size_t p = 2;
  const std::size_t stride = static_cast<std::size_t>(w) * 4 + 1;
  std::vector<std::uint8_t> raw;
  raw.reserve(stride * static_cast<std::size_t>(h));
  while (p < bodyEnd) {
    const std::uint8_t hdr = zdata[p];
    if ((hdr >> 1) & 0x03) return false;   // 只支持 stored 块
    if (p + 5 > bodyEnd) return false;
    const std::uint32_t n = std::uint32_t(zdata[p + 1]) | (std::uint32_t(zdata[p + 2]) << 8);
    if (p + 5 + n > bodyEnd) return false;
    raw.insert(raw.end(), zdata.begin() + static_cast<std::ptrdiff_t>(p + 5),
               zdata.begin() + static_cast<std::ptrdiff_t>(p + 5 + n));
    p += 5 + n;
    if (hdr & 0x01) break;
  }
  if (raw.size() < stride * static_cast<std::size_t>(h)) return false;
  outRgba->resize(static_cast<std::size_t>(w) * static_cast<std::size_t>(h) * 4);
  for (int y = 0; y < h; ++y) {
    const std::uint8_t* row = &raw[static_cast<std::size_t>(y) * stride];
    if (row[0] != 0) return false;   // 只支持 filter=0
    std::memcpy(&(*outRgba)[static_cast<std::size_t>(y) * w * 4], row + 1,
                static_cast<std::size_t>(w) * 4);
  }
  *outW = w;
  *outH = h;
  return true;
}

}  // namespace shot
}  // namespace av

// WIC 图像解码 —— Windows 系统自带（windowscodecs.dll），零第三方依赖。
// 把 PNG/JPEG 字节流解码成 RGBA8，并按最长边缩放。
#include <windows.h>
#include <wincodec.h>

#include <cstring>
#include <vector>

namespace av {

bool WicDecodeToRGBA(const std::uint8_t* bytes, std::size_t size, int maxEdge,
                     int& outW, int& outH, std::vector<std::uint8_t>& outRGBA) {
  outW = outH = 0;
  outRGBA.clear();

  static bool comInit = false;
  if (!comInit) {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    comInit = true;
  }

  IWICImagingFactory* factory = nullptr;
  if (FAILED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
                              IID_PPV_ARGS(&factory)))) {
    return false;
  }

  IWICStream* stream = nullptr;
  bool ok = false;
  IWICBitmapDecoder* decoder = nullptr;
  IWICBitmapFrameDecode* frame = nullptr;
  IWICFormatConverter* converter = nullptr;
  IWICBitmapScaler* scaler = nullptr;

  do {
    if (FAILED(factory->CreateStream(&stream))) break;
    if (FAILED(stream->InitializeFromMemory(const_cast<BYTE*>(bytes),
                                            static_cast<DWORD>(size)))) break;
    if (FAILED(factory->CreateDecoderFromStream(stream, nullptr, WICDecodeMetadataCacheOnDemand,
                                                &decoder))) break;
    if (FAILED(decoder->GetFrame(0, &frame))) break;

    UINT w = 0, h = 0;
    if (FAILED(frame->GetSize(&w, &h)) || w == 0 || h == 0) break;

    if (FAILED(factory->CreateFormatConverter(&converter))) break;
    if (FAILED(converter->Initialize(frame, GUID_WICPixelFormat32bppRGBA,
                                     WICBitmapDitherTypeNone, nullptr, 0.0,
                                     WICBitmapPaletteTypeCustom))) break;

    IWICBitmapSource* source = converter;
    if (FAILED(converter->QueryInterface(IID_PPV_ARGS(&source)))) break;

    // 按最长边缩放
    UINT outx = w, outy = h;
    if (maxEdge > 0 && (static_cast<int>(w) > maxEdge || static_cast<int>(h) > maxEdge)) {
      if (w >= h) {
        outx = maxEdge;
        outy = static_cast<UINT>(h * maxEdge / w);
      } else {
        outy = maxEdge;
        outx = static_cast<UINT>(w * maxEdge / h);
      }
      if (outx == 0) outx = 1;
      if (outy == 0) outy = 1;
      if (FAILED(factory->CreateBitmapScaler(&scaler))) break;
      if (FAILED(scaler->Initialize(converter, outx, outy, WICBitmapInterpolationModeFant))) break;
      IWICBitmapSource* scaled = nullptr;
      if (FAILED(scaler->QueryInterface(IID_PPV_ARGS(&scaled)))) break;
      source = scaled;   // 由 scaler 持有引用
    }

    const UINT stride = outx * 4;
    outRGBA.resize(static_cast<std::size_t>(stride) * outy);
    if (FAILED(source->CopyPixels(nullptr, stride, static_cast<UINT>(outRGBA.size()),
                                  outRGBA.data()))) break;

    outW = static_cast<int>(outx);
    outH = static_cast<int>(outy);
    ok = true;
  } while (false);

  if (scaler) scaler->Release();
  if (converter) converter->Release();
  if (frame) frame->Release();
  if (decoder) decoder->Release();
  if (stream) stream->Release();
  factory->Release();

  if (!ok) {
    outRGBA.clear();
    outW = outH = 0;
  }
  return ok;
}

}  // namespace av

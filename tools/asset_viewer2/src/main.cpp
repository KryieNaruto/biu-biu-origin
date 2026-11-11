// 素材查看器 2 入口。
//
// 用法：asset_viewer2.exe [素材根目录]
// 不带参数时使用工程内的「素材」目录。
#include <windows.h>
#include <shellapi.h>
#include <dbghelp.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>

#include "app.h"
#include "loaders/wic_util.h"

namespace {

// 取 exe 所在目录（末尾带 '\'）
std::string ExeDir() {
  wchar_t buf[MAX_PATH] = {0};
  GetModuleFileNameW(nullptr, buf, MAX_PATH);
  std::wstring w(buf);
  const std::size_t slash = w.find_last_of(L"\\/");
  if (slash != std::wstring::npos) w = w.substr(0, slash + 1);
  return av::img::Utf8(w);
}

bool DirExistsUtf8(const std::string& utf8Path) {
  const std::wstring w = av::img::Wide(utf8Path);
  const DWORD attr = GetFileAttributesW(w.c_str());
  return attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_DIRECTORY);
}

// 从 exe 目录向上找「素材」目录
std::string FindDefaultAssetRoot() {
  std::string dir = ExeDir();
  // 最多向上 6 级
  for (int i = 0; i < 6; ++i) {
    const std::string candidate = dir + "素材";
    if (DirExistsUtf8(candidate)) return candidate;
    if (dir.size() < 2) break;
    const std::size_t slash = dir.find_last_of("\\/", dir.size() - 2);
    if (slash == std::string::npos || slash < 2) break;
    dir = dir.substr(0, slash + 1);
  }
  return std::string();
}

// 崩溃时把异常代码与出错地址写进 av2_crash.log。
//
// 为什么需要它：--selftest-anim 会以 0xC0000005 静默退出，Windows 事件日志
// 只给出「模块 unknown / 偏移 0x0」——那是 Windows 对「通过空函数指针
// 跳转」的通用描述，毫无定位价值。
//
// 过滤器里**只做**两件事：取异常记录、写文件。绝不调用 CaptureStackBackTrace：
// 它在异常上下文里的 IAT 槽位可能尚未解析，过滤器二次崩溃就把真正的
// 故障地址也一起吞掉了（这里踩过：过滤器自身在 0x255F 处跳空）。
// 需要栈时另行用外部调试器，不把风险放进故障路径里。
LONG WINAPI CrashFilter(EXCEPTION_POINTERS* info) {
  if (info && info->ExceptionRecord) {
    const EXCEPTION_RECORD* er = info->ExceptionRecord;
    FILE* f = std::fopen("av2_crash.log", "w");
    if (f) {
      std::fprintf(f, "code=0x%08lX address=%p\n",
                   static_cast<unsigned long>(er->ExceptionCode),
                   static_cast<void*>(er->ExceptionAddress));
      fflush(f);
      std::fclose(f);
    }
    // 二次记录：把故障地址解析成「模块 + 偏移 + 函数/源码行」。
    // 这一段是整个诊断里最有价值的一步 —— 只给一个裸地址时，release 构建
    // 没有 PDB，根本不知道崩在哪个函数；有符号化后能直接落到源码行。
    // 本程序是 /MD 的动态 CRT，kernel32 的 ws2_32 依赖已加载，
    // SymInitialize 在故障路径里可安全调用（只做内存/文件映射）。
    char detail[1024] = {0};
    DWORD64 disp = 0;
    const DWORD64 addr = reinterpret_cast<DWORD64>(er->ExceptionAddress);
    if (SymInitialize(GetCurrentProcess(), nullptr, TRUE)) {
      SymSetOptions(SYMOPT_LOAD_LINES | SYMOPT_UNDNAME | SYMOPT_DEFERRED_LOADS);
      IMAGEHLP_LINE64 line{};
      line.SizeOfStruct = sizeof(line);
      DWORD lineDisp = 0;
      char buf[sizeof(SYMBOL_INFO) + 256] = {0};
      SYMBOL_INFO* sym = reinterpret_cast<SYMBOL_INFO*>(buf);
      sym->SizeOfStruct = sizeof(SYMBOL_INFO);
      sym->MaxNameLen = 256;
      const char* fname = "?";
      if (SymFromAddr(GetCurrentProcess(), addr, &disp, sym)) fname = sym->Name;
      if (SymGetLineFromAddr64(GetCurrentProcess(), addr, &lineDisp, &line)) {
        std::snprintf(detail, sizeof(detail), "sym=%s+0x%llX at %s:%lu (off 0x%lX)",
                      fname, static_cast<unsigned long long>(disp), line.FileName,
                      static_cast<unsigned long>(line.LineNumber),
                      static_cast<unsigned long>(lineDisp));
      } else {
        std::snprintf(detail, sizeof(detail), "sym=%s+0x%llX (no line info)", fname,
                      static_cast<unsigned long long>(disp));
      }
      {
        // 故障地址处的机器码（32 字节）：有地址 + 字节就能离线反汇编定位，
        // 即使没有 PDB、即使 release 全部被内联也能读出来。
        const unsigned char* p = reinterpret_cast<const unsigned char*>(er->ExceptionAddress);
        char hex[128] = {0};
        std::size_t used = 0;
        for (int i = 0; i < 32 && used + 4 < sizeof(hex); ++i) {
          used += static_cast<std::size_t>(std::snprintf(hex + used, sizeof(hex) - used, "%02X ", p[i]));
        }
        f = std::fopen("av2_crash.log", "a");
        if (f) {
          std::fprintf(f, "bytes=%s\n", hex);
          std::fclose(f);
        }
      }
      // 调用栈（过滤掉本过滤器自身与系统帧，只留前 8 层的模块内偏移）
      {
        void* frames[16] = {0};
        const USHORT n = CaptureStackBackTrace(0, 16, frames, nullptr);
        f = std::fopen("av2_crash.log", "a");
        if (f) {
          std::fprintf(f, "backtrace(%u):\n", static_cast<unsigned>(n));
          for (USHORT i = 0; i < n; ++i) {
            DWORD64 d2 = 0;
            char buf2[sizeof(SYMBOL_INFO) + 256] = {0};
            SYMBOL_INFO* s2 = reinterpret_cast<SYMBOL_INFO*>(buf2);
            s2->SizeOfStruct = sizeof(SYMBOL_INFO);
            s2->MaxNameLen = 256;
            if (SymFromAddr(GetCurrentProcess(), reinterpret_cast<DWORD64>(frames[i]), &d2, s2)) {
              std::fprintf(f, "  [%u] %s+0x%llX\n", static_cast<unsigned>(i), s2->Name,
                           static_cast<unsigned long long>(d2));
            } else {
              std::fprintf(f, "  [%u] %p\n", static_cast<unsigned>(i), frames[i]);
            }
          }
          std::fclose(f);
        }
      }
      HMODULE mod = nullptr;
      if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                                 GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                             reinterpret_cast<LPCWSTR>(er->ExceptionAddress), &mod)) {
        wchar_t modPath[MAX_PATH] = {0};
        GetModuleFileNameW(mod, modPath, MAX_PATH);
        char narrow[MAX_PATH * 2] = {0};
        WideCharToMultiByte(CP_UTF8, 0, modPath, -1, narrow, sizeof(narrow) - 1, nullptr, nullptr);
        char modName[MAX_PATH] = {0};
        std::snprintf(modName, sizeof(modName), "%s", narrow);
        const char* slash = std::strrchr(modName, '\\');
        f = std::fopen("av2_crash.log", "a");
        if (f) {
          std::fprintf(f, "module=%s offset=0x%llX\n%s\n",
                       slash ? slash + 1 : modName,
                       static_cast<unsigned long long>(
                           addr - reinterpret_cast<DWORD64>(mod)),
                       detail);
          std::fclose(f);
        }
      }
    }
  }
  return EXCEPTION_EXECUTE_HANDLER;
}

}  // namespace

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
  SetUnhandledExceptionFilter(CrashFilter);
  // 控制台日志（便于诊断）：GUI 程序没有控制台，写到文件
  std::string root;
  int stress = 0;
  bool selftestCamera = false;
  bool selftestThumb = false;
  bool selftestAnim = false;
  int selftestAnimFrames = 240;
  // 截图模式（--shot=<png>）：把交换链读回成 PNG 后退出，用于「画面即证据」的诊断。
  std::string shotPath;
  std::string shotAsset;
  int shotFrames = 3;
  {
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv) {
      for (int i = 1; i < argc; ++i) {
        const std::wstring a(argv[i]);
        if (a == L"--stress" && i + 1 < argc) {
          stress = _wtoi(argv[i + 1]);
          ++i;
        } else if (a == L"--selftest-camera") {
          selftestCamera = true;
        } else if (a.rfind(L"--shot=", 0) == 0) {
          shotPath = av::img::Utf8(a.substr(7).c_str());
        } else if (a.rfind(L"--shot-asset=", 0) == 0) {
          shotAsset = av::img::Utf8(a.substr(13).c_str());
        } else if (a.rfind(L"--shot-frames=", 0) == 0) {
          shotFrames = _wtoi(a.substr(14).c_str());
        } else if (a == L"--selftest-thumb") {
          selftestThumb = true;
        } else if (a == L"--selftest-anim") {
          selftestAnim = true;
          // 可选帧数：--selftest-anim 600
          if (i + 1 < argc && argv[i + 1][0] != L'-') {
            selftestAnimFrames = _wtoi(argv[i + 1]);
            ++i;
          }
        } else if (root.empty()) {
          root = av::img::Utf8(argv[i]);
        }
      }
      LocalFree(argv);
    }
  }
  if (root.empty()) root = FindDefaultAssetRoot();
  if (root.empty()) {
    MessageBoxW(nullptr, L"找不到素材目录，请把 asset_viewer2.exe 放在工程目录下运行。",
                L"素材查看器 2", MB_OK | MB_ICONERROR);
    return 1;
  }

  av::App app;
  if (stress > 0) app.EnableSwitchStress(stress);
  if (selftestCamera) app.EnableCameraSelfTest();
  if (selftestThumb) app.EnableThumbSelfTest();
  if (selftestAnim) app.EnableAnimSelfTest(selftestAnimFrames);
  if (!shotPath.empty()) app.EnableShot(shotPath, shotAsset, shotFrames);
  if (!app.Init(root)) {
    MessageBoxW(nullptr, L"初始化失败（Vulkan 不可用或着色器缺失），详见 av2.log。",
                L"素材查看器 2", MB_OK | MB_ICONERROR);
    return 1;
  }
  const int runCode = app.Run();
  app.Shutdown();
  return runCode;
}

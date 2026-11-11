cmake_minimum_required(VERSION 3.20)
project(asset_viewer2 LANGUAGES CXX C)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(MSVC)
  add_compile_options(/utf-8 /W3 /MP /permissive-)
  add_compile_definitions(NOMINMAX WIN32_LEAN_AND_MEAN _CRT_SECURE_NO_WARNINGS)
endif()

# ---------------------------------------------------------------------------
# 三方依赖（全部来自本机 Mine 工程的依赖池，不联网）
set(MINE_ROOT "E:/workspace/myspace/Mine" CACHE PATH "Mine 工程根目录")
set(VULKAN_SDK "D:/env/VulkanSDK/1.4.357.0" CACHE PATH "Vulkan SDK")

# cgltf：单头文件，随工程携带
# ImGui：**随工程携带 docking 分支**（third_party/imgui，官方 docking 分支 v1.93.1 WIP）
#   为什么不用 Mine/EasyPainter 的那份：那份是 master 分支，没有 DockSpace/DockBuilder
#   等停靠 API，做不了可拖拽的多面板布局。docking 分支是官方维护的同一份代码库，
#   只是多一套停靠实现，接口向后兼容。
# 注意 FORCE：这是个 CACHE 变量，老 build 目录里可能缓存着指向别处的旧路径。
#   不加 FORCE 的话 set(... CACHE ...) 会静默保留旧值，表现为「明明改了 CMakeLists，
#   编译却仍然用老 ImGui，报一堆 DockBuilder 未声明」。路径是工程内部的，强制覆盖无副作用。
set(IMGUI_DIR "${CMAKE_CURRENT_SOURCE_DIR}/third_party/imgui" CACHE PATH "ImGui 源码目录" FORCE)
set(GLFW_DIR "${MINE_ROOT}/third_party/_install/glfw-3.4/release" CACHE PATH "GLFW 安装目录")

if(NOT EXISTS "${IMGUI_DIR}/imgui.cpp")
  message(FATAL_ERROR "ImGui 未找到: ${IMGUI_DIR}")
endif()
# 停靠布局是本工具 UI 的基础能力，缺了就直接在配置阶段报错，别等到编译期一堆未定义符号。
if(NOT EXISTS "${IMGUI_DIR}/imgui_internal.h")
  message(FATAL_ERROR "ImGui 未找到: ${IMGUI_DIR}")
endif()
if(NOT EXISTS "${GLFW_DIR}/include/GLFW/glfw3.h")
  message(FATAL_ERROR "GLFW 鏈壘鍒? ${GLFW_DIR}")
endif()
if(NOT EXISTS "${VULKAN_SDK}/Include/vulkan/vulkan.h")
  message(FATAL_ERROR "Vulkan SDK 鏈壘鍒? ${VULKAN_SDK}")
endif()

# ---------------------------------------------------------------------------
# 静态库：av_core（加载器 + 贴图，纯 CPU，无图形 API）
add_library(av_core STATIC
  src/core/model_data.cpp
  src/core/anim.cpp
  src/loaders/loader.cpp
  src/loaders/gltf_loader.cpp
  src/loaders/fbx_loader.cpp
  src/loaders/fbx_adapter.cpp
  src/loaders/fbx_loader2.cpp
  src/loaders/texture.cpp
  src/loaders/wic_util.cpp
  src/loaders/wic_decode.cpp
  src/core/scanner.cpp
  src/core/shot_png.cpp
  src/ui/asset_cache.cpp
)
target_include_directories(av_core PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}/src)
target_include_directories(av_core PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/third_party)
target_link_libraries(av_core PUBLIC
  windowscodecs ole32 oleaut32 shlwapi advapi32 shell32
)

# ---------------------------------------------------------------------------
# 静态库：av_gpu（Vulkan 上下文 + 渲染管线 + 相机）
add_library(av_gpu STATIC
  src/gpu/vk_context.cpp
  src/gpu/vk_pipeline.cpp
  src/gpu/camera.cpp
  src/gpu/thumb_renderer.cpp
)
target_include_directories(av_gpu PUBLIC
  ${CMAKE_CURRENT_SOURCE_DIR}/src
  ${VULKAN_SDK}/Include
  ${GLFW_DIR}/include
)
target_link_directories(av_gpu PUBLIC ${VULKAN_SDK}/Lib ${GLFW_DIR}/lib)
target_link_libraries(av_gpu PUBLIC av_core vulkan-1 glfw3)

# ---------------------------------------------------------------------------
# 静态库：imgui（官方 + Vulkan/GLFW 后端）
add_library(av_imgui STATIC
  ${IMGUI_DIR}/imgui.cpp
  ${IMGUI_DIR}/imgui_draw.cpp
  ${IMGUI_DIR}/imgui_tables.cpp
  ${IMGUI_DIR}/imgui_widgets.cpp
  ${IMGUI_DIR}/backends/imgui_impl_glfw.cpp
  ${IMGUI_DIR}/backends/imgui_impl_vulkan.cpp
)
target_include_directories(av_imgui PUBLIC ${IMGUI_DIR} ${IMGUI_DIR}/backends)
target_include_directories(av_imgui PRIVATE ${VULKAN_SDK}/Include ${GLFW_DIR}/include)
target_compile_definitions(av_imgui PUBLIC IMGUI_DEFINE_MATH_OPERATORS)

# ---------------------------------------------------------------------------
# 可执行文件：asset_viewer2（Vulkan + ImGui 主程序）
# ---------------------------------------------------------------------------
if(EXISTS "${CMAKE_CURRENT_SOURCE_DIR}/src/main.cpp")
  add_executable(asset_viewer2 WIN32
    src/main.cpp
    src/app.cpp
    src/ui/ui_main.cpp
  )
  target_include_directories(asset_viewer2 PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}/src
    ${CMAKE_CURRENT_SOURCE_DIR}/third_party
  )
  target_link_libraries(asset_viewer2 PRIVATE
    av_gpu av_imgui
    # main.cpp 的崩溃过滤器用到 StackWalk/Sym* 系列，dbghelp 必须自己链接。
    # 以前这一条只在手写的 step2a.bat 里存在，一旦重新生成构建脚本就丢，
    # 表现为 LNK2019 __imp_SymInitialize —— 把它放回 CMakeLists 才是真源头。
    dbghelp
  )

  # 保留符号与 PDB，崩溃日志才能把地址还原成函数名。
  # 不能用 /OPT:ICF：相同函数体被折叠后，回溯里的名字会指错。
  if(MSVC)
    target_link_options(asset_viewer2 PRIVATE /DEBUG /OPT:NOICF)
  endif()

  add_custom_command(TARGET asset_viewer2 POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_directory
            ${CMAKE_CURRENT_SOURCE_DIR}/shaders $<TARGET_FILE_DIR:asset_viewer2>/shaders
  )

  # ---- 着色器编译（glslc -> .spv）---------------------------------------
  # 必须放在 copy_directory 之后：先拷贝 .vert/.frag 源码，再就地编译成 .spv。
  # 以前 .spv 产物被误提交进 shaders/ 源码目录，每次 POST_BUILD 都用旧 spv 覆盖掉新编译的结果，
  # 导致「改了 shader 但画面不变」。
  find_program(GLSLC_EXECUTABLE
    NAMES glslc
    HINTS ENV VULKAN_SDK
    PATH_SUFFIXES Bin bin
  )
  if(GLSLC_EXECUTABLE)
    message(STATUS "glslc: ${GLSLC_EXECUTABLE}")
    foreach(shader_vert IN ITEMS model)
      add_custom_command(TARGET asset_viewer2 POST_BUILD
        COMMAND ${GLSLC_EXECUTABLE} -fshader-stage=vert
                ${CMAKE_CURRENT_SOURCE_DIR}/shaders/${shader_vert}.vert
                -o $<TARGET_FILE_DIR:asset_viewer2>/shaders/${shader_vert}.vert.spv
        COMMAND ${GLSLC_EXECUTABLE} -fshader-stage=frag
                ${CMAKE_CURRENT_SOURCE_DIR}/shaders/${shader_vert}.frag
                -o $<TARGET_FILE_DIR:asset_viewer2>/shaders/${shader_vert}.frag.spv
        COMMENT "glslc ${shader_vert}.vert/.frag"
      )
    endforeach()
  else()
    message(WARNING "glslc not found (VULKAN_SDK env?). Shaders must be built manually.")
  endif()
endif()

# ---------------------------------------------------------------------------
# 控制台工具：loader_test（验证加载层，无图形依赖）
# ---------------------------------------------------------------------------
add_executable(loader_test tests/loader_test.cpp)
target_include_directories(loader_test PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/src)
target_link_libraries(loader_test PRIVATE av_core)

# ---------------------------------------------------------------------------
# 诊断工具：tex_test（检查贴图解码链路）
# ---------------------------------------------------------------------------
add_executable(tex_test tests/tex_test.cpp)
target_link_libraries(tex_test PRIVATE av_core)

add_executable(render_test tests/render_test.cpp)
target_link_libraries(render_test PRIVATE av_core)
add_executable(probe_one tests/probe_one.cpp)
target_link_libraries(probe_one PRIVATE av_core)

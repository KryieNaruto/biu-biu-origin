// ModelData 的实现部分（目前只有包围盒重算，声明在头文件里以免内联爆炸）
#include "core/model_data.h"

#include "core/math3d.h"

namespace av {

// 实现已内联在头文件（RecomputeBounds），此文件保留给未来扩展。
// 保留此编译单元是为了让增量构建时改动 model_data 相关逻辑有落点。

}  // namespace av

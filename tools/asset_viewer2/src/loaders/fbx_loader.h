// fbx_loader.h —— FBX 二进制解析入口（旧版解析器，经实测 70/70 通过）
//
// 本模块输出的 ModelData 位于 av::legacy 命名空间（见 legacy_model_shim.h），
// 由 fbx_adapter.cpp 转换成新版 av::ModelData 供渲染使用。
//
// 反向依赖（fbx_loader2.cpp 复用）：fbx_loader2 不重新实现二进制解析，而是
// 复用这里的 FProp / FNode 结构与 FbxReader::parse，再在语义层上做
// BindPose / Deformer / Cluster / AnimationStack 的解读。
// 因此这三个符号必须保留在 av::legacy 命名空间里（不能塞进匿名命名空间）。
#pragma once

#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include "legacy_model_shim.h"

namespace av {
namespace legacy {

// 解析 FBX 二进制（7200 / 7400 / 7500 均支持，ASCII FBX 不支持，返回 false）。
// utf8Path: UTF-8 路径（中文路径必须能打开）。任何畸形数据都不抛异常。
bool LoadFBX(const std::string& utf8Path, ModelData* out);

// ===========================================================================
// 二进制节点树（fbx_loader2.cpp 的语义层直接消费）
// ===========================================================================

// FBX 属性值（P 记录 / 数组 / 字符串 / 二进制块各一种）
struct FProp {
    enum Kind { Null, Bool, I8, I16, I32, I64, F32, F64, Str, Blob,
                ArrF32, ArrF64, ArrI32, ArrI64 } kind = Null;
    int64_t i = 0;
    double d = 0.0;
    std::string s;
    std::vector<float> af;
    std::vector<double> ad;
    std::vector<int32_t> ai32;
    std::vector<int64_t> ai64;
    std::vector<unsigned char> blob;

    double num() const {
        switch (kind) {
            case I8: case I16: case I32: case I64: return (double)i;
            case F32: case F64: return d;
            default: return 0.0;
        }
    }
    std::string str() const { return s; }
    bool isNum() const { return kind >= I8 && kind <= F64; }
    bool isStr() const { return kind == Str; }
};

// FBX 记录节点
struct FNode {
    std::string name;
    std::vector<FProp> props;
    std::vector<std::unique_ptr<FNode>> children;

    bool is(const char* n) const { return name == n; }
    const FNode* child(const char* n) const {
        for (const auto& c : children)
            if (c->name == n) return c.get();
        return nullptr;
    }
    const FProp* prop(size_t i) const { return i < props.size() ? &props[i] : nullptr; }
    std::string propStr(size_t i) const { return i < props.size() ? props[i].s : std::string(); }
    // Properties70 里的 'P' 子节点 → 按名字找属性（返回第 4 个属性值，即值本身）
    const FProp* findP(const char* pname) const {
        const FNode* p70 = child("Properties70");
        if (!p70) return nullptr;
        for (const auto& p : p70->children) {
            if (!p->is("P")) continue;
            if (p->propStr(0) == pname) {
                // P: "PropName", "type", "label", "flags", value...
                size_t vi = p->props.size() >= 5 ? 4 : 0;
                return p->prop(vi);
            }
        }
        return nullptr;
    }
};

// 从内存缓冲解析出整棵树（版本号写入 version）
// 定义留在 fbx_loader.cpp（解析细节不外露），外部通过 FbxParseFile 使用。
class FbxReader;

// 用宽字符 API 读入整个文件（中文路径可用），失败返回 false
bool FbxReadFileBytes(const std::string& utf8Path, std::vector<unsigned char>* out);

// 一步到位：读文件 + 解析，返回根节点（找不到 FBX 头返回 nullptr）
std::unique_ptr<FNode> FbxParseFile(const std::string& utf8Path, uint32_t* version);

}  // namespace legacy
}  // namespace av

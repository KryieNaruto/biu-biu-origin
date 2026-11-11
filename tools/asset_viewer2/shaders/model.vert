#version 450

// 模型顶点着色器：变换 + 法线变换 + 线性混合蒙皮（LBS）
//
// 蒙皮数据来源：一张只读 SSBO（binding 1），每个顶点 4 个 mat4，
// 布局与 CPU 侧 PoseEvaluator::EvaluateSkinMatrices 的输出**逐字节一致**
// （16*4 floats/顶点，行主序，行向量约定）。
//   每帧 CPU 只需要往这张 SSBO 里写数据，不需要重建顶点缓冲。
// 静态模型也走同一条路径：CPU 把整表填成单位阵（PoseEvaluator 已保证），
// 着色器里不做任何分支 —— 「没有骨骼」不是特例，是「权重和恒为 1 的退化情形」。

layout(location = 0) in vec3 inPos;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec2 inUV;
layout(location = 3) in vec4 inColor;
// 蒙皮索引与权重（静态模型整表为 0 权重，见 gpu/vk_pipeline.cpp 的 fallback 填充）
layout(location = 4) in uvec4 inJoints;
layout(location = 5) in vec4 inWeights;
// ★ 顶点在「蒙皮矩阵表」里的下标，由 CPU 侧的 GpuSkinVertex 带进来。
//
// 这里**绝不能**用 gl_VertexIndex：本管线走 vkCmdDrawIndexed，那个内置变量给的是
// 「索引缓冲里的位置（顶点索引序号）」，不是被索引到的顶点编号。用它去查
// skin.skinMat[] 会取到别的顶点的骨骼矩阵 —— 渲染上完全合法、不报任何错，只在
// 画面上表现为**模型被随机拉扯扭曲**。这正是「动画能播但模型极度扭曲」的根因。
layout(location = 6) in uint inSkinIndex;

layout(location = 0) out vec3 fragNormal;
layout(location = 1) out vec2 fragUV;
layout(location = 2) out vec4 fragColor;
layout(location = 3) out vec3 fragWorldPos;

layout(push_constant) uniform Push {
    mat4 model;
    mat4 viewProj;
    mat4 normalMatrix;
    vec4 baseColorFactor;
    vec4 misc;          // x=hasTex  y=exposure  z=是否蒙皮  w=保留
} pc;

// 蒙皮绑定（每顶点 4 个 uvec4 + vec4）不走 SSBO，而走顶点输入：
// 它是每顶点常量，换模型时才变，放进顶点缓冲比放进 SSBO 更省一次间接寻址。
// 但 set 1 仍然占位（DrawModel 一次绑定 3 个 set），内容由 CPU 侧填充绑定表，
// 着色器里不读它 —— 未使用的 set 在 descriptor 布局里是合法的。
layout(set = 1, binding = 0) readonly buffer SkinBindings {
    uvec4 joints[];
} bind;

// 每个顶点 4 个蒙皮矩阵。用 mat4 数组时 set 内的步长由 std430 规则决定
// （mat4 = 4 个 vec4，无额外填充），所以 [v][k] 直接对应 CPU 的 v*64 + k*16。
layout(set = 2, binding = 0) readonly buffer SkinMatrices {
    mat4 skinMat[][4];
} skin;

void main() {
    // 线性混合蒙皮：p_skin = Σ w_k * (p * M_k)
    // CPU 侧已经是「行向量右乘」的 mat4（ToColumnMajor 转置过），
    // 所以这里同样必须写 vec * mat4，与 pc.model 保持一致。
    vec4 skinnedPos = vec4(0.0);
    vec3 skinnedNrm = vec3(0.0);
    float wsum = 0.0;
    for (int k = 0; k < 4; ++k) {
        const float w = inWeights[k];
        if (w <= 0.0) continue;
        const mat4 m = skin.skinMat[inSkinIndex][k];
        skinnedPos += (vec4(inPos, 1.0) * m) * w;
        skinnedNrm += (vec3(inNormal) * mat3(m)) * w;
        wsum += w;
    }
    // 权重和为 0 的顶点（静态模型 / 未绑定顶点）退回原始位置。
    // 不用 if (pc.misc.z) 分支：SSBO 里这些顶点本来就是单位阵，
    // 但单位阵乘以 0 权重仍是 0，所以必须在这里兜底一次。
    vec3 pos = (wsum > 1e-6) ? skinnedPos.xyz : inPos;
    vec3 nrm = (wsum > 1e-6) ? skinnedNrm : inNormal;

    // CPU 侧矩阵是行主序 + 行向量约定，ToColumnMajor 转置后上传，
    // 因此 GLSL 里必须用 row_vector * mat4 才是等价变换。
    vec4 worldPos = vec4(pos, 1.0) * pc.model;
    gl_Position = worldPos * pc.viewProj;

    // 法线用逆转置矩阵变换（这里直接传模型矩阵的逆转置）
    fragNormal = normalize(nrm * mat3(pc.normalMatrix));
    fragWorldPos = worldPos.xyz;
    fragUV = inUV;
    fragColor = inColor * pc.baseColorFactor;
}

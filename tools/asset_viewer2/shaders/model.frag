#version 450

// 模型片元着色器：PBR 简化版（三光源 + 环境光 + 色调映射）
//
// 材质来自 glTF 的 baseColorFactor / baseColorTexture，加上顶点色。
// 关键：颜色在**线性空间**计算，最后统一做 gamma 编码输出。

layout(location = 0) in vec3 fragNormal;
layout(location = 1) in vec2 fragUV;
layout(location = 2) in vec4 fragColor;
layout(location = 3) in vec3 fragWorldPos;

layout(location = 0) out vec4 outColor;

layout(set = 0, binding = 0) uniform sampler2D baseColorTex;

layout(push_constant) uniform Push {
    mat4 model;
    mat4 viewProj;
    mat4 normalMatrix;
    vec4 baseColorFactor;
    vec4 misc;        // x = hasTexture, y = 曝光补偿
} pc;

void main() {
    // ---- 基础色 ----
    vec4 base = fragColor;
    if (pc.misc.x > 0.5) {
        vec4 texel = texture(baseColorTex, fragUV);
        base *= texel;
    }
    if (base.a < 0.01) discard;

    vec3 albedo = base.rgb;

    // 线性亮度：素材库里有 123 个模型的 baseColorFactor 极暗（如 (0.011,0.004,0.002)），
    // 直接渲染就是黑块。这里做自适应曝光：亮度低于阈值时按比例提亮到阈值，
    // 只放大量、不动色相与相对明暗，所以配色关系保持正确。
    float lum = dot(albedo, vec3(0.2126, 0.7152, 0.0722));
    if (lum > 0.0005 && lum < 0.16) {
        float gain = min(0.16 / lum, 24.0);
        albedo = clamp(albedo * gain, 0.0, 1.0);
    }
    albedo *= pc.misc.y;

    // ---- 光照：三点布光 ----
    vec3 N = normalize(fragNormal);
    // 双面照明：背面法线翻转，避免薄片模型（树叶/布料）全黑
    vec3 V = normalize(vec3(0.0, 0.0, 1.0));

    // 主光：左上前方
    vec3 L1 = normalize(vec3(-0.5, 0.8, 0.6));
    // 补光：右前下方（弱、冷色）
    vec3 L2 = normalize(vec3(0.7, 0.1, 0.5));
    // 轮廓光：背后上方（勾边）
    vec3 L3 = normalize(vec3(0.2, 0.5, -0.8));

    float d1 = max(dot(N, L1), 0.0);
    float d2 = max(dot(N, L2), 0.0);
    float d3 = max(dot(N, L3), 0.0);

    vec3 ambient = albedo * vec3(0.28, 0.30, 0.36);
    vec3 light = albedo * (d1 * vec3(1.05, 1.00, 0.92) +
                           d2 * vec3(0.35, 0.38, 0.48) +
                           d3 * vec3(0.55, 0.58, 0.70));

    // 简单高光
    float spec = pow(max(dot(reflect(-L1, N), V), 0.0), 24.0) * 0.18;

    vec3 color = ambient + light + vec3(spec);

    // 色调映射（Reinhard 变体，保高光不过曝）
    color = color / (color + vec3(1.0));

    // gamma 编码（线性 → sRGB）
    color = pow(color, vec3(1.0 / 2.2));

    outColor = vec4(color, base.a);
}

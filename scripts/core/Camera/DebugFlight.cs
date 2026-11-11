using System;

namespace Game.Core.Camera;

/// <summary>
/// 调试自由漫游摄像机的<b>纯数学内核</b>：<b>零引擎依赖</b>。
/// <para>
/// <b>为什么单独成文件</b>：<c>DebugFreeCamera</c>（<c>scripts/host/debug/</c>）真正会出错的只有三件事 ——
/// ① 「视角 → 前向量」的约定（yaw = 0 朝哪、pitch 正负是抬头还是低头）；
/// ② 「一帧飞多远」（速度 × <u>秒</u>，不是速度 × 帧）；
/// ③ 「夹在边界里」（不是飞出去以后才发现穿帮）。
/// 这三条在宿主里<b>没有任何用例能看见</b>：宿主层不被测试工程编译，引擎内的自检要么依赖键位
/// （headless 收不到输入），要么只能"看画面"。抽到这里以后，它们可以被逐条裸测断言。
/// </para>
/// <para>
/// <b>坐标约定（与引擎一致，但不依赖引擎）</b>：右手系、<b>-Z 是正前方</b>、+Y 朝上。
/// 于是 <c>yaw = 0, pitch = 0</c> → <c>(0, 0, -1)</c>；<c>yaw = +90°</c> → <c>(-1, 0, 0)</c>；
/// <c>pitch</c> 为负 → 若干 <c>.Y</c>（低头）。三态各自有用例钉住：约定一旦被写成"yaw 顺时针为正"，
/// 症状是<b>按 A 往右飞</b>，编译、守卫、日志全都看不出来。
/// </para>
/// <para>
/// 本类只接受/返回裸 <see cref="float"/>，<u>不</u>引用 <c>Vector3</c> / <c>Mathf</c> / <c>Basis</c>：
/// 引用任何一个都会让 <c>scripts/core/**</c> 的"无引擎可编译"守卫当场破功（见 <c>ECS.md</c> §10）。
/// </para>
/// </summary>
public static class DebugFlight
{
    /// <summary>完整一圈（度）。</summary>
    public const float FullTurnDegrees = 360f;

    /// <summary>半圈（度）。角度归一的目标区间是 <c>(-180, 180]</c>。</summary>
    public const float HalfTurnDegrees = 180f;

    private const float DegreesToRadians = (float)(Math.PI / 180.0);

    private const float RadiansPerDegree = (float)(180.0 / Math.PI);

    /// <summary>输入模长平方低于它就算"没有输入"，避免浮点毛刺把状态误判成 Active。</summary>
    public const float InputEpsilonSquared = 1e-12f;

    // =========================================================================
    // 1. 角度
    // =========================================================================

    /// <summary>角度归一到 <c>(-180, 180]</c>（长时间拖拽后数值不许无限增长）。</summary>
    /// <param name="degrees">任意角度（度）。</param>
    /// <returns>归一后的角度。</returns>
    public static float WrapDegrees(float degrees)
    {
        if (float.IsNaN(degrees) || float.IsInfinity(degrees))
        {
            // NaN 传下去会让 yaw/pitch 永远变成 NaN —— 相机随后静默停留在上一帧，
            // 看起来就是"输入没反应"。这里直接归零，让故障停在本地。
            return 0f;
        }

        float wrapped = degrees % FullTurnDegrees;
        if (wrapped > HalfTurnDegrees)
        {
            wrapped -= FullTurnDegrees;
        }
        else if (wrapped <= -HalfTurnDegrees)
        {
            wrapped += FullTurnDegrees;
        }
        return wrapped;
    }

    /// <summary>把 <paramref name="degrees"/> 夹进 <c>[minDegrees, maxDegrees]</c>。</summary>
    /// <param name="degrees">角度（度）。</param>
    /// <param name="minDegrees">下限（度，负值 = 低头侧）。</param>
    /// <param name="maxDegrees">上限（度）。</param>
    /// <returns>夹住后的角度；上限小于下限时（坏配置）返回上限，不级联出 NaN。</returns>
    public static float ClampPitch(float degrees, float minDegrees, float maxDegrees)
    {
        if (float.IsNaN(degrees))
        {
            return 0f;
        }
        if (maxDegrees < minDegrees)
        {
            return maxDegrees;
        }
        return Math.Min(maxDegrees, Math.Max(minDegrees, degrees));
    }

    // =========================================================================
    // 2. 朝向
    // =========================================================================

    /// <summary>
    /// 由 yaw / pitch 求单位前向量（-Z 为正前方，pitch 负值 = 低头）。
    /// </summary>
    /// <param name="yawDegrees">水平角（度，绕 +Y；0 = 朝 -Z，+90 = 朝 -X）。</param>
    /// <param name="pitchDegrees">俯仰角（度；负 = 低头）。</param>
    /// <returns>长度为 1 的前向量（分量依次对应 X / Y / Z）。</returns>
    public static (float x, float y, float z) Forward(float yawDegrees, float pitchDegrees)
    {
        float yaw = (float.IsNaN(yawDegrees) ? 0f : yawDegrees) * DegreesToRadians;
        float pitch = (float.IsNaN(pitchDegrees) ? 0f : pitchDegrees) * DegreesToRadians;
        float cosPitch = MathF.Cos(pitch);
        return Normalize(
            -MathF.Sin(yaw) * cosPitch,
            MathF.Sin(pitch),
            -MathF.Cos(yaw) * cosPitch);
    }

    /// <summary>单位化（零向量原样返回，不产生 NaN）。</summary>
    /// <param name="x">X 分量。</param>
    /// <param name="y">Y 分量。</param>
    /// <param name="z">Z 分量。</param>
    /// <returns>单位化后的三分量。</returns>
    public static (float x, float y, float z) Normalize(float x, float y, float z)
    {
        float lengthSquared = x * x + y * y + z * z;
        if (lengthSquared <= InputEpsilonSquared)
        {
            return (0f, 0f, 0f);
        }
        float inverse = 1f / MathF.Sqrt(lengthSquared);
        return (x * inverse, y * inverse, z * inverse);
    }

    // =========================================================================
    // 3. 一帧的位移
    // =========================================================================

    /// <summary>
    /// 世界位移 = (沿 yaw 旋转的水平输入 + 世界竖直输入) × 速度 × 秒。
    /// <para>
    /// <b>为什么速度必须乘 deltaSeconds</b>：写成"每帧固定距离"的话，144 fps 下比 60 fps 下快 2.4 倍，
    /// 而且这个错误只能靠"换个刷新率试试"才发现。本函数把时间作为<b>唯一</b>的时间来源。
    /// </para>
    /// <para>
    /// <b>为什么竖直分量不吃 yaw</b>：眼睛不会因为转头而改变"上"的方向；若跟着 yaw 转，
    /// 朝 +X 看时按 E 会往 +X 平移而不是升高。
    /// </para>
    /// </summary>
    /// <param name="yawDegrees">水平角（度）。</param>
    /// <param name="forwardInput">前(+1) / 后(-1) 轴。</param>
    /// <param name="strafeInput">右(+1) / 左(-1) 轴。</param>
    /// <param name="riseInput">升(+1) / 降(-1) 轴。</param>
    /// <param name="metersPerSecond">基础速度（米/秒）。</param>
    /// <param name="boostMultiplier">加速倍率（≥ 1；小于 1 视为 1）。</param>
    /// <param name="boosted">是否按住加速。</param>
    /// <param name="deltaSeconds">本帧时长（秒；≤ 0 不推进）。</param>
    /// <returns>本帧世界位移（米）。</returns>
    public static (float x, float y, float z) Step(
        float yawDegrees,
        float forwardInput,
        float strafeInput,
        float riseInput,
        float metersPerSecond,
        float boostMultiplier,
        bool boosted,
        float deltaSeconds)
    {
        if (!(deltaSeconds > 0f) || float.IsNaN(deltaSeconds) || float.IsNaN(metersPerSecond))
        {
            return (0f, 0f, 0f);
        }

        // 水平输入先归一：斜着按 W+D 不该比只按 W 快 √2 倍。
        (float hx, _, float hz) = Normalize(strafeInput, 0f, forwardInput);

        // ★「前」在引擎右手系里是 -Z：按 W 必须往局部 -Z 走。
        //   这里把 forwardInput 翻成局部 z 分量,并把符号写清楚,
        //   免得"(x, 0, forward)"这种直觉写法让 W 变成后退(§24.12 同形的静默方向错误)。
        hz = -hz;

        float speed = metersPerSecond * deltaSeconds;
        if (boosted)
        {
            speed *= boostMultiplier < 1f ? 1f : boostMultiplier;
        }

        float yaw = (float.IsNaN(yawDegrees) ? 0f : yawDegrees) * DegreesToRadians;
        float sinYaw = MathF.Sin(yaw);
        float cosYaw = MathF.Cos(yaw);

        // 绕 +Y 旋转 (x, z)（右手系，与 <see cref="Forward"/> 同一约定）：
        //   x' = x·cos + z·sin
        //   z' = -x·sin + z·cos
        // 用「前向量跟着转」自证：局部前方 (0,-1) 且 yaw=+90° 必须得到 (-1,0)，与 Forward(90,0) 一致。
        float worldX = hx * cosYaw + hz * sinYaw;
        float worldZ = -hx * sinYaw + hz * cosYaw;
        return (worldX * speed, riseInput * speed, worldZ * speed);
    }

    // =========================================================================
    // 4. 边界
    // =========================================================================

    /// <summary>把三分量夹进盒子里（上下限写反时按上限收口，不抛、不产生 NaN）。</summary>
    /// <param name="x">X 坐标。</param>
    /// <param name="y">Y 坐标。</param>
    /// <param name="z">Z 坐标。</param>
    /// <param name="minX">X 下限。</param>
    /// <param name="maxX">X 上限。</param>
    /// <param name="minY">Y 下限。</param>
    /// <param name="maxY">Y 上限。</param>
    /// <param name="minZ">Z 下限。</param>
    /// <param name="maxZ">Z 上限。</param>
    /// <returns>夹住后的坐标。</returns>
    public static (float x, float y, float z) ClampToBox(
        float x, float y, float z,
        float minX, float maxX,
        float minY, float maxY,
        float minZ, float maxZ)
    {
        return (
            ClampAxis(x, minX, maxX),
            ClampAxis(y, minY, maxY),
            ClampAxis(z, minZ, maxZ));
    }

    private static float ClampAxis(float value, float minimum, float maximum)
    {
        if (float.IsNaN(value))
        {
            return minimum;
        }
        if (maximum < minimum)
        {
            return maximum;
        }
        return Math.Min(maximum, Math.Max(minimum, value));
    }

    // =========================================================================
    // 5. 小工具
    // =========================================================================

    /// <summary>由「负 / 正」两个动作的强度求一维轴值（正 - 负）。</summary>
    /// <param name="negativeStrength">负向动作强度（0..1）。</param>
    /// <param name="positiveStrength">正向动作强度（0..1）。</param>
    /// <returns>轴值，范围 -1..1。</returns>
    public static float Axis(float negativeStrength, float positiveStrength)
    {
        if (float.IsNaN(negativeStrength))
        {
            negativeStrength = 0f;
        }
        if (float.IsNaN(positiveStrength))
        {
            positiveStrength = 0f;
        }
        return positiveStrength - negativeStrength;
    }

    /// <summary>度 → 弧度。</summary>
    /// <param name="degrees">角度（度）。</param>
    /// <returns>弧度。</returns>
    public static float ToRadians(float degrees) => degrees * DegreesToRadians;

    /// <summary>弧度 → 度。</summary>
    /// <param name="radians">弧度。</param>
    /// <returns>角度（度）。</returns>
    public static float ToDegrees(float radians) => radians * RadiansPerDegree;
}

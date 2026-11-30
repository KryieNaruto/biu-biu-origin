using System;
using System.Numerics;

namespace Game.Core.Camera;

/// <summary>
/// 瞄准方向的<b>屏幕角度</b>：把世界方向投影到相机屏幕基，得到 HUD 能直接画的角度。
/// <para>
/// <b>为什么需要它</b>：HUD 的约定是「0 = 屏幕右，顺时针为正」（屏幕坐标 Y 向下），
/// 而逻辑层的朝向是「+Z 为前」的世界偏航角。两者差一个 90° 的旋转，直接把偏航角交给 HUD
/// 会让准星旁的方向箭头指向错误的一侧。
/// </para>
/// <para>
/// <b>为什么是纯函数</b>：这是「世界方向 → 屏幕方向」的唯一换算点，必须能在没有引擎的测试里
/// 对四个象限逐条断言（见 tests/Characters/AimScreenAngleTests.cs），而不是靠截图看。
/// </para>
/// </summary>
public static class AimScreenAngle
{
    private const float Epsilon = 1e-6f; // arch-ok: 浮点退化阈值，不是玩法数值

    /// <summary>把世界瞄准方向换算成 HUD 角度（度；0 = 屏幕右，顺时针为正）。</summary>
    /// <param name="aimWorld">世界瞄准方向（只用水平分量 X/Z）。</param>
    /// <param name="screenRight">屏幕右方向（世界水平单位向量，来自 CameraFrame.Right）。</param>
    /// <param name="screenUp">屏幕上方（世界水平单位向量，来自 CameraFrame.Forward）。</param>
    public static float Degrees(in Vector3 aimWorld, in Vector3 screenRight, in Vector3 screenUp)
    {
        if (aimWorld.LengthSquared() < Epsilon
            || screenRight.LengthSquared() < Epsilon
            || screenUp.LengthSquared() < Epsilon)
        {
            return 0f;
        }

        Vector3 aim = Vector3.Normalize(aimWorld);
        Vector3 right = Vector3.Normalize(screenRight);
        Vector3 up = Vector3.Normalize(screenUp);

        float sx = Vector3.Dot(aim, right);
        // 屏幕坐标 Y 向下：世界「屏幕上」分量的反方向才是屏幕内的 y。
        float sy = -Vector3.Dot(aim, up);
        // IEEE 带符号零：dot 恰为 0 时 sy 可能是 -0，atan2(-0, -1) 会给 -180°。
        // HUD 画 -180° 与 +180° 等价，但日志/断言里两个值不一样；这里统一成正零。
        if (sy == 0f)
        {
            sy = 0f;
        }

        return MathF.Atan2(sy, sx) * (180f / MathF.PI); // arch-ok: 弧度→角度换算常数
    }
}
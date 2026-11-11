using System;
using Game.Core.Camera;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Camera;

/// <summary>
/// 调试自由漫游摄像机的**纯数学内核**回归：朝向约定 / 帧率无关的位移 / 边界夹紧。
/// <para>
/// <b>为什么值得单独钉</b>：这一层的每个错误都是<u>静默</u>的 ——
/// 「yaw 顺时针为正」写反了，症状是<u>按 A 往右飞</u>；
/// 「每帧固定距离」写错了，症状是<u>换台 144Hz 显示器就变快</u>；
/// 「只夹上限」写漏了，症状是<u>飞出去以后找不回来</u>。
/// 三者都不会编译失败、不会抛异常、日志里也留不下一行，而宿主层
/// （<c>scripts/host/debug/DebugFreeCamera.cs</c>）<b>不被本工程编译</b>，
/// 所以只能把算术抽到 <see cref="DebugFlight"/> 里来断言。
/// </para>
/// <para>
/// <b>断言的对象是"约定"本身</b>：常量与期望值在这里<u>显式写出</u>（例如直接写 <c>-1f</c>
/// 而不复用 <see cref="DebugFlight.Forward"/> 的结果），否则就是拿实现证明实现。
/// </para>
/// </summary>
[TestClass]
public sealed class DebugFlightTests
{
    /// <summary>角度容差（度）。</summary>
    private const float AngleTolerance = 1e-3f;

    /// <summary>长度容差（米）。</summary>
    private const float LengthTolerance = 1e-4f;

    // =========================================================================
    // 1. 朝向约定（-Z 为正前方、+Y 朝上、pitch 负值 = 低头）
    // =========================================================================

    /// <summary>yaw=0 / pitch=0 必须指向 -Z（引擎右手系的"正前方"）。</summary>
    [TestMethod]
    public void Forward_AtZeroYaw_AndZeroPitch_PointsDownNegativeZ()
    {
        (float x, float y, float z) = DebugFlight.Forward(0f, 0f);

        Assert.AreEqual(0f, x, LengthTolerance, "yaw=0 时前向量不该有 X 分量。");
        Assert.AreEqual(0f, y, LengthTolerance, "pitch=0 时前向量必须水平（Y=0）。");
        Assert.AreEqual(-1f, z, LengthTolerance, "yaw=0 时必须指向 -Z。");
    }

    /// <summary>绕 +Y 逆时针为正 + 右手系 ⇒ yaw=+90° 指向 -X，yaw=-90° 指向 +X。</summary>
    [TestMethod]
    public void Forward_YawFollowsRightHandedRotationAroundUp()
    {
        (float xLeft, _, _) = DebugFlight.Forward(90f, 0f);
        (float xRight, _, _) = DebugFlight.Forward(-90f, 0f);

        Assert.AreEqual(-1f, xLeft, LengthTolerance,
            "yaw=+90° 必须指向 -X（右手系绕 +Y 逆时针）。写成 +X 的症状是按 A 往右转。");
        Assert.AreEqual(1f, xRight, LengthTolerance, "yaw=-90° 必须指向 +X。");
    }

    /// <summary>pitch 负值 = 低头（Y 分量变负），正值 = 抬头。俯仰不改变前向量长度。</summary>
    [TestMethod]
    public void Forward_NegativePitchLooksDown_AndStaysNormalized()
    {
        (_, float downY, _) = DebugFlight.Forward(0f, -45f);
        (_, float upY, _) = DebugFlight.Forward(0f, 45f);

        Assert.AreEqual(-MathF.Sqrt(0.5f), downY, LengthTolerance, "pitch=-45° 时 Y 必须是 -√0.5。");
        Assert.AreEqual(MathF.Sqrt(0.5f), upY, LengthTolerance, "pitch=+45° 时 Y 必须是 +√0.5。");

        foreach (float pitch in new[] { -85f, -45f, 0f, 45f, 85f })
        {
            (float x, float y, float z) = DebugFlight.Forward(37f, pitch);
            float length = MathF.Sqrt(x * x + y * y + z * z);
            Assert.AreEqual(1f, length, LengthTolerance, $"pitch={pitch} 时前向量必须已归一。");
        }
    }

    // =========================================================================
    // 2. 位移：速度 × 秒、水平分量按 yaw 旋转、竖直分量不吃 yaw
    // =========================================================================

    /// <summary>「速度 12 m/s 走 1 秒 = 12 米」——这是深度的唯一判据，写反就是"每帧 12 米"。</summary>
    [TestMethod]
    public void Step_TravelsSpeedTimesSeconds_NotSpeedPerFrame()
    {
        (float x, float y, float z) = DebugFlight.Step(
            yawDegrees: 0f,
            forwardInput: 1f,
            strafeInput: 0f,
            riseInput: 0f,
            metersPerSecond: 12f,
            boostMultiplier: 4f,
            boosted: false,
            deltaSeconds: 1f);

        Assert.AreEqual(0f, x, LengthTolerance);
        Assert.AreEqual(0f, y, LengthTolerance);
        Assert.AreEqual(-12f, z, LengthTolerance, "向前 1 秒必须正好走 12 米（沿 -Z）。");
    }

    /// <summary>
    /// <b>帧率无关性</b>：同样 1 秒，拆成 60 帧或 144 帧必须走同样远。
    /// 这条是"每帧固定距离"错法的直接反证。
    /// </summary>
    [TestMethod]
    public void Step_IsFrameRateIndependent()
    {
        float at60 = SimulateForwardMeters(frames: 60, deltaSeconds: 1f / 60f);
        float at144 = SimulateForwardMeters(frames: 144, deltaSeconds: 1f / 144f);
        float atOne = SimulateForwardMeters(frames: 1, deltaSeconds: 1f);

        Assert.AreEqual(atOne, at60, 1e-3f, "60 帧拼成的 1 秒必须与 1 帧 1 秒走一样远。");
        Assert.AreEqual(atOne, at144, 1e-3f, "144 帧拼成的 1 秒必须与 1 帧 1 秒走一样远。");

        static float SimulateForwardMeters(int frames, float deltaSeconds)
        {
            float total = 0f;
            for (int i = 0; i < frames; i++)
            {
                (_, _, float dz) = DebugFlight.Step(0f, 1f, 0f, 0f, 12f, 4f, false, deltaSeconds);
                total -= dz;
            }
            return total;
        }
    }

    /// <summary>
    /// 「往哪看就往哪走」：yaw=+90° 时按 W 必须往 -X 飞，而不是仍然往 -Z 飞。
    /// </summary>
    [TestMethod]
    public void Step_HorizontalMotionFollowsYaw()
    {
        (float x, float y, float z) = DebugFlight.Step(90f, 1f, 0f, 0f, 10f, 1f, false, 1f);

        Assert.AreEqual(-10f, x, LengthTolerance, "yaw=+90° 时按 W 必须往 -X 飞。");
        Assert.AreEqual(0f, y, LengthTolerance);
        Assert.AreEqual(0f, z, LengthTolerance, "yaw=+90° 时按 W 不该残留沿 -Z 的分量。");
    }

    /// <summary>
    /// <b>竖直上下移动必须不受 yaw 影响</b>：朝 +X 看时按 E 仍然只是升高，
    /// 不该变成沿 +X 平移（那是「跟着 yaw 转」的错法）。
    /// </summary>
    [TestMethod]
    public void Step_VerticalMotionIgnoresYaw()
    {
        (float x, float y, float z) = DebugFlight.Step(-90f, 0f, 0f, 1f, 10f, 1f, false, 1f);

        Assert.AreEqual(0f, x, LengthTolerance, "竖直上升不该产生水平位移（不管 yaw 是多少）。");
        Assert.AreEqual(10f, y, LengthTolerance, "按上升键必须升高 10 米。");
        Assert.AreEqual(0f, z, LengthTolerance);
    }

    /// <summary>斜着按 W+D 不该比只按 W 快 √2 倍（水平分量必须先归一）。</summary>
    [TestMethod]
    public void Step_DiagonalInputIsNotFaster()
    {
        (float dx, _, float dz) = DebugFlight.Step(0f, 1f, 1f, 0f, 10f, 1f, false, 1f);
        float diagonal = MathF.Sqrt(dx * dx + dz * dz);

        Assert.AreEqual(10f, diagonal, LengthTolerance, "斜向水平位移的模长必须仍是 10 米。");
    }

    /// <summary>加速键生效时速度按倍率放大，且倍率 &lt; 1 被抬到 1（不会出现"按住更慢"）。</summary>
    [TestMethod]
    public void Step_BoostMultipliesSpeed_AndNeverSlowsDown()
    {
        (_, _, float normal) = DebugFlight.Step(0f, 1f, 0f, 0f, 10f, 4f, false, 1f);
        (_, _, float boosted) = DebugFlight.Step(0f, 1f, 0f, 0f, 10f, 4f, true, 1f);
        (_, _, float badBoost) = DebugFlight.Step(0f, 1f, 0f, 0f, 10f, 0.25f, true, 1f);

        Assert.AreEqual(-10f, normal, LengthTolerance);
        Assert.AreEqual(-40f, boosted, LengthTolerance, "倍率 4 必须真的变成 4 倍。");
        Assert.AreEqual(normal, badBoost, LengthTolerance, "倍率 < 1 是坏配置，按 1 处理，不能越加速越慢。");
    }

    /// <summary>dt ≤ 0 / NaN 时不推进（切窗口回来给 0 帧不该瞬移）。</summary>
    [TestMethod]
    public void Step_WithNonPositiveDelta_DoesNotMove()
    {
        foreach (float dt in new[] { 0f, -0.5f, float.NaN })
        {
            (float x, float y, float z) = DebugFlight.Step(0f, 1f, 1f, 1f, 10f, 4f, true, dt);
            Assert.AreEqual(0f, x, "dt=" + dt + " 时不该推进 X。");
            Assert.AreEqual(0f, y, "dt=" + dt + " 时不该推进 Y。");
            Assert.AreEqual(0f, z, "dt=" + dt + " 时不该推进 Z。");
        }
    }

    // =========================================================================
    // 3. 边界与角度
    // =========================================================================

    /// <summary>上下限两侧都要夹住（半截实现只会夹一边）。</summary>
    [TestMethod]
    public void ClampToBox_ClampsBothEnds()
    {
        (float xHi, float yHi, float zHi) = DebugFlight.ClampToBox(
            999f, 999f, 999f, -10f, 10f, 0.5f, 5f, -10f, 10f);
        (float xLo, float yLo, float zLo) = DebugFlight.ClampToBox(
            -999f, -999f, -999f, -10f, 10f, 0.5f, 5f, -10f, 10f);
        (float xIn, float yIn, float zIn) = DebugFlight.ClampToBox(
            3f, 2f, -4f, -10f, 10f, 0.5f, 5f, -10f, 10f);

        Assert.AreEqual((10f, 5f, 10f), (xHi, yHi, zHi), "越界上限必须被夹回。");
        Assert.AreEqual((-10f, 0.5f, -10f), (xLo, yLo, zLo), "越界下限必须被夹回。");
        Assert.AreEqual((3f, 2f, -4f), (xIn, yIn, zIn), "范围内的坐标不许被改动。");
    }

    /// <summary>pitch 夹紧：±120° 的请求被夹进配置上下限；坏配置（上限 &lt; 下限）不产生 NaN。</summary>
    [TestMethod]
    public void ClampPitch_RespectsLimits()
    {
        Assert.AreEqual(85f, DebugFlight.ClampPitch(120f, -85f, 85f), AngleTolerance);
        Assert.AreEqual(-85f, DebugFlight.ClampPitch(-120f, -85f, 85f), AngleTolerance);
        Assert.AreEqual(0f, DebugFlight.ClampPitch(0f, -85f, 85f), AngleTolerance);
        Assert.AreEqual(0f, DebugFlight.ClampPitch(float.NaN, -85f, 85f), "NaN 必须被收口，不能让 yaw/pitch 永远变 NaN。");

        float inverted = DebugFlight.ClampPitch(10f, 20f, -20f);
        Assert.IsFalse(float.IsNaN(inverted), "上下限写反时也必须返回有限值。");
    }

    /// <summary>角度归一：跑到 (-180, 180]，长时间拖拽后数值不无限增长。</summary>
    [TestMethod]
    public void WrapDegrees_StaysInHalfTurnRange()
    {
        Assert.AreEqual(0f, DebugFlight.WrapDegrees(0f), AngleTolerance);
        Assert.AreEqual(90f, DebugFlight.WrapDegrees(450f), AngleTolerance);
        Assert.AreEqual(-90f, DebugFlight.WrapDegrees(-450f), AngleTolerance);
        Assert.AreEqual(180f, DebugFlight.WrapDegrees(180f), AngleTolerance);
        Assert.AreEqual(180f, DebugFlight.WrapDegrees(-180f), AngleTolerance);

        float wrapped = 0f;
        for (int i = 0; i < 1000; i++)
        {
            wrapped = DebugFlight.WrapDegrees(wrapped + 37f);
            Assert.IsTrue(wrapped > -180f - AngleTolerance && wrapped <= 180f + AngleTolerance,
                "第 " + i + " 次累加后越界：" + wrapped);
        }
    }

    /// <summary>轴值 = 正 - 负；NaN 强度按 0 处理（不把 NaN 传染给位移）。</summary>
    [TestMethod]
    public void Axis_IsPositiveMinusNegative()
    {
        Assert.AreEqual(1f, DebugFlight.Axis(0f, 1f), LengthTolerance);
        Assert.AreEqual(-1f, DebugFlight.Axis(1f, 0f), LengthTolerance);
        Assert.AreEqual(0f, DebugFlight.Axis(1f, 1f), LengthTolerance, "正负同时按下必须抵消。");
        Assert.AreEqual(1f, DebugFlight.Axis(float.NaN, 1f), LengthTolerance);
    }
}

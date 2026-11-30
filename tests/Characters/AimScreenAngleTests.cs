using System.Numerics;
using Game.Core.Camera;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    // ==================================================================
    // AimScreenAngle：世界瞄准方向 → HUD 屏幕角度
    // ==================================================================
    //
    // 约定（屏幕坐标 Y 向下）：sx = dot(aim, screenRight)，sy = -dot(aim, screenUp)，
    // angle = atan2(sy, sx)。正俯视时世界 +Z 指向屏幕下方，所以 aim=+Z 是 +90°。
    // ==================================================================

    [TestClass]
    public sealed class AimScreenAngleTests
    {
        private const float Delta = 1e-4f;

        [TestMethod]
        public void TopDownBasis_ProjectsWorldDirectionsIntoHudQuadrants()
        {
            // 正俯视：屏幕右 = 世界 +X；屏幕上 = 世界 -Z（世界 +Z 朝屏幕下方）。
            Vector3 right = Vector3.UnitX;
            Vector3 up = new(0f, 0f, -1f);

            // aim=+X：sx=1, dot(aim,up)=0 → sy=0 → atan2(0,1)=0°
            Assert.AreEqual(0f, AimScreenAngle.Degrees(Vector3.UnitX, right, up), Delta);

            // aim=+Z：sx=0, dot(aim,up)=-1 → sy=1 → atan2(1,0)=90°（屏幕下方）
            Assert.AreEqual(90f, AimScreenAngle.Degrees(Vector3.UnitZ, right, up), Delta);

            // aim=-X：sx=-1, sy=0 → atan2(0,-1)=180°
            Assert.AreEqual(180f, AimScreenAngle.Degrees(-Vector3.UnitX, right, up), Delta);

            // aim=-Z：sx=0, dot(aim,up)=1 → sy=-1 → atan2(-1,0)=-90°（屏幕上方）
            Assert.AreEqual(-90f, AimScreenAngle.Degrees(-Vector3.UnitZ, right, up), Delta);
        }

        [TestMethod]
        public void CameraRotated90Degrees_RotatesScreenAngle()
        {
            // 相机绕竖直轴转 90°：屏幕右 = 世界 -Z；屏幕上 = 世界 -X。
            Vector3 right = new(0f, 0f, -1f);
            Vector3 up = new(-1f, 0f, 0f);

            // aim=+X：sx=dot(+X,-Z)=0, dot(aim,up)=-1 → sy=1 → atan2(1,0)=90°
            Assert.AreEqual(90f, AimScreenAngle.Degrees(Vector3.UnitX, right, up), Delta);
        }

        [TestMethod]
        public void DegenerateAim_ReturnsZero()
        {
            Vector3 right = Vector3.UnitX;
            Vector3 up = new(0f, 0f, -1f);

            Assert.AreEqual(0f, AimScreenAngle.Degrees(Vector3.Zero, right, up), Delta);
        }

        [TestMethod]
        public void DegenerateScreenBasis_ReturnsZero()
        {
            // 相机基退化（如正俯视时投影后为零向量）时必须回到 0，而不是 NaN。
            Assert.AreEqual(0f, AimScreenAngle.Degrees(Vector3.UnitX, Vector3.UnitX, Vector3.Zero), Delta);
            Assert.AreEqual(0f, AimScreenAngle.Degrees(Vector3.UnitX, Vector3.Zero, new Vector3(0f, 0f, -1f)), Delta);
        }
    }
}
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.GateProbe
{
    [TestClass]
    public sealed class GateProbeTests
    {
        [TestMethod]
        public void DeliberatelyRed_ForGateVerification()
        {
            Assert.Fail("gate probe: this test is meant to fail");
        }
    }
}

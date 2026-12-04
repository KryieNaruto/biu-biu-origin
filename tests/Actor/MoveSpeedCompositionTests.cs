using Game.Actor;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Actor
{
	[TestClass]
	public sealed class MoveSpeedCompositionTests
	{
		[TestMethod]
		public void Compose_IdentityMuls_ReturnsBase()
		{
			Assert.AreEqual(5f, MoveSpeedComposition.Compose(5f, 1f, 1f));
		}

		[TestMethod]
		public void Compose_MultipliesBothMuls()
		{
			Assert.AreEqual(15f, MoveSpeedComposition.Compose(5f, 2f, 1.5f));
		}

		[TestMethod]
		public void Compose_InvalidScaleMul_TreatedAsOne()
		{
			Assert.AreEqual(5f, MoveSpeedComposition.Compose(5f, 0f, 1f));
		}

		[TestMethod]
		public void Compose_InvalidBaseSpeed_TreatedAsZero()
		{
			Assert.AreEqual(0f, MoveSpeedComposition.Compose(float.NaN, 1f, 1f));
		}
	}
}
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Actor
{
	[TestClass]
	public sealed class HealthMaxSyncTests
	{
		[TestMethod]
		public void Apply_MaxRaised_ShiftsCurrentByDelta()
		{
			var health = new Health { Current = 100f, Max = 120f };

			Assert.IsTrue(HealthMaxSync.Apply(ref health, 130f));
			Assert.AreEqual(130f, health.Max);
			Assert.AreEqual(110f, health.Current);
		}

		[TestMethod]
		public void Apply_SameMax_ReturnsFalse()
		{
			var health = new Health { Current = 100f, Max = 120f };
			Assert.IsTrue(HealthMaxSync.Apply(ref health, 130f));

			Assert.IsFalse(HealthMaxSync.Apply(ref health, 130f));
		}

		[TestMethod]
		public void Apply_InvalidMax_ReturnsFalse_AndLeavesFieldsUntouched()
		{
			var health = new Health { Current = 100f, Max = 120f };

			Assert.IsFalse(HealthMaxSync.Apply(ref health, 0f));
			Assert.AreEqual(120f, health.Max);
			Assert.AreEqual(100f, health.Current);
		}

		[TestMethod]
		public void Apply_MaxLowered_ClampsCurrentToNewMax()
		{
			var health = new Health { Current = 125f, Max = 120f };

			Assert.IsTrue(HealthMaxSync.Apply(ref health, 110f));
			Assert.AreEqual(110f, health.Max);
			Assert.AreEqual(110f, health.Current);
		}
	}
}
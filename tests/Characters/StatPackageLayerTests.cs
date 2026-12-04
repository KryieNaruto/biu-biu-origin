using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	[TestClass]
	public sealed class StatPackageLayerTests
	{
		[TestMethod]
		public void Compose_FoldsBaseAndGrowth_AndExposesEachLayer()
		{
			var baseLayer = new StatPackageLayer(
				"probe_base",
				StatLayer.Base,
				new[] { new KeyValuePair<StatId, float>(StatId.HpMax, 120f) });
			var growthLayer = new StatPackageLayer(
				"probe_growth",
				StatLayer.Growth,
				new[] { new KeyValuePair<StatId, float>(StatId.HpMax, 10f) });

			var repo = new StatPackageRepository();
			repo.Register(baseLayer);
			repo.Register(growthLayer);

			var ids = new StatPackageIds("probe_base", "probe_growth");
			var view = repo.Compose(ids);

			Assert.AreEqual(130f, view.Get(StatId.HpMax), "Final = Base + Growth。");
			Assert.AreEqual(120f, view.GetLayerValue(StatLayer.Base, StatId.HpMax));
			Assert.AreEqual(10f, view.GetLayerValue(StatLayer.Growth, StatId.HpMax));
		}
	}
}
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Data;

[TestClass]
public sealed class WeaponStatEntriesTests
{
	private static StatPackageRepository Repo()
	{
		var repo = new StatPackageRepository();
		repo.Register(new StatPackageLayer("hero_base", StatLayer.Base, new[]
		{
			new KeyValuePair<StatId, float>(StatId.DamageMul, 1f),
			new KeyValuePair<StatId, float>(StatId.Armor, 6f),
		}));
		repo.Register(new StatPackageLayer("rifle_stats", StatLayer.Growth, new[]
		{
			new KeyValuePair<StatId, float>(StatId.DamageMul, 0.2f),
			new KeyValuePair<StatId, float>(StatId.Armor, 4f),
		}));
		return repo;
	}

	[TestMethod]
	public void Append_FoldsWeaponStatsOnTopOfCharacter()
	{
		StatPackageRepository repo = Repo();
		var list = new List<AffixEntry>();
		Assert.AreEqual(2, WeaponStatEntries.Append(repo, "rifle_stats", list));

		IReadOnlyStatView view = AffixFold.Apply(
			repo.Compose(new StatPackageIds("hero_base")), list.ToArray());

		Assert.AreEqual(1.2f, view.Get(StatId.DamageMul), 1e-6f, "1.0 + 0.2 叠加");
		Assert.AreEqual(10f, view.Get(StatId.Armor), 1e-6f, "6 + 4 叠加");
	}

	[TestMethod]
	public void Append_MissingPack_IsNoOp()
	{
		var repo = Repo();
		var list = new List<AffixEntry>();
		Assert.AreEqual(0, WeaponStatEntries.Append(repo, "", list));
		Assert.AreEqual(0, WeaponStatEntries.Append(repo, "no_such_pack", list));
		Assert.AreEqual(0, list.Count);
	}
}
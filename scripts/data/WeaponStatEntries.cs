using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;

namespace Game.Data;

/// <summary>把武器自带的属性包（Growth 增量）追加成一串词条增量，供持有者数值视图叠加。</summary>
public static class WeaponStatEntries
{
	/// <summary>追加成功条数；包 id 为空/不存在时返回 0（不抛）。</summary>
	public static int Append(StatPackageRepository packages, string packId, List<AffixEntry> target)
	{
		if (packages is null || target is null || string.IsNullOrEmpty(packId))
		{
			return 0;
		}
		StatPackageLayer? layer = packages.Find(packId);
		if (layer is null)
		{
			return 0;
		}
		int before = target.Count;
		for (int i = 0; i < layer.Count; i++)
		{
			target.Add(new AffixEntry(layer.StatAt(i), layer.ValueAt(i)));
		}
		return target.Count - before;
	}
}
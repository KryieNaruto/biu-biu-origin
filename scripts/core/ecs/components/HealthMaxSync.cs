using System;

namespace Game.Core.Ecs;

/// <summary>把数值视图的 HpMax 回写进真实生命组件：上限变化时当前值按同一增量平移。</summary>
public static class HealthMaxSync
{
	/// <returns>true = 写回；false = 上限非法或没有变化。</returns>
	public static bool Apply(ref Health health, float newMax)
	{
		if (!float.IsFinite(newMax) || newMax <= 0f)
		{
			return false;
		}
		float delta = newMax - health.Max;
		if (delta == 0f)
		{
			return false;
		}
		health.Max = newMax;
		health.Current = Math.Clamp(health.Current + delta, 0f, newMax);
		return true;
	}
}
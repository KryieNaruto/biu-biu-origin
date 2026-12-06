using System;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>子弹命中历史的唯一读写入口</b>（组件里不写方法，J3）。
/// 环形 8 槽：写满后覆盖最旧的；子弹在密集怪群里连续弹射超过 8 次时，最久远的目标会重新变得可选
/// （这是定长内存换来的上限，注释写明即可，不要为此改成托管集合）。
/// <para>
/// <b>为什么需要历史而不是「最近命中」</b>：弹射会掉头，只排除最近一个目标时，
/// A→B 之后 A 仍可能被重新选中，子弹会弹回 A。历史是命中去重与弹射选敌的共同依据。
/// </para>
/// </summary>
public static class ProjectileHitHistory
{
	/// <summary>历史容量（必须与 <see cref="EntityHitHistory"/> 的 InlineArray 长度一致）。</summary>
	public const int Capacity = 8; // arch-ok: 环形成员的定长上限（内存/性能参数），不是玩法数值

	/// <summary>目标是否已经命中过（槽位号 + 世代号都相同才算同一实体）。</summary>
	/// <param name="motion">子弹的运动组件（只读）。</param>
	/// <param name="target">待查目标。</param>
	/// <returns>已命中过返回 <c>true</c>。</returns>
	public static bool Contains(in ProjectileMotion motion, Entity target)
	{
		int limit = motion.HitHistoryCount < Capacity ? motion.HitHistoryCount : Capacity;
		for (int i = 0; i < limit; i++)
		{
			Entity hit = motion.HitHistory[i];
			if (hit.Index == target.Index && hit.Generation == target.Generation)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>记录一次命中（超容量时环形覆盖最旧）。</summary>
	/// <param name="motion">子弹的运动组件（原地写入）。</param>
	/// <param name="target">本次命中的目标。</param>
	public static void Record(ref ProjectileMotion motion, Entity target)
	{
		motion.HitHistory[motion.HitHistoryCursor] = target;
		motion.HitHistoryCursor = (motion.HitHistoryCursor + 1) % Capacity;
		motion.HitHistoryCount = Math.Min(motion.HitHistoryCount + 1, Capacity);
	}
}
using System;
using Game.Core;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

/// <summary>
/// 一次「投射物寿终」事实（值类型，零分配进定长缓冲）。
/// 由 <see cref="ProjectileMotionSystem"/> 在判死时写入，由 <see cref="AffixTriggerSystem"/> 消费。
/// </summary>
public readonly struct ProjectileExpireEvent
{
	public readonly Entity Projectile;
	public readonly int ContractSlot;
	public readonly NVector3 Position;
	public readonly NVector3 Direction;
	public readonly TeamId Team;
	public readonly Entity Source;
	public readonly Entity SourceWeapon;
	public readonly int ChainDepth;
	public readonly DamageType DamageType;

	public ProjectileExpireEvent(
		Entity projectile,
		int contractSlot,
		in NVector3 position,
		in NVector3 direction,
		TeamId team,
		Entity source,
		Entity sourceWeapon,
		int chainDepth,
		DamageType damageType)
	{
		Projectile = projectile;
		ContractSlot = contractSlot;
		Position = position;
		Direction = direction;
		Team = team;
		Source = source;
		SourceWeapon = sourceWeapon;
		ChainDepth = chainDepth;
		DamageType = damageType;
	}
}

/// <summary>
/// 投射物寿终缓冲：生产者是 <see cref="ProjectileMotionSystem"/>（每个固定步开头清空），
/// 消费者是 <see cref="AffixTriggerSystem"/>（同一步内消费）。
/// <para>
/// <b>真定长</b>：容量构造期固定，溢出时丢弃并计入 <see cref="DroppedCount"/>，
/// 不 <c>Array.Resize</c> —— 热路径稳态零分配是这里的硬约定。
/// </para>
/// </summary>
public sealed class ProjectileExpireBuffer
{
	/// <summary>单固定步最多缓存多少条寿终事实（内存预分配参数，不是玩法数值）。</summary>
	private const int Capacity = 512; // arch-ok: 定长缓冲容量（内存参数，不是玩法数值）

	private readonly ProjectileExpireEvent[] _items = new ProjectileExpireEvent[Capacity];
	private int _count;

	public int Count => _count;

	/// <summary>累计写入的寿终事实（跨帧不清零；统计用）。</summary>
	public int TotalEnqueued { get; private set; }

	/// <summary>累计因缓冲满被丢弃的寿终事实（恒为 0 才是健康的）。</summary>
	public int DroppedCount { get; private set; }

	public ReadOnlySpan<ProjectileExpireEvent> Records => _items.AsSpan(0, _count);

	public void Add(in ProjectileExpireEvent ev)
	{
		if (_count >= _items.Length)
		{
			DroppedCount++;
			return;
		}
		_items[_count++] = ev;
		TotalEnqueued++;
	}

	public void Clear() => _count = 0;
}
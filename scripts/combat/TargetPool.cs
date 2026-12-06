using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>弹射选敌目标池</b>：均匀网格空间索引 + 「先少被打、再离射手近、再槽位号小」的确定性选敌。
/// <para>
/// <b>为什么要有它</b>：命中检测的弹射分支需要在<b>接触点</b>附近找下一个目标，而"附近"若每次
/// 遍历全部可受击实体，子弹一多就是 O(子弹 × 目标)。这里把目标摊进 4 米边长的均匀网格，
/// 查询只看覆盖到的少数格子，稳态下与全体目标数无关。
/// </para>
/// <para>
/// <b>零分配</b>：实体/位置/阵营/链表四组数组在构造时预分配、按需倍增后复用；
/// <c>ForEach</c> 用接口版本把 <c>this</c> 传进去（与 <c>HitDetectionSystem</c> 同形），
/// 不产生委托分配；选敌全程只读网格，不 new 任何集合。
/// </para>
/// <para>
/// <b>唯一写入方</b>：本类只写 <see cref="TargetCombatStats.DistanceToPlayer"/>（每固定步重建时刷新），
/// 不碰伤害/命中计数，也不碰任何运动字段。
/// </para>
/// </summary>
public sealed class TargetPool : ISpanAction<IncomingDamage, Team, Transform3>, ISpanAction<IncomingDamage, Team, Transform3, TargetCombatStats>
{
	/// <summary>空间索引格边长（米）。</summary>
	private const float CellSizeMeters = 4f; // arch-ok: 空间索引格边长（性能参数，不是玩法数值）

	/// <summary>并行数组初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 目标池数组的预分配容量（内存/性能参数），不是玩法数值

	// 格 key → 链表头下标；-1 表示该格当前没有实体（链表尾）。
	private readonly Dictionary<long, int> _cellHead = new Dictionary<long, int>();

	private Entity[] _entities = new Entity[InitialCapacity];
	private Vector3[] _positions = new Vector3[InitialCapacity];
	private TeamId[] _teams = new TeamId[InitialCapacity];
	private int[] _next = new int[InitialCapacity];

	private int _count;

	private Query? _targetQuery;

	// Rebuild 期间供 Execute 读取（单线程固定步，不存在并发写）。
	private World? _world;

	private Vector3 _focusPosition;
	private bool _hasFocus;

	/// <summary>最近一次查询从网格取出的候选实体数（测试/性能观测用）。</summary>
	public int CandidatesExamined { get; private set; }

	/// <summary>
	/// 每固定步重建一次：先找「人物」作焦点，再把全部可受击实体摊进网格并刷新距离。
	/// </summary>
	/// <param name="world">当前世界。</param>
	public void Rebuild(World world)
	{
		if (world is null)
		{
			throw new ArgumentNullException(nameof(world));
		}

		_world = world;
		EnsureQuery(world);

		// ① 找人物：玩家阵营、未死亡、优先 PlayerInput 控制；没有则退回第一个存活的玩家阵营实体。
		_hasFocus = false;
		_focusPosition = default;
		FindFocus();

		// ② 清空索引并重填。
		_cellHead.Clear();
		_count = 0;
		_targetQuery!.ForEach<IncomingDamage, Team, Transform3, TargetCombatStats>(this);
	}

	/// <summary>
	/// 选一个弹射目标：接触点附近、敌对、未死亡、且<b>不在子弹的命中历史里</b>。
	/// 判据：<see cref="TargetCombatStats.BounceHits"/> 小者优先 → 离射手近者优先 → 槽位号小者优先。
	/// <para>
	/// 候选排除靠子弹自己的命中历史（<see cref="ProjectileHitHistory"/>），而不是只排除最近一个目标：
	/// 弹射会掉头，只排除最近目标会让子弹弹回更早打过的目标。
	/// </para>
	/// </summary>
	/// <param name="world">当前世界。</param>
	/// <param name="motion">发起弹射的子弹运动组件（用其命中历史排除已打过的目标）。</param>
	/// <param name="shooterTeam">射手阵营。</param>
	/// <param name="contact">接触点（弹射的起点）。</param>
	/// <param name="shooterPosition">射手位置（第二排序键的参照）。</param>
	/// <param name="maxDistance">最大距离（米）；&lt;= 0 = 不限距离。</param>
	/// <param name="target">选中的目标；没有时为 <see cref="Entity.None"/>。</param>
	/// <param name="direction">接触点 → 目标中心的单位方向；没有目标时为 <see cref="Vector3.Zero"/>。</param>
	/// <returns>找到有效目标时为 <c>true</c>。</returns>
	public bool TrySelectBounceTarget(
		World world,
		in ProjectileMotion motion,
		TeamId shooterTeam,
		Vector3 contact,
		Vector3 shooterPosition,
		float maxDistance,
		out Entity target,
		out Vector3 direction)
	{
		CandidatesExamined = 0;
		target = Entity.None;
		direction = Vector3.Zero;

		if (world is null)
		{
			throw new ArgumentNullException(nameof(world));
		}

		int bestIndex = -1;
		int bestBounceHits = int.MaxValue;
		float bestShooterDistanceSquared = float.PositiveInfinity;
		int bestSlot = int.MaxValue;
		Vector3 bestCenter = default;
		float maxDistanceSquared = maxDistance > 0f ? maxDistance * maxDistance : float.PositiveInfinity;

		if (maxDistance > 0f)
		{
			// 只遍历圆覆盖到的格范围。
			int minX = CellCoord(contact.X - maxDistance);
			int maxX = CellCoord(contact.X + maxDistance);
			int minZ = CellCoord(contact.Z - maxDistance);
			int maxZ = CellCoord(contact.Z + maxDistance);

			for (int cz = minZ; cz <= maxZ; cz++)
			{
				for (int cx = minX; cx <= maxX; cx++)
				{
					long key = CellKeyFromCoord(cx, cz);
					if (!_cellHead.TryGetValue(key, out int node))
					{
						continue;
					}
					while (node >= 0)
					{
						ExamineCandidate(node, world, motion, shooterTeam, contact, shooterPosition, maxDistanceSquared,
							ref bestIndex, ref bestBounceHits, ref bestShooterDistanceSquared, ref bestSlot, ref bestCenter);
						node = _next[node];
					}
				}
			}
		}
		else
		{
			for (int i = 0; i < _count; i++)
			{
				ExamineCandidate(i, world, motion, shooterTeam, contact, shooterPosition, maxDistanceSquared,
					ref bestIndex, ref bestBounceHits, ref bestShooterDistanceSquared, ref bestSlot, ref bestCenter);
			}
		}

		if (bestIndex < 0)
		{
			return false;
		}

		Vector3 toTarget = bestCenter - contact;
		float length = toTarget.Length();
		if (length <= 0f)
		{
			return false;
		}

		target = _entities[bestIndex];
		direction = toTarget / length;
		return true;
	}

	/// <summary>候选评估的共用主体（两个枚举分支都走这里，保证判据只写一份）。</summary>
	private void ExamineCandidate(
		int index,
		World world,
		in ProjectileMotion motion,
		TeamId shooterTeam,
		Vector3 contact,
		Vector3 shooterPosition,
		float maxDistanceSquared,
		ref int bestIndex,
		ref int bestBounceHits,
		ref float bestShooterDistanceSquared,
		ref int bestSlot,
		ref Vector3 bestCenter)
	{
		CandidatesExamined++;

		Entity entity = _entities[index];

		// 不折回已命中过的目标：靠子弹自己的命中历史（槽位号 + 世代号都相同才算同一实体）。
		if (ProjectileHitHistory.Contains(in motion, entity))
		{
			return;
		}

		if (!shooterTeam.IsHostileTo(_teams[index]))
		{
			return;
		}

		// 跳过已死但尚未回收的尸体 —— 弹过去也打不出伤害。
		if (world.TryGet(entity, out DeathState death) && death.IsDead)
		{
			return;
		}

		float height = world.TryGet(entity, out Hurtbox hurtbox) ? hurtbox.Height : 0f;
		Vector3 center = _positions[index] + new Vector3(0f, height * 0.5f, 0f);

		Vector3 toTarget = center - contact;
		float distanceSquared = toTarget.LengthSquared();
		if (distanceSquared <= 0f || distanceSquared > maxDistanceSquared)
		{
			return;
		}

		int bounceHits = world.TryGet(entity, out TargetCombatStats stats) ? stats.BounceHits : 0;
		Vector3 fromShooter = _positions[index] - shooterPosition;
		float shooterDistanceSquared = fromShooter.LengthSquared();

		// 排序：BounceHits 小 → 离射手近 → 槽位号小（确定性）。
		bool better;
		if (bounceHits != bestBounceHits)
		{
			better = bounceHits < bestBounceHits;
		}
		else if (shooterDistanceSquared != bestShooterDistanceSquared)
		{
			better = shooterDistanceSquared < bestShooterDistanceSquared;
		}
		else
		{
			better = entity.Index < bestSlot;
		}

		if (!better)
		{
			return;
		}

		bestIndex = index;
		bestBounceHits = bounceHits;
		bestShooterDistanceSquared = shooterDistanceSquared;
		bestSlot = entity.Index;
		bestCenter = center;
	}

	private void EnsureQuery(World world)
	{
		if (_targetQuery is not null)
		{
			return;
		}

		_targetQuery = world.Query(new[]
		{
			world.Register<IncomingDamage>(),
			world.Register<Hurtbox>(),
			world.Register<Team>(),
			world.Register<Transform3>(),
			world.Register<TargetCombatStats>(),
		});
	}

	private void FindFocus()
	{
		_targetQuery!.ForEach<IncomingDamage, Team, Transform3>(this);
	}

	// ─────────────────────────────────────────────────────────────
	// ISpanAction 实现
	// ─────────────────────────────────────────────────────────────

	/// <inheritdoc />
	void ISpanAction<IncomingDamage, Team, Transform3>.Execute(
		Span<IncomingDamage> incoming, Span<Team> teams, Span<Transform3> transforms, int count)
	{
		// 第一遍：找焦点。优先 PlayerInput，没有则退回第一个存活的玩家阵营实体。
		World world = _world!;
		bool foundInput = false;
		bool foundAny = false;
		Vector3 anyPosition = default;

		for (int i = 0; i < count; i++)
		{
			if (teams[i].Value != TeamId.Player)
			{
				continue;
			}

			Entity entity = incoming[i].Owner;

			if (world.TryGet(entity, out DeathState death) && death.IsDead)
			{
				continue;
			}

			if (!foundInput && world.TryGet(entity, out ActorIdentity identity) && identity.Control == ControlScheme.PlayerInput)
			{
				foundInput = true;
				_hasFocus = true;
				_focusPosition = transforms[i].Position;
			}
			else if (!foundAny)
			{
				foundAny = true;
				anyPosition = transforms[i].Position;
			}
		}

		if (!foundInput && foundAny)
		{
			_hasFocus = true;
			_focusPosition = anyPosition;
		}
	}

	/// <inheritdoc />
	void ISpanAction<IncomingDamage, Team, Transform3, TargetCombatStats>.Execute(
		Span<IncomingDamage> incoming, Span<Team> teams, Span<Transform3> transforms, Span<TargetCombatStats> stats, int count)
	{
		for (int i = 0; i < count; i++)
		{
			if (_count >= _entities.Length)
			{
				int grown = _entities.Length * 2;
				Array.Resize(ref _entities, grown);
				Array.Resize(ref _positions, grown);
				Array.Resize(ref _teams, grown);
				Array.Resize(ref _next, grown);
			}

			Entity entity = incoming[i].Owner;
			Vector3 position = transforms[i].Position;
			TeamId team = teams[i].Value;

			float distanceToPlayer;
			if (team == TeamId.Player)
			{
				distanceToPlayer = 0f;
			}
			else if (_hasFocus)
			{
				distanceToPlayer = Vector3.Distance(position, _focusPosition);
			}
			else
			{
				distanceToPlayer = float.PositiveInfinity;
			}

			_entities[_count] = entity;
			_positions[_count] = position;
			_teams[_count] = team;
			stats[i].DistanceToPlayer = distanceToPlayer;

			long key = CellKey(position.X, position.Z);
			_next[_count] = _cellHead.TryGetValue(key, out int head) ? head : -1;
			_cellHead[key] = _count;
			_count++;
		}
	}

	// ─────────────────────────────────────────────────────────────
	// 网格坐标
	// ─────────────────────────────────────────────────────────────

	private static int CellCoord(float v) => (int)MathF.Floor(v / CellSizeMeters);

	private static long CellKey(float x, float z) => CellKeyFromCoord(CellCoord(x), CellCoord(z));

	private static long CellKeyFromCoord(int x, int z) => ((long)x << 32) ^ (uint)z;
}
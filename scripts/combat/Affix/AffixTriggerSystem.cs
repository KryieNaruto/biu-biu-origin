using System;
using Game.Actor;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

/// <summary>
/// <b>词条触发系统</b>：消费 <see cref="HitBuffer"/>（OnHit）与 <see cref="ProjectileExpireBuffer"/>（OnExpire），
/// 按 Priority 执行 <see cref="AffixActionExecutor"/>。
/// <para>
/// <b>为什么命中要用游标</b>：HitBuffer 由 Update 组的 ImpactEventSystem 清空，一个渲染帧可能跑多个固定步；
/// 游标记住本步之前已消费的位置，避免同一批命中被重复触发。
/// </para>
/// <para>
/// <b>冷却/次数状态</b>：定长数组（不分配），键 = (宿主实体, 槽位序号)。宿主死亡后状态被压缩掉。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(ProjectileMotionSystem))]
[UpdateAfter(typeof(DamageResolutionSystem))]
[Module("fire_primary")]
public sealed class AffixTriggerSystem : SystemBase
{
	private const int StateCapacity = 512; // arch-ok: 定长状态表容量（内存预分配，不是玩法数值）

	private readonly HitBuffer _hits;
	private readonly ProjectileExpireBuffer _expires;
	private readonly ContentIndex _index;
	private readonly AffixActionExecutor _executor;

	private readonly AffixRuntimeState[] _states = new AffixRuntimeState[StateCapacity];
	private int _stateCount;

	private int _hitCursor;

	public AffixTriggerSystem(
		ContentIndex index,
		ObjectBitMatrix objectTags,
		HitBuffer hits,
		ProjectileExpireBuffer expires,
		ContentSpawner spawner,
		IActorStatReader? statReader = null)
	{
		_index = index ?? throw new ArgumentNullException(nameof(index));
		_hits = hits ?? throw new ArgumentNullException(nameof(hits));
		_expires = expires ?? throw new ArgumentNullException(nameof(expires));
		_executor = new AffixActionExecutor(WorldOrThrow(spawner), index, spawner, objectTags, statReader);
	}

	/// <summary>spawner 必须已绑定世界（ContentSpawner 构造时已注入）。</summary>
	private static World WorldOrThrow(ContentSpawner spawner) =>
		spawner is null ? throw new ArgumentNullException(nameof(spawner)) : spawner.World;

	/// <inheritdoc />
	public override string Name => "AffixTrigger";

	public int TriggeredLastFrame { get; private set; }
	public int SkippedConditionLastFrame { get; private set; }
	public int SkippedCooldownLastFrame { get; private set; }
	public int SkippedMaxTriggersLastFrame { get; private set; }
	public int SkippedActionLastFrame { get; private set; }
	public int DroppedStateLastFrame { get; private set; }
	public int HealedLastFrame { get; private set; }
	public int KnockbacksLastFrame { get; private set; }
	public int SpawnedLastFrame { get; private set; }
	public int TotalTriggered { get; private set; }

	/// <summary>Heal 找不到开火者/Health 的累计次数（数据配了回血但链上没人可回 —— 缺口要能被看见）。</summary>
	public int MissingHealTargetCount => _executor.MissingHealTargetCount;

	/// <summary>Knockback 找不到目标/Velocity 的累计次数。</summary>
	public int MissingKnockbackTargetCount => _executor.MissingKnockbackTargetCount;

	protected override void OnExecute(float deltaTime)
	{
		TriggeredLastFrame = 0;
		SkippedConditionLastFrame = 0;
		SkippedCooldownLastFrame = 0;
		SkippedMaxTriggersLastFrame = 0;
		SkippedActionLastFrame = 0;
		DroppedStateLastFrame = 0;
		HealedLastFrame = 0;
		KnockbacksLastFrame = 0;
		SpawnedLastFrame = 0;

		AdvanceState(deltaTime);

		int hitCount = _hits.Count;
		if (hitCount < _hitCursor)
		{
			_hitCursor = 0;
		}
		ReadOnlySpan<HitRecord> records = _hits.Records;
		for (int i = _hitCursor; i < records.Length; i++)
		{
			ProcessHit(in records[i]);
		}
		_hitCursor = hitCount;

		ReadOnlySpan<ProjectileExpireEvent> expires = _expires.Records;
		for (int i = 0; i < expires.Length; i++)
		{
			ProcessExpire(in expires[i]);
		}
		_expires.Clear();

		TotalTriggered += TriggeredLastFrame;
	}

	private void AdvanceState(float deltaTime)
	{
		int write = 0;
		for (int i = 0; i < _stateCount; i++)
		{
			AffixRuntimeState state = _states[i];
			if (!World.IsAlive(state.Owner))
			{
				continue;
			}
			if (state.CooldownRemaining > 0f)
			{
				state.CooldownRemaining -= deltaTime;
				if (state.CooldownRemaining < 0f)
				{
					state.CooldownRemaining = 0f;
				}
			}
			_states[write++] = state;
		}
		_stateCount = write;
	}

	private void ProcessHit(in HitRecord record)
	{
		Entity projectile = record.Projectile;
		Entity target = record.Target;
		Entity source = record.ShooterIndex >= 0
			? new Entity(record.ShooterIndex, record.ShooterGeneration)
			: Entity.None;

		NVector3 position = record.Position;
		NVector3 direction = NVector3.UnitZ;
		int chainDepth = 0;
		TeamId team = TeamId.Neutral;
		if (World.TryGet(projectile, out ProjectileMotion motion))
		{
			direction = motion.LaunchDirection;
			chainDepth = motion.ChainDepth;
		}
		if (World.TryGet(projectile, out Team projectileTeam))
		{
			team = projectileTeam.Value;
		}

		Entity sourceWeapon = Entity.None;
		if (World.TryGet(projectile, out DamageProfile profile))
		{
			sourceWeapon = profile.SourceWeapon;
		}

		ProjectileContract? projectileContract = TryProjectileContract(projectile);
		if (projectileContract is not null)
		{
			ProcessSlots(
				projectile, projectileContract.AffixSlot0, projectileContract.AffixSlot1,
				projectileContract.AffixSlot2, projectileContract.AffixSlot3, projectileContract.AffixCount,
				AffixTrigger.OnHit, target, source, sourceWeapon,
				in position, in direction, team, chainDepth, projectileContract.MaxChainDepth, record.DamageType);
		}

		if (!sourceWeapon.IsNone && World.TryGet(sourceWeapon, out WeaponState weaponState)
			&& weaponState.ContractSlot >= 0)
		{
			WeaponContract? weapon = _index.GetWeapon(weaponState.ContractSlot);
			if (weapon is not null)
			{
				ProcessSlots(
					sourceWeapon, weapon.AffixSlot0, weapon.AffixSlot1, weapon.AffixSlot2, weapon.AffixSlot3,
					weapon.AffixCount, AffixTrigger.OnHit, target, source, sourceWeapon,
					in position, in direction, team, 0, int.MaxValue, record.DamageType);
			}
		}
	}

	private void ProcessExpire(in ProjectileExpireEvent ev)
	{
		ProjectileContract? contract = _index.GetProjectile(ev.ContractSlot);
		if (contract is null)
		{
			return;
		}
		ProcessSlots(
			ev.Projectile, contract.AffixSlot0, contract.AffixSlot1, contract.AffixSlot2, contract.AffixSlot3,
			contract.AffixCount, AffixTrigger.OnExpire, Entity.None, ev.Source, ev.SourceWeapon,
			in ev.Position, in ev.Direction, ev.Team, ev.ChainDepth, contract.MaxChainDepth, ev.DamageType);
	}

	private ProjectileContract? TryProjectileContract(Entity projectile)
	{
		if (!World.TryGet(projectile, out ContentSlot content))
		{
			return null;
		}
		if (content.ContractKind == Capability.ProjectileMotion && content.ContractSlot >= 0)
		{
			return _index.GetProjectile(content.ContractSlot);
		}
		if (content.ObjectSlot >= 0)
		{
			ObjectArchetype? archetype = _index.GetObject(content.ObjectSlot);
			return archetype?.ProjectileContract;
		}
		return null;
	}

	private void ProcessSlots(
		Entity owner,
		int slot0, int slot1, int slot2, int slot3, int affixCount,
		AffixTrigger trigger,
		Entity target,
		Entity source,
		Entity sourceWeapon,
		in NVector3 position,
		in NVector3 direction,
		TeamId team,
		int chainDepth,
		int chainDepthLimit,
		DamageType damageType)
	{
		if (affixCount <= 0)
		{
			return;
		}

		uint used = 0;
		for (int pass = 0; pass < AffixContract.MaxSlotsPerOwner; pass++)
		{
			int bestIndex = -1;
			int bestPriority = int.MaxValue;
			for (int k = 0; k < AffixContract.MaxSlotsPerOwner; k++)
			{
				if ((used & (1u << k)) != 0)
				{
					continue;
				}
				int affixSlot = SlotAt(slot0, slot1, slot2, slot3, k);
				if (affixSlot < 0)
				{
					continue;
				}
				AffixContract? candidate = _index.GetAffix(affixSlot);
				if (candidate is null || candidate.Value.Trigger != trigger)
				{
					continue;
				}
				int priority = candidate.Value.Priority;
				if (priority < bestPriority)
				{
					bestPriority = priority;
					bestIndex = k;
				}
			}
			if (bestIndex < 0)
			{
				break;
			}
			used |= 1u << bestIndex;

			int slot = SlotAt(slot0, slot1, slot2, slot3, bestIndex);
			AffixContract? found = _index.GetAffix(slot);
			if (found is null)
			{
				continue;
			}
			AffixContract affix = found.Value;
			ExecuteSlot(owner, bestIndex, in affix, trigger, target, source, sourceWeapon,
				in position, in direction, team, chainDepth, chainDepthLimit, damageType);
		}
	}

	private void ExecuteSlot(
		Entity owner,
		int slotIndex,
		in AffixContract affix,
		AffixTrigger trigger,
		Entity target,
		Entity source,
		Entity sourceWeapon,
		in NVector3 position,
		in NVector3 direction,
		TeamId team,
		int chainDepth,
		int chainDepthLimit,
		DamageType damageType)
	{
		Entity subject = trigger == AffixTrigger.OnHit ? target : source;
		if (!_executor.Matches(in affix, subject))
		{
			SkippedConditionLastFrame++;
			return;
		}

		int stateIndex = FindOrAddState(owner, slotIndex);
		if (stateIndex < 0)
		{
			DroppedStateLastFrame++;
			return;
		}
		ref AffixRuntimeState state = ref _states[stateIndex];
		if (state.CooldownRemaining > 0f)
		{
			SkippedCooldownLastFrame++;
			return;
		}
		if (affix.MaxTriggers >= 0 && state.TriggersUsed >= affix.MaxTriggers)
		{
			SkippedMaxTriggersLastFrame++;
			return;
		}
		if (!_executor.Execute(in affix, owner, source, sourceWeapon, in position, in direction, team,
			chainDepth, chainDepthLimit, damageType, target, out _))
		{
			SkippedActionLastFrame++;
			return;
		}

		state.TriggersUsed++;
		state.CooldownRemaining = affix.CooldownSeconds > 0f ? affix.CooldownSeconds : 0f;
		TriggeredLastFrame++;
		switch (affix.ActionKind)
		{
			case AffixAction.Heal:
				HealedLastFrame++;
				break;
			case AffixAction.Knockback:
				KnockbacksLastFrame++;
				break;
			default:
				SpawnedLastFrame++;
				break;
		}
	}

	private int FindOrAddState(Entity owner, int slotIndex)
	{
		for (int i = 0; i < _stateCount; i++)
		{
			if (_states[i].Owner.Index == owner.Index
				&& _states[i].Owner.Generation == owner.Generation
				&& _states[i].SlotIndex == slotIndex)
			{
				return i;
			}
		}
		if (_stateCount >= _states.Length)
		{
			return -1;
		}
		_states[_stateCount] = new AffixRuntimeState { Owner = owner, SlotIndex = slotIndex };
		return _stateCount++;
	}

	private static int SlotAt(int slot0, int slot1, int slot2, int slot3, int index) => index switch
	{
		0 => slot0,
		1 => slot1,
		2 => slot2,
		3 => slot3,
		_ => ContentIndex.NoneSlot,
	};

	private struct AffixRuntimeState
	{
		public Entity Owner;
		public int SlotIndex;
		public float CooldownRemaining;
		public int TriggersUsed;
	}
}
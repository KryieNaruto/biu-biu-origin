using System;
using Game.Actor;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

/// <summary>
/// 词条动作的**唯一执行器**：SpawnActor / SpawnProjectile / Heal / Knockback 都只在这里实现一次。
/// <para>Heal 是 <see cref="Health"/> 的第二个写入方（第一个是伤害结算），必须集中在这里。</para>
/// <para>结构变更（生成实体）一律走 <see cref="ContentSpawner"/>，它内部走 World.Commands（J5）。</para>
/// </summary>
public sealed class AffixActionExecutor
{
	private readonly World _world;
	private readonly ContentIndex _index;
	private readonly ContentSpawner _spawner;
	private readonly ObjectBitMatrix? _objectTags;
	private readonly IActorStatReader? _statReader;

	public AffixActionExecutor(
		World world,
		ContentIndex index,
		ContentSpawner spawner,
		ObjectBitMatrix? objectTags,
		IActorStatReader? statReader = null)
	{
		_world = world ?? throw new ArgumentNullException(nameof(world));
		_index = index ?? throw new ArgumentNullException(nameof(index));
		_spawner = spawner ?? throw new ArgumentNullException(nameof(spawner));
		_objectTags = objectTags;
		_statReader = statReader;
	}

	/// <summary>
	/// 条件匹配：无 ConditionTags = 永远匹配；有则要求 subject 的物件标签里**任意一个**命中条件位集。
	/// <paramref name="_objectTags"/> 为 null（纯工厂兼容路径）时，带条件的词条一律不匹配。
	/// </summary>
	/// <summary>Heal 找不到开火者（或开火者没有 Health）的次数：数据配了回血但链上没人可回。</summary>
	public int MissingHealTargetCount { get; private set; }

	/// <summary>Knockback 找不到目标（或目标没有 Velocity）的次数。</summary>
	public int MissingKnockbackTargetCount { get; private set; }

	public bool Matches(in AffixContract affix, Entity subject)
	{
		if (!affix.HasConditions)
		{
			return true;
		}
		if (_objectTags is null || subject.IsNone)
		{
			return false;
		}
		if (!_world.TryGet(subject, out ContentSlot slot) || slot.ObjectSlot < 0)
		{
			return false;
		}
		int word0 = _objectTags.Mask(slot.ObjectSlot, 0);
		int word1 = _objectTags.Mask(slot.ObjectSlot, 32);
		return ((word0 & affix.ConditionMask0) != 0) || ((word1 & affix.ConditionMask1) != 0);
	}

	/// <summary>执行一条词条动作。返回 true = 动作真的产生了效果。</summary>
	public bool Execute(
		in AffixContract affix,
		Entity owner,
		Entity source,
		Entity sourceWeapon,
		in NVector3 position,
		in NVector3 direction,
		TeamId team,
		int chainDepth,
		int chainDepthLimit,
		DamageType damageType,
		Entity target,
		out Entity produced)
	{
		_ = owner;
		produced = Entity.None;

		switch (affix.ActionKind)
		{
			case AffixAction.SpawnActor:
			{
				if (chainDepth >= chainDepthLimit)
				{
					return false;
				}
				if (affix.TargetObjectSlot < 0)
				{
					return false;
				}
				return _spawner.TrySpawnActor(affix.TargetObjectSlot, in position, team, out produced);
			}

			case AffixAction.SpawnProjectile:
			{
				if (chainDepth >= chainDepthLimit)
				{
					return false;
				}
				if (affix.TargetObjectSlot < 0)
				{
					return false;
				}
				ObjectArchetype? archetype = _index.GetObject(affix.TargetObjectSlot);
				ProjectileContract? projectile = archetype?.ProjectileContract;
				if (projectile is null)
				{
					return false;
				}
				int projectileSlot = _index.ProjectileSlotOf(projectile.DefId);
				if (projectileSlot < 0)
				{
					return false;
				}
				NVector3 launch = direction;
				if (launch.LengthSquared() <= 1e-6f) // arch-ok: 零方向退化阈值（数学常量）
				{
					launch = NVector3.UnitZ;
				}
				return _spawner.TrySpawnProjectile(
					projectileSlot, in position, in launch, team, source, sourceWeapon,
					chainDepth + 1, 1f, damageType, out produced);
			}

			case AffixAction.ModifyStat:
				// 被动属性增量由 ProgressionContentTable + AffixFold 消费，绝不该走到动作执行器。
				throw new GameEcsException(
					"AffixAction.ModifyStat 是数值折叠词条，由 ProgressionContentTable + AffixFold 消费，不走 AffixActionExecutor。");

			case AffixAction.Heal:
			{
				if (source.IsNone || !_world.TryGet(source, out Health health))
				{
					MissingHealTargetCount++;
					return false;
				}
				float amount = ResolveValue(in affix, chainDepth, source);
				if (amount <= 0f)
				{
					return false;
				}
				health.Current = MathF.Min(health.Max, health.Current + amount);
				_world.Set(source, health);
				return true;
			}

			case AffixAction.Knockback:
			{
				if (target.IsNone || !_world.TryGet(target, out Velocity velocity))
				{
					MissingKnockbackTargetCount++;
					return false;
				}
				float amount = ResolveValue(in affix, chainDepth, source);
				if (amount <= 0f)
				{
					return false;
				}
				NVector3 push = direction;
				push.Y = 0f; // 俯视角：只走水平面
				if (push.LengthSquared() <= 1e-6f) // arch-ok: 零方向退化阈值（数学常量）
				{
					if (!_world.TryGet(target, out Transform3 targetTransform)
						|| source.IsNone
						|| !_world.TryGet(source, out Transform3 sourceTransform))
					{
						return false;
					}
					push = targetTransform.Position - sourceTransform.Position;
					push.Y = 0f;
				}
				float lengthSquared = push.LengthSquared();
				if (lengthSquared <= 1e-6f) // arch-ok: 零方向退化阈值（数学常量）
				{
					return false;
				}
				push /= MathF.Sqrt(lengthSquared);
				velocity.Linear += push * amount;
				_world.Set(target, velocity);
				return true;
			}

			default:
				// 枚举加了成员却没有实现 = 静默失效（规则5 §3.4-D），宁可当场炸。
				throw new GameEcsException(string.Concat(
					"AffixAction.", affix.ActionKind.ToString(),
					" 尚未在 AffixActionExecutor.Execute 里实现。请实现它，或显式拒绝 —— 不要落进 default。"));
		}
	}

	private float ResolveValue(in AffixContract affix, int chainDepth, Entity source)
	{
		// stat: 必须从开火者数值包读真实值。没有注入读取后端 = 不能静默成 0（红线 15），当场炸。
		if (affix.Value.Source == ValueSource.Stat)
		{
			if (_statReader is null)
			{
				throw new GameEcsException(
					"词条 Value 使用了 stat:...，但 AffixActionExecutor 没有注入 IActorStatReader；"
					+ "请由宿主注入开火者数值读取后端（CharacterSession 已注入），不要静默按 0 处理。");
			}
			float statValue = _statReader.Read(source, affix.Value.StatValue, 0f);
			return statValue * (affix.Value.A == 0f ? 1f : affix.Value.A);
		}

		var world = new ForgeValueWorld(_index, registry: null!, chainDepth, 0, 1, _spawner.Random);
		var ctx = new ValueContext(world, default, _spawner.Random);
		return ValueResolver.Resolve(in affix.Value, in ctx);
	}
}
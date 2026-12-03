using System;
using Game.Actor;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

/// <summary>
/// 词条动作的**唯一执行器**：SpawnProjectile / Heal / Knockback 都只在这里实现一次。
/// <para>SpawnActor 已在 T205 删除；<see cref="AffixAction"/> 只剩这三个行为动作与 ModifyStat。</para>
/// <para>Heal 是 <see cref="Health"/> 的第二个写入方（第一个是伤害结算），必须集中在这里。</para>
/// <para>结构变更（生成实体）一律走 <see cref="ContentSpawner"/>，它内部走 World.Commands（J5）。</para>
/// </summary>
public sealed class AffixActionExecutor
{
	private readonly World _world;
	private readonly ContentSpawner _spawner;

	public AffixActionExecutor(World world, ContentSpawner spawner)
	{
		_world = world ?? throw new ArgumentNullException(nameof(world));
		_spawner = spawner ?? throw new ArgumentNullException(nameof(spawner));
	}

	/// <summary>
	/// 条件匹配：T197 删除 Objects 标签网格后，带 ConditionTags 的词条没有可判定的标签位集，
	/// 一律视为不匹配（而不是静默当成「无条件」）。
	/// </summary>
	/// <summary>Heal 找不到开火者（或开火者没有 Health）的次数：数据配了回血但链上没人可回。</summary>
	public int MissingHealTargetCount { get; private set; }

	/// <summary>Knockback 找不到目标（或目标没有 Velocity）的次数。</summary>
	public int MissingKnockbackTargetCount { get; private set; }

	/// <summary>T208：Reload 找不到可补充弹夹（无武器 / 无限弹药 / 未配置弹匣）的次数。</summary>
	public int MissingReloadTargetCount { get; private set; }

	/// <summary>
	/// T208：执行 <see cref="AffixAction.Reload"/> —— 把当前武器的备弹补满。
	/// 返回 false 表示没有可补充的弹夹（无 <see cref="WeaponState"/> / <see cref="WeaponState.AmmoUnlimited"/> / 未配置）。
	/// </summary>
	public bool Reload(Entity owner)
	{
		if (owner.IsNone || !_world.TryGet(owner, out WeaponState weapon) || weapon.AmmoMax <= 0)
		{
			MissingReloadTargetCount++;
			return false;
		}
		weapon.AmmoCurrent = weapon.AmmoMax;
		_world.Set(owner, weapon);
		return true;
	}

	public bool Matches(in AffixContract affix, Entity subject)
	{
		_ = subject;
		return !affix.HasConditions;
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
			case AffixAction.SpawnProjectile:
			{
				if (chainDepth >= chainDepthLimit)
				{
					return false;
				}
				// BindAffix 已把 Target 解析成 Projectiles 槽位。
				int projectileSlot = affix.TargetObjectSlot;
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
				float amount = affix.Value;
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
				float amount = affix.Value;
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

	}
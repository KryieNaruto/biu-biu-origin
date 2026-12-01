using System;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace Game.Skill;

/// <summary>
/// <b>切换武器</b>（<see cref="ISkill"/> 实现，装在 <see cref="SkillSlot.WeaponSwap"/> 槽，默认 Q 键）：
/// 在内容表的武器列表里循环，跳过不是「手持武器」的投送方式。
/// <para>
/// <b>为什么只接受 <see cref="WeaponDelivery.Projectile"/> / <see cref="WeaponDelivery.Melee"/></b>：
/// 调试关卡要的是「按 Q 换一把能拿着打的枪/近战」，而武器表里还混着生怪、瞬时、光束、光环、
/// 抛掷这些投送方式。它们也是合法的 <c>Objects</c> 行，但切过去之后左键并不会变成另一把枪。
/// </para>
/// <para>
/// <b>为什么不直接改 <see cref="WeaponState.ContractSlot"/></b>：<c>WeaponTriggerSystem</c> 是
/// <see cref="WeaponState"/> 计时字段的唯一写入方（J1）。本技能只把「切到哪个槽位」作为结果带回，
/// 由 <c>SkillCastSystem</c> 登记成请求（<see cref="WeaponState.HasPendingSwap"/>），
/// <c>WeaponTriggerSystem</c> 下一帧落地并清掉上把武器的阶段/冷却/蓄力。
/// 这样切武器不会在遍历中途改结构，也不会与开火节奏系统抢同一批字段。
/// </para>
/// <para>
/// <b>为什么读 <see cref="WeaponState.PendingContractSlot"/></b>：同一帧内连按 Q 时，
/// 应以「上一次请求的目标」为起点继续往后找，而不是反复从当前生效（尚未落地）的武器开始。
/// </para>
/// </summary>
public sealed class WeaponSwapSkill : ISkill
{
	private readonly int _id;
	private readonly float _cooldownSeconds;
	private readonly float _manaCost;
	private readonly IWeaponContractSource _source;

	/// <summary>
	/// 构造。
	/// </summary>
	/// <param name="id">技能 id（&gt; 0；0 在契约里表示空技能）。</param>
	/// <param name="cooldownSeconds">冷却秒数（数据行原值）。</param>
	/// <param name="manaCost">法力消耗（数据行原值）。</param>
	/// <param name="slot">安装槽（默认 <see cref="SkillSlot.WeaponSwap"/>）。</param>
	/// <param name="source">武器契约来源（必需依赖：循环的候选集合就是内容表的武器列表）。</param>
	public WeaponSwapSkill(
		int id,
		float cooldownSeconds,
		float manaCost,
		SkillSlot slot,
		IWeaponContractSource source)
	{
		if (id <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(id), id, "切武器技能的 id 必须 > 0（0 表示空技能）。");
		}
		_source = source
			?? throw new ArgumentException(
				"WeaponSwapSkill 必须注入 IWeaponContractSource：候选武器来自内容表的武器契约。",
				nameof(source));
		_id = id;
		_cooldownSeconds = cooldownSeconds > 0f ? cooldownSeconds : 0f;
		_manaCost = manaCost > 0f ? manaCost : 0f;
		DefaultSlot = slot;
	}

	/// <inheritdoc />
	public int Id => _id;

	/// <inheritdoc />
	public string DefId => string.Empty;

	/// <inheritdoc />
	public SkillSlot DefaultSlot { get; }

	/// <inheritdoc />
	public float CooldownSeconds => _cooldownSeconds;

	/// <inheritdoc />
	public float ManaCost => _manaCost;

	/// <summary>预检：有世界句柄，且武器表里至少有两把可切换的武器。无副作用。</summary>
	public bool CanCast(in SkillContext ctx) =>
		ctx.World is not null
		&& ctx.World.Ecs is not null
		&& _source.Index.WeaponCount > 1;

	/// <summary>
	/// 从当前武器（或本帧尚未落地的切换请求）之后开始，找下一把 <c>Projectile</c> / <c>Melee</c> 武器。
	/// <para>找不到就明确失败（<see cref="SkillCastFailure.TargetInvalid"/>），不把"只有一把枪"当成成功。</para>
	/// </summary>
	public SkillCastResult Cast(in SkillContext ctx)
	{
		if (ctx.World?.Ecs is null)
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		if (!ctx.World.Ecs.TryGet<WeaponState>(ctx.CasterEntity, out WeaponState weapon))
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		int count = _source.Index.WeaponCount;
		if (count <= 0)
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		// 上一次请求优先（同帧连按时继续往后切）；没有请求才从当前生效武器开始。
		int current = weapon.HasPendingSwap ? weapon.PendingContractSlot : weapon.ContractSlot;
		if (current < 0 || current >= count)
		{
			// NoContractSlot / 越界槽位：下一把从列表头开始，即把 current 当成"最后一把"。
			current = count - 1;
		}

		for (int offset = 1; offset < count; offset++)
		{
			int candidate = (current + offset) % count;
			WeaponContract? contract = _source.Index.GetWeapon(candidate);
			if (contract is null)
			{
				continue;
			}
			if (contract.Delivery == WeaponDelivery.Projectile || contract.Delivery == WeaponDelivery.Melee)
			{
				return SkillCastResult.SwapWeapon(candidate);
			}
		}

		return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
	}

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
		// 切武器没有持续效果：落地由 WeaponTriggerSystem 在下一帧完成。
		_ = deltaTime;
		_ = ctx;
	}
}
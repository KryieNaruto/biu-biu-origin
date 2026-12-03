using System;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Skills;

namespace Game.Skill;

/// <summary>
/// <b>换弹</b>：把当前武器的弹匣补满到「武器行容量 + 弹匣词条」。
/// <para>
/// <b>为什么换弹是技能动作而不是词条</b>：动作没有可调数值；可调的「弹匣 +X 发」才是词条
/// （<see cref="StatId.MagazineSizeAdd"/>，由 <see cref="WeaponMagazine.Capacity"/> 计入）。
/// </para>
/// <para>
/// <b>为什么写入走命令门面</b>：施放发生在查询遍历里，直接改组件会违反 J5；
/// <see cref="ICommandSink.Add{T}"/> 在帧末落地，与 <see cref="DashSkill"/> 同一条路径。
/// </para>
/// </summary>
public sealed class ReloadSkill : ISkill
{
	private readonly int _id;
	private readonly float _cooldownSeconds;
	private readonly IWeaponContractSource _weapons;

	/// <summary>构造。</summary>
	/// <param name="id">技能 id（&gt; 0）。</param>
	/// <param name="cooldownSeconds">冷却秒数（数据行原值）。</param>
	/// <param name="slot">安装槽（通常 Signature）。</param>
	/// <param name="weapons">武器契约来源（弹匣容量来自武器行）。</param>
	public ReloadSkill(int id, float cooldownSeconds, SkillSlot slot, IWeaponContractSource weapons)
	{
		if (id <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(id), id, "换弹技能的 id 必须 > 0（0 表示空技能）。");
		}
		_weapons = weapons
			?? throw new ArgumentException(
				"ReloadSkill 必须注入 IWeaponContractSource：弹匣容量来自武器契约。",
				nameof(weapons));
		_id = id;
		_cooldownSeconds = cooldownSeconds > 0f ? cooldownSeconds : 0f;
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

	/// <summary>预检：身上有武器、且这把武器有限弹匣。无副作用。</summary>
	public bool CanCast(in SkillContext ctx) =>
		ctx.IsOffCooldown
		&& ctx.World is not null
		&& ctx.World.Ecs is not null
		&& ctx.World.Ecs.TryGet(ctx.CasterEntity, out WeaponState weapon)
		&& CapacityOf(in ctx, in weapon) > 0;

	/// <inheritdoc />
	public SkillCastResult Cast(in SkillContext ctx)
	{
		if (ctx.World is null || ctx.World.Ecs is null
			|| !ctx.World.Ecs.TryGet(ctx.CasterEntity, out WeaponState weapon))
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		int capacity = CapacityOf(in ctx, in weapon);
		if (capacity <= 0)
		{
			// 不限弹 / 没配弹匣：没有「装填」这回事，显式失败而不是假装成功。
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		weapon.AmmoCurrent = capacity;
		ctx.World.Commands.Add(ctx.CasterEntity, weapon);
		return SkillCastResult.Ok();
	}

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
		// 换弹没有持续效果。
	}

	/// <summary>有效容量 = 武器行 MagazineSize + 施放者的 MagazineSizeAdd 词条。</summary>
	private int CapacityOf(in SkillContext ctx, in WeaponState weapon)
	{
		WeaponContract? contract = null;
		if (weapon.ContractSlot >= 0 && _weapons.TryResolve(weapon.ContractSlot, out WeaponContract? resolved))
		{
			contract = resolved;
		}
		float bonus = ctx.World.StatsOf(ctx.CasterActorId)?.Get(StatId.MagazineSizeAdd) ?? 0f;
		return WeaponMagazine.Capacity(contract, bonus);
	}
}
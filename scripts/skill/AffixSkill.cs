using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Skills;

namespace Game.Skill;

/// <summary>
/// <b>T208：技能 = 词条 + 视觉</b>。施放时按优先级顺序执行一组 OnCast 词条，
/// 再按 <see cref="_vfxId"/> 生成一次表现特效。
/// <para>
/// <b>为什么技能本身不再有「种类」</b>：射击、冲刺、切武器、装弹都是<b>词条动作</b>；
/// 一个技能能做什么，由它挂的词条描述。于是「新增一个技能组合」= 数据里换一组词条，
/// 不需要新增实现类、也不需要改工厂的分发表（规则7）。
/// </para>
/// <para>
/// <b>为什么动作失败要显式返回 false</b>：全部动作失败 ⇒ 本次施放返回
/// <see cref="SkillCastFailure.TargetInvalid"/>，由技能系统据此不进入冷却、HUD 显示原因。
/// 静默成功会让"按了没反应但冷却照样走"变成不可诊断的静默失效。
/// </para>
/// </summary>
public sealed class AffixSkill : ISkill
{
	private readonly int _id;
	private readonly string _defId;
	private readonly float _cooldownSeconds;
	private readonly AffixContract[] _affixes;
	private readonly string _vfxId;
	private readonly Func<AffixActionExecutor?>? _executor;
	private readonly ISkill? _weaponAttack;
	private readonly ISkill? _dash;
	private readonly ISkill? _swapWeapon;

	/// <summary>构造。</summary>
	/// <param name="id">技能 id（&gt; 0；0 表示空技能）。</param>
	/// <param name="defId">技能定义 id（characters.xlsx/Skills.Id 的字符串形式）。</param>
	/// <param name="slot">安装槽。</param>
	/// <param name="cooldownSeconds">冷却秒数（数据行原值）。</param>
	/// <param name="affixes">施放时按顺序执行的词条（已按 Priority 排好）。</param>
	/// <param name="vfxId">施放特效 id（空 = 无特效）。</param>
	/// <param name="executor">Reload 动作的执行器工厂（延迟取）。</param>
	/// <param name="weaponAttack">WeaponAttack 动作的技能载体。</param>
	/// <param name="dash">Dash 动作的技能载体。</param>
	/// <param name="swapWeapon">SwapWeapon 动作的技能载体。</param>
	public AffixSkill(
		int id,
		string defId,
		SkillSlot slot,
		float cooldownSeconds,
		AffixContract[] affixes,
		string vfxId,
		Func<AffixActionExecutor?>? executor,
		ISkill? weaponAttack,
		ISkill? dash,
		ISkill? swapWeapon)
	{
		if (id <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(id), id, "技能 id 必须 > 0（0 表示空技能）。");
		}
		_id = id;
		_defId = defId ?? string.Empty;
		DefaultSlot = slot;
		_cooldownSeconds = cooldownSeconds > 0f ? cooldownSeconds : 0f;
		_affixes = affixes ?? Array.Empty<AffixContract>();
		_vfxId = vfxId ?? string.Empty;
		_executor = executor;
		_weaponAttack = weaponAttack;
		_dash = dash;
		_swapWeapon = swapWeapon;
	}

	/// <inheritdoc />
	public int Id => _id;

	/// <inheritdoc />
	public string DefId => _defId;

	/// <inheritdoc />
	public SkillSlot DefaultSlot { get; }

	/// <inheritdoc />
	public float CooldownSeconds => _cooldownSeconds;

	/// <summary>本技能挂载的词条（按执行顺序）。测试与 HUD 用来确认「这个技能会做什么」。</summary>
	public IReadOnlyList<AffixContract> Affixes => _affixes;

	/// <inheritdoc />
	public bool CanCast(in SkillContext ctx) => ctx.IsOffCooldown;

	/// <inheritdoc />
	public SkillCastResult Cast(in SkillContext ctx)
	{
		// 没有词条 = 空技能（可以只有特效）。按契约算成功，冷却照走。
		bool succeeded = _affixes.Length == 0;

		for (int i = 0; i < _affixes.Length; i++)
		{
			if (Execute(_affixes[i], in ctx))
			{
				succeeded = true;
			}
		}

		if (!succeeded)
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		if (!string.IsNullOrEmpty(_vfxId) && ctx.World is not null)
		{
			ctx.World.Commands.SpawnEffect(_vfxId, BuildSpawnPoint(in ctx));
		}
		return SkillCastResult.Ok();
	}

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
		// 词条技能没有持续效果；冷却由 SkillCastSystem 统一推进。
	}

	/// <summary>执行一条词条动作；返回 true = 动作真的产生了效果。</summary>
	private bool Execute(in AffixContract affix, in SkillContext ctx)
	{
		switch (affix.ActionKind)
		{
			case AffixAction.Reload:
			{
				AffixActionExecutor? executor = _executor?.Invoke();
				if (executor is null)
				{
					throw new InvalidOperationException("Reload 词条需要 AffixActionExecutor，但宿主没有注入。");
				}
				return executor.Reload(ctx.CasterEntity);
			}

			case AffixAction.WeaponAttack:
			{
				if (_weaponAttack is null)
				{
					throw new InvalidOperationException("WeaponAttack 词条需要武器攻击技能，但工厂没有提供。");
				}
				// 近战（WeaponIsMelee）也是"挥出去了"，Success = true，照样算执行成功。
				return _weaponAttack.Cast(in ctx).Success;
			}

			case AffixAction.Dash:
			{
				if (_dash is null)
				{
					throw new InvalidOperationException("Dash 词条需要冲刺技能，但工厂没有提供。");
				}
				return _dash.Cast(in ctx).Success;
			}

			case AffixAction.SwapWeapon:
			{
				if (_swapWeapon is null)
				{
					throw new InvalidOperationException("SwapWeapon 词条需要切换武器技能，但工厂没有提供。");
				}
				return _swapWeapon.Cast(in ctx).Success;
			}

			default:
				// 枚举加了成员却没有实现 = 静默失效（规则5 §3.4-D），宁可当场炸。
				throw new NotSupportedException(string.Concat(
					"技能 OnCast 不支持动作 ", affix.ActionKind.ToString(),
					"（技能 '", _defId, "'）。请实现它，或显式拒绝 —— 不要落进 default。"));
		}
	}

	/// <summary>施放特效的生成点：施放者位置 + 瞄准朝向的偏航旋转。</summary>
	private static SpawnPoint BuildSpawnPoint(in SkillContext ctx)
	{
		Vector3 direction = ctx.AimDirection;
		if (direction.LengthSquared() <= 1e-6f) // arch-ok: 零方向退化阈值（数学常量）
		{
			return SpawnPoint.At(ctx.Origin);
		}
		float yaw = MathF.Atan2(direction.X, direction.Z);
		return new SpawnPoint(ctx.Origin, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
	}
}
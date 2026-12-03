using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Skills;

namespace Game.Skill;

/// <summary>
/// <b>T221：技能 = 动作 + 词条 + 视觉</b>。施放时先执行技能自己的 <see cref="SkillAction"/>，
/// 再按顺序执行挂载的词条，最后生成一次表现特效。
/// <para>
/// <b>为什么动作不再走词条</b>：动作是技能的身份（换弹 / 打一发 / 冲一段 / 切枪），没有可调数值；
/// 词条只描述「能设数值」的修正。两者混在一起时，词条表既不能当数值表读，也回答不了「这个技能做什么」。
/// </para>
/// <para>
/// <b>为什么动作失败就整体失败</b>：动作是技能的主功能；它失败却报成功，技能会照常进冷却，
/// 玩家看到的是「按了没反应，还进冷却了」。
/// </para>
/// </summary>
public sealed class AffixSkill : ISkill
{
	private readonly int _id;
	private readonly string _defId;
	private readonly float _cooldownSeconds;
	private readonly SkillAction _action;
	private readonly ISkill? _actionSkill;
	private readonly AffixContract[] _affixes;
	private readonly string _vfxId;
	private readonly Func<AffixActionExecutor?>? _executor;

	/// <summary>构造。</summary>
	/// <param name="id">技能 id（&gt; 0；0 表示空技能）。</param>
	/// <param name="defId">技能定义 id（characters.xlsx/Skills.Id 的字符串形式）。</param>
	/// <param name="slot">安装槽。</param>
	/// <param name="cooldownSeconds">冷却秒数（数据行原值）。</param>
	/// <param name="action">技能动作。</param>
	/// <param name="actionSkill">动作的实现（<see cref="SkillAction.None"/> 时必须为 null）。</param>
	/// <param name="affixes">施放时按顺序执行的词条（已按 Priority 排好）。</param>
	/// <param name="vfxId">施放特效 id（空 = 无特效）。</param>
	/// <param name="executor">词条动作执行器工厂（挂词条时必需，延迟取）。</param>
	public AffixSkill(
		int id,
		string defId,
		SkillSlot slot,
		float cooldownSeconds,
		SkillAction action,
		ISkill? actionSkill,
		AffixContract[] affixes,
		string vfxId,
		Func<AffixActionExecutor?>? executor = null)
	{
		if (id <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(id), id, "技能 id 必须 > 0（0 表示空技能）。");
		}
		if (action != SkillAction.None && actionSkill is null)
		{
			throw new ArgumentException(
				string.Concat("技能 '", defId, "' 配了动作 ", action.ToString(), " 却没有对应的技能实现。"),
				nameof(actionSkill));
		}
		_id = id;
		_defId = defId ?? string.Empty;
		DefaultSlot = slot;
		_cooldownSeconds = cooldownSeconds > 0f ? cooldownSeconds : 0f;
		_action = action;
		_actionSkill = actionSkill;
		_affixes = affixes ?? Array.Empty<AffixContract>();
		_vfxId = vfxId ?? string.Empty;
		_executor = executor;
	}

	/// <inheritdoc />
	public int Id => _id;

	/// <inheritdoc />
	public string DefId => _defId;

	/// <inheritdoc />
	public SkillSlot DefaultSlot { get; }

	/// <inheritdoc />
	public float CooldownSeconds => _cooldownSeconds;

	/// <summary>技能动作（<see cref="SkillAction.None"/> = 只跑词条与视觉）。</summary>
	public SkillAction Action => _action;

	/// <summary>本技能挂载的词条（按执行顺序）。测试与 HUD 用来看「这个技能还会改什么」。</summary>
	public IReadOnlyList<AffixContract> Affixes => _affixes;

	/// <inheritdoc />
	public bool CanCast(in SkillContext ctx) =>
		ctx.IsOffCooldown && (_actionSkill is null || _actionSkill.CanCast(in ctx));

	/// <inheritdoc />
	public SkillCastResult Cast(in SkillContext ctx)
	{
		if (_actionSkill is not null)
		{
			SkillCastResult actionResult = _actionSkill.Cast(in ctx);
			if (!actionResult.Success)
			{
				return actionResult;
			}
			// 动作成功后再跑词条与视觉；返回动作结果（它可能带切武器的槽位等载荷）。
			ExecuteAffixes(in ctx);
			SpawnVfx(in ctx);
			return actionResult;
		}

		// 没有动作 = 纯词条/纯视觉技能：至少一条词条生效才算施放成功。
		bool succeeded = _affixes.Length == 0;
		if (ExecuteAffixes(in ctx))
		{
			succeeded = true;
		}
		if (!succeeded)
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}
		SpawnVfx(in ctx);
		return SkillCastResult.Ok();
	}

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
		// 词条技能没有持续效果；冷却由 SkillCastSystem 统一推进。
	}

	/// <summary>执行全部词条；返回 true = 至少一条产生了效果。</summary>
	private bool ExecuteAffixes(in SkillContext ctx)
	{
		bool any = false;
		for (int i = 0; i < _affixes.Length; i++)
		{
			if (ExecuteAffix(in _affixes[i], in ctx))
			{
				any = true;
			}
		}
		return any;
	}

	/// <summary>
	/// 执行一条施放词条。技能词条只在施放瞬间发生，因此 owner/source 都是施放者、
	/// 没有命中目标（target = None）、链深从 0 开始。
	/// </summary>
	private bool ExecuteAffix(in AffixContract affix, in SkillContext ctx)
	{
		AffixActionExecutor? executor = _executor?.Invoke();
		if (executor is null)
		{
			throw new InvalidOperationException(string.Concat(
				"技能 '", _defId, "' 配置了词条，但宿主没有注入 AffixActionExecutor。"));
		}
		return executor.Execute(
			in affix,
			ctx.CasterEntity,
			ctx.CasterEntity,
			Entity.None,
			ctx.Origin,
			ctx.AimDirection,
			ctx.CasterTeam,
			0,
			int.MaxValue,
			DamageType.Kinetic,
			Entity.None,
			out _);
	}

	/// <summary>施放特效的生成点：施放者位置 + 瞄准朝向的偏航旋转。</summary>
	private void SpawnVfx(in SkillContext ctx)
	{
		if (string.IsNullOrEmpty(_vfxId) || ctx.World is null)
		{
			return;
		}
		ctx.World.Commands.SpawnEffect(_vfxId, BuildSpawnPoint(in ctx));
	}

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
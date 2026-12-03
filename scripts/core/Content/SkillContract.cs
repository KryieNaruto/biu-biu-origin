using System;
using System.Collections.Generic;
using System.Globalization;

namespace Game.Core.Content;

/// <summary>
/// 技能自身的<b>动作</b>（characters.xlsx/Skills.Action）。
/// <para>
/// <b>为什么动作是技能的一列而不是词条</b>：动作是技能的身份（换弹 / 打一发 / 冲一段 / 切枪），
/// 它没有可调数值；词条只收「能设数值」的修正（伤害 +20%、弹匣 +10 发）。
/// 把动作塞进 Affixes 会让词条同时承载两种东西，词条表就不再是「可配置数值表」。
/// </para>
/// <para>每个成员都必须有实现（规则5 §3.4-D）；<see cref="None"/> = 纯词条 / 纯视觉技能。</para>
/// </summary>
public enum SkillAction : byte
{
	/// <summary>没有动作：技能只执行词条与视觉。</summary>
	None = 0,

	/// <summary>用当前武器攻击一次。</summary>
	WeaponAttack = 1,

	/// <summary>给施放者挂冲刺状态。</summary>
	Dash = 2,

	/// <summary>请求切下一把武器。</summary>
	SwapWeapon = 3,

	/// <summary>把当前武器弹匣补满。</summary>
	Reload = 4,
}

/// <summary>
/// <b>技能契约</b>：characters.xlsx/Skills 表的一行 —— 一个技能自己的动作 + 可挂载的词条 + 特效。
/// <para>
/// <b>为什么单独一张 Skills 表</b>：技能身份（id / 显示名 / 词条 / 特效）与「装到哪个技能包的哪个槽」
/// （SkillLoads）是两件事。抽成一行之后，同一个技能可以被多个技能包共享，
/// 「换一个技能的词条 / 特效」= 改这一行，而不是在每个槽位行里重复写。
/// </para>
/// <para>
/// <b>纪律</b>：本类型是纯粹的数据行（无行为方法）。技能的行为与词条执行由运行期系统消费，
/// 表现层只读这里，不往这里写。数值一律来自 Excel，代码里不写任何玩法数值。
/// </para>
/// </summary>
public sealed class SkillContract
{
	/// <summary>构造一条技能契约（字段全部只读，靠构造器一次成型）。</summary>
	/// <param name="id">表内主键（= characters.xlsx/Skills.Id），与 SkillLoads.SkillId 同源。</param>
	/// <param name="defId">稳定字符串形式（= <see cref="Id"/> 的字符串），便于日志 / 查找。</param>
	/// <param name="displayKey">显示名 key（空 = 回退 DefId）。</param>
	/// <param name="action">技能动作（characters.xlsx/Skills.Action）。</param>
	/// <param name="affixIds">挂在技能上的词条 id 列表（可空；只收可设数值的修正，动作不在这里）。</param>
	/// <param name="vfxId">指向 Effects.Id；空 = 无特效。</param>
	public SkillContract(
		int id,
		string defId,
		string displayKey,
		SkillAction action,
		string[] affixIds,
		string vfxId = "")
	{
		Id = id;
		DefId = string.IsNullOrEmpty(defId) ? id.ToString(CultureInfo.InvariantCulture) : defId;
		DisplayKey = displayKey ?? string.Empty;
		Action = action;
		AffixIds = affixIds is null || affixIds.Length == 0 ? Array.Empty<string>() : affixIds;
		VfxId = vfxId ?? string.Empty;
	}

	/// <summary>表内主键（= characters.xlsx/Skills.Id）。</summary>
	public int Id { get; }

	/// <summary>与 <see cref="Id"/> 同值的字符串形式，便于日志 / 查找。</summary>
	public string DefId { get; }

	/// <summary>显示名 key（characters.xlsx/Skills.DisplayKey；空 = 回退 DefId）。</summary>
	public string DisplayKey { get; }

	/// <summary>技能动作（characters.xlsx/Skills.Action；<see cref="SkillAction.None"/> = 无动作）。</summary>
	public SkillAction Action { get; }

	/// <summary>词条定义 id（progression.xlsx/Affixes.AffixId）；空列表 = 不挂词条。</summary>
	public IReadOnlyList<string> AffixIds { get; }

	/// <summary>指向 Effects.Id；空 = 无特效。</summary>
	public string VfxId { get; }

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("Skill(", DefId.Length > 0 ? DefId : Id.ToString(CultureInfo.InvariantCulture), ")");
}
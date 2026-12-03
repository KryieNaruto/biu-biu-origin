using System;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Skills;
using Game.Skill;

namespace Game.Host.Composition;

/// <summary>
/// 把 <see cref="SkillContract"/> 绑到「动作 + 词条 + 视觉」的运行期实现（本工程里唯一的技能装配点）。
/// <para>
/// <b>T221 起技能 = 动作 + 词条 + 视觉</b>：动作由 Skills.Action 一列决定，词条只负责施放时的数值修正。
/// 旧实现的 <c>Kind</c> 字符串分发与 <c>NullSkill</c> 兜底一并删除 —— 配了却没实现的行
/// 必须在装配期炸出来（数据错误），而不是在运行期静默变成一个空操作。
/// </para>
/// <para>
/// <b>为什么在宿主层</b>：数据层禁止 <c>using Game.Skill</c>（分层守卫），它只描述"这个技能挂什么"；
/// "词条动作 → 具体技能"的绑定是组合根的职责 —— 它决定了"这一局里 WeaponAttack 意味着什么"。
/// </para>
/// <para>
/// <b>为什么单独成文件、且不碰 Godot</b>：它必须能被无引擎进程（<c>tests/</c>）编译，
/// 这样"数据行 → 真技能 → 真子弹"这条链才有一份<u>与宿主完全同源</u>的验证。
/// 本文件一旦出现 <c>using Godot</c>，测试工程会直接编译失败（硬守卫）。
/// </para>
/// </summary>
public sealed class ContentSkillFactory : ISkillFactory
{
	/// <summary>
	/// 武器契约来源（**构造期由宿主注入**）。
	/// <para>
	/// 为什么在构造期注入而不是每次 <see cref="Create"/> 传：内容源在整个会话生命周期里是同一个对象，
	/// 而 <see cref="ISkillFactory.Create"/> 的签名要服务所有技能（不是每个技能都需要武器）。
	/// 注入在构造期，缺了就在**构造期抛中文异常** —— 不留"运行期才发现"的口子。
	/// </para>
	/// </summary>
	private readonly IWeaponContractSource _weaponContracts;

	/// <summary>
	/// 内容索引：把技能的 <see cref="SkillContract.AffixIds"/> 解析成运行期词条槽位。
	/// <para>只在技能配置了词条时才必需；没有词条的技能可以在未注入索引的测试里照常构建。</para>
	/// </summary>
	private readonly ContentIndex? _index;

	/// <summary>
	/// 词条动作执行器（延迟取）。<c>Reload</c> 词条需要它把当前武器备弹补满。
	/// <para>延迟是因为会话里的执行器要到管线装配阶段（拿到 <c>ContentSpawner</c>）才建得出来。</para>
	/// </summary>
	private readonly Func<AffixActionExecutor?>? _executor;

	/// <summary>构造。</summary>
	/// <param name="weaponContracts">
	/// 武器契约来源（必需）。射击/切武器技能靠它读武器数值 —— 没有它就只能打 0 伤害的子弹。
	/// </param>
	/// <param name="index">内容索引（技能挂词条时必需；无词条的技能可不传）。</param>
	/// <param name="executor">词条动作执行器工厂（Reload 词条必需；其他动作可不传）。</param>
	public ContentSkillFactory(
		IWeaponContractSource weaponContracts,
		ContentIndex? index = null,
		Func<AffixActionExecutor?>? executor = null)
	{
		_weaponContracts = weaponContracts
			?? throw new ArgumentException(
				"ContentSkillFactory 必须注入 IWeaponContractSource：射击/切武器技能的武器数值来自 combat 内容契约。",
				nameof(weaponContracts));
		// T208：词条表就在 combat/progression 内容索引里，而武器契约源已经握着同一个索引。
		// 调用方不传 index 时直接复用它 —— 少一个必须记得接的可选参数（漏了就会在施放时炸）。
		_index = index ?? weaponContracts.Index;
		_executor = executor;
	}

	/// <inheritdoc />
	public ISkill Create(SkillContract skill, float cooldownSeconds, SkillSlot slot)
	{
		if (skill is null)
		{
			throw new ArgumentNullException(nameof(skill));
		}

		AffixContract[] affixes = ResolveAffixes(skill);
		ISkill? actionSkill = CreateAction(skill, cooldownSeconds, slot);

		return new AffixSkill(
			skill.Id,
			skill.DefId,
			slot,
			cooldownSeconds,
			skill.Action,
			actionSkill,
			affixes,
			skill.VfxId,
			_executor);
	}

	/// <summary>把 <see cref="SkillAction"/> 绑到唯一实现；<see cref="SkillAction.None"/> = 没有动作技能。</summary>
	private ISkill? CreateAction(SkillContract skill, float cooldownSeconds, SkillSlot slot) =>
		skill.Action switch
		{
			SkillAction.None => null,
			SkillAction.WeaponAttack => new FireProjectileSkill(
				skill.Id, cooldownSeconds, SkillSlot.PrimaryAttack, content: _weaponContracts),
			SkillAction.Dash => new DashSkill(skill.Id, cooldownSeconds, slot),
			SkillAction.SwapWeapon => new WeaponSwapSkill(
				skill.Id, cooldownSeconds, slot, _weaponContracts),
			SkillAction.Reload => new ReloadSkill(
				skill.Id, cooldownSeconds, slot, _weaponContracts),
			_ => throw new ContentException(string.Concat(
				"技能 '", skill.DefId, "' 的动作 ", skill.Action.ToString(),
				" 没有实现（SkillAction 新增成员必须同步 ContentSkillFactory.CreateAction）。")),
		};

	/// <summary>把技能行里的词条 id 解析成运行期契约；任何缺失都抛数据错误。</summary>
	private AffixContract[] ResolveAffixes(SkillContract skill)
	{
		if (skill.AffixIds.Count == 0)
		{
			return Array.Empty<AffixContract>();
		}
		if (_index is null)
		{
			throw new ArgumentException(
				string.Concat(
					"技能 '", skill.DefId, "' 配置了词条，但 ContentSkillFactory 没有注入 ContentIndex。",
					"配置了词条就必须注入索引 —— 不允许静默丢弃词条。"),
				nameof(_index));
		}

		var affixes = new AffixContract[skill.AffixIds.Count];
		for (int i = 0; i < skill.AffixIds.Count; i++)
		{
			string affixId = skill.AffixIds[i];
			int affixSlot = _index.AffixSlotOf(affixId);
			if (affixSlot == ContentIndex.NoneSlot)
			{
				throw new ContentException(string.Concat(
					"技能 '", skill.DefId, "' 引用了不存在的词条 '", affixId,
					"'（progression.xlsx/Affixes 里没有这一行）。"));
			}
			AffixContract? affix = _index.GetAffix(affixSlot);
			if (affix is null)
			{
				throw new ContentException(string.Concat(
					"技能 '", skill.DefId, "' 引用的词条 '", affixId,
					"' 槽位 ", affixSlot.ToString(), " 取不到契约。"));
			}
			affixes[i] = affix.Value;
		}
		return affixes;
	}
}
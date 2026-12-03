using Game.Core;
using Game.Core.Content;
using Game.Core.Skills;

namespace Game.Host.Composition;

/// <summary>
/// 技能工厂（组合根接缝）：把数据层的 <see cref="SkillContract"/> 变成可施放的 <see cref="ISkill"/> 实例。
/// <para>
/// <b>为什么要有这层</b>：数据层（<c>scripts/data/</c>）是「被依赖方」，不允许 <c>using Game.Skill</c>
/// （那会让它反向依赖业务层，分层守卫 <c>DataSources_DoNotUseActorCombatSkill</c> 会红）。
/// 于是它只产出「这个技能挂哪些词条、配什么特效」的纯描述行；
/// 「描述行 → 具体类」的最后一步只有组合根能做 —— 组合根天然可以依赖一切。
/// </para>
/// <para>
/// <b>T208 起技能的运行期形态是「词条 + 视觉」</b>：不再有 <c>Kind</c> 字符串分发，
/// 一个技能 = 一个 <see cref="Game.Core.Content.SkillAction"/> + 一组施放词条 + 一个 VfxId。
/// 「这个技能是射击还是冲刺」由词条的动作类型决定，而不是由数据里写一个种类名决定。
/// </para>
/// <para>
/// <b>实现纪律</b>：工厂只做"查表 + new"，<u>不得</u>读取世界、不得写组件、不得施放技能。
/// 施放时机归 <c>SkillCastSystem</c>，工厂在装配期被调用一次。
/// </para>
/// </summary>
public interface ISkillFactory
{
	/// <summary>
	/// 把一个技能契约实例化成技能。实现必须保证：产出的 <see cref="ISkill.Id"/> 与
	/// 契约的 <see cref="SkillContract.Id"/> 一致（HUD 与冷却表按 id 对齐），
	/// 冷却**逐字段照抄数据**，不得改写。
	/// </summary>
	/// <param name="skill">技能契约（characters.xlsx/Skills 的一行）。</param>
	/// <param name="cooldownSeconds">冷却秒数（数据行原值，不许在这里换算）。</param>
	/// <param name="slot">安装到技能包的哪个槽（与数据行槽位一致）。</param>
	/// <returns>技能实例。数据错误（引用不存在的词条等）必须抛异常，不做静默降级。</returns>
	ISkill Create(SkillContract skill, float cooldownSeconds, SkillSlot slot);
}
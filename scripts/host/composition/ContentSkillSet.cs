using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Core.Skills;
using Game.Data;
using Game.Skill;

namespace Game.Host.Composition;

/// <summary>
/// 把内容集里的**技能行**实例化成真正可施放的技能对象，产出「技能包 id → <see cref="SkillLoadout"/>」。
/// <para>
/// <b>T208 起技能的运行期形态是「词条 + 视觉」</b>：这里不再按 <c>Kind</c> 分发，
/// 而是把每一行交给工厂，由工厂解析它挂的词条并构造 <see cref="AffixSkill"/>。
/// </para>
/// <para>
/// <b>失败一律抛</b>：槽位号非法是数据错误（跳过并记录，不阻止整局启动）；
/// 技能 id 在 <c>characters.xlsx/Skills</c> 里不存在、或引用的词条不存在，都是**装配期就该炸**的数据错误 ——
/// 旧实现用 <c>NullSkill</c> 把它们变成"占着槽位的空操作"，症状是"按了没反应、日志还干净"。
/// </para>
/// </summary>
public sealed class ContentSkillSet
{
	private readonly Dictionary<string, SkillLoadout> _loadouts = new Dictionary<string, SkillLoadout>(StringComparer.Ordinal);

	/// <summary>已实例化的技能包数量。</summary>
	public int Count => _loadouts.Count;

	/// <summary>宿主的技能工厂（默认 <see cref="ContentSkillFactory"/>；测试可注入探针）。</summary>
	public ISkillFactory Factory { get; }

	/// <summary>构造。</summary>
	/// <param name="factory">
	/// 技能工厂（**必需**）。缺了在构造期就炸 —— 没有工厂就造不出任何可施放的技能。
	/// </param>
	public ContentSkillSet(ISkillFactory factory)
	{
		Factory = factory ?? throw new ArgumentNullException(nameof(factory));
	}

	/// <summary>
	/// 按「技能包 id + 槽位表」建一个真技能包。
	/// </summary>
	/// <param name="content">角色内容集（用于把技能 id 解析成 <see cref="SkillContract"/>）。</param>
	/// <param name="loadoutId">技能包 id（与 Excel <c>SkillLoads.Loadout</c> 一致）。</param>
	/// <param name="rows">该技能包的槽位行（<see cref="CharacterSkillSpecs.SlotCount"/>）。</param>
	/// <param name="skipped">
	/// 被跳过的技能 id，<b>只含"槽位号非法"这一种原因</b>（技能/词条不存在会直接抛异常，不再降级成跳过）。
	/// </param>
	/// <returns>真技能包；没有任何可用技能时返回 <c>null</c>。</returns>
	public SkillLoadout? Build(
		CharacterContentSet content,
		string loadoutId,
		IReadOnlyList<CharacterSkillSpec> rows,
		out List<int> skipped)
	{
		return BuildWithReport(content, loadoutId, rows, out skipped);
	}

	/// <summary>
	/// 把内容集里的**每一个**技能包都实例化成真技能（宿主启动期的唯一入口）。
	/// <para>
	/// 为什么不能用 `Build` 只建玩家那一个：灰盒/地牢里的怪物用的是别的技能包 id。
	/// 只建玩家包时，怪物技能包会以内容集里的占位参与装配 —— 数据里配了攻击，运行时却什么也不出。
	/// </para>
	/// </summary>
	public void BuildAll(CharacterContentSet content)
	{
		if (content is null)
		{
			throw new ArgumentNullException(nameof(content));
		}

		for (int i = 0; i < content.Loadouts.Count; i++)
		{
			SkillLoadout? placeholder = content.Loadouts.Get(i);
			if (placeholder is null || string.IsNullOrEmpty(placeholder.Id))
			{
				continue;
			}

			var rows = new List<CharacterSkillSpec>(CharacterSkillSpecs.SlotCount);
			for (int slotNumber = CharacterSkillSpecs.MinSlotNumber;
				 slotNumber <= CharacterSkillSpecs.MaxSlotNumber;
				 slotNumber++)
			{
				CharacterSkillSpec? row = content.SkillRowOf(placeholder.Id, slotNumber);
				if (row is not null)
				{
					rows.Add(row.Value);
				}
			}

			if (rows.Count == 0)
			{
				continue;
			}
			Build(content, placeholder.Id, rows, out _);
		}
	}

	/// <summary>
	/// 建技能包。槽位号非法的行跳过并记录；技能 id / 词条 id 不存在则抛数据错误。
	/// </summary>
	/// <param name="content">角色内容集（用于 <see cref="CharacterContentSet.SkillOf"/>）。</param>
	/// <param name="loadoutId">技能包 id。</param>
	/// <param name="rows">槽位行。</param>
	/// <param name="skippedSlots">槽位号非法、真的没能进技能包的技能 id。</param>
	public SkillLoadout? BuildWithReport(
		CharacterContentSet content,
		string loadoutId,
		IReadOnlyList<CharacterSkillSpec> rows,
		out List<int> skippedSlots)
	{
		if (content is null)
		{
			throw new ArgumentNullException(nameof(content));
		}
		if (string.IsNullOrEmpty(loadoutId))
		{
			throw new ArgumentException("技能包 id 不能为空。", nameof(loadoutId));
		}
		if (rows is null)
		{
			throw new ArgumentNullException(nameof(rows));
		}

		skippedSlots = new List<int>();
		var skills = new List<ISkill>(rows.Count);
		for (int i = 0; i < rows.Count; i++)
		{
			CharacterSkillSpec row = rows[i];
			if (!row.TryGetSlot(out SkillSlot slot) || slot == SkillSlot.None)
			{
				// 槽位号非法是数据错误，但**不阻止整局启动**：跳过并记录，由测试/日志兜住。
				skippedSlots.Add(row.SkillId);
				continue;
			}

			SkillContract? contract = content.SkillOf(row.SkillId);
			if (contract is null)
			{
				throw new ContentException(string.Concat(
					"技能包 '", loadoutId, "' 的槽位 ", row.Slot.ToString(),
					" 引用了不存在的技能 id ", row.SkillId.ToString(),
					"（characters.xlsx/Skills 里没有这一行）。"));
			}

			skills.Add(Factory.Create(contract, row.CooldownSeconds, slot));
		}

		if (skills.Count == 0)
		{
			return null;
		}

		SkillLoadout loadout = SkillLoadout.FromSkills(loadoutId, skills);
		_loadouts[loadoutId] = loadout;
		return loadout;
	}

	/// <summary>已实例化的技能包；不存在返回 <c>null</c>。</summary>
	public SkillLoadout? Find(string loadoutId) =>
		!string.IsNullOrEmpty(loadoutId) && _loadouts.TryGetValue(loadoutId, out SkillLoadout? loadout) ? loadout : null;

	/// <summary>把所有技能包登记进运行时仓库（同一 id 已存在时覆盖 —— 宿主以自己实例化的为准）。</summary>
	/// <param name="registry">运行时技能包仓库（通常是 <c>CharacterContentSet.Loadouts</c>）。</param>
	public void PublishTo(SkillLoadoutRegistry registry)
	{
		if (registry is null)
		{
			throw new ArgumentNullException(nameof(registry));
		}
		// 仓库对重复 id 是抛异常的。这里先按 id 查一次再决定：已存在说明内容集与宿主实例化的是
		// 同一个技能包，以宿主版本为准（它才带真技能实现）。Replace 缺省时退回"跳过并记录"。
		foreach (KeyValuePair<string, SkillLoadout> pair in _loadouts)
		{
			if (registry.SlotOf(pair.Key) == SkillLoadoutRegistry.NoneSlot)
			{
				registry.Register(pair.Value);
			}
			else
			{
				registry.Replace(pair.Key, pair.Value);
			}
		}
	}
}
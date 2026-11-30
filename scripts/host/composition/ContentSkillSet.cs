using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using Game.Skill;

namespace Game.Host.Composition;

/// <summary>
/// 把内容集里的**技能行**实例化成真正可施放的技能对象，产出「技能包 id → <see cref="SkillLoadout"/>」。
/// <para>
/// <b>为什么需要这一步（这是"左键开不了枪"的根因）</b>：
/// 数据层在装配技能包时只能放一个 <c>DataSkill</c> 占位（它不允许 <c>using Game.Skill</c>，
/// 见分层守卫）。占位技能被施放时什么也不做 —— 于是左键按下、冷却照走、法力照扣，
/// 世界里却一颗子弹都没有。测试 <c>EndToEnd_PressingPrimarySpawnsRealProjectile</c>
/// 从第一天起就是红的，等的就是这里：**把数据行翻译成真技能**。
/// </para>
/// <para>
/// <b>为什么不改数据层</b>：那会让 <c>Game.Data</c> 反向依赖 <c>Game.Skill</c>（layers 由 tests 钉住），
/// 而且"技能种类 → 实现类"的绑定天然属于组合根：它决定了这一局游戏里 `fire_projectile` 意味着什么。
/// </para>
/// <para>
/// <b>扩展方式（规则7）</b>：新增一种技能种类 = 在 <see cref="ContentSkillFactory.Create"/> 加一个 case。
/// 新增一个技能包 / 一个变体 = 纯数据行，本类 0 行改动。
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
    /// 技能工厂（**必需**）。搬迁前这里是 <c>null ⇒ new ContentSkillFactory()</c> 的兜底，
    /// 但新工厂需要 <see cref="IWeaponContractSource"/>（武器数值的唯一真源），
    /// 而"没注入就自己 new 一个"等于让调用方以为"没配也能跑" —— 运行期只会打出 0 伤害的子弹。
    /// 所以这里改成必需依赖：缺了在构造期就炸（captain 裁定 b）。
    /// </param>
    public ContentSkillSet(ISkillFactory factory)
    {
        Factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    /// <summary>
    /// 按「技能包 id + 槽位表」建一个真技能包。
    /// </summary>
    /// <param name="loadoutId">技能包 id（与 Excel <c>SkillLoads.Loadout</c> 一致）。</param>
    /// <param name="rows">该技能包的 4 格槽位行（<see cref="CharacterSkillSpecs.SlotCount"/>）。</param>
    /// <param name="skipped">
    /// 被跳过的技能 id，<b>只含"槽位号非法"这一种原因</b>（种类未实现的行不算跳过 —— 它们照样占住槽位，
    /// 由调用方用 <see cref="IsPlaceholder"/> 单独报，见 <see cref="BuildWithReport"/>）。
    /// </param>
    /// <returns>真技能包；没有任何可用技能时返回 <c>null</c>。</returns>
    public SkillLoadout? Build(string loadoutId, IReadOnlyList<CharacterSkillSpec> rows, out List<int> skipped)
    {
        return BuildWithReport(loadoutId, rows, out skipped, out _);
    }

    /// <summary>
    /// 把内容集里的**每一个**技能包都实例化成真技能（宿主启动期的唯一入口）。
    /// <para>
    /// 为什么不能用 `Build` 只建玩家那一个：灰盒/地牢里的怪物用的是别的技能包 id。
    /// 只建玩家包时，怪物技能包会以内容集里的 <c>DataSkill</c> 占位参与装配 ——
    /// 数据里配了 <c>fire_projectile</c>，运行时却一颗子弹都不出，且日志干净（静默失效）。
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
            Build(placeholder.Id, rows, out _);
        }
    }

    /// <summary>
    /// 建技能包，并把<b>两种不同的"跳过"分开报</b>。
    /// <para>
    /// 历史上这两件事共用一个 <c>skipped</c> 列表，于是日志写的是「跳过了 3 行（槽位非法）：1201,1304,1401」——
    /// 而实际上那三行槽位完全合法，只是 <c>kind</c> 还没实现。<b>日志说谎比没有日志更糟</b>：
    /// 它会把"要不要去实现 WeaponSwap/Signature/Interact 技能"误导成"去查表里的槽位号写错了"。
    /// </para>
    /// </summary>
    /// <param name="skippedSlots">槽位号非法、真的没能进技能包的技能 id。</param>
    /// <param name="placeholderSlots">进了技能包、但实例是 <see cref="NullSkill"/> 的槽位号（升序）。</param>
    public SkillLoadout? BuildWithReport(
        string loadoutId,
        IReadOnlyList<CharacterSkillSpec> rows,
        out List<int> skippedSlots,
        out List<int> placeholderSlots)
    {
        if (string.IsNullOrEmpty(loadoutId))
        {
            throw new ArgumentException("技能包 id 不能为空。", nameof(loadoutId));
        }
        if (rows is null)
        {
            throw new ArgumentNullException(nameof(rows));
        }

        skippedSlots = new List<int>();
        placeholderSlots = new List<int>();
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

            ISkill skill = Factory.Create(
                row.SkillId,
                row.Kind,
                row.ProjectileId,
                row.CooldownSeconds,
                row.ManaCost,
                slot,
                // ★ 2026-11-11（captain 裁定 b）：把"哪把枪"一并交给工厂。
                //   ProjectileId 是**子弹外观 id**，不是武器行 id —— 两者都是 string，
                //   传反了编译期毫无报错（本仓历史上真正出过这个手误）。
                row.WeaponId);
            if (IsPlaceholder(skill))
            {
                // 未知种类：照样占住槽位（冷却/法力语义完整），但要被看见 —— 记的是**槽位号**，
                // 因为内容作者要去改的正是"这个槽的技能还没实现"。
                placeholderSlots.Add(row.Slot);
            }
            skills.Add(skill);
        }

        placeholderSlots.Sort();

        if (skills.Count == 0)
        {
            return null;
        }

        SkillLoadout loadout = SkillLoadout.FromSkills(loadoutId, skills);
        _loadouts[loadoutId] = loadout;
        return loadout;
    }

    /// <summary>这个技能实例是不是"占住槽位但不干活"的空技能（种类未实现）。</summary>
    public static bool IsPlaceholder(ISkill skill) => skill is NullSkill;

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

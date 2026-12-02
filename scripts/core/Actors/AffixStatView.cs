using System;

namespace Game.Core.Actors;

/// <summary>
/// 一条已解析的词条：<see cref="Stat"/> 的增量 <see cref="Delta"/>。
/// <para>
/// 与数据层的 <c>AffixContent</c> 分开：这里只带 <see cref="StatId"/> + float，
/// 不持字符串 id、不依赖数据层，因此可以放进 <c>Game.Core</c> 在无引擎进程里裸测。
/// </para>
/// </summary>
public readonly struct AffixEntry
{
	/// <summary>被修改的属性。</summary>
	public readonly StatId Stat;

	/// <summary>增量（倍率型按比例，其余按绝对值）。</summary>
	public readonly float Delta;

	/// <summary>
	/// 是否属于「增伤类」词条：由数据侧 <c>progression.xlsx/Affixes.Tags</c> 是否含
	/// <c>tag.affix_damage</c> 决定（见 <c>AffixContent.AmplifiesDamage</c>）。
	/// <para>这是**唯一的增伤分类入口**——不再按 StatId 猜「哪些属性算增伤」。</para>
	/// </summary>
	public readonly bool AmplifiesDamage;

	/// <summary>构造一条词条。</summary>
	public AffixEntry(StatId stat, float delta, bool amplifiesDamage = false)
	{
		Stat = stat;
		Delta = delta;
		AmplifiesDamage = amplifiesDamage;
	}
}

/// <summary>
/// 在既有只读数值视图上叠加一组词条的视图（CONTENT_LAYERS.md §4：<c>Final = Base + Σ词条增量</c>）。
/// <para>
/// <b>为什么是包装而不是改 <c>StatPackageRepository</c></b>：词条是运行期状态（局内升级/遗物/装备随时增减），
/// 而 <c>PackageView</c> 是装配期一次性折叠的只读快照。包装层让「同一个 Base 数值包 + 不同词条叠加」
/// 成为不同的视图对象，重算只发生一次（授予词条时），每帧读取仍是纯线性扫描。
/// </para>
/// <para>
/// <b>零分配读取</b>：构造时把 span 复制成数组；<see cref="Get"/> 对个位数词条做线性扫描，
/// 不建字典、不产生临时对象。词条变多（数量级上升）时再换小字典，见 <see cref="AffixFold"/> 的说明。
/// </para>
/// </summary>
public sealed class AffixStatView : IReadOnlyStatView
{
	private readonly IReadOnlyStatView _inner;
	private readonly AffixEntry[] _affixes;

	/// <summary>构造：复制 <paramref name="affixes"/>（不持有 span），之后与调用方数组无共享可变状态。</summary>
	public AffixStatView(IReadOnlyStatView inner, ReadOnlySpan<AffixEntry> affixes)
	{
		_inner = inner ?? throw new ArgumentNullException(nameof(inner));
		_affixes = affixes.ToArray();
	}

	/// <summary>词条条数（诊断用）。</summary>
	public int Count => _affixes.Length;

	/// <summary>版本 = 内层版本 + 1：叠加词条就是一次可观测的数值变更（UI/Buff 面板据此刷新）。</summary>
	public int Version => _inner.Version + 1;

	/// <inheritdoc />
	public float Get(StatId id)
	{
		float value = _inner.Get(id);
		float bonus = 0f;
		float amplifiable = 0f;
		for (int i = 0; i < _affixes.Length; i++)
		{
			if (_affixes[i].Stat != id)
			{
				continue;
			}
			bonus += _affixes[i].Delta;
			if (_affixes[i].AmplifiesDamage)
			{
				amplifiable += _affixes[i].Delta;
			}
		}
		// 「增伤放大」只作用于打了增伤标签的词条增量：
		//   最终增量 = 未打标增量 + 打标增量 × 放大倍率。
		// 放大器自身（StatId.DamageBonusMul）不放大自己——它通常也带增伤标签，
		// 若参与放大，1.0 + 0.3 会变成 1.39，这是必须显式挡掉的结构性例外。
		if (id != StatId.DamageBonusMul && amplifiable != 0f)
		{
			bonus += amplifiable * (DamageBonusAmplifier() - 1f);
		}
		return value + bonus;
	}

	/// <summary>
	/// 「增伤放大」倍率：本视图里 <see cref="StatId.DamageBonusMul"/> 词条的折叠值。
	/// <para>本视图内所有带 <c>tag.affix_damage</c> 的条目增量由它放大（<see cref="AffixEntry.AmplifiesDamage"/>）；
	/// 未打标的增量保持纯加法。</para>
	/// <para>没有这条词条时返回 1（不读 inner）：保证「没授予放大词条 ⇒ 行为与以前完全相同」。</para>
	/// <para>基底从 inner 读（固定面保证 Base=1.0）；手搓的测试视图可能没有这一项，
	/// <c>Get</c> 会返回 0 —— 这里按 1.0 兜底，否则会把所有增伤乘成 0。</para>
	/// <para>要求所有词条一次性传入本视图（生产侧 StatSnapshotTable 就是这么做的）；
	/// 把两个 AffixStatView 嵌套时，只有同一层里的增量会被同一层的放大器放大。</para>
	/// </summary>
	private float DamageBonusAmplifier()
	{
		float delta = 0f;
		bool found = false;
		for (int i = 0; i < _affixes.Length; i++)
		{
			if (_affixes[i].Stat == StatId.DamageBonusMul)
			{
				delta += _affixes[i].Delta;
				found = true;
			}
		}
		if (!found)
		{
			return 1f;
		}
		float baseValue = _inner.Get(StatId.DamageBonusMul);
		return (baseValue > 0f ? baseValue : 1f) + delta;
	}

	/// <inheritdoc />
	public bool Has(StatId id)
	{
		if (_inner.Has(id))
		{
			return true;
		}
		for (int i = 0; i < _affixes.Length; i++)
		{
			if (_affixes[i].Stat == id)
			{
				return true;
			}
		}
		return false;
	}

	/// <inheritdoc />
	public float GetLayerValue(StatLayer layer, StatId id) => _inner.GetLayerValue(layer, id);
}

/// <summary>
/// 词条折叠的唯一入口：把一组词条叠到一个只读视图上。
/// <para>
/// 空输入直接返回 <paramref name="inner"/> 本身（不包一层）—— 没有词条时数值视图与原来**是同一个对象**，
/// 既省一次分配，也让「没词条 ⇒ 行为完全不变」成为可以用引用相等断言的事实。
/// </para>
/// </summary>
public static class AffixFold
{
	/// <summary>叠加词条；空输入返回 <paramref name="inner"/> 本身。</summary>
	public static IReadOnlyStatView Apply(IReadOnlyStatView inner, ReadOnlySpan<AffixEntry> affixes)
	{
		if (inner is null)
		{
			throw new ArgumentNullException(nameof(inner));
		}
		return affixes.IsEmpty ? inner : new AffixStatView(inner, affixes);
	}
}
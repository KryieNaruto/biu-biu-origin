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

	/// <summary>构造一条词条。</summary>
	public AffixEntry(StatId stat, float delta)
	{
		Stat = stat;
		Delta = delta;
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
		for (int i = 0; i < _affixes.Length; i++)
		{
			if (_affixes[i].Stat == id)
			{
				value += _affixes[i].Delta;
			}
		}
		return value;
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
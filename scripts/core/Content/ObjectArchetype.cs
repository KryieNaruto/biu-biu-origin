using System;

namespace Game.Core.Content;

// T197：Objects 表与 ObjectArchetype / ObjectCapability 已删除（能力位推导链路整体移除）。
// 本文件仅保留内容引用与稳定哈希两个基础值类型。

/// <summary>
/// 内容**引用槽位**：一个 Def 指向另一个 Def 时用的值类型。
/// <para>
/// 引用必须是可存档、可比较、可进 ECS 组件的（J2：组件只能放 int），所以用 <see cref="DefId"/>；
/// <see cref="Weight"/> 让「按权重挑一个子弹」变成<b>数据</b>。
/// </para>
/// <para>
/// <see cref="DefId"/> 的值是目标 id 的稳定 FNV-1a 哈希（<see cref="ContentHash.Fnv1a32"/>），
/// 于是查表不需要字符串哈希：热路径用 int、调试时再用 <see cref="Id"/> 找回字符串。
/// </para>
/// </summary>
public readonly struct ContentRef : IEquatable<ContentRef>
{
	/// <summary>
	/// 空引用的字典哨兵值。**注意：不靠这个值判断空引用** —— 稳定哈希是 32 位有符号数，
	/// 真实 id 完全可能哈希成负数（例如 <c>bullet_pistol</c> 就是负数），所以「负数 = 空」是错的。
	/// 空引用的唯一判据是 <see cref="HasTarget"/>（由构造函数置位）。
	/// </summary>
	public const int None = -1;

	/// <summary>目标 Def 的稳定哈希（= <see cref="ContentHash.Fnv1a32"/>）。</summary>
	public readonly int DefId;

	/// <summary>随机选择权重（按权重选择时用；≤0 表示「不参与随机，只能被显式指定」）。</summary>
	public readonly float Weight;

	/// <summary>目标 Def 的字符串主键（仅调试与表校验用；解析走 <see cref="DefId"/>）。</summary>
	public readonly string Id;

	/// <summary>是否真的指向某个 Def（唯一判据；<c>default(ContentRef)</c> 为 false）。</summary>
	public readonly bool HasTarget;

	/// <summary>构造一个引用（<paramref name="hasTarget"/> = false 时表示空引用）。</summary>
	public ContentRef(int defId, float weight, string id = "", bool hasTarget = true)
	{
		DefId = defId;
		Weight = weight;
		Id = id ?? string.Empty;
		HasTarget = hasTarget;
	}

	/// <summary>空引用（没有目标）。</summary>
	public static ContentRef Empty => default;

	/// <summary>是否为空引用（没有目标）。</summary>
	public bool IsEmpty => !HasTarget;

	/// <summary>由字符串主键构造（构建期用：加载器 / 测试里手写内容时）。</summary>
	public static ContentRef To(string id, float weight = 1f) =>
		string.IsNullOrEmpty(id)
			? Empty
			: new ContentRef(ContentHash.Fnv1a32(id), weight, id);

	/// <inheritdoc />
	public bool Equals(ContentRef other) =>
		HasTarget == other.HasTarget && DefId == other.DefId && Weight.Equals(other.Weight) && Id == other.Id;

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is ContentRef other && Equals(other);

	/// <inheritdoc />
	public override int GetHashCode() => HashCode.Combine(DefId, Weight, Id, HasTarget);

	/// <summary>值相等。</summary>
	public static bool operator ==(ContentRef a, ContentRef b) => a.Equals(b);

	/// <summary>值不等。</summary>
	public static bool operator !=(ContentRef a, ContentRef b) => !a.Equals(b);

	/// <inheritdoc />
	public override string ToString() => IsEmpty ? "Ref(empty)" : string.Concat("Ref(", Id.Length > 0 ? Id : DefId.ToString(), " w=", Weight.ToString("0.##"), ")");
}

/// <summary>
/// 内容主键的**稳定哈希**（FNV-1a 32 位）。
/// <para>
/// <b>为什么 Def 既存字符串又存哈希</b>：字符串给人看（表 / 日志 / 报错），
/// 哈希给热路径用（每帧比较、字典键、进 ECS 组件）；FNV-1a 实现简单、无分配、跨平台一致，
/// 所以生成物与运行时算出来的值永远相同（换运行时 / 换进程不影响内容 id）。
/// </para>
/// <para>碰撞概率对「几千条内容」量级可以忽略；真撞了会在加载期由表校验按字符串报出来。</para>
/// </summary>
public static class ContentHash
{
	/// <summary>FNV-1a 32 位偏移基准（算法常量，不是游戏数值）。</summary>
	private const int OffsetBasis = unchecked((int)2166136261u);

	/// <summary>FNV-1a 32 位质数（算法常量，不是游戏数值）。</summary>
	private const uint Prime = 16777619u;

	/// <summary>计算字符串的稳定哈希；<c>null</c> 当作空串。</summary>
	public static int Fnv1a32(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return OffsetBasis;
		}
		unchecked
		{
			uint hash = (uint)OffsetBasis;
			for (int i = 0; i < text.Length; i++)
			{
				// 按字符的低字节混入（同 .NET 内置 <c>System.HashCode</c> 的 char 混法，也与常见 FNV-1a 在 ASCII 上一致）：
				// 实现简单、无分配、跨平台稳定，生成物（数据管线）与运行时算出来的数永远相同。
				hash = (hash ^ (byte)(text[i] & 0xFF)) * Prime;
			}
			return (int)hash;
		}
	}
}
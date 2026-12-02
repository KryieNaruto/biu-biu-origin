using System;

namespace Game.Core.Content;

/// <summary>
/// 「物件 × 标签」的**位网格**：策划在表里勾出来的网格，代码只认 tag 下标、不认 tag 名字。
/// <para>
/// <b>为什么需要它</b>：「这发子弹能不能点燃」「这个物体是不是可被磁铁吸」这类联动，
/// 如果写成 <c>if (projectile.Kind == Fire)</c>，每加一种组合就要改一次代码；
/// 位网格把这些结论变成<b>数据</b>：标签是表头列（<see cref="ContentRules"/>），行是物件，
/// 格子 = 勾选与否。求值端只需一句 <c>(row word &amp; mask) != 0</c>。
/// </para>
/// <para>
/// <b>布局</b>（小端位序）：tag <c>t</c> 落在第 <c>t &gt;&gt; 5</c> 个 int 的第 <c>t &amp; 31</c> 位。
/// 返回「整个 word」而不是单 bit 掩码，是因为求值端做的是掩码求交。
/// </para>
/// <para>
/// <b>不可变</b>：构造后只读（<see cref="Set"/> 只在构建期可用，运行期改网格 = 改内容，违反「Excel 唯一真源」）。
/// 多线程只读安全。
/// </para>
/// </summary>
public sealed class ObjectTagGrid
{
	/// <summary>一个 int 承载的 tag 数（32 位）。是布局常量，不是游戏数值。</summary>
	public const int BitsPerWord = 32;

	private readonly int[] _bits;
	private readonly bool _sealed;

	/// <summary>行数（一件物件一行）。</summary>
	public int RowCount { get; }

	/// <summary>tag 总数（= <see cref="ContentRules.TagCount"/>；两者不一致就是表与代码漂移）。</summary>
	public int TagCount { get; }

	/// <summary>每行占用的 int 数 = <c>ceil(TagCount / 32)</c>。</summary>
	public int WordCount { get; }

	/// <summary>
	/// 由打包好的位构造。形状必须是 <c>rowCount × WordCount(TagCount)</c> 个 int，
	/// 否则说明表与列头不一致，当场炸掉而不是读出别的行的位。
	/// </summary>
	public ObjectTagGrid(int rowCount, int tagCount, int[] packedBits)
	{
		if (rowCount < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(rowCount), rowCount, "行数不能为负。");
		}
		if (tagCount < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(tagCount), tagCount, "tag 数不能为负。");
		}

		int wordCount = (tagCount + BitsPerWord - 1) / BitsPerWord;
		if (packedBits is null)
		{
			throw new ArgumentNullException(nameof(packedBits));
		}
		if (packedBits.Length != rowCount * wordCount)
		{
			throw new ArgumentException(
				string.Concat("位网格形状不匹配：需要 ", (rowCount * wordCount).ToString(), " 个 int（", rowCount.ToString(),
					" 行 × ", wordCount.ToString(), " word），实际 ", packedBits.Length.ToString(),
					" 个。多半是 Excel 的 tag 列数与生成物不一致。"),
				nameof(packedBits));
		}

		RowCount = rowCount;
		TagCount = tagCount;
		WordCount = wordCount;
		_bits = packedBits;
		_sealed = true;
	}

	/// <summary>构建期的空网格（全部未勾选）。用 <see cref="Set"/> 逐格填好后调用 <see cref="Build"/> 冻结。</summary>
	public ObjectTagGrid(int rowCount, int tagCount)
	{
		if (rowCount < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(rowCount), rowCount, "行数不能为负。");
		}
		if (tagCount < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(tagCount), tagCount, "tag 数不能为负。");
		}

		RowCount = rowCount;
		TagCount = tagCount;
		WordCount = (tagCount + BitsPerWord - 1) / BitsPerWord;
		_bits = WordCount * rowCount == 0 ? Array.Empty<int>() : new int[WordCount * rowCount];
		_sealed = false;
	}

	/// <summary>
	/// 取「该 tag 所在 word」的整段掩码。越界（行或 tag 不在范围内）返回 0 —— 越界的语义是
	/// 「这条规则对本物件不成立」，不该让整局因为一个 tag 越界而崩掉。
	/// </summary>
	public int Mask(int row, int tag)
	{
		if ((uint)row >= (uint)RowCount || (uint)tag >= (uint)TagCount)
		{
			return 0;
		}
		return _bits[row * WordCount + (tag / BitsPerWord)];
	}

	/// <summary>该行该 tag 是否勾选。</summary>
	public bool Has(int row, int tag)
	{
		if ((uint)row >= (uint)RowCount || (uint)tag >= (uint)TagCount)
		{
			return false;
		}
		return (_bits[row * WordCount + (tag / BitsPerWord)] & (1 << (tag & (BitsPerWord - 1)))) != 0;
	}

	/// <summary>构建期勾选一位。<paramref name="value"/> 为 false 时清除。冻结后调用抛异常。</summary>
	public void Set(int row, int tag, bool value = true)
	{
		if (_sealed)
		{
			throw new InvalidOperationException(
				"位网格已冻结：运行期不得修改。要改组合请改 Excel 并重新生成（规则4：表是唯一真源）。");
		}
		if ((uint)row >= (uint)RowCount)
		{
			throw new ArgumentOutOfRangeException(nameof(row), row, string.Concat("行越界（共 ", RowCount.ToString(), " 行）。"));
		}
		if ((uint)tag >= (uint)TagCount)
		{
			throw new ArgumentOutOfRangeException(nameof(tag), tag, string.Concat("tag 越界（共 ", TagCount.ToString(), " 个 tag）。"));
		}

		int idx = row * WordCount + (tag / BitsPerWord);
		int bit = 1 << (tag & (BitsPerWord - 1));
		if (value)
		{
			_bits[idx] |= bit;
		}
		else
		{
			_bits[idx] &= ~bit;
		}
	}

	/// <summary>冻结构建期网格：之后 <see cref="Set"/> 会抛异常。返回 <c>this</c> 以便链式调用。</summary>
	public ObjectTagGrid Build()
	{
		var frozen = new ObjectTagGrid(RowCount, TagCount, (int[])_bits.Clone());
		return frozen;
	}

	/// <summary>把整行位复制到目标 span（批量求值时用，避免逐格调用）。</summary>
	public void CopyRowTo(int row, Span<int> destination)
	{
		if ((uint)row >= (uint)RowCount)
		{
			return;
		}
		if (destination.Length < WordCount)
		{
			throw new ArgumentException(
				string.Concat("目标 span 太短：需要 ", WordCount.ToString(), " 个 int。"), nameof(destination));
		}
		_bits.AsSpan(row * WordCount, WordCount).CopyTo(destination);
	}

	/// <summary>该行勾选了多少个 tag（数据校验 / 调试面板用；热路径不要调）。</summary>
	public int PopCount(int row)
	{
		if ((uint)row >= (uint)RowCount)
		{
			return 0;
		}
		int total = 0;
		for (int w = 0; w < WordCount; w++)
		{
			total += System.Numerics.BitOperations.PopCount((uint)_bits[row * WordCount + w]);
		}
		return total;
	}

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("TagGrid(", RowCount.ToString(), "×", TagCount.ToString(), ", wordsPerRow=", WordCount.ToString(), ")");
}
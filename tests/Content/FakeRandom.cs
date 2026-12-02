using Game.Core;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// 测试用的**固定随机源**：<see cref="NextFloat"/> 恒返回构造时给的值。
	/// <para>为什么不用 <c>DeterministicRandom</c>：用例要断言的是「随机规则怎么用这个数」，
	/// 而不是「随机序列对不对」（那有自己的用例组）。恒值让随机规则的期望值可以用手算出来。</para>
	/// </summary>
	internal sealed class FakeRandom : IRandomProvider
	{
		private readonly float _value;

		/// <summary>构造一个恒定随机源。</summary>
		public FakeRandom(float value) => _value = value;

		/// <inheritdoc />
		public int NextInt(int minInc, int maxExc) => minInc;

		/// <inheritdoc />
		public float NextFloat() => _value;

		/// <inheritdoc />
		public IRandomProvider Fork(int salt) => this;
	}
}
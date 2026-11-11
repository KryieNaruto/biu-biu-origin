using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// 测试侧的**最小装配工具**：只建"够跑一条管线"的东西（空内容表 + 工厂 + 系统）。
/// <para>
/// <b>为什么不直接 <c>new ProjectileMotionSystem(...)</c> 了事</b>：它需要一个 <c>EcsObjectFactory</c>
/// 来处理"到期派生产物"，而工厂又需要内容索引、寄存器、随机源四个东西。
/// 把它收在这里，是为了让每个用例只关心自己的断言，不关心这几行样板
/// （也不让样板在几个文件里各写一遍然后漂移）。
/// </para>
/// </summary>
internal static class CapabilityTestKit
{
    /// <summary>恒定随机源（不希望随机影响断言的用例用它）。</summary>
    internal sealed class FixedRandom : IRandomProvider
    {
        /// <summary>共享实例。</summary>
        public static readonly FixedRandom Instance = new FixedRandom();

        /// <inheritdoc />
        public int NextInt(int minInc, int maxExc) => minInc;

        /// <inheritdoc />
        public float NextFloat() => 0.5f;

        /// <inheritdoc />
        public IRandomProvider Fork(int salt) => this;
    }

    /// <summary>建一个只用于推进的空内容索引（没有物件/武器/子弹契约）。</summary>
    internal static ContentIndex EmptyIndex(string name = "test") => new ContentIndex { Name = name };

    /// <summary>
    /// 建一个"够用就行"的 <see cref="ProjectileMotionSystem"/>：一条子弹契约都没有时，
    /// 到期派生路径不会被走到，所以空索引足够。
    /// </summary>
    internal static ProjectileMotionSystem NewMotionSystem(World world)
    {
        ContentIndex index = EmptyIndex("motion-test");
        var registry = new ContentRegistry(index);
        var spawner = new ContentSpawner(world, index, FixedRandom.Instance);
        var factory = new EcsObjectFactory(spawner, index, registry, FixedRandom.Instance);
        return new ProjectileMotionSystem(index, factory);
    }
}

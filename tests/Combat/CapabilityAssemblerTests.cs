using System;
using System.Collections.Generic;
using System.Linq;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>能力装配器的结构性验收</b>（ARCH §26.11 第 7 步 + captain 裁定 4）。
/// <para>
/// 这组用例断言的是「能组合出什么样的实体」，不是「某次调用返回了 true」：
/// 组件集合逐项相等、原型迁移增量为 0、预留实体在提交前不可寻址、组件数不超内核上限。
/// 它们都**不需要** combat 契约表，因此与"武器表合并"那条阻塞无关。
/// </para>
/// </summary>
[TestClass]
public sealed class CapabilityAssemblerTests
{
    /// <summary>建一个"够用"的世界 + 装配器。</summary>
    private static (World World, CapabilityAssembler Assembler) NewRig()
    {
        var world = new World(chunkCapacity: 64);
        return (world, new CapabilityAssembler(world));
    }

    /// <summary>把一堆组件类型名收成有序集合（断言用；只做一次，不在热路径里）。</summary>
    private static HashSet<string> NamesOf(ReadOnlySpan<ComponentType> types)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < types.Length; i++)
        {
            names.Add(types[i].Name);
        }
        return names;
    }

    // ─────────────────────────────────────────────────────────────
    // ① 能力 = 组件集合：四种产物都必须**恰好**是声明表里那一套
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 「角色」的组件集合必须**恰好等于** <c>CapabilitySets</c> 里 Actor 那几行的并集 ——
    /// 多一个少一个都要红（规则5 §3.4-B「同类产物必带同一套组件」）。
    /// </summary>
    [TestMethod]
    public void Actor_Capability_ProducesExactlyTheDeclaredComponentSet()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            HashSet<string> expected = ExpectedUnion(Capability.Actor);
            HashSet<string> actual = NamesOf(assembler.ComponentTypesOf(Capability.Actor));
            AssertSetEquals(expected, actual, "角色（Capability.Actor）");
        }
    }

    /// <summary>子弹：会飞、产伤害、会老化，但**不能**挨打（没有 IncomingDamage / Health）。</summary>
    [TestMethod]
    public void Bullet_Capability_ProducesExactlyTheDeclaredComponentSet()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            HashSet<string> actual = NamesOf(assembler.ComponentTypesOf(Capability.Bullet));

            AssertSetEquals(ExpectedUnion(Capability.Bullet), actual, "子弹（Capability.Bullet）");
            // 这几条是"子弹不该能被打"的正面表述（比整体集合相等更容易读懂失败原因）。
            Assert.IsFalse(actual.Contains(nameof(IncomingDamage)), "子弹不该带 IncomingDamage（否则会被命中检测当目标）");
            Assert.IsFalse(actual.Contains(nameof(Health)), "子弹不该有血量");
            Assert.IsFalse(actual.Contains(nameof(DeathState)), "子弹不该有生死状态（它只有寿命）");
        }
    }

    /// <summary>持枪的角色 = 角色 ∪ 开火 ∪ 枪口（并集，不是第三套列表）。</summary>
    [TestMethod]
    public void ArmedActor_IsTheUnionOfActorFirersAndMuzzle()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            Capability armed = Capability.Actor | Capability.Firers | Capability.MuzzleLaunch;
            HashSet<string> actual = NamesOf(assembler.ComponentTypesOf(armed));

            // 并集性质：Actor 那一套一个不少，且额外带来开火与枪口两件 —— 而不是第三套列表。
            HashSet<string> actorOnly = ExpectedUnion(Capability.Actor);
            var missing = actorOnly.Except(actual).ToList();
            Assert.AreEqual(0, missing.Count, "持枪角色不该丢掉角色的任何组件：" + string.Join(", ", missing));
            Assert.IsTrue(actual.Contains(nameof(WeaponState)), "持枪角色必须有 WeaponState");
            Assert.IsTrue(actual.Contains(nameof(MuzzleLaunch)), "持枪角色必须有 MuzzleLaunch");

            // 而且要**恰好**多这两件（多做一点就是"组合是并集"这条契约被破坏了）。
            var extra = actual.Except(actorOnly).ToList();
            extra.Sort(StringComparer.Ordinal);
            CollectionAssert.AreEqual(
                new List<string> { nameof(MuzzleLaunch), nameof(WeaponState) },
                extra,
                "持枪角色相对角色**只**应多出 WeaponState 与 MuzzleLaunch");
        }
    }

    /// <summary>纯表现产物：只活一段时间的可见物，无判定、无伤害。</summary>
    [TestMethod]
    public void Effect_Capability_HasNoCombatSurface()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            HashSet<string> actual = NamesOf(assembler.ComponentTypesOf(Capability.EffectBurst));
            Assert.IsTrue(actual.Contains(nameof(Lifespan)), "特效必须有寿命（否则永不消失）");
            Assert.IsFalse(actual.Contains(nameof(Hurtbox)), "特效不该有判定体积");
            Assert.IsFalse(actual.Contains(nameof(DamageProfile)), "特效不该产出伤害");
            Assert.IsFalse(actual.Contains(nameof(IncomingDamage)), "特效不该能被打");
        }
    }

    /// <summary>把「某个能力的声明行」按并集规则摊平（与装配器的组合规则一致）。</summary>
    private static HashSet<string> ExpectedUnion(Capability capability)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var bits = new List<Capability>();
        capability.AppendAtomic(bits);
        for (int i = 0; i < bits.Count; i++)
        {
            if (CapabilitySets.Sets.TryGetValue(bits[i], out Type[]? declared))
            {
                for (int t = 0; t < declared.Length; t++)
                {
                    names.Add(declared[t].Name);
                }
            }
        }
        // 纯表现产物的兜底形状：有能力位、但没有 Actor/Projectile/Weapon 时补那 5 件。
        if (names.Count == 0)
        {
            foreach (Type type in CapabilitySets.Sets[Capability.Effect])
            {
                names.Add(type.Name);
            }
            names.Add(nameof(Lifespan));
        }
        return names;
    }

    private static void AssertSetEquals(HashSet<string> expected, HashSet<string> actual, string what)
    {
        var missing = expected.Except(actual).ToList();
        var extra = actual.Except(expected).ToList();
        Assert.AreEqual(0, missing.Count, what + " 少了这些组件：" + string.Join(", ", missing));
        Assert.AreEqual(0, extra.Count, what + " 多了这些组件：" + string.Join(", ", extra));
    }

    // ─────────────────────────────────────────────────────────────
    // ② 组件数不超内核上限（历史踩过红线：曾因超 16 崩过）
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void Assembler_AllCapabilities_UnderComponentLimit()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            // 逐条检查**每一个已声明的原子位**及其在装配器里编译出的组合：
            // 任何一个超过内核上限都会在运行期崩溃（历史上 TypeSet 上限 16 时崩过一次）。
            int checkedCount = 0;
            int maxSeen = 0;
            string maxName = string.Empty;

            foreach (Capability bit in CapabilitySets.DeclaredAtomicBits())
            {
                if (!CapabilitySets.Sets.ContainsKey(bit))
                {
                    continue;
                }
                int count = CapabilitySets.Sets[bit].Length;
                Assert.IsLessThanOrEqualTo(TypeSet.MaxComponentCount, count,
                    bit.ToString() + " 的组件数（" + count + "）超过内核上限 " + TypeSet.MaxComponentCount);
                if (count > maxSeen)
                {
                    maxSeen = count;
                    maxName = bit.ToString();
                }
                checkedCount++;
            }

            Assert.IsGreaterThan(0, checkedCount, "至少要声明一个能力位（装配器审计也要求这条）");
            Assert.IsTrue(assembler.Audit.IsHealthy,
                "CapabilitySets 自检必须健康，实际：" + assembler.Audit.Describe());
            Assert.IsLessThanOrEqualTo(TypeSet.MaxComponentCount, maxSeen,
                "最大的一组（" + maxName + "）组件数为 " + maxSeen + "，不得超过 " + TypeSet.MaxComponentCount);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // ③ 预留实体：提交前不可寻址、提交后真实存在
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void Assembler_ProducedIsReservedUntilFlush()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            SpawnInit init = SpawnInit.At(System.Numerics.Vector3.Zero, TeamId.Player);
            Assert.IsTrue(assembler.TrySpawn(Capability.Actor, in init, SpawnReason.Placed, out Entity produced));

            // 提交前：实体号已预留（IsAlive 为 true —— 预留就是"已占号、尚未落地"），
            // 但**组件还没写进原型**：Has/Get 必须失败。
            // ★ 这条语义是实测得到的：`IsAlive` 只判"号是否被占"，不判"组件是否已落地"。
            //   搬迁时我一度假设它返回 false，用例当场把它纠正了。
            Assert.IsFalse(world.Has<Transform3>(produced), "命令提交前组件还没落地（Has 必须为 false）");
            Assert.ThrowsExactly<GameEcsException>(() => world.Get<Transform3>(produced),
                "提交前读取组件必须抛 GameEcsException（而不是静默返回 default）");

            world.Commands.Flush();

            // 提交后：真的落地，且组件齐备。
            Assert.IsTrue(world.IsAlive(produced), "提交后实体必须真的存在");
            Assert.IsTrue(world.Has<Transform3>(produced), "提交后必须有 Transform3");
            Assert.IsTrue(world.Has<Health>(produced), "提交后必须有 Health");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // ④ 原型迁移增量 = 0（一次 Create 落地全部组件）
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void Assembler_MigratesZeroTimes()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            SpawnInit init = SpawnInit.At(System.Numerics.Vector3.Zero, TeamId.Player);
            Capability armed = Capability.Actor | Capability.Firers | Capability.MuzzleLaunch;

            // 先在 warm-up 里造一个，让"该原型第一次创建"的开销不落进测量区间。
            Assert.IsTrue(assembler.TrySpawn(armed, in init, SpawnReason.Placed, out _));
            world.Commands.Flush();

            int archetypesBefore = world.ArchetypeCount;

            // 再造就**同一个原型**的实体：不该新建原型、也不该触发迁移。
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(assembler.TrySpawn(armed, in init, SpawnReason.Placed, out _));
                world.Commands.Flush();
            }

            Assert.AreEqual(archetypesBefore, world.ArchetypeCount,
                "造同一种实体不得创建新原型（一次 Create 落地全部组件 ⇒ 迁移次数恒为 0）");
            Assert.AreEqual(9, world.EntityCount, "9 次装配应产生 9 个实体");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // ⑤ 未实现的能力位必须**拒收**（不是静默造个缺件实体）
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void Assembler_RejectsUnimplementedCapability_InsteadOfSpawningIncomplete()
    {
        (World world, CapabilityAssembler assembler) = NewRig();
        using (world)
        {
            // 造一个"超出已实现位"的组合：把与已声明位不重叠的高位打开。
            // 这不是"业务上不该发生"，而是"有声明但没有组件集合实现" —— 必须**拒收并计数**，
            // 不许静默造一个缺件实体（规则5 §3.4-D / 红线 14）。
            Capability unimplemented = (Capability)(1u << 31);
            Assert.IsFalse(assembler.Supports(unimplemented), "前提：这个位组合不该有编译结果");

            SpawnInit init = SpawnInit.At(System.Numerics.Vector3.Zero, TeamId.Player);
            bool ok = assembler.TrySpawn(unimplemented, in init, SpawnReason.Placed, out Entity produced);

            Assert.IsFalse(ok, "未实现的能力位必须被拒收");
            Assert.AreEqual(Entity.None, produced, "拒收时不得返回实体号");
            Assert.IsGreaterThan(0, assembler.RejectedCount, "拒收必须被计数（否则静默少东西）");
            Assert.AreNotEqual(string.Empty, assembler.LastRejectReason, "拒收必须给出中文原因");
        }
    }
}

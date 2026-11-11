using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Game.Combat;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>接线可裸测</b>：把「Fire 模块装了哪些系统」这件事从 <c>scripts/host/</c> 里抽出来，
/// 在 <c>dotnet test</c> 里正反向钉死（captain 裁定 6）。
/// <para>
/// <b>为什么这组用例存在</b>：<c>tests/BiuBiuOrigin.Tests.csproj</c> 不编译 <c>scripts/host/**</c>，
/// <c>CharacterSession</c> 一行都不在测试里。本轮已经因此出过两次事故 ——
/// 「数据对了、接线错了，测试全绿、运行期报错」（`[Module]` 缺失那次尤其典型：
/// 三个系统进了 <c>AddModule(Fire)</c> 却没声明模块，<c>Build()</c> 直接抛，而 417 个用例全绿）。
/// </para>
/// <para>
/// 本文件做三件事：
/// </para>
/// <list type="number">
/// <item><b>正向</b>：Fire 模块必须含这五个系统；<c>Lifespan</c> 必须在 FixedUpdate 组且不属于任何模块；</item>
/// <item><b>反向</b>：扫 <c>CharacterSession.cs</c> 源码，每一个 <c>new XxxSystem()</c> 的类型都必须在
/// 计划清单（或显式的非战斗白名单）里 —— 新加系统忘了登记，<c>dotnet test</c> 当场红；</item>
/// <item><b>契约</b>：每个进 Fire 模块的系统都必须带 <c>[Module("fire_primary")]</c>（那个阻断的根因）。</item>
/// </list>
/// </summary>
[TestClass]
public sealed class CombatPipelinePlanTests
{
    // ─────────────────────────────────────────────────────────────
    // ① 正向：Fire 模块的系统名单
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void FireModule_ContainsAllFiveRequiredSystems()
    {
        // 五个缺一不可：少了推进"子弹不飞"、少了命中"打不中"、少了结算"扣不了血"、
        // 少了受击"没有无敌帧/击退"、少了表现"没有命中反馈"。
        var required = new[]
        {
            typeof(IncomingDamageSystem),
            typeof(ProjectileMotionSystem),
            typeof(HitDetectionSystem),
            typeof(DamageResolutionSystem),
            typeof(ImpactEventSystem),
        };

        foreach (Type type in required)
        {
            CollectionAssert.Contains(new List<Type>(CombatPipelinePlan.FireModuleSystems), type,
                "Fire 模块必须包含 " + type.Name + "（ARCH §26.4 的射击闭环五件套）");
        }
    }

    [TestMethod]
    public void LifespanSystem_IsAlwaysOn_AndNotInAnyModule()
    {
        // Lifespan 的语义是「所有非持久实体都会老化」（§26.2.2），不是射击能力：
        // 没有 Fire 模块的变体（纯摆件/纯近战/UI 预览）照样要有效果流失效。
        CollectionAssert.Contains(new List<Type>(CombatPipelinePlan.AlwaysOnSystems), typeof(LifespanSystem),
            "LifespanSystem 必须无条件注册");

        Assert.IsFalse(CombatPipelinePlan.IsFireSystem(typeof(LifespanSystem)),
            "LifespanSystem 不得出现在 Fire 模块里（搬迁前正是「注释写无条件、代码挂 Fire」的不一致）");
    }

    [TestMethod]
    public void LifespanSystem_RunsInFixedUpdateGroup()
    {
        // 寿命递减与弹道推进必须同组，否则"先递减后判到期"的帧顺序无从谈起。
        var attribute = (UpdateInGroupAttribute?)Attribute.GetCustomAttribute(
            typeof(LifespanSystem), typeof(UpdateInGroupAttribute));
        Assert.IsNotNull(attribute, "LifespanSystem 必须声明 [UpdateInGroup]");
        Assert.AreEqual(UpdateGroup.FixedUpdate, attribute!.Group,
            "LifespanSystem 必须跑在 FixedUpdate 组（与弹道推进同组才能保证『先递减、后判到期』）");
    }

    [TestMethod]
    public void LifespanSystem_IsDeclaredBeforeProjectileMotion()
    {
        // 顺序即语义：寿命先减，推进系统随后才能读到"已到 0"。
        var before = (UpdateBeforeAttribute?)Attribute.GetCustomAttribute(
            typeof(LifespanSystem), typeof(UpdateBeforeAttribute));
        Assert.IsNotNull(before, "LifespanSystem 必须声明 [UpdateBefore(ProjectileMotionSystem)]");
        Assert.AreEqual(typeof(ProjectileMotionSystem), before!.Target,
            "LifespanSystem 必须排在 ProjectileMotionSystem 之前");
    }

    // ─────────────────────────────────────────────────────────────
    // ② 契约：进 Fire 模块的系统必须声明该模块
    // ─────────────────────────────────────────────────────────────

    [TestMethod]
    public void EveryFireModuleSystem_DeclaresTheModuleAttribute()
    {
        // ★ 这就是 captain 用 --headless --walk 抓到的那个阻断的根因：
        //   系统进了 AddModule("fire_primary") 却没写 [Module("fire_primary")]，管线 Build() 直接抛
        //   「系统 X 没有声明模块 'fire_primary'」。当时 417 个用例全绿、运行期一开就炸。
        var offenders = new List<string>();
        foreach (Type type in CombatPipelinePlan.FireModuleSystems)
        {
            var attribute = (ModuleAttribute?)Attribute.GetCustomAttribute(type, typeof(ModuleAttribute));
            if (attribute is null)
            {
                offenders.Add(type.Name + "（未声明 [Module]）");
                continue;
            }
            bool declaresFire = false;
            for (int i = 0; i < attribute.ModuleIds.Count; i++)
            {
                if (string.Equals(attribute.ModuleIds[i], CombatPipelinePlan.FireModuleId, StringComparison.Ordinal))
                {
                    declaresFire = true;
                    break;
                }
            }
            if (!declaresFire)
            {
                offenders.Add(type.Name + "（声明的是 ["
                    + string.Join(", ", attribute.ModuleIds) + "]，期望含 '"
                    + CombatPipelinePlan.FireModuleId + "'）");
            }
        }

        Assert.AreEqual(0, offenders.Count,
            "这些系统进了 Fire 模块却没正确声明 [Module(\"" + CombatPipelinePlan.FireModuleId + "\")]：\n  "
            + string.Join("\n  ", offenders));
    }

    // ─────────────────────────────────────────────────────────────
    // ③ 反向：CharacterSession 里 new 出来的每个系统都必须登记
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>反向断言</b>：扫 <c>scripts/host/CharacterSession.cs</c> 的源码，找出所有
    /// <c>new XxxSystem(...)</c> 的类型名，每一个都必须在
    /// 「Fire 模块清单 ∪ 无条件清单 ∪ 非战斗白名单」里。
    /// <para>
    /// <b>为什么必须扫源码而不是反射</b>：<c>CharacterSession</c> 不编进测试程序集，
    /// 反射看不到它。扫源码是这个盲区里唯一可用的手段。
    /// </para>
    /// <para>
    /// 它防的形状：以后有人往会话里加一个系统、忘了登记进 <see cref="CombatPipelinePlan"/>，
    /// 于是"期望清单"里没有它 → <c>MissingRequiredSystems</c> 不会报它 → 它悄悄缺席也不会被发现。
    /// </para>
    /// </summary>
    [TestMethod]
    public void EverySystemConstructedInCharacterSession_IsRegisteredInThePlan()
    {
        string sourcePath = Path.Combine(RepoRoot(), "scripts", "host", "CharacterSession.cs");
        Assert.IsTrue(File.Exists(sourcePath), "守卫失效：找不到 '" + sourcePath + "'，无法做反向断言。");

        string source = File.ReadAllText(sourcePath);
        // 只认 `new XxxSystem(` —— 系统类的命名约定以 System 结尾（全仓一致）。
        MatchCollection matches = Regex.Matches(source, @"new\s+([A-Za-z_][A-Za-z0-9_]*System)\s*\(");
        Assert.IsGreaterThan(0, matches.Count,
            "反向断言失效：在 CharacterSession.cs 里一个 `new XxxSystem(` 都没扫到 —— 正则或文件路径已不匹配。");

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (Type t in CombatPipelinePlan.FireModuleSystems)
        {
            known.Add(t.Name);
        }
        foreach (Type t in CombatPipelinePlan.AlwaysOnSystems)
        {
            known.Add(t.Name);
        }
        foreach (Type t in CombatPipelinePlan.NonCombatSystems)
        {
            known.Add(t.Name);
        }
        // host-only 的系统只能用名字放行（测试工程不编译 scripts/host/**）。
        foreach (string name in CombatPipelinePlan.AllowedHostOnlySystems)
        {
            known.Add(name);
        }

        var unregistered = new List<string>();
        foreach (Match m in matches)
        {
            string name = m.Groups[1].Value;
            if (!known.Contains(name) && !unregistered.Contains(name))
            {
                unregistered.Add(name);
            }
        }

        Assert.AreEqual(0, unregistered.Count,
            "CharacterSession 里 new 了这些系统，但它们既不在战斗计划清单里、也不在非战斗白名单里：\n  "
            + string.Join("\n  ", unregistered)
            + "\n请把它们登记到 CombatPipelinePlan（战斗）或 NonCombatSystems（非战斗）。");
    }

    /// <summary>仓库根（从测试程序集目录向上找带 <c>BiuBiuOrigin.csproj</c> 的那层）。</summary>
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new AssertFailedException("守卫失效：找不到仓库根（含 BiuBiuOrigin.csproj 的目录）。");
    }
}

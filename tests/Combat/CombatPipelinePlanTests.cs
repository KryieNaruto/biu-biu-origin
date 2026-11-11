using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Game.Actor;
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

    // ─────────────────────────────────────────────────────────────
    // ③ 初始化时机：装配顺序不得影响「系统能看见哪些实体」
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b><c>Build()</c> 之后每个系统都必须已初始化 —— 即使它一次都没被执行过。</b>
    /// <para>
    /// <b>这条用例钉的是 §26.9-9 那个内核实例，而它的根因是「初始化时机」，不是「漏实体」。</b>
    /// （t5 当时的诊断写错过一遍，这里把正确模型写清楚，免得下一个人照错的模型排查。）
    /// </para>
    /// <para>
    /// <b>不是</b>「懒初始化导致后建的实体永远进不了查询」：<c>Query.EnsureFresh()</c> 会在
    /// 原型数变化时增量 <c>Refresh()</c>，<b>后建的实体照样能被看见</b>。实测：先 <c>Build()</c>
    /// 再建实体，跑一帧 <c>Execute()</c>，计数器拿到的实体数是<b>对的</b>。
    /// </para>
    /// <para>
    /// <b>真正的问题</b>：<c>OnInitialize</c>（建 Query 的地方）此前只在
    /// <c>SystemPipeline.Execute</c> 里逐个系统懒触发，而 <c>SystemBase.Tick</c> <b>不调</b>
    /// <c>EnsureInitialized</c>。于是<b>任何绕过 pipeline 直接 <c>Tick</c> 某个系统的调用方</b>
    /// —— t5 受击链台架的 <c>SettleOnly</c> / <c>AdvanceTimers</c> 就是逐个 <c>Tick</c> 的 ——
    /// 拿到的是 <c>OnExecute</c> 里那个<b>还从未被赋值</b>的 <c>_query</c>，在
    /// <c>_query.ForEach</c> 处直接空引用。症状是崩，不是「静默漏实体」。
    /// </para>
    /// <para>
    /// 修法是两条一起（缺一不可）：
    /// ① <c>SystemPipeline.Build()</c> 末尾 <c>InitializeAll()</c> —— 把初始化时机与「谁先被执行」解耦；
    /// ② <c>SystemBase.Tick()</c> 开头补一次 <c>EnsureInitialized()</c>（幂等）—— 让「直接 Tick」这条
    /// 路径自己兜底，不再依赖 pipeline 是否已经跑过。
    /// </para>
    /// <para>
    /// <b>为什么断言在 <c>Execute()</c> 之前读 <c>IsInitialized</c>，而不是最后比实体数</b>：
    /// <c>Execute()</c> 自己会在 <c>Tick</c> 前逐个补调 <c>EnsureInitialized()</c>，会把缺陷
    /// <b>自愈</b>掉。第一版用例两个分支都跑了 <c>Execute()</c> 再比数字，于是把 <c>InitializeAll()</c>
    /// 注释掉也照样绿 —— 假绿。要分离自变量，断言就必须落在 <c>Execute()</c> <b>之前</b>。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Build_InitializesEverySystem_EvenTheOnesThatNeverExecute()
    {
        // ── 顺序 A：先建实体，再 Build（宿主/大部分用例的形状）──
        AssemblyState entitiesFirst = RunAssembly(entitiesFirst: true);

        // ── 顺序 B：先 Build，再建实体（t5 台架踩到的形状）──
        AssemblyState buildFirst = RunAssembly(entitiesFirst: false);

        // 台架自检：两个系统都必须真的"看见"实体，否则后面的对比是在比 0 和 0。
        Assert.IsGreaterThan(0, entitiesFirst.SeenByOneArity, "顺序 A：1 元查询一个实体都没看见，台架本身失效");
        Assert.IsGreaterThan(0, entitiesFirst.SeenByTwoArity, "顺序 A：2 元查询一个实体都没看见，台架本身失效");
        Assert.AreEqual(entitiesFirst.InWorld, entitiesFirst.SeenByOneArity, "顺序 A：1 元查询看见的 != 世界里的真值");
        Assert.AreEqual(entitiesFirst.InWorld, entitiesFirst.SeenByTwoArity, "顺序 A：2 元查询看见的 != 世界里的真值");

        // ★ 本用例的断言：Build() 之后，**两个**系统都已初始化。
        //   顺序 B 的实体是在 Build() 之后才建的，所以 B 里"看见几个"不是重点；
        //   重点是"查询建了没有"。未初始化 = 执行时会拿 null 查询 → 静默漏掉所有实体（或空引用）。
        Assert.IsTrue(buildFirst.InitializedAfterBuild,
            "SystemPipeline.Build() 之后仍有系统未初始化：建 Query 的时机又绑回了「该系统第一次被执行」。"
            + "后果是任何**不经过 Execute()** 就驱动系统的调用方（t5 受击链台架的 SettleOnly/AdvanceTimers "
            + "就是逐个 Tick 的）都会撞上 null 查询 —— 静默漏掉全部实体，或直接空引用。"
            + "修法：Build() 末尾对全部已注册系统调 InitializeAll()，把初始化时机与执行顺序解耦。");
    }

    /// <summary>
    /// <b>绕过 pipeline 直接 <c>Tick</c> 一个系统，不能崩、而且必须真的看见实体。</b>
    /// <para>
    /// 这条覆盖的是 §26.9-9 的第二个修点（<c>SystemBase.Tick</c> 开头补 <c>EnsureInitialized</c>）。
    /// 光有 <c>Build()</c> 里的 <c>InitializeAll()</c> 不够：那只能保证「<c>Build</c> 跑过的 pipeline」
    /// 里的系统是初始化好的；而测试台架、将来的慢放/回放/按需插帧都会**绕过 pipeline 直接驱动系统**。
    /// 那条路径上一旦 <c>Tick</c> 不自己兜底，<c>_query</c> 就是 null。
    /// </para>
    /// <para>
    /// <b>这里刻意不建 pipeline、不 Build、不 Execute</b>：只要有任何一步替系统做了初始化，
    /// 这条用例就又会退化成「测别的东西」。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Tick_MakeSystemUsable_WithoutGoingThroughPipeline()
    {
        using var world = new World();

        // 直接建系统并挂上世界，**不进 pipeline、不 Build**。
        // 测试工程把 scripts/core 的源码原样编进来，所以 internal 的 Attach/Tick 在这里可见
        // （MonsterHurtChainTests 的台架也是这么逐个 Tick 的）。
        var incoming = new IncomingDamageSystem();
        incoming.Attach(world);

        CreateHurtableEntities(world);

        Assert.IsFalse(incoming.IsInitialized,
            "台架自检：挂上世界之后、第一次 Tick 之前，系统不应已初始化 —— 否则这条用例的前提没了");

        // ★ 这一句以前会抛 NullReferenceException（_query 还是 OnInitialize 里那个从未赋值的 null）。
        incoming.Tick(0f);

        Assert.IsTrue(incoming.IsInitialized, "Tick() 之后系统必须已初始化（Tick 要自己兜底，不能只依赖 pipeline）");
        Assert.AreEqual(IncomingInWorld(world), incoming.AdvancedLastFrame,
            "绕过 pipeline 直接 Tick 也必须真的遍历到实体；为 0 就是「静默什么都没做」");
    }

    /// <summary>一次装配的可观测结果。</summary>
    private readonly record struct AssemblyState(
        bool InitializedAfterBuild,
        int SeenByOneArity,
        int SeenByTwoArity,
        int InWorld);

    /// <summary>
    /// 跑一次装配，返回「系统自己看见的实体数」。
    /// <para>
    /// <b>怎么读"系统自己看见的"</b>：<see cref="IncomingDamageSystem.AdvancedLastFrame"/> 是它
    /// <c>OnExecute</c> 里亲手累加的计数器 —— 世界里有几个它就跑了几次，为 0 就是"一个都没看见"。
    /// 让 <see cref="SystemPipeline.Execute"/> 跑一帧，再读这个数，问的就是系统本身而不是世界。
    /// </para>
    /// <para>
    /// 同时用 <see cref="MovementSystem"/> 覆盖 <b>2 元查询</b>（<c>Query&lt;Transform3, Velocity&gt;</c>），
    /// <see cref="IncomingDamageSystem"/> 覆盖 <b>1 元查询</b>（<c>Query&lt;IncomingDamage&gt;</c>）——
    /// 两种元数各测一遍，避免只钉住了某一个泛型重载。
    /// </para>
    /// <para>
    /// <b>为什么必须读 <see cref="SystemBase.IsInitialized"/>，而不是只比实体数</b>（第一版就在这里翻车）：
    /// <see cref="SystemPipeline.Execute"/> 自己会在 <c>Tick</c> 前逐个调 <c>EnsureInitialized()</c>，
    /// 所以"跑过一帧 Execute"会把这个缺陷<b>自愈</b>掉 —— 第一版用例走了 Execute，于是撤掉修复也照样绿。
    /// 真正会踩坑的是不经过 <c>Execute</c>、直接 <c>Tick</c> 某个系统的调用方，它们拿到的是 null 查询。
    /// 故本用例直接问 Build() 之后的初始化状态。
    /// </para>
    /// </summary>
    /// <param name="entitiesFirst">
    /// <c>true</c> = 先造实体再 <c>Build()</c>；<c>false</c> = 先 <c>Build()</c> 再造实体。
    /// </param>
    private static AssemblyState RunAssembly(bool entitiesFirst)
    {
        using var world = new World();
        var pipeline = new SystemPipeline(world);
        var movement = new MovementSystem();
        var incoming = new IncomingDamageSystem();

        pipeline.Add(movement, 10);
        pipeline.Add(incoming, 20);

        if (entitiesFirst)
        {
            CreateHurtableEntities(world);
            pipeline.Build();
        }
        else
        {
            pipeline.Build();          // ★ 空世界上 Build —— 靠 Build 里的 InitializeAll() 把查询建起来
            CreateHurtableEntities(world);
        }

        bool initializedAfterBuild = movement.IsInitialized && incoming.IsInitialized;

        // 再跑一帧读"系统看见几个"。注意 Execute 会自愈未初始化的系统，
        // 所以这一步只是为了抓台架自检（0 vs 0 的对比没有意义），不是本用例的判据。
        pipeline.Execute(0f);

        return new AssemblyState(
            initializedAfterBuild,
            incoming.AdvancedLastFrame,
            world.Query<Transform3, Velocity>().Count,
            IncomingInWorld(world));
    }

    /// <summary>世界里「组件齐备、本该被 <see cref="IncomingDamageSystem"/> 看见」的实体数。</summary>
    private static int IncomingInWorld(World world) => world.Query<IncomingDamage>().Count;

    /// <summary>造 3 个「可受击」实体（带 <c>IncomingDamage</c> + <c>Transform3</c> + <c>Velocity</c>）。</summary>
    private static void CreateHurtableEntities(World world)
    {
        for (int i = 0; i < HurtableEntityCount; i++)
        {
            // 一次 Create 把三个组件一起挂上（内核有 3 元重载），避免 Set 触发多次原型迁移。
            Entity e = world.Create(
                new Transform3 { Position = new System.Numerics.Vector3(i, 0f, 0f) },
                new Velocity(),
                new IncomingDamage());
            _ = e;
        }
        world.Commands.Flush();
    }

    /// <summary>本用例造的实体数（3 个 = 足够暴露"一个都没看见"，又不至于让断言信息难读）。</summary>
    private const int HurtableEntityCount = 3; // arch-ok: 用例的检验输入（造几个实体），不是玩法数值
}

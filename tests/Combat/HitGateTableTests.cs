using System;
using Game.Combat;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>命中判据的逐格真值表</b>（captain 要求：判据改错三次后必须收口）。
/// <para>
/// <b>为什么是表驱动而不是场景用例</b>：<see cref="HitDetectionSystem.CanStillHit"/> 在本轮被改错过三次，
/// 三次症状各不相同（永不耗尽 / 一发不中 / 同目标连击），但错的是同一个决策点。
/// 场景用例只能覆盖它碰巧走过的那几格，表驱动能把输入空间铺开、
/// <b>逐格</b>钉死期望值 —— 下一次改错必然掉进其中某一格，当场变红。
/// </para>
/// <para>
/// <b>判据的三条事实来源（互不重叠，这是本轮修法的核心）</b>：
/// </para>
/// <list type="number">
/// <item><see cref="ProjectileMotion.PierceLeft"/> —— 还剩几格配额（<c>Infinite</c> = 无限；<c>0</c> 是合法值）；</item>
/// <item><see cref="ProjectileMotion.PierceSpent"/> —— 配额是否已经用完（bool，专门回答这一件事）；</item>
/// <item><see cref="ProjectileMotion.LastHitTarget"/> —— 上一次命中的是谁（挡同目标连击）。</item>
/// </list>
/// <para>
/// 判据 <b>不对 <c>PierceLeft == 0</c> 做任何"它到底是什么意思"的推理</b> ——
/// 那正是前三次错误的根源（红线 15：同一个值不得兼做两种含义）。
/// </para>
/// </summary>
[TestClass]
public sealed class HitGateTableTests
{
    /// <summary>造一个用于比较的"别的目标"（与 <see cref="Target"/> 槽位号不同）。</summary>
    private static readonly Entity Other = new Entity(42, 1);

    /// <summary>被测目标。</summary>
    private static readonly Entity Target = new Entity(7, 1);

    /// <summary>构造一个运动组件（只填本判据关心的三个字段）。</summary>
    private static ProjectileMotion Motion(int pierceLeft, bool spent, Entity lastHit) => new ProjectileMotion
    {
        PierceLeft = pierceLeft,
        PierceSpent = spent,
        LastHitTarget = lastHit,
    };

    // ─────────────────────────────────────────────────────────────
    // ① 无限穿透：配额概念不适用，永远可打（含"打过同一个目标"）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 无限穿透的 4 格：配额哨兵 <c>Infinite</c>、未用完、上次命中的可能是"别的目标/同一目标/没有"。
    /// <para>
    /// 关键格是 <c>已经打过 Target 仍要能继续打</c>：无限穿透的子弹必须能把同一目标反复打
    /// （它不消耗配额，且用例 <c>Pierce_InfiniteNeverExhausts</c> 要求一个靶子都不漏）。
    /// </para>
    /// </summary>
    [DataTestMethod]
    [DataRow(ProjectileMotion.Infinite, false, 0, true, DisplayName = "无限/未用完/没打过 → 可打")]
    [DataRow(ProjectileMotion.Infinite, false, 1, true, DisplayName = "无限/未用完/打过别的 → 可打")]
    [DataRow(ProjectileMotion.Infinite, false, 2, true, DisplayName = "无限/未用完/打过它自己 → 仍可打（无限穿透不挡同目标）")]
    [DataRow(ProjectileMotion.Infinite, true, 0, true, DisplayName = "无限/错误地标了用完/没打过 → 无限优先，仍可打")]
    public void Infinite_AlwaysCanHit(int pierceLeft, bool spent, int lastHitKind, bool expected)
    {
        Entity lastHit = LastHitOf(lastHitKind);
        Assert.AreEqual(expected, HitDetectionSystem.CanStillHit(Motion(pierceLeft, spent, lastHit), Target),
            Describe(pierceLeft, spent, lastHitKind));
    }

    // ─────────────────────────────────────────────────────────────
    // ② 有限配额：没打完就能打（0 是合法起点，不是"用完"）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 有限配额的 6 格，全部 <c>PierceSpent = false</c>（没打完）。
    /// <para>
    /// 关键格是 <c>PierceLeft = 0 且没打过它</c> → <b>可打</b>：
    /// 这就是本轮第二次改错杀掉的那一格（配 0 穿透的武器一发不中，伤害链整条断）。
    /// 另一格 <c>PierceLeft = 0 且打过它自己</c> → 不可打（同目标连击）。
    /// </para>
    /// </summary>
    [DataTestMethod]
    [DataRow(0, false, 0, true, DisplayName = "配额0/未用完/没打过 → 可打（命中即消耗，这是合法起点！）")]
    [DataRow(0, false, 1, true, DisplayName = "配额0/未用完/打过别的 → 可打")]
    [DataRow(0, false, 2, false, DisplayName = "配额0/未用完/打过它自己 → 不可打（同目标连击）")]
    [DataRow(1, false, 0, true, DisplayName = "配额1/未用完/没打过 → 可打")]
    [DataRow(2, false, 0, true, DisplayName = "配额2/未用完/没打过 → 可打")]
    [DataRow(3, false, 0, true, DisplayName = "配额3/未用完/没打过 → 可打")]
    public void NotSpent_CanHitUnlessSameTarget(int pierceLeft, bool spent, int lastHitKind, bool expected)
    {
        Entity lastHit = LastHitOf(lastHitKind);
        Assert.AreEqual(expected, HitDetectionSystem.CanStillHit(Motion(pierceLeft, spent, lastHit), Target),
            Describe(pierceLeft, spent, lastHitKind));
    }

    // ─────────────────────────────────────────────────────────────
    // ③ 已用完：无论配额显示多少、无论打没打过，一律不能打
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>PierceSpent = true</c> 的 4 格 —— 全部不可打。
    /// <para>
    /// 这是本轮最关键的收口：<b>"用完了"由 bool 单独表达</b>，
    /// 因此配额停在 0 还是别的值都不会影响结论，
    /// 也就不再需要写 <c>PierceLeft &lt;= 0</c> 那种把两种含义挤在一起的判据。
    /// </para>
    /// </summary>
    [DataTestMethod]
    [DataRow(0, true, 0, false, DisplayName = "配额0/已用完/没打过 → 不可打（这才是真正的'用完了'）")]
    [DataRow(0, true, 2, false, DisplayName = "配额0/已用完/打过它自己 → 不可打")]
    [DataRow(1, true, 0, false, DisplayName = "配额1/已用完/没打过 → 不可打（用完优先于配额显示值）")]
    [DataRow(3, true, 1, false, DisplayName = "配额3/已用完/打过别的 → 不可打（用完优先于配额显示值）")]
    public void Spent_NeverCanHit(int pierceLeft, bool spent, int lastHitKind, bool expected)
    {
        Entity lastHit = LastHitOf(lastHitKind);
        Assert.AreEqual(expected, HitDetectionSystem.CanStillHit(Motion(pierceLeft, spent, lastHit), Target),
            Describe(pierceLeft, spent, lastHitKind));
    }

    // ─────────────────────────────────────────────────────────────
    // ④ 世代号必须参与比较（槽位会被复用）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 「同一目标」的判据是 <b>(槽位号, 世代号) 两者都相同</b>，而不是只比槽位号。
    /// <para>
    /// 只比槽位号，会把"该槽位被回收后新生成的另一只怪"误判成"我已经打过它了"，
    /// 症状是子弹对重生/新刷的怪物视而不见 —— 一种不会报错、只表现为"打不中"的静默失效。
    /// </para>
    /// </summary>
    [DataTestMethod]
    [DynamicData(nameof(GenerationCases), DynamicDataSourceType.Property)]
    public void SameEntityRequiresMatchingGeneration(int lastHitGeneration, bool expected)
    {
        var motion = Motion(pierceLeft: 0, spent: false, lastHit: new Entity(Target.Index, lastHitGeneration));
        Assert.AreEqual(expected, HitDetectionSystem.CanStillHit(in motion, Target),
            "上次命中槽位=" + Target.Index.ToString() + " 世代=" + lastHitGeneration.ToString()
            + "，候选槽位=" + Target.Index.ToString() + " 世代=" + Target.Generation.ToString());
    }

    /// <summary>
    /// <see cref="SameEntityRequiresMatchingGeneration"/> 的数据源。
    /// <para>
    /// 用 <see cref="DynamicDataAttribute"/> 而不是 <c>[DataRow]</c>：MSTest 4.x 对
    /// <c>[DataRow]</c> 里的 <c>bool</c> 字面量有装箱歧义（实测报「测试数据与方法参数不匹配」），
    /// 属性式数据源显式给出 <c>object[]</c>，类型是确定的。
    /// </para>
    /// </summary>
    public static System.Collections.Generic.IEnumerable<object[]> GenerationCases
    {
        get
        {
            // 同槽位同世代 ⇒ 同一个实体 ⇒ 不可再打。
            yield return new object[] { 1, false };
            // 同槽位不同世代 ⇒ 槽位被回收后复用的另一只 ⇒ 可打。
            yield return new object[] { 2, true };
        }
    }

    /// <summary>
    /// 「没打过任何目标」必须能用 <see cref="Entity.None"/> 表达，且不与任何真实实体相等。
    /// <para>
    /// ★ 这里是本轮踩过的真实坑：ECS 组件的<b>隐式默认值</b>是 <c>default(Entity)</c>（Index=0），
    /// <b>它不等于 <c>Entity.None</c></b>。两条铸造路径都显式写 <c>LastHitTarget = Entity.None</c>，
    /// 所以"没打过"在判据里稳定表现为一个 Index &lt; 0 的值。
    /// 若有人删掉那两条初始化，"没打过"会退化成"打过 0 号槽"，
    /// 而 0 号槽在真实世界里几乎总是存在的 —— 症状就是所有子弹都打不中。
    /// </para>
    /// </summary>
    [TestMethod]
    public void NeverHitSentinel_IsNotEqualToAnyRealEntity()
    {
        Assert.IsLessThan(0, Entity.None.Index, "Entity.None 的槽位号必须为负，才能与真实实体区分");
        Assert.AreNotEqual(Entity.None, default(Entity),
            "default(Entity) 的 Index 是 0，与真实 0 号槽撞值；'没打过'只能用 Entity.None 表达");

        // 用 None 当 lastHit 时，即使配额为 0 也必须能打第一发。
        var motion = Motion(pierceLeft: 0, spent: false, lastHit: Entity.None);
        Assert.IsTrue(HitDetectionSystem.CanStillHit(in motion, Target),
            "从没打过任何目标的子弹必须能打第一发（这正是伤害链路的起点）");
    }

    /// <summary>把 DataRow 里的"上次命中是哪种目标"编码翻译成实体。</summary>
    /// <param name="kind">0 = 没打过（<see cref="Entity.None"/>）；1 = 别的目标；2 = 就是候选目标本身。</param>
    private static Entity LastHitOf(int kind) => kind switch
    {
        0 => Entity.None,
        1 => Other,
        2 => Target,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "表里只允许 0/1/2 三种'上次命中'编码"),
    };

    /// <summary>失败时打印这一格的完整输入，避免"只看到一个 false"。</summary>
    private static string Describe(int pierceLeft, bool spent, int lastHitKind) =>
        "PierceLeft=" + pierceLeft.ToString()
        + " PierceSpent=" + spent.ToString()
        + " LastHitTarget=" + lastHitKind switch
        {
            0 => "None（没打过）",
            1 => "别的目标",
            2 => "候选目标本身",
            _ => "?",
        };
}

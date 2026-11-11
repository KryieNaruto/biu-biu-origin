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

    // ─────────────────────────────────────────────────────────────
    // ⑤ 记账侧：ConsumeHit 打完之后的组件状态（与判定侧同一张表，逐格成对）
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// <b>记账真值表：判据说"能打"之后调用 <see cref="HitDetectionSystem.ConsumeHit"/>，
    /// 组件的两个配额字段 + 上次命中目标必须变成下面这样。</b>
    /// <para>
    /// <b>为什么判定和记账要共用一套表</b>：这两个方法是同一条规则的<b>两面</b>，记账写出来的
    /// 状态正是判定下一帧要读的输入。只测判定的话，记账写错（少减一格 / 减成负数 /
    /// 无限穿透也去减配额 / 忘了写 LastHitTarget）会被完全漏掉 —— 而那条链的每一个错误都在本轮
    /// 真实发生过。
    /// </para>
    /// <para>
    /// 读这张表的两个要点：
    /// </para>
    /// <list type="bullet">
    /// <item><b>无限穿透</b>：<c>PierceLeft</c> 与 <c>PierceSpent</c> <b>一律不动</b>。
    ///       动了配额就会撞 <c>Infinite</c> 这个 -1 哨兵，把"无限"变成"欠一格"。</item>
    /// <item><b>有限配额</b>：只有 <c>&gt; 0</c> 才减，所以<b>永远不为负</b>；
    ///       减到 0 就置 <c>PierceSpent</c>。<c>Pierce = N</c> 的语义是"总共能命中 N 个目标"，
    ///       故 <c>Pierce=0</c> 是"命中即消耗"（打中第一个就耗尽）。</item>
    /// </list>
    /// <para>
    /// 每格的三元组是 <c>(期望 PierceLeft, 期望 PierceSpent, 期望 LastHitTarget)</c>。
    /// </para>
    /// </summary>
    [DataTestMethod]
    // ── 无限穿透：打完之后配额字段必须原样不动（哪怕调用前 PierceSpent 被错误置位）──
    [DataRow(ProjectileMotion.Infinite, false, 0, ProjectileMotion.Infinite, false, 2,
        DisplayName = "记账·无限/未用完/没打过 → 配额不变，只记目标")]
    [DataRow(ProjectileMotion.Infinite, false, 1, ProjectileMotion.Infinite, false, 2,
        DisplayName = "记账·无限/未用完/打过别的 → 配额不变，目标改成它")]
    [DataRow(ProjectileMotion.Infinite, false, 2, ProjectileMotion.Infinite, false, 2,
        DisplayName = "记账·无限/打过它自己 → 再来一次仍然什么都不变")]
    [DataRow(ProjectileMotion.Infinite, true, 0, ProjectileMotion.Infinite, true, 2,
        DisplayName = "记账·无限/已被错误标用完 → 不修正也不恶化（无限穿透不碰配额字段）")]
    // ── 有限配额：减一格；减到 0 就置用完；已到 0 的不再减（永不为负）──
    [DataRow(3, false, 0, 2, false, 2, DisplayName = "记账·配额3/没打过 → 3→2，还没用完")]
    [DataRow(2, false, 0, 1, false, 2, DisplayName = "记账·配额2/没打过 → 2→1，还没用完")]
    [DataRow(1, false, 0, 0, true, 2, DisplayName = "记账·配额1/没打过 → 1→0 且标记用完（这是最后一个目标）")]
    [DataRow(0, false, 0, 0, true, 2, DisplayName = "记账·配额0/没打过 → 停在 0 且标记用完（命中即消耗，不打到负数）")]
    [DataRow(0, false, 1, 0, true, 2, DisplayName = "记账·配额0/打过别的 → 同上，目标被更新")]
    public void ConsumeHit_WritesExpectedState(
        int pierceLeft, bool spent, int lastHitKind,
        int expectedLeft, bool expectedSpent, int expectedLastHitKind)
    {
        var motion = Motion(pierceLeft, spent, LastHitOf(lastHitKind));

        HitDetectionSystem.ConsumeHit(ref motion, Target);

        Descriptor actual = new Descriptor(motion.PierceLeft, motion.PierceSpent, motion.LastHitTarget);
        Descriptor expected = new Descriptor(expectedLeft, expectedSpent, LastHitOf(expectedLastHitKind));

        Assert.AreEqual(expected.Describe(), actual.Describe(),
            "记账结果不符。输入：" + Describe(pierceLeft, spent, lastHitKind));
    }

    /// <summary>
    /// <b>判定与记账必须互相对得上：把记账结果喂回判定，命中总数必须恰好等于 <c>Pierce</c>。</b>
    /// <para>
    /// 这条是跨两个方法的不变量（单格表测不到）：<c>Pierce = N</c> 的语义是
    /// <b>「总共能命中 N 个目标」</b>，所以连续打 N 个<b>不同</b>目标后必须恰好耗尽，
    /// 第 N+1 个必须被判定拒绝。判据或记账任何一侧改错，这个计数就会偏 —— 偏一个都在这儿红。
    /// （写这条时我自己先推成 N+1 错了一版：`PierceLeft` 从 N 减到 0 是 N 次减法，
    /// 不是 N+1 次。产品代码是对的，是表里的期望值写错了 —— 已按
    /// `PierceExhaustionTests`「Pierce=3 ⇒ 恰好 3 次」的口径对齐。）
    /// </para>
    /// <para>
    /// 注意每轮都换一个<b>不同的</b>目标：同一个目标会被"同目标不连击"挡下，
    /// 那会让计数停在 1 而不是 N，掩盖配额本身的 bug。
    /// </para>
    /// </summary>
    [DataTestMethod]
    [DataRow(0, 1, DisplayName = "配额0 → 恰好命中 1 个目标（命中即消耗）")]
    [DataRow(1, 1, DisplayName = "配额1 → 恰好命中 1 个目标")]
    [DataRow(2, 2, DisplayName = "配额2 → 恰好命中 2 个目标")]
    [DataRow(3, 3, DisplayName = "配额3 → 恰好命中 3 个目标（与 proj_arrow_202 真实取值对齐）")]
    [DataRow(10, 10, DisplayName = "配额10 → 恰好命中 10 个目标")]
    public void ConsumeThenGate_HitsExactlyTheAllowedNumberOfDistinctTargets(int pierce, int expectedHits)
    {
        var motion = Motion(pierce, spent: false, lastHit: Entity.None);
        int hits = 0;

        // 上限给足，避免判据坏了变成死循环：一旦超出预期就直接失败。
        for (int i = 0; i < expectedHits + 5; i++)
        {
            var target = new Entity(i, 1);
            if (!HitDetectionSystem.CanStillHit(in motion, target))
            {
                break;
            }

            HitDetectionSystem.ConsumeHit(ref motion, target);
            hits++;
        }

        Assert.AreEqual(expectedHits, hits,
            "配额 " + pierce.ToString() + " 的子弹应恰好命中 " + expectedHits.ToString()
            + " 个不同目标，实际 " + hits.ToString()
            + "。判定（CanStillHit）与记账（ConsumeHit）对不上，或记账把配额减错了。");
    }

    /// <summary>
    /// 「同一个目标连打」只消耗<b>一格</b>：同目标不连击是判据拦的，记账根本不会被调用第二次。
    /// <para>
    /// 这条钉的是"重复命中同一目标不重复扣配额"——否则一发子弹打在一个血厚的怪身上
    /// 会先把配额耗光，穿透数形同虚设。
    /// </para>
    /// </summary>
    [TestMethod]
    public void SameTargetRepeatedly_ConsumesOnlyOneSlot()
    {
        var motion = Motion(pierceLeft: 3, spent: false, lastHit: Entity.None);

        Assert.IsTrue(HitDetectionSystem.CanStillHit(in motion, Target), "第一次打它，必须可打");
        HitDetectionSystem.ConsumeHit(ref motion, Target);
        Assert.AreEqual(2, motion.PierceLeft, "第一次命中后配额 3→2");

        for (int i = 0; i < 5; i++)
        {
            Assert.IsFalse(HitDetectionSystem.CanStillHit(in motion, Target),
                "同一个目标不能被连续打第二次（第 " + (i + 2).ToString() + " 次仍判定为可打）");
        }

        Assert.AreEqual(2, motion.PierceLeft, "同目标被拒绝时不得再扣配额");
        Assert.IsFalse(motion.PierceSpent, "只命中了一个目标，配额 2 还没用完");
    }

    /// <summary>记账之后的三个字段，只为让断言失败信息可读（否则只看得到两个不等的 record）。</summary>
    private readonly record struct Descriptor(int Left, bool Spent, Entity LastHit)
    {
        public string Describe() => "PierceLeft=" + Left.ToString()
            + " PierceSpent=" + Spent.ToString()
            + " LastHitTarget=(" + LastHit.Index.ToString() + "," + LastHit.Generation.ToString() + ")";
    }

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

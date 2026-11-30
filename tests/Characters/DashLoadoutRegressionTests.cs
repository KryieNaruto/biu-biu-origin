using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Skills;
using Game.Data;
using Game.Host.Composition;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    // ==================================================================
    // t12：「Kind=dash 的角色能不能真的冲起来」—— 数据层已缺过两行，这里钉住运行期
    // ==================================================================
    //
    // 【病历】`characters.xlsx/StatPacks` 里 DashSpeedMul / DashDuration **一行都没有**，
    // 而 SkillLoads 有 7 行 Kind=dash。`DashSkill.DurationOf` 读不到 → `StatOf` 返回 0f →
    // `CanCast` 的 `DurationOf(ctx) <= 0f` 恒成立 → 按 Shift 永远冲不起来。
    // build / test / guard / validator 四道门当时**全绿**，因为没有任何一条用例问过
    // 「这个角色说是 dash，它真的动了吗」。
    //
    // 本组与 DashSkillTests 的分工（刻意不重复）：
    //   · DashSkillTests 证明**机制**正确：技能 → 命令 → DashState → DashSystem → 位移（手工造场景）；
    //   · 本组证明**数据**正确：真实的 Characters 行 / 数值包 / SkillLoadout → 真实装配 → 真实系统 → 真的动了。
    //   前者在数据坏掉时依然全绿（它自己喂数值包），后者才会红。
    //
    // 之所以能从数据侧驱动：`CharacterXlsxParityTests` 已经机械钉住「真表 ≡ 内置副本」，
    // 所以这里用 `HeroSandbox`（内置副本）装配，等于间接验证了 characters.xlsx 那一行。
    // ==================================================================

    [TestClass]
    public sealed class DashLoadoutRegressionTests
    {
        private const float Dt = 1f / 60f;

        /// <summary>
        /// 真表里**每一个** `Kind=dash` 的玩家角色，经真实装配后都必须冲得起来、并且真的产生位移。
        /// <para>
        /// 角色清单**从数据里扫**而不是在测试里写死 5 个名字：写死就等于把「谁有冲刺」
        /// 抄成第二份真源 —— 以后新增一个有冲刺的变体，这个用例覆盖不到它，盲区原样保留。
        /// </para>
        /// <para>
        /// <b>判据是「那一行技能数据的 Kind」，不是「Dash 槽里对象的类型」</b>：
        /// 数据层的 <c>SkillLoadout</c> 里装的是 <c>DataSkill</c> 占位（数据层不许引用
        /// <c>Game.Skill</c>，见 <c>DataSkill</c> 的类注释），真正的 <c>DashSkill</c> 要由宿主
        /// <c>ISkillFactory</c> 按 Kind 现造。所以按类型扫会得到「0 个角色有冲刺」这种假结论
        /// （本轮实测踩到过）。<c>ContentSkillSet.SkillRowOf(包, 槽号).Kind</c> 才是唯一真源。
        /// </para>
        /// <para>
        /// <b>为什么断言的是"位移 &gt; 0"而不是"CanCast 为 true"</b>：只查 CanCast 会漏掉
        /// "能施放但 DashSystem 没接上"这类断链（两者是不同环节）。位移是整个链路唯一的、
        /// 玩家能看见的产出，所以它才是这一行的最终判据；CanCast 顺带断言，让失败信息能区分
        /// 「门控就没过」和「过了但没动」。
        /// </para>
        /// </summary>
        [TestMethod]
        public void EveryDashCharacter_ReallyDashes_AndMoves()
        {
            var dashChars = new List<(string CharId, string KitId, string BasePack)>();

            var content = new CharacterContentSet().BuildBuiltinV1();
            for (int i = 0; i < content.Definitions.Count; i++)
            {
                ActorDefinition? def = content.Definitions.Get(i);
                if (def is null || def.Control != ControlScheme.PlayerInput)
                {
                    // 只扫玩家输入角色：AI 怪物的冲刺该由 AI 意图驱动，不属本用例判据。
                    continue;
                }

                CharacterSkillSpec? dashRowOrNull = content.SkillRowOf(
                    def.SkillLoadoutId, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Dash));
                if (dashRowOrNull is not CharacterSkillSpec dashRow
                    || dashRow.Kind != CharacterSkillSpec.KindDash)
                {
                    continue;
                }

                dashChars.Add((def.Id, def.SkillLoadoutId, def.StatPackageIds.Base));
            }

            Assert.IsTrue(dashChars.Count >= 5, string.Concat(
                "应当至少扫出 5 个 Kind=dash 的玩家角色（player_hero + chosen_hero + 5 个 test_hero 变体现为 7），",
                "实际只有 ", dashChars.Count.ToString(), " 个 —— 若确实删减了角色，请同步改这里的最小值"));

            foreach ((string charId, string kitId, string basePack) in dashChars)
            {
                AssertOneCharacterDashes(charId, kitId, basePack);
            }
        }

        /// <summary>对单个角色跑完整链路：真实装配 → 数值包 → 真实 DashSkill → Cast → 命令落地 → 固定步长 → 位移。</summary>
        private static void AssertOneCharacterDashes(string charId, string kitId, string basePack)
        {
            string where = string.Concat("角色「", charId, "」（技能包 ", kitId, "，数值包 ", basePack, "）");

            using var box = new HeroSandbox();
            Entity hero = box.SpawnHero(charId, Vector3.Zero);
            IReadOnlyStatView stats = box.Views[hero];

            // ── ① 数据层：这两项必须存在且 > 0。
            //    它们读成 0 时 DashSkill 的 CanCast 恒 false，而 0 又恰好等于"未配置"的回退值（红线 15）。
            float duration = stats.Get(StatId.DashDuration);
            float speedMul = stats.Get(StatId.DashSpeedMul);
            Assert.IsTrue(duration > 0f, string.Concat(where,
                " 的 DashDuration = ", duration.ToString("F4"),
                "（<= 0）—— 冲刺时长读成 0 会让 DashSkill.CanCast 恒返回 false，按 Shift 永远没反应。",
                "请在 characters.xlsx/StatPacks 给该数值包补 DashDuration > 0"));
            Assert.IsTrue(speedMul > 0f, string.Concat(where,
                " 的 DashSpeedMul = ", speedMul.ToString("F4"),
                "（<= 0）—— 缺这一行会退化成不加速的「原地蹭」，请补 DashSpeedMul > 0"));

            // ── ② 装配层：这条技能真的被装进 Dash 槽，且是 DashSkill 而不是 NullSkill 占位。
            ISkill? dashRow = box.Content.Loadouts.Find(kitId)!.Get(SkillSlot.Dash);
            Assert.IsNotNull(dashRow, string.Concat(where, " 的 Dash 槽是空的 —— 按 Shift 无处可派发"));
            var skill = new DashSkill(dashRow!.Id, dashRow.CooldownSeconds, dashRow.ManaCost);

            var sink = new DashRecordingSink { ApplyTo = box.World };
            var views = new Dictionary<int, IReadOnlyStatView> { [hero.Index] = stats };
            var sideCtx = new DashTestContext(sink, new Game.Core.Randomness.DeterministicRandom(11), box.World, views);

            var castCtx = new SkillContext(
                casterActorId: hero.Index,
                casterEntity: hero,
                casterTeam: TeamId.Player,
                casterKind: ActorKind.Player,
                slot: SkillSlot.Dash,
                aimDirection: Vector3.UnitX,
                aimPoint: new Vector3(10f, 0f, 0f),
                origin: box.World.Get<Transform3>(hero).Position,
                cooldownRemaining: 0f,
                manaCurrent: stats.Get(StatId.ManaMax),
                world: sideCtx);

            // ── ③ 门控层：这是「按了没反应」的直接判据。
            Assert.IsTrue(skill.CanCast(in castCtx), string.Concat(where,
                " 的 DashSkill.CanCast 返回 false —— 冷却已就绪、法力是满的，",
                "那只能是数值包缺 DashDuration/DashSpeedMul（或它们 <= 0）。"));

            Assert.IsTrue(skill.Cast(in castCtx).Success,
                string.Concat(where, " 的 DashSkill.Cast 失败 —— Cast 会自己再问一次 CanCast，两者不该不一致"));
            Assert.AreEqual(1, sink.Added.Count, string.Concat(where, " 施放后应当恰好排出一条挂 DashState 的命令"));
            Assert.IsTrue(box.World.TryGet<DashState>(hero, out DashState state),
                string.Concat(where, " 的命令落地后实体身上必须有 DashState"));

            // ── ④ 位移层：系统跑满冲刺窗口，角色必须真的移动了。
            Vector3 start = box.World.Get<Transform3>(hero).Position;

            // 真实装配顺序：MoveAim 写 Velocity（无输入时写 0）→ Movement 积分位置 → Dash 最后注册。
            // 没有 [UpdateBefore(MovementSystem)] 时，Dash 写的冲刺速度永远晚一步被积分，
            // 且下一帧被 MoveAim 覆盖 —— 位移恒为 0。修复后由特性把它排到 MoveAim 之后、Movement 之前。
            var moveAim = new MoveAimSystem(box.Stats, box.Stats);
            var move = new MovementSystem();
            var dash = new DashSystem();
            box.Pipeline.Add(moveAim, 0);
            box.Pipeline.Add(move, 1);
            box.Pipeline.Add(dash, 2);
            box.Pipeline.Build();

            int frames = (int)MathF.Ceiling(state.Duration / Dt) + 4;
            for (int i = 0; i < frames; i++)
            {
                box.Pipeline.Execute(Dt);
            }

            float moved = Vector3.Distance(start, box.World.Get<Transform3>(hero).Position);
            Assert.IsTrue(moved > 0f, string.Concat(where,
                " 冲刺期间的位移是 0 —— 整个链路（数据 → CanCast → DashSkill → DashState → DashSystem）",
                "有一环没接上。这正是 t12 修的那个静默失效：四道门全绿，玩家按 Shift 却纹丝不动。"));

            // 位移量级：MoveSpeed × DashSpeedMul × DashDuration，离散积分允许 ±30%。
            float expected = stats.Get(StatId.MoveSpeed) * speedMul * duration;
            Assert.IsTrue(moved > expected * 0.70f && moved < expected * 1.30f,
                string.Concat(where, " 位移 ", moved.ToString("F2"), "m 应当接近理论值 ",
                    expected.ToString("F2"), "m（MoveSpeed × DashSpeedMul × DashDuration）"));

            Assert.IsFalse(box.World.TryGet<DashState>(hero, out _),
                string.Concat(where, " 跑完冲刺窗口后 DashState 必须自然消失（否则会永远被顶在冲刺速度上）"));
        }

        /// <summary>
        /// 表侧的「谁声明了 dash」必须等于运行期的「谁能冲」—— 防止数据与装配漂移。
        /// <para>
        /// 真表侧读 <c>characters.xlsx/SkillLoads</c> 的 Kind 列（**直接读 xlsx**，不经内置副本），
        /// 运行期侧看 <c>SkillLoadout</c> 的 Dash 槽装上的是不是工厂造的 <see cref="DashSkill"/>。
        /// 两者不一致 = 有人在表里写了 dash 但没接上工厂，或反之 —— 两种都是"按了没反应"。
        /// </para>
        /// </summary>
        [TestMethod]
        public void TableSaysDash_EqualsRuntimeHasRealDashSkill()
        {
            List<Dictionary<string, string>> rows = XlsxRows.Read("SkillLoads");
            Assert.IsTrue(rows.Count > 0, "characters.xlsx/SkillLoads 应有数据行");

            var factory = new ContentSkillFactory(BiuBiuOrigin.Tests.Combat.StubWeaponContracts.WithRealContent());
            int dashRows = 0;
            int checkedRows = 0;

            foreach (Dictionary<string, string> row in rows)
            {
                string loadoutId = XlsxRows.Cell(row, "LoadoutId");
                string kind = XlsxRows.Cell(row, "Kind");
                string slotText = XlsxRows.Cell(row, "Slot");
                string where = string.Concat("characters.xlsx/SkillLoads 的包「", loadoutId, "」槽 ", slotText);

                if (kind != ContentSkillFactory.KindDash)
                {
                    continue;
                }

                dashRows++;
                Assert.AreEqual("Dash", slotText, string.Concat(where,
                    " 的 Kind 是 dash，但它并不在 Dash 槽 —— 数据层说这是冲刺，装配层却会把它装到别的槽"));

                SkillLoadout? fromXlsx = CharacterXlsxBinder.Build(CharacterXlsxParityTests.XlsxPathForTests)
                    .Loadouts.Find(loadoutId);
                Assert.IsNotNull(fromXlsx, string.Concat(where, " 真表解析后找不到该技能包"));

                ISkill? fromTable = fromXlsx!.Get(SkillSlot.Dash);
                Assert.IsNotNull(fromTable, string.Concat(where, " 真表解析出的技能包里 Dash 槽为空 —— binder 漏了这行"));

                // 表里写 dash + 工厂认 dash ⇒ 装配出来的必须是真 DashSkill，不能是 NullSkill 占位。
                ISkill built = factory.Create(fromTable!.Id, kind, fromTable.DefId,
                    fromTable.CooldownSeconds, fromTable.ManaCost, SkillSlot.Dash);
                Assert.IsInstanceOfType(built, typeof(DashSkill), string.Concat(where,
                    " 表里 Kind=dash，工厂却造出了 ", built.GetType().Name, " —— 说明工厂的 dash 分支断了"));
                checkedRows++;
            }

            // 真表里 Kind=dash 的行数不小于 5（player_kit + 5 个变体 + chosen_kit 现为 7）。
            // 写死下限而不是精确值：允许将来删角色，但不允许"冲刺整体消失"。
            Assert.IsTrue(dashRows >= 5, string.Concat(
                "characters.xlsx/SkillLoads 里 Kind=dash 的行只有 ", dashRows.ToString(),
                " 行（应 >= 5）—— 冲刺技能是否被整体删掉了？"));
            Assert.AreEqual(dashRows, checkedRows);
        }
    }
}

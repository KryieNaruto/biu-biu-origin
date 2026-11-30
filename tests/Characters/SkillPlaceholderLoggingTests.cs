using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Skills;
using Game.Data;
using Game.Host.Composition;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    /// <summary>
    /// <see cref="ContentSkillSet"/>「两种跳过」的分野回归。
    /// <para>
    /// 线上曾经打出这条日志：<c>技能包 test_hero_kit 跳过了 3 行（槽位非法）：1201,1304,1401</c>。
    /// 那三行的 <c>Slot</c> 列写的是 WeaponSwap / Signature / Interact，<b>槽位完全合法</b>；
    /// 它们被"跳过"的真实原因是 <c>kind = data</c> 还没实现，只是<b>占位</b>。
    /// </para>
    /// <para>
    /// 这条日志的害处不是"不精确"，而是<b>指错方向</b>：它把人往"去改表里的槽位号"引，
    /// 而真因是"Q/R/F 三个技能还没做"。所以本组用例钉住两个口子必须分开报。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class SkillPlaceholderLoggingTests
    {
        /// <summary>一个只认 <c>fire_projectile</c> 的探针工厂：其余 kind 一律变成空技能。</summary>
        private sealed class ProbeFactory : ISkillFactory
        {
            public ISkill Create(
                int skillId,
                string kind,
                string projectileId,
                float cooldownSeconds,
                float manaCost,
                SkillSlot slot,
                string weaponId = "")
            {
                if (string.Equals(kind, CharacterSkillSpec.KindFireProjectile, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(kind, CharacterSkillSpec.KindDash, StringComparison.OrdinalIgnoreCase))
                {
                    // 需要一个"真技能"占位：用技能层现成的 DataSkill（有冷却/法力，非空实现）。
                    return new DataSkill(skillId, "skill_" + skillId.ToString(), slot, cooldownSeconds, manaCost);
                }
                return new NullSkill(skillId, projectileId, cooldownSeconds, manaCost, slot);
            }
        }

        /// <summary>
        /// 合法的五槽 + 一种未实现的 kind：**槽位一项都不能被报成"非法"**，
        /// 但占位槽位号必须一个不落地报出来（3/4/5 —— 正是线上那三行）。
        /// </summary>
        [TestMethod]
        public void UnimplementedKind_IsReportedAsPlaceholder_NotAsBadSlot()
        {
            var rows = new List<CharacterSkillSpec>
            {
                Row(1001, CharacterSkillSpec.KindFireProjectile, slot: 1),
                Row(1101, CharacterSkillSpec.KindFireProjectile, slot: 2),
                Row(1201, CharacterSkillSpec.KindData, slot: 3),
                Row(1304, CharacterSkillSpec.KindData, slot: 4),
                Row(1401, CharacterSkillSpec.KindData, slot: 5),
            };

            var set = new ContentSkillSet(new ProbeFactory());
            SkillLoadout? loadout = set.BuildWithReport("probe_kit", rows, out List<int> badSlots,
                out List<int> placeholders);

            Assert.IsNotNull(loadout, "五槽都合法，技能包不该建不出来。");

            CollectionAssert.AreEqual(
                Array.Empty<int>(), badSlots,
                "槽位 1..5 完全合法，却被报成「槽位非法」—— 这正是线上那条指错方向的日志。");

            CollectionAssert.AreEqual(
                new[] { 3, 4, 5 }, placeholders,
                "kind=data 的三行必须被报成占位（槽位 3/4/5），否则「Q/R/F 还没实现」这件事不可见。");
        }

        /// <summary>槽位号真的越界时，仍然必须走"非法"这条口子（不能因为修日志就把它吞掉）。</summary>
        [TestMethod]
        public void OutOfRangeSlot_IsStillReportedAsBadSlot()
        {
            var rows = new List<CharacterSkillSpec>
            {
                Row(1101, CharacterSkillSpec.KindFireProjectile, slot: 2),
                Row(1999, CharacterSkillSpec.KindFireProjectile, slot: 9),
            };

            var set = new ContentSkillSet(new ProbeFactory());
            set.BuildWithReport("probe_kit", rows, out List<int> badSlots, out List<int> placeholders);

            CollectionAssert.AreEqual(new[] { 1999 }, badSlots, "槽位 9 越界，必须被报成非法（按技能 id 记）。");
            CollectionAssert.AreEqual(Array.Empty<int>(), placeholders, "越界的行压根没进技能包，不该算占位。");
        }

        /// <summary>
        /// 旧入口 <see cref="ContentSkillSet.Build"/> 只把"槽位非法"回传 —— 占位行不再混进同一个列表。
        /// </summary>
        [TestMethod]
        public void LegacyBuild_NoLongerMixesPlaceholdersInto_Skipped()
        {
            var rows = new List<CharacterSkillSpec>
            {
                Row(1101, CharacterSkillSpec.KindFireProjectile, slot: 2),
                Row(1201, CharacterSkillSpec.KindData, slot: 3),
            };

            var set = new ContentSkillSet(new ProbeFactory());
            SkillLoadout? loadout = set.Build("probe_kit", rows, out List<int> skipped);

            Assert.IsNotNull(loadout);
            CollectionAssert.AreEqual(
                Array.Empty<int>(), skipped,
                "Build 的 skipped 现在只表示「行没能进技能包」；占位行进了包，不应出现在这里。");
        }

        [TestMethod]
        public void NullSkill_OnCooldown_IsRejected()
        {
            var skill = new NullSkill(1201, string.Empty, 2f, 0f, SkillSlot.WeaponSwap);

            var ready = new SkillContext(1, TeamId.Player, ActorKind.Player, SkillSlot.WeaponSwap,
                System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero,
                0f, 100f, null!);
            Assert.IsTrue(skill.CanCast(in ready), "冷却就绪时占位技能应可施放（用于 HUD 倒计时）");

            var cooling = new SkillContext(1, TeamId.Player, ActorKind.Player, SkillSlot.WeaponSwap,
                System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero,
                1.5f, 100f, null!);
            Assert.IsFalse(skill.CanCast(in cooling), "冷却中占位技能必须被拦住（否则 R 会重置倒计时）");
        }

        private static CharacterSkillSpec Row(int skillId, string kind, int slot) =>
            new(skillId, kind, WeaponId: string.Empty, ProjectileId: string.Empty,
                CooldownSeconds: 0f, ManaCost: 0f, Slot: slot);
    }
}

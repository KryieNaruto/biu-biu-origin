using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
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
    /// <summary>
    /// 「最基础的一套测试组件」验收组：把三条内容链钉成可回归的形状。
    /// <para>
    /// <b>本组要证明什么</b>：每一类角色/物件都有<u>默认</u>的一套东西，且这条链真的通到实现类：
    /// </para>
    /// <list type="number">
    /// <item><b>人物</b> → 默认技能（含冲刺/开火/切武器/独有/交互五槽）+ 默认武器；</item>
    /// <item><b>怪物</b> → 默认技能 + 默认武器（近战怪可以没有子弹，但必须有武器行）；</item>
    /// <item><b>武器</b> → 默认子弹（远程武器必须有，近战武器必须<u>显式</u>为空）。</item>
    /// </list>
    /// <para>
    /// <b>为什么必须写成测试而不是靠人看表</b>：怪物一度整包都是 <c>Kind=data</c> 占位，
    /// 宿主工厂把它实例化成 <c>NullSkill</c> —— 冷却正常走完、技能"放出来了"、却一颗子弹都不出。
    /// 这种失效<u>不报错、不掉帧、不崩溃</u>，编译与架构守卫都发现不了，只能靠用例钉住。
    /// </para>
    /// </summary>
    [TestClass]
    public class MonsterArsenalTests
    {
        /// <summary>每个用例各自构建一份内容集（BuildBuiltinV1 不许重复构建，所以不能共享实例）。</summary>
        private static CharacterContentSet NewContent() => new CharacterContentSet().BuildBuiltinV1();

        /// <summary>所有"敌人"定义 id（怪物 + 精英）。加一只怪只需在这里补一行。</summary>
        private static readonly string[] EnemyIds =
        {
            "goblin_grunt", "goblin_archer", "ogre_brute", "slime_401", "slime_403",
        };

        /// <summary>所有"玩家可操控"定义 id。</summary>
        private static readonly string[] PlayerIds =
        {
            "player_hero", "chosen_hero",
        };

        // ─────────────────────────────────────────────────────────────
        // ① 内容质量总闸：内置副本自身零警告
        // ─────────────────────────────────────────────────────────────

        [TestMethod]
        public void BuiltinContent_HasZeroWarnings()
        {
            CharacterContentSet content = NewContent();

            // 警告是"内容能跑但已经埋雷"的信号（如武器 id 兼作子弹外观 id）。
            // 作为总闸，任何一条新增警告都应当让人停下来看一眼，而不是淹在日志里。
            Assert.AreEqual(0, content.Warnings.Count,
                "内置内容不应产生警告，实际：" + string.Join(" | ", content.Warnings));
        }

        // ─────────────────────────────────────────────────────────────
        // ② 怪物链：默认技能 + 默认武器（+ 远程怪有子弹）
        // ─────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("goblin_grunt", false)]
        [DataRow("goblin_archer", true)]
        [DataRow("ogre_brute", false)]
        public void EveryEnemy_HasRealPrimaryAttackSkill_NotDataPlaceholder(
            string definitionId, bool expectsProjectile)
        {
            CharacterContentSet content = NewContent();
            ActorDefinition def = content.Definitions.Find(definitionId)!;
            Assert.IsNotNull(def, $"找不到敌人定义 '{definitionId}'");

            // 左键槽的技能行必须是真开火，而不是 KindData 占位。
            CharacterSkillSpec? row = content.SkillRowOf(def.SkillLoadoutId,
                CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));

            Assert.IsTrue(row.HasValue,
                $"'{definitionId}' 的技能包 '{def.SkillLoadoutId}' 必须有左键技能行");
            Assert.AreEqual(CharacterSkillSpec.KindFireProjectile, row!.Value.Kind,
                $"'{definitionId}' 的左键必须是 kind=fire_projectile，否则宿主会实例化成 NullSkill（永不开火）");
            Assert.IsFalse(string.IsNullOrEmpty(row.Value.WeaponId),
                $"'{definitionId}' 的左键技能必须指明 WeaponId（查伤害/弹速/射程）");

            // 子弹：远程怪必须有，近战怪必须显式为空（不是漏配）。
            if (expectsProjectile)
            {
                Assert.IsFalse(string.IsNullOrEmpty(row.Value.ProjectileId),
                    $"'{definitionId}' 是远程怪，必须有 ProjectileId");
            }
            else
            {
                Assert.IsTrue(string.IsNullOrEmpty(row.Value.ProjectileId),
                    $"'{definitionId}' 是近战怪，ProjectileId 应当为空（近战不发射抛射物）");
            }
        }

        [TestMethod]
        [DataRow("goblin_grunt")]
        [DataRow("goblin_archer")]
        [DataRow("ogre_brute")]
        public void EveryEnemy_CanResolveWeaponStats(string definitionId)
        {
            CharacterContentSet content = NewContent();

            // 怪物没有 VariantAssembly 行，但必须仍能查到武器行 —— 否则装配时
            // WeaponStats 为零，射击技能的 CanCast 直接失败，表现同样是"永不开火"。
            CharacterWeaponSpec? weapon = content.WeaponOfActor(definitionId);

            Assert.IsNotNull(weapon, $"'{definitionId}' 必须能解析出武器行（WeaponOfActor 返回 null）");
            Assert.IsTrue(weapon!.Damage > 0f, $"'{definitionId}' 的武器伤害必须为正");
            Assert.IsTrue(weapon.ShotCooldown > 0f, $"'{definitionId}' 的武器射击间隔必须为正（0 会导致每帧开火）");
            Assert.IsTrue(weapon.RangeMeters > 0f, $"'{definitionId}' 的武器射程必须为正");
        }

        [TestMethod]
        public void EnemyAndPlayer_ShareTheSameWeaponResolutionPath()
        {
            CharacterContentSet content = NewContent();

            // 人物走装配清单、怪物走显式登记表，但对外是同一个 WeaponOfActor 入口。
            // 这条断言保护的是"宿主不必为两类角色写两套分支"这个可扩展性约束（规则7）。
            foreach (string id in PlayerIds)
            {
                Assert.IsNotNull(content.WeaponOfActor(id), $"玩家 '{id}' 也必须能解析出武器行");
            }
            foreach (string id in EnemyIds)
            {
                Assert.IsNotNull(content.WeaponOfActor(id), $"敌人 '{id}' 也必须能解析出武器行");
            }

            // 不存在的 id 必须安静地返回 null，而不是抛。
            Assert.IsNull(content.WeaponOfActor("no_such_actor"));
            Assert.IsNull(content.WeaponOfActor(string.Empty));
        }

        // ─────────────────────────────────────────────────────────────
        // ③ 武器 → 子弹链：远程武器有子弹，近战武器显式为空
        // ─────────────────────────────────────────────────────────────

        [TestMethod]
        public void EveryWeapon_EitherHasProjectileOrIsExplicitlyMelee()
        {
            CharacterContentSet content = NewContent();

            // 判据只有两条，缺一不可：有子弹（远程）或 明确是近战武器（bulletSpeed=0）。
            // "既没有子弹、也不是近战"= 漏配，正是这个用例要拦住的形状。
            foreach (string id in PlayerIds)
            {
                AssertWeaponChainIsComplete(content, id);
            }
            foreach (string id in EnemyIds)
            {
                AssertWeaponChainIsComplete(content, id);
            }
        }

        private static void AssertWeaponChainIsComplete(CharacterContentSet content, string definitionId)
        {
            CharacterWeaponSpec weapon = content.WeaponOfActor(definitionId)!;
            ActorDefinition def = content.Definitions.Find(definitionId)!;
            CharacterSkillSpec? row = content.SkillRowOf(def.SkillLoadoutId,
                CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));
            Assert.IsTrue(row.HasValue, $"'{definitionId}' 缺左键技能行");

            bool isMelee = weapon.BulletSpeed <= 0f;
            bool hasProjectile = !string.IsNullOrEmpty(row!.Value.ProjectileId);

            Assert.IsTrue(isMelee || hasProjectile,
                $"'{definitionId}' 的武器既不是近战（bulletSpeed={weapon.BulletSpeed}）"
                + $"也没有子弹 —— 这是漏配，会让它冷却走完却不出弹");

            if (isMelee)
            {
                Assert.IsFalse(hasProjectile,
                    $"'{definitionId}' 是近战武器（bulletSpeed=0），不应同时挂 ProjectileId='{row.Value.ProjectileId}'");
            }

            // 武器 id 与子弹 id 必须不同：两者语义不同（查数值 vs 查外观），
            // 兼用会在抛射物表独立时对不上（曾有事故）。
            Assert.IsFalse(row.Value.SuspectsWeaponProjectileConflated,
                $"'{definitionId}' 的 WeaponId 与 ProjectileId 均为 '{row.Value.WeaponId}'，不应兼用");
        }

        [TestMethod]
        public void AllWeapons_HaveDistinctIds()
        {
            CharacterContentSet content = NewContent();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var seenNumericIds = new HashSet<int>();

            foreach (string id in PlayerIds)
            {
                Register(content, id, seenIds, seenNumericIds);
            }
            foreach (string id in EnemyIds)
            {
                Register(content, id, seenIds, seenNumericIds);
            }

            static void Register(CharacterContentSet content, string id,
                HashSet<string> seenIds, HashSet<int> seenNumericIds)
            {
                CharacterWeaponSpec weapon = content.WeaponOfActor(id)!;
                // 武器 id 唯一：查表主键重复会让"我改的是这把枪"变成改错另一把。
                Assert.IsTrue(seenIds.Add(weapon.Id), $"武器 id '{weapon.Id}' 被多个角色共用（主键必须唯一）");
                // 数值 id 也唯一：WeaponStats.WeaponId 是运行期标识，撞号会让伤害归属错乱。
                Assert.IsTrue(seenNumericIds.Add(weapon.WeaponId),
                    $"武器数值 id {weapon.WeaponId}（'{weapon.Id}'）重复");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // ④ 人物链：五槽齐全（现状已 OK，这里补一条回归钉）
        // ─────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("player_hero")]
        [DataRow("chosen_hero")]
        public void EveryPlayer_HasAllFiveFixedSlots(string definitionId)
        {
            CharacterContentSet content = NewContent();
            ActorDefinition def = content.Definitions.Find(definitionId)!;

            SkillSlot[] slots =
            {
                SkillSlot.Dash, SkillSlot.PrimaryAttack, SkillSlot.WeaponSwap,
                SkillSlot.Signature, SkillSlot.Interact,
            };

            for (int i = 0; i < slots.Length; i++)
            {
                int slotNumber = CharacterSkillSpecs.ToSlotNumber(slots[i]);
                Assert.IsTrue(content.SkillRowOf(def.SkillLoadoutId, slotNumber).HasValue,
                    $"'{definitionId}' 的 {slots[i]} 槽必须配了技能（五固定槽不得留空）");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // ⑤ 端到端：内容集 → 宿主工厂 → 真技能实例
        // ─────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("player_hero")]
        [DataRow("chosen_hero")]
        [DataRow("goblin_archer")]
        public void PrimaryAttack_InstantiatesRealFireProjectileSkill_NotNullSkill(string definitionId)
        {
            CharacterContentSet content = NewContent();
            ActorDefinition def = content.Definitions.Find(definitionId)!;

            // 走宿主的真实组合根：数据行 kind → 技能实现类。这一步是"数据能与实现接上"的唯一证据。
            var rows = new List<CharacterSkillSpec>(CharacterSkillSpecs.SlotCount);
            for (int slotNumber = CharacterSkillSpecs.MinSlotNumber;
                 slotNumber <= CharacterSkillSpecs.MaxSlotNumber;
                 slotNumber++)
            {
                CharacterSkillSpec? spec = content.SkillRowOf(def.SkillLoadoutId, slotNumber);
                if (spec.HasValue)
                {
                    rows.Add(spec.Value);
                }
            }

            var set = new ContentSkillSet(new Game.Host.Composition.ContentSkillFactory(BiuBiuOrigin.Tests.Combat.StubWeaponContracts.WithRealContent()));
            SkillLoadout? loadout = set.Build(def.SkillLoadoutId, rows, out _);

            Assert.IsNotNull(loadout, $"'{definitionId}' 的技能包必须能实例化");
            Assert.IsInstanceOfType<FireProjectileSkill>(loadout!.Get(SkillSlot.PrimaryAttack),
                $"'{definitionId}' 的左键必须是 FireProjectileSkill —— 若这里是 NullSkill，"
                + "说明数据行的 kind 没接上实现，游戏里表现为永不出弹");
        }

        [TestMethod]
        public void MeleeEnemies_StillInstantiateFireProjectileSkill_ButCarryNoProjectileId()
        {
            CharacterContentSet content = NewContent();

            // 近战怪的技能实现类与远程怪相同（都是 FireProjectileSkill），
            // 差别只在 ProjectileId 为空 —— "近战"是数据属性，不是另一种技能类。
            // 这样以后给短棍加"命中溅射"时，改的是子弹行为而不是技能类。
            foreach (string id in new[] { "goblin_grunt", "ogre_brute" })
            {
                ActorDefinition def = content.Definitions.Find(id)!;
                CharacterSkillSpec row = content.SkillRowOf(def.SkillLoadoutId,
                    CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack))!.Value;

                Assert.AreEqual(CharacterSkillSpec.KindFireProjectile, row.Kind,
                    $"'{id}' 仍是 fire_projectile 类技能（近战只是不发射抛射物）");
                Assert.IsTrue(string.IsNullOrEmpty(row.ProjectileId), $"'{id}' 不应挂 ProjectileId");
            }
        }

        // ─────────────────────────────────────────────────────────────
        // ⑥ 基础场景测试：英雄与怪物在同一世界里各自装配、各自拿枪
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// 基础场景：一个英雄 + 一只哥布林弓手同场生成，验证"两类角色走同一条装配路径"。
        /// <para>
        /// 这是<b>最小可运行场景</b>：不需要渲染、不需要输入、不需要碰撞，
        /// 只证明"数据 → 装配 → 实体带枪"这条主干的每一环都在位。
        /// 真正的交战（子弹命中扣血）属于玩法系统，另行验收。
        /// </para>
        /// </summary>
        [TestMethod]
                public void BasicScene_HeroAndMonsterBothSpawnWithWeapons()
        {
            CharacterContentSet content = NewContent();

            var world = new World();
            var pipeline = new SystemPipeline(world);
            var queue = new ActorSpawnQueue();

            // 注入武器来源：这是"按左键能出弹"的前提，漏注入时装配不崩但会记缺口。
            // 这里复用 HeroIntegrationTests 里那份"按定义槽位 → 武器行 → WeaponStats"的测试实现，
            // 它逐字段抄数据行而不是塞常数（否则断言 Damage > 0 只是在测自己）。
            var weapons = new HeroIntegrationTests.ContentWeaponStatsSource(content);
            var assembly = new ActorAssemblySystem(
                content.Definitions, content.Loadouts, content.StatPacks,
                new RepositoryPackageSlotResolver(content.StatPacks), queue,
                intentSource: null, weapons: weapons, decor: null);
            pipeline.Add(assembly, 0);

            int heroSlot = content.Definitions.SlotOf("player_hero");
            int monsterSlot = content.Definitions.SlotOf("goblin_archer");
            Assert.IsTrue(heroSlot >= 0 && monsterSlot >= 0, "两个角色定义都必须已登记");

            queue.Enqueue(new ActorSpawnRequest(heroSlot, Vector3.Zero));
            queue.Enqueue(new ActorSpawnRequest(monsterSlot, new Vector3(6f, 0f, 0f)));
            pipeline.Execute(0f);
            // ★ 2026-11-11（ARCH §26.3）：装配走 CapabilityAssembler → World.Commands，
            //   实体要等帧末提交才落地（宿主的 FixedFramePipeline 每帧都做这一步）。
            world.Commands.Flush();

            Assert.AreEqual(2, assembly.Assembled, "英雄与怪物必须都装配出实体");
            Assert.AreEqual(0, assembly.WeaponSourceMissingCount,
                "装配时不应出现'漏注入武器来源'的缺口计数");

            // 逐个验证：实体存在、阵营正确、带枪、且枪的数值来自数据行。
            Entity hero = EntityOf(assembly, heroSlot);
            Entity monster = EntityOf(assembly, monsterSlot);

            Assert.IsTrue(world.TryGet(hero, out Team heroTeam), "英雄实体必须有 Team");
            Assert.IsTrue(world.TryGet(monster, out Team monsterTeam), "怪物实体必须有 Team");
            Assert.AreEqual(TeamId.Player, heroTeam.Value, "英雄必须属于玩家阵营");
            Assert.AreEqual(TeamId.Enemy, monsterTeam.Value, "怪物必须属于敌人阵营");

            // 2026-11-11（captain 裁定 b）：WeaponStats 已不再是运行期读取点，
            // 武器数值的唯一真源是 combat 契约。这里改钉两件事：
            //  ① 两边都拿到了开火所需的组件（WeaponState + MuzzleLaunch）；
            //  ② 两边的武器行都经 CombatWeaponId 指向了真实的 combat 行
            //     —— 两张武器表零重叠，没有这一列就是断链。
            Assert.IsTrue(world.TryGet(hero, out WeaponState heroWeapon), "英雄实体必须带 WeaponState（开火能力）");
            Assert.IsTrue(world.TryGet(monster, out WeaponState monsterWeapon), "怪物实体必须带 WeaponState（开火能力）");
            _ = heroWeapon;
            _ = monsterWeapon;
            Assert.IsTrue(world.Has<MuzzleLaunch>(hero), "英雄必须有 MuzzleLaunch（枪口参数）");
            Assert.IsTrue(world.Has<MuzzleLaunch>(monster), "怪物必须有 MuzzleLaunch（枪口参数）");

            CharacterWeaponSpec heroRow = content.WeaponOfActor("player_hero")!;
            CharacterWeaponSpec monsterRow = content.WeaponOfActor("goblin_archer")!;
            Assert.IsFalse(string.IsNullOrEmpty(heroRow.CombatWeaponId), "英雄武器行必须有 CombatWeaponId（否则断链）");
            Assert.IsFalse(string.IsNullOrEmpty(monsterRow.CombatWeaponId), "怪物武器行必须有 CombatWeaponId（否则断链）");

            BiuBiuOrigin.Tests.Combat.StubWeaponContracts contracts =
                BiuBiuOrigin.Tests.Combat.StubWeaponContracts.WithRealContentAndCharacterLinks(
                    content.BuildCombatWeaponIdMap());
            Assert.IsTrue(contracts.TryResolveByDefId(heroRow.Id, out Game.Core.Content.WeaponContract? heroContract),
                "英雄的武器行必须能经 CombatWeaponId 查到 combat 契约");
            Assert.IsTrue(contracts.TryResolveByDefId(monsterRow.Id, out Game.Core.Content.WeaponContract? monsterContract),
                "怪物的武器行必须能经 CombatWeaponId 查到 combat 契约");
            Assert.AreEqual(heroRow.CombatWeaponId, heroContract!.DefId, "英雄查到的契约必须正是关联列指向那行");
            Assert.AreEqual(monsterRow.CombatWeaponId, monsterContract!.DefId, "怪物查到的契约必须正是关联列指向那行");
        }

        private static Entity EntityOf(ActorAssemblySystem assembly, int definitionSlot)
        {
            // LastAssembled 与入队顺序一致；这里按定义槽位找回，避免依赖顺序假设。
            for (int i = 0; i < assembly.LastAssembled.Count; i++)
            {
                Entity e = assembly.LastAssembled[i];
                Assert.IsTrue(assembly.World.TryGet(e, out ActorIdentity identity),
                    "装配出的实体必须有 ActorIdentity");
                if (identity.DefinitionSlot == definitionSlot)
                {
                    return e;
                }
            }
            Assert.Fail($"没有找到定义槽位 {definitionSlot} 装配出的实体");
            return default;
        }
    }
}

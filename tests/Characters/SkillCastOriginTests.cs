using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Data;
using Game.Skill;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    /// <summary>
    /// 施放原点接缝（T16）：<c>SkillCastSystem</c> 交给技能的 <see cref="SkillContext.Origin"/>
    /// 必须是<b>施放者当前的位置</b>，而不是世界原点。
    /// <para>
    /// 为什么单独立一组：子弹一直打得出来，缺陷只在"从哪儿出膛"——旧实现把 origin 硬编码成
    /// <c>(0,0,0)</c>，在原点附近看不出来，大地图上就是「人站着不动、枪口在世界原点」的静默错误。
    /// 这类缺陷编译不报、日志干净、画面不崩，只有把 <c>ctx.Origin</c> 读出来断言才抓得住。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class SkillCastOriginTests
    {
        private const float Dt = 1f / 60f;

        [TestMethod]
        public void Cast_OriginIsCasterPosition_NotWorldOrigin()
        {
            using (HeroSandbox box = new HeroSandbox())
            {
                Entity hero = box.SpawnHero(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
                Vector3 casterPosition = new Vector3(12f, 0f, -7f);
                SetPosition(box, hero, casterPosition);

                AssembleCast(box, hero, out OriginProbeSkill probe);
                box.Pipeline.Execute(Dt);

                Assert.IsTrue(probe.HasOrigin, "前提：左键按下后技能必须被施放（否则原点无从谈起）");
                AssertVector(casterPosition, probe.LastOrigin, 1e-4f,
                    "施放原点必须等于施放者当前 Transform3.Position，而不是世界原点 (0,0,0)");
            }
        }

        [TestMethod]
        public void Cast_OriginFollowsCasterAfterMove()
        {
            using (HeroSandbox box = new HeroSandbox())
            {
                Entity hero = box.SpawnHero(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
                SetPosition(box, hero, new Vector3(12f, 0f, -7f));

                AssembleCast(box, hero, out OriginProbeSkill probe);
                box.Pipeline.Execute(Dt);
                AssertVector(new Vector3(12f, 0f, -7f), probe.LastOrigin, 1e-4f, "第一次施放的原点不对");

                // 挪到另一处再放一次：原点必须跟着施放者走，而不是被缓存/写死。
                Vector3 moved = new Vector3(-3f, 0f, 9f);
                SetPosition(box, hero, moved);
                box.Pipeline.Execute(Dt);

                Assert.AreEqual(2, probe.Casts, "第二次施放必须真的发生（冷却为 0，掩码保持按下）");
                AssertVector(moved, probe.LastOrigin, 1e-4f, "施放者移动后，施放原点必须跟随新位置");
            }
        }

        // ───────────────────────── 工具 ─────────────────────────

        /// <summary>装配一条「按住左键 → SkillCastSystem → 探针技能」的最小管线，并把技能包指向探针。</summary>
        private static void AssembleCast(HeroSandbox box, Entity hero, out OriginProbeSkill probe)
        {
            probe = new OriginProbeSkill();

            SkillLoadout kit = SkillLoadout.FromSkills("origin_probe_kit", new ISkill[] { probe });
            box.Content.Loadouts.Register(kit);
            int loadoutSlot = box.Content.Loadouts.SlotOf("origin_probe_kit");
            Assert.IsTrue(loadoutSlot >= 0, "前提：探针技能包必须注册进技能包仓库");

            box.World.Set(hero, new SkillState { LoadoutSlot = loadoutSlot, RequestedSlot = SkillSlot.None });

            var hold = new HoldPrimaryButtonSystem { PressedMask = InputIntent.MaskOf(SkillSlot.PrimaryAttack) };
            var cast = new SkillCastSystem(box.Content.Loadouts, new MinimalSkillContext(box.World));
            box.Pipeline.Add(hold, 0);
            box.Pipeline.Add(cast, 1);
            box.Pipeline.Build();
        }

        private static void SetPosition(HeroSandbox box, Entity hero, Vector3 position)
        {
            Transform3 transform = box.World.Get<Transform3>(hero);
            transform.Position = position;
            box.World.Set(hero, transform);
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, float tolerance, string message)
        {
            Assert.AreEqual(expected.X, actual.X, tolerance, message + "（X）");
            Assert.AreEqual(expected.Y, actual.Y, tolerance, message + "（Y）");
            Assert.AreEqual(expected.Z, actual.Z, tolerance, message + "（Z）");
        }

        /// <summary>每帧把「按下左键」写进意图（等价于玩家按住鼠标，走真实门控链路）。</summary>
        [UpdateInGroup(UpdateGroup.PreUpdate)]
        private sealed class HoldPrimaryButtonSystem : SystemBase
        {
            public uint PressedMask;
            public uint HeldMask;

            protected override void OnExecute(float deltaTime)
            {
                World.Query<ActorIntent>().ForEach((Span<ActorIntent> intents) =>
                {
                    for (int i = 0; i < intents.Length; i++)
                    {
                        intents[i].PressedMask = PressedMask;
                        intents[i].HeldMask = HeldMask;
                    }
                });
            }
        }

        /// <summary>
        /// 最小技能桩：只记录被施放时的 <see cref="SkillContext.Origin"/>。
        /// <para>刻意不实现任何命令副作用 —— 本用例要证的是「交点接得对不对」，不是「子弹长什么样」。</para>
        /// </summary>
        private sealed class OriginProbeSkill : ISkill
        {
            public Vector3 LastOrigin { get; private set; }
            public bool HasOrigin { get; private set; }
            public int Casts { get; private set; }

            public int Id => 4242;
            public string DefId => "origin_probe";
            public SkillSlot DefaultSlot => SkillSlot.PrimaryAttack;
            public float CooldownSeconds => 0f;
            public float ManaCost => 0f;

            public bool CanCast(in SkillContext ctx) => true;

            public SkillCastResult Cast(in SkillContext ctx)
            {
                LastOrigin = ctx.Origin;
                HasOrigin = true;
                Casts++;
                return SkillCastResult.Ok();
            }

            public void Tick(float deltaTime, in SkillContext ctx)
            {
                _ = deltaTime;
                _ = ctx;
            }
        }

        /// <summary>最小施放上下文：门控只要求它非 null；探针技能不碰命令/随机/数值。</summary>
        private sealed class MinimalSkillContext : ISkillContext
        {
            public MinimalSkillContext(World world) => Ecs = world;

            public ICommandSink Commands => null!;

            public World Ecs { get; }

            public IRandomProvider Random { get; } = new DeterministicRandom(1);

            public IReadOnlyStatView? StatsOf(int actorId) => null;

            public float DeltaTime => 0f;
        }
    }
}
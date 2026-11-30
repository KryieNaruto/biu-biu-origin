using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    /// <summary>
    /// <see cref="ManaRegenSystem"/> 的回归：法力按数值包 <see cref="StatId.ManaRegenPerSec"/> 回复，
    /// 并夹在 <see cref="Mana.Max"/>。
    /// <para>
    /// 为什么值得一条用例：法力此前只有"施放时被扣"这一条路径、没有任何回复方，
    /// 表里的 <c>ManaRegenPerSec</c> 就成了无人读取的死数据列（规则5 §3.4-C），
    /// 症状是"冲刺放十次后永久放不出技能"。本用例钉住「数据列被真正读取」这件事。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class ManaRegenSystemTests
    {
        private const float Dt = 1f / 60f;

        [TestMethod]
        public void ManaRegeneratesPerSecond_AndCapsAtMax()
        {
            using (HeroSandbox box = new HeroSandbox())
            {
                Entity hero = box.SpawnHero(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
                Mana mana = box.World.Get<Mana>(hero);
                float max = mana.Max;
                mana.Current = 10f;
                box.World.Set(hero, mana);

                float regen = box.Views[hero].Get(StatId.ManaRegenPerSec);
                Assert.IsTrue(regen > 0f, "测试人物的数值包必须配了 ManaRegenPerSec，否则本用例没有意义");

                var reader = new ActorStatReader(e => box.Views.TryGetValue(e, out Game.Core.Actors.IReadOnlyStatView? v) ? v : null);
                box.Pipeline.Add(new ManaRegenSystem(reader), 0);
                box.Pipeline.Build();

                box.Pipeline.Execute(Dt);
                Assert.AreEqual(10f + regen * Dt, box.World.Get<Mana>(hero).Current, 1e-3f,
                    "一帧回复量必须等于 ManaRegenPerSec × dt（来自数值包）");

                for (int i = 0; i < 1800; i++)
                {
                    box.Pipeline.Execute(Dt);
                }
                Assert.AreEqual(max, box.World.Get<Mana>(hero).Current, 1e-3f, "回复必须夹在 Mana.Max");
            }
        }
    }
}
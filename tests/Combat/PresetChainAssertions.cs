using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// 「预设行整链」的唯一断言体：内置镜像矩阵（PresetCombatChainTests）与
/// 生成物矩阵（PresetRowGeneratedTests）共用同一份判据，避免两份断言漂移。
/// </summary>
internal static class PresetChainAssertions
{
    /// <summary>单条链跑到首次命中允许的最大帧数（60fps 下约 2 秒；测量区间长度，不是玩法数值）。</summary>
    private const int FrameBudget = 120; // arch-ok: 用例预算（帧数），不是玩法数值

    /// <summary>测试靶的血量（足够大，避免多帧命中把血量打空导致扣血量失真；不是玩法数值）。</summary>
    private const float DummyHp = 1_000_000f; // arch-ok: 测试靶血量，不是玩法数值

    public static void AssertFullChain(CombatChainRig rig, string definitionId)
    {
        WeaponReading reading = CombatChainReadings.ReadWeapon(rig.Content, rig.Contracts, definitionId);
        Entity actor = rig.SpawnActor(definitionId, Vector3.Zero);

        if (reading.IsMelee)
        {
            rig.Aim(actor, Vector3.UnitZ);
            SkillCastResult meleeCast = rig.PullTrigger(actor);
            Assert.IsTrue(meleeCast.Success,
                $"'{definitionId}' 是近战角色：施放必须判成功（失败原因：{meleeCast.Failure}）");
            Assert.AreEqual(SkillCastFailure.WeaponIsMelee, meleeCast.Failure,
                $"'{definitionId}' 是近战角色：失败原因必须是显式的 WeaponIsMelee，而不是别的");
            Assert.AreEqual(0, rig.Projectiles().Count,
                $"'{definitionId}' 是近战角色：不得产出任何子弹（不是「产出一颗伤害为 0 的子弹」）");
            return;
        }

        // 让本用例成为纯粹的「数据链」测试，避免 AI 在同一帧重复扣扳机、干扰单发计量。
        // 做法：把 ActorIdentity.Control 临时改成 PlayerInput（ActorIntentSystem 会选 NullIntentSource，不再自动开火）。
        // AI 自己发现目标扣扳机那条链由 MonsterArmedFireChainTests 单独覆盖。
        if (rig.World.TryGet(actor, out ActorIdentity identity))
        {
            identity.Control = ControlScheme.PlayerInput;
            rig.World.Set(actor, identity);
        }

        // 靶子放在射程内、但离出生点足够远（避免第一帧就贴在枪口上）。
        float distance = Math.Clamp(reading.Range * 0.25f, 1f, 4f);
        TeamId actorTeam = rig.World.Get<Team>(actor).Value;
        TeamId targetTeam = actorTeam == TeamId.Player ? TeamId.Enemy : TeamId.Player;
        Entity dummy = rig.SpawnDummy(new Vector3(0f, 0f, distance), targetTeam, 0.5f, 1f, DummyHp);
        rig.Aim(actor, Vector3.UnitZ);

        SkillCastResult cast = rig.PullTrigger(actor);
        Assert.IsTrue(cast.Success,
            $"'{definitionId}' 扣扳机必须成功（失败原因：{cast.Failure}）");
        Assert.AreNotEqual(SkillCastFailure.WeaponIsMelee, cast.Failure,
            $"'{definitionId}' 有抛射物，不该走到近战分支");

        List<Entity> bullets = rig.Projectiles();
        int pellets = rig.World.Get<MuzzleLaunch>(actor).ProjectileCount;
        Assert.IsGreaterThan(0, pellets,
            $"'{definitionId}' 的枪口参数 ProjectileCount 必须 > 0（否则子弹永远打不出来）");
        Assert.AreEqual(pellets, bullets.Count,
            $"'{definitionId}' 一次开火产出的子弹数必须等于枪口参数 ProjectileCount");

        float firstBulletDamage = 0f;
        for (int i = 0; i < bullets.Count; i++)
        {
            Entity bullet = bullets[i];
            ProjectileMotion motion = rig.World.Get<ProjectileMotion>(bullet);
            Hurtbox box = rig.World.Get<Hurtbox>(bullet);
            DamageProfile profile = rig.World.Get<DamageProfile>(bullet);
            Assert.AreEqual(reading.Speed, motion.BaseSpeed, 1e-3f,
                $"'{definitionId}' 子弹弹速必须来自武器契约的 Speed");
            Assert.AreEqual(reading.Range, motion.RangeMeters, 1e-3f,
                $"'{definitionId}' 子弹射程必须来自武器契约的 Range");
            Assert.AreEqual(reading.Pierce, motion.PierceLeft,
                $"'{definitionId}' 子弹穿透配额必须来自武器契约的 Pierce");
            Assert.AreEqual(reading.HitRadius, box.Radius, 1e-3f,
                $"'{definitionId}' 子弹判定半径必须来自武器契约的 HitRadius");
            Assert.IsGreaterThanOrEqualTo(0f, profile.Amount,
                $"'{definitionId}' 子弹伤害快照不得为负");
            if (i == 0)
            {
                firstBulletDamage = profile.Amount;
            }
        }

        int frames = rig.RunUntilFirstHit(FrameBudget);
        Assert.IsGreaterThan(0, frames,
            $"'{definitionId}' 的子弹必须真的飞出去命中靶子（命中 0 次 = 伤害链断在这里）");

        Health after = rig.World.Get<Health>(dummy);
        float lost = DummyHp - after.Current;
        Assert.IsGreaterThanOrEqualTo(0f, lost,
            $"'{definitionId}' 靶子掉血不得为负（命中计数 > 0 而血量不变 = 结算没接上，这里会表现为 0）");
        if (pellets == 1)
        {
            Assert.AreEqual(firstBulletDamage, lost, 1e-3f,
                $"'{definitionId}' 单发命中的掉血量必须等于这一发子弹的伤害快照");
        }
    }
}
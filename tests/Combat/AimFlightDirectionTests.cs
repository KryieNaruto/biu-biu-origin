using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// 瞄准点高度保真：玩家射线命中点必须让弹道从枪口指向该三维点（可打空中目标），
/// 而 AI / 旧调用方（PointIsTarget = false）的行为保持不变。
/// </summary>
[TestClass]
public sealed class AimFlightDirectionTests
{
	private sealed class Rig : CombatChainRig
	{
	}

	/// <summary>瞄准点在枪口上方 → 子弹速度必须有向上的 Y 分量（能打空中目标）。</summary>
	[TestMethod]
	public void PointAboveMuzzle_ProducesUpwardVelocity()
	{
		using var rig = new Rig();
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
		float torsoY = rig.World.Get<Hurtbox>(hero).Height * 0.5f;

		AimTarget aim = rig.World.Get<AimTarget>(hero);
		aim.Point = new Vector3(0f, torsoY + 3f, 10f);
		aim.Direction = Vector3.UnitZ;
		aim.HasTarget = true;
		aim.PointIsTarget = true;
		rig.World.Set(hero, aim);

		Assert.IsTrue(rig.PullTrigger(hero).Success, "扳机必须能扣下去");
		Vector3 velocity = rig.World.Get<Velocity>(rig.Projectiles()[0]).Linear;
		Assert.IsGreaterThan(0.1f * velocity.Length(), velocity.Y,
			"瞄准点高出枪口 3 米时，子弹必须有明显的向上速度");
	}

	/// <summary>瞄准点与枪口等高 → 子弹必须水平飞（地面成群怪可被穿透）。</summary>
	[TestMethod]
	public void PointAtMuzzleHeight_ProducesFlatVelocity()
	{
		using var rig = new Rig();
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);
		float torsoY = rig.World.Get<Hurtbox>(hero).Height * 0.5f;

		AimTarget aim = rig.World.Get<AimTarget>(hero);
		aim.Point = new Vector3(0f, torsoY, 10f);
		aim.Direction = Vector3.UnitZ;
		aim.HasTarget = true;
		aim.PointIsTarget = true;
		rig.World.Set(hero, aim);

		Assert.IsTrue(rig.PullTrigger(hero).Success, "扳机必须能扣下去");
		Vector3 velocity = rig.World.Get<Velocity>(rig.Projectiles()[0]).Linear;
		Assert.IsLessThanOrEqualTo(0.02f * velocity.Length(), MathF.Abs(velocity.Y),
			"地面瞄准点必须让子弹基本水平飞（竖直分量接近 0）");
	}

	/// <summary>PointIsTarget = false（AI / 旧调用方）→ 无视 Point，仍按 Direction 飞。</summary>
	[TestMethod]
	public void DirectionOnly_IgnoresPoint()
	{
		using var rig = new Rig();
		Entity hero = rig.SpawnActor(CharacterContentSet.HeroDefaultVariantId, Vector3.Zero);

		AimTarget aim = rig.World.Get<AimTarget>(hero);
		aim.Point = new Vector3(0f, 50f, 10f);
		aim.Direction = Vector3.UnitZ;
		aim.HasTarget = true;
		aim.PointIsTarget = false;
		rig.World.Set(hero, aim);

		Assert.IsTrue(rig.PullTrigger(hero).Success, "扳机必须能扣下去");
		Vector3 velocity = rig.World.Get<Velocity>(rig.Projectiles()[0]).Linear;
		Assert.IsLessThanOrEqualTo(0.02f * velocity.Length(), MathF.Abs(velocity.Y),
			"PointIsTarget=false 时 Point 不参与弹道，子弹应沿 Direction 水平飞");
	}

	private sealed class FixedAimStats : IAimStatReader
	{
		private readonly float _range;
		public FixedAimStats(float range) => _range = range;
		public float TurnResponseSeconds(Entity entity, float fallback) => 0f;
		public float AimRangeMeters(Entity entity, float fallback) => _range;
	}

	/// <summary>瞄准系统必须保留 Point 的高度；Direction 只保留水平分量。</summary>
	[TestMethod]
	public void AimAtCursor_PreservesHeight_WhenClamping()
	{
		using var world = new World();
		var pipeline = new SystemPipeline(world);
		pipeline.Add(new AimAtCursorSystem(new FixedAimStats(5f)), 0);

		Entity entity = world.Create(
			new AimTarget
			{
				Point = new Vector3(0f, 10f, 40f),
				Direction = Vector3.UnitZ,
				HasTarget = true,
			},
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One });
		pipeline.Execute(1f / 60f);

		AimTarget aim = world.Get<AimTarget>(entity);
		Assert.AreEqual(5f, aim.Point.Length(), 1e-3f, "夹取后点距必须等于瞄程 5m");
		Assert.IsGreaterThan(1f, aim.Point.Y, "夹取必须保留高度，不能把空中瞄准点压平到地面");
		Assert.AreEqual(0f, aim.Direction.Y, 1e-4f, "Direction 只供角色偏航，必须是水平向量");
	}
}
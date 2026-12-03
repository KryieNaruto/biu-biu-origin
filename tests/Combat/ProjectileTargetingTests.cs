using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Combat;

/// <summary>
/// <b>弹道目标工具（<see cref="ProjectileTargeting"/>）的判据表</b>：目标「是否还能被锁定/攻击」
/// 与「提前量瞄准点」两条唯一入口。
/// <para>
/// <b>为什么单独测这两个纯函数</b>：它们是 Bounce / Homing 目标锁的公共判据 ——
/// 一旦某处手写 <c>alive &amp;&amp; !dead &amp;&amp; hostile</c>，两份判断迟早漂移。
/// 这里逐项钉住「None / 已销毁 / 无受击状态 / 无敌 / 尸体 / 同阵营 / 敌对」七种形状，
/// 并断言 World 版与列数据版两个重载结论一致（扫描器走的是列数据版）。
/// </para>
/// </summary>
[TestClass]
public sealed class ProjectileTargetingTests
{
	/// <summary>
	/// <see cref="ProjectileTargeting.IsValid(World, Entity, TeamId)"/> 的七种形状：
	/// None、已销毁、无 <see cref="IncomingDamage"/>、无敌、尸体、同阵营全部无效，只有活着的敌对目标有效。
	/// </summary>
	[TestMethod]
	public void IsValid_RejectsDeadInvulnerableAllyAndDestroyed()
	{
		using var world = new World();

		// ① None 句柄。
		Assert.IsFalse(ProjectileTargeting.IsValid(world, Entity.None, TeamId.Player),
			"Entity.None 不是有效目标（槽位号 -1 必须被拦下）");

		// ② 已销毁实体：句柄还在，但槽位已经释放。
		Entity destroyed = SpawnTarget(world, TeamId.Enemy);
		Assert.IsTrue(world.Destroy(destroyed), "布景：目标应能被成功销毁");
		Assert.IsFalse(ProjectileTargeting.IsValid(world, destroyed, TeamId.Player),
			"已销毁实体的旧句柄不是有效目标（IsAlive 复核必须挡住槽位复用）");

		// ③ 没有 IncomingDamage：几何上有 Hurtbox 也代表「不可被打击」。
		Entity noIncoming = SpawnTarget(world, TeamId.Enemy, withIncoming: false);
		Assert.IsFalse(ProjectileTargeting.IsValid(world, noIncoming, TeamId.Player),
			"没有 IncomingDamage 的实体不可被打击（Hurtbox 存在性不等于可挨打）");

		// ④ 无敌帧内。
		Entity invulnerable = SpawnTarget(world, TeamId.Enemy, invulnerable: 0.5f);
		Assert.IsFalse(ProjectileTargeting.IsValid(world, invulnerable, TeamId.Player),
			"无敌帧内的目标不是有效目标（InvulnerableRemaining > 0 必须被排除）");

		// ⑤ 尸体。
		Entity dead = SpawnTarget(world, TeamId.Enemy, dead: true);
		Assert.IsFalse(ProjectileTargeting.IsValid(world, dead, TeamId.Player),
			"尸体不是有效目标（DeathState.IsDead = true 必须被排除）");

		// ⑥ 同阵营（友军）。
		Entity ally = SpawnTarget(world, TeamId.Player);
		Assert.IsFalse(ProjectileTargeting.IsValid(world, ally, TeamId.Player),
			"同阵营目标不是有效目标（友军不能被我方子弹锁定）");

		// ⑦ 活着的敌对目标。
		Entity hostile = SpawnTarget(world, TeamId.Enemy);
		Assert.IsTrue(ProjectileTargeting.IsValid(world, hostile, TeamId.Player),
			"活着的、可打击的敌对目标应被判为有效（前面六项全 false 后必须有一项 true）");
	}

	/// <summary>
	/// <see cref="ProjectileTargeting.IsValid(World, Entity, TeamId)"/> 与列数据版
	/// <see cref="ProjectileTargeting.IsValid(in IncomingDamage, in DeathState, TeamId, TeamId)"/>
	/// 对同一组组件数据必须给出相同结论 —— 扫描器零分配路径走的是后者，两者漂移会让
	/// 「World 版判有效但扫描器判无效」这种不一致静默发生。
	/// </summary>
	[TestMethod]
	public void IsValid_ColumnOverload_MatchesWorldOverload()
	{
		using var world = new World();

		Entity valid = SpawnTarget(world, TeamId.Enemy);
		Entity invulnerable = SpawnTarget(world, TeamId.Enemy, invulnerable: 1f);
		Entity dead = SpawnTarget(world, TeamId.Enemy, dead: true);
		Entity ally = SpawnTarget(world, TeamId.Player);

		AssertSameVerdict(world, valid, TeamId.Player, expected: true);
		AssertSameVerdict(world, invulnerable, TeamId.Player, expected: false);
		AssertSameVerdict(world, dead, TeamId.Player, expected: false);
		AssertSameVerdict(world, ally, TeamId.Player, expected: false);
	}

	/// <summary>
	/// 提前量瞄准点：目标在 (10,0,0) 以 (0,0,5) 移动、弹速 10 → 距离/速度 = 1 秒，
	/// 预测点 Z 应约为 5；没有 <see cref="Velocity"/> 时退回目标当前位置。
	/// </summary>
	[TestMethod]
	public void AimPoint_LeadsMovingTarget()
	{
		using var world = new World();

		Entity mover = SpawnTarget(world, TeamId.Enemy);
		world.Set(mover, new Transform3
		{
			Position = new Vector3(10f, 0f, 0f),
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
		});
		world.Set(mover, new Velocity { Linear = new Vector3(0f, 0f, 5f), Angular = Vector3.Zero });
		world.Commands.Flush();

		Vector3 aim = ProjectileTargeting.AimPoint(world, mover, Vector3.Zero, 10f);
		Assert.AreEqual(10f, aim.X, 1e-3f, "提前量只改变预测分量，X 仍为目标当前 X");
		Assert.AreEqual(0f, aim.Y, 1e-3f, "没有 Y 向速度时不应产生 Y 偏移");
		Assert.AreEqual(5f, aim.Z, 1e-3f, "提前量 Z 应等于 velocity.z × (距离 / 弹速) = 5 × 1");

		// 没有 Velocity 的静止目标：退回当前位置。
		Entity still = SpawnTarget(world, TeamId.Enemy);
		world.Set(still, new Transform3
		{
			Position = new Vector3(10f, 0f, 0f),
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
		});
		world.Commands.Flush();

		Vector3 motionless = ProjectileTargeting.AimPoint(world, still, Vector3.Zero, 10f);
		Assert.AreEqual(new Vector3(10f, 0f, 0f), motionless,
			"没有 Velocity 时应返回目标当前位置（不应凭空产生提前量）");
	}

	/// <summary>造一个布景目标：Transform3 + Hurtbox 打底，按开关追加受击状态 / 阵营，最后写生死状态。</summary>
	private static Entity SpawnTarget(
		World world,
		TeamId team,
		bool dead = false,
		float invulnerable = 0f,
		bool withIncoming = true,
		bool withTeam = true)
	{
		Entity target = world.Create(
			new Transform3 { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
			new Hurtbox { Radius = 0.5f, Height = 1f });

		if (withIncoming)
		{
			world.Set(target, new IncomingDamage { InvulnerableRemaining = invulnerable });
		}
		if (withTeam)
		{
			world.Set(target, new Team { Value = team });
		}
		world.Set(target, new DeathState
		{
			IsDead = dead,
			Cause = dead ? DeathCause.Damaged : DeathCause.None,
			DiedStep = dead ? 1 : 0,
		});
		world.Commands.Flush();
		return target;
	}

	/// <summary>同一实体分别走 World 版与列数据版判据，断言两者都与期望一致。</summary>
	private static void AssertSameVerdict(World world, Entity target, TeamId bulletTeam, bool expected)
	{
		bool byWorld = ProjectileTargeting.IsValid(world, target, bulletTeam);

		IncomingDamage incoming = world.Get<IncomingDamage>(target);
		DeathState death = world.Get<DeathState>(target);
		TeamId targetTeam = world.Get<Team>(target).Value;
		bool byColumns = ProjectileTargeting.IsValid(in incoming, in death, targetTeam, bulletTeam);

		Assert.AreEqual(expected, byWorld, "World 版判据与期望不一致");
		Assert.AreEqual(byWorld, byColumns,
			"World 版与列数据版判据必须一致（扫描器走列数据版，漂移会静默漏目标）");
	}
}
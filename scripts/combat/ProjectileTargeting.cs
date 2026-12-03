using System.Numerics;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>弹道目标工具</b>：目标「是否还能被锁定/攻击」与「提前量瞄准点」的唯一判据入口。
/// <para>
/// <b>为什么必须收口成一个静态类</b>：弹跳（Bounce）与追踪（Homing）都需要回答「这个目标还值不值得打」。
/// 若各自在调用点手写 <c>alive &amp;&amp; !dead &amp;&amp; hostile</c>，两份判断迟早漂移 ——
/// 一处漏了无敌帧、另一处漏了尸体，症状都是「子弹追着一个打不死的目标空转」或
/// 「弹跳跳进刚死的实体」，且不报任何错。判据只有一份，改规则只改这里。
/// </para>
/// <para>
/// <b>不要在调用点复制 alive / dead / team 判断</b>：直接调用 <c>IsValid</c>（World 版或列数据版）与 <see cref="AimPoint"/>。
/// </para>
/// </summary>
public static class ProjectileTargeting
{
	/// <summary>
	/// 目标是否可被本发子弹锁定 / 攻击。判据（全部满足才算有效）：
	/// <list type="bullet">
	/// <item>非 <see cref="Entity.None"/> 且 <see cref="World.IsAlive"/> —— 槽位复用 / 已销毁的句柄一律无效；</item>
	/// <item>有 <see cref="IncomingDamage"/> —— 组件存在即「可被打击」；</item>
	/// <item><see cref="IncomingDamage.InvulnerableRemaining"/> &lt;= 0 —— 无敌帧内不算有效目标；</item>
	/// <item><see cref="DeathState.IsDead"/> == false —— 尸体不算；</item>
	/// <item>有 <see cref="Team"/> 时必须与 <paramref name="bulletTeam"/> 敌对；没有 Team 视为可锁定。</item>
	/// </list>
	/// </summary>
	/// <param name="world">目标所在世界。</param>
	/// <param name="target">候选目标实体。</param>
	/// <param name="bulletTeam">本发子弹的阵营（取自 <see cref="ProjectileMotion.Team"/> 快照）。</param>
	public static bool IsValid(World world, Entity target, TeamId bulletTeam)
	{
		if (world is null || target.IsNone || !world.IsAlive(target))
		{
			return false;
		}

		// 有 IncomingDamage 才代表「可被打击」——存在性即能力。
		if (!world.TryGet<IncomingDamage>(target, out IncomingDamage incoming))
		{
			return false;
		}

		// DeathState 缺失 => default（IsDead == false），按「未死」处理。
		if (!world.TryGet<DeathState>(target, out DeathState death))
		{
			death = default;
		}

		// 有 Team 时，无敌 / 尸体 / 敌对三项统一走字段级重载；没有 Team 视为可锁定（敌对一项不适用）。
		if (world.TryGet<Team>(target, out Team team))
		{
			return IsValid(in incoming, in death, team.Value, bulletTeam);
		}

		return IsVulnerableAndAlive(incoming.InvulnerableRemaining, death.IsDead);
	}

	/// <summary>
	/// 扫描器已持有列数据时用的重载（不查 <see cref="World"/>）：无敌 / 尸体 / 敌对三项判据与
	/// <c>IsValid(World, Entity, TeamId)</c> 完全一致。
	/// <para>
	/// 供 <c>ProjectileMotionSystem</c> 的零分配扫描用：列式遍历里逐候选 <c>World.TryGet</c> 有哈希 / 分支开销，
	/// 直接把已读出的字段值传进来即可。<b>字段级判据以本重载为准</b>，World 版只负责补齐缺失组件的默认值后再调用它。
	/// </para>
	/// </summary>
	/// <param name="incoming">目标受击状态（列数据）。</param>
	/// <param name="death">目标生死状态（列数据；缺失时用 default，即未死）。</param>
	/// <param name="targetTeam">目标阵营（列数据）。</param>
	/// <param name="bulletTeam">本发子弹的阵营。</param>
	public static bool IsValid(in IncomingDamage incoming, in DeathState death, TeamId targetTeam, TeamId bulletTeam)
		=> IsVulnerableAndAlive(incoming.InvulnerableRemaining, death.IsDead)
			&& bulletTeam.IsHostileTo(targetTeam);

	/// <summary>「无敌帧已过 + 未死」两项的唯一判据：World 版与列重载共用，禁止各自手写。</summary>
	private static bool IsVulnerableAndAlive(float invulnerableRemaining, bool isDead)
		=> invulnerableRemaining <= 0f && !isDead;

	/// <summary>
	/// 预判瞄准点：目标当前位置 + 目标速度 × (距离 / 弹速)。
	/// <para>
	/// 目标没有 <see cref="Velocity"/> 或 <paramref name="projectileSpeed"/> &lt;= 0 时退回当前位置；
	/// 读不到 <see cref="Transform3"/> 时返回 <paramref name="from"/>（没有目标位置，任何预判都无意义）。
	/// </para>
	/// </summary>
	/// <param name="world">目标所在世界。</param>
	/// <param name="target">候选目标实体。</param>
	/// <param name="from">弹丸当前位置（距离起算点）。</param>
	/// <param name="projectileSpeed">弹丸速度（米/秒；&lt;= 0 表示无法预判）。</param>
	public static Vector3 AimPoint(World world, Entity target, Vector3 from, float projectileSpeed)
	{
		if (world is null || target.IsNone || !world.IsAlive(target))
		{
			return from;
		}

		if (!world.TryGet<Transform3>(target, out Transform3 transform))
		{
			return from;
		}

		Vector3 position = transform.Position;

		if (projectileSpeed <= 0f)
		{
			return position;
		}

		if (!world.TryGet<Velocity>(target, out Velocity velocity))
		{
			return position;
		}

		float distance = (position - from).Length();
		return position + velocity.Linear * (distance / projectileSpeed);
	}
}
using System;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>目标池重建系统</b>：每个固定步把可受击实体重新摊进 <see cref="TargetPool"/>，并刷新
/// <see cref="TargetCombatStats.DistanceToPlayer"/>。
/// <para>
/// <b>为什么排在命中检测之前</b>：弹射分支在命中检测里读目标池，必须先由本系统把这一步的
/// 位置与距离刷新好，否则用的是上一步的网格（新生成/移动过的目标要么不在池里、要么在旧格）。
/// </para>
/// <para>
/// <b>为什么只做"重建"</b>：选敌是纯查询（<see cref="TargetPool.TrySelectBounceTarget"/>），
/// 不改变世界结构；把重建与查询分开，命中检测可以在一次遍历里反复查而不会中途改池。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(HitDetectionSystem))]
[Module("fire_primary")]
public sealed class TargetPoolSystem : SystemBase
{
	private readonly TargetPool _pool;

	/// <summary>构造：注入目标池（与命中检测共享同一个实例）。</summary>
	/// <param name="pool">目标池。</param>
	/// <exception cref="ArgumentNullException"><paramref name="pool"/> 为 null。</exception>
	public TargetPoolSystem(TargetPool pool)
	{
		_pool = pool ?? throw new ArgumentNullException(nameof(pool));
	}

	/// <inheritdoc />
	public override string Name => "TargetPool";

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_ = deltaTime;
		_pool.Rebuild(World);
	}
}
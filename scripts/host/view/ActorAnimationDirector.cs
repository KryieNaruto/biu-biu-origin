using System;
using System.Collections.Generic;
using Game.Combat;
using Game.Core.Animation;
using Game.Core.Ecs;
using Godot;

namespace Game.Host.Presentation;

/// <summary>
/// <b>动画导演</b>：按实体的运行期状态驱动表现动画。
/// <para>
/// <b>分工</b>：<c>ActorViewDirector</c> 决定视图<u>长什么样</u>（网格/材质），本类决定它<u>在演哪一段</u>;
/// 两者都只读 ECS、只写 Node（J4 单向），谁都不反写玩法状态。
/// </para>
/// <para>
/// <b>状态机是核心，动画只是校验单元</b>：本项目的表现层当前全部是白模、没有任何 <c>AnimationPlayer</c>，
/// 所以「找不到播放器 / 没有该片段」是<b>常态</b>而不是错误。降级路径必须静默：有播放器且有片段才播，
/// 否则什么都不做。<see cref="CountOf"/> / <see cref="LastEvaluatedCount"/> / <see cref="ClipPlayCount"/>
/// 让「状态真的在变」与「片段真的被播了」两件事分别可被探针断言 —— 而不是靠人眼看画面。
/// </para>
/// <para>
/// <b>为什么每个实体一个状态机</b>：状态（待机/跑/攻击/受击/死亡）与实体的战斗组件一一对应，
/// 是<u>逐实体</u>的事实；把它做成全局一份就无法解释「A 在跑、B 在死」。
/// 字典按 <see cref="Entity"/> 索引，实体死亡回收后每帧清理（见 <see cref="Refresh"/>）。
/// </para>
/// <para>
/// <b>不认识 <c>Game.Data</c></b>：阈值来自 <see cref="GameViewOptions"/>，状态名表是本文件的结构性常量；
/// 换一套动画片段命名只需改 <see cref="ClipNames"/>（规则7）。
/// </para>
/// </summary>
public sealed class ActorAnimationDirector
{
	/// <summary>
	/// 状态 → 动画片段名的唯一映射（下标 = <see cref="ActorAnimState"/> 的整数值）。
	/// <para>改片段名 = 改这里一处；改枚举顺序必须同步改这里（状态机的注释已钉住这条约束）。</para>
	/// </summary>
	private static readonly string[] ClipNames = { "idle", "run", "attack", "hit", "death" };

	private readonly ViewRegistry _views;
	private readonly GameViewOptions _options;

	/// <summary>每个实体一个状态机（实体号 → 状态）。</summary>
	private readonly Dictionary<Entity, ActorAnimationStateMachine> _machines = new();

	/// <summary>本帧待清理的死实体（字段复用，稳态不分配）。</summary>
	private readonly List<Entity> _deadScratch = new();

	/// <summary>本帧的世界引用（<c>ForEach</c> 回调里查组件用；遍历结束清空）。</summary>
	private World? _refreshWorld;

	/// <summary>本帧的「在跑」速度阈值平方（每次求值只算一次，避免逐实体做开方）。</summary>
	private float _runSpeedThresholdSquared;

	/// <summary>本帧已求值的实体数（诊断）。</summary>
	private int _evaluatedThisFrame;

	/// <summary>
	/// 构造动画导演。
	/// </summary>
	/// <param name="views">视图池（必须与 <c>VisualBridge</c> / <c>ActorViewDirector</c> 用的是同一个实例）。</param>
	/// <param name="options">表现层参数（本类只消费「在跑」的速度阈值）。</param>
	public ActorAnimationDirector(ViewRegistry views, GameViewOptions options)
	{
		_views = views ?? throw new ArgumentNullException(nameof(views));
		_options = options ?? throw new ArgumentNullException(nameof(options));
	}

	/// <summary>最近一次 <see cref="Refresh"/> 求值的实体数（诊断：没有状态机 = 视图桥没接上）。</summary>
	public int LastEvaluatedCount { get; private set; }

	/// <summary>累计真正调用过 <c>AnimationPlayer.Play</c> 的次数（诊断：白模阶段应恒为 0）。</summary>
	public int ClipPlayCount { get; private set; }

	/// <summary>
	/// 遍历所有「有 <c>View</c> 的实体」求值一次。由宿主在视图桥阶段调用。
	/// <para>
	/// <b>为什么先清死实体再求值</b>：视图桥刚回收过的实体不在世上，留着它的状态机会让
	/// 「场上状态计数」把幽灵也算进去，并随着切场景/刷怪持续膨胀。判据是
	/// <see cref="World.IsAlive"/>，不是「有没有 <c>View</c> 组件」—— 死实体的组件行已被删除，
	/// 它根本不会出现在查询结果里（同 <c>ViewRegistry.ReapDead</c> 的理由）。
	/// </para>
	/// </summary>
	/// <param name="world">ECS 世界（只读）。</param>
	/// <param name="viewQuery">「<c>Transform3</c> + <c>View</c>」的自有查询（由宿主缓存后传入）。</param>
	public void Refresh(World world, Query viewQuery)
	{
		if (world is null)
		{
			throw new ArgumentNullException(nameof(world));
		}
		if (viewQuery is null)
		{
			throw new ArgumentNullException(nameof(viewQuery));
		}

		PruneDead(world);
		_refreshWorld = world;
		_evaluatedThisFrame = 0;
		_runSpeedThresholdSquared = _options.AnimRunSpeedThreshold * _options.AnimRunSpeedThreshold;
		viewQuery.ForEach<View>(EvaluateSpan);
		_refreshWorld = null;
		LastEvaluatedCount = _evaluatedThisFrame;
	}

	/// <summary>有多少个实体当前处于指定状态（探针用：遍历状态机字典取当前值）。</summary>
	/// <param name="state">要统计的状态。</param>
	/// <returns>处于该状态的实体数。</returns>
	public int CountOf(ActorAnimState state)
	{
		int count = 0;
		foreach (ActorAnimationStateMachine machine in _machines.Values)
		{
			if (machine.Current == state)
			{
				count++;
			}
		}
		return count;
	}

	/// <summary>取某个实体的当前动画状态（没有状态机时返回 <see cref="ActorAnimState.Idle"/>）。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>当前状态。</returns>
	public ActorAnimState StateOf(Entity entity)
	{
		return _machines.TryGetValue(entity, out ActorAnimationStateMachine? machine)
			? machine.Current
			: ActorAnimState.Idle;
	}

	/// <summary><c>ForEach</c> 回调：给每个有视图的实体求值一次，并（有播放器时）驱动片段。</summary>
	private void EvaluateSpan(Span<View> views)
	{
		for (int i = 0; i < views.Length; i++)
		{
			Entity entity = views[i].Owner;
			// 动画只属于「活着的角色」：子弹/特效也有 View 与 Velocity，若不过滤，
			// 飞行中的子弹会被当成 Run、命中特效会被当成 Attack，探针就会假通过。
			if (_refreshWorld is null || !_refreshWorld.Has<Health>(entity))
			{
				continue;
			}

			bool isMoving = false;
			bool isDead = false;
			bool hasHitFlash = false;
			bool isAttacking = false;
			if (_refreshWorld.TryGet(entity, out Velocity velocity))
			{
				isMoving = velocity.Linear.LengthSquared() > _runSpeedThresholdSquared;
			}
			if (_refreshWorld.TryGet(entity, out DeathState death))
			{
				isDead = death.IsDead;
			}
			if (_refreshWorld.TryGet(entity, out IncomingDamage incoming))
			{
				hasHitFlash = incoming.FlashRemaining > 0f;
			}
			if (_refreshWorld.TryGet(entity, out WeaponState weapon))
			{
				isAttacking = weapon.Phase != AttackPhase.Idle;
			}

			if (!_machines.TryGetValue(entity, out ActorAnimationStateMachine? machine))
			{
				machine = new ActorAnimationStateMachine();
				_machines[entity] = machine;
			}

			ActorAnimState state = machine.Evaluate(isMoving, isDead, hasHitFlash, isAttacking);
			_evaluatedThisFrame++;

			PlayClip(views[i].Slot, state);
		}
	}

	/// <summary>
	/// 有播放器、且它有对应片段时才播。找不到播放器 / 没有该片段 / 已经在播 —— 都静默返回。
	/// <para>
	/// <b>为什么每次都递归找节点而不是缓存</b>：视图根节点的子节点会被 <c>ActorViewDirector</c> 在换外观时
	/// 整批清掉重建，缓存下来的播放器可能已经被 <c>QueueFree</c>。白模阶段没有播放器，递归只走两三个子节点；
	/// 真接入模型后也只在「出生/换装」那一帧有意义 —— 不值得为它引入失效缓存的正确性风险。
	/// </para>
	/// </summary>
	private void PlayClip(int viewSlot, ActorAnimState state)
	{
		if (viewSlot <= 0)
		{
			return;
		}
		Node3D? root = _views.GetNode(viewSlot);
		if (root is null)
		{
			return;
		}
		AnimationPlayer? player = FindAnimationPlayer(root);
		if (player is null)
		{
			return;
		}

		string clip = ClipNames[(int)state];
		if (!player.HasAnimation(clip))
		{
			return;
		}
		if (player.CurrentAnimation != clip)
		{
			player.Play(clip);
			ClipPlayCount++;
		}
	}

	/// <summary>递归找子树里的第一个 <see cref="AnimationPlayer"/>（白模节点树里没有，返回 null）。</summary>
	private static AnimationPlayer? FindAnimationPlayer(Node node)
	{
		if (node is AnimationPlayer player)
		{
			return player;
		}
		int childCount = node.GetChildCount();
		for (int i = 0; i < childCount; i++)
		{
			AnimationPlayer? found = FindAnimationPlayer(node.GetChild(i));
			if (found is not null)
			{
				return found;
			}
		}
		return null;
	}

	/// <summary>移除已不在世界上的实体的状态机（切场景 / 死亡回收后字典不膨胀）。</summary>
	private void PruneDead(World world)
	{
		if (_machines.Count == 0)
		{
			return;
		}
		_deadScratch.Clear();
		foreach (KeyValuePair<Entity, ActorAnimationStateMachine> pair in _machines)
		{
			if (!world.IsAlive(pair.Key))
			{
				_deadScratch.Add(pair.Key);
			}
		}
		for (int i = 0; i < _deadScratch.Count; i++)
		{
			_machines.Remove(_deadScratch[i]);
		}
	}
}
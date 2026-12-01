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
/// <b>静默降级是常态</b>：没有播放器 / 映射缺失 / 模型没有该片段，都静默跳过，绝不抛异常也不刷日志。
/// 片段映射来自外观包数据（<c>AnimClips</c>），本类<u>不认识具体资产命名</u>：
/// 状态 → 片段名由 <see cref="AnimationClipMap"/> 在引擎实际可用的片段列表里解析。
/// <see cref="CountOf"/> / <see cref="LastEvaluatedCount"/> / <see cref="ClipPlayCount"/>
/// / <see cref="CurrentClipOf"/> / <see cref="ResolvedEntityCount"/>
/// / <see cref="LastBlendSeconds"/> / <see cref="BlendTransitionCount"/>
/// 让「状态真的在变」「映射真的解析到」「片段真的被播了」三件事分别可被探针断言 —— 而不是靠人眼看画面。
/// 切换走交叉淡入，时长来自 <see cref="GameViewOptions.AnimBlendSeconds"/>。
/// </para>
/// <para>
/// <b>为什么每个实体一个状态机</b>：状态（待机/走/跑/攻击/受击/死亡）与实体的战斗组件一一对应，
/// 是<u>逐实体</u>的事实；把它做成全局一份就无法解释「A 在跑、B 在死」。
/// 字典按 <see cref="Entity"/> 索引，实体死亡回收后每帧清理（见 <see cref="Refresh"/>）。
/// </para>
/// <para>
/// <b>不认识 <c>Game.Data</c></b>：阈值来自 <see cref="GameViewOptions"/>，片段映射来自
/// <see cref="ActorViewDirector"/> 已注册的外观描述；换一套数据表 = 重新注册外观，本文件 0 行改动（规则7）。
/// </para>
/// </summary>
public sealed class ActorAnimationDirector
{
	/// <summary>每个实体的动画条目（状态机 + 视图节点 + 已解析片段）。</summary>
	private sealed class Entry
	{
		/// <summary>该实体的动画状态机。</summary>
		public ActorAnimationStateMachine Machine = new();

		/// <summary>最近一次解析所用的视图根节点（换外观后节点会变，需要重新解析）。</summary>
		public Node3D? Root;

		/// <summary>最近一次找到的动画播放器（随视图节点失效）。</summary>
		public AnimationPlayer? Player;

		/// <summary>最近一次解析所用的外观槽位（<see cref="Game.Combat.ViewAppearance.VisualSlotIndex"/>；-1 = 尚未解析）。</summary>
		public int StyleSlot = -1;

		/// <summary>状态 → 引擎片段名（下标 = <see cref="ActorAnimState"/> 的整数值；<c>null</c> = 该状态没有可用片段）。</summary>
		public readonly string?[] ClipsByState;

		/// <summary>片段是否已针对当前视图节点解析过；视图节点变化时置回 false。</summary>
		public bool Resolved;

		public Entry()
		{
			ClipsByState = new string?[Enum.GetValues(typeof(ActorAnimState)).Length];
		}
	}

	private readonly ViewRegistry _views;
	private readonly GameViewOptions _options;
	private readonly ActorViewDirector _viewDirector;

	/// <summary>每个实体一个条目（实体号 → 状态机 + 播放器 + 片段映射）。</summary>
	private readonly Dictionary<Entity, Entry> _entries = new();

	/// <summary>本帧待清理的死实体（字段复用，稳态不分配）。</summary>
	private readonly List<Entity> _deadScratch = new();

	/// <summary>本帧的世界引用（<c>ForEach</c> 回调里查组件用；遍历结束清空）。</summary>
	private World? _refreshWorld;

	/// <summary>本帧的「在走」速度阈值平方（每次求值只算一次，避免逐实体做开方）。</summary>
	private float _walkSpeedThresholdSquared;

	/// <summary>本帧的「在跑」速度阈值平方（每次求值只算一次，避免逐实体做开方）。</summary>
	private float _runSpeedThresholdSquared;

	/// <summary>本帧已求值的实体数（诊断）。</summary>
	private int _evaluatedThisFrame;

	/// <summary>
	/// 构造动画导演。
	/// </summary>
	/// <param name="views">视图池（必须与 <c>VisualBridge</c> / <c>ActorViewDirector</c> 用的是同一个实例）。</param>
	/// <param name="options">表现层参数（本类消费走/跑两个速度阈值）。</param>
	/// <param name="viewDirector">外观导演（按视图槽位取该外观包的片段映射）。</param>
	public ActorAnimationDirector(ViewRegistry views, GameViewOptions options, ActorViewDirector viewDirector)
	{
		_views = views ?? throw new ArgumentNullException(nameof(views));
		_options = options ?? throw new ArgumentNullException(nameof(options));
		_viewDirector = viewDirector ?? throw new ArgumentNullException(nameof(viewDirector));
	}

	/// <summary>最近一次 <see cref="Refresh"/> 求值的实体数（诊断：没有状态机 = 视图桥没接上）。</summary>
	public int LastEvaluatedCount { get; private set; }

	/// <summary>累计真正调用过 <c>AnimationPlayer.Play</c> 的次数（诊断：白模阶段应恒为 0）。</summary>
	public int ClipPlayCount { get; private set; }

	/// <summary>解析出至少一个片段的实体数（场上「真的能动」的角色数）。</summary>
	public int ResolvedEntityCount { get; private set; }

	/// <summary>最近一次 <c>Play</c> 实际使用的交叉淡入时长（秒）；没播过为 0。</summary>
	public float LastBlendSeconds { get; private set; }

	/// <summary>累计「带混合的状态切换」次数（从已有片段切到另一片段且 blend &gt; 0；首次播放不计）。</summary>
	public int BlendTransitionCount { get; private set; }

	/// <summary>
	/// 遍历所有「有 <c>View</c> 的实体」求值一次。由宿主在视图桥阶段调用。
	/// <para>
	/// <b>为什么先清死实体再求值</b>：视图桥刚回收过的实体不在世上，留着它的条会让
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
		_walkSpeedThresholdSquared = _options.AnimWalkSpeedThreshold * _options.AnimWalkSpeedThreshold;
		_runSpeedThresholdSquared = _options.AnimRunSpeedThreshold * _options.AnimRunSpeedThreshold;
		viewQuery.ForEach<View>(EvaluateSpan);
		_refreshWorld = null;
		LastEvaluatedCount = _evaluatedThisFrame;
		ResolvedEntityCount = CountResolvedEntities();
	}

	/// <summary>有多少个实体当前处于指定状态（探针用：遍历条目取状态机当前值）。</summary>
	/// <param name="state">要统计的状态。</param>
	/// <returns>处于该状态的实体数。</returns>
	public int CountOf(ActorAnimState state)
	{
		int count = 0;
		foreach (Entry entry in _entries.Values)
		{
			if (entry.Machine.Current == state)
			{
				count++;
			}
		}
		return count;
	}

	/// <summary>取某个实体的当前动画状态（没有条目时返回 <see cref="ActorAnimState.Idle"/>）。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>当前状态。</returns>
	public ActorAnimState StateOf(Entity entity)
	{
		return _entries.TryGetValue(entity, out Entry? entry)
			? entry.Machine.Current
			: ActorAnimState.Idle;
	}

	/// <summary>某实体当前正在播放的引擎片段名（没有播放器/没解析到时返回 <c>null</c>）。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>引擎片段名；无播放器或尚未播放任何片段时为 <c>null</c>。</returns>
	public string? CurrentClipOf(Entity entity)
	{
		if (!_entries.TryGetValue(entity, out Entry? entry)
			|| entry.Player is null
			|| !GodotObject.IsInstanceValid(entry.Player))
		{
			return null;
		}
		string current = entry.Player.CurrentAnimation;
		return string.IsNullOrEmpty(current) ? null : current;
	}

	/// <summary>某实体解析成功的状态数（0 = 该模型没有可用片段）。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>已解析到引擎片段的 <see cref="ActorAnimState"/> 数量。</returns>
	public int ResolvedStateCount(Entity entity)
	{
		if (!_entries.TryGetValue(entity, out Entry? entry))
		{
			return 0;
		}
		int count = 0;
		for (int i = 0; i < entry.ClipsByState.Length; i++)
		{
			if (entry.ClipsByState[i] is not null)
			{
				count++;
			}
		}
		return count;
	}

	/// <summary>某实体当前是否找到了 AnimationPlayer。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>有条目、播放器非空且节点仍有效时为 <c>true</c>。</returns>
	public bool HasPlayerOf(Entity entity)
	{
		return _entries.TryGetValue(entity, out Entry? entry)
			&& entry.Player is not null
			&& GodotObject.IsInstanceValid(entry.Player);
	}

	/// <summary>某实体播放器里的片段总数（没有播放器/尚未解析时返回 0）。</summary>
	/// <param name="entity">实体。</param>
	/// <returns>引擎片段数量。</returns>
	public int ClipCountOf(Entity entity)
	{
		if (!_entries.TryGetValue(entity, out Entry? entry)
			|| entry.Player is null
			|| !GodotObject.IsInstanceValid(entry.Player))
		{
			return 0;
		}
		return entry.Player.GetAnimationList().Length;
	}

	/// <summary>某实体在指定状态上解析到的引擎片段名（没有则返回 <c>null</c>）。</summary>
	/// <param name="entity">实体。</param>
	/// <param name="state">要查询的状态。</param>
	/// <returns>该状态解析到的引擎片段名；无条目、未解析或状态非法时为 <c>null</c>。</returns>
	public string? ResolvedClipOf(Entity entity, ActorAnimState state)
	{
		if (!_entries.TryGetValue(entity, out Entry? entry))
		{
			return null;
		}
		int index = (int)state;
		if (index < 0 || index >= entry.ClipsByState.Length)
		{
			return null;
		}
		return entry.ClipsByState[index];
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

			float speedSquared = 0f;
			bool isDead = false;
			bool isHurt = false;
			bool isAttacking = false;
			if (_refreshWorld.TryGet(entity, out Velocity velocity))
			{
				speedSquared = velocity.Linear.LengthSquared();
			}
			if (_refreshWorld.TryGet(entity, out DeathState death))
			{
				isDead = death.IsDead;
			}
			if (_refreshWorld.TryGet(entity, out IncomingDamage incoming))
			{
				isHurt = incoming.FlashRemaining > 0f;
			}
			if (_refreshWorld.TryGet(entity, out WeaponState weapon))
			{
				isAttacking = weapon.Phase != AttackPhase.Idle;
			}

			// 片段映射的键是「外观包槽位」，不是视图池租用号（两者不是同一个号）。
			int styleSlot = -1;
			if (_refreshWorld.TryGet(entity, out ViewAppearance appearance))
			{
				styleSlot = appearance.VisualSlotIndex;
			}

			bool isWalking = speedSquared > _walkSpeedThresholdSquared;
			bool isRunning = speedSquared > _runSpeedThresholdSquared;

			if (!_entries.TryGetValue(entity, out Entry? entry))
			{
				entry = new Entry();
				_entries[entity] = entry;
			}

			ActorAnimState state = entry.Machine.Evaluate(isWalking, isRunning, isDead, isHurt, isAttacking);
			_evaluatedThisFrame++;

			PlayClip(views[i].Slot, styleSlot, state, entry);
		}
	}

	/// <summary>
	/// 有播放器、且映射里解析到了该状态的片段时才播。找不到播放器 / 没解析到片段 / 已经在播 —— 都静默返回。
	/// <para>
	/// <b>为什么视图节点变了就重新解析</b>：视图根节点的子节点会被 <c>ActorViewDirector</c> 在换外观时
	/// 整批清掉重建，缓存下来的播放器可能已经被 <c>QueueFree</c>，片段列表也可能不同。
	/// 判据是「根节点是否同一个对象」—— 换了节点就重新找播放器并重新解析映射。
	/// </para>
	/// </summary>
	private void PlayClip(int viewSlot, int styleSlot, ActorAnimState state, Entry entry)
	{
		if (viewSlot <= 0) return;
		Node3D? root = _views.GetNode(viewSlot);
		if (root is null) return;
		if (!ReferenceEquals(entry.Root, root) || entry.Player is null || !GodotObject.IsInstanceValid(entry.Player))
		{
			entry.Root = root;
			entry.Player = FindAnimationPlayer(root);
			entry.Resolved = false;
		}
		if (entry.Player is null) return;
		// 外观换了（外观包槽位变化）也要重解析片段映射。
		if (entry.StyleSlot != styleSlot)
		{
			entry.StyleSlot = styleSlot;
			entry.Resolved = false;
		}
		if (!entry.Resolved)
		{
			ResolveClips(entry, styleSlot);
		}
		string? clip = entry.ClipsByState[(int)state];
		if (clip is null) return;
		Animation? animation = entry.Player.GetAnimation(clip);
		if (animation is not null)
		{
			animation.LoopMode = AnimationClipMap.IsLooped(state) ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
		}
		if (entry.Player.CurrentAnimation != clip)
		{
			// 交叉淡入：先记下「是不是从一段正在播的片段切过来」，再把 blend 交给引擎。
			// 首次播放（CurrentAnimation 为空）没有可混合的源，不计入切换次数。
			bool isTransition = !string.IsNullOrEmpty(entry.Player.CurrentAnimation);
			float blend = _options.AnimBlendSeconds;
			entry.Player.Play(clip, blend);
			ClipPlayCount++;
			LastBlendSeconds = blend;
			if (isTransition && blend > 0f)
			{
				BlendTransitionCount++;
			}
		}
	}

	/// <summary>从外观包映射 + 引擎实际片段列表，解出每个状态该播的片段。</summary>
	private void ResolveClips(Entry entry, int styleSlot)
	{
		AnimationClipMap map = AnimationClipMap.Empty;
		if (_viewDirector.TryGetStyle(styleSlot, out ActorViewStyle style))
		{
			map = style.Clips;
		}
		string[] clips = entry.Player!.GetAnimationList();
		for (int i = 0; i < entry.ClipsByState.Length; i++)
		{
			entry.ClipsByState[i] = map.Resolve((ActorAnimState)i, clips);
		}
		entry.Resolved = true;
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

	/// <summary>数「至少解析到一个片段」的条目（诊断：场上真的能动的角色数）。</summary>
	private int CountResolvedEntities()
	{
		int count = 0;
		foreach (Entry entry in _entries.Values)
		{
			for (int i = 0; i < entry.ClipsByState.Length; i++)
			{
				if (entry.ClipsByState[i] is not null)
				{
					count++;
					break;
				}
			}
		}
		return count;
	}

	/// <summary>移除已不在世界上的实体的条目（切场景 / 死亡回收后字典不膨胀）。</summary>
	private void PruneDead(World world)
	{
		if (_entries.Count == 0)
		{
			return;
		}
		_deadScratch.Clear();
		foreach (KeyValuePair<Entity, Entry> pair in _entries)
		{
			if (!world.IsAlive(pair.Key))
			{
				_deadScratch.Add(pair.Key);
			}
		}
		for (int i = 0; i < _deadScratch.Count; i++)
		{
			_entries.Remove(_deadScratch[i]);
		}
	}
}
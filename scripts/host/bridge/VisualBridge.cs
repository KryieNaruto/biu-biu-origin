using System;
using Game.Combat;
using Game.Core.Content;
using Game.Core.Ecs;
using Godot;

namespace Game.Host.Bridge;

/// <summary>
/// 视图生命周期桥：把「实体有没有视图」变成「节点池有没有租/还」。
/// <para>
/// <b>单向驱动，禁止反写</b>（ECS.md §7.3）：实体出现 → 从池里租一个视图并写回组件的
/// <see cref="View.Slot"/>；实体消失 → 把视图还回池。节点永远不能决定实体存不存在。
/// </para>
/// <para>
/// <b>为什么「生成视图」要写回组件</b>：这是唯一一处允许宿主写 ECS 的地方，理由是它是
/// <u>宿主层的视图号分配</u>，不是玩法状态（J1/J2 说的是「组件不得持有 Node」，而不是「宿主不得写组件」）。
/// 写回发生在 <c>Update</c> 的 <c>SpawnDirectorSystem</c> 之后、<c>CommandFlush</c> 之前，
/// 因此它会随同一次提交落盘，不会出现「实体活着但组件还没视图号」的中间态。
/// </para>
/// <para>
/// <b>回收机制</b>：视图槽位在租出时记住实体号，每帧用 <see cref="World.IsAlive"/> 复核，
/// 实体一消亡就归还槽位（销毁会把组件行删掉，死实体不在 <c>Query&lt;View&gt;</c> 里，所以只能靠槽位自己的记录）。
/// 归还前，若该槽位被标记为子弹，则把「死在哪」交给表现层的销毁特效钩子
/// （<c>onProjectileDespawn</c>，即 <see cref="Game.Host.Presentation.ProjectileDespawnFx.Play"/>）——
/// 本类只负责转发位置，不决定特效长什么样。
/// </para>
/// </summary>
public sealed class VisualBridge : ISpanAction<View>
{
	private readonly ViewRegistry _registry;

	/// <summary>接口视图（自身）：避免 <c>in this</c> 把 class 装箱成只读副本。</summary>
	private readonly ISpanAction<View> _action;

	private readonly float _scale;

	/// <summary>
	/// 实体世界（只读复核）。**可选**：为 <c>null</c> 时无法在租出时区分子弹与其它实体，
	/// 退化为「回收时不播销毁特效」（与接入前的行为一致）。
	/// </summary>
	private readonly World? _world;

	/// <summary>视图回收时的表现层回调（销毁特效）；<c>null</c> = 不演。</summary>
	private readonly Action<Godot.Vector3, Godot.Quaternion, int, bool>? _onProjectileDespawn;

	/// <summary>内容索引（可选）：用于把实体的 <c>ViewAppearance.ArtPackSlot</c> 解析成销毁特效槽位。</summary>
	private readonly ContentIndex? _index;

	/// <summary>本帧新租出的视图数。</summary>
	public int LastRentedCount { get; private set; }

	/// <summary>本帧回收的视图数。</summary>
	public int LastReturnedCount { get; private set; }

	/// <summary>本帧发现「实体已死但还占着视图」的个数（诊断：稳态应为 0）。</summary>
	public int LastReapedCount { get; private set; }

	/// <summary>
	/// 构造。
	/// </summary>
	/// <param name="registry">视图池。</param>
	/// <param name="scale">视图缩放（视觉尺寸，不影响逻辑）。</param>
	/// <param name="world">
	/// 实体世界。传了它才能在租出视图时按「实体有没有 <c>ProjectileMotion</c>」区分子弹；
	/// 不传则退化为旧行为（永不开「子弹」标记）。
	/// </param>
	/// <param name="onProjectileDespawn">视图被回收时的表现钩子（销毁特效）。</param>
/// <param name="index">内容索引（可选）：传了才能从外观包解析出实体的销毁特效。</param>
	public VisualBridge(
		ViewRegistry registry,
		float scale,
		World? world = null,
		Action<Godot.Vector3, Godot.Quaternion, int, bool>? onProjectileDespawn = null,
		ContentIndex? index = null)
	{
		_registry = registry ?? throw new ArgumentNullException(nameof(registry));
		_scale = scale;
		_world = world;
		_onProjectileDespawn = onProjectileDespawn;
		_index = index;
		_action = this;
	}

	/// <summary>
	/// 为「有 View 但还没分配槽位」的实体租视图。在视图桥阶段调用（TransformBridge 之前）。
	/// <para>
	/// <b>回调形状为什么是 <c>ForEach&lt;View&gt;</c> 而不是 <c>ForEach&lt;Entity, View&gt;</c></b>：
	/// <c>Entity</c> 是**句柄**（J1），不是可查询的组件列——<c>ForEach&lt;T0,T1&gt;</c> 内部会
	/// <c>Register&lt;T0&gt;()</c>，把 <c>Entity</c> 当组件注册会直接抛「缺少 [Identity] 字段」。
	/// 需要实体号时从组件自带的 <c>[Identity] Owner</c> 字段取（这里是 <c>views[i].Owner</c>），
	/// 这正是「实体号隐式存在于每个组件的第一个字段」这一内核约定的用法。
	/// </para>
	/// </summary>
	/// <param name="query">View 组件的查询（由宿主缓存传入，避免每帧建）。</param>
	public void RentMissing(Query query)
	{
		LastRentedCount = 0;
		query.ForEach<View>(in _action);
	}

	/// <summary>回调：给 Slot == 0 的实体分配视图。</summary>
	void ISpanAction<View>.Execute(Span<View> views, int count)
	{
		for (int i = 0; i < count; i++)
		{
			View view = views[i];
			if (view.Slot != 0)
			{
				// Slot != 0 表示已经有视图了（或该实体不需要视图），跳过。
				continue;
			}
			// ★ 租出时实体还活着，所以能按「有没有 ProjectileMotion 组件」区分子弹 vs 特效/角色；
			//   回收时实体已销毁、组件行被删，就无法再查了 —— 身份必须此刻记进槽位。
			bool isProjectile = _world is not null && _world.TryGet(view.Owner, out ProjectileMotion _);
			// T198：销毁特效来自实体外观包的 DeathVisual。必须在实体还活着时解析好并记进槽位
			// （回收时组件行已删，查不到了）。
			int deathVisualSlot = -1;
			if (_index is not null && _world is not null
				&& _world.TryGet(view.Owner, out ViewAppearance appearance))
			{
				ArtPackContract? artPack = _index.GetArtPack(appearance.ArtPackSlot);
				if (artPack is not null)
				{
					int slot = _index.EffectSlotOf(artPack.DeathVisual);
					if (slot != ContentIndex.NoneSlot)
					{
						deathVisualSlot = slot;
					}
				}
			}
			int id = _registry.Rent(
				Vector3.Zero, Quaternion.Identity, _scale, view.Owner, isProjectile, deathVisualSlot);
			view.Slot = id;
			views[i] = view;
			LastRentedCount++;
		}
	}

	/// <summary>
	/// 回收「实体已经不在世界上」的视图（每帧视图桥阶段、租新视图之前调用）。
	/// <para>
	/// 判据是槽位自己记得的实体号 + <see cref="World.IsAlive"/>；不再遍历 ECS 的 <c>View</c> 列
	/// （销毁会把组件行删掉，死实体根本不在查询结果里，那条路永远回收不到）。
	/// </para>
	/// </summary>
	/// <param name="world">实体世界（只读复核）。</param>
	public void ReapDead(World world)
	{
		LastReapedCount = _registry.ReapDead(world, _onProjectileDespawn);
	}
}

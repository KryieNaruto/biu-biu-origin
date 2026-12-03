using System;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Events;
using Game.Core.Skills;

namespace Game.Host.Presentation;

/// <summary>
/// 角色 / 怪物死亡特效导演：把「实体被击杀」事件翻成一次纯表现特效生成。
/// <para>
/// <b>命中特效的唯一播放点是攻方的 ImpactEventSystem</b>（按命中记录里的特效槽位单发）；
/// 本导演只负责死亡特效，避免同一帧两处各播一次命中特效。
/// </para>
/// <para>
/// <b>T198 起特效来源是外观包</b>：本类只读受害者的
/// <see cref="ViewAppearance.ArtPackSlot"/> → <see cref="ArtPackContract.DeathVisual"/>，
/// 不再关心是哪把武器打的。
/// </para>
/// <para>
/// <b>为什么在宿主层而不是战斗系统里</b>：战斗系统只负责结算与发事件；「播什么、放哪」属于表现，
/// 由宿主订阅事件完成，战斗层对演出零知晓。本类刻意不 <c>using Godot</c>，可直接单测。
/// </para>
/// <para>
/// 目标实体没有外观包 / 没配特效 / 实体已不存在 —— 一律静默跳过（不是错误，只是不演）。
/// </para>
/// </summary>
public sealed class ActorFxDirector : IDisposable
{
	private readonly EventBus _bus;
	private readonly World _world;
	private readonly ContentIndex _index;
	private readonly ICommandSink _commands;

	private readonly EventBus.SubscriptionToken _killedSubscription;
	private bool _disposed;

	/// <summary>成功播放的死亡特效次数（诊断 / 自检用）。</summary>
	public int DeathVisuals { get; private set; }

	/// <summary>构造并订阅击杀事件。</summary>
	/// <param name="bus">事件总线（宿主 <c>AppEvents.Bus</c>）。</param>
	/// <param name="world">实体世界（只读）。</param>
	/// <param name="index">combat 内容索引（外观包 → 特效槽位的唯一解析入口）。</param>
	/// <param name="commands">技能命令门面（生成纯表现特效走这里，避免直接改世界结构）。</param>
	public ActorFxDirector(EventBus bus, World world, ContentIndex index, ICommandSink commands)
	{
		_bus = bus ?? throw new ArgumentNullException(nameof(bus));
		_world = world ?? throw new ArgumentNullException(nameof(world));
		_index = index ?? throw new ArgumentNullException(nameof(index));
		_commands = commands ?? throw new ArgumentNullException(nameof(commands));

		_killedSubscription = _bus.Subscribe<ActorKilled>(OnKilled);
	}

	private void OnKilled(ActorKilled killed)
	{
		if (TrySpawnVisual(killed.Victim.Id, isDeath: true))
		{
			DeathVisuals++;
		}
	}

	/// <summary>按目标实体的外观包生成死亡特效；条件不满足返回 <c>false</c>（静默跳过）。</summary>
	private bool TrySpawnVisual(Entity target, bool isDeath)
	{
		if (target.IsNone || !_world.TryGet(target, out ViewAppearance appearance))
		{
			return false;
		}

		ArtPackContract? artPack = _index.GetArtPack(appearance.ArtPackSlot);
		if (artPack is null)
		{
			return false;
		}

		ContentRef visual = isDeath ? artPack.DeathVisual : artPack.HitVisual;
		int slot = _index.EffectSlotOf(visual);
		EffectContract? effect = _index.GetEffect(slot);
		if (effect is null || !_world.TryGet(target, out Transform3 transform))
		{
			return false;
		}

		_commands.SpawnEffect(effect.DefId, new SpawnPoint(transform.Position, transform.Rotation));
		return true;
	}

	/// <summary>退订事件（场景重建 / 会话销毁时必须调用）。</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		_bus.Unsubscribe(in _killedSubscription);
	}
}
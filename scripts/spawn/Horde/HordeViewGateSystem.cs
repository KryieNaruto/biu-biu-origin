using System;
using System.Numerics;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Spawn.Horde;

/// <summary>
/// 群潮进屏门：只给「离屏群潮怪」补回 <see cref="View"/>，让视图桥开始租节点。
/// <para>
/// <b>为什么群潮怪出生时不带 <see cref="View"/></b>：离屏的群潮怪只需要数据（位置、血量、AI），
/// 给它租模型纯属浪费——刷怪预算是按数量算的，几十只离屏怪同时持有视图会直接吃掉视图池。
/// 出生时移除 <see cref="View"/>、保留 <see cref="ViewAppearance"/>，于是「外观已备好」与
/// 「当前不落地」可同时表达；进屏再补回 <see cref="View"/>，两态都不会出现单边。
/// </para>
/// <para>
/// <b>为什么放 <see cref="UpdateGroup.FixedUpdate"/></b>：与刷怪同相，保证「这一帧刷出的怪」
/// 与「这一帧能否进屏」用同一个玩家位置判定，不依赖渲染帧率。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
public sealed class HordeViewGateSystem : SystemBase,
	ISpanAction<HordeTag, Transform3>,
	ISpanAction<ActorIdentity, Transform3>
{
	private readonly float _revealRadiusMeters;
	private readonly ISpanAction<HordeTag, Transform3> _hordeAction;
	private readonly ISpanAction<ActorIdentity, Transform3> _playerAction;

	private Query _hordeQuery = null!;
	private Query _playerQuery = null!;
	private Vector3 _playerPosition;
	private bool _hasPlayer;

	/// <summary>构造。</summary>
	/// <param name="revealRadiusMeters">进屏半径（米）：群潮怪与玩家距离 ≤ 它才补 <see cref="View"/>。</param>
	public HordeViewGateSystem(float revealRadiusMeters)
	{
		if (revealRadiusMeters <= 0f)
		{
			throw new ArgumentOutOfRangeException(
				nameof(revealRadiusMeters),
				revealRadiusMeters,
				"进屏半径必须是正数（<= 0 等于群潮怪永远不落地模型）。");
		}
		_revealRadiusMeters = revealRadiusMeters;
		_hordeAction = this;
		_playerAction = this;
	}

	/// <inheritdoc />
	public override string Name => "HordeViewGate";

	/// <summary>本帧补回 <see cref="View"/> 的数量（诊断 / 探针用，每帧清零）。</summary>
	public int RevealedCount { get; private set; }

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_hordeQuery = World.Query<HordeTag, Transform3>();
		_playerQuery = World.Query<ActorIdentity, Transform3>();
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		RevealedCount = 0;
		_hasPlayer = false;
		_playerQuery.ForEach<ActorIdentity, Transform3>(in _playerAction);
		if (!_hasPlayer)
		{
			return;
		}

		_hordeQuery.ForEach<HordeTag, Transform3>(in _hordeAction);
	}

	/// <inheritdoc />
	void ISpanAction<ActorIdentity, Transform3>.Execute(
		Span<ActorIdentity> identities, Span<Transform3> transforms, int count)
	{
		// 只需要第一个玩家位置；后续 chunk 直接跳过。
		if (_hasPlayer)
		{
			return;
		}

		for (int i = 0; i < count; i++)
		{
			if (identities[i].Team != TeamId.Player)
			{
				continue;
			}

			_playerPosition = transforms[i].Position;
			_hasPlayer = true;
			return;
		}
	}

	/// <inheritdoc />
	void ISpanAction<HordeTag, Transform3>.Execute(
		Span<HordeTag> tags, Span<Transform3> transforms, int count)
	{
		for (int i = 0; i < count; i++)
		{
			Entity owner = tags[i].Entity;
			// 已有视图 = 已在屏内（或普通怪），不重复处理。
			if (World.Has<View>(owner))
			{
				continue;
			}
			if (Vector3.Distance(transforms[i].Position, _playerPosition) > _revealRadiusMeters)
			{
				continue;
			}

			// 命令缓冲延迟提交：遍历中写 Set 是安全的（J5），帧末补回 View。
			World.Commands.Set(owner, new View { Owner = owner, Slot = 0, Kind = 0, Dirty = true });
			RevealedCount++;
		}
	}
}
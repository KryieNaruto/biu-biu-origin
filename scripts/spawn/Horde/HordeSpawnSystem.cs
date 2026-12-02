using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Horde;

namespace Game.Spawn.Horde;

/// <summary>
/// 群潮生成系统（固定步长）：找玩家 → 推进 <see cref="HordeSpawner"/> → 把结果翻成
/// <see cref="ActorSpawnRequest"/> 投递出去。
/// <para>
/// <b>为什么放 <see cref="UpdateGroup.FixedUpdate"/></b>：刷怪预算是「每秒 × 秒」的积分，
/// 用可变帧长会让同种子在不同帧率下刷出不同数量；固定步长保证 2D 快进/回放可复现。
/// </para>
/// <para>
/// <b>为什么生成请求走注入的 <see cref="Action{T}"/></b>：本系统不拥有生成队列，也不该知道
/// 角色 id → 定义槽位号的表在哪（那是数据层的活）。两个接缝都由宿主注入，于是本系统零 Godot、
/// 可被测试工程直接编译。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
public sealed class HordeSpawnSystem : SystemBase, ISpanAction<ActorIdentity, Transform3>
{
	private readonly HordeSpawner _spawner;
	private readonly Func<string, int> _definitionSlotOf;
	private readonly Action<ActorSpawnRequest> _enqueue;
	private readonly List<HordeSpawn> _batch = new List<HordeSpawn>();
	private readonly ISpanAction<ActorIdentity, Transform3> _action;

	private Query _playerQuery = null!;
	private Query _hordeQuery = null!;
	private System.Numerics.Vector3 _playerPosition;
	private bool _hasPlayer;

	/// <summary>构造。</summary>
	/// <param name="rules">群潮参数（真源 <c>config/horde.json</c>）。</param>
	/// <param name="grid">房间/可行走网格接缝。</param>
	/// <param name="definitionSlotOf">角色 id → 角色定义槽位号；&lt; 0 表示没有该定义。</param>
	/// <param name="enqueue">生成请求投递口（生产环境是 <c>ActorSpawnQueue.Enqueue</c>）。</param>
	/// <param name="seed">随机种子；<c>null</c> = <see cref="HordeRules.Seed"/>。</param>
	public HordeSpawnSystem(
		HordeRules rules,
		HordeGrid grid,
		Func<string, int> definitionSlotOf,
		Action<ActorSpawnRequest> enqueue,
		int? seed = null)
	{
		_spawner = new HordeSpawner(rules ?? throw new ArgumentNullException(nameof(rules)), grid, seed);
		_definitionSlotOf = definitionSlotOf ?? throw new ArgumentNullException(nameof(definitionSlotOf));
		_enqueue = enqueue ?? throw new ArgumentNullException(nameof(enqueue));
		_action = this;
	}

	/// <inheritdoc />
	public override string Name => "HordeSpawn";

	/// <summary>已经推进的秒数。</summary>
	public float ElapsedSeconds => _spawner.ElapsedSeconds;

	/// <summary>累计生成数。</summary>
	public int TotalSpawned => _spawner.TotalSpawned;

	/// <summary>当前强度倍率（曲线值）。</summary>
	public float CurrentPower => _spawner.CurrentPower;

	/// <summary>当前群潮存活数（按 <see cref="HordeTag"/> 计）。</summary>
	public int AliveCount => _hordeQuery.Count;

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_playerQuery = World.Query<ActorIdentity, Transform3>();
		_hordeQuery = World.Query<HordeTag>();
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_hasPlayer = false;
		_playerQuery.ForEach<ActorIdentity, Transform3>(in _action);
		if (!_hasPlayer)
		{
			return;
		}

		_spawner.Advance(deltaTime, _playerPosition, _hordeQuery.Count, _batch);

		for (int i = 0; i < _batch.Count; i++)
		{
			HordeSpawn spawn = _batch[i];
			int slot = _definitionSlotOf(spawn.CharacterId);
			if (slot < 0)
			{
				continue;
			}

			_enqueue(new ActorSpawnRequest(
				slot,
				spawn.Position,
				teamOverride: TeamId.Enemy,
				isHorde: true,
				hordePower: spawn.Power));
		}
	}

	/// <inheritdoc />
	void ISpanAction<ActorIdentity, Transform3>.Execute(Span<ActorIdentity> a, Span<Transform3> b, int count)
	{
		if (_hasPlayer)
		{
			return;
		}

		for (int i = 0; i < count; i++)
		{
			if (a[i].Team != TeamId.Player)
			{
				continue;
			}

			_playerPosition = b[i].Position;
			_hasPlayer = true;
			return;
		}
	}
}
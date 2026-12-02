using System;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Game.Core.Horde;

namespace Game.Spawn.Horde;

/// <summary>
/// 群潮追击：把每只群潮怪的目标钉在玩家身上。
/// <para>
/// <b>为什么单独一个系统</b>：<c>AiIntentSource</c> 的感知（视野 / 反应延迟 / 记忆）是给"会思考的 AI"
/// 准备的；群潮怪的行为只有一条 —— 追玩家。如果为了这条规则去改感知，同一概念就有两个感知源。
/// 这里只做一件事：目标存在且存活时覆盖 <see cref="AiTarget"/>，其余判定全部交给下游
/// <see cref="AiLocomotionSystem"/>（它才决定往哪走、走多快）。
/// </para>
/// <para>
/// <b>为什么不写 <see cref="MoveIntent"/></b>：意图归 <see cref="AiLocomotionSystem"/>。
/// 两个写入方会互相覆盖，且会让"到没到"与"想不想走"混在一起。
/// </para>
/// <para>
/// <b>执行阶段</b>：<see cref="UpdateGroup.FixedUpdate"/>，排在 <see cref="AiLocomotionSystem"/> 之前
/// —— 本系统的输出必须在本固定步内被翻译成移动意图。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(AiLocomotionSystem))]
public sealed class HordeChaseSystem : SystemBase,
	ISpanAction<HordeTag, AiTarget>,
	ISpanAction<ActorIdentity, Transform3>
{
	private Query _actors = null!;
	private Query _horde = null!;
	private Entity _player = Entity.None;

	private readonly ISpanAction<ActorIdentity, Transform3> _findPlayer;
	private readonly ISpanAction<HordeTag, AiTarget> _chase;

	/// <summary>构造。</summary>
	public HordeChaseSystem()
	{
		_findPlayer = this;
		_chase = this;
	}

	/// <inheritdoc />
	public override string Name => "HordeChase";

	/// <summary>本帧确实被改写了目标的群潮怪数量（调试/性能面板用）。</summary>
	public int DrivenCount { get; private set; }

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_actors = World.Query<ActorIdentity, Transform3>();
		_horde = World.Query<HordeTag, AiTarget>();
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_ = deltaTime;
		_player = Entity.None;
		_actors.ForEach<ActorIdentity, Transform3>(in _findPlayer);

		DrivenCount = 0;
		if (_player.IsNone || !World.IsAlive(_player))
		{
			return;
		}

		_horde.ForEach<HordeTag, AiTarget>(in _chase);
	}

	/// <inheritdoc />
	void ISpanAction<ActorIdentity, Transform3>.Execute(
		Span<ActorIdentity> identities,
		Span<Transform3> transforms,
		int count)
	{
		if (!_player.IsNone)
		{
			return;
		}

		for (int i = 0; i < count; i++)
		{
			if (identities[i].Team == TeamId.Player)
			{
				_player = identities[i].Owner;
				return;
			}
		}
	}

	/// <inheritdoc />
	void ISpanAction<HordeTag, AiTarget>.Execute(
		Span<HordeTag> tags,
		Span<AiTarget> targets,
		int count)
	{
		for (int i = 0; i < count; i++)
		{
			targets[i].Target = _player;
			targets[i].MemoryRemaining = 0f;
			DrivenCount++;
		}
	}
}
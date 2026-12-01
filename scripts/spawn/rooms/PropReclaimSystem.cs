using System;
using System.Collections.Generic;
using Game.Combat;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 回收已死亡的物件（<see cref="DeathState.IsDead"/>）：解除它的占格标记并销毁实体。
/// <para>
/// 遍历 chunk 期间只收集、不改结构（J5）：先把死亡实体抄进旁路列表并解除占格，
/// 遍历结束后统一走 <c>World.Commands.Destroy</c>。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
public sealed class PropReclaimSystem : SystemBase
{
	private readonly MapTileSpawnSystem _grid;
	private readonly List<Entity> _reclaimed = new();

	private Query _query = null!;
	private ISpanAction<MapProp, DeathState> _collector = null!;

	/// <summary>最近一帧回收的物件数（诊断）。</summary>
	public int ReclaimedLastFrame { get; private set; }

	/// <summary>构造。</summary>
	/// <param name="grid">格子系统（占格标记由它承载）。</param>
	/// <exception cref="ArgumentNullException"><paramref name="grid"/> 为 null。</exception>
	public PropReclaimSystem(MapTileSpawnSystem grid)
	{
		_grid = grid ?? throw new ArgumentNullException(nameof(grid));
	}

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_query = World.Query<MapProp, DeathState>();
		_collector = new Reclaimer(_grid, _reclaimed);
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_reclaimed.Clear();
		_query.ForEach(in _collector);
		ReclaimedLastFrame = _reclaimed.Count;

		for (int i = 0; i < _reclaimed.Count; i++)
		{
			World.Commands.Destroy(_reclaimed[i]);
		}
	}

	/// <summary>收集死亡物件并解除占格的零分配回调。</summary>
	private sealed class Reclaimer : ISpanAction<MapProp, DeathState>
	{
		private readonly MapTileSpawnSystem _grid;
		private readonly List<Entity> _output;

		public Reclaimer(MapTileSpawnSystem grid, List<Entity> output)
		{
			_grid = grid;
			_output = output;
		}

		public void Execute(Span<MapProp> props, Span<DeathState> deaths, int count)
		{
			for (int i = 0; i < count; i++)
			{
				if (!deaths[i].IsDead)
				{
					continue;
				}

				MapProp prop = props[i];
				for (int z = prop.Z; z < prop.Z + prop.Depth; z++)
				{
					for (int x = prop.X; x < prop.X + prop.Width; x++)
					{
						_grid.RemovePropBlocker(x, z);
					}
				}
				_output.Add(prop.Owner);
			}
		}
	}
}
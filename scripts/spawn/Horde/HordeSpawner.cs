using System;
using System.Collections.Generic;
using Game.Core.Horde;

namespace Game.Spawn.Horde;

/// <summary>
/// 群潮刷怪用的只读网格视图：只回答「这格属于哪个房间」「能不能走」「中心在哪」。
/// <para>
/// <b>为什么是接缝而不是直接吃地图</b>：刷怪逻辑要在没有 Godot、没有 <c>DungeonMap</c> 的进程里被证明
/// （同种子同序列 / 屏外 / 房间内），所以房间与可行走判定都由调用方注入。
/// 测试里给 20×20 全可走、全部 <c>roomSlot=3</c> 的假网格即可。
/// </para>
/// </summary>
public sealed class HordeGrid
{
	private readonly Func<int, int, int> _roomSlotOf;
	private readonly Func<int, int, bool> _walkable;

	/// <summary>构造。</summary>
	/// <param name="width">横向格数（&gt; 0）。</param>
	/// <param name="height">纵向格数（&gt; 0）。</param>
	/// <param name="cellSizeMeters">单格边长（米，&gt; 0）。</param>
	/// <param name="roomSlotOf">(x,z) → 房间槽位号；&lt; 0 表示不放怪。</param>
	/// <param name="walkable">(x,z) → 是否可行走。</param>
	public HordeGrid(
		int width,
		int height,
		float cellSizeMeters,
		Func<int, int, int> roomSlotOf,
		Func<int, int, bool> walkable)
	{
		if (width <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(width), "网格宽度必须 > 0，实际 " + width + "。");
		}
		if (height <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(height), "网格高度必须 > 0，实际 " + height + "。");
		}
		if (cellSizeMeters <= 0f)
		{
			throw new ArgumentOutOfRangeException(nameof(cellSizeMeters), "格边长必须 > 0，实际 " + cellSizeMeters + "。");
		}
		Width = width;
		Height = height;
		CellSizeMeters = cellSizeMeters;
		_roomSlotOf = roomSlotOf ?? throw new ArgumentNullException(nameof(roomSlotOf));
		_walkable = walkable ?? throw new ArgumentNullException(nameof(walkable));
	}

	/// <summary>横向格数。</summary>
	public int Width { get; }

	/// <summary>纵向格数。</summary>
	public int Height { get; }

	/// <summary>单格边长（米）。</summary>
	public float CellSizeMeters { get; }

	/// <summary>格所属房间槽位号；&lt; 0 = 不放怪。</summary>
	public int RoomSlotOf(int x, int z) => _roomSlotOf(x, z);

	/// <summary>该格是否可行走。</summary>
	public bool IsWalkable(int x, int z) => _walkable(x, z);

	/// <summary>格中心世界坐标：<c>((x+0.5)*cell, 0, (z+0.5)*cell)</c>。</summary>
	public System.Numerics.Vector3 CellCenter(int x, int z) =>
		new System.Numerics.Vector3((x + 0.5f) * CellSizeMeters, 0f, (z + 0.5f) * CellSizeMeters);
}

/// <summary>一次刷怪结果（纯值，交给系统投递生成请求）。</summary>
public readonly struct HordeSpawn
{
	/// <summary>角色 id（指向 characters 数据）。</summary>
	public readonly string CharacterId;

	/// <summary>落点世界坐标。</summary>
	public readonly System.Numerics.Vector3 Position;

	/// <summary>烘进来的强度倍率。</summary>
	public readonly float Power;

	/// <summary>构造。</summary>
	public HordeSpawn(string characterId, System.Numerics.Vector3 position, float power)
	{
		CharacterId = characterId;
		Position = position;
		Power = power;
	}
}

/// <summary>
/// 群潮刷怪器（纯 C#，零 Godot）：按 <c>config/horde.json</c> 的曲线推进时间、累积预算、在玩家所在房间
/// 的屏外可走格里挑点。
/// <para>
/// <b>为什么把「时间推进 + 预算 + 选点」和「向世界投递生成请求」分开</b>：前者是一条可以用假网格、
/// 假种子在裸进程里逐步断言的状态机（≤ 封顶 / 屏外 / 同种子同序列）；后者要碰 ECS 与数据层的 id 解析，
/// 属于宿主接线。拆开后，刷怪规则写错不需要启动引擎才能发现。
/// </para>
/// <para>
/// <b>零分配纪律</b>：房间格列表按房间槽位缓存（首次扫全图），结果写进调用方传入的 <see cref="List{T}"/>；
/// 每 tick 只有 <c>results.Clear()</c>，稳态不分配。
/// </para>
/// </summary>
public sealed class HordeSpawner
{
	private readonly HordeRules _rules;
	private readonly HordeGrid _grid;
	private readonly Random _rng;
	private readonly Dictionary<int, List<int>> _cellsByRoom = new Dictionary<int, List<int>>();

	private float _elapsed;
	private double _budget;
	private int _totalSpawned;

	/// <summary>构造。<paramref name="seed"/> 为 <c>null</c> 时用 <see cref="HordeRules.Seed"/>。</summary>
	public HordeSpawner(HordeRules rules, HordeGrid grid, int? seed = null)
	{
		_rules = rules ?? throw new ArgumentNullException(nameof(rules));
		_grid = grid ?? throw new ArgumentNullException(nameof(grid));
		_rng = new Random(seed ?? rules.Seed);
	}

	/// <summary>已经推进的秒数。</summary>
	public float ElapsedSeconds => _elapsed;

	/// <summary>累计生成数（含本轮未能找到落点、只扣预算的那些）。</summary>
	public int TotalSpawned => _totalSpawned;

	/// <summary>当前时刻的强度倍率（曲线值，不含随机浮动）。</summary>
	public float CurrentPower => _rules.PowerMul.Evaluate(_elapsed);

	/// <summary>
	/// 推进一个时间步并产出本步的刷怪请求。
	/// <para>
	/// 玩家不在网格内 / 不在任何房间 → 本步不刷（预算也不累积）。到达存活上限时<u>清零预算</u>，
	/// 避免封顶期间攒出「上限一放开就一次性爆发」。怪物池为空时本步直接返回（不刷怪、不积压预算）。
	/// </para>
	/// </summary>
	/// <param name="deltaTime">时间步（秒）。</param>
	/// <param name="playerPosition">玩家世界坐标。</param>
	/// <param name="aliveCount">当前群潮存活数（调用方统计 <c>HordeTag</c>）。</param>
	/// <param name="results">输出列表（先清空）。</param>
	public void Advance(float deltaTime, System.Numerics.Vector3 playerPosition, int aliveCount, List<HordeSpawn> results)
	{
		if (results is null)
		{
			throw new ArgumentNullException(nameof(results));
		}

		results.Clear();
		_elapsed += deltaTime;

		// 空怪物池 = 本局不刷怪：不累计预算、不调用 PickMonster（否则 TotalWeight=0 会抛）。
		if (_rules.TotalWeight <= 0)
		{
			_budget = 0d;
			return;
		}

		int px = (int)MathF.Floor(playerPosition.X / _grid.CellSizeMeters);
		int pz = (int)MathF.Floor(playerPosition.Z / _grid.CellSizeMeters);
		if (px < 0 || px >= _grid.Width || pz < 0 || pz >= _grid.Height)
		{
			return;
		}

		int room = _grid.RoomSlotOf(px, pz);
		if (room < 0)
		{
			return;
		}

		int maxAlive = (int)MathF.Floor(_rules.MaxAlive.Evaluate(_elapsed));
		int allowed = Math.Max(0, maxAlive - aliveCount);

		if (allowed > 0)
		{
			_budget += _rules.SpawnRatePerSecond.Evaluate(_elapsed) * (double)deltaTime;
		}
		else
		{
			// 封顶：清零而不是继续累积，否则上限一放开就会「补刷」出一次爆发。
			_budget = 0;
		}

		int budgeted = (int)_budget;
		_budget -= budgeted;
		int n = Math.Min(budgeted, allowed);
		if (n <= 0)
		{
			return;
		}

		List<int> cells = CellsOf(room);
		if (cells.Count == 0)
		{
			return;
		}

		for (int i = 0; i < n; i++)
		{
			int chosen = -1;
			for (int attempt = 0; attempt < _rules.MaxSpawnAttempts; attempt++)
			{
				int candidate = cells[_rng.Next(cells.Count)];
				int cx = candidate / _grid.Height;
				int cz = candidate % _grid.Height;
				if (System.Numerics.Vector3.Distance(_grid.CellCenter(cx, cz), playerPosition) >= _rules.OffScreenRadiusMeters)
				{
					chosen = candidate;
					break;
				}
			}

			// 找不到屏外格就放弃这一只；预算已在上面扣掉，不积压到下一帧。
			if (chosen < 0)
			{
				continue;
			}

			int x = chosen / _grid.Height;
			int z = chosen % _grid.Height;
			System.Numerics.Vector3 position = _grid.CellCenter(x, z);

			string characterId = _rules.PickMonster((uint)_rng.Next(_rules.TotalWeight)).CharacterId;
			float power = _rules.PowerMul.Evaluate(_elapsed)
				* (1f + _rules.PowerVariance * (((float)_rng.NextDouble() * 2f) - 1f));

			_totalSpawned++;
			results.Add(new HordeSpawn(characterId, position, power));
		}
	}

	/// <summary>取某房间的可走格列表（编码为 <c>x * Height + z</c>；首次访问时扫全图并缓存）。</summary>
	private List<int> CellsOf(int room)
	{
		if (_cellsByRoom.TryGetValue(room, out List<int>? cached))
		{
			return cached;
		}

		var cells = new List<int>();
		for (int z = 0; z < _grid.Height; z++)
		{
			for (int x = 0; x < _grid.Width; x++)
			{
				if (_grid.RoomSlotOf(x, z) == room && _grid.IsWalkable(x, z))
				{
					cells.Add(x * _grid.Height + z);
				}
			}
		}

		_cellsByRoom.Add(room, cells);
		return cells;
	}
}
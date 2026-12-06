using System;
using System.Collections.Generic;
using System.Numerics;
using Game.Combat;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Spawn.Rooms;

/// <summary>
/// 把 <see cref="DungeonMap.Props"/> 摊成 ECS 实体（与 <see cref="MapTileSpawnSystem"/> 同形的换图快照语义）。
/// <para>
/// 逻辑由**组件存在性**决定：建筑/实心/可破坏挂 <see cref="PropBlocking"/> 并登记占格；
/// 可破坏额外带现有伤害链路所需的组件（<see cref="Health"/> / <see cref="Hurtbox"/> / <see cref="Team"/> /
/// <see cref="DeathState"/> / <see cref="IncomingDamage"/>）；奖励/陷阱只挂标记组件。
/// </para>
/// <para>
/// 所有结构化变更走 <c>World.Commands</c>（J5）：换图是「先销毁旧物件、再生成新物件」的原子操作。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
public sealed class MapPropSpawnSystem : SystemBase
{
	private readonly float _cellMeters;
	private readonly MapTileSpawnSystem _grid;
	private readonly TileCatalog _catalog;
	private readonly List<Entity> _entities = new();

	private Query _query = null!;
	private ISpanAction<MapProp> _collector = null!;

	private DungeonMap _map;
	private bool _pending;

	/// <summary>地图版本号：每次 <see cref="Load"/> 加 1（从 0 起）。</summary>
	public int Version { get; private set; }

	/// <summary>最近一次换图生成的物件实体数（诊断）。</summary>
	public int SpawnedCount { get; private set; }

	/// <summary>最近一次换图登记的占格数（诊断）。</summary>
	public int BlockedCellCount { get; private set; }

	/// <summary>是否还有一张尚未摊成物件的图。</summary>
	public bool HasPendingMap => _pending;

	/// <summary>
	/// 构造。
	/// </summary>
	/// <param name="cellMeters">每格边长（米）；必须为正数。</param>
	/// <param name="grid">格子系统（占格标记由它承载，二者共享同一张图的生命周期）。</param>
	/// <param name="catalog">物件样式预设；null = 空表（回退 <see cref="PropStyleDefaults"/>）。</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
	/// <exception cref="ArgumentNullException"><paramref name="grid"/> 为 null。</exception>
	public MapPropSpawnSystem(float cellMeters, MapTileSpawnSystem grid, TileCatalog? catalog = null)
	{
		if (cellMeters <= 0f || float.IsNaN(cellMeters))
		{
			throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
		}
		_grid = grid ?? throw new ArgumentNullException(nameof(grid));
		_cellMeters = cellMeters;
		_catalog = catalog ?? new TileCatalog();
	}

	/// <summary>装载一张新地图（只记快照并置待处理标志，实体变更发生在下一帧）。</summary>
	/// <param name="map">新地图。</param>
	public void Load(in DungeonMap map)
	{
		_map = map;
		_pending = true;
		Version++;
	}

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_query = World.Query<MapProp>();
		_collector = new EntityCollector(_entities);
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		if (!_pending)
		{
			return;
		}
		_pending = false;

		// 换图 = 整张占格索引一起换：先清空，再由新物件重新登记。
		_grid.ClearPropBlockers();
		BlockedCellCount = 0;

		// 先收集旧实体再销毁：遍历期间不能改结构。
		_entities.Clear();
		_query.ForEach(in _collector);
		for (int i = 0; i < _entities.Count; i++)
		{
			World.Commands.Destroy(_entities[i]);
		}
		_entities.Clear();

		DungeonProp[]? props = _map.Props;
		if (props is not null)
		{
			for (int i = 0; i < props.Length; i++)
			{
				DungeonProp prop = props[i];
				SpawnProp(in prop);
			}
		}

		SpawnedCount = _map.PropCount;
	}

	private void SpawnProp(in DungeonProp prop)
	{
		var mapProp = new MapProp
		{
			Kind = prop.Kind,
			X = prop.X,
			Z = prop.Z,
			Width = prop.Width,
			Depth = prop.Depth,
			RoomSlot = prop.RoomSlot,
			Variant = prop.Variant,
		};
		Entity entity = World.Commands.Create(in mapProp);

		// 位置 = 占地中心：左上角 + 宽/深的一半（格数）再乘格边长。
		var transform = new Transform3
		{
			Position = new Vector3(
				(prop.X + (prop.Width * 0.5f)) * _cellMeters, // arch-ok: 几何推导（占地中心）
				0f,
				(prop.Z + (prop.Depth * 0.5f)) * _cellMeters), // arch-ok: 几何推导（占地中心）
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
		};
		World.Commands.Set(entity, in transform);

		PropStyle style = ResolveStyle(in prop);
		World.Commands.Set(entity, in style);

		bool blocking = prop.Kind == DungeonPropKind.Building
			|| prop.Kind == DungeonPropKind.Solid
			|| prop.Kind == DungeonPropKind.Breakable;
		if (blocking)
		{
			var marker = new PropBlocking();
			World.Commands.Set(entity, in marker);
			for (int z = prop.Z; z < prop.Z + prop.Depth; z++)
			{
				for (int x = prop.X; x < prop.X + prop.Width; x++)
				{
					_grid.AddPropBlocker(x, z);
					BlockedCellCount++;
				}
			}
		}

		if (prop.Kind == DungeonPropKind.Breakable)
		{
			// 本轮一击即碎：耐久数值待 Excel Props 表；伤害链路只要求这些组件存在。
			var health = new Health { Current = 0f, Max = 0f, IsDead = false };
			World.Commands.Set(entity, in health);
			DeathState death = DeathResolution.Alive(entity);
			World.Commands.Set(entity, in death);
			var team = new Team { Value = TeamId.Destructible };
			World.Commands.Set(entity, in team);
			var hurtbox = new Hurtbox
			{
				Radius = _cellMeters * 0.4f, // arch-ok: 几何推导（受击半径按格边长比例）
				Height = style.HeightMeters,
			};
			World.Commands.Set(entity, in hurtbox);
			var incoming = new IncomingDamage();
			World.Commands.Set(entity, in incoming);
			// 目标池统计与受击状态同生（与 CapabilityAssembler 的 IncomingDamage 分支一致）。
			var combatStats = new TargetCombatStats();
			World.Commands.Set(entity, in combatStats);
		}
		else if (prop.Kind == DungeonPropKind.Reward)
		{
			var pickup = new PropPickup();
			World.Commands.Set(entity, in pickup);
		}
		else if (prop.Kind == DungeonPropKind.Trap)
		{
			var trap = new PropTrap();
			World.Commands.Set(entity, in trap);
		}
	}

	/// <summary>
	/// 按预设为物件挑一个样式；没有规则命中时回退 <see cref="PropStyleDefaults"/>。
	/// <para>拾取由 <c>(seed, x, z)</c> 决定：同图同样式逐物件稳定，与遍历顺序无关。</para>
	/// </summary>
	private PropStyle ResolveStyle(in DungeonProp prop)
	{
		RoomCategory category = _map.CategoryOf(prop.RoomSlot);
		IReadOnlyList<PropRule> rules = _catalog.PropRules;

		int totalWeight = 0;
		for (int i = 0; i < rules.Count; i++)
		{
			if (rules[i].Matches(prop.Kind, prop.Variant, category))
			{
				totalWeight += WeightOf(rules[i].Weight);
			}
		}

		if (totalWeight > 0)
		{
			uint primary = Hash(_map.Seed, prop.X, prop.Z);
			int pick = (int)(primary % (uint)totalWeight);
			int running = 0;
			for (int i = 0; i < rules.Count; i++)
			{
				PropRule rule = rules[i];
				if (!rule.Matches(prop.Kind, prop.Variant, category))
				{
					continue;
				}
				running += WeightOf(rule.Weight);
				if (pick < running)
				{
					// 第二把盐让「规则选择」与「模型选择」互不相关。
					TileModelEntry? model = PickModel(rule.Models, Hash(_map.Seed ^ 0x5F3759DF, prop.Z, prop.X)); // arch-ok: 哈希盐常量（非玩法数值）
					if (model is not null)
					{
						return new PropStyle
						{
							ColorRgba = model.ColorRgba,
							HeightMeters = model.HeightRatio * _cellMeters,
							Sunken = model.Sunken,
						};
					}
					break;
				}
			}
		}

		return new PropStyle
		{
			ColorRgba = PropStyleDefaults.RgbaFor(prop.Kind),
			HeightMeters = PropStyleDefaults.HeightRatioFor(prop.Kind) * _cellMeters,
			Sunken = PropStyleDefaults.SunkenFor(prop.Kind),
		};
	}

	/// <summary>在一组模型里按权重挑一个（权重 &lt;= 0 视作 1）；没有可用条目返回 null。</summary>
	private static TileModelEntry? PickModel(TileModelEntry[] models, uint seed)
	{
		if (models is null)
		{
			return null;
		}

		int totalWeight = 0;
		for (int i = 0; i < models.Length; i++)
		{
			if (models[i].Available)
			{
				totalWeight += WeightOf(models[i].Weight);
			}
		}
		if (totalWeight <= 0)
		{
			return null;
		}

		int pick = (int)(seed % (uint)totalWeight);
		int running = 0;
		for (int i = 0; i < models.Length; i++)
		{
			TileModelEntry model = models[i];
			if (!model.Available)
			{
				continue;
			}
			running += WeightOf(model.Weight);
			if (pick < running)
			{
				return model;
			}
		}

		return null;
	}

	/// <summary>权重规范化：非正一律视作 1（避免总权重为 0 把轮盘卡死）。</summary>
	private static int WeightOf(int weight) => weight > 0 ? weight : 1;

	/// <summary>与平台无关的纯整数混合（与 <see cref="MapTileSpawnSystem"/> 同款）。</summary>
	private static uint Hash(int seed, int x, int z)
	{
		unchecked
		{
			// arch-ok: 整数哈希混合常数（非玩法数值）
			uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)x * 0x85EBCA77u) ^ ((uint)z * 0xC2B2AE3Du);
			h ^= h >> 15;
			h *= 0x2C1B3C6Du; // arch-ok: 整数哈希混合常数（非玩法数值）
			h ^= h >> 12;
			return h;
		}
	}

	/// <summary>把 <see cref="MapProp.Owner"/> 批量抄进外部列表的零分配收集器。</summary>
	private sealed class EntityCollector : ISpanAction<MapProp>
	{
		private readonly List<Entity> _output;

		public EntityCollector(List<Entity> output)
		{
			_output = output;
		}

		public void Execute(Span<MapProp> props, int count)
		{
			for (int i = 0; i < count; i++)
			{
				_output.Add(props[i].Owner);
			}
		}
	}
}
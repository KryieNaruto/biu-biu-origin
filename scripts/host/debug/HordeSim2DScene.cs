using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Horde;
using Game.Core.Randomness;
using Game.Core.Skills;
using Game.Data;
using Game.Data.Content;
using Game.Host.Control;
using Game.Skill;
using Game.Spawn.Horde;
using Game.Spawn.Rooms;
using Vector3 = System.Numerics.Vector3;

namespace Game.Host.Debug;

/// <summary>
/// 群潮 2D 模拟：地牢平面图 + 绿点玩家 + 左上角 HUD（怪物红点由群潮反馈）。
/// <para>
/// 怪物池来自 <c>config/horde.json</c>（当前为 <c>test_dummy</c>），<see cref="HordeSpawnSystem"/>
/// 按生成速率曲线投递生成请求，红点随群潮生成出现，大小/颜色随强度变化。
/// </para>
/// <para>
/// <b>只有数据与 ECS，没有 3D</b>：本场景不建 <c>CharacterSession</c>、不接视图桥，
/// 目的就是把「刷怪预算 → 生成 → 追人 → 位移」这条链放在一张平面图上肉眼可见。
/// 数值全部来自 <c>config/horde.json</c> 与 <c>config/dungeon_generation.json</c>，
/// C# 里只有绘制/模拟比例的常数（均带 <c>arch-ok</c>）。
/// </para>
/// <para>
/// <b>无头探针</b>：命令行带 <c>--horde-probe</c> 时，<c>_Ready</c> 内直接跑 600 秒固定步长，
/// 在 t=0/180/360/540/600 核对群潮存活/累计生成与 min(∫生成速率, maxAlive) 一致；
/// 不依赖任何渲染帧，由 verify-green 在无显示环境跑。
/// </para>
/// <para>
/// <b>玩家输入</b>：玩家由 <c>PlayerInputIntentSource</c> 驱动（WASD），
/// 屏幕方向经 <c>ScreenMoveIntentSystem</c> 换算成世界方向；
/// <c>--horde-input-probe</c> 用 <c>Input.ActionPress</c> 注入 W 键验证移动。
/// </para>
/// <para>
/// <b>碰撞跑在 2D 数值阶段</b>：<see cref="TileCollisionSystem"/> 挂在 ECS 管线
/// <see cref="MovementSystem"/> 之后（<c>FixedUpdate</c> 语义），与 3D 主场景共用同一个系统，
/// 判据是同一份 <see cref="MapCells.IsWalkable"/>——地图格子先摊成实体，阻挡查网格索引，与 Godot 3D 物理无关。
/// <c>--horde-collision-probe</c> 注入方向键顶着墙走 20 秒，核对玩家从未落进不可走格且确有被阻挡帧。
/// </para>
/// <para>
/// <b>右侧难度曲线面板</b>：生成速率与难度倍率两条可编辑曲线 + 一条由生成速率推导的只读累计怪物总数曲线（maxAlive 仍由配置文件决定）。
/// </para>
/// <para>
/// <b>空怪物池是合法配置</b>：<c>monsters: []</c> 时场景照常显示地图与玩家，只是不刷怪。
/// </para>
/// </summary>
public partial class HordeSim2DScene : Godot.Control
{
	/// <summary>无头探针的固定步长（秒）。</summary>
	private const float ProbeDt = 1f / 60f; // arch-ok: 固定步长（帧率），不是玩法数值

	/// <summary>无头探针推进的步数（600 秒）。</summary>
	private const int ProbeTicks = 600 * 60; // arch-ok: 探针时长换算，不是玩法数值

	/// <summary>探针检查点（秒）。</summary>
	private static readonly int[] ProbeCheckpointSeconds = { 0, 180, 360, 540, 600 }; // arch-ok: 探针检查点时刻（诊断时长，不是玩法数值）

	/// <summary>玩家标记半径（格）。</summary>
	private const float PlayerMarkerRadiusCells = 0.45f; // arch-ok: 2D 标记视觉参数

	/// <summary>怪物标记基础半径（格）。</summary>
	private const float MonsterMarkerRadiusBaseCells = 0.22f; // arch-ok: 2D 标记视觉参数

	/// <summary>每点强度增加的标记半径（格）。</summary>
	private const float MonsterMarkerRadiusPerPower = 0.08f; // arch-ok: 2D 标记视觉参数

	/// <summary>怪物标记基础红色分量。</summary>
	private const float MonsterMarkerRedBase = 0.55f; // arch-ok: 2D 标记视觉参数

	/// <summary>每点强度增加的红色分量。</summary>
	private const float MonsterMarkerRedPerPower = 0.12f; // arch-ok: 2D 标记视觉参数

	/// <summary>玩家标记颜色（青柠绿）。</summary>
	private static readonly Color PlayerMarkerColor = new(0.35f, 1f, 0.35f); // arch-ok: 2D 标记视觉参数

	/// <summary>可见范围外的怪物标记颜色（橙点）。</summary>
	private static readonly Color MonsterMarkerColorFar = new(0.95f, 0.55f, 0.10f); // arch-ok: 2D 标记视觉参数（可见范围外的橙点）

	private readonly World _world = new World();
	private readonly ActorSpawnQueue _queue = new ActorSpawnQueue();
	private readonly Dictionary<Entity, IReadOnlyStatView> _views = new Dictionary<Entity, IReadOnlyStatView>();
	private readonly List<MapMarker> _markers = new List<MapMarker>();

	private DungeonMap2DView _view = null!;
	private HordeCurvePanel _curvePanel = null!;
	private Entity _cameraFrame;
	private DungeonMap _map;
	private CharacterContentSet _content = null!;
	private HordeRules _rules = null!;
	private DungeonGenerationRules _generationRules = null!;
	private HordeSpawnSystem _horde = null!;
	private ActorAssemblySystem _assembly = null!;
	private ActorIntentSystem _intents = null!;
	private SystemPipeline _pipeline = null!;
	private MapTileSpawnSystem _tiles = null!;
	private TileCollisionSystem _collision = null!;
	private StatReader _stats = null!;
	private float _cellMeters;
	private bool _probe;
	private bool _inputProbe;
	private bool _collisionProbe;
	private bool _initialized;
	private float _speedMultiplier = 1f; // arch-ok: 调试倍速范围
	private Vector3 _playerPosition;
	private bool _hasPlayer;

	/// <inheritdoc />
	public override void _Ready()
	{
		_view = GetNode<DungeonMap2DView>("MapScroll/MapView");

		_generationRules = LoadGenerationRules();
		DungeonMap map = BuildMap();
		_map = map;

		_view.SetMap(in map);
		_view.ShowLegend = false;
		_view.AutoFit = true;

		// 与 3D 主场景一致的格宽（1 格 = 1.8 米，见 DungeonOptions.TileSizeMetersDefault）。
		// 不按屏外半径反推：2D 缩略图必须和真实世界同一套比例，否则后续接回主场景会漂移。
		_cellMeters = DungeonOptions.TileSizeMetersDefault;

		try
		{
			_rules = LoadHordeRules();
		}
		catch (Exception ex)
		{
			_view.SetHud("启动失败（config/horde.json）：" + ex.Message);
			GD.PushError(ex.ToString());
			return;
		}

		_content = CharacterContentSet.BuildFromGeneratedFiles();
		_stats = new StatReader(_views);

		_horde = new HordeSpawnSystem(
			_rules,
			new HordeGrid(map.Width, map.Height, _cellMeters, map.RoomAt, (x, z) => map.KindAt(x, z).IsWalkable()),
			_content.Definitions.SlotOf,
			request => _queue.Enqueue(request));

		var ai = new AiIntentSource(_world, _stats);
		var playerInput = new PlayerInputIntentSource();
		_intents = new ActorIntentSystem(playerInput, ai, NullIntentSource.Instance);
		_assembly = new ActorAssemblySystem(
			_content.Definitions,
			new SkillLoadoutRegistry(),
			_content.StatPacks,
			new RepositoryPackageSlotResolver(_content.StatPacks),
			_queue,
			intentSource: _intents);

		_pipeline = new SystemPipeline(_world);
		_tiles = new MapTileSpawnSystem(_cellMeters);
		_tiles.Load(in map);
		_pipeline.Add(_tiles, 10);
		_cameraFrame = _world.Create(new CameraFrame
		{
			Right = new Vector3(1f, 0f, 0f),     // 屏幕右 = 世界 +X
			Forward = new Vector3(0f, 0f, -1f),  // 屏幕上方 = 世界 -Z（2D 地图上 = 北上）
			Valid = 1,
		});
		_pipeline.Add(new HordeChaseSystem(), 19);
		_pipeline.Add(_intents, 20);
		_pipeline.Add(_assembly, 21);
		_pipeline.Add(_horde, 22);
		_pipeline.Add(new ScreenMoveIntentSystem(_cameraFrame), 99);
		_pipeline.Add(new AiLocomotionSystem(_stats), 100);
		_pipeline.Add(new MoveAimSystem(_stats, _stats), 110);
		_pipeline.Add(new MovementSystem(), 120);
		_collision = new TileCollisionSystem(_tiles, _cellMeters);
		_pipeline.Add(_collision, 130);
		_pipeline.Build();

		_speedMultiplier = ReadSpeedMultiplier();
		_inputProbe = HasCommandLineFlag("--horde-input-probe");
		_collisionProbe = HasCommandLineFlag("--horde-collision-probe");
		_probe = HasCommandLineFlag("--horde-probe") || _inputProbe || _collisionProbe;

		SpawnPlayer(in map);

		if (_probe)
		{
			if (_collisionProbe)
			{
				RunCollisionProbe();
			}
			else if (_inputProbe)
			{
				RunInputProbe();
			}
			else
			{
				RunProbe();
			}
		}
		else
		{
			_curvePanel = new HordeCurvePanel();
			_curvePanel.Bind(_rules, "res://config/horde.json");
			_curvePanel.SetAnchorsPreset(LayoutPreset.RightWide);
			_curvePanel.OffsetLeft = -380f; // arch-ok: 调试面板宽度（UI 布局尺寸）
			_curvePanel.OffsetRight = 0f;
			AddChild(_curvePanel);
		}

		_initialized = true;
	}

	/// <inheritdoc />
	public override void _Process(double delta)
	{
		if (_probe || !_initialized)
		{
			return;
		}

		Step((float)delta * _speedMultiplier);
		RefreshOverlays();
		if (_curvePanel is not null)
		{
			_curvePanel.SetElapsed(_horde.ElapsedSeconds);
		}
	}

	/// <inheritdoc />
	public override void _ExitTree() => _world.Dispose();

	// ─────────────────────────────────────────────────────────────
	// 无头探针
	// ─────────────────────────────────────────────────────────────

	/// <summary>命令行参数里是否带指定开关（与项目其它调试场景同一判定方式）。</summary>
	private static bool HasCommandLineFlag(string flag)
	{
		foreach (string arg in System.Environment.GetCommandLineArgs())
		{
			if (string.Equals(arg, flag, StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>调试倍速：`--horde-speed=N`（1~60，默认 1）。只影响本场景的 _Process 步长，不影响探针。</summary>
	private static float ReadSpeedMultiplier()
	{
		const string prefix = "--horde-speed=";
		foreach (string arg in System.Environment.GetCommandLineArgs())
		{
			if (!arg.StartsWith(prefix, StringComparison.Ordinal))
			{
				continue;
			}
			if (float.TryParse(arg.Substring(prefix.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
				&& value >= 1f && value <= 60f) // arch-ok: 调试倍速范围
			{
				return value;
			}
		}
		return 1f;
	}

	/// <summary>固定步长跑满 600 秒，按检查点核对群潮存活/累计生成与曲线推演一致；全部通过才打 <c>ok=True</c>。</summary>
	private void RunProbe()
	{
		// 先走一个零步长，让玩家实体落地（t=0 的标记必须已经有玩家）。
		Step(0f);

		bool ok = Checkpoint();
		int next = 1;

		for (int tick = 1; tick <= ProbeTicks; tick++)
		{
			Step(ProbeDt);

			if (next < ProbeCheckpointSeconds.Length && tick == ProbeCheckpointSeconds[next] * 60)
			{
				ok &= Checkpoint();
				next++;
			}
		}

		GD.Print("[HordeProbe] ok=" + (ok ? "True" : "False"));
		GetTree().Quit();
	}

	/// <summary>一个检查点：核对群潮存活/累计生成与 min(∫生成速率, maxAlive) 一致，且标记数 = 存活数 + 1，并打印一行。</summary>
	private bool Checkpoint()
	{
		// 生成请求在本帧投递，而装配在下一帧（PreUpdate）；补一次零步长把待装配的排队实体落地，
		// 否则检查点会永远看到「spawned 比 alive 多 1」，那是执行顺序而不是 bug。
		Step(0f);
		RefreshOverlays();

		float t = _horde.ElapsedSeconds;
		int alive = _horde.AliveCount;
		int spawned = _horde.TotalSpawned;
		int markers = _markers.Count;

		float expectedRaw = MathF.Min(
			HordeCumulative.TotalAt(_rules.SpawnRatePerSecond, t),
			_rules.MaxAlive.Evaluate(t));
		int expected = (int)MathF.Floor(expectedRaw);

		// 生成请求本帧投递、下一帧装配，检查点允许 ±1 的装配滞后。
		bool ok = Math.Abs(alive - expected) <= 1
			&& Math.Abs(spawned - expected) <= 1
			&& markers == alive + 1;

		GD.Print(
			"[HordeProbe] t=" + t.ToString("F1", CultureInfo.InvariantCulture)
			+ " monsters=" + alive
			+ " spawned=" + spawned
			+ " power=" + _horde.CurrentPower.ToString("F3", CultureInfo.InvariantCulture)
			+ " markers=" + markers
			+ " ok=" + (ok ? "True" : "False"));

		return ok;
	}

	/// <summary>无头输入探针：注入 W 键推进 30 步，核对玩家确实朝世界 -Z 移动且落在可行走格。</summary>
	private void RunInputProbe()
	{
		// 先走两个零步长，让玩家实体落地（出生请求本帧投递、下一帧装配）。
		Step(0f);
		Step(0f);

		Vector3 before = FindPlayerPosition();

		Input.ActionPress("actor_move_up"); // W = 屏幕上方
		for (int i = 0; i < 30; i++) // arch-ok: 探针时长（诊断用）
		{
			Step(ProbeDt);
		}
		Input.ActionRelease("actor_move_up");
		Step(0f);

		Vector3 after = FindPlayerPosition();
		Vector3 delta = after - before;

		bool moved = delta.Length() > 0.01f; // arch-ok: 位移判据下限（诊断用）
		bool dirOk = delta.Z < 0f; // 按 W 应往世界 -Z 走
		int cx = (int)MathF.Floor(after.X / _cellMeters);
		int cz = (int)MathF.Floor(after.Z / _cellMeters);
		bool walkable = _map.KindAt(cx, cz).IsWalkable();
		bool ok = moved && dirOk && walkable;

		GD.Print(
			"[HordeInputProbe] before=(" + before.X.ToString("F3", CultureInfo.InvariantCulture) + "," + before.Z.ToString("F3", CultureInfo.InvariantCulture) + ")"
			+ " after=(" + after.X.ToString("F3", CultureInfo.InvariantCulture) + "," + after.Z.ToString("F3", CultureInfo.InvariantCulture) + ")"
			+ " delta=(" + delta.X.ToString("F3", CultureInfo.InvariantCulture) + "," + delta.Z.ToString("F3", CultureInfo.InvariantCulture) + ")"
			+ " moved=" + (moved ? "True" : "False")
			+ " dirOk=" + (dirOk ? "True" : "False")
			+ " walkable=" + (walkable ? "True" : "False")
			+ " ok=" + (ok ? "True" : "False"));

		GetTree().Quit();
	}

	/// <summary>
	/// 无头碰撞探针：找一面墙，注入朝墙方向键顶 20 秒，核对玩家全程落在可走格且确有被阻挡帧。
	/// </summary>
	private void RunCollisionProbe()
	{
		// 先走两个零步长，让地块实体与玩家落地（地图本帧摊装、出生请求下一帧装配）。
		Step(0f);
		Step(0f);

		Vector3 start = FindPlayerPosition();
		int sx = (int)MathF.Floor(start.X / _cellMeters);
		int sz = (int)MathF.Floor(start.Z / _cellMeters);

		// 按 [right(+X), left(-X), down(+Z), up(-Z)] 四个方向找墙；
		// 屏幕右 = 世界 +X、屏幕上方 = 世界 -Z（见 CameraFrame），故 +Z 是「下」。
		int[] stepX = { 1, -1, 0, 0 };
		int[] stepZ = { 0, 0, 1, -1 };
		string[] actions = { "actor_move_right", "actor_move_left", "actor_move_down", "actor_move_up" };
		string[] names = { "right", "left", "down", "up" };

		string dir = "none";
		string action = string.Empty;
		bool found = false;
		for (int d = 0; d < 4 && !found; d++)
		{
			int walked = 0;
			for (int s = 1; s <= 16; s++) // arch-ok: 探针找墙半径（诊断用）
			{
				int x = sx + (stepX[d] * s);
				int z = sz + (stepZ[d] * s);
				if (_map.KindAt(x, z).IsWalkable())
				{
					walked++;
					continue;
				}

				// 遇到第一个不可走格：必须至少走过一格可走格，否则玩家已贴着墙、顶不动。
				if (walked >= 1)
				{
					dir = names[d];
					action = actions[d];
					found = true;
				}
				break;
			}
		}

		if (!found)
		{
			GD.Print("[HordeCollisionProbe] dir=none walls=0 allWalkable=True blockedTotal=0 ok=False");
			GetTree().Quit();
			return;
		}

		Input.ActionPress(action);
		bool allWalkable = true;
		int blockedTotal = 0;
		for (int i = 0; i < 1200; i++) // arch-ok: 探针时长（诊断用）
		{
			Step(ProbeDt);
			Vector3 p = FindPlayerPosition();
			int cx = (int)MathF.Floor(p.X / _cellMeters);
			int cz = (int)MathF.Floor(p.Z / _cellMeters);
			if (!_map.KindAt(cx, cz).IsWalkable())
			{
				allWalkable = false;
			}
			blockedTotal += _collision.BlockedCount;
		}
		Input.ActionRelease(action);
		Step(0f);

		Vector3 final = FindPlayerPosition();
		bool ok = allWalkable && blockedTotal > 0;

		GD.Print(
			"[HordeCollisionProbe] dir=" + dir
			+ " walls=1"
			+ " allWalkable=" + (allWalkable ? "True" : "False")
			+ " blockedTotal=" + blockedTotal
			+ " final=(" + final.X.ToString("F3", CultureInfo.InvariantCulture)
			+ "," + final.Z.ToString("F3", CultureInfo.InvariantCulture) + ")"
			+ " ok=" + (ok ? "True" : "False"));

		GetTree().Quit();
	}

	/// <summary>玩家（Team == Player）的位置；找不到返回 <see cref="Vector3.Zero"/>。</summary>
	private Vector3 FindPlayerPosition()
	{
		Vector3 found = Vector3.Zero;
		bool has = false;
		_world.Query<ActorIdentity, Transform3>().ForEach(
			(Span<ActorIdentity> identities, Span<Transform3> transforms) =>
			{
				if (has)
				{
					return;
				}
				for (int i = 0; i < identities.Length; i++)
				{
					if (identities[i].Team != TeamId.Player)
					{
						continue;
					}
					found = transforms[i].Position;
					has = true;
					return;
				}
			});
		return found;
	}

	// ─────────────────────────────────────────────────────────────
	// 一帧
	// ─────────────────────────────────────────────────────────────

	/// <summary>推进一帧 ECS 管线并绑定新实体的数值视图。</summary>
	private void Step(float deltaTime)
	{
		_pipeline.Execute(deltaTime);
		_world.Commands.Flush();
		BindStatViews();
	}

	/// <summary>把本帧新装配的实体映射到折叠数值视图（下游移动/AI 系统按实体读数值）。</summary>
	private void BindStatViews()
	{
		IReadOnlyList<Entity> assembled = _assembly.LastAssembled;
		for (int i = 0; i < assembled.Count; i++)
		{
			Entity entity = assembled[i];
			if (_views.ContainsKey(entity) || !_world.TryGet(entity, out ActorIdentity identity))
			{
				continue;
			}

			ActorDefinition? definition = _content.Definitions.Get(identity.DefinitionSlot);
			if (definition is not null)
			{
				_views[entity] = _content.StatPacks.Compose(definition.StatPackageIds);
			}
		}
	}

	/// <summary>刷新标记与 HUD（玩家 = 绿点，群潮怪 = 红点，大小/红度随强度）。</summary>
	private void RefreshOverlays()
	{
		_markers.Clear();
		_hasPlayer = false;

		_world.Query<ActorIdentity, Transform3>().ForEach(
			(Span<ActorIdentity> identities, Span<Transform3> transforms) =>
			{
				for (int i = 0; i < identities.Length; i++)
				{
					if (identities[i].Team != TeamId.Player)
					{
						continue;
					}

					_playerPosition = transforms[i].Position;
					_hasPlayer = true;
					_markers.Add(ToMarker(transforms[i].Position, PlayerMarkerRadiusCells, PlayerMarkerColor));
					return;
				}
			});

		_world.Query<HordeTag, Transform3>().ForEach(
			(Span<HordeTag> tags, Span<Transform3> transforms) =>
			{
				for (int i = 0; i < tags.Length; i++)
				{
					float power = tags[i].Power;
					float radius = MonsterMarkerRadiusBaseCells + (MonsterMarkerRadiusPerPower * power); // arch-ok: 2D 标记视觉参数
					float distance = Vector3.Distance(transforms[i].Position, _playerPosition);
					bool inRange = _hasPlayer && HordeVisibility.IsInRange(distance, _rules.RevealRadiusMeters);

					Color color;
					if (inRange)
					{
						float red = MathF.Min(1f, MonsterMarkerRedBase + (MonsterMarkerRedPerPower * power)); // arch-ok: 2D 标记视觉参数
						color = new Color(red, 0.08f, 0.08f); // arch-ok: 2D 标记视觉参数
					}
					else
					{
						color = MonsterMarkerColorFar;
					}
					_markers.Add(ToMarker(transforms[i].Position, radius, color));
				}
			});

		if (_hasPlayer)
		{
			_view.SetVisibilityCircle(
				_playerPosition.X / _cellMeters,
				_playerPosition.Z / _cellMeters,
				_rules.RevealRadiusMeters / _cellMeters);
		}
		else
		{
			_view.ClearVisibilityCircle();
		}

		_view.SetMarkers(_markers);
		_view.SetHud(BuildHud());
	}

	private MapMarker ToMarker(Vector3 position, float radiusCells, Color color)
	{
		return new MapMarker(position.X / _cellMeters, position.Z / _cellMeters, radiusCells, color);
	}

	private string BuildHud()
	{
		float t = _horde.ElapsedSeconds;
		string hud = string.Format(
			CultureInfo.InvariantCulture,
			"t={0:F1}s  monsters={1}  spawned={2}  spawn={3:F2}/s  power=x{4:F2}",
			t,
			_horde.AliveCount,
			_horde.TotalSpawned,
			_rules.SpawnRatePerSecond.Evaluate(t),
			_horde.CurrentPower);
		if (_rules.TotalWeight <= 0)
		{
			hud += "  pool=EMPTY(不刷怪)";
		}
		return hud;
	}

	// ─────────────────────────────────────────────────────────────
	// 场景启动
	// ─────────────────────────────────────────────────────────────

	/// <summary>在起始房中心投放玩家（阵营 = Player，操控 = 玩家输入；本场景没有输入源，玩家站着不动）。</summary>
	private void SpawnPlayer(in DungeonMap map)
	{
		int slot = _content.Definitions.SlotOf(CharacterContentSet.HeroDefaultVariantId);
		if (slot < 0)
		{
			GD.PushError("[HordeSim2D] 找不到玩家角色定义（" + CharacterContentSet.HeroDefaultVariantId + "）。");
			return;
		}

		(int cellX, int cellZ) = StartRoomCenter(in map);
		var position = new Vector3((cellX + 0.5f) * _cellMeters, 0f, (cellZ + 0.5f) * _cellMeters); // arch-ok: 格中心换算
		_queue.Enqueue(new ActorSpawnRequest(
			slot,
			position,
			teamOverride: TeamId.Player,
			controlOverride: ControlScheme.PlayerInput));
	}

	/// <summary>起始房中心格（地图坐标）；没有起始房时退回地图中心。</summary>
	private static (int X, int Z) StartRoomCenter(in DungeonMap map)
	{
		RoomPlan[]? rooms = map.Layout.Rooms;
		if (rooms is not null)
		{
			for (int i = 0; i < rooms.Length; i++)
			{
				if (rooms[i].Category == RoomCategory.Start)
				{
					return map.RoomCenter(in rooms[i]);
				}
			}
		}

		return (map.Width / 2, map.Height / 2);
	}

	/// <summary>按配置生成地图（不摆物件：本场景只关心可行走格与房间归属）。</summary>
	private DungeonMap BuildMap()
	{
		int seed = DungeonGenerationPreset.MakeSeed(
			_generationRules.SceneSizeDefault,
			_generationRules.FusePercentDefault,
			0); // arch-ok: 重掷计数固定 0（调试场景每次同一张图）
		DungeonGenerationPlan plan = DungeonGenerationPreset.For(
			seed,
			_generationRules.SceneSizeDefault,
			_generationRules.FusePercentDefault,
			_generationRules);
		plan.Dungeon.Validate();

		IRandomProvider random = new DeterministicRandom(seed);
		var planner = new FreeSizeRoomDungeonPlanner(random, RoomPlannerParts.DefaultCategories());
		DungeonLayout layout = planner.Plan(plan.Dungeon, seed, new DungeonGeneration(1)); // arch-ok: 调试场景的世代号（非玩法数值）
		return DungeonMapBuilder.Build(in layout, seed, plan.Map);
	}

	private static HordeRules LoadHordeRules()
	{
		const string path = "res://config/horde.json";
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file is null)
		{
			throw new InvalidOperationException("读不到群潮参数：" + path + "（错误：" + FileAccess.GetOpenError() + "）。");
		}

		HordeRules rules = HordeRules.Parse(file.GetAsText());
		rules.Validate();
		return rules;
	}

	private static DungeonGenerationRules LoadGenerationRules()
	{
		const string path = "res://config/dungeon_generation.json";
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file is null)
		{
			throw new InvalidOperationException("读不到地牢生成参数：" + path + "（错误：" + FileAccess.GetOpenError() + "）。");
		}

		DungeonGenerationRules rules = DungeonGenerationRules.Parse(file.GetAsText());
		rules.Validate();
		return rules;
	}

	/// <summary>「实体 → 折叠数值视图」的接缝（与宿主读取器同形，生产数据来自数值包）。</summary>
	private sealed class StatReader : IActorStatReader, IMoveStatReader, IAimStatReader
	{
		private readonly Dictionary<Entity, IReadOnlyStatView> _views;

		public StatReader(Dictionary<Entity, IReadOnlyStatView> views) => _views = views;

		public float Read(Entity entity, StatId stat, float fallback) =>
			_views.TryGetValue(entity, out IReadOnlyStatView? view) ? view.Get(stat) : fallback;

		public bool HasStats(Entity entity) => _views.ContainsKey(entity);

		public float MoveSpeed(Entity entity, float fallback) => Read(entity, StatId.MoveSpeed, fallback);

		public float MoveSpeedMul(Entity entity, float fallback) => Read(entity, StatId.MoveSpeedMul, fallback);

		// 2D 调试场景不做起步/转向惯性：响应时间为 0 = 立刻到位（手感参数，不是玩法数值）。
		public float AccelerationSeconds(Entity entity, float fallback) => 0f; // arch-ok: 调试场景的瞬时响应

		public float TurnResponseSeconds(Entity entity, float fallback) => 0f; // arch-ok: 调试场景的瞬时响应

		public float AimRangeMeters(Entity entity, float fallback) => 18f; // arch-ok: T210 冻结自 first_hero_base
	}
}
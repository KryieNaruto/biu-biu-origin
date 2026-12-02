using System;
using System.Collections.Generic;
using Godot;
using Game.Core.Ecs;

namespace Game.Host.Debug;

/// <summary>
/// **命中体积调试可视化**：把 ECS 世界里的每个 <see cref="Hurtbox"/> 画成半透明几何体。
/// <para>
/// 角色（<c>Height &gt; 0</c>）画成亮绿胶囊：<b>脚底 → 头顶</b>，中心在
/// <c>Position.Y + Height * 0.5</c>，高度 <c>Height</c>，水平半径 <c>Radius</c>；
/// 子弹/纯球体（<c>Height &lt;= 0</c>）画成橙红小球。
/// </para>
/// <para>
/// <b>为什么穿透常驻最前</b>：调试命中范围时，胶囊被模型或墙挡住就等于没画。
/// 材质关掉深度测试并抬高校验优先级，让它在任何几何体之上可见。
/// </para>
/// <para>
/// <b>边界</b>：本类只读 ECS 数据、只创建表现节点，<b>不参与任何结算</b>；
/// 只在 debug 场景里由宿主接线（<c>G</c> 键切换可见性）。
/// </para>
/// </summary>
public sealed partial class HurtboxDebugView : Node3D
{
	/// <summary>每个受击盒一帧的快照（从 ECS 读出来后立即脱离 span 生命周期）。</summary>
	private readonly struct ShapeInfo
	{
		public readonly System.Numerics.Vector3 Center;
		public readonly float Radius;
		public readonly float Height;

		public ShapeInfo(System.Numerics.Vector3 center, float radius, float height)
		{
			Center = center;
			Radius = radius;
			Height = height;
		}
	}

	/// <summary>ECS 世界（<see cref="Initialize"/> 传入；<see cref="Dispose"/> 置空）。</summary>
	private World? _world;

	/// <summary>受击盒查询（首次 <see cref="Tick"/> 懒创建）。</summary>
	private Query? _query;
	private bool _queryReady;

	/// <summary>本帧收集到的形状快照（每帧先清空，避免分配）。</summary>
	private readonly List<ShapeInfo> _shapes = new();

	/// <summary>当前复用的表现节点（多出来的一律隐藏，不销毁）。</summary>
	private readonly List<MeshInstance3D> _active = new();

	// 共享网格：单位尺寸，靠节点的 Scale 表达每个受击盒的大小。
	private CylinderMesh? _capsuleMesh;
	private SphereMesh? _sphereMesh;
	private StandardMaterial3D? _capsuleMaterial;
	private StandardMaterial3D? _sphereMaterial;

	/// <summary>本帧追踪到的受击盒总数。</summary>
	public int TrackedCount { get; private set; }

	/// <summary>本帧画出的胶囊数（角色）。</summary>
	public int CapsuleCount { get; private set; }

	/// <summary>本帧画出的小球数（子弹/纯球体）。</summary>
	public int SphereCount { get; private set; }

	/// <summary>绑定 ECS 世界并建共享网格/材质。</summary>
	public void Initialize(World world)
	{
		_world = world;

		// 单位圆柱：高度 1、半径 1，节点 Scale 缩放成 (Radius, Height, Radius)。
		_capsuleMesh = new CylinderMesh
		{
			TopRadius = 1f,
			BottomRadius = 1f,
			Height = 1f,
			RadialSegments = 24,
			Rings = 1,
		};

		// 单位球：Radius=1 时 Diameter=2。
		_sphereMesh = new SphereMesh
		{
			Radius = 1f,
			Height = 2f,
			RadialSegments = 24,
			Rings = 12,
		};

		_capsuleMaterial = MakeOverlayMaterial(new Color(0.1f, 1f, 0.35f, 0.22f));
		_sphereMaterial = MakeOverlayMaterial(new Color(1f, 0.45f, 0.1f, 0.5f));
	}

	/// <summary>常驻最前的半透明材质：无光照、双面、关深度测试。</summary>
	private static StandardMaterial3D MakeOverlayMaterial(Color albedo)
	{
		return new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = albedo,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			NoDepthTest = true,
			DisableReceiveShadows = true,
			// 127 是 Godot 的 RENDER_PRIORITY_MAX，调试层要压在最上面；写 200 会在运行期报越界。
			RenderPriority = 127,
		};
	}

	/// <summary>每帧刷新：读一遍受击盒 → 按顺序复用节点画成胶囊/小球。</summary>
	public void Tick()
	{
		if (_world is null)
		{
			return;
		}

		if (!_queryReady)
		{
			_query = _world.Query<Hurtbox, Transform3>();
			_queryReady = true;
		}
		if (_query is null)
		{
			return;
		}

		_shapes.Clear();
		_query.ForEach<Hurtbox, Transform3>((Span<Hurtbox> hurtboxes, Span<Transform3> transforms) =>
		{
			for (int i = 0; i < hurtboxes.Length; i++)
			{
				_shapes.Add(new ShapeInfo(transforms[i].Position, hurtboxes[i].Radius, hurtboxes[i].Height));
			}
		});

		int capsules = 0;
		int spheres = 0;
		int used = 0;

		for (int i = 0; i < _shapes.Count; i++)
		{
			ShapeInfo shape = _shapes[i];
			MeshInstance3D node = AcquireNode(used);
			node.Visible = true;

			Vector3 center = new(shape.Center.X, shape.Center.Y, shape.Center.Z);
			if (shape.Height > 0f)
			{
				// 胶囊：中心抬到身体高度一半，Scale = (半径, 高度, 半径)。
				node.Mesh = _capsuleMesh;
				node.MaterialOverride = _capsuleMaterial;
				node.Position = center + (Vector3.Up * (shape.Height * 0.5f));
				node.Scale = new Vector3(shape.Radius, shape.Height, shape.Radius);
				capsules++;
			}
			else
			{
				// 小球：半径下限保证极小受击盒仍可见。
				float radius = MathF.Max(shape.Radius, 0.03f);
				node.Mesh = _sphereMesh;
				node.MaterialOverride = _sphereMaterial;
				node.Position = center;
				node.Scale = new Vector3(radius, radius, radius);
				spheres++;
			}

			used++;
		}

		// 多余的节点隐藏起来（不销毁，下一帧可能又需要）。
		for (int i = used; i < _active.Count; i++)
		{
			_active[i].Visible = false;
		}

		TrackedCount = _shapes.Count;
		CapsuleCount = capsules;
		SphereCount = spheres;
	}

	/// <summary>取第 <paramref name="index"/> 个节点；不够就新建并挂到自身。</summary>
	private MeshInstance3D AcquireNode(int index)
	{
		while (_active.Count <= index)
		{
			MeshInstance3D node = new()
			{
				Name = "HurtboxDebug_" + _active.Count,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(node);
			_active.Add(node);
		}
		return _active[index];
	}

	/// <summary>释放所有表现节点并断开世界引用。</summary>
	public new void Dispose()
	{
		foreach (MeshInstance3D node in _active)
		{
			node.QueueFree();
		}
		_active.Clear();
		_shapes.Clear();
		_world = null;
		_query = null;
		_queryReady = false;
	}
}
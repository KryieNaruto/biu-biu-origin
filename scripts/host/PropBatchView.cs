using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Core.Ecs;
using Game.Spawn.Rooms;

namespace Game.Host;

/// <summary>
/// 把 ECS 里的「地图物件实体」批量画成方块：读 <c>&lt;MapProp, PropStyle, Transform3&gt;</c>，
/// 按 <see cref="PropStyle"/> 的视觉三元组（颜色 + 高度 + 是否下沉）分桶，每种样式一个
/// <see cref="MultiMeshInstance3D"/>。
/// <para>
/// <b>与 <see cref="TileBatchView"/> 的差异</b>：地块恒为 1×1 格，物件有 <see cref="MapProp.Width"/> /
/// <see cref="MapProp.Depth"/> 的 footprint（占多格）。用<b>实例变换的非均匀缩放</b>把一格 BoxMesh
/// 横向拉成 footprint，几何仍按格尺寸建，桶内共享同一份 mesh/材质。
/// </para>
/// <para>
/// <b>版本没变就不重建</b>：同 <see cref="TileBatchView"/>——重建是 O(物件数) 的清空+重生成，
/// 地图只在换图时变（<see cref="MapPropSpawnSystem.Version"/> 每次 <c>Load</c> 加 1）。
/// </para>
/// </summary>
public sealed class PropBatchView : IDisposable
{
	private readonly World _world;
	private readonly Node3D _root;
	private readonly float _cellMeters;
	private readonly List<MultiMeshInstance3D> _owned = new();
	private readonly Dictionary<uint, int> _lastColorCounts = new();

	/// <summary>最近一次重建对应的物件版本；初值 -1 保证首次 <see cref="Sync"/> 一定重建。</summary>
	public int LastVersion { get; private set; } = -1;

	/// <summary>最近一次重建写入的物件实例总数（应等于 ECS 物件实体数）。</summary>
	public int LastPropCount { get; private set; }

	/// <summary>最近一次重建建立的 MultiMesh 数（= 出现过的不同样式数）。</summary>
	public int LastBucketCount { get; private set; }

	/// <summary>创建视图。</summary>
	/// <param name="world">数据源世界。</param>
	/// <param name="root">实例节点的父节点（生命周期由调用方负责）。</param>
	/// <param name="cellMeters">每格边长（米），必须为正数。</param>
	/// <exception cref="ArgumentNullException"><paramref name="world"/> 或 <paramref name="root"/> 为 null。</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="cellMeters"/> 非正或为 NaN。</exception>
	public PropBatchView(World world, Node3D root, float cellMeters)
	{
		if (world is null)
		{
			throw new ArgumentNullException(nameof(world));
		}
		if (root is null)
		{
			throw new ArgumentNullException(nameof(root));
		}
		if (cellMeters <= 0f || float.IsNaN(cellMeters))
		{
			throw new ArgumentOutOfRangeException(nameof(cellMeters), cellMeters, "格边长必须为正数。");
		}

		_world = world;
		_root = root;
		_cellMeters = cellMeters;
	}

	/// <summary>
	/// 与物件版本同步：版本与存活数量都没变直接 return，否则清空并重建。
	/// <para>
	/// 物件被回收（<c>PropReclaimSystem</c> 销毁实体）不会改变地图版本，所以还必须比对存活数量，
	/// 否则视图会残留已销毁物件的方块。
	/// </para>
	/// </summary>
	/// <param name="propVersion">当前物件版本（<see cref="MapPropSpawnSystem.Version"/>）。</param>
	public void Sync(int propVersion)
	{
		int live = CountProps();
		if (propVersion == LastVersion && live == LastPropCount)
		{
			return;
		}
		LastVersion = propVersion;
		Rebuild();
	}

	/// <summary>当前活着的 <c>&lt;MapProp, PropStyle&gt;</c> 实例数。</summary>
	private int CountProps()
	{
		int count = 0;
		_world.Query<MapProp, PropStyle>().ForEach(
			(Span<MapProp> props, Span<PropStyle> styles) =>
			{
				count += props.Length;
			});
		return count;
	}

	/// <summary>形如 <c>props=12 buckets=3 colors=#8C8C99:8,#595966:4</c>（颜色十六进制串排序）。</summary>
	public string Describe()
	{
		var colors = new List<uint>(_lastColorCounts.Keys);
		colors.Sort((a, b) => string.CompareOrdinal(HexFor(a), HexFor(b)));

		var parts = new List<string>(colors.Count);
		for (int i = 0; i < colors.Count; i++)
		{
			parts.Add(HexFor(colors[i]) + ":" + _lastColorCounts[colors[i]].ToString(CultureInfo.InvariantCulture));
		}

		return "props=" + LastPropCount.ToString(CultureInfo.InvariantCulture)
			+ " buckets=" + LastBucketCount.ToString(CultureInfo.InvariantCulture)
			+ " colors=" + string.Join(",", parts);
	}

	/// <summary>清空已建节点与统计，并把版本重置为 -1（下次 <see cref="Sync"/> 会重建）。</summary>
	public void Clear()
	{
		RemoveNodes();
		ResetStats();
		LastVersion = -1;
	}

	/// <inheritdoc />
	public void Dispose() => Clear();

	private void Rebuild()
	{
		RemoveNodes();
		ResetStats();

		// 桶键 = 视觉三元组；值 = 每个实例的位置 + footprint。
		var byStyle = new Dictionary<(uint Rgba, float Height, bool Sunken), List<Instance>>();
		_world.Query<MapProp, PropStyle, Transform3>().ForEach(
			(Span<MapProp> props, Span<PropStyle> styles, Span<Transform3> transforms) =>
			{
				for (int i = 0; i < props.Length; i++)
				{
					PropStyle style = styles[i];

					// 高度来自数据；非正或 NaN 时退化为极薄板，保证方块仍然可见、不出现零厚面片。
					float height = style.HeightMeters;
					if (!(height > 0f) || float.IsNaN(height))
					{
						height = _cellMeters * 0.01f; // arch-ok: 几何退化保护（非玩法数值）
					}

					var key = (style.ColorRgba, height, style.Sunken);
					if (!byStyle.TryGetValue(key, out List<Instance>? list))
					{
						list = new List<Instance>();
						byStyle[key] = list;
					}

					// 位置取 ECS 的 Transform3（footprint 中心），再按「下沉」语义把方块贴到 y=0 的一侧。
					float y = transforms[i].Position.Y + (style.Sunken ? -height * 0.5f : height * 0.5f);
					list.Add(new Instance(
						new Vector3(transforms[i].Position.X, y, transforms[i].Position.Z),
						props[i].Width,
						props[i].Depth));
				}
			});

		foreach (KeyValuePair<(uint Rgba, float Height, bool Sunken), List<Instance>> pair in byStyle)
		{
			if (pair.Value.Count == 0)
			{
				continue;
			}

			MultiMeshInstance3D instance = CreateBucket(pair.Key, pair.Value);
			_root.AddChild(instance);
			_owned.Add(instance);

			LastPropCount += pair.Value.Count;
			LastBucketCount++;

			uint rgba = pair.Key.Rgba;
			_lastColorCounts[rgba] = (_lastColorCounts.TryGetValue(rgba, out int count) ? count : 0) + pair.Value.Count;
		}
	}

	private MultiMeshInstance3D CreateBucket((uint Rgba, float Height, bool Sunken) key, List<Instance> instances)
	{
		var mesh = new BoxMesh
		{
			Size = new Vector3(_cellMeters, key.Height, _cellMeters),
		};
		mesh.Material = new StandardMaterial3D
		{
			AlbedoColor = ToColor(key.Rgba),
		};

		var multiMesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = mesh,
			InstanceCount = instances.Count,
		};

		for (int i = 0; i < instances.Count; i++)
		{
			Instance inst = instances[i];
			// 横向非均匀缩放：一格 BoxMesh 拉成 Width×Depth 格的 footprint；高度已由 mesh 决定。
			Basis basis = Basis.Identity.Scaled(new Vector3(inst.Width, 1f, inst.Depth));
			multiMesh.SetInstanceTransform(i, new Transform3D(basis, inst.Position));
		}

		return new MultiMeshInstance3D
		{
			Name = "Props_" + key.Rgba.ToString("X8", CultureInfo.InvariantCulture)
				+ "_h" + key.Height.ToString("0.###", CultureInfo.InvariantCulture)
				+ (key.Sunken ? "_sunken" : string.Empty),
			Multimesh = multiMesh,
		};
	}

	/// <summary>0xRRGGBBAA → Godot Color（0..1 浮点，sRGB 直出）。</summary>
	private static Color ToColor(uint rgba) => new(
		((rgba >> 24) & 0xFF) / 255f,
		((rgba >> 16) & 0xFF) / 255f,
		((rgba >> 8) & 0xFF) / 255f,
		(rgba & 0xFF) / 255f);

	/// <summary>统计展示用的颜色串（#RRGGBB，忽略 Alpha）。</summary>
	private static string HexFor(uint rgba)
		=> "#" + ((rgba >> 8) & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

	private void RemoveNodes()
	{
		for (int i = 0; i < _owned.Count; i++)
		{
			MultiMeshInstance3D node = _owned[i];
			if (!GodotObject.IsInstanceValid(node))
			{
				continue;
			}
			if (node.GetParent() == _root)
			{
				_root.RemoveChild(node);
			}
			node.Free();
		}
		_owned.Clear();
	}

	private void ResetStats()
	{
		LastPropCount = 0;
		LastBucketCount = 0;
		_lastColorCounts.Clear();
	}

	/// <summary>一个待绘制的物件实例：位置 + footprint 尺寸（格）。</summary>
	private readonly struct Instance
	{
		public Instance(Vector3 position, int width, int depth)
		{
			Position = position;
			Width = width;
			Depth = depth;
		}

		public Vector3 Position { get; }
		public int Width { get; }
		public int Depth { get; }
	}
}
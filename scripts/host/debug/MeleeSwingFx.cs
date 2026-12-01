using System;
using System.Collections.Generic;
using Game.Core.Ecs;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 近战挥击的**占位表现**：把 <see cref="CharacterSession.CollectMeleeSwingVisuals"/> 给出的每一份快照
/// 画成一块贴地的半透明面片（俯视相机下就是挥击的扇形/矩形足迹）。
/// <para>
/// 一个实体在判定窗口内复用同一块面片；窗口结束当帧回收（<c>QueueFree</c>）。<see cref="SwingCount"/> 记录
/// 「新出现了一次挥击」的次数，供 headless 探针断言「面片真的画过」，不靠人看截图。
/// </para>
/// <para>
/// 尺寸/颜色/抬升全部是表现参数；方向对齐到 <see cref="MeleeSwingInfo.Direction"/>（局部 +Z = 长度方向）。
/// </para>
/// </summary>
public sealed partial class MeleeSwingFx : Node3D
{
	/// <summary>本帧快照缓冲（复用，稳态零分配）。</summary>
	private readonly List<MeleeSwingInfo> _buffer = new();

	/// <summary>实体 → 面片条目。</summary>
	private readonly Dictionary<Entity, Entry> _entries = new();

	/// <summary>本帧要回收的实体（遍历字典时不能改它，先收集再删）。</summary>
	private readonly List<Entity> _reap = new();

	/// <summary>累计「新出现一次挥击」的次数（headless 探针读它）。</summary>
	public int SwingCount { get; private set; }

	/// <summary>按会话本帧的挥击快照刷新面片（调用方在 <c>CharacterSession.Tick</c> 之后每帧调一次）。</summary>
	/// <param name="session">人物会话（只读它的挥击快照，不反写玩法状态）。</param>
	public void Refresh(CharacterSession session)
	{
		session.CollectMeleeSwingVisuals(_buffer);

		// 先把全部条目标记为「本帧未出现」，下面出现的再打开 —— 这样回收只靠一个标志位判断。
		foreach (KeyValuePair<Entity, Entry> pair in _entries)
		{
			pair.Value.WasVisible = false;
		}

		for (int i = 0; i < _buffer.Count; i++)
		{
			MeleeSwingInfo info = _buffer[i];
			if (!_entries.TryGetValue(info.Entity, out Entry? entry))
			{
				entry = CreateEntry();
				_entries[info.Entity] = entry;
			}

			bool wasVisible = entry.WasVisible;
			entry.WasVisible = true;
			Apply(entry.Mesh, in info);

			if (!wasVisible)
			{
				// 上一帧没有 → 这是新的一次挥击（首次出现也算）。
				SwingCount++;
			}
		}

		_reap.Clear();
		foreach (KeyValuePair<Entity, Entry> pair in _entries)
		{
			if (!pair.Value.WasVisible)
			{
				_reap.Add(pair.Key);
			}
		}

		for (int i = 0; i < _reap.Count; i++)
		{
			if (_entries.TryGetValue(_reap[i], out Entry? entry))
			{
				entry.Mesh.QueueFree();
				_entries.Remove(_reap[i]);
			}
		}
	}

	/// <summary>建一块挥击面片（PlaneMesh 贴地、无光照半透明、关背面剔除与深度测试，俯视下始终可见）。</summary>
	private Entry CreateEntry()
	{
		PlaneMesh plane = new() { Size = new Vector2(1f, 1f) }; // arch-ok: 占位面片表现参数（初始尺寸，逐帧覆盖）
		StandardMaterial3D material = new()
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(1f, 0.85f, 0.35f, 0.35f), // arch-ok: 占位面片表现参数（颜色）
			NoDepthTest = true,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		MeshInstance3D instance = new()
		{
			Name = "MeleeSwing",
			Mesh = plane,
			MaterialOverride = material,
		};
		instance.Visible = true;
		AddChild(instance);
		return new Entry(instance);
	}

	/// <summary>把一份快照写进节点：尺寸、方向、贴地抬升。</summary>
	private static void Apply(MeshInstance3D node, in MeleeSwingInfo info)
	{
		if (node.Mesh is PlaneMesh plane)
		{
			plane.Size = new Vector2(info.Width, info.Range);
		}

		Vector3 direction = new(info.Direction.X, info.Direction.Y, info.Direction.Z);
		Vector3 position = new(info.Position.X, info.Position.Y, info.Position.Z);
		node.Position = position
			+ (direction * (info.Range * 0.5f))
			+ new Vector3(0f, 0.06f, 0f); // arch-ok: 占位面片表现参数（贴地抬升，避免与地板 Z-fighting）
		node.Rotation = new Vector3(0f, MathF.Atan2(direction.X, direction.Z), 0f);
		node.Scale = Vector3.One;
		node.Visible = true;
		_ = info.Progress;
	}

	/// <summary>一个实体的面片条目。</summary>
	private sealed class Entry
	{
		public readonly MeshInstance3D Mesh;

		/// <summary>上一帧是否出现过（用于判定「新一次挥击」与回收）。</summary>
		public bool WasVisible;

		public Entry(MeshInstance3D mesh) => Mesh = mesh;
	}
}
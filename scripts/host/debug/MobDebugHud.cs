using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Core.Ecs;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 怪物调试 HUD：在每只怪物的头顶画「定义 id + 当前/最大血量 + 血条」。
/// <para>
/// <b>纯表现层</b>：本类只读 <see cref="CharacterSession.CollectMonsterDebugInfo"/> 给出的快照，
/// 不碰 ECS、不写任何玩法状态。节点按实体复用——同一只怪物只建一次标签/条，
/// 之后每帧只改文本与缩放，退出视野（死亡/离场）时才 <see cref="Node.QueueFree"/>。
/// </para>
/// <para>
/// 数字（宽度/字号/高度偏移/颜色）全部是调试 HUD 的表现参数，不是玩法数值；
/// 血量本身来自 <c>Health</c> 组件，这里只负责显示。
/// </para>
/// </summary>
public sealed partial class MobDebugHud : Node3D
{
	private const float BarWidth = 1.2f; // arch-ok: 调试 HUD 表现参数（血条宽度）
	private const float BarHeight = 0.1f; // arch-ok: 调试 HUD 表现参数（血条高度）
	private const float LabelYOffset = 0.25f; // arch-ok: 调试 HUD 表现参数（标签相对头顶的抬升）
	private const float HeadOffset = 0.35f; // arch-ok: 调试 HUD 表现参数（整体相对受击盒顶的抬升）
	private const float FillZOffset = -0.001f; // arch-ok: 调试 HUD 表现参数（填充条前移，避免与背景 z-fighting）
	private const int LabelFontSize = 48; // arch-ok: 调试 HUD 表现参数（标签字号）
	private const float LabelPixelSize = 0.004f; // arch-ok: 调试 HUD 表现参数（标签像素尺寸）
	private const int LabelOutlineSize = 12; // arch-ok: 调试 HUD 表现参数（标签描边）

	private static readonly Color BackgroundColor = new(0.05f, 0.05f, 0.08f, 0.85f); // arch-ok: 调试 HUD 表现参数（血条底色）
	private static readonly Color FillColor = new(0.9f, 0.15f, 0.15f, 0.95f); // arch-ok: 调试 HUD 表现参数（血条填充色）

	private readonly Dictionary<Entity, Entry> _entries = new();
	private readonly List<MonsterDebugInfo> _buffer = new();
	private readonly HashSet<Entity> _seen = new();
	private readonly List<Entity> _stale = new();
	private string _lastSignature = string.Empty;

	/// <summary>从会话采集怪物快照并刷新头顶 HUD（每帧调用）。</summary>
	/// <param name="session">人物会话（其世界里的怪物会被逐只显示）。</param>
	public void Refresh(CharacterSession session)
	{
		if (session is null)
		{
			return;
		}

		session.CollectMonsterDebugInfo(_buffer);
		_seen.Clear();

		for (int i = 0; i < _buffer.Count; i++)
		{
			MonsterDebugInfo info = _buffer[i];
			_seen.Add(info.Entity);

			if (!_entries.TryGetValue(info.Entity, out Entry? entry) || entry is null)
			{
				entry = CreateEntry();
				_entries[info.Entity] = entry;
			}

			entry.Root.Position = new Vector3(
				info.Position.X,
				info.Position.Y + info.Height + HeadOffset,
				info.Position.Z);
			entry.Label.Text = string.Concat(
				info.Name, "  ",
				Ceil(info.Hp).ToString(CultureInfo.InvariantCulture), "/",
				Ceil(info.MaxHp).ToString(CultureInfo.InvariantCulture));

			float ratio = info.MaxHp > 0f ? Math.Clamp(info.Hp / info.MaxHp, 0f, 1f) : 0f;
			entry.BarFill.Scale = new Vector3(ratio, 1f, 1f);
			// 缩放以节点原点为中心：把中心按剩余比例左移，左边缘才不会跟着缩。
			entry.BarFill.Position = new Vector3(-(1f - ratio) * entry.BarWidth * 0.5f, 0f, FillZOffset);
			entry.Root.Visible = true;
		}

		RemoveStaleEntries();
		LogSignatureIfChanged();
	}

	/// <summary>清理本帧不再出现的怪物（已死亡/离场）。</summary>
	private void RemoveStaleEntries()
	{
		_stale.Clear();
		foreach (KeyValuePair<Entity, Entry> pair in _entries)
		{
			if (!_seen.Contains(pair.Key))
			{
				_stale.Add(pair.Key);
			}
		}

		for (int i = 0; i < _stale.Count; i++)
		{
			Entry entry = _entries[_stale[i]];
			entry.Root.QueueFree();
			_entries.Remove(_stale[i]);
		}
	}

	/// <summary>怪物集合（数量/名字）变化时打一行日志，作为无头验收证据。</summary>
	private void LogSignatureIfChanged()
	{
		List<string> names = new(_buffer.Count);
		for (int i = 0; i < _buffer.Count; i++)
		{
			names.Add(_buffer[i].Name);
		}
		names.Sort(StringComparer.Ordinal);

		string signature = string.Concat(
			names.Count.ToString(CultureInfo.InvariantCulture), "|", string.Join(",", names));
		if (string.Equals(signature, _lastSignature, StringComparison.Ordinal))
		{
			return;
		}

		_lastSignature = signature;
		GD.Print("[MobHud] entries=", _entries.Count, " names=", string.Join(",", names));
	}

	/// <summary>为一只怪物建一组「背景条 + 填充条 + 标签」节点。</summary>
	private Entry CreateEntry()
	{
		Node3D root = new() { Name = "MobInfo" };
		AddChild(root);

		MeshInstance3D background = new()
		{
			Name = "BarBackground",
			Mesh = new QuadMesh { Size = new Vector2(BarWidth, BarHeight) },
			MaterialOverride = MakeBarMaterial(BackgroundColor),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Position = Vector3.Zero,
		};
		root.AddChild(background);

		MeshInstance3D fill = new()
		{
			Name = "BarFill",
			Mesh = new QuadMesh { Size = new Vector2(BarWidth, BarHeight) },
			MaterialOverride = MakeBarMaterial(FillColor),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Position = new Vector3(0f, 0f, FillZOffset),
		};
		root.AddChild(fill);

		Label3D label = new()
		{
			Name = "Label",
			Text = string.Empty,
			FontSize = LabelFontSize,
			PixelSize = LabelPixelSize,
			OutlineSize = LabelOutlineSize,
			Modulate = Colors.White,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			Position = new Vector3(0f, LabelYOffset, 0f),
		};
		root.AddChild(label);

		return new Entry
		{
			Root = root,
			Label = label,
			BarFill = fill,
			BarWidth = BarWidth,
		};
	}

	/// <summary>血条材质：不受光、随相机朝向、半透明。</summary>
	private static StandardMaterial3D MakeBarMaterial(Color color)
	{
		return new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			AlbedoColor = color,
			NoDepthTest = true,
		};
	}

	/// <summary>血量向上取整显示（0.4 显示 1，避免血没掉却看着像 0）。</summary>
	private static int Ceil(float value) => (int)MathF.Ceiling(value);

	/// <summary>一只怪物的复用节点组。</summary>
	private sealed class Entry
	{
		/// <summary>整体根节点（定位到头顶）。</summary>
		public Node3D Root = null!;

		/// <summary>名称 + 血量文本。</summary>
		public Label3D Label = null!;

		/// <summary>血条填充段。</summary>
		public MeshInstance3D BarFill = null!;

		/// <summary>血条宽度（左对齐补偿用）。</summary>
		public float BarWidth;
	}
}
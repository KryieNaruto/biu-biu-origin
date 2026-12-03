using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using GodotControl = Godot.Control;
using Game.Core;
using Game.Data.Content;
using Game.Host;

namespace Game.Host.Ui;

/// <summary>
/// 游戏内「装备界面」（T177）：四分区展示 装备 / 遗物 / 升级选项 / 被动技能，Tab 开关、Esc 关闭。
/// <para>
/// <b>为什么全部 UI 在 C# 里建</b>：四个列表的行数随 <see cref="ProgressionContentTable"/> 变化，
/// 场景文件写死按钮会与「新增一行装备自动出现」冲突（规则7）；这里按内容表循环生成。
/// </para>
/// <para>
/// <b>数据真源</b>：读的是 <see cref="CharacterSession.RunState"/>（本局持有状态）与
/// <see cref="CharacterSession.ActiveAffixIds"/>（当前生效词条），不复制任何 id 或数量。
/// </para>
/// <para>
/// <b>接管 runstate</b>：<see cref="Attach"/> 在会话尚未接管时替它建一份
/// <see cref="ProgressionRunState"/> —— 这样面板在玩家出生前也能挂上，
/// 出生装备由 <see cref="CharacterSession.AttachRunState"/> 继承。
/// </para>
/// </summary>
public sealed partial class EquipmentPanel : CanvasLayer
{
	private const int PanelLayer = 130; // arch-ok: UI 层级（表现参数，压在 HUD 之上），非玩法数值
	private const int MarginSize = 16; // arch-ok: 表现参数（面板内边距），非玩法数值
	private const float ScrollWidth = 900f; // arch-ok: 表现参数（滚动区宽度），非玩法数值
	private const float ScrollHeight = 560f; // arch-ok: 表现参数（滚动区高度），非玩法数值
	private static readonly Color BackdropColor = new(0.02f, 0.03f, 0.05f, 0.78f); // arch-ok: 表现参数（遮罩配色），非玩法数值

	private CharacterSession? _session;
	private GodotControl _root = null!;
	private VBoxContainer _list = null!;
	private bool _open;

	/// <summary>
	/// 在 <paramref name="owner"/> 下挂一个装备面板（同名已存在则直接返回，不重复挂）。
	/// <para>
	/// 若会话尚未接管 runstate 且已有 progression 内容，先替它建一份并
	/// <see cref="CharacterSession.AttachRunState"/>（继承出生装备）。
	/// </para>
	/// </summary>
	/// <param name="owner">面板宿主节点（场景根）。</param>
	/// <param name="session">要读写的角色会话。</param>
	/// <returns>已有的或新建的面板实例。</returns>
	public static EquipmentPanel Attach(Node owner, CharacterSession session)
	{
		if (owner is null)
		{
			throw new ArgumentNullException(nameof(owner));
		}
		if (session is null)
		{
			throw new ArgumentNullException(nameof(session));
		}

		if (owner.GetNodeOrNull<EquipmentPanel>(nameof(EquipmentPanel)) is EquipmentPanel existing)
		{
			return existing;
		}

		ProgressionContentTable? progression = session.ProgressionContent;
		if (session.RunState is null && progression is not null)
		{
			session.AttachRunState(new ProgressionRunState(progression));
		}

		EquipmentPanel panel = new()
		{
			Name = nameof(EquipmentPanel),
			_session = session,
		};
		owner.AddChild(panel);
		return panel;
	}

	/// <inheritdoc />
	public override void _Ready()
	{
		Layer = PanelLayer;
		BuildUi();
	}

	/// <inheritdoc />
	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
		{
			return;
		}

		if (key.Keycode == Key.Tab)
		{
			SetOpen(!_open);
			GetViewport().SetInputAsHandled();
		}
		else if (key.Keycode == Key.Escape && _open)
		{
			SetOpen(false);
			GetViewport().SetInputAsHandled();
		}
	}

	private void SetOpen(bool open)
	{
		_open = open;
		if (_root is not null)
		{
			_root.Visible = open;
		}
		if (open)
		{
			Rebuild();
		}
	}

	private void BuildUi()
	{
		_root = new GodotControl { Name = "Root" };
		_root.SetAnchorsAndOffsetsPreset(GodotControl.LayoutPreset.FullRect);
		AddChild(_root);
		DebugUiStyle.ApplyTo(_root, GetViewport().GetVisibleRect().Size.Y);

		// 全屏遮罩：吃掉底下的鼠标点击，打开面板时不误开火。
		ColorRect backdrop = new()
		{
			Color = BackdropColor,
			MouseFilter = GodotControl.MouseFilterEnum.Stop,
		};
		backdrop.SetAnchorsAndOffsetsPreset(GodotControl.LayoutPreset.FullRect);
		_root.AddChild(backdrop);

		CenterContainer center = new();
		center.SetAnchorsAndOffsetsPreset(GodotControl.LayoutPreset.FullRect);
		_root.AddChild(center);

		PanelContainer panel = new()
		{
			CustomMinimumSize = new Vector2(DebugUiStyle.PanelMinWidth, 0f),
		};
		center.AddChild(panel);

		MarginContainer margin = new();
		margin.AddThemeConstantOverride("margin_left", MarginSize);
		margin.AddThemeConstantOverride("margin_top", MarginSize);
		margin.AddThemeConstantOverride("margin_right", MarginSize);
		margin.AddThemeConstantOverride("margin_bottom", MarginSize);
		panel.AddChild(margin);

		VBoxContainer box = new();
		box.AddThemeConstantOverride("separation", DebugUiStyle.SectionSeparation);
		margin.AddChild(box);

		Label title = new() { Text = "装备 / 遗物 / 升级 / 被动" };
		title.AddThemeFontSizeOverride("font_size", DebugUiStyle.FontTitle);
		title.AddThemeColorOverride("font_color", DebugUiStyle.TextTitle);
		box.AddChild(title);

		Label hint = new() { Text = "Tab 开关 / Esc 关闭" };
		hint.AddThemeFontSizeOverride("font_size", DebugUiStyle.FontBody);
		hint.AddThemeColorOverride("font_color", DebugUiStyle.TextStatus);
		box.AddChild(hint);

		ScrollContainer scroll = new()
		{
			CustomMinimumSize = new Vector2(ScrollWidth, ScrollHeight),
		};
		box.AddChild(scroll);

		_list = new VBoxContainer
		{
			SizeFlagsHorizontal = GodotControl.SizeFlags.ExpandFill,
		};
		_list.AddThemeConstantOverride("separation", DebugUiStyle.SectionSeparation);
		scroll.AddChild(_list);

		SetOpen(false);
	}

	/// <summary>按当前 runstate 重建四个分区（动作之后与打开面板时各调一次）。</summary>
	private void Rebuild()
	{
		if (_list is null)
		{
			return;
		}

		// 立即摘掉旧行（QueueFree 要到帧末才生效，留着会同名挤在同一帧里重影）。
		for (int i = _list.GetChildCount() - 1; i >= 0; i--)
		{
			Node child = _list.GetChild(i);
			_list.RemoveChild(child);
			child.QueueFree();
		}

		ProgressionContentTable? content = _session?.ProgressionContent;
		if (content is null)
		{
			AddInfoRow("无 progression 数据（data/generated/progression.json 缺失）", DebugUiStyle.TextStatus);
			return;
		}

		BuildEquipmentSection(content);
		BuildRelicSection(content);
		BuildLevelUpSection(content);
		BuildPassiveSection(content);
	}

	private void BuildEquipmentSection(ProgressionContentTable content)
	{
		AddSectionTitle("装备");
		string? equippedId = _session?.RunState?.EquippedEquipmentId;
		foreach (EquipmentContent equipment in content.Equipments.Values.OrderBy(e => e.Id, StringComparer.Ordinal))
		{
			string text = equipment.Id
				+ RaritySuffix(equipment.RarityTag)
				+ "｜武器 " + equipment.WeaponId
				+ "｜词条 " + string.Join(", ", equipment.AffixIds);
			string id = equipment.Id;
			if (equipment.Id == equippedId)
			{
				AddActionRow(text, "卸下", disabled: false, () => _session!.Unequip());
			}
			else
			{
				AddActionRow(text, "装备", disabled: false, () => _session!.TryEquip(id));
			}
		}
	}

	private void BuildRelicSection(ProgressionContentTable content)
	{
		AddSectionTitle("遗物");
		IReadOnlyList<string> owned = _session?.RunState?.RelicIds ?? Array.Empty<string>();
		foreach (RelicContent relic in content.Relics.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
		{
			string text = relic.Id + RaritySuffix(relic.RarityTag) + "｜词条 " + string.Join(", ", relic.AffixIds);
			string id = relic.Id;
			bool has = owned.Contains(id);
			AddActionRow(text, has ? "已拥有" : "获得", has, () => _session!.AddRelic(id));
		}
	}

	private void BuildLevelUpSection(ProgressionContentTable content)
	{
		AddSectionTitle("升级选项");
		IReadOnlyList<string> selected = _session?.RunState?.LevelUpIds ?? Array.Empty<string>();
		CultureInfo ci = CultureInfo.InvariantCulture;
		foreach (LevelUpContent levelUp in content.LevelUps.Values.OrderBy(l => l.Id, StringComparer.Ordinal))
		{
			string text = levelUp.Id
				+ RaritySuffix(levelUp.RarityTag)
				+ "｜权重 " + levelUp.Weight.ToString("0.##", ci)
				+ "｜词条 " + string.Join(", ", levelUp.AffixIds);
			string id = levelUp.Id;
			bool has = selected.Contains(id);
			AddActionRow(text, has ? "已选择" : "选择", has, () => _session!.ChooseLevelUp(id));
		}
	}

	private void BuildPassiveSection(ProgressionContentTable content)
	{
		AddSectionTitle("被动技能");

		CultureInfo ci = CultureInfo.InvariantCulture;
		float damageMul = _session?.PlayerStat(StatId.DamageMul) ?? float.NaN;
		string folded = float.IsNaN(damageMul) ? "未出生" : damageMul.ToString("0.###", ci);
		AddInfoRow("DamageMul = " + folded, DebugUiStyle.TextValue);

		HashSet<string> active = _session is null
			? new HashSet<string>(StringComparer.Ordinal)
			: new HashSet<string>(_session.ActiveAffixIds, StringComparer.Ordinal);

		foreach (AffixContent affix in content.Affixes.Values.OrderBy(a => a.Id, StringComparer.Ordinal))
		{
			bool on = active.Contains(affix.Id);
			string tags = affix.Tags.Length == 0 ? string.Empty : "｜标签 " + string.Join(", ", affix.Tags);
			string text = affix.Id
				+ "｜" + affix.StatId
				+ " " + affix.Value.ToString("+0.00;-0.00", ci)
				+ tags
				+ "｜" + (on ? "生效" : "未生效");
			AddInfoRow(text, on ? DebugUiStyle.TextValue : DebugUiStyle.TextStatus);
		}
	}

	/// <summary>稀有度展示后缀：<c>tag.rare</c> → <c>｜[rare]</c>；未配置为空串。真正读取内容行的 RarityTag，避免死列。</summary>
	private static string RaritySuffix(string? rarityTag)
	{
		if (string.IsNullOrWhiteSpace(rarityTag))
		{
			return string.Empty;
		}
		const string prefix = "tag.";
		string name = rarityTag.StartsWith(prefix, StringComparison.Ordinal)
			? rarityTag.Substring(prefix.Length)
			: rarityTag;
		return "｜[" + name + "]";
	}

	private void AddSectionTitle(string text)
	{
		Label label = new() { Text = text };
		label.AddThemeFontSizeOverride("font_size", DebugUiStyle.FontSmallTitle);
		label.AddThemeColorOverride("font_color", DebugUiStyle.TextSection);
		_list.AddChild(label);
	}

	private void AddInfoRow(string text, Color color)
	{
		Label label = new() { Text = text };
		label.AddThemeColorOverride("font_color", color);
		_list.AddChild(label);
	}

	private void AddActionRow(string text, string buttonText, bool disabled, Action action)
	{
		HBoxContainer row = new();
		row.AddThemeConstantOverride("separation", DebugUiStyle.RowSeparation);

		Label label = new()
		{
			Text = text,
			SizeFlagsHorizontal = GodotControl.SizeFlags.ExpandFill,
		};
		row.AddChild(label);

		Button button = new()
		{
			Text = buttonText,
			Disabled = disabled,
		};
		if (!disabled)
		{
			button.Pressed += () =>
			{
				action();
				Rebuild();
			};
		}
		row.AddChild(button);

		_list.AddChild(row);
	}
}
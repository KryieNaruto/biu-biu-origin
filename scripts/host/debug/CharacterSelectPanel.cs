using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Data;
using Game.Data.Content;

namespace Game.Host.Debug;

/// <summary>
/// 「人物选择」全屏面板：把 <see cref="CharacterSelectCatalog"/> 里的可选角色逐行列成按钮，点一个就
/// 记进 <see cref="CharacterSelectionState"/> 并重启当前场景（新角色生效）。
/// <para>
/// <b>为什么全部 UI 在 C# 里建</b>：.tscn 只挂脚本。<see cref="CharacterSelectCatalog"/> 的行数随数据变化，
/// 场景文件里写死若干按钮会与「新增一个 Player 行自动出现」冲突（规则7）；C# 按清单循环生成，
/// 加角色只改表、不改这里。
/// </para>
/// <para>
/// <b>为什么彻底接管输入</b>：全屏 <see cref="ColorRect"/> 用 <c>MouseFilter.Stop</c> 挡住底下的游戏点击，
/// 否则选人时会误开火。Esc 关闭。
/// </para>
/// <para>
/// <b>不写死任何角色 id / 数量 / 数值</b>：全部来自清单，数值也是清单里折叠好的展示值。
/// </para>
/// </summary>
public sealed partial class CharacterSelectPanel : CanvasLayer
{
    /// <summary>场景资源路径（唯一入口：<see cref="Create"/> 从这里加载）。</summary>
    public const string ScenePath = "res://scenes/debug/CharacterSelectPanel.tscn";

    private const int PanelLayer = 120; // arch-ok: UI 层级（表现参数，压在 HUD/debug 面板之上），非玩法数值
    private const int MarginSize = 24; // arch-ok: 表现参数（内边距），非玩法数值
    private const int BoxSeparation = 10; // arch-ok: 表现参数（行间距），非玩法数值
    private const int TitleFontSize = 22; // arch-ok: 表现参数（标题字号），非玩法数值
    private const int HintFontSize = 13; // arch-ok: 表现参数（提示字号），非玩法数值
    private const float ScrollWidth = 760f; // arch-ok: 表现参数（列表宽度），非玩法数值
    private const float ScrollHeight = 460f; // arch-ok: 表现参数（列表高度），非玩法数值

    private static readonly Color BackdropColor = new(0.02f, 0.03f, 0.05f, 0.78f); // arch-ok: 表现参数（遮罩配色），非玩法数值
    private static readonly Color HintColor = new(0.68f, 0.70f, 0.74f); // arch-ok: 表现参数（提示文字配色），非玩法数值

    private IReadOnlyList<CharacterSelectEntry> _entries = Array.Empty<CharacterSelectEntry>();

    /// <summary>面板列出的全部人物行（稳定顺序，来自内容集）。</summary>
    public IReadOnlyList<CharacterSelectEntry> Entries => _entries;

    /// <summary>列出的行数。</summary>
    public int EntryCount => _entries.Count;

    /// <summary>可玩（有装配行）的行数。</summary>
    public int PlayableCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Playable)
                {
                    count++;
                }
            }
            return count;
        }
    }

    /// <summary>第一个可玩角色的 id（没有则为 <c>null</c>）。</summary>
    public string? FirstPlayableId
    {
        get
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Playable)
                {
                    return _entries[i].Id;
                }
            }
            return null;
        }
    }

    /// <summary>从场景资源实例化一个面板（唯一创建入口）。</summary>
    public static CharacterSelectPanel Create()
    {
        PackedScene scene = GD.Load<PackedScene>(ScenePath);
        return scene.Instantiate<CharacterSelectPanel>();
    }

    /// <summary>同一个 owner 下开关面板：已有同名子节点就关掉，否则新建并挂上。</summary>
    /// <param name="owner">面板的宿主节点（场景根）。</param>
    public static void ToggleOn(Node owner)
    {
        if (owner.GetNodeOrNull<CharacterSelectPanel>(nameof(CharacterSelectPanel)) is CharacterSelectPanel existing)
        {
            existing.QueueFree();
            return;
        }

        owner.AddChild(Create());
    }

    /// <summary>
    /// 选中一个变体：只有可玩行才生效。写入 <see cref="CharacterSelectionState"/>，
    /// <paramref name="reload"/> 为真时立即重启当前场景让新角色生效。
    /// </summary>
    /// <param name="variantId">要选的变体 id。</param>
    /// <param name="reload">是否重启当前场景。</param>
    /// <returns>命中且可玩返回 <c>true</c>，否则 <c>false</c>。</returns>
    public bool TrySelect(string variantId, bool reload)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            CharacterSelectEntry entry = _entries[i];
            if (entry.Id == variantId && entry.Playable)
            {
                CharacterSelectionState.SelectedVariantId = variantId;
                if (reload)
                {
                    GetTree().ReloadCurrentScene();
                }
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        Layer = PanelLayer;

        // 运行期唯一内容入口：data/generated/*.json。清单与运行期同一份折叠路径。
        _entries = CharacterSelectCatalog.Build(CharacterContentSet.BuildFromGeneratedFiles());

        BuildUi();
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false } key && key.Keycode == Key.Escape)
        {
            QueueFree();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildUi()
    {
        // 全屏遮罩：吃掉底下的鼠标点击，避免选人时误开火。
        ColorRect backdrop = new()
        {
            Color = BackdropColor,
            MouseFilter = Godot.Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        CenterContainer center = new();
        center.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.FullRect);
        AddChild(center);

        PanelContainer panel = new();
        center.AddChild(panel);

        MarginContainer margin = new();
        margin.AddThemeConstantOverride("margin_left", MarginSize);
        margin.AddThemeConstantOverride("margin_top", MarginSize);
        margin.AddThemeConstantOverride("margin_right", MarginSize);
        margin.AddThemeConstantOverride("margin_bottom", MarginSize);
        panel.AddChild(margin);

        VBoxContainer box = new();
        box.AddThemeConstantOverride("separation", BoxSeparation);
        margin.AddChild(box);

        Label title = new() { Text = "选择人物" };
        title.AddThemeFontSizeOverride("font_size", TitleFontSize);
        box.AddChild(title);

        Label hint = new() { Text = "选中后将以该角色重启当前场景" };
        hint.AddThemeFontSizeOverride("font_size", HintFontSize);
        hint.AddThemeColorOverride("font_color", HintColor);
        box.AddChild(hint);

        ScrollContainer scroll = new()
        {
            CustomMinimumSize = new Vector2(ScrollWidth, ScrollHeight),
        };
        box.AddChild(scroll);

        VBoxContainer list = new();
        list.SizeFlagsHorizontal = Godot.Control.SizeFlags.ExpandFill;
        list.AddThemeConstantOverride("separation", BoxSeparation);
        scroll.AddChild(list);

        for (int i = 0; i < _entries.Count; i++)
        {
            list.AddChild(BuildEntryButton(_entries[i]));
        }

        Button close = new() { Text = "关闭（Esc）" };
        close.Pressed += () => QueueFree();
        box.AddChild(close);
    }

    private Button BuildEntryButton(CharacterSelectEntry entry)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        string text = entry.Playable
            ? entry.Id
                + "   HP " + entry.HpMax.ToString("0.#", ci)
                + "   移速 " + entry.MoveSpeed.ToString("0.#", ci)
                + "   武器 " + entry.WeaponId
                + "（伤害 " + entry.WeaponDamage.ToString("0.#", ci)
                + " / 冷却 " + entry.WeaponCooldown.ToString("0.##", ci) + "s）"
            : entry.Id + "   （" + entry.DisabledReason + "）";

        Button button = new()
        {
            Text = text,
            Disabled = !entry.Playable,
            TooltipText = entry.Playable ? string.Empty : entry.DisabledReason,
            Alignment = HorizontalAlignment.Left,
        };
        string id = entry.Id;
        button.Pressed += () => TrySelect(id, reload: true);
        return button;
    }
}
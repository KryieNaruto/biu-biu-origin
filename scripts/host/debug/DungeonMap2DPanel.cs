using System;
using System.Globalization;
using Godot;
using Game.Core;
using Game.Core.Randomness;
using Game.Host.Ui;
using Game.Spawn.Rooms;

namespace Game.Host.Debug;

/// <summary>
/// 地牢 2D 地图的调参面板。
/// <para>
/// <b>2026-11-14 用户重新定义了这个面板的职责</b>：「右侧可变量太多了。修改一下，全部改成随机无法拖动。
/// 场景大小可以设置。房间大小我不是说也是随机吗？而且核心的融合率也没有体现出来」。
/// 于是面板只剩两个旋钮 —— <b>场景大小</b> 与 <b>融合率</b>，其余<b>全部改为每次生成时随机</b>：
/// 房间尺寸、房间数量、间隙、物件密度、格子像素……都不再是可拖拽的目标。
/// </para>
/// <para>
/// <b>为什么删掉而不是折叠起来</b>：可调项一多，调出来的图就不是「地牢生成器生成的图」，
/// 而是「人调出来的图」—— 用户要验的是生成算法本身。随机化之后每次「重新生成」抽一整套参数，
/// 抽到了什么会写在状态行里（看得见，但改不了），这才是「随机」而不是「隐藏」。
/// </para>
/// <para>
/// 面板只负责「读滑条 → 抽随机参数 → 拼 <see cref="DungeonConfig"/> + <see cref="DungeonMapConfig"/> →
/// 调 <see cref="FreeSizeRoomDungeonPlanner"/> 与 <see cref="DungeonMapBuilder"/> →
/// 把结果丢给 <see cref="DungeonMap2DView"/>」。所有地图逻辑都在 <c>scripts/spawn/rooms/</c> 里。
/// </para>
/// </summary>
public partial class DungeonMap2DPanel : PanelContainer
{
    /// <summary>
    /// 拖动滑条时的重算节流（毫秒）。实测重算一次平均 0.57 ms，可以放宽到几乎每帧都能算。
    /// </summary>
    private const int RebuildDebounceMs = 30; // arch-ok: 交互节流阈值，不是玩法数值

    private const string PanelTitle = "地牢生成（拖动滑块实时重画）";

    private const float LabelColumnWidth = DebugUiStyle.LabelColumnWidth;
    private const float ValueColumnWidth = DebugUiStyle.ValueColumnWidth;
    private const int RowSeparation = DebugUiStyle.RowSeparation;

    /// <summary>一根滑条的取值范围（UI 控件边界，不是玩法数值）。</summary>
    /// <param name="Min">最小值。</param>
    /// <param name="Max">最大值。</param>
    /// <param name="Step">步长。</param>
    /// <param name="Initial">初始值。</param>
    private readonly record struct Range(double Min, double Max, double Step, double Initial);

    /// <summary>
    /// 面板上**仅剩**两根滑条的取值范围。其余参数一律随机，不在表里。
    /// <para>
    /// 场景默认给到 96 格：融合率拉满时房间地板可长到 16 格、连同两圈墙共 18 格占位，
    /// 场景太小（如 40 格）连 2×2 都摆不下，融合率就完全没有发挥空间。
    /// </para>
    /// </summary>
    private static class SliderRanges
    {
        public static readonly Range SceneSize = new(48, 160, 1, 96); // arch-ok: 场景边长滑条（UI 控件边界）
        public static readonly Range FuseChance = new(0, 100, 1, 50); // arch-ok: 融合率百分比滑条（UI 控件边界）
    }

    private VBoxContainer _rows = null!;
    private Label _status = null!;
    private Label _rolled = null!;
    private DungeonMap2DView _view = null!;

    private HSlider _sceneSize = null!;
    private HSlider _fuseChance = null!;

    private int _pendingRebuild = -1;
    private double _debounceLeft;
    private DungeonGeneration _generation = DungeonGeneration.None;

    /// <summary>
    /// 「重新生成」按过的次数。种子 = 滑条值 ⊕ 这个计数，
    /// 所以**不动滑条连点也每次不同**，而「同滑条值 + 同计数」仍可复现。
    /// <para>
    /// 曾经的缺陷：种子只由两根滑条派生，按钮再按一次算出同一个种子 → 同一张图，
    /// 用户看到的就是「重新生成没有变化」。
    /// </para>
    /// </summary>
    private int _reroll;

    /// <summary>面板挂上视图后由场景调用。</summary>
    /// <param name="view">要驱动的 2D 地图视图。</param>
    /// <param name="styles">配色表（可为 null，view 会退回内置默认）。</param>
    public void Bind(DungeonMap2DView view, DungeonRoomStyleSet? styles)
    {
        _view = view;
        _view.SetStyles(styles);
        _view.QueueRedraw();
        RebuildNow();
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        BuildLayout();
        RebuildNow();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        FitMapToView();
        if (_pendingRebuild < 0)
        {
            return;
        }
        _debounceLeft -= delta * 1000.0;
        if (_debounceLeft <= 0.0)
        {
            _pendingRebuild = -1;
            RebuildNow();
        }
    }

    private void BuildLayout()
    {
        CustomMinimumSize = new Vector2(DebugUiStyle.PanelMinWidth, 0f);
        ScrollContainer scroll = new ScrollContainer();
        scroll.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.FullRect);
        AddChild(scroll);

        _rows = new VBoxContainer();
        _rows.SizeFlagsHorizontal = Godot.Control.SizeFlags.ExpandFill;
        _rows.AddThemeConstantOverride("separation", DebugUiStyle.SectionSeparation);
        scroll.AddChild(_rows);
        scroll.AddThemeConstantOverride("scroll_deadzone", 4); // arch-ok: 滚动死区（输入手感，UI）

        Label title = new Label { Text = PanelTitle };
        title.AddThemeFontSizeOverride("font_size", DebugUiStyle.FontTitle);
        title.AddThemeColorOverride("font_color", DebugUiStyle.TextTitle);
        _rows.AddChild(title);

        // ★ 只剩两根滑条：场景大小 + 融合率。其余全部随机（见 RolledParams）。
        _sceneSize = AddSlider("场景大小（格）", SliderRanges.SceneSize, out _);
        _fuseChance = AddSlider("融合率（%）", SliderRanges.FuseChance, out _);

        Label hint = new Label
        {
            Text = "房间尺寸 / 房间数 / 间隙 / 物件：每次生成随机（下方显示抽到的值）",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        hint.AddThemeFontSizeOverride("font_size", DebugUiStyle.FontSmallTitle);
        hint.AddThemeColorOverride("font_color", DebugUiStyle.TextSection);
        _rows.AddChild(hint);

        HBoxContainer buttons = new HBoxContainer();
        _rows.AddChild(buttons);
        Button regenerate = new Button { Text = "重新生成（换一整套随机）" };
        regenerate.Pressed += PressRegenerate;
        buttons.AddChild(regenerate);
        Button export = new Button { Text = "导出字符画" };
        export.Pressed += OnExportArt;
        buttons.AddChild(export);

        _rolled = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _rolled.AddThemeColorOverride("font_color", DebugUiStyle.TextValue);
        _rows.AddChild(_rolled);

        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeColorOverride("font_color", DebugUiStyle.TextStatus);
        _rows.AddChild(_status);
    }

    /// <summary>
    /// 加一行「名字 + 滑块 + 当前值」。滑块用于**实时拖动**，旁边固定等宽数值标签避免整列跳动。
    /// </summary>
    private HSlider AddSlider(string label, Range range, out Label valueLabel)
    {
        HBoxContainer row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", RowSeparation);
        _rows.AddChild(row);

        Label name = new Label { Text = label, CustomMinimumSize = new Vector2(LabelColumnWidth, 0f) };
        row.AddChild(name);

        HSlider slider = new HSlider
        {
            MinValue = range.Min,
            MaxValue = range.Max,
            Step = range.Step,
            Value = range.Initial,
            SizeFlagsHorizontal = Godot.Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Godot.Control.SizeFlags.ShrinkCenter,
        };
        row.AddChild(slider);

        Label value = new Label
        {
            Text = FormatValue(range.Initial),
            CustomMinimumSize = new Vector2(ValueColumnWidth, 0f),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        value.AddThemeColorOverride("font_color", DebugUiStyle.TextValue);
        row.AddChild(value);

        slider.ValueChanged += OnAnyValueChanged;
        slider.ValueChanged += v => value.Text = FormatValue(v);
        valueLabel = value;
        return slider;
    }

    /// <summary>数值显示格式：整数不带小数点。</summary>
    private static string FormatValue(double value)
    {
        double rounded = Math.Round(value);
        if (Math.Abs(value - rounded) < 0.0005) // arch-ok: 浮点比较容差（显示层）
        {
            return rounded.ToString(CultureInfo.InvariantCulture);
        }
        return value.ToString("0.0", CultureInfo.InvariantCulture);
    }

    private void OnAnyValueChanged(double value)
    {
        _ = value;
        _debounceLeft = RebuildDebounceMs;
        _pendingRebuild = 0;
    }

    /// <summary>把地图缩放到铺满可视区。</summary>
    private void FitMapToView()
    {
        if (_view is null)
        {
            return;
        }
        Godot.Control? host = _view.GetParent() as Godot.Control;
        if (host is null)
        {
            return;
        }
        Vector2 available = host.Size;
        if (available.X <= 0f || available.Y <= 0f)
        {
            return;
        }
        _view.AutoFit = true;
        _view.FitToViewport(available);
    }

    /// <summary>按当前滑条值重新抽参数 + 规划 + 栅格化 + 重画，并把结果写进状态行。</summary>
    private void RebuildNow()
    {
        RebuildNow(false);
    }

    /// <summary>
    /// 「重新生成」按钮的公开入口（按钮与无头自检共用同一条路径）。
    /// <para>只走这里，不要各自调 <see cref="RebuildNow(bool)"/> —— 否则自检验的不是按钮真正干的事。</para>
    /// </summary>
    public void PressRegenerate()
    {
        RebuildNow(true);
    }

    /// <summary>重新生成。<paramref name="reroll"/> = true 表示按钮点的，换一整套随机。</summary>
    private void RebuildNow(bool reroll)
    {
        _pendingRebuild = -1;
        if (_view is null)
        {
            return;
        }
        long startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        int sceneSize = (int)_sceneSize.Value;
        int fusePercent = (int)_fuseChance.Value;
        if (reroll)
        {
            // 按钮语义：换一整套随机。滑条没动也要换，否则按下去等于原地重算。
            _reroll++;
        }
        int seed = DungeonGenerationPreset.MakeSeed(sceneSize, fusePercent, _reroll);
        DungeonGenerationPlan plan = DungeonGenerationPreset.For(seed, sceneSize, fusePercent);
        DungeonConfig dungeonConfig = plan.Dungeon;
        DungeonMapConfig mapConfig = plan.Map;
        DungeonLayout layout;
        try
        {
            dungeonConfig.Validate();
            _generation = new DungeonGeneration(_generation.Value + 1);
            IRandomProvider random = new DeterministicRandom(seed);
            FreeSizeRoomDungeonPlanner planner = new FreeSizeRoomDungeonPlanner(random, RoomPlannerParts.DefaultCategories());
            layout = planner.Plan(dungeonConfig, seed, _generation);
        }
        catch (InvalidOperationException ex)
        {
            _status.Text = "生成失败：" + ex.Message + "（地图保持上一次结果）";
            return;
        }

        DungeonMap map = DungeonMapBuilder.Build(in layout, seed, mapConfig);
        try
        {
            map = DungeonPropPlanner.Populate(in map, seed, plan.Props);
        }
        catch (InvalidOperationException ex)
        {
            _status.Text = "物件配置非法：" + ex.Message + "（地图保持无物件）";
        }
        DungeonMapCheck.Report report = DungeonMapCheck.Inspect(in map);
        _view.SetMap(in map);
        FitMapToView();
        double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - startedAt) * 1000.0 // arch-ok: 计时单位换算（秒→毫秒）
            / System.Diagnostics.Stopwatch.Frequency;
        string timing = string.Format(CultureInfo.InvariantCulture, " · {0:F1} ms", elapsedMs);
        // 抽到的随机值写出来：用户改不了它们，但必须看得见 —— 「随机」不等于「藏起来」。
        _rolled.Text = plan.Describe;
        _status.Text = (report.IsConnected
            ? string.Format(
                CultureInfo.InvariantCulture,
                "✓ 连通：{0} 房间 / {1} 可达格全部到达（{2}×{3} 地图）",
                layout.RoomCount,
                report.ReachedCells,
                map.Width,
                map.Height)
            : "⚠ 有问题：" + string.Join("；", report.Problems)) + timing;
    }

    private void OnExportArt()
    {
        if (_view is null || !_view.HasMap)
        {
            _status.Text = "还没有地图可以导出。";
            return;
        }
        string path = "user://dungeon_map_current.txt";
        using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file is null)
        {
            _status.Text = "导出失败：" + FileAccess.GetOpenError();
            return;
        }
        file.StoreString(_view.ExportArt());
        _status.Text = "已导出：" + ProjectSettings.GlobalizePath(path);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Game.Core.Horde;
using Game.Host.Ui;

namespace Game.Host.Debug;

/// <summary>
/// 群潮 2D 调试场景右侧的**难度曲线面板**：三条曲线（生成速率 / 存活上限 / 难度倍率）
/// 可直接拖点改值、双击加点、右键删点，并把结果写回 <c>config/horde.json</c> 后重开模拟。
/// <para>
/// 只做显示 / 输入 / 落盘三件事：曲线形状与校验在 <see cref="HordeCurveDraft"/> 里，
/// 运行期解析仍由 <see cref="HordeRules"/> 负责 —— 面板自己不定义任何曲线语义。
/// </para>
/// </summary>
public partial class HordeCurvePanel : Godot.Control
{
	// ── 布局 / 视觉常量（UI 调试面板，不是玩法数值）──────────────────

	private const float PanelPadding = 12f; // arch-ok: 面板内边距（UI 布局尺寸）
	private const float TitleBlockHeight = 26f; // arch-ok: 标题占位高度（UI 布局尺寸）
	private const float ButtonHeight = 26f; // arch-ok: 按钮高度（UI 布局尺寸）
	private const float ChartGap = 6f; // arch-ok: 图之间/图内留白（UI 布局尺寸）
	private const float ChartTitleHeight = 20f; // arch-ok: 图标题占位高度（UI 布局尺寸）
	private const float HintHeight = 40f; // arch-ok: 底部提示区高度（UI 布局尺寸）
	private const float RightGutter = 42f; // arch-ok: 右侧最大值文字占位（UI 布局尺寸）
	private const float PointRadius = 4f; // arch-ok: 关键帧圆点半径（UI 绘制）
	private const float HitRadius = 8f; // arch-ok: 关键帧命中半径（UI 交互）
	private const float CurveWidth = 2f; // arch-ok: 曲线线宽（UI 绘制）
	private const int ReferenceSampleCount = 64; // arch-ok: 累计参考线采样数（诊断精度）
	private const int GridLineCount = 3; // arch-ok: 每张图的水平网格线条数（UI 排版）

	private static readonly Color PanelBackdrop = new(0.08f, 0.09f, 0.11f, 0.88f); // arch-ok: 面板半透明深色底（UI 配色）
	private static readonly Color ErrorColor = new(1f, 0.38f, 0.32f, 1f); // arch-ok: 错误提示红字（UI 配色）
	private static readonly Color TimeLineColor = new(1f, 0.85f, 0.2f, 0.9f); // arch-ok: 当前时间竖线（UI 绘制）
	private static readonly Color ReferenceColor = new(0.35f, 0.65f, 1f, 0.38f); // arch-ok: 累计参考线（UI 绘制）
	private static readonly Color[] ChartColors =
	{
		new(0.42f, 0.72f, 1f),   // arch-ok: 生成速率曲线色（UI 配色）
		new(0.52f, 0.92f, 0.55f), // arch-ok: 存活上限曲线色（UI 配色）
		new(1f, 0.68f, 0.32f),   // arch-ok: 难度倍率曲线色（UI 配色）
	};

	private static readonly string[] ChartTitles =
	{
		"生成速率 /s（蓝虚线=累计总数参考）",
		"存活上限（怪物总数）",
		"难度倍率 x",
	};

	private HordeCurveDraft? _spawnRate;
	private HordeCurveDraft? _maxAlive;
	private HordeCurveDraft? _powerMul;
	private float _duration;
	private string _configPath = "res://config/horde.json";
	private float _elapsed;
	private string _errorMessage = string.Empty;
	private int _dragChart = -1;
	private int _dragIndex = -1;
	private Button _applyButton = null!;
	private Button _resetButton = null!;

	/// <summary>绑定规则与配置文件路径：三条曲线各拷一份可编辑草稿。</summary>
	/// <param name="rules">已解析的群潮参数。</param>
	/// <param name="configPath">要写回的配置文件（<c>res://config/horde.json</c>）。</param>
	public void Bind(HordeRules rules, string configPath)
	{
		ArgumentNullException.ThrowIfNull(rules);
		if (string.IsNullOrWhiteSpace(configPath))
		{
			throw new ArgumentException("配置文件路径不能为空。", nameof(configPath));
		}

		_spawnRate = new HordeCurveDraft(rules.SpawnRatePerSecond);
		_maxAlive = new HordeCurveDraft(rules.MaxAlive);
		_powerMul = new HordeCurveDraft(rules.PowerMul);
		_duration = rules.DurationSeconds;
		_configPath = configPath;
		_errorMessage = string.Empty;
		QueueRedraw();
	}

	/// <summary>记录模拟当前时间（用于画竖线）并重画。</summary>
	/// <param name="seconds">已进行的秒数。</param>
	public void SetElapsed(float seconds)
	{
		_elapsed = MathF.Max(seconds, 0f);
		QueueRedraw();
	}

	/// <inheritdoc />
	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop; // 吃掉鼠标事件，别漏给地图滚动

		_applyButton = new Button { Text = "应用并重开" };
		_applyButton.Pressed += OnApply;
		AddChild(_applyButton);

		_resetButton = new Button { Text = "还原" };
		_resetButton.Pressed += () => GetTree().ReloadCurrentScene();
		AddChild(_resetButton);

		Resized += LayoutButtons;
		LayoutButtons();
	}

	/// <summary>按钮布局（尺寸要等容器布局算出来，所以既在 <c>_Ready</c> 调，也挂在 <c>Resized</c> 上）。</summary>
	private void LayoutButtons()
	{
		float width = Size.X > 0f ? Size.X : 380f; // arch-ok: 布局未就绪时的兜底宽度（场景固定 380）
		float half = MathF.Max((width - (PanelPadding * 2f) - 4f) * 0.5f, 1f);
		float top = PanelPadding + TitleBlockHeight;

		_applyButton.Position = new Vector2(PanelPadding, top);
		_applyButton.Size = new Vector2(half, ButtonHeight);
		_resetButton.Position = new Vector2(PanelPadding + half + 4f, top);
		_resetButton.Size = new Vector2(half, ButtonHeight);
	}

	/// <inheritdoc />
	public override void _Draw()
	{
		DrawRect(new Rect2(Vector2.Zero, Size), PanelBackdrop);

		Font font = ThemeDB.FallbackFont;
		DrawString(
			font,
			new Vector2(PanelPadding, PanelPadding + font.GetAscent(DebugUiStyle.FontTitle)),
			"难度曲线（拖点改值 / 双击加点 / 右键删点）",
			HorizontalAlignment.Left,
			-1f,
			DebugUiStyle.FontTitle,
			DebugUiStyle.TextTitle);

		if (_spawnRate is null || _maxAlive is null || _powerMul is null)
		{
			return;
		}

		for (int chart = 0; chart < ChartTitles.Length; chart++)
		{
			DrawChart(chart, font);
		}

		float hintY = Size.Y - HintHeight + 16f;
		DrawString(
			font,
			new Vector2(PanelPadding, hintY),
			"拖点改值 / 双击加点 / 右键删点",
			HorizontalAlignment.Left,
			-1f,
			DebugUiStyle.FontBody,
			DebugUiStyle.TextStatus);

		if (_errorMessage.Length > 0)
		{
			DrawString(
				font,
				new Vector2(PanelPadding, hintY + 18f),
				_errorMessage,
				HorizontalAlignment.Left,
				Size.X - (PanelPadding * 2f),
				DebugUiStyle.FontBody,
				ErrorColor);
		}
	}

	/// <summary>画一张曲线图：标题 / 网格 / 曲线 / 关键帧 / 当前时间线。</summary>
	private void DrawChart(int chart, Font font)
	{
		HordeCurveDraft? draft = DraftAt(chart);
		if (draft is null)
		{
			return;
		}

		Rect2 plot = PlotRect(chart);
		float maxValue = MaxValue(draft);
		float titleY = ChartFirstTop + (chart * ChartHeight) + 15f;

		DrawString(
			font,
			new Vector2(PanelPadding + 4f, titleY),
			ChartTitles[chart],
			HorizontalAlignment.Left,
			-1f,
			DebugUiStyle.FontBody,
			DebugUiStyle.TextSection);

		for (int line = 0; line < GridLineCount; line++)
		{
			float y = plot.Position.Y + (plot.Size.Y * line / (GridLineCount - 1f));
			DrawLine(
				new Vector2(plot.Position.X, y),
				new Vector2(plot.Position.X + plot.Size.X, y),
				DebugUiStyle.PanelBorder,
				1f); // arch-ok: 网格线宽（UI 绘制）
		}

		DrawString(
			font,
			new Vector2(plot.Position.X + plot.Size.X + 6f, plot.Position.Y + font.GetAscent(DebugUiStyle.FontBody)),
			FormatNumber(maxValue),
			HorizontalAlignment.Left,
			-1f,
			DebugUiStyle.FontBody,
			DebugUiStyle.TextStatus);

		var curvePoints = new Vector2[draft.Count];
		for (int i = 0; i < draft.Count; i++)
		{
			curvePoints[i] = PointPixel(plot, draft.PointAt(i), maxValue);
		}
		if (curvePoints.Length >= 2)
		{
			DrawPolyline(curvePoints, ChartColors[chart], CurveWidth, true);
		}

		for (int i = 0; i < curvePoints.Length; i++)
		{
			DrawCircle(curvePoints[i], PointRadius, ChartColors[chart]);
		}

		if (chart == 0)
		{
			DrawCumulativeReference(plot, draft);
		}

		float lineX = TimeToPixel(plot, _elapsed);
		DrawLine(
			new Vector2(lineX, plot.Position.Y),
			new Vector2(lineX, plot.Position.Y + plot.Size.Y),
			TimeLineColor,
			1f); // arch-ok: 当前时间线宽（UI 绘制）
	}

	/// <summary>
	/// 生成速率的累计总数参考线：<c>∫₀ᵗ spawnRate dt</c>，梯形积分，按自身最大值归一化后画虚线。
	/// </summary>
	private void DrawCumulativeReference(Rect2 plot, HordeCurveDraft draft)
	{
		if (_duration <= 0f || plot.Size.X <= 0f)
		{
			return;
		}

		PiecewiseCurve curve = draft.ToCurve();
		int samples = ReferenceSampleCount;
		float dt = _duration / samples;
		var cumulative = new float[samples + 1];
		for (int i = 1; i <= samples; i++)
		{
			float previous = curve.Evaluate((i - 1) * dt);
			float current = curve.Evaluate(i * dt);
			cumulative[i] = cumulative[i - 1] + (0.5f * (previous + current) * dt);
		}

		float maxCumulative = 0f;
		for (int i = 0; i <= samples; i++)
		{
			maxCumulative = MathF.Max(maxCumulative, cumulative[i]);
		}
		if (maxCumulative <= 0f)
		{
			return;
		}

		var points = new Vector2[samples + 1];
		for (int i = 0; i <= samples; i++)
		{
			float x = plot.Position.X + (plot.Size.X * i / samples);
			float y = plot.Position.Y + plot.Size.Y - (plot.Size.Y * cumulative[i] / maxCumulative);
			points[i] = new Vector2(x, y);
		}

		// DrawPolyline 不支持虚线，按「隔一段画一段」拼出来。
		for (int i = 0; i + 1 < points.Length; i++)
		{
			if ((i & 1) != 0)
			{
				continue;
			}
			DrawLine(points[i], points[i + 1], ReferenceColor, 1f, true); // arch-ok: 参考虚线线宽（UI 绘制）
		}
	}

	/// <inheritdoc />
	public override void _GuiInput(InputEvent @event)
	{
		if (_spawnRate is null)
		{
			return;
		}

		if (@event is InputEventMouseButton button)
		{
			HandleMouseButton(button);
			return;
		}

		if (@event is InputEventMouseMotion motion && _dragChart >= 0 && _dragIndex >= 0)
		{
			HordeCurveDraft? draft = DraftAt(_dragChart);
			if (draft is null || _dragIndex >= draft.Count)
			{
				return;
			}

			Rect2 plot = PlotRect(_dragChart);
			float time = PixelToTime(plot, motion.Position.X);
			float value = PixelToValue(plot, motion.Position.Y, MaxValue(draft));
			draft.SetPoint(_dragIndex, time, value);
			_errorMessage = string.Empty;
			QueueRedraw();
			AcceptEvent();
		}
	}

	private void HandleMouseButton(InputEventMouseButton button)
	{
		Vector2 position = button.Position;

		if (button.ButtonIndex == MouseButton.Left)
		{
			if (button.Pressed)
			{
				int chart = ChartIndexAt(position);
				if (button.DoubleClick)
				{
					if (chart >= 0)
					{
						AddPointAt(chart, position);
						AcceptEvent();
					}
					return;
				}

				int index = chart >= 0 ? FindPoint(chart, position) : -1;
				if (index >= 0)
				{
					_dragChart = chart;
					_dragIndex = index;
					AcceptEvent();
				}
			}
			else
			{
				if (_dragChart >= 0)
				{
					AcceptEvent();
				}
				_dragChart = -1;
				_dragIndex = -1;
			}
			return;
		}

		if (button.ButtonIndex == MouseButton.Right && button.Pressed)
		{
			int chart = ChartIndexAt(position);
			if (chart < 0)
			{
				return;
			}

			int index = FindPoint(chart, position);
			HordeCurveDraft? draft = DraftAt(chart);
			if (index < 0 || draft is null)
			{
				return;
			}

			if (draft.RemovePoint(index))
			{
				_errorMessage = string.Empty;
				_dragChart = -1;
				_dragIndex = -1;
			}
			else
			{
				_errorMessage = "首帧不可删，且每条曲线至少保留 2 个关键帧。";
			}
			QueueRedraw();
			AcceptEvent();
		}
	}

	private void AddPointAt(int chart, Vector2 position)
	{
		HordeCurveDraft? draft = DraftAt(chart);
		if (draft is null)
		{
			return;
		}

		Rect2 plot = PlotRect(chart);
		float time = PixelToTime(plot, position.X);
		float value = PixelToValue(plot, position.Y, MaxValue(draft));
		int index = draft.AddPoint(time, value);
		if (index < 0)
		{
			_errorMessage = "该时间已有键帧（或时间 ≤ 0），未添加。";
		}
		else
		{
			_errorMessage = string.Empty;
		}
		QueueRedraw();
	}

	/// <summary>
	/// 「应用并重开」：先校验三条草稿，再把它们只替换回配置文件里对应的曲线数组（其余字节不动），
	/// 最后重开当前场景让 <see cref="HordeSim2DScene"/> 重新读配置。
	/// </summary>
	private void OnApply()
	{
		try
		{
			HordeCurveDraft spawn = _spawnRate ?? throw new InvalidOperationException("面板尚未绑定群潮参数。");
			HordeCurveDraft maxAlive = _maxAlive ?? throw new InvalidOperationException("面板尚未绑定群潮参数。");
			HordeCurveDraft power = _powerMul ?? throw new InvalidOperationException("面板尚未绑定群潮参数。");

			spawn.Validate();
			maxAlive.Validate();
			power.Validate();

			string text = ReadConfig();
			text = ReplaceCurve(text, "spawnRatePerSecond", spawn);
			text = ReplaceCurve(text, "maxAlive", maxAlive);
			text = ReplaceCurve(text, "powerMul", power);

			using FileAccess? file = FileAccess.Open(_configPath, FileAccess.ModeFlags.Write);
			if (file is null)
			{
				throw new InvalidOperationException(
					"写不到 " + _configPath + "（错误：" + FileAccess.GetOpenError() + "）。");
			}
			file.StoreString(text);
		}
		catch (Exception ex)
		{
			_errorMessage = ex.Message;
			QueueRedraw();
			return;
		}

		_errorMessage = string.Empty;
		GetTree().ReloadCurrentScene();
	}

	private string ReadConfig()
	{
		using FileAccess? file = FileAccess.Open(_configPath, FileAccess.ModeFlags.Read);
		if (file is null)
		{
			throw new InvalidOperationException(
				"读不到 " + _configPath + "（错误：" + FileAccess.GetOpenError() + "）。");
		}
		return file.GetAsText();
	}

	/// <summary>
	/// 只替换一条曲线的数组文本：按键名定位，取其后第一个 <c>[</c>，按深度配对找到 <c>]</c>，
	/// 用新数组覆盖这段区间，文件其余字节（缩进/注释/其它键）一律保持原样。
	/// </summary>
	private static string ReplaceCurve(string text, string key, HordeCurveDraft draft)
	{
		string quotedKey = "\"" + key + "\"";
		int keyIndex = text.IndexOf(quotedKey, StringComparison.Ordinal);
		if (keyIndex < 0)
		{
			throw new InvalidOperationException("配置里找不到曲线键 " + quotedKey + "。");
		}

		int open = text.IndexOf('[', keyIndex);
		if (open < 0)
		{
			throw new InvalidOperationException("曲线 " + quotedKey + " 后面找不到数组起始 '['。");
		}

		int depth = 0;
		int close = -1;
		for (int i = open; i < text.Length; i++)
		{
			if (text[i] == '[')
			{
				depth++;
			}
			else if (text[i] == ']')
			{
				depth--;
				if (depth == 0)
				{
					close = i;
					break;
				}
			}
		}

		if (close < 0)
		{
			throw new InvalidOperationException("曲线 " + quotedKey + " 的方括号不配对。");
		}

		string arrayText = "[" + string.Join(", ", FormatPoints(draft)) + "]";
		return text.Substring(0, open) + arrayText + text.Substring(close + 1);
	}

	private static IEnumerable<string> FormatPoints(HordeCurveDraft draft)
	{
		for (int i = 0; i < draft.Count; i++)
		{
			(float time, float value) = draft.PointAt(i);
			yield return "[" + FormatNumber(time) + ", " + FormatNumber(value) + "]";
		}
	}

	/// <summary>写回配置时的数值格式：最多 3 位小数、固定不变的区域设置（不随系统语言变小数分隔符）。</summary>
	private static string FormatNumber(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	private HordeCurveDraft? DraftAt(int chart) => chart switch
	{
		0 => _spawnRate,
		1 => _maxAlive,
		2 => _powerMul,
		_ => null,
	};

	private static float MaxValue(HordeCurveDraft draft)
	{
		float max = 0f;
		for (int i = 0; i < draft.Count; i++)
		{
			max = MathF.Max(max, draft.PointAt(i).Value);
		}
		return max > 0f ? max : 1f;
	}

	private Vector2 PointPixel(Rect2 plot, (float TimeSeconds, float Value) point, float maxValue)
	{
		float x = plot.Position.X + (plot.Size.X * (point.TimeSeconds / MathF.Max(_duration, 1e-6f)));
		float y = plot.Position.Y + plot.Size.Y - (plot.Size.Y * (point.Value / maxValue));
		return new Vector2(x, y);
	}

	private float TimeToPixel(Rect2 plot, float time)
	{
		float ratio = _duration > 0f ? time / _duration : 0f;
		return plot.Position.X + (plot.Size.X * ratio);
	}

	private float PixelToTime(Rect2 plot, float x)
	{
		float ratio = plot.Size.X > 0f ? (x - plot.Position.X) / plot.Size.X : 0f;
		return ratio * _duration;
	}

	private static float PixelToValue(Rect2 plot, float y, float maxValue)
	{
		float ratio = plot.Size.Y > 0f ? (plot.Position.Y + plot.Size.Y - y) / plot.Size.Y : 0f;
		return ratio * maxValue;
	}

	private int ChartIndexAt(Vector2 position)
	{
		for (int chart = 0; chart < ChartTitles.Length; chart++)
		{
			if (PlotRect(chart).Grow(2f).HasPoint(position)) // arch-ok: 命中容差 2px（UI 交互）
			{
				return chart;
			}
		}
		return -1;
	}

	private int FindPoint(int chart, Vector2 position)
	{
		HordeCurveDraft? draft = DraftAt(chart);
		if (draft is null)
		{
			return -1;
		}

		Rect2 plot = PlotRect(chart);
		float maxValue = MaxValue(draft);
		for (int i = 0; i < draft.Count; i++)
		{
			if (PointPixel(plot, draft.PointAt(i), maxValue).DistanceTo(position) <= HitRadius)
			{
				return i;
			}
		}
		return -1;
	}

	private float ChartFirstTop => PanelPadding + TitleBlockHeight + ButtonHeight + ChartGap;

	private float ChartHeight => MathF.Max((Size.Y - ChartFirstTop - HintHeight) / ChartTitles.Length, 1f);

	private Rect2 PlotRect(int chart)
	{
		float top = ChartFirstTop + (chart * ChartHeight);
		float left = PanelPadding + 4f;
		float right = MathF.Max(Size.X - PanelPadding - RightGutter, left + 1f);
		float plotTop = top + ChartTitleHeight;
		float plotBottom = MathF.Max(top + ChartHeight - ChartGap, plotTop + 1f);
		return new Rect2(left, plotTop, right - left, plotBottom - plotTop);
	}
}
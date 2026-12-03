using Godot;

namespace Game.Host;

/// <summary>
/// 幸运一击全屏闪屏：玩家打出幸运一击时铺一层淡金色整屏 <see cref="ColorRect"/>，再线性衰减收回。
/// <para>
/// <b>为什么是独立 <see cref="CanvasLayer"/> 而不是 3D 世界里的面片</b>：闪屏必须无视相机位置与模型遮挡，
/// 恒定覆盖整个屏幕；放在屏幕空间也避免了「相机移动时闪屏跟着晃」。
/// </para>
/// <para>
/// <b>为什么层号默认 11</b>：HUD 在 10，闪屏要盖住玩法 HUD；但必须低于调试面板，否则会盖住调试信息。
/// 层号是结构性的（不是手感数值），由 <see cref="GameViewOptions.ScreenFlashCanvasLayer"/> 提供。
/// </para>
/// <para>
/// <b>为什么由宿主用 <see cref="Tick"/> 驱动而不是自己做 <c>_Process</c></b>：与伤害飘字、震屏一致，
/// 探针按固定步长推进同一条时间线，读回 <see cref="PeakAlpha"/> 才能证明「真的闪过」。
/// </para>
/// <para>
/// <b>同一帧多次触发只算一次峰值</b>：每次触发都把剩余时间重置为满、把当前强度设回上限，
/// 而不是把 alpha 累加 —— 否则连击会闪成一整块不透明金色。
/// </para>
/// </summary>
public sealed partial class ScreenFlashLayer : CanvasLayer
{
	private ColorRect? _rect;
	private Color _color = new(0f, 0f, 0f, 0f);
	private float _maxAlpha;
	private float _durationSeconds;
	private float _currentAlpha;
	private float _remainingSeconds;
	private bool _disposed;

	/// <summary>累计触发的幸运闪屏次数（探针用；同帧多次各计一次）。</summary>
	public int LuckyFlashCount { get; private set; }

	/// <summary>历史最高不透明度（探针用）：闪屏结束、alpha 归零后仍保留，用于证明确实闪过。</summary>
	public float PeakAlpha { get; private set; }

	/// <summary>
	/// 装配：按表现参数创建整屏 <see cref="ColorRect"/>（初始不可见、不拦截鼠标）。
	/// <para>Godot 节点不能写带参构造（源码生成器要求可无参实例化），因此参数走这个方法。</para>
	/// </summary>
	public void Initialize(GameViewOptions options)
	{
		Release();
		_disposed = false;

		Layer = options.ScreenFlashCanvasLayer;
		_color = options.ScreenFlashColor;
		_maxAlpha = Mathf.Clamp(options.ScreenFlashMaxAlpha, 0f, 1f);
		_durationSeconds = options.ScreenFlashDurationSeconds;
		_currentAlpha = 0f;
		_remainingSeconds = 0f;

		_rect = new ColorRect
		{
			Name = "LuckyFlash",
			// 不拦截鼠标：闪屏只是一层视觉覆盖，不能挡住玩法输入。
			MouseFilter = Godot.Control.MouseFilterEnum.Ignore,
			Color = new Color(0f, 0f, 0f, 0f),
			Visible = false,
		};
		AddChild(_rect);
		_rect.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.FullRect);
	}

	/// <summary>
	/// 触发一次幸运闪屏：重置剩余时间与当前强度，并累计 <see cref="LuckyFlashCount"/>。
	/// <para>同一帧多次调用只保留一个峰值（重置而非叠加）；持续时间或峰值非法时只是不显示。</para>
	/// </summary>
	public void TriggerLuckyFlash()
	{
		LuckyFlashCount++;

		// 时长或峰值非法时视为「不闪」：否则 remaining=0 会让 Tick 永远进不去，闪屏永久留在屏幕上。
		if (!(_durationSeconds > 0f) || !(_maxAlpha > 0f))
		{
			_remainingSeconds = 0f;
			ApplyAlpha(0f);
			return;
		}

		_currentAlpha = _maxAlpha;
		if (_currentAlpha > PeakAlpha)
		{
			PeakAlpha = _currentAlpha;
		}

		_remainingSeconds = _durationSeconds;
		ApplyAlpha(_currentAlpha);
	}

	/// <summary>
	/// 推进闪屏时间轴：alpha 从当前峰值线性衰减到 0，归零后隐藏节点。
	/// </summary>
	public void Tick(float deltaSeconds)
	{
		if (_rect is null || _remainingSeconds <= 0f)
		{
			return;
		}
		if (!(deltaSeconds > 0f) || float.IsNaN(deltaSeconds))
		{
			return;
		}

		_remainingSeconds -= deltaSeconds;
		if (_remainingSeconds <= 0f)
		{
			_remainingSeconds = 0f;
			ApplyAlpha(0f);
			return;
		}

		float t = _durationSeconds > 0f ? Mathf.Clamp(_remainingSeconds / _durationSeconds, 0f, 1f) : 0f;
		ApplyAlpha(_currentAlpha * t);
	}

	/// <summary>
	/// 释放整屏节点。显式调用（而不是依赖节点释放顺序），重复调用幂等。
	/// <para>
	/// <c>new</c> 是必需的：<see cref="GodotObject"/> 自带 <c>Dispose()</c>（负责释放引擎侧原生对象），
	/// 这里是**同名的另一件事**（释放子节点），不是对它的重写。不写 <c>new</c> 会得到 CS0108 隐藏警告；
	/// 调用方必须直接持有 <see cref="ScreenFlashLayer"/> 类型。
	/// </para>
	/// </summary>
	public new void Dispose()
	{
		Release();
	}

	/// <inheritdoc />
	public override void _ExitTree() => Dispose();

	/// <summary>释放节点并清空状态（重新 Initialize / Dispose 时用）。</summary>
	private void Release()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;

		if (_rect is not null)
		{
			if (GodotObject.IsInstanceValid(_rect))
			{
				_rect.QueueFree();
			}
			_rect = null;
		}

		_remainingSeconds = 0f;
		_currentAlpha = 0f;
	}

	private void ApplyAlpha(float alpha)
	{
		if (_rect is null)
		{
			return;
		}

		Color color = _color;
		color.A = Mathf.Clamp(alpha, 0f, 1f);
		_rect.Color = color;
		_rect.Visible = color.A > 0f;
	}
}
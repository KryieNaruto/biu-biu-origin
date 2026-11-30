using System.Globalization;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 常驻 debug 面板：屏幕右上角显示 FPS 与摄像机 pitch/yaw，每帧原地覆写。
/// <para>
/// <b>只在 debug 构建里由场景创建</b>（<c>OS.IsDebugBuild()</c>），release 下不占屏。
/// 刻意做成一个独立 <see cref="CanvasLayer"/>（<c>Layer = 100</c>，压在 HUD 之上）：
/// 它只<b>读</b>外面传进来的数值，不碰 ECS、不碰会话，任何场景都能挂。
/// </para>
/// <para>
/// <b>每帧不重建节点</b>：<see cref="Refresh"/> 只改同一个 <see cref="Label"/> 的文本，
/// 不 new 控件、不重建字符串以外的资源。
/// </para>
/// </summary>
public sealed partial class DebugOverlayPanel : CanvasLayer
{
    private readonly Label _label;

    /// <inheritdoc />
    public DebugOverlayPanel()
    {
        Layer = 100; // arch-ok: UI 层级（表现参数，压在 HUD 之上），非玩法数值

        _label = new Label
        {
            Name = "DebugText",
            MouseFilter = Godot.Control.MouseFilterEnum.Ignore,
        };
        _label.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.98f)); // arch-ok: 表现参数（debug 文本配色），非玩法数值
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f)); // arch-ok: 表现参数（描边色），非玩法数值
        _label.AddThemeConstantOverride("outline_size", 4); // arch-ok: 表现参数（描边粗细），非玩法数值
        _label.AddThemeFontSizeOverride("font_size", 14); // arch-ok: 表现参数（debug 字号），非玩法数值

        // 贴右上角，向左/下留边距。
        _label.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.TopRight);
        _label.OffsetLeft = -220; // arch-ok: 表现参数（面板宽度），非玩法数值
        _label.OffsetTop = 12;    // arch-ok: 表现参数（面板边距），非玩法数值
        _label.OffsetRight = -12; // arch-ok: 表现参数（面板边距），非玩法数值
        _label.OffsetBottom = 60; // arch-ok: 表现参数（面板高度），非玩法数值

        AddChild(_label);
    }

    /// <summary>最近一次 <see cref="Refresh"/> 写进去的文本（诊断/自检读它，证明面板确实在刷新）。</summary>
    public string LastText { get; private set; } = string.Empty;

    /// <summary>原地覆写面板文本（每帧调用，不分配新节点）。</summary>
    /// <param name="fps">当前帧率。</param>
    /// <param name="pitchDegrees">摄像机 pitch（绕 X，度）。</param>
    /// <param name="yawDegrees">摄像机 yaw（绕 Y，度）。</param>
    /// <param name="casts">技能施放累计次数（本会话）。</param>
    /// <param name="bulletCount">场上带 ProjectileMotion 的实体数。</param>
    public void Refresh(float fps, float pitchDegrees, float yawDegrees, int casts, int bulletCount)
    {
        LastText =
            "FPS " + fps.ToString("F1", CultureInfo.InvariantCulture) + "\n"
            + "相机 pitch " + pitchDegrees.ToString("F1", CultureInfo.InvariantCulture) + "°"
            + "  yaw " + yawDegrees.ToString("F1", CultureInfo.InvariantCulture) + "°\n"
            + "开火 casts=" + casts.ToString(CultureInfo.InvariantCulture)
            + "  子弹=" + bulletCount.ToString(CultureInfo.InvariantCulture);
        _label.Text = LastText;
    }
}
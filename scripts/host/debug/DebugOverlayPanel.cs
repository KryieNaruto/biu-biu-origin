using System;
using System.Globalization;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 常驻 debug 面板：屏幕右上角显示 FPS 与摄像机 pitch/yaw，每帧原地覆写。
/// <para>
/// <b>开发期默认常驻</b>（<c>ShowDebugPanel</c> 默认开），release 导出可在 Inspector 关掉。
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
            AutowrapMode = TextServer.AutowrapMode.Off,
        };
        _label.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.98f)); // arch-ok: 表现参数（debug 文本配色），非玩法数值
        _label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f)); // arch-ok: 表现参数（描边色），非玩法数值
        _label.AddThemeConstantOverride("outline_size", 4); // arch-ok: 表现参数（描边粗细），非玩法数值
        _label.AddThemeFontSizeOverride("font_size", 14); // arch-ok: 表现参数（debug 字号），非玩法数值

        // 贴右上角，向左/下留边距。
        _label.SetAnchorsAndOffsetsPreset(Godot.Control.LayoutPreset.TopRight);
        _label.OffsetLeft = -260; // arch-ok: 表现参数（面板宽度），非玩法数值
        _label.OffsetTop = 12;    // arch-ok: 表现参数（面板边距），非玩法数值
        _label.OffsetRight = -12; // arch-ok: 表现参数（面板边距），非玩法数值
        _label.OffsetBottom = 92; // arch-ok: 表现参数（面板高度），非玩法数值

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
    /// <param name="gitCommit">当前检出的 git 短提交号（<see cref="ResolveGitCommit"/>；读不到为 "unknown"）。</param>
    public void Refresh(float fps, float pitchDegrees, float yawDegrees, int casts, int bulletCount, string gitCommit)
    {
        LastText =
            "FPS " + fps.ToString("F1", CultureInfo.InvariantCulture) + "\n"
            + "相机 pitch " + pitchDegrees.ToString("F1", CultureInfo.InvariantCulture) + "°"
            + "  yaw " + yawDegrees.ToString("F1", CultureInfo.InvariantCulture) + "°\n"
            + "开火 casts=" + casts.ToString(CultureInfo.InvariantCulture)
            + "  子弹=" + bulletCount.ToString(CultureInfo.InvariantCulture) + "\n"
            + "git " + gitCommit;
        _label.Text = LastText;
    }

    /// <summary>读当前检出的 git 短提交号（开发期对照版本用；读不到返回 "unknown"）。</summary>
    public static string ResolveGitCommit()
    {
        try
        {
            string root = ProjectSettings.GlobalizePath("res://");
            string dotGit = System.IO.Path.Combine(root, ".git");
            if (!System.IO.Directory.Exists(dotGit) && !System.IO.File.Exists(dotGit))
            {
                return "unknown";
            }

            // 普通检出：.git 是目录；worktree：.git 是文件，内容 "gitdir: <绝对或相对路径>"。
            string gitDir = dotGit;
            if (System.IO.File.Exists(dotGit))
            {
                string pointer = System.IO.File.ReadAllText(dotGit).Trim();
                const string Prefix = "gitdir:";
                if (!pointer.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    return "unknown";
                }
                string target = pointer.Substring(Prefix.Length).Trim();
                gitDir = System.IO.Path.IsPathRooted(target) ? target : System.IO.Path.GetFullPath(System.IO.Path.Combine(root, target));
            }

            // worktree 的 refs 在公共仓库目录（commondir 指向它）；HEAD 在 worktree 自己的 gitDir 里。
            string commonDir = gitDir;
            string commonPointer = System.IO.Path.Combine(gitDir, "commondir");
            if (System.IO.File.Exists(commonPointer))
            {
                string target = System.IO.File.ReadAllText(commonPointer).Trim();
                commonDir = System.IO.Path.IsPathRooted(target)
                    ? target
                    : System.IO.Path.GetFullPath(System.IO.Path.Combine(gitDir, target));
            }

            string headPath = System.IO.Path.Combine(gitDir, "HEAD");
            if (!System.IO.File.Exists(headPath))
            {
                return "unknown";
            }

            string head = System.IO.File.ReadAllText(headPath).Trim();
            if (head.StartsWith("ref:", StringComparison.Ordinal))
            {
                string refName = head.Substring(4).Trim();
                string relative = refName.Replace('/', System.IO.Path.DirectorySeparatorChar);

                // 先找 worktree 私有 refs，再找公共 refs。
                foreach (string baseDir in new[] { gitDir, commonDir })
                {
                    string refPath = System.IO.Path.Combine(baseDir, relative);
                    if (System.IO.File.Exists(refPath))
                    {
                        return Shorten(System.IO.File.ReadAllText(refPath).Trim());
                    }
                }

                // 引用被 pack 进 packed-refs 时从那里找。
                foreach (string baseDir in new[] { gitDir, commonDir })
                {
                    string packedPath = System.IO.Path.Combine(baseDir, "packed-refs");
                    if (!System.IO.File.Exists(packedPath))
                    {
                        continue;
                    }
                    foreach (string line in System.IO.File.ReadAllLines(packedPath))
                    {
                        int space = line.IndexOf(' ');
                        if (space > 0 && line.Substring(space + 1).Trim() == refName)
                        {
                            return Shorten(line.Substring(0, space));
                        }
                    }
                }
                return "unknown";
            }

            return Shorten(head);
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    private static string Shorten(string commit)
    {
        return commit.Length > ShortCommitLength ? commit.Substring(0, ShortCommitLength) : commit;
    }

    /// <summary>短提交号长度。</summary>
    private const int ShortCommitLength = 7; // arch-ok: git 短哈希长度（惯例），不是玩法数值
}
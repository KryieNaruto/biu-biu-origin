using System;
using System.IO;
using Game.Core.Content;
using Game.Data;
using Godot;

namespace Game.Host;

/// <summary>
/// 预设编辑器保存后，轮询 <c>data/generated/.reload-stamp</c> 的代次戳；变了就重载当前场景，
/// 让内容在 <c>_Ready</c> 里重新从 <c>data/generated/*.json</c> 构建。
/// <para>
/// <b>为什么不原地重建</b>：<see cref="CharacterContentSet"/> 明确禁止二次构建，安全的重建边界就是
/// <see cref="SceneTree.ReloadCurrentScene"/>。为什么不用 JSON 的 mtime：生成器非原子写，
/// mtime 变化发生在文件写完之前，轮询会读到半文件。
/// </para>
/// <para>
/// 仅 debug 构建默认启用；导出包里 <see cref="OS.IsDebugBuild"/> 为 false，watcher 挂在场景上也什么都不做。
/// 任何 IO 失败都视为「没有变化」，热重载绝不把游戏弄崩。
/// </para>
/// </summary>
public sealed partial class ContentReloadWatcher : Node
{
    /// <summary>debug 轮询间隔，非玩法数值。</summary>
    public const float PollIntervalSeconds = 0.5f; // arch-ok: debug 轮询间隔，非玩法数值

    private const string StampFileName = ".reload-stamp";

    private string? _lastStamp;
    private float _pollAccumulator;

    /// <summary>是否启用轮询。默认只在 debug 构建启用，导出包不重载。</summary>
    public bool Enabled { get; set; } = OS.IsDebugBuild();

    /// <summary>代次戳的绝对路径。</summary>
    public static string StampPath => Path.Combine(GeneratedContentSet.DefaultDirectory(), StampFileName);

    /// <summary>判定逻辑的唯一实现见 <see cref="ContentReloadStamp.ShouldReload"/>。</summary>
    public static bool ShouldReload(string? previous, string? current)
        => ContentReloadStamp.ShouldReload(previous, current);

    /// <summary>挂到 <paramref name="owner"/> 下；已有同名子节点则复用，不重复挂。</summary>
    public static ContentReloadWatcher Attach(Node owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        foreach (Node child in owner.GetChildren())
        {
            if (child is ContentReloadWatcher existing)
            {
                return existing;
            }
        }

        var watcher = new ContentReloadWatcher { Name = nameof(ContentReloadWatcher) };
        owner.AddChild(watcher);
        return watcher;
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        // 启动时读一次作为基线，**不**重载：当前场景刚用这一代内容构建过。
        _lastStamp = ReadStamp();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            return;
        }

        _pollAccumulator += (float)delta;
        if (_pollAccumulator < PollIntervalSeconds)
        {
            return;
        }

        _pollAccumulator = 0f;
        string? current = ReadStamp();
        if (ShouldReload(_lastStamp, current))
        {
            _lastStamp = current;
            GD.Print("[热更] 检测到内容代次变化，重载当前场景");
            GetTree().ReloadCurrentScene();
            return;
        }

        _lastStamp = current;
    }

    private static string? ReadStamp()
    {
        try
        {
            string path = StampPath;
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception)
        {
            // 读不到 = 没有变化。热重载是附加能力，不能因为它让游戏起不来。
            return null;
        }
    }
}
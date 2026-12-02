using System;

namespace Game.Core.Content;

/// <summary>
/// 内容热重载的**纯逻辑判定**：「代次戳」从旧值变成新值时才需要重载。
/// <para>
/// <b>为什么住在这里而不是直接写在 watcher 里</b>：watcher 继承 <c>Godot.Node</c>，
/// 测试工程只编译引擎无关的 <c>scripts/core/**</c>（见 <c>tests/BiuBiuOrigin.Tests.csproj</c>）。
/// 把这条判定单独放在零 Godot 的文件里，才能在裸测试进程里钉住真值表；
/// <c>ContentReloadWatcher.ShouldReload</c> 只是转发到这里，不复制一份逻辑。
/// </para>
/// </summary>
public static class ContentReloadStamp
{
    /// <summary>
    /// 是否需要重载：<paramref name="previous"/> 与 <paramref name="current"/> 都非空且不同。
    /// <para>
    /// 首次（previous 为 null/空）或戳缺失（current 为 null/空）一律不重载 ——
    /// 启动时读到的第一代内容就是接下来要用的内容；文件读失败也不能被误判成「变了」。
    /// </para>
    /// </summary>
    public static bool ShouldReload(string? previous, string? current)
    {
        return !string.IsNullOrEmpty(previous)
            && !string.IsNullOrEmpty(current)
            && !string.Equals(previous, current, StringComparison.Ordinal);
    }
}
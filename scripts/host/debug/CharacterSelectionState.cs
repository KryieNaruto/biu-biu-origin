namespace Game.Host.Debug;

/// <summary>
/// 「人物选择」的跨场景选择状态：记录玩家在面板里选中的变体 id。
/// <para>
/// <b>为什么是静态字段</b>：选中人物后要把场景整个重启（<c>ReloadCurrentScene</c>）才能用新角色生成世界，
/// 而重启会销毁所有节点实例 —— 实例字段活不过这一次重启。静态字段活在进程里，正好用来跨越
/// 「点按钮 → 重启场景 → 新场景读回选择」这一条线。
/// </para>
/// <para>
/// <b>为什么不直接改配置/写文件</b>：这只是一次会话内的临时选择，不值得落盘；
/// 进程结束即遗忘，符合"临时选择"的语义。
/// </para>
/// </summary>
public static class CharacterSelectionState
{
    /// <summary>已选中的变体 id；<c>null</c>/空 = 未选择（用调用方给的默认变体）。</summary>
    public static string? SelectedVariantId { get; set; }

    /// <summary>
    /// 返回最终要用的变体 id：选过就用选中的，否则回落到 <paramref name="fallback"/>。
    /// </summary>
    /// <param name="fallback">未选择时的默认变体 id。</param>
    public static string Override(string fallback) =>
        string.IsNullOrEmpty(SelectedVariantId) ? fallback : SelectedVariantId!;

    /// <summary>清空选择（例如场景自己决定不再沿用上次选择时）。</summary>
    public static void Clear() => SelectedVariantId = null;
}
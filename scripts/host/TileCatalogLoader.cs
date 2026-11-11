using Game.Spawn.Rooms;
using Godot;

namespace Game.Host;

// ─────────────────────────────────────────────────────────────────────────────
// 铺砖表的装载入口（唯一碰 FileAccess 的地方）。
//
// 分层理由：Game.Core.Rooms 刻意零 Godot 依赖（规则2 的引擎边界），
// 所以「读文件」这一步留在 Host。核心层只接受**文本**，因此单测可以直接喂字符串。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>从 <c>res://</c> 读铺砖表并解析。</summary>
public static class TileCatalogLoader
{
    /// <summary>
    /// 装载表；文件不存在时返回默认空表（场景照常跑起来，用白盒兜底）。
    /// </summary>
    /// <param name="path">表路径。</param>
    public static TileCatalog Load(string path)
    {
        if (string.IsNullOrEmpty(path) || !FileAccess.FileExists(path))
        {
            return TileCatalogParser.Parse(string.Empty);
        }

        using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            return TileCatalogParser.Parse(string.Empty);
        }

        return TileCatalogParser.Parse(file.GetAsText());
    }
}

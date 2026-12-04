using Game.Core.Feedback;
using Godot;

namespace Game.Host;

// ─────────────────────────────────────────────────────────────────────────────
// 系统预设的装载入口（唯一碰 FileAccess 的地方）。
//
// 分层理由：Game.Core.Feedback 刻意零 Godot 依赖（规则2 的引擎边界），
// 所以「读文件」这一步留在 Host。核心层只接受**文本**，因此单测可以直接喂字符串。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>从 <c>res://</c> 读系统预设并解析。</summary>
public static class SystemPresetLoader
{
	/// <summary>
	/// 装载系统预设；文件不存在时返回默认值（场景照常跑起来，用代码兜底）。
	/// <para>回退说明只在这里打一次警告，避免每个字段一条日志把控制台刷满。</para>
	/// </summary>
	/// <param name="path">配置文件路径。</param>
	public static SystemPresetConfig Load(string path = "res://config/system_presets.json")
	{
		SystemPresetConfig config;
		if (string.IsNullOrEmpty(path) || !FileAccess.FileExists(path))
		{
			config = SystemPresetConfig.Parse(string.Empty);
		}
		else
		{
			using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
			config = file is null
				? SystemPresetConfig.Parse(string.Empty)
				: SystemPresetConfig.Parse(file.GetAsText());
		}

		if (config.Warnings.Count > 0)
		{
			GD.PushWarning("[系统预设] " + string.Join(" | ", config.Warnings));
		}
		return config;
	}
}
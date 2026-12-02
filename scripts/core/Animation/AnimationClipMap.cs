using System;
using System.Collections.Generic;

namespace Game.Core.Animation;

/// <summary>
/// 把数据表 <c>VisualPacks.AnimClips</c> 的一格文本解析成「规范状态 → 动画片段名」的映射，
/// 并在引擎实际可用的片段名列表里解析出真正要播放的片段。
/// <para>
/// <b>数据格式</b>：<c>idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death</c>。
/// 键是 <see cref="ActorAnimState"/> 的规范小写名，值是该角色实际动画片段的名字。
/// </para>
/// <para>
/// <b>为什么这类不认识 Godot、不认识数据层</b>：它是纯逻辑（J4），
/// 可以在无引擎的测试进程里逐条断言，坏掉时能被单独指认，也不会把「解析文本」和「加载资源」两件事搅在一起。
/// </para>
/// </summary>
public sealed class AnimationClipMap
{
	/// <summary>规范状态键（小写，对应 <see cref="ActorAnimState"/> 的成员名）。</summary>
	private static readonly string[] CanonicalKeys = { "idle", "walk", "run", "attack", "hurt", "dead" };

	private readonly Dictionary<ActorAnimState, string> _byState;

	/// <summary>没有任何映射：所有状态都按 <see cref="DefaultNameOf"/> 的默认名匹配。</summary>
	public static AnimationClipMap Empty { get; } = new();

	/// <summary>已配置的映射条数。</summary>
	public int Count => _byState.Count;

	private AnimationClipMap()
	{
		_byState = new Dictionary<ActorAnimState, string>();
	}

	/// <summary>
	/// 解析 <c>AnimClips</c> 文本。
	/// <para><c>null</c> / 空白 / 空串 → 返回 <see cref="Empty"/>（不抛异常：留空是合法配置，表示全用默认名）。</para>
	/// <para>任何非法项（缺 <c>=</c>、未知状态、空片段名、同一状态重复）→ 抛 <see cref="FormatException"/>，
	/// 因为「写错了」和「没写」必须可区分，静默忽略会让配置错误永远看不见。</para>
	/// </summary>
	/// <param name="text">一格文本，项目以逗号分隔；<c>=</c> 只按第一个切分（片段名可含 <c>|</c> 等字符，但不能含 <c>=</c>）。</param>
	/// <exception cref="FormatException">存在非法项时抛出。</exception>
	public static AnimationClipMap Parse(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return Empty;
		}

		AnimationClipMap map = new();
		string[] items = text.Split(',');
		for (int i = 0; i < items.Length; i++)
		{
			string item = items[i].Trim();
			int eq = item.IndexOf('=');
			if (eq < 0)
			{
				throw Invalid(text, i, item, "缺少 '='");
			}

			string key = item[..eq].Trim();
			string clip = item[(eq + 1)..].Trim();

			if (!TryParseState(key, out ActorAnimState state))
			{
				throw Invalid(text, i, item, $"未知状态键 '{key}'");
			}

			if (clip.Length == 0)
			{
				throw Invalid(text, i, item, "片段名为空");
			}

			if (map._byState.ContainsKey(state))
			{
				throw Invalid(text, i, item, $"状态 '{key}' 重复出现");
			}

			map._byState.Add(state, clip);
		}

		return map;
	}

	/// <summary>状态的默认片段名（未在映射里显式配置时使用）。</summary>
	/// <exception cref="ArgumentOutOfRangeException">传入了未定义的枚举值。</exception>
	public static string DefaultNameOf(ActorAnimState state)
	{
		return state switch
		{
			ActorAnimState.Idle => "idle",
			ActorAnimState.Walk => "walk",
			ActorAnimState.Run => "run",
			ActorAnimState.Attack => "attack",
			ActorAnimState.Hurt => "hurt",
			ActorAnimState.Dead => "dead",
			_ => throw new ArgumentOutOfRangeException(nameof(state), state, "未定义的动画状态。"),
		};
	}

	/// <summary>大小写不敏感地把文本键匹配到六个规范状态；失败返回 false。</summary>
	public static bool TryParseState(string? key, out ActorAnimState state)
	{
		state = default;
		if (string.IsNullOrWhiteSpace(key))
		{
			return false;
		}

		string trimmed = key.Trim();
		for (int i = 0; i < CanonicalKeys.Length; i++)
		{
			if (string.Equals(trimmed, CanonicalKeys[i], StringComparison.OrdinalIgnoreCase))
			{
				state = (ActorAnimState)i;
				return true;
			}
		}

		return false;
	}

	/// <summary>该状态想要的片段名：有配置用配置值，否则用默认名。</summary>
	public string WantedClipName(ActorAnimState state)
	{
		return _byState.TryGetValue(state, out string? configured) ? configured : DefaultNameOf(state);
	}

	/// <summary>
	/// 在引擎实际可用的片段名里找出该状态要播的片段。
	/// <para>
	/// 先找<b>完全相等</b>，再找以 <c>"|" + wanted</c> 结尾的片段 ——
	/// glTF 导出的片段名会带骨骼前缀（例如
	/// <c>CharacterArmature|CharacterArmature|CharacterArmature|Idle</c>），
	/// 数据里只写尾巴 <c>Idle</c>，靠后缀匹配接上。
	/// 第三档按 <c>|</c> 分段全等，兼容片段名在中间且尾部被截断的导出器。
	/// </para>
	/// <para>找不到返回 <c>null</c>，由调用方静默降级（例如保持上一段动画 / 停在绑定姿态）。</para>
	/// </summary>
	/// <param name="state">规范状态。</param>
	/// <param name="availableClips">引擎实际可用的片段名列表；<c>null</c> 或空时返回 <c>null</c>。</param>
	public string? Resolve(ActorAnimState state, IReadOnlyList<string> availableClips)
	{
		if (availableClips == null || availableClips.Count == 0)
		{
			return null;
		}

		string wanted = WantedClipName(state);

		for (int i = 0; i < availableClips.Count; i++)
		{
			if (string.Equals(availableClips[i], wanted, StringComparison.Ordinal))
			{
				return availableClips[i];
			}
		}

		string suffix = "|" + wanted;
		for (int i = 0; i < availableClips.Count; i++)
		{
			string? clip = availableClips[i];
			if (clip != null && clip.EndsWith(suffix, StringComparison.Ordinal))
			{
				return clip;
			}
		}

		// 第三档：按 '|' 分段全等。部分导出器的片段名是
		// CharacterArmature|CharacterArmature|CharacterArmature|Death|CharacterArmature|Dea
		// —— 片段名在中间、尾部被截断，既不是全等也不以 |Death 结尾。
		for (int i = 0; i < availableClips.Count; i++)
		{
			string? clip = availableClips[i];
			if (clip is null)
			{
				continue;
			}
			string[] segments = clip.Split('|');
			for (int s = 0; s < segments.Length; s++)
			{
				if (string.Equals(segments[s], wanted, StringComparison.Ordinal))
				{
					return clip;
				}
			}
		}

		return null;
	}

	/// <summary>该状态是否循环播放：待机与移动循环，攻击/受击/死亡只播一次。</summary>
	public static bool IsLooped(ActorAnimState state)
	{
		return state switch
		{
			ActorAnimState.Idle => true,
			ActorAnimState.Walk => true,
			ActorAnimState.Run => true,
			ActorAnimState.Attack => false,
			ActorAnimState.Hurt => false,
			ActorAnimState.Dead => false,
			_ => throw new ArgumentOutOfRangeException(nameof(state), state, "未定义的动画状态。"),
		};
	}

	private static FormatException Invalid(string original, int index, string item, string reason)
	{
		return new FormatException(
			$"非法的动画片段映射：第 {index + 1} 项 \"{item}\" {reason}。" +
			$"原始文本：\"{original}\"。" +
			"合法状态键：idle/walk/run/attack/hurt/dead，格式为 state=clip。");
	}
}
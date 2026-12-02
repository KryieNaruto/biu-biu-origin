using System;
using Game.Core.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Animation;

/// <summary>
/// <see cref="AnimationClipMap"/> 的验收用例：把「文本解析」「片段解析」「循环判定」钉成可执行的事实。
/// <para>
/// 这类是纯逻辑（J4），不依赖 Godot 与数据层，可直接在测试进程里断言；
/// 尤其要钉住 glTF 导出片段名带骨骼前缀的<b>后缀匹配</b>，它是「明明配了名字却播不出来」的常见断点。
/// </para>
/// </summary>
[TestClass]
public sealed class AnimationClipMapTests
{
	private static readonly string[] PrefixedClips =
	{
		"CharacterArmature|CharacterArmature|CharacterArmature|Idle",
		"CharacterArmature|CharacterArmature|CharacterArmature|Run",
	};

	/// <summary>空文本 / 空白 → Empty，Count 为 0（留空是合法配置，不抛异常）。</summary>
	[TestMethod]
	public void Parse_BlankText_ReturnsEmpty()
	{
		Assert.AreEqual(0, AnimationClipMap.Parse(null).Count);
		Assert.AreEqual(0, AnimationClipMap.Parse("").Count);
		Assert.AreEqual(0, AnimationClipMap.Parse("   ").Count);
	}

	/// <summary>六个状态的完整映射：条数正确，且配置值优先于默认名。</summary>
	[TestMethod]
	public void Parse_FullMapping_KeepsConfiguredNames()
	{
		AnimationClipMap map = AnimationClipMap.Parse(
			"idle=Idle,walk=Walk,run=Run,attack=Idle_Atta,hurt=HitReact,dead=Death");

		Assert.AreEqual(6, map.Count);
		Assert.AreEqual("Run", map.WantedClipName(ActorAnimState.Run));
		Assert.AreEqual("HitReact", map.WantedClipName(ActorAnimState.Hurt));
	}

	/// <summary>Resolve 的后缀匹配：数据只写尾巴 Run，引擎片段名带骨骼前缀也能接上。</summary>
	[TestMethod]
	public void Resolve_SuffixMatch_FindsPrefixedClip()
	{
		AnimationClipMap map = AnimationClipMap.Parse("run=Run");

		string? resolved = map.Resolve(ActorAnimState.Run, PrefixedClips);

		Assert.AreEqual("CharacterArmature|CharacterArmature|CharacterArmature|Run", resolved);
	}

	/// <summary>精确匹配优先于后缀匹配：同时存在 "Run" 与 "X|Run" 时返回 "Run"。</summary>
	[TestMethod]
	public void Resolve_ExactMatchWinsOverSuffix()
	{
		AnimationClipMap map = AnimationClipMap.Parse("run=Run");
		string[] clips = { "X|Run", "Run" };

		string? resolved = map.Resolve(ActorAnimState.Run, clips);

		Assert.AreEqual("Run", resolved);
	}

	/// <summary>多段骨骼前缀 + 尾部截断：片段名在中间，按 '|' 分段全等解析。</summary>
	[TestMethod]
	public void Resolve_SegmentMatch_HandlesMultiPrefixedTruncatedNames()
	{
		AnimationClipMap map = AnimationClipMap.Parse("attack=Punch,hurt=HitReact,dead=Death");
		string[] clips =
		{
			"CharacterArmature|CharacterArmature|CharacterArmature|Death|CharacterArmature|Dea",
			"CharacterArmature|CharacterArmature|CharacterArmature|HitReact|CharacterArmature|",
			"CharacterArmature|CharacterArmature|CharacterArmature|Punch|CharacterArmature|Pun",
		};

		Assert.AreEqual(clips[2], map.Resolve(ActorAnimState.Attack, clips));
		Assert.AreEqual(clips[1], map.Resolve(ActorAnimState.Hurt, clips));
		Assert.AreEqual(clips[0], map.Resolve(ActorAnimState.Dead, clips));
	}

	/// <summary>空映射用默认名：Attack → attack，且能解析到 "...|attack"。</summary>
	[TestMethod]
	public void Resolve_EmptyMap_UsesDefaultName()
	{
		Assert.AreEqual("attack", AnimationClipMap.Empty.WantedClipName(ActorAnimState.Attack));

		string[] clips = { "CharacterArmature|CharacterArmature|attack" };

		string? resolved = AnimationClipMap.Empty.Resolve(ActorAnimState.Attack, clips);

		Assert.AreEqual("CharacterArmature|CharacterArmature|attack", resolved);
	}

	/// <summary>找不到 → null：可用片段为空，或没有任何名字匹配。</summary>
	[TestMethod]
	public void Resolve_NoMatch_ReturnsNull()
	{
		AnimationClipMap map = AnimationClipMap.Parse("run=Run");

		Assert.IsNull(map.Resolve(ActorAnimState.Run, Array.Empty<string>()));
		Assert.IsNull(map.Resolve(ActorAnimState.Run, new[] { "Idle", "Walk" }));
		Assert.IsNull(map.Resolve(ActorAnimState.Run, null!));
	}

	/// <summary>非法映射必须抛 FormatException，而不是被静默忽略。</summary>
	[TestMethod]
	public void Parse_InvalidItems_ThrowFormatException()
	{
		Assert.ThrowsExactly<FormatException>(() => AnimationClipMap.Parse("jump=Jump"));
		Assert.ThrowsExactly<FormatException>(() => AnimationClipMap.Parse("idle"));
		Assert.ThrowsExactly<FormatException>(() => AnimationClipMap.Parse("idle=Idle,idle=Idle2"));
		Assert.ThrowsExactly<FormatException>(() => AnimationClipMap.Parse("idle="));
	}

	/// <summary>循环判定：待机与移动循环，攻击/受击/死亡只播一次。</summary>
	[TestMethod]
	public void IsLooped_LoopsLocomotionOnly()
	{
		Assert.IsTrue(AnimationClipMap.IsLooped(ActorAnimState.Idle));
		Assert.IsTrue(AnimationClipMap.IsLooped(ActorAnimState.Walk));
		Assert.IsTrue(AnimationClipMap.IsLooped(ActorAnimState.Run));
		Assert.IsFalse(AnimationClipMap.IsLooped(ActorAnimState.Attack));
		Assert.IsFalse(AnimationClipMap.IsLooped(ActorAnimState.Hurt));
		Assert.IsFalse(AnimationClipMap.IsLooped(ActorAnimState.Dead));
	}

	/// <summary>状态键大小写不敏感：RUN 也能解析成 Run。</summary>
	[TestMethod]
	public void Parse_StateKeyIsCaseInsensitive()
	{
		AnimationClipMap map = AnimationClipMap.Parse("RUN=Run");

		Assert.AreEqual(1, map.Count);
		Assert.AreEqual("Run", map.WantedClipName(ActorAnimState.Run));
	}
}
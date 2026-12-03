using System;

namespace Game.Core.Content;

/// <summary>
/// 外观包契约（<c>combat.xlsx / ArtPacks</c> 的一行）中与战斗表现相关的那部分。
/// <para>
/// <b>T198 起命中 / 销毁特效的唯一来源</b>：命中特效不再挂在 Weapons 表上，而是由
/// 「开枪那件产物的外观包」统一描述 —— 有弹体的走子弹的 <c>ArtPacks</c>，近战 / 瞬发走武器的。
/// 子弹被销毁时使用本包的 <see cref="DeathVisual"/>。
/// </para>
/// <para>
/// 两个引用都指向 <c>Effects.Id</c>；空引用 = 该外观包不配这类特效（不是数据错误）。
/// </para>
/// </summary>
public sealed class ArtPackContract
{
	/// <summary>构造一条外观包契约。</summary>
	/// <param name="id">表内行序槽位号（由绑定器按 ArtPacks 行序发号）。</param>
	/// <param name="defId">外观包主键（= <c>ArtPacks.Id</c>）。</param>
	/// <param name="modelPath">模型资源路径（空 = 无模型）。</param>
	/// <param name="scale">模型缩放（1 = 原尺寸）。</param>
	/// <param name="animClips">动画片段配置（原样字符串；空 = 无动画）。</param>
	/// <param name="hitVisual">命中特效引用（指向 Effects.Id；空 = 不配）。</param>
	/// <param name="deathVisual">销毁特效引用（指向 Effects.Id；空 = 不配）。</param>
	public ArtPackContract(
		int id,
		string defId,
		string modelPath = "",
		float scale = 1f,
		string animClips = "",
		in ContentRef hitVisual = default,
		in ContentRef deathVisual = default)
	{
		if (string.IsNullOrEmpty(defId))
		{
			throw new ArgumentException("外观包 id 不能为空（ArtPacks.Id 是表主键）。", nameof(defId));
		}
		Id = id;
		DefId = defId;
		ModelPath = modelPath ?? string.Empty;
		Scale = scale;
		AnimClips = animClips ?? string.Empty;
		HitVisual = hitVisual;
		DeathVisual = deathVisual;
	}

	/// <summary>内部分槽位号（由绑定器按 ArtPacks 行序发号）。</summary>
	public int Id { get; }

	/// <summary>外观包主键（= <c>combat.xlsx / ArtPacks.Id</c>）。</summary>
	public string DefId { get; }

	/// <summary>模型资源路径（空 = 无模型）。来自 <c>ArtPacks.ModelPath</c>。</summary>
	public string ModelPath { get; }

	/// <summary>模型缩放（1 = 原尺寸）。来自 <c>ArtPacks.Scale</c>。</summary>
	public float Scale { get; }

	/// <summary>动画片段配置（原样字符串；空 = 无动画）。来自 <c>ArtPacks.AnimClips</c>。</summary>
	public string AnimClips { get; }

	/// <summary>命中特效引用（指向 <c>Effects.Id</c>；空 = 该包不配命中特效）。</summary>
	public ContentRef HitVisual { get; }

	/// <summary>销毁特效引用（指向 <c>Effects.Id</c>；空 = 该包不配销毁特效）。</summary>
	public ContentRef DeathVisual { get; }

	/// <summary>
	/// 按外观包 id 解析命中表现（特效槽位 / 顿帧 / 震屏）。
	/// <para>
	/// 这是命中特效的<b>唯一解析入口</b>：调用方只提供「哪件产物的外观包 id」，
	/// 不再自己读武器契约上的旧列。T211 起 <c>Effects</c> 表只剩存活时长，
	/// 顿帧 / 震屏列已删除，故 <paramref name="hitStopMs"/> / <paramref name="shakeIntensity"/>
	/// 恒返回中性值 0（保留出参只是为了让既有调用方无需改签名）。
	/// </para>
	/// <para>
	/// 包不存在 / 没配 <see cref="HitVisual"/> / 特效行查不到 —— 一律返回 <c>false</c>
	/// 并给出中性值（<see cref="ContentIndex.NoneSlot"/> + 0 + 0），表示「不播命中表现」，不是错误。
	/// </para>
	/// </summary>
	public static bool TryResolveHitVisual(
		ContentIndex index,
		string artPackId,
		out int effectSlot,
		out float hitStopMs,
		out float shakeIntensity)
	{
		effectSlot = ContentIndex.NoneSlot;
		hitStopMs = 0f;
		shakeIntensity = 0f;

		if (index is null || string.IsNullOrEmpty(artPackId))
		{
			return false;
		}

		int packSlot = index.ArtPackSlotOf(artPackId);
		ArtPackContract? pack = index.GetArtPack(packSlot);
		if (pack is null || pack.HitVisual.IsEmpty)
		{
			return false;
		}

		int slot = index.EffectSlotOf(pack.HitVisual);
		EffectContract? effect = index.GetEffect(slot);
		if (effect is null)
		{
			return false;
		}

		effectSlot = slot;
		return true;
	}
}
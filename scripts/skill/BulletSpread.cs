using System;
using System.Numerics;
using Game.Core;
using Game.Core.Content;
using Game.Core.Randomness;

namespace Game.Skill;

/// <summary>
/// <b>一次开火的子弹散布纯数学</b>：给定投送参数，回答「这次到底打几颗、第几条沿什么方向飞」。
/// <para>
/// 刻意不碰 ECS、不查表、不分配：输入是 <see cref="ProjectileDeliveryParams"/> 与一个随机子流，
/// 输出是数量与方向。这样散布规则可以被纯单测钉住，也便于将来下沉到 C++（只换调用点）。
/// </para>
/// </summary>
public static class BulletSpread
{
	/// <summary>本次开火生成几颗（<see cref="ProjectileDeliveryParams.PelletsPerShot"/> &lt;= 0 按 1 处理）。</summary>
	public static int PelletCount(in ProjectileDeliveryParams p) =>
		p.PelletsPerShot > 0 ? p.PelletsPerShot : 1;

	/// <summary>其中随机偏移的颗数，夹在 <c>[0, PelletCount]</c>。</summary>
	public static int ScatteredCount(in ProjectileDeliveryParams p) =>
		Math.Clamp(p.ScatteredPellets, 0, PelletCount(in p));

	/// <summary>散布扇面的<b>半角</b>（弧度）：总角度 / 2，夹在 <c>[0, 360]</c> 度。</summary>
	public static float HalfAngleRadians(in ProjectileDeliveryParams p) =>
		Math.Clamp(p.SpreadDegrees, 0f, 360f) * 0.5f * (MathF.PI / 180f); // arch-ok: 角度换算

	/// <summary>
	/// 第 <paramref name="pelletIndex"/> 颗的飞行方向。
	/// <para>
	/// 前置 <see cref="ScatteredCount"/> 颗各消费一次 <paramref name="spreadRandom"/>，
	/// 在 <c>[-半角, +半角]</c> 内均匀偏移；其余颗沿 <paramref name="aim"/> 精确飞行且<b>不消费随机</b>。
	/// 无散布、无随机源时一律返回 <paramref name="aim"/> 原方向。
	/// </para>
	/// <para>旋转轴恒为世界 Y：瞄准方向可能带 Y 分量，绕竖直轴偏转即可，不改变俯仰。</para>
	/// </summary>
	public static Vector3 Direction(Vector3 aim, int pelletIndex, in ProjectileDeliveryParams p, IRandomProvider? spreadRandom)
	{
		int scattered = ScatteredCount(in p);
		float half = HalfAngleRadians(in p);
		if (pelletIndex >= scattered || half <= 0f || spreadRandom is null)
		{
			return aim;
		}

		float offset = (spreadRandom.NextFloat() * 2f - 1f) * half; // arch-ok: 角度换算（[-half, +half]）
		return Vector3.Transform(aim, Quaternion.CreateFromAxisAngle(Vector3.UnitY, offset));
	}
}
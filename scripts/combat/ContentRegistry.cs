using System;

namespace Game.Combat;

/// <summary>内容表种类（工厂 / 铸造时的表选择）。</summary>
public static class ContentSpace
{
	/// <summary>物件表（<see cref="Game.Core.Content.ContentIndex.GetObject"/>）。</summary>
	public const int Object = 0;

	/// <summary>武器表（<see cref="Game.Core.Content.ContentIndex.GetWeapon"/>）。</summary>
	public const int Weapon = 1;

	/// <summary>子弹表（<see cref="Game.Core.Content.ContentIndex.GetProjectile"/>）。</summary>
	public const int Projectile = 2;  // arch-ok: 内容表枚举序号，结构性常量
}

/// <summary>
/// 战斗系统族的异常：装配错误（契约缺失）与结构性误用统一用它。
/// <para>为什么不用 <c>InvalidOperationException</c>：装配错误在启动阶段就该定位到"哪张表 / 哪个槽"，
/// 专用类型让宿主能把它和普通 bug 分开处理（前者提示策划改表，后者是程序 bug）。</para>
/// </summary>
public sealed class GameCombatException : Exception
{
	/// <summary>构造。</summary>
	public GameCombatException(string message)
		: base(message)
	{
	}

	/// <summary>构造（带内部异常）。</summary>
	public GameCombatException(string message, Exception inner)
		: base(message, inner)
	{
	}
}
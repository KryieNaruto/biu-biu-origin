namespace Game.Core.Content;

/// <summary>
/// 投射物的**运动学**：每帧位置怎么推进。
/// <para>
/// 运动模式只由 <c>combat.xlsx/Projectiles.Motion</c> 决定。Straight 之外的形状参数
/// （正弦周期、螺旋角速度等）都是固定运动学常量，不来自玩法数值。
/// 弹道系统按本枚举实现一次运动积分，新增一种运动 = 加一个枚举值 + 一处实现。
/// </para>
/// </summary>
/// <remarks>
/// ★ 2026-11-11（ARCHITECTURE §26.11 第 0.3 行）**改名**：本枚举原名 <c>ProjectileMotionKind</c>，
/// 与运行期组件 <c>Game.Combat.ProjectileMotionKind</c> 撞名。数据契约（"表里填的是哪种运动"）与
/// 运行期状态（"这颗子弹此刻怎么飞"）是两个概念，同一个类型名会让
/// 「<c>Game.Core.Content</c> 与 <c>Game.Combat</c> 同时 using」的文件里出现歧义，
/// 也会让人误以为可以把契约对象直接塞进 chunk（J2 一票否决，它带 string）。
/// 故契约侧加 <c>Kind</c> 后缀，运行期侧保持组件裸名（ECS.md §4.2 命名铁律）。
/// 语义与成员一字未变。
/// </remarks>
public enum ProjectileMotionKind : byte
{
	/// <summary>直线匀速（最常见）。</summary>
	Straight = 0,

	/// <summary>环绕发射者（卫星式弹幕）。</summary>
	Orbit = 2,

	/// <summary>正弦摆动（"蛇形弹"）。</summary>
	Wave = 3,

	/// <summary>回旋镖（飞出后返回发射者）。</summary>
	Boomerang = 4,

	/// <summary>螺旋外扩（涡流弹幕）。</summary>
	Spiral = 6,

	/// <summary>锚定在发射瞬间的位置（地雷 / 延时区域）。</summary>
	Anchor = 7,
}

/// <summary>
/// <b>投射物契约</b>：子弹的运动 + 速度/半径/寿命/伤害/穿透（T194）。
/// <para>
/// 命中行为只有一条固定规则：**打中即判定，按 <see cref="Pierce"/> 继续或结束**（T190）。
/// 没有命中策略 / 消亡行为的分支。
/// </para>
/// <para>
/// <b>数值一律是 float</b>：T147 已把 <c>combat.xlsx</c> 的数值列扁平化成字面量，
/// 运行期不再穿过规则层求值；规则层由 T153 统一收口。
/// </para>
/// <para>
/// 与 <see cref="WeaponContract"/> 的分工：武器回答「怎么发出去」，投射物回答「飞起来之后怎么算、怎么没的」。
/// 两者通过 <see cref="WeaponContract.Projectile"/> 的 <see cref="ContentRef"/> 连接，
/// 所以「一把枪换一颗子弹」= 改一个引用，不碰代码。
/// </para>
/// </summary>
public sealed class ProjectileContract
{
	/// <summary>构造一颗投射物契约（字段全部只读）。</summary>
	public ProjectileContract(
		int id,
		string defId,
		ProjectileMotionKind motion = ProjectileMotionKind.Straight,
		float speed = 0f,
		float radius = 0f,
		float lifetime = 0f,
		float damage = 0f,
		float pierce = 0f,
		int affixSlot0 = ContentIndex.NoneSlot,
		int affixSlot1 = ContentIndex.NoneSlot,
		int affixSlot2 = ContentIndex.NoneSlot,
		int affixSlot3 = ContentIndex.NoneSlot,
		int affixCount = 0,
		string artPack = "",
		string displayKey = "")
	{
		Id = id;
		DefId = defId ?? string.Empty;
		Motion = motion;
		ArtPack = artPack ?? string.Empty;
		DisplayKey = displayKey ?? string.Empty;

		Speed = speed;
		Radius = radius;
		Lifetime = lifetime;
		Damage = damage;
		Pierce = pierce;

		AffixSlot0 = affixSlot0;
		AffixSlot1 = affixSlot1;
		AffixSlot2 = affixSlot2;
		AffixSlot3 = affixSlot3;
		AffixCount = affixCount;
	}

	/// <summary>投射物数字 id（仓库槽位 / 存档用）。</summary>
	public int Id { get; }

	/// <summary>投射物定义 id（Excel 主键字符串）。</summary>
	public string DefId { get; }

	/// <summary>指向 ArtPacks.Id（T197 起子弹外观唯一来源）。</summary>
	public string ArtPack { get; }

	/// <summary>本地化展示键（空 = 用 DefId 兜底）。</summary>
	public string DisplayKey { get; }

	/// <summary>运动学。</summary>
	public ProjectileMotionKind Motion { get; }

	/// <summary>初速（米/秒）；未给出时可用武器 Speed。</summary>
	public float Speed { get; }

	/// <summary>碰撞半径（命中判定厚度）。</summary>
	public float Radius { get; }

	/// <summary>存活时长（秒）。</summary>
	public float Lifetime { get; }

	/// <summary>伤害。</summary>
	public float Damage { get; }

	/// <summary>穿透次数。</summary>
	public float Pierce { get; }

	/// <summary>本投射物挂的词条数量（0..4）。</summary>
	public int AffixCount { get; }

	/// <summary>词条槽位 0（ContentIndex.NoneSlot = 空）。</summary>
	public int AffixSlot0 { get; }

	/// <summary>词条槽位 1。</summary>
	public int AffixSlot1 { get; }

	/// <summary>词条槽位 2。</summary>
	public int AffixSlot2 { get; }

	/// <summary>词条槽位 3。</summary>
	public int AffixSlot3 { get; }

	/// <summary>按序号取词条槽位；越界返回 <see cref="ContentIndex.NoneSlot"/>。</summary>
	public int AffixSlot(int index) => index switch
	{
		0 => AffixSlot0,
		1 => AffixSlot1,
		2 => AffixSlot2,
		3 => AffixSlot3,
		_ => ContentIndex.NoneSlot,
	};

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("Projectile(", DefId.Length > 0 ? DefId : Id.ToString(), ", ", Motion.ToString(), ")");
}
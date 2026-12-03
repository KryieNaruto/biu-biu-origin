namespace Game.Core.Content;

/// <summary>
/// <b>命中特效契约</b>：一次「打中了」的表现参数（存活时长 / 顿帧 / 震屏强度）。
/// <para>
/// <b>为什么单独一张 Effects 表而不是把这三列塞进 Weapons</b>：同一种手感会被多把武器复用
/// （轻击特效给手枪 / 冲锋枪 / 弓，重击特效给大棒 / 左轮 / 狙击）。把它抽成一行，
/// 「换一把武器的命中手感」= 改 <c>Weapons.ImpactEffect</c> 一个引用，而不是在一行里改三个数。
/// 这与武器/子弹各自持有 <c>ArtPack</c> 引用的拼装思路一致。
/// </para>
/// <para>
/// <b>纪律</b>：本类型是纯粹的数据行（无行为方法）。命中特效参数全部来自 Excel，
/// 代码里不写任何时长 / 顿帧 / 震屏数值；表现层只读这里，不往这里写。
/// </para>
/// </summary>
public sealed class EffectContract
{
	/// <summary>构造一条命中特效契约（字段全部只读，靠构造器一次成型）。</summary>
	/// <param name="id">在 <see cref="ContentIndex"/> 里的槽位号（按表内行序稳定发号）。</param>
	/// <param name="defId">Excel 主键（<c>Effects.Id</c>，如 <c>fx_impact_light</c>）。</param>
	/// <param name="lifetimeSeconds">特效存活时长（秒）。</param>
	/// <param name="hitStopMs">命中顿帧时长（毫秒；0 = 不顿帧）。</param>
	/// <param name="shakeIntensity">震屏强度（表现层幅度，0 = 不震）。</param>
	/// <param name="artPack">指向 ArtPacks.Id（空 = 无模型）。</param>
	/// <param name="displayKey">本地化展示键（空 = 用 DefId 兜底）。</param>
	public EffectContract(
		int id,
		string defId,
		float lifetimeSeconds,
		float hitStopMs,
		float shakeIntensity,
		string artPack = "",
		string displayKey = "")
	{
		Id = id;
		DefId = defId ?? string.Empty;
		LifetimeSeconds = lifetimeSeconds;
		HitStopMs = hitStopMs;
		ShakeIntensity = shakeIntensity;
		ArtPack = artPack ?? string.Empty;
		DisplayKey = displayKey ?? string.Empty;
	}

	/// <summary>内容索引里的槽位号（= 表内行序；热路径只存这个 int）。</summary>
	public int Id { get; }

	/// <summary>特效定义 id（Excel 主键字符串，如 <c>fx_impact_light</c>）。</summary>
	public string DefId { get; }

	/// <summary>指向 ArtPacks.Id（T197 起特效外观唯一来源；空 = 无模型）。</summary>
	public string ArtPack { get; }

	/// <summary>本地化展示键（空 = 用 DefId 兜底）。</summary>
	public string DisplayKey { get; }

	/// <summary>特效存活时长（秒）。来自 <c>Effects.Lifetime</c>。</summary>
	public float LifetimeSeconds { get; }

	/// <summary>命中顿帧时长（毫秒）。来自 <c>Effects.HitStopMs</c>。</summary>
	public float HitStopMs { get; }

	/// <summary>震屏强度。来自 <c>Effects.ShakeIntensity</c>。</summary>
	public float ShakeIntensity { get; }

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("Effect(", DefId.Length > 0 ? DefId : Id.ToString(), ")");
}
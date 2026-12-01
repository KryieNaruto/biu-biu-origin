namespace Game.Core.Content;

/// <summary>
/// <b>命中特效契约</b>：一次「打中了」的表现参数（存活时长 / 顿帧 / 震屏强度）。
/// <para>
/// <b>为什么单独一张 Effects 表而不是把这三列塞进 Weapons</b>：同一种手感会被多把武器复用
/// （轻击特效给手枪 / 冲锋枪 / 弓，重击特效给大棒 / 左轮 / 狙击）。把它抽成一行，
/// 「换一把武器的命中手感」= 改 <c>Weapons.ImpactEffect</c> 一个引用，而不是在一行里改三个数。
/// 这与 <see cref="ObjectArchetype"/> 的子引用（谁都能指向任何 Def）是同一种拼装思路。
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
    /// <param name="objectDefId">指向的 <see cref="ObjectArchetype.IdHash"/>（Objects 的稳定哈希，热路径比较用）。</param>
    /// <param name="lifetimeSeconds">特效存活时长（秒）。</param>
    /// <param name="hitStopMs">命中顿帧时长（毫秒；0 = 不顿帧）。</param>
    /// <param name="shakeIntensity">震屏强度（表现层幅度，0 = 不震）。</param>
    public EffectContract(
        int id,
        string defId,
        int objectDefId,
        float lifetimeSeconds,
        float hitStopMs,
        float shakeIntensity)
    {
        Id = id;
        DefId = defId ?? string.Empty;
        ObjectDefId = objectDefId;
        LifetimeSeconds = lifetimeSeconds;
        HitStopMs = hitStopMs;
        ShakeIntensity = shakeIntensity;
    }

    /// <summary>内容索引里的槽位号（= 表内行序；热路径只存这个 int）。</summary>
    public int Id { get; }

    /// <summary>特效定义 id（Excel 主键字符串，如 <c>fx_impact_light</c>）。</summary>
    public string DefId { get; }

    /// <summary>
    /// 指向的物体原型哈希（= <see cref="ObjectArchetype.IdHash"/>，也就是 <see cref="ContentHash.Fnv1a32"/> 的结果）。
    /// <para>用哈希而不是 <see cref="ObjectArchetype"/> 引用：契约要能进 ECS 组件 / 存档（J2 只允许 int），
    /// 运行期用 <see cref="ContentIndex.ObjectSlotOfHash"/> 翻成物件槽位，不做字符串比较。</para>
    /// </summary>
    public int ObjectDefId { get; }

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
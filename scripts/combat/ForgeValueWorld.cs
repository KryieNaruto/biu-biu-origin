using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;

namespace Game.Combat;

// 铸造求值环境（T20 从 CastSystem.cs 迁出：CastSystem 已删除，但内容工厂仍在用它）。
// 唯一职责：把「链深 / 可发动数 / 随机源」等运行期量交给 ValueResolver，不持有任何游戏状态。

/// <summary>
/// 求值环境：把「链深 / 可发动数 / 性能预算 / 随机源 / 位矩阵」交给 <see cref="ValueResolver"/>。
/// <para>
/// <b>为什么是 struct</b>：它是每次铸造临时构造一次的对象，值类型让它活在栈上（零 GC）。
/// </para>
/// <para>
/// <b>为什么属性查询返回 false 而不是去查数值包</b>：数值包仓库属于 <c>Game.Data</c>（上层），
/// 战斗层反向依赖它会让依赖图翻转。所以这里把"取属性"委托给一个可选的宿主侧后端
/// （<c>StatQuery</c> 委托，由宿主在装配期注入）；没注入时按"未声明"处理，
/// 规则会回落到字面量——这正是 <see cref="IValueWorld"/> 契约里 <c>TryStat</c> 的设计意图。
/// </para>
/// </summary>
public readonly struct ForgeValueWorld : IValueWorld
{
    /// <summary>「按数值包取属性」的宿主侧后端签名（返回 false 表示该属性未声明）。</summary>
    public delegate bool StatQuery(in StatPackageIds ids, StatId id, out float value);

    private readonly ContentIndex _index;
    private readonly ContentRegistry _registry;
    private readonly IRandomProvider _random;
    private readonly StatQuery? _statQuery;
    private readonly int _chainDepth;
    private readonly int _chainCount;
    private readonly int _viableCount;
    private readonly int _tagCount;

    /// <summary>构造。</summary>
    public ForgeValueWorld(
        ContentIndex index,
        ContentRegistry registry,
        int chainDepth,
        int chainCount,
        int viableCount,
        IRandomProvider random,
        StatQuery? statQuery = null,
        int tagCount = ContentBitLimits.TagBits)
    {
        _index = index;
        _registry = registry;
        _chainDepth = chainDepth;
        _chainCount = chainCount;
        _viableCount = viableCount;
        _random = random;
        _statQuery = statQuery;
        _tagCount = tagCount;
    }

    /// <summary>内容表。</summary>
    public ContentIndex Index => _index;

    /// <summary>寄存器。</summary>
    public ContentRegistry Registry => _registry;

    /// <inheritdoc />
    public int ChainDepth => _chainDepth;

    /// <inheritdoc />
    public int ChainCount => _chainCount;

    /// <inheritdoc />
    public int ViableCount => _viableCount;

    /// <inheritdoc />
    public float Perf => 1f;

    /// <inheritdoc />
    public IRandomProvider Random => _random;

    /// <inheritdoc />
    public int TagCount => _tagCount;

    /// <inheritdoc />
    public bool TryStat(in StatPackageIds ids, StatId id, out float value)
    {
        if (_statQuery is null)
        {
            value = 0f;
            return false;
        }
        return _statQuery(in ids, id, out value);
    }

    /// <inheritdoc />
    public bool TryWeaponStat(StatId id, out float value)
    {
        // 链上没有武器时返回 false，规则会回落到 ValueRef.A（契约里写死的武器默认值）。
        value = 0f;
        return false;
    }

    /// <inheritdoc />
    public int Flags(byte tag) => 0;
}

using Game.Core;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;

namespace Game.Combat;

/// <summary>
/// <b>一次铸造请求</b>（值载荷）：把「铸造谁、在哪、朝哪、算什么阵营」打包成一个 unmanaged 结构，
/// 交给 <see cref="Game.Combat.Factory.EcsObjectFactory.TryCast"/> 同步消费。
/// <para>
/// <b>为什么保留这个结构</b>：它是铸造工厂 API 的入参（<c>TryCast(in CastRequest, out Entity)</c>），
/// 是「谁想造物」与「工厂怎么造物」之间唯一的值载荷。T20 删除了 <c>CastSystem</c> / <c>CastQueue</c>
/// （运行期开火已统一走 <c>ActorIntent → SkillCastSystem → FireProjectileSkill</c>），不再需要队列，
/// 投递方直接构造 <c>CastRequest</c> 调工厂。
/// </para>
/// <para>
/// <b>为什么全部字段都是 unmanaged</b>：它会在每帧开火路径上被构造，带字符串或列表就会变成 GC 源。
/// </para>
/// </summary>
public readonly struct CastRequest
{
    /// <summary>「没有该槽位 / 没有该实体」的哨兵。</summary>
    public const int NoSlot = -1;

    /// <summary>发射者实体（伤害归属与数值包来源；可为 <see cref="Entity.None"/> = 环境铸造）。</summary>
    public readonly Entity Source;

    /// <summary>这次铸造归属于哪个阵营（子弹按它判敌我；夺舍后由调用方改）。</summary>
    public readonly TeamId Team;

    /// <summary>技能槽位（五个固定槽之一；只作诊断与冷却归属，不影响选物）。</summary>
    public readonly SkillSlot Slot;

    /// <summary>武器寄存器槽位号（<see cref="ContentRegistry.DeclareSlot"/> 返回的那个 int；&lt; 0 表示不指定，走默认武器）。</summary>
    public readonly int WeaponSlotId;

    /// <summary>配方 tag 下标（&lt; 0 表示没有配方，直接按武器契约默认产物铸造）。</summary>
    public readonly int RecipeTagIndex;

    /// <summary>铸造原点（枪口 / 生成点）。</summary>
    public readonly NVector3 Origin;

    /// <summary>瞄准方向（已归一化；由调用方保证，系统不再归一化以省一次开方）。</summary>
    public readonly NVector3 AimDirection;

    /// <summary>瞄准点（世界坐标；<see cref="WeaponAimKind.AimPoint"/> 类武器靠它定方向）。</summary>
    public readonly NVector3 AimPoint;

    /// <summary>发射它的武器实体（可为 <see cref="Entity.None"/>）；用于「子弹继承武器属性」的链式求值。</summary>
    public readonly Entity SourceWeapon;

    /// <summary>可用法力（门控在铸造侧一次性判定，避免下游再查一次数值包）。</summary>
    public readonly float ManaAvailable;

    /// <summary>熔炉链深度（顶层为 0；子弹再射子弹时由生成方 +1，用来防无限递归）。</summary>
    public readonly int ChainDepth;

    /// <summary>构造。</summary>
    public CastRequest(
        Entity source,
        in NVector3 origin,
        in NVector3 aimDirection,
        TeamId team = TeamId.Neutral,
        SkillSlot slot = SkillSlot.None,
        int weaponSlotId = NoSlot,
        int recipeTagIndex = NoSlot,
        in NVector3 aimPoint = default,
        Entity sourceWeapon = default,
        float manaAvailable = 0f,
        int chainDepth = 0)
    {
        Source = source;
        Team = team;
        Slot = slot;
        WeaponSlotId = weaponSlotId;
        RecipeTagIndex = recipeTagIndex;
        Origin = origin;
        AimDirection = aimDirection;
        AimPoint = aimPoint;
        SourceWeapon = sourceWeapon;
        ManaAvailable = manaAvailable;
        ChainDepth = chainDepth;
    }

    /// <inheritdoc />
    public override string ToString() =>
        string.Concat("CastRequest(weapon=", WeaponSlotId.ToString(), ", recipe=", RecipeTagIndex.ToString(),
            ", depth=", ChainDepth.ToString(), ")");
}
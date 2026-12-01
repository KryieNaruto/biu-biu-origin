using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using NVector3 = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace Game.Combat.Factory;

/// <summary>
/// <b>内容驱动的铸造入口</b>：把「一条内容契约 + 一个能力组合」变成一次
/// <see cref="CapabilityAssembler"/>.TrySpawn 调用。
/// <para>
/// <b>为什么它必须存在</b>：武器射子弹、子弹到期再射一颗、子弹变成怪物 —— 语义上后两者已经没有武器参与
/// （子弹不是武器），但必须复用<b>同一段</b>建实体的代码，否则"武器射出的子弹"与"子弹分裂出的子弹"
/// 会各写一套组件清单，然后慢慢漂移成两套契约（红线 11）。
/// </para>
/// <para>
/// <b>本类不再自己拼组件清单</b>：搬迁前它有三个构造期数组（子弹 7 件 / 角色 6 件 / 特效 5 件）并逐条
/// <c>Set</c>，每个实体要付 6~7 次原型迁移；而 <c>ActorAssemblySystem</c> 另有一套。现在两者都只填
/// <see cref="SpawnInit"/>，组件集合由 <see cref="CapabilitySets"/> 唯一决定 —— 本类只负责
/// 「读契约 → 算数值 → 填初值」。
/// </para>
/// <para>
/// <b>三种产物的能力组合</b>（这是"子弹 / 怪物 / 特效"在数据上唯一的区别）：
/// </para>
/// <list type="bullet">
/// <item>子弹 = <see cref="Capability.Bullet"/>（会飞、产伤害、会老化，<b>不带</b>受击/血量）；</item>
/// <item>角色 = <see cref="Capability.Actor"/>（人物与怪物同一套，差异在数据行）；</item>
/// <item>特效 = <see cref="Capability.EffectBurst"/>（活一段时间的可见物，无判定无伤害）。</item>
/// </list>
/// </summary>
public sealed class ContentSpawner
{
    private readonly World _world;
    private readonly ContentIndex _index;
    private readonly IRandomProvider _random;
    private readonly CapabilityAssembler _assembler;
    private readonly ForgeValueWorld.StatQuery? _statQuery;

    /// <summary>构造。</summary>
    /// <param name="world">目标世界。</param>
    /// <param name="index">内容表（契约与物件原型）。</param>
    /// <param name="random">随机源（规则值求值用）。</param>
    /// <param name="statQuery">按数值包取属性的后端（<c>WStat:</c> 之类规则值需要它；不注入 = 按"未声明"处理）。</param>
    public ContentSpawner(World world, ContentIndex index, IRandomProvider random, ForgeValueWorld.StatQuery? statQuery = null)
    {
        _world = world ?? throw new System.ArgumentNullException(nameof(world));
        _index = index ?? throw new System.ArgumentNullException(nameof(index));
        _random = random ?? throw new System.ArgumentNullException(nameof(random));
        _statQuery = statQuery;
        _assembler = new CapabilityAssembler(world);
    }

    /// <summary>内容表。</summary>
    public ContentIndex Index => _index;

    /// <summary>能力装配器（审计/诊断/用例从这里读）。</summary>
    public CapabilityAssembler Assembler => _assembler;

    /// <summary>
    /// 造一颗子弹。
    /// </summary>
    /// <param name="projectileSlot">子弹契约槽位号。</param>
    /// <param name="position">出生点。</param>
    /// <param name="direction">飞行方向（已归一化）。</param>
    /// <param name="team">阵营。</param>
    /// <param name="source">发射者。</param>
    /// <param name="sourceWeapon">链上的武器实体（可空）。</param>
    /// <param name="chainDepth">链深。</param>
    /// <param name="damageScale">伤害倍率（分裂 / 链式衰减；1 = 不衰减）。</param>
    /// <param name="damageType">伤害类型（来自武器契约或链上一段子弹的快照，不在工厂里硬编码）。</param>
    /// <param name="produced">产物实体（帧末才真正存在）。</param>
    public bool TrySpawnProjectile(
        int projectileSlot,
        in NVector3 position,
        in NVector3 direction,
        TeamId team,
        Entity source,
        Entity sourceWeapon,
        int chainDepth,
        float damageScale,
        DamageType damageType,
        out Entity produced)
    {
        produced = Entity.None;
        ProjectileContract? contract = _index.GetProjectile(projectileSlot);
        if (contract is null)
        {
            return false;
        }

        ForgeValueWorld world = new ForgeValueWorld(_index, registry: null!, chainDepth, 0, 1, _random, _statQuery);
        ValueContext ctx = new ValueContext(world, default, _random);

        float speed = ValueResolver.Resolve(contract.Speed, in ctx);
        float lifetime = ValueResolver.Resolve(contract.Lifetime, in ctx);
        float radius = ValueResolver.Resolve(contract.Radius, in ctx);
        float damage = ValueResolver.Resolve(contract.Damage, in ctx) * damageScale;
        int archetypeSlot = _index.ObjectSlotOfHash(contract.ObjectDefId);

        SpawnInit init = SpawnInit.At(position, team);
        init.Transform.Rotation = LookRotation(in direction);
        // 是谁打的（SpawnTrace.Source）；sourceWeapon 是"子弹继承武器属性"要用的武器实体，两者不同。
        init.Source = source;

        // 运动学：发射瞬间定一次（rand: 类规则若每步重算，弹道会逐帧漂移）。
        init.Motion = new ProjectileMotion
        {
            Mode = contract.Motion,
            BaseSpeed = speed,
            RangeMeters = 0f,
            Traveled = 0f,
            Gravity = ValueResolver.Resolve(contract.Gravity, in ctx),
            HomingTurnDegrees = ValueResolver.Resolve(contract.HomingTurn, in ctx),
            LaunchDirection = direction,
            Age = 0f,
            PierceLeft = (int)ValueResolver.Resolve(contract.Pierce, in ctx),
            BounceLeft = (int)ValueResolver.Resolve(contract.Bounce, in ctx),
            ChainDepth = chainDepth,
            // ★ 必须显式写：组件的隐式默认值是 default(Entity)（Index==0），
            //   与"真实实体 0 号槽"撞值，会把"从没打过"误判成"打过 0 号目标"。
            LastHitTarget = Entity.None,
        };

        // 命中表现（特效槽位 / 顿帧 / 震屏）随伤害一起快照：链上武器实体身上那份契约指向的 Effects 行。
        // 无武器实体 / 契约没配 ImpactEffect 时取中性值（NoneSlot + 0 + 0）。
        ResolveImpact(sourceWeapon, out int effectSlot, out float hitStopMs, out float shakeIntensity);

        // 伤害快照：开火那一刻定死，之后随产物飞（命中结算只读它）。
        init.Damage = new DamageProfile
        {
            Amount = damage,
            Critical = false,
            CriticalMultiplier = 1f, // arch-ok: "不暴击"的中性倍率（暴击由开火方写；契约式路径不定暴击）
            // 来自武器契约或链上一段子弹的快照，不在工厂里硬编码。
            Type = damageType,
            SourceWeaponSlot = DamageProfile.NoSourceWeapon,
            SourceWeapon = sourceWeapon,
            Knockback = 0f,
            EffectSlot = effectSlot,
            HitStopMs = hitStopMs,
            ShakeIntensity = shakeIntensity,
        };

        init.Velocity = new Velocity { Linear = direction * speed, Angular = NVector3.Zero };

        // 判定形状：用同一个 Radius 做几何（命中检测两侧都读 Hurtbox.Radius）。
        // 子弹**没有** IncomingDamage 位 ⇒ 它不会被命中检测当成可挨打目标。
        init.Hurtbox = new Hurtbox { Radius = radius, Height = 0f };
        init.Lifespan = new Lifespan
        {
            RemainingSeconds = lifetime,
            TotalSeconds = lifetime,
            ExpireCause = DeathCause.Expired,
        };

        FillAppearanceBySlot(ref init, archetypeSlot);

        if (!_assembler.TrySpawn(Capability.Bullet, in init, SpawnReason.Fired, out produced))
        {
            produced = Entity.None;
            return false;
        }

        // 内容槽位（取代散落在 ProjectileState 里的两个 int）。
        _world.Commands.Set(produced, new ContentSlot
        {
            ObjectSlot = archetypeSlot,
            ContractSlot = projectileSlot,
            ContractKind = Capability.ProjectileMotion,
        });
        return true;
    }

    /// <summary>
    /// 从链上武器实体解析命中表现三件套。
    /// <para>
    /// <b>为什么从 <paramref name="sourceWeapon"/> 读武器契约</b>：本方法造的子弹已经脱离「技能开火」路径
    /// （分裂 / 到期派生），手上没有 <c>WeaponContract</c> 引用；链上武器实体身上的
    /// <see cref="WeaponState.ContractSlot"/> 是唯一还能找到那份契约的地方。
    /// </para>
    /// <para>
    /// 无武器实体 / 槽位无效 / 契约没配 <see cref="WeaponContract.ImpactEffect"/> / 特效行查不到 ——
    /// 一律取中性值（<see cref="ContentIndex.NoneSlot"/> + 0 + 0），表示「不播命中表现」，不是错误。
    /// </para>
    /// </summary>
    private void ResolveImpact(Entity sourceWeapon, out int effectSlot, out float hitStopMs, out float shakeIntensity)
    {
        effectSlot = ContentIndex.NoneSlot;
        hitStopMs = 0f;
        shakeIntensity = 0f;

        if (sourceWeapon.IsNone || !_world.TryGet(sourceWeapon, out WeaponState weaponState))
        {
            return;
        }

        WeaponContract? weapon = _index.GetWeapon(weaponState.ContractSlot);
        if (weapon is null || weapon.ImpactEffect.IsEmpty)
        {
            return;
        }

        int slot = _index.EffectSlotOf(weapon.ImpactEffect);
        EffectContract? effect = _index.GetEffect(slot);
        if (effect is null)
        {
            return;
        }

        effectSlot = slot;
        hitStopMs = effect.HitStopMs;
        shakeIntensity = effect.ShakeIntensity;
    }

    /// <summary>
    /// 造一个"角色实体"（能被命中检测看见、能被结算扣血的东西）。
    /// <para>
    /// <b>「武器射出怪物」与「子弹变成怪物」共用本方法</b>——这正是"高自由度拼装"的落点：
    /// 两者在数据上只是 <c>WeaponContract.Actor</c> 与 <c>ProjectileContract.OnExpireActor</c> 两列。
    /// </para>
    /// <para>
    /// <b>与本方法等价的另一条路</b>：<c>ActorAssemblySystem</c>（玩家/怪物从角色定义出生）。
    /// 两者都调 <see cref="CapabilityAssembler"/>.TrySpawn，于是**组件集合必然相同** ——
    /// 搬迁前这里只造 6 件、那里造 13 件，于是"子弹射出的怪物"没有 Health，打上去不掉血。
    /// </para>
    /// </summary>
    /// <param name="objectSlot">物件的槽位号（尺寸、外观、数值包都在物件那一行）。</param>
    public bool TrySpawnActor(int objectSlot, in NVector3 position, TeamId team, out Entity produced)
    {
        produced = Entity.None;
        ObjectArchetype? archetype = _index.GetObject(objectSlot);
        if (archetype is null)
        {
            return false;
        }

        SpawnInit init = SpawnInit.At(position, team);
        init.Hurtbox = new Hurtbox { Radius = archetype.Radius, Height = archetype.Height };
        FillAppearanceBySlot(ref init, objectSlot);

        // 角色 = Actor 组合位；带武器契约的物件额外获得 Firers + MuzzleLaunch（"持枪的怪"）。
        Capability capabilities = Capability.Actor;
        if (archetype.HasCapability(ObjectCapability.Weapon))
        {
            capabilities |= Capability.Firers | Capability.MuzzleLaunch;
        }

        if (!_assembler.TrySpawn(capabilities, in init, SpawnReason.Derived, out produced))
        {
            produced = Entity.None;
            return false;
        }

        _world.Commands.Set(produced, new ContentSlot
        {
            ObjectSlot = objectSlot,
            ContractSlot = ContentSlot.NoSlot,
            ContractKind = Capability.None,
        });
        return true;
    }

    /// <summary>
    /// 造一个特效实体（纯计时存在，无判定）。
    /// </summary>
    public bool TrySpawnEffect(int objectSlot, in NVector3 position, float lifetime, out Entity produced)
    {
        produced = Entity.None;
        ObjectArchetype? effectArchetype = _index.GetObject(objectSlot);
        if (effectArchetype is null)
        {
            return false;
        }

        SpawnInit init = SpawnInit.At(position, TeamId.Neutral);
        init.Lifespan = new Lifespan
        {
            RemainingSeconds = lifetime,
            TotalSeconds = lifetime,
            ExpireCause = DeathCause.Expired,
        };
        FillAppearanceBySlot(ref init, objectSlot);

        if (!_assembler.TrySpawn(Capability.EffectBurst, in init, SpawnReason.Placed, out produced))
        {
            produced = Entity.None;
            return false;
        }
        return true;
    }

    /// <summary>
    /// <b>视觉的唯一写入口</b>：按物件契约把「长什么样」填进初值（<see cref="View"/> + <see cref="ViewAppearance"/>）。
    /// <para>
    /// <b>为什么必须有这一个方法</b>：曾经子弹 / 物件 / 特效各自决定要不要带视觉，结果是"有的有 View、
    /// 有的没 View、有的有 View 却没有 ViewAppearance"，而数据表每行都填了 VisualPack —— 属于
    /// 「新增一种产物要改 N 处」的反例。收成一个方法后，三种产物的视觉写入路径只有一份。
    /// </para>
    /// <para>
    /// <b>为什么写 <see cref="ObjectArchetype.VisualSlot"/> 而不是模型路径</b>：组件必须 unmanaged（J2），
    /// 路径是字符串；它由宿主在装配期注册进 <c>ActorViewDirector</c>，槽位号是两者之间的接缝。
    /// 物件契约没给槽位（&lt; 0）时写 -1 = 未解析，表现层回退白模而不是让实体隐身。
    /// </para>
    /// </summary>
    private void FillAppearanceBySlot(ref SpawnInit init, int objectSlot)
    {
        ObjectArchetype? archetype = _index.GetObject(objectSlot);
        int visualSlot = archetype is null ? ContentIndex.NoneSlot : archetype.VisualSlot;

        init.View = new View { Slot = 0, Kind = 0, Dirty = true };
        init.Appearance = new ViewAppearance
        {
            VisualKey = archetype is null ? 0 : archetype.IdHash,
            VisualSlotIndex = visualSlot,
            PaletteSlot = ObjectVisualSentinel.Unresolved,
            Scale = 1f, // arch-ok: "原始尺寸"的中性填充值（真实缩放来自外观包）
        };
    }

    /// <summary>由前向方向构造四元数（右手系 Y-up；弹体对称所以不管滚转）。</summary>
    private static NQuaternion LookRotation(in NVector3 forward)
    {
        float lengthSquared = forward.LengthSquared();
        if (lengthSquared <= Epsilon)
        {
            return NQuaternion.Identity;
        }
        NVector3 f = forward / System.MathF.Sqrt(lengthSquared);
        NVector3 up = System.MathF.Abs(f.Y) < FallbackAxisThreshold ? NVector3.UnitY : NVector3.UnitX;
        NVector3 right = NVector3.Normalize(NVector3.Cross(up, f));
        NVector3 correctedUp = NVector3.Cross(f, right);
        return NQuaternion.CreateFromRotationMatrix(new System.Numerics.Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            correctedUp.X, correctedUp.Y, correctedUp.Z, 0f,
            f.X, f.Y, f.Z, 0f,
            0f, 0f, 0f, 1f));
    }

    /// <summary>长度判定下限（浮点安全阈值，不是玩法数值）。</summary>
    private const float Epsilon = 1e-6f;  // arch-ok: 浮点归一化的安全阈值，不是玩法数值

    /// <summary>方向与某根轴"几乎平行"的判定阈值（叉乘退化用的数学常量，不是玩法数值）。</summary>
    private const float FallbackAxisThreshold = 0.5f;  // arch-ok: 叉乘退化判定的数学阈值
}

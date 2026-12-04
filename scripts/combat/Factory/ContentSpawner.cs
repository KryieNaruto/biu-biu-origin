using Game.Actor;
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
	private readonly CapabilityAssembler _assembler;
	private readonly IActorStatReader? _stats;
	private readonly IRandomProvider? _random;

	/// <summary>构造。</summary>
	/// <param name="world">目标世界。</param>
	/// <param name="index">内容表（契约与物件原型）。</param>
	/// <param name="stats">数值读取接缝（角色 DamageMul / 暴击率从这里读；<c>null</c> = 不读）。</param>
	/// <param name="random">随机源（暴击掷骰用；<c>null</c> = 不掷、恒不暴击）。</param>
	public ContentSpawner(World world, ContentIndex index, IActorStatReader? stats = null, IRandomProvider? random = null)
	{
		_world = world ?? throw new System.ArgumentNullException(nameof(world));
		_index = index ?? throw new System.ArgumentNullException(nameof(index));
		_stats = stats;
		_random = random;
		_assembler = new CapabilityAssembler(world);
	}

	/// <summary>内容表。</summary>
	public ContentIndex Index => _index;

	/// <summary>目标世界（词条执行器/触发系统从这里取）。</summary>
	public World World => _world;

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

		// 战斗数值来自**源武器**：派生子弹（拆分 / 到期再射 / 链式）没有自己的武器契约，
		// 唯一的数值来源是链上那把武器的 WeaponState.ContractSlot。接不上就明确失败，
		// 宁可不出弹，也不要生成一颗 0 伤害 / 不动的子弹。
		WeaponContract? weapon = ResolveSourceWeapon(sourceWeapon);
		if (weapon is null)
		{
			return false;
		}

		float speed = weapon.ProjectileSpeed;
		if (speed <= 0f)
		{
			return false;
		}
		// 子弹寿命的唯一来源是「射程 / 弹速」：Projectiles 表已不再有 Lifetime 列（T211）。
		// 射程或弹速没配 = 算不出寿命，明确失败，不生成一颗永远飞行的子弹。
		float lifetime = weapon.Range > 0f ? weapon.Range / speed : 0f;
		if (lifetime <= 0f)
		{
			return false;
		}
		// 判定半径来自子弹自身契约（T211：Projectiles.Radius 是唯一来源），不再读武器的 HitRadius。
		float radius = contract.Radius;

		// 派生子弹与首发共用同一套数值入口：武器基础值 × 链上衰减 × 角色伤害倍率 × 暴击。
		// StatScale 是装配期烘进实体的倍率，IActorStatReader 是数值包接缝（两者都为 null 时退化为原行为）。
		float statDamageMul = 1f;
		if (_world.TryGet<Game.Actor.StatScale>(source, out Game.Actor.StatScale scale))
		{
			statDamageMul *= scale.DamageMul;
		}
		if (_stats is not null)
		{
			statDamageMul *= _stats.Read(source, Game.Core.StatId.DamageMul, 1f);
		}
		float critChance = _stats is not null ? _stats.Read(source, Game.Core.StatId.CritChance, 0f) : 0f;
		float critMultiplier = _stats is not null ? _stats.Read(source, Game.Core.StatId.CritMultiplier, 1f) : 1f;
		bool critical = _random is not null && critChance > 0f && _random.NextFloat() < critChance;
		float statDamage = _stats is not null ? _stats.Read(source, Game.Core.StatId.Damage, 0f) : 0f;
		float damage = (weapon.BaseDamage + statDamage) * damageScale * statDamageMul;

		// 幸运一击：与暴击独立，开火瞬间掷一次骰；倍率直接乘进伤害快照。
		float luck = _stats is not null ? _stats.Read(source, Game.Core.StatId.Luck, 0f) : 0f;
		float luckMul = _stats is not null ? _stats.Read(source, Game.Core.StatId.LuckMul, 1f) : 1f;
		bool lucky = LuckyStrikeRules.TryRoll(luck, luckMul, _random, out float luckyMulApplied);
		if (lucky)
		{
			damage *= luckyMulApplied;
		}

		// 击退力度来自来源角色的数值包（T212：Weapons.Knockback 列已不存在）。
		// 派生子弹不再是「0 击退」——它继承开火者当前的 KnockbackPower。
		float knockback = _stats is not null
			? _stats.Read(source, Game.Core.StatId.KnockbackPower, 0f)
			: 0f;

		SpawnInit init = SpawnInit.At(position, team);
		init.Transform.Rotation = LookRotation(in direction);
		// 是谁打的（SpawnTrace.Source）；sourceWeapon 是"子弹继承武器属性"要用的武器实体，两者不同。
		init.Source = source;

		// 运动学：发射瞬间定一次（若每步重算，弹道会逐帧漂移）。
		init.Motion = new ProjectileMotion
		{
			Mode = contract.Motion,
			BaseSpeed = speed,
			RangeMeters = weapon.Range,
			Traveled = 0f,
			LaunchDirection = direction,
			Age = 0f,
			// 出生点即上一帧位置，避免首帧从世界原点拉出一条幽灵扫掠线段。
			PreviousPosition = position,
			ChainDepth = chainDepth,
			// T244：穿透 / 弹跳配额在出生瞬间从武器契约快照；命中逻辑（下一任务）负责递减。
			PierceLeft = weapon.ProjectileParams.PierceCount,
			BounceLeft = weapon.ProjectileParams.BounceCount,
			// ★ 必须显式写：组件的隐式默认值是 default(Entity)（Index==0），
			//   与"真实实体 0 号槽"撞值，会把"从没打过"误判成"打过 0 号目标"。
			LastHitTarget = Entity.None,
		};

		// 命中特效（特效槽位）随伤害一起快照：先取子弹自身外观包的 HitVisual，
		// 没配再回落武器契约的 ArtPack；都查不到时取 NoneSlot。
		ResolveImpact(contract.ArtPack, sourceWeapon, out int effectSlot);

		// 伤害快照：开火那一刻定死，之后随产物飞（命中结算只读它）。
		init.Damage = new DamageProfile
		{
			Amount = damage,
			Critical = critical,
			CriticalMultiplier = critMultiplier,
			Lucky = lucky,
			// 来自武器契约或链上一段子弹的快照，不在工厂里硬编码。
			Type = damageType,
			SourceWeaponSlot = DamageProfile.NoSourceWeapon,
			SourceWeapon = sourceWeapon,
			// T212：击退继承来源角色的 KnockbackPower（不再是固定 0）。
			Knockback = knockback,
			EffectSlot = effectSlot,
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

		FillAppearance(ref init, contract.ArtPack, VisualSlotIds.ProjectileBase + projectileSlot);

		if (!_assembler.TrySpawn(Capability.Bullet, in init, SpawnReason.Fired, out produced))
		{
			produced = Entity.None;
			return false;
		}

		// 内容槽位（取代散落在 ProjectileState 里的两个 int）。
		_world.Commands.Set(produced, new ContentSlot
		{
			ObjectSlot = ContentSlot.NoSlot,
			ContractSlot = projectileSlot,
			ContractKind = Capability.ProjectileMotion,
		});
		return true;
	}

	/// <summary>
	/// 从链上武器实体解析命中特效槽位。
	/// <para>
	/// <b>命中特效的唯一来源是外观包</b>（T198）：先看子弹自身物件的 <c>VisualPack</c>，
	/// 没有配再回落到武器契约的 <see cref="WeaponContract.ArtPack"/>。不再读武器上的旧命中特效列。
	/// </para>
	/// <para>
	/// <b>为什么还要 <paramref name="sourceWeapon"/></b>：拆分 / 到期派生的子弹脱离「技能开火」路径，
	/// 手上没有 <c>WeaponContract</c> 引用；链上武器实体身上的 <see cref="WeaponState.ContractSlot"/>
	/// 是唯一还能找到那份契约的地方（仅作外观包回退用）。
	/// </para>
	/// <para>
	/// 无外观包 / 特效行查不到 —— 一律取中性值（<see cref="ContentIndex.NoneSlot"/>），
	/// 表示「不播命中表现」，不是错误。
	/// </para>
	/// </summary>
	private void ResolveImpact(string bulletPack, Entity sourceWeapon, out int effectSlot)
	{
		if (ArtPackContract.TryResolveHitVisual(_index, bulletPack, out effectSlot))
		{
			return;
		}

		if (sourceWeapon.IsNone || !_world.TryGet(sourceWeapon, out WeaponState weaponState))
		{
			return;
		}

		WeaponContract? weapon = _index.GetWeapon(weaponState.ContractSlot);
		if (weapon is null)
		{
			return;
		}

		ArtPackContract.TryResolveHitVisual(_index, weapon.ArtPack, out effectSlot);
	}

	/// <summary>
	/// 解析派生子弹的数值来源武器：链上武器实体的 <see cref="WeaponState.ContractSlot"/> → 武器契约。
	/// <para>没有源武器（<see cref="Entity.None"/>）/ 组件读不到 / 槽位查不到行 —— 一律返回 null。</para>
	/// </summary>
	private WeaponContract? ResolveSourceWeapon(Entity sourceWeapon)
	{
		if (sourceWeapon.IsNone)
		{
			return null;
		}

		if (!_world.TryGet<WeaponState>(sourceWeapon, out WeaponState state))
		{
			return null;
		}

		return _index.GetWeapon(state.ContractSlot);
	}

	/// <summary>
	/// 造一个特效实体（纯计时存在，无判定）。
	/// </summary>
	public bool TrySpawnEffect(int effectSlot, in NVector3 position, float lifetime, out Entity produced)
	{
		produced = Entity.None;
		EffectContract? effect = _index.GetEffect(effectSlot);
		if (effect is null)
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
		FillAppearance(ref init, effect.ArtPack, VisualSlotIds.EffectBase + effectSlot);

		if (!_assembler.TrySpawn(Capability.EffectBurst, in init, SpawnReason.Placed, out produced))
		{
			produced = Entity.None;
			return false;
		}
		return true;
	}

	/// <summary>
	/// <b>视觉的唯一写入口</b>：按外观包把「长什么样」填进初值（<see cref="View"/> + <see cref="ViewAppearance"/>）。
	/// <para>
	/// 组件必须 unmanaged（J2），模型路径是字符串；外观包在装配期被编址成 <c>ArtPackSlot</c>，
	/// 槽位号是内容层与表现层之间的接缝。解析不到写 -1 = 未解析，表现层回退白模。
	/// </para>
	/// </summary>
	private void FillAppearance(ref SpawnInit init, string artPack, int visualSlot)
	{
		init.View = new View { Slot = 0, Kind = 0, Dirty = true };
		init.Appearance = new ViewAppearance
		{
			VisualKey = 0,
			VisualSlotIndex = visualSlot,
			PaletteSlot = ObjectVisualSentinel.Unresolved,
			ArtPackSlot = _index.ArtPackSlotOf(artPack),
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

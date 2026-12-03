using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Skills;

namespace Game.Skill;

/// <summary>
/// 左键射击（<see cref="ISkill"/> 实现，装在 <see cref="SkillSlot.PrimaryAttack"/> 槽）：把「瞄准方向」变成一颗子弹。
/// <para>
/// <b>为什么是一个技能，而不是"输入里直接 Spawn 子弹"</b>
/// </para>
/// <list type="bullet">
/// <item>冷却、法力、失败原因由 <c>SkillCastSystem</c> 统一门控 —— 射击与冲刺、换武器走完全相同的管线，
///       于是"新角色换一把武器"只是技能包里换一个技能实例（规则7）；</item>
/// <item>技能是<u>数据 + 策略</u>：本类只管"怎么开火"，伤害/弹速/射程/散布/暴击全部来自施放者身上的
///       <see cref="WeaponStats"/> 组件（由数据行解析而来）。所以同一个技能实例可以被 4 个变体共享，
///       差异全在数据（规则4/规则6）；</item>
/// <item>结构变更走 <c>ctx.World.Commands</c>（J5）：本类<u>不</u>创建实体、不碰 <c>World.Create</c>。</item>
/// </list>
/// <para>
/// <b>为什么"消耗当前帧的意图速度"而不是读按键</b>：本类拿不到输入（那是宿主的活）。
/// "按住左键持续射击"由技能系统每帧重复调用 <see cref="Cast"/> 表达：射速 = 冷却时长（来自武器数据）。
/// 这样"点射/连发"不是技能里的状态机，而是数据上的冷却长短 —— 少一个状态就少一类 bug。
/// </para>
/// <para>
/// <b>为什么子弹的朝向写进 <see cref="Transform3"/>.Rotation 而不是组件里再存一份方向</b>：
/// 子弹的方向一旦发射就不再变，而旋转本来就要给表现层（曳光、尾焰朝向）；同一件事只存一个地方。
/// 约定：模型/弹道前方 = +Z（与 <see cref="Game.Actor.MoveAimSystem.LookTowards"/> 一致）。
/// </para>
/// </summary>
public sealed class FireProjectileSkill : ISkill
{
	/// <summary>技能 id（Excel <c>Skills</c> 主键；由数据侧给，不在代码里发明）。</summary>
	private readonly int _id;

	/// <summary>抛射物定义 id（数据侧用来选外观/行为；空 = 用默认子弹）。</summary>
	private readonly string _projectileId;

	/// <summary>冷却时长（秒）= 两发之间的最小间隔。0 = 每帧都能打（调试用）。</summary>
	private readonly float _cooldownSeconds;

	/// <summary>法力消耗。</summary>
	private readonly float _manaCost;

	/// <summary>武器契约来源（必需依赖；见构造函数与 <see cref="IWeaponContractSource"/>）。</summary>
	private readonly IWeaponContractSource? _content;

	/// <summary>本技能的武器定义 id（表主键；实体上还没有编址槽位时按它查契约）。</summary>
	private readonly string _weaponDefId;

	/// <summary>
	/// 构造。
	/// </summary>
	/// <param name="id">技能 id（&gt; 0）。</param>
	/// <param name="projectileId">抛射物定义 id（数据侧 id；命令门面据此选外观）。</param>
	/// <param name="cooldownSeconds">两发之间的最小间隔（来自武器数据的 <see cref="WeaponStats.ShotIntervalSeconds"/>）。</param>
	/// <param name="manaCost">每次开火消耗的法力（0 = 免费，绝大多数枪械）。</param>
	/// <param name="slot">装在哪个槽（默认 <see cref="SkillSlot.PrimaryAttack"/>）。</param>
	public FireProjectileSkill(
		int id,
		string projectileId,
		float cooldownSeconds,
		float manaCost = 0f,
		SkillSlot slot = SkillSlot.PrimaryAttack,
		IWeaponContractSource? content = null,
		string weaponDefId = "")
	{
		if (id <= 0)
		{
			// 0 在 ISkill 契约里表示"空技能"：如果允许 id=0，那么技能包里"装了"和"没装"就无法区分。
			throw new ArgumentOutOfRangeException(nameof(id), id, "射击技能的 id 必须 > 0（0 表示空技能）。");
		}
		// ★ 2026-11-11（captain 裁定 b）：内容源是**必需依赖**，不是可选兜底。
		//   缺了它，本技能就拿不到武器契约，只能打出 0 伤害的子弹 —— 那比"当场炸"难查一百倍。
		//   测试里若需要"没有契约"的场景，注入一个**显式**返回 null 的假实现，而不是靠"忘了注入"。
		_content = content
			?? throw new ArgumentException(
				"FireProjectileSkill 必须注入 IWeaponContractSource：武器数值的唯一真源是 combat 内容契约，"
				+ "不允许退回读实体上的快照组件（那会造成两套真源并存）。"
				+ "若这是测试场景，请注入一个显式返回 null 的假实现。",
				nameof(content));
		_weaponDefId = weaponDefId ?? string.Empty;
		_id = id;
		_projectileId = projectileId ?? string.Empty;
		_cooldownSeconds = cooldownSeconds > 0f ? cooldownSeconds : 0f;
		_manaCost = manaCost > 0f ? manaCost : 0f;
		DefaultSlot = slot;
	}

	/// <inheritdoc />
	public int Id => _id;

	/// <inheritdoc />
	public string DefId => _projectileId;

	/// <inheritdoc />
	public SkillSlot DefaultSlot { get; }

	/// <inheritdoc />
	public float CooldownSeconds => _cooldownSeconds;

	/// <inheritdoc />
	public float ManaCost => _manaCost;

	/// <summary>最近一次 <see cref="Cast"/> 是否成功地排出了一颗子弹（调试/HUD 用）。</summary>
	public bool LastCastSpawned { get; private set; }

	/// <summary>
	/// 预检：冷却就绪 + 法力足够 + <u>施放者身上有武器</u>。
	/// <para>
	/// 为什么"没有武器"要在预检里拦：没有武器数据时开火只能打出 0 伤害的子弹，
	/// 那在玩家看来就是"打了没反应"；把它变成一次明确的 <see cref="SkillCastFailure.TargetInvalid"/>，
	/// HUD 能提示、日志能定位（数据没装配好，而不是手感问题）。
	/// </para>
	/// <para>本方法<b>无副作用</b>：不掷骰、不写组件、不排命令。</para>
	/// </summary>
	public bool CanCast(in SkillContext ctx) =>
		ctx.IsOffCooldown
		&& ctx.HasMana(_manaCost)
		&& ctx.World.Ecs is not null
		// ★ 2026-11-11（captain 裁定 b）：判据从"实体身上有没有 WeaponStats 快照"改为
		//   "能不能查到武器契约" —— 契约是唯一真源；快照组件已不再是运行期读取点。
		&& TryReadContract(ctx.World.Ecs, in ctx, out _);

	/// <summary>
	/// 开火：读武器数据 → 掷暴击 → 加散布 → 通过命令门面排出一颗子弹。
	/// <para>
	/// <b>冷却/法力不在这里扣</b>：由 <c>SkillCastSystem</c> 在成功后统一扣（"先问后放"的原子性，
	/// 见该系统的类注释）；技能只是策略。
	/// </para>
	/// </summary>
	public SkillCastResult Cast(in SkillContext ctx)
	{
		LastCastSpawned = false;
		World? world = ctx.World.Ecs;
		if (world is null)
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		// ★ 2026-11-11（captain 裁定 b）：武器数值的唯一真源是**契约**，不是实体上的快照组件。
		//   优先级：① WeaponState.ContractSlot（装配期编址好的权威槽位）
		//           ② 技能包里的武器定义 id（旧角色行还没编址时）
		//   两处都问不到 ⇒ 这枪的数据没接上，明确失败（不静默打 0 伤害子弹）。
		if (!TryReadContract(world, ctx, out WeaponContract contract))
		{
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}

		// 这颗子弹在内容表里的真实契约：写在 ContentSlot 上，词条/到期派生才能找到它。
		// 注意不能用技能行的 ProjectileId 字符串（那是表现层旧 id），契约的唯一真源是 WeaponContract.Projectile。
		int projectileContractSlot = _content!.Index.ProjectileSlotOf(contract.Projectile);
		int projectileObjectSlot = projectileContractSlot >= 0
			? _content.Index.ObjectSlotOf(contract.Projectile)
			: Game.Combat.ContentSlot.NoSlot;

		// 子弹自己的契约（命中策略 / 弹跳 / 范围 / 链深都从这里快照进 ProjectileMotion）。
		// 槽位无效时保持 null：下面按「无契约」取中性值，无契约默认仍走穿透（与旧行为一致）。
		ProjectileContract? projectileContract = projectileContractSlot >= 0
			? _content!.Index.GetProjectile(projectileContractSlot)
			: null;

		// ★ T64（Q 切武器）：近战判定改看**契约的 Delivery**，不再看技能行的 ProjectileId 是否为空。
		//   切到大锤这类近战武器时，技能行仍是同一份数据，靠字符串猜"是不是近战"会猜错。
		if (contract.Delivery == WeaponDelivery.Melee)
		{
			// 近战**不是失败**，是"挥出去了，只是没有弹道"：返回 Melee() 让 SkillCastSystem 照常扣冷却，
			// 否则近战每帧重试、攻击节奏由帧率决定（t4）。
			return SkillCastResult.Melee();
		}

		// 技能行的 ProjectileId 为空时退回契约自己指向的抛射物行，而不是判失败。
		string projectileId = !string.IsNullOrEmpty(_projectileId) ? _projectileId : contract.Projectile.Id;

		// 外观槽位：按武器契约的 ProjectileRef → Objects 槽位选真实外观包，
		// 解析不到才回退占位箭头（与宿主 RegisterProjectileStyles 的算法同源）。
		int bulletVisualSlot = ResolveProjectileVisualSlot(contract);

		float speed = contract.Speed;
		if (speed <= 0f)
		{
			// 有抛射物却没有弹速 = 数据错误（子弹不会动）。宁可失败也不要静默生成一颗不动的子弹。
			return SkillCastResult.Fail(SkillCastFailure.TargetInvalid);
		}
		float range = contract.Range;
		float damage = contract.Damage;
		// 角色数值包（词条折叠后的最终值）：本技能内只取一次，伤害/暴击共用。
		var casterStats = ctx.World.StatsOf(ctx.CasterActorId);
		// 生成期伤害倍率（群潮强度）：缺组件视为 1，不改变现有实体。
		if (world.TryGet<StatScale>(ctx.CasterEntity, out StatScale casterScale))
		{
			damage *= casterScale.DamageMul;
		}
		// 词条伤害倍率（CONTENT_LAYERS §4）：DamageMul 基底 1.0，无词条时乘 1 不改变现有行为。
		damage *= casterStats?.Get(StatId.DamageMul) ?? 1f;
		float knockback = contract.Knockback;

		// 穿透次数来自**武器契约那一行**（combat.xlsx/Weapons.Pierce）。
		//
		// ★ 2026-11-11（t6 修复）：这两处原先写死 `PierceLeft = 0`，等于**这条路径根本没接数据**。
		//   症状不是报错而是静默：`0` 在命中检测里是"命中即消耗"，于是 `smg_102`（Pierce=2）、
		//   `sniper_203`（Pierce=3）、`proj_arrow_202`（Pierce=3）全部退化成单发命中 ——
		//   表里配了穿透，运行期没有一条路径读它。
		//
		//   哨兵口径：契约的 `Pierce` 列未配置时为 0，而 0 就是合法值（命中即消耗），
		//   "没配"与"配成 0"在本语义下同义，不需要额外哨兵（红线 15 禁止的是
		//   "0 同时兼做未配置与另一种合法含义"，这里不存在第二种含义）。
		int pierceLeft = (int)contract.Pierce;
		pierceLeft = Math.Max(pierceLeft, 0);

		// 子弹判定半径来自**子弹自己的**数据（Weapons.HitRadius），不是射手身体的半径。
		float bulletRadius = contract.HitRadius;

		// 枪口参数（偏移 / 散布 / 弹数）来自**实体上的 MuzzleLaunch**（装配期从同一行数据写进来的），
		// 而不是再查一次契约 —— 这样"这把枪现在装的是什么"只需读组件，且热路径不碰内容表。
		MuzzleLaunch muzzle = world.TryGet<MuzzleLaunch>(ctx.CasterEntity, out MuzzleLaunch muzzleState)
			? muzzleState
			: default;

		Vector3 origin = MuzzleOrigin(ctx, in muzzle);
		Vector3 direction = AimDirectionOf(ctx, origin);

		IRandomProvider random = ctx.World.Random;
		// 暴击率/倍率来自**角色数值包**（幸运/敏捷影响暴击是角色属性），契约只管武器本身的伤害。
		float critChance = casterStats?.Get(StatId.CritChance) ?? 0f;
		float critMultiplier = casterStats?.Get(StatId.CritMultiplier) ?? 1f;
		bool critical = random is not null && critChance > 0f && random.NextFloat() < critChance;
		// ★ T37：暴击倍率不在这里乘。骰子在这里掷一次并快照进 DamageProfile，
		//   真正的相乘由命中结算的 CritSnapshotModifier 完成（§6.9）——
		//   否则「开火时算一次 + 结算时再算一次」就是双重结算。
		float baseDamage = damage;
		float spread = muzzle.SpreadDegrees;

		// 生命周期 = 射程 / 弹速（由数据算出来，不在代码里写秒数）。
		// 射程未配置时用"存活到本帧结束"的极小值兜底，由寿命系统立即回收 ——
		// 这样"数据漏配射程"不会留下永远飞行的实体。
		float lifetime = range > 0f ? range / speed : 0f;

		int pellets = muzzle.ProjectileCount > 0 ? muzzle.ProjectileCount : 1;

		// 命中表现（特效槽位 / 顿帧 / 震屏）从武器契约的 ImpactEffect 指向的 Effects 行解析，
		// 开火时快照进 DamageProfile —— 命中阶段不再查表（见 DamageProfile 的说明）。
		ResolveImpact(in contract, out int effectSlot, out float hitStopMs, out float shakeIntensity);

		for (int shot = 0; shot < pellets; shot++)
		{
			Vector3 shotDirection = ApplySpread(direction, spread, random);
			SpawnProjectile(world, ctx, projectileId, bulletVisualSlot, shotDirection, origin, baseDamage, critical, lifetime, speed, range, knockback, critMultiplier, pierceLeft, bulletRadius, contract.DamageType,
				effectSlot, hitStopMs, shakeIntensity, projectileContractSlot, projectileObjectSlot, projectileContract);
		}

		LastCastSpawned = true;
		return SkillCastResult.Ok();
	}

	/// <summary>
	/// 取本次开火的武器契约：先按实体上的编址槽位，再按技能包里的武器定义 id。
	/// <para>两条都问不到就是"数据没接上"，返回 <c>false</c> 让上层明确失败。</para>
	/// </summary>
	private bool TryReadContract(World world, in SkillContext ctx, out WeaponContract contract)
	{
		contract = null!;
		if (_content is null)
		{
			return false;
		}

		if (world.TryGet<WeaponState>(ctx.CasterEntity, out WeaponState weaponState)
			&& weaponState.ContractSlot >= 0
			&& _content.TryResolve(weaponState.ContractSlot, out WeaponContract? bySlot)
			&& bySlot is not null)
		{
			contract = bySlot;
			return true;
		}

		if (!string.IsNullOrEmpty(_weaponDefId)
			&& _content.TryResolveByDefId(_weaponDefId, out WeaponContract? byId)
			&& byId is not null)
		{
			contract = byId;
			return true;
		}

		return false;
	}

	/// <summary>
	/// 从武器契约的 <see cref="WeaponContract.ImpactEffect"/> 解析命中表现三件套。
	/// <para>
	/// <b>为什么在这里解析、而不是命中时</b>：开火到命中之间有飞行时间，期间换武器/换 Buff 不得
	/// 改变已经飞出去那一发的表现（与 <see cref="DamageProfile"/> 的伤害快照同一理由）。
	/// </para>
	/// <para>
	/// <b>无引用 / 查不到行时全部取中性值</b>：<see cref="ContentIndex.NoneSlot"/> + 0 + 0，
	/// 表示「这发子弹不播命中表现」，而不是数据错误（数据错误由表校验器拦）。
	/// （不能用 0 表示「无特效」：0 是特效表里合法的第一个槽位，红线 15。）
	/// </para>
	/// </summary>
	private void ResolveImpact(in WeaponContract contract, out int effectSlot, out float hitStopMs, out float shakeIntensity)
	{
		effectSlot = ContentIndex.NoneSlot;
		hitStopMs = 0f;
		shakeIntensity = 0f;

		if (contract.ImpactEffect.IsEmpty)
		{
			return;
		}

		ContentIndex index = _content!.Index;
		int slot = index.EffectSlotOf(contract.ImpactEffect);
		EffectContract? effect = index.GetEffect(slot);
		if (effect is null)
		{
			return;
		}

		effectSlot = slot;
		hitStopMs = effect.HitStopMs;
		shakeIntensity = effect.ShakeIntensity;
	}

	/// <summary>
	/// 子弹外观槽位：武器契约的 ProjectileRef → Objects 槽位 → ProjectileBase + 槽位。
	/// 没有 ProjectileRef / 查不到 Objects 行时回退占位箭头（显式回退，不静默画错）。
	/// </summary>
	private int ResolveProjectileVisualSlot(in WeaponContract contract)
	{
		if (!contract.Projectile.IsEmpty)
		{
			int objectSlot = _content!.Index.ObjectSlotOf(contract.Projectile);
			if (objectSlot != ContentIndex.NoneSlot)
			{
				return VisualSlotIds.ProjectileBase + objectSlot;
			}
		}
		return VisualSlotIds.ProjectilePlaceholder;
	}

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
		// 射击没有持续效果：冷却由技能包统一推进（SkillLoadout.TickCooldowns）。
		_ = deltaTime;
		_ = ctx;
	}

	/// <summary>
	/// 排出一颗子弹（命令门面 → 帧末提交）。
	/// <para>
	/// 为什么要在 <see cref="Cast"/> 里立刻把子弹的组件值填好：<c>ICommandSink</c> 只描述"生成一个抛射物"，
	/// 而子弹的伤害/暴击/射手是<u>玩法数据</u>，必须随子弹一起落进 ECS 组件 —— 否则命中检测读不到。
	/// 做法是：先 <c>SpawnProjectile</c>（记录发射参数，给外观/统计用），
	/// 再在同一个命令缓冲里 <c>Set</c> 组件值（命令按写入顺序执行，所以这两条总是成对且有序）。
	/// </para>
	/// </summary>
	private void SpawnProjectile(
		World world,
		in SkillContext ctx,
		string projectileId,
		int visualSlot,
		Vector3 direction,
		Vector3 origin,
		float damage,
		bool critical,
		float lifetime,
		float speed,
		float range,
		float knockback,
		float criticalMultiplier,
		int pierceLeft,
		float bulletRadius,
		DamageType damageType,
		int effectSlot,
		float hitStopMs,
		float shakeIntensity,
		int projectileContractSlot,
		int projectileObjectSlot,
		ProjectileContract? projectileContract)
	{
		Quaternion rotation = MoveAimSystem.LookTowards(direction);
		var at = new SpawnPoint(origin, rotation);
		var launch = new LaunchVector(direction, speed);

		// ① 让宿主/数据侧知道"要生成一颗定义 id 为 X 的子弹"（外观、池化、统计都在那边）。
		ctx.World.Commands.SpawnProjectile(projectileId, in at, in launch, ctx.CasterTeam);

		// ★ 2026-11-11（ARCH §26.5）：子弹的组件集合从「hero-1 的 Projectile + Lifetime」改为
		//   能力组合后统一的那一套 —— DamageProfile（伤害快照）/ ProjectileMotion（运动学）/
		//   Lifespan（寿命）/ Hurtbox（判定半径）/ SpawnTrace（谁打的）。这样它与
		//   **契约路径**（ContentSpawner 造的子弹）挂的是**同一套**组件，命中检测只认一套口径。
		var damageProfile = new DamageProfile
		{
			Amount = damage,
			Critical = critical,
			CriticalMultiplier = criticalMultiplier,
			// 类型来自武器契约（orb 类武器是 Energy），不在技能里硬编码 Kinetic。
			Type = damageType,
			SourceWeaponSlot = DamageProfile.NoSourceWeapon,
			SourceWeapon = ctx.CasterEntity,
			Knockback = knockback,
			EffectSlot = effectSlot,
			HitStopMs = hitStopMs,
			ShakeIntensity = shakeIntensity,
		};

		var motion = new ProjectileMotion
		{
			Mode = Game.Core.Content.ProjectileMotionKind.Straight,
			BaseSpeed = speed,
			RangeMeters = range,
			Traveled = 0f,
			Gravity = 0f,
			HomingTurnDegrees = 0f,
			LaunchDirection = direction,
			Age = 0f,
			// ★ 出生点就是"上一帧位置"：推进系统要到下一步才写它；首帧扫掠必须从枪口出发，
			//   不能用组件默认的 (0,0,0)（那是一条从世界原点射向枪口的幽灵线段）。
			PreviousPosition = origin,
			PierceLeft = pierceLeft,
			// 弹跳次数来自**子弹契约那一行**（combat.xlsx/Projectiles.Bounce）；无契约时为 0。
			BounceLeft = projectileContract is null ? 0 : (int)projectileContract.Bounce,
			ChainDepth = 0,
			// 命中策略与参数：有契约按契约快照；无契约时保持旧的穿透行为（中性值）。
			HitPolicy = projectileContract?.HitPolicy ?? ProjectileHitPolicy.Pierce,
			BounceRadius = projectileContract?.BounceRadius ?? 0f,
			AreaRadius = projectileContract?.AreaRadius ?? 0f,
			AreaDamageScale = projectileContract?.AreaDamageScale ?? 0f,
			ChainLeft = projectileContract?.MaxChainDepth ?? 0,
			Returning = false,
			// 阵营快照：与下面 new Team { Value = ctx.CasterTeam } 同值，避免热路径再查组件。
			Team = ctx.CasterTeam,
			// ★ 必须显式写：组件的隐式默认值是 default(Entity)（Index==0），
			//   与"真实实体 0 号槽"撞值，会把"未锁定"误判成"锁定 0 号目标"。
			LockedTarget = Entity.None,
			// Bounce 出生即提交：首次命中后才允许目标锁跟踪，防止弹射弹出膛就变追踪弹。
			BounceCommitted = false,
			// ★ 必须显式写：组件的隐式默认值是 default(Entity)（Index==0），
			//   与"真实实体 0 号槽"撞值，会把"从没打过"误判成"打过 0 号目标"。
			LastHitTarget = Entity.None,
		};

		var transform = new Transform3
		{
			Position = origin,
			Rotation = rotation,
			Scale = Vector3.One,
		};

		var velocity = new Velocity
		{
			Linear = direction * speed,
			Angular = Vector3.Zero,
		};

		// 寿命：倒计时由 LifespanSystem 唯一递减，到期由它写 DeathState（不再与推进系统抢同一个字段）。
		var life = new Lifespan
		{
			RemainingSeconds = lifetime,
			TotalSeconds = lifetime,
			ExpireCause = DeathCause.Expired,
		};

		// 判定半径：**子弹自己的**数据（Weapons.HitRadius），不是射手身体的半径。
		//
		// ★ 2026-11-11（t6 修复）：这一行原先写的是
		//       world.TryGet<Hurtbox>(ctx.CasterEntity, out Hurtbox casterBox) ? casterBox.Radius : 0f
		//   —— 读的是**射手**的受击盒，即"子弹的判定半径 = 开枪那个人的身体半径"。
		//   射手是角色时它拿到 0.45m（比子弹大一个数量级），子弹带着一个巨大的判定球在场上飞；
		//   射手没有 Hurtbox 时它又静默变成 0（永远打不中）。两种结果都不报错。
		var hurtbox = new Hurtbox { Radius = bulletRadius, Height = 0f };

		var team = new Team { Value = ctx.CasterTeam };

		// 先 CreateDeferred（预留实体号），随后逐条 Set —— 命令按写入顺序执行，"创建 → 填值"先后确定。
		Entity entity = world.Commands.CreateDeferred(CreateTypes(world));
		world.Commands.Set(entity, damageProfile);
		world.Commands.Set(entity, motion);
		world.Commands.Set(entity, transform);
		world.Commands.Set(entity, velocity);
		world.Commands.Set(entity, life);
		world.Commands.Set(entity, hurtbox);
		world.Commands.Set(entity, team);

		// 技能发射的子弹也记录它对应的内容契约：词条（OnHit/OnExpire）与到期派生都靠它查表。
		// 查不到契约时显式写 NoSlot（不能留默认 0：0 是合法槽位，红线 15）。
		world.Commands.Set(entity, new ContentSlot
		{
			ObjectSlot = projectileObjectSlot,
			ContractSlot = projectileContractSlot,
			ContractKind = projectileContractSlot >= 0 ? Capability.ProjectileMotion : Capability.None,
		});

		// 可见性：技能直接造的子弹不经过内容工厂，必须自己带上 View + ViewAppearance。
		// 少了这两样，VisualBridge 按 <View> 租节点时永远轮不到它 —— 子弹在 ECS 里飞、画面上什么都没有，
		// 而且没有任何报错（T33 的根因）。外观槽位由武器契约的投射物解析成真实外观包；
		// 占位箭头只在解析不到真实投射物时作为显式回退（不再所有子弹共用同一支箭头）。
		world.Commands.Set(entity, new View { Slot = 0, Kind = 0, Dirty = true });
		world.Commands.Set(entity, new ViewAppearance
		{
			VisualKey = 0,
			VisualSlotIndex = visualSlot,
			PaletteSlot = -1,
			Scale = 1f, // arch-ok: 原始尺寸的中性填充值（真实尺寸来自外观样式）
		});

		world.Commands.Set(entity, new SpawnTrace
		{
			Capabilities = Capability.Bullet,
			Reason = SpawnReason.Fired,
			SpawnStep = 0,
			Source = ctx.CasterEntity,
		});
	}

	/// <summary>
	/// 子弹的组件清单（一次组装、多次复用：每颗子弹都要用，避免每次 <c>new List</c>）。
	/// <para>为什么用字段缓存而不是每次构造：射击是高频路径，每秒几十次分配会让 GC 在手感敏感的时刻
	/// 触发回收（卡顿）。组件清单在第一次开火后就不再变化。</para>
	/// </summary>
	private System.Collections.Generic.List<ComponentType>? _bulletTypes;
	private ComponentTypeRegistry? _bulletTypesOwner;

	private System.Collections.Generic.IReadOnlyList<ComponentType> CreateTypes(World world)
	{
		ComponentTypeRegistry registry = world.Registry;
		if (_bulletTypes is not null && ReferenceEquals(_bulletTypesOwner, registry))
		{
			return _bulletTypes;
		}

		_bulletTypes = new System.Collections.Generic.List<ComponentType>(11) // arch-ok: 列表初始容量（与游戏数值无关），下面是 11 个组件
		{
			world.Register<Game.Combat.DamageProfile>(),
			world.Register<Game.Combat.ProjectileMotion>(),
			world.Register<Transform3>(),
			world.Register<Velocity>(),
			world.Register<Game.Combat.Lifespan>(),
			world.Register<Hurtbox>(),
			world.Register<Team>(),
			world.Register<SpawnTrace>(),
			world.Register<Game.Combat.ContentSlot>(),
			world.Register<View>(),
			world.Register<ViewAppearance>(),
		};
		_bulletTypesOwner = registry;
		return _bulletTypes;
	}

	/// <summary>
	/// 枪口位置：射手躯干高度 + 沿瞄准方向的枪口偏移。
	/// <para>受击胶囊以脚底为原点，躯干中心 = 脚底 + Height/2。子弹从这里出生，
	/// 命中判定的竖直胶囊（脚底→头顶）才真正参与几何求交；武器数据的 MuzzleOffset 叠加在躯干基点上。</para>
	/// </summary>
	private static Vector3 MuzzleOrigin(in SkillContext ctx, in MuzzleLaunch muzzle)
	{
		// 枪口偏移来自 MuzzleLaunch（装配期由武器行的 MuzzleOffset 列写进来，规则4：数值在表里）。
		// 零向量 = 枪口就在躯干基点（绝大多数枪如此，只有塔防/双管炮需要偏移）。
		// 偏移是在实体**朝向坐标系**里的：这里用施放者的 AimTarget.Direction 做基，没有就退回世界基。
		Vector3 baseOrigin = ctx.Origin;
		World? world = ctx.World.Ecs;
		if (world is not null && world.TryGet<Hurtbox>(ctx.CasterEntity, out Hurtbox body) && body.Height > 0f)
		{
			baseOrigin += Vector3.UnitY * (body.Height * 0.5f); // arch-ok: 躯干中心 = 受击高度的一半（几何推导，不是玩法数值）
		}

		Vector3 offset = muzzle.Offset;
		if (offset.LengthSquared() <= float.Epsilon)
		{
			return baseOrigin;
		}

		Vector3 forward = offset;
		Vector3 forwardAxis = ctx.AimDirection;
		if (world is not null && world.TryGet<AimTarget>(ctx.CasterEntity, out AimTarget aim)
			&& aim.Direction.LengthSquared() > float.Epsilon)
		{
			forwardAxis = aim.Direction;
		}
		float axisLengthSquared = forwardAxis.LengthSquared();
		forwardAxis = axisLengthSquared > float.Epsilon
			? forwardAxis / System.MathF.Sqrt(axisLengthSquared)
			: Vector3.UnitZ;

		Vector3 up = MathF.Abs(forwardAxis.Y) < 0.5f ? Vector3.UnitY : Vector3.UnitX; // arch-ok: 叉乘退化阈值（数学常量）
		Vector3 right = Vector3.Normalize(Vector3.Cross(up, forwardAxis));
		Vector3 correctedUp = Vector3.Cross(forwardAxis, right);

		return baseOrigin
			+ forwardAxis * forward.Z
			+ right * forward.X
			+ correctedUp * forward.Y;
	}

	/// <summary>
	/// 飞行方向：优先用「枪口 → AimTarget.Point」的三维方向（PointIsTarget = true，玩家射线命中点，
	/// 可以向上打空中目标）；否则用 AimTarget.Direction（AI / 旧调用方），再否则用上下文方向。
	/// </summary>
	private static Vector3 AimDirectionOf(in SkillContext ctx, Vector3 muzzleOrigin)
	{
		World? world = ctx.World.Ecs;
		if (world is not null && world.TryGet<AimTarget>(ctx.CasterEntity, out AimTarget aim))
		{
			if (aim.PointIsTarget)
			{
				Vector3 toPoint = aim.Point - muzzleOrigin;
				float toPointLengthSquared = toPoint.LengthSquared();
				if (toPointLengthSquared > float.Epsilon)
				{
					return toPoint / MathF.Sqrt(toPointLengthSquared);
				}
			}

			Vector3 direction = aim.Direction;
			float lengthSquared = direction.LengthSquared();
			if (lengthSquared > float.Epsilon)
			{
				return direction / MathF.Sqrt(lengthSquared);
			}
		}

		Vector3 fallback = ctx.AimDirection;
		float fallbackLengthSquared = fallback.LengthSquared();
		return fallbackLengthSquared > float.Epsilon
			? fallback / MathF.Sqrt(fallbackLengthSquared)
			: Vector3.UnitZ;
	}

	/// <summary>
	/// 在水平面上绕 Y 轴随机偏转 ±(spread/2) 度（散布 = 全角，0 = 完全精准）。
	/// <para>
	/// 为什么绕 Y 轴而不是任意轴：俯视角射击的散布是"左右偏一点"，竖直散布会让子弹飞过头顶，
	/// 手感上更像 bug。需要 3D 散布时再换实现，接口不变。
	/// </para>
	/// </summary>
	private static Vector3 ApplySpread(Vector3 direction, float spreadDegrees, IRandomProvider? random)
	{
		if (spreadDegrees <= 0f || random is null)
		{
			return direction;
		}
		float halfAngleRadians = spreadDegrees * 0.5f * (MathF.PI / 180f); // arch-ok: 角度制→弧度制的单位换算（PI/180），不是玩法数值
		float offset = (random.NextFloat() * 2f - 1f) * halfAngleRadians; // arch-ok: [0,1)→[-1,1] 的区间映射常数，不是玩法数值
		float cos = MathF.Cos(offset);
		float sin = MathF.Sin(offset);
		return new Vector3(
			direction.X * cos + direction.Z * sin,
			direction.Y,
			direction.Z * cos - direction.X * sin);
	}
}

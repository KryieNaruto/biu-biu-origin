using System;
using System.Collections.Generic;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Handles;

namespace Game.Combat;

/// <summary>
/// <b>伤害结算系统</b>：消费 <see cref="HitBuffer"/> 里的命中记录，扣血、置死、发事件。
/// <para>
/// <b>为什么它必须存在（搬迁前这里是个洞）</b>：命中检测只做几何判定并往缓冲里追加记录，
/// 注释里明确写着"伤害不在这里扣，结算系统落地后订阅事件即可"。于是 <see cref="Health"/>
/// 的**唯一写入方是装配系统**——血量在出生那一刻写死，之后子弹打上去一点反应都没有。
/// 这正是 t2 要补的那一环。
/// </para>
/// <para>
/// <b>它在一帧里的位置</b>：<c>FixedUpdate</c>，排在 <see cref="IncomingDamageSystem"/> 与
/// <see cref="HitDetectionSystem"/> 之后。顺序即契约：先推进受击窗口 → 再判几何命中 → 再结算伤害。
/// </para>
/// <para>
/// <b>为什么护甲从注入的委托读、而不是缓存在组件里</b>（§26.12-B1）：数值的权威在
/// <c>StatPackage</c> 层栈（规则6）。把护甲抄一份进组件就等于有了第二个写入方，
/// 一旦 Buff 改护甲，组件里那份就过期了 —— 而且是"扣血按旧护甲算"这种查不出原因的过期。
/// 所以这里只要一个 <see cref="IActorStatReader"/> 接缝：宿主给真实现，测试给桩。
/// </para>
/// <para>
/// <b>致命一击不销毁</b>（§26.12-B2）：只写 <see cref="Health.Current"/> 与 <see cref="DeathState"/>。
/// 死亡之后还有事要发生（死亡动画、掉落、尸体），而且"先扣血再出表现"的顺序必须可推理。
/// </para>
/// <para>
/// <b>修正链</b>：伤害不是一步扣掉，而是依次经过默认两个 <see cref="IDamageModifier"/>
/// （暴击快照 → 护甲，顺序由各自的 <see cref="IDamageModifier.Order"/> 决定）；
/// 构造时可用参数替换整条链（测试/特殊玩法）。致死时按冻结常量 <c>FrozenCorpseDelay</c>
/// 给尸体挂一个回收倒计时（T210：用户裁定清单外直接删功能，值冻结自 first_hero_base）。
/// </para>
/// <para>
/// <b>零分配</b>：<see cref="HitBuffer"/> 是复用数组，遍历走 <c>ReadOnlySpan</c>，不 new 任何东西。
/// </para>
/// <para>
/// <b>掉帧幂等</b>：缓冲只在 Update 组清空，一个渲染帧跑多个固定步时，本系统按步消费游标
/// 前进，同一批命中不会被重复扣血（与 <c>AffixTriggerSystem</c> 共用同一条消费语义）。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(HitDetectionSystem))]
[Module("fire_primary")]
public sealed class DamageResolutionSystem : SystemBase
{
	private readonly HitBuffer _hits;
	private readonly HostEventSink _events;
	private readonly IActorStatReader _stats;
	private readonly IDamageModifier[] _modifiers;

	// T210：用户裁定清单外直接删功能，值冻结自 first_hero_base。
	private const float FrozenCorpseDelay = 1.5f; // arch-ok: T210 冻结自 first_hero_base

	private int _applied;
	private int _killed;
	private int _ignored;

	// 按步消费游标：HitBuffer 由 Update 组的 ImpactEventSystem 清空，一个渲染帧可能跑多个固定步。
	// 记住本步之前已消费的位置，避免同一批命中在掉帧时被重复结算（见 AffixTriggerSystem 的同款写法）。
	private int _hitCursor;

	/// <summary>构造。</summary>
	/// <param name="hits">与 <see cref="HitDetectionSystem"/> 共享的命中缓冲。</param>
	/// <param name="events">业务事件出口（只收不发；派发时机归宿主）。</param>
	/// <param name="stats">数值读取接缝（抗性 / 软化常数从这里读，组件里不许缓存）。</param>
	/// <param name="modifiers">伤害修正链（<c>null</c> = 用 <see cref="DamageModifiers.Default"/>）。</param>
	public DamageResolutionSystem(HitBuffer hits, HostEventSink events, IActorStatReader stats,
		IReadOnlyList<IDamageModifier>? modifiers = null)
	{
		_hits = hits ?? throw new ArgumentNullException(nameof(hits));
		_events = events ?? throw new ArgumentNullException(nameof(events));
		_stats = stats ?? throw new ArgumentNullException(nameof(stats));
		// 排序只在构造期做一次（热路径不排序）；Default 用 LINQ 复制，避免外部改动污染默认链。
		_modifiers = modifiers is null
			? System.Linq.Enumerable.ToArray(DamageModifiers.Default)
			: DamageModifiers.Sorted(modifiers);
	}

	/// <summary>本系统实际使用的修正链（按 <see cref="IDamageModifier.Order"/> 升序；测试断言顺序用）。</summary>
	public IReadOnlyList<IDamageModifier> Modifiers => _modifiers;

	/// <inheritdoc />
	public override string Name => "DamageResolution";

	/// <summary>上一次执行实际结算的命中数（扣过血的）。</summary>
	public int AppliedLastFrame { get; private set; }

	/// <summary>上一次执行判定死亡的数。</summary>
	public int KilledLastFrame { get; private set; }

	/// <summary>上一次执行被忽略的命中数（目标已死 / 无敌帧内 / 没有血量）。</summary>
	public int IgnoredLastFrame { get; private set; }

	/// <summary>累计结算的命中数。</summary>
	public int TotalApplied { get; private set; }

	/// <summary>累计击杀数。</summary>
	public int TotalKilled { get; private set; }

	/// <summary>
	/// 结算一帧的命中。
	/// <para>
	/// <b>按步消费游标，防止同批命重在掉帧时重复结算</b>：<see cref="HitBuffer"/> 只在 Update 组的
	/// <c>ImpactEventSystem</c> 清空，而一个渲染帧可能跑 2~4 个固定步；若每步都从 0 遍历，
	/// 同一批 <see cref="HitRecord"/> 会被扣血多次。游标记住本步之前已消费的位置，只在真正清空
	/// （<see cref="HitBuffer.Count"/> 变小）时归零。
	/// </para>
	/// <para>
	/// <b>为什么不清空 <see cref="HitBuffer"/></b>：清空归 <c>ImpactEventSystem</c>（表现的消费方）。
	/// 两个消费者共享一个缓冲时，"谁清"必须只有一个 —— 否则先跑的那个把记录清掉，后跑的就永远看不到命中，
	/// 而且不报错。
	/// </para>
	/// </summary>
	protected override void OnExecute(float deltaTime)
	{
		_ = deltaTime;
		_applied = 0;
		_killed = 0;
		_ignored = 0;

		int hitCount = _hits.Count;
		if (hitCount < _hitCursor)
		{
			_hitCursor = 0;
		}
		ReadOnlySpan<HitRecord> records = _hits.Records;
		for (int i = _hitCursor; i < records.Length; i++)
		{
			Resolve(in records[i]);
		}
		_hitCursor = hitCount;

		AppliedLastFrame = _applied;
		KilledLastFrame = _killed;
		IgnoredLastFrame = _ignored;
		TotalApplied += _applied;
		TotalKilled += _killed;
	}

	/// <summary>结算一条命中。任何一条"打不动"的路径都必须计数（否则表现层会以为它打中了）。</summary>
	private void Resolve(in HitRecord record)
	{
		Entity target = record.Target;

		// ① 目标死了就别再打：同一帧多颗子弹落到一个目标时，只有第一发能结算死亡。
		if (!World.TryGet(target, out Health health) || !World.TryGet(target, out DeathState death) || death.IsDead)
		{
			_ignored++;
			return;
		}

		// ② 无敌帧：命中检测已经在候选集里排除了无敌目标，这里再判一次 ——
		//    因为命中记录可能来自上一帧（系统顺序变化 / 外部注入），而"能不能被打"是结算侧的最终决定。
		if (World.TryGet(target, out IncomingDamage incoming) && incoming.InvulnerableRemaining > 0f)
		{
			_ignored++;
			return;
		}

		// ③ 修正链：暴击快照 → 护甲（顺序由各 modifier 的 Order 决定，构造期已排序；T210 起抗性不再参与减伤）。
		var context = new DamageContext(target, record.DamageType, record.Critical, record.CriticalMultiplier);
		float final = record.Damage;
		for (int m = 0; m < _modifiers.Length; m++)
		{
			final = _modifiers[m].Apply(in context, final, _stats);
		}

		// ④ 扣血（Health 的唯一写入方就是本系统）。
		health.Current -= final;
		bool lethal = health.Current <= 0f;
		if (lethal)
		{
			health.Current = 0f;
		}
		World.Set(target, health);
		_applied++;

		// ⑤ 受击状态：最近来源 / 伤害快照 / 步数 / 无敌帧 / 闪白（写入方是 IncomingDamageSystem，这里只在本帧写一次、
		//    下一帧起由它递减 —— 共用同一个组件但**字段不同**，见 §26.6 的写入方表）。
		WriteIncoming(target, in record, final);

		// ⑥ 事件：先发伤害，再发击杀（订阅方看到的顺序 = 因果顺序）。
		ActorHandle source = new ActorHandle(new Entity(record.ShooterIndex, record.ShooterGeneration));
		ActorHandle victim = Actors.FromEntity(target);
		_events.RaiseDamageApplied(source, victim, final, record.Critical, record.DamageType,
			record.EffectSlot);

		// ⑦ 致死：走唯一置死入口（不销毁实体）。
		if (lethal && DeathResolution.Kill(World, target, DeathCause.Damaged, KillEntityOf(in record), World.Version))
		{
			_killed++;
			// ★ T37：给尸体挂回收倒计时（复用 T35 唯一回收链，不另开生命周期）。
			WriteCorpseLifespan(target);
			_events.RaiseActorKilled(victim, source, record.DamageType);
		}
	}

	/// <summary>
	/// 给尸体挂上回收倒计时。
	/// <para>
	/// <b>为什么是「写 Lifespan」而不是新开一个尸体组件</b>：T35 已经确立了唯一回收链
	/// （Lifespan → DeathState → TransientReclaimSystem），尸体必须复用同一条链，
	/// 否则就是第二条生命周期（红线 11 的同类产物两种生命周期）。
	/// </para>
	/// <para>
	/// <b>为什么是命令而不是 World.Set</b>：这是在结算循环里给实体新增组件（结构变更），
	/// 必须走帧末命令提交（J5）。
	/// </para>
	/// <para>
	/// <b>0 / 未配置 = 不自动回收</b>：T210 起延迟冻结为常量 <c>FrozenCorpseDelay</c>（1.5 秒），
	/// 数值包里已无此项；保留 <c>delay &lt;= 0</c> 的守卫只作为常量被改成 0 时的安全回退。
	/// </para>
	/// </summary>
	private void WriteCorpseLifespan(Entity target)
	{
		float delay = FrozenCorpseDelay;
		if (delay <= 0f)
		{
			return;
		}
		World.Commands.Set(target, new Lifespan
		{
			RemainingSeconds = delay,
			TotalSeconds = delay,
			ExpireCause = DeathCause.Expired,
		});
	}

	private void WriteIncoming(Entity target, in HitRecord record, float final)
	{
		if (!World.TryGet(target, out IncomingDamage incoming))
		{
			// 没有受击状态 = 这本数据没配无敌帧/闪白/击退。不报错，只是没这些表现（§3.4.2：
			// "有没有"由组件存在性表达，而不是用 0 兼做两种含义）。
			return;
		}

		incoming.LastAttacker = record.Projectile;
		incoming.LastDamageAmount = final;
		incoming.LastHitStep = record.Step > 0 ? record.Step : 1;

		// 无敌帧与闪白：本系统的"受击"事件把它们重新拉满。
		incoming.InvulnerableRemaining = incoming.InvulnerableDuration;
		incoming.FlashRemaining = incoming.FlashDuration;

		// 击退快照：用命中记录里随弹飞来的 Knockback（开火时定死），
		// 不在受击系统里回查攻击者的 DamageProfile —— 命中后子弹可能当帧就被回收。
		WritePendingKnockback(target, in record, final, ref incoming);

		World.Set(target, incoming);
	}

	/// <summary>
	/// 把「这一发的击退参数」换算成待施加的冲量与方向，写进 <see cref="IncomingDamage"/>。
	/// <para>
	/// <b>冲量公式的唯一真源仍是 <see cref="KnockbackFormula.Impulse"/></b>：武器击退 × 抵抗系数
	/// ×（实际伤害 / 基伤）× 暴击。这里只负责把 5 个输入凑齐。
	/// </para>
	/// <para>
	/// <b>方向</b>：优先用子弹的发射方向（<see cref="ProjectileMotion.LaunchDirection"/>，枪口 → 目标），
	/// 只有非弹道来源（近战/脚本，没有 <c>ProjectileMotion</c>）才退回「目标 − 接触点」。
	/// 俯视角下压平 Y，击退只走水平面。
	/// </para>
	/// </summary>
	private void WritePendingKnockback(Entity target, in HitRecord record, float final, ref IncomingDamage incoming)
	{
		if (record.Knockback <= 0f)
		{
			return;
		}

		System.Numerics.Vector3 push = default;
		bool resolved = false;
		if (World.TryGet(record.Projectile, out ProjectileMotion motion))
		{
			push = motion.LaunchDirection;
			push.Y = 0f; // 俯视角：击退只走水平面，不把人往天上/地里推。
			resolved = push.LengthSquared() > 0f;
		}

		if (!resolved)
		{
			if (!World.TryGet(target, out Transform3 transform))
			{
				return;
			}
			push = transform.Position - record.Position;
			push.Y = 0f;
		}

		float lengthSquared = push.LengthSquared();
		if (lengthSquared <= 0f)
		{
			return;
		}
		push /= System.MathF.Sqrt(lengthSquared);

		float strength = KnockbackFormula.Impulse(
			record.Knockback,
			incoming.KnockbackResistance,
			final,
			record.Damage,
			record.Critical,
			record.CriticalMultiplier);
		if (strength <= 0f)
		{
			return;
		}

		incoming.PendingKnockback = strength;
		incoming.PendingKnockbackDirection = push;
	}

	/// <summary>击杀者实体（由命中记录的 (index, generation) 还原；已销毁则视为无击杀者）。</summary>
	private static Entity KillEntityOf(in HitRecord record)
	{
		Entity shooter = new Entity(record.ShooterIndex, record.ShooterGeneration);
		return record.ShooterIndex < 0 ? Entity.None : shooter;
	}
}

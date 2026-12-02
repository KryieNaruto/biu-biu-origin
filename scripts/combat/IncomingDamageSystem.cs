using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>受击状态系统</b>：<see cref="IncomingDamage"/> 的**唯一运行期写入方**（§26.12-C）。
/// <para>
/// <b>它做三件事</b>（顺序即语义）：
/// </para>
/// <list type="number">
/// <item>递减无敌帧与闪白计时 —— 这两个字段此前是**死字段**（装配时置 0，之后永不变），
/// 于是"受击无敌"与"闪白"在数据里存在、在游戏里不存在；</item>
/// <item>把击退速度写进 <see cref="Velocity"/>（由 <c>MovementSystem</c> 积分），**不直接改位置**——
/// 直接改位置会穿过墙、也会与移动系统的积分打架（ARCH §6.4：击退是移动驱动的一层叠加）；</item>
/// <item>记录"最近被谁打过 / 打了多少 / 第几步"，供表现、统计与复活使用。</item>
/// </list>
/// <para>
/// <b>为什么排在 <c>HitDetectionSystem</c> 之前</b>：无敌帧是"这一帧算不算"的门槛。若排在命中检测之后，
/// 同一帧里"这道门槛"到底生效于命中前还是命中后会随系统顺序漂移 —— 顺序必须是契约的一部分。
/// </para>
/// <para>
/// <b>为什么它不扣血</b>：扣血是 <c>DamageResolutionSystem</c> 的事（读 <c>HitBuffer</c>）。
/// 本系统只维护"受击窗口"与"击退"这两个**状态量**，不参与伤害公式（单一职责 = 单一写入方差）。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(HitDetectionSystem))]
[Module("fire_primary")]
public sealed class IncomingDamageSystem : SystemBase
{
	private Query _query = null!;
	private float _deltaTime;

	/// <summary>遍历执行器（构造期装箱一次；每帧 new struct 传参会被装箱）。</summary>
	private readonly IncomingTick _tick;

	/// <summary>上一次执行推进过的受击体数。</summary>
	public int AdvancedLastFrame { get; private set; }

	/// <summary>上一次执行结束时仍处于无敌帧的实体数（诊断：这个数长期等于总数 = 无敌帧永不结束）。</summary>
	public int InvulnerableLastFrame { get; private set; }

	/// <summary>上一次执行施加的击退次数。</summary>
	public int KnockbacksLastFrame { get; private set; }

	/// <summary>构造：把执行器装箱一次（见 <see cref="_tick"/> 的注释）。</summary>
	public IncomingDamageSystem()
	{
		_tick = new IncomingTick(this);
	}

	/// <inheritdoc />
	public override string Name => "IncomingDamage";

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		// Velocity 是击退的落点：没有速度组件的实体（纯场景物）只会被递减计时，不会被推。
		_query = World.Query<IncomingDamage>();
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_deltaTime = deltaTime;
		AdvancedLastFrame = 0;
		InvulnerableLastFrame = 0;
		KnockbacksLastFrame = 0;

		_query.ForEach<IncomingDamage>(_tick);
	}

	/// <summary>
	/// 把一个受击体推进一帧：递减计时 + 施加待处理的击退。
	/// <para>
	/// <b>为什么击退在这里结算而不是在伤害系统里</b>：伤害系统只写"最近伤害快照"与
	/// <see cref="IncomingDamage.LastAttacker"/>；而"把伤害转成速度"是受击方的事
	/// （要乘它的击退抗性、要看它有没有速度组件）。放在受击系统里，写入方仍然唯一。
	/// </para>
	/// </summary>
	private void Advance(ref IncomingDamage incoming, Entity owner)
	{
		AdvanceTimers(ref incoming);
		ApplyPendingKnockback(ref incoming, owner);
		AdvancedLastFrame++;
		if (incoming.InvulnerableRemaining > 0f)
		{
			InvulnerableLastFrame++;
		}
	}

	private void AdvanceTimers(ref IncomingDamage incoming)
	{
		if (incoming.InvulnerableRemaining > 0f)
		{
			incoming.InvulnerableRemaining -= _deltaTime;
			if (incoming.InvulnerableRemaining < 0f)
			{
				incoming.InvulnerableRemaining = 0f;
			}
		}
		if (incoming.FlashRemaining > 0f)
		{
			incoming.FlashRemaining -= _deltaTime;
			if (incoming.FlashRemaining < 0f)
			{
				incoming.FlashRemaining = 0f;
			}
		}
	}

	/// <summary>
	/// 击退：<see cref="IncomingDamage.LastAttacker"/> 指向的产物的 <c>DamageProfile</c> 提供输入，
	/// 经 <see cref="KnockbackFormula.Impulse"/> 换算成标量冲量，叠加到本实体当前速度的推离方向上。
	/// <para>
	/// <b>公式的 5 个输入</b>：① 武器击退力度（<c>DamageProfile.Knockback</c>）；② 目标抵抗比例
	/// （<c>IncomingDamage.KnockbackResistance</c>）；③ 这一发实际伤害（<c>LastDamageAmount</c>，含暴击/类型抗性/护甲）；
	/// ④ 这一发是否暴击及其倍率（<c>DamageProfile.Critical / CriticalMultiplier</c>）；
	/// ⑤ 目标当前速度 —— 只作用于叠加方式：<c>velocity.Linear += push * strength</c>，即动量叠加，
	/// 迎面冲来的怪被抵消/打退、背身逃跑的怪被推得更远，而不是把当前速度清零后重设。
	/// </para>
	/// <para>
	/// <b>推离方向</b>：优先用<b>子弹的发射方向</b>（<see cref="Game.Combat.ProjectileMotion.LaunchDirection"/>，
	/// 枪口 → 目标）。只有来源不是弹道（近战/脚本，没有 <c>ProjectileMotion</c>）或发射方向为零
	/// （未初始化）时才退回「目标 − 攻击者位置差」。<b>不再用子弹下一帧的坐标</b>：单帧位移（25 m/s × 1/60 ≈ 0.42m）与命中半径
	/// （约 0.4m）同量级，下一帧子弹常已越过目标中心，位置差方向会翻转 —— 表现就是「越打离我越近」。
	/// 俯视角下再压平 Y，击退只走水平面。
	/// </para>
	/// <para>
	/// <b>为什么从"攻击者"读强度而不是在受击系统里存一份</b>：击退力度是**武器数据**
	/// （<c>Weapons.Knockback</c>，搬迁前 0 消费者的死列）。攻击者身上才有它 —— 受击方只是承受者。
	/// </para>
	/// <para>
	/// <b>同一 <c>LastHitStep</c> 只推一次</b>：读到有效击退后立刻把 <c>KnockbackConsumedStep</c>
	/// 写成当前 <c>LastHitStep</c>。穿透弹在目标体内继续飞行时会持续命中同一发，靠它避免每帧重复施加；
	/// 即使后面因没速度组件/免疫没真的推，也不再反复计算。
	/// </para>
	/// </summary>
	private void ApplyPendingKnockback(ref IncomingDamage incoming, Entity owner)
	{
		if (incoming.LastAttacker == Entity.None || incoming.LastHitStep <= 0)
		{
			return;
		}
		if (incoming.LastHitStep == incoming.KnockbackConsumedStep)
		{
			return;
		}
		if (!World.TryGet(incoming.LastAttacker, out DamageProfile profile) || profile.Knockback <= 0f)
		{
			return;
		}

		// 这一发只消费一次：即便下面因为没速度组件/免疫没推，也不再反复计算。
		incoming.KnockbackConsumedStep = incoming.LastHitStep;

		if (!World.TryGet(owner, out Velocity velocity))
		{
			return;
		}

		// 推离方向优先用**子弹的发射方向**（枪口 → 目标），而不是「目标 − 子弹当前坐标」。
		// 后者在单帧位移（25 m/s × 1/60 ≈ 0.42m）与命中半径（约 0.4m）同量级时，
		// 下一帧子弹常已越过目标中心，方向会翻转（人验「越打离我越近」）。
		System.Numerics.Vector3 push = default;
		bool resolved = false;
		if (World.TryGet(incoming.LastAttacker, out ProjectileMotion motion))
		{
			push = motion.LaunchDirection;
			push.Y = 0f; // 俯视角：击退只走水平面，不把人往天上/地里推。
			// 发射方向为零（未初始化）时退回位置差，别把这次击退整个丢掉。
			resolved = push.LengthSquared() > 0f;
		}
		if (!resolved)
		{
			if (!World.TryGet(owner, out Transform3 transform)
				|| !World.TryGet(incoming.LastAttacker, out Transform3 attackerTransform))
			{
				return;
			}
			// 非弹道来源（近战/脚本）没有发射方向，退回位置差。
			push = transform.Position - attackerTransform.Position;
			push.Y = 0f; // 俯视角：击退只走水平面，不把人往天上/地里推。
		}

		float lengthSquared = push.LengthSquared();
		if (lengthSquared <= 0f)
		{
			return;
		}
		push /= System.MathF.Sqrt(lengthSquared);

		// ★ 冲量的唯一计算公式在 KnockbackFormula.Impulse（武器击退 × 抵抗 × 实际伤害/基伤 × 暴击）。
		//   不要在这里再展开 `(1 - res)` —— 那会漏掉伤害比例与暴击两层缩放，与公式分叉。
		float strength = KnockbackFormula.Impulse(
			profile.Knockback,
			incoming.KnockbackResistance,
			incoming.LastDamageAmount,
			profile.Amount,
			profile.Critical,
			profile.CriticalMultiplier);
		if (strength <= 0f)
		{
			return;
		}

		// 击退写成**速度**而不是位移：移动系统下一帧按 dt 积分，穿模与地形限制仍归移动层。
		// `+=` 是刻意的：目标当前速度原样叠加（动量叠加），而不是清零重设。
		velocity.Linear += push * strength;
		World.Set(owner, velocity);
		KnockbacksLastFrame++;
	}

	/// <summary>递减执行器（struct，零分配）。</summary>
	private readonly struct IncomingTick : ISpanAction<IncomingDamage>
	{
		private readonly IncomingDamageSystem _owner;

		public IncomingTick(IncomingDamageSystem owner) => _owner = owner;

		public void Execute(System.Span<IncomingDamage> incoming, int count)
		{
			for (int i = 0; i < count; i++)
			{
				Entity owner = incoming[i].Owner;
				_owner.Advance(ref incoming[i], owner);
			}
		}
	}
}

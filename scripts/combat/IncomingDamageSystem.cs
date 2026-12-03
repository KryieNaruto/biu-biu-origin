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
	/// 击退：消费 <see cref="IncomingDamage.PendingKnockback"/> / <see cref="IncomingDamage.PendingKnockbackDirection"/>
	/// （由 <c>DamageResolutionSystem</c> 在结算命中时写入），叠加到本实体当前速度的推离方向上。
	/// <para>
	/// <b>T212 起不再回查攻击者</b>：击退力度与方向在命中结算那一刻已随 <c>HitRecord.Knockback</c>
	/// 快照进 <see cref="IncomingDamage"/>。子弹命中后当帧就可能被回收，回查 <c>DamageProfile</c> /
	/// <c>ProjectileMotion</c> 会读到空 —— 那是「有些击退生效、有些静默丢失」的来源。
	/// </para>
	/// <para>
	/// <b>冲量已算好</b>：强度值由 <see cref="KnockbackFormula.Impulse"/> 在结算侧算出（武器击退 × 抵抗系数
	/// × 实际伤害/基伤 × 暴击），本系统只负责把方向压平到水平面并做动量叠加
	/// （<c>velocity.Linear += push * strength</c>），不清零重设。
	/// </para>
	/// <para>
	/// <b>同一发只推一次</b>：消费后立刻清零 <see cref="IncomingDamage.PendingKnockback"/>；
	/// <see cref="IncomingDamage.KnockbackConsumedStep"/> 记下已消费的步号，防止同一发被重复施加。
	/// </para>
	/// </summary>
	private void ApplyPendingKnockback(ref IncomingDamage incoming, Entity owner)
	{
		if (incoming.PendingKnockback <= 0f)
		{
			return;
		}

		// 这一发已经推过（步号相同）：清掉残留，不再重复施加。
		if (incoming.LastHitStep > 0 && incoming.LastHitStep == incoming.KnockbackConsumedStep)
		{
			incoming.PendingKnockback = 0f;
			incoming.PendingKnockbackDirection = default;
			return;
		}

		// 先取出并清零 —— 即便下面因没速度组件/方向退化没真的推，也不再反复计算。
		float strength = incoming.PendingKnockback;
		System.Numerics.Vector3 push = incoming.PendingKnockbackDirection;
		incoming.PendingKnockback = 0f;
		incoming.PendingKnockbackDirection = default;
		if (incoming.LastHitStep > 0)
		{
			incoming.KnockbackConsumedStep = incoming.LastHitStep;
		}

		push.Y = 0f; // 俯视角：击退只走水平面，不把人往天上/地里推。
		float lengthSquared = push.LengthSquared();
		if (lengthSquared <= 0f || strength <= 0f)
		{
			return;
		}
		push /= System.MathF.Sqrt(lengthSquared);

		if (!World.TryGet(owner, out Velocity velocity))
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

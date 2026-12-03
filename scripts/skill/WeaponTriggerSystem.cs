using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace Game.Skill;

/// <summary>
/// <b>武器触发门控系统</b>：每帧按 <see cref="WeaponFireRules"/> 算出「武器这一帧是否授权开火」，
/// 把结果写进 <see cref="WeaponState.FireRequested"/>，供 <see cref="SkillCastSystem"/> 消费。
/// <para>
/// <b>T211 收口</b>：武器契约只剩 <c>Trigger</c> 与 <c>FireInterval</c> 两列决定节奏
/// （<c>ChargeTime</c> / <c>WindupTime</c> / <c>ActiveTime</c> / <c>RecoveryTime</c> 已从表与契约删除）。
/// 本系统因此只保留「冷却 = FireInterval」这一条节奏，不再有前摇 / 判定窗 / 后摇 / 蓄力状态机。
/// </para>
/// <para>
/// <b>与 <see cref="SkillCastSystem"/> 的分工</b>：本系统管武器的节奏（这把枪这帧该不该打），
/// 技能系统管槽位冷却 / 法力这些通用门控（这个技能能不能放）。两者写不同组件
/// （<see cref="WeaponState"/> vs <c>SkillState</c>），互不争抢。
/// </para>
/// <para>
/// <b>J1 单一写入者</b>：<see cref="WeaponState"/> 的冷却 / 开火请求的唯一运行期写入方是本系统；
/// 其它系统只读 <see cref="WeaponState.FireRequested"/>。
/// </para>
/// <para>
/// <b>零分配</b>：<c>Query.ForEach</c> 的 <c>ISpanAction</c> 形态，执行器是自身（接口视图字段构造期缓存一次），
/// 逐实体处理不 new 任何托管对象。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
[UpdateBefore(typeof(SkillCastSystem))]
[Module("fire_primary")]
public sealed class WeaponTriggerSystem : SystemBase, ISpanAction<WeaponState, ActorIntent>
{
	private readonly ContentIndex _index;
	/// <summary>接口视图（自身）：避免每帧 `in this` 把 class 装箱成只读副本。</summary>
	private readonly ISpanAction<WeaponState, ActorIntent> _action;
	/// <summary>施放者数值（读 MagazineSizeAdd 词条；null = 不叠加词条加成）。</summary>
	private readonly IActorStatReader? _stats;

	private Query _query = null!;

	// 跨 chunk 的计数与时间步长必须放在系统字段上：ISpanAction 按值传递，结构体副本写不回来。
	private float _deltaTime;
	private int _fired;
	private int _blocked;

	/// <summary>构造。</summary>
	/// <param name="index">内容表（读武器契约的 Trigger / FireInterval）。</param>
	/// <param name="stats">数值读取器（读 <see cref="Game.Core.StatId.MagazineSizeAdd"/>；缺省 = 只按武器行容量）。</param>
	public WeaponTriggerSystem(ContentIndex index, IActorStatReader? stats = null)
	{
		_index = index ?? throw new System.ArgumentNullException(nameof(index));
		_stats = stats;
		_action = this;
	}

	/// <inheritdoc />
	public override string Name => "WeaponTrigger";

	/// <summary>上一次执行里授权开火的武器数。</summary>
	public int FiredLastFrame { get; private set; }

	/// <summary>上一次执行里被门控挡住（冷却中）的武器数。</summary>
	public int BlockedLastFrame { get; private set; }

	/// <inheritdoc />
	protected override void OnInitialize()
	{
		_query = World.Query<WeaponState, ActorIntent>();
	}

	/// <inheritdoc />
	protected override void OnExecute(float deltaTime)
	{
		_deltaTime = deltaTime;
		_fired = 0;
		_blocked = 0;

		_query.ForEach<WeaponState, ActorIntent>(in _action);

		FiredLastFrame = _fired;
		BlockedLastFrame = _blocked;
	}

	/// <inheritdoc />
	public void Execute(System.Span<WeaponState> weapons, System.Span<ActorIntent> intents, int count)
	{
		for (int i = 0; i < count; i++)
		{
			ref WeaponState weapon = ref weapons[i];

			// T213：三段时序已删除，Active 只是「本帧开火」的单帧脉冲。
			// 上一步置的 Active 在本步开头复位，否则 Animation 的 isAttacking 会永久为 true。
			if (weapon.Phase == AttackPhase.Active)
			{
				weapon.Phase = AttackPhase.Idle;
				weapon.MeleeHitDone = false;
			}

			// 切武器请求落地：改契约槽位并清掉上把武器的冷却 / 开火请求 / 近战结算标记。
			if (weapon.HasPendingSwap)
			{
				weapon.ContractSlot = weapon.PendingContractSlot;
				weapon.HasPendingSwap = false;
				weapon.PendingContractSlot = 0;
				weapon.CooldownRemaining = 0f;
				weapon.FireRequested = false;
				weapon.Phase = AttackPhase.Idle;
				weapon.MeleeHitDone = true;
			}

			WeaponContract? contract = _index.GetWeapon(weapon.ContractSlot);
			if (contract is null)
			{
				// 契约缺失（数据错误）：不推进冷却，也不授权 —— "武器坏了"表现为"打不出来"。
				weapon.FireRequested = false;
				continue;
			}

			// T221：容量是派生值（武器行 + 弹匣词条），不缓存 —— 换枪/换词条后立刻生效。
			float magazineBonus = _stats?.Read(weapon.Owner, StatId.MagazineSizeAdd, 0f) ?? 0f;
			int magazineCapacity = WeaponMagazine.Capacity(contract, magazineBonus);

			// 冷却每帧都要推进，无论本帧打不打。
			if (weapon.CooldownRemaining > 0f)
			{
				weapon.CooldownRemaining -= _deltaTime;
				if (weapon.CooldownRemaining < 0f)
				{
					weapon.CooldownRemaining = 0f;
				}
			}

			weapon.FireRequested = false;

			ref ActorIntent intent = ref intents[i];

			uint fireBit = 1u << ((int)SkillSlot.PrimaryAttack - 1);
			bool pressed = (intent.PressedMask & fireBit) != 0;
			bool held = (intent.HeldMask & fireBit) != 0;

			// 攻速倍率：有效间隔 = FireInterval / FireRateMul；<=0 按 1 处理（数据坏不改变射速）。
			float fireRateMul = contract.FireRateMul > 0f ? contract.FireRateMul : 1f;
			float fireInterval = contract.FireInterval / fireRateMul;

			// T208：弹药只剩弹匣一层（MagazineSize），蓄力/三段时序仍不存在。
			WeaponFireDecision decision = WeaponFireRules.Evaluate(
				contract.Trigger,
				pressed,
				held,
				fireInterval,
				weapon.CooldownRemaining);

			// T221：有限弹匣打空后必须换弹（ReloadSkill）；不限弹（容量 <= 0）不受影响。
			if (decision == WeaponFireDecision.Fire && magazineCapacity > 0 && weapon.AmmoCurrent <= 0)
			{
				_blocked++;
				continue;
			}

			if (decision != WeaponFireDecision.Fire)
			{
				if (decision != WeaponFireDecision.Idle)
				{
					_blocked++;
				}
				continue;
			}

			// 起手：冷却从起手帧开始计。
			weapon.CooldownRemaining = fireInterval > 0f ? fireInterval : 0f;

			weapon.ActiveDirection = NormalizeAim(in intent);
			// 判定窗：MeleeArcSystem 靠 Phase == Active && !MeleeHitDone 结算一次近战挥击。
			// 没有 ActiveTime 后本阶段持续到下一次开火（或近战置 MeleeHitDone），不影响远程。
			weapon.Phase = AttackPhase.Active;
			weapon.MeleeHitDone = false;
			weapon.FireRequested = true;
			if (magazineCapacity > 0 && weapon.AmmoCurrent > 0)
			{
				weapon.AmmoCurrent--;
			}
			_fired++;
		}
	}

	/// <summary>把意图里的瞄准向量归一化；零向量回落 (0,0,1)。</summary>
	private static System.Numerics.Vector3 NormalizeAim(in ActorIntent intent)
	{
		var dir = new System.Numerics.Vector3(intent.AimX, intent.AimY, intent.AimZ);
		float length = System.MathF.Sqrt(dir.LengthSquared());
		return length > 0f ? dir / length : new System.Numerics.Vector3(0f, 0f, 1f);
	}
}
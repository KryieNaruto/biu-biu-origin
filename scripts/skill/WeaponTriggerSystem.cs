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
/// <b>为什么需要这个系统</b>：武器契约里的 <c>Trigger</c> / <c>FireDelay</c> / <c>ChargeTime</c>
/// 此前只有 <c>WeaponFireSystem</c>（仅测试路径）在读，正式场景没人接 —— 半自动、连发、蓄力
/// 在表里填什么都一样。为了让「改表 → 手感变化」重新成立，必须有一条正式管线消费这三列。
/// 它把「射速节奏」这一层放进 <see cref="WeaponState"/>，于是 <see cref="SkillCastSystem"/>
/// 只需读一个布尔位，不必知道武器是 Auto / Semi / Charge。
/// </para>
/// <para>
/// <b>与 <see cref="SkillCastSystem"/> 的分工</b>：本系统管武器的节奏（这把枪这帧该不该打），
/// 技能系统管槽位冷却 / 法力这些通用门控（这个技能能不能放）。两者写不同组件
/// （<see cref="WeaponState"/> vs <c>SkillState</c>），互不争抢。
/// </para>
/// <para>
/// <b>J1 单一写入者</b>：<see cref="WeaponState"/> 的冷却 / 蓄力 / 弹药的唯一运行期写入方是本系统；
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

    private Query _query = null!;

    // 跨 chunk 的计数与时间步长必须放在系统字段上：ISpanAction 按值传递，结构体副本写不回来。
    private float _deltaTime;
    private int _fired;
    private int _blocked;

    /// <summary>构造。</summary>
    /// <param name="index">内容表（读武器契约的 Trigger / FireDelay / ChargeTime）。</param>
    public WeaponTriggerSystem(ContentIndex index)
    {
        _index = index ?? throw new System.ArgumentNullException(nameof(index));
        _action = this;
    }

    /// <inheritdoc />
    public override string Name => "WeaponTrigger";

    /// <summary>上一次执行里授权开火的武器数。</summary>
    public int FiredLastFrame { get; private set; }

    /// <summary>上一次执行里被门控挡住（冷却 / 空弹 / 蓄力中）的武器数。</summary>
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
            WeaponContract? contract = _index.GetWeapon(weapon.ContractSlot);
            if (contract is null)
            {
                // 契约缺失（数据错误）：不推进冷却，也不授权 —— "武器坏了"表现为"打不出来"。
                weapon.FireRequested = false;
                continue;
            }

            // 冷却与蓄力是每帧都要推进的时间量，无论本帧打不打。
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

            float fireInterval = WeaponValues.ResolveFireInterval(_index, contract, in weapon);
            float chargeTime = WeaponValues.ResolveChargeTime(_index, contract, in weapon);
            bool isCharging = weapon.ChargeElapsed > 0f;
            int ammo = weapon.AmmoMax == WeaponState.AmmoUnlimited ? -1 : weapon.AmmoCurrent;

            WeaponFireDecision decision = WeaponFireRules.Evaluate(
                contract.Trigger,
                pressed,
                held,
                fireInterval,
                weapon.CooldownRemaining,
                ammo,
                weapon.ChargeElapsed,
                chargeTime,
                isCharging);

            // 蓄力计时：进入蓄力就累加，发射/松开就清零。
            if (decision == WeaponFireDecision.Charging && held)
            {
                weapon.ChargeElapsed += _deltaTime;
            }

            if (decision != WeaponFireDecision.Fire)
            {
                if (decision != WeaponFireDecision.Idle)
                {
                    _blocked++;
                }
                if (!held)
                {
                    weapon.ChargeElapsed = 0f;
                }
                continue;
            }

            weapon.FireRequested = true;
            weapon.CooldownRemaining = fireInterval > 0f ? fireInterval : 0f;
            weapon.ChargeElapsed = 0f;
            if (weapon.AmmoMax >= 0 && weapon.AmmoCurrent > 0)
            {
                weapon.AmmoCurrent--;
            }
            _fired++;
        }
    }
}
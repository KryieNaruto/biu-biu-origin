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
/// 此前只有一条仅测试使用的武器开火实现读它，正式场景没人接 —— 半自动、连发、蓄力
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
                weapon.Phase = AttackPhase.Idle;
                weapon.PhaseRemaining = 0f;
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

            // 三段时序的时长全部来自契约（代码里不出现任何节奏常量）。
            float windup = WeaponValues.ResolveWindupTime(_index, contract, in weapon);
            float active = WeaponValues.ResolveActiveTime(_index, contract, in weapon);
            float recovery = WeaponValues.ResolveRecoveryTime(_index, contract, in weapon);

            // —— 先推进已有时序，再考虑起手 ——
            // 顺序理由：若在起手当帧先推进，会把本帧 dt 从刚写入的 PhaseRemaining 里吃掉，
            // 前摇/判定窗口整体缩水一帧。"先推进、后起手"保证新起的阶段从完整时长开始。
            if (weapon.Phase != AttackPhase.Idle)
            {
                weapon.PhaseRemaining -= _deltaTime;
                if (weapon.PhaseRemaining <= 0f)
                {
                    switch (weapon.Phase)
                    {
                        case AttackPhase.Windup:
                            // 前摇走完 → 进入判定（远程在这一刻投递开火）。
                            EnterActive(ref weapon, in intent, active, recovery);
                            if (weapon.FireRequested)
                            {
                                _fired++;
                            }
                            break;

                        case AttackPhase.Active:
                            // 判定走完 → 后摇。
                            EnterRecovery(ref weapon, recovery);
                            break;

                        case AttackPhase.Recovery:
                            // 后摇走完 → 空闲。
                            weapon.Phase = AttackPhase.Idle;
                            weapon.PhaseRemaining = 0f;
                            weapon.PhaseDuration = 0f;
                            break;
                    }
                }

                // 仍在某个阶段（或刚在判定帧投递了开火）→ 本轮不再评估输入。
                if (weapon.Phase != AttackPhase.Idle || weapon.FireRequested)
                {
                    continue;
                }
            }

            // —— 只有空闲态才评估输入 ——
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

            // —— 起手：冷却仍从起手帧开始计（与原行为一致），三段时序是额外的节奏门控 ——
            weapon.CooldownRemaining = fireInterval > 0f ? fireInterval : 0f;
            weapon.ChargeElapsed = 0f;
            if (weapon.AmmoMax >= 0 && weapon.AmmoCurrent > 0)
            {
                weapon.AmmoCurrent--;
            }

            weapon.ActiveDirection = NormalizeAim(in intent);
            weapon.MeleeHitDone = false;

            if (windup > 0f)
            {
                // 有前摇：本帧不出手，等前摇走完才进判定。
                weapon.Phase = AttackPhase.Windup;
                weapon.PhaseDuration = windup;
                weapon.PhaseRemaining = windup;
                continue;
            }

            // 无前摇：直接进判定并投递开火。
            EnterActive(ref weapon, in intent, active, recovery);
            _fired++;
            continue;
        }
    }

    /// <summary>进入判定阶段：锁定攻击方向、允许本帧投递开火；零时长判定窗立即塌缩进后摇。</summary>
    private static void EnterActive(ref WeaponState weapon, in ActorIntent intent, float active, float recovery)
    {
        weapon.Phase = AttackPhase.Active;
        weapon.PhaseDuration = active;
        weapon.PhaseRemaining = active;
        weapon.ActiveDirection = NormalizeAim(in intent);
        weapon.MeleeHitDone = false;
        weapon.FireRequested = true;

        if (active <= 0f)
        {
            EnterRecovery(ref weapon, recovery);
        }
    }

    /// <summary>进入后摇；零时长后摇立即塌缩回空闲。</summary>
    private static void EnterRecovery(ref WeaponState weapon, float recovery)
    {
        weapon.Phase = AttackPhase.Recovery;
        weapon.PhaseDuration = recovery;
        weapon.PhaseRemaining = recovery;

        if (recovery <= 0f)
        {
            weapon.Phase = AttackPhase.Idle;
            weapon.PhaseRemaining = 0f;
            weapon.PhaseDuration = 0f;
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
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
        ApplyPendingKnockback(in incoming, owner);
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
    /// 击退：<see cref="IncomingDamage.LastAttacker"/> 指向的产物的 <c>DamageProfile.Knockback</c>
    /// 乘本实体的击退抗性，写进 <see cref="Velocity"/>。
    /// <para>
    /// <b>为什么从"攻击者"读强度而不是在受击系统里存一份</b>：击退力度是**武器数据**
    /// （<c>Weapons.Knockback</c>，搬迁前 0 消费者的死列）。攻击者身上才有它 —— 受击方只是承受者。
    /// </para>
    /// </summary>
    private void ApplyPendingKnockback(in IncomingDamage incoming, Entity owner)
    {
        if (incoming.LastAttacker == Entity.None || incoming.LastHitStep <= 0)
        {
            return;
        }
        if (!World.TryGet(incoming.LastAttacker, out DamageProfile profile) || profile.Knockback <= 0f)
        {
            return;
        }
        if (!World.TryGet(owner, out Velocity velocity) || !World.TryGet(owner, out Transform3 transform)
            || !World.TryGet(incoming.LastAttacker, out Transform3 attackerTransform))
        {
            return;
        }

        System.Numerics.Vector3 push = transform.Position - attackerTransform.Position;
        float lengthSquared = push.LengthSquared();
        if (lengthSquared <= 0f)
        {
            return;
        }
        push /= System.MathF.Sqrt(lengthSquared);

        // ★ 语义（2026-11-11 captain 裁定，唯一口径）：KnockbackResistance 是**抵抗比例**，
        //   0 = 完整承受（打一下就飞），1 = 完全免疫（推不动）。所以这里是 (1 - res)。
        //
        //   搬迁前这里写的是 `push * incoming.KnockbackResistance`，把同一个字段当**承受系数**用，
        //   与字段名（Resistance）、与官方组件注释（"0 = 完全不受击退"）方向相反。
        //   之所以一直没被发现：真表里配给击退抗性的 ArmorFlat 零配置 ⇒ 恒 0 ⇒ 恒不挨推，
        //   "永远推不动"这个错误表现看起来像"还没做这个功能"。
        //
        //   缺配置怎么办：不再回退 ArmorFlat（留一条"没配就借护甲"的退路 = 给下次踩坑留门）。
        //   数值包由校验器保证成组存在（HurtInvulnTime / HitFlashDuration / KnockbackResist 三个要么都有要么都没有）。
        float resisted = 1f - incoming.KnockbackResistance;
        if (resisted <= 0f)
        {
            return;
        }
        float knockbackStrength = profile.Knockback * resisted;
        if (knockbackStrength <= 0f)
        {
            return;
        }

        // 击退写成**速度**而不是位移：移动系统下一帧按 dt 积分，穿模与地形限制仍归移动层。
        velocity.Linear += push * knockbackStrength;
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

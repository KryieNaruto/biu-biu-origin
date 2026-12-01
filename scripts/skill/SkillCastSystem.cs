using System;
using System.Numerics;
using Game.Actor;
using Game.Combat;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Core.Handles;
using Game.Core.Skills;

namespace Game.Skill;

/// <summary>
/// 技能门控与执行系统（Update）：按槽位顺序消费本帧意图 → 预检 → 施放 → 进入冷却。
/// <para>
/// <b>为什么"门控"和"执行"在同一个系统</b>：预检读数（冷却/法力）与施放写数（冷却/法力/命令）
/// 必须在同一时刻完成，否则两个系统之间会被别的系统插进来，出现"预检通过、施放时资源已被用光"。
/// 这是把"先问后放"合并成一个原子步骤的经典做法。
/// </para>
/// <para>
/// <b>为什么不写 <c>if (kind == Boss)</c></b>：本系统只认 <c>SkillLoadout</c> 里各槽装了什么。
/// 玩家、怪物、Boss、召唤物走同一条管线；差异全部在数据（各自的技能包）里。
/// </para>
/// <para>
/// <b>结构化变更纪律（J5）</b>：技能通过 <see cref="ISkillContext.Commands"/> 生成子弹/特效，
/// 系统本身<b>不</b>调用 <c>World.Create/Destroy</c>。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
public sealed class SkillCastSystem : SystemBase, ISpanAction<ActorIdentity, SkillState, Mana, ActorIntent>
{
    private readonly SkillLoadoutRegistry _loadouts;
    private readonly ISkillContext _context;
    private readonly HostEventSink? _events;
    private Query _query = null!;
    /// <summary>接口视图（自身）：避免 `in this` 把 class 装箱成只读副本。</summary>
    private readonly ISpanAction<ActorIdentity, SkillState, Mana, ActorIntent> _action;

    /// <summary>本帧成功施放次数（调试/性能面板）。</summary>
    public int CastCount { get; private set; }

    /// <summary>本帧因资源不足/冷却失败次数。</summary>
    public int RejectCount { get; private set; }

    /// <summary>
    /// 构造。<paramref name="context"/> 由宿主提供（命令缓冲 + 随机源 + 数值读取），
    /// 系统不直接依赖 <see cref="World"/> 之外的东西（可裸测）。
    /// </summary>
    public SkillCastSystem(SkillLoadoutRegistry loadouts, ISkillContext context, HostEventSink? events = null)
    {
        _loadouts = loadouts ?? throw new ArgumentNullException(nameof(loadouts));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _events = events;
        _action = this;
    }

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        _query = World.Query<ActorIdentity, SkillState, Mana>().With<ActorIntent>().With<Transform3>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        // 先推进所有冷却（含没有意图的实体），再消费意图。
        CastCount = 0;
        RejectCount = 0;
        TickAllCooldowns(deltaTime);
        _query.ForEach<ActorIdentity, SkillState, Mana, ActorIntent>(in _action);
    }

    private void TickAllCooldowns(float deltaTime)
    {
        for (int slot = 0; slot < _loadouts.Count; slot++)
        {
            _loadouts.Get(slot)?.TickCooldowns(deltaTime);
        }
    }

    /// <inheritdoc />
    public void Execute(
        Span<ActorIdentity> identity,
        Span<SkillState> state,
        Span<Mana> mana,
        Span<ActorIntent> intent,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            // CastThisFrame 描述的是「本渲染帧是否成功施放过」，必须每帧先清、再按需置位。
            // 不清的话上一帧的 true 会残留，调用方再也无法区分「这一帧施放了」与「这一帧什么也没发生」。
            state[i].CastThisFrame = false;

            int loadoutSlot = state[i].LoadoutSlot;
            SkillLoadout? loadout = _loadouts.Get(loadoutSlot);
            if (loadout is null)
            {
                state[i].RequestedSlot = SkillSlot.None;
                continue;
            }

            Entity owner = identity[i].Owner;
            // 武器触发门控授权本帧开火时，把「左键」当作本帧按下 —— 射速/蓄力的节奏由
            // WeaponTriggerSystem 决定，技能系统只把它翻译成一次技能施放（技能冷却仍是通用门控）。
            uint pressedMask = intent[i].PressedMask;
            if (World.TryGet(owner, out WeaponState weaponState) && weaponState.FireRequested)
            {
                pressedMask |= 1u << ((int)SkillSlot.PrimaryAttack - 1);
            }
            SkillSlot requested = IntentRules.NextRequestedSlot(pressedMask, intent[i].HeldMask);
            if (requested == SkillSlot.None)
            {
                state[i].RequestedSlot = SkillSlot.None;
                state[i].CastThisFrame = false;
                continue;
            }

            ISkill? skill = loadout.Get(requested);
            if (skill is null)
            {
                // 该槽空着：不是错误（怪物没有冲刺槽是常态），只记录失败原因供 HUD 提示。
                state[i].LastFailure = SkillCastFailure.NoSkill;
                state[i].RequestedSlot = requested;
                continue;
            }

            // ★ 通用冷却门控：冷却状态属于槽位（SkillLoadout），不是技能实现的私有事项。
            //   任何技能（包括 NullSkill 占位）都不能绕过它 —— 否则 R 在冷却中会再放一次，
            //   StartCooldown 把倒计时重置（T47）。
            float remaining = loadout.CooldownRemaining(requested);
            if (remaining > 0f)
            {
                state[i].LastFailure = SkillCastFailure.Cooldown;
                state[i].RequestedSlot = requested;
                RejectCount++;
                continue;
            }

            var aim = IntentRules.AimOrFallback(intent[i].AimX, intent[i].AimY, intent[i].AimZ);
            // 施放原点 = 施放者当前 Transform3.Position。
            // 以前这里恒为 (0,0,0)，所有子弹/特效都从世界原点出膛 —— 在原点附近看不出来，
            // 576m 大地图上是静默错误（T16）。
            var origin = World.TryGet(owner, out Transform3 casterTransform)
                ? casterTransform.Position
                : Vector3.Zero;
            var ctx = new SkillContext(
                owner.Index,
                owner,
                identity[i].Team,
                identity[i].Kind,
                requested,
                aim,
                origin,
                origin,
                loadout.CooldownRemaining(requested),
                mana[i].Current,
                _context);

            state[i].RequestedSlot = requested;
            state[i].LastFailure = SkillCastFailure.None;

            if (!skill.CanCast(in ctx))
            {
                state[i].LastFailure = loadout.CooldownRemaining(requested) > 0f
                    ? SkillCastFailure.Cooldown
                    : SkillCastFailure.NoMana;
                RejectCount++;
                continue;
            }

            SkillCastResult result = skill.Cast(in ctx);
            if (!result.Success)
            {
                state[i].LastFailure = result.Failure;
                RejectCount++;
                continue;
            }

            // 法力扣减与冷却都只在成功后发生（数据：ManaCost / CooldownSeconds）。
            float cost = skill.ManaCost;
            if (cost > 0f)
            {
                float next = mana[i].Current - cost;
                mana[i].Current = next > 0f ? next : 0f;
            }
            if (result.StartCooldown)
            {
                loadout.StartCooldown(requested);
            }
            state[i].CastThisFrame = true;

            // 近战没有抛射物：把「这一挥要结算」记进**持久**标志，交给 FixedUpdate 组的
            // MeleeArcSystem 做扇形判定。不能用 CastThisFrame —— 它是渲染帧级的，
            // 高刷新率下施放帧与下一个固定步可能不在同一渲染帧（见 SkillState.MeleeCastPending）。
            if (result.Failure == SkillCastFailure.WeaponIsMelee)
            {
                state[i].MeleeCastPending = true;
            }

            // 成功施放（含近战 SkillCastResult.Melee）发一次「攻击已发生」，供表现层播动作/音效。
            _events?.RaiseActorAttacked(Actors.FromEntity(owner), requested);

            // 成功也可能带"原因"：近战施放成立但没有弹道（SkillCastResult.Melee）。
            // 这不是拒绝 —— 冷却已起、施放已计数 —— 但 HUD/日志必须能区分
            // 「这枪是近战」与「这枪坏了」（后者走上面的 !result.Success 分支）。
            state[i].LastFailure = result.Failure;
            CastCount++;
        }
    }

}

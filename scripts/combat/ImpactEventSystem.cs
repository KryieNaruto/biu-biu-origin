using System;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;
using Game.Core.Handles;
using Game.Core.Skills;
using Game.Actor;

namespace Game.Combat;

/// <summary>
/// 命中 → 事件 + 特效命令（契约 §3.1 的 <c>ImpactEventSystem</c>）。
/// <para>
/// <b>为什么命中与"命中之后发生什么"要分成两个系统</b>
/// </para>
/// <list type="bullet">
/// <item>命中检测必须在遍历里做（性能），而"发事件/生成特效"是结构变更与外部副作用（必须留到遍历后）；</item>
/// <item>两者之间隔着 <see cref="HitBuffer"/>，于是"命中记录"成为<u>可测试的数据</u>：
///       单测可以只跑检测系统，断言缓冲里的记录（不需要事件总线、不需要引擎）；</item>
/// <item>将来加"穿透/反弹/暴击特效分级"只改本系统，命中检测的几何逻辑一行不动（规则7）。</item>
/// </list>
/// <para>
/// <b>为什么特效走 <see cref="ICommandSink.SpawnEffect"/> 而不是自己 <c>World.Create</c></b>：
/// 命令门面是技能与系统共同的唯一结构变更出口（J5）；它在宿主侧落地（特效要池化节点、要引擎资源）。
/// 本系统只描述"这里出了一个命中火花"，不知道火花长什么样 —— 特效 id 来自命中记录里快照的特效槽位
/// （对应 Effects 表的一行，规则4）。
/// </para>
/// <para>
/// <b>为什么伤害不在这里扣</b>：见 <see cref="HitRecord"/> 的说明。本系统只把"打中了"广播出去，
/// 结算系统（护甲/暴击抗性/击杀）落地后订阅事件即可。这样"伤害规则"与"命中规则"可以分别被验证。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.Update)]
[Module("fire_primary")]
public sealed class ImpactEventSystem : SystemBase
{
    private readonly HitBuffer _hits;
    private readonly HostEventSink _events;
    private readonly ISkillContext _context;
    private readonly ContentIndex _index;

    /// <summary>本帧消费的命中数（调试/日志用）。</summary>
    public int ConsumedCount { get; private set; }

    /// <summary>本帧生成的特效请求数（可能少于命中数：数据里没配特效时就不发）。</summary>
    public int EffectsRequested { get; private set; }

    /// <summary>累计消费的命中数（宿主日志的 <c>hits=</c> 用它，跨帧不清零）。</summary>
    public int TotalConsumed { get; private set; }

    /// <summary>
    /// 构造。
    /// </summary>
    /// <param name="hits">与 <see cref="HitDetectionSystem"/> 共享的命中缓冲。</param>
    /// <param name="events">业务事件出口（宿主实现；只收不发，派发时机归宿主）。</param>
    /// <param name="context">命令上下文（生成命中特效；技能上下文门面已经提供了 <see cref="ICommandSink"/>）。</param>
    /// <param name="index">内容表（按命中记录里的特效槽位取出 <see cref="EffectContract"/>，再拿它的 DefId 生成实体）。</param>
    public ImpactEventSystem(
        HitBuffer hits,
        HostEventSink events,
        ISkillContext context,
        ContentIndex index)
    {
        _hits = hits ?? throw new ArgumentNullException(nameof(hits));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _index = index ?? throw new ArgumentNullException(nameof(index));
    }

    /// <inheritdoc />
    public override string Name => "ImpactEvent";

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _ = deltaTime;
        ConsumedCount = 0;
        EffectsRequested = 0;

        if (_hits.Count == 0)
        {
            return;
        }

        // 为什么用 ReadOnlySpan 而不是逐条 TryDequeue：命中是一帧几十~几百条的热路径，
        // 连续内存遍历 + 一次 Clear 比逐条出队少几百次函数调用与分支。
        ReadOnlySpan<HitRecord> records = _hits.Records;
        for (int i = 0; i < records.Length; i++)
        {
            HitRecord record = records[i];
            ActorHandle shooter = new ActorHandle(new Entity(record.ShooterIndex, record.ShooterGeneration));
            ActorHandle target = Actors.FromEntity(record.Target);

            // ① 几何命中事件：先广播"打到了"，结算系统据此扣血（本任务不实现结算）。
            _events.RaiseHit(shooter, target, record.Position.X, record.Position.Y, record.Position.Z, record.DamageType);

            // ② 命中特效：命中记录里带着开火时快照的「特效槽位」，按它取内容行的 DefId 再请求生成。
            //    NoneSlot = 这发子弹的数据没配命中特效，不是数据坏了。
            if (record.EffectSlot != ContentIndex.NoneSlot)
            {
                EffectContract? effect = _index.GetEffect(record.EffectSlot);
                if (effect is not null)
                {
                    var at = new SpawnPoint(record.Position, System.Numerics.Quaternion.Identity);
                    _context.Commands.SpawnEffect(effect.DefId, in at);
                    EffectsRequested++;
                }
            }

            ConsumedCount++;
        }

        TotalConsumed += ConsumedCount;

        // 消费完就清空：命中记录是"一帧内的事实"，跨帧留存只会让调试时看到两帧的混在一起。
        _hits.Clear();
    }
}

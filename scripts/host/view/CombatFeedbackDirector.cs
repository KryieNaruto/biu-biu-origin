using System;
using Game.Core.Events;

namespace Game.Host.Presentation;

/// <summary>
/// 战斗表现订阅者（骨架）：只计数、不做画面，用来钉住「事件在帧末 Flush 之后派发」这条时序。
/// <para>
/// <b>为什么是纯 C#</b>：表现层订阅方必须能脱离 Godot 编译与测试（引擎边界见 J4）；
/// 真正播动作/音效时换掉回调即可，本类只负责证明事件按时序到达。
/// </para>
/// <para>
/// <b>零分配</b>：回调只做整数自增，不拼字符串、不装箱；<see cref="Summary"/> 才拼字符串。
/// </para>
/// </summary>
public sealed class CombatFeedbackDirector : IDisposable
{
    private readonly EventBus _bus;
    private readonly Func<int>? _pendingCommands;
    private readonly EventBus.SubscriptionToken _hitToken;
    private readonly EventBus.SubscriptionToken _damageToken;
    private readonly EventBus.SubscriptionToken _killedToken;
    private readonly EventBus.SubscriptionToken _attackedToken;

    /// <summary>累计收到的命中事件数。</summary>
    public int HitCount { get; private set; }

    /// <summary>累计收到的伤害事件数。</summary>
    public int DamageCount { get; private set; }

    /// <summary>累计收到的击杀事件数。</summary>
    public int KilledCount { get; private set; }

    /// <summary>累计收到的攻击事件数。</summary>
    public int AttackedCount { get; private set; }

    /// <summary>曾在「命令队列已清空」时收到事件（= 派发发生在 Flush 之后）。</summary>
    public bool SawAfterFlush { get; private set; }

    /// <summary>曾在「命令队列仍有待提交」时收到事件（= 派发提前了，时序违规）。</summary>
    public bool SawBeforeFlush { get; private set; }

    /// <summary>一行摘要（只在诊断打印时调用）。</summary>
    public string Summary =>
        $"hit={HitCount} damage={DamageCount} killed={KilledCount} attacked={AttackedCount} afterFlush={SawAfterFlush}";

    /// <summary>构造并订阅四类战斗事件。</summary>
    /// <param name="bus">事件总线（非空）。</param>
    /// <param name="pendingCommands">命令队列待提交数来源（可选；宿主传 <c>() => world.Commands.PendingCount</c>）。</param>
    public CombatFeedbackDirector(EventBus bus, Func<int>? pendingCommands = null)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _pendingCommands = pendingCommands;
        _hitToken = _bus.Subscribe<HitEvent>(_ => OnHit());
        _damageToken = _bus.Subscribe<DamageApplied>(_ => OnDamage());
        _killedToken = _bus.Subscribe<ActorKilled>(_ => OnKilled());
        _attackedToken = _bus.Subscribe<ActorAttacked>(_ => OnAttacked());
    }

    private void OnHit()
    {
        HitCount++;
        ObserveFlush();
    }

    private void OnDamage()
    {
        DamageCount++;
        ObserveFlush();
    }

    private void OnKilled()
    {
        KilledCount++;
        ObserveFlush();
    }

    private void OnAttacked()
    {
        AttackedCount++;
        ObserveFlush();
    }

    private void ObserveFlush()
    {
        if (_pendingCommands is null)
        {
            return;
        }

        if (_pendingCommands() == 0)
        {
            SawAfterFlush = true;
        }
        else
        {
            SawBeforeFlush = true;
        }
    }

    /// <summary>取消全部订阅（重复调用幂等：token 退订是幂等的）。</summary>
    public void Dispose()
    {
        _bus.Unsubscribe(in _hitToken);
        _bus.Unsubscribe(in _damageToken);
        _bus.Unsubscribe(in _killedToken);
        _bus.Unsubscribe(in _attackedToken);
    }
}
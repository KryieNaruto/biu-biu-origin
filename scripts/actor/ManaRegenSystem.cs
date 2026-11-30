using System;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;

namespace Game.Actor;

/// <summary>
/// 法力回复系统：每个固定步按 <see cref="StatId.ManaRegenPerSec"/> 回复 <see cref="Mana.Current"/>，夹到 <see cref="Mana.Max"/>。
/// <para>
/// <b>为什么必须有</b>：法力只在施放时被扣、没有任何回复路径，冲刺（8 点）放十次后角色永久放不出技能 ——
/// 表里的 <c>ManaRegenPerSec</c> 也就成了无人读取的死数据列。回复是「所有角色」的事，不挂模块、无条件注册。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
public sealed class ManaRegenSystem : SystemBase, ISpanAction<Mana>
{
    private readonly IActorStatReader _stats;
    private readonly ISpanAction<Mana> _action;
    private Query _query = null!;
    private float _deltaTime;

    public ManaRegenSystem(IActorStatReader stats)
    {
        _stats = stats ?? throw new ArgumentNullException(nameof(stats));
        _action = this;
    }

    public override string Name => "ManaRegen";

    protected override void OnInitialize() => _query = World.Query<Mana>();

    protected override void OnExecute(float deltaTime)
    {
        _deltaTime = deltaTime;
        _query.ForEach<Mana>(in _action);
    }

    void ISpanAction<Mana>.Execute(Span<Mana> mana, int count)
    {
        for (int i = 0; i < count; i++)
        {
            ref Mana value = ref mana[i];
            float regen = _stats.Read(value.Owner, StatId.ManaRegenPerSec, 0f);
            if (regen <= 0f)
            {
                continue;
            }
            float next = value.Current + regen * _deltaTime;
            value.Current = next < value.Max ? next : value.Max;
        }
    }
}
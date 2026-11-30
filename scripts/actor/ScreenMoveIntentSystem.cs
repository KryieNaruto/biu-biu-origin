using System;
using System.Numerics;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Actor;

/// <summary>
/// 屏幕基移动：把「输入意图里的屏幕方向」旋成「世界方向」写进 <see cref="MoveIntent"/>。
/// <para>
/// <b>为什么这一步是系统而不是宿主逐实体补位</b>：宿主每帧只写一次相机基（<see cref="CameraFrame"/>），
/// 系统拿着两个世界向量把所有「玩家输入控制」的实体一起换算。宿主不再需要记住「哪些实体要驱动」，
/// 也不必在管线之前逐实体读组件 —— 新增一个受键鼠控制的实体，不需要改宿主。
/// </para>
/// <para>
/// <b>为什么朝屏幕上方用 <see cref="CameraFrame.Forward"/> 而不是相机的 -Z</b>：相机可能正俯视，
/// 此时 -Z 是竖直向下的，投影到地面会退化成零向量，按 W 就没有方向；而
/// <c>GlobalBasis.Y</c>（相机上方）的水平投影在任何俯角下都指向屏幕上方。
/// </para>
/// <para>
/// <b>只驱动 <see cref="ControlScheme.PlayerInput"/> 的实体</b>：AI / 脚本的 <see cref="MoveIntent"/>
/// 由它们自己的来源负责，这里覆盖会让「怪物与角色同源」变成两套相互打架的写入方。
/// </para>
/// <para>
/// <b>执行阶段</b>：<see cref="UpdateGroup.FixedUpdate"/>，且排在 <see cref="MoveAimSystem"/> 之前 ——
/// 本系统产出的速度必须在本固定步内立刻被解析成 <see cref="Velocity"/>。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(MoveAimSystem))]
[Module("move_standard")]
public sealed class ScreenMoveIntentSystem : SystemBase, ISpanAction<ActorIdentity, ActorIntent, MoveIntent>
{
    private readonly Entity _cameraFrameEntity;
    private Query _query = null!;
    private CameraFrame _frame;

    /// <summary>接口视图（自身）：避免 <c>in this</c> 把 class 装箱成只读副本。</summary>
    private readonly ISpanAction<ActorIdentity, ActorIntent, MoveIntent> _action;

    /// <summary>
    /// 本帧实际写出<u>非零</u>移动意图的实体数（调试/性能面板用）。
    /// <para>选择「非零才计数」而不是「被扫描的实体数」：后者对稳态恒等于玩家数量，看不出输入是否真的在动。</para>
    /// </summary>
    public int DrivenCount { get; private set; }

    /// <summary>构造。</summary>
    /// <param name="cameraFrameEntity">承载本帧相机基的实体（宿主每帧写一次）。</param>
    public ScreenMoveIntentSystem(Entity cameraFrameEntity)
    {
        _cameraFrameEntity = cameraFrameEntity;
        _action = this;
    }

    /// <inheritdoc />
    public override string Name => "ScreenMoveIntent";

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        _query = World.Query<ActorIdentity, ActorIntent, MoveIntent>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        if (_cameraFrameEntity.IsNone
            || !World.TryGet<CameraFrame>(_cameraFrameEntity, out CameraFrame frame)
            || frame.Valid == 0)
        {
            DrivenCount = 0;
            return;
        }

        _frame = frame;
        DrivenCount = 0;
        _query.ForEach<ActorIdentity, ActorIntent, MoveIntent>(_action);
    }

    /// <inheritdoc />
    void ISpanAction<ActorIdentity, ActorIntent, MoveIntent>.Execute(
        Span<ActorIdentity> identities,
        Span<ActorIntent> intents,
        Span<MoveIntent> moves,
        int count)
    {
        CameraFrame frame = _frame;
        for (int i = 0; i < count; i++)
        {
            if (identities[i].Control != ControlScheme.PlayerInput)
            {
                continue;
            }

            // Q16 → float。1/65536 是定点表示的还原系数（不是玩法数值）。
            const float FixedToFloat = 1f / 65536f; // arch-ok: Q16 定点还原系数
            float x = intents[i].MoveX * FixedToFloat;
            float y = intents[i].MoveY * FixedToFloat;

            Vector3 world = (frame.Right * x) + (frame.Forward * y);
            float worldLengthSquared = world.LengthSquared();
            if ((x * x) + (y * y) <= 0f || worldLengthSquared <= 0f)
            {
                // 没输入（或相机基退化）必须显式写零，否则会「松手后一直往原方向滑到底」。
                moves[i].Velocity = Vector3.Zero;
                moves[i].Magnitude = 0f;
                continue;
            }

            float worldLength = MathF.Sqrt(worldLengthSquared);
            moves[i].Velocity = world / worldLength;

            // 长度与方向解耦：摇杆半推 = 半速，键盘 = 满速（归一化后由 Magnitude 决定实际比例）。
            float intentLength = MathF.Sqrt((x * x) + (y * y));
            moves[i].Magnitude = intentLength > 1f ? 1f : intentLength;
            DrivenCount++;
        }
    }
}
using System;
using Game.Core;
using Game.Core.Skills;
using Godot;

namespace Game.Host.Control;

/// <summary>
/// 把引擎输入翻译成<u>意图</u>的适配器（宿主层唯一允许碰 <see cref="Input"/> 的地方，见 ECS.md J4）。
/// <para>
/// <b>为什么角色逻辑不能直接读 Input</b>：技能系统只认 <see cref="InputIntent"/>，
/// 因此同一套技能逻辑既能被键盘驱动、也能被 AI 或录制回放驱动。这条边界一旦破
/// （在系统里直接 <c>Input.IsActionPressed</c>），AI 与玩家就无法共用代码，
/// 而"怪物与角色同源"（需求⑤）正是靠共用代码实现的。
/// </para>
/// <para>
/// <b>槽位 → 物理按键的映射放在哪里</b>：映射不是玩法数值，是<u>操作方案</u>，
/// 因此用 Godot 的 InputMap action 名（<c>project.godot</c> 里配置，玩家可改键），
/// 本类只负责"action 名 → 槽位"的固定对应。
/// </para>
/// </summary>
public sealed class PlayerInputIntentSource : IIntentSource
{
    /// <summary>各槽位对应的 InputMap action 名（与 project.godot 的 [input] 段一致）。</summary>
    private readonly string?[] _actionOfSlot = new string?[SkillSlotExtensions.TableLength];

    /// <summary>瞄准轴 action 名（鼠标相对屏幕中心或手柄右摇杆）。</summary>
    private readonly string _aimAxisAction;

    /// <summary>移动轴动作名（空 = 用四个 WASD 方向动作拼）。</summary>
    private readonly string _moveAxisAction;

    /// <summary>
    /// 构造并绑定默认按键方案：Shift=冲刺、左键=攻击、Q=切换武器、R=独有技能、F=交互。
    /// </summary>
    public PlayerInputIntentSource()
        : this(
            aimAxisAction: "actor_aim",
            dash: "actor_dash",
            primaryAttack: "actor_primary_attack",
            weaponSwap: "actor_weapon_swap",
            signature: "actor_signature",
            interact: "actor_interact")
    {
    }

    /// <summary>
    /// 可替换 action 名的构造（手柄方案、测试、改键插件用）。
    /// <para>
    /// <paramref name="move"/> 是<b>方向向量</b>式的移动轴（与 WASD 的四个 <c>actor_move_*</c> 动作二选一）：
    /// 非空时优先用它，空串时退回四键拼装。训练房正是用「WASD → 方向向量」的脚本输入源，所以这里必须能选。
    /// </para>
    /// </summary>
    public PlayerInputIntentSource(
        string aimAxisAction,
        string dash,
        string primaryAttack,
        string weaponSwap,
        string signature,
        string interact,
        string move = "")
    {
        _aimAxisAction = aimAxisAction ?? string.Empty;
        _moveAxisAction = move ?? string.Empty;
        _actionOfSlot[(int)SkillSlot.Dash] = dash;
        _actionOfSlot[(int)SkillSlot.PrimaryAttack] = primaryAttack;
        _actionOfSlot[(int)SkillSlot.WeaponSwap] = weaponSwap;
        _actionOfSlot[(int)SkillSlot.Signature] = signature;
        _actionOfSlot[(int)SkillSlot.Interact] = interact;
    }

    /// <summary>上一帧的按下掩码（用来把"按住"转换成"本帧按下"）。</summary>
    private uint _previousPressed;

    /// <summary>
    /// 冒烟/回放用的强制输入（null = 用真实键鼠）。
    /// <para>
    /// <b>为什么放在意图源里而不是直接写组件</b>：<c>ActorIntentSystem</c> 每帧都会用
    /// <see cref="Poll"/> 的返回<u>整体覆盖</u>组件，任何在管线之前写进去的值都会被抹掉。
    /// 把覆盖点放在这里，等于"伪造一次键鼠采样"——下游（管线、技能、HUD）完全走真实路径，
    /// 所以它证明的东西和真的按了一下左键是同一件事。
    /// </para>
    /// </summary>
    private InputIntent? _forced;

    /// <summary>强制下一帧（及之后每帧）使用这组输入；<c>null</c> 恢复正常键鼠。</summary>
    public void ForceInput(InputIntent? forced)
    {
        _forced = forced;
        if (forced is null)
        {
            _previousPressed = 0;
        }
    }

    /// <summary>强制"瞄准 <paramref name="aim"/> 并按住左键"（冒烟开火用）。</summary>
    /// <param name="aim">瞄准方向（会被归一化）。</param>
    public void ForceAimAndPrimary(Vector3 aim)
    {
        Vector3 dir = aim.LengthSquared() > 0f ? aim.Normalized() : new Vector3(1f, 0f, 0f);
        uint mask = InputIntent.MaskOf(SkillSlot.PrimaryAttack);
        ForceInput(new InputIntent(mask, mask, ToFixed(dir.X), ToFixed(dir.Y), ToFixed(dir.Z)));
    }

    /// <summary>最近一次瞄准方向（鼠标离开窗口或轴为 0 时沿用，避免准心乱跳）。</summary>
    private Vector3 _lastAim = new Vector3(1f, 0f, 0f);

    /// <inheritdoc />
    public InputIntent Poll(int actorId)
    {
        if (_forced is InputIntent forced)
        {
            return forced;
        }

        uint held = 0;
        for (int slot = 1; slot < _actionOfSlot.Length; slot++)
        {
            string? action = _actionOfSlot[slot];
            if (!string.IsNullOrEmpty(action) && IsActionHeld(action!))
            {
                held |= InputIntent.MaskOf((SkillSlot)slot);
            }
        }

        // 边沿：本帧按下 = 本帧按住 - 上一帧按住。只在"刚按下"触发，防止按住刷技能。
        uint pressed = held & ~_previousPressed;
        _previousPressed = held;

        Vector3 aim = ReadAim();

        // 移动方向同样进意图（Q16 定点）：有移动轴时用轴，否则用四个 WASD 动作拼；
        // 两者都空 = 不想动（0 向量）。俯视角下「屏幕 → 世界」的换算由消费方（MoveAimSystem）拿着相机做。
        Vector2 move = ReadMove();
        // 方向用定点整数表达（Q16：±65536 = ±1.0），与 ECS 组件的 int 约定一致，避免 float 进组件。
        return new InputIntent(
            pressed,
            held,
            ToFixed(aim.X),
            ToFixed(aim.Y),
            ToFixed(aim.Z),
            ToFixed(move.X),
            ToFixed(move.Y));
    }

    /// <summary>
    /// 读移动输入（x = 右, y = 前，长度 ≤ 1）。
    /// <para>
    /// 有 <see cref="_moveAxisAction"/> 时用它（<c>actor_move</c> 的左右/上下四个轴动作），
    /// 否则逐个查 <c>actor_move_left/right/up/down</c> —— 后者是 WASD 的原生映射（上 = 前进）。
    /// </para>
    /// </summary>
    private Vector2 ReadMove()
    {
        if (!string.IsNullOrEmpty(_moveAxisAction))
        {
            Vector2 axis = ReadAxis(_moveAxisAction);
            return axis.LengthSquared() > 1f ? axis.Normalized() : axis;
        }

        float x = Axis(ActorMoveLeftAction, ActorMoveRightAction);
        // Axis(negative, positive) 的第一个参数是「负方向」。W 是正前，所以前/后两个动作的顺序要反过来，
        // 否则按 W 会得到 y = -1（屏幕上方变后方）。
        float y = Axis(ActorMoveBackAction, ActorMoveForwardAction);
        Vector2 comb = new Vector2(x, y);
        return comb.LengthSquared() > 1f ? comb.Normalized() : comb;
    }

    private static float Axis(string negative, string positive)
    {
        float v = 0f;
        if (IsActionHeld(positive))
        {
            v += 1f;
        }
        if (IsActionHeld(negative))
        {
            v -= 1f;
        }
        return v;
    }

    /// <summary>
    /// WASD 的四个方向动作名（<c>project.godot</c> 的输入映射）。
    /// <para>
    /// <b>动作名必须与 <c>project.godot</c> 完全一致</b>，否则 <c>InputMap.HasAction</c> 恒假、
    /// <c>IsActionHeld</c> 恒 false —— 输入静默失效（按键没反应，且不报任何错）。
    /// 本工程的上下映射是 <c>actor_move_up</c>(W) / <c>actor_move_down</c>(S)：上 = 前进、下 = 后退。
    /// </para>
    /// </summary>
    private const string ActorMoveLeftAction = "actor_move_left";

    private const string ActorMoveRightAction = "actor_move_right";

    private const string ActorMoveForwardAction = "actor_move_up";

    private const string ActorMoveBackAction = "actor_move_down";

    /// <summary>方向分量 → Q16 定点。</summary>
    private static int ToFixed(float value) => (int)MathF.Round(value * FixedOne);

    /// <summary>Q16 的 1.0。</summary>
    private const int FixedOne = 1 << 16; // arch-ok: Q16 定点表示法，不是玩法数值

    /// <summary>
    /// 每帧的边沿状态依赖"上一帧"，因此切换角色/暂停恢复时需要重置，否则会吞掉一次输入。
    /// </summary>
    public void Reset()
    {
        _previousPressed = 0;
        _lastAim = new Vector3(1f, 0f, 0f);
    }

    /// <summary>
    /// 读瞄准方向：优先鼠标在屏幕上的世界朝向，退化时用输入轴。
    /// <para>鼠标优先是因为俯视角射击的瞄准手感以鼠标为准；手柄右摇杆只在鼠标不动时接管。</para>
    /// </summary>
    private Vector3 ReadAim()
    {
        Vector2 axis = ReadAxis(_aimAxisAction);
        if (axis.LengthSquared() > AimDeadzoneSquared)
        {
            _lastAim = new Vector3(axis.X, 0f, axis.Y).Normalized();
        }
        return _lastAim;
    }

    /// <summary>轴死区（平方值）：手柄漂移不该让准心抖动。</summary>
    private const float AimDeadzoneSquared = 0.04f; // arch-ok: 手柄漂移死区，属操作方案不是玩法数值

    private static Vector2 ReadAxis(string action)
    {
        if (string.IsNullOrEmpty(action) || !HasAction(action))
        {
            return Vector2.Zero;
        }
        return Input.GetVector(
            string.Concat(action, "_left"),
            string.Concat(action, "_right"),
            string.Concat(action, "_up"),
            string.Concat(action, "_down"),
            AimDeadzoneSquared);
    }

    private static bool IsActionHeld(string action) => HasAction(action) && Input.IsActionPressed(action);

    private static bool HasAction(string action) => InputMap.HasAction(action);
}

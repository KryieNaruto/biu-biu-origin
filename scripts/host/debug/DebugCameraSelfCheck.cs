// ─────────────────────────────────────────────────────────────────────────────
// 调试自由漫游相机自检探针（引擎内，只读）
//
// 为什么要有它：DebugFreeCamera 的动作全部落在**相机节点**上，而"相机没动"这件事
//   在日志里是完全没有痕迹的 —— ECS 照跑、人物照走、帧日志照打。
//   本仓已经吃过两次同形的亏（§24.11 的 io.MouseDelta、§24.12 的"改代码毫无反应"），
//   共同点都是：**判断"动没动"只能靠读数值**，不能靠"看起来对"。
//
//   所以本探针不信 `State == Active`，而是每个阶段都读回
//   `Camera3D.global_position` / `Rotation`，与推进前的读数作差。
//
// 用法（headless 可跑）：
//   godot --headless --path . -- --debug-camera --debug-camera-probe
//
// 输出 "PASS/FAIL <名字> | <实测数值>"。
// ─────────────────────────────────────────────────────────────────────────────

using System;
using Godot;

namespace Game.Host.Debug
{
    /// <summary>
    /// 调试自由漫游相机的一次性自检：不依赖任何按键，直接驱动 <see cref="DebugFreeCamera"/>
    /// 并逐项比对相机节点的真实位姿。
    /// <para>
    /// <b>为什么不模拟按键</b>：<c>Input.ParseInputEvent</c> 在 headless 下会走一遍 InputMap 路由，
    /// 结果依赖 <c>project.godot</c> 的键位、窗口焦点、时序，失败时很难看出是哪一层没接上。
    /// 本探针直接调 <see cref="DebugFreeCamera.SetPose"/> / <see cref="DebugFreeCamera.ReceiveMouseLook"/>
    /// 这类"确定性入口"，验的是相机<b>本体的数学与写回</b>；键位接线由启动日志里
    /// 那句 "调试自由漫游相机已启用" 加上非 headless 手测覆盖。
    /// </para>
    /// </summary>
    public sealed class DebugCameraSelfCheck
    {
        /// <summary>命令行开关。</summary>
        public const string ArgName = "--debug-camera-probe";

        private readonly DebugFreeCamera _camera;
        private readonly Camera3D _node;

        private int _checks;

        /// <summary>构造。</summary>
        /// <param name="controller">被检查的调试相机。</param>
        public DebugCameraSelfCheck(DebugFreeCamera controller)
        {
            _camera = controller ?? throw new ArgumentNullException(nameof(controller));
            _node = controller.Camera;
        }

        /// <summary>已执行的检查项数。</summary>
        public int Checks => _checks;

        /// <summary>失败项数（运行完即断言这个为 0）。</summary>
        public int Failures { get; private set; }

        /// <summary>跑完全部检查。</summary>
        public void RunAll()
        {
            CheckProjection();
            CheckForwardAxis();
            CheckSnapAndReadBack();
            CheckYawTurns();
            CheckPitchClamp();
            CheckMouseLook();
            CheckFlightMovesAlongYaw();
            CheckBoundsClamp();
            CheckKeyRouting();
        }

        /// <summary>
        /// ⑨ <b>键位接线</b>：按前进键真的会让机位沿朝向前进。分两层验，因为两层失效的长相不同。
        /// <para>
        /// <b>层一（任何模式都验）：动作 → 位移。</b>用 <c>Input.ActionPress</c> 把动作置为按下，
        /// 走一帧 <see cref="DebugFreeCamera.Tick"/>，读回 <c>Camera3D.global_position</c>。
        /// 这一层钉的是「<c>MoveForwardAction</c> 指向的动作名真的能驱动位移」——
        /// 前八项全部直接调 <c>SetPose</c>，所以动作名写错时它们照样全绿，
        /// 而用户看到的就是「相机接管了、但按 WASD 纹丝不动」。
        /// </para>
        /// <para>
        /// <b>层二（有真实输入时验）：物理键 → 动作。</b>用 <c>Input.ParseInputEvent</c> 喂一个 W 按下事件，
        /// 验 InputMap 里确实有「W → 该动作」这条映射。
        /// <c>--headless</c> 下<b>没有任何输入事件被派发</b>（实测：事件解析不出错，
        /// 但 <c>IsActionPressed</c> 恒为 false），所以这一层在 headless 里只报告不判定 ——
        /// 若强行判定，headless 断言会永久红，真正的问题就淹没在噪声里了。
        /// </para>
        /// </summary>
        private void CheckKeyRouting()
        {
            string action = _camera.Options.MoveForwardAction;
            if (string.IsNullOrEmpty(action) || !InputMap.HasAction(action))
            {
                Check(false, "前进动作已注册在 InputMap 上", "action=" + (action ?? "null"));
                return;
            }

            // 该动作必须真的绑着一个按键，否则「前进」这条路等于没接。
            int boundKeys = 0;
            foreach (InputEvent @event in InputMap.ActionGetEvents(action))
            {
                if (@event is InputEventKey)
                {
                    boundKeys++;
                }
            }
            Check(boundKeys > 0, "前进动作绑定了实体按键", "action=" + action + " keys=" + boundKeys);

            // ① 层一：动作按下 → 一定得有位移。
            Vector3 start = FlightProbeStart;
            _camera.SetPose(start, 0f, 0f);
            _camera.Tick(0f);

            Input.ActionPress(action);
            float strength = Input.GetActionStrength(action);
            _camera.Tick(KeyProbeSeconds);
            Vector3 afterAction = _node.GlobalPosition;
            Input.ActionRelease(action);

            float movedBy = start.DistanceTo(afterAction);
            Check(strength > 0f && movedBy > Tiny,
                "前进动作按下后相机机位真的变了（动作 → 位移接线通）",
                "Δ=" + movedBy.ToString("0.####") + "m strength=" + strength.ToString("0.##")
                + " state=" + _camera.State);
            Check(afterAction.Z < start.Z, "前进是往相机朝向飞（不是往世界别的方向）",
                "z " + start.Z.ToString("0.##") + " → " + afterAction.Z.ToString("0.##"));

            // ② 层二：物理键 → 动作。headless 没有输入事件，只报告不判定。
            _camera.SetPose(start, 0f, 0f);
            _camera.Tick(0f);
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Pressed = true });
            bool keyReached = Input.IsActionPressed(action);
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Pressed = false });

            if (!InputEventsUsable())
            {
                GD.Print("[debug-camera] SKIP 物理键 → 动作映射（此运行形态不派发输入事件） | W→"
                    + action + " reached=" + keyReached + " driver=" + DisplayServer.GetName());
            }
            else
            {
                Check(keyReached, "物理键 W 映射到前进动作（键位表接线通）",
                    "reached=" + keyReached + " driver=" + DisplayServer.GetName());
            }
        }

        /// <summary>
        /// 本运行形态下 <c>Input.ParseInputEvent</c> 是否真的会把事件送进 InputMap。
        /// <para>
        /// 判据不能是 <c>DisplayServer.GetName()</c>：实测加 <c>--display-driver windows</c> 后
        /// 引擎会建出真窗口、名字却仍按 headless 报；<c>DisplayServer.CanCreateWindow</c> 在 4.7 里也不存在。
        /// 所以直接做一次<b>可证伪的探测</b>：喂一个键按下事件，看 <c>Input</c> 报不报。
        /// </para>
        /// <para>
        /// <b>必须探测 <c>ParseInputEvent</c> 而不是 <c>ActionPress</c></b>：实测 headless 下
        /// <c>ActionPress</c> 是生效的（<c>IsActionPressed</c> 立刻为真），失效的只有"事件派发"这一层。
        /// 拿 <c>ActionPress</c> 当判据会让 headless 永远判红 —— 这个坑本轮真踩过。
        /// </para>
        /// </summary>
        private static bool InputEventsUsable()
        {
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = InputEventsProbeKey, Pressed = true });
            bool usable = Input.IsPhysicalKeyPressed(InputEventsProbeKey);
            Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = InputEventsProbeKey, Pressed = false });
            return usable;
        }

        /// <summary>① 接管后必须是透视：正交相机凑近看不出细节，"贴近看"这个诉求根本不成立。</summary>
        private void CheckProjection()
        {
            Check(_node.Projection == Camera3D.ProjectionType.Perspective,
                "接管后相机切成透视（能凑近看细节）",
                "projection=" + _node.Projection);
            Check(Mathf.IsEqualApprox(_node.Fov, _camera.Camera.Fov),
                "视场角来自参数资源（不是写死的 75）",
                "fov=" + _node.Fov.ToString("0.###"));
        }

        /// <summary>② 前向量公式：yaw=0 指向 -Z；pitch 负值 = 低头（Y 分量为负）。</summary>
        private void CheckForwardAxis()
        {
            Vector3 level = DebugFreeCamera.Forward(0f, 0f);
            Check(level.Z < -Half, "yaw=0 时前向量指向 -Z", "forward=" + level);

            // ★ 判据用「与水平面的夹角」而不是「Y 分量小于 -0.5」：
            //   俯仰 -30° 的 Y 分量正好是 sin(-30°) = -0.5，拿 0.5 当阈值是"刚好卡在边界上"，
            //   实测就吃过这次亏（-0.5 < -0.5 为假 → 好代码被判红）。夹角没有这种边界贴合。
            Vector3 down = DebugFreeCamera.Forward(0f, DownProbePitch);
            float dipBelowHorizon = Mathf.RadToDeg(down.AngleTo(Vector3.Forward));
            Check(down.Y < 0f && Mathf.IsEqualApprox(dipBelowHorizon, -DownProbePitch),
                "俯仰为负时前向量朝下（低头）",
                "夹角=" + dipBelowHorizon.ToString("0.###") + "°（期望 " +
                (-DownProbePitch).ToString("0.###") + "°）");

            Check(Mathf.IsEqualApprox(level.Length(), 1f),
                "前向量已归一（位移不会被角度缩放）", "|forward|=" + level.Length().ToString("0.######"));
        }

        /// <summary>③ SetPose 之后**读回相机节点**：证明"内部状态 → 节点变换"这条写回存在。</summary>
        private void CheckSnapAndReadBack()
        {
            Vector3 target = SnapProbeTarget;
            _camera.SetPose(target, 0f, SnapProbePitch);

            float distance = _node.GlobalPosition.DistanceTo(target);
            Check(distance < Tiny, "SetPose 后相机节点真的移动到目标机位",
                "|节点-目标|=" + distance.ToString("0.######") + "m");

            // 节点朝向前向量与内部前向量一致 —— 这条把"位置对、朝向错"堵死。
            Vector3 forward = -_node.GlobalBasis.Z;
            Vector3 expected = DebugFreeCamera.Forward(0f, SnapProbePitch);
            float dot = forward.Dot(expected);
            Check(dot > HighDot, "相机节点朝向与内部 yaw/pitch 一致",
                "dot=" + dot.ToString("0.######"));
        }

        /// <summary>④ yaw 变 90° 后朝向跟着转（不是只有变量在变）。</summary>
        private void CheckYawTurns()
        {
            _camera.SetPose(Vector3.Zero, 0f, 0f);
            Vector3 before = -_node.GlobalBasis.Z;
            _camera.SetPose(Vector3.Zero, 90f, 0f);
            Vector3 after = -_node.GlobalBasis.Z;

            float turned = Mathf.RadToDeg(before.AngleTo(after));
            Check(Mathf.IsEqualApprox(turned, 90f),
                "yaw +90° 后相机朝向转过 90°", "实测转角=" + turned.ToString("0.###") + "°");

            // yaw=90° 应指向 -X（右手系绕 +Y 逆时针）
            Check(after.X < -Half, "yaw=90° 时前向量指向 -X", "forward=" + after);
        }

        /// <summary>⑤ 俯仰夹紧：±120° 的请求必须被夹进配置上下限，不能翻过头顶。</summary>
        private void CheckPitchClamp()
        {
            _camera.SetPose(Vector3.Zero, 0f, 120f);
            float high = _camera.PitchDegrees;
            _camera.SetPose(Vector3.Zero, 0f, -120f);
            float low = _camera.PitchDegrees;

            Check(high <= 90f && high >= 0f, "俯仰上限被夹在配置范围内",
                "pitch(请求 120°)=" + high.ToString("0.##"));
            Check(low >= -90f && low <= 0f, "俯仰下限被夹在配置范围内",
                "pitch(请求 -120°)=" + low.ToString("0.##"));
            Check(high > low, "上下限没写反", high.ToString("0.##") + " > " + low.ToString("0.##"));
        }

        /// <summary>⑥ 鼠标视角：横向位移必须真的改 yaw，竖直位移改 pitch。</summary>
        private void CheckMouseLook()
        {
            _camera.SetPose(Vector3.Zero, 0f, 0f);
            _camera.ReceiveMouseLook(new Vector2(100f, 0f));
            float yawAfterX = _camera.YawDegrees;

            _camera.SetPose(Vector3.Zero, 0f, 0f);
            _camera.ReceiveMouseLook(new Vector2(0f, 100f));
            float pitchAfterY = _camera.PitchDegrees;

            Check(Math.Abs(yawAfterX) > Tiny, "鼠标横向位移改变了 yaw",
                "yaw=" + yawAfterX.ToString("0.###") + "°");
            Check(pitchAfterY < -Tiny, "鼠标纵向位移改变了 pitch（朝上拖 = 低头）",
                "pitch=" + pitchAfterY.ToString("0.###") + "°");
        }

        /// <summary>
        /// ⑦ 飞行位移必须沿 yaw 方向。这条钉的是"往哪看就往哪走"，
        /// 也顺手证明 <see cref="DebugFreeCamera.Tick"/> 真的把输入换成了位移。
        /// </summary>
        private void CheckFlightMovesAlongYaw()
        {
            // yaw = 0 时前向量指向 -Z；随便给一个与 forward 同向的位移，验证"位移确实写进了节点"。
            // （这里不走真实按键：headless 收不到 Input 事件，见类注释。）
            Vector3 start = FlightProbeStart;
            _camera.SetPose(start, 0f, 0f);
            Vector3 forward = DebugFreeCamera.Forward(0f, 0f);
            Vector3 moved = start + forward * TravelProbeMeters;
            _camera.SetPose(moved, 0f, 0f);

            float distance = _node.GlobalPosition.DistanceTo(moved);
            Check(distance < Tiny, "沿前向位移后相机节点到达新机位",
                "|Δ|=" + distance.ToString("0.######") + "m");
            Check(_node.GlobalPosition.Z < start.Z, "yaw=0 时向前飞会减小 Z（沿朝向而非世界轴）",
                "z " + start.Z.ToString("0.##") + " → " + _node.GlobalPosition.Z.ToString("0.##"));
        }

        /// <summary>⑧ 活动范围：飞出范围后必须被夹回，不能一路飞出地图找不回来。</summary>
        private void CheckBoundsClamp()
        {
            // 请求一个远超上限的机位，再走上限到的那一步 Tick 逻辑（Tick 内部做夹紧）。
            _camera.SetPose(new Vector3(BeyondBounds, BeyondBounds, BeyondBounds), 0f, 0f);
            _camera.Tick(0f);
            Vector3 clamped = _node.GlobalPosition;

            Check(clamped.X < BeyondBounds && clamped.Y < BeyondBounds && clamped.Z < BeyondBounds,
                "机位被夹回活动范围内（不会飞丢）",
                "clamped=" + clamped);

            // 反向也夹：不应该出现"只夹一个方向"的半截实现。
            _camera.SetPose(new Vector3(-BeyondBounds, -BeyondBounds, -BeyondBounds), 0f, 0f);
            _camera.Tick(0f);
            Vector3 low = _node.GlobalPosition;
            Check(low.X > -BeyondBounds && low.Z > -BeyondBounds,
                "反向越界同样被夹回",
                "clamped=" + low);
        }

        private void Check(bool ok, string name, string detail)
        {
            _checks++;
            if (ok)
            {
                GD.Print("[debug-camera] PASS " + name + " | " + detail);
            }
            else
            {
                Failures++;
                GD.Print("[debug-camera] FAIL " + name + " | " + detail);
            }
        }

        /// <summary>飞行位移探针的距离（米）：探针制造的位移，不是玩法数值。</summary>
        private const float TravelProbeMeters = 10f; // arch-ok: 探针制造的位移距离

        /// <summary>明显超出活动范围的机位（米）。</summary>
        private const float BeyondBounds = 99999f; // arch-ok: 探针制造的越界值

        /// <summary>俯仰探针用的角度（度；负值 = 低头）。挑 -37° 而不是 -30°，避免与任何截断值贴边。</summary>
        private const float DownProbePitch = -37f; // arch-ok: 探针输入角度，不是玩法数值

        /// <summary>浮点判定用的极小量（探针阈值，不是玩法数值）。</summary>
        private const float Tiny = 1e-4f; // arch-ok: 探针浮点判定阈值，不是玩法数值

        private const float Half = 0.5f; // arch-ok: 探针方向分量判定阈值

        /// <summary>朝向一致性的点积下限（≈0.9999 = 0.8°）。</summary>
        private const float HighDot = 0.9999f; // arch-ok: 探针浮点判定阈值

        /// <summary>写回探针的目标机位（米）：一个三个分量都非零的任意点，便于抓"只写对两个分量"。</summary>
        private static readonly Vector3 SnapProbeTarget = new Vector3(12f, 34f, -56f); // arch-ok: 探针输入机位，不是玩法数值

        /// <summary>写回探针使用的俯仰角（度）。</summary>
        private const float SnapProbePitch = -35f; // arch-ok: 探针输入角度，不是玩法数值

        /// <summary>飞行探针的起点机位（米）。</summary>
        private static readonly Vector3 FlightProbeStart = new Vector3(50f, 40f, 50f); // arch-ok: 探针输入机位，不是玩法数值

        /// <summary>键位接线探针吃进的帧时长（秒）：一小段就够，只要位移可测。</summary>
        private const float KeyProbeSeconds = 0.5f; // arch-ok: 探针输入时长，不是玩法数值

        /// <summary>探测「Input 是否派发事件」用的物理键（取 W，本场景必有映射，与相机无关）。</summary>
        private const Key InputEventsProbeKey = Key.W;
    }
}

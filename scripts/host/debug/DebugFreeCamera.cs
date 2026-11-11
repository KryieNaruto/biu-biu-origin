using System;
using System.Globalization;
using Game.Core.Camera;
using Godot;

namespace Game.Host.Debug
{
    /// <summary>
    /// <b>调试自由漫游摄像机</b>：接管一把 <see cref="Camera3D"/>，用 WASD + QE 自由飞行、鼠标视角（或方向键转向）。
    /// <para>
    /// <b>为什么需要它</b>：地牢调试场景每帧把 <c>MainCamera</c> 钉在「中房占屏 200%」的正交取景上
    /// （见 <c>DungeonDebugScene.ApplyBoardFollow</c>），人物会话又自己推一套俯视跟随相机。
    /// 两套取景一起把镜头锁死在"俯视整层"，想贴近看一格墙、一颗子弹、一具敌人模型都做不到。
    /// 本类是**第三人称观察者**：一旦启用就<b>接管唯一 current 相机</b>，并把另外两套关掉。
    /// </para>
    /// <para>
    /// <b>状态机而不是一堆 bool</b>：<see cref="State"/> 只有四态
    /// （<see cref="DebugCameraState.Inactive"/> / <see cref="DebugCameraState.Active"/> /
    /// <see cref="DebugCameraState.Disabled"/> / <see cref="DebugCameraState.Stalled"/>），
    /// 因为"没启用"和"启用了但没输入"必须能被分别读出来 —— 前者是配置、后者是缺陷。
    /// </para>
    /// <para>
    /// <b>数值全部来自 <see cref="DebugCameraOptions"/></b>（规则4）：本类里没有任何"每秒 8 米"这类常量，
    /// 速度/灵敏度/上下限都是可被 <c>.tres</c> 覆盖的导出参数。
    /// </para>
    /// <para>
    /// <b>数学不在本类里</b>：前向量 / 一帧位移 / 角度归一并全部委托给
    /// <see cref="Game.Core.Camera.DebugFlight"/>（<c>scripts/core/Camera/</c>，零引擎依赖）。
    /// 本类只负责三件引擎侧的事：读 <c>Input</c>、写 <c>Camera3D</c>、把状态暴露给自检。
    /// 这样"按 A 往左飞"这类约定错误可以被裸用例钉死 —— 写在宿主里的话，
    /// 测试工程编不到（<c>scripts/host/**</c> 不参与编译），只能靠"看画面"。
    /// </para>
    /// <para>
    /// <b>为什么不写在 <c>_Input</c> 里</b>：本类只在宿主每帧 <see cref="Tick"/> 时读一次输入快照。
    /// 这样"这一帧到底有没有收到输入"是可断言的（<see cref="LastMoveInput"/>），
    /// 而事件回调式的写法在 headless / 无人值守自检里根本收不到任何事件，
    /// 只能靠"相机没动"去猜 —— 那正是本仓 §24.12「改代码毫无反应」那类静默失效的形状。
    /// </para>
    /// </summary>
    public sealed class DebugFreeCamera
    {
        /// <summary>调试摄像机的四种状态（见类型注释：不能把"没启用"和"启用但没动"混成一件事）。</summary>
        public enum DebugCameraState
        {
            /// <summary>本帧没有接管。</summary>
            Inactive = 0,

            /// <summary>已接管，且本帧收到了移动输入。</summary>
            Active = 1,

            /// <summary>已接管，但本帧没有任何移动输入（相机原地不动）。</summary>
            Disabled = 2,   // arch-ok: 状态机枚举成员序号，不是玩法数值

            /// <summary>已接管却读不到任何输入通道（键位没注册 = 接了但按不动）。</summary>
            Stalled = 3,   // arch-ok: 状态机枚举成员序号，不是玩法数值
        }

        private readonly Camera3D _camera;
        private readonly DebugCameraOptions _options;

        private Vector3 _position;
        private float _yawDegrees;
        private float _pitchDegrees;

        /// <summary>构造：相机必须非空 —— 本类的全部工作就是推动它。</summary>
        /// <param name="camera">被接管的相机（宿主已把它设为 current）。</param>
        /// <param name="options">漫游参数（速度/灵敏度/上下限/键位）。</param>
        /// <param name="initialPosition">启用时的初始机位。</param>
        /// <param name="initialYawDegrees">启用时的初始水平角（度，绕 +Y）。</param>
        /// <param name="initialPitchDegrees">启用时的初始俯仰角（度，负值 = 低头）。</param>
        public DebugFreeCamera(
            Camera3D camera,
            DebugCameraOptions options,
            Vector3 initialPosition,
            float initialYawDegrees,
            float initialPitchDegrees)
        {
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
            _options = options ?? throw new ArgumentNullException(nameof(options));

            _position = initialPosition;
            _yawDegrees = initialYawDegrees;
            _pitchDegrees = ClampPitch(initialPitchDegrees, _options);

            // 接管时切成透视：正交相机没法"贴近看细节"（近处不会放大），
            // 而调试漫游的第一诉求就是"凑近看"。
            _camera.Projection = Camera3D.ProjectionType.Perspective;
            _camera.Fov = _options.FovDegrees;
            ApplyToCamera();
        }

        /// <summary>本帧状态（由 <see cref="Tick"/> 写入）。</summary>
        public DebugCameraState State { get; private set; } = DebugCameraState.Inactive;

        /// <summary>本帧读到的移动输入（未归一化的世界方向长度 ≤ <see cref="MaxMoveInput"/>）。</summary>
        public Vector3 LastMoveInput { get; private set; }

        /// <summary>本帧读到的视角输入（方向键，单位 -1..1）。</summary>
        public Vector2 LastLookInput { get; private set; }

        /// <summary>累计的移动距离（米）—— 自检用它证明"相机真的飞了"，而不是只改了个标志位。</summary>
        public float TravelledMeters { get; private set; }

        /// <summary>当前机位（世界坐标）。</summary>
        public Vector3 Position => _position;

        /// <summary>当前水平角（度）。</summary>
        public float YawDegrees => _yawDegrees;

        /// <summary>当前俯仰角（度）。</summary>
        public float PitchDegrees => _pitchDegrees;

        /// <summary>被接管的相机节点。</summary>
        public Camera3D Camera => _camera;

        /// <summary>本实例的参数（键位名 / 速度 / 上下限）。自检要按<b>配置里的</b>动作名去验接线，不能自己抄一个。</summary>
        public DebugCameraOptions Options => _options;

        /// <summary>
        /// 一帧：读输入 → 推机位 → 写回相机节点。
        /// </summary>
        /// <param name="deltaSeconds">本帧时长（秒）。</param>
        /// <returns>本帧状态（也写进 <see cref="State"/>）。</returns>
        public DebugCameraState Tick(float deltaSeconds)
        {
            if (deltaSeconds < 0f)
            {
                deltaSeconds = 0f;
            }

            // ① 视角：方向键（不用鼠标 —— 本场景的鼠标是"瞄准方向"，抢过来会让人物瞄不准；
            //    鼠标视角交给 _UnhandledInput 在右键拖拽时才生效，见 ReceiveMouseLook）。
            Vector2 look = new Vector2(
                Axis(_options.LookLeftAction, _options.LookRightAction),
                Axis(_options.LookUpAction, _options.LookDownAction))
                * _options.KeyboardLookDegreesPerSecond * deltaSeconds;
            LastLookInput = look;
            _yawDegrees = WrapDegrees(_yawDegrees - look.X);
            _pitchDegrees = ClampPitch(_pitchDegrees - look.Y, _options);

            // ② 移动：WASD 沿相机朝向水平走，QE 沿世界竖直轴升降。
            float strafe = Axis(_options.MoveLeftAction, _options.MoveRightAction);
            float forward = Axis(_options.MoveBackwardAction, _options.MoveForwardAction);
            float rise = Axis(_options.MoveDownAction, _options.MoveUpAction);
            LastMoveInput = new Vector3(strafe, rise, forward);

            bool anyChannel = HasAnyChannel();
            DebugCameraState state;
            if (!anyChannel)
            {
                // 键位一个都没注册：这不是"玩家没按"，是"接了但按不动"，必须能读出来。
                state = DebugCameraState.Stalled;
            }
            else if (LastMoveInput == Vector3.Zero && LastLookInput == Vector2.Zero)
            {
                state = DebugCameraState.Disabled;
            }
            else
            {
                state = DebugCameraState.Active;

                // 位移算术在纯逻辑层（可裸测）：水平分量按 yaw 旋转、竖直分量不吃 yaw、速度 × 秒。
                bool boosted = !string.IsNullOrEmpty(_options.BoostAction)
                    && Input.IsActionPressed(_options.BoostAction);
                (float dx, float dy, float dz) = DebugFlight.Step(
                    _yawDegrees,
                    forward,
                    strafe,
                    rise,
                    _options.FlySpeed,
                    _options.BoostMultiplier,
                    boosted,
                    deltaSeconds);

                Vector3 before = _position;
                _position += new Vector3(dx, dy, dz);
                TravelledMeters += _position.DistanceTo(before);
            }

            ClampToBounds(ref _position, _options);
            ApplyToCamera();
            State = state;
            return state;
        }

        /// <summary>
        /// 鼠标视角（右键拖拽时由宿主从 <c>_UnhandledInput</c> 转进来）。
        /// <para>
        /// 刻意<b>不</b>在 <c>Input</c> 里直接读 <c>InputEventMouseMotion</c>：那样"鼠标相对位移"
        /// 会被引擎的捕获/居中设置悄悄清零（与 §24.11 记的 <c>io.MouseDelta</c> 坑同源），
        /// 而这里收到的是一份显式快照，自检可以照常喂假值。
        /// </para>
        /// </summary>
        /// <param name="relative">鼠标相对位移（像素）。</param>
        public void ReceiveMouseLook(Vector2 relative)
        {
            _yawDegrees = WrapDegrees(_yawDegrees - relative.X * _options.MouseLookDegreesPerPixel);
            _pitchDegrees = ClampPitch(_pitchDegrees - relative.Y * _options.MouseLookDegreesPerPixel, _options);
            ApplyToCamera();
        }

        /// <summary>直接设定机位与朝向（自检 / 命令行初始值用；不做平滑）。</summary>
        public void SetPose(Vector3 position, float yawDegrees, float pitchDegrees)
        {
            _position = position;
            _yawDegrees = WrapDegrees(yawDegrees);
            _pitchDegrees = ClampPitch(pitchDegrees, _options);
            ApplyToCamera();
        }

        /// <summary>把内部机位写成相机节点的全局变换（每帧与每次外部改动后都要调）。</summary>
        private void ApplyToCamera()
        {
            Vector3 forward = Forward(_yawDegrees, _pitchDegrees);
            // up 用世界 +Y：俯仰被夹在 <see cref="DebugCameraOptions.PitchMinDegrees"/>..Max 之内，
            // 永远到不了天顶，所以不会出现 forward ∥ up 的退化（那样 LookAt 会静默不写旋转矩阵）。
            _camera.GlobalPosition = _position;
            _camera.LookAt(_position + forward, Vector3.Up);
            _camera.Fov = _options.FovDegrees;
        }

        /// <summary>由 yaw/pitch 求单位前向量（pitch 负值 = 低头）。委托给 <see cref="DebugFlight.Forward"/>。</summary>
        public static Vector3 Forward(float yawDegrees, float pitchDegrees)
        {
            (float x, float y, float z) = DebugFlight.Forward(yawDegrees, pitchDegrees);
            return new Vector3(x, y, z);
        }

        private static float ClampPitch(float pitchDegrees, DebugCameraOptions options) =>
            DebugFlight.ClampPitch(pitchDegrees, options.PitchMinDegrees, options.PitchMaxDegrees);

        private static void ClampToBounds(ref Vector3 position, DebugCameraOptions options)
        {
            (float x, float y, float z) = DebugFlight.ClampToBox(
                position.X, position.Y, position.Z,
                options.MinX, options.MaxX,
                options.MinY, options.MaxY,
                options.MinZ, options.MaxZ);
            position = new Vector3(x, y, z);
        }

        /// <summary>角度归一到 (-180, 180]，避免长时间拖拽后数值无限增长。</summary>
        private static float WrapDegrees(float degrees) => DebugFlight.WrapDegrees(degrees);

        /// <summary>一对动作（负 / 正）的轴值。</summary>
        private static float Axis(string negativeAction, string positiveAction) =>
            DebugFlight.Axis(
                ActionStrength(negativeAction),
                ActionStrength(positiveAction));

        /// <summary>动作强度（动作未注册时返回 0，而不是抛）。</summary>
        private static float ActionStrength(string action) =>
            string.IsNullOrEmpty(action) ? 0f : Input.GetActionStrength(action);

        /// <summary>本类用到的键位里，有没有任意一个真的注册在 InputMap 上。</summary>
        private bool HasAnyChannel()
        {
            return HasAction(_options.MoveForwardAction)
                || HasAction(_options.MoveBackwardAction)
                || HasAction(_options.MoveLeftAction)
                || HasAction(_options.MoveRightAction)
                || HasAction(_options.MoveUpAction)
                || HasAction(_options.MoveDownAction)
                || HasAction(_options.LookLeftAction)
                || HasAction(_options.LookRightAction)
                || HasAction(_options.LookUpAction)
                || HasAction(_options.LookDownAction);
        }

        private static bool HasAction(string action) =>
            !string.IsNullOrEmpty(action) && InputMap.HasAction(action);

        /// <summary>给日志/自检用的一行摘要。</summary>
        public string Describe() => string.Concat(
            "state=", State.ToString(),
            " pos=", _position.X.ToString("0.00", CultureInfo.InvariantCulture),
            ",", _position.Y.ToString("0.00", CultureInfo.InvariantCulture),
            ",", _position.Z.ToString("0.00", CultureInfo.InvariantCulture),
            " yaw=", _yawDegrees.ToString("0.0", CultureInfo.InvariantCulture),
            " pitch=", _pitchDegrees.ToString("0.0", CultureInfo.InvariantCulture));
    }
}

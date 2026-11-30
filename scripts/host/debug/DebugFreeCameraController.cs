using Game.Core.Skills;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 自由漫游相机的开关控制器：在「会话的俯视跟随相机」与 <see cref="DebugFreeCamera"/> 之间切换。
/// <para>
/// <b>进入</b>：停用跟随相机 + 冻结玩家输入，构造一台从当前机位接管相机的自由相机；
/// <b>退出</b>：解冻输入、恢复跟随相机，并重新下发相机设置以<b>把投影从透视改回正交</b>
/// （<see cref="Game.Host.Presentation.TopDownCameraRig.SnapTo"/> 只写变换，不改投影）。
/// </para>
/// </summary>
public sealed class DebugFreeCameraController
{
    private readonly Camera3D _camera;
    private readonly DebugCameraOptions _options;
    private readonly CharacterSession _session;
    private DebugFreeCamera? _freeCamera;

    /// <summary>构造控制器（不立即接管相机，调用 <see cref="Toggle"/> 才切换）。</summary>
    /// <param name="camera">被接管的相机。</param>
    /// <param name="session">当前会话（停用跟随相机 / 冻结输入）。</param>
    /// <param name="options">漫游参数。</param>
    public DebugFreeCameraController(Camera3D camera, CharacterSession session, DebugCameraOptions options)
    {
        _camera = camera;
        _session = session;
        _options = options;
    }

    /// <summary>自由相机当前是否接管中。</summary>
    public bool IsActive => _freeCamera is not null;

    /// <summary>自由相机本帧状态（未启用时为 Inactive）。</summary>
    public DebugFreeCamera.DebugCameraState State =>
        _freeCamera?.State ?? DebugFreeCamera.DebugCameraState.Inactive;

    /// <summary>切换自由漫游相机：进入时停用跟随相机并冻结玩家输入，退出时恢复。</summary>
    public void Toggle()
    {
        if (_freeCamera is not null)
        {
            _freeCamera = null;
            _session.InputIntentSource.ForceInput(null);
            _session.ResumeFollowCamera();

            // SnapTo 只写变换；投影仍是自由相机切成的透视。下发一次设置触发 ApplyStaticProjection，
            // 把正交 + 可见高度重新写回相机节点。
            if (_session.CameraSettings is CameraRigSettings s)
            {
                _session.ApplyCameraSettings(s);
            }
            return;
        }

        _session.SuspendFollowCamera("debug 自由相机");
        // 冻结玩家输入：否则 WASD 同时驱动人物，自由相机和人物一起飞。
        _session.InputIntentSource.ForceInput(new InputIntent(0, 0, 0, 0, 0, 0, 0));

        _freeCamera = new DebugFreeCamera(
            _camera,
            _options,
            _camera.GlobalPosition,
            _camera.GlobalRotationDegrees.Y,
            _camera.GlobalRotationDegrees.X);
        _camera.MakeCurrent();
    }

    /// <summary>每帧推进（未启用时空操作）。</summary>
    /// <param name="deltaSeconds">本帧时长（秒）。</param>
    public void Tick(float deltaSeconds)
    {
        if (_freeCamera is not null)
        {
            _freeCamera.Tick(deltaSeconds);
        }
    }

    /// <summary>把宿主的鼠标相对位移转给自由相机（只在启用且右键按下时调用）。</summary>
    /// <param name="relative">鼠标相对位移（像素）。</param>
    public void ReceiveMouseLook(Vector2 relative) => _freeCamera?.ReceiveMouseLook(relative);
}
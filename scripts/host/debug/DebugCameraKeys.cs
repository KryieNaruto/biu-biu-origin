using System;
using Game.Host;
using Godot;

namespace Game.Host.Debug;

/// <summary>
/// 相机 / debug 面板的键盘调参入口（纯函数式：只读输入、改会话上的相机设置）。
/// <para>
/// <b>F3</b> 折叠面板；<b>[ ]</b> 视野 ±1m；<b>, .</b> 俯仰 ±5°；<b>; '</b> 偏航 ±5°；
/// <b>- =</b> 距离 ±1m；<b>0</b> 重置到启动时的设置。每个分支都夹到安全范围，避免调出退化相机。
/// </para>
/// </summary>
public static class DebugCameraKeys
{
    private const float OrthoStepMeters = 1f;
    private const float AngleStepDegrees = 5f;
    private const float DistanceStepMeters = 1f;
    private const float MinOrthoMeters = 2f;
    private const float MaxOrthoMeters = 80f;
    private const float MinPitchDegrees = 10f;
    private const float MaxPitchDegrees = 90f;
    private const float MinDistanceMeters = 2f;
    private const float MaxDistanceMeters = 60f;

    /// <summary>处理相机/面板调试键：F3 面板折叠、[ ] 视野、, . 俯仰、; ' 偏航、- = 距离、0 重置。</summary>
    /// <param name="key">按下的键（已保证 Pressed=true、Echo=false）。</param>
    /// <param name="session">当前会话（读/写相机设置）。</param>
    /// <param name="initial">启动时的相机设置（0 键重置到这里）。</param>
    /// <param name="panel">debug 面板（F3 折叠）。</param>
    /// <returns>true = 本键已被消费。</returns>
    public static bool TryHandle(InputEventKey key, CharacterSession session, in CameraRigSettings initial, DebugOverlayPanel? panel)
    {
        if (key.Keycode == Key.F3)
        {
            panel?.ToggleCollapsed();
            return panel is not null;
        }

        if (session.CameraSettings is not CameraRigSettings current)
        {
            return false;
        }

        CameraRigSettings next;
        switch (key.Keycode)
        {
            case Key.Bracketleft: next = With(current, ortho: current.OrthoHeight - OrthoStepMeters); break;
            case Key.Bracketright: next = With(current, ortho: current.OrthoHeight + OrthoStepMeters); break;
            case Key.Comma: next = With(current, pitch: current.PitchDegrees - AngleStepDegrees); break;
            case Key.Period: next = With(current, pitch: current.PitchDegrees + AngleStepDegrees); break;
            case Key.Semicolon: next = With(current, yaw: current.YawDegrees - AngleStepDegrees); break;
            case Key.Apostrophe: next = With(current, yaw: current.YawDegrees + AngleStepDegrees); break;
            case Key.Minus: next = With(current, distance: current.Distance - DistanceStepMeters); break;
            case Key.Equal: next = With(current, distance: current.Distance + DistanceStepMeters); break;
            case Key.Key0: session.ApplyCameraSettings(initial); return true;
            default: return false;
        }

        session.ApplyCameraSettings(next);
        return true;
    }

    /// <summary>在现有设置上只改给定字段，其余照抄，并夹到安全范围。</summary>
    private static CameraRigSettings With(in CameraRigSettings s,
        float? ortho = null, float? pitch = null, float? yaw = null, float? distance = null)
    {
        float o = Math.Clamp(ortho ?? s.OrthoHeight, MinOrthoMeters, MaxOrthoMeters);
        float p = Math.Clamp(pitch ?? s.PitchDegrees, MinPitchDegrees, MaxPitchDegrees);
        float y = yaw ?? s.YawDegrees;
        float d = Math.Clamp(distance ?? s.Distance, MinDistanceMeters, MaxDistanceMeters);

        return new CameraRigSettings(
            d, p, y, s.FollowSmoothTime, o, s.LookAheadRatio, s.LookAheadMaxMeters,
            s.FollowHeight, s.NearMeters, s.FarMeters, s.BoundsEnabled,
            s.BoundsMin, s.BoundsMax, s.BoundsPadding,
            s.LookAheadSmoothTime, s.LookAheadDeadZoneRatio, s.LookAheadMaxSpeed);
    }
}
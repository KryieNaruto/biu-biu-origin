using Godot;

namespace Game.Host.Debug
{
    /// <summary>
    /// 调试自由漫游摄像机的**全部可调参数**（规则4：本类之外的代码里不许出现这些数值）。
    /// <para>
    /// 从 <see cref="Resource"/> 派生，因此可以在场景 / <c>.tres</c> / Inspector 里改，
    /// 也可以在代码里 `new DebugCameraOptions()` 用默认值 —— 与 <c>DungeonOptions</c> / <c>GameViewOptions</c>
    /// 是同一套约定（数值走资源，不走常量）。
    /// </para>
    /// <para>
    /// <b>默认键位</b>：WASD 水平移动、Q 下降 / E 上升、Shift 加速、方向键转向、右键拖拽转视角。
    /// 这些**不是**新注册的 InputMap 动作，而是复用地牢调试场景已有的 <c>actor_move_*</c> /
    /// <c>actor_aim_*</c> / <c>actor_dash</c>：新增动作要改 <c>project.godot</c>（引擎维护文件），
    /// 而本场景的 WASD 本来就没被人物用（人物的移动是 WASD、瞄准是鼠标，转向复用方向键不冲突）。
    /// </para>
    /// </summary>
    [GlobalClass]
    public sealed partial class DebugCameraOptions : Resource
    {
        /// <summary>飞行速度（米/秒，基础）。</summary>
        [Export(PropertyHint.Range, "0.1,200,0.1")]
        public float FlySpeed { get; set; } = 12f;   // arch-ok: 可调资源默认值（.tres/Inspector 可覆盖），不是硬编码玩法数值

        /// <summary>按住 <see cref="BoostAction"/> 时的速度倍率。</summary>
        [Export(PropertyHint.Range, "1,20,0.1")]
        public float BoostMultiplier { get; set; } = 4f;   // arch-ok: 可调资源默认值（.tres/Inspector 可覆盖）

        /// <summary>方向键转向速度（度/秒）。</summary>
        [Export(PropertyHint.Range, "1,720,1")]
        public float KeyboardLookDegreesPerSecond { get; set; } = 90f;   // arch-ok: 可调资源默认值

        /// <summary>右键拖拽时鼠标灵敏度（度/像素）。</summary>
        [Export(PropertyHint.Range, "0.01,2,0.01")]
        public float MouseLookDegreesPerPixel { get; set; } = 0.15f;   // arch-ok: 可调资源默认值

        /// <summary>俯仰下限（度；负值 = 低头）。夹住是为了不翻过头顶。</summary>
        [Export(PropertyHint.Range, "-89,0,1")]
        public float PitchMinDegrees { get; set; } = -85f;   // arch-ok: 可调资源默认值

        /// <summary>俯仰上限（度）。</summary>
        [Export(PropertyHint.Range, "0,89,1")]
        public float PitchMaxDegrees { get; set; } = 85f;   // arch-ok: 可调资源默认值

        /// <summary>启用时的初始俯仰（度；负值 = 略微低头看地牢）。</summary>
        [Export(PropertyHint.Range, "-89,89,1")]
        public float InitialPitchDegrees { get; set; } = -35f;   // arch-ok: 可调资源默认值

        /// <summary>透视视场角（度）。</summary>
        [Export(PropertyHint.Range, "10,140,1")]
        public float FovDegrees { get; set; } = 70f;   // arch-ok: 可调资源默认值

        /// <summary>
        /// 起点高度（米）：实际取 <c>max(本值, 整层包围盒高度 × <see cref="StartHeightBoardRatio"/>)</c>，
        /// 让"单层小地图"和"多层大地图"都不会把相机埋进地板里。
        /// </summary>
        [Export(PropertyHint.Range, "1,200,0.5")]
        public float DefaultStartHeightMeters { get; set; } = 30f;   // arch-ok: 可调资源默认值

        /// <summary>起点高度相对整层包围盒高度的比例（见 <see cref="DefaultStartHeightMeters"/>）。</summary>
        [Export(PropertyHint.Range, "1,20,0.1")]
        public float StartHeightBoardRatio { get; set; } = 4f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：X 下限（米）。防止一路飞出地图后找不回来。</summary>
        [Export]
        public float MinX { get; set; } = -400f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：X 上限（米）。</summary>
        [Export]
        public float MaxX { get; set; } = 400f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：Y 下限（米）。</summary>
        [Export]
        public float MinY { get; set; } = 0.5f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：Y 上限（米）。</summary>
        [Export]
        public float MaxY { get; set; } = 120f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：Z 下限（米）。</summary>
        [Export]
        public float MinZ { get; set; } = -400f;   // arch-ok: 可调资源默认值

        /// <summary>活动范围：Z 上限（米）。</summary>
        [Export]
        public float MaxZ { get; set; } = 400f;   // arch-ok: 可调资源默认值

        /// <summary>前进 / 后退动作名。</summary>
        [Export]
        public string MoveForwardAction { get; set; } = "actor_move_up";

        /// <summary>后退动作名。</summary>
        [Export]
        public string MoveBackwardAction { get; set; } = "actor_move_down";

        /// <summary>左移动作名。</summary>
        [Export]
        public string MoveLeftAction { get; set; } = "actor_move_left";

        /// <summary>右移动作名。</summary>
        [Export]
        public string MoveRightAction { get; set; } = "actor_move_right";

        /// <summary>上升动作名（E）。</summary>
        [Export]
        public string MoveUpAction { get; set; } = "actor_aim_up";

        /// <summary>下降动作名（Q）。</summary>
        [Export]
        public string MoveDownAction { get; set; } = "actor_aim_down";

        /// <summary>左转动作名。</summary>
        [Export]
        public string LookLeftAction { get; set; } = "actor_aim_left";

        /// <summary>右转动作名。</summary>
        [Export]
        public string LookRightAction { get; set; } = "actor_aim_right";

        /// <summary>
        /// 抬头动作名。默认空 = 没有这个通道（抬头靠右键拖拽或 W 的 yaw 变化）。
        /// 空串是"明确没有"，与"忘了配"由 <c>DebugFreeCamera.HasAnyChannel</c> 的告警区分。
        /// </summary>
        [Export]
        public string LookUpAction { get; set; } = string.Empty;

        /// <summary>低头动作名。默认空，理由同上。</summary>
        [Export]
        public string LookDownAction { get; set; } = string.Empty;

        /// <summary>加速动作名（Shift）。</summary>
        [Export]
        public string BoostAction { get; set; } = "actor_dash";

        /// <summary>参数自检：范围写反 / 速度非正时当场报出来（静默接受坏配置等于没配置）。</summary>
        public void Validate()
        {
            if (FlySpeed <= 0f)
            {
                throw new System.ArgumentOutOfRangeException(nameof(FlySpeed), FlySpeed, "调试摄像机飞行速度必须为正。");
            }
            if (MinX >= MaxX || MinY >= MaxY || MinZ >= MaxZ)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(MinX), "调试摄像机的活动范围下限必须小于上限。");
            }
            if (PitchMinDegrees >= PitchMaxDegrees)
            {
                throw new System.ArgumentOutOfRangeException(
                    nameof(PitchMinDegrees), "调试摄像机的俯仰下限必须小于上限。");
            }
        }
    }
}

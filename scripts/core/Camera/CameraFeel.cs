using System;

namespace Game.Core.Camera;

/// <summary>
/// 相机手感数学：<b>零引擎依赖</b>的纯函数集合。
/// <para>
/// <b>为什么单独成文件、且禁止引用引擎命名空间</b>：见 <c>ECS.md</c> §10「分层守卫」——
/// <c>scripts/core/**</c> 必须能在<u>没有引擎的进程</u>里被编译与断言，否则「逻辑与渲染分离」当场破功。
/// 本类因此只用 <see cref="float"/> 与元组，不引用 <c>Vector3</c> / <c>Mathf</c> / <c>Node</c> 中的任何一个。
/// </para>
/// <para>
/// <b>为什么必须抽出来</b>：「帧率无关性」「无过冲」「死区连续」这些东西，
/// 只有在<u>纯步进函数</u>上逐帧推算轨迹才能被断言。挂一个相机节点跑 <c>_Process</c>
/// 是测不出 60fps 与 144fps 的轨迹差异的——帧调度本身就被引擎接管了。
/// 因此：<b>手感数学全在这里（纯、可测）</b>，宿主类只做「持有状态 + 写节点」。
/// </para>
/// </summary>
public static class CameraFeel
{
    // =========================================================================
    // 1. 临界阻尼弹簧（单轴）
    // =========================================================================

    /// <summary>
    /// 临界阻尼弹簧的<b>解析单步</b>（单轴）。
    /// <para>
    /// <b>系统</b>：<c>x'' = ω²(target - x) - 2ωx'</c>，<c>ω = 2 / smoothTime</c>（阻尼比 ζ = 1）。
    /// </para>
    /// <para>
    /// <b>推导</b>（用偏离量 <c>u = x - target</c>，避免误差量 <c>e = target - x</c> 的符号反复出错）：
    /// <c>u'' + 2ωu' + ω²u = 0</c>，初值 <c>u(0) = x - target</c>、<c>u'(0) = v</c>。
    /// ζ=1 时通解 <c>u(t) = (A + Bt)·exp(-ωt)</c>，其中
    /// <c>A = u(0)</c>、<c>B = u'(0) + ω·A</c>。于是
    /// <c>x(t) = target + (A + Bt)·r</c>、<c>v(t) = (B - ωA - ωB·t)·r</c>，<c>r = exp(-ωt)</c>。
    /// </para>
    /// <para>
    /// <b>为什么用解析解而不是显式欧拉</b>：<c>x += v·dt; v += a·dt</c> 在 <c>ω·dt &gt; 2</c> 时增益大于 1，
    /// 会指数发散（相机飞出去）。解析解对任意 dt <u>无条件稳定</u>——切窗口回来引擎给出 0.5s 的巨大 dt 也不炸。
    /// </para>
    /// <para>
    /// <b>为什么速度取自解析式而不是 <c>(x_next - x) / dt</c></b>：后者看似更"自洽"，实测会在起步段
    /// 交替输出 <c>161, 0, 150, 0, ...</c>——因为它把"位置被阻尼缩回的那部分"也当成了速度，
    /// 再喂回去就变成正反馈，最终发散。速度必须与位置来自<u>同一个解析解</u>。
    /// </para>
    /// <para>
    /// <b>手感三段</b>（从静止追一个静止目标，smoothTime = T，初距 e₀）：
    /// <b>① 起步</b>（0 ~ 0.3T）：速度从 0 起步、加速度近似恒定，速度近乎线性上升，
    /// 位置只挪了一点 —— 这点"犹豫"正是滑动感的来源，指数收敛没有它；
    /// <b>② 中段</b>（≈ 0.5T）：速度到峰值 <c>≈ 0.736·e₀/T</c>，位置已走完一半，画面明显"冲起来了"；
    /// <b>③ 到达</b>（1T ~ 2.5T）：速度按 <c>(1+ωt)exp(-ωt)</c> 衰减，位置渐近贴合，<u>绝不过冲</u>
    /// （ζ=1 的定义性质，实测 maxOver = 0）。
    /// </para>
    /// </summary>
    /// <param name="current">当前位置。</param>
    /// <param name="target">目标位置。</param>
    /// <param name="velocity">当前速度（单位/秒）。</param>
    /// <param name="smoothTime">平滑时间（秒，&gt; 0）。小于等于 0 表示硬锁。</param>
    /// <param name="deltaSeconds">本步时长（秒）。小于等于 0 表示不推进。</param>
    /// <returns>推进后的 (值, 速度)。</returns>
    public static (float value, float velocity) SmoothDampStep(
        float current, float target, float velocity, float smoothTime, float deltaSeconds)
    {
        // 硬锁：smoothTime 无效 = 策划要「完全跟随、不滑」。速度必须同时清零，
        // 否则下次切回弹簧时会把残留速度当成本步速度，凭空冲一下。
        if (!(smoothTime > 0f) || float.IsNaN(smoothTime))
        {
            return (target, 0f);
        }
        if (!(deltaSeconds > 0f) || float.IsNaN(deltaSeconds))
        {
            return (current, velocity);
        }

        float omega = OmegaCoefficient / smoothTime;
        float a = current - target;            // u(0)
        float b = velocity + omega * a;        // 由 u'(0) = velocity 推出
        float decay = MathF.Exp(-omega * deltaSeconds);

        float next = target + (a + b * deltaSeconds) * decay;
        float nextVelocity = (b - omega * a - omega * b * deltaSeconds) * decay;
        return (next, nextVelocity);
    }

    // =========================================================================
    // 2. 临界阻尼弹簧（XZ 平面）
    // =========================================================================

    /// <summary>
    /// <see cref="SmoothDampStep"/> 的 XZ 平面版：两个轴<u>各自独立</u>跑一个单轴弹簧。
    /// <para>
    /// <b>为什么两轴独立</b>：正交俯视相机的 X/Z 与世界轴对齐，玩家沿斜线移动时两轴分量互不影响；
    /// 各跑一轴 = 结果与「先走 X 再走 Z」无关（路径无关），且与单轴版共用同一份数学，行为可被同一组断言证明。
    /// </para>
    /// <para>
    /// 刻意<b>不提供 <c>Vector3</c> 重载</b>——那会把引擎类型拖进本文件，当场破坏「零引擎依赖」这条硬约束。
    /// </para>
    /// </summary>
    /// <param name="x">当前 X。</param>
    /// <param name="z">当前 Z。</param>
    /// <param name="targetX">目标 X。</param>
    /// <param name="targetZ">目标 Z。</param>
    /// <param name="vx">X 速度。</param>
    /// <param name="vz">Z 速度。</param>
    /// <param name="smoothTime">平滑时间（秒，&gt; 0）。小于等于 0 表示硬锁。</param>
    /// <param name="deltaSeconds">本步时长（秒）。</param>
    /// <returns>推进后的 (x, z, vx, vz)。</returns>
    public static (float x, float z, float vx, float vz) SmoothDampStepXZ(
        float x, float z, float targetX, float targetZ, float vx, float vz,
        float smoothTime, float deltaSeconds)
    {
        (float nx, float nvx) = SmoothDampStep(x, targetX, vx, smoothTime, deltaSeconds);
        (float nz, float nvz) = SmoothDampStep(z, targetZ, vz, smoothTime, deltaSeconds);
        return (nx, nz, nvx, nvz);
    }

    // =========================================================================
    // 3. 瞄准偏移的未平滑目标值（纯函数，无状态）
    // =========================================================================

    /// <summary>
    /// 盒式死区（box deadzone）下的瞄准偏移目标值（纯函数，水平面内，米）。
    /// <para>
    /// <b>为什么不再用「瞄准方向」当输入</b>：方向向量的模长恒为 1，模长里没有「光标离角色多远」
    /// 这个信息。旧实现把方向归一化后，死区永远被跨过、偏移恒等于封顶值 —— 光标一动，相机就以
    /// 固定幅度甩过去，这正是「晕」的来源。现在输入改为「光标相对角色的位移」，模长就是距离。
    /// </para>
    /// <para>
    /// <b>盒式死区</b>：把位移按半视野宽/高归一化后，两个轴<u>各自</u>先吃掉
    /// <paramref name="deadZoneRatio"/> 的死区，再对剩余部分做线性映射并在屏幕边缘达到封顶。
    /// 死区是矩形而不是圆：俯视射击里「原地小幅瞄准」是常态，矩形死区对水平/竖直的容忍度一致。
    /// 死区边界处输出为 0、向外连续增长，没有台阶。
    /// </para>
    /// <para>
    /// <b>封顶口径</b>：输出向量的<u>长度</u>不超过 <paramref name="maxMeters"/>（对角方向两轴同时
    /// 满值时会先按长度统一缩放，避免 √2 倍超限）。
    /// </para>
    /// </summary>
    /// <param name="cursorRightMeters">光标相对角色在「屏幕右」方向上的位移（米）。</param>
    /// <param name="cursorUpMeters">光标相对角色在「屏幕上」方向上的位移（米）。</param>
    /// <param name="halfWidthMeters">半视野宽（米）= 可见高度的一半 × 宽高比。</param>
    /// <param name="halfHeightMeters">半视野高（米）= 正交可见高度的一半。</param>
    /// <param name="deadZoneRatio">死区半宽（相对半视野的比例，0..1；0.45 = 屏幕中央 45% 的矩形）。</param>
    /// <param name="maxMeters">偏移封顶（米）；&lt;= 0 表示不偏移。</param>
    /// <returns>平滑前的 (offsetX, offsetZ)，单位米。</returns>
    public static (float offsetX, float offsetZ) LookAheadOffset(
        float cursorRightMeters,
        float cursorUpMeters,
        float halfWidthMeters,
        float halfHeightMeters,
        float deadZoneRatio,
        float maxMeters)
    {
        if (!(halfWidthMeters > 0f) || !(halfHeightMeters > 0f) || !(maxMeters > 0f)
            || float.IsNaN(cursorRightMeters) || float.IsNaN(cursorUpMeters))
        {
            return (0f, 0f);
        }

        float deadZone = deadZoneRatio > MaxRatio ? MaxRatio : (deadZoneRatio > 0f ? deadZoneRatio : 0f);
        float span = 1f - deadZone;
        if (!(span > 0f))
        {
            return (0f, 0f);   // 死区占满整个半视野 = 永久关闭偏移
        }

        float offsetX = AxisOverflow(cursorRightMeters / halfWidthMeters, deadZone, span, maxMeters);
        float offsetZ = AxisOverflow(cursorUpMeters / halfHeightMeters, deadZone, span, maxMeters);

        // 两轴各自可到 maxMeters，对角方向长度会到 maxMeters*√2；按向量长度统一封顶。
        float length = MathF.Sqrt(offsetX * offsetX + offsetZ * offsetZ);
        if (length > maxMeters)
        {
            float scale = maxMeters / length;
            offsetX *= scale;
            offsetZ *= scale;
        }

        return (offsetX, offsetZ);
    }

    /// <summary>单轴：吃掉死区后把剩余部分线性映射到 [0, maxMeters]，保留符号。</summary>
    /// <param name="normalized">该轴位移 / 半视野（1 = 屏幕边缘）。</param>
    /// <param name="deadZone">死区（0..1）。</param>
    /// <param name="span">1 - deadZone。</param>
    /// <param name="maxMeters">封顶。</param>
    private static float AxisOverflow(float normalized, float deadZone, float span, float maxMeters)
    {
        float magnitude = MathF.Abs(normalized);
        if (magnitude <= deadZone || float.IsNaN(magnitude))
        {
            return 0f;
        }

        float t = (magnitude - deadZone) / span;
        if (t > 1f)
        {
            t = 1f;
        }

        float value = t * maxMeters;
        return normalized < 0f ? -value : value;
    }

    // =========================================================================
    // 4. 参数换算
    // =========================================================================

    /// <summary>
    /// 「每秒速率」→「弹簧平滑时间」的换算：<c>smoothTime = 1 / ratePerSecond</c>。
    /// <para>
    /// <b>为什么需要换算</b>：数据层（Excel 镜头包）用「每秒收敛速率」这个策划友好的单位，
    /// 表现层用「平滑时间（秒）」这个物理单位。二者是倒数关系，在<u>边界上换算一次</u>，
    /// 两边各自保持自己最自然的语义（规则7：换镜头包只改数据，不改这里）。
    /// </para>
    /// </summary>
    /// <param name="ratePerSecond">每秒速率；小于等于 0 / NaN / 无穷时返回 <paramref name="fallbackSmoothTime"/>。</param>
    /// <param name="fallbackSmoothTime">速率无效时的保底平滑时间（秒）。</param>
    /// <returns>平滑时间（秒）。</returns>
    public static float SmoothTimeFromRate(float ratePerSecond, float fallbackSmoothTime)
    {
        if (!(ratePerSecond > 0f) || float.IsInfinity(ratePerSecond) || float.IsNaN(ratePerSecond))
        {
            return fallbackSmoothTime;
        }
        return 1f / ratePerSecond;
    }

    // =========================================================================
    // 5. 一阶指数收敛（保留：准星跟随 / HUD 数值滚动仍在用）
    // =========================================================================

    /// <summary>
    /// 指数收敛系数：<c>1 - exp(-rate * dt)</c>，夹到 [0,1]。rate 或 dt 非法时返回 1（硬锁）。
    /// <para>
    /// 相机跟随已改用临界阻尼弹簧，但<u>准星跟随</u>、<u>HUD 数值滚动</u>这类「无惯性、贴上去就行」
    /// 的场景仍应使用一阶平滑——二阶弹簧会给它们带来本不需要的过冲/延迟。
    /// </para>
    /// </summary>
    /// <param name="deltaSeconds">本帧时长。</param>
    /// <param name="rate">每秒收敛速率。</param>
    /// <returns>本帧应向目标推进的比例（0..1）。</returns>
    public static float Convergence(float deltaSeconds, float rate)
    {
        if (!(rate > 0f) || !(deltaSeconds > 0f) || float.IsNaN(rate) || float.IsNaN(deltaSeconds))
        {
            return 1f;
        }
        float t = 1f - MathF.Exp(-rate * deltaSeconds);
        return t < 0f ? 0f : (t > 1f ? 1f : t);
    }

    // =========================================================================
    // 6. 帧时长安全夹取与子步切分
    // =========================================================================

    /// <summary>单帧 dt 上限（秒）：切窗口 / 断点后引擎会给巨大 dt，不夹会让弹簧瞬移出地图。</summary>
    public const float MaxFrameSeconds = 0.1f;

    /// <summary>单子步 dt 上限（秒）：1/240s，保证任意帧率下子步都足够细。</summary>
    public const float MaxSubStepSeconds = 1f / 240f;

    /// <summary>把整帧 dt 夹进 [0, <see cref="MaxFrameSeconds"/>]；NaN / 负数返回 0。</summary>
    /// <param name="deltaSeconds">引擎给出的帧时长。</param>
    /// <returns>安全的本帧时长。</returns>
    public static float ClampFrameDelta(float deltaSeconds)
    {
        if (float.IsNaN(deltaSeconds) || deltaSeconds <= 0f)
        {
            return 0f;
        }
        return deltaSeconds > MaxFrameSeconds ? MaxFrameSeconds : deltaSeconds;
    }

    /// <summary>把一整帧 dt 拆成的子步数，保证每个子步不超过 <see cref="MaxSubStepSeconds"/>。</summary>
    /// <param name="deltaSeconds">整帧时长（秒）。</param>
    /// <returns>子步数（至少 1）。</returns>
    public static int SubStepCount(float deltaSeconds)
    {
        if (!(deltaSeconds > 0f) || float.IsNaN(deltaSeconds))
        {
            return 1;
        }
        int steps = (int)MathF.Ceiling(deltaSeconds / MaxSubStepSeconds);
        return steps < 1 ? 1 : steps;
    }

    // =========================================================================
    // 7. 子步速度限速
    // =========================================================================

    /// <summary>
    /// 把一步（子步）的位移与速度夹到最大速度。纯函数。
    /// <para>
    /// <b>为什么需要</b>：临界阻尼弹簧在「目标突然反向满幅」时峰值速度约
    /// <c>0.736 × 位移 / smoothTime</c>，可以让画面平移得比角色跑动还快 —— 玩家对「跑动时画面动」
    /// 有因果预期，对「没动、画面却在快速滑」没有，后者正是晕动的主要来源。夹住位移后，
    /// 相机最多以设定速度平移，观感变成「稳稳地跟过去」。
    /// </para>
    /// <para>
    /// 夹取后速度一并改写为实际位移 / dt，保证下一步弹簧读到的速度与真实运动一致。
    /// </para>
    /// </summary>
    /// <param name="fromX">本子步起点 X。</param>
    /// <param name="fromZ">本子步起点 Z。</param>
    /// <param name="x">弹簧给出的终点 X。</param>
    /// <param name="z">弹簧给出的终点 Z。</param>
    /// <param name="vx">弹簧给出的速度 X。</param>
    /// <param name="vz">弹簧给出的速度 Z。</param>
    /// <param name="maxSpeed">最大平移速度（米/秒）；&lt;= 0 表示不限速。</param>
    /// <param name="deltaSeconds">本子步时长（秒）。</param>
    /// <returns>限速后的 (x, z, vx, vz)。</returns>
    public static (float x, float z, float vx, float vz) LimitStepSpeed(
        float fromX, float fromZ, float x, float z, float vx, float vz,
        float maxSpeed, float deltaSeconds)
    {
        if (!(maxSpeed > 0f) || !(deltaSeconds > 0f))
        {
            return (x, z, vx, vz);
        }

        float maxDistance = maxSpeed * deltaSeconds;
        float dx = x - fromX;
        float dz = z - fromZ;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (!(distance > maxDistance))
        {
            return (x, z, vx, vz);
        }

        float scale = maxDistance / distance;
        dx *= scale;
        dz *= scale;
        return (fromX + dx, fromZ + dz, dx / deltaSeconds, dz / deltaSeconds);
    }

    // =========================================================================
    // 常量
    // =========================================================================

    /// <summary>临界阻尼系统的 ω 系数：ω = 系数 / smoothTime，ζ = 1 时取 2。</summary>
    private const float OmegaCoefficient = 2f; // arch-ok: 临界阻尼数学定义（ζ=1 时 ω=2/T），不是玩法数值

    /// <summary>比例上限（死区夹取用）。</summary>
    private const float MaxRatio = 1f; // arch-ok: 比例定义域上限
}

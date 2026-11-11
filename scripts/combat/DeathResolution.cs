using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>唯一的「置死」入口</b>（ARCH §26.6）：致命伤害、寿命到期、出界、主动回收，全部走这里。
/// <para>
/// <b>为什么必须是唯一入口</b>：此前"死亡"这件事没有落点 —— <c>Health.IsDead</c> 想被谁写就被谁写，
/// 于是"血量归零"与"寿命到期"两种完全不同的死法共用同一个 bool，击杀统计与死亡动画都没法区分。
/// 收成一个入口后：
/// </para>
/// <list type="number">
/// <item>任何一条致死路径都会**被迫写明原因**（<see cref="DeathCause"/> 的每个成员都必须有调用方，否则审计会红）；</item>
/// <item><c>IsDead</c> 只可能是 <c>true</c> 一次（同一帧多颗子弹只结算一次，见下面的早期返回）；</item>
/// <item>回放/统计不依赖"死亡后多久被销毁"——置死与销毁是两件事（§26.12-B2）。</item>
/// </list>
/// <para>
/// <b>为什么不在这里投递 <c>Commands.Destroy</c></b>：死亡之后还有事要发生（死亡动画、掉落、尸体。
/// 而且"扣血 → 置死 → 表现"的顺序必须可推理）。把销毁留给表现/回收系统，回放才不会因为回收时机而漂移。
/// </para>
/// </summary>
public static class DeathResolution
{
    /// <summary>
    /// 把实体标记为死亡（**主线程立即写**）。已经死过的实体不会重复写（返回 <c>false</c>）。
    /// </summary>
    /// <param name="world">世界。</param>
    /// <param name="target">目标实体（没有 <see cref="DeathState"/> 组件 ⇒ 它不该有生死，返回 false）。</param>
    /// <param name="cause">死亡原因（<see cref="DeathCause.None"/> 不允许：那是"未死"）。</param>
    /// <param name="killer">击杀者（<see cref="Entity.None"/> = 非他人击杀）。</param>
    /// <param name="step">死亡发生在第几步（0 表示"装配期/首帧前"；调用方通常传世界步计数）。</param>
    /// <returns>本次是否**首次**判定死亡。</returns>
    public static bool Kill(World world, Entity target, DeathCause cause, Entity killer, int step = 0)
    {
        if (world is null)
        {
            throw new System.ArgumentNullException(nameof(world));
        }
        return MarkDead(world, target, cause, killer, step);
    }

    /// <summary>
    /// 帧末命令版本的置死（遍历期间用）：走 <c>Commands.Set</c>，帧末统一提交。
    /// <para>
    /// 为什么需要两版：伤害结算发生在 <c>HitBuffer</c> 消费阶段（可以安全地直接写），
    /// 而推进系统在 chunk 遍历里（不能改结构，要走命令）。两个入口写的是**同一个**
    /// <see cref="NewDeathState"/> 逻辑，所以不变量只有一份。
    /// </para>
    /// </summary>
    public static void KillDeferred(CommandBuffer commands, Entity target, DeathCause cause, Entity killer, int step = 0)
    {
        if (commands is null)
        {
            throw new System.ArgumentNullException(nameof(commands));
        }
        commands.Set(target, NewDeathState(target, cause, killer, step));
    }

    /// <summary>
    /// 「未死」的初值（装配期用；也给了"复活 = 新建实体"这条纪律一个明确的起点）。
    /// </summary>
    public static DeathState Alive(Entity owner) => new DeathState
    {
        Owner = owner,
        IsDead = false,
        Cause = DeathCause.None,
        DiedStep = DeathState.NotDead,
        Killer = Entity.None,
    };

    private static bool MarkDead(World world, Entity target, DeathCause cause, Entity killer, int step)
    {
        if (cause == DeathCause.None)
        {
            // 「置死」必须写明死因：None 是"未死"的取值，用它置死会让 IsDead/Cause 的不变量当场裂开。
            throw new GameEcsException(string.Concat(
                "DeathResolution.Kill 收到 DeathCause.None：它表示「未死」，不能用来置死实体 ", target.ToString(), "。"));
        }
        if (!world.TryGet(target, out DeathState state))
        {
            return false;
        }
        if (state.IsDead)
        {
            // 终态只写一次（§26.2.4-c 不变量④）。
            return false;
        }

        world.Set(target, NewDeathState(target, cause, killer, step));
        return true;
    }

    private static DeathState NewDeathState(Entity target, DeathCause cause, Entity killer, int step) => new DeathState
    {
        Owner = target,
        IsDead = true,
        Cause = cause,
        // 步计数从 1 起：0 留给"未死"（§26.8 的显式「无」取值表）。
        DiedStep = step > 0 ? step : 1,
        Killer = killer,
    };
}

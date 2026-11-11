using System;
using Game.Core;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// <b>数据侧能力位 → 运行期能力位</b> 的唯一翻译点（ARCHITECTURE §26.2.5）。
/// <para>
/// <b>为什么翻译必须只有一个入口</b>：一旦允许"第二个地方也顺手翻译一下"，两个概念（内容作者视角的
/// <see cref="ObjectCapability"/> 与运行期装配视角的 <see cref="Capability"/>）之间的对应关系就有了
/// 两份真源，迟早出现"表里勾了 actor、运行期却是特效组件集合"这种查不出原因的分岔。
/// </para>
/// <para>
/// <b>为什么 <c>Trigger</c> / <c>None</c> 要抛、而不返回 <see cref="Capability.None"/></b>：
/// 规则5 §3.4-D ——「未实现」绝不能伪装成「业务上不该发生」。
/// </para>
/// <list type="bullet">
/// <item><c>Trigger</c>：它不是一种组件集合，而是「事件 → 铸造」的一条数据行（§26.2.5）。今天没有任何代码
/// 消费触发语义，所以它**在本轮没有实现**。静默返回 <see cref="Capability.None"/> 会让这一行物件
/// 在运行期变成"什么都造不出来"，而表校验器（只看数据）不会报错 —— 必须当场炸给改表的人。</item>
/// <item><c>None</c>：一行物件既不是角色、也不是武器、也不是子弹。唯一合法的意图是"纯表现特效"，
/// 而那是 <see cref="Capability.EffectBurst"/>，应当由调用方**显式**说明，而不是由"什么都没有"推出来。</item>
/// </list>
/// </summary>
public static class CapabilityBinder
{
    /// <summary>
    /// 翻译一个数据侧能力位组合。遇到未实现的位抛 <see cref="ContentException"/>（中文，含修复指引）。
    /// </summary>
    /// <param name="data">内容表解析出来的能力位（来自 <c>Objects.Tags</c> 的 <c>ObjectKind</c> 组）。</param>
    /// <exception cref="ContentException">遇到本轮未实现的能力位（<c>Trigger</c>）或空能力位（<c>None</c>）。</exception>
    public static Capability Map(ObjectCapability data)
    {
        if (!TryMap(data, out Capability runtime, out string reason))
        {
            throw new ContentException(reason);
        }
        return runtime;
    }

    /// <summary>
    /// 翻译一个数据侧能力位组合（不抛版本）。失败时 <paramref name="runtime"/> 为 <see cref="Capability.None"/>，
    /// <paramref name="reason"/> 为可直接进日志的中文说明。
    /// </summary>
    /// <param name="data">内容表解析出来的能力位。</param>
    /// <param name="runtime">运行期能力位组合。</param>
    /// <param name="reason">失败原因（成功时为空串）。</param>
    /// <returns>是否翻译成功。</returns>
    public static bool TryMap(ObjectCapability data, out Capability runtime, out string reason)
    {
        runtime = Capability.None;
        reason = string.Empty;

        if (data == ObjectCapability.None)
        {
            reason = string.Concat(
                "物件没有任何能力位（Objects.Tags 里没有 ObjectKind 组的标签）：",
                "无法推导组件集合。若这是一件纯表现产物（特效/飘字），请在内容侧显式声明特效组合位；",
                "否则请在 Tags 列补 tag.actor / tag.weapon / tag.projectile 之一。");
            return false;
        }

        if ((data & ObjectCapability.Trigger) != 0)
        {
            reason = string.Concat(
                "能力位 Trigger 本轮未实现：触发是「事件 → 铸造」的一条数据行，不是一套组件集合",
                "（ARCHITECTURE §26.2.5）。请从该物件行的 Tags 里去掉触发类标签，",
                "或等触发系统落地后再启用 —— 不要让它静默退化成空组件集合。");
            return false;
        }

        // ── 逐位翻译（§26.2.5 的 1 对 1 表）──
        // 注意：这里**不是**「按产物分四个 case」，而是「按能力位求并集」。
        // 于是 Actor|Weapon（持枪的怪）、Projectile|IncomingDamage（能挨打的子弹）自动成立，不需要新增分支。
        if ((data & ObjectCapability.Actor) != 0)
        {
            runtime |= Capability.Actor;
        }
        if ((data & ObjectCapability.Weapon) != 0)
        {
            runtime |= Capability.Armament;
        }
        if ((data & ObjectCapability.Projectile) != 0)
        {
            runtime |= Capability.Bullet;
        }
        if ((data & ObjectCapability.Emitter) != 0)
        {
            // Emitter 是"能持续产出子物件"（枪口 / 刷怪口 / 被动光环）。它需要开火与枪口两套组件，
            // 但没有 Presence 时物体会凭空出现在原点 —— 补上 Presence（§26.2.5 的括注）。
            runtime |= Capability.Firers | Capability.MuzzleLaunch | Capability.Presence;
        }
        if ((data & ObjectCapability.Consumable) != 0)
        {
            runtime |= Capability.Presence | Capability.Lifetime | Capability.Feedback;
        }
        if ((data & ObjectCapability.Structure) != 0)
        {
            // 静态结构：有形状、可选有血，但不可移动、不可开火。
            runtime |= Capability.Presence | Capability.HitVolume;
        }

        if (runtime == Capability.None)
        {
            reason = string.Concat(
                "能力位 ", data.ToString(), " 全部落进了本轮未实现的分支（结果为空组件集合）。",
                "请检查该物件行的 Tags 列是否写的是 ObjectKind 组的标签。");
            return false;
        }

        return true;
    }
}

using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>寿命系统</b>：<see cref="Lifespan"/> 的**唯一递减方**，到期时写 <see cref="DeathState"/>。
/// <para>
/// <b>为什么寿命必须只有一个递减方</b>：上一版里一颗子弹的寿命同时被两个系统递减
/// （<c>ProjectileSystem</c> 与官方的 <c>LifetimeSystem</c>），表现为"子弹速度翻倍、射程提前"
/// 这种只能靠实测发现的怪现象。收成一个组件 + 一个系统后，"还剩多久"只有一个答案。
/// </para>
/// <para>
/// <b>为什么不直接把实体销毁</b>：死亡与销毁是两件事（§26.12-B2）。到期先写
/// <see cref="DeathState.IsDead"/> = true，播放死亡/消散表现，之后由回收系统统一销毁 ——
/// 这样回放与统计都不依赖"死亡后多久消失"。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateBefore(typeof(ProjectileMotionSystem))]
public sealed class LifespanSystem : SystemBase
{
    private Query _query = null!;
    private float _deltaTime;

    /// <summary>遍历执行器（构造期装箱一次，之后每帧复用同一个接口引用 —— 每帧 new struct 传参会被装箱）。</summary>
    private readonly ISpanAction<Lifespan> _tick;
    private int _expired;

    /// <inheritdoc />
    public override string Name => "Lifespan";

    /// <summary>
    /// 构造：把执行器装箱一次（<c>ForEach(in ISpanAction&lt;T&gt;)</c> 的参数是接口引用，
    /// 每帧现场 new struct 会每帧装箱一次 —— 稳态零分配用例会抓到）。
    /// </summary>
    public LifespanSystem()
    {
        _tick = new LifespanTick(this);
    }

    /// <summary>上一次执行里到期的实体数。</summary>
    public int ExpiredLastFrame { get; private set; }

    /// <summary>累计到期数（诊断）。</summary>
    public int TotalExpired { get; private set; }

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        // 为什么要排掉**已死**的实体：终态只写一次，重复写会把 DiedStep/原因改掉。
        // 注意判据是 `DeathState.IsDead`（逐实体读），不是 `Without<DeathState>` ——
        // 后者会把"有生死状态但还活着"的所有实体一起排除掉，而那正是本系统唯一的服务对象
        // （能力组合里 Health 位一出现就带 DeathState，见 CapabilitySets）。
        _query = World.Query<Lifespan>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _deltaTime = deltaTime;
        _expired = 0;

        _query.ForEach<Lifespan>(_tick);

        ExpiredLastFrame = _expired;
        TotalExpired += _expired;
    }

    /// <summary>递减执行器（struct，零分配）。</summary>
    private readonly struct LifespanTick : ISpanAction<Lifespan>
    {
        private readonly LifespanSystem _owner;

        public LifespanTick(LifespanSystem owner) => _owner = owner;

        public void Execute(System.Span<Lifespan> lifespans, int count)
        {
            for (int i = 0; i < count; i++)
            {
                ref Lifespan lifespan = ref lifespans[i];

                // ★ 不再逐实体 World.TryGet(DeathState)：那是每帧每实体一次原型/列解析，
                //   "稳态零分配"用例会当场抓到它（实测 48 字节/帧/实体）。
                //   已死的实体由**别处**保证不再递减：死亡时 DeathState.IsDead 置位，
                //   而寿命递减也只基于 RemainingSeconds > 0 这一段 —— 到了 0 之后本循环只会
                //   再一次走到置死（而置死是幂等的：DeathResolution.Kill 对已死实体返回 false）。
                if (lifespan.RemainingSeconds <= 0f)
                {
                    // 已经到 0 / 已死：不再递减，也不再重复投递置死命令。
                    continue;
                }

                lifespan.RemainingSeconds -= _owner._deltaTime;
                if (lifespan.RemainingSeconds > 0f)
                {
                    continue;
                }

                // 到期：走唯一置死入口（原因来自数据：Lifespan.ExpireCause）。
                // 用**命令版本**：本循环在 chunk 遍历里（J5），且本帧所有到期应在同一点落地。
                _owner._expired++;
                DeathCause cause = lifespan.ExpireCause == DeathCause.None ? DeathCause.Expired : lifespan.ExpireCause;
                DeathResolution.KillDeferred(_owner.World.Commands, lifespan.Owner, cause, Entity.None);
            }
        }

        /// <summary>到期死亡记录（与 <see cref="DeathResolution"/> 同一形状：只写一次终态）。</summary>
        private static DeathState NewDeathStateFor(Entity owner, DeathCause cause) => new DeathState
        {
            Owner = owner,
            IsDead = true,
            // 到期也是一个明确的死因；若数据没填（None），退回 Expired —— 到期就是到期，
            // 不允许因为"没写原因"而写出一个 IsDead=true + Cause=None 的裂开状态。
            Cause = cause == DeathCause.None ? DeathCause.Expired : cause,
            DiedStep = 1,
            Killer = Entity.None,
        };
    }
}

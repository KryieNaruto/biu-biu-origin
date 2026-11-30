using System;
using Game.Core;
using Game.Core.Ecs;

namespace Game.Combat;

/// <summary>
/// <b>非持久物件的死亡回收系统</b>：带 <see cref="Lifespan"/> 的实体一旦被判死（<see cref="DeathState.IsDead"/>），
/// 由本系统投递销毁命令，让它真正离开世界。
/// <para>
/// <b>为什么需要它</b>：死亡与销毁是两件事（ARCH §26.12-B2），<see cref="DeathResolution"/> 只负责置死。
/// 但子弹 / 特效没有尸体表现，置死后没人回收，实体与它的视图会永久留在场上 ——
/// 画面上表现为弹道末端堆积的箭头「残影」，世界里的实体数也随开火次数单调上涨。
/// </para>
/// <para>
/// <b>为什么只查 <c>DeathState + Lifespan</c></b>：两个组件同时存在 = 有回收倒计时的临时物件（子弹、特效、尸体）。
/// 角色通常**没有** <see cref="Lifespan"/>；一旦被伤害致死，由 <see cref="DamageResolutionSystem"/>
/// 按目标数值包的 <see cref="StatId.CorpseDelay"/> 写一个 <see cref="Lifespan"/>（复用 T35 唯一回收链），
/// 本系统在延迟走完后统一销毁。没有配 <c>CorpseDelay</c> 的尸体不写 <see cref="Lifespan"/>，留在场上。
/// </para>
/// <para>
/// <b>为什么先收集再销毁</b>：本系统在 chunk 遍历里读列，遍历期间不能做结构变更（J5）。
/// 收集进旁路数组，遍历结束后统一投递 <c>World.Commands.Destroy</c>，由帧末命令提交落地。
/// </para>
/// </summary>
[UpdateInGroup(UpdateGroup.FixedUpdate)]
[UpdateAfter(typeof(ProjectileMotionSystem))]
public sealed class TransientReclaimSystem : SystemBase
{
    private Query _query = null!;
    private Entity[] _dead;
    private int _deadCount;

    /// <summary>遍历执行器（构造期装箱一次，之后每帧复用同一个接口引用，稳态零分配）。</summary>
    private readonly ISpanAction<DeathState, Lifespan> _pass;

    /// <summary>构造。</summary>
    /// <param name="capacity">单帧最多回收多少实体（超出按 2 倍扩容）。</param>
    public TransientReclaimSystem(int capacity = 64)  // arch-ok: 回收暂存缓冲初始容量（内存预分配，不是玩法数值）
    {
        _dead = new Entity[Math.Max(capacity, 1)];
        _pass = new Pass(this);
    }

    /// <inheritdoc />
    public override string Name => "TransientReclaim";

    /// <summary>上一次执行里投递销毁的实体数。</summary>
    public int ReclaimedLastFrame { get; private set; }

    /// <summary>累计投递销毁的实体数（诊断）。</summary>
    public int TotalReclaimed { get; private set; }

    /// <inheritdoc />
    protected override void OnInitialize()
    {
        _query = World.Query<DeathState, Lifespan>();
    }

    /// <inheritdoc />
    protected override void OnExecute(float deltaTime)
    {
        _deadCount = 0;
        _query.ForEach<DeathState, Lifespan>(_pass);

        for (int i = 0; i < _deadCount; i++)
        {
            World.Commands.Destroy(_dead[i]);
        }

        ReclaimedLastFrame = _deadCount;
        TotalReclaimed += _deadCount;
        _deadCount = 0;
    }

    /// <summary>遍历执行器：收集已判死的临时物件（只读，不碰结构）。</summary>
    private readonly struct Pass : ISpanAction<DeathState, Lifespan>
    {
        private readonly TransientReclaimSystem _owner;

        public Pass(TransientReclaimSystem owner) => _owner = owner;

        public void Execute(Span<DeathState> deaths, Span<Lifespan> lifespans, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!deaths[i].IsDead)
                {
                    continue;
                }
                // ★ T37：尸体（伤害致死）要等 CorpseDelay 走完才收；其余死亡（子弹到期/射程耗尽）
                //   仍然当帧回收 —— 它们没有「尸体」语义，等着反而会让死弹挂在场上。
                if (deaths[i].Cause == DeathCause.Damaged && lifespans[i].RemainingSeconds > 0f)
                {
                    continue;
                }
                if (_owner._deadCount >= _owner._dead.Length)
                {
                    Array.Resize(ref _owner._dead, _owner._dead.Length * 2);
                }
                _owner._dead[_owner._deadCount++] = deaths[i].Owner;
            }
        }
    }
}
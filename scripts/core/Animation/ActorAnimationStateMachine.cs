namespace Game.Core.Animation;

/// <summary>
/// 角色的<b>表现动画状态</b>（只服务视图层，不参与任何玩法结算）。
/// <para>
/// 顺序不是随意的：下标同时用作 <c>ClipNames</c> 的下标（见 <c>ActorAnimationDirector</c>），
/// 改动成员顺序会让「状态 → 动画片段」的映射整片错位。新增状态请追加在末尾，并同步片段名表。
/// </para>
/// </summary>
public enum ActorAnimState : byte
{
	/// <summary>待机（不动、不打、不挨打、没死）。</summary>
	Idle = 0,

	/// <summary>移动（速度超过阈值）。</summary>
	Run = 1,

	/// <summary>攻击（武器处于前摇/判定/后摇任一阶段）。</summary>
	Attack = 2,

	/// <summary>受击（闪白窗口内）。</summary>
	Hit = 3,

	/// <summary>死亡（终态）。</summary>
	Death = 4,
}

/// <summary>
/// <b>动画状态机</b>：把「这个角色此刻该播哪段表现」压成一次纯函数求值。
/// <para>
/// <b>为什么是纯函数、没有计时器、没有数值常量</b>：
/// <list type="bullet">
///   <item>攻击窗口由调用方传 <c>isAttacking</c>（<c>WeaponState.Phase != Idle</c>，即前摇/判定/后摇任一段），
///         时长天然来自 T39 的三段数据 —— 在状态机里再存一份时长就是「同一概念两份真源」（红线 11）；</item>
///   <item>受击窗口由调用方传 <c>hasHitFlash</c>（来自 <c>IncomingDamage.FlashRemaining</c>），
///         同理，闪白持续多久由战斗数据决定；</item>
///   <item>没有计时器意味着<b>同一组输入永远得到同一状态</b>：动画可以在无引擎的测试进程里逐条断言（J4），
///         也天然支持暂停 / 回放（重建状态机 + 重放布尔量即可）。</item>
/// </list>
/// </para>
/// <para>
/// <b>为什么优先级是 Death &gt; Hit &gt; Attack &gt; Run &gt; Idle</b>：
/// <list type="number">
///   <item><b>Death 最高</b>：死亡必须被看见。任何「受击闪白 / 攻击前摇还没走完」的理由都不能盖住死亡表现，
///         否则尸体会站着挥拳 —— 这是玩家判定「这怪死没死」的唯一视觉依据。</item>
///   <item><b>Hit 次之</b>：受击要能<b>打断</b>攻击与移动。若 Attack 压过 Hit，连射中弹的敌人会一直播攻击，
///         玩家读不到「打中了」的即时反馈（手感优先项目的核心反馈之一）。</item>
///   <item><b>Attack 高于 Run</b>：边跑边打是常态，攻击的读图优先级高于跑动 ——
///         动作游戏里「出手了」比「在跑」是更需要被看清的信息。</item>
///   <item><b>Run 高于 Idle</b>：有速度就播跑；速度阈值由调用方给（避免浮点微小抖动引发闪烁）。</item>
/// </list>
/// </para>
/// </summary>
public sealed class ActorAnimationStateMachine
{
	/// <summary>当前状态（初始 <see cref="ActorAnimState.Idle"/>）。</summary>
	public ActorAnimState Current { get; private set; } = ActorAnimState.Idle;

	/// <summary>累计求值次数（诊断：证明状态机每帧真的被驱动，而不是「字段在但没人写」）。</summary>
	public long EvaluateCount { get; private set; }

	/// <summary>
	/// 按本帧的四个事实求值并推进状态。
	/// <para>每次都写 <see cref="Current"/>（即使结果相同）并让 <see cref="EvaluateCount"/> 递增 ——
	/// 求值次数是「驱动真的接上了」的机器证据，去重反而会掩盖断线。</para>
	/// </summary>
	/// <param name="isMoving">是否在移动（速度超过阈值）。</param>
	/// <param name="isDead">是否已死亡（<c>DeathState.IsDead</c>）。</param>
	/// <param name="hasHitFlash">是否处于受击闪白窗口（<c>IncomingDamage.FlashRemaining &gt; 0</c>）。</param>
	/// <param name="isAttacking">是否处于攻击任一阶段（<c>WeaponState.Phase != Idle</c>）。</param>
	/// <returns>本帧状态。</returns>
	public ActorAnimState Evaluate(bool isMoving, bool isDead, bool hasHitFlash, bool isAttacking)
	{
		ActorAnimState state;
		if (isDead)
		{
			state = ActorAnimState.Death;
		}
		else if (hasHitFlash)
		{
			state = ActorAnimState.Hit;
		}
		else if (isAttacking)
		{
			state = ActorAnimState.Attack;
		}
		else if (isMoving)
		{
			state = ActorAnimState.Run;
		}
		else
		{
			state = ActorAnimState.Idle;
		}

		Current = state;
		EvaluateCount++;
		return state;
	}

	/// <summary>清空状态（切场景 / 实体被视图池复用给另一个实体前调用）。</summary>
	public void Reset()
	{
		Current = ActorAnimState.Idle;
		EvaluateCount = 0;
	}
}
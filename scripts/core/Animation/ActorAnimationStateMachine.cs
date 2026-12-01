namespace Game.Core.Animation;

/// <summary>
/// 角色的<b>表现动画状态</b>（只服务视图层，不参与任何玩法结算）。
/// <para>
/// 这是「表现动画状态」的<b>规范词汇表</b>：数据表 <c>VisualPacks.AnimClips</c> 用同名小写键
/// <c>idle/walk/run/attack/hurt/dead</c> 指代这些成员（见 <see cref="AnimationClipMap"/>）。
/// </para>
/// <para>
/// 顺序不是随意的：下标同时用作片段名的默认映射，改动成员顺序会让「状态 → 动画片段」的映射整片错位。
/// 新增状态请追加在末尾，并同步片段名表。
/// </para>
/// </summary>
public enum ActorAnimState : byte
{
	/// <summary>待机（不动、不打、不挨打、没死）。</summary>
	Idle = 0,

	/// <summary>慢速移动（速度超过行走阈值但未到奔跑阈值）。</summary>
	Walk = 1,

	/// <summary>快速移动（速度超过奔跑阈值）。</summary>
	Run = 2,

	/// <summary>攻击（武器处于前摇/判定/后摇任一阶段）。</summary>
	Attack = 3,

	/// <summary>受击（闪白窗口内）。</summary>
	Hurt = 4,

	/// <summary>死亡（终态）。</summary>
	Dead = 5,
}

/// <summary>
/// <b>动画状态机</b>：把「这个角色此刻该播哪段表现」压成一次纯函数求值。
/// <para>
/// <b>为什么是纯函数、没有计时器、没有数值常量</b>：
/// <list type="bullet">
///   <item>攻击窗口由调用方传 <c>isAttacking</c>（<c>WeaponState.Phase != Idle</c>，即前摇/判定/后摇任一段），
///         时长天然来自 T39 的三段数据 —— 在状态机里再存一份时长就是「同一概念两份真源」（红线 11）；</item>
///   <item>受击窗口由调用方传 <c>isHurt</c>（来自 <c>IncomingDamage.FlashRemaining</c>），
///         同理，闪白持续多久由战斗数据决定；</item>
///   <item><b>走/跑分档由调用方用两个阈值算好再传进来</b>：状态机不存计时器、不存速度阈值，
///         只接收 <c>isWalking</c>/<c>isRunning</c> 两个已判定的布尔量，避免浮点抖动引发的档位闪烁在这一层重复出现；</item>
///   <item>没有计时器意味着<b>同一组输入永远得到同一状态</b>：动画可以在无引擎的测试进程里逐条断言（J4），
///         也天然支持暂停 / 回放（重建状态机 + 重放布尔量即可）。</item>
/// </list>
/// </para>
/// <para>
/// <b>为什么优先级是 Dead &gt; Hurt &gt; Attack &gt; Run &gt; Walk &gt; Idle</b>：
/// <list type="number">
///   <item><b>Dead 最高</b>：死亡必须被看见。任何「受击闪白 / 攻击前摇还没走完」的理由都不能盖住死亡表现，
///         否则尸体会站着挥拳 —— 这是玩家判定「这怪死没死」的唯一视觉依据。</item>
///   <item><b>Hurt 次之</b>：受击要能<b>打断</b>攻击与移动。若 Attack 压过 Hurt，连射中弹的敌人会一直播攻击，
///         玩家读不到「打中了」的即时反馈（手感优先项目的核心反馈之一）。</item>
///   <item><b>Attack 高于 Run/Walk</b>：边跑边打是常态，攻击的读图优先级高于跑动 ——
///         动作游戏里「出手了」比「在跑」是更需要被看清的信息。</item>
///   <item><b>Run 高于 Walk</b>：同时满足两档时取更快的表现；<c>isRunning</c> 为 true 时即使 <c>isWalking</c> 也为 true，
///         结果必须是 Run。</item>
///   <item><b>Walk 高于 Idle</b>：有速度就播移动；速度阈值由调用方给（避免浮点微小抖动引发闪烁）。</item>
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
	/// 按本帧的事实求值并推进状态。
	/// <para>每次都写 <see cref="Current"/>（即使结果相同）并让 <see cref="EvaluateCount"/> 递增 ——
	/// 求值次数是「驱动真的接上了」的机器证据，去重反而会掩盖断线。</para>
	/// </summary>
	/// <param name="isWalking">是否处于慢速移动档（速度超过行走阈值）。</param>
	/// <param name="isRunning">是否处于快速移动档（速度超过奔跑阈值）；为 true 时结果必为 Run。</param>
	/// <param name="isDead">是否已死亡（<c>DeathState.IsDead</c>）。</param>
	/// <param name="isHurt">是否处于受击闪白窗口（<c>IncomingDamage.FlashRemaining &gt; 0</c>）。</param>
	/// <param name="isAttacking">是否处于攻击任一阶段（<c>WeaponState.Phase != Idle</c>）。</param>
	/// <returns>本帧状态。</returns>
	public ActorAnimState Evaluate(bool isWalking, bool isRunning, bool isDead, bool isHurt, bool isAttacking)
	{
		ActorAnimState state;
		if (isDead)
		{
			state = ActorAnimState.Dead;
		}
		else if (isHurt)
		{
			state = ActorAnimState.Hurt;
		}
		else if (isAttacking)
		{
			state = ActorAnimState.Attack;
		}
		else if (isRunning)
		{
			state = ActorAnimState.Run;
		}
		else if (isWalking)
		{
			state = ActorAnimState.Walk;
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
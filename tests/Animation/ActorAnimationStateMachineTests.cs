using Game.Core.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Animation;

/// <summary>
/// <see cref="ActorAnimationStateMachine"/> 的验收用例：把「优先级」与「状态推进」钉成可执行的事实。
/// <para>
/// <b>为什么是纯单元测试而不是场景探针</b>：状态机是纯函数，不依赖引擎、时间与视图；
/// 用五个布尔量就能穷举它的全部行为。探针（<c>--anim-probe</c>）负责证明「驱动接上了」，
/// 这里负责证明「算出来的优先级是对的」—— 两件事分开，坏掉哪一件都能被单独指认。
/// </para>
/// <para>
/// <b>优先级为什么这么排</b>（与状态机文档一致）：Dead &gt; Hurt &gt; Attack &gt; Run &gt; Walk &gt; Idle。
/// 死亡必须被看见；受击要能打断攻击与移动；攻击的读图优先级高于跑动；同时开着两档移动时取更快的 Run。
/// </para>
/// </summary>
[TestClass]
public sealed class ActorAnimationStateMachineTests
{
	/// <summary>什么都不发生：待机。</summary>
	[TestMethod]
	public void Evaluate_AllFalse_ReturnsIdle()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: false, isRunning: false, isDead: false, isHurt: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Idle, state);
		Assert.AreEqual(ActorAnimState.Idle, machine.Current);
	}

	/// <summary>只开了行走档：Walk 高于 Idle。</summary>
	[TestMethod]
	public void Evaluate_WalkingOnly_ReturnsWalk()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: true, isRunning: false, isDead: false, isHurt: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Walk, state);
		Assert.AreEqual(ActorAnimState.Walk, machine.Current);
	}

	/// <summary>奔跑档优先于行走档：两档同时为 true 时必须是 Run。</summary>
	[TestMethod]
	public void Evaluate_RunningOverridesWalking_ReturnsRun()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: true, isRunning: true, isDead: false, isHurt: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Run, state);
		Assert.AreEqual(ActorAnimState.Run, machine.Current);
	}

	/// <summary>边跑边打：攻击压过跑动。</summary>
	[TestMethod]
	public void Evaluate_AttackingWhileRunning_ReturnsAttack()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: true, isRunning: true, isDead: false, isHurt: false, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Attack, state);
	}

	/// <summary>受击压过攻击与跑动：受击必须能被打断出来。</summary>
	[TestMethod]
	public void Evaluate_HurtOverridesAttackRunWalk_ReturnsHurt()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: true, isRunning: true, isDead: false, isHurt: true, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Hurt, state);
	}

	/// <summary>死亡压过一切：尸体不能站着挥拳。</summary>
	[TestMethod]
	public void Evaluate_DeadOverridesEverything_ReturnsDead()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isWalking: true, isRunning: true, isDead: true, isHurt: true, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Dead, state);
	}

	/// <summary>状态推进：Current 跟随最近一次求值结果，每次都记一次求值（驱动是否真的接上了的证据）。</summary>
	[TestMethod]
	public void Evaluate_TracksLatestResult_AndCountsEveryCall()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState first = machine.Evaluate(isWalking: false, isRunning: false, isDead: false, isHurt: false, isAttacking: false);
		ActorAnimState second = machine.Evaluate(isWalking: true, isRunning: true, isDead: false, isHurt: false, isAttacking: false);
		ActorAnimState third = machine.Evaluate(isWalking: false, isRunning: false, isDead: true, isHurt: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Idle, first);
		Assert.AreEqual(ActorAnimState.Run, second);
		Assert.AreEqual(ActorAnimState.Dead, third);
		Assert.AreEqual(ActorAnimState.Dead, machine.Current);
		Assert.AreEqual(3L, machine.EvaluateCount);
	}

	/// <summary><see cref="ActorAnimationStateMachine.Reset"/> 把状态与计数都清回初值。</summary>
	[TestMethod]
	public void Reset_ClearsStateAndCount()
	{
		ActorAnimationStateMachine machine = new();
		machine.Evaluate(isWalking: true, isRunning: true, isDead: true, isHurt: true, isAttacking: true);
		Assert.AreEqual(ActorAnimState.Dead, machine.Current);

		machine.Reset();

		Assert.AreEqual(ActorAnimState.Idle, machine.Current);
		Assert.AreEqual(0L, machine.EvaluateCount);
	}
}
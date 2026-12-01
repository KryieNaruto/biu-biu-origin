using Game.Core.Animation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Animation;

/// <summary>
/// <see cref="ActorAnimationStateMachine"/> 的验收用例：把「优先级」与「状态推进」钉成可执行的事实。
/// <para>
/// <b>为什么是纯单元测试而不是场景探针</b>：状态机是纯函数，不依赖引擎、时间与视图；
/// 用四条布尔量就能穷举它的全部行为。探针（<c>--anim-probe</c>）负责证明「驱动接上了」，
/// 这里负责证明「算出来的优先级是对的」—— 两件事分开，坏掉哪一件都能被单独指认。
/// </para>
/// <para>
/// <b>优先级为什么这么排</b>（与状态机文档一致）：Death &gt; Hit &gt; Attack &gt; Run &gt; Idle。
/// 死亡必须被看见；受击要能打断攻击与移动；攻击的读图优先级高于跑动；有速度才播跑。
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

		ActorAnimState state = machine.Evaluate(isMoving: false, isDead: false, hasHitFlash: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Idle, state);
		Assert.AreEqual(ActorAnimState.Idle, machine.Current);
	}

	/// <summary>只有移动：跑动高于待机。</summary>
	[TestMethod]
	public void Evaluate_MovingOnly_ReturnsRun()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isMoving: true, isDead: false, hasHitFlash: false, isAttacking: false);

		Assert.AreEqual(ActorAnimState.Run, state);
		Assert.AreEqual(ActorAnimState.Run, machine.Current);
	}

	/// <summary>边跑边打：攻击压过跑动。</summary>
	[TestMethod]
	public void Evaluate_AttackingWhileMoving_ReturnsAttack()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isMoving: true, isDead: false, hasHitFlash: false, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Attack, state);
	}

	/// <summary>受击压过攻击与跑动：受击必须能被打断出来。</summary>
	[TestMethod]
	public void Evaluate_HitFlashOverridesAttackAndRun_ReturnsHit()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isMoving: true, isDead: false, hasHitFlash: true, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Hit, state);
	}

	/// <summary>死亡压过一切：尸体不能站着挥拳。</summary>
	[TestMethod]
	public void Evaluate_DeathOverridesEverything_ReturnsDeath()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState state = machine.Evaluate(isMoving: true, isDead: true, hasHitFlash: true, isAttacking: true);

		Assert.AreEqual(ActorAnimState.Death, state);
	}

	/// <summary>求值可重复：同一组输入永远同一结果，且每次都记一次求值（驱动是否真的接上了的证据）。</summary>
	[TestMethod]
	public void Evaluate_IsIdempotent_AndCountsEveryCall()
	{
		ActorAnimationStateMachine machine = new();

		ActorAnimState first = machine.Evaluate(isMoving: true, isDead: false, hasHitFlash: false, isAttacking: false);
		ActorAnimState second = machine.Evaluate(isMoving: true, isDead: false, hasHitFlash: false, isAttacking: false);

		Assert.AreEqual(first, second);
		Assert.AreEqual(ActorAnimState.Run, second);
		Assert.AreEqual(2L, machine.EvaluateCount);
	}

	/// <summary><see cref="ActorAnimationStateMachine.Reset"/> 把状态与计数都清回初值。</summary>
	[TestMethod]
	public void Reset_ClearsStateAndCount()
	{
		ActorAnimationStateMachine machine = new();
		machine.Evaluate(isMoving: true, isDead: true, hasHitFlash: true, isAttacking: true);
		Assert.AreEqual(ActorAnimState.Death, machine.Current);

		machine.Reset();

		Assert.AreEqual(ActorAnimState.Idle, machine.Current);
		Assert.AreEqual(0L, machine.EvaluateCount);
	}
}
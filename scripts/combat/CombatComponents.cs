using System;
using Game.Core;
using Game.Core.Content;
using Game.Core.Ecs;

namespace Game.Combat;

// 战斗系统族里仍然在用的组件与值类型。
//
// ★ 2026-11-11（ARCH §26.5「谁保留 / 谁废弃」）：本文件曾被删到只剩四项，因为里面并存着
//   三套子弹契约（ProjectileState 契约式 / Projectile 命中快照式 / 两者都不挂的技能式），
//   那是红线 11 的「平行契约」。现在：
//     · 运动学 → ProjectileMotion（Components/LaunchComponents.cs）
//     · 伤害快照 → DamageProfile（Components/DamageComponents.cs）
//     · 受击状态 → IncomingDamage、生死 → DeathState（Components/DamageComponents.cs）
//     · 寿命 → Lifespan、内容槽位 → ContentSlot、产出记录 → SpawnTrace（Components/SpawnComponents.cs）
//     · 枪口 → MuzzleLaunch（Components/LaunchComponents.cs）
//   保留在这里的只有「武器运行时」（WeaponState）与「命中记录 / 命中缓冲」两类**纯值类型**。

/// <summary>攻击时序阶段（所有武器共用：远程在 Active 起始帧出弹，近战在 Active 窗口内判定）。</summary>
public enum AttackPhase : byte
{
	/// <summary>空闲：可以响应输入起手。</summary>
	Idle = 0,

	/// <summary>前摇：已起手、尚未出手（远程不出弹 / 近战不判定）。</summary>
	Windup = 1,

	/// <summary>判定：远程在进入本阶段的当帧投递开火；近战在本阶段窗口内判定。</summary>
	Active = 2,

	/// <summary>后摇：判定结束、尚不能接受下一次起手。</summary>
	Recovery = 3,
}

/// <summary>
/// 武器状态：实体身上「当前生效的那份武器契约」+ 冷却/蓄力/弹药这些每帧会变的数。
/// <para>
/// <b>计时/阶段/弹药的唯一运行期写入方是开火节奏系统</b>（<c>WeaponTriggerSystem</c>）。
/// 切武器请求字段（<see cref="HasPendingSwap"/> / <see cref="PendingContractSlot"/>）由技能层登记，
/// 也由本系统在下一帧落地 —— 技能层不改计时字段。
/// </para>
/// <para>
/// <b>为什么 <see cref="ContractSlot"/> 是 int 而不是 <c>WeaponContract</c> 引用</b>：J2 一票否决——
/// 组件持有托管引用（而且 <c>WeaponContract</c> 里还有 string）会让 chunk 被 GC 扫描，
/// 并让「数据层」反向依赖「内容层」。int 只是 <c>ContentIndex</c> 的数组下标，热路径查表 = 一次下标。
/// </para>
/// </summary>
public struct WeaponState
{
	/// <summary>「无武器」哨兵。**不能用 0**：0 是武器表里合法的第一个槽位号（规则5 §3.4.2）。</summary>
	public const int NoContractSlot = -1;

	/// <summary>
	/// 「不限弹药」哨兵（写进 <see cref="AmmoMax"/>）。
	/// <para>
	/// <b>为什么不再用 <c>AmmoMax &lt;= 0</c></b>：那样 0 既表示"这个槽位打空了"又表示"这枪不限弹"，
	/// 两者运行期同义 —— 于是"忘了配弹药"与"配成 0 发"再也无法区分（红线 15）。改用 -1 后：
	/// <c>AmmoMax == <see cref="AmmoUnlimited"/></c> = 不限弹；<c>AmmoMax &gt;= 0</c> = 有弹夹，容量就是它。
	/// </para>
	/// </summary>
	public const int AmmoUnlimited = -1;

	/// <summary>实体自引用（内核在生成/迁移时自动写入，系统只读）。</summary>
	[Identity] public Entity Owner;

	/// <summary>当前生效的武器在 <c>ContentIndex.Weapon*</c> 里的槽位号（<see cref="NoContractSlot"/> = 没装武器）。</summary>
	public int ContractSlot;

	/// <summary>
	/// 是否有待落地的切武器请求。
	/// <para>
	/// <b>这是请求字段，不是落地字段</b>：技能层（<c>SkillCastSystem</c> / 切武器技能）只能写它，
	/// 落地 —— 改 <see cref="ContractSlot"/>、清阶段/冷却/蓄力 —— 由 <c>WeaponTriggerSystem</c> 下一帧做，
	/// 它是本组件计时字段的唯一写入方（J1）。
	/// </para>
	/// </summary>
	public bool HasPendingSwap;

	/// <summary>待切换到的武器契约槽位（仅 <see cref="HasPendingSwap"/> = true 时有效）。</summary>
	public int PendingContractSlot;

	/// <summary>当前弹夹内剩余弹药（<c>AmmoMax == <see cref="AmmoUnlimited"/></c> 时本字段无意义）。</summary>
	public int AmmoCurrent;

	/// <summary>弹夹容量（<see cref="AmmoUnlimited"/> = 不限弹；<c>&gt;= 0</c> = 有限弹药）。</summary>
	public int AmmoMax;

	/// <summary>冷却剩余时长（秒）；&gt; 0 时本帧不能开火。</summary>
	public float CooldownRemaining;

	/// <summary>已累计的蓄力时长（秒）；只对蓄力类武器有意义。</summary>
	public float ChargeElapsed;

	/// <summary>
	/// 本帧武器触发规则是否授权开火（每帧由 <c>WeaponTriggerSystem</c> 重算，其它系统只读）。
	/// <para>为什么放在 <see cref="WeaponState"/> 而不放进 <c>SkillState</c>：这是武器的节奏状态，
	/// 与技能的冷却/法力是两件事；写的人只有一个（WeaponTriggerSystem），读的人只有一个（SkillCastSystem）。</para>
	/// </summary>
	public bool FireRequested;

	// ── 攻击时序三段状态机（前摇 → 判定 → 后摇），所有武器共用 ──
	// 阶段字段的唯一写入方是 WeaponTriggerSystem（J1 单一写入者），表现层只读 Phase/PhaseDuration 算进度。

	/// <summary>当前阶段（<see cref="AttackPhase.Idle"/> = 空闲、可响应输入）。</summary>
	public AttackPhase Phase;

	/// <summary>当前阶段剩余秒数；&lt;= 0 的下一次推进即离开本阶段。</summary>
	public float PhaseRemaining;

	/// <summary>当前阶段的总时长（秒）；表现层用它算 <c>1 - PhaseRemaining/PhaseDuration</c> 的进度。</summary>
	public float PhaseDuration;

	/// <summary>进入判定阶段那一刻锁定的攻击方向（单位向量）；后续阶段不再随瞄准改变。</summary>
	public System.Numerics.Vector3 ActiveDirection;

	/// <summary>
	/// 本次判定是否已结算（近战一次挥击只命中一次）。
	/// <para>起手进判定时清零；目前无写入方置 true，留给后续近战判定系统在结算后写。</para>
	/// </summary>
	public bool MeleeHitDone;
}

/// <summary>
/// 命中记录（**命令载荷**，值类型）：由 <see cref="HitDetectionSystem"/> 投递，
/// 由 <see cref="DamageResolutionSystem"/>（结算）与 <see cref="ImpactEventSystem"/>（表现）消费。
/// <para>
/// <b>为什么是队列而不是"命中时立刻扣血/生成特效"</b>：命中检测在 chunk 遍历里（J5：遍历期间不能改结构），
/// 而命中要产生两件副作用——把伤害写进目标的 <c>Health</c>（可致死）与生成命中特效（结构变更）。
/// 把"发生了什么"记成值记录，遍历结束后统一消费，顺序与入队顺序一致：
/// 顺序可推理 → 特效与伤害的先后关系可推理 → 回放一致。
/// </para>
/// <para>
/// <b>为什么 <see cref="Damage"/> / <see cref="Critical"/> / <see cref="DamageType"/> 是快照</b>：
/// 它们来自命中那一刻的 <see cref="DamageProfile"/>（开火瞬间定死）。结算时不再回查武器，
/// 这样"飞行期间换武器/加 Buff"不会污染已经飞出去的那一发。
/// </para>
/// </summary>
public readonly struct HitRecord
{
	/// <summary>子弹实体（Index/Generation 快照）。</summary>
	public readonly Entity Projectile;

	/// <summary>射手实体槽位号（可能已被销毁；-1 = 无射手）。</summary>
	public readonly int ShooterIndex;

	/// <summary>射手世代号。</summary>
	public readonly int ShooterGeneration;

	/// <summary>被命中的目标实体。</summary>
	public readonly Entity Target;

	/// <summary>命中点（世界坐标）。</summary>
	public readonly System.Numerics.Vector3 Position;

	/// <summary>伤害快照（未计护甲）。</summary>
	public readonly float Damage;

	/// <summary>是否暴击。</summary>
	public readonly bool Critical;

	/// <summary>暴击倍率快照（1 = 不暴击；快照后不再重掷）。</summary>
	public readonly float CriticalMultiplier;

	/// <summary>伤害类型。</summary>
	public readonly DamageType DamageType;

	/// <summary>来源武器槽位号（<see cref="DamageProfile.NoSourceWeapon"/> = 非武器产出）。</summary>
	public readonly int WeaponSlot;

	/// <summary>命中特效槽位号（<see cref="ContentIndex.NoneSlot"/> = 不播特效；随 <see cref="DamageProfile"/> 快照而来）。</summary>
	public readonly int EffectSlot;

	/// <summary>命中顿帧时长（毫秒；0 = 不顿帧；随快照而来）。</summary>
	public readonly float HitStopMs;

	/// <summary>命中震屏强度（0 = 不震屏；随快照而来）。</summary>
	public readonly float ShakeIntensity;

	/// <summary>命中发生时的命令提交计数（调试/乱序检测用）。</summary>
	public readonly int Step;

	/// <summary>命中携带的击退力度（0 = 不击退）。</summary>
	public readonly float Knockback;

	/// <summary>构造一条命中记录。</summary>
	public HitRecord(
		Entity projectile,
		int shooterIndex,
		int shooterGeneration,
		Entity target,
		System.Numerics.Vector3 position,
		float damage,
		bool critical,
		DamageType damageType,
		int weaponSlot,
		int step,
		float criticalMultiplier = 1f,
		int effectSlot = ContentIndex.NoneSlot,
		float hitStopMs = 0f,
		float shakeIntensity = 0f,
		float knockback = 0f)
	{
		Projectile = projectile;
		ShooterIndex = shooterIndex;
		ShooterGeneration = shooterGeneration;
		Target = target;
		Position = position;
		Damage = damage;
		Critical = critical;
		CriticalMultiplier = criticalMultiplier;
		DamageType = damageType;
		WeaponSlot = weaponSlot;
		EffectSlot = effectSlot;
		HitStopMs = hitStopMs;
		ShakeIntensity = shakeIntensity;
		Knockback = knockback;
		Step = step;
	}
}

/// <summary>
/// 命中缓冲：一帧内的命中记录队列（复用数组、稳态零分配）。
/// <para>
/// <b>为什么不用 <c>Queue&lt;HitRecord&gt;</c></b>：命中是高频事件（割草游戏一帧几十条），
/// 这个结构要被三方共享（检测系统追加 / 结算系统读 / 表现系统读并清空），
/// 暴露 <c>AsSpan()</c> 让消费者零拷贝遍历，避免逐条出队的函数调用。
/// </para>
/// <para>
/// <b>谁来清空</b>：只有 <see cref="ImpactEventSystem"/> 清（它是本帧最后一个消费者）。
/// 两个消费者共享缓冲时"谁清"必须唯一，否则先跑的那个把记录清掉、后跑的就永远看不到命中，而且不报错。
/// </para>
/// </summary>
public sealed class HitBuffer
{
	/// <summary>初始容量（内存预分配，不是玩法数值）。</summary>
	private const int InitialCapacity = 64; // arch-ok: 缓冲区预分配容量（内存/性能参数），不是玩法数值

	private HitRecord[] _items = new HitRecord[InitialCapacity];
	private int _count;

	/// <summary>当前待消费的命中数。</summary>
	public int Count => _count;

	/// <summary>累计写入的命中数（跨帧不清零；统计用）。</summary>
	public int TotalEnqueued { get; private set; }

	/// <summary>追加一条命中（只追加；容量不足时倍增，稳态不再分配）。</summary>
	public void Add(in HitRecord record)
	{
		if (_count == _items.Length)
		{
			Array.Resize(ref _items, _items.Length * 2);
		}
		_items[_count++] = record;
		TotalEnqueued++;
	}

	/// <summary>只读视图（有效区是前 <see cref="Count"/> 条）。</summary>
	public ReadOnlySpan<HitRecord> Records => _items.AsSpan(0, _count);

	/// <summary>清空（消费方在决定"跳过"时也可直接调用）。</summary>
	public void Clear() => _count = 0;
}

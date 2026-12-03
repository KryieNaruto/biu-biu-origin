namespace Game.Core.Content;

// T221：词条只承载「可设数值」的修正与事件行为；技能动作（换弹/射击/冲刺/切枪）已归 characters.xlsx/Skills.Action。

/// <summary>词条触发事件。每个成员都必须有实现（规则5 §3.4-D）。</summary>
public enum AffixTrigger : byte
{
	/// <summary>命中一个目标时。</summary>
	OnHit = 0,

	/// <summary>投射物寿终（寿命/射程到期）时。</summary>
	OnExpire = 1,

	/// <summary>被动数值词条：不触发任何事件，由数值折叠消费。</summary>
	Passive = 2,

	/// <summary>技能施放时触发（用于「施放时回血 X」这类带数值的词条）。</summary>
	OnCast = 3,
}

/// <summary>词条动作类型。每个成员都必须有执行分支；技能动作不在这里（见 <see cref="SkillAction"/>）。</summary>
public enum AffixAction : byte
{
	/// <summary>在事件位置生成一颗子弹（Target = Objects.Id，其物件必须挂子弹契约）。</summary>
	SpawnProjectile = 0,

	/// <summary>给开火者回血（Value = 回血量）。</summary>
	Heal = 1,

	/// <summary>给命中目标加水平冲量（Value = 米/秒）。</summary>
	Knockback = 2,

	/// <summary>被动属性增量（由 <c>AffixFold</c> 消费，不走动作执行器）。</summary>
	ModifyStat = 3,
}

/// <summary>词条挂在哪种宿主上。</summary>
public enum AffixOwnerKind : byte
{
	/// <summary>挂在 Projectiles.Id 上。</summary>
	Projectile = 0,

	/// <summary>挂在 Weapons.Id 上。</summary>
	Weapon = 1,

	// T221：Skill 宿主已删除 —— 技能动作改由 characters.xlsx/Skills.Action 表达，
	// 技能不再通过 AffixLinks 绑定词条（承载技能施放词条的是 Skills.Affixes，不经本枚举）。
}

/// <summary>
/// <b>一条词条契约</b>：触发事件 + 条件标签 + 动作 + 参数。
/// <para>unmanaged、无引用：只存 int 槽位 / 字节枚举 / float / 位集，可直接进 chunk（J2）。</para>
/// <para>条件标签位集占两个 32 位字（T204 删除 Tag 网格后恒为 0，仅保留 <c>HasConditions</c> 标记）。</para>
/// <para>本契约只承载<b>行为词条</b>；<c>ModifyStat</c> 行在装配期被过滤，不进入本结构。</para>
/// </summary>
public readonly struct AffixContract
{
	/// <summary>每个宿主最多 4 条词条（与 ProjectileContract/WeaponContract 的定长槽位一致）。</summary>
	public const int MaxSlotsPerOwner = 4;

	/// <summary>条件标签位集占 2 个 32 位字（布局保留，T204 起恒为 0）。</summary>
	public const int ConditionWordCount = 2;

	/// <summary>词条在 ContentIndex 里的槽位号。</summary>
	public readonly int Id;

	/// <summary>AffixId 的稳定哈希（诊断用）。</summary>
	public readonly int DefHash;

	/// <summary>触发事件。</summary>
	public readonly AffixTrigger Trigger;

	/// <summary>动作类型。</summary>
	public readonly AffixAction ActionKind;

	/// <summary>Spawn* 的目标物件槽位（ContentIndex.NoneSlot = 无）。</summary>
	public readonly int TargetObjectSlot;

	/// <summary>Heal / Knockback 的数值；Spawn* 未使用。规则值层已在 T162 删除，这里直接是 float。</summary>
	public readonly float Value;

	/// <summary>冷却秒数（0 = 每次都触发）。</summary>
	public readonly float CooldownSeconds;

	/// <summary>最大触发次数（-1 = 无限）。</summary>
	public readonly int MaxTriggers;

	/// <summary>同一事件内的排序优先级（小的先执行）。</summary>
	public readonly int Priority;

	/// <summary>条件标签位集 word 0。</summary>
	public readonly int ConditionMask0;

	/// <summary>条件标签位集 word 1。</summary>
	public readonly int ConditionMask1;

	/// <summary>是否有条件标签（false = 无条件，永远匹配）。</summary>
	public readonly bool HasConditions;

	public AffixContract(
		int id,
		int defHash,
		AffixTrigger trigger,
		AffixAction actionKind,
		int targetObjectSlot,
		float value,
		float cooldownSeconds,
		int maxTriggers,
		int priority,
		int conditionMask0,
		int conditionMask1,
		bool hasConditions)
	{
		Id = id;
		DefHash = defHash;
		Trigger = trigger;
		ActionKind = actionKind;
		TargetObjectSlot = targetObjectSlot;
		Value = value;
		CooldownSeconds = cooldownSeconds;
		MaxTriggers = maxTriggers;
		Priority = priority;
		ConditionMask0 = conditionMask0;
		ConditionMask1 = conditionMask1;
		HasConditions = hasConditions;
	}
}
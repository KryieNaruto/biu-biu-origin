namespace Game.Core.Content;

// T221：词条只承载「可设数值」的修正与事件行为；技能动作（换弹/射击/冲刺/切枪）已归 characters.xlsx/Skills.Action。
// T250：宿主词条槽与 OnHit/OnExpire 事件触发链已删除，本契约只服务「技能施放词条」。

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

/// <summary>
/// <b>一条词条契约</b>：动作 + 参数。
/// <para>unmanaged、无引用：只存 int 槽位 / 字节枚举 / float，可直接进 chunk（J2）。</para>
/// <para>本契约只服务<b>技能施放词条</b>（<c>characters.xlsx/Skills.Affixes</c>）；宿主槽位与
/// OnHit/OnExpire 事件触发链已在 T250 删除。</para>
/// <para>本契约只承载<b>行为词条</b>；<c>ModifyStat</c> 行在装配期被过滤，不进入本结构。</para>
/// </summary>
public readonly struct AffixContract
{
	/// <summary>动作类型。</summary>
	public readonly AffixAction ActionKind;

	/// <summary>Spawn* 的目标物件槽位（ContentIndex.NoneSlot = 无）。</summary>
	public readonly int TargetObjectSlot;

	/// <summary>Heal / Knockback 的数值；Spawn* 未使用。规则值层已在 T162 删除，这里直接是 float。</summary>
	public readonly float Value;

	public AffixContract(AffixAction actionKind, int targetObjectSlot, float value)
	{
		ActionKind = actionKind;
		TargetObjectSlot = targetObjectSlot;
		Value = value;
	}
}
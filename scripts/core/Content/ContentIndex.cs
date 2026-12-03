using System;
using System.Collections.Generic;

namespace Game.Core.Content;

// 本文件 = 「内容编址」的全部实现。
//
// T197 起 Objects 表删除：只剩武器 / 子弹 / 特效 / 外观包 / 词条五张表编址。
// Def 之间的 ContentRef 在装配期被解析成槽位号。
//
// 为什么必须是「int 编址 + 数组下标」而不是对象引用：
//   J2 一票否决「组件持有托管引用」—— 组件里只能放 int。于是 Def 必须先被编址成 int，
//   之后热路径（每发子弹、每帧推进）只做数组下标，不碰字典、不做字符串比较。
//
// 版本记号：2026-11-05 / runtime-dev；2026-12-03 T197 删除物件编址

/// <summary>
/// 内容编址表：构造期一次性建 <c>string → int</c> 字典 + <c>int → 对象</c> 数组，
/// <b>热路径只剩数组下标</b>（ECS.md §5：组件里只存 int）。
/// <para>
/// <b>为什么重复 id 必须抛中文异常</b>：这是 Excel 主键重复，属于数据错误。
/// 放进游戏会变成「两发子弹打着打着变成同一份」「随机抽到的和显示的不是一件」这种极难查的 bug，
/// 而构建期炸掉只需要策划改一格。
/// </para>
/// <para>
/// <b>为什么三种槽位号各自独立编址</b>：物件、武器、子弹是三张表，各自的 0 号互不相干。
/// 组件里的 int 之所以不会串表，是因为它只在「武器槽位」「子弹槽位」这类明确语义下使用，
/// 跨表引用（<see cref="ContentRef"/>）在装配期就被翻译成对应表的槽位号。
/// </para>
/// </summary>
public sealed class ContentIndex
{
	/// <summary>「未注册」哨兵。用 -1 而不是 0，因为 0 是合法的第一个槽位。</summary>
	public const int NoneSlot = -1;

	private readonly List<WeaponContract> _weapons = new List<WeaponContract>();
	private readonly List<SkillContract> _skills = new List<SkillContract>();
	private readonly List<ProjectileContract> _projectiles = new List<ProjectileContract>();
	private readonly List<EffectContract> _effects = new List<EffectContract>();
	private readonly List<ArtPackContract> _artPacks = new List<ArtPackContract>();
	private readonly List<AffixContract> _affixes = new List<AffixContract>();
	private readonly List<string> _affixIds = new List<string>();
	private readonly Dictionary<string, int> _affixBySlot = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<int, int> _affixByDefId = new Dictionary<int, int>();

	// string id → 槽位号（装配期用一次，运行期不用）
	private readonly Dictionary<string, int> _weaponBySlot = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _skillBySlot = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _projectileBySlot = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _effectBySlot = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _artPackBySlot = new Dictionary<string, int>(StringComparer.Ordinal);

	// ContentRef.DefId（FNV 哈希）→ 槽位号：表里的交叉引用在装配期就被翻译成下标。
	private readonly Dictionary<int, int> _weaponByDefId = new Dictionary<int, int>();
	private readonly Dictionary<int, int> _projectileByDefId = new Dictionary<int, int>();
	private readonly Dictionary<int, int> _effectByDefId = new Dictionary<int, int>();
	private readonly Dictionary<int, int> _artPackByDefId = new Dictionary<int, int>();

	/// <summary>已注册武器数。</summary>
	public int WeaponCount => _weapons.Count;

	/// <summary>已注册技能数。</summary>
	public int SkillCount => _skills.Count;

	/// <summary>已注册子弹数。</summary>
	public int ProjectileCount => _projectiles.Count;

	/// <summary>已注册命中特效数。</summary>
	public int EffectCount => _effects.Count;

	/// <summary>已注册外观包数。</summary>
	public int ArtPackCount => _artPacks.Count;

	/// <summary>已注册词条数。</summary>
	public int AffixCount => _affixes.Count;

	/// <summary>本索引的名字（诊断用）。</summary>
	public string Name { get; set; } = "content";

	// ─────────────────────────────────────────────────────────────
	// 注册（装配期）
	// ─────────────────────────────────────────────────────────────

	/// <summary>注册一把武器，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterWeapon(WeaponContract weapon)
	{
		if (weapon is null)
		{
			throw new ArgumentNullException(nameof(weapon));
		}
		if (_weaponBySlot.TryGetValue(weapon.DefId, out int existing))
		{
			throw new ContentException(string.Concat(
				"武器契约 id 重复注册：'", weapon.DefId, "'（已存在于槽位 ", existing.ToString(), "）。Excel 表的 id 列必须唯一。"));
		}
		return RegisterWeaponCore(weapon);
	}

	/// <summary>注册一个技能契约，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterSkill(SkillContract skill)
	{
		if (skill is null)
		{
			throw new ArgumentNullException(nameof(skill));
		}
		if (_skillBySlot.TryGetValue(skill.DefId, out int existing))
		{
			throw new ContentException(string.Concat(
				"技能契约 id 重复注册：'", skill.DefId, "'（已存在于槽位 ", existing.ToString(), "）。characters.xlsx/Skills.Id 必须唯一。"));
		}
		int slot = _skills.Count;
		_skills.Add(skill);
		_skillBySlot.Add(skill.DefId, slot);
		return slot;
	}

	/// <summary>注册一颗子弹，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterProjectile(ProjectileContract projectile)
	{
		if (projectile is null)
		{
			throw new ArgumentNullException(nameof(projectile));
		}
		if (_projectileBySlot.TryGetValue(projectile.DefId, out int existing))
		{
			throw new ContentException(string.Concat(
				"子弹契约 id 重复注册：'", projectile.DefId, "'（已存在于槽位 ", existing.ToString(), "）。Excel 表的 id 列必须唯一。"));
		}
		return RegisterProjectileCore(projectile);
	}

	/// <summary>注册一条命中特效契约，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterEffect(EffectContract effect)
	{
		if (effect is null)
		{
			throw new ArgumentNullException(nameof(effect));
		}
		if (_effectBySlot.TryGetValue(effect.DefId, out int existing))
		{
			throw new ContentException(string.Concat(
				"命中特效契约 id 重复注册：'", effect.DefId, "'（已存在于槽位 ", existing.ToString(),
				"）。Excel 表的 id 列必须唯一。"));
		}
		int slot = _effects.Count;
		_effects.Add(effect);
		_effectBySlot.Add(effect.DefId, slot);
		_effectByDefId[ContentHash.Fnv1a32(effect.DefId)] = slot;
		return slot;
	}

	/// <summary>注册一个外观包，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterArtPack(ArtPackContract artPack)
	{
		if (artPack is null)
		{
			throw new ArgumentNullException(nameof(artPack));
		}
		if (_artPackBySlot.TryGetValue(artPack.DefId, out int existing))
		{
			throw new ContentException(string.Concat(
				"外观包 id 重复注册：'", artPack.DefId, "'（已存在于槽位 ", existing.ToString(),
				"）。Excel 表的 id 列必须唯一。"));
		}
		return RegisterArtPackCore(artPack);
	}

	/// <summary>注册一条词条，返回槽位号。同 id 重复抛中文异常。</summary>
	public int RegisterAffix(string defId, in AffixContract affix)
	{
		if (string.IsNullOrEmpty(defId))
		{
			throw new ArgumentException("词条 id 不能为空（ContentIndex.RegisterAffix）。", nameof(defId));
		}
		if (_affixBySlot.TryGetValue(defId, out int existing))
		{
			throw new ContentException(string.Concat(
				"词条 id 重复注册：'", defId, "'（已存在于槽位 ", existing.ToString(), "）。Excel 表的 AffixId 必须唯一。"));
		}
		int slot = _affixes.Count;
		_affixes.Add(affix);
		_affixIds.Add(defId);
		_affixBySlot.Add(defId, slot);
		_affixByDefId[ContentHash.Fnv1a32(defId)] = slot;
		return slot;
	}

	private int RegisterWeaponCore(WeaponContract weapon)
	{
		if (_weaponBySlot.TryGetValue(weapon.DefId, out int existing))
		{
			return existing;
		}
		int slot = _weapons.Count;
		_weapons.Add(weapon);
		_weaponBySlot.Add(weapon.DefId, slot);
		_weaponByDefId[ContentHash.Fnv1a32(weapon.DefId)] = slot;
		return slot;
	}

	private int RegisterArtPackCore(ArtPackContract artPack)
	{
		if (_artPackBySlot.TryGetValue(artPack.DefId, out int existing))
		{
			return existing;
		}
		int slot = _artPacks.Count;
		_artPacks.Add(artPack);
		_artPackBySlot.Add(artPack.DefId, slot);
		_artPackByDefId[ContentHash.Fnv1a32(artPack.DefId)] = slot;
		return slot;
	}

	private int RegisterProjectileCore(ProjectileContract projectile)
	{
		if (_projectileBySlot.TryGetValue(projectile.DefId, out int existing))
		{
			return existing;
		}
		int slot = _projectiles.Count;
		_projectiles.Add(projectile);
		_projectileBySlot.Add(projectile.DefId, slot);
		_projectileByDefId[ContentHash.Fnv1a32(projectile.DefId)] = slot;
		return slot;
	}

	// ─────────────────────────────────────────────────────────────
	// 查表（越界返回 null，不抛）
	// ─────────────────────────────────────────────────────────────

	/// <summary>按槽位号取武器；越界返回 <c>null</c>。</summary>
	public WeaponContract? GetWeapon(int contractSlot) =>
		contractSlot >= 0 && contractSlot < _weapons.Count ? _weapons[contractSlot] : null;

	/// <summary>按槽位号取技能；越界返回 <c>null</c>。</summary>
	public SkillContract? GetSkill(int skillSlot) =>
		skillSlot >= 0 && skillSlot < _skills.Count ? _skills[skillSlot] : null;

	/// <summary>按槽位号取子弹；越界返回 <c>null</c>。</summary>
	public ProjectileContract? GetProjectile(int contractSlot) =>
		contractSlot >= 0 && contractSlot < _projectiles.Count ? _projectiles[contractSlot] : null;

	/// <summary>按槽位号取命中特效；越界返回 <c>null</c>。</summary>
	public EffectContract? GetEffect(int effectSlot) =>
		effectSlot >= 0 && effectSlot < _effects.Count ? _effects[effectSlot] : null;

	/// <summary>按槽位号取外观包；越界返回 <c>null</c>。</summary>
	public ArtPackContract? GetArtPack(int artPackSlot) =>
		artPackSlot >= 0 && artPackSlot < _artPacks.Count ? _artPacks[artPackSlot] : null;

	/// <summary>按槽位号取词条；越界返回 null。</summary>
	public AffixContract? GetAffix(int affixSlot) =>
		affixSlot >= 0 && affixSlot < _affixes.Count ? _affixes[affixSlot] : (AffixContract?)null;

	// ─────────────────────────────────────────────────────────────
	// 地址换算（装配期 / 测试用；热路径不调字典）
	// ─────────────────────────────────────────────────────────────

	/// <summary>武器槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int WeaponSlotOf(string id) => Lookup(_weaponBySlot, id);

	/// <summary>技能槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int SkillSlotOf(string id) => Lookup(_skillBySlot, id);

	/// <summary>子弹槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int ProjectileSlotOf(string id) => Lookup(_projectileBySlot, id);

	/// <summary>命中特效槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int EffectSlotOf(string id) => Lookup(_effectBySlot, id);

	/// <summary>外观包槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int ArtPackSlotOf(string id) => Lookup(_artPackBySlot, id);

	/// <summary>词条槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int AffixSlotOf(string id) => Lookup(_affixBySlot, id);

	/// <summary>取武器槽位。</summary>
	public int WeaponSlot(WeaponContract weapon) => weapon is null ? NoneSlot : WeaponSlotOf(weapon.DefId);

	/// <summary>取子弹槽位。</summary>
	public int ProjectileSlot(ProjectileContract projectile) =>
		projectile is null ? NoneSlot : ProjectileSlotOf(projectile.DefId);

	/// <summary>取命中特效槽位。</summary>
	public int EffectSlot(EffectContract effect) =>
		effect is null ? NoneSlot : EffectSlotOf(effect.DefId);

	/// <summary>把引用解析成外观包槽位号（按字符串主键或 FNV 哈希，都查不到返回 <see cref="NoneSlot"/>）。</summary>
	public int ArtPackSlotOf(in ContentRef reference) => ResolveRef(reference, _artPackBySlot, _artPackByDefId);

	/// <summary>取外观包槽位。</summary>
	public int ArtPackSlot(ArtPackContract artPack) =>
		artPack is null ? NoneSlot : ArtPackSlotOf(artPack.DefId);

	private static int Lookup(Dictionary<string, int> map, string id) =>
		!string.IsNullOrEmpty(id) && map.TryGetValue(id, out int slot) ? slot : NoneSlot;

	/// <summary>把引用解析成武器槽位号。</summary>
	public int WeaponSlotOf(in ContentRef reference) => ResolveRef(reference, _weaponBySlot, _weaponByDefId);

	/// <summary>把引用解析成子弹槽位号。</summary>
	public int ProjectileSlotOf(in ContentRef reference) => ResolveRef(reference, _projectileBySlot, _projectileByDefId);

	/// <summary>把引用解析成命中特效槽位号。</summary>
	public int EffectSlotOf(in ContentRef reference) => ResolveRef(reference, _effectBySlot, _effectByDefId);

	/// <summary>按 AffixId 哈希取词条槽位号；不存在返回 <see cref="NoneSlot"/>。</summary>
	public int AffixSlotOfHash(int affixDefHash) =>
		_affixByDefId.TryGetValue(affixDefHash, out int slot) ? slot : NoneSlot;

	private static int ResolveRef(in ContentRef reference, Dictionary<string, int> byId, Dictionary<int, int> byDefId)
	{
		// 只有真正的「空引用」才短路：ContentRef.None(-1) 且没有字符串主键。
		// 不能用 `DefId < 0` 判断"未设置"——FNV-1a 32 位哈希有近一半落成负数，
		// 那会把合法引用误判成空引用（引用静默查不到，且不报错）。
		if (reference.DefId == ContentRef.None && string.IsNullOrEmpty(reference.Id))
		{
			return NoneSlot;
		}
		if (!string.IsNullOrEmpty(reference.Id) && byId.TryGetValue(reference.Id, out int slot))
		{
			return slot;
		}
		if (reference.DefId != ContentRef.None && byDefId.TryGetValue(reference.DefId, out slot))
		{
			return slot;
		}
		return NoneSlot;
	}

	/// <summary>武器槽位 → 字符串 id。</summary>
	public string WeaponIdOf(int slot) => slot >= 0 && slot < _weapons.Count ? _weapons[slot].DefId : string.Empty;

	/// <summary>按技能 DefId 取契约；不存在返回 <c>null</c>。</summary>
	public SkillContract? SkillOf(string defId) =>
		!string.IsNullOrEmpty(defId) && _skillBySlot.TryGetValue(defId, out int slot) ? _skills[slot] : null;

	/// <summary>技能槽位 → 字符串 id。</summary>
	public string SkillIdOf(int slot) => slot >= 0 && slot < _skills.Count ? _skills[slot].DefId : string.Empty;

	/// <summary>子弹槽位 → 字符串 id。</summary>
	public string ProjectileIdOf(int slot) => slot >= 0 && slot < _projectiles.Count ? _projectiles[slot].DefId : string.Empty;

	/// <summary>词条槽位 → 字符串 id（诊断用）。</summary>
	public string AffixIdOf(int slot) => slot >= 0 && slot < _affixIds.Count ? _affixIds[slot] : string.Empty;
}

/// <summary>
/// 内容层异常：数据表错误（主键重复、引用越界）统一用它。
/// <para>为什么单独一个异常类型而不是 <see cref="ArgumentException"/>：调用方（数据加载 / 宿主）需要区分
/// 「表坏了」和「代码参数写错了」——前者在编辑器里就该报错退出，后者是开发 bug。</para>
/// </summary>
public sealed class ContentException : Exception
{
	/// <summary>构造。</summary>
	public ContentException(string message)
		: base(message)
	{
	}

	/// <summary>构造（带内部异常）。</summary>
	public ContentException(string message, Exception inner)
		: base(message, inner)
	{
	}
}

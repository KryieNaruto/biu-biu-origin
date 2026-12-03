using System;
using System.Collections.Generic;
using System.Globalization;
using Game.Core;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// 一张内容表里的一行**原始单元格**（列名 → 原文）。
/// <para>
/// <b>为什么绑定器的输入是"行"而不是"xlsx 文件"</b>：
/// </para>
/// <list type="bullet">
/// <item>运行期代码不得读 <c>.xlsx</c>（ARCHITECTURE §4.8）。真正读表的是构建期生成器与测试里的
/// <c>XlsxReader</c>，它们把表变成 <see cref="ContentTable"/>，绑定器只认这一层；</item>
/// <item>于是「策划改表 → 运行时对象」这条链可以在<u>测试里用真实 xlsx</u> 走通，也可以在构建期用生成物走通，
/// 绑定逻辑只有一份（规则7：换一种数据来源 = 换一个"读表器"，不动绑定器）；</item>
/// <item>行里保留 <see cref="RowNumber"/>（Excel 真实行号）：任何解析错误都能直接报回单元格。</item>
/// </list>
/// <para>
/// 单元格一律是字符串：类型解释（float / bool / enum）属于绑定器，不属于读表器 ——
/// 「读」与「解释」的边界清晰，换 csv / json 也不用改 <see cref="ContentBinder"/>。
/// </para>
/// </summary>
public sealed class ContentRow
{
	private readonly Dictionary<string, string> _cells;

	/// <summary>构造一行。</summary>
	/// <param name="table">表名（= Sheet 名，错误信息用）。</param>
	/// <param name="rowNumber">Excel 真实行号（1 起始，错误信息用）。</param>
	/// <param name="cells">列名 → 单元格原文。</param>
	public ContentRow(string table, int rowNumber, Dictionary<string, string> cells)
	{
		Table = table ?? string.Empty;
		RowNumber = rowNumber;
		_cells = cells ?? new Dictionary<string, string>(StringComparer.Ordinal);
	}

	/// <summary>表名（Sheet 名）。</summary>
	public string Table { get; }

	/// <summary>Excel 真实行号（含四行表头偏移）。</summary>
	public int RowNumber { get; }

	/// <summary>取单元格原文；列不存在返回空串（缺列由绑定器统一按表头检查上报）。</summary>
	public string Get(string column) => _cells.TryGetValue(column, out string? text) ? text : string.Empty;

	/// <summary>是否存在该列。</summary>
	public bool Has(string column) => _cells.ContainsKey(column);

	/// <summary>"表名 第N行 列名" —— 错误信息前缀，直接把人送回单元格。</summary>
	public string WhereOf(string column) =>
		string.Concat(Table, " 第", RowNumber.ToString(CultureInfo.InvariantCulture), "行 ", column);

	/// <inheritdoc />
	public override string ToString() => string.Concat(Table, '#', RowNumber.ToString(CultureInfo.InvariantCulture));
}

/// <summary>
/// 一张内容表的**内存形态**：表名 + 表头字段名 + 数据行。
/// <para>表头带进来是为了能报"表头缺列"（docs/rules/04 §5.2 四行表头规约），
/// 而不是把整张表的每一格都当成"值缺失"。</para>
/// </summary>
public sealed class ContentTable
{
	/// <summary>构造。</summary>
	public ContentTable(string name, IReadOnlyList<string> columns, IReadOnlyList<ContentRow> rows)
	{
		Name = name ?? string.Empty;
		Columns = columns ?? Array.Empty<string>();
		Rows = rows ?? Array.Empty<ContentRow>();
	}

	/// <summary>表名（= Sheet 名）。</summary>
	public string Name { get; }

	/// <summary>表头字段名（第 1 行）。</summary>
	public IReadOnlyList<string> Columns { get; }

	/// <summary>数据行（第 5 行 <c>#data</c> 标记之后）。</summary>
	public IReadOnlyList<ContentRow> Rows { get; }
}

/// <summary>
/// 内容装配器的产物：运行期真正被系统族读取的那一组对象。
/// <para>
/// T197 起只剩两份：标签坐标系（<see cref="ContentRules"/>）与编址后的内容表（<see cref="ContentIndex"/>）。
/// 系统只拿这一个对象，不需要知道"表"长什么样（规则7：换数据来源不动系统）。
/// </para>
/// </summary>
public sealed class ContentSet
{
	/// <summary>构造（只由 <see cref="ContentBinder"/> 调用）。</summary>
	public ContentSet(ContentRules rules, ContentIndex index)
	{
		Rules = rules ?? throw new ArgumentNullException(nameof(rules));
		Index = index ?? throw new ArgumentNullException(nameof(index));
	}

	/// <summary>标签坐标系（tag 名 ↔ tag 下标 / 轴 / 层）。</summary>
	public ContentRules Rules { get; }

	/// <summary>编址后的内容表：热路径查武器 / 子弹 / 特效 / 外观包 / 词条的唯一入口。</summary>
	public ContentIndex Index { get; }

	/// <inheritdoc />
	public override string ToString() =>
		string.Concat("ContentSet(weapons=", Index.WeaponCount.ToString(CultureInfo.InvariantCulture),
			", projectiles=", Index.ProjectileCount.ToString(CultureInfo.InvariantCulture),
			", effects=", Index.EffectCount.ToString(CultureInfo.InvariantCulture),
			", artPacks=", Index.ArtPackCount.ToString(CultureInfo.InvariantCulture),
			", tags=", Rules.TagCount.ToString(CultureInfo.InvariantCulture), ")");
}

/// <summary>
/// <b>内容装配器</b>：把 <c>combat.xlsx</c> 的 Tags / Objects / Weapons / Projectiles / Effects
/// 绑定成运行期的 <see cref="ContentRules"/> + <see cref="ContentIndex"/> 一组对象。
/// <para>
/// <b>两阶段绑定（为什么必须分两步）</b>：
/// </para>
/// <list type="number">
/// <item><b>建索引</b>：先扫一遍全部行，把 Id → 槽位号确定下来（物件 / 武器 / 子弹各一套）。
/// 槽位号按<b>表内行序</b>发号，同一份表每次装配结果完全相同（存档与回放依赖这一点）；</item>
/// <item><b>逐行解析</b>：此时任何外键（武器→物件、物件→武器契约、子弹→物件）都已有确定的槽位号可查，
/// "引用了一个不存在的 id"在装配期就被抓住，而不是进游戏第一次开火时。</item>
/// </list>
/// <para>
/// <b>为什么外键要在校验器之外再查一次</b>：校验器（<c>tools/data_pipeline/validate_content_xlsx.py</c>）
/// 与绑定器是两份独立代码。校验器漏掉一种引用（新加一列）时，绑定器若不查就会把 <see cref="ContentRef.None"/>
/// 静静写进 Def，表现为"这把枪打不出子弹"这种零报错的线上 bug。宁可装配期抛 <see cref="ContentException"/>。
/// </para>
/// <para>
/// <b>热路径纪律</b>：装配期允许字符串解析与分配；产出的 Def 里所有数值都是 <c>float</c>、
/// 所有交叉引用都是 int 槽位 / 哈希，运行期读取只剩数组下标与一次 switch。
/// </para>
/// </summary>
public sealed class ContentBinder
{
	// ── 列清单：与 combat.xlsx 第 1 行并行维护（结构性标识，不是游戏数值）──────────

	/// <summary>Tags 表必需列。</summary>
	/// <summary>Tags 表必需列。
	/// <para>★ <c>Family</c>（标签轴）是 2026-11-06 多轴标签扩展加进来的必需列：强化 / 图鉴 / 筛选按轴取范围。
	/// 它只做索引，不改变能力位（能力位仍只看 <c>Group</c>），所以对运行时热路径零影响。</para></summary>
	private static readonly string[] TagColumns =
		{ "TagId", "TagIndex", "Tier", "Family", "Category", "Group", "BitMask" };

	/// <summary>Weapons 表必需列。</summary>
	private static readonly string[] WeaponColumns =
	{
		"Id", "Trigger", "Delivery", "Aim", "FireInterval", "BaseDamage", "ProjectileSpeed", "Range",
		"SpreadDeg", "Pierce", "Knockback", "HitRadius", "ChargeTime",
		"ProjectileRef", "DamageType", "TeamLayer", "InheritWeaponStats",
		"ChainDepthLimit", "ChainShrink",
	};

	/// <summary>Projectiles 表必需列（T197：Id 即契约主键，外观/展示键随行携带）。</summary>
	private static readonly string[] ProjectileColumns =
	{
		"Id", "DisplayKey", "Motion", "Speed", "Radius", "Lifetime", "Damage", "Pierce", "ArtPack",
	};

	/// <summary>Affixes 表必需列。</summary>
	private static readonly string[] AffixColumns =
	{
		"AffixId", "DisplayKey", "ActionKind", "Trigger", "StatId", "Value", "Target",
		"ConditionTags", "CooldownSeconds", "MaxTriggers", "Priority", "Note",
	};

	/// <summary>AffixLinks 表必需列。</summary>
	private static readonly string[] AffixLinkColumns =
	{
		"OwnerKind", "OwnerId", "Slot", "AffixId", "Note",
	};

	/// <summary>Effects 表必需列（命中特效：存活时长 / 顿帧 / 震屏全部来自表）。</summary>
	private static readonly string[] EffectColumns =
	{
		"Id", "Lifetime", "HitStopMs", "ShakeIntensity",
	};

	/// <summary>
	/// ArtPacks 表列清单。T198 新增 <c>HitVisual</c> / <c>DeathVisual</c>（指向 Effects.Id）。
	/// <para>
	/// <b>只有 <c>Id</c> 是必需列</b>：老生成物 / 老表没有这两个新列时必须照样能装配
	/// （缺列 = 不配这类特效），否则「加一列表现字段」会让所有旧表失效。
	/// </para>
	/// </summary>
	private static readonly string[] ArtPackColumns =
	{
		"Id", "HitVisual", "DeathVisual",
	};

	private readonly ContentRules _rules;

	// 槽位号（按表内行序稳定发号）
	private readonly Dictionary<string, int> _weaponSlotById = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _projectileSlotById = new Dictionary<string, int>(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _effectSlotById = new Dictionary<string, int>(StringComparer.Ordinal);

	// 槽位号 → 表内行（第一阶段结果；第二阶段按下标遍历，不再查字典）
	private readonly List<ContentRow> _weaponRows = new List<ContentRow>();
	private readonly List<ContentRow> _projectileRows = new List<ContentRow>();
	private readonly List<ContentRow> _effectRows = new List<ContentRow>();
	private readonly List<ContentRow> _artPackRows = new List<ContentRow>();
	private readonly Dictionary<string, int> _artPackSlotById = new Dictionary<string, int>(StringComparer.Ordinal);

	private readonly List<ArtPackContract> _artPackContracts = new List<ArtPackContract>();

	// 已绑定的契约定（物件要挂它们）
	private readonly Dictionary<string, WeaponContract> _weaponsByDefId = new Dictionary<string, WeaponContract>(StringComparer.Ordinal);
	private readonly Dictionary<string, ProjectileContract> _projectilesByDefId = new Dictionary<string, ProjectileContract>(StringComparer.Ordinal);
	private readonly Dictionary<string, EffectContract> _effectsByDefId = new Dictionary<string, EffectContract>(StringComparer.Ordinal);

	// 本次绑定是否提供了 Effects 表：ArtPacks.HitVisual / DeathVisual 的外键只在有表时解析。
	private bool _hasEffectsTable;

	// 词条表（槽位号按 Affixes 行序稳定发号）
	private readonly List<AffixContract> _affixContracts = new List<AffixContract>();
	private readonly List<string> _affixIds = new List<string>();
	private readonly Dictionary<string, int> _affixSlotById = new Dictionary<string, int>(StringComparer.Ordinal);

	// (宿主类型, 宿主 id) → 4 个词条槽位（ContentIndex.NoneSlot = 空）
	private readonly Dictionary<(AffixOwnerKind Kind, string OwnerId), int[]> _affixSlotsByOwner =
		new Dictionary<(AffixOwnerKind Kind, string OwnerId), int[]>();

	/// <summary>ModifyStat（被动属性增量）词条的 id：不进行为索引，由 ProgressionContentTable/数值折叠消费。</summary>
	private readonly HashSet<string> _passiveAffixIds = new HashSet<string>(StringComparer.Ordinal);

	// 没有词条时复用的只读槽位数组（不要修改这个数组）
	private static readonly int[] NoAffixSlots =
		{ ContentIndex.NoneSlot, ContentIndex.NoneSlot, ContentIndex.NoneSlot, ContentIndex.NoneSlot };

	private ContentBinder(ContentRules rules)
	{
		_rules = rules ?? throw new ArgumentNullException(nameof(rules));
	}

	// ─────────────────────────────────────────────────────────────
	// 工厂入口
	// ─────────────────────────────────────────────────────────────

	/// <summary>由 <see cref="ContentRules"/> 构造绑定器。</summary>
	public static ContentBinder Create(ContentRules rules) =>
		new ContentBinder(rules);

	/// <summary>
	/// Tags 表 → <see cref="ContentRules"/>：tag 名按 <c>TagIndex</c> 排位。
	/// <para>
	/// <b>为什么按 TagIndex 而不是行序</b>：位矩阵的位号就是 tag 下标，表里允许为了可读性调整行序；
	/// TagIndex 是策划显式声明的稳定编号，按它排位才能保证"插一行 tag 不让所有位错位"。
	/// </para>
	/// <para>下标必须从 0 连续：位矩阵按连续下标分配位，空号会让每一位的含义整体漂移。</para>
	/// </summary>
	public static ContentRules LoadRules(ContentTable tags)
	{
		EnsureColumns(tags, TagColumns);

		var byIndex = new SortedDictionary<int, ContentRow>();
		var byId = new Dictionary<string, ContentRow>(StringComparer.Ordinal);
		for (int r = 0; r < tags.Rows.Count; r++)
		{
			ContentRow row = tags.Rows[r];
			string id = Required(row, "TagId");
			int index = ParseIntCell(row, "TagIndex");

			if (index < 0)
			{
				throw new ContentException(string.Concat(
					row.WhereOf("TagIndex"), "：tag 下标必须 >= 0，实际 ",
					index.ToString(CultureInfo.InvariantCulture), "。"));
			}
			if (byIndex.TryGetValue(index, out ContentRow? clash))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("TagIndex"), "：tag 下标 ", index.ToString(CultureInfo.InvariantCulture),
					" 与第 ", clash.RowNumber.ToString(CultureInfo.InvariantCulture), " 行的 '", clash.Get("TagId"),
					"' 重复（下标是位矩阵的位号，必须唯一）。"));
			}
			if (byId.TryGetValue(id, out ContentRow? sameId))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("TagId"), "：TagId '", id, "' 与第 ",
					sameId.RowNumber.ToString(CultureInfo.InvariantCulture), " 行重复。"));
			}
			byIndex.Add(index, row);
			byId.Add(id, row);
		}

		var names = new string[byIndex.Count];
		var families = new string[byIndex.Count];
		var tiers = new string[byIndex.Count];
		int expected = 0;
		foreach (KeyValuePair<int, ContentRow> pair in byIndex)
		{
			if (pair.Key != expected)
			{
				throw new ContentException(string.Concat(
					tags.Name, " TagIndex：tag 下标必须从 0 连续递增，缺少 ",
					expected.ToString(CultureInfo.InvariantCulture), "（下一行是 ",
					pair.Key.ToString(CultureInfo.InvariantCulture), "，tag '", pair.Value.Get("TagId"), "'）。"));
			}
			names[expected] = pair.Value.Get("TagId").Trim();

			// 轴（Family）是索引坐标系：认不出的轴名 = 表写错了，必须当场报错。
			// 若静默落成 None，这个 tag 就从所有「按轴取范围」的强化/图鉴里消失，属于最难查的静默失效。
			string rawFamily = pair.Value.Get("Family");
			TagFamily family = TagFamilies.Parse(rawFamily);
			if (family == TagFamily.None && !string.IsNullOrWhiteSpace(rawFamily))
			{
				throw new ContentException(string.Concat(
					pair.Value.WhereOf("Family"), "：tag '", names[expected], "' 的轴名 '", rawFamily.Trim(),
					"' 无法识别（合法值：", string.Join(" / ", TagFamilies.Names), "）。"));
			}
			families[expected] = TagFamilies.NameOf(family);

			// 层（Tier）：Logic 决定玩法 / Identity 只做标识匹配。同样是认不出就炸，不静默落 None。
			string rawTier = pair.Value.Get("Tier");
			TagTier tier = TagTiers.Parse(rawTier);
			if (tier == TagTier.None)
			{
				throw new ContentException(string.Concat(
					pair.Value.WhereOf("Tier"), "：tag '", names[expected], "' 的层名 '", (rawTier ?? string.Empty).Trim(),
					"' 无法识别（合法值：", string.Join(" / ", TagTiers.Names), "）。"));
			}

			// 层与轴必须自洽：轴属于标识层 → 层必须是 Identity，反之亦然。
			// 否则会出现「挂 Identity 轴的标签却声明成 Logic」这种半截状态，规则侧读得到它、编辑器面板却归类错。
			TagTier expectedTier = TagFamilies.TierOf(family);
			if (expectedTier != TagTier.None && expectedTier != tier)
			{
				throw new ContentException(string.Concat(
					pair.Value.WhereOf("Tier"), "：tag '", names[expected], "' 的轴 '", TagFamilies.NameOf(family),
					"' 属于 ", TagTiers.NameOf(expectedTier), " 层，但 Tier 写的是 '", TagTiers.NameOf(tier), "'。"));
			}
			tiers[expected] = TagTiers.NameOf(tier);
			expected++;
		}
		return ContentRules.FromTags(names, families, tiers);
	}

	/// <summary>
	/// 一步到位：从内容表构建内容集（T197 起不再有 Objects 表）。
	/// <para>顺序是"先 Tags → 再内容表"，因为后者依赖 Tag 的校验结果。</para>
	/// </summary>
	public static ContentSet BuildFrom(
		ContentTable tags,
		ContentTable weapons,
		ContentTable projectiles,
		ContentTable? effects = null,
		ContentTable? affixes = null,
		ContentTable? affixLinks = null,
		ContentTable? artPacks = null)
	{
		ContentRules rules = LoadRules(tags);
		var binder = new ContentBinder(rules);
		return binder.BindAll(weapons, projectiles, effects, affixes, affixLinks, artPacks);
	}

	// ─────────────────────────────────────────────────────────────
	// 阶段一：建索引（Id → 槽位号）
	// ─────────────────────────────────────────────────────────────

	/// <summary>建立 Weapons 表的 id 索引；重复 id 抛中文异常。</summary>
	public IReadOnlyDictionary<string, int> IndexWeapons(ContentTable weapons)
	{
		EnsureColumns(weapons, WeaponColumns);
		_weaponRows.Clear();
		_weaponSlotById.Clear();
		for (int i = 0; i < weapons.Rows.Count; i++)
		{
			ContentRow row = weapons.Rows[i];
			string id = Required(row, "Id");
			if (_weaponSlotById.TryGetValue(id, out int existing))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Id"), "：Weapons 表 id '", id, "' 重复（第 ",
					_weaponRows[existing].RowNumber.ToString(CultureInfo.InvariantCulture), " 行已有同名武器）。"));
			}
			_weaponSlotById.Add(id, i);
			_weaponRows.Add(row);
		}
		return _weaponSlotById;
	}

	/// <summary>建立 Projectiles 表的 id 索引；重复 id 抛中文异常。</summary>
	public IReadOnlyDictionary<string, int> IndexProjectiles(ContentTable projectiles)
	{
		EnsureColumns(projectiles, ProjectileColumns);
		_projectileRows.Clear();
		_projectileSlotById.Clear();
		for (int i = 0; i < projectiles.Rows.Count; i++)
		{
			ContentRow row = projectiles.Rows[i];
			string id = Required(row, "Id");
			if (_projectileSlotById.TryGetValue(id, out int existing))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Id"), "：Projectiles 表 id '", id, "' 重复（第 ",
					_projectileRows[existing].RowNumber.ToString(CultureInfo.InvariantCulture), " 行已有同名子弹）。"));
			}
			_projectileSlotById.Add(id, i);
			_projectileRows.Add(row);
		}
		return _projectileSlotById;
	}

	/// <summary>建立 Effects 表的 id 索引；重复 id 抛中文异常。</summary>
	public IReadOnlyDictionary<string, int> IndexEffects(ContentTable effects)
	{
		EnsureColumns(effects, EffectColumns);
		_hasEffectsTable = true;
		_effectRows.Clear();
		_effectSlotById.Clear();
		for (int i = 0; i < effects.Rows.Count; i++)
		{
			ContentRow row = effects.Rows[i];
			string id = Required(row, "Id");
			if (_effectSlotById.TryGetValue(id, out int existing))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Id"), "：Effects 表 id '", id, "' 重复（第 ",
					_effectRows[existing].RowNumber.ToString(CultureInfo.InvariantCulture), " 行已有同名特效）。"));
			}
			_effectSlotById.Add(id, i);
			_effectRows.Add(row);
		}
		return _effectSlotById;
	}

	/// <summary>建立 ArtPacks 表的 id 索引；重复 id 抛中文异常。</summary>
	public IReadOnlyDictionary<string, int> IndexArtPacks(ContentTable artPacks)
	{
		// 只有 Id 是必需列（HitVisual / DeathVisual 是 T198 的可选新列）。
		EnsureColumns(artPacks, new[] { ArtPackColumns[0] });
		_artPackRows.Clear();
		_artPackSlotById.Clear();
		for (int i = 0; i < artPacks.Rows.Count; i++)
		{
			ContentRow row = artPacks.Rows[i];
			string id = Required(row, "Id");
			if (_artPackSlotById.TryGetValue(id, out int existing))
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Id"), "：ArtPacks 表 id '", id, "' 重复（第 ",
					_artPackRows[existing].RowNumber.ToString(CultureInfo.InvariantCulture), " 行已有同名外观包）。"));
			}
			_artPackSlotById.Add(id, i);
			_artPackRows.Add(row);
		}
		return _artPackSlotById;
	}

	// ─────────────────────────────────────────────────────────────
	// 阶段二：逐行绑定
	// ─────────────────────────────────────────────────────────────

	/// <summary>
	/// 读一个<b>可选列</b>的字符串值（缺列 / 空单元格 → 空串）。
	/// <para>
	/// <b>为什么不抛异常</b>：可选列的存在与否属于表格式版本差异，不是数据错误。
	/// 老表（或别人手里的一份旧表）没有 <c>VisualPack</c> 列时必须照样能装配，
	/// 否则"加一列美术字段"就会让所有旧表失效 —— 这正是规则7 要避免的「新增功能不大改」。
	/// </para>
	/// </summary>
	private static string OptionalCell(ContentRow row, string column)
	{
		// 缺列与空值是两种语义：Has 先判列在不在（老表），Get 再取值。
		return row.Has(column) ? row.Get(column).Trim() : string.Empty;
	}

	/// <summary>绑定 Weapons 表的一行。外键指向 Projectiles / ArtPacks 时必须已建索引。</summary>
	public WeaponContract BindWeapon(ContentRow row)
	{
		if (row is null)
		{
			throw new ArgumentNullException(nameof(row));
		}

		string id = Required(row, "Id");
		int slot = SlotIn(_weaponRows, row, "Weapons");

		WeaponTrigger trigger = ParseEnumCell<WeaponTrigger>(row, "Trigger");
		WeaponDelivery delivery = ParseEnumCell<WeaponDelivery>(row, "Delivery");
		WeaponAimKind aim = ParseEnumCell<WeaponAimKind>(row, "Aim");
		DamageType damageType = ParseEnumOrCell(row, "DamageType", DamageType.None);
		TeamId teamLayer = ParseEnumOrCell(row, "TeamLayer", TeamId.Neutral);
		bool inherit = ParseBoolCell(row, "InheritWeaponStats");
		int chainDepthLimit = ParseIntCellOr(row, "ChainDepthLimit", 0);
		float chainShrink = ParseFloatCellOr(row, "ChainShrink", 0f);

		int[] slots = AffixSlotsOf(AffixOwnerKind.Weapon, Required(row, "Id"));

		return new WeaponContract(
			id: slot,
			defId: id,
			trigger: trigger,
			delivery: delivery,
			aim: aim,
			damageType: damageType,
			teamLayer: teamLayer,
			inheritWeaponStats: inherit,
			// 旧表没有 PelletsPerShot 列：缺列 = 0 = 单发（与契约的「0 = 单发」语义一致）。
			multiProjectile: ParseIntCellOr(row, "PelletsPerShot", 0),
			chainDepthLimit: chainDepthLimit,
			chainShrink: chainShrink,
			projectile: ResolveRef(row, "ProjectileRef", RefDomain.Projectiles),
			displayKey: OptionalCell(row, "DisplayKey"),
			fireDelay: ParseFloatCell(row, "FireInterval"),
			damage: ParseFloatCell(row, "BaseDamage"),
			speed: ParseFloatCell(row, "ProjectileSpeed"),
			range: ParseFloatCell(row, "Range"),
			spreadDegrees: ParseFloatCell(row, "SpreadDeg"),
			hitRadius: ParseFloatCell(row, "HitRadius"),
			knockback: ParseFloatCell(row, "Knockback"),
			pierce: ParseFloatCell(row, "Pierce"),
			chargeTime: ParseFloatCell(row, "ChargeTime"),
			// 三段时序列是可选列：缺列 = 0（瞬发），由校验器保证真表必填。
			windupTime: ParseFloatCell(row, "WindupTime"),
			activeTime: ParseFloatCell(row, "ActiveTime"),
			recoveryTime: ParseFloatCell(row, "RecoveryTime"),
			// 武器外观：可选列（T197 删除 Objects 后成为唯一来源；T198 起命中特效也由它指向的外观包描述）。
			artPack: OptionalCell(row, "ArtPack"),
			affixSlot0: slots[0],
			affixSlot1: slots[1],
			affixSlot2: slots[2],
			affixSlot3: slots[3],
			affixCount: CountAffixSlots(slots));
	}

	/// <summary>绑定 Projectiles 表的一行（T197：Id 即契约主键）。</summary>
	public ProjectileContract BindProjectile(ContentRow row)
	{
		if (row is null)
		{
			throw new ArgumentNullException(nameof(row));
		}

		string id = Required(row, "Id");
		int slot = SlotIn(_projectileRows, row, "Projectiles");

		int[] slots = AffixSlotsOf(AffixOwnerKind.Projectile, id);

		return new ProjectileContract(
			id: slot,
			defId: id,
			motion: ParseEnumCell<ProjectileMotionKind>(row, "Motion"),
			speed: ParseFloatCell(row, "Speed"),
			radius: ParseFloatCell(row, "Radius"),
			lifetime: ParseFloatCell(row, "Lifetime"),
			damage: ParseFloatCell(row, "Damage"),
			pierce: ParseFloatCell(row, "Pierce"),
			affixSlot0: slots[0],
			affixSlot1: slots[1],
			affixSlot2: slots[2],
			affixSlot3: slots[3],
			affixCount: CountAffixSlots(slots),
			artPack: OptionalCell(row, "ArtPack"),
			displayKey: OptionalCell(row, "DisplayKey"));
	}

	/// <summary>
	/// 绑定 Affixes / AffixLinks（运行期只剩词条执行器这一条死亡派生路径）。
	/// </summary>
	private void BuildAffixTables(ContentTable? affixes, ContentTable? affixLinks)
	{
		_affixContracts.Clear();
		_affixIds.Clear();
		_affixSlotById.Clear();
		_affixSlotsByOwner.Clear();
		_passiveAffixIds.Clear();

		if (affixes is not null)
		{
			EnsureColumns(affixes, AffixColumns);
			for (int i = 0; i < affixes.Rows.Count; i++)
			{
				ContentRow row = affixes.Rows[i];
				string id = Required(row, "AffixId");
				if (_affixSlotById.ContainsKey(id) || _passiveAffixIds.Contains(id))
				{
					throw new ContentException(string.Concat(
						row.WhereOf("AffixId"), "：AffixId '", id, "' 重复（词条表 id 必须唯一）。"));
				}
				int slot = _affixContracts.Count;
				AffixContract? contract = BindAffix(row, slot);
				if (contract is null)
				{
					// ModifyStat：只属于数值折叠，不进行为词条索引。
					continue;
				}
				_affixContracts.Add(contract.Value);
				_affixIds.Add(id);
				_affixSlotById.Add(id, slot);
			}
		}

		if (affixLinks is not null)
		{
			EnsureColumns(affixLinks, AffixLinkColumns);
			if (affixes is null)
			{
				throw new ContentException(string.Concat(
					affixLinks.Name, "：提供了 AffixLinks 表，但没有提供 Affixes 表（外键无处可指）。"));
			}
			for (int i = 0; i < affixLinks.Rows.Count; i++)
			{
				BindAffixLink(affixLinks.Rows[i]);
			}
		}
	}

	/// <summary>绑定 Affixes 表的一行。</summary>
	private AffixContract? BindAffix(ContentRow row, int slot)
	{
		string id = Required(row, "AffixId");
		string triggerText = row.Get("Trigger").Trim();
		if (triggerText.Length == 0)
		{
			throw new ContentException(string.Concat(row.WhereOf("Trigger"), "：必填字段为空。"));
		}
		AffixTrigger trigger = ParseEnumCell<AffixTrigger>(row, "Trigger");

		string actionText = row.Get("ActionKind").Trim();
		if (actionText.Length == 0)
		{
			throw new ContentException(string.Concat(row.WhereOf("ActionKind"), "：必填字段为空。"));
		}
		AffixAction action = ParseEnumCell<AffixAction>(row, "ActionKind");

		if (action == AffixAction.ModifyStat)
		{
			if (trigger != AffixTrigger.Passive)
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Trigger"), "：ActionKind=ModifyStat 的 Trigger 必须是 Passive，实际 ", trigger.ToString(), "。"));
			}
			_passiveAffixIds.Add(id);
			return null;
		}

		if (trigger == AffixTrigger.Passive)
		{
			throw new ContentException(string.Concat(
				row.WhereOf("Trigger"), "：Trigger=Passive 只能用于 ActionKind=ModifyStat，实际 ActionKind=", action.ToString(), "。"));
		}

		switch (trigger)
		{
			case AffixTrigger.OnHit:
			case AffixTrigger.OnExpire:
				break;
			default:
				// 枚举加了成员却没有执行器分支 = 词条永远不触发且不报错，必须在装配期拦下（规则5 §3.4-D）。
				throw new ContentException(string.Concat(
					row.WhereOf("Trigger"), "：词条触发事件 ", trigger.ToString(),
					" 尚未在 AffixTriggerSystem 里实现（请实现它，或从枚举里删掉）。"));
		}

		int targetSlot = ContentIndex.NoneSlot;
		string target = row.Get("Target").Trim();
		if (action == AffixAction.SpawnProjectile)
		{
			if (target.Length == 0)
			{
				throw new ContentException(string.Concat(
					row.WhereOf("Target"), "：ActionKind=SpawnProjectile 时 Target 必填（必须指向 Projectiles.Id）。"));
			}
			if (!_projectileSlotById.TryGetValue(target, out targetSlot))
			{
				throw MissingForeignKey(row, "Target", target, "Projectiles", "Id");
			}
		}
		else if (target.Length > 0)
		{
			// T197 删除了 Objects 目标域：Target 只对 SpawnProjectile 有意义，其他动作填了就是表没跟上。
			throw new ContentException(string.Concat(
				row.WhereOf("Target"), "：Target 只用于 ActionKind=SpawnProjectile，ActionKind=", action.ToString(),
				" 不再有可指向的物件目标域（T197 已删除 Objects 表）。"));
		}

		// 规则值层已在 T162 删除：Value 直接是 float。空单元格容忍为 0，非法文本报中文错误（与 ParseFloatCellOr 一致）。
		float value = ParseFloatCellOr(row, "Value", 0f);

		float cooldown = ParseFloatCellOr(row, "CooldownSeconds", 0f);
		if (cooldown < 0f)
		{
			throw new ContentException(string.Concat(
				row.WhereOf("CooldownSeconds"), "：冷却必须 >= 0（0 = 每次都触发），实际 ", cooldown.ToString(CultureInfo.InvariantCulture), "。"));
		}

		int maxTriggers = ParseIntCellOr(row, "MaxTriggers", -1);
		if (maxTriggers < -1)
		{
			throw new ContentException(string.Concat(
				row.WhereOf("MaxTriggers"), "：必须 >= -1（-1 = 无限），实际 ", maxTriggers.ToString(CultureInfo.InvariantCulture), "。"));
		}

		int priority = ParseIntCellOr(row, "Priority", 0);

		// T197：Objects 标签网格已删除，条件位集无从建立。表里若仍配了 ConditionTags，
		// 显式保留「有条件」标记，由执行器判定为不匹配——不能静默降级成「无条件」。
		bool hasConditions = !string.IsNullOrWhiteSpace(row.Get("ConditionTags"));

		return new AffixContract(
			id: slot,
			defHash: ContentHash.Fnv1a32(id),
			trigger: trigger,
			actionKind: action,
			targetObjectSlot: targetSlot,
			value: value,
			cooldownSeconds: cooldown,
			maxTriggers: maxTriggers,
			priority: priority,
			conditionMask0: 0,
			conditionMask1: 0,
			hasConditions: hasConditions);
	}

	/// <summary>绑定 AffixLinks 的一行：校验宿主/词条外键、Slot 唯一且 0..3。</summary>
	private void BindAffixLink(ContentRow row)
	{
		AffixOwnerKind kind = ParseEnumCell<AffixOwnerKind>(row, "OwnerKind");
		string ownerId = Required(row, "OwnerId");

		bool ownerExists;
		string ownerTable;
		switch (kind)
		{
			case AffixOwnerKind.Projectile:
				ownerExists = _projectileSlotById.ContainsKey(ownerId);
				ownerTable = "Projectiles";
				break;
			case AffixOwnerKind.Weapon:
				ownerExists = _weaponSlotById.ContainsKey(ownerId);
				ownerTable = "Weapons";
				break;
			default:
				// 枚举加了成员却没实现 = 静默失效，宁可装配期炸（规则5 §3.4-D）。
				throw new ContentException(string.Concat(
					row.WhereOf("OwnerKind"), "：尚未实现的词条宿主类型 ", kind.ToString(), "（ContentBinder.BindAffixLink）。"));
		}
		if (!ownerExists)
		{
			throw MissingForeignKey(row, "OwnerId", ownerId, ownerTable, "Id");
		}

		int slot = ParseIntCell(row, "Slot");
		if (slot < 0 || slot >= AffixContract.MaxSlotsPerOwner)
		{
			throw new ContentException(string.Concat(
				row.WhereOf("Slot"), "：Slot 必须在 0..", (AffixContract.MaxSlotsPerOwner - 1).ToString(CultureInfo.InvariantCulture),
				"，实际 ", slot.ToString(CultureInfo.InvariantCulture), "。"));
		}

		string affixId = Required(row, "AffixId");
		if (_passiveAffixIds.Contains(affixId))
		{
			throw new ContentException(string.Concat(
				row.WhereOf("AffixId"), "：词条 '", affixId, "' 是 ModifyStat（被动属性增量），由数值折叠消费，",
				"不能挂到行为宿主 ", kind.ToString(), " '", ownerId, "' 上。AffixLinks 只能指向行为词条。"));
		}
		if (!_affixSlotById.TryGetValue(affixId, out int affixSlot))
		{
			throw MissingForeignKey(row, "AffixId", affixId, "Affixes", "AffixId");
		}

		var key = (kind, ownerId);
		if (!_affixSlotsByOwner.TryGetValue(key, out int[]? slots))
		{
			slots = NewAffixSlots();
			_affixSlotsByOwner.Add(key, slots);
		}
		if (slots[slot] != ContentIndex.NoneSlot)
		{
			throw new ContentException(string.Concat(
				row.WhereOf("Slot"), "：宿主 ", kind.ToString(), " '", ownerId, "' 的 Slot ", slot.ToString(CultureInfo.InvariantCulture),
				" 已经挂了词条 '", _affixIds[slots[slot]], "'（同一宿主内 Slot 必须唯一）。"));
		}
		slots[slot] = affixSlot;
	}

	private static int[] NewAffixSlots() =>
		new[] { ContentIndex.NoneSlot, ContentIndex.NoneSlot, ContentIndex.NoneSlot, ContentIndex.NoneSlot };

	/// <summary>取宿主已挂的词条槽位数组（无词条时返回共享的只读空数组）。</summary>
	private int[] AffixSlotsOf(AffixOwnerKind kind, string ownerId) =>
		_affixSlotsByOwner.TryGetValue((kind, ownerId), out int[]? slots) ? slots : NoAffixSlots;

	private static int CountAffixSlots(int[] slots)
	{
		int count = 0;
		for (int i = 0; i < slots.Length; i++)
		{
			if (slots[i] != ContentIndex.NoneSlot)
			{
				count++;
			}
		}
		return count;
	}

	/// <summary>绑定 Effects 表的一行（T197：Id 即契约主键；外观/展示键随行携带）。</summary>
	public EffectContract BindEffect(ContentRow row)
	{
		if (row is null)
		{
			throw new ArgumentNullException(nameof(row));
		}

		string id = Required(row, "Id");
		int slot = SlotIn(_effectRows, row, "Effects");

		return new EffectContract(
			id: slot,
			defId: id,
			lifetimeSeconds: ParseFloatCell(row, "Lifetime"),
			hitStopMs: ParseFloatCell(row, "HitStopMs"),
			shakeIntensity: ParseFloatCell(row, "ShakeIntensity"),
			artPack: OptionalCell(row, "ArtPack"),
			displayKey: OptionalCell(row, "DisplayKey"));
	}

	/// <summary>
	/// 绑定 ArtPacks 表的一行（T198：命中 / 销毁特效的唯一来源）。
	/// <para>
	/// <c>HitVisual</c> / <c>DeathVisual</c> 是可选列：老表缺列 = 不配这类特效。
	/// 有列且有值时必须是真实 <c>Effects.Id</c>；未传 Effects 表的绑定（纯物件/武器规则单测）
	/// 跳过外键解析，与外键口径的既有约定一致。
	/// </para>
	/// </summary>
	public ArtPackContract BindArtPack(ContentRow row)
	{
		if (row is null)
		{
			throw new ArgumentNullException(nameof(row));
		}

		string id = Required(row, "Id");
		int slot = SlotIn(_artPackRows, row, "ArtPacks");

		ContentRef hitVisual = _hasEffectsTable
			? ResolveRef(row, "HitVisual", RefDomain.Effects)
			: default;
		ContentRef deathVisual = _hasEffectsTable
			? ResolveRef(row, "DeathVisual", RefDomain.Effects)
			: default;

		return new ArtPackContract(slot, id, hitVisual, deathVisual);
	}

	// ─────────────────────────────────────────────────────────────
	// 全量装配
	// ─────────────────────────────────────────────────────────────

	/// <summary>两阶段绑定全部内容表，返回内容集（T197 起没有 Objects 表）。</summary>
	public ContentSet BindAll(
		ContentTable weapons,
		ContentTable projectiles,
		ContentTable? effects = null,
		ContentTable? affixes = null,
		ContentTable? affixLinks = null,
		ContentTable? artPacks = null)
	{
		// 阶段一：建索引（后面所有外键都靠它）
		IndexWeapons(weapons);
		IndexProjectiles(projectiles);
		_hasEffectsTable = effects is not null;
		if (effects is not null)
		{
			IndexEffects(effects);
		}
		else
		{
			// 没有 Effects 表 = 这张表不被本次绑定消费（老调用方 / 纯绑定单测）。
			// 此时 ArtPacks.HitVisual / DeathVisual 一律取 default，不解析外键（见 BindArtPack 的说明）。
			_effectRows.Clear();
			_effectSlotById.Clear();
		}

		// 外观包（T198）：老调用方不传表 = 本次绑定不消费它，外观包索引为空。
		_artPackRows.Clear();
		_artPackSlotById.Clear();
		_artPackContracts.Clear();
		if (artPacks is not null)
		{
			IndexArtPacks(artPacks);
		}

		// 词条：在索引建好之后、绑定 Weapons/Projectiles 之前装配。
		// BindWeapon / BindProjectile 要读词条槽位，所以必须先于它们完成。
		BuildAffixTables(affixes, affixLinks);

		// 阶段二 A：先绑子表（物件要挂它们）。
		// 契约的槽位号按"子表行序"，与物件槽位号是两套编号，互不影响。
		_weaponsByDefId.Clear();
		_projectilesByDefId.Clear();
		_effectsByDefId.Clear();
		for (int i = 0; i < _weaponRows.Count; i++)
		{
			WeaponContract weapon = BindWeapon(_weaponRows[i]);
			if (!_weaponsByDefId.TryAdd(weapon.DefId, weapon))
			{
				throw new ContentException(string.Concat("Weapons 表：武器 '", weapon.DefId, "' 绑定两次（索引与行不一致）。"));
			}
		}
		for (int i = 0; i < _projectileRows.Count; i++)
		{
			ProjectileContract projectile = BindProjectile(_projectileRows[i]);
			if (!_projectilesByDefId.TryAdd(projectile.DefId, projectile))
			{
				throw new ContentException(string.Concat("Projectiles 表：子弹 '", projectile.DefId, "' 绑定两次（索引与行不一致）。"));
			}
		}
		for (int i = 0; i < _effectRows.Count; i++)
		{
			EffectContract effect = BindEffect(_effectRows[i]);
			if (!_effectsByDefId.TryAdd(effect.DefId, effect))
			{
				throw new ContentException(string.Concat("Effects 表：命中特效 '", effect.DefId, "' 绑定两次（索引与行不一致）。"));
			}
		}
		for (int i = 0; i < _artPackRows.Count; i++)
		{
			_artPackContracts.Add(BindArtPack(_artPackRows[i]));
		}

		// 阶段二 B：按表内行序把所有契约登记进运行期索引。
		var index = new ContentIndex { Name = weapons.Name };
		for (int i = 0; i < _affixContracts.Count; i++)
		{
			AffixContract affix = _affixContracts[i];
			index.RegisterAffix(_affixIds[i], in affix);
		}
		for (int i = 0; i < _weaponRows.Count; i++)
		{
			index.RegisterWeapon(_weaponsByDefId[Required(_weaponRows[i], "Id")]);
		}
		for (int i = 0; i < _projectileRows.Count; i++)
		{
			index.RegisterProjectile(_projectilesByDefId[Required(_projectileRows[i], "Id")]);
		}
		for (int i = 0; i < _effectRows.Count; i++)
		{
			index.RegisterEffect(_effectsByDefId[Required(_effectRows[i], "Id")]);
		}
		for (int i = 0; i < _artPackContracts.Count; i++)
		{
			index.RegisterArtPack(_artPackContracts[i]);
		}

		return new ContentSet(_rules, index);
	}

	// ─────────────────────────────────────────────────────────────
	// 单元格解释
	// ─────────────────────────────────────────────────────────────

	private static void EnsureColumns(ContentTable table, string[] required)
	{
		if (table is null)
		{
			throw new ArgumentNullException(nameof(table));
		}
		for (int i = 0; i < required.Length; i++)
		{
			bool found = false;
			for (int c = 0; c < table.Columns.Count; c++)
			{
				if (string.Equals(table.Columns[c], required[i], StringComparison.Ordinal))
				{
					found = true;
					break;
				}
			}
			if (!found)
			{
				throw new ContentException(string.Concat(
					table.Name, "：表头缺少列 '", required[i], "'（docs/rules/04 §5.2 四行表头，第 1 行必须是字段名）。"));
			}
		}
	}

	/// <summary>表头里是否有该列（可选列的兼容判据：有列才读，没列走缺省值）。</summary>
	private static bool HasColumn(ContentTable table, string column)
	{
		for (int c = 0; c < table.Columns.Count; c++)
		{
			if (string.Equals(table.Columns[c], column, StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	private static string Required(ContentRow row, string column)
	{
		string text = row.Get(column).Trim();
		if (text.Length == 0)
		{
			throw new ContentException(string.Concat(row.WhereOf(column), "：必填字段为空。"));
		}
		return text;
	}

	private static int ParseIntCell(ContentRow row, string column)
	{
		string text = row.Get(column).Trim();
		if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
		{
			throw new ContentException(string.Concat(row.WhereOf(column), " 列 '", text, "'：无法解析为整数。"));
		}
		return value;
	}

	private static int ParseIntCellOr(ContentRow row, string column, int fallback)
	{
		string text = row.Get(column).Trim();
		return text.Length == 0 ? fallback : ParseIntCell(row, column);
	}

	private static float ParseFloatCell(ContentRow row, string column)
	{
		string text = row.Get(column).Trim();
		if (!TryParseFloat(text, out float value))
		{
			throw new ContentException(string.Concat(row.WhereOf(column), " 列 '", text, "'：无法解析为数字。"));
		}
		return value;
	}

	private static float ParseFloatCellOr(ContentRow row, string column, float fallback)
	{
		string text = row.Get(column).Trim();
		return text.Length == 0 ? fallback : ParseFloatCell(row, column);
	}

	private static bool TryParseFloat(string text, out float value)
	{
		if (text.Length == 0)
		{
			value = 0f;
			return false;
		}
		if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
		{
			return true;
		}
		// 中文区域会把 1,25 存成文本；宽容读取，避免策划被小数点坑（规则4 §5.5 要求写 . ，但不该因此卡住构建）。
		return text.IndexOf('.') < 0
			&& float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
	}

	private static bool ParseBoolCell(ContentRow row, string column)
	{
		string text = row.Get(column).Trim();
		if (text.Length == 0)
		{
			return false;
		}
		if (bool.TryParse(text, out bool value))
		{
			return value;
		}
		if (text == "1" || string.Equals(text, "是", StringComparison.Ordinal))
		{
			return true;
		}
		if (text == "0" || string.Equals(text, "否", StringComparison.Ordinal))
		{
			return false;
		}
		throw new ContentException(string.Concat(row.WhereOf(column), " 列 '", text, "'：无法解析为布尔（TRUE/FALSE/1/0/是/否）。"));
	}

	private static TEnum ParseEnumCell<TEnum>(ContentRow row, string column)
		where TEnum : struct, Enum
	{
		string text = Required(row, column);
		if (!Enum.TryParse(text, ignoreCase: true, out TEnum value) || !Enum.IsDefined(typeof(TEnum), value))
		{
			throw new ContentException(string.Concat(
				row.WhereOf(column), " 列 '", text, "'：不是 ", typeof(TEnum).Name, " 的成员（可用：",
				string.Join("/", Enum.GetNames(typeof(TEnum))), "）。"));
		}
		return value;
	}

	private static TEnum ParseEnumOrCell<TEnum>(ContentRow row, string column, TEnum fallback)
		where TEnum : struct, Enum
	{
		string text = row.Get(column).Trim();
		return text.Length == 0 ? fallback : ParseEnumCell<TEnum>(row, column);
	}

	// ─────────────────────────────────────────────────────────────
	// 外键解析
	// ─────────────────────────────────────────────────────────────

	private enum RefDomain
	{
		Weapons,
		Projectiles,
		Effects,
	}

	/// <summary>
	/// 解析引用列：目标必须是对应表里真实存在的 id，否则抛"两表两 id"都点名的中文异常。
	/// </summary>
	private ContentRef ResolveRef(ContentRow row, string column, RefDomain domain)
	{
		string text = row.Get(column).Trim();
		if (text.Length == 0)
		{
			return ContentRef.Empty;
		}

		bool found;
		switch (domain)
		{
			case RefDomain.Weapons:
				found = _weaponSlotById.ContainsKey(text);
				break;
			case RefDomain.Projectiles:
				found = _projectileSlotById.ContainsKey(text);
				break;
			case RefDomain.Effects:
				found = _effectSlotById.ContainsKey(text);
				break;
			default:
				// 新加引用域却没在这里实现 = 编译期抓不到的静默失效，宁可当场炸（规则14）。
				throw new ContentException(string.Concat(
					row.WhereOf(column), "：未知的引用域 ", domain.ToString(), "（ContentBinder.ResolveRef 未实现）。"));
		}

		if (!found)
		{
			throw MissingForeignKey(row, column, text, TableNameOf(domain), "Id");
		}
		return new ContentRef(ContentHash.Fnv1a32(text), 1f, text);
	}

	private static string TableNameOf(RefDomain domain) => domain switch
	{
		RefDomain.Weapons => "Weapons",
		RefDomain.Projectiles => "Projectiles",
		RefDomain.Effects => "Effects",
		_ => throw new ArgumentOutOfRangeException(nameof(domain), domain, "未知的引用域。"),
	};

	private static ContentException MissingForeignKey(ContentRow row, string column, string target, string targetTable, string targetColumn) =>
		new ContentException(string.Concat(
			row.WhereOf(column), "：引用的 id '", target, "' 在 ", targetTable, " 表的 ", targetColumn,
			" 列里不存在（", row.Table, '.', column, " → ", targetTable, '.', targetColumn, " 外键缺失）。"));

	private static int SlotIn(List<ContentRow> rows, ContentRow row, string table)
	{
		for (int i = 0; i < rows.Count; i++)
		{
			if (ReferenceEquals(rows[i], row))
			{
				return i;
			}
		}
		throw new ContentException(string.Concat(
			table, "：这一行（第 ", row.RowNumber.ToString(CultureInfo.InvariantCulture),
			" 行）不在本绑定器的索引里 —— 单行绑定必须先 Index", table, "。"));
	}
}

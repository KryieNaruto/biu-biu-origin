using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data.Content;

namespace Game.Data;

/// <summary>
/// 角色内容的**注册清单**（v1）：把 Excel 的 Characters / StatPacks / SkillLoads 三张表
/// 翻译成运行时仓库里的一批对象。
/// <para>
/// <b>为什么需要一个这样的类，而不是在加载器里散着注册</b>：
/// </para>
/// <list type="bullet">
/// <item>它是「数据 → 运行时」的唯一接缝：换一种数据来源（Excel / JSON / 编辑器 Resource）只需要换这个类的填充方式；</item>
/// <item>它可以被<u>无引擎测试</u>直接填充，因此「策划改了表以后装配是否仍然正确」可以在 CI 里验证；</item>
/// <item>等 <c>tools/data_pipeline</c> 的 xlsx→json 生成器落地后，只需要写一个
/// <c>LoadFromGeneratedJson()</c> 来调用这里的 Rebuild 系列方法，本文件其余部分不动（规则7）。</item>
/// </list>
/// </summary>
public sealed class CharacterContentSet
{
	/// <summary>角色定义仓库。</summary>
	public ActorDefinitionRegistry Definitions { get; } = new ActorDefinitionRegistry();

	/// <summary>数值包仓库。</summary>
	public StatPackageRepository StatPacks { get; } = new StatPackageRepository();

	/// <summary>技能包仓库。</summary>
	public SkillLoadoutRegistry Loadouts { get; } = new SkillLoadoutRegistry();

	/// <summary>
	/// 装配清单仓库（v1 追加）：Excel 的 <c>Assemblies</c> / <c>VariantAssembly</c> / <c>VisualPacks</c> /
	/// <c>CameraPacks</c> / <c>InputPacks</c> / <c>Weapons</c> 六张表在这里落地成"可生成的变体"。
	/// <para>
	/// <b>为什么它是仓库上的一个属性而不是一堆静态字段</b>：宿主、HUD、截图脚本都要按变体 id 查装配；
	/// 放在内容集上意味着"一份内容集 = 一份可查询的角色清单"，测试也无引擎即可查询（不需要 Godot）。
	/// </para>
	/// </summary>
	public CharacterAssemblyRepository Assemblies { get; } = new CharacterAssemblyRepository();

	/// <summary>combat.xlsx / VisualPacks 的运行期目录（怪物/武器/子弹的外观来源）。</summary>
	public CombatVisualPackCatalog CombatVisualPacks { get; private set; } = CombatVisualPackCatalog.Empty;

	/// <summary>
	/// v1 测试人物（「人物槽位就是测试人物」需求）的装配 id 与默认变体 id。
	/// <para>它们是**数据的入口点**（宿主按名字找到要生成谁），不是数值：数值全在数值包/武器行里。</para>
	/// </summary>
	public const string HeroAssemblyId = "hero";

	/// <summary>默认（标准）变体 id。</summary>
	public const string HeroDefaultVariantId = "test_hero";

	/// <summary>测试人物 4 个变体共用的成长层数值包 id（成长层与 Base 正交：换变体不改成长）。</summary>
	public const string HeroGrowthPackageId = "test_hero_growth";

	/// <summary>是否已经构建过（防止重复注册）。</summary>
	public bool IsBuilt { get; private set; }

	/// <summary>
	/// **按行填充**（唯一正式入口）：把一张表的一行数据注册成运行时对象。
	/// <para>
	/// <b>为什么要把「一行 Excel」拆成公开方法</b>：v1 时内置副本与 <c>characters.xlsx</c> 是两份
	/// 各自手写的内容，靠人工保持同步 —— 一旦漂移就出现「策划改表但游戏没变」这类最难排查的事故。
	/// 把注册拆成逐行方法之后，<b>xlsx 读取与内置副本走的是同一条代码路径</b>，
	/// 于是两者是否一致可以被机械比对，而不是靠人眼（见 <c>tests/Characters/CharacterXlsxParityTests</c>）。
	/// </para>
	/// <para>
	/// <b>累积语义</b>：数值包与技能包在表里都是「一个包里的第 N 行」，而仓库里它们是**一次成型的不可变值**。
	/// 所以 <c>RegisterPackRow</c> / <c>RegisterLoadoutRow</c> 只做累积，真正入仓发生在
	/// <see cref="FlushLoadouts"/> / <see cref="FlushStatPacks"/>。
	/// </para>
	/// <para>
	/// 调用顺序有意义：数值包与技能包必须先于角色行，因为角色行引用前两者的 id。
	/// </para>
	/// </summary>
	public void RegisterPackRow(string packId, StatLayer layer, StatId stat, float value)
	{
		_statPackRows.Add(new StatPackRow(packId, layer, stat, value));
	}

	/// <summary>表里的一行数值包数据（累积期用）。</summary>
	private readonly struct StatPackRow
	{
		public StatPackRow(string packId, StatLayer layer, StatId stat, float value)
		{
			PackId = packId;
			Layer = layer;
			Stat = stat;
			Value = value;
		}

		public string PackId { get; }

		public StatLayer Layer { get; }

		public StatId Stat { get; }

		public float Value { get; }
	}

	/// <summary>累积的数值包行（保持表内顺序，flush 时按包聚合）。</summary>
	private readonly System.Collections.Generic.List<StatPackRow> _statPackRows = new System.Collections.Generic.List<StatPackRow>();

	/// <summary>
	/// 收尾：把累积的数值包行按 (包 id, 层) 聚合后**各注册一次**。
	/// **必须在所有 <see cref="RegisterPackRow"/> 之后调用一次。**
	/// <para>
	/// <b>为什么必须聚合</b>：仓库以包 id 为键、重复注册直接抛异常；而一个包在表里天然是十几行
	/// （`player_base` 就有 13 个属性）。逐行注册会当场炸，不炸则意味着后面的行被静默丢弃 ——
	/// 两种都是不可接受的。
	/// </para>
	/// </summary>
	public void FlushStatPacks()
	{
		var grouped = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<StatId, float>>>(
			StringComparer.Ordinal);
		var order = new System.Collections.Generic.List<string>();
		var layers = new System.Collections.Generic.Dictionary<string, StatLayer>(StringComparer.Ordinal);

		for (int i = 0; i < _statPackRows.Count; i++)
		{
			StatPackRow row = _statPackRows[i];
			if (!grouped.TryGetValue(row.PackId, out System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<StatId, float>>? items))
			{
				items = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<StatId, float>>();
				grouped.Add(row.PackId, items);
				order.Add(row.PackId);
				layers.Add(row.PackId, row.Layer);
			}
			else if (layers[row.PackId] != row.Layer)
			{
				throw new InvalidOperationException(string.Concat(
					"数值包「", row.PackId, "」在表里同时出现了 ", layers[row.PackId].ToString(),
					" 与 ", row.Layer.ToString(), " 两层。仓库以包 id 为键，同包跨层会互相覆盖；",
					"请把不同层的属性拆成不同 PackId。"));
			}
			items.Add(new System.Collections.Generic.KeyValuePair<StatId, float>(row.Stat, row.Value));
		}

		for (int i = 0; i < order.Count; i++)
		{
			string packId = order[i];
			StatPacks.Register(new StatPackageLayer(packId, layers[packId], grouped[packId]));
			_statPackIds.Add(packId);
		}
	}

	/// <summary>按行注册一条角色定义（每个字段显式传入，便于与表列一一对应）。</summary>
	public void RegisterCharacterRow(
		string id,
		string displayKey,
		ActorKind kind,
		TeamId team,
		ControlScheme control,
		StatPackageIds packages,
		string skillLoadoutId,
		float hitRadius,
		float hitHeight,
		int visualSlot)
	{
		Definitions.Register(new ActorDefinition(
			id, displayKey, kind, team, control, packages, skillLoadoutId, hitRadius, hitHeight, visualSlot));
	}

	/// <summary>按行注册一个技能包里的一个槽位。</summary>
	public void RegisterLoadoutRow(string loadoutId, SkillSlot slot, int skillId, float cooldownSeconds, float manaCost)
	{
		if (!_loadoutBuilders.TryGetValue(loadoutId, out System.Collections.Generic.List<ISkill>? builder))
		{
			builder = new System.Collections.Generic.List<ISkill>();
			_loadoutBuilders.Add(loadoutId, builder);
		}
		builder.Add(new DataSkill(skillId, string.Concat("skill_", skillId.ToString()), slot, cooldownSeconds, manaCost));
	}

	/// <summary>技能包分批累积：表是按槽位逐行写的，注册到仓库要一次成型。</summary>
	private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<ISkill>> _loadoutBuilders =
		new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<ISkill>>(StringComparer.Ordinal);

	/// <summary>已登记的全部数值包 id（只读快照，供一致性校验与调试面板遍历）。</summary>
	public string[] StatPacksIds() => _statPackIds.ToArray();

	/// <summary>登记过的数值包 id（按注册顺序，便于输出稳定）。</summary>
	private readonly System.Collections.Generic.List<string> _statPackIds = new System.Collections.Generic.List<string>();

	/// <summary>
	/// 收尾：把累积的技能包真正注册进仓库。**必须在所有 <see cref="RegisterLoadoutRow"/> 之后调用一次。**
	/// </summary>
	public void FlushLoadouts()
	{
		foreach (System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.List<ISkill>> pair in _loadoutBuilders)
		{
			Loadouts.Register(SkillLoadout.FromSkills(pair.Key, pair.Value.ToArray()));
		}
	}

	/// <summary>
	/// **运行期唯一填充入口**：把 <c>data/generated/*.json</c>（经 <see cref="GeneratedContentSet"/> 加载）
	/// 装配成运行时仓库。ARCHITECTURE §4.10 的 D2/D9 裁定就落在这个方法上。
	/// <para>
	/// <b>为什么不把这段写在宿主里</b>：它是「表列 → 仓库对象」的翻译，必须能在无引擎进程里被证明
	/// （每个枚举成员都要有实现 —— 红线 14）。写在这里，<c>tests/**</c> 直接编译本文件即可测。
	/// </para>
	/// <para>
	/// <b>能覆盖到哪一层，说清楚不装懂</b>：
	/// </para>
	/// <list type="bullet">
	/// <item><b>已接</b>：<c>Characters</c> / <c>StatPacks</c> / <c>SkillLoads</c> / <c>Weapons</c> /
	/// <c>Assemblies</c> / <c>VariantAssembly</c> / <c>VisualPacks</c> / <c>CameraPacks</c> / <c>InputPacks</c>
	/// 九张表 —— 也就是「角色定义 + 数值包 + 技能包 + 武器行 + 变体与装配 + 三张表现包」这条运行期链路。</item>
	/// <item><b>模块名的裁定</b>：<c>Assemblies.Modules</c> 直接写运行期 <c>CharacterModuleSet</c> 的模块 id
	/// （<c>move_standard</c> …）。这里**不做字的映射**：模块集合以变体行 + 装配行的并集原样带进
	/// <see cref="CharacterVariantSpec.Modules"/>，由宿主按模块名挂系统族；不认识的名字由
	/// <c>CharacterSession</c> 在装配期报错，而不是在这里被静默翻译成另一个词。</item>
	/// </list>
	/// </summary>
	/// <param name="generated">已加载并通过版本校验的生成物。</param>
	/// <exception cref="ContentLoadException">生成物缺表、缺列、或某个枚举/数值无法翻译（中文说明）。</exception>
	/// <exception cref="InvalidOperationException">同一个实例被构建两次。</exception>
	public CharacterContentSet BuildFromGenerated(GeneratedContentSet generated)
	{
		if (generated is null)
		{
			throw new ArgumentNullException(nameof(generated));
		}
		if (IsBuilt)
		{
			throw new InvalidOperationException("CharacterContentSet 只能构建一次：重复注册会打乱槽位号并让已有实体失效。");
		}

		// 顺序有意义：数值包与技能包先于角色行（角色行引用前两者的 id），与 BuildBuiltinV1 一致。
		FillStatPacks(generated.RequireSheet(GeneratedDocumentCharacters, "StatPacks"), "characters/StatPacks");
		FlushStatPacks();

		// ★ 技能包分两步：先按行累积（与数值包同一理由，表是按槽位逐行写的），
		//   等**全部**表都读完、最后一句 FlushLoadouts() 才入仓。
		//   以前的写法在 Weapons/VariantAssembly 读之前就 Flush 了，于是：
		//   「左键槽指向的武器行不存在」这条外键断链会抛出乱序的错误（先报武器缺、再报它自己），
		//   且任何在最后一行之后追加的技能行都会静默丢在 builder 里不进仓库。
		FillLoadouts(generated.RequireSheet(GeneratedDocumentCharacters, "SkillLoads"), "characters/SkillLoads");

		FillWeapons(generated.RequireSheet(GeneratedDocumentCharacters, "Weapons"), "characters/Weapons");
		FillCharacters(generated.RequireSheet(GeneratedDocumentCharacters, "Characters"), "characters/Characters");

		// ★ 2026-11-11 修复：下面五张表原先**没有接**（见本方法说明里被删掉的「未接」清单），
		//   结果是运行期 `Assemblies.Count == 0` —— 场景里再传 test_hero 就抛
		//   「找不到变体 'test_hero'。已解析的变体：<尚未解析>」。
		//   它们不是"没有裁定就能不接"的表：VariantAssembly 是**变体的唯一身份**，
		//   Assemblies 是变体挂靠的装配，Visual/Camera/Input 三包是变体解析时必填的外键。
		//   缺任何一张，运行期就一个变体都没有 —— 这不是优雅降级，是静默的空世界（红线 11/13/15）。
		FillAssemblies(generated.RequireSheet(GeneratedDocumentCharacters, "Assemblies"), "characters/Assemblies");
		FillVisualPacks(generated.RequireSheet(GeneratedDocumentCharacters, "VisualPacks"), "characters/VisualPacks");
		CombatVisualPacks = CombatVisualPackCatalog.FromSheet(
			generated.RequireSheet("combat", "VisualPacks"));
		FillCameraPacks(generated.RequireSheet(GeneratedDocumentCharacters, "CameraPacks"), "characters/CameraPacks");
		FillInputPacks(generated.RequireSheet(GeneratedDocumentCharacters, "InputPacks"), "characters/InputPacks");
		// 变体最后读：它引用上面全部六张表（装配 / 数值包 / 技能包 / 武器 / 外观 / 镜头 / 手柄），
		// 顺序反过来就会把「表还没读」误报成「包不存在」。
		FillVariants(
			generated.RequireSheet(GeneratedDocumentCharacters, "VariantAssembly"), "characters/VariantAssembly");

		// 全部内容就位后一次性入仓（技能包），保证任何一行读到的是完整的武器/装配表。
		FlushLoadouts();

		// ★ 最后一步：把变体引用的各包 id 解析成具体对象并做全量外键校验（与 BuildBuiltinV1 末尾同一动作）。
		//   不做这一步，`Assemblies.Count` 会是 0 —— 数据全都读进来了，查询却永远「尚未解析」，
		//   这正是「找不到变体 'test_hero'」的直接原因。断链在这里当场抛，消息逐条列中文说明。
		Assemblies.Resolve(this);

		IsBuilt = true;
		return this;
	}

	/// <summary>角色内容所在的生成物名（<c>data/generated/characters.json</c>）。</summary>
	private const string GeneratedDocumentCharacters = "characters";

	/// <summary>`StatPacks`：一行 = 某包某层的一项数值（同一包多行累积，<see cref="FlushStatPacks"/> 时聚合）。</summary>
	private void FillStatPacks(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);
			RegisterPackRow(
				RequireId(row, "PackId", where),
				ParseStatLayer(RequireText(row, "Layer", where), string.Concat(where, " 的 Layer")),
				ParseStatId(RequireText(row, "StatId", where), string.Concat(where, " 的 StatId")),
				row.Float("Value", where));
		}
	}

	/// <summary>
	/// `SkillLoads`：一行 = 某包某槽装哪个技能 + 冷却/消耗 +（三件套）<c>Kind</c>/<c>WeaponId</c>/<c>ProjectileId</c>。
	/// <para>
	/// 走的是与 <see cref="RegisterHeroKit"/> / <see cref="RegisterMonsterKit"/> 同一套登记动作，
	/// 但**按行**（表里的数据决定形状，代码不预设「人物五槽 / 怪物一槽」）。
	/// </para>
	/// <para>
	/// <b>只累积、不入仓</b>：真正注册到 <c>Loadouts</c> 发生在最后一个 <see cref="FlushLoadouts"/>
	/// （见 <see cref="BuildFromGenerated"/>）；本方法里读到的武器行是否存在要到后面的表才定得下来。
	/// </para>
	/// </summary>
	private void FillLoadouts(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);

			string loadoutId = RequireId(row, "LoadoutId", where);
			// ★ 2026-11-11 修复：`SkillId` 列在真表里是**分段技能号**（1001 = Dash 段的 1 号、1101 = PrimaryAttack 段…），
			//   不是裸槽位号。以前 `CharacterSkillSpecs.ToSlotNumber(slot)` 之外没人看 SkillId，
			//   而 SkillCastSystem 用的正是 spec.Slot —— 于是 1201/1304/1401 三行落成"槽位非法"被跳过，
			//   玩家的 Q/R/F 三槽永远没有技能（日志只有一行 warning，画面照样能跑）。
			//   现在：槽位以 SkillId 的槽位段为准，并与 Slot 列交叉校验；两者不一致当场抛（不猜哪边对）。
			SkillSlot slot = ParseSkillSlot(RequireText(row, "Slot", where), string.Concat(where, " 的 Slot"));
			int skillId = row.Int("SkillId", where);
			float cooldown = row.Float("CooldownSeconds", where);
			float mana = row.Float("ManaCost", where);

			// ★ 槽位以 `Slot` 列为准（它是 enum:SkillSlot 的**权威列**，校验器也按它交叉检查），
			//   `SkillId` 只做**一致性校验 + 段内序号**，不参与决定落哪个槽。
			//   曾经的反向做法（用技能号的百位段推槽）在真表上就错了：表里 Interact 段是 1401，
			//   而 SkillSlot 枚举的数值顺序是 Interact=5 → 百位段 4 对 5，把 good 的数据判成坏数据。
			//   枚举的数值顺序是历史顺序，不是槽位号，永远不要拿它当槽位号用。
			int declaredSlotNumber = CharacterSkillSpecs.ToSlotNumber(slot);
			int bandSlotNumber = SkillNumberSlot(skillId);
			if (skillId >= CharacterSkillSpecs.MinSlotNumber && skillId <= CharacterSkillSpecs.MaxSlotNumber)
			{
				bandSlotNumber = skillId;
			}
			if (bandSlotNumber != declaredSlotNumber)
			{
				throw SlotMismatch(skillId, declaredSlotNumber, where);
			}

			string kind = ParseSkillKind(RequireText(row, "Kind", where), string.Concat(where, " 的 Kind"));
			string weaponId = row.Text("WeaponId");
			string projectileId = row.Text("ProjectileId");

			// ① 占位技能包（= 逐槽 DataSkill，保证「冷却/资源门控」这条能力在工厂接上之前也成立）。
			RegisterLoadoutRow(loadoutId, slot, skillId, cooldown, mana);

			// ② 数据行（宿主 ISkillFactory 的输入）：Kind/WeaponId/ProjectileId 的**唯一载体**。
			//    槽位号取 `Slot` 列（上面已与技能号校验一致）。
			var spec = new CharacterSkillSpec(skillId, kind, weaponId, projectileId, cooldown, mana,
				declaredSlotNumber);

			RegisterGlobalSkillRow(spec);
			RegisterSkillRow(loadoutId, spec);
			RecordLoadoutSlot(loadoutId, spec.Slot, skillId);

			if (spec.SuspectsWeaponProjectileConflated)
			{
				_warnings.Add(string.Concat(
					"技能包 '", loadoutId, "' 的槽位 ", slot.ToString(), "（技能 ", skillId.ToString(),
					"）的 WeaponId 与 ProjectileId 相同（都是 '", spec.WeaponId,
					"'）：武器 id 不应兼作子弹外观 id，否则抛射物表独立时会对不上。"));
			}
		}
	}

	/// <summary>`Weapons`：一行 = 一条武器行（<see cref="CharacterWeaponSpec"/>）。</summary>
	private void FillWeapons(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);

			var weapon = new CharacterWeaponSpec(
				id: RequireId(row, "Id", where),
				weaponId: row.Int("WeaponId", where),
				damage: row.Float("Damage", where),
				bulletSpeed: row.Float("BulletSpeed", where),
				rangeMeters: row.Float("RangeMeters", where),
				spreadDegrees: row.Float("SpreadDegrees", where),
				criticalChance: row.Float("CriticalChance", where),
				criticalMultiplier: row.Float("CriticalMultiplier", where),
				projectileRadius: row.Float("ProjectileRadius", where),
				shotCooldown: row.Float("ShotCooldown", where),
				pelletsPerShot: row.Int("PelletsPerShot", where),
				combatWeaponId: row.Text("CombatWeaponId"));
			Assemblies.RegisterWeapon(weapon);
		}
	}

	/// <summary>
	/// `Characters`：一行 = 一个角色定义（<see cref="ActorDefinition"/>）。
	/// <para>
	/// 顺带把「定义 → 武器行」的关联登记进 <c>_actorWeapons</c>：取该角色技能包左键槽的
	/// <c>WeaponId</c>。于是 <see cref="WeaponOfActor"/> 在生成物路径下也只有一个查询入口
	/// （不再需要人物查变体、怪物查显式表两条来源）。
	/// </para>
	/// </summary>
	private void FillCharacters(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);

			string id = RequireId(row, "Id", where);
			string loadoutId = row.Text("SkillLoadout");
			RegisterCharacterRow(
				id,
				row.Text("DisplayKey"),
				ParseActorKind(RequireText(row, "Kind", where), string.Concat(where, " 的 Kind")),
				ParseTeamId(RequireText(row, "DefaultTeam", where), string.Concat(where, " 的 DefaultTeam")),
				ParseControlScheme(RequireText(row, "Control", where), string.Concat(where, " 的 Control")),
				new StatPackageIds(
					RequireId(row, "BasePackage", where),
					growth: OptionalId(row, "GrowthPackage"),
					equipment: OptionalId(row, "EquipmentPackage")),
				loadoutId,
				row.Float("HitRadius", where),
				row.Float("HitHeight", where),
				row.Int("VisualSlot", where));

			// 定义 → 武器行：左键槽的 WeaponId 指向 Weapons.Id。
			CharacterSkillSpec? primary = SkillRowOf(loadoutId, CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));
			if (primary is CharacterSkillSpec spec && !string.IsNullOrEmpty(spec.WeaponId))
			{
				CharacterWeaponSpec? weapon = Assemblies.FindWeapon(spec.WeaponId);
				if (weapon is null)
				{
					throw new ContentLoadException(string.Concat(
						where, "：技能包「", loadoutId, "」的左键槽指向武器行「", spec.WeaponId,
						"」，但 Weapons 表里没有这一行（外键断链）。"));
				}
				_actorWeapons[id] = weapon;
			}
		}
	}


	/// <summary>
	/// 从 <c>SkillLoads.SkillId</c> 反推它声明的是第几个槽（裸槽位号或分段技能号，两种写法都认），
	/// 返回槽位号（1..5）；返回 <c>0</c> = 不属于任何已知写法。
	/// <list type="bullet">
	/// <item>裸写法：<c>SkillId</c> 本身就是 1..5；</item>
	/// <item>口径 A：<c>1000 + 槽位号 × 100 + 序号</c>（真表当前口径：1001/1101/1201/1301/1401 …）；</item>
	/// <item>口径 B：<c>槽位号 × 1000 + 序号</c>（另一种常见编号：1001/2001/3001/4001/5001 …）。</item>
	/// </list>
	/// <para>
	/// 两种分段口径都试而不是"二选一猜一个"：它们在 1001（槽位 1）上撞车，但其余槽位互不重叠，
	/// 而 <c>Slot</c> 列随后会交叉校验 —— 猜错了会被那张表当场拦下，不会让两边静默取其一。
	/// </para>
	/// </summary>
	private static int SkillNumberSlot(int skillId)
	{
		if (skillId >= CharacterSkillSpecs.MinSlotNumber && skillId <= CharacterSkillSpecs.MaxSlotNumber)
		{
			return skillId;
		}
		return SlotNumberFromSkillId(skillId);
	}

	/// <summary>
	/// 从**分段**技能号反推**槽位号**（1..5；返回 <c>0</c> = 两种分段口径都对不上）。
	/// 裸槽位号写法不走这里（见 <see cref="SkillNumberSlot"/>）。
	/// </summary>
	private static int SlotNumberFromSkillId(int skillId)
	{
		// 口径 A：1000 + 槽位号 × 100 + 序号。
		// ★ 必须写成「减基 → 除 100」两段式：直接 skillId / 100 会把 1000 这个基算进商里，
		//   1401 / 100 = 14 → 越界；skillId / 1000 又会把 1401 算成 1（= Dash）。两步分开才不会错位。
		int offset = skillId - SkillIdHundredBase;
		if (offset > 0 && offset < SkillIdHundredStride * SkillIdHundredSlots)
		{
			// 槽位号占「百位及更高位」，序号是后两位：1001 → 槽位 1 / 序号 1，1401 → 槽位 4 / 序号 1。
			// 先算序号再减掉它求槽位，避免除法的向下取整把 1001（槽位 1）算成槽位 0。
			int serial = offset % SkillIdHundredStride;
			int slotNo = (offset - serial) / SkillIdHundredStride;
			// 序号 0 不在合法范围内（表里从 xx01 起编），0 号位视作"不是这个口径"。
			if (serial > 0 && slotNo >= CharacterSkillSpecs.MinSlotNumber
				&& slotNo <= CharacterSkillSpecs.MaxSlotNumber)
			{
				// ★ 百位是**零基段号**，槽位号要 +1（实测口径，characters.xlsx 全表 42 行 100% 吻合）：
				//   1001/1101.. → 槽位 1（Dash）、1201 → 2（PrimaryAttack）、1301.. → 3（WeaponSwap）、
				//   1401 → 4（Signature）、1501 → 5（Interact）。
				//   它**不用** Slot 列的编号（那是 1=Dash … 5=Interact）：技能号的自分段比 Slot 列整体左移一位。
				//   上一版按"百位就是槽位号"直译，结果 Interact 的 1401 算成 4、Slot 写 5 → 好数据被判成坏数据。
				return slotNo + 1;
			}
		}

		// 口径 B：槽位号 × 1000 + 序号
		if (skillId >= SkillIdSlotStride)
		{
			int band = skillId / SkillIdSlotStride;
			int serial = skillId % SkillIdSlotStride;

			if (serial > 0 && band >= CharacterSkillSpecs.MinSlotNumber && band <= CharacterSkillSpecs.MaxSlotNumber)
			{
				return band;
			}
		}

		return CharacterSkillSpecs.ToSlotNumber(SkillSlot.None);
	}

	/// <summary>技能号与 <c>Slot</c> 列不一致时的统一报错（带两种写法的说明，便于内容作者自查）。</summary>
	private static ContentLoadException SlotMismatch(int skillId, int declaredSlotNumber, string where) =>
		new(string.Concat(
			where, "：SkillId=", skillId.ToString(), " 与 Slot 列（槽位 ", declaredSlotNumber.ToString(),
			"）对不上 —— 技能号里的槽位段必须与该行 Slot 一致。可接受写法：1..",
			CharacterSkillSpecs.MaxSlotNumber.ToString(), " 的裸槽位号，或 基 ", SkillIdHundredBase.ToString(),
			" + 槽位号×", SkillIdHundredStride.ToString(), " + 段内序号（槽位段必须在 ",
			CharacterSkillSpecs.MinSlotNumber.ToString(), "..", CharacterSkillSpecs.MaxSlotNumber.ToString(),
			" 之内）。"));

	/// <summary>
	/// <c>SkillId</c> 分段号的口径 A：千位基（1001 = 1000 + 1×100 + 1 → 槽位 1 Dash；1401 → 槽位 5 Interact）。
	/// <para>这是"表里技能号怎么编号"的**格式约定**，不是玩法数值；改它等于改表格式，须同时改校验器。</para>
	/// </summary>
	private const int SkillIdHundredBase = 1000; // arch-ok: 技能号编码基（表格式约定），由 validate_content_xlsx.py 同步

	/// <summary>口径 A 的百位步长（槽位号每 +1，技能号 +100）。</summary>
	private const int SkillIdHundredStride = 100; // arch-ok: 技能号编码步长（表格式约定），由 validate_content_xlsx.py 同步

	/// <summary>口径 A 能表达的槽位数（百位最多到 9）。</summary>
	private const int SkillIdHundredSlots = 10; // arch-ok: 编码容量（表格式约定），非玩法数值

	/// <summary>
	/// <c>SkillId</c> 分段号的口径 B 步长（槽位号 × 1000 + 序号：1001 / 2001 / 3001 …）。
	/// <para>同样只是表格式约定，不是玩法数值。</para>
	/// </summary>
	private const int SkillIdSlotStride = 1000; // arch-ok: 技能号编码步长（表格式约定），由 validate_content_xlsx.py 同步

	/// <summary>
	/// `Assemblies`：一行 = 一个装配（<c>hero</c> 等），<c>Modules</c> 逗号分隔。
	/// <para>装配只建壳、不带变体；变体由 <see cref="FillVariants"/> 按 <c>AssemblyId</c> 挂上去。</para>
	/// </summary>
	private void FillAssemblies(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);
			string id = RequireId(row, "Id", where);
			Assemblies.RegisterAssembly(new CharacterAssemblySpec(
				id,
				row.Text("Note"),
				SplitModules(row.Text("Modules")),
				variants: null));
		}
	}

	/// <summary>
	/// `VariantAssembly`：一行 = 一个变体（**变体 id 同时就是 <c>Characters.Id</c>**）。
	/// <para>
	/// 外键顺序即报错顺序：装配 → 数值包 → 技能包 → 武器 → 外观/镜头/手柄包。
	/// 缺任何一项都当场抛中文 <see cref="ContentLoadException"/>（带表名 + 行号 + 列名），
	/// 而不是等 <c>Assemblies.Resolve</c> 时才变成一句「找不到变体」。
	/// </para>
	/// <para>
	/// <b>武器可空</b>：表中留空 = 这个变体没有武器行；填了就必须存在（左键槽真正用的是它）。
	/// 变体的模块集合 = 装配模块 ∪ <c>ExtraModules</c>（并集口径与 <see cref="CharacterAssemblySpec"/> 一致）。
	/// </para>
	/// </summary>
	private void FillVariants(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);

			string id = RequireId(row, "Id", where);
			string assemblyId = RequireText(row, "AssemblyId", where);
			if (Assemblies.FindAssembly(assemblyId) is null)
			{
				throw new ContentLoadException(string.Concat(
					where, "：AssemblyId「", assemblyId, "」，但 Assemblies 表里没有这个装配（外键断链）。"));
			}

			string basePack = RequireText(row, "BasePackage", where);
			if (StatPacksIds().AsSpan().IndexOf(basePack) < 0) // arch-ok: 线性查找只发生在构建期
			{
				throw new ContentLoadException(string.Concat(
					where, "：BasePackage「", basePack, "」，但 StatPacks 表里没有这个数值包（外键断链）。"));
			}

			string loadoutId = RequireText(row, "SkillLoadout", where);
			// ★ 查的是**累积缓冲**而不是 Loadouts 仓库：技能行此时还没 Flush（见 BuildFromGenerated 的顺序说明），
			//   查仓库会永远查不到，于是每条合法变体都被误判成"技能包不存在"。
			if (!_loadoutBuilders.ContainsKey(loadoutId))
			{
				throw new ContentLoadException(string.Concat(
					where, "：SkillLoadout「", loadoutId, "」，但 SkillLoads 表里没有这个技能包（外键断链）。"));
			}

			string weaponId = row.Text("Weapon");
			if (!string.IsNullOrEmpty(weaponId) && Assemblies.FindWeapon(weaponId) is null)
			{
				throw new ContentLoadException(string.Concat(
					where, "：Weapon「", weaponId, "」，但 Weapons 表里没有这一行（外键断链）。"));
			}

			string visualId = RequireText(row, "VisualPack", where);
			if (Assemblies.FindVisualPack(visualId) is null)
			{
				throw new ContentLoadException(string.Concat(
					where, "：VisualPack「", visualId, "」，但 VisualPacks 表里没有这个外观包（外键断链）。"));
			}

			// 镜头/手柄包留空 = 用默认（由 SetDefaults 给）。本路径没有默认包，
			// 所以这两个外键这里只做「非空则必须存在」，留空由 Resolve 统一报「没有设置默认」。
			RequireOptionalPack(row, "CameraPack", Assemblies.FindCameraPack, where);
			RequireOptionalPack(row, "InputPack", Assemblies.FindInputPack, where);

			// T160：出生武器行 = StartingEquipment → Equipments.WeaponId。
			// 构建期若已注入 progression 就当场解析并做外键校验；未注入则留空，
			// 由 StartingWeaponOf / WeaponOfActor 在首次请求时延迟解析（同一份数据，两条路径等价）。
			string startingEquipmentId = row.Text("StartingEquipment");
			string startingWeaponId = string.Empty;
			if (!string.IsNullOrEmpty(startingEquipmentId) && _progression is not null)
			{
				if (!_progression.TryGetEquipment(startingEquipmentId, out EquipmentContent equipment))
				{
					throw new ContentLoadException(string.Concat(
						where, "：StartingEquipment「", startingEquipmentId,
						"」，但 progression.xlsx/Equipments 里没有这一行（外键断链）。"));
				}
				startingWeaponId = equipment.WeaponId;
				if (Assemblies.FindWeapon(startingWeaponId) is null)
				{
					throw new ContentLoadException(string.Concat(
						where, "：装备「", equipment.Id, "」的 WeaponId「", startingWeaponId,
						"」，但 characters.xlsx/Weapons 里没有这一行（外键断链）。"));
				}
			}

			Assemblies.RegisterVariant(assemblyId, new CharacterVariantSpec(
				id: id,
				displayName: row.Text("DisplayName"),
				variantTag: row.Text("VariantTag"),
				definitionId: id,
				basePackageId: basePack,
				growthPackageId: OptionalId(row, "GrowthPackage"),
				equipmentPackageId: OptionalId(row, "EquipmentPackage"),
				loadoutId: loadoutId,
				weaponRowId: weaponId,
				visualPackId: visualId,
				cameraPackId: row.Text("CameraPack"),
				inputPackId: row.Text("InputPack"),
				modules: SplitModules(row.Text("ExtraModules")),
				startingEquipmentId: startingEquipmentId,
				startingWeaponId: startingWeaponId,
				affixIds: SplitIds(row.Text("Affixes"))));
		}
	}

	/// <summary>
	/// 逗号分隔的 id 列表 → 去空白、丢空项的数组（<c>VariantAssembly.Affixes</c> / <c>Equipments.Affixes</c> 用）。
	/// <para>空串 = 空数组（不是 null）："没有词条"与"没填"在这里是同一个合法状态。</para>
	/// </summary>
	private static string[] SplitIds(string value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return Array.Empty<string>();
		}
		string[] parts = value.Split(',');
		var ids = new List<string>(parts.Length);
		for (int i = 0; i < parts.Length; i++)
		{
			string id = parts[i].Trim();
			if (id.Length > 0)
			{
				ids.Add(id);
			}
		}
		return ids.ToArray();
	}

	/// <summary>
	/// `VisualPacks`：一行 = 一个外观包。<c>ModelPath</c> 留空 = 白模（v1 全体白模，见 ARCH §17.10.1）。
	/// <para>
	/// 运行期 <see cref="CharacterVisualPack"/> 的 <c>VisualSlot</c> / <c>Palette</c> 两列在表里**不存在**：
	/// 表现层按 <c>Id</c> 的稳定哈希（<see cref="CharacterVisualPack.VisualKey"/>）选外观，
	/// 所以这里给 <c>0</c>（= 第一个视图槽，直接写进 <c>ViewAppearance.VisualSlotIndex</c>；
	/// <b>不能给 -1</b>：<see cref="CharacterVisualPack"/> 的构造器拒绝负值，-1 是"未解析"哨兵，不是合法槽位）
	/// 与 <c>0</c>（默认配色档），**不编造一个表里没有的号**。
	/// </para>
	/// </summary>
	private void FillVisualPacks(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);
			Assemblies.RegisterVisualPack(new CharacterVisualPack(
				RequireId(row, "Id", where),
				row.Text("ModelPath"),
				row.Float("Scale", where),
				VisualSlotDefault,
				DefaultPalette,
				row.Text("TintHex"),
				row.Text("AnimClips")));
		}
	}

	/// <summary>
	/// `CameraPacks`：一行 = 一个镜头包。
	/// <para>
	/// 表里的 <c>Distance</c>（正交可视高度）/ <c>Height</c>（跟随高度）与运行期镜头包的
	/// <c>Distance</c> / <c>PitchDeg</c> **不是同一组量纲**（表给的是"离地多高"，运行期要的是"俯角多少度"），
	/// 所以这里不做"用 Height 反算角度"这种猜测：<c>Height</c> 原样带进
	/// <see cref="CharacterCameraPack.HeightMeters"/>，焦距/收敛率/准星偏移按列明码翻译。
	/// </para>
	/// </summary>
	private void FillCameraPacks(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);

			// 表里没有「俯角」列：运行期按跟随相机的默认俯视角度取（= 正交俯视取景，见 BoardFraming）。
			Assemblies.RegisterCameraPack(new CharacterCameraPack(
				id: RequireId(row, "Id", where),
				distance: row.Float("Distance", where),
				pitchDeg: DefaultCameraPitchDegrees,
				yawDeg: DefaultCameraYawDegrees,
				followRatePerSecond: row.Float("FollowRatePerSecond", where),
				cursorScreenHeightRatio: DefaultCursorScreenHeightRatio,
				lookAheadRatio: row.Float("LookAheadRatio", where),
				lookAheadMaxMeters: row.Float("LookAheadMaxMeters", where))
			{
				FovDegrees = row.Float("FovDegrees", where),
				HeightMeters = row.Float("Height", where),
			});
		}
	}

	/// <summary>
	/// `InputPacks`：一行 = 一个手柄/输入包。
	/// <para>
	/// <b>这一列的真表有两种口径，读的时候必须认得出是哪一种</b>（红线 13：不能读了又不认）：
	/// </para>
	/// <list type="bullet">
	/// <item><b>手感口径</b>（当前 <c>characters.xlsx</c> 就是这个）：<c>LookSensitivity / StickDeadZone /
	/// AimAssistStrength</c> 三列是数字 → 进三段属性，action 名留空 = 用 InputMap 默认绑定。</item>
	/// <item><b>键位口径</b>（表头说明里描述的 <c>actor_*</c> 动作名）：如果三列里出现**非数字**，
	/// 就按「MoveAction / AimAxisAction / PrimaryAction」三列读；这时映射不到的第四、五槽
	/// （Dash / Interact）留空，并**明确打印一条提示**，而不是把它们悄悄当成"没有键位"。</item>
	/// </list>
	/// <para>两种口径互斥，由表自己决定用哪种 —— 代码不预设，也不会一半读数字一半读字符串。</para>
	/// </summary>
	private void FillInputPacks(GeneratedContentSheet sheet, string context)
	{
		for (int i = 0; i < sheet.Count; i++)
		{
			GeneratedContentRow row = sheet.Rows[i];
			string where = RowContext(context, row, i);
			string id = RequireId(row, "Id", where);

			if (IsNumericColumn(row, "LookSensitivity")
				&& IsNumericColumn(row, "StickDeadZone")
				&& IsNumericColumn(row, "AimAssistStrength"))
			{
				Assemblies.RegisterInputPack(new CharacterInputPack(
					id, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty)
				{
					LookSensitivity = row.Float("LookSensitivity", where),
					StickDeadZone = row.Float("StickDeadZone", where),
					AimAssistStrength = row.Float("AimAssistStrength", where),
				});
				continue;
			}

			Assemblies.RegisterInputPack(new CharacterInputPack(
				id,
				moveAction: row.Text("LookSensitivity"),
				aimAxisAction: row.Text("StickDeadZone"),
				primaryAction: row.Text("AimAssistStrength"),
				dashAction: string.Empty,
				interactAction: string.Empty));
			_warnings.Add(string.Concat(
				where, "：InputPacks 按「键位口径」读取（三列填的是 InputMap action 名）。",
				"Dash / Interact 两槽没有对应列，保持空 = 沿用默认绑定；",
				"要逐槽配置请给表加列，而不是在这里猜。"));
		}
	}

	/// <summary>某列是否"存在且是数字"（用于识别 <see cref="FillInputPacks"/> 的两种表口径）。</summary>
	private static bool IsNumericColumn(in GeneratedContentRow row, string column)
	{
		string? raw = row.String(column);
		return raw is not null
			&& float.TryParse(raw, System.Globalization.NumberStyles.Float,
				System.Globalization.CultureInfo.InvariantCulture, out _);
	}

	/// <summary>
	/// 外观包默认写进 <c>ViewAppearance.VisualSlotIndex</c> 的槽位号。
	/// <para>
	/// 表里没有"视图槽位"这一列（表现层按 Id 哈希选外观），所以取 0 = 第一个视图槽。
	/// <b>不能用 -1</b>：那个值是"未解析 / 不画"的哨兵，且 <see cref="CharacterVisualPack"/> 构造器直接拒收负值。
	/// </para>
	/// </summary>
	private const int VisualSlotDefault = 0;

	/// <summary>默认配色档位（表里没有 <c>Palette</c> 列时使用）。</summary>
	private const int DefaultPalette = 0;


	/// <summary>
	/// 镜头包的默认俯角（度）。
	/// <para>
	/// <b>为什么是常量而不是表列</b>：<c>CameraPacks</c> 表目前没有"俯角"列，而运行期镜头包要求
	/// <c>PitchDeg</c>。默认值取斜俯视 60°：能看见方块立面/墙体高度；90° 正俯视只剩顶面，3D 地块看不出立体
	/// （DungeonGame 场景「还是平面、一点立方体都没有」的直接原因之一）。
	/// 将来表里加一列 <c>PitchDegrees</c>，只需把这里换成 <c>row.Float("PitchDegrees", where)</c>（改 1 处）。
	/// </para>
	/// </summary>
	private const float DefaultCameraPitchDegrees = 60f; // arch-ok: 相机默认取景常量（斜俯视 60°），可由表列覆盖

	/// <summary>镜头包的默认偏航（度，0 = 朝 +Z 俯视；地牢是正交俯视，不需要转朝向）。</summary>
	private const float DefaultCameraYawDegrees = 0f; // arch-ok: 相机默认取景常量，可由表列覆盖

	/// <summary>准星在屏幕高度上的默认比例（0.5 = 屏幕中心）。</summary>
	private const float DefaultCursorScreenHeightRatio = 0.5f; // arch-ok: 相机默认取景常量，可由表列覆盖

	/// <summary>
	/// <c>PackId</c>/<c>Modules</c> 这类"逗号分隔的名字串" → <see cref="CharacterModuleSet"/>。
	/// <para>表里允许用中英文逗号与空白分隔；空串 = 空集合。</para>
	/// </summary>
	private static CharacterModuleSet SplitModules(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return CharacterModuleSet.Empty;
		}
		string[] parts = text!.Split(
			new[] { ',', '，', ';', '；', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		return new CharacterModuleSet(parts);
	}

	/// <summary>
	/// "可空外键"的统一校验：列留空 = 用默认（交给默认值）；非空则必须在仓库里存在，否则抛（带表/行/列）。
	/// </summary>
	private static void RequireOptionalPack(
		in GeneratedContentRow row, string column, Func<string, object?> find, string where)
	{
		string id = row.Text(column);
		if (string.IsNullOrEmpty(id))
		{
			return;
		}
		if (find(id) is null)
		{
			throw new ContentLoadException(string.Concat(
				where, "：", column, "「", id, "」，但对应的包表里没有这个 id（外键断链）。"));
		}
	}

	// ── 生成物路径用的小工具：报错一律带「哪张表的哪一行哪一格」 ──────────────────

	private static string RowContext(string context, in GeneratedContentRow row, int index)
	{
		string id = row.String(row.Columns is null ? "Id" : FirstColumn(row)) ?? string.Empty;
		return string.Concat(context, " 第 ", (index + 1).ToString(), " 行（", id, "）");
	}

	private static string FirstColumn(in GeneratedContentRow row)
	{
		foreach (string column in row.Columns)
		{
			return column;
		}
		return "Id";
	}

	private static string RequireText(in GeneratedContentRow row, string column, string where)
	{
		if (!row.Has(column))
		{
			throw new ContentLoadException(string.Concat(
				where, " 的列「", column, "」为空 —— 这一列不允许用空值表示「没配置」（红线 15）。"));
		}
		return row.Text(column);
	}

	private static string RequireId(in GeneratedContentRow row, string column, string where)
	{
		string value = RequireText(row, column, where).Trim();
		if (value.Length == 0)
		{
			throw new ContentLoadException(string.Concat(where, " 的列「", column, "」是空白 id。"));
		}
		return value;
	}

	/// <summary>可空 id 列：空串 / 空值统一成 <see cref="string.Empty"/>（表里「空」= 没有这一层）。</summary>
	private static string OptionalId(in GeneratedContentRow row, string column) => row.Text(column).Trim();

	/// <summary>
	/// `Layer` 列 → <see cref="StatLayer"/>。**每个成员都有实现**（红线 14：不许静默落入默认值）。
	/// </summary>
	private static StatLayer ParseStatLayer(string text, string where) => text switch
	{
		"Base" => StatLayer.Base,
		"Growth" => StatLayer.Growth,
		"Equipment" => StatLayer.Equipment,
		"Buff" => StatLayer.Buff,
		"Temporary" => StatLayer.Temporary,
		_ => throw Unmapped("StatLayer", text, where),
	};

	/// <summary>`StatId` 列 → <see cref="StatId"/>：直接按枚举名解析，新增属性不用改这里（规则 7）。</summary>
	private static StatId ParseStatId(string text, string where)
	{
		if (Enum.TryParse(text, ignoreCase: false, out StatId parsed) && Enum.IsDefined(parsed))
		{
			return parsed;
		}
		throw Unmapped("StatId", text, where);
	}

	private static ActorKind ParseActorKind(string text, string where) => text switch
	{
		"Player" => ActorKind.Player,
		"Monster" => ActorKind.Monster,
		"Elite" => ActorKind.Elite,
		"Boss" => ActorKind.Boss,
		"Summon" => ActorKind.Summon,
		"Destructible" => ActorKind.Destructible,
		_ => throw Unmapped("ActorKind", text, where),
	};

	private static TeamId ParseTeamId(string text, string where) => text switch
	{
		"Neutral" => TeamId.Neutral,
		"Player" => TeamId.Player,
		"Enemy" => TeamId.Enemy,
		_ => throw Unmapped("TeamId", text, where),
	};

	private static ControlScheme ParseControlScheme(string text, string where) => text switch
	{
		"PlayerInput" => ControlScheme.PlayerInput,
		"Ai" => ControlScheme.Ai,
		"Script" => ControlScheme.Script,
		_ => throw Unmapped("ControlScheme", text, where),
	};

	private static SkillSlot ParseSkillSlot(string text, string where) => text switch
	{
		"Dash" => SkillSlot.Dash,
		"PrimaryAttack" => SkillSlot.PrimaryAttack,
		"WeaponSwap" => SkillSlot.WeaponSwap,
		"Signature" => SkillSlot.Signature,
		"Interact" => SkillSlot.Interact,
		_ => throw Unmapped("SkillSlot", text, where),
	};

	/// <summary>
	/// `Kind` 列 → 技能行种类串。只接受 <see cref="CharacterSkillSpecs.KnownKinds"/> 里的值。
	/// <para>
	/// 这一列过去正是「表里写了 <c>dash</c>、校验器白名单漏登记、运行期落成 NullSkill」的事故点
	/// （§26.9-7）。这里显式查 <see cref="CharacterSkillSpecs.KnownKinds"/> —— 未知 Kind 当场报错，
	/// 而不是让宿主工厂按 kind 分支落空。
	/// </para>
	/// </summary>
	private static string ParseSkillKind(string text, string where)
	{
		IReadOnlyList<string> known = CharacterSkillSpecs.KnownKinds;
		for (int i = 0; i < known.Count; i++)
		{
			if (string.Equals(known[i], text, StringComparison.Ordinal))
			{
				return text;
			}
		}
		throw new ContentLoadException(string.Concat(
			where, "：技能种类「", text, "」没有实现。已登记的种类见 CharacterSkillSpecs.KnownKinds（",
			string.Join(", ", known), "）。新增一种技能要同时在数据层登记 + 宿主 ContentSkillFactory 加分支。"));
	}

	private static ContentLoadException Unmapped(string enumName, string text, string where) =>
		new(string.Concat(where, "：", enumName, " 没有取值「", text,
			"」的实现。每个枚举成员都必须有实现（红线 14），未知取值不许静默落默认值。"));

	/// <summary>
	/// 从生成物构建一个内容集（**运行期唯一入口的便捷封装**）。
	/// <para>宿主一行调用：<c>CharacterContentSet.BuildFromGeneratedFiles()</c>。</para>
	/// </summary>
	public static CharacterContentSet BuildFromGeneratedFiles()
		=> new CharacterContentSet().BuildFromGenerated(GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory()));

	/// <summary>
	/// v1 内置示例内容（**测试用兜底副本**，与 <c>data/excel/characters.xlsx</c> 逐项一致）。
	/// <para>
	/// <b>它不是运行期入口。</b>运行期唯一的内容入口是 <see cref="GeneratedContentSet"/> +
	/// <see cref="BuildFromGenerated"/>（见 ARCHITECTURE §4.10.3 的裁定）。本方法的两个身份：
	/// </para>
	/// <list type="number">
	/// <item><b>生成物的对照尺</b>：<c>CharacterXlsxParityTests</c> 拿它与真 xlsx 逐字段比对；
	/// <c>GeneratedContentTests</c> 再拿生成物与它比对 —— 三条腿互相证伪。</item>
	/// <item><b>无外部进程的确定性输入</b>：生成物是派生物且不入 git，若测试只能靠它，
	/// 那么「干净检出 → dotnet test」就要先跑 Python。本方法让 510 个用例保持不依赖外部进程。</item>
	/// </list>
	/// <para>
	/// <b>为什么两条路径不算「两套管线」（红线 11）</b>：它们共用同一批 <c>Register*</c> 逐行方法，
	/// 区别只在「谁来喂这几行」—— 一份是 C# 常量，一份是生成物。执行管线只有一条。
	/// </para>
	/// <para>
	/// <b>什么时候能删</b>（写清退出条件，免得这段变成永久豁免）：生成器进入构建期
	/// （<c>dotnet build</c> 前自动跑或 CI 第一步强制跑）且 <c>CharacterXlsxParityTests</c>
	/// 的比对对象改为生成物之后，本方法的确定性输入价值消失，即可删除。
	/// </para>
	/// <para>
	/// **调用纪律**：只允许 <c>tests/**</c> 调用。宿主/系统族调用它 = 两套内容来源并存（红线 11），
	/// 由 <c>GeneratedContentTests.BuildBuiltinV1_IsOnlyCalledFromTests</c> 扫描钉住。
	/// </para>
	/// </summary>
	public CharacterContentSet BuildBuiltinV1()
	{
		if (IsBuilt)
		{
			// 重复注册会打乱槽位号并让已有实体失效 —— 宁可在构建期炸掉，也不要在运行期静默错乱。
			throw new InvalidOperationException("CharacterContentSet 只能构建一次：重复注册会打乱槽位号并让已有实体失效。");
		}

		RegisterPack("player_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 120f), (StatId.HpMax, 120f), (StatId.Mana, 80f), (StatId.ManaMax, 80f),
			(StatId.ManaRegenPerSec, 4f), (StatId.Armor, 6f), (StatId.ArmorK, 100f),
			(StatId.MoveSpeed, 5.2f), (StatId.Strength, 5f), (StatId.Dexterity, 6f), (StatId.Luck, 3f),
			(StatId.CritChance, 0.05f), (StatId.CritMultiplier, 1.75f), (StatId.HurtInvulnTime, 0.6f), (StatId.HitFlashDuration, 0.15f), (StatId.KnockbackResist, 0.35f),
			// ★ 2026-11-12（t12）：冲刺数值。此前这里与真表**两边都没有**这两行，
			//   而 `player_kit` 的 Dash 槽真的是 Kind=dash —— 于是 `DashSkill.CanCast` 里
			//   `DurationOf(ctx) <= 0f` 恒成立，按 Shift 永远冲不起来且不报任何错（红线 15）。
			//   必须与 characters.xlsx/StatPacks 的 player_base 逐项一致（CharacterXlsxParityTests 钉住）。
			(StatId.DashSpeedMul, 2.2f), (StatId.DashDuration, 0.18f),
			// ★ 2026-12-01（T37 遗留数值补值）：三种伤害抗性 + 尸体延迟。
			//   与 characters.xlsx / StatPacks、gen_characters_xlsx.py 逐值一致（CharacterXlsxParityTests 钉住）。
			(StatId.ResistKinetic, 0.10f), (StatId.ResistEnergy, 0.10f), (StatId.ResistFire, 0.10f),
			(StatId.CorpseDelay, 1.5f),
		});
		RegisterPack("player_growth_demo", StatLayer.Growth, new (StatId, float)[]
		{
			(StatId.HpMax, 10f), (StatId.Strength, 1f),
		});

		RegisterPack("goblin_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 40f), (StatId.HpMax, 40f), (StatId.Mana, 0f), (StatId.ManaMax, 0f),
			(StatId.Armor, 2f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 3.4f),
			(StatId.Strength, 3f), (StatId.Dexterity, 3f), (StatId.Luck, 1f), (StatId.HurtInvulnTime, 0f), // 2026-12-02：敌人受击无敌帧归零，快速武器每发都结算
			// AI 感知三件（t4）：看得多远 / 反应多慢 / 记住多久。近战哥布林视野短、反应快 = 冲上来就砍。
			(StatId.AimRange, 6f), (StatId.AiReactionTime, 0.25f),
			(StatId.AiTargetMemory, 0.3f), (StatId.AiAimHeight, 0.6f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.00f), (StatId.ResistEnergy, 0.10f), (StatId.ResistFire, 0.00f),
			(StatId.CorpseDelay, 2.0f),
			// T109：AI 站位。PreferredRange = 理想交战距离；SeparationRadius = 与其他怪物保持的最小间距。
			(StatId.PreferredRange, 1.3f), (StatId.SeparationRadius, 0.8f),
		});

		RegisterPack("goblin_archer_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 32f), (StatId.HpMax, 32f), (StatId.Mana, 20f), (StatId.ManaMax, 20f),
			(StatId.Armor, 1f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 3.0f),
			(StatId.Strength, 2f), (StatId.Dexterity, 5f), (StatId.Luck, 1f), (StatId.HurtInvulnTime, 0f), // 2026-12-02：敌人受击无敌帧归零，快速武器每发都结算
			// 弓手：视野远（14 = 和 bow_goblin 武器行的射程对齐）、反应稍慢、记得更久（放手对射）。
			(StatId.AimRange, 14f), (StatId.AiReactionTime, 0.5f),
			(StatId.AiTargetMemory, 0.6f), (StatId.AiAimHeight, 0.6f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.05f), (StatId.ResistEnergy, 0.10f), (StatId.ResistFire, 0.00f),
			(StatId.CorpseDelay, 2.0f),
			(StatId.PreferredRange, 7.0f), (StatId.SeparationRadius, 0.8f),
		});

		RegisterPack("ogre_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 300f), (StatId.HpMax, 300f), (StatId.Mana, 0f), (StatId.ManaMax, 0f),
			(StatId.Armor, 25f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.2f),
			(StatId.Strength, 18f), (StatId.Dexterity, 2f), (StatId.Luck, 0f), (StatId.HurtInvulnTime, 0f), // 2026-12-02：敌人受击无敌帧归零，快速武器每发都结算
			// 食人魔：看得近（和 maul_ogre 的 2.2 米近战距离同量级）、反应最慢、瞄准点高。
			(StatId.AimRange, 3.5f), (StatId.AiReactionTime, 0.7f),
			(StatId.AiTargetMemory, 0.4f), (StatId.AiAimHeight, 1.4f), (StatId.HitFlashDuration, 0.1f), (StatId.KnockbackResist, 0.75f),
			// T37 抗性 + 尸体延迟（食人魔：动能抗性高、无能量抗性）
			(StatId.ResistKinetic, 0.30f), (StatId.ResistEnergy, 0.00f), (StatId.ResistFire, 0.10f),
			(StatId.CorpseDelay, 3.0f),
			(StatId.PreferredRange, 1.8f), (StatId.SeparationRadius, 1.4f),
			// ★ 2026-11-12（t12）：食人魔**刻意没有** DashSpeedMul / DashDuration。
			//   `ogre_kit` 的 Signature 槽备注写着「冲锋（精英独有）」，但那行配的技能
			//   (1302) 是 Kind=data（占位、不产出）—— 表里声明的是「不做」，代码也没做，
			//   所以这里不给数值。给它补上才是「配了没人读」的假配置。
			//   把冲刺做成真技能时的正确顺序：① SkillLoads 的 1302 改 Kind=dash；
			//   ② 再给 ogre_base 补这两行 —— 缺任一步 validate_dash_kit_stats 都会红。
		});

		RegisterPack("chosen_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 150f), (StatId.HpMax, 150f), (StatId.Mana, 140f), (StatId.ManaMax, 140f),
			(StatId.ManaRegenPerSec, 9f), (StatId.Armor, 4f), (StatId.ArmorK, 100f),
			(StatId.MoveSpeed, 4.8f), (StatId.Strength, 4f), (StatId.Dexterity, 7f), (StatId.Luck, 8f),
			(StatId.CritChance, 0.12f), (StatId.CritMultiplier, 2.0f), (StatId.HurtInvulnTime, 0.8f),
			(StatId.DashSpeedMul, 2.0f), (StatId.DashDuration, 0.2f), (StatId.HitFlashDuration, 0.2f), (StatId.KnockbackResist, 0.6f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.10f), (StatId.ResistEnergy, 0.10f), (StatId.ResistFire, 0.10f),
			(StatId.CorpseDelay, 1.5f),
		});

		// ── 怪物/旧角色的技能包（v1 遗留：只有槽位 + 技能 id + 冷却/消耗，没有 Kind）──
		//    数据层的 SkillRows 会把它们补成 Kind = data，让宿主工厂有统一输入。
		RegisterLoadout("player_kit", new (SkillSlot, int, float, float)[]
		{
			(SkillSlot.Dash, 1001, 1.2f, 8f),
			(SkillSlot.PrimaryAttack, 1101, 0.15f, 0f),
			// Q/F 占位技能给 1s 冷却，让按下后 HUD 有可见倒计时（T47；与 characters.xlsx 逐字段同步）。
			(SkillSlot.WeaponSwap, 1201, 1f, 0f),
			(SkillSlot.Signature, 1301, 6f, 25f),
			(SkillSlot.Interact, 1401, 1f, 0f),
		});
		RegisterLoadout("goblin_kit", new (SkillSlot, int, float, float)[]
		{
			(SkillSlot.PrimaryAttack, 1102, 1.4f, 0f),
		});
		RegisterLoadout("goblin_archer_kit", new (SkillSlot, int, float, float)[]
		{
			(SkillSlot.PrimaryAttack, 1103, 1.8f, 0f),
		});
		RegisterLoadout("ogre_kit", new (SkillSlot, int, float, float)[]
		{
			(SkillSlot.PrimaryAttack, 1104, 2.4f, 0f),
			(SkillSlot.Signature, 1302, 9f, 0f),
		});
		RegisterLoadout("chosen_kit", new (SkillSlot, int, float, float)[]
		{
			(SkillSlot.Dash, 1001, 1.0f, 8f),
			(SkillSlot.PrimaryAttack, 1105, 0.16f, 0f),
			(SkillSlot.WeaponSwap, 1201, 1f, 0f),
			(SkillSlot.Signature, 1303, 8f, 40f),
			(SkillSlot.Interact, 1401, 1f, 0f),
		});

		Definitions.Register(new ActorDefinition("player_hero", "actor.player_hero",
			ActorKind.Player, TeamId.Player, ControlScheme.PlayerInput,
			new StatPackageIds("player_base", growth: "player_growth_demo"), "player_kit", 0.45f, 1.8f, 1));

		Definitions.Register(new ActorDefinition("goblin_grunt", "actor.goblin_grunt",
			ActorKind.Monster, TeamId.Enemy, ControlScheme.Ai,
			new StatPackageIds("goblin_base"), "goblin_kit", 0.4f, 1.2f, 2));

		Definitions.Register(new ActorDefinition("goblin_archer", "actor.goblin_archer",
			ActorKind.Monster, TeamId.Enemy, ControlScheme.Ai,
			new StatPackageIds("goblin_archer_base"), "goblin_archer_kit", 0.4f, 1.2f, 3));

		Definitions.Register(new ActorDefinition("ogre_brute", "actor.ogre_brute",
			ActorKind.Elite, TeamId.Enemy, ControlScheme.Ai,
			new StatPackageIds("ogre_base"), "ogre_kit", 0.9f, 2.6f, 4));

		Definitions.Register(new ActorDefinition("chosen_hero", "actor.chosen_hero",
			ActorKind.Player, TeamId.Player, ControlScheme.PlayerInput,
			new StatPackageIds("chosen_base"), "chosen_kit", 0.5f, 2.0f, 5));

		// ── 补到 5 种怪物：分裂史莱姆 / 爆炸史莱姆 ──
		Definitions.Register(new ActorDefinition("slime_401", "actor.slime_401",
			ActorKind.Monster, TeamId.Enemy, ControlScheme.Ai,
			new StatPackageIds("slime_base"), "slime_kit", 0.5f, 1.0f, 7));

		Definitions.Register(new ActorDefinition("slime_403", "actor.slime_403",
			ActorKind.Monster, TeamId.Enemy, ControlScheme.Ai,
			new StatPackageIds("slime_bomb_base"), "slime_bomb_kit", 0.6f, 1.2f, 8));

		// ══════════════════════════════════════════════════════════════════════════
		// v1 测试人物（hero-1 需求）：一个装配（hero）+ 4 个变体（标准/重甲/敏捷/幸运）。
		// 关键性质：变体之间的差异**全部来自数据行**，系统代码 0 行改动（规则7）。
		// 上面那些旧角色（player_hero / 怪物）保留不动，避免破坏已有测试；
		// 下面新造的数值包/武器/技能包/外观/镜头/输入全部登记进 CharacterAssemblyRepository。
		// ══════════════════════════════════════════════════════════════════════════
		BuildMonsterKits();
		BuildMonsterArsenal();
		BuildHeroV1();

		IsBuilt = true;
		return this;
	}

	/// <summary>
	/// 构建 v1 的 4 个测试人物变体。
	/// <para>
	/// <b>变体之间的差异只在数据</b>：共用数值包的结构、共用武器行的结构，差别只是每一行填的值不同。
	/// </para>
	/// <list type="table">
	/// <listheader><term>变体</term><description>设计意图</description></listheader>
	/// <item><term>标准 test_hero</term><description>均衡基准：120 血 / 80 蓝 / 6 甲 / 5.2 移速 @ 0.15s 冷却</description></item>
	/// <item><term>重甲 test_hero_tank</term><description>血厚、护甲高、移速慢、手感沉</description></item>
	/// <item><term>敏捷 test_hero_agile</term><description>移速快、射速快、伤害低</description></item>
	/// <item><term>幸运 test_hero_lucky</term><description>暴击率高、暴击倍率高</description></item>
	/// </list>
	/// <para>
	/// <b>为什么 Base 包里也放 CritChance/CritMultiplier</b>：
	/// 暴击是"人物属性"，不是"武器属性"；武器只提供它自己那点额外暴击，两者相加。
	/// 所以 4 个变体各自 Base 里都有一份，武器行里再叠一份。
	/// </para>
	/// </summary>
	private void BuildHeroV1()
	{
		// ── 各变体的 Base 数值包（五层里的 Base 层 = 绝对值）+ 成长包 ──
		//     test_hero / first_hero 数值同构但**各自一套包名**，不许互为别名（T150）。
		var heroBase = new (StatId, float)[]
		{
			(StatId.Hp, 120f), (StatId.HpMax, 120f),
			(StatId.Mana, 80f), (StatId.ManaMax, 80f), (StatId.ManaRegenPerSec, 4f),
			(StatId.Stamina, 100f), (StatId.StaminaMax, 100f), (StatId.StaminaRegenPerSec, 12f),
			(StatId.Armor, 6f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 5.2f),
			(StatId.MoveAccelTime, 0.12f), (StatId.TurnResponseTime, 0.10f), (StatId.AimRange, 18f),
			(StatId.Strength, 5f), (StatId.Dexterity, 6f), (StatId.Luck, 3f),
			(StatId.CritChance, 0.05f), (StatId.CritMultiplier, 1.75f), (StatId.HurtInvulnTime, 0.6f),
			(StatId.DashSpeedMul, 2.2f), (StatId.DashDuration, 0.18f), (StatId.HitFlashDuration, 0.15f), (StatId.KnockbackResist, 0.35f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.10f), (StatId.ResistEnergy, 0.10f), (StatId.ResistFire, 0.10f),
			(StatId.CorpseDelay, 1.5f),
		};
		RegisterPack("test_hero_base", StatLayer.Base, heroBase);
		// T150：初代勇者必须有自己的包（不许用别名蹭 test_hero）；逐项克隆同一条数组。
		RegisterPack("first_hero_base", StatLayer.Base, heroBase);
		var heroGrowth = new (StatId, float)[]
		{
			(StatId.HpMax, 10f), (StatId.Strength, 1f),
		};
		RegisterPack("test_hero_growth", StatLayer.Growth, heroGrowth);
		RegisterPack("first_hero_growth", StatLayer.Growth, heroGrowth);
		RegisterPack("test_hero_tank_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 220f), (StatId.HpMax, 220f),
			(StatId.Mana, 60f), (StatId.ManaMax, 60f), (StatId.ManaRegenPerSec, 3f),
			(StatId.Stamina, 120f), (StatId.StaminaMax, 120f), (StatId.StaminaRegenPerSec, 10f),
			(StatId.Armor, 20f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 3.6f),
			(StatId.MoveAccelTime, 0.20f), (StatId.TurnResponseTime, 0.18f), (StatId.AimRange, 16f),
			(StatId.Strength, 9f), (StatId.Dexterity, 3f), (StatId.Luck, 2f),
			(StatId.CritChance, 0.03f), (StatId.CritMultiplier, 1.5f), (StatId.HurtInvulnTime, 0.8f),
			(StatId.DashSpeedMul, 1.8f), (StatId.DashDuration, 0.22f), (StatId.HitFlashDuration, 0.2f), (StatId.KnockbackResist, 0.75f),
			// T37 抗性 + 尸体延迟（重甲：动能抗性高）
			(StatId.ResistKinetic, 0.35f), (StatId.ResistEnergy, 0.15f), (StatId.ResistFire, 0.20f),
			(StatId.CorpseDelay, 1.5f),
		});
		RegisterPack("test_hero_agile_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 90f), (StatId.HpMax, 90f),
			(StatId.Mana, 100f), (StatId.ManaMax, 100f), (StatId.ManaRegenPerSec, 6f),
			(StatId.Stamina, 140f), (StatId.StaminaMax, 140f), (StatId.StaminaRegenPerSec, 16f),
			(StatId.Armor, 3f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 7.4f),
			(StatId.MoveAccelTime, 0.06f), (StatId.TurnResponseTime, 0.05f), (StatId.AimRange, 20f),
			(StatId.Strength, 3f), (StatId.Dexterity, 11f), (StatId.Luck, 4f),
			(StatId.CritChance, 0.08f), (StatId.CritMultiplier, 1.6f), (StatId.HurtInvulnTime, 0.4f),
			(StatId.DashSpeedMul, 2.8f), (StatId.DashDuration, 0.16f), (StatId.HitFlashDuration, 0.1f), (StatId.KnockbackResist, 0.2f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.10f), (StatId.ResistEnergy, 0.20f), (StatId.ResistFire, 0.10f),
			(StatId.CorpseDelay, 1.5f),
		});
		RegisterPack("test_hero_lucky_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 110f), (StatId.HpMax, 110f),
			(StatId.Mana, 90f), (StatId.ManaMax, 90f), (StatId.ManaRegenPerSec, 5f),
			(StatId.Stamina, 110f), (StatId.StaminaMax, 110f), (StatId.StaminaRegenPerSec, 12f),
			(StatId.Armor, 5f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 5.4f),
			(StatId.MoveAccelTime, 0.12f), (StatId.TurnResponseTime, 0.10f), (StatId.AimRange, 18f),
			(StatId.Strength, 4f), (StatId.Dexterity, 6f), (StatId.Luck, 15f),
			(StatId.CritChance, 0.15f), (StatId.CritMultiplier, 2.0f), (StatId.HurtInvulnTime, 0.6f),
			(StatId.DashSpeedMul, 2.4f), (StatId.DashDuration, 0.18f), (StatId.HitFlashDuration, 0.15f), (StatId.KnockbackResist, 0.35f),
			// T37 抗性 + 尸体延迟
			(StatId.ResistKinetic, 0.15f), (StatId.ResistEnergy, 0.15f), (StatId.ResistFire, 0.15f),
			(StatId.CorpseDelay, 1.5f),
		});
		// 元素法师：蓝量与回蓝最高、瞄准距离最远，但血量最低、移速慢 —— 靠技能输出
		RegisterPack("test_hero_elemental_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 70f), (StatId.HpMax, 70f),
			(StatId.Mana, 180f), (StatId.ManaMax, 180f), (StatId.ManaRegenPerSec, 14f),
			(StatId.Stamina, 90f), (StatId.StaminaMax, 90f), (StatId.StaminaRegenPerSec, 10f),
			(StatId.Armor, 3f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 4.4f),
			(StatId.MoveAccelTime, 0.14f), (StatId.TurnResponseTime, 0.12f), (StatId.AimRange, 26f),
			(StatId.Strength, 2f), (StatId.Dexterity, 5f), (StatId.Luck, 6f),
			(StatId.CritChance, 0.08f), (StatId.CritMultiplier, 1.9f), (StatId.HurtInvulnTime, 0.5f),
			(StatId.DashSpeedMul, 2.0f), (StatId.DashDuration, 0.20f), (StatId.HitFlashDuration, 0.12f), (StatId.KnockbackResist, 0.3f),
			// T37 抗性 + 尸体延迟（元素法师：能量/火焰抗性高、动能抗性低）
			(StatId.ResistKinetic, 0.05f), (StatId.ResistEnergy, 0.35f), (StatId.ResistFire, 0.35f),
			(StatId.CorpseDelay, 1.5f),
		});

		// ── 新增怪物：两种史莱姆（把怪物补齐到 5 种） ──
		// 分裂史莱姆：血薄、慢、零甲，靠数量压制
		RegisterPack("slime_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 30f), (StatId.HpMax, 30f),
			(StatId.Mana, 0f), (StatId.ManaMax, 0f),
			(StatId.Armor, 0f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.6f),
			(StatId.Strength, 2f), (StatId.Dexterity, 2f), (StatId.Luck, 1f),
			(StatId.HurtInvulnTime, 0f), // 2026-12-02：敌人受击无敌帧归零，快速武器每发都结算
			// AI 感知三件（t4）：史莱姆吐得远但反应慢（"黏糊糊地反应过来"）。
			(StatId.AimRange, 10f), (StatId.AiReactionTime, 0.6f),
			(StatId.AiTargetMemory, 0.5f), (StatId.AiAimHeight, 0.4f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
			// T37 抗性 + 尸体延迟（分裂史莱姆：动能抗性、火焰易伤）
			(StatId.ResistKinetic, 0.20f), (StatId.ResistEnergy, 0.00f), (StatId.ResistFire, -0.25f),
			(StatId.CorpseDelay, 1.5f),
			(StatId.PreferredRange, 5.0f), (StatId.SeparationRadius, 0.9f),
		});
		// 爆炸史莱姆：血稍厚、更慢，死亡爆散
		RegisterPack("slime_bomb_base", StatLayer.Base, new (StatId, float)[]
		{
			(StatId.Hp, 55f), (StatId.HpMax, 55f),
			(StatId.Mana, 0f), (StatId.ManaMax, 0f),
			(StatId.Armor, 4f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.2f),
			(StatId.Strength, 6f), (StatId.Dexterity, 1f), (StatId.Luck, 0f),
			(StatId.HurtInvulnTime, 0f), // 2026-12-02：敌人受击无敌帧归零，快速武器每发都结算
			// 炸弹史莱姆：扔得近、反应最快（"憋好了就扔"）。
			(StatId.AimRange, 8f), (StatId.AiReactionTime, 0.35f),
			(StatId.AiTargetMemory, 0.5f), (StatId.AiAimHeight, 0.4f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.15f),
			// T37 抗性 + 尸体延迟（爆炸史莱姆：火焰抗性高）
			(StatId.ResistKinetic, 0.00f), (StatId.ResistEnergy, 0.00f), (StatId.ResistFire, 0.50f),
			(StatId.CorpseDelay, 1.0f),
			(StatId.PreferredRange, 6.0f), (StatId.SeparationRadius, 0.9f),
		});

		// ── 武器行（WeaponStats 的数据来源） ──
		// 先建武器行：技能包的**左键冷却直接取武器行的 ShotCooldown**（单一真源）。
		// arch-ok: 以下 4 行是 Excel Weapons 表的运行时镜像，逐项与 data/excel/characters.xlsx 一致，
		//          真源是 Excel；由 tools/data_pipeline/gen_characters_xlsx.py 生成并被回归用例钉住。
		var pistol = new CharacterWeaponSpec("pistol_basic", 2001, 20f, 22f, 24f, 1.5f, 0.05f, 1.0f, 0.10f, 0.15f, 1, combatWeaponId: "pistol_101"); // arch-ok: 镜像 Weapons 表
		var cannon = new CharacterWeaponSpec("cannon_heavy", 2002, 55f, 14f, 26f, 5.0f, 0.00f, 1.00f, 0.22f, 0.42f, 1, combatWeaponId: "revolver_103"); // arch-ok: 镜像 Weapons 表
		var smg = new CharacterWeaponSpec("smg_light", 2003, 8f, 26f, 18f, 4.0f, 0.03f, 1.00f, 0.07f, 0.08f, 1, combatWeaponId: "smg_102"); // arch-ok: 镜像 Weapons 表
		var ricochet = new CharacterWeaponSpec("ricochet_lucky", 2004, 16f, 20f, 22f, 2.5f, 0.52f, 2.25f, 0.11f, 0.18f, 1, combatWeaponId: "smg_102"); // arch-ok: 镜像 Weapons 表
		var orbElemental = new CharacterWeaponSpec("orb_elemental", 2005, 12f, 16f, 30f, 3.0f, 0.08f, 1.90f, 0.14f, 0.22f, 1, combatWeaponId: "orb_501"); // arch-ok: 镜像 Weapons 表
		Assemblies.RegisterWeapon(pistol);
		Assemblies.RegisterWeapon(cannon);
		Assemblies.RegisterWeapon(smg);
		Assemblies.RegisterWeapon(ricochet);
		Assemblies.RegisterWeapon(orbElemental);

		// ── 技能包：4 个（左键槽 = FireProjectileSkill，真开火） ──
		// 技能 id 号段（与 Excel SkillLoads 表一致，全项目唯一）：
		//   1001 通用冲刺 / 1101 标准射击 / 1102 哥布林近战 / 1103 弓箭 / 1104 重砸 / 1105 法弹 /
		//   1106 重型射击 / 1107 快速射击 / 1108 幸运连射 / 1201 切武器 / 130x 角色独有 / 1401 交互。
		//   T150：初代勇者用各段空闲号 1002/1112/1202/1309/1402（段号 = 槽位-1）。
		//
		// 左键冷却 = 武器行的 ShotCooldown（单一真源），所以这里不重复填 0.15/0.42/0.08/0.18；
		// 冲刺/独有技的 Cooldown 与 ManaCost 是技能包自己的属性，才在这里给数。
		// ★ 2026-11-12：这 5 行的数值按 characters.xlsx/SkillLoads 修正。
		//   之前它们与真表**对不上**（补 parity 用例时抓到的，共 8 处）：
		//     test_hero_kit           Sig 蓝耗  30 → 25
		//     test_hero_tank_kit      Dash 冷却 2.0→1.2 / Dash 蓝耗 10→8 / Sig 蓝耗 35→20
		//     test_hero_agile_kit     Dash 冷却 0.8→1.2 / Dash 蓝耗 6→8  / Sig 蓝耗 25→30
		//     test_hero_lucky_kit     Sig 蓝耗  30 → 25
		//     test_hero_elemental_kit Dash 冷却 1.4→1.2 / Dash 蓝耗 12→8 / Sig 冷却 18→12 / Sig 蓝耗 60→30
		//   Excel 是唯一真源（AGENTS.md 铁规 4），所以改镜像而不是改表。
		RegisterHeroKit("test_hero_kit", 1101, pistol, 1001, 1.2f, 8f, 1304, 12f, 25f);
		RegisterHeroKit("test_hero_tank_kit", 1106, cannon, 1001, 1.2f, 8f, 1305, 16f, 20f);
		RegisterHeroKit("test_hero_agile_kit", 1107, smg, 1001, 1.2f, 8f, 1306, 10f, 30f);
		RegisterHeroKit("test_hero_lucky_kit", 1108, ricochet, 1001, 1.2f, 8f, 1307, 14f, 25f);
		RegisterHeroKit("test_hero_elemental_kit", 1109, orbElemental, 1001, 1.2f, 8f, 1308, 12f, 30f);
		// T150：初代勇者的技能包 —— 与 test_hero_kit 同构，左键换 ak47（普通子弹外观不变）。
		// 5 个槽位用各段空闲号（契约：SkillId = 1000 + 段号*100 + 序号，段号 = 槽位-1）。
		CharacterWeaponSpec ak47 = Assemblies.FindWeapon("ak47")
			?? throw new InvalidOperationException(
				"BuildBuiltinV1：找不到 ak47 武器行（BuildMonsterArsenal 未登记）。");
		RegisterHeroKit("first_hero_kit", 1112, ak47, 1002, 1.2f, 8f, 1309, 12f, 25f,
			weaponSwapSkillId: 1202, interactSkillId: 1402);
		// RegisterHeroKit 按 weapon.Id 合成 proj_ak47；真表克隆的是 proj_pistol_basic，这里改回。
		// 包级行与全局行都要改，否则 SkillRows 里仍是 proj_ak47。
		var firstHeroPrimary = new CharacterSkillSpec(
			1112, CharacterSkillSpec.KindFireProjectile,
			ak47.Id, "proj_pistol_basic", ak47.ShotCooldown, 0f,
			CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));
		RegisterGlobalSkillRow(firstHeroPrimary);
		RegisterSkillRow("first_hero_kit", firstHeroPrimary);

		// ── 外观包 ──
		Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_default", string.Empty, 1.00f, 1, 0, "#4FA3D9", string.Empty));
		Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_tank", string.Empty, 1.25f, 2, 1, "#D97A3F", string.Empty));
		Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_agile", string.Empty, 0.90f, 3, 2, "#5DD97A", string.Empty));
		Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_lucky", string.Empty, 1.00f, 4, 3, "#D9C64F", string.Empty));
		Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_elemental", string.Empty, 1.00f, 6, 6, "#9B6FD9", string.Empty));

		// ── 镜头包（俯视角正交相机；两台：标准 / 宽景） ──
		// arch-ok: 这里是 Excel 的运行时镜像，数值与 data/excel/characters.xlsx 的 CameraPacks 表逐项一致；
		//          真源是 Excel，由 tools/data_pipeline/gen_characters_xlsx.py 生成并被回归用例钉住。
		var camStandard = new CharacterCameraPack(
			"topdown_standard", 18f, 58f, 45f,
			followRatePerSecond: 10f, cursorScreenHeightRatio: 0.55f,
			lookAheadRatio: 0.18f, lookAheadMaxMeters: 1.6f); // arch-ok: 镜像 CameraPacks 表（默认手感）
		var camWide = new CharacterCameraPack(
			"topdown_wide", 22f, 62f, 45f,
			followRatePerSecond: 14f, cursorScreenHeightRatio: 0.60f,
			lookAheadRatio: 0.24f, lookAheadMaxMeters: 2.0f); // arch-ok: 镜像 CameraPacks 表（宽景派生取值）
		Assemblies.RegisterCameraPack(camStandard);
		Assemblies.RegisterCameraPack(camWide);

		// ── 手柄/输入包 ──
		var kbmStandard = new CharacterInputPack("kbm_standard",
			"actor_move", "actor_aim", "actor_primary_attack", "actor_dash", "actor_interact");
		var kbmAlt = new CharacterInputPack("kbm_alt",
			"actor_move", "actor_aim", "actor_primary_attack", "actor_dash", "actor_interact");
		Assemblies.RegisterInputPack(kbmStandard);
		Assemblies.RegisterInputPack(kbmAlt);
		Assemblies.SetDefaults(camStandard, kbmStandard);

		// ── 变体行（= Excel Characters 表行 + VariantAssembly 表行；first_hero 在循环后单独登记）──
		// 每个变体各自一行；差异全部在数据行里，系统代码 0 行。
		// 登记走 RegisterHeroVariant：一行数据同时喂 ActorDefinition 与 CharacterVariantSpec。
		var rows = new[]
		{
			new HeroRow("test_hero", "测试人物", "变体 · 标准", "test_hero_base", "test_hero_kit",
				pistol, "hero_default", camStandard, kbmStandard, CharacterModuleSet.Empty, 0.45f, 1.8f, 1),
			new HeroRow("test_hero_tank", "测试人物", "变体 · 重甲", "test_hero_tank_base", "test_hero_tank_kit",
				cannon, "hero_tank", camStandard, kbmStandard, CharacterModuleSet.Empty, 0.55f, 2.0f, 2),
			new HeroRow("test_hero_agile", "测试人物", "变体 · 敏捷", "test_hero_agile_base", "test_hero_agile_kit",
				smg, "hero_agile", camWide, kbmStandard,
				// 敏捷型额外挂一个"快速射击"模块（示例：变体可以比装配多出模块）。
				new CharacterModuleSet(new[] { "fire_primary_rapid" }), 0.40f, 1.7f, 3),
			new HeroRow("test_hero_lucky", "测试人物", "变体 · 幸运", "test_hero_lucky_base", "test_hero_lucky_kit",
				ricochet, "hero_lucky", camStandard, kbmAlt, CharacterModuleSet.Empty, 0.45f, 1.8f, 4),
			new HeroRow("test_hero_elemental", "测试人物", "变体 · 元素", "test_hero_elemental_base", "test_hero_elemental_kit",
				orbElemental, "hero_elemental", camWide, kbmStandard, CharacterModuleSet.Empty, 0.45f, 1.9f, 6),
		};

		// ── 装配（hero）：4 个变体共用的一批模块 ──
		// 装配 id = 宿主按名字找的那个；变体额外模块由 AddModule 追加后与这里取并集。
		// 覆盖：移动 + 瞄准 + 射击 + 输入 + 相机 + HUD，共 6 个模块。
		var heroModules = new CharacterModuleSet(new[]
		{
			"move_standard", "aim_cursor", "fire_primary", "input_cursor",
			"camera_ortho_topdown", "hud_character",
		});

		var hero = new CharacterAssemblySpec(HeroAssemblyId, "测试人物装配", heroModules, null);
		Assemblies.RegisterAssembly(hero);
		for (int i = 0; i < rows.Length; i++)
		{
			RegisterHeroVariant(hero, rows[i]);
		}

		// ── T150：初代勇者 first_hero（Characters / VariantAssembly 各一行，数据克隆 test_hero）──
		// xlsx 的 DisplayKey 是 char.first_hero，而 RegisterHeroVariant 会合成 actor.<id>，
		// 所以这里不走 HeroRow，改为分别登记定义与变体。
		// T160：Affixes / StartingEquipment 已进运行期镜像（出生词条 + 出生装备）。
		Definitions.Register(new ActorDefinition("first_hero", "char.first_hero",
			ActorKind.Player, TeamId.Player, ControlScheme.PlayerInput,
			new StatPackageIds("first_hero_base", growth: "first_hero_growth"), "first_hero_kit",
			0.45f, 1.8f, 1));
		Assemblies.RegisterVariant(hero.Id, new CharacterVariantSpec(
			id: "first_hero",
			displayName: "初代勇者",
			variantTag: "变体 · 标准",
			definitionId: "first_hero",
			basePackageId: "first_hero_base",
			growthPackageId: "first_hero_growth",
			equipmentPackageId: string.Empty,
			loadoutId: "first_hero_kit",
			weaponRowId: ak47.Id,
			visualPackId: "hero_default",
			cameraPackId: camStandard.Id,
			inputPackId: kbmStandard.Id,
			modules: CharacterModuleSet.Empty,
			// T160：初代勇者出生即带 AK47 与词条·信念（与 characters.xlsx VariantAssembly 一行一致）。
			startingEquipmentId: "equip_ak47",
			// 出生武器行 = Equipments.equip_ak47.WeaponId（BuildBuiltinV1 无 progression，显式写死）。
			startingWeaponId: ak47.Id,
			affixIds: new[] { "affix_belief" }));

		// ★ 2026-11-12 player_kit 重新绑定：真表 characters.xlsx/SkillLoads 里
		//   `player_kit.PrimaryAttack.WeaponId = pistol_basic`，冷却 0.15。
		//   镜像这边原先在 `BuildMonsterArsenal()` 里绑的是 `pistol_legacy`（100101，冷却 0.12）——
		//   那是旧角色自己的武器行，不是 player_kit 指定的那把；两表表头都要求
		//   「左键冷却 == 武器行 ShotCooldown」，绑对了这条才成立。
		//   **为什么放在这里而不是 BuildMonsterArsenal**：`pistol_basic` 这一武器行是在本方法里
		//   才建出来的（单一真源，不在第二个方法里照抄一份）；而 `Assemblies.Resolve()` 会缓存
		//   解析结果，任何之后发生的注册都会把缓存作废 —— 所以必须赶在 Resolve 之前完成。
		RegisterMonsterKit("player_kit", 1101, pistol, "proj_pistol_legacy");
		// 定义 id → 武器行：player_hero 的 SkillLoadout 就是 player_kit，所以它也拿 pistol_basic。
		_actorWeapons["player_hero"] = pistol;

		// 最后：按 id 把变体引用的各包（数值包/技能包/武器/外观/镜头/输入）全部解析一遍，
		// 断链在构建期立刻报错，而不是留到运行期变成"人物没有外观"。
		Assemblies.Resolve(this);
	}

	/// <summary>
	/// 一行变体数据（= Excel 的 VariantAssembly 表的一行）。
	/// <para>把"定义 + 变体 + 各包引用"收成一行数据，避免在注册函数里散落十几个参数；用 readonly 结构体以免分配。</para>
	/// </summary>
	private readonly struct HeroRow
	{
		public readonly string Id;
		public readonly string DisplayName;
		public readonly string VariantTag;
		public readonly string BasePack;
		public readonly string LoadoutId;
		public readonly CharacterWeaponSpec Weapon;
		public readonly string VisualPack;
		public readonly CharacterCameraPack Camera;
		public readonly CharacterInputPack Input;
		public readonly CharacterModuleSet Modules;
		public readonly float HitRadius;
		public readonly float HitHeight;
		public readonly int VisualSlot;

		public HeroRow(string id, string displayName, string variantTag, string basePack, string loadoutId,
			CharacterWeaponSpec weapon, string visualPack, CharacterCameraPack camera, CharacterInputPack input,
			CharacterModuleSet modules, float hitRadius, float hitHeight, int visualSlot)
		{
			Id = id;
			DisplayName = displayName;
			VariantTag = variantTag;
			BasePack = basePack;
			LoadoutId = loadoutId;
			Weapon = weapon;
			VisualPack = visualPack;
			Camera = camera;
			Input = input;
			Modules = modules;
			HitRadius = hitRadius;
			HitHeight = hitHeight;
			VisualSlot = visualSlot;
		}
	}

	/// <summary>
	/// 登记一个测试人物变体（= Excel 的 Characters 表一行 + VariantAssembly 表一行）。
	/// </summary>
	private void RegisterHeroVariant(CharacterAssemblySpec assembly, in HeroRow row)
	{
		Definitions.Register(new ActorDefinition(row.Id, string.Concat("actor.", row.Id),
			ActorKind.Player, TeamId.Player, ControlScheme.PlayerInput,
			new StatPackageIds(row.BasePack, growth: HeroGrowthPackageId), row.LoadoutId,
			row.HitRadius, row.HitHeight, row.VisualSlot));

		Assemblies.RegisterVariant(assembly.Id, new CharacterVariantSpec(
			id: row.Id,
			displayName: row.DisplayName,
			variantTag: row.VariantTag,
			definitionId: row.Id,
			basePackageId: row.BasePack,
			growthPackageId: HeroGrowthPackageId,
			equipmentPackageId: string.Empty,
			loadoutId: row.LoadoutId,
			weaponRowId: row.Weapon.Id,
			visualPackId: row.VisualPack,
			cameraPackId: row.Camera.Id,
			inputPackId: row.Input.Id,
			modules: row.Modules,
			// T160：镜像 VariantAssembly.StartingEquipment = equip_<weaponId>（迁移映射见
			// tools/data_pipeline/migrate_variant_progression.py 的 WEAPON_TO_EQUIPMENT）。
			startingEquipmentId: string.Concat("equip_", row.Weapon.Id),
			// 出生武器行：BuildBuiltinV1 不注入 progression，故不放 StartingEquipment 的延迟解析，
			// 直接写死 Equipments.WeaponId 的等价值（= characters.xlsx/Weapons.Id）。
			startingWeaponId: row.Weapon.Id));
	}

	private void RegisterPack(string packId, StatLayer layer, (StatId Stat, float Value)[] entries)
	{
		var items = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<StatId, float>>(entries.Length);
		var present = new System.Collections.Generic.HashSet<StatId>();
		for (int i = 0; i < entries.Length; i++)
		{
			items.Add(new System.Collections.Generic.KeyValuePair<StatId, float>(entries[i].Stat, entries[i].Value));
			present.Add(entries[i].Stat);
		}

		// T129：BuildBuiltinV1 是**测试用对照尺**（GeneratedContentTests.BuildBuiltinV1_IsOnlyCalledFromTests 钉住），
		// 而 T129 后 characters.xlsx/StatPacks 的每个包都是「StatId 全集」的固定面（57 项）。
		// 在这里补中性值，避免在代码里手抄 495 个数字，同时让 parity 用例继续按「全属性逐值一致」严格比较。
		// 固定面口径与 complete_statpacks.py / validate_content_xlsx.py 一致：跳过 None 与 Reserved*。
		// 缺省值按层区分：Base 是绝对值层，倍率属性（*Mul / CritMultiplier）中性值为 1f；
		// 非 Base 是差量层（按层相加），中性值一律 0f（补 1f 会叠成 2×）。
		foreach (StatId stat in System.Enum.GetValues(typeof(StatId)))
		{
			string name = stat.ToString();
			if (stat == StatId.None || name.StartsWith("Reserved", System.StringComparison.Ordinal))
			{
				continue;
			}
			if (present.Contains(stat))
			{
				continue;
			}
			bool isMultiplier = name.EndsWith("Mul", System.StringComparison.Ordinal)
				|| name.Contains("CritMultiplier");
			float value = layer == StatLayer.Base && isMultiplier ? 1f : 0f;
			items.Add(new System.Collections.Generic.KeyValuePair<StatId, float>(stat, value));
		}

		StatPacks.Register(new StatPackageLayer(packId, layer, items));
		if (!_statPackIds.Contains(packId))
		{
			_statPackIds.Add(packId);
		}
	}

	/// <summary>
	/// 登记一个"会开火"的技能包：左键槽声明为 <see cref="CharacterSkillSpec.KindFireProjectile"/>。
	/// 其余四槽（冲刺/切武器/独有/交互）用 <see cref="CharacterSkillSpec.KindData"/> 占位。
	/// <para>
	/// <b>为什么这里只出数据、不 new 具体技能类</b>：数据层不许 <c>using Game.Skill</c>（AGENTS.md 规则5、规则7），
	/// 否则数据层就反向依赖了业务层，<c>ISkillFactory</c> 也就失去意义。
	/// 所以这里只把 5 行技能行塞进 <see cref="SkillRows"/>（键 = SkillId），实例化交给宿主。
	/// </para>
	/// <para>
	/// <b>左键冷却直接取 <see cref="CharacterWeaponSpec.ShotCooldown"/></b>：这是"单一真源"——武器的射击间隔
	/// 就是左键技能的冷却，两边各填一份数迟早会不一致（曾经出现过两份对不上的事故）。
	/// 冲刺/独有技的冷却与消耗是技能包自己的属性，由调用方传入。
	/// </para>
	/// </summary>
	private void RegisterHeroKit(
		string loadoutId,
		int attackSkillId,
		CharacterWeaponSpec weapon,
		int dashSkillId, float dashCooldown, float dashMana,
		int signatureSkillId, float signatureCooldown, float signatureMana,
		int weaponSwapSkillId = 1201, int interactSkillId = 1401)
	{
		// 子弹外观 id：与武器 id 分开（值故意不同），避免"武器 id 兼作抛射物 id"的语义混淆。
		string projectileId = string.Concat("proj_", weapon.Id);

		var rows = new[]
		{
			// 冲刺：kind=dash。倍率/时长不在这一行，而在角色的数值包
			// （StatId.DashSpeedMul / DashDuration）—— 四个变体因此冲出四种手感，本行 0 处重复。
			new CharacterSkillSpec(dashSkillId, CharacterSkillSpec.KindDash,
				string.Empty, string.Concat("skill_", dashSkillId.ToString()),
				dashCooldown, dashMana, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Dash)),
			// 左键：真开火。WeaponId = 哪把枪（查伤害/弹速/射程）；ProjectileId = 子弹外观。
			new CharacterSkillSpec(attackSkillId, CharacterSkillSpec.KindFireProjectile,
				weapon.Id, projectileId,
				weapon.ShotCooldown, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack)),
			// Q = 切武器（weapon_swap）。冷却/消耗仍是数据行属性，施放只登记切换请求。
			new CharacterSkillSpec(weaponSwapSkillId, CharacterSkillSpec.KindWeaponSwap, string.Empty, string.Concat("skill_", weaponSwapSkillId.ToString()),
				1f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.WeaponSwap)),
			new CharacterSkillSpec(signatureSkillId, CharacterSkillSpec.KindData,
				string.Empty, string.Concat("skill_", signatureSkillId.ToString()),
				signatureCooldown, signatureMana, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Signature)),
			new CharacterSkillSpec(interactSkillId, CharacterSkillSpec.KindData, string.Empty, string.Concat("skill_", interactSkillId.ToString()),
				1f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Interact)),
		};

		// ① 技能行按 SkillId 进字典（宿主 ISkillFactory 的输入，数据层的对外契约），
		//    同时按「包 + 槽位」登记一份（2026-11-11 合并修正：同一个 SkillId 会被多个包共享，
		//    例如 1101 同时是 player_kit 与 test_hero_kit 的左键，它们的 WeaponId/ProjectileId 不同，
		//    只按 SkillId 查会让后登记的包覆盖先登记的 —— 静默串味）。
		for (int i = 0; i < rows.Length; i++)
		{
			RegisterGlobalSkillRow(rows[i]);
			RegisterSkillRow(loadoutId, rows[i]);
			// 技能包 = 「槽位 → SkillId」映射（宿主工厂按它逐槽组装）。
			RecordLoadoutSlot(loadoutId, rows[i].Slot, rows[i].SkillId);

			// ② 防"武器 id 兼作子弹外观 id"回归：装配解析时记一条中文警告（不抛，v1 允许但必须可见）。
			if (rows[i].SuspectsWeaponProjectileConflated)
			{
				_warnings.Add(string.Concat(
					"技能包 '", loadoutId, "' 的槽位 ", rows[i].Slot.ToString(),
					"（技能 ", rows[i].SkillId.ToString(), "）的 WeaponId 与 ProjectileId 相同（都是 '",
					rows[i].WeaponId, "'）：武器 id 不应兼作子弹外观 id，否则抛射物表独立时会对不上。"));
			}
		}

		// ③ 同时保留一个占位技能包，保证"技能包能被组合、冷却与资源能被门控"这条验收点
		//    在宿主接上工厂之前依然成立（DataSkill 是数据层自有的行投影，不依赖 Game.Skill）。
		var skills = new ISkill[rows.Length];
		for (int i = 0; i < skills.Length; i++)
		{
			CharacterSkillSpec row = rows[i];
			row.TryGetSlot(out SkillSlot slot);
			skills[i] = new DataSkill(row.SkillId, row.ProjectileId, slot, row.CooldownSeconds, row.ManaCost);
		}
		Loadouts.Register(SkillLoadout.FromSkills(loadoutId, skills));
	}

	/// <summary>
	/// 全部技能行（键 = <see cref="CharacterSkillSpec.SkillId"/>）。宿主 <c>ISkillFactory</c>
	/// 按 <see cref="CharacterSkillSpec.Kind"/> 决定实例化成什么实现 —— 数据层只出描述，不构造。
	/// </summary>
	public IReadOnlyDictionary<int, CharacterSkillSpec> SkillRows => _skillRows;

	/// <summary>
	/// 内容装配过程中发现的**非致命**数据问题（中文说明）。
	/// <para>
	/// 例如"武器 id 兼作子弹外观 id"这类 v1 允许、但将来会踩坑的写法。
	/// 与解析异常不同：这些不阻止启动，但必须在日志里可见，否则就是埋雷。
	/// 测试拿它当"内容质量总闸"——正常情况下必须是 0 条。
	/// </para>
	/// </summary>
	public IReadOnlyList<string> Warnings => _warnings;

	private readonly List<string> _warnings = new();

	private readonly Dictionary<int, CharacterSkillSpec> _skillRows = new();

	private void RegisterLoadout(string loadoutId, (SkillSlot Slot, int SkillId, float Cooldown, float Mana)[] entries)
	{
		var skills = new ISkill[entries.Length];
		for (int i = 0; i < entries.Length; i++)
		{
			skills[i] = new DataSkill(
				entries[i].SkillId, string.Concat("skill_", entries[i].SkillId.ToString()),
				entries[i].Slot, entries[i].Cooldown, entries[i].Mana);

			// 怪物/旧角色的技能行同样进字典（Kind = data），让宿主的工厂有统一的输入来源。
			// ★ 2026-11-11 合并修正：不再"按 SkillId 已存在就跳过"。同一个 SkillId 会被多个包共享
			//   （`slime_kit` 的 1102 与 `goblin_kit` 的 1102），而后面 `RegisterMonsterKit` /
			//   `RegisterHeroKit` 会用**真开火行**覆盖它 —— 这里写成条件写入时，查找顺序一变，
			//   占位行就会把真行盖掉（`chosen_hero` 的左键因此变回 NullSkill）。改为两份都写，
			//   包级行交给 `RegisterSkillRow`（它保证真行不会被占位行盖回）。
			var placeholder = new CharacterSkillSpec(
				entries[i].SkillId, CharacterSkillSpec.KindData,
				string.Empty, string.Concat("skill_", entries[i].SkillId.ToString()),
				entries[i].Cooldown, entries[i].Mana,
				CharacterSkillSpecs.ToSlotNumber(entries[i].Slot));
			RegisterGlobalSkillRow(placeholder);
			RegisterSkillRow(loadoutId, placeholder);

			// 技能包 = 「槽位 → SkillId」映射（宿主工厂按它逐槽组装）。
			RecordLoadoutSlot(loadoutId, CharacterSkillSpecs.ToSlotNumber(entries[i].Slot), entries[i].SkillId);
		}
		Loadouts.Register(SkillLoadout.FromSkills(loadoutId, skills));
	}

	/// <summary>
	/// 两种史莱姆的技能包：只有左键一槽（怪物没有冲刺/切武器/交互）。
	/// <para>
	/// 与人物技能包同构 —— 怪物和玩家用的是同一套技能行结构，
	/// 差异只在**填了几个槽**。这是"玩家怪物同源"的又一处体现。
	/// </para>
	/// </summary>
	private void BuildMonsterKits()
	{
		// ★ 2026-11-11 合并修正：新版把 `goblin_kit` / `ogre_kit` 也收进了 `BuildMonsterArsenal()`
		//   （真开火行）。这里只为"该分支新增的两只史莱姆"建骨架，避免覆盖掉真行。
		// ★ 2026-11-12 SkillId 修正：两只史莱姆原先借用了 `goblin_kit`(1102) / `ogre_kit`(1104) 的
		//   SkillId —— 正是 `RegisterMonsterKit` 注释里点名的「静默串味」隐患。真表
		//   characters.xlsx/SkillLoads 已经给了它们各自的号：slime_kit=1110、slime_bomb_kit=1111。
		RegisterLoadout("slime_kit", new[]
		{
			(SkillSlot.PrimaryAttack, 1110, 1.6f, 0f),
		});
		RegisterLoadout("slime_bomb_kit", new[]
		{
			(SkillSlot.PrimaryAttack, 1111, 2.2f, 0f),
		});
	}

	/// <summary>
	/// 给 5 只怪物配齐「默认技能 + 默认武器 + 默认子弹」，让它们真正能开枪。
	/// <para>
	/// <b>为什么单独一个方法</b>：<see cref="BuildMonsterKits"/> 出的是"技能包骨架"（早期只有
	/// 一个 <see cref="CharacterSkillSpec.KindData"/> 占位槽，怪物实质上永远不开火）；本方法把
	/// 其中"会开火"的那几只补成与人物<u>完全同构</u>的形状 —— 同样走
	/// <see cref="RegisterMonsterKit"/> → <see cref="CharacterSkillSpec.KindFireProjectile"/>
	/// → 宿主 <c>ContentSkillFactory</c> 实例化 <c>FireProjectileSkill</c> 这一条路。
	/// </para>
	/// <para>
	/// <b>近战怪为什么没有子弹</b>：<c>goblin_grunt</c> 与 <c>ogre_brute</c> 的武器行
	/// <c>ProjectileId</c> 为空是**刻意的**（近战不发射抛射物，靠碰撞体结算）。它们仍然登记了
	/// 武器行，所以"左键 → 武器 → 伤害数值"这条链是通的，只是末端不出子弹。
	/// 这正是"武器→子弹可空"与"武器→子弹缺失"的区别，回归用例会分别断言。
	/// </para>
	/// </summary>
	private void BuildMonsterArsenal()
	{
		// ── 怪物武器行（号段 30xx，与人物 2001..2005 分开，避免查表串味） ──
		// 数值刻意比人物低一档：小怪是消耗品，不该和玩家同一火力基线。
		var gruntClub = new CharacterWeaponSpec("club_goblin", 3001, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 6f, bulletSpeed: 0f, rangeMeters: 1.6f, spreadDegrees: 0f,
			criticalChance: 0f, criticalMultiplier: 1f, projectileRadius: 0.16f,
			shotCooldown: 1.4f, combatWeaponId: "club_401");
		var archerBow = new CharacterWeaponSpec("bow_goblin", 3002, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 9f, bulletSpeed: 16f, rangeMeters: 14f, spreadDegrees: 3f,
			criticalChance: 0.05f, criticalMultiplier: 1.5f, projectileRadius: 0.09f,
			shotCooldown: 1.8f, combatWeaponId: "bow_201");
		var ogreMaul = new CharacterWeaponSpec("maul_ogre", 3003, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 22f, bulletSpeed: 0f, rangeMeters: 2.2f, spreadDegrees: 0f,
			criticalChance: 0f, criticalMultiplier: 1f, projectileRadius: 0.4f,
			shotCooldown: 2.4f, combatWeaponId: "club_401");
		var slimeSpit = new CharacterWeaponSpec("spit_slime", 3004, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 5f, bulletSpeed: 11f, rangeMeters: 9f, spreadDegrees: 6f,
			criticalChance: 0f, criticalMultiplier: 1f, projectileRadius: 0.13f,
			shotCooldown: 1.6f, combatWeaponId: "smg_102");
		var slimeBomb = new CharacterWeaponSpec("bomb_slime", 3005, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 14f, bulletSpeed: 9f, rangeMeters: 8f, spreadDegrees: 0f,
			criticalChance: 0f, criticalMultiplier: 1f, projectileRadius: 0.22f,
			shotCooldown: 2.2f, combatWeaponId: "orb_501");

		Assemblies.RegisterWeapon(gruntClub);
		Assemblies.RegisterWeapon(archerBow);
		Assemblies.RegisterWeapon(ogreMaul);
		Assemblies.RegisterWeapon(slimeSpit);
		Assemblies.RegisterWeapon(slimeBomb);

		// ── 旧版玩家（player_hero / chosen_hero）的武器行 ──
		// 它们没有 VariantAssembly 行（装配清单是 test_hero 系列才有的），武器只能走显式登记表。
		// 数值镜像 characters.xlsx/Weapons 的 pistol_legacy / orb_chosen 两行。
		var legacyPistol = new CharacterWeaponSpec("pistol_legacy", 100101, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 18f, bulletSpeed: 22f, rangeMeters: 24f, spreadDegrees: 1.5f,
			criticalChance: 0.05f, criticalMultiplier: 1.75f, projectileRadius: 0.10f,
			shotCooldown: 0.12f, pelletsPerShot: 1, combatWeaponId: "pistol_101");
		var chosenOrb = new CharacterWeaponSpec("orb_chosen", 100102, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 14f, bulletSpeed: 18f, rangeMeters: 20f, spreadDegrees: 2f,
			criticalChance: 0.05f, criticalMultiplier: 1.75f, projectileRadius: 0.12f,
			shotCooldown: 0.16f, pelletsPerShot: 1, combatWeaponId: "orb_501");
		// T150：初代勇者的出生装备。数值**克隆 pistol_legacy**（占位），combat 契约用 rifle_202。
		// 行本身由 migrate_variant_progression.py 追加到 characters.xlsx/Weapons，parity 用例逐字段钉住。
		var ak47 = new CharacterWeaponSpec("ak47", 100103, // arch-ok: 镜像 characters.xlsx/Weapons（真源是 Excel）
			damage: 18f, bulletSpeed: 22f, rangeMeters: 24f, spreadDegrees: 1.5f,
			criticalChance: 0.05f, criticalMultiplier: 1.75f, projectileRadius: 0.10f,
			shotCooldown: 0.12f, pelletsPerShot: 1, combatWeaponId: "rifle_202");
		Assemblies.RegisterWeapon(legacyPistol);
		Assemblies.RegisterWeapon(chosenOrb);
		Assemblies.RegisterWeapon(ak47);

		// ── 技能包：怪物同样"左键 = 开火" ──
		// skill id 复用既有号段（1102 近战 / 1103 弓射 / 1104 重砸 / 1105 法弹），
		// 所以这里不能用 RegisterMonsterKit 的默认 projectileId 推导，必须显式传。
		RegisterMonsterKit("goblin_kit", 1102, gruntClub, string.Empty);          // 近战：无抛射物
		RegisterMonsterKit("goblin_archer_kit", 1103, archerBow, "proj_arrow_goblin");
		RegisterMonsterKit("ogre_kit", 1104, ogreMaul, string.Empty);             // 近战：无抛射物
		RegisterMonsterKit("slime_kit", 1110, slimeSpit, "proj_spit_slime");
		RegisterMonsterKit("slime_bomb_kit", 1111, slimeBomb, "proj_bomb_slime");

		// ── 旧版玩家（player_hero / chosen_hero）的左键同样补真开火 ──
		// 与怪物不同，它们保留五槽（冲刺/切武器/独有/交互仍走 RegisterLoadout 的占位行），
		// 只把左键换成真 fire_projectile —— 「补一槽」而不是「重建整包」。
		// ★ 2026-11-12：`player_kit` 的重新绑定已移到 `BuildHeroV1()` 里 —— 真表说它绑的是
		//   `pistol_basic`，而那一武器行正是在 `BuildHeroV1()` 里建出来的，只有那里能同时
		//   拿到 `pistol` 且在 `Assemblies.Resolve()` 之前完成注册（否则 Resolve 的缓存会被作废）。
		//   详见 BuildHeroV1 末尾的「player_kit 重新绑定」注释。
		RegisterMonsterKit("chosen_kit", 1105, chosenOrb, "proj_orb_chosen");

		// ★ 2026-11-30（T27）：真表里 player_kit / chosen_kit 的 Dash 槽是 Kind=dash，
		//   而 RegisterLoadout 建的占位行是 Kind=data —— 镜像必须与真表一致，否则这两个包
		//   的冲刺永远落到 NullSkill（T27 的 SkillLoads parity 用例抓到的第一条分叉）。
		RegisterDashRow("player_kit", 1001, 1.2f, 8f); // arch-ok: 镜像 characters.xlsx/SkillLoads 的冲刺激活行
		RegisterDashRow("chosen_kit", 1001, 1.0f, 8f); // arch-ok: 镜像 characters.xlsx/SkillLoads 的冲刺激活行

		// ★ T64：真表里 player_kit / chosen_kit 的 Q 槽是 Kind=weapon_swap，而 RegisterLoadout
		//   建的占位行是 Kind=data —— 镜像必须与真表一致，否则这两个包的切武器永远落到 NullSkill。
		//   RegisterSkillRow 保证非 data 行优先，不会被先写入的占位行盖回。
		RegisterSkillRow("player_kit", new CharacterSkillSpec(1201, CharacterSkillSpec.KindWeaponSwap,
			string.Empty, "skill_1201", 1f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.WeaponSwap)));
		RegisterSkillRow("chosen_kit", new CharacterSkillSpec(1201, CharacterSkillSpec.KindWeaponSwap,
			string.Empty, "skill_1201", 1f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.WeaponSwap)));

		// ── 定义 id → 武器行 ──
		// 怪物没有 VariantAssembly 行（那是人物专用的"装配清单"），所以与武器的关联在这里显式登记。
		// 统一喂进 _actorWeapons，让「定义 → 武器」对人物和怪物只留一条查询路径
		// （WeaponOfActor），否则宿主得为两类角色各写一套分支。
		_actorWeapons["goblin_grunt"] = gruntClub;
		_actorWeapons["goblin_archer"] = archerBow;
		_actorWeapons["ogre_brute"] = ogreMaul;
		_actorWeapons["slime_401"] = slimeSpit;
		_actorWeapons["slime_403"] = slimeBomb;
		_actorWeapons["chosen_hero"] = chosenOrb;
	}

	/// <summary>
	/// 「角色定义 id → 武器行」的唯一查询入口（人物查变体清单、怪物查显式登记表）。
	/// <para>
	/// <b>为什么要有它</b>：宿主的 <c>IWeaponStatsSource</c> 早先只认
	/// <c>Assemblies.Find(variantId).Weapon</c>，而怪物没有变体行 —— 于是怪物装配时
	/// <c>Get()</c> 直接抛异常（或静默没枪）。把两条来源收进一个方法后，
	/// 宿主只需调用它一次，新增一类怪物只改数据（规则7）。
	/// </para>
	/// </summary>
	/// <param name="definitionId">角色定义 id，如 <c>goblin_archer</c> / <c>test_hero</c>。</param>
	/// <returns>武器行；该角色没配武器（或不认识这个 id）返回 <c>null</c>。</returns>
	/// <summary>
	/// 构建「characters 武器行 id → combat 武器行 id」的关联表（来自 <c>Weapons.CombatWeaponId</c> 列）。
	/// <para>
	/// <b>为什么需要它</b>：<c>combat.xlsx/Weapons</c>（8 行）与 <c>characters.xlsx/Weapons</c>（11+ 行）
	/// **零重叠** —— 技能行里写的是后者（如 <c>pistol_basic</c>），而运行期武器数值的唯一真源是前者。
	/// 这一列就是两表之间的唯一关联键（ARCH §26.9-3）。
	/// </para>
	/// <para>
	/// 只登记 <see cref="CharacterWeaponSpec.CombatWeaponId"/> 非空的行；空 = 该武器本轮还没有
	/// combat 对应行（允许，运行期会明确失败而不是编造数值）。
	/// </para>
	/// </summary>
	public IReadOnlyDictionary<string, string> BuildCombatWeaponIdMap()
	{
		var map = new Dictionary<string, string>(StringComparer.Ordinal);
		IReadOnlyList<CharacterWeaponSpec> weapons = AllWeaponSpecs();
		for (int i = 0; i < weapons.Count; i++)
		{
			CharacterWeaponSpec weapon = weapons[i];
			if (!string.IsNullOrEmpty(weapon.CombatWeaponId))
			{
				map[weapon.Id] = weapon.CombatWeaponId;
			}
		}
		return map;
	}

	/// <summary>本内容集登记过的全部武器行（去重；诊断与关联表构建用）。</summary>
	private IReadOnlyList<CharacterWeaponSpec> AllWeaponSpecs()
	{
		var seen = new Dictionary<string, CharacterWeaponSpec>(StringComparer.Ordinal);
		foreach (CharacterAssemblyOf<SkillLoadout> assembly in Assemblies.Assemblies)
		{
			if (assembly.Weapon is not null)
			{
				seen[assembly.Weapon.Id] = assembly.Weapon;
			}
		}
		foreach (KeyValuePair<string, CharacterWeaponSpec> pair in _actorWeapons)
		{
			if (pair.Value is not null)
			{
				seen[pair.Value.Id] = pair.Value;
			}
		}
		return new List<CharacterWeaponSpec>(seen.Values);
	}

	public CharacterWeaponSpec? WeaponOfActor(string definitionId)
	{
		if (string.IsNullOrEmpty(definitionId))
		{
			return null;
		}

		// ★ T160：玩家的武器**只**来自出生装备。门控落在武器源里（而不是装配系统按 Kind 特判）：
		//   StartingWeaponId 为空 ⇒ 返回 null ⇒ 装配系统拿不到武器 ⇒ 空手不能攻击。
		//   怪物仍走下面的原逻辑（SkillLoads 天生武器）。
		ActorDefinition? definition = Definitions.Find(definitionId);
		if (definition is not null && definition.Kind == ActorKind.Player)
		{
			CharacterVariantSpec? variant = Assemblies.FindVariantSpec(definitionId);
			if (variant is not null)
			{
				if (string.IsNullOrEmpty(variant.StartingWeaponId) && string.IsNullOrEmpty(variant.StartingEquipmentId))
				{
					return null; // 空手
				}
				return StartingWeaponOf(Definitions.SlotOf(definitionId));
			}
			// 没有 VariantAssembly 行的玩家（旧的 player_hero 等）没有出生装备可谈，落到下面的旧查询。
		}

		// ★ 2026-11-11 合并 monster-arsenal → main 时补的接线：
		//   本分支把「怪物武器行 + 左键改真开火」收成了 BuildMonsterArsenal()/RegisterMonsterKit()，
		//   但它们此前只影响 _skillRows / _actorWeapons / Loadouts，**没有登记进变体仓库**，
		//   于是人物（走 Assemblies.Get(variant).Weapon）查不到武器行 —— 症状是"左键永不出弹"。
		//   这里把两条来源收成一个入口：先查显式登记表（怪物/旧版角色），再查变体清单（人物）。
		if (_actorWeapons.TryGetValue(definitionId, out CharacterWeaponSpec? registered))
		{
			return registered;
		}

		return Assemblies.Find(definitionId)?.Weapon;
	}

	/// <summary>已注入的 progression 内容源（词条/装备定义）；<c>null</c> = 还没注入也没加载。</summary>
	public ProgressionContentTable? Progression => _progression;

	private ProgressionContentTable? _progression;

	/// <summary>
	/// 注入 progression 内容源。测试用它灌内存表；真实会话不注入也可以在首次解析装备/词条时
	/// 延迟加载 <c>data/generated/progression.json</c>（见 <see cref="RequireProgression"/>）。
	/// </summary>
	public void SetProgression(ProgressionContentTable? progression) => _progression = progression;

	/// <summary>
	/// 取本轮任务要求解析装备/词条的那个变体（按 <c>ActorDefinitionRegistry</c> 槽位号找）。
	/// 找不到（例如怪物没有 <c>VariantAssembly</c> 行）返回 <c>null</c>。
	/// </summary>
	public CharacterVariantSpec? VariantOf(int definitionSlot)
	{
		IReadOnlyList<CharacterAssemblyOf<SkillLoadout>> all = Assemblies.Assemblies;
		for (int i = 0; i < all.Count; i++)
		{
			if (all[i].DefinitionSlot == definitionSlot)
			{
				return all[i].Variant;
			}
		}
		return null;
	}

	/// <summary>
	/// 玩家出生武器：<c>StartingEquipment</c> → <c>Equipments.WeaponId</c> → <c>Weapons</c>。
	/// <para>
	/// <b>空串 = 空手</b>（返回 <c>null</c>，调用方不得回退到 <see cref="WeaponOfActor"/>）：
	/// 玩家武器只认出生装备，这是 T160 对「装备是唯一攻击入口」的落点。
	/// </para>
	/// </summary>
	/// <exception cref="ContentLoadException">有装备 id 但 progression 未就绪 / 装备或武器行不存在。</exception>
	public CharacterWeaponSpec? StartingWeaponOf(int definitionSlot)
	{
		CharacterVariantSpec? variant = VariantOf(definitionSlot);
		if (variant is null)
		{
			return null;
		}

		// ① 构建期已解析出的武器行（FillVariants 注入 progression 时 / BuildBuiltinV1 显式写死）。
		if (!string.IsNullOrEmpty(variant.StartingWeaponId))
		{
			CharacterWeaponSpec? resolved = Assemblies.FindWeapon(variant.StartingWeaponId);
			if (resolved is null)
			{
				throw new ContentLoadException(string.Concat(
					"变体「", variant.Id, "」的 StartingWeaponId=「", variant.StartingWeaponId,
					"」，但 characters.xlsx/Weapons 里没有这一行（外键断链）。"));
			}
			return resolved;
		}

		// ② 空装备 = 空手。
		if (string.IsNullOrEmpty(variant.StartingEquipmentId))
		{
			return null;
		}

		// ③ 构建期未注入 progression：延迟解析 StartingEquipment → Equipments.WeaponId。

		ProgressionContentTable progression = RequireProgression(
			string.Concat("变体「", variant.Id, "」的 StartingEquipment=「", variant.StartingEquipmentId, "」"));
		if (!progression.TryGetEquipment(variant.StartingEquipmentId, out EquipmentContent equipment))
		{
			throw new ContentLoadException(string.Concat(
				"变体「", variant.Id, "」的 StartingEquipment=「", variant.StartingEquipmentId,
				"」，但 progression.xlsx/Equipments 里没有这一行（外键断链）。"));
		}

		CharacterWeaponSpec? weapon = Assemblies.FindWeapon(equipment.WeaponId);
		if (weapon is null)
		{
			throw new ContentLoadException(string.Concat(
				"装备「", equipment.Id, "」的 WeaponId=「", equipment.WeaponId,
				"」，但 characters.xlsx/Weapons 里没有这一行（外键断链）。"));
		}
		return weapon;
	}

	/// <summary>
	/// 变体出生时自带的词条：<c>VariantAssembly.Affixes</c>（人物常驻）+ <c>StartingEquipment</c>
	/// 对应 <c>Equipments.Affixes</c>（装备自带）。
	/// <para>
	/// <b>两者是加法叠加，不做乘法复合</b>：<c>Final[stat] = Base[stat] + Σ所有词条.Value</c>。
	/// 例如人物词条「信念」+20%、AK47 自带词条「信念」+20% → <c>DamageMul = 1.4</c>（不是 1.2，也不是 1.44）。
	/// </para>
	/// <para>
	/// 顺序固定：先人物、后装备（加法可交换，但确定性便于断言与日志）。
	/// 只有人物与装备都为空时才返回空数组且**不加载 progression**；
	/// 任一 id 未知 / 装备行缺失一律抛中文 <see cref="ContentLoadException"/>。
	/// </para>
	/// </summary>
	/// <exception cref="ContentLoadException">有词条 id 但 progression 未就绪 / 词条或装备不存在。</exception>
	public AffixEntry[] AffixesOf(int definitionSlot)
	{
		CharacterVariantSpec? variant = VariantOf(definitionSlot);
		if (variant is null)
		{
			return Array.Empty<AffixEntry>();
		}

		// 人物与装备都没有词条来源 ⇒ 不需要 progression（保持「无词条变体不加载」的契约）。
		if (variant.AffixIds.Length == 0 && string.IsNullOrEmpty(variant.StartingEquipmentId))
		{
			return Array.Empty<AffixEntry>();
		}

		ProgressionContentTable progression = RequireProgression(
			string.Concat("变体「", variant.Id, "」的 Affixes"));

		var entries = new List<AffixEntry>(variant.AffixIds.Length + 2); // arch-ok: 容量提示，不是玩法数值
		AppendAffixes(entries, progression, variant.AffixIds,
			string.Concat("变体「", variant.Id, "」的 Affixes"));

		if (!string.IsNullOrEmpty(variant.StartingEquipmentId))
		{
			if (!progression.TryGetEquipment(variant.StartingEquipmentId, out EquipmentContent equipment))
			{
				throw new ContentLoadException(string.Concat(
					"变体「", variant.Id, "」的 StartingEquipment=「", variant.StartingEquipmentId,
					"」，但 progression.xlsx/Equipments 里没有这一行（外键断链）。"));
			}
			AppendAffixes(entries, progression, equipment.AffixIds,
				string.Concat("装备「", equipment.Id, "」的 Affixes"));
		}
		return entries.ToArray();
	}

	/// <summary>把一组词条 id 解析成 <see cref="AffixEntry"/> 追加进列表（未知名抛中文异常）。</summary>
	private static void AppendAffixes(
		List<AffixEntry> entries,
		ProgressionContentTable progression,
		IReadOnlyList<string> affixIds,
		string owner)
	{
		for (int i = 0; i < affixIds.Count; i++)
		{
			string affixId = affixIds[i];
			if (!progression.TryGetAffix(affixId, out AffixContent affix))
			{
				throw new ContentLoadException(string.Concat(
					owner, " 引用了「", affixId,
					"」，但 progression.xlsx/Affixes 里没有这一行（外键断链）。"));
			}
			entries.Add(new AffixEntry(affix.StatId, affix.Value));
		}
	}

	/// <summary>
	/// 解析 progression 内容源：有注入用注入的，没有就延迟加载 <c>data/generated/progression.json</c>。
	/// <para>加载失败**必须抛**：玩家有装备/词条却静默空手，是比崩溃更难排查的失效。</para>
	/// </summary>
	private ProgressionContentTable RequireProgression(string why)
	{
		if (_progression is not null)
		{
			return _progression;
		}
		try
		{
			_progression = ProgressionContentTable.Build();
		}
		catch (Exception error)
		{
			throw new ContentLoadException(string.Concat(
				why, " 需要 progression 内容源，但加载 data/generated/progression.json 失败。\n",
				"  → 先跑：gen_progression_xlsx.py → gen_content_json.py，",
				"或在测试里调用 CharacterContentSet.SetProgression(...)。\n原因：", error.Message), error);
		}
		return _progression;
	}

	/// <summary>
	/// 「角色定义 id → 武器行」的**唯一查询入口**（人物查变体清单、怪物/旧角色查显式登记表）。
	/// <para>
	/// <b>2026-11-11 合并注记</b>：本分支原有两个同名入口合并成一后，`BuildMonsterArsenal()` 把
	/// <b>旧版玩家</b>（`player_hero` / `chosen_hero`）也一并收进了 `_actorWeapons` —— 它们没有
	/// VariantAssembly 行，武器只能从这里查。漏掉它们的症状是"旧角色按左键永不出弹"。
	/// </para>
	/// </summary>

	/// <summary>
	/// 登记一个"怪物会开火"的技能包：左键槽 = <see cref="CharacterSkillSpec.KindFireProjectile"/>。
	/// <para>
	/// 与 <see cref="RegisterHeroKit"/> 的差别只有两点：① 怪物不占冲刺/独有技槽，
	/// 只出左键一槽；② 冷却直接取武器行（同一"单一真源"约定），不再另填。
	/// 其余完全同构 —— 这就是"玩家怪物同源"在技能层的落点。
	/// </para>
	/// </summary>
	/// <param name="loadoutId">技能包 id（= 角色定义的 <c>SkillLoadoutId</c>）。</param>
	/// <param name="attackSkillId">左键技能 id。</param>
	/// <param name="weapon">武器行（决定伤害/冷却/射程）。</param>
	/// <param name="projectileId">子弹外观 id；空串 = 近战，不发射抛射物。</param>
	private void RegisterMonsterKit(
		string loadoutId, int attackSkillId, CharacterWeaponSpec weapon, string projectileId)
	{
		var row = new CharacterSkillSpec(attackSkillId, CharacterSkillSpec.KindFireProjectile,
			weapon.Id, projectileId,
			weapon.ShotCooldown, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.PrimaryAttack));

		// ① 技能行按「技能包 + 槽位」登记（2026-11-11 合并修正）：
		//    旧写法 `_skillRows[attackSkillId] = row` 是**以 SkillId 为键**，而 `slime_kit`/`slime_bomb_kit`
		//    分别与 `goblin_kit`(1102) / `ogre_kit`(1104) 共用 SkillId —— 字典被后来的行覆盖，
		//    先登记的包查出来的就是别人的武器/子弹（静默串味）。改为登记在包上，键 = (包, 槽位)。
		RegisterSkillRow(loadoutId, row);
		RecordLoadoutSlot(loadoutId, row.Slot, attackSkillId);

		if (row.SuspectsWeaponProjectileConflated)
		{
			_warnings.Add(string.Concat(
				"技能包 '", loadoutId, "' 的 WeaponId 与 ProjectileId 相同（都是 '",
				row.WeaponId, "'）：武器 id 不应兼作子弹外观 id。"));
		}

		// ② 技能包重建：用真行**原地替换本槽位**，其余槽位（冲刺/切武器/独有/交互）保持原样。
		//    2026-11-11 合并修正：旧写法把整个包替换成"只有左键"的单槽包，人物旧角色
		//    （`player_kit` / `chosen_kit`）因此在装配后丢掉冲刺与独有技 —— 而回归用例只查数据行、
		//    不查运行时技能包，所以静默通过。改为按槽位重建，保留五个槽。
		//    （Replace 而非重注册 —— 槽位号不变，已生成角色的 LoadoutSlot 继续有效。）
		RebuildLoadoutKeepingOtherSlots(loadoutId, row);
	}

	/// <summary>
	/// 给用 <see cref="RegisterLoadout"/> 建骨架的旧技能包补一条**真 dash 行**
	/// （真表里这两个包的 Dash 槽写的是 <c>Kind=dash</c>，不是占位）。
	/// </summary>
	private void RegisterDashRow(string loadoutId, int skillId, float cooldownSeconds, float manaCost)
	{
		var row = new CharacterSkillSpec(
			skillId, CharacterSkillSpec.KindDash, string.Empty,
			string.Concat("skill_", skillId.ToString()),
			cooldownSeconds, manaCost,
			CharacterSkillSpecs.ToSlotNumber(SkillSlot.Dash));
		RegisterGlobalSkillRow(row);
		RegisterSkillRow(loadoutId, row);
	}

	/// <summary>
	/// 把一个技能包的某个槽位换成真技能行，**其余槽位原样保留**（缺失的槽用占位技能补齐，
	/// 让包始终是五槽定长 —— 与 <see cref="SkillLoadout"/> 的"五固定槽"契约一致）。
	/// </summary>
	/// <summary>
	/// 把一个技能包的某个槽位换成真技能行，**其余槽位原样保留**。
	/// <para>
	/// <b>为什么这里直接改槽表、而不是 <c>FromSkills</c> 重建整包</b>：重建会把没配的槽也填成
	/// 占位技能，于是"哥布林没有冲刺"这条数据差异被抹平（回归用例 <c>BuiltinContent_MonsterAndPlayerShareLoadoutMechanism</c>
	/// 就是钉这个形状的）。只替换目标槽 + <c>Replace</c> 保持槽位号不变，两边契约都不破。
	/// </para>
	/// </summary>
	private void RebuildLoadoutKeepingOtherSlots(string loadoutId, in CharacterSkillSpec replaced)
	{
		SkillLoadout? current = Loadouts.Find(loadoutId);
		if (current is null)
		{
			return;
		}

		var skills = new List<ISkill>();
		for (int i = CharacterSkillSpecs.MinSlotNumber; i <= CharacterSkillSpecs.MaxSlotNumber; i++)
		{
			ISkill? existing = current.Get((SkillSlot)i);
			if (existing is not null && i != replaced.Slot)
			{
				skills.Add(existing);
			}
		}
		skills.Add(new DataSkill(replaced.SkillId, replaced.ProjectileId, (SkillSlot)replaced.Slot,
			replaced.CooldownSeconds, replaced.ManaCost));
		Loadouts.Replace(loadoutId, SkillLoadout.FromSkills(loadoutId, skills));
	}

	/// <summary>记录「技能包 + 槽位号 → SkillId」（Register* 系列统一从这里维护索引）。</summary>
	private void RecordLoadoutSlot(string loadoutId, int slotNumber, int skillId)
	{
		if (slotNumber < CharacterSkillSpecs.MinSlotNumber || slotNumber > CharacterSkillSpecs.MaxSlotNumber)
		{
			return;
		}
		if (!_loadoutSlots.TryGetValue(loadoutId, out int[]? table))
		{
			table = new int[CharacterSkillSpecs.SlotCount];
			_loadoutSlots[loadoutId] = table;
		}
		table[slotNumber - CharacterSkillSpecs.MinSlotNumber] = skillId;
	}

	/// <summary>
	/// 按「技能包 + 槽位号」查一行技能数据（**宿主 <c>ISkillFactory</c> 的主入口**）。
	/// <para>
	/// 数据层的契约 = 纯数据行：调用方拿到 <see cref="CharacterSkillSpec"/> 后，
	/// 自己按 <c>Kind</c> / <c>WeaponId</c> / <c>ProjectileId</c> / 冷却 / 消耗决定 new 哪个
	/// <see cref="ISkill"/> 并塞进 <see cref="SkillLoadout"/>，数据层不参与构造。
	/// </para>
	/// <para>
	/// <b>为什么不抛异常</b>：内容是策划改的，缺一行/填错槽位是很常见的编辑态错误；
	/// 返回 <c>null</c> 让宿主决定是兜底还是报错，比在数据层里炸掉更好定位。
	/// </para>
	/// </summary>
	/// <param name="loadoutId">技能包 id，如 <c>test_hero_kit</c>。</param>
	/// <param name="slotNumber">槽位号 1..5（1=Dash 2=PrimaryAttack 3=WeaponSwap 4=Signature 5=Interact）。</param>
	/// <returns>技能行；技能包不存在 / 槽位越界 / 该槽留空（SkillId=0）都返回 <c>null</c>。</returns>
	public CharacterSkillSpec? SkillRowOf(string loadoutId, int slotNumber)
	{
		if (string.IsNullOrEmpty(loadoutId)
			|| slotNumber < CharacterSkillSpecs.MinSlotNumber
			|| slotNumber > CharacterSkillSpecs.MaxSlotNumber
			|| !_loadoutSlots.TryGetValue(loadoutId, out int[]? table))
		{
			return null;
		}

		int skillId = table[slotNumber - CharacterSkillSpecs.MinSlotNumber];
		if (skillId == 0)
		{
			return null;
		}

		// 包级行优先（同一个 SkillId 可以被多个包共享，但它们的武器/子弹可以不同）。
		// ★ 2026-11-11（reviewer D3 预检）：这里**不再**静默退回"按 SkillId 全局登记"的旧口径。
		//   全局字典对共享 SkillId 持的是「最后写入者」，与任何真实包都可能无关
		//   （实测：1102 被 slime 的占位行盖掉，而 goblin_kit 的真开火行只写了包级）。
		//   以前退回全局 → 拿到别的包的武器/子弹，不报错不计数；现在改为：返回 null + 记一条可断言的警告。
		if (_loadoutRows.TryGetValue(LoadoutSlotKey(loadoutId, slotNumber), out CharacterSkillSpec row))
		{
			return row;
		}

		// 去重 + 计数（reviewer 2026-11-11 指出：Warnings 是 List，若本方法进每帧路径会无限增长）。
		// 键取「包#槽位」，同一处只记一次；计数供用例断言"合法内容下恒为 0"（比字符串匹配稳）。
		ContentIssueCount++;
		if (_reportedLoadoutGaps.Add(LoadoutSlotKey(loadoutId, slotNumber)))
		{
			_warnings.Add(string.Concat(
				"技能包 '", loadoutId, "' 的槽位 ", slotNumber.ToString(), "（技能 ", skillId.ToString(),
				"）只有全局行、没有包级行：SkillRowOf 返回 null，宿主会把它当空槽。",
				"同一 SkillId 被多个包共享时，全局行可能是别的包的内容。"));
		}
		return null;
	}

	/// <summary>已报过的「缺包级行」位置（去重，避免热路径重复增长 <see cref="Warnings"/>）。</summary>
	private readonly HashSet<string> _reportedLoadoutGaps = new(StringComparer.Ordinal);

	/// <summary>
	/// 内容问题累计计数（**可断言**，reviewer D3）：目前统计「按包查技能行却缺包级行」这一类。
	/// 合法内容下恒为 0；用例直接读它，不再靠字符串匹配 <see cref="Warnings"/>。
	/// </summary>
	public int ContentIssueCount { get; private set; }

	/// <summary>
	/// 全局技能行的登记（键 = SkillId）。**不是唯一依赖**：共享 SkillId 时以最后写入者为准，
	/// 因此任何按包查询都必须走 <see cref="SkillRowOf"/>（包级行优先）。
	/// <para>
	/// <b>优先级</b>：真行（Kind != data）不许被占位行（Kind == data）盖回 —— 与 <see cref="RegisterSkillRow"/>
	/// 同一条纪律。否则 `BuildMonsterKits` 这类"先写骨架"的路径跑在后面时，会把全局行抹成 data。
	/// </para>
	/// <para>
	/// <b>为什么这里不记警告</b>：SkillId 被多个包共享是**既有设计**（1001 冲刺 / 1102 近战 / 1104 重砸 等号段
	/// 本来就跨角色复用），共享本身不是数据错误；真正需要可见的是「某个包缺包级行」那一种，
	/// 由 <see cref="SkillRowOf"/> 记警告。这里记的话会让 <c>Warnings</c> 常驻噪声，淹没真正的错误。
	/// </para>
	/// </summary>
	private void RegisterGlobalSkillRow(in CharacterSkillSpec row)
	{
		if (_skillRows.TryGetValue(row.SkillId, out CharacterSkillSpec existing)
			&& existing.Kind != CharacterSkillSpec.KindData
			&& row.Kind == CharacterSkillSpec.KindData)
		{
			return;
		}
		_skillRows[row.SkillId] = row;
	}

	/// <summary>把一行技能数据登记到「技能包 + 槽位」上（真开火行与占位行都走这里）。</summary>
	private void RegisterSkillRow(string loadoutId, in CharacterSkillSpec row)
	{
		// 「真行」优先级高于占位行（KindData）：同一个包+槽位先由 RegisterLoadout 写占位，
		// 再由 RegisterMonsterKit / RegisterHeroKit 用真开火行覆盖；反过来不许发生（会把真行盖回占位）。
		string key = LoadoutSlotKey(loadoutId, row.Slot);
		if (_loadoutRows.TryGetValue(key, out CharacterSkillSpec existing)
			&& existing.Kind != CharacterSkillSpec.KindData
			&& row.Kind == CharacterSkillSpec.KindData)
		{
			// 已有真行：占位行不得把它盖回 data（否则宿主的 ISkillFactory 又实例化出 NullSkill）。
			return;
		}
		_loadoutRows[key] = row;
	}

	/// <summary>包级技能行的复合键（`包 id + '#' + 槽位号`；槽位号 1..5 不可能含 <c>#</c>，故无歧义）。</summary>
	private static string LoadoutSlotKey(string loadoutId, int slotNumber) =>
		string.Concat(loadoutId, "#", slotNumber.ToString());

	/// <summary>
	/// 按技能包取全部技能 id（**按槽位顺序 1..5**，留空槽为 0）。
	/// <para>
	/// 与 <see cref="SkillRowOf"/> 互补：这个给"一次性看整个包"的调用方（校验、调试面板、测试），
	/// 那个给"逐槽组装"的宿主工厂。不存在的技能包返回空数组而不是抛异常。
	/// </para>
	/// </summary>
	public IReadOnlyList<int> SkillIdsOf(string loadoutId)
	{
		if (!string.IsNullOrEmpty(loadoutId) && _loadoutSlots.TryGetValue(loadoutId, out int[]? table))
		{
			return table;
		}
		return Array.Empty<int>();
	}

	/// <summary>技能包 id → 5 个槽位的 SkillId（索引 = 槽位号 - 1；0 = 该槽留空）。</summary>
	private readonly Dictionary<string, int[]> _loadoutSlots = new(StringComparer.Ordinal);

	/// <summary>「技能包 + 槽位」→ 真技能行（键见 <see cref="LoadoutSlotKey"/>；真开火行在此，占位行在 <see cref="_skillRows"/>）。</summary>
	private readonly Dictionary<string, CharacterSkillSpec> _loadoutRows = new(StringComparer.Ordinal);

	/// <summary>角色定义 id → 武器行（只收「没有变体行」的角色，如怪物；人物的武器在装配清单里）。</summary>
	private readonly Dictionary<string, CharacterWeaponSpec> _actorWeapons = new(StringComparer.Ordinal);
}

/// <summary>
/// 数据层自有的技能占位实现：只携带 id / 槽位 / 冷却 / 消耗，施放不产出任何东西。
/// <para>
/// <b>为什么数据层要自带一个 <see cref="ISkill"/></b>：数据层不许 <c>using Game.Skill</c>（规则5、规则7）。
/// 但"技能包能被组合、冷却与资源能被门控"这条能力属于数据层自己的验收范围，
/// 需要一个不依赖业务层的实现来跑通门控，所以在数据层内提供一个最小行投影。
/// 真正会开火的技能由宿主 <c>ISkillFactory</c> 按 <c>Kind</c> 实例化，与本类无关。
/// </para>
/// <para><u>重要</u>：本类的 <c>Cast</c> 永远返回成功但**不产生任何效果**，所以"能倒计时"≠"能开火"。</para>
/// </summary>
public sealed class DataSkill : ISkill
{
	/// <summary>构造一行技能占位。</summary>
	public DataSkill(int id, string defId, SkillSlot slot, float cooldownSeconds, float manaCost)
	{
		Id = id;
		DefId = defId ?? string.Empty;
		DefaultSlot = slot;
		CooldownSeconds = cooldownSeconds;
		ManaCost = manaCost;
	}

	/// <inheritdoc />
	public int Id { get; }

	/// <inheritdoc />
	public string DefId { get; }

	/// <inheritdoc />
	public SkillSlot DefaultSlot { get; }

	/// <inheritdoc />
	public float CooldownSeconds { get; }

	/// <inheritdoc />
	public float ManaCost { get; }

	/// <inheritdoc />
	public bool CanCast(in SkillContext ctx) => ctx.IsOffCooldown && ctx.HasMana(ManaCost);

	/// <inheritdoc />
	public SkillCastResult Cast(in SkillContext ctx) => SkillCastResult.Ok();

	/// <inheritdoc />
	public void Tick(float deltaTime, in SkillContext ctx)
	{
	}
}

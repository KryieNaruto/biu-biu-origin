using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;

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
    /// <item><b>已接</b>：<c>Characters</c> / <c>StatPacks</c> / <c>SkillLoads</c> / <c>Weapons</c>
    /// 四张表 —— 也就是「角色定义 + 数值包 + 技能包 + 武器行」这条运行期链路，与
    /// <c>tests/Characters/CharacterXlsxBinder.cs</c> 读的是同一批列。</item>
    /// <item><b>未接（如实说明）</b>：<c>Assemblies</c> / <c>VariantAssembly</c> / <c>VisualPacks</c> /
    /// <c>CameraPacks</c> / <c>InputPacks</c>。它们的列与运行期结构是**不同词汇**
    /// （表里是 <c>Stat,Skill,Weapon,Aim,Move,Lifecycle,PlayerInput</c> 7 个能力位词，
    /// 运行期 <c>CharacterModuleSet</c> 是 6 个模块词，无一一对应），见 ARCHITECTURE §4.10.5 的 OQ-1/2/3。
    /// 在没有裁定之前硬映射就是「复制粘贴式实现」，所以**不接**，并把这件事留在文档里而不是埋进代码。</item>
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

        FillSkillLoads(generated.RequireSheet(GeneratedDocumentCharacters, "SkillLoads"), "characters/SkillLoads");
        FlushLoadouts();

        FillWeapons(generated.RequireSheet(GeneratedDocumentCharacters, "Weapons"), "characters/Weapons");
        FillCharacters(generated.RequireSheet(GeneratedDocumentCharacters, "Characters"), "characters/Characters");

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
    /// </summary>
    private void FillSkillLoads(GeneratedContentSheet sheet, string context)
    {
        for (int i = 0; i < sheet.Count; i++)
        {
            GeneratedContentRow row = sheet.Rows[i];
            string where = RowContext(context, row, i);

            string loadoutId = RequireId(row, "LoadoutId", where);
            SkillSlot slot = ParseSkillSlot(RequireText(row, "Slot", where), string.Concat(where, " 的 Slot"));
            int skillId = row.Int("SkillId", where);
            float cooldown = row.Float("CooldownSeconds", where);
            float mana = row.Float("ManaCost", where);
            string kind = ParseSkillKind(RequireText(row, "Kind", where), string.Concat(where, " 的 Kind"));
            string weaponId = row.Text("WeaponId");
            string projectileId = row.Text("ProjectileId");

            // ① 占位技能包（= 逐槽 DataSkill，保证「冷却/资源门控」这条能力在工厂接上之前也成立）。
            RegisterLoadoutRow(loadoutId, slot, skillId, cooldown, mana);

            // ② 数据行（宿主 ISkillFactory 的输入）：Kind/WeaponId/ProjectileId 的**唯一载体**。
            var spec = new CharacterSkillSpec(skillId, kind, weaponId, projectileId, cooldown, mana,
                CharacterSkillSpecs.ToSlotNumber(slot));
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
        });
        RegisterPack("player_growth_demo", StatLayer.Growth, new (StatId, float)[]
        {
            (StatId.HpMax, 10f), (StatId.Strength, 1f),
        });

        RegisterPack("goblin_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 40f), (StatId.HpMax, 40f), (StatId.Mana, 0f), (StatId.ManaMax, 0f),
            (StatId.Armor, 2f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 3.4f),
            (StatId.Strength, 3f), (StatId.Dexterity, 3f), (StatId.Luck, 1f), (StatId.HurtInvulnTime, 0.2f),
            // AI 感知三件（t4）：看得多远 / 反应多慢 / 记住多久。近战哥布林视野短、反应快 = 冲上来就砍。
            (StatId.AimRange, 6f), (StatId.AiReactionTime, 0.25f),
            (StatId.AiTargetMemory, 0.3f), (StatId.AiAimHeight, 0.6f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
        });

        RegisterPack("goblin_archer_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 32f), (StatId.HpMax, 32f), (StatId.Mana, 20f), (StatId.ManaMax, 20f),
            (StatId.Armor, 1f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 3.0f),
            (StatId.Strength, 2f), (StatId.Dexterity, 5f), (StatId.Luck, 1f), (StatId.HurtInvulnTime, 0.2f),
            // 弓手：视野远（14 = 和 bow_goblin 武器行的射程对齐）、反应稍慢、记得更久（放手对射）。
            (StatId.AimRange, 14f), (StatId.AiReactionTime, 0.5f),
            (StatId.AiTargetMemory, 0.6f), (StatId.AiAimHeight, 0.6f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
        });

        RegisterPack("ogre_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 300f), (StatId.HpMax, 300f), (StatId.Mana, 0f), (StatId.ManaMax, 0f),
            (StatId.Armor, 25f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.2f),
            (StatId.Strength, 18f), (StatId.Dexterity, 2f), (StatId.Luck, 0f), (StatId.HurtInvulnTime, 0.3f),
            // 食人魔：看得近（和 maul_ogre 的 2.2 米近战距离同量级）、反应最慢、瞄准点高。
            (StatId.AimRange, 3.5f), (StatId.AiReactionTime, 0.7f),
            (StatId.AiTargetMemory, 0.4f), (StatId.AiAimHeight, 1.4f), (StatId.HitFlashDuration, 0.1f), (StatId.KnockbackResist, 0.75f),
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
        });

        // ── 怪物/旧角色的技能包（v1 遗留：只有槽位 + 技能 id + 冷却/消耗，没有 Kind）──
        //    数据层的 SkillRows 会把它们补成 Kind = data，让宿主工厂有统一输入。
        RegisterLoadout("player_kit", new (SkillSlot, int, float, float)[]
        {
            (SkillSlot.Dash, 1001, 1.2f, 8f),
            (SkillSlot.PrimaryAttack, 1101, 0.15f, 0f),
            (SkillSlot.WeaponSwap, 1201, 0f, 0f),
            (SkillSlot.Signature, 1301, 6f, 25f),
            (SkillSlot.Interact, 1401, 0f, 0f),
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
            (SkillSlot.WeaponSwap, 1201, 0f, 0f),
            (SkillSlot.Signature, 1303, 8f, 40f),
            (SkillSlot.Interact, 1401, 0f, 0f),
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
        // ── 4 个变体的 Base 数值包（五层里的 Base 层 = 绝对值）+ 1 个共用成长包 ──
        RegisterPack("test_hero_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 120f), (StatId.HpMax, 120f),
            (StatId.Mana, 80f), (StatId.ManaMax, 80f), (StatId.ManaRegenPerSec, 4f),
            (StatId.Stamina, 100f), (StatId.StaminaMax, 100f), (StatId.StaminaRegenPerSec, 12f),
            (StatId.Armor, 6f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 5.2f),
            (StatId.MoveAccelTime, 0.12f), (StatId.TurnResponseTime, 0.10f), (StatId.AimRange, 18f),
            (StatId.Strength, 5f), (StatId.Dexterity, 6f), (StatId.Luck, 3f),
            (StatId.CritChance, 0.05f), (StatId.CritMultiplier, 1.75f), (StatId.HurtInvulnTime, 0.6f),
            (StatId.DashSpeedMul, 2.2f), (StatId.DashDuration, 0.18f), (StatId.HitFlashDuration, 0.15f), (StatId.KnockbackResist, 0.35f),
        });
        RegisterPack("test_hero_growth", StatLayer.Growth, new (StatId, float)[]
        {
            (StatId.HpMax, 10f), (StatId.Strength, 1f),
        });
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
        });

        // ── 新增怪物：两种史莱姆（把怪物补齐到 5 种） ──
        // 分裂史莱姆：血薄、慢、零甲，靠数量压制
        RegisterPack("slime_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 30f), (StatId.HpMax, 30f),
            (StatId.Mana, 0f), (StatId.ManaMax, 0f),
            (StatId.Armor, 0f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.6f),
            (StatId.Strength, 2f), (StatId.Dexterity, 2f), (StatId.Luck, 1f),
            (StatId.HurtInvulnTime, 0.15f),
            // AI 感知三件（t4）：史莱姆吐得远但反应慢（"黏糊糊地反应过来"）。
            (StatId.AimRange, 10f), (StatId.AiReactionTime, 0.6f),
            (StatId.AiTargetMemory, 0.5f), (StatId.AiAimHeight, 0.4f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.1f),
        });
        // 爆炸史莱姆：血稍厚、更慢，死亡爆散
        RegisterPack("slime_bomb_base", StatLayer.Base, new (StatId, float)[]
        {
            (StatId.Hp, 55f), (StatId.HpMax, 55f),
            (StatId.Mana, 0f), (StatId.ManaMax, 0f),
            (StatId.Armor, 4f), (StatId.ArmorK, 100f), (StatId.MoveSpeed, 2.2f),
            (StatId.Strength, 6f), (StatId.Dexterity, 1f), (StatId.Luck, 0f),
            (StatId.HurtInvulnTime, 0.2f),
            // 炸弹史莱姆：扔得近、反应最快（"憋好了就扔"）。
            (StatId.AimRange, 8f), (StatId.AiReactionTime, 0.35f),
            (StatId.AiTargetMemory, 0.5f), (StatId.AiAimHeight, 0.4f), (StatId.HitFlashDuration, 0.05f), (StatId.KnockbackResist, 0.15f),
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

        // ── 外观包 ──
        Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_default", string.Empty, 1.00f, 1, 0, "#4FA3D9"));
        Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_tank", string.Empty, 1.25f, 2, 1, "#D97A3F"));
        Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_agile", string.Empty, 0.90f, 3, 2, "#5DD97A"));
        Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_lucky", string.Empty, 1.00f, 4, 3, "#D9C64F"));
        Assemblies.RegisterVisualPack(new CharacterVisualPack("hero_elemental", string.Empty, 1.00f, 6, 6, "#9B6FD9"));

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

        // ── 4 个变体行（= Excel Characters 表 4 行 + VariantAssembly 表 4 行）──
        // 每个变体各自一行；差异全部在这 4 行里的数据，系统代码 0 行。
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
            modules: row.Modules));
    }

    private void RegisterPack(string packId, StatLayer layer, (StatId Stat, float Value)[] entries)
    {
        var items = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<StatId, float>>(entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            items.Add(new System.Collections.Generic.KeyValuePair<StatId, float>(entries[i].Stat, entries[i].Value));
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
        int signatureSkillId, float signatureCooldown, float signatureMana)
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
            new CharacterSkillSpec(1201, CharacterSkillSpec.KindData, string.Empty, "skill_1201",
                0f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.WeaponSwap)),
            new CharacterSkillSpec(signatureSkillId, CharacterSkillSpec.KindData,
                string.Empty, string.Concat("skill_", signatureSkillId.ToString()),
                signatureCooldown, signatureMana, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Signature)),
            new CharacterSkillSpec(1401, CharacterSkillSpec.KindData, string.Empty, "skill_1401",
                0f, 0f, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Interact)),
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
        Assemblies.RegisterWeapon(legacyPistol);
        Assemblies.RegisterWeapon(chosenOrb);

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

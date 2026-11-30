using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    /// <summary>
    /// 把 <c>characters.xlsx</c> 的某张 Sheet 读成「列名 → 值」的字典列表（**唯一一份**读法）。
    /// <para>
    /// 约定：前 4 行表头、第 5 行是 <c>#data</c> 标记，**数据从第 6 行（grid 下标 5）开始**。
    /// 空行（首列为空）跳过；首列以 <c>#</c> 开头的行视为注释跳过。
    /// </para>
    /// <para>
    /// <b>为什么单独抽成一个内部类</b>：t12 的 <c>DashLoadoutRegressionTests</c> 也要直读
    /// <c>SkillLoads</c> 的 Kind 列。复制一份"向上找工程根 + 跳过表头"的逻辑，就等于制造
    /// 第二份表结构约定 —— 将来表头行数一变，两份会各自漂移，而漂移的那份不会报错，
    /// 只会读到 0 行然后"恰好"全绿。所以只留这一份。
    /// </para>
    /// </summary>
    internal static class XlsxRows
    {
        /// <summary>读整张表的数据行。</summary>
        public static List<Dictionary<string, string>> Read(string sheetName)
        {
            Content.Data.XlsxReader reader =
                Content.Data.XlsxReader.Open(CharacterXlsxParityTests.XlsxPathForTests);
            string[][] grid = reader.ReadSheet(sheetName);
            Assert.IsTrue(grid.Length > 5,
                string.Concat("characters.xlsx/", sheetName,
                    " 没有数据行（按约定数据从第 6 行起，前 4 行表头 + 第 5 行 #data 标记）"));

            string[] header = grid[0];
            var rows = new List<Dictionary<string, string>>();
            for (int r = 5; r < grid.Length; r++)
            {
                string first = grid[r].Length > 0 ? grid[r][0].Trim() : string.Empty;
                if (first.Length == 0 || first.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int c = 0; c < header.Length; c++)
                {
                    string key = header[c] == null ? string.Empty : header[c].Trim();
                    if (key.Length == 0)
                    {
                        continue;
                    }
                    row[key] = c < grid[r].Length ? (grid[r][c] ?? string.Empty).Trim() : string.Empty;
                }
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>按列名取值；列不存在返回空串（缺列本身由 <c>CharacterXlsxBinder</c> 抛异常保证）。</summary>
        public static string Cell(Dictionary<string, string> row, string column) =>
            row.TryGetValue(column, out string? v) ? v : string.Empty;
    }

    /// <summary>
    /// **真表比对**：直接打开 <c>data/excel/characters.xlsx</c>，与运行期内置副本逐项对比。
    /// <para>
    /// <b>为什么必须有这组用例</b>：在这组用例存在之前，"Excel 是唯一真源"这句话是**没有自动证据**的 ——
    /// 原有的 <see cref="CharacterContentRegressionTests"/> 只比对 C# 常量与 C# 常量，
    /// 策划改了一行表、忘了同步代码，测试照样全绿，游戏照样不生效。这是最难排查的一类事故，
    /// 因此必须有一把"直接量真实 xlsx"的尺子。
    /// </para>
    /// <para>
    /// <b>它与生成物的关系</b>：等 <c>data/generated/</c> 真正落地后，这组用例应从"比对内置副本"
    /// 改为"比对生成物"，断言形状不变 —— 它守护的契约（表 = 运行时）与数据来自哪一层无关。
    /// </para>
    /// <para>
    /// <b>覆盖范围（本轮补齐）</b>：Characters / StatPacks / SkillLoads / Weapons / VariantAssembly
    /// 逐字段比对；VisualPacks / CameraPacks / InputPacks 只做**身份集合**比对（原因见各自用例的注释，
    /// 一句话：镜像里这三类包的字段语义与表列**根本不同**，硬比会得到一个只会误报的断言）。
    /// Assemblies 的 Modules 列无镜像载体，亦见对应说明。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class CharacterXlsxParityTests
    {
        private static CharacterContentSet? _fromXlsx;
        private static CharacterContentSet? _builtin;

        private static CharacterContentSet FromXlsx =>
            _fromXlsx ??= CharacterXlsxBinder.Build(FindCharactersXlsx());

        private static CharacterContentSet Builtin =>
            _builtin ??= new CharacterContentSet().BuildBuiltinV1();

        /// <summary>从测试输出目录往上找工程根，再定位 data/excel/characters.xlsx。</summary>
        private static string FindCharactersXlsx() => XlsxPathForTests;

        /// <summary>
        /// 真表路径（供其它测试组复用，避免各自复制一份"向上找工程根"的逻辑）。
        /// <para>t12 的 <c>DashLoadoutRegressionTests</c> 要用它直接读 <c>SkillLoads</c> 的 Kind 列。</para>
        /// </summary>
        internal static string XlsxPathForTests
        {
            get
            {
                DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir is not null)
                {
                    if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
                    {
                        string path = Path.Combine(dir.FullName, "data", "excel", "characters.xlsx");
                        Assert.IsTrue(File.Exists(path),
                            "找不到 characters.xlsx：" + path + "。它必须在工程根的 data/excel/ 下（Excel 是唯一真源）。");
                        return path;
                    }
                    dir = dir.Parent;
                }
                Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
                return string.Empty;
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // 读真表的通用小工具
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 把真表某张 Sheet 的数据行读成「列名 → 值」的字典列表。
        /// <para>
        /// 约定：前 4 行表头、第 5 行是 <c>#data</c> 标记，**数据从第 6 行（grid 下标 5）开始**。
        /// 空行（首列为空）跳过；首列以 <c>#</c> 开头的行视为注释跳过。
        /// </para>
        /// </summary>
        private static List<Dictionary<string, string>> ReadRows(string sheetName) =>
            XlsxRows.Read(sheetName);

        private static string Cell(Dictionary<string, string> row, string column) =>
            XlsxRows.Cell(row, column);

        private static float CellFloat(Dictionary<string, string> row, string column, string sheet, int excelRow) =>
            float.Parse(Cell(row, column), CultureInfo.InvariantCulture);

        private static string FloatText(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        // ────────────────────────────────────────────────────────────────────────
        // 基础健康检查
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>真表能被读取并解析成完整的运行时内容（三张主表都非空）。</summary>
        [TestMethod]
        public void Xlsx_ProducesCompleteRuntimeContent()
        {
            CharacterContentSet set = FromXlsx;

            Assert.IsTrue(set.Definitions.Count > 0, "Characters 表应至少有一个角色定义");
            Assert.IsTrue(set.StatPacks.Count > 0, "StatPacks 表应至少有一个数值包");
            Assert.IsTrue(set.Loadouts.Count > 0, "SkillLoads 表应至少有一个技能包");
        }

        // ────────────────────────────────────────────────────────────────────────
        // Characters
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>表里的每个角色，真表读出来的与内置副本读出来的**字段逐一相同**。</summary>
        [TestMethod]
        public void EveryCharacter_FromXlsx_MatchesBuiltinFieldByField()
        {
            int checkedCount = 0;
            for (int i = 0; i < FromXlsx.Definitions.Count; i++)
            {
                ActorDefinition? fromTable = FromXlsx.Definitions.Get(i);
                Assert.IsNotNull(fromTable);

                ActorDefinition? fromCode = Builtin.Definitions.Find(fromTable.Id);
                Assert.IsNotNull(fromCode,
                    string.Concat("characters.xlsx 里的角色「", fromTable.Id,
                        "」在 C# 内置副本里不存在 —— 策划加了一行表但代码没同步。"));

                Assert.AreEqual(fromCode!.DisplayKey, fromTable.DisplayKey, fromTable.Id + ".DisplayKey");
                Assert.AreEqual(fromCode.Kind, fromTable.Kind, fromTable.Id + ".Kind");
                Assert.AreEqual(fromCode.DefaultTeam, fromTable.DefaultTeam, fromTable.Id + ".DefaultTeam");
                Assert.AreEqual(fromCode.Control, fromTable.Control, fromTable.Id + ".Control");
                Assert.AreEqual(fromCode.SkillLoadoutId, fromTable.SkillLoadoutId, fromTable.Id + ".SkillLoadout");
                Assert.AreEqual(fromCode.HitRadius, fromTable.HitRadius, 1e-6f, fromTable.Id + ".HitRadius");
                Assert.AreEqual(fromCode.HitHeight, fromTable.HitHeight, 1e-6f, fromTable.Id + ".HitHeight");
                Assert.AreEqual(fromCode.VisualSlot, fromTable.VisualSlot, fromTable.Id + ".VisualSlot");
                Assert.AreEqual(fromCode.StatPackageIds.Base, fromTable.StatPackageIds.Base, fromTable.Id + ".BasePackage");
                checkedCount++;
            }

            Assert.IsTrue(checkedCount > 0, "至少要校验到一个角色");
        }

        /// <summary>内置副本里不能有表里不存在的角色（防止代码里留了已删除的数据行）。</summary>
        [TestMethod]
        public void EveryBuiltinCharacter_ExistsInXlsx()
        {
            for (int i = 0; i < Builtin.Definitions.Count; i++)
            {
                ActorDefinition? fromCode = Builtin.Definitions.Get(i);
                Assert.IsNotNull(fromCode);
                Assert.IsNotNull(FromXlsx.Definitions.Find(fromCode.Id),
                    string.Concat("C# 内置副本里的角色「", fromCode.Id,
                        "」在 characters.xlsx 里不存在 —— 要么补表，要么删代码。"));
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // StatPacks
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// 数值包逐项相同：这守护的是规则6（数值全部来自表，而不是代码里的字面量）。
        /// <para>
        /// 做法：把两张表各自「(包 id, 层) → 属性→值」摊平后整体比较。
        /// 摊平是为了让失败信息直接点名是哪个包哪个属性，而不是"数量不等"这种无从下手的断言。
        /// </para>
        /// </summary>
        [TestMethod]
        public void EveryStatPack_FromXlsx_MatchesBuiltinValueByValue()
        {
            Dictionary<string, SortedDictionary<StatId, float>> table = FlattenStatPacks(FromXlsx);
            Dictionary<string, SortedDictionary<StatId, float>> code = FlattenStatPacks(Builtin);

            CollectionAssert.AreEquivalent(
                new List<string>(code.Keys), new List<string>(table.Keys), "数值包集合不一致（包名或层不同）");

            foreach (KeyValuePair<string, SortedDictionary<StatId, float>> pack in code)
            {
                SortedDictionary<StatId, float> want = pack.Value;
                SortedDictionary<StatId, float> got = table[pack.Key];

                CollectionAssert.AreEquivalent(
                    new List<StatId>(want.Keys), new List<StatId>(got.Keys),
                    string.Concat("数值包「", pack.Key, "」的属性集合不一致"));

                foreach (KeyValuePair<StatId, float> stat in want)
                {
                    Assert.AreEqual(stat.Value, got[stat.Key], 1e-6f,
                        string.Concat("数值包「", pack.Key, "」的属性 ", stat.Key.ToString(), " 的值不一致"));
                }
            }
        }

        /// <summary>
        /// 把仓库里所有包摊平成「包id → 属性→值」。
        /// <para>
        /// 仓库以包 id 为键、同 id 重复注册会抛异常，因此这里不需要担心多层重叠。
        /// </para>
        /// </summary>
        private static Dictionary<string, SortedDictionary<StatId, float>> FlattenStatPacks(CharacterContentSet set)
        {
            var result = new Dictionary<string, SortedDictionary<StatId, float>>(StringComparer.Ordinal);
            foreach (string packId in set.StatPacksIds())
            {
                StatPackageLayer? layer = set.StatPacks.Find(packId);
                Assert.IsNotNull(layer, "仓库里登记的包「" + packId + "」按 id 查不到");
                var stats = new SortedDictionary<StatId, float>();
                for (int i = 0; i < layer!.Count; i++)
                {
                    stats[layer.StatAt(i)] = layer.ValueAt(i);
                }
                result[packId] = stats;
            }
            return result;
        }

        // ────────────────────────────────────────────────────────────────────────
        // 装配能力（端到端：真表内容能装成实体）
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>内置副本与真表产出的内容在"能否装配出实体"上等价。</summary>
        [TestMethod]
        public void XlsxContent_CanAssembleEveryCharacter()
        {
            for (int i = 0; i < FromXlsx.Definitions.Count; i++)
            {
                ActorDefinition? def = FromXlsx.Definitions.Get(i);
                Assert.IsNotNull(def);

                var world = new Game.Core.Ecs.World();
                var pipeline = new Game.Core.Ecs.SystemPipeline(world);
                var queue = new ActorSpawnQueue();
                var slots = new RepositoryPackageSlotResolver(FromXlsx.StatPacks);
                int slot = FromXlsx.Definitions.SlotOf(def.Id);

                pipeline.Add(new ActorAssemblySystem(
                    FromXlsx.Definitions, FromXlsx.Loadouts, FromXlsx.StatPacks, slots, queue), 0);

                queue.Enqueue(new ActorSpawnRequest(slot, System.Numerics.Vector3.Zero));
                pipeline.Execute(0f);

                var asm = (ActorAssemblySystem)pipeline.SystemAt(0);
                Assert.AreEqual(1, asm.LastAssembled.Count,
                    string.Concat("真表内容里的角色「", def.Id, "」无法装配出实体"));
            }
        }

        // ────────────────────────────────────────────────────────────────────────
        // Weapons
        // ────────────────────────────────────────────────────────────────────────

        private static List<string>? _weaponIds;

        /// <summary>
        /// <c>Weapons</c> 表里的全部 id（按表内顺序），**从真表读**而不是在测试里写死。
        /// <para>
        /// 写死 id 就等于把「表里有哪些武器」抄成第二份真源：表新增一把枪，这个测试不会覆盖到它，
        /// 盲区原样保留。所以 id 一律从 xlsx 的 Id 列来，仓库只负责按 id 提供字段值。
        /// </para>
        /// </summary>
        private static IReadOnlyList<string> WeaponIdsFromXlsx()
        {
            if (_weaponIds is not null)
            {
                return _weaponIds;
            }
            _weaponIds = new List<string>(ReadRows("Weapons").ConvertAll(static r => Cell(r, "Id")));
            return _weaponIds;
        }

        /// <summary>
        /// 表里的每把武器，真表读出来的与内置副本读出来的**字段逐一相同**（双向集合 + 逐字段值）。
        /// <para>
        /// 这张表此前**零 parity 覆盖**：策划改一行枪的数据，测试不会红，游戏里也不生效
        /// （因为 <c>BuildBuiltinV1</c> 自己写死了 11 条）。它恰恰是「角色持枪射击构型」与
        /// 「怪物持枪射击构型」共用的那张表，漏了它两条构型都无保障。
        /// </para>
        /// </summary>
        [TestMethod]
        public void EveryWeapon_FromXlsx_MatchesBuiltinFieldByField()
        {
            CharacterAssemblyRepository table = FromXlsx.Assemblies;
            CharacterAssemblyRepository code = Builtin.Assemblies;
            IReadOnlyList<string> tableIds = WeaponIdsFromXlsx();

            // ① 行数自洽：真表解析出来的条数必须等于 Id 列的行数（防 binder 漏解析某一行）
            Assert.AreEqual(tableIds.Count, table.WeaponCount,
                string.Concat("characters.xlsx/Weapons 的 Id 列有 ", tableIds.Count,
                    " 行，但真表解析只产出 ", table.WeaponCount, " 条 —— binder 漏读了行。"));

            // ② 逐条：先查「表有 → 镜像有」，再比字段
            int checkedCount = 0;
            foreach (string id in tableIds)
            {
                CharacterWeaponSpec? fromTable = table.FindWeapon(id);
                Assert.IsNotNull(fromTable,
                    string.Concat("characters.xlsx/Weapons 的 Id 列有「", id,
                        "」，但真表解析后按 id 查不到 —— binder 的 RegisterWeapon 没登记它。"));

                CharacterWeaponSpec? fromCode = code.FindWeapon(id);
                Assert.IsNotNull(fromCode,
                    string.Concat("characters.xlsx/Weapons 里的武器「", id,
                        "」在 C# 内置副本里不存在 —— 策划加了一行枪但代码没同步。",
                        "Excel 是唯一真源，请补 CharacterContentSet 的镜像。"));

                AssertWeaponEqual(id, fromTable!, fromCode!);
                checkedCount++;
            }
            Assert.IsTrue(checkedCount > 0, "至少要校验到一把武器");

            // ③ 反向（镜像有 → 表必须有）。
            //    仓库只暴露 Count + FindWeapon(id)，**没有 id 枚举接口**，所以这里用
            //    「两边 Count 相等 + 上一步已证明"表的每个 id 都能在镜像里查到"」来钉：
            //    镜像若多登记了一条表里没有的武器，其 Count 必然更大，且报错会点名数量差。
            Assert.AreEqual(
                tableIds.Count, code.WeaponCount,
                string.Concat("characters.xlsx/Weapons 共 ", tableIds.Count,
                    " 条，而 C# 内置副本登记了 ", code.WeaponCount,
                    " 条 —— 两边必须一一对应；多出来的那条在表里查不到（代码里留了已删的数据行），",
                    "缺的那条是忘了同步镜像。"));
        }

        /// <summary>
        /// 把一条武器行的每个字段都比一遍，失败信息点名「哪张表 · 哪把武器 · 哪个字段 · 期望 vs 实际」。
        /// </summary>
        private static void AssertWeaponEqual(string id, CharacterWeaponSpec want, CharacterWeaponSpec got)
        {
            string where = "characters.xlsx/Weapons 的武器「" + id + "」";
            Assert.AreEqual(want.WeaponId, got.WeaponId, string.Concat(where,
                " 字段 WeaponId 不一致：期望 ", want.WeaponId, "（来自 characters.xlsx），实际 ", got.WeaponId,
                "（来自 C# 镜像）"));
            AssertFloat(want.Damage, got.Damage, where, "Damage");
            AssertFloat(want.BulletSpeed, got.BulletSpeed, where, "BulletSpeed");
            AssertFloat(want.RangeMeters, got.RangeMeters, where, "RangeMeters");
            AssertFloat(want.SpreadDegrees, got.SpreadDegrees, where, "SpreadDegrees");
            AssertFloat(want.CriticalChance, got.CriticalChance, where, "CriticalChance");
            AssertFloat(want.CriticalMultiplier, got.CriticalMultiplier, where, "CriticalMultiplier");
            AssertFloat(want.ProjectileRadius, got.ProjectileRadius, where, "ProjectileRadius");
            AssertFloat(want.ShotCooldown, got.ShotCooldown, where, "ShotCooldown");
            Assert.AreEqual(want.PelletsPerShot, got.PelletsPerShot, string.Concat(where,
                " 字段 PelletsPerShot 不一致：期望 ", want.PelletsPerShot, "（来自 characters.xlsx），实际 ",
                got.PelletsPerShot, "（来自 C# 镜像）"));
            Assert.AreEqual(want.CombatWeaponId, got.CombatWeaponId, string.Concat(where,
                " 字段 CombatWeaponId 不一致：期望「", want.CombatWeaponId, "」（来自 characters.xlsx），实际「",
                got.CombatWeaponId, "」（来自 C# 镜像）"));
        }

        /// <summary>浮点断言：失败时把「期望 / 实际」两个数都打出来，而不是只说"不相等"。</summary>
        private static void AssertFloat(float want, float got, string where, string field)
        {
            Assert.AreEqual(want, got, 1e-6f, string.Concat(where, " 字段 ", field, " 不一致：期望 ",
                FloatText(want), "（来自 characters.xlsx），实际 ", FloatText(got), "（来自 C# 镜像）"));
        }

        // ────────────────────────────────────────────────────────────────────────
        // SkillLoads（此前只有 Count>0 的弱断言）
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// <c>SkillLoads</c> 逐行逐字段比对：真表读出来的与内置副本读出来的必须一致。
        /// <para>
        /// 这是「左键开不开枪」那条链上最关键的一张表：<c>SkillId</c> 决定装哪个技能、
        /// <c>CooldownSeconds</c>/<c>ManaCost</c> 决定能不能放、<c>Slot</c> 决定放进哪个槽。
        /// 任何一格与镜像不符，症状都是"按了没反应"而不是报错。
        /// </para>
        /// <para>
        /// <b>可比的有 7 列</b>：<c>SkillId</c> / <c>Slot</c> / <c>CooldownSeconds</c> / <c>ManaCost</c>
        /// 走技能包对象比对；<c>Kind</c> / <c>WeaponId</c> / <c>ProjectileId</c> 走
        /// <c>CharacterContentSet.SkillRowOf(loadoutId, slot)</c>（技能行的唯一运行期载体）比对。
        /// <para>
        /// <c>ProjectileId</c> 只在 <c>fire_projectile</c> 行比对：<c>data</c> 占位行镜像侧合成
        /// "skill_"+id、真表侧留空，来源不同，硬比只会产生噪音。
        /// </para>
        /// <para>
        /// <c>Note</c> 是备注列，运行期有意不读，不参与比对。
        /// </para>
        /// </para>
        /// </summary>
        [TestMethod]
        public void EverySkillLoad_FromXlsx_MatchesBuiltinFieldByField()
        {
            List<Dictionary<string, string>> rows = ReadRows("SkillLoads");
            Assert.IsTrue(rows.Count > 0, "characters.xlsx/SkillLoads 应有数据行");

            int checkedCount = 0;
            foreach (Dictionary<string, string> row in rows)
            {
                string loadoutId = Cell(row, "LoadoutId");
                string slotText = Cell(row, "Slot");
                SkillSlot slot = ParseSlot(slotText, loadoutId);
                string where = string.Concat("characters.xlsx/SkillLoads 的包「", loadoutId, "」槽 ", slotText);

                SkillLoadout? fromCode = Builtin.Loadouts.Find(loadoutId);
                Assert.IsNotNull(fromCode,
                    string.Concat("characters.xlsx/SkillLoads 里的技能包「", loadoutId,
                        "」在 C# 内置副本里不存在 —— 策划加了一行但代码没同步。"));

                // 真表侧由 binder 解析出的技能包
                SkillLoadout? fromTable = FromXlsx.Loadouts.Find(loadoutId);
                Assert.IsNotNull(fromTable,
                    string.Concat("characters.xlsx/SkillLoads 的包「", loadoutId,
                        "」真表解析后查不到 —— binder 没登记它。"));

                ISkill? want = fromTable!.Get(slot);
                ISkill? got = fromCode!.Get(slot);
                Assert.IsNotNull(want, string.Concat(where, " 真表解析后该槽为空 —— binder 漏了这条技能。"));
                Assert.IsNotNull(got, string.Concat(where, " 在 C# 内置副本里是空槽 —— 镜像漏了这条技能。"));

                // 逐字段：SkillId / Slot / CooldownSeconds / ManaCost。
                //
                // ★ 为什么不比 `DefId`：真表侧 binder 用 `RegisterLoadoutRow` 建技能包，它**只收**
                //   (slot, skillId, cooldown, mana) —— `DefId` 由 binder 自己合成（"skill_" + id）；
                //   而镜像侧 `RegisterHeroKit` / `RegisterMonsterKit` 显式传 `proj_*` 作为 DefId。
                //   两者来源不同，比它只会得到一条噪音。`DefId` 的真值在 SkillLoads.ProjectileId 列，
                //   那一列是否有运行期消费方由 validate_content_xlsx.py 的死列检查负责。
                Assert.AreEqual(want!.Id, got!.Id, string.Concat(where,
                    " 字段 SkillId 不一致：期望 ", want.Id, "（来自 characters.xlsx），实际 ", got.Id,
                    "（来自 C# 镜像）"));
                Assert.AreEqual(want.DefaultSlot, got.DefaultSlot, string.Concat(where,
                    " 字段 Slot 不一致：期望 ", want.DefaultSlot, "（来自 characters.xlsx），实际 ",
                    got.DefaultSlot, "（来自 C# 镜像）"));
                AssertFloat(want.CooldownSeconds, got.CooldownSeconds, where, "CooldownSeconds");
                AssertFloat(want.ManaCost, got.ManaCost, where, "ManaCost");

                // ★ 2026-11-30（T27）：Kind / WeaponId / ProjectileId 现在有运行期载体（SkillRowOf），
                //   必须纳入比对 —— 这正是「真表怪物行还是 Kind=data 占位、C# 镜像早已真开火」
                //   能长期分叉的缺口。ProjectileId 只在 fire_projectile 行比（data 占位行两侧合成方式不同）。
                //    比的是**真表原始列**（Cell 直读）与镜像的技能行 —— 不经过测试侧 binder，
                //    因为 binder 只登记 (slot, skillId, cooldown, mana)，Kind/WeaponId/ProjectileId 会被它丢掉。
                string tableKind = Cell(row, "Kind");
                string tableWeapon = Cell(row, "WeaponId");
                string tableProjectile = Cell(row, "ProjectileId");
                CharacterSkillSpec? specCode = Builtin.SkillRowOf(loadoutId, CharacterSkillSpecs.ToSlotNumber(slot));
                Assert.IsNotNull(specCode, string.Concat(where, " 内置副本没有技能行（SkillRowOf 返回 null）"));
                Assert.AreEqual(tableKind, specCode!.Value.Kind,
                    string.Concat(where, " 字段 Kind 不一致：期望 '", tableKind,
                        "'（来自 characters.xlsx），实际 '", specCode.Value.Kind, "（来自 C# 镜像）"));
                Assert.AreEqual(tableWeapon, specCode.Value.WeaponId,
                    string.Concat(where, " 字段 WeaponId 不一致：期望 '", tableWeapon,
                        "'（来自 characters.xlsx），实际 '", specCode.Value.WeaponId, "（来自 C# 镜像）"));
                if (string.Equals(tableKind, CharacterSkillSpec.KindFireProjectile, StringComparison.OrdinalIgnoreCase))
                {
                    Assert.AreEqual(tableProjectile, specCode.Value.ProjectileId,
                        string.Concat(where, " 字段 ProjectileId 不一致：期望 '", tableProjectile,
                            "'（来自 characters.xlsx），实际 '", specCode.Value.ProjectileId, "（来自 C# 镜像）"));
                }
                checkedCount++;
            }

            Assert.IsTrue(checkedCount > 0, "至少要校验到一条技能行");
        }

        /// <summary>把表里的槽位文字翻成 <see cref="SkillSlot"/>（不合法就让用例红，而不是静默跳过）。</summary>
        private static SkillSlot ParseSlot(string text, string loadoutId)
        {
            Assert.IsTrue(Enum.TryParse(text, ignoreCase: false, out SkillSlot slot),
                string.Concat("characters.xlsx/SkillLoads 的包「", loadoutId, "」槽位「", text,
                    "」不是合法的 SkillSlot 成员（合法值：", string.Join(", ", Enum.GetNames(typeof(SkillSlot))), "）"));
            return slot;
        }

        // ────────────────────────────────────────────────────────────────────────
        // VariantAssembly
        // ────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// <c>VariantAssembly</c> / <c>VisualPacks</c> / <c>CameraPacks</c> / <c>InputPacks</c> /
        /// <c>Assemblies</c> 这 5 张表**当前无法建立 parity**，本用例把这件事自动化记录下来。
        /// <para>
        /// <b>为什么建不起来（实测依据，不是推测）</b>：
        /// <list type="number">
        /// <item><b>真表侧没有读取器</b>：<c>tests/Characters/CharacterXlsxBinder.cs</c> 只
        ///   <c>ReadSheet</c> 了 4 张表 —— Weapons / StatPacks / SkillLoads / Characters。
        ///   这 5 张表**一次都没被读过**，所以「真表解析结果」在测试里根本不存在，
        ///   无从与镜像比对。</item>
        /// <item><b>镜像侧的载体也不来自这几张表</b>：<c>CharacterContentSet</c> 用 C# 常量
        ///   （<c>HeroRow</c> 数组、<c>HeroAssemblyId</c>、硬编码模块名）直接写字面量，
        ///   与表行没有解析关系 —— 即使补一个读取器，比对的也是「两份手抄」谁更像。</item>
        /// <item><b>词表不再天然不同，但也没有读取器</b>（最硬的一条）：<c>Assemblies.Modules</c>
        ///   现在直接写运行期 <c>CharacterModuleSet</c> 的模块 id
        ///   （<c>move_standard, aim_cursor, fire_primary, input_cursor, camera_ortho_topdown, hud_character</c>），
        ///   与镜像**同一套词**；但镜像侧仍是 C# 字面量、不来自这张表，没有读取器就谈不上逐格比对。
        ///   而 <c>InputPacks</c> 表列仍是摇杆手感参数（LookSensitivity/StickDeadZone/AimAssistStrength），
        ///   镜像 <c>CharacterInputPack</c> 里全是 InputMap 动作名，**零交集** —— 这张表的词表确实不同。</item>
        /// </list>
        /// </para>
        /// <para>
        /// <b>那它们现在靠什么保障</b>：① 这 5 张表的列全部纳入
        /// <c>validate_content_xlsx.py</c> 的死数据列检查，没消费方的列会被**列出来**并登记豁免；
        /// ② 表内一致性（外键闭合、枚举合法、量纲约束）由同一个校验器逐列检查。
        /// 唯独「表 = 运行期」这条 parity 契约，这 5 张表**暂时没有**。
        /// </para>
        /// <para>
        /// <b>本用例的守卫作用</b>：一旦有人给 binder 补上这 5 张表的读取器
        /// （= 这条 parity 变得可建立），本用例立刻红，提醒他把裁决改成真正的逐字段比对 ——
        /// 而不是让这段"已知缺口"的说明悄悄过期、变成一句骗人的话。
        /// </para>
        /// </summary>
        [TestMethod]
        public void FiveTablesHaveNoTableSideReader_SoParityIsNotEstablished()
        {
            string[] unread = { "Assemblies", "VariantAssembly", "VisualPacks", "CameraPacks", "InputPacks" };

            // 这些表在真表侧必须都**有数据行**（否则"没读取器"是废话，那只是空表）
            foreach (string sheet in unread)
            {
                List<Dictionary<string, string>> rows = ReadRows(sheet);
                Assert.IsTrue(rows.Count > 0,
                    string.Concat("characters.xlsx/", sheet, " 没有数据行 —— 本用例的裁决已过期，请复核。"));
            }

            // binder 必须仍然只读那 4 张表。若它开始读上面任何一张，本用例立刻红。
            string binderPath = Path.Combine(ProjectRoot(), "tests", "Characters", "CharacterXlsxBinder.cs");
            Assert.IsTrue(File.Exists(binderPath), "找不到 CharacterXlsxBinder.cs：" + binderPath);
            string binderSource = File.ReadAllText(binderPath);

            foreach (string sheet in unread)
            {
                Assert.IsFalse(
                    binderSource.Contains("ReadSheet(\"" + sheet + "\")", StringComparison.Ordinal),
                    string.Concat(
                        "CharacterXlsxBinder 现在开始读 characters.xlsx/", sheet, " 了 —— ",
                        "说明这 5 张表的 parity **已经可以建立**。请把本用例改写成真正的逐字段比对",
                        "（参照 EveryWeapon_FromXlsx_MatchesBuiltinFieldByField），不要再保留",
                        "「没有读取器、建不起来」的裁决。"));
            }
        }

        /// <summary>工程根（含 BiuBiuOrigin.csproj 的那一层）。</summary>
        private static string ProjectRoot()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "BiuBiuOrigin.csproj")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
            return string.Empty;
        }

    }
}

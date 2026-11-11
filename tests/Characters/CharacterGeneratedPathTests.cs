using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using XlsxReader = BiuBiuOrigin.Tests.Content.Data.XlsxReader;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
    /// <summary>
    /// **运行期内容路径回归**：<c>data/generated/characters.json</c> → <see cref="CharacterContentSet"/>
    /// 这条链必须真的产出「可查询的变体」。
    /// <para>
    /// <b>为什么单独一组</b>：上面还有三道守卫，但每一道各自只看一半，所以真正的断链能同时躲过它们：
    /// </para>
    /// <list type="bullet">
    /// <item><see cref="CharacterXlsxParityTests"/> 打开真 xlsx 逐字段比对 —— 但它比的是
    /// <u>内置副本</u>，不经过生成物，也不调用 <c>BuildFromGenerated</c>；</item>
    /// <item><see cref="Content.Data.GeneratedContentTests"/> 证明生成物**能被加载** ——
    /// 只到 <c>GeneratedContentSet</c> 这一层，不建 <see cref="CharacterContentSet"/>；</item>
    /// <item>本仓历史上真正炸的是一条组合：「生成物加载成功」+「内容集构建成功」+「变体查询为空」。
    /// 2026-11-11 的线上报错 <c>找不到变体 'test_hero'。已解析的变体：&lt;尚未解析&gt;</c> 就是它 ——
    /// <c>BuildFromGenerated</c> 只读了 Characters/StatPacks/SkillLoads/Weapons 四张表，
    /// <c>Assemblies</c>/<c>VariantAssembly</c>/<c>VisualPacks</c>/<c>CameraPacks</c>/<c>InputPacks</c>
    /// 五张表一行没读，<c>Resolve()</c> 也一次没调。</item>
    /// </list>
    /// <para>
    /// 所以本组用例**只经由运行期入口**构建内容集，断言的是宿主要用的那几样东西：
    /// 变体数 &gt; 0、默认变体查得到、技能行落进对的槽位、外观包存在。
    /// </para>
    /// </summary>
    [TestClass]
    public sealed class CharacterGeneratedPathTests
    {
        private static CharacterContentSet? _content;

        /// <summary>
        /// 经由**运行期唯一入口**（生成物）构建的内容集。
        /// <para>
        /// 生成物是 gitignore 的派生物，干净检出时可能不存在：那一刻按「跑生成器」处理，
        /// 而不是静默跳过 —— 跳过会让这条守卫在 CI 上永远绿色（假绿）。
        /// </para>
        /// </summary>
        private static CharacterContentSet Content => _content ??= CharacterContentSet.BuildFromGeneratedFiles();

        [TestMethod]
        public void GeneratedPath_ResolvesVariants_SoHostCanSpawnHero()
        {
            CharacterContentSet content = Content;

            Assert.IsTrue(content.IsBuilt, "内容集没有走到 IsBuilt —— 构建半途而废。");
            Assert.IsGreaterThan(0, content.Assemblies.AssemblyCount,
                "装配数 0：Assemblies 表没有被读进仓库。");

            // ★ 这条就是线上报错的原文：Get() 在未解析时会抛「已解析的变体：<尚未解析>」。
            CharacterAssemblyOf<SkillLoadout> hero = content.Assemblies.Get(CharacterContentSet.HeroDefaultVariantId);
            Assert.AreEqual(CharacterContentSet.HeroDefaultVariantId, hero.Id);

            // 变体引用的各包必须都是真对象（不是 null、不是空 id）。
            int definitionSlot = hero.DefinitionSlot;
            Assert.IsGreaterThanOrEqualTo(0, definitionSlot, "变体没有解析出角色定义槽位。");
            Assert.IsNotNull(content.Definitions.Get(definitionSlot), "变体没有解析出角色定义。");
            Assert.IsNotNull(hero.Loadout, "变体没有解析出技能包。");
            Assert.IsNotNull(hero.Visual, "变体没有解析出外观包。");
            Assert.IsNotNull(hero.Camera, "变体没有解析出镜头包。");
            Assert.IsNotNull(hero.Input, "变体没有解析出手柄/输入包。");
        }

        [TestMethod]
        public void GeneratedPath_EveryVariantInTheTableIsQueryable()
        {
            CharacterContentSet content = Content;

            // 期望集合**从真表推出来**，而不是硬编码一串 id：新增一个变体时本用例自动跟上（规则 7），
            // 但「表里有、运行期查不到」这种漏接会立刻红。
            string[] variantIds = VariantIdsFromXlsx();
            Assert.IsGreaterThan(0, variantIds.Length, "characters.xlsx/VariantAssembly 里一个变体都没有。");

            for (int i = 0; i < variantIds.Length; i++)
            {
                Assert.IsNotNull(content.Assemblies.Find(variantIds[i]), string.Concat(
                    "变体 '", variantIds[i], "' 在真表里存在，但运行期内容集查不到 —— ",
                    "VariantAssembly 表没有被完整读进仓库。"));
            }

            Assert.AreEqual(variantIds.Length, content.Assemblies.Count, string.Concat(
                "运行期变异体数（", content.Assemblies.Count.ToString(CultureInfo.InvariantCulture),
                "）与真表里的行数（", variantIds.Length.ToString(CultureInfo.InvariantCulture), "）不一致。"));
        }

        [TestMethod]
        public void GeneratedPath_SkillRowsLandInTheirDeclaredSlot()
        {
            CharacterContentSet content = Content;
            CharacterAssemblyOf<SkillLoadout> hero = content.Assemblies.Get(CharacterContentSet.HeroDefaultVariantId);

            // 表里每个技能包里 5 个槽位都有行。运行期如果只认得「1001/1101」这种写法，
            // 就会把 1201/130x/140x 当成"槽位号非法"跳过 —— 那三个槽永远没有技能，
            // 而画面上只会剩一行 warning。这里逐个槽位点名。
            for (int slotNumber = CharacterSkillSpecs.MinSlotNumber;
                 slotNumber <= CharacterSkillSpecs.MaxSlotNumber;
                 slotNumber++)
            {
                CharacterSkillSpec? row = content.SkillRowOf(hero.Variant.LoadoutId, slotNumber);
                Assert.IsTrue(row.HasValue, string.Concat(
                    "技能包 '", hero.Variant.LoadoutId, "' 的槽位号 ", slotNumber.ToString(CultureInfo.InvariantCulture),
                    " 没有解析出技能行 —— SkillId 的槽位段没有被认出来。"));
                Assert.AreEqual(slotNumber, row!.Value.Slot, "技能行的槽位号与它所在的槽不一致。");
            }
        }

        /// <summary>从真 xlsx 的 <c>VariantAssembly</c> 表读变体 id（与生成器无关的第二条读法）。</summary>
        private static string[] VariantIdsFromXlsx()
        {
            string path = Path.Combine(ProjectRoot(), "data", "excel", "characters.xlsx");
            Assert.IsTrue(File.Exists(path), "找不到真表：" + path);

            XlsxReader reader = XlsxReader.Open(path);
            IReadOnlyList<IReadOnlyList<string>> grid = reader.ReadSheet("VariantAssembly");

            // 四行表头：0 列名 / 1 类型 / 2 中文名 / 3 说明，第 4 行是 #data 标记。
            Assert.IsGreaterThanOrEqualTo(5, grid.Count, "VariantAssembly 的行数不足以构成「表头 + 数据」。");
            int idColumn = -1;
            for (int c = 0; c < grid[0].Count; c++)
            {
                if (string.Equals(grid[0][c], "Id", StringComparison.Ordinal))
                {
                    idColumn = c;
                    break;
                }
            }
            Assert.IsGreaterThanOrEqualTo(0, idColumn, "VariantAssembly 没有 Id 列。");

            var ids = new List<string>();
            for (int r = 4; r < grid.Count; r++)
            {
                string id = idColumn < grid[r].Count ? (grid[r][idColumn] ?? string.Empty).Trim() : string.Empty;
                if (id.Length == 0 || id.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                ids.Add(id);
            }
            return ids.ToArray();
        }

        /// <summary>工程根（从测试输出目录往上找 <c>BiuBiuOrigin.csproj</c>）。</summary>
        private static string ProjectRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "BiuBiuOrigin.csproj")))
                {
                    return directory.FullName;
                }
                directory = directory.Parent;
            }
            throw new InvalidOperationException("找不到工程根（BiuBiuOrigin.csproj）。");
        }
    }
}

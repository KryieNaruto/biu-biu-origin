using System;
using System.Collections.Generic;
using System.IO;
using Game.Core;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// **progression 内容链回归**（T144 / CONTENT_LAYERS.md）：
	/// <c>data/excel/progression.xlsx</c> → <c>data/generated/progression.json</c> →
	/// <see cref="ProgressionContentTable"/>。
	/// <para>
	/// 验收三件事：
	/// ① 四张表都能读出示例行（词条 / 遗物 / 升级 / 装备）；
	/// ② 每个 Affixes 引用都能闭合到真实词条（外键不是字符串摆设）；
	/// ③ 未知 Id 返回 <c>false</c>，文件缺失 / 版本不符抛 <see cref="ContentLoadException"/>。
	/// </para>
	/// <para>
	/// 生成物是 gitignore 的派生物，所以本类**现场生成**：先确保真表存在（缺则跑
	/// gen_progression_xlsx.py），再跑 gen_content_json.py 把 JSON 写进临时目录。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class ProgressionContentTests
	{
		private static string? _generatedDirectory;
		private static ProgressionContentTable? _table;

		private static string GeneratedDirectory
		{
			get
			{
				if (_generatedDirectory is null)
				{
					string directory = TestScratch.NewDirectory("biubiu-progression-");
					GenerateInto(directory);
					_generatedDirectory = directory;
				}
				return _generatedDirectory;
			}
		}

		private static ProgressionContentTable Table =>
			_table ??= ProgressionContentTable.Build(Path.Combine(GeneratedDirectory, "progression.json"));

		/// <summary>确保 progression.xlsx 存在，然后把三份生成物写进指定目录。</summary>
		private static void GenerateInto(string outDirectory)
		{
			string repoRoot = ProjectRoot();
			string xlsx = Path.Combine(repoRoot, "data", "excel", "progression.xlsx");
			if (!File.Exists(xlsx))
			{
				RunPython(repoRoot, Path.Combine(repoRoot, "tools", "data_pipeline", "gen_progression_xlsx.py"));
			}

			RunPython(repoRoot, Path.Combine(repoRoot, "tools", "data_pipeline", "gen_content_json.py"),
				"--out", outDirectory);
		}

		private static void RunPython(string workingDirectory, string script, params string[] arguments)
		{
			string? python = FindPython();
			if (python is null)
			{
				Assert.Inconclusive(string.Concat(
					"本机找不到带 openpyxl 的 Python，无法现场生成 progression 生成物。",
					"请设置 DOTNET_TEST_PYTHON 指向 DSH 自带 Python。"));
			}

			Assert.IsTrue(File.Exists(script), "找不到生成器：" + script);
			var startInfo = new System.Diagnostics.ProcessStartInfo
			{
				FileName = python,
				WorkingDirectory = workingDirectory,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			};
			startInfo.ArgumentList.Add("-B");
			startInfo.ArgumentList.Add(script);
			foreach (string argument in arguments)
			{
				startInfo.ArgumentList.Add(argument);
			}

			using System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo)!;
			string stdout = process.StandardOutput.ReadToEnd();
			string stderr = process.StandardError.ReadToEnd();
			process.WaitForExit();

			Assert.AreEqual(0, process.ExitCode, string.Concat(
				"生成器退出码非 0（", python, " ", script, "）。\n",
				"stdout：", stdout, "\n",
				"stderr：", stderr));
		}

		/// <summary>找带 openpyxl 的 Python：环境变量 → DSH 自带 → PATH。</summary>
		private static string? FindPython()
		{
			var candidates = new List<string>();
			string? fromEnvironment = Environment.GetEnvironmentVariable("DOTNET_TEST_PYTHON");
			if (!string.IsNullOrEmpty(fromEnvironment))
			{
				candidates.Add(fromEnvironment);
			}
			candidates.Add(@"E:\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\python\python.exe");
			candidates.Add("python");
			candidates.Add("python3");

			foreach (string candidate in candidates)
			{
				if (candidate.Contains(Path.DirectorySeparatorChar) && !File.Exists(candidate))
				{
					continue;
				}
				try
				{
					var probe = new System.Diagnostics.ProcessStartInfo
					{
						FileName = candidate,
						RedirectStandardOutput = true,
						RedirectStandardError = true,
						UseShellExecute = false,
						CreateNoWindow = true,
					};
					probe.ArgumentList.Add("-c");
					probe.ArgumentList.Add("import openpyxl");
					using System.Diagnostics.Process? process = System.Diagnostics.Process.Start(probe);
					if (process is null)
					{
						continue;
					}
					process.StandardOutput.ReadToEnd();
					process.StandardError.ReadToEnd();
					process.WaitForExit();
					if (process.ExitCode == 0)
					{
						return candidate;
					}
				}
				catch (Exception)
				{
					// 候选不存在 / 不可执行：继续试下一个。
				}
			}
			return null;
		}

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
			Assert.Fail("向上找不到 BiuBiuOrigin.csproj，无法定位工程根目录。");
			return string.Empty;
		}

		[TestMethod]
		public void Build_ExposesFourExampleRows()
		{
			Assert.IsTrue(Table.TryGetAffix("affix_belief", out AffixContent belief),
				"Affixes 缺少示例词条 affix_belief。");
			Assert.AreEqual(StatId.DamageMul, belief.StatId);
			Assert.AreEqual(0.2f, belief.Value, 1e-6f, "affix_belief 的值应为 0.2。");
			Assert.IsTrue(belief.AmplifiesDamage, "affix_belief 带 tag.affix_damage，必须被判为增伤类");
			CollectionAssert.Contains(belief.Tags, "tag.affix_damage",
				"affix_belief 必须带增伤标签（流派的分类依据）");

			Assert.IsTrue(Table.TryGetAffix("affix_belief_ii", out AffixContent beliefTwo),
				"Affixes 缺少示例词条 affix_belief_ii。");
			Assert.AreEqual(StatId.DamageMul, beliefTwo.StatId);
			Assert.AreEqual(0.5f, beliefTwo.Value, 1e-6f, "affix_belief_ii 的值应为 0.5。");

			Assert.IsTrue(Table.TryGetAffix("affix_damage_amp", out AffixContent amp),
				"Affixes 缺少 affix_damage_amp。");
			CollectionAssert.Contains(amp.Tags, "tag.affix_damage",
				"affix_damage_amp 自身也是增伤类词条");
			Assert.IsTrue(amp.AmplifiesDamage, "affix_damage_amp 带 tag.affix_damage，必须被判为增伤类");

			Assert.IsTrue(Table.TryGetRelic("relic_belief", out RelicContent relic),
				"Relics 缺少示例遗物 relic_belief。");
			CollectionAssert.AreEqual(new[] { "affix_belief" }, new List<string>(relic.AffixIds));

			Assert.IsTrue(Table.TryGetLevelUp("levelup_belief_ii", out LevelUpContent levelUp),
				"LevelUps 缺少示例升级 reward levelup_belief_ii。");
			CollectionAssert.AreEqual(new[] { "affix_belief_ii" }, new List<string>(levelUp.AffixIds));
			Assert.AreEqual(1.0f, levelUp.Weight, 1e-6f);

			Assert.IsTrue(Table.TryGetEquipment("equip_ak47", out EquipmentContent equipment),
				"Equipments 缺少示例装备 equip_ak47。");
			Assert.AreEqual("ak47", equipment.WeaponId,
				"武器真源在 characters.xlsx/Weapons；ak47 行由 migrate_variant_progression.py 补入。");
			CollectionAssert.AreEqual(new[] { "affix_belief" }, new List<string>(equipment.AffixIds));
		}

		/// <summary>每个 Affixes 引用都必须命中真实词条（外键闭合）。</summary>
		[TestMethod]
		public void Build_ResolvesEveryAffixReference()
		{
			foreach (RelicContent relic in Table.Relics.Values)
			{
				foreach (string affixId in relic.AffixIds)
				{
					Assert.IsTrue(Table.TryGetAffix(affixId, out _),
						string.Concat("遗物 ", relic.Id, " 引用了不存在的词条 ", affixId));
				}
			}

			foreach (LevelUpContent levelUp in Table.LevelUps.Values)
			{
				foreach (string affixId in levelUp.AffixIds)
				{
					Assert.IsTrue(Table.TryGetAffix(affixId, out _),
						string.Concat("升级奖励 ", levelUp.Id, " 引用了不存在的词条 ", affixId));
				}
			}

			foreach (EquipmentContent equipment in Table.Equipments.Values)
			{
				foreach (string affixId in equipment.AffixIds)
				{
					Assert.IsTrue(Table.TryGetAffix(affixId, out _),
						string.Concat("装备 ", equipment.Id, " 引用了不存在的词条 ", affixId));
				}
			}
		}

		/// <summary>未知 Id 是正常查询结果，不是异常。</summary>
		[TestMethod]
		public void TryGet_UnknownId_ReturnsFalse()
		{
			Assert.IsFalse(Table.TryGetAffix("no_such_affix", out _));
			Assert.IsFalse(Table.TryGetRelic("no_such_relic", out _));
			Assert.IsFalse(Table.TryGetLevelUp("no_such_levelup", out _));
			Assert.IsFalse(Table.TryGetEquipment("no_such_equipment", out _));
		}

		/// <summary>生成物缺失 → 抛，且消息里给出怎么生成。</summary>
		[TestMethod]
		public void Build_MissingFile_ThrowsWithHowToGenerate()
		{
			string missing = TestScratch.NewPath("progression-missing-") + ".json";
			ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
				() => ProgressionContentTable.Build(missing));
			StringAssert.Contains(error.Message, "找不到 progression 生成物文件");
			StringAssert.Contains(error.Message, "gen_content_json.py");
		}

		/// <summary>表结构版本不符 → 抛，不静默降级。</summary>
		[TestMethod]
		public void Build_SchemaVersionMismatch_Throws()
		{
			string path = TestScratch.NewPath("progression-bad-version-") + ".json";
			try
			{
				File.WriteAllText(path,
					"{\"schemaVersion\":999,\"formatVersion\":1,\"sheets\":{}}");
				ContentLoadException error = Assert.ThrowsExactly<ContentLoadException>(
					() => ProgressionContentTable.Build(path));
				StringAssert.Contains(error.Message, "表结构版本不匹配");
				StringAssert.Contains(error.Message, "999");
			}
			finally
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
		}
	}
}
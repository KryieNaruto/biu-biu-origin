using System;
using System.Collections.Generic;
using System.IO;
using Game.Data.Content;
using Game.Host;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Host
{
	/// <summary>
	/// **T176 运行期持有状态**：装备 / 遗物 / 升级的授予与词条汇总。
	/// <para>
	/// 用真实 progression 生成物（现场生成）证明外键闭合；断言集中在四条不变式：
	/// 装备是攻击唯一入口 · 卸下可回到空手 · 重复获得幂等 · 同一来源内去重、跨来源叠加。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class ProgressionRunStateTests
	{
		private static string? _generatedDirectory;
		private static ProgressionContentTable? _progression;

		private static ProgressionContentTable Progression
		{
			get
			{
				if (_progression is null)
				{
					_generatedDirectory ??= TestScratch.NewDirectory("biubiu-runstate-");
					GenerateInto(_generatedDirectory);
					_progression = ProgressionContentTable.Build(
						Path.Combine(_generatedDirectory, "progression.json"));
				}
				return _progression;
			}
		}

		private static ProgressionRunState NewState() => new ProgressionRunState(Progression);

		[TestMethod]
		public void InitialState_IsBareHanded()
		{
			ProgressionRunState state = NewState();

			Assert.IsFalse(state.CanAttack, "没有装备时不能攻击（装备是攻击唯一入口）。");
			Assert.IsNull(state.EquippedEquipmentId, "初始必须是空手。");
			Assert.IsNull(state.EquippedWeaponId, "空手没有武器行。");
			Assert.AreEqual(0, state.RelicIds.Count);
			Assert.AreEqual(0, state.LevelUpIds.Count);
		}

		[TestMethod]
		public void TryEquip_Ak47_EnablesAttackAndResolvesWeapon()
		{
			ProgressionRunState state = NewState();

			Assert.IsTrue(state.TryEquip("equip_ak47"), "equip_ak47 必须存在于 progression/Equipments。");
			Assert.IsTrue(state.CanAttack, "装备后必须可攻击。");
			Assert.AreEqual("equip_ak47", state.EquippedEquipmentId);
			Assert.AreEqual("rifle_202", state.EquippedWeaponId, "equip_ak47 的 WeaponId 必须是 combat 武器 rifle_202。");

			IReadOnlyList<string> affixes = state.CollectAffixIds(Array.Empty<string>());
			CollectionAssert.Contains(new List<string>(affixes), "affix_belief",
				"AK47 自带的 affix_belief 必须计入词条。");
		}

		[TestMethod]
		public void Unequip_ReturnsToBareHands_SecondUnequipFalse()
		{
			ProgressionRunState state = NewState();
			Assert.IsTrue(state.TryEquip("equip_ak47"));

			Assert.IsTrue(state.Unequip(), "有装备时卸下必须成功。");
			Assert.IsFalse(state.CanAttack, "卸下后回到空手。");
			Assert.IsNull(state.EquippedEquipmentId);
			Assert.IsFalse(state.Unequip(), "空手时再卸下返回 false。");
		}

		[TestMethod]
		public void AddRelic_Twice_IsIdempotent_AndAffixAppearsOnce()
		{
			ProgressionRunState state = NewState();

			Assert.IsTrue(state.AddRelic("relic_belief"));
			Assert.IsTrue(state.AddRelic("relic_belief"), "重复获得同一遗物必须幂等返回 true。");
			Assert.AreEqual(1, state.RelicIds.Count, "遗物列表不得重复追加同一 id。");

			IReadOnlyList<string> affixes = state.CollectAffixIds(Array.Empty<string>());
			Assert.AreEqual(1, CountOf(affixes, "affix_belief"), "同一词条只能出现一次（去重保留首次出现）。");
		}

		[TestMethod]
		public void ChooseLevelUp_AddsItsAffix()
		{
			ProgressionRunState state = NewState();

			Assert.IsTrue(state.ChooseLevelUp("levelup_belief_ii"), "levelup_belief_ii 必须存在。");
			Assert.AreEqual(1, state.LevelUpIds.Count);
			IReadOnlyList<string> affixes = state.CollectAffixIds(Array.Empty<string>());
			CollectionAssert.Contains(new List<string>(affixes), "affix_belief_ii",
				"升级奖励的词条必须计入。");
		}

		[TestMethod]
		public void UnknownIds_ReturnFalse_AndLeaveStateUnchanged()
		{
			ProgressionRunState state = NewState();

			Assert.IsFalse(state.TryEquip("equip_does_not_exist"));
			Assert.IsFalse(state.AddRelic("relic_does_not_exist"));
			Assert.IsFalse(state.ChooseLevelUp("levelup_does_not_exist"));

			Assert.IsFalse(state.CanAttack);
			Assert.IsNull(state.EquippedEquipmentId);
			Assert.AreEqual(0, state.RelicIds.Count);
			Assert.AreEqual(0, state.LevelUpIds.Count);
		}

		[TestMethod]
		public void CollectAffixIds_KeepsSourceOrder_AndStacksAcrossSources()
		{
			// 人物常驻 affix_belief + 装备 affix_belief + 遗物 affix_belief：三源叠加，不去重。
			ProgressionRunState state = NewState();
			Assert.IsTrue(state.TryEquip("equip_ak47"));
			Assert.IsTrue(state.AddRelic("relic_belief"));

			IReadOnlyList<string> affixes = state.CollectAffixIds(new[] { "affix_belief" });
			Assert.AreEqual("affix_belief", affixes[0], "base（人物常驻）必须排在最前。");
			Assert.AreEqual(3, CountOf(affixes, "affix_belief"), "同一词条来自三个来源时必须三条都保留（两源叠加）。");
		}

		[TestMethod]
		public void TryEquip_InvalidIds_KeepCurrentEquipment()
		{
			ProgressionRunState state = NewState();
			Assert.IsTrue(state.TryEquip("equip_ak47"));

			Assert.IsFalse(state.TryEquip("equip_does_not_exist"), "未知装备 id 返回 false。");
			Assert.IsFalse(state.TryEquip(null!), "null 装备 id 返回 false。");
			Assert.AreEqual("equip_ak47", state.EquippedEquipmentId, "失败不得改动当前装备。");
			Assert.IsTrue(state.CanAttack, "失败的换装不能把玩家变成空手。");
		}

		private static int CountOf(IReadOnlyList<string> list, string id)
		{
			int count = 0;
			for (int i = 0; i < list.Count; i++)
			{
				if (string.Equals(list[i], id, StringComparison.Ordinal))
				{
					count++;
				}
			}
			return count;
		}

		// ─── progression 生成物（gitignore 的派生物）现场生成，口径与 ProgressionContentTests 一致 ───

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
				return;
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
	}
}
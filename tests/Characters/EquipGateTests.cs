using System;
using System.Collections.Generic;
using System.IO;
using Game.Actor;
using Game.Combat;
using Game.Combat.Factory;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Ecs;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	/// <summary>
	/// **T160 验收组：玩家装备门控 + 出生词条**。
	/// <para>
	/// 契约（docs/architecture/CONTENT_LAYERS.md §3.1 / §3.4 / §4）：
	/// </para>
	/// <list type="bullet">
	/// <item>玩家（<see cref="ActorKind.Player"/>）的攻击手段**只**来自 <c>VariantAssembly.StartingEquipment</c>
	/// → <c>Equipments.WeaponId</c> → <c>Weapons</c>；空手 = 没有 <c>WeaponState</c>，主攻击不产子弹。</item>
	/// <item>怪物仍走 <c>SkillLoads.WeaponId</c> 的天生武器（<see cref="IWeaponStatsSource"/>），行为不变。</item>
	/// <item>出生词条（人物 <c>VariantAssembly.Affixes</c> + 出生装备 <c>Equipments.Affixes</c>）按 <c>Final = Base + Σ词条增量</c> 加法折叠；
	/// <c>first_hero</c> 的人物信念（+0.2）与 <c>equip_ak47</c> 的信念（+0.2）叠加，<c>DamageMul</c> 从 1.0 变 <b>1.4</b>（不是 1.44）。</item>
	/// </list>
	/// <para>
	/// <b>能证明什么</b>：数据层解析（装备 → 武器、词条 → 增量）与**武器源门控**
	/// （空手玩家的 <c>WeaponOfActor</c> 返回 null，装配系统因此不给武器）。<b>不能证明</b>：真子弹数与 <c>rifle_202</c> 契约槽位 ——
	/// 那两段在 <c>Game.Host</c>（<c>CharacterSession</c> / <c>ContentWeaponStatsSource</c>），
	/// 本测试工程刻意不编译宿主层，需 verify-green 的设备/无头探针背书。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class EquipGateTests
	{
		private static readonly string[] HeroVariantIds =
		{
			"test_hero", "test_hero_tank", "test_hero_agile", "test_hero_lucky", "test_hero_elemental",
		};

		/// <summary>不依赖 progression 生成物的内容集（装配层门控用）。</summary>
		private static CharacterContentSet NewContent() => new CharacterContentSet().BuildBuiltinV1();

		/// <summary>注入真实 progression 生成物的内容集（装备/词条解析用）。</summary>
		private static CharacterContentSet NewContentWithProgression()
		{
			CharacterContentSet content = NewContent();
			content.SetProgression(Progression);
			return content;
		}

		// ─────────────── ① 出生词条：人物 + 装备，加法叠加 ───────────────

		[TestMethod]
		public void FirstHero_BirthAffixFoldsDamageMulTo1Point4()
		{
			CharacterContentSet content = NewContentWithProgression();
			int slot = content.Assemblies.Get("first_hero").DefinitionSlot;
			ActorDefinition definition = content.Definitions.Get(slot)
				?? throw new AssertFailedException("first_hero 必须解析到角色定义。");

			var birth = content.AffixesOf(slot);
			Assert.AreEqual(2, birth.Length,
				"first_hero 有两条出生词条：人物 VariantAssembly.Affixes 的 affix_belief"
				+ " + equip_ak47 自带的 affix_belief。装备词条必须折叠，不能跳过。");

			// CONTENT_LAYERS §4：Final[stat] = Base[stat] + Σ(所有词条 Value)（加法，不做乘法复合）。
			IReadOnlyStatView baseView = content.StatPacks.Compose(definition.StatPackageIds);
			float damageMul = baseView.Get(StatId.DamageMul);
			for (int i = 0; i < birth.Length; i++)
			{
				if (birth[i].Stat == StatId.DamageMul)
				{
					damageMul += birth[i].Delta;
				}
			}

			Assert.AreEqual(1.4f, damageMul, 1e-6f,
				"first_hero 出生后 DamageMul 必须是 1.4（Base 1.0 + 人物信念 0.2 + AK47 信念 0.2）。");
		}

		[TestMethod]
		public void VariantAffixesOnly_FoldTo1Point2()
		{
			CharacterContentSet content = NewContentWithProgression();
			int slot = RegisterProbeVariant(content, "test_hero_affix_only_probe",
				startingEquipmentId: string.Empty, affixIds: new[] { "affix_belief" }, visualSlot: 98);

			Assert.AreEqual(1.2f, DamageMulOf(content, slot), 1e-6f,
				"只有人物词条、没有装备时 DamageMul = 1.0 + 0.2 = 1.2。");
		}

		[TestMethod]
		public void EquipmentAffixesOnly_FoldTo1Point2()
		{
			CharacterContentSet content = NewContentWithProgression();
			int slot = RegisterProbeVariant(content, "test_hero_equip_affix_only_probe",
				startingEquipmentId: "equip_ak47", affixIds: Array.Empty<string>(), visualSlot: 97);

			Assert.AreEqual(1.2f, DamageMulOf(content, slot), 1e-6f,
				"只有装备词条、人物无词条时 DamageMul = 1.0 + 0.2 = 1.2（装备词条必须折叠）。");
		}

		[TestMethod]
		public void VariantWithoutAffixes_ResolvesEmptyBirthAffixes_WithoutProgression()
		{
			// 人物词条与出生装备都为空：空数组是合法状态，且不该因此去加载 progression。
			CharacterContentSet content = NewContent();
			int slot = RegisterProbeVariant(content, "test_hero_no_affix_probe",
				startingEquipmentId: string.Empty, affixIds: Array.Empty<string>(), visualSlot: 96);

			Assert.AreEqual(0, content.AffixesOf(slot).Length,
				"人物与装备都没有词条时必须返回空数组，而不是抛异常或凭空造词条。");
		}

		// ─────────────── ② first_hero 的出生装备 → ak47 / rifle_202 ───────────────

		[TestMethod]
		public void FirstHero_StartingEquipmentResolvesToAk47Rifle202()
		{
			CharacterContentSet content = NewContentWithProgression();
			int slot = content.Assemblies.Get("first_hero").DefinitionSlot;

			CharacterWeaponSpec? resolved = content.StartingWeaponOf(slot);
			Assert.IsNotNull(resolved,
				"first_hero 的 StartingEquipment=equip_ak47，必须解析出武器行；null = 空手 = 主攻击不出子弹。");
			CharacterWeaponSpec weapon = resolved!;
			Assert.AreEqual("ak47", weapon.Id, "equip_ak47 必须指向 characters.xlsx/Weapons.Id=ak47。");
			Assert.AreEqual("rifle_202", weapon.CombatWeaponId,
				"子弹的武器契约必须来自 combat.xlsx 的 rifle_202（CombatWeaponId 是两表的唯一关联键）。");
		}

		[TestMethod]
		public void FirstHero_WithAk47_SpawnsWithWeaponCapability()
		{
			// 验收「带 equip_ak47 可开火」的装配层落点：宿主把 StartingWeaponOf 的结果当
			// WeaponOverride 投进生成请求（CharacterSession.RequestSpawn 就是这么做的），
			// 实体必须具备 WeaponState。真子弹数 / rifle_202 契约槽位由宿主层负责，需 verify-green。
			CharacterContentSet content = NewContentWithProgression();
			int slot = content.Assemblies.Get("first_hero").DefinitionSlot;
			CharacterWeaponSpec? weapon = content.StartingWeaponOf(slot);
			Assert.IsNotNull(weapon, "first_hero 必须先解析出 ak47。");

			var world = new World();
			ActorAssemblySystem assembly = Spawn(content, world, slot, StatsOf(weapon!), weaponSource: null);

			Assert.AreEqual(1, assembly.Assembled, "first_hero 应当装配出实体。");
			Assert.IsTrue(world.TryGet(assembly.LastAssembled[0], out WeaponState _),
				"first_hero 带着 equip_ak47 出生时必须具备武器能力（WeaponState）。");
		}

		[TestMethod]
		public void BareHandsVariant_HasNoStartingWeapon()
		{
			// 「空 StartingEquipment」= 空手。这里造一个探针变体验证数据层返回 null，
			// 而不是回退到 VariantAssembly.Weapon / WeaponOfActor —— 回退会让"清空装备"永远测不出来。
			CharacterContentSet content = NewContent();
			const string probeId = "test_hero_bare_hands_probe";
			int slot = RegisterProbeVariant(content, probeId,
				startingEquipmentId: string.Empty, affixIds: Array.Empty<string>(), visualSlot: 99);

			Assert.IsNull(content.StartingWeaponOf(slot),
				"StartingEquipment 为空的玩家必须是空手（StartingWeaponOf 返回 null）。");
		}

		// ─────────────── ③ 现有 5 个变体仍能在出生装备下开火 ───────────────

		[TestMethod]
		public void ExistingFiveVariants_StillResolveStartingWeapon()
		{
			CharacterContentSet content = NewContentWithProgression();
			for (int i = 0; i < HeroVariantIds.Length; i++)
			{
				string id = HeroVariantIds[i];
				CharacterWeaponSpec? weapon = content.StartingWeaponOf(content.Assemblies.Get(id).DefinitionSlot);
				Assert.IsNotNull(weapon, $"变体 '{id}' 的 StartingEquipment 必须解析出武器行。");
				Assert.AreEqual(content.Assemblies.Get(id).Variant.WeaponRowId, weapon!.Id,
					$"变体 '{id}' 的出生装备必须指向同一把武器（VariantAssembly.Weapon 只作迁移期列）。");
			}
		}

		[TestMethod]
		public void ExistingFiveVariants_SpawnWithWeaponCapability()
		{
			// 装配层：把 StartingWeaponOf 的结果当作 WeaponOverride 投进生成请求 —— 这正是
			// CharacterSession.RequestSpawn 做的事（宿主层，本工程不编译）。5 个变体都必须拿到枪。
			CharacterContentSet content = NewContentWithProgression();
			for (int i = 0; i < HeroVariantIds.Length; i++)
			{
				string id = HeroVariantIds[i];
				int slot = content.Assemblies.Get(id).DefinitionSlot;
				CharacterWeaponSpec? weapon = content.StartingWeaponOf(slot);
				Assert.IsNotNull(weapon, $"变体 '{id}' 必须先解析出出生武器。");

				var world = new World();
				ActorAssemblySystem assembly = Spawn(content, world, slot, StatsOf(weapon!), weaponSource: null);
				Assert.AreEqual(1, assembly.Assembled, $"变体 '{id}' 应当装配出实体。");

				Entity entity = assembly.LastAssembled[0];
				Assert.IsTrue(world.TryGet(entity, out WeaponState _),
					$"变体 '{id}' 带着出生装备出生时必须具备武器能力（WeaponState）。");
			}
		}

		// ─────────────── ④ 空手玩家 / 怪物回归 ───────────────

		[TestMethod]
		public void BareHandsPlayer_WeaponSourceReturnsNull_SoNoWeaponCapability()
		{
			// T160 的核心门控：门控在**武器源**里，不在装配系统按 Kind 特判。
			// 造一个 StartingWeaponId / StartingEquipmentId 都为空的玩家变体 →
			// content.WeaponOfActor(defId) 返回 null → 注入给装配系统的武器源也解析失败 →
			// 实体没有 WeaponState（主攻击产出的子弹数恒为 0）。
			CharacterContentSet content = NewContent();
			const string probeId = "test_hero_bare_hands_probe";
			int slot = RegisterProbeVariant(content, probeId,
				startingEquipmentId: string.Empty, affixIds: Array.Empty<string>(), visualSlot: 99);

			Assert.IsNull(content.WeaponOfActor(probeId),
				"StartingWeaponId 为空的玩家，WeaponOfActor 必须返回 null（空手）。");

			var world = new World();
			ActorAssemblySystem assembly = Spawn(
				content, world, slot, weaponOverride: null, weaponSource: new ContentWeaponSource(content));

			Assert.AreEqual(1, assembly.Assembled, "空手玩家仍应正常装配出实体（只是没有攻击手段）。");
			Entity entity = assembly.LastAssembled[0];
			Assert.IsFalse(world.TryGet(entity, out WeaponState _),
				"武器源对空手玩家返回 null，装配系统不得凭空造出 WeaponState。");
		}

		[TestMethod]
		public void PlayerWithStartingWeapon_WeaponSourceResolvesWithoutProgression()
		{
			// BuildBuiltinV1 显式写死 StartingWeaponId：即使没注入 progression，玩家也能拿到枪。
			CharacterContentSet content = NewContent();
			CharacterWeaponSpec? weapon = content.WeaponOfActor("first_hero");
			Assert.IsNotNull(weapon, "first_hero 的 StartingWeaponId=ak47，WeaponOfActor 必须解析出武器行。");
			Assert.AreEqual("ak47", weapon!.Id, "WeaponOfActor 的玩家分支必须返回 StartingWeaponId 对应的武器。");
		}

		[TestMethod]
		public void Monster_StillGetsWeaponFromWeaponSource()
		{
			// 回归：怪物/精英仍走天生武器来源（SkillLoads.WeaponId），T160 不得波及它们。
			CharacterContentSet content = NewContent();
			int slot = content.Definitions.SlotOf("goblin_archer");
			Assert.IsTrue(slot >= 0, "goblin_archer 必须有定义槽位。");

			var world = new World();
			ActorAssemblySystem assembly = Spawn(
				content, world, slot, weaponOverride: null, weaponSource: new AlwaysHasWeapon());

			Assert.AreEqual(1, assembly.Assembled, "怪物应当装配出实体。");
			Entity entity = assembly.LastAssembled[0];
			Assert.IsTrue(world.TryGet(entity, out WeaponState _),
				"怪物必须继续从天生的 IWeaponStatsSource 拿到武器（装备门控只作用于玩家）。");
		}

		// ───────────────────────── 工具 ─────────────────────────

		/// <summary>Base 折叠 + 出生词条（人物+装备）后的 DamageMul（测试口径，与 CONTENT_LAYERS §4 一致）。</summary>
		private static float DamageMulOf(CharacterContentSet content, int definitionSlot)
		{
			ActorDefinition definition = content.Definitions.Get(definitionSlot)
				?? throw new AssertFailedException("探针变体必须解析到角色定义。");
			float damageMul = content.StatPacks.Compose(definition.StatPackageIds).Get(StatId.DamageMul);
			var birth = content.AffixesOf(definitionSlot);
			for (int i = 0; i < birth.Length; i++)
			{
				if (birth[i].Stat == StatId.DamageMul)
				{
					damageMul += birth[i].Delta;
				}
			}
			return damageMul;
		}

		/// <summary>
		/// 注册一个探针变体（角色定义 + hero 装配下的变体行），返回定义槽位。
		/// <para>用于验证「只有人物词条 / 只有装备词条 / 两者都无」三种对照。</para>
		/// </summary>
		private static int RegisterProbeVariant(
			CharacterContentSet content, string id, string startingEquipmentId,
			string[] affixIds, int visualSlot, string startingWeaponId = "")
		{
			content.Definitions.Register(new ActorDefinition(id, string.Concat("actor.", id),
				ActorKind.Player, TeamId.Player, ControlScheme.PlayerInput,
				new StatPackageIds("test_hero_base"), "test_hero_kit", 0.45f, 1.8f, visualSlot));
			content.Assemblies.RegisterVariant(CharacterContentSet.HeroAssemblyId, new CharacterVariantSpec(
				id: id,
				displayName: id,
				variantTag: string.Empty,
				definitionId: id,
				basePackageId: "test_hero_base",
				growthPackageId: string.Empty,
				equipmentPackageId: string.Empty,
				loadoutId: "test_hero_kit",
				weaponRowId: string.Empty,
				visualPackId: "hero_default",
				cameraPackId: "topdown_standard",
				inputPackId: "kbm_standard",
				modules: null,
				startingEquipmentId: startingEquipmentId,
				startingWeaponId: startingWeaponId,
				affixIds: affixIds));
			content.Assemblies.Resolve(content);
			return content.Assemblies.Get(id).DefinitionSlot;
		}

		/// <summary>投递一条生成请求并跑一帧；返回装配系统（取 <c>LastAssembled</c>）。</summary>
		private static ActorAssemblySystem Spawn(
			CharacterContentSet content,
			World world,
			int definitionSlot,
			WeaponStats? weaponOverride,
			IWeaponStatsSource? weaponSource)
		{
			var pipeline = new SystemPipeline(world);
			var queue = new ActorSpawnQueue();
			var slots = new RepositoryPackageSlotResolver(content.StatPacks);
			pipeline.Add(new ActorAssemblySystem(
				content.Definitions,
				content.Loadouts,
				content.StatPacks,
				slots,
				queue,
				weapons: weaponSource), 0);

			queue.Enqueue(new ActorSpawnRequest(
				definitionSlot, System.Numerics.Vector3.Zero, weaponOverride: weaponOverride));
			pipeline.Execute(0f);
			// CapabilityAssembler.TrySpawn 用 CreateDeferred 排队创建：不 Flush 实体不会落地，
			// 下面所有 TryGet<WeaponState> 都会失败（空手用例还会假通过）。
			world.Commands.Flush();
			return (ActorAssemblySystem)pipeline.SystemAt(0);
		}

		/// <summary>数据行 → 装配期武器快照（与宿主 <c>ContentWeaponStatsSource</c> 同口径）。</summary>
		private static WeaponStats StatsOf(CharacterWeaponSpec weapon) => new WeaponStats
		{
			Damage = weapon.Damage,
			BulletSpeed = weapon.BulletSpeed,
			RangeMeters = weapon.RangeMeters,
			SpreadDegrees = weapon.SpreadDegrees,
			CriticalChance = weapon.CriticalChance,
			CriticalMultiplier = weapon.CriticalMultiplier,
			ProjectileRadius = weapon.ProjectileRadius,
			ShotIntervalSeconds = weapon.ShotCooldown,
			PelletsPerShot = weapon.PelletsPerShot,
			WeaponId = weapon.WeaponId,
		};

		/// <summary>"所有定义都有天生武器"的桩：只用来证明怪物仍走这条回退。</summary>
		private sealed class AlwaysHasWeapon : IWeaponStatsSource
		{
			public bool TryResolve(int definitionSlot, out WeaponStats stats)
			{
				stats = default;
				return true;
			}
		}

		/// <summary>
		/// 与宿主 <c>ContentWeaponStatsSource</c> 同口径的武器源：定义 → <c>WeaponOfActor</c> → 快照。
		/// 玩家的门控就发生在这里（空手返回 false），装配系统本身不认识 ActorKind。
		/// </summary>
		private sealed class ContentWeaponSource : IWeaponStatsSource
		{
			private readonly CharacterContentSet _content;

			public ContentWeaponSource(CharacterContentSet content) => _content = content;

			public bool TryResolve(int definitionSlot, out WeaponStats stats)
			{
				ActorDefinition? definition = _content.Definitions.Get(definitionSlot);
				CharacterWeaponSpec? weapon = definition is null
					? null
					: _content.WeaponOfActor(definition.Id);
				if (weapon is null)
				{
					stats = default;
					return false;
				}
				stats = StatsOf(weapon);
				return true;
			}
		}

		// progression 生成物（gitignore 的派生物）现场生成，口径与 ProgressionContentTests 一致。

		private static string? _generatedDirectory;
		private static ProgressionContentTable? _progression;

		private static ProgressionContentTable Progression
		{
			get
			{
				if (_progression is null)
				{
					_generatedDirectory ??= TestScratch.NewDirectory("biubiu-equipgate-");
					GenerateInto(_generatedDirectory);
					_progression = ProgressionContentTable.Build(
						Path.Combine(_generatedDirectory, "progression.json"));
				}
				return _progression;
			}
		}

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
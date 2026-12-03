using System;
using System.Collections.Generic;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;

namespace Game.Data;

/// <summary>
/// 人物选择面板的一行**纯数据**：把"一个可选角色"需要的展示信息收成一个值。
/// <para>
/// <b>为什么是 record struct 而不是引用类型</b>：面板每帧只读它做展示，值语义足够、
/// 不产生"某一行被外部悄悄改掉"的隐患；字段全是值/字符串，拷贝成本可忽略。
/// </para>
/// <para>
/// <b>DisabledReason 只在 Playable=false 时非空</b>：它给"为什么这个角色选不了"一个可显示的说明，
/// 而不是让面板自己猜（猜出来的文案迟早和真实原因漂移）。
/// </para>
/// </summary>
public readonly record struct CharacterSelectEntry(
	string Id,              // 角色定义 id
	bool Playable,          // 是否有 VariantAssembly 装配行（能真正生成）
	float HpMax,
	float MoveSpeed,
	string WeaponId,        // combat 武器 id；无武器为空串
	string WeaponDisplayName, // 武器显示名（DisplayKey，空则回退 WeaponId）
	string WeaponRarity,    // 武器稀有度（契约缺失/无武器时为 "None"）
	float WeaponDamage,
	float WeaponCooldown,
	string DisabledReason); // Playable=true 时为空串

/// <summary>
/// 「人物选择」面板的数据来源：从内容集里筛出**所有玩家可选的角色**，并补齐展示所需的数值。
/// <para>
/// <b>为什么单独成类而不是让 UI 直接遍历 Definitions</b>：
/// </para>
/// <list type="bullet">
/// <item>筛选口径（<see cref="ActorKind.Player"/>）+ 可玩判定（有无装配行）+ 数值折叠（<c>StatPacks.Compose</c>）
/// 是三件会一起漂移的事，收在一处才能被无引擎单测钉住；</item>
/// <item>它不 <c>using Godot</c>，所以能编进测试工程，在裸进程里验证"新增一个 Player 行会自动出现"；</item>
/// <item>排序在这里定（<see cref="StringComparer.Ordinal"/>），UI 与测试拿到的是同一个稳定顺序。</item>
/// </list>
/// <para>
/// <b>不写死任何角色 id / 数量</b>：新增一个 <see cref="ActorKind.Player"/> 定义，只要它有装配行就自动可玩，
/// 只改数据、不改这里（规则7）。
/// </para>
/// </summary>
public static class CharacterSelectCatalog
{
	/// <summary>可玩判定不满足时的说明文案（面板直接展示，避免 UI 自己编）。</summary>
	public const string MissingAssemblyReason = "缺 VariantAssembly 装配行";

	/// <summary>构建一份人物选择清单（只收 <see cref="ActorKind.Player"/>，按 <c>Id</c> 序数排序）。</summary>
	/// <param name="content">已构建的角色内容集。</param>
	/// <param name="contracts">combat 武器契约源（按 combat 武器 id 查伤害/射击间隔）。</param>
	/// <returns>稳定顺序的清单；没有任何 Player 定义时返回空列表（不是 null）。</returns>
	/// <remarks>
	/// 武器 id 直接是 <c>combat.xlsx/Weapons.Id</c>（武器唯一真源）。契约查不到时展示数值按 0 处理
	/// —— 选择面板不应因一条坏数据整屏崩；真正的拦截由构建期校验器负责（外键闭合）。
	/// </remarks>
	public static IReadOnlyList<CharacterSelectEntry> Build(
		CharacterContentSet content, IWeaponContractSource contracts)
	{
		if (content is null)
		{
			throw new ArgumentNullException(nameof(content));
		}
		if (contracts is null)
		{
			throw new ArgumentNullException(nameof(contracts));
		}

		var entries = new List<CharacterSelectEntry>(content.Definitions.Count);
		for (int i = 0; i < content.Definitions.Count; i++)
		{
			ActorDefinition? def = content.Definitions.Get(i);
			if (def is null || def.Kind != ActorKind.Player)
			{
				continue;
			}

			// 有装配行 = 宿主能按 VariantAssembly 真正生成；没有 = 只能看不能选。
			bool playable = content.Assemblies.Find(def.Id) is not null;

			// 数值走与运行期完全相同的折叠路径（Base + 各层差量），不另抄一份取数逻辑。
			IReadOnlyStatView stats = content.StatPacks.Compose(def.StatPackageIds);
			float hpMax = stats.Get(StatId.HpMax);
			float moveSpeed = stats.Get(StatId.MoveSpeed);

			// 武器 id 直接是 combat 武器 id（无武器 = 空串）。契约缺失时数值按 0 展示
			// （选择面板不因一条坏数据整屏崩；构建期校验器负责拦截）。
			string? weaponId = content.WeaponOfActor(def.Id);
			contracts.TryResolveByDefId(weaponId ?? string.Empty, out WeaponContract? contract);
			float weaponDamage = contract?.BaseDamage ?? 0f;
			float weaponCooldown = contract?.FireInterval ?? 0f;
			string weaponDisplayName = string.IsNullOrEmpty(contract?.DisplayKey)
				? (weaponId ?? string.Empty)
				: contract!.DisplayKey;
			string weaponRarity = contract is null ? "None" : contract.Rarity.ToString();

			entries.Add(new CharacterSelectEntry(
				def.Id,
				playable,
				hpMax,
				moveSpeed,
				weaponId ?? string.Empty,
				weaponDisplayName,
				weaponRarity,
				weaponDamage,
				weaponCooldown,
				playable ? string.Empty : MissingAssemblyReason));
		}

		// 序数排序：UI/测试拿到同一个顺序（不依赖定义注册顺序，后者会随数据增删漂移）。
		entries.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
		return entries;
	}
}
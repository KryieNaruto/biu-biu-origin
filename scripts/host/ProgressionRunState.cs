using System;
using System.Collections.Generic;
using Game.Data.Content;

namespace Game.Host;

/// <summary>
/// 一局内的 progression 持有状态：当前装备 + 已获得的遗物 + 已选择的升级。
/// <para>
/// <b>为什么它是纯 C# 而不是 Node / 组件</b>：它描述的是「本局玩家持有什么」，
/// 是装备界面（T177）读写的那一份运行期真源；词条与武器的实际生效由
/// <c>CharacterSession</c> 在动作发生时重算一次（不在每帧重算）。
/// </para>
/// <para>
/// <b>为什么放在 <c>Game.Host</c> 却不 <c>using Godot</c></b>：本类只依赖
/// <see cref="ProgressionContentTable"/>，因此测试工程可以把它编进来裸测（见 tests/Host）。
/// </para>
/// </summary>
public sealed class ProgressionRunState
{
	private readonly ProgressionContentTable _progression;
	private readonly List<string> _relicIds = new List<string>();
	private readonly List<string> _levelUpIds = new List<string>();
	private string? _equippedEquipmentId;

	/// <summary>构造：内容表是解析装备/遗物/升级外键的唯一来源。</summary>
	public ProgressionRunState(ProgressionContentTable progression)
	{
		_progression = progression ?? throw new ArgumentNullException(nameof(progression));
	}

	/// <summary>当前装备 id；<c>null</c> = 空手。</summary>
	public string? EquippedEquipmentId => _equippedEquipmentId;

	/// <summary>已获得的遗物 id（按获得顺序，去重）。</summary>
	public IReadOnlyList<string> RelicIds => _relicIds;

	/// <summary>已选择的升级奖励 id（按选择顺序，去重）。</summary>
	public IReadOnlyList<string> LevelUpIds => _levelUpIds;

	/// <summary>装备是攻击的唯一入口：没有装备就不能攻击。</summary>
	public bool CanAttack => _equippedEquipmentId is not null;

	/// <summary>当前装备绑定的武器行 id（<c>Equipments.WeaponId</c>）；空手或解析不到返回 <c>null</c>。</summary>
	public string? EquippedWeaponId
	{
		get
		{
			if (_equippedEquipmentId is not null
				&& _progression.TryGetEquipment(_equippedEquipmentId, out EquipmentContent equipment))
			{
				return equipment.WeaponId;
			}
			return null;
		}
	}

	/// <summary>装备一件存在的装备；行不存在返回 <c>false</c> 且状态不变。</summary>
	public bool TryEquip(string equipmentId)
	{
		if (string.IsNullOrEmpty(equipmentId) || !_progression.TryGetEquipment(equipmentId, out _))
		{
			return false;
		}
		_equippedEquipmentId = equipmentId;
		return true;
	}

	/// <summary>卸下当前装备；本来就空手时返回 <c>false</c>。</summary>
	public bool Unequip()
	{
		if (_equippedEquipmentId is null)
		{
			return false;
		}
		_equippedEquipmentId = null;
		return true;
	}

	/// <summary>获得一件遗物；行不存在返回 <c>false</c>，已拥有时幂等返回 <c>true</c> 且不重复追加。</summary>
	public bool AddRelic(string relicId)
	{
		if (string.IsNullOrEmpty(relicId) || !_progression.TryGetRelic(relicId, out _))
		{
			return false;
		}
		if (!_relicIds.Contains(relicId))
		{
			_relicIds.Add(relicId);
		}
		return true;
	}

	/// <summary>选择一个升级奖励；行不存在返回 <c>false</c>，已选过时幂等返回 <c>true</c> 且不重复追加。</summary>
	public bool ChooseLevelUp(string levelUpId)
	{
		if (string.IsNullOrEmpty(levelUpId) || !_progression.TryGetLevelUp(levelUpId, out _))
		{
			return false;
		}
		if (!_levelUpIds.Contains(levelUpId))
		{
			_levelUpIds.Add(levelUpId);
		}
		return true;
	}

	/// <summary>
	/// 汇总「人物常驻 + 装备 + 遗物 + 升级」的全部词条 id，保持来源顺序
	/// （人物 → 装备 → 遗物按获得顺序 → 升级按选择顺序），去重保留首次出现。
	/// </summary>
	public IReadOnlyList<string> CollectAffixIds(IEnumerable<string> baseAffixIds)
	{
		var result = new List<string>();
		var seen = new HashSet<string>(StringComparer.Ordinal);

		if (baseAffixIds is not null)
		{
			foreach (string id in baseAffixIds)
			{
				AddUnique(id, result, seen);
			}
		}

		if (_equippedEquipmentId is not null
			&& _progression.TryGetEquipment(_equippedEquipmentId, out EquipmentContent equipment))
		{
			AppendIds(equipment.AffixIds, result, seen);
		}

		for (int i = 0; i < _relicIds.Count; i++)
		{
			if (_progression.TryGetRelic(_relicIds[i], out RelicContent relic))
			{
				AppendIds(relic.AffixIds, result, seen);
			}
		}

		for (int i = 0; i < _levelUpIds.Count; i++)
		{
			if (_progression.TryGetLevelUp(_levelUpIds[i], out LevelUpContent levelUp))
			{
				AppendIds(levelUp.AffixIds, result, seen);
			}
		}

		return result;
	}

	private static void AppendIds(IReadOnlyList<string> ids, List<string> result, HashSet<string> seen)
	{
		for (int i = 0; i < ids.Count; i++)
		{
			AddUnique(ids[i], result, seen);
		}
	}

	private static void AddUnique(string? id, List<string> result, HashSet<string> seen)
	{
		if (!string.IsNullOrEmpty(id) && seen.Add(id))
		{
			result.Add(id);
		}
	}
}
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Game.Core.Horde;

/// <summary>怪物池中的一项：角色 id + 权重。</summary>
public sealed class HordeMonster
{
	/// <summary>构造一项怪物权重。</summary>
	/// <param name="characterId">角色 id（指向 characters 数据）。</param>
	/// <param name="weight">相对权重，&gt; 0。</param>
	public HordeMonster(string characterId, int weight)
	{
		CharacterId = characterId;
		Weight = weight;
	}

	/// <summary>角色 id。</summary>
	public string CharacterId { get; }

	/// <summary>相对权重。</summary>
	public int Weight { get; }
}

/// <summary>
/// 群潮参数的**唯一真源**（<c>config/horde.json</c> 的运行期形状）。
/// <para>
/// 零 Godot 依赖：宿主只负责读文本，解析与校验都在这里，单测可直接喂字符串。
/// 刻意不提供缺省值兜底——缺字段或类型不对一律抛中文异常，避免配置错误静默生效；
/// 但 <c>monsters: []</c> 是<u>显式合法值</u>，表示本局不刷怪。
/// </para>
/// </summary>
public sealed class HordeRules
{
	/// <summary>整局时长（秒）。</summary>
	public float DurationSeconds { get; init; }

	/// <summary>整局随机种子（任意整数，不做范围校验）。</summary>
	public int Seed { get; init; }

	/// <summary>每秒刷新数量曲线。</summary>
	public PiecewiseCurve SpawnRatePerSecond { get; init; } = new PiecewiseCurve();

	/// <summary>存活上限曲线。</summary>
	public PiecewiseCurve MaxAlive { get; init; } = new PiecewiseCurve();

	/// <summary>强度倍率曲线。</summary>
	public PiecewiseCurve PowerMul { get; init; } = new PiecewiseCurve();

	/// <summary>屏外刷新半径（米）。</summary>
	public float OffScreenRadiusMeters { get; init; }

	/// <summary>可见半径（米）。</summary>
	public float RevealRadiusMeters { get; init; }

	/// <summary>单次刷新最大尝试次数。</summary>
	public int MaxSpawnAttempts { get; init; }

	/// <summary>强度随机浮动比例，落在 [0,1]。</summary>
	public float PowerVariance { get; init; }

	/// <summary>怪物权重池。空列表是<u>合法</u>配置，含义是「本局不刷怪」。</summary>
	public IReadOnlyList<HordeMonster> Monsters { get; init; } = Array.Empty<HordeMonster>();

	/// <summary>权重之和。</summary>
	public int TotalWeight
	{
		get
		{
			int total = 0;
			for (int i = 0; i < Monsters.Count; i++)
			{
				total += Monsters[i].Weight;
			}
			return total;
		}
	}

	/// <summary>
	/// 按权重选择怪物：<paramref name="roll"/> 落在累计权重区间内即选中。
	/// 不依赖 <see cref="Random"/>，方便单测确定性。
	/// </summary>
	/// <param name="roll">取值 [0, TotalWeight)。</param>
	/// <exception cref="ArgumentOutOfRangeException">权重池为空或 roll 越界。</exception>
	public HordeMonster PickMonster(uint roll)
	{
		int total = TotalWeight;
		if (total <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(roll), "怪物权重池为空，无法选择。");
		}

		if (roll >= (uint)total)
		{
			throw new ArgumentOutOfRangeException(nameof(roll), "roll 必须落在 [0," + total + ")，实际 " + roll + "。");
		}

		int cursor = 0;
		for (int i = 0; i < Monsters.Count; i++)
		{
			cursor += Monsters[i].Weight;
			if (roll < (uint)cursor)
			{
				return Monsters[i];
			}
		}

		return Monsters[Monsters.Count - 1];
	}

	/// <summary>
	/// 从 JSON 文本解析。缺字段或类型不对一律抛中文异常，消息里带 JSON 路径。
	/// </summary>
	/// <param name="json">JSON 文本。</param>
	/// <exception cref="FormatException">JSON 非法、缺字段或字段类型不对。</exception>
	public static HordeRules Parse(string json)
	{
		JsonElement root;
		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			root = document.RootElement.Clone();
		}
		catch (JsonException ex)
		{
			throw new FormatException("群潮参数非法：JSON 解析失败 —— " + ex.Message, ex);
		}

		JsonElement run = Prop(root, string.Empty, "run");
		JsonElement curves = Prop(root, string.Empty, "curves");
		JsonElement spawn = Prop(root, string.Empty, "spawn");
		JsonElement monsters = Prop(root, string.Empty, "monsters");

		return new HordeRules
		{
			DurationSeconds = Float(run, "run", "durationSeconds"),
			Seed = Int(run, "run", "seed"),

			SpawnRatePerSecond = Curve(curves, "curves", "spawnRatePerSecond"),
			MaxAlive = Curve(curves, "curves", "maxAlive"),
			PowerMul = Curve(curves, "curves", "powerMul"),

			OffScreenRadiusMeters = Float(spawn, "spawn", "offScreenRadiusMeters"),
			RevealRadiusMeters = Float(spawn, "spawn", "revealRadiusMeters"),
			MaxSpawnAttempts = Int(spawn, "spawn", "maxSpawnAttempts"),
			PowerVariance = Float(spawn, "spawn", "powerVariance"),

			Monsters = ParseMonsters(monsters, "monsters"),
		};
	}

	/// <summary>校验参数自洽；不自洽时抛中文异常。</summary>
	/// <exception cref="InvalidOperationException">任一约束不成立。</exception>
	public void Validate()
	{
		Require(DurationSeconds > 0f, nameof(DurationSeconds) + " 必须 > 0，实际 " + DurationSeconds);

		RequireCurve(SpawnRatePerSecond, nameof(SpawnRatePerSecond));
		RequireCurve(MaxAlive, nameof(MaxAlive));
		RequireCurve(PowerMul, nameof(PowerMul));

		Require(OffScreenRadiusMeters > 0f, nameof(OffScreenRadiusMeters) + " 必须 > 0，实际 " + OffScreenRadiusMeters);
		Require(RevealRadiusMeters > 0f, nameof(RevealRadiusMeters) + " 必须 > 0，实际 " + RevealRadiusMeters);
		Require(RevealRadiusMeters < OffScreenRadiusMeters,
			nameof(RevealRadiusMeters) + "(" + RevealRadiusMeters + ") 必须小于 "
			+ nameof(OffScreenRadiusMeters) + "(" + OffScreenRadiusMeters + ")");

		Require(MaxSpawnAttempts > 0, nameof(MaxSpawnAttempts) + " 必须 > 0，实际 " + MaxSpawnAttempts);
		Require(PowerVariance >= 0f && PowerVariance <= 1f,
			nameof(PowerVariance) + " 必须落在 [0,1]，实际 " + PowerVariance);

		for (int i = 0; i < Monsters.Count; i++)
		{
			HordeMonster monster = Monsters[i];
			if (monster is null)
			{
				throw new InvalidOperationException("群潮参数非法：" + nameof(Monsters) + "[" + i + "] 不能为 null。");
			}
			Require(!string.IsNullOrWhiteSpace(monster.CharacterId),
				nameof(Monsters) + "[" + i + "].CharacterId 不能为空");
			Require(monster.Weight > 0,
				nameof(Monsters) + "[" + i + "].Weight 必须 > 0，实际 " + monster.Weight);
		}
	}

	private void RequireCurve(PiecewiseCurve curve, string name)
	{
		if (curve is null)
		{
			throw new InvalidOperationException("群潮参数非法：" + name + " 不能为 null。");
		}
		curve.Validate();
		Require(curve.LastTime >= DurationSeconds,
			name + " 末帧时间(" + curve.LastTime + ") 必须 ≥ DurationSeconds(" + DurationSeconds + ")");
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException("群潮参数非法：" + message + "。");
		}
	}

	private static PiecewiseCurve Curve(JsonElement parent, string path, string name)
	{
		string curvePath = Combine(path, name);
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.Array)
		{
			throw new FormatException("群潮参数非法：字段 " + curvePath + " 必须是 [[time,value],...] 数组。");
		}

		var keyframes = new List<(float TimeSeconds, float Value)>();
		int index = 0;
		foreach (JsonElement frame in value.EnumerateArray())
		{
			string framePath = curvePath + "[" + index + "]";
			if (frame.ValueKind != JsonValueKind.Array || frame.GetArrayLength() != 2)
			{
				throw new FormatException("群潮参数非法：字段 " + framePath + " 必须是 [time,value] 二元数组。");
			}

			float time = Number(frame[0], framePath + "[0]");
			float frameValue = Number(frame[1], framePath + "[1]");
			keyframes.Add((time, frameValue));
			index++;
		}

		return new PiecewiseCurve(keyframes.ToArray());
	}

	private static IReadOnlyList<HordeMonster> ParseMonsters(JsonElement parent, string path)
	{
		if (parent.ValueKind != JsonValueKind.Array)
		{
			throw new FormatException("群潮参数非法：字段 " + path + " 必须是数组。");
		}

		var list = new List<HordeMonster>();
		int index = 0;
		foreach (JsonElement item in parent.EnumerateArray())
		{
			string itemPath = path + "[" + index + "]";
			if (item.ValueKind != JsonValueKind.Object)
			{
				throw new FormatException("群潮参数非法：字段 " + itemPath + " 必须是对象。");
			}

			string characterId = String(item, itemPath, "characterId");
			int weight = Int(item, itemPath, "weight");
			list.Add(new HordeMonster(characterId, weight));
			index++;
		}

		return list;
	}

	private static JsonElement Prop(JsonElement parent, string path, string name)
	{
		if (parent.ValueKind != JsonValueKind.Object)
		{
			throw new FormatException("群潮参数非法：" + (path.Length == 0 ? "根" : path) + " 必须是 JSON 对象。");
		}
		if (!parent.TryGetProperty(name, out JsonElement value))
		{
			throw new FormatException("群潮参数非法：缺少字段 " + Combine(path, name) + "。");
		}
		return value;
	}

	private static int Int(JsonElement parent, string path, string name)
	{
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int result))
		{
			throw new FormatException("群潮参数非法：字段 " + Combine(path, name) + " 必须是整数。");
		}
		return result;
	}

	private static float Float(JsonElement parent, string path, string name)
	{
		return Number(Prop(parent, path, name), Combine(path, name));
	}

	private static float Number(JsonElement value, string path)
	{
		if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double result))
		{
			throw new FormatException("群潮参数非法：字段 " + path + " 必须是数字。");
		}
		return (float)result;
	}

	private static string String(JsonElement parent, string path, string name)
	{
		JsonElement value = Prop(parent, path, name);
		if (value.ValueKind != JsonValueKind.String)
		{
			throw new FormatException("群潮参数非法：字段 " + Combine(path, name) + " 必须是字符串。");
		}
		return value.GetString()!;
	}

	private static string Combine(string path, string name) => path.Length == 0 ? name : path + "." + name;
}
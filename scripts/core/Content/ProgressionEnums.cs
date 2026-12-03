namespace Game.Core.Content;

/// <summary>可选奖励类型（progression.xlsx/Options.Type）。</summary>
public enum OptionType : byte
{
	/// <summary>遗物。</summary>
	Relic = 0,

	/// <summary>升级选项。</summary>
	LevelUp = 1,

	/// <summary>装备。</summary>
	Equipment = 2,
}

/// <summary>稀有度（progression.xlsx/Options.Rarity；None = 未配置）。</summary>
public enum Rarity : byte
{
	/// <summary>未配置。</summary>
	None = 0,

	/// <summary>普通。</summary>
	Common = 1,

	/// <summary>精良。</summary>
	Uncommon = 2,

	/// <summary>稀有。</summary>
	Rare = 3,

	/// <summary>传说。</summary>
	Legendary = 4,
}
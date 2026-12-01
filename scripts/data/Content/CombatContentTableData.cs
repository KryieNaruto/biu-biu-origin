namespace Game.Data.Content;

/// <summary>
/// combat.xlsx 的 C# 镜像数据（由 tools/data_pipeline 之外的一次性脚本导出，**必须与真表逐字段一致**）。
/// <para>
/// 为什么会有这份镜像：ARCHITECTURE §4.8 规定运行期不得读 .xlsx，而 data/generated/ 至今不存在，
/// 所以运行期只能像 CharacterContentSet 那样持有一份内置副本；它的正确性由
/// CombatContentParityTests（逐单元格与真 xlsx 比对）钉住 —— 改了表不改这里，用例当场红。
/// </para>
/// </summary>
internal static class CombatContentTableData
{
    internal static readonly string[] TagsColumns =
    {
        "TagId",
        "TagIndex",
        "Tier",
        "Family",
        "Category",
        "Group",
        "BitMask",
        "Note",
    };

    internal static readonly string[][] TagsRows =
    {
        new[] { "tag.actor", "0", "Logic", "Kind", "Kind", "ObjectKind", "0", "人物/怪物" },
        new[] { "tag.weapon", "1", "Logic", "Kind", "Kind", "ObjectKind", "1", "武器" },
        new[] { "tag.projectile", "2", "Logic", "Kind", "Kind", "ObjectKind", "2", "子弹" },
        new[] { "tag.pistol", "3", "Logic", "WeaponKind", "Kind", "WeaponKind", "3", "手枪类" },
        new[] { "tag.rifle", "4", "Logic", "WeaponKind", "Kind", "WeaponKind", "4", "步枪/冲锋类" },
        new[] { "tag.bow", "5", "Logic", "WeaponKind", "Kind", "WeaponKind", "5", "弓类（蓄力）" },
        new[] { "tag.melee", "6", "Logic", "WeaponKind", "Kind", "WeaponKind", "6", "近战类" },
        new[] { "tag.homing", "7", "Logic", "ProjectileKind", "Kind", "ProjectileKind", "7", "追踪弹" },
        new[] { "tag.energy", "8", "Logic", "Element", "Element", "Element", "8", "能量元素" },
        new[] { "tag.kinetic", "9", "Logic", "Element", "Element", "Element", "9", "动能元素" },
        new[] { "tag.explosive", "10", "Logic", "Element", "Element", "Element", "10", "爆炸元素" },
        new[] { "tag.pierce", "11", "Logic", "Ability", "Kind", "Ability", "11", "穿透" },
        new[] { "tag.bounce", "12", "Logic", "Ability", "Kind", "Ability", "12", "弹跳" },
        new[] { "tag.split", "13", "Logic", "Ability", "Kind", "Ability", "13", "分裂" },
        new[] { "tag.summon", "14", "Logic", "Ability", "Kind", "Ability", "14", "召唤" },
        new[] { "tag.chain", "15", "Logic", "Ability", "Kind", "Chain", "15", "熔炉链递推" },
        new[] { "tag.volatile", "16", "Logic", "Trigger", "Trigger", "Trigger", "-1", "不稳定：不进配方字，只做规则开关" },
        new[] { "tag.common", "17", "Logic", "Rarity", "Stat", "Rarity", "-1", "普通：权重 ≥ 2 的大众货" },
        new[] { "tag.uncommon", "18", "Logic", "Rarity", "Stat", "Rarity", "-1", "精良：权重 1~2" },
        new[] { "tag.rare", "19", "Logic", "Rarity", "Stat", "Rarity", "-1", "稀有：权重 0.5~1，需要构筑才能拿到" },
        new[] { "tag.legendary", "20", "Logic", "Rarity", "Stat", "Rarity", "-1", "传说：权重 < 0.5，或表里唯一的匠人级" },
        new[] { "tag.humanoid", "21", "Logic", "Race", "Stat", "Race", "-1", "人形" },
        new[] { "tag.goblin", "22", "Logic", "Race", "Stat", "Race", "-1", "哥布林" },
        new[] { "tag.slime", "23", "Logic", "Race", "Stat", "Race", "-1", "史莱姆" },
        new[] { "tag.ogre", "24", "Logic", "Race", "Stat", "Race", "-1", "食人魔" },
        new[] { "tag.hero", "25", "Logic", "Role", "Stat", "Role", "-1", "可选英雄（图鉴人物页的入口）" },
        new[] { "tag.grunt", "26", "Logic", "Role", "Stat", "Role", "-1", "小怪：近身杂兵" },
        new[] { "tag.ranged", "27", "Logic", "Role", "Stat", "Role", "-1", "远程：会拉距离输出的敌人" },
        new[] { "tag.caster", "28", "Logic", "Role", "Stat", "Role", "-1", "施法者：靠技能/召唤，血量低" },
        new[] { "tag.elite", "29", "Logic", "Role", "Stat", "Role", "-1", "精英：高血高甲，常带独有技能" },
        new[] { "tag.assassin", "30", "Logic", "Role", "Stat", "Role", "-1", "机动型：高速 / 高会心" },
        new[] { "tag.projectile_fired", "31", "Logic", "Ability", "Ability", "Ability", "-1", "弹道攻击：靠飞出弹体打人" },
        new[] { "tag.short_range", "32", "Logic", "Ability", "Ability", "Ability", "-1", "近身范围：贴脸才能打" },
        new[] { "tag.multi_shot", "33", "Logic", "Ability", "Ability", "Ability", "-1", "连发：射速高、单发弱" },
        new[] { "tag.charge", "34", "Logic", "Ability", "Ability", "Ability", "-1", "蓄力：按住越久越强" },
        new[] { "tag.ricochet", "35", "Logic", "Ability", "Ability", "Ability", "-1", "弹射：命中后折向新目标" },
        new[] { "tag.high_damage", "36", "Logic", "Ability", "Ability", "Ability", "-1", "重击：单发伤害显著高于同费" },
        new[] { "tag.muzzle", "37", "Logic", "Effect", "Stat", "Effect", "-1", "枪口：开火瞬间" },
        new[] { "tag.hit", "38", "Logic", "Effect", "Stat", "Effect", "-1", "命中：打在受击盒上" },
        new[] { "tag.burst", "39", "Logic", "Effect", "Stat", "Effect", "-1", "爆散：范围爆开" },
        new[] { "tag.loot_ammo", "40", "Identity", "Loot", "Stat", "None", "-1", "拾取：弹药物" },
        new[] { "tag.loot_health", "41", "Identity", "Loot", "Stat", "None", "-1", "拾取：回血物" },
        new[] { "tag.loot_mana", "42", "Identity", "Loot", "Stat", "None", "-1", "拾取：回蓝物" },
        new[] { "tag.loot_coin", "43", "Identity", "Loot", "Stat", "None", "-1", "拾取：金币（钱袋/掉落钱）" },
        new[] { "tag.loot_relic", "44", "Identity", "Loot", "Stat", "None", "-1", "拾取：遗物（永久加成，肉鸽核心构筑物）" },
        new[] { "tag.loot_key", "45", "Identity", "Loot", "Stat", "None", "-1", "拾取：钥匙（开门用）" },
        new[] { "tag.attract_magnet", "46", "Identity", "Attract", "Stat", "None", "-1", "被磁铁吸引：磁铁道具按这一轴取范围" },
        new[] { "tag.attract_weapon", "47", "Identity", "Attract", "Stat", "None", "-1", "被「武器吸附」吸引：枪/弹类掉落可被特定道具吸过来" },
        new[] { "tag.attract_exp", "48", "Identity", "Attract", "Stat", "None", "-1", "被经验吸附吸引：经验球专用的磁场" },
        new[] { "tag.own_player", "49", "Identity", "Faction", "Stat", "None", "-1", "玩家所属：玩家掉落物 / 玩家召唤物" },
        new[] { "tag.own_enemy", "50", "Identity", "Faction", "Stat", "None", "-1", "敌方所属：怪物掉落物" },
        new[] { "tag.own_neutral", "51", "Identity", "Faction", "Stat", "None", "-1", "中立所属：场景道具 / 可破坏物" },
        new[] { "tag.theme_forest", "52", "Identity", "Theme", "Stat", "None", "-1", "主题：森林章节" },
        new[] { "tag.theme_dungeon", "53", "Identity", "Theme", "Stat", "None", "-1", "主题：地牢章节" },
        new[] { "tag.theme_forge", "54", "Identity", "Theme", "Stat", "None", "-1", "主题：熔炉章节（与 Aura 联动）" },
        new[] { "tag.aura_fire", "55", "Identity", "Aura", "Stat", "None", "-1", "光环：火（与 tag.explosive 共鸣）" },
        new[] { "tag.aura_ice", "56", "Identity", "Aura", "Stat", "None", "-1", "光环：冰（减速/冻结类）" },
        new[] { "tag.aura_shock", "57", "Identity", "Aura", "Stat", "None", "-1", "光环：电（连锁类，与 tag.chain 共鸣）" },
        new[] { "tag.craft_metal", "58", "Identity", "Craft", "Stat", "None", "-1", "原料：金属" },
        new[] { "tag.craft_wood", "59", "Identity", "Craft", "Stat", "None", "-1", "原料：木材" },
        new[] { "tag.craft_gem", "60", "Identity", "Craft", "Stat", "None", "-1", "原料：宝石" },
        new[] { "tag.craft_essence", "61", "Identity", "Craft", "Stat", "None", "-1", "原料：精华/液体" },
    };

    internal static readonly string[] ObjectsColumns =
    {
        "Id",
        "DisplayKey",
        "Tags",
        "Cluster",
        "ClusterWeight",
        "StatPacks",
        "Weapon",
        "Projectile",
        "Actor",
        "Effect",
        "RenderId",
        "VisualPack",
        "Radius",
        "Height",
        "Note",
    };

    internal static readonly string[][] ObjectsRows =
    {
        new[] { "player_hero", "actor.player", "tag.actor,tag.hero,tag.humanoid,tag.common,tag.projectile_fired", "actor_player", "1", "player_base;;;;", "pistol_101", "", "", "", "capsule_player", "vp_hero_humanoid", "0.45", "1.8", "玩家本体；Weapon 指向默认武器（单候选簇，独立不参与熔炉）" },
        new[] { "goblin_grunt", "actor.goblin_grunt", "tag.actor,tag.goblin,tag.humanoid,tag.common,tag.grunt,tag.short_range", "actor_goblin", "5", "goblin_base;;;;", "", "", "", "", "capsule_goblin", "vp_goblin_humanoid", "0.4", "1.2", "普通哥布林（近战，无远程武器）——最常见" },
        new[] { "goblin_archer", "actor.goblin_archer", "tag.actor,tag.bow,tag.goblin,tag.humanoid,tag.uncommon,tag.ranged,tag.projectile_fired", "actor_goblin", "2", "goblin_archer_base;;;;", "bow_201", "bullet_201", "", "", "capsule_archer", "vp_goblin_humanoid", "0.4", "1.2", "哥布林弓手：Weapon/Projectile 都有，同源拼装" },
        new[] { "goblin_shaman", "actor.goblin_shaman", "tag.actor,tag.energy,tag.goblin,tag.humanoid,tag.rare,tag.caster", "actor_goblin", "0.8", "goblin_shaman_base;;;;", "", "", "", "", "capsule_shaman", "vp_goblin_humanoid", "0.4", "1.3", "哥布林萨满：稀有精英怪（权重小）" },
        new[] { "ogre_brute", "actor.ogre_brute", "tag.actor,tag.melee,tag.ogre,tag.uncommon,tag.elite,tag.short_range,tag.high_damage", "actor_ogre", "1", "ogre_base;;;;", "club_401", "", "", "", "capsule_ogre", "vp_ogre_turret", "0.9", "2.6", "食人魔精英：近战武器（单候选簇）" },
        new[] { "slime_401", "actor.slime_401", "tag.actor,tag.split,tag.slime,tag.common,tag.grunt", "actor_slime", "3", "slime_401_base;;;;", "", "", "", "", "blob_slime", "vp_slime_skull", "0.35", "0.7", "分裂史莱姆（可被子弹喷出来 → 弹体里出怪）" },
        new[] { "slime_402", "actor.slime_402", "tag.actor,tag.split,tag.explosive,tag.slime,tag.rare,tag.grunt", "actor_slime", "1", "slime_402_base;;;;", "", "", "", "", "blob_slime_fire", "vp_slime_bomb", "0.4", "0.8", "爆炸史莱姆：稀有变种" },
        new[] { "slime_403", "actor.slime_403", "tag.actor,tag.split,tag.volatile,tag.slime,tag.legendary,tag.assassin", "actor_slime", "0.4", "slime_403_base;;;;", "", "", "", "", "blob_slime_wild", "vp_slime_skull", "0.3", "0.6", "不稳定史莱姆：极稀有" },
        new[] { "pistol_101", "item.pistol_101", "tag.weapon,tag.pistol,tag.kinetic,tag.common,tag.projectile_fired", "weapon_gun", "3", "wpn_pistol_101;;;;", "", "bullet_101", "", "", "gun_pistol", "vp_weapon_pistol", "0.1", "0.1", "玩家左键手枪——最常见" },
        new[] { "smg_102", "item.smg_102", "tag.weapon,tag.pistol,tag.kinetic,tag.pierce,tag.uncommon,tag.multi_shot,tag.projectile_fired", "weapon_gun", "1.5", "wpn_smg_102;;;;", "", "bullet_102", "", "", "gun_smg", "vp_weapon_smg", "0.1", "0.1", "冲锋枪：高速散射 + 分裂" },
        new[] { "revolver_103", "item.revolver_103", "tag.weapon,tag.pistol,tag.kinetic,tag.rare,tag.high_damage,tag.projectile_fired", "weapon_gun", "0.6", "wpn_revolver_103;;;;", "", "bullet_103", "", "", "gun_revolver", "vp_weapon_revolver", "0.1", "0.1", "左轮：稀有高伤" },
        new[] { "bow_201", "item.bow_201", "tag.weapon,tag.bow,tag.kinetic,tag.homing,tag.uncommon,tag.charge,tag.projectile_fired", "weapon_rifle", "1", "wpn_bow_201;;;;", "", "bullet_201", "", "", "bow_basic", "vp_weapon_bow", "0.1", "0.1", "弓：蓄力 + 追踪，子弹继承弓的数值" },
        new[] { "rifle_202", "item.rifle_202", "tag.weapon,tag.rifle,tag.kinetic,tag.common,tag.multi_shot,tag.projectile_fired", "weapon_rifle", "2.5", "wpn_rifle_202;;;;", "", "bullet_102", "", "", "gun_rifle", "vp_weapon_rifle", "0.1", "0.1", "突击步枪：常见长枪" },
        new[] { "sniper_203", "item.sniper_203", "tag.weapon,tag.rifle,tag.kinetic,tag.pierce,tag.rare,tag.charge,tag.high_damage,tag.projectile_fired", "weapon_rifle", "0.5", "wpn_sniper_203;;;;", "", "bullet_103", "", "", "gun_sniper", "vp_weapon_sniper", "0.1", "0.1", "狙击枪：低射速高穿透" },
        new[] { "club_401", "item.club_401", "tag.weapon,tag.melee,tag.kinetic,tag.uncommon,tag.short_range,tag.high_damage", "weapon_melee", "1", "wpn_club_401;;;;", "", "", "", "", "club_basic", "vp_weapon_club", "0.3", "0.3", "食人魔大棒：Melee 投送，不发射子弹（单候选簇）" },
        new[] { "orb_501", "item.orb_501", "tag.weapon,tag.energy,tag.summon,tag.legendary", "weapon_staff", "1", "wpn_orb_501;;;;", "", "bullet_501", "", "", "orb_staff", "vp_weapon_orb", "0.15", "0.15", "能量法球：SpawnActor 投送（打出史莱姆）（单候选簇）" },
        new[] { "bullet_101", "proj.bullet_101", "tag.projectile,tag.kinetic,tag.common", "proj_kinetic", "5", "bullet_101_base;;;;", "", "", "", "", "orb_small", "vp_proj_bullet_small", "0.05", "0.05", "手枪弹——最常见" },
        new[] { "bullet_102", "proj.bullet_102", "tag.projectile,tag.kinetic,tag.pierce,tag.bounce,tag.uncommon", "proj_kinetic", "2", "bullet_102_base;;;;", "", "", "", "", "orb_small", "vp_proj_bullet_small", "0.05", "0.05", "冲锋枪弹" },
        new[] { "bullet_103", "proj.bullet_103", "tag.projectile,tag.kinetic,tag.pierce,tag.rare,tag.high_damage", "proj_kinetic", "0.5", "bullet_103_base;;;;", "", "", "", "", "orb_heavy", "vp_proj_bullet_heavy", "0.06", "0.06", "重弹：稀有" },
        new[] { "arrow_202", "proj.arrow_202", "tag.projectile,tag.kinetic,tag.pierce,tag.legendary", "proj_kinetic", "0.2", "arrow_202_base;;;;", "bow_201", "", "", "", "arrow_pierce", "vp_proj_arrow", "0.06", "0.06", "★ 具有武器属性的子弹：Weapon=bow_201，落地后再射一发（极稀有）" },
        new[] { "bullet_201", "proj.bullet_201", "tag.projectile,tag.homing,tag.kinetic,tag.uncommon", "proj_homing", "1", "bullet_201_base;;;;", "", "", "", "", "orb_homing", "vp_proj_arrow", "0.07", "0.07", "追踪箭（被弓发射）（单候选簇）" },
        new[] { "bullet_301", "proj.bullet_301", "tag.projectile,tag.explosive,tag.summon,tag.split,tag.rare", "proj_explosive", "1", "bullet_301_base;;;;", "", "", "slime_401", "", "orb_bomb", "vp_proj_bomb", "0.12", "0.12", "★ 分裂炸弹：消散时喷出史莱姆（子弹 → 怪物）（单候选簇）" },
        new[] { "bullet_501", "proj.bullet_501", "tag.projectile,tag.energy,tag.ricochet,tag.uncommon", "proj_energy", "1", "bullet_501_base;;;;", "", "", "", "", "orb_energy", "vp_proj_energy", "0.08", "0.08", "能量弹（被法球发射）（单候选簇）" },
        new[] { "fx_muzzle_small", "fx.muzzle_small", "tag.muzzle,tag.kinetic,tag.common", "", "1", ";;;;", "", "", "", "", "fx_muzzle_small", "vp_none", "0.1", "0.1", "枪口火花（无 Kind 标签 → Capability = None）" },
        new[] { "fx_hit_spark", "fx.hit_spark", "tag.hit,tag.kinetic,tag.common", "", "1", ";;;;", "", "", "", "", "fx_hit_spark", "vp_none", "0.1", "0.1", "命中火花" },
        new[] { "fx_bomb_burst", "fx.bomb_burst", "tag.burst,tag.kinetic,tag.uncommon", "", "1", ";;;;", "", "", "", "", "fx_bomb_burst", "vp_none", "0.6", "0.6", "爆炸爆散" },
    };

    internal static readonly string[] WeaponsColumns =
    {
        "Id",
        "ObjectId",
        "Trigger",
        "Delivery",
        "Aim",
        "FireInterval",
        "BaseDamage",
        "ProjectileSpeed",
        "Range",
        "SpreadDeg",
        "Count",
        "Pierce",
        "Bounce",
        "Knockback",
        "Recoil",
        "HitRadius",
        "Lifetime",
        "ChargeTime",
        "WindupTime",
        "ActiveTime",
        "RecoveryTime",
        "ProjectileRef",
        "ActorRef",
        "EffectRef",
        "DamageType",
        "TeamLayer",
        "InheritWeaponStats",
        "ChainDepthLimit",
        "ChainShrink",
        "Recipe",
        "Note",
        "ImpactEffect",
    };

    internal static readonly string[][] WeaponsRows =
    {
        new[] { "pistol_101", "pistol_101", "Semi", "Projectile", "AimPoint", "wstat:WeaponFireRate(0.12)", "wstat:WeaponDamage(10)", "wstat:WeaponProjectileSpeed(25)", "wstat:WeaponRange(18)", "rand:2+0.5", "1", "0", "0", "2", "1", "0.05", "2.0", "0", "0.02", "0", "0.05", "bullet_101", "", "fx_muzzle_small", "Kinetic", "Player", "TRUE", "2", "0.85", "tag.pistol|tag.pistol|tag.kinetic|tag.pierce|tag.kinetic|tag.pistol|tag.kinetic|tag.pistol", "玩家左键：点射（全部数值走武器数值包，改表即改手感）", "fx_impact_light" },
        new[] { "smg_102", "smg_102", "Auto", "Projectile", "RandomSpread", "0.06", "6", "22", "16", "rand:3+0.5", "1", "2", "0", "0.5", "1", "0.5", "0.04", "1.2", "0.015", "0", "0.03", "bullet_102", "", "fx_muzzle_small", "Kinetic", "Player", "TRUE", "2", "0.8", "tag.rifle|tag.rifle|tag.kinetic|tag.split|tag.pierce|tag.kinetic|tag.bounce|tag.rifle", "冲锋枪：扫射 + 穿透 2", "fx_impact_light" },
        new[] { "bow_201", "bow_201", "Charge", "Projectile", "AimLock", "1.0", "18", "30", "20", "0", "1", "0", "0", "5", "1", "0", "0.07", "3.0", "0.20", "0", "0.30", "bullet_201", "", "", "Kinetic", "Enemy", "FALSE", "3", "0.75", "tag.bow|tag.bow|tag.homing|tag.chain|tag.homing|tag.bow|tag.pierce|tag.homing", "弓：蓄力 + 追踪，子弹继承弓的数值", "fx_impact_light" },
        new[] { "club_401", "club_401", "Semi", "Melee", "Forward", "1.6", "rand:24+0.15", "0", "2.4", "rand:10+0.3", "1", "0", "0", "8", "2", "1.2", "0.25", "0", "0.35", "0.15", "0.45", "", "", "fx_hit_spark", "Kinetic", "Enemy", "FALSE", "1", "1", "", "食人魔大棒：近战挥击（不发射子弹，Recipe 空 = 不进熔炉）", "fx_impact_heavy" },
        new[] { "orb_501", "orb_501", "Semi", "SpawnActor", "AimPoint", "2.2", "flags:tag.split", "12", "22", "0", "1", "0", "0", "0", "0", "0.8", "8.0", "0", "0.30", "0", "0.40", "", "slime_401", "", "Energy", "Enemy", "FALSE", "2", "0.9", "tag.energy|tag.energy|tag.summon|tag.split|tag.summon|tag.energy|tag.summon|tag.energy", "法球：伤害 = 是否带 tag.split（位矩阵 → 数值），投送方式 = 直接生成怪物", "" },
        new[] { "revolver_103", "revolver_103", "Semi", "Projectile", "AimPoint", "wstat:WeaponFireRate(0.55)", "wstat:WeaponDamage(22)", "wstat:WeaponProjectileSpeed(32)", "wstat:WeaponRange(22)", "rand:1+0.5", "1", "0", "0", "3", "2", "0.06", "2.4", "0", "0.05", "0", "0.15", "bullet_103", "", "fx_muzzle_small", "Kinetic", "Player", "TRUE", "2", "0.85", "tag.pistol|tag.pistol|tag.kinetic|tag.pierce|tag.kinetic|tag.pistol|tag.kinetic|tag.pistol", "左轮：同簇 weapon_gun 的稀有变体（权重 0.6）", "fx_impact_heavy" },
        new[] { "rifle_202", "rifle_202", "Auto", "Projectile", "RandomSpread", "wstat:WeaponFireRate(0.14)", "wstat:WeaponDamage(12)", "wstat:WeaponProjectileSpeed(28)", "wstat:WeaponRange(24)", "rand:2+0.5", "1", "0", "0", "1", "1", "0.05", "2.0", "0", "0.03", "0", "0.05", "bullet_102", "", "fx_muzzle_small", "Kinetic", "Player", "TRUE", "2", "0.85", "tag.rifle|tag.rifle|tag.kinetic|tag.pierce|tag.kinetic|tag.rifle|tag.kinetic|tag.rifle", "突击步枪：同簇 weapon_rifle 的常见变体（权重 2.5）", "fx_impact_light" },
        new[] { "sniper_203", "sniper_203", "Charge", "Projectile", "AimLock", "wstat:WeaponFireRate(1.4)", "wstat:WeaponDamage(40)", "wstat:WeaponProjectileSpeed(45)", "wstat:WeaponRange(40)", "0", "1", "3", "0", "4", "3", "0.06", "2.6", "1.2", "0.20", "0", "0.30", "bullet_103", "", "fx_muzzle_small", "Kinetic", "Player", "TRUE", "2", "0.85", "tag.rifle|tag.rifle|tag.kinetic|tag.pierce|tag.kinetic|tag.rifle|tag.kinetic|tag.rifle", "狙击枪：同簇 weapon_rifle 的稀有变体（权重 0.5）", "fx_impact_heavy" },
    };

    internal static readonly string[] ProjectilesColumns =
    {
        "Id",
        "ObjectId",
        "Motion",
        "HitPolicy",
        "OnExpire",
        "Speed",
        "Radius",
        "Lifetime",
        "Damage",
        "Pierce",
        "Bounce",
        "Gravity",
        "HomingTurn",
        "OnHitProjectile",
        "OnHitActor",
        "OnExpireProjectile",
        "OnExpireActor",
        "MaxChainDepth",
        "Recipe",
        "Note",
    };

    internal static readonly string[][] ProjectilesRows =
    {
        new[] { "proj_bullet_101", "bullet_101", "Straight", "Single", "None", "wstat:WeaponProjectileSpeed(25)", "0.05", "2.0", "6", "0", "0", "0", "0", "", "", "", "", "2", "tag.kinetic|tag.pierce|tag.kinetic|tag.pierce|tag.kinetic|tag.pierce|tag.kinetic|tag.pierce", "手枪弹（wstat 缺省时回落 25 弹速）" },
        new[] { "proj_bullet_102", "bullet_102", "Straight", "Pierce", "None", "22", "0.05", "1.2", "4", "2", "0", "0", "0", "", "", "", "", "2", "tag.kinetic|tag.pierce|tag.bounce|tag.kinetic|tag.pierce|tag.bounce|tag.kinetic|tag.pierce", "冲锋枪弹：穿透 2" },
        new[] { "proj_bullet_103", "bullet_103", "Straight", "Pierce", "None", "32", "0.06", "2.4", "14", "1", "0", "0", "0", "", "", "", "", "2", "tag.kinetic|tag.pierce|tag.kinetic|tag.pierce|tag.kinetic|tag.pierce|tag.kinetic|tag.pierce", "重弹：同簇 proj_kinetic 的稀有变体（权重 0.5）" },
        new[] { "proj_bullet_201", "bullet_201", "Homing", "Single", "None", "30", "0.07", "3.0", "18", "0", "0", "0", "rand:180+0.25", "", "", "", "", "3", "tag.homing|tag.kinetic|tag.chain|tag.homing|tag.kinetic|tag.chain|tag.homing|tag.kinetic", "追踪箭：继承弓的数值" },
        new[] { "proj_bomb_301", "bullet_301", "Falling", "Explode", "SpawnActor", "14", "0.12", "1.6", "rand:20+0.3", "0", "0", "9.8", "0", "", "", "", "slime_401", "2", "tag.explosive|tag.split|tag.summon|tag.explosive|tag.split|tag.summon|tag.explosive|tag.split", "★ 炸弹消散时喷出史莱姆" },
        new[] { "proj_arrow_202", "arrow_202", "Straight", "Pierce", "SpawnProjectile", "38", "0.06", "1.0", "wstat:WeaponDamage(12)", "3", "0", "0", "0", "", "", "bullet_201", "", "3", "tag.kinetic|tag.pierce|tag.chain|tag.kinetic|tag.pierce|tag.chain|tag.kinetic|tag.pierce", "★ 带武器属性的子弹：消散后再射一发追踪箭" },
        new[] { "proj_bullet_501", "bullet_501", "Wave", "Chain", "SpawnEffect", "wstat:ProjectileHomingSpeed(12)", "0.08", "1.8", "rand:8+0.25", "0", "0", "0", "0", "", "", "", "", "2", "tag.energy|tag.chain|tag.energy|tag.chain|tag.energy|tag.chain|tag.energy|tag.chain", "能量弹：伤害随熔炉链深增长" },
    };

    internal static readonly string[] EffectsColumns =
    {
        "Id",
        "ObjectId",
        "Lifetime",
        "HitStopMs",
        "ShakeIntensity",
        "Note",
    };

    internal static readonly string[][] EffectsRows =
    {
        new[] { "fx_impact_light", "fx_hit_spark", "0.25", "25", "0.15", "普通命中火花（手枪/步枪/弓）" },
        new[] { "fx_impact_heavy", "fx_hit_spark", "0.35", "60", "0.35", "重击命中（左轮/狙击/近战）" },
    };

}

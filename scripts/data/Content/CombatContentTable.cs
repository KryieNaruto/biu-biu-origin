using System;
using Game.Core.Content;

namespace Game.Data.Content;

/// <summary>
/// <b>combat 内容源的运行期唯一入口</b>：把四张表的 C# 镜像绑成 <see cref="ContentSet"/>，
/// 并在同一个对象里把 <see cref="ContentIndex"/> 建好注册完（ARCHITECTURE §26.11 A'）。
/// <para>
/// <b>为什么放在 <c>scripts/data/Content/</c> 而不是 <c>scripts/host/</c></b>：
/// <c>tests/BiuBiuOrigin.Tests.csproj</c> **不编译 <c>scripts/host/**</c>**，
/// 放进 host 就等于"抽了但一行都测不到" —— 本轮已经因此出过两次"数据对、接线错、测试全绿"的事故
/// （见 captain 的阻断确认）。本文件不 <c>using Godot</c>，是纯数据，测试工程直接编译。
/// </para>
/// <para>
/// <b>为什么是"内置镜像"而不是读 xlsx</b>：ARCH §4.8 第 1 条明文「运行期代码不得读取 <c>.xlsx</c>」，
/// 而 <c>data/generated/</c> 至今不存在（ARCH §4.1 现状）。所以运行期只能像
/// <c>CharacterContentSet</c> 那样持有一份内置副本；它与真表的**逐单元格一致性**由
/// <c>CombatContentParityTests</c> 钉住 —— 只改 xlsx 不改镜像，用例当场红。
/// 等 <c>xlsx → data/generated/</c> 生成器落地后，本类换成"读生成物"即可，调用方一行不改
/// （§4.9 已登记该欠账）。
/// </para>
/// <para>
/// <b>失败怎么办</b>（captain 裁定 3）：<see cref="Build"/> 遇到数据错误**抛 <see cref="ContentException"/>**，
/// 不降级、不"少注册几个物件"。数据错误必须当场炸给改表的人，而不是让它在运行期表现为"某颗子弹不存在"。
/// </para>
/// </summary>
public sealed class CombatContentTable
{
    private readonly ContentSet _set;

    private CombatContentTable(ContentSet set)
    {
        _set = set;
        Index = new ContentIndex { Name = "combat" };
        // 编址必须**完整**：物件、武器、子弹各自建索引之后，装配期才能把 ContentRef 翻译成槽位号。
        // 顺序有意义：物件先登记（物件会顺手登记它携带的契约），再把"没有物件引用"的契约补登记
        // —— 这段顺序与 ContentBinder 内部的收口逻辑一致，这里只是把结果搬进运行期索引。
        for (int i = 0; i < set.Index.ObjectCount; i++)
        {
            ObjectArchetype? archetype = set.Index.GetObject(i);
            if (archetype is not null)
            {
                Index.RegisterObject(archetype);
            }
        }
        for (int i = 0; i < set.Index.WeaponCount; i++)
        {
            WeaponContract? weapon = set.Index.GetWeapon(i);
            if (weapon is not null && Index.WeaponSlotOf(weapon.DefId) == ContentIndex.NoneSlot)
            {
                Index.RegisterWeapon(weapon);
            }
        }
        for (int i = 0; i < set.Index.ProjectileCount; i++)
        {
            ProjectileContract? projectile = set.Index.GetProjectile(i);
            if (projectile is not null && Index.ProjectileSlotOf(projectile.DefId) == ContentIndex.NoneSlot)
            {
                Index.RegisterProjectile(projectile);
            }
        }
        for (int i = 0; i < set.Index.EffectCount; i++)
        {
            EffectContract? effect = set.Index.GetEffect(i);
            if (effect is not null && Index.EffectSlotOf(effect.DefId) == ContentIndex.NoneSlot)
            {
                Index.RegisterEffect(effect);
            }
        }
    }

    /// <summary>运行期内容索引（物件 / 武器 / 子弹 / 命中特效四张编址表，热路径只做数组下标）。</summary>
    public ContentIndex Index { get; }

    /// <summary>绑定结果（规则值、位矩阵、熔炉簇都在这上面）。</summary>
    public ContentSet Set => _set;

    /// <summary>
    /// 构建运行期内容源（**唯一创建点**）。数据错误抛 <see cref="ContentException"/>。
    /// </summary>
    public static CombatContentTable Build()
    {
        ContentSet set = ContentBinder.BuildFrom(
            Table("Tags", CombatContentTableData.TagsColumns, CombatContentTableData.TagsRows),
            Table("Objects", CombatContentTableData.ObjectsColumns, CombatContentTableData.ObjectsRows),
            Table("Weapons", CombatContentTableData.WeaponsColumns, CombatContentTableData.WeaponsRows),
            Table("Projectiles", CombatContentTableData.ProjectilesColumns, CombatContentTableData.ProjectilesRows),
            effects: Table("Effects", CombatContentTableData.EffectsColumns, CombatContentTableData.EffectsRows));
        return new CombatContentTable(set);
    }

    /// <summary>
    /// 把一份「列名 + 字符串行」的镜像数据包成 <see cref="ContentTable"/>（行号从 5 起，与 Excel 的真实行号对齐）。
    /// <para>行号对齐很关键：绑定器报错会带上「第 N 行」，那 N 必须就是策划在 Excel 里看到的行号。</para>
    /// </summary>
    internal static ContentTable Table(string name, string[] columns, string[][] rows)
    {
        if (columns is null || rows is null)
        {
            throw new ArgumentNullException(nameof(columns), "镜像数据的列定义与行数据都不能为 null。");
        }

        var contentRows = new ContentRow[rows.Length];
        for (int r = 0; r < rows.Length; r++)
        {
            string[] cells = rows[r];
            if (cells.Length != columns.Length)
            {
                throw new ContentException(string.Concat(
                    "combat 镜像表 '", name, "' 第 ", (r + FirstDataRow).ToString(),
                    " 行的列数（", cells.Length.ToString(), "）与表头（", columns.Length.ToString(), "）不一致。"));
            }
            var map = new System.Collections.Generic.Dictionary<string, string>(columns.Length, StringComparer.Ordinal);
            for (int c = 0; c < columns.Length; c++)
            {
                map[columns[c]] = cells[c];
            }
            contentRows[r] = new ContentRow(name, r + FirstDataRow, map);
        }
        return new ContentTable(name, columns, contentRows);
    }

    /// <summary>Excel 第一个数据行（四行表头 + <c>#data</c> 标记之后）。</summary>
    internal const int FirstDataRow = 6; // arch-ok: 表结构常量（Excel 行号偏移），不是玩法数值
}

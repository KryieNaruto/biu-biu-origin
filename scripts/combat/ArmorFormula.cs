using Game.Core;

namespace Game.Combat;

/// <summary>
/// <b>护甲减伤的唯一实现</b>（ARCH §26.12-B1：HUD 与伤害结算必须调同一个纯函数）。
/// <para>
/// <b>为什么要抽成一个纯函数</b>：搬迁前 HUD 的 <c>CharacterSession.BuildHudSnapshot</c> 自己算了一遍
/// <c>armor/(armor+k)</c>，而伤害结算（当时还不存在）若另写一遍，两者迟早分叉 ——
/// 症状是"面板显示减伤 5.7%，实际打上去扣的是全伤害"，而且两份代码各自看都对。
/// 收成一个函数后，"减伤多少"全工程只有一个答案。
/// </para>
/// <para>
/// <b>为什么用 <c>armor/(armor+K)</c> 而不是 <c>armor/(armor+100)</c></b>：100 是某个角色的数据，
/// 不是规则。K 作为 <see cref="StatId.ArmorK"/> 从数值包里读（每个角色可以有不同的软化常数），
/// 代码里不出现任何数值（规则4）。
/// </para>
/// </summary>
public static class ArmorFormula
{
    /// <summary>
    /// 护甲减伤比例（0..1）：<c>armor / (armor + k)</c>。
    /// <para>分母为 0（两侧都没声明）时视为无减伤，而不是除零。</para>
    /// </summary>
    /// <param name="armor">护甲值（<see cref="StatId.Armor"/>）。负值按 0 处理（不产生"反伤"）。</param>
    /// <param name="armorK">软化常数（<see cref="StatId.ArmorK"/>）：护甲 = K 时正好减伤 50%。</param>
    public static float Reduction(float armor, float armorK)
    {
        if (armor <= 0f || armorK <= 0f)
        {
            return 0f;
        }
        return armor / (armor + armorK);
    }

    /// <summary>扣掉护甲之后实际落在血量上的伤害（<paramref name="raw"/> ≤ 0 时返回 0）。</summary>
    public static float Apply(float raw, float armor, float armorK)
    {
        if (raw <= 0f)
        {
            return 0f;
        }
        return raw * (1f - Reduction(armor, armorK));
    }
}

using System;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Content;
using Game.Data;
using Game.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// **统一词条模型**（T153 / CONTENT_LAYERS.md §2）：<c>progression.xlsx / Affixes</c> 是唯一词条表，
	/// 按 <c>ActionKind</c> 分成两个互斥的消费方 ——
	/// <c>ModifyStat</c> 进被动折叠（<see cref="ProgressionContentTable"/>），
	/// 行为词条（SpawnActor / SpawnProjectile / Heal / Knockback）进触发索引（<see cref="ContentBinder"/>）。
	/// <para>
	/// 两条验收：① 同一张表被两边各取所需，且互不越界；② <c>AffixLinks</c> 指向被动词条时必须在绑定期
	/// 抛中文异常，而不是静默挂上一个永远不会触发的词条。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class AffixModelUnificationTests
	{
		private const float Tolerance = 1e-6f;

		/// <summary>
		/// 统一表的两条消费路径：ModifyStat 只进被动折叠表，行为词条只进触发索引；
		/// 折叠只吃被动词条，<c>DamageMul=1.0</c> + <c>affix_belief(0.2)</c> = 1.2。
		/// </summary>
		[TestMethod]
		public void UnifiedTable_ModifyStatFolds_BehaviorTriggers()
		{
			ProgressionContentTable progression = ProgressionContentTable.Build();

			Assert.IsTrue(progression.TryGetAffix("affix_belief", out AffixContent belief),
				"被动词条 affix_belief 必须进入被动折叠表。");
			Assert.AreEqual(StatId.DamageMul, belief.StatId);
			Assert.AreEqual(0.2f, belief.Value, Tolerance);

			Assert.IsFalse(progression.TryGetAffix("affix_expire_spawn_slime", out _),
				"行为词条不得进入被动折叠表");

			CombatContentTable combat = CombatContentTable.Build();
			Assert.IsGreaterThanOrEqualTo(0, combat.Index.AffixSlotOf("affix_expire_spawn_slime"),
				"行为词条必须进入触发索引");
			Assert.IsLessThan(0, combat.Index.AffixSlotOf("affix_belief"),
				"ModifyStat 词条不应进入行为索引");

			var view = new FixedView();
			IReadOnlyStatView folded = AffixFold.Apply(
				view,
				new[] { new AffixEntry(belief.StatId, belief.Value) });

			Assert.AreEqual(1.2f, folded.Get(StatId.DamageMul), Tolerance);
		}

		/// <summary>
		/// <c>AffixLinks</c> 只服务行为词条：挂一条 <c>ModifyStat</c> 必须在绑定期抛中文异常，
		/// 消息要同时说清「ModifyStat」和「不能挂到行为宿主」。
		/// </summary>
		[TestMethod]
		public void AffixLinkToModifyStat_ThrowsChinese()
		{
			GeneratedContentSet generated = GeneratedContentSet.Load(GeneratedContentSet.DefaultDirectory());

			ContentTable tags = CombatContentTable.Table(generated.RequireSheet("combat", "Tags"));
			ContentTable objects = CombatContentTable.Table(generated.RequireSheet("combat", "Objects"));
			ContentTable weapons = CombatContentTable.Table(generated.RequireSheet("combat", "Weapons"));
			ContentTable projectiles = CombatContentTable.Table(generated.RequireSheet("combat", "Projectiles"));
			ContentTable effects = CombatContentTable.Table(generated.RequireSheet("combat", "Effects"));
			ContentTable affixes = CombatContentTable.Table(generated.RequireSheet("progression", "Affixes"));

			ContentTable links = CombatContentTable.Table(
				"AffixLinks",
				new[] { "OwnerKind", "OwnerId", "Slot", "AffixId", "Note" },
				new[] { new[] { "Projectile", "proj_bullet_501", "0", "affix_belief", "故意挂错" } });

			ContentException error = Assert.ThrowsExactly<ContentException>(() =>
				ContentBinder.BuildFrom(tags, objects, weapons, projectiles,
					effects: effects, affixes: affixes, affixLinks: links));
			StringAssert.Contains(error.Message, "ModifyStat");
			StringAssert.Contains(error.Message, "不能挂到行为宿主");
		}

		/// <summary>最小只读视图：<c>DamageMul</c> 基底 1.0，其余属性为 0。</summary>
		private sealed class FixedView : IReadOnlyStatView
		{
			public int Version => 0;

			public float Get(StatId id) => id == StatId.DamageMul ? 1f : 0f;

			public bool Has(StatId id) => id == StatId.DamageMul;

			public float GetLayerValue(StatLayer layer, StatId id) => Get(id);
		}
	}
}
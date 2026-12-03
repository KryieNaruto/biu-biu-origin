using System;
using System.Collections.Generic;
using Game.Combat;
using Game.Core;
using Game.Core.Skills;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// T210 收口的三条最小可失败断言：
	/// <list type="number">
	/// <item>每个数值包（每层）恰好 16 行，且每一行的 StatId 都在用户清单内；</item>
	/// <item>法力系统不再存在（<see cref="ISkill"/> / <see cref="SkillContext"/> 上没有任何法力成员）；</item>
	/// <item>三抗不参与伤害（默认修正链里没有抗性环节）。</item>
	/// </list>
	/// <para>
	/// <b>为什么用反射/数据而不是直接引用</b>：这些成员在 T210 之后应当**不存在**，
	/// 直接引用会让测试无法编译；而用名字/链扫描，则能在「有人加回来」时以明确的断言失败呈现。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class StatPackContractTests
	{
		/// <summary>用户清单（16 项）。</summary>
		private static readonly StatId[] Contract =
		{
			StatId.HpMax, StatId.HurtInvulnTime,
			StatId.MoveSpeed, StatId.MoveSpeedMul,
			StatId.Damage, StatId.DamageMul, StatId.CritChance, StatId.CritMultiplier,
			StatId.Armor, StatId.ArmorK, StatId.Luck, StatId.LuckMul,
			StatId.KnockbackResist, StatId.DamageBonusMul, StatId.KnockbackPower,
			StatId.MagazineSizeAdd,
		};

		[TestMethod]
		public void EveryStatPackLayer_HasExactlySixteenRows_AndOnlyContractStats()
		{
			CharacterContentSet content = new CharacterContentSet().BuildBuiltinV1();
			var expected = new HashSet<StatId>(Contract);
			int layers = 0;

			foreach (string packId in content.StatPacksIds())
			{
				StatPackageLayer? layer = content.StatPacks.Find(packId);
				Assert.IsNotNull(layer, $"数值包「{packId}」登记后按 id 查不到");

				Assert.AreEqual(16, layer!.Count,
					$"数值包「{packId}」必须恰好 16 行（T210/T221 收口），实际 {layer.Count} 行");

				for (int i = 0; i < layer.Count; i++)
				{
					StatId stat = layer.StatAt(i);
					Assert.IsTrue(expected.Contains(stat),
						$"数值包「{packId}」含清单外属性 {stat}：清单外 StatId 必须从数据里清零");
				}

				layers++;
			}

			Assert.IsTrue(layers > 0, "至少要有一个数值包（否则断言是空转的）");
		}

		[TestMethod]
		public void ManaSystem_IsGone_FromSkillContractAndCastContext()
		{
			// 技能契约不再有「法力消耗」这个维度。
			Assert.IsNull(typeof(ISkill).GetProperty("ManaCost"),
				"ISkill.ManaCost 必须删除：法力系统已按常量收口，技能只剩冷却/槽位/种类");

			// 施放上下文不再镜像法力当前值，也不再有 HasMana 之类门控入口。
			AssertNoMemberNamed(typeof(SkillContext), "Mana", "SkillContext");

			// StatId 里也不再有法力/耐力成员。
			foreach (string name in new[] { "Mana", "ManaMax", "ManaRegenPerSec", "Stamina", "StaminaMax", "StaminaRegenPerSec" })
			{
				Assert.IsFalse(Enum.TryParse(name, ignoreCase: false, out StatId _),
					$"StatId 仍含 {name}：法力/耐力已删除");
			}
		}

		[TestMethod]
		public void ThreeResistances_DoNotParticipateInDamage()
		{
			// 默认修正链只应剩「暴击快照 → 护甲」；出现任何抗性环节都说明三抗又参与结算了。
			IReadOnlyList<IDamageModifier> chain = DamageModifiers.Default;
			Assert.AreEqual(2, chain.Count,
				"默认伤害修正链必须只剩暴击快照与护甲两项（T210 起三抗不参与伤害）");

			foreach (IDamageModifier modifier in chain)
			{
				Assert.IsFalse(modifier.GetType().Name.Contains("Resist", StringComparison.Ordinal),
					$"伤害修正链含抗性环节 {modifier.GetType().Name}：三抗不得参与伤害结算");
			}

			foreach (string name in new[] { "ResistKinetic", "ResistEnergy", "ResistFire" })
			{
				Assert.IsFalse(Enum.TryParse(name, ignoreCase: false, out StatId _),
					$"StatId 仍含 {name}：三抗属性必须从枚举删除");
			}
		}

		/// <summary>类型上不得有任何名字含 <paramref name="fragment"/> 的字段/属性/方法。</summary>
		private static void AssertNoMemberNamed(Type type, string fragment, string label)
		{
			foreach (System.Reflection.FieldInfo field in type.GetFields())
			{
				Assert.IsFalse(field.Name.Contains(fragment, StringComparison.Ordinal),
					$"{label}.{field.Name} 仍在：{fragment} 相关成员必须删除");
			}
			foreach (System.Reflection.PropertyInfo property in type.GetProperties())
			{
				Assert.IsFalse(property.Name.Contains(fragment, StringComparison.Ordinal),
					$"{label}.{property.Name} 仍在：{fragment} 相关成员必须删除");
			}
			foreach (System.Reflection.MethodInfo method in type.GetMethods())
			{
				Assert.IsFalse(method.Name.Contains(fragment, StringComparison.Ordinal),
					$"{label}.{method.Name}() 仍在：{fragment} 相关成员必须删除");
			}
		}
	}
}
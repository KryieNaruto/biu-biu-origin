using System;
using System.Collections.Generic;
using Game.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Content
{
	/// <summary>
	/// <see cref="StatId"/> 的 T210 契约回归组：枚举只剩 <see cref="StatId.None"/> + 用户清单里的 16 个属性。
	/// <para>
	/// <b>为什么改成「精确清单」而不是继续维护号段</b>：T210 起用户裁定「清单外直接删功能」，
	/// 号段纪律只在<u>新增</u>时仍适用（新成员从 <see cref="StatIdRanges.AppendStart"/> 之上加），
	/// 但既有成员的集合本身已成为必须逐项钉住的契约。少一个成员，运行期会静默读成 0；
	/// 多一个成员，就说明有人又把清单外的东西加了回来。
	/// </para>
	/// <para>
	/// 本组只做「枚举形状」的断言；「每个数值包恰好 16 行」与「法力系统已删」在
	/// <see cref="StatPackContractTests"/> 里用数据/反射钉住。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class StatIdAppendZoneTests
	{
		/// <summary>用户清单：16 个可调属性。顺序按号段升序，便于人眼核对。</summary>
		private static readonly StatId[] Contract =
		{
			StatId.HpMax, StatId.HurtInvulnTime,
			StatId.MoveSpeed, StatId.MoveSpeedMul,
			StatId.Damage, StatId.DamageMul, StatId.CritChance, StatId.CritMultiplier,
			StatId.Armor, StatId.ArmorK, StatId.Luck, StatId.LuckMul,
			StatId.KnockbackResist, StatId.DamageBonusMul, StatId.KnockbackPower,
			StatId.MagazineSizeAdd,
		};

		/// <summary>清单外已经删除的成员名（含大小写敏感的原成员名）。</summary>
		private static readonly string[] DeletedNames =
		{
			"Hp", "ArmorFlat", "Mana", "ManaMax", "ManaRegenPerSec",
			"Stamina", "StaminaMax", "StaminaRegenPerSec",
			"Strength", "StrengthMul", "Dexterity", "DexterityMul",
			"WeaponFireRate", "WeaponDamage", "WeaponProjectileSpeed", "WeaponProjectileCount",
			"WeaponSpread", "WeaponRange", "WeaponPierce", "WeaponKnockback", "WeaponRecoil",
			"WeaponChargeTime", "WeaponCritChance", "WeaponCritMultiplier",
			"ProjectileLifeTime", "ProjectileRadius", "ProjectileBounce",
			"ProjectileHomingSpeed", "ProjectileGravity",
			"AiAimHeight", "AiReactionTime", "AiTargetMemory", "AimRange",
			"PreferredRange", "SeparationRadius", "MoveAccelTime", "TurnResponseTime",
			"DashDuration", "DashSpeedMul", "CorpseDelay", "HitFlashDuration",
			"ResistKinetic", "ResistEnergy", "ResistFire", "Reserved900",
		};

		[TestMethod]
		public void Contract_HasExactlySixteenStats_PlusNone()
		{
			Assert.AreEqual(16, Contract.Length, "用户清单必须恰好 16 个属性");

			StatId[] all = Enum.GetValues<StatId>();
			Assert.AreEqual(17, all.Length,
				"StatId 应只剩 None + 16 个契约属性；多出来的成员说明清单外功能被加了回来");

			var expected = new HashSet<StatId>(Contract);
			foreach (StatId id in all)
			{
				if (id == StatId.None)
				{
					continue;
				}

				Assert.IsTrue(expected.Contains(id),
					$"StatId 含清单外成员 {id}：T210 起清单外属性一律删除，不得留在枚举里");
			}
		}

		[TestMethod]
		public void Contract_ValuesAreStableAndAscending()
		{
			// 已发布成员的数值就是它们的身份（存盘 / Excel 生成物按数值映射），List 里的值一个都不能动。
			var expected = new (StatId Id, int Value)[]
			{
				(StatId.None, 0),
				(StatId.HpMax, 2),
				(StatId.HurtInvulnTime, 8),
				(StatId.MoveSpeed, 100),
				(StatId.MoveSpeedMul, 101),
				(StatId.Damage, 200),
				(StatId.DamageMul, 201),
				(StatId.CritChance, 202),
				(StatId.CritMultiplier, 203),
				(StatId.Armor, 1003),
				(StatId.ArmorK, 1004),
				(StatId.Luck, 1012),
				(StatId.LuckMul, 1015),
				(StatId.KnockbackResist, 1061),
				(StatId.DamageBonusMul, 1068),
				(StatId.KnockbackPower, 1069),
				(StatId.MagazineSizeAdd, 1070),
			};

			int previous = -1;
			foreach ((StatId id, int value) in expected)
			{
				Assert.AreEqual(value, (int)id, $"{id} 的数值是已发布契约，不得改动");
				Assert.IsTrue(value > previous, $"{id} 的数值必须严格递增（重复数值会让两个含义重叠）");
				previous = value;
			}
		}

		[TestMethod]
		public void DeletedMembers_AreNotResurrected()
		{
			// 用字符串查而不是直接引用成员：这些名字必须**不存在**，直接引用会编译失败，
			// 而字符串查能让「有人加回来」这件事以一条可读的断言失败呈现。
			foreach (string name in DeletedNames)
			{
				Assert.IsFalse(Enum.TryParse(name, ignoreCase: false, out StatId _),
					$"StatId 仍含已删成员 {name}：T210 起清单外属性必须从枚举清零");
			}
		}

		[TestMethod]
		public void AppendZone_IsStillTheOnlyPlaceForNewStats()
		{
			// 「只加不改」的「加」部分仍然有效：新属性只能从 1000 起，已删号段永久不复用。
			int appendStart = StatIdRanges.AppendStart;
			Assert.AreEqual(1000, appendStart, "追加区起点是已发布契约，不得改动");
			Assert.AreEqual(300, StatIdRanges.ProjectileStart, "投射物号段边界是已发布契约");
			Assert.AreEqual(399, StatIdRanges.ProjectileEnd, "投射物号段边界是已发布契约");

			Assert.IsTrue(StatId.KnockbackPower.IsAppendZone(), "T210 新增的 KnockbackPower 必须落在追加区");
			Assert.AreEqual(appendStart, StatId.KnockbackPower.RangeOf(), "KnockbackPower 的号段必须判定为追加区");
			Assert.IsTrue(StatId.MagazineSizeAdd.IsAppendZone(), "T221 新增的 MagazineSizeAdd 必须落在追加区");
			Assert.AreEqual(appendStart, StatId.MagazineSizeAdd.RangeOf(), "MagazineSizeAdd 的号段必须判定为追加区");
		}
	}
}
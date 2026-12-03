using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	/// <summary>
	/// T172：训练假人从「场景里临时注册」改为「数据预设」后的三条验收。
	/// <para>
	/// 断言只落在数据上：假人必须作为 <c>test_dummy</c> 出现在 <c>characters.xlsx</c> 的镜像里，
	/// 且不带武器、外观包是 <c>vp_dummy</c>、模块含移动/瞄准 —— 证明它走的是与玩家同一条装配路径。
	/// </para>
	/// </summary>
	[TestClass]
	public sealed class DummyPresetTests
	{
		private static CharacterContentSet NewContent() => new CharacterContentSet().BuildBuiltinV1();

		[TestMethod]
		public void TestDummy_ExistsAsMonsterDefinition()
		{
			CharacterContentSet content = NewContent();

			ActorDefinition? definition = content.Definitions.Find("test_dummy");
			Assert.IsNotNull(definition, "characters.xlsx 必须有一行 test_dummy，假人才能在预设编辑器里出现");
			Assert.AreEqual(ActorKind.Monster, definition!.Kind, "假人必须归入怪物行列");
		}

		[TestMethod]
		public void TestDummy_HasNoWeapon()
		{
			CharacterContentSet content = NewContent();

			CharacterAssemblyOf<SkillLoadout> assembly = content.Assemblies.Get("test_dummy");
			Assert.IsTrue(string.IsNullOrEmpty(assembly.WeaponDefId), "假人只站着挨打，不能带武器（否则会空射）");
		}

		[TestMethod]
		public void TestDummy_ResolvesWithVisualAndModules()
		{
			CharacterContentSet content = NewContent();

			CharacterAssemblyOf<SkillLoadout> assembly = content.Assemblies.Get("test_dummy");
			Assert.AreEqual("vp_dummy", assembly.Variant.VisualPackId);
			Assert.IsTrue(assembly.Modules.Contains("move_standard"), "假人装配必须含 move_standard");
			Assert.IsTrue(assembly.Modules.Contains("aim_cursor"), "假人装配必须含 aim_cursor");
		}
	}
}
using System;
using Game.Actor;
using Game.Core;
using Game.Core.Actors;
using Game.Core.Skills;
using Game.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Characters
{
	// ==================================================================
	// 冲刺数据侧回归（T210 后）
	// ==================================================================
	//
	// T210 删除了 DashSpeedMul / DashDuration / ManaCost，原先「数值包配了冲刺参数 →
	// 真的冲起来」的端到端用例不再成立（参数已按常量收口）。这里只保留一条**数据形状**断言：
	// 表里声明 Kind=dash 的玩家角色，其 Dash 槽必须真的登记了 dash 技能行 ——
	// 防止「数据说会冲、装配层却拿到空槽」这类静默失效。
	//
	// 冲刺的实际位移由 DashSkillTests 用手工 DashState 验证（不依赖任何被删的 StatId），
	// 常量取值由生产代码的 frozen const 负责，测试不再重复抄写具体数字。
	// ==================================================================

	[TestClass]
	public sealed class DashLoadoutRegressionTests
	{
		[TestMethod]
		public void EveryPlayerWithDashRow_HasItRegisteredInDashSlot()
		{
			var content = new CharacterContentSet().BuildBuiltinV1();
			int playersWithDash = 0;

			for (int i = 0; i < content.Definitions.Count; i++)
			{
				ActorDefinition? def = content.Definitions.Get(i);
				if (def is null || def.Control != ControlScheme.PlayerInput)
				{
					// 只扫玩家输入角色：AI 怪物的冲刺由 AI 意图驱动，不属本用例判据。
					continue;
				}

				CharacterSkillSpec? row = content.SkillRowOf(
					def.SkillLoadoutId, CharacterSkillSpecs.ToSlotNumber(SkillSlot.Dash));

				// T208：技能行不再有 Kind。Dash 槽只要有技能行，就说明该角色装配了冲刺槽；
				// 「这一行的词条动作确实是 Dash」由 Skills 表加载用例覆盖（BuildBuiltinV1 不含 Skills 表）。
				if (row is not CharacterSkillSpec dashRow)
				{
					continue;
				}

				playersWithDash++;
				Assert.IsTrue(dashRow.SkillId > 0,
					$"角色「{def.Id}」的 Dash 槽技能 id 必须 > 0（当前 {dashRow.SkillId}）");
				Assert.AreEqual((int)SkillSlot.Dash, dashRow.Slot,
					$"角色「{def.Id}」的 dash 技能行必须占 Dash 槽（当前 Slot={dashRow.Slot}）");
			}

			Assert.IsTrue(playersWithDash >= 1,
				"应当至少有一个玩家角色的 Dash 槽有技能行（first_hero）—— 冲刺是否被整体删掉了？");
		}
	}
}
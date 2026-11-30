using System;
using Game.Spawn.Rooms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BiuBiuOrigin.Tests.Rooms;

/// <summary>
/// 共享生成预设 <see cref="DungeonGenerationPreset"/> 的验收用例。
/// <para>
/// 这些用例钉住 2D 面板与 3D 场景共用同一套随机规则的契约：换场景入口不能换掉参数形状，
/// 同参数必须可复现，且种子必须把「重掷计数」算进去（否则「重新生成」按钮按了等于没按）。
/// </para>
/// </summary>
[TestClass]
public sealed class DungeonGenerationPresetTests
{
    /// <summary>滑条默认值：与 2D 面板 SliderRanges 对齐的口径。</summary>
    private const int SceneSize = 96; // arch-ok: 测试里固定面板默认滑条值，非玩法数值

    /// <summary>融合率默认百分比。</summary>
    private const int FusePercent = 50; // arch-ok: 测试里固定面板默认滑条值，非玩法数值

    /// <summary>最小随机房间数（面板 RollParams 的 lo 下界）。</summary>
    private const int MinRoomCount = 6; // arch-ok: 断言随机区间边界，与面板 RollParams 对齐

    /// <summary>最大随机房间数（面板 RollParams 的 lo 上界）。</summary>
    private const int MaxRoomCount = 10; // arch-ok: 断言随机区间边界，与面板 RollParams 对齐

    [TestMethod]
    public void For_Defaults_HasExpectedShape()
    {
        DungeonGenerationPlan plan = DungeonGenerationPreset.For(123, SceneSize, FusePercent);

        Assert.AreEqual(123, plan.Seed, "plan.Seed 应回显传入的种子");
        Assert.AreEqual(SceneSize, plan.Dungeon.GridWidth, "场景边长应等于传入值");
        Assert.AreEqual(DungeonConfig.RoomSideFloor, plan.Dungeon.RoomSideMin, "尺寸下限必须等于 10 格硬下限");
        Assert.IsTrue(
            plan.Dungeon.TargetRoomCount >= MinRoomCount && plan.Dungeon.TargetRoomCount <= MaxRoomCount,
            "随机房间数应落在 6..10");

        Assert.IsNotNull(plan.Map, "地图配置不能为 null");
        Assert.IsNotNull(plan.Props, "物件配置不能为 null");
        Assert.IsTrue(
            plan.Map.ObstacleDensity >= 0f && plan.Map.ObstacleDensity <= 1f,
            "障碍密度必须落在 [0,1]");
    }

    [TestMethod]
    public void For_SameArguments_IsDeterministic()
    {
        DungeonGenerationPlan a = DungeonGenerationPreset.For(123, SceneSize, FusePercent);
        DungeonGenerationPlan b = DungeonGenerationPreset.For(123, SceneSize, FusePercent);

        Assert.AreEqual(a.Dungeon.TargetRoomCount, b.Dungeon.TargetRoomCount, "同参数房间数必须一致");
        Assert.AreEqual(a.Dungeon.RoomCountTolerance, b.Dungeon.RoomCountTolerance, "同参数容差必须一致");
        Assert.AreEqual(a.Dungeon.RoomSideMax, b.Dungeon.RoomSideMax, "同参数尺寸上界必须一致");
        Assert.AreEqual(a.Map.ObstacleDensity, b.Map.ObstacleDensity, 0f, "同参数障碍密度必须逐位一致");
    }

    [TestMethod]
    public void MakeSeed_Reroll_ChangesSeed()
    {
        Assert.AreNotEqual(
            DungeonGenerationPreset.MakeSeed(SceneSize, FusePercent, 0),
            DungeonGenerationPreset.MakeSeed(SceneSize, FusePercent, 1),
            "重掷计数必须改变种子，否则『重新生成』按钮等于原地重算");
    }

    [TestMethod]
    public void For_SceneTooSmall_ValidateThrows()
    {
        // 10 格硬下限装不进 8×8 的网格：Validate 必须在生成前明确报错，而不是被 clamp 悄悄压扁。
        // 先取到本地再调：DungeonConfig 若是 struct，直接对属性调用会撞 CS1612。
        DungeonConfig config = DungeonGenerationPreset.For(123, 8, FusePercent).Dungeon;
        Assert.ThrowsExactly<InvalidOperationException>(() => config.Validate());
    }
}
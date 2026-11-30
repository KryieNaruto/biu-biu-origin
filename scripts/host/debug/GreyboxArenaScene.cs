using System;
using Godot;
using Game.Actor;
using Game.Core;
using Game.Core.Ecs;
using Game.Data;
using Game.Data.Content;

namespace Game.Host.Debug;

/// <summary>
/// **灰盒试验场**：模块化 blockout 场地（24m 大地面 + 1m/2m 网格线 + 高台/斜坡/台阶 + 立柱 + 掩体箱 + 人高标尺）
/// + 一个可操作人物 + 一个假人 + HUD，用于测试人物手感与特效——画面上像 TA 作品集里的灰盒关卡。
/// <para>
/// <b>边界</b>：人物 / 假人 / 出生 / 每帧推进<b>全部沿用</b> <see cref="TrainingRoomScene"/>，本类
/// <b>只换场地</b>，0 行玩法逻辑。所以调数值（血/甲/速度/伤害）仍然是改表，不是改这里。
/// </para>
/// <para>
/// 自检（无头环境唯一验收证据）：数 <c>Ground</c> 根下名字以 <c>Piece_</c> 开头的真实
/// <see cref="MeshInstance3D"/> 节点，与构建时记录的件数比对；角色 / 视图 / HUD 的取法照抄基类。
/// </para>
/// </summary>
public partial class GreyboxArenaScene : TrainingRoomScene
{
    /// <summary>场地件名统一前缀（自检按它数件）。</summary>
    private const string PiecePrefix = "Piece_";

    /// <summary>材质球命名前缀（自检单独数它们；不带 <c>Piece_</c> 前缀便于区分）。</summary>
    private const string SpherePrefix = "MaterialSphere_";

    /// <summary>自检期望的在场角色数（玩家 + 4 怪）。</summary>
    private const int ExpectedActors = 5; // arch-ok: 结构计数（玩家+4怪），自检断言用，非玩法数值

    /// <inheritdoc />
    protected override bool EnableFollowCamera => true;

    /// <summary>灰盒场的靶是会跑的怪物（AI 接管），不判「原地不动 / 挨打」——见基类注释。</summary>
    protected override bool WalkRequiresDummyChecks => false;

    /// <summary>特效挂点根节点名。</summary>
    private const string FxAnchorRoot = "FxAnchors";

    /// <summary>特效挂点分组名（自检与后续 VFX 系统按它查询）。</summary>
    private const string FxAnchorGroup = "fx_anchor";

    /// <summary>构建时实际建出的件数（自检与场景树实数比对）。</summary>
    private int _builtPieces;

    // ─────────────────────────────────────────────────────────────
    // 场地
    // ─────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public override void _Ready()
    {
        base._Ready();

        // 基类 FrameCameraToRoom 按整屋边长退到大俯视（24m 房间会退到 38m 高，人物只有几个像素）。
        // 灰盒场要同时看清人物与场地，所以基类摆完后再覆写一次：3/4 侧俯视，看向场地中心。
        // 启用跟随相机时跳过本覆写：TopDownCameraRig 每帧会接管同一把相机，覆写只会被下一帧抹掉。
        if (!EnableFollowCamera && GetNodeOrNull<Node3D>("MainCamera") is Camera3D camera)
        {
            camera.Position = new Vector3(13f, 10f, 18f); // arch-ok: 场景布局参数（相机机位）
            camera.LookAt(new Vector3(0f, 0.5f, 0f), Vector3.Up); // arch-ok: 场景布局参数（相机注视点）
            camera.Fov = 50f; // arch-ok: 场景布局参数（相机视野）
            camera.Current = true;
        }

        // 特效挂点：后续 VFX 按名字取位置（枪口 / 三个靶位命中点），不依赖假人实体是否已出生。
        Node3D anchors = new() { Name = FxAnchorRoot };
        AddChild(anchors);
        AddFxAnchor(anchors, "Muzzle", new Vector3(0f, 1.2f, 4f));            // arch-ok: 场景布局参数（玩家枪口位置）
        AddFxAnchor(anchors, "Impact_Center", new Vector3(0f, 1f, 5f));       // arch-ok: 场景布局参数（中心假人命中点）
        AddFxAnchor(anchors, "Impact_Platform", new Vector3(-6f, 2.8f, -6f)); // arch-ok: 场景布局参数（高台靶命中点）
        AddFxAnchor(anchors, "Impact_Cover", new Vector3(8f, 1f, 7.8f));      // arch-ok: 场景布局参数（掩体后靶命中点）
    }

    /// <summary>灰盒里的敌人：三个普通怪 + 一个精英，全部走与玩家相同的 ActorSpawnRequest 造人路径。</summary>
    private static readonly string[] MonsterVariantIds =
    {
        "goblin_grunt",   // 近战小怪
        "goblin_archer",  // 远程小怪
        "slime_401",      // 普通史莱姆
        "ogre_brute",     // 精英
    };

    /// <summary>怪物落点（y = 脚底）：中心空地 / 高台顶 / 掩体后 / 场地东侧。</summary>
    private static readonly Vector3[] MonsterSpots =
    {
        new(0f, 0f, 1f),    // arch-ok: 场景布局参数（怪物落点）
        new(-6f, 2f, -6f),  // arch-ok: 场景布局参数（高台顶）
        new(8f, 0f, 7.8f),  // arch-ok: 场景布局参数（掩体后）
        new(6f, 0f, 3f),    // arch-ok: 场景布局参数（东侧）
    };

    /// <inheritdoc />
    protected override Entity SpawnDummy(CharacterContentSet content)
    {
        for (int i = 0; i < MonsterVariantIds.Length; i++)
        {
            int slot = content.Definitions.SlotOf(MonsterVariantIds[i]);
            if (slot < 0)
            {
                GD.PushError("[灰盒] 内容集里没有怪物变体 '" + MonsterVariantIds[i] + "'，跳过该靶位。");
                continue;
            }
            Vector3 spot = MonsterSpots[i];
            Session?.EnqueueSpawn(new ActorSpawnRequest(
                slot,
                new System.Numerics.Vector3(spot.X, spot.Y, spot.Z),
                teamOverride: TeamId.Enemy));
        }
        return Entity.None;
    }

    /// <summary>建一个特效挂点（Marker3D），并加入 <c>fx_anchor</c> 组供自检/后续 VFX 查询。</summary>
    private static void AddFxAnchor(Node3D root, string name, Vector3 position)
    {
        Marker3D marker = new() { Name = name, Position = position };
        marker.AddToGroup(FxAnchorGroup);
        root.AddChild(marker);
    }

    /// <summary>按名字取特效挂点（<c>Muzzle</c> / <c>Impact_Center</c> / …），没有返回 null。</summary>
    public Node3D? FxAnchor(string name) => GetNodeOrNull<Node3D>(FxAnchorRoot + "/" + name);

    /// <inheritdoc />
    protected override void BuildGround()
    {
        Node3D root = new() { Name = TrainingRoomScene.GroundRootName };
        AddChild(root);

        // 同一灰度只建一次材质：56 个件复用这 8 份，避免每件 new 一份。
        StandardMaterial3D floorMat = MakeGrayMaterial(0.42f); // arch-ok: 场景布局参数（地面灰度）
        StandardMaterial3D gridMat = MakeGrayMaterial(0.18f); // arch-ok: 场景布局参数（网格线灰度）
        StandardMaterial3D wallMat = MakeGrayMaterial(0.30f); // arch-ok: 场景布局参数（墙/掩体灰度）
        StandardMaterial3D structMat = MakeGrayMaterial(0.55f); // arch-ok: 场景布局参数（高台/斜坡/台阶灰度）
        StandardMaterial3D pillarMat = MakeGrayMaterial(0.5f); // 0.5 明度（豁免）
        StandardMaterial3D crateMat = MakeGrayMaterial(0.65f); // arch-ok: 场景布局参数（掩体箱灰度）
        StandardMaterial3D rulerMat = MakeGrayMaterial(0.85f); // arch-ok: 场景布局参数（标尺灰度）
        StandardMaterial3D accentMat = MakeSolidMaterial(new Color(0.85f, 0.45f, 0.2f)); // arch-ok: 场景布局参数（标尺 1.8m 橙色）

        BuildFloor(root, floorMat);
        BuildGrid(root, gridMat);
        BuildWalls(root, wallMat);
        BuildPlatform(root, structMat);
        BuildRamp(root, structMat);
        BuildSteps(root, structMat);
        BuildPillars(root, pillarMat);
        BuildCrates(root, crateMat);
        BuildCovers(root, wallMat);
        BuildRuler(root, rulerMat, accentMat);
        BuildMaterialLab(root);
    }

    /// <summary>地板：24×0.2×24，中心 y=-0.1（顶面正好 y=0）。</summary>
    private void BuildFloor(Node3D root, StandardMaterial3D mat)
    {
        const float size = 24f; // arch-ok: 场景布局参数（地面 24m）
        const float thickness = 0.2f; // arch-ok: 场景布局参数（地面厚度）
        const float centerY = -0.1f; // arch-ok: 场景布局参数（地面中心 Y，顶面 y=0）
        AddPiece(root, PiecePrefix + "Floor", Box(size, thickness, size), new Vector3(0f, centerY, 0f), mat);
    }

    /// <summary>2m 一条网格线：X 向 11 条 + Z 向 11 条，贴在 y≈0 上（略抬升避免 z-fighting）。</summary>
    private void BuildGrid(Node3D root, StandardMaterial3D mat)
    {
        const float half = 10f; // arch-ok: 场景布局参数（网格半幅 10m）
        const float step = 2f; // arch-ok: 场景布局参数（2m 一格）
        const int count = 11; // arch-ok: 场景布局参数（-10..10 共 11 条）
        const float thin = 0.04f; // arch-ok: 场景布局参数（网格线横截面）
        const float flat = 0.02f; // arch-ok: 场景布局参数（网格线厚度）
        const float elev = 0.011f; // arch-ok: 场景布局参数（网格线离地抬升）
        const float length = 24f; // arch-ok: 场景布局参数（网格线长度）

        for (int i = 0; i < count; i++)
        {
            float p = -half + (i * step);
            AddPiece(root, PiecePrefix + "GridX_" + i.ToString("00"),
                Box(thin, flat, length), new Vector3(p, elev, 0f), mat);
            AddPiece(root, PiecePrefix + "GridZ_" + i.ToString("00"),
                Box(length, flat, thin), new Vector3(0f, elev, p), mat);
        }
    }

    /// <summary>四面墙：南北 24.3×3×0.3，东西 0.3×3×24，封住四个角。</summary>
    private void BuildWalls(Node3D root, StandardMaterial3D mat)
    {
        const float span = 24.3f; // arch-ok: 场景布局参数（南北墙长 24.3m，含转角厚度）
        const float height = 3f; // arch-ok: 场景布局参数（墙高 3m）
        const float thick = 0.3f; // arch-ok: 场景布局参数（墙厚 0.3m）
        const float offset = 12.15f; // arch-ok: 场景布局参数（墙离中心 12.15m）
        const float centerY = 1.5f; // arch-ok: 场景布局参数（墙中心高度）
        const float side = 24f; // arch-ok: 场景布局参数（东西墙长 24m）

        AddPiece(root, PiecePrefix + "Wall_N", Box(span, height, thick), new Vector3(0f, centerY, -offset), mat);
        AddPiece(root, PiecePrefix + "Wall_S", Box(span, height, thick), new Vector3(0f, centerY, offset), mat);
        AddPiece(root, PiecePrefix + "Wall_W", Box(thick, height, side), new Vector3(-offset, centerY, 0f), mat);
        AddPiece(root, PiecePrefix + "Wall_E", Box(thick, height, side), new Vector3(offset, centerY, 0f), mat);
    }

    /// <summary>中央高台：6×2×6，中心 (-6,1,-6)，顶面 y=2。</summary>
    private void BuildPlatform(Node3D root, StandardMaterial3D mat)
    {
        const float size = 6f; // arch-ok: 场景布局参数（高台 6m）
        const float height = 2f; // arch-ok: 场景布局参数（高台高 2m）
        const float x = -6f; // arch-ok: 场景布局参数（高台中心 X）
        const float z = -6f; // arch-ok: 场景布局参数（高台中心 Z）
        const float centerY = 1f;
        AddPiece(root, PiecePrefix + "Platform", Box(size, height, size), new Vector3(x, centerY, z), mat);
    }

    /// <summary>
    /// 斜坡：3×0.3×4.4721，中心 (-6,1,-1)，绕 X 轴倾斜。<b>低端朝 +Z（房间中心），高端接高台南沿 z=-3、y=2</b>。
    /// <para>
    /// 转角：<c>angle = -Atan2(rise, run)</c>，再写 <c>Rotation.X = -angle</c>（= +Atan2），
    /// 使 BoxMesh 的 +Z 端下沉、-Z 端抬起——正好低端朝房间中心、高端贴高台。
    /// </para>
    /// </summary>
    private void BuildRamp(Node3D root, StandardMaterial3D mat)
    {
        const float width = 3f; // arch-ok: 场景布局参数（斜坡宽 3m）
        const float thickness = 0.3f; // arch-ok: 场景布局参数（斜坡板厚 0.3m）
        const float run = 4f; // arch-ok: 场景布局参数（斜坡水平投影 4m）
        const float rise = 2f; // arch-ok: 场景布局参数（斜坡升高 2m）
        const float length = 4.4721f; // arch-ok: 场景布局参数（斜坡板长 sqrt(4²+2²)）
        const float x = -6f; // arch-ok: 场景布局参数（斜坡中心 X）
        const float centerY = 1f;
        const float z = -1f;
        float angle = -Mathf.Atan2(rise, run); // 取负值：配合下面的 -angle 得到正向倾角
        AddPiece(root, PiecePrefix + "Ramp", Box(width, thickness, length),
            new Vector3(x, centerY, z), mat, new Vector3(-angle, 0f, 0f));
    }

    /// <summary>
    /// 台阶：6 级，沿 Z 宽 3m、沿 X 深 0.5m（前进方向），第 0 级最靠高台、高度递减到 0。
    /// 第 i 级高度 h = 2 - i·(2/6)，中心 x = -9.25 - i·0.5，y = h/2，z = -6。
    /// </summary>
    private void BuildSteps(Node3D root, StandardMaterial3D mat)
    {
        const int count = 6; // arch-ok: 场景布局参数（6 级台阶）
        const float width = 3f; // arch-ok: 场景布局参数（台阶沿 Z 宽 3m）
        const float depth = 0.5f; // 0.5 深度（豁免）
        const float top = 2f; // arch-ok: 场景布局参数（第 0 级高度 = 高台高 2m）
        const float startX = -9.25f; // arch-ok: 场景布局参数（第 0 级中心 X）
        const float z = -6f; // arch-ok: 场景布局参数（台阶中心 Z，对齐高台）
        float stepRise = top / count;

        for (int i = 0; i < count; i++)
        {
            float h = top - (i * stepRise);
            AddPiece(root, PiecePrefix + "Step_" + i,
                Box(depth, h, width), new Vector3(startX - (i * depth), h * 0.5f, z), mat);
        }
    }

    /// <summary>四根立柱：半径 0.4、高 3 的圆柱。</summary>
    private void BuildPillars(Node3D root, StandardMaterial3D mat)
    {
        const float radius = 0.4f; // arch-ok: 场景布局参数（立柱半径 0.4m）
        const float height = 3f; // arch-ok: 场景布局参数（立柱高 3m）
        const int segments = 16; // arch-ok: 场景布局参数（立柱圆周分段）
        const float centerY = 1.5f; // arch-ok: 场景布局参数（立柱中心高度）

        Vector3[] spots =
        {
            new(6f, centerY, 6f), // arch-ok: 场景布局参数（立柱位置）
            new(6f, centerY, -6f), // arch-ok: 场景布局参数（立柱位置）
            new(0f, centerY, -8f), // arch-ok: 场景布局参数（立柱位置）
            new(-6f, centerY, 6f), // arch-ok: 场景布局参数（立柱位置）
        };
        for (int i = 0; i < spots.Length; i++)
        {
            CylinderMesh mesh = new()
            {
                TopRadius = radius,
                BottomRadius = radius,
                Height = height,
                RadialSegments = segments,
            };
            AddPiece(root, PiecePrefix + "Pillar_" + i, mesh, spots[i], mat);
        }
    }

    /// <summary>掩体箱 6 个（含一组叠放）。</summary>
    private void BuildCrates(Node3D root, StandardMaterial3D mat)
    {
        AddPiece(root, PiecePrefix + "Crate_0", Box(1f, 1f, 1f), new Vector3(4f, 0.5f, 4f), mat); // arch-ok: 场景布局参数
        AddPiece(root, PiecePrefix + "Crate_1", Box(1f, 1f, 1f), new Vector3(5.2f, 0.5f, 4f), mat); // arch-ok: 场景布局参数
        AddPiece(root, PiecePrefix + "Crate_2", Box(1f, 1f, 1f), new Vector3(4.6f, 1.5f, 4f), mat); // arch-ok: 场景布局参数（叠放在中间）
        AddPiece(root, PiecePrefix + "Crate_3", Box(1.5f, 1.5f, 1.5f), new Vector3(7f, 0.75f, -2f), mat); // arch-ok: 场景布局参数
        AddPiece(root, PiecePrefix + "Crate_4", Box(1.2f, 1.2f, 1.2f), new Vector3(3.5f, 0.6f, 8.5f), mat); // arch-ok: 场景布局参数
        AddPiece(root, PiecePrefix + "Crate_5", Box(1f, 1f, 1f), new Vector3(-2f, 0.5f, 8f), mat); // arch-ok: 场景布局参数
    }

    /// <summary>低掩体墙 2 个。</summary>
    private void BuildCovers(Node3D root, StandardMaterial3D mat)
    {
        AddPiece(root, PiecePrefix + "Cover_0", Box(3f, 1f, 0.4f), new Vector3(8f, 0.5f, 7f), mat); // arch-ok: 场景布局参数
        AddPiece(root, PiecePrefix + "Cover_1", Box(4f, 1f, 0.4f), new Vector3(-8f, 0.5f, 8f), mat); // arch-ok: 场景布局参数
    }

    /// <summary>人高标尺：立杆 + 7 条 0.25m 刻度 + 1.8m 橙色标记，位于 (10,0,10)。</summary>
    private void BuildRuler(Node3D root, StandardMaterial3D tickMat, StandardMaterial3D accentMat)
    {
        const float x = 10f; // arch-ok: 场景布局参数（标尺 X）
        const float z = 10f; // arch-ok: 场景布局参数（标尺 Z）
        const float poleHeight = 2f; // arch-ok: 场景布局参数（立杆高 2m）
        const float poleWidth = 0.12f; // arch-ok: 场景布局参数（立杆截面 0.12m）
        const int tickCount = 7; // arch-ok: 场景布局参数（0.25m 一格，共 7 格）
        const float tickStep = 0.25f; // arch-ok: 场景布局参数（刻度间距 0.25m）
        const float tickWidth = 0.6f; // arch-ok: 场景布局参数（刻度线长 0.6m）
        const float tickThin = 0.02f; // arch-ok: 场景布局参数（刻度线截面）
        const float tickOffsetX = 0.3f; // arch-ok: 场景布局参数（刻度相对立杆偏移）
        const float markY = 1.8f; // arch-ok: 场景布局参数（人高标记 1.8m）
        const float markWidth = 0.8f; // arch-ok: 场景布局参数（人高标记线长 0.8m）
        const float markThin = 0.05f; // arch-ok: 场景布局参数（人高标记截面）
        const float markOffsetX = 0.35f; // arch-ok: 场景布局参数（人高标记偏移）

        AddPiece(root, PiecePrefix + "Ruler", Box(poleWidth, poleHeight, poleWidth),
            new Vector3(x, poleHeight * 0.5f, z), tickMat);

        for (int i = 0; i < tickCount; i++)
        {
            float y = tickStep * (i + 1);
            AddPiece(root, PiecePrefix + "RulerTick_" + i, Box(tickWidth, tickThin, tickThin),
                new Vector3(x + tickOffsetX, y, z), tickMat);
        }

        AddPiece(root, PiecePrefix + "Ruler1m8", Box(markWidth, markThin, markThin),
            new Vector3(x + markOffsetX, markY, z), accentMat);
    }

    /// <summary>
    /// 材质 / 光照基准区：北侧深色背景板前摆 3×3 材质球（列 = 金属度 {0,0.5,1}、行 = 粗糙度 {0.1,0.5,0.9}），
    /// 每个球独立一份材质（不能共用，否则后写的覆盖前面的）、独立圆柱底座；再配一排金属粗糙度对照板。
    /// </summary>
    private void BuildMaterialLab(Node3D root)
    {
        StandardMaterial3D backdropMat = MakeGrayMaterial(0.18f); // arch-ok: 场景布局参数（背景板深灰）
        StandardMaterial3D baseMat = MakeGrayMaterial(0.25f); // arch-ok: 场景布局参数（球底座灰度）

        // 深色背景板：板面在 z -10.5..-10.3，球列全在其前方（z -9.6..-6.8）。
        AddPiece(root, PiecePrefix + "MaterialBackdrop", Box(8f, 3f, 0.2f), // arch-ok: 场景布局参数（背景板尺寸）
            new Vector3(0f, 1.5f, -10.4f), backdropMat); // arch-ok: 场景布局参数（背景板位置）

        float[] metallics = { 0f, 0.5f, 1f }; // arch-ok: 场景布局参数（金属度档位 0/0.5/1）
        float[] roughnesses = { 0.1f, 0.5f, 0.9f }; // arch-ok: 场景布局参数（粗糙度档位）

        for (int col = 0; col < 3; col++) // arch-ok: 场景布局参数（3 列 = 金属度）
        {
            for (int row = 0; row < 3; row++) // arch-ok: 场景布局参数（3 行 = 粗糙度）
            {
                float x = (col - 1) * 2.0f; // arch-ok: 场景布局参数（列间距 2m，中心 X=0）
                float z = -8.2f + ((row - 1) * 1.4f); // arch-ok: 场景布局参数（行间距 1.4m，z -9.6/-8.2/-6.8）

                SphereMesh sphere = new()
                {
                    Radius = 0.5f,
                    Height = 1f,
                    RadialSegments = 32, // arch-ok: 场景布局参数（球径向分段）
                    Rings = 16, // arch-ok: 场景布局参数（球纬向分段）
                };
                // 每个球独立一份材质：金属度/粗糙度不同，共用会被后写的覆盖。
                StandardMaterial3D sphereMat = new()
                {
                    AlbedoColor = new Color(0.8f, 0.8f, 0.8f), // arch-ok: 场景布局参数（材质球反照率）
                    Metallic = metallics[col],
                    Roughness = roughnesses[row],
                };
                AddPiece(root, SpherePrefix + col + "_" + row, sphere,
                    new Vector3(x, 1.1f, z), sphereMat); // arch-ok: 场景布局参数（球心高度=底座顶 0.6+半径 0.5）

                CylinderMesh baseMesh = new()
                {
                    TopRadius = 0.55f, // arch-ok: 场景布局参数（底座半径）
                    BottomRadius = 0.55f, // arch-ok: 场景布局参数（底座半径）
                    Height = 0.6f, // arch-ok: 场景布局参数（底座高）
                    RadialSegments = 24, // arch-ok: 场景布局参数（底座圆周分段）
                };
                AddPiece(root, PiecePrefix + "SphereBase_" + col + "_" + row, baseMesh,
                    new Vector3(x, 0.3f, z), baseMat); // arch-ok: 场景布局参数（底座中心，落在地面顶 y=0）
            }
        }

        // 金属粗糙度对照板一排 3 块：金属度恒为 1，只变粗糙度。
        float[] panelRough = { 0.05f, 0.5f, 0.95f }; // arch-ok: 场景布局参数（对照板粗糙度档位）
        for (int i = 0; i < 3; i++) // arch-ok: 场景布局参数（3 块对照板）
        {
            StandardMaterial3D panelMat = new()
            {
                AlbedoColor = new Color(0.8f, 0.8f, 0.8f), // arch-ok: 场景布局参数（对照板反照率）
                Metallic = 1f,
                Roughness = panelRough[i],
            };
            AddPiece(root, PiecePrefix + "MaterialPanel_" + i, Box(2.4f, 1.4f, 0.1f), // arch-ok: 场景布局参数（对照板尺寸）
                new Vector3((i - 1) * 2f, 2.6f, -10.25f), panelMat); // arch-ok: 场景布局参数（对照板位置）
        }
    }

    // ─────────────────────────────────────────────────────────────
    // 构建辅助
    // ─────────────────────────────────────────────────────────────

    /// <summary>BoxMesh 便捷构造。</summary>
    private static BoxMesh Box(float x, float y, float z) => new() { Size = new Vector3(x, y, z) };

    /// <summary>建一个 <see cref="MeshInstance3D"/> 加到 <paramref name="root"/>，并累加构建件数。</summary>
    private void AddPiece(Node3D root, string name, Mesh mesh, Vector3 position,
        StandardMaterial3D material, Vector3 rotation = default)
    {
        MeshInstance3D node = new()
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            Position = position,
            Rotation = rotation,
        };
        root.AddChild(node);
        _builtPieces++;
    }

    // ─────────────────────────────────────────────────────────────
    // 自检
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 无头自检：数 <c>Ground</c> 根下真实的 <c>Piece_*</c> <see cref="MeshInstance3D"/> 件数，
    /// 与构建时记录比对；角色 / 视图 / HUD 取法照抄基类。结论写日志与 <c>user://greybox_arena_selfcheck.txt</c>。
    /// </summary>
    protected override void EmitSelfCheck()
    {
        int built = _builtPieces;
        int pieces = CountPieces();

        var session = Session;
        Entity dummy = FindFirstEnemyForSelfCheck();

        bool heroOk = session is not null && session.Player != Entity.None;
        int heroView = session is not null ? session.ViewSlotOf(session.Player) : 0;
        int dummyView = session is not null ? session.ViewSlotOf(dummy) : 0;
        bool dummyOk = dummyView > 0;
        int actors = CountActorGuestsForSelfCheck();
        int monsters = CountEnemiesForSelfCheck();
        int arrowViews = session?.ArrowBodyViewCount ?? 0;
        // 子弹现在也有可见视图（且形状就是箭头），期望值必须把场上子弹数算进去；
        // 不开火时它是 0，正常跑的行为与改动前一致。
        int projectiles = CountProjectileEntitiesForSelfCheck();
        string camera = EnableFollowCamera ? "follow" : "fixed";
        bool hudOk = session is not null && session.HudSubmitCount > 0;

        int materialSpheres = CountMaterialSpheres();
        // 整个场景子树（含 .tscn 里的 Sun/FillLight/RimLight/LabSpot）里的 Light3D 数量。
        int lights = GetTree().Root.FindChildren("*", "Light3D", true, false).Count;
        // 特效挂点（Muzzle + 三个命中点）：场景树里真实存在的 Marker3D 数量。
        int fxAnchors = GetTree().GetNodesInGroup(FxAnchorGroup).Count;

        bool ok = pieces == built && materialSpheres == 9 && lights >= 3 // arch-ok: 结构计数（9 个材质球 / 至少 3 盏灯），自检断言用
            && heroOk && actors == ExpectedActors + projectiles && monsters == 4 // arch-ok: 结构计数（4 个敌方怪 + 场上子弹），自检断言用
            && arrowViews == ExpectedActors + projectiles // arch-ok: 结构计数（玩家+4怪+子弹都是箭头占位），自检断言用
            && fxAnchors >= 3 // arch-ok: 结构计数（至少 3 个特效挂点），自检断言用
            && hudOk;

        string summary = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            "pieces={0}/{1} materialSpheres={2} lights={3} hero={4} view={5} dummy={6} dummyView={7} actors={8}/{9} monsters={12}/4 camera={13} fxAnchors={10} hud={11} arrowViews={14}", // arch-ok: 自检日志模板（怪物数 4）
            pieces, built, materialSpheres, lights, heroOk, heroView, dummyOk, dummyView, actors, ExpectedActors + projectiles, fxAnchors, hudOk, monsters, camera, arrowViews);
        GD.Print("[灰盒 自检] " + summary);

        PrintDebugPanelSelfCheck();

        if (!ok)
        {
            GD.PushWarning("[灰盒 自检] 场景不完整：" + summary);
        }

        using FileAccess file = FileAccess.Open("user://greybox_arena_selfcheck.txt", FileAccess.ModeFlags.Write);
        if (file is not null)
        {
            file.StoreString(summary + "\n");
        }
    }

    /// <summary>数 <c>Ground</c> 根下名字以 <c>Piece_</c> 或 <see cref="SpherePrefix"/> 开头的真实 <see cref="MeshInstance3D"/> 节点数。</summary>
    private int CountPieces()
    {
        Node3D? ground = GetNodeOrNull<Node3D>(TrainingRoomScene.GroundRootName);
        if (ground is null)
        {
            return 0;
        }
        int count = 0;
        foreach (Node child in ground.GetChildren())
        {
            if (child is MeshInstance3D mesh)
            {
                string n = mesh.Name.ToString();
                if (n.StartsWith(PiecePrefix, StringComparison.Ordinal)
                    || n.StartsWith(SpherePrefix, StringComparison.Ordinal))
                {
                    count++;
                }
            }
        }
        return count;
    }

    /// <summary>数 <c>Ground</c> 根下名字以 <see cref="SpherePrefix"/> 开头的材质球数量（自检断言 = 9）。</summary>
    private int CountMaterialSpheres()
    {
        Node3D? ground = GetNodeOrNull<Node3D>(TrainingRoomScene.GroundRootName);
        if (ground is null)
        {
            return 0;
        }
        int count = 0;
        foreach (Node child in ground.GetChildren())
        {
            if (child is MeshInstance3D mesh
                && mesh.Name.ToString().StartsWith(SpherePrefix, StringComparison.Ordinal))
            {
                count++;
            }
        }
        return count;
    }
}
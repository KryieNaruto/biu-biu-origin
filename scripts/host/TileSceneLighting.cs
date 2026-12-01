using Godot;

namespace Game.Host;

/// <summary>
/// 3D 地块场景的最基础光照：一盏方向光 + 环境光 + 纯色背景。
/// <para>
/// 为什么需要：地块材质改成受光后，没有灯会全黑；环境光保证背光面不至于纯黑，
/// 方向光让立方体的顶面/侧面出现明暗差，斜俯视下才能读出高度。
/// 阴影先不开：一张图 11000+ 个 MultiMesh 实例，阴影代价大，本轮只要「看得出立体」。
/// </para>
/// </summary>
public static class TileSceneLighting
{
    private const float SunEnergy = 1.2f;               // arch-ok: 光照表现参数，非玩法数值
    private const float AmbientEnergy = 0.55f;          // arch-ok: 光照表现参数，非玩法数值
    private const float SunPitchDegrees = -55f;         // arch-ok: 光照表现参数，非玩法数值
    private const float SunYawDegrees = -40f;           // arch-ok: 光照表现参数，非玩法数值

    /// <summary>给场景挂上背景 + 环境光 + 一盏方向光。</summary>
    /// <param name="root">场景根节点。</param>
    /// <param name="background">背景色。</param>
    public static void Attach(Node3D root, Color background)
    {
        root.AddChild(new WorldEnvironment
        {
            Name = "WorldEnv",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = background,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.58f, 0.62f, 0.72f), // arch-ok: 光照表现参数（环境光偏冷灰），非玩法数值
                AmbientLightEnergy = AmbientEnergy,
            },
        });

        root.AddChild(new DirectionalLight3D
        {
            Name = "Sun",
            LightEnergy = SunEnergy,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(SunPitchDegrees, SunYawDegrees, 0f),
        });
    }
}
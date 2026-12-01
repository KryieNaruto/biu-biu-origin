using System;
using Godot;

namespace Game.Host.Presentation;

/// <summary>
/// 子弹销毁特效：子弹被销毁的位置出现一颗小球，约 0.15s 内缩到零消失。
/// <para>
/// <b>这是纯表现层的挂点</b>：战斗层（<c>Game.Combat</c>）对「子弹消失时画面要演什么」零知晓，
/// 视图池（<see cref="Game.Host.ViewRegistry"/>）也不认识特效形状 —— 它只在回收子弹视图时回调一个位置，
/// 由本类决定「用什么图形、演多久、多大」。**换视觉只改本类**（或换一个签名相同的
/// <see cref="Play"/> 委托），战斗层与视图池一行都不用动。
/// </para>
/// <para>
/// <b>为什么池化</b>：子弹会连发，销毁特效每颗一个；每次 <c>new MeshInstance3D</c> 都产生节点与
/// RID 分配，在射速高时会变成可观测的 GC/渲染压力。预分配固定 <c>PoolSize</c> 个节点、复用缩放，
/// 稳态下 <see cref="Play"/> 零分配。
/// </para>
/// <para>
/// <b>为什么共享网格与材质</b>：本特效只做「缩放 + 位置」，不改颜色、不改透明度（不用 alpha 淡出），
/// 因此所有实例可以共用同一个 <see cref="SphereMesh"/> 与 <see cref="StandardMaterial3D"/>；
/// 改 alpha 会让每个实例都要独立材质副本，那是它现在不做的代价。
/// </para>
/// </summary>
public sealed partial class ProjectileDespawnFx : Node3D
{
    private readonly MeshInstance3D[] _nodes;
    private readonly float[] _ages;
    private readonly float _radius;
    private readonly float _duration;

    /// <summary>round-robin 抢占游标：池全忙时按顺序覆盖，避免总是抢同一个把其余饿死。</summary>
    private int _roundRobin;

    /// <summary>累计播放次数（headless 探针断言用）。</summary>
    public int TotalPlayed { get; private set; }

    /// <summary>当前正在播放的实例数（诊断 / 探针断言用）。</summary>
    public int ActiveCount { get; private set; }

    /// <summary>
    /// 构造销毁特效节点（**尚未**加入场景树，由调用方 <c>AddChild</c>）。
    /// <para>所有表现数值（半径 / 时长 / 池大小 / 颜色）都来自 <see cref="GameViewOptions"/>，本类不写死。</para>
    /// </summary>
    /// <param name="options">表现层参数（子弹销毁表现段）。</param>
    public ProjectileDespawnFx(GameViewOptions options)
    {
        Name = "ProjectileDespawnFx";

        _radius = options.ProjectileDespawnFxRadius;
        _duration = options.ProjectileDespawnFxDurationSeconds;
        int poolSize = Math.Max(1, options.ProjectileDespawnFxPoolSize);

        _nodes = new MeshInstance3D[poolSize];
        _ages = new float[poolSize];

        // 单位球：半径 1 / 高度 2 是球体的几何定义（缩小靠节点 Scale），
        // 分段数只是网格精细度。它们都不是玩法数值。
        SphereMesh sphere = new SphereMesh
        {
            Radius = 1f,        // arch-ok: 单位球几何参数（非玩法数值）
            Height = 2f,        // arch-ok: 单位球几何参数（非玩法数值）
            RadialSegments = 8, // arch-ok: 单位球细分参数（非玩法数值）
            Rings = 4,          // arch-ok: 单位球细分参数（非玩法数值）
        };
        StandardMaterial3D material = new StandardMaterial3D
        {
            AlbedoColor = options.ProjectileDespawnFxColor,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };

        for (int i = 0; i < poolSize; i++)
        {
            MeshInstance3D node = new MeshInstance3D
            {
                Name = "DespawnFx" + i,
                Mesh = sphere,
                MaterialOverride = material,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(node);
            _nodes[i] = node;
        }
    }

    /// <summary>
    /// 在指定位置播放一次销毁特效。
    /// </summary>
    /// <param name="position">子弹销毁的权威位置（世界米）。</param>
    /// <param name="rotation">子弹朝；球体对称，当前忽略，保留签名以便以后换成朝向型特效。</param>
    public void Play(Vector3 position, Quaternion rotation)
    {
        _ = rotation;
        if (_nodes.Length == 0)
        {
            return;
        }

        int index = -1;
        for (int i = 0; i < _nodes.Length; i++)
        {
            if (!_nodes[i].Visible)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            // 池全忙：round-robin 抢占一个。被抢的实例从活跃计数里扣掉，下面再重新计一次。
            index = _roundRobin % _nodes.Length;
            _roundRobin = (index + 1) % _nodes.Length;
            ActiveCount--;
        }

        MeshInstance3D node = _nodes[index];
        node.Visible = true;
        node.Scale = new Vector3(_radius, _radius, _radius);
        node.GlobalPosition = position;
        _ages[index] = 0f;

        ActiveCount++;
        TotalPlayed++;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (_nodes.Length == 0 || _duration <= 0f)
        {
            return;
        }

        float dt = (float)delta;
        for (int i = 0; i < _nodes.Length; i++)
        {
            MeshInstance3D node = _nodes[i];
            if (!node.Visible)
            {
                continue;
            }

            _ages[i] += dt;
            float t = _ages[i] / _duration;
            if (t >= 1f)
            {
                node.Visible = false;
                ActiveCount--;
            }
            else
            {
                float scale = _radius * (1f - t);
                node.Scale = new Vector3(scale, scale, scale);
            }
        }
    }
}
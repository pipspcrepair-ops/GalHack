using System.Collections.Generic;
using Godot;

namespace Slice.Player;

/// <summary>
/// A shot building at a muzzle before it leaves (F58, owner 21 Dec: the plasma's 0.5 s glow, the target's warning): a bright ball in
/// the bolt's colour that swells from a spark to the bore's width, and a light that rises with it. Asked for each physics tick while
/// the gun builds, by whose it is; one not asked for a few ticks goes dark, so the shot leaving ends it.
/// </summary>
public partial class ShotFx
{
    sealed class BuildGlow
    {
        public MeshInstance3D Ball;
        public OmniLight3D Light;
        public StandardMaterial3D Look;
        public float Age;
    }

    readonly Dictionary<object, BuildGlow> _builds = new();
    SphereMesh _glowMesh;

    /// <summary>For tests and pictures: glows begun, and the largest share of a build seen on any one.</summary>
    public int Builds { get; private set; }
    public float BuildMost { get; private set; }

    /// <summary>The glow of whose it is (<paramref name="key"/>) at a muzzle, its build <paramref name="share"/> done (0 to 1), as wide as <paramref name="bore"/> metres when full.</summary>
    public void Build(object key, Vector3 at, Color colour, float share, float bore)
    {
        _glowMesh ??= new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 };
        if (!_builds.TryGetValue(key, out BuildGlow g))
        {
            g = _builds[key] = new BuildGlow
            {
                Look = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add, EmissionEnabled = true, EmissionEnergyMultiplier = 3f,
                },
                Light = new OmniLight3D { Visible = false, ShadowEnabled = false, OmniRange = 6f },
            };
            g.Ball = new MeshInstance3D { Mesh = _glowMesh, MaterialOverride = g.Look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, Name = "BuildGlow" };
            AddChild(g.Ball);
            AddChild(g.Light);
        }
        share = Mathf.Clamp(share, 0f, 1f);
        if (!g.Ball.Visible) Builds++;
        BuildMost = Mathf.Max(BuildMost, share);
        g.Age = 0f;
        g.Look.AlbedoColor = new Color(colour, 0.35f + 0.6f * share);
        g.Look.Emission = colour;
        g.Ball.Scale = Vector3.One * bore * (0.15f + 0.85f * share);
        g.Ball.GlobalPosition = at;
        g.Light.LightColor = colour;
        g.Light.LightEnergy = 4f * share;
        g.Light.GlobalPosition = at;
        g.Ball.Visible = g.Light.Visible = true;
    }

    /// <summary>Darkens each glow not asked for in a few ticks (its shot has gone, or its gun is gone).</summary>
    void TickBuilds(float dt)
    {
        foreach (BuildGlow g in _builds.Values)
        {
            if (!g.Ball.Visible) continue;
            if ((g.Age += dt) > 0.1f) g.Ball.Visible = g.Light.Visible = false;
        }
    }
}

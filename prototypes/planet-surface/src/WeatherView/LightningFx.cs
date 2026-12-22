using System;
using System.Collections.Generic;
using Godot;
using Weather.Model;
using PlanetSurface.World;
using PlanetSurface.Fx;
using Channel = PlanetSurface.Fx.Bolts.Channel;

namespace PlanetSurface.WeatherView;

/// <summary>
/// Ported from the weather prototype (bolts rise from this planet's cloud base). Lightning with no lead-up: nothing shows until the strike, then a branching bolt, a flash that lights the
/// cloud round it, and a few re-strokes. Near and far differ: a near strike has its bolt, a wide
/// flash and a shadow-casting light; a far one is a glow inside its own cell, now and then a
/// thin bolt, no light on the ground; between them it fades by distance. Bolts are drawn as every
/// bolt is (<see cref="Bolts"/>), rebuilt only while visible.
///
/// <para>It is the view's, one for every world (root-fix task T2.7): it draws in the world the view draws, from the camera drawing it
/// (<see cref="GalHack.View.Viewer"/>), never a world's own; a world's strikes reach it only while that world is drawn
/// (<see cref="Fx"/>), and a world simulating undrawn shows none.</para>
/// </summary>
public partial class LightningFx : Node3D
{
    /// <summary>The drawn world's weather (its cloud base), or null while the world drawn has none.</summary>
    public IWeatherScene Fx;

    /// <summary>The camera drawing it, or null while nothing does.</summary>
    Camera3D Eye => GalHack.View.Viewer.Of(this);

    /// <summary>0..~1.5: how bright the last strike's glow in the cloud is right now (the sky lights the cloud round <see cref="FlashAt"/> with it).</summary>
    public float Flash { get; private set; }
    /// <summary>Where in the world the cloud is lit from: over the last strike, or the cell flashing within.</summary>
    public Vector3 FlashAt { get; private set; } = new(0f, -1e6f, 0f);

    /// <summary>How near a strike is, 1 (bolt, wide flash, shadows) to 0 (a glow in its cloud), by metres from the eye.</summary>
    public static float Nearness(float metres) => 1f - Mathf.SmoothStep(NearUpTo, FarFrom, metres);
    public const float NearUpTo = 700f, FarFrom = 2500f;

    /// <summary>Tests and screenshots: holds the last strike as it is now; and lets no other strike or cloud flash in.</summary>
    public bool Held, Closed;
    /// <summary>How often a far strike's bolt shows below its cloud (the rest stay hidden in it).</summary>
    public float FarBoltChance = 0.35f;
    /// <summary>The last strike's nearness, and whether its bolt is showing (a far one's only now and then).</summary>
    public float LastNearness { get; private set; }
    public bool BoltShown => _bolt.Visible;

    /// <summary>How much of a strike's real light reaches the eye's surroundings, 0 to 1: a game with rooms says none in a sealed one.</summary>
    public Func<float> LightShare = () => 1f;

    /// <summary>How bright the strike's real light is now.</summary>
    public float StrikeEnergy => _strikeLight.Visible ? _strikeLight.LightEnergy : 0f;

    /// <summary>Strikes it has shown (tests).</summary>
    public int Shown { get; private set; }

    const float BoltLife = 0.55f;
    /// <summary>A channel's glow, as a multiple of its core's old width: the strip is this much wider than the core it carries.</summary>
    const float Halo = 5f;

    ShaderMaterial _boltMaterial;
    ImmediateMesh _boltMesh;
    MeshInstance3D _bolt;
    OmniLight3D _strikeLight;
    readonly List<Channel> _segments = new();
    float _boltAge = 99f;
    bool _drawBolt;
    Vector3 _boltTarget;
    readonly RandomNumberGenerator _rng = new() { Seed = 4242 };

    public override void _Ready()
    {
        ProcessPriority = -10; // compute the flash before WeatherFx lights the scene with it
        _boltMaterial = Bolts.Material(new Color("e6dcff"), 6f);
        _boltMesh = new ImmediateMesh();
        _bolt = new MeshInstance3D { Mesh = _boltMesh, MaterialOverride = _boltMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
        AddChild(_bolt);
        _strikeLight = new OmniLight3D { LightColor = new Color("d8ccff"), OmniRange = 120f, LightEnergy = 0f, ShadowEnabled = true, Visible = false, TopLevel = true }; // walls stop it
        AddChild(_strikeLight);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Eye is not { } eye || Fx == null)
        {
            Flash = 0f;
            _strikeLight.Visible = _bolt.Visible = false;
            return;
        }
        Vector3 camera = eye.GlobalPosition;

        if (!Held) _boltAge += dt;
        float stroke = Stroke(_boltAge);
        float near = Nearness(camera.DistanceTo(_boltTarget));
        // The glow in the cloud: a far strike's stays in its own cell (the sky keeps it round FlashAt), a near one's is wider and brighter.
        Flash = Mathf.Max(stroke * (0.45f + 0.65f * near), Flash - dt * 4f);
        // Light on the ground, and its shadows, only from a near strike.
        _strikeLight.LightEnergy = stroke * 14f * near * near * LightShare();
        _strikeLight.Visible = _strikeLight.LightEnergy > 0.01f;
        _strikeLight.ShadowEnabled = near > 0.3f;
        _bolt.Visible = _drawBolt && _boltAge < BoltLife;
        if (_bolt.Visible)
        {
            // Far off, a thin dim channel with no halo to bloom into a flash.
            _boltMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("energy"), (2f + 7f * stroke) * (0.35f + 0.65f * near));
            _boltMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("glow"), 0.35f * near);
            Bolts.Draw(_boltMesh, _segments, camera, (0.35f + 0.65f * near) * Halo, 0.4f + 0.6f * stroke);
        }
    }

    /// <summary>The flicker of a real strike: the return stroke, then a couple of re-strokes down the same channel.</summary>
    static float Stroke(float t)
    {
        if (t < 0.05f) return 1f;
        if (t < 0.09f) return 0.15f;
        if (t < 0.15f) return 0.9f;
        if (t < 0.21f) return 0.25f;
        if (t < 0.3f) return 0.75f * (1f - (t - 0.21f) / 0.09f);
        if (t < BoltLife) return 0.08f * (1f - (t - 0.3f) / (BoltLife - 0.3f));
        return 0f;
    }

    /// <summary>The strike: a branching bolt from the cloud base down to the target.</summary>
    public void Strike(Vector3 target)
    {
        if (Closed || Fx == null || Eye is not { } eye) return; // a strike nothing draws shows nothing
        _boltAge = 0f;
        _boltTarget = target;
        _strikeLight.GlobalPosition = target + Vector3.Up * 6f;
        Vector3 cloud = target + new Vector3(_rng.RandfRange(-90f, 90f), 0f, _rng.RandfRange(-90f, 90f));
        cloud.Y = Mathf.Max(Fx.CloudBaseY, target.Y + 150f);
        FlashAt = cloud + Vector3.Up * 120f;
        LastNearness = Nearness(eye.GlobalPosition.DistanceTo(target));
        _drawBolt = LastNearness > 0.15f || _rng.Randf() < FarBoltChance; // far off, mostly hidden in the cloud
        Shown++;
        _segments.Clear();
        Jag(_segments, cloud, target, 7, 1.1f, 1f, 0);
    }

    /// <summary>Another world is drawn: nothing of a strike in the last one shows in it (its bolt, its light, its glow in the cloud).</summary>
    public void Clear()
    {
        _boltAge = 99f;
        Flash = 0f;
        FlashAt = new(0f, -1e6f, 0f);
        _segments.Clear();
        if (_bolt != null) _strikeLight.Visible = _bolt.Visible = false;
    }

    /// <summary>Lightning inside a cloud: no bolt, just the tower lighting up from within.</summary>
    public void CloudFlash(Vector3 at, float brightness)
    {
        if (Closed || brightness < Flash) return;
        FlashAt = at;
        Flash = brightness;
    }

    /// <summary>Midpoint displacement: a jagged path, with branches forking off and fading.</summary>
    void Jag(List<Channel> into, Vector3 from, Vector3 to, int levels, float width, float alpha, int depth)
    {
        var points = new List<Vector3> { from, to };
        float rough = 0.22f;
        for (int level = 0; level < levels; level++)
        {
            var next = new List<Vector3>(points.Count * 2);
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector3 a = points[i], b = points[i + 1];
                float length = a.DistanceTo(b);
                next.Add(a);
                next.Add((a + b) / 2f + new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-0.3f, 0.3f), _rng.RandfRange(-1f, 1f)) * length * rough);
            }
            next.Add(points[^1]);
            points = next;
        }

        into.Add(new Channel(points, width, alpha));
        for (int i = 0; i < points.Count - 1; i++)
        {
            if (depth < 2 && levels > 3 && _rng.Randf() < (depth == 0 ? 0.09f : 0.05f))
            {
                Vector3 down = (to - from).Normalized();
                float length = from.DistanceTo(to) * _rng.RandfRange(0.1f, 0.25f);
                Vector3 side = new Vector3(_rng.RandfRange(-1f, 1f), 0f, _rng.RandfRange(-1f, 1f)).Normalized();
                Vector3 end = points[i] + (down * 0.6f + side * 0.8f).Normalized() * length;
                end.Y = Mathf.Max(end.Y, to.Y + (from.Y - to.Y) * 0.25f); // forks spread out under the cloud and die in the air, never into the ground
                Jag(into, points[i], end, levels - 2, width * 0.45f, alpha * 0.55f, depth + 1);
            }
        }
    }

    /// <summary>A bolt from <paramref name="from"/> to <paramref name="to"/>, with its forks, for tests.</summary>
    public static List<Channel> TestBolt(Vector3 from, Vector3 to, ulong seed)
    {
        var fx = new LightningFx();
        fx._rng.Seed = seed;
        var into = new List<Channel>();
        fx.Jag(into, from, to, 7, 1.1f, 1f, 0);
        fx.Free();
        return into;
    }
}

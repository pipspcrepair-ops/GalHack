using System;
using System.Collections.Generic;
using Godot;

namespace PlanetSurface.Skies;

/// <summary>How far and how sharp the sun's shadows are: the player's choice.</summary>
public enum ShadowLevel { Low, Medium, High, Ultra }

/// <summary>
/// The one place the sun's shadows are set, for every scene: each sun and night light is made here (<see cref="Light"/>), a level and
/// a shadow distance become the engine's numbers here (<see cref="Apply"/>), and whose shadows are drawn is decided here alone
/// (<see cref="Resolve"/>, before every frame is drawn). Nothing else sets a directional light's shadow: a sky says only whether its
/// light would cast them now (<see cref="Want"/>).
///
/// <para>The engine's directional shadow map is one for the whole process, split between the lights of the picture drawn that cast
/// shadows (root-fix task T2.7). So only the drawn world's lights cast them, one per star you can see: of a star's lights drawn now
/// (a surface's sun lent into an orbit, and the orbit's own, both show its one star) the brightest that wants them, the brightest stars
/// first. A light in a world not drawn never takes part of the map (the stale space sun once took half of it from the surface's).</para>
///
/// <para>Every light made here takes the settings as they stand, whenever its sky is made, and every one in play takes them when they
/// change: every world's sky gets the player's shadows, not those the game started with.</para>
/// </summary>
public static class SunShadows
{
    /// <summary>A level as the engine's numbers.</summary>
    /// <param name="Reach">How far from the eye the sun's shadows are drawn, m.</param>
    /// <param name="SunAtlas">The sun's shadow map, pixels a side; <paramref name="LampAtlas"/> the torch's and lamps'.</param>
    /// <param name="Filter">How many samples soften an edge: the stairs of a shadow-map texel, long at a low sun, blend into a ramp
    /// that slides as the sun turns, where a few samples left them stepped and flipping whole pixels a frame (PopRoute edges: on a
    /// dune world, edge pixels changing a frame as the sun moves 2.6% at SoftLow, 0.3% at SoftHigh, a blur of 1.5 and a first split of 30 m).</param>
    /// <param name="FirstSplit">How far the first and finest map reaches, m. A shadow begins as far from its caster's foot as the filter is
    /// wide (the engine's bias grows with it), and the filter is a few of the map's pixels: over 30 m they were 4 cm, so shins, posts and
    /// rails cast next to nothing and people looked afloat (Staging's footshadow). 8 m holds whoever you stand with and your own figure.
    /// Low has only two maps, and a second from 8 m on would lose the thin things past it.</param>
    /// <param name="Blur">How wide the filter spreads an edge, over its own width: about 3 of the map's pixels at High and Ultra.</param>
    public readonly record struct Setup(float Reach, DirectionalLight3D.ShadowMode Splits, int SunAtlas, int LampAtlas, RenderingServer.ShadowQuality Filter, float FirstSplit, float Blur);

    /// <summary>The shadow distance a level reaches by itself, m; past it the far land's own shade (FarShade) takes over.</summary>
    public const float DefaultReach = 320f, MostReach = 1500f;

    /// <summary>
    /// High reaches 320 m, and the far land's own shade takes over past it. (High at 1500 m spread one map over five times the
    /// ground: past 400 m a texel was 2 m, so every far tree's shadow crawled at a low sun and sharpened in steps as you came in.)
    /// </summary>
    public static Setup For(ShadowLevel level) => level switch
    {
        ShadowLevel.Low => new(120f, DirectionalLight3D.ShadowMode.Parallel2Splits, 2048, 1024, RenderingServer.ShadowQuality.SoftVeryLow, 30f, 1.5f),
        ShadowLevel.Medium => new(220f, DirectionalLight3D.ShadowMode.Parallel4Splits, 2048, 2048, RenderingServer.ShadowQuality.SoftLow, 8f, 1f),
        ShadowLevel.Ultra => new(MostReach, DirectionalLight3D.ShadowMode.Parallel4Splits, 8192, 4096, RenderingServer.ShadowQuality.SoftUltra, 8f, 0.75f),
        _ => new(DefaultReach, DirectionalLight3D.ShadowMode.Parallel4Splits, 4096, 4096, RenderingServer.ShadowQuality.SoftHigh, 8f, 1f),
    };

    /// <summary>The sun's shadow normal bias (the engine's is 2, in texels: at a low sun it hid small shadows and set the rest off their bases).</summary>
    const float NormalBias = 0.6f;

    /// <summary>Where the far land's shade is full, as a share of the reach: the real shadows fade from there (PlanetSurface.Terrain.FarShade.JoinFull).</summary>
    const float FadeStart = 0.85f;

    /// <summary>The most directional lights the engine draws shadows for at once.</summary>
    const int MostCasting = 4;

    /// <summary>The settings in force: <see cref="ShadowLevel.High"/> at its own reach until a game applies its own.</summary>
    public static (Setup Setup, float Reach) Current { get; private set; } = (For(ShadowLevel.High), DefaultReach);

    /// <summary>A light made here: whether its sky would have it cast now, and which star it shows (null: one of its own).</summary>
    sealed class Made
    {
        public bool Wants;
        public object Star;
    }

    /// <summary>Every light made here and still in being.</summary>
    static readonly Dictionary<DirectionalLight3D, Made> _lights = new();

    /// <summary>A sun or night light, shadowed as the settings in force have it (<see cref="Current"/>), casting only if drawn (<see cref="Resolve"/>).</summary>
    public static DirectionalLight3D Light(string name, bool shadows)
    {
        var light = new DirectionalLight3D { Name = name, ShadowEnabled = false };
        Shape(light, Current.Setup, Current.Reach);
        if (_lights.Count == 0 && !_hooked)
        {
            _hooked = true;
            RenderingServer.FramePreDraw += Resolve; // the view's, before every frame is drawn
        }
        _lights[light] = new Made { Wants = shadows };
        return light;
    }

    static bool _hooked;

    /// <summary>Which star a light shows: the lights of one star share its one place in the shadow map.</summary>
    public static void Shows(DirectionalLight3D light, object star)
    {
        if (light != null && _lights.TryGetValue(light, out Made m)) m.Star = star;
    }

    /// <summary>The star a light made here shows, or the light itself where its sky hasn't said (tests).</summary>
    public static object StarOf(DirectionalLight3D light) => _lights.TryGetValue(light, out Made m) && m.Star != null ? m.Star : light;

    /// <summary>Whether a light's sky would have it cast shadows now (the sun over the horizon; the night light once it has set), and how dark they fall.</summary>
    public static void Want(DirectionalLight3D light, bool cast, float opacity = 1f)
    {
        if (light == null || !_lights.TryGetValue(light, out Made m)) return;
        m.Wants = cast;
        if (light.ShadowOpacity != opacity) light.ShadowOpacity = opacity;
    }

    /// <summary>Whether a light's sky would have it cast shadows now (tests).</summary>
    public static bool Wants(DirectionalLight3D light) => light != null && _lights.TryGetValue(light, out Made m) && m.Wants;

    /// <summary>Every light made here still in being (tests).</summary>
    public static IEnumerable<DirectionalLight3D> All
    {
        get
        {
            foreach (DirectionalLight3D l in _lights.Keys)
                if (GodotObject.IsInstanceValid(l)) yield return l;
        }
    }

    /// <summary>
    /// A level, and the shadow distance setting (used when it is set above AUTO, <see cref="DefaultReach"/>), applied to the engine's
    /// shadow maps and filters and to every light made here. The reach it came to (the far land's shade joins there).
    /// </summary>
    public static float Apply(ShadowLevel level, float distance, Viewport viewport)
    {
        Setup s = For(level);
        RenderingServer.DirectionalShadowAtlasSetSize(s.SunAtlas, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(s.Filter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(s.Filter);
        viewport.PositionalShadowAtlasSize = s.LampAtlas;
        float reach = distance > DefaultReach ? distance : s.Reach;
        Current = (s, reach);
        foreach (DirectionalLight3D light in All) Shape(light, s, reach);
        return reach;
    }

    /// <summary>Whether a light has the settings in force (tests).</summary>
    public static bool HasSettings(DirectionalLight3D light) =>
        light.DirectionalShadowMode == Current.Setup.Splits && Mathf.IsEqualApprox(light.DirectionalShadowMaxDistance, Current.Reach) &&
        Mathf.IsEqualApprox(light.DirectionalShadowSplit1 * Current.Reach, Current.Setup.FirstSplit) && Mathf.IsEqualApprox(light.ShadowBlur, Current.Setup.Blur);

    readonly record struct Candidate(DirectionalLight3D Light, object Star, float Energy);

    static readonly List<Candidate> _drawn = new();
    static readonly List<DirectionalLight3D> _gone = new();
    static readonly HashSet<object> _stars = new();
    static readonly HashSet<DirectionalLight3D> _casting = new();

    /// <summary>
    /// Whose shadows the next frame draws: of the lights in the picture drawn whose skies want shadows, the brightest of each star, the
    /// brightest stars first, as many as the engine draws; every other light made here casts none.
    /// </summary>
    public static void Resolve()
    {
        _drawn.Clear();
        _gone.Clear();
        foreach (var (light, m) in _lights)
        {
            if (!GodotObject.IsInstanceValid(light))
            {
                _gone.Add(light);
                continue;
            }
            if (m.Wants && light.IsInsideTree() && light.IsVisibleInTree() && light.LightEnergy > 0f && GalHack.View.Viewer.Of(light) != null)
                _drawn.Add(new Candidate(light, m.Star ?? light, light.LightEnergy));
        }
        foreach (DirectionalLight3D l in _gone) _lights.Remove(l);
        _drawn.Sort((a, b) => b.Energy.CompareTo(a.Energy));
        _stars.Clear();
        _casting.Clear();
        foreach (Candidate c in _drawn)
            if (_casting.Count < MostCasting && _stars.Add(c.Star)) _casting.Add(c.Light);
        foreach (DirectionalLight3D light in _lights.Keys)
        {
            bool cast = _casting.Contains(light);
            if (light.ShadowEnabled != cast) light.ShadowEnabled = cast;
        }
    }

    /// <summary>
    /// One light's shadow: the splits grow by one ratio from the first (so a texel grows with distance, and a shadow
    /// is about as sharp to the eye at 300 m as at 10), each hands over to the next across a band, and the last 15% fades as the far shade
    /// comes in (at every level: Low and Medium kept the engine's splits and fade before, which the far shade did not meet).
    /// </summary>
    static void Shape(DirectionalLight3D light, Setup s, float reach)
    {
        light.DirectionalShadowMode = s.Splits;
        light.DirectionalShadowMaxDistance = reach;
        light.ShadowNormalBias = NormalBias;
        light.ShadowBlur = s.Blur;
        light.DirectionalShadowBlendSplits = true;
        light.DirectionalShadowFadeStart = FadeStart;
        float ratio = MathF.Pow(reach / s.FirstSplit, s.Splits == DirectionalLight3D.ShadowMode.Parallel4Splits ? 1f / 3f : 1f);
        light.DirectionalShadowSplit1 = s.FirstSplit / reach;
        light.DirectionalShadowSplit2 = s.FirstSplit * ratio / reach;
        light.DirectionalShadowSplit3 = s.FirstSplit * ratio * ratio / reach;
    }
}

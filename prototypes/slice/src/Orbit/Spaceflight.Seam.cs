using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.View;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;

namespace Slice.Orbit;

/// <summary>
/// The seam between the surface and orbit: the land hands over to the globe's sheet just under the
/// cap, and the air thins away to black space with the world curving away below.
///
/// The crossing itself changes nothing you can see: what crosses is carried from the surface's map frame at
/// the place under it to the globe's there (<see cref="Mapped"/>), and the view goes with it. What you see is set
/// from your height alone, the same both ways, and nothing stands round the eye to hide any of it (owner, 22 Nov:
/// no shrouding):
///
/// - From the ground up the sheet (<see cref="Globe"/>) is the far land past the surface's own, in
///   every direction, so the land and its sea never end at an edge.
/// - Just under the cap the sheet comes over the land, the same land at the same size and in the
///   same place, and at the cap the land is gone. Nothing of it is left over the cap.
/// - Over the cap the sheet curves away and the sky fades into space's own backdrop (the same
///   galaxy the orbit's sky draws, from the same catalogue, in the same directions), so when the
///   orbit's sky takes over at the top of the band nothing changes. Wind and haze go with the air,
///   and the star's light takes over from the planet's sun.
///
/// Coming down it all runs backward: the surface's streamer has been running ahead of you for a while, and the
/// crossing itself falls at the cap, where the sheet covers the land whole.
/// </summary>
public partial class Spaceflight
{
    ShaderMaterial _sky;
    float _fogDensity, _fogHeight, _fogScatter, _fogSky, _ambient;
    bool _streaming;
    float _band;

    /// <summary>Where you are in the band over the cap: 0 at its foot, 1 at its top (the orbit's own sky).</summary>
    public float Band => Game.InOrbit ? _band : 0f;

    /// <summary>How far the air has thinned away where you are, 0 to 1.</summary>
    public float AirGone { get; private set; }

    /// <summary>The surface's streamer is running ahead of a descent.</summary>
    public bool StreamingAhead => _streaming;

    static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    float BandTop => Ceiling + Rules.Crossing.Band;

    /// <summary>The air gone at a height: nothing under the fade's start, all of it by the band's top.</summary>
    float AirGoneAt(float y) => Smooth((y - Rules.Crossing.FadeFrom) / (BandTop - Rules.Crossing.FadeFrom));

    /// <summary>The map point under a world point in orbit, and its height over the globe's ground, as a point in the surface's own frame near where it was left.</summary>
    Vector3 SurfacePoint(Vector3 world, out double x, out double z)
    {
        Celestial c = Here;
        N.Vector3 q = c.ToGlobe(world.ToNumerics());
        (x, z) = c.Map.MapPoint(q);
        Vector3 near = _leftAt.TryGetValue(c, out Vector3 left) ? left : new Vector3((float)c.Map.Width / 2f, 0f, (float)c.Map.Height / 2f);
        return new Vector3((float)PlanetSurface.Terrain.TileGrid.NearestCopy(x, 0, near.X, c.Map.Width), c.SurfaceHeight(q.Length()),
            (float)PlanetSurface.Terrain.TileGrid.NearestCopy(z, 0, near.Z, c.Map.Height));
    }

    /// <summary>Your height in the surface's frame of the body you are near (its globe's ground is its sea level).</summary>
    float Height(Vector3 world) => Here.Height(world);

    /// <summary>The most a frame has spent on the seam and the skies, and on the skies alone, and all the skies' time over <see cref="SkyFrames"/>, ms (tests read these, and reset them).</summary>
    public double WorstSeamMs, WorstSkyMs, SkyMs;
    public int SkyFrames;

    /// <summary>Screenshots of other bodies: the sky as seen from here, in the globe's frame, m.</summary>
    public PlanetSurface.Skies.D3? ViewFrom;

    public override void _Process(double delta)
    {
        if (Game.Phase != Slice.Game.Phase.Playing || Game.Local == null) return;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        _laps.Clear();
        _lapAt = started;
        TimeSpan paused = GC.GetTotalPauseDuration();
        _frameDelta = (float)delta;
        ProcessSeam(delta);
        if (Game.InOrbit) OrbitFrames++;
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (ms > WorstSeamMs)
        {
            WorstSeamMs = ms;
            double gc = (GC.GetTotalPauseDuration() - paused).TotalMilliseconds;
            WorstSeamParts = _laps.ToString().TrimEnd(',', ' ') + (gc > 0.5 ? $" (a {gc:F1} ms GC pause among them)" : "");
        }
    }

    /// <summary>Where the worst frame's seam time went (tests print it).</summary>
    public string WorstSeamParts = "";
    readonly System.Text.StringBuilder _laps = new();
    long _lapAt;

    /// <summary>All the time each part has taken in orbit, ms, over <see cref="OrbitFrames"/> drawn frames, and the most it took in one (tests print them, and reset them).</summary>
    public readonly Dictionary<string, double> SpentInOrbit = new(), WorstInOrbit = new();

    float _frameDelta;
    public int OrbitFrames;

    /// <summary>Notes the time since the last lap against a name, for <see cref="WorstSeamParts"/> and <see cref="SpentInOrbit"/>.</summary>
    void Lap(string name)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(_lapAt, now).TotalMilliseconds;
        _lapAt = now;
        if (Game.InOrbit)
        {
            SpentInOrbit[name] = SpentInOrbit.GetValueOrDefault(name) + ms;
            WorstInOrbit[name] = Math.Max(WorstInOrbit.GetValueOrDefault(name), ms);
        }
        if (ms >= 0.5) _laps.Append($"{name} {ms:F1}, ");
    }

    void ProcessSeam(double delta)
    {
        HushStep();
        TurnGround();
        Lap("ground turning");
        if (Game.InOrbit)
        {
            MoonComing();
            Lap("a moon arriving");
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            TrackSky();
            Lap("the orbit's sky");
            double sky = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            (WorstSkyMs, SkyMs, SkyFrames) = (Math.Max(WorstSkyMs, sky), SkyMs + sky, SkyFrames + 1);
            PlaceSeam();
        }
        else ThinTheAir();
        DrawOthers();
        Lap("other bodies");
        View();
    }

    // ---- What the view draws at the seam -------------------------------------------------------

    /// <summary>What the drawn world shows of another at the seam (tests read it).</summary>
    public readonly Loan Lent = new();

    /// <summary>
    /// Which world is drawn (ARCHITECTURE.md rule 12), and what of the other it shows, with no node moved: the sleeper's world,
    /// and over the band the surface's sky, lent into the orbit while it shows (its directions are the orbit's: <see cref="TrackSky"/>).
    /// T2.8c's seam rework replaces the loan.
    /// </summary>
    void View()
    {
        SurfaceZone drawn = Game.Drawn; // the sleeper's, drawn from the moment they entered it (Game.EnterZone)
        SurfaceZone s = Below;
        Node sky = s != null && s != drawn && s.Sky != null && SurfaceShown ? s.Sky : null; // (no surface below a body with no ground)
        foreach (var (n, _) in Lent.Nodes.ToList())
            if (n != sky) Lent.Return(n);
        if (sky != null) Lent.Lend(sky, OwnWorld.Of(drawn).FindWorld3D());
    }

    /// <summary>Puts both skies' bodies where the system has them this moment, from your eye in orbit: the surface's own sky drew itself while it was running.</summary>
    void TrackSky()
    {
        OrbitZone o = Orbit;
        Celestial c = Here;
        SurfaceZone s = Below;
        Vector3 eye = Game.Camera.GlobalPosition;
        // The surface's sky from the body you are near (its own frame), space's from the orbit body's (the model's).
        N.Vector3 q = c.ToGlobe(eye.ToNumerics()), h = o.Home.ToGlobe(eye.ToNumerics());
        var inHome = ViewFrom ?? new PlanetSurface.Skies.D3(h.X, h.Y, h.Z);
        var inHere = c.IsOrbitBody ? inHome : new PlanetSurface.Skies.D3(q.X, q.Y, q.Z);
        if (s != null && s.Arrived)
        {
            // Worked out in the local frame of the place under the eye, as on the ground, and turned into the orbit's axes where it is drawn in them.
            var (x, z) = c.Map.MapPoint(q);
            s.Sky.Stand(c.Map.Frame(x, z).ToBasis(), inHere);
            s.Sky.SkyToWorld = c.SurfaceTurn(x, z).ToBasis();
            s.Sky.Track();
            Lap("the sky below");
        }
        o.Space.Track(o.Home.Seen, o.Days, o.Home.Turn.ToBasis(), inHome, eye, Height(eye) < BandTop ? 38000f : 0f);
    }

    // ---- On the surface, climbing ---------------------------------------------------------------

    /// <summary>On the surface the sky and the zone set the air fresh every frame: it thins here, after them, with height.</summary>
    void ThinTheAir()
    {
        SurfaceZone s = Below;
        Godot.Environment env = s.Sky.Environment;
        _fogDensity = env.FogDensity;
        _fogHeight = env.FogHeightDensity;
        _fogScatter = env.FogSunScatter;
        _fogSky = env.FogSkyAffect;
        _ambient = env.AmbientLightEnergy;
        Vessel carrier = Carrier();
        Vector3 p = carrier != null ? carrier.Body.WorldPosition.ToGodot() : Game.Local.Body.WorldFeet;
        AirGone = AirGoneAt(p.Y);
        if (Orbit != null && AirGone > 0f) SkyTurn();
        if (AirGone > 0f || _sky != null) SetSurfaceAir(AirGone, p.Y);
        DrawWorld(p.Y);
    }

    /// <summary>Tells the surface's sky how space's backdrop stands: it hangs in the system's own frame, as the star field does.</summary>
    void SkyTurn()
    {
        _sky ??= Below.Sky.Environment.Sky.SkyMaterial as ShaderMaterial;
        _sky.SetShaderParameter("space_turn", Below.Sky.SkyToStars);
        _sky.SetShaderParameter("space_sun", Below.Sky.StarInField);
    }

    /// <summary>The air gone from the surface's sky: its colour into space's, its haze, its share of the light on your hull.</summary>
    void SetSurfaceAir(float gone, float y)
    {
        SurfaceZone s = Below;
        Godot.Environment env = s.Sky.Environment;
        _sky ??= env.Sky.SkyMaterial as ShaderMaterial;
        // Once the world below is seen from outside, the sky is space as its rim of air shows: the one rule for both, over the
        // level and (with the fog's wash over the sky) under it, where the sheet curves away.
        float outside = SeenFromOutside(y);
        _sky.SetShaderParameter("space_fade", MathF.Max(gone, outside));
        _sky.SetShaderParameter("space_under", MathF.Sqrt(outside)); // under the level there is only the rim's thin air to see through: ahead of the sky over it
        // Up in orbit the zone's frame is the globe's: the sky's clouds are seen from the eye's true height over the ground.
        Vector3 eye = Game.Camera.GlobalPosition;
        _sky.SetShaderParameter("eye_lift", Game.InOrbit ? Height(eye) - (s.Sky.SkyToWorld.Transposed() * eye).Y : 0f);
        env.FogDensity = _fogDensity * (1f - gone);
        // Height fog thickens with height over the clouds' base: left to itself it would fog your own hull.
        env.FogHeightDensity = _fogHeight * (1f - Smooth((y - Rules.Crossing.FadeFrom) / 150f));
        env.FogSunScatter = _fogScatter * (1f - gone);
        env.FogSkyAffect = _fogSky * (1f - gone) * (1f - outside);
        env.AmbientLightEnergy = _ambient * (1f - gone) + Rules.Space.Ambient[1] * gone;
        // The sky's clouds and the flat deck go as the sheet and its globe's clouds come over the land, by height alone, the same both
        // ways: over the cap the clouds are the globe's, and none spread out past its limb (owner, 24 Nov).
        _sky.SetShaderParameter("clouds_shown", SkyClouds(y));
        s.Sky.CloudDeckFade = (1f - gone) * SkyClouds(y);
    }

    // ---- The crossing ---------------------------------------------------------------------------

    /// <summary>Keeps the surface's look as it is at the moment of leaving, to bring it back.</summary>
    void HoldSurfaceBehind()
    {
        SurfaceZone s = Below;
        _sunOf[s] = (s.Sky.Sun.LightEnergy, s.Sky.NightLight.LightEnergy);
        _band = 0f;
    }

    /// <summary>The sun's and the night's light on a surface as it was left (or as its sky first set them).</summary>
    (float Sun, float Night) SunOf(SurfaceZone s) => _sunOf.TryGetValue(s, out var e) ? e : _sunOf[s] = (s.Sky.Sun.LightEnergy, s.Sky.NightLight.LightEnergy);

    readonly Dictionary<SurfaceZone, (float, float)> _sunOf = new();

    /// <summary>The surface is the zone you are in again.</summary>
    void ReleaseSurface()
    {
        SurfaceZone s = Below;
        s.Sky.SkyToWorld = Basis.Identity; // its own ground's axes are its sky's again
        Orbit.Space.Show(false, 0f);
        Orbit.Space.Light(0f);
        ShowSurface(true);
        ShowGround(true);
        (s.Sky.Sun.LightEnergy, s.Sky.NightLight.LightEnergy) = SunOf(s);
        StreamAhead(false, default);
    }

    void ShowSurface(bool shown)
    {
        SurfaceZone s = Below;
        if (s == null || shown == SurfaceShown) return; // (none below a body with no ground)
        _surfaceShownOf[s] = shown;
        s.Visible = shown;
        s.Light.Active = shown;
        foreach (WorldEnvironment w in s.Sky.GetChildren().OfType<WorldEnvironment>()) w.Environment = shown ? s.Sky.Environment : null;
        View(); // its sky lent to the orbit or given back now, before the orbit's own sky shows (AllSpace)
    }

    /// <summary>Whether the surface below is drawn, and its land, as each was left (the orbit world's are, to begin with).</summary>
    bool SurfaceShown => Below is { } s && _surfaceShownOf.TryGetValue(s, out bool shown) ? shown : true;
    bool GroundShown => Below is { } s && _groundShownOf.TryGetValue(s, out bool shown) ? shown : true;
    readonly Dictionary<SurfaceZone, bool> _surfaceShownOf = new(), _groundShownOf = new();
    readonly Dictionary<SurfaceZone, List<Node3D>> _hiddenKidsOf = new();

    /// <summary>The land, the sea and everything on them, drawn or not: the sky stays. Over the cap there is none of it.</summary>
    void ShowGround(bool shown)
    {
        SurfaceZone s = Below;
        if (s == null || shown == GroundShown) return;
        _groundShownOf[s] = shown;
        if (!_hiddenKidsOf.TryGetValue(s, out List<Node3D> hidden)) _hiddenKidsOf[s] = hidden = new List<Node3D>();
        // A turn left unfinished ends now, then this one is laid out a piece at a time (see TurnGround).
        Turn(_groundWork, all: true);
        if (shown)
        {
            // Branches before their twigs (each is shown once what it hangs on is): the twigs go on first, to come off last.
            for (int i = hidden.Count - 1; i >= 0; i--) _groundWork.Push(new Piece(hidden[i], Step.Show, 0, null));
            hidden.Clear();
        }
        foreach (Node n in s.GetChildren())
            if (n is Node3D d && n != s.Sky) _groundWork.Push(new Piece(d, shown ? Step.Show : Step.Hide, 0, hidden));
        Game.Camera.Far = shown ? _surfaceFar : Rules.Space.CameraFar;
    }

    readonly Vector4[] _umbra = new Vector4[4];

    const int ManyKids = 24;
    const double GroundTurnMs = 1.5;

    /// <summary>What a piece of a turn does to its node: shown, or hidden (once its twigs are).</summary>
    enum Step { Show, Hide, Hidden }

    /// <summary>A node's step in a turn; <paramref name="Noted"/>, hiding: its world's list where the twigs hidden apart from their branches are noted, to be shown again branch first (held by the piece, never the flight, so a world let go of isn't kept).</summary>
    readonly record struct Piece(Node Node, Step Step, int Depth, List<Node3D> Noted);

    /// <summary>The land's showing or hiding, laid out a piece at a time as it goes.</summary>
    readonly Stack<Piece> _groundWork = new();

    /// <summary>The land is still being shown or hidden, a little a frame (<see cref="TurnGround"/>).</summary>
    public bool GroundTurning => _groundWork.Count > 0;

    /// <summary>The pieces of a turn that took more than <see cref="SlowTurnMs"/> each, the first few (tests print them).</summary>
    public readonly List<string> SlowTurns = new();
    const double SlowTurnMs = 4.0;

    /// <summary>
    /// Showing or hiding a node visits everything under it, and the land is thousands of nodes: all
    /// at once it cost 80 ms of the crossing's frame. It goes a little a frame, the sheet in front of
    /// it the while, so what's left of the land for those few frames can't be seen. Even laying the pieces out is done as they come.
    /// </summary>
    void TurnGround() => Turn(_groundWork);

    /// <summary>A stack's pieces, as many as fit in <see cref="GroundTurnMs"/>, one at the least (all of them with <paramref name="all"/>).</summary>
    void Turn(Stack<Piece> work, bool all = false)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp(), at = started;
        while (work.TryPop(out Piece p))
        {
            if (IsInstanceValid(p.Node)) Do(work, p);
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(at, now).TotalMilliseconds;
            if (ms > SlowTurnMs && SlowTurns.Count < 40 && IsInstanceValid(p.Node)) SlowTurns.Add($"{p.Step} {p.Node.Name} ({p.Node.GetType().Name}, {p.Node.GetChildCount()} children) {ms:F1} ms");
            at = now;
            if (!all && System.Diagnostics.Stopwatch.GetElapsedTime(started, now).TotalMilliseconds > GroundTurnMs) return;
        }
    }


    void Do(Stack<Piece> work, Piece p)
    {
        Node n = p.Node;
        switch (p.Step)
        {
            case Step.Show:
                ((Node3D)n).Visible = true;
                break;
            case Step.Hide:
                // A big branch goes a twig at a time (two levels down, the drawn world's root not counted as one), each before the branch it hangs on.
                work.Push(p with { Step = Step.Hidden });
                bool root = n.GetParent() is SurfaceZone z && n == z.DrawnRoot;
                if (root || n is Drawn || p.Depth < 2 && n.GetChildCount() > ManyKids)
                    foreach (Node k in n.GetChildren())
                        if (k is Node3D kid && kid.Visible)
                        {
                            p.Noted.Add(kid);
                            work.Push(new Piece(kid, Step.Hide, root ? p.Depth : p.Depth + 1, p.Noted));
                        }
                break;
            case Step.Hidden:
                ((Node3D)n).Visible = false;
                break;
        }
    }

    /// <summary>
    /// The surface below is a point of the descent to come (<see cref="HeldCrossings"/>): its drawing streams round the point under
    /// you (<see cref="StreamingAt"/>), whether it is prepared (parked: no ticks, no collision) or running for a sleeper on it. Not
    /// arrived yet: nothing to stream.
    /// </summary>
    void StreamAhead(bool on, Vector3 focus)
    {
        _streaming = on && Below.Arrived;
        _streamAt = focus;
    }

    Vector3 _streamAt;

    /// <summary>Where a world's drawing streams for a crossing of the local sleeper's into it, or null when none streams into it.</summary>
    public Vector3? StreamingAt(SurfaceZone z) => _streaming && z == Below ? _streamAt : null;

    /// <summary>
    /// The local sleeper's held crossings as interest points (ARCHITECTURE.md 2), from "transition likely" until arrival or cancel:
    /// the surface streamed ahead of a descent; a jump's destination,
    /// prepared till it is woken under the tunnel, then running (its arrival's first piece).
    /// </summary>
    internal void HeldCrossings(HashSet<SurfaceZone> held, HashSet<SurfaceZone> woken)
    {
        if (_streaming) held.Add(Below);
        if (Jumping is { Running: true } j && j.To.Zone is { } to)
        {
            held.Add(to);
            if (j.Woken) woken.Add(to);
        }
    }

    // ---- The world below ------------------------------------------------------------------------

    /// <summary>The sheet over the land (0 to 1): complete at the cap, the land still there under it until then.</summary>
    float OverLand(float y) => Smooth((y - Rules.Crossing.SwapFrom) / (Ceiling - Rules.Crossing.SwapFrom));

    /// <summary>How much of the sky's own clouds (and the flat deck) shows at a height: all of them under the swap, none over the cap.</summary>
    float SkyClouds(float y) => 1f - OverLand(y);

    /// <summary>How far the world below is seen from outside, 0 to 1: its rim of air shows, and the sky over you is space, over the first 600 m past the cap.</summary>
    float SeenFromOutside(float y) => Smooth((y - Ceiling) / 600f);

    /// <summary>How much of the world's air its rim shows from outside: thick air glows, thin air hardly at all.</summary>
    float AirShare => Globe.AirShare(Below.Planet?.Sky.Density ?? 0f);

    /// <summary>Lays the world below out for this drawn frame, from your height.</summary>
    void DrawWorld(float y)
    {
        if (Orbit?.Ready != true) return;
        Celestial o = Here;
        if (!o.Ready) return;
        var r = Rules.Crossing;
        SurfaceZone s = Below;
        Vector3 eye = Game.Camera.GlobalPosition;
        bool orbit = Game.InOrbit;
        if (!s.Arrived)
        {
            // Its surface hasn't arrived yet (it does while you are still far over it): the whole globe, where it is.
            DrawFar(o, eye, o.IsOrbitBody ? 1f : 1f - Orbit.Space.FadeOf(o.Body)); // its air shared with the far look as DrawOthers fades it
            return;
        }
        float cap = Ceiling, R = o.GlobeRadius;
        // The weather it shows: often while its clouds are in sight, now and then while they're under the sky's own.
        o.Globe.Weather?.Update(_frameDelta, Game.Clock, s.Weather.Sim, s.Sky, s.Planet.Look.Dust, orbit || y > s.Sky.Air.CloudBase ? GlobeWeather.LeastPeriod : 15.0);
        Lap("globe weather");
        double w = s.Planet.Width, h = s.Planet.Height;

        // Where the sheet stands: under you on the flat map where the land's own mesh shows, and in orbit under you on the
        // globe, from your true height, so the readout's altitude is the drawn ground's (owner, 24 Nov: once the band's flat
        // terms had drifted off the globe, its mountains were drawn up level with a ship at 1,218 m).
        double nx = Planets.Gen.Mathx.WrapX(eye.X, w), nz = Planets.Gen.Mathx.Wrap(eye.Z, h);
        Vector3 up = Vector3.Up, east = Vector3.Right, south = Vector3.Back;
        float height = eye.Y;
        if (orbit)
        {
            N.Vector3 q = o.ToGlobe(eye.ToNumerics());
            (nx, nz) = o.Map.MapPoint(q);
            N.Quaternion frame = N.Quaternion.Normalize(o.Turn * o.Map.Frame(nx, nz));
            (up, east, south) = (MathX.Rotate(frame, N.Vector3.UnitY).ToGodot(), MathX.Rotate(frame, N.Vector3.UnitX).ToGodot(), MathX.Rotate(frame, N.Vector3.UnitZ).ToGodot());
            height = o.SurfaceHeight(q.Length());
        }
        N.Quaternion map = o.Map.Frame(nx, nz);
        // Under the band's top, where the ground is near enough for a texel of the whole paint to be metres on the screen,
        // the ground under you is painted finer.
        if (y < BandTop) o.Globe.Near(nx, nz);
        Lap("near ground");

        // What stands in front of what. It looks the same wherever it stands on its eye rays.
        float over = OverLand(y), near, far;
        if (y >= BandTop) near = far = 0f;
        else if (orbit && y >= cap && _groundWork.Count == 0) (near, far) = (16000f, 38000f);
        else if (over > 0f)
        {
            float clear = MathF.Max(60f, y - Highest) * 0.9f;
            (near, far) = (clear * 0.8f, clear);
        }
        else (near, far) = (Game.Camera.Far * 0.9f, Game.Camera.Far * 0.99f);

        float climb = Mathf.Clamp((y - cap) / r.Band, 0f, 1f); // the true globe from the band's top: its true size in space
        float bend = Mathf.Lerp(1f / r.FlatCurve, 1f / R, climb);
        float cloudBend = Mathf.Lerp(0f, 1f / R, climb); // what the climb adds to the ground's curve: the clouds take that and not the flat land's own
        s.Sky.CloudBend = cloudBend;
        float ringRadius = Globe.RingSphere(1f / bend, R, y - cap);
        s.Sky.RingRadius = ringRadius;
        Godot.Environment env = s.Sky.Environment;
        float share = AirShare;
        // The air's colour as the land's own fog has it, in the world's own light: part haze, part the sky behind it.
        var sky = s.Planet.Sky;
        Color fog = env.FogLightColor;
        float haze = MathF.Max(sky.Haze.R + sky.Haze.G + sky.Haze.B, 0.01f);
        float day = Mathf.Clamp((fog.R + fog.G + fog.B) / haze, 0f, 1.2f);
        Color airFar = fog.Lerp(new Color(sky.Horizon.R * day, sky.Horizon.G * day, sky.Horizon.B * day), env.FogAerialPerspective);
        int umbrae = s.Sky.Umbrae(_umbra, out float umbraSun);
        Basis toWorld = s.Sky.SkyToWorld; // the sky's directions into the drawn world's (none on the ground)
        for (int i = 0; i < umbrae; i++)
        {
            Vector3 d = toWorld * new Vector3(_umbra[i].X, _umbra[i].Y, _umbra[i].Z);
            _umbra[i] = new Vector4(d.X, d.Y, d.Z, _umbra[i].W);
        }
        o.Globe.PlaceRing(new Transform3D(o.Turn.ToBasis(), o.Centre));
        o.Globe.Draw(new WorldView
        {
            Umbra = _umbra, UmbraCount = umbrae, UmbraSun = umbraSun,
            Up = up, East = east, South = south,
            MapUp = MathX.Rotate(map, N.Vector3.UnitY).ToGodot(),
            MapEast = MathX.Rotate(map, N.Vector3.UnitX).ToGodot(),
            MapSouth = MathX.Rotate(map, N.Vector3.UnitZ).ToGodot(),
            Nadir = new Vector2((float)nx, (float)nz),
            Height = MathF.Max(height - o.Sea, 2f), // over the globe's ground, its sea level; under it (a bunker) it's still the far land past what you can see
            Bend = bend,
            FlatFrom = PlanetSurface.Terrain.TerrainStreamer.RoundFrom * (1f - Smooth((y - cap) / 300f)),
            Eye = eye,
            RingRadius = ringRadius,
            RingShown = orbit ? Smooth((y - cap) / 120f) : 0f, // the sky draws it too, out to the band's top: the sheet covers the sky in front of it
            Flat = 1f - Smooth((y - cap) / r.MapWrapsBy),
            Taper = Smooth((y - cap) / 60f),
            Local = Mathf.Clamp(MathF.Min((float)nz, (float)(h - nz)) * 0.8f, 300f, 3000f),
            Relief = Mathf.Lerp(1f, (float)Rules.Globe.ReliefFar, climb),
            CloudBend = cloudBend,
            // A thin layer on the curve you see, whatever it is: the clouds you climbed through while the sheet is the flat
            // land, the same share of its radius as it closes to the globe, never a shell standing off it (owner, 22 Nov).
            CloudLift = MathF.Min(s.Sky.Air.CloudBase + s.Sky.Air.CloudThickness * 0.45f, (float)Rules.Globe.CloudHeight / bend),
            OverLand = over,
            Near = near, Far = far,
            ToSun = toWorld * s.Sky.ToSun,
            FogDensity = SurfaceShown ? env.FogDensity : 0f,
            FogColor = airFar,
            Rim = SeenFromOutside(y) * share,
            TrueDepth = orbit && y >= BandTop,
            TrueCentre = o.Centre,
        });

        // Land and sea both end with the land's own mesh, and the sheet goes on from there. A flat sea
        // running on past it would stand over the sheet's curve: a ring of water with no land in it.
        s.Streamer.FarFieldBehind = o.Globe.Visible;
        s.SeaRim = o.Globe.Visible ? s.Streamer.HorizonRim : PlanetSurface.Terrain.TerrainStreamer.NoRim;
    }

    // ---- The band ------------------------------------------------------------------------------

    /// <summary>Everything that changes over the band, set every drawn frame from your height alone.</summary>
    void PlaceSeam()
    {
        Vessel carrier = Carrier();
        Vector3 at = carrier != null ? carrier.DrawTransform.Origin : Game.Local.Body.WorldFeet;
        OrbitZone o = Orbit;
        Stars.Poll();
        o.Space.Galaxy(Stars);
        if (_band >= 1f) Near(at);
        float y = Height(at);
        if (Here.Surface == null || y >= BandTop)
        {
            AirGone = 1f;
            if (_band < 1f) AllSpace();
            FadeWrecks(1f); // the last of them, a few a frame
            _band = 1f;
            DrawWorld(y);
            return;
        }
        float f = Mathf.Clamp((y - Ceiling) / Rules.Crossing.Band, 0f, 1f);
        _band = f;
        AirGone = AirGoneAt(y);
        SurfaceZone s = Below;
        o.Space.Show(false, 0f); // first: the orbit's own environment let go before the surface's is lent to its world
        ShowSurface(true);
        Lap("surface shown");
        ShowGround(y < Ceiling);
        Lap("ground");
        SkyTurn();
        Lap("space sky");
        s.Sky.CloudDeckFade = (1f - AirGone) * SkyClouds(y); // before it is placed: a surface not seen yet has its deck at full
        Vector3 under = SurfacePoint(at, out _, out _); // where you are in the surface's own frame
        s.Sky.PlaceCloudDeck(under); // it sets the height fog, so it goes before the air is thinned
        Lap("cloud deck");
        SetSurfaceAir(AirGone, y);
        Lap("air");
        s.PlaceSea(under);
        // The star's light takes over from the planet's sun.
        float k = Smooth(f);
        var (sun, night) = SunOf(s);
        s.Sky.Sun.LightEnergy = sun * (1f - k);
        s.Sky.NightLight.LightEnergy = night * (1f - k);
        o.Space.Light(k);
        o.Space.ShowBodies(false);
        FadeWrecks(Smooth((f - 0.5f) / 0.5f));
        Lap("light and wrecks");
        DrawWorld(y);
        Lap("world below");
    }

    /// <summary>Over the band's top: the orbit's sky takes over (the surface's had already become it) and nothing of the surface is left to draw.</summary>
    void AllSpace()
    {
        OrbitZone o = Orbit;
        ShowGround(false);
        ShowSurface(false);
        o.Space.Show(true, 1f);
        o.Space.Light(1f);
        o.Space.ShowBodies(true);
    }

    /// <summary>
    /// The wrecks far off fade in up the band: none of them hangs in the planet's sky. A wreck is faded piece by piece,
    /// and all of them at once took 17 ms of a frame: they catch up a few a frame, from where the last frame stopped.
    /// </summary>
    void FadeWrecks(float fade)
    {
        List<Vessel> all = Orbit.Vessels; // its wrecks among them (OrbitZone.Wrecks), walked with no list made a frame
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < all.Count; i++)
        {
            Vessel w = all[(_wreckNext + i) % all.Count];
            if (!w.IsDerelict) continue;
            float was = _wreckFadeOf.TryGetValue(w, out float f) ? f : -1f;
            if (fade == was || (Mathf.Abs(fade - was) < 0.04f && fade is > 0f and < 1f)) continue;
            Fade(w, fade);
            w.Drawn.Visible = fade > 0.01f;
            foreach (Node n in w.View.GetChildren())
                if (n is GeometryInstance3D g) g.Transparency = 1f - fade;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds < WreckFadeMs) continue;
            _wreckNext = (_wreckNext + i + 1) % all.Count;
            return;
        }
    }

    const double WreckFadeMs = 1.0;
    readonly Dictionary<Vessel, float> _wreckFadeOf = new();

    /// <summary>A wreck's fade, kept while it is attached to its world: its handle's Detach (freed, or flown off) drops it.</summary>
    void Fade(Vessel w, float fade)
    {
        if (_wreckFadeOf.TryAdd(w, fade)) w.Attached.OnDetach(() => _wreckFadeOf.Remove(w));
        else _wreckFadeOf[w] = fade;
    }

    /// <summary>Whether a wreck's fade is kept (tests).</summary>
    public bool Fades(Vessel w) => _wreckFadeOf.ContainsKey(w);
    int _wreckNext;
}

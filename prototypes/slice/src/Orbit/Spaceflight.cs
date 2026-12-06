using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Planets.Gen;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using SurvivalVitals.Model;
using N = System.Numerics;
using Survivor = Slice.Player.Survivor;
using GameNode = Slice.Game.Game;

namespace Slice.Orbit;

/// <summary>
/// A crossing, as it happened (tests read these): where and how it went, in each zone's own frame. <c>Frame</c> is the turn it
/// carried what crossed through (the world after = Frame × the world before, for directions); MapX and MapZ are NaN between two
/// orbit worlds.
/// </summary>
public sealed record Crossing(bool Up, double MapX, double MapZ, double HeadingDegrees,
    N.Vector3 PositionBefore, N.Quaternion RotationBefore, N.Vector3 VelocityBefore,
    N.Vector3 PositionAfter, N.Quaternion RotationAfter, N.Vector3 VelocityAfter,
    N.Quaternion Frame, double Ms, IReadOnlyList<string> Audit);

/// <summary>
/// Climbing out of the atmosphere into orbit and coming back down, and what is different in space.
/// To the player the crossing is seamless: no loading screen, fade or effect, the destination made
/// ahead of them, their position, heading and velocity carried straight across.
///
/// <para><b>Up.</b> Once a climb passes part of the way to the atmosphere's top (the physics'
/// ceiling, where weight and air end), the orbit zone starts being made on worker threads, enters
/// the scene parked and is set up a piece a frame. At the top, what crosses (the vessel you fly
/// or ride, with you in it, or you alone) is recorded in orbit and committed off the main thread;
/// once that has landed it moves, in one tick, to the point over the globe that is the map point
/// under it, its height over sea level now its height over the globe's ground, its heading and
/// velocity turned into the globe's frame there (<see cref="Mapped"/>).</para>
///
/// <para><b>Down.</b> The same in reverse, coming down through the cap: the ground under you streams in ahead
/// of you on the way down, and the crossing waits until it's there. The map point under you is
/// where you come in, with the same heading (north stays north) and your velocity turned back into
/// the surface's frame. Landing: you come down where you crossed into the atmosphere; to land
/// somewhere, fly over it in orbit first (the design's rule).</para>
///
/// <para><b>The seam</b> is in <c>Spaceflight.Seam.cs</c>: the air thickens to the cap, the land hands over behind it,
/// and it thins to black space with the world curving away below.</para>
///
/// <para><b>In space</b> the suit breathes from its own oxygen (in vacuum the helmet seals and the
/// air runs down; a cockpit refills it), the Sleeper tool's gather mode salvages a wreck's blocks
/// (about a third of each bill back), its core item claims a wreck with no core, and E forces a
/// wreck's dead doors. A vessel nobody is in waits at a zone's edge instead of crossing.</para>
///
/// A zone you aren't in stays in the scene, parked (its world paused whole: <see cref="OwnWorld.Park"/>), exactly as it
/// was left, so going back to it costs no reload.
/// </summary>
public partial class Spaceflight : Node
{
    public Game.Game Game;
    public OrbitRules Rules = OrbitRules.Shared;

    /// <summary>The orbit round the planet, once a climb out has started it.</summary>
    public OrbitZone Orbit { get; private set; }

    /// <summary>Where everything is, on disk (saves' persistence core), committed before each crossing.</summary>
    public ZoneLedger Ledger { get; private set; }

    /// <summary>What the Sleepers have discovered, on every map level: their faction record's (ARCHITECTURE.md 3).</summary>
    Charts Charts => Game.SleepersFaction.Charts;

    /// <summary>Every crossing so far, in order.</summary>
    public readonly List<Crossing> Crossings = new();

    /// <summary>Where the ledger's files go (tests point it at their own folder).</summary>
    public string LedgerFolder;

    /// <summary>The crossing waiting for its record to land (the vessel flies on meanwhile), or null.</summary>
    sealed record Pending(Vessel Carrier, SurfaceZone To);
    Pending _pending;


    float _surfaceFar = 12000f;
    Func<Pos, double, Exposure> _surfaceAir;
    readonly Dictionary<object, string> _ids = new(ReferenceEqualityComparer.Instance);
    int _nextId;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 6; // after the game's own after-physics step (5): positions are final
        ProcessPriority = 100;      // after the zones and the game have placed everything this frame
    }

    /// <summary>A zone waiting out of the scene is freed with the game (a made orbit that never entered it), and anything lent given back.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationPredelete) return;
        FreeLoose();
        foreach (var (n, _) in Lent.Nodes.ToList()) Lent.Return(n);
    }

    /// <summary>The crossing height of the body you are near, on or over, m.</summary>
    float Ceiling => Below.Physics.Zone.Ceiling;

    /// <summary>The highest ground of the body you are near, on or over, m.</summary>
    public float Highest
    {
        get
        {
            SurfaceZone s = Below;
            if (_highest.TryGetValue(s, out float h)) return h;
            if (!s.Arrived) return 0f;
            return _highest[s] = s.Planet.Map.Elevation.Max();
        }
    }

    /// <summary>The highest anything you were in stood on the surface, m: the cap holds it (tests read this).</summary>
    public float HighestInAir { get; private set; }

    /// <summary>Ticks spent waiting at the cap for the orbit to be ready (tests read this).</summary>
    public int TicksHeldAtCap { get; private set; }

    /// <summary>
    /// The planet is made: orbit starts just over its cloud tops. This is the physics' one altitude
    /// switch, so weight, the air and the handling model's space rules end where the crossing is.
    /// </summary>
    internal void PlanetBuilt()
    {
        SurfaceZone s = Game.Surface;
        _highest[s] = s.Planet.Map.Elevation.Max();
        float altitude = Rules.OrbitAltitude(s.Planet.Sky.Air.Kind.ToString());
        s.Physics.Zone.Ceiling = altitude;
        s.Ground.Ceiling = altitude;
        GD.Print($"orbit starts at {altitude:F0} m on this world ({s.Planet.Sky.Air.Kind} air, highest ground {Highest:F0} m)");
    }

    /// <summary>What crosses with you: the vessel you sit in or ride in its cabin (null: you alone).</summary>
    Vessel Carrier()
    {
        Survivor s = Game.Local.Body;
        if (s.Seated != null) return s.Seated;
        Vessel aboard = s.Aboard;
        return aboard != null && !aboard.IsDerelict && aboard.Flight != null ? aboard : null;
    }

    public override void _PhysicsProcess(double delta)
    {
        GameNode g = Game;
        if (g.Phase != Phase.Playing || g.Local == null) return;
        OrbitComing();
        long aloft = Stopwatch.GetTimestamp();
        WeatherAloft(delta);
        if (g.InOrbit) SpentInOrbit["weather aloft (a tick)"] = SpentInOrbit.GetValueOrDefault("weather aloft (a tick)") + Stopwatch.GetElapsedTime(aloft).TotalMilliseconds;
        if (g.Local.Suit.Dead) return;
        if (++_chartTick % 30 == 0) Chart();
        // Afloat in a structure you right yourself with its decks, so a door in a tilted hull fits you.
        Survivor s = g.Local.Body;
        if (s.Seated == null && s.Body.Frame != null && s.Legs.Floating) Riding.SetUp(s.Body, N.Vector3.UnitY);
        JetpackInZeroG(s);
        TickJump(delta);
        if (Jumping?.Holding == true) { } // held in the tunnel: no crossing
        else if (_pending != null)
        {
            if (Ledger.Committing) HoldAtSeam(_pending);
            else FinishCrossing();
        }
        else if (g.InOrbit) WatchOrbit();
        else WatchSurface();
        HoldOthersAtTheEdge();
    }

    /// <summary>The orbit, once made, enters the scene parked and is set up a piece a frame.</summary>
    void OrbitComing()
    {
        if (Orbit == null) return;
        if (!Orbit.IsInsideTree())
        {
            if (Orbit.Prepared) Game.AddWorld(Orbit);
            return;
        }
        Orbit.BuildStep();
        if (!Orbit.Ready || !_laidOut.Add(Orbit)) return;
        // Its wrecks wait hidden, as they are left on every way down: they fade in up the band, never all at once at the crossing.
        foreach (Vessel w in Orbit.Wrecks)
        {
            w.Node.Visible = false;
            Fade(w, 0f);
        }
    }

    /// <summary>The orbits whose wrecks are laid out for a climb into them (hidden, to fade in up the band), or that are arrived in over it.</summary>
    readonly HashSet<OrbitZone> _laidOut = new();

    int _chartTick;
    readonly DepositFinder _deposits = new();

    /// <summary>The chart key of the place in view from the bunker's way out (found from the start, alongside the bunker), or null if the start has none in view.</summary>
    public string StartPlaceKey { get; private set; }

    /// <summary>Charts the place in view from the bunker's way out, for good and from the first moment. Does nothing twice.</summary>
    public void ChartStartPlace()
    {
        if (Game.Bunker is not { Poi: { } seen, Landmark: not null } bunker) return;
        SurfaceZone world = bunker.Pods[0].World;
        var planet = world.Planet;
        for (int i = 0; i < planet.Pois.Count; i++)
            if (planet.Pois[i] == seen)
            {
                 Charts.Find(WorldKeyOf(world), $"poi{i}", seen.Name, seen.Origin.X, seen.Origin.Z, "place");
                StartPlaceKey = $"poi{i}";
                return;
            }
    }

    /// <summary>A couple of times a second: what is near you comes onto the charts.</summary>
    void Chart()
    {
        GameNode g = Game;
        Vector3 at = g.Local.Body.WorldFeet;
        // Where you are is charted, and with it everything a jump away.
        if (Stars is { Here: >= 0 } stars) Charts.Visited.Add(stars.Here);
        if (g.InOrbit)
        {
            OrbitZone o = Orbit;
            if (o != FirstOrbit) return; // the map charts the start world's wrecks round it; another world's wait for their own chart
            foreach (Vessel w in o.Wrecks)
            {
                Vector3 p = w.Body.Position.ToGodot();
                N.Vector3 q = o.ToGlobe(p.ToNumerics());
                Charts.SeeWreck(w.Derelict.Id, w.Derelict.Name, p.DistanceTo(at), q.Length() / (o.GlobeRadius * 4f), MathF.Atan2(q.Z, q.X), w.Derelict.Site.Kind);
            }
            return;
        }
        // Each body's places and deposits go on its own chart: a moon's are marked on the moon, never on the world.
        SurfaceZone zone = g.Zone;
        var planet = zone.Planet;
        if (planet == null) return;
        WorldKey on = WorldKeyOf(zone);
        double x = Mathx.WrapX(at.X, planet.Width), z = Mathx.Wrap(at.Z, planet.Height);
        Charts.LookAround(on, planet.Pois.Select((p, i) => ($"poi{i}", p.Name, (double)p.Origin.X, (double)p.Origin.Z)), x, z, planet.Width, planet.Height);
        // The place in view from the bunker's way out is known from the first moment; every other place waits to be come near (or pinged).
        ChartStartPlace();
        // A deposit is charted once you have been near it (a ping only marks it for a while).
        float near = zone.Data.Progress.Xp.DepositRadius;
        foreach (var (kind, d) in _deposits.Near(zone, at))
            if (new Vector2(d.X - at.X, d.Z - at.Z).Length() <= near) Charts.Find(on, $"deposit:{Mathf.RoundToInt(d.X)},{Mathf.RoundToInt(d.Z)}", kind, Mathx.WrapX(d.X, planet.Width), Mathx.Wrap(d.Z, planet.Height), "deposit");
    }

    /// <summary>
    /// A world's key (ARCHITECTURE.md 4): the game's seed, the star whose system holds it, its body there and its layer. A world with
    /// no body of its own is its system's home world.
    /// </summary>
    public WorldKey WorldKeyOf(SurfaceZone z)
    {
        Abroad of = new[] { Away, _coming }.FirstOrDefault(a => a != null && a.Zones.Contains(z));
        PlanetSurface.Skies.StarSystem system = of == null ? HomeSystem : of.System;
        PlanetSurface.Skies.Orbiter body = z is OrbitZone o ? o.Home.Body : z.Body ?? system.Home;
        return WorldKey.At(Game.World.Seed, of == null ? HomeStar : of.Star, IndexOf(system, body), z is OrbitZone ? Layer.Orbit : Layer.Surface);
    }

    /// <summary>
    /// The orbit from the first moment of a game (the loading screen calls this until it's there): its
    /// globe is the far land past the surface's own at every height, on foot too. True once it's ready.
    /// </summary>
    public bool LoadOrbit()
    {
        StartOrbit();
        OrbitComing();
        return Orbit.Ready;
    }

    /// <summary>Starts making the orbit now, if it isn't already.</summary>
    public void StartOrbit()
    {
        if (Orbit != null) return;
        // The globe's clouds are the sky's: the same coverage over the map, as it stands now.
        SurfaceZone s = Game.Surface;
        PlanetSurface.Skies.CloudCoverage clouds = s.Sky.Clouds;
        float cover = MathF.Max(s.Sky.Air.CloudCover, (float)Rules.Globe.CloudCoverAtLeast), w = (float)s.Planet.Width, h = (float)s.Planet.Height;
        Vector2 drift = s.Sky.CloudDrift, scale = s.Sky.CloudScale;
        Func<float, float, float> coverage = clouds == null ? null : (u, v) => clouds.Coverage(u * w, v * h, cover, drift, scale);
        Orbit = new OrbitZone(s.Planet, s.Data, Rules, Ceiling, coverage)
        {
            Settings = Game.Settings, View = Game, Visible = false, Surfaces = s.Sky.Surfaces,
        };
        Ledger = new ZoneLedger(LedgerFolder ?? System.IO.Path.Combine(OS.GetUserDataDir(), "zones", $"{Game.World.Seed}")) { Kept = KeptInLedger };
        Orbit.Home.Surface = s;
        Orbit.Days = () => Below.Sky.Days;
        LightBodies(s);
        MakeMoons();
    }

    /// <summary>A surface's sky lights the other bodies in it as space lights their globes up close: no pop as one hands over to the other.</summary>
    void LightBodies(SurfaceZone s) => s.Sky.LightBodies(Rules.Space.SunEnergy, new Color(Rules.Space.Ambient[0], Rules.Space.Ambient[1], Rules.Space.Ambient[2]));

    /// <summary>The jetpack firing in zero g: floating free and pushing in some direction (its hiss, the figure's pose).</summary>
    public bool EvaThrusting { get; private set; }

    /// <summary>
    /// In zero g the jetpack is how you move, with the keys it has on the ground: WASD along your
    /// look, Space up and Ctrl down, in any direction; sprint pushes harder. Let go and you drift.
    /// </summary>
    void JetpackInZeroG(Survivor s)
    {
        var legs = s.Legs;
        legs.ZeroGSpeed = legs.Sprint ? Rules.Space.JetpackSprint : Rules.Space.JetpackSpeed;
        legs.ZeroGAccel = Rules.Space.JetpackAccel;
        EvaThrusting = s.Seated == null && s.OnBike == null && legs.Floating && (legs.Move.LengthSquared() > 1e-4f || MathF.Abs(legs.Vertical) > 1e-3f);
    }

    // ---- Up ------------------------------------------------------------------------------------

    void WatchSurface()
    {
        Vessel carrier = Carrier();
        float y = carrier != null ? carrier.Body.Position.Y : Game.Local.Body.WorldFeet.Y;
        if (y > Ceiling * Rules.Crossing.PreloadAt) StartOrbit();
        if (y < Ceiling)
        {
            HighestInAir = MathF.Max(HighestInAir, y);
            return;
        }
        // The cap: nothing stands in the atmosphere over it, ever. It crosses here.
        HoldAtCap(carrier);
        // Hover only works close to the ground: a craft in Hover Mode never crosses, however it got up here.
        if (carrier?.Structure.Mode == CoreMode.Hover) return;
        if (Orbit?.Ready == true) BeginCrossing(carrier, Orbit);
        else TicksHeldAtCap++;
    }

    /// <summary>
    /// What you are in stands at the cap, moving on: it keeps its speed for the crossing, which carries it on over. Coming down in
    /// orbit, it waits a metre under the cap instead (<see cref="HeldUnderCap"/>).
    /// </summary>
    void HoldAtCap(Vessel carrier)
    {
        Body b = carrier?.Body ?? Game.Local.Body.Body;
        if (Game.InOrbit ? HeldUnderCap(b) : b.Position.Y > Ceiling)
        {
            if (!Game.InOrbit) b.Position = b.Position with { Y = Ceiling };
            (carrier?.Binding as BodyBinding ?? Game.Local.Body.Binding).Teleport();
        }
        if (!Game.InOrbit) HighestInAir = MathF.Max(HighestInAir, b.Position.Y);
    }

    /// <summary>Coming down, waiting for its record: a metre under the cap, put back there if it came lower, still coming down, so it goes on down once it crosses. Whether it was moved.</summary>
    bool HeldUnderCap(Body b)
    {
        Vector3 at = b.Position.ToGodot();
        if (Height(at) >= Ceiling - 1f) return false;
        b.Position = (Here.Centre + (at - Here.Centre).Normalized() * Here.RadiusFor(Ceiling - 1f)).ToNumerics();
        return true;
    }

    /// <summary>
    /// A crossing's move (ARCHITECTURE.md 4c), at once and in memory: what crosses goes into the zone (<see cref="Handover.Move"/>),
    /// the crosser's record is marked dirty with its new zone, and the view goes with the sleeper.
    /// </summary>
    void Move(SurfaceZone from, SurfaceZone to, Survivor s, Vessel carrier, N.Vector3 at, N.Quaternion rotation, N.Vector3 velocity)
    {
        Handover.Move(from, to, s, carrier, at, rotation, velocity);
        Ledger.Moved(carrier != null ? IdOf(carrier) : ZoneLedger.Sleeper, ZoneName(to));
        Game.EnterZone(to);
    }

    /// <summary>
    /// Where a crossing puts what crosses, in the world it goes to, and the turn that carries it there (ARCHITECTURE.md 2,
    /// "Frames": every world keeps its own frame, and nothing but the crosser moves). A surface's frame at the crossing is its
    /// map's at the place under it; an orbit's is its own; between two orbit worlds the pose goes through the system's frame on
    /// the one clock. Its velocity turns with it and nothing is added: what it moved by, it moves by. The map place under it
    /// comes back too (NaN between two orbits).
    /// </summary>
    (N.Vector3 At, N.Quaternion Turn, double X, double Z) Mapped(SurfaceZone from, SurfaceZone to, Body b)
    {
        Celestial c = Here;
        if (to is OrbitZone into && from is OrbitZone left)
            return (FromSystem(into, ToSystem(left, b.Position)), N.Quaternion.Normalize(N.Quaternion.Conjugate(WorldToSystem(into)) * WorldToSystem(left)), double.NaN, double.NaN);
        if (to is OrbitZone)
        {
            double x = Mathx.WrapX(b.Position.X, from.Planet.Width), z = Mathx.Wrap(b.Position.Z, from.Planet.Height);
            return (c.FromSurface(x, z, b.Position.Y), c.SurfaceTurn(x, z), x, z);
        }
        Vector3 p = SurfacePoint(b.Position.ToGodot(), out double mx, out double mz);
        return (p.ToNumerics(), N.Quaternion.Conjugate(c.SurfaceTurn(mx, mz)), mx, mz);
    }

    /// <summary>
    /// The one crossing, every way it goes: up out of a world's air into its orbit, down out of an orbit onto the ground under
    /// it, or out of one orbit world into the one it touches. What crosses is carried into the world it goes to (<see cref="Mapped"/>)
    /// as the local sleeper's world changes (<see cref="Enter"/>).
    /// </summary>
    void Cross(Vessel carrier, SurfaceZone to)
    {
        GameNode g = Game;
        var watch = Stopwatch.StartNew();
        SurfaceZone from = g.Zone;
        Survivor s = g.Local.Body;
        Body b = carrier?.Body ?? s.Body;
        var totals = ZoneLedger.Totals(Holders());
        bool up = from is not OrbitZone, down = to is not OrbitZone;
        var (at, turn, x, z) = Mapped(from, to, b);
        N.Vector3 p = b.Position, v = b.Velocity;
        N.Quaternion r = b.Rotation;
        if (up) _leftAt[Here] = p.ToGodot();
        string steps = Enter(from, to, () => Move(from, to, s, carrier, at, N.Quaternion.Normalize(turn * r), N.Vector3.Transform(v, turn)));
        GD.Print($"[crossing {(up ? "up" : down ? "down" : "over")} into {to.Name}, ms in all by: {steps}]");
        if (up) g.Local.Progress.Discover("orbit", 60, "reached orbit");
        else if (down && to != g.Surface) g.Local.Progress.Discover("moon", 120, "landed on the moon");
        N.Quaternion surfaceTurn = up ? r : b.Rotation; // its heading over the map, where there is one
        Crossings.Add(new Crossing(up, x, z, double.IsNaN(x) ? double.NaN : GlobeMap.HeadingDegrees(surfaceTurn), p, r, v, b.Position, b.Rotation, b.Velocity, turn, watch.Elapsed.TotalMilliseconds, Ledger.Audit(Holders(), totals)));
        Report();
    }

    /// <summary>
    /// The local sleeper's world becomes another (ARCHITECTURE.md 2), by one path: a crossing (<see cref="Cross"/>), or waking again in
    /// a pod on another world (<see cref="WakeIn"/>). The world gone to is woken and drawn and the one left parked as it was; the seam
    /// follows (a surface left keeps its look, the body below is the one entered, an orbit entered is the one flown in); the suit
    /// breathes the world it is in. <paramref name="move"/> puts what goes into the world entered. Returns its steps' times, ms.
    /// </summary>
    string Enter(SurfaceZone from, SurfaceZone to, Action move)
    {
        GameNode g = Game;
        var watch = Stopwatch.StartNew();
        bool up = from is not OrbitZone, down = to is not OrbitZone;
        if (up)
        {
            _surfaceFar = g.Camera.Far;
            if (from == g.Surface) _surfaceAir ??= g.Local.Suit.Sim.Environment;
            HoldSurfaceBehind();
        }
        if (down && to != Below) Toward(to); // straight from one body's ground or space onto another's (waking again)
        if (down) ReleaseSurface();
        string laid = Ms(watch);
        OwnWorld.Of(to).Run();
        to.Visible = true;
        if (down) to.Use();
        string woken = Ms(watch);
        move();
        string moved = Ms(watch);
        if (from is OrbitZone o && !down) LeaveOrbit(o);
        else
        {
            OwnWorld.Of(from).Park(); // it waits, exactly as it was left (the surface's sky still on screen: the seam lends it)
            if (!up) from.Visible = false;
        }
        if (!up && !down) InOrbitOf((OrbitZone)to);
        Breathe(g.Local.Suit, to);
        return $"laid out {laid}, woken {woken}, moved {moved}, left {Ms(watch)}";
    }

    /// <summary>The body below is <paramref name="to"/>'s from now: the surface that was is hidden as it was, and the orbit holding the one entered is the one you are in.</summary>
    void Toward(SurfaceZone to)
    {
        ShowSurface(false);
        OrbitZone o = OrbitsHere.First(z => z.Bodies.Exists(c => c.Surface == to));
        if (o != Orbit) InOrbitOf(o);
        _here = o.Bodies.Find(c => c.Surface == to);
        _sky = null;
    }

    /// <summary>A suit breathes the world it is in: nothing in space or on an airless world, else that world's air.</summary>
    void Breathe(Suit suit, SurfaceZone world)
    {
        if (world is OrbitZone)
        {
            suit.Sim.Environment = Vacuum;
            suit.Beyond = Space;
        }
        else if (world == Game.Surface)
        {
            if (_surfaceAir != null) suit.Sim.Environment = _surfaceAir;
            suit.Beyond = null;
        }
        else
        {
            suit.Sim.Environment = Vacuum;
            suit.Beyond = world.Planet.Sky.Density < SurfaceWeather.NoAir ? Space : null;
        }
    }

    /// <summary>Whether a world is in the system you are in (the start system's, or the star's you folded to).</summary>
    public bool InSystemHere(SurfaceZone world) => IsAbroad(world) == (Away != null);

    /// <summary>
    /// The local sleeper wakes again in a pod on another world of this system (<see cref="Game.Game.Respawn"/>): <paramref name="wake"/>
    /// gives them their new body there, their record's world is that one, and the view goes with them.
    /// </summary>
    internal void WakeIn(SurfaceZone from, SurfaceZone to, Action wake) => Enter(from, to, () =>
    {
        wake();
        Ledger.Moved(ZoneLedger.Sleeper, ZoneName(to));
        Game.EnterZone(to);
    });

    // ---- Down ----------------------------------------------------------------------------------

    void WatchOrbit()
    {
        Vessel carrier = Carrier();
        Body b = carrier?.Body ?? Game.Local.Body.Body;
        Vector3 at = carrier != null ? b.Position.ToGodot() : Game.Local.Body.WorldFeet;
        Vector3 v = (carrier != null ? b.Velocity : b.WorldVelocity).ToGodot();
        // Out of one orbit world into the one it touches, across the seam between them.
        if (_band >= 1f && Neighbour(at) is { } next)
        {
            BeginCrossing(carrier, next);
            return;
        }
        if (Here.Surface == null) return; // no ground under a giant's, the star's or a belt's space: no crossing
        float y = Height(at);
        Vector3 up = (at - Here.Centre).Normalized();
        float inwards = v.Dot(up);
        // Well ahead of the band the ground under you starts streaming in.
        Vector3 under = SurfacePoint(at, out _, out _);
        StreamAhead(inwards < 0f && y < Ceiling + Rules.Crossing.Band * Rules.Crossing.StreamAhead || y < Ceiling, under);
        if (y >= Ceiling || inwards >= 0f) return;
        if (Here.Ready && Below.Arrived && Below.Streamer.ReadyAround(under, 1, needCollision: false))
        {
            BeginCrossing(carrier, Below);
            return;
        }
        // The ground isn't there yet: the crossing waits at the cap until it is.
        b.Velocity -= (up * inwards).ToNumerics();
        (carrier?.Binding as BodyBinding ?? Game.Local.Body.Binding).Teleport();
    }

    /// <summary>
    /// The touching orbit world flown into, if any: the one whose own body is nearer than every body of the world you are in,
    /// by <see cref="OrbitRules.SpaceRules.SeamSlack"/> (the seam between them, crossed one way a little past where it is crossed
    /// back, so it never flickers).
    /// </summary>
    OrbitZone Neighbour(Vector3 at)
    {
        OrbitZone o = Orbit;
        if (o.Neighbours.Count == 0) return null;
        float own = float.MaxValue;
        foreach (Celestial c in o.Bodies) own = MathF.Min(own, at.DistanceTo(c.Centre));
        foreach (Celestial n in o.Neighbours)
            if (at.DistanceTo(n.Centre) < own - Rules.Space.SeamSlack) return OrbitOf(n.Body);
        return null;
    }

    /// <summary>A crossing's time so far, for its printed steps: where its frame goes, which must not show as a hitch.</summary>
    static string Ms(Stopwatch watch) => watch.Elapsed.TotalMilliseconds.ToString("F1");

    string Where(double x, double z)
    {
        double latitude = 90 - z / Here.Map.Height * 180, longitude = x / Here.Map.Width * 360;
        return $"{Math.Abs(latitude):F0}°{(latitude >= 0 ? "N" : "S")} {longitude:F0}°E";
    }

    // ---- The record, and the crossing's report -------------------------------------------------

    /// <summary>Everything's record and the crosser's new zone start for the disk; the crossing happens once they've landed.</summary>
    void BeginCrossing(Vessel carrier, SurfaceZone to)
    {
        string id = carrier != null ? IdOf(carrier) : ZoneLedger.Sleeper;
        if (Ledger.Begin(Holders(), id, ZoneName(to))) _pending = new Pending(carrier, to);
        else Refused();
    }

    void FinishCrossing()
    {
        Pending p = _pending;
        _pending = null;
        if (!Ledger.Finish())
        {
            Refused();
            return;
        }
        Cross(p.Carrier, p.To);
    }

    /// <summary>
    /// While a crossing's record lands: a climb or a descent waits at the cap (<see cref="HoldAtCap"/>); between two orbit worlds it
    /// flies on.
    /// </summary>
    void HoldAtSeam(Pending p)
    {
        if (p.To is not OrbitZone || !Game.InOrbit) HoldAtCap(p.Carrier);
    }

    void Refused()
    {
        Game.Say($"CROSSING REFUSED · {Ledger.Trouble}", Tones.Warning);
        GD.PrintErr($"crossing refused: {Ledger.Trouble}");
    }

    void Report()
    {
        foreach (string problem in Crossings[^1].Audit) GD.PrintErr($"crossing audit: {problem}");
    }

    /// <summary>Everything that holds items or blocks, in both zones, with where it is (the ledger's view).</summary>
    public IEnumerable<Holder> Holders()
    {
        GameNode g = Game;
        Survivor s = g.Local.Body;
        Vessel aboard = s.Seated ?? (s.Body.Frame != null ? s.Aboard : null);
        string sleeperZone = aboard != null ? ZoneLedger.Cabin(IdOf(aboard)) : ZoneName(s.Zone);
        yield return new Holder(ZoneLedger.Sleeper, "sleeper", sleeperZone, aboard != null ? IdOf(aboard) : null, "Sleeper", g.Local.Pack.Storage.Contents, 0, GalHack.Claims.Claim.Sleepers);
        foreach (SurfaceZone zone in AllZones())
        {
            if (zone == null || !zone.IsNodeReady()) continue; // not set up yet: nothing in it
            string name = ZoneName(zone);
            bool freed = IsAbroad(zone); // freed when its system is left: where each thing is goes in its record, to be put back
            foreach (Vessel v in zone.Vessels)
            {
                Bill items = v.Storage.Contents;
                foreach (var c in v.Machines.Values) Add(items, c.Tray);
                yield return new Holder(IdOf(v), "structure", name, null, v.Name, items, v.Structure.Count, v.Structure.Claim, freed ? PlacingOf(v, zone) : null);
            }
            foreach (Lootable l in zone.Loot.All)
                yield return new Holder(IdOf(l), "container", name, null, l.Name, l.Storage.Contents, 0, l.Claim, freed ? PlacingOf(l, zone) : null);
            foreach (Device d in zone.Devices)
            {
                Bill items = d.Storage?.Contents ?? new Bill();
                if (d.Constructor != null) Add(items, d.Constructor.Tray);
                yield return new Holder(IdOf(d), "device", name, null, d.Label, items, 0, d.Claim);
            }
        }
    }

    static void Add(Bill to, Bill from)
    {
        foreach (var (id, n) in from) to.Add(id, n);
    }

    string ZoneName(SurfaceZone z) => NameOf(z);

    /// <summary>A record id that stays with a thing for the game.</summary>
    string IdOf(object thing)
    {
        if (_ids.TryGetValue(thing, out string id)) return id;
        id = thing switch
        {
            Vessel v when v == Game.Bunker?.Ruin => "bunker",
            Vessel { Derelict: not null } v => ("wreck-" + WreckPrefix(v) + v.Derelict.Id) is var w ? w[..Math.Min(64, w.Length)] : null,
            Vessel => $"structure-{++_nextId}",
            Lootable => $"container-{++_nextId}",
            Device => $"device-{++_nextId}",
            _ => $"thing-{++_nextId}",
        };
        _ids[thing] = id;
        return id;
    }

    // ---- Edges ---------------------------------------------------------------------------------

    /// <summary>A vessel nobody is in (holding course on its autopilot) waits at its zone's edge rather than crossing alone.</summary>
    void HoldOthersAtTheEdge()
    {
        GameNode g = Game;
        Vessel carrier = Carrier();
        foreach (Vessel v in g.Zone.Vessels)
        {
            if (v == carrier && v.Structure.Mode != CoreMode.Hover || v.Flight == null || v.Controller?.Frozen != false) continue;
            if (g.Zone is OrbitZone orbit)
            {
                Vector3 p = v.Body.Position.ToGodot();
                Celestial near = orbit.OwnerOf(p);
                if (near.AboveShell(p) > 1f) continue;
                Vector3 up = (p - near.Centre).Normalized();
                v.Body.Position = (near.Centre + up * (near.ShellRadius + 1f)).ToNumerics();
                float inward = v.Body.Velocity.ToGodot().Dot(up);
                if (inward < 0f) v.Body.Velocity -= (up * inward).ToNumerics();
            }
            else if (v.Body.Position.Y > Ceiling - 1f)
            {
                v.Body.Position = v.Body.Position with { Y = Ceiling - 1f };
                if (v.Body.Velocity.Y > 0f) v.Body.Velocity = v.Body.Velocity with { Y = 0f };
            }
            else continue;
            v.Binding.Teleport();
        }
    }

    // ---- The suit in space ---------------------------------------------------------------------

    /// <summary>
    /// Space as the suit feels it: the suit's own rule for rooms (a sealed room's air follows its
    /// structure's power, as on the surface), with <see cref="Space"/> outside. A chair in an open
    /// hull is still in vacuum.
    /// </summary>
    Exposure Vacuum(Pos p, double time) => Game.Local.Suit.Exposure(p, time);

    /// <summary>Space itself: no air (the helmet seals, the suit's oxygen runs down), a sealed suit's slow chill, background radiation.</summary>
    public Exposure Space(Pos p, double time) => new(Rules.Space.VacuumC, 0, Rules.Space.Radiation, null, "Space", double.PositiveInfinity);
}

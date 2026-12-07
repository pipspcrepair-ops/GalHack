using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Worlds;

/// <summary>
/// Every world of the system as zones (the design's planet, moon and gas giant orbits): the start world's orbit, and one
/// more for each other world gone to, made from its seed and the system's rules the first time a warp spools for it or a
/// flight comes near it.
/// <list type="bullet">
/// <item>A world with ground: its orbit round its own globe, its surface, and a surface for each moon near enough to be in
/// its orbit world (<see cref="Stays"/>), all made the way the start world's are and landed on through the same crossing. A
/// moon farther out has an orbit world of its own; where two worlds touch (<see cref="Touches"/>) a flight crosses from one
/// into the other, and past that a short warp takes you.</item>
/// <item>A gas giant, the star or a belt has no ground: its orbit is space in its own frame, centred on the high orbit it
/// was made to arrive at, its giant or star drawn by space's sky and solid at its true radius where that comes into the zone.</item>
/// </list>
/// Each zone keeps its own fixed frame, so nothing is matched on arrival or moved to suit one. Each is a Godot world of its own
/// (<see cref="AddWorld"/>). A zone left waits parked as it was, with everything in it, its records the ledger's like
/// every other zone's; nothing is kept in any other store.
/// </summary>
public partial class WorldManager
{
    /// <summary>What making an orbit is doing this tick (the jump's slowest piece is named by it).</summary>
    internal string Doing;

    /// <summary>
    /// The start world is made: its system's light, sky and far looks are its sky's, and orbit starts just over its cloud tops. This
    /// is the physics' one altitude switch, so weight, the air and the handling model's space rules end where the crossing is.
    /// </summary>
    internal void PlanetBuilt()
    {
        SurfaceZone s = Game.Surface;
        (Home.Light, Home.Stars, Home.Surfaces) = (s.Planet.Sky, s.Sky.Stars, s.Sky.Surfaces);
        float altitude = Rules.OrbitAltitude(s.Planet.Sky.Air.Kind.ToString());
        s.Physics.Zone.Ceiling = altitude;
        s.Stuck.Ceiling = altitude;
        GD.Print($"orbit starts at {altitude:F0} m on this world ({s.Planet.Sky.Air.Kind} air, highest ground {s.Planet.Map.Elevation.Max():F0} m)");
    }

    /// <summary>
    /// The orbit round the start world, made now: its globe is the far land past the surface's own at every height, its clouds
    /// the sky's (the same coverage over the map, as it stands now), its moons near enough to stay in it given surfaces of their
    /// own, and the ledger with it.
    /// </summary>
    internal OrbitZone MakeStartOrbit()
    {
        SurfaceZone s = Game.Surface;
        PlanetSurface.Skies.CloudCoverage clouds = s.Sky.Clouds;
        float cover = MathF.Max(s.Sky.Air.CloudCover, (float)Rules.Globe.CloudCoverAtLeast), w = (float)s.Planet.Width, h = (float)s.Planet.Height;
        Vector2 drift = s.Sky.CloudDrift, scale = s.Sky.CloudScale;
        Func<float, float, float> coverage = clouds == null ? null : (u, v) => clouds.Coverage(u * w, v * h, cover, drift, scale);
        var orbit = new OrbitZone(s.Planet, s.Data, Rules, s.Physics.Zone.Ceiling, coverage)
        {
            Settings = Game.Settings, View = Game, Visible = false, Surfaces = s.Sky.Surfaces,
        };
        Home.Orbits.Add(orbit);
        Ledger = new ZoneLedger(Game.LedgerFolder ?? System.IO.Path.Combine(OS.GetUserDataDir(), "zones", $"{Game.World.Seed}")) { Kept = KeptInLedger };
        orbit.Home.Surface = s;
        orbit.Days = () => Days();
        LightBodies(s);
        MakeMoons(orbit);
        return orbit;
    }

    /// <summary>A surface's sky lights the other bodies in it as space lights their globes up close: no pop as one hands over to the other.</summary>
    void LightBodies(SurfaceZone s) => s.Sky.LightBodies(Rules.Space.SunEnergy, new Color(Rules.Space.Ambient[0], Rules.Space.Ambient[1], Rules.Space.Ambient[2]));

    /// <summary>A parked surface draws and lights nothing: its sky's environment and its light field are off.</summary>
    internal static void Mute(SurfaceZone zone)
    {
        foreach (WorldEnvironment w in zone.Sky.GetChildren().OfType<WorldEnvironment>()) w.Environment = null;
        if (zone.Light != null) zone.Light.Active = false;
    }

    /// <summary>
    /// Every moon near enough to be in the start world's orbit world (the start world's own, and on a giant's moon a sister
    /// sharing her orbit), each with a surface of its own made from its own spec by the world's generator on worker threads:
    /// the thruster moon's from the first moment, every other one's once you come within <see cref="OrbitRules.SpaceRules.MakeMoonWithin"/>
    /// of it. Each waits parked (out of the physics and hidden) until you land on it; its sky is the system's seen from it, its
    /// gravity its own, its crossing the same hard cap as every world's. A moon farther out is an orbit world of its own.
    /// </summary>
    void MakeMoons(OrbitZone orbit)
    {
        SurfaceZone home = Game.Surface;
        StarSystem model = home.Planet.StarSystem;
        if (orbit.Moon != null) return;
        float ceiling = Rules.OrbitAltitude("default");
        foreach (Orbiter moon in model.Bodies.Where(b => b.Kind == OrbiterKind.Moon && b != model.Home && b.Spec != null && Stays(Rules, model.Home, b))
                     .OrderBy(b => b != model.FuelMoon))
            orbit.AddMoon(moon, BodyZone(moon, Home, now: moon == model.FuelMoon), ceiling);
    }

    /// <summary>The body whose orbit world a body is in: the body itself if it circles the star or stands far from what it circles, else what it circles, up the chain.</summary>
    internal Orbiter RootOf(Orbiter b)
    {
        while (b.Parent is { Kind: not OrbiterKind.Star } parent && Stays(Rules, parent, b)) b = parent;
        return b;
    }

    /// <summary>The body circling the star whose family a body is of (itself, or the world or giant its moons go round): a warp within it is a short one.</summary>
    public static Orbiter Circling(Orbiter b)
    {
        while (b.Parent is { Kind: not OrbiterKind.Star } parent) b = parent;
        return b;
    }

    /// <summary>
    /// How far from its centre a body's space reaches, m: the top of its crossing band and as far again as it carries what is
    /// near it along (<see cref="OrbitRules.SpaceRules.ReachPast"/>), as its zone sizes it. A body with no ground has none to
    /// stand in another's world by, or to be flown to.
    /// </summary>
    public static float ReachOf(OrbitRules rules, Orbiter b) => b.Spec == null ? float.PositiveInfinity
        : OrbitZone.GlobeRadiusOf(b.Spec.WidthMeters, rules) + rules.OrbitAltitude("default") + rules.Crossing.Band - b.Spec.Sea.Level + rules.Space.ReachPast;

    /// <summary>A body stays in the orbit world of another while it, and its reach, never stand farther from it than the zone's radius.</summary>
    public static bool Stays(OrbitRules rules, Orbiter world, Orbiter b) => Apart(world, b) + ReachOf(rules, b) <= rules.Space.ZoneRadius;

    /// <summary>Two bodies' orbit worlds touch, and a flight crosses from one into the other, while the two never stand farther apart than both zones, less both reaches.</summary>
    public static bool Touches(OrbitRules rules, Orbiter a, Orbiter b) => Apart(a, b) <= 2.0 * rules.Space.ZoneRadius - ReachOf(rules, a) - ReachOf(rules, b);

    /// <summary>
    /// The farthest two bodies of a system ever stand apart, m, from their orbits: a moon from what it circles (its orbit,
    /// summed down a chain of moons), two sharing one orbit (the chord between them), and any other two without bound (their
    /// distance comes and goes too far: infinity).
    /// </summary>
    public static double Apart(Orbiter a, Orbiter b)
    {
        if (a == b) return 0.0;
        if (b.Parent == a) return b.Orbit;
        if (a.Parent == b) return a.Orbit;
        if (a.Parent == b.Parent && a.Orbit == b.Orbit && a.Period == b.Period && a.Inclination == b.Inclination && a.Node == b.Node)
            return 2.0 * a.Orbit * Math.Abs(Math.Sin(Math.PI * (b.Phase0 - a.Phase0)));
        if (b.Parent is { Kind: not OrbiterKind.Star } p) return Apart(a, p) + b.Orbit;
        if (a.Parent is { Kind: not OrbiterKind.Star } q) return Apart(q, b) + a.Orbit;
        return double.PositiveInfinity;
    }

    /// <summary>The worlds being made, one making a world, by the body whose orbit world it is (<see cref="RootOf"/>).</summary>
    readonly Dictionary<Orbiter, Making> _making = new();

    /// <summary>
    /// The one making of the orbit world a body is in (root-fix task T2.4, "One path makes a world"): the one under way, whoever
    /// started it, or a new one if no world holds the body yet (<paramref name="started"/> then); null once its world is made.
    /// Every asker steps it (<see cref="Making.Step"/>) and waits on it.
    /// </summary>
    public Making Make(Orbiter body, out bool started)
    {
        started = false;
        Orbiter root = RootOf(body);
        if (_making.TryGetValue(root, out Making m))
        {
            if (!m.Ready) return m;
            _making.Remove(root);
        }
        if (OrbitOf(body) != null) return null;
        m = new Making(root);
        m.Steps = MakeOrbit(m, body).GetEnumerator();
        _making[root] = m;
        started = true;
        return m;
    }

    /// <summary>
    /// In orbit: the orbit world of each body whose own world touches the one you are in starts being made as you come within
    /// <see cref="OrbitRules.SpaceRules.MakeMoonWithin"/> of its ground, so it is there before the seam; every making under way
    /// goes on a piece.
    /// </summary>
    internal void WorldsComing(OrbitZone o, Vector3 eye)
    {
        StarSystem model = o.Home.Seen;
        foreach (Orbiter b in model.Bodies)
        {
            if (b.Spec == null || b == o.Home.Body || OrbitOf(b) != null) continue;
            if (Stays(Rules, o.Home.Body, b) || !Touches(Rules, o.Home.Body, b)) continue;
            if (Spaceflight.FromSystem(o, model.Position(b, o.Days())).ToGodot().DistanceTo(eye) - b.Radius > Rules.Space.MakeMoonWithin) continue;
            Make(b, out bool started);
            if (started) GD.Print($"[{Charts.Tidy(b.Name)}'s orbit world is being made: {Apart(o.Home.Body, b) / 1000:F1} km from {o.Home.Name}]");
        }
        foreach (Making m in _making.Values.ToList())
            if (m.Step()) _making.Remove(m.Root); // made: what holds it is its world from now
    }

    /// <summary>Every orbit world of the system this one touches sees its body, and is seen by it: drawn whole either side of the seam between them.</summary>
    void Touch(OrbitZone orbit)
    {
        foreach (OrbitZone other in SystemOf(orbit.Home.Body).Orbits)
            if (other != orbit && other.IsNodeReady() && Touches(Rules, other.Home.Body, orbit.Home.Body))
            {
                other.See(orbit.Home);
                orbit.See(other.Home);
            }
    }

    /// <summary>
    /// A body's own surface zone (a moon's, or any other world's), made from its spec by the world's generator on worker
    /// threads (at once, or once <see cref="SurfaceZone.Make"/> is called), waiting parked: its sky the system seen from
    /// it, its gravity its own, its crossing the same hard cap as every world's.
    /// </summary>
    SurfaceZone BodyZone(Orbiter body, SystemInPlay system, bool now)
    {
        SurfaceZone home = Game.Surface;
        float ceiling = Rules.OrbitAltitude("default");
        var zone = new SurfaceZone
        {
            Name = Charts.Tidy(body.Name).Replace(" ", ""), Settings = Game.Settings, Data = home.Data, Spec = body.Spec, Context = new BuildContext { Share = system.ShareFor(body) }, SkySurfaces = system.Surfaces, Body = body,
            MakeLater = !now, Visible = false,
        };
        AddWorld(zone);
        Mute(zone);
        zone.Physics.Zone.Ceiling = ceiling;
        zone.Built += () =>
        {
            zone.Stuck.Ceiling = ceiling;
            LightBodies(zone);
            Mute(zone);
            GD.Print($"{Charts.Tidy(body.Name)} is made: {body.Spec}, gravity {zone.Physics.Zone.Strength:F1} m/sÃ‚Â²");
        };
        BodyAdded?.Invoke(zone);
        return zone;
    }

    /// <summary>
    /// A making's steps (<see cref="Make"/>), a piece a call (false until it is ready to enter): for a world with ground its surface
    /// first (worker threads), then its orbit painted from it (worker threads), entering the scene parked and set up a piece
    /// a tick, then its surface arrived a piece a tick; for a giant, the star or a belt the space round it, centred on its
    /// high orbit on the side its world's seed picks (<see cref="StarSpace"/>). Its near moons get surfaces of
    /// their own, made as you come near (<paramref name="target"/>'s at once). Once made it touches its neighbours (<see cref="Touch"/>).
    /// </summary>
    IEnumerable<bool> MakeOrbit(Making making, Orbiter target)
    {
        SurfaceZone start = Game.Surface;
        Orbiter root = making.Root;
        SystemInPlay system = SystemOf(root);
        StarSystem model = system.System;
        float ceiling = Rules.OrbitAltitude("default");
        OrbitZone orbit;
        if (root.Spec != null)
        {
            Doing = "its surface zone";
            SurfaceZone home = BodyZone(root, system, now: true);
            making.Surface = home;
            yield return false;
            Doing = "waiting on its world";
            while (home.Made == null) yield return false;
            Doing = "its orbit zone";
            PlanetWorld w = home.Made;
            home.Wildlife.RollAhead(w); // its life rolled on a worker while its orbit is made
            bool clear = w.Sky.Density < SurfaceWeather.NoAir;
            orbit = new OrbitZone(w, start.Data, Rules, ceiling, clear ? (_, _) => 0f : null)
            {
                Name = "Orbit" + home.Name, Settings = Game.Settings, View = Game, Visible = false, Surfaces = system.Surfaces, DrawLater = true,
            };
            orbit.Home.Surface = home;
            orbit.Days = () => Days();
            system.Orbits.Add(orbit);
        }
        else orbit = StarSpace(root, system);
        making.Orbit = orbit;
        // A world's or a giant's near moons (and theirs); the star's planets, a belt's rocks and far moons are orbits of their own.
        foreach (Orbiter m in root.Kind is OrbiterKind.Star or OrbiterKind.Belt ? Enumerable.Empty<Orbiter>() : Under(model, root).ToList())
            if (m.Spec != null && OrbitOf(m) == null && Stays(Rules, root, m))
            {
                Doing = "a moon's surface zone";
                orbit.AddMoon(m, BodyZone(m, system, now: m == target), ceiling);
                yield return false; // a surface zone a tick: each enters the scene with its own nodes
            }
        Doing = "waiting on its orbit's paint";
        while (!orbit.Prepared) yield return false;
        Doing = "its orbit entering the scene";
        AddWorld(orbit);
        ArrivedOverBand?.Invoke(orbit); // arrived in over the band: its wrecks as they are
        yield return false;
        while (!orbit.Ready)
        {
            Doing = $"its orbit set up a piece ({orbit.Wrecks.Count()} wrecks in, its globe {(orbit.Home.Ready ? "set up" : "setting up")})";
            orbit.BuildStep();
            yield return false;
        }
        // Its wrecks made solid before you arrive (nothing there can touch them yet), within the ticks' shared budget.
        while (orbit.Wrecks.Any(w => w.PendingShapes > 0))
        {
            Doing = $"its wrecks made solid ({orbit.Wrecks.Sum(w => w.PendingShapes)} chunks to go)";
            foreach (Vessel w in orbit.Wrecks) w.BuildPendingShapes();
            yield return false;
        }
        Doing = "waiting on its life";
        while (orbit.Home.Surface is { } rolling && !rolling.Wildlife.LifeReady) yield return false;
        if (orbit.Home.Surface is { } surface)
            for (Doing = "its surface arriving"; !surface.TryArrive(); Doing = "its surface arriving: " + surface.ArriveSteps.Split(", ").Where(s => s != "").LastOrDefault()) yield return false;
        Touch(orbit);
        GD.Print($"[{orbit.Name} made: {orbit.Bodies.Count} bodies with ground or frame, {orbit.Wrecks.Count()} wrecks, setting up {orbit.LongestBuildMs:F1} ms at most; its surface arrived {(orbit.Home.Surface is { } ground ? ground.ArriveSteps : "(none: a giant, the star or a belt has no ground)")}]");
        yield return true;
    }

    /// <summary>Everything under a body, moons of moons too, nearest first.</summary>
    static IEnumerable<Orbiter> Under(StarSystem model, Orbiter parent)
    {
        foreach (Orbiter b in model.Under(parent).OrderBy(b => b.Orbit))
        {
            yield return b;
            foreach (Orbiter c in Under(model, b)) yield return c;
        }
    }

    /// <summary>
    /// The space round a body with no ground (a giant, the star, a belt) of a system in play: made to enter once it is set up,
    /// waiting parked till then. Its fixed centre is its high orbit (<see cref="Spaceflight.HighOrbitOf"/>) on a side of it in its
    /// own frame that its world's seed picks (<see cref="SideOf"/>): where it is arrived at, the same every time it is made (root-fix
    /// task T2.4, "A rebuilt world keeps its frame"), whichever way it is come to from.
    /// </summary>
    internal OrbitZone StarSpace(Orbiter body, SystemInPlay system)
    {
        float high = body.Kind is OrbiterKind.GasGiant or OrbiterKind.Star ? Spaceflight.HighOrbitOf(body, WarpRules.Shared) : 0f;
        var orbit = new OrbitZone(body, system.System, system.Light, Game.Surface.Data, Rules)
        {
            Centre = SideOf(system.System, body) * high,
            Name = "Orbit" + (system == Home ? "" : $"Star{system.Star}") + Charts.Tidy(body.Name).Replace(" ", ""), Settings = Game.Settings,
            View = Game, Visible = false, Surfaces = system.Surfaces,
        };
        orbit.Days = () => Days();
        system.Orbits.Add(orbit);
        return orbit;
    }

    /// <summary>The side of a body, in its own frame, its orbit world is centred on: a direction its world's seed picks, evenly over the sphere.</summary>
    static N.Vector3 SideOf(StarSystem system, Orbiter body)
    {
        ulong seed = Planets.Gen.Hash.Of(OrbitZone.OrbitSeed(system, body), 0x5157); // "side"
        float y = 2f * Planets.Gen.Hash.Unit(seed, 0) - 1f, round = MathF.Tau * Planets.Gen.Hash.Unit(seed, 1), across = MathF.Sqrt(1f - y * y);
        return new N.Vector3(across * MathF.Cos(round), y, across * MathF.Sin(round));
    }

    /// <summary>Lets a world go that was made for a jump and never entered, made or still making: its orbit, its surfaces and their worlds.</summary>
    internal void Unmake(Making m)
    {
        m.Steps.Dispose();
        _making.Remove(m.Root);
        if (m.Orbit is { } orbit)
        {
            foreach (SystemInPlay s in _systems) s.Orbits.Remove(orbit);
            foreach (Celestial c in orbit.Bodies)
                if (c.Surface != null) Free(c.Surface);
            Free(orbit);
        }
        else if (m.Surface != null) Free(m.Surface);
    }
}

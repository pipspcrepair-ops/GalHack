using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using Slice.Game;
using Slice.Items;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Orbit;

/// <summary>
/// The space round the start world as its own zone (the design's planet orbit): its own physics
/// world with no weight and no air anywhere (the handling model's space rules: space top speeds),
/// the world below drawn as a globe from its own map, the sun, the stars and the world's moons, and
/// the start system's wrecks near the world, built from the POI generator's data, to board, loot,
/// take apart and claim.
///
/// It is a zone like the surface (the same game layer plays in both: the sleeper, vessels,
/// containers, the menu and the visor), with none of the surface's ground: no terrain, sea, weather
/// or wildlife. Its data is made on worker threads as soon as a climb looks likely; it then enters
/// the scene parked (its own Godot world, paused) and is set up a piece a frame, so it is complete before
/// anyone crosses. It stays in the scene, parked, as it was left while you are on the surface:
/// wrecks stay salvaged, claimed and emptied.
///
/// Directions from the globe's centre are places on the map (<see cref="GlobeMap"/>). One mapping
/// joins the two zones' heights: the globe's ground is the surface's sea level (its record's), so a
/// height on the surface is that many metres over the globe's ground less that level.
///
/// <para><b>The frame</b> is fixed for good (ARCHITECTURE.md 2, "Frames"): its origin is the start world's centre and its
/// axes turn with it, so the world holds still and its moons go round it; nothing in it is ever moved to suit a crossing. A
/// crossing carries what crosses from the surface's map frame at its point to the globe's (<see cref="Celestial.FromSurface"/>).
/// Everything in it stays within <see cref="OrbitRules.SpaceRules.ZoneRadius"/> of the origin.</para>
/// </summary>
public partial class OrbitZone : SurfaceZone
{
    public OrbitRules Rules;

    /// <summary>The world this orbit is round.</summary>
    public PlanetWorld Below { get; private set; }

    /// <summary>What every other body looks like from afar: the surface's sky paints them, and both skies show them.</summary>
    public PlanetSurface.Skies.BodySurfaces Surfaces { get; init; }

    /// <summary>
    /// The view its globes hang in, outside every world (ARCHITECTURE.md rule 12): a globe is the far land every surface under
    /// this orbit shows as well as the body seen from it, so it is drawn in whichever world is drawn.
    /// </summary>
    public Node View { get; init; }

    /// <summary>The start world as a body of this zone: its globe, its frame, its surface.</summary>
    public Celestial Home { get; }

    /// <summary>The start world's moon within reach of thrusters, once it is being made (null till then): the first of the moons.</summary>
    public Celestial Moon { get; private set; }

    /// <summary>Every moon with ground in the zone, the thruster moon first.</summary>
    public IEnumerable<Celestial> Moons => Bodies.Where(c => !c.IsHome);

    /// <summary>Every body with ground in the zone, the start world first.</summary>
    public readonly List<Celestial> Bodies = new();

    /// <summary>The anchors of the orbit worlds this one touches, seen from here: drawn whole (their own globes), never solid or landed on.</summary>
    public readonly List<Celestial> Neighbours = new();

    /// <summary>The start world's globe's mapping between its directions and the map's points.</summary>
    public GlobeMap Map => Home.Map;

    public float GlobeRadius => Home.GlobeRadius;

    /// <summary>The rim of air drawn round the globe.</summary>
    public float AtmosphereRadius => Home.AtmosphereRadius;

    /// <summary>Crossing under this radius is the descent.</summary>
    public float ShellRadius => Home.ShellRadius;

    /// <summary>The surface's atmosphere ceiling: a climb crosses here. The shell is this, less the gap, over the globe's ground.</summary>
    public float Ceiling { get; private set; }
    public float Gap { get; private set; }

    public Globe Globe => Home.Globe;
    public SpaceSky Space { get; private set; }

    /// <summary>The start world's globe's place in the world: world = Turn × globe + Shift.</summary>
    public N.Quaternion Turn => Home.Turn;
    public N.Vector3 Shift => Home.Shift;

    public N.Vector3 ToWorld(N.Vector3 globe) => Home.ToWorld(globe);
    public N.Vector3 ToGlobe(N.Vector3 world) => Home.ToGlobe(world);

    /// <summary>The clock (days on the system's one clock, the surface's sky's): set by whoever runs the zone.</summary>
    public Func<double> Days = () => 0.0;

    /// <summary>The wrecks adrift here: its structures with no core that came as wrecks (none of them a list of its own, so one freed or flown away is gone).</summary>
    public IEnumerable<Vessel> Wrecks => Vessels.Where(v => v.IsDerelict);

    /// <summary>Made in play (a warp's destination), not behind the loading screen: its wrecks are drawn and made solid a chunk at a time once it runs, so no piece of setting it up is a hitch.</summary>
    public bool DrawLater { get; init; }

    /// <summary>Its paint and its wrecks are made (worker threads); it can enter the scene.</summary>
    public bool Prepared => _preparing.IsCompletedSuccessfully && _preparedOf.Current;

    /// <summary>Complete, in the scene, ready for anyone to cross into.</summary>
    public bool Ready { get; private set; }

    /// <summary>How long making it took off the main thread, ms.</summary>
    public double PrepareMs { get; private set; }

    /// <summary>The longest any one frame's setting-up took, ms (it must not show).</summary>
    public double LongestBuildMs { get; private set; }

    readonly Task<(GlobePaint paint, List<DerelictPlan> wrecks)> _preparing;
    readonly PlanetSurface.World.Generation.Stamp _preparedOf;
    IEnumerator<int> _building;

    /// <summary>The seed a world's orbit is made from, its wrecks among it: its system's and its body's, one rule for every orbit (A-5.3).</summary>
    public static ulong OrbitSeed(PlanetSurface.Skies.StarSystem system, PlanetSurface.Skies.Orbiter body) => PoiGenerator.Gen.Hash.Combine(system.StarKey, body.Seed);

    /// <summary>Starts making the orbit round a world of a system (its share's), on worker threads. It enters the scene when that's done.</summary>
    public OrbitZone(PlanetWorld below, GameData data, OrbitRules rules, float ceiling, Func<float, float, float> cloudCoverage = null)
    {
        Name = "Orbit";
        Data = data;
        Rules = rules;
        Below = below;
        Spec = below.Spec;
        Ceiling = ceiling;
        Gap = rules.Crossing.Gap;
        PlanetSurface.Skies.StarSystem model = below.StarSystem;
        Home = new Celestial(model.Home, home: true) { World = below, Seen = model };
        Size(Home, below.Width, below.Height, ceiling, below.Spec.Sea.Level);
        Home.AtmosphereRadius = Home.GlobeRadius * (1f + (float)rules.Globe.Atmosphere);
        Bodies.Add(Home);
        GlobeMap map = Map;
        float shell = ShellRadius;
        var library = PoiCatalog.Library;
        SystemShare share = below.Context.Share;
        ulong systemSeed = OrbitSeed(share.System, share.Body);
        string salvage = share.Set.SalvageTheme;
        _preparedOf = Generation.Now;
        _preparing = Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            GlobePaint paint = GlobePaint.Make(below.Spec, below.Map, rules.Globe, cloudCoverage, (x, z) => below.Palette.FarGround(x, z, 64f), below.Pois);
            List<DerelictPlan> wrecks = Derelicts.Plan(library, systemSeed, salvage, map, shell, rules, data.Catalogue, data.Items);
            foreach (DerelictPlan p in wrecks) p.Colliders = PhysicsSandbox.Bridges.StructureBridge.Colliders(p.Structure);
            PrepareMs = watch.Elapsed.TotalMilliseconds;
            return (paint, wrecks);
        });
    }

    /// <summary>Waits for its data (tests and screenshots, which have nothing else to do).</summary>
    public void WaitUntilPrepared() => _preparing.Wait();

    /// <summary>The globe's paint (once prepared): its look is the sky's look too.</summary>
    public GlobePaint Paint => Prepared ? _preparing.Result.paint : null;


    /// <summary>The wreck plans (once prepared): where every wreck floats.</summary>
    public IReadOnlyList<DerelictPlan> Plans => Prepared ? _preparing.Result.wrecks : Array.Empty<DerelictPlan>();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 50;
        StandStill();
        if (Settings == null) throw new InvalidOperationException($"{Name} was made without the game's settings");
        if (_preparing.IsFaulted) throw new InvalidOperationException("the orbit failed to build", _preparing.Exception);
        Physics = new PhysicsWorld(Data.Physics);
        // No weight anywhere and never in the atmosphere: the handling model flies by its space rules.
        Physics.Zone.Strength = 0f;
        Physics.Zone.Ceiling = float.NegativeInfinity;
        // How far over the crossing of the body whose reach a craft is in: what its cap goes by (HandlingStats.TopAt).
        Physics.Zone.Above = p => { Vector3 at = p.ToGodot(); Celestial c = OwnerOf(at); return c.Height(at) - c.Ceiling; };
        Host = new PhysicsHost(Physics);
        AddChild(Host);
        Physics.MotionChanged += body => VesselOf(body)?.BecomeWreck();
        Sfx = new PlanetSurface.Fx.Sfx { Name = "Sfx" };
        AddChild(Sfx);
        // A world's systems, as every world has them (ARCHITECTURE.md 8): its facts give no weather (no air) and nothing living out in it yet.
        Weather = new SurfaceWeather { Name = "Weather", Zone = this };
        AddChild(Weather);
        Weather.SetWorld();
        Wildlife = new WildlifePatch { Name = "Wildlife", Zone = this };
        AddChild(Wildlife);
        Wildlife.SetSpace();
        Blood = new BloodFx { Name = "Blood" };
        AddChild(Blood);
        Loot = new Lootables { Name = "Loot", Items = Data.Items, BodyAt = c => Wildlife.WorldOf(c), Settle = FloorUnder, DrawnOf = DrawnOf };
        AddChild(Loot);
        // The globe and the moons stand in the globe's frame; the sky turns with it.
        Home.Sphere = new Node3D { Name = "Sphere" };
        AddChild(Home.Sphere);
        Shell(Home);
        Solids();
        Space = new SpaceSky { Name = "Sky" };
        AddChild(Space);
        // In the view, outside every world, under a plain node so this zone's own hiding doesn't hide them: the far land from its surfaces too.
        if (View == null) throw new InvalidOperationException($"{Name} was made without the view its globes hang in");
        _apart = new Node { Name = Name + "Globes" };
        View.AddChild(_apart);
        Home.Globe = new Globe { Name = "Globe" };
        _apart.AddChild(Home.Globe);
        Placed(Home); // where it stands for good: the frame's own
        foreach (Celestial c in Moons) Hang(c); // solid from the first moment, their globes set up once painted
        _building = Build().GetEnumerator();
    }

    /// <summary>One piece of setting up, called once a frame while it waits parked: a texture, a wreck.</summary>
    public void BuildStep()
    {
        if (Ready) MoonStep();
        if (Ready || _building == null) return;
        var watch = Stopwatch.StartNew();
        if (!_building.MoveNext())
        {
            Ready = true;
            _building = null;
        }
        LongestBuildMs = Math.Max(LongestBuildMs, watch.Elapsed.TotalMilliseconds);
    }

    /// <summary>Finishes setting up now (tests and screenshots).</summary>
    public void BuildAll()
    {
        while (!Ready) BuildStep();
    }

    IEnumerable<int> Build()
    {
        if (!Prepared) throw new InvalidOperationException($"{Name}: set up before its paint and wrecks were made for it");
        var (paint, wrecks) = _preparing.Result;
        foreach (int x in Space.Setup(paint?.Look, Below?.Sky ?? _lit, Home.Seen, Rules.Space, Surfaces, (float)Rules.Globe.Atmosphere)) yield return x;
        yield return 0;
        if (HasGlobe)
        {
            foreach (int x in Globe.Setup(paint, Home.Body.Ring, GlobeRadius, AtmosphereRadius, Rules.Globe, new Vector2((float)Below.Width, (float)Below.Height))) yield return x;
            Home.Ready = true;
        }
        foreach (DerelictPlan p in wrecks)
        {
            yield return 0;
            Vessel wreck = Vessel.SpawnDerelict(this, p.Structure, ToWorld(p.Position), N.Quaternion.Normalize(Turn * p.Rotation), p.Colliders, DrawLater);
            wreck.Derelict = p;
            foreach (int x in wreck.DressSteps(p.Hull?.Decor)) yield return x;
            if (!p.Loot.IsEmpty)
            {
                GalHack.Items.Bill left = wreck.Storage.AddAll(p.Loot);
                if (!left.IsEmpty) Loot.Spill(left, ToWorld(p.Position).ToGodot(), wreck.Structure.Claim, null); // the wreck's: no core, no one's
            }
        }
    }

    /// <summary>Its globes, in the view (<see cref="View"/>): they go with it.</summary>
    Node _apart;

    public override void _ExitTree()
    {
        if (IsInstanceValid(_apart)) _apart.QueueFree();
    }

    /// <summary>A body's globe-framed nodes follow it.</summary>
    static void Placed(Celestial c)
    {
        if (c.Sphere == null) return;
        c.Sphere.Transform = new Transform3D(c.Turn.ToBasis(), c.Shift.ToGodot());
        c.Globe?.PlaceRing(c.Sphere.Transform);
    }

    public override void _Process(double delta) { }

    public override void _PhysicsProcess(double delta)
    {
        Move(); // no seams to wrap in space: the bodies move instead
        HoldAtEdge();
    }

    /// <summary>
    /// Nothing goes past the zone's edge, its radius round its fixed centre (<see cref="OrbitRules.SpaceRules.ZoneRadius"/>): a free
    /// body that would is held there with its way out taken off, as the cap holds a climb. A flight to a world this one touches
    /// crosses into it well inside the edge; a farther one is a short warp.
    /// </summary>
    public void HoldAtEdge()
    {
        if (!IsNodeReady()) return;
        float edge = Rules.Space.ZoneRadius;
        foreach (Body b in Physics.Bodies)
        {
            float d = b.Position.Length();
            if (b.Frame != null || d <= edge) continue; // riders go with what they ride
            N.Vector3 outward = b.Position / d;
            b.Position = outward * edge;
            float leaving = N.Vector3.Dot(b.Velocity, outward);
            if (leaving > 0f) b.Velocity -= outward * leaving;
            Host.BindingOf(b)?.Teleport();
        }
    }

    /// <summary>No ground anywhere in space.</summary>
    public override Vector3 GroundAt(float x, float z) => new(x, float.NegativeInfinity, z);

    /// <summary>Height above the shell, m, in the sphere's own terms.</summary>
    public float AboveShell(Vector3 world) => ToGlobe(world.ToNumerics()).Length() - ShellRadius;

    /// <summary>The height on the surface a radius here stands for (the globe's ground is its sea level).</summary>
    public float SurfaceHeight(float radius) => Home.SurfaceHeight(radius);

    /// <summary>The radius here a height on the surface stands for.</summary>
    public float RadiusFor(float height) => Home.RadiusFor(height);

    /// <summary>The map place under a world point (map metres, east and south).</summary>
    public (double x, double z) Under(Vector3 world) => Map.MapPoint(ToGlobe(world.ToNumerics()));
}

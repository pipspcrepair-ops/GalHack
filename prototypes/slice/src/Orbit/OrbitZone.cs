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
/// The space round the orbit world as its own zone (the design's planet orbit): its own physics
/// world with no weight and no air anywhere (the handling model's space rules: space top speeds),
/// the world below drawn as a globe from its own map, the sun, the stars and the world's moons, and
/// this system's wrecks near the world, built from the POI generator's data, to board, loot,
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
/// <para><b>The frame</b> is fixed for good (ARCHITECTURE.md 2, "Frames"): its origin is the orbit world's centre and its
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

    /// <summary>This orbit world as a body of this zone: its globe, its frame, its surface.</summary>
    public Celestial Home { get; }

    /// <summary>The orbit world's nearest moon in this orbit world (null if it has none): the first of the moons.</summary>
    public Celestial Moon { get; private set; }

    /// <summary>Every moon with ground in the zone, the nearest first.</summary>
    public IEnumerable<Celestial> Moons => Bodies.Where(c => !c.IsOrbitBody);

    /// <summary>Every body with ground in the zone, the orbit world first.</summary>
    public readonly List<Celestial> Bodies = new();

    /// <summary>The orbit world's globe's mapping between its directions and the map's points.</summary>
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

    /// <summary>The orbit world's globe's place in the world: world = Turn × globe + Shift.</summary>
    public N.Quaternion Turn => Home.Turn;
    public N.Vector3 Shift => Home.Shift;

    public N.Vector3 ToWorld(N.Vector3 globe) => Home.ToWorld(globe);
    public N.Vector3 ToGlobe(N.Vector3 world) => Home.ToGlobe(world);

    /// <summary>The wrecks adrift here: its structures with no core that came as wrecks (none of them a list of its own, so one freed or flown away is gone).</summary>
    public IEnumerable<Vessel> Wrecks => Vessels.Where(v => v.IsDerelict);

    /// <summary>Made in play (a warp's destination), not behind the loading screen: its wrecks are drawn and made solid a chunk at a time once it runs, so no piece of setting it up is a hitch.</summary>
    public bool DrawLater { get; init; }

    /// <summary>Its paint and its wrecks are made (worker threads); it can enter the scene. (Not <see cref="SurfaceZone.Prepared"/>, a destination's point state.)</summary>
    public bool Painted => _preparing.IsCompletedSuccessfully && _preparedOf.Current;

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
    public static ulong OrbitSeed(PlanetSurface.Skies.StarSystem system, PlanetSurface.Skies.Orbiter body) => Hash.Of(system.StarKey, body.Anchor.Key);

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
        Slice.Places.Decor decor = Decor;
        _preparedOf = Generation.Now;
        _preparing = Generation.Run(_ =>
        {
            var watch = Stopwatch.StartNew();
            GlobePaint paint = GlobePaint.Make(below.Spec, below.Map, rules.Globe, cloudCoverage, (x, z) => below.Palette.FarGround(x, z, 64f), below.Pois);
            List<DerelictPlan> wrecks = Derelicts.Plan(library, Derelicts.Over(library, rules, share.System, share.Body), map, shell, rules, data.Catalogue, data.Items, decor);
            foreach (DerelictPlan p in wrecks) p.Colliders = PhysicsSandbox.Bridges.StructureBridge.Colliders(p.Structure);
            PrepareMs = watch.Elapsed.TotalMilliseconds;
            return (paint, wrecks);
        });
    }

    /// <summary>The globe's paint (once painted): its look is the sky's look too.</summary>
    public GlobePaint Paint => Painted ? _preparing.Result.paint : null;


    /// <summary>The wreck plans (once painted): where every wreck floats.</summary>
    public IReadOnlyList<DerelictPlan> Plans => Painted ? _preparing.Result.wrecks : Array.Empty<DerelictPlan>();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 50;
        StandStill();
        if (Settings == null || Game == null) throw new InvalidOperationException($"{Name} was made without the game or its settings");
        if (_preparing.IsFaulted) throw new InvalidOperationException("the orbit failed to build", _preparing.Exception);
        Physics = new PhysicsWorld(Data.Physics);
        HoldLifts();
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
        MakeArms();
        MakeStructureSystems();
        Wildlife = new WildlifePatch { Name = "Wildlife", Zone = this };
        AddChild(Wildlife);
        Wildlife.SetSpace();
        Loot = new Lootables { Name = "Loot", Items = Data.Items, BagSize = Data.Rules.Containers.Bag, BodyAt = c => Wildlife.WorldOf(c), DrawnOf = DrawnOf };
        AddChild(Loot);
        Wildlife.BodiesMoved += Loot.Rebind; // a body's container follows it across a relay
        MakePlaces(); // its places stack, holding nothing: no ground
        // The globe and the moons stand in the globe's frame; the sky turns with it.
        Home.Sphere = new Node3D { Name = "Sphere" };
        AddChild(Home.Sphere);
        Shell(Home);
        Solids();
        Space = new SpaceSky { Name = "Sky" };
        AddChild(Space);
        // In the view, outside every world, under a plain node so this zone's own hiding doesn't hide them: the far land from its surfaces too.
        _apart = new Node { Name = Name + "Globes" };
        Game.AddChild(_apart); // the view: the game (ARCHITECTURE.md rule 12)
        Home.Globe = new Globe { Name = "Globe", Work = Generation };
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
        if (!Painted) throw new InvalidOperationException($"{Name}: set up before its paint and wrecks were made for it");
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
            ulong id = Derelicts.IdOf(Game.Worlds.WorldKeyOf(this), p);
            if (Game.Worlds.KeptOf(this, id, out Vessel kept)) // changed since it was made: as it was left, or not here at all
            {
                if (kept == null) continue;
                kept.Derelict = p;
                foreach (int x in kept.DressSteps(null, Decor)) yield return x;
                continue;
            }
            Vessel wreck = Vessel.SpawnDerelict(this, p.Structure, ToWorld(p.Position), N.Quaternion.Normalize(Turn * p.Rotation), p.Colliders, DrawLater, id);
            GalHack.Items.Bill left = p.Loot.IsEmpty ? p.Loot : wreck.Storage.AddAll(p.Loot);
            // The wreck's: no core, no one's. Once: a bag that lay here when the orbit was left has a record of its own.
            if (!left.IsEmpty && !Game.Worlds.Met(id)) Loot.Spill(left, ToWorld(p.Position).ToGodot(), wreck.Structure.Claim, null);
            wreck.MadeBy(p);
            foreach (int x in wreck.DressSteps(p.Hull?.Decor, Decor)) yield return x;
        }
    }

    /// <summary>Its globes, in the view (the game): they go with it.</summary>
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
        StepTick(); // its worker answers are taken on its own ticks too (a structure's rooms), as on a surface
        Move(); // no seams to wrap in space: the bodies move instead
        HoldAtEdge();
        if (Arrived) TickHolders();
    }

    /// <summary>
    /// Nothing goes past the zone's edge, its radius round its fixed centre (<see cref="OrbitRules.SpaceRules.ZoneRadius"/>): a free
    /// body that would is held there with its way out taken off, as the cap holds a climb. Any world past it is reached by warp
    /// (owner, 7 Dec: far moons are warp-only).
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

    /// <summary>Height above the shell, m, in the sphere's own terms.</summary>
    public float AboveShell(Vector3 world) => ToGlobe(world.ToNumerics()).Length() - ShellRadius;

    /// <summary>The height on the surface a radius here stands for (the globe's ground is its sea level).</summary>
    public float SurfaceHeight(float radius) => Home.SurfaceHeight(radius);

    /// <summary>The radius here a height on the surface stands for.</summary>
    public float RadiusFor(float height) => Home.RadiusFor(height);

    /// <summary>The map place under a world point (map metres, east and south).</summary>
    public (double x, double z) Under(Vector3 world) => Map.MapPoint(ToGlobe(world.ToNumerics()));
}

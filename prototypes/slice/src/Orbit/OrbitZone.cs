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
/// <para><b>The frame.</b> The surface can't be moved or turned (its terrain and water are drawn
/// from world coordinates), so the orbit is laid out to fit it: its bodies live in the same world
/// coordinates as the surface, with the globe set under the crossing point, tangent to sea level
/// there, its local east, up and south along the world's axes (<see cref="Align"/>). So a crossing
/// changes no number at all: the vessel keeps its position, rotation and velocity, the surface keeps
/// its sky and sun, and the globe lies hidden under the ground. Aligning somewhere else moves
/// everything in the zone rigidly, the sky too, which changes nothing you can see.</para>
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

    /// <summary>The body whose frame everything flies in: it holds still, the others move round it.</summary>
    public Celestial Anchor { get; private set; }

    /// <summary>Every body with ground in the zone, the start world first.</summary>
    public readonly List<Celestial> Bodies = new();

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
        Anchor = Home;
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
        foreach (Celestial c in Moons) Hang(c); // solid from the first moment, their globes set up once painted
        _building = Build().GetEnumerator();
    }

    /// <summary>One piece of setting up, called once a frame while it waits parked: a texture, a wreck.</summary>
    public void BuildStep()
    {
        CatchUp();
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
                if (!left.IsEmpty) Loot.Spill(left, ToWorld(p.Position).ToGodot());
            }
        }
    }

    /// <summary>Its globes, in the view (<see cref="View"/>): they go with it.</summary>
    Node _apart;

    public override void _ExitTree()
    {
        if (IsInstanceValid(_apart)) _apart.QueueFree();
    }

    readonly Queue<BodyBinding> _catchUp = new();
    readonly HashSet<BodyBinding> _catchingUp = new();

    /// <summary>A body's node put where its body is now (which resets its interpolation too).</summary>
    void Sync(BodyBinding binding)
    {
        _catchingUp.Remove(binding);
        if (IsInstanceValid(binding.Node)) binding.Teleport();
    }

    /// <summary>Nodes left out of sight by <see cref="Align"/> catch up with their bodies, a millisecond's worth a frame.</summary>
    void CatchUp()
    {
        long started = Stopwatch.GetTimestamp();
        while (_catchUp.TryDequeue(out BodyBinding binding))
        {
            if (_catchingUp.Contains(binding)) Sync(binding);
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > 1.0) return;
        }
    }

    /// <summary>
    /// Lays the zone out so the start world's map point (x, z) lies under the world point (sx, sz):
    /// the globe's ground tangent to sea level there, its local east, up and south along the world's
    /// axes. Everything in the zone moves with it rigidly, so nothing changes to the eye.
    /// </summary>
    public void Align(double x, double z, float sx, float sz) => Align(Home, x, z, sx, sz);

    /// <summary>The same over any body's map: it becomes the anchor, laid out under the world point.</summary>
    public void Align(Celestial c, double x, double z, float sx, float sz)
    {
        Anchor = c;
        N.Quaternion turn = N.Quaternion.Conjugate(c.Map.Frame(x, z));
        var shift = new N.Vector3(sx, -c.RadiusFor(0f), sz);
        N.Quaternion d = N.Quaternion.Normalize(turn * N.Quaternion.Conjugate(c.Turn));
        N.Vector3 Moved(N.Vector3 w) => shift + N.Vector3.Transform(c.ToGlobe(w), turn);
        foreach (Body b in Physics.Bodies)
        {
            if (b.Frame != null) continue; // riders stay where they are aboard
            b.Position = Moved(b.Position);
            b.Rotation = N.Quaternion.Normalize(d * b.Rotation);
            b.Velocity = N.Vector3.Transform(b.Velocity, d);
            b.AngularVelocity = N.Vector3.Transform(b.AngularVelocity, d);
            b.Up = N.Vector3.Transform(b.Up, d);
            // Its node follows: at once if it can be seen, otherwise over the next frames (CatchUp). A big hull's node is thousands
            // of shapes and meshes, and putting them all in their new place cost the crossing 20 ms; out of sight that can wait.
            if (Host.BindingOf(b) is not BodyBinding binding) continue;
            if (binding.Node.IsVisibleInTree()) Sync(binding);
            else if (_catchingUp.Add(binding)) _catchUp.Enqueue(binding);
        }
        foreach (Lootable l in Loot.All)
        {
            l.Position = Moved(l.Position.ToNumerics()).ToGodot();
            if (l.Node != null) l.Node.GlobalPosition = l.Position;
        }
        foreach (Celestial o in Bodies)
        {
            if (o == c) continue;
            o.Shift = Moved(o.Shift);
            o.Turn = N.Quaternion.Normalize(d * o.Turn);
            o.ShiftWas = o.Shift;
            o.TurnWas = o.Turn;
            Placed(o);
        }
        c.Turn = turn;
        c.Shift = shift;
        c.TurnWas = turn;
        c.ShiftWas = shift;
        Placed(c);
    }

    /// <summary>A body's globe-framed nodes follow it.</summary>
    static void Placed(Celestial c)
    {
        if (c.Sphere == null) return;
        c.Sphere.Transform = new Transform3D(c.Turn.ToBasis(), c.Shift.ToGodot());
        c.Globe?.PlaceRing(c.Sphere.Transform);
    }

    public override void _Process(double delta) { }

    public override void _PhysicsProcess(double delta) => Move(); // no seams to wrap in space: the bodies move instead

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

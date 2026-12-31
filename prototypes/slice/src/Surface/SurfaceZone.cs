using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using PlanetSurface.Terrain;
using PlanetSurface.World;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// A planet's surface as one zone: the generated planet streamed around a focus (planet-surface's
/// streamer, sky and sea), its weather and wildlife, and one shared physics world in which the
/// player, the pod and every vessel are registered bodies. It knows nothing about input, cameras
/// or the HUD; the game and the tests drive it the same way.
///
/// The planet is a torus. Whatever the focus follows stays on the planet itself: past an edge,
/// everything in the zone moves by a whole planet and the streamer re-keys its chunks.
/// </summary>
public partial class SurfaceZone : Node3D
{
    public GameData Data;
    public PlanetSpec Spec;

    /// <summary>How its world is built, passed into its build: the game's start world's (with what the new game forced onto it), or a plain one's.</summary>
    public PlanetSurface.World.BuildContext Context = new();

    /// <summary>
    /// Its world's generation: moved on when the zone is freed, so a worker job begun for it (its build, its orbit's paint and
    /// wrecks, a place's rebuild, its life rolled ahead) drops what it made rather than hand it on.
    /// </summary>
    public readonly PlanetSurface.World.Generation Generation = new();

    /// <summary>The decorations library its places and wrecks are dressed from, with the looks made for it.</summary>
    public readonly Slice.Places.Decor Decor = new(Slice.Places.Decor.Shared);

    /// <summary>Whether ore is left in each ore body dug at (DepositFinder), looked for again only once the ground round it is dug again.</summary>
    internal readonly Dictionary<(int, int, int), (ulong[][] Masks, bool Left)> OreLeft = new();

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) Generation.Stop();
    }


    /// <summary>Another body's: the far looks its sky shares, the start world's sky's (painted once for every sky of the system), or null.</summary>
    public PlanetSurface.Skies.BodySurfaces SkySurfaces;

    public Orbiter Body;

    /// <summary>Another body's world is made once <see cref="Make"/> is called (as you come near it), not as it enters the scene.</summary>
    public bool MakeLater;

    /// <summary>A body other than the start world (a moon, another star's world): made from <see cref="Body"/>'s own record, its share in its <see cref="Context"/>.</summary>
    public bool IsOtherBody => Body != null;

    /// <summary>Its world is being made, or is made.</summary>
    public bool Making => _building != null || Planet != null;

    /// <summary>Where its drawing streams round (<see cref="Slice.Game.Game.ViewFocus"/>): where a view looks at it, or will. Its collision streams round its interest points (<see cref="Slice.Worlds.WorldManager.PointsOn"/>).</summary>
    public Vector3 Focus() => Game.ViewFocus(this);

    /// <summary>The camera that draws this zone (weather effects face it). Set by whoever owns it.</summary>
    public Camera3D Camera;

    public PlanetWorld Planet { get; private set; }
    public TerrainStreamer Streamer { get; private set; }

    /// <summary>The ground's trees and rocks by chunk, without streaming them in (<see cref="ScatterSolids"/>).</summary>
    public ScatterSolids Scatter => _scatter ??= new ScatterSolids(this);
    ScatterSolids _scatter;
    public SkyRig Sky { get; private set; }
    // Every world's own systems (ARCHITECTURE.md 8): made with it, the same on the ground and in space; reading one it lacks throws.
    public SurfaceWeather Weather { get => Has(_weather, "weather"); protected set => _weather = value; }
    public WildlifePatch Wildlife { get => Has(_wildlife, "wildlife"); protected set => _wildlife = value; }
    public BloodFx Blood { get => Has(_blood, "blood"); protected set => _blood = value; }
    /// <summary>Its weapons: the shots in flight in it and what they meet, its creatures' arms, and their looks and sounds (<see cref="Slice.Arms.ArmsHost"/>).</summary>
    public Slice.Arms.ArmsHost Arms { get => Has(_arms, "arms"); protected set => _arms = value; }
    /// <summary>Its dust and flying debris: puffs from digging, landing, blasts and thrusters.</summary>
    public PlanetSurface.Fx.Debris Dust { get => Has(_dust, "debris"); protected set => _dust = value; }
    /// <summary>The pieces and the ash of the bodies that end in it.</summary>
    public global::Wildlife.Gibs Gibs { get => Has(_gibs, "gibs"); protected set => _gibs = value; }
    public PhysicsWorld Physics { get => Has(_physics, "physics"); protected set => _physics = value; }
    public PhysicsHost Host { get => Has(_host, "physics host"); private set => _host = value; }

    /// <summary>The root of what its things draw (<see cref="GalHack.Physics.Engine.Drawn"/>): it stands still, as the world does.</summary>
    public Node3D DrawnRoot => Host.DrawnRoot;

    /// <summary>Its path searches through caves and places (every sim on it searches through these, its count and its slowest its own); space's search nothing.</summary>
    public readonly Wildlife.SpaceNav Paths = new();
    SurfaceWeather _weather;
    WildlifePatch _wildlife;
    BloodFx _blood;
    Slice.Arms.ArmsHost _arms;
    PlanetSurface.Fx.Debris _dust;
    global::Wildlife.Gibs _gibs;
    PhysicsWorld _physics;
    PhysicsHost _host;
    Slice.Items.Lootables _loot;
    PlanetSurface.Fx.Sfx _sfx;
    BlockDoors _doors;
    ForceFields _fields;
    Shields _shields;
    Slice.Vehicles.HoverBikes _bikes;

    /// <summary>Its structures' door blocks: E and the sliding leaves, and opening for the sleepers in it (<see cref="BlockDoors"/>).</summary>
    public BlockDoors Doors { get => Has(_doors, "block doors"); protected set => _doors = value; }
    /// <summary>Its structures' force fields, placed ones and the open outer doors' own, each run on its own structure's power.</summary>
    public ForceFields Fields { get => Has(_fields, "force fields"); protected set => _fields = value; }
    /// <summary>Its structures' shield bubbles: what they stop, and where two meet.</summary>
    public Shields Shields => _shields ??= new Shields(this);
    /// <summary>The hover bikes standing in it, and the ground they ride on.</summary>
    public Slice.Vehicles.HoverBikes Bikes { get => Has(_bikes, "hover bikes"); protected set => _bikes = value; }

    /// <summary>Every sleeper whose world this is (connected or not), in the game's order.</summary>
    public IEnumerable<Slice.Player.Sleeper> Sleepers
    {
        get
        {
            foreach (Slice.Player.Sleeper s in Game.Sleepers)
                if (s.Body.Zone == this) yield return s;
        }
    }

    T Has<T>(T system, string what) where T : class => system ?? throw new InvalidOperationException($"{Name} has no {what}: a world is made with all its systems");

    /// <summary>What steps its physics and hangs what its bodies draw, the same on the ground and in space.</summary>
    protected void MakeHost()
    {
        var root = new Node3D { Name = "Drawn" };
        AddChild(root);
        Host = new PhysicsHost(Physics) { DrawnRoot = root, SpaceIn = SpaceIn };
        AddChild(Host);
        Physics.MotionChanged += body => VesselOf(body)?.BecomeWreck();
    }

    /// <summary>
    /// Its weapons and what they leave (ARCHITECTURE.md 8), the same on the ground and in space: its arms (made before its wildlife,
    /// whose sims carry them), its blood, dust and debris, and the pieces and ash of bodies. Whoever fights in it fights through these.
    /// </summary>
    protected void MakeArms()
    {
        Arms = new Slice.Arms.ArmsHost { Name = "Arms", Zone = this };
        AddChild(Arms);
        Blood = new BloodFx { Name = "Blood" };
        AddChild(Blood);
        // Homing ore flies to the local sleeper's chest (the view's): what they dig is theirs to see come in.
        Dust = new PlanetSurface.Fx.Debris { Name = "Debris", ColorOf = ChipColor, Eye = () => Camera is { } seen ? seen.GlobalPosition : null, Collector = () => Game.Local.Body.WorldEye() + Vector3.Down * 0.5f };
        AddChild(Dust);
        Gibs = new global::Wildlife.Gibs { Name = "Gibs", Layer = GalHack.Physics.Layers.Props, Mask = GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull | GalHack.Physics.Layers.Beyond | GalHack.Physics.Layers.Interior | GalHack.Physics.Layers.Props };
        AddChild(Gibs);
    }

    /// <summary>
    /// What its structures and riders work with (ARCHITECTURE.md 8), the same on the ground and in space: their doors, their force
    /// fields and the hover bikes standing in it. Each acts on this world and for the sleepers in it.
    /// </summary>
    protected void MakeStructureSystems()
    {
        Doors = new BlockDoors { Name = "BlockDoors", Zone = this };
        AddChild(Doors);
        Fields = new ForceFields { Name = "ForceFields", Zone = this };
        AddChild(Fields);
        Bikes = new Slice.Vehicles.HoverBikes(this);
        AddChild(Bikes);
    }

    /// <summary>A fault in work done for this world (a place, a hulk, a mesh, a route), from any thread: reported once through the one fault path, naming this world and its seed.</summary>
    public void Fault(string what, Exception e) => GalHack.Testing.Checks.Fault(Name, Spec.Seed, what, e);
    public PlanetEdits Edits { get; private set; }
    /// <summary>Its diggable bodies' ground (one on a world's surface, none in space): every ground lookup here asks it.</summary>
    public readonly Grounds Grounds = new();

    /// <summary>The one placement query: where every spawn, restore and fallback here is set down.</summary>
    public Placement Placement => _placement ??= new Placement(this);
    Placement _placement;

    /// <summary>Keeps bodies out of its ground.</summary>
    public Stuck Stuck { get; private set; }

    /// <summary>What daylight reaches, and how lit any spot is.</summary>
    public SkyLight Light { get; private set; }
    public MeshInstance3D Sea { get; private set; }

    /// <summary>Stands the sea's sheet under a point, at its record's level (<see cref="PlanetTerrainSource.WaterLevel"/>).</summary>
    public void PlaceSea(Vector3 at) => Sea.GlobalPosition = new Vector3(at.X, Planet.Source.WaterLevel, at.Z);

    /// <summary>The seas and rivers as a volume: what bodies swim in, and what the view sinks into.</summary>
    public PlanetWater Water { get; private set; }

    /// <summary>What the camera sees under the surface.</summary>
    public UnderwaterView Underwater { get; protected set; }

    ShaderMaterial _seaMaterial, _riverMaterial;
    Vector3 _seaRim = PlanetSurface.Terrain.TerrainStreamer.NoRim;

    /// <summary>Where the sea plane ends: at the land's own rim while the far field stands behind it (<see cref="PlanetSurface.Terrain.TerrainStreamer.HorizonRim"/>).</summary>
    public Vector3 SeaRim
    {
        get => _seaRim;
        set
        {
            _seaRim = value;
            (Sea.MaterialOverride as ShaderMaterial)?.SetShaderParameter(PlanetSurface.Fx.Names.Of("rim"), value);
        }
    }

    /// <summary>Planet-surface's synthesised sounds (digging, building, thunder).</summary>
    public PlanetSurface.Fx.Sfx Sfx { get => Has(_sfx, "sound effects"); protected set => _sfx = value; }

    /// <summary>Every vessel, base, wreck and pod in the zone.</summary>
    public readonly List<Vessel> Vessels = new();

    /// <summary>Its physics' zero-g volumes: a powered grav lift of any of its structures holds whatever is in it (<see cref="Vessel.Lifts"/>).</summary>
    protected void HoldLifts() => Physics.Weightless = b => Vessels.Any(v => v.Lifts(b));

    /// <summary>Standalone devices set down on the ground (the survival constructor).</summary>
    public readonly List<Device> Devices = new();

    /// <summary>
    /// A holder of this world gone for good, by its ID (ARCHITECTURE.md 4c): a structure taken out of the world (<see cref="Remove(Vessel)"/>),
    /// a container emptied and taken away or a body gone (<see cref="Slice.Items.Lootables.Removed"/>), a device taken down
    /// (<see cref="TakeDown"/>), a hover bike picked up. The ledger hears it; nothing else takes a record for gone.
    /// </summary>
    public event System.Action<ulong> HolderGone;

    /// <summary>A device set down here taken away for good (taken down into the bag).</summary>
    public void TakeDown(Device d)
    {
        if (!Devices.Remove(d)) return;
        TakeAway(d);
        HolderGone?.Invoke(d.Id);
    }

    internal void Gone(Slice.Vehicles.HoverBike bike) => HolderGone?.Invoke(bike.Id);

    /// <summary>The game's one settings object (its mode, the host's simulation), the same for every world; set by whoever makes the world, read when acting.</summary>
    public GameSettings Settings;

    /// <summary>The game it is in, set by whoever makes the world: its galaxy clock (<see cref="Slice.Game.Game.DaysIn"/>) is read through it, as its settings are.</summary>
    public Slice.Game.Game Game;

    /// <summary>This world's own rules, from its spec: its gravity and its temperature range (its field today once it is made, its record's till then).</summary>
    public WorldRules WorldRules => _rules ??= new WorldRules(Spec, Data.Rules.Climate, Planet == null ? null : Planet.Map.Climate);
    WorldRules _rules;

    // ---- Its facts (ARCHITECTURE.md 8): every world has every system; what it holds follows from these, never from its layer ----

    /// <summary>Ground to stand on, dig and stream: a world's surface has it, space has none.</summary>
    public virtual bool HasGround => true;

    /// <summary>Air over its ground: an atmosphere, breathable or not, as its record has it (weather, wind and sound follow it). Whether it can be breathed is <see cref="Breathable"/>.</summary>
    public virtual bool HasAir => Spec.Air.Present;

    /// <summary>The oxygen in its air, %: the world's one figure, from its spec (<see cref="WorldRules.Oxygen"/>), none in space. What a body can use is the air at its point (<see cref="AirAt"/>).</summary>
    public virtual double Oxygen => WorldRules.Oxygen;

    /// <summary>Its kind of air is toxic, never breathed without the helmet whatever its oxygen (<see cref="WorldRules.Toxic"/>); space has no air to be.</summary>
    public virtual bool Toxic => WorldRules.Toxic;

    /// <summary>
    /// The air a body breathes at a point: the oxygen it can use, %, the world's figure times its air's thickness at the point's
    /// height (<see cref="WorldRules.ThicknessAt"/>), never above the figure, so thick air doesn't make bad air good, none in space;
    /// and whether it's toxic. Every reader of the outside air at a place asks here: the suit at the sleeper's head, the people
    /// dressing for a place's height and, through the suit, the visor. (T4.4 puts the sealed volume a point is in ahead of the
    /// world's air, in this same call.)
    /// </summary>
    public (double Oxygen, bool Toxic) AirAt(Vector3 at) => SpaceStandIn != null ? (SpaceStandIn(new SurvivalVitals.Model.Pos(at.X, at.Y, at.Z), 0).OxygenPercent, Toxic) : (Oxygen * Math.Min(1, WorldRules.ThicknessAt(at.Y)), Toxic);

    /// <summary>How much of the world's air there is at a point, 0 none (space, an airless world, over the air's ceiling) to 1 a normal world's at sea level: <see cref="AirAt"/> against its figure.</summary>
    public float AirShareAt(Vector3 at) => Oxygen > 0 ? (float)Math.Clamp(AirAt(at).Oxygen / Oxygen, 0, 1) : 0f;

    /// <summary>Its air can be breathed unaided at sea level, short of breath or not, its weather's heat and cold aside (its wildlife and its world's people with no place read this).</summary>
    public bool Breathable => AirAt(new Vector3(0f, Spec.Sea.Level, 0f)) is var (oxygen, toxic) && Data.Breathing.Oxygen.Breathable(oxygen, toxic, hardAir: 0);

    /// <summary>Life out in the open: none without air (vacuum fauna is later).</summary>
    public bool HasLife => HasAir;

    /// <summary>Open liquid on its ground (seas, lakes, rivers), once made.</summary>
    public virtual bool HasWater => _hasWater ??= Array.Exists(Made.Map.Flags, f => (f & (CellFlags.Water | CellFlags.River)) != 0);
    bool? _hasWater;

    /// <summary>Its system, seen from it: what its sky shows, its days counted in its system's.</summary>
    public virtual StarSystem Seen => Planet.StarSystem;

    /// <summary>The galaxy clock in its system's days (<see cref="Slice.Game.Game.DaysIn"/>): the same on every world of the system, run or parked.</summary>
    public double Days => Game.DaysIn(Seen);

    /// <summary>The hour of its day, 0 to 1, on the galaxy clock: what its creatures and people keep their hours by.</summary>
    public double TimeOfDay => Days - Math.Floor(Days);

    /// <summary>The copy of a frame point nearest another: its ground wraps round the world.</summary>
    public virtual Vector3 NearestCopy(Vector3 p, Vector3 to) => Planet.NearestCopy(p, to);

    /// <summary>The colour of the grit thrown up at a point (dust, a blast's cloud): its ground's.</summary>
    public virtual Color Grit(Vector3 at) => Planet.Grit(at);

    /// <summary>The colour of a chip knocked off a material at a point: its ground's.</summary>
    public virtual Color ChipColor(TerrainDigging.Terrain.CellMaterial material, Vector3 at) => Planet.ChipColor(material, at);

    /// <summary>
    /// The shots in this world, in flight, stuck or set down (ARCHITECTURE.md 1: a shot is held by the world it is in). They are in
    /// the frame of what they hit (the ground's collision, places, wildlife, blood: <see cref="Wrap"/>), so they go round the map with
    /// the focus, never with whoever fired them.
    /// </summary>
    public readonly GalHack.Arms.ShotPool Shots = new(256);

    /// <summary>Containers on the ground: creature bodies and bags.</summary>
    public Slice.Items.Lootables Loot
    {
        get => Has(_loot, "loot");
        protected set
        {
            _loot = value;
            value.Removed += l => HolderGone?.Invoke(l.Id); // (every world's, an orbit's too: what goes from it is gone for good)
        }
    }

    /// <summary>The cryopods this world holds: its structures' (<see cref="Vessel.Pods"/>).</summary>
    public IEnumerable<Slice.Start.CryoPod> Pods => Vessels.SelectMany(v => v.Pods.Values);

    public bool IsBuilt => Planet != null;

    /// <summary>Why its world's build threw (null while it builds, and once it is built); named as it threw (<see cref="Make"/>).</summary>
    public Exception BuildFault => _building is { IsFaulted: true } b ? b.Exception.InnerException : null;

    /// <summary>Bodies and hover bikes that have gone round the map so far, one at a time, each with its riders (<see cref="Wrap"/>; tests read it).</summary>
    public int Wraps { get; private set; }

    /// <summary>The planet has been generated and its world set up (fires once, on the main thread).</summary>
    public event Action Built;

    /// <summary>A body went round the map, alone, by this much (<see cref="Wrap"/>): what is bound to it follows it.</summary>
    public event Action<Body, Vector3> BodyWrapped;

    Task<PlanetWorld> _building;
    PlanetSurface.World.Generation.Stamp _buildingOf;
    readonly Dictionary<Body, Vessel> _vesselOf = new();
    double _valleyTimer;
    float _valleyFloor;

    /// <summary>
    /// The zone itself never moves, so it isn't interpolated: a zone parked or woken (a pause) then resets nothing under it,
    /// where the reset walked every node of the zone (20-30 ms for the orbit's). What hangs from it is, as it was by inheriting.
    /// </summary>
    protected void StandStill()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        foreach (Node c in GetChildren()) Interpolated(c);
        ChildEnteredTree += Interpolated;
    }

    static void Interpolated(Node c)
    {
        if (c.PhysicsInterpolationMode == PhysicsInterpolationModeEnum.Inherit) c.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On;
    }

    public override void _Ready()
    {
        ProcessPhysicsPriority = 50; // after the physics host (-10) and game logic (0): the wrap round the map sees where things ended up
        StandStill();
        Data ??= GameData.Shared;
        if (Settings == null || Game == null) throw new InvalidOperationException($"{Name} was made without the game or its settings");
        // A zone made without a world (a tool, a probe): the start of the world the slice's tests are tuned on.
        if (Spec == null)
        {
            PlanetSurface.World.StartPlace place = Slice.Game.WorldChoice.Tested.Place();
            (Spec, Context) = (place.Body.Spec, new PlanetSurface.World.BuildContext { Share = place.Share(place.Body) });
        }
        GalHack.Terrain.Ground.ConfigureWorldBounds();
        // Trunks and boulders are solid (planet-surface's rules): colliders in the near rings.
        PlanetSurface.Terrain.FarBuilder.Solids ??= PlanetSurface.Terrain.FloraSolidRules.Load(GameData.Proto("planet-surface", "data", "flora-solids.json"));

        SkyLit.Watch(GetTree());
        Sky = new SkyRig { Name = "Sky", Clock = () => Days }; // the galaxy clock, read: it keeps none
        AddChild(Sky);
        Light = new SkyLight { Name = "SkyLight", Zone = this };
        AddChild(Light);
        Streamer = new TerrainStreamer { Name = "Terrain", Interests = () => Game.Worlds.GroundOn(this), FocusOf = Focus };
        Streamer.SunToward = () => Sky?.Sun is { } sun && sun.IsInsideTree() ? sun.GlobalBasis.Z.Normalized() : Vector3.Up;
        AddChild(Streamer);
        Streamer.Arrivals.Solid += TurnedSolid;
        Sea = new MeshInstance3D
        {
            // Subdivided so its far side can sink over the horizon with the land (round_sink in the water shader).
            Name = "Sea", Mesh = new PlaneMesh { Size = new Vector2(24000f, 24000f), SubdivideWidth = 95, SubdivideDepth = 95 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = PlanetSurface.Terrain.TerrainStreamer.RoundSink(17000f),
        };
        AddChild(Sea);
        Sfx = new PlanetSurface.Fx.Sfx { Name = "Sfx" };
        AddChild(Sfx);

        Physics = new PhysicsWorld(Data.Physics);
        HoldLifts();
        Physics.Zone.Strength = WorldRules.Gravity;
        Physics.Zone.Ceiling = WorldRules.AirCeiling; // the world's own crossing, from its making on
        MakeHost();
        Physics.Unregistered += body => { _vesselOf.Remove(body); Held.Remove(body); _stirred.Remove(body); };

        Weather = new SurfaceWeather { Name = "Weather", Zone = this };
        AddChild(Weather);
        MakeArms();
        MakeStructureSystems();
        Wildlife = new WildlifePatch { Name = "Wildlife", Zone = this };
        AddChild(Wildlife);
        Underwater = new UnderwaterView { Name = "Underwater", Zone = this };
        AddChild(Underwater);
        Loot = new Slice.Items.Lootables { Name = "Loot", Items = Data.Items, BagSize = Data.Rules.Containers.Bag, BodyAt = c => Wildlife.WorldOf(c), DrawnOf = DrawnOf };
        AddChild(Loot);
        Wildlife.BodiesMoved += Loot.Rebind; // a body's container follows it across a relay

        // Places collide on the world layer: walkers, vessels, E and the tool meet them (planet-surface's own layer is its own).
        PlanetSurface.Poi.PoiLayer.PlaceLayer = GalHack.Physics.Layers.World;
        PlanetSurface.Poi.PoiLayer.Tiered = true; // places are drawn by distance; a near one stands as a structure (Places/PoiPlaces)
        PlanetSurface.Infra.InfraLayer.OreTellsCollide = true; // ore rocks are solid; the Sleeper tool breaks them down for a little ore
        Pois = new PlanetSurface.Poi.PoiLayer { Name = "Pois", Sky = Sky };
        AddChild(Pois);
        Infra = new PlanetSurface.Infra.InfraLayer { Name = "Infra" };
        AddChild(Infra);
        Streamer.AddSolidSource(points => Infra.WantSolids(Streamer.Arrivals, points)); // its solids on the world's ticks, after the ground's
        MakePlaces();
        Pois.Keeps = Places.Keeps;
        Infra.WreckSolid += Places.WreckSolid;
        Light.Places = () => Places.Standing;
        if (!MakeLater) Make();
    }

    /// <summary>
    /// Starts making its world off the main thread, if it isn't already: one build for every world (T2.6), the start world, a moon
    /// or another star's world alike, its places from its own layer roll with its places' catalogue, its sky the system's.
    /// </summary>
    public void Make()
    {
        if (Making) return;
        PlanetSpec spec = Spec;
        PlanetSurface.World.BuildContext context = Context;
        PlanetSurface.Poi.PoiCatalog catalog = PoiCatalog;
        // A build that throws is named as it throws, before anyone sees it fail, whether or not its world runs (a parked one doesn't).
        string name = Name;
        _buildingOf = Generation.Now;
        long asked = System.Diagnostics.Stopwatch.GetTimestamp();
        _building = Generation.Run(stop =>
        {
            context.Times.Stop = stop;
            try
            {
                context.Times.Add("start: waiting for a worker", System.Diagnostics.Stopwatch.GetElapsedTime(asked).TotalMilliseconds);
                PlanetWorld w = PlanetWorld.Build(spec, catalog, context);
                context.Times.Time("finishing: rock look", () => PlanetSurface.Terrain.RockLook.Of(w)); // its cliffs' look made here, not on the frame its ground is set up
                return w;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                if (stop.IsCancellationRequested) throw new OperationCanceledException(stop); // (told to stop inside work it had shared out)
                GalHack.Testing.Checks.Fault(name, spec.Seed, "building its world", e);
                throw;
            }
            finally { context.Times.Stop = default; }
        });
    }

    // ---- Arriving --------------------------------------------------------------------------

    /// <summary>Waits for the planet to finish generating (tests and screenshots, which have nothing else to do).</summary>
    public void WaitForPlanet()
    {
        if (_building == null) return;
        _building.Wait();
        Arrive();
    }

    void Arrive()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double lap = 0;
        foreach (string part in Arriving())
        {
            double t = watch.Elapsed.TotalMilliseconds;
            Planet.Context.Times.Add($"arriving: {part}", t - lap);
            lap = t;
        }
        ArriveMs = watch.Elapsed.TotalMilliseconds;
        Planet.Context.Times.Time("arriving: its sleeper woken", () => Built?.Invoke());
    }

    /// <summary>Setting the world up on the main thread, a piece at a time (each piece's name as it is done).</summary>
    IEnumerable<string> Arriving()
    {
        Planet = _building.Result;
        _building = null;
        _rules = null; // its rules read its made world's field today from here on
        Game.Worlds.Identify(this);
        Use(); // its own, shown by the view while it is the world drawn

        Edits = new PlanetEdits(Planet.Terrain, Streamer, Physics);
        Edits.Edited += edit => Infra.GroundDug(edit.Removed); // an ore rock or a piece of the world's dressing doesn't hang on over a hole
        Infra.Broke += foot => { if (Dust != null) Dust.Puff(foot, Grit(foot), 1.4f); }; // it crumbles away with its ground
        Edits.Edited += edit => DugDry(edit.Removed);
        Edits.Edited += edit => Wildlife.Dug(edit.Removed); // what stood over it falls in
        Edits.Edited += edit => Places.Dug(edit.Removed); // a town's people over it fall in
        Edits.Edited += _ => Light.Touch();
        Physics.Terrain = Edits;
        Grounds.Add(Planet.Terrain);
        Stuck = new Stuck(Planet.Terrain, Streamer, Placement) { Ceiling = Physics.Zone.Ceiling };
        Physics.StuckFields.Add(Stuck);
        Water = new PlanetWater(Planet);
        Physics.Water = Water;
        Physics.Flora = this;
        Physics.Land = new UnsolidLand(this);
        Physics.Stirred += b => { if (Held.Contains(b)) _stirred.Add(b); };
        _ = Trees; // made with the world, not in the frame the first tree falls (several ms)
        yield return "ground";
        Pois.Build(Planet);
        yield return "places";
        Infra.Build(Planet);
        yield return "infrastructure";
        Vector3 landing = Start = StartSite is { Buried: { } start } ? start.Exit.ToGodot() : LandingSite;
        foreach (string part in Streamer.Setting(Planet, landing, _riverMaterial = WaterMaterial(sea: false))) yield return part;
        Sea.MaterialOverride = _seaMaterial = WaterMaterial(sea: true);
        MakeDry(Start); // (its first dry mask on its way while the rest arrives: the eye starts there)
        yield return "sea";
        Sky.SetWorld(Planet, SkySurfaces);
        yield return "sky";
        Underwater.SetWorld(Planet);
        yield return "underwater";
        // In one piece: each reads the other as it steps (the wind on the creatures, the creatures in the wind).
        Weather.SetWorld();
        SetDown?.Invoke(); // (before anything lives there: what it sets down keeps them off)
        Wildlife.SetWorld(Planet, landing);
        PlacesLive();
        yield return "weather and wildlife";
        // Each weapon its people and machines may carry, made ready to hang on them: 7 to 8 ms each, a step each, the first world only.
        foreach (GalHack.Arms.WeaponDef def in Data?.Arms?.All ?? Array.Empty<GalHack.Arms.WeaponDef>())
            if (Slice.Arms.GunModel.ReadyToHang(def)) yield return "arms";
        foreach (string part in Game.Worlds.PutBackIn(this)) yield return part; // last: its ground and its places are made
    }

    IEnumerator<string> _arriving;

    /// <summary>Set up, ready to be the zone you are in.</summary>
    public virtual bool Arrived => Planet != null && _arriving == null;

    /// <summary>
    /// For a body made while you are elsewhere: once its world is made, one piece of setting it up
    /// on the main thread per call, so none of it shows as a hitch. True once it has all arrived.
    /// </summary>
    public bool TryArrive()
    {
        if (Arrived) return true;
        if (_arriving == null)
        {
            if (_building is not { IsCompletedSuccessfully: true }) return false; // (cancelled: the world is going; threw: named, and it never comes)
            _arriving = Arriving().GetEnumerator();
        }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        bool more = _arriving.MoveNext();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        ArriveMs = Math.Max(ArriveMs, ms);
        if (more) ArriveSteps += $"{_arriving.Current} {ms:F0} ms, ";
        if (more) return false;
        _arriving = null;
        Built?.Invoke();
        return true;
    }

    /// <summary>Its build's phase: the worker's (<see cref="PlanetSurface.World.BuildContext.Phase"/>), then being set up here, then built.</summary>
    public string BuildPhase => Planet == null ? Context.Phase : Arrived ? "built" : "setting up";

    /// <summary>What each piece of a stepped arrival took (tests print it).</summary>
    public string ArriveSteps { get; private set; } = "";

    /// <summary>The world, once made, whether or not it has arrived in the scene yet (any thread may read its maps).</summary>
    public PlanetWorld Made => Planet ?? (_building is { IsCompletedSuccessfully: true } b && _buildingOf.Current ? b.Result : null);

    /// <summary>How long arriving took on the main thread, ms: all of it at once, or the longest piece of a stepped arrival (tests read it: it must not show as a hitch).</summary>
    public double ArriveMs { get; private set; }

    /// <summary>
    /// The shaders' world-wide settings of its own, offered to the view (its map's size), which shows them while it is the world drawn
    /// (T2.7). A body with no air offers no weather, and so shows none.
    /// </summary>
    public void Use()
    {
        if (Planet == null) return;
        GalHack.View.Render.Global(this, PlanetSize, new Vector2((float)Planet.Width, (float)Planet.Height));
    }

    static readonly StringName PlanetSize = "planet_size";

    /// <summary>
    /// The world's start site, if it has one: its start's want (the sleepers' bunker), sited by its rule as the world was built. The
    /// streaming and the creatures' calm opening centre on its way out; a world with none, on the generator's landing site.
    /// </summary>
    public PlanetSurface.Poi.PoiSite StartSite => Planet == null ? null : System.Linq.Enumerable.FirstOrDefault(Planet.Pois, p => p.Want == PlanetSurface.Skies.Requirements.Bunker);

    /// <summary>Sets the game's structures down at their sites (the start's bunker) once its ground and weather are set, before anything lives there.</summary>
    public Action SetDown;

    /// <summary>The places on the planet (ruins, wrecks, abandoned works), drawn by planet-surface's POI layer.</summary>
    public PlanetSurface.Poi.PoiLayer Pois { get; private set; }
    public PlanetSurface.Infra.InfraLayer Infra { get; private set; }

    static PlanetSurface.Poi.PoiCatalog _poiCatalog;
    /// <summary>The POI generator's families and pieces, read once.</summary>
    public static PlanetSurface.Poi.PoiCatalog PoiCatalog => _poiCatalog ??= PlanetSurface.Poi.PoiCatalog.Load(GameData.Proto("poi-generator", "data"));

    /// <summary>Where the game starts, on the ground.</summary>
    public Vector3 Start { get; private set; }

    /// <summary>The generator's landing site, on the ground.</summary>
    public Vector3 LandingSite => Grounds.NaturalAt((float)Planet.Landing.X, (float)Planet.Landing.Y);

    /// <summary>A creature's drawn body, in whichever sim's view it is (the patch's, or a cave's or place's).</summary>
    public Node3D DrawnOf(global::Wildlife.Creature c)
    {
        if (Wildlife.View.ViewOf(c) is { } v) return v;
        foreach (DeepSite s in Wildlife.Sites) if (s.ViewOf(c) is { } d) return d;
        return null;
    }

    ImageTexture _seaMap;

    ShaderMaterial WaterMaterial(bool sea)
    {
        WorldLook look = Planet.Look;
        var water = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("shallow"), look.Shallow);
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("deep"), look.Deep);
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("lava"), look.Lava);
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("glow"), look.LiquidGlow);
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("shine"), look.Shine);
        // Rivers read the sea's mask too: where one reaches the sea, the sea draws it.
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("sea_map"), _seaMap ??= Planet.SeaTexture());
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("sea_mask"), Planets.Gen.WorldMap.SeaFrom);
        water.SetShaderParameter(PlanetSurface.Fx.Names.Of("sea"), sea);
        Planet.StillWater(water);
        return water;
    }

    // ---- Dry ground over the sea --------------------------------------------------------------

    const int DryTexels = DryMask.Texels; // a metre each, round the eye
    const float DryMove = 48f; // how far the eye goes from the mask's middle before a new one is made round it
    Image _dry;
    ImageTexture _dryTexture;
    /// <summary>The mask shown (its texels as the shaders have them, with the dug columns marked since) and the point it is round.</summary>
    byte[] _mask;
    Vector3 _dryAt = new(float.NaN, 0f, 0f);
    bool _dug; // marked since it was last shown
    Vector4 _dryArea;
    /// <summary>The next mask, made on a worker round a point; the columns dug meanwhile, marked into it when it is taken.</summary>
    Task<(byte[] Mask, Vector3 At, int Marked, double Ms)> _dryJob;
    readonly List<(int X, int Z)> _dugSince = new();

    /// <summary>Columns dug under sea level (canonical) where the sea is drawn, in under the shore, but the ground held none.</summary>
    readonly HashSet<(int X, int Z)> _dugDry = new();

    /// <summary>A pit dug in the shore under the sea's level stays as dry as the ground it was dug from: the sea stops drawing over it.</summary>
    void DugDry(IReadOnlyList<TerrainDigging.Terrain.RemovedCell> cells)
    {
        foreach (var c in cells)
        {
            if (c.Cell.Y >= Planet.Source.WaterLevel + 1f) continue; // its floor is still over the water
            int x = (int)Mathx.WrapX(c.Cell.X, Planet.Width), z = (int)Mathx.Wrap(c.Cell.Z, Planet.Height);
            if (_dugDry.Contains((x, z)) || !Planet.Map.IsSea(x + 0.5, z + 0.5) || Planet.Source.WaterSurfaceAt(x + 0.5, z + 0.5, out _)) continue;
            _dugDry.Add((x, z));
            if (_dryJob != null) _dugSince.Add((x, z)); // (the mask on its way was begun before it)
            if (_mask != null && DryMask.Dug(Planet, _mask, _dryAt, x, z))
            {
                DryMarked++;
                _dug = true; // (shown on the next frame)
            }
        }
    }

    /// <summary>
    /// The sea plane is drawn by the world map's cells. A place whose pad stands dry over a sea cell, with
    /// rooms dug below sea level, showed the plane through its openings: a sheet of water hanging at
    /// ground level over a stairwell. Round the eye, each such place's footprint where the ground holds no
    /// sea (as the water is decided, <see cref="PlanetTerrainSource.WaterSurfaceAt"/>) is marked dry, and
    /// the sea draws nothing there; so is every column dug under the sea's level where it held none (<see cref="DugDry"/>).
    /// The mask is made on a worker (<see cref="DryMask"/>: asking the ground for its water texel by texel took 27 to 36 ms of
    /// a frame each time the eye had gone 48 m), and the main thread only takes it and hands it to the sea's shader.
    /// </summary>
    void KeepDry(Vector3 eye)
    {
        if (_seaMaterial == null || Planet == null) return;
        if (_dryJob is { IsCompleted: true } done)
        {
            _dryJob = null;
            TakeDry(done);
        }
        if (_dryJob == null && (float.IsNaN(_dryAt.X) || new Vector2(eye.X - _dryAt.X, eye.Z - _dryAt.Z).Length() >= DryMove)) MakeDry(eye);
        if (_dug) ShowDry();
    }

    /// <summary>The next mask begun on a worker round a point, from the world's facts and the columns dug so far.</summary>
    void MakeDry(Vector3 round)
    {
        PlanetWorld planet = Planet;
        (int X, int Z)[] dug = _dugDry.ToArray();
        _dugSince.Clear();
        _dryJob = Task.Run(() =>
        {
            long t = System.Diagnostics.Stopwatch.GetTimestamp();
            var mask = new byte[DryTexels * DryTexels];
            int marked = DryMask.Places(planet, round, mask);
            foreach (var (x, z) in dug) if (DryMask.Dug(planet, mask, round, x, z)) marked++;
            return (mask, round, marked, System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        });
    }

    /// <summary>A mask made: it is the one shown from now on, with the columns dug since it was begun.</summary>
    void TakeDry(Task<(byte[] Mask, Vector3 At, int Marked, double Ms)> job)
    {
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!job.IsCompletedSuccessfully)
        {
            Fault("the sea's dry mask", job.Exception);
            _dryAt = Focus(); // (not begun again at once: the next once the eye has moved on)
            return;
        }
        (_mask, _dryAt, DryMarked, double ms) = job.Result;
        foreach (var (x, z) in _dugSince) if (DryMask.Dug(Planet, _mask, _dryAt, x, z)) DryMarked++;
        _dugSince.Clear();
        ShowDry();
        DryRedraws++;
        DryLastMs = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        DryWorstMs = Math.Max(DryWorstMs, DryLastMs);
        DryWorkerMs = ms;
    }

    /// <summary>The dry masks taken round the eye, the last one's and the worst one's main-thread time to take and show it, ms, and the last one's time on its worker (tests).</summary>
    public int DryRedraws { get; private set; }
    public double DryLastMs { get; private set; }
    public double DryWorstMs { get; set; }
    public double DryWorkerMs { get; private set; }

    /// <summary>The mask to the sea's shader: its texels into the one texture (the material's own texture parameter set once), and its area when it moved.</summary>
    void ShowDry()
    {
        _dug = false;
        if (_dry == null) _dry = Image.CreateFromData(DryTexels, DryTexels, false, Image.Format.R8, _mask);
        else _dry.SetData(DryTexels, DryTexels, false, Image.Format.R8, _mask);
        if (_dryTexture == null)
        {
            _dryTexture = ImageTexture.CreateFromImage(_dry);
            _seaMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("dry_map"), _dryTexture);
        }
        else _dryTexture.Update(_dry);
        var (ox, oz) = DryMask.Corner(_dryAt);
        var area = new Vector4(ox, oz, DryTexels, DryMarked > 0 ? 1f : 0f);
        if (area == _dryArea) return;
        _dryArea = area;
        _seaMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("dry_area"), area);
    }

    /// <summary>Metres of ground round the eye the sea is kept off (for tests).</summary>
    public int DryMarked { get; private set; }

    /// <summary>Whether the sea is kept off a point (for tests): it lies in the dry mask's area and is marked.</summary>
    public bool KeptDry(float x, float z)
    {
        if (_mask == null) return false;
        var (ox, oz) = DryMask.Corner(_dryAt);
        int i = (int)MathF.Floor(x - ox), k = (int)MathF.Floor(z - oz);
        return i >= 0 && k >= 0 && i < DryTexels && k < DryTexels && _mask[k * DryTexels + i] != 0;
    }

    /// <summary>The dry mask shown now: the point it is round and a copy of its texels, as the sea's shader has them (null before the first; tests).</summary>
    public (Vector3 At, byte[] Texels)? DryShown => _mask == null ? null : (_dryAt, (byte[])_mask.Clone());

    /// <summary>The sea's shader's own copy of the dry mask, read back from its texture (null before the first; tests).</summary>
    public byte[] DryUploaded => _dryTexture?.GetImage()?.GetData();

    /// <summary>Whether a dry mask is being made on its worker now (tests wait for it).</summary>
    public bool DryMaking => _dryJob != null;

    // ---- Vessels --------------------------------------------------------------------------

    /// <summary>Onto the world's list of structures: only a vessel's <see cref="Vessel.Attach"/> does this, and its handle undoes it.</summary>
    public void Track(Vessel vessel)
    {
        Vessels.Add(vessel);
        _vesselOf[vessel.Body] = vessel;
    }

    /// <summary>
    /// Off the world's list: the vessel leaves it, taken away for good or gone to another world (a fold, the seam). The rounds still
    /// flying here let go of it, so none looks at a hull that is no longer in this world (one freed would throw, and stop them all).
    /// </summary>
    public void Untrack(Vessel vessel)
    {
        Vessels.Remove(vessel);
        _vesselOf.Remove(vessel.Body);
        Shots.Forget(vessel);
    }

    /// <summary>A vessel about to be taken out of the world: whoever is in it is set out first (the sleeper listens).</summary>
    public event System.Action<Vessel> Removing;

    /// <summary>
    /// Takes a vessel out of the world for good (its last block gone, salvaged, cleared away): anyone seated in it or
    /// aboard is set out first, and any vessel in it, so freeing its node frees only its own. It leaves by its handle, and its body, its node and what it draws go.
    /// </summary>
    public void Remove(Vessel vessel)
    {
        if (!Vessels.Contains(vessel)) return;
        vessel.Part(int.MaxValue); // (what had broken off it stays)
        Removing?.Invoke(vessel);
        HolderGone?.Invoke(vessel.Id);
        if (vessel.IsBase) vessel.LetGoOfGround(); // (its blocks let go of theirs one by one as they went; its rooms go with it)
        foreach (Vessel v in Vessels)
            if (v.Body.Frame == vessel.Body) Riding.Move(v.Body, vessel.Body.Frame);
        TakeOut(vessel);
        vessel.Drawn.Leave();
        vessel.Node.QueueFree();
        vessel.Cabin.QueueFree();
    }

    /// <summary>A vessel out of the world's play: off its lists, its body out of the physics, its shapes to go with its nodes.</summary>
    void TakeOut(Vessel vessel)
    {
        vessel.Attached.Detach();
        Physics.Unregister(vessel.Body);
        vessel.Node.TreeExiting += vessel.HullShapes.Free; // (as its body goes, at the frame's end)
        vessel.Cabin.TreeExiting += vessel.Cabin.Shapes.Free;
    }

    /// <summary>
    /// Lets go of a wreck nobody is near and nothing is in or on (<see cref="Hulks"/>, which asks): out of play at once, whole and unseen, and freed over the
    /// frames after (<see cref="Slice.Places.GoingDown"/>). It isn't gone (<see cref="Remove"/>): its record says how it stands, or its plan makes it the same, and nothing is reported.
    /// </summary>
    internal void LetGo(Vessel vessel, Slice.Places.GoingDown into)
    {
        if (!Vessels.Contains(vessel)) return;
        TakeOut(vessel);
        vessel.Drawn.Visible = false;
        foreach (Node n in new Node[] { vessel.Drawn, vessel.Node, vessel.Cabin })
        {
            n.ProcessMode = ProcessModeEnum.Disabled;
            into.Add(n, vessel.Name);
        }
    }

    public Vessel VesselOf(Body body)
    {
        if (body == null) return null;
        if (_vesselOf.TryGetValue(body, out Vessel v)) return v;
        foreach (Vessel vessel in Vessels)
            if (vessel.Body == body)
            {
                _vesselOf[body] = vessel;
                return vessel;
            }
        return null;
    }

    /// <summary>The space in a structure, where the nodes of what it holds hang and collide: its cabin, or the world's own for none.</summary>
    public Node SpaceIn(Body holder) => holder == null ? this : VesselOf(holder).Cabin;

    // ---- Every frame and tick --------------------------------------------------------------

    public override void _Process(double delta)
    {
        if (_building != null)
        {
            if (!_building.IsCompletedSuccessfully) return; // a build that threw was named as it threw (Make), and holds its BuildFault
            Arrive();
        }
        if (!Arrived) return;
        Vector3 focus = Focus();
        UpdateValleyFog(delta, focus);
        Vector3 eye = Camera?.GlobalPosition ?? focus;
        PlaceSea(eye);
        KeepDry(eye);
        Sky.PlaceCloudDeck(eye);
        Light.DimFog(Sky.Environment);
        Underwater.Follow(eye, Camera);
        // The water's underside is lit by the day above it.
        float day = 0.15f + 0.85f * Sky.Daylight;
        _seaMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("daylight"), day);
        _riverMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("daylight"), day);
        _seaMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("rain"), Weather.RainHere);
        _riverMaterial.SetShaderParameter(PlanetSurface.Fx.Names.Of("rain"), Weather.RainHere);
    }

    /// <summary>
    /// Its ticks so far since it arrived: the clock its simulation's worker answers are taken on (<see cref="Later{T}"/>), and the one
    /// every step it takes every few ticks is phased by. Never the ticks it spent being made: how many those are is how long its worker
    /// took, the machine's and not the seed's (T2.12: counted from its node's first tick, a door's look and the sky light's fell on
    /// other ticks of the same play in two runs of one seed).
    /// </summary>
    public long Tick { get; private set; }

    /// <summary>One more of its ticks, once it has arrived (<see cref="Tick"/>): every kind of world steps it, first thing on its tick.</summary>
    protected void StepTick()
    {
        if (Arrived) Tick++;
    }

    /// <summary>
    /// Work for its simulation on a worker, taken on its tick <paramref name="lead"/> ticks from this one (<see cref="TickJob{T}"/>):
    /// on that tick whatever the machine, the tick waiting for it if need be.
    /// </summary>
    public TickJob<T> Later<T>(Func<System.Threading.CancellationToken, T> work, int lead, string what) => new(Generation.Run(work), Tick + lead, what);

    public override void _PhysicsProcess(double delta)
    {
        StepTick();
        if (Planet != null) Wrap();
        if (Streamer != null) HoldLoose();
        TakeBroken();
        if (!Arrived) return;
        Topple();
        Scrap();
        AdvanceSky(delta);
        TickHolders();
    }

    /// <summary>
    /// Its holders on its own tick, against the galaxy clock, whether it is drawn or not: each structure's hits since its last tick
    /// (T1.11: what a crash or a shot breaks off lands on the tick, never a frame), each climate pod's fuel, each structure's power and
    /// fuel, then its rooms' air, each by the clock's step since its last tick in one step (a parked world's gap too, till T3.2's segments).
    /// </summary>
    protected void TickHolders()
    {
        for (int i = 0; i < Vessels.Count; i++) // (by index: what breaks away joins the list, a hull lost leaves it)
        {
            Vessels[i].Part(Vessel.PartedATick);
            Vessels[i].Hits.Flush();
        }
        BuildShapes();
        double clock = Game.Clock, step = double.IsNaN(_heldAt) ? 0 : Math.Max(0, clock - _heldAt);
        _heldAt = clock;
        foreach (Device d in Devices)
            if (d.Constructor == null) d.Tick(step); // a climate pod's burn (a replicator only lights its panel); constructors are the game's machines'
        foreach (Vessel v in Vessels)
        {
            v.TickWeight();
            // Creative's free power is the player's own; an NPC flying its own ship is free of fuel in any game; every other burns its own.
            v.TickPower(clock, v.FlownByNpc || (Settings.Rules.Mode == GalHack.Items.GameMode.Creative || Game.FreePower) && v.IsPlayers);
            v.TickAir(clock);
            v.TickDock();
        }
        for (int i = 0; i < Vessels.Count; i++) Vessels[i].Turrets.Tick((float)Math.Min(step, 0.1), Arms); // (by index: what a shot breaks away joins the list)
        Shields.Tick();
    }

    double _heldAt = double.NaN;

    /// <summary>
    /// Collision chunks built a tick of its world, all its structures together: a count, never a time (T1.11), so the tick a hulk, a wreck
    /// or a structure set down whole collides is the seed's on any machine, and a world arriving with many wrecks spreads them over ticks.
    /// One: a chunk is some 2 ms on this machine and up to 17 on the minimum spec's stand-in under load (WarpTest), what test-build's 2 ms
    /// budget let through at the least.
    /// </summary>
    public const int ShapesPerTick = 1;

    /// <summary>The most one tick's collision building took, ms: any tick, and one that put no structure's whole compound in (measured, never a limit).</summary>
    public double ShapesWorstTickMs { get; private set; }
    public double ShapesWorstChunksMs { get; private set; }

    /// <summary>
    /// A tick's collision still to build: <see cref="ShapesPerTick"/> chunks of the one of its <see cref="Vessels"/> with any to build that is nearest a sleeper
    /// (by where both are this tick, so on every machine; the first of them where nobody is): what somebody could touch never waits behind a crash site further off. At
    /// most one compound goes into the physics space a tick (a structure's hull once its last chunk is built, its cabin the tick after, <see cref="Vessel.BuildPendingShapes"/>); and the next deco
    /// piece one came with is stood up.
    /// </summary>
    public void BuildShapes()
    {
        Nearest(static v => v.PendingDecos)?.StandNextDeco();
        Vessel next = Nearest(static v => v.PendingShapes);
        if (next == null) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        bool chunks = next.PendingChunks > 0;
        next.BuildPendingShapes(ShapesPerTick); // (all of it in, it tells what stands on it: TurnedSolid)
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        ShapesWorstTickMs = Math.Max(ShapesWorstTickMs, ms);
        if (chunks) ShapesWorstChunksMs = Math.Max(ShapesWorstChunksMs, ms);
    }

    /// <summary>Of its <see cref="Vessels"/> with any to come, the one nearest a sleeper.</summary>
    Vessel Nearest(Func<Vessel, int> toCome)
    {
        Vessel next = null;
        float near = float.PositiveInfinity;
        foreach (Vessel v in Vessels)
        {
            if (toCome(v) == 0) continue;
            float off = OffSleepers(v);
            if (next == null || off < near) (next, near) = (v, off);
        }
        return next;
    }

    /// <summary>How far a structure's outside is from the nearest sleeper in this world, m (under 0 where they stand within its reach), or no end where there is none.</summary>
    float OffSleepers(Vessel v)
    {
        float off = float.PositiveInfinity;
        for (int i = 0; i < Game.Sleepers.Count; i++) // (by index: no enumerator boxed a tick)
            if (Game.Sleepers[i].Body is { } s && s.Zone == this) off = MathF.Min(off, System.Numerics.Vector3.Distance(s.Body.WorldPosition, v.Body.WorldPosition) - v.Body.Shape.Radius);
        return off;
    }

    /// <summary>
    /// Its sky on its tick (T1.11), at the galaxy clock's hour (its <see cref="SkyRig.Clock"/>), stood at the eye (the camera; the focus
    /// while none looks), so every body stands where the system has it from where you see it. The simulation never reads it: its sun is
    /// the world's at a point (<see cref="ToSunAt"/>).
    /// </summary>
    void AdvanceSky(double delta)
    {
        Vector3 eye = Camera?.GlobalPosition ?? Focus();
        var (longitude, colatitude) = GlobeAt(eye);
        Sky.Stand(longitude, colatitude, eye.Y);
        Sky.Advance(delta, (float)(Mathx.Wrap(eye.Z, Planet.Height) / Planet.Height * 2.0 - 1.0), Weather.Air(Sky.ToSun.Y), Weather.Wind2D);
    }

    /// <summary>A point of the map on its globe: the longitude its sky turns by (the sun goes down as you go east), and its colatitude.</summary>
    (double Longitude, double Colatitude) GlobeAt(Vector3 p) =>
        (StarSystem.NoonLongitude + Mathx.WrapDelta(p.X - Planet.Width * 0.5, Planet.Width) / Planet.Width * Math.Tau * Slice.Orbit.OrbitRules.Shared.Globe.MapDaysPerTurn,
         GalHack.Stars.SkyFrame.SeamColatitude(Mathx.Wrap(p.Z, Planet.Height), Planet.Height));

    /// <summary>
    /// The world's sun at a point of it, on the galaxy clock: its way in that point's east, up and south, as its sky has it from there.
    /// What its simulation reads (the air's warmth by day, the panels' sun), never the sky drawn from the eye.
    /// </summary>
    public Vector3 ToSunAt(Vector3 p) => ToSunAt(p, Days);

    /// <summary>The same at a moment, in days on the galaxy clock.</summary>
    public Vector3 ToSunAt(Vector3 p, double days)
    {
        var (longitude, colatitude) = GlobeAt(p);
        var (e, u, s) = StarSystem.FrameAt(longitude, colatitude);
        D3 to = Seen.ToStar(days, u * (Seen.Home.Radius + p.Y));
        return new Vector3((float)to.Dot(e), (float)to.Dot(u), (float)to.Dot(s)).Normalized();
    }

    /// <summary>
    /// Each of the world's stars at a point of it at a moment (T7.35, <see cref="StarSystem.StarlightAt"/>): the share of its disc in
    /// sight, the world's own sphere at its true size among what hides it, and how long the point has been lit or in its shadow. At the
    /// point's place on its globe (<see cref="GlobeAt"/>, so every wrapped copy of a point is that point) and its height.
    /// </summary>
    public void StarlightAt(Vector3 p, double days, List<StarSystem.Starlight> into)
    {
        var (longitude, colatitude) = GlobeAt(p);
        Seen.StarlightAt(longitude, colatitude, p.Y, days, into);
    }

    bool _prepared, _drawing = true;

    /// <summary>
    /// Its drawing streams (its ground's meshes and far rings, its roads' tiles): it is drawn, or a crossing of the local sleeper's is
    /// coming into it (ARCHITECTURE.md rule 12: an undrawn world streams collision only, on its ticks, which this leaves be). The world
    /// manager sets it by the points each tick.
    /// </summary>
    public bool Drawing
    {
        get => _drawing;
        set
        {
            if (value == _drawing) return;
            _drawing = value;
            foreach (Node drawing in new Node[] { Streamer, Infra })
                if (drawing != null) drawing.SetProcess(value); // (an orbit streams no ground)
            if (value) DrawAsSet();
        }
    }

    /// <summary>Its drawing as the game's settings have it (OW#10: every world that draws, not the start's alone): the ground's detail and its shading's reach.</summary>
    public void DrawAsSet()
    {
        if (Streamer == null) return; // (an orbit streams no ground)
        Streamer.VoxelRadius = Settings.GroundDetail;
        Streamer.ShadowReach = Game.ShadowReach;
    }

    /// <summary>
    /// Prepared (ARCHITECTURE.md 2b): a destination's world, parked so nothing in it ticks, while what is only drawn round its point
    /// (its ground, far rings, roads' tiles and places) goes on streaming. The world manager sets it by the points each tick.
    /// </summary>
    public bool Prepared
    {
        get => _prepared;
        set
        {
            if (value == _prepared) return;
            _prepared = value;
            foreach (Node drawing in new Node[] { Streamer, Infra, Pois })
                if (drawing != null) drawing.ProcessMode = value ? ProcessModeEnum.Always : ProcessModeEnum.Inherit;
        }
    }

    /// <summary>
    /// What is under a square of its map (x and z, m, whichever copy of it) has just turned solid: its ground streamed in, a place stood up, a
    /// structure's collision built. A craft that came to rest there before that found nothing under its feet, its legs all the way out: it looks
    /// once more (<see cref="GalHack.Physics.VesselController.LookAgain"/>). Told by what makes it solid; a craft at rest never asks.
    /// </summary>
    internal void TurnedSolid(Rect2 where)
    {
        Vector3 middle = new(where.GetCenter().X, 0f, where.GetCenter().Y);
        foreach (Vessel v in Vessels)
        {
            if (v.Controller is not { Frozen: true } craft) continue;
            Vector3 at = NearestCopy(v.Body.WorldPosition.ToGodot(), middle);
            if (where.Grow(2f * v.Body.Shape.Radius).HasPoint(new Vector2(at.X, at.Z))) craft.LookAgain();
        }
    }

    /// <summary>Loose bodies lying where the ground has no collision (past the collision radius): held still, off the weather.</summary>
    public readonly HashSet<GalHack.Physics.Body> Held = new();

    /// <summary>Whether a loose body lies where the ground has no collision, off the weather: held there, or asleep since before the ground went from under it.</summary>
    public bool OffWeather(GalHack.Physics.Body b) =>
        Held.Contains(b) || Streamer != null && b.Motion == GalHack.Physics.Motion.Free && b.Asleep && b.Frame == null && !SolidUnder(b.WorldRound);

    /// <summary>Whether all the ground under a body has collision: one let go while the ground is solid under one end of it alone would go through it with the other.</summary>
    bool SolidUnder(GalHack.Physics.Region round) => Streamer.CollidesUnder(round.Min.ToGodot(), round.Max.ToGodot());

    /// <summary>Those of them something has changed by: whether they lie on the ground yet is asked again, once.</summary>
    readonly HashSet<GalHack.Physics.Body> _stirred = new();

    /// <summary>One held whose lowest corner is this far over the ground, m, lies on it no more: over what its height is read to.</summary>
    const float Lies = 0.05f;

    /// <summary>
    /// Terrain collides only round the player. A loose body (a wreck, a fitting cut off) that wind or a tumble carries out of it
    /// would fall through the world, and be lifted back out by the stuck-safety, again and again. One that comes down there instead
    /// is set on the ground, held asleep and out of the weather, and let go when collision has reached all the ground under it, or when what it lies on is dug away.
    /// A craft nobody flies whose hull comes down there (its hover plates find no ground, or it is out of power, or its footing is gone) lies landed, as one parked there: its feet feel the land's own
    /// data (<see cref="UnsolidLand"/>), so nothing holds it. One on its legs, or held up by its thrusters (or its plates, over water), is left to them, and one with a living sleeper aboard flies on
    /// as its mode says. One that comes down too fast to land strikes the ground first, by the one impact rule, as it would on ground that collides.
    /// </summary>
    void HoldLoose()
    {
        int ahead = 1; // (squares of land read a tick before one that falls comes near them)
        for (int i = 0; i < Vessels.Count; i++)
        {
            Vessel v = Vessels[i];
            GalHack.Physics.Body b = v.Body;
            var free = b.Motion == GalHack.Physics.Motion.Free ? v.Binding as GalHack.Physics.Engine.FreeBinding : null;
            GalHack.Physics.VesselController craft = b.Motion == GalHack.Physics.Motion.Kinematic ? v.Controller : null;
            if (free == null && craft == null || b.Frame != null)
            {
                LetGo(b); // (what holds it now bears it: out of that again, it falls as anything does)
                continue;
            }
            GalHack.Physics.Region round = b.WorldRound;
            v.FellAmong(round);
            if (SolidUnder(round))
            {
                if (v.AmongPlants) continue; // (it isn't let go into any still standing in it)
                LetGo(b);
                v.Lies(round);
                v.ForgetLand();
                continue;
            }
            if (craft?.Frozen ?? Held.Contains(b)) v.LiesAmong(round);
            if (craft != null && (craft.Frozen || craft.Settling || v.Roles.Pilot != null || v.SleeperAboard)) continue;
            if (!v.AmongPlants && _stirred.Remove(b) && v.DepthBelow(Lies, ref ahead) < -Lies) LetGo(b); // (its ground is gone from under it, or what it lay on of itself: it falls)
            if (!Held.Contains(b))
            {
                System.Numerics.Vector3 under = b.InParentCenterOfMass, going = b.InParentPointVelocity(under);
                float fall = MathF.Max(0f, -going.Y);
                Vector3 at = b.WorldPosition.ToGodot();
                float middle = craft == null || Streamer.CollidesAt(at) ? float.NegativeInfinity : Grounds.Top(at.X, at.Z, at.Y) + b.Shape.FeetBelowOrigin - at.Y; // how deep the ground under its middle is in it: what no corner tells
                bool lies = craft == null && b.Asleep && !v.LayHere(round); // (come to rest on what is solid under a part of it: held as it lies, for what the rest of it came down among)
                if (craft == null ? b.Asleep && !lies : fall < 0.5f && (middle < 0f || craft.Gear is { Attached: true })) continue; // it lies still as it is, or its thrusters or its legs hold it up
                float step = fall * (float)GetPhysicsProcessDeltaTime(), dy = lies ? 0f : MathF.Max(v.DepthBelow(step, ref ahead, unsolid: true), middle); // its lowest corner on the ground as it stands, none below it
                if (dy + step < 0f) continue; // it falls on till that corner meets the ground
                if (fall > Physics.Rules.Contacts.SafeSpeed)
                {
                    // Too fast to land: it strikes the ground, and is held next time it meets it, in the crater it dug if that took the ground from under it.
                    if (free != null) (b.InParentVelocity, b.InParentAngularVelocity) = (going, System.Numerics.Vector3.Zero); // (a tumbling body's origin goes by its own way)
                    GalHack.Physics.VesselController.Strike(Physics, b, under with { Y = Grounds.Top(under.X, under.Z, under.Y) }, b.InParentPosition + System.Numerics.Vector3.UnitY * dy);
                    v.Binding.Teleport();
                    continue;
                }
                if (craft != null && b.Tossed <= 0f) v.Settle(); // on its legs, or its hull, as a flown landing leaves it
                else b.InParentPosition += System.Numerics.Vector3.UnitY * dy; // as it lies
                if (craft != null)
                {
                    v.Binding.Teleport();
                    craft.Rest(Physics, b);
                    continue;
                }
                Held.Add(b);
                // Fixed to the engine too: only put to sleep, it would be woken by whatever comes to rest on it, and that by it, for good.
                free.Rigid.FreezeMode = RigidBody3D.FreezeModeEnum.Static;
                free.Rigid.Freeze = true;
            }
            else if (b.Asleep) continue;
            // As it lies: a knock harms it, and moves it no more than it would a thing that is fixed.
            (b.InParentVelocity, b.InParentAngularVelocity) = (System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero);
            free.Teleport();
            free.Rigid.Sleeping = true;
            b.Asleep = true;
        }
    }

    /// <summary>One held is free again, and falls as anything does.</summary>
    void LetGo(GalHack.Physics.Body b)
    {
        if (!Held.Remove(b) || _vesselOf.GetValueOrDefault(b)?.Binding is not GalHack.Physics.Engine.FreeBinding free) return;
        free.Rigid.Freeze = false;
        free.Wake();
    }

    /// <summary>Morning fog pools on the low ground within a kilometre or so (as planet-surface does it).</summary>
    void UpdateValleyFog(double delta, Vector3 focus)
    {
        _valleyTimer -= delta;
        if (_valleyTimer <= 0)
        {
            _valleyTimer = 1.0;
            var heights = new List<float>(49);
            float sea = Planet.Source.WaterLevel;
            for (int r = 1; r <= 3; r++)
            for (int a = 0; a < 16; a++)
            {
                double angle = a * Math.Tau / 16;
                heights.Add(Math.Max(sea, Planet.Map.Sample(Planet.Map.Elevation,
                    Mathx.WrapX(focus.X + Math.Cos(angle) * r * 350, Planet.Width), Mathx.Wrap(focus.Z + Math.Sin(angle) * r * 350, Planet.Height))));
            }
            heights.Add(Math.Max(sea, Grounds.Natural(focus.X, focus.Z)));
            heights.Sort();
            _valleyFloor = heights[heights.Count / 6];
        }
        Sky.SetValleyFog(_valleyFloor, Sky.Air);
        // Thinner than planet-surface's own: the opening view from the pod should read clearly.
        Sky.Environment.FogHeightDensity *= Data.Rules.Planet.ValleyFogScale;
    }

    /// <summary>How far past an edge of the map a thing goes before it wraps, m: a seam walked along doesn't flip it back and forth.</summary>
    const float WrapSlack = 8f;

    /// <summary>What takes a point more than <see cref="WrapSlack"/> past an edge of the map back onto it: whole maps, or nothing.</summary>
    public Vector3 WrapOf(Vector3 p)
    {
        float w = Planet.Terrain.Width, h = Planet.Terrain.Height;
        return new Vector3(p.X < -WrapSlack ? w : p.X >= w + WrapSlack ? -w : 0f, 0f, p.Z < -WrapSlack ? h : p.Z >= h + WrapSlack ? -h : 0f);
    }

    /// <summary>
    /// The map wraps per thing, never everything at once (ARCHITECTURE.md 2, "Frames": the frame is the map's own, fixed for
    /// good): each free body, hover bike, loose thing and device more than <see cref="WrapSlack"/> past an edge goes round alone, whatever
    /// else is near it, riders with what they ride. What streams and lives round the focus (the ground, the wildlife patch, the
    /// blood, the light's samples, the shots) follows the focus when it goes round, nothing rebuilt. Until the view draws each thing at its
    /// copy nearest the eye (T2.7), a thing just across the edge from you shows only once you cross.
    /// </summary>
    public void Wrap()
    {
        Vector3 focus = Focus();
        void Round(Body body, Vector3 by)
        {
            body.InParentPosition += by.ToNumerics();
            Host.BindingOf(body)?.Teleport();
            BodyWrapped?.Invoke(body, by);
        }
        foreach (Slice.Vehicles.HoverBike bike in Bikes.All) // before the bodies: a bike is none, and its rider's goes with it
        {
            Vector3 by = WrapOf(bike.Position);
            if (by == Vector3.Zero) continue;
            bike.Shift(by);
            foreach (Slice.Player.Sleeper s in Sleepers)
                if (s.Body.OnBike == bike) Round(s.Body.Body, by);
            Wraps++;
        }
        foreach (Body body in Physics.Bodies)
        {
            if (body.Frame != null) continue; // riders live in their ship's frame and go with it
            Vector3 by = WrapOf(body.InParentPosition.ToGodot());
            if (by == Vector3.Zero) continue;
            Round(body, by);
            Wraps++;
        }
        Loot.Wrap(WrapOf);
        foreach (Device d in Devices)
        {
            if (d.HeldBy != null) continue; // (with the structure it stands in)
            Vector3 by = WrapOf(d.At.Origin);
            if (by == Vector3.Zero) continue;
            d.At = d.At.Translated(by);
            Put(d);
        }
        Wildlife.Wrapped(); // each patch goes round with the first point it keeps
        Vector3 went = Focus() - focus;
        float w = Planet.Terrain.Width, h = Planet.Terrain.Height;
        if (MathF.Abs(went.X) < w * 0.5f && MathF.Abs(went.Z) < h * 0.5f) return;
        int dx = Mathf.RoundToInt(went.X / w), dz = Mathf.RoundToInt(went.Z / h);
        var shift = new Vector3(dx * w, 0f, dz * h);
        Streamer.Rekey(dx * Planet.Terrain.ChunksX, dz * Planet.Terrain.ChunksZ);
        Blood.Shift(shift);
        Light.Shift(shift);
        // The shots go with what they meet (T2.2 slice 3's rule). T2.7, which draws every thing at its copy nearest the eye, moves them
        // to the per-thing rule above, each at its own true place, with the ground, wildlife and places.
        Shots.Shift(shift.ToNumerics());
    }
}

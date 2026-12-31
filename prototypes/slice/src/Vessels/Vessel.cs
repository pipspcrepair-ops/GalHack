using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Surface;
using N = System.Numerics;
using HandlingStats = ShipHandling.Handling.HandlingStats;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// A building structure as one body in the zone (the physics sandbox's Ship, on a planet):
/// a vessel flown by the handling model, a pod that never flies, or a free wreck. One body, one
/// compound collider built per chunk, building's own mesher for its look, and a cabin world for
/// anyone aboard. Blocks change through <see cref="ApplyEdits"/>, which rebuilds only dirty chunks
/// and keeps mass, centre of mass, landing legs and the four numbers in step with the blocks.
/// </summary>
public sealed partial class Vessel
{
    /// <summary>The zone it is in (the planet's surface, or its orbit): set by <see cref="Attach"/>, so it changes only at a zone handover.</summary>
    public SurfaceZone Zone { get; private set; }

    /// <summary>
    /// Its structure's ID (ARCHITECTURE.md 4): opaque, carrying no location, and its cabin's key (<see cref="Slice.Worlds.WorldManager.CabinKeyOf"/>).
    /// It keeps it when it moves, crosses to another world or is built onto; a section severed off it is a structure of its own,
    /// with an ID of its own.
    /// </summary>
    public ulong Id { get; }
    public readonly Structure Structure;
    public readonly Body Body;
    public readonly StructureField Field;

    public StructureVessel Spec { get; private set; }
    public HandlingFlight Flight { get; private set; }
    public VesselController Controller => Body.Controller as VesselController;

    public BodyBinding Binding { get; private set; }
    public Node3D Node => Binding.Node;
    public StructureShapes HullShapes { get; private set; }
    /// <summary>Everything it draws: its look, its effects, its pods and lockers, its decorations and the marks on it. It hangs in the drawn world, apart from its body, which holds only its shapes and its cabin.</summary>
    public Drawn Drawn => Binding.Drawn;
    public StructureMesh View { get; private set; }
    public CabinWorld Cabin { get; private set; }
    public VesselFx Fx { get; private set; }

    /// <summary>Where damage lands on its blocks, and how they're repaired.</summary>
    public VesselDamage Hits { get; }

    /// <summary>Its shield bubbles as drawn (<see cref="Shields.ShellOf"/>).</summary>
    public System.Collections.Generic.Dictionary<GalHack.Items.Bridge.ShieldBubble, ShieldShell> Shells { get; } = new();

    /// <summary>The chair in use is gone: whoever sat in it gets up, while <see cref="Seat"/> still says where it was.</summary>
    public event Action SeatLost;

    /// <summary>
    /// The structure's one shared storage (shared/Items): every container on it adds room, every
    /// machine on it takes its inputs from it and puts its products back, and building on it can
    /// pay from it. <see cref="StorageGrid"/> is how it shows in the inventory view.
    /// </summary>
    public SharedStorage Storage { get; private set; }
    public ItemGrid StorageGrid { get; private set; }

    /// <summary>
    /// Its one cold store beside that (F36, owner, 23 Dec): every fridge on it adds to it, and each ages its food by its own cold. Sleepers
    /// and its replicators use it; no other machine does. <see cref="ColdGrid"/> is how it shows in the inventory view.
    /// </summary>
    public SharedStorage ColdStore { get; private set; }
    public ItemGrid ColdGrid { get; private set; }

    /// <summary>Its shared storage and its cold store matched to the containers and fridges it has now: the one way, whatever changed its blocks.</summary>
    internal void FitStores()
    {
        Containers.Fit(Structure, Storage);
        Containers.Fit(Structure, ColdStore, cold: true);
    }

    /// <summary>Its production machines (constructors), one per machine block, by cell.</summary>
    public readonly SortedDictionary<Int3, Constructor> Machines = new(CellOrder);

    /// <summary>Cells in order: by x, then y, then z.</summary>
    static readonly IComparer<Int3> CellOrder = Comparer<Int3>.Create((a, b) => (a.X, a.Y, a.Z).CompareTo((b.X, b.Y, b.Z)));

    /// <summary>
    /// A vessel being built holds where its core was set up (its build stand) until someone first
    /// flies it: edits wake nearby bodies, and this keeps it from dropping to the ground meanwhile.
    /// </summary>
    public N.Vector3? Stand;

    /// <summary>Holds a vessel on its stand (called every tick until it is first flown).</summary>
    public void HoldOnStand()
    {
        if (Stand is not N.Vector3 at || Controller is not VesselController c) return;
        if (c.Frozen && N.Vector3.DistanceSquared(Body.WorldPosition, at) < 1e-4f) return;
        Riding.Move(Body, null); // (the stand is in the world: whose it is there, it finds itself)
        c.PlaceLanded(Body, at, MathX.Heading(Body.InParentRotation));
        Binding.Teleport();
    }

    /// <summary>Settings the Core tab changes: power to its devices, its lights, auto-transmit (to Home: <see cref="Slice.Game.Game.Home"/>).</summary>
    public bool PowerOn = true, AutoTransmit;

    /// <summary>The blueprint it is half built from, or null: its own, never a piece's cut off it, and gone for good with its core.</summary>
    public Slice.Construction.HalfBuilt Build;

    /// <summary>Slower than this, m/s, what stands on the ground is at rest there, awake or not.</summary>
    const float Still = 0.1f;

    /// <summary>
    /// Half built, it stands on the ground as it grows: at rest there on its feet or its hull, wherever that is. Knocked, it comes down onto them a little lower than it was stood, and an edit
    /// wakes it, so neither its place nor its sleep is asked. Not in flight, not while it moves, and not leaning further than any craft is stood: the weather threw it there, and it lies as it
    /// is. On another structure it stands so while it is where it was last stood.
    /// </summary>
    public bool StandsAsBuilt
    {
        get
        {
            if (Build is not { Done: false } build || !Zone.HasGround) return false;
            if (Body.Frame != null || Controller is not VesselController c)
                return Zone.Planet.NearestCopy(Body.WorldPosition.ToGodot(), build.StoodAt).DistanceTo(build.StoodAt) < 0.01f;
            bool rests = c.Frozen || c.Settling || (c.Gear is { Attached: true } || Body.OnFloor) && Body.InParentVelocity.Length() < Still;
            return c.Parked && rests && MathX.Up(Body.WorldRotation).Y > MathF.Cos(Mathf.DegToRad(Zone.Data.Rules.Build.CraftGap.Turn + 0.5f));
        }
    }

    /// <summary>Half built, it stands on the ground on the lowest blocks it has so far, held as a landed one is.</summary>
    public void StandAsBuilt()
    {
        Settle();
        Build.StoodAt = Body.WorldPosition.ToGodot();
    }

    bool _lightsOn = true;

    /// <summary>
    /// Are the lights on? True while any light block is lit; setting it switches every light block on
    /// or off (a light's Off flag, so its glow and its real light follow), and a single light switched
    /// by hand (<see cref="ToggleLight"/>) moves it with them.
    /// </summary>
    public bool LightsOn
    {
        get => _lightsOn;
        set
        {
            _lightsOn = value;
            SetDecoLights(value);
            SwitchBlocks(t => t.IsLight, value);
        }
    }

    /// <summary>Switches every block of a kind with a switch of its own (lamps, turrets) on or off: its Off flag, which its glow, its light, its parts and its draw follow.</summary>
    public void SwitchBlocks(Func<BlockType, bool> which, bool on) => FlagBlocks(t => t.Switches && which(t), BlockFlags.Off, !on, t => t.IsLight);

    /// <summary>
    /// Sets or clears a flag on every block of the types picked (a lamp switched off, a mining laser in its other mode). Where every block
    /// changed is of a type <paramref name="looksOnly"/> says only looks different by it (nothing collides or weighs differently), only
    /// their chunks are redrawn, within the frame's budget.
    /// </summary>
    public void FlagBlocks(Func<BlockType, bool> which, BlockFlags flag, bool set, Func<BlockType, bool> looksOnly) =>
        FlagBlocks((_, t) => which(t), flag, set, looksOnly);

    /// <summary>Sets or clears a flag on the one block anchored at a cell (a cryopod's lid opened, the pod dead), as <see cref="FlagBlocks"/> does.</summary>
    public void FlagBlock(Int3 anchor, BlockFlags flag, bool set, Func<BlockType, bool> looksOnly) =>
        FlagBlocks((cell, _) => cell == anchor, flag, set, looksOnly);

    void FlagBlocks(Func<Int3, BlockType, bool> which, BlockFlags flag, bool set, Func<BlockType, bool> looksOnly)
    {
        bool changed = false, others = Structure.DirtyChunks.Count > 0, looks = true;
        foreach (var (cell, block) in Structure.Blocks().ToList())
        {
            Block b = block;
            BlockType t = Structure.TypeOf(b);
            if (!which(cell, t) || (b.Flags & flag) != 0 == set) continue;
            b.Flags ^= flag;
            Structure.Set(cell, b);
            changed = true;
            looks &= looksOnly(t);
        }
        if (!changed) return;
        if (others || !looks) ApplyEdits();
        else
        {
            View.Queue(Structure.DirtyChunks);
            Structure.DirtyChunks.Clear();
        }
    }

    /// <summary>Switches its core's artificial gravity (it also needs its draw met to work: <see cref="GravityHolds"/>).</summary>
    public void SetGravity(bool on)
    {
        Structure.GravityOn = on;
        if (Body.Core == null) return;
        Body.Core.On = GravityHolds;
        Cabin.SetGravity(Body.Core);
    }

    /// <summary>Is one of its systems switched on (the toolbar's toggles by name: "life-support", "fabricators", "shields")? The power model reads these.</summary>
    public bool SystemOn(string system) => !Structure.SystemsOff.Contains(system);

    public void SetSystem(string system, bool on)
    {
        if (on) Structure.SystemsOff.Remove(system);
        else Structure.SystemsOff.Add(system);
    }

    double _lifeAir;
    int _lifeVersion = -1;

    /// <summary>mÂ³ of sealed interior its Life Support units keep aired, all of them together wherever they stand.</summary>
    public double LifeSupportAir
    {
        get
        {
            if (_lifeVersion != Structure.Version) (_lifeAir, _lifeVersion) = (StructureStats.Compute(Structure).LifeSupportAir, Structure.Version);
            return _lifeAir;
        }
    }

    /// <summary>
    /// How much of its sealed rooms' air its life support keeps, 0 to 1, one level shared by every sealed room: its units' air over its
    /// sealed interior's volume, at most 1 (owner, 12 Dec: "The amount of life support needed depends on the interior volume of the
    /// ship. It doesn't care where life support blocks are place"). None when it is off, unpowered or has no unit.
    /// </summary>
    public double AirLevel
    {
        get
        {
            if (!Powered || !SystemOn(StructureBar.LifeSupport) || LifeSupportAir <= 0) return 0;
            int volume = Rooms.Sealed.Sum(r => r.Cells.Count);
            return volume == 0 ? 1 : Math.Min(1, LifeSupportAir / volume);
        }
    }

    /// <summary>Its life support keeps its sealed rooms' air full (<see cref="AirLevel"/> 1); short of that their air is thin, and with none they drift as they would unpowered.</summary>
    public bool LifeSupport => AirLevel >= 1;

    StructureBar _bar;

    /// <summary>Its toolbar in a command chair: the functions its blocks bring, their arrangement, its guns.</summary>
    public StructureBar Bar => _bar ??= new StructureBar(this);

    Turrets _turrets;
    /// <summary>Its turrets' own aim and fire.</summary>
    public Turrets Turrets => _turrets ??= new Turrets(this);

    /// <summary>Gives one light block (or, with no cell, every light block) new colour and animation settings; <paramref name="change"/> maps what a light has now to what it should have.</summary>
    public int StyleLights(Int3? cell, System.Func<LightSettings, LightSettings> change)
    {
        int n = 0;
        foreach (var (at, block) in Structure.Devices().ToList())
        {
            if (!Structure.TypeOf(block).IsLight || (cell != null && at != cell.Value)) continue;
            if (Structure.SetLight(at, change(Structure.LightAt(at)))) n++;
        }
        if (n > 0) ApplyEdits();
        return n;
    }

    /// <summary>E on a light block: switches that one light. False if the cell is not a light.</summary>
    public bool ToggleLight(Int3 cell)
    {
        if (!Structure.TryGet(cell, out Block b) || !Structure.TypeOf(b).IsLight) return false;
        Building.Toggle(Structure, cell);
        ApplyEdits();
        _lightsOn = Structure.Devices().Any(x => Structure.TypeOf(x.Item2).IsLight && !x.Item2.Off);
        return true;
    }

    /// <summary>A wreck: adrift in space, or lying on a planet with no core yet (fixed like a base, but nobody's base till claimed).</summary>
    public bool IsWreck => Body.Kind == BodyKind.Wreck || GroundWreck && Structure.Core == null;

    /// <summary>
    /// One of the Sleepers' core structures (the bunker among them): its core's claim is ours (no core, no claim), and it is not a wreck.
    /// (A vessel whose hull points ran out is a wreck by <c>PhysicsWorld.MakeWreck</c> yet keeps its core and so its claim: the four
    /// definitions of a wreck become "no core" in T4.3, which drops <see cref="IsWreck"/> here.)
    /// </summary>
    public bool IsPlayers => Structure.Claim.Ours && !IsWreck;
    /// <summary>A structure anchored in Base Mode: it never moves (shared physics' fixed body). One switched to Base Mode in flight is anchored only once it has come to rest.</summary>
    public bool IsBase => Body.Motion == GalHack.Physics.Motion.Fixed;
    public HandlingStats Stats => Flight?.Stats;
    public string Name => Structure.Name;

    /// <summary>The chair in use: where its sitter rests (structure frame, metres), or null if it has none.</summary>
    public N.Vector3? Seat { get; private set; }

    /// <summary>The seated eye in that chair (structure frame, metres), from the chair's data.</summary>
    public N.Vector3 Eye { get; private set; }

    /// <summary>The chair's console top, middle of its edge on the sitter's side (structure frame, metres): the cockpit screen stands there.</summary>
    public N.Vector3 ConsoleEdge { get; private set; }

    /// <summary>Where getting up from the chair in use puts you, in the order to try them (offsets from the seat, structure frame, m): see <see cref="StandSpotsOf"/>.</summary>
    public N.Vector3[] StandSpots { get; private set; } = Array.Empty<N.Vector3>();

    /// <summary>How far the seat stands above the floor its sitter's feet rest on, m (the figure's legs reach down to it).</summary>
    public float SeatDrop { get; private set; }

    /// <summary>How its sitter sits on the seat (<see cref="Sitting"/>): only drawn, so what newly stands round the seat counts once its worker has worked it out (<see cref="SitAt"/>).</summary>
    public Slice.Player.SitPose Sitter => _sits is { IsCompletedSuccessfully: true } ? _sitter = _sits.Result : _sitter;
    Slice.Player.SitPose _sitter;
    System.Threading.Tasks.Task<Slice.Player.SitPose> _sits;
    /// <summary>The seat and what stands round it, as its sitter was last worked out from.</summary>
    (BlockType Look, Aabb[] Beside) _sitsBy;

    string _legsKey = "";

    /// <param name="id">its generated ID (a wreck's, a hulk's) or the one it had (put back from its record); 0 for one made in play, which takes its world's next count</param>
    Vessel(SurfaceZone zone, Structure structure, Body body, ulong id)
    {
        Id = id != 0 ? id : zone.Game.Worlds.Made(zone);
        Zone = zone;
        Structure = structure;
        Body = body;
        Field = new StructureField(body, structure);
        Hits = new VesselDamage(this);
        body.DamageSink = Hits;
        if (body.Kind == BodyKind.Vessel && body.Motion != GalHack.Physics.Motion.Fixed)
        {
            Spec = new StructureVessel(structure, zone.Data.Handling);
            Flight = new HandlingFlight(Spec, zone.Data.Handling);
        }
        Storage = Containers.StoreOf(zone.Data.Items, structure, zone.Game?.ClockNow);
        StorageGrid = new ItemGrid(Storage, 8, 6, growable: true);
        ColdStore = Containers.ColdStoreOf(zone.Data.Items, structure, zone.Game?.ClockNow);
        ColdGrid = new ItemGrid(ColdStore, 8, 6, growable: true);
        Power = new StructurePower(zone.Data.Power, structure, Storage);
        Roles.PilotChanged += FollowPilot;
        ReadyChairs(structure);
        RefreshSeat();
        RefreshMachines();
    }

    /// <summary>A constructor for every machine block on it (BuildingBridge.MachinesOn), each working from its shared storage. Kept across edits.</summary>
    void RefreshMachines()
    {
        var present = new HashSet<Int3>();
        foreach (var (cell, def) in BuildingBridge.MachinesOn(Zone.Data.Items, Structure))
        {
            if (def.Kind != MachineKind.Constructor) continue;
            present.Add(cell);
            if (!Machines.ContainsKey(cell)) Machines[cell] = new Constructor(Zone.Data.Items, def, Storage, Zone.Settings.Rules) { SetDown = left => SetDownAt(cell, left) };
        }
        foreach (Int3 gone in Machines.Keys.Where(c => !present.Contains(c)).ToList())
        {
            Machines[gone].Clear(); // what its run held goes back to storage (nothing lost)
            Machines.Remove(gone);
        }
    }

    /// <summary>Things of its own no container of it has room for, set down in a bag at a cell of it, under its claim.</summary>
    internal void SetDownAt(Int3 cell, Bill left) => Zone.Loot.Spill(left, ToWorld(StructureBridge.CellCenter(Structure, cell)), Structure.Claim, null);

    bool _hasForecast;
    int _forecastVersion = -1;

    RoomReport _rooms;
    int _roomsVersion;
    TickJob<RoomReport> _roomsJob;

    /// <summary>How long after its structure changed its rooms are known again, ticks: a frame is time enough for the worker on the weakest machine.</summary>
    public const int RoomsLead = 1;

    /// <summary>Its rooms, force fields and door fields counted (building's flood fill): worked out when first asked for, then again after each change, a door's swing too (<see cref="TickRooms"/>).</summary>
    public RoomReport Rooms
    {
        get
        {
            if (_rooms == null) (_rooms, _roomsVersion) = (GalHack.Structures.Rooms.Detect(Structure), Structure.Openings);
            return _rooms;
        }
    }

    /// <summary>
    /// One tick of its rooms, once anyone has asked for them: changed, they are worked out afresh on a worker from the structure as it
    /// stands, and taken <see cref="RoomsLead"/> ticks on, whatever the machine.
    /// </summary>
    void TickRooms()
    {
        if (_rooms == null) return;
        if (_roomsJob != null && _roomsJob.Taken(Zone.Tick))
        {
            _rooms = _roomsJob.Task.Result;
            _roomsJob = null;
        }
        if (_roomsJob != null || Structure.Openings == _roomsVersion) return;
        _roomsVersion = Structure.Openings;
        var cells = new CellMap(Structure);
        _roomsJob = new(Crew.Later(() => GalHack.Structures.Rooms.Detect(cells)), Zone.Tick + RoomsLead, "a structure's rooms");
    }

    /// <summary>Its best comms block's reach (data: slice.json comms), with power to it; null with none.</summary>
    public Slice.Game.SliceRules.CommsReach Comms
    {
        get
        {
            if (_commsVersion != Structure.Version)
            {
                _commsVersion = Structure.Version;
                var reaches = Zone.Data.Rules.Comms;
                _comms = Structure.Working().Select(b => reaches.GetValueOrDefault(Structure.TypeOf(b.block).Id)).Where(r => r != null).MaxBy(r => (r.Rank, r.Metres));
            }
            return Powered ? _comms : null;
        }
    }

    Slice.Game.SliceRules.CommsReach _comms;
    int _commsVersion = -1;

    /// <summary>Whether a working weather forecast block is on it: one aboard, and power to it.</summary>
    public bool Forecasting
    {
        get
        {
            if (_forecastVersion != Structure.Version)
            {
                _forecastVersion = Structure.Version;
                _hasForecast = Structure.Working().Any(b => Structure.TypeOf(b.block).IsForecast);
            }
            return Powered && _hasForecast;
        }
    }

    /// <summary>Runs its machines that aren't broken for a tick at the share of power they get, when its fabricators are switched on (the time scale is the tests' marked speed-up): short of power they slow, without any they stop.</summary>
    public void TickMachines(double dt)
    {
        if (!Powered || !SystemOn(StructureBar.Fabricators)) return; // switched off, their jobs wait where they stand
        foreach (var (cell, c) in Machines)
            if (!Structure.Get(cell).Broken) c.Tick(dt * Power.Supply); // (broken, its jobs wait till it is repaired)
    }

    // ---- Spawning ---------------------------------------------------------------------------

    /// <summary>A structure as a vessel: one kinematic hull swept through the world, landed (asleep) or flying.</summary>
    /// <param name="drawLater">Its look is drawn over the next frames, within their budget (a big structure set down whole).</param>
    /// <param name="id">the ID it had, put back from its record; 0 for one made now</param>
    /// <param name="turned">The whole of how it is turned, where that is more than its heading (set down on a slope, or put back as it was).</param>
    public static Vessel Spawn(SurfaceZone zone, Structure s, N.Vector3 at, float heading, bool landed, bool drawLater = false, ulong id = 0, bool stood = false, N.Quaternion? turned = null, Readied ready = null)
    {
        if (!stood && ready == null) Building.Legal(s); // (one put back stands as it stood, and one readied was looked at then)
        MassProperties mass = MassOf(s);
        Body body = zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Vessel,
            Motion = GalHack.Physics.Motion.Kinematic,
            Label = s.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            Inertia = mass.Inertia,
            DragArea = s.Count > 0 ? StructureBridge.DragArea(s) : 1f,
            Shape = s.Count > 0 ? StructureBridge.ShapeOf(s) : new StuckShape(0.5f, 0.25f, 0.25f),
            Position = at,
            Rotation = MathX.Yaw(heading),
        });
        body.Core = new CoreGravity { On = s.GravityOn }; // 1 g on any world (design: core gravity)
        var vessel = new Vessel(zone, s, body, id);
        vessel._legsKey = vessel.LegsKey();
        body.Controller = vessel.NewController();

        var hull = new CharacterBody3D { Name = s.Name.Replace(" ", "") };
        zone.AddChild(hull);
        vessel.HullShapes = new StructureShapes(hull);
        vessel.Binding = zone.Host.Bind(body, new HullBinding(hull, vessel.HullShapes));
        vessel.Furnish(drawLater, ready);
        if (landed) vessel.Controller.PlaceLanded(body, at, heading);
        else vessel.Controller.Place(body, at, heading);
        body.InParentRotation = turned ?? body.InParentRotation;
        vessel.Binding.Teleport();
        vessel.Attach(zone);
        return vessel;
    }

    /// <summary>
    /// A structure in base mode set down on the ground: one fixed body (shared physics' base:
    /// nothing ever moves it, no gravity, wind or rescue), walked on in the zone's own world.
    /// </summary>
    public static Vessel SpawnBase(SurfaceZone zone, Structure s, N.Vector3 at, float heading, bool drawLater = false, ulong id = 0, bool stood = false, Readied ready = null)
    {
        if (!stood && ready == null) Building.Legal(s);
        s.Mode = CoreMode.Base;
        MassProperties mass = MassOf(s);
        Body body = zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Vessel,
            Motion = GalHack.Physics.Motion.Fixed,
            Label = s.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            Inertia = mass.Inertia,
            DragArea = 1f,
            Integrity = HullPoints(zone, mass.Mass), // a base's blocks are as tough as a ship's
            Shape = StructureBridge.ShapeOf(s),
            Position = at,
            Rotation = MathX.Yaw(heading),
        });
        body.Core = new CoreGravity { On = s.GravityOn }; // 1 g on any world (design: core gravity)
        var vessel = new Vessel(zone, s, body, id);
        var node = new StaticBody3D { Name = s.Name.Replace(" ", "") };
        zone.AddChild(node);
        vessel.HullShapes = new StructureShapes(node);
        vessel.Binding = zone.Host.Bind(body, new FixedBinding(node, vessel.HullShapes));
        vessel.Furnish(drawLater, ready);
        vessel.Binding.Teleport();
        vessel.Attach(zone);
        return vessel;
    }

    /// <summary>A section severed off another structure: a free rigid body with the parent's motion, in the space the parent stands in.</summary>
    static Vessel SpawnWreck(SurfaceZone zone, Structure s, Body body, ulong id = 0)
    {
        var wreck = new Vessel(zone, s, body, id); // a structure of its own: its world's next count, or the ID it was kept under
        var rigid = new RigidBody3D { Name = s.Name.Replace(" ", ""), CollisionLayer = Layers.Hull, CollisionMask = Layers.WreckMask };
        zone.SpaceIn(body.Frame).AddChild(rigid);
        wreck.HullShapes = new StructureShapes(rigid);
        wreck.Binding = zone.Host.Bind(body, new FreeBinding(rigid, body, wreck.HullShapes));
        wreck.Furnish();
        wreck.MeetWind();
        wreck.Binding.Teleport();
        wreck.Attach(zone);
        return wreck;
    }

    /// <summary>A loose piece put back where it was left, at rest: a free body the engine tumbles, as when it was cut off.</summary>
    static Vessel SpawnLoose(SurfaceZone zone, Structure s, N.Vector3 at, N.Quaternion rotation, ulong id)
    {
        MassProperties mass = MassOf(s);
        return SpawnWreck(zone, s, zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Wreck,
            Motion = GalHack.Physics.Motion.Free,
            Label = s.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            DragArea = StructureBridge.DragArea(s),
            Shape = StructureBridge.ShapeOf(s),
            Position = at,
            Rotation = rotation,
        }), id);
    }

    /// <summary>Hull points for this much structure, whatever it is: blocks are blocks on a ship, a base or a wreck.</summary>
    static float HullPoints(SurfaceZone zone, float massKg) => Impacts.Integrity(BodyKind.Vessel, massKg, zone.Physics.Rules.Integrity);

    static MassProperties MassOf(Structure s) =>
        s.Count > 0 ? StructureBridge.Mass(s) : new MassProperties(100f, N.Vector3.Zero);

    void Furnish(bool drawLater = false, Readied made = null)
    {
        List<ChunkColliders> colliders = made?.Colliders ?? StructureBridge.Colliders(Structure);
        // A loose body (a wreck, cut off and free) collides in every part, fittings too: a lamp cut off a wall must lie on the ground.
        List<ChunkColliders> hull = Body.Motion == GalHack.Physics.Motion.Free ? StructureBridge.Colliders(Structure, null, fittings: true) : colliders;
        if (drawLater) foreach (ChunkColliders c in Collides(hull)) _pendingShapes.Enqueue((HullShapes, c));
        else HullShapes.Apply(Collides(hull));
        Zone.Host.Draws(Body, new Drawn { Name = Structure.Name.Replace(" ", "") });
        View = new StructureMesh { Name = "View", PowerSource = () => ForceFields.PoweredFor(this), Holds = at => Turrets.Holding(at), ReadoutSource = () => Readouts, DisplaySource = Read, SkySource = () => Zone.Light?.Within(this), AirSource = AirShareAt, Fault = (what, e) => Zone.Fault($"{what}, {Name}", e) };
        Drawn.AddChild(View);
        if (made?.Rooms.Of != null) (_rooms, _roomsVersion) = made.Rooms; // (its first lamp asks for the air round it)
        View.Setup(Structure, drawLater, made?.Day);
        View.Fx.Airless = () => !Zone.HasAir; // its world's air, not its layer: a vacuum moon's too
        Fx = new VesselFx { Name = "Fx" };
        Drawn.AddChild(Fx);
        Fx.Setup(this);
        Cabin = CabinWorld.Create(Binding.Node.Name + "Cabin");
        Cabin.InWorld = () => GodotMath.WorldTransformOf(Body);
        Cabin.Told(() => OwnWorld.Of(Zone.SpaceIn(Body.Frame)), () => Binding.Collider);
        Zone.AddChild(Cabin);
        if (drawLater) foreach (ChunkColliders c in colliders) _pendingShapes.Enqueue((Cabin.Shapes, c));
        else Cabin.Shapes.Apply(colliders);
        if (Body.Core != null) Cabin.SetGravity(Body.Core);
        Structure.DirtyChunks.Clear();
        RefreshPods(Drawn);
        RefreshLockers(Drawn);
        foreach (DecoRecord d in Structure.Decos) _toStand.Enqueue(d);
    }

    /// <summary>Collision still to build, hull first then cabin (a structure set down whole builds it over a few ticks).</summary>
    readonly Queue<(StructureShapes shapes, ChunkColliders chunk)> _pendingShapes = new();

    /// <summary>The hull and the cabin whose chunks are all built and which are still to go into their spaces, one a tick: each is one compound, tens of ms for a big wreck's.</summary>
    int _toReturn;

    /// <summary>Collision still to build: its chunks, then the hull's compound and the cabin's.</summary>
    public int PendingShapes => PendingChunks > 0 ? PendingChunks + 2 : _toReturn;
    /// <summary>Of it, the chunks alone.</summary>
    public int PendingChunks => _pendingShapes.Count;

    /// <summary>
    /// Builds up to <paramref name="most"/> chunks of the collision still to build (its world's tick's: <see cref="SurfaceZone.BuildShapes"/>).
    /// The hull stays out of its space till its last chunk is in (<see cref="StructureShapes.Hold"/>): its compound is built once, on a call of its own after that, and the cabin's on the next.
    /// </summary>
    public void BuildPendingShapes(int most)
    {
        if (PendingShapes == 0) return;
        if (_pendingShapes.Count > 0)
        {
            HullShapes.Hold();
            Cabin.Shapes.Hold();
            _toReturn = 2;
            for (int built = 0; built < most && _pendingShapes.TryDequeue(out var next); built++) next.shapes.Apply(new[] { next.chunk });
            if (most < int.MaxValue) return;
        }
        if (_toReturn == 2) HullShapes.Return();
        if (_toReturn == 1 || most == int.MaxValue) Cabin.Shapes.Return();
        _toReturn = most == int.MaxValue ? 0 : _toReturn - 1;
        if (_toReturn == 0)
        {
            float reach = 2f * Body.Shape.Radius; // (its origin may be at one end of it)
            Zone.TurnedSolid(new Rect2(Body.WorldPosition.X - reach, Body.WorldPosition.Z - reach, 2f * reach, 2f * reach));
        }
    }

    /// <summary>Its registrations with the world it is in (<see cref="Attach"/>), undone by their Detach when it moves on or is freed.</summary>
    public Attachment Attached { get; private set; }

    /// <summary>It went round the map, by this much: what is bound to where it goes goes with it.</summary>
    public event Action<Vector3> Wrapped;

    /// <summary>
    /// Joins a world (ARCHITECTURE.md 5): its stuck field, the weather's forces and its events (that world's lightning strikes it),
    /// the world's list of structures, and its wrap round the map. Its body and node are the handover's to carry.
    /// </summary>
    public Attachment Attach(SurfaceZone world)
    {
        Zone = world;
        var a = Attached = new Attachment();
        world.Physics.StuckFields.Add(Field);
        a.OnDetach(() => world.Physics.StuckFields.Remove(Field));
        PhysicsSandbox.Bridges.WeatherBridge bridge = world.Weather.Bridge;
        bridge.Track(Body);
        a.OnDetach(() => bridge.Untrack(Body));
        world.Weather.Happened += Hits.OnWeather;
        a.OnDetach(() => world.Weather.Happened -= Hits.OnWeather);
        world.BodyWrapped += OnWrapped;
        a.OnDetach(() => world.BodyWrapped -= OnWrapped);
        world.Track(this);
        a.OnDetach(() => world.Untrack(this));
        a.OnDetach(() => { if (_roomsJob != null) (_roomsJob, _roomsVersion) = (null, -1); }); // (due by its ticks: asked again in the world it goes to)
        return a;
    }

    /// <summary>Out of every structure it is in, into the zone's world, its node with it: where it is in the world and how it goes there are kept.</summary>
    public void LeaveAll()
    {
        Riding.Move(Body, null);
        Binding.Teleport();
    }

    void OnWrapped(Body body, Vector3 by)
    {
        if (body == Body) Wrapped?.Invoke(by);
    }

    // ---- Edits ------------------------------------------------------------------------------

    /// <summary>
    /// After blocks changed: rebuild the dirty chunks' colliders (hull and cabin) and meshes,
    /// refresh mass and centre of mass, rebuild the landing legs if they changed, and tell the
    /// world, so anything near is woken and checked for being stuck inside the new blocks. A door that swung is no
    /// edit: its own collision is switched and whoever is by it told, and that is all.
    /// </summary>
    public void ApplyEdits()
    {
        foreach (var (anchor, door) in StructureBridge.Swing(Structure, HullShapes, Cabin.Shapes)) Zone.Physics.NotifyChanged(RegionOf(anchor, door));
        if (Structure.DirtyChunks.Count == 0) return;
        if (Structure.Core == null) Build = null;
        // An edit wakes everything near it, the craft it is on too, and a half-built one would drop from under its finished legs' height and slide
        // off its place: still where it was stood, it is stood there again, whoever or whatever changed it.
        bool stands = StandsAsBuilt;
        FitStores();
        BuildPendingShapes(int.MaxValue); // never an older chunk's collision over a newer one
        var dirty = Structure.DirtyChunks.ToList();
        Structure.DirtyChunks.Clear();
        DropDecos();
        SettleDecos(dirty);
        List<ChunkColliders> colliders = StructureBridge.Colliders(Structure, dirty);
        HullShapes.Apply(Collides(Body.Motion == GalHack.Physics.Motion.Free ? StructureBridge.Colliders(Structure, dirty, fittings: true) : colliders));
        Cabin.Shapes.Apply(colliders);
        View.Rebuild(dirty);

        if (Structure.Count > 0)
        {
            Weigh();
            Body.Shape = StructureBridge.ShapeOf(Structure);
            Body.DragArea = StructureBridge.DragArea(Structure);
            // Hull points follow what was built (a vessel starts as one core), and don't shrink as it's shot away.
            Body.Integrity = MathF.Max(Body.Integrity, HullPoints(Zone, Body.Mass - Units.Kilograms((float)Structure.CarriedMass))); // (what it holds is no hull)
            if (Binding is FreeBinding) MeetWind();
        }
        RefreshSeat();
        RefreshLegs();
        RefreshMachines();
        RefreshPods(Drawn);
        RefreshLockers(Drawn);
        Fx.Setup(this);
        Zone.Physics.NotifyChanged(RegionOf(dirty));
        if (stands) StandAsBuilt();
    }

    /// <summary>What it held as it was last weighed: its shared storage, its cold store and its lockers, by how often each has changed.</summary>
    (int Store, int Cold, int Holds) _weighed = (-1, -1, -1);

    (int Store, int Cold, int Holds) Holding
    {
        get
        {
            int holds = 0;
            foreach (Int3 at in _holds)
                if (Structure.RecordAt(at).Held is LockerHold hold) holds = HashCode.Combine(holds, at, hold.Storage.Version);
            return (Storage.Version, ColdStore.Version, holds);
        }
    }

    /// <summary>
    /// Once a tick of its world: things put in its shared storage, a locker or a fridge or taken out since the last change what it weighs
    /// (DESIGN.md 13: its mass is its blocks, devices, cargo and docked craft), and so what it lifts and how it flies.
    /// </summary>
    public void TickWeight()
    {
        if (_weighed == Holding) return;
        if (Structure.Count == 0) return;
        Weigh();
    }

    /// <summary>Its mass and inertia, of its blocks and what it holds now.</summary>
    void Weigh()
    {
        _weighed = Holding;
        Structure.CargoMass = Storage.MassKg / 1000;
        Structure.HeldMass.Clear();
        foreach (Int3 at in _holds)
            if (Structure.RecordAt(at).Held is LockerHold { Storage.MassKg: > 0 } hold) Structure.HeldMass[at] = hold.Storage.MassKg / 1000;
        foreach (StoragePart p in ColdStore.Parts)
            if (p.MassKg > 0) Structure.HeldMass[new Int3(p.At.X, p.At.Y, p.At.Z)] = p.MassKg / 1000;
        MassProperties mass = StructureBridge.Mass(Structure);
        Body.Mass = mass.Mass;
        Body.CenterOfMass = mass.CenterOfMass;
        Body.Inertia = mass.Inertia;
        HullShapes.Weigh(Body.Mass, Body.CenterOfMass.ToGodot());
    }

    /// <summary>
    /// A landed vessel stands on what is under it as it is now (<see cref="Underfoot"/>: the ground, or the bridge it is on; <see cref="Standing"/>: on its legs, or its hull),
    /// so one being built stands there as it grows, instead of hanging where its finished legs will one day reach. With nothing under it (space) it holds where it is.
    /// </summary>
    public void Settle()
    {
        if (Controller is not VesselController c || IsBase || Structure.Count == 0) return;
        N.Vector3 at = Body.WorldPosition;
        var stands = new Standing(Structure, Spec?.Legs, Zone.Data.Rules.Build.CraftGap);
        N.Quaternion turned = c.Turned(Body) ?? MathX.Level(Body.WorldRotation); // (as its feet stood, or level, whichever way it leaned)
        if (MathX.Up(turned).Y < MathF.Cos(stands.MostTurn) - 1e-3f) turned = MathX.Level(turned); // (further than any craft is stood: the weather threw it there)
        float y = stands.Height(Underfoot.Under(Zone, at.ToGodot(), at.X, at.Z, stands.Reach, stands.Pad), new Basis(turned.ToGodot()), at.X, at.Z);
        if (float.IsNegativeInfinity(y) || c.Frozen && MathF.Abs(y - at.Y) < 0.01f) return;
        Riding.Move(Body, null); // (the ground is the world's: whose it is there, it finds itself)
        c.PlaceLanded(Body, at with { Y = y }, MathX.Heading(turned));
        Body.InParentRotation = turned;
        Binding.Teleport();
    }

    /// <summary>
    /// Landing legs and hover plates belong to the vessel's controller: when they change (a leg
    /// built on, or the core's mode switched), it gets a new one, standing where it stood if parked.
    /// </summary>
    void RefreshLegs()
    {
        if (Spec == null || Controller == null) return; // (a wreck has none, whatever breaks off it: the engine moves it)
        string key = LegsKey();
        if (key == _legsKey) return;
        _legsKey = key;
        VesselController old = Controller;
        Body.Controller = NewController();
        if (old.Frozen)
        {
            N.Quaternion rotation = Body.InParentRotation;
            Controller.PlaceLanded(Body, Body.InParentPosition, MathX.Heading(rotation));
            Body.InParentRotation = rotation;
            if (old.Gear?.Attached == true) Controller.LegsLost(Zone.Physics, Body);
        }
        else Controller.CarryOn(old); // in flight, or knocked awake where it stood, it carries on as it was: speed, attitude and spin
    }

    /// <summary>The body rules for its legs and hover plates as built now; the plates push along the command chair's down.</summary>
    VesselController NewController()
    {
        var c = new VesselController(Flight, Spec.HoverPoints, Spec.Legs) { Held = _held };
        if (c.Hover != null) c.Hover.Down = ChairDown();
        return c;
    }

    /// <summary>The command chair's down in the structure's frame (its first chair, as the seat is), or the structure's own down.</summary>
    N.Vector3 ChairDown()
    {
        foreach (var (_, b) in Structure.Devices())
            if (IsChair(Structure.TypeOf(b))) return N.Vector3.Normalize(Orientations.Matrix(b.Rot).Apply(-N.Vector3.UnitY));
        return -N.Vector3.UnitY;
    }

    void SitAt(Int3 anchor, in Block chair)
    {
        Seat = SitPoint(Structure, anchor, chair);
        BlockType type = Structure.TypeOf(chair);
        Part desk = DeviceDetail.Desk(Structure.LookOf(chair));
        // No console of its own: the chair's front edge at the seat's height.
        // (A console may slope up to its top: the edge is where its top starts, not its box's corner.)
        N.Vector3 edge = desk == null ? type.Seat with { Z = -0.5f }
            : new(0.5f * (desk.Min.X + desk.Max.X), desk.Max.Y, desk.Polygons.SelectMany(p => p.Points).Where(p => p.Y > desk.Max.Y - 1e-4f).Max(p => p.Z));
        ConsoleEdge = Structure.PointOf(anchor, chair, edge) * Structure.Grid.CellSize;
        StandSpots = StandSpotsOf(Structure, anchor, chair);
        Seating bare = SeatingOf(Structure.LookOf(chair), Slice.Player.CharacterModel.Sitter, Structure.Grid.CellSize).Value;
        SeatDrop = bare.Drop;
        Eye = Seat.Value + Orientations.Matrix(chair.Rot).Apply(bare.Eye);
        // What stands round the seat moves only its arms and tail: worked out again when that changes, on a worker.
        var by = (Look: Structure.LookOf(chair), Beside: Beside(Structure, anchor, chair, bare.Sit, bare.Drop).ToArray());
        if (by.Look == _sitsBy.Look && by.Beside.SequenceEqual(_sitsBy.Beside)) return;
        if (by.Look != _sitsBy.Look) _sitter = bare.Pose;
        else _sitter = Sitter;
        _sitsBy = by;
        Slice.Player.Sitter who = Slice.Player.CharacterModel.Sitter;
        _sits = by.Beside.Length == 0 ? System.Threading.Tasks.Task.FromResult(bare.Pose) : System.Threading.Tasks.Task.Run(() => Rested(bare, who.Again(), by.Beside).Pose);
    }

    /// <summary>
    /// Where a person getting up from a chair can stand, best first, as offsets from its seat in the
    /// structure's frame (m): the middle of the cell straight behind the chair, whichever way it is
    /// turned (it faces -z in its own frame, so behind is +z); then the places on that line nearer
    /// the chair, down to the floor inside its own box past its backrest (for a hull with machinery
    /// close behind the chair); then the cell at each side of it, and last the one in front.
    /// Directions along the vertical (a chair on its back) are left out.
    /// </summary>
    public static N.Vector3[] StandSpotsOf(Structure s, Int3 anchor, in Block chair)
    {
        N.Vector3 seat = SitOf(s, chair), from = s.PointOf(anchor, chair, seat);
        var turn = Orientations.Matrix(chair.Rot);
        var spots = new List<N.Vector3>(80);
        foreach (N.Vector3 face in new[] { N.Vector3.UnitZ, N.Vector3.UnitX, -N.Vector3.UnitX, -N.Vector3.UnitZ })
        {
            // The middle of that face of the chair's box, taken at the seat's own height and across, then half a cell on.
            N.Vector3 edge = seat * (N.Vector3.One - N.Vector3.Abs(face)) + face * 0.5f;
            N.Vector3 o = (s.PointOf(anchor, chair, edge) + turn.Apply(face) * 0.5f - from) * s.Grid.CellSize, level = new(o.X, 0f, o.Z);
            float out_ = level.Length();
            if (out_ < 0.1f) continue;
            spots.Add(level + N.Vector3.UnitY * 0.05f);
            if (face == N.Vector3.UnitZ)
                for (float near = out_ - StandStep; near > StandNear; near -= StandStep) spots.Add(level / out_ * near + N.Vector3.UnitY * 0.05f);
        }
        return spots.ToArray();
    }

    /// <summary>How far apart the places behind a chair are tried, and how near its seat they end, m.</summary>
    const float StandStep = 0.03f, StandNear = 0.6f;

    static readonly float[] StandHeights = { 0.3f, 0.6f, 0.9f, 1.2f, 1.45f, 1.7f };
    /// <summary>Where a standing body is felt for, at each height: its middle and eight ways round its skin (a capsule's, as it collides).</summary>
    static readonly N.Vector3[] StandRing = StandHeights.SelectMany(h =>
    {
        const float R = Slice.Player.Survivor.Radius, Top = Slice.Player.Survivor.Height - R;
        float past = h - Math.Clamp(h, R, Top), r = MathF.Sqrt(R * R - past * past);
        return Enumerable.Range(0, 8).Select(i => new N.Vector3(r * MathF.Cos(i * MathF.PI / 4f), h, r * MathF.Sin(i * MathF.PI / 4f))).Prepend(new N.Vector3(0f, h, 0f));
    }).ToArray();

    /// <summary>True if a person fits standing there (structure frame, m, at the feet): nothing solid, by its real shape, from the knee to the head, in the middle and all round at the body's own width.</summary>
    public static bool CanStandAt(Structure s, N.Vector3 feet)
    {
        foreach (N.Vector3 of in StandRing)
            if (s.SolidAt((feet + of) / s.Grid.CellSize)) return false;
        return true;
    }

    /// <summary>Where a sleeper's hips rest in a chair, in its -0.5..0.5 box: on its seat, the seated body and its pack against the backrest.</summary>
    static N.Vector3 SitOf(Structure s, in Block chair) => Sitting(s, chair).Sit;

    /// <summary>
    /// How a body sits in a seat, by the seat's look (the sleeper unless <paramref name="who"/> is given): where its hips go in the
    /// seat's -0.5..0.5 box (against the backrest, see <see cref="BlockType.SitPoint"/>), how far the seat stands over the floor
    /// under the feet, m, how the body sits on its pan (<see cref="Slice.Player.Sitter.SitOn"/>), and whether it fits: nothing of it, so
    /// seated, passes into any part of the seat (<see cref="Slice.Player.Sitter.Refusal"/>), its dress folded onto the seat's own parts. A body that doesn't fit a seat never sits in it.
    /// Worked out once a look and body (<see cref="SeatingOf"/>), and where it stands in a structure, with what stands round it too
    /// (a desk drawn up to it: the forearms rest on its top, the dress folds onto it).
    /// </summary>
    public static (N.Vector3 Sit, float Drop, Slice.Player.SitPose Pose, bool Fits) Sitting(Structure s, in Block seat, Slice.Player.Sitter who = null, Int3? at = null)
    {
        who ??= Slice.Player.CharacterModel.Sitter;
        Seating bare = SeatingOf(s.LookOf(seat), who, s.Grid.CellSize).Value;
        if (at is not Int3 anchor) return (bare.Sit, bare.Drop, bare.Pose, bare.Fits);
        var (pose, fits) = Rested(bare, who, Beside(s, anchor, seat, bare.Sit, bare.Drop).ToArray());
        return (bare.Sit, bare.Drop, pose, fits);
    }

    /// <summary>A seat's answer for a body with nothing round it (<see cref="Sitting"/>): its own parts and the body's eye too, in the body's frame but the eye from its hips, m.</summary>
    sealed record Seating(N.Vector3 Sit, float Drop, Slice.Player.SitPose Pose, bool Fits, Aabb[] Own, N.Vector3 Eye);

    /// <summary>Worked out once a look and body, by whoever asks first; whoever asks meanwhile waits for it.</summary>
    static Lazy<Seating> SeatingOf(BlockType look, Slice.Player.Sitter who, float cell) => _seating.GetOrAdd((look, who), _ => new(() => Seated(look, who.Again(), cell)));
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(BlockType, Slice.Player.Sitter), Lazy<Seating>> _seating = new();

    /// <summary>Every chair's seating for the sleeper, asked for on a worker with the first structure made: the first chair set down waits for none of it.</summary>
    static void ReadyChairs(Structure s)
    {
        if (!_chairsReady.Add(s.Catalogue)) return;
        Slice.Player.Sitter who = Slice.Player.CharacterModel.Sitter;
        foreach (BlockType type in s.Catalogue.Types)
            if (type != null && IsChair(type))
                foreach (BlockType look in (type.Styles ?? new[] { type }).SelectMany(t => t.Forms ?? new[] { t }))
                {
                    Lazy<Seating> seating = SeatingOf(look, who, s.Grid.CellSize);
                    System.Threading.Tasks.Task.Run(() => seating.Value);
                }
    }
    static readonly HashSet<Catalogue> _chairsReady = new();

    /// <summary>The pose with the forearms and the dress on the seat's own parts and what stands round it, and whether the body fits so.</summary>
    static (Slice.Player.SitPose Pose, bool Fits) Rested(Seating seat, Slice.Player.Sitter who, IEnumerable<Aabb> beside)
    {
        Aabb[] parts = seat.Own.Concat(beside).ToArray();
        Slice.Player.SitPose pose = who.Rested(seat.Drop, seat.Pose with { Seat = parts }, parts);
        who.Pose(seat.Drop, pose);
        return (pose, who.Fits(parts));
    }

    static Seating Seated(BlockType look, Slice.Player.Sitter who, float cell)
    {
        N.Vector3 seatAt = look.Seat, size = look.Size.ToVector3() * cell, sit = seatAt;
        float drop = 0f;
        var pose = new Slice.Player.SitPose(0.09f, 0f);
        Aabb[] own = null;
        // Its pan: the parts whose top is the seat's.
        var pan = look.Parts.Where(p => MathF.Abs((p.Max.Y - seatAt.Y) * size.Y) < 0.01f).ToList();
        float front = pan.Min(p => p.Min.Z);
        // Back against what is behind it as high as it sits, or as far forward as brings the back of its knees past the pan's front
        // edge (a deep seat: one forward slide, the larger need; PLANNING, 14 Dec), and how it sits on its pan there: once more, settled.
        for (int pass = 0; pass < 2; pass++)
        {
            float rise = pose.Rise;
            sit = look.SitPoint(p => who.Behind((p.Min.X - seatAt.X) * size.X, (p.Max.X - seatAt.X) * size.X, (p.Min.Y - seatAt.Y) * size.Y, (p.Max.Y - seatAt.Y) * size.Y, rise));
            sit.Z = MathF.Min(sit.Z, front + who.Knees / size.Z);
            // (Never so far forward that the pelvis leaves the pan: owner, 14 Dec, "he not even sitting on the seat anymore".)
            sit.Z = MathF.Max(sit.Z, front + who.Perch / size.Z);
            drop = FloorUnder(look, sit, cell);
            // The seat's parts in the figure's frame (feet on the floor under the hips, -z ahead as the seat's).
            Aabb Box(Part p) => new(((p.Min - sit) * size + N.Vector3.UnitY * drop).ToGodot(), ((p.Max - p.Min) * size).ToGodot());
            own = look.Solids.Select(Box).ToArray();
            pose = who.SitOn(drop, pan.Select(Box).ToList(), own);
        }
        var seating = new Seating(sit, drop, pose, false, own, default);
        (pose, bool fits) = Rested(seating, who, Array.Empty<Aabb>());
        // The eye is the sitter's own as it sits there: at its face (the chair's old eye point is in the drawn chest, SeatedTest).
        return seating with { Pose = pose, Fits = fits, Eye = (who.Eye + Vector3.Down * drop).ToNumerics() };
    }

    /// <summary>The parts of the blocks next to a seat above its floor, as boxes in its sitter's frame (feet at the origin, -z ahead), m.</summary>
    static IEnumerable<Aabb> Beside(Structure s, Int3 anchor, Block seat, N.Vector3 sit, float drop)
    {
        float cell = s.Grid.CellSize;
        Basis turn = VesselRoles.BasisOf(s, anchor);
        Transform3D frame = new Transform3D(turn, (s.PointOf(anchor, seat, sit) * cell).ToGodot() - turn.Y * drop).AffineInverse();
        var near = new HashSet<Int3>();
        foreach (Int3 c in s.CellsOf(anchor, seat))
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (s.TryGetBlock(new Int3(c.X + dx, c.Y + dy, c.Z + dz), out Int3 a, out _) && a != anchor) near.Add(a);
        foreach (Int3 a in near)
        {
            Block b = s.Get(a);
            BlockType look = s.LookOf(b);
            foreach (Part p in look.Solids)
            {
                Vector3 lo = Vector3.Inf, hi = -Vector3.Inf;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 v = frame * (s.PointOf(a, b, new N.Vector3((k & 1) == 0 ? p.Min.X : p.Max.X, (k & 2) == 0 ? p.Min.Y : p.Max.Y, (k & 4) == 0 ? p.Min.Z : p.Max.Z)) * cell).ToGodot();
                    lo = lo.Min(v);
                    hi = hi.Max(v);
                }
                if (hi.Y > FloorTop) yield return new Aabb(lo, hi - lo); // (not the floor its feet stand on: SeatedTest checks them on it)
            }
        }
    }
    const float FloorTop = 0.01f;

    /// <summary>Whether a body fits a seat (<see cref="Sitting"/>): whatever picks a seat for someone asks, and takes another or stands if not.</summary>
    public static bool Fits(Structure s, in Block seat, Slice.Player.Sitter who, Int3? at = null) => Sitting(s, seat, who, at).Fits;

    /// <summary>Where a sleeper's hips rest in a chair, structure frame, m (<see cref="SitOf"/>).</summary>
    public static N.Vector3 SitPoint(Structure s, Int3 anchor, in Block chair) => s.PointOf(anchor, chair, SitOf(s, chair)) * s.Grid.CellSize;

    /// <summary>Where a seated person's feet come down, m ahead of the seat point: past the seat's front edge, short of a console.</summary>
    const float FeetAhead = 0.4f;

    /// <summary>
    /// How far a chair's seat stands above what its sitter's feet rest on, m: the highest of its own
    /// parts under the feet and below the seat (a cockpit's floor), or the bottom of its box (an open
    /// chair stands on the block under it). The chair faces -z in its own frame.
    /// </summary>
    static float FloorUnder(BlockType t, N.Vector3 seat, float cell)
    {
        N.Vector3 size = t.Size.ToVector3() * cell;
        float z = seat.Z - FeetAhead / size.Z, floor = -0.5f;
        foreach (Part p in t.Parts)
            if (!p.ClosedOnly && p.Max.Y < seat.Y - 0.02f && p.Min.X <= seat.X && p.Max.X >= seat.X && p.Min.Z <= z && p.Max.Z >= z)
                floor = MathF.Max(floor, p.Max.Y);
        return (seat.Y - floor) * size.Y;
    }

    string LegsKey() => Spec == null ? "" : string.Join(";", Spec.Legs.Select(l => l.Hip.ToString())) + "|" + string.Join(";", Spec.HoverPoints);

    /// <summary>The chair in use stands there no longer (destroyed, or cut away with its piece).</summary>
    public bool ChairGone => _chair is not Int3 c || !ChairAt(c);

    bool ChairAt(Int3 cell) => Structure.TryGetBlock(cell, out _, out Block b) && IsChair(Structure.TypeOf(b));

    /// <summary>
    /// Its chairs as built now. Whoever sat in one that is gone (destroyed, or cut away with its piece) gets up where it was, never moved to
    /// another. One of ours whose pilot lost their chair with nobody else seated to fly it, or a ship left with no chair at all, powers its
    /// core off as the console's switch does (owner, 30 Nov and 4 Dec): it falls, or in space slows to a stop.
    /// </summary>
    void RefreshSeat()
    {
        bool had = Seat != null, pilotLost = Roles.PilotSeat is Int3 seat && !ChairAt(seat);
        if (_chair is Int3 taken && !ChairAt(taken))
        {
            SeatLost?.Invoke();
            _chair = null;
        }
        if (IsPlayers)
            foreach (string who in Roles.Seated.Where(s => !ChairAt(s.Value)).Select(s => s.Key).ToList()) Roles.Stood(who);
        if ((_chair ?? Chairs.Cast<Int3?>().FirstOrDefault()) is Int3 at && Structure.TryGetBlock(at, out Int3 anchor, out Block chair)) SitAt(anchor, chair);
        else (Seat, _sitsBy) = (null, default);
        if (IsPlayers && (pilotLost && Roles.Pilot == null || had && Seat == null && Flight != null)) PowerOn = false;
    }

    /// <summary>The world-space box around some of the structure's chunks.</summary>
    public Region RegionOf(IEnumerable<Int3> chunks) => RegionOf(chunks, 16);

    /// <summary>The world-space box around one of its blocks.</summary>
    Region RegionOf(Int3 anchor, Block b) => RegionOf(Structure.CellsOf(anchor, b), 1);

    /// <summary>The world-space box around cubes of its cells, <paramref name="side"/> cells a side, each by its place among such cubes.</summary>
    Region RegionOf(IEnumerable<Int3> cubes, int side)
    {
        float cell = Structure.Grid.CellSize, size = side * cell;
        N.Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Int3 c in cubes)
            for (int i = 0; i < 8; i++)
            {
                var corner = new N.Vector3(c.X + (i & 1), c.Y + ((i >> 1) & 1), c.Z + ((i >> 2) & 1)) * size - new N.Vector3(cell * 0.5f);
                N.Vector3 w = Body.WorldPoint(corner);
                min = N.Vector3.Min(min, w);
                max = N.Vector3.Max(max, w);
            }
        return new Region(min, max);
    }

    /// <summary>
    /// The pieces that broke off it given a body in a tick, the largest first. Each is a hull, a cabin and a look of its own, 1.5 ms: a freighter that struck the ground
    /// lost fifteen at once, which was the most of that tick. The blow has a tick to itself, the hull rebuilt without them the next, and then they go: all that a blow is
    /// ever likely to break off is away in a tenth of a second.
    /// </summary>
    public const int PartedATick = 3;

    /// <summary>Pieces cut out of it that have no body yet, in the order they go, and how it went as each broke off, in what holds it (<see cref="GalHack.Physics.Body.Frame"/>).</summary>
    readonly Queue<(Structure Piece, GalHack.Physics.Body In, N.Vector3 Going, N.Vector3 Turning)> _parting = new();

    /// <summary>How many of them its own shapes have been rebuilt without: one given a body before would stand in them.</summary>
    int _loose;

    /// <summary>Some of what broke off it has no body yet.</summary>
    public bool Parting => _parting.Count > 0;

    /// <summary>Sections just split off it break away in the next ticks (<see cref="Part"/>), drawn as part of it till the last has gone, so that none is missed between.</summary>
    public void BreakOff(IEnumerable<Structure> pieces)
    {
        foreach (Structure piece in pieces) _parting.Enqueue((piece, Body.Frame, Body.InParentVelocity, Body.InParentAngularVelocity));
        View.Held = Parting;
    }

    /// <summary>What was changed as they broke off is rebuilt, if nobody has done it yet, and so many of the sections still to break away go: none that this tick alone cut out of its shapes, unless all are to.</summary>
    public void Part(int most)
    {
        if (!Parting) return;
        if (most < int.MaxValue) most = Math.Min(most, _loose);
        ApplyEdits();
        for (; most > 0 && _parting.TryDequeue(out var next); most--)
            Sever(next.Piece, next.In == Body.Frame ? (next.Going, next.Turning) : null, Id == WarmUpId ? WarmUpId - (ulong)Zone.Vessels.Count : 0);
        _loose = _parting.Count;
        View.Held = Parting;
    }

    /// <summary>Makes a body for a section just split off this structure: mass and momentum move with the blocks, and its containers' contents with them.</summary>
    /// <param name="going">How it goes and turns, if not as this structure does now: it broke off some ticks ago, and this may have been stopped since.</param>
    /// <param name="id">The piece's own, for one that must take none of its world's count (0: its world's next).</param>
    public Vessel Sever(Structure piece, (N.Vector3 Going, N.Vector3 Turning)? going = null, ulong id = 0)
    {
        FitStores();
        piece.CargoMass = Containers.MassKg(piece) / 1000;
        MassProperties remaining = Structure.DirtyChunks.Count > 0 ? MassOf(Structure) : new MassProperties(Body.Mass, Body.CenterOfMass); // (weighed since it was cut out)
        MassProperties mass = StructureBridge.Mass(piece);
        Body wreckBody = Zone.Physics.Sever(Body, remaining.Mass, remaining.CenterOfMass, new BodySpec
        {
            Label = piece.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            DragArea = StructureBridge.DragArea(piece),
            Shape = StructureBridge.ShapeOf(piece),
        });
        if (going is var (way, turning)) (wreckBody.InParentVelocity, wreckBody.InParentAngularVelocity) = (way, turning);
        piece.DirtyChunks.Clear();
        Vessel wreck = SpawnWreck(Zone, piece, wreckBody, id);
        wreck._under = _under; // (the land it goes on over: read anew by each of ten pieces, a big wreck's crash far from everybody took 25 ms more the tick after)
        MoveDecos(wreck);
        return wreck;
    }

    /// <summary>
    /// No hull points left: the vessel loses power and becomes a free wreck the engine tumbles.
    /// Its shapes, mesh and cabin (with anyone in it) move to a rigid body; nothing is rebuilt.
    /// </summary>
    public void BecomeWreck()
    {
        Build = null;
        if (Binding is not HullBinding hull) return;
        var rigid = new RigidBody3D { Name = hull.Hull.Name + "Wreck", CollisionLayer = Layers.Hull, CollisionMask = Layers.WreckMask };
        SwapBody(new FreeBinding(rigid, Body, HullShapes));
        HullShapes.Apply(Collides(StructureBridge.Colliders(Structure, null, fittings: true))); // free now: its fittings collide too
        MeetWind();
        Binding.Teleport();
    }

    /// <summary>
    /// The one way its body changes for another (its mode switched, a wreck made): the new node takes its place in the world, its
    /// shapes and its cabin (with anyone in it), and the old one goes. Nothing is rebuilt, and what it draws isn't touched.
    /// </summary>
    void SwapBody(BodyBinding to)
    {
        CollisionObject3D from = Binding.Collider, onto = to.Collider;
        Zone.SpaceIn(Body.Frame).AddChild(onto);
        onto.GlobalTransform = from.GlobalTransform;
        HullShapes.MoveTo(onto);
        Binding = Zone.Host.Rebind(Body, to);
        from.GetParent().RemoveChild(from);
        from.QueueFree();
    }

    // ---- Helpers ----------------------------------------------------------------------------

    /// <summary>How far a structure-frame point is from the nearest solid block, m, looking no farther than <paramref name="max"/>.</summary>
    public float DistanceFromHull(N.Vector3 local, float max) => DistanceFromHull(local, max, out _);

    /// <summary>The same, and the nearest point of its hull (its own frame; <paramref name="local"/> itself when nothing is within <paramref name="max"/>).</summary>
    public float DistanceFromHull(N.Vector3 local, float max, out N.Vector3 nearest)
    {
        float cell = Structure.Grid.CellSize, best = max;
        var half = new N.Vector3(cell * 0.5f);
        nearest = local;
        Int3 c = StructureBridge.CellAt(Structure, local);
        int r = (int)System.MathF.Ceiling(max / cell);
        for (int z = -r; z <= r; z++)
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    var p = new Int3(c.X + x, c.Y + y, c.Z + z);
                    if (!Structure.TryGet(p, out Block b) || !Structure.IsSolid(b)) continue;
                    N.Vector3 centre = StructureBridge.CellCenter(Structure, p), on = N.Vector3.Clamp(local, centre - half, centre + half);
                    float d = N.Vector3.Distance(local, on);
                    if (d >= best) continue;
                    best = d;
                    nearest = on;
                }
        return best;
    }

    /// <summary>
    /// Height above the ground under the vessel, m: the gear's probe where it has terrain
    /// collision to hit, otherwise the planet's own ground height there (the probe only sees
    /// collision, which streams in around whoever is in focus).
    /// </summary>
    public float AboveGround
    {
        get
        {
            Vector3 p = Body.WorldPosition.ToGodot();
            float natural = p.Y - Zone.Grounds.Natural(p.X, p.Z);
            float probe = Controller?.GroundDistance ?? float.PositiveInfinity;
            return float.IsFinite(probe) ? MathF.Min(probe, natural) : natural;
        }
    }

    /// <summary>The structure's frame in the world, interpolated for drawing.</summary>
    public Transform3D DrawTransform => Drawn.GetGlobalTransformInterpolated();

    /// <summary>The structure's stats now (mass, power, CPU, storage), building's own numbers.</summary>
    public StructureStats StructureStats => StructureStats.Compute(Structure);

    /// <summary>A structure-local point in the world.</summary>
    public Vector3 ToWorld(N.Vector3 local) => Body.WorldPoint(local).ToGodot();
}

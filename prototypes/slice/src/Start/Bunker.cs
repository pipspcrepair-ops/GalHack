using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Start;

/// <summary>
/// Where every game starts: a small cryopod chamber buried at the start site, where the sleeper slept through the collapse, a
/// century or two ago, sealed in ever since. Theirs is the only pod that worked; the other sleepers died in theirs. A stairwell, its
/// top end fallen open to the sky, climbs from the chamber's door to the surface. Each pod has its numbered locker on the side walls
/// (the working pod's holds the starting kit; the others stay sealed until their sleepers wake, which on a co-op world a joining
/// player's will). It is the Sleepers' base, its core live and its life support on, built of ordinary blocks: build onto it, make
/// it part of your first base, or take it apart for materials (each block refunds its bill).
///
/// The world sites it as it sites any place, by its family's rule (sleeper_bunker, siting buried: <see cref="PoiSiting"/>), and
/// carves its rooms out of the ground as its stamp; the game sets its structure down there (<see cref="SetDown"/>) and furnishes it.
/// </summary>
public sealed class Bunker : ILookTargets
{
    const int RoomX = BuriedPlan.RoomX, RoomZ = BuriedPlan.RoomZ, RoomTop = BuriedPlan.RoomTop;
    const float Cell = BuriedPlan.Cell, Floor = BuriedPlan.Floor, WellMid = BuriedPlan.WellMid, WellOuter = BuriedPlan.WellOuter;

    /// <summary>The world's site for it (its family's, sleeper_bunker), and the plan its siting rule made there.</summary>
    public PoiSite Site { get; private set; }
    BuriedPlan Plan => Site.Buried;

    /// <summary>Its structure: the Sleepers' base.</summary>
    public Vessel Ruin { get; private set; }
    public int Steps => Plan.Steps;
    public float Heading => Plan.Heading;
    public N.Vector3 Origin => Plan.Origin;

    public Vector3 RoomCentre => At(new Vector3(0f, Floor, 0f));
    /// <summary>
    /// Where a sleeper stands in a cryopod (feet on the middle of its base, as GreySheetTest stands the body in it), facing out, and
    /// just outside it in the room.
    /// </summary>
    internal Vector3 PodStand(float x) => At(new Vector3(x, Floor + GalHack.Structures.Looks.CryopodFloor, BuriedPlan.PodZ * Cell));
    internal Vector3 PodFront(float x) => At(new Vector3(x, Floor, BuriedPlan.PodZ * Cell - 1.2f));
    public Vector3 Door => At(new Vector3(WellMid, Floor, -RoomZ * Cell));
    /// <summary>The top step, and the ground a few metres beyond it (outside).</summary>
    public Vector3 StairTop => At(new Vector3(WellMid, Floor + Steps * Cell, StepZ(Steps) - Floor));
    public Vector3 Outside => Plan.Exit.ToGodot();
    /// <summary>The walk from a cryopod to the open air, waypoint by waypoint (and back in, reversed).</summary>
    public IReadOnlyList<Vector3> WayOut(CryoPod from)
    {
        var w = new List<Vector3> { from.Front, At(new Vector3(0f, Floor, -1.2f)), Door, At(new Vector3(WellMid, Floor, StepZ(0))) };
        for (int k = 4; k < Steps; k += 4) w.Add(At(new Vector3(WellMid, Floor + k * Cell, StepZ(k) - Floor)));
        w.Add(StairTop);
        w.Add(Outside);
        return w;
    }

    /// <summary>Whether a point (at any height) is over the bunker's chamber or stairwell, or within a margin of them.</summary>
    public bool Over(Vector3 p, float margin) => Plan.Over(p.ToNumerics(), margin);

    /// <summary>Whether a point (at any height) is on the bunker's block of ground or within a margin of it (<see cref="BuriedPlan.OnMound"/>).</summary>
    public bool OnMound(Vector3 p, float margin) => Plan.OnMound(p.ToNumerics(), margin);

    /// <summary>
    /// The bunker's footprint as a flat rectangle (chamber and stairwell together): its middle, the direction of its own X, and its
    /// half sizes along X and Z.
    /// </summary>
    public (Vector3 Centre, Vector3 Along, float HalfX, float HalfZ) Footprint()
    {
        float z0 = StepZ(Steps) - 0.5f, z1 = RoomZ * Cell + Floor, hx = RoomX * Cell + Floor; // the stairwell is narrower than the room
        Vector3 mid = At(new Vector3(0f, 0f, (z0 + z1) * 0.5f));
        return (mid, At(new Vector3(1f, 0f, (z0 + z1) * 0.5f)) - mid, hx, (z1 - z0) * 0.5f);
    }

    /// <summary>Whether a point of a world is down in the bunker: in the bunker's own world, in its chamber or its stairwell, below the ground's surface.</summary>
    public bool Inside(Vector3 p, SurfaceZone zone)
    {
        if (zone != Ruin.Zone) return false;
        N.Vector3 l = MathX.Unrotate(MathX.Yaw(Heading), p.ToNumerics() - Origin);
        bool room = MathF.Abs(l.X) <= RoomX * Cell + Floor && MathF.Abs(l.Z) <= RoomZ * Cell + Floor && l.Y > -0.5f && l.Y < RoomTop * Cell + Floor;
        bool stairs = MathF.Abs(l.X - WellMid) <= WellOuter && l.Z < -RoomZ * Cell && l.Z > StepZ(Steps) - 0.5f && l.Y > -0.5f
                      && p.Y < zone.Grounds.Natural(p.X, p.Z) - 0.8f;
        return room || stairs;
    }

    /// <summary>The place the stairs face, in view 300 to 1,200 m off, and the point on it they look at.</summary>
    public PoiSite Poi => Plan.Facing;
    public Vector3? Landmark => Plan.Landmark is N.Vector3 l ? l.ToGodot() : null;

    /// <summary>The four pods by slot, and their lockers by the same slot (a joining sleeper's pod and locker come alive together).</summary>
    public readonly List<CryoPod> Pods = new();
    public readonly List<BunkerLocker> Lockers = new();

    /// <summary>The order sleepers take the pods, by slot: the one numbered 3 on its glass first (the start's), then 2, 4 and 1.</summary>
    static readonly int[] WakeOrder = { 2, 1, 3, 0 };

    /// <summary>The next pod no sleeper has woken in, by <see cref="WakeOrder"/>. Past four sleepers it fails loudly: co-op is four (owner decision 4).</summary>
    public CryoPod NextPod() => WakeOrder.Select(i => Pods[i]).FirstOrDefault(p => p.Sleeper == null)
        ?? throw new InvalidOperationException("a fifth sleeper: the bunker has four cryopods, one for each sleeper (owner decision 4)");

    /// <summary>The locker whose container this is, or null.</summary>
    public BunkerLocker LockerHolding(Slice.Items.Lootable loot) => loot == null ? null : Lockers.FirstOrDefault(l => l.Loot == loot);

    /// <summary>A sealed locker a look meets within reach: a ball round its door's middle.</summary>
    bool ILookTargets.Along(uint layers, Vector3 eye, Vector3 dir, float reach, out LookTarget hit)
    {
        hit = default;
        if ((layers & Layers.Usable) == 0) return false;
        foreach (BunkerLocker l in Lockers)
        {
            if (!l.Sealed) continue;
            Vector3 c = At(l.Front);
            float along = (c - eye).Dot(dir);
            if (along < 0f || along >= reach || (eye + dir * along - c).Length() > 0.75f) continue;
            hit = new LookTarget(along, -dir, l);
            reach = along;
        }
        return hit.Thing != null;
    }

    /// <summary>The z of a step's middle (step 0 is the landing at the door).</summary>
    static float StepZ(int k) => BuriedPlan.StepZ(k);

    /// <summary>A point in the bunker's own frame (metres; x starboard, y up from the floor block's centre, -z out of the door) in the world.</summary>
    public Vector3 At(Vector3 local) => Plan.At(local.ToNumerics()).ToGodot();

    /// <summary>A point on the ground beyond the way out: this far on from it, and to starboard.</summary>
    public Vector3 Ahead(float metres, float side = 0f) => At(new Vector3(side, Floor + Steps * Cell, StepZ(Steps) - 4f - metres));

    /// <summary>The directions from the way out a person can walk 60 m (its site's: <see cref="BuriedPlan.Ways"/>).</summary>
    public IReadOnlyList<Vector3> Ways { get; private set; } = Array.Empty<Vector3>();

    /// <summary>The place the way out looks at is still in view from it.</summary>
    public bool SeesPoi(SurfaceZone zone) => Landmark is Vector3 l && PoiSiting.LineOfSight((x, z) => zone.Grounds.Natural(x, z), (Outside + Vector3.Up * 1.6f).ToNumerics(), l.ToNumerics());

    /// <summary>What of the planet's (places, ruins, wrecks, roads, rail, power, town, city, ore tells) stands on or by this bunker: in its clear circle.</summary>
    public IEnumerable<string> Crowding(SurfaceZone zone)
    {
        var (x, z) = Site.Center;
        return zone.Planet.Occupants(x, z, Site.Stamp.Clear, besides: Site);
    }

    /// <summary>The middle of each of its floor's cells (the room's, the stairwell's: a step's lower tread), in the world.</summary>
    public IEnumerable<Vector3> Floors() => Plan.Floors().Select(f => f.ToGodot());

    // ---- Setting it down -------------------------------------------------------------------------

    /// <summary>
    /// Sets the bunker's structure down at its world's site (its rooms carved out of the ground with the world): the Sleepers' base,
    /// its core live and its life support on, furnished with its pods and lockers. Throws if the blueprint is bad.
    /// </summary>
    public static Bunker SetDown(SurfaceZone zone, PoiSite site)
    {
        var bunker = new Bunker { Site = site };
        BuriedPlan plan = site.Buried;
        Structure s = GalHack.Structures.Blueprint.Load(plan.Blueprint, zone.Data.Catalogue, out List<string> errors);
        if (errors.Count > 0 || s == null) throw new InvalidOperationException("the bunker's blueprint: " + string.Join("; ", errors));
        s.DirtyChunks.Clear();
        bunker.Ruin = Vessel.SpawnBase(zone, s, plan.Origin, plan.Heading);
        bunker.Ruin.Power.ChargeMJ = bunker.Ruin.Power.CapacityMJ; // its core live: charged
        bunker.Ways = plan.Ways.Select(w => w.ToGodot()).ToList();
        bunker.Furnish(zone);
        zone.Query.Add(bunker);
        // Its fittings cast the sun's shadow only as far as the decorations' rule (it lies underground: 150 casters in every split).
        GalHack.Deco.Engine.DecoShadows.TrackAll(bunker.Ruin.Node);
        return bunker;
    }

    // ---- The chamber's insides: cryopods and light --------------------------------------------

    void Furnish(SurfaceZone zone)
    {
        Node3D at = Ruin.Node;
        // Its four cryopod blocks along the back wall, numbered 1 to 4 from port; the sleeper's is the third.
        int[] pods = BuriedPlan.Pods;
        for (int slot = 0; slot < pods.Length; slot++)
        {
            var cell = new Int3(pods[slot], 1, BuriedPlan.PodZ);
            if (!Ruin.Structure.TryGet(cell, out Block b) || !Ruin.Structure.TypeOf(b).IsCryopod)
                throw new InvalidOperationException($"the bunker's blueprint has no cryopod at {cell}");
            var pod = new CryoPod { Name = $"Cryopod {slot + 1}", Slot = slot, X = pods[slot] * Cell, Cell = cell, Bunker = this, World = zone };
            at.AddChild(pod);
            pod.Position = new Vector3(pods[slot] * Cell, Floor, BuriedPlan.PodZ * Cell); // its block's bottom middle
            Pods.Add(pod);
            zone.Pods.Add(pod);
        }
        // Their lockers flank the room, two against each side wall; each is tied to its pod by slot.
        for (int slot = 0; slot < pods.Length; slot++)
        {
            bool port = slot < 2;
            var locker = new BunkerLocker { Name = $"Locker {slot + 1}", Slot = slot, Port = port };
            at.AddChild(locker);
            float side = port ? -1f : 1f, z = slot % 2 == 0 ? -0.75f : 0.25f;
            float wall = RoomX * Cell - Floor; // the inner face of the side wall
            locker.Position = new Vector3(side * (wall - BunkerLocker.Depth / 2f - 0.01f), Floor + 0.01f, z);
            locker.RotationDegrees = new Vector3(0f, port ? -90f : 90f, 0f);
            float front = wall - BunkerLocker.Depth - 0.04f;
            locker.Front = new Vector3(side * front, Floor + 1f, z);
            locker.Stand = new Vector3(side * (front - 1f), Floor, z);
            Lockers.Add(locker);
        }
        // Each locker stays sealed until its pod's sleeper wakes (CryoPod.Wake).
        // Long sealed: dust lying on the floor in drifts, and motes hanging in the lamplight.
        var dustNoise = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 11 } };
        var dust = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.52f, 0.47f, 0.40f, 0.55f), AlbedoTexture = dustNoise, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1f, Uv1Scale = new Vector3(2f, 2f, 1f),
        };
        foreach (var (x, z, w, d) in new[] { (-1.6f, -0.6f, 3.2f, 2.2f), (1.9f, 0.6f, 2.2f, 1.6f), (0f, -2.0f, 1.6f, 0.6f), (-2.6f, 1.6f, 1.4f, 1.0f) })
            at.AddChild(new MeshInstance3D { Name = "Dust", Mesh = new PlaneMesh { Size = new Vector2(w, d) }, Position = new Vector3(x, 0.268f, z), MaterialOverride = dust, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        at.AddChild(new CpuParticles3D
        {
            Name = "Motes", Position = new Vector3(0f, 1.6f, 0f), Amount = 60, Lifetime = 12f, Preprocess = 12f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(3f, 1.3f, 2f),
            Gravity = new Vector3(0f, -0.01f, 0f), InitialVelocityMin = 0.01f, InitialVelocityMax = 0.04f, Spread = 180f,
            Mesh = new QuadMesh { Size = new Vector2(0.012f, 0.012f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.85f, 0.75f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled } },
        });
        // Dim emergency light: red at the door, the working pod's cold glow, a lamp over the locker.
        at.AddChild(new OmniLight3D { Name = "Emergency", Position = new Vector3(0f, 2.6f, -2f), LightColor = new Color(1f, 0.25f, 0.18f), LightEnergy = 1.2f, OmniRange = 7f, ShadowEnabled = true });
        at.AddChild(new OmniLight3D { Name = "Lamp", Position = new Vector3(-2.2f, 2.8f, 0f), LightColor = new Color(1f, 0.9f, 0.75f), LightEnergy = 0.9f, OmniRange = 6f });
        at.AddChild(new OmniLight3D { Name = "Stairs", Position = new Vector3(0f, 2.2f, StepZ(Math.Max(1, Steps / 2))), LightColor = new Color(1f, 0.6f, 0.3f), LightEnergy = 0.7f, OmniRange = 6f });
    }
}


/// <summary>
/// A cryopod in the bunker: one of its structure's cryopod blocks (the start's pod made a block, F8), drawn and collided by the block,
/// its glass lid shut across its front until it slides round behind its port flank (the block open). Each is the wake point of its
/// own sleeper (owner decision 4): one a sleeper has woken in works (clear glass, the cold blue status lamp and light, its number on
/// the glass; its lid opens with F) and its locker answers; the others are dead (the block in its other mode: frosted glass, a dull
/// red lamp), their sleepers slumped inside, until a sleeper wakes in them. What it adds to the block is its sleeper's: the light, the
/// number and the slumped figure.
/// </summary>
public partial class CryoPod : Node3D
{
    /// <summary>Its ID, what a sleeper's respawn choices hold (set by the game as the bunker is made).</summary>
    public PodId Id;

    /// <summary>The world holding it (its one World field), the bunker it stands in, and where across the room it stands, m (its cell's).</summary>
    public SurfaceZone World;
    public Bunker Bunker;
    public float X;

    /// <summary>Its block's anchor in the bunker's structure.</summary>
    public Int3 Cell;

    /// <summary>The sleeper it is the wake point of, or null: a dead pod.</summary>
    public Sleeper Sleeper { get; private set; }
    public bool Alive => Sleeper != null;

    /// <summary>Its place in the row (0 to 3): the number on its glass less one, and its locker's slot.</summary>
    public int Slot;

    /// <summary>Its block on the bunker's structure: the cryopod as it stands, open or shut (its lid), working or dead (its mode).</summary>
    public Block Block => Bunker.Ruin.Structure.TryGet(Cell, out Block b) ? b : default;

    /// <summary>Its lid is open (its block's, the one record of it).</summary>
    public bool Open => Block.Open;

    /// <summary>Where a sleeper stands in it (feet, on its base), facing out, where they wake and wake again; and just outside it in the room.</summary>
    public Vector3 Stand => Bunker.PodStand(X);
    public Vector3 Front => Bunker.PodFront(X);
    public BunkerLocker Locker => Bunker.Lockers[Slot];
    /// <summary>Its locker's door (the middle of it) and where to stand to open it.</summary>
    public Vector3 LockerDoor => Bunker.At(Locker.Front);
    public Vector3 LockerStand => Bunker.At(Locker.Stand);

    /// <summary>
    /// Takes a body of this shape into its stand now, if it can: with no sleeper in it or just in front of it (<see cref="Busy"/>), the
    /// loose things lying in it are set out at its front (<see cref="SetOut"/>), and then the body's own capsule, standing on its base,
    /// must overlap nothing (the world's physics, with no room to spare). A pod is built for a body to stand in, so a body wakes
    /// standing there; only a fixed thing in its stand (a block, a body) makes it refuse, as a seat refuses a body it can't hold, and
    /// the open ground's search for room (<see cref="Placement.Spot"/>) never stands in for it.
    /// </summary>
    public bool Take(IEnumerable<Sleeper> sleepers, GalHack.Physics.StuckShape shape)
    {
        if (Busy(sleepers)) return false;
        SetOut();
        return Clear(Stand, shape);
    }

    /// <summary>
    /// Its stand is for its sleeper: every bag lying in its box (a death bag, things set down) is set out at its front through the
    /// item placement path (<see cref="Slice.Items.Lootables.SetDown"/>), never left to keep its sleeper out.
    /// </summary>
    public void SetOut()
    {
        foreach (Slice.Items.Lootable l in World.Loot.All.Where(l => l.Kind == Slice.Items.LootKind.Bag && Holds(l)).ToList())
            World.Loot.SetDown(l, Front);
    }

    /// <summary>A bag lies in its box: its middle, or its edge at any side.</summary>
    bool Holds(Slice.Items.Lootable l)
    {
        Vector3 mid = l.Position + l.Up * (Slice.Items.Lootables.BagHeight / 2f);
        const float r = Slice.Items.Lootables.BagRadius;
        return In(mid) || In(mid + new Vector3(r, 0f, 0f)) || In(mid - new Vector3(r, 0f, 0f)) || In(mid + new Vector3(0f, 0f, r)) || In(mid - new Vector3(0f, 0f, r));
    }

    /// <summary>A point lies inside its block's box (the cells it fills on the bunker's structure).</summary>
    public bool In(Vector3 p)
    {
        Vessel v = Bunker.Ruin;
        return v.Structure.TryGetBlock(StructureBridge.CellAt(v.Structure, v.Body.ToLocal(p.ToNumerics())), out Int3 anchor, out _) && anchor == Cell;
    }

    /// <summary>A body of this shape with its feet here overlaps nothing it collides with (its capsule a centimetre off what it stands on).</summary>
    public bool Clear(Vector3 feet, GalHack.Physics.StuckShape shape) =>
        !World.Query.Touches(new CapsuleShape3D { Radius = shape.Radius, Height = shape.Height },
            new Transform3D(Basis.Identity, feet + Vector3.Up * (shape.Height / 2f + 0.01f)), GalHack.Physics.Engine.Mask.Stand);

    /// <summary>A sleeper is in it or just in front of it (a pod takes one waking sleeper at a time).</summary>
    public bool Busy(IEnumerable<Sleeper> sleepers) =>
        sleepers.Any(s => !s.Suit.Dead && s.Body.Zone == World && (s.Body.WorldFeet.DistanceTo(Stand) < 0.6f || s.Body.WorldFeet.DistanceTo(Front) < 0.6f));

    /// <summary>Its slot's marks (<see cref="CountedMarks"/>), drawn on the pane of the screen in its roof's front band; lit while it works, dark dead.</summary>
    public Node3D Marks { get; private set; }
    readonly StandardMaterial3D _ink = new() { Roughness = 0.6f };
    readonly List<Node> _look = new();

    /// <summary>
    /// A sleeper wakes in it for the first time: it comes alive for them, and its locker answers, holding <paramref name="locker"/>
    /// (their kit, the Sleepers' claim, labelled with them).
    /// </summary>
    public void Wake(Sleeper sleeper, Slice.Items.Lootable locker)
    {
        Sleeper = sleeper;
        Locker.Unseal(locker);
        if (IsNodeReady()) Look();
    }

    public override void _Ready()
    {
        // Its slot's marks, flat on the pane of its marks' screen to starboard of the status lamp's (owner, 12 Dec: "Screens are set into
        // a face"), a millimetre on it so they never fight it (pod local: the sheet turned round, +z to the back wall, y up from the
        // block's bottom; its starboard is +x).
        Marks = CountedMarks.Build(Slot + 1, 0.045f, 0.001f, _ink);
        Marks.Position = new Vector3(0.5f - GalHack.Structures.Looks.CryopodMarks, GalHack.Structures.Looks.CryopodBand,
            GalHack.Structures.DeviceDetail.PaneDepth - GalHack.Structures.Looks.CryopodFace);
        AddChild(Marks);
        Look();
    }

    /// <summary>
    /// How it looks, alive or dead: its block's mode (the glass clear or frosted, the status lamp blue or red), its marks lit and its
    /// cold light, or its marks dark and a slumped sleeper in a dead one.
    /// </summary>
    void Look()
    {
        foreach (Node n in _look) n.QueueFree();
        _look.Clear();
        Bunker.Ruin.FlagBlock(Cell, BlockFlags.Alt, !Alive, t => t.IsCryopod); // looks only: both glasses are the one lid
        _ink.AlbedoColor = Alive ? new Color("cfefff") : new Color("4a5262"); // dead: dull, unlit, still read on the band
        _ink.EmissionEnabled = Alive;
        _ink.Emission = new Color("cfefff");
        _ink.EmissionEnergyMultiplier = 1.5f;
        if (Alive) _look.Add(new OmniLight3D { Name = "Glow", Position = new Vector3(0f, 1.885f, -0.1f), LightColor = new Color(0.45f, 0.8f, 1f), LightEnergy = 1.4f, OmniRange = 3.5f });
        else
        {
            // Its sleeper, slumped against the back (the sleeper's own figure, in grey), on the pod's base.
            Node3D sleeper = Slice.Player.CharacterModel.Build();
            sleeper.Name = "Sleeper";
            sleeper.Position = new Vector3(0f, GalHack.Structures.Looks.CryopodFloor, 0.1f);
            sleeper.Rotation = new Vector3(0.12f, Mathf.Pi, 0.08f);
            sleeper.Scale = Vector3.One * 0.95f;
            Grey(sleeper);
            _look.Add(sleeper);
        }
        foreach (Node n in _look) AddChild(n);
    }

    /// <summary>Opens the lid: it slides round behind the port flank, and the way out is clear at once.</summary>
    public void OpenLid() => Lid(true);

    /// <summary>Its lid, open (slid round behind the port flank) or shut across its front: its block's Open flag, its collider with it.</summary>
    void Lid(bool open) => Bunker.Ruin.FlagBlock(Cell, BlockFlags.Open, open, _ => false);

    /// <summary>A dead sleeper: every part grey and on the main render layer (the sleeper's own figure is hidden in first person).</summary>
    static void Grey(Node n)
    {
        if (n is GeometryInstance3D g)
        {
            g.Layers = 1;
            g.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.34f, 0.38f), Roughness = 0.9f };
        }
        foreach (Node c in n.GetChildren()) Grey(c);
    }
}

/// <summary>
/// A pod's locker: a tall, narrow steel locker on the chamber's side wall, its door with vents
/// near the top and a handle, its number stencilled on the door and a small lamp saying whether
/// it is sealed (red) or open to you (green). It is tied to its pod by <see cref="Slot"/>: a
/// locker stays sealed until its sleeper wakes, so on a co-op world a joining player's pod and
/// locker come alive together. Local -z faces the room; every part stands clear of the next.
/// </summary>
public partial class BunkerLocker : Node3D
{
    public const float Width = 0.5f, Height = 1.9f, Depth = 0.42f;

    public int Slot;
    public bool Port;
    /// <summary>Where its door's middle is (chamber local), and where to stand to open it.</summary>
    public Vector3 Front, Stand;

    public bool Sealed => Loot == null;
    public Slice.Items.Lootable Loot { get; private set; }
    public int Number => Slot + 1;

    /// <summary>Its slot's marks (<see cref="CountedMarks"/>) on its door.</summary>
    public Node3D Marks { get; private set; }
    Node3D _hinge;
    MeshInstance3D _lamp;
    float _swing, _target;

    static StandardMaterial3D Lamp(Color c) => new() { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 1.8f };

    public override void _Ready()
    {
        var steel = new StandardMaterial3D { AlbedoColor = new Color("5f666d"), Roughness = 0.55f, Metallic = 0.6f };
        var door = new StandardMaterial3D { AlbedoColor = new Color("737b83"), Roughness = 0.5f, Metallic = 0.55f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color("15181c"), Roughness = 0.8f };
        AddChild(Box(new Vector3(Width, Height, Depth), new Vector3(0f, Height / 2f, 0f), steel));
        const float doorW = Width - 0.04f, doorH = Height - 0.06f, doorT = 0.02f;
        float face = -Depth / 2f - 0.004f - doorT; // the door's front, 4 mm of shadow gap off the body
        _hinge = new Node3D { Name = "Door", Position = new Vector3(-doorW / 2f, 0f, -Depth / 2f - 0.004f) };
        AddChild(_hinge);
        void OnDoor(MeshInstance3D part) => _hinge.AddChild(part);
        OnDoor(Box(new Vector3(doorW, doorH, doorT), new Vector3(doorW / 2f, Height / 2f, -doorT / 2f), door));
        // Vents near the top: dark slats standing a few millimetres proud of the door.
        for (int i = 0; i < 5; i++)
            OnDoor(Box(new Vector3(doorW * 0.56f, 0.012f, 0.006f), new Vector3(doorW / 2f, Height - 0.2f - i * 0.032f, -doorT - 0.005f), dark));
        // The handle, and the small lamp above it.
        OnDoor(Box(new Vector3(0.03f, 0.16f, 0.03f), new Vector3(doorW - 0.07f, Height * 0.5f, -doorT - 0.016f), dark));
        _lamp = Box(new Vector3(0.05f, 0.025f, 0.008f), new Vector3(doorW - 0.07f, Height * 0.5f + 0.13f, -doorT - 0.006f), Lamp(Sealed ? new Color("c1121f") : new Color("38b000")));
        OnDoor(_lamp);
        // Its slot's marks on the door, 3 mm proud of it, its backs on the door's face, under the vents.
        Marks = CountedMarks.Build(Number, 0.07f, 0.003f, new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.88f, 0.8f), Roughness = 0.7f });
        Marks.Position = new Vector3(doorW / 2f, Height * 0.72f, -doorT);
        _hinge.AddChild(Marks);
        var body = new StaticBody3D { Name = "Body", CollisionLayer = Layers.Props, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, Height, Depth + 0.06f) }, Position = new Vector3(0f, Height / 2f, -0.03f) });
        AddChild(body);
    }

    /// <summary>Its sleeper woke: the locker answers now, holding this container.</summary>
    public void Unseal(Slice.Items.Lootable loot)
    {
        Loot = loot;
        if (_lamp != null) _lamp.MaterialOverride = Lamp(new Color("38b000"));
    }

    /// <summary>The door swings open (it stays open once it has been).</summary>
    public void Swing() => _target = 1f;

    public override void _Process(double delta)
    {
        if (_swing >= _target) return;
        _swing = MathF.Min(_target, _swing + (float)delta * 1.6f);
        _hinge.Rotation = new Vector3(0f, -1.7f * (1f - MathF.Pow(1f - _swing, 3f)), 0f);
    }

    static MeshInstance3D Box(Vector3 size, Vector3 at, Material m) =>
        new() { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m };
}

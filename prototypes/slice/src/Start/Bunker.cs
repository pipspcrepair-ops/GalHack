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
        bunker.Furnish();
        zone.Query.Add(bunker);
        // Its fittings cast the sun's shadow only as far as the decorations' rule (it lies underground: 150 casters in every split).
        GalHack.Deco.Engine.DecoShadows.TrackAll(bunker.Ruin.Node);
        return bunker;
    }

    // ---- The chamber's insides: cryopods and light --------------------------------------------

    void Furnish()
    {
        Node3D at = Ruin.Node;
        // Their lockers flank the room, two against each side wall; each is tied to its pod by slot.
        int[] pods = BuriedPlan.Pods;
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
        // Its four cryopods, the cryopod blocks along the back wall (each its pod, as every cryopod block has: Vessel.Pods), numbered
        // 1 to 4 from port, each with its locker; their sleepers died in them long ago, and the sleeper's, the third, wakes first.
        for (int slot = 0; slot < pods.Length; slot++)
        {
            var cell = new Int3(pods[slot], 1, BuriedPlan.PodZ);
            if (!Ruin.Pods.TryGetValue(cell, out CryoPod pod)) throw new InvalidOperationException($"the bunker's blueprint has no cryopod at {cell}");
            pod.Name = $"Cryopod {slot + 1}";
            pod.InRow(slot, Lockers[slot]);
            pod.Die();
            Pods.Add(pod);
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

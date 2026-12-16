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
/// top end fallen open to the sky, climbs from the chamber's door to the surface. Each pod has its locker on the side walls, a locker
/// block of its blueprint's (the working pod's holds its sleeper's starting kit; the others are held for their pods' sleepers, sealed
/// until they wake, which on a co-op world a joining player's will). It is the Sleepers' base, its generator burning the fuel in its
/// storage to keep its life support on, built of ordinary blocks: build onto it, make it part of your first base, or take it apart for
/// materials (each block refunds its bill).
///
/// The world sites it as it sites any place, by its family's rule (sleeper_bunker, siting buried: <see cref="PoiSiting"/>), and
/// carves its rooms out of the ground as its stamp; the game sets its structure down there (<see cref="SetDown"/>) and furnishes it.
/// </summary>
public sealed class Bunker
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

    /// <summary>The four pods by slot (a joining sleeper's pod and locker come alive together).</summary>
    public readonly List<CryoPod> Pods = new();

    /// <summary>A pod's locker: the anchor of the locker block its blueprint stands by the pod's slot (<see cref="BuriedPlan.Lockers"/>).</summary>
    public static Int3 LockerOf(CryoPod pod) => new(BuriedPlan.Lockers[pod.Slot].X, 1, BuriedPlan.Lockers[pod.Slot].Z);

    /// <summary>The order sleepers take the pods, by slot: the one numbered 3 on its glass first (the start's), then 2, 4 and 1.</summary>
    static readonly int[] WakeOrder = { 2, 1, 3, 0 };

    /// <summary>The next pod no sleeper has woken in, by <see cref="WakeOrder"/>. Past four sleepers it fails loudly: co-op is four (owner decision 4).</summary>
    public CryoPod NextPod() => WakeOrder.Select(i => Pods[i]).FirstOrDefault(p => p.Sleeper == null)
        ?? throw new InvalidOperationException("a fifth sleeper: the bunker has four cryopods, one for each sleeper (owner decision 4)");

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
    /// its starting fuel in its storage, its pods and their lockers furnished. Throws if the blueprint is bad.
    /// </summary>
    public static Bunker SetDown(SurfaceZone zone, PoiSite site)
    {
        var bunker = new Bunker { Site = site };
        BuriedPlan plan = site.Buried;
        Structure s = GalHack.Structures.Blueprint.Load(plan.Blueprint, zone.Data.Catalogue, out List<string> errors);
        if (errors.Count > 0 || s == null) throw new InvalidOperationException("the bunker's blueprint: " + string.Join("; ", errors));
        s.DirtyChunks.Clear();
        bunker.Ruin = Vessel.SpawnBase(zone, s, plan.Origin, plan.Heading);
        foreach (var (id, n) in zone.Data.Rules.Materials.StartFuel) bunker.Ruin.Storage.Add(id, n); // its generator charges it from the first tick
        bunker.Ways = plan.Ways.Select(w => w.ToGodot()).ToList();
        bunker.Furnish();
        // Its fittings cast the sun's shadow only as far as the decorations' rule (it lies underground: 150 casters in every split).
        GalHack.Deco.Engine.DecoShadows.TrackAll(bunker.Ruin.Node);
        return bunker;
    }

    // ---- The chamber's insides: cryopods and light --------------------------------------------

    void Furnish()
    {
        Node3D at = Ruin.Node;
        // Its four cryopods, the cryopod blocks along the back wall (each its pod, as every cryopod block has: Vessel.Pods), numbered
        // 1 to 4 from port, each with its locker; their sleepers died in them long ago, and the sleeper's, the third, wakes first.
        int[] pods = BuriedPlan.Pods;
        for (int slot = 0; slot < pods.Length; slot++)
        {
            var cell = new Int3(pods[slot], 1, BuriedPlan.PodZ);
            if (!Ruin.Pods.TryGetValue(cell, out CryoPod pod)) throw new InvalidOperationException($"the bunker's blueprint has no cryopod at {cell}");
            pod.Name = $"Cryopod {slot + 1}";
            pod.InRow(slot);
            pod.Die();
            Pods.Add(pod);
            // Its locker is held for the sleeper who will wake in it: sealed to anyone else until then (Game.AddSleeper).
            if (!Ruin.Structure.TryGet(LockerOf(pod), out Block locker) || !Ruin.Structure.TypeOf(locker).IsLocker)
                throw new InvalidOperationException($"the bunker's blueprint has no locker at {LockerOf(pod)}");
            Ruin.Own(LockerOf(pod), pod.Id.Block);
        }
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


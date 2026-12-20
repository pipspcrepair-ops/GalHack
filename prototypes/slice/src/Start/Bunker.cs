using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Start;

/// <summary>
/// Where every game starts: a small bunker buried at the start site, its cryopods' room where the sleeper slept through the collapse, a
/// century or two ago, sealed in ever since, between the room its generator stands in and the one its crew slept and ate in. Theirs is the
/// only pod that worked; the other sleepers died in theirs. A stairwell, its top end fallen open to the sky, climbs from the pods' room's
/// front door, shut, to the surface. Each pod has its locker on the side walls, a locker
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
    /// <summary>The world's site for it (its family's, sleeper_bunker), and the plan its siting rule made there.</summary>
    public PoiSite Site { get; private set; }
    BuriedPlan Plan => Site.Buried;

    /// <summary>Its structure: the Sleepers' base.</summary>
    public Vessel Ruin { get; private set; }
    /// <summary>The ground a few metres beyond its top step, wherever its structure stands.</summary>
    public Vector3 Outside => Ruin.ToWorld(Plan.WayOut);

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
        bunker.Furnish();
        // Its fittings cast the sun's shadow only as far as the decorations' rule (it lies underground but for its panels: 150 casters in every split).
        GalHack.Deco.Engine.DecoShadows.TrackAll(bunker.Ruin.Node);
        return bunker;
    }

    // ---- Its insides: cryopods, dust and motes (its lights are blocks of its blueprint's) ------------------------------------

    void Furnish()
    {
        Node3D at = Ruin.Node;
        // Its four cryopods, the cryopod blocks along the back wall (each its pod, as every cryopod block has: Vessel.Pods), numbered
        // 1 to 4 from port, each with its locker; their sleepers died in them long ago, and the sleeper's, the third, wakes first.
        int[] pods = BuriedPlan.Pods;
        for (int slot = 0; slot < pods.Length; slot++)
        {
            var cell = new Int3(pods[slot], 1, BuriedPlan.PodFront);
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
        // Long sealed: dust lying in drifts on every room's bare floor, and motes hanging in the lamplight.
        at.AddChild(new BunkerDust { Name = "Dust", Structure = Ruin.Structure, Over = BuriedPlan.Rooms.SelectMany(r => r.Cells()).Select(c => new Int3(c.X, 1, c.Z)).ToHashSet() });
        var mote = new QuadMesh { Size = new Vector2(0.012f, 0.012f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.85f, 0.75f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled } };
        foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
            at.AddChild(new CpuParticles3D
            {
                Name = "Motes", Position = new Vector3((r.X0 + r.X1) * 0.5f, BuriedPlan.RoomTop * 0.5f, (r.Z0 + r.Z1) * 0.5f), Amount = r.Cells().Count() * 12 / 7, Lifetime = 12f, Preprocess = 12f,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3((r.X1 - r.X0) * 0.5f, 1.3f, (r.Z1 - r.Z0) * 0.5f),
                Gravity = new Vector3(0f, -0.01f, 0f), InitialVelocityMin = 0.01f, InitialVelocityMax = 0.04f, Spread = 180f, Mesh = mote,
            });
    }
}


using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>Vessels in orbit: wrecks adrift, and claiming one by placing a core in it.</summary>
public sealed partial class Vessel
{
    /// <summary>The wreck this was set adrift as in orbit (its plan), or null.</summary>
    public Slice.Orbit.DerelictPlan Derelict { get; internal set; }

    /// <summary>
    /// Its world's plan made it (a wreck adrift, a hulk come down), under an ID of the plan's own. It stays so claimed, flown off and put back:
    /// while the ledger keeps it, and once it is destroyed, the plan makes no other (<see cref="Slice.Worlds.WorldManager.KeptOf"/>).
    /// </summary>
    public bool FromPlan { get; internal set; }

    /// <summary>
    /// Its edits, its dressing's, what it held and where it lay as its plan made it, its place in the frame of the body it goes along with
    /// (<see cref="HandedOn"/>); null for one put back from its record, which has been changed.
    /// </summary>
    (int Edits, int Dressing, Bill Held, Slice.Orbit.Celestial By, N.Vector3 At, N.Quaternion Turn)? _made;

    /// <summary>Where it lies and how it is turned, as its record is written: in an orbit in the frame of the body it goes along with, elsewhere in its zone's.</summary>
    internal (Slice.Orbit.Celestial By, N.Vector3 At, N.Quaternion Turn) Lies() => Zone is Slice.Orbit.OrbitZone o ? o.Lies(Body) : (null, Body.InParentPosition, Body.InParentRotation);

    /// <summary>How far it has been shoved from where its plan set it, m, and how far turned, degrees.</summary>
    (float Shoved, float Turned) MovedSince((int, int, Bill, Slice.Orbit.Celestial By, N.Vector3 At, N.Quaternion Turn) made)
    {
        var (by, at, turn) = Lies();
        if (by != made.By) (made.At, made.Turn) = (by.ToGlobe(made.By.ToWorld(made.At)), N.Quaternion.Normalize(N.Quaternion.Conjugate(by.Turn) * made.By.Turn * made.Turn));
        N.Quaternion d = turn * N.Quaternion.Conjugate(made.Turn);
        return (N.Vector3.Distance(at, made.At), 2f * System.MathF.Atan2(new N.Vector3(d.X, d.Y, d.Z).Length(), System.MathF.Abs(d.W)) * 180f / System.MathF.PI);
    }

    /// <summary>
    /// A moon came by it and takes it along from this tick, or it is out of one's reach: where its plan set it goes over to the new one's frame with
    /// it, by where both stood as it was last moved. So a moon passing is no change to it, and only what shoves it counts.
    /// </summary>
    internal void HandedOn(Slice.Orbit.Celestial from, Slice.Orbit.Celestial to)
    {
        if (_made is not { } m || m.By != from) return;
        static (N.Vector3 Shift, N.Quaternion Turn) Stood(Slice.Orbit.Celestial c) => c.IsOrbitBody ? (c.Shift, c.Turn) : (c.ShiftWas, c.TurnWas);
        var (a, b) = (Stood(from), Stood(to));
        N.Quaternion back = N.Quaternion.Conjugate(b.Turn);
        _made = m with { By = to, At = N.Vector3.Transform(a.Shift + N.Vector3.Transform(m.At, a.Turn) - b.Shift, back), Turn = N.Quaternion.Normalize(back * a.Turn * m.Turn) };
    }

    /// <summary>
    /// Shoved or turned further than this, m and degrees, it isn't where its plan sets it. Nothing but a shove moves one: beside them for hours
    /// of the galaxy's clock, a moon passing or not, they read 0.00000 m and 0.000° on every world tried. This is two steps of a place's own
    /// rounding 40 km out (4 mm each), for one shoved and set back.
    /// </summary>
    const float Shove = 0.01f, Turn = 0.05f;

    /// <summary>Just made by its world's plan, its cargo in it: what differs from now on is a change to it (<see cref="AsPlanned"/>).</summary>
    internal void MadeBy(Slice.Orbit.DerelictPlan plan)
    {
        (Derelict, FromPlan) = (plan, true);
        Power.Count(); // its making ends here: what charge its broken capacitors hold is written on their records
        var (by, at, turn) = Lies();
        _made = (Structure.Touched, _dressingTouched, Cargo(), by, at, turn);
    }

    /// <summary>
    /// Is it just as its world's plan made it, holding <paramref name="held"/>? Then the plan makes it again, the same, and no record of how it
    /// stands is kept (its blueprint, saved at every commit out there, was 140 ms a fold). Anything changed on it, a block, a piece of its
    /// dressing, its cargo, a core set in it, or its place (a craft shoved it), and it is kept as it stands, as any structure is.
    /// </summary>
    internal bool AsPlanned(Bill held) => _made is { } m && m.Edits == Structure.Touched && m.Dressing == _dressingTouched && m.Held.Equals(held)
        && MovedSince(m) is { Shoved: < Shove, Turned: < Turn };

    /// <summary>What has changed on it since its world's plan made it, for a report (<see cref="AsPlanned"/>).</summary>
    internal string SincePlanned() => _made is not { } m ? "it was put back from its record"
        : $"{Structure.Touched - m.Edits} edits, {_dressingTouched - m.Dressing} to its dressing, shoved {MovedSince(m).Shoved:F5} m and turned {MovedSince(m).Turned:F3}°, held {m.Held}, holds {Cargo()}";

    /// <summary>Everything it holds: its containers' items, its fridges' and its lockers' own, all on their blocks' records.</summary>
    internal Bill Cargo()
    {
        Bill items = Storage.Contents;
        items.Add(ColdStore.Contents);
        items.Add(InLockers());
        return items;
    }

    /// <summary>A wreck nobody has claimed: no core, nobody's.</summary>
    public bool IsDerelict => Derelict != null && Structure.Core == null;

    /// <summary>
    /// A wreck adrift in space: one still body with no core (nothing flies it, nothing holds you to
    /// its floor), its hull and cabin world like any structure's, so it is boarded, walked or floated
    /// through, looted and taken apart the same way.
    /// </summary>
    public static Vessel SpawnDerelict(SurfaceZone zone, Structure s, N.Vector3 at, N.Quaternion rotation, System.Collections.Generic.List<GalHack.Physics.ChunkColliders> colliders = null, bool drawLater = false, ulong id = 0)
    {
        MassProperties mass = MassOf(s);
        Body body = zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Wreck,
            Motion = Motion.Kinematic,
            Label = s.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            DragArea = StructureBridge.DragArea(s),
            Shape = StructureBridge.ShapeOf(s),
            Position = at,
            Rotation = rotation,
        });
        var vessel = new Vessel(zone, s, body, id);
        var hull = new CharacterBody3D { Name = s.Name.Replace(" ", "").Replace("(", "").Replace(")", "").Replace(":", "") };
        zone.AddChild(hull);
        vessel.HullShapes = new StructureShapes(hull);
        vessel.Binding = zone.Host.Bind(body, new HullBinding(hull, vessel.HullShapes));
        vessel.Furnish(hull, drawLater, colliders); // drawn and made solid a chunk at a time later, if it is set adrift in play
        vessel.Binding.Teleport();
        vessel.Attach(zone);
        return vessel;
    }

    /// <summary>
    /// A core placed in a wreck claims it (design: any wreck with no core can be claimed): it is
    /// yours, and its core's gravity holds whoever is aboard to its floor once it has power. A hulk adrift is a craft in Flight
    /// Mode, ready to fly; one lying where it fell (on a world's ground, or pinned in space as a base is) a base where it lies.
    /// </summary>
    void Claimed()
    {
        Structure.GravityOn = true;
        CorePulls();
        if (!GroundWreck)
        {
            Structure.Mode = CoreMode.Flight;
            TakeFlight();
        }
        else
        {
            Structure.Mode = CoreMode.Base;
            Body.Kind = BodyKind.Base;
        }
    }

    /// <summary>Its core's 1 g, whatever the world pulls, with power (a dark wreck gives none).</summary>
    void CorePulls()
    {
        Body.Core = new CoreGravity { On = GravityHolds };
        Cabin.SetGravity(Body.Core);
    }

    /// <summary>
    /// A structure put back as its record has it: a hulk where it lies, claimed or not; a base standing fixed on its ground, its core there or
    /// gone; with a core, one that flies (<see cref="Spawn"/>); with none, a wreck adrift as it was, or a loose piece. What stood stands: the placement check is for what is built, and a ship shot
    /// half away is put back as it was left.
    /// </summary>
    internal static Vessel PutBack(SurfaceZone zone, Structure s, N.Vector3 at, N.Quaternion rotation, Slice.Orbit.ZoneLedger.Placing kept, bool drawLater = false)
    {
        Vessel v;
        if (kept.Grounded)
        {
            v = SpawnGroundWreck(zone, s, at, rotation, id: kept.Id);
            if (s.Core != null) v.CorePulls();
            if (s.Core != null && s.Mode != CoreMode.Base) v.TakeFlight(); // switched to fly and not lifted yet: held where it lies till it does
        }
        else if (kept.Base)
        {
            v = SpawnBase(zone, s, at, 0f, drawLater, kept.Id, stood: true);
            v.Body.InParentRotation = rotation;
            v.Binding.Teleport();
        }
        else if (s.Core != null)
        {
            v = Spawn(zone, s, at, 0f, kept.Landed, drawLater, kept.Id, stood: true);
            v.Body.InParentRotation = rotation;
            v.Binding.Teleport();
        }
        else if (kept.FromPlan) v = SpawnDerelict(zone, s, at, rotation, drawLater: drawLater, id: kept.Id);
        else v = SpawnLoose(zone, s, at, rotation, kept.Id);
        v.FromPlan = kept.FromPlan;
        return v;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A craft never rests on what is inside it or carried by it (T4.5), on a fresh random world. A stock scout is lifted by its pilot's keys
/// into the ceiling of a bay it stands in, in a craft with nobody at its own controls: the knock is felt by both, the big one never takes
/// itself for standing on the scout, and the scout comes down on its deck again.
/// - The bay with one mouth and with both ends open; the big one landed on its legs, and held up in the air by its lift.
/// - The scout half out of the mouth, its middle past the end of the floor and its tail under the lip.
/// - A craft in a craft in a craft; a crate and a sleeper thrown up at the ceiling.
/// - Unchanged: a big craft set down on a smaller one from above still rests on it.
///
/// Run: tools\test.ps1 -Scene res://tests/BayTest.tscn (-Window saves a picture of each bay from outside its mouth.)
/// </summary>
public partial class BayTest : FocusScene
{
    protected override double WatchdogMinutes => 20;

    protected SurfaceZone Zone => Play.Game.Zone;
    protected Catalogue Cat => Zone.Data.Catalogue;
    protected float Gravity => Zone.Physics.Zone.Strength;
    protected static int Ticks(float seconds) => Mathf.RoundToInt(seconds * Engine.PhysicsTicksPerSecond);

    protected Vector3 _site;

    // ---- The craft ----------------------------------------------------------------------------

    /// <summary>A bay's inside: cells either side of its middle, floor to ceiling, and fore and aft of its middle.</summary>
    protected readonly record struct Room(int Wide, int High, int Long);

    /// <summary>The bay a craft goes in, with this much room round it and over it, m.</summary>
    protected static Room Round(Structure s, int legs, int beside, int over)
    {
        var (min, max) = s.Bounds();
        return new Room((max.X - min.X + 2) / 2 + beside, max.Y - min.Y + 1 + legs + over, (max.Z - min.Z + 2) / 2 + beside);
    }

    /// <summary>
    /// A craft that is a bay: floor, walls and ceiling of iron plating, its mouth forward (and aft: <paramref name="through"/>), lift jets
    /// down its flanks for itself and <paramref name="carries"/> tonnes, and a chair, a gyro, a generator, a jet each other way and its
    /// bank on the roof.
    /// </summary>
    protected Structure Bay(string name, Room r, bool through, bool legs, double carries, int gyros = 1)
    {
        var s = new Structure(Cat) { Name = name, Mode = CoreMode.Flight, GravityOn = true };
        BlockType plate = Cat.Type("iron-plated");
        int side = r.Wide + 1, roof = r.High + 1, aft = through ? r.Long : r.Long + 1;
        for (int x = -side; x <= side; x++)
            for (int z = -r.Long; z <= aft; z++)
                for (int y = 0; y <= roof; y++)
                    if ((y == 0 || y == roof || Math.Abs(x) == side || z > r.Long) && (x, y, z) != (0, 0, 0)) s.Set(new Int3(x, y, z), Building.Make(s, plate));
        s.SetCore(Int3.Zero, Building.Make(s, Cat.CoreType), Claim.Sleepers);
        if (legs) foreach (int x in new[] { -side, side }) foreach (int z in new[] { -r.Long, r.Long }) Put(s, "gear-standard", new[] { new Int3(x, -1, z) });
        Put(s, "command-chair", new[] { new Int3(0, roof + 1, 0) });
        Put(s, "generator-t1", new[] { new Int3(3, roof + 1, 0) });
        for (int k = 0; k < gyros; k++) Put(s, "gyro-t1", Enumerable.Range(0, gyros).Select(i => new Int3(-3 - 3 * (i % 3), roof + 1, 3 * (i / 3))));
        var corners = new[] { new Int3(-side + 1, roof + 1, -r.Long + 3), new Int3(side - 1, roof + 1, -r.Long + 3), new Int3(-side + 1, roof + 1, r.Long - 3), new Int3(side - 1, roof + 1, r.Long - 3) };
        foreach (Direction way in Enum.GetValues<Direction>()) if (way != Direction.Up) Put(s, "thruster-t1", corners.Concat(corners.Select(c => c + new Int3(0, 1, 0))).Concat(corners.Select(c => c + new Int3(0, 2, 0))), way);
        var flanks = Enumerable.Range(0, 2 * r.Long / 2).SelectMany(k => new[] { side + 1, side + 2, -side - 1, -side - 2 }.SelectMany(x => Enumerable.Range(0, 5).Select(y => new Int3(x, y + 1, -r.Long + 1 + 2 * k)))).ToList();
        for (int k = 0; k < 120; k++)
        {
            StructureStats st = StructureStats.Compute(s);
            if (st.Thrust[(int)Dir.PosY] >= (st.Mass + carries) * MathF.Max(Gravity, Units.StandardGravity) * 1.8) break;
            Put(s, "thruster-t2", flanks, Direction.Up);
            CoreCraft.Bank(s, Cat);
        }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>One block on the first of these cells it goes on, any way round (or pushing one way).</summary>
    protected void Put(Structure s, string id, IEnumerable<Int3> cells, Direction? push = null)
    {
        BlockType type = Cat.Type(id);
        foreach (Int3 p in cells)
            for (int rot = 0; rot < (push == null ? 1 : 24); rot++)
            {
                Block b = Building.Make(s, type, null, rot);
                if (push is { } way && Vessel.PushOf(b) != way) continue;
                if (Building.Place(s, p, b, Claim.None) == PlaceError.None) return;
            }
        throw new InvalidOperationException($"SET-UP MISS: no room for a {id}{(push is { } w ? $" pushing {w}" : "")} on {s.Name}");
    }

    /// <summary>How far under its origin a craft's lowest foot or block is, m.</summary>
    protected static float Feet(Vessel v) => MathF.Max(v.Body.Shape.FeetBelowOrigin, v.Spec.LandingGear.Select(l => l.Length - l.Position.Y).DefaultIfEmpty(0f).Max());

    /// <summary>Set-up: put down landed in a bay, in the middle of its floor or so far from there, m.</summary>
    protected static void PutIn(Vessel v, Vessel bay, float x = 0f, float z = 0f)
    {
        var (min, max) = v.Structure.Bounds();
        var at = new N.Vector3(x - (min.X + max.X) * 0.5f, 0.5f + Feet(v) + 0.02f, z - (min.Z + max.Z) * 0.5f);
        Riding.Move(v.Body, null);
        v.Controller.PlaceLanded(v.Body, bay.Body.WorldPoint(at), MathX.Heading(bay.Body.WorldRotation));
        v.Binding.Teleport();
    }

    /// <summary>Whether it stands landed in the bay: its middle between the walls, the floor and the ceiling.</summary>
    static bool StandsIn(Vessel v, Vessel bay, Room r)
    {
        N.Vector3 at = bay.Body.FromWorld(v.Body.WorldCenterOfMass);
        return v.Controller.Frozen && MathF.Abs(at.X) < r.Wide && MathF.Abs(at.Z) < r.Long && at.Y > 0f && at.Y < r.High;
    }

    protected Vessel Set(Structure s, Vector3 at, bool landed)
    {
        Vessel v = Vessel.Spawn(Zone, s, at.ToNumerics(), 0f, landed);
        if (landed) v.Settle();
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    // ---- What is read each tick ---------------------------------------------------------------

    /// <summary>One craft in another, and all that was seen of the two since it was watched.</summary>
    sealed class Pair
    {
        public Vessel Big, Small;
        public N.Vector3 From;

        /// <summary>Parked on it; taken for standing on it, by its hull or by a foot; and at rest (settling or landed) at any tick since the knock.</summary>
        public bool Stood, Under, Rested;
        public float Load, Drop, Far;
        public ImpactInfo Knock;
        public bool Free => !Stood && !Under && Load < 1f;
        public string Said => $"{Big.Name} {(Stood ? "PARKED ON" : "never parked on")} {Small.Name}{(Under ? ", taken for standing on it" : "")}, which carried up to {Load / 1000f:F0} t of it; it dropped {Drop:F2} m and moved {Far:F2} m at most";
    }

    readonly List<Pair> _watched = new();

    Pair Watch(Vessel big, Vessel small)
    {
        var p = new Pair { Big = big, Small = small, From = big.Body.WorldPosition };
        _watched.Add(p);
        return p;
    }

    void Felt(ImpactInfo i)
    {
        foreach (Pair p in _watched)
            if (p.Knock == null && (i.Body == p.Small.Body && i.Other == p.Big.Body || i.Body == p.Big.Body && i.Other == p.Small.Body)) p.Knock = i;
    }

    protected IEnumerable<int> For(float seconds, Func<bool> until = null)
    {
        for (int i = 0; i < Ticks(seconds) && until?.Invoke() != true; i++)
        {
            yield return 0;
            foreach (Pair p in _watched)
            {
                VesselController c = p.Big.Controller;
                p.Big.Power.ChargeMJ = p.Big.Power.CapacityMJ; // (set-up: it hangs there on its own lift for as long as the scene takes)
                p.Stood |= p.Big.Body.DockedTo == p.Small.Body;
                p.Under |= p.Big.Body.Underfoot == p.Small.Body || c.RestsOn == p.Small.Body || c.Gear?.StandingOn == p.Small.Body;
                p.Rested |= p.Knock != null && (c.Settling || c.Frozen);
                p.Load = MathF.Max(p.Load, p.Small.Body.Carried);
                N.Vector3 off = p.Big.Body.WorldPosition - p.From;
                (p.Drop, p.Far) = (MathF.Max(p.Drop, -off.Y), MathF.Max(p.Far, off.Length()));
            }
        }
    }

    // ---- The scenes ---------------------------------------------------------------------------

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(Play.Game);
        if (Zone.Weather.Sim is { } sim) sim.FrontsOff = true;
        Harness.Spare(Play.Game, "craft are the subject, not the body");
        Play.Game.FreePower = true;
        GD.Print("  (setup: free power for the sleepers' craft, as in Creative, and the big ones' banks kept full: they hang on their lift for minutes)");
        Zone.Physics.Impact += Felt;
        _site = Play.FlatSpot(Play.Game.Survivor.WorldFeet, 60f, span: 24f);
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, _site, 34f)} trees and boulders felled round {_site}; gravity {Gravity:F1} m/s2)");
        foreach (int x in StandAt(Play.Game, _site + new Vector3(20f, 0f, 0f))) yield return x;
        if (FailShots != null) foreach (int x in Harness.Noon(Zone)) yield return x;

        foreach (bool through in new[] { false, true })
            foreach (bool up in new[] { false, true })
                foreach (int x in InABay(through, up)) yield return x;
        foreach (int x in Thrown()) yield return x;
        foreach (int x in Nested()) yield return x;
        foreach (int x in FromAbove()) yield return x;
        Zone.Physics.Impact -= Felt;
    }


    void Clear(params Vessel[] of)
    {
        Play.Game.Controls.ReleaseAll();
        Play.Game.Survivor.PlaceOutside((_site + new Vector3(20f, 0.5f, 0f)).ToNumerics());
        _watched.Clear();
        foreach (Vessel v in of) Zone.Remove(v);
    }

    /// <summary>Lifted by its pilot's Space until it knocks something watched, held there for half a second more, and let go.</summary>
    IEnumerable<int> LiftInto(Pair p)
    {
        Play.Game.Controls.Hold(Key.Space);
        foreach (int x in For(12f, () => p.Knock != null)) yield return x;
        foreach (int x in For(0.5f)) yield return x;
        Play.Game.Controls.Hold(Key.Space, false);
        foreach (int x in For(1.5f)) yield return x;
    }

    /// <summary>Brought down by its pilot's Ctrl until it comes no nearer what is under it, and let go: it parks there by itself.</summary>
    IEnumerable<int> Down(Vessel v, Vessel on)
    {
        Play.Game.Controls.Hold(Key.Ctrl);
        int still = 0;
        float Over() => v.Body.WorldPosition.Y - on.Body.WorldPosition.Y;
        foreach (int x in For(1f)) yield return x;
        float least = Over();
        foreach (int x in For(15f, () => still > 30))
        {
            yield return x;
            still = Over() > least - 0.01f ? still + 1 : 0;
            least = MathF.Min(least, Over());
        }
        Play.Game.Controls.Hold(Key.Ctrl, false);
        foreach (int x in For(2f)) yield return x;
    }

    static string Knocked(ImpactInfo k) => k == null ? "NO KNOCK" : $"a knock at {k.Speed:F1} m/s, {k.Damage:F0} damage";

    IEnumerable<int> InABay(bool through, bool up)
    {
        string how = $"a bay {(through ? "open at both ends" : "with one mouth")}, the big one {(!up ? "on its legs" : through ? "hovering low, its legs out over nothing" : "hovering 60 m up")}";
        GD.Print($"-- {how} --");
        Structure scout = TestRows.Scout(Play.Game, Units.StandardGravity);
        Room room = Round(scout, 2, 3, 3);
        Vessel small = Vessel.Spawn(Zone, scout, (_site + Vector3.Up * 60f).ToNumerics(), 0f, landed: true);
        Vessel big = Set(Bay("Tender", room, through, legs: true, small.Body.Mass / 1000f), _site + Vector3.Up * (!up ? 6f : through ? 16f : 60f), landed: !up);
        PutIn(small, big);
        small.Power.ChargeMJ = small.Power.CapacityMJ;
        bool sat = Play.Game.Survivor.Sit(small);
        foreach (int x in For(1.5f)) yield return x;
        bool stands = StandsIn(small, big, room);
        GD.Print($"  {small.Name}, its lowest block {small.Body.Shape.FeetBelowOrigin:F2} m and its feet {Feet(small):F2} m under its origin, stands on {small.Body.DockedTo?.Label ?? "no deck it knows"}: {small.Body.Mass / 1000f:F0} t, in {big.Name}, {big.Body.Mass / 1000f:F0} t ({big.Structure.Count} blocks, inside {2 * room.Wide + 1} by {room.High} by {2 * room.Long + 1} m); it can lift off {big.Stats.CanLiftOff}, landed {big.Controller.Frozen}, its legs {big.Controller.Gear?.Extension:F1} out, feet {big.Controller.Gear?.FootAltitude:F1} m off what is under them");
        bool posed = big.Stats.CanLiftOff && big.Controller.Frozen == !up && big.Controller.Gear is { } gear && (up ? gear.FootAltitude > 4f && gear.Deployed == through : gear.Deployed && gear.FootAltitude < 1f); // (it stands on the highest bump under it, its feet a hand over the rest)
        Pair p = Watch(big, small);
        foreach (int x in LiftInto(p)) yield return x;
        foreach (int x in Look(big, room, $"{(through ? "through" : "mouth")}-{(up ? "air" : "ground")}")) yield return x;
        Check(sat && stands && posed && p.Knock != null && p.Free && p.Drop < 0.1f && p.Far < 3f && !(up && p.Rested),
            $"{how}: the scout lifted into its ceiling ({Knocked(p.Knock)}), nobody at the big one's controls: {p.Said}, and it {(p.Rested ? "CAME TO REST" : "went on flying")}{(sat && stands && posed ? "" : $"; NOT SET UP: seated {sat}, standing in it {stands}, the big one as it should be {posed}")}");
        foreach (int x in Down(small, big)) yield return x;
        Check(small.Body.DockedTo == big.Body && big.Body.DockedTo == null && small.Stats.CanLiftOff && p.Free && !(up && p.Rested),
            $"{how}: and it comes down on its deck again and parks there ({(small.Body.DockedTo == null ? "parked on nothing" : $"parked on {small.Body.DockedTo.Label}")}; the big one on {big.Body.DockedTo?.Label ?? "nothing"}, {big.Body.WorldPosition.Y - p.From.Y:+0.00;-0.00} m from where it was)");

        // Half out: its middle a metre past the end of the floor, its tail under the lip.
        _watched.Clear();
        float mouth = -room.Long - 0.5f, middle = small.Body.CenterOfMass.Z;
        var (min, max) = small.Structure.Bounds();
        Riding.Move(small.Body, null);
        small.Controller.Place(small.Body, big.Body.WorldPoint(new N.Vector3(-(min.X + max.X) * 0.5f, 0.5f + Feet(small) + 0.8f, mouth - 1f - middle)), MathX.Heading(big.Body.WorldRotation));
        small.Binding.Teleport();
        p = Watch(big, small);
        foreach (int x in LiftInto(p)) yield return x;
        Check(p.Knock != null && p.Free && p.Drop < 0.1f && p.Far < 3f && !(up && p.Rested),
            $"{how}: half out of its mouth, its tail lifted into the lip ({Knocked(p.Knock)}): {p.Said}");
        Clear(small, big);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>A crate and a sleeper thrown up at the ceiling of a bay held in the air.</summary>
    IEnumerable<int> Thrown()
    {
        GD.Print("-- a crate and a sleeper thrown at the ceiling --");
        var room = new Room(4, 6, 5);
        Vessel big = Set(Bay("Tender", room, through: false, legs: true, 0), _site + Vector3.Up * 25f, landed: false);
        foreach (int x in For(0.5f)) yield return x;
        N.Vector3 from = big.Body.WorldPosition;
        Body crate = Zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Crate, Motion = GalHack.Physics.Motion.Free, Label = "crate", Mass = 200f, DragArea = 0.75f, Density = 450f,
            Shape = new StuckShape(0.8f, 0.4f, 0.4f), Position = big.Body.WorldPoint(new N.Vector3(2f, 1.5f, 0f)),
        });
        var node = new RigidBody3D { Name = "Crate", CollisionLayer = Layers.Props, CollisionMask = Layers.PropMask };
        node.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 0.8f } });
        node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * 0.8f } });
        Zone.AddChild(node);
        Zone.Host.Bind(crate, new FreeBinding(node, crate)).Teleport();
        node.LinearVelocity = Vector3.Up * (MathF.Sqrt(2f * Gravity * room.High) + 3f);
        var survivor = Play.Game.Survivor;
        survivor.PlaceAboard(big, new N.Vector3(-2f, 0.55f, 0f));
        survivor.Body.InParentVelocity = N.Vector3.UnitY * 14f;
        float crateTop = 0f, headTop = 0f, moved = 0f;
        bool stood = false, within = true, crateIn = true, sleeperIn = true;
        for (int i = 0; i < Ticks(4f); i++)
        {
            yield return 0;
            crateTop = MathF.Max(crateTop, big.Body.FromWorld(crate.WorldPosition).Y + 0.4f);
            if (survivor.Body.Frame == big.Body) headTop = MathF.Max(headTop, survivor.Body.InParentPosition.Y + survivor.Body.Shape.Height);
            within &= survivor.Body.Frame == big.Body;
            crateIn &= Zone.Physics.IsWithin(crate, big.Body);
            sleeperIn &= Zone.Physics.IsWithin(survivor.Body, big.Body);
            stood |= big.Body.Underfoot != null || big.Body.DockedTo != null || big.Controller.RestsOn != null || big.Controller.Gear?.StandingOn != null;
            moved = MathF.Max(moved, N.Vector3.Distance(big.Body.WorldPosition, from));
        }
        float ceiling = room.High + 0.5f;
        survivor.PlaceOutside((_site + new Vector3(20f, 0.5f, 0f)).ToNumerics());
        node.GlobalPosition = big.Body.WorldPoint(new N.Vector3(2f, -4f, 0f)).ToGodot(); // (under its floor)
        node.LinearVelocity = Vector3.Zero;
        foreach (int x in For(0.2f)) yield return x;
        bool crateOut = !Zone.Physics.IsWithin(crate, big.Body), sleeperOut = !Zone.Physics.IsWithin(survivor.Body, big.Body);
        Check(crateTop > ceiling - 0.3f && headTop > ceiling - 0.3f && within && !stood && moved < 0.5f && crateIn && sleeperIn && crateOut && sleeperOut,
            $"a crate and a sleeper thrown up at its ceiling ({ceiling:F1} m; the crate's top got to {crateTop:F2}, the sleeper's head to {headTop:F2}): both are in it all the way (the crate {crateIn}, the sleeper {sleeperIn}), so it stands on neither (stood {stood}, moved {moved:F2} m); with the crate under its floor and the sleeper on the ground neither is ({crateOut}, {sleeperOut})");
        Zone.Physics.Unregister(crate);
        node.QueueFree();
        Clear(big);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>A scout in a craft in a craft, held in the air: the scout into the middle one's ceiling, then the middle one, the scout aboard, into the outer one's.</summary>
    IEnumerable<int> Nested()
    {
        GD.Print("-- a craft in a craft in a craft --");
        Structure scout = TestRows.Scout(Play.Game, Units.StandardGravity);
        Room inner = Round(scout, 2, 2, 2);
        Vessel small = Vessel.Spawn(Zone, scout, (_site + Vector3.Up * 90f).ToNumerics(), 0f, landed: true);
        Structure middle = Bay("Tender", inner, through: false, legs: true, small.Body.Mass / 1000f);
        Room outer = Round(middle, 2, 2, 1);
        Vessel mid = Vessel.Spawn(Zone, middle, (_site + Vector3.Up * 120f).ToNumerics(), 0f, landed: true);
        Vessel big = Set(Bay("Carrier", outer, through: true, legs: true, (small.Body.Mass + mid.Body.Mass) / 1000f), _site + Vector3.Up * 30f, landed: false);
        PutIn(mid, big);
        PutIn(small, mid);
        small.Power.ChargeMJ = small.Power.CapacityMJ;
        mid.Power.ChargeMJ = mid.Power.CapacityMJ;
        bool sat = Play.Game.Survivor.Sit(small);
        foreach (int x in For(1.5f)) yield return x;
        bool stands = StandsIn(small, mid, inner) && StandsIn(mid, big, outer);
        GD.Print($"  {small.Name} {small.Body.Mass / 1000f:F0} t, in {mid.Name} {mid.Body.Mass / 1000f:F0} t, in {big.Name} {big.Body.Mass / 1000f:F0} t ({big.Structure.Count} blocks)");
        Pair a = Watch(mid, small), b = Watch(big, mid), c = Watch(big, small);
        foreach (int x in LiftInto(a)) yield return x;
        foreach (int x in Look(big, outer, "nested")) yield return x;
        Check(sat && stands && a.Knock != null && new[] { a, b, c }.All(p => !p.Stood && !p.Under) && a.Load < 1f && b.Drop < 0.1f && !b.Rested,
            $"a craft in a craft in a craft, in the air: the scout lifted into the middle one's ceiling ({Knocked(a.Knock)}): {a.Said}; {b.Said}");
        foreach (int x in Down(small, mid)) yield return x;
        bool parked = small.Body.DockedTo == mid.Body;
        sat = Play.Game.Survivor.Sit(mid);
        foreach (int x in For(1f)) yield return x;
        _watched.Clear();
        (a, b, c) = (Watch(mid, small), Watch(big, mid), Watch(big, small));
        foreach (int x in LiftInto(b)) yield return x;
        Check(sat && parked && b.Knock != null && new[] { a, b, c }.All(p => !p.Stood && !p.Under) && small.Body.DockedTo == mid.Body && b.Drop < 0.1f && !b.Rested && a.Load < 1f && b.Load < small.Body.Mass + 1f,
            $"and the middle one, the scout parked in it, into the outer one's ({Knocked(b.Knock)}): {b.Said}; the scout rides in it, parked on {small.Body.DockedTo?.Label ?? "nothing"}");
        Clear(small, mid, big);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>Unchanged: a big craft with no legs, let down by its pilot onto a scout on the ground, rests on it and parks there.</summary>
    IEnumerable<int> FromAbove()
    {
        GD.Print("-- a big craft on a smaller one, from above --");
        Vessel small = Set(TestRows.Scout(Play.Game, Units.StandardGravity), _site + Vector3.Up * 6f, landed: true);
        var (min, max) = small.Structure.Bounds();
        Vessel big = Set(Bay("Tender", new Room(4, 6, 6), through: false, legs: false, 0), new Vector3(small.Body.WorldPosition.X + (min.X + max.X) * 0.5f, small.Body.WorldPosition.Y + max.Y + 5f, small.Body.WorldPosition.Z + (min.Z + max.Z) * 0.5f), landed: false);
        bool sat = Play.Game.Survivor.Sit(big);
        foreach (int x in For(0.5f)) yield return x;
        float first = 0f;
        int presses = 0;
        for (; presses < 4 && big.Body.DockedTo == null; presses++) // (let go of as it bounces, it hangs on its lift a hand over what it met: its pilot presses again)
        {
            foreach (int x in Down(big, small)) yield return x;
            if (presses == 0) first = big.Body.WorldPosition.Y;
        }
        GD.Print($"  (measured: Ctrl {presses} times; {first - big.Body.WorldPosition.Y:F2} m lower at the end than after the first; the scout counts as in the big one: {Zone.Physics.IsWithin(small.Body, big.Body)})");
        Check(sat && big.Body.DockedTo == small.Body && big.Controller.RestsOn == small.Body && MathF.Abs(small.Body.Carried - big.Body.Mass) < 1f,
            $"a big craft ({big.Body.Mass / 1000f:F0} t) let down on a smaller one ({small.Body.Mass / 1000f:F0} t) from above rests on it: parked on {big.Body.DockedTo?.Label ?? "nothing"}, its hull on {big.Controller.RestsOn?.Label ?? "nothing"}, {small.Body.Carried / 1000f:F0} t carried");
        Clear(big, small);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
    }

    /// <summary>With -Window: the bay from outside its mouth, saved as a picture.</summary>
    protected IEnumerable<int> Look(Vessel big, Room room, string name)
    {
        Vector3 At(float x, float y, float z) => big.Body.WorldPoint(new N.Vector3(x, y, z)).ToGodot();
        foreach (int x in Look(At(room.Wide * 0.9f, room.High * 0.75f, -room.Long - 1.6f * MathF.Max(room.High, 2 * room.Wide)), At(0f, room.High * 0.45f, 0f), At(0f, room.High * 0.6f, -room.Long - 1f), name)) yield return x;
    }

    /// <summary>With -Window: what is seen from one place towards another, a lamp near it, saved as a picture.</summary>
    protected IEnumerable<int> Look(Vector3 from, Vector3 to, Vector3 light, string name)
    {
        if (FailShots == null) yield break;
        Camera3D was = GetViewport().GetCamera3D();
        var cam = new Camera3D { Fov = 60f, Far = 2000f };
        var lamp = new OmniLight3D { OmniRange = 40f, LightEnergy = 3f };
        AddChild(cam);
        AddChild(lamp);
        cam.LookAtFromPosition(from, to);
        lamp.Position = light;
        for (int i = 0; i < 6; i++)
        {
            cam.MakeCurrent();
            foreach (int x in For(1f / 60f)) yield return x;
        }
        Shot(name);
        was?.MakeCurrent();
        cam.QueueFree();
        lamp.QueueFree();
    }
}

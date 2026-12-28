using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Orbit;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A structure has a body waiting in each space it can go into or touch (<see cref="HullCopies"/>; T2.7 slice 2, piece 3), on a fresh random world:
/// - a craft standing in a bay has one outside from when somebody sits at its controls till 5 s after they left it, and coming to a bay it has one in there before it goes in;
/// - what is done to it meanwhile is done to that one too: a door swung and one forced, a block set and one shot off, cargo put in; then it goes over, and each is tried by play;
/// - two that meet across the edge of a bay push each other once;
/// - where a craft stood the daylight comes back when it goes;
/// - and one taken out of the world leaves none of its shapes and none of its bodies in the engine.
///
/// Run: tools\test.ps1 -Scene res://tests/SeamTest.tscn
/// </summary>
public partial class SeamTest : BayTest
{
    protected override double WatchdogMinutes => 14;

    Vessel _bay;
    Room _room;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(Play.Game);
        if (Zone.Weather.Sim is { } sim) sim.FrontsOff = true;
        Harness.Spare(Play.Game, "craft are the subject, not the body");
        Play.Game.FreePower = true;
        GD.Print("  (setup: free power for the sleepers' craft, as in Creative)");
        _site = Play.FlatSpot(Play.Game.Survivor.WorldFeet, 60f, span: 34f);
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, _site, 45f)} trees and boulders felled round {_site}; gravity {Gravity:F1} m/s2)");
        foreach (int x in StandAt(Play.Game, _site + new Vector3(0f, 0f, 26f))) yield return x;
        if (FailShots != null) foreach (int x in Harness.Noon(Zone)) yield return x;

        _room = new Room(7, 9, 8);
        _bay = Set(Bay("Tender", _room, through: false, legs: true, 0), _site + Vector3.Up * 6f, landed: true);
        foreach (int x in For(1f)) yield return x;
        foreach (int x in Edits()) yield return x;
        foreach (int x in Cargo()) yield return x;
        foreach (int x in Push()) yield return x;
        foreach (int x in LetGo()) yield return x;
        foreach (int x in Daylight()) yield return x;
    }

    static StructureShapes Shapes(Vessel v) => v.HullShapes;

    static HullCopy CopyIn(Vessel v, Body space) => Shapes(v).Copies.FirstOrDefault(c => c.In == space);

    /// <summary>What a waiting body has otherwise than its structure's own: nothing, if every shape is there, where it is and switched as it is, and no more.</summary>
    static string Amiss(Vessel v, HullCopy copy)
    {
        if (copy == null) return "no body waits";
        if (!copy.Whole) return "it isn't whole";
        if (Shapes(v).ShapeCount == 0) return "its structure has no shapes";
        return HullSolids.Amiss(Shapes(v), Shapes(v).Owner) is { Length: > 0 } own ? $"its structure's own body: {own}" : HullSolids.Amiss(Shapes(v), copy.Node);
    }

    static string Or(string amiss) => amiss == "" ? "the same as its own" : amiss.ToUpperInvariant();

    /// <summary>A cabin of one room, a door three cells wide in its front and one in its back, each with a porch before it, and a chair on its roof.</summary>
    Structure Booth(out Int3 front, out Int3 back)
    {
        var s = new Structure(Cat) { Name = "Booth", Mode = CoreMode.Flight };
        BlockType plate = Cat.Type("iron-plated");
        void Fill(int x, int y, int z) { if (!s.Has(new Int3(x, y, z))) s.Set(new Int3(x, y, z), Building.Make(s, plate)); }
        for (int x = -4; x <= 4; x++) for (int z = -Porch; z <= Porch; z++) Fill(x, 0, z);
        for (int x = -4; x <= 4; x++) for (int z = -3; z <= 3; z++) Fill(x, 4, z);
        Int3 Door(int z)
        {
            Block door = Building.Make(s, Cat.Type("door-plain-3x3x1"));
            foreach (Int3 p in Enumerable.Range(0, 9).Select(k => new Int3(k % 3 - 1, k / 3 + 1, z)))
                if (Building.Place(s, p, door, Claim.None) == PlaceError.None) return p;
            throw new InvalidOperationException($"SET-UP MISS: no door goes in the booth's wall at {z}");
        }
        (front, back) = (Door(-3), Door(3));
        for (int y = 1; y <= 3; y++)
        {
            for (int x = -4; x <= 4; x++) { Fill(x, y, -3); Fill(x, y, 3); }
            for (int z = -2; z <= 2; z++) { Fill(-4, y, z); Fill(4, y, z); }
        }
        s.SetCore(new Int3(3, 1, 2), Building.Make(s, Cat.CoreType), Claim.Sleepers);
        Put(s, "command-chair", new[] { new Int3(3, 5, 0) });
        Put(s, "capacitor-t1", new[] { new Int3(-3, 5, 2), new Int3(-3, 5, 1), new Int3(-3, 5, -2) });
        s.DirtyChunks.Clear();
        return s;
    }

    // ---- What is done to one is done to the other --------------------------------------------------

    IEnumerable<int> Edits()
    {
        GD.Print("-- a door, a block and a shot --");
        var me = Play.Game.Survivor;
        Structure plan = Booth(out Int3 front, out Int3 back);
        Vessel v = Vessel.Spawn(Zone, plan, (_site + Vector3.Up * 60f).ToNumerics(), 0f, landed: true);
        PutIn(v, _bay);
        foreach (int x in For(1f)) yield return x;
        int before = Shapes(v).Copies.Count;
        bool sat = me.Sit(v);
        int took = 0;
        for (; took < 60 && CopyIn(v, null) is not { Whole: true }; took++) yield return 0;
        HullCopy copy = CopyIn(v, null);
        Check(sat && before == 0 && copy is { Whole: true } && took <= Shapes(v).ShapeCount / StructureShapes.PerTick + 9 && Amiss(v, copy) == "",
            $"a craft landed in a bay has no other body, and from when somebody sits at its controls one waits outside for it (before {before}; whole {took} ticks after, {Shapes(v).ShapeCount} shapes at {StructureShapes.PerTick} a tick; it is {Or(Amiss(v, copy))})");
        if (copy == null) yield break;

        void Same(string what, bool done) => Check(done && Amiss(v, copy) == "", $"{what} is on the body that waits as well ({(done ? Or(Amiss(v, copy)) : "IT WASN'T DONE")})");
        Zone.Doors.Use(v, front);
        yield return 0;
        Same("a door opened", BlockDoors.IsOpen(v, front));
        v.PowerOn = false;
        foreach (int x in For(0.2f)) yield return x;
        Zone.Doors.Use(v, back);
        yield return 0;
        Same("a door forced open by hand, the power off", BlockDoors.IsOpen(v, back));
        v.PowerOn = true;
        // A block set on its roof, and one shot out of it.
        Int3 set = new(-2, 5, 0), shot = new(1, 4, 0);
        PlaceError put = Building.Place(v.Structure, set, Building.Make(v.Structure, Cat.Type("iron-plated")), Claim.None);
        v.ApplyEdits();
        Same("a block set", put == PlaceError.None);
        v.Hits.Shot(shot, v.Body.WorldPoint(StructureBridgeCell(v, shot)), N.Vector3.UnitY, 1e6f, DamageType.Kinetic);
        for (int i = 0; i < 30 && v.Structure.Has(shot); i++) yield return 0;
        Same("a block shot away", !v.Structure.Has(shot));

        // It goes over: put outside as it is, that body is its own from then on.
        CollisionObject3D waited = copy.Node;
        Vector3 at = _site + new Vector3(-24f, 0f, 14f);
        at.Y = Zone.Grounds.NaturalAt(at.X, at.Z).Y;
        me.StandUp();
        string held = v.Body.Frame?.Label ?? "the world";
        Riding.Move(v.Body, null);
        bool taken = v.Node == waited && v.Body.Frame == null;
        v.Controller.PlaceLanded(v.Body, at.ToNumerics() + N.Vector3.UnitY * 1.5f, 0f);
        v.Settle();
        v.Binding.Teleport();
        foreach (int x in For(1f)) yield return x;
        Check(taken && Shapes(v).All.Any() && v.Node.GetParent() == Zone, $"it goes out of {held}, and the body that waited there is its own ({(taken ? "taken up" : "NOT TAKEN UP")}; it is in {v.Body.Frame?.Label ?? "the world"} a second later)");

        // By play: through each door, and not when it is shut.
        foreach (var (what, door, way) in new[] { ("the door that was opened", front, 1f), ("the door that was forced", back, -1f) })
        {
            float open = 0f, shut = 0f, into = 0f, off = 0f;
            foreach (int x in Walk(v, way, p => open = p)) yield return x;
            foreach (int x in Throw(v, way, p => into = p, beside: true)) yield return x;
            bool isShut = false;
            foreach (int x in Walk(v, way, p => shut = p, before: () => Zone.Doors.Use(v, door), then: () => isShut = !BlockDoors.IsOpen(v, door))) yield return x;
            foreach (int x in Throw(v, way, p => off = p)) yield return x;
            Check(open > 1.5f && into > 0.6f && isShut && shut < 0f && off < 0f,
                $"by {what} while it was waiting a sleeper walks in and a crate thrown at it flies in, and shut it stops them both ({open:F1} and {into:F1} m in past the wall, then {shut:F1} and {off:F1})");
        }

        // And from over it: the block that was set stops a crate, the hole lets one through.
        float half = v.Structure.Grid.CellSize * 0.5f;
        (float High, float Speed) on = default, through = default;
        foreach (int x in Drop(v, set, p => on = p)) yield return x;
        foreach (int x in Drop(v, shot, p => through = p)) yield return x;
        Check(on.High > 5f + half - 0.1f && on.Speed < 0.2f && through.High < 4f - half,
            $"a crate let fall on the block that was set lies still on it, and one over the hole goes through the roof ({on.High:F1} and {through.High:F1} m up in it, {on.Speed:F1} m/s at most in the last second)");

        me.StandUp();
        me.PlaceOutside((_site + new Vector3(0f, 0.5f, 26f)).ToNumerics());
        float idle = 0f;
        foreach (int x in For(9f, () => Shapes(v).Copies.Count == 0)) { idle += 1f / 60f; yield return x; }
        Check(Shapes(v).Copies.Count == 0, $"nobody at its controls and nothing near, it has the one body again ({idle:F1} s after)");
        Zone.Remove(v);
        foreach (int x in For(0.3f)) yield return x;
    }

    /// <summary>How far its floor goes on before its doors, cells from its middle.</summary>
    const int Porch = 7;

    static N.Vector3 StructureBridgeCell(Vessel v, Int3 c) => PhysicsSandbox.Bridges.StructureBridge.CellCenter(v.Structure, c);

    /// <summary>The sleeper walks at a door from the porch before it, straight: how far in past the wall's outer face they get in 3 s, m (less than nothing: they don't).</summary>
    /// <param name="before">done as they stand there: a door shut by hand stays shut till they are away from it</param>
    IEnumerable<int> Walk(Vessel v, float way, Action<float> got, Action before = null, Action then = null)
    {
        var me = Play.Game.Survivor;
        float cell = v.Structure.Grid.CellSize, wall = 3.5f * cell;
        me.PlaceOutside(v.Body.WorldPoint(new N.Vector3(0f, cell * 0.5f + 0.1f, -way * (wall + 1.4f))));
        foreach (int x in For(1f)) yield return x;
        before?.Invoke();
        foreach (int x in For(1f)) yield return x;
        then?.Invoke();
        float most = float.NegativeInfinity;
        Play.Game.Controls.Hold(Key.W);
        foreach (int x in For(3f))
        {
            Play.Drive.Face(v.Body.WorldPoint(new N.Vector3(0f, 1.8f, way * 40f)).ToGodot());
            yield return x;
            most = MathF.Max(most, way * v.Body.FromWorld(me.Body.WorldPosition).Z + wall);
        }
        Play.Game.Controls.Hold(Key.W, false);
        me.PlaceOutside(v.Body.WorldPoint(new N.Vector3(0f, cell * 0.5f + 0.1f, -way * (Porch * cell - 0.5f))));
        foreach (int x in For(0.3f)) yield return x;
        got(most);
    }

    /// <summary>A crate let fall a metre onto a cell from over it: how high it lies in the structure, m, and how fast it went at most in the last second (one in a block that has no shape is lifted out of it again and again).</summary>
    IEnumerable<int> Drop(Vessel v, Int3 cell, Action<(float, float)> got)
    {
        RigidBody3D node = Crate(v.Body.WorldPoint(StructureBridgeCell(v, cell) + N.Vector3.UnitY * 1.6f), out Body crate);
        foreach (int x in For(1.5f)) yield return x;
        float speed = 0f;
        foreach (int x in For(1f))
        {
            yield return x;
            speed = MathF.Max(speed, node.LinearVelocity.Length());
        }
        got((v.Body.FromWorld(crate.WorldPosition).Y, speed));
        Gone(node, crate);
        yield return 0;
    }

    /// <summary>A crate thrown at a door from in front of it, in the world outside: how far in past the wall its middle came, m. A door opens for the sleeper <paramref name="beside"/> it, and shuts with nobody near.</summary>
    IEnumerable<int> Throw(Vessel v, float way, Action<float> got, bool beside = false)
    {
        float cell = v.Structure.Grid.CellSize, wall = 3.5f * cell, most = float.NegativeInfinity;
        if (beside) Play.Game.Survivor.PlaceOutside(v.Body.WorldPoint(new N.Vector3(1.8f, cell * 0.5f + 0.1f, -way * (wall + 0.9f))));
        foreach (int x in For(1f)) yield return x;
        RigidBody3D node = Crate(v.Body.WorldPoint(new N.Vector3(0f, 2.2f, -way * (wall + 0.8f))), out Body crate);
        node.LinearVelocity = N.Vector3.Transform(new N.Vector3(0f, 0f, way * 6f), v.Body.WorldRotation).ToGodot();
        foreach (int x in For(0.5f))
        {
            yield return x;
            most = MathF.Max(most, way * v.Body.FromWorld(crate.WorldPosition).Z + wall);
        }
        got(most);
        Gone(node, crate);
        yield return 0;
    }

    void Gone(RigidBody3D node, Body crate)
    {
        Zone.Physics.Unregister(crate);
        node.QueueFree();
    }

    RigidBody3D Crate(N.Vector3 at, out Body crate)
    {
        crate = Zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Crate, Motion = GalHack.Physics.Motion.Free, Label = "crate", Mass = 60f, DragArea = 0.3f, Density = 450f, Shape = new StuckShape(0.5f, 0.25f, 0.25f), Position = at,
        });
        var node = new RigidBody3D { Name = "Crate", CollisionLayer = Layers.Props, CollisionMask = Layers.PropMask };
        node.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 0.5f } });
        node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * 0.5f } });
        Zone.AddChild(node);
        Zone.Host.Bind(crate, new FreeBinding(node, crate)).Teleport();
        return node;
    }

    // ---- Its weight ---------------------------------------------------------------------------------

    /// <summary>A loose piece with a container in it lies in the bay, a crate outside close by, so that one waits for it out there; cargo goes in, and one push sends both on alike.</summary>
    IEnumerable<int> Cargo()
    {
        GD.Print("-- cargo --");
        var s = new Structure(Cat) { Name = "Hulk" };
        for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, Cat.Type("iron-plated")));
        Put(s, "container-t1", Enumerable.Range(-2, 5).Select(x => new Int3(x, 1, 1)));
        s.DirtyChunks.Clear();
        float mouth = -_room.Long - 0.5f;
        Vessel v = Vessel.PutBack(Zone, s, _bay.Body.WorldPoint(new N.Vector3(0f, 1.2f, mouth + 4f)), _bay.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        foreach (int x in For(2f)) yield return x;
        RigidBody3D node = Crate(_bay.Body.WorldPoint(new N.Vector3(0f, 0.8f, mouth - 1.5f)), out Body crate);
        for (int i = 0; i < 60 && CopyIn(v, null) is not { Whole: true }; i++) yield return 0;
        HullCopy copy = CopyIn(v, null);
        if (v.Body.Frame != _bay.Body || copy?.Node is not RigidBody3D waits || v.Node is not RigidBody3D own)
        {
            Fail($"set-up: a loose piece in the bay with a body waiting outside (it is in {v.Body.Frame?.Label ?? "the world"}, {Shapes(v).Copies.Count} waiting)");
            yield break;
        }
        float was = v.Body.Mass;
        double put = v.Storage.Add("iron-ore", int.MaxValue / 4);
        foreach (int x in For(0.1f)) yield return x;
        static Vector3 Turns(RigidBody3D r) => PhysicsServer3D.BodyGetDirectState(r.GetRid())?.InverseInertia ?? Vector3.Zero;
        Vector3 a = Turns(own), b = Turns(waits);
        Check(v.Body.Mass > was * 1.05f && MathF.Abs(own.Mass - v.Body.Mass) < 0.5f && own.Mass == waits.Mass && own.CenterOfMass == waits.CenterOfMass && a.Length() > 0f && a.DistanceTo(b) < a.Length() * 0.01f && Amiss(v, copy) == "",
            $"cargo put in weighs on both alike ({was:F0} kg before, {own.Mass:F0} and {waits.Mass:F0} after; their middles {own.CenterOfMass.DistanceTo(waits.CenterOfMass) * 1000f:F1} mm apart, their inertia {a.DistanceTo(b) / MathF.Max(a.Length(), 1e-9f) * 100f:F1}% apart)");

        // One push in the bay, and the same one out of it (nothing pulls on it while it is looked at).
        var pull = Zone.Physics.Weightless;
        Zone.Physics.Weightless = _ => true;
        N.Vector3 Going() => v.Body.InParentPointVelocity(v.Body.InParentCenterOfMass);
        float[] sent = new float[2];
        for (int k = 0; k < 2; k++)
        {
            if (k == 1)
            {
                Riding.Move(v.Body, null);
                sent[1] = v.Node == waits ? 0f : -1f;
            }
            v.Body.InParentPosition = k == 0 ? new N.Vector3(0f, 4f, mouth + 5f) : (_site + new Vector3(24f, 150f, -20f)).ToNumerics();
            v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N.Vector3.Zero;
            v.Binding.Teleport();
            Zone.Physics.Placed(v.Body);
            foreach (int x in For(0.05f)) yield return x;
            N.Vector3 from = Going();
            Zone.Physics.AddImpulse(v.Body, N.Vector3.UnitY * v.Body.Mass * 2f, ForceKind.Other);
            foreach (int x in For(0.05f)) yield return x;
            sent[k] += N.Vector3.Distance(Going(), from);
        }
        Zone.Physics.Weightless = pull;
        Check(MathF.Abs(sent[0] - 2f) < 0.1f && MathF.Abs(sent[0] - sent[1]) < 0.02f, $"and one push gives it the same speed in the bay and, gone over to the other body, outside ({sent[0]:F2} and {sent[1]:F2} m/s of 2)");
        Zone.Physics.Unregister(crate);
        node.QueueFree();
        Zone.Remove(v);
        foreach (int x in For(0.3f)) yield return x;
    }

    // ---- The push ------------------------------------------------------------------------------------

    /// <summary>A beam hangs half out of the bay, the bay's, and a lump outside flies at its end, nothing pulling on either: what the one loses the other has, and they are told of one knock.</summary>
    IEnumerable<int> Push()
    {
        GD.Print("-- a push across the edge --");
        Structure Made(string name, int wide, int along)
        {
            var s = new Structure(Cat) { Name = name };
            for (int x = 0; x < wide; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < along; z++) s.Set(new Int3(x, y, z), Building.Make(s, Cat.Type("iron-plated")));
            s.DirtyChunks.Clear();
            return s;
        }
        var pull = Zone.Physics.Weightless;
        Zone.Physics.Weightless = _ => true;
        float mouth = -_room.Long - 0.5f;
        Vessel beam = Vessel.PutBack(Zone, Made("Beam", 2, 14), _bay.Body.WorldPoint(new N.Vector3(-0.5f, 4f, mouth - 5f)), _bay.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        foreach (int x in For(0.3f)) yield return x;
        beam.Body.InParentVelocity = beam.Body.InParentAngularVelocity = N.Vector3.Zero;
        beam.Binding.Teleport();
        Vessel lump = Vessel.PutBack(Zone, Made("Lump", 2, 2), _bay.Body.WorldPoint(new N.Vector3(-0.5f, 4f, mouth - 12f)), _bay.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        lump.Body.InParentVelocity = Riding.DirectionToWorld(_bay.Body, new N.Vector3(0f, 0f, 5f));
        lump.Binding.Teleport();
        ((RigidBody3D)lump.Node).LinearVelocity = lump.Body.InParentVelocity.ToGodot();
        foreach (int x in For(0.1f)) yield return x;
        bool posed = beam.Body.Frame == _bay.Body && lump.Body.Frame == null;
        var told = new List<ImpactInfo>();
        void Met(ImpactInfo i) { if (i.Body == beam.Body && i.Other == lump.Body || i.Body == lump.Body && i.Other == beam.Body) told.Add(i); }
        Zone.Physics.Impact += Met;
        static N.Vector3 Going(Vessel v) => v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass);
        N.Vector3 Sum() => beam.Body.Mass * Going(beam) + lump.Body.Mass * Going(lump);
        N.Vector3 before = Sum(), after = before;
        var seen = new List<string>();
        N.Vector3 swift = Going(lump);
        bool met = false;
        for (int i = 0; i < 120 && !met; i++)
        {
            if (told.Count == 0 && Going(beam).Length() < 0.05f) before = Sum(); // (whichever of the two has it first)
            yield return 0;
            seen.Add($"{Going(lump).Length():F2}/{Going(beam).Length():F2}");
            met = N.Vector3.Distance(Going(lump), swift) > 0.5f;
        }
        bool across = beam.Body.Frame == _bay.Body && lump.Body.Frame == null;
        foreach (int x in For(3f / 60f)) yield return x;
        after = Sum();
        float lost = N.Vector3.Distance(after, before) / before.Length();
        GD.Print($"  (m/s of the one outside and the one that hangs out, by the tick: {string.Join(" ", seen.TakeLast(8))})");
        float slowed = N.Vector3.Distance(Going(lump), swift), given = Going(beam).Length();
        foreach (int x in For(0.5f)) yield return x;
        Zone.Physics.Impact -= Met;
        Zone.Physics.Weightless = pull;
        Check(posed && met && across && lost < 0.05f && given > 0.3f && told.Count is 1 or 2 && told.All(t => MathF.Abs(t.Speed - 5f) < 0.6f),
            $"one outside flies into one that hangs half out of the bay, across its edge: what it loses the other has, once ({(posed && met && across ? "" : $"NOT SET UP: posed {posed}, met {met}, across {across}; ")}{lump.Body.Mass / 1000f:F1} t slowed by {slowed:F2} m/s, {beam.Body.Mass / 1000f:F1} t sent off at {given:F2}, {lost * 100f:F1}% of the push gone or too much; told {told.Count} time(s), at {string.Join(", ", told.Select(t => $"{t.Speed:F1}"))} m/s)");
        Zone.Remove(lump);
        Zone.Remove(beam);
        foreach (int x in For(0.3f)) yield return x;
    }

    // ---- What it leaves behind ---------------------------------------------------------------------

    /// <summary>
    /// A craft made, given a second body, edited and taken out of the world: every shape and body made for it is gone from the engine. No node holds a shape, so nothing else frees one.
    /// </summary>
    IEnumerable<int> LetGo()
    {
        GD.Print("-- what a craft leaves behind --");
        HashSet<ulong> shapes = new(), bodies = new();
        var known = new List<(string What, WeakReference It)>();
        foreach (int x in Made(shapes, bodies, known)) yield return x;
        int Left(HashSet<ulong> of) => of.Count(GodotObject.IsInstanceIdValid);
        Check(shapes.Count > 20 && bodies.Count == 3 && Left(shapes) + Left(bodies) == 0,
            $"a craft taken out of the world leaves none of its shapes and bodies in the engine ({shapes.Count} shapes and {bodies.Count} bodies made for it, with a block set and one taken off; {Left(shapes)} and {Left(bodies)} left)");
        // (What this process still knows of it, once its memory is swept: told, not asked. The engine's part is what is asked.)
        for (int i = 0; i < 30 && known.Any(k => k.It.IsAlive); i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            yield return 0;
        }
        GD.Print($"  (known to somebody still, its memory swept: {(known.Any(k => k.It.IsAlive) ? string.Join(", ", known.Where(k => k.It.IsAlive).Select(k => k.What)) : "nothing of it")})");
    }

    /// <summary>The craft's whole life, by itself so that nothing of it is held on to: what was made for it is told by its number alone.</summary>
    IEnumerable<int> Made(HashSet<ulong> shapes, HashSet<ulong> bodies, List<(string, WeakReference)> known)
    {
        void Count(Vessel v)
        {
            foreach (HullShape s in Shapes(v).All.Concat(v.Cabin.Shapes.All)) shapes.Add(s.Shape.GetInstanceId());
            bodies.Add(v.Node.GetInstanceId());
            bodies.Add(v.Cabin.Cabin.GetInstanceId());
            foreach (HullCopy c in Shapes(v).Copies) bodies.Add(c.Node.GetInstanceId());
        }
        var me = Play.Game.Survivor;
        Vessel v = Vessel.Spawn(Zone, Booth(out _, out _), (_site + Vector3.Up * 60f).ToNumerics(), 0f, landed: true);
        PutIn(v, _bay);
        foreach (int x in For(1f)) yield return x;
        me.Sit(v);
        for (int i = 0; i < 60 && CopyIn(v, null) is not { Whole: true }; i++) yield return 0;
        known.AddRange(new (string, object)[] { ("the vessel", v), ("its structure", v.Structure), ("its body", v.Body), ("its shapes", v.HullShapes), ("its binding", v.Binding), ("its cabin", v.Cabin) }.Select(k => (k.Item1, new WeakReference(k.Item2))));
        Count(v);
        Building.Place(v.Structure, new Int3(-2, 5, 0), Building.Make(v.Structure, Cat.Type("iron-plated")), Claim.None);
        v.ApplyEdits();
        Count(v);
        v.Structure.Clear(new Int3(1, 4, 0));
        v.ApplyEdits();
        Count(v);
        me.StandUp();
        me.PlaceOutside((_site + new Vector3(0f, 0.5f, 26f)).ToNumerics());
        Zone.Remove(v);
        foreach (int x in For(0.3f)) yield return x;
    }

    // ---- The daylight ----------------------------------------------------------------------------------

    /// <summary>In a shut cabin it is dark; the craft put down elsewhere, it is dark there and light where it stood. No door moved and no block changed.</summary>
    IEnumerable<int> Daylight()
    {
        GD.Print("-- the daylight --");
        Zone.Remove(_bay);
        Vessel v = Vessel.Spawn(Zone, Booth(out _, out _), (_site + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        Vector3 step = new(0f, 0f, -20f), stood = v.Body.WorldPoint(new N.Vector3(0f, 2f * v.Structure.Grid.CellSize, 0f)).ToGodot();
        foreach (int x in For(3f)) yield return x;
        float under = Zone.Light.Openness(stood), beside = Zone.Light.Openness(stood + step);
        v.Controller.PlaceLanded(v.Body, v.Body.InParentPosition + step.ToNumerics(), MathX.Heading(v.Body.InParentRotation));
        v.Binding.Teleport();
        foreach (int x in For(3f)) yield return x;
        float then = Zone.Light.Openness(stood), there = Zone.Light.Openness(stood + step);
        Check(under < 0.3f && beside > 0.7f && then > 0.7f && there < 0.3f, $"a craft put down elsewhere takes its dark along: where it stood the daylight is back (in it {under:F2}, then {then:F2}; there {beside:F2}, then {there:F2})");
        Zone.Remove(v);
        foreach (int x in For(0.3f)) yield return x;
    }
}

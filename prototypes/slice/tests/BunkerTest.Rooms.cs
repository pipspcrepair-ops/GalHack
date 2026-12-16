using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The bunker's rooms, read off its structure as it stands: what each holds can be got to and used, its generator well off the
/// doorways and the sleepers, its bunks and its table made to every size of body, and all of it walked through doors opened by hand.
/// </summary>
public partial class BunkerTest
{
    /// <summary>The floor's cells (over the floor blocks) a person walks from the pods, each with the cell it is come to from: every room, through its side doorways.</summary>
    Dictionary<Int3, Int3> Walkable()
    {
        Structure s = Ruin.Structure;
        bool Open(Int3 c) => !s.TryGet(c, out Block b) || s.TypeOf(b) is var t && (t.Collide == Collide.None || t.IsDoor);
        bool Inside(Int3 c) => BuriedPlan.Rooms.Any(r => r.Holds(c.X, c.Z)) || BuriedPlan.Doors.Any(d => d != BuriedPlan.Out && d.Holds(c.X, c.Z));
        var start = new Int3(BuriedPlan.Pods[0], 1, BuriedPlan.PodZ - 1);
        var came = new Dictionary<Int3, Int3> { [start] = start };
        var todo = new Queue<Int3>(came.Keys);
        while (todo.TryDequeue(out Int3 c))
            foreach (Int3 n in new[] { Int3.UnitX, -Int3.UnitX, Int3.UnitZ, -Int3.UnitZ }.Select(d => c + d))
                if (Inside(n) && !came.ContainsKey(n) && Open(n) && Open(n + Int3.UnitY) && !Open(n - Int3.UnitY)) { came[n] = c; todo.Enqueue(n); }
        return came;
    }

    /// <summary>The cells of the door in one of its doorways.</summary>
    IEnumerable<Int3> DoorCells(BuriedPlan.Doorway d)
    {
        Int3 at = Game.Bunker.DoorIn(d);
        Ruin.Structure.TryGet(at, out Block door);
        return Ruin.Structure.CellsOf(at, door);
    }

    static string Where(Int3 c) => Array.FindIndex(BuriedPlan.Rooms, r => r.Holds(c.X, c.Z)) is >= 0 and int i ? $"room {i + 1}" : "a doorway";

    /// <summary>Between two blocks' nearest sides, across the floor, m.</summary>
    static float Apart(IEnumerable<Int3> a, IEnumerable<Int3> b) =>
        a.SelectMany(p => b.Select(q => new Vector2(Math.Max(Math.Abs(p.X - q.X) - 1, 0), Math.Max(Math.Abs(p.Z - q.Z) - 1, 0)).Length())).Min();

    /// <summary>Its furniture and devices as they stand: each used from floor a person can get to, its generator 3 m and more from the doorway to it and 5 m and more from the pods.</summary>
    void Laid()
    {
        Structure s = Ruin.Structure;
        var floor = Walkable();
        Check(BuriedPlan.Rooms.All(r => floor.Keys.Any(c => r.Holds(c.X, c.Z))), $"a person walks from the pods into each of its {BuriedPlan.Rooms.Length} rooms ({string.Join(", ", floor.Keys.GroupBy(Where).Select(g => $"{g.Count()} cells of {g.Key}"))})");
        var used = new List<string>();
        var blocked = new List<string>();
        foreach (var (at, b) in s.Blocks().OrderBy(q => q.pos.X).ThenBy(q => q.pos.Z).ToList())
        {
            BlockType t = s.TypeOf(b);
            if (t.IsArmor || t.IsCore || t.IsDoor || t.Function is "light" or "rug" or "solar") continue;
            var cells = s.CellsOf(at, b).ToList();
            // Used from its front, all of it (a bunk's side, a locker's door); a table and a seat from any side a person comes to.
            bool any = t.Function is "table" or "seat";
            var ways = any ? new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ } : (t.Living?.Use ?? new[] { s.LookOf(b).Front ?? Dir.NegZ }).Select(u => Orientations.ToWorld(b.Rot, u)).ToArray();
            var from = ways.SelectMany(d => cells.Select(c => c + d.Vec())).Where(c => !cells.Contains(c)).ToList();
            bool Reached(Int3 c) => floor.ContainsKey(new Int3(c.X, 1, c.Z)) && (!s.TryGet(c, out Block over) || s.TypeOf(over).Collide == Collide.None);
            bool ok = any ? from.Any(Reached) || t.Function == "table" && from.Any(c => s.TryGet(c, out Block o) && s.TypeOf(o).Function == "seat") : from.All(Reached);
            (ok ? used : blocked).Add($"{t.Id} {at}");
        }
        Check(blocked.Count == 0 && used.Count >= 4 + 4 + 1 + 3 + 4 + 5, $"each of its {used.Count} devices, lockers and pieces of furniture is used from floor a person gets to{(blocked.Count == 0 ? "" : $"; blocked: {string.Join(", ", blocked)}")}");

        IEnumerable<Int3> Cells(string function) => s.Blocks().Where(q => s.TypeOf(q.block).Function == function).SelectMany(q => s.CellsOf(q.pos, q.block));
        float door = Apart(Cells("generator"), DoorCells(BuriedPlan.ToGenerator)), pod = Apart(Cells("generator"), Cells("cryopod"));
        Check(door >= 3f && pod >= 5f, $"its generator stands {door:F1} m from the doorway to it (3 at least) and {pod:F1} m from the nearest pod (5 at least)");
    }

    /// <summary>
    /// Every size of body (<see cref="SeatedTest.Bodies"/>: the people code's smallest, biggest and bulkiest, and some as it rolls them)
    /// walks the floor to every bunk and the table (a tail's fit on a seat is SeatedTest's), sits at it in each seat and lies on each bunk, no part of them in anything.
    /// </summary>
    void Bodies()
    {
        Structure s = Ruin.Structure;
        var floor = Walkable();
        var solid = s.Blocks().Where(q => s.TypeOf(q.block) is var t && t.Collide != Collide.None && !t.IsDoor && !(t.IsCore)).Select(q => (q.pos, q.block)).ToList();
        var parts = solid.SelectMany(q => s.LookOf(q.block).Parts.Select(p => (q.pos, Name: s.TypeOf(q.block).Id, Box: SeatedTest.PartBox(s, q.pos, q.block, p)))).ToList();
        var walls = new PartSet();
        foreach (var (pos, _, box) in parts) walls.AddBox(box.Position, box.End, pos.GetHashCode());
        var seats = solid.Where(q => s.TypeOf(q.block).Function == "seat").ToList();
        var beds = solid.Where(q => s.TypeOf(q.block).Function == "bed").ToList();
        Check(seats.Count == 2 && beds.Count == 4, $"its bunks' room has {beds.Count} bunks and {seats.Count} seats");
        foreach (Species body in SeatedTest.Bodies(Rolled).Where(b => string.IsNullOrEmpty(b.Figure.Folk?.Tail)))
        {
            Sitter who = Sitter.Of(body);
            foreach (var (pos, block) in seats)
            {
                var near = solid.Where(q => q.pos != pos && s.CellsOf(q.pos, q.block).Any(c => (c - pos) is var d && Math.Abs(d.X) <= 1 && Math.Abs(d.Z) <= 2 && d.Y is >= 0 and <= 1)).ToArray();
                SeatedTest.Seat(s, pos, block, who, $"{body.Id} at the bunker's table, seat {pos}", near);
            }
            var lain = new List<string>();
            var into = new List<string>();
            foreach (var (pos, block) in beds)
            {
                var (put, tris, _) = Lain(s, pos, block, who);
                var hit = parts.Where(p => tris.Any(t => Sitter.Into(t, p.Box))).Select(p => $"{p.Name} {p.pos}").Distinct().ToList();
                lain.Add(put);
                if (hit.Count > 0) into.Add($"{pos}: in {string.Join(", ", hit)}");
            }
            Check(into.Count == 0, $"{body.Id} ({body.Figure.Height:F2} m) lies on each of the {beds.Count} bunks, no part of them in anything ({string.Join("; ", lain)}{(into.Count == 0 ? "" : $"; {string.Join("; ", into)}")})");
            // Walking: the room a person of the world takes as they walk (PlaceParts.PersonRadius), and as tall as this one stands.
            who.Rig.Drive(new Gesture());
            float tall = who.Triangles().SelectMany(t => t).Max(v => v.Y);
            Vector3 On(Int3 c) => new(c.X, c.Y - 0.5f + 0.01f, c.Z);
            var stuck = floor.Where(f => f.Key != f.Value && !walls.Sweep(On(f.Value), On(f.Key), PlaceParts.PersonRadius, tall)).Select(f => $"{f.Value} to {f.Key}").ToList();
            Check(stuck.Count == 0, $"{body.Id} ({tall:F2} m tall) walks to all {floor.Count} cells of its floor clear of everything{(stuck.Count == 0 ? "" : $"; not {string.Join(", ", stuck.Take(4))}")}");
        }
    }

    /// <summary>A body lain on a bunk as the people sleep (their rig's lying pose), on its back on the mattress, its head to the end away from the rungs, as far up it as it goes: how it lies, its drawn triangles in the structure's frame, and the body's place in it.</summary>
    static (string How, List<Vector3[]> Tris, Transform3D Place) Lain(Structure s, Int3 at, Block bed, Sitter who)
    {
        var mattress = s.LookOf(bed).Parts.Select(p => SeatedTest.PartBox(s, at, bed, p)).Where(b => b.Size.Z > 1.7f && b.Size.X > 0.7f).MaxBy(b => b.End.Y);
        who.Rig.Drive(new Gesture { Down = 1f });
        var round = new Basis(Vector3.Left, Vector3.Up, Vector3.Forward); // (its feet toward +z)
        var lain = who.Triangles().Select(t => t.Select(v => round * v).ToArray()).ToList();
        var all = lain.SelectMany(t => t).ToList();
        Vector3 lo = all.Aggregate((a, b) => a.Min(b)), hi = all.Aggregate((a, b) => a.Max(b));
        var move = new Vector3(mattress.GetCenter().X - (lo.X + hi.X) * 0.5f, mattress.End.Y + 0.001f - lo.Y, mattress.Position.Z - lo.Z);
        return ($"{at}: {hi.X - lo.X:F2} m across, {hi.Z - lo.Z:F2} long on {mattress.Size.Z:F2}, {hi.Y - lo.Y:F2} high", lain.Select(t => t.Select(v => v + move).ToArray()).ToList(), new Transform3D(round, move));
    }

    /// <summary>Every doorway of the bunker's opened by hand from both sides.</summary>
    IEnumerable<int> Doors(string label = "", Action each = null)
    {
        foreach (BuriedPlan.Doorway d in BuriedPlan.Doors)
            foreach (int x in Play.DoorBothSides((ok, what) => Check(ok, what), label, d)) { each?.Invoke(); yield return x; }
    }

    /// <summary>The sleeper walks onto every cell of its floor a person gets to, room by room through the doors as they open, and breathes full, warm air in each.</summary>
    IEnumerable<int> Walked(string label = "")
    {
        var came = Walkable();
        var off = new List<string>();
        var thin = new List<string>();
        int jumps = Play.Drive.StairJumps;
        // Down each branch of the flood and back up it: every step from a cell to the one beside it.
        var next = came.Where(c => c.Key != c.Value).ToLookup(c => c.Value, c => c.Key);
        IEnumerable<Int3> Tour(Int3 c)
        {
            yield return c;
            foreach (Int3 n in next[c].OrderBy(n => n.X).ThenBy(n => n.Z))
            {
                foreach (Int3 t in Tour(n)) yield return t;
                yield return c;
            }
        }
        foreach (Int3 c in Tour(came.First(q => q.Key == q.Value).Key).ToList())
        {
            Vector3 to = Game.Bunker.At(new Vector3(c.X, BuriedPlan.Floor, c.Z));
            foreach (int x in Play.Drive.WalkTo(to, 0.3f, 6f, sprint: false, dig: false, hop: false)) yield return x;
            if (Game.Survivor.WorldFeet.DistanceTo(to) > 0.45f) off.Add($"{c} ({Game.Survivor.WorldFeet.DistanceTo(to):F2} m off)");
            if (!FullAndWarm) thin.Add($"{c} ({Air()})");
        }
        Check(off.Count == 0, $"{label}the sleeper walks onto all {came.Count} cells of its rooms' floor a person gets to, its doors opening as they come{(off.Count == 0 ? "" : $"; not {string.Join(", ", off.Distinct().Take(6))}")}");
        Check(thin.Count == 0, $"{label}and breathes its Life Support's air, full and warm, in every one{(thin.Count == 0 ? "" : $"; not at {string.Join(", ", thin.Take(6))}")}");
    }
}

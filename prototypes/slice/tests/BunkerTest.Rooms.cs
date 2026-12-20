using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using Slice.Start;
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
        bool Open(Int3 c) => Room(s, c) || s.TryGet(c, out Block b) && s.TypeOf(b).IsDoor;
        bool Inside(Int3 c) => BuriedPlan.Rooms.Any(r => r.Holds(c.X, c.Z)) || BuriedPlan.Doors.Any(d => d != BuriedPlan.Out && d.Holds(c.X, c.Z));
        var start = new Int3(BuriedPlan.Pods[0], 1, BuriedPlan.PodFront);
        var came = new Dictionary<Int3, Int3> { [start] = start };
        var todo = new Queue<Int3>(came.Keys);
        while (todo.TryDequeue(out Int3 c))
            foreach (Int3 n in new[] { Int3.UnitX, -Int3.UnitX, Int3.UnitZ, -Int3.UnitZ }.Select(d => c + d))
                if (Inside(n) && !came.ContainsKey(n) && Open(n) && Open(n + Int3.UnitY) && !Open(n - Int3.UnitY)) { came[n] = c; todo.Enqueue(n); }
        return came;
    }

    /// <summary>A body has room in a cell: it is empty, or its block is none a body meets, or only keeps it clear (before a cryopod).</summary>
    static bool Room(Structure s, Int3 c) => !s.TryGet(c, out Block b) || s.TypeOf(b).Collide == Collide.None || s.Catalogue.KeptClear(b);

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
            bool Reached(Int3 c) => floor.ContainsKey(new Int3(c.X, 1, c.Z)) && Room(s, c);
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
        // Its walls, floors and roof too: a plain block has no parts of its own, it fills its cell.
        parts.AddRange(solid.Where(q => s.TypeOf(q.block).IsArmor && s.ShapeOf(q.block).IsCube).Select(q => (q.pos, s.TypeOf(q.block).Id, new Aabb(new Vector3(q.pos.X, q.pos.Y, q.pos.Z) - Vector3.One * 0.5f, Vector3.One))));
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

    /// <summary>Its ceiling lights, the same about the centre lines of the room they hang in, the stairs' across the well.</summary>
    void Centred()
    {
        Structure s = Ruin.Structure;
        var lights = s.Blocks().Where(q => s.TypeOf(q.block).IsLight).Select(q => q.pos).ToList();
        var all = new List<(string Where, List<Int3> At, Func<Int3, Int3> Mirror)>();
        foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
            all.Add(($"x {r.X0}..{r.X1}", lights.Where(p => r.Holds(p.X, p.Z)).ToList(), p => new Int3(r.X0 + r.X1 - p.X, p.Y, r.Z0 + r.Z1 - p.Z)));
        all.Add(("stairs", lights.Where(p => p.Z < BuriedPlan.WellZ).ToList(), p => new Int3(BuriedPlan.WellLo + BuriedPlan.WellHi - p.X, p.Y, p.Z)));
        // Across and along each by itself, so a room's lights are the same either side of both its centre lines.
        bool Even(List<Int3> at, Func<Int3, Int3> mirror) => at.Count > 0 && at.All(p => mirror(p) is var m && at.Contains(new Int3(m.X, p.Y, p.Z)) && at.Contains(new Int3(p.X, p.Y, m.Z)));
        Check(all.Sum(a => a.At.Count) == lights.Count && all.All(a => Even(a.At, a.Mirror)), $"every room's ceiling lights stand the same about its centre lines, the stairs' across the well ({string.Join("; ", all.Select(a => $"{a.Where}: {string.Join(", ", a.At)}"))})");
    }

    /// <summary>Every light that burns in it is one of its lit light blocks', each in its block's own colour, and only while it has power; its pods' own glow aside.</summary>
    void Lit(string label = "")
    {
        Structure s = Ruin.Structure;
        bool OfPod(Node n) => n != null && n != Ruin.Node && (n is CryoPod || OfPod(n.GetParent()));
        var burning = Ruin.Node.FindChildren("*", nameof(Light3D), true, false).Cast<Light3D>().Where(l => !l.IsQueuedForDeletion() && l.IsVisibleInTree() && l.LightEnergy > 0f && !OfPod(l)).ToList();
        var blocks = s.Blocks().Where(q => s.TypeOf(q.block).IsLight && !q.block.Off).Select(q => q.pos).ToList();
        Vector3 In(Node3D n) => Ruin.Node.ToLocal(n.GlobalPosition);
        var stray = burning.Where(l => !blocks.Any(b => In(l).DistanceTo(new Vector3(b.X, b.Y, b.Z)) < 0.7f && l.LightColor.IsEqualApprox(ChunkMesher.Rgb(s.LightAt(b).Color)))).Select(l => $"{l.Name} at {In(l)}").ToList();
        Check(blocks.Count == 8 && stray.Count == 0 && burning.Count == (Ruin.Powered ? blocks.Count : 0),
            $"{label}{(Ruin.Powered ? "its power on, each of its" : "its power gone, none of its")} {blocks.Count} light blocks burns, and no other light does ({burning.Count} burning{(stray.Count == 0 ? "" : $"; of no block: {string.Join(", ", stray)}")})");
    }

    /// <summary>The dust lies on the whole of every room's bare floor, on top of it, under no wall and through nothing, in clear view of someone standing in the room.</summary>
    void Dusty()
    {
        Structure s = Ruin.Structure;
        var bare = BuriedPlan.Rooms.SelectMany(r => r.Cells()).Select(c => new Int3(c.X, 1, c.Z)).Where(c => !s.TryGet(c, out Block b) || s.Catalogue.KeptClear(b)).ToHashSet();
        var sheets = Ruin.Node.FindChildren("Dust", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().ToList();
        var faces = sheets.SelectMany(m => Sitter.Faces(m.Mesh, Ruin.Node.GlobalTransform.AffineInverse() * m.GlobalTransform)).ToList();
        var under = faces.Select(t => (t[0] + t[1] + t[2]) / 3f).Select(c => new Int3(Mathf.RoundToInt(c.X), 1, Mathf.RoundToInt(c.Z))).ToList();
        float area = faces.Sum(t => (t[1] - t[0]).Cross(t[2] - t[0]).Length() * 0.5f);
        float low = faces.SelectMany(t => t).Min(v => v.Y) - BuriedPlan.Floor, high = faces.SelectMany(t => t).Max(v => v.Y) - BuriedPlan.Floor;
        Check(bare.SetEquals(under) && MathF.Abs(area - bare.Count) < 0.01f, $"the dust lies on all {bare.Count} bare cells of its rooms' floor and nowhere else ({under.Distinct().Count()} cells, {area:F1} m²)");
        Check(low >= 0.002f && high < 0.02f, $"and on top of the floor, {low * 1000:F1} to {high * 1000:F1} mm over it");
        var space = Ruin.Node.GetWorld3D().DirectSpaceState;
        var seen = new List<string>();
        float least = 1f;
        foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
        {
            var mine = bare.Where(c => r.Holds(c.X, c.Z)).ToList();
            // From over the bare floor cell nearest the room's middle, at a standing eye's height.
            Int3 stand = mine.MinBy(c => new Vector2(c.X - (r.X0 + r.X1) * 0.5f, c.Z - (r.Z0 + r.Z1) * 0.5f).LengthSquared());
            Vector3 eye = Game.Bunker.At(new Vector3(stand.X, BuriedPlan.Floor + 1.6f, stand.Z));
            int clear = mine.Count(c => space.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, Game.Bunker.At(new Vector3(c.X, BuriedPlan.Floor + high + 0.01f, c.Z)))).Count == 0);
            seen.Add($"{clear} of {mine.Count}");
            least = MathF.Min(least, clear / (float)mine.Count);
        }
        Check(least > 0.6f && faces.All(t => (t[2] - t[0]).Cross(t[1] - t[0]).Y > 0f), $"and it faces up, seen from a standing eye in each room: {string.Join(", ", seen)} of its cells in clear view");
    }

    /// <summary>A body lain on a bunk as the people sleep (their rig's lying pose), on its back on the mattress, its head to the end away from the rungs, as far up past it as keeps the longest body's feet in the bed's own cells: how it lies, its drawn triangles in the structure's frame, and the body's place in it.</summary>
    static (string How, List<Vector3[]> Tris, Transform3D Place) Lain(Structure s, Int3 at, Block bed, Sitter who)
    {
        var mattress = s.LookOf(bed).Parts.Select(p => SeatedTest.PartBox(s, at, bed, p)).Where(b => b.Size.Z > 1.7f && b.Size.X > 0.7f).MaxBy(b => b.End.Y);
        who.Rig.Drive(new Gesture { Down = 1f });
        var round = new Basis(Vector3.Left, Vector3.Up, Vector3.Forward); // (its feet toward +z)
        var lain = who.Triangles().Select(t => t.Select(v => round * v).ToArray()).ToList();
        var all = lain.SelectMany(t => t).ToList();
        Vector3 lo = all.Aggregate((a, b) => a.Min(b)), hi = all.Aggregate((a, b) => a.Max(b));
        var move = new Vector3(mattress.GetCenter().X - (lo.X + hi.X) * 0.5f, mattress.End.Y + 0.001f - lo.Y, MathF.Min(mattress.Position.Z, mattress.GetCenter().Z + 1f - (hi.Z - lo.Z)) - lo.Z);
        return ($"{at}: {hi.X - lo.X:F2} m across, {hi.Z - lo.Z:F2} long on {mattress.Size.Z:F2}, {hi.Y - lo.Y:F2} high", lain.Select(t => t.Select(v => v + move).ToArray()).ToList(), new Transform3D(round, move));
    }

    /// <summary>Every doorway of the bunker's opened by hand from both sides.</summary>
    IEnumerable<int> Doors(Action each = null)
    {
        foreach (BuriedPlan.Doorway d in BuriedPlan.Doors)
            foreach (int x in Play.DoorBothSides((ok, what) => Check(ok, what), "", d)) { each?.Invoke(); yield return x; }
    }

    /// <summary>The sleeper walks onto every cell of its floor a person gets to, room by room through the doors as they open.</summary>
    IEnumerable<int> Walked()
    {
        var came = Walkable();
        var off = new List<string>();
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
        }
        Check(off.Count == 0, $"the sleeper walks onto all {came.Count} cells of its rooms' floor a person gets to, its doors opening as they come{(off.Count == 0 ? "" : $"; not {string.Join(", ", off.Distinct().Take(6))}")}");
    }
}

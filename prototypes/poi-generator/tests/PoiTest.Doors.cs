using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PoiGenerator.Gen;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PoiGenerator;

public partial class PoiTest
{
    /// <summary>
    /// The one door, in every family (houses have their own stricter check): on fresh seeds, turned every way, at
    /// every tech level, each doorway a person walks through and each way in is <see cref="DoorSize"/>'s door, 2 m
    /// wide and as tall exactly under its head (one large block); for 2 m either side of it nothing comes lower than its head, and
    /// out of doors nothing lower than its head and a metre more. Every opening a person can reach between two
    /// walls (a gap, a mouth with no door) is at least the door's height clear. Hatches you climb through are not doors.
    /// </summary>
    void Doors()
    {
        var rand = Rolls.Of(nameof(Doors));
        int places = 0, doors = 0, offSize = 0, noHead = 0, inWay = 0, low = 0, failed = 0, outlined = 0;
        string first = "";
        var byFamily = new Dictionary<string, int>();
        void Note(string fam, string s)
        {
            byFamily[fam] = byFamily.GetValueOrDefault(fam) + 1;
            if (byFamily[fam] <= 2) GD.Print($"      {fam}: {s}");
            if (first.Length == 0) first = $" (first: {fam}: {s})";
        }
        // "-- --doors=family,family" looks at just those, more often (a plan being fixed).
        string[]? only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--doors="))?["--doors=".Length..].Split(',');
        Layout? layout0 = null;
        string Room(Int3 c) => layout0?.Modules.FirstOrDefault(m => m.Cells.Contains(c)) is { } m ? $"{m.Purpose}/{m.Kind}" : "no room";
        foreach (FamilyDef f in _lib.Laid.Where(f => f.Id != "flavour_house" && (only == null || only.Contains(f.Id))))
            for (int k = 0; k < (only == null ? 4 : 12); k++)
            {
                Layout layout;
                int variant = rand.Next(f.Variants.Count);
                try { layout = PoiFactory.BuildLayout(_lib, f, variant, f.Rarity, (ulong)rand.NextInt64(), new LayoutHints(Dirs.Horizontal[rand.Next(4)], (TechLevel)rand.Next(3))); }
                catch (Exception e) { failed++; Note(f.Id, $"no layout: {e.Message}"); continue; }
                places++;
                layout0 = layout;
                var g = layout.Blocks;
                string name = $"{f.Id} '{f.Variants[variant].Name}'";
                // Which cells are a room's: the far side of a door that is no room's is out of doors.
                var indoors = new HashSet<Int3>(layout.Modules.Where(m => m.Kind != ModuleKind.Outdoor).SelectMany(m => m.Cells));
                var rooms = new HashSet<Int3>(layout.Modules.SelectMany(m => m.Cells));
                bool Hard(Int3 c) => g.Get(c) is var b && BlockInfo.Collides(b.Type) && b.Role != Role.Traverse && !BlockInfo.IsSlope(b.Type);
                int Clear(Int3 c, int max) { int n = 0; while (n < max && !BlockInfo.Collides(g.Get(c + Int3.Up * n).Type)) n++; return n; }
                var blast = layout.Extras.BlastDoors;
                var ways = layout.Doorways.Select((d, i) => (d, i)).Where(x => x.d.Facing.IsHorizontal() && x.d.Cells.Count > 0)
                    .Select(x => (x.d.Cells, x.d.Facing, Exit: false, Danger: x.d.Hazard || blast.Contains(x.i))).ToList();
                if (layout.ExitCells.Count > 0) ways.Add((layout.ExitCells, layout.EntranceFacing, Exit: true, Danger: false));
                foreach (var (cells, facing, exit, danger) in ways)
                {
                    doors++;
                    Int3 lo = cells.Aggregate(Int3.Min), hi = cells.Aggregate(Int3.Max);
                    int wide = Math.Max(hi.X - lo.X, hi.Z - lo.Z) + 1, tall = hi.Y - lo.Y + 1;
                    var feet = cells.Where(c => c.Y == lo.Y).ToList();
                    // The opening as built: clear from the sill up to the head, the head solid.
                    int open = feet.Select(c => { int n = 0; while (n < 8 && !BlockInfo.Collides(g.Get(c + Int3.Up * n).Type)) n++; return n; }).Min();
                    if (wide != DoorSize.Wide || tall != DoorSize.Tall) { offSize++; Note(f.Id, $"{name}: a {(exit ? "way in" : "door")} {wide} m wide and {tall} m tall at {lo}"); }
                    else if (open != DoorSize.Tall) { noHead++; Note(f.Id, $"{name}: a {(exit ? "way in" : "door")} {open} m clear under its head at {lo}"); }
                    // No person's door outlined in hazard yellow: not its jambs, not its head (a dangerous one wears stripes on its own door).
                    Int3 alongWall = facing.RotateCw(1).Vec();
                    // An outline rings the door: two of its jambs and its head in a hazard colour the wall doesn't wear further
                    // off (a sandstone wall beside a door is no frame).
                    bool Ringed(Int3 c, Int3 beyond) => !cells.Contains(c) && g.Get(c) is { Role: Role.Wall } w && Facade.IsHazard(w.Color) && g.Get(beyond).Color != w.Color;
                    var marks = new[]
                    {
                        cells.Where(c => Ringed(c + alongWall, c + alongWall * 4)).Select(c => (Int3?)(c + alongWall)).FirstOrDefault(),
                        cells.Where(c => Ringed(c - alongWall, c - alongWall * 4)).Select(c => (Int3?)(c - alongWall)).FirstOrDefault(),
                        cells.Where(c => Ringed(c + Int3.Up, c + Int3.Up * 3)).Select(c => (Int3?)(c + Int3.Up)).FirstOrDefault(),
                    }.Where(c => c != null).Select(c => c!.Value).ToList();
                    if (!danger && marks.Count >= 2) { outlined++; Note(f.Id, $"{name}: a {(exit ? "way in" : "door")} outlined in {g.Get(marks[0]).Color} at {marks[0]}"); }
                    // Either side, past the wall's own thickness (the cells still under the door's head): nothing hangs lower than
                    // the head over the way, out of doors nothing lower than the head and a metre more. A wall or a machine standing
                    // on the floor doesn't hang: only what has clear floor under it counts.
                    foreach (Dir side in new[] { facing, facing.Opposite() })
                    {
                        Int3 o = side.Vec();
                        bool InWall(Int3 c) => !rooms.Contains(c) && Clear(c, 8) == DoorSize.Tall && g.Get(c + Int3.Up * DoorSize.Tall).Role == Role.Wall;
                        int through = 0;
                        while (through < 2 && feet.All(c => InWall(c + o * (through + 1)))) through++;
                        bool outside = exit ? side == facing : feet.All(c => !indoors.Contains(c + o * (through + 1)) && !indoors.Contains(c + o * (through + DoorSize.Approach)));
                        int over = outside ? DoorSize.Headroom : DoorSize.Tall;
                        Int3? hit = null;
                        int at = 0;
                        foreach (Int3 c in feet)
                            for (int d = through + 1; d <= through + DoorSize.Approach && hit == null; d++)
                            {
                                Int3 col = c + o * d;
                                if (Hard(col)) continue;
                                for (int y = 1; y < over && hit == null; y++)
                                    if (Hard(col + Int3.Up * y)) { hit = col + Int3.Up * y; at = d - through; }
                            }
                        if (hit is Int3 h) { inWay++; Note(f.Id, $"{name}: {g.Get(h)} {h.Y - lo.Y} m up and {at} m {(outside ? "out of doors" : "inside")} in front of the {(exit ? "way in" : "door")} at {lo} facing {side}, from {Room(feet[0] - o)} to {Room(feet[0] + o * (through + DoorSize.Approach))}"); }
                    }
                }
                // Openings with no door: a reachable cell in a gap one or two wide through a wall, its jambs wall up to the head, the
                // head a lintel with higher ground either side of it (a way through the wall, not a low room), clear to the door's height.
                var nav = new NavGrid(g, layout.Occupied, layout.Extras.Lifts, layout.Extras.InSpace);
                bool Jamb(Int3 c, int up) => Enumerable.Range(0, up + 1).All(k => g.Get(c + Int3.Up * k) is { Role: Role.Wall } w && BlockInfo.IsFullCube(w.Type));
                foreach (Int3 c in nav.Reachable(layout.EntranceCell))
                {
                    if (!nav.Standable(c) || nav.RampAt(c, out _) || nav.LadderAt(c)) continue;
                    int clear = Clear(c, DoorSize.Tall);
                    if (clear >= DoorSize.Tall || g.Get(c + Int3.Up * clear).Role is not (Role.Wall or Role.Roof)) continue;
                    bool gap = false;
                    string why = "";
                    foreach (Dir a in new[] { Dir.East, Dir.South })
                    {
                        Int3 v = a.Vec(), across = a.RotateCw(1).Vec();
                        bool jambs = Jamb(c + v, clear) && Jamb(c - v, clear) || Jamb(c + v, clear) && !Jamb(c - v, 0) && Jamb(c - v * 2, clear) || Jamb(c - v, clear) && !Jamb(c + v, 0) && Jamb(c + v * 2, clear);
                        bool Higher(int s) => Enumerable.Range(1, 3).Any(k => nav.Standable(c + across * (s * k)) && Clear(c + across * (s * k), DoorSize.Tall) > clear);
                        if (jambs && Higher(1) && Higher(-1)) { gap = true; why = $"jambs {a}: {g.Get(c + v)} / {g.Get(c - v)} / {g.Get(c + v * 2)} / {g.Get(c - v * 2)}; houses {string.Join(",", layout.Extras.Homes.Select(h => h.Silhouette))}"; }
                    }
                    if (gap) { low++; Note(f.Id, $"{name}: an opening {clear} m clear at {c} under {g.Get(c + Int3.Up * clear)}, in {Room(c)}; {why}"); break; }
                }
            }
        foreach (var (fam, n) in byFamily.OrderByDescending(x => x.Value).Take(16)) GD.Print($"      {n} x {fam}");
        Check(failed == 0 && offSize == 0 && noHead == 0, $"every door and way in is the standard {DoorSize.Wide} by {DoorSize.Tall} m door under a solid head: {doors} in {places} places, {offSize} another size, {noHead} not {DoorSize.Tall} m clear, {failed} places not laid out{first}");
        Check(outlined == 0, $"no person's door is outlined in hazard yellow or gold: {outlined} outlined{first}");
        Check(inWay == 0, $"nothing comes lower than a door's head for {DoorSize.Approach} m either side of it, nor lower than {DoorSize.Headroom} m out of doors: {inWay} in the way{first}");
        Check(low == 0, $"every opening a person can reach between two walls is {DoorSize.Tall} m clear: {low} places with a lower one{first}");
    }

    /// <summary>
    /// Nothing hangs in an opening without collision. Every family, on fresh seeds in the states you find it in, meshed
    /// as you walk into it (<see cref="WalkableMesh"/>): whatever is drawn in a doorway above its sill, its collision
    /// holds there too. A door block never collides, so a leaf the mesher drew there (a shut door, or the top of a
    /// jammed one hanging into the opening) was a panel you walked straight through; the plain planet options still
    /// draw them, and are counted to show it.
    /// </summary>
    void DoorwaySolids()
    {
        var rand = Rolls.Of(nameof(DoorwaySolids));
        int places = 0, doorways = 0, loose = 0, old = 0;
        string first = "";
        var kinds = new Dictionary<string, int>();
        // Drawn triangles inside a doorway cell above its sill, with no collision triangle inside that cell.
        int Loose(PoiInstance inst, MeshOptions o, ref string note)
        {
            var doors = new Dictionary<Int3, int>();
            foreach (var cells in inst.Layout.Doorways.Select(d => d.Cells).Append(inst.Layout.ExitCells).Where(c => c.Count > 0))
            {
                int sill = cells.Min(c => c.Y);
                foreach (Int3 c in cells) doors[c] = sill;
            }
            if (doors.Count == 0) return 0;
            static (Int3 Cell, float X, float Y, float Z) At(List<float> p, int a, int b, int c)
            {
                float x = (p[a * 3] + p[b * 3] + p[c * 3]) / 3f, y = (p[a * 3 + 1] + p[b * 3 + 1] + p[c * 3 + 1]) / 3f, z = (p[a * 3 + 2] + p[b * 3 + 2] + p[c * 3 + 2]) / 3f;
                var cell = new Int3((int)MathF.Floor(x), (int)MathF.Floor(y), (int)MathF.Floor(z));
                return (cell, x - cell.X, y - cell.Y, z - cell.Z);
            }
            static bool Inside(float fx, float fy, float fz, float m) => fx > m && fx < 1 - m && fy > m && fy < 1 - m && fz > m && fz < 1 - m;
            var solid = new HashSet<Int3>();
            var drawn = new Dictionary<Int3, int>();
            foreach (ChunkMesh ch in Mesher.Build(inst.Blocks, inst.Layout.Occupied, o))
            {
                for (int t = 0; t + 8 < ch.Collision.Count; t += 9)
                {
                    float x = (ch.Collision[t] + ch.Collision[t + 3] + ch.Collision[t + 6]) / 3f, y = (ch.Collision[t + 1] + ch.Collision[t + 4] + ch.Collision[t + 7]) / 3f, z = (ch.Collision[t + 2] + ch.Collision[t + 5] + ch.Collision[t + 8]) / 3f;
                    var cell = new Int3((int)MathF.Floor(x), (int)MathF.Floor(y), (int)MathF.Floor(z));
                    if (doors.ContainsKey(cell) && Inside(x - cell.X, y - cell.Y, z - cell.Z, 0.02f)) solid.Add(cell);
                }
                foreach (MeshBuffer buf in ch.Surfaces)
                    for (int t = 0; t + 2 < buf.Indices.Count; t += 3)
                    {
                        var (cell, fx, fy, fz) = At(buf.Positions, buf.Indices[t], buf.Indices[t + 1], buf.Indices[t + 2]);
                        // Whole in the doorway's cell: a neighbour's broken edge reaching over isn't drawn there.
                        bool whole = Enumerable.Range(0, 3).All(e => { int v = buf.Indices[t + e] * 3; return buf.Positions[v] >= cell.X - 0.01f && buf.Positions[v] <= cell.X + 1.01f && buf.Positions[v + 1] >= cell.Y - 0.01f && buf.Positions[v + 1] <= cell.Y + 1.01f && buf.Positions[v + 2] >= cell.Z - 0.01f && buf.Positions[v + 2] <= cell.Z + 1.01f; });
                        if (!whole) continue;
                        if (!doors.TryGetValue(cell, out int sill) || !Inside(fx, fy, fz, 0.05f) || cell.Y + fy - sill < 0.3f) continue;
                        // Weeds and litter growing up from the sill are ground, walked through like grass; only what hangs counts.
                        if (cell.Y == sill && inst.Blocks.Get(cell).Type is BlockType.Plant or BlockType.Scatter or BlockType.Ash or BlockType.Puddle or BlockType.Plate or BlockType.Remains) continue;
                        drawn[cell] = drawn.GetValueOrDefault(cell) + 1;
                    }
            }
            var bad = drawn.Keys.Where(c => !solid.Contains(c)).ToList();
            if (o.Doors == false) foreach (Int3 c in bad) kinds[$"{inst.Blocks.Get(c).Type}/{inst.Blocks.Get(c).Role}"] = kinds.GetValueOrDefault($"{inst.Blocks.Get(c).Type}/{inst.Blocks.Get(c).Role}") + 1;
            if (bad.Count > 0 && note.Length == 0) note = $" (first: {inst.Layout.Name} {inst.State}: {drawn[bad[0]]} triangles drawn at {bad[0]}, {inst.Blocks.Get(bad[0])}, no collision there)";
            return bad.Count;
        }
        string oldNote = "";
        foreach (FamilyDef f in _lib.Laid)
            foreach (PoiState state in new[] { PoiState.Abandoned, PoiState.Ruined })
            {
                Layout layout;
                try { layout = PoiFactory.BuildLayout(_lib, f, rand.Next(f.Variants.Count), f.Rarity, (ulong)rand.NextInt64(), new LayoutHints(Dirs.Horizontal[rand.Next(4)], (TechLevel)rand.Next(3))); }
                catch { continue; }
                PoiInstance inst = PoiFactory.Spawn(_lib, layout, state, (ulong)rand.NextInt64());
                places++;
                doorways += layout.Doorways.Count;
                loose += Loose(inst, WalkableMesh.On(inst.Blocks.Min), ref first);
                old += Loose(inst, MeshOptions.OnPlanet(inst.Blocks.Min), ref oldNote);
            }
        GD.Print($"      with door leaves drawn (the plain planet options), {old} doorway cells would hang a panel with no collision{oldNote}");
        if (kinds.Count > 0) GD.Print($"      drawn with nothing solid: {string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}"))}");
        Check(loose == 0 && places > 100, $"nothing hangs in a doorway without collision: {places} places, {doorways} doorways meshed as you walk into them, {loose} cells drawn with nothing solid{first}");
    }
}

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
    /// The manner and kind a place's shape shares are judged by (data/references.txt "shapes"): high tech (and alien)
    /// chamfers, industry rounder; low and mid tech pitch the roofs of houses, sheds and farms, timber mines, and build
    /// the rest flat-roofed (a survivors' settlement's shacks and a farm's works among them).
    /// </summary>
    static string ShapeKind(PoiInstance inst)
    {
        var tags = inst.Layout.Family.Tags;
        bool Any(params string[] t) => t.Any(tags.Contains);
        if (Shaping.High(inst)) return Any("industry", "utility", "machine", "power") ? "high industry" : "high base";
        if (Any("mine", "ore")) return "low mine";
        return Any("house", "farm", "farmstead", "shed") && !Any("industry") ? "low pitched" : "low flat";
    }

    /// <summary>
    /// A place's shapes by class into <paramref name="by"/>, over the blocks it shows: its structure (and stairs) with a
    /// face to the air or to what doesn't fill its cell. Buried fill (the core of a thick wall, a slab under a slab) and
    /// the made ground (a yard's or a pad's paving, open only to the sky) are left out, as the games' own tallies leave
    /// out rock and terrain; so are lamps, as devices. Returns how many were counted.
    /// </summary>
    static long CountShapes(PoiInstance inst, long[] by)
    {
        BlockGrid g = inst.Blocks;
        var occ = inst.Layout.Occupied;
        bool space = inst.Layout.Extras.InSpace;
        bool Open(Int3 q)
        {
            Block n = g.Get(q);
            return n.IsAir ? space || q.Y > Assembler.GroundY || occ[q] : !BlockInfo.IsFullCube(n.Type);
        }
        long seen = 0;
        foreach (var (c, b) in g.Blocks())
        {
            if (!BlockInfo.IsStructure(b.Role) && b.Type != BlockType.Stair || b.Role == Role.Light || BlockInfo.IsFinish(b.Type)) continue;
            var open = Dirs.All.Where(d => Open(c + d.Vec())).ToList();
            if (open.Count == 0 || c.Y <= Assembler.GroundY && open.Count == 1 && open[0] == Dir.Up && !Enumerable.Range(1, 16).Any(k => BlockInfo.Collides(g.Get(c + Int3.Up * k).Type))) continue;
            by[(int)BlockInfo.ShapeOf(b)]++;
            seen++;
        }
        return seen;
    }

    /// <summary>
    /// Shapes are designed elements, never lone cells (the owner, 13 Nov: "in relation to adjacent tiles, a lot of it
    /// doesn't make sense"). Over fresh places of every kind at every tech level, each spawned shaped and plain from one
    /// layout and seed, what the shaping changed is judged against its neighbours: every run ends at a corner, an opening
    /// or a wall's end (never against the plain wall it could have gone on along); where two runs meet at a corner the
    /// corner piece joins them, and every corner piece has its two runs; a run keeps one profile; no panel or thin wall
    /// cuts an opening's frame; posts and beams stand on and under something. Counts are printed per kind.
    /// </summary>
    void Coherent()
    {
        var rand = Rolls.Of(nameof(Coherent));
        string[] names = { "places", "shaped", "runs", "orphans", "loose ends", "corners missing", "corners alone", "profile changes", "frames cut", "unsupported", "stepped panels" };
        var tally = new SortedDictionary<string, long[]>();
        int rerolled = 0;
        foreach (FamilyDef f in _lib.Laid.Where(f => !f.Tags.Contains("city") && !f.Space))
            foreach (TechLevel tech in f.Techs.Count > 0 ? f.Techs.Select(WorldProfile.Parse).Distinct() : Enum.GetValues<TechLevel>())
            {
                PoiInstance inst, plain;
                try
                {
                    Layout layout = PoiFactory.SpawnLayout(_lib, f, rand.Next(f.Variants.Count), f.Rarity, (ulong)rand.NextInt64(), new LayoutHints(Dirs.Horizontal[rand.Next(4)], tech), out _);
                    if (layout == null) continue;
                    ulong seed = (ulong)rand.NextInt64();
                    Shaping.Enabled = Ornament.Enabled = false; // (the shapes alone are judged here; the ornament has its own check)
                    int was = PoiFactory.Respawns;
                    plain = PoiFactory.Spawn(_lib, layout, PoiState.Abandoned, seed);
                    int plainRolls = PoiFactory.Respawns - was;
                    Shaping.Enabled = true;
                    inst = PoiFactory.Spawn(_lib, layout, PoiState.Abandoned, seed);
                    Ornament.Enabled = true;
                    // (A spawn rolled again from another sub-seed isn't the plain one's twin: it can't be judged against it.)
                    if (PoiFactory.Respawns - was != plainRolls * 2) { rerolled++; continue; }
                }
                catch (Exception) { Shaping.Enabled = Ornament.Enabled = true; continue; }
                string kind = ShapeKind(inst);
                var t = tally.TryGetValue(kind, out var x) ? x : tally[kind] = new long[names.Length];
                t[0]++;
                long faults = t.Skip(3).Sum();
                AuditShapes(plain.Blocks, inst.Blocks, inst.Layout.Occupied, t, inst);
                if (t.Skip(3).Sum() > faults) GD.Print($"      coherent: {f.Id} ({tech}) has {t.Skip(3).Sum() - faults} faults{(_fault != null ? $", first {_fault}" : "")}");
                _fault = null;
            }
        GD.Print($"      coherent: {rerolled} places left out, rolled again after the shaping (not the plain one's twin)");
        foreach (var (kind, t) in tally)
            GD.Print($"      coherent {kind,-14} " + string.Join(", ", names.Select((n, i) => $"{t[i]} {n}")));
        Check(tally.Count > 0 && tally.Values.All(t => t.Skip(3).All(n => n == 0)),
            "every shape is part of a designed element: runs end at corners, openings or wall ends, corners are turned, profiles hold, frames are whole, posts and beams bear (Coherent)");
    }

    /// <summary>Tallies into <paramref name="t"/> (from index 1) how what the shaping changed sits against its neighbours.</summary>
    /// <summary>The first fault of a place the audit could name (for the line that names the place).</summary>
    static string _fault;

    static void AuditShapes(BlockGrid before, BlockGrid g, CellMask occ, long[] t, PoiInstance inst)
    {
        var shaped = new HashSet<Int3>();
        foreach (var (c, b) in g.Blocks())
            if (b.Type != before.Get(c).Type && (BlockInfo.IsShaped(b.Type) || b.Type is BlockType.Ramp or BlockType.Corner or BlockType.InvCorner or BlockType.Pillar)) shaped.Add(c);
        t[1] += shaped.Count;
        // Each object is judged alone (an object's shape comes from itself): to the cell judged, another object's blocks and rooms are open air.
        var roomOf = new Dictionary<Int3, int>();
        foreach (PlacedModule m in inst.Layout.Modules) if (m.Object != 0) foreach (Int3 q in m.Cells) roomOf[q] = m.Object;
        int cur = 0;
        bool Theirs(Int3 q) { if (cur == 0) return false; int o = inst.ObjectOf(q); return o != 0 && o != cur; }
        Block B(Int3 q) => Theirs(q) ? Block.Air : before.Get(q);
        Block G(Int3 q) => Theirs(q) ? Block.Air : g.Get(q);
        bool Occ(Int3 q) => occ[q] && !(cur != 0 && roomOf.TryGetValue(q, out int o) && o != cur);
        bool Sh(Int3 q) => shaped.Contains(q) && !Theirs(q);
        // Faces are judged against the building as it stood plain (a post the shaping set beside a wall is not its wall),
        // posts and beams against what they bear on now.
        bool Open(Int3 q) => Shaping.Clear(B(q)) && (q.Y > Assembler.GroundY || Occ(q)); // (rock is solid)
        bool Bears(Int3 q) => !Shaping.Clear(G(q)) || q.Y <= Assembler.GroundY && !Occ(q);
        bool Solid(Int3 q) => BlockInfo.IsFullCube(B(q).Type) || q.Y <= Assembler.GroundY && !Occ(q) && B(q).IsAir;
        IEnumerable<Int3> Ring(Int3 c, Int3 a) =>
            from i in Enumerable.Range(-1, 3) from y in Enumerable.Range(-1, 3) where (i, y) != (0, 0) select c + a * i + Int3.Up * y;
        bool Roofed(Int3 q) => q.Y <= Assembler.GroundY || Enumerable.Range(1, 16).Any(k => BlockInfo.Collides(B(q + Int3.Up * k).Type));
        // What a face looks into: 0 nothing (closed), 1 a room (its air, or furniture standing in it), 2 out of doors.
        int Kind(Int3 q) => Occ(q) && Shaping.Standing(B(q).Type) && Solid(q + Int3.Down) ? 1 : !Open(q) ? 0 : Occ(q) && Roofed(q) ? 1 : 2;
        bool InFrame(Int3 c, Dir d, bool thin = false) => Shaping.Framed(c, d, B, Open, thin);
        static bool Run(BlockType ty) => ty is BlockType.Ramp or BlockType.Chamfer or BlockType.Half or BlockType.Partition;
        bool Same(Int3 q, Block b) => Sh(q) && G(q).Type == b.Type && G(q).Facing == b.Facing;
        // How a run along a, open to o, ends at n: 0 fine, 1 loose (the plain face goes on), 2 a corner left unturned, 3 a profile change.
        int End(Int3 n, Block b, Dir o, Dir a)
        {
            Block nb = G(n);
            if (Sh(n) && Shaping.Turns(b.Type) is var (outer, inner) && (nb.Type == outer || nb.Type == inner)) return 0;
            // Where the face stops being this face: closed in front, out of doors where the run is under a roof or the
            // other way, the edge of a ceiling's slab, a thin wall going on from a thick one.
            Dir front = b.Type == BlockType.Partition ? b.Facing : o;
            int k = Kind(n + front.Vec());
            if (k == 0 || k != Kind(n - a.Vec() + front.Vec()) || b.Type == BlockType.Partition && (Kind(n - front.Vec()) == 0 || Kind(n - front.Vec()) != Kind(n - a.Vec() - front.Vec()))) return 0;
            if (o.IsHorizontal() ? Open(n + Int3.Up) || Open(n + Int3.Down) : Dirs.Horizontal.Any(h => Open(n + h.Vec()))) return 0; // (over or under an opening)
            bool thin = o.IsHorizontal() && !Solid(n - o.Vec());
            // The face turns a corner at n: left unturned if the other face, looking into the same kind of space, has a run of this profile off it.
            if (o.IsHorizontal() && (BlockInfo.IsFullCube(nb.Type) || Sh(n)) && Kind(n + a.Vec()) != 0)
                return Shaping.Turns(b.Type) != null && BlockInfo.IsFullCube(nb.Type) && Kind(n + a.Vec()) == k && Same(n - o.Vec(), b with { Facing = a.Opposite() }) ? 2 : 0;
            if (Sh(n)) return Run(nb.Type) && nb.Facing.IsHorizontal() && (b.Type == BlockType.Partition) == (nb.Type == BlockType.Partition) && !(thin && b.Type != BlockType.Partition) ? 3 : 0;
            if (!BlockInfo.IsFullCube(nb.Type) || Shaping.Opening(nb)) return 0;
            if (b.Type == BlockType.Partition) return Open(n - b.Facing.Vec()) && !Open(n + Int3.Up) && !Open(n + Int3.Down) && !InFrame(n, b.Facing, true) ? 1 : 0;
            if (thin || b.Type == BlockType.Half && Same(n + a.Vec(), b)) return 0; // (or a pier between two bays)
            return b.Type == BlockType.Half && o.IsHorizontal() && InFrame(n, o) ? 0 : 1;
        }
        var bays = new Dictionary<Int3, bool>();
        foreach (Int3 c in shaped)
        {
            cur = inst.ObjectOf(c);
            Block b = G(c);
            if (b.Type is BlockType.Pillar or BlockType.Column or BlockType.Beam)
            {
                // A post stands on something and under something; a beam spans between supports.
                Int3 s = b.Type == BlockType.Beam ? b.Facing.Vec() : Int3.Up, end = c;
                if (Same(c - s, b)) continue;
                while (Same(end + s, b)) end += s;
                if (!Bears(c - s) || !Bears(end + s)) t[9]++;
                continue;
            }
            BlockType straight = b.Type is BlockType.Corner or BlockType.InvCorner ? BlockType.Ramp : BlockType.Chamfer;
            if (Shaping.Turns(straight) is var (po, pi) && (b.Type == po || b.Type == pi))
            {
                // Its two runs: an outer corner's along the faces from it, an inner one's from the cell behind both.
                Dir f = b.Facing, f3 = f.RotateCw(3);
                int k = b.Type == po ? 1 : -1;
                if (new[] { (c + f.Vec() * k, f3), (c + f3.Vec() * k, f) }.Any(arm => !Same(arm.Item1, b with { Type = straight, Facing = arm.Item2 }) && !(Sh(arm.Item1) && G(arm.Item1).Type == po))) t[6]++;
                continue;
            }
            if (!Run(b.Type)) continue;
            if (!b.Facing.IsHorizontal())
            {
                // A ceiling's raised bay: whole from end to end one way or the other.
                foreach (Dir a in new[] { Dir.East, Dir.South })
                {
                    if (Same(c - a.Vec(), b)) continue;
                    var line = new List<Int3> { c };
                    while (Same(line[^1] + a.Vec(), b)) line.Add(line[^1] + a.Vec());
                    bool ok = End(c - a.Vec(), b, Dir.Down, a.Opposite()) == 0 && End(line[^1] + a.Vec(), b, Dir.Down, a) == 0;
                    foreach (Int3 q in line) bays[q] = bays.GetValueOrDefault(q) || ok;
                }
                continue;
            }
            Dir along = b.Facing.RotateCw(1);
            Dir side = b.Type == BlockType.Partition || Open(c + b.Facing.Opposite().Vec()) ? b.Facing.Opposite() : Dir.Down;
            if (Same(c - along.Vec(), b)) continue;
            Int3 last = c;
            int n = 1;
            while (Same(last + along.Vec(), b)) { last += along.Vec(); n++; }
            t[2]++;
            var ends = new[] { End(c - along.Vec(), b, side, along.Opposite()), End(last + along.Vec(), b, side, along) };
            foreach (int e in ends) if (e > 0) t[e == 1 ? 4 : e == 2 ? 5 : 7]++;
            if (n == 1 && ends.Any(e => e > 0)) t[3]++;
            // An inner corner left unturned: the run it meets comes off the cell beyond its end.
            if (side.IsHorizontal() && Shaping.Turns(b.Type) != null)
                foreach (Dir s in new[] { along, along.Opposite() })
                {
                    Int3 j = (s == along ? last : c) + s.Vec();
                    if (BlockInfo.IsFullCube(G(j).Type) && Same(j + side.Vec(), b with { Facing = s })) t[5]++;
                }
        }
        t[4] += bays.Count(h => !h.Value);
        // A panel's head is level: the tops of a set-back bay, away from frames, lie on one row (a gable's rake would step it).
        var inPanel = new HashSet<Int3>();
        foreach (Int3 c in shaped)
        {
            cur = inst.ObjectOf(c);
            Block b = G(c);
            if (b.Type != BlockType.Half || !b.Facing.IsHorizontal() || !inPanel.Add(c)) continue;
            Int3 a = b.Facing.RotateCw(1).Vec();
            var bay = new List<Int3> { c };
            for (int i = 0; i < bay.Count; i++)
                foreach (Int3 q in new[] { bay[i] + a, bay[i] - a, bay[i] + Int3.Up, bay[i] + Int3.Down })
                    if (Same(q, b) && inPanel.Add(q)) bay.Add(q);
            // A step: a head lower than the bay beside it, under plain wall that is neither frame, quoin, opening nor thin.
            Dir o = b.Facing.Opposite();
            bool Plain(Int3 q) => !Sh(q) && BlockInfo.IsFullCube(B(q).Type) && !InFrame(q, o) && Solid(q - o.Vec())
                && Kind(q + a) == 0 && Kind(q - a) == 0;
            var steps = bay.Where(q => Plain(q + Int3.Up) && (Same(q + a, b) && Same(q + a + Int3.Up, b) || Same(q - a, b) && Same(q - a + Int3.Up, b))).Take(1).ToList();
            if (steps.Count > 0)
            {
                Int3 step = steps[0];
                t[10]++;
                _fault ??= $"a stepped panel at {step} facing {b.Facing}, in {inst.Layout.Modules.FirstOrDefault(m => m.Cells.Contains(step - b.Facing.Vec()))?.Purpose ?? "no room"}, plain wall over it {B(step + Int3.Up).Type}";
            }
        }
        // No panel or thin wall cuts into an opening's frame, in the opening's own wall.
        bool Way(Int3 q) => Open(q) || Shaping.Opening(G(q));
        foreach (var (c, b) in g.Blocks())
            if ((cur = inst.ObjectOf(c)) >= 0 && Shaping.Opening(b) && new[] { Dir.East, Dir.South }.Any(a => Way(c + a.RotateCw(1).Vec()) && Way(c - a.RotateCw(1).Vec()) && Ring(c, a.Vec()).Any(q =>
                    Sh(q) && G(q).Type is BlockType.Half or BlockType.Partition && G(q).Facing.IsHorizontal())))
                t[8]++;
    }
}

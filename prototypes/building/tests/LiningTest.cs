using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace BlockBuilding;

/// <summary>
/// The covering on plated walls (<see cref="Lining"/>), on rooms of random shape with doors, windows and pillars in them, across chunks: no
/// view of it goes through an open edge, no two faces share a plane, it stays within its depth, a change beside it redraws all it touches, and a
/// ship's file brings it back. Carpet lies on part of each room's floor: one piece whatever is under it, only where the steel floor may lie, and what was
/// saved before there was any is steel still. Run with:
///   .\tools\test.ps1 -Project prototypes/building -Scene res://tests/LiningTest.tscn
/// </summary>
public partial class LiningTest : Node
{
    const int Rooms = 12, Rays = 6000;
    Catalogue _cat;

    public override void _Ready()
    {
        // A throw fails the test and ends it: left to the engine, the scene would stay open and the run hang.
        try { Run(); }
        catch (Exception e) { GD.PushError(e.ToString()); Fail($"the test threw: {e.GetType().Name}: {e.Message}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        _cat = GameData.Catalogue;
        Random rand = Rolls.Of(nameof(LiningTest));
        int through = 0, twice = 0, deep = 0, met = 0, walls = 0, covered = 0, stale = 0, changes = 0, lost = 0, carpets = 0;
        string first = null, second2 = null, third = null, left = null;
        for (int r = 0; r < Rooms; r++)
        {
            var (s, air, core) = Room(rand);
            Dictionary<Int3, ChunkMeshData> drawn = s.Chunks.Keys.ToDictionary(c => c, c => ChunkMesher.Build(s, c, colliders: false));
            List<Tri> tris = drawn.Values.SelectMany(d => Tris(d.Opaque)).ToList();
            for (int i = 0; i < Rays; i++)
            {
                Int3 cell = air[rand.Next(air.Count)];
                Vector3 from = Mid(cell) + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 0.9f, way = new Vector3(Roll(rand), Roll(rand), Roll(rand)).Normalized();
                // Half of them along a wall, where an edge shows from the side.
                if (i % 2 == 0) { way[rand.Next(3)] *= 0.05f; way = way.Normalized(); }
                var (near, second) = Nearest(tris, from, way);
                if (near.Tri < 0) continue;
                met++;
                Tri t = tris[near.Tri];
                Vector3 at = from + way * near.Far;
                if ((at - Mid(core)).Length() < 1.3f) continue; // (seen through a hole: its core stands outside, a shape of its own)
                bool Glass(Vector3 of) => s.TryGet(new Int3((int)MathF.Round(of.X), (int)MathF.Round(of.Y), (int)MathF.Round(of.Z)), out Block o) && s.TypeOf(o).Id == "glass-plated";
                if (Glass(at) || Glass(at - t.Out * 0.05f) || Glass(at + t.Out * 0.05f)) continue; // (a window's own frame, set in its block)
                walls++;
                if (t.Out.Dot(way) > 1e-4f && Enumerable.Range(0, 3).All(_ => Behind(tris, from + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 1e-4f, way))) { through++; first ??= $"room {r}, an open edge at {at}, on a face looking {t.Out}, seen along {way}: {About(s, at)}"; }
                if (second.Tri >= 0 && second.Far - near.Far < 2e-4f && tris[second.Tri].Out.Dot(t.Out) > 0.999f && tris[second.Tri].Look != t.Look && MathF.Abs(way.Dot(t.Out)) > 0.05f && Enumerable.Range(0, 3).All(_ => Both(tris, from + new Vector3(Roll(rand), Roll(rand), Roll(rand)) * 2e-3f, way)))
                { twice++; second2 ??= $"room {r}, two faces at {at}"; }
                // How far from the nearest cell border it was met: a covering keeps within its depth and a bolt's.
                Vector3 off = (at + new Vector3(0.5f, 0.5f, 0.5f)) - (at + new Vector3(0.5f, 0.5f, 0.5f)).Round();
                if (MathF.Min(MathF.Abs(off.X), MathF.Min(MathF.Abs(off.Y), MathF.Abs(off.Z))) > Lining.Out + 0.007f) { deep++; third ??= $"room {r}, a face {off} from a border at {at}"; }
            }
            covered += s.Blocks().Sum(b => Dirs.All.Count(d => s.LiningAt(b.pos, d).Kind != LiningKind.None));
            carpets += s.Blocks().Count(b => s.LiningAt(b.pos, Dir.PosY).Kind == LiningKind.Carpet);

            // Its file, and what a copy of it keeps.
            Structure back = Blueprint.Load(Blueprint.Save(s), _cat, out List<string> errors);
            if (errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the room's own file doesn't read: {errors[0]}");
            foreach (var (p, _) in s.Blocks()) foreach (Dir d in Dirs.All) if (back.LiningAt(p, d) != s.LiningAt(p, d)) lost++;

            // Blocks taken out and put back, faces covered and bared: the chunks it names redrawn alone come to the whole drawn afresh.
            var blocks = s.Blocks().Select(b => b.pos).ToList();
            var changed = new List<string>();
            for (int n = 0; n < 10; n++)
            {
                s.DirtyChunks.Clear();
                Int3 p = blocks[rand.Next(blocks.Count)];
                if (!s.Has(p)) continue; // (gone already)
                if (n % 3 == 0) s.Clear(p);
                else if (n % 3 == 1) s.SetHp(p, _cat.MaxHp(s.Get(p)) * 0.3f);
                else foreach (Dir d in Dirs.All) s.SetLining(p, d, default);
                foreach (Int3 c in s.DirtyChunks) drawn[c] = ChunkMesher.Build(s, c, colliders: false);
                changes++;
                changed.Add($"{p} {(n % 3) switch { 0 => "out", 1 => "dented", _ => "bared" }}");
            }
            foreach (Int3 c in s.Chunks.Keys)
            {
                ChunkMeshData was = drawn.GetValueOrDefault(c), now = ChunkMesher.Build(s, c, colliders: false);
                if (Same(was, now)) continue;
                stale++;
                Vector3[] Only(ChunkMeshData a, ChunkMeshData b) => a == null ? Array.Empty<Vector3>() : a.Opaque.Vertices.Except(b?.Opaque.Vertices ?? new()).Take(4).ToArray();
                left ??= $"room {r}, chunk {c}: drawn {string.Join(" ", Only(was, now))}, now {string.Join(" ", Only(now, was))}; changed: {string.Join(", ", changed)}";
            }
        }
        if (covered < Rooms * 100 || carpets < Rooms * 3 || walls < Rooms * Rays / 2) throw new InvalidOperationException($"SET-UP MISS: {covered} faces covered, {carpets} of them in carpet, {walls} looks met a wall");
        Check(through == 0, $"no look at a covered wall goes in through an open edge ({through} of {walls}, {covered} faces covered; {first ?? "-"})");
        Check(twice == 0, $"no two faces of a covering share a plane ({twice} of {walls}; {second2 ?? "-"})");
        Check(deep == 0, $"a covering stands no further out than its {Lining.Out * 100:F0} cm and a bolt ({deep} of {walls}; {third ?? "-"})");
        Check(lost == 0, $"a structure's file brings back every covered face as it was ({lost} of {covered} not, {carpets} in carpet)");
        Check(stale == 0, $"after {changes} changes to covered walls, the chunks redrawn are all that changed ({stale} left as they were; {left ?? "-"})");
        Pillars(rand);
        Posts(rand);
        FarOut(rand);
        Bare(rand);
        Heads(rand);
        Carpets(rand);
    }

    /// <summary>The covering on two sides of a pillar meets at its corner whatever each side's sheet ends at: a covered floor, a bare one, a slope, or none where it goes on down.</summary>
    void Pillars(Random rand)
    {
        const int Pillars = 96;
        int open = 0;
        int hollow = 0, feet = 0;
        string which = null, where = null;
        for (int n = 0; n < Pillars; n++)
        {
            var s = new Structure(_cat);
            var at = new Int3(rand.Next(-20, 20), rand.Next(-20, 20), rand.Next(-20, 20));
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) s.Set(at + new Int3(x, -1, z), Building.Make(s, _cat.Type("iron-plated")));
            var kind = n % 2 == 0 ? LiningKind.Heavy : LiningKind.Smooth;
            var lining = new Lining(kind, rand.Next(2), rand.Next(3));
            Dir[] ways = { rand.Next(2) == 0 ? Dir.PosX : Dir.NegX, rand.Next(2) == 0 ? Dir.PosZ : Dir.NegZ };
            int high = rand.Next(1, 4);
            for (int y = 0; y < high; y++)
            {
                s.Set(at + new Int3(0, y, 0), Building.Make(s, _cat.Type("iron-plated")));
                foreach (Dir d in ways) if (!s.SetLining(at + new Int3(0, y, 0), d, lining)) throw new InvalidOperationException("SET-UP MISS: the pillar takes no covering");
            }
            // Every pair of ends in turn: what each side's sheet stands over.
            int[] foot = { n / 2 % 4, n / 8 % 4 };
            for (int i = 0; i < 2; i++)
            {
                Int3 beside = at + ways[i].Vec();
                if (foot[i] == 0 && !s.SetLining(beside + Dir.NegY.Vec(), Dir.PosY, new Lining(LiningKind.Smooth))) throw new InvalidOperationException("SET-UP MISS: the floor takes no covering");
                if (foot[i] == 3)
                {
                    s.Clear(beside + Dir.NegY.Vec());
                    if (!s.SetLining(at + Dir.NegY.Vec(), ways[i], lining)) throw new InvalidOperationException("SET-UP MISS: the block below takes no covering");
                }
                // (Turned any way but with its whole side against the pillar's, which would hide that sheet.)
                if (foot[i] == 2)
                    do s.Set(beside, Building.Make(s, _cat.Type("base-block"), shape: _cat.Shapes.First(h => h.Id == "slope-2-low"), rot: rand.Next(Orientations.Count)));
                    while (s.TryGet(beside, out Block slope) && (_cat.OccludeMask(slope) & 1 << ((int)ways[i] ^ 1)) != 0);
            }
            string Feet() => $"{kind}, {string.Join(" and ", foot.Select(f => f switch { 0 => "a covered floor", 1 => "a bare floor", 2 => "a slope", _ => "a sheet going on down" }))}";
            if (Deep(s, at, ways) is float deep) { open++; which ??= $"{Feet()}, {deep * 100:F1} cm deep"; }
            // Where one side's sheet ends before the other's, what is left of the other is closed too: seen along the wall, from past the corner, it is no hollow.
            if (foot.Contains(2)) continue; // (a slope stands round the foot)
            feet++;
            List<Tri> tris = Faces(s);
            for (int i = 0; i < 2; i++)
                for (float up = 0.001f; up < 0.036f; up += 0.002f)
                {
                    Vector3 from = Mid(at) + Mid(ways[i].Vec()) * (0.5f + Lining.Out * (0.4f + 0.2f * Roll(rand))) + Mid(ways[1 - i].Vec()) * 0.9f + Vector3.Up * (up - 0.5f + 0.001f * Roll(rand)), way = -Mid(ways[1 - i].Vec());
                    if (Nearest(tris, from, way).Near is not (>= 0, _) near || tris[near.Tri].Out.Dot(way) <= 1e-4f || !Behind(tris, from + Vector3.Up * 2e-4f, way)) continue;
                    hollow++;
                    where ??= $"{Feet()}, {up * 100:F1} cm up";
                    goto next;
                }
            next:;
        }
        Check(open == 0, $"a covering's sheets meet at a pillar's corner, whatever each ends at below ({open} of {Pillars} open; {which ?? "-"})");

        Check(hollow == 0, $"and where one of the two ends higher up, the other's edge is closed ({hollow} of {feet} hollow; {where ?? "-"})");

        // The corner that showed it, in the frigate's lift lobby: heavy sheets, one down to the covered floor and one to the slope beside it.
        var lobby = new Structure(_cat);
        for (int x = 0; x < 3; x++)
            for (int z = 0; z < 3; z++)
            {
                lobby.Set(new Int3(x, 0, z), Building.Make(lobby, _cat.Type("iron-plated")));
                lobby.SetLining(new Int3(x, 0, z), Dir.PosY, new Lining(LiningKind.Smooth));
            }
        for (int y = 1; y < 3; y++)
        {
            lobby.Set(new Int3(1, y, 1), Building.Make(lobby, _cat.Type("iron-plated")));
            lobby.SetLining(new Int3(1, y, 1), Dir.NegX, new Lining(LiningKind.Heavy));
            lobby.SetLining(new Int3(1, y, 1), Dir.NegZ, new Lining(LiningKind.Heavy));
        }
        lobby.Set(new Int3(1, 1, 0), Building.Make(lobby, _cat.Type("base-block"), shape: _cat.Shapes.First(h => h.Id == "slope-2-low")));
        float? slit = Deep(lobby, new Int3(1, 1, 1), new[] { Dir.NegX, Dir.NegZ });
        Check(slit == null, $"and in the frigate's lift lobby, where one stands over the floor and one over a slope ({(slit is float cut ? $"open {cut * 100:F1} cm deep" : "closed")})");

        // How deep the corner between two covered sides of a cell is open: looked at along its diagonal, the edge the two sheets make stands out from the block's own.
        float? Deep(Structure s, Int3 at, Dir[] ways)
        {
            List<Tri> tris = Faces(s);
            Vector3 out_ = (Mid(ways[0].Vec()) + Mid(ways[1].Vec())).Normalized(), beside = (Mid(ways[0].Vec()) - Mid(ways[1].Vec())).Normalized() * 0.001f, edge = Mid(at) + out_ * (0.5f + Lining.Out) * MathF.Sqrt(2f);
            for (int i = 0; i < 8; i++)
            {
                // (A millimetre to either side of the edge, not along the seam between two faces.)
                var (near, _) = Nearest(tris, edge + out_ * 0.5f + beside * (i % 2 == 0 ? 1 : -1) + Vector3.Up * Roll(rand) * 0.85f, -out_);
                if (near.Tri < 0 || near.Far >= 0.505f) return near.Far - 0.5f;
            }
            return null;
        }
    }

    /// <summary>
    /// Every face of every shape shows its outside, the smallest ones too (a joint's strip, the tip of a curve), as far from the structure's origin as
    /// a big ship or a base reaches.
    /// </summary>
    void FarOut(Random rand)
    {
        ShapeDef[] shapes = _cat.Shapes.Where(h => !h.IsCube).ToArray();
        int faces = 0, small = 0, back = 0;
        string which = null;
        foreach (ShapeDef shape in shapes.Concat(shapes).Concat(shapes))
        {
            var s = new Structure(_cat);
            int Out() => rand.Next(40, 90) * (rand.Next(2) == 0 ? 1 : -1);
            Int3 at = new(Out(), Out(), Out());
            int rot = rand.Next(Orientations.Count);
            var along = (Dir)(2 * rand.Next(3));
            for (int i = 0; i < 4; i++)
            {
                Int3 p = at + along.Vec() * i;
                s.Set(p, Building.Make(s, _cat.Type("iron-plated"), shape: shape, rot: rot));
                foreach (Dir d in Dirs.All) s.SetLining(p, d, new Lining((LiningKind)rand.Next(1, 4), rand.Next(2), rand.Next(4)));
            }
            foreach (Int3 chunk in s.Chunks.Keys)
            {
                MeshBuffers m = ChunkMesher.Build(s, chunk, colliders: false).Opaque;
                for (int i = 0; i < m.Indices.Count; i += 3)
                {
                    var (ia, ib, ic) = (m.Indices[i], m.Indices[i + 1], m.Indices[i + 2]);
                    Vector3 a = m.Vertices[ia], b = m.Vertices[ib], c = m.Vertices[ic], n = (c - a).Cross(b - a); // (the engine shows a face from where its corners run clockwise)
                    float thin = n.Length() / MathF.Max((b - a).Length(), MathF.Max((c - a).Length(), (c - b).Length()));
                    if (!(thin > 2e-4f)) continue; // (no wider than a fifth of a millimetre: its corners' own rounding, and nothing to see)
                    faces++;
                    if (n.Length() < 2e-3f) small++; // (ten square centimetres)
                    if (n.Dot(m.Normals[ia] + m.Normals[ib] + m.Normals[ic]) > 0) continue;
                    back++;
                    which ??= $"{shape.Id} turned {rot} at {at}, {n.Length() * 5e5f:F1} mm²";
                }
            }
        }
        if (small < shapes.Length) throw new InvalidOperationException($"SET-UP MISS: {small} small faces in {shapes.Length} shapes");
        Check(back == 0, $"every face shows its outside, however small and however far from the structure's origin ({back} of {faces} backwards, {small} of them under ten square centimetres; {which ?? "-"})");
    }

    /// <summary>
    /// Posts, slopes and beams: a run of any shape turned any way takes its covering by the sides its faces are painted by, keeps its own
    /// shape under it, and is parted where the sheets of a wall on the same side are, and nowhere else.
    /// </summary>
    void Posts(Random rand)
    {
        const int Runs = 120;
        int sides = 0, parted = 0;
        string taken = null, shape_ = null, joint = null;
        ShapeDef[] shapes = _cat.Shapes.Where(h => !h.IsCube).ToArray();
        for (int n = 0; n < Runs; n++)
        {
            ShapeDef shape = shapes[n % shapes.Length];
            int rot = rand.Next(Orientations.Count), long_ = rand.Next(4, 8);
            var along = (Dir)(2 * rand.Next(3));
            var at = new Int3(rand.Next(-20, 20), rand.Next(-20, 20), rand.Next(-20, 20));
            Lining[] linings = Dirs.All.Select(_ => new Lining((LiningKind)rand.Next(1, 4), rand.Next(2), rand.Next(4))).ToArray();
            string what = $"{shape.Id} turned {rot}, {long_} along {along} from {at}";
            Structure Run(bool covered)
            {
                var s = new Structure(_cat);
                for (int i = 0; i < long_; i++) s.Set(at + along.Vec() * i, Building.Make(s, _cat.Type("iron-plated"), shape: shape, rot: rot));
                if (covered)
                    for (int i = 0; i < long_; i++)
                        foreach (Dir d in Dirs.All)
                            if (s.SetLining(at + along.Vec() * i, d, linings[(int)d]) != shape.TurnedTo(rot).Any(p => p.Slot == d)) taken ??= $"{what}, {d}";
                return s;
            }
            float Area(List<Tri> of) => of.Sum(t => (t.B - t.A).Cross(t.C - t.A).Length() / 2f);
            List<Tri> bare = Faces(Run(false)), covered = Faces(Run(true));
            Vector3 Low(List<Tri> of) => of.Aggregate(of[0].A, (v, t) => v.Min(t.A).Min(t.B).Min(t.C));
            Vector3 High(List<Tri> of) => of.Aggregate(of[0].A, (v, t) => v.Max(t.A).Max(t.B).Max(t.C));
            if (MathF.Abs(Area(bare) - Area(covered)) > 1e-3f * Area(bare) || Low(bare).DistanceTo(Low(covered)) > 1e-4f || High(bare).DistanceTo(High(covered)) > 1e-4f) shape_ ??= $"{what}: {Area(bare):F3} m² bare, {Area(covered):F3} covered";

            // Its joints: each strip lies at the end of its block, where the next one's sheet is another.
            Color dark = ChunkMesher.Rgb(0x16181b);
            var strips = covered.Where(t => t.Look.Item1.IsEqualApprox(dark)).Select(t => (Mid: (t.A + t.B + t.C) / 3f, t.Out)).ToList();
            // (The side a strip belongs to is its face's own, not the one its slant is nearest: a curve's facets near 45 degrees lie on either.)
            var faces = shape.TurnedTo(rot).ToList();
            Dir SlotOf(Vector3 q, Vector3 out_) => faces.MinBy(f => 1f - f.Normal.X * out_.X - f.Normal.Y * out_.Y - f.Normal.Z * out_.Z
                + MathF.Abs(N.Vector3.Dot(f.Normal, new N.Vector3(q.X, q.Y, q.Z) - f.Points[0]))).Slot;
            for (int i = 0; i < long_; i++)
                foreach (Dir d in Dirs.All)
                    foreach (int end in new[] { -1, 1 })
                    {
                        if (d.Axis() == along.Axis() || i + end < 0 || i + end >= long_) continue;
                        Lining l = linings[(int)d];
                        Int3 p = at + along.Vec() * i;
                        float half = l.Kind == LiningKind.Heavy && d != Dir.PosY ? 0.03f : d == Dir.PosY ? 0.01f : 0.015f;
                        bool reaches = shape.TurnedTo(rot).Any(f => f.Slot == d && f.Points.Any(v => N.Vector3.Dot(v, along.Normal()) * end > 0.5f - half + 1e-3f));
                        // Overhead a run one block wide wears a wall's sheets (1 m, heavy 2): its own side's where it is flat and that is covered, else its own kind's. One that leans along the run has none across its lean, but where its side's sheets are seen to end at it.
                        int run = On(at + along.Vec() * i, along);
                        var leans = faces.Where(f => f.Slot == d).ToList();
                        bool leansAcross = leans.Any(f => MathF.Abs(along.Axis() == 0 ? f.Normal.Z : f.Normal.X) > 0.02f), leansAlong = leans.Any(f => MathF.Abs(N.Vector3.Dot(f.Normal, along.Normal())) > 0.02f);
                        Lining side = l;
                        bool seen = false;
                        if (!leansAcross)
                            foreach (Dir hand in along.Axis() == 0 ? new[] { Dir.PosZ, Dir.NegZ } : new[] { Dir.PosX, Dir.NegX }) if (faces.Any(f => f.Slot == hand)) (side, seen) = (linings[(int)hand], true);
                        bool walls = (leansAcross || !leansAlong || seen) && (side.Kind != LiningKind.Heavy || Math.Floor((run + side.Across) / 2.0) != Math.Floor((run + end + side.Across) / 2.0));
                        bool wanted = reaches && (d == Dir.NegY ? walls : ChunkMesher.SheetOf(l, p, d) != ChunkMesher.SheetOf(l, p + along.Vec() * end, d));
                        bool there = strips.Any(t => (t.Mid - Mid(p)).Dot(Mid(along.Vec())) * end is > 0.46f and < 0.5f && SlotOf(t.Mid - Mid(p), t.Out) == d);
                        sides++;
                        if (wanted) parted++;
                        if (wanted != there) joint ??= $"{what}, {d} of block {i}: {(wanted ? "none where the wall's sheets end" : "one where they go on")}";
                    }
            if (strips.Any(t => ((t.Mid - Mid(at)).Dot(Mid(along.Vec())) + 0.5f) % 1f is > 0.035f and < 0.965f)) joint ??= $"{what}: one across a block's middle";
        }
        if (parted < Runs) throw new InvalidOperationException($"SET-UP MISS: {parted} joints wanted in {Runs} runs");
        Check(taken == null, $"every shape takes the covering on the sides its faces are painted by ({Runs} runs of {shapes.Length} shapes; {taken ?? "-"})");
        Check(shape_ == null, $"a covered post, slope or beam keeps its own shape ({shape_ ?? "-"})");
        Check(joint == null, $"and is parted where a wall's sheets are on the same side, and nowhere else ({parted} joints on {sides} sides; {joint ?? "-"})");
    }

    /// <summary>A wall with a slope or a one-block overhang at its head, and a ceiling of half blocks: whose joints each of them has.</summary>
    void Heads(Random rand)
    {
        string off = null, broad = null;
        int joints = 0, wide = 0;
        Color dark = ChunkMesher.Rgb(0x16181b);
        List<Vector3> Strips(Structure s) => Faces(s).Where(t => t.Look.Item1.IsEqualApprox(dark) && t.Out.Y < -0.1f).Select(t => (t.A + t.B + t.C) / 3f).ToList();
        foreach (Dir room in new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ })
            foreach (string id in new[] { "slope", "slope-2-low", "half" })
                foreach (LiningKind kind in new[] { LiningKind.Smooth, LiningKind.Heavy })
                {
                    Dir run = room.Axis() == 0 ? Dir.PosZ : Dir.PosX;
                    var at = new Int3(rand.Next(-30, 30), rand.Next(-30, 30), rand.Next(-30, 30));
                    int long_ = rand.Next(5, 10), across = rand.Next(2);
                    var own = (LiningKind)rand.Next(1, 4);
                    ShapeDef shape = _cat.Shapes.First(h => h.Id == id);
                    // The turn whose underside faces down and, where it leans, looks into the room; its foot is on the wall's side.
                    int rot = Enumerable.Range(0, Orientations.Count).First(r => shape.TurnedTo(r).Where(f => f.Slot == Dir.NegY).ToList() is { Count: > 0 } under
                        && (id == "half" ? under.All(f => f.Normal.Y < -0.99f && f.Points.All(v => MathF.Abs(v.Y) < 0.01f)) : under.Any(f => N.Vector3.Dot(f.Normal, room.Normal()) > 0.2f)));
                    var s = new Structure(_cat);
                    for (int i = 0; i < long_; i++)
                    {
                        Int3 wall = at + run.Vec() * i, head = wall + room.Vec() + Dir.PosY.Vec();
                        s.Set(wall, Building.Make(s, _cat.Type("iron-plated")));
                        s.Set(wall + Dir.PosY.Vec(), Building.Make(s, _cat.Type("iron-plated")));
                        s.Set(head, Building.Make(s, _cat.Type("iron-plated"), shape: shape, rot: rot));
                        s.SetLining(wall, room, new Lining(kind, across, rand.Next(4)));
                        s.SetLining(head, Dir.NegY, new Lining(own, rand.Next(2), rand.Next(4))); // (of any kind: the wall says where)
                    }
                    List<Vector3> strips = Strips(s);
                    for (int i = 0; i + 1 < long_; i++)
                    {
                        Int3 p = at + run.Vec() * i;
                        bool wall = ChunkMesher.SheetOf(s.LiningAt(p, room), p, room).Item1 != ChunkMesher.SheetOf(s.LiningAt(p + run.Vec(), room), p + run.Vec(), room).Item1;
                        float edge = On(p, run) + 0.5f;
                        bool there = strips.Any(v => MathF.Abs(v.Dot(Mid(run.Vec())) - edge) < 0.04f);
                        if (wall) joints++;
                        if (wall != there) off ??= $"{id} in {own} sheets on a {kind} wall facing {room} at {at}, block {i}: {(wall ? "none where the wall has one" : "one where the wall has none")}";
                    }
                }
        // Over a window the wall comes down one block deep, its underside bent down at both ends; and a slope two blocks deep has no joint across its lean.
        string bent = null, across_ = null;
        int ends = 0;
        foreach (Dir room in new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ })
            foreach (LiningKind kind in new[] { LiningKind.Smooth, LiningKind.Heavy })
            {
                Dir run = room.Axis() == 0 ? Dir.PosZ : Dir.PosX, back = (Dir)((int)run ^ 1);
                var at = new Int3(rand.Next(-30, 30), rand.Next(-30, 30), rand.Next(-30, 30));
                int long_ = rand.Next(4, 9), across = rand.Next(2);
                ShapeDef half = _cat.Shapes.First(h => h.Id == "half"), high = _cat.Shapes.First(h => h.Id == "slope-2-high"), low = _cat.Shapes.First(h => h.Id == "slope-2-low");
                int Turn(ShapeDef shape, Dir looks) => Enumerable.Range(0, Orientations.Count).First(r => shape.TurnedTo(r).Any(f => f.Slot == Dir.NegY && N.Vector3.Dot(f.Normal, looks.Normal()) > 0.2f) && shape.TurnedTo(r).Any(f => f.Slot == Dir.PosY && f.Normal.Y > 0.99f));
                int level = Enumerable.Range(0, Orientations.Count).First(r => half.TurnedTo(r).Any(f => f.Slot == Dir.NegY && f.Normal.Y < -0.99f && f.Points.All(v => MathF.Abs(v.Y) < 0.01f)));
                var s = new Structure(_cat);
                for (int i = 0; i < long_; i++)
                {
                    Int3 p = at + run.Vec() * i;
                    Dir? end = i == 0 ? run : i == long_ - 1 ? back : null;
                    s.Set(p, Building.Make(s, _cat.Type("iron-plated"), shape: end is null ? half : high, rot: end is Dir e ? Turn(high, e) : level));
                    if (!s.SetLining(p, room, new Lining(kind, across, 2)) || !s.SetLining(p, Dir.NegY, new Lining(LiningKind.Smooth, rand.Next(2), rand.Next(4)))) throw new InvalidOperationException($"SET-UP MISS: block {i} of the overhang takes no covering");
                }
                // Beside one end a lamp hangs from the ceiling, as it does in a cabin, and beside the other a thinner slope runs on, as at a corridor's frame: neither hides the side.
                int lamp = rand.Next(2) == 0 ? 0 : long_ - 1, slope = long_ - 1 - lamp;
                s.Set(at + run.Vec() * lamp + room.Vec(), Building.Make(s, _cat.Type("light"), rot: Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, Dir.NegY) == Dir.PosY)));
                s.Set(at + run.Vec() * slope + room.Vec(), Building.Make(s, _cat.Type("iron-plated"), shape: low, rot: Turn(low, slope == 0 ? run : back)));
                List<Vector3> strips = Strips(s);
                for (int i = 0; i + 1 < long_; i++)
                {
                    int c = On(at + run.Vec() * i, run);
                    bool wall = kind == LiningKind.Smooth || Math.Floor((c + across) / 2.0) != Math.Floor((c + 1 + across) / 2.0), there = strips.Any(v => MathF.Abs(v.Dot(Mid(run.Vec())) - c - 0.5f) < 0.04f);
                    if (wall && (i == 0 || i == long_ - 2)) ends++;
                    if (wall != there) bent ??= $"{kind}, facing {room} at {at}, {long_} long, block {i}: {(wall ? "none where its side has one" : "one where its side has none")}";
                }

                var deep = new Structure(_cat);
                for (int i = 0; i < long_; i++)
                    for (int k = 0; k < 2; k++)
                    {
                        Int3 p = at + run.Vec() * i + room.Vec() * k;
                        deep.Set(p, Building.Make(deep, _cat.Type("iron-plated"), shape: k == 0 ? low : high, rot: Turn(k == 0 ? low : high, room)));
                        foreach (Dir d in Dirs.All) deep.SetLining(p, d, new Lining(kind, across, 2));
                    }
                float fold = On(at, room) * 1f + (room is Dir.PosX or Dir.PosZ ? 0.5f : -0.5f);
                if (Strips(deep).Any(v => MathF.Abs(v[room.Axis()] - fold) < 0.04f && MathF.Abs(MathF.Abs((v - Mid(at)).Dot(Mid(run.Vec()))) % 1f - 0.5f) > 0.05f)) across_ ??= $"{kind}, facing {room} at {at}";
            }
        // Half blocks two or more wide are a ceiling: 2 m by 4.
        for (int n = 0; n < 12; n++)
        {
            ShapeDef half = _cat.Shapes.First(h => h.Id == "half");
            int rot = Enumerable.Range(0, Orientations.Count).First(r => half.TurnedTo(r).Any(f => f.Slot == Dir.NegY && f.Normal.Y < -0.99f && f.Points.All(v => MathF.Abs(v.Y) < 0.01f)));
            var at = new Int3(rand.Next(-30, 30), rand.Next(-30, 30), rand.Next(-30, 30));
            var l = new Lining(LiningKind.Smooth, rand.Next(2), rand.Next(4));
            int w = rand.Next(2, 6), h = rand.Next(5, 9);
            var s = new Structure(_cat);
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                {
                    s.Set(at + new Int3(x, 0, z), Building.Make(s, _cat.Type("iron-plated"), shape: half, rot: rot));
                    s.SetLining(at + new Int3(x, 0, z), Dir.NegY, l);
                }
            List<Vector3> strips = Strips(s);
            for (int x = 0; x < w; x++)
                for (int z = 0; z < h; z++)
                    foreach (Dir e in new[] { Dir.PosX, Dir.PosZ })
                    {
                        Int3 p = at + new Int3(x, 0, z), q = p + e.Vec();
                        if (e == Dir.PosX ? x + 1 >= w : z + 1 >= h) continue;
                        bool wanted = ChunkMesher.SheetOf(l, p, Dir.NegY) != ChunkMesher.SheetOf(l, q, Dir.NegY);
                        bool there = strips.Any(v => MathF.Abs((v - Mid(p)).Dot(Mid(e.Vec())) - 0.5f) < 0.04f && MathF.Abs((v - Mid(p)).Dot(Mid((e == Dir.PosX ? Dir.PosZ : Dir.PosX).Vec()))) < 0.45f);
                        if (wanted) wide++;
                        if (wanted != there) broad ??= $"{w} by {h} at {at}, {p} to {q}: {(wanted ? "none" : "one")}";
                    }
        }
        if (joints < 60 || wide < 40 || ends < 8) throw new InvalidOperationException($"SET-UP MISS: {joints} joints along walls, {wide} in ceilings, {ends} at an overhang's ends");
        Check(off == null, $"a slope at a wall's head, and an overhang one block wide, have their joints where the wall's are ({joints} joints; {off ?? "-"})");
        Check(bent == null, $"over a window, an overhang's underside has its side's joints from end to end, where it bends down too, a lamp or a thinner slope beside it ({ends} at the bends; {bent ?? "-"})");
        Check(across_ == null, $"and a slope two blocks deep has none across its lean ({across_ ?? "-"})");
        Check(broad == null, $"and a lowered ceiling of half blocks has a ceiling's, 2 m by 4 ({wide} joints; {broad ?? "-"})");
    }

    static int On(Int3 p, Dir d) => d.Axis() switch { 0 => p.X, 1 => p.Y, _ => p.Z };

    void Carpets(Random rand)
    {
        // Every shape turned at random, every type of block, every side: on a whole block's floor where the steel plates go, and nowhere else.
        int tried = 0, laid = 0;
        string wrong = null;
        void Try(Block b, Structure s, string what, bool whole = true)
        {
            s.Set(Int3.Zero, b);
            foreach (Dir d in Dirs.All)
            {
                bool steel = s.SetLining(Int3.Zero, d, new Lining(LiningKind.Smooth));
                s.SetLining(Int3.Zero, d, default);
                bool carpet = s.SetLining(Int3.Zero, d, new Lining(LiningKind.Carpet)), there = s.LiningAt(Int3.Zero, d).Kind == LiningKind.Carpet;
                tried++;
                if (carpet) laid++;
                if (carpet != (steel && whole && d == Dir.PosY) || there != carpet) wrong ??= $"{what}, {d}: steel {steel}, carpet {carpet}, there {there}";
                s.SetLining(Int3.Zero, d, default);
            }
        }
        foreach (ShapeDef shape in _cat.Shapes)
        {
            var s = new Structure(_cat);
            Try(Building.Make(s, _cat.Type("iron-plated"), shape: shape, rot: rand.Next(Orientations.Count)), s, $"iron plate, {shape.Id}", shape.IsCube);
        }
        foreach (BlockType type in _cat.Types.Skip(1).Where(t => !t.IsCore))
        {
            var s = new Structure(_cat);
            Try(Building.Make(s, type), s, type.Id);
        }
        Check(wrong == null && laid > 3 && laid < tried / 6, $"carpet goes on a flat floor where the steel plates do, and nowhere else ({laid} of {tried} sides; {wrong ?? "-"})");

        // A floor of mixed plating across chunks, in two coats: no edge inside it, and a bound one all round.
        int wide = rand.Next(5, 9), deep = rand.Next(5, 9);
        var at = new Int3(rand.Next(-20, 20), rand.Next(-20, 20), rand.Next(-20, 20));
        Structure Floor(Lining over)
        {
            var s = new Structure(_cat);
            string[] plates = { "iron-plated", "hardened-plated", "combat-plated", "concrete-plated" };
            for (int x = 0; x < wide; x++)
                for (int z = 0; z < deep; z++)
                {
                    Int3 p = at + new Int3(x, 0, z);
                    s.Set(p, Building.Make(s, _cat.Type(plates[(x + 3 * z) % plates.Length])));
                    Building.PaintFace(s, p, Dir.PosY, Paint.Solid(x < wide / 2 ? 0x7a5040u : 0x2c4a50u));
                    s.SetLining(p, Dir.PosY, over);
                }
            s.SetCore(at + new Int3(0, -1, 0), Building.Make(s, _cat.CoreType), Claim.Sleepers);
            return s;
        }
        List<(Tri T, int Flags)> Drawn(Structure s) => s.Chunks.Keys.SelectMany(c => Tris(ChunkMesher.Build(s, c, colliders: false).Opaque)).Where(t => t.A.Y > at.Y + 0.5001f || t.B.Y > at.Y + 0.5001f || t.C.Y > at.Y + 0.5001f)
            .Select(t => (t, (int)t.Look.Item2.Y)).ToList();
        const int Finish = BlockMaterials.Pile | BlockMaterials.Binding; // (the bits that tell pile, bound edge and grip apart)
        float Area(List<(Tri T, int Flags)> of, int finish) => of.Where(t => (t.Flags & Finish) == finish && t.T.Out.Y > 0.99f).Sum(t => (t.T.B - t.T.A).Cross(t.T.C - t.T.A).Length() / 2f);
        bool Inside(Tri t) => new[] { t.A, t.B, t.C }.All(v => v.X > at.X - 0.4f && v.X < at.X + wide - 0.6f && v.Z > at.Z - 0.4f && v.Z < at.Z + deep - 0.6f);
        List<(Tri T, int Flags)> rug = Drawn(Floor(new Lining(LiningKind.Carpet))), steel = Drawn(Floor(new Lining(LiningKind.Smooth)));
        int cuts = rug.Count(t => t.T.Out.Y < 0.99f && Inside(t.T)), joints = steel.Count(t => t.T.Out.Y < 0.99f && Inside(t.T));
        float pile = Area(rug, BlockMaterials.Pile), bound = Area(rug, BlockMaterials.Binding), whole = (wide - 0.008f) * (deep - 0.008f);
        Check(cuts == 0 && joints > 0 && MathF.Abs(pile + bound - whole) < 0.01f && bound > 0.01f && bound < 0.1f * (wide + deep), $"carpet runs through as one piece over any plating, across chunks, and ends in a thin bound edge ({wide} by {deep} m: {cuts} edges inside it, {joints} in steel; {pile:F2} m2 of pile and {bound:F2} of edge, of {whole:F2})");

        // In a file: its own letter. What was written before there was carpet reads, is drawn and is written again as the steel it was.
        string text = Blueprint.Save(Floor(new Lining(LiningKind.Carpet)));
        Structure back = Blueprint.Load(text, _cat, out List<string> errors);
        int kept = back.Blocks().Count(b => back.LiningAt(b.pos, Dir.PosY).Kind == LiningKind.Carpet);
        Check(errors.Count == 0 && kept == wide * deep && text.Contains("lined=+y:k00") && Blueprint.Save(back) == text, $"a structure's file keeps its carpet ({kept} of {wide * deep} blocks)");

        // Saved once, then changed: a structure keeps what it last wrote until something on it counts as a change (Structure.Touched).
        Structure home = Floor(new Lining(LiningKind.Smooth));
        Int3 one = at + new Int3(1, 0, 1);
        string first = Blueprint.Save(home);
        int touched = home.Touched;
        home.SetLining(one, Dir.PosY, new Lining(LiningKind.Carpet));
        string second = Blueprint.Save(home);
        bool noted = home.Touched != touched;
        touched = home.Touched;
        home.SetLining(one, Dir.PosY, default);
        string third = Blueprint.Save(home);
        noted &= home.Touched != touched;
        LiningKind? Read(string file) => Blueprint.Load(file, _cat, out _)?.LiningAt(one, Dir.PosY).Kind;
        Check(noted && Read(first) == LiningKind.Smooth && Read(second) == LiningKind.Carpet && Read(third) == LiningKind.None,
            $"carpet laid, then taken up, after a save is in the next one, and counts as a change to the structure (saved as {Read(first)}, {Read(second)}, {Read(third)}; {(noted ? "each noted" : "not noted")})");

        var said = new List<string>();
        foreach (string old in new[] { "s00", "s13", "c00", "c12", "h01" })
        {
            string before = text.Replace("+y:k00", $"+y:{old}");
            Structure was = Blueprint.Load(before, _cat, out errors);
            List<(Tri T, int Flags)> drawn = Drawn(was);
            bool steels = was.Blocks().Where(b => !was.TypeOf(b.block).IsCore).All(b => was.LiningAt(b.pos, Dir.PosY).Kind is LiningKind.Smooth or LiningKind.Heavy or LiningKind.Cross);
            if (errors.Count > 0 || !steels || Area(drawn, BlockMaterials.Grip) < 0.3f * whole || Area(drawn, BlockMaterials.Pile) > 0f || Blueprint.Save(was) != before) said.Add(old);
        }
        Check(said.Count == 0, $"a floor written before there was carpet is steel plates still ({(said.Count == 0 ? "each way it was written" : $"not {string.Join(", ", said)}")})");
        Blueprint.Load(text.Replace("+y:k00", "+x:k00"), _cat, out errors);
        Check(errors.Count > 0, $"a file with carpet on a wall is told so ({(errors.Count > 0 ? errors[0] : "nothing said")})");
    }

    /// <summary>The blocks round a spot, each with the sides it has covered: what a corner is made of.</summary>
    string About(Structure s, Vector3 at)
    {
        var said = new List<string>();
        for (int x = (int)MathF.Round(at.X - 0.6f); x <= (int)MathF.Round(at.X + 0.6f); x++)
            for (int y = (int)MathF.Round(at.Y - 0.6f); y <= (int)MathF.Round(at.Y + 0.6f); y++)
                for (int z = (int)MathF.Round(at.Z - 0.6f); z <= (int)MathF.Round(at.Z + 0.6f); z++)
                {
                    var p = new Int3(x, y, z);
                    if (!s.TryGet(p, out Block b)) continue;
                    said.Add($"{x},{y},{z} {s.TypeOf(b).Id}{(b.Hp < _cat.MaxHp(b) ? " worn" : "")}{string.Concat(Dirs.All.Where(d => s.LiningAt(p, d).Kind != LiningKind.None).Select(d => $" {d}:{s.LiningAt(p, d).Kind}"))}");
                }
        return string.Join("; ", said);
    }

    /// <summary>What isn't plated takes no covering, and a wall without any is drawn as it always was.</summary>
    void Bare(Random rand)
    {
        var s = new Structure(_cat);
        s.Set(Int3.Zero, Building.Make(s, _cat.Type("generator-t1")));
        bool device = s.SetLining(Int3.Zero, Dir.PosZ, new Lining(LiningKind.Heavy)), nothing = s.SetLining(new Int3(40, 0, 0), Dir.PosZ, new Lining(LiningKind.Heavy));
        s.Set(new Int3(8, 0, 0), Building.Make(s, _cat.Type("glass-plated")));
        bool window = s.SetLining(new Int3(8, 0, 0), Dir.PosZ, new Lining(LiningKind.Smooth)); // (its glass is drawn whole: a sheet beside it ends at it)
        Check(!device && !nothing && !window && !s.AnyLined, $"a device, a window and an empty cell take no covering (device {device}, window {window}, empty {nothing})");
        var (a, _, _) = Room(rand);
        foreach (var (p, _) in a.Blocks().ToList()) foreach (Dir d in Dirs.All) a.SetLining(p, d, default);
        Structure b = Blueprint.Load(Blueprint.Save(a), _cat, out _);
        int unlike = a.Chunks.Keys.Count(c => !Same(ChunkMesher.Build(a, c, colliders: false), ChunkMesher.Build(b, c, colliders: false)));
        Check(unlike == 0 && !Blueprint.Save(a).Contains("lined="), $"a wall bared again is drawn and saved as one never covered ({unlike} chunks unlike)");
    }

    /// <summary>Is a face met from behind? (Asked again a tenth of a millimetre aside: on the very edge of a shape its near and its far side are met at once.)</summary>
    static bool Behind(List<Tri> tris, Vector3 from, Vector3 way) => Nearest(tris, from, way).Near is { Tri: >= 0 } n && tris[n.Tri].Out.Dot(way) > 1e-4f;

    /// <summary>Are two unlike faces met at one place? (Asked again a hair aside: on the very line where two pieces of one plane join, a look meets both.)</summary>
    static bool Both(List<Tri> tris, Vector3 from, Vector3 way)
    {
        var (near, second) = Nearest(tris, from, way);
        return near.Tri >= 0 && second.Tri >= 0 && second.Far - near.Far < 2e-4f && tris[second.Tri].Out.Dot(tris[near.Tri].Out) > 0.999f && tris[second.Tri].Look != tris[near.Tri].Look;
    }

    static float Roll(Random r) => r.NextSingle() - 0.5f;
    static Vector3 Mid(Int3 c) => new(c.X, c.Y, c.Z);

    /// <summary>A room of random size, pillars in it and holes and windows in its walls, lying across chunks, its walls covered; and the cells of air in it.</summary>
    (Structure, List<Int3>, Int3) Room(Random rand)
    {
        var s = new Structure(_cat);
        var low = new Int3(rand.Next(-20, 20), rand.Next(-20, 20), rand.Next(-20, 20));
        var size = new Int3(rand.Next(3, 9), rand.Next(2, 6), rand.Next(3, 9));
        string[] plates = { "iron-plated", "hardened-plated", "combat-plated", "concrete-plated" };
        uint[] coats = { 0xd8d3c6, 0x3f6f86, 0x8a4a3a };
        bool Inside(Int3 p) => p.X > low.X && p.Y > low.Y && p.Z > low.Z && p.X <= low.X + size.X && p.Y <= low.Y + size.Y && p.Z <= low.Z + size.Z;
        var air = new List<Int3>();
        for (int x = low.X - 1; x <= low.X + size.X + 2; x++)
            for (int y = low.Y - 1; y <= low.Y + size.Y + 2; y++)
                for (int z = low.Z - 1; z <= low.Z + size.Z + 2; z++)
                {
                    var p = new Int3(x, y, z);
                    if (Inside(p) && rand.Next(9) > 0) { air.Add(p); continue; }
                    int roll = rand.Next(30);
                    if (roll == 0 && !Inside(p)) continue; // a hole
                    s.Set(p, Building.Make(s, _cat.Type(roll == 1 ? "glass-plated" : plates[rand.Next(plates.Length)])));
                    Paint coat = Paint.Solid(coats[rand.Next(coats.Length)]);
                    foreach (Dir d in Dirs.All) Building.PaintFace(s, p, d, coat);
                }
        // One whole structure on a core, as its file must be: nothing that joins on nowhere.
        var core = new Int3(low.X - 2, low.Y, low.Z);
        s.Set(core + Dir.PosX.Vec(), Building.Make(s, _cat.Type("iron-plated")));
        s.SetCore(core, Building.Make(s, _cat.CoreType), Claim.Sleepers);
        HashSet<Int3> joined = Connectivity.Reachable(s, core);
        foreach (var (p, _) in s.Blocks().ToList()) if (!joined.Contains(p)) { s.Clear(p); if (Inside(p)) air.Add(p); }
        var kinds = Dirs.All.Select(_ => new Lining((LiningKind)rand.Next(1, 4), rand.Next(2), rand.Next(4))).ToArray();
        int split = low.X + rand.Next(1, size.X + 1); // (the floor is carpet up to here, steel past it)
        foreach (Int3 p in air)
            foreach (Dir d in Dirs.All)
                if (rand.Next(12) > 0) s.SetLining(p + d.Vec(), (Dir)((int)d ^ 1), d == Dir.NegY && p.X <= split ? new Lining(LiningKind.Carpet) : kinds[(int)d]);
        return (s, air, core);
    }

    static List<Tri> Faces(Structure s) => s.Chunks.Keys.SelectMany(c => Tris(ChunkMesher.Build(s, c, colliders: false).Opaque)).ToList();

    readonly record struct Tri(Vector3 A, Vector3 B, Vector3 C, Vector3 Out, (Color, Vector2) Look);

    static IEnumerable<Tri> Tris(MeshBuffers m)
    {
        for (int i = 0; i < m.Indices.Count; i += 3)
        {
            Vector3 a = m.Vertices[m.Indices[i]], b = m.Vertices[m.Indices[i + 1]], c = m.Vertices[m.Indices[i + 2]], n = (c - a).Cross(b - a);
            if (n.LengthSquared() < 1e-14f) continue;
            yield return new Tri(a, b, c, n.Normalized(), (m.Colors[m.Indices[i]], m.UV2s[m.Indices[i]])); // (the engine shows a face from where its corners run clockwise)
        }
    }

    static ((int Tri, float Far) Near, (int Tri, float Far) Second) Nearest(List<Tri> tris, Vector3 from, Vector3 way)
    {
        (int, float) near = (-1, float.MaxValue), second = (-1, float.MaxValue);
        for (int i = 0; i < tris.Count; i++)
        {
            Tri t = tris[i];
            float along = way.Dot(t.Out);
            if (MathF.Abs(along) < 1e-6f) continue;
            float far = (t.A - from).Dot(t.Out) / along;
            if (far <= 1e-4f || far >= second.Item2) continue;
            Vector3 at = from + way * far;
            if (Past(t.A, t.B) || Past(t.B, t.C) || Past(t.C, t.A)) continue;
            bool Past(Vector3 a, Vector3 b) => (at - a).Dot(t.Out.Cross(b - a)) > 1e-5f * (b - a).Length(); // (a hundredth of a millimetre, however short the edge)
            if (far < near.Item2) (second, near) = (near, (i, far));
            else second = (i, far);
        }
        return (near, second);
    }

    static bool Same(ChunkMeshData a, ChunkMeshData b) =>
        a != null && a.Opaque.Vertices.SequenceEqual(b.Opaque.Vertices) && a.Opaque.Colors.SequenceEqual(b.Opaque.Colors) && a.Opaque.UV2s.SequenceEqual(b.Opaque.UV2s) && a.Opaque.Indices.SequenceEqual(b.Opaque.Indices);
}

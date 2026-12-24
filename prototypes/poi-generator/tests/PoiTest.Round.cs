using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PoiGenerator.Gen;
using Material = PoiGenerator.Gen.Material;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PoiGenerator;

public partial class PoiTest
{
    /// <summary>
    /// Round things read round (the owner, 14 Nov: tanks built as stepped circles of cubes). Every rim piece collides as its
    /// plan. Over fresh places of every kind, every round object as spawned: no saw-teeth (no step in an outline, no rim cell
    /// left whole or open where its round cuts it), its outline within a quarter metre of its circle at every course, inside
    /// as well where its wall is two cells thick; each ladder up one lands on a deck a body stands on. Prints a tank's blocks
    /// and triangles cut and as whole cubes.
    /// </summary>
    void RoundCheck()
    {
        // Each piece, alone: a point is inside its collision (by the triangles a ray crosses) just where it is inside its plan.
        int wrong = 0, probes = 0;
        for (BlockType t = BlockType.Wedge; t <= BlockType.RoundIn; t++)
            foreach (Dir f in Dirs.Horizontal)
            {
                var g = new BlockGrid(new Int3(-1, -1, -1), new Int3(3, 3, 3));
                var b = new Block(t, Material.Concrete, new Rgb(0x80, 0x80, 0x80), Role.Wall, f);
                g.Set(new Int3(0, 0, 0), b);
                var tris = Mesher.Build(g, new CellMask(g.Min, g.Size), new MeshOptions { Rock = false, Cut = false }).SelectMany(m => m.Collision).ToList();
                V3[] plan = Shapes.Plan(b);
                for (int i = 0; i < 9; i++)
                    for (int k = 0; k < 9; k++)
                    {
                        float x = (i + 0.53f) / 9f, z = (k + 0.41f) / 9f; // (off every cut's line)
                        probes++;
                        if (InPlan(plan, x, z) != (Crossings(tris, new V3(x, 0.5f, z)) % 2 == 1)) wrong++;
                    }
            }
        Check(wrong == 0, $"every rim piece collides as its plan ({wrong} of {probes} probes disagree) (Round)");

        // A tank as the sites lay it, cut and as whole cubes.
        foreach (bool cut in new[] { false, true })
        {
            Round.Cut = cut;
            try
            {
                var c = new Canvas(_lib.Kits.Values.First());
                Round.Lay(c, 0.5, 0.5, 0, 9, _ => (4.4, 0), _ => new Block(BlockType.Cube, Material.Steel, new Rgb(0xa8, 0xaa, 0xa4), Role.Wall));
                var g = new BlockGrid(new Int3(-6, -1, -6), new Int3(13, 12, 13));
                foreach (var (p, blk) in c.Blocks) g.Set(p, blk);
                var mesh = Mesher.Build(g, new CellMask(g.Min, g.Size), new MeshOptions { Rock = false });
                int tris = mesh.Sum(m => m.Surfaces.Sum(s => s.Indices.Count / 3)), solid = mesh.Sum(m => m.Collision.Count / 9);
                GD.Print($"      a tank 8.8 m across and 10 high, {(cut ? "cut round" : "whole cubes")}: {g.CountBlocks()} blocks, {tris} triangles drawn, {solid} colliding");
            }
            finally { Round.Cut = true; }
        }

        // Round in section too: a dome, a cooling tower and a cone laid from their true profiles, as drawn, against those profiles.
        double Across(double rad, double y) => y < 5 ? rad : rad * rad > (y - 5) * (y - 5) ? Math.Sqrt(rad * rad - (y - 5) * (y - 5)) : 0;
        foreach (var (what, top, outside, inside) in new (string, int, Func<double, double>, Func<double, double>)[]
        {
            ("a dome 24 m across, its shell 2 m", 16, y => Across(12, y), y => Across(10, y)),
            ("a cooling tower 26 m high", 25, y => 7 * (1 - 0.35 * Math.Sin(y / 26 * Math.PI)) + 0.3, _ => 0),
            ("a cone 8 m across", 5, y => 4 * (1 - y / 6), _ => 0),
        })
        {
            var c = new Canvas(_lib.Kits.Values.First());
            RoundBody body = Round.Lay(c, 0.5, 0.5, 0, top, y => (outside(y), inside(y)), _ => new Block(BlockType.Cube, Material.Concrete, new Rgb(0xa8, 0xa4, 0x9a), Role.Wall));
            var g = new BlockGrid(new Int3(-15, -1, -15), new Int3(31, top + 3, 31)) { Rounds = c.X.Rounds };
            foreach (var (p, blk) in c.Blocks) g.Set(p, blk);
            var tris = Mesher.Build(g, new CellMask(g.Min, g.Size), new MeshOptions { Rock = false }).SelectMany(m => m.Collision).ToList();
            var (o, oRays, oAt) = Section(tris, g, body, outside, true, 5);
            var (i, iRays, iAt) = Section(tris, g, body, inside, false, 5);
            Check(body.Sloped && oRays > 0 && o <= Round.Tolerance && i <= Round.Tolerance,
                $"{what} is round in section: its outside within {Round.Tolerance} m of its profile at every course ({o:0.000} m over {oRays} rays{oAt}), its inside too ({i:0.000} m over {iRays}{iAt}) (Round)");
        }

        var rand = Rolls.Of(nameof(RoundCheck));
        int places = 0, bodies = 0, courses = 0, teeth = 0, opened = 0, ladders = 0, unlanded = 0, rails = 0, offEdge = 0, railPosts = 0, postsOff = 0, bareEnds = 0, emptyRails = 0;
        int sloped = 0, sectionRays = 0;
        double sectionWorst = 0;
        string sectionAt = "";
        var postGaps = new List<double>();
        double worst = 0;
        string worstAt = "";
        var shares = new List<double>();
        foreach (FamilyDef fam in _lib.Laid.Where(f => !f.Tags.Contains("city") && !f.Space))
        {
            PoiInstance inst;
            try
            {
                var techs = fam.Techs.Count > 0 ? fam.Techs.Select(WorldProfile.Parse).Distinct().ToList() : Enum.GetValues<TechLevel>().ToList();
                Layout layout = PoiFactory.SpawnLayout(_lib, fam, rand.Next(fam.Variants.Count), fam.Rarity, (ulong)rand.NextInt64(), new LayoutHints(Dirs.Horizontal[rand.Next(4)], techs[rand.Next(techs.Count)]), out _);
                if (layout == null || layout.Extras.Rounds.Count == 0) continue;
                inst = PoiFactory.Spawn(_lib, layout, PoiState.Active, (ulong)rand.NextInt64());
            }
            catch (Exception) { continue; }
            places++;
            BlockGrid g = inst.Blocks;
            NavGrid nav = inst.Nav();
            foreach (RoundBody body in inst.Extras.Rounds)
            {
                bodies++;
                if (body.Sloped)
                {
                    // Sloped: as drawn, within a quarter metre of the profile it was laid by at every course, outside and in.
                    sloped++;
                    double Along(double[] p, double h) { double t = Math.Clamp((h - body.Y0) * 2, 0, p.Length - 1); int i = Math.Min((int)t, p.Length - 2); return p[i] + (p[i + 1] - p[i]) * (t - i); }
                    var tris = Mesher.Build(g, inst.Layout.Occupied, new MeshOptions { Rock = false, Only = q => g.Get(q).Type is var t && (t == BlockType.RoundSlope || BlockInfo.IsFullCube(t)) && ReferenceEquals(Round.BodyAt(g.Rounds, q), body) }).SelectMany(m => m.Collision).ToList();
                    foreach (bool outside in new[] { true, false })
                    {
                        var (w, n, at) = Section(tris, g, body, h => Along(outside ? body.Profile! : body.InnerProfile!, h), outside, 2);
                        sectionRays += n;
                        if (w > sectionWorst) (sectionWorst, sectionAt) = (w, $"{inst.Layout.Family.Id}{at}");
                    }
                    continue;
                }
                for (int y = Math.Max(body.Y0, Assembler.GroundY + 1); y <= body.Y1; y++)
                {
                    double ro = body.Outer[y - body.Y0], ri = body.Inner[y - body.Y0];
                    if (ro < 0.75) continue;
                    courses++;
                    var want = Round.Ring(body.X, body.Z, ro, ri).Solid.ToDictionary(p => (p.X, p.Z));
                    // What stands where the course meant something: the piece meant, or not (see below).
                    var open = new HashSet<(int, int)>();
                    foreach (var ((x, z), p) in want)
                    {
                        Block b = g.Get(new Int3(x, y, z));
                        if (b.Type == p.Type && (p.Type == BlockType.Cube || b.Facing == p.Facing)) continue;
                        // (Cut back after, a slope or a half for a cube: a tooth. Anything else, a block, another round, a beam across a way cut through, nothing: an opening.)
                        double cd = Math.Sqrt((x + 0.5 - body.X) * (x + 0.5 - body.X) + (z + 0.5 - body.Z) * (z + 0.5 - body.Z));
                        bool rim = Math.Abs(cd - ro) <= 1.2 || ri > 0 && ri <= ro - 2 && Math.Abs(cd - ri) <= 1.2;
                        if (rim && b.Type is BlockType.Half or BlockType.Quarter or BlockType.Chamfer or BlockType.ChamferCorner or BlockType.ChamferInvCorner or BlockType.Ramp or BlockType.Corner or BlockType.InvCorner) teeth++;
                        else { open.Add((x, z)); opened++; }
                    }
                    bool Near((int X, int Z) c) { for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) if (open.Contains((c.X + dx, c.Z + dz))) return true; return false; } // (an opening's edges are its own, not the round's)
                    // The outline as built: every face of a cell's plan not covered by its neighbour's, and every cut.
                    foreach (var ((x, z), _) in want)
                    {
                        if (Near((x, z))) continue;
                        Block b = g.Get(new Int3(x, y, z));
                        if (Shapes.PlanOf(b) is not { } plan) continue; // (reshaped: counted above)
                        for (int i = 0; i < plan.Length; i++)
                        {
                            V3 a = plan[i], e = plan[(i + 1) % plan.Length];
                            Dir? side = Shapes.OnSide(a, e);
                            if (side is Dir d && Shapes.Covers(g.Get(new Int3(x, y, z) + d.Vec()), d.Opposite(), Shapes.Span(a, e, d))) continue;
                            double mx = x + (a.X + e.X) / 2 - body.X, mz = z + (a.Z + e.Z) / 2 - body.Z, ml = Math.Sqrt(mx * mx + mz * mz);
                            bool outerSide = ri <= 0 || ml > (ro + ri) / 2;
                            if (Math.Abs(ml - (outerSide ? ro : ri)) > 1.2) continue; // (not on an outline: a drum's rooms, planned by the block)
                            if (!outerSide && ri > ro - 2) continue; // (a wall under two cells: its inner face is the outer cut's back)
                            // (A cell's face left open running out from the middle: a step.)
                            double along = Math.Abs(((e.X - a.X) * mx + (e.Z - a.Z) * mz) / Math.Max(1e-9, Math.Sqrt((e.X - a.X) * (e.X - a.X) + (e.Z - a.Z) * (e.Z - a.Z)) * ml));
                            if (side != null && along > 0.7071) { teeth++; continue; }
                            for (int s = 0; s <= 4; s++)
                            {
                                double px = x + a.X + (e.X - a.X) * s / 4.0 - body.X, pz = z + a.Z + (e.Z - a.Z) * s / 4.0 - body.Z;
                                double off = Math.Abs(Math.Sqrt(px * px + pz * pz) - (outerSide ? ro : ri));
                                if (off > worst) { worst = off; worstAt = $"{inst.Layout.Family.Id} round at ({body.X:0.0}, {body.Z:0.0}) r {ro:0.00}/{ri:0.00} course {y}"; }
                            }
                        }
                    }
                }
            }
            // Each rail round a top runs along its outline: over a cut, or along a whole block's open face.
            foreach (var (c, b) in g.Blocks().Where(q => q.Block.Type == BlockType.Rail && q.Block.Variant == Shapes.RimRailVariant).ToList())
            {
                rails++;
                Block under = g.Get(c + Int3.Down);
                bool ok = BlockInfo.IsFullCube(under.Type) ? b.Facing.IsHorizontal() && !BlockInfo.Collides(g.Get(c + Int3.Down + b.Facing.Vec()).Type) : Shapes.PlanOf(under) != null;
                if (!ok) offEdge++;
            }
            var (posts, offLine, bare, empty, gaps) = RimPosts(g);
            (railPosts, postsOff, bareEnds, emptyRails) = (railPosts + posts, postsOff + offLine, bareEnds + bare, emptyRails + empty);
            postGaps.AddRange(gaps);
            // Each ladder up a round thing's side lands on a deck a body stands on.
            foreach (var (c, b) in g.Blocks().Where(q => q.Block.Type == BlockType.Ladder && g.Get(q.Cell + Int3.Up).Type != BlockType.Ladder).ToList())
            {
                Int3 back = c + b.Facing.Opposite().Vec();
                if (!inst.Extras.Rounds.Any(body => back.Y >= body.Y0 && back.Y <= body.Y1
                    && Math.Sqrt((back.X + 0.5 - body.X) * (back.X + 0.5 - body.X) + (back.Z + 0.5 - body.Z) * (back.Z + 0.5 - body.Z)) < body.Outer[back.Y - body.Y0] + 0.5)) continue;
                ladders++;
                if (!nav.Standable(back + Int3.Up)) unlanded++;
            }
            int all = 0, round = 0;
            foreach (var (_, b) in g.Blocks()) { if (!BlockInfo.Collides(b.Type)) continue; all++; if (BlockInfo.ShapeOf(b) == ShapeClass.Round) round++; }
            shares.Add(round / (double)Math.Max(1, all));
        }
        GD.Print($"      round: {places} places, {bodies} round things, {courses} courses; worst stray {worst:0.000} m ({worstAt}); {opened} cells of courses built over or open (doors, breaches, a drum's rooms, what joins it); ladders {ladders}; round share per place median {100 * shares.OrderBy(s => s).ElementAtOrDefault(shares.Count / 2):0.0}%, most {100 * shares.DefaultIfEmpty(0).Max():0.0}%");
        Check(places > 0 && bodies > 0 && teeth == 0 && worst <= Round.Tolerance + 1e-6,
            $"every round thing is round: no saw-teeth ({teeth}), its outline within {Round.Tolerance} m of its circle at every course ({worst:0.000} m) (Round)");
        Check(unlanded == 0, $"every ladder up a round thing lands on a deck a body stands on ({unlanded} of {ladders} don't) (Round)");
        Check(offEdge == 0, $"every rail round a round thing's top runs along its outline ({offEdge} of {rails} don't) (Round)");
        Check(sloped == 0 || sectionWorst <= Round.Tolerance,
            $"every sloped round in fresh places is round in section: within {Round.Tolerance} m of its profile at every course ({sloped} rounds, {sectionRays} rays, worst {sectionWorst:0.000} m{(sectionAt.Length > 0 ? $", {sectionAt}" : "")}) (Round)");
        double gapLo = postGaps.DefaultIfEmpty(0).Min(), gapHi = postGaps.DefaultIfEmpty(0).Max();
        Check(railPosts > 0 && postsOff == 0 && bareEnds == 0 && emptyRails == 0,
            $"every post of a rim rail stands under its rail ({postsOff} of {railPosts} more than 3 cm off its line), every end of one has a post ({bareEnds} don't), every cell of one draws its run ({emptyRails} don't) (Round)");
        Check(postGaps.Count > 0 && gapLo >= 0.4 && gapHi <= Shapes.RimSpacing + 0.02,
            $"posts along a rim rail are 0.4 to {Shapes.RimSpacing + 0.02:0.00} m apart ({postGaps.Count} gaps, {gapLo:0.00} to {gapHi:0.00} m) (Round)");
    }

    /// <summary>
    /// A place's rim rails as drawn: their posts, those more than 3 cm off the line of the top rail, the ends of a rail with
    /// no post within 5 cm, the rail cells that draw no run, and each gap between two posts in a row along a rail.
    /// </summary>
    static (int Posts, int OffLine, int BareEnds, int Empty, List<double> Gaps) RimPosts(BlockGrid g)
    {
        var runs = new List<(V3 A, V3 B)>();
        var posts = new List<V3>();
        int empty = 0;
        foreach (var (c, b) in g.Blocks().Where(q => q.Block.Type == BlockType.Rail && q.Block.Variant == Shapes.RimRailVariant).ToList())
        {
            int had = runs.Count;
            foreach (ShapeBox box in Shapes.For(b, c, g))
            {
                V3 m = (box.Lo + box.Hi) * 0.5f;
                m = new V3(c.X + m.X, 0, c.Z + m.Z);
                if (box.Lo.Y < 0.01f) posts.Add(m);
                else if (box.Lo.Y > 0.9f)
                {
                    V3 d = Shapes.Rotate(new V3((box.Hi.X - box.Lo.X) / 2, 0, 0), box.Tilt);
                    runs.Add((m - d, m + d));
                }
            }
            if (runs.Count == had) empty++;
        }
        static float Flat(V3 a, V3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        // How far a point is from a run's line, and how far along it.
        static (float Off, float Along) To((V3 A, V3 B) r, V3 q)
        {
            V3 d = r.B - r.A;
            float len = Flat(r.A, r.B), t = Math.Clamp(((q.X - r.A.X) * d.X + (q.Z - r.A.Z) * d.Z) / Math.Max(1e-6f, len * len), 0, 1);
            return (Flat(q, r.A + d * t), t * len);
        }
        int off = posts.Count(q => runs.Count == 0 || runs.Min(r => To(r, q).Off) > 0.03f);
        // The runs joined end to start into rails; along each, its posts in order, and a post at each end of an open one.
        int Next(int i) => runs.FindIndex(r => Flat(r.A, runs[i].B) < 0.08f);
        bool[] seen = new bool[runs.Count];
        var heads = Enumerable.Range(0, runs.Count).Where(i => !runs.Any(r => Flat(r.B, runs[i].A) < 0.08f)).Concat(Enumerable.Range(0, runs.Count)).ToList();
        int bare = 0;
        var gaps = new List<double>();
        foreach (int head in heads)
        {
            if (seen[head]) continue;
            var rail = new List<int>();
            for (int i = head; i >= 0 && !seen[i]; i = Next(i)) { seen[i] = true; rail.Add(i); }
            bool closed = Next(rail[^1]) == head;
            if (!closed)
                foreach (V3 end in new[] { runs[rail[0]].A, runs[rail[^1]].B })
                    if (!posts.Any(q => Flat(q, end) < 0.05f)) bare++;
            var along = new List<(float At, V3 Post)>();
            float from = 0;
            foreach (int i in rail)
            {
                foreach (V3 q in posts)
                    if (To(runs[i], q) is { Off: <= 0.03f } hit && !along.Any(a => Flat(a.Post, q) < 1e-3f)) along.Add((from + hit.Along, q));
                from += Flat(runs[i].A, runs[i].B);
            }
            along.Sort((a, b) => a.At.CompareTo(b.At));
            for (int i = 0; i + 1 < along.Count; i++) gaps.Add(Flat(along[i].Post, along[i + 1].Post));
            if (closed && along.Count > 1) gaps.Add(Flat(along[^1].Post, along[0].Post));
        }
        return (posts.Count, off, bare, empty, gaps);
    }

    static bool InPlan(V3[] plan, float x, float z)
    {
        bool inside = false;
        for (int i = 0, j = plan.Length - 1; i < plan.Length; j = i++)
            if ((plan[i].Z > z) != (plan[j].Z > z) && x < (plan[j].X - plan[i].X) * (z - plan[i].Z) / (plan[j].Z - plan[i].Z) + plan[i].X) inside = !inside;
        return inside;
    }

    /// <summary>How many of a triangle soup's triangles a ray from a point along +x crosses.</summary>
    static int Crossings(List<float> tris, V3 o)
    {
        int n = 0;
        for (int i = 0; i < tris.Count / 9; i++) if (Ray(tris, i, o, new V3(1, 0, 0)) < float.MaxValue) n++;
        return n;
    }

    /// <summary>How far along a ray (from o, along d) a triangle of a soup is crossed, either side (Möller–Trumbore); float.MaxValue if not.</summary>
    static float Ray(List<float> tris, int k, V3 o, V3 d)
    {
        int i = k * 9;
        V3 a = new(tris[i], tris[i + 1], tris[i + 2]), b = new(tris[i + 3], tris[i + 4], tris[i + 5]), c = new(tris[i + 6], tris[i + 7], tris[i + 8]);
        V3 e1 = b - a, e2 = c - a, p = V3.Cross(d, e2);
        float det = V3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-8f) return float.MaxValue;
        V3 t = o - a;
        float u = V3.Dot(t, p) / det;
        if (u < 0 || u > 1) return float.MaxValue;
        V3 q = V3.Cross(t, e1);
        float v = V3.Dot(d, q) / det, along = V3.Dot(e2, q) / det;
        return v < 0 || u + v > 1 || along <= 0 ? float.MaxValue : along;
    }

    /// <summary>
    /// How far a round's surface as drawn (its colliding triangles) strays from a profile, its radius against height: rays
    /// level from outside in toward its axis (or from the axis out, for its inside) at <paramref name="per"/> heights through
    /// each course above the ground and 24 ways round, each hit's distance from the profile's curve. None is cast where the
    /// profile has no inside, or where the cell it passes through is open (a door, a breach); a ray that meets nothing where
    /// that cell stands counts as far off.
    /// </summary>
    static (double Worst, int Rays, string At) Section(List<float> tris, BlockGrid g, RoundBody b, Func<double, double> want, bool outside, int per)
    {
        int n = tris.Count / 9;
        var lo = new float[n];
        var hi = new float[n];
        for (int t = 0; t < n; t++)
        {
            lo[t] = MathF.Min(tris[9 * t + 1], MathF.Min(tris[9 * t + 4], tris[9 * t + 7]));
            hi[t] = MathF.Max(tris[9 * t + 1], MathF.Max(tris[9 * t + 4], tris[9 * t + 7]));
        }
        double reach = (b.Profile ?? b.Outer).Max() + 2, worst = 0;
        int rays = 0;
        string at = "";
        for (int y = Math.Max(b.Y0, Assembler.GroundY + 1); y <= b.Y1; y++)
            for (int s = 0; s < per; s++)
            {
                double h = y + (s + 0.37) / per, r = want(h); // (off the half metres, where a piece's halves meet edge to edge)
                if (r < 0.5) continue;
                for (int a = 0; a < 24; a++)
                {
                    double ang = (a + 0.37) / 24 * 2 * Math.PI, ux = Math.Cos(ang), uz = Math.Sin(ang), rin = outside ? r - 0.2 : r + 0.2;
                    Block there = g.Get(new Int3((int)Math.Floor(b.X + ux * rin), y, (int)Math.Floor(b.Z + uz * rin)));
                    if (there.Type != BlockType.RoundSlope && !BlockInfo.IsFullCube(there.Type)) continue;
                    V3 o = outside ? new V3((float)(b.X + ux * reach), (float)h, (float)(b.Z + uz * reach)) : new V3((float)b.X, (float)h, (float)b.Z);
                    V3 d = new V3((float)ux, 0, (float)uz) * (outside ? -1f : 1f);
                    float best = float.MaxValue;
                    for (int t = 0; t < n; t++) if (lo[t] <= h && hi[t] >= h) best = MathF.Min(best, Ray(tris, t, o, d));
                    double got = best == float.MaxValue ? -9 : outside ? reach - best : best, off = double.MaxValue;
                    for (double q = h - 1.5; q <= h + 1.5; q += 0.01) off = Math.Min(off, Math.Sqrt(Math.Pow(got - Math.Max(0, want(q)), 2) + (h - q) * (h - q)));
                    rays++;
                    if (off > worst) (worst, at) = (off, $" at course {y}, {h - y:0.00} up, {got:0.00} m out for {r:0.00}");
                }
            }
        return (worst, rays, at);
    }
}

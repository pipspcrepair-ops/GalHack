using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using N = System.Numerics;

/// <summary>The fixed guns among real hull: which feet stand, their pictures, how little they change turned about, and their figures.</summary>
public static partial class Prog
{
    static readonly Part Plating = new() { Style = PartStyle.Dark, Finish = new PartFinish { Color = 0x7f868f } }, Seam = new() { Style = PartStyle.Dark, Finish = new PartFinish { Color = 0x3a4048 } };

    /// <summary>Cells of hull, from the gun's own (0,0,0) at the back to (0,0,3) at the muzzle; world metres from the box's middle. Slopes fall towards the muzzle.</summary>
    static IEnumerable<Tri> Hull(HashSet<(int X, int Y, int Z)> cells, HashSet<(int, int, int)> slopes, Catalogue cat)
    {
        foreach (var (x, y, z) in cells)
        {
            if (slopes.Contains((x, y, z)))
            {
                ShapeDef slope = cat.Shapes.First(q => q.Id == "slope");
                int rot = Enumerable.Range(0, Orientations.Count).First(r => { var on = slope.TurnedTo(r).Where(p => p.Boundary != null && p.Points.Length == 4).Select(p => p.Boundary.Value).ToHashSet(); return on.SetEquals(new[] { Dir.NegY, Dir.NegZ }); });
                foreach (var p in slope.TurnedTo(rot))
                    for (int i = 1; i + 1 < p.Points.Length; i++) { N.Vector3 o = new(x, y, z - 1.5f); yield return new(Plating, p.Points[0] + o, p.Points[i] + o, p.Points[i + 1] + o, p.Normal, p.Normal, p.Normal); }
                continue;
            }
            foreach (var d in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
            {
                var next = (x + d.Item1, y + d.Item2, z + d.Item3);
                if (cells.Contains(next) && !slopes.Contains(next)) continue;
                N.Vector3 n = new(d.Item1, d.Item2, d.Item3), mid = new N.Vector3(x, y, z - 1.5f) + n * 0.5f, u = MathF.Abs(n.Y) > 0.5f ? N.Vector3.UnitX : N.Vector3.UnitY, v = N.Vector3.Cross(n, u);
                foreach (var (h, back, part) in new[] { (0.5f, 0.02f, Seam), (0.485f, 0f, Plating) })
                {
                    N.Vector3 C(int a, int b) => mid - n * back + u * (a * h) + v * (b * h);
                    yield return new(part, C(-1, -1), C(1, -1), C(1, 1), n, n, n); yield return new(part, C(-1, -1), C(1, 1), C(-1, 1), n, n, n);
                }
            }
        }
    }

    static (int X, int Y) SideOf(Model m, Part p)
    {
        N.Vector3 c = N.Vector3.Zero; int k = 0; foreach (var q in p.Shown ?? p.Polygons) foreach (var v in q.Points) { c += World(m, v * m.Size); k++; }
        c /= k; return MathF.Abs(c.X) > MathF.Abs(c.Y) ? (Math.Sign(c.X), 0) : (0, Math.Sign(c.Y));
    }

    /// <summary>The one rule: a foot stands where hull carries it in the cell beside it, and one that reaches past the body only where none is nearer.</summary>
    static bool Stands(Model m, Part p, HashSet<(int X, int Y, int Z)> hull)
    {
        if (!Looks.FeetAt.TryGetValue(p, out var st)) return true;
        if (st.Cell < 0) return hull.Contains((0, 0, -1));
        var (x, y) = SideOf(m, p);
        return hull.Contains((x, y, st.Cell)) && !(st.Reach && Enumerable.Range(0, st.Cell).Any(z => hull.Contains((x, y, z))));
    }

    static HashSet<(int X, int Y, int Z)> Box(int x0, int x1, int y0, int y1, int z0, int z1) => (from x in Enumerable.Range(x0, x1 - x0 + 1) from y in Enumerable.Range(y0, y1 - y0 + 1) from z in Enumerable.Range(z0, z1 - z0 + 1) select (x, y, z)).ToHashSet();

    static readonly HashSet<(int, int, int)> Sloped = new() { (-1, 0, 0) };
    static readonly (string Name, HashSet<(int X, int Y, int Z)> Hull, N.Vector3 From, N.Vector3 At, float Fov)[] Places =
    {
        ("floor", Box(-1, 1, -1, -1, 0, 3), new(1.25f, 0.62f, 1.0f), new(0.05f, -0.55f, 0.1f), 27.5f), ("wall", Box(-1, -1, -1, 1, 0, 3), new(0.8f, 0.95f, 0.75f), new(-0.45f, 0.1f, -0.05f), 29f),
        ("ceiling", Box(-1, 1, 1, 1, 0, 3), new(1.25f, -0.62f, 1.0f), new(0.05f, 0.55f, 0.1f), 27.5f), ("back", Box(-1, 1, -1, 1, -1, -1), new(1.25f, 0.75f, 0.45f), new(0, 0.05f, -0.75f), 28.5f),
        ("slot", Box(-1, 1, -1, 0, 0, 3).Where(c => c.Item1 != 0 || c.Item2 != 0).ToHashSet(), new(0.55f, 1.25f, 1.0f), new(0, -0.45f, 0.1f), 27.5f), ("reach", Box(-1, 1, -1, -1, 3, 4), new(1.25f, 0.62f, 1.0f), new(0, -0.35f, 0.75f), 27.5f),
("slope", Box(-1, -1, -1, -1, -1, 2).Concat(Box(-1, -1, 0, 0, -1, -1)).Concat(Sloped).ToHashSet(), new(-0.75f, 0.8f, 1.0f), new(-0.35f, -0.1f, -1.0f), 17f),
        ("seal", Box(-1, 0, -1, -1, 0, 3).Where(c => c != (0, -1, 1) && c != (0, -1, 2)).ToHashSet(), new(1.25f, 0.5f, 0.75f), new(-0.05f, -0.45f, 0), 25f), ("sback", Box(-1, 1, -1, 1, -1, -1), new(1.25f, 0.75f, 0.45f), new(0, 0.05f, -0.75f), 28.5f),
    };

    static void FixedGuns(Catalogue cat, string[] args)
    {
        foreach (string name in new[] { "gun-today", "fix-a", "fix-b", "fix-c", "fix-a-seal", "fix-b-seal", "fix-c-seal", "fix-a-back", "fix-b-back", "fix-c-back" })
        {
            bool today = name == "gun-today";
            Model m = Make(cat, "gun-today");
            if (!today) (m.Name, m.Parts) = (name, Looks.DraftFixed(name, m.T, m.T.Front ?? Dir.NegZ));
            List<Tri> With(HashSet<(int X, int Y, int Z)> hull) { var all = m.Parts; m.Parts = all.Where(p => Stands(m, p, hull)).ToList(); var t = Drawn(m); m.Parts = all; return t; }
            static int Corners(IEnumerable<Part> ps) => ps.Sum(p => (p.Shown ?? p.Polygons).Sum(q => q.Points.Length));
            var round = Box(-1, 1, -1, 1, -1, 3).Where(c => c.Item1 != 0 || c.Item2 != 0 || c.Item3 < 0).ToHashSet();
            var most = m.Parts.Where(p => Stands(m, p, round)).ToList(); var bare = m.Parts.Where(p => !Looks.FeetAt.ContainsKey(p)).ToList();
            int feet = m.Parts.Where(p => Looks.FeetAt.ContainsKey(p)).Select(p => Looks.FeetAt[p] is { Cell: < 0 } b ? ((0, 0), b) : (SideOf(m, p), Looks.FeetAt[p])).Distinct().Count();
            Console.WriteLine($"COUNT {name}: {Corners(bare)} corners bare, {Corners(most)} with hull on four sides and the back; parts once like is joined: {Part.Merge(bare).Count} and {feet} feet = {Part.Merge(bare).Count + feet}");
            var pts = With(round).SelectMany(t => new[] { t.A, t.B, t.C }).ToList(); var body = With(new()).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
            Console.WriteLine($"BOX {name}: past the box by {MathF.Max(0, pts.Max(v => MathF.Max(MathF.Max(MathF.Abs(v.X), MathF.Abs(v.Y)) - 0.5f, MathF.Abs(v.Z) - 2))) * 1000:F1} mm; without feet, to its sides {(0.5f - body.Max(v => MathF.Max(MathF.Abs(v.X), MathF.Abs(v.Y)))) * 1000:F0} mm, to its back {(body.Min(v => v.Z) + 2) * 1000:F0} mm, to its muzzle end {(2 - body.Max(v => v.Z)) * 1000:F0} mm");
            Fights(m, With(round));
            Turned(m, name, With(new()));
            if (args.Contains("nopics")) continue;
            foreach (var (place, hull, from, c, fov) in Places)
            {
                if (today && place != "floor" || (place == "seal") != name.EndsWith("-seal") || (place == "sback") != name.EndsWith("-back")) continue;
                var scene = With(hull).Concat(Hull(hull, place == "slope" ? Sloped : new(), cat)).ToList(); Scene lit = Pose(m, scene, 0, 0);
                N.Vector3 look = N.Vector3.Normalize(from);
                Shot($"{name}-{place}", lit, 690, 500, c + look * 8.5f, c, fov, 0, false, args.Contains("quick") ? 2 : 3);
                if (place is not ("floor" or "seal")) continue;
                if (place == "floor") Shot($"{name}-big", lit, 1352, 640, new N.Vector3(0.05f, -0.2f, 0) + look * 8.5f, new(0.05f, -0.2f, 0), 13.2f, 0, false, 2);
                if (place == "floor") Shot($"{name}-15m", lit, 345, 300, c + look * 15, c, 2 * MathF.Atan(MathF.Tan(37.5f * MathF.PI / 180) * 300 / 1440f) * 180 / MathF.PI, 0, false);
                Scene flat = Pose(m, scene, 0, 0); for (int i = 0; i < flat.Mount.Length; i++) flat.Mount[i] = scene[i].Of == Plating || scene[i].Of == Seam;
                Shot($"{name}-front-black", flat, 340, 340, new(0, -0.05f, 8), new(0, -0.05f, 0), 0, 1.25f, true, 2);
                Shot($"{name}-side-black", flat, 680, 200, new(8, -0.05f, 0), new(0, -0.05f, 0), 0, 4.2f * 200 / 680, true, 2);
            }
        }
    }

    /// <summary>The gun rolled about its bore by quarters: the most its outline's edge moves, from the front and the side, a millimetre at a time.</summary>
    static void Turned(Model m, string name, List<Tri> gun)
    {
        foreach (bool barrels in new[] { false, true })
        {
            var tris = barrels ? gun : gun.Where(t => t.Of.Motion is not { Kind: MotionKind.Spin }).ToList(); var worst = new List<string>();
            foreach (var (view, w, h, from) in new[] { ("front", 1000, 1000, new N.Vector3(0, 0, 8)), ("side", 4000, 1000, new N.Vector3(8, 0, 0)) })
            {
                int[][] edge = new int[4][]; float[] d = new float[w * h];
                for (int q = 0; q < 4; q++)
                {
                    N.Vector3 R(N.Vector3 v) => q switch { 0 => v, 1 => new(-v.Y, v.X, v.Z), 2 => new(-v.X, -v.Y, v.Z), _ => new(v.Y, -v.X, v.Z) };
                    Raster(Pose(m, tris.Select(t => t with { A = R(t.A), B = R(t.B), C = R(t.C) }).ToList(), 0, 0), Eye.Look(from, N.Vector3.Zero, 0, 1f), w, h, d, null, null, false);
                    edge[q] = new int[w * 2];
                    for (int x = 0; x < w; x++) { int a = h / 2, b = h / 2; for (int y = 0; y < h; y++) if (d[y * w + x] < float.MaxValue) { a = Math.Min(a, y); b = Math.Max(b, y); } edge[q][x] = a; edge[q][w + x] = b; }
                }
                worst.Add($"{view} {Enumerable.Range(0, w * 2).Where(i => i % w > 1 && i % w < w - 2).Max(i => edge.Max(e => e[i]) - edge.Min(e => e[i]))} mm");
            }
            Console.WriteLine($"TURNED {name}, {(barrels ? "with its barrels" : "without its barrels")}: outline's edge moves at most {string.Join(", ", worst)}");
        }
    }
}

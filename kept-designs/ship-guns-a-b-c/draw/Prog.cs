using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Structures;
using System.Threading.Tasks;
using N = System.Numerics;

/// <summary>Draws today's looks and the drafts, in grey, and works out their sweep, their clashes and their corners.</summary>
public static partial class Prog
{
    const string Out = "F:/Galhack test/ship-guns/mini/out/";
    sealed class Model { public string Name; public BlockType T; public List<Part> Parts; public Aiming? Aim; public bool Turret; public N.Vector3 Size; public N.Vector3 F, U, R; }
    /// <summary>A drawn triangle's part and corners, metres from the box's middle, the gun pointing along +z.</summary>
    readonly record struct Tri(Part Of, N.Vector3 A, N.Vector3 B, N.Vector3 C, N.Vector3 Na, N.Vector3 Nb, N.Vector3 Nc);

    static N.Vector3 World(Model m, N.Vector3 q) => new(N.Vector3.Dot(q, m.R), N.Vector3.Dot(q, m.U), N.Vector3.Dot(q, m.F));

    static Model Make(Catalogue cat, string name)
    {
        bool turret = name.StartsWith("tur");
        BlockType t = cat.Type(turret ? "turret-minigun" : "gun-gatling");
        Dir front = t.Front ?? Dir.NegZ;
        var m = new Model { Name = name, T = t, Turret = turret, Size = new(t.Size.X, t.Size.Y, t.Size.Z), F = front.Normal(), U = N.Vector3.UnitY };
        m.R = N.Vector3.Cross(m.U, m.F);
        if (name.EndsWith("today")) { var (p, d, _, _, _) = Looks.Make(turret ? "turret-minigun" : "gun-gatling", t, front); m.Parts = p.Concat(d).ToList(); }
        else m.Parts = Looks.Draft(name, t, front);
        PartMotion? yaw = null, pitch = null;
        foreach (Part p in m.Parts) if (p.Motion is { Kind: MotionKind.Yaw } y) yaw = y; else if (p.Motion is { Kind: MotionKind.Pitch } q) pitch = q;
        if (yaw is PartMotion a && pitch is PartMotion b) m.Aim = new Aiming(a, b);
        return m;
    }

    /// <summary>As the game's mesher cuts it: what lies on a face is cut out of the face under it.</summary>
    static List<Tri> Drawn(Model m)
    {
        var tris = new List<Tri>();
        foreach (var group in m.Parts.GroupBy(p => p.Motion is PartMotion q && q.Kind != MotionKind.Pulse ? q : (PartMotion?)null))
        {
            var faces = new List<Coplanar.Face>(); var part = new List<int>(); var win = new List<bool>(); var of = new List<Tri>();
            foreach (Part p in group)
                foreach (Polygon q in p.Shown ?? p.Polygons)
                {
                    N.Vector3 At(int i) => World(m, q.Points[i] * m.Size);
                    N.Vector3 Nm(int i) => N.Vector3.Normalize(World(m, (q.Normals == null ? q.Normal : q.Normals[i]) / m.Size));
                    for (int i = 1; i + 1 < q.Points.Length; i++)
                    {
                        faces.Add(new(At(0), At(i), At(i + 1), N.Vector3.Normalize(World(m, q.Normal / m.Size)), p.GetHashCode(), p.GetHashCode()));
                        part.Add(faces.Count - 1); win.Add(p.Window); of.Add(new(p, At(0), At(i), At(i + 1), Nm(0), Nm(i), Nm(i + 1)));
                    }
                }
            var cut = Coplanar.Cut(faces, part, flush: win);
            for (int f = 0; f < of.Count; f++)
            {
                if (win[f]) continue;
                if (!cut.TryGetValue(f, out var pieces)) { tris.Add(of[f]); continue; }
                Tri t = of[f];
                N.Vector3 B(N.Vector3 w, N.Vector3 a, N.Vector3 b, N.Vector3 c) => a * w.X + b * w.Y + c * w.Z;
                foreach (var pc in pieces) tris.Add(new(t.Of, B(pc.A, t.A, t.B, t.C), B(pc.B, t.A, t.B, t.C), B(pc.C, t.A, t.B, t.C), N.Vector3.Normalize(B(pc.A, t.Na, t.Nb, t.Nc)), N.Vector3.Normalize(B(pc.B, t.Na, t.Nb, t.Nc)), N.Vector3.Normalize(B(pc.C, t.Na, t.Nb, t.Nc))));
            }
        }
        return tris;
    }

    const float Pv = 1.05f - 1.5f; // the pivot from the box's middle
    static N.Vector3 Aimed(Part p, N.Vector3 v, float pitch, float yaw)
    {
        int by = p.Motion?.AimedBy ?? 0;
        if (by == 2) { float c = MathF.Cos(pitch), s = MathF.Sin(pitch), y = v.Y - Pv, z = v.Z; v = new(v.X, Pv + y * c + z * s, z * c - y * s); }
        if (by > 0) { float c = MathF.Cos(yaw), s = MathF.Sin(yaw); v = new(v.X * c + v.Z * s, v.Y, v.Z * c - v.X * s); }
        return v;
    }

    static float Grey(uint c) { float r = (c >> 16 & 255) / 255f, g = (c >> 8 & 255) / 255f, b = (c & 255) / 255f; return 0.3f * r + 0.59f * g + 0.11f * b; }

    // ---- the figures

    static void Sweep(Model m, List<Tri> tris)
    {
        if (!m.Turret)
        {
            var all = tris.SelectMany(t => new[] { t.A, t.B, t.C }).ToList(); N.Vector3 h = m.Size / 2; h = new(MathF.Abs(World(m, h).X), h.Y, MathF.Abs(World(m, h).Z));
            float spinOut = 0; // the rotary, all round its line
            var rot = tris.Where(t => t.Of.Motion is { Kind: MotionKind.Spin }).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
            float by = rot.Count > 0 ? (rot.Min(v => v.Y) + rot.Max(v => v.Y)) / 2 : 0; foreach (var v in rot) spinOut = MathF.Max(spinOut, MathF.Sqrt(v.X * v.X + (v.Y - by) * (v.Y - by)));
            var up = all.Where(v => v.Y > -0.5f + 0.101f).ToList();
            Console.WriteLine($"SWEEP {m.Name}: past the box by {MathF.Max(0, all.Max(v => MathF.Max(MathF.Abs(v.X) - h.X, MathF.Max(MathF.Abs(v.Y) - h.Y, MathF.Abs(v.Z) - h.Z)))) * 1000:F1} mm; above its mount, to the sides {(h.X - up.Max(v => MathF.Abs(v.X))) * 1000:F0} mm, to the top {(h.Y - all.Max(v => v.Y)) * 1000:F0} mm; the spinning part {(0.5f - MathF.Abs(by) - spinOut) * 1000:F0} mm");
            return;
        }
        // Every bearing: a point at (x, z) sweeps a circle, so its worst reach across is hypot(x, z). Every elevation: exact, at the ends of the arc and wherever it passes level or upright.
        const float lo = -10 * MathF.PI / 180, hi = 80 * MathF.PI / 180;
        float side = 9, top = 9, body = 9; string whoB = ""; string whoS = "", whoT = ""; float low = 9;
        void Try(Part p, float x, float y, float z)
        {
            float r = MathF.Sqrt(x * x + z * z);
            if (p.Motion?.Kind != MotionKind.Spin && 1.5f - r < body) { body = 1.5f - r; whoB = $"{p.Motion?.Kind} ({x:F2}, {y + 1.5f:F2}, {z:F2})"; }
            if (1.5f - r < side) { side = 1.5f - r; whoS = $"{p.Motion?.Kind} ({x:F2}, {y + 1.5f:F2}, {z:F2})"; }
            if (1.5f - y < top) { top = 1.5f - y; whoT = $"{p.Motion?.Kind} at {y + 1.5f:F2}"; }
            low = MathF.Min(low, y + 1.5f);
        }
        foreach (Tri t in tris) foreach (var v in new[] { t.A, t.B, t.C })
        {
            int by = t.Of.Motion?.AimedBy ?? 0;
            if (by == 0) continue;
            if (by == 1) { Try(t.Of, v.X, v.Y, v.Z); continue; }
            bool spin = t.Of.Motion is { Kind: MotionKind.Spin }; float rr = MathF.Sqrt(v.X * v.X + (v.Y - Pv) * (v.Y - Pv));
            for (int s = 0; s < (spin ? 72 : 1); s++)
            {
                float x = spin ? rr * MathF.Cos(s * MathF.Tau / 72) : v.X, y = spin ? rr * MathF.Sin(s * MathF.Tau / 72) : v.Y - Pv;
                float q = MathF.Sqrt(y * y + v.Z * v.Z), a = MathF.Atan2(y, v.Z);
                var at = new List<float> { a + lo, a + hi };
                for (int k = -4; k <= 4; k++) if (k * MathF.PI / 2 > a + lo && k * MathF.PI / 2 < a + hi) at.Add(k * MathF.PI / 2);
                foreach (float e in at) Try(t.Of, x, Pv + q * MathF.Sin(e), q * MathF.Cos(e));
            }
        }
        Console.WriteLine($"SWEEP {m.Name}: every bearing, -10 to 80 degrees: sides {side * 1000:F0} mm to spare [{whoS}], top {top * 1000:F0} mm [{whoT}], all but the barrels {body * 1000:F0} mm [{whoB}], lowest moving point {low:F3} (the plate's top 0.200)");
    }

    static bool Cross(in Tri p, in Tri q)
    {
        static bool Seg(N.Vector3 a, N.Vector3 b, N.Vector3 t0, N.Vector3 t1, N.Vector3 t2)
        {
            N.Vector3 n = N.Vector3.Cross(t1 - t0, t2 - t0); float da = N.Vector3.Dot(n, a - t0), db = N.Vector3.Dot(n, b - t0), l = n.Length(); if (l < 1e-9f) return false;
            if (da * db >= 0 || MathF.Min(MathF.Abs(da), MathF.Abs(db)) / l < 1e-3f) return false;
            N.Vector3 x = a + (b - a) * (da / (da - db));
            return N.Vector3.Dot(n, N.Vector3.Cross(t1 - t0, x - t0)) > 0 && N.Vector3.Dot(n, N.Vector3.Cross(t2 - t1, x - t1)) > 0 && N.Vector3.Dot(n, N.Vector3.Cross(t0 - t2, x - t2)) > 0;
        }
        return Seg(p.A, p.B, q.A, q.B, q.C) || Seg(p.B, p.C, q.A, q.B, q.C) || Seg(p.C, p.A, q.A, q.B, q.C) || Seg(q.A, q.B, p.A, p.B, p.C) || Seg(q.B, q.C, p.A, p.B, p.C) || Seg(q.C, q.A, p.A, p.B, p.C);
    }

    /// <summary>What the barrels' group runs through in the head as it tilts, and the parts' numbers, to tell a shaft in its bearing from a clash.</summary>
    static void Clash(Model m, List<Tri> tris)
    {
        if (!m.Turret) return;
        var still = tris.Where(t => (t.Of.Motion?.AimedBy ?? 0) < 2).ToArray(); var moving = tris.Where(t => (t.Of.Motion?.AimedBy ?? 0) == 2).ToArray();
        var hits = new Dictionary<(int, int), (int Deg, N.Vector3 At, int N)>();
        for (int d = -10; d <= 80; d += 5)
        {
            var mv = moving.Select(t => t with { A = Aimed(t.Of, t.A, d * MathF.PI / 180, 0), B = Aimed(t.Of, t.B, d * MathF.PI / 180, 0), C = Aimed(t.Of, t.C, d * MathF.PI / 180, 0) }).ToArray();
            foreach (var a in mv)
            {
                var lo = N.Vector3.Min(a.A, N.Vector3.Min(a.B, a.C)); var hi = N.Vector3.Max(a.A, N.Vector3.Max(a.B, a.C));
                foreach (var b in still)
                {
                    if (MathF.Max(b.A.X, MathF.Max(b.B.X, b.C.X)) < lo.X || MathF.Min(b.A.X, MathF.Min(b.B.X, b.C.X)) > hi.X || MathF.Max(b.A.Y, MathF.Max(b.B.Y, b.C.Y)) < lo.Y || MathF.Min(b.A.Y, MathF.Min(b.B.Y, b.C.Y)) > hi.Y || MathF.Max(b.A.Z, MathF.Max(b.B.Z, b.C.Z)) < lo.Z || MathF.Min(b.A.Z, MathF.Min(b.B.Z, b.C.Z)) > hi.Z) continue;
                    if (!Cross(a, b)) continue;
                    var key = (m.Parts.IndexOf(a.Of), m.Parts.IndexOf(b.Of)); var c = (a.A + a.B + a.C) / 3 + new N.Vector3(0, 1.5f, 0);
                    hits[key] = hits.TryGetValue(key, out var h) ? (h.Deg, h.At, h.N + 1) : (d, c, 1);
                }
            }
        }
        Console.WriteLine($"CLASH {m.Name}: {hits.Count} pairs {string.Join("; ", hits.OrderByDescending(h => h.Value.N).Take(8).Select(h => $"{h.Key.Item1}x{h.Key.Item2} from {h.Value.Deg} deg at ({h.Value.At.X:F2}, {h.Value.At.Y:F2}, {h.Value.At.Z:F2}) n{h.Value.N}"))}");
    }

    static void Fights(Model m, List<Tri> tris)
    {
        var faces = tris.Select(t => new Coplanar.Face(t.A, t.B, t.C, t.Na + t.Nb + t.Nc, m.Parts.IndexOf(t.Of), m.Parts.IndexOf(t.Of))).ToList();
        var bad = Coplanar.Find(faces);
        Console.WriteLine($"PLANES {m.Name}: {bad.Count} pairs in one plane {string.Join("; ", bad.Select(b => (faces[b.P].Source, faces[b.Q].Source)).Distinct().Take(8))}");
    }

    public static void Main(string[] args)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        string[] names = { "tur-today", "tur-a", "tur-b", "tur-c", "gun-today", "gun-a", "gun-b", "gun-c" };
        bool outline = args.Contains("outline"), nopics = args.Contains("nopics");
        var only = args.Where(a => a is not ("outline" or "nopics" or "parts")).ToArray();
        var cat = Catalogue.LoadGameFrom("G:/GalHack-wt/coldstore");
        if (args.Contains("fixed")) { FixedGuns(cat, args); return; }
        foreach (string name in names.Where(n => only.Length == 0 || only.Contains(n)))
        {
            Model m = Make(cat, name);
            var tris = Drawn(m);
            if (args.Contains("parts")) foreach (Part p in m.Parts) { int q = (p.Shown ?? p.Polygons).Sum(x => x.Points.Length); if (q > 0) Console.WriteLine($"  part {m.Parts.IndexOf(p)}: {q} {p.Finish?.Color:x6} {p.Motion?.Kind} y {(p.Min.Y + 0.5f) * m.Size.Y:F2}..{(p.Max.Y + 0.5f) * m.Size.Y:F2}"); }
            Console.WriteLine($"COUNT {name}: {m.Parts.Sum(p => (p.Shown ?? p.Polygons).Sum(q => q.Points.Length))} corners, {m.Parts.Count} pieces, {m.Parts.Count(p => p.Mount == null)} loose or solid, {Part.Merge(m.Parts).Count} once like is joined to like");
            Sweep(m, tris); Clash(m, tris); Fights(m, tris);
            if (nopics) continue;
            Pictures(m, tris, outline);
        }
    }
}

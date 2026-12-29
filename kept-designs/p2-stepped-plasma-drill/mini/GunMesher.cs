using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Slice.Arms;

/// <summary>What a part of a gun is made of: its two tones, its worn edges' tone, and how its surface lies.</summary>
public sealed record GunStuff(string Base, string Dark)
{
    /// <summary>Its worn edges' tone; null: a little lighter than the base.</summary>
    public string Edge;
    public float Grain = 3f, Bump = 0.35f, Veins, Streak, Metal, Rough = 0.85f, Lit;
}

/// <summary>
/// Draws a gun's parts into one mesh, one draw: plates of any outline, parts turned on a lathe, bent tubes and bars, each
/// corner carrying what its part is made of. Places are in tenths of a metre in the gun's frame: x to its right, y up, and f
/// forward along the barrel (the engine's -Z), the grip's top at the origin. <paramref name="near"/>: for the hand it is held in
/// before the eye; without, for hands and mounts seen from a few paces, with fewer sides to what is round, worn rims only where a
/// plate is broadly rounded, and small studs and slots flat on what they sit on.
/// </summary>
public sealed class GunMesher(bool near)
{
    public bool Near => near;

    /// <summary>Metres to one of the drawing's tenths.</summary>
    public const float Tenth = 0.1f;

    sealed class Skin
    {
        public readonly List<Vector3> At = new(), Normal = new();
        public readonly List<byte> Tone = new(), Dark = new(), Edge = new(), Lie = new();
        public readonly List<float> Grain = new();
        public readonly List<int> Tris = new();
    }

    public static Dictionary<int, int> Count;
    int _line = -1, _had;
    readonly Skin _body = new();
    readonly List<Skin> _stages = new();
    Skin _into;
    Skin Into => _into ??= _body;
    Transform3D _here = Transform3D.Identity;
    GunStuff _of;
    byte[] _tone, _dark, _edge, _lie;
    float _seed;
    int _parts;

    // ---- Corners and faces ------------------------------------------------------------------

    /// <summary>The next part, made of this: its grain falls elsewhere than its neighbours'.</summary>
    void Part(GunStuff m)
    {
        _seed = _parts++ * 7.31f % 40f;
        if (Count != null) // (this copy only: which line of the drawing each triangle comes from)
        {
            if (_line >= 0) Count[_line] = Count.GetValueOrDefault(_line) + Triangles - _had;
            _had = Triangles;
            _line = new System.Diagnostics.StackTrace(true).GetFrames().Where(f => f.GetFileName()?.EndsWith("DrillDrawings.cs") == true).Select(f => f.GetFileLineNumber()).DefaultIfEmpty(-1).Max();
        }
        if (m == _of) return;
        _of = m;
        static byte B(float x) => (byte)Math.Clamp((int)MathF.Round(x * 255f), 0, 255);
        Color b = new(m.Base), d = new(m.Dark), e = m.Edge == null ? b.Lightened(0.35f) : new Color(m.Edge);
        _tone = new[] { B(b.R), B(b.G), B(b.B), (byte)0 };
        _dark = new[] { B(d.R), B(d.G), B(d.B), B(m.Metal) };
        _edge = new[] { B(e.R), B(e.G), B(e.B), B(m.Rough) };
        _lie = new[] { B(m.Streak), B(m.Veins), B(m.Lit), B(m.Bump) };
    }

    int Corner(Vector3 p, Vector3 n, bool worn)
    {
        Skin s = Into;
        s.At.Add(_here * p * Tenth);
        s.Normal.Add((_here.Basis * n).Normalized());
        s.Tone.Add(_tone[0]); s.Tone.Add(_tone[1]); s.Tone.Add(_tone[2]); s.Tone.Add(worn ? (byte)255 : (byte)0);
        s.Dark.AddRange(_dark);
        s.Edge.AddRange(_edge);
        s.Lie.AddRange(_lie);
        s.Grain.Add(_of.Grain);
        s.Grain.Add(_seed);
        return s.At.Count - 1;
    }

    /// <summary>A triangle facing the way its corners' normals do (the engine's front faces wind clockwise); one with no area is left out.</summary>
    void Tri(int a, int b, int c)
    {
        Skin s = Into;
        Vector3 across = (s.At[b] - s.At[a]).Cross(s.At[c] - s.At[a]);
        if (across.LengthSquared() < 1e-16f) return;
        bool turn = across.Dot(s.Normal[a] + s.Normal[b] + s.Normal[c]) > 0f;
        s.Tris.Add(a); s.Tris.Add(turn ? c : b); s.Tris.Add(turn ? b : c);
    }

    void Fan(Vector3[] p, Vector3 n, bool worn = false)
    {
        int first = -1;
        for (int i = 0; i < p.Length; i++) { int at = Corner(p[i], n, worn); if (i == 0) first = at; }
        for (int i = 1; i + 1 < p.Length; i++) Tri(first, first + i, first + i + 1);
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nab, Vector3 ncd, bool worn)
    {
        int i = Corner(a, nab, worn), j = Corner(b, ncd, worn), k = Corner(c, ncd, worn), l = Corner(d, nab, worn);
        Tri(i, j, k);
        Tri(i, k, l);
    }

    /// <summary>A band between two rings of as many corners, the first joined to the last.</summary>
    void Band(Vector3[] a, Vector3[] na, Vector3[] b, Vector3[] nb, bool worn)
    {
        int n = a.Length, first = Into.At.Count;
        for (int i = 0; i < n; i++) { Corner(a[i], na[i], worn); Corner(b[i], nb[i], worn); }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Tri(first + 2 * i, first + 2 * j, first + 2 * j + 1);
            Tri(first + 2 * i, first + 2 * j + 1, first + 2 * i + 1);
        }
    }

    // ---- Where parts go ---------------------------------------------------------------------

    /// <summary>What is drawn inside is turned (degrees) and then set at a place (x, y, -f).</summary>
    public void Group(Vector3 turn, Action draw, Vector3? at = null)
    {
        Transform3D was = _here;
        _here = was * new Transform3D(Basis.FromEuler(turn * (MathF.PI / 180f)), at ?? Vector3.Zero);
        draw();
        _here = was;
    }

    /// <summary>What is drawn inside lights as the gun's charge reaches this stage (0 the first): in the near drawing a mesh of its own.</summary>
    public void Stage(int stage, Action draw)
    {
        if (!near) { draw(); return; }
        while (_stages.Count <= stage) _stages.Add(new Skin());
        _into = _stages[stage];
        draw();
        _into = _body;
    }

    // ---- Shapes -----------------------------------------------------------------------------

    /// <summary>How many sides something round this far out is drawn with: few enough counts that a band round a part has as many as the part, and lies on it all the way round.</summary>
    public int Round(float r) => (MathF.Sqrt(r) * (near ? 32f : 16f)) switch
    {
        < 5f when !near => 4, < 6f when !near => 5, < 8f when !near => 6, < 9.4f when !near => 8, _ when !near => 12,
        < 7f => 6, < 9f => 8, < 12f => 10, < 16f => 14, < 19.5f => 18, _ => 24,
    };

    /// <summary>Which of a plate's two broad sides are drawn: a panel lying on another part shows only its own outer one, and one as thin as paint has no rim.</summary>
    [Flags]
    public enum Sides { Left = 1, Right = 2, Rim = 4, All = 7 }

    /// <summary>A plate of any outline (f, y) from <paramref name="x0"/> to <paramref name="x1"/>, its rims worn off by <paramref name="edge"/>.</summary>
    public void Slab(GunStuff m, (float F, float Y)[] line, float x0, float x1, float edge, Sides show = Sides.All)
    {
        Part(m);
        if (edge < (near ? 0.015f : 0.06f)) edge = 0f;
        var p = line.Select(q => new Vector2(q.F, q.Y)).ToList();
        for (int i = p.Count - 1; i >= 0 && p.Count > 3; i--) if (p[i].DistanceTo(p[(i + 1) % p.Count]) < 1e-4f) p.RemoveAt(i);
        float area = 0;
        for (int i = 0; i < p.Count; i++) { var (a, b) = (p[i], p[(i + 1) % p.Count]); area += a.X * b.Y - b.X * a.Y; }
        if (area < 0) p.Reverse();
        int n = p.Count;
        Vector2 Out(int i) { Vector2 d = (p[(i + 1) % n] - p[i % n]).Normalized(); return new(d.Y, -d.X); }
        // The face inside the rim; a rim too broad for the outline, whose face would cross itself, is worn less far in.
        Vector2[] inner, cap;
        int[] tri;
        for (; ; edge = edge > 0.01f ? edge * 0.6f : 0f)
        {
            inner = edge > 0f ? DrawnIn(p, Out, edge) : p.ToArray();
            cap = inner.Where((q, i) => q.DistanceTo(inner[(i + 1) % n]) > 1e-5f).ToArray();
            tri = Geometry2D.TriangulatePolygon(cap);
            if (tri.Length > 0) break;
            if (edge <= 0f) throw new InvalidOperationException($"a gun's plate has no face: {string.Join(" ", line)}");
        }
        // A rounded corner is shaded round: a corner that barely turns takes its two edges' ways, the longer edge's the more.
        Vector2 Way(int i, int of)
        {
            Vector2 a = Out(i + n - 1), b = Out(i);
            return a.Dot(b) < 0.75f ? Out(of) : (a * p[(i + n - 1) % n].DistanceTo(p[i % n]) + b * p[i % n].DistanceTo(p[(i + 1) % n])).Normalized();
        }
        static Vector3 V(Vector2 q, float x) => new(x, q.Y, -q.X);
        for (int i = 0; i < n && show.HasFlag(Sides.Rim); i++)
        {
            int j = (i + 1) % n;
            Vector3 a = V(Way(i, i), 0f), b = V(Way(j, i), 0f);
            Quad(V(p[i], x0 + edge), V(p[j], x0 + edge), V(p[j], x1 - edge), V(p[i], x1 - edge), a, b, false);
            if (edge <= 0f) continue;
            foreach (var (x, w, side) in new[] { (x0, -1f, Sides.Left), (x1, 1f, Sides.Right) })
                if (show.HasFlag(side)) Quad(V(p[i], x - w * edge), V(p[j], x - w * edge), V(inner[j], x), V(inner[i], x), (a + Vector3.Right * w).Normalized(), (b + Vector3.Right * w).Normalized(), true);
        }
        foreach (var (x, w, side) in new[] { (x0, -1f, Sides.Left), (x1, 1f, Sides.Right) })
        {
            if (!show.HasFlag(side)) continue;
            int first = Into.At.Count;
            foreach (Vector2 q in cap) Corner(V(q, x), Vector3.Right * w, false);
            for (int k = 0; k + 2 < tri.Length; k += 3) Tri(first + tri[k], first + tri[k + 1], first + tri[k + 2]);
        }
    }

    /// <summary>An outline drawn in by its worn rim. A corner rounded tighter than the rim folds over as it is drawn in: such a run of edges meets where its two neighbours cross.</summary>
    static Vector2[] DrawnIn(List<Vector2> p, Func<int, Vector2> outward, float edge)
    {
        int n = p.Count;
        var inner = Enumerable.Range(0, n).Select(i => { Vector2 a = outward(i + n - 1), b = outward(i); return p[i] - (a + b) / MathF.Max(0.5f, 1f + a.Dot(b)) * edge; }).ToArray();
        for (int pass = 0; pass < 4; pass++)
        {
            bool[] over = Enumerable.Range(0, n).Select(i => (inner[(i + 1) % n] - inner[i]).Dot(p[(i + 1) % n] - p[i]) <= 0).ToArray();
            int first = Array.IndexOf(over, false);
            if (first < 0 || !over.Contains(true)) break;
            for (int k = 0; k < n; k++)
            {
                int i = (first + k) % n;
                if (!over[i]) continue;
                int a = (i + n - 1) % n, len = 1;
                while (over[(i + len) % n]) len++;
                int b = (i + len) % n;
                Vector2 da = p[(a + 1) % n] - p[a], db = p[(b + 1) % n] - p[b], pa = p[a] - outward(a) * edge, pb = p[b] - outward(b) * edge;
                float det = da.X * db.Y - da.Y * db.X;
                Vector2 at = MathF.Abs(det) < 1e-7f ? (pa + pb) / 2f : pa + da * (((pb.X - pa.X) * db.Y - (pb.Y - pa.Y) * db.X) / det);
                for (int m = 0; m <= len; m++) inner[(i + m) % n] = at;
                k += len;
            }
        }
        return inner;
    }

    /// <summary>An outline with its corners rounded, each in as many steps as its turn and size need.</summary>
    public (float F, float Y)[] Soft(float r, params (float F, float Y)[] line)
    {
        var o = new List<(float, float)>();
        int n = line.Length;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = new(line[(i + n - 1) % n].F, line[(i + n - 1) % n].Y), b = new(line[i].F, line[i].Y), c = new(line[(i + 1) % n].F, line[(i + 1) % n].Y);
            float cut = MathF.Min(r, 0.45f * MathF.Min(a.DistanceTo(b), c.DistanceTo(b)));
            Vector2 p = b + (a - b).Normalized() * cut, q = b + (c - b).Normalized() * cut;
            float deep = b.DistanceTo((p + q) / 2f) / 2f; // how far the round stands off a straight cut across the corner
            int steps = near ? deep < 0.004f ? 0 : deep < 0.012f ? 1 : deep < 0.05f ? 2 : 3 : deep < 0.02f ? 0 : 1;
            if (steps == 0) { o.Add((b.X, b.Y)); continue; }
            for (int k = 0; k <= steps; k++) { float t = k / (float)steps; Vector2 v = p.Lerp(b, t).Lerp(b.Lerp(q, t), t); o.Add((v.X, v.Y)); }
        }
        return o.ToArray();
    }

    /// <summary>A round tube along any path (x, y, f), its corners eased.</summary>
    public void Tube(GunStuff m, float r, params (float X, float Y, float F)[] path)
    {
        Part(m);
        var at = path.Select(p => new Vector3(p.X, p.Y, -p.F)).ToList();
        for (int pass = 0; pass < (near ? 2 : 1); pass++)
        {
            var next = new List<Vector3> { at[0] };
            for (int i = 0; i + 1 < at.Count; i++) { if (i > 0) next.Add(at[i].Lerp(at[i + 1], 0.25f)); if (i + 2 < at.Count) next.Add(at[i].Lerp(at[i + 1], 0.75f)); }
            next.Add(at[^1]);
            at = next;
        }
        for (int i = at.Count - 2; i > 0; i--) if ((at[i] - at[i - 1]).AngleTo(at[i + 1] - at[i]) < (near ? 0.07f : 0.2f)) at.RemoveAt(i);
        int n = near ? r >= 0.04f ? 8 : 6 : r >= 0.04f ? 5 : 3;
        Vector3 d = (at[1] - at[0]).Normalized(), u = d.Cross(MathF.Abs(d.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        Vector3[] was = null, wasN = null;
        for (int i = 0; i < at.Count; i++)
        {
            d = (at[Math.Min(i + 1, at.Count - 1)] - at[Math.Max(i - 1, 0)]).Normalized();
            u = (u - d * u.Dot(d)).Normalized();
            Vector3 v = d.Cross(u);
            var nn = Enumerable.Range(0, n).Select(k => u * MathF.Cos(MathF.Tau * k / n) + v * MathF.Sin(MathF.Tau * k / n)).ToArray();
            var pp = nn.Select(w => at[i] + w * r).ToArray();
            if (was != null) Band(was, wasN, pp, nn, false);
            if (near && r >= 0.04f && (i == 0 || i == at.Count - 1)) Fan(pp, i == 0 ? -d : d);
            (was, wasN) = (pp, nn);
        }
    }

    /// <summary>A part turned on a lathe: this outline (how far out, how high) taken round the upright axis; its short slanting faces are its worn edges.</summary>
    public void Turned(GunStuff m, params (float R, float Y)[] line)
    {
        Part(m);
        int n = Round(line.Max(q => q.R));
        Vector3[] Ring(float r, float y) => Enumerable.Range(0, n).Select(i => new Vector3(r * MathF.Cos(MathF.Tau * i / n), y, r * MathF.Sin(MathF.Tau * i / n))).ToArray();
        for (int k = 0; k + 1 < line.Length; k++)
        {
            var (a, b) = (line[k], line[k + 1]);
            Vector2 w = new Vector2(b.Y - a.Y, a.R - b.R).Normalized();
            bool worn = MathF.Abs(w.X) is > 0.2f and < 0.98f;
            if (MathF.Abs(a.Y - b.Y) < 1e-5f && MathF.Min(a.R, b.R) < 1e-5f) { Fan(Ring(MathF.Max(a.R, b.R), a.Y), Vector3.Up * MathF.Sign(w.Y)); continue; }
            Vector3[] nn = Ring(w.X, w.Y);
            Band(Ring(a.R, a.Y), nn, Ring(b.R, b.Y), nn, worn);
        }
    }

    /// <summary>A flat bar bent along a path in the plane z 0: this thick outward, this wide across, its long edges worn.</summary>
    public void Swept(GunStuff m, Vector3[] path, float thick, float wide, float edge, Vector3 at, Vector3? turn = null) => Group(turn ?? Vector3.Zero, () =>
    {
        Part(m);
        float t = thick / 2f, w = wide / 2f;
        Vector2[] round = near && edge >= 0.015f
            ? new[] { new Vector2(t, -w + edge), new Vector2(t, w - edge), new Vector2(t - edge, w), new Vector2(-t + edge, w), new Vector2(-t, w - edge), new Vector2(-t, -w + edge), new Vector2(-t + edge, -w), new Vector2(t - edge, -w) }
            : new[] { new Vector2(t, -w), new Vector2(t, w), new Vector2(-t, w), new Vector2(-t, -w) };
        int n = round.Length;
        Vector3 Out(int i) { Vector3 d = (path[Math.Min(i + 1, path.Length - 1)] - path[Math.Max(i - 1, 0)]).Normalized(); return new(d.Y, -d.X, 0f); }
        Vector3 P(int i, int k) => path[i] + Out(i) * round[k % n].X + Vector3.Back * round[k % n].Y;
        for (int k = 0; k < n; k++)
        {
            Vector2 side = round[(k + 1) % n] - round[k], way = new Vector2(side.Y, -side.X).Normalized();
            Vector3 N(int j) => (Out(j) * way.X + Vector3.Back * way.Y).Normalized();
            for (int i = 0; i + 1 < path.Length; i++) Quad(P(i, k), P(i + 1, k), P(i + 1, k + 1), P(i, k + 1), N(i), N(i + 1), n == 8 && k % 2 == 1);
        }
        foreach (var (i, way) in new[] { (0, -1f), (path.Length - 1, 1f) })
        {
            Vector3 o = Out(i);
            Fan(Enumerable.Range(0, n).Select(k => P(i, k)).ToArray(), new Vector3(-o.Y, o.X, 0f) * way);
        }
    }, at);

    /// <summary>A plate of this outline (every corner of it seen from its middle), about y 0: its top and its rim.</summary>
    public void Flat(GunStuff m, Vector3[] round, float thick, Vector3 at) => Group(Vector3.Zero, () =>
    {
        Part(m);
        Vector3 up = Vector3.Up * thick / 2f;
        for (int i = 0; i < round.Length; i++)
        {
            Vector3 a = round[i], b = round[(i + 1) % round.Length], n = (b - a).Cross(Vector3.Up).Normalized();
            if (n.Dot(a + b) < 0f) n = -n;
            Tri(Corner(up, Vector3.Up, false), Corner(a + up, Vector3.Up, false), Corner(b + up, Vector3.Up, false));
            Quad(a - up, b - up, b + up, a + up, n, n, false);
        }
    }, at);

    /// <summary>An upright round bar, its two ends on.</summary>
    public void Rod(GunStuff m, float r, float h, Vector3 at, Vector3? turn = null) =>
        Group(turn ?? Vector3.Zero, () => Turned(m, (0f, -h / 2f), (r, -h / 2f), (r, h / 2f), (0f, h / 2f)), at);

    /// <summary>One flat four-cornered face, its corners in order round it.</summary>
    public void Side(GunStuff m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing) { Part(m); Quad(a, b, c, d, facing, facing, false); }

    /// <summary>A flat round facing up, as thin as paint.</summary>
    public void Disc(GunStuff m, float r, Vector3 at, Vector3? turn = null) => Group(turn ?? Vector3.Zero, () =>
    {
        Part(m);
        int n = near ? 8 : 5;
        Fan(Enumerable.Range(0, n).Select(i => new Vector3(r * MathF.Cos(MathF.Tau * i / n), 0f, r * MathF.Sin(MathF.Tau * i / n))).ToArray(), Vector3.Up);
    }, at);

    public void Ball(GunStuff m, float r, float h, Vector3 at) => Group(Vector3.Zero, () =>
    {
        Part(m);
        int n = Round(r), rows = Math.Max(3, n / 2);
        (Vector3[] At, Vector3[] N) Row(int k)
        {
            float a = MathF.PI * k / rows;
            var way = Enumerable.Range(0, n).Select(i => new Vector3(MathF.Sin(a) * MathF.Cos(MathF.Tau * i / n), MathF.Cos(a), MathF.Sin(a) * MathF.Sin(MathF.Tau * i / n))).ToArray();
            return (way.Select(w => w * new Vector3(r, h / 2f, r)).ToArray(), way.Select(w => (w / new Vector3(r, h / 2f, r)).Normalized()).ToArray());
        }
        for (int k = 0; k < rows; k++) { var (a, b) = (Row(k), Row(k + 1)); Band(a.At, a.N, b.At, b.N, false); }
    }, at);

    /// <summary>A ring lying flat round the upright axis: the side of it that shows when it is round something (<paramref name="whole"/>: all of it, a wheel's rim).</summary>
    public void Ring(GunStuff m, float r, float w, Vector3 at, Vector3? turn = null, bool whole = false) => Group(turn ?? Vector3.Zero, () =>
    {
        Part(m);
        int n = Round(r + w), arcs = whole ? near ? 6 : 4 : w >= 0.05f && near ? 5 : near ? 3 : w >= 0.05f ? 2 : 1;
        float from = whole ? -MathF.PI : arcs == 1 ? -MathF.PI / 4f : -2f, to = whole ? MathF.PI : -from;
        (Vector3[] At, Vector3[] N) Row(int k)
        {
            float a = from + (to - from) * k / arcs, reach = arcs == 1 ? w * 1.414f : w;
            var way = Enumerable.Range(0, n).Select(i => (Out: new Vector3(MathF.Cos(MathF.Tau * i / n), 0f, MathF.Sin(MathF.Tau * i / n)), A: a)).ToArray();
            return (way.Select(q => q.Out * (r + reach * MathF.Cos(q.A)) + Vector3.Up * reach * MathF.Sin(q.A)).ToArray(), way.Select(q => q.Out * MathF.Cos(q.A) + Vector3.Up * MathF.Sin(q.A)).ToArray());
        }
        for (int k = 0; k < arcs; k++) { var (a, b) = (Row(k), Row(k + 1)); Band(a.At, a.N, b.At, b.N, false); }
    }, at);

    // ---- What comes of it -------------------------------------------------------------------

    public int Triangles => (_body.Tris.Count + _stages.Sum(s => s.Tris.Count)) / 3;

    /// <summary>The gun's mesh, and one for each stage of its charge.</summary>
    public (ArrayMesh Body, ArrayMesh[] Stages) Done() => (Made(_body), _stages.Select(Made).ToArray());

    static ArrayMesh Made(Skin s)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = s.At.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = s.Normal.ToArray();
        arrays[(int)Mesh.ArrayType.Custom0] = s.Tone.ToArray();
        arrays[(int)Mesh.ArrayType.Custom1] = s.Dark.ToArray();
        arrays[(int)Mesh.ArrayType.Custom2] = s.Edge.ToArray();
        arrays[(int)Mesh.ArrayType.Custom3] = s.Lie.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = Enumerable.Range(0, s.At.Count).Select(i => new Vector2(s.Grain[2 * i], s.Grain[2 * i + 1])).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = s.Tris.ToArray();
        long bytes = (long)Mesh.ArrayCustomFormat.Rgba8Unorm;
        var format = (Mesh.ArrayFormat)(bytes << (int)Mesh.ArrayFormat.FormatCustom0Shift | bytes << (int)Mesh.ArrayFormat.FormatCustom1Shift
            | bytes << (int)Mesh.ArrayFormat.FormatCustom2Shift | bytes << (int)Mesh.ArrayFormat.FormatCustom3Shift);
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, format);
        return mesh;
    }
}

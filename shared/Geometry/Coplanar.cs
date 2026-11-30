#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace GalHack.Geometry;

/// <summary>
/// Faces that z-fight, and the one rule every mesher keeps against it. Engine-free.
/// <para>A fight: two triangles of different looks (material or colour) facing the same way, overlapping in area, nearer
/// one another than the depth buffer tells apart as far off as both are drawn and the overlap is still seen
/// (<see cref="Fights"/>). A test hands <see cref="Find"/> the triangles of whatever it built (block chunks, deco models,
/// rigs, a whole drawn scene) with a look and a source each and gets the pairs back, so every builder is held to one check.</para>
/// <para>The rule, kept by construction: every mesher hands <see cref="Cut"/> its triangles grouped into parts, and draws
/// what it gets back. Whatever lies on a face is cut into it: the face underneath loses the area the laid-on face covers,
/// so nothing is left behind it for the depth buffer to tell apart, at any distance and any angle.</para>
/// </summary>
public static class Coplanar
{
    /// <summary>One drawn, opaque triangle. <see cref="Front"/> is the side it is seen from (any length; zero takes the winding as given).</summary>
    public readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, Vector3 Front, int Look, int Source);

    /// <summary>Two faces over each other: how far apart their planes lie, the area they share, and its width (twice the area over its perimeter, m).</summary>
    public readonly record struct Pair(int P, int Q, float Gap, float Area, float Width);

    /// <summary>A kept piece of a cut face: each corner is the face's own three corners (A, B, C) blended by these weights, which sum to 1.</summary>
    public readonly record struct Piece(Vector3 A, Vector3 B, Vector3 C);

    /// <summary>How far apart two planes may lie and fight at any distance (m): a face laid on another, give or take rounding.</summary>
    public const float Gap = 0.002f;
    /// <summary>The least shared area that is a flicker anyone sees (m2): 1 cm2.</summary>
    public const float MinArea = 1e-4f;
    /// <summary>The farthest a face laid on another lies off it (m): a stand-off a mesher once gave it, give or take. Faces further apart are two things, and the depth buffer's step is theirs to clear.</summary>
    public const float Laid = 0.005f;

    /// <summary>
    /// The depth buffer a world is drawn with, as the renderer in use and the camera give it (the check reads both off the
    /// live game: <c>CoplanarScene.Live</c>). Mobile takes a 24-bit unsigned buffer wherever the card has one: a step
    /// there is seen² / near of a 2^24th (measured on the owner's card: 3 mm apart fights from about 50 m, 3 cm at 500 m,
    /// 10 cm at 1 km). Forward+ takes a 32-bit float buffer with depth reversed: a step is about seen of a 2^23rd, near or
    /// not (measured: 3 mm apart holds at 1 km).
    /// </summary>
    public readonly record struct Depth(bool Float, float Near)
    {
        /// <summary>One step of the buffer at <paramref name="seen"/> metres (m).</summary>
        public float Step(float seen) => Float ? seen / (1 << 23) : seen * seen / ((1 << 24) * Near);
    }

    /// <summary>One pixel's angle (rad): the owner's 1440p screen at the game's 75 degree view.</summary>
    const float Pixel = 1.066e-3f;

    /// <summary>How far apart two faces must lie not to fight when seen from <paramref name="seen"/> metres: two steps of the depth buffer there, and never under <see cref="Gap"/>.</summary>
    public static float Apart(float seen, Depth depth) => MathF.Max(Gap, 2f * depth.Step(seen));

    /// <summary>
    /// Whether a pair fights in a mesh drawn out to <paramref name="reach"/> metres: its planes are nearer than the depth
    /// buffer tells apart at the farthest it is seen, which is the reach or, nearer, where its overlap shrinks under a pixel.
    /// </summary>
    public static bool Fights(Pair p, float reach, Depth depth) => p.Gap < Apart(MathF.Min(reach, p.Width / Pixel), depth);

    /// <summary>How far off each kind of mesh is still drawn (m).</summary>
    public static class Reach
    {
        /// <summary>A ship's or base's blocks: no end to it, so as far as a hulk is drawn.</summary>
        public const float Structure = 1500f;
        /// <summary>A place's blocks: full within 320 m, merged into big quads out to 960 m.</summary>
        public const float Place = 960f;
        /// <summary>A deco model: as far as the place it stands in.</summary>
        public const float Deco = Place;
        /// <summary>A body: as far as anything is spawned (the spawn distance's top).</summary>
        public const float Body = 1200f;
    }

    /// <summary>The look of a face from a material and an RGBA colour, quantised so equal shades are one look.</summary>
    public static int Look(int material, Vector4 colour) =>
        HashCode.Combine(material, (int)MathF.Round(colour.X * 255f), (int)MathF.Round(colour.Y * 255f), (int)MathF.Round(colour.Z * 255f), (int)MathF.Round(colour.W * 255f));

    /// <summary>What a pair's test needs of a face, side by side.</summary>
    struct Info
    {
        public Vector3 Normal, Lo, Hi;
        public float D;
        public int Look, Group, Cx, Cy, Cz;
        public sbyte Axis;
        public bool Apart, Valid;
    }

    /// <summary>Where a face goes in the buckets: its facing and plane slab, quantised, and the cells its box touches.</summary>
    struct Bucketing
    {
        public int Nx, Ny, Nz, Dq, Hx, Hy, Hz;
    }

    const float Cell = 2f, Slab = 0.004f;

    /// <summary>Faces past this many are sorted into buckets and tried on several threads (the result is the same).</summary>
    const int ParallelFrom = 20000;

    /// <summary>
    /// Every pair of faces of different looks, facing the same way, whose planes lie within <paramref name="gap"/> and which
    /// share at least <paramref name="minArea"/> (indices into the list), in order of their indices. Pairs a caller knows
    /// can't fight are never tried: two faces of one <paramref name="group"/> (a part never lies on itself), and two faces
    /// both marked <paramref name="apart"/> (a block grid's cell faces: each is its own cell's, none lies over another).
    /// </summary>
    public static List<Pair> Find(IReadOnlyList<Face> faces, float gap = Gap, float minArea = MinArea, IReadOnlyList<int>? group = null, IReadOnlyList<bool>? apart = null)
    {
        int n = faces.Count;
        Face[]? copy = faces is List<Face> || faces is Face[] ? null : new List<Face>(faces).ToArray();
        IReadOnlyList<Face> src = copy ?? faces;
        int[]? groups = group == null ? null : new List<int>(group).ToArray();
        bool[]? aparts = apart == null ? null : new List<bool>(apart).ToArray();
        // A pair is tried in its slab and the next one up: slabs at least the gap deep.
        float slab = MathF.Max(Slab, gap);
        var info = new Info[n];
        var place = new Bucketing[n];
        // Each face's facing, plane, box and cells: on their own, so on several threads for a big mesh.
        void Fill(int from, int to)
        {
            ReadOnlySpan<Face> all = src is List<Face> l ? CollectionsMarshal.AsSpan(l) : (Face[])src;
            for (int i = from; i < to; i++)
            {
                ref readonly Face f = ref all[i];
                Vector3 c = Vector3.Cross(f.B - f.A, f.C - f.A);
                float len = c.Length();
                if (len < 2e-7f) continue; // no area
                c /= len;
                if (f.Front != Vector3.Zero && Vector3.Dot(c, f.Front) < 0f) c = -c;
                Vector3 lo = Vector3.Min(f.A, Vector3.Min(f.B, f.C)), hi = Vector3.Max(f.A, Vector3.Max(f.B, f.C));
                float d = Vector3.Dot(c, (f.A + f.B + f.C) / 3f);
                info[i] = new Info
                {
                    Normal = c, Lo = lo, Hi = hi, D = d, Look = f.Look, Group = groups?[i] ?? 0, Apart = aparts?[i] ?? false, Valid = true,
                    // The axis it faces along, when it faces along one (-1 if not): two such faces that only touch at an
                    // edge share nothing, and most neighbours in a bucket do just that.
                    Axis = (sbyte)(MathF.Abs(c.X) > 0.9999f ? 0 : MathF.Abs(c.Y) > 0.9999f ? 1 : MathF.Abs(c.Z) > 0.9999f ? 2 : -1),
                    Cx = (int)MathF.Floor(lo.X / Cell), Cy = (int)MathF.Floor(lo.Y / Cell), Cz = (int)MathF.Floor(lo.Z / Cell),
                };
                place[i] = new Bucketing
                {
                    Nx = (int)MathF.Round(c.X * 40f), Ny = (int)MathF.Round(c.Y * 40f), Nz = (int)MathF.Round(c.Z * 40f), Dq = (int)MathF.Floor(d / slab),
                    Hx = (int)MathF.Floor(hi.X / Cell), Hy = (int)MathF.Floor(hi.Y / Cell), Hz = (int)MathF.Floor(hi.Z / Cell),
                };
            }
        }
        if (n < ParallelFrom) Fill(0, n);
        else System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, n, 8192), r => Fill(r.Item1, r.Item2));

        // Buckets by facing, plane slab and 2 m cell: a face in every cell its box touches; a pair is tried only in the
        // first cell both share, so never twice. Faces marked apart are bucketed only where an unmarked face could meet
        // them (in its own plane slab or the next either side, in one of its cells): two marked faces are never tried,
        // so anywhere else a marked face has nothing to be tried against. The unmarked go first, so that is known when
        // the marked come.
        var map = new BucketMap(n);
        var bucketCell = new List<(int X, int Y, int Z)>();
        var entryBucket = new List<int>(n + n / 4);
        var entryFace = new List<int>(n + n / 4);
        for (int pass = aparts == null ? 1 : 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                ref Info fi = ref info[i];
                if (!fi.Valid || aparts != null && fi.Apart != (pass == 1)) continue;
                Bucketing pl = place[i];
                for (int x = fi.Cx; x <= pl.Hx; x++)
                    for (int y = fi.Cy; y <= pl.Hy; y++)
                        for (int z = fi.Cz; z <= pl.Hz; z++)
                        {
                            ulong key = Hash(pl.Nx, pl.Ny, pl.Nz, pl.Dq, x, y, z);
                            int b = map.Get(key);
                            if (b < 0)
                            {
                                if (pass == 1 && aparts != null && map.Get(Hash(pl.Nx, pl.Ny, pl.Nz, pl.Dq - 1, x, y, z)) < 0 && map.Get(Hash(pl.Nx, pl.Ny, pl.Nz, pl.Dq + 1, x, y, z)) < 0) continue;
                                b = bucketCell.Count;
                                map.Add(key, b);
                                bucketCell.Add((x, y, z));
                            }
                            entryBucket.Add(b);
                            entryFace.Add(i);
                        }
            }
        // The faces bucket by bucket, and where each bucket starts.
        int buckets = bucketCell.Count, m = entryFace.Count;
        var bucketStart = new int[buckets + 1];
        foreach (int b in entryBucket) bucketStart[b + 1]++;
        for (int b = 0; b < buckets; b++) bucketStart[b + 1] += bucketStart[b];
        var fill = (int[])bucketStart.Clone();
        var at = new int[m];
        for (int e = 0; e < m; e++) at[fill[entryBucket[e]]++] = entryFace[e];

        List<Pair> Try(int fromBucket, int toBucket)
        {
            var found = new List<Pair>();
            for (int b = fromBucket; b < toBucket; b++)
            {
                int start = bucketStart[b], end = bucketStart[b + 1];
                var (x, y, z) = bucketCell[b];
                Bucketing pl = place[at[start]];
                // And the bucket a slab up, the same way and cell: a pair can straddle a slab's edge.
                int u = map.Get(Hash(pl.Nx, pl.Ny, pl.Nz, pl.Dq + 1, x, y, z));
                int a0 = u < 0 ? 0 : bucketStart[u], a1 = u < 0 ? 0 : bucketStart[u + 1];
                for (int a = start; a < end; a++)
                {
                    for (int c = a + 1; c < end; c++) Test(at[a], at[c], x, y, z, found);
                    for (int c = a0; c < a1; c++) Test(at[a], at[c], x, y, z, found);
                }
            }
            return found;
        }

        void Test(int p, int q, int x, int y, int z, List<Pair> found)
        {
            if (p == q) return;
            ref Info a = ref info[p], b = ref info[q];
            if (a.Look == b.Look) return;
            if (groups != null && a.Group == b.Group) return;
            if (a.Apart && b.Apart) return;
            // Only in the first cell the two share.
            if (Math.Max(a.Cx, b.Cx) != x || Math.Max(a.Cy, b.Cy) != y || Math.Max(a.Cz, b.Cz) != z) return;
            if (Vector3.Dot(a.Normal, b.Normal) < 0.9995f) return;
            float gapPq = MathF.Abs(a.D - b.D);
            if (gapPq > gap) return;
            // Both facing along one axis: their boxes overlap across the plane both ways, or they share no area (with a
            // micrometre's overlap or less, the most they could share is far under any least area).
            int ax = a.Axis;
            if (ax >= 0 && ax == b.Axis)
            {
                Vector3 e = Vector3.Min(a.Hi, b.Hi) - Vector3.Max(a.Lo, b.Lo);
                const float Touch = 1e-6f;
                if (ax != 0 && e.X <= Touch || ax != 1 && e.Y <= Touch || ax != 2 && e.Z <= Touch) return;
            }
            var (area, rim) = Shared(src[p], src[q], a.Normal);
            if (area >= minArea) found.Add(new Pair(Math.Min(p, q), Math.Max(p, q), gapPq, area, 2f * area / MathF.Max(rim, 1e-9f)));
        }

        List<Pair> pairs;
        if (n < ParallelFrom || buckets == 0) pairs = Try(0, buckets); // a partitioner refuses an empty range
        else
        {
            var parts = new System.Collections.Concurrent.ConcurrentBag<List<Pair>>();
            System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, buckets, 4096), r => parts.Add(Try(r.Item1, r.Item2)));
            pairs = new List<Pair>();
            foreach (List<Pair> part in parts) pairs.AddRange(part);
        }
        // In index order, however the threads fell: a mesher that acts on them in turn does the same every time.
        pairs.Sort((s, t) => s.P != t.P ? s.P.CompareTo(t.P) : s.Q.CompareTo(t.Q));
        return pairs;
    }

    /// <summary>The pairs that fight (<see cref="Fights"/>) among faces drawn out to their own reach each (a pair is seen as far as the nearer reach of its two).</summary>
    public static List<Pair> Fighting(IReadOnlyList<Face> faces, Func<int, float> reach, Depth depth)
    {
        float most = 0f;
        for (int i = 0; i < faces.Count; i++) most = MathF.Max(most, reach(i));
        var fights = new List<Pair>();
        foreach (Pair p in Find(faces, MathF.Min(Laid, Apart(most, depth))))
            if (Fights(p, MathF.Min(reach(p.P), reach(p.Q)), depth)) fights.Add(p);
        return fights;
    }

    /// <summary>
    /// The one rule every mesher keeps by construction: whatever lies on a face is cut into it. Face <c>i</c> belongs to
    /// part <c>part[i]</c> (what was built as one piece: a box, a quad, a lump); faces of one part never lie on one
    /// another, nor do two marked <paramref name="grid"/> (a block grid's cell faces). Of two faces of different looks lying
    /// within <see cref="Laid"/> of one plane over each other, at any distance and on any depth buffer, the one laid on keeps its place and look (a part's face on a grid's;
    /// else, lying in one plane, the smaller part's; else the one in front, when its part comes down to the face behind,
    /// so nothing shows through the gap) and the other loses the area it covers. Returns each cut face's kept pieces
    /// (none: it is covered whole); faces not in it are drawn as they are.
    /// </summary>
    public static Dictionary<int, List<Piece>> Cut(IReadOnlyList<Face> faces, IReadOnlyList<int> part, IReadOnlyList<bool>? grid = null)
    {
        var cuts = new Dictionary<int, List<Piece>>();
        List<Pair> pairs = Find(faces, Laid, group: part, apart: grid);
        if (pairs.Count == 0) return cuts;
        int parts = 0;
        for (int i = 0; i < faces.Count; i++) parts = Math.Max(parts, part[i] + 1);
        var size = new float[parts];
        for (int i = 0; i < faces.Count; i++) size[part[i]] += Vector3.Cross(faces[i].B - faces[i].A, faces[i].C - faces[i].A).Length() * 0.5f;
        List<int>[]? bodyFaces = null;
        int[]? bodyOf = null;
        var under = new Dictionary<int, List<int>>();
        foreach (Pair p in pairs)
        {
            int back;
            if (p.Gap <= Gap)
            {
                bool gp = grid != null && grid[p.P], gq = grid != null && grid[p.Q];
                float sp = size[part[p.P]], sq = size[part[p.Q]];
                back = gp != gq ? (gp ? p.P : p.Q) : sp > sq || sp == sq && part[p.P] < part[p.Q] ? p.P : p.Q;
            }
            else
            {
                Vector3 n = Front(faces[p.P]);
                back = Vector3.Dot(n, Middle(faces[p.P])) < Vector3.Dot(n, Middle(faces[p.Q])) ? p.P : p.Q;
                // An open face standing off another can't be cut into it: what is behind would show through the gap. The
                // front one must belong to a body that comes down to the face behind (its parts welded where their
                // corners meet: a flat-shaded box is six quads of its own).
                int front = back == p.P ? p.Q : p.P;
                if (bodyFaces == null)
                {
                    bodyOf = Bodies(faces, part, parts);
                    bodyFaces = new List<int>[parts];
                    for (int i = 0; i < faces.Count; i++) (bodyFaces[bodyOf[part[i]]] ??= new List<int>()).Add(i);
                }
                float lowest = float.MaxValue;
                foreach (int i in bodyFaces[bodyOf![part[front]]])
                    lowest = MathF.Min(lowest, MathF.Min(Vector3.Dot(n, faces[i].A), MathF.Min(Vector3.Dot(n, faces[i].B), Vector3.Dot(n, faces[i].C))));
                if (lowest > Vector3.Dot(n, Middle(faces[back])) + Gap) continue;
            }
            if (!under.TryGetValue(back, out List<int>? over)) under[back] = over = new List<int>();
            over.Add(back == p.P ? p.Q : p.P);
        }
        foreach (var (back, over) in under) cuts[back] = Subtract(faces[back], over, faces);
        return cuts;
    }

    static Vector3 Middle(Face f) => (f.A + f.B + f.C) / 3f;

    /// <summary>Each part's body: parts welded wherever a corner of one lies on a corner of another (to a tenth of a millimetre).</summary>
    static int[] Bodies(IReadOnlyList<Face> faces, IReadOnlyList<int> part, int parts)
    {
        var parent = new int[parts];
        for (int g = 0; g < parts; g++) parent[g] = g;
        int Root(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        var at = new Dictionary<(int, int, int), int>();
        void Weld(Vector3 v, int g)
        {
            var key = ((int)MathF.Round(v.X * 1e4f), (int)MathF.Round(v.Y * 1e4f), (int)MathF.Round(v.Z * 1e4f));
            if (!at.TryGetValue(key, out int h)) { at[key] = g; return; }
            int a = Root(h), b = Root(g);
            if (a != b) parent[b] = a;
        }
        for (int i = 0; i < faces.Count; i++) { Weld(faces[i].A, part[i]); Weld(faces[i].B, part[i]); Weld(faces[i].C, part[i]); }
        var body = new int[parts];
        for (int g = 0; g < parts; g++) body[g] = Root(g);
        return body;
    }

    /// <summary>What is left of a face once the faces over it are taken out, in its own corners' weights (clipped in its barycentric plane, so every piece lies on it).</summary>
    static List<Piece> Subtract(Face t, List<int> over, IReadOnlyList<Face> faces)
    {
        Vector3 e1 = t.B - t.A, e2 = t.C - t.A;
        float d00 = Vector3.Dot(e1, e1), d01 = Vector3.Dot(e1, e2), d11 = Vector3.Dot(e2, e2), den = d00 * d11 - d01 * d01;
        Vector2 Uv(Vector3 p)
        {
            Vector3 d = p - t.A;
            float d20 = Vector3.Dot(d, e1), d21 = Vector3.Dot(d, e2);
            return new Vector2((d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den);
        }
        var pieces = new List<List<Vector2>> { new() { Vector2.Zero, Vector2.UnitX, Vector2.UnitY } };
        foreach (int f in over)
        {
            Vector2 a = Uv(faces[f].A), b = Uv(faces[f].B), c = Uv(faces[f].C);
            float turn = Cross(b - a, c - a);
            if (MathF.Abs(turn) < 1e-9f) continue;
            if (turn < 0f) (b, c) = (c, b);
            var next = new List<List<Vector2>>();
            foreach (List<Vector2> poly in pieces) Minus(poly, a, b, c, next);
            pieces = next;
        }
        // Slivers under a square millimetre are dropped: nothing a pixel ever shows.
        float least = 1e-6f / MathF.Max(MathF.Sqrt(MathF.Max(den, 0f)), 1e-12f);
        var kept = new List<Piece>();
        static Vector3 W(Vector2 p) => new(1f - p.X - p.Y, p.X, p.Y);
        foreach (List<Vector2> poly in pieces)
            for (int i = 1; i + 1 < poly.Count; i++)
                if (Cross(poly[i] - poly[0], poly[i + 1] - poly[0]) * 0.5f >= least) kept.Add(new Piece(W(poly[0]), W(poly[i]), W(poly[i + 1])));
        return kept;
    }

    /// <summary>A convex polygon less a counter-clockwise triangle: the pieces outside each of its edges in turn (what is inside all three goes).</summary>
    static void Minus(List<Vector2> poly, Vector2 a, Vector2 b, Vector2 c, List<List<Vector2>> into)
    {
        List<Vector2> rest = poly;
        Span<(Vector2 S, Vector2 E)> edges = stackalloc (Vector2, Vector2)[3] { (a, b), (b, c), (c, a) };
        foreach (var (s, e) in edges)
        {
            List<Vector2> outside = Clip(rest, s, e, false);
            if (outside.Count >= 3) into.Add(outside);
            rest = Clip(rest, s, e, true);
            if (rest.Count < 3) return;
        }
    }

    /// <summary>The part of a convex polygon to the left of the line from s to e (or to its right).</summary>
    static List<Vector2> Clip(List<Vector2> poly, Vector2 s, Vector2 e, bool left)
    {
        var res = new List<Vector2>(poly.Count + 2);
        const float Eps = 1e-7f;
        float Side(Vector2 p) => (left ? 1f : -1f) * Cross(e - s, p - s);
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            float sp = Side(p), sq = Side(q);
            if (sp >= -Eps) res.Add(p);
            if (sp > Eps && sq < -Eps || sp < -Eps && sq > Eps) res.Add(p + (q - p) * (sp / (sp - sq)));
        }
        return res;
    }

    /// <summary>
    /// An indexed triangle list with its cut triangles' pieces (by triangle number) in their place: a piece's corner that
    /// is one of its triangle's own keeps that vertex, any other is made by <paramref name="blend"/> from the triangle's
    /// three vertices and the weights (it returns the new vertex's index). Returns each triangle's number before the cut.
    /// </summary>
    public static int[] Rewrite(List<int> indices, IReadOnlyDictionary<int, List<Piece>> cuts, Func<int, int, int, Vector3, int> blend)
    {
        int tris = indices.Count / 3;
        var origin = new List<int>(tris);
        var res = new List<int>(indices.Count);
        for (int t = 0; t < tris; t++)
        {
            int i0 = indices[t * 3], i1 = indices[t * 3 + 1], i2 = indices[t * 3 + 2];
            if (!cuts.TryGetValue(t, out List<Piece>? pieces))
            {
                res.Add(i0); res.Add(i1); res.Add(i2);
                origin.Add(t);
                continue;
            }
            int Corner(Vector3 w) => w.X > 0.99999f ? i0 : w.Y > 0.99999f ? i1 : w.Z > 0.99999f ? i2 : blend(i0, i1, i2, w);
            foreach (Piece p in pieces)
            {
                res.Add(Corner(p.A)); res.Add(Corner(p.B)); res.Add(Corner(p.C));
                origin.Add(t);
            }
        }
        indices.Clear();
        indices.AddRange(res);
        return origin.ToArray();
    }

    /// <summary>Each vertex's part in an indexed list: the vertices its triangles join (a quad, a box, a lump), numbered from 0 in the order triangles meet them; -1 for a vertex no triangle holds.</summary>
    public static int[] PartsOf(IReadOnlyList<int> indices, int vertices)
    {
        var parent = new int[vertices];
        for (int v = 0; v < vertices; v++) parent[v] = v;
        int Root(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        for (int t = 0; t + 2 < indices.Count; t += 3)
        {
            int r0 = Root(indices[t]);
            int r1 = Root(indices[t + 1]);
            if (r0 != r1) parent[r1] = r0;
            int r2 = Root(indices[t + 2]);
            if (r0 != r2) parent[r2] = r0;
        }
        var number = new int[vertices];
        Array.Fill(number, -1);
        var partOf = new int[vertices];
        Array.Fill(partOf, -1);
        int next = 0;
        for (int t = 0; t + 2 < indices.Count; t += 3)
        {
            int r = Root(indices[t]);
            if (number[r] < 0) number[r] = next++;
        }
        for (int v = 0; v < vertices; v++) partOf[v] = number[Root(v)];
        return partOf;
    }

    /// <summary>
    /// The buckets by their hashed keys, open addressed (-1 for a key not there): a mesh's million keys, with none of a
    /// general dictionary's weight. Keys are 64-bit hashes: two buckets' keys alike is as good as never.
    /// </summary>
    sealed class BucketMap
    {
        ulong[] _keys;
        int[] _values;
        int _count;

        public BucketMap(int capacity)
        {
            int size = 64;
            while (size < capacity) size <<= 1;
            _keys = new ulong[size];
            _values = new int[size];
        }

        // 0 marks an empty slot, so a key of 0 is kept as 1.
        public void Add(ulong k, int value)
        {
            if (k == 0) k = 1;
            if (_count * 2 >= _keys.Length) Grow();
            int mask = _keys.Length - 1;
            int i = (int)(k ^ (k >> 32)) & mask;
            while (_keys[i] != 0 && _keys[i] != k) i = (i + 1) & mask;
            if (_keys[i] == 0) _count++;
            _keys[i] = k;
            _values[i] = value;
        }

        public int Get(ulong k)
        {
            if (k == 0) k = 1;
            int mask = _keys.Length - 1;
            for (int i = (int)(k ^ (k >> 32)) & mask; ; i = (i + 1) & mask)
            {
                if (_keys[i] == k) return _values[i];
                if (_keys[i] == 0) return -1;
            }
        }

        void Grow()
        {
            ulong[] keys = _keys;
            int[] values = _values;
            _keys = new ulong[keys.Length * 2];
            _values = new int[keys.Length * 2];
            _count = 0;
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] != 0) Add(keys[i], values[i]);
        }
    }

    static ulong Hash(int nx, int ny, int nz, int dq, int x, int y, int z)
    {
        ulong h = 1469598103934665603UL;
        h = (h ^ (uint)nx) * 1099511628211UL;
        h = (h ^ (uint)ny) * 1099511628211UL;
        h = (h ^ (uint)nz) * 1099511628211UL;
        h = (h ^ (uint)dq) * 1099511628211UL;
        h = (h ^ (uint)x) * 1099511628211UL;
        h = (h ^ (uint)y) * 1099511628211UL;
        h = (h ^ (uint)z) * 1099511628211UL;
        return h ^ (h >> 29);
    }

    /// <summary>A face's unit normal on the side it is seen from.</summary>
    public static Vector3 Front(Face f)
    {
        Vector3 c = Vector3.Cross(f.B - f.A, f.C - f.A);
        float len = c.Length();
        if (len < 1e-12f) return Vector3.Zero;
        c /= len;
        return f.Front != Vector3.Zero && Vector3.Dot(c, f.Front) < 0f ? -c : c;
    }

    /// <summary>The area two nearly coplanar triangles share, seen along the first one's normal, and the perimeter round it.</summary>
    public static (float Area, float Rim) Shared(Face p, Face q, Vector3 normal)
    {
        Vector3 u = Vector3.Normalize(MathF.Abs(normal.X) < 0.9f ? Vector3.Cross(normal, Vector3.UnitX) : Vector3.Cross(normal, Vector3.UnitY));
        Vector3 v = Vector3.Cross(normal, u);
        Vector3 o = p.A;
        Span<Vector2> clip = stackalloc Vector2[3];
        Span<Vector2> poly = stackalloc Vector2[12];
        Span<Vector2> next = stackalloc Vector2[12];
        clip[0] = On(p.A, o, u, v); clip[1] = On(p.B, o, u, v); clip[2] = On(p.C, o, u, v);
        poly[0] = On(q.A, o, u, v); poly[1] = On(q.B, o, u, v); poly[2] = On(q.C, o, u, v);
        int count = 3;
        // Bounding boxes first: most neighbours in a bucket don't touch.
        if (MathF.Max(clip[0].X, MathF.Max(clip[1].X, clip[2].X)) <= MathF.Min(poly[0].X, MathF.Min(poly[1].X, poly[2].X))
            || MathF.Min(clip[0].X, MathF.Min(clip[1].X, clip[2].X)) >= MathF.Max(poly[0].X, MathF.Max(poly[1].X, poly[2].X))
            || MathF.Max(clip[0].Y, MathF.Max(clip[1].Y, clip[2].Y)) <= MathF.Min(poly[0].Y, MathF.Min(poly[1].Y, poly[2].Y))
            || MathF.Min(clip[0].Y, MathF.Min(clip[1].Y, clip[2].Y)) >= MathF.Max(poly[0].Y, MathF.Max(poly[1].Y, poly[2].Y))) return (0f, 0f);
        if (Cross(clip[1] - clip[0], clip[2] - clip[0]) < 0f) (clip[1], clip[2]) = (clip[2], clip[1]);
        for (int e = 0; e < 3 && count > 0; e++)
        {
            Vector2 a = clip[e], b = clip[(e + 1) % 3];
            int m = 0;
            for (int i = 0; i < count; i++)
            {
                Vector2 s = poly[i], t = poly[(i + 1) % count];
                float ds = Cross(b - a, s - a), dt = Cross(b - a, t - a);
                if (ds >= 0f) next[m++] = s;
                if (ds >= 0f != dt >= 0f) next[m++] = s + (t - s) * (ds / (ds - dt));
            }
            Span<Vector2> swap = poly;
            poly = next;
            next = swap;
            count = m;
        }
        float area = 0f, rim = 0f;
        for (int i = 0; i < count; i++)
        {
            area += Cross(poly[i], poly[(i + 1) % count]);
            rim += Vector2.Distance(poly[i], poly[(i + 1) % count]);
        }
        return (MathF.Abs(area) * 0.5f, rim);
    }

    static Vector2 On(Vector3 w, Vector3 o, Vector3 u, Vector3 v) => new(Vector3.Dot(w - o, u), Vector3.Dot(w - o, v));

    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>Counts of pairs by the pair of sources' names, worst first.</summary>
    public static List<(string Sources, int Count)> BySource(IReadOnlyList<Face> faces, IReadOnlyList<Pair> pairs, Func<int, string> name)
    {
        var counts = new Dictionary<string, int>();
        foreach (Pair p in pairs)
        {
            string a = name(faces[p.P].Source), b = name(faces[p.Q].Source);
            string k = string.CompareOrdinal(a, b) <= 0 ? (a == b ? a : $"{a} / {b}") : $"{b} / {a}";
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }
        var list = new List<(string, int)>();
        foreach (var kv in counts) list.Add((kv.Key, kv.Value));
        list.Sort((x, y) => y.Item2.CompareTo(x.Item2));
        return list;
    }
}

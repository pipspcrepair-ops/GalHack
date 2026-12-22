#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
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

    /// <summary>
    /// Two faces over each other: the nearest their planes come where they overlap (nought where they cross), the area they
    /// share, its width (twice the area over its perimeter, m), and whether Q lies in front of P there.
    /// </summary>
    public readonly record struct Pair(int P, int Q, float Gap, float Area, float Width, bool Above);

    /// <summary>A kept piece of a cut face: each corner is the face's own three corners (A, B, C) blended by these weights, which sum to 1.</summary>
    public readonly record struct Piece(Vector3 A, Vector3 B, Vector3 C);

    /// <summary>How far apart two planes may lie and fight at any distance (m): a face laid on another, give or take rounding.</summary>
    public const float Gap = 0.002f;
    /// <summary>The least shared area that is a flicker anyone sees (m2): 1 cm2.</summary>
    public const float MinArea = 1e-4f;
    /// <summary>The farthest a face laid on another lies off it (m): a stand-off a mesher once gave it, give or take. Faces further apart are two things, and the depth buffer's step is theirs to clear.</summary>
    public const float Laid = 0.005f;
    /// <summary>How near two faces' facings come and fight (the dot of their facings): 1.8 degrees apart.</summary>
    public const float SameWay = 0.9995f;

    /// <summary>
    /// The cut takes more than the check finds fighting, so nothing it leaves fights however it is drawn: the same faces set
    /// down in another frame (turned, moved out into a place), or cut into pieces whose facings come from their own corners,
    /// are rounded afresh, and a pair a hair short of fighting in its own frame (leant 1.81 degrees, a dot of 0.99948) fights
    /// there (0.99959). It takes facings to 2.6 degrees apart, overlaps from half the least area, and lays on what lies within
    /// a tenth of a millimetre past the gap.
    /// </summary>
    public const float CutFacing = 0.999f;
    const float CutArea = MinArea / 2f, CutGap = Gap + 1e-4f;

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
    public const float Pixel = 1.066e-3f;

    /// <summary>How far apart two faces must lie not to fight when seen from <paramref name="seen"/> metres: two steps of the depth buffer there, and never under <see cref="Gap"/>.</summary>
    public static float Apart(float seen, Depth depth) => MathF.Max(Gap, 2f * depth.Step(seen));

    /// <summary>
    /// Whether a pair fights in a mesh drawn out to <paramref name="reach"/> metres: its planes are nearer than the depth
    /// buffer tells apart at the farthest it is seen, which is the reach or, nearer, where its overlap shrinks under a pixel.
    /// An overlap under a pixel wide even at the camera's near plane is never seen at all.
    /// </summary>
    public static bool Fights(Pair p, float reach, Depth depth) => p.Width / Pixel >= depth.Near && p.Gap < Apart(MathF.Min(reach, p.Width / Pixel), depth);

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

    /// <summary>
    /// A colour channel as it is drawn: the engine keeps a vertex colour in eight bits a channel, cut off (74.97 is drawn as
    /// 74), so a mesher sets each its byte, a quarter into it. A look (which rounds), the engine, and a cut piece's corners
    /// blended from one colour then all read that one byte: rounded, 74.97 and 75.06 were one look to the cut and two drawn,
    /// and two faces laid one on the other were never cut.
    /// </summary>
    public static float Drawn(float c) => (MathF.Floor(Math.Clamp(c, 0f, 1f) * 255f) + 0.25f) / 255f;

    /// <summary>The look of a face from a material and an RGBA colour, quantised so equal shades are one look.</summary>
    public static int Look(int material, Vector4 colour) =>
        HashCode.Combine(material, (int)MathF.Round(colour.X * 255f), (int)MathF.Round(colour.Y * 255f), (int)MathF.Round(colour.Z * 255f), (int)MathF.Round(colour.W * 255f));

    /// <summary>
    /// The look a mesher cuts by: its material and all three corners' colours. Two faces shaded across differently are two
    /// looks however their first corners match (two crossing strips of a crate's lid): the check, taking a face by its
    /// first corner, sees a piece of one, its corners blended, as a look of its own over the other.
    /// </summary>
    public static int Look(int material, Vector4 a, Vector4 b, Vector4 c) => HashCode.Combine(Look(material, a), Look(material, b), Look(material, c));

    /// <summary>What a pair's test needs of a face, side by side.</summary>
    struct Info
    {
        public Vector3 Normal, Lo, Hi;
        public int Look, Group, Cx, Cy, Cz, Hx, Hy, Hz;
        public sbyte Axis;
        public byte Classes;
        public bool Apart, Valid;
    }

    /// <summary>A bucket: a class of facings and a cell.</summary>
    readonly record struct Key(int Class, int X, int Y, int Z);

    const float Cell = 2f;

    /// <summary>What a thread's next call works in again, for meshes the size of a chunk of blocks: an edit cuts each chunk it touches.</summary>
    sealed class Scratch
    {
        /// <summary>Faces: a mesh bigger than this (a whole place's) works in its own, and leaves nothing behind.</summary>
        public const int Most = 20000;

        public readonly BucketMap Map = new(64);
        public readonly List<Key> Keys = new();
        public readonly List<int> Buckets = new(), Faces = new();
        public readonly Dictionary<(int, int, int), int> Corners = new();
    }

    [ThreadStatic] static Scratch? _scratch;

    /// <summary>Faces past this many are sorted into buckets and tried on several threads (the result is the same).</summary>
    const int ParallelFrom = 20000;

    /// <summary>
    /// The classes of facing a face is tried in (bits: the axis it faces most along, with its sign, 0 to 5): its own, and
    /// any other axis within the lean two faces facing the same way may have between them (near a diagonal), so that two
    /// such faces always share one. Two facings 2.6 degrees apart (the widest <see cref="Find"/> is asked for: the cut's)
    /// differ by 0.045 in any component, so the axes they face most along differ in share by at most twice that.
    /// </summary>
    static byte Classes(Vector3 n)
    {
        float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z), most = MathF.Max(ax, MathF.Max(ay, az));
        const float Lean = 0.09f;
        byte mask = 0;
        if (ax >= most - Lean) mask |= (byte)(1 << (n.X > 0 ? 0 : 1));
        if (ay >= most - Lean) mask |= (byte)(1 << (n.Y > 0 ? 2 : 3));
        if (az >= most - Lean) mask |= (byte)(1 << (n.Z > 0 ? 4 : 5));
        return mask;
    }

    /// <summary>
    /// Every pair of faces of different looks, facing the same way (within <paramref name="facing"/>), whose planes lie within
    /// <paramref name="gap"/> and which share at least <paramref name="minArea"/> (indices into the list), in order of their indices. Pairs a caller knows
    /// can't fight are never tried: two faces of one <paramref name="group"/> (a part never lies on itself), and two faces
    /// both marked <paramref name="apart"/> (a block grid's cell faces: each is its own cell's, none lies over another).
    /// Where the faces lie and how they are turned changes nothing: every pair that comes within the gap is tried.
    /// </summary>
    public static List<Pair> Find(IReadOnlyList<Face> faces, float gap = Gap, float minArea = MinArea, IReadOnlyList<int>? group = null, IReadOnlyList<bool>? apart = null, float facing = SameWay)
    {
        int n = faces.Count;
        Face[]? copy = faces is List<Face> || faces is Face[] ? null : new List<Face>(faces).ToArray();
        IReadOnlyList<Face> src = copy ?? faces;
        IReadOnlyList<int>? groups = group;
        IReadOnlyList<bool>? aparts = apart;
        // Two faces within the gap of each other somewhere lie within twice it along their class's axis (they lean off it by
        // 55 degrees at most): in a bucket, each is tried only against those whose spans along that axis come that near its own.
        float reach = gap * 2f;
        // (Its scratch is lent and given back: a block edited runs this for each chunk it touches, and arrays this size fresh each time
        // brought on a collection of everything.)
        var ints = System.Buffers.ArrayPool<int>.Shared;
        Info[] info = System.Buffers.ArrayPool<Info>.Shared.Rent(n);
        Array.Clear(info, 0, n);
        // Each face's facing, box and cells: on their own, so on several threads for a big mesh.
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
                // The axis it faces along, when it faces along one (-1 if not): two such faces that only touch at an edge
                // share nothing, and most neighbours in a bucket do just that.
                c = Snap(c, f, out sbyte axis);
                // The cells its box touches, the box grown by the reach: two faces a hair apart either side of a cell's
                // face share a cell.
                Vector3 clo = (lo - new Vector3(reach)) / Cell, chi = (hi + new Vector3(reach)) / Cell;
                info[i] = new Info
                {
                    Normal = c, Lo = lo, Hi = hi, Look = f.Look, Group = groups?[i] ?? 0, Apart = aparts?[i] ?? false, Valid = true, Axis = axis, Classes = Classes(c),
                    Cx = (int)MathF.Floor(clo.X), Cy = (int)MathF.Floor(clo.Y), Cz = (int)MathF.Floor(clo.Z),
                    Hx = (int)MathF.Floor(chi.X), Hy = (int)MathF.Floor(chi.Y), Hz = (int)MathF.Floor(chi.Z),
                };
            }
        }
        if (n < ParallelFrom) Fill(0, n);
        else System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, n, 8192), r => Fill(r.Item1, r.Item2));

        // Buckets by class of facing and 2 m cell: a face in every cell its box touches, in each of its classes; a pair is
        // tried only in the first cell both share and the first class both are in, so never twice. Faces marked apart go
        // only where an unmarked face is (two marked faces are never tried): the unmarked go first.
        Scratch own = n < Scratch.Most ? _scratch ??= new Scratch() : new Scratch();
        BucketMap map = own.Map;
        map.Clear();
        List<Key> bucketKey = own.Keys;
        List<int> entryBucket = own.Buckets, entryFace = own.Faces;
        bucketKey.Clear();
        entryBucket.Clear();
        entryFace.Clear();
        for (int pass = aparts == null ? 1 : 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                ref Info fi = ref info[i];
                if (!fi.Valid || aparts != null && fi.Apart != (pass == 1)) continue;
                for (int k = 0; k < 6; k++)
                {
                    if ((fi.Classes & (1 << k)) == 0) continue;
                    for (int x = fi.Cx; x <= fi.Hx; x++)
                        for (int y = fi.Cy; y <= fi.Hy; y++)
                            for (int z = fi.Cz; z <= fi.Hz; z++)
                            {
                                var key = new Key(k, x, y, z);
                                ulong h = Hash(key);
                                int b = map.Get(h);
                                if (b < 0)
                                {
                                    if (pass == 1 && aparts != null) continue;
                                    b = bucketKey.Count;
                                    map.Add(h, b);
                                    bucketKey.Add(key);
                                }
                                entryBucket.Add(b);
                                entryFace.Add(i);
                            }
                }
            }
        // The faces bucket by bucket, and where each bucket starts.
        int buckets = bucketKey.Count, m = entryFace.Count;
        int[] bucketStart = ints.Rent(buckets + 1), fill = ints.Rent(buckets + 1);
        Array.Clear(bucketStart, 0, buckets + 1);
        foreach (int b in entryBucket) bucketStart[b + 1]++;
        for (int b = 0; b < buckets; b++) bucketStart[b + 1] += bucketStart[b];
        Array.Copy(bucketStart, fill, buckets);
        int[] at = ints.Rent(m);
        for (int e = 0; e < m; e++) at[fill[entryBucket[e]]++] = entryFace[e];

        float[] low = System.Buffers.ArrayPool<float>.Shared.Rent(m); // each entry's low end along its bucket's axis, sorted bucket by bucket

        List<Pair> Try(int fromBucket, int toBucket)
        {
            var found = new List<Pair>();
            for (int b = fromBucket; b < toBucket; b++)
            {
                int start = bucketStart[b], end = bucketStart[b + 1];
                if (end - start < 2) continue;
                Key k = bucketKey[b];
                int axis = k.Class >> 1;
                for (int e = start; e < end; e++) low[e] = info[at[e]].Lo[axis];
                Array.Sort(low, at, start, end - start);
                for (int a = start; a < end; a++)
                {
                    float top = info[at[a]].Hi[axis] + reach;
                    for (int c = a + 1; c < end && low[c] <= top; c++) Test(at[a], at[c], k, found);
                }
            }
            return found;
        }

        void Test(int p, int q, Key k, List<Pair> found)
        {
            if (p == q) return;
            ref Info a = ref info[p], b = ref info[q];
            if (a.Look == b.Look) return;
            if (groups != null && a.Group == b.Group) return;
            if (a.Apart && b.Apart) return;
            // Only in the first cell the two share, and the first class.
            if (Math.Max(a.Cx, b.Cx) != k.X || Math.Max(a.Cy, b.Cy) != k.Y || Math.Max(a.Cz, b.Cz) != k.Z) return;
            if (System.Numerics.BitOperations.TrailingZeroCount(a.Classes & b.Classes) != k.Class) return;
            if (Vector3.Dot(a.Normal, b.Normal) < facing) return;
            // Both facing along one axis: their boxes overlap across the plane both ways, or they share no area (with a
            // micrometre's overlap or less, the most they could share is far under any least area).
            int ax = a.Axis;
            if (ax >= 0 && ax == b.Axis)
            {
                Vector3 e = Vector3.Min(a.Hi, b.Hi) - Vector3.Max(a.Lo, b.Lo);
                const float Touch = 1e-6f;
                if (ax != 0 && e.X <= Touch || ax != 1 && e.Y <= Touch || ax != 2 && e.Z <= Touch) return;
            }
            // Seen along the mean of their facings. How far apart they lie where they overlap is bounded by how far each
            // one's corners lie from the other's plane: first that, then the shared area and the gap across it.
            Vector3 seen = Vector3.Normalize(a.Normal + b.Normal);
            Face fp = src[p], fq = src[q];
            if (Clear(fp, b.Normal, fq.A, seen, gap, 1f) || Clear(fq, a.Normal, fp.A, seen, gap, -1f)) return;
            var (area, rim, low, high) = Shared(fp, fq, seen, a.Normal, b.Normal);
            if (area < minArea) return;
            float gapPq = low <= 0f && high >= 0f ? 0f : MathF.Min(MathF.Abs(low), MathF.Abs(high));
            if (gapPq > gap) return;
            bool above = low + high > 0f; // q in front of p
            found.Add(p < q ? new Pair(p, q, gapPq, area, 2f * area / MathF.Max(rim, 1e-9f), above) : new Pair(q, p, gapPq, area, 2f * area / MathF.Max(rim, 1e-9f), !above));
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
        System.Buffers.ArrayPool<Info>.Shared.Return(info);
        System.Buffers.ArrayPool<float>.Shared.Return(low);
        ints.Return(at);
        ints.Return(bucketStart);
        ints.Return(fill);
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
    /// else, lying in one plane, the smaller part's, and of two parts alike the face <see cref="Before"/> the other, so two
    /// builds that each see the pair among other faces choose alike; else the one in front, when its part comes down to the face behind,
    /// so nothing shows through the gap) and the other loses the area it covers. A face drawn from both sides (a leaf's
    /// card) is in the list twice, its back a second entry facing the other way, of its part, that <paramref name="drawn"/>
    /// names the front of: what lies on either side is cut out of the one face. Faces marked <paramref name="flush"/> stand
    /// for what may stand flush against the mesh, never drawn (a wall at a piece's side): what lies on one is cut away, merged
    /// with what stands there. Returns each cut face's kept pieces (none: it is covered whole), every corner shared along their
    /// edges (<see cref="Share"/>: a face beside a cut one is in it too where the cut left corners on the edge between them);
    /// faces not in it are drawn as they are. Cutting can leave pieces that lie on one another still: cut
    /// <paramref name="again"/>, until nothing more is, what is left is looked at each time and cut into the faces given, and only what the last
    /// round leaves is put together.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Dictionary<int, List<Piece>> Cut(IReadOnlyList<Face> faces, IReadOnlyList<int> part, IReadOnlyList<bool>? grid = null, IReadOnlyList<int>? drawn = null, IReadOnlyList<bool>? flush = null, bool again = false)
    {
        var cuts = new Dictionary<int, List<Piece>>();
        var left = new Dictionary<int, List<List<Vector2>>>();
        if (!Round(faces, part, grid, drawn, flush, null, left)) return cuts;
        for (int round = 1; again && round < 8; round++)
        {
            // What is left of each face as faces of their own, and whose they are.
            var (now, of, nowPart, nowDrawn) = (new List<Face>(faces.Count * 2), new List<int>(), new List<int>(), new List<int>());
            var nowGrid = grid == null ? null : new List<bool>();
            var nowFlush = flush == null ? null : new List<bool>();
            var first = new int[faces.Count];
            var pieces = new Dictionary<int, List<Piece>?>(left.Count);
            foreach (var (i, polys) in left) pieces[i] = new Sheet(faces[i], polys).Pieces();
            for (int i = 0; i < faces.Count; i++)
            {
                Face f = faces[i];
                int front = drawn?[i] ?? i, n = 0;
                first[i] = now.Count;
                void Add(Face piece)
                {
                    now.Add(piece);
                    of.Add(i);
                    nowPart.Add(part[i]);
                    nowDrawn.Add(first[front] + n++);
                    nowGrid?.Add(grid![i]);
                    nowFlush?.Add(flush![i]);
                }
                if (!pieces.TryGetValue(front, out List<Piece>? kept) || kept == null) { Add(f); continue; }
                Vector3 At(Vector3 w) => f.A * w.X + f.B * w.Y + f.C * w.Z;
                foreach (Piece p in kept) Add(f with { A = At(p.A), B = At(p.B), C = At(p.C) });
            }
            if (!Round(now, nowPart, nowGrid, nowDrawn, nowFlush, (faces, of), left)) break;
        }
        Share(faces, left, drawn, flush, cuts);
        return cuts;
    }

    /// <summary>
    /// One round of the cut: takes what lies on each face out of what is <paramref name="left"/> of it (by face; whole if not in it), and says whether
    /// anything did. With <paramref name="whole"/> the faces are pieces: the faces they are of, and which each is of.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static bool Round(IReadOnlyList<Face> faces, IReadOnlyList<int> part, IReadOnlyList<bool>? grid, IReadOnlyList<int>? drawn, IReadOnlyList<bool>? flush, (IReadOnlyList<Face> Faces, List<int> Of)? whole, Dictionary<int, List<List<Vector2>>> left)
    {
        List<Pair> pairs = Find(faces, Laid, CutArea, part, grid, CutFacing);
        if (pairs.Count == 0) return false;
        int parts = 0;
        for (int i = 0; i < faces.Count; i++) parts = Math.Max(parts, part[i] + 1);
        var size = new float[parts];
        for (int i = 0; i < faces.Count; i++)
            if (drawn == null || drawn[i] == i) size[part[i]] += Vector3.Cross(faces[i].B - faces[i].A, faces[i].C - faces[i].A).Length() * 0.5f;
        List<int>[]? bodyFaces = null;
        int[]? bodyOf = null;
        var under = new Dictionary<int, List<(int Over, int Side)>>();
        foreach (Pair p in pairs)
        {
            int back;
            bool fp = flush != null && flush[p.P], fq = flush != null && flush[p.Q];
            if (fp || fq)
            {
                if (fp && fq || p.Gap > CutGap) continue;
                back = fp ? p.Q : p.P;
            }
            else if (p.Gap <= CutGap)
            {
                bool gp = grid != null && grid[p.P], gq = grid != null && grid[p.Q];
                float sp = size[part[p.P]], sq = size[part[p.Q]];
                back = gp != gq ? (gp ? p.P : p.Q) : sp != sq ? (sp > sq ? p.P : p.Q) : Before(faces[p.P], faces[p.Q]) ? p.P : p.Q;
            }
            else
            {
                back = p.Above ? p.P : p.Q;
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
                // How low it comes, over the plane of the face behind.
                Vector3 n = Facing(faces[back]), floor = faces[back].A;
                float lowest = float.MaxValue;
                foreach (int i in bodyFaces[bodyOf![part[front]]])
                    lowest = MathF.Min(lowest, MathF.Min(Vector3.Dot(n, faces[i].A - floor), MathF.Min(Vector3.Dot(n, faces[i].B - floor), Vector3.Dot(n, faces[i].C - floor))));
                if (lowest > Gap) continue;
            }
            int face = drawn?[back] ?? back;
            if (whole is { } w) face = w.Of[face];
            if (!under.TryGetValue(face, out var over)) under[face] = over = new();
            over.Add((back == p.P ? p.Q : p.P, back));
        }
        foreach (var (face, over) in under) left[face] = Subtract((whole?.Faces ?? faces)[face], left.GetValueOrDefault(face), over, faces);
        return under.Count > 0;
    }

    /// <summary>
    /// A fixed order of faces by where their corners lie, then their looks, whatever order they are handed in: two builds
    /// that each cut the same two faces among others (a window of a place and the window next to it) choose alike.
    /// </summary>
    static bool Before(Face a, Face b)
    {
        static int Order(Vector3 u, Vector3 v) => u.X != v.X ? u.X.CompareTo(v.X) : u.Y != v.Y ? u.Y.CompareTo(v.Y) : u.Z.CompareTo(v.Z);
        int c = Order(a.A, b.A);
        if (c == 0) c = Order(a.B, b.B);
        if (c == 0) c = Order(a.C, b.C);
        return c != 0 ? c < 0 : a.Look < b.Look;
    }

    /// <summary>Each part's body: parts welded wherever a corner of one lies on a corner of another (to a tenth of a millimetre).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static int[] Bodies(IReadOnlyList<Face> faces, IReadOnlyList<int> part, int parts)
    {
        var parent = new int[parts];
        for (int g = 0; g < parts; g++) parent[g] = g;
        int Root(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        Dictionary<(int, int, int), int> at = faces.Count < Scratch.Most ? (_scratch ??= new Scratch()).Corners : new();
        at.Clear();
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

    /// <summary>
    /// What is left of a face (<paramref name="pieces"/>; none: all of it) once the faces over it are taken out, in its own corners' weights (clipped in its barycentric
    /// plane, so every piece lies on it). The weights are worked in double: a long thin face (a merged run of block faces,
    /// a strip down a coach's side) has a Gram determinant that is the small difference of two large products, and in single
    /// precision its cut came out millimetres off, leaving a sliver of it under the face it was cut for. A face over it is
    /// laid onto its plane along the mean of the two facings (the side of it the pair was found on), the way
    /// <see cref="Find"/> sees what they share, so a face tilted a hair off it is taken out where the check sees it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)] // (seldom run, so left in the runtime's first slow code: a wall with 57 devices' faces on it took 9 ms the first time)
    static List<List<Vector2>> Subtract(Face t, List<List<Vector2>>? pieces, List<(int Over, int Side)> over, IReadOnlyList<Face> faces)
    {
        var flat = new Flat(t);
        Vector3 nt = Facing(t), along = nt;
        Vector2 Uv(Vector3 p)
        {
            Vector3 d = p - t.A;
            return flat.Uv(d - along * (Vector3.Dot(nt, d) / Vector3.Dot(nt, along)));
        }
        pieces ??= new() { new() { Vector2.Zero, Vector2.UnitX, Vector2.UnitY } };
        foreach (var (f, side) in over)
        {
            along = Vector3.Normalize(Facing(faces[side]) + Facing(faces[f]));
            Vector2 a = Uv(faces[f].A), b = Uv(faces[f].B), c = Uv(faces[f].C);
            float turn = Cross(b - a, c - a);
            if (MathF.Abs(turn) < 1e-9f) continue;
            if (turn < 0f) (b, c) = (c, b);
            var next = new List<List<Vector2>>();
            foreach (List<Vector2> poly in pieces) Minus(poly, a, b, c, next);
            pieces = next;
        }
        return pieces;
    }

    /// <summary>A corner by where it stands, to a tenth of a millimetre.</summary>
    static (int, int, int) Spot(Vector3 v) => ((int)MathF.Round(v.X * 1e4f), (int)MathF.Round(v.Y * 1e4f), (int)MathF.Round(v.Z * 1e4f));

    /// <summary>How near two corners, or a corner and an edge, are one (m): past what single precision rounds a place's coordinates to, under what a pixel shows.</summary>
    const float Weld = 1e-4f;

    /// <summary>
    /// How near two faces' cuts cross the edge between them to be one corner (m). What lies on both is laid onto each along its own facing,
    /// so the two crossings come out a hair apart: each kept, both faces would be cut in two there for nothing. Only where what that moves
    /// is too little to cut (<see cref="Moves"/>): a long edge drawn half a millimetre off leaves a strip under what it was cut for.
    /// </summary>
    const float Crossing = 5e-4f;

    /// <summary>Whether a corner may be moved this far (m), the edges at it running up to <paramref name="reach"/> m from it.</summary>
    static bool Moves(float far, float reach) => far <= Weld || far <= Crossing && far * reach <= CutArea;

    /// <summary>A face's own plane: its corners' weights (u on B, v on C) from a point off A, worked in double (<see cref="Subtract"/>), and metres in it.</summary>
    readonly struct Flat
    {
        readonly Vector3 _a, _e1, _e2;
        readonly double _d00, _d01, _d11, _den;

        public Flat(Face t)
        {
            (_a, _e1, _e2) = (t.A, t.B - t.A, t.C - t.A);
            (_d00, _d01, _d11) = (Dot(_e1, _e1), Dot(_e1, _e2), Dot(_e2, _e2));
            _den = _d00 * _d11 - _d01 * _d01;
        }

        static double Dot(Vector3 a, Vector3 b) => (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z;

        /// <summary>Whether it is too thin to have an inside.</summary>
        public bool Line => _d00 <= 0.0 || _den <= _d00 * Weld * Weld;

        /// <summary>The weights of a point of its plane, <paramref name="d"/> off its corner A.</summary>
        public Vector2 Uv(Vector3 d)
        {
            double d20 = Dot(d, _e1), d21 = Dot(d, _e2);
            return new Vector2((float)((_d11 * d20 - _d01 * d21) / _den), (float)((_d00 * d21 - _d01 * d20) / _den));
        }

        /// <summary>Metres in its plane, along its first edge and across it.</summary>
        public Vector2 Metres(Vector2 uv)
        {
            double len = Math.Sqrt(_d00);
            return new Vector2((float)(uv.X * len + uv.Y * _d01 / len), (float)(uv.Y * Math.Sqrt(_den) / len));
        }

        public Vector3 Point(Vector2 uv) => _a + _e1 * uv.X + _e2 * uv.Y;
    }

    /// <summary>
    /// What is left of a face, put together: its corners, each once, and its pieces as rings of them (each the way round its face is),
    /// every ring with every corner that lies on its edges. Pieces the cut split for no need are one again (<see cref="Join"/>).
    /// </summary>
    sealed class Sheet
    {
        public readonly Flat Flat;
        readonly Vector3 _a;
        readonly List<Vector2> _uv = new() { Vector2.Zero, Vector2.UnitX, Vector2.UnitY }, _at = new();
        readonly List<bool> _used = new() { true, true, true };
        /// <summary>The last corner in each square of the plane, four welds wide, and for each corner the one before it there.</summary>
        readonly Dictionary<(int, int), int> _near = new();
        readonly List<int> _also = new();
        readonly List<List<int>> _rings = new();
        readonly bool _cut;
        /// <summary>From which corner on they are the faces' beside it, and on which of its own edges.</summary>
        int _own = int.MaxValue;
        readonly List<int> _edge = new();

        public Sheet(Face t, List<List<Vector2>>? pieces)
        {
            (Flat, _a, _cut) = (new Flat(t), t.A, pieces != null);
            foreach (Vector2 uv in _uv) _at.Add(Flat.Metres(uv));
            if (pieces == null || Flat.Line) { _rings.Add(new List<int> { 0, 1, 2 }); return; }
            foreach (List<Vector2> poly in pieces)
            {
                var ring = new List<int>(poly.Count);
                for (int i = 0; i < poly.Count; i++)
                {
                    Vector2 here = Flat.Metres(poly[i]);
                    int c = Corner(poly[i], MathF.Max(Vector2.Distance(here, Flat.Metres(poly[(i + 1) % poly.Count])), Vector2.Distance(here, Flat.Metres(poly[(i + poly.Count - 1) % poly.Count]))));
                    if (!ring.Contains(c)) ring.Add(c);
                }
                if (ring.Count >= 3) _rings.Add(ring);
            }
            Fill();
            Join();
        }

        /// <summary>The corner at a point of the plane: one that is there, or a new one. The edges at it run up to <paramref name="reach"/> m from it.</summary>
        int Corner(Vector2 uv, float reach = 0f)
        {
            Vector2 at = Flat.Metres(uv);
            // (A near one is in the square it stands in or in one beside it.)
            if (_also.Count == 0) for (int i = 0; i < 3; i++) Place(i);
            var (low, high) = (Square(at.X - Weld, at.Y - Weld), Square(at.X + Weld, at.Y + Weld));
            for (int x = low.Item1; x <= high.Item1; x++)
            for (int y = low.Item2; y <= high.Item2; y++)
                for (int i = _near.GetValueOrDefault((x, y), -1); i >= 0; i = _also[i])
                    if (MathF.Abs(_at[i].X - at.X) <= Weld && MathF.Abs(_at[i].Y - at.Y) <= Weld) { _used[i] = true; return i; }
            // Crossing an edge of the face beside an end of it: there.
            for (int i = 0; i < 3; i++)
                if (Moves(Vector2.Distance(_at[i], at), reach) && (Beside(i, at) || Beside((i + 2) % 3, at))) return i;
            _uv.Add(uv);
            _at.Add(at);
            _used.Add(true);
            Place(_at.Count - 1);
            return _at.Count - 1;
        }

        static (int, int) Square(float x, float y) => ((int)MathF.Floor(x / (Weld * 4f)), (int)MathF.Floor(y / (Weld * 4f)));

        /// <summary>Puts a corner in its square.</summary>
        void Place(int c)
        {
            if (c == _also.Count) _also.Add(-1);
            var square = Square(_at[c].X, _at[c].Y);
            _also[c] = _near.GetValueOrDefault(square, -1);
            _near[square] = c;
        }

        /// <summary>Whether a point lies on the line of one of the face's own edges.</summary>
        bool Beside(int edge, Vector2 at)
        {
            Vector2 a = _at[edge], way = _at[(edge + 1) % 3] - a;
            return MathF.Abs(Cross(way, at - a)) <= Weld * way.Length();
        }

        /// <summary>A corner the face beside it has on the edge between them.</summary>
        public void Add(int edge, Vector3 p)
        {
            _own = Math.Min(_own, _at.Count);
            if (Corner(Flat.Uv(p - _a)) >= _own + _edge.Count) _edge.Add(edge);
        }

        /// <summary>Where along the edge from a to b a corner lies, m, or -1 off it or at its ends.</summary>
        float On(int c, Vector2 a, Vector2 way, float len)
        {
            Vector2 d = _at[c] - a;
            float along = Vector2.Dot(d, way);
            return along > Weld && along < len - Weld && MathF.Abs(Cross(way, d)) <= Weld ? along : -1f;
        }

        /// <summary>Sets a corner on one of the face's own edges to where the face beside it has it.</summary>
        public void Move(int c, Vector3 p)
        {
            var square = Square(_at[c].X, _at[c].Y);
            if (_near[square] == c) _near[square] = _also[c];
            else
            {
                int later = _near[square];
                while (_also[later] != c) later = _also[later];
                _also[later] = _also[c];
            }
            _uv[c] = Flat.Uv(p - _a);
            _at[c] = Flat.Metres(_uv[c]);
            Place(c);
        }

        /// <summary>How far the edges of its pieces run from a corner, m.</summary>
        public float Reach(int c)
        {
            float far = 0f;
            foreach (List<int> ring in _rings)
                if (ring.IndexOf(c) is >= 0 and int i)
                    far = MathF.Max(far, MathF.Max(Vector2.Distance(_at[c], _at[ring[(i + 1) % ring.Count]]), Vector2.Distance(_at[c], _at[ring[(i + ring.Count - 1) % ring.Count]])));
            return far;
        }

        /// <summary>The corners partway along one of the face's own edges (0: A to B, 1: B to C, 2: C to A).</summary>
        public IEnumerable<(int C, Vector3 At)> Rim(int edge)
        {
            Vector2 a = _at[edge], way = _at[(edge + 1) % 3] - a;
            float len = way.Length();
            way /= len;
            for (int c = 3; c < _at.Count; c++)
                if (_used[c] && On(c, a, way, len) >= 0f) yield return (c, Flat.Point(_uv[c]));
        }

        /// <summary>
        /// Gives every ring the corners that lie partway along its edges. One on two of its edges, or at a corner of it and on an edge, is where
        /// it is thinner than the weld: there it comes apart in two, and what is only a line goes. (A corner of the face beside it is only on
        /// the edge between the two: a piece that comes to that edge at a slant just short of it has nothing there.)
        /// </summary>
        void Fill()
        {
            var on = new List<(float Along, int C)>();
            var full = new List<int>();
            var rings = new List<List<int>>(_rings.Count);
            // The corners in order along each axis: an edge looks among those beside its shorter side.
            var (byX, byY) = (new (float At, int C)[_at.Count], new (float At, int C)[_at.Count]);
            for (int c = 0; c < _at.Count; c++) (byX[c], byY[c]) = ((_at[c].X, c), (_at[c].Y, c));
            Array.Sort(byX);
            Array.Sort(byY);
            foreach (List<int> ring in _rings)
            {
                full.Clear();
                void Next(int c)
                {
                    int since = full.IndexOf(c);
                    if (since < 0) { full.Add(c); return; }
                    if (full.Count - since >= 3) rings.Add(full.GetRange(since, full.Count - since));
                    full.RemoveRange(since + 1, full.Count - since - 1);
                }
                for (int i = 0; i < ring.Count; i++)
                {
                    int p = ring[i], q = ring[(i + 1) % ring.Count];
                    Next(p);
                    Vector2 a = _at[p], way = _at[q] - a;
                    float len = way.Length();
                    way /= len;
                    on.Clear();
                    bool upright = MathF.Abs(way.X) < MathF.Abs(way.Y);
                    var line = upright ? byX : byY;
                    var (low, high) = upright ? (MathF.Min(a.X, _at[q].X), MathF.Max(a.X, _at[q].X)) : (MathF.Min(a.Y, _at[q].Y), MathF.Max(a.Y, _at[q].Y));
                    int k = Array.BinarySearch(line, (low - Weld * 2f, -1));
                    for (k = k < 0 ? ~k : k; k < line.Length && line[k].At <= high + Weld * 2f; k++)
                        if (line[k].C is var c && _used[c] && c != p && c != q && On(c, a, way, len) is >= 0f and float along && (c < _own || Beside(_edge[c - _own], a) && Beside(_edge[c - _own], _at[q]))) on.Add((along, c));
                    on.Sort();
                    foreach (var (_, c) in on) Next(c);
                }
                if (full.Count >= 3) rings.Add(new List<int>(full));
            }
            _rings.Clear();
            _rings.AddRange(rings);
        }

        /// <summary>
        /// Makes one ring of two that share an edge, or edges in a row: the cut runs on along each edge of what it takes out,
        /// splitting pieces far from it. Then takes out the corners no ring turns at any more.
        /// </summary>
        void Join()
        {
            static long Way(int a, int b) => a * 0x9E3779B1L + b; // (an edge, the way a ring goes round it)
            var of = new Dictionary<long, int>();
            for (int r = 0; r < _rings.Count; r++)
                for (int i = 0; i < _rings[r].Count; i++) of[Way(_rings[r][i], _rings[r][(i + 1) % _rings[r].Count])] = r;
            for (bool joined = true; joined;)
            {
                joined = false;
                for (int r = 0; r < _rings.Count; r++)
                    for (int i = 0; i < _rings[r].Count; i++)
                    {
                        List<int> ring = _rings[r];
                        int n = ring.Count;
                        int Beside(int k) => of.TryGetValue(Way(ring[(k + 1) % n], ring[k % n]), out int s) ? s : -1;
                        int other = Beside(i);
                        if (other < 0 || other == r || Beside(i + n - 1) == other) continue; // (taken at the first edge they share)
                        int shared = 1;
                        while (shared < n && Beside(i + shared) == other) shared++;
                        List<int> next = _rings[other];
                        int m = next.Count, from = i, to = (i + shared) % n;
                        if (shared >= n - 1 || shared >= m - 1) continue;
                        int u = next.IndexOf(ring[from]), w = next.IndexOf(ring[to]);
                        if (u < 0 || w < 0 || (w + shared) % m != u) continue; // (two pieces a hair over each other hold one edge the same way round: the map names only one of them)
                        // Round this ring to the start of what they share, round the other to its end, and on; not where they meet anywhere else.
                        var rest = new List<int>(m);
                        for (int k = (u + 1) % m; k != w; k = (k + 1) % m) rest.Add(next[k]);
                        if (rest.Exists(ring.Contains)) continue;
                        for (int k = 0; k < shared; k++)
                        {
                            of.Remove(Way(ring[(from + k) % n], ring[(from + k + 1) % n]));
                            of.Remove(Way(ring[(from + k + 1) % n], ring[(from + k) % n]));
                        }
                        for (int k = -1; k < rest.Count; k++) of[Way(k < 0 ? ring[from] : rest[k], k + 1 < rest.Count ? rest[k + 1] : ring[to])] = r;
                        if (to > from) ring.RemoveRange(from + 1, shared - 1);
                        else
                        {
                            ring.RemoveRange(from + 1, n - from - 1);
                            ring.RemoveRange(0, to);
                        }
                        ring.InsertRange(to > from ? from + 1 : ring.Count, rest);
                        _rings[other] = new List<int>();
                        joined = true;
                        i = (to > from ? from : ring.Count - rest.Count - 1) - 1; // (on from the first of its new edges; those before it another time round)
                    }
            }
            _rings.RemoveAll(ring => ring.Count == 0);
            // One after another: of two next to each other that are one bend between them, one stays.
            var at = new List<List<int>>[_at.Count];
            foreach (List<int> ring in _rings) foreach (int c in ring) (at[c] ??= new()).Add(ring);
            for (int c = 3; c < _used.Count; c++)
            {
                _used[c] = false;
                if (at[c] == null) continue;
                foreach (List<int> ring in at[c])
                    if (ring.IndexOf(c) is >= 0 and int i && Bend(ring[(i + ring.Count - 1) % ring.Count], c, ring[(i + 1) % ring.Count]) != 0) { _used[c] = true; break; }
                if (!_used[c]) foreach (List<int> ring in at[c]) ring.Remove(c);
            }
            _rings.RemoveAll(ring => ring.Count < 3);
        }

        /// <summary>Which way a ring turns at b between a and c: 1 the way round its face is, -1 back into it, 0 straight on (within half the weld). The tip of a thin piece, where it turns back, is a corner however thin.</summary>
        int Bend(int a, int b, int c)
        {
            Vector2 to = _at[b] - _at[a], on = _at[c] - _at[b];
            float turn = Cross(to, on), slack = Vector2.Dot(to, on) < 0f ? 0f : Weld * 0.5f * Vector2.Distance(_at[a], _at[c]);
            return turn > slack ? 1 : turn < -slack ? -1 : 0;
        }

        /// <summary>Its pieces as triangles, with every corner on their edges; null if it is the whole face still.</summary>
        public List<Piece>? Pieces()
        {
            if (_own != int.MaxValue) Fill();
            if (!_cut && _rings is [{ Count: 3 }]) return null; // (with corners set on it, one thinner than the weld has no ring left: it goes)
            var kept = new List<Piece>();
            var ring = new List<(int C, int Bend)>();
            Vector3 W(int c) => new(1f - _uv[c].X - _uv[c].Y, _uv[c].X, _uv[c].Y);
            foreach (List<int> full in _rings)
            {
                ring.Clear();
                float area = 0f, rim = 0f;
                for (int i = 0; i < full.Count; i++)
                {
                    int next = full[(i + 1) % full.Count];
                    ring.Add((full[i], Bend(full[(i + full.Count - 1) % full.Count], full[i], next)));
                    area += Cross(_at[full[i]], _at[next]) * 0.5f;
                    rim += Vector2.Distance(_at[full[i]], _at[next]);
                }
                if (area > rim * 0.5f * Weld) Split(ring, kept, W); // (else it is thinner than the weld)
            }
            return kept;
        }

        /// <summary>
        /// A ring cut into triangles at its corners, the shortest way across first, never across another of its corners: no triangle is
        /// flat, and none is left with a corner on its edge.
        /// </summary>
        void Split(List<(int C, int Bend)> ring, List<Piece> kept, Func<int, Vector3> w)
        {
            var inside = new List<int>(); // (those it doesn't turn outward at: no other can be in the way alone)
            foreach (var (c, bend) in ring) if (bend <= 0) inside.Add(c);
            float Across(int i)
            {
                int n = ring.Count;
                int a = ring[(i + n - 1) % n].C, b = ring[i].C, c = ring[(i + 1) % n].C;
                if (ring[i].Bend <= 0) return float.MaxValue;
                Vector2 pa = _at[a], pb = _at[b], pc = _at[c];
                float slack = Weld * 0.5f * Vector2.Distance(pa, pc);
                foreach (int q in inside)
                {
                    if (q == a || q == b || q == c) continue;
                    Vector2 p = _at[q];
                    if (Cross(pb - pa, p - pa) > 0f && Cross(pc - pb, p - pb) > 0f && Cross(pa - pc, p - pc) >= -slack) return float.MaxValue;
                }
                return Vector2.DistanceSquared(pa, pc);
            }
            var across = new List<float>(ring.Count);
            for (int i = 0; i < ring.Count; i++) across.Add(ring.Count == 3 ? 0f : Across(i));
            while (ring.Count >= 3)
            {
                int n = ring.Count, best = -1;
                for (int i = 0; i < n; i++)
                    if (ring[i].Bend > 0 && (best < 0 || across[i] < across[best])) best = i;
                if (best < 0) best = 0; // (two corners next to each other are one bend between them)
                int pre = (best + n - 1) % n, post = (best + 1) % n;
                kept.Add(new Piece(w(ring[pre].C), w(ring[best].C), w(ring[post].C)));
                if (n == 3) return;
                ring.RemoveAt(best);
                across.RemoveAt(best);
                n--;
                // Only what was beside it can have changed.
                int after = best % n, before = (best + n - 1) % n;
                foreach (int i in new[] { before, after })
                {
                    ring[i] = (ring[i].C, Bend(ring[(i + n - 1) % n].C, ring[i].C, ring[(i + 1) % n].C));
                    if (ring[i].Bend > 0) inside.Remove(ring[i].C);
                    else if (!inside.Contains(ring[i].C)) inside.Add(ring[i].C);
                }
                across[before] = Across(before);
                across[after] = Across(after);
            }
        }
    }

    /// <summary>
    /// The pieces left of the cut faces as triangles that share every corner along their common edges. The cut leaves a corner of
    /// one piece partway along another's edge; drawn so, the two edges are rounded apart and specks of what is behind show between
    /// them. So each edge is given every corner that lies on it, inside one face and across the edge to the face beside it
    /// (the other half of a plate, the side that meets it), which is then in the answer too.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Share(IReadOnlyList<Face> faces, Dictionary<int, List<List<Vector2>>> left, IReadOnlyList<int>? drawn, IReadOnlyList<bool>? flush, Dictionary<int, List<Piece>> cuts)
    {
        static Vector3 End(Face f, int k) => k == 0 ? f.A : k == 1 ? f.B : f.C;
        static ((int, int, int), (int, int, int)) Edge((int, int, int) a, (int, int, int) b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);
        var sheets = new Dictionary<int, Sheet>(left.Count);
        var rims = new Dictionary<((int, int, int), (int, int, int)), List<Vector3>>();
        var taken = new List<int>();
        foreach (var (i, pieces) in left)
        {
            var sheet = new Sheet(faces[i], pieces);
            if (pieces.Count == 0 || sheet.Flat.Line) { cuts[i] = new List<Piece>(); continue; }
            sheets[i] = sheet;
            for (int e = 0; e < 3; e++)
            {
                var edge = Edge(Spot(End(faces[i], e)), Spot(End(faces[i], (e + 1) % 3)));
                rims.TryGetValue(edge, out var on);
                int others = on?.Count ?? 0;
                foreach (var (c, p) in sheet.Rim(e))
                {
                    int near = -1;
                    for (int k = 0; k < others; k++)
                        if (Vector3.Distance(on![k], p) is var d && d <= Crossing && (near < 0 || d < Vector3.Distance(on[near], p))) near = k;
                    if (near >= 0 && !taken.Contains(near) && Moves(Vector3.Distance(on![near], p), sheet.Reach(c))) { sheet.Move(c, on![near]); taken.Add(near); continue; }
                    if (on == null) rims[edge] = on = new List<Vector3>();
                    on.Add(p);
                }
                taken.Clear();
            }
        }
        if (rims.Count > 0)
            for (int i = 0; i < faces.Count; i++)
            {
                if (flush != null && flush[i] || drawn != null && drawn[i] != i || cuts.ContainsKey(i)) continue;
                Face f = faces[i];
                var (a, b, c) = (Spot(f.A), Spot(f.B), Spot(f.C));
                sheets.TryGetValue(i, out Sheet? sheet);
                for (int e = 0; e < 3; e++)
                {
                    if (!rims.TryGetValue(e == 0 ? Edge(a, b) : e == 1 ? Edge(b, c) : Edge(c, a), out var on)) continue;
                    if (sheet == null)
                    {
                        sheet = new Sheet(f, null);
                        if (sheet.Flat.Line) break;
                        sheets[i] = sheet;
                    }
                    foreach (Vector3 p in on) sheet.Add(e, p);
                }
            }
        foreach (var (i, sheet) in sheets)
            if (sheet.Pieces() is { } pieces) cuts[i] = pieces;
    }

    /// <summary>
    /// A convex polygon less a counter-clockwise triangle: the pieces outside each of its edges in turn (what is inside all
    /// three goes). A polygon wholly outside one edge misses the triangle and stays whole (split along the other edges' lines
    /// it would only multiply the triangles; a face cut by a disc's fan came out in hundreds).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Minus(List<Vector2> poly, Vector2 a, Vector2 b, Vector2 c, List<List<Vector2>> into)
    {
        List<Vector2> rest = poly;
        Span<(Vector2 S, Vector2 E)> edges = stackalloc (Vector2, Vector2)[3] { (a, b), (b, c), (c, a) };
        foreach (var (s, e) in edges)
            if (poly.TrueForAll(p => Cross(e - s, p - s) <= 1e-7f)) { into.Add(poly); return; }
        foreach (var (s, e) in edges)
        {
            List<Vector2> outside = Clip(rest, s, e, false);
            if (outside.Count >= 3) into.Add(outside);
            rest = Clip(rest, s, e, true);
            if (rest.Count < 3) return;
        }
    }

    /// <summary>The part of a convex polygon to the left of the line from s to e (or to its right).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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

        public void Clear()
        {
            if (_count > 0) Array.Clear(_keys);
            _count = 0;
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

    static ulong Hash(Key k)
    {
        ulong h = 1469598103934665603UL;
        h = (h ^ (uint)k.Class) * 1099511628211UL;
        h = (h ^ (uint)k.X) * 1099511628211UL;
        h = (h ^ (uint)k.Y) * 1099511628211UL;
        h = (h ^ (uint)k.Z) * 1099511628211UL;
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

    /// <summary>
    /// The axis a facing lies along, within a hair (under 0.8 degrees off; -1 if none), and the facing itself, made that
    /// axis exactly when the face lies flat across it (its corners within a tenth of a millimetre of one plane). A small
    /// face's normal, from its corners in single precision, tilts off by as much as their rounding over its size, and its
    /// plane, so measured, swings by that tilt across the face's whole reach: a fleck lying 7 mm over a floor 100 m out was
    /// found 0.4 mm off it. A big face truly leant a little (a knocked crate's side) keeps its own facing.
    /// </summary>
    static Vector3 Snap(Vector3 n, Face f, out sbyte axis)
    {
        axis = (sbyte)(MathF.Abs(n.X) > 0.9999f ? 0 : MathF.Abs(n.Y) > 0.9999f ? 1 : MathF.Abs(n.Z) > 0.9999f ? 2 : -1);
        if (axis < 0 || MathF.Max(f.A[axis], MathF.Max(f.B[axis], f.C[axis])) - MathF.Min(f.A[axis], MathF.Min(f.B[axis], f.C[axis])) > 1e-4f) return n;
        var s = Vector3.Zero;
        s[axis] = MathF.Sign(n[axis]);
        return s;
    }

    /// <summary>A face's facing as <see cref="Find"/> takes it: its <see cref="Front"/>, snapped to an axis it lies flat across.</summary>
    static Vector3 Facing(Face f) => Snap(Front(f), f, out _);

    /// <summary>How far the plane through <paramref name="at"/> facing <paramref name="facing"/> lies above <paramref name="x"/>, measured along <paramref name="along"/>.</summary>
    static float Height(Vector3 x, Vector3 facing, Vector3 at, Vector3 along) => Vector3.Dot(facing, at - x) / Vector3.Dot(facing, along);

    /// <summary>Whether every corner of <paramref name="f"/> lies more than <paramref name="gap"/> off the other face's plane, all on one side (<paramref name="sign"/>: which of the two is f, as the gap is measured).</summary>
    static bool Clear(Face f, Vector3 facing, Vector3 at, Vector3 along, float gap, float sign)
    {
        float a = sign * Height(f.A, facing, at, along), b = sign * Height(f.B, facing, at, along), c = sign * Height(f.C, facing, at, along);
        return MathF.Min(a, MathF.Min(b, c)) > gap || MathF.Max(a, MathF.Max(b, c)) < -gap;
    }

    /// <summary>
    /// The area two nearly coplanar triangles share, seen along <paramref name="normal"/>, the perimeter round it, and the
    /// least and most that q's plane (facing <paramref name="nq"/>) lies in front of p's (facing <paramref name="np"/>)
    /// across it.
    /// </summary>
    public static (float Area, float Rim, float Low, float High) Shared(Face p, Face q, Vector3 normal, Vector3 np, Vector3 nq)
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
            || MathF.Min(clip[0].Y, MathF.Min(clip[1].Y, clip[2].Y)) >= MathF.Max(poly[0].Y, MathF.Max(poly[1].Y, poly[2].Y))) return (0f, 0f, 0f, 0f);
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
        float area = 0f, rim = 0f, low = float.MaxValue, high = float.MinValue;
        for (int i = 0; i < count; i++)
        {
            area += Cross(poly[i], poly[(i + 1) % count]);
            rim += Vector2.Distance(poly[i], poly[(i + 1) % count]);
            // How far apart the planes lie here: they are flat, so the nearest and farthest are at the overlap's corners.
            Vector3 x = o + u * poly[i].X + v * poly[i].Y;
            float apart = Height(x, nq, q.A, normal) - Height(x, np, p.A, normal);
            low = MathF.Min(low, apart);
            high = MathF.Max(high, apart);
        }
        return count == 0 ? (0f, 0f, 0f, 0f) : (MathF.Abs(area) * 0.5f, rim, low, high);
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
        list.Sort((x, y) => x.Item2 != y.Item2 ? y.Item2.CompareTo(x.Item2) : string.CompareOrdinal(x.Item1, y.Item1)); // ties by name: a seed names the same worst every run
        return list;
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using GalHack.Geometry;

namespace TerrainDigging.Terrain;

/// <summary>
/// Cuts a chunk's terrain surface off exactly at the faces of the structures standing in it
/// (rule 4, the cutting half; <see cref="ChunkNeighborhood"/> draws the cleared cells first).
/// Whatever lies inside a volume is dropped and every triangle crossing a face is split along it,
/// so the ground outside meets the face along their true intersection: no sag, no gap, at any
/// block size and angle. Collision is built from the same triangles, so walking matches the look.
///
/// For each volume in turn, a triangle T that touches it loses T ∩ box, a convex polygon C,
/// and T \ C is split in triangles again (<see cref="Split"/>). The only new points on T's edges are where an edge enters or
/// leaves the box, and those are computed from the edge alone with its ends in a canonical order.
/// The triangle on the other side of that edge (in this chunk or the next) gets the same points,
/// to the bit, so the cut surface has no cracks or T-junctions across seams. A pure function of
/// the triangles and volumes, so a chunk always rebuilds the same.
///
/// One instance per mesher (one per thread): it reuses its buffers.
/// </summary>
public sealed class StructureClipper
{
    readonly List<Vector3> _pos = new(), _nrm = new();
    readonly List<CellMaterial> _mat = new();
    readonly List<Int3> _cube = new();
    List<int> _tri = new(), _cut = new();
    List<int> _work = new(), _next = new(); // one ground triangle's pieces, before and after a volume
    List<byte> _blk = new(), _nextBlk = new();
    readonly Dictionary<(int, int, int), int> _added = new();

    // Per-triangle scratch.
    readonly List<int> _ring = new();
    readonly List<bool> _ringIn = new();
    readonly List<int> _pierce = new();
    readonly List<int> _poly = new();
    readonly List<(int a, int b, int c)> _pieces = new();
    readonly List<int> _split = new(2);
    float[] _best = Array.Empty<float>();
    int[] _apex = Array.Empty<int>();
    readonly List<(int vertex, int ring)> _c = new();
    readonly List<int> _close = new(); // the volumes near one ground triangle
    readonly VolumeGrid _near = new();
    readonly Dictionary<int, List<(StructureVolume Room, Vector3 Facing)>> _rooms = new();
    readonly Dictionary<int, Vector2> _flat = new();
    readonly Dictionary<int, int> _on = new(); // which of the ground triangle's own sides a point lies on (bits: ab, bc, ca)
    Vector3 _from;
    int _drop;
    float _sign;

    public ChunkMesh Clip(ChunkMesh mesh, StructureVolume[] volumes)
    {
        _pos.Clear();
        _nrm.Clear();
        _mat.Clear();
        _cube.Clear();
        _added.Clear();
        _pos.AddRange(mesh.Positions);
        _nrm.AddRange(mesh.Normals);
        _mat.AddRange(mesh.Materials);
        bool cubes = mesh.Cubes != null;
        if (cubes) _cube.AddRange(mesh.Cubes);
        else for (int i = 0; i < mesh.Positions.Length; i++) _cube.Add(default);
        _tri.Clear();
        _tri.AddRange(mesh.Indices);
        _blk.Clear();
        _blk.AddRange(mesh.TriangleBlocks);

        _rooms.Clear();
        _near.Set(mesh.Chunk * ChunkStore.Size, volumes);
        bool changed = false;
        _cut.Clear();
        _nextBlk.Clear();
        for (int t = 0; t < _blk.Count; t++)
        {
            int a = _tri[t * 3], b = _tri[t * 3 + 1], c = _tri[t * 3 + 2];
            _work.Clear();
            _work.Add(a);
            _work.Add(b);
            _work.Add(c);
            bool faced = false;

            // The triangle's pieces less a volume (or split along it, on these of the triangle's own sides alone).
            void Cut(in StructureVolume v, int sides = 0)
            {
                float tol = Tolerance(v);
                if (!Near(_pos[a], _pos[b], _pos[c], v, tol * 4f)) return;
                if (!faced) Face(a, b, c);
                faced = true;
                _next.Clear();
                bool cut = false;
                for (int i = 0; i < _work.Count; i += 3)
                {
                    int p = _work[i], q = _work[i + 1], r = _work[i + 2];
                    if (Near(_pos[p], _pos[q], _pos[r], v, tol * 4f) && (sides == 0 ? ClipTriangle(p, q, r, v, tol) : SplitSides(p, q, r, v, sides, tol))) cut = true;
                    else Keep(p, q, r);
                }
                if (!cut) return;
                changed = true;
                (_work, _next) = (_next, _work);
                Weld(_work, tol);
                Unfold(_work, tol);
            }

            _close.Clear();
            foreach (int i in _near.Round(Vector3.Min(_pos[a], Vector3.Min(_pos[b], _pos[c])), Vector3.Max(_pos[a], Vector3.Max(_pos[b], _pos[c]))))
            {
                float tol = Tolerance(volumes[i]);
                if (!Near(_pos[a], _pos[b], _pos[c], volumes[i], Coplanar.Laid + tol * 4f)) continue;
                _close.Add(i);
                if (!Holds(volumes[i], _pos[a], tol) || !Holds(volumes[i], _pos[b], tol) || !Holds(volumes[i], _pos[c], tol)) continue;
                changed = true; // (one holds all of it: nothing to cut)
                _work.Clear();
                break;
            }
            for (int k = 0; k < _close.Count && _work.Count > 0; k++) Cut(volumes[_close[k]]);
            foreach (int i in _close)
            {
                if (_work.Count == 0) break; // (all of it cut away already: most of what lies under a base)
                foreach (var (room, facing) in Rooms(volumes, i))
                    if (Lies(_pos[a], _pos[b], _pos[c], facing)) Cut(room);
                    else if (Sides(_pos[a], _pos[b], _pos[c], facing) is var sides and not 0) Cut(room, sides);
            }
            _cut.AddRange(_work);
            for (int i = 0; i < _work.Count; i += 3) _nextBlk.Add(_blk[t]);
        }
        (_tri, _cut) = (_cut, _tri);
        (_blk, _nextBlk) = (_nextBlk, _blk);
        if (!changed) return mesh;
        return Compact(mesh.Chunk, cubes);
    }

    /// <summary>
    /// The room over each open face of a volume, as thick as a face laid on another may lie off it: the ground left
    /// lying in it, facing as the face does (ground rising through a floor's top at a slope, cut at the face, runs on a hair
    /// over it), would fight the face, so it is cut out of it as out of a volume (<see cref="Lies"/>). A face another volume
    /// covers is none (the ground only meets a structure's outside).
    /// </summary>
    List<(StructureVolume Room, Vector3 Facing)> Rooms(StructureVolume[] volumes, int i)
    {
        if (_rooms.TryGetValue(i, out var rooms)) return rooms;
        _rooms[i] = rooms = new();
        StructureVolume v = volumes[i];
        float tol = Tolerance(v);
        for (int k = 0; k < 6; k++)
        {
            Vector3 n = (k >> 1) switch { 0 => v.AxisX, 1 => v.AxisY, _ => v.AxisZ } * ((k & 1) == 0 ? 1f : -1f), past = v.Center + n * (v.Half[k >> 1] + tol * 2f);
            bool open = true;
            foreach (int x in _near.Round(past, past)) open &= !volumes[x].Contains(past);
            if (open) rooms.Add((v.Over(k, Coplanar.Laid, tol), n));
        }
        return rooms;
    }

    /// <summary>
    /// The volumes cutting one chunk, by the cells they stand in or come within <see cref="VolumeGrid.Reach"/> of: a big base
    /// lays hundreds in a chunk of its ground, and each triangle and face there meets a handful.
    /// </summary>
    sealed class VolumeGrid
    {
        const int Pad = ChunkStore.VolumeReach + 2, N = ChunkStore.Size + 2 * Pad;
        readonly int[] _head = new int[N * N * N]; // the last of each cell's entries, and each entry's before it (-1: none)
        readonly List<(int Volume, int Before)> _entries = new();
        readonly List<int> _found = new();
        int[] _asked = Array.Empty<int>(); // the last question each volume answered, so it answers once
        int _question;
        Int3 _lo;

        /// <summary>How near a box a volume is found (m): more than any margin it is asked with.</summary>
        const float Reach = 0.1f;

        public void Set(Int3 corner, StructureVolume[] volumes)
        {
            _lo = corner - Int3.One * Pad;
            Array.Fill(_head, -1);
            _entries.Clear();
            if (_asked.Length < volumes.Length) _asked = new int[volumes.Length * 2];
            for (int i = 0; i < volumes.Length; i++)
            {
                Int3 lo = At(Int3.Floor(volumes[i].Min - new Vector3(Reach))), hi = At(Int3.Floor(volumes[i].Max + new Vector3(Reach)));
                for (int y = lo.Y; y <= hi.Y; y++)
                    for (int z = lo.Z; z <= hi.Z; z++)
                        for (int x = lo.X; x <= hi.X; x++)
                        {
                            ref int head = ref _head[x + N * (z + N * y)];
                            _entries.Add((i, head));
                            head = _entries.Count - 1;
                        }
            }
        }

        /// <summary>A cell's place in the grid: beyond it, its edge's.</summary>
        Int3 At(Int3 cell) => new(Math.Clamp(cell.X - _lo.X, 0, N - 1), Math.Clamp(cell.Y - _lo.Y, 0, N - 1), Math.Clamp(cell.Z - _lo.Z, 0, N - 1));

        /// <summary>The volumes that may come near a box, in their own order (the next call's answer goes in the same list).</summary>
        public List<int> Round(Vector3 min, Vector3 max)
        {
            _found.Clear();
            _question++;
            Int3 lo = At(Int3.Floor(min)), hi = At(Int3.Floor(max));
            for (int y = lo.Y; y <= hi.Y; y++)
                for (int z = lo.Z; z <= hi.Z; z++)
                    for (int x = lo.X; x <= hi.X; x++)
                        for (int e = _head[x + N * (z + N * y)]; e >= 0; e = _entries[e].Before)
                        {
                            int volume = _entries[e].Volume;
                            if (_asked[volume] == _question) continue;
                            _asked[volume] = _question;
                            _found.Add(volume);
                        }
            _found.Sort();
            return _found;
        }
    }

    /// <summary>Whether a ground triangle lies along a face: it faces as it does, to 2.6 degrees (<see cref="Coplanar.CutFacing"/>; Godot's winding is clockwise from in front).</summary>
    static bool Lies(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        return Vector3.Dot(n, facing) <= -Coplanar.CutFacing * n.Length();
    }

    /// <summary>
    /// The sides of a ground triangle that run along a face (bits: ab, bc, ca). One that does not lie along it keeps its ground,
    /// but the triangle over such a side may lie along it and be cut, and the two must still meet point for point: the side is
    /// split where the cut meets it. Read from the side alone, so both agree, and every side of a triangle that lies along the
    /// face does: it climbs off it by 0.0447 of its length at the most, and the rounding.
    /// </summary>
    static int Sides(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
    {
        bool Along(Vector3 d) => MathF.Abs(Vector3.Dot(d, facing)) <= 0.046f * d.Length();
        return (Along(b - a) ? 1 : 0) | (Along(c - b) ? 2 : 0) | (Along(a - c) ? 4 : 0);
    }

    /// <summary>Splits a piece where its sides that lie on these of the ground triangle's own meet a volume, and keeps all of it. False when none does.</summary>
    bool SplitSides(int ia, int ib, int ic, StructureVolume v, int sides, float tol)
    {
        _ring.Clear();
        _ringIn.Clear();
        if (!(Side(ia, ib) | Side(ib, ic) | Side(ic, ia))) return false;
        foreach (int r in _ring) Flatten(r);
        _pieces.Clear();
        Split(_ring);
        foreach ((int p, int q, int r) in _pieces) Keep(p, q, r);
        return true;

        bool Side(int from, int to)
        {
            AddCorner(from, false);
            return (_on.GetValueOrDefault(from) & _on.GetValueOrDefault(to) & sides) != 0 && AddSplits(from, to, v, tol);
        }
    }

    /// <summary>
    /// How close two points must be to count as one (m): a tenth of a millimetre, or a couple of
    /// float steps at the volume's distance from the origin (a streamed planet is kilometres wide).
    /// One number per volume, so both sides of a seam decide alike.
    /// </summary>
    static float Tolerance(in StructureVolume v)
    {
        float mag = MathF.Max(MathF.Abs(v.Center.X), MathF.Max(MathF.Abs(v.Center.Y), MathF.Abs(v.Center.Z))) + v.Half.Length();
        return MathF.Max(1e-4f, mag * 2.5e-7f);
    }

    static bool Near(Vector3 a, Vector3 b, Vector3 c, in StructureVolume v, float margin) =>
        v.BoundsOverlap(Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)), margin);

    static bool Holds(in StructureVolume v, Vector3 p, float tol) => InsideTol(v.Local(p), v.Half, tol);

    static bool InsideTol(Vector3 l, Vector3 h, float tol) =>
        MathF.Abs(l.X) <= h.X + tol && MathF.Abs(l.Y) <= h.Y + tol && MathF.Abs(l.Z) <= h.Z + tol;

    /// <summary>
    /// Replaces one triangle with what of it lies outside the volume. Returns false when the
    /// volume doesn't touch it (the caller keeps it as it is).
    /// </summary>
    bool ClipTriangle(int ia, int ib, int ic, in StructureVolume v, float tol)
    {
        Vector3 la = v.Local(_pos[ia]), lb = v.Local(_pos[ib]), lc = v.Local(_pos[ic]);
        bool inA = InsideTol(la, v.Half, tol), inB = InsideTol(lb, v.Half, tol), inC = InsideTol(lc, v.Half, tol);
        if (inA && inB && inC) return true; // all of it is inside: dropped

        // The ring: T's corners with the points where its edges enter or leave the box.
        _ring.Clear();
        _ringIn.Clear();
        bool splits = false;
        AddCorner(ia, inA);
        splits |= AddSplits(ia, ib, v, tol);
        AddCorner(ib, inB);
        splits |= AddSplits(ib, ic, v, tol);
        AddCorner(ic, inC);
        splits |= AddSplits(ic, ia, v, tol);

        // Where the box's own edges pass through T's interior.
        _pierce.Clear();
        AddPierces(ia, ib, ic, v, tol);

        if (!splits && !inA && !inB && !inC && _pierce.Count == 0) return false;

        foreach (int r in _ring) Flatten(r);
        foreach (int p in _pierce) Flatten(p);

        // C = T ∩ box, a convex polygon: the ring's points in the box, in the ring's own order, with the pierce points between them.
        Order();
        _pieces.Clear();
        if (_c.Count < 3)
        {
            // The box only grazes T (a point or along an edge): keep all of it, split where its
            // edges were split so it still meets its neighbours point for point.
            if (!splits) return false;
            Split(_ring);
        }
        else if (AllIn()) return true; // T lies in the box to within the tolerance: dropped
        else if (AnyIn()) Loops();
        else Holed(); // the box pokes through T's middle without touching its edges: T with a hole

        foreach ((int a, int b, int c) in _pieces) Keep(a, b, c);
        return true;
    }

    void Keep(int a, int b, int c)
    {
        _next.Add(a);
        _next.Add(b);
        _next.Add(c);
    }

    /// <summary>The plane a ground triangle's pieces are cut in, all of them: the triangle's own, turned so it runs anticlockwise.</summary>
    void Face(int ia, int ib, int ic)
    {
        _from = _pos[ia];
        Vector3 n = Vector3.Cross(_pos[ib] - _from, _pos[ic] - _from), an = Vector3.Abs(n);
        _drop = an.X >= an.Y && an.X >= an.Z ? 0 : an.Y >= an.Z ? 1 : 2;
        _sign = (_drop == 0 ? n.X : _drop == 1 ? n.Y : n.Z) >= 0f ? 1f : -1f;
        _flat.Clear();
        Flatten(ia);
        Flatten(ib);
        Flatten(ic);
        _on.Clear();
        _on[ia] = 1 | 4;
        _on[ib] = 1 | 2;
        _on[ic] = 2 | 4;
    }

    /// <summary>
    /// Points of the pieces that count as one become one: where two blocks' cuts meet the same spot, each rounds its own point
    /// there, and the needle between them can lie over the ground triangle next to this one. Only a point inside the ground
    /// triangle moves (one on its sides is its neighbour's too, and is the neighbour's to the bit).
    /// </summary>
    void Weld(List<int> tris, float tol)
    {
        for (int i = 0; i < tris.Count; i++)
        {
            int v = tris[i];
            if (_on.GetValueOrDefault(v) != 0) continue;
            for (int k = 0; k < tris.Count; k++)
            {
                int u = tris[k];
                if (u == v || _on.GetValueOrDefault(u) == 0 && u > v || Vector3.DistanceSquared(_pos[u], _pos[v]) > tol * tol) continue;
                for (int j = 0; j < tris.Count; j++) if (tris[j] == v) tris[j] = u;
                break;
            }
        }
        for (int i = tris.Count - 3; i >= 0; i -= 3)
            if (tris[i] == tris[i + 1] || tris[i + 1] == tris[i + 2] || tris[i + 2] == tris[i]) tris.RemoveRange(i, 3);
    }

    /// <summary>
    /// Keeps the pieces of one ground triangle from folding. The cut's points are rounded to the world's floats (half a
    /// millimetre, kilometres out), so a piece thinner than that can come out turned over, lying on the pieces beside it, and
    /// the next volume would cut it as if it faced its own way. A piece that thin shares a side with the piece under
    /// it: the two are split along their other diagonal, the same ground in two thicker pieces with the same sides round them.
    /// (Each side is tried: where two cuts land a hair apart, a folded piece's two long sides are as long as each other.)
    /// </summary>
    void Unfold(List<int> tris, float tol)
    {
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < tris.Count; i += 3)
                for (int side = 0; side < 3 && Height(tris[i], tris[i + 1], tris[i + 2]) <= tol; side++) again |= Flip(tris, i, side);
        }
    }

    /// <summary>A piece and the one across one of its sides split along their other diagonal, where that leaves the thinner of the two thicker (so flips end). False when it doesn't.</summary>
    bool Flip(List<int> tris, int i, int side)
    {
        int a = tris[i + side], b = tris[i + (side + 1) % 3], c = tris[i + (side + 2) % 3];
        for (int e = 0; e < tris.Count; e++)
        {
            int j = e - e % 3, d = tris[j + (e + 2) % 3];
            if (tris[e] != b || tris[j + (e + 1) % 3] != a) continue;
            if (d == c || MathF.Min(Height(a, d, c), Height(d, b, c)) <= MathF.Min(Height(a, b, c), Height(b, a, d)) + 1e-6f) return false; // (a hair more than rounding, or the same flips go round and round)
            (tris[i], tris[i + 1], tris[i + 2]) = (a, d, c);
            (tris[j], tris[j + 1], tris[j + 2]) = (d, b, c);
            return true;
        }
        return false;
    }

    /// <summary>A piece's height over its longest side, negative when it is folded over it.</summary>
    float Height(int a, int b, int c)
    {
        Vector2 p = _flat[a], q = _flat[b], r = _flat[c];
        float longest = MathF.Max(Vector2.DistanceSquared(p, q), MathF.Max(Vector2.DistanceSquared(q, r), Vector2.DistanceSquared(r, p)));
        return Cross(q - p, r - p) / MathF.Sqrt(MathF.Max(longest, 1e-20f));
    }

    bool AllIn()
    {
        foreach (bool b in _ringIn) if (!b) return false;
        return true;
    }

    bool AnyIn()
    {
        foreach (bool b in _ringIn) if (b) return true;
        return false;
    }

    void AddCorner(int vertex, bool inside)
    {
        _ring.Add(vertex);
        _ringIn.Add(inside);
    }

    /// <summary>
    /// Adds the points where edge (from → to) enters and leaves the box, in order from "from".
    /// Computed from the edge alone, its ends in a canonical order, so both triangles that share
    /// the edge get the very same points.
    /// </summary>
    bool AddSplits(int from, int to, in StructureVolume v, float tol)
    {
        bool forward = Less(_pos[from], _pos[to]);
        int p = forward ? from : to, q = forward ? to : from;
        Vector3 pp = _pos[p], pq = _pos[q];
        Vector3 lp = v.Local(pp), lq = v.Local(pq);
        float t0 = 0f, t1 = 1f;
        for (int k = 0; k < 3; k++)
        {
            float a = k == 0 ? lp.X : k == 1 ? lp.Y : lp.Z;
            float b = k == 0 ? lq.X : k == 1 ? lq.Y : lq.Z;
            float h = k == 0 ? v.Half.X : k == 1 ? v.Half.Y : v.Half.Z;
            float d = b - a;
            if (d == 0f)
            {
                if (a < -h || a > h) return false;
                continue;
            }
            float e0 = (-h - a) / d, e1 = (h - a) / d;
            if (e0 > e1) (e0, e1) = (e1, e0);
            if (e0 > t0) t0 = e0;
            if (e1 < t1) t1 = e1;
            if (t0 > t1) return false;
        }
        float length = Vector3.Distance(pp, pq);
        _split.Clear();
        if ((t1 - t0) * length <= tol)
        {
            // The edge touches the box at one point: one of the box's own edges runs through it.
            // That point is a corner of T ∩ box (or of nothing, if T only grazes the box there).
            float tm = (t0 + t1) * 0.5f;
            if (tm * length > tol && (1f - tm) * length > tol) _split.Add(EdgePoint(p, q, tm));
        }
        else
        {
            if (t0 * length > tol) _split.Add(EdgePoint(p, q, t0));
            if ((1f - t1) * length > tol) _split.Add(EdgePoint(p, q, t1));
        }
        if (_split.Count == 0) return false;
        if (!forward) _split.Reverse();
        foreach (int s in _split)
        {
            _on[s] = _on.GetValueOrDefault(s) | _on.GetValueOrDefault(p) & _on.GetValueOrDefault(q);
            _ring.Add(s);
            _ringIn.Add(true);
        }
        return true;
    }

    /// <summary>A point on an edge, its ends in canonical order. New points are shared by exact position.</summary>
    int EdgePoint(int p, int q, float t)
    {
        Vector3 pos = _pos[p] + (_pos[q] - _pos[p]) * t;
        Vector3 nrm = Vector3.Lerp(_nrm[p], _nrm[q], t);
        nrm = nrm.LengthSquared() > 1e-12f ? Vector3.Normalize(nrm) : _nrm[p];
        int near = t <= 0.5f ? p : q;
        return AddVertex(pos, nrm, _mat[near], _cube[near]);
    }

    int AddVertex(Vector3 pos, Vector3 nrm, CellMaterial mat, Int3 cube)
    {
        var key = (BitConverter.SingleToInt32Bits(pos.X), BitConverter.SingleToInt32Bits(pos.Y), BitConverter.SingleToInt32Bits(pos.Z));
        if (_added.TryGetValue(key, out int existing)) return existing;
        int index = _pos.Count;
        _pos.Add(pos);
        _nrm.Add(nrm);
        _mat.Add(mat);
        _cube.Add(cube);
        _added[key] = index;
        return index;
    }

    /// <summary>The points where the box's twelve edges pass through T's interior (not those a point of T's own ring stands for).</summary>
    void AddPierces(int ia, int ib, int ic, in StructureVolume v, float tol)
    {
        Vector3 a = _pos[ia], b = _pos[ib], c = _pos[ic];
        Vector3 e1 = b - a, e2 = c - a;
        Vector3 hx = v.AxisX * v.Half.X, hy = v.AxisY * v.Half.Y, hz = v.AxisZ * v.Half.Z;
        for (int axis = 0; axis < 3; axis++)
        {
            Vector3 along = axis == 0 ? hx : axis == 1 ? hy : hz;
            Vector3 u = axis == 0 ? hy : axis == 1 ? hz : hx, w = axis == 0 ? hz : axis == 1 ? hx : hy;
            for (int s = 0; s < 4; s++)
            {
                Vector3 mid = v.Center + ((s & 1) == 0 ? -u : u) + ((s & 2) == 0 ? -w : w);
                Vector3 from = mid - along, dir = along * 2f;
                // Möller–Trumbore, with the segment's own parameter kept to [0, 1].
                Vector3 pv = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, pv);
                if (MathF.Abs(det) < 1e-12f) continue; // the box edge runs along T's plane
                float inv = 1f / det;
                Vector3 tv = from - a;
                float bu = Vector3.Dot(tv, pv) * inv;
                if (bu < 0f || bu > 1f) continue;
                Vector3 qv = Vector3.Cross(tv, e1);
                float bv = Vector3.Dot(dir, qv) * inv;
                if (bv < 0f || bu + bv > 1f) continue;
                float st = Vector3.Dot(e2, qv) * inv;
                if (st < 0f || st > 1f) continue;
                Vector3 x = from + dir * st;
                if (Stands(x, tol * 2f)) continue; // on T's edge: the edge's own split point (or a corner) stands for it
                // Beside an edge that misses the box by a hair, no point of the edge's stands for it, and without it the cut would lose
                // its corner (ground lying along a face: all of it). It is kept, its width off the edge, so the piece between is one.
                x = Off(Off(Off(x, a, b, c, tol), b, c, a, tol), c, a, b, tol);
                float bw = 1f - bu - bv;
                Vector3 nrm = _nrm[ia] * bw + _nrm[ib] * bu + _nrm[ic] * bv;
                nrm = nrm.LengthSquared() > 1e-12f ? Vector3.Normalize(nrm) : _nrm[ia];
                int near = bw >= bu && bw >= bv ? ia : bu >= bv ? ib : ic;
                int index = AddVertex(x, nrm, _mat[near], _cube[near]);
                if (!_pierce.Contains(index)) _pierce.Add(index);
            }
        }
    }

    /// <summary>Whether a point of T's ring that is in the box lies this near.</summary>
    bool Stands(Vector3 x, float near)
    {
        for (int i = 0; i < _ring.Count; i++)
            if (_ringIn[i] && Vector3.DistanceSquared(_pos[_ring[i]], x) <= near * near) return true;
        return false;
    }

    /// <summary>A point of a triangle moved in from one of its sides (p to q, r across from it) until it is this far off it.</summary>
    static Vector3 Off(Vector3 x, Vector3 p, Vector3 q, Vector3 r, float far)
    {
        Vector3 along = Vector3.Normalize(q - p), up = r - p - along * Vector3.Dot(r - p, along);
        float height = up.Length();
        if (height <= far * 3f) return x; // (too thin to have room)
        up /= height;
        return x + up * MathF.Max(0f, far - Vector3.Dot(x - p, up));
    }

    void Flatten(int vertex)
    {
        if (_flat.ContainsKey(vertex)) return;
        Vector3 d = _pos[vertex] - _from;
        _flat[vertex] = _drop == 0 ? new Vector2(d.Y * _sign, d.Z) : _drop == 1 ? new Vector2(d.Z * _sign, d.X) : new Vector2(d.X * _sign, d.Y);
    }

    /// <summary>
    /// C's corners, anticlockwise, into _c. Those on T's boundary stand in the ring's own order: T is convex, so C meets them in
    /// that order however thin it is. (Sorted by angle round its middle, a C a hair thin came out crossing itself, its middle
    /// being in line with its corners: the cut failed, and the ground kept whole there was left folded.) The pierce points stand
    /// where the ring leaves C, each in the gap it lies farthest out of, in the order they are met turning about the gap's start.
    /// With none on T's boundary (a hole), they are sorted by angle round their middle.
    /// </summary>
    void Order()
    {
        _c.Clear();
        for (int i = 0; i < _ring.Count; i++)
            if (_ringIn[i]) _c.Add((_ring[i], i));
        if (_c.Count == 0)
        {
            Vector2 g = Vector2.Zero;
            foreach (int p in _pierce) g += _flat[p] / _pierce.Count;
            foreach (int p in _pierce) _c.Add((p, -1));
            _c.Sort((x, y) => Angle(_flat[x.vertex] - g).CompareTo(Angle(_flat[y.vertex] - g)));
            return;
        }
        int corners = _c.Count;
        foreach (int p in _pierce)
        {
            Vector2 x = _flat[p];
            int gap = -1;
            float most = float.MinValue;
            for (int k = 0; k < _c.Count; k++)
            {
                if (_c[k].ring < 0 || _ringIn[(_c[k].ring + 1) % _ring.Count]) continue;
                int e = k + 1;
                while (_c[e % _c.Count].ring < 0) e++;
                Vector2 s = _flat[_c[k].vertex], along = _flat[_c[e % _c.Count].vertex] - s;
                float right = corners == 1 ? 0f : -Cross(along, x - s) / MathF.Max(along.Length(), 1e-12f);
                if (right > most) (most, gap) = (right, k);
            }
            if (gap < 0) continue; // the ring never leaves C: T lies in the box
            Vector2 from = _flat[_c[gap].vertex];
            int at = gap + 1;
            while (at < _c.Count && _c[at].ring < 0 && Cross(_flat[_c[at].vertex] - from, x - from) > 0f) at++;
            _c.Insert(at, (p, -1));
        }
    }

    static float Angle(Vector2 d) => MathF.Atan2(d.Y, d.X);

    /// <summary>
    /// T \ C where C touches T's edges: for every run of T's boundary outside C, from where it
    /// leaves C to where it meets it again, back along C's boundary to the start. Each such loop
    /// is a simple polygon, split in triangles.
    /// </summary>
    void Loops()
    {
        int n = _ring.Count;
        for (int k = 0; k < _c.Count; k++)
        {
            int i = _c[k].ring;
            if (i < 0 || _ringIn[(i + 1) % n]) continue;
            _poly.Clear();
            _poly.Add(_ring[i]);
            int j = (i + 1) % n;
            for (; !_ringIn[j]; j = (j + 1) % n) _poly.Add(_ring[j]);
            _poly.Add(_ring[j]);
            int last = k;
            while (last + 1 < _c.Count && _c[last + 1].ring < 0) last++;
            for (; last > k; last--) _poly.Add(_c[last].vertex);
            Split(_poly);
        }
    }

    /// <summary>T with C as a hole: a bridge from a corner of T to a corner of C it can see, then split in triangles.</summary>
    void Holed()
    {
        int m = _c.Count;
        Vector2 corner = _flat[_ring[0]];
        int best = 0;
        float bestD = float.MaxValue;
        for (int k = 0; k < m; k++)
        {
            Vector2 p = _flat[_c[k].vertex], next = _flat[_c[(k + 1) % m].vertex], prev = _flat[_c[(k - 1 + m) % m].vertex];
            // Visible from the corner if the corner is outside one of the two C edges at this point.
            bool visible = Cross(next - p, corner - p) < 0f || Cross(p - prev, corner - prev) < 0f;
            float d = Vector2.DistanceSquared(p, corner);
            if (visible && d < bestD)
            {
                bestD = d;
                best = k;
            }
        }
        _poly.Clear();
        _poly.AddRange(_ring);
        _poly.Add(_ring[0]);
        for (int s = 0; s <= m; s++) _poly.Add(_c[((best - s) % m + m) % m].vertex);
        Split(_poly);
    }

    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>
    /// A small anticlockwise polygon (it may touch itself at a bridge) in triangles, appended to _pieces: of every way to split
    /// it, the one whose thinnest triangle is thickest. Every corner of it is a corner of them, in line with its neighbours or
    /// not: one left out (ears clipped in turn did, where the last few lay in line) is a crack against the triangle next to it.
    /// </summary>
    void Split(List<int> polygon)
    {
        int n = polygon.Count;
        if (_best.Length < n * n) (_best, _apex) = (new float[n * n], new int[n * n]);
        for (int i = 0; i + 1 < n; i++) _best[i * n + i + 1] = float.MaxValue;
        for (int span = 2; span < n; span++)
            for (int i = 0; i + span < n; i++)
            {
                int j = i + span;
                float most = float.MinValue;
                for (int k = i + 1; k < j; k++)
                {
                    float least = MathF.Min(_best[i * n + k], _best[k * n + j]);
                    if (least <= most) continue;
                    least = MathF.Min(least, Height(polygon[i], polygon[k], polygon[j]));
                    if (least > most) (most, _apex[i * n + j]) = (least, k);
                }
                _best[i * n + j] = most;
            }
        Take(0, n - 1);

        void Take(int i, int j)
        {
            if (j - i < 2) return;
            int k = _apex[i * n + j], a = polygon[i], b = polygon[k], c = polygon[j];
            if (a != b && b != c && c != a) _pieces.Add((a, b, c));
            Take(i, k);
            Take(k, j);
        }
    }

    static bool Less(Vector3 a, Vector3 b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;

    /// <summary>The cut mesh, keeping only vertices a triangle still uses.</summary>
    ChunkMesh Compact(Int3 chunk, bool cubes)
    {
        var remap = new int[_pos.Count];
        Array.Fill(remap, -1);
        int used = 0;
        foreach (int i in _tri)
            if (remap[i] < 0) remap[i] = used++;
        var positions = new Vector3[used];
        var normals = new Vector3[used];
        var materials = new CellMaterial[used];
        var cubeArray = cubes ? new Int3[used] : null;
        for (int i = 0; i < _pos.Count; i++)
        {
            int r = remap[i];
            if (r < 0) continue;
            positions[r] = _pos[i];
            normals[r] = _nrm[i];
            materials[r] = _mat[i];
            if (cubes) cubeArray[r] = _cube[i];
        }
        var indices = new int[_tri.Count];
        for (int i = 0; i < indices.Length; i++) indices[i] = remap[_tri[i]];
        return new ChunkMesh(chunk, positions, normals, materials, indices, _blk.ToArray(), cubeArray);
    }
}

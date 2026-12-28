using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using Slice.Surface;
using TerrainDigging.Terrain;
using N = System.Numerics;
using Cell = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// The ground of a stretch of a world as it is drawn and as it is solid there: the faces its chunks' meshes and their collision are made of, made afresh from its cells by the streamer's own
/// mesher, whether or not anybody is near. (<c>Grounds.Solid</c>, <c>Density</c> and <c>Top</c> read what a standing base's blocks cleared as open air: not what is drawn there.)
/// </summary>
sealed class GroundFaces
{
    readonly Dictionary<(int, int), List<(N.Vector3 A, N.Vector3 B, N.Vector3 C)>> _by = new();
    readonly Ground _ground;
    readonly ChunkStore _store;

    /// <summary><paramref name="undug"/>: as the world made it, before anything was dug or stood in it.</summary>
    public GroundFaces(SurfaceZone zone, Vector3 lo, Vector3 hi, bool undug = false)
    {
        _ground = zone.Planet.Terrain;
        _store = undug ? new ChunkStore(_ground.Store.Base) : _ground.Store;
        var mesher = new SurfaceNetsMesher();
        Cell a = ChunkStore.ChunkOf(Cell.Floor(lo.ToNumerics())), b = ChunkStore.ChunkOf(Cell.Floor(hi.ToNumerics()));
        for (int x = a.X; x <= b.X; x++)
            for (int y = a.Y; y <= b.Y; y++)
                for (int z = a.Z; z <= b.Z; z++)
                {
                    Cell at = new(x, y, z), kept = _ground.CanonicalChunk(at);
                    ChunkMesh mesh = mesher.Build(_store.CaptureNeighborhood(kept));
                    var off = new N.Vector3(at.X - kept.X, 0f, at.Z - kept.Z) * ChunkStore.Size;
                    for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
                    {
                        var f = (A: mesh.Positions[mesh.Indices[i]] + off, B: mesh.Positions[mesh.Indices[i + 1]] + off, C: mesh.Positions[mesh.Indices[i + 2]] + off);
                        N.Vector3 min = N.Vector3.Min(f.A, N.Vector3.Min(f.B, f.C)), max = N.Vector3.Max(f.A, N.Vector3.Max(f.B, f.C));
                        for (int cx = Mathf.FloorToInt(min.X); cx <= Mathf.FloorToInt(max.X); cx++)
                            for (int cz = Mathf.FloorToInt(min.Z); cz <= Mathf.FloorToInt(max.Z); cz++)
                            {
                                if (!_by.TryGetValue((cx, cz), out var list)) _by[(cx, cz)] = list = new();
                                list.Add(f);
                            }
                    }
                }
    }

    /// <summary>The heights the ground has a face at on a point of the map, lowest first.</summary>
    public List<float> At(float x, float z)
    {
        var heights = new List<float>();
        if (!_by.TryGetValue((Mathf.FloorToInt(x), Mathf.FloorToInt(z)), out var faces)) return heights;
        foreach (var (A, B, C) in faces)
        {
            float d = (B.Z - C.Z) * (A.X - C.X) + (C.X - B.X) * (A.Z - C.Z);
            if (MathF.Abs(d) < 1e-9f) continue;
            float a = ((B.Z - C.Z) * (x - C.X) + (C.X - B.X) * (z - C.Z)) / d, b = ((C.Z - A.Z) * (x - C.X) + (A.X - C.X) * (z - C.Z)) / d;
            if (a < 0f || b < 0f || a + b > 1f) continue;
            heights.Add(a * A.Y + b * B.Y + (1f - a - b) * C.Y);
        }
        heights.Sort();
        for (int i = heights.Count - 1; i > 0; i--) if (heights[i] - heights[i - 1] < 0.005f) heights.RemoveAt(i); // (two faces meet on the point)
        return heights;
    }

    /// <summary>How far a point is over the ground's face under it, m (infinite with none), a roof over it or not; how deep in the ground it is, less than nothing, where the nearest face over it is ground and not a roof.</summary>
    public float Over(Vector3 p)
    {
        float under = float.NegativeInfinity, over = float.PositiveInfinity;
        bool ground = false; // the nearest face over it looks up: it is in the ground
        if (_by.TryGetValue((Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z)), out var faces))
            foreach (var (A, B, C) in faces)
            {
                float d = (B.Z - C.Z) * (A.X - C.X) + (C.X - B.X) * (A.Z - C.Z); // (over nothing: it looks up, as its corners go clockwise seen from the open)
                if (MathF.Abs(d) < 1e-9f) continue;
                float a = ((B.Z - C.Z) * (p.X - C.X) + (C.X - B.X) * (p.Z - C.Z)) / d, b = ((C.Z - A.Z) * (p.X - C.X) + (A.X - C.X) * (p.Z - C.Z)) / d;
                if (a < 0f || b < 0f || a + b > 1f) continue;
                float h = a * A.Y + b * B.Y + (1f - a - b) * C.Y;
                if (h <= p.Y) under = MathF.Max(under, h);
                else if (h < over) (over, ground) = (h, d > 0f);
            }
        return ground ? p.Y - over : p.Y - under;
    }

    /// <summary>How deep the ground reaches into a craft that stands somewhere, m: the peak of it that is furthest over the underside of the column it is in, wherever in that it lies; how far under all of them, under 0.</summary>
    public float Into(GalHack.Structures.Structure s, Transform3D at)
    {
        var (min, max) = s.Bounds();
        int wide = max.X - min.X + 1, deep = max.Z - min.Z + 1;
        int[] floor = s.Undersides();
        float cell = s.Grid.CellSize, most = float.NegativeInfinity;
        Transform3D own = at.AffineInverse();
        foreach (N.Vector3 peak in _by.Values.SelectMany(l => l).SelectMany(f => new[] { f.A, f.B, f.C }).Distinct())
        {
            Vector3 p = own * peak.ToGodot();
            int x = Mathf.RoundToInt(p.X / cell) - min.X, z = Mathf.RoundToInt(p.Z / cell) - min.Z;
            if (x < 0 || z < 0 || x >= wide || z >= deep || floor[x + z * wide] is int.MaxValue) continue;
            most = MathF.Max(most, p.Y - (floor[x + z * wide] - 0.5f) * cell);
        }
        return most;
    }

    /// <summary>Whether the ground has a face between two points a few metres apart.</summary>
    public bool Meets(Vector3 from, Vector3 to)
    {
        N.Vector3 o = from.ToNumerics(), way = to.ToNumerics() - o;
        for (int cx = Mathf.FloorToInt(MathF.Min(from.X, to.X)); cx <= Mathf.FloorToInt(MathF.Max(from.X, to.X)); cx++)
            for (int cz = Mathf.FloorToInt(MathF.Min(from.Z, to.Z)); cz <= Mathf.FloorToInt(MathF.Max(from.Z, to.Z)); cz++)
            {
                if (!_by.TryGetValue((cx, cz), out var faces)) continue;
                foreach (var (A, B, C) in faces)
                {
                    N.Vector3 u = B - A, v = C - A, p = N.Vector3.Cross(way, v), t = o - A, q = N.Vector3.Cross(t, u);
                    float d = N.Vector3.Dot(u, p);
                    if (MathF.Abs(d) < 1e-9f) continue;
                    float a = N.Vector3.Dot(t, p) / d, b = N.Vector3.Dot(way, q) / d, at = N.Vector3.Dot(v, q) / d;
                    if (a >= 0f && b >= 0f && a + b <= 1f && at is >= 0f and <= 1f) return true;
                }
            }
        return false;
    }

    /// <summary>
    /// The ground's density at a point as its mesh and its collision are made from it: a cell a standing block cleared counts as the ground it was unless dug ground lies open beside it
    /// (ChunkNeighborhood.ShowCleared).
    /// </summary>
    public float Density(Vector3 p)
    {
        float At(int x, int y, int z)
        {
            Cell c = _ground.Canonical(new Cell(x, y, z));
            if (!_store.IsRemoved(c)) return _store.DensityAt(c);
            bool Open(int dx, int dy, int dz)
            {
                Cell n = _ground.Canonical(new Cell(x + dx, y + dy, z + dz));
                return _store.IsRemoved(n) && !_store.IsCovered(n);
            }
            if (!_store.IsCovered(c) || Open(1, 0, 0) || Open(-1, 0, 0) || Open(0, 1, 0) || Open(0, -1, 0) || Open(0, 0, 1) || Open(0, 0, -1)) return -ChunkStore.DensityLimit;
            return _store.Base.Get(ChunkStore.ChunkOf(c)).DensityAt(ChunkStore.LocalIndex(c));
        }
        if (_store.IsRemoved(_ground.Canonical(Cell.Floor(p.ToNumerics())))) return -ChunkStore.DensityLimit; // (cleared: whatever is drawn round it is cut off at what stands there)
        float qx = p.X - 0.5f, qy = p.Y - 0.5f, qz = p.Z - 0.5f;
        int x0 = Mathf.FloorToInt(qx), y0 = Mathf.FloorToInt(qy), z0 = Mathf.FloorToInt(qz);
        float fx = qx - x0, fy = qy - y0, fz = qz - z0, sum = 0f;
        for (int k = 0; k < 8; k++)
            sum += ((k & 1) == 0 ? 1f - fx : fx) * ((k & 2) == 0 ? 1f - fy : fy) * ((k & 4) == 0 ? 1f - fz : fz) * At(x0 + (k & 1), y0 + (k >> 1 & 1), z0 + (k >> 2));
        return sum;
    }
}

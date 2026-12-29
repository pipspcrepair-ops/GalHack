using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What a block's shape seals, worked out from its solid parts as it stands closed (owner, 12 Dec: "why would any of these seal
/// it's mount face? It looks like the base doesn't cover the whole face"; "Yes, dead-ends seal"). A cell's outer face seals when
/// the parts cover the whole of it, seen along its normal, and no empty space inside the box joins it to another face of the
/// box: a recess closed at its back is a dead end and seals; a channel, an open frame, a notch across an edge or the gap round a
/// post doesn't. A cell's inner faces seal unless empty space in it runs out of the box through a face that doesn't seal. The empty space is the box
/// cut into 5 cm voxels, a voxel solid where a part reaches into it.
/// </summary>
public static class SealGeometry
{
    /// <summary>Voxels a cell is cut into along each axis: 5 cm on the 1 m grid.</summary>
    public const int VoxelsACell = 20;

    /// <summary>The faces each cell of a block seals (by <see cref="Footprint.CellIndex"/>), from its shape.</summary>
    public static byte[] Derive(BlockType t)
    {
        var v = new Voxels(t);
        var masks = new byte[t.Cells];
        var open = Dirs.All.Select(d => Uncovered(t, d)).ToArray();
        var cells = Footprint.Cells(Int3.Zero, t, Orientations.Identity).ToList();
        foreach (Int3 c in cells)
            foreach (Dir d in Dirs.All)
                if (!Footprint.Contains(t, c + d.Vec()) && !open[(int)d].ContainsKey(c) && v.Leak(c, d) == null) masks[Footprint.CellIndex(t, c)] |= (byte)(1 << (int)d);
        // Inner faces: a cell seals them unless empty space in it runs out of the box through a face that doesn't seal.
        v.Leaking(masks);
        foreach (Int3 c in cells)
            if (!v.Leaks(c))
                foreach (Dir d in Dirs.All)
                    if (Footprint.Contains(t, c + d.Vec())) masks[Footprint.CellIndex(t, c)] |= (byte)(1 << (int)d);
        return masks;
    }

    /// <summary>Raster points a cell's face is sampled at along each way: 2 cm on the 1 m grid.</summary>
    const int Raster = 50;

    /// <summary>
    /// The cells on face <paramref name="d"/> of the box that solid parts don't cover whole, each with how much is bare (cm², on a
    /// 2 cm raster) and its first bare point (box units): a point is covered when a part that stands closed lies over it, seen
    /// along the face's normal, anywhere through the block.
    /// </summary>
    public static Dictionary<Int3, (int Bare, Vector2 First)> Uncovered(BlockType t, Dir d)
    {
        int axis = (int)d / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
        var outlines = t.Parts.Where(p => p.Shows(default) && !p.Window)
            .Select(p => Hull2(p.Polygons.SelectMany(q => q.Points).Select(x => new Vector2(Geometry.Get(x, u), Geometry.Get(x, v))))).ToList();
        int nu = (int)Geometry.Get(t.Size.ToVector3(), u), nv = (int)Geometry.Get(t.Size.ToVector3(), v);
        var bare = new Dictionary<Int3, (int, Vector2)>();
        for (int i = 0; i < nu * Raster; i++)
            for (int j = 0; j < nv * Raster; j++)
            {
                var at = new Vector2((i + 0.5f) / (nu * Raster) - 0.5f, (j + 0.5f) / (nv * Raster) - 0.5f);
                if (outlines.Any(o => InHull(o, at))) continue;
                var cell = new int[3];
                cell[axis] = d.Sign() > 0 ? (int)Geometry.Get(t.Size.ToVector3(), axis) - 1 : 0;
                cell[u] = i / Raster;
                cell[v] = j / Raster;
                var key = new Int3(cell[0], cell[1], cell[2]);
                bare[key] = bare.TryGetValue(key, out var was) ? (was.Item1 + 1, was.Item2) : (1, at);
            }
        return bare;
    }

    /// <summary>A 2D convex hull, counter-clockwise (monotone chain).</summary>
    internal static Vector2[] Hull2(IEnumerable<Vector2> points)
    {
        var p = points.Distinct().OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        if (p.Count < 3) return p.ToArray();
        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<Vector2>();
        foreach (var pass in new[] { p, Enumerable.Reverse(p).ToList() })
        {
            int start = hull.Count;
            foreach (Vector2 q in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], q) <= 1e-7f) hull.RemoveAt(hull.Count - 1);
                hull.Add(q);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull.ToArray();
    }

    /// <summary>Is a point inside (or on) a counter-clockwise convex outline, to a hair?</summary>
    static bool InHull(Vector2[] hull, Vector2 at)
    {
        if (hull.Length < 3) return false;
        for (int k = 0; k < hull.Length; k++)
        {
            Vector2 a = hull[k], b = hull[(k + 1) % hull.Length];
            if ((b.X - a.X) * (at.Y - a.Y) - (b.Y - a.Y) * (at.X - a.X) < -1e-6f) return false;
        }
        return true;
    }

    /// <summary>A block's box in voxels: which are solid, and the empty ones in connected pieces, each with the box faces it reaches.</summary>
    public sealed class Voxels
    {
        readonly BlockType _t;
        readonly int[] _n;
        readonly int[] _piece;          // the empty voxel's piece, -1 for solid
        readonly List<int> _reaches = new(); // each piece's box faces, one bit per Dir

        public Voxels(BlockType t)
        {
            _t = t;
            _n = new[] { t.Size.X * VoxelsACell, t.Size.Y * VoxelsACell, t.Size.Z * VoxelsACell };
            int count = _n[0] * _n[1] * _n[2];
            var solid = new bool[count];
            foreach (Part p in t.Parts.Where(p => p.Shows(default) && !p.Window))
            {
                // Its planes, each turned to face out from its middle; it reaches into a voxel unless one plane has the whole voxel past it.
                Vector3 middle = (p.Min + p.Max) * 0.5f;
                var planes = p.Polygons.Select(q => (Normal: q.Normal, D: Vector3.Dot(q.Normal, q.Points[0])))
                    .Select(f => Vector3.Dot(f.Normal, middle) <= f.D ? f : (Normal: -f.Normal, D: -f.D)).ToArray();
                int Lo(int a) => Math.Max(0, (int)MathF.Floor((Geometry.Get(p.Min, a) + 0.5f) * _n[a]));
                int Hi(int a) => Math.Min(_n[a] - 1, (int)MathF.Ceiling((Geometry.Get(p.Max, a) + 0.5f) * _n[a]) - 1);
                for (int z = Lo(2); z <= Hi(2); z++)
                    for (int y = Lo(1); y <= Hi(1); y++)
                        for (int x = Lo(0); x <= Hi(0); x++)
                        {
                            Vector3 lo = new Vector3((float)x / _n[0], (float)y / _n[1], (float)z / _n[2]) - new Vector3(0.5f),
                                hi = new Vector3((float)(x + 1) / _n[0], (float)(y + 1) / _n[1], (float)(z + 1) / _n[2]) - new Vector3(0.5f);
                            if (planes.All(f => Vector3.Dot(f.Normal, new Vector3(f.Normal.X < 0 ? hi.X : lo.X, f.Normal.Y < 0 ? hi.Y : lo.Y, f.Normal.Z < 0 ? hi.Z : lo.Z)) < f.D - 1e-5f))
                                solid[Index(x, y, z)] = true;
                        }
            }
            _piece = new int[count];
            Array.Fill(_piece, -1);
            var todo = new Stack<int>();
            for (int i = 0; i < count; i++)
            {
                if (solid[i] || _piece[i] >= 0) continue;
                int id = _reaches.Count, reach = 0;
                _piece[i] = id;
                todo.Push(i);
                while (todo.Count > 0)
                {
                    int k = todo.Pop();
                    int x = k % _n[0], y = k / _n[0] % _n[1], z = k / (_n[0] * _n[1]);
                    int[] at = { x, y, z };
                    foreach (Dir e in Dirs.All)
                    {
                        int a = (int)e / 2, step = e.Sign();
                        int next = at[a] + step;
                        if (next < 0 || next >= _n[a]) { reach |= 1 << (int)e; continue; }
                        int q = k + step * (a == 0 ? 1 : a == 1 ? _n[0] : _n[0] * _n[1]);
                        if (solid[q] || _piece[q] >= 0) continue;
                        _piece[q] = id;
                        todo.Push(q);
                    }
                }
                _reaches.Add(reach);
            }
        }

        int Index(int x, int y, int z) => x + _n[0] * (y + _n[1] * z);

        /// <summary>The first other box face that empty space on cell <paramref name="cell"/>'s face <paramref name="d"/> runs through to, or null.</summary>
        public Dir? Leak(Int3 cell, Dir d)
        {
            int axis = (int)d / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
            int layer = d.Sign() > 0 ? _n[axis] - 1 : 0;
            int[] c = { cell.X, cell.Y, cell.Z }, at = new int[3];
            at[axis] = layer;
            for (int i = 0; i < VoxelsACell; i++)
                for (int j = 0; j < VoxelsACell; j++)
                {
                    at[u] = c[u] * VoxelsACell + i;
                    at[v] = c[v] * VoxelsACell + j;
                    int piece = _piece[Index(at[0], at[1], at[2])];
                    if (piece < 0) continue;
                    int other = _reaches[piece] & ~(1 << (int)d);
                    if (other != 0) return (Dir)System.Numerics.BitOperations.TrailingZeroCount(other);
                }
            return null;
        }

        bool[] _leaky;

        /// <summary>Marks the pieces of empty space that reach the box's outside through a cell face that doesn't seal (by cell, as <paramref name="sealing"/>).</summary>
        public void Leaking(byte[] sealing)
        {
            _leaky = new bool[_reaches.Count];
            for (int z = 0; z < _n[2]; z++)
                for (int y = 0; y < _n[1]; y++)
                    for (int x = 0; x < _n[0]; x++)
                    {
                        int piece = _piece[Index(x, y, z)];
                        if (piece < 0 || _leaky[piece]) continue;
                        int[] at = { x, y, z };
                        foreach (Dir d in Dirs.All)
                        {
                            int a = d.Axis();
                            if (at[a] != (d.Sign() > 0 ? _n[a] - 1 : 0)) continue;
                            var cell = new Int3(x / VoxelsACell, y / VoxelsACell, z / VoxelsACell);
                            if (!BlockType.Has(sealing[Footprint.CellIndex(_t, cell)], d)) { _leaky[piece] = true; break; }
                        }
                    }
        }

        /// <summary>Does empty space in the cell run out of the box through a face that doesn't seal (<see cref="Leaking"/> first)?</summary>
        public bool Leaks(Int3 cell)
        {
            for (int z = 0; z < VoxelsACell; z++)
                for (int y = 0; y < VoxelsACell; y++)
                    for (int x = 0; x < VoxelsACell; x++)
                    {
                        int piece = _piece[Index(cell.X * VoxelsACell + x, cell.Y * VoxelsACell + y, cell.Z * VoxelsACell + z)];
                        if (piece >= 0 && _leaky[piece]) return true;
                    }
            return false;
        }
    }
}

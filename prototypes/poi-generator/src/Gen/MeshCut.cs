using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Geometry;
using NV3 = System.Numerics.Vector3;
using NV4 = System.Numerics.Vector4;

namespace PoiGenerator.Gen;

/// <summary>
/// The place mesher's faces through the one rule against z-fighting (<see cref="Coplanar.Cut"/>): in a finished build,
/// whatever lies on a face (a hinge on a door's frame, a finish on a floor, flecks, growth on a wall) is cut into it.
/// A part is a triangle: a lump's folds and a decayed block's leant faces lay one triangle of a piece on another, so
/// none is trusted to keep clear of another (a body is its triangles welded at their corners); a grid's cell face (a
/// cube's, the ground's, a merged run of them) never lies on another. Glass blends, so it never fights. Only the drawing changes: collision is built on its own.
/// Built on a planet's ground, the ground as drawn there (<c>ground</c>, in the build's frame) stands flush with it: what lies on
/// it (rubble spilled on a slope) is cut away, merged with the ground.
/// </summary>
public static class MeshCut
{
    public static void Apply(IReadOnlyList<ChunkMesh> chunks, IReadOnlyList<Coplanar.Face>? ground = null)
    {
        // All of a build at once: a lump that bulges over a chunk's edge lies on faces in the next one.
        var buffers = new List<MeshBuffer>();
        var surfaceOf = new List<int>();
        foreach (ChunkMesh c in chunks)
            for (int s = 0; s < c.Surfaces.Length; s++)
                if ((Surface)s != Surface.Glass && c.Surfaces[s].Indices.Count > 0) { buffers.Add(c.Surfaces[s]); surfaceOf.Add(s); }
        if (buffers.Count == 0) return;
        var faces = new List<Coplanar.Face>();
        var part = new List<int>();
        var grid = new List<bool>();
        var first = new int[buffers.Count];
        for (int b = 0; b < buffers.Count; b++)
        {
            MeshBuffer m = buffers[b];
            first[b] = faces.Count;
            var cell = new bool[m.VertexCount];
            foreach (int v in m.Grid)
                for (int k = 0; k < 4; k++) cell[v + k] = true;
            for (int t = 0; t + 2 < m.Indices.Count; t += 3)
            {
                int i0 = m.Indices[t], i1 = m.Indices[t + 1], i2 = m.Indices[t + 2];
                NV4 Col(int i) => new(m.Colors[i * 4], m.Colors[i * 4 + 1], m.Colors[i * 4 + 2], m.Colors[i * 4 + 3]);
                faces.Add(new Coplanar.Face(P(m, i0), P(m, i1), P(m, i2), N(m, i0) + N(m, i1) + N(m, i2), Coplanar.Look(surfaceOf[b] * 1000 + (int)m.Codes[i0 * 2], Col(i0), Col(i1), Col(i2)), surfaceOf[b]));
                part.Add(part.Count);
                grid.Add(cell[i0] && OnGrid(faces[^1]));
            }
        }
        List<bool>? flush = null;
        if (ground is { Count: > 0 })
        {
            flush = new List<bool>(new bool[faces.Count]);
            foreach (Coplanar.Face g in ground)
            {
                faces.Add(g with { Look = -1, Source = -1 });
                part.Add(part.Count);
                grid.Add(false);
                flush.Add(true);
            }
        }
        Dictionary<int, List<Coplanar.Piece>> cuts = Coplanar.Cut(faces, part, grid: grid, flush: flush);
        if (cuts.Count == 0) return;
        // Each cut back to its own buffer, by its triangle there (every buffer holds triangles, so the starts rise).
        var mine = new Dictionary<int, List<Coplanar.Piece>>[buffers.Count];
        for (int b = 0; b < buffers.Count; b++) mine[b] = new Dictionary<int, List<Coplanar.Piece>>();
        foreach (var (f, pieces) in cuts)
        {
            int b = Array.BinarySearch(first, f);
            if (b < 0) b = ~b - 1;
            mine[b][f - first[b]] = pieces;
        }
        Parallel.For(0, buffers.Count, b =>
        {
            if (mine[b].Count == 0) return;
            MeshBuffer m = buffers[b];
            Coplanar.Rewrite(m.Indices, mine[b], (i0, i1, i2, w) =>
            {
                int k = m.VertexCount;
                for (int c = 0; c < 3; c++) m.Positions.Add(m.Positions[i0 * 3 + c] * w.X + m.Positions[i1 * 3 + c] * w.Y + m.Positions[i2 * 3 + c] * w.Z);
                NV3 n = NV3.Normalize(N(m, i0) * w.X + N(m, i1) * w.Y + N(m, i2) * w.Z);
                m.Normals.Add(n.X); m.Normals.Add(n.Y); m.Normals.Add(n.Z);
                for (int c = 0; c < 4; c++) m.Colors.Add(m.Colors[i0 * 4 + c] * w.X + m.Colors[i1 * 4 + c] * w.Y + m.Colors[i2 * 4 + c] * w.Z);
                // A code is a material and a seed, not a measure: the nearest corner's.
                int near = w.X >= w.Y && w.X >= w.Z ? i0 : w.Y >= w.Z ? i1 : i2;
                m.Codes.Add(m.Codes[near * 2]); m.Codes.Add(m.Codes[near * 2 + 1]);
                return k;
            });
        });
    }

    /// <summary>Whether a face lies square on the grid: one a block's decay leant or moved lies over its neighbours' like any other.</summary>
    static bool OnGrid(Coplanar.Face f)
    {
        NV3 n = Coplanar.Front(f);
        int axis = MathF.Abs(n.X) > 0.99999f ? 0 : MathF.Abs(n.Y) > 0.99999f ? 1 : MathF.Abs(n.Z) > 0.99999f ? 2 : -1;
        static bool Whole(float v) => MathF.Abs(v - MathF.Round(v)) < 2e-5f;
        return axis >= 0 && Whole(f.A[axis]) && Whole(f.B[axis]) && Whole(f.C[axis]);
    }

    static NV3 P(MeshBuffer m, int i) => new(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]);
    static NV3 N(MeshBuffer m, int i) => new(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]);
}

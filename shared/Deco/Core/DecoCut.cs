using System;
using System.Collections.Generic;
using System.Numerics;
using GalHack.Geometry;

namespace GalHack.Deco;

/// <summary>
/// A deco model's faces through the one rule against z-fighting (<see cref="Coplanar.Cut"/>), on the finished mesh:
/// <list type="bullet">
/// <item>nothing lies flat in the floor plane: a face there either rests on the floor (never seen) or was squashed
/// into it (a buried or crushed part), and the room's own floor is drawn there, so it is merged with it (dropped);</item>
/// <item>whatever lies on a face (a trim, a panel, a label, a leaf, a mark) is cut into it.</item>
/// </list>
/// A part is the span of triangles one model part emitted (<see cref="Parts.Next"/>); what is laid on after the
/// model (<see cref="Parts.Close"/>: marks, growth, drifts) is a part per quad.
/// </summary>
public static class DecoCut
{
    /// <summary>Where each part's triangles start on each surface, and where the model's own parts end.</summary>
    public sealed class Parts
    {
        readonly DecoMeshData _mesh;
        public readonly List<int[]> Starts = new();
        public int[] Closed;

        public Parts(DecoMeshData mesh) => _mesh = mesh;

        int[] Now()
        {
            var at = new int[_mesh.Surfaces.Length];
            for (int s = 0; s < at.Length; s++) at[s] = _mesh.Surfaces[s].Triangles;
            return at;
        }

        /// <summary>What is added from here on belongs to the next part.</summary>
        public void Next() => Starts.Add(Now());

        /// <summary>The model's parts are done: what comes after is laid on them.</summary>
        public void Close() => Closed = Now();
    }

    public static void Apply(DecoMeshData mesh, Parts parts, bool floor = true)
    {
        const float Flat = 1e-4f;
        var faces = new List<Coplanar.Face>();
        var group = new List<int>();
        var where = new List<(int Surface, int Tri)>();
        var drop = new HashSet<(int, int)>();
        int marked = parts.Starts.Count, next = marked;
        for (int s = 0; s < mesh.Surfaces.Length; s++)
        {
            DecoSurfaceData d = mesh.Surfaces[s];
            int part = -1, loose = -1;
            for (int t = 0; t < d.Triangles; t++)
            {
                Vector3 a = d.Positions[t * 3], b = d.Positions[t * 3 + 1], c = d.Positions[t * 3 + 2];
                if (floor && MathF.Abs(a.Y) < Flat && MathF.Abs(b.Y) < Flat && MathF.Abs(c.Y) < Flat) { drop.Add((s, t)); loose = -1; continue; }
                if ((DecoSurface)s == DecoSurface.Glass) continue; // glass blends: it never fights
                while (part + 1 < marked && parts.Starts[part + 1][s] <= t) part++;
                int g;
                if (part >= 0 && (parts.Closed == null || t < parts.Closed[s])) g = part;
                else
                {
                    // Laid on: a quad is two triangles in a row sharing an edge.
                    if (loose < 0 || Shared(d, t - 1, t) < 2) loose = next++;
                    g = loose;
                }
                faces.Add(new Coplanar.Face(a, b, c, d.Normals[t * 3], Coplanar.Look(s, d.Colors[t * 3]), s));
                group.Add(g);
                where.Add((s, t));
            }
        }
        Dictionary<int, List<Coplanar.Piece>> cuts = faces.Count > 1 ? Coplanar.Cut(faces, group, Coplanar.Reach.Deco) : new();
        if (cuts.Count == 0 && drop.Count == 0) return;
        var cut = new Dictionary<(int, int), List<Coplanar.Piece>>();
        foreach (var (f, pieces) in cuts) cut[where[f]] = pieces;
        for (int s = 0; s < mesh.Surfaces.Length; s++)
        {
            DecoSurfaceData d = mesh.Surfaces[s];
            int n = d.Triangles;
            var pos = new List<Vector3>(d.Positions.Count);
            var nor = new List<Vector3>(d.Positions.Count);
            var col = new List<Vector4>(d.Positions.Count);
            var fac = new List<Vector4>(d.Positions.Count);
            void Corner(int t, Vector3 w)
            {
                int i0 = t * 3, i1 = i0 + 1, i2 = i0 + 2;
                int own = w.X == 1f ? i0 : w.Y == 1f ? i1 : w.Z == 1f ? i2 : -1;
                if (own >= 0) { pos.Add(d.Positions[own]); nor.Add(d.Normals[own]); col.Add(d.Colors[own]); fac.Add(d.FaceAt(own)); return; }
                pos.Add(d.Positions[i0] * w.X + d.Positions[i1] * w.Y + d.Positions[i2] * w.Z);
                Vector3 nn = d.Normals[i0] * w.X + d.Normals[i1] * w.Y + d.Normals[i2] * w.Z;
                nor.Add(nn.LengthSquared() > 1e-12f ? Vector3.Normalize(nn) : d.Normals[i0]);
                col.Add(d.Colors[i0] * w.X + d.Colors[i1] * w.Y + d.Colors[i2] * w.Z);
                fac.Add(d.FaceAt(i0) * w.X + d.FaceAt(i1) * w.Y + d.FaceAt(i2) * w.Z);
            }
            bool changed = false;
            for (int t = 0; t < n; t++)
            {
                if (drop.Contains((s, t))) { changed = true; continue; }
                if (cut.TryGetValue((s, t), out List<Coplanar.Piece> pieces))
                {
                    changed = true;
                    foreach (Coplanar.Piece p in pieces) { Corner(t, p.A); Corner(t, p.B); Corner(t, p.C); }
                    continue;
                }
                Corner(t, Vector3.UnitX); Corner(t, Vector3.UnitY); Corner(t, Vector3.UnitZ);
            }
            if (!changed) continue;
            d.Positions.Clear(); d.Positions.AddRange(pos);
            d.Normals.Clear(); d.Normals.AddRange(nor);
            d.Colors.Clear(); d.Colors.AddRange(col);
            d.Faces.Clear(); d.Faces.AddRange(fac);
        }
        mesh.RecomputeBounds();
    }

    static int Shared(DecoSurfaceData d, int t0, int t1)
    {
        int n = 0;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                if (d.Positions[t0 * 3 + i] == d.Positions[t1 * 3 + j]) { n++; break; }
        return n;
    }
}

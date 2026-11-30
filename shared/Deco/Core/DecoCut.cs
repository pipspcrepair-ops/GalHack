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
/// A part is a quad (two triangles in a row sharing an edge) or a lone triangle: one model part may draw faces of two
/// looks over each other (a stripe on a panel), so none is trusted to keep clear of itself; a box is its quads welded
/// at their corners.
/// </summary>
public static class DecoCut
{
    public static void Apply(DecoMeshData mesh, bool floor = true)
    {
        const float Flat = 1e-4f;
        var faces = new List<Coplanar.Face>();
        var group = new List<int>();
        var where = new List<(int Surface, int Tri)>();
        var drop = new HashSet<(int, int)>();
        int next = 0;
        for (int s = 0; s < mesh.Surfaces.Length; s++)
        {
            DecoSurfaceData d = mesh.Surfaces[s];
            int loose = -1;
            for (int t = 0; t < d.Triangles; t++)
            {
                Vector3 a = d.Positions[t * 3], b = d.Positions[t * 3 + 1], c = d.Positions[t * 3 + 2];
                if (floor && MathF.Abs(a.Y) < Flat && MathF.Abs(b.Y) < Flat && MathF.Abs(c.Y) < Flat) { drop.Add((s, t)); loose = -1; continue; }
                if ((DecoSurface)s == DecoSurface.Glass) continue; // glass blends: it never fights
                // A quad is two triangles in a row sharing an edge.
                if (loose < 0 || Shared(d, t - 1, t) < 2) loose = next++;
                faces.Add(new Coplanar.Face(a, b, c, d.Normals[t * 3], Coplanar.Look(s, d.Colors[t * 3]), s));
                group.Add(loose);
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

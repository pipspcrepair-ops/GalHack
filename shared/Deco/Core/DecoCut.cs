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
/// <item>a wall or the next piece may stand flush with the other planes of the box a piece is squashed into (its clamp),
/// facing in: they go to the cut as faces of their own (<see cref="Coplanar.Cut"/>'s flush faces), and what lies on
/// one (a dented side's inside pressed into the box's side, a leaf squashed flat against it) is cut away, merged with
/// what stands there;</item>
/// <item>set on the ground outdoors, the ground as drawn there is its floor (<c>ground</c>, facing as drawn): what
/// lies on it is cut away, merged with the ground, as what lies on a box's side is;</item>
/// <item>whatever lies on a face (a trim, a panel, a label, a leaf, a mark) is cut into it.</item>
/// </list>
/// A part is a triangle: one model part may draw faces of two looks over each other (a stripe on a panel), and a quad
/// folded by a dent or squashed against the piece's box lays one of its triangles on the other, so none is trusted to
/// keep clear of another; a box is its triangles welded at their corners. A leaf is drawn from both sides (its card
/// is two-sided), so its back lies on what faces the other way: both sides go to the cut.
/// </summary>
public static class DecoCut
{
    public static void Apply(DecoMeshData mesh, bool floor = true, (Vector3 Min, Vector3 Max)? box = null, IReadOnlyList<Coplanar.Face> ground = null)
    {
        const float Flat = 1e-4f;
        var faces = new List<Coplanar.Face>();
        var part = new List<int>();
        var drawn = new List<int>();
        var flush = new List<bool>();
        var where = new List<(int Surface, int Tri)>();
        var drop = new HashSet<(int, int)>();
        void Add(Coplanar.Face f, int of, bool stands, (int, int) at)
        {
            faces.Add(f);
            part.Add(of);
            drawn.Add(of);
            flush.Add(stands);
            where.Add(at);
        }
        for (int s = 0; s < mesh.Surfaces.Length; s++)
        {
            DecoSurfaceData d = mesh.Surfaces[s];
            for (int t = 0; t < d.Triangles; t++)
            {
                Vector3 a = d.Positions[t * 3], b = d.Positions[t * 3 + 1], c = d.Positions[t * 3 + 2];
                if (floor && MathF.Abs(a.Y) < Flat && MathF.Abs(b.Y) < Flat && MathF.Abs(c.Y) < Flat) { drop.Add((s, t)); continue; }
                if ((DecoSurface)s == DecoSurface.Glass) continue; // glass blends: it never fights
                Vector3 front = d.Normals[t * 3] + d.Normals[t * 3 + 1] + d.Normals[t * 3 + 2];
                int look = Coplanar.Look(s, d.Colors[t * 3], d.Colors[t * 3 + 1], d.Colors[t * 3 + 2]), at = faces.Count;
                Add(new Coplanar.Face(a, b, c, front, look, s), at, false, (s, t));
                if ((DecoSurface)s == DecoSurface.Leaf) Add(new Coplanar.Face(a, b, c, -front, look, s), at, false, (s, t));
            }
        }
        if (box is var (lo, hi))
        {
            // Its sides and top, each facing in, as what may stand flush there.
            void Side(Vector3 p, Vector3 u, Vector3 v, Vector3 inward)
            {
                int at = faces.Count;
                Add(new Coplanar.Face(p, p + u, p + u + v, inward, -1, -1), at, true, (-1, -1));
                Add(new Coplanar.Face(p, p + u + v, p + v, inward, -1, -1), at, true, (-1, -1));
            }
            Vector3 size = hi - lo, x = new(size.X, 0, 0), y = new(0, size.Y, 0), z = new(0, 0, size.Z);
            Side(lo, y, z, Vector3.UnitX);
            Side(lo + x, y, z, -Vector3.UnitX);
            Side(lo, x, y, Vector3.UnitZ);
            Side(lo + z, x, y, -Vector3.UnitZ);
            Side(lo + y, x, z, -Vector3.UnitY);
        }
        if (ground != null)
            foreach (Coplanar.Face g in ground) Add(g with { Look = -1, Source = -1 }, faces.Count, true, (-1, -1));
        Dictionary<int, List<Coplanar.Piece>> cuts = faces.Count > 1 ? Coplanar.Cut(faces, part, drawn: drawn, flush: flush) : new();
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
}

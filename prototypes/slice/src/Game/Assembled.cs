using System;
using System.Collections.Generic;
using GalHack.Geometry;
using Godot;
using NV3 = System.Numerics.Vector3;

namespace Slice.Game;

/// <summary>
/// A rigid model put together from primitive parts (a box, a cylinder) through the one rule against z-fighting
/// (<see cref="Coplanar.Cut"/>): where one part's face lies on another's, the face underneath is cut. A part is its own;
/// two of one material are still two looks, as their faces are two meshes'. Baked as one mesh, a surface for each
/// material (<see cref="Bake"/>), or cut in place, each part keeping its node, frame and material (<see cref="Cut"/>: a
/// held model, whose worn finish is shaded in each part's own frame).
/// </summary>
public static class Assembled
{
    public readonly record struct Part(Mesh Mesh, Material Material, Transform3D At);

    /// <summary>The parts as one mesh, a surface for each material.</summary>
    public static MeshInstance3D Bake(IReadOnlyList<Part> parts)
    {
        var laid = new List<(Mesh, Transform3D)>(parts.Count);
        foreach (Part p in parts) laid.Add((p.Mesh, p.At));
        Godot.Collections.Array[][] cut = Through(laid);
        var materials = new List<Material>();
        var pos = new List<List<Vector3>>();
        var nor = new List<List<Vector3>>();
        var uv = new List<List<Vector2>>();
        var tris = new List<List<int>>();
        for (int p = 0; p < parts.Count; p++)
        {
            int m = materials.IndexOf(parts[p].Material);
            if (m < 0)
            {
                m = materials.Count;
                materials.Add(parts[p].Material);
                pos.Add(new()); nor.Add(new()); uv.Add(new()); tris.Add(new());
            }
            Transform3D at = parts[p].At;
            Basis nb = at.Basis.Inverse().Transposed();
            for (int s = 0; s < parts[p].Mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arrays = cut[p]?[s] ?? parts[p].Mesh.SurfaceGetArrays(s);
                Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), n = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                Vector2[] t = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                int first = pos[m].Count;
                for (int i = 0; i < v.Length; i++)
                {
                    pos[m].Add(at * v[i]);
                    nor[m].Add((nb * n[i]).Normalized());
                    uv[m].Add(t != null ? t[i] : Vector2.Zero);
                }
                foreach (int i in arrays[(int)Mesh.ArrayType.Index].AsInt32Array()) tris[m].Add(first + i);
            }
        }
        var mesh = new ArrayMesh();
        for (int m = 0; m < materials.Count; m++)
        {
            if (tris[m].Count == 0) continue;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays(pos[m].ToArray(), nor[m].ToArray(), uv[m].ToArray(), tris[m].ToArray()));
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, materials[m]);
        }
        return new MeshInstance3D { Mesh = mesh };
    }

    /// <summary>
    /// A model's parts cut in place: every mesh under <paramref name="root"/> that <paramref name="opaque"/> takes (what
    /// blends, a lens, can't fight and cuts nothing), laid out in the root's frame. A part that loses area is given a mesh
    /// of what is left, in its own frame, drawn with its own material.
    /// </summary>
    public static void Cut(Node3D root, Func<MeshInstance3D, bool> opaque)
    {
        var parts = new List<MeshInstance3D>();
        var laid = new List<(Mesh, Transform3D)>();
        void Walk(Node n, Transform3D at)
        {
            foreach (Node c in n.GetChildren())
            {
                if (c is not Node3D d) continue;
                Transform3D here = at * d.Transform;
                if (d is MeshInstance3D mi && mi.Mesh != null && opaque(mi)) { parts.Add(mi); laid.Add((mi.Mesh, here)); }
                Walk(d, here);
            }
        }
        Walk(root, Transform3D.Identity);
        Godot.Collections.Array[][] cut = Through(laid);
        for (int p = 0; p < parts.Count; p++)
        {
            if (cut[p] == null) continue;
            var mesh = new ArrayMesh();
            for (int s = 0; s < cut[p].Length; s++) mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, cut[p][s] ?? parts[p].Mesh.SurfaceGetArrays(s));
            parts[p].Mesh = mesh;
        }
    }

    /// <summary>
    /// The parts' surfaces once the cut is made, each in its part's own frame (vertices, normals, UVs, indices), the parts
    /// laid out by their transforms: null for a part, or a surface, nothing of which was cut.
    /// </summary>
    static Godot.Collections.Array[][] Through(IReadOnlyList<(Mesh Mesh, Transform3D At)> parts)
    {
        var faces = new List<Coplanar.Face>();
        var partOf = new List<int>();
        var where = new List<(int Part, int Surface, int Tri)>();
        var src = new Godot.Collections.Array[parts.Count][];
        for (int p = 0; p < parts.Count; p++)
        {
            var (mesh, at) = parts[p];
            Basis nb = at.Basis.Inverse().Transposed();
            src[p] = new Godot.Collections.Array[mesh.GetSurfaceCount()];
            for (int s = 0; s < src[p].Length; s++)
            {
                Godot.Collections.Array arrays = src[p][s] = mesh.SurfaceGetArrays(s);
                Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), n = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                    // Godot's front faces wind clockwise: the face normal from the vertex normals.
                    faces.Add(new Coplanar.Face(N(at * v[a]), N(at * v[b]), N(at * v[c]), N(nb * (n[a] + n[b] + n[c])), p, p));
                    partOf.Add(p);
                    where.Add((p, s, i / 3));
                }
            }
        }
        var mine = new Dictionary<(int, int), Dictionary<int, List<Coplanar.Piece>>>();
        foreach (var (f, pieces) in Coplanar.Cut(faces, partOf))
        {
            var (p, s, t) = where[f];
            if (!mine.TryGetValue((p, s), out var cuts)) mine[(p, s)] = cuts = new();
            cuts[t] = pieces;
        }
        var res = new Godot.Collections.Array[parts.Count][];
        foreach (var ((p, s), cuts) in mine)
        {
            Godot.Collections.Array arrays = src[p][s];
            var pos = new List<Vector3>(arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array());
            var nor = new List<Vector3>(arrays[(int)Mesh.ArrayType.Normal].AsVector3Array());
            var uv = new List<Vector2>(arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? new Vector2[pos.Count] : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array());
            var tris = new List<int>(arrays[(int)Mesh.ArrayType.Index].AsInt32Array());
            Coplanar.Rewrite(tris, cuts, (a, b, c, w) =>
            {
                pos.Add(pos[a] * w.X + pos[b] * w.Y + pos[c] * w.Z);
                nor.Add((nor[a] * w.X + nor[b] * w.Y + nor[c] * w.Z).Normalized());
                uv.Add(uv[a] * w.X + uv[b] * w.Y + uv[c] * w.Z);
                return pos.Count - 1;
            });
            (res[p] ??= new Godot.Collections.Array[src[p].Length])[s] = Arrays(pos.ToArray(), nor.ToArray(), uv.ToArray(), tris.ToArray());
        }
        return res;
    }

    static Godot.Collections.Array Arrays(Vector3[] v, Vector3[] n, Vector2[] uv, int[] tris)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v;
        arrays[(int)Mesh.ArrayType.Normal] = n;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = tris;
        return arrays;
    }

    static NV3 N(Vector3 v) => new(v.X, v.Y, v.Z);
}

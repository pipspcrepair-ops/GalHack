using System.Collections.Generic;
using GalHack.Geometry;
using Godot;
using NV3 = System.Numerics.Vector3;

namespace Slice.Game;

/// <summary>
/// A rigid model put together from primitive parts (a box, a cylinder), drawn as one mesh, a surface for each material,
/// through the one rule against z-fighting (<see cref="Coplanar.Cut"/>): where one part's face lies on another's, the
/// face underneath is cut. A part is its own; two of one material are still two looks, as their faces are two meshes'.
/// </summary>
public static class Assembled
{
    public readonly record struct Part(Mesh Mesh, Material Material, Transform3D At);

    public static MeshInstance3D Bake(IReadOnlyList<Part> parts)
    {
        var pos = new List<Vector3>();
        var nor = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        var faces = new List<Coplanar.Face>();
        var partOf = new List<int>();
        var material = new List<int>();
        var materials = new List<Material>();
        for (int p = 0; p < parts.Count; p++)
        {
            Part part = parts[p];
            int mat = materials.IndexOf(part.Material);
            if (mat < 0) { mat = materials.Count; materials.Add(part.Material); }
            for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arrays = part.Mesh.SurfaceGetArrays(s);
                Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                Vector3[] n = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                Vector2[] t = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                int first = pos.Count;
                Basis nb = part.At.Basis.Inverse().Transposed();
                for (int i = 0; i < v.Length; i++)
                {
                    pos.Add(part.At * v[i]);
                    nor.Add((nb * n[i]).Normalized());
                    uv.Add(t != null ? t[i] : Vector2.Zero);
                }
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    int a = first + idx[i], b = first + idx[i + 1], c = first + idx[i + 2];
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    // Godot's front faces wind clockwise: the face normal from the vertex normals.
                    faces.Add(new Coplanar.Face(N(pos[a]), N(pos[b]), N(pos[c]), N(nor[a] + nor[b] + nor[c]), p, p));
                    partOf.Add(p);
                    material.Add(mat);
                }
            }
        }
        Dictionary<int, List<Coplanar.Piece>> cuts = Coplanar.Cut(faces, partOf);
        int[] origin = Coplanar.Rewrite(tris, cuts, (a, b, c, w) =>
        {
            pos.Add(pos[a] * w.X + pos[b] * w.Y + pos[c] * w.Z);
            nor.Add((nor[a] * w.X + nor[b] * w.Y + nor[c] * w.Z).Normalized());
            uv.Add(uv[a] * w.X + uv[b] * w.Y + uv[c] * w.Z);
            return pos.Count - 1;
        });
        var mesh = new ArrayMesh();
        for (int m = 0; m < materials.Count; m++)
        {
            var idx = new List<int>();
            for (int t = 0; t < origin.Length; t++)
                if (material[origin[t]] == m) { idx.Add(tris[t * 3]); idx.Add(tris[t * 3 + 1]); idx.Add(tris[t * 3 + 2]); }
            if (idx.Count == 0) continue;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = pos.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = nor.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, materials[m]);
        }
        return new MeshInstance3D { Mesh = mesh };
    }

    static NV3 N(Vector3 v) => new(v.X, v.Y, v.Z);
}

using System;
using System.Collections.Generic;
using GalHack.Geometry;
using Godot;
using NV3 = System.Numerics.Vector3;
using NV4 = System.Numerics.Vector4;

namespace GalHack.Testing;

/// <summary>
/// The drawn scene as <see cref="Coplanar"/> faces: every visible mesh and multimesh under a node,
/// opaque surfaces only, in one frame centred on <c>origin</c> (so a place far out keeps its
/// millimetres). A surface drawn from both sides gives each side. A node out of its visibility range
/// from <c>eye</c> is left out, as the renderer leaves it out.
/// </summary>
public sealed class CoplanarScene
{
    public readonly List<Coplanar.Face> Faces = new();
    /// <summary>How far off each face is still drawn (its node's visibility range; none: as far as the camera sees).</summary>
    public readonly List<float> Reaches = new();
    public readonly List<string> Sources = new();
    readonly Dictionary<string, int> _source = new();
    /// <summary>
    /// Opaque multimeshes whose instances the renderer can't give back, by source, not gathered: a headless run's renderer keeps
    /// only a buffer handed to it whole, so one written instance by instance (a swarm's, a school of fish's) has none to read.
    /// </summary>
    public readonly HashSet<string> Unread = new();

    /// <summary>What a node counts as when the worst sources are listed: its name and its parent's, digits dropped.</summary>
    public Func<Node, string> Label = DefaultLabel;

    public static string DefaultLabel(Node n)
    {
        static string Clean(string s)
        {
            var b = new System.Text.StringBuilder();
            foreach (char c in s) if (!char.IsDigit(c) && c != '@' && c != ',' && c != '(' && c != ')' && c != '-') b.Append(c);
            return b.ToString().Trim();
        }
        // Generated names (@Node3D@12) say nothing: the nearest two named ancestors do.
        var names = new List<string>();
        for (Node a = n; a != null && names.Count < 2; a = a.GetParent())
            if (!a.Name.ToString().StartsWith('@')) names.Insert(0, Clean(a.Name));
        return names.Count == 0 ? Clean(n.Name) : string.Join("/", names);
    }

    int Source(Node n)
    {
        string s = Label(n);
        if (!_source.TryGetValue(s, out int id)) { _source[s] = id = Sources.Count; Sources.Add(s); }
        return id;
    }

    float _radius = float.PositiveInfinity, _reach = float.PositiveInfinity;

    /// <summary>The pairs that fight where they are drawn, on this depth buffer (<see cref="Coplanar.Fighting"/>).</summary>
    public List<Coplanar.Pair> Fighting(Coplanar.Depth depth) => Coplanar.Fighting(Faces, i => Reaches[i], depth);

    /// <summary>The depth buffer the game draws with: the renderer in use (Forward+ keeps a 32-bit float buffer, the others a 24-bit one) and the camera's near plane.</summary>
    public static Coplanar.Depth Live(Camera3D camera)
    {
        // A headless run draws with no renderer of its own: the project's is the one the game draws with.
        string method = RenderingServer.GetCurrentRenderingMethod();
        if (method is not ("forward_plus" or "mobile" or "gl_compatibility")) method = ProjectSettings.GetSetting("rendering/renderer/rendering_method").AsString();
        return new Coplanar.Depth(method == "forward_plus", camera.Near);
    }

    public void Gather(Node root, Vector3 origin, Vector3? eye = null, float radius = float.PositiveInfinity)
    {
        _radius = radius;
        if (root is Node3D n3 && !n3.Visible || root.IsQueuedForDeletion()) return; // (gone before the next frame is drawn)
        if (root is GeometryInstance3D g and not MultiMeshInstance3D && !InRange(g, g.GlobalTransform * g.GetAabb(), eye)) return;
        _reach = root is GeometryInstance3D gi && gi.VisibilityRangeEnd > 0f ? gi.VisibilityRangeEnd + gi.VisibilityRangeEndMargin : float.PositiveInfinity;
        if (root is MeshInstance3D mi && mi.Mesh != null && Near(mi, origin, radius))
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                Add(Opaque(mi.Mesh, s, mi.GetActiveMaterial(s)), mi.GlobalTransform, origin, Source(mi), null);
        else if (root is MultiMeshInstance3D mm && mm.Multimesh?.Mesh != null)
        {
            MultiMesh m = mm.Multimesh;
            int count = m.VisibleInstanceCount >= 0 ? m.VisibleInstanceCount : m.InstanceCount;
            if (m.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) throw new NotSupportedException($"{mm.GetPath()}: a 2D multimesh in the 3D scene");
            var surfaces = new Surface[m.Mesh.GetSurfaceCount()];
            for (int s = 0; s < surfaces.Length; s++) surfaces[s] = Opaque(m.Mesh, s, mm.MaterialOverride ?? m.Mesh.SurfaceGetMaterial(s));
            // Each instance where it is drawn, from the buffer the engine draws them from: read back one at a time, a headless
            // run's renderer gives every one as the identity, and all of a far chunk's plants and all the ground cover were
            // piled up at their node's origin, fighting there. With no buffer to read (see Unread), none is placed anywhere.
            int stride = 12 + (m.UseColors ? 4 : 0) + (m.UseCustomData ? 4 : 0);
            bool opaque = Array.Exists(surfaces, s => s != null);
            float[] b = count > 0 && opaque ? m.Buffer : Array.Empty<float>();
            if (b.Length < count * stride)
            {
                if (opaque) Unread.Add(Label(mm));
                count = 0;
            }
            var at = new Transform3D[count];
            bool ranged = mm.VisibilityRangeEnd > 0f || mm.VisibilityRangeBegin > 0f;
            Aabb box = default, part = m.Mesh.GetAabb();
            for (int i = 0; i < count; i++)
            {
                int o = i * stride;
                var local = new Transform3D(new Basis(new Vector3(b[o], b[o + 4], b[o + 8]), new Vector3(b[o + 1], b[o + 5], b[o + 9]), new Vector3(b[o + 2], b[o + 6], b[o + 10])), new Vector3(b[o + 3], b[o + 7], b[o + 11]));
                if (ranged) box = i == 0 ? local * part : box.Merge(local * part);
                at[i] = mm.GlobalTransform * local;
            }
            if (!InRange(mm, mm.GlobalTransform * box, eye)) return;
            int src = Source(mm);
            for (int i = 0; i < count; i++)
            {
                if (radius < float.PositiveInfinity && (at[i].Origin - origin).Length() > radius) continue;
                int o = i * stride;
                Color? tint = m.UseColors ? new Color(b[o + 12], b[o + 13], b[o + 14], b[o + 15]) : null;
                foreach (Surface s in surfaces) Add(s, at[i], origin, src, tint);
            }
        }
        foreach (Node c in root.GetChildren()) Gather(c, origin, eye, radius);
    }

    /// <summary>
    /// Whether a node is drawn from the eye by its visibility range, measured as the renderer measures it: to the middle of the
    /// box it draws (a far chunk's plants stand far over its corner at sea level, where its node is).
    /// </summary>
    static bool InRange(GeometryInstance3D g, Aabb drawn, Vector3? eye)
    {
        if (eye is not Vector3 e || g.VisibilityRangeEnd <= 0f && g.VisibilityRangeBegin <= 0f) return true;
        float far = (drawn.GetCenter() - e).Length();
        return !(g.VisibilityRangeEnd > 0f && far > g.VisibilityRangeEnd + g.VisibilityRangeEndMargin) && !(g.VisibilityRangeBegin > 0f && far < g.VisibilityRangeBegin);
    }

    static bool Near(MeshInstance3D mi, Vector3 origin, float radius)
    {
        if (float.IsPositiveInfinity(radius)) return true;
        Aabb box = mi.GlobalTransform * mi.GetAabb();
        Vector3 closest = origin.Clamp(box.Position, box.End);
        return (closest - origin).Length() <= radius;
    }

    /// <summary>Whether a material lets what is behind it through (then it can't fight: it blends).</summary>
    public static bool SeeThrough(Material m) => m switch
    {
        BaseMaterial3D b => b.Transparency is BaseMaterial3D.TransparencyEnum.Alpha or BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass or BaseMaterial3D.TransparencyEnum.AlphaHash
            || b.BlendMode != BaseMaterial3D.BlendModeEnum.Mix || b.NoDepthTest,
        ShaderMaterial s => s.Shader?.Code is string code && (code.Contains("ALPHA =") || code.Contains("ALPHA=") || code.Contains("blend_add") || code.Contains("depth_test_disabled") || code.Contains("unshaded") && code.Contains("ALPHA")),
        _ => false,
    };

    /// <summary>A far terrain ring sunk out of sight inside its hole round the near ground (its shader moves it; the arrays don't say).</summary>
    static bool Sunk(Material m) => m is ShaderMaterial s && s.GetShaderParameter("hole_sink") is var v && v.VariantType is Variant.Type.Float && v.AsSingle() > 0f;

    static bool TwoSided(Material m) => m switch
    {
        BaseMaterial3D b => b.CullMode == BaseMaterial3D.CullModeEnum.Disabled,
        ShaderMaterial s => s.Shader?.Code?.Contains("cull_disabled") == true,
        _ => false,
    };

    /// <summary>A surface's arrays as drawn opaque, with its material's look and sides (null: it can't fight).</summary>
    sealed record Surface(Vector3[] V, Vector3[] Normals, Color[] Colours, int[] Indices, int Material, bool Both);

    static Surface Opaque(Mesh mesh, int s, Material mat)
    {
        if (mat != null && (SeeThrough(mat) || Sunk(mat))) return null;
        if (mesh is ArrayMesh am && am.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) return null;
        Godot.Collections.Array arrays = mesh.SurfaceGetArrays(s);
        if (arrays == null || arrays.Count <= (int)Mesh.ArrayType.Index) return null;
        // A skinned body's arrays hold each piece in its own bone's frame, all laid over each other: BestiaryTest
        // checks bodies piece by piece instead.
        if (arrays[(int)Mesh.ArrayType.Bones].VariantType != Variant.Type.Nil) return null;
        Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        if (v == null || v.Length < 3) return null;
        return new Surface(v, arrays[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(),
            arrays[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Color].AsColorArray(),
            arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Index].AsInt32Array(),
            mat == null ? 0 : (int)(mat.GetInstanceId() & 0x7fffffff), mat != null && TwoSided(mat));
    }

    void Add(Surface surface, Transform3D at, Vector3 origin, int src, Color? tint)
    {
        if (surface == null) return;
        var (v, nr, col, idx, matId, both) = surface;
        Basis nb = at.Basis.Inverse().Transposed();
        // Into the frame centred on the origin before its corners: rounded to the world's floats first (a millimetre's step
        // 6 km out), a piece's corners would each move on their own and lean its thin faces degrees off. The renderer moves a
        // mesh whole (its model-view matrix), so its own faces keep their millimetres, as here.
        var near = new Transform3D(at.Basis, at.Origin - origin);
        int tris = idx != null ? idx.Length / 3 : v.Length / 3;
        for (int t = 0; t < tris; t++)
        {
            int i0 = idx != null ? idx[t * 3] : t * 3, i1 = idx != null ? idx[t * 3 + 1] : t * 3 + 1, i2 = idx != null ? idx[t * 3 + 2] : t * 3 + 2;
            NV3 a = N(near * v[i0]), b = N(near * v[i1]), c = N(near * v[i2]);
            if (((a + b + c) / 3f).Length() > _radius) continue;
            // Godot's front faces wind clockwise: the face normal from the winding, or the vertex normal where one is given.
            NV3 front = nr != null ? N((nb * (nr[i0] + nr[i1] + nr[i2])).Normalized()) : -NV3.Cross(b - a, c - a);
            Color k = col != null ? col[i0] : Colors.White;
            if (tint is Color tc) k *= tc;
            int look = Coplanar.Look(matId, new NV4(k.R, k.G, k.B, k.A));
            Faces.Add(new Coplanar.Face(a, b, c, front, look, src));
            Reaches.Add(_reach);
            if (both) { Faces.Add(new Coplanar.Face(a, b, c, -front, look, src)); Reaches.Add(_reach); }
        }
    }

    static NV3 N(Vector3 v) => new(v.X, v.Y, v.Z);
}

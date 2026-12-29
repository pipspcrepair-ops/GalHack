using System.Collections.Generic;
using System.Linq;
using Godot;
using GalHack.Structures;

namespace GalHack.Structures.Presentation;

/// <summary>
/// The hologram of what a click would place: one ghost per mirror copy, coloured by whether it
/// can go there, its front marked when it has one (where its display and bay go, to face into a room),
/// each face of it that seals framed, plus an outline round the block under the crosshair. Ghosts glide to a new
/// cell in a few milliseconds and pop slightly, so the preview feels snappy without jumping.
/// </summary>
public partial class GhostPreview : Node3D
{
    public static readonly Color Valid = new(0.45f, 1f, 0.88f);
    public static readonly Color Invalid = new(1f, 0.28f, 0.22f);
    public static readonly Color Warning = new(1f, 0.74f, 0.22f);
    /// <summary>The frame on each face of the held part that seals.</summary>
    public static readonly Color Sealing = new(0.55f, 0.82f, 1f);

    const float Glide = 38f, PopScale = 0.1f;

    readonly List<Ghost> _ghosts = new();
    readonly List<MeshInstance3D> _blocked = new();
    readonly Dictionary<string, ArrayMesh> _meshes = new();
    readonly Dictionary<Color, ShaderMaterial> _materials = new();
    MeshInstance3D _outline;
    ShaderMaterial _outlineMaterial, _frontMaterial, _sealMaterial;

    sealed class Ghost
    {
        public MeshInstance3D Node, Front, Seal;
        public Transform3D Target;
        public Int3 Cell;
        public string MeshKey;
        public float Pop;
    }

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // moved every frame, not every tick
        _outlineMaterial = BlockMaterials.Ghost(Colors.White, fill: 0f);
        _frontMaterial = BlockMaterials.Ghost(Colors.White, fill: 0.45f);
        _sealMaterial = BlockMaterials.Ghost(Sealing, fill: 0f);
        _outline = new MeshInstance3D { Name = "Outline", MaterialOverride = _outlineMaterial, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_outline);
    }

    /// <summary>Shows a ghost for each copy, in the frame of the structure it would join.</summary>
    public void ShowGhosts(Transform3D frame, Structure s, IReadOnlyList<(Int3 cell, Block block, Color tint)> copies)
    {
        while (_ghosts.Count < copies.Count)
        {
            var node = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            var front = new MeshInstance3D { MaterialOverride = _frontMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            var seal = new MeshInstance3D { MaterialOverride = _sealMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            node.AddChild(front);
            node.AddChild(seal);
            AddChild(node);
            _ghosts.Add(new Ghost { Node = node, Front = front, Seal = seal });
        }
        float size = s.Grid.CellSize;
        for (int i = 0; i < _ghosts.Count; i++)
        {
            Ghost g = _ghosts[i];
            if (i >= copies.Count)
            {
                g.Node.Visible = false;
                continue;
            }
            var (cell, block, tint) = copies[i];
            string key = $"{s.Grid.Id}:{block.Type}:{block.Shape}:{block.Rot}:{(int)block.Flags}{FeetOf(s, block, cell)}";
            if (g.MeshKey != key)
            {
                g.Node.Mesh = MeshFor(s, block, key, cell);
                g.Front.Mesh = FrontFor(s, block, key);
                g.Seal.Mesh = SealFor(s, block, key);
                g.MeshKey = key;
                g.Pop = 1f;
            }
            g.Node.MaterialOverride = MaterialFor(tint);
            g.Target = frame * new Transform3D(Basis.Identity, new Vector3(cell.X, cell.Y, cell.Z) * size);
            if (!g.Node.Visible || g.Target.Origin.DistanceTo(g.Node.GlobalTransform.Origin) > size * 6f)
            {
                g.Node.GlobalTransform = g.Target; // appear in place, don't fly in from far away
                g.Pop = 1f;
            }
            else if (g.Cell != cell) g.Pop = 1f;
            g.Cell = cell;
            g.Node.Visible = true;
        }
    }

    /// <summary>The box of each ghost shown, in the frame it comes to rest in.</summary>
    public IEnumerable<(Transform3D Frame, Aabb Box)> Shown() => _ghosts.Where(g => g.Node.Visible && g.Node.Mesh != null).Select(g => (g.Target, g.Node.Mesh.GetAabb()));

    /// <summary>Each ghost shown: its cell, and the frames on what of it seals, about that cell's middle (null when nothing does).</summary>
    public IEnumerable<(Int3 Cell, Mesh Frames)> Seals() => _ghosts.Where(g => g.Node.Visible).Select(g => (g.Cell, g.Seal.Mesh));

    public void HideGhosts()
    {
        foreach (Ghost g in _ghosts) g.Node.Visible = false;
        foreach (MeshInstance3D m in _blocked) m.Visible = false;
        HideArc();
    }

    public void HideArc()
    {
        if (_arc != null) _arc.Visible = false;
    }

    MeshInstance3D _arc;
    string _arcKey;

    /// <summary>
    /// A turret's arc shaded round the held one (owner, 12 Dec): a dome about its pivot, each bearing and pitch it can aim at clear
    /// of its own structure lit, each it can't red. Worked out again only when the structure, the cell or the turn changes.
    /// </summary>
    public void ShowArc(Transform3D frame, Structure s, Int3 anchor, Block block)
    {
        if (_arc == null)
        {
            var shade = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            AddChild(_arc = new MeshInstance3D { Name = "Arc", Mesh = new ImmediateMesh(), MaterialOverride = shade, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        string key = $"{s.Version}:{anchor}:{block.Type}:{block.Rot}";
        if (key != _arcKey)
        {
            _arcKey = key;
            var mesh = (ImmediateMesh)_arc.Mesh;
            mesh.ClearSurfaces();
            Aiming aim = Aiming.Of(s.LookOf(block)).Value;
            var arc = Arcs.Arc(s, anchor, block);
            Int3 size = Footprint.WorldSize(s.TypeOf(block), block.Rot);
            float r = 0.5f * System.Math.Max(size.X, System.Math.Max(size.Y, size.Z)) + 1.5f, cell = s.Grid.CellSize;
            Vector3 At(float yaw, float pitch)
            {
                var (from, dir) = Arcs.Line(s, anchor, block, aim, yaw, pitch);
                System.Numerics.Vector3 p = (from + dir * r) * cell;
                return new Vector3(p.X, p.Y, p.Z);
            }
            mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
            foreach (var (yaw, pitch, clear) in arc)
            {
                if (pitch + Arcs.Step > aim.Most + 1e-4f) continue;
                mesh.SurfaceSetColor(clear ? new Color(Valid, 0.22f) : new Color(Invalid, 0.4f));
                Vector3 a = At(yaw, pitch), b = At(yaw + Arcs.Step, pitch), c = At(yaw + Arcs.Step, pitch + Arcs.Step), d = At(yaw, pitch + Arcs.Step);
                foreach (Vector3 v in new[] { a, b, c, a, c, d }) mesh.SurfaceAddVertex(v);
            }
            mesh.SurfaceEnd();
        }
        _arc.GlobalTransform = frame;
        _arc.Visible = true;
    }

    /// <summary>A red cell wherever a block spanning several cells is blocked by something already there.</summary>
    public void ShowBlocked(Transform3D frame, Structure s, IReadOnlyList<Int3> cells)
    {
        ArrayMesh cube = OutlineCube(s);
        while (_blocked.Count < cells.Count)
        {
            var node = new MeshInstance3D { MaterialOverride = MaterialFor(Invalid), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
            AddChild(node);
            _blocked.Add(node);
        }
        float size = s.Grid.CellSize;
        for (int i = 0; i < _blocked.Count; i++)
        {
            _blocked[i].Visible = i < cells.Count;
            if (i >= cells.Count) continue;
            _blocked[i].Mesh = cube;
            _blocked[i].GlobalTransform = frame * new Transform3D(Basis.Identity.Scaled(Vector3.One * 1.04f), new Vector3(cells[i].X, cells[i].Y, cells[i].Z) * size);
        }
    }

    /// <summary>A wire outline round the block under the crosshair: all of it, when it spans several cells.</summary>
    public void ShowOutline(Transform3D frame, Structure s, Int3 cell, Color color)
    {
        _outline.Mesh = OutlineCube(s);
        _outlineMaterial.SetShaderParameter("tint", color);
        float size = s.Grid.CellSize;
        Vector3 centre = new(cell.X, cell.Y, cell.Z), extent = Vector3.One;
        if (s.TryGetBlock(cell, out Int3 anchor, out Block b))
        {
            System.Numerics.Vector3 c = s.CentreOf(anchor, b);
            Int3 w = Footprint.WorldSize(s.TypeOf(b), b.Rot);
            (centre, extent) = (new Vector3(c.X, c.Y, c.Z), new Vector3(w.X, w.Y, w.Z));
        }
        _outline.GlobalTransform = frame * new Transform3D(Basis.Identity.Scaled(extent * 1.03f), centre * size);
        _outline.Visible = true;
    }

    /// <summary>A cube from the mesher, so its UVs are in block units and the shader can find the edges.</summary>
    ArrayMesh OutlineCube(Structure s)
    {
        string key = $"outline:{s.Grid.Id}";
        if (!_meshes.TryGetValue(key, out ArrayMesh cube))
        {
            BlockType armour = null;
            foreach (BlockType t in s.Catalogue.Types)
                if (t != null && t.IsArmor && !t.Transparent) { armour = t; break; }
            _meshes[key] = cube = ChunkMesher.ToMesh(ChunkMesher.BuildSingle(s, Building.Make(s, armour)));
        }
        return cube;
    }

    public void HideOutline() => _outline.Visible = false;

    public override void _Process(double delta)
    {
        float t = 1f - Mathf.Exp(-Glide * (float)delta);
        foreach (Ghost g in _ghosts)
        {
            if (!g.Node.Visible) continue;
            g.Pop = Mathf.MoveToward(g.Pop, 0f, (float)delta * 9f);
            Vector3 origin = g.Node.GlobalTransform.Origin.Lerp(g.Target.Origin, t);
            float scale = 1f + PopScale * g.Pop * g.Pop;
            g.Node.GlobalTransform = new Transform3D(g.Target.Basis.Scaled(Vector3.One * scale), origin);
        }
    }

    /// <summary>Which feet a look on feet would stand on there, for its mesh's key; empty for any other.</summary>
    static string FeetOf(Structure s, Block block, Int3 at)
    {
        if (s.LookOf(block) is not { Feet.Length: > 0 } look) return "";
        var (stood, shown) = Feet.Stand(s, block, at, look, ulong.MaxValue);
        return $":{shown:x}:{stood.Trim}";
    }

    ArrayMesh MeshFor(Structure s, Block block, string key, Int3 at)
    {
        if (_meshes.TryGetValue(key, out ArrayMesh mesh)) return mesh;
        block.Hp = s.MaxHp(block);
        mesh = ChunkMesher.ToMesh(ChunkMesher.BuildSingle(s, block, at), displays: false);
        _meshes[key] = mesh;
        return mesh;
    }

    /// <summary>A bright panel just off the block's front face, inset from its edges; null when it has no front.</summary>
    ArrayMesh FrontFor(Structure s, Block block, string key)
    {
        BlockType t = s.TypeOf(block);
        if (t.Front is not Dir d) return null;
        if (_meshes.TryGetValue("front:" + key, out ArrayMesh mesh)) return mesh;
        float size = s.Grid.CellSize;
        System.Numerics.Vector3 n = Orientations.ToWorld(block.Rot, d).Normal() * 0.01f;
        Vector3 At(float u, float v)
        {
            System.Numerics.Vector3 p = s.PointOf(Int3.Zero, block, DeviceDetail.OnFace(d, u, v, 0.5f)) * size + n;
            return new Vector3(p.X, p.Y, p.Z);
        }
        const float e = 0.42f;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { At(-e, -e), At(e, -e), At(e, e), At(-e, e) };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }; // both ways round: it is seen from outside whatever the turn
        mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return _meshes["front:" + key] = mesh;
    }

    /// <summary>
    /// A frame just off each cell face of the block that seals while closed (its look's seal, cell by cell: a thruster's body
    /// framed, its nozzle not), the shader drawing a square's edges from its UVs; null when nothing of it seals.
    /// </summary>
    ArrayMesh SealFor(Structure s, Block block, string key)
    {
        if (_meshes.TryGetValue("seal:" + key, out ArrayMesh known)) return known;
        BlockType t = s.LookOf(block);
        float size = s.Grid.CellSize;
        System.Numerics.Vector3 cells = t.Size.ToVector3();
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var indices = new List<int>();
        const float e = 0.47f, off = 0.012f;
        foreach (Int3 c in Footprint.Cells(Int3.Zero, t, Orientations.Identity))
            foreach (Dir d in Dirs.All)
            {
                int seals = t.AirtightCells?[Footprint.CellIndex(t, c)] ?? t.AirtightFaces;
                if (Footprint.Contains(t, c + d.Vec()) || !BlockType.Has(seals, d)) continue;
                // The cell's face in the block's -0.5..0.5 box, turned with the block and stood a little off it.
                System.Numerics.Vector3 middle = (c.ToVector3() + System.Numerics.Vector3.One * 0.5f) / cells - System.Numerics.Vector3.One * 0.5f;
                System.Numerics.Vector3 n = Orientations.ToWorld(block.Rot, d).Normal() * off;
                Vector3 At(float u, float v)
                {
                    System.Numerics.Vector3 p = s.PointOf(Int3.Zero, block, middle + DeviceDetail.OnFace(d, u, v, 0.5f) / cells) * size + n;
                    return new Vector3(p.X, p.Y, p.Z);
                }
                int first = vertices.Count;
                vertices.AddRange(new[] { At(-e, -e), At(e, -e), At(e, e), At(-e, e) });
                uvs.AddRange(new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) });
                foreach (int i in new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }) indices.Add(first + i); // both ways round, as the front's
            }
        ArrayMesh mesh = null;
        if (indices.Count > 0)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
            mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }
        return _meshes["seal:" + key] = mesh;
    }

    ShaderMaterial MaterialFor(Color tint)
    {
        if (!_materials.TryGetValue(tint, out ShaderMaterial m))
            _materials[tint] = m = BlockMaterials.Ghost(tint);
        return m;
    }
}

/// <summary>Translucent planes showing where the mirror symmetry reflects, one colour per axis.</summary>
public partial class SymmetryPlanes : Node3D
{
    static readonly Color[] AxisColors = { new("ff6b2b"), new("ffd23f"), new("2ee6d6") };
    readonly MeshInstance3D[] _planes = new MeshInstance3D[3];

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        for (int a = 0; a < 3; a++)
        {
            var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = PlaneCode } };
            material.SetShaderParameter("tint", AxisColors[a]);
            _planes[a] = new MeshInstance3D
            {
                Mesh = new QuadMesh(),
                MaterialOverride = material,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(_planes[a]);
        }
    }

    static Shader _shader;

    /// <summary>Shows the active planes across the structure's bounds (plus a margin).</summary>
    public void Show(Transform3D frame, float cellSize, Symmetry sym, Int3 min, Int3 max)
    {
        for (int a = 0; a < 3; a++)
        {
            MeshInstance3D plane = _planes[a];
            plane.Visible = sym.On(a);
            if (!plane.Visible) continue;
            int u = (a + 1) % 3, v = (a + 2) % 3;
            const int margin = 3;
            float u0 = min[u] - margin - 0.5f, u1 = max[u] + margin + 0.5f, v0 = min[v] - margin - 0.5f, v1 = max[v] + margin + 0.5f;
            var centre = new Vector3();
            centre[a] = sym.Plane2(a) * 0.5f;
            centre[u] = (u0 + u1) * 0.5f;
            centre[v] = (v0 + v1) * 0.5f;
            var eu = new Vector3();
            eu[u] = 1;
            var ev = new Vector3();
            ev[v] = 1;
            var ea = new Vector3();
            ea[a] = 1;
            ((QuadMesh)plane.Mesh).Size = new Vector2(u1 - u0, v1 - v0) * cellSize;
            ((ShaderMaterial)plane.MaterialOverride).SetShaderParameter("cells", new Vector2(u1 - u0, v1 - v0));
            plane.GlobalTransform = frame * new Transform3D(new Basis(eu, ev, ea), centre * cellSize);
        }
    }

    public void HideAll()
    {
        foreach (MeshInstance3D p in _planes) p.Visible = false;
    }

    const string PlaneCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color = vec4(1.0);
uniform vec2 cells = vec2(10.0);
void fragment() {
    vec2 c = UV * cells;
    vec2 g = abs(fract(c + 0.5) - 0.5) / fwidth(c);
    float line = 1.0 - clamp(min(g.x, g.y) - 0.5, 0.0, 1.0);
    vec2 e = min(UV, 1.0 - UV) * cells;
    float fade = clamp(min(e.x, e.y) / 2.5, 0.0, 1.0);
    float shimmer = 0.5 + 0.5 * sin(TIME * 2.0 + (c.x + c.y) * 0.4);
    ALBEDO = tint.rgb;
    ALPHA = (0.13 + line * 0.55 + shimmer * 0.04) * fade;
}
";
}

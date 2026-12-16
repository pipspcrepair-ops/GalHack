using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using GalHack.Geometry;
using GalHack.Structures;
using NVec = System.Numerics.Vector3;

namespace GalHack.Structures.Presentation;

/// <summary>Vertex lists for one surface, ready to become an ArrayMesh surface.</summary>
public sealed class MeshBuffers
{
    public readonly List<Vector3> Vertices = new();
    public readonly List<Vector3> Normals = new();
    public readonly List<Color> Colors = new();
    public readonly List<Vector2> UVs = new();
    public readonly List<Vector2> UV2s = new();
    public readonly List<int> Indices = new();

    /// <summary>How dark each vertex is, 0 open to 1 cut off from the sky: left empty unless a game bakes it. See the opaque shader's AO.</summary>
    public readonly List<float> Dark = new();

    /// <summary>
    /// How each vertex moves, for the opaque shader (<see cref="PartMotion"/>): pivot and rate (a spin's radians a second, a slide's
    /// as minus), then axis or reach and phase, four floats a vertex each. Left empty until a moving piece comes; then every vertex has them.
    /// </summary>
    public readonly List<float> Move1 = new(), Move2 = new();

    /// <summary>The motion of the polygons being added, in the mesh's frame (see <see cref="Move1"/>), or null: still.</summary>
    public (System.Numerics.Vector4 A, System.Numerics.Vector4 B)? Moving;

    /// <summary>
    /// How its aimed pieces turn, in the mesh's frame, if it has any (<see cref="Aiming"/>): the pivot they turn through, the axis they yaw
    /// about (its block's up) and the axis they pitch about; the shader's <c>aim_pivot</c>, <c>aim_axis</c> and <c>pitch_axis</c>.
    /// </summary>
    public (Vector3 Pivot, Vector3 Up, Vector3 Across)? Aim;

    /// <summary>It is a door's leaf (<see cref="MotionKind.Leaf"/>), slid by how far open its door stands (<see cref="Structure.AjarAt"/>).</summary>
    public bool Leaf;

    /// <summary>The leaf's panes, drawn as glass and slid with it. Null: it has none.</summary>
    public MeshBuffers Panes;

    public int VertexCount => Vertices.Count;

    static readonly Vector3[] Rights = new Vector3[6], Ups = new Vector3[6];

    static MeshBuffers()
    {
        foreach (Dir d in Dirs.All)
        {
            // Seen from outside: up is +Y on walls and forward (-Z) on floors and roofs.
            Vector3 n = ToGodot(d.Normal());
            Vector3 up = d.Axis() == 1 ? Vector3.Forward : Vector3.Up;
            Rights[(int)d] = up.Cross(n);
            Ups[(int)d] = up;
        }
    }

    /// <summary>The way a face's UV runs across it, and up it, for a face slot.</summary>
    public static Vector3 Right(Dir slot) => Rights[(int)slot];
    public static Vector3 Up(Dir slot) => Ups[(int)slot];

    public void Clear()
    {
        Vertices.Clear();
        Normals.Clear();
        Colors.Clear();
        UVs.Clear();
        UV2s.Clear();
        Indices.Clear();
        Dark.Clear();
        Move1.Clear();
        Move2.Clear();
        Moving = null;
        Aim = null;
        Leaf = false;
        Panes = null;
    }

    /// <summary>
    /// Adds a convex polygon given in metres, counter-clockwise around <paramref name="normal"/>
    /// (it is flipped if not). Godot's front faces are clockwise, so the fan is emitted reversed.
    /// UV is the position on the face in block units, so patterns line up across blocks.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void AddPolygon(ReadOnlySpan<Vector3> points, Vector3 normal, Dir slot, float cellSize, in FaceLook look,
        ReadOnlySpan<Vector3> vertexNormals = default)
    {
        int start = Vertices.Count, count = points.Length;
        Vector3 right = Rights[(int)slot], up = Ups[(int)slot];
        Vector2 uv2 = new(look.Accent, look.Flags);
        float inv = 1f / cellSize;
        var half = new Vector3(0.5f, 0.5f, 0.5f);
        bool smooth = vertexNormals.Length > 0;
        // Room for the whole polygon at once, then plain writes: a holed face is a lot of small polygons.
        Span<Vector3> vertices = Grow(Vertices, count), normals = Grow(Normals, count);
        Span<Color> colors = Grow(Colors, count);
        Span<Vector2> uvs = Grow(UVs, count), uv2s = Grow(UV2s, count);
        for (int i = 0; i < count; i++)
        {
            Vector3 p = points[i];
            vertices[i] = p;
            normals[i] = smooth ? vertexNormals[i] : normal;
            colors[i] = look.Base;
            Vector3 c = p * inv + half;
            uvs[i] = new Vector2(c.Dot(right), c.Dot(up));
            uv2s[i] = uv2;
        }
        // The winding from the whole outline (its area vector), not its first three points: those can lie on one line.
        Vector3 area = Vector3.Zero;
        for (int i = 0; i < count; i++) area += points[i].Cross(points[(i + 1) % count]);
        bool ccw = area.Dot(normal) > 0;
        if (Moving != null || Move1.Count > 0)
        {
            // Still vertices before the first moving one move by nothing.
            if (Move1.Count < start * 4) { Grow(Move1, start * 4 - Move1.Count).Clear(); Grow(Move2, start * 4 - Move2.Count).Clear(); }
            var (a, b) = Moving ?? default;
            Span<float> m1 = Grow(Move1, count * 4), m2 = Grow(Move2, count * 4);
            for (int i = 0; i < count; i++)
            {
                (m1[4 * i], m1[4 * i + 1], m1[4 * i + 2], m1[4 * i + 3]) = (a.X, a.Y, a.Z, a.W);
                (m2[4 * i], m2[4 * i + 1], m2[4 * i + 2], m2[4 * i + 3]) = (b.X, b.Y, b.Z, b.W);
            }
        }
        Span<int> indices = Grow(Indices, (count - 2) * 3);
        for (int i = 1, n = 0; i + 1 < count; i++)
        {
            indices[n++] = start;
            indices[n++] = start + (ccw ? i + 1 : i);
            indices[n++] = start + (ccw ? i : i + 1);
        }
    }

    /// <summary>Lengthens a list by <paramref name="count"/> and hands back the new items to fill in.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Span<T> Grow<T>(List<T> list, int count)
    {
        int start = list.Count;
        CollectionsMarshal.SetCount(list, start + count);
        return CollectionsMarshal.AsSpan(list).Slice(start, count);
    }

    public Godot.Collections.Array ToArrays()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        // Straight from the lists' storage into Godot's packed arrays: one copy, not two.
        arrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Vertices));
        arrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Normals));
        arrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Colors));
        arrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CollectionsMarshal.AsSpan(UVs));
        arrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(CollectionsMarshal.AsSpan(UV2s));
        arrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Indices));
        if (Dark.Count == VertexCount) arrays[(int)Mesh.ArrayType.Custom0] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Dark));
        if (Moves)
        {
            arrays[(int)Mesh.ArrayType.Custom1] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Move1));
            arrays[(int)Mesh.ArrayType.Custom2] = Variant.CreateFrom(CollectionsMarshal.AsSpan(Move2));
        }
        return arrays;
    }

    bool Moves => Move1.Count == VertexCount * 4 && VertexCount > 0;

    /// <summary>The surface format flags these arrays need.</summary>
    public Mesh.ArrayFormat Format =>
        (Dark.Count == VertexCount ? (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift) : 0)
        | (Moves ? (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift
                                    | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom2Shift) : 0);

    public static Vector3 ToGodot(NVec v) => new(v.X, v.Y, v.Z);
}

/// <summary>How one face is drawn: base colour (sRGB), accent colour (0xRRGGBB) and the packed flags.</summary>
public readonly record struct FaceLook(Color Base, uint Accent, int Flags);

/// <summary>Everything one chunk produces: the opaque and glass surfaces and its collision shapes.</summary>
public sealed class ChunkMeshData
{
    public readonly MeshBuffers Opaque = new(), Glass = new();
    /// <summary>
    /// The pieces moved by their own block's state (<see cref="PartMotion.Own"/>: those that spin up and down, a turret's aimed
    /// head and barrels, and a door's leaf), a surface per block, by its anchor: each moves by its block's own clock and aim (the
    /// shader's <c>spool_clock</c>, for a leaf how far open its door stands, <c>aim_yaw</c> and <c>aim_pitch</c>, set per instance), so a presentation that runs them draws each as
    /// an instance of its own.
    /// </summary>
    public readonly Dictionary<Int3, MeshBuffers> Own = new();
    /// <summary>The doors among them that stand open.</summary>
    public readonly HashSet<Int3> Ajar = new();
    public readonly List<(Vector3 center, Vector3 size)> Boxes = new();
    public readonly List<Vector3[]> Hulls = new();

    /// <summary>Devices in this chunk so badly damaged they smoke and spark.</summary>
    public readonly List<Int3> Smoking = new();
    /// <summary>How long the last build spent keeping the rule against z-fighting (ms): what <see cref="ChunkMesher"/>'s cut costs.</summary>
    public double CutMs;

    public void Clear()
    {
        Opaque.Clear();
        Glass.Clear();
        Own.Clear();
        Ajar.Clear();
        Boxes.Clear();
        Hulls.Clear();
        Smoking.Clear();
    }
}

/// <summary>
/// Turns one 16³ chunk into a mesh and colliders. Cube blocks are greedy-meshed (coplanar faces
/// that look the same merge into one quad); every other shape and every component appends its
/// own polygons. Faces hidden by a neighbour's full opaque face are culled, across chunk edges
/// too. Colliders are boxes greedily merged in 3D, plus a convex hull per sloped block.
///
/// The chunk is first copied with a one-cell border into flat arrays, along with each block's
/// face masks from the catalogue, so the hot loops are plain array reads.
///
/// Damage is drawn from each block's health (<see cref="Damage.Bucket"/>). Scuffed cubes still
/// merge, and the shader marks them block by block. Dented and holed cube faces leave the greedy
/// pass and get real geometry of their own: a pushed-in pyramid, or a buckled ring around a hole
/// with the frame behind it. Each block's look comes from a hash of its cell and face, never from
/// how the faces happened to merge, so a remesh can't change it. The shader does the rest, for
/// every material and shape.
/// </summary>
public static class ChunkMesher
{
    const int S = Chunk.Size, P = S + 2;
    const int StrideY = P, StrideZ = P * P;
    const uint DarkColor = 0x23252e, FrameColor = 0x30333c, StrutColor = 0x565b66;

    /// <summary>How deep the frame sits behind a holed face, in cells.</summary>
    public const float FrameDepth = 0.34f;

    static readonly int[] Stride = { 1, StrideY, StrideZ };
    static readonly Basis[] Bases = new Basis[Orientations.Count];

    [ThreadStatic] static Block[] _pad;
    [ThreadStatic] static byte[] _occlude, _full, _damage;
    [ThreadStatic] static ushort[] _glass;
    [ThreadStatic] static bool[] _cube, _solid;
    [ThreadStatic] static long[] _mask;
    [ThreadStatic] static Vector3[] _poly, _normals;

    static ChunkMesher()
    {
        for (int o = 0; o < Orientations.Count; o++)
        {
            Mat3 m = Orientations.Matrix(o);
            Bases[o] = new Basis(MeshBuffers.ToGodot(m.X.ToVector3()), MeshBuffers.ToGodot(m.Y.ToVector3()), MeshBuffers.ToGodot(m.Z.ToVector3()));
        }
    }

    static int Pad(int x, int y, int z) => (x + 1) + P * ((y + 1) + P * (z + 1));

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static ChunkMeshData Build(Structure s, Int3 chunk, ChunkMeshData data = null, bool colliders = true)
    {
        data ??= new ChunkMeshData();
        data.Clear();
        if (_pad == null)
        {
            _pad = new Block[P * P * P];
            _occlude = new byte[P * P * P];
            _full = new byte[P * P * P];
            _damage = new byte[P * P * P];
            _glass = new ushort[P * P * P];
            _cube = new bool[P * P * P];
            _solid = new bool[S * S * S];
            _mask = new long[S * S];
            _poly = new Vector3[64];
            _normals = new Vector3[64];
        }

        Catalogue cat = s.Catalogue;
        Int3 origin = Structure.ChunkOrigin(chunk);
        s.Chunks.TryGetValue(chunk, out Chunk own);
        if (own == null) return data;

        for (int z = -1; z <= S; z++)
            for (int y = -1; y <= S; y++)
                for (int x = -1; x <= S; x++)
                {
                    int i = Pad(x, y, z);
                    bool inside = x >= 0 && y >= 0 && z >= 0 && x < S && y < S && z < S;
                    Block b;
                    if (inside) b = own.Cells[Chunk.Index(x, y, z)];
                    else s.TryGet(origin + new Int3(x, y, z), out b);
                    _pad[i] = b;
                    if (b.IsEmpty)
                    {
                        _occlude[i] = _full[i] = 0;
                        _glass[i] = 0;
                        _cube[i] = false;
                        continue;
                    }
                    BlockType t = cat.Types[b.Type];
                    _occlude[i] = cat.OccludeMask(b);
                    _full[i] = cat.FullMask(b);
                    _glass[i] = t.Transparent ? b.Type : (ushort)0;
                    _cube[i] = t.IsArmor && cat.Shapes[b.Shape].IsCube;
                    _damage[i] = inside ? (byte)Damage.Bucket(b.Hp, cat.MaxHp(b)) : (byte)0;
                }

        float size = s.Grid.CellSize;
        GreedyCubes(s, origin, size, data);
        // The block grid's faces first (cubes, then shaped blocks: none reaches out of its cell, so none lies on another's), then the devices'.
        Parts(s, origin, size, data, armour: true);
        int grid = data.Opaque.Indices.Count;
        Parts(s, origin, size, data, armour: false);
        long cutFrom = System.Diagnostics.Stopwatch.GetTimestamp();
        Cut(s, origin, size, data.Opaque, grid);
        data.CutMs = System.Diagnostics.Stopwatch.GetElapsedTime(cutFrom).TotalMilliseconds;
        if (colliders) Colliders(s, origin, size, data);
        return data;
    }

    /// <summary>One block on its own, with nothing culled: the ghost preview.</summary>
    public static ChunkMeshData BuildSingle(Structure s, Block block)
    {
        var scratch = new Structure(s.Catalogue);
        foreach (Dir d in Dirs.All)
            if (block.Paint[d] != 0) block.Paint[d] = scratch.Palette.Intern(s.Palette[block.Paint[d]]);
        scratch.Set(Int3.Zero, block);
        return Build(scratch, Int3.Zero);
    }

    /// <summary>True if the face of the block at pad index <paramref name="i"/> towards <paramref name="d"/> is hidden by its neighbour.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static bool Hidden(int i, Dir d, int n)
    {
        int back = 1 << ((int)d ^ 1);
        if ((_occlude[n] & back) != 0) return true;
        // Glass against the same glass: no inner panes.
        return _glass[i] != 0 && _glass[n] == _glass[i] && (_full[n] & back) != 0;
    }

    // ---- Cubes ---------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void GreedyCubes(Structure s, Int3 origin, float size, ChunkMeshData data)
    {
        Span<Vector3> quad = stackalloc Vector3[4];
        int base0 = Pad(0, 0, 0);
        foreach (Dir d in Dirs.All)
        {
            int a = d.Axis(), u = (a + 1) % 3, v = (a + 2) % 3;
            int sa = Stride[a], su = Stride[u], sv = Stride[v];
            int toNeighbour = d.Sign() * sa;
            Vector3 normal = MeshBuffers.ToGodot(d.Normal());
            for (int k = 0; k < S; k++)
            {
                bool anyFace = false;
                for (int j = 0; j < S; j++)
                {
                    int row = base0 + k * sa + j * sv;
                    for (int i = 0; i < S; i++)
                    {
                        int c = row + i * su;
                        long key = 0;
                        if (_cube[c] && !Hidden(c, d, c + toNeighbour))
                        {
                            ref Block b = ref _pad[c];
                            if (_damage[c] >= 2 && _glass[c] == 0)
                            {
                                DamagedFace(s, data, origin, c, d, a, u, v, i, j, k, size, normal);
                                _mask[i + j * S] = 0;
                                continue;
                            }
                            key = 1 + b.Type + ((long)b.Paint[d] << 16) + ((long)_damage[c] << 32);
                            anyFace = true;
                        }
                        _mask[i + j * S] = key;
                    }
                }
                if (!anyFace) continue;

                for (int j = 0; j < S; j++)
                    for (int i = 0; i < S;)
                    {
                        long key = _mask[i + j * S];
                        if (key == 0) { i++; continue; }
                        int w = 1;
                        while (i + w < S && _mask[i + w + j * S] == key) w++;
                        int h = 1;
                        while (j + h < S)
                        {
                            bool same = true;
                            for (int x = 0; x < w && same; x++) same = _mask[i + x + (j + h) * S] == key;
                            if (!same) break;
                            h++;
                        }
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++) _mask[i + x + (j + y) * S] = 0;

                        int c = base0 + k * sa + i * su + j * sv;
                        float plane = origin[a] + k + d.Sign() * 0.5f;
                        float u0 = origin[u] + i - 0.5f, u1 = u0 + w, v0 = origin[v] + j - 0.5f, v1 = v0 + h;
                        quad[0] = Corner(a, u, v, plane, u0, v0) * size;
                        quad[1] = Corner(a, u, v, plane, u1, v0) * size;
                        quad[2] = Corner(a, u, v, plane, u1, v1) * size;
                        quad[3] = Corner(a, u, v, plane, u0, v1) * size;
                        (_glass[c] != 0 ? data.Glass : data.Opaque)
                            .AddPolygon(quad, normal, d, size, Look(s, _pad[c], d, PartStyle.Body, _damage[c]));
                        i += w;
                    }
            }
        }
    }

    // ---- Damaged faces --------------------------------------------------------------------

    /// <summary>A hash of one block's face: the same for that face however its neighbours mesh.</summary>
    public static uint FaceSeed(Int3 cell, Dir d)
    {
        uint h = unchecked((uint)cell.X * 73856093u ^ (uint)cell.Y * 19349663u ^ (uint)cell.Z * 83492791u ^ ((uint)d + 1u) * 2654435761u);
        h ^= h >> 15;
        h = unchecked(h * 2246822519u);
        return h ^ (h >> 13);
    }

    static float Next(ref uint h)
    {
        h = unchecked(h * 1664525u + 1013904223u);
        return ((h >> 8) & 0xffff) / 65536f;
    }

    /// <summary>The shader's per-block seed, in the colour's alpha. Under 1, which means "work it out from the position" (merged faces).</summary>
    static Color WithSeed(Color c, uint h) => new(c.R, c.G, c.B, (h & 0x7f) / 128f);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void DamagedFace(Structure s, ChunkMeshData data, Int3 origin, int c, Dir d, int a, int u, int v, int i, int j, int k, float size, Vector3 normal)
    {
        Int3 step = Int3.Zero.With(a, k).With(u, i).With(v, j);
        uint h = FaceSeed(origin + step, d);
        var f = new FaceFrame(a, u, v, origin[a] + k + d.Sign() * 0.5f, origin[u] + i - 0.5f, origin[v] + j - 0.5f, d.Sign(), size);
        if (_damage[c] == 2) DentedFace(s, data.Opaque, f, c, d, h, normal);
        else HoledFace(s, data.Opaque, f, c, d, h, normal);
    }

    /// <summary>A cell face's own coordinates: across it 0 to 1 each way, and depth into the block.</summary>
    readonly record struct FaceFrame(int A, int U, int V, float Plane, float U0, float V0, int Sign, float Size)
    {
        public Vector3 At(float s, float t, float depth) => Corner(A, U, V, Plane - Sign * depth, U0 + s, V0 + t) * Size;
    }

    /// <summary>Cracked and dented: the rim stays flush with its neighbours, and the middle is pushed in off-centre.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void DentedFace(Structure s, MeshBuffers m, in FaceFrame f, int c, Dir d, uint h, Vector3 normal)
    {
        FaceLook look = Look(s, _pad[c], d, PartStyle.Body, 2);
        look = look with { Base = WithSeed(look.Base, h) };
        Vector3 p0 = f.At(0, 0, 0), p1 = f.At(1, 0, 0), p2 = f.At(1, 1, 0), p3 = f.At(0, 1, 0);
        float across = Next(ref h), along = Next(ref h), depth = 0.07f + 0.09f * Next(ref h);
        Vector3 dent = f.At(0.3f + 0.4f * across, 0.3f + 0.4f * along, depth);
        Tri(m, p0, p1, dent, normal, d, f.Size, look);
        Tri(m, p1, p2, dent, normal, d, f.Size, look);
        Tri(m, p2, p3, dent, normal, d, f.Size, look);
        Tri(m, p3, p0, dent, normal, d, f.Size, look);
    }

    /// <summary>
    /// Holed: the plate is torn open and bent inwards round the tear, and the block's frame shows
    /// behind it, recessed, with a strut across. The outer edge stays where it was, so nothing
    /// opens up against the neighbouring faces; only the look changes, never the collider.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void HoledFace(Structure s, MeshBuffers m, in FaceFrame f, int c, Dir d, uint h, Vector3 normal)
    {
        FaceLook plate = Look(s, _pad[c], d, PartStyle.Body, 3, holed: true);
        plate = plate with { Base = WithSeed(plate.Base, h) };
        FaceLook torn = new(WithSeed(Rgb(DarkColor), h), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, 3, false, 1, 0, false, DamageLook.Metal, true));
        // Not polished: it would mirror the sky down the hole.
        var frame = new FaceLook(Rgb(FrameColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Plates, 0, false, 0, 0, false, DamageLook.Metal, false));
        var strut = new FaceLook(Rgb(StrutColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, 0, false, 0, 0, false, DamageLook.Metal, false));

        // The tear: a lopsided four-sided hole, each corner its own way off a rough rectangle.
        float s0 = 0.14f + 0.14f * Next(ref h), s1 = 0.72f + 0.14f * Next(ref h);
        float t0 = 0.14f + 0.14f * Next(ref h), t1 = 0.72f + 0.14f * Next(ref h);
        Span<Vector2> hole = stackalloc Vector2[4];
        hole[0] = new Vector2(s0 + 0.08f * Next(ref h), t0 + 0.08f * Next(ref h));
        hole[1] = new Vector2(s1 - 0.08f * Next(ref h), t0 + 0.08f * Next(ref h));
        hole[2] = new Vector2(s1 - 0.08f * Next(ref h), t1 - 0.08f * Next(ref h));
        hole[3] = new Vector2(s0 + 0.08f * Next(ref h), t1 - 0.08f * Next(ref h));

        Span<Vector3> outer = stackalloc Vector3[4], rim = stackalloc Vector3[4], back = stackalloc Vector3[4];
        outer[0] = f.At(0, 0, 0);
        outer[1] = f.At(1, 0, 0);
        outer[2] = f.At(1, 1, 0);
        outer[3] = f.At(0, 1, 0);
        for (int n = 0; n < 4; n++)
        {
            rim[n] = f.At(hole[n].X, hole[n].Y, 0.05f + 0.13f * Next(ref h));
            back[n] = f.At(hole[n].X, hole[n].Y, FrameDepth);
        }

        Vector3 middle = (back[0] + back[1] + back[2] + back[3]) * 0.25f;
        Span<Vector3> quad = stackalloc Vector3[4];
        for (int n = 0; n < 4; n++)
        {
            int m1 = (n + 1) & 3;
            // The bent plate, two facets to a side: it creases as it folds in.
            Tri(m, outer[n], outer[m1], rim[m1], normal, d, f.Size, plate);
            Tri(m, outer[n], rim[m1], rim[n], normal, d, f.Size, plate);
            // The torn edge of the plate, down to the frame, facing into the hole.
            Vector3 inwards = (middle - (back[n] + back[m1]) * 0.5f).Normalized();
            quad[0] = rim[n];
            quad[1] = rim[m1];
            quad[2] = back[m1];
            quad[3] = back[n];
            m.AddPolygon(quad, inwards, d, f.Size, torn);
        }

        m.AddPolygon(back, normal, d, f.Size, frame);

        // The struts: one each way across the hole, standing proud of the frame.
        float sa = MathF.Max(hole[0].X, hole[3].X), sb = MathF.Min(hole[1].X, hole[2].X);
        float ta = MathF.Max(hole[0].Y, hole[1].Y), tb = MathF.Min(hole[2].Y, hole[3].Y);
        float sm = (sa + sb) * 0.5f, tm = (ta + tb) * 0.5f, depth = FrameDepth - 0.07f;
        const float W = 0.035f;
        quad[0] = f.At(sa, tm - W, depth);
        quad[1] = f.At(sb, tm - W, depth);
        quad[2] = f.At(sb, tm + W, depth);
        quad[3] = f.At(sa, tm + W, depth);
        m.AddPolygon(quad, normal, d, f.Size, strut);
        quad[0] = f.At(sm - W, ta, depth);
        quad[1] = f.At(sm + W, ta, depth);
        quad[2] = f.At(sm + W, tb, depth);
        quad[3] = f.At(sm - W, tb, depth);
        m.AddPolygon(quad, normal, d, f.Size, strut);
    }

    /// <summary>One flat-shaded triangle, facing the way of <paramref name="towards"/>: bent plates catch the light facet by facet.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Tri(MeshBuffers m, Vector3 a, Vector3 b, Vector3 c, Vector3 towards, Dir slot, float size, in FaceLook look)
    {
        Span<Vector3> points = stackalloc Vector3[3];
        points[0] = a;
        points[1] = b;
        points[2] = c;
        Vector3 n = (b - a).Cross(c - a).Normalized();
        if (n.Dot(towards) < 0f) n = -n;
        m.AddPolygon(points, n, slot, size, look);
    }

    static Vector3 Corner(int a, int u, int v, float pa, float pu, float pv)
    {
        var p = new Vector3();
        p[a] = pa;
        p[u] = pu;
        p[v] = pv;
        return p;
    }

    // ---- Shapes and components -----------------------------------------------------------

    /// <summary>The chunk's shaped blocks (<paramref name="armour"/>) or its components.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Parts(Structure s, Int3 origin, float size, ChunkMeshData data, bool armour)
    {
        Catalogue cat = s.Catalogue;
        for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int c = Pad(x, y, z);
                    Block b = _pad[c];
                    // A block spanning several cells is drawn whole from its anchor; its fillers draw nothing.
                    if (b.IsEmpty || _cube[c] || b.IsFiller) continue;
                    BlockType t = cat.Look(b);
                    if (t.IsArmor != armour) continue;
                    Vector3 centre = MeshBuffers.ToGodot((origin + new Int3(x, y, z)).ToVector3());
                    if (armour)
                    {
                        MeshBuffers target = t.Transparent ? data.Glass : data.Opaque;
                        AddShaped(s, b, c, centre, size, cat.Shapes[b.Shape], target);
                    }
                    else
                    {
                        if (_damage[c] == 3) data.Smoking.Add(origin + new Int3(x, y, z));
                        // Its parts, then its detail while the face it sits on shows, each as drawn (Drawn: cut within it).
                        int all = Math.Min(64, t.Parts.Count + t.Detail.Count);
                        ulong shown = 0;
                        for (int k = 0; k < all; k++)
                        {
                            Part part = k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count];
                            if (!part.DrawnOn(b) || part.Mount is Dir mount && FaceHidden(s, b, c, centre, Orientations.ToWorld(b.Rot, mount))) continue;
                            shown |= 1UL << k;
                        }
                        if (t.IsDoor && b.Open) data.Ajar.Add(origin + new Int3(x, y, z));
                        Polygon[][] drawn = Drawn(t, shown);
                        for (int k = 0; k < all; k++)
                        {
                            if ((shown & (1UL << k)) == 0) continue;
                            Part part = k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count];
                            bool leaf = part.Motion is { Kind: MotionKind.Leaf };
                            MeshBuffers target = part.Style == PartStyle.Glass && !leaf ? data.Glass
                                : part.Motion is { Own: true } ? data.Own.TryGetValue(origin + new Int3(x, y, z), out MeshBuffers own) ? own : data.Own[origin + new Int3(x, y, z)] = new MeshBuffers()
                                : data.Opaque;
                            target.Leaf |= leaf;
                            if (leaf && part.Style == PartStyle.Glass) target = target.Panes ??= new MeshBuffers();
                            foreach (Polygon poly in drawn[k])
                                AddPart(s, b, c, centre, size, poly, part, target);
                        }
                    }
                }
    }

    /// <summary>
    /// A device's parts and details as drawn when these show (a bit each, parts first), through the one rule against
    /// z-fighting (<see cref="Coplanar.Cut"/>): where one lies on another the face underneath is cut. Worked out once for
    /// each set that shows, in the block's own frame (stretched over its cells as it is drawn), and kept on the type, so
    /// a chunk's rebuild pays nothing for it; <see cref="Cut"/> then takes only what lies across a cell's face. A display's
    /// window (<see cref="Part.Window"/>) is never drawn: it only cuts what it lies on.
    /// </summary>
    internal static Polygon[][] Drawn(BlockType t, ulong shown)
    {
        lock (t.Drawn)
            if (t.Drawn.TryGetValue(shown, out Polygon[][] known)) return known;
        int all = Math.Min(64, t.Parts.Count + t.Detail.Count);
        Part PartAt(int k) => k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count];
        var cutOf = new Dictionary<(int, int), List<(int Tri, List<Coplanar.Piece> Pieces)>>();
        // Pieces that move together are cut against each other only: a still face is never cut by a rotor that turns over it.
        foreach (var group in Enumerable.Range(0, all).Where(k => (shown & (1UL << k)) != 0 && PartAt(k).Style != PartStyle.Glass) // glass blends: it never fights
                     .GroupBy(k => PartAt(k).Motion is PartMotion m && m.Kind != MotionKind.Pulse ? m : (PartMotion?)null))
        {
            var faces = new List<Coplanar.Face>();
            var part = new List<int>();
            var from = new List<(int Part, int Poly, int Tri)>();
            var window = new List<bool>();
            foreach (int k in group)
            {
                Part p = PartAt(k);
                for (int q = 0; q < p.Polygons.Count; q++)
                {
                    NVec[] pts = p.Polygons[q].Points;
                    NVec At(int i) => t.Multi ? Footprint.PartPoint(t, pts[i]) : pts[i];
                    for (int i = 1; i + 1 < pts.Length; i++)
                    {
                        faces.Add(new Coplanar.Face(At(0), At(i), At(i + 1), p.Polygons[q].Normal, k, k));
                        part.Add(faces.Count - 1); // a polygon's triangle is its own part: one part may lay faces on its own
                        from.Add((k, q, i));
                        window.Add(p.Window);
                    }
                }
            }
            foreach (var (f, pieces) in Coplanar.Cut(faces, part, flush: window))
            {
                var (k, q, i) = from[f];
                if (!cutOf.TryGetValue((k, q), out var list)) cutOf[(k, q)] = list = new();
                list.Add((i, pieces));
            }
        }
        var drawn = new Polygon[all][];
        for (int k = 0; k < all; k++)
        {
            List<Polygon> polys = PartAt(k).Polygons;
            var res = new List<Polygon>(polys.Count);
            for (int q = 0; q < polys.Count; q++)
            {
                Polygon poly = polys[q];
                if (!cutOf.TryGetValue((k, q), out var tris)) { res.Add(poly); continue; }
                // The polygon as its fan of triangles, each cut one as its pieces.
                for (int i = 1; i + 1 < poly.Points.Length; i++)
                {
                    int at = tris.FindIndex(x => x.Tri == i);
                    if (at < 0) { res.Add(Piece(poly, i, NVec.UnitX, NVec.UnitY, NVec.UnitZ)); continue; }
                    foreach (Coplanar.Piece pc in tris[at].Pieces) res.Add(Piece(poly, i, pc.A, pc.B, pc.C));
                }
            }
            drawn[k] = PartAt(k).Window ? Array.Empty<Polygon>() : res.ToArray();
        }
        lock (t.Drawn) t.Drawn[shown] = drawn;
        return drawn;
    }

    /// <summary>A piece of a polygon's fan triangle (0, i, i + 1): three points given by their weights on its corners, normals blended alike.</summary>
    static Polygon Piece(Polygon of, int i, NVec a, NVec b, NVec c)
    {
        static NVec Blend(NVec[] v, int i, NVec w) => v[0] * w.X + v[i] * w.Y + v[i + 1] * w.Z;
        return new()
        {
            Points = new[] { Blend(of.Points, i, a), Blend(of.Points, i, b), Blend(of.Points, i, c) },
            Normal = of.Normal,
            Boundary = of.Boundary,
            Normals = of.Normals == null ? null : new[] { NVec.Normalize(Blend(of.Normals, i, a)), NVec.Normalize(Blend(of.Normals, i, b)), NVec.Normalize(Blend(of.Normals, i, c)) },
        };
    }

    /// <summary>
    /// The chunk's opaque faces through the one rule against z-fighting (<see cref="Coplanar.Cut"/>): whatever lies on a
    /// face (a device's plate on its body, a foot or flange on the next block's face) is cut into it. A part is what
    /// shares vertices (a polygon); the block grid's faces (cubes' and shaped blocks', none reaching out of its cell), the
    /// first <paramref name="cubes"/> indices, never lie on one another, so only a device's face can lie on one. The devices the chunks round it draw that reach into it (<see cref="Neighbours"/>) cut its faces too, so a chunk's
    /// edge is no seam in the rule; they are drawn there. A device is cut within itself once for its type (<see cref="Drawn"/>):
    /// here only its faces lying in a cell's face are tried, against the grid's faces round them and the neighbours'.
    /// Glass blends: it is drawn apart and never fights.
    /// </summary>
    static void Cut(Structure s, Int3 origin, float size, MeshBuffers m, int cubes)
    {
        MeshBuffers near = _near ??= new MeshBuffers();
        Neighbours(s, origin, size, near);
        int tris = m.Indices.Count / 3;
        if (tris * 3 == cubes && near.Indices.Count == 0) return;
        // The cells round every device face, its own or a neighbour's: a cube's face is tried only where it meets one.
        var cells = new HashSet<(int, int, int)>();
        bool Cells(Vector3 a, Vector3 b, Vector3 c, bool mark)
        {
            var pad = new Vector3(0.01f, 0.01f, 0.01f);
            Vector3 lo = a.Min(b).Min(c) / size - pad, hi = a.Max(b).Max(c) / size + pad;
            for (int x = (int)MathF.Floor(lo.X); x <= (int)MathF.Floor(hi.X); x++)
                for (int y = (int)MathF.Floor(lo.Y); y <= (int)MathF.Floor(hi.Y); y++)
                    for (int z = (int)MathF.Floor(lo.Z); z <= (int)MathF.Floor(hi.Z); z++)
                        if (mark) cells.Add((x, y, z));
                        else if (cells.Contains((x, y, z))) return true;
            return false;
        }
        Vector3 V(MeshBuffers b, int t, int k) => b.Vertices[b.Indices[t * 3 + k]];
        // A device's faces lie on one another's only within it, and that is cut already (Drawn): here only a face lying in a
        // cell's face can lie on another block's.
        bool Edge(MeshBuffers b, int t) => OnCellFace(V(b, t, 0), (V(b, t, 1) - V(b, t, 0)).Cross(V(b, t, 2) - V(b, t, 0)), size);
        var edges = new List<int>();
        for (int t = cubes / 3; t < tris; t++) if (Edge(m, t)) { edges.Add(t); Cells(V(m, t, 0), V(m, t, 1), V(m, t, 2), true); }
        var theirs = new List<int>();
        for (int t = 0; t < near.Indices.Count / 3; t++) if (Edge(near, t)) { theirs.Add(t); Cells(V(near, t, 0), V(near, t, 1), V(near, t, 2), true); }
        if (cells.Count == 0) return;
        // A polygon is a part: its fan starts at its first vertex, its own.
        int parts = m.VertexCount;
        var faces = new List<Coplanar.Face>();
        var part = new List<int>();
        var grid = new List<bool>();
        var tri = new List<int>(); // each face's triangle here (-1: a neighbour's, drawn there)
        void Add(MeshBuffers b, int t, int p, bool cube, int at)
        {
            int i0 = b.Indices[t * 3], i1 = b.Indices[t * 3 + 1], i2 = b.Indices[t * 3 + 2];
            Vector2 uv2 = b.UV2s[i0];
            System.Numerics.Vector4 K(int i) => new(b.Colors[i].R, b.Colors[i].G, b.Colors[i].B, b.Colors[i].A);
            faces.Add(new Coplanar.Face(ToN(b.Vertices[i0]), ToN(b.Vertices[i1]), ToN(b.Vertices[i2]), ToN(b.Normals[i0] + b.Normals[i1] + b.Normals[i2]),
                Coplanar.Look(HashCode.Combine(uv2.X, uv2.Y), K(i0), K(i1), K(i2)), 0));
            part.Add(p);
            grid.Add(cube);
            tri.Add(at);
        }
        for (int t = 0; t < cubes / 3; t++)
            if (Edge(m, t) && Cells(V(m, t, 0), V(m, t, 1), V(m, t, 2), false)) Add(m, t, m.Indices[t * 3], true, t);
        foreach (int t in edges) Add(m, t, m.Indices[t * 3], false, t);
        foreach (int t in theirs) Add(near, t, parts + near.Indices[t * 3], false, -1);
        Dictionary<int, List<Coplanar.Piece>> cuts = Coplanar.Cut(faces, part, grid);
        var mine = new Dictionary<int, List<Coplanar.Piece>>();
        foreach (var (f, pieces) in cuts)
            if (tri[f] >= 0) mine[tri[f]] = pieces;
        if (mine.Count == 0) return;
        Coplanar.Rewrite(m.Indices, mine, (a, b, c, w) =>
        {
            m.Vertices.Add(m.Vertices[a] * w.X + m.Vertices[b] * w.Y + m.Vertices[c] * w.Z);
            m.Normals.Add((m.Normals[a] * w.X + m.Normals[b] * w.Y + m.Normals[c] * w.Z).Normalized());
            m.Colors.Add(m.Colors[a] * w.X + m.Colors[b] * w.Y + m.Colors[c] * w.Z);
            m.UVs.Add(m.UVs[a] * w.X + m.UVs[b] * w.Y + m.UVs[c] * w.Z);
            m.UV2s.Add(m.UV2s[a]); // a face's pattern and accent, not a measure
            return m.VertexCount - 1;
        });
    }

    /// <summary>Whether a face through <paramref name="at"/> facing <paramref name="normal"/> lies in a cell's face, where another block's face may lie.</summary>
    static bool OnCellFace(Vector3 at, Vector3 normal, float size)
    {
        float l = normal.Length() * 0.999f;
        int axis = MathF.Abs(normal.X) > l ? 0 : MathF.Abs(normal.Y) > l ? 1 : MathF.Abs(normal.Z) > l ? 2 : -1;
        if (axis < 0) return false;
        float c = at[axis] / size + 0.5f;
        return MathF.Abs(c - MathF.Round(c)) * size <= Coplanar.Laid;
    }

    [ThreadStatic] static MeshBuffers _near;

    /// <summary>
    /// The opaque polygons of the devices the chunks round this one draw that reach into it (one on its border, a big one
    /// anchored outside it), where they are drawn: what they lie on here is cut by them as by its own devices.
    /// </summary>
    static void Neighbours(Structure s, Int3 origin, float size, MeshBuffers into)
    {
        into.Clear();
        Catalogue cat = s.Catalogue;
        HashSet<Int3> seen = null;
        for (int z = -1; z <= S; z++)
            for (int y = -1; y <= S; y++)
                for (int x = -1; x <= S; x++)
                {
                    Block b = _pad[Pad(x, y, z)];
                    if (b.IsEmpty || cat.Types[b.Type].IsArmor) continue;
                    Int3 cell = origin + new Int3(x, y, z);
                    Int3 anchor = b.IsFiller ? cell + b.ToAnchor : cell, rel = anchor - origin;
                    if (rel.X >= 0 && rel.Y >= 0 && rel.Z >= 0 && rel.X < S && rel.Y < S && rel.Z < S) continue; // drawn here
                    if (!(seen ??= new HashSet<Int3>()).Add(anchor)) continue;
                    if (b.IsFiller && !s.TryGet(anchor, out b)) continue;
                    BlockType t = cat.Look(b);
                    Vector3 centre = MeshBuffers.ToGodot(anchor.ToVector3());
                    Basis basis = Bases[b.Rot];
                    Block a = b;
                    Span<sbyte> shut = stackalloc sbyte[6] { -1, -1, -1, -1, -1, -1 }; // each side asked once
                    bool Shut(Dir local, Span<sbyte> known)
                    {
                        if (known[(int)local] >= 0) return known[(int)local] == 1;
                        Dir world = Orientations.ToWorld(a.Rot, local);
                        int back = 1 << ((int)world ^ 1);
                        bool hidden = t.Multi ? FaceHidden(s, a, -1, centre, world) : s.TryGet(anchor + world.Vec(), out Block n) && (cat.OccludeMask(n) & back) != 0;
                        known[(int)local] = (sbyte)(hidden ? 1 : 0);
                        return hidden;
                    }
                    for (int k = 0; k < t.Parts.Count + t.Detail.Count; k++)
                    {
                        Part part = k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count];
                        if (!part.Shows(b) || part.Style == PartStyle.Glass || part.Window || part.Mount is Dir mount && Shut(mount, shut)) continue;
                        foreach (Polygon poly in part.Polygons)
                        {
                            for (int i = 0; i < poly.Points.Length; i++)
                                _poly[i] = (centre + basis * ToG(t.Multi ? Footprint.PartPoint(t, poly.Points[i]) : poly.Points[i])) * size;
                            if (!OnCellFace(_poly[0], basis * ToG(poly.Normal), size)) continue; // nothing here can lie on it
                            if (poly.Boundary is Dir local && Shut(local, shut)) continue;
                            into.AddPolygon(_poly.AsSpan(0, poly.Points.Length), basis * ToG(poly.Normal), Dir.PosX, size, new FaceLook(Colors.White, (uint)k, k));
                        }
                    }
                }
    }

    /// <summary>A shaped block, from its shape turned (<see cref="ShapeDef.TurnedTo"/>); each side's look and whether it is hidden are asked once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void AddShaped(Structure s, in Block b, int c, Vector3 centre, float size, ShapeDef shape, MeshBuffers target)
    {
        Span<sbyte> hidden = stackalloc sbyte[6] { -1, -1, -1, -1, -1, -1 };
        Span<FaceLook> looks = stackalloc FaceLook[6];
        int made = 0;
        foreach (ShapeDef.Turned poly in shape.TurnedTo(b.Rot))
        {
            if (poly.Boundary is Dir world)
            {
                if (hidden[(int)world] < 0) hidden[(int)world] = (sbyte)(FaceHidden(s, b, c, centre, world) ? 1 : 0);
                if (hidden[(int)world] == 1) continue;
            }
            int k = (int)poly.Slot;
            if ((made & (1 << k)) == 0)
            {
                looks[k] = Look(s, b, poly.Slot, PartStyle.Body, _damage[c]);
                // Every side of a shaped block carries its own seed: these faces never merge.
                if (_damage[c] > 0) looks[k] = looks[k] with { Base = WithSeed(looks[k].Base, FaceSeed(Int3.Round(ToN(centre)), poly.Slot)) };
                made |= 1 << k;
            }
            ReadOnlySpan<Vector3> points = MemoryMarshal.Cast<NVec, Vector3>(poly.Points.AsSpan());
            for (int i = 0; i < points.Length; i++) _poly[i] = (centre + points[i]) * size;
            target.AddPolygon(_poly.AsSpan(0, points.Length), ToG(poly.Normal), poly.Slot, size, looks[k],
                poly.Normals != null ? MemoryMarshal.Cast<NVec, Vector3>(poly.Normals.AsSpan()) : default);
        }
    }

    /// <summary>One polygon of one of a component's parts.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void AddPart(Structure s, in Block b, int c, Vector3 centre, float size, Polygon poly, Part part, MeshBuffers target)
    {
        PartStyle style = part.Style;
        Basis basis = Bases[b.Rot];
        BlockType bt = s.Catalogue.Types[b.Type];
        Dir slot;
        if (poly.Boundary is Dir local)
        {
            Dir world = Orientations.ToWorld(b.Rot, local);
            if (FaceHidden(s, b, c, centre, world)) return;
            slot = world;
        }
        else slot = Dirs.Closest(ToN(basis * ToG(poly.Normal)));

        // Shape points are System.Numerics vectors; the layout matches Godot's, so reinterpret instead of copying.
        ReadOnlySpan<Vector3> points = MemoryMarshal.Cast<NVec, Vector3>(poly.Points.AsSpan());
        for (int i = 0; i < points.Length; i++)
        {
            // A block spanning several cells stretches its parts over all of them (Footprint.PartPoint).
            Vector3 point = bt.Multi ? ToG(Footprint.PartPoint(bt, poly.Points[i])) : points[i];
            _poly[i] = (centre + basis * point) * size;
            if (poly.Normals != null) _normals[i] = (basis * ToG(poly.Normals[i])).Normalized();
        }
        Int3 cell = Int3.Round(ToN(centre));
        BlockType type = s.Catalogue.Types[b.Type];
        FaceLook look;
        if (style == PartStyle.Glow && type.IsLight) look = Look(s, b, slot, style, _damage[c], light: s.LightAt(cell));
        else if (style == PartStyle.Glow) look = StatusLook(type, part.Finish, _damage[c], cell, type.Switches && b.Off);
        else look = Look(s, b, slot, style, _damage[c]);
        if (part.Finish is PartFinish finish)
        {
            // Paint on a body face is the player's coat over the body's own finish: it wins. Every other piece keeps its finish.
            if (style != PartStyle.Body || b.Paint[slot] == 0) look = Finished(look, finish);
            if (finish.Symbol != DeviceSymbol.None) look = WithSymbol(look, finish.Symbol, _poly.AsSpan(0, points.Length), slot, size);
            if (finish.Sign is Sign paint) look = Signed(look, paint);
        }
        // Every polygon of a component carries its own seed: these faces never merge.
        // A device's lights share one, so a damaged one flickers as a whole.
        if (_damage[c] > 0) look = look with { Base = WithSeed(look.Base, FaceSeed(cell, style == PartStyle.Glow ? Dir.PosX : slot)) };
        target.Moving = part.Motion is PartMotion m && m.Kind != MotionKind.Pulse ? Moved(bt, m, centre, basis, size) : null;
        if (part.Motion is { AimedBy: > 0 } && target.Aim == null && Aiming.Of(s.LookOf(b)) is Aiming aim)
            target.Aim = ((centre + basis * ToG(bt.Multi ? Footprint.PartPoint(bt, aim.Pitch.Pivot) : aim.Pitch.Pivot)) * size,
                (basis * ToG(aim.Yaw.Axis)).Normalized(), (basis * ToG(aim.Pitch.Axis)).Normalized());
        target.AddPolygon(_poly.AsSpan(0, points.Length), basis * ToG(poly.Normal), slot, size, look,
            poly.Normals != null ? _normals.AsSpan(0, points.Length) : default);
        target.Moving = null;
        if (part.Finish?.Sign is Sign sign) Picture(sign, bt, poly, target);
    }

    /// <summary>A part's motion in the mesh's frame, as the shader takes it (<see cref="MeshBuffers.Move1"/>): stretched over the block's cells and turned with it.</summary>
    static (System.Numerics.Vector4, System.Numerics.Vector4) Moved(BlockType t, PartMotion m, Vector3 centre, Basis basis, float size)
    {
        NVec Stretch(NVec v) => t.Multi ? Footprint.PartPoint(t, v) - Footprint.PartPoint(t, NVec.Zero) : v;
        Vector3 pivot = (centre + basis * ToG(t.Multi ? Footprint.PartPoint(t, m.Pivot) : m.Pivot)) * size;
        // Past the aim marks: turned by its block's aim (once yawed, twice pitched too), after any motion of its own; past the
        // spool mark: on the part's own clock.
        float rate = m.AimedBy * BlockMaterials.AimMark + (m.Kind is MotionKind.Yaw or MotionKind.Pitch ? 0f : m.Rate + (m.Spool != null ? BlockMaterials.SpoolMark : 0f));
        if (m.Kind is MotionKind.Spin or MotionKind.Yaw or MotionKind.Pitch)
        {
            // A spin's axis is a direction: stretching never bends it off an axis the looks turn about.
            Vector3 axis = (basis * ToG(m.Axis)).Normalized();
            return (new(pivot.X, pivot.Y, pivot.Z, rate), new(axis.X, axis.Y, axis.Z, m.Phase));
        }
        Vector3 reach = basis * ToG(Stretch(m.Axis)) * size;
        // A leaf: past the leaf mark, its cell's size in place of a phase (its pattern is slid with it, in cells).
        if (m.Kind == MotionKind.Leaf) return (new(pivot.X, pivot.Y, pivot.Z, -BlockMaterials.LeafMark), new(reach.X, reach.Y, reach.Z, size));
        return (new(pivot.X, pivot.Y, pivot.Z, -rate), new(reach.X, reach.Y, reach.Z, m.Phase));
    }

    static Vector3 ToG(NVec v) => new(v.X, v.Y, v.Z);
    static NVec ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>
    /// True if the block's face towards <paramref name="world"/> is hidden. A block spanning several
    /// cells is read from the structure, since its far cells can lie beyond the chunk's one-cell
    /// border: that whole side is hidden only if every cell beyond it hides it.
    /// </summary>
    static bool FaceHidden(Structure s, in Block b, int c, Vector3 centre, Dir world)
    {
        Int3 step = world.Vec();
        if (!s.Catalogue.Types[b.Type].Multi) return Hidden(c, world, c + step.X + step.Y * StrideY + step.Z * StrideZ);
        Int3 anchor = Int3.Round(ToN(centre));
        int back = 1 << ((int)world ^ 1);
        foreach (Int3 cell in s.CellsOf(anchor, b))
        {
            if (!s.TryGet(cell + step, out Block n)) return false;
            if (cell + step + n.ToAnchor != anchor && (s.Catalogue.OccludeMask(n) & back) == 0) return false;
        }
        return true;
    }

    // ---- Appearance ----------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static FaceLook Look(Structure s, in Block b, Dir slot, PartStyle style, int damage, bool holed = false, LightSettings? light = null)
    {
        BlockType t = s.Catalogue.Types[b.Type];
        DamageLook wear = t.DamageLook;
        switch (style)
        {
            case PartStyle.Dark:
                return new FaceLook(Rgb(DarkColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 2, 0, false, wear, holed));
            case PartStyle.Accent:
                return new FaceLook(Rgb(t.Accent), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 1, 0, false, wear, holed));
            case PartStyle.Glow:
                // Smashed badly enough, a light goes out.
                bool lit = !(t.Switches && b.Off) && damage < 3;
                if (lit && light is LightSettings ls)
                    return new FaceLook(Rgb(ls.Color), ls.PackAccent(), Flags(Pattern.None, 0, FaceTexture.Smooth, damage, true, 0, 0, false, wear, holed) | ((int)ls.Anim << LightSettings.AnimShift));
                return new FaceLook(Rgb(lit ? t.GlowColor : 0x3a3a3a), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, lit, 0, 0, false, wear, holed));
        }

        ushort slotPaint = b.Paint[slot];
        if (slotPaint == 0)
            return new FaceLook(Rgb(t.Color), t.Accent, Flags(Pattern.None, 0, t.Texture, damage, false, t.Metal, 0, false, wear, holed));
        Paint p = s.Palette[slotPaint];
        if (p.IsLamp)
        {
            LightSettings ls = p.Lamp.Value;
            return new FaceLook(Rgb(ls.Color), ls.PackAccent(), Flags((Pattern)(int)p.Shape, 0, FaceTexture.Smooth, damage, true, 0, 0, true, wear, holed) | ((int)ls.Anim << LightSettings.AnimShift));
        }
        int stencil = p.Stencil >= '0' && p.Stencil <= '9' ? p.Stencil - '0' + 1 : 0;
        return new FaceLook(Rgb(p.Base), p.Accent, Flags(p.Pattern, stencil, t.Texture, damage, false, t.Metal, p.Grime, true, wear, holed));
    }

    /// <summary>
    /// A device's own light or screen: its type's glow colour (or its finish's), moving as the finish
    /// says. It shows the device's state: out once the block is wrecked or switched off, and (in the shader) flickering
    /// while it is damaged and, marked as a status light, dim without power.
    /// </summary>
    static FaceLook StatusLook(BlockType t, PartFinish finish, int damage, Int3 cell, bool off)
    {
        uint colour = finish?.Color ?? t.GlowColor;
        if (damage >= 3 || off) // wrecked, or switched off (a spotlight, a turret): dark
            return new FaceLook(Rgb(0x3a3a3a), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 0, 0, false, t.DamageLook, false));
        int flags = Flags(Pattern.None, 0, FaceTexture.Smooth, damage, true, BlockMaterials.StatusMetal, 0, false, t.DamageLook, false)
            | (finish?.Dark == true ? 1 << BlockMaterials.DarkShift : 0);
        if (finish?.Unpowered is uint without) return new FaceLook(Rgb(colour), without, flags | (BlockMaterials.TwoStateLamp << LightSettings.AnimShift));
        if (finish == null || finish.Anim == LightAnim.Steady || finish.Symbol != DeviceSymbol.None)
            return new FaceLook(Rgb(colour), Paint.DefaultAccent, flags);
        // Each device keeps its own time, so neighbouring devices don't blink in step.
        LightSettings ls = LightSettings.Make(colour, finish.Anim, finish.Speed, (int)(FaceSeed(cell, Dir.PosY) & 127));
        return new FaceLook(Rgb(colour), ls.PackAccent(), flags | ((int)finish.Anim << LightSettings.AnimShift));
    }

    /// <summary>A part's finish over its style's look: colour, accent, pattern, surface and polish where it sets them (a light keeps its own colour and surface).</summary>
    static FaceLook Finished(FaceLook look, PartFinish f)
    {
        int flags = look.Flags;
        bool glow = (flags & (1 << BlockMaterials.GlowShift)) != 0;
        if (f.Color is uint c && !glow) look = look with { Base = Rgb(c) };
        if (f.Accent is uint a) look = look with { Accent = a };
        if (f.Pattern != 0) flags = Set(flags, BlockMaterials.PatternShift, 7, f.Pattern);
        if (f.Texture is FaceTexture tx && !glow) flags = Set(flags, BlockMaterials.TextureShift, 3, (int)tx);
        if (f.Metal >= 0 && !glow) flags = Set(flags, BlockMaterials.MetalShift, 3, f.Metal);
        return look with { Flags = flags };
    }

    /// <summary>
    /// A symbol on a polygon, centred on it and as big as fits. Where it goes rides in the accent: the
    /// polygon's middle across and up its block, and its size, a byte each.
    /// </summary>
    static FaceLook WithSymbol(FaceLook look, DeviceSymbol symbol, ReadOnlySpan<Vector3> points, Dir slot, float size)
    {
        Vector3 right = MeshBuffers.Right(slot), up = MeshBuffers.Up(slot);
        float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
        var half = new Vector3(0.5f, 0.5f, 0.5f);
        foreach (Vector3 p in points)
        {
            Vector3 q = p / size + half;
            float u = q.Dot(right), v = q.Dot(up);
            u0 = MathF.Min(u0, u);
            u1 = MathF.Max(u1, u);
            v0 = MathF.Min(v0, v);
            v1 = MathF.Max(v1, v);
        }
        float cu = (u0 + u1) * 0.5f, cv = (v0 + v1) * 0.5f;
        cu -= MathF.Floor(cu);
        cv -= MathF.Floor(cv);
        float side = Math.Clamp(MathF.Min(u1 - u0, v1 - v0), 0f, 1f);
        uint packed = ((uint)MathF.Round(cu * 255f) << 16) | ((uint)MathF.Round(cv * 255f) << 8) | (uint)MathF.Round(side * 255f);
        int flags = Set(Set(look.Flags, BlockMaterials.PatternShift, 7, DetailPattern.Symbol), BlockMaterials.StencilShift, 15, (int)symbol);
        // A symbol and a moving lamp would both ride in the accent: a screen holds steady.
        flags &= ~(7 << LightSettings.AnimShift);
        return look with { Accent = packed, Flags = flags };
    }

    /// <summary>A sign painted over a polygon's look: its picture's layer rides in the accent, and the polygon keeps its colour, surface, wear and damage. Paint never glows.</summary>
    static FaceLook Signed(FaceLook look, Sign sign) =>
        look with { Accent = (uint)sign.Layer, Flags = look.Flags & ~(1 << BlockMaterials.GlowShift | 7 << LightSettings.AnimShift) | BlockMaterials.SignMark };

    /// <summary>The polygon just added shows a sign: its UV is its place on the picture, from its own points in its block's frame (the shader works out its face's).</summary>
    static void Picture(Sign sign, BlockType t, Polygon poly, MeshBuffers into)
    {
        int first = into.VertexCount - poly.Points.Length;
        for (int i = 0; i < poly.Points.Length; i++)
        {
            System.Numerics.Vector2 at = sign.On(poly.Points[i], t.Size);
            into.UVs[first + i] = new Vector2(at.X, at.Y);
        }
    }

    static int Set(int flags, int shift, int mask, int value) => (flags & ~(mask << shift)) | ((value & mask) << shift);

    static int Flags(Pattern pattern, int stencil, FaceTexture texture, int damage, bool glow, int metal, int grime, bool painted, DamageLook wear, bool holed) =>
        ((int)pattern << BlockMaterials.PatternShift)
        | (stencil << BlockMaterials.StencilShift)
        | ((int)texture << BlockMaterials.TextureShift)
        | (damage << BlockMaterials.DamageShift)
        | ((glow ? 1 : 0) << BlockMaterials.GlowShift)
        | (metal << BlockMaterials.MetalShift)
        | (grime << BlockMaterials.GrimeShift)
        | ((painted ? 1 : 0) << BlockMaterials.PaintedShift)
        | ((wear == DamageLook.Glass ? 0 : (int)wear) << BlockMaterials.WearShift)
        | ((holed ? 1 : 0) << BlockMaterials.HoledShift);

    public static Color Rgb(uint c) => new(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f);

    // ---- Colliders -----------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Colliders(Structure s, Int3 origin, float size, ChunkMeshData data)
    {
        Catalogue cat = s.Catalogue;
        Array.Clear(_solid);
        for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int c = Pad(x, y, z);
                    Block b = _pad[c];
                    if (b.IsEmpty) continue;
                    BlockType t = cat.Look(b);
                    // A solid block spanning several cells fills each of them, fillers too, so its
                    // cells merge into boxes in whichever chunk holds them.
                    if (_cube[c] || (t.IsDoor ? !b.Open : !t.IsArmor && t.Collide == Collide.Cell))
                    {
                        _solid[x + S * (y + S * z)] = true;
                        continue;
                    }
                    if (b.IsFiller) continue; // its parts' boxes come from the anchor
                    Vector3 centre = MeshBuffers.ToGodot((origin + new Int3(x, y, z)).ToVector3());
                    Basis basis = Bases[b.Rot];
                    if (t.IsArmor)
                    {
                        foreach (NVec[] part in cat.Shapes[b.Shape].PartsTurnedTo(b.Rot))
                        {
                            var hull = new Vector3[part.Length];
                            ReadOnlySpan<Vector3> points = MemoryMarshal.Cast<NVec, Vector3>(part.AsSpan());
                            for (int i = 0; i < hull.Length; i++) hull[i] = (centre + points[i]) * size;
                            data.Hulls.Add(hull);
                        }
                    }
                    else if (t.Collide == Collide.Parts || t.IsDoor)
                    {
                        // Each part there as the block stands (a cryopod's lid while shut; an open door's frame, never its leaf).
                        foreach (Part part in t.Parts)
                        {
                            if (!part.Shows(b)) continue;
                            Vector3 p0 = basis * ToG(Footprint.PartPoint(t, part.Min)), p1 = basis * ToG(Footprint.PartPoint(t, part.Max));
                            Vector3 min = p0.Min(p1), max = p0.Max(p1);
                            data.Boxes.Add(((centre + (min + max) * 0.5f) * size, (max - min) * size));
                        }
                    }
                }

        // Greedy boxes: grow along x, then y, then z while every cell is solid and unused.
        for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    if (!_solid[x + S * (y + S * z)]) continue;
                    int x1 = x;
                    while (x1 + 1 < S && _solid[x1 + 1 + S * (y + S * z)]) x1++;
                    int y1 = y;
                    while (y1 + 1 < S && RowSolid(x, x1, y1 + 1, z)) y1++;
                    int z1 = z;
                    while (z1 + 1 < S && LayerSolid(x, x1, y, y1, z1 + 1)) z1++;
                    for (int zz = z; zz <= z1; zz++)
                        for (int yy = y; yy <= y1; yy++)
                            for (int xx = x; xx <= x1; xx++) _solid[xx + S * (yy + S * zz)] = false;
                    var lo = new Vector3(origin.X + x - 0.5f, origin.Y + y - 0.5f, origin.Z + z - 0.5f);
                    var hi = new Vector3(origin.X + x1 + 0.5f, origin.Y + y1 + 0.5f, origin.Z + z1 + 0.5f);
                    data.Boxes.Add(((lo + hi) * 0.5f * size, (hi - lo) * size));
                }
    }

    static bool RowSolid(int x0, int x1, int y, int z)
    {
        for (int x = x0; x <= x1; x++)
            if (!_solid[x + S * (y + S * z)]) return false;
        return true;
    }

    static bool LayerSolid(int x0, int x1, int y0, int y1, int z)
    {
        for (int y = y0; y <= y1; y++)
            if (!RowSolid(x0, x1, y, z)) return false;
        return true;
    }

    // ---- Godot resources -----------------------------------------------------------------

    /// <summary>
    /// Builds the chunk's ArrayMesh: opaque surface, glass if any, then (unless <paramref name="ownApart"/>, for a presentation
    /// that draws them on their own) the pieces moved by their own block's state, standing still (an open door's leaf is in its frame: not
    /// drawn). Null when empty.
    /// </summary>
    public static ArrayMesh ToMesh(ChunkMeshData data, bool ownApart = false)
    {
        var mesh = new ArrayMesh();
        Add(mesh, data.Opaque, BlockMaterials.Opaque);
        Add(mesh, data.Glass, BlockMaterials.Glass);
        if (!ownApart) foreach (var (anchor, b) in data.Own) if (!(b.Leaf && data.Ajar.Contains(anchor))) AddOwn(mesh, b);
        return mesh.GetSurfaceCount() > 0 ? mesh : null;
    }

    /// <summary>One part's pieces moved by its own state, as a mesh of their own.</summary>
    public static ArrayMesh ToMesh(MeshBuffers own)
    {
        var mesh = new ArrayMesh();
        AddOwn(mesh, own);
        return mesh;
    }

    static void AddOwn(ArrayMesh mesh, MeshBuffers own)
    {
        Add(mesh, own, BlockMaterials.Opaque);
        if (own.Panes != null) Add(mesh, own.Panes, BlockMaterials.Glass);
    }

    static void Add(ArrayMesh mesh, MeshBuffers b, Material material)
    {
        if (b.VertexCount == 0) return;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, b.ToArrays(), null, null, b.Format);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
    }
}

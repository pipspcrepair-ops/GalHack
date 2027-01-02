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

    /// <summary>It is a lid (<see cref="MotionKind.Lid"/>): drawn open as well as shut, where it has swung and slid to.</summary>
    public bool Stays;

    /// <summary>The landing leg its pieces are (<see cref="MotionKind.Leg"/>), stood by how far out it is (<see cref="Structure.LegAt"/>), its <see cref="Aim"/> the ways up and across it. Null: they are none.</summary>
    public LandingLeg Leg;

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
        Move1.Clear();
        Move2.Clear();
        Moving = null;
        Aim = null;
        Leaf = Stays = false;
        Leg = null;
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
        // From its own corner: far from the structure's origin the products round to more than a small face's whole area.
        Vector3 area = Vector3.Zero;
        for (int i = 1; i < count - 1; i++) area += (points[i] - points[0]).Cross(points[i + 1] - points[0]);
        bool ccw = area.Dot(normal) > 0;
        if (Moving != null || Move1.Count > 0)
        {
            Still(start);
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

    /// <summary>The vertices before <paramref name="to"/> with no motion yet move by nothing.</summary>
    void Still(int to)
    {
        if (Move1.Count >= to * 4) return;
        Grow(Move1, to * 4 - Move1.Count).Clear();
        Grow(Move2, to * 4 - Move2.Count).Clear();
    }

    /// <summary>
    /// The faces a device was made with round its own anchor cell (<see cref="DeviceMesh"/>), added where one stands, and with them what tells
    /// it from another of its look: its pattern runs on from its neighbours', its wear has its own seed and its lamps their own time.
    /// </summary>
    /// <param name="warmFrom">Set for a light just switched on: the lamp clock then, which its steady lamp faces carry so they warm up (<see cref="LightSettings.WarmUp"/>).</param>
    public void AddStanding(MeshBuffers made, Int3 at, float cellSize, double? warmFrom = null)
    {
        // (the moment in hundredths of the clock's hour, 19 bits, read back by the shader from the accent)
        float warmStamp = warmFrom is double w ? (int)Math.Round(w * 100.0) % 360000 : 0;
        int start = VertexCount, count = made.VertexCount;
        Vector3 cell = ToGodot(at.ToVector3()), by = cell * cellSize;
        Span<Vector3> vertices = Grow(Vertices, count);
        Span<Color> colors = Grow(Colors, count);
        Span<Vector2> uvs = Grow(UVs, count), uv2s = Grow(UV2s, count);
        Normals.AddRange(made.Normals);
        for (int i = 0; i < count; i++)
        {
            Color c = made.Colors[i];
            Vector2 uv2 = made.UV2s[i];
            int code = (int)(c.A * 255f), flags = (int)uv2.Y;
            var slot = (Dir)(code & 7);
            vertices[i] = made.Vertices[i] + by;
            // (a sign's is its place on its picture, a gauge's the share it stands for, wherever it stands)
            uvs[i] = (flags & BlockMaterials.SignMark) == BlockMaterials.SignMark || BlockMaterials.IsGauge(flags) ? made.UVs[i]
                : made.UVs[i] + new Vector2(cell.Dot(Rights[(int)slot]), cell.Dot(Ups[(int)slot]));
            // (its alpha says which way the face lies, and whether it is a light: ChunkMesher.AddPart)
            colors[i] = (flags >> BlockMaterials.DamageShift & 3) == 0 ? new Color(c, 1f)
                : ChunkMesher.WithSeed(c, ChunkMesher.FaceSeed(at, (code & ChunkMesher.GlowSeed) != 0 ? Dir.PosX : slot));
            uv2s[i] = BlockMaterials.KeepsOwnTime(flags) ? uv2 with { X = uv2.X + ((ChunkMesher.FaceSeed(at, Dir.PosY) & 127) << 17) } : uv2;
            if (warmFrom != null && BlockMaterials.IsSteadyLamp(flags))
                uv2s[i] = new Vector2(warmStamp, flags | LightSettings.Warming << BlockMaterials.StencilShift);
        }
        if (made.Move1.Count > 0 || Move1.Count > 0)
        {
            Still(start);
            Move1.AddRange(made.Move1);
            Move2.AddRange(made.Move2);
            for (int i = start * 4; i < Move1.Count; i += 4) (Move1[i], Move1[i + 1], Move1[i + 2]) = (Move1[i] + by.X, Move1[i + 1] + by.Y, Move1[i + 2] + by.Z);
            Still(start + count);
        }
        foreach (int i in made.Indices) Indices.Add(start + i);
        Leaf |= made.Leaf;
        Leg ??= made.Leg;
        if (made.Aim is var (pivot, up, across)) Aim ??= (pivot + by, up, across);
        if (made.Panes != null) (Panes ??= new MeshBuffers()).AddStanding(made.Panes, at, cellSize);
    }

    /// <summary>Lengthens a list by <paramref name="count"/> and hands back the new items to fill in.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Span<T> Grow<T>(List<T> list, int count)
    {
        int start = list.Count;
        CollectionsMarshal.SetCount(list, start + count);
        return CollectionsMarshal.AsSpan(list).Slice(start, count);
    }

    /// <summary>Another's faces after these, each list on as many hands as <paramref name="each"/> has: the same as if they had been added here in turn.</summary>
    /// <param name="parts">Whose, in order.</param>
    public void Join(IReadOnlyList<MeshBuffers> parts, Action<int, Action<int>> each)
    {
        var from = new (int Corner, int Index)[parts.Count + 1];
        from[0] = (VertexCount, Indices.Count);
        for (int i = 0; i < parts.Count; i++) from[i + 1] = (from[i].Corner + parts[i].VertexCount, from[i].Index + parts[i].Indices.Count);
        var (corners, indices) = from[^1];
        bool moves = Move1.Count > 0 || parts.Any(p => p.Move1.Count > 0);
        Grow(Vertices, corners - VertexCount);
        Grow(Normals, corners - Normals.Count);
        Grow(Colors, corners - Colors.Count);
        Grow(UVs, corners - UVs.Count);
        Grow(UV2s, corners - UV2s.Count);
        Grow(Indices, indices - Indices.Count);
        if (moves) Still(corners);
        each(parts.Count, i =>
        {
            MeshBuffers p = parts[i];
            var (corner, index) = from[i];
            Put(p.Vertices, Vertices, corner);
            Put(p.Normals, Normals, corner);
            Put(p.Colors, Colors, corner);
            Put(p.UVs, UVs, corner);
            Put(p.UV2s, UV2s, corner);
            Put(p.Move1, Move1, corner * 4);
            Put(p.Move2, Move2, corner * 4);
            ReadOnlySpan<int> its = CollectionsMarshal.AsSpan(p.Indices);
            Span<int> on = CollectionsMarshal.AsSpan(Indices).Slice(index, its.Length);
            for (int k = 0; k < its.Length; k++) on[k] = its[k] + corner;
        });

        static void Put<T>(List<T> of, List<T> into, int at) { if (of.Count > 0) CollectionsMarshal.AsSpan(of).CopyTo(CollectionsMarshal.AsSpan(into)[at..]); }
    }

    /// <summary>Bytes a corner in a surface: where it is; its normal; its colour and two UVs; those and its motion.</summary>
    internal const int Where = 12, Facing = 4, Plain = 20, Moved = 52;

    /// <summary>Corners as the engine lays a surface's bytes out (RenderingServer's ArrayFormat: where they are, then their normals; and apart from them colour, UVs and the custom channels together).</summary>
    /// <param name="others">Its room says how each stands in it: <see cref="Plain"/> bytes a corner, or <see cref="Moved"/> where <paramref name="moving"/>.</param>
    internal void Lay(int from, int count, Span<byte> wheres, Span<byte> facings, Span<byte> others, bool moving)
    {
        Span<Vector3> where = MemoryMarshal.Cast<byte, Vector3>(wheres);
        Span<ushort> facing = MemoryMarshal.Cast<byte, ushort>(facings);
        Span<float> other = MemoryMarshal.Cast<byte, float>(others);
        int step = (moving ? Moved : Plain) / 4;
        bool moves = Move1.Count > 0;
        ReadOnlySpan<Vector3> vertices = CollectionsMarshal.AsSpan(Vertices), normals = CollectionsMarshal.AsSpan(Normals);
        ReadOnlySpan<Color> colours = CollectionsMarshal.AsSpan(Colors);
        ReadOnlySpan<Vector2> uvs = CollectionsMarshal.AsSpan(UVs), uv2s = CollectionsMarshal.AsSpan(UV2s);
        ReadOnlySpan<float> move1 = CollectionsMarshal.AsSpan(Move1), move2 = CollectionsMarshal.AsSpan(Move2);
        count = Math.Min(count, VertexCount - from);
        vertices.Slice(from, count).CopyTo(where);
        // (A face's corners share their way and mostly their colour: worked out where one changes.)
        Vector3 way = default;
        Color colour = default;
        ushort x = 0, y = 0;
        float shade = 0f;
        Span<byte> rgba = MemoryMarshal.AsBytes(new Span<float>(ref shade));
        for (int i = 0; i < count; i++)
        {
            int v = from + i;
            if (i == 0 || normals[v] != way)
            {
                Vector2 n = (way = normals[v]).OctahedronEncode();
                (x, y) = ((ushort)Math.Clamp(n.X * 65535f, 0f, 65535f), (ushort)Math.Clamp(n.Y * 65535f, 0f, 65535f));
            }
            (facing[i * 2], facing[i * 2 + 1]) = (x, y);
            if (i == 0 || colours[v] != colour)
            {
                colour = colours[v];
                for (int k = 0; k < 4; k++) rgba[k] = (byte)Math.Clamp(colour[k] * 255.0, 0.0, 255.0); // (as the engine does it)
            }
            Span<float> o = other.Slice(i * step, step);
            (o[0], o[1], o[2], o[3], o[4]) = (shade, uvs[v].X, uvs[v].Y, uv2s[v].X, uv2s[v].Y);
            if (!moves) continue;
            move1.Slice(v * 4, 4).CopyTo(o[5..]);
            move2.Slice(v * 4, 4).CopyTo(o[9..]);
        }
    }

    /// <summary>A surface of these bytes, for an <see cref="ArrayMesh"/>'s <c>_surfaces</c> (a whole surface as bytes, as a saved mesh is read in): any thread's to make.</summary>
    internal static Godot.Collections.Dictionary Surface(Span<byte> corners, Span<byte> others, int count, Span<byte> triangles, int indices, Aabb box, bool moving, Material material) => new()
    {
        ["primitive"] = (int)Mesh.PrimitiveType.Triangles, ["format"] = (long)FormatOf(moving), ["vertex_data"] = Variant.CreateFrom(corners), ["attribute_data"] = Variant.CreateFrom(others), ["vertex_count"] = count,
        ["index_data"] = Variant.CreateFrom(triangles), ["index_count"] = indices, ["aabb"] = box, ["material"] = material,
    };

    /// <summary>Bytes a triangle's corner in a surface of so many: two where they are few enough, as the engine has it.</summary>
    internal static int Step(int corners) => corners <= 65536 ? 2 : 4;

    /// <summary>Corners, and numbers of triangles, a hand lays out at a time.</summary>
    const int Lot = 4096;

    /// <summary>A thread's own room to lay a surface out in, kept: a big chunk's is megabytes.</summary>
    [ThreadStatic] static byte[] _corners, _others, _triangles;

    static byte[] Room(ref byte[] kept, int bytes) => kept == null || kept.Length < bytes ? kept = new byte[Math.Max(bytes, 1 << 16)] : kept;

    /// <summary>These faces as a surface, laid out on as many hands as <paramref name="each"/> has (null: this one).</summary>
    public Godot.Collections.Dictionary Surface(Material material, Action<int, Action<int>> each = null)
    {
        int count = VertexCount, indices = Indices.Count, step = Step(count), lots = (count + Lot - 1) / Lot, stride = Moves ? Moved : Plain;
        bool moving = Moves;
        byte[] corners = Room(ref _corners, count * (Where + Facing)), others = Room(ref _others, count * stride), triangles = Room(ref _triangles, indices * step);
        var boxes = new (Vector3 Min, Vector3 Max)[lots];
        void Fill(int i)
        {
            if (i < lots)
            {
                int from = i * Lot, n = Math.Min(Lot, count - from);
                Lay(from, n, corners.AsSpan(from * Where, n * Where), corners.AsSpan(count * Where + from * Facing, n * Facing), others.AsSpan(from * stride, n * stride), moving);
                Vector3 min = Vector3.Inf, max = -Vector3.Inf;
                foreach (Vector3 v in CollectionsMarshal.AsSpan(Vertices).Slice(from, n)) (min, max) = (min.Min(v), max.Max(v));
                boxes[i] = (min, max);
                return;
            }
            int at = (i - lots) * Lot;
            ReadOnlySpan<int> its = CollectionsMarshal.AsSpan(Indices)[at..Math.Min(at + Lot, indices)];
            if (step == 4) { MemoryMarshal.AsBytes(its).CopyTo(triangles.AsSpan(at * 4)); return; }
            Span<ushort> on = MemoryMarshal.Cast<byte, ushort>(triangles.AsSpan(at * 2));
            for (int k = 0; k < its.Length; k++) on[k] = (ushort)its[k];
        }
        int all = lots + (indices + Lot - 1) / Lot;
        if (each != null) each(all, Fill);
        else for (int i = 0; i < all; i++) Fill(i);
        var (least, most) = boxes[0];
        foreach (var (min, max) in boxes) (least, most) = (least.Min(min), most.Max(max));
        return Surface(corners.AsSpan(0, count * (Where + Facing)), others.AsSpan(0, count * stride), count, triangles.AsSpan(0, indices * step), indices, new Aabb(least, most - least), moving, material);
    }

    bool Moves => Move1.Count == VertexCount * 4 && VertexCount > 0;

    static Mesh.ArrayFormat FormatOf(bool moving) => Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatNormal | Mesh.ArrayFormat.FormatColor | Mesh.ArrayFormat.FormatTexUV | Mesh.ArrayFormat.FormatTexUV2 | Mesh.ArrayFormat.FormatIndex
        | (moving ? Mesh.ArrayFormat.FormatCustom1 | Mesh.ArrayFormat.FormatCustom2 | MoveFormat : 0) | (Mesh.ArrayFormat)(long)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;

    /// <summary>How the motions are kept (<see cref="Move1"/> and <see cref="Move2"/>: four floats each).</summary>
    public const Mesh.ArrayFormat MoveFormat = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift
                                                                  | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom2Shift);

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
    /// <summary>The chunk's devices, each by the look it wears and its anchor: no face of theirs is in the lists above unless <see cref="ChunkMesher.Build"/> put it there.</summary>
    public readonly List<(DeviceLook Look, Int3 At)> Devices = new();
    public readonly List<(Vector3 center, Vector3 size)> Boxes = new();
    public readonly List<Vector3[]> Hulls = new();

    /// <summary>Devices in this chunk so badly damaged they smoke and spark.</summary>
    public readonly List<Int3> Smoking = new();

    /// <summary>The displays its devices show their structure's figures on.</summary>
    public readonly List<DisplayPane> Displays = new();

    /// <summary>A device's faces (<see cref="DeviceMesh"/>), where it stands.</summary>
    public void Add(DeviceMesh.Faces made, Int3 at, float cellSize, double? warmFrom = null)
    {
        Opaque.AddStanding(made.Still, at, cellSize, warmFrom);
        Glass.AddStanding(made.Glass, at, cellSize);
        foreach (DisplayPane pane in made.Displays) Displays.Add(pane.Moved(MeshBuffers.ToGodot(at.ToVector3()) * cellSize));
        if (made.Own != null) (Own[at] = new MeshBuffers()).AddStanding(made.Own, at, cellSize);
    }

    /// <summary>What the shares of a chunk's drawing each made, after what is here, in order.</summary>
    public void Join(IReadOnlyList<ChunkMeshData> parts, Action<int, Action<int>> each)
    {
        Opaque.Join(parts.Select(p => p.Opaque).ToArray(), each);
        Glass.Join(parts.Select(p => p.Glass).ToArray(), each);
        foreach (ChunkMeshData p in parts)
        {
            Devices.AddRange(p.Devices);
            Smoking.AddRange(p.Smoking);
            Ajar.UnionWith(p.Ajar);
        }
    }

    public void Clear()
    {
        Opaque.Clear();
        Glass.Clear();
        Own.Clear();
        Ajar.Clear();
        Devices.Clear();
        Boxes.Clear();
        Hulls.Clear();
        Smoking.Clear();
        Displays.Clear();
    }
}

/// <summary>
/// Turns one 16³ chunk into a mesh and colliders. Cube blocks are greedy-meshed (coplanar faces
/// that look the same merge into one quad); every other shape appends its own polygons. A component's
/// are made once for each look it can have (<see cref="DeviceMesh"/>) and drawn wherever one stands. Faces hidden by a
/// neighbour's full opaque face are culled, across chunk edges too. Colliders are boxes greedily merged in 3D, plus a convex hull per sloped block.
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
public static partial class ChunkMesher
{
    const int S = Chunk.Size, P = S + 2;
    const int StrideY = P, StrideZ = P * P;
    const uint DarkColor = 0x23252e, FrameColor = 0x30333c, StrutColor = 0x565b66;

    /// <summary>How deep the frame sits behind a holed face, in cells.</summary>
    public const float FrameDepth = 0.34f;

    static readonly int[] Stride = { 1, StrideY, StrideZ };
    static readonly Basis[] Bases = new Basis[Orientations.Count];

    [ThreadStatic] static Block[] _pad;
    [ThreadStatic] static byte[] _occlude, _full, _damage, _fill, _rim;
    [ThreadStatic] static ushort[] _glass;
    [ThreadStatic] static bool[] _cube, _solid;
    [ThreadStatic] static long[] _maskOf;
    static long[] _mask => _maskOf ??= new long[S * S];
    [ThreadStatic] static Vector3[] _polyOf, _normalsOf;
    static Vector3[] _poly => _polyOf ??= new Vector3[64];
    static Vector3[] _normals => _normalsOf ??= new Vector3[64];

    static ChunkMesher()
    {
        for (int o = 0; o < Orientations.Count; o++)
        {
            Mat3 m = Orientations.Matrix(o);
            Bases[o] = new Basis(MeshBuffers.ToGodot(m.X.ToVector3()), MeshBuffers.ToGodot(m.Y.ToVector3()), MeshBuffers.ToGodot(m.Z.ToVector3()));
        }
    }

    static int Pad(int x, int y, int z) => (x + 1) + P * ((y + 1) + P * (z + 1));

    /// <summary>A chunk's cells and the one round it laid out flat (<see cref="Border"/>), with each block's face masks: every share of its drawing reads them, and none writes them.</summary>
    sealed class Laid
    {
        public readonly Block[] Pad = new Block[P * P * P];
        public readonly byte[] Occlude = new byte[P * P * P], Full = new byte[P * P * P], Damage = new byte[P * P * P], Fill = new byte[P * P * P], Rim = new byte[P * P * P];
        public readonly ushort[] Glass = new ushort[P * P * P];
        public readonly bool[] Cube = new bool[P * P * P];
    }

    /// <summary>This thread's own to lay chunks out in, and what the shares of its chunks fill: it waits for them all before its next.</summary>
    [ThreadStatic] static Laid _own;
    [ThreadStatic] static ChunkMeshData[] _shares;

    /// <summary>This thread draws from these cells now, whichever thread laid them out.</summary>
    static void Read(Laid l) => (_pad, _occlude, _full, _damage, _fill, _rim, _glass, _cube) = (l.Pad, l.Occlude, l.Full, l.Damage, l.Fill, l.Rim, l.Glass, l.Cube);

    /// <summary>The whole chunk as it is drawn, its devices' faces put in where they stand: for a picture of it, or a check of what it shows.</summary>
    public static ChunkMeshData Build(Structure s, Int3 chunk, ChunkMeshData data = null, bool colliders = true)
    {
        data = Blocks(s, chunk, data, colliders);
        foreach (var (look, at) in data.Devices) data.Add(DeviceMesh.Of(look), at, s.Grid.CellSize);
        return data;
    }

    /// <summary>
    /// The chunk's blocks as faces, and its devices by the look each wears (<see cref="ChunkMeshData.Devices"/>), for <see cref="DeviceDraws"/>
    /// to draw: an edit costs the blocks' faces, however many devices stand among them.
    /// </summary>
    /// <param name="each">Runs a number of jobs side by side: the chunk is drawn in shares, joined in the order one hand draws them in, so what comes out is the same. Null: one after another.</param>
    public static ChunkMeshData Blocks(Structure s, Int3 chunk, ChunkMeshData data = null, bool colliders = true, Action<int, Action<int>> each = null)
    {
        data ??= new ChunkMeshData();
        data.Clear();
        if (!s.Chunks.TryGetValue(chunk, out Chunk own)) return data;
        Int3 origin = Structure.ChunkOrigin(chunk);
        float size = s.Grid.CellSize;
        Laid laid = Border(s, origin, own);
        if (each == null)
            for (int i = 0; i < Shares; i++) Share(i, data);
        else
        {
            ChunkMeshData[] shares = _shares ??= Enumerable.Range(0, Shares).Select(_ => new ChunkMeshData()).ToArray();
            each(Shares, n =>
            {
                int i = Shares - 1 - n; // (the last first: windows are one share, however many)
                shares[i].Clear();
                Share(i, shares[i]);
            });
            data.Join(shares, each);
        }
        if (colliders) Colliders(s, origin, size, data);
        return data;

        void Share(int i, ChunkMeshData into)
        {
            Read(laid);
            _corners = default; // (damage uncovers a wall and leaves the structure's version as it was)
            if (i < 6 * Slabs) GreedyCubes(s, origin, size, into, (Dir)(i / Slabs), i % Slabs * (S / Slabs), S / Slabs);
            else if (i == 6 * Slabs) Parts(s, origin, size, into);
            else if (i == 6 * Slabs + 1) Windows(s, origin, size, into);
            else Plugs(s, origin, size, into);
        }
    }

    /// <summary>How many shares each side's cube faces are drawn in, and how many a chunk is in all: with them its shaped blocks and devices, its windows and its plugs.</summary>
    const int Slabs = 2, Shares = 6 * Slabs + 3;

    /// <summary>Copies a chunk and the one cell round it into this thread's flat arrays, with each block's face masks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static Laid Border(Structure s, Int3 origin, Chunk own)
    {
        Laid laid = _own ??= new Laid();
        Read(laid);
        Catalogue cat = s.Catalogue;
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
                        _occlude[i] = _full[i] = _fill[i] = _rim[i] = 0;
                        _glass[i] = 0;
                        _cube[i] = false;
                        continue;
                    }
                    BlockType t = cat.Types[b.Type];
                    _occlude[i] = cat.OccludeMask(b);
                    _full[i] = cat.FullMask(b);
                    _rim[i] = cat.RimMask(b);
                    _fill[i] = cat.FillMask(b);
                    _glass[i] = t.Transparent ? b.Type : (ushort)0;
                    _cube[i] = t.IsArmor && cat.Shapes[b.Shape].IsCube;
                    _damage[i] = inside ? (byte)Damage.Bucket(b.Hp, cat.MaxHp(b)) : (byte)0;
                }
        return laid;
    }

    /// <summary>One block on its own, with nothing culled: the ghost preview.</summary>
    /// <param name="at">Where it is held on that structure (the build preview): a look on feet has those it would stand on there. None: it has none.</param>
    public static ChunkMeshData BuildSingle(Structure s, Block block, Int3? at = null)
    {
        var scratch = new Structure(s.Catalogue);
        foreach (Dir d in Dirs.All)
            if (block.Paint[d] != 0) block.Paint[d] = scratch.Palette.Intern(s.Palette[block.Paint[d]]);
        scratch.Set(Int3.Zero, block);
        ChunkMeshData data = Build(scratch, Int3.Zero);
        if (at is Int3 anchor && data.Devices.Count == 1 && s.LookOf(block) is { Feet.Length: > 0 } look)
        {
            DeviceLook d = data.Devices[0].Look;
            ulong feet = 0;
            for (int k = 0; k < look.Detail.Count; k++) if (look.Detail[k].Foot != null) feet |= 1UL << (look.Parts.Count + k);
            var (stood, shown) = Feet.Stand(s, block, anchor, look, d.Shown | feet);
            data.Devices[0] = (d with { Type = stood, Shown = shown }, Int3.Zero);
        }
        return data;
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

    /// <summary>True if a face is hidden and no groove beside it shows any of it (<see cref="GrooveShows"/>): one that is shown in part is drawn whole, its middle out of sight against the device, so a run of them is still one quad.</summary>
    static bool Covered(int i, Dir d, int n) => Hidden(i, d, n) && (_rim[n] == 0 || !GrooveShows(new PadCells(i), d));

    // ---- Cubes ---------------------------------------------------------------------------

    /// <summary>The cubes' faces towards one side, in so many of the chunk's slices across it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void GreedyCubes(Structure s, Int3 origin, float size, ChunkMeshData data, Dir d, int first, int slices)
    {
        Span<Vector3> quad = stackalloc Vector3[4];
        long[] _mask = ChunkMesher._mask;
        int base0 = Pad(0, 0, 0);
        int a = d.Axis(), u = (a + 1) % 3, v = (a + 2) % 3;
        int sa = Stride[a], su = Stride[u], sv = Stride[v];
        int toNeighbour = d.Sign() * sa;
        Vector3 normal = MeshBuffers.ToGodot(d.Normal());
        for (int k = first; k < first + slices; k++)
        {
            bool anyFace = false, lined = false;
            for (int j = 0; j < S; j++)
            {
                int row = base0 + k * sa + j * sv;
                for (int i = 0; i < S; i++)
                {
                    int c = row + i * su;
                    long key = 0;
                    if (_cube[c] && _glass[c] == 0 && !Covered(c, d, c + toNeighbour)) // (glass is drawn as whole windows: Windows)
                    {
                        ref Block b = ref _pad[c];
                        if (_damage[c] >= 2)
                        {
                            DamagedFace(s, data, origin, c, d, a, u, v, i, j, k, size, normal);
                            _mask[i + j * S] = 0;
                            continue;
                        }
                        key = 1 + b.Type + ((long)b.Paint[d] << 16) + ((long)_damage[c] << 32);
                        if (s.AnyLined)
                        {
                            Int3 at = origin + Int3.Zero.With(a, k).With(u, i).With(v, j);
                            if (s.LiningAt(at, d) is { Kind: not LiningKind.None } l)
                            {
                                if (!lined) { Array.Clear(_linedOf ??= new LinedCell[S * S]); lined = true; }
                                Line(s, at, d, u, v, i + j * S, key, l);
                                key = JointKey; // (behind the sheets, dark: it shows in their joints)
                            }
                        }
                        anyFace = true;
                    }
                    else if (s.AnyLined && !_cube[c] && !_pad[c].IsEmpty && _damage[c] < 2 && !Shaped(s, _pad[c]) && !Covered(c, d, c + toNeighbour)
                        && origin + Int3.Zero.With(a, k).With(u, i).With(v, j) is var on && s.LiningAt(on, d) is { Kind: not LiningKind.None } over)
                    {
                        // A device's closed side (a lamp set into a ceiling): its own side stays drawn behind the sheets. (A post's covering is drawn with the post: Covering.)
                        if (!lined) { Array.Clear(_linedOf ??= new LinedCell[S * S]); lined = true; }
                        Line(s, on, d, u, v, i + j * S, 1 + _pad[c].Type + ((long)_pad[c].Paint[d] << 16) + ((long)_damage[c] << 32), over);
                    }
                    _mask[i + j * S] = key;
                }
            }
            if (lined) Sheets(s, data, origin, d, a, u, v, k, size);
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
                    data.Opaque.AddPolygon(quad, normal, d, size, key == JointKey
                        ? new FaceLook(Rgb(JointColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, 0, false, 0, 0, true, default, false))
                        : Look(s, _pad[c], d, PartStyle.Body, _damage[c]));
                    i += w;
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
    internal static Color WithSeed(Color c, uint h) => new(c.R, c.G, c.B, (h & 0x7f) / 128f);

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

    /// <summary>The chunk's shaped blocks, as faces, and its components, by their looks.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Parts(Structure s, Int3 origin, float size, ChunkMeshData data)
    {
        Catalogue cat = s.Catalogue;
        for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int c = Pad(x, y, z);
                    // A block spanning several cells is drawn whole from its anchor; its fillers draw nothing.
                    if (_pad[c].IsEmpty || _cube[c] || _pad[c].IsFiller) continue;
                    Block b = _pad[c];
                    BlockType t = cat.Look(b);
                    Int3 at = origin + new Int3(x, y, z);
                    if (t.IsArmor)
                    {
                        if (!t.Transparent) AddShaped(s, b, c, MeshBuffers.ToGodot(at.ToVector3()), size, cat.Shapes[b.Shape], data.Opaque); // (glass: Windows)
                        continue;
                    }
                    if (_damage[c] == 3) data.Smoking.Add(at);
                    if (t.IsDoor && b.Open) data.Ajar.Add(at);
                    data.Devices.Add((LookOf(s, b, c, at, t, _damage[c]), at));
                }
    }

    /// <summary>The look a device wears where it stands (<paramref name="c"/>: its pad index).</summary>
    static DeviceLook LookOf(Structure s, in Block b, int c, Int3 at, BlockType t, int damage)
    {
        Vector3 centre = MeshBuffers.ToGodot(at.ToVector3());
        byte hidden = 0;
        foreach (Dir local in Dirs.All)
            if ((t.Sided & 1 << (int)local) != 0 && FaceHidden(s, b, c, centre, Orientations.ToWorld(b.Rot, local))) hidden |= (byte)(1 << (int)local);
        // Its parts, then its detail, as the block stands: what sits on a hidden side is left out as it is drawn.
        int all = Math.Min(64, t.Parts.Count + t.Detail.Count);
        ulong shown = 0;
        for (int k = 0; k < all; k++) if (PartOf(t, k).DrawnOn(b)) shown |= 1UL << k;
        if (t.Feet.Length > 0) (t, shown) = Feet.Stand(s, b, at, t, shown); // (its feet by the hull round it: a cell beside any of its cells redraws its anchor's chunk)
        Paint? Coat(Dir d, in Block on) => on.Paint[d] is ushort p and not 0 ? s.Palette[p] : null;
        return new DeviceLook(t, b.Rot, shown, hidden, (byte)damage, GoesDark(t, b), t.IsLight ? s.LightAt(at) : null,
            new Coats(Coat(Dir.PosX, b), Coat(Dir.NegX, b), Coat(Dir.PosY, b), Coat(Dir.NegY, b), Coat(Dir.PosZ, b), Coat(Dir.NegZ, b)), s.Grid.CellSize);
    }

    /// <summary>Whether a device is drawn dark, its lights and screens out, by its own state: the one place that says so (a wreck's go out by its damage, a whole structure's with its power).</summary>
    static bool GoesDark(BlockType t, in Block b) => t.Switches && b.Off || b.Broken;

    static Part PartOf(BlockType t, int k) => k < t.Parts.Count ? t.Parts[k] : t.Detail[k - t.Parts.Count];

    /// <summary>A look's faces (<see cref="DeviceMesh"/>), its parts each as drawn (<see cref="Drawn"/>: cut within it), round its own anchor cell.</summary>
    internal static DeviceMesh.Faces Draw(in DeviceLook d)
    {
        MeshBuffers still = new(), glass = new(), own = null;
        var displays = new List<DisplayPane>();
        Polygon[][] drawn = Drawn(d.Type, d.Shown);
        for (int k = 0; k < drawn.Length; k++)
        {
            if ((d.Shown & (1UL << k)) == 0) continue;
            Part part = PartOf(d.Type, k);
            if (part.Mount is Dir mount && (d.Hidden & 1 << (int)mount) != 0) continue;
            bool leaf = part.Motion is { Kind: MotionKind.Leaf or MotionKind.Lid };
            MeshBuffers target = part.Style == PartStyle.Glass && !leaf ? glass : part.Motion is { Own: true } ? own ??= new MeshBuffers() : still;
            target.Leaf |= leaf;
            target.Stays |= part.Motion is { Kind: MotionKind.Lid };
            if (leaf && part.Style == PartStyle.Glass) target = target.Panes ??= new MeshBuffers();
            foreach (Polygon poly in drawn[k]) AddPart(d, poly, part, target);
            if (part.Finish?.Live is LivePane live && !d.Dark) displays.Add(PaneOf(d, live)); // (dark, the glass is all there is)
        }
        return new DeviceMesh.Faces(still, glass, own, displays);
    }

    /// <summary>A look's display round its device's anchor cell.</summary>
    static DisplayPane PaneOf(in DeviceLook d, LivePane live)
    {
        BlockType t = d.Type;
        Basis basis = Bases[d.Rot];
        float size = d.Size;
        Vector3 At(NVec p) => basis * ToG(t.Multi ? Footprint.PartPoint(t, p) : p) * size;
        Vector3 middle = At(live.Middle);
        return new DisplayPane(live.Shows, middle, At(live.Right) - middle, At(live.Top) - middle);
    }

    /// <summary>
    /// A device's parts and details as drawn when these show (a bit each, parts first), through the one rule against
    /// z-fighting (<see cref="Coplanar.Cut"/>): where one lies on another the face underneath is cut. Worked out once for
    /// each set that shows, in the block's own frame (stretched over its cells as it is drawn), and kept on the type, so
    /// a look made pays nothing for it. It is all the cutting there is: a device's faces stay in its own cells and none
    /// faces into them from their edge, so none lies on another block's, nor one of theirs on it (ZFightTest). What sits on a side a
    /// neighbour hides lies on nothing that then still shows, so a hidden side is only left out. A display's
    /// window (<see cref="Part.Window"/>) is never drawn: it only cuts what it lies on.
    /// </summary>
    internal static Polygon[][] Drawn(BlockType t, ulong shown)
    {
        lock (t.Drawn)
            if (t.Drawn.TryGetValue(shown, out Polygon[][] known)) return known;
        int all = Math.Min(64, t.Parts.Count + t.Detail.Count);
        var cutOf = new Dictionary<(int, int), List<(int Tri, List<Coplanar.Piece> Pieces)>>();
        // Pieces that move together are cut against each other only: a still face is never cut by a rotor that turns over it.
        foreach (var group in Enumerable.Range(0, all).Where(k => (shown & (1UL << k)) != 0 && PartOf(t, k).Style != PartStyle.Glass) // glass blends: it never fights
                     .GroupBy(k => PartOf(t, k).Motion is PartMotion m && m.Kind != MotionKind.Pulse ? m : (PartMotion?)null))
        {
            var faces = new List<Coplanar.Face>();
            var part = new List<int>();
            var from = new List<(int Part, int Poly, int Tri)>();
            var window = new List<bool>();
            foreach (int k in group)
            {
                Part p = PartOf(t, k);
                List<Polygon> of = p.Shown ?? p.Polygons;
                for (int q = 0; q < of.Count; q++)
                {
                    NVec[] pts = of[q].Points;
                    NVec At(int i) => t.Multi ? Footprint.PartPoint(t, pts[i]) : pts[i];
                    for (int i = 1; i + 1 < pts.Length; i++)
                    {
                        faces.Add(new Coplanar.Face(At(0), At(i), At(i + 1), of[q].Normal, k, k));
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
            List<Polygon> polys = PartOf(t, k).Shown ?? PartOf(t, k).Polygons;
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
            drawn[k] = PartOf(t, k).Window ? Array.Empty<Polygon>() : res.ToArray();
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
                if (hidden[(int)world] < 0) hidden[(int)world] = (sbyte)(Covered(c, world, c + Steps[(int)world]) ? 1 : 0);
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
            if (s.AnyLined && Covering(s, b, c, centre, size, poly, looks[k], target)) continue;
            ReadOnlySpan<Vector3> points = MemoryMarshal.Cast<NVec, Vector3>(poly.Points.AsSpan());
            for (int i = 0; i < points.Length; i++) _poly[i] = (centre + points[i]) * size;
            target.AddPolygon(_poly.AsSpan(0, points.Length), ToG(poly.Normal), poly.Slot, size, looks[k],
                poly.Normals != null ? MemoryMarshal.Cast<NVec, Vector3>(poly.Normals.AsSpan()) : default);
        }
    }

    /// <summary>One polygon of one of a component's parts.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void AddPart(in DeviceLook d, Polygon poly, Part part, MeshBuffers target)
    {
        PartStyle style = part.Style;
        Basis basis = Bases[d.Rot];
        BlockType bt = d.Type;
        float size = d.Size;
        // Which way a face looks: its normal is its plane's in the block's box, which is stretched over its cells.
        Vector3 Out(NVec n) => (basis * (bt.Multi ? ToG(n / bt.Size.ToVector3()) : ToG(n))).Normalized();
        Dir slot;
        if (poly.Boundary is Dir local)
        {
            if ((d.Hidden & 1 << (int)local) != 0) return;
            slot = Orientations.ToWorld(d.Rot, local);
        }
        else slot = Dirs.Closest(ToN(Out(poly.Normal)));

        // Shape points are System.Numerics vectors; the layout matches Godot's, so reinterpret instead of copying.
        ReadOnlySpan<Vector3> points = MemoryMarshal.Cast<NVec, Vector3>(poly.Points.AsSpan());
        for (int i = 0; i < points.Length; i++)
        {
            // A block spanning several cells stretches its parts over all of them (Footprint.PartPoint).
            Vector3 point = bt.Multi ? ToG(Footprint.PartPoint(bt, poly.Points[i])) : points[i];
            _poly[i] = basis * point * size;
            if (poly.Normals != null) _normals[i] = Out(poly.Normals[i]);
        }
        FaceLook look;
        if (style != PartStyle.Glow) look = Look(bt, d.Paint[slot], style, d.Damage);
        else if (bt.IsLight) look = Look(bt, null, style, d.Damage, dark: d.Dark, light: d.Light);
        else look = StatusLook(bt, part.Finish, d.Damage, d.Dark);
        if (part.Finish is PartFinish finish)
        {
            // Paint on a body face is the player's coat over the body's own finish: it wins. Every other piece keeps its finish.
            if (style != PartStyle.Body || d.Paint[slot] == null) look = Finished(look, finish);
            if (finish.Symbol != DeviceSymbol.None) look = WithSymbol(look, finish.Symbol, _poly.AsSpan(0, points.Length), slot, size);
            if (finish.Sign is Sign paint) look = Signed(look, paint);
            if (finish.Gauge is Gauge bar) look = Gauged(look, bar);
        }
        // Which way it faces goes in the alpha, for what is worked out where one stands (MeshBuffers.AddStanding): its pattern
        // and its wear's seed. A device's lights share one seed, so a damaged one flickers as a whole.
        look = look with { Base = new Color(look.Base, ((int)slot + (style == PartStyle.Glow ? GlowSeed : 0) + 0.5f) / 255f) };
        target.Moving = part.Motion is PartMotion m && m.Kind != MotionKind.Pulse ? Moved(bt, m, basis, size) : null;
        if (part.Motion is { AimedBy: > 0 } && target.Aim == null && Aiming.Of(bt) is Aiming aim)
            target.Aim = (basis * ToG(bt.Multi ? Footprint.PartPoint(bt, aim.Pitch.Pivot) : aim.Pitch.Pivot) * size,
                (basis * ToG(aim.Yaw.Axis)).Normalized(), (basis * ToG(aim.Pitch.Axis)).Normalized());
        if (part.Motion is { Kind: MotionKind.Leg }) (target.Leg, target.Aim) = (LandingLeg.Of(bt.Size.X, bt.Size.Z), (Vector3.Zero, basis * Vector3.Up, basis * Vector3.Right));
        target.AddPolygon(_poly.AsSpan(0, points.Length), Out(poly.Normal), slot, size, look,
            poly.Normals != null ? _normals.AsSpan(0, points.Length) : default);
        target.Moving = null;
        if (part.Finish?.Sign is Sign sign) Placed(poly, target, p => sign.On(p, bt.Size));
        if (part.Finish?.Gauge is Gauge gauge && BlockMaterials.IsGauge(look.Flags)) Placed(poly, target, p => new(gauge.At(p), 0));
    }

    /// <summary>In a device's face's alpha, past its slot: it is a light.</summary>
    internal const int GlowSeed = 8;

    /// <summary>A part's motion in its device's frame, as the shader takes it (<see cref="MeshBuffers.Move1"/>): stretched over the block's cells and turned with it.</summary>
    static (System.Numerics.Vector4, System.Numerics.Vector4) Moved(BlockType t, PartMotion m, Basis basis, float size)
    {
        NVec Stretch(NVec v) => t.Multi ? Footprint.PartPoint(t, v) - Footprint.PartPoint(t, NVec.Zero) : v;
        Vector3 pivot = basis * ToG(t.Multi ? Footprint.PartPoint(t, m.Pivot) : m.Pivot) * size;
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
        // A lid: past the lid mark, the box axis it swings about, turned with its block, in place of a phase.
        if (m.Kind == MotionKind.Lid)
        {
            Vector3 up = basis * ToG(PartMotion.AxisOf((int)m.Phase));
            return (new(pivot.X, pivot.Y, pivot.Z, -BlockMaterials.LidMark), new(reach.X, reach.Y, reach.Z, PartMotion.AxisIndex(new NVec(up.X, up.Y, up.Z))));
        }
        // A leg's limb: past the leg mark, which limb it is.
        if (m.Kind == MotionKind.Leg) return (new(pivot.X, pivot.Y, pivot.Z, -(BlockMaterials.LegMark + m.Phase)), new(reach.X, reach.Y, reach.Z, 0f));
        if (m.Kind == MotionKind.Leaf) return (new(pivot.X, pivot.Y, pivot.Z, -BlockMaterials.LeafMark), new(reach.X, reach.Y, reach.Z, size));
        return (new(pivot.X, pivot.Y, pivot.Z, -rate), new(reach.X, reach.Y, reach.Z, m.Phase));
    }

    static Vector3 ToG(NVec v) => new(v.X, v.Y, v.Z);
    static NVec ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>
    /// True if the block's face towards <paramref name="world"/> is hidden. A block spanning several
    /// cells is read from the structure, since its far cells can lie beyond the chunk's one-cell
    /// border: that whole side is hidden only if every cell beyond it hides it, and no groove there shows any of it.
    /// </summary>
    static bool FaceHidden(Structure s, in Block b, int c, Vector3 centre, Dir world)
    {
        Int3 step = world.Vec();
        if (!s.Catalogue.Types[b.Type].Multi) return Covered(c, world, c + Steps[(int)world]);
        Int3 anchor = Int3.Round(ToN(centre)), origin = Structure.ChunkOrigin(Structure.ChunkOf(anchor));
        int back = 1 << ((int)world ^ 1);
        foreach (Int3 cell in s.CellsOf(anchor, b))
        {
            Int3 own = cell - origin;
            if (own.X is >= 0 and < S && own.Y is >= 0 and < S && own.Z is >= 0 and < S)
            {
                int at = Pad(own.X, own.Y, own.Z), past = at + Steps[(int)world];
                if (_pad[past].IsEmpty) return false;
                if (cell + step + _pad[past].ToAnchor == anchor) continue;
                if ((_occlude[past] & back) == 0 || _rim[past] != 0 && GrooveShows(new PadCells(at), world)) return false;
                continue;
            }
            if (!s.TryGet(cell + step, out Block n)) return false;
            if (cell + step + n.ToAnchor == anchor) continue;
            if ((s.Catalogue.OccludeMask(n) & back) == 0 || s.Catalogue.RimMask(n) != 0 && GrooveShows(new FarCells(s, cell), world)) return false;
        }
        return true;
    }

    // ---- Appearance ----------------------------------------------------------------------

    public static FaceLook Look(Structure s, in Block b, Dir slot, PartStyle style, int damage, bool holed = false) =>
        Look(s.Catalogue.Types[b.Type], b.Paint[slot] is ushort p and not 0 ? s.Palette[p] : null, style, damage, holed);

    /// <summary>How a face of a block's style looks, painted or bare (null).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static FaceLook Look(BlockType t, Paint? coat, PartStyle style, int damage, bool holed = false, bool dark = false, LightSettings? light = null)
    {
        DamageLook wear = t.DamageLook;
        switch (style)
        {
            case PartStyle.Dark:
                return new FaceLook(Rgb(DarkColor), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 2, 0, false, wear, holed));
            case PartStyle.Accent:
                return new FaceLook(Rgb(t.Accent), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 1, 0, false, wear, holed));
            case PartStyle.Glow:
                // Smashed badly enough, a light goes out.
                bool lit = !dark && damage < 3;
                if (lit && light is LightSettings ls)
                    return new FaceLook(Rgb(ls.Color), ls.PackAccent(), Flags(Pattern.None, ls.PackStep(), FaceTexture.Smooth, damage, true, 0, 0, false, wear, holed) | ((int)ls.Anim << LightSettings.AnimShift));
                return new FaceLook(Rgb(lit ? t.GlowColor : 0x3a3a3a), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, lit, 0, 0, false, wear, holed));
        }

        if (coat is not Paint p)
            return new FaceLook(Rgb(t.Color), t.Accent, Flags(Pattern.None, 0, t.Texture, damage, false, t.Metal, 0, false, wear, holed));
        if (p.IsLamp)
        {
            LightSettings ls = p.Lamp.Value;
            return new FaceLook(Rgb(ls.Color), ls.PackAccent(), Flags((Pattern)(int)p.Shape, ls.PackStep(), FaceTexture.Smooth, damage, true, 0, 0, true, wear, holed) | ((int)ls.Anim << LightSettings.AnimShift));
        }
        int stencil = p.Stencil >= '0' && p.Stencil <= '9' ? p.Stencil - '0' + 1 : 0;
        var look = new FaceLook(Rgb(p.Base), p.Accent, Flags(p.Pattern, stencil, t.Texture, damage, false, t.Metal, p.Grime, true, wear, holed));
        return p.Stencil >= Stencils.First ? BlockMaterials.Stencilled(look, p.Stencil - Stencils.First, p.StencilTurn) : look;
    }

    /// <summary>
    /// A device's own light or screen: its type's glow colour (or its finish's), moving as the finish
    /// says. It shows the device's state: out once the block is wrecked or switched off, and (in the shader) flickering
    /// while it is damaged and, marked as a status light, dim without power.
    /// </summary>
    static FaceLook StatusLook(BlockType t, PartFinish finish, int damage, bool off)
    {
        uint colour = finish?.Color ?? t.GlowColor;
        if (damage >= 3 || off) // wrecked, or switched off (a spotlight, a turret): dark
            return new FaceLook(Rgb(0x3a3a3a), Paint.DefaultAccent, Flags(Pattern.None, 0, FaceTexture.Smooth, damage, false, 0, 0, false, t.DamageLook, false));
        int flags = Flags(Pattern.None, 0, FaceTexture.Smooth, damage, true, BlockMaterials.StatusMetal, 0, false, t.DamageLook, false)
            | (finish?.Dark == true ? 1 << BlockMaterials.DarkShift : 0);
        if (finish?.Unpowered is uint without) return new FaceLook(Rgb(colour), without, flags | (BlockMaterials.TwoStateLamp << LightSettings.AnimShift));
        if (finish?.Holding is uint held) return new FaceLook(Rgb(colour), held, flags | (BlockMaterials.HoldLamp << LightSettings.AnimShift));
        if (finish == null || finish.Anim == LightAnim.Steady || finish.Symbol != DeviceSymbol.None)
            return new FaceLook(Rgb(colour), Paint.DefaultAccent, flags);
        // Each device keeps its own time, so neighbouring devices don't blink in step: by its cell, where one stands (BlockMaterials.KeepsOwnTime).
        LightSettings ls = LightSettings.Make(colour, finish.Anim, finish.Speed);
        return new FaceLook(Rgb(colour), ls.PackAccent(), flags | ((int)finish.Anim << LightSettings.AnimShift));
    }

    /// <summary>A part's finish over its style's look: colour, accent, pattern, surface and polish where it sets them (a light keeps its own colour and surface).</summary>
    static FaceLook Finished(FaceLook look, PartFinish f)
    {
        int flags = look.Flags;
        bool glow = (flags & (1 << BlockMaterials.GlowShift)) != 0;
        if (f.Color is uint c && !glow) look = look with { Base = Rgb(c) };
        if (f.Accent is uint a) look = look with { Accent = BlockMaterials.Recoloured(look, a) };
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

    /// <summary>A bar lit as far as its reading goes: the reading rides in the accent. Out with its device's lights (broken, switched off), it is as dark as an empty one.</summary>
    static FaceLook Gauged(FaceLook look, Gauge bar) => (look.Flags >> BlockMaterials.GlowShift & 1) == 0 ? look with { Base = Rgb(BlockMaterials.GaugeEmpty) }
        : look with { Accent = (uint)bar.Shows, Flags = look.Flags | BlockMaterials.GaugeLamp << LightSettings.AnimShift };

    /// <summary>The polygon just added has places of its own for its UV (a sign's on its picture, a gauge's share of its reading), from its own points in its block's frame (the shader works out its face's).</summary>
    static void Placed(Polygon poly, MeshBuffers into, Func<NVec, System.Numerics.Vector2> on)
    {
        int first = into.VertexCount - poly.Points.Length;
        for (int i = 0; i < poly.Points.Length; i++)
        {
            System.Numerics.Vector2 at = on(poly.Points[i]);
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
        _solid ??= new bool[S * S * S];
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
                        // As the block stands (a cryopod's lid while shut; an open door's frame, never its leaf).
                        foreach (SolidBox met in Solids.Of(t, b))
                        {
                            Vector3 p0 = basis * ToG(met.Min), p1 = basis * ToG(met.Max);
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
    /// The chunk's ArrayMesh: opaque surface, glass if any, then the pieces moved by their own block's state, standing still (an open door's
    /// leaf is in its frame: not drawn). Null when empty.
    /// </summary>
    /// <param name="opaque">What its solid faces are drawn with, if not <see cref="BlockMaterials.Opaque"/>: a structure's own.</param>
    /// <param name="displays">Its displays with it, showing what they were drawn with. No for a mesh drawn all over in one material.</param>
    public static ArrayMesh ToMesh(ChunkMeshData data, Material opaque = null, bool displays = true) => ToMesh(data, Surfaces(data, opaque), displays);

    /// <summary>The same of surfaces laid out already (<see cref="Surfaces"/>): the main thread's to make, as every mesh is.</summary>
    public static ArrayMesh ToMesh(ChunkMeshData data, Godot.Collections.Array surfaces, bool displays = true)
    {
        if (surfaces.Count == 0 && !(displays && data.Displays.Count > 0)) return null;
        ArrayMesh mesh = Mesh(surfaces);
        if (displays) foreach (DisplayPane pane in data.Displays) DisplayArt.AddTo(mesh, pane);
        return mesh;
    }

    /// <summary>What a chunk's mesh is made of, its bytes laid out as the engine keeps them: any thread's work.</summary>
    /// <param name="each">Runs a number of jobs side by side. Null: one after another.</param>
    public static Godot.Collections.Array Surfaces(ChunkMeshData data, Material opaque = null, Action<int, Action<int>> each = null)
    {
        var surfaces = new Godot.Collections.Array();
        void Add(MeshBuffers b, Material material) { if (b?.VertexCount > 0) surfaces.Add(b.Surface(material, each)); }
        Add(data.Opaque, opaque ?? BlockMaterials.Opaque);
        Add(data.Glass, BlockMaterials.Glass);
        foreach (var (anchor, b) in data.Own)
        {
            if (b.Leaf && data.Ajar.Contains(anchor)) continue;
            Add(b, BlockMaterials.Opaque);
            Add(b.Panes, BlockMaterials.Glass);
        }
        return surfaces;
    }

    /// <summary>A mesh of whole surfaces (<see cref="MeshBuffers.Surface(Material, Action{int, Action{int}})"/>).</summary>
    public static ArrayMesh Mesh(Godot.Collections.Array surfaces)
    {
        var mesh = new ArrayMesh();
        if (surfaces.Count > 0) mesh.Set("_surfaces", surfaces);
        return mesh;
    }
}

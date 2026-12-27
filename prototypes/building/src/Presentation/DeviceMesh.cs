using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;
using GalHack.Structures;

namespace GalHack.Structures.Presentation;

/// <summary>A block's paint, side by side (world slots): null where it is bare.</summary>
public readonly record struct Coats(Paint? PosX, Paint? NegX, Paint? PosY, Paint? NegY, Paint? PosZ, Paint? NegZ)
{
    public Paint? this[Dir slot] => slot switch { Dir.PosX => PosX, Dir.NegX => NegX, Dir.PosY => PosY, Dir.NegY => NegY, Dir.PosZ => PosZ, _ => NegZ };
}

/// <summary>
/// Everything a device's drawing depends on, and nothing of where it stands: its style, its turn, which of its parts show as it stands (a bit
/// each, parts first, then detail), which of its own sides a neighbour hides, its damage, whether its lights are out, a lamp's own light, its
/// paint and its cells' size. Two devices alike in all of it wear one mesh (<see cref="DeviceMesh"/>).
/// </summary>
public readonly record struct DeviceLook(BlockType Type, byte Rot, ulong Shown, byte Hidden, byte Damage, bool Dark, LightSettings? Light, Coats Paint, float Size);

/// <summary>
/// One look of a device, made once and stood wherever a device wears it (<see cref="DeviceDraws"/>): its faces round its own anchor cell.
/// What tells two devices of one look apart, where a surface's pattern runs on from, its wear's seed and its lamps' time, is put in as it
/// is stood (<see cref="MeshBuffers.AddStanding"/>). No look is made before it is asked for, and the last made are kept, up to
/// <see cref="Room"/> of vertices: an edit asks again for those of the devices round it.
/// </summary>
public sealed class DeviceMesh
{
    /// <summary>A look's faces: what is still, its glass, the pieces its own state moves (<see cref="ChunkMeshData.Own"/>; null: none), and where its displays go.</summary>
    public sealed record Faces(MeshBuffers Still, MeshBuffers Glass, MeshBuffers Own, IReadOnlyList<DisplayPane> Displays)
    {
        public int Vertices => Still.VertexCount + Glass.VertexCount + (Own?.VertexCount ?? 0) + (Own?.Panes?.VertexCount ?? 0);
    }

    readonly DeviceLook _look;
    Faces _faces;
    int _weight;

    DeviceMesh(in DeviceLook look) => _look = look;

    const int Room = 1_000_000;
    static readonly Dictionary<DeviceLook, DeviceMesh> Known = new();
    static readonly Queue<DeviceMesh> Made = new();
    static int _held;

    /// <summary>A look's faces, worked out now if they aren't at hand. Any thread; two that ask for one look at once make it once.</summary>
    public static Faces Of(in DeviceLook look)
    {
        DeviceMesh mesh;
        lock (Known)
            if (!Known.TryGetValue(look, out mesh)) Known[look] = mesh = new DeviceMesh(look);
        lock (mesh)
        {
            if (mesh._faces != null) return mesh._faces;
            mesh._faces = ChunkMesher.Draw(look);
            mesh._weight = mesh._faces.Vertices;
        }
        lock (Known)
        {
            Made.Enqueue(mesh);
            _held += mesh._weight;
            while (_held > Room && Made.Count > 1)
            {
                DeviceMesh oldest = Made.Dequeue();
                Known.Remove(oldest._look);
                _held -= oldest._weight;
            }
        }
        return mesh._faces;
    }

    /// <summary>What keeps them, for its bytes to be counted (tests).</summary>
    public static object Held => Made;

    /// <summary>How many looks are kept, and their vertices (tests).</summary>
    public static (int Looks, int Vertices) Kept() { lock (Known) return (Made.Count, _held); }
}

/// <summary>
/// Draws a chunk's devices under its node, all their faces in as few drawings as there can be: each device's stand in room of their own in a
/// drawing (<see cref="Pages"/>), and an edit writes only those of the devices it changed, whatever stands beside them. A device whose
/// pieces its own state moves has those drawn on their own, as they have a clock and an aim of their own.
/// </summary>
public sealed class DeviceDraws
{
    /// <summary>One device's own moving pieces, and their glass: driven by the shader's <c>spool_clock</c>, <c>aim_yaw</c> and <c>aim_pitch</c>.</summary>
    public sealed class Moving
    {
        public GeometryInstance3D[] Nodes;
        /// <summary>It is a door's leaf, drawn so far open.</summary>
        public bool Leaf;
        /// <summary>It is a lid: drawn open as well as shut.</summary>
        public bool Stays;
        public float Open;
        /// <summary>It is a turret shown holding its fire.</summary>
        public bool Holds;
        /// <summary>The clock its pieces were last turned to.</summary>
        public double Clock;

        public void Set(string parameter, float value) { foreach (GeometryInstance3D n in Nodes) n.SetInstanceShaderParameter(parameter, value); }
    }

    /// <summary>A display of a device, a drawing of its own as it has figures of its own (<see cref="DisplayArt"/>).</summary>
    public sealed class Showing
    {
        public DisplayPane Pane;
        public MeshInstance3D Node;
        /// <summary>What it was last told.</summary>
        public float[] Shown = Figures.Blank();
    }

    readonly Dictionary<Int3, DeviceLook> _stand = new();
    /// <summary>Lights switched on and still warming up, by anchor: the lamp clock when each came on (<see cref="LightSettings.WarmUp"/>).</summary>
    readonly Dictionary<Int3, double> _warm = new();
    readonly Dictionary<Int3, Moving> _own = new();
    readonly Dictionary<Int3, Showing[]> _displays = new();
    readonly Pages _solid, _glass;
    readonly Node3D _under;
    readonly Material _opaque;
    readonly Action<GeometryInstance3D> _fresh;
    readonly float _cell;

    /// <summary>What <see cref="Work"/> left for <see cref="Show"/>: whose own pieces go, and whose come.</summary>
    readonly List<Int3> _gone = new();
    readonly List<(Int3 At, MeshBuffers Own, Page Solid, Page Glass)> _come = new();
    readonly List<(Int3 At, DisplayPane[] Panes)> _shown = new();

    /// <param name="opaque">What its solid faces are drawn with: a structure's own, or <see cref="BlockMaterials.Opaque"/>.</param>
    /// <param name="fresh">Told of each new drawing, for what is set on each.</param>
    public DeviceDraws(Node3D under, float cell, Material opaque, Action<GeometryInstance3D> fresh = null)
    {
        (_under, _cell, _opaque, _fresh) = (under, cell, opaque, fresh);
        (_solid, _glass) = (new Pages("Devices"), new Pages("DevicesGlass"));
    }

    /// <summary>The devices whose own state moves pieces of them, by anchor.</summary>
    public IReadOnlyDictionary<Int3, Moving> Own => _own;
    /// <summary>The devices with displays, by anchor.</summary>
    public IReadOnlyDictionary<Int3, Showing[]> Displays => _displays;
    public IEnumerable<GeometryInstance3D> Nodes => _solid.Nodes.Concat(_glass.Nodes).Concat(_own.Values.SelectMany(m => m.Nodes)).Concat(_displays.Values.SelectMany(d => d.Select(s => s.Node)));

    /// <summary>The lights here switched on and warming up: when each came on (the lamp clock). Drawn again once it is over, without it.</summary>
    public IReadOnlyDictionary<Int3, double> Warm => _warm;

    /// <summary>A moment of the lamp clock this long ago, whichever side of the hour it fell.</summary>
    public static double Since(double then) => (BlockMaterials.LampClock - then + 3600.0) % 3600.0;

    /// <summary>
    /// Works out what changes for these devices to be the ones that stand here (any thread; <see cref="Show"/> then draws it): the faces of
    /// each that is new or looks otherwise than it did.
    /// </summary>
    /// <param name="each">Runs a number of jobs side by side. Null: one after another.</param>
    public void Work(IReadOnlyList<(DeviceLook Look, Int3 At)> devices, Action<int, Action<int>> each = null)
    {
        var now = new HashSet<Int3>(devices.Count);
        var come = new List<(DeviceLook Look, Int3 At)>();
        double clock = BlockMaterials.LampClock;
        foreach (var (look, at) in devices)
        {
            now.Add(at);
            bool had = _stand.TryGetValue(at, out DeviceLook was);
            // A light that was out and is on again warms up; one whose warm-up is over is drawn again without it.
            if (had && was.Dark && !look.Dark && look.Type.IsLight) _warm[at] = clock;
            else if (_warm.TryGetValue(at, out double from) && (look.Dark || was != look || Since(from) > LightSettings.WarmUp))
            {
                _warm.Remove(at);
                if (was == look) { come.Add((look, at)); continue; }
            }
            if (!had || was != look) come.Add((look, at));
        }
        foreach (Int3 at in _warm.Keys.Where(at => !now.Contains(at)).ToList()) _warm.Remove(at);
        List<Int3> gone = _stand.Keys.Where(at => !now.Contains(at)).Concat(come.Where(c => _stand.ContainsKey(c.At)).Select(c => c.At)).ToList();
        if (gone.Count == 0 && come.Count == 0) return;

        var stood = new ChunkMeshData[come.Count];
        void Stand(int i) => (stood[i] = new ChunkMeshData()).Add(DeviceMesh.Of(come[i].Look), come[i].At, _cell, _warm.TryGetValue(come[i].At, out double from) ? from : null);
        if (each != null) each(come.Count, Stand);
        else for (int i = 0; i < come.Count; i++) Stand(i);

        foreach (Int3 at in gone) _stand.Remove(at);
        _gone.AddRange(gone);
        foreach (var (look, at) in come) _stand[at] = look;
        _solid.Change(gone, come.Select((c, i) => (c.At, stood[i].Opaque)));
        _glass.Change(gone, come.Select((c, i) => (c.At, stood[i].Glass)));
        for (int i = 0; i < stood.Length; i++)
            if (stood[i].Displays.Count > 0) _shown.Add((come[i].At, stood[i].Displays.ToArray()));
        foreach (ChunkMeshData d in stood)
            foreach (var (at, own) in d.Own)
                _come.Add((at, own, own.VertexCount > 0 ? new Page(own) : null, own.Panes is { VertexCount: > 0 } panes ? new Page(panes) : null));
    }

    /// <summary>Draws what <see cref="Work"/> worked out (main thread).</summary>
    public void Show()
    {
        _solid.Show(this, _opaque);
        _glass.Show(this, BlockMaterials.Glass);
        foreach (Int3 at in _gone)
        {
            if (_own.Remove(at, out Moving was)) foreach (GeometryInstance3D n in was.Nodes) n.QueueFree();
            if (_displays.Remove(at, out Showing[] dark)) foreach (Showing s in dark) s.Node.QueueFree();
        }
        foreach (var (at, own, solid, glass) in _come)
        {
            string name = $"Spool{at.X}_{at.Y}_{at.Z}";
            solid?.Show(this, name, _opaque);
            glass?.Show(this, name + "Glass", BlockMaterials.Glass);
            var moving = new Moving { Leaf = own.Leaf, Stays = own.Stays, Nodes = new[] { solid, glass }.Where(p => p != null).Select(p => (GeometryInstance3D)p.Node).ToArray() };
            foreach (GeometryInstance3D n in moving.Nodes) BlockMaterials.SetAim(n, own.Aim);
            _own[at] = moving;
        }
        foreach (var (at, panes) in _shown)
            _displays[at] = panes.Select((p, i) =>
            {
                var showing = new Showing { Pane = p, Node = DisplayArt.Node(p, $"Display{at.X}_{at.Y}_{at.Z}_{i}") };
                _under.AddChild(showing.Node);
                _fresh?.Invoke(showing.Node);
                return showing;
            }).ToArray();
        _gone.Clear();
        _come.Clear();
        _shown.Clear();
    }

    /// <summary>Lots to hand out of one of a page's two lists: so many numbers side by side, each lot taken by one device.</summary>
    sealed class Room
    {
        public readonly int Lots, Each;
        public readonly SortedSet<int> Free;

        public Room(int lots, int each) => (Lots, Each, Free) = (lots, each, new SortedSet<int>(Enumerable.Range(0, lots)));

        public int Size => Lots * Each;

        /// <summary>The first lots free.</summary>
        public List<int> Take(int lots)
        {
            List<int> taken = Free.Take(lots).ToList();
            Free.ExceptWith(taken);
            return taken;
        }

        /// <summary>Where what a device has as its <paramref name="k"/>th goes.</summary>
        public int At(List<int> lots, int k) => lots[k / Each] * Each + k % Each;

        /// <summary>Lots side by side, written in one go: where they start, how many numbers, and how many of the device's came before them.</summary>
        public IEnumerable<(int First, int Count, int Done)> Runs(List<int> lots)
        {
            for (int i = 0, n; i < lots.Count; i += n)
            {
                for (n = 1; i + n < lots.Count && lots[i + n] == lots[i] + n;) n++;
                yield return (lots[i] * Each, n * Each, i * Each);
            }
        }
    }

    /// <summary>The lots a device has in a page: of its corners, and of its triangles.</summary>
    readonly record struct Place(Page In, List<int> Corners, List<int> Triangles);

    /// <summary>
    /// One drawing of devices' faces: room for so many corners and so many triangles, each given out in lots, so that a device's are
    /// written where they go and nowhere else. A lot of triangles nobody has is all at one corner, which draws nothing.
    /// </summary>
    sealed class Page
    {
        const int CornerLot = 128, TriangleLot = 192; // (three numbers a triangle: boxes, which most of it is, fill both alike)
        const int Where = 12, Facing = 4, Plain = 20, Moves = 52; // bytes a corner: where it is; its normal; its colour and two UVs; those and its motion

        public readonly Room Corners, Triangles;
        public readonly bool Moving;
        public MeshInstance3D Node;
        Aabb _box;
        bool _grew;
        ArrayMesh _mesh;
        /// <summary>A new page's bytes, whole, until it is drawn; then what changed, each run of lots.</summary>
        byte[] _wheres, _others, _triangles;
        readonly List<(int First, byte[] Wheres, byte[] Facings, byte[] Others)> _corners = new();
        readonly List<(int First, byte[] Triangles)> _drawn = new();

        int Stride => Moving ? Moves : Plain;
        /// <summary>Bytes a triangle's corner: two where the page's are few enough, as the engine has it.</summary>
        int Step => Corners.Size <= 65536 ? 2 : 4;

        public Page(int corners, int triangles, bool moving, Aabb box)
        {
            (Corners, Triangles, Moving, _box) = (new Room(corners, CornerLot), new Room(triangles, TriangleLot), moving, box);
            (_wheres, _others, _triangles) = (new byte[Corners.Size * (Where + Facing)], new byte[Corners.Size * Stride], new byte[Triangles.Size * Step]);
        }

        /// <summary>A page of one piece's faces and no more.</summary>
        public Page(MeshBuffers faces) : this(LotsOf(faces).Corners, LotsOf(faces).Triangles, faces.Move1.Count > 0, Box(faces)) => Put(faces);

        public static (int Corners, int Triangles) LotsOf(MeshBuffers faces) => ((faces.VertexCount + CornerLot - 1) / CornerLot, (faces.Indices.Count + TriangleLot - 1) / TriangleLot);

        public static Aabb Box(MeshBuffers faces)
        {
            Vector3 min = Vector3.Inf, max = -Vector3.Inf;
            foreach (Vector3 v in faces.Vertices) (min, max) = (min.Min(v), max.Max(v));
            return new Aabb(min, max - min);
        }

        public bool Holds(MeshBuffers faces)
        {
            var (corners, triangles) = LotsOf(faces);
            return Corners.Free.Count >= corners && Triangles.Free.Count >= triangles && (Moving || faces.Move1.Count == 0);
        }

        public bool Empty => Corners.Free.Count == Corners.Lots;

        /// <summary>Puts a device's faces in, where there is room.</summary>
        public Place Put(MeshBuffers faces)
        {
            var (corners, triangles) = LotsOf(faces);
            var at = new Place(this, Corners.Take(corners), Triangles.Take(triangles));
            if (Node != null && !_box.Encloses(Box(faces))) (_box, _grew) = (_box.Merge(Box(faces)), true);
            foreach (var (first, count, done) in Corners.Runs(at.Corners))
            {
                if (_wheres != null)
                {
                    Fill(faces, done, count, _wheres.AsSpan(first * Where), _wheres.AsSpan(Corners.Size * Where + first * Facing), _others.AsSpan(first * Stride));
                    continue;
                }
                byte[] wheres = new byte[count * Where], facings = new byte[count * Facing], others = new byte[count * Stride];
                Fill(faces, done, count, wheres, facings, others);
                _corners.Add((first, wheres, facings, others));
            }
            foreach (var (first, count, done) in Triangles.Runs(at.Triangles))
            {
                byte[] run = new byte[count * Step];
                for (int i = 0; i < Math.Min(count, faces.Indices.Count - done); i++)
                {
                    int corner = Corners.At(at.Corners, faces.Indices[done + i]);
                    if (Step == 2) MemoryMarshal.Write(run.AsSpan(i * 2), (ushort)corner);
                    else MemoryMarshal.Write(run.AsSpan(i * 4), corner);
                }
                if (_triangles != null) run.CopyTo(_triangles, first * Step);
                else _drawn.Add((first, run));
            }
            return at;
        }

        /// <summary>A device's lots are free, for the next; <see cref="Clear"/> then, unless one has taken them.</summary>
        public void Leave(Place at)
        {
            Corners.Free.UnionWith(at.Corners);
            Triangles.Free.UnionWith(at.Triangles);
        }

        /// <summary>Nothing is drawn from the lots of triangles it left.</summary>
        public void Clear(Place at)
        {
            foreach (var (first, count, _) in Triangles.Runs(at.Triangles.Where(Triangles.Free.Contains).ToList())) _drawn.Add((first, new byte[count * Step]));
        }

        /// <summary>Corners as the engine lays a surface's bytes out (RenderingServer's ArrayFormat: where they are, then their normals; and apart from them colour, UVs and the custom channels together).</summary>
        void Fill(MeshBuffers m, int from, int count, Span<byte> wheres, Span<byte> facings, Span<byte> others)
        {
            Span<Vector3> where = MemoryMarshal.Cast<byte, Vector3>(wheres);
            Span<ushort> facing = MemoryMarshal.Cast<byte, ushort>(facings);
            Span<float> other = MemoryMarshal.Cast<byte, float>(others);
            int step = Stride / 4;
            bool moves = m.Move1.Count > 0;
            ReadOnlySpan<Vector3> vertices = CollectionsMarshal.AsSpan(m.Vertices), normals = CollectionsMarshal.AsSpan(m.Normals);
            ReadOnlySpan<Color> colours = CollectionsMarshal.AsSpan(m.Colors);
            ReadOnlySpan<Vector2> uvs = CollectionsMarshal.AsSpan(m.UVs), uv2s = CollectionsMarshal.AsSpan(m.UV2s);
            ReadOnlySpan<float> move1 = CollectionsMarshal.AsSpan(m.Move1), move2 = CollectionsMarshal.AsSpan(m.Move2);
            count = Math.Min(count, m.VertexCount - from);
            vertices.Slice(from, count).CopyTo(where);
            for (int i = 0; i < count; i++)
            {
                int v = from + i;
                Vector2 n = normals[v].OctahedronEncode();
                facing[i * 2] = (ushort)Math.Clamp(n.X * 65535f, 0f, 65535f);
                facing[i * 2 + 1] = (ushort)Math.Clamp(n.Y * 65535f, 0f, 65535f);
                Span<float> o = other.Slice(i * step, step);
                Color c = colours[v];
                Span<byte> rgba = MemoryMarshal.AsBytes(o[..1]);
                for (int k = 0; k < 4; k++) rgba[k] = (byte)Math.Clamp(c[k] * 255f, 0f, 255f);
                (o[1], o[2], o[3], o[4]) = (uvs[v].X, uvs[v].Y, uv2s[v].X, uv2s[v].Y);
                if (!moves) continue;
                move1.Slice(v * 4, 4).CopyTo(o[5..]);
                move2.Slice(v * 4, 4).CopyTo(o[9..]);
            }
        }

        /// <summary>Draws it, or what changed of it (main thread).</summary>
        public void Show(DeviceDraws under, string name, Material material)
        {
            if (Node == null)
            {
                var surface = new Godot.Collections.Dictionary
                {
                    ["primitive"] = (int)Mesh.PrimitiveType.Triangles, ["format"] = (long)Format, ["vertex_data"] = _wheres, ["attribute_data"] = _others, ["vertex_count"] = Corners.Size,
                    ["index_data"] = _triangles, ["index_count"] = Triangles.Size, ["aabb"] = _box, ["material"] = material,
                };
                _mesh = new ArrayMesh();
                _mesh.Set("_surfaces", new Godot.Collections.Array { surface }); // (a whole surface as bytes, as a saved mesh is read in)
                Node = new MeshInstance3D { Name = name, Mesh = _mesh, ProcessMode = Godot.Node.ProcessModeEnum.Disabled }; // never processes: a zone's mode passes it by (StructureShapes)
                under._under.AddChild(Node);
                under._fresh?.Invoke(Node);
                _wheres = _others = _triangles = null;
                return;
            }
            foreach (var (first, wheres, facings, others) in _corners)
            {
                _mesh.SurfaceUpdateVertexRegion(0, first * Where, wheres);
                _mesh.SurfaceUpdateVertexRegion(0, Corners.Size * Where + first * Facing, facings);
                _mesh.SurfaceUpdateAttributeRegion(0, first * Stride, others);
            }
            foreach (var (first, triangles) in _drawn) RenderingServer.MeshSurfaceUpdateIndexRegion(_mesh.GetRid(), 0, first * Step, triangles);
            _corners.Clear();
            _drawn.Clear();
            if (_grew) Node.CustomAabb = _box;
            _grew = false;
        }

        Mesh.ArrayFormat Format => Mesh.ArrayFormat.FormatVertex | Mesh.ArrayFormat.FormatNormal | Mesh.ArrayFormat.FormatColor | Mesh.ArrayFormat.FormatTexUV | Mesh.ArrayFormat.FormatTexUV2 | Mesh.ArrayFormat.FormatIndex
            | (Moving ? Mesh.ArrayFormat.FormatCustom1 | Mesh.ArrayFormat.FormatCustom2 | MeshBuffers.MoveFormat : 0) | (Mesh.ArrayFormat)(long)RenderingServer.ArrayFormat.FlagFormatCurrentVersion;
    }

    /// <summary>A chunk's drawings of one material, and where in them each device is. The first holds just what is there as the chunk is first drawn; one more comes with a device that finds no room, with room for the next.</summary>
    sealed class Pages
    {
        readonly string _name;
        readonly List<Page> _pages = new();
        readonly List<MeshInstance3D> _empty = new();
        readonly Dictionary<Int3, Place> _at = new();
        int _named;

        public Pages(string name) => _name = name;

        public IEnumerable<GeometryInstance3D> Nodes => _pages.Where(p => p.Node != null).Select(p => p.Node);

        public void Change(IEnumerable<Int3> gone, IEnumerable<(Int3 At, MeshBuffers Faces)> come)
        {
            var left = new List<Place>();
            foreach (Int3 at in gone)
            {
                if (!_at.Remove(at, out Place was)) continue;
                was.In.Leave(was);
                left.Add(was);
            }
            var rest = new List<(Int3 At, MeshBuffers Faces)>();
            foreach (var (at, faces) in come)
            {
                if (faces.VertexCount == 0) continue;
                if (_pages.Find(p => p.Holds(faces)) is Page has) _at[at] = has.Put(faces);
                else rest.Add((at, faces));
            }
            if (rest.Count > 0)
            {
                int spare = _pages.Count == 0 ? 0 : Math.Clamp(_pages.Sum(p => p.Corners.Lots), 64, 512);
                var page = new Page(Math.Max(spare, rest.Sum(r => Page.LotsOf(r.Faces).Corners)), Math.Max(spare, rest.Sum(r => Page.LotsOf(r.Faces).Triangles)),
                    rest.Any(r => r.Faces.Move1.Count > 0), rest.Select(r => Page.Box(r.Faces)).Aggregate((a, b) => a.Merge(b)));
                _pages.Add(page);
                foreach (var (at, faces) in rest) _at[at] = page.Put(faces);
            }
            foreach (Place was in left) was.In.Clear(was);
            _empty.AddRange(_pages.Where(p => p.Empty && p.Node != null).Select(p => p.Node));
            _pages.RemoveAll(p => p.Empty);
        }

        public void Show(DeviceDraws under, Material material)
        {
            foreach (MeshInstance3D n in _empty) n.QueueFree();
            _empty.Clear();
            foreach (Page p in _pages) p.Show(under, p.Node == null ? _name + _named++ : null, material);
        }
    }
}

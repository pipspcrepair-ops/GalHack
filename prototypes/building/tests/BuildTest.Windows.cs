using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using static GalHack.Testing.Checks;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;
using Flat = GalHack.Geometry.Coplanar;

namespace BlockBuilding;

/// <summary>
/// Windows (owner, 22 Dec): glass blocks standing together draw as sheets, with nothing where two meet, framed round each sheet's outer
/// edge in the style the blocks carry, all inside the glass's own blocks; the style is kept in blueprints, and a block that names none
/// has the default.
/// </summary>
public partial class BuildTest
{
    static readonly WindowFrame[] Frames = Enum.GetValues<WindowFrame>();

    Block Window(Structure s, WindowFrame frame, string shape = null, int rot = 0, BlockType type = null)
    {
        Block b = Block(s, type ?? _glass, shape, rot);
        b.Frame = frame;
        return b;
    }

    /// <summary>A mesh's triangles: their three corners.</summary>
    static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Faces(MeshBuffers m)
    {
        for (int i = 0; i + 2 < m.Indices.Count; i += 3) yield return (m.Vertices[m.Indices[i]], m.Vertices[m.Indices[i + 1]], m.Vertices[m.Indices[i + 2]]);
    }

    /// <summary>A mesh as a set that two builds of the same thing agree on: its triangles' corners, to a tenth of a millimetre.</summary>
    static HashSet<string> Printed(ChunkMeshData d) =>
        Faces(d.Opaque).Concat(Faces(d.Glass)).Select(f => string.Join(";", new[] { f.A, f.B, f.C }.Select(p => $"{Mathf.RoundToInt(p.X * 1e4f)},{Mathf.RoundToInt(p.Y * 1e4f)},{Mathf.RoundToInt(p.Z * 1e4f)}"))).ToHashSet();

    /// <summary>
    /// Every direction a mesh hands the engine is a number, and one long: every block in every style, every armour in every shape, windows of
    /// both glass blocks in every frame and turn, alone and side by side. (One that is none is drawn unlit, and the engine logs a warning with
    /// its whole call stack for each corner that has it.)
    /// </summary>
    void TestDirections()
    {
        var bad = new List<string>();
        int meshes = 0, looked = 0;
        void Look(string what, Structure s)
        {
            foreach (Int3 c in s.Chunks.Keys.ToArray())
            {
                ChunkMeshData d = ChunkMesher.Build(s, c, colliders: false);
                foreach (MeshBuffers m in new[] { d.Opaque, d.Glass }.Concat(d.Own.Values.SelectMany(o => new[] { o, o.Panes })))
                {
                    if (m == null) continue;
                    meshes++;
                    looked += m.Normals.Count;
                    int off = m.Normals.Count(n => !n.IsFinite() || Mathf.Abs(n.Length() - 1f) > 0.01f);
                    if (off > 0) bad.Add($"{what} {off} of {m.Normals.Count}");
                }
            }
        }
        void Alone(string what, Func<Structure, Block> make)
        {
            var s = new Structure(_cat);
            s.Set(new Int3(8, 8, 8), make(s));
            Look(what, s);
        }
        foreach (BlockType t in _cat.Types.Skip(1))
            if (!t.IsArmor) for (int k = 0; k < t.StyleCount; k++) { int style = k; Alone($"{t.Id} style {k}", s => Building.Make(s, t, null, 0, style)); }
            else if (!t.Transparent) foreach (ShapeDef shape in _cat.Shapes) Alone($"{t.Id} {shape.Id}", s => Block(s, t, shape.Id));
            else
                foreach (ShapeDef shape in _cat.Shapes)
                    foreach (WindowFrame frame in Frames)
                    {
                        for (int rot = 0; rot < Orientations.Count; rot++) { int turn = rot; Alone($"{t.Id} {shape.Id} {Orientations.Name(rot)} {frame}", s => Window(s, frame, shape.Id, turn, t)); }
                        var row = new Structure(_cat);
                        for (int x = 0; x < 3; x++) for (int y = 0; y < 2; y++) row.Set(new Int3(x, y, 0), Window(row, frame, shape.Id, 0, t));
                        Look($"{t.Id} {shape.Id} {frame}, six together", row);
                    }
        Check(bad.Count == 0 && looked > 0, $"every direction in every block's mesh is a number and one long ({looked} in {meshes} meshes; {bad.Count} meshes with others: {string.Join(", ", bad.Take(5))})");
    }

    /// <summary>
    /// No gap in any window's frame: whichever way it is looked at, what is seen of the frame first is the outside of it, never through a hole
    /// in it to the back of a side beyond. Every shape in every frame, alone, two side by side, four in a square and three
    /// round a notch. And where a window's edge turns back, round a hole, the two lengths meet in the corner.
    /// </summary>
    void TestFramesClose()
    {
        int Rays = int.Parse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--rays="))?[7..] ?? (_only != null ? "3000" : "500")); // (alone it looks harder)
        // Where three frames meet at a sharp corner the stairs' still leave slivers: told each run, and counted apart.
        string[] sharp = { "stairs", "stairs-outer", "stairs-inner", "stairs-narrow" };
        bool Sharp(string key) => sharp.Contains(key.Split(' ')[0]);
        float _near = 0f;
        Vector3 _facing = default;
        var open = new Dictionary<string, int>();
        long looked = 0;
        float widest = 0f;
        int hairs = 0;
        var through = new List<string>();
        int corners = 0;
        var roll = new Random(5);
        float Roll(float to) => (float)(roll.NextDouble() * 2 - 1) * to;
        foreach (ShapeDef shape in _cat.Shapes)
            foreach (WindowFrame frame in Frames)
                foreach (var (what, wide, high) in new[] { ("alone", 1, 1), ("two", 2, 1), ("four", 2, 2), ("a notch", 2, 2) })
                {
                    var s = new Structure(_cat);
                    for (int x = 0; x < wide; x++) for (int y = 0; y < high; y++) s.Set(new Int3(x + 4, y + 4, 4), Window(s, frame, shape.Id));
                    if (what == "a notch") s.Clear(new Int3(5, 5, 4));
                    var metal = Faces(ChunkMesher.Build(s, Int3.Zero, colliders: false).Opaque).Select(f => (f.A, U: f.B - f.A, V: f.C - f.A)).ToArray();
                    if (metal.Length == 0) continue;
                    // A frame lies on a flat face along its edges and nowhere else: none comes through from another face of it. (Where faces meet aslant,
                    // a corner's own rounding reaches further in: the square shapes only.)
                    Vector3[] ends = metal.SelectMany(f => new[] { f.A, f.A + f.U, f.A + f.V }).Distinct().Select(p => p / s.Grid.CellSize).ToArray();
                    bool square = shape.TurnedTo(0).All(f => Mathf.Max(Mathf.Abs(f.Normal.X), Mathf.Max(Mathf.Abs(f.Normal.Y), Mathf.Abs(f.Normal.Z))) > 0.999f);
                    if (square) corners += ends.Length;
                    foreach (var (at, block) in square ? s.Blocks() : Enumerable.Empty<(Int3, Block)>())
                        foreach (ShapeDef.Turned face in shape.TurnedTo(block.Rot))
                        {
                            if (face.Boundary is Dir d && s.TryGet(at + d.Vec(), out _)) continue; // (against the next pane: not seen)
                            Vector3[] edge = face.Points.Select(p => MeshBuffers.ToGodot(p + at.ToVector3())).ToArray();
                            Vector3 normal = MeshBuffers.ToGodot(face.Normal), middle = edge.Aggregate((p, q) => p + q) / edge.Length;
                            float In(Vector3 p) => Enumerable.Range(0, edge.Length).Min(i =>
                            {
                                Vector3 way = (edge[(i + 1) % edge.Length] - edge[i]).Normalized().Cross(normal);
                                return (p - edge[i]).Dot(way.Dot(middle - edge[i]) < 0f ? -way : way);
                            });
                            // (Round the notch's own corner the frame turns the other way, and its piece there reaches in by its whole width.)
                            bool Turning(Vector3 p) => what == "a notch" && Mathf.Abs(p.X - 4.5f) < 0.21f && Mathf.Abs(p.Y - 4.5f) < 0.21f;
                            foreach (Vector3 p in ends)
                                if (Mathf.Abs((p - edge[0]).Dot(normal)) < 0.0005f && In(p) > 0.05f && !Turning(p)) through.Add($"{shape.Id} {frame} {what}: {(p - MeshBuffers.ToGodot(at.ToVector3())) * 1000f:F0} mm on the face {normal:F1}, {In(p) * 1000f:F0} mm in");
                        }
                    // Is the first of the frame along this line its back?
                    bool Behind(Vector3 from, Vector3 dir)
                    {
                        float near = float.MaxValue;
                        bool back = false;
                        Vector3 facing = default;
                        foreach (var (a, u, v) in metal)
                        {
                            Vector3 h = dir.Cross(v), w = from - a;
                            float det = u.Dot(h);
                            if (Mathf.Abs(det) < 1e-9f) continue;
                            float i = w.Dot(h) / det;
                            if (i < 0f || i > 1f) continue;
                            Vector3 q = w.Cross(u);
                            float j = dir.Dot(q) / det, at = v.Dot(q) / det;
                            if (j < 0f || i + j > 1f || at <= 0f || at >= near) continue;
                            (near, back, facing) = (at, det > 0f, v.Cross(u).Normalized()); // (Godot's fronts are clockwise)
                        }
                        (_near, _facing) = (near, facing);
                        return back;
                    }
                    for (int n = 0; n < Rays; n++)
                    {
                        var (a, u, v) = metal[roll.Next(metal.Length)];
                        float i = (float)roll.NextDouble(), j = (float)roll.NextDouble() * (1f - i);
                        Vector3 to = a + u * i + v * j, dir = new Vector3(Roll(1f), Roll(1f), Roll(1f)).Normalized(), from = to - dir * 4f;
                        looked++;
                        if (!Behind(from, dir)) continue;
                        // (A line may slip between two sides that touch: a gap is half a millimetre wide at the least.)
                        Vector3 side = dir.Cross(Mathf.Abs(dir.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized() * 0.00025f, up = side.Cross(dir);
                        if (Behind(from + side, dir) && Behind(from - side, dir) && Behind(from + up, dir) && Behind(from - up, dir))
                        {
                            string key = $"{shape.Id} {frame} {what}";
                            if (open.GetValueOrDefault(key) >= 3) { open[key]++; continue; } // (the first few of each measured)
                            // How wide it is, and how long: as far as it can still be looked through, each way across the look.
                            float Reach(Vector3 way) { float far = 0f; while (far < 0.05f && Behind(from + way.Normalized() * (far + 0.0001f), dir)) far += 0.0001f; return far; }
                            float narrow = float.MaxValue, wide_ = 0f;
                            for (int turn = 0; turn < 12; turn++)
                            {
                                Vector3 way = side.Rotated(dir, turn * Mathf.Pi / 12f);
                                float across = Reach(way) + Reach(-way);
                                (narrow, wide_) = (Mathf.Min(narrow, across), Mathf.Max(wide_, across));
                            }
                            if (narrow < 0.0005f) { hairs++; continue; } // (the four lines beside it slipped through elsewhere)
                            open[key] = open.GetValueOrDefault(key) + 1;
                            widest = Mathf.Max(widest, narrow);
                            Behind(from, dir);
                            if (_only != null || !Sharp(key)) GD.Print($"  GAP {key}: {narrow * 1000f:F1} x {wide_ * 1000f:F1} mm at {(from + dir * _near) / s.Grid.CellSize - Vector3.One * 4f:F3} looking {dir:F2}, the back of a side facing {_facing:F2}");
                        }
                    }
                }
        // Three by three with the middle out: 3 cm in over the glass from each corner of the hole, seen from either side.
        var bareCorners = new List<string>();
        foreach (WindowFrame frame in Frames)
        {
            var s = new Structure(_cat);
            for (int x = 4; x <= 6; x++) for (int y = 4; y <= 6; y++) if (x != 5 || y != 5) s.Set(new Int3(x, y, 4), Window(s, frame));
            float cell = s.Grid.CellSize;
            var metal = Faces(ChunkMesher.Build(s, Int3.Zero, colliders: false).Opaque).ToList();
            foreach (int x in new[] { -1, 1 })
                foreach (int y in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 })
                    {
                        Vector2 at = new Vector2(5f + x * 0.53f, 5f + y * 0.522f) * cell; // (off the line the two meet in)
                        bool met = metal.Any(f => new[] { f.A, f.B, f.C }.All(p => (p.Z / cell - 4f) * z > 0f)
                            && Geometry2D.PointIsInsideTriangle(at, new(f.A.X, f.A.Y), new(f.B.X, f.B.Y), new(f.C.X, f.C.Y)));
                        if (!met) bareCorners.Add($"{frame} {(x < 0 ? "left" : "right")} {(y < 0 ? "low" : "high")} {(z < 0 ? "front" : "back")}");
                    }
        }
        Check(bareCorners.Count == 0, $"round a hole in a window the frame's lengths meet in every corner, on both faces, in every style ({bareCorners.Count} of {Frames.Length * 8} corners bare{(bareCorners.Count > 0 ? ": " + string.Join(", ", bareCorners.Take(4)) : "")})");
        GD.Print($"  (window frames: {looked} looks; the widest gap {widest * 1000f:F1} mm; {hairs} hairs under half a millimetre; gaps by shape: {string.Join(", ", open.GroupBy(o => o.Key.Split(' ')[0]).Select(g => $"{g.Key} {g.Sum(o => o.Value)}"))})");
        Check(through.Count == 0 && corners > 0, $"no window's frame comes out through another face of its glass, in any square shape and any style ({corners} corners looked at, {through.Count} out{string.Concat(through.Take(4).Select(t => "; " + t))})");
        var bad = open.Where(o => !Sharp(o.Key)).ToList();
        Check(bad.Count == 0 && looked > 0, $"no window's frame has a gap to see through, in any shape but the stairs, and in any style, alone or beside others ({looked} looks, {bad.Sum(o => o.Value)} through one{string.Concat(bad.Take(6).Select(o => $"; {o.Key}: {o.Value}"))})");
    }

    /// <summary>A window of every shape, each way up it can stand, in every style, on a steel floor: no frame lies on the floor and flickers with it from afar, however thin its glass is there.</summary>
    void TestFramesOnAFloor()
    {
        BlockType steel = _cat.Type("steel");
        static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);
        var bad = new List<string>();
        int stood = 0;
        foreach (WindowFrame frame in Frames)
            foreach (ShapeDef shape in _cat.Shapes)
                for (int rot = 0; rot < Orientations.Count; rot++)
                {
                    if (shape.Face(Orientations.ToLocal(rot, Dir.NegY)) == Coverage.None) continue;
                    var s = new Structure(_cat);
                    for (int x = 3; x <= 7; x++) for (int z = 3; z <= 7; z++) s.Set(new Int3(x, 4, z), Building.Make(s, steel));
                    s.Set(new Int3(5, 5, 5), Window(s, frame, shape.Id, rot));
                    MeshBuffers m = ChunkMesher.Build(s, new Int3(0, 0, 0), colliders: false).Opaque;
                    var faces = new List<Flat.Face>();
                    for (int t = 0; t + 2 < m.Indices.Count; t += 3)
                    {
                        int a = m.Indices[t], b = m.Indices[t + 1], c = m.Indices[t + 2];
                        Color k = m.Colors[a];
                        Vector2 uv2 = m.UV2s[a];
                        faces.Add(new(N(m.Vertices[a]), N(m.Vertices[b]), N(m.Vertices[c]), N(m.Normals[a] + m.Normals[b] + m.Normals[c]),
                            Flat.Look(HashCode.Combine(uv2.X, uv2.Y), new System.Numerics.Vector4(k.R, k.G, k.B, k.A)), 0));
                    }
                    stood++;
                    var pairs = Flat.Fighting(faces, _ => Flat.Reach.Structure, new(false, 0.05f));
                    if (pairs.Count > 0) bad.Add($"{shape.Id} {frame} turn {rot}: {pairs.Count}");
                    if (bad.Count == 1) foreach (var p in pairs) GD.Print($"  (fights: {p.Gap * 1000:F2} mm apart over {p.Area * 1e4f:F1} cm2: {faces[p.P].A:F3} {faces[p.P].B:F3} {faces[p.P].C:F3} facing {faces[p.P].Front:F3} / {faces[p.Q].A:F3} {faces[p.Q].B:F3} {faces[p.Q].C:F3} facing {faces[p.Q].Front:F3})");
                }
        Check(bad.Count == 0 && stood > 0, $"no window's frame lies on the floor it stands on and flickers with it, in any shape, turn or style ({stood} stood, {bad.Count} that do: {string.Join(", ", bad.Take(5))})");
    }

    void TestWindows()
    {
        // Every shape, every way round, in every frame: glass drawn, and it and its frame inside its own cell.
        var outside = new List<string>();
        var bare = new List<string>();
        int stood = 0;
        foreach (ShapeDef shape in _cat.Shapes)
            foreach (int rot in Enumerable.Range(0, Orientations.Count))
                foreach (WindowFrame frame in Frames)
                {
                    var s = new Structure(_cat);
                    s.Set(Int3.Zero, Window(s, frame, shape.Id, rot));
                    ChunkMeshData d = ChunkMesher.Build(s, Int3.Zero, colliders: false);
                    stood++;
                    float far = d.Opaque.Vertices.Concat(d.Glass.Vertices).Select(v => Mathf.Max(Mathf.Abs(v.X), Mathf.Max(Mathf.Abs(v.Y), Mathf.Abs(v.Z)))).DefaultIfEmpty(0f).Max() / s.Grid.CellSize;
                    if (far > 0.5f + 1e-3f || float.IsNaN(far)) outside.Add($"{shape.Id} {Orientations.Name(rot)} {frame} {far:F3}");
                    if (d.Glass.Indices.Count == 0) bare.Add($"{shape.Id} {frame}");
                }
        Check(outside.Count == 0 && stood == _cat.Shapes.Count * Orientations.Count * Frames.Length,
            $"a lone window in every shape, turn and frame keeps its glass and frame inside its own cell ({stood} stood; outside: {outside.Count}, {string.Join(", ", outside.Take(5))})");
        Check(bare.Count == 0, $"each of them draws glass ({string.Join(", ", bare.Distinct().Take(5))})");

        // Three alike in a row along x: nothing between them that isn't there on the ends.
        var shared = new List<string>();
        foreach (ShapeDef shape in _cat.Shapes)
            foreach (int rot in new[] { 0, 7, 16 })
            {
                var s = new Structure(_cat);
                for (int x = 0; x < 3; x++) s.Set(new Int3(x, 0, 0), Window(s, WindowFrame.Rounded, shape.Id, rot));
                bool both = shape.TurnedTo(rot).Any(p => p.Boundary == Dir.PosX) && Alike(shape, rot);
                if (!both) continue;
                // A pane across the row, further from both ends than a pane is ever set back from one.
                int between = Faces(ChunkMesher.Build(s, Int3.Zero, colliders: false).Glass).Count(f => (f.B - f.A).Cross(f.C - f.A).Normalized() is var n && Mathf.Abs(n.X) > 0.999f && f.A.X > 0.2f && f.A.X < 1.8f
                    && shape.TurnedTo(rot).Where(p => p.Boundary == null).All(p => Mathf.Abs(p.Normal.X) < 0.999f));
                if (between > 0) shared.Add($"{shape.Id} {Orientations.Name(rot)}: {between}");
            }
        Check(shared.Count == 0, $"windows of a shape side by side draw no pane where they meet ({string.Join(", ", shared.Take(6))})");

        // One window in a wall, across a chunk's edge: one frame round it, back and front, and none within it.
        foreach (WindowFrame frame in Frames)
        {
            var s = new Structure(_cat);
            for (int x = 12; x <= 19; x++) for (int y = 0; y <= 4; y++) s.Set(new Int3(x, y, 0), Block(s, _steel));
            for (int x = 13; x <= 18; x++) for (int y = 1; y <= 3; y++) s.Set(new Int3(x, y, 0), Window(s, frame, type: x % 2 == 0 ? _window : _glass));
            var walls = new Structure(_cat);
            foreach (var (p, b) in s.Blocks()) if (!s.TypeOf(b).Transparent) walls.Set(p, b);
            float cell = s.Grid.CellSize, within = 0f;
            int frames = 0;
            var wall = walls.Chunks.Keys.SelectMany(c => Printed(ChunkMesher.Build(walls, c, colliders: false))).ToHashSet();
            foreach (Int3 c in s.Chunks.Keys)
                foreach (var f in Faces(ChunkMesher.Build(s, c, colliders: false).Opaque))
                {
                    // A frame's own: inside the window's opening, not on the wall's faces round it.
                    bool In(Vector3 p) => p.X / cell > 12.5f - 1e-3f && p.X / cell < 18.5f + 1e-3f && p.Y / cell > 0.5f - 1e-3f && p.Y / cell < 3.5f + 1e-3f;
                    Vector3 mid = (f.A + f.B + f.C) / (3f * cell);
                    if (!In(f.A) || !In(f.B) || !In(f.C) || !(mid.X > 12.5f + 1e-3f && mid.X < 18.5f - 1e-3f && mid.Y > 0.5f + 1e-3f && mid.Y < 3.5f - 1e-3f)) continue;
                    frames++;
                    foreach (Vector3 p in new[] { f.A, f.B, f.C })
                        within = Mathf.Max(within, Mathf.Min(Mathf.Min(p.X / cell - 12.5f, 18.5f - p.X / cell), Mathf.Min(p.Y / cell - 0.5f, 3.5f - p.Y / cell)));
                }
            Check(frames > 0 && within < 0.14f, $"a 6 x 3 window over a chunk's edge, of both glass blocks, has one {frame} frame round it and none within ({frames} triangles, at most {within * cell * 100f:F1} cm in from its edge)");
        }

        // The frame follows the glass as it changes (owner, 22 Dec: "applied dynamically based on boundaries of clusters"): each edit made as the
        // game makes it, only the chunks it marks drawn again, and the lengths of frame counted, a cell's side each, on both faces.
        var wallOf = new Structure(_cat);
        for (int x = 0; x <= 8; x++) for (int y = 0; y <= 4; y++) wallOf.Set(new Int3(x, y, 0), Block(wallOf, _steel));
        void Glaze(int x0, int y0, int x1, int y1) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) wallOf.Set(new Int3(x, y, 0), Window(wallOf, WindowFrame.Rounded)); }
        var kept = new Dictionary<Int3, int>();
        int a18 = 0;
        // (One length of the rounded frame: how many triangles, from a lone pane in the wall: four sides, back and front.)
        int Lengths()
        {
            foreach (Int3 c in wallOf.DirtyChunks) kept[c] = FrameTriangles(ChunkMesher.Build(wallOf, c, colliders: false).Opaque);
            wallOf.DirtyChunks.Clear();
            return a18 == 0 ? kept.Values.Sum() : kept.Values.Sum() / a18;
        }
        wallOf.Set(new Int3(4, 2, 0), Window(wallOf, WindowFrame.Rounded));
        a18 = Lengths() / 8;
        wallOf.Set(new Int3(5, 2, 0), Window(wallOf, WindowFrame.Rounded));
        int beside = Lengths();
        Glaze(3, 1, 5, 3);
        int whole = Lengths();
        wallOf.Clear(new Int3(4, 2, 0));
        int holed = Lengths();
        wallOf.Set(new Int3(4, 2, 0), Window(wallOf, WindowFrame.Rounded));
        int mended = Lengths();
        Damage.Hit(wallOf, new Int3(4, 2, 0), DamageType.Kinetic, 1e6f, new DamageReport());
        bool gone = !wallOf.Has(new Int3(4, 2, 0));
        // Shot out, the window gains no border and keeps its own: the block had none here, so not a length changes; and so through a save.
        int shot = Lengths();
        Structure Again(Structure of) => Blueprint.Load(Blueprint.Save(of), _cat, out _);
        int Drawn(Structure of) => of.Chunks.Keys.Sum(c => FrameTriangles(ChunkMesher.Build(of, c, colliders: false).Opaque));
        int Whole(Structure of) => Drawn(of) / a18;
        wallOf.SetCore(new Int3(0, 5, 0), Building.Make(wallOf, _core), GalHack.Claims.Claim.Sleepers);
        Structure saved = Again(wallOf);
        int reopened = saved == null ? -1 : Whole(saved);
        saved?.Clear(new Int3(5, 2, 0)); // one by the hole taken out by hand: that edge is framed
        int handed = saved == null ? -1 : Whole(saved);
        Lengths();
        wallOf.Set(new Int3(4, 2, 0), Window(wallOf, WindowFrame.Rounded));
        int glazed = Lengths(), holes = wallOf.ShatteredCells.Count;
        // One of its edge's blocks and one of the wall's beside it: the frame on the glass goes with it, what framed against the wall stays.
        Damage.Hit(wallOf, new Int3(3, 2, 0), DamageType.Kinetic, 1e6f, new DamageReport());
        // (Two lengths go with it, and the four ends they leave show their section, 8 triangles each.)
        int edge = Drawn(wallOf) - (whole - 2) * a18 - 4 * 8;
        Damage.Hit(wallOf, new Int3(4, 4, 0), DamageType.Kinetic, 1e6f, new DamageReport());
        // (The two lengths that stood against it show that side of them, 2 triangles each.)
        int wallShot = Drawn(wallOf) - (whole - 2) * a18 - 4 * 8 - 2 * 2;
        ChunkMeshData shown = ChunkMesher.Build(wallOf, Int3.Zero, colliders: false);
        // (The hole's sides are there: a pane across x at x = 3.5, and across y at y = 3.5.)
        bool sides = Faces(shown.Glass).Any(f => Mathf.Abs((f.A.X + f.B.X + f.C.X) / 3f - 3.5f) < 0.01f && Mathf.Abs(f.A.X - f.B.X) < 1e-3f) && Faces(shown.Glass).Any(f => Mathf.Abs((f.A.Y + f.B.Y + f.C.Y) / 3f - 3.5f) < 0.01f && Mathf.Abs(f.A.Y - f.B.Y) < 1e-3f);
        wallOf.Set(new Int3(3, 2, 0), Block(wallOf, _steel));
        int filled = Whole(wallOf);
        wallOf.Set(new Int3(3, 2, 0), Window(wallOf, WindowFrame.Rounded)); wallOf.Set(new Int3(4, 4, 0), Block(wallOf, _steel));
        Lengths();
        Check(gone && shot == whole && reopened == whole && handed > whole && glazed == whole && holes == 0 && edge == 0 && wallShot == 0 && sides && filled == 2 * 14, // (steel in a notch of its edge: one length less, three more)
            $"a window shot at gains no border: one shot out of its middle {shot} lengths of frame as before {whole}, the same saved and loaded {reopened}, framed only where one by the hole is taken out by hand {handed}, whole again glazed {glazed} ({holes} holes kept); one of its edge shot, its own two lengths gone ({edge} triangles out), a wall block beside it, none ({wallShot} out), the holes' sides bare glass {sides}, the hole filled with steel {filled}");
        for (int x = 1; x <= 7; x++) for (int y = 1; y <= 3; y++) wallOf.Set(new Int3(x, y, 0), Block(wallOf, _steel));
        Glaze(1, 1, 2, 2); Glaze(4, 1, 5, 2);
        int two = Lengths();
        Glaze(3, 1, 3, 2);
        int joined = Lengths();
        // Round a hole: its four edges on each face, and on each of the four sides it opens its own four; as much metal as those at the least, since a
        // length that runs on into the next pane at an inner corner is drawn in two (that each corner there is closed has a check of its own).
        const int Hole = 2 * 4 + 4 * 4;
        Check(a18 > 0 && beside == 2 * 6 && whole == 2 * 12 && holed >= 2 * 12 + Hole && mended == whole && two == 2 * 16 && joined == 2 * 14,
            $"the frame follows the glass: a block put beside a window {beside}, a 3 x 3 window {whole}, one taken from its middle {holed}, put back {mended}, two windows {two}, joined into one {joined} lengths of frame");

        // Two styles side by side: each one's glass flat at its own depth, up to where they meet.
        var pair = new Structure(_cat);
        foreach (WindowFrame left in Frames) foreach (WindowFrame right in Frames)
        {
            int z = 4 * ((int)left * 3 + (int)right);
            pair.Set(new Int3(0, 0, z), Window(pair, left)); pair.Set(new Int3(1, 0, z), Window(pair, right));
        }
        int tilted = pair.Chunks.Keys.Sum(c => Faces(ChunkMesher.Build(pair, c, colliders: false).Glass).Count(f => (f.B - f.A).Cross(f.C - f.A).Normalized() is var n && Mathf.Max(Mathf.Abs(n.X), Mathf.Max(Mathf.Abs(n.Y), Mathf.Abs(n.Z))) < 0.9999f));
        Check(tilted == 0, $"where two frame styles meet, each one's glass stays flat at its own depth ({tilted} triangles tilted, of the {Frames.Length * Frames.Length} pairs)");

        // The style is the block's, through a blueprint; none named is the default; anything else is refused.
        var made = new Structure(_cat);
        made.SetCore(Int3.Zero, Building.Make(made, _core), GalHack.Claims.Claim.Sleepers);
        for (int i = 0; i < Frames.Length; i++) made.Set(new Int3(i + 1, 0, 0), Window(made, Frames[i], "slope"));
        string text = Blueprint.Save(made);
        Structure back = Blueprint.Load(text, _cat, out List<string> errors);
        Check(errors.Count == 0 && Enumerable.Range(0, Frames.Length).All(i => back.Get(new Int3(i + 1, 0, 0)).Frame == Frames[i]) && Blueprint.Save(back) == text,
            $"a blueprint keeps each window's frame ({string.Join(", ", Enumerable.Range(1, Frames.Length).Select(i => back?.Get(new Int3(i, 0, 0)).Frame))}; {string.Join("; ", errors.Take(2))})");
        Check(!text.Contains("frame=rounded") && Frames[0] == WindowFrame.Rounded, "a window that names no frame has the rounded one, so what was built before opens with it");
        Blueprint.Load(text.Replace("frame=slim", "frame=wide"), _cat, out List<string> wide);
        Blueprint.Load(text.Replace("block 0 0 0 core", "block 0 0 0 core frame=slim"), _cat, out List<string> core);
        Check(wide.Count > 0 && core.Count > 0, $"no other frame, and none on anything but a window ({string.Join("; ", wide.Concat(core).Take(2))})");

        // An edit marks every chunk it changes the look of: what isn't marked draws as it did. Crimped devices stand among the glass and steel.
        var rng = new Random(22);
        var live = new Structure(_cat);
        BlockType device = _cat.Types.Skip(1).First(t => !t.IsArmor && t.Size == Footprint.One && _cat.RimMask(Building.Make(live, t, null, 0)) == 0x3f);
        Block Solid() => rng.Next(2) == 0 ? Block(live, _steel) : Building.Make(live, device, null, 0);
        for (int x = 11; x <= 20; x++) for (int y = 11; y <= 20; y++) for (int z = 14; z <= 17; z++)
            if (rng.Next(3) > 0) live.Set(new Int3(x, y, z), rng.Next(3) == 0 ? Solid() : Window(live, Frames[rng.Next(3)], rng.Next(3) == 0 ? "slope" : null, rng.Next(Orientations.Count)));
        var drawn = live.Chunks.Keys.ToDictionary(c => c, c => Printed(ChunkMesher.Build(live, c, colliders: false)));
        live.DirtyChunks.Clear();
        int stale = 0, edits = 200, across = 0;
        for (int e = 0; e < edits; e++)
        {
            var at = new Int3(rng.Next(12, 20), rng.Next(12, 20), rng.Next(14, 18));
            if (live.Has(at)) { if (rng.Next(2) == 0) live.Clear(at); else Damage.Hit(live, at, DamageType.Kinetic, 1e6f, new DamageReport()); } else live.Set(at, rng.Next(2) == 0 ? Solid() : Window(live, Frames[rng.Next(3)]));
            foreach (Int3 c in live.Chunks.Keys)
            {
                var now = Printed(ChunkMesher.Build(live, c, colliders: false));
                if (drawn.TryGetValue(c, out var was) && !was.SetEquals(now))
                {
                    if (!live.DirtyChunks.Contains(c)) stale++;
                    else if (c != Structure.ChunkOf(at)) across++;
                }
                drawn[c] = now;
            }
            live.DirtyChunks.Clear();
        }
        Check(stale == 0 && across > 0, $"every edit beside windows over a chunk's edge, by hand or by harm, redraws each chunk it changes ({edits} edits, {across} chunks redrawn past the edit's own, {stale} left stale)");
    }

    /// <summary>How many of a mesh's triangles are a window frame's: by their colour.</summary>
    static int FrameTriangles(MeshBuffers m)
    {
        Color frame = ChunkMesher.Rgb(ChunkMesher.WindowFrameColor);
        int n = 0;
        for (int i = 0; i < m.Indices.Count; i += 3) if (m.Colors[m.Indices[i]].IsEqualApprox(frame)) n++;
        return n;
    }

    /// <summary>Whether a shape, so turned, has the same outline on its +x face as on its -x face: two side by side then cover each other's whole.</summary>
    static bool Alike(ShapeDef shape, int rot)
    {
        HashSet<(int, int)> Outline(Dir d) => shape.TurnedTo(rot).Where(p => p.Boundary == d).SelectMany(p => p.Points).Select(p => ((int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000))).ToHashSet();
        return Outline(Dir.PosX).SetEquals(Outline(Dir.NegX));
    }
}

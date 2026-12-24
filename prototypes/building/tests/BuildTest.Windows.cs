using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using static GalHack.Testing.Checks;
using Block = GalHack.Structures.Block;
using Structure = GalHack.Structures.Structure;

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
        // Round a hole: its four edges on each face, and on each of the four sides it opens its own four.
        const int Hole = 2 * 4 + 4 * 4;
        Check(a18 > 0 && beside == 2 * 6 && whole == 2 * 12 && holed == 2 * 12 + Hole && mended == whole && two == 2 * 16 && joined == 2 * 14,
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

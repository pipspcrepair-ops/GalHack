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

        // An edit marks every chunk it changes the look of: what isn't marked draws as it did.
        var rng = new Random(22);
        var live = new Structure(_cat);
        for (int x = 11; x <= 20; x++) for (int y = 11; y <= 20; y++) for (int z = 14; z <= 17; z++)
            if (rng.Next(3) > 0) live.Set(new Int3(x, y, z), rng.Next(3) == 0 ? Block(live, _steel) : Window(live, Frames[rng.Next(3)], rng.Next(3) == 0 ? "slope" : null, rng.Next(Orientations.Count)));
        var drawn = live.Chunks.Keys.ToDictionary(c => c, c => Printed(ChunkMesher.Build(live, c, colliders: false)));
        live.DirtyChunks.Clear();
        int stale = 0, edits = 60;
        for (int e = 0; e < edits; e++)
        {
            var at = new Int3(rng.Next(12, 20), rng.Next(12, 20), rng.Next(14, 18));
            if (live.Has(at)) live.Clear(at); else live.Set(at, rng.Next(2) == 0 ? Block(live, _steel) : Window(live, Frames[rng.Next(3)]));
            foreach (Int3 c in live.Chunks.Keys)
            {
                var now = Printed(ChunkMesher.Build(live, c, colliders: false));
                if (!live.DirtyChunks.Contains(c) && drawn.TryGetValue(c, out var was) && !was.SetEquals(now)) stale++;
                drawn[c] = now;
            }
            live.DirtyChunks.Clear();
        }
        Check(stale == 0, $"every edit beside windows over a chunk's edge redraws each chunk it changes ({edits} edits, {stale} left stale)");
    }

    /// <summary>Whether a shape, so turned, has the same outline on its +x face as on its -x face: two side by side then cover each other's whole.</summary>
    static bool Alike(ShapeDef shape, int rot)
    {
        HashSet<(int, int)> Outline(Dir d) => shape.TurnedTo(rot).Where(p => p.Boundary == d).SelectMany(p => p.Points).Select(p => ((int)MathF.Round(p.Y * 1000), (int)MathF.Round(p.Z * 1000))).ToHashSet();
        return Outline(Dir.PosX).SetEquals(Outline(Dir.NegX));
    }
}

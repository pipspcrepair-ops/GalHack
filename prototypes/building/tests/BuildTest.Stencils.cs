using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace BlockBuilding;

/// <summary>What can be stencilled on a face (<see cref="Stencils"/>): the set's symbols, the counted marks and the deck markers.</summary>
public partial class BuildTest
{
    void TestStencils()
    {
        // Every one, on every side of a block and turned every way, over a pattern and in a colour of its own.
        Structure s = NewShip();
        var rng = new Random(37);
        var painted = new Dictionary<(Int3, Dir), Paint>();
        int cells = 0;
        for (int i = 0; i < Stencils.Names.Count; i++)
        {
            var at = new Int3(cells % 8 + 1, cells / 8 % 8, cells / 64);
            cells++;
            s.Set(at, Block(s, _steel));
            foreach (Dir d in Dirs.All)
            {
                Paint p = (Paint.Solid((uint)rng.Next(1 << 24)) with { Pattern = (Pattern)rng.Next(5), Grime = (byte)rng.Next(4) })
                    .WithStencil(Stencils.Names[i], (uint)rng.Next(1 << 24), (i + (int)d) % 4);
                if (Building.PaintFace(s, at, d, p)) painted[(at, d)] = p;
            }
        }
        Structure loaded = Blueprint.Load(Blueprint.Save(s), _cat, out var errors);
        Check(loaded != null && errors.Count == 0 && painted.Count == 6 * Stencils.Names.Count && painted.All(x => Building.PaintOf(loaded, x.Key.Item1, x.Key.Item2) == x.Value),
            $"every stencil, turned every way, is the same out of a saved blueprint ({painted.Count} faces{Amiss(errors.Select(e => e.ToString()).ToList())})");

        // As drawn: what the shader reads off a face is the stencil painted on it, its second colour kept to within what an eye can't see.
        var wrong = new List<string>();
        foreach (((Int3 at, Dir d), Paint p) in painted)
        {
            var one = new Structure(_cat);
            one.Set(Int3.Zero, Block(one, _steel));
            Building.PaintFace(one, Int3.Zero, d, p);
            MeshBuffers m = ChunkMesher.Build(one, Int3.Zero, colliders: false).Opaque;
            int v = Enumerable.Range(0, m.VertexCount).First(k => m.Normals[k].Dot(MeshBuffers.ToGodot(d.Normal())) > 0.99f);
            uint accent = (uint)m.UV2s[v].X;
            int flags = (int)m.UV2s[v].Y;
            var (place, turn) = BlockMaterials.StencilOf(flags, accent);
            bool near = Enumerable.Range(0, 3).All(c => Math.Abs((int)(accent >> 8 * c & 255) - (int)(p.Accent >> 8 * c & 255)) <= 3);
            if (place != p.Stencil - Stencils.First || turn != p.StencilTurn || !near || (flags & 7) != (int)p.Pattern || (flags >> BlockMaterials.GrimeShift & 3) != p.Grime)
                wrong.Add($"{Stencils.NameOf(p.Stencil)} turned {p.StencilTurn} on {d} reads as {place} turned {turn}");
        }
        Check(wrong.Count == 0, $"every stencil is drawn as it was painted, on every side, its pattern, grime and colour kept{Amiss(wrong)}");

        // A digit is drawn as it ever was, and no other face reads as having one of the set's.
        wrong.Clear();
        foreach (Paint p in new[] { Paint.Solid(0xe9dfc4).WithStencil('4', 0xc1121f), Paint.Solid(0xe9dfc4).WithPattern(Pattern.Hazard, 0xffffff), Paint.Lit(LampShape.Panel, LightSettings.Make(0xffffff, LightAnim.Pulse, 1f)) })
        {
            var one = new Structure(_cat);
            one.Set(Int3.Zero, Block(one, _steel));
            foreach (Dir d in Dirs.All) Building.PaintFace(one, Int3.Zero, d, p);
            MeshBuffers m = ChunkMesher.Build(one, Int3.Zero, colliders: false).Opaque;
            for (int v = 0; v < m.VertexCount; v++)
                if (BlockMaterials.StencilOf((int)m.UV2s[v].Y, (uint)m.UV2s[v].X).Place >= 0 || !p.IsLamp && (uint)m.UV2s[v].X != p.Accent) { wrong.Add($"{p}"); break; }
        }
        Check(wrong.Count == 0, $"a digit, a bare pattern and glowing paint keep their own colours and show none of the set's{Amiss(wrong)}");

        // The sheet: every cell holds a drawing, no two the same, and a row of marks reads as its count, whole.
        wrong.Clear();
        List<Image> sheet = SignSet.MaskPictures(Stencils.Names.Count);
        var seen = new Dictionary<string, string>();
        for (int i = 0; i < Stencils.Names.Count; i++)
        {
            string name = Stencils.Names[i];
            Image mask = sheet[i];
            int n = mask.GetWidth();
            bool Ink(int x, int y) => mask.GetPixel(x, y).R > 0.5f;
            string print = string.Concat(Enumerable.Range(0, n * n).Select(k => Ink(k % n, k / n) ? '#' : '.'));
            if (!print.Contains('#')) wrong.Add($"{name} is empty");
            if (!seen.TryAdd(print, name)) wrong.Add($"{name} is {seen[print]}");
            string count = name.StartsWith("count_") ? name[6..] : name.Contains("_up") ? name[(name.IndexOf("_up") + 3)..] : name.Contains("_down") ? name[(name.IndexOf("_down") + 5)..] : null;
            if (!int.TryParse(count, out int told)) continue;
            int row = name.Contains("_up") ? n * 47 / 256 : name.Contains("_down") ? n * 209 / 256 : n / 2;
            var runs = new List<int>();
            for (int x = 0, run = 0; x <= n; x++)
                if (x < n && Ink(x, row)) run++;
                else if (run > 0) { runs.Add(run); run = 0; }
            if (runs.Count == 0) { wrong.Add($"{name} has no marks"); continue; }
            // A block is over twice a bar's width; a row of one kind is told by its height, 66 to a bar's 24 and a block's 64.
            int tall = Enumerable.Range(0, n).Count(y => Ink(FirstInk(x => Ink(x, row), n) + 1, y) && (name.StartsWith("count_") || Math.Abs(y - row) < n * 40 / 256));
            float bar = name.StartsWith("count_") ? tall * 24f / 66f : runs.Min();
            int read = runs.Sum(r => r > (name.StartsWith("count_") ? bar * 1.7f : n * 40f / 256f) ? 5 : 1);
            if (read != told || Ink(0, row) || Ink(n - 1, row)) wrong.Add($"{name} reads as {read}{(Ink(0, row) || Ink(n - 1, row) ? ", cut off" : "")}");
        }
        Check(wrong.Count == 0, $"the sheet holds a drawing for each stencil, no two alike, and every row of marks reads whole as its count{Amiss(wrong)}");

        // The side a paint gun's look lands on: every side of every shape that shows, turned every way, is the one its own surface gives.
        wrong.Clear();
        int sides = 0;
        foreach (ShapeDef shape in _cat.Shapes)
            for (int rot = 0; rot < Orientations.Count; rot++)
            {
                var one = new Structure(_cat);
                one.Set(Int3.Zero, Block(one, _steel) with { Shape = (byte)shape.Index, Rot = (byte)rot });
                // Every face of it lands on its own side, or on that of a face lying the same way.
                foreach (ShapeDef.Turned q in shape.TurnedTo(rot))
                    if (Building.SideOf(one, Int3.Zero, q.Normal) is var got && got != q.Slot && !shape.TurnedTo(rot).Any(o => o.Slot == got && System.Numerics.Vector3.Dot(o.Normal, q.Normal) > 0.999f))
                        wrong.Add($"{shape.Id} turned {rot}, a face of {q.Slot} taken for {got}");
                foreach (var side in shape.TurnedTo(rot).GroupBy(q => q.Slot))
                {
                    sides++;
                    if (!side.Any(q => Building.SideOf(one, Int3.Zero, q.Normal) == side.Key)) wrong.Add($"{shape.Id} turned {rot}, {side.Key}");
                }
            }
        Check(wrong.Count == 0, $"every side of every shape, turned every way, can be aimed at and painted ({sides} sides){Amiss(wrong)}");

        // What a blueprint can't mean is said, not guessed.
        string text = Blueprint.Save(loaded);
        foreach (string bad in new[] { "stencil=nosuch", "stencil=arrow:45", "stencil=7:90", "stencil=" })
        {
            Blueprint.Load(text.Replace("stencil=arrow:90", bad), _cat, out var told);
            Check(text.Contains("stencil=arrow:90") && told.Any(e => e.ToString().Contains("stencil")), $"a blueprint with '{bad}' says so");
        }
    }

    static string Amiss(List<string> wrong) => wrong.Count == 0 ? "" : $": {wrong.Count} wrong, {string.Join("; ", wrong.Take(4))}";

    static int FirstInk(Func<int, bool> ink, int n) => Enumerable.Range(0, n).First(ink);
}

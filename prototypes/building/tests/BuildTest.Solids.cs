using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Structures;
using Godot;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>
/// What a block that doesn't fill its cells collides by (<see cref="Solids"/>): one plain box for most, however finely it is drawn (owner, 24 Dec),
/// its faces on what is drawn of it, and more only where a sleeper gets into it or there is open air beside a part of it.
/// A ship's body frees its shapes one at a time, at a cost that goes by the square of their number.
/// </summary>
public partial class BuildTest
{
    /// <summary>The most boxes one block may collide by: a frame's twelve edges.</summary>
    const int MostSolids = 12;

    void TestSolids()
    {
        var kinds = Looks(AllDevices.Where(t => !t.IsDoor)).Where(t => t.Collide != Collide.Cell && t.Parts.Count > 0).Distinct().ToList();
        var rows = new List<(string Name, int Drawn, int Boxes, bool Near, float Proud, double Ms)>();
        foreach (BlockType t in kinds)
        {
            var ways = new HashSet<string>();
            for (int k = 0; k < 8; k++)
            {
                // Each way it stands that shows other parts: its lid open, switched off, in its other mode.
                var b = new Block { Flags = (BlockFlags)k };
                if (!ways.Add(string.Join(",", t.Parts.Select(p => p.Shows(b) ? 1 : 0)))) continue;
                List<SolidBox> drawn = Solids.Drawn(t, b);
                if (drawn.Count == 0) continue;
                var clock = Stopwatch.StartNew();
                SolidBox[] boxes = Solids.Of(t, b);
                double ms = clock.Elapsed.TotalMilliseconds;
                // Its outer faces are its drawn parts' own.
                static bool Fits(SolidBox[] a, List<SolidBox> b)
                {
                    SolidBox x = a.Aggregate((p, q) => p.With(q)), y = b.Aggregate((p, q) => p.With(q));
                    return N.Vector3.Distance(x.Min, y.Min) < 1e-3f && N.Vector3.Distance(x.Max, y.Max) < 1e-3f;
                }
                static float Far(IEnumerable<SolidBox> from, IReadOnlyList<SolidBox> to) =>
                    MathF.Sqrt(from.SelectMany(x => Solids.Skin(x, 0.07f)).Max(p => to.Min(o => o.Off(p))));
                rows.Add((Named(t) + (k == 0 ? "" : $" ({b.Flags})"), drawn.Count, boxes.Length, boxes.SelectMany(x => Solids.Skin(x, 0.07f)).All(p => Solids.Near(p, drawn, Solids.GapOf(t) + 0.05f) || Solids.Near(p, drawn, Solids.GapOf(t))) && Fits(boxes, drawn), Far(drawn, boxes), ms));
            }
        }
        foreach (var r in rows.OrderByDescending(r => r.Boxes).ThenByDescending(r => r.Drawn).Take(14))
            GD.Print($"    {r.Name}: {r.Drawn} parts, {r.Boxes} boxes, {r.Proud * 100:F1} cm of it proud ({r.Ms:F1} ms)");
        GD.Print($"  ({rows.Count} ways {kinds.Count} looks stand: {rows.Sum(r => r.Drawn)} parts, {rows.Sum(r => r.Boxes)} boxes; worked out in {rows.Sum(r => r.Ms):F0} ms, the slowest {rows.MaxBy(r => r.Ms).Name} {rows.Max(r => r.Ms):F1} ms)");
        var many = rows.Where(r => r.Boxes > MostSolids).ToList();
        Check(rows.Count > 50 && many.Count == 0, $"no block collides by more than {MostSolids} boxes (the most {rows.Max(r => r.Boxes)}{string.Concat(many.Take(8).Select(r => $"; {r.Name} {r.Boxes}"))})");
        int single = rows.Count(r => r.Boxes == 1);
        Check(single * 2 > rows.Count && rows.Where(r => r.Name.StartsWith("table") || r.Name.StartsWith("desk")).All(r => r.Boxes == 1), $"most blocks collide by one plain box, tables and desks among them ({single} of {rows.Count})");
        var off = rows.Where(r => !r.Near || r.Proud > 1e-3f).ToList();
        Check(off.Count == 0, $"every block's boxes have their outer faces on what is drawn of it, all of it in them, and none stands in open air ({off.Count} that don't"
            + $"{string.Concat(off.Take(8).Select(r => $"; {r.Name} {r.Proud * 100:F1} cm proud"))})");
    }
}

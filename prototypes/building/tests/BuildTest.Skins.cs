using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace BlockBuilding;

/// <summary>
/// What a look's drawing is made of (T4.10): a door's flat pieces joined (<see cref="Skin"/>) with no corner left standing in the middle of another
/// piece's side, where a line of light could show; and no look heavier than the ceiling, but the ones named here.
/// </summary>
public partial class BuildTest
{
    /// <summary>The most corners a look is drawn with: an edit beside one may have to make it, and 5,000 take about a millisecond and a half.</summary>
    const int MostCorners = 5000;
    /// <summary>The same for a piece no bigger than one cell: many of those are seen at a time.</summary>
    const int MostSmall = 2000;

    /// <summary>
    /// The looks over the ceiling and what each may have. A new one needs its reason beside it. These were here before it (25 Dec): the doors are as light as
    /// their bolts and plates allow; the fabricators', booths' and capacitors' weight is in round hoses and cables, drawn in very many flats.
    /// </summary>
    const string Heavy = @"
        command-chair/c 6500   thruster-t3/a 6200   thruster-t3/b 11000   thruster-t3/c 5300   thruster-t4/a 10000   thruster-t4/b 16100   thruster-t4/c 6200
        thruster-t5/a 10500   thruster-t5/b 17100   thruster-t5/c 6800   generator-t3/a 12000   generator-t4/a 19100   capacitor-t1/a 8000   capacitor-t2/a 5800
        capacitor-t4/a 28500   container-t2/a 8800   container-t4/a 7400   door-plain-1x2x1/c 6300   door-plain-2x2x1/a 5400   door-plain-2x2x1/c 5400
        door-plain-3x3x1/a 9100   door-plain-3x3x1/b 9300   door-plain-3x3x1/c 7000   door-plain-4x4x1/a 17600   door-plain-4x4x1/b 12000   door-plain-4x4x1/c 10100
        door-plain-4x4x1/d 6700   door-plain-5x5x1/a 25000   door-plain-5x5x1/b 23100   door-plain-5x5x1/c 12100   door-plain-5x5x1/d 9300   gyro-t2/a 9400
        gyro-t3/a 11500   gear-long/a 5400   drill-t1/a 5500   mining-laser-t2/a 5400   mining-laser-t3/a 5500   harvester-t1/a 8100   harvester-t2/a 9900
        harvester-t3/a 30900   warp-drive-t1/a 13600   scanner-t3/a 7500   comms-t3/a 6400   shield-t1/a 6600   shield-t2/a 16400   shield-t3/a 9600
        life-support-t3/a 5500   healing-booth/a 18400   healing-booth/b 12500   healing-booth/c 13300   teleporter/a 7000   portable-fabricator/a 17900
        fabricator-t1/a 23300   fabricator-t2/a 19900   fabricator-t3/a 34900   decon/a 6100   gun-gatling/a 7100   gun-salvage/a 5900   turret-minigun/a 9100
        turret-flak/a 11000   turret-rocket/a 7100   turret-salvage/a 5300   turret-plasma/a 10600   turret-artillery/a 9300
        gyro-t1/a 3700   spotlight/a 3200   spotlight/b 3000   scanner-t1/a 3000   light/b 2600";

    static List<Polygon> DrawnAs(Part p) => p.Shown ?? p.Polygons;

    void TestSkins()
    {
        var open = new List<string>();
        int sides = 0, doors = 0, bolts = 0;
        foreach (BlockType t in Looks(_cat.Types.Skip(1).Where(t => t.IsDoor)))
        {
            doors++;
            foreach (var half in t.Parts.Concat(t.Detail).Where(p => p.Motion is { Kind: MotionKind.Leaf } && p.Style != PartStyle.Glass).GroupBy(p => p.Motion))
            {
                var corners = new List<N.Vector3>();
                var near = new Dictionary<(int, int, int), List<int>>();
                var all = new Dictionary<(int, int), int>();
                foreach (Polygon q in half.SelectMany(DrawnAs))
                {
                    int[] at = q.Points.Select(Corner).ToArray();
                    for (int i = 0; i < at.Length; i++) { var s = (at[i], at[(i + 1) % at.Length]); all[s] = all.GetValueOrDefault(s) + 1; sides++; }
                }
                // A side is another's the other way round. What is left over must be a bolt's foot, eight sides round, standing on a plate.
                var left = all.Where(s => s.Value != all.GetValueOrDefault((s.Key.Item2, s.Key.Item1))).Select(s => s.Key).ToList();
                var on = left.GroupBy(s => s.Item1).ToDictionary(g => g.Key, g => g.Select(s => s.Item2).ToList());
                while (on.Count > 0)
                {
                    int start = on.Keys.First(), at = start, round = 0;
                    do { if (!on.Remove(at, out var to) || to.Count != 1) { round = -1; break; } at = to[0]; round++; } while (at != start);
                    if (round == 8) bolts++;
                    else { open.Add($"{t.Id}/{t.StyleId} at {corners[start]:F4}"); break; }
                }
                int Corner(N.Vector3 p)
                {
                    const float Cell = 1e-3f, Same = 2e-5f;
                    int C(float f) => (int)MathF.Floor(f / Cell);
                    for (int x = C(p.X - Same); x <= C(p.X + Same); x++) for (int y = C(p.Y - Same); y <= C(p.Y + Same); y++) for (int z = C(p.Z - Same); z <= C(p.Z + Same); z++)
                        if (near.TryGetValue((x, y, z), out var here)) foreach (int k in here) if ((corners[k] - p).LengthSquared() < Same * Same) return k;
                    corners.Add(p);
                    var home = (C(p.X), C(p.Y), C(p.Z));
                    if (!near.TryGetValue(home, out var list)) near[home] = list = new();
                    list.Add(corners.Count - 1);
                    return corners.Count - 1;
                }
            }
        }
        Check(open.Count == 0 && doors >= 20 && bolts > 0, $"every door's halves are closed skins, no side of a piece without another's but round a bolt's foot ({doors} looks, {sides} sides, {bolts} bolts; {(open.Count == 0 ? "none open" : $"{open.Count} open: {string.Join(", ", open.Take(4))}")})");

        string[] named = Heavy.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var may = named.Where((_, i) => i % 2 == 0).Zip(named.Where((_, i) => i % 2 == 1), (n, m) => (n, m)).ToDictionary(x => x.n, x => int.Parse(x.m));
        var has = Looks(_cat.Types.Skip(1).Where(t => t.Parts != null)).Select(t => (Id: $"{t.Id}/{t.StyleId}", Corners: t.Parts.Concat(t.Detail).Sum(p => DrawnAs(p).Sum(q => q.Points.Length)), Most: t.Cells == 1 ? MostSmall : MostCorners)).ToList();
        var over = has.Where(t => t.Corners > may.GetValueOrDefault(t.Id, t.Most)).Select(t => $"{t.Id} {t.Corners}").ToList();
        var gone = may.Keys.Where(k => has.All(t => t.Id != k || t.Corners <= t.Most)).ToList(); // (one that got lighter comes off the list)
        Check(over.Count == 0 && gone.Count == 0, $"no look is drawn with more than {MostCorners} corners, or {MostSmall} for one of a single cell, but the {may.Count} named, none of them heavier than it was ({has.Count} looks, the heaviest {has.MaxBy(t => t.Corners)}{(over.Count > 0 ? $"; over: {string.Join(", ", over.Take(12))}" : "")}{(gone.Count > 0 ? $"; named and no longer over: {string.Join(", ", gone)}" : "")})");
    }
}

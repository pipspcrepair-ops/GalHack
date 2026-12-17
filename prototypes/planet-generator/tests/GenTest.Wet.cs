using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using static GalHack.Testing.Checks;

namespace Planets;

/// <summary>Wetlands and banks: where waterlogged ground lies, the water standing in it, and how wide the banks are on the ground.</summary>
public partial class GenTest
{
    /// <summary>The wetlands of many worlds: what kinds turn up, and whether any lies where its facts don't allow it.</summary>
    sealed class Wetlands
    {
        static readonly Biome[] Kinds = { Biome.Swamp, Biome.Marsh, Biome.Bog, Biome.SporeMarsh, Biome.Mud };
        readonly Dictionary<Biome, (int Worlds, int Cells, int Away)> _seen = Kinds.ToDictionary(b => b, _ => (0, 0, 0));
        int _worlds, _wrong;
        string _first, _hang;
        readonly Dictionary<Biome, (int Points, int Wet, int Deep, float Sum)> _water = Kinds.ToDictionary(b => b, _ => (0, 0, 0, 0f));
        int _edges, _hung;

        public void Count(WorldMap map)
        {
            _worlds++;
            var here = new HashSet<Biome>();
            double frozen = Math.Min(-10, Liquids.Get(map.Spec.Sea.Liquid).FreezeC);   // the game's frozen line, or its liquid's own where that is colder
            for (int k = 0; k < map.Count; k++)
            {
                var b = (Biome)map.Biome[k];
                if (!_seen.TryGetValue(b, out var n)) continue;
                _seen[b] = (n.Worlds + (here.Add(b) ? 1 : 0), n.Cells + 1, n.Away + (map.Has(k, CellFlags.River | CellFlags.Riparian | CellFlags.Coast) ? 0 : 1));
                bool own = map.Spec.Life switch { Life.None => b == Biome.Mud, Life.Alien => b == Biome.SporeMarsh, _ => b is Biome.Swamp or Biome.Marsh or Biome.Bog };
                if (own && map.Slope[k] < 0.1f && map.Temperature[k] >= frozen && map.Humidity[k] >= 0.4f) continue;
                _wrong++;
                _first ??= $"{b} on {map.Spec}: slope {map.Slope[k]:F2}, {map.Temperature[k]:F0} °C, humidity {map.Humidity[k]:F2}, life {map.Spec.Life}";
            }
        }

        /// <summary>The water of some of a world's wetlands, on the ground: how much of each is under it, how deep, and whether any edge of it stands over the land beside it.</summary>
        public void Stand(WorldMap map, Rng rng)
        {
            int[] cells = Enumerable.Range(0, map.Count).Where(k => _water.ContainsKey((Biome)map.Biome[k])).ToArray();
            if (cells.Length == 0) return;
            var surface = new SurfaceSampler(map);
            for (int n = 0; n < 1500; n++)
            {
                int k = cells[(int)(rng.Float() * cells.Length) % cells.Length];
                double x = (k % map.Width + rng.Float()) * map.CellSize, y = (k / map.Width + rng.Float()) * map.CellSize;
                GroundSample g = surface.Sample(x, y, 1);
                float top = g.Level - SurfaceSampler.RiverDrop, depth = g.InWater ? Math.Max(0f, top - g.Height) : 0f;
                if (g.Boggy)
                {
                    var b = (Biome)map.Biome[k];
                    var w = _water[b];
                    _water[b] = (w.Points + 1, w.Wet + (depth > 0f ? 1 : 0), w.Deep + (depth > 1.4f ? 1 : 0), w.Sum + depth);
                }
                if (depth <= 0f) continue;
                // A step on from water the ground stands out of it, or is under it too, or under the sea's.
                GroundSample o = surface.Sample(x + 1, y, 1);
                if (o.InWater) continue;
                _edges++;
                if (o.Height >= top - 0.12f || map.IsSea(Mathx.WrapX(x + 1, map.WidthMeters), y)) continue;
                _hung++;
                _hang ??= $"{(Biome)map.Biome[k]} on {map.Spec} at {x:F0},{y:F0}: its water {top - o.Height:F2} m over the ground a metre on";
            }
        }

        public void Judge()
        {
            string All() => string.Join(", ", _seen.Select(s => $"{s.Key} on {s.Value.Worlds} ({s.Value.Cells} cells, {s.Value.Away} away from any water)"));
            Check(_seen.Values.All(s => s.Worlds > 0 && s.Away > 0), $"every wetland forms somewhere over {_worlds} fresh worlds, and away from rivers too: {All()}");
            Check(_wrong == 0, $"no wetland lies on steep, frozen or dry ground, or under another life's world: {_wrong} cells{(_first == null ? "" : $", first {_first}")}");
            string Water() => string.Join(", ", _water.Where(w => w.Value.Points > 0).Select(w => $"{w.Key} {w.Value.Wet / (float)w.Value.Points:P0} under water, {w.Value.Sum / Math.Max(1, w.Value.Wet):F1} m deep, {w.Value.Deep / (float)Math.Max(1, w.Value.Wet):P0} of it past wading"));
            float Share(Biome b) => _water[b].Wet / (float)Math.Max(1, _water[b].Points);
            var held = _water.Where(w => w.Value.Points >= 300).ToList();
            // (A dead world's hollow is open from side to side, for nothing fills it: PLANNING, 17 Dec.)
            Check(held.Count > 0 && held.All(w => Share(w.Key) > 0.1f && (w.Key == Biome.Mud || Share(w.Key) < 0.85f && w.Value.Deep < w.Value.Wet * 0.4f)), $"every kind of wetland holds standing water, and a living one ground between, most of it shallow enough to wade: {Water()}");
            if (_water[Biome.Bog].Points >= 300 && _water[Biome.Swamp].Points >= 300)
                Check(Share(Biome.Swamp) > Share(Biome.Bog) * 1.3f, $"a swamp is more water than a bog, which is mostly growth: {Share(Biome.Swamp):P0} against {Share(Biome.Bog):P0}");
            Check(_hung <= _edges / 200, $"no wetland's water stands over the dry ground at its edge: {_hung} of {_edges} edges{(_hang == null ? "" : $", first {_hang}")}");
        }
    }

    /// <summary>Banks walked out from the water on worlds of several sizes.</summary>
    sealed class Banks
    {
        readonly List<(int Km, float River, float Bank)> _walks = new();

        /// <summary>Whether a size of world has walks enough to judge it by, wide rivers' among them all.</summary>
        public bool Enough(int km) => _walks.Count(w => w.Km == km) >= 20 && _walks.Count(w => w.River > 15f) >= 5;

        /// <summary>Out from a few of a living world's rivers, at right angles from the drawn water's edge to the last of its bank, m.</summary>
        public void Walk(WorldMap map)
        {
            if (map.Spec.Life == Life.None || map.Rivers.Count == 0) return;
            var surface = new SurfaceSampler(map);
            int step = Math.Max(1, map.Rivers.Sum(r => r.Count) / 60), n = 0;
            foreach (River r in map.Rivers)
                for (int p = 1; p + 1 < r.Count; p++)
                {
                    if (n++ % step != 0) continue;
                    float dx = r.X[p + 1] - r.X[p - 1], dy = r.Y[p + 1] - r.Y[p - 1], len = MathF.Sqrt(dx * dx + dy * dy);
                    if (len < 1f) continue;
                    bool In(float m, out double x, out double y)
                    {
                        (x, y) = (Mathx.WrapX(r.X[p] - dy / len * m, map.WidthMeters), Mathx.Wrap(r.Y[p] + dx / len * m, map.HeightMeters));
                        return surface.Sample(x, y, 1) is { InWater: true, Boggy: false } g && g.Height < g.Level - SurfaceSampler.RiverDrop; // under the river's water, not a wetland's pool past its bank
                    }
                    // The river is drawn up to its meander off its line: find the water nearest it, that water's far edge, then its bank's end.
                    float edge = float.NaN;
                    for (float m = 0f; m <= 75f && float.IsNaN(edge); m++) edge = In(m, out _, out _) ? m : In(-m, out _, out _) ? -m : float.NaN;
                    if (float.IsNaN(edge)) continue;
                    while (edge < 75f && In(edge + 1f, out _, out _)) edge++;
                    // By the level it is drawn at (it runs under the map's own where it cuts down); not at its mouth, where a lake's bank or the sea's shore takes over.
                    (double ex, double ey) = Ground(edge);
                    float level = surface.Sample(ex, ey, 1).Level;
                    if (level < map.Spec.Sea.Level + 1f) continue;
                    // Its bank's whole width only where the ground beside it lies low: a rise over the water ends it sooner.
                    (double lx, double ly) = Ground(edge + SurfaceSampler.BankWidth(r.Width[p]) * 1.2f);
                    GroundSample far = surface.Sample(lx, ly, 2);
                    if (far.Boggy || map.Sample(map.Elevation, lx, ly) - level > 1.5f) continue;
                    float end = edge;
                    for (float m = edge + 1f; m <= edge + 90f && surface.Bank(Ground(m).X, Ground(m).Y) > 0.5f; m++) end = m;
                    _walks.Add(((int)(map.WidthMeters / 1000), r.Width[p], end - edge));
                    (double X, double Y) Ground(float m) { In(m, out double x, out double y); return (x, y); }
                }
        }

        public void Judge()
        {
            static float Mid(IEnumerable<float> v) { float[] s = v.OrderBy(x => x).ToArray(); return s.Length == 0 ? float.NaN : s[s.Length / 2]; }
            var sizes = _walks.GroupBy(w => w.Km).OrderBy(g => g.Key).Select(g => (Km: g.Key, N: g.Count(), Ratio: Mid(g.Select(w => w.Bank / SurfaceSampler.BankWidth(w.River))))).ToList();
            Check(sizes.Count == 3 && sizes.All(s => s.Ratio is > 0.8f and < 1.15f),
                $"a river's bank is as wide as its river asks on the ground, whatever the world's size: {string.Join(", ", sizes.Select(s => $"{s.Km} km {s.Ratio:P0} of it ({s.N} walks)"))}");
            float narrow = Mid(_walks.Where(w => w.River < 10f).Select(w => w.Bank)), wide = Mid(_walks.Where(w => w.River > 15f).Select(w => w.Bank));
            Check(wide > narrow * 1.3f, $"banks grow with their rivers: {narrow:F0} m by a river under 10 m wide, {wide:F0} m by one over 15 m");
        }
    }
}

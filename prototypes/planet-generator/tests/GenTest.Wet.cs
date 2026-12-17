using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using static GalHack.Testing.Checks;

namespace Planets;

/// <summary>Wetlands and banks: where waterlogged ground lies, and how wide the banks are on the ground.</summary>
public partial class GenTest
{
    /// <summary>The wetlands of many worlds: what kinds turn up, and whether any lies where its facts don't allow it.</summary>
    sealed class Wetlands
    {
        static readonly Biome[] Kinds = { Biome.Swamp, Biome.Marsh, Biome.Bog, Biome.SporeMarsh, Biome.Mud };
        readonly Dictionary<Biome, (int Worlds, int Cells, int Away)> _seen = Kinds.ToDictionary(b => b, _ => (0, 0, 0));
        int _worlds, _wrong;
        string _first;

        public void Count(WorldMap map)
        {
            _worlds++;
            var here = new HashSet<Biome>();
            double frozen = Math.Min(-10, Liquids.Get(map.Spec.Sea.Liquid).FreezeC);   // the game's frozen line, or its liquid's own where that is colder
            for (int k = 0; k < map.Count; k++)
            {
                var b = (Biome)map.Land[k];
                if (!_seen.TryGetValue(b, out var n)) continue;
                _seen[b] = (n.Worlds + (here.Add(b) ? 1 : 0), n.Cells + 1, n.Away + (map.Has(k, CellFlags.River | CellFlags.Riparian | CellFlags.Coast) ? 0 : 1));
                bool own = map.Spec.Life switch { Life.None => b == Biome.Mud, Life.Alien => b == Biome.SporeMarsh, _ => b is Biome.Swamp or Biome.Marsh or Biome.Bog };
                if (own && map.Slope[k] < 0.1f && map.Temperature[k] >= frozen && map.Humidity[k] >= 0.4f) continue;
                _wrong++;
                _first ??= $"{b} on {map.Spec}: slope {map.Slope[k]:F2}, {map.Temperature[k]:F0} °C, humidity {map.Humidity[k]:F2}, life {map.Spec.Life}";
            }
        }

        public void Judge()
        {
            string All() => string.Join(", ", _seen.Select(s => $"{s.Key} on {s.Value.Worlds} ({s.Value.Cells} cells, {s.Value.Away} away from any water)"));
            Check(_seen.Values.All(s => s.Worlds > 0 && s.Away > 0), $"every wetland forms somewhere over {_worlds} fresh worlds, and away from rivers too: {All()}");
            Check(_wrong == 0, $"no wetland lies on steep, frozen or dry ground, or under another life's world: {_wrong} cells{(_first == null ? "" : $", first {_first}")}");
        }
    }

    /// <summary>Banks walked out from the water on worlds of several sizes.</summary>
    sealed class Banks
    {
        readonly List<(int Km, float River, float Bank)> _walks = new();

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
                        return surface.Sample(x, y, 1).InRiver;
                    }
                    // The river is drawn up to its meander off its line: find its far edge, then its bank's end.
                    float edge = float.NaN;
                    for (float m = -75f; m <= 75f; m++) if (In(m, out _, out _)) edge = m;
                    if (float.IsNaN(edge)) continue;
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

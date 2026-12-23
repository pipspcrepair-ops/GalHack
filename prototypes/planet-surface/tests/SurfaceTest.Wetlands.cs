using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Terrain;
using Godot;
using GalHack.Testing;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.World;
using Archetype = Planets.Gen.Archetype;
using PoiSite = PlanetSurface.Poi.PoiSite;
using static GalHack.Testing.Checks;

namespace PlanetSurface;

/// <summary>Wetlands on the ground (owner's photos, 17 Dec): the water drawn is the water there is, and what people built keeps out of it.</summary>
public partial class SurfaceTest
{
    async Task WetlandChecks()
    {
        int points = 0, wet = 0, undrawn = 0, off = 0, over = 0, roads = 0, sunk = 0, crossings = 0, strung = 0, places = 0, flooded = 0;
        var worlds = new List<string>();
        var firsts = new Dictionary<string, string>();
        void Note(string kind, string at) => firsts.TryAdd(kind, at);
        var rand = Rolls.Of(nameof(WetlandChecks));
        // --on=4:1:SEED,... asks for worlds by archetype, variant and seed, to look at one again.
        string on = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--on="))?["--on=".Length..];
        var asked = on?.Split(',').Select(a => a.Split(':')).Select(a => ((Archetype)int.Parse(a[0]), int.Parse(a[1]), ulong.Parse(a[2])));
        foreach (var (type, variant, seed) in asked ?? new[] { (Archetype.Temperate, 1, 0ul), (Archetype.Temperate, 0, 0ul), (Archetype.Alien, 1, 0ul), (Archetype.Ice, 1, 0ul) })
        {
            // A fresh world of the kind with wetlands to walk: an odd one has next to none.
            PlanetSpec spec = null;
            int[] cells = null;
            for (int tries = 0; tries < 40 && (cells == null || cells.Length < 100); tries++)
            {
                spec = PlanetSpec.Roll(seed > 0 ? seed : (ulong)rand.NextInt64(1, long.MaxValue), type, variant);
                WorldMap m = PlanetGenerator.Generate(spec);
                cells = Enumerable.Range(0, m.Count).Where(k => m.Has(k, CellFlags.Wetland)).ToArray();
            }
            if (cells.Length < 100) continue;
            PlanetWorld w = PlanetWorld.Build(spec, Main.Catalog);
            worlds.Add($"{spec} with {cells.Length} cells");
            var shore = new ShoreWorld(w);
            SurfaceSampler bare = w.Source.Sampler;
            for (int n = 0; n < 8; n++)
            {
                int k = cells[rand.Next(cells.Length)];
                for (int i = 0; i < 250; i++)
                {
                    double x = Mathx.WrapX(w.Map.CellX(k % w.Map.Width) + rand.NextDouble() * 48 - 24, w.Width), z = Mathx.Wrap(w.Map.CellY(k / w.Map.Width) + rand.NextDouble() * 48 - 24, w.Height);
                    if (w.Source.StampsAt(x, z).Length > 0) continue;
                    points++;
                    float ground = shore.Ground(-1, x, z);
                    bool under = w.Source.WaterSurfaceAt(x, z, out float surface) && surface > ground, drawn = shore.Sheet(0, x, z, out float y) && y > ground;
                    if (under) wet++;
                    if (under && surface - ground > ShoreTol && surface > w.Source.WaterLevel + 0.05f && !drawn) { undrawn++; Note("undrawn", $"{spec.Archetype} {spec.Seed} at {x:F0},{z:F0}, {surface - ground:F2} m deep"); }
                    if (under && drawn && surface > w.Source.WaterLevel + 0.05f && MathF.Abs(y - surface) > ShoreTol) { off++; Note("off", $"{spec.Archetype} {spec.Seed} at {x:F0},{z:F0}: drawn at {y:F2}, stands at {surface:F2}"); }
                    if (!under && drawn && y - ground > ShoreTol) { over++; Note("over", $"{spec.Archetype} {spec.Seed} at {x:F0},{z:F0}, {y - ground:F2} m over dry ground"); }
                }
            }
            foreach (InfraRoute r in w.Infra?.Routes ?? new List<InfraRoute>())
            {
                if (r.Maglev) continue;
                for (int i = 1; i + 1 < r.Count; i++)
                {
                    double x = Mathx.WrapX(r.X[i], w.Width), z = Mathx.Wrap(r.Z[i], w.Height);
                    if (!bare.Sample(x, z, 2).Boggy || w.Pois.Any(p => p.Stamp.OnFootprint(x, z))) continue;
                    roads++;
                    if (r.Span[i - 1] != RoadSpan.Bridge && r.Span[i] != RoadSpan.Bridge) { sunk++; Note("sunk", $"{r.Kind} {r.Id} at {x:F0},{z:F0} on {spec.Archetype} {spec.Seed}"); }
                }
                InfraStructure[] over_ = w.Infra.Structures.Where(s => s.Route == r && s.Kind == RoadSpan.Bridge && Enumerable.Range(s.First, s.Last - s.First + 1).Any(i => bare.Sample(Mathx.WrapX(r.X[i], w.Width), Mathx.Wrap(r.Z[i], w.Height), 2).Boggy)).OrderBy(s => s.First).ToArray();
                crossings += over_.Length;
                for (int i = 1; i < over_.Length; i++)
                    if ((over_[i].First - over_[i - 1].Last) * r.Length / r.Count < 40
                        && Enumerable.Range(over_[i - 1].Last, over_[i].First - over_[i - 1].Last).All(k => bare.HeightAt(r.X[k], r.Z[k]) < Math.Max(r.Y[over_[i - 1].Last], r.Y[over_[i].First]) + 1f)) { strung++; Note("strung", $"{r.Kind} {r.Id} at {r.X[over_[i].First]:F0},{r.Z[over_[i].First]:F0} on {spec.Archetype} {spec.Seed}"); }
            }
            foreach (PoiSite p in w.Pois)
            {
                places++;
                int bad = 0;
                for (double z = p.Stamp.MinZ; z <= p.Stamp.MaxZ; z += 6)
                    for (double x = p.Stamp.MinX; x <= p.Stamp.MaxX; x += 6)
                    {
                        (double cx, double cz) = (Mathx.WrapX(x, w.Width), Mathx.Wrap(z, w.Height));
                        if (p.Stamp.OnFootprint(cx, cz) && bare.Sample(cx, cz, 2) is { Boggy: true, InWater: true }) bad++;
                    }
                if (bad > 0) { flooded++; Note("flooded", $"{p.Name} at {p.Stamp.CenterX:F0},{p.Stamp.CenterZ:F0} on {spec.Archetype} {spec.Seed}, {bad} spots"); }
            }
            await Frames(1);
        }
        string First(string kind) => firsts.TryGetValue(kind, out string at) ? $" (first: {at})" : "";
        GD.Print($"      wetlands of {string.Join("; ", worlds)}");
        Check(worlds.Count >= 2 && wet > points / 10 && undrawn <= wet / 100 && off <= wet / 100 && over <= points / 200,
            $"a wetland's water is drawn where it stands and nowhere else: of {points} points {wet} under water, {undrawn} of them undrawn{First("undrawn")}, {off} at another height{First("off")}, {over} dry with water drawn over them{First("over")}");
        Check(sunk == 0 && strung == 0, $"a road goes round a wetland or over it on one bridge: {crossings} crossings, {sunk} of {roads} points on its ground{First("sunk")}, {strung} strings of bridges{First("strung")}");
        Check(places > 8 && flooded == 0, $"no place stands in a wetland's water: {flooded} of {places}{First("flooded")}");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GalHack.Testing;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using GalHack.Stars;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The facts a world's look and biomes read (climate (b) slice 1; decisions.md "All six archetypes retire into facts" and "What falls is
/// the world's own liquid"), over the sky's own picks of fresh systems: each liquid's worlds, methane and acid among them; every sea of
/// water, methane or ammonia open only inside its liquid's range on the map, ice below it; each mix of climate, water and life with its
/// candidate looks, at least two; and the alien looks' share of the worlds with air at least test-build's (1.5%, 3ac2f020).
/// </summary>
public partial class ClimateFieldTest
{
    /// <summary>The alien looks' share of the sky's worlds with air before the facts (test-build 3ac2f020: 49 of 3,278).</summary>
    const double AlienBefore = 0.015;

    static void WorldFacts(List<(Orbiter Body, StartPlace Place)> bodies)
    {
        var stars = Rolls.Of(nameof(WorldFacts));
        Galaxy galaxy = bodies[0].Place.Galaxy;
        List<Orbiter> sky = Enumerable.Range(0, SkySystems).Select(_ => stars.Next(galaxy.Stars.Length)).Distinct()
            .SelectMany(id => StarSystem.Of(galaxy, id, Requirements.None).Bodies).Where(b => b.Spec != null).ToList();
        var aired = sky.Where(b => b.Spec.Air.Present).ToList();

        GD.Print($"-- the sky's liquids, {sky.Count} bodies, {aired.Count} with air: "
            + string.Join(", ", Enum.GetValues<Liquid>().Select(l => $"{l} {sky.Count(b => b.Spec.Sea.Liquid == l)}"))
            + "; life: " + string.Join(", ", Enum.GetValues<Life>().Select(l => $"{l} {aired.Count(b => b.Spec.Life == l)}")) + " --");
        foreach (Liquid l in new[] { Liquid.Methane, Liquid.Ammonia, Liquid.Acid })
            if (sky.FirstOrDefault(b => b.Spec.Sea.Liquid == l) is Orbiter one) GD.Print($"   a {l} world: {Line(one.Spec)}, water {one.Spec.Water:P0}, {Archetypes.For(one.Spec).VariantName}");
        Check(sky.Any(b => b.Spec.Sea.Liquid == Liquid.Methane) && sky.Any(b => b.Spec.Sea.Liquid == Liquid.Acid),
            $"facts: methane and acid worlds appear among the sky's own: {sky.Count(b => b.Spec.Sea.Liquid == Liquid.Methane)} methane, {sky.Count(b => b.Spec.Sea.Liquid == Liquid.Acid)} acid of {aired.Count} with air");

        Seas(sky);
        Mixes(aired.Where(b => !StarSystem.TidallyHeated(b)).ToList());
        BiomeBands(sky);
        Living(sky);

        int alien = aired.Count(b => Archetypes.For(b.Spec).Lives.All(l => l == Life.Alien));
        Check(alien >= AlienBefore * aired.Count,
            $"facts: the alien looks' share of the worlds with air holds or rises: {alien} of {aired.Count} ({alien / (double)Math.Max(1, aired.Count):P1}), test-build's {AlienBefore:P1}");
    }

    /// <summary>
    /// Each liquid's seas on the map, a few worlds of each (no seed pinned: the sky's): open where the cell is inside its liquid's range
    /// (frozen to boiling at its air), ice below it, never open past it either way.
    /// </summary>
    static void Seas(List<Orbiter> sky)
    {
        int worlds = 0, open = 0, wrong = 0;
        string first = null;
        foreach (Liquid l in new[] { Liquid.Water, Liquid.Methane, Liquid.Ammonia, Liquid.Acid })
            foreach (Orbiter b in sky.Where(b => b.Spec.Sea.Liquid == l && b.Spec.WidthKm <= 32).Take(3))
            {
                PlanetSpec s = b.Spec;
                WorldMap map = PlanetGenerator.Generate(s);
                LiquidKind kind = Liquids.Get(l);
                double boilC = kind.BoilAt(s.Air.Thickness) - 273.15;
                worlds++;
                for (int k = 0; k < map.Count; k++)
                {
                    if ((map.Flags[k] & CellFlags.Water) == 0) continue;
                    bool ice = (Biome)map.Biome[k] == Biome.FrozenSea;
                    float c = map.Temperature[k];
                    if (!ice) open++;
                    if (ice ? c >= kind.FreezeC : c < kind.FreezeC || c > boilC)
                    {
                        wrong++;
                        first ??= $"{l} {Line(s)}: a {(ice ? "frozen" : "open")} sea cell at {c:F1} °C, its range {kind.FreezeC:F0} to {boilC:F0}";
                    }
                }
            }
        Check(worlds > 0 && open > 0 && wrong == 0,
            $"facts: every sea is open only inside its liquid's range (no water sea below its freezing or past its boiling), ice below it: {wrong} cells wrong over {worlds} worlds ({open} open){(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// Each mix of climate (its label), water (its word) and life among the sky's worlds with air (a giant's tidally heated moon apart:
    /// its look its tides', not yet in its field): how many worlds, and its candidate
    /// looks, every look whose needs hold one of its worlds (<see cref="Archetypes.Off(ArchetypeDef, ClimateField.Reach, bool, Planets.Gen.Facts)"/>);
    /// at least two each.
    /// </summary>
    static void Mixes(List<Orbiter> aired)
    {
        GD.Print("-- mixes of climate, water and life: worlds, candidate looks --");
        var thin = new List<string>();
        foreach (var g in aired.GroupBy(b => (Climate: ClimateWords.LabelOf(ClimateField.Of(b.Spec).BaseBeforeC), Water: ClimateWords.WaterOf(b.Spec.Water), b.Spec.Life))
                     .OrderBy(g => Array.IndexOf(ClimateWords.Labels, g.Key.Climate)).ThenBy(g => ClimateWords.WaterIndex(g.Key.Water)).ThenBy(g => g.Key.Life))
        {
            var candidates = g.SelectMany(b =>
            {
                PlanetSpec s = b.Spec;
                ClimateField.Reach reach = ClimateField.ReachOf(s.Sunlight, s.Air.Thickness);
                return Archetypes.LooksFor(b.Kind == OrbiterKind.Moon).Where(l => (s.HighGravity || !l.NeedsHeavy) && Archetypes.Off(l, reach, false, s.Facts) == 0);
            }).Distinct().Select(l => l.VariantName).OrderBy(n => n).ToList();
            string line = $"{g.Key.Climate} / {g.Key.Water} / {g.Key.Life}: {g.Count()} worlds, {candidates.Count} candidate(s) ({string.Join(", ", candidates)})";
            GD.Print("  " + line);
            if (candidates.Count < 2) thin.Add(line);
        }
        Check(thin.Count == 0, $"facts: every mix of climate, water and life among the sky's worlds has at least two candidate looks: {thin.Count} not{(thin.Count > 0 ? ": " + string.Join("; ", thin) : "")}");
    }
}

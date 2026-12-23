using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GalHack.Testing;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Skies;
using PlanetSurface.Terrain;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What a world's life does to its look (owner, 16 Dec), over the sky's own worlds: nothing grows where its record has no life, rock,
/// crystal and ice staying; alien life makes its seas glow, and nothing but that and molten rock does; a wet living world's forest is
/// pine where its year is −5 to 5 °C, and no other world has any.
/// </summary>
public partial class ClimateFieldTest
{
    static void Living(List<Orbiter> sky)
    {
        var worlds = sky.Select(b => b.Spec).Where(s => s.Air.Present).ToList();
        string Label(PlanetSpec s) => ClimateWords.LabelOf(ClimateField.Of(s).BaseC);

        // Dead ground with air over it: a world of each climate, its scatter laid out as the game lays it.
        var grown = new List<string>();
        int dead = 0, stones = 0;
        Random rng = Rolls.Of(nameof(Living));
        foreach (var g in worlds.Where(s => s.Life == Life.None).GroupBy(Label))
        {
            PlanetSpec s = g.First() with { WidthKm = 8 };
            WorldMap map = PlanetGenerator.Generate(s);
            SkySystem light = SkySystem.For(s);
            PlanetFlora flora = PlanetFlora.For(map, light);
            var pal = new GroundPalette(new SurfaceSampler(map), light.Palette, flora);
            var source = new GalHack.Terrain.PlanetTerrainSource(map);
            dead++;
            int plants = flora.Book.Plants.Count(p => !GalHack.Plants.Herbarium.Mineral(p.Family));
            for (int i = 0; i < 12; i++)
            {
                int fx = rng.Next((int)(map.WidthMeters / FarBuilder.Size)), fz = rng.Next((int)(map.HeightMeters / FarBuilder.Size));
                var job = new FarJob { Fx = fx, Fz = fz, Lod = 0 };
                FarBuilder.Build(job, source, pal, new HashSet<long>());
                if (job.Error != null) throw job.Error;
                foreach (FloraBatch b in job.Flora)
                    if (b.Kind is Flora.Rock or Flora.LavaRock or Flora.Crystal or Flora.IceShard) stones += b.Count;
                    else plants += b.Count;
                plants += CoverBuilder.Build(fx * 8, fz * 8, source, pal, new HashSet<long>()).Plants.Count;
            }
            if (plants > 0) grown.Add($"{g.Key} {Name(s)} {s.Seed}: {plants}");
        }
        Check(dead >= 3 && stones > 0 && grown.Count == 0, $"life: nothing grows on {dead} worlds with air and no life, one of each climate, {stones} stones, crystals and shards on their ground{(grown.Count > 0 ? $"; grown: {string.Join("; ", grown)}" : "")}");

        var shine = worlds.Select(s => (Spec: s, Glow: ArchetypeLook.For(s).LiquidGlow)).ToList();
        bool Alive(PlanetSpec s) => s.Life == Life.Alien && s.Sea.Liquid is not (Liquid.Lava or Liquid.None);
        float Bright(Rgb c) => MathF.Max(c.R, MathF.Max(c.G, c.B));
        var lit = shine.Where(w => Alive(w.Spec)).Select(w => WorldPalette.Of(w.Spec)).ToList();
        Check(lit.All(p => Bright(p.Shine) >= 0.79f), $"life: a glowing sea shines however dark its water: the darkest of {lit.Count} waters {lit.Min(p => Bright(p.Shallow)):F2} bright by day, {lit.Count(p => Bright(p.Shallow) < 0.4f)} under 0.4, the dimmest shine {lit.Min(p => Bright(p.Shine)):F2}");
        var off = shine.Where(w => w.Spec.Sea.Liquid == Liquid.Lava ? w.Glow < 1f : w.Glow != (Alive(w.Spec) ? Liquids.LifeGlow : 0f)).ToList();
        Check(shine.Any(w => Alive(w.Spec)) && off.Count == 0, $"life: {shine.Count(w => Alive(w.Spec))} worlds' seas glow with alien life, {shine.Count(w => w.Spec.Sea.Liquid == Liquid.Lava)} burn, the other {shine.Count(w => w.Glow == 0f)} are dark{(off.Count > 0 ? $"; {off.Count} wrong, first {Line(off[0].Spec)} at {off[0].Glow}" : "")}");

        var forest = worlds.Where(s => s.Life == Life.Native && ClimateWords.WaterIndex(ClimateWords.WaterOf(s.Water)) >= 3).ToList();
        bool Pines(PlanetSpec s) => BiomeRules.BandsOf(ClimateField.Of(s)).Bands.Contains(Biome.PineForest);
        var cold = forest.Where(s => ClimateField.Of(s).BandsKm(new[] { -5.0, 5.0 }).Km[1] >= ClimateField.FloorKm).ToList();
        var bare = cold.Where(s => !Pines(s)).ToList();
        var stray = worlds.Except(forest).Where(Pines).ToList();
        Check(cold.Count > 0 && bare.Count + stray.Count == 0, $"life: {cold.Count} of {forest.Count} wet living worlds have ground of −5 to 5 °C wide enough for a band, and pine on it ({bare.Count} not); none on the other {worlds.Count - forest.Count} worlds ({stray.Count} do){(bare.Count > 0 ? $"; first bare {Line(bare[0])}" : "")}");
    }
}

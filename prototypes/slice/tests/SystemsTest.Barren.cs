using System;
using System.Collections.Generic;
using System.Linq;
using Planets.Gen;
using PlanetSurface.Skies;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Barren bodies (owner, 22 Nov: "Wouldn't the airless vacuum moons be grey cratered moonscapes?"): every airless body, the start
/// world among them, is barren, its variant the pick its field gives (<see cref="StarSystem.TypeOf"/>: icy where it fits, metal on a heavy world),
/// unless it is a giant's tidally heated moon keeping its lava or warmed ice; never a desert. Each has the one vacuum
/// rule: a black sky at noon with the stars out, no weather (its air under <see cref="SurfaceWeather.NoAir"/>), no
/// cloud, haze or fog at any hour. On the mapped ones: no dunes or other weathered ground, only barren ground, and
/// craters of every size.
/// </summary>
public partial class SystemsTest
{
    void Barren(List<StarSystem> systems)
    {
        int airless = 0, tidal = 0, notBarren = 0, wrongVariant = 0, deserts = 0, lit = 0, weather = 0;
        var variants = new int[Archetypes.Variants(Archetype.Barren)];
        foreach (StarSystem s in systems)
            foreach (Orbiter b in Landable(s))
            {
                if (!b.Spec.Airless) continue;
                airless++;
                if (b.Spec.Archetype == Archetype.Arid) deserts++;
                if (b.Spec.Archetype == Archetype.Barren)
                {
                    variants[b.Spec.Variant]++;
                    bool asked = b == s.Home && Sets.TryGetValue(s, out Requirements set) && set.Archetype != null; // a set's look is its own
                    if (!asked && b.Spec.Variant != StarSystem.TypeOf(b, b.Spec.Air.Thickness, b.Spec.WidthKm).Variant) wrongVariant++;
                }
                else if (StarSystem.TidallyHeated(b) && b.Spec.Archetype is Archetype.Lava or Archetype.Ice) tidal++;
                else notBarren++;

                // Its sky as the game makes it, seen from it: the start world's system, with no air to scatter its star.
                SkySystem sky = SkySystem.For(b.Spec);
                if (sky.Density >= SurfaceWeather.NoAir || b.Spec.Has(Modifier.PerpetualStorm)) weather++;
                if (Bright(sky.Zenith) > 0.01f || Bright(sky.Horizon) > 0.01f || sky.StarsByDay < 1f) lit++;
                foreach (float sun in new[] { 0.9f, 0.05f, -0.1f }) // noon, dawn (when damp air fogs) and night
                {
                    AtmosphereState a = Atmosphere.Compute(sky, Atmosphere.Clear(), sun);
                    if (a.CloudCover > 0f || a.Cirrus > 0f || a.Stratus > 0f || a.FogDensity > 0f || a.ValleyFog > 0f) weather++;
                }
            }
        Check(airless > 1000 && notBarren == 0 && deserts == 0 && wrongVariant == 0,
            $"barren: all {airless} airless bodies are barren ({string.Join(", ", variants.Select((n, v) => $"{n} {Archetypes.Get(Archetype.Barren, v).VariantName}"))}) or a giant's tidally heated moon ({tidal}); {deserts} deserts, {notBarren} other kinds, {wrongVariant} of the wrong variant for what they are");
        Check(variants.All(n => n > 0), "barren: every variant turns up: regolith, icy where frozen, metal on a heavy world");
        Check(lit == 0 && weather == 0, $"barren: every one has the vacuum sky, black at noon with the stars out ({lit} lit), and no weather, storm, cloud, haze or fog at any hour ({weather} had some)");
    }

    /// <summary>
    /// Each body's facts are its record's (T2.9): its ground is lit by its system's star (its palette made under that star's
    /// light, as its sky is), and only a body with air casts a shadow reddened by it.
    /// </summary>
    void OneRecord(List<StarSystem> systems)
    {
        int bodies = 0, otherLight = 0, airless = 0, red = 0;
        string firstLight = null, firstRed = null;
        foreach (StarSystem s in systems)
        {
            float kelvin = GalHack.Stars.StarModel.Of(s.Kind).Kelvin;
            foreach (Orbiter b in Landable(s))
            {
                bodies++;
                float lit = Planets.Look.WorldPalette.Of(b.Spec).Kelvin;
                if (lit != kelvin)
                {
                    otherLight++;
                    firstLight ??= $"{b.Name} ({b.Spec}) lit at {lit:F0} K round a {s.Kind} of {kelvin:F0} K";
                }
                if (!b.Spec.Airless) continue;
                airless++;
                if (!StarSystem.HasAir(b)) continue;
                red++;
                firstRed ??= $"{b.Name} ({b.Spec})";
            }
        }
        Check(bodies > 1000 && otherLight == 0, $"record: every body's ground is lit by its system's star: {otherLight} of {bodies} lit by another{(firstLight == null ? "" : $", the first {firstLight}")}");
        Check(airless > 1000 && red == 0, $"record: no airless body casts a shadow reddened by air: {red} of {airless} do{(firstRed == null ? "" : $", the first {firstRed}")}");
    }

    /// <summary>What a barren body's coarse map shows, read in the survey (the map is dropped after): weathered ground, ground that isn't barren, craters at every size.</summary>
    readonly record struct BarrenRead(bool Dunes, bool Other, bool Cratered);

    static readonly Landform[] Weathered = { Landform.DuneSea, Landform.Mesas, Landform.Canyonlands, Landform.Delta, Landform.Wetlands, Landform.LakeDistrict, Landform.RiverValleys, Landform.Fjords };

    /// <summary>A barren body's map read for <see cref="BarrenMaps"/>; null for any other kind.</summary>
    static BarrenRead? ReadBarren(WorldMap map)
    {
        if (map.Spec.Archetype != Archetype.Barren) return null;
        bool dune = false, other = false;
        for (int k = 0; k < map.Count; k++)
        {
            var biome = (Biome)map.Biome[k];
            dune |= Weathered.Contains((Landform)map.Landform[k]) || biome is Biome.Dunes or Biome.Erg;
            other |= Minerals.Of(biome) == null;
        }
        // Craters from metres to kilometres: some of every size, a few hundred metres and up seen in the map itself.
        bool sizes = new[] { (3f, 10f), (10f, 40f), (40f, 150f), (150f, 2000f) }.All(band => map.Model.CratersOver(band.Item1).Any(c => c.Radius < band.Item2));
        // The big ones the map's cells can show (three across their radius), young enough to stand on a mare too, their floor
        // (half way out: a big one has a peak in its middle) well under their rim.
        var big = map.Model.CratersOver(MathF.Max(120f, map.CellSize * 3f)).Where(c => c.Fresh > 0.8f).OrderByDescending(c => c.Radius).Take(8).ToList();
        float Ring((double X, double Y, float Radius, float Fresh) c, float t) => new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Average(d => map.Sample(map.Elevation, c.X + d.Item1 * c.Radius * t, c.Y + d.Item2 * c.Radius * t));
        int bowls = big.Count(c => Ring(c, 1f) - Ring(c, 0.5f) > c.Radius * 0.08f * map.Def.CraterRelief);
        return new BarrenRead(dune, other, sizes && big.Count > 0 && bowls * 10 >= big.Count * 7);
    }

    /// <summary>The mapped barren bodies (bar a start world): no dunes or other weathered ground, barren ground only, craters at every size.</summary>
    void BarrenMaps(List<Ground> ground)
    {
        var read = ground.Where(g => g.Body != g.System.Home && g.Barren != null).Select(g => g.Barren.Value).ToList();
        int dunes = read.Count(r => r.Dunes), other = read.Count(r => r.Other), cratered = read.Count(r => r.Cratered);
        Check(read.Count > 20 && dunes == 0 && other == 0, $"barren: none of {read.Count} mapped barren bodies has dunes or other weathered ground ({dunes} had), or any but barren ground ({other} had)");
        // Craters fall at random, so a rare small body can miss one size band; at most one in two hundred may.
        Check(cratered * 200 >= read.Count * 199, $"barren: all but at most one in 200 are cratered at every size from metres to kilometres, their big craters bowls in their map ({cratered} of {read.Count})");
    }
}

using System;
using System.Diagnostics;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PlanetSurface.Tests;

/// <summary>
/// The sea is drawn where it is: on fresh worlds (temperate and arid, rolled anew each run) the water
/// shader's mask, read as its filter reads it, says sea exactly where the terrain and the physics do;
/// and wherever the drawn sea stops, the ground stands clear of its surface, so no edge of it hangs
/// in the air over a dip. No engine needed beyond the world's build.
///
/// Run: .\tools\test.ps1 -Project prototypes/planet-surface -Scene res://tests/SeaTest.tscn
/// </summary>
public partial class SeaTest : Node
{

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(6);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        GalHack.Testing.Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    void Run()
    {
        var rand = Rolls.Of(nameof(Run));
        foreach (Archetype kind in new[] { Archetype.Temperate, Archetype.Arid, Archetype.Arid })
        {
            // A world with air: an airless one (an arid world rolls one now and then) has no sea to draw (the vacuum rule).
            PlanetSpec spec;
            do spec = PlanetSpec.Roll((ulong)rand.NextInt64(), kind, 0); while (spec.Airless);
            ulong seed = spec.Seed;
            PlanetWorld w = PlanetWorld.Build(spec, Main.Catalog);
            PlanetTerrainSource source = w.Source;
            Image mask = w.SeaTexture().GetImage();
            int coast = 0, disagree = 0, hanging = 0;
            float worst = 0f;
            // Points along every coast: a fine walk across map cells where the sea's margin runs.
            for (int k = 0; k < w.Map.Count && coast < 20000; k += 7)
            {
                if (MathF.Abs(w.Map.SeaDepth[k] - WorldMap.SeaFrom) > 6f) continue;
                int i = k % w.Map.Width, j = k / w.Map.Width;
                for (int s = 0; s < 6; s++)
                {
                    double x = (i + rand.NextDouble()) * w.Map.CellSize, z = (j + rand.NextDouble()) * w.Map.CellSize;
                    coast++;
                    bool drawn = PlanetWorld.SeaMaskAt(mask, x, z, w.Width, w.Height) > WorldMap.SeaFrom;
                    float depth = w.Map.Sample(w.Map.SeaDepth, x, z);
                    // Half floats round a little: only a hair either side of the margin may read either way.
                    if (drawn != w.Map.IsSea(x, z) && MathF.Abs(depth - WorldMap.SeaFrom) > 0.01f) disagree++;
                    if (drawn || source.Sampler.Sample(x, z, 4).InWater) continue;
                    // Where the sea isn't drawn, the ground stands at least at its surface: nothing it would hang over.
                    float g = source.SurfaceHeight(x, z);
                    if (g < source.WaterLevel - 0.01f) { hanging++; worst = MathF.Max(worst, source.WaterLevel - g); }
                }
            }
            Check(coast > 1000 && disagree == 0, $"{kind} world {seed}: the drawn sea and the terrain's agree along its coasts ({coast} points, {disagree} differ)");
            Check(hanging == 0, $"{kind} world {seed}: and where it isn't drawn the ground stands clear of its surface ({hanging} points under it, the worst {worst:F2} m)");
        }
        FromTheRecord(rand);
    }

    /// <summary>
    /// The sea is read from the body's record (T2.9): a temperate world whose record stands its sea 4 m up, at a land share staged
    /// under its type's band, has its waterline there (the terrain's water level, the water over a sea cell, the ground of every
    /// sea cell under it) and that much land; one whose record's liquid is lava has a lava sea, which is no water.
    /// </summary>
    static void FromTheRecord(Random rand)
    {
        const float Level = 4f, Share = 0.25f;
        PlanetSpec rolled = PlanetSpec.Roll((ulong)rand.NextInt64(), Archetype.Temperate, 0);
        PlanetSpec spec = rolled with { Sea = new Sea(Level, Share, Liquid.Water) };
        PlanetWorld w = PlanetWorld.Build(spec, null);
        WorldMap map = w.Map;
        int sea = 0, under = 0, deep = -1;
        for (int k = 0; k < map.Count; k += 3)
        {
            if (!map.Has(k, CellFlags.Water)) continue;
            sea++;
            if (map.Elevation[k] < Level) under++;
            if (map.SeaDepth[k] > 20f) deep = k;
        }
        Vector3 deepAt = deep < 0 ? Vector3.Zero : new Vector3((float)map.CellX(deep % map.Width), 0f, (float)map.CellY(deep / map.Width));
        float? surface = deep < 0 ? null : w.WaterSurfaceAt(deepAt);
        Check(sea > 1000 && w.Source.WaterLevel == Level && under == sea && surface == Level && MathF.Abs(map.LandFraction - Share) < 0.05f,
            $"a world whose record stands its sea {Level} m up at {Share:P0} land ({spec.Seed}): the water level {w.Source.WaterLevel}, the water over a deep sea cell {surface?.ToString("F2") ?? "none"}, "
            + $"{under} of {sea} sea cells' ground under it, {map.LandFraction:P0} land");
        PlanetWorld lava = PlanetWorld.Build(rolled with { Sea = rolled.Sea with { Liquid = Liquid.Lava } }, null);
        float? over = deep < 0 ? null : lava.WaterSurfaceAt(deepAt);
        Check(deep >= 0 && lava.Look.Lava && over == null, $"a temperate world whose record's sea is lava has a lava sea ({lava.Look.Lava}), no water over it ({over?.ToString("F2") ?? "none"})");
    }
}

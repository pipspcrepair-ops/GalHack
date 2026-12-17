using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Planets.Gen;

/// <summary>
/// Builds the coarse world map for a planet spec. Pure C#, no engine types, deterministic from the
/// seed: the noise passes run in parallel but every cell depends only on its own coordinates.
///
/// Order matters and follows the design document: continents and oceans first (sea level by
/// quantile), then the temperature (the world's one field, known before the rivers), then rivers
/// (they need the final terrain), then humidity (it needs to know where water is), then biomes,
/// then resource deposits on the finished ground.
/// </summary>
public static class PlanetGenerator
{
    public const float DefaultCellSize = 32f;

    /// <summary>The lowest ground of a world with no air, m: nothing dips under the waterline, so no pool can fill.</summary>
    public const float BareFloor = 5f;

    /// <param name="times">its build's times, which the map's parts are added to ("terrain: ..."); none given: not kept</param>
    /// <param name="shift">what its fall did to its climate (<see cref="ClimateShift.Of"/>); none: as it was</param>
    public static WorldMap Generate(PlanetSpec spec, float cellSize = DefaultCellSize, BuildTimes times = null, ClimateShift shift = default)
    {
        times ??= new BuildTimes();
        var watch = Stopwatch.StartNew();
        double lap = 0;
        void Lap(string part) { double t = watch.Elapsed.TotalMilliseconds; times.Add($"terrain: {part}", t - lap); lap = t; }
        ArchetypeDef def = Archetypes.For(spec);
        var model = new TerrainModel(spec, def);
        var map = new WorldMap(spec, def, model, cellSize, shift);
        int w = map.Width, h = map.Height, n = map.Count;

        // Continents, mountains, volcanoes and craters, before sea level exists.
        var raw = new float[n];
        Parallel.For(0, h, j =>
        {
            double y = map.CellY(j);
            for (int i = 0; i < w; i++)
            {
                int k = j * w + i;
                raw[k] = model.Raw(map.CellX(i), y, cellSize);
            }
        });
        Lap("raw");

        // Sea level: the quantile that leaves its record's share of the planet above water. A world with no liquid (no air:
        // no seas, lakes or rivers; its ice stays as ore) is all land. Everything here works round its own waterline, 0;
        // its heights stand at its record's sea level once made (below).
        bool bare = !spec.Sea.Present;
        map.LandTarget = bare ? 1f : spec.Sea.LandShare;
        var sorted = (float[])raw.Clone();
        Array.Sort(sorted);
        model.SeaOffset = Quantile(sorted, 1f - map.LandTarget);
        // There the land stands high enough that its deepest crater's floor stays clear of the floor every bare world keeps.
        if (bare) model.SeaOffset -= model.CraterDepthMost;
        // Landforms cut lakes, pools, delta channels and fjords below the water after sea level is
        // chosen, and deltas build out over the shallows. A sparse first pass measures what that
        // does to the land, and sea level is chosen again to make up for it.
        int sampled = 0, wasLand = 0, isLand = 0;
        for (int j = 2; j < h; j += 4)
        for (int i = 2; i < w; i += 4)
        {
            int k = j * w + i;
            sampled++;
            if (raw[k] > model.SeaOffset) wasLand++;
            if (model.Shape(raw[k], map.CellX(i), map.CellY(j), cellSize) >= 0f) isLand++;
        }
        float lost = sampled > 0 ? (wasLand - isLand) / (float)sampled : 0f;
        if (!bare && Math.Abs(lost) > 0.002f) model.SeaOffset = Quantile(sorted, 1f - Math.Clamp(map.LandTarget + lost, 0.02f, 0.98f));
        Lap("sea level");

        // Landform by landform, the final height; and what each cell's landform means for its
        // rivers (plains and wetlands gather many, deserts few), its rain and how dry its air is.
        // Its rain from its water share and warmth, never its look (<see cref="Liquids.Rain"/>).
        float worldRain = Liquids.Rain(spec.Sea.Liquid, map.Damp, spec.Activity);
        var rain = new float[n];
        var rough = new float[n];
        var riverArea = new float[n];
        var dry = new float[n];
        Parallel.For(0, h, j =>
        {
            double y = map.CellY(j);
            for (int i = 0; i < w; i++)
            {
                int k = j * w + i;
                double x = map.CellX(i);
                float e = model.ShapeCell(raw[k], x, y, cellSize, out Landform landform, out float area, out float wet, out dry[k]);
                map.Elevation[k] = e;
                map.Landform[k] = (byte)landform;
                rough[k] = model.Rough(x, y);
                riverArea[k] = Liquids.RiverArea * Math.Clamp(area, 0.6f, 4f);
                if (e < 0f) map.Flags[k] = CellFlags.Water;
                else rain[k] = bare ? 0f : model.Rain(x, y) * worldRain * wet;
            }
        });
        Lap("landforms");

        Climate.Temperature(map);
        Lap("temperature");
        Hydrology.Drainage drainage = Hydrology.Run(map, rain, rough, riverArea);
        Lap("hydrology");
        Climate.Moisture(map, dry);
        Wetness.Run(map, drainage);
        Lap("moisture");
        BiomeRules.Run(map);
        Lap("biomes");

        // Its heights in the world's frame: its waterline at its record's sea level (the sampler stands its fine ground there too).
        float level = spec.Sea.Level;
        int land = 0;
        for (int k = 0; k < n; k++)
        {
            map.Elevation[k] += level;
            map.RiverLevel[k] += level;
            if (map.Has(k, CellFlags.Wetland)) map.WaterTable[k] += level;
            if (!map.Has(k, CellFlags.Water)) land++;
        }
        map.LandFraction = land / (float)n;
        map.Deposits = new DepositField(map);
        Lap("deposits");
        map.GenerationMs = watch.Elapsed.TotalMilliseconds;
        return map;
    }

    /// <summary>The q-quantile of values already sorted ascending.</summary>
    static float Quantile(float[] sorted, float q)
    {
        int index = Math.Clamp((int)(q * sorted.Length), 0, sorted.Length - 1);
        return sorted[index];
    }
}

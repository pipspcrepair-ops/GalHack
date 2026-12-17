using System;
using System.Threading.Tasks;

namespace Planets.Gen;

/// <summary>
/// How wet a world's ground lies, one number a cell from its facts (owner, 16 Dec: "This should permit marsh, bogs and swamps to form
/// naturally due to an intersection between systems"): the land that drains through it and how little it slopes away (the topographic
/// wetness index: catchment per metre of contour over slope, by its logarithm), how little it stands over the first water down its
/// stream, whether it lies in a hollow, and the moisture of its air. No type or landform is asked. Where it stands waterlogged it is a
/// wetland, with the one level its water stands at (<see cref="WorldMap.WaterTable"/>; <see cref="WetGround"/> cuts its ground under that).
/// </summary>
static class Wetness
{
    /// <summary>The wetness index that drains freely, and the one that stands waterlogged.</summary>
    const float Drains = 8f, Logged = 13f;

    /// <summary>Ground this far over the water down its stream is as wet as it can be by it, and ground this far over it is not wet by it at all, m.</summary>
    const float Level = 0.5f, Clear = 5f;

    /// <summary>The gentlest slope that still counts, so dead flat ground has an end.</summary>
    const float Flattest = 0.002f;

    /// <summary>A hollow this shallow holds nothing, and one this deep stands full, m.</summary>
    const float Shallow = 0.1f, Full = 1f;

    /// <summary>Ground this wet and no steeper than this stands waterlogged: steeper, its water would show its slope.</summary>
    const float LoggedWet = 0.5f, LoggedSlope = 0.03f;

    /// <summary>How far its water stands under its own ground where it lies higher than the water down its stream, at the most, m.</summary>
    const float Sunk = 0.5f;

    public static void Run(WorldMap map, Hydrology.Drainage drainage)
    {
        if (map.HumidityKind == Liquid.None) return;
        var logged = new bool[map.Count];
        Rows(map, k =>
        {
            if (map.Has(k, CellFlags.Water | CellFlags.River)) { map.Wetness[k] = 1f; return; }
            float contour = drainage.Catchment[k] * 1e6f / map.CellSize;
            float drained = contour <= 0f ? 0f : Mathx.Smooth(Drains, Logged, MathF.Log(contour / MathF.Max(Flattest, map.Slope[k])));
            float low = Mathx.Smooth(Clear, Level, map.Elevation[k] - drainage.Waterline[k]);
            float held = Mathx.Smooth(Shallow, Full, drainage.Hollow[k]);
            map.Wetness[k] = map.Humidity[k] * MathF.Max(held, 0.5f * (drained + low));
            logged[k] = map.Wetness[k] >= LoggedWet && map.Slope[k] < LoggedSlope && !BiomeRules.Frozen(map, k);
        });
        Mark(map, logged);
        Stand(map, drainage);
    }

    /// <summary>The waterlogged cells as whole wetlands: none of a lone cell or two, no holes, and a river's own cells where it runs through one.</summary>
    static void Mark(WorldMap map, bool[] logged) => Rows(map, k =>
    {
        if (map.Has(k, CellFlags.Water)) return;
        int near = 0;
        for (int c = 0; c < 9; c++) if (c != 4 && logged[map.Index(k % map.Width + c % 3 - 1, k / map.Width + c / 3 - 1)]) near++;
        if (near >= (logged[k] ? 2 : map.Has(k, CellFlags.River) ? 3 : 6) && !BiomeRules.Frozen(map, k) && map.Slope[k] < 2f * LoggedSlope) map.Flags[k] |= CellFlags.Wetland;
    });

    /// <summary>
    /// The level each wetland cell's water stands at: its river's; what its hollow fills to; else the water's down its stream, never far
    /// under its own ground. Then eased from cell to cell, so one wetland's water runs level but for its rivers' fall; and the map's own
    /// ground there, which what reads the map alone stands on.
    /// </summary>
    static void Stand(WorldMap map, Hydrology.Drainage drainage)
    {
        float[] own = new float[map.Count], at = map.WaterTable, next = new float[map.Count];
        bool Fixed(int k) => map.Has(k, CellFlags.River) || drainage.Hollow[k] > Shallow;
        Rows(map, k =>
        {
            if (!map.Has(k, CellFlags.Wetland)) return;
            own[k] = at[k] = Math.Max(0f, map.Has(k, CellFlags.River) ? map.RiverLevel[k] - SurfaceSampler.RiverDrop
                : drainage.Hollow[k] > Shallow ? map.Elevation[k] + drainage.Hollow[k] : Math.Max(drainage.Waterline[k], map.Elevation[k] - Sunk));
        });
        for (int pass = 0; pass < 8; pass++)
        {
            Rows(map, k =>
            {
                next[k] = at[k];
                if (!map.Has(k, CellFlags.Wetland) || Fixed(k)) return;
                float sum = 0f;
                int n = 0;
                for (int c = 0; c < 9; c++)
                {
                    int nb = map.Index(k % map.Width + c % 3 - 1, k / map.Width + c / 3 - 1);
                    if (map.Has(nb, CellFlags.Wetland)) { sum += at[nb]; n++; }
                }
                next[k] = Math.Clamp(sum / n, Math.Max(0f, own[k] - 2f * Sunk), own[k] + Sunk);
            });
            Array.Copy(next, at, next.Length);
        }
        Rows(map, k =>
        {
            if (map.Has(k, CellFlags.Wetland) && !map.Has(k, CellFlags.River)) map.Elevation[k] = WetGround.Ground(map, k, map.Elevation[k]);
        });
    }

    static void Rows(WorldMap map, Action<int> cell) => Parallel.For(0, map.Height, j =>
    {
        for (int k = j * map.Width, end = k + map.Width; k < end; k++) cell(k);
    });
}

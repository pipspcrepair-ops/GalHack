using System;
using System.Threading.Tasks;

namespace Planets.Gen;

/// <summary>
/// How wet a world's ground lies, one number a cell from its facts (owner, 16 Dec: "This should permit marsh, bogs and swamps to form
/// naturally due to an intersection between systems"): the land that drains through it and how little it slopes away (the topographic
/// wetness index: catchment per metre of contour over slope, by its logarithm), how little it stands over the first water down its
/// stream, whether it lies in a hollow, and the moisture of its air. No type or landform is asked.
/// </summary>
static class Wetness
{
    /// <summary>The wetness index that drains freely, and the one that stands waterlogged.</summary>
    const float Drains = 8f, Logged = 13f;

    /// <summary>Ground this far over the water down its stream is as wet as it can be by it, and ground this far over it is not wet by it at all, m.</summary>
    const float Level = 0.5f, Clear = 5f;

    /// <summary>The gentlest slope that still counts, so dead flat ground has an end.</summary>
    const float Flattest = 0.002f;

    public static void Run(WorldMap map, Hydrology.Drainage drainage)
    {
        if (map.HumidityKind == Liquid.None) return;
        Parallel.For(0, map.Height, j =>
        {
            for (int k = j * map.Width, end = k + map.Width; k < end; k++)
            {
                if (map.Has(k, CellFlags.Water | CellFlags.River)) { map.Wetness[k] = 1f; continue; }
                float contour = drainage.Catchment[k] * 1e6f / map.CellSize;
                float drained = contour <= 0f ? 0f : Mathx.Smooth(Drains, Logged, MathF.Log(contour / MathF.Max(Flattest, map.Slope[k])));
                float low = Mathx.Smooth(Clear, Level, map.Elevation[k] - drainage.Waterline[k]);
                float held = Mathx.Smooth(0.1f, 1f, drainage.Hollow[k]);
                map.Wetness[k] = map.Humidity[k] * MathF.Max(held, 0.5f * (drained + low));
            }
        });
    }
}

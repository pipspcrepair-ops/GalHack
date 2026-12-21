using System;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.World;

namespace Slice.Surface;

/// <summary>
/// The sea's dry mask round a point (<see cref="SurfaceZone"/>'s KeepDry): <see cref="Texels"/> x <see cref="Texels"/> metre texels
/// from a whole-metre corner, 255 where the sea is kept off, 0 elsewhere. Built from the world's own facts alone (its stamps, its
/// water, the columns dug), so a worker builds it and the main thread only uploads it.
/// </summary>
public static class DryMask
{
    public const int Texels = 256;

    /// <summary>The mask's low corner round a point, whole metres.</summary>
    public static (float X, float Z) Corner(Vector3 round) => (MathF.Floor(round.X) - Texels / 2, MathF.Floor(round.Z) - Texels / 2);

    /// <summary>
    /// Every place's footprint dug below the sea's level, round a point, where the ground holds no sea (as the water is decided,
    /// <see cref="PlanetTerrainSource.WaterSurfaceAt"/>), marked into a cleared mask; a texel two stamps share is asked once. The count marked.
    /// </summary>
    public static int Places(PlanetWorld planet, Vector3 round, byte[] mask)
    {
        PlanetTerrainSource src = planet.Source;
        var (ox, oz) = Corner(round);
        int marked = 0;
        foreach (TerrainStamp st in src.Stamps)
        {
            if (st.Shape == StampShape.Road || st.CarveBottom >= src.WaterLevel) continue; // nothing of it dug below the sea
            Vector3 at = planet.NearestCopy(new Vector3(st.MinX, 0f, st.MinZ), round);
            int i0 = (int)(at.X - ox), k0 = (int)(at.Z - oz), w = st.MaxX - st.MinX + 1, d = st.MaxZ - st.MinZ + 1;
            if (i0 + w < 0 || k0 + d < 0 || i0 >= Texels || k0 >= Texels) continue;
            for (int k = Math.Max(0, k0); k < Math.Min(Texels, k0 + d); k++)
            for (int i = Math.Max(0, i0); i < Math.Min(Texels, i0 + w); i++)
            {
                int t = k * Texels + i;
                if (mask[t] != 0) continue; // asked already (another stamp over it)
                double x = Mathx.WrapX(ox + i + 0.5, planet.Width), z = Mathx.Wrap(oz + k + 0.5, planet.Height);
                if (src.WaterSurfaceAt(x, z, out _)) { mask[t] = Wet; continue; }
                mask[t] = Dry;
                marked++;
            }
        }
        for (int t = 0; t < mask.Length; t++) if (mask[t] == Wet) mask[t] = 0;
        return marked;
    }

    const byte Dry = 255, Wet = 1;

    /// <summary>One dug column marked in a mask round a point; false when it lies beyond it.</summary>
    public static bool Dug(PlanetWorld planet, byte[] mask, Vector3 round, int cx, int cz)
    {
        Vector3 at = planet.NearestCopy(new Vector3(cx, 0f, cz), round);
        int i = (int)(at.X - MathF.Floor(round.X)) + Texels / 2, k = (int)(at.Z - MathF.Floor(round.Z)) + Texels / 2;
        if (i < 0 || k < 0 || i >= Texels || k >= Texels) return false;
        mask[k * Texels + i] = Dry;
        return true;
    }
}

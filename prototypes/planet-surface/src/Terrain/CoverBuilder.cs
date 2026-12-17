using System;
using System.Collections.Generic;
using GalHack.Plants;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using Planets.Look;

namespace PlanetSurface.Terrain;

/// <summary>One 16 m square of ground cover: instance buffers by species, far-reaching instances first.</summary>
public sealed class CoverCell
{
    public int Cx, Cz;
    /// <summary>The streamer's world when it began: dropped if that was cleared meanwhile.</summary>
    public PlanetSurface.World.Generation.Stamp Of;

    /// <summary>When it landed in sight (TerrainStreamer.CoverClock; 0: before it could be seen): its tufts grow in from then (flora_cover.gdshader).</summary>
    public int Born;

    /// <summary>Species index, and its instances (sixteen floats each, in metres from the cell's corner).</summary>
    public readonly List<(int Plant, float[] Buffer, int Count)> Plants = new();
}

/// <summary>
/// Lays out ground cover: grass, flowers, low scrub, reeds and the like, by biome, on workers, one
/// 16 m cell at a time. Every instance rolls how far from the player it still shows, most of them
/// close: so cover is thick round your feet and thins smoothly with distance, the far end sparse. The
/// streamer draws nothing beyond <see cref="FarReach"/>, and the shader shrinks each tuft away at
/// its own reach, so nothing pops. It keeps off roads, pads, dug ground, water and bare rock.
/// </summary>
public static class CoverBuilder
{
    public const int CellSize = 16;
    public const float NearReach = 30f, FarReach = 112f;
    const float Step = 0.62f;
    static readonly int PerSide = (int)(CellSize / Step);

    /// <summary>How far an instance with this roll shows, m. Keep in step with shaders/flora_cover.gdshader.</summary>
    public static float ReachOf(float roll)
    {
        float k = 1f - roll;
        return NearReach + (FarReach - NearReach) * k * k * k * k;
    }

    readonly record struct Spot(int Plant, float Roll, Transform3D Place, Rgb Tint);

    /// <summary>Each worker's list of a cell's tufts, kept for its next cell.</summary>
    [ThreadStatic] static List<Spot> _spots;

    /// <summary>One spot's rolls, in the order they are drawn: where it roots in its cell (m), then what grows there, if anything does.</summary>
    readonly record struct Draw(float X, float Z, float Pick, float Kin, float Size, float Turn, float Roll, float Lean)
    {
        public Draw(ref Rng rng, int i, int j) : this((i + rng.Float()) * Step, (j + rng.Float()) * Step, rng.Float(), rng.Float(), rng.Float(), rng.Float(), rng.Float(), rng.Float()) { }
    }

    static Rng Rolls(GroundPalette pal, int cx, int cz) => new(Hash.Of(pal.Map.Spec.Seed, cx, cz, 0xC07E));

    /// <summary>Where every spot of a cell roots (metres from its corner), whether anything grows there or not.</summary>
    public static List<(float X, float Z)> Roots(GroundPalette pal, int cx, int cz)
    {
        Rng rng = Rolls(pal, cx, cz);
        var roots = new List<(float, float)>(PerSide * PerSide);
        for (int j = 0; j < PerSide; j++)
        for (int i = 0; i < PerSide; i++)
        {
            var d = new Draw(ref rng, i, j);
            roots.Add((d.X, d.Z));
        }
        return roots;
    }

    /// <summary>A spot's id among <see cref="PlanetSurface.World.PlanetWorld.Felled"/>, from its cell and where it roots in it: apart from every tree's (they stop short of the 62nd bit).</summary>
    public static long Id(int cx, int cz, float x, float z) => 1L << 62 | (long)(cx * PerSide + (int)(x / Step)) << 31 | (long)(cz * PerSide + (int)(z / Step));

    /// <summary>How far a tuft's leaves lie out from its root, at the most, metres.</summary>
    public const float Reach = 0.55f;

    /// <summary>How thick a wetland grows at the least, as <see cref="PlanetFlora.CoverDensity"/>: its own ground is wet, however dry its world.</summary>
    const float WetDensity = 1.1f;

    /// <summary>How high ground stands over the water it lies by, m: its wetland's own, or the sea's.</summary>
    static float Over(GroundSample s, PlanetTerrainSource source) => s.Height - (s.Boggy ? s.Level - SurfaceSampler.RiverDrop : source.WaterLevel);

    public static CoverCell Build(int cx, int cz, PlanetTerrainSource source, GroundPalette pal, IReadOnlySet<long> dug)
    {
        var cell = new CoverCell { Cx = cx, Cz = cz };
        PlanetFlora flora = pal.Flora;
        if (flora == null || flora.Book.Barren) return cell;
        double w = pal.Map.WidthMeters, h = pal.Map.HeightMeters;
        double x0 = cx * (double)CellSize, z0 = cz * (double)CellSize;
        float region = flora.RegionAt(x0 + CellSize * 0.5, z0 + CellSize * 0.5);
        Rng rng = Rolls(pal, cx, cz);
        var spots = _spots ??= new List<Spot>(PerSide * PerSide / 2);
        spots.Clear();
        for (int j = 0; j < PerSide; j++)
        for (int i = 0; i < PerSide; i++)
        {
            var (lx, lz, pick, kin, size, turn, roll, lean) = new Draw(ref rng, i, j);
            double x = x0 + lx, z = z0 + lz;
            Biome biome = pal.BiomeAt(x, z);
            CoverMix mix = PlanetFlora.CoverOf(biome);
            float field = flora.CoverField(x, z);
            // Grass lies in drifts; flowers gather in the drifts' thick parts; the rest thinly everywhere.
            float reeds = mix.Reed * Math.Clamp((0.7f - field) * 2.4f, 0.2f, 1f), grass = mix.Grass * Math.Clamp(0.55f + field * 1.1f, 0f, 1.2f), forb = mix.Forb * Math.Clamp((field - 0.35f) * 3.2f, 0f, 1.6f);
            // A wetland's growth goes by its height over the water: reeds thick in its edge, in stands with gaps, and the rest above.
            GroundSample? read = pal.InWetland(x, z) ? source.Ground(x, z, 1) : null;
            float edge = read is { Boggy: true } g ? Mathx.Smooth(0.5f, 0.2f, Over(g, source)) : 0f;
            reeds = Mathx.Lerp(reeds, mix.Reed * 2.2f * Math.Clamp((0.85f - field) * 4f, 0.1f, 1f), edge);
            grass *= 1f - 0.6f * edge;
            float at = pick / (read is { Boggy: true } ? Math.Max(flora.CoverDensity, WetDensity) : flora.CoverDensity);
            PlantFamily family;
            if ((at -= forb) < 0f) family = PlantFamily.Forb;
            else if ((at -= reeds) < 0f) family = PlantFamily.Reed;
            else if ((at -= mix.Pins) < 0f) family = PlantFamily.Pins;
            else if ((at -= mix.Moss) < 0f) family = PlantFamily.Moss;
            else if ((at -= mix.Twig) < 0f) family = PlantFamily.Twig;
            else if ((at -= grass) < 0f) family = PlantFamily.Grass;
            else continue;
            Plant plant = flora.Book.Pick((int)biome, family, region, flora.GroveRoll(x, z, kin));
            if (plant == null) continue;

            // A wetland's growth runs down to its water's edge and a little way in; a shore's and a river's keep out of it.
            GroundSample s = read ?? source.Ground(x, z, 1);
            float ground = s.Height, over = Over(s, source);
            bool reed = family == PlantFamily.Reed;
            if (s.Boggy ? over < (reed ? -0.5f : family == PlantFamily.Grass ? -0.1f : 0.02f) || (reed && over > 0.5f) : reed ? s.InWater || over < 0.1f || (over > 1.6f && biome is not (Biome.Swamp or Biome.Marsh or Biome.SporeMarsh or Biome.HotSpring or Biome.Oasis or Biome.Riverbank)) : s.InWater || over < 0.6f) continue;
            if (pal.DeadZones.Count > 0 && roll < pal.Deadness(x, z)) continue;
            // Ground cover thins out into a place's made ground over its blend and apron (and creeps a little way onto an old
            // one's yard), rather than stopping in a hard line round it.
            float built = source.Built(x, z, out bool onRoad);
            if ((onRoad || built > 0f)
                && !(onRoad && built <= 0f && size < 0.4f && source.GrowsOnRoad(x, z))
                && !source.OnWild(x, z, out _)
                && !(!onRoad && built < 1f && FarBuilder.Feather(roll) >= FarBuilder.Smooth(0.5f, 1f, built))) continue;
            int gx = (int)Math.Floor(x), gz = (int)Math.Floor(z);
            if (FarBuilder.Dug(dug, gx, gz)) continue;
            float hx = (source.SurfaceHeight(Mathx.WrapX(x + 0.7, w), z) - ground) / 0.7f, hz = (source.SurfaceHeight(x, Mathx.Wrap(z + 0.7, h)) - ground) / 0.7f;
            float slope2 = hx * hx + hz * hz;
            if (slope2 > 0.8f || source.SoilCover(x, z, slope2) < 0.45f) continue;
            if (source.CellDensity(gx, (int)Math.Floor(ground - 0.6f), gz) <= 0f) continue; // a cave mouth: nothing to root in
            if (FarBuilder.Overhangs(source, x, z, ground, Reach)) continue; // its leaves would lie out over a place's opening

            // Roots under the low side of the slope, leaning with the land by half, so no tuft stands proud of it.
            float scale = Mathx.Lerp(0.72f, 1.28f, size) * (biome == Biome.Bog && family == PlantFamily.Grass ? 1.5f : 1f); // a bog's sedge stands in tussocks
            var basis = new Basis(Vector3.Up, turn * Mathf.Tau).Scaled(new Vector3(scale, Mathx.Lerp(0.8f, 1.25f, lean) * scale, scale));
            if (slope2 > 0.0025f)
            {
                float slope = MathF.Sqrt(slope2);
                basis = new Basis(new Vector3(-hz, 0f, hx) / slope, -MathF.Atan(slope) * 0.5f) * basis;
            }
            float y = ground - MathF.Sqrt(slope2) * 0.32f * scale;
            Rgb tint = family is PlantFamily.Pins ? flora.Tint(plant, size, x, z) : Rgb.Lerp(flora.Tint(plant, size, x, z), pal.SoilAt(x, z, out _), family == PlantFamily.Grass ? 0.34f : 0.25f);
            spots.Add(new Spot(plant.Index, roll, new Transform3D(basis, new Vector3(lx, y, lz)), tint));
        }

        // Far-reaching first (lowest roll), per species: the streamer takes as many of each as a cell's distance allows.
        spots.Sort(static (a, b) => a.Plant != b.Plant ? a.Plant.CompareTo(b.Plant) : a.Roll.CompareTo(b.Roll));
        for (int a = 0; a < spots.Count;)
        {
            int b = a;
            while (b < spots.Count && spots[b].Plant == spots[a].Plant) b++;
            var buffer = new float[(b - a) * 16];
            for (int k = a; k < b; k++)
            {
                Spot t = spots[k];
                int o = (k - a) * 16;
                Basis m = t.Place.Basis;
                buffer[o] = m.X.X; buffer[o + 1] = m.Y.X; buffer[o + 2] = m.Z.X; buffer[o + 3] = t.Place.Origin.X;
                buffer[o + 4] = m.X.Y; buffer[o + 5] = m.Y.Y; buffer[o + 6] = m.Z.Y; buffer[o + 7] = t.Place.Origin.Y;
                buffer[o + 8] = m.X.Z; buffer[o + 9] = m.Y.Z; buffer[o + 10] = m.Z.Z; buffer[o + 11] = t.Place.Origin.Z;
                buffer[o + 12] = t.Tint.R; buffer[o + 13] = t.Tint.G; buffer[o + 14] = t.Tint.B; buffer[o + 15] = t.Roll;
            }
            cell.Plants.Add((spots[a].Plant, buffer, b - a));
            a = b;
        }
        return cell;
    }
}

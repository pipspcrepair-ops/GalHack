using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Planets.Gen;
using PlanetSurface.Infra;

namespace PlanetSurface.World;

public sealed partial class PlanetWorld
{
    /// <summary>
    /// What the world stands on the ground within a circle (centre x, z; metres), each thing that reaches it by name: what is laid
    /// (<see cref="LaidBy"/>) and "ore tell" (the rocks over a deposit). Tests ask here what stands by a place (the bunker).
    /// </summary>
    /// <param name="besides">a place not to count (the one asking)</param>
    public IEnumerable<string> Occupants(double x, double z, float radius, Poi.PoiSite besides = null)
    {
        foreach (string laid in LaidBy(Map, Source, Infra, x, z, radius, besides?.Stamp)) yield return laid;
        // An ore deposit's tell (InfraLayer.OrePieces: rocks stood over the deposits that show): its slabs and boulders spread to the body's edge.
        float seen = DepositField.MaxBodyRadius + radius;
        foreach (Deposit dep in Map.Deposits.InRect(x - seen, z - seen, x + seen, z + seen))
        {
            float reach = PlanetTerrainSource.OreRadius(dep) * 1.05f + radius;
            if (Math.Pow(Mathx.WrapDelta(dep.X - x, Width), 2) + Math.Pow(Mathx.WrapDelta(dep.Y - z, Height), 2) < reach * reach && InfraLayer.HasTell(this, dep)) yield return "ore tell";
        }
    }

    static partial void StandsAround(WorldMap map, PlanetTerrainSource ground, object around, double x, double z, float radius, ref bool stands) =>
        stands = LaidBy(map, ground, around as InfraNetwork ?? new InfraNetwork(), x, z, radius, null).Any();

    /// <summary>
    /// Everything laid on a world within a circle, by name: whatever shapes its finished ground, by its stamp (a place's pad and what grounds
    /// it, a city's lots and yards, a ruin and its drive, a crater, what runs under a town and its ways in), and what stands with no stamp of
    /// its own: the decks of the ways (bridges and tunnels with the rest), poles, pylons, substations and the wires between them, wrecks,
    /// landing spots.
    /// </summary>
    /// <param name="besides">a stamp not to count (the asker's own)</param>
    static IEnumerable<string> LaidBy(WorldMap map, PlanetTerrainSource ground, InfraNetwork net, double x, double z, float radius, TerrainStamp besides)
    {
        double w = map.WidthMeters, h = map.HeightMeters;
        bool Reaches(double cx, double cz, double halfX, double halfZ)
        {
            double dx = Math.Max(Math.Abs(Mathx.WrapDelta(cx - x, w)) - halfX, 0), dz = Math.Max(Math.Abs(Mathx.WrapDelta(cz - z, h)) - halfZ, 0);
            return dx * dx + dz * dz < (double)radius * radius;
        }
        // The stamps that can touch any point of the circle, asked for every 32 m over its square (they are kept by 64 m squares).
        var near = new HashSet<int>();
        for (double dz = -radius; ; dz = Math.Min(dz + 32, radius))
        {
            for (double dx = -radius; ; dx = Math.Min(dx + 32, radius))
            {
                near.UnionWith(ground.StampsAt(x + dx, z + dz));
                if (dx >= radius) break;
            }
            if (dz >= radius) break;
        }
        // (A way's stretches are its stamps too, each a box round its whole course: the ways are asked for by their lines, below.)
        foreach (int i in near)
            if (ground.Stamps[i] is { Shape: not StampShape.Road } s && s != besides && Reaches((s.MinX + s.MaxX) * 0.5, (s.MinZ + s.MaxZ) * 0.5, s.ReachX, s.ReachZ)) yield return s.Name;
        foreach (FlavourRuin r in net.Ruins)
            if (r.Drive is { } s && Reaches((s.MinX + s.MaxX) * 0.5, (s.MinZ + s.MaxZ) * 0.5, s.ReachX, s.ReachZ)) yield return s.Name;
        // A deck's width either side of its line: the nearest line within reach.
        const float Widest = 10f;
        if (net.Nearest(x, z, radius + Widest, out _, out double d) is { } route && d - route.HalfWidth < radius) yield return $"{route.Kind} {route.Id}";
        foreach (PowerPole pole in net.Power.Poles)
        {
            // A pylon's feet spread a few metres, a substation has its yard.
            double half = pole.Pylon ? 8 : pole.Role == PowerRole.Substation ? 12 : 1;
            if (Reaches(pole.X, pole.Z, half, half)) yield return pole.Pylon ? "Pylon" : $"{pole.Role}";
        }
        foreach (PowerWire wire in net.Power.Wires)
        {
            if (!wire.Spanned) continue;
            PowerPole a = net.Power.Poles[wire.A], b = net.Power.Poles[wire.B];
            double ax = Mathx.WrapDelta(a.X - x, w), az = Mathx.WrapDelta(a.Z - z, h), sx = Mathx.WrapDelta(b.X - a.X, w), sz = Mathx.WrapDelta(b.Z - a.Z, h);
            double t = Math.Clamp(-(ax * sx + az * sz) / Math.Max(sx * sx + sz * sz, 1e-9), 0, 1), px = ax + sx * t, pz = az + sz * t;
            if (px * px + pz * pz < (double)radius * radius) yield return "Wire";
        }
        foreach (WreckSite k in net.Wrecks)
        {
            var (wx, wz) = k.World(k.Width * 0.5f, k.Length * 0.5f);
            float half = MathF.Sqrt(k.Width * k.Width + k.Length * k.Length) * 0.5f;
            if (Reaches(wx, wz, half, half)) yield return k.Site;
        }
        foreach (LandingSpot l in net.LandingSpots)
            if (Reaches(l.X, l.Z, l.Radius, l.Radius)) yield return "Landing spot";
    }
}

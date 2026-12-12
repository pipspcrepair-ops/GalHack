using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Planets.Gen;
using PoiGenerator.Gen;
using PInt3 = PoiGenerator.Gen.Int3;

namespace PlanetSurface.Infra;

/// <summary>
/// What runs under a town (design doc "Infrastructure", underground networks), on the town's real
/// ground: the generator's plan for its street grid, built into blocks, the cells it takes out of the
/// ground as buried stamps, and small pads where it comes to the surface. Cells are world cells on
/// the copy of the planet the town's centre is on, so they can run past a seam.
/// </summary>
public sealed class UnderTown
{
    public UnderPlan Scheme;
    public UnderBuilt Built;
    public readonly List<TerrainStamp> Stamps = new();
    /// <summary>How long planning and building it on its ground took, ms (tests print it).</summary>
    public double PlanMs;
    /// <summary>The block cells, by tile of <see cref="MeshTile"/> metres: what each streamed tile draws.</summary>
    public readonly Dictionary<(int X, int Z), List<PInt3>> Tiles = new();
    /// <summary>Lowest and highest occupied cell, for the dark over the whole of it.</summary>
    public int Bottom, Top;
    /// <summary>The columns (canonical cells) where it opens to the sky: its ways in, the air round their heads and lining standing clear of the ground.</summary>
    readonly HashSet<(int X, int Z)> _sky = new();

    public const int MeshTile = 48, StampTile = 32;

    UnderSite _site;
    /// <summary>Street-grid ranges (along, across) a house must keep clear of: the ways up come through them.</summary>
    List<(int A0, int A1, int U0, int U1)> _reserved;

    /// <summary>
    /// The underground of a town or a city before its ground is known, from the streets it laid, the world's old tech and how long ago
    /// and how hard it fell: which lots it needs (<see cref="Takes"/>). Plan it once the roads, houses and ruins are down. None on a world
    /// never inhabited, nor under streets with no main street through their middle.
    /// </summary>
    public static UnderTown Reserve(StreetGrid grid, WorldProfile profile, RuinAge age, ulong seed)
    {
        if (profile == null || !profile.Inhabited) return null;
        var site = new UnderSite
        {
            X = (int)Math.Floor(grid.X), Z = (int)Math.Floor(grid.Z), AlongX = grid.AlongX, AlongZ = grid.AlongZ,
            PitchA = grid.PitchA, PitchU = grid.PitchU, Streets = grid.Streets, Tech = profile.Before, Ruin = age, Seed = seed,
        };
        if (site.Main.From == site.Main.To) return null;
        return new UnderTown { _site = site, _reserved = Underground.Reserved(site).ToList() };
    }

    /// <summary>Whether a lot centred at a spot, reaching this far from its centre, stands where a way up from it comes through.</summary>
    public bool Takes(double x, double z, double reach, double w, double h)
    {
        double dx = Mathx.WrapDelta(x - (_site.X + 0.5), w), dz = Mathx.WrapDelta(z - (_site.Z + 0.5), h);
        double along = dx * _site.AlongX + dz * _site.AlongZ, across = -dx * _site.AlongZ + dz * _site.AlongX;
        return _reserved.Any(k => along + reach > k.A0 && along - reach < k.A1 && across + reach > k.U0 && across - reach < k.U1);
    }

    /// <summary>Whether a spot, reaching this far round it, stands where it opens to the sky: nothing set down on the surface may stand in a way in.</summary>
    public bool Opens(double x, double z, double reach, double w, double h)
    {
        for (int cz = (int)Math.Floor(z - reach); cz <= (int)Math.Floor(z + reach); cz++)
            for (int cx = (int)Math.Floor(x - reach); cx <= (int)Math.Floor(x + reach); cx++)
                if (_sky.Contains((WrapCell(cx, w), WrapCell(cz, h)))) return true;
        return false;
    }

    /// <summary>
    /// Plans and builds it on the ground as the town and its roads left it: true deck, banks and pads under every shaft; its outfall
    /// pipe keeps out from under water and every pad on the ground (a place's, a ruin's). Safe to run beside the world's other towns'.
    /// </summary>
    public void Plan(PlanetTerrainSource ground, IReadOnlyList<TerrainStamp> pads)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        double w = ground.Width, h = ground.Height;
        // Only the pads the pipe could reach.
        double reach = _site.Streets.Max(t => Math.Abs(t.A) + Math.Abs(t.B) + 2) * Math.Max(_site.PitchA, _site.PitchU) + Underground.OutfallReach;
        var near = pads.Where(p => Math.Abs(Mathx.WrapDelta(p.CenterX - _site.X, w)) < reach + p.ReachX && Math.Abs(Mathx.WrapDelta(p.CenterZ - _site.Z, h)) < reach + p.ReachZ).ToList();
        // Each column of ground looked at once, for the plan (which levels against all the ground round its runs) and the build: those
        // under its streets and as far round them as it levels against, first, split between the cores; any other when it is wanted.
        float Height(int x, int z) => ground.SurfaceHeight(Mathx.WrapX(x + 0.5, w), Mathx.Wrap(z + 0.5, h));
        const int Band = Underground.Reach + 2;
        var bands = _site.Streets.Select(t =>
        {
            var (px, pz) = _site.At(t.A * _site.PitchA, t.B * _site.PitchU);
            var (qx, qz) = t.Along ? _site.At((t.A + 1) * _site.PitchA, t.B * _site.PitchU) : _site.At(t.A * _site.PitchA, (t.B + 1) * _site.PitchU);
            return (X0: Math.Min(px, qx) - Band, Z0: Math.Min(pz, qz) - Band, X1: Math.Max(px, qx) + Band, Z1: Math.Max(pz, qz) + Band);
        }).ToList();
        int bx = bands.Min(r => r.X0), bz = bands.Min(r => r.Z0), bw = bands.Max(r => r.X1) - bx + 1, bh = bands.Max(r => r.Z1) - bz + 1;
        var under = new float[bw * bh];
        Array.Fill(under, float.NaN);
        System.Threading.Tasks.Parallel.ForEach(bands, r =>
        {
            for (int z = r.Z0; z <= r.Z1; z++)
                for (int x = r.X0; x <= r.X1; x++) under[(z - bz) * bw + x - bx] = Height(x, z);
        });
        var heights = new Dictionary<(int, int), float>();
        _site.Ground = (x, z) =>
        {
            if ((uint)(x - bx) < (uint)bw && (uint)(z - bz) < (uint)bh && under[(z - bz) * bw + x - bx] is var u && !float.IsNaN(u)) return u;
            if (!heights.TryGetValue((x, z), out float g)) heights[(x, z)] = g = Height(x, z);
            return g;
        };
        _site.Avoid = (x, z) =>
        {
            double cx = Mathx.WrapX(x + 0.5, w), cz = Mathx.Wrap(z + 0.5, h);
            GroundSample g = ground.Sampler.Sample(cx, cz, 4);
            if (ground.Wet(g, 2f)) return true;
            foreach (TerrainStamp p in near)
                if (Math.Abs(Mathx.WrapDelta(p.CenterX - cx, w)) < p.ReachX + 6 && Math.Abs(Mathx.WrapDelta(p.CenterZ - cz, h)) < p.ReachZ + 6) return true;
            return false;
        };
        Scheme = Underground.Plan(_site);
        Built = Underground.Build(Scheme, _site.Ground);
        Lay(w, h);
        PlanMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    /// <summary>The stamps and the mesh tiles: one buried stamp for each patch of the ground it opens.</summary>
    void Lay(double w, double h)
    {
        var patches = new Dictionary<(int X, int Z), List<PInt3>>();
        Bottom = int.MaxValue;
        Top = int.MinValue;
        foreach (PInt3 c in Built.Occupied)
        {
            var key = (FloorDiv(c.X, StampTile), FloorDiv(c.Z, StampTile));
            if (!patches.TryGetValue(key, out var list)) patches[key] = list = new List<PInt3>();
            list.Add(c);
            Bottom = Math.Min(Bottom, c.Y);
            Top = Math.Max(Top, c.Y);
        }
        foreach (var (key, cells) in patches.OrderBy(p => p.Key.X).ThenBy(p => p.Key.Z))
        {
            int lo = cells.Min(c => c.Y), hi = cells.Max(c => c.Y), height = hi - lo + 1;
            int x0 = key.X * StampTile, z0 = key.Z * StampTile;
            var carve = new bool[height * StampTile * StampTile];
            foreach (PInt3 c in cells) carve[((c.Y - lo) * StampTile + (c.Z - z0)) * StampTile + (c.X - x0)] = true;
            Stamps.Add(TerrainStamp.Buried("Underground", WrapCell(x0, w), WrapCell(z0, h), StampTile, StampTile, lo, height, carve, w, h));
        }
        foreach (PInt3 c in Built.Daylight) _sky.Add((WrapCell(c.X, w), WrapCell(c.Z, h)));
        foreach (PInt3 c in Built.Blocks.Keys)
        {
            var key = (FloorDiv(c.X, MeshTile), FloorDiv(c.Z, MeshTile));
            if (!Tiles.TryGetValue(key, out var list)) Tiles[key] = list = new List<PInt3>();
            list.Add(c);
        }
        // Small level pads where it comes up: the head of the station stairs and the culvert's apron.
        foreach (UnderStairs s in Scheme.Stairs)
        {
            PInt3 d = s.Down.Vec();
            Stamps.Add(Pad("Station entrance", s.X - d.X * 3 - 4, s.Z - d.Z * 3 - 4, 9, 9, s.TopY, w, h, StampSurface.Concrete));
        }
        // The ground the culvert lays in front of its headwall (UnderOutfall.Laid).
        const int Half = UnderOutfall.Laid, Out = UnderOutfall.Out;
        foreach (UnderOutfall o in Scheme.Outfalls)
            Stamps.Add(Pad("Outfall", o.X + o.DirX * Out - Half, o.Z + o.DirZ * Out - Half, Half * 2 + 1, Half * 2 + 1, o.Y, w, h, StampSurface.Natural));
    }

    /// <summary>A pad's apron (level with it) and its blend into the ground round it, metres: together, the culvert's.</summary>
    const int PadApron = 1, PadBlend = UnderOutfall.Blend - PadApron;

    static TerrainStamp Pad(string name, int x, int z, int sx, int sz, int y, double w, double h, StampSurface surface)
    {
        int cx = WrapCell(x, w), cz = WrapCell(z, h);
        return new TerrainStamp(name, cx, cz, cx + sx, cz + sz, y, PadApron, PadBlend, w, h) { Surface = surface, Wear = 0.9f };
    }

    static int WrapCell(int v, double size) => (int)Math.Floor(Mathx.Wrap(v + 0.5, size));
    static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;
}

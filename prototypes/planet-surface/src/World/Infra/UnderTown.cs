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

    public const int MeshTile = 48, StampTile = 32;

    UnderSite _site;
    /// <summary>Street-grid ranges (along, across) a house must keep clear of: the ways up come through them.</summary>
    List<(int A0, int A1, int U0, int U1)> _reserved;

    /// <summary>
    /// A town's underground before its ground is known, from the grid its streets were laid on, the world's old tech and how long ago
    /// and how hard it fell: which lots it needs (<see cref="Takes"/>). Plan it once the roads, houses and ruins are down. None on a world never inhabited.
    /// </summary>
    public static UnderTown Reserve(StreetGrid grid, WorldProfile profile, RuinAge age, ulong seed)
    {
        if (profile == null || !profile.Inhabited) return null;
        var site = new UnderSite
        {
            X = (int)Math.Floor(grid.X), Z = (int)Math.Floor(grid.Z), AlongX = grid.AlongX, AlongZ = grid.AlongZ,
            MainHalf = (int)grid.Half, Block = (int)grid.Block, Arm = (int)grid.Arm, BackSide = grid.Side,
            Blocks = grid.Blocks, Crossings = grid.Crossings.ToArray(), Back = grid.Back, Tech = profile.Before, Ruin = age, Seed = seed,
        };
        return new UnderTown { _site = site, _reserved = Underground.Reserved(site).ToList() };
    }

    /// <summary>Whether a lot centred at a spot, reaching this far from its centre, stands where a way up from it comes through.</summary>
    public bool Takes(double x, double z, double reach, double w, double h)
    {
        double dx = Mathx.WrapDelta(x - (_site.X + 0.5), w), dz = Mathx.WrapDelta(z - (_site.Z + 0.5), h);
        double along = dx * _site.AlongX + dz * _site.AlongZ, across = -dx * _site.AlongZ + dz * _site.AlongX;
        return _reserved.Any(k => along + reach > k.A0 && along - reach < k.A1 && across + reach > k.U0 && across - reach < k.U1);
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
        double reach = _site.MainHalf + _site.Arm + Underground.OutfallReach;
        var near = pads.Where(p => Math.Abs(Mathx.WrapDelta(p.CenterX - _site.X, w)) < reach + p.ReachX && Math.Abs(Mathx.WrapDelta(p.CenterZ - _site.Z, h)) < reach + p.ReachZ).ToList();
        // Each column of ground looked at once, for the plan (which levels against all the ground round its runs) and the build.
        var heights = new Dictionary<(int, int), float>();
        _site.Ground = (x, z) =>
        {
            if (!heights.TryGetValue((x, z), out float g)) heights[(x, z)] = g = ground.SurfaceHeight(Mathx.WrapX(x + 0.5, w), Mathx.Wrap(z + 0.5, h));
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
        // The apron's out in front of the headwall, its blend ending there: the bank the headwall holds back keeps its cover over the pipe.
        const int Half = 6, Out = Half + PadApron + PadBlend + 1;
        foreach (UnderOutfall o in Scheme.Outfalls)
            Stamps.Add(Pad("Outfall", o.X + o.DirX * Out - Half, o.Z + o.DirZ * Out - Half, Half * 2 + 1, Half * 2 + 1, o.Y, w, h, StampSurface.Natural));
    }

    /// <summary>A pad's apron (level with it) and its blend into the ground round it, metres.</summary>
    const int PadApron = 1, PadBlend = 8;

    static TerrainStamp Pad(string name, int x, int z, int sx, int sz, int y, double w, double h, StampSurface surface)
    {
        int cx = WrapCell(x, w), cz = WrapCell(z, h);
        return new TerrainStamp(name, cx, cz, cx + sx, cz + sz, y, PadApron, PadBlend, w, h) { Surface = surface, Wear = 0.9f };
    }

    static int WrapCell(int v, double size) => (int)Math.Floor(Mathx.Wrap(v + 0.5, size));
    static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;
}

using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Terrain;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.World;
using PoiGenerator.Gen;
using N = System.Numerics;

namespace Slice.Places;

/// <summary>
/// The open ground inside a place, for a ship to put down on (the owner, 24 Dec: a place refuses a landing only for what stands in the way): which columns of it have anything
/// solid over the ground. First by its plan alone. That is all there is to ask of a typed place, whose parts keep inside their footprints but for what the abandoned dropped by their ways in; any other place is
/// littered as it is built (a crate, a barricade), so it is asked again of the map its build leaves (<see cref="AsBuilt"/>). One that play has changed is read as it stands instead
/// (<see cref="Read"/>). Worker-safe, once read.
/// </summary>
public sealed class Yard
{
    /// <summary>The place to build and ask, or null where there is no need: a typed place's plan is enough, and so is one read as it stands.</summary>
    public readonly PoiSite Builds;

    /// <summary>The reach of the hull it is looked at for, m.</summary>
    public readonly float Hull;

    readonly PlanetWorld _planet;
    readonly TypedPlace _typed;
    readonly TerrainStamp _pad;
    readonly HashSet<TerrainStamp> _stamps;
    readonly double _x0, _z0; // its corner from its pad's middle
    readonly int _wide, _deep;
    readonly int[] _over; // the columns with something over the ground, counted along each row

    Yard(PlanetWorld planet, PoiSite site, float hull, bool planned = true)
    {
        (_planet, Hull) = (planet, hull);
        _typed = site.Whole;
        List<PoiSite> parts = _typed?.Parts ?? new() { site };
        _pad = _typed?.Stamp ?? site.Stamp;
        _stamps = new(parts.SelectMany(p => p.Stamps).Append(_pad));
        (_x0, _z0, _wide, _deep) = (_pad.MinX - _pad.CenterX, _pad.MinZ - _pad.CenterZ, _pad.MaxX - _pad.MinX, _pad.MaxZ - _pad.MinZ);
        _over = new int[(_wide + 1) * _deep];
        if (!planned) return;
        var over = new bool[_wide * _deep];
        if (_typed != null)
            foreach (PoiSite p in parts)
            {
                var (x, z) = At(p.Footprint.Min.X, p.Footprint.Min.Z);
                for (int j = 0; j <= p.Footprint.Max.Z - p.Footprint.Min.Z; j++)
                    for (int i = 0; i <= p.Footprint.Max.X - p.Footprint.Min.X; i++) Mark(over, x + i, z + j);
                if (p.State != PoiState.Abandoned || p.WayIn is not { } way) continue;
                (x, z) = At(way.X, way.Z);
                const int far = StateTransforms.LitterReach;
                for (int j = -far; j <= far; j++)
                    for (int i = -far; i <= far; i++)
                        if (StateTransforms.Litters(i, j)) Mark(over, x + i, z + j);
            }
        else
        {
            Builds = site;
            Stood(over, new StoodOver(site.Layout.Blocks, site.Layout));
        }
        Count(over);
    }

    /// <summary>A place's own ground by its plan, or null for one a ship this wide can't fit in, or that isn't laid out on it. <paramref name="planned"/> false: still to be read as it stands.</summary>
    public static Yard Of(PlanetWorld planet, PoiSite site, float r, bool planned = true)
    {
        TerrainStamp pad = site.Whole?.Stamp ?? site.Stamp;
        if (!site.Generated || pad == null || site.Whole == null && site.Layout == null) return null;
        return Math.Min(pad.MaxX - pad.MinX, pad.MaxZ - pad.MinZ) < 2f * r ? null : new Yard(planet, site, r, planned);
    }

    /// <summary>The other places whose middle is within reach of a place's, the nearest first.</summary>
    public static List<PoiSite> Round(PlanetWorld planet, PoiSite site, float reach)
    {
        double Away(PoiSite p) => Math.Sqrt(Math.Pow(Mathx.WrapDelta(p.Center.X - site.Center.X, planet.Width), 2) + Math.Pow(Mathx.WrapDelta(p.Center.Z - site.Center.Z, planet.Height), 2));
        return planet.Pois.Where(p => p != site && p.Stamp != null && (p.Whole == null || p.Whole != site.Whole && p.Whole.Parts[0] == p) && Away(p) < reach).OrderBy(Away).Take(Others).ToList();
    }

    /// <summary>The other places near its own a search looks over the plans of, at most.</summary>
    const int Others = 24;

    public bool Has(TerrainStamp stamp) => _stamps.Contains(stamp);

    /// <summary>Whether nothing of the place is over the ground within the hull's reach of a point (canonical).</summary>
    public bool Open(double x, double z)
    {
        float r = Hull;
        var (cx, cz) = At(x, z);
        for (int j = Math.Max(0, cz - (int)r - 1); j <= Math.Min(_deep - 1, cz + (int)r + 1); j++)
        {
            float half = MathF.Sqrt(MathF.Max(0f, (r + 1f) * (r + 1f) - (j - cz) * (j - cz)));
            int from = Math.Clamp(cx - (int)half, 0, _wide), to = Math.Clamp(cx + (int)half + 1, 0, _wide), row = j * (_wide + 1);
            if (_over[row + to] > _over[row + from]) return false;
        }
        return true;
    }

    /// <summary>Whether something of the place is over one column of its ground (canonical); null for a column off its ground.</summary>
    internal bool? Taken(double x, double z)
    {
        var (cx, cz) = At(x, z);
        if (cx < 0 || cz < 0 || cx >= _wide || cz >= _deep) return null;
        return _over[cz * (_wide + 1) + cx + 1] > _over[cz * (_wide + 1) + cx];
    }

    /// <summary>
    /// Points of its ground with a hull's reach of it all round, in the frame of one near it, the best first: a landing pad's middle, then its apron and its other laid ground,
    /// then any, each nearest its middle first.
    /// </summary>
    public IEnumerable<N.Vector3> Spots(N.Vector3 near)
    {
        float r = Hull;
        List<GroundPatch> laid = _typed?.Grounds(0f).ToList() ?? new();
        var spots = laid.Where(g => g.Pattern == GroundPattern.Pad).Select(g => (g.X, g.Z, Rank: 0)).ToList();
        for (double x = r; x <= _wide - r; x += Every)
            for (double z = r; z <= _deep - r; z += Every)
            {
                double wx = _pad.CenterX + _x0 + x, wz = _pad.CenterZ + _z0 + z;
                bool On(GroundPatch g)
                {
                    double dx = wx - g.X, dz = wz - g.Z;
                    return Math.Abs(dx * g.UX + dz * g.UZ) < g.HalfU && Math.Abs(dz * g.UX - dx * g.UZ) < g.HalfV;
                }
                spots.Add((wx, wz, laid.Any(g => g.Pattern is GroundPattern.Slabs or GroundPattern.Plain && On(g)) ? 1 : laid.Any(On) ? 2 : 3));
            }
        return spots.OrderBy(s => s.Rank).ThenBy(s => Math.Pow(s.X - _pad.CenterX, 2) + Math.Pow(s.Z - _pad.CenterZ, 2))
            .Select(s => new N.Vector3(near.X + (float)Mathx.WrapDelta(s.X - near.X, _planet.Width), 0f, near.Z + (float)Mathx.WrapDelta(s.Z - near.Z, _planet.Height)));
    }

    /// <summary>How far apart its spots are looked at, m.</summary>
    const double Every = 6;

    /// <summary>
    /// The same as it is built, whatever it is littered with: the map kept from its build (<see cref="PoiSite.Over"/>), or built here if nobody has yet, and only once however many want it at a time.
    /// </summary>
    public void AsBuilt()
    {
        if (Builds.Over == null) Builds.Build();
        var over = new bool[_wide * _deep];
        Stood(over, Builds.Over);
        Count(over);
    }

    /// <summary>Its rows, a metre each; and one of them read from a place's blocks as they stand, on the tick they are changed on.</summary>
    public int Rows => _deep;

    public void Read(PoiSite site, BlockGrid blocks, int row)
    {
        var (x, z) = At(site.Origin.X, site.Origin.Z);
        for (int i = 0, n = 0; i < _wide; i++)
        {
            for (int y = Math.Max(0, blocks.Min.Y); y <= blocks.Max.Y; y++)
                if (BlockInfo.Collides(blocks.Get(new Int3(i - x, y, row - z)).Type)) { n++; break; }
            _over[row * (_wide + 1) + i + 1] = n;
        }
    }

    void Stood(bool[] over, StoodOver it)
    {
        var (x, z) = At(Builds.Origin.X, Builds.Origin.Z);
        for (int j = 0; j < _deep; j++)
            for (int i = 0; i < _wide; i++) over[j * _wide + i] = it.At(i - x, j - z);
    }

    /// <summary>A column's place in its ground from its corner, the short way round the world.</summary>
    (int X, int Z) At(double x, double z) => ((int)Math.Floor(Mathx.WrapDelta(x - _pad.CenterX, _planet.Width) - _x0), (int)Math.Floor(Mathx.WrapDelta(z - _pad.CenterZ, _planet.Height) - _z0));

    void Mark(bool[] over, int x, int z)
    {
        if (x >= 0 && z >= 0 && x < _wide && z < _deep) over[z * _wide + x] = true;
    }

    void Count(bool[] over)
    {
        for (int j = 0; j < _deep; j++)
            for (int i = 0, n = 0; i < _wide; i++) _over[j * (_wide + 1) + i + 1] = n += over[j * _wide + i] ? 1 : 0;
    }
}

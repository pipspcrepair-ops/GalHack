using System;

namespace Planets.Gen;

/// <summary>
/// The ground of a world's wetlands, cut under their one water level (<see cref="WorldMap.WaterTable"/>; owner's photos, 17 Dec,
/// reference-photos/wetlands): pools and wider sheets, channels that wind by their own shape (never along the map's traced flow), low
/// ground between them, and a clear edge where the dry land starts. How much of it is water comes from its facts: cold ground fills in
/// with peat, for what dies there rots slowly, so it is mostly growth with deep-sided pools let into it (a bog); warm ground stays mostly
/// shallow open water (a swamp, a marsh). A hollow too deep to have filled keeps its open middle, a lake, and a dead world's, which
/// nothing fills, is open from side to side.
/// </summary>
public sealed class WetGround
{
    /// <summary>How far its edge wanders off the map's cells, in cells: under half of one, so a point's own cell and those round it decide it.</summary>
    const double Wander = 0.35;

    /// <summary>How far in water can stand, and how far in the ground is all the wetland's (of <see cref="Within"/>'s 0 to 1).</summary>
    public const float Edge = 0.4f;
    const float Inside = 0.6f;

    /// <summary>Round its edge the land stands at least this far over its water, so no water hangs over a dip outside, m.</summary>
    const float Lip = 0.25f;

    /// <summary>Ground this far over its water is all wetland, and ground this far over it a dry rise standing in it, m.</summary>
    const float Low = 1.5f, Rise = 3f;

    /// <summary>Where a year's mean leaves ground as cold, and as warm, as makes a difference to what rots, °C.</summary>
    const float Cold = 2f, Warm = 16f;

    /// <summary>The share of its ground under water where cold, where warm, and where nothing lives to fill it.</summary>
    const float ColdShare = 0.22f, WarmShare = 0.6f, DeadShare = 0.5f;

    /// <summary>The pools' noise under which a share of it lies, near enough to a straight line between a tenth and nine tenths: its spread.</summary>
    const float Spread = 0.74f;

    readonly WorldMap _map;
    readonly Torus _torus;
    readonly bool[] _near;   // a cell with a wetland in it or beside it: none reaches further
    readonly Fractal _edge, _pools, _peat, _sheets, _channels, _bends, _lumps;

    public WetGround(WorldMap map)
    {
        _map = map;
        _torus = map.Model.Torus;
        Fractal Of(int salt, double wave, int octaves) => new(Hash.Of(map.Spec.Seed, 0x776574, salt), wave, octaves);
        (_edge, _pools, _peat, _sheets, _channels, _bends, _lumps) = (Of(0, 70, 2), Of(1, 64, 3), Of(5, 34, 2), Of(2, 600, 1), Of(3, 260, 1), Of(6, 95, 2), Of(4, 9, 2));
        _near = new bool[map.Count];
        for (int k = 0; k < map.Count; k++)
        {
            if (!map.Has(k, CellFlags.Wetland)) continue;
            for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
                _near[map.Index(k % map.Width + di, k / map.Width + dj)] = true;
        }
    }

    public bool Near(int cell) => _near[cell];

    /// <summary>How much cold ground there has filled in and stands as growth, 1, against warm open water, 0: from its year's mean, °C.</summary>
    public static float Peaty(float temperature) => Mathx.Smooth(Warm, Cold, temperature);

    /// <summary>How far in a wetland a point lies (canonical metres), 0 outside to 1 well inside, and its water's surface there, m in the world's frame.</summary>
    public float Within(double x, double y, out float surface)
    {
        surface = 0f;
        if (!_near[_map.CellAt(x, y)]) return 0f;
        P4 p = _torus.At(x, y);
        double gx = x / _map.CellSize - 0.5 + Math.Clamp(_edge.Fbm(p, 4), -1f, 1f) * Wander, gy = y / _map.CellSize - 0.5 + Math.Clamp(_edge.Fbm(p.Swap, 4), -1f, 1f) * Wander;
        int i0 = (int)Math.Floor(gx), j0 = (int)Math.Floor(gy);
        float tx = (float)(gx - i0), ty = (float)(gy - j0), sum = 0f, level = 0f;
        for (int c = 0; c < 4; c++)
        {
            int k = _map.Index(i0 + (c & 1), j0 + (c >> 1));
            if (!_map.Has(k, CellFlags.Wetland)) continue;
            float w = ((c & 1) == 0 ? 1f - tx : tx) * ((c >> 1) == 0 ? 1f - ty : ty);
            sum += w;
            level += w * _map.WaterTable[k];
        }
        if (sum <= 0f) return 0f;
        surface = level / sum;
        return sum;
    }

    /// <summary>
    /// The land's own height <paramref name="e"/> made its wetland's, where <paramref name="within"/> is over 0 (both heights and the
    /// water's surface in one frame), and how much of it is wetland ground, 0 where the land's own or a rise out of it. No lip where <paramref name="open"/> to the sea.
    /// </summary>
    public float Shape(double x, double y, double spacing, float e, float surface, float within, float open, out float wet)
    {
        float land = e < surface + Lip ? Mathx.Lerp(e, surface + Lip, Mathx.Smooth(0.1f, Edge - 0.05f, within) * (1f - open)) : e;
        wet = Mathx.Smooth(Edge, Inside, within) * Mathx.Smooth(Rise, Low, e - surface);
        return wet <= 0f ? land : Mathx.Lerp(land, surface + Floor(x, y, spacing, surface - e), wet);
    }

    /// <summary>Its ground over its water's surface, m (a pool's or a channel's bed under 0), where the land's own lies <paramref name="under"/> it.</summary>
    float Floor(double x, double y, double spacing, float under)
    {
        P4 p = _torus.At(x, y);
        float warm = 1f - Peaty(_map.Sample(_map.Temperature, x, y));
        bool dead = _map.Spec.Life == Life.None;
        float sheet = _sheets.Fbm(p, spacing);
        float share = (dead ? DeadShare : Mathx.Lerp(ColdShare, WarmShare, warm)) + 0.35f * sheet + 0.4f * (_map.Sample(_map.Wetness, x, y) - 0.7f);
        // Wide pools where warm, many small ones where cold (each noise by its part, kept to one spread).
        float pools = Mathx.Lerp(_peat.Fbm(p, spacing), _pools.Fbm(p, spacing), warm) / MathF.Sqrt(warm * warm + (1f - warm) * (1f - warm));
        float over = pools - Spread * (Math.Clamp(share, 0.08f, 0.85f) - 0.5f);
        // Peat holds a steep side; warm mud runs out shallow. What stands out stands low, so its mud shows, but for the drier parts'
        // higher islands; the water is wading depth.
        float steep = Mathx.Lerp(9f, 3.5f, warm), most = over > 0f ? Mathx.Lerp(0.3f, 0.4f, warm) + 0.5f * Mathx.Smooth(0.15f, 0.55f, -sheet) : 1f;
        float h = MathF.CopySign(most * (1f - MathF.Exp(-Math.Abs(over) * steep / most)), over);
        // Wide and waist-deep or more where warm; where cold, thin ones that the pools string together.
        float channel = spacing < 28 ? Channel(x, y, Mathx.Lerp(1.2f, 4f, warm) * (1f + 0.5f * sheet)) * Mathx.Smooth(28f, 12f, (float)spacing) : 0f;
        h = Mathx.Lerp(h, Math.Min(h, -Mathx.Lerp(1.2f, 2.2f, warm)), channel);
        h += 0.28f * _lumps.Fbm(p, spacing);
        return h - Math.Max(0f, under - Fill(dead, warm));
    }

    /// <summary>
    /// How much of a channel's bed a point is, 1 in its middle, one <paramref name="half"/> m to its side: where a broad noise crosses
    /// zero, its ground pulled about so the line winds like a creek. Where the noise lies level two such lines meet in a cross, which
    /// no water cuts, so there they run out (owner, 18 Dec: "unnatural looking intersections").
    /// </summary>
    float Channel(double x, double y, float half)
    {
        const double Step = 2;
        float at = Line(x, y);
        if (Math.Abs(at) > 0.3f) return 0f;
        float dx = (Line(x + Step, y) - at) / (float)Step, dy = (Line(x, y + Step) - at) / (float)Step, steep = MathF.Sqrt(dx * dx + dy * dy);
        half *= Mathx.Smooth(Level * 0.5f, Level * 1.5f, steep);
        return half < 0.3f ? 0f : Mathx.Smooth(half * 1.6f, half * 0.4f, Math.Abs(at) / steep);
    }

    float Line(double x, double y)
    {
        P4 p = _torus.At(x, y);
        return _channels.Fbm(_torus.At(x + Bend * _bends.Fbm(p, 4), y + Bend * _bends.Fbm(p.Swap, 4)), 4);
    }

    /// <summary>How far a channel's line is pulled aside, m; and how little its noise rises a metre where two would cross.</summary>
    const double Bend = 24;
    const float Level = 0.006f;

    /// <summary>How deep a hollow its ground has filled in, m: none where nothing lives, and deepest where cold.</summary>
    static float Fill(bool dead, float warm) => dead ? 0f : Mathx.Lerp(6f, 3f, warm);

    /// <summary>The height of a wetland cell's ground as the map has it, m: its water's level, or the bed of a hollow too deep to have filled.</summary>
    public static float Ground(WorldMap map, int k, float elevation) =>
        map.WaterTable[k] - Math.Max(0f, map.WaterTable[k] - elevation - Fill(map.Spec.Life == Life.None, 1f - Peaty(map.Temperature[k])));
}

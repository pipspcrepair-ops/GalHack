using System;
using System.Collections.Generic;

namespace Planets.Gen;

/// <summary>
/// One fine terrain sample: ground height and the level of the water on the land by it, a river's or a wetland's (its surface stands
/// <see cref="SurfaceSampler.RiverDrop"/> under that), and whether the point is in that water. Bank is the height the ground must keep
/// here for the river beside it to stay in its bed, stamps or no stamps. Boggy: a wetland's ground, in its pools or between them.
/// </summary>
public readonly record struct GroundSample(float Height, float Level, bool InWater, float Bank = float.NegativeInfinity, bool Boggy = false);

/// <summary>
/// Fine-detail terrain for the area around the player, sampled on demand at 1-2 m. It evaluates
/// the same TerrainModel as the world map at a finer spacing (so the extra octaves appear), cuts its
/// wetlands' pools and channels, then river channels along the map's smoothed river polylines. Thread-safe: chunk builders
/// call it from worker threads.
/// </summary>
public sealed class SurfaceSampler
{
    public readonly WorldMap Map;
    readonly TerrainModel _model;
    readonly WetGround _wet;

    /// <summary>Its sea's level in the world's frame (its record's): the model and the rivers work round the waterline; every sample stands there.</summary>
    readonly float _sea;
    readonly double _width;

    // River segments bucketed on a grid so each sample only checks the few nearby.
    const double Bucket = 128;      // bucket size; adjusted to divide the map exactly both ways
    const float Reach = 70f;  // metres beyond a channel edge that a river still shapes the land
    const float BankRise = 0.3f, BankFlat = 3f, BankFall = 0.25f;   // a bank's lip over the water, how far it runs flat, and its fall beyond (1 in 4)

    /// <summary>
    /// A river's water stands this far below its level, on the channel's sloping side under the bank's lip.
    /// The lowest a river's level goes, so where it reaches the sea its water is at the sea's level.
    /// </summary>
    public const float RiverDrop = 0.15f;

    /// <summary>How far past its channel's edge a river at this level holds the ground up to sea level (its levee).</summary>
    public static float BankReach(float level) => BankFlat + Math.Max(0f, level + BankRise) / BankFall;
    readonly int _bx, _by;
    readonly double _bucketW, _bucketH, _height;
    readonly List<int>[] _buckets;
    readonly bool[] _near;   // a bucket with a river in it or beside it: a bank can reach no further
    readonly List<(float ax, float ay, float bx, float by, float la, float lb, float wa, float wb)> _segments = new();

    public SurfaceSampler(WorldMap map)
    {
        Map = map;
        _model = map.Model;
        _wet = new WetGround(map);
        _sea = map.Spec.Sea.Level;
        _width = map.WidthMeters;
        _height = map.HeightMeters;
        _bx = Math.Max(1, (int)Math.Round(_width / Bucket));
        _bucketW = _width / _bx;
        _by = Math.Max(1, (int)Math.Round(_height / Bucket));
        _bucketH = _height / _by;
        _buckets = new List<int>[_bx * _by];
        float[][] levels = RiverFit.Levels(map, _model);
        for (int n = 0; n < map.Rivers.Count; n++)
        {
            River r = map.Rivers[n];
            for (int k = 0; k + 1 < r.Count; k++)
                AddSegment(r.X[k], r.Y[k], r.X[k + 1], r.Y[k + 1], levels[n][k], levels[n][k + 1], r.Width[k], r.Width[k + 1]);
        }
        _near = new bool[_buckets.Length];
        for (int b = 0; b < _buckets.Length; b++)
        {
            if (_buckets[b] == null) continue;
            for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
                _near[(b / _bx + dj + _by) % _by * _bx + (b % _bx + di + _bx) % _bx] = true;
        }
    }

    /// <summary>A bank runs this many of its river's widths out from the water each side, between these, m; a lake's runs a fixed way.</summary>
    const float BankWidths = 1.5f, BankLeast = 6f, BankMost = 60f, LakeBank = 20f;

    /// <summary>
    /// Ground this far over its river is past its bank, m: what grows by water grows where its roots reach it (owner's diagrams, 17 Dec,
    /// reference-photos/riparian), so a low side has a wide bank and a bluff next to none.
    /// </summary>
    const float BankHigh = 3.5f;

    /// <summary>How far a river's bank runs out from its drawn edge over low ground, m: with the river, and the same on every world size.</summary>
    public static float BankWidth(float river) => Math.Clamp(river * BankWidths, BankLeast, BankMost);

    /// <summary>Whether a bank could be at a point at all (canonical metres), before the dearer <see cref="Bank"/>.</summary>
    public bool NearBank(double x, double y)
    {
        int i = Math.Clamp((int)(x / _bucketW), 0, _bx - 1), j = Math.Clamp((int)(y / _bucketH), 0, _by - 1);
        return _near[j * _bx + i] || LakeBy(x, y);
    }

    bool LakeBy(double x, double y)
    {
        int i = (int)(x / Map.CellSize), j = (int)(y / Map.CellSize), k = Map.Index(i, j);
        return Map.Has(k, CellFlags.Lake) || (Map.Has(k, CellFlags.Riparian)
            && (Map.Has(Map.Index(i + 1, j), CellFlags.Lake) || Map.Has(Map.Index(i - 1, j), CellFlags.Lake)
                || Map.Has(Map.Index(i, j + 1), CellFlags.Lake) || Map.Has(Map.Index(i, j - 1), CellFlags.Lake)));
    }

    /// <summary>
    /// How much a point is a river's or lake's bank, 1 from the water out, falling to 0 round its edge, a half at its width (canonical
    /// metres): by its metres from the water as drawn, so a bank bends with its river, and by its height over it (the map's).
    /// </summary>
    public float Bank(double x, double y)
    {
        if (!NearBank(x, y)) return 0f;
        float bank = 0f;
        if (LakeBy(x, y))
        {
            float over = -Map.Sample(Map.SeaDepth, x, y);
            float slope = Math.Max(0.02f, Map.Slope[Map.Index((int)(x / Map.CellSize), (int)(y / Map.CellSize))]);
            bank = Mathx.Smooth(LakeBank * 1.15f, LakeBank * 0.85f, over / slope);
        }
        _model.Meander(x, y, out double mx, out double my);
        if (NearestRiver(Mathx.WrapX(x + mx, _width), Mathx.Wrap(y + my, _height), out float d, out float level, out float width, out _))
        {
            float reach = BankWidth(width), over = Map.Sample(Map.Elevation, x, y) - _sea - level;
            bank = Math.Max(bank, Mathx.Smooth(reach * 1.15f, reach * 0.85f, d - width * 0.5f) * Mathx.Smooth(BankHigh * 1.3f, BankHigh * 0.7f, over));
        }
        return bank;
    }

    /// <summary>How much a point (canonical metres) is wetland ground, 0 outside to 1: the same edge its water stops at. And that water's surface.</summary>
    public float Wetland(double x, double y, out float surface)
    {
        float within = _wet.Within(x, y, out surface);
        if (within <= 0f) return 0f;
        _model.Meander(x, y, out double mx, out double my);
        if (NearestRiver(Mathx.WrapX(x + mx, _width), Mathx.Wrap(y + my, _height), out float d, out float level, out float width, out _))
        {
            surface -= _sea;
            Beside(d, width * 0.5f, level, ref within, ref surface);
            surface += _sea;
        }
        return Mathx.Smooth(WetGround.Edge - 0.05f, WetGround.Edge + 0.05f, within);
    }

    /// <summary>
    /// A wetland beside a river (<paramref name="d"/> from its line): its water comes to the river's own level, so its channels run out into it
    /// with no levee between; where the two stand too far apart the river runs in its bed through dry ground.
    /// </summary>
    static void Beside(float d, float half, float level, ref float within, ref float table)
    {
        float beside = Mathx.Smooth(half + Reach, half, d);
        if (beside <= 0f) return;
        within *= Mathx.Lerp(1f, Mathx.Smooth(2.5f, 1.2f, Math.Abs(table - (level - RiverDrop))), beside);
        table = Mathx.Lerp(table, level - RiverDrop, beside);
    }

    /// <summary>
    /// How still and stained the water at a point is (canonical metres), 1 a wetland's, 0 a river's own. A pool is its wetland's wherever it
    /// lies; a river takes a wetland's colour on over some 80 m as it runs in, and loses it as slowly.
    /// </summary>
    public float Still(double x, double y)
    {
        float own = Wetland(x, y, out _);
        _model.Meander(x, y, out double mx, out double my);
        if (!NearestRiver(Mathx.WrapX(x + mx, _width), Mathx.Wrap(y + my, _height), out float d, out _, out float width, out _)) return own;
        float river = Mathx.Smooth(width * 0.5f + 12f, width * 0.5f, d), round = own;
        if (river <= 0f) return own;
        for (int i = 0; i < 12; i++)
        {
            (double sin, double cos) = Math.SinCos(i * Math.Tau / 6 + (i < 6 ? 0 : 0.52));
            double away = i < 6 ? 20 : 42;
            round += Wetland(Mathx.WrapX(x + cos * away, _width), Mathx.Wrap(y + sin * away, _height), out _);
        }
        return Mathx.Lerp(own, round / 13f, river);
    }

    /// <summary>Whether any of a box of ground (canonical metres, x over the seam allowed) is wetland, however small: asked by what must stand dry, whose own samples a pool lies between.</summary>
    public bool AnyWetland(double x0, double y0, double x1, double y1)
    {
        double cell = Map.CellSize, step = cell / 4;
        for (double j = Math.Floor(y0 / cell) * cell; j <= y1; j += cell)
        for (double i = Math.Floor(x0 / cell) * cell; i <= x1; i += cell)
        {
            if (!_wet.Near(Map.CellAt(Mathx.WrapX(i + cell / 2, _width), Mathx.Wrap(j + cell / 2, _height)))) continue;
            for (double y = Math.Max(y0, j); y <= Math.Min(y1, j + cell); y += step)
            for (double x = Math.Max(x0, i); x <= Math.Min(x1, i + cell); x += step)
                if (Wetland(Mathx.WrapX(x, _width), Mathx.Wrap(y, _height), out _) > 0f) return true;
        }
        return false;
    }

    /// <summary>Whether a wetland could reach into a cell at all.</summary>
    public bool NearWetland(int cell) => _wet.Near(cell);

    /// <summary>The biome on the ground at a point (canonical metres) whose borders have wandered to <paramref name="cell"/>: the wetland's in one, the bank's by the water, else the land's.</summary>
    public Biome BiomeAt(double x, double y, int cell) =>
        Map.Has(cell, CellFlags.Water) ? (Biome)Map.Biome[cell]
            : Wetland(x, y, out _) > 0.5f ? BiomeRules.WetlandOf(Map, cell)
            : Bank(x, y) > 0.5f && BiomeRules.BankOf(Map, cell) is Biome bank ? bank : (Biome)Map.Land[cell];

    public double Width => _width;
    public double Height => Map.HeightMeters;

    /// <summary>Ground and water at a point in metres. x and y may be outside the map: both wrap.</summary>
    public GroundSample Sample(double x, double y, double spacing)
    {
        x = Mathx.WrapX(x, _width);
        y = Mathx.Wrap(y, _height);
        float e = _model.Elevation(x, y, spacing, out float meander);
        _model.Meander(x, y, meander, out double mx, out double my);
        bool river = NearestRiver(Mathx.WrapX(x + mx, _width), Mathx.Wrap(y + my, _height), out float d, out float level, out float width, out float hold);
        float half = width * 0.5f;

        // A wetland's ground, cut under its water.
        float within = _wet.Within(x, y, out float table), wet = 0f;
        if (within > 0f)
        {
            table -= _sea;
            if (river) Beside(d, half, level, ref within, ref table);
            e = _wet.Shape(x, y, spacing, e, table, within, Drawn(x, y, e), out wet);
        }
        bool pool = wet > 0f && e < table;
        if (!river) return new GroundSample(e + _sea, (within > 0f ? table + RiverDrop : 0f) + _sea, pool, Boggy: wet > 0.5f);

        // A rounded channel below the river surface, then banks that rise away from it.
        float depth = 0.8f + width * 0.09f;
        float target;
        if (d < half) target = level - depth * (1f - d * d / (half * half));
        else
        {
            // Where a river cuts through high ground the banks become gorge walls; a jagged
            // term keeps them from running as straight and even as the river's polyline.
            float out_ = d - half;
            out_ = Math.Max(0f, out_ + _model.Jag(x, y, spacing) * Math.Min(out_, 24f) * 0.7f);
            // Where rivers meander (plains, wetlands, deltas) their banks are low and gentle;
            // where they cut through high ground the banks become gorge walls.
            target = level + 0.35f + (0.18f * out_ + 0.03f * out_ * out_) / Math.Clamp(meander, 1f, 2.6f);
        }
        float keep = Mathx.Smooth(half + Reach, half + Reach * 0.75f, d);
        float h = Mathx.Lerp(e, Math.Min(e, target), keep);
        // Water stays in its bed: past the channel the ground never stands lower than the water beside
        // it (any river's: where two meet at different levels, the higher's), a low levee where the land
        // dips, running down to meet the land at a walkable slope. Not out in the sea (land under its
        // level where the sea is drawn): a river that comes near it is at its level by then (RiverFit),
        // and a levee there stood in the sea as a ring round the mouth.
        float bank = float.NegativeInfinity;
        if (d >= half)
        {
            // Nor in a wetland, whose water stands at the river's own level there.
            bank = hold - Math.Max(Drawn(x, y, e), wet) * Reach;
            h = Math.Max(h, bank);
        }
        bool channel = d < half + 1.5f;
        return new GroundSample(h + _sea, (channel || within <= 0f ? level : table + RiverDrop) + _sea, channel || wet > 0f && h < table, bank + _sea, wet > 0.5f);
    }

    /// <summary>How much land at height <paramref name="e"/> lies out where the sea is drawn over it, 0 to 1.</summary>
    float Drawn(double x, double y, float e) =>
        e >= 0.5f ? 0f : Mathx.Smooth(WorldMap.SeaFrom, WorldMap.SeaFrom + 0.5f, Map.Sample(Map.SeaDepth, x, y)) * Mathx.Smooth(0.5f, 0f, e);

    public float HeightAt(double x, double y, double spacing = 2) => Sample(x, y, spacing).Height;

    /// <summary>The landforms at a point (both axes wrap), strongest first: cheap, and the same on every machine.</summary>
    public LandformBlend LandformsAt(double x, double y) => Map.LandformsAt(x, y);

    /// <param name="hold">the highest any river's levee stands over the point, of those it lies outside the channel of</param>
    bool NearestRiver(double x, double y, out float distance, out float level, out float width, out float hold)
    {
        distance = float.MaxValue;
        level = width = 0f;
        hold = float.NegativeInfinity;
        int bi = Math.Clamp((int)(x / _bucketW), 0, _bx - 1), bj = Math.Clamp((int)(y / _bucketH), 0, _by - 1);
        List<int> list = _buckets[bj * _bx + bi];
        if (list == null) return false;

        float best = float.MaxValue;
        foreach (int s in list)
        {
            var g = _segments[s];
            // Bring the query point next to the segment, whichever side of either seam it lies on.
            float px = (float)(g.ax + Mathx.WrapDelta(x - g.ax, _width)), py = (float)(g.ay + Mathx.WrapDelta(y - g.ay, _height));
            float vx = g.bx - g.ax, vy = g.by - g.ay;
            float len2 = vx * vx + vy * vy;
            float t = len2 > 0f ? Math.Clamp(((px - g.ax) * vx + (py - g.ay) * vy) / len2, 0f, 1f) : 0f;
            float dx = px - (g.ax + vx * t), dy = py - (g.ay + vy * t);
            float w = Mathx.Lerp(g.wa, g.wb, t);
            // Rank by distance to the channel edge so a big river wins over a nearby trickle.
            float d = MathF.Sqrt(dx * dx + dy * dy);
            float edge = d - w * 0.5f;
            float at = Mathx.Lerp(g.la, g.lb, t);
            if (edge >= 0f) hold = Math.Max(hold, at + BankRise - Math.Max(0f, edge - BankFlat) * BankFall);
            if (edge < best)
            {
                best = edge;
                distance = d;
                width = w;
                level = at;
            }
        }
        return best < Reach;
    }

    void AddSegment(float ax, float ay, float bx, float by, float la, float lb, float wa, float wb)
    {
        int id = _segments.Count;
        _segments.Add((ax, ay, bx, by, la, lb, wa, wb));
        float pad = Reach + Math.Max(wa, wb);
        int i0 = (int)Math.Floor((Math.Min(ax, bx) - pad) / _bucketW), i1 = (int)Math.Floor((Math.Max(ax, bx) + pad) / _bucketW);
        int j0 = (int)Math.Floor((Math.Min(ay, by) - pad) / _bucketH), j1 = (int)Math.Floor((Math.Max(ay, by) + pad) / _bucketH);
        for (int j = j0; j <= j1; j++)
        for (int i = i0; i <= i1; i++)
        {
            int wi = (i % _bx + _bx) % _bx, wj = (j % _by + _by) % _by;
            ref List<int> list = ref _buckets[wj * _bx + wi];
            list ??= new List<int>();
            if (list.Count == 0 || list[^1] != id) list.Add(id);
        }
    }
}

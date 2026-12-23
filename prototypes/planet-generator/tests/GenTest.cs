using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using Planets.Look;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Planets;

/// <summary>
/// Headless tests of the planet generator. Run with:
///   godot --headless --path prototypes/planet-generator res://tests/GenTest.tscn
/// Exits 0 if every check passes, 1 if any fails. Takes about half a minute.
/// </summary>
public partial class GenTest : Node
{
    // The landform checks live in GenTest.Landforms.cs.

    public override void _Ready()
    {
        var total = Stopwatch.StartNew();
        // -- --only=Relief,WorldsByFacts runs just the named checks (handy while tuning).
        var only = new HashSet<string>();
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--only=")) only.UnionWith(arg["--only=".Length..].Split(','));
        void Run(string name, Action check) { if (only.Count == 0 || only.Contains(name)) check(); }
        // Tuning aids, only when asked for by name.
        if (only.Contains("Survey")) Survey();
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--world=")) DebugWorld(arg["--world=".Length..]);
            else if (arg.StartsWith("--list=")) ListWorlds(arg["--list=".Length..]);
        Run("Determinism", Determinism);
        Run("NaturalCraters", NaturalCraters);
        Run("SeamlessWrap", SeamlessWrap);
        Run("Poles", Poles);
        Run("LandFraction", LandFraction);
        Run("Rivers", Rivers);
        Run("RiversAcrossSeams", RiversAcrossSeams);
        Run("StarterMaterials", StarterMaterials);
        Run("Relief", ReliefCheck);
        Run("Performance", Performance);
        Run("WorldsByFacts", WorldsByFacts);
        Run("LandformDeterminism", LandformDeterminism);
        Run("LandformSeams", LandformSeams);
        Run("LandformVariety", LandformVariety);
        Run("LandformPlacement", LandformPlacement);
        Run("LandformCharacter", LandformCharacter);
        Run("FlatLand", FlatLand);
        Run("Globe", GlobeChecks);
        Run("EveryOreOnEveryPlanet", EveryOreOnEveryPlanet);
        Run("IceRule", IceRule);
        Run("SizeClasses", SizeClasses);
        Run("SizedWorlds", SizedWorlds);
        Run("TerrainCeiling", TerrainCeiling);
        Run("BarrenWorlds", BarrenWorlds);
        GD.Print($"total test time {total.Elapsed.TotalSeconds:F1} s");
        GD.Print(Checks.Failures == 0 ? "ALL PASSED" : $"{Checks.Failures} CHECK(S) FAILED");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    static IEnumerable<(Archetype a, int v)> Variants()
    {
        for (int a = 0; a < 5; a++)
        for (int v = 0; v < PlanetSpec.VariantCount; v++)
            yield return ((Archetype)a, v);
    }

    // ---- Checks -------------------------------------------------------------------------

    void Determinism()
    {
        var spec = PlanetSpec.Roll(4242, Archetype.Arid, 1, 8) with { Modifiers = Modifier.Cratered | Modifier.Mesas };
        ulong first = PlanetGenerator.Generate(spec).ComputeHash();
        ulong second = PlanetGenerator.Generate(spec).ComputeHash();
        ulong other = PlanetGenerator.Generate(spec with { Seed = 4243 }).ComputeHash();
        Check(first == second, $"determinism: same spec, same map hash ({first:X16})");
        Check(first != other, "determinism: a different seed gives a different map");

        var sampler = new SurfaceSampler(PlanetGenerator.Generate(spec));
        var again = new SurfaceSampler(PlanetGenerator.Generate(spec));
        bool same = true;
        for (int k = 0; k < 500; k++)
        {
            double x = k * 15.7, y = 300 + k * 6.1;
            same &= sampler.HeightAt(x, y, 1) == again.HeightAt(x, y, 1);
        }
        Check(same, "determinism: fine terrain identical at 500 points");
    }

    /// <summary>
    /// Natural impact craters only on the bodies that keep them (barren, airless rock: cratered arid, ice
    /// and lava worlds): a living world's rolls never carry them, nor its terrain when asked for them.
    /// Each small body's air is rolled as its system rolls it (<see cref="PlanetSpec.RollsAirless"/>). Fresh seeds every run.
    /// </summary>
    void NaturalCraters()
    {
        var rng = Rolls.Of(nameof(NaturalCraters));
        int rolled = 0, wrong = 0, kept = 0, airless = 0;
        foreach (var (a, v) in Variants())
            for (int i = 0; i < 300; i++)
            {
                ulong seed = (ulong)rng.NextInt64(1, long.MaxValue);
                var spec = PlanetSpec.Roll(seed, a, v, 8, PlanetSpec.RollsAirless(seed, 8));
                bool craters = Archetypes.For(spec).CraterSpacing > 0f;
                if (!spec.Has(Modifier.Cratered)) { if (craters) wrong++; continue; }
                rolled++;
                if (!PlanetSpec.Craters(a) || !craters || !spec.Airless) wrong++;
                else { kept++; airless++; }
            }
        Check(wrong == 0 && kept > 0, $"natural craters: {rolled} cratered rolls, all on barren airless rock ({airless} airless); {wrong} wrong");
        int forced = 0;
        foreach (var (a, v) in Variants().Where(t => !PlanetSpec.Craters(t.a)))
        {
            var spec = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), a, v, 8) with { Modifiers = Modifier.Cratered };
            if (Archetypes.For(spec).CraterSpacing == 0f && !spec.Airless) forced++;
        }
        Check(forced == Variants().Count(t => !PlanetSpec.Craters(t.a)), $"natural craters: a living world told it's cratered grows none and keeps its air ({forced} types)");
    }

    /// <summary>
    /// The planet is a torus: both seams, and the corner where they meet, must be invisible on the
    /// world map and continuous in the fine terrain, heights and normals alike. The map's cells and the
    /// fine terrain are one ground model read at different spacings (on the torus's own coordinates),
    /// so a tear anywhere along a seam is a gap in that ground that keeps its size as the gap closes:
    /// judged at 400 points along each seam, the mean and the widest, not by whether the seam's map
    /// line happens to be the bumpiest of its lines or hold the world's tallest wall (one line in
    /// every few hundred does on honest ground; printed only). A fresh world each run.
    /// </summary>
    void SeamlessWrap()
    {
        foreach (var (a, v) in Variants())
        {
            ulong seed = (ulong)Rolls.Of(nameof(SeamlessWrap)).NextInt64(1, long.MaxValue);
            var map = PlanetGenerator.Generate(PlanetSpec.Roll(seed, a, v, 8));
            var (ewSeam, ewWidest) = SeamStep(map, eastWest: true);
            var (nsSeam, nsWidest) = SeamStep(map, eastWest: false);

            // The fine terrain must be continuous at each seam: a real step would stay the same
            // size as the gap shrinks, a slope shrinks with it. Same for the normals.
            var sampler = new SurfaceSampler(map);
            double W = map.WidthMeters, H = map.HeightMeters;
            var (ewNear, ewNearer, ewPeak, ewPeaker, ewTilt, ewTilter) = FineGap(sampler, k => (W, H * k / 400.0), (p, d) => (p.x - d, p.y), (p, d) => (d, p.y));
            var (nsNear, nsNearer, nsPeak, nsPeaker, nsTilt, nsTilter) = FineGap(sampler, k => (W * k / 400.0, H), (p, d) => (p.x, p.y - d), (p, d) => (p.x, d));

            // All four corners at once: (W-d, H-d), (d, H-d), (W-d, d), (d, d) are one spot.
            double cornerNear = CornerSpread(sampler, W, H, 0.05), cornerNearer = CornerSpread(sampler, W, H, 0.005);

            bool fineOk = ewNearer <= ewNear * 0.2 + 1e-4 && nsNearer <= nsNear * 0.2 + 1e-4 && cornerNearer <= cornerNear * 0.2 + 1e-4
                && ewPeaker <= ewPeak * 0.2 + 1e-4 && nsPeaker <= nsPeak * 0.2 + 1e-4;
            bool normalsOk = ewTilter <= ewTilt * 0.3 + 1e-3 && nsTilter <= nsTilt * 0.3 + 1e-3;
            Check(fineOk && normalsOk,
                $"seamless wrap {a}/{v} (seed {seed}): map step east-west {ewSeam:F2} m (others up to {ewWidest:F2}), north-south {nsSeam:F2} m (others up to {nsWidest:F2}); " +
                $"fine gap 0.1 -> 0.01 m: east-west {ewNear:F4} -> {ewNearer:F5} m (widest {ewPeak:F4} -> {ewPeaker:F5}), north-south {nsNear:F4} -> {nsNearer:F5} m (widest {nsPeak:F4} -> {nsPeaker:F5}), " +
                $"four corners {cornerNear:F4} -> {cornerNearer:F5} m; normals across the seams 0.1 -> 0.01 m apart: east-west {ewTilt:F3} -> {ewTilter:F4} deg, " +
                $"north-south {nsTilt:F3} -> {nsTilter:F4} deg");
        }
    }

    /// <summary>Mean height step across the seam, and the widest mean over every other column (or row) pair.</summary>
    static (double seam, double widest) SeamStep(WorldMap map, bool eastWest)
    {
        int lines = eastWest ? map.Width : map.Height, along = eastWest ? map.Height : map.Width;
        var means = new List<double>();
        double seam = 0;
        for (int l = 0; l < lines; l++)
        {
            double sum = 0;
            for (int t = 0; t < along; t++)
            {
                int here = eastWest ? map.Index(l, t) : map.Index(t, l);
                int next = eastWest ? map.Index(l + 1, t) : map.Index(t, l + 1);
                sum += Math.Abs(map.Elevation[next] - map.Elevation[here]);
            }
            if (l == lines - 1) seam = sum / along;
            else means.Add(sum / along);
        }
        means.Sort();
        return (seam, means[^1]);
    }

    /// <summary>
    /// Mean height difference, the widest one (and its gap at 0.01 m), and mean angle between the
    /// surface normals, across a seam at gaps of 0.1 and 0.01 m. Continuous ground shrinks each
    /// tenfold with the gap; a step or a crease at the seam, even at one point, would not shrink at all.
    /// </summary>
    static (double near, double nearer, double peak, double peaker, double tilt, double tilter) FineGap(SurfaceSampler s, Func<int, (double x, double y)> seamPoint,
        Func<(double x, double y), double, (double, double)> before, Func<(double x, double y), double, (double, double)> after)
    {
        double near = 0, nearer = 0, peak = 0, peaker = 0, tilt = 0, tilter = 0;
        for (int k = 0; k < 400; k++)
        {
            var p = seamPoint(k);
            var (ax, ay) = before(p, 0.05);
            var (bx, by) = after(p, 0.05);
            double gap = Math.Abs(s.HeightAt(ax, ay, 1) - s.HeightAt(bx, by, 1));
            (ax, ay) = before(p, 0.005);
            (bx, by) = after(p, 0.005);
            double gapper = Math.Abs(s.HeightAt(ax, ay, 1) - s.HeightAt(bx, by, 1));
            (near, nearer) = (near + gap, nearer + gapper);
            if (gap > peak) (peak, peaker) = (gap, gapper);
            if (k % 4 == 0)
            {
                var (cx, cy) = before(p, 0.05);
                var (dx, dy) = after(p, 0.05);
                tilt += Angle(Normal(s, cx, cy), Normal(s, dx, dy)) / 100;
                (cx, cy) = before(p, 0.005);
                (dx, dy) = after(p, 0.005);
                tilter += Angle(Normal(s, cx, cy), Normal(s, dx, dy)) / 100;
            }
        }
        return (near / 400, nearer / 400, peak, peaker, tilt, tilter);
    }

    static (float x, float y, float z) Normal(SurfaceSampler s, double x, double y)
    {
        float gx = s.HeightAt(x + 0.5, y, 1) - s.HeightAt(x - 0.5, y, 1), gy = s.HeightAt(x, y + 0.5, 1) - s.HeightAt(x, y - 0.5, 1);
        float l = MathF.Sqrt(gx * gx + 1 + gy * gy);
        return (-gx / l, 1 / l, -gy / l);
    }

    static double Angle((float x, float y, float z) a, (float x, float y, float z) b) =>
        Math.Acos(Math.Clamp(a.x * b.x + a.y * b.y + a.z * b.z, -1f, 1f)) * 180 / Math.PI;

    static double CornerSpread(SurfaceSampler s, double w, double h, double d)
    {
        float a = s.HeightAt(w - d, h - d, 1), b = s.HeightAt(d, h - d, 1), c = s.HeightAt(w - d, d, 1), e = s.HeightAt(d, d, 1);
        return Math.Max(Math.Max(a, b), Math.Max(c, e)) - Math.Min(Math.Min(a, b), Math.Min(c, e));
    }

    /// <summary>
    /// No walls at the poles: they are cold country, not a barrier. The steepest ground in the polar
    /// band stays within what the rest of the planet has, the band is colder than the equator, and
    /// the cold carries straight across the north-south seam. Landform regions make some latitudes
    /// more rugged than others (a range or a karst country can sit anywhere, the polar band
    /// included), so the polar band is held to the steepest of the other bands of the same width.
    /// </summary>
    void Poles()
    {
        foreach (var (a, v) in Variants())
        {
            var map = PlanetGenerator.Generate(PlanetSpec.Roll(31, a, v, 8));
            int band = Math.Max(2, map.Height / 16);
            var polar = new List<float>();
            var all = new List<float>();
            double polarT = 0, equatorT = 0, seamStep = 0;
            int polarN = 0, equatorN = 0;
            for (int j = 0; j < map.Height; j++)
            for (int i = 0; i < map.Width; i++)
            {
                int k = map.Index(i, j);
                bool isPolar = j < band || j >= map.Height - band;
                if (!map.Has(k, CellFlags.Water))
                {
                    all.Add(map.Slope[k]);
                    if (isPolar) polar.Add(map.Slope[k]);
                }
                if (isPolar) { polarT += map.Temperature[k]; polarN++; }
                if (Math.Abs(j - map.Height / 2) < band) { equatorT += map.Temperature[k]; equatorN++; }
            }
            for (int i = 0; i < map.Width; i++)
                seamStep += Math.Abs(ClimateField.Warmth(map.Temperature[map.Index(i, 0)]) - ClimateField.Warmth(map.Temperature[map.Index(i, map.Height - 1)])) / map.Width;
            all.Sort();
            polar.Sort();
            float p99 = all.Count > 0 ? all[(int)(all.Count * 0.99f)] : 0f, max = all.Count > 0 ? all[^1] : 0f;
            // The steepest 95th percentile among the other latitude bands. (The 95th, not the 99th: a
            // band holds only a few hundred land cells on a small planet, and creased or towered
            // landforms give slopes a long tail. A wall along the seam would fill a whole row of
            // the band and show at the 95th as plainly.)
            float polar95 = polar.Count > 0 ? polar[(int)(polar.Count * 0.95f)] : 0f, other95 = 0f;
            for (int b0 = band; b0 + band <= map.Height - band; b0 += band)
            {
                var slopes = new List<float>();
                for (int j = b0; j < b0 + band; j++)
                for (int i = 0; i < map.Width; i++)
                {
                    int k = map.Index(i, j);
                    if (!map.Has(k, CellFlags.Water)) slopes.Add(map.Slope[k]);
                }
                if (slopes.Count < 50) continue;
                slopes.Sort();
                other95 = Math.Max(other95, slopes[(int)(slopes.Count * 0.95f)]);
            }
            float polar99 = polar.Count > 0 ? polar[(int)(polar.Count * 0.99f)] : 0f, polarMax = polar.Count > 0 ? polar[^1] : 0f;
            polarT /= Math.Max(1, polarN);
            equatorT /= Math.Max(1, equatorN);
            Check(polar95 <= other95 * 1.25f && polarMax <= max && polarT < equatorT && seamStep < 0.05,
                $"poles {a}/{v}: no wall (polar slopes 95th pct {Deg(polar95):F0} deg, 99th {Deg(polar99):F0}, max {Deg(polarMax):F0} deg; steepest other band's 95th {Deg(other95):F0} deg, whole planet 99th {Deg(p99):F0}, max {Deg(max):F0} deg); " +
                $"polar band {polarT:F2} vs equator {equatorT:F2} temperature; step across the north-south seam {seamStep:F3}");
        }
    }

    static float Deg(float slope) => MathF.Atan(slope) * 180f / MathF.PI;

    /// <summary>Rivers ignore the seams: some cross the north-south seam, still draining downhill, and the fine terrain carves them there.</summary>
    void RiversAcrossSeams()
    {
        int crossings = 0, climbing = 0, carved = 0, probed = 0;
        foreach (var (a, v) in Variants())
        {
            for (int s = 0; s < 3 && crossings < 12; s++)
            {
                var map = PlanetGenerator.Generate(PlanetSpec.Roll((ulong)(600 + s * 11), a, v, 8));
                SurfaceSampler sampler = null;
                foreach (River r in map.Rivers)
                {
                    for (int k = 0; k + 1 < r.Count; k++)
                    {
                        double y0 = r.Y[k], y1 = r.Y[k + 1];
                        double seam = y0 < 0 || y1 < 0 ? 0 : y0 >= map.HeightMeters || y1 >= map.HeightMeters ? map.HeightMeters : -1;
                        if (seam < 0 || (y0 - seam) * (y1 - seam) > 0) continue;
                        crossings++;
                        if (r.Level[k + 1] > r.Level[k] + 1e-3f) climbing++;
                        // The channel under the crossing sits below the river's surface on both sides.
                        sampler ??= new SurfaceSampler(map);
                        double t = (seam - y0) / (y1 - y0);
                        double x = r.X[k] + (r.X[k + 1] - r.X[k]) * t;
                        // The channel meanders well off the polyline (70 m has been seen), so look along the seam for it.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            probed++;
                            for (double dx = -120; dx <= 120; dx += 1)
                            {
                                GroundSample g = sampler.Sample(x + dx, seam + side * 0.5, 1);
                                if (!g.InWater || g.Height >= g.Level) continue;
                                carved++;
                                break;
                            }
                        }
                        break;
                    }
                }
            }
        }
        Check(crossings > 0 && climbing == 0 && carved == probed,
            $"rivers across the north-south seam: {crossings} crossings, {climbing} climb downstream, channel carved on {carved} of {probed} sides probed");
    }

    void LandFraction()
    {
        foreach (var (a, v) in Variants())
        {
            var def = Archetypes.Get(a, v);
            float min = 1f, max = 0f;
            int outside = 0;
            for (int s = 0; s < 20; s++)
            {
                PlanetSpec spec = PlanetSpec.Roll((ulong)(1000 + s * 7919), a, v, 8);
                if (spec.Airless) continue; // no air, no sea: an airless world is all land (PlanetGenerator.BareFloor)
                var map = PlanetGenerator.Generate(spec);
                min = Math.Min(min, map.LandFraction);
                max = Math.Max(max, map.LandFraction);
                // Its land is its record's: what its water share leaves (PlanetSpec.Water), a share its look's water words take.
                if (Math.Abs(map.LandFraction - spec.Sea.LandShare) > 0.02f || !def.Waters.Contains(ClimateWords.WaterOf(spec.Water))) outside++;
            }
            Check(outside == 0,
                $"land fraction {a}/{def.VariantName}: {min:P0}-{max:P0} over 20 seeds, each within 2 points of its record's share, its water a word its look takes ({string.Join(", ", def.Waters)}); {outside} not");
        }
    }

    void Rivers()
    {
        // Rivers wander (owner, 15 Dec: "STILL seeing unnatural rivers forming straight lines"; 18 Dec: "unnatural looking intersections").
        int all = 0, ruled = 0, crossed = 0;
        foreach (var (a, v) in Variants())
        {
            var map = PlanetGenerator.Generate(PlanetSpec.Roll((ulong)Rolls.Of(nameof(Rivers)).NextInt64(1, long.MaxValue), a, v, 16));
            int Next(int k) => map.Has(k, CellFlags.River) && map.Downstream[k] is >= 0 and var d && map.Has(d, CellFlags.River) ? d : -1;
            (int, int) Way(int from, int to) => (Math.Sign(Mathx.WrapDelta(to % map.Width - from % map.Width, map.Width)), Math.Sign(Mathx.WrapDelta(to / map.Width - from / map.Width, map.Height)));
            for (int k = 0; k < map.Count; k++)
            {
                int i = k % map.Width, j = k / map.Width, east = map.Index(i + 1, j), south = map.Index(i, j + 1), both = map.Index(i + 1, j + 1);
                if ((Next(k) == both || Next(both) == k) && (Next(east) == south || Next(south) == east)) crossed++;
                if (Next(k) < 0) continue;
                all++;
                int run = 1;
                for (int c = Next(k); run < 12 && Next(c) >= 0 && Way(c, Next(c)) == Way(k, Next(k)); c = Next(c)) run++;
                if (run >= 12) ruled++;
            }
        }
        Check(all > 2000 && ruled < all * 0.01f && crossed == 0, $"rivers wander: {ruled} of {all} river cells start 12 in a dead straight line, and {crossed} rivers cross");
        foreach (var (a, v) in Variants())
        {
            int rivers = 0, reachSea = 0, banks = 0, deadEnds = 0;
            for (int s = 0; s < 3; s++)
            {
                var map = PlanetGenerator.Generate(PlanetSpec.Roll((ulong)(500 + s), a, v, 16));
                rivers += map.Rivers.Count;
                for (int k = 0; k < map.Count; k++)
                {
                    if (map.Has(k, CellFlags.Riparian)) banks++;
                    if (!map.Has(k, CellFlags.River)) continue;
                    // Follow the river down: it must end in the sea, never in a pit.
                    int c = k, steps = 0;
                    while (c >= 0 && !map.Has(c, CellFlags.Water) && steps++ < map.Count) c = map.Downstream[c];
                    if (c < 0 || !map.Has(c, CellFlags.Water)) deadEnds++;
                }
                foreach (River r in map.Rivers)
                    if (map.Has(map.CellAt(Mathx.WrapX(r.X[^1], map.WidthMeters), r.Y[^1]), CellFlags.Water)) reachSea++;
            }
            Check(rivers > 0 && reachSea > 0 && deadEnds == 0 && banks > 0,
                $"rivers {a}/{v}: {rivers} rivers, {reachSea} reach the sea directly (the rest join one), " +
                $"{deadEnds} dead ends, {banks} riverbank cells");
        }
    }

    /// <summary>
    /// The early game must stay short: from any spot a player could start on (the landing site, or
    /// any walkable ground), every common material for a small vessel must be within 300 m, as a
    /// surface outcrop or a shallow deposit, on every archetype.
    /// </summary>
    void StarterMaterials()
    {
        const double Reach = 500; // a common ore's cell (three 200 m cells of ground) across its diagonal
        foreach (var (a, v) in Variants())
        {
            double worst = 0, worstLanding = 0, worstStart = 0, marks = 0;
            int spots = 0;
            int deposits = 0, dry = 0, tooDeep = 0, unusable = 0;
            for (int s = 0; s < 4; s++)
            {
                var map = PlanetGenerator.Generate(PlanetSpec.Roll((ulong)(700 + s * 13), a, v, 16));
                DepositField field = map.Deposits;
                var sampler = new SurfaceSampler(map);
                foreach (Deposit d in field.All())
                {
                    deposits++;
                    if (d.Depth > DepositField.MaxShallowDepth) tooDeep++;
                    if (!DepositField.Usable(map, map.CellAt(d.X, d.Y))) unusable++;
                    if (sampler.HeightAt(d.X, d.Y, 2) > 0f) dry++;
                }

                // Landing sites near a few longitudes, as Enter would pick them from orbit.
                for (int l = 0; l < 4; l++)
                {
                    LandingSite site = Landing.Find(map, map.WidthMeters * l / 4, map.HeightMeters / 2);
                    for (int kind = 0; kind < DepositField.CommonKinds; kind++)
                        if ((DepositKind)kind != DepositKind.Water) // ice has its own rule: ice caps and ice worlds
                            worstLanding = Math.Max(worstLanding, field.Nearest((DepositKind)kind, site.X, site.Y));
                }

                // The start's landing: the first ores within their promise.
                LandingSite start = Landing.Find(map, map.WidthMeters * 0.5, map.HeightMeters * 0.5);
                foreach (DepositKind first in new[] { DepositKind.Iron, DepositKind.Copper, DepositKind.Silicon, DepositKind.Carbon })
                    worstStart = Math.Max(worstStart, field.Nearest(first, start.X, start.Y));

                // And anywhere else a player could stand.
                var rng = new Rng((ulong)(s + 1) * 977);
                for (int p = 0, tries = 0; p < 300 && tries < 20000; tries++)
                {
                    double x = rng.Float() * map.WidthMeters, y = rng.Float() * map.HeightMeters;
                    if (!DepositField.Usable(map, map.CellAt(x, y))) continue;
                    p++;
                    for (int kind = 0; kind < DepositField.CommonKinds; kind++)
                        if ((DepositKind)kind != DepositKind.Water)
                            worst = Math.Max(worst, field.Nearest((DepositKind)kind, x, y));
                    // The scanner's marks here: the kinds with a deposit within its 600 m.
                    spots++;
                    foreach (DepositKind kind in DepositField.EveryPlanet())
                        if (field.Nearest(kind, x, y, 700) <= 600) marks++;
                }
            }
            float dryShare = dry / (float)Math.Max(deposits, 1);
            Check(worst <= Reach && worstLanding <= Reach && worstStart <= DepositField.StartReach + 1 && tooDeep == 0 && unusable == 0 && dryShare > 0.97f,
                $"starter materials {a}/{v}: iron, copper, silicon, carbon and burnstone all within {worst:F0} m of any walkable spot " +
                $"({worstLanding:F0} m from landing sites; iron, copper, silicon and carbon within {worstStart:F0} m of the start's); {deposits / 4} deposits per planet, {dryShare:P1} on dry ground, none deeper than 3 m; the scanner shows {marks / Math.Max(1, spots):F1} kinds on average");
        }
    }

    /// <summary>
    /// The ice rule (owner's decision): ice ore on any ice world, in the ice caps (snow, glacier, snowfield, blue ice,
    /// ice tundra and tundra) on any other living world, and never on an arid or lava world. Fresh worlds of every
    /// type; the counts by archetype are printed.
    /// </summary>
    void IceRule()
    {
        var byArchetype = new Dictionary<Archetype, (int worlds, int withIce, int ice, int misplaced, int capCells)>();
        foreach (var (a, v) in Variants())
            for (int i = 0; i < 3; i++)
            {
                ulong seed = (ulong)Rolls.Of(nameof(IceRule)).NextInt64(1, long.MaxValue);
                var map = PlanetGenerator.Generate(PlanetSpec.Roll(seed, a, v, 16));
                var ice = map.Deposits.All().Where(d => d.Kind == DepositKind.Water).ToList();
                int misplaced = ice.Count(d =>
                {
                    int cell = map.CellAt(d.X, d.Y);
                    return a == Archetype.Ice ? false : a is Archetype.Arid or Archetype.Lava || !DepositField.IceCap((Biome)map.Biome[cell]);
                });
                int caps = 0;
                for (int c = 0; c < map.Count; c++) if (DepositField.IceCap((Biome)map.Biome[c])) caps++;
                var t = byArchetype.GetValueOrDefault(a);
                byArchetype[a] = (t.worlds + 1, t.withIce + (ice.Count > 0 ? 1 : 0), t.ice + ice.Count, t.misplaced + misplaced, t.capCells + caps);
            }
        foreach (var (a, t) in byArchetype.OrderBy(k => k.Key))
            GD.Print($"  ice {a}: {t.worlds} worlds, {t.ice} ice deposits ({t.ice / (float)t.worlds:F0} a world), {t.withIce} worlds with any, {t.misplaced} misplaced, {t.capCells / t.worlds} cap cells a world");
        Check(byArchetype.All(k => k.Value.misplaced == 0), "ice deposits lie only where the rule allows: any ice world, ice caps elsewhere");
        Check(byArchetype[Archetype.Arid].ice == 0 && byArchetype[Archetype.Lava].ice == 0, $"no ice on arid or lava worlds ({byArchetype[Archetype.Arid].worlds} arid, {byArchetype[Archetype.Lava].worlds} lava)");
        Check(byArchetype[Archetype.Ice].withIce == byArchetype[Archetype.Ice].worlds && byArchetype[Archetype.Ice].ice / (float)byArchetype[Archetype.Ice].worlds >= 100,
            $"ice worlds keep plenty: {byArchetype[Archetype.Ice].ice / (float)byArchetype[Archetype.Ice].worlds:F0} deposits a world");
    }

    /// <summary>
    /// Every planet has deposits of every ore on the way to the first capital vessel, on fresh worlds
    /// of every archetype: uncommon ores smaller and fewer than commons, never absent, on dry ground.
    /// </summary>
    void EveryOreOnEveryPlanet()
    {
        foreach (var (a, v) in Variants())
        {
            ulong seed = (ulong)Rolls.Of(nameof(EveryOreOnEveryPlanet)).NextInt64(1, long.MaxValue);
            var map = PlanetGenerator.Generate(PlanetSpec.Roll(seed, a, v, 16));
            DepositField field = map.Deposits;
            var deposits = field.All().ToList();
            var counts = deposits.GroupBy(d => d.Kind).ToDictionary(g => g.Key, g => g.Count());
            // Ice goes only where it belongs (the ice rule below): a world without ice caps has none, an arid or lava world never.
            var ores = DepositField.EveryPlanet().Where(k => k != DepositKind.Water || a == Archetype.Ice).ToList();
            var missing = ores.Where(k => !counts.ContainsKey(k)).ToList();
            float Size(DepositKind k) => deposits.Where(d => d.Kind == k).Average(d => d.Amount);
            double far = 0;
            var site = Landing.Find(map, map.WidthMeters / 2, map.HeightMeters / 2);
            foreach (DepositKind k in ores) far = Math.Max(far, field.Nearest(k, site.X, site.Y));
            bool fewer = missing.Count == 0 && ores.Where(k => DepositField.IsScarce(k) && k != map.Def.Signature)
                .All(k => counts[k] < counts[DepositKind.Iron] / 4 && Size(k) < Size(DepositKind.Iron));
            bool dry = deposits.All(d => DepositField.Usable(map, map.CellAt(d.X, d.Y)) && d.Depth <= DepositField.MaxShallowDepth);
            Check(missing.Count == 0 && fewer && dry && far < 3000,
                $"ores {a}/{v} seed {seed}: {string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Value} {c.Key}"))}; all within {far:F0} m of a landing" +
                (missing.Count > 0 ? $"; MISSING {string.Join(", ", missing)}" : ""));
        }
        Check(Enum.GetValues<DepositKind>().Select(k => DepositLook.Color(k)).Distinct().Count() == Enum.GetValues<DepositKind>().Length, "every ore has its own colour");
    }

    /// <summary>
    /// Empyrion-style drama in numbers, where it belongs. Since landforms, a world is not dramatic
    /// everywhere: plains, steppe and ice plains are flat on purpose, and the ranges, canyons and
    /// cliffs stand out because not everything is dramatic (each landform's own character is held
    /// to its claims in LandformCharacter). So each variant is held to having drama somewhere:
    /// a 2 km window with a big range from lowest to highest ground, and real cliffs (ground
    /// steeper than 45° across 8 m) on part of its land. Median relief is reported, not floored.
    /// </summary>
    void ReliefCheck()
    {
        foreach (var (a, v) in Variants())
        {
            var stats = new List<Relief.Stats>();
            for (int s = 0; s < 2; s++)
            {
                var map = PlanetGenerator.Generate(PlanetSpec.Roll((ulong)(3100 + s * 37), a, v, 16));
                var sampler = new SurfaceSampler(map);
                stats.Add(Relief.Measure(map, (x, y, spacing) => sampler.HeightAt(x, y, spacing), (ulong)s));
            }
            var r = new Relief.Stats(
                (stats[0].RangeMedian + stats[1].RangeMedian) / 2, Math.Max(stats[0].RangeMax, stats[1].RangeMax),
                (stats[0].Slope30 + stats[1].Slope30) / 2, (stats[0].Slope45 + stats[1].Slope45) / 2,
                (stats[0].Incision95 + stats[1].Incision95) / 2, Math.Max(stats[0].IncisionMax, stats[1].IncisionMax),
                (stats[0].Fine30 + stats[1].Fine30) / 2, (stats[0].Fine45 + stats[1].Fine45) / 2);
            ReliefFloor floor = ReliefFloors[(int)a * 2 + v];
            Check(r.RangeMax >= floor.RangeMax && r.Slope45 >= floor.Slope45,
                $"relief {a}/{Archetypes.Get(a, v).VariantName}: {r}  (floor: biggest range in 2 km {floor.RangeMax} m, >45° {floor.Slope45:P1})");
        }
    }

    readonly record struct ReliefFloor(float RangeMax, float Slope45);

    /// <summary>Minimum drama per variant, in Variants() order: the biggest range in a 2 km window, and the share of cliffs.</summary>
    static readonly ReliefFloor[] ReliefFloors =
    {
        new(480, 0.065f), new(380, 0.05f),   // temperate meadow, rainforest
        new(230, 0.02f), new(260, 0.05f),    // arid dunes, canyon
        new(480, 0.08f), new(260, 0.04f),    // ice glacier, hot spring
        new(280, 0.015f), new(170, 0.04f),   // lava volcanic, lava ocean
        new(230, 0.015f), new(120, 0.012f),  // alien crystal, fungal
    };

    void Performance()
    {
        PlanetGenerator.Generate(PlanetSpec.Roll(1, Archetype.Temperate, 0, 8)); // warm the JIT
        foreach (var (a, v) in new[] { (Archetype.Temperate, 0), (Archetype.Lava, 0), (Archetype.Alien, 1) })
        {
            var watch = Stopwatch.StartNew();
            var map = PlanetGenerator.Generate(PlanetSpec.Roll(9001, a, v, 16));
            double ms = watch.Elapsed.TotalMilliseconds;
            Check(ms < 2000, $"performance: 16x8 km {a}/{v} map ({map.Width}x{map.Height} cells) in {ms:F0} ms");
        }
        var big = Stopwatch.StartNew();
        var huge = PlanetGenerator.Generate(PlanetSpec.Roll(9001, Archetype.Ice, 0, 64));
        GD.Print($"info  64x32 km map ({huge.Width}x{huge.Height} cells) in {big.Elapsed.TotalMilliseconds:F0} ms");

        var sampler = new SurfaceSampler(huge);
        float sink = 0;
        for (int k = 0; k < 81 * 81; k++) sink += sampler.HeightAt(30000 + k % 81 * 2.0, 2000 + k / 81 * 2.0, 2);
        var fine = Stopwatch.StartNew();
        for (int k = 0; k < 81 * 81; k++) sink += sampler.HeightAt(20000 + k % 81 * 2.0, 12000 + k / 81 * 2.0, 2);
        GD.Print($"info  one 160 m chunk of fine terrain (81x81 samples at 2 m) in {fine.Elapsed.TotalMilliseconds:F1} ms on one thread ({sink:F0})");
    }

    /// <summary>
    /// Each world reads by its facts, never its look's colours (owner, 23 Nov: every element in a myriad of colours, so a look has no
    /// colours of its own; F11 climate (b): a world's form follows its facts, its sea's liquid, its water and its life, not its look).
    /// Fresh worlds of every look with air, measured on the map and the globe's colour map: a molten world glows (its self-lit share),
    /// a cold wet one is white with snow and ice, a dry living world out of the cold is thinly grown where a wet one is grown over, a world of alien
    /// life stands in crystal and fungus. Colour's check is variety: worlds of one type differ in their land's colour.
    /// </summary>
    void WorldsByFacts()
    {
        const int seeds = 12;
        var rng = Rolls.Of(nameof(WorldsByFacts));
        var worlds = new List<(PlanetSpec Spec, string Label, float[] F)>();
        var landColours = new Dictionary<Archetype, List<Oklab>>();
        var (wet, banks) = (new Wetlands(), new Banks());
        foreach (var (a, v) in Variants())
            for (int s = 0; s < seeds; s++)
            {
                PlanetSpec spec;
                do spec = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), a, v, 8);
                while (spec.Airless);
                WorldMap map = PlanetGenerator.Generate(spec);
                wet.Count(map);
                wet.Stand(map, new Rng(Hash.Of(map.Spec.Seed, 0x706F6F6C)));
                if (s < 3) banks.Walk(map);
                float[] f = Form(map, out Oklab? land);
                worlds.Add((spec, ClimateWords.LabelOf(map.Climate.BaseC), f));
                // (Today's look paints every world of a type alike, by design: its variety is the rest's.)
                if (!WorldPalette.IsToday(spec) && land is Oklab l) (landColours.TryGetValue(a, out var colours) ? colours : landColours[a] = new List<Oklab>()).Add(l);
            }
        // Dead worlds wet and mild enough for mud are one roll in a hundred: gone looking for, so mud is seen on every run.
        for (int rolls = 0, dead = 0; rolls < 20000 && dead < 6; rolls++)
        {
            var (a, v) = Variants().ElementAt(rng.Next(Variants().Count()));
            PlanetSpec spec = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), a, v, 8);
            if (spec.Life != Life.None || spec.Airless || spec.Water < 0.45f || !Liquids.Get(spec.Sea.Liquid).Falls) continue;
            dead++;
            WorldMap map = PlanetGenerator.Generate(spec);
            wet.Count(map);
            wet.Stand(map, new Rng(Hash.Of(spec.Seed, 0x706F6F6C)));
        }
        wet.Judge();
        // Living, wet worlds of each bigger size, for their banks: more where the first has few rivers, or no wide one.
        foreach (int km in new[] { 16, 64 })
        for (int rolls = 0; rolls < 1 || rolls < 10 && !banks.Enough(km); rolls++)
        {
            PlanetSpec spec;
            do spec = PlanetSpec.Roll((ulong)rng.NextInt64(1, long.MaxValue), (Archetype)(rng.Next(2) * 4), rng.Next(PlanetSpec.VariantCount), km);
            while (spec.Life == Life.None || spec.Water < 0.35f);
            banks.Walk(PlanetGenerator.Generate(spec));
        }
        banks.Judge();
        string Water(PlanetSpec spec) => ClimateWords.WaterOf(spec.Water);
        foreach (var g in worlds.GroupBy(w => (w.Spec.Sea.Liquid, w.Label, w.Spec.Life)).OrderBy(g => g.Key.ToString()))
            GD.Print($"      {g.Key.Liquid,-8} {g.Key.Label,-10} {g.Key.Life,-7} {g.Count(),3} worlds: self-lit {g.Min(w => w.F[0]):P1}..{g.Max(w => w.F[0]):P1}, white {g.Min(w => w.F[1]):P0}..{g.Max(w => w.F[1]):P0}, cover {g.Min(w => w.F[2]):F2}..{g.Max(w => w.F[2]):F2}, crystal and fungus {g.Min(w => w.F[6]):P0}..{g.Max(w => w.F[6]):P0}");
        List<float> Of(Func<PlanetSpec, string, bool> which, int d) => worlds.Where(w => which(w.Spec, w.Label)).Select(w => w.F[d]).OrderBy(x => x).ToList();
        static float At(List<float> v, float q) => v.Count == 0 ? float.NaN : v[(int)(q * (v.Count - 1))];

        // Lava burns: every molten world shows fire, many times more than a world with no lava on average.
        var lava = Of((s, _) => s.Sea.Liquid == Liquid.Lava, 0);
        var other = Of((s, _) => s.Sea.Liquid != Liquid.Lava && s.Life != Life.Alien, 0);
        Check(lava.Count > 0 && lava[0] > 0f && lava.Average() >= 0.05f && lava.Average() >= 10f * other.Average(),
            $"lava glows: every molten world shows fire ({lava.Count} worlds, least {At(lava, 0f):P1}), {(lava.Count > 0 ? lava.Average() : 0f):P1} of one self-lit on average against {other.Average():P2} of a world with no lava");
        // Types told apart by the bulk of their worlds, each far tail judged against the other's middle.
        (bool ok, string low, string high) Apart(List<float> low, List<float> high, string n)
        {
            var (lMid, lHigh, lMost) = (At(low, 0.5f), At(low, 0.9f), At(low, 1f));
            var (hMid, hLow, hLeast) = (At(high, 0.5f), At(high, 0.1f), At(high, 0f));
            return (low.Count > 0 && high.Count > 0 && lHigh < hLow && lMost < hMid && hLeast > lMid,
                $"median {lMid.ToString(n)}, 90th pct {lHigh.ToString(n)}, most {lMost.ToString(n)} ({low.Count})", $"median {hMid.ToString(n)}, 10th pct {hLow.ToString(n)}, least {hLeast.ToString(n)} ({high.Count})");
        }
        bool Falls(PlanetSpec s) => Liquids.Get(s.Sea.Liquid).Falls;
        var white = Apart(Of((s, l) => l is "hot" or "scorched", 1), Of((s, l) => l is "frozen" && Falls(s) && Water(s) is "wet" or "sea", 1), "P0");
        Check(white.ok, $"ice is ice: white with snow and ice, a hot or scorched world {white.low}; a frozen world of a wet liquid {white.high}");
        // Cold thins a world's cover as drought does, so water is judged where it isn't cold.
        bool Grows(PlanetSpec s, string l) => s.Life == Life.Native && l is not ("cold" or "frozen");
        var grown = Apart(Of((s, l) => Grows(s, l) && Water(s) == "dry", 2), Of((s, l) => Grows(s, l) && Water(s) is "wet" or "sea", 2), "F2");
        Check(grown.ok, $"a dry living world out of the cold is thinly grown, a wet one grown over: land covered by what grows, dry {grown.low}; wet {grown.high}");
        // Its land out of snow and ice: a world frozen nearly over shows its life only where it thaws.
        var alien = worlds.Where(w => w.Spec.Life == Life.Alien && w.F[7] >= 0.1f).Select(w => w.F[6]).OrderBy(x => x).ToList();
        float otherStrange = Of((s, _) => s.Life != Life.Alien, 6).DefaultIfEmpty(0f).Max();
        Check(alien.Count > 0 && alien[0] >= 0.3f && otherStrange == 0f, $"a world of alien life stands in crystal and fungus: at least {At(alien, 0f):P0} of every one's land out of snow and ice ({alien.Count} worlds with a tenth of their land out of it), none of any other");

        // Colour's check is variety: the land's colour differs between worlds of one type.
        foreach (var (a, colours) in landColours.OrderBy(k => k.Key))
        {
            var gaps = new List<float>();
            for (int i = 0; i < colours.Count; i++)
                for (int j = i + 1; j < colours.Count; j++)
                    gaps.Add(MathF.Sqrt(MathF.Pow(colours[i].L - colours[j].L, 2f) + MathF.Pow(colours[i].A - colours[j].A, 2f) + MathF.Pow(colours[i].B - colours[j].B, 2f)));
            gaps.Sort();
            Check(gaps[gaps.Count / 2] >= 0.05f, $"{Archetypes.Names[(int)a]} worlds' land colours vary: median Oklab gap between two of them {gaps[gaps.Count / 2]:F3} (at least 0.05)");
        }
    }

    /// <summary>
    /// What a world's form shows, measured: the share of its globe burning bright (lava), the share white with snow and ice,
    /// how covered its land is by what grows (<see cref="WorldPalette.Cover"/>), its land fraction, mean slope, relief, and the
    /// share of its land in crystal and fungus. <paramref name="land"/> is its land's own mean colour for variety, unshaded and
    /// without its snow (white on any world, and grey where the relief shades it); none where all its land is snow.
    /// </summary>
    static float[] Form(WorldMap map, out Oklab? land)
    {
        var look = ArchetypeLook.For(map.Spec);
        var colors = ColorMap.Build(map, look, 192);
        Rgb[] own = ColorMap.CellColors(map, look, out _);
        int pixels = colors.Width * colors.Height, glowing = 0, white = 0, landCells = 0;
        float lr = 0f, lg = 0f, lb = 0f;
        for (int p = 0; p < pixels; p++)
        {
            float r = colors.Albedo[p * 4] / 255f, g = colors.Albedo[p * 4 + 1] / 255f, b = colors.Albedo[p * 4 + 2] / 255f;
            // Fire, not a luminous night's faint glow over everything (GlowingNights) or alien seas' shimmer.
            if (0.3f * colors.Glow[p * 3] + 0.59f * colors.Glow[p * 3 + 1] + 0.11f * colors.Glow[p * 3 + 2] > 0.2f * 255f) glowing++;
            Oklab o = Oklab.Of(new Rgb(r, g, b));
            // Snow, or ice pale and blue (today's look paints sea ice so).
            float hue = (o.Hue * 180f / MathF.PI + 360f) % 360f;
            bool snow = o.L > 0.85f && o.Chroma < 0.06f || o.L > 0.8f && o.Chroma < 0.06f && hue is > 220f and < 260f;
            if (snow) white++;
        }

        double slope = 0, elev = 0, elev2 = 0, cover = 0;
        int cells = 0, dry = 0, strange = 0, open = 0;
        for (int k = 0; k < map.Count; k++)
        {
            var biome = (Biome)map.Biome[k];
            if (biome is not (Biome.DeepSea or Biome.ShallowSea or Biome.FrozenSea))
            {
                dry++;
                cover += WorldPalette.Cover(biome);
                if (biome is Biome.CrystalPlain or Biome.CrystalSpires or Biome.FungalForest or Biome.SporeMarsh or Biome.Mycelium or Biome.GlowMoss) strange++;
                if (biome is not (Biome.Snow or Biome.Snowfield or Biome.Glacier or Biome.BlueIce or Biome.Frost)) open++;
                if (biome is not (Biome.Snow or Biome.Snowfield or Biome.Glacier)) (lr, lg, lb, landCells) = (lr + own[k].R, lg + own[k].G, lb + own[k].B, landCells + 1);
            }
            if (map.Flags[k] != 0 && !map.Has(k, CellFlags.Riparian) && !map.Has(k, CellFlags.Coast)) continue;
            slope += map.Slope[k];
            elev += map.Elevation[k];
            elev2 += map.Elevation[k] * map.Elevation[k];
            cells++;
        }
        land = landCells > 0 ? Oklab.Of(new Rgb(lr / landCells, lg / landCells, lb / landCells)) : null;
        cells = Math.Max(cells, 1);
        dry = Math.Max(dry, 1);
        double elevMean = elev / cells;
        return new[]
        {
            glowing / (float)pixels, white / (float)pixels, (float)(cover / dry), map.LandFraction, (float)(slope / cells),
            (float)Math.Sqrt(Math.Max(0, elev2 / cells - elevMean * elevMean)) / 100f, strange / (float)Math.Max(open, 1), open / (float)dry,
        };
    }

    // ---- Helpers ------------------------------------------------------------------------

}

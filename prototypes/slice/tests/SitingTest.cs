using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using GalHack.Terrain;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using PoiSite = PlanetSurface.Poi.PoiSite;

namespace Slice.Tests;

/// <summary>
/// Places stand where a place would (T2.14 slice A; owner, 14 Dec: "they're not clustered in a realistic way"): the siting audit's
/// measures (floorplan-refs/22-siting-audit.md) as checks, on fresh worlds of the run's kind and other kinds, two each of 8, 16, 32
/// and 64 km, built as the game builds them (<see cref="PlanetWorld.Build"/>, no wanted places), each slot rolled again (up to 6
/// times) until people lived on it, then more of 32 and 64 km till four have settlements enough for R. The worlds nobody ever lived on are measured apart, and only for what any world keeps: nothing
/// civil outside a zone (they have none). On the worlds people lived on (place-patterns 8.7):
/// - L38: settlements clump (Clark-Evans R 0.45 to 0.8 pooled, and on each world with settlements enough for its R to mean something),
///   their zones hold 25 to 30% of the dry land pooled, 75 to 85% of the civil minor places
///   stand within 1.5 km of a settlement, no civil place the plan sets down stands outside a zone and no wild one inside one;
/// - L39: neighbouring settlements in a zone stand at least 0.75 footprints apart; towns in a zone 0.7 to 1.3 km from the nearest
///   (median), villages 0.4 to 1 km;
/// - L40: every major place (a town, or a port on its own) has 2 to 10 satellites, each 100 to 500 m from its edge (further for a big seat:
///   <see cref="RegionPlan.Ring"/>, from the reaches the plan has for them), and every village names its seat (a hamlet its town);
/// - L43: the roads still keep their rules: deck grade median at most 6%, loops between towns, and the places they serve reached.
/// Each world's line and the pooled table are printed for the before-and-after table, with each world's build time. With
/// <c>--out=DIR</c> each world is also dumped for tests/siting_maps.py, which draws its map.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/SitingTest.tscn [-Extra '--out=F:/Galhack test/siting-a/after']
/// </summary>
public partial class SitingTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    string _out;

    /// <summary>The worlds' widths, km: two of each size the audit measured.</summary>
    static readonly int[] Sizes = { 16, 64, 8, 32, 32, 8, 64, 16 };

    public override void _Ready()
    {
        Backstop.Limit(30);
        ProcessPhysicsPriority = 100;
        _out = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--out="))?["--out=".Length..];
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>One world's measures.</summary>
    sealed class World
    {
        public string Tag;
        public bool Inhabited;
        public double BuildMs, DryKm2, ZoneKm2, R = double.NaN, NnSum, NnRandom;
        public int Places, Settlements, Towns, Hubs, Hamlets, Minor, MinorNear, DryCells, ZoneCells, Civil, Wild, Unrouted, Served, Alone, Loops = -1;
        public readonly List<string> TypedOut = new(), CivilOut = new(), WildIn = new(), Crowded = new(), Unnamed = new(), BadCount = new(), OutOfRing = new();
        public readonly List<double> TownNn = new(), VillageNn = new(), Grades = new(), SatGaps = new();
        public int Majors, Satellites, Villages;
        /// <summary>The planned places that never stood, by role.</summary>
        public string Unseated = "";
        public double ZoneShare => DryCells == 0 ? 0 : ZoneCells / (double)DryCells;
    }

    static double Median(IReadOnlyList<double> v) => v.Count == 0 ? double.NaN : v.OrderBy(x => x).ElementAt(v.Count / 2);

    IEnumerable<int> Scenario()
    {
        PoiCatalog catalog = Slice.Surface.SurfaceZone.PoiCatalog;
        WorldChoice tested = WorldChoice.Tested;
        // The run's kind first, then other kinds from a place in the list its seed picks (each a fresh seed drawn from the run's).
        var kinds = new List<(WorldChoice Choice, (Archetype Archetype, int Variant) Type)> { (tested, WorldChoice.TestedType) };
        foreach (WorldChoice w in tested.EveryKind().Skip((int)(tested.Seed % (ulong)WorldChoice.Kinds.Count)))
        {
            if (kinds.Count == Sizes.Length) break;
            if (w.Archetype is { } a && !kinds.Any(k => k.Type == (a, w.Variant))) kinds.Add((w, (a, w.Variant)));
        }
        var lived = new List<World>();
        var never = new List<World>();
        // One world of a size and kind from a roll: built, measured, printed (and dumped).
        World made = null;
        IEnumerable<int> Make(WorldChoice c, (Archetype Archetype, int Variant) type, int km)
        {
            PlanetSpec spec = PlanetSpec.Roll(c.Seed, type.Archetype, type.Variant, km);
            var clock = Stopwatch.StartNew();
            Task<PlanetWorld> build = Task.Run(() => PlanetWorld.Build(spec, catalog));
            while (!build.IsCompleted) yield return 0;
            PlanetWorld built = build.Result;
            double ms = clock.Elapsed.TotalMilliseconds;
            Task<World> measured = Task.Run(() => Measure(built, catalog.Library, $"{built.Map.Def.VariantName} {km} km seed {spec.Seed}", ms));
            while (!measured.IsCompleted) yield return 0;
            made = measured.Result;
            (made.Inhabited ? lived : never).Add(made);
            Print(made);
            if (_out != null)
            {
                Task dump = Task.Run(() => Dump(built, catalog.Library, Path.Combine(_out, $"world{lived.Count + never.Count - 1}")));
                while (!dump.IsCompleted) yield return 0;
            }
        }
        for (int n = 0; n < Sizes.Length; n++)
        {
            int km = Sizes[n];
            var (choice, type) = kinds[n % kinds.Count];
            var inhabited = new Wanted($"{km} km world people lived on ({type.Archetype} {type.Variant})", tries: 6);
            foreach (WorldChoice c in choice.Rerolls())
            {
                if (!inhabited.Again) break;
                foreach (int x in Make(c, type, km)) yield return x;
                if (made.Inhabited) inhabited.Have();
                else inhabited.Lacked(made.Tag);
            }
        }
        // Clark-Evans' R pooled wants a few worlds it is measured on (two settlements or more): more of the big sizes, each kind in turn, till
        // there are four.
        var measuredOn = new Wanted("fourth world Clark-Evans' R is measured on", tries: 8);
        int more = 0;
        foreach (WorldChoice c in tested.Rerolls().Skip(Sizes.Length))
        {
            if (lived.Count(m => !double.IsNaN(m.R)) >= 4 || !measuredOn.Again) break;
            foreach (int x in Make(c, kinds[more % kinds.Count].Type, more % 2 == 0 ? 32 : 64)) yield return x;
            more++;
            if (lived.Count(m => !double.IsNaN(m.R)) >= 4) measuredOn.Have();
            else measuredOn.Lacked(made.Tag);
        }
        Judge(lived, never);
    }

    static void Print(World m) =>
        GD.Print($"siting | {m.Tag} | {(m.Inhabited ? "inhabited" : "never inhabited")} | built {m.BuildMs / 1000:F1} s | {m.Places} places, {m.Settlements} settlements " +
                 $"({m.Towns} towns, {m.Hamlets} hamlets), {m.Wild} wild | R {m.R:F2} | zones {m.ZoneShare:P0} of {m.DryKm2:F0} km² dry | minor near " +
                 $"{(m.Minor == 0 ? "n/a" : $"{m.MinorNear / (double)m.Minor:P0}")} of {m.Minor} | civil out of zones {m.CivilOut.Count}/{m.Civil} (typed {m.TypedOut.Count}), wild in {m.WildIn.Count}/{m.Wild} | town nn " +
                 $"{Median(m.TownNn):F0} m, village nn {Median(m.VillageNn):F0} m, under 0.75 footprints {m.Crowded.Count} | majors {m.Majors}, satellites " +
                 $"{m.Satellites}, gap median {Median(m.SatGaps):F0} m, out of ring {m.OutOfRing.Count}, count out {m.BadCount.Count}, hamlets unnamed " +
                 $"{m.Unnamed.Count} | never stood: {m.Unseated} | roads: grade median {Median(m.Grades) * 100:F1}%, loops {m.Loops}, unrouted {m.Unrouted}, alone {m.Alone} of {m.Served}");

    void Judge(List<World> lived, List<World> never)
    {
        // Zones are measured on the worlds with settlements to hold them (a world people lived on may have rolled none).
        var settled = lived.Where(m => m.Settlements > 0).ToList();
        // (By area: a big world's land counts for more than a small one's.)
        double pooledDry = settled.Sum(m => m.DryKm2), pooledZone = settled.Sum(m => m.ZoneKm2);
        double zones = pooledDry == 0 ? 0 : pooledZone / pooledDry;
        var rs = lived.Where(m => !double.IsNaN(m.R)).Select(m => m.R).ToList();
        // Clark-Evans pooled: every settlement's distance to its nearest over what it would be were they spread at random, summed.
        double pooledR = lived.Sum(m => m.NnSum) / lived.Sum(m => m.NnRandom);
        // A world's own R means something where its standard error (Clark-Evans: 0.5227 / sqrt n) puts 95% of its R within half the
        // band's width (0.175) of where it lies.
        int least = (int)Math.Ceiling(Math.Pow(1.96 * 0.5227 / 0.175, 2));
        var counted = lived.Where(m => m.Settlements >= least).ToList();
        int minor = lived.Sum(m => m.Minor), near = lived.Sum(m => m.MinorNear);
        double nearShare = minor == 0 ? 0 : near / (double)minor;
        var towns = lived.SelectMany(m => m.TownNn).ToList();
        var villages = lived.SelectMany(m => m.VillageNn).ToList();
        var grades = lived.SelectMany(m => m.Grades).ToList();
        double buildMs = lived.Concat(never).Sum(m => m.BuildMs);
        GD.Print($"siting | pooled over {lived.Count} inhabited worlds ({never.Count} never inhabited) | R pooled {pooledR:F2}, by world {string.Join(", ", rs.Select(r => r.ToString("F2")))} | " +
                 $"zones {zones:P1} | minor near {nearShare:P0} ({near}/{minor}) | town nn median {Median(towns):F0} m ({towns.Count}), village {Median(villages):F0} m ({villages.Count}) | " +
                 $"satellites {lived.Sum(m => m.Satellites)} to {lived.Sum(m => m.Majors)} majors, gap median {Median(lived.SelectMany(m => m.SatGaps).ToList()):F0} m | grade median " +
                 $"{Median(grades) * 100:F1}% | build {buildMs / 1000:F1} s");
        string Worst(Func<World, IEnumerable<string>> of) => string.Join("; ", lived.SelectMany(m => of(m).Select(s => $"{s} on {m.Tag}")).Take(4));

        Check(rs.Count >= 4 && pooledR is >= 0.45 and <= 0.8 && counted.All(m => m.R is >= 0.45 and <= 0.8),
            $"L38 settlements clump: Clark-Evans R 0.45 to 0.8 pooled over the inhabited worlds ({pooledR:F2} over {lived.Sum(m => m.Settlements)} settlements on {rs.Count} worlds), " +
            $"and on each of {least} settlements or more, where its standard error puts 95% of its R within 0.175 ({string.Join(", ", counted.Select(m => $"{m.R:F2} of {m.Settlements}"))})");
        Check(settled.Count >= 4 && zones is >= 0.25 and <= 0.30,
            $"L38 settlement zones hold 25 to 30% of the dry land pooled ({zones:P1} over {settled.Count} worlds with settlements: " +
            $"{string.Join(", ", settled.Select(m => m.ZoneShare.ToString("P0")))})");
        Check(minor > 0 && nearShare is >= 0.75 and <= 0.85,
            $"L38 75 to 85% of the civil minor places stand within 1.5 km of a settlement ({nearShare:P0}, {near} of {minor} on {lived.Count} worlds)");
        // On every world, lived on or not: a world nobody lived on has no zone, so nothing civil.
        var all = lived.Concat(never).ToList();
        int civil = all.Sum(m => m.Civil), civilOut = all.Sum(m => m.CivilOut.Count), typedOut = all.Sum(m => m.TypedOut.Count);
        Check(civil > 0 && civilOut == 0,
            $"L38 no civil place the plan sets down stands outside a settlement zone, on any world lived on or not ({civilOut} of {civil}" +
            $"{(civilOut > 0 ? ": " + string.Join("; ", all.SelectMany(m => m.CivilOut.Select(s => $"{s} on {m.Tag}")).Take(4)) : "")}; typed places, sited by their own rule, " +
            $"{typedOut} out{(typedOut > 0 ? ": " + string.Join("; ", all.SelectMany(m => m.TypedOut.Select(s => $"{s} on {m.Tag}")).Take(4)) : "")})");
        int wild = all.Sum(m => m.Wild), wildIn = all.Sum(m => m.WildIn.Count);
        Check(wild > 0 && wildIn == 0,
            $"L38 no wild place (a wreck, an alien or Precursor place, one that breaks from the theme) stands in a settlement zone ({wildIn} of {wild}" +
            $"{(wildIn > 0 ? ": " + string.Join("; ", all.SelectMany(m => m.WildIn.Select(s => $"{s} on {m.Tag}")).Take(4)) : "")})");
        int crowded = lived.Sum(m => m.Crowded.Count);
        Check(towns.Count > 0 && villages.Count > 0 && crowded == 0 && Median(towns) is >= 700 and <= 1300 && Median(villages) is >= 400 and <= 1000,
            $"L39 neighbouring settlements in a zone stand at least 0.75 footprints apart ({crowded} nearer{(crowded > 0 ? ": " + Worst(m => m.Crowded) : "")}); the median town " +
            $"in a zone is 0.7 to 1.3 km from the next ({Median(towns):F0} m over {towns.Count}), village 0.4 to 1 km ({Median(villages):F0} m over {villages.Count})");
        int majors = lived.Sum(m => m.Majors), badCount = lived.Sum(m => m.BadCount.Count), outRing = lived.Sum(m => m.OutOfRing.Count), unnamed = lived.Sum(m => m.Unnamed.Count);
        int satellites = lived.Sum(m => m.Satellites);
        Check(majors > 0 && badCount == 0,
            $"L40 every major place has 2 to 10 satellites ({badCount} of {majors} not{(badCount > 0 ? ": " + Worst(m => m.BadCount) : "")})");
        Check(satellites > 0 && outRing == 0,
            $"L40 each satellite stands 100 to 500 m from its seat's edge, further for a big seat, where its seat stood ({outRing} of {satellites} not" +
            $"{(outRing > 0 ? ": " + Worst(m => m.OutOfRing) : "")})");
        int named = lived.Sum(m => m.Villages);
        Check(named > 0 && unnamed == 0, $"L40 every village names its seat, a hamlet its town ({unnamed} of {named} not{(unnamed > 0 ? ": " + Worst(m => m.Unnamed) : "")})");
        // L43: a tree plus a few loops, grade median 6% (pooled); each town and the port joins the nearest two before it, so a loop on
        // every world of three of them or more.
        int loopless = lived.Count(m => m.Loops == 0 && m.Hubs >= 3), served = lived.Sum(m => m.Served), alone = lived.Sum(m => m.Alone);
        Check(grades.Count > 0 && Median(grades) <= 0.06 && loopless == 0 && alone * 20 <= served,
            $"L43 the roads still keep their rules: deck grade median at most 6% ({Median(grades) * 100:F1}%), loops on every world of three towns and ports or more " +
            $"({loopless} without), no more than one in 20 of the places they serve left alone ({alone} of {served})");
    }

    /// <summary>One place a place: a typed place's parts once (its anchor), a city's lots never (the city counts once, as a settlement), nothing buried.</summary>
    static bool One(PoiSite p) => (p.Whole == null || p.Whole.Anchor == p) && p.Siting != "city" && p.Buried == null;

    static World Measure(PlanetWorld w, PoiLibrary lib, string tag, double buildMs)
    {
        var m = new World { Tag = tag, Inhabited = w.Profile is { Inhabited: true }, BuildMs = buildMs };
        RegionPlan plan = w.Infra.RegionPlan ?? w.Pois.FirstOrDefault(p => p.Plan != null)?.Plan;
        double W = w.Map.WidthMeters, H = w.Map.HeightMeters;
        double Dist(double ax, double az, double bx, double bz)
        {
            double dx = Math.Abs(ax - bx), dz = Math.Abs(az - bz);
            dx = Math.Min(dx, W - dx);
            dz = Math.Min(dz, H - dz);
            return Math.Sqrt(dx * dx + dz * dz);
        }
        // The dry land the planner may use (inside its margin), on a 512-column raster of the bare ground.
        var bare = new PlanetTerrainSource(w.Map, bare: true);
        const double Margin = 420;
        int nx = 512, nz = (int)Math.Round(nx * H / W);
        double cell = W / nx;
        var zonesList = plan?.Regions.Where(r => r.Kind == RegionKind.Zone).ToList() ?? new List<Region>();
        var dry = new bool[nx * nz];
        var zoned = new bool[nx * nz];
        Parallel.For(0, nz, j =>
        {
            for (int i = 0; i < nx; i++)
            {
                double x = (i + 0.5) * cell, z = (j + 0.5) * cell;
                if (x < Margin || x > W - Margin || z < Margin || z > H - Margin) continue;
                if (bare.Wet(bare.Sampler.Sample(x, z, 2), 2.5f)) continue;
                dry[j * nx + i] = true;
                zoned[j * nx + i] = zonesList.Any(r => Dist(r.X, r.Z, x, z) <= r.Radius);
            }
        });
        m.DryCells = dry.Count(d => d);
        m.ZoneCells = zoned.Count(d => d);
        m.DryKm2 = m.DryCells * cell * cell / 1e6;
        m.ZoneKm2 = m.ZoneCells * cell * cell / 1e6;

        var one = w.Pois.Where(One).ToList();
        m.Places = one.Count;
        m.Unseated = plan == null ? "" : string.Join(", ", plan.Places.Where(p => p.Seated == null).GroupBy(p => (p.Role, p.Family)).Select(g => $"{g.Count()} {g.Key.Role} {g.Key.Family}"));
        Region RegionOf(PoiSite p) => p.Planned is { Region: >= 0 } pl && plan != null ? plan.Regions[pl.Region] : null;
        string Kind(PoiSite p) => p.Planned?.Role switch
        {
            "hub" => RegionOf(p)?.Kind == RegionKind.Town ? "town" : "hamlet",
            "shanty" => "shanty",
            "port" => "port",
            _ when p.Family.Tags.Contains("settlement") => "settlement",
            _ => "minor",
        };
        // A place's reach from its middle, as the plan has it (a hub's street grid, else its family's ground: PoiLibrary.Reach); its middle,
        // a typed place's the whole of it.
        double Rad(PoiSite p) => p.Planned?.Reach ?? Math.Max(p.Stamp.MaxX - p.Stamp.MinX, p.Stamp.MaxZ - p.Stamp.MinZ) * 0.5;
        (double X, double Z) Mid(PoiSite p) => p.Whole != null ? (p.Whole.X, p.Whole.Z) : p.Center;
        var settle = one.Where(p => Kind(p) is "town" or "hamlet" or "shanty" or "settlement").Select(p => (X: Mid(p).X, Z: Mid(p).Z, R: Rad(p), Kind: Kind(p), Site: p)).ToList();
        if (w.Infra.City is { Sites.Count: > 0 } city) settle.Add((city.CenterX, city.CenterZ, city.Radius, "city", null));
        m.Settlements = settle.Count;
        m.Towns = settle.Count(s => s.Kind == "town");
        // (The highways' nodes: the towns and the main port.)
        m.Hubs = m.Towns + one.Count(p => p.Planned is { Primary: true });
        m.Hamlets = settle.Count(s => s.Kind == "hamlet");
        double land = m.DryKm2 * 1e6;
        if (settle.Count >= 3)
        {
            m.NnSum = settle.Sum(a => settle.Where(b => b != a).Min(b => Dist(a.X, a.Z, b.X, b.Z)));
            m.NnRandom = settle.Count * 0.5 / Math.Sqrt(settle.Count / land);
            m.R = m.NnSum / m.NnRandom;
        }
        // Civil places the plan set down: not wild (a wreck, an alien or Precursor place), not one of the share that breaks from the theme.
        bool Wild(PoiSite p) => WorldProfile.Unbuilt(p.Family) || p.Planned?.Breaks == true;
        var minor = one.Where(p => Kind(p) == "minor" && !Wild(p)).ToList();
        m.Minor = minor.Count;
        m.MinorNear = minor.Count(p => settle.Any(s => Dist(s.X, s.Z, Mid(p).X, Mid(p).Z) <= 1500));

        Region ZoneOf(double x, double z) => zonesList.Where(r => Dist(r.X, r.Z, x, z) <= r.Radius).OrderBy(r => Dist(r.X, r.Z, x, z)).FirstOrDefault();
        foreach (PoiSite p in one.Where(p => p.Planned != null))
        {
            bool inZone = ZoneOf(Mid(p).X, Mid(p).Z) != null;
            if (Wild(p))
            {
                m.Wild++;
                if (inZone) m.WildIn.Add($"{p.Family.Id} ({p.Planned.Role})");
                continue;
            }
            m.Civil++;
            // A typed place (an airport, a spaceport) is sited by its own rule over the whole world's ground (PoiSiting.Types), counted apart.
            if (!inZone) (p.Whole != null ? m.TypedOut : m.CivilOut).Add($"{p.Family.Id} ({p.Planned.Role})");
        }

        // L39: each settlement's nearest in its own zone, against their footprints; towns to towns, villages to villages.
        foreach (var s in settle)
        {
            Region zone = ZoneOf(s.X, s.Z);
            var mates = settle.Where(o => o != s && zone != null && ZoneOf(o.X, o.Z) == zone).ToList();
            if (mates.Count == 0) continue;
            var near = mates.OrderBy(o => Dist(s.X, s.Z, o.X, o.Z)).First();
            double d = Dist(s.X, s.Z, near.X, near.Z);
            if (d < 0.75 * (s.R + near.R)) m.Crowded.Add($"{s.Kind} {d:F0} m from a {near.Kind} ({(s.R + near.R) * 2 / 2:F0} m footprint)");
            var towns = mates.Where(o => o.Kind == "town").ToList();
            if (s.Kind == "town" && towns.Count > 0) m.TownNn.Add(towns.Min(o => Dist(s.X, s.Z, o.X, o.Z)));
            var villages = mates.Where(o => o.Kind is "hamlet" or "shanty").ToList();
            if (s.Kind is "hamlet" or "shanty" && villages.Count > 0) m.VillageNn.Add(villages.Min(o => Dist(s.X, s.Z, o.X, o.Z)));
        }

        // L40: a major place (a town, or a port that stands on its own: a port by a town is its satellite) has as satellites those that
        // name it; each one's edge 100 to 500 m from the seat's (further for a big seat), where the seat stood; but a typed satellite's,
        // sited by its own rule.
        foreach (PoiSite seat in one.Where(p => Kind(p) == "town" || Kind(p) == "port" && p.Planned.Serves < 0))
        {
            m.Majors++;
            var sats = one.Where(q => q != seat && q.Planned != null && q.Planned.Serves == seat.Planned.Index).ToList();
            if (sats.Count is < 2 or > 10) m.BadCount.Add($"{seat.Family.Id} ({Kind(seat)}) with {sats.Count}");
            // (A typed satellite is sited by its own rule over the whole world's ground: its ring isn't the plan's to keep.)
            foreach (PoiSite q in sats.Where(q => q.Whole == null))
            {
                m.Satellites++;
                double d = Dist(Mid(seat).X, Mid(seat).Z, Mid(q).X, Mid(q).Z);
                m.SatGaps.Add(d - Rad(seat) - Rad(q));
                var (lo, hi) = RegionPlan.Ring(Rad(seat), Rad(q));
                if (d < lo || d > hi) m.OutOfRing.Add($"{q.Family.Id} {d - Rad(seat) - Rad(q):F0} m off its {Kind(seat)}'s edge (ring {lo - Rad(seat) - Rad(q):F0} to {hi - Rad(seat) - Rad(q):F0})");
            }
        }
        // A village (a hamlet, a shanty town) names its seat, one that stood; a hamlet's is a town.
        foreach (PoiSite h in one.Where(p => Kind(p) is "hamlet" or "shanty"))
        {
            m.Villages++;
            if (h.Planned.Serves < 0 || plan.Places[h.Planned.Serves] is var seat && (seat.Seated == null
                || Kind(h) == "hamlet" && (seat.Region < 0 || plan.Regions[seat.Region].Kind != RegionKind.Town)))
                m.Unnamed.Add($"{h.Family.Id} ({Kind(h)}) at {h.Center.X:F0}, {h.Center.Z:F0}");
        }

        // L43: the roads.
        m.Unrouted = w.Infra.Unrouted;
        m.Served = w.Infra.Places.Count;
        m.Alone = w.Infra.Isolated.Count;
        // (A road wholly in a blast hole keeps its place in the list with nothing left of it.)
        var roads = w.Infra.Routes.Where(r => r.Kind != RouteKind.Rail && r.X.Length > 0).ToList();
        foreach (InfraRoute r in roads)
            for (int k = 0; k + 5 < r.X.Length; k += 5)
            {
                double run = Math.Sqrt(Math.Pow(r.X[k + 5] - r.X[k], 2) + Math.Pow(r.Z[k + 5] - r.Z[k], 2));
                if (run >= 1) m.Grades.Add(Math.Abs(r.Y[k + 5] - r.Y[k]) / run);
            }
        if (roads.Count > 0)
        {
            // Route ends snapped to 40 m nodes: the network's loops are its edges less its nodes, plus its parts.
            var nodes = new Dictionary<(long, long), int>();
            int Node(double x, double z) => nodes.TryGetValue(((long)(x / 40), (long)(z / 40)), out int i) ? i : nodes[((long)(x / 40), (long)(z / 40))] = nodes.Count;
            var edges = roads.Select(r => (Node(r.X[0], r.Z[0]), Node(r.X[^1], r.Z[^1]))).ToList();
            var parent = Enumerable.Range(0, nodes.Count).ToArray();
            int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);
            foreach (var (a, b) in edges) parent[Find(a)] = Find(b);
            m.Loops = edges.Count - nodes.Count + Enumerable.Range(0, nodes.Count).Select(Find).Distinct().Count();
        }
        return m;
    }


    static double Round(double v) => Math.Round(v, 1);

    /// <summary>A world dumped for siting_maps.py: its places, plan, zones, roads, ruins, city and rivers, and a raster of its bare ground.</summary>
    static void Dump(PlanetWorld w, PoiLibrary lib, string stem)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stem));
        var bare = new PlanetTerrainSource(w.Map, bare: true);
        double W = w.Map.WidthMeters, H = w.Map.HeightMeters;
        int nx = 1024, nz = (int)Math.Round(nx * H / W);
        double cell = W / nx;
        var height = new float[nx * nz];
        var wet = new byte[nx * nz];
        Parallel.For(0, nz, j =>
        {
            for (int i = 0; i < nx; i++)
            {
                GroundSample g = bare.Sampler.Sample((i + 0.5) * cell, (j + 0.5) * cell, 2);
                height[j * nx + i] = g.Height;
                wet[j * nx + i] = (byte)(g.InRiver ? 2 : bare.Wet(g, 2.5f) ? 1 : 0);
            }
        });
        using (var f = new BinaryWriter(File.Create(stem + ".bin")))
        {
            foreach (float h in height) f.Write(h);
            f.Write(wet);
        }
        var pois = w.Pois.ToList();
        RegionPlan plan = w.Infra.RegionPlan ?? pois.FirstOrDefault(p => p.Plan != null)?.Plan;
        var places = pois.Select((p, i) => (object)new Dictionary<string, object>
        {
            ["i"] = i, ["family"] = p.Family?.Id, ["tags"] = p.Family?.Tags ?? new List<string>(), ["siting"] = p.Siting, ["x"] = Round(p.Center.X), ["z"] = Round(p.Center.Z),
            ["x0"] = p.Stamp.MinX, ["z0"] = p.Stamp.MinZ, ["x1"] = p.Stamp.MaxX, ["z1"] = p.Stamp.MaxZ, ["role"] = p.Planned?.Role, ["region"] = p.Planned?.Region ?? -1,
            ["serves"] = p.Planned?.Serves ?? -1, ["px"] = p.Planned?.X ?? p.Center.X, ["pz"] = p.Planned?.Z ?? p.Center.Z, ["breaks"] = p.Planned?.Breaks ?? false, ["whole"] = p.Whole != null ? pois.IndexOf(p.Whole.Anchor) : -1, ["buried"] = p.Buried != null,
        }).ToList();
        var regions = plan?.Regions.Select(r => (object)new Dictionary<string, object> { ["i"] = r.Index, ["kind"] = r.Kind.ToString(), ["x"] = Round(r.X), ["z"] = Round(r.Z), ["r"] = r.Radius, ["town"] = r.Town }).ToList()
                      ?? new List<object>();
        var routes = w.Infra.Routes.Select(r => (object)new Dictionary<string, object>
        {
            ["kind"] = r.Kind.ToString(), ["x"] = r.X.Where((_, k) => k % 5 == 0).Select(v => Round(Mathx.WrapX(v, W))).ToList(),
            ["z"] = r.Z.Where((_, k) => k % 5 == 0).Select(v => Round(Mathx.Wrap(v, H))).ToList(),
        }).ToList();
        var ruins = w.Infra.Ruins.Select(r => (object)new Dictionary<string, object> { ["x"] = Round(r.Center.X), ["z"] = Round(r.Center.Z) }).ToList();
        var city = w.Infra.City is { Sites.Count: > 0 } c ? new Dictionary<string, object> { ["x"] = Round(c.CenterX), ["z"] = Round(c.CenterZ), ["r"] = Round(c.Radius) } : null;
        var doc = new Dictionary<string, object>
        {
            ["seed"] = w.Spec.Seed.ToString(), ["archetype"] = w.Spec.Archetype.ToString(), ["variant"] = w.Map.Def.VariantName, ["widthKm"] = w.Spec.WidthKm, ["heightKm"] = w.Spec.HeightKm,
            ["inhabited"] = w.Profile?.Inhabited ?? false, ["landing"] = new[] { Round(w.Landing.X), Round(w.Landing.Y) },
            ["raster"] = new Dictionary<string, object> { ["nx"] = nx, ["nz"] = nz, ["cell"] = cell },
            ["places"] = places, ["regions"] = regions, ["routes"] = routes, ["ruins"] = ruins, ["city"] = city,
        };
        File.WriteAllText(stem + ".json", JsonSerializer.Serialize(doc));
    }
}

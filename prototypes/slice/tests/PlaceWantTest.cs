using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using GalHack.Terrain;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The places a world's set wants (root-fix task T2.6, slice 2a; <see cref="Requirements.Places"/>), on the run's start and one more
/// world of its kind, each built as the game builds it, once without its wants and once with them:
/// (f1) every want stands as asked: its family, its type, variant, state, holders and temper, inside its band round the landing site;
/// a typed want is a hub like a rolled one of its type, the world's road to its gate.
/// (f2) wanting a place changes no draw: the world's layer roll and its region plan are the same with the wants and without, and
/// every job of the plan is set down as it was, but the want's chain: those a want displaces within the reach of their seat's search,
/// those they displace in turn, and what is planned round either (<see cref="Unchained"/>). What is planned after the places (the city, the roads, the strikes, the ruins) reacts to a want as to any
/// place, so it is not held to stand as it stood: a city keeps clear of a spaceport, wanted or rolled (one generator).
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceWantTest.tscn
/// </summary>
public partial class PlaceWantTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Random _rolls = Rolls.From(WorldChoice.Tested.Seed ^ 0x9A47u);

    public override void _Ready()
    {
        Backstop.Limit(10);
        ProcessPhysicsPriority = 100;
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

    T Pick<T>(IReadOnlyList<T> from) => from[_rolls.Next(from.Count)];

    /// <summary>
    /// Wants of the run's rolls: an airfield as an airstrip; a place that keeps no people, left as it is, held by someone;
    /// and a settlement, lived in, of a temper; each from a band of its own.
    /// </summary>
    PlaceWant[] Wants(PoiLibrary lib)
    {
        List<FamilyDef> lone = PlaceSeat.Seatable();
        // (The smallest airfield: a typed place that wants more ground than the world has is no place it can hold, and fails the build.)
        FamilyDef typed = lib.Families.First(f => f.Id == "airfield");
        FamilyDef held = Pick(lone.Where(f => OccupancyLayer.Applies(f, PoiState.Abandoned) && f.StateWeights[(int)PoiState.Abandoned] > 0f).ToList());
        FamilyDef settled = Pick(lone.Where(f => f.Tags.Contains("settlement")).ToList());
        Occupant[] holders = { Occupant.Gang, Occupant.Squatters, Occupant.Scavengers, Occupant.Nesters, Occupant.Empty };
        float From() => 700f + 100f * _rolls.Next(14);
        return new[]
        {
            // (The typed want asks no band: its seat is searched round points 2 km out, nearest the landing site first, and its
            // anchor may stand nearer than that by the lie of the ground, which nothing before the build tells. The bands are held
            // by the other two.)
            new PlaceWant(typed.Id) { Type = typed.Types[^1] },
            new PlaceWant(held.Id) { Variant = _rolls.Next(held.Variants.Count), State = PoiState.Abandoned, Occupancy = new OccupancyRoll(Pick(holders)), From = From() },
            new PlaceWant(settled.Id) { Variant = _rolls.Next(settled.Variants.Count), State = PoiState.Active, Mood = Pick(Enum.GetValues<Mood>()), From = From(), To = 4000f },
        };
    }

    IEnumerable<int> Scenario()
    {
        PoiCatalog catalog = Slice.Surface.SurfaceZone.PoiCatalog;
        PoiLibrary lib = catalog.Library;
        int asked = 0, stood = 0, typed = 0, roads = 0, sameRolls = 0, samePlans = 0, jobs = 0, jobsKept = 0, worlds = 0;
        var missed = new List<string>();
        var moved = new List<string>();
        // Two worlds with ground for their wants, as each world says before it is built: a typed place (the airfield) stands only on a
        // world people lived on, who lay the roads to it (PoiSiting.SeatWanted), so a world nobody lived on is passed over unbuilt.
        // None in the fresh starts is the set-up's miss, said once, and the scene stops there.
        WorldChoice tested = WorldChoice.Tested;
        int tried = 0;
        foreach (WorldChoice world in tested.Having($"world people lived on (the ground a typed want needs) among the rerolls of {tested}",
                     place => PlanetWorld.ProfileOf(place.Body.Spec, place.Context(tested.Force)).Inhabited).Take(2))
        {
            tried++;
            PlaceWant[] wants = Wants(lib);
            StartPlace bare = (world with { Places = null }).Place(), wanting = (world with { Places = wants }).Place();
            PlanetWorld with = null;
            // (A world that said it had the ground and still holds none fails its wants by name: never passed over.)
            try { with = PlanetWorld.Build(wanting.Body.Spec, catalog, wanting.Context(world.Force)); }
            catch (PoiSiting.PlaceWantUnmet e) { asked += wants.Length; missed.Add(e.Message); }
            yield return 0;
            if (with == null) continue;
            PlanetWorld without = PlanetWorld.Build(bare.Body.Spec, catalog, bare.Context(world.Force));
            yield return 0;
            worlds++;
            GD.Print($"-- {world}, {KindOf(with.Spec)}: wanting {string.Join("; ", wants.Select(w => w.ToString()))} --");

            // (f1) Each want stands as asked.
            var wanted = new List<PoiSite>();
            foreach (PlaceWant want in wants)
            {
                asked++;
                PoiSite site = with.Pois.FirstOrDefault(s => s.Planned == null && s.Family.Id == want.Family && (s.Whole == null || s.Whole.Anchor == s) && !wanted.Contains(s));
                string why = site == null ? "none stands" : Unlike(want, site, with);
                if (why == null) { stood++; wanted.Add(site); }
                else missed.Add($"{want} on {world}: {why}");
                if (site?.Whole == null) continue;
                typed++;
                if (with.Infra.Routes.Any(r => r.From == site || r.To == site)) roads++;
                else missed.Add($"{want} on {world}: no road to its gate ({with.Infra.Routes.Count} routes, {with.Infra.Unrouted} links unrouted, {with.Infra.SeaSeparated} over the sea, {with.Infra.PlannedRoutes.Count(r => r.A == site || r.B == site)} planned to it, {(with.Infra.Places.Contains(site) ? "joined" : "not")} in the network's places)");
            }

            // (f2) The roll and the plan drew the same, and the plan's jobs were set down as they were but where a want (every place no plan
            // set down, as asked or not) or a job it displaced was in reach of their seat's search.
            if (without.Layers?.ToString() == with.Layers?.ToString() && Facts(without.Layers) == Facts(with.Layers)) sameRolls++;
            else moved.Add($"{world}: the roll {without.Layers} [{Facts(without.Layers)}] became {with.Layers} [{Facts(with.Layers)}]");
            if (PlanOf(without) is { } before && PlanOf(with) is { } after)
            {
                var (planOut, jobsOut) = Unchained(before, after, with);
                if (planOut.Count == 0) samePlans++;
                jobs += before.Places.Count;
                jobsKept += before.Places.Count - jobsOut.Count;
                foreach (PlannedPlace p in planOut.Take(Math.Max(0, 12 - moved.Count)))
                    moved.Add($"{world}: the plan's {Entry(p)} became {(after.Places.FirstOrDefault(q => q.Seed == p.Seed) is { } q ? Entry(q) : "nothing")}, out of the want's chain");
                foreach (PlannedPlace p in jobsOut.Take(Math.Max(0, 12 - moved.Count)))
                    moved.Add($"{world}: the plan's {p.Family} ({p.Role}) stood {Seated(p)}, now {Seated(after.Places.First(q => q.Seed == p.Seed))}, out of the want's chain");
            }
            else if (PlanOf(without) != PlanOf(with)) moved.Add($"{world}: a plan on one build, none on the other");
            yield return 0;
        }
        if (tried == 0) yield break; // the set-up's miss, said once (WorldChoice.Having)
        foreach (string m in missed.Concat(moved)) GD.Print($"      {m}");
        Check(asked > 0 && stood == asked, $"(f1) every want stands as asked (family, type, variant, state, holders, temper, band): {stood} of {asked} on {worlds} worlds");
        Check(typed > 0 && roads == typed, $"(f1) a typed want is a hub like a rolled one: the world's road comes to its gate on {roads} of {typed}");

        Check(sameRolls == worlds, $"(f2) wanting places changes no draw of the roll: {sameRolls} of {worlds} worlds rolled the same layers and facts");
        Check(samePlans == worlds, $"(f2) nor of the region plan: {samePlans} of {worlds} plans the same, place for place, but the want's chain (what a want displaced, what that displaced in turn, and what is planned round either)");
        Check(jobs > 0 && jobsKept == jobs, $"(f2) every job of the plan is set down as it was, but those displaced in a want's reach: {jobsKept} of {jobs}");
        yield return 0;
    }

    /// <summary>Why a site isn't the want, or null.</summary>
    static string Unlike(PlaceWant want, PoiSite site, PlanetWorld w)
    {
        double d = Away(site, w);
        if (d < (want.From ?? 0f) - 1 || d > want.To + 1) return $"its middle {d:F0} m from the landing site, out of its band";
        if (want.State is PoiState state && site.State != state) return $"{site.State}, not {state}";
        if (want.Type != null && site.Whole?.Sketch.Type.Id != want.Type) return $"a {site.Whole?.Sketch.Type.Id ?? "plain place"}, not a {want.Type}";
        if (site.Whole != null) return null;
        if (want.Variant is int v && site.Layout.Variant != site.Family.Variants[v]) return $"variant {site.Family.Variants.IndexOf(site.Layout.Variant)}, not {v}";
        if (want.Occupancy is { } occ && site.Occupancy?.Main != occ.Main) return $"held by {site.Occupancy?.ToString() ?? "whoever rolled"}, not {occ}";
        if (want.Mood is Mood mood && site.Make() is { } inst && inst.Mood != mood) return $"{inst.Mood}, not {mood}";
        return null;
    }

    static double Away(PoiSite s, PlanetWorld w) => Dist(s.Center.X, s.Center.Z, w.Landing.X, w.Landing.Y, w);
    /// <summary>Where a job of the plan stood (family, corner, state), or "nowhere".</summary>
    static string Seated(PlannedPlace job) => job.Seated is PoiSite s ? Print(s) : "nowhere";

    /// <summary>A place's ground (a typed place's, its whole graded ground): its middle and its reach.</summary>
    static TerrainStamp Ground(PoiSite s) => s.Whole?.Stamp ?? s.Stamp;
    static (double X, double Z) Mid(PoiSite s) => ((Ground(s).MinX + Ground(s).MaxX) * 0.5, (Ground(s).MinZ + Ground(s).MaxZ) * 0.5);
    static double Reach(PoiSite s) => Math.Max(Ground(s).ReachX, Ground(s).ReachZ);

    static RegionPlan PlanOf(PlanetWorld w) => w.Pois.Select(s => s.Plan).FirstOrDefault(p => p != null);

    static double Dist(double x0, double z0, double x1, double z1, PlanetWorld w)
    {
        double dx = Mathx.WrapDelta(x1 - x0, w.Map.WidthMeters), dz = Mathx.WrapDelta(z1 - z0, w.Map.HeightMeters);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    static string Print(PoiSite s) => $"{s.Family.Id}@{s.Origin.X},{s.Origin.Y},{s.Origin.Z}:{s.State}";

    static string Facts(WorldRoll roll) => roll == null ? "" : string.Join(",", roll.Facts.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));

    /// <summary>A place of a region plan: family, spot, role, whether it breaks the pattern.</summary>
    static string Entry(PlannedPlace p) => $"{p.Family}@{p.X:F1},{p.Z:F1}:{p.Role}{(p.Breaks ? "!" : "")}";

    /// <summary>
    /// The places of the plan without the wants that changed out of the want's chain: those planned otherwise (or not at all, or new),
    /// and those set down otherwise. Each place is known by its own draws (<see cref="PlannedPlace.Seed"/>). The chain: a place whose
    /// seat (as it stood without the wants, or the spot the plan asked, where it stood nowhere) lies within what its search could feel
    /// of a want's ground or of a place of the chain as it now stands; one planned round a seat of the chain; one new round a seat a
    /// place of the chain served (standing in for what it lost); or one out in the wild (set furthest from all else) whose nearest
    /// place, in either plan, is of the chain; in turn. (The wants are set down first, before any job of the plan:
    /// the city and the rest come after.)
    /// </summary>
    static (List<PlannedPlace> Plan, List<PlannedPlace> Jobs) Unchained(RegionPlan before, RegionPlan after, PlanetWorld with)
    {
        var was = before.Places.ToDictionary(p => p.Seed);
        var now = after.Places.ToDictionary(p => p.Seed);
        var blockers = with.Pois.TakeWhile(s => s.Planned == null).Where(s => s.Whole == null || s.Whole.Anchor == s).ToList();
        var unlike = was.Keys.Union(now.Keys).Where(s => !(was.TryGetValue(s, out var p) && now.TryGetValue(s, out var q) && Entry(p) == Entry(q) && Seated(p) == Seated(q))).ToList();
        var chain = new HashSet<ulong>();
        // The seats places of the chain served: a place new round one stands in for what it lost.
        var lost = new HashSet<ulong>();
        bool Felt(PlannedPlace p)
        {
            (double x, double z, double reach) = p.Seated is PoiSite s ? (Mid(s).X, Mid(s).Z, Reach(s)) : (p.X, p.Z, 0);
            return blockers.Any(b => Dist(x, z, Mid(b).X, Mid(b).Z, with) < PoiSiting.Felt(Ground(b), reach));
        }
        // Its seat: the place it serves, or the town a hamlet grew by (its region names the town's).
        ulong? SeatOf(PlannedPlace p, RegionPlan plan) => p.Serves >= 0 ? plan.Places[p.Serves].Seed
            : p.Region >= 0 && plan.Regions[p.Region].Town is var t && t >= 0 && t != p.Region ? plan.Places.FirstOrDefault(o => o.Region == t)?.Seed : null;
        // A place out in the wild is set furthest from all else: it feels the nearest place, as either plan has it.
        bool Wild(PlannedPlace p, RegionPlan plan) => p.Serves < 0 && plan.ZoneAt(p.X, p.Z) == null
            && before.Places.Concat(after.Places).Where(o => o.Seed != p.Seed).MinBy(o => Dist(o.X, o.Z, p.X, p.Z, with)) is { } near && chain.Contains(near.Seed);
        for (bool more = true; more;)
        {
            more = false;
            foreach (ulong s in unlike.Where(s => !chain.Contains(s)).ToList())
            {
                PlannedPlace a = was.GetValueOrDefault(s), b = now.GetValueOrDefault(s);
                ulong? seat = a != null ? SeatOf(a, before) : SeatOf(b, after);
                if (!(a != null && Felt(a) || seat is ulong k && (chain.Contains(k) || a == null && lost.Contains(k))
                      || a != null && Wild(a, before) || b != null && Wild(b, after))) continue;
                chain.Add(s);
                if (seat is ulong served) lost.Add(served);
                if (b?.Seated is PoiSite stands) blockers.Add(stands);
                more = true;
            }
        }
        var outside = unlike.Where(s => !chain.Contains(s)).ToList();
        return (outside.Select(s => was.GetValueOrDefault(s) ?? now[s]).ToList(),
                outside.Where(s => was.ContainsKey(s) && now.ContainsKey(s) && Seated(was[s]) != Seated(now[s])).Select(s => was[s]).ToList());
    }

    static string KindOf(PlanetSpec s) =>
        WorldChoice.LayerTypes.FirstOrDefault(t => t.Archetype == s.Archetype && t.Variant == s.Variant).Id ?? s.Archetype.ToString().ToLowerInvariant();
}

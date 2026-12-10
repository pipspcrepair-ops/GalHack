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
/// every job of the plan is set down as it was, but those a want displaces (and those they displace in turn) within the reach of
/// their seat's search. What is planned after the places (the city, the roads, the strikes, the ruins) reacts to a want as to any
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
            new PlaceWant(typed.Id) { Type = typed.Types[^1], From = 2000f },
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
        var unheld = new List<string>();
        // Two worlds that hold their wants: one whose ground holds none (an airstrip on an archipelago) fails its build by name, and the next is tried.
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(6))
        {
            if (worlds == 2) break;
            PlaceWant[] wants = Wants(lib);
            StartPlace bare = (world with { Places = null }).Place(), wanting = (world with { Places = wants }).Place();
            PlanetWorld with = null;
            try { with = PlanetWorld.Build(wanting.Body.Spec, catalog, wanting.Context(world.Force)); }
            catch (InvalidOperationException e) when (e.Message.Contains("and none stands")) { unheld.Add(e.Message); }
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
                else missed.Add($"{want} on {world}: no road to its gate ({with.Infra.Routes.Count} routes, {with.Infra.Unrouted} links unrouted)");
            }

            // (f2) The roll and the plan drew the same, and the plan's jobs were set down as they were but where a want (every place no plan
            // set down, as asked or not) or a job it displaced was in reach of their seat's search.
            if (without.Layers?.ToString() == with.Layers?.ToString() && Facts(without.Layers) == Facts(with.Layers)) sameRolls++;
            else moved.Add($"{world}: the roll {without.Layers} [{Facts(without.Layers)}] became {with.Layers} [{Facts(with.Layers)}]");
            string planWithout = Plan(without), planWith = Plan(with);
            if (planWithout == planWith) samePlans++;
            else moved.Add($"{world}: the plan changed ({planWithout.Length} against {planWith.Length} characters)");
            if (planWithout == planWith && PlanOf(without) is { } before && PlanOf(with) is { } after)
            {
                // (The wants are set down first, before any job of the plan: the city and the rest come after.)
                var blockers = with.Pois.TakeWhile(s => s.Planned == null).Where(s => s.Whole == null || s.Whole.Anchor == s).ToList();
                var unlike = Enumerable.Range(0, before.Places.Count).Where(i => Seated(before.Places[i]) != Seated(after.Places[i])).ToList();
                jobs += before.Places.Count;
                // Displaced in reach of a want, or of a job displaced so: its seat as it stood without the wants (or the spot the plan
                // asked, where it stood nowhere) within what its search could feel.
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (int i in unlike.ToList())
                    {
                        PlannedPlace job = before.Places[i];
                        (double x, double z, double reach) = job.Seated is PoiSite s ? (Mid(s).X, Mid(s).Z, Reach(s)) : (job.X, job.Z, 0);
                        if (!blockers.Any(b => Dist(x, z, Mid(b).X, Mid(b).Z, with) < PoiSiting.Felt(Ground(b), reach))) continue;
                        unlike.Remove(i);
                        if (after.Places[i].Seated is PoiSite now) blockers.Add(now);
                        more = true;
                    }
                }
                jobsKept += before.Places.Count - unlike.Count;
                foreach (int i in unlike.Take(Math.Max(0, 12 - moved.Count)))
                    moved.Add($"{world}: the plan's {before.Places[i].Family} ({before.Places[i].Role}) stood {Seated(before.Places[i])}, now {Seated(after.Places[i])}, out of every want's reach");
            }
            yield return 0;
        }
        foreach (string m in unheld.Concat(missed).Concat(moved)) GD.Print($"      {m}");
        if (worlds < 2) Check(false, $"nothing to test: {unheld.Count} of {unheld.Count + worlds} worlds held no ground for their wants");
        Check(asked > 0 && stood == asked, $"(f1) every want stands as asked (family, type, variant, state, holders, temper, band): {stood} of {asked} on {worlds} worlds");
        Check(typed > 0 && roads == typed, $"(f1) a typed want is a hub like a rolled one: the world's road comes to its gate on {roads} of {typed}");

        Check(sameRolls == worlds, $"(f2) wanting places changes no draw of the roll: {sameRolls} of {worlds} worlds rolled the same layers and facts");
        Check(samePlans == worlds, $"(f2) nor of the region plan: {samePlans} of {worlds} plans the same, place for place");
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

    /// <summary>The world's region plan, place for place: family, spot, role, whether it breaks the pattern.</summary>
    static string Plan(PlanetWorld w) => PlanOf(w) is { } plan
        ? string.Join(";", plan.Places.Select(p => $"{p.Family}@{p.X:F1},{p.Z:F1}:{p.Role}{(p.Breaks ? "!" : "")}"))
        : "";

    static string KindOf(PlanetSpec s) =>
        WorldChoice.LayerTypes.FirstOrDefault(t => t.Archetype == s.Archetype && t.Variant == s.Variant).Id ?? s.Archetype.ToString().ToLowerInvariant();
}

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
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The places a world's set wants (root-fix task T2.6, slice 2a; <see cref="Requirements.Places"/>), on the run's start and one more
/// world of its kind, each built as the game builds it, once without its wants and once with them:
/// (f1) every want stands as asked: its family, its type, variant, state, holders and temper, inside its band round the landing site;
/// a want its own set bars fails the set by name.
/// (f2) wanting a place changes no draw: the world's layer roll and its region plan are the same with the wants and without, and
/// every place set down away from the wants stands where it stood, as it stood.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/PlaceWantTest.tscn
/// </summary>
public partial class PlaceWantTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Random _rolls = Rolls.From(WorldChoice.Tested.Seed ^ 0x9A47u);

    /// <summary>How far round a want a place of the plan may stand elsewhere with the want there (it keeps clear of it, and its retries reach this far), m.</summary>
    const double Displaced = 1000;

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
        int asked = 0, stood = 0, sameRolls = 0, samePlans = 0, away = 0, awayKept = 0, worlds = 0;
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
            }

            // (f2) The roll and the plan drew the same; the places away from the wants (every place no plan set down, as asked or not) stand as they stood.
            if (without.Layers?.ToString() == with.Layers?.ToString() && Facts(without.Layers) == Facts(with.Layers)) sameRolls++;
            else moved.Add($"{world}: the roll {without.Layers} [{Facts(without.Layers)}] became {with.Layers} [{Facts(with.Layers)}]");
            string planWithout = Plan(without), planWith = Plan(with);
            if (planWithout == planWith) samePlans++;
            else moved.Add($"{world}: the plan changed ({planWithout.Length} against {planWith.Length} characters)");
            List<PoiSite> theirs = with.Pois.Where(s => s.Planned == null).ToList();
            var standing = with.Pois.Except(theirs).Select(Print).ToHashSet();
            foreach (PoiSite s in without.Pois.Where(s => Dist(s, theirs, with) > Displaced))
            {
                away++;
                if (standing.Contains(Print(s))) awayKept++;
                else if (moved.Count < 12) moved.Add($"{world}: {s.Family.Id} at {s.Origin.X}, {s.Origin.Z} ({s.State}) is gone or moved, {Dist(s, theirs, with):F0} m from the nearest want");
            }
            yield return 0;
        }
        foreach (string m in unheld.Concat(missed).Concat(moved)) GD.Print($"      {m}");
        if (worlds < 2) Check(false, $"nothing to test: {unheld.Count} of {unheld.Count + worlds} worlds held no ground for their wants");
        Check(asked > 0 && stood == asked, $"(f1) every want stands as asked (family, type, variant, state, holders, temper, band): {stood} of {asked} on {worlds} worlds");

        // A want its own set bars: the set fails by name, the world is never built.
        string barred = null;
        try { _ = (WorldChoice.Tested with { Places = new[] { new PlaceWant("crashed_freighter") } }).Place(); }
        catch (InvalidOperationException e) { barred = e.Message; }
        Check(barred?.Contains("crashed_freighter its ground never holds") == true, $"(f1) a want its set bars fails the set: {barred ?? "it was built"}");

        Check(sameRolls == worlds, $"(f2) wanting places changes no draw of the roll: {sameRolls} of {worlds} worlds rolled the same layers and facts");
        Check(samePlans == worlds, $"(f2) nor of the region plan: {samePlans} of {worlds} plans the same, place for place");
        Check(away > 0 && awayKept == away, $"(f2) every place over {Displaced:F0} m from a want stands where and as it stood: {awayKept} of {away}");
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
    static double Dist(PoiSite a, List<PoiSite> to, PlanetWorld w) => to.Count == 0 ? double.PositiveInfinity : to.Min(b => Dist(a.Origin.X, a.Origin.Z, b.Origin.X, b.Origin.Z, w));

    static double Dist(double x0, double z0, double x1, double z1, PlanetWorld w)
    {
        double dx = Mathx.WrapDelta(x1 - x0, w.Map.WidthMeters), dz = Mathx.WrapDelta(z1 - z0, w.Map.HeightMeters);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    static string Print(PoiSite s) => $"{s.Family.Id}@{s.Origin.X},{s.Origin.Y},{s.Origin.Z}:{s.State}";

    static string Facts(WorldRoll roll) => roll == null ? "" : string.Join(",", roll.Facts.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));

    /// <summary>The world's region plan, place for place: family, spot, role, whether it breaks the pattern.</summary>
    static string Plan(PlanetWorld w) => w.Pois.Select(s => s.Plan).FirstOrDefault(p => p != null) is { } plan
        ? string.Join(";", plan.Places.Select(p => $"{p.Family}@{p.X:F1},{p.Z:F1}:{p.Role}{(p.Breaks ? "!" : "")}"))
        : "";

    static string KindOf(PlanetSpec s) =>
        WorldChoice.LayerTypes.FirstOrDefault(t => t.Archetype == s.Archetype && t.Variant == s.Variant).Id ?? s.Archetype.ToString().ToLowerInvariant();
}

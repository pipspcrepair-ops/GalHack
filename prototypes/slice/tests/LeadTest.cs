using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A place is given its ticks on a worker by its plan (T4.10, the city's long wait: a second for all left the tick waiting up to two for a
/// great tower). Worlds of the run's kind are set down twice from one seed: on one the ticks are asked before anything is laid out, on the
/// other once every place is (a typed place's part is laid out by whichever worker builds it), so an answer that goes by how far a worker
/// has got shows as a difference between two machines would. And those are the ticks the cells it turns out to fill ask, or a hangar gets a
/// shed's.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/LeadTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class LeadTest : Node
{
    const int WatchdogMinutes = 5, Own = 4, MostWorlds = 14, Parts = 12;
    /// <summary>The ticks its plan may give a place under what it turns out to fill: what stands out over a part's box, as a control tower's cab does, is a few hundred cells.</summary>
    const int Over = 2;

    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        WorldChoice run = WorldChoice.Tested;
        GD.Print($"(the run's world: --seed={run.Seed} --type={run.Kind} rolls these worlds again)");
        Backstop.Limit(WatchdogMinutes);
        try { Leads(); }
        catch (Exception e) { Check(false, $"the test threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Leads()
    {
        Random rng = Rolls.Of("the worlds' places");
        int worlds = 0, places = 0, parts = 0, least = int.MaxValue, most = 0;
        var moved = new List<string>();
        var small = new List<string>();
        // (Worlds till enough parts of typed places have been met, an airfield's or a farm's: the run's own kind first, then every kind in turn, as some, barren ones, have none.)
        IEnumerable<(ulong Seed, Archetype Kind, int Variant)> own = Enumerable.Range(0, Own).Select(_ => ((ulong)rng.NextInt64(), WorldChoice.TestedType.Archetype, WorldChoice.TestedType.Variant)),
            others = WorldChoice.Tested.EveryKind().Where(c => c.Archetype != null).Select(c => (c.Seed, c.Archetype.Value, c.Variant));
        foreach (var (seed, kind, variant) in own.Concat(others).Take(MostWorlds))
        {
            if (worlds >= 2 && parts >= Parts) break;
            worlds++;
            List<PoiSite> early = Sites(seed, kind, variant), late = Sites(seed, kind, variant);
            int[] before = early.Select(PoiPlaces.LeadOf).ToArray();
            foreach (PoiSite s in early.Concat(late)) LayOut(s);
            int pending = 0;
            for (int i = 0; i < late.Count; i++)
            {
                PoiSite s = late[i];
                int then = PoiPlaces.LeadOf(early[i]), other = PoiPlaces.LeadOf(s);
                if (then != before[i] || other != before[i]) moved.Add($"{s.Name}: {before[i]} ticks before it is laid out, {then} after, {other} where it was laid out first");
                least = Math.Min(least, other);
                most = Math.Max(most, other);
                if (s.Layout == null) continue;
                int cells = s.Layout.Modules.Sum(m => m.Shape.Occupied.Count);
                if (s.Whole != null) pending++;
                if (PoiPlaces.LeadOf(cells) - other > Over) small.Add($"{s.Name}{(s.Whole != null ? ", a typed place's part" : "")}: {other} ticks for the {s.Filled} cells of its plan, {PoiPlaces.LeadOf(cells)} for the {cells} laid out");
            }
            places += late.Count;
            parts += pending;
            GD.Print($"  (world {seed}, {kind}: {late.Count} places, {pending} of them parts of typed places, {late.Select(PoiPlaces.LeadOf).DefaultIfEmpty().Min()} to {late.Select(PoiPlaces.LeadOf).DefaultIfEmpty().Max()} ticks)");
            if (late.Count != early.Count) Fail($"SET-UP MISS: one seed set down {early.Count} places and then {late.Count}");
        }
        if (parts == 0 || most <= least) Fail($"SET-UP MISS: {worlds} worlds, {places} places, {parts} of them parts of typed places, {least} to {most} ticks: nothing told apart");
        Check(places > 0 && moved.Count == 0,
            $"a place is given its ticks by its plan, whether or not a worker has laid it out yet ({places} places, {parts} parts of typed places, on {worlds} worlds: {least} to {most} ticks{Some(moved)})");
        Check(places > 0 && small.Count == 0,
            $"and by its plan it gets the ticks that what it turns out to fill asks, to two ({places} places, {parts} parts of typed places{Some(small)})");
    }

    static string Some(List<string> of) => of.Count == 0 ? "" : $"; {of.Count} not: " + string.Join("; ", of.Take(4));

    /// <summary>A world's places as its load sets them down, nothing built.</summary>
    static List<PoiSite> Sites(ulong seed, Archetype kind, int variant)
    {
        var build = new PlanetSurface.World.BuildContext();
        PlanetSpec spec = PlanetSpec.Roll(seed, kind, variant);
        WorldMap map = PlanetGenerator.Generate(spec);
        WorldProfile profile = WorldProfile.Roll(spec.Seed, spec.Archetype.ToString());
        LandingSite landing = Landing.Find(map, map.WidthMeters * 0.5, map.HeightMeters * 0.5);
        WorldRoll roll = PoiSiting.LayersOf(WorldChoice.Library, map.Spec, profile, build);
        return PoiSiting.Place(SurfaceZone.PoiCatalog, map, new PlanetTerrainSource(map, bare: true), landing, build, profile.With(roll), roll);
    }

    /// <summary>Lays a place out, as the worker that builds it first does.</summary>
    static void LayOut(PoiSite s)
    {
        if (!s.Pending) return;
        s.Layout = s.Lay();
        s.Lay = null;
    }
}

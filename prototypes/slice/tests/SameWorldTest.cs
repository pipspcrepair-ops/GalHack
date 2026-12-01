using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using GalHack.Testing;
using Planets.Gen;
using PlanetSurface;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;
using Slice.Orbit;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The same seed builds the same world (root-fix task T1.5; ARCHITECTURE.md 4b: storage keeps only the seed and the changes, so
/// a world made again must come out as it was, or its saved changes land on the wrong things). Each pass rolls fresh seeds at its
/// width (<c>--km=16</c>, the default, or 64) and builds a start world as a new game does, the moon its system's thrusters reach and
/// a world of another star, those two as the game makes a body's world. Every world is built twice side by side, and once more
/// alone after all the others in the opposite order (so what was built before, in a run, can't change it either), and printed
/// part by part (<see cref="WorldPrint"/>: its ground, where it lands, where each place is seated to the metre, the city, its lots
/// and grounds, the rest of the infrastructure; and its wild fauna as its seed rolls it).
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/SameWorldTest.tscn [-Extra '--km=64','--worlds=2','--seed=N']
/// (<c>--seed</c> replays the first start world).
/// </summary>
public partial class SameWorldTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        Backstop.Limit(14);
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

    static string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];

    static IEnumerable<int> Wait(Task t)
    {
        while (!t.IsCompleted) yield return 0;
    }

    /// <summary>A world to build again: what it is, how to build it, and its first build's print.</summary>
    sealed record Built(string What, string Replay, Func<PlanetWorld> Build, WorldPrint.Part[] Print);

    /// <summary>A world printed part by part, and the wild fauna its seed rolls (each species: its name, kind, behaviour, body and group).</summary>
    static WorldPrint.Part[] Print(PlanetWorld w)
    {
        GameData data = GameData.Shared;
        var fauna = Wildlife.Bestiary.Roll(data.Wildlife, Wildlife.WorldConditions.Of(w.Spec, data.Rules.Wildlife.Alienness)).Fauna.Species
            .Select(s => $"{s.Name} {s.CommonName} {s.Behaviour} {s.Plan} {s.GroupMin}-{s.GroupMax}").ToList();
        return WorldPrint.Of(w).Append(WorldPrint.Of("fauna", fauna)).ToArray();
    }

    /// <summary>Two prints of one world agree part by part; where they don't, the first thing of each unlike part, as each build has it.</summary>
    static void Same(string what, string how, string replay, WorldPrint.Part[] a, WorldPrint.Part[] b)
    {
        var unlike = a.Zip(b).Where(p => p.First.Hash != p.Second.Hash)
            .Select(p => $"{p.First.Name} [{p.First.Count} / {p.Second.Count}] {WorldPrint.FirstUnlike(p.First, p.Second)}").ToList();
        string sizes = string.Join(", ", a.Where(p => p.Count > 1).Select(p => $"{p.Count} {p.Name}"));
        Check(unlike.Count == 0, $"{what} built {how} comes out the same, part by part{(unlike.Count == 0 ? $" ({sizes})" : $": {string.Join("; ", unlike)} (replay: {replay})")}");
    }

    IEnumerable<int> Scenario()
    {
        int km = int.TryParse(Arg("--km"), out int k) && PlanetSpec.Widths.Contains(k) ? k : 16;
        int worlds = int.TryParse(Arg("--worlds"), out int n) && n > 0 ? n : km >= 64 ? 4 : 12;
        PoiCatalog catalog = Slice.Surface.SurfaceZone.PoiCatalog;
        GD.Print($"-- {worlds} fresh start world(s) at {km} km, each with its thruster moon and a world of another star: each built twice side by side, then again after the rest --");

        // The start world as a new game makes it (Game: its spec, the start, nothing forced unless asked).
        StartPlace StartOf(ulong seed) => (WorldChoice.Fresh("random", seed) with { WidthKm = km }).Place();
        PlanetWorld Start(StartPlace place) => PlanetWorld.Build(place.Body.Spec, catalog, place.Context());
        // Another body's world as the game makes it (SurfaceZone.Make: no places yet, a plain context).
        static PlanetWorld Body(PlanetSpec spec) => PlanetWorld.Build(spec, null, new BuildContext());

        var built = new List<Built>();
        for (int i = 0; i < worlds; i++)
        {
            ulong seed = i == 0 && ulong.TryParse(Arg("--seed"), out ulong s) ? s : WorldChoice.FreshSeed();
            StartPlace place = StartOf(seed);
            PlanetSpec spec = place.Body.Spec;
            string replay = $"--seed={seed} --km={km} --worlds=1";
            GD.Print($"world: seed {seed}, {spec.Archetype} {spec.Variant}, {km} km");
            PlanetWorld start = null;
            foreach (int x in Twice(new Built($"the start world {spec}", replay, () => Start(place), null), built, w => start = w)) yield return x;
            if (start == null) continue;

            // Its thruster moon.
            PlanetSpec moon = start.StarSystem.FuelMoon.Spec;
            foreach (int x in Twice(new Built($"its thruster moon {moon}", replay, () => Body(moon), null), built, null)) yield return x;

            // A world of another star, from the run's seed: one of the star's worlds of this width, the nearest width if it has none.
            Random rng = Rolls.From(seed);
            var galaxy = start.Catalogue;
            int star;
            do star = rng.Next(galaxy.Stars.Length); while (star == start.HomeStar);
            start = null;
            PlanetSpec[] grounds = StarSystem.Of(galaxy, star, Requirements.None).Bodies.Where(o => o.Spec != null && o.Kind is OrbiterKind.Planet or OrbiterKind.Moon).Select(o => o.Spec).ToArray();
            if (!Check(grounds.Length > 0, $"{galaxy.Name(star)} has a world with ground ({grounds.Length}; replay: {replay})")) continue;
            int nearest = grounds.Min(g => Math.Abs(g.WidthKm - km));
            PlanetSpec[] fits = grounds.Where(g => Math.Abs(g.WidthKm - km) == nearest).ToArray();
            PlanetSpec abroad = fits[rng.Next(fits.Length)];
            foreach (int x in Twice(new Built($"a world of another star, {galaxy.Name(star)}'s {abroad},", replay, () => Body(abroad), null), built, null)) yield return x;
            GC.Collect();
        }

        // Each again, alone, the last first: built after other worlds, never as it first came out.
        for (int i = built.Count - 1; i >= 0; i--)
        {
            Built b = built[i];
            Task<PlanetWorld> again = Task.Run(b.Build);
            foreach (int x in Wait(again)) yield return x;
            if (again.IsFaulted) { Check(false, $"{b.What} threw as it was built again: {again.Exception?.GetBaseException()}"); continue; }
            Same(b.What, "again alone after the others", b.Replay, b.Print, Print(again.Result));
        }
    }

    /// <summary>Builds a world twice at once, side by side on workers, and checks the two alike; kept to build again, and handed on.</summary>
    static IEnumerable<int> Twice(Built world, List<Built> built, Action<PlanetWorld> then)
    {
        var watch = Stopwatch.StartNew();
        Task<PlanetWorld> a = Task.Run(world.Build), b = Task.Run(world.Build);
        foreach (int x in Wait(Task.WhenAll(a, b).ContinueWith(_ => { }))) yield return x;
        if (a.IsFaulted || b.IsFaulted) { Check(false, $"{world.What} threw as it was built: {(a.Exception ?? b.Exception)?.GetBaseException()}"); yield break; }
        GD.Print($"  ({world.What}: built twice in {watch.Elapsed.TotalSeconds:F1} s)");
        WorldPrint.Part[] print = Print(a.Result);
        Same(world.What, "twice side by side", world.Replay, print, Print(b.Result));
        built.Add(world with { Print = print });
        then?.Invoke(a.Result);
    }
}

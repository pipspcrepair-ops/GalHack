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
/// a world of another star, those two as the game makes a body's world. Every world is built twice side by side and printed part
/// by part (<see cref="WorldPrint"/>: its ground, where it lands, where each place is seated to the metre, the city, its lots and
/// grounds, the rest of the infrastructure); the run's first start world is built once more alone before anything else, so a
/// world first built in a fresh run and one built after others must agree too.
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

    /// <summary>A world's prints, part by part, kept without the world.</summary>
    sealed record Prints(string What, (string Name, string Hash, int Count)[] Parts, Func<string, object> Part);

    static Prints Print(string what, PlanetWorld w)
    {
        var parts = WorldPrint.Parts(w);
        return new Prints(what, parts.Select(p => { var (hash, count) = WorldPrint.Of(p.Part); return (p.Name, hash, count); }).ToArray(),
            name => parts.First(p => p.Name == name).Part);
    }

    /// <summary>Two builds of one world agree part by part; where they don't, the first thing of each unlike part, as each build has it.</summary>
    static void Same(string what, string replay, Prints pa, Prints pb)
    {
        var unlike = pa.Parts.Zip(pb.Parts).Where(p => p.First.Hash != p.Second.Hash)
            .Select(p => $"{p.First.Name} [{p.First.Count} / {p.Second.Count}] {WorldPrint.FirstUnlike(pa.Part(p.First.Name), pb.Part(p.First.Name)) ?? "unlike"}").ToList();
        string sizes = string.Join(", ", pa.Parts.Where(p => p.Count > 1).Select(p => $"{p.Count} {p.Name}"));
        Check(unlike.Count == 0, $"{what} built twice from one seed comes out the same, part by part{(unlike.Count == 0 ? $" ({sizes})" : $": {pa.What} and {pb.What} differ in {string.Join("; ", unlike)} (replay: {replay})")}");
    }

    IEnumerable<int> Scenario()
    {
        int km = int.TryParse(Arg("--km"), out int k) && PlanetSpec.Widths.Contains(k) ? k : 16;
        int worlds = int.TryParse(Arg("--worlds"), out int n) && n > 0 ? n : km >= 64 ? 1 : 4;
        PoiCatalog catalog = Slice.Surface.SurfaceZone.PoiCatalog;
        ulong first = ulong.TryParse(Arg("--seed"), out ulong s) ? s : WorldChoice.FreshSeed();
        GD.Print($"-- {worlds} fresh start world(s) at {km} km, each with its thruster moon and a world of another star, every one built twice --");

        // The start world as a new game makes it (Game: its spec, the start, nothing forced unless asked).
        PlanetSpec StartSpec(ulong seed) => (WorldChoice.Fresh("random", seed) with { WidthKm = km }).Spec();
        PlanetWorld Start(PlanetSpec spec) => PlanetWorld.Build(spec, catalog, new BuildContext { Start = true });
        // Another body's world as the game makes it (SurfaceZone.Make: no places yet, a plain context).
        static PlanetWorld Body(PlanetSpec spec) => PlanetWorld.Build(spec, null, new BuildContext());

        // The run's first world, alone and before anything else is built.
        PlanetSpec firstSpec = StartSpec(first);
        Task<PlanetWorld> alone = Task.Run(() => Start(firstSpec));
        foreach (int x in Wait(alone)) yield return x;
        if (alone.IsFaulted) { Check(false, $"the start world {firstSpec} threw as it was built: {alone.Exception?.GetBaseException()}"); yield break; }
        Prints cold = Print("built first in the run, alone", alone.Result);

        for (int i = 0; i < worlds; i++)
        {
            ulong seed = i == 0 ? first : WorldChoice.FreshSeed();
            PlanetSpec spec = i == 0 ? firstSpec : StartSpec(seed);
            string replay = $"--seed={seed} --km={km} --worlds=1";
            GD.Print($"world: seed {seed}, {spec.Archetype} {spec.Variant}, {km} km");

            PlanetWorld a = null, b = null;
            foreach (int x in Twice($"the start world {spec}", () => Start(spec), (p, q) => (a, b) = (p, q))) yield return x;
            if (a == null) continue;
            Prints pa = Print("one build", a), pb = Print("the other beside it", b);
            Same($"the start world {spec}", replay, pa, pb);
            if (i == 0) Same($"the start world {spec}, first built alone and then beside its twin,", replay, cold, pa);

            // Its thruster moon.
            PlanetSpec moon = a.StarSystem.FuelMoon.Spec;
            foreach (int x in Twice($"its moon {moon}", () => Body(moon), (p, q) => Same($"its thruster moon {moon}", replay, Print("one build", p), Print("the other beside it", q)))) yield return x;

            // A world of another star, from the run's seed: one of the star's worlds of this width, the nearest width if it has none.
            var rng = new Random((int)(seed % int.MaxValue));
            var galaxy = a.Catalogue;
            int star;
            do star = rng.Next(galaxy.Stars.Length); while (star == a.HomeStar);
            StarSystem system = StarProfile.Of(galaxy, star);
            PlanetSpec[] grounds = system.Bodies.Where(o => o.Spec != null && o.Kind is OrbiterKind.Planet or OrbiterKind.Moon).Select(o => o.Spec).ToArray();
            if (grounds.Length == 0) { Check(false, $"{galaxy.Name(star)} has no world with ground (replay: {replay})"); continue; }
            int nearest = grounds.Min(g => Math.Abs(g.WidthKm - km));
            PlanetSpec[] fits = grounds.Where(g => Math.Abs(g.WidthKm - km) == nearest).ToArray();
            PlanetSpec abroad = fits[rng.Next(fits.Length)];
            a = b = null;
            foreach (int x in Twice($"{galaxy.Name(star)}'s world {abroad}", () => Body(abroad), (p, q) => Same($"a world of another star, {galaxy.Name(star)}'s {abroad},", replay, Print("one build", p), Print("the other beside it", q)))) yield return x;
            GC.Collect();
        }
    }

    /// <summary>Builds a world twice at once, side by side on workers, and hands both on; a build that throws fails.</summary>
    static IEnumerable<int> Twice(string what, Func<PlanetWorld> build, Action<PlanetWorld, PlanetWorld> then)
    {
        var watch = Stopwatch.StartNew();
        Task<PlanetWorld> a = Task.Run(build), b = Task.Run(build);
        foreach (int x in Wait(Task.WhenAll(a, b).ContinueWith(_ => { }))) yield return x;
        if (a.IsFaulted || b.IsFaulted) { Check(false, $"{what} threw as it was built: {(a.Exception ?? b.Exception)?.GetBaseException()}"); yield break; }
        GD.Print($"  ({what}: built twice in {watch.Elapsed.TotalSeconds:F1} s)");
        then(a.Result, b.Result);
    }
}

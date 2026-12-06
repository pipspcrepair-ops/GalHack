using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Each world is built from its own context, never from the game's statics (root-fix task T1.1; structure audit C-A1 to C-A4).
/// The plain pass builds worlds in the test itself: a start world with a forced roll and a plain world built at once come out as
/// each does alone, and a world's load counters are its own (another world's build never resets or restarts them). The
/// <c>--to=moon</c> and <c>--to=star</c> passes start a game with a forced roll and go there by the game's own travel
/// (<see cref="Harness.Travel"/>): the world arrived on rolls its own profile, with nothing of the start's forced roll and no start
/// town. Fresh worlds every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/WorldBuildTest.tscn [-Extra '--to=moon']
/// </summary>
public partial class WorldBuildTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;

    /// <summary>A forced roll no plain roll gives together: the most crowded old world, still settled, high tech then low, deep in the galaxy.</summary>
    static readonly WorldForce Forced = new() { Population = 10, PopulationNow = PopulationNow.Settled, Before = TechLevel.High, Now = TechLevel.Low, Depth = 0.7f };

    public override void _Ready()
    {
        Backstop.Limit(14);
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

    IEnumerable<int> Scenario()
    {
        string to = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--to="))?["--to=".Length..];
        if (to == null) return Built();
        return Enum.TryParse(to, true, out StartAt at) && at is StartAt.Moon or StartAt.Star ? Travelled(at) : throw new ArgumentException($"--to={to}: moon or star");
    }

    static PoiCatalog Catalog => Slice.Surface.SurfaceZone.PoiCatalog;

    /// <summary>The worlds this run builds: the run's, then more of its kind rolled from it (taken from any thread).</summary>
    static readonly IEnumerator<WorldChoice> Worlds = WorldChoice.Tested.Rerolls().GetEnumerator();

    static WorldChoice Next()
    {
        lock (Worlds) { Worlds.MoveNext(); return Worlds.Current; }
    }

    /// <summary>A plain world of the run's kind, built alone, with no system.</summary>
    static PlanetSpec Fresh() => Next() is var w ? PlanetSpec.Roll(w.Seed, w.Archetype, w.Variant) : null;

    /// <summary>A start of the run's kind, as a new game finds it.</summary>
    static StartPlace FreshStart() => Next().Place();

    /// <summary>
    /// What a world's context decides: its profile, layers, depth, start town, and the places set down with their states (where
    /// each is seated, to the metre, is checked on its own: <see cref="Seats"/>; SameWorldTest prints every part of a world).
    /// </summary>
    static string Print(PlanetWorld w) =>
        $"profile {w.Profile}; layers {w.Layers}; depth {w.Depth:F3}; start town {w.StartTown != null}; places {string.Join(", ", w.Pois.Where(p => p.Siting != "city").Select(p => $"{p.Name} {p.State}").Order())}";

    /// <summary>Where each place was seated, to the metre.</summary>
    static string Seats(PlanetWorld w) => string.Join(", ", w.Pois.Where(p => p.Siting != "city").Select(p => $"{p.Name} at {p.Origin}"));

    /// <summary>
    /// Two profiles are the same roll: alike in every field but what a roll of layers adds (Barred, Ruin, Paint), and the families
    /// their ground never holds the same by content (a set: each world's build makes its own, so the record's == alone, which
    /// compares sets by reference, calls every world unlike).
    /// </summary>
    static bool SameRoll(WorldProfile a, WorldProfile b)
    {
        static WorldProfile Own(WorldProfile p) => p with { Barred = null, Ruin = null, Paint = null, Without = null };
        return Own(a) == Own(b) && a.Without.SetEquals(b.Without);
    }

    static IEnumerable<int> Wait(Task t)
    {
        while (!t.IsCompleted) yield return 0;
    }

    // ---- In the test: two builds at once, and the load counters --------------------------------------------------------------

    IEnumerable<int> Built()
    {
        StartPlace place = FreshStart();
        PlanetSpec start = place.Body.Spec, other = Fresh();
        GD.Print($"-- start world {start} (forced: {Forced}), plain world {other} --");
        // One at a time.
        PlanetWorld first = PlanetWorld.Build(start, Catalog, place.Context(Forced));
        string startAlone = Print(first);
        string otherAlone = Print(PlanetWorld.Build(other, Catalog, new BuildContext()));
        // Both at once.
        Task<PlanetWorld> a = Task.Run(() => PlanetWorld.Build(start, Catalog, place.Context(Forced)));
        Task<PlanetWorld> b = Task.Run(() => PlanetWorld.Build(other, Catalog, new BuildContext()));
        foreach (int x in Wait(Task.WhenAll(a, b))) yield return x;
        string startBoth = Print(a.Result), otherBoth = Print(b.Result);
        Check(startBoth == startAlone, $"the start world built beside another comes out as built alone{(startBoth == startAlone ? "" : $": alone {startAlone}; beside {startBoth}")}");
        Check(Seats(a.Result) == Seats(first), $"the start world built beside another seats its places where built alone, to the metre{(Seats(a.Result) == Seats(first) ? "" : $": {PlanetSurface.WorldPrint.FirstUnlike(PlanetSurface.WorldPrint.Of("places", first.Pois), PlanetSurface.WorldPrint.Of("places", a.Result.Pois))}")}");
        Check(otherBoth == otherAlone, $"a plain world built beside the start comes out as built alone{(otherBoth == otherAlone ? "" : $": alone {otherAlone}; beside {otherBoth}")}");
        WorldProfile plain = PlanetWorld.ProfileFor(other);
        Check(SameRoll(b.Result.Profile, plain), $"the plain world rolled its own profile ({b.Result.Profile}; its own {plain})");
        Check(!b.Result.Context.Set.StartTown && b.Result.Context.Force.Empty && b.Result.StartTown == null,
            $"the plain world is no start world and has nothing forced (a start town required {b.Result.Context.Set.StartTown}, forced {b.Result.Context.Force}, start town {b.Result.StartTown != null})");
        Check(a.Result.Profile.Population == 10 && a.Result.Profile.Before == TechLevel.High, $"the start world took its forced roll ({a.Result.Profile})");

        // The load counters: each world's own.
        var wanted = new Wanted("world with two places not yet built", 4);
        PlanetWorld w = a.Result;
        while (w.Pois.Count(p => p.Built == null) < 2 && wanted.Again)
        {
            wanted.Lacked(w.Spec.ToString());
            StartPlace s = FreshStart();
            Task<PlanetWorld> next = Task.Run(() => PlanetWorld.Build(s.Body.Spec, Catalog, s.Context(Forced)));
            foreach (int x in Wait(next)) yield return x;
            w = next.Result;
        }
        if (w.Pois.Count(p => p.Built == null) < 2) yield break;
        wanted.Have();
        PoiSite[] sites = w.Pois.Where(p => p.Built == null).Take(2).ToArray();
        PlaceLoad load = w.Context.Load;
        _ = sites[0].Instance; // a place built by reading it unasked while its world loads: counted
        int counted = load.UnaskedBuilds;
        Task<PlanetWorld> more = Task.Run(() => PlanetWorld.Build(Fresh(), Catalog, new BuildContext()));
        foreach (int x in Wait(more)) yield return x;
        Check(counted == 1 && load.UnaskedBuilds == 1, $"another world's build leaves a loading world's counters be ({counted} before it, {load.UnaskedBuilds} after; its own {more.Result.Context.Load.UnaskedBuilds})");
        load.End();
        Task<PlanetWorld> after = Task.Run(() => PlanetWorld.Build(Fresh(), Catalog, new BuildContext()));
        foreach (int x in Wait(after)) yield return x;
        _ = sites[1].Instance;
        Check(load.UnaskedBuilds == 1 && !load.Loading && after.Result.Context.Load.Loading,
            $"a world whose load has ended stays ended while another loads (it counted {load.UnaskedBuilds}; it loading {load.Loading}, the other {after.Result.Context.Load.Loading})");
        foreach (int x in Regrids(w)) yield return x;
    }

    /// <summary>
    /// A place's blocks let go and made again (T1.8: a place that doesn't stand lets them go) come out as first built, from its plan
    /// and seed alone: eight places of a world, each grid's fingerprint and every cell.
    /// </summary>
    IEnumerable<int> Regrids(PlanetWorld w)
    {
        var sites = w.Pois.Where(p => p.Make != null).Take(8).ToList();
        int unlike = 0, cells = 0, kept = 0;
        string first = null;
        var job = Task.Run(() =>
        {
            foreach (PoiSite s in sites)
            {
                BlockGrid was = s.Instance.Blocks;
                s.DropGrid();
                if (s.Built.Blocks != null) { kept++; continue; }
                BlockGrid again = s.Instance.Blocks;
                bool alike = again.Print() == was.Print() && again.Print() == s.GridPrint && was.Blocks().SequenceEqual(again.Blocks());
                cells += again.Blocks().Count();
                if (!alike && unlike++ == 0) first = s.Name;
            }
        });
        foreach (int x in Wait(job)) yield return x;
        if (job.IsFaulted) { Check(false, $"making places' blocks again threw: {job.Exception?.GetBaseException()}"); yield break; }
        Check(sites.Count > 0 && unlike == 0 && kept == 0 && w.Context.Load.RegridsUnlike == 0,
            $"a place's blocks let go and made again from its plan and seed match the first: {sites.Count - unlike - kept} of {sites.Count} places alike, {cells} blocks ({kept} kept their blocks{(first == null ? "" : $"; first unlike: {first}")}; the world counted {w.Context.Load.Regrids} made again, {w.Context.Load.RegridsUnlike} unlike)");
    }

    // ---- A game started with a forced roll, gone to a moon or another star ---------------------------------------------------

    IEnumerable<int> Travelled(StartAt to)
    {
        WorldChoice world = WorldChoice.Tested with { Force = Forced };
        GD.Print($"-- {world}, then to the {to} --");
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        foreach (int x in drive.Harness.Travel(to)) yield return x;
        if (!Check(_game.Zone != _game.Surface && _game.Zone.Planet != null, $"the harness reached a world of its own ({to}: {_game.Zone.Name})")) yield break;
        PlanetWorld w = _game.Zone.Planet, start = _game.Surface.Planet;
        string where = $"the {to} ({_game.Zone.Name}, {w.Spec})";
        WorldProfile own = PlanetWorld.ProfileFor(w.Spec);
        Check(SameRoll(w.Profile, own), $"{where} rolled its own profile ({w.Profile}; its own {own})");
        Check(!w.Context.Set.StartTown && w.Context.Force.Empty, $"{where} is no start world and has nothing of the start's forced roll (a start town required {w.Context.Set.StartTown}, forced {w.Context.Force})");
        Check(w.StartTown == null, $"{where} has no start town");
        Check(start.Context.Set.StartTown && start.Context.Force == Forced, $"the start world was built as the start, with its forced roll ({start.Context.Force})");
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Ui;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// FoldLevelTest.tscn (T3.4; owner, 23 Nov: "Warp and folds are fine as long as there are no memory leaks"): a left world and a
/// left game leave nothing in memory. In one run: five folds to a star in reach, each with a landing on one of its worlds, and home;
/// five trips from the start world's orbit to its nearest moon's ground and back (by warp; the nearest light world of the start
/// system where no moon can be lifted off); and three NEW GAMEs. After each, once everything unreachable is collected: nothing
/// holds a world, its planet or its places that was freed, nor a game that was left, and the nodes, the managed heap and the
/// engine's static memory end level with the second of its kind (the first makes what a first visit makes).
/// -- --hold=1 keeps the planet of every world freed in a static: the run must then fail.
/// </summary>
public partial class FoldTest
{
    /// <summary>How many folds there and back and moon trips the scene makes (FoldLevelTest.tscn; 0: FoldTest's own journey).</summary>
    [Export] public int Trips;

    const int NewGames = 3;

    /// <summary>What was let go of, held weakly: nothing may reach it after a collection.</summary>
    readonly List<(string What, WeakReference Ref)> _gone = new();

    static readonly List<object> _planted = new();

    /// <summary>Worlds about to be left for good: each, its planet and its places watched. (Never in a scenario itself: an iterator keeps its locals.)</summary>
    void Watch(string when, IEnumerable<SurfaceZone> worlds)
    {
        foreach (SurfaceZone z in worlds)
        {
            _gone.Add(($"{z.Name} ({when})", new WeakReference(z)));
            if (z.Planet != null) _gone.Add(($"{z.Name}'s planet ({when})", new WeakReference(z.Planet)));
            if (z.GetNodeOrNull("Places") is { } places) _gone.Add(($"{z.Name}'s places ({when})", new WeakReference(places))); // (none yet on a world still being made)
            if (_args.ContainsKey("hold") && z.Planet != null) _planted.Add(z.Planet);
        }
    }

    /// <summary>The start screen's own WAKE UP, on its default preset. False when no start screen is up.</summary>
    bool WakeUp()
    {
        if (_game.StartScreen?.Root is not { } start) return false;
        start.Click("start:wake");
        return true;
    }

    /// <summary>Settled, then nothing let go of is still reached; each that is, by what (<see cref="MemoryCensus.WhoHolds"/>).</summary>
    IEnumerable<int> NothingHeld(string after)
    {
        // A job a world started may still be ending on its worker, and reaches it till then: half a minute at most, by the clock
        // (it was 1800 ticks, and headless those pass in a few seconds: a game a job still had was called held, and was gone by the next look).
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (int x in Settle()) yield return x;
        for (double next = 1; clock.Elapsed.TotalSeconds < 30 && _gone.Any(g => g.Ref.IsAlive);)
        {
            yield return 0;
            if (clock.Elapsed.TotalSeconds < next) continue;
            MemoryCensus.Collect();
            next = clock.Elapsed.TotalSeconds + 1;
        }
        GD.Print($"  (let go of in {clock.Elapsed.TotalSeconds:F1} s)");
        foreach (int x in Settle()) yield return x;
        var held = _gone.Where(g => g.Ref.IsAlive).ToList();
        Check(held.Count == 0, $"{after}: nothing holds what was left: {_gone.Count} watched, {held.Count} still held{(held.Count > 0 ? ": " + string.Join(", ", held.Select(h => h.What)) : "")}");
        MemoryCensus.PrintHolders(held.Take(6), GetTree().Root);
        _gone.Clear();
    }

    /// <summary>One kind's trips end level: from the second on, the nodes, managed heap and static memory no higher than a tolerance for what a world still running makes.</summary>
    void EndLevel(string kind, List<Levels> all)
    {
        static double Mb(long b) => b / 1048576.0;
        GD.Print($"  {kind}: " + string.Join("; ", all.Select((l, i) => string.Create(CultureInfo.InvariantCulture, $"{i + 1}: {l.Nodes} nodes, {l.Objects} objects, {Mb(l.Managed):F1} MB managed, {Mb(l.Static):F1} MB static"))));
        Levels was = all[1], now = all[^1];
        Check(now.Nodes <= was.Nodes + 40 && Mb(now.Managed - was.Managed) < 16 && Mb(now.Static - was.Static) < 16, string.Create(CultureInfo.InvariantCulture,
            $"{all.Count} {kind} end level: nodes {was.Nodes} then {now.Nodes}, managed {Mb(was.Managed):F1} then {Mb(now.Managed):F1} MB, static {Mb(was.Static):F1} then {Mb(now.Static):F1} MB"));
    }

    Dictionary<Type, (long Bytes, long Count)> _types;
    Dictionary<string, int> _branches, _roots;

    /// <summary>
    /// A trip's levels (<see cref="Measure"/>), read with the game paused and the pool's threads gone home (<see cref="MemoryCensus.Rested"/>);
    /// where the nodes went since the last; with -- --census=1, the managed bytes too. The devices' looks kept (<see cref="DeviceMesh"/>) are
    /// counted apart, by what they hold: a cache the game fills over its worlds, at 93 bytes a vertex and a million vertices at most, then the
    /// oldest let go. From the third NEW GAME of a run to the ninth it was 26.4 of the 27.4 MB added (688 to 984 thousand vertices).
    /// </summary>
    IEnumerable<int> Level(string where, List<Levels> into)
    {
        // The game is still while it is measured: its own nodes switched off, never the scene tree, which only Shutdown holds (WorldsTest).
        ProcessModeEnum was = _game.ProcessMode;
        _game.ProcessMode = ProcessModeEnum.Disabled;
        foreach (int x in MemoryCensus.Rested()) yield return x;
        Levels level = Measure(where);
        var (looks, vertices) = DeviceMesh.Kept();
        long bytes = MemoryCensus.Reached(DeviceMesh.Held);
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"    (of it, devices' looks kept: {bytes / 1048576.0:F1} MB, {looks} of them, {vertices} vertices of a million at most)"));
        into.Add(level with { Managed = level.Managed - bytes });
        _game.ProcessMode = was;
        var branches = MemoryCensus.Branches(GetTree().Root, 9);
        if (_branches != null) GD.Print($"    (nodes since the last: {MemoryCensus.Grown(_branches, branches)})");
        _branches = branches;
        if (!_args.ContainsKey("census")) yield break;
        var types = MemoryCensus.ByType(GetTree().Root, out var roots);
        if (_types != null) GD.Print($"    (census, managed: {MemoryCensus.Grown(_types, types)}\n     KB by root: {MemoryCensus.Grown(_roots, roots, 16)})");
        (_types, _roots) = (types, roots);
    }

    IEnumerable<int> LevelScenario()
    {
        Harness harness = _drive.Harness;
        _game.Mode = GameMode.Creative;
        GD.Print("  (set-up: the sleeper's vitals kept full through every trip)");
        foreach (int x in harness.Ship(v => _ship = v)) yield return x;
        foreach (int x in harness.ToOrbit()) yield return x;
        int home = Worlds.HomeStar;
        Orbiter start = _game.Place.Body;
        int star = Legs(Catalogue, home, (float)_ship.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => _rng.Next()).First().a;

        var folds = new List<Levels>();
        for (int k = 1; k <= Trips; k++)
        {
            GD.Print($"-- fold {k} of {Trips}: {Catalogue.Name(home)} → {Catalogue.Name(star)} and home --");
            Provision();
            foreach (int x in harness.FoldTo(star)) yield return x;
            foreach (int x in harness.Arrive(Landable(Flight.SystemHere, null))) yield return x;
            foreach (int x in Browse()) yield return x;
            Watch($"fold {k}", Flight.YourSystem.Zones);
            foreach (int x in harness.FoldTo(home)) yield return x;
            foreach (int x in NothingHeld($"fold {k}, home again")) yield return x;
            foreach (int x in Level($"home after fold {k}", folds)) yield return x;
        }
        EndLevel("folds there and back", folds);

        foreach (int x in Warp(start)) yield return x;
        Orbiter moon = Landable(Flight.SystemHere, start);
        // Every trip to the first's own pad: the world turns, and its nodes are the ground's streamed round where you stand (2729 to 3143 of
        // them over ten pads 600 to 900 m apart), so only the same ground says whether a trip leaves anything behind.
        Vector3 pad = default;
        var moons = new List<Levels>();
        for (int k = 1; k <= Trips; k++)
        {
            GD.Print($"-- moon trip {k} of {Trips}: {Charts.Tidy(moon.Name)} ({moon.Kind}) and back --");
            Provision();
            foreach (int x in harness.Arrive(moon, k > 1 ? pad : null)) yield return x;
            pad = harness.LastPad;
            foreach (int x in harness.ToOrbit()) yield return x;
            foreach (int x in harness.WarpSpeed(_ship, start)) yield return x;
            foreach (int x in Warp(start)) yield return x;
            _game.Controls.ReleaseAll();
            foreach (int x in Settle()) yield return x;
            foreach (int x in Level($"round the start world after moon trip {k}", moons)) yield return x;
        }
        EndLevel("moon trips", moons);

        var games = new List<Levels>();
        for (int k = 1; k <= NewGames; k++)
        {
            GD.Print($"-- NEW GAME {k} of {NewGames} --");
            _gone.Add(($"the game (NEW GAME {k})", new WeakReference(_game)));
            Watch($"NEW GAME {k}", Worlds.AllZones());
            _game.NewGame();
            _game = _game.Next;
            (_drive, _pilot, _ship, harness) = (new Driver(_game), null, null, null);
            for (int i = 0; i < 60 * 60 && (_game.StartScreen?.Root == null || !_game.Settled); i++) yield return 0;
            foreach (int x in NothingHeld($"NEW GAME {k}, on the start screen")) yield return x;
            foreach (int x in Level($"on the start screen of NEW GAME {k}", games)) yield return x;
            if (!WakeUp()) { Fail($"set-up: NEW GAME {k}'s start screen isn't up"); yield break; }
            foreach (int x in _drive.UntilPlaying()) yield return x;
            GD.Print($"  (NEW GAME {k} plays on {_game.World})");
            foreach (int x in _drive.Wait(60 * 5)) yield return x;
        }
        EndLevel("NEW GAMEs", games);
    }

    /// <summary>The menu used on this world as a player uses it: a bag here opened and a stack of it picked, the structure's tab, the map; then shut. A menu shut on a world must not keep it.</summary>
    IEnumerable<int> Browse()
    {
        GD.Print("  (set-up: a bag of stone put down at the sleeper's feet and opened)");
        foreach (int x in Open("stone")) yield return x;
        foreach (int x in _drive.ClickWidget("box:0")) yield return x;
        _game.Menu.OpenCore(_ship);
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Menu.OpenMap(MapLevel.World);
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Menu.Close();
    }

    IEnumerable<int> Open(string item)
    {
        var items = new Bill();
        items.Add(item, 5);
        Lootable bag = _game.Zone.Loot.Bag(items, _game.Survivor.WorldFeet, "Bag", Lootables.HideColour, Claim.Sleepers, null);
        bag.Flying = null;
        bag.Grid.Reconcile();
        _game.Open(new OpenContainer { Title = bag.Name, Grid = bag.Grid, Loot = bag, Where = () => _game.Survivor.WorldFeet });
        for (int i = 0; i < 5; i++) yield return 0;
    }

    /// <summary>SETUP SHORTCUT (printed): what a trip burns made up, so the last trip starts as the first.</summary>
    void Provision()
    {
        GD.Print("  (set-up: the fold crystal and warp cells made up for the next trip)");
        _ship.Storage.Add("fold-crystal", Math.Max(0, 80 - _ship.Storage.Count("fold-crystal")));
        _ship.Storage.Add("warp-cell", Math.Max(0, 20 - _ship.Storage.Count("warp-cell")));
    }

    /// <summary>SETUP SHORTCUT (printed in <see cref="LevelScenario"/>): the sleeper's vitals full every tick; the trips are about what is left behind, not about a suit on a lava world.</summary>
    void Spare()
    {
        if (_game is { Phase: Phase.Playing, Suit: { } suit }) suit.Vitals.ResetForRespawn(suit.Sim.OxygenCapacity);
    }

    /// <summary>A world of a system the Skiff lands on and lifts off: the start world's nearest light moon, else the nearest light planet or moon but the start's own.</summary>
    Orbiter Landable(StarSystem system, Orbiter start) =>
        (start == null ? null : WorldChoice.MoonsOf(_game.Place).FirstOrDefault(WorldChoice.Light))
        ?? system.Bodies.Where(o => o != start && o.Kind is OrbiterKind.Planet or OrbiterKind.Moon && o.Spec is { HighGravity: false }).OrderBy(o => start == null ? o.Kind : OrbiterKind.Moon).ThenBy(o => Flight.Route(o).Au).First();
}

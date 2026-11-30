using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The run of a place scene (PlaceWalkInTest, PlaceLootTest, PlacePeopleTest, CreatureShotTest, PlaceBuildCostTest): a fresh
/// world each run (<c>--seed=N</c> replays one), the test's own picks drawn from its seed (<see cref="Rolled"/>), the scenario
/// stepped once a physics tick, anything it throws a failure, a run with no check at all a failure, then the summary line and
/// the quit. Past its watchdog the run ends itself.
/// </summary>
public abstract partial class PlaceScene : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>This run's world, and the test's picks from its seed (which family, which place, which cache).</summary>
    protected WorldChoice World { get; private set; }
    protected Random Rolled { get; private set; }

    protected abstract double WatchdogMinutes { get; }
    protected abstract IEnumerable<int> Scenario();

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100;
        World = WorldChoice.FromArgs(OS.GetCmdlineUserArgs(), WorldChoice.Tested);
        Rolled = Rolls.From(World.Seed);
        GD.Print($"-- {Name}, {World} --");
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        if (Total == 0) Fail("no check ran");
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed, {_clock.Elapsed.TotalSeconds:F1} s)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The value of <c>--name=value</c> on the command line, or null.</summary>
    protected static string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    /// <summary>One of a list, picked from the run's seed.</summary>
    protected T Pick<T>(IReadOnlyList<T> from) => from[Rolled.Next(from.Count)];

    /// <summary>The world's seated places in an order rolled from the run's seed (each test takes those it can use).</summary>
    protected List<PoiSite> Shuffled(Game.Game game) => game.Zone.Planet.Pois.Where(p => p.Layout != null && p.Whole == null).OrderBy(_ => Rolled.Next()).ToList();

    /// <summary>The Sleeper tool given (set-up, printed) and in hand.</summary>
    protected static IEnumerable<int> ToolInHand(Playthrough play)
    {
        if (play.Game.Pack["sleeper-tool"] == 0)
        {
            play.Game.Pack.Add("sleeper-tool", 1);
            GD.Print("  (set-up: the Sleeper tool given)");
        }
        foreach (int x in CoreScanStage.Hold(play, "sleeper-tool", _ => { })) yield return x;
        foreach (int x in play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
    }
}

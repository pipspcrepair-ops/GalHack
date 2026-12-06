using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Start;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every world has a start site (T1.13): on the run's world and more of every kind rolled from it, the game's own start search
/// (<see cref="Bunker.FindSite"/>, from where the game asks it, the world built just that far) ends with a site within its
/// candidate budget, and the site keeps every site rule. Each world's search is timed; the worst count and time are printed.
/// No walk: each game is freed once its bunker is dug.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StartSiteTest.tscn
/// (-- --seeds=N: that many worlds, the sweep; --minspec=1: on the 4-core stand-in; --seed=N --type=K: replay a run)
/// </summary>
public partial class StartSiteTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>Worlds in a plain run: the run's own, then one each of the next kinds.</summary>
    const int WorldsPerRun = 5;

    public override void _Ready()
    {
        Backstop.Limit(25);
        MinSpec.Apply(new Dictionary<string, string> { ["screen"] = "0" }); // its cores only: nothing is drawn, so no screen is asked
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (MinSpec.On) MinSpec.Hold();
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        int count = WorldsPerRun;
        foreach (string a in args) if (a.StartsWith("--seeds=")) int.TryParse(a["--seeds=".Length..], out count);
        var worlds = WorldChoice.Tested.EveryKind().Where(w => w.Kind != WorldChoice.Tested.Kind).Take(count - 1).Prepend(WorldChoice.Tested);
        int mostTried = 0;
        double longest = 0;
        string worstTried = "", worstTime = "";
        foreach (WorldChoice world in worlds)
        {
            // The game's own search, where the game asks it (the world built that far: ground, places, roads), timed, and its site's
            // rules read; the game then takes its own site the same way, and is freed once its bunker is dug.
            var game = new Game.Game { Interactive = false, World = world };
            AddChild(game);
            Bunker.Site? found = null;
            var rules = new List<(string Rule, bool Kept)>();
            int tried = -1;
            double seconds = 0;
            Func<Vector3?> own = game.Zone.PickStart;
            game.Zone.PickStart = () =>
            {
                var watch = Stopwatch.StartNew();
                found = Bunker.FindSite(game.Zone, Bunker.TemperateNear(game.Zone, game.Zone.LandingSite), out tried);
                seconds = watch.Elapsed.TotalSeconds;
                if (found is Bunker.Site site) rules.AddRange(Bunker.Rules(game.Zone, site)); // read before anything is dug
                return own();
            };
            while (tried < 0 || found != null && game.Bunker == null) yield return 0;
            Check(found != null && tried <= Bunker.Budget, $"{world}: the start search ends with a site within its budget ({tried} of {Bunker.Budget} candidates, {seconds:F1} s)");
            foreach (var (rule, kept) in rules) GD.Print($"  {(kept ? "kept" : "BROKEN")}  {rule}");
            Check(found != null && rules.All(r => r.Kept), $"{world}: its site keeps every site rule ({rules.Count(r => r.Kept)} of {rules.Count})");
            Check(found is Bunker.Site taken && game.Bunker?.Origin == taken.Origin, $"{world}: the game digs its bunker at that site");
            if (tried > mostTried) (mostTried, worstTried) = (tried, world.ToString());
            if (seconds > longest) (longest, worstTime) = (seconds, world.ToString());
            game.QueueFree();
            for (int k = 0; k < 5; k++) yield return 0;
        }
        GD.Print($"most tried: {mostTried} of {Bunker.Budget} ({worstTried}); longest search: {longest:F1} s ({worstTime}){(MinSpec.On ? $"; {MinSpec.Report}" : "")}");
    }
}

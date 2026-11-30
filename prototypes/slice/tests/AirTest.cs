using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// One oxygen figure per world, read against one breathable threshold, the suit's (root-fix T1.4, slice 3). On a fresh start
/// world with air, its air staged just under the suit's breathable threshold (no world's air sits there today; new air values
/// will): the sleeper's helmet seals itself on open ground, and everyone the world dresses wears a respirator, because the suit
/// and the world's people read the same figure against the same threshold. Fresh world every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/AirTest.tscn
/// </summary>
public partial class AirTest : Node
{
    Game.Game _game;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        Backstop.Limit(8);
        ProcessPhysicsPriority = 100;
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
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>A fresh start world, of the type the command line names if it names one, rolled again until it has air (a pinned <c>--seed</c> is as it is).</summary>
    static WorldChoice WithAir(IReadOnlyList<string> args)
    {
        WorldChoice w;
        int tries = 0;
        do w = WorldChoice.FromArgs(args, WorldChoice.Fresh("random"));
        while (w.Spec().Airless && ++tries < 64);
        return w;
    }

    IEnumerable<int> Scenario()
    {
        WorldChoice world = WithAir(OS.GetCmdlineUserArgs());
        if (world.Spec().Airless)
        {
            Fail($"{world} has no air: the check needs a world with air");
            yield break;
        }
        Random rng = Rolls.From(world.Seed);
        GameData data = GameData.Shared;
        double breathable = data.Survival().Vitals.Oxygen.BreathablePercent;
        double staged = Math.Round(breathable - 0.1 - rng.NextDouble() * 0.8, 1);
        var table = data.Rules.Climate.OxygenByAir;
        foreach (var air in table.Keys.ToList()) table[air] = staged;
        GD.Print($"  (setup: every kind of air holds {staged}% oxygen, just under the suit's {breathable}% breathable, before the world is made)");

        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        GD.Print($"world: {_game.World} ({_game.Zone.Planet.Sky.Air} air)");

        // The helmet open in the bunker's air, then out on open ground: in bad air it seals itself.
        if (_game.Suit.Sim.Player.Gear.HelmetOn) _game.Suit.Sim.ToggleHelmet();
        foreach (int x in drive.Wait(5)) yield return x;
        Vector3 spot = ClimateTest.OpenGround(_game, _game.Survivor.WorldFeet);
        _game.Survivor.PlaceOutside((spot + Vector3.Up * 0.3f).ToNumerics());
        GD.Print($"  (setup: the helmet opened in the bunker, the sleeper put on open ground at {spot})");
        foreach (int x in drive.UntilSettled()) yield return x;
        foreach (int x in drive.Wait(30)) yield return x;
        bool sealedItself = _game.Suit.Sim.Player.Gear.HelmetOn;

        // Everyone the world dresses, as its places dress them.
        PeopleGenerator people = _game.Zone.Wildlife.Life.People;
        PersonRole[] roles = Enum.GetValues<PersonRole>();
        var unmasked = new List<string>();
        const int Dressed = 12;
        for (int i = 0; i < Dressed; i++)
        {
            PersonRole role = roles[rng.Next(roles.Length)];
            if (!people.Person((ulong)rng.NextInt64(), role, Occupancy.Friendly).Figure.Has("respirator")) unmasked.Add(role.ToString());
        }
        Check(sealedItself && unmasked.Count == 0,
            $"in air at {staged}% oxygen, just under breathable, the sleeper's helmet {(sealedItself ? "sealed itself" : "stayed open")} on open ground, and "
            + $"{Dressed - unmasked.Count} of {Dressed} people its world dresses wear a respirator{(unmasked.Count > 0 ? $" (bare-faced: {string.Join(", ", unmasked)})" : "")}");
    }
}

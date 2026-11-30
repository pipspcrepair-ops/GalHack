using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Game;
using Slice.Places;
using Slice.Player;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// No fault is swallowed, and required collaborators are required (root-fix T1.4, slice 2; silent-failure audit R3 and R4).
/// STARTER VARIANT: the same three situations against the starter's own API, to show they fail before the fix.
/// </summary>
public partial class FaultTest : Node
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

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.FromArgs(OS.GetCmdlineUserArgs(), WorldChoice.Fresh()) };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        GD.Print($"world: {_game.World}");
        ToolNeedsItsCollaborators();
        MissingLibrary();
        foreach (int x in PlantedLayoutFault()) yield return x;
    }

    void ToolNeedsItsCollaborators()
    {
        bool refused;
        try { _ = new SleeperTool(_game.Zone, _game.Survivor, _game.Suit, _game.Pack); refused = false; }
        catch (ArgumentNullException) { refused = true; }
        Check(refused, "a sleeper tool can't be made without its places, debris, sounds, effects, arms and build tool");
    }

    void MissingLibrary()
    {
        // The state the starter's Shared leaves after a library that couldn't be read.
        typeof(Decor).GetField("_tried", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, true);
        typeof(Decor).GetField("_shared", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null);
        bool loud;
        try { loud = Decor.Shared == null && false; }
        catch (Exception) { loud = true; }
        Check(loud, "a missing decorations library fails loudly, never a null that leaves every room bare");
        Decor.Forget();
    }

    IEnumerable<int> PlantedLayoutFault()
    {
        var site = new PoiSite { Name = "planted-fault", Lay = () => throw new InvalidOperationException("a layout planted to throw") };
        int was = Failures;
        _game.Zone.Pois.Builds.Ask(site);
        for (int i = 0; i < 60 * 20 && Failures == was; i++) yield return 0;
        Check(Failures > was, $"a place whose layout throws fails the run, its line naming {_game.Zone.Name} and seed {_game.Zone.Spec.Seed}: nothing reported");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// No drawn frame has a NaN or Inf pixel (glow spreads one into a flash, a hard dark block in a white halo: the far flashes of
/// 30 Nov and 1 Dec). Headless, it starts itself again in a window (<see cref="Windowed"/>). On a fresh world (its seed printed for a
/// replay), <see cref="Staging"/>'s flash view as a check: every frame of it probed on the graphics card (<see cref="NanProbe"/>),
/// after a planted NaN and Inf square show the probe sees them. --shots=DIR (and --tag) saves the galaxy's heart dead ahead.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/FlashTest.tscn
/// </summary>
public partial class FlashTest : Node
{
    IEnumerator<int> _run;

    public override void _Ready()
    {
        if (Windowed.Relaunch(this, 780) is int code)
        {
            SetPhysicsProcess(false); // the windowed run did the work: nothing is left to step here
            Wildlife.Shutdown.Quit(this, code);
            return;
        }
        Backstop.Limit(12); // inside the relaunch's 13 minutes, inside the gate's 15
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e) { Check(false, $"scenario threw: {e}"); more = false; }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        WorldChoice world = WorldChoice.FromArgs(args) ?? WorldChoice.Fresh();
        GD.Print($"-- flashes: {world}; replay: tools\\test.ps1 -Project prototypes\\slice -Scene res://tests/FlashTest.tscn -Extra --seed={world.Seed} --");
        var game = new Game.Game { Interactive = false, World = world, SkipIntro = true };
        AddChild(game);
        var opts = new Dictionary<string, string> { ["check"] = "1" };
        foreach (string a in args)
            if (a.StartsWith("--") && a.IndexOf('=') is int eq and > 2) opts[a[2..eq]] = a[(eq + 1)..];
        var staging = new Staging(game, opts);
        // (--shots=DIR: the view's shots saved from the next frame drawn.)
        staging.TakeShot = file => RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, Callable.From(() =>
        {
            GetViewport().GetTexture().GetImage().SavePng(file);
            GD.Print($"saved {file}");
            staging.Snapping = false;
        }), (uint)GodotObject.ConnectFlags.OneShot);
        foreach (int x in staging.Run("flash")) yield return x;
    }
}

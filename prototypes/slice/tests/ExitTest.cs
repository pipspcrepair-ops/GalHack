using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The game closes cleanly whatever it is at (T7.27): nothing of it runs on, or is left in the engine, as the engine goes. Child runs of this scene
/// (--close=) start a game on a fresh world each and close it: while its world is still being made, as it begins to play, and some seconds into it;
/// by turns as a player does, its worlds still there, and with the game let go of first, as a test ends. Each must end by itself with the exit code it
/// asked for: a fault in the engine's way out ends it with the fault's own.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/ExitTest.tscn (-Extra '--times=30' for more of them, '--seed=N' for the same worlds and moments)
/// </summary>
public partial class ExitTest : Node
{
    /// <summary>What a child is at as it closes.</summary>
    static readonly string[] Moments = { "making", "begun", "playing" };

    static string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    Game.Game _game;
    string _moment;
    bool _freed;
    double _wait;

    public override void _Ready()
    {
        SetProcess(false);
        if (Arg("close") is { } how) { Child(how.Split(',')); return; }
        int times = Arg("times") is { } t ? int.Parse(t) : 6;
        Backstop.Limit(1 + 2 * times);
        WorldChoice world = WorldChoice.Tested;
        var rolled = Rolls.From(world.Seed);
        GD.Print($"-- closing the game: {world}; {times} times --");
        string[] kinds = WorldChoice.Kinds.OrderBy(_ => rolled.Next()).ToArray();
        for (int i = 0; i < times; i++)
        {
            string moment = Moments[i % Moments.Length], kind = kinds[i % kinds.Length];
            bool freed = i / Moments.Length % 2 == 1;
            double wait = moment switch { "making" => rolled.NextDouble() * 8, "begun" => rolled.NextDouble(), _ => 3 + rolled.NextDouble() * 9 };
            ulong seed = (ulong)rolled.NextInt64(1, long.MaxValue);
            var said = new Godot.Collections.Array();
            int code = OS.Execute(OS.GetExecutablePath(), ["--headless", "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/ExitTest.tscn", "--",
                $"--close={moment},{(freed ? "freed" : "there")},{wait.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}", $"--type={kind}", $"--seed={seed}"], said, readStderr: true);
            string text = string.Join("", said);
            string at = Regex.Match(text, @"^CLOSING (.*?)\r?$", RegexOptions.Multiline).Groups[1].Value;
            if (at == "") { Fail($"set-up: the run on {kind} {seed} never came to close ({moment}; exit {code})"); GD.Print(text); continue; }
            Check(code == 0, $"the game closes with the exit code it asked for ({at}; {kind}, seed {seed}: exit {code}, 0x{code:X8})");
            if (Regex.Match(text, @"^closing with work still running.*$", RegexOptions.Multiline) is { Success: true } late) Check(false, $"all its work ends as it closes ({at}; {kind}, seed {seed}: {late.Value.Trim()})");
            if (code != 0) GD.Print(string.Join("\n", text.Split('\n').TakeLast(40)));
        }
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    void Child(string[] how)
    {
        Backstop.Limit(2);
        (_moment, _freed, _wait) = (how[0], how[1] == "freed", double.Parse(how[2], System.Globalization.CultureInfo.InvariantCulture));
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (_moment != "making" && !_game.Playing || (_wait -= delta) > 0) return;
        SetProcess(false);
        GD.Print($"CLOSING {_moment}, {(_game.Playing ? "in play" : $"{_game.Phase}")}, its worlds {(_freed ? "let go of first" : "still there")}");
        if (_freed) _game.QueueFree();
        Wildlife.Shutdown.Quit(this, 0);
    }
}

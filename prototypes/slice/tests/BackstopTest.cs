using System;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A run past its time limit fails with its own exit code, never a crash: a child run of this scene (--overrun) sets a
/// 3-second limit and then holds its main thread in managed code; it must end with exit code 1 and the watchdog's line.
/// And a run in which something threw and nobody caught it fails (<see cref="Thrown"/>), though its own checks all pass and it asks to
/// quit with 0: a child run (--throws) whose _Process throws a dozen times, a job of whose throws on a worker thread, which has one thrown inside
/// the engine's own code, and which throws once more in the very frame it quits. One FAIL line for each place, not for each time.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BackstopTest.tscn
/// </summary>
public partial class BackstopTest : Node
{
    public override void _Ready()
    {
        if (OS.GetCmdlineUserArgs().Contains("--overrun")) { Overrun(); return; }
        if (OS.GetCmdlineUserArgs().Contains("--throws")) { Backstop.Limit(1); SetProcess(true); return; }
        SetProcess(false);
        Backstop.Limit(3);
        var (code, text) = Child("--overrun");
        Check(code == 1, $"a run past its time limit, its main thread busy in managed code, exits with its own code 1 (exit {code}, 0x{code:X8})");
        Check(text.Contains("watchdog"), "and it says it ran out of time");

        (code, text) = Child("--throws");
        string[] fails = Regex.Matches(text, @"^  FAIL  (.*?)\r?$", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        int In(string method, string at = "at") => fails.Count(f => f.StartsWith($"an exception nobody caught: InvalidOperationException {at} BackstopTest.{method},") && f.Contains("(BackstopTest.cs:"));
        Check(code == 1 && text.Contains("ALL PASSED"), $"a run that threw where nobody caught it ends with 1, its own checks all passed and 0 asked for (exit {code})");
        Check(fails.Length == 4 && In(nameof(Tick)) == 1 && In(nameof(Job)) == 1 && In(nameof(Last)) == 1,
            $"each place that threw is one FAIL line, by exception, method and file: a dozen times in _Process, once on a worker thread, once in the frame it quits, once inside the engine's code ({fails.Length}: {string.Join(" | ", fails)})");
        Check(In(nameof(Engine), "under") == 1, $"one thrown and logged inside the engine's own code names our call into it, from the engine's backtrace ({string.Join(" | ", fails)})");
        Check(text.Contains("(10 times now: an exception nobody caught: InvalidOperationException at BackstopTest.Tick"), "and it says how often, by tens");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    static (int Code, string Text) Child(string arg)
    {
        var said = new Godot.Collections.Array();
        int code = OS.Execute(OS.GetExecutablePath(), ["--headless", "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/BackstopTest.tscn", "--", arg], said, readStderr: true);
        return (code, string.Join("", said));
    }

    int _frames;

    /// <summary>The child that throws: a dozen frames of it, a job on a worker thread, then its summary, its quit and one throw after.</summary>
    public override void _Process(double delta)
    {
        if (++_frames == 1) WorkerThreadPool.AddTask(Callable.From(Work));
        if (_frames <= 12) Tick();
        if (_frames == 13) Call();
        if (_frames != 30) return;
        Check(true, "a check that passes");
        GD.Print("ALL PASSED");
        Backstop.Quit(this, 0);
        Leave();
    }

    static void Tick() => throw new InvalidOperationException("planted: in _Process");
    static void Work() => Job();
    static void Job() => throw new InvalidOperationException("planted: on a worker thread");
    static void Call() => Engine();

    /// <summary>The engine's own code logs one that never passed through ours, as it does for a handle it can't free.</summary>
    static void Engine() => typeof(GodotObject).Assembly.GetType("Godot.NativeInterop.ExceptionUtils", throwOnError: true)
        .GetMethod("LogException", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, [typeof(Exception)])
        .Invoke(null, [new InvalidOperationException("planted: inside the engine's own code")]);

    static void Leave() => Last();
    static void Last() => throw new InvalidOperationException("planted: in the frame it quits");

    /// <summary>The child: a limit of 3 seconds, then a main thread that never comes back from managed code.</summary>
    static void Overrun()
    {
        Backstop.Limit(0.05);
        double sum = 0;
        for (long i = 0; ; i++) sum += Math.Sqrt(i);
    }
}

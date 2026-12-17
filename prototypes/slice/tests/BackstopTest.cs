using System;
using System.Linq;
using Godot;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A run past its time limit fails with its own exit code, never a crash: a child run of this scene (--overrun) sets a
/// 3-second limit and then holds its main thread in managed code; it must end with exit code 1 and the watchdog's line.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BackstopTest.tscn
/// </summary>
public partial class BackstopTest : Node
{
    public override void _Ready()
    {
        if (OS.GetCmdlineUserArgs().Contains("--overrun")) { Overrun(); return; }
        Backstop.Limit(3);
        var said = new Godot.Collections.Array();
        int code = OS.Execute(OS.GetExecutablePath(), ["--headless", "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/BackstopTest.tscn", "--", "--overrun"], said, readStderr: true);
        string text = string.Join("", said);
        Check(code == 1, $"a run past its time limit, its main thread busy in managed code, exits with its own code 1 (exit {code}, 0x{code:X8})");
        Check(text.Contains("watchdog"), "and it says it ran out of time");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The child: a limit of 3 seconds, then a main thread that never comes back from managed code.</summary>
    static void Overrun()
    {
        Backstop.Limit(0.05);
        double sum = 0;
        for (long i = 0; ; i++) sum += Math.Sqrt(i);
    }
}

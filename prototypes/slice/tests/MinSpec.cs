using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Godot;

namespace Slice.Tests;

/// <summary>
/// The one min-spec flag, <c>--minspec=1</c>, shared by every test that has a stand-in for the minimum spec (4 cores, one thread each:
/// logical CPUs 0, 2, 4 and 6; terrain workers sized for 4; the lowest graphics, tests/minspec.cfg, unless --settings says otherwise;
/// the slowest screen unless --screen says otherwise). Call <see cref="Apply"/> first thing in _Ready and <see cref="Hold"/> each tick.
/// </summary>
static class MinSpec
{
    const long Cores = 0x55;
    static readonly Process _me = Process.GetCurrentProcess();
    // A Process caches its affinity after the first read, so every use refreshes it: otherwise an outside reset to all cores
    // is never seen and Hold never puts the 4 back (found by T0.4, 29 Nov).
    static Process Me { get { _me.Refresh(); return _me; } }

    /// <summary>How many times <see cref="Hold"/> had to put the cores back.</summary>
    public static int Resets { get; private set; }

    public static bool On { get; private set; } = OS.GetCmdlineUserArgs().Any(a => a == "--minspec" || a.StartsWith("--minspec=") && a != "--minspec=0");

    /// <summary>Takes the stand-in on when the flag is given (or <paramref name="always"/>, for a check that is of the minimum spec): holds the cores, sizes the workers, and fills the settings and screen into <paramref name="args"/>.</summary>
    public static bool Apply(Dictionary<string, string> args, bool always = false)
    {
        On |= always;
        if (!On) return false;
        args["minspec"] = "1";
        Me.ProcessorAffinity = (IntPtr)Cores;
        PlanetSurface.Terrain.TerrainStreamer.Cores = 4;
        args.TryAdd("settings", "res://tests/minspec.cfg");
        if (!args.ContainsKey("screen"))
            args["screen"] = Enumerable.Range(0, DisplayServer.GetScreenCount()).MinBy(DisplayServer.ScreenGetRefreshRate).ToString(CultureInfo.InvariantCulture);
        GD.Print($"min-spec stand-in: affinity read back 0x{(long)Me.ProcessorAffinity:X}, {System.Environment.ProcessorCount} logical CPUs on the machine");
        return true;
    }

    /// <summary>The 4 cores, put back whenever something outside sets them wider mid-run.</summary>
    public static void Hold()
    {
        if ((long)Me.ProcessorAffinity == Cores) return;
        Me.ProcessorAffinity = (IntPtr)Cores;
        Resets++;
    }

    /// <summary>What the cores are now, for a report line.</summary>
    public static string Report => $"affinity 0x{(long)Me.ProcessorAffinity:X}, put back {Resets} times";
}

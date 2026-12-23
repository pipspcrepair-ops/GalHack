using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using GalHack.Testing;
using Godot;
using PlanetSurface;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The frame checks' own clock reads true on a busy machine (T4.10): <see cref="FrameProbe"/> sets the main thread's cycles a millisecond
/// once, at its first use, and every "ms of work" in the tests is counted by it. Here it is set while another thread keeps taking the main
/// thread's core (that one core only: nobody else's run is slowed), then:
/// <list type="bullet">
/// <item>over frames of planted work, the load easing half way, none counts more work than the time it took;</item>
/// <item>a planted stall of known length counts as the work it was;</item>
/// <item>and a frame that only sleeps counts as long, with no work in it.</item>
/// </list>
/// No world is made: it takes a few seconds.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/ClockTest.tscn
/// </summary>
public partial class ClockTest : Node
{
    /// <summary>Frames of planted work, the work in each, and the planted stall and sleep, ms.</summary>
    const int Frames = 120;
    const double Work = 3, Stall = 40;

    [DllImport("kernel32.dll")] static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] static extern nuint SetThreadAffinityMask(nint thread, nuint mask);
    [DllImport("kernel32.dll")] static extern bool SetThreadPriority(nint thread, int priority);
    [DllImport("kernel32.dll")] static extern int GetThreadPriority(nint thread);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessorNumber();

    readonly Stopwatch _clock = Stopwatch.StartNew();
    IEnumerator<int> _run;
    FrameProbe _probe;
    nuint _cores;
    volatile bool _fight = true;
    System.Threading.Thread _other;

    public override void _Ready()
    {
        Backstop.Limit(2);
        nuint core = (nuint)1 << (int)GetCurrentProcessorNumber();
        _cores = SetThreadAffinityMask(GetCurrentThread(), core);
        _other = new System.Threading.Thread(() => Fight(core)) { IsBackground = true, Priority = System.Threading.ThreadPriority.Highest };
        _other.Start();
        _run = Scenario().GetEnumerator();
    }

    /// <summary>Another program's thread on this core, as a busy machine has: 4 ms of work, then a millisecond's rest.</summary>
    void Fight(nuint core)
    {
        SetThreadAffinityMask(GetCurrentThread(), core);
        while (_fight)
        {
            Spin(4);
            System.Threading.Thread.Sleep(1);
        }
    }

    /// <summary>The other thread is done, and the main thread may run on any core again: the load has eased.</summary>
    void Ease()
    {
        _fight = false;
        _other.Join();
        SetThreadAffinityMask(GetCurrentThread(), _cores);
    }

    static void Spin(double ms)
    {
        long from = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(from).TotalMilliseconds < ms) { }
    }

    public override void _Process(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        _fight = false;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetProcess(false);
        Backstop.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The probe made, and with it the clock set (its first use: nothing in this scene touches it before).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void SetClock()
    {
        _probe = new FrameProbe(this);
        GD.Print($"(the clock set with its core fought over: {FrameProbe.CyclesPerMs:F0} cycles a millisecond)");
    }

    IEnumerable<int> Scenario()
    {
        for (int i = 0; i < 10; i++) yield return i; // (the other thread is under way)
        SetClock();
        yield return 0;
        yield return 0;

        double most = 0, longest = 0;
        for (int i = 0; i <= Frames; i++)
        {
            if (i > 0) (most, longest) = (Math.Max(most, _probe.LastCpuMs / _probe.LastMs), Math.Max(longest, _probe.LastMs));
            if (i == Frames / 2) Ease();
            Spin(Work);
            yield return 0;
        }
        Check(most is > 0 and < 1.03, $"no frame counts more work than the time it took, though the clock was set on a busy core ({most:F2} of its time at most over {Frames} frames, half of them with the core still fought over, the longest {longest:F1} ms)");

        // (The most of five, the main thread before every other: a stall something still broke into counts less, and rightly.)
        double work = 0;
        for (int i = 0; i < 5; i++)
        {
            int was = GetThreadPriority(GetCurrentThread());
            SetThreadPriority(GetCurrentThread(), 15);
            ulong from = FrameProbe.Cycles();
            Spin(Stall);
            work = Math.Max(work, (FrameProbe.Cycles() - from) / FrameProbe.CyclesPerMs);
            SetThreadPriority(GetCurrentThread(), was);
            yield return 0;
        }
        Check(Math.Abs(work - Stall) < Stall * 0.02, $"a stall of known length counts as the work it was ({work:F1} ms counted of {Stall:F0})");

        System.Threading.Thread.Sleep((int)Stall);
        yield return 0;
        Check(_probe.LastMs >= Stall - 1 && _probe.LastCpuMs < Stall * 0.1, $"and a frame that only waits counts as long with no work in it ({_probe.LastMs:F1} ms, {_probe.LastCpuMs:F1} of it work)");
    }
}

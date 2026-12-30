using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Slice.Tests;

/// <summary>
/// Times pieces of one thread's work twice: by the clock, and by the thread's own cycles, which stand still while it waits for its turn on a busy machine or
/// for the collector. DarkTest's uploads take 0.9 ms; by the clock alone one in some hundreds read 20 to 190 ms beside three other games.
/// </summary>
sealed class ThreadWork
{
    readonly List<(double Clock, double Cycles, double Collector)> _pieces = new();
    TimeSpan _paused;
    long _at;
    double _from, _perMs;

    public ThreadWork()
    {
        // How many cycles a millisecond is: the most of forty busy ones, since one that lost its turn has fewer.
        for (int i = 0; i < 40; i++)
        {
            Begin();
            while (Stopwatch.GetElapsedTime(_at).TotalMilliseconds < 1.0) { }
            End();
        }
        _perMs = _pieces.Max(p => p.Cycles / p.Clock);
        _pieces.Clear();
    }

    public void Begin() => (_paused, _from, _at) = (GC.GetTotalPauseDuration(), Cycles(), Stopwatch.GetTimestamp());
    public void End() => _pieces.Add((Stopwatch.GetElapsedTime(_at).TotalMilliseconds, Cycles() - _from, (GC.GetTotalPauseDuration() - _paused).TotalMilliseconds));

    public int Count => _pieces.Count;
    /// <summary>The longest piece by the thread's own work, ms.</summary>
    public double Worst => _pieces.Max(p => p.Cycles) / _perMs;
    /// <summary>The longest by the clock, and what of it was the thread's own work, the collector's pause, and neither: waiting for its turn, or for something it asked for.</summary>
    public string LongestByClock
    {
        get
        {
            var (clock, cycles, collector) = _pieces.MaxBy(p => p.Clock);
            double own = cycles / _perMs;
            return $"{clock:F2} ms, {own:F2} its own work, {collector:F2} the collector's pause, {Math.Max(0.0, clock - own - collector):F2} waiting";
        }
    }
    /// <summary>The middle one by the clock, ms.</summary>
    public double MiddleByClock => _pieces.Select(p => p.Clock).Order().ElementAt(_pieces.Count / 2);

    static double Cycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong cycles) ? cycles : throw new InvalidOperationException("SET-UP MISS: this system doesn't say how long a thread has worked");

    [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
}

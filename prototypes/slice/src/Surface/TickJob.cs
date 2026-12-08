using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Slice.Surface;

/// <summary>
/// A worker's answer the simulation takes on a fixed tick of its world (T1.11: what the simulation touches comes in on ticks; only
/// what is drawn comes in on the clock): asked for on one tick and taken a fixed lead of ticks later whatever the machine, the tick
/// waiting for its worker if it isn't done by then. Never "when it is done", which is the machine's, not the seed's.
/// </summary>
public sealed class TickJob<T>
{
    public readonly Task<T> Task;

    /// <summary>The world's tick it is taken on.</summary>
    public readonly long Due;

    readonly string _what;

    public TickJob(Task<T> task, long due, string what)
    {
        Task = task;
        Due = due;
        _what = what;
    }

    /// <summary>
    /// Whether its tick has come, on the world's tick given: then its worker is done (waited for if it wasn't), and its answer or
    /// fault can be read.
    /// </summary>
    public bool Taken(long tick)
    {
        if (tick < Due) return false;
        if (Task.IsCompleted) return true;
        long start = Stopwatch.GetTimestamp();
        try { Task.Wait(); }
        catch (AggregateException) { } // (its fault is read from the task, as any other's)
        TickJobs.Waited(_what, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        return true;
    }
}

/// <summary>The ticks that waited for a worker (<see cref="TickJob{T}.Taken"/>): measurements, to set the leads from.</summary>
public static class TickJobs
{
    public static int Waits { get; private set; }
    public static double WorstMs { get; private set; }
    public static string WorstFor { get; private set; } = "";

    internal static void Waited(string what, double ms)
    {
        Waits++;
        if (ms <= WorstMs) return;
        WorstMs = ms;
        WorstFor = what;
    }

    public static void Reset()
    {
        Waits = 0;
        WorstMs = 0;
        WorstFor = "";
    }

    public static string Report => Waits == 0 ? "no tick waited for a worker" : $"{Waits} ticks waited for a worker, the worst {WorstMs:F1} ms ({WorstFor})";
}

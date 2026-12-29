using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace Slice.Surface;

/// <summary>
/// A worker's answer the simulation takes on a fixed tick of its world (T1.11: what the simulation touches comes in on ticks; only
/// what is drawn comes in on the clock): asked for on one tick and taken a fixed lead of ticks later whatever the machine, the tick
/// waiting for its worker if it isn't done by then. Never "when it is done", which is the machine's, not the seed's: but for what can
/// go on without an answer (<see cref="There"/>).
/// </summary>
public sealed class TickJob<T>
{
    public readonly Task<T> Task;

    /// <summary>The world's tick it is taken on.</summary>
    public readonly long Due;

    readonly string _what;
    bool _late;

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
        TickJobs.Wait(Task, _what); // (its fault is read from the task, as any other's)
        return true;
    }

    /// <summary>
    /// Whether its tick has come and its worker is done, no tick ever waiting for it: for a job too long to wait for, asked by what can go on without its answer (a ship
    /// still looking for a spot). It comes on its tick wherever the workers keep up, and as much later as they take where they don't: the same answer, on the host's own
    /// tick, so only what the host decides and tells the others may ask this. How late it comes is counted (<see cref="TickJobs.LateByName"/>).
    /// </summary>
    public bool There(long tick)
    {
        if (tick < Due) return false;
        if (Task.IsCompleted) return true;
        TickJobs.Late(_what, tick - Due + 1, first: !_late);
        _late = true;
        return false;
    }
}

/// <summary>
/// The ticks that waited for a worker, by what they waited for: a job not done on its tick (<see cref="TickJob{T}.Taken"/>), or an answer
/// needed there and then (<see cref="Now"/>). Measurements, to set the leads from.
/// </summary>
public static class TickJobs
{
    public static int Waits { get; private set; }
    public static double WorstMs { get; private set; }
    public static double TotalMs { get; private set; }
    public static string WorstFor { get; private set; } = "";

    /// <summary>Each job's name with the ticks that waited for it and the longest of them, ms.</summary>
    static readonly Dictionary<string, (int Ticks, double WorstMs)> Named = new();

    /// <summary>The jobs not done on their tick that nothing waited for (<see cref="TickJob{T}.There"/>), by name: how many, and the most ticks one of them was late.</summary>
    static readonly Dictionary<string, (int Jobs, long WorstTicks)> Behind = new();

    internal static void Late(string what, long ticks, bool first)
    {
        var (jobs, worst) = Behind.GetValueOrDefault(what);
        Behind[what] = (jobs + (first ? 1 : 0), Math.Max(worst, ticks));
    }

    /// <summary>How many of them there were, and the most ticks one was late.</summary>
    public static int Lates => Behind.Values.Sum(b => b.Jobs);
    public static long WorstLate => Behind.Values.Select(b => b.WorstTicks).DefaultIfEmpty().Max();

    /// <summary>Every job that came late with nothing waiting for it, the latest first.</summary>
    public static string LateByName => Behind.Count == 0 ? "no answer came late" : string.Join(", ", Behind.OrderByDescending(n => n.Value.WorstTicks).Select(n => $"{n.Key} {n.Value.Jobs} (at most {n.Value.WorstTicks} ticks late)"));

    /// <summary>An answer its caller can't go on without, waited for here if it isn't there yet; a fault in it is thrown.</summary>
    internal static T Now<T>(Task<T> task, string what)
    {
        Wait(task, what);
        return task.GetAwaiter().GetResult();
    }

    /// <summary>Waits a worker's job out and counts it, never throwing what the job threw.</summary>
    internal static void Wait(Task task, string what)
    {
        if (task.IsCompleted) return;
        long start = Stopwatch.GetTimestamp();
        try { task.Wait(); }
        catch (AggregateException) { }
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var (ticks, worst) = Named.GetValueOrDefault(what);
        Named[what] = (ticks + 1, Math.Max(worst, ms));
        Waits++;
        TotalMs += ms;
        if (ms <= WorstMs) return;
        WorstMs = ms;
        WorstFor = what;
    }

    public static void Reset()
    {
        Waits = 0;
        WorstMs = TotalMs = 0;
        WorstFor = "";
        Named.Clear();
        Behind.Clear();
    }

    public static string Report => Waits == 0 ? "no tick waited for a worker" : $"{Waits} ticks waited for a worker, the worst {WorstMs:F1} ms ({WorstFor})";

    /// <summary>Every job waited for, the longest wait first.</summary>
    public static string ByName => Waits == 0 ? Report : string.Join(", ", Named.OrderByDescending(n => n.Value.WorstMs).Select(n => $"{n.Key} {n.Value.Ticks} (at most {n.Value.WorstMs:F1} ms)"));
}

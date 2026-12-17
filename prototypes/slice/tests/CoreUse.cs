using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace Slice.Tests;

/// <summary>The process's use of the cores over a stretch, from every thread's CPU time: in cores, and its busiest threads as shares of one, the main thread's marked.</summary>
sealed class CoreUse
{
    Dictionary<int, double> _at = Threads();
    readonly Stopwatch _wall = Stopwatch.StartNew();

    /// <summary>Starts the stretch again from now.</summary>
    public void Restart()
    {
        _at = Threads();
        _wall.Restart();
    }

    /// <summary>Each of the process's threads' CPU time so far, ms.</summary>
    static Dictionary<int, double> Threads()
    {
        var t = new Dictionary<int, double>();
        foreach (ProcessThread th in Process.GetCurrentProcess().Threads)
            try { t[th.Id] = th.TotalProcessorTime.TotalMilliseconds; }
            catch (Exception) { } // (one that ended as it was read)
        return t;
    }

    public override string ToString()
    {
        double wall = _wall.Elapsed.TotalMilliseconds;
        var used = Threads().Select(kv => (kv.Key, Ms: kv.Value - _at.GetValueOrDefault(kv.Key))).OrderByDescending(x => x.Ms).ToList();
        int main = (int)AppDomain.GetCurrentThreadId();
        return string.Create(CultureInfo.InvariantCulture, $"{used.Sum(x => x.Ms) / wall:F2} cores in all of the {System.Numerics.BitOperations.PopCount((ulong)(long)Process.GetCurrentProcess().ProcessorAffinity)} it may use; busiest threads {string.Join(", ", used.Take(6).Select(x => $"{(x.Key == main ? "main " : "")}{100 * x.Ms / wall:F0}%"))}");
    }
}
